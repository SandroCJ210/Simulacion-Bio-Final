using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    public enum PreyState
    {
        Exploring,
        Schooling,
        Evading,
        Recovering
    }

    public enum EvasionManeuver
    {
        Direct,
        Lateral,
        Vertical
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
        private Vector3? lastSeenThreat;
        private float lastSeenAt;
        private float recoveryStartedAt;

        public PreyState State { get; private set; }

        // The caller supplies active local neighbors and the nearest visible threat from
        // the same tick. Time, energy and integration belong to the simulation.
        public Vector3 Decide(
            PreySample self,
            IReadOnlyList<PreySample> localNeighbors,
            Vector3 exploration,
            PreySteeringSettings settings,
            bool socialRules,
            float simulationTime,
            Vector3? visibleThreatPosition = null,
            float? normalizedEnergy = null,
            EvasionManeuver maneuver = EvasionManeuver.Direct,
            float? cohesionWeight = null)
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

            UpdateState(socialCount > 0, simulationTime, visibleThreatPosition, normalizedEnergy, settings);
            Vector3 heading = exploration.normalized * settings.ExplorationWeight;

            if (socialCount > 0)
            {
                heading += alignment / socialCount * settings.AlignmentWeight;
                heading += cohesion / (socialCount * settings.PerceptionRadius) * (cohesionWeight ?? settings.CohesionWeight);
            }

            if (State == PreyState.Evading)
            {
                // Keep local social steering and give evasion priority above it.
                Vector3 evasion = EvasionDirection(self, lastSeenThreat.Value, maneuver);
                heading = Vector3.ClampMagnitude(heading, 1f) + evasion * settings.EvasionWeight;
            }

            heading += Vector3.ClampMagnitude(separation, 1f) * settings.SeparationWeight;
            return heading.sqrMagnitude > 0.000001f ? heading.normalized : self.Forward;
        }

        internal Vector3? RememberedThreat(float time, float memorySeconds)
        {
            return lastSeenThreat.HasValue && time - lastSeenAt < memorySeconds ? lastSeenThreat : null;
        }

        private void UpdateState(
            bool hasSocialNeighbors,
            float time,
            Vector3? visibleThreat,
            float? normalizedEnergy,
            PreySteeringSettings settings)
        {
            if (visibleThreat.HasValue)
            {
                lastSeenThreat = visibleThreat;
                lastSeenAt = time;
            }

            if (visibleThreat.HasValue ||
                (lastSeenThreat.HasValue && time - lastSeenAt < settings.ThreatMemorySeconds))
            {
                State = PreyState.Evading;
                return;
            }

            lastSeenThreat = null;
            if (State == PreyState.Evading)
            {
                recoveryStartedAt = time;
                State = PreyState.Recovering;
            }

            if (State == PreyState.Recovering &&
                (time - recoveryStartedAt < settings.MinimumRecoverySeconds ||
                 normalizedEnergy < settings.RecoveryEnergyThreshold))
                return;

            State = hasSocialNeighbors ? PreyState.Schooling : PreyState.Exploring;
        }

        private static Vector3 EvasionDirection(PreySample self, Vector3 threat, EvasionManeuver maneuver)
        {
            Vector3 away = (self.Position - threat).normalized;
            if (away == Vector3.zero)
                away = self.Forward.sqrMagnitude > 0.000001f ? self.Forward.normalized : Vector3.forward;

            switch (maneuver)
            {
                case EvasionManeuver.Lateral:
                    Vector3 side = Vector3.Cross(Vector3.up, away).normalized;
                    if (side == Vector3.zero)
                    {
                        side = new Vector3(self.Forward.x, 0f, self.Forward.z).normalized;
                        if (side == Vector3.zero)
                            side = Vector3.right;
                    }

                    if (Vector3.Dot(side, self.Forward) < 0f)
                        side = -side;

                    return (away + side).normalized;

                case EvasionManeuver.Vertical:
                    float verticalSign = away.y == 0f ? self.Forward.y : away.y;
                    return (away + (verticalSign < 0f ? Vector3.down : Vector3.up)).normalized;

                default:
                    return away;
            }
        }

        public void Reset()
        {
            lastSeenThreat = null;
            lastSeenAt = 0f;
            recoveryStartedAt = 0f;
            State = PreyState.Exploring;
        }
    }
}
