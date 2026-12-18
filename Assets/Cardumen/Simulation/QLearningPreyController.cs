using System;
using UnityEngine;
using Random = System.Random;

namespace Cardumen
{
    public sealed class QLearningPreyController : IPreyController
    {
        private readonly SimulationConfig config;
        private readonly RuleBasedPreyController steering;
        private Random random;
        private RunMode mode;
        private bool pending;
        private int state;
        private int action;
        private float startedAt;
        private float reward;

        public QLearningPreyController(SimulationConfig config)
        {
            this.config = config;
            steering = new RuleBasedPreyController(config);
        }

        public QTable Table { get; } = new QTable();
        public PreyState State => steering.State;
        public int CurrentAction => action;
        public long Updates { get; private set; }
        public float EpisodeReward { get; private set; }

        internal void BeginEpisode(EpisodeStartedEvent episode, int agentId)
        {
            mode = episode.Mode;
            random = new Random(unchecked(episode.Seed * 486187739 + agentId * 16777619 + 83492791));
        }

        public MovementIntent Decide(in LocalObservation observation, Vector3 exploration)
        {
            if (observation.IsDecisionStep)
            {
                Vector3? threat = observation.NearestThreat?.Position ??
                    steering.Agent.RememberedThreat(observation.SimulationTime, config.PreySteering.ThreatMemorySeconds);
                int next = QState.Encode(observation, threat, config);
                CloseTransition(observation.SimulationTime, next);
                state = next;
                action = Table.Select(state, mode == RunMode.Train ? config.Learning.Epsilon : 0f, random);
                startedAt = observation.SimulationTime;
                pending = true;
            }

            // Keep the selected cohesion and evasion mode until the next decision.
            float multiplier = action / 3 == 0 ? config.Learning.LowCohesionMultiplier :
                action / 3 == 1 ? 1f : config.Learning.HighCohesionMultiplier;
            return steering.Decide(observation, exploration, (EvasionManeuver)(action % 3),
                config.PreySteering.CohesionWeight * multiplier);
        }

        internal void EnergyChanged(float delta)
        {
            if (pending)
                reward -= Mathf.Max(0f, -delta) * config.Learning.EnergyWeight;
        }

        internal void Contact()
        {
            if (pending)
                reward -= config.Learning.ContactPenalty;
        }

        internal void Captured(float time)
        {
            if (!pending)
                return;
            reward -= config.Learning.CapturePenalty;
            CloseTransition(time, null);
        }

        internal void EndEpisode(float time) => CloseTransition(time, null);

        private void CloseTransition(float time, int? nextState)
        {
            if (!pending)
                return;
            reward += Mathf.Max(0f, time - startedAt) * config.Learning.SurvivalPerSecond;
            EpisodeReward += reward;
            if (mode == RunMode.Train)
            {
                Table.Update(state, action, reward, nextState, config.Learning.Alpha, config.Learning.Gamma);
                Updates++;
            }
            reward = 0f;
            pending = false;
        }

        public void ResetEpisode()
        {
            steering.ResetEpisode();
            pending = false;
            action = 0;
            reward = 0f;
            EpisodeReward = 0f;
        }

        internal void RestoreLearning(float[] values, long updates)
        {
            Table.Restore(values);
            Updates = updates;
        }

        internal void ClearLearning()
        {
            Table.Clear();
            Updates = 0;
        }
    }
}
