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

    // Fixed-rule marlin (no learning). It only knows what its LocalObservation holds:
    // sardines already filtered by radius and field of view, and nearby marlins.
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

        public MovementIntent Decide(
            in LocalObservation observation,
            Vector3 exploration,
            PredatorSettings settings,
            LocomotionSettings locomotion)
        {
            float time = observation.SimulationTime;
            RememberTarget(observation.Position, observation.Neighbors, time);
            UpdateState(observation.Position, time, observation.Energy, settings);

            Vector3 heading;
            if ((State == PredatorState.Chasing || State == PredatorState.Attacking) && targetId.HasValue)
            {
                Vector3 toTarget = lastSeenTarget - observation.Position;
                heading = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : observation.Forward;
            }
            else
            {
                heading = exploration.normalized * settings.ExplorationWeight;
            }

            heading += Avoidance(observation.Position, observation.Neighbors, settings) * settings.AvoidanceWeight;
            Vector3 direction = heading.sqrMagnitude > 1e-6f ? heading.normalized : observation.Forward;
            return new MovementIntent(direction, SpeedFor(State, settings, locomotion));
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

        private void RememberTarget(Vector3 self, IReadOnlyList<PerceivedAgent> neighbors, float time)
        {
            if (targetId.HasValue)
            {
                for (int i = 0; i < neighbors.Count; i++)
                {
                    if (neighbors[i].Type == AgentType.Sardine && neighbors[i].Id == targetId.Value)
                    {
                        lastSeenTarget = neighbors[i].Position;
                        lastSeenAt = time;
                        return;
                    }
                }
            }

            // Mid-attack the marlin stays committed to its lunge.
            if (State == PredatorState.Attacking || State == PredatorState.Recovering)
                return;

            // Current target lost or none: take the nearest visible sardine. The list is
            // sorted by id and the comparison is strict, so ties keep the lowest id.
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (neighbors[i].Type != AgentType.Sardine)
                    continue;

                float distance = (neighbors[i].Position - self).sqrMagnitude;
                if (distance < bestDistance)
                {
                    best = i;
                    bestDistance = distance;
                }
            }

            if (best < 0)
                return;

            targetId = neighbors[best].Id;
            lastSeenTarget = neighbors[best].Position;
            lastSeenAt = time;
        }

        private void UpdateState(Vector3 self, float time, float energy, PredatorSettings settings)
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
                (lastSeenTarget - self).sqrMagnitude <= settings.AttackRange * settings.AttackRange)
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

        private static float SpeedFor(PredatorState state, PredatorSettings settings, LocomotionSettings locomotion)
        {
            switch (state)
            {
                case PredatorState.Chasing: return settings.ChaseSpeed;
                case PredatorState.Attacking: return locomotion.BurstSpeed;
                case PredatorState.Recovering: return settings.RecoverSpeed;
                default: return locomotion.CruiseSpeed;
            }
        }

        private static Vector3 Avoidance(Vector3 position, IReadOnlyList<PerceivedAgent> neighbors, PredatorSettings settings)
        {
            Vector3 push = Vector3.zero;
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (neighbors[i].Type != AgentType.Marlin)
                    continue;

                Vector3 away = position - neighbors[i].Position;
                float distance = away.magnitude;
                if (distance > 1e-5f && distance < settings.AvoidanceRadius)
                    push += away / distance * (1f - distance / settings.AvoidanceRadius);
            }
            return Vector3.ClampMagnitude(push, 1f);
        }
    }
}
