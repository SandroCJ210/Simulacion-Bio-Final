using System;
using UnityEngine;

namespace Cardumen
{
    [Serializable]
    public sealed class PreySteeringSettings
    {
        [Min(0.01f)] public float PerceptionRadius = 7f;
        [Min(0f)] public float SeparationRadius = 1.3f;
        [Min(0f)] public float ExplorationWeight = 0.85f;
        [Min(0f)] public float SeparationWeight = 2.5f;
        [Min(0f)] public float AlignmentWeight = 1.9f;
        [Min(0f)] public float CohesionWeight = 2f;
    }
}
