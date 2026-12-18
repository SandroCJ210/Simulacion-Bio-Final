using UnityEngine;

namespace Cardumen.View
{
    /// <summary>
    /// Rayos de sol submarinos: genera una sola malla con un quad por rayo (una llamada de dibujo).
    /// El shader Cardumen/LightShafts los orienta hacia la cámara, los suma de forma aditiva y los
    /// atenúa con la niebla. La inclinación sigue a la luz direccional del sol.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LightShaftField : MonoBehaviour
    {
        public Light sun;
        [Min(1)] public int shaftCount = 42;
        [Tooltip("Radio horizontal en el que se reparten los rayos, alrededor de este objeto.")]
        [Min(1f)] public float radius = 70f;
        [Tooltip("Longitud de los rayos (mín., máx.).")]
        public Vector2 lengthRange = new Vector2(35f, 70f);
        [Tooltip("Ancho en la superficie (mín., máx.).")]
        public Vector2 topWidthRange = new Vector2(1.5f, 4.5f);
        [Tooltip("Factor de ensanchamiento hacia abajo.")]
        [Min(1f)] public float spread = 2.2f;
        public Vector2 intensityRange = new Vector2(0.35f, 1f);
        public int seed = 12345;

        static readonly int DirectionId = Shader.PropertyToID("_ShaftDirection");
        Mesh mesh;
        MeshRenderer meshRenderer;
        MaterialPropertyBlock block;
        int builtHash;

        void OnEnable()
        {
            meshRenderer = GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            Rebuild();
        }

        void OnValidate()
        {
            if (isActiveAndEnabled && builtHash != ParamHash())
                Rebuild();
        }

        void OnDisable()
        {
            if (mesh != null)
            {
                if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
                mesh = null;
            }
        }

        int ParamHash() => (shaftCount, radius, lengthRange, topWidthRange, spread, intensityRange, seed).GetHashCode();

        Vector3 ShaftDirection()
        {
            Vector3 d = sun != null ? sun.transform.forward : new Vector3(0.25f, -1f, 0.15f);
            if (d.y > -0.2f)
                d.y = -0.2f;
            return d.normalized;
        }

        void Rebuild()
        {
            if (mesh == null)
                mesh = new Mesh { name = "LightShafts", hideFlags = HideFlags.DontSave };
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();
            int n = Mathf.Max(1, shaftCount);
            var vertices = new Vector3[n * 4];
            var uv0 = new Vector2[n * 4];
            var uv1 = new Vector4[n * 4];
            var colors = new Color[n * 4];
            var indices = new int[n * 6];
            float maxLength = 0f;
            for (int i = 0; i < n; i++)
            {
                // Distribución en disco con algo de agrupamiento hacia el centro.
                float a = R() * Mathf.PI * 2f;
                float r = Mathf.Sqrt(R()) * radius;
                var top = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                float length = Mathf.Lerp(lengthRange.x, lengthRange.y, R());
                float wTop = Mathf.Lerp(topWidthRange.x, topWidthRange.y, R());
                var shaft = new Vector4(wTop, wTop * spread, length, R());
                var color = new Color(1f, 1f, 1f, Mathf.Lerp(intensityRange.x, intensityRange.y, R()));
                maxLength = Mathf.Max(maxLength, length);
                for (int k = 0; k < 4; k++)
                {
                    int v = i * 4 + k;
                    vertices[v] = top;
                    uv0[v] = new Vector2(k % 2 == 0 ? -1f : 1f, k < 2 ? 0f : 1f);
                    uv1[v] = shaft;
                    colors[v] = color;
                }
                int b = i * 4;
                indices[i * 6 + 0] = b;
                indices[i * 6 + 1] = b + 2;
                indices[i * 6 + 2] = b + 1;
                indices[i * 6 + 3] = b + 1;
                indices[i * 6 + 4] = b + 2;
                indices[i * 6 + 5] = b + 3;
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.colors = colors;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            // Los vértices se desplazan en el shader: bounds que cubren todo el volumen de los rayos.
            float w = radius + maxLength + topWidthRange.y * spread;
            mesh.bounds = new Bounds(new Vector3(0f, -maxLength * 0.5f, 0f), new Vector3(w * 2f, maxLength + 2f, w * 2f));
            GetComponent<MeshFilter>().sharedMesh = mesh;
            builtHash = ParamHash();
        }

        void LateUpdate()
        {
            if (meshRenderer == null)
                return;
            meshRenderer.GetPropertyBlock(block);
            block.SetVector(DirectionId, ShaftDirection());
            meshRenderer.SetPropertyBlock(block);
        }
    }
}
