using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    public enum PreyState
    {
        Exploring,
        Schooling
    }

    public readonly struct PreySample
    {
        public PreySample(int id, Vector3 position, Vector3 forward)
        {
            Id = id;
            Position = position;
            Forward = forward;
        }

        public int Id { get; }
        public Vector3 Position { get; }
        public Vector3 Forward { get; }
    }

    public sealed class PreyAgent
    {
        public PreyState State { get; private set; }

        // The caller supplies same-tick, active local neighbors and integrates the returned heading.
        public Vector3 Decide(
            PreySample self,
            IReadOnlyList<PreySample> localNeighbors,
            Vector3 exploration,
            PreySteeringSettings settings,
            bool socialRules)
        {
            Vector3 separation = Vector3.zero;
            Vector3 alignment = Vector3.zero;
            Vector3 cohesion = Vector3.zero;
            int socialCount = 0;
            bool perceiveSocialNeighbors = socialRules && settings.PerceptionRadius > 0f;
            float perceptionRadiusSquared = settings.PerceptionRadius * settings.PerceptionRadius;
            float separationRadiusSquared = settings.SeparationRadius * settings.SeparationRadius;

            for (int i = 0; i < localNeighbors.Count; i++)
            {
                PreySample neighbor = localNeighbors[i];
                if (neighbor.Id == self.Id)
                    continue;

                Vector3 offset = neighbor.Position - self.Position;
                float distanceSquared = offset.sqrMagnitude;
                if (distanceSquared < separationRadiusSquared)
                {
                    float distance = Mathf.Sqrt(distanceSquared);
                    Vector3 away = distance > 0.00001f
                        ? -offset / distance
                        : (self.Id < neighbor.Id ? Vector3.left : Vector3.right);
                    separation += away * (1f - distance / settings.SeparationRadius);
                }

                if (perceiveSocialNeighbors && distanceSquared <= perceptionRadiusSquared)
                {
                    alignment += neighbor.Forward;
                    cohesion += offset;
                    socialCount++;
                }
            }

            State = socialCount > 0 ? PreyState.Schooling : PreyState.Exploring;
            Vector3 heading = exploration.normalized * settings.ExplorationWeight
                + Vector3.ClampMagnitude(separation, 1f) * settings.SeparationWeight;

            if (State == PreyState.Schooling)
            {
                heading += alignment / socialCount * settings.AlignmentWeight;
                heading += cohesion / (socialCount * settings.PerceptionRadius) * settings.CohesionWeight;
            }

            return heading.sqrMagnitude > 0.000001f ? heading.normalized : self.Forward;
        }

        public void Reset()
        {
            State = PreyState.Exploring;
        }
    }
}
