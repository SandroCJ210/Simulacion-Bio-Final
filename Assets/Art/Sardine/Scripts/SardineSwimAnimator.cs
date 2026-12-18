using UnityEngine;

namespace Cardumen.View
{
    /// <summary>
    /// Vista de la sardina: ajusta la velocidad y la intensidad del ciclo Swim según el estado
    /// de la presa y desfasa el ciclo de cada instancia para que el cardumen no nade sincronizado.
    /// Sólo lee la simulación; nunca escribe en ella. Requiere el controlador descrito en
    /// Tools/Blender/Sardine/README.md (parámetros SwimSpeed, SwimIntensity y CycleOffset).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class SardineSwimAnimator : MonoBehaviour
    {
        [System.Serializable]
        public struct SwimPreset
        {
            [Tooltip("Multiplicador de la velocidad del ciclo (1 = 1.5 batidos por segundo).")]
            public float Speed;
            [Tooltip("Amplitud del ciclo: 0.35 = Swim_Glide, 1 = Swim, 1.8 = Swim_Burst.")]
            public float Intensity;

            public SwimPreset(float speed, float intensity)
            {
                Speed = speed;
                Intensity = intensity;
            }
        }

        static readonly int SwimSpeedId = Animator.StringToHash("SwimSpeed");
        static readonly int SwimIntensityId = Animator.StringToHash("SwimIntensity");
        static readonly int CycleOffsetId = Animator.StringToHash("CycleOffset");

        [Header("Presets por estado")]
        public SwimPreset Exploring = new SwimPreset(1.0f, 0.8f);
        public SwimPreset Schooling = new SwimPreset(1.2f, 1.0f);
        public SwimPreset Evading = new SwimPreset(2.6f, 1.8f);
        public SwimPreset Recovering = new SwimPreset(0.7f, 0.5f);

        [Header("Variación por individuo")]
        [Tooltip("Variación aleatoria de la velocidad del ciclo (±).")]
        [Range(0f, 0.3f)] public float SpeedJitter = 0.08f;
        [Tooltip("Tiempo (s) para suavizar los cambios de velocidad e intensidad.")]
        [Min(0f)] public float Smoothing = 0.25f;
        [Tooltip("Semilla opcional (0 = aleatoria). Útil para reproducir una demostración.")]
        public int Seed;

        Animator animator;
        float speedScale = 1f;
        float targetSpeed;
        float targetIntensity;
        float speed;
        float intensity;

        public float CycleOffset { get; private set; }

        void Awake()
        {
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;

            var rng = Seed != 0 ? new System.Random(Seed ^ GetInstanceID()) : new System.Random(GetInstanceID() * 7919 + System.Environment.TickCount);
            CycleOffset = (float)rng.NextDouble();
            speedScale = 1f + SpeedJitter * (2f * (float)rng.NextDouble() - 1f);

            targetSpeed = speed = Exploring.Speed;
            targetIntensity = intensity = Exploring.Intensity;
            animator.SetFloat(CycleOffsetId, CycleOffset);
            Apply();
        }

        /// <summary>Selecciona el preset correspondiente al estado de la presa.</summary>
        public void SetState(PreyState state)
        {
            switch (state)
            {
                case PreyState.Schooling: SetSwim(Schooling); break;
                case PreyState.Evading: SetSwim(Evading); break;
                case PreyState.Recovering: SetSwim(Recovering); break;
                default: SetSwim(Exploring); break;
            }
        }

        public void SetSwim(SwimPreset preset) => SetSwim(preset.Speed, preset.Intensity);

        /// <summary>
        /// Preset del estado modulado por la rapidez real: speedRatio = rapidez / rapidez de crucero.
        /// La velocidad del ciclo escala con la rapidez y la intensidad crece si la sardina acelera.
        /// </summary>
        public void SetFromSimulation(PreyState state, float speedRatio)
        {
            SwimPreset p = state switch
            {
                PreyState.Schooling => Schooling,
                PreyState.Evading => Evading,
                PreyState.Recovering => Recovering,
                _ => Exploring
            };
            float r = Mathf.Clamp(speedRatio, 0.3f, 2.5f);
            SetSwim(p.Speed * Mathf.Lerp(0.75f, 1.25f, Mathf.InverseLerp(0.5f, 1.8f, r)),
                    p.Intensity * Mathf.Lerp(0.85f, 1.2f, Mathf.InverseLerp(0.8f, 1.8f, r)));
        }

        /// <summary>Velocidad del ciclo e intensidad (amplitud) deseadas; se alcanzan suavemente.</summary>
        public void SetSwim(float cycleSpeed, float amplitude)
        {
            targetSpeed = Mathf.Max(0f, cycleSpeed);
            targetIntensity = Mathf.Clamp(amplitude, 0.35f, 1.8f);
        }

        void Update()
        {
            float k = Smoothing > 0f ? 1f - Mathf.Exp(-Time.deltaTime / Smoothing) : 1f;
            speed = Mathf.Lerp(speed, targetSpeed, k);
            intensity = Mathf.Lerp(intensity, targetIntensity, k);
            Apply();
        }

        void Apply()
        {
            animator.SetFloat(SwimSpeedId, speed * speedScale);
            animator.SetFloat(SwimIntensityId, intensity);
        }
    }
}
