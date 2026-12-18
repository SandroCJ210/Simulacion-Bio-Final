using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    public enum PredatorState
    {
        Exploring,
        Chasing,
        Attacking,
        Recovering
    }

    // Fixed-rule marlin. It only sees the prey and predators the simulation passes in
    // (already filtered by radius and field of view) and returns a desired heading.
    // Speed, turning, energy and capture are applied by the simulation.
    public sealed class PredatorAgent
    {
        private int? targetId;
        private Vector3 lastSeenTarget;
        private float lastSeenAt;
        private float attackStartedAt;
        private float recoveryStartedAt;

        public PredatorState State { get; private set; }

        // Exposed for debugging and metrics only; never passed to prey.
        public int? TargetId => targetId;

        public Vector3 Decide(
            PreySample self,
            IReadOnlyList<PreySample> visiblePrey,
            IReadOnlyList<Vector3> nearbyPredators,
            Vector3 exploration,
            PredatorSettings settings,
            float simulationTime,
            float normalizedEnergy)
        {
            RememberTarget(self.Position, visiblePrey, simulationTime);
            UpdateState(self, simulationTime, normalizedEnergy, settings);

            Vector3 heading;
            if ((State == PredatorState.Chasing || State == PredatorState.Attacking) && targetId.HasValue)
            {
                Vector3 toTarget = lastSeenTarget - self.Position;
                heading = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : self.Forward;
            }
            else
            {
                heading = exploration.normalized * settings.ExplorationWeight;
            }

            heading += Avoidance(self.Position, nearbyPredators, settings) * settings.AvoidanceWeight;
            return heading.sqrMagnitude > 1e-6f ? heading.normalized : self.Forward;
        }

        // Called by the simulation after it resolves a successful capture.
        public void NotifyCapture(float simulationTime)
        {
            BeginRecovery(simulationTime);
        }

        public void Reset()
        {
            targetId = null;
            lastSeenTarget = Vector3.zero;
            lastSeenAt = 0f;
            attackStartedAt = 0f;
            recoveryStartedAt = 0f;
            State = PredatorState.Exploring;
        }

        private void RememberTarget(Vector3 self, IReadOnlyList<PreySample> visiblePrey, float time)
        {
            if (targetId.HasValue)
            {
                for (int i = 0; i < visiblePrey.Count; i++)
                {
                    if (visiblePrey[i].Id == targetId.Value)
                    {
                        lastSeenTarget = visiblePrey[i].Position;
                        lastSeenAt = time;
                        return;
                    }
                }
            }

            // Mid-attack the marlin stays committed to its lunge.
            if (State == PredatorState.Attacking || State == PredatorState.Recovering || visiblePrey.Count == 0)
                return;

            // Current target lost or none: take the nearest visible prey. The list is
            // sorted by id and the comparison is strict, so ties keep the lowest id.
            int best = 0;
            float bestDistance = (visiblePrey[0].Position - self).sqrMagnitude;
            for (int i = 1; i < visiblePrey.Count; i++)
            {
                float distance = (visiblePrey[i].Position - self).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            targetId = visiblePrey[best].Id;
            lastSeenTarget = visiblePrey[best].Position;
            lastSeenAt = time;
        }

        private void UpdateState(PreySample self, float time, float energy, PredatorSettings settings)
        {
            switch (State)
            {
                case PredatorState.Recovering:
                    if (time - recoveryStartedAt >= settings.RecoverySeconds && energy >= settings.RecoveryEnergyThreshold)
                        State = PredatorState.Exploring;
                    else
                        return;
                    break;

                case PredatorState.Attacking:
                    if (time - attackStartedAt >= settings.AttackDurationSeconds)
                        BeginRecovery(time);
                    return;
            }

            bool targetVisibleNow = targetId.HasValue && lastSeenAt == time;
            bool targetRemembered = targetId.HasValue && time - lastSeenAt <= settings.TargetMemorySeconds;

            if (!targetRemembered)
            {
                targetId = null;
                State = PredatorState.Exploring;
                return;
            }

            if (energy <= 0f)
            {
                BeginRecovery(time);
                return;
            }

            State = PredatorState.Chasing;
            if (targetVisibleNow &&
                energy >= settings.MinEnergyToAttack &&
                (lastSeenTarget - self.Position).sqrMagnitude <= settings.AttackRange * settings.AttackRange)
            {
                State = PredatorState.Attacking;
                attackStartedAt = time;
            }
        }

        private void BeginRecovery(float time)
        {
            targetId = null;
            recoveryStartedAt = time;
            State = PredatorState.Recovering;
        }

        private static Vector3 Avoidance(Vector3 position, IReadOnlyList<Vector3> others, PredatorSettings settings)
        {
            Vector3 push = Vector3.zero;
            for (int i = 0; i < others.Count; i++)
            {
                Vector3 away = position - others[i];
                float distance = away.magnitude;
                if (distance > 1e-5f && distance < settings.AvoidanceRadius)
                    push += away / distance * (1f - distance / settings.AvoidanceRadius);
            }
            return Vector3.ClampMagnitude(push, 1f);
        }
    }
}
