using UnityEngine;
using UnityEngine.Rendering;

namespace Cardumen.View
{
    /// <summary>
    /// Atmósfera submarina: niebla azul por distancia, degradado vertical de color (turquesa cerca
    /// de la superficie, azul profundo abajo), luz ambiental de tres colores y fondo a juego.
    /// Ajusta RenderSettings según la profundidad de la cámara; es sólo vista.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class UnderwaterAtmosphere : MonoBehaviour
    {
        [Tooltip("Cámara de referencia para la profundidad. Vacío = Camera.main.")]
        public Camera targetCamera;

        [Header("Profundidad (Y global)")]
        public float surfaceHeight = 22f;
        public float deepHeight = -40f;

        [Header("Niebla")]
        public bool enableFog = true;
        public FogMode fogMode = FogMode.ExponentialSquared;
        [Tooltip("Densidad cerca de la superficie y en profundidad (Exponential/Exponential Squared).")]
        [Range(0f, 0.1f)] public float fogDensitySurface = 0.010f;
        [Range(0f, 0.1f)] public float fogDensityDeep = 0.014f;
        [Tooltip("Distancias de inicio y fin para el modo Linear.")]
        public Vector2 linearFogRange = new Vector2(15f, 140f);
        [ColorUsage(false)] public Color fogColorSurface = new Color(0.10f, 0.52f, 0.62f);
        [ColorUsage(false)] public Color fogColorDeep = new Color(0.02f, 0.16f, 0.30f);

        [Header("Fondo")]
        [Tooltip("Material con Cardumen/UnderwaterSkybox. Sus colores superior e inferior se editan en el material;" +
                 " el horizonte sigue al color de la niebla.")]
        public Material skyboxMaterial;

        [Header("Luz ambiental (trilight)")]
        [ColorUsage(false, true)] public Color ambientSky = new Color(0.36f, 0.66f, 0.74f);
        [ColorUsage(false, true)] public Color ambientEquator = new Color(0.10f, 0.30f, 0.40f);
        [ColorUsage(false, true)] public Color ambientGround = new Color(0.02f, 0.06f, 0.11f);
        [Tooltip("Factor de la luz ambiental en profundidad respecto a la superficie.")]
        [Range(0f, 1f)] public float deepAmbientFactor = 0.55f;

        [Header("Sol")]
        public Light sun;
        [Min(0f)] public float sunIntensitySurface = 1.5f;
        [Min(0f)] public float sunIntensityDeep = 0.55f;

        static readonly int HorizonColorId = Shader.PropertyToID("_CardumenHorizonColor");
        static readonly int SunDirectionId = Shader.PropertyToID("_CardumenSunDirection");
        static readonly int WaterFogId = Shader.PropertyToID("_CardumenWaterFog");

        /// <summary>Profundidad normalizada de la cámara: 0 en la superficie, 1 en deepHeight.</summary>
        public float CameraDepth01 { get; private set; }

        void OnEnable() => Apply();

        void LateUpdate() => Apply();

        public void Apply()
        {
            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            float y = cam != null ? cam.transform.position.y : (surfaceHeight + deepHeight) * 0.5f;
            float depth = Mathf.InverseLerp(surfaceHeight, deepHeight, y);
            CameraDepth01 = depth;

            Color fog = Color.Lerp(fogColorSurface, fogColorDeep, depth);
            RenderSettings.fog = enableFog;
            RenderSettings.fogMode = fogMode;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = Mathf.Lerp(fogDensitySurface, fogDensityDeep, depth);
            RenderSettings.fogStartDistance = linearFogRange.x;
            RenderSettings.fogEndDistance = linearFogRange.y;

            float ambient = Mathf.Lerp(1f, deepAmbientFactor, depth);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSky * ambient;
            RenderSettings.ambientEquatorColor = ambientEquator * ambient;
            RenderSettings.ambientGroundColor = ambientGround * ambient;

            if (skyboxMaterial != null && RenderSettings.skybox != skyboxMaterial)
                RenderSettings.skybox = skyboxMaterial;
            Shader.SetGlobalColor(HorizonColorId, new Color(fog.r, fog.g, fog.b, 1f));
            // La superficie (Shader Graph Unlit transparente) aplica esta niebla por sí misma.
            Shader.SetGlobalVector(WaterFogId, new Vector4(RenderSettings.fogDensity,
                fogMode == FogMode.Exponential ? 0f : 1f, enableFog ? 1f : 0f, 0f));
            if (sun != null)
                Shader.SetGlobalVector(SunDirectionId, -sun.transform.forward);

            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(sunIntensitySurface, sunIntensityDeep, depth);
                if (RenderSettings.sun != sun)
                    RenderSettings.sun = sun;
            }
        }
    }
}
