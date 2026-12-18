using UnityEngine;

namespace Cardumen.View
{
    /// <summary>
    /// Genera la malla de la superficie del agua (rejilla) y la desplaza en XZ con la cámara,
    /// alineada a la rejilla. Las olas se calculan en espacio mundo en el Shader Graph
    /// WaterSurface, así que el mar parece infinito y continuo.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class WaterSurface : MonoBehaviour
    {
        [Tooltip("Cámara a seguir en XZ. Vacío = Camera.main.")]
        public Camera followCamera;
        public bool followInXZ = true;
        [Min(10f)] public float size = 360f;
        [Range(8, 250)] public int resolution = 120;
        [Tooltip("Altura máxima de las olas, para ampliar los bounds y evitar el culling.")]
        [Min(0f)] public float boundsPadding = 2f;

        Mesh mesh;
        float builtSize;
        int builtResolution;

        void OnEnable() => Rebuild();

        void OnValidate()
        {
            if (isActiveAndEnabled && (builtSize != size || builtResolution != resolution))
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

        void Rebuild()
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = "WaterSurfaceGrid", hideFlags = HideFlags.DontSave };
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            }
            int n = resolution;
            var vertices = new Vector3[(n + 1) * (n + 1)];
            var uvs = new Vector2[vertices.Length];
            var normals = new Vector3[vertices.Length];
            float half = size * 0.5f;
            for (int z = 0; z <= n; z++)
            {
                for (int x = 0; x <= n; x++)
                {
                    int i = z * (n + 1) + x;
                    vertices[i] = new Vector3(-half + size * x / n, 0f, -half + size * z / n);
                    uvs[i] = new Vector2((float)x / n, (float)z / n);
                    normals[i] = Vector3.up;
                }
            }
            var triangles = new int[n * n * 6];
            int t = 0;
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = z * (n + 1) + x;
                    triangles[t++] = i;
                    triangles[t++] = i + n + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + n + 1;
                    triangles[t++] = i + n + 2;
                }
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size, boundsPadding * 2f, size));
            GetComponent<MeshFilter>().sharedMesh = mesh;
            builtSize = size;
            builtResolution = resolution;
        }

        void LateUpdate()
        {
            if (!followInXZ)
                return;
            Camera cam = followCamera != null ? followCamera : Camera.main;
            if (cam == null)
                return;
            float cell = size / resolution;
            Vector3 c = cam.transform.position;
            Vector3 p = transform.position;
            p.x = Mathf.Round(c.x / cell) * cell;
            p.z = Mathf.Round(c.z / cell) * cell;
            transform.position = p;
        }
    }
}
