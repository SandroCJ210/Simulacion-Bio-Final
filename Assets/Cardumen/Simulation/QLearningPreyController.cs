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
        private float alpha;
        private float epsilon;

        public QLearningPreyController(SimulationConfig config)
        {
            this.config = config;
            steering = new RuleBasedPreyController(config);
            Table = new QTable(config.Learning.States, config.Learning.Actions);
        }

        public QTable Table { get; }
        public PreyState State => steering.State;
        public int CurrentAction => action;
        public long Updates { get; private set; }
        public float EpisodeReward { get; private set; }

        internal void BeginEpisode(EpisodeStartedEvent episode, int agentId)
        {
            mode = episode.Mode;
            alpha = config.Learning.Scheduled(config.Learning.Alpha, config.Learning.FinalAlpha, episode.Episode);
            epsilon = mode == RunMode.Train
                ? config.Learning.Scheduled(config.Learning.Epsilon, config.Learning.FinalEpsilon, episode.Episode) : 0f;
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
                action = Table.Select(state, epsilon, random);
                startedAt = observation.SimulationTime;
                pending = true;
            }

            // Keep the selected cohesion and evasion mode until the next decision.
            if (pending && config.Learning.DangerWeight > 0f && observation.NearestThreat.HasValue)
            {
                float proximity = 1f - Mathf.Clamp01(Vector3.Distance(observation.Position,
                    observation.NearestThreat.Value.Position) / Mathf.Max(0.001f, config.PreyThreatRadius));
                reward -= config.Learning.DangerWeight * proximity * proximity * config.TimeStep;
            }
            int strategy = action % 9;
            float multiplier = strategy / 3 == 0 ? config.Learning.LowCohesionMultiplier :
                strategy / 3 == 1 ? 1f : config.Learning.HighCohesionMultiplier;
            MovementIntent intent = steering.Decide(observation, exploration, (EvasionManeuver)(strategy % 3),
                config.PreySteering.CohesionWeight * multiplier);
            if (action >= 9 && State == PreyState.Evading)
                return new MovementIntent(intent.DesiredDirection,
                    Mathf.Lerp(config.PreyLocomotion.CruiseSpeed, intent.DesiredSpeed, 0.5f));
            return intent;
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
                Table.Update(state, action, reward, nextState, alpha, config.Learning.Gamma);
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
