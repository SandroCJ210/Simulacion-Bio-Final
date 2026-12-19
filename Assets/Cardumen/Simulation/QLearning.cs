using System;
using UnityEngine;
using Random = System.Random;

namespace Cardumen
{
    [Serializable]
    public sealed class QLearningSettings
    {
        [Range(0f, 1f)] public float Alpha = 0.2f;
        [Range(0f, 1f)] public float Gamma = 0.95f;
        [Range(0f, 1f)] public float Epsilon = 0.2f;
        [Range(0f, 1f)] public float NearThreatFraction = 0.5f;
        [Min(1)] public int MediumDensity = 2;
        [Min(1)] public int HighDensity = 6;
        [Range(0f, 1f)] public float EnergyThreshold = 0.3f;
        [Min(0f)] public float LowCohesionMultiplier = 0.25f;
        [Min(0f)] public float HighCohesionMultiplier = 2f;
        [Min(0f)] public float SurvivalPerSecond = 0.1f;
        [Min(0f)] public float CapturePenalty = 10f;
        [Min(0f)] public float EnergyWeight = 1f;
        [Min(0f)] public float ContactPenalty = 0.15f;
        public bool ClosingState;
        [Min(0f)] public float DangerWeight;
        public bool VariableBurst;
        [Min(0)] public int DecayEpisodes;
        [Range(0f, 1f)] public float FinalAlpha = 0.05f;
        [Range(0f, 1f)] public float FinalEpsilon = 0.02f;

        public int States => ClosingState ? 150 : QState.StateCount;
        public int Actions => VariableBurst ? 18 : QState.ActionCount;
        public float Scheduled(float initial, float final, int episode) =>
            DecayEpisodes > 0 ? Mathf.Lerp(initial, final, Mathf.Clamp01(episode / (float)DecayEpisodes)) : initial;
    }

    public static class QState
    {
        public const int StateCount = 78;
        public const int ActionCount = 9;

        public static int Encode(in LocalObservation observation, Vector3? threat, SimulationConfig config)
        {
            QLearningSettings settings = config.Learning;
            int neighbors = 0;
            float radiusSquared = config.PreySteering.PerceptionRadius * config.PreySteering.PerceptionRadius;
            for (int i = 0; i < observation.Neighbors.Count; i++)
            {
                PerceivedAgent other = observation.Neighbors[i];
                if (other.Type == AgentType.Sardine && other.Id != observation.AgentId &&
                    (other.Position - observation.Position).sqrMagnitude <= radiusSquared)
                    neighbors++;
            }
            int density = neighbors >= settings.HighDensity ? 2 : neighbors >= settings.MediumDensity ? 1 : 0;
            int energy = observation.Energy < settings.EnergyThreshold ? 0 : 1;
            int threatCode = 0;
            if (threat.HasValue)
            {
                Vector3 offset = threat.Value - observation.Position;
                bool near = offset.magnitude <= config.PreyThreatRadius * settings.NearThreatFraction;
                threatCode = 1 + (near ? 6 : 0) + Sector(offset, observation.Forward);
                if (settings.ClosingState && observation.NearestThreat.HasValue &&
                    Vector3.Dot(observation.Velocity - observation.NearestThreat.Value.Velocity, offset) > 0f)
                    threatCode += 12;
            }
            return (threatCode * 3 + density) * 2 + energy;
        }

        // Dominant component in the fish's own forward/right/up reference frame.
        private static int Sector(Vector3 offset, Vector3 forward)
        {
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            if (right.sqrMagnitude < 1e-6f)
                right = Vector3.Cross(Vector3.forward, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right);
            float z = Vector3.Dot(offset, forward);
            float x = Vector3.Dot(offset, right);
            float y = Vector3.Dot(offset, up);
            if (Mathf.Abs(z) >= Mathf.Abs(x) && Mathf.Abs(z) >= Mathf.Abs(y))
                return z >= 0f ? 0 : 1;
            if (Mathf.Abs(x) >= Mathf.Abs(y))
                return x >= 0f ? 2 : 3;
            return y >= 0f ? 4 : 5;
        }

        public static bool HasThreat(int state) => state >= 6;
    }

    public sealed class QTable
    {
        private readonly float[] values;
        public int States { get; }
        public int Actions { get; }
        public QTable(int states = QState.StateCount, int actions = QState.ActionCount)
        {
            States = states;
            Actions = actions;
            values = new float[states * actions];
        }
        public float Get(int state, int action) => values[state * Actions + action];
        public float[] CopyValues() => (float[])values.Clone();
        internal void Restore(float[] source) => Array.Copy(source, values, values.Length);
        internal void Clear() => Array.Clear(values, 0, values.Length);

        public int Select(int state, float epsilon, Random random)
        {
            int step = QState.HasThreat(state) ? 1 : 3;
            int limit = QState.HasThreat(state) ? Actions : QState.ActionCount;
            if (epsilon > 0f && random.NextDouble() < epsilon)
                return random.Next(limit / step) * step;
            int best = 0;
            int ties = 1;
            for (int action = step; action < limit; action += step)
            {
                if (Get(state, action) > Get(state, best))
                {
                    best = action;
                    ties = 1;
                }
                else if (Get(state, action) == Get(state, best) && random.Next(++ties) == 0)
                    best = action;
            }
            return best;
        }

        public void Update(int state, int action, float reward, int? nextState, float alpha, float gamma)
        {
            float future = 0f;
            if (nextState.HasValue)
            {
                int next = nextState.Value;
                future = Get(next, 0);
                int step = QState.HasThreat(next) ? 1 : 3;
                int limit = QState.HasThreat(next) ? Actions : QState.ActionCount;
                for (int a = step; a < limit; a += step)
                    future = Mathf.Max(future, Get(next, a));
            }
            int index = state * Actions + action;
            values[index] += alpha * (reward + gamma * future - values[index]);
        }
    }
}
