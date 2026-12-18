using UnityEngine;

namespace Cardumen.View
{
    /// <summary>
    /// Vista del marlín: velocidad del ciclo Swim según la rapidez real del agente, y disparadores
    /// Attack y Bite a partir de los eventos del motor. Sólo lee la simulación.
    /// Requiere un controlador con SwimSpeed (float), CycleOffset (float), Attack y Bite (trigger).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class MarlinAnimatorView : MonoBehaviour
    {
        static readonly int SwimSpeedId = Animator.StringToHash("SwimSpeed");
        static readonly int CycleOffsetId = Animator.StringToHash("CycleOffset");
        static readonly int AttackId = Animator.StringToHash("Attack");
        static readonly int BiteId = Animator.StringToHash("Bite");

        [Tooltip("Límites del multiplicador de Swim (1 = velocidad de crucero).")]
        public Vector2 swimSpeedLimits = new Vector2(0.45f, 2.6f);
        [Tooltip("Persecución: multiplicador extra sobre la rapidez relativa.")]
        [Min(0f)] public float chaseTempo = 1.15f;
        [Tooltip("Recuperación: multiplicador extra sobre la rapidez relativa.")]
        [Min(0f)] public float recoverTempo = 0.85f;
        [Min(0f)] public float smoothing = 0.3f;

        Animator animator;
        float target = 1f;
        float current = 1f;

        void Awake()
        {
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.SetFloat(CycleOffsetId, Random.value);
            animator.SetFloat(SwimSpeedId, current);
        }

        /// <summary>speedRatio = rapidez actual / rapidez de crucero del marlín.</summary>
        public void SetFromSimulation(PredatorState state, float speedRatio)
        {
            float tempo = state == PredatorState.Chasing ? chaseTempo : state == PredatorState.Recovering ? recoverTempo : 1f;
            target = Mathf.Clamp(speedRatio * tempo, swimSpeedLimits.x, swimSpeedLimits.y);
        }

        public void PlayAttack()
        {
            animator.ResetTrigger(BiteId);
            animator.SetTrigger(AttackId);
        }

        public void PlayBite() => animator.SetTrigger(BiteId);

        void Update()
        {
            float k = smoothing > 0f ? 1f - Mathf.Exp(-Time.deltaTime / smoothing) : 1f;
            current = Mathf.Lerp(current, target, k);
            animator.SetFloat(SwimSpeedId, current);
        }
    }
}
