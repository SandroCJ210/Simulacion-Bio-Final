using System;
using UnityEngine;

namespace Cardumen
{
    // Shared physical limits. Speeds are in scene units per simulated second and
    // energy is normalized to [0, 1]. Values are qualitative, not calibrated.
    [Serializable]
    public sealed class LocomotionSettings
    {
        [Min(0f)] public float CruiseSpeed = 3.8f;
        [Min(0f)] public float BurstSpeed = 7f;
        [Min(0f)] public float Acceleration = 8f;
        [Min(0f)] public float TurnRadiansPerSecond = 2.7f;
        // Energy lost per second at full burst, scaled linearly above cruise speed.
        [Min(0f)] public float EffortEnergyPerSecond = 0.25f;
        // Energy regained per second while swimming at or below cruise speed.
        [Min(0f)] public float RecoveryEnergyPerSecond = 0.08f;
    }

    [Serializable]
    public sealed class PredatorSettings
    {
        [Min(0.01f)] public float PerceptionRadius = 14f;
        [Range(0f, 180f)] public float FieldOfViewHalfAngle = 110f;
        [Min(0f)] public float TargetMemorySeconds = 1.5f;
        [Min(0f)] public float AttackRange = 3.5f;
        [Min(0.01f)] public float AttackDurationSeconds = 0.8f;
        [Min(0f)] public float RecoverySeconds = 2.5f;
        [Range(0f, 1f)] public float MinEnergyToAttack = 0.25f;
        [Range(0f, 1f)] public float RecoveryEnergyThreshold = 0.5f;
        [Min(0f)] public float ChaseSpeed = 6f;
        [Min(0f)] public float RecoverSpeed = 2f;
        [Min(0f)] public float ExplorationWeight = 1f;
        [Min(0f)] public float AvoidanceRadius = 4f;
        [Min(0f)] public float AvoidanceWeight = 2f;
    }

    [Serializable]
    public sealed class SimulationConfig
    {
        public int Seed = 1729;
        [Min(0)] public int PreyCount = 30;
        [Min(0)] public int PredatorCount = 1;
        public bool SocialRules = true;
        public EvasionManeuver DefaultManeuver = EvasionManeuver.Direct;

        [Min(0.001f)] public float TimeStep = 0.02f;
        [Min(0.1f)] public float MaxEpisodeSeconds = 60f;

        public Vector3 HalfExtents = new Vector3(25f, 12f, 25f);
        [Min(0.1f)] public float BoundaryMargin = 5f;
        [Min(0f)] public float ContainmentWeight = 3f;
        [Min(0f)] public float ExplorationNoise = 0.65f;

        // Sardines see almost all around them, so only a radius is used.
        [Min(0f)] public float PreyThreatRadius = 10f;
        [Min(0.01f)] public float CaptureRadius = 0.6f;

        public PreySteeringSettings PreySteering = new PreySteeringSettings();
        public LocomotionSettings PreyLocomotion = new LocomotionSettings();
        public LocomotionSettings PredatorLocomotion = new LocomotionSettings
        {
            CruiseSpeed = 3.2f,
            BurstSpeed = 10f,
            Acceleration = 6f,
            TurnRadiansPerSecond = 1.4f,
            EffortEnergyPerSecond = 0.2f,
            RecoveryEnergyPerSecond = 0.1f
        };
        public PredatorSettings Predator = new PredatorSettings();
    }
}
