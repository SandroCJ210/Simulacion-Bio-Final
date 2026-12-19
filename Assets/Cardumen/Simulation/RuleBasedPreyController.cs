using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    // Bridge between the LocalObservation contract and Persona 1's PreyAgent, with a
    // fixed maneuver (scenarios A and B). The Q-Learning controller replaces it in C.
    public sealed class RuleBasedPreyController : IPreyController
    {
        private readonly SimulationConfig config;
        private readonly List<PreySample> neighbors = new List<PreySample>();

        public RuleBasedPreyController(SimulationConfig config)
        {
            this.config = config;
        }

        public PreyAgent Agent { get; } = new PreyAgent();
        public PreyState State => Agent.State;

        public MovementIntent Decide(in LocalObservation observation, Vector3 exploration)
        {
            MovementIntent intent = Decide(observation, exploration, config.DefaultManeuver, config.PreySteering.CohesionWeight);
            if (State == PreyState.Evading && config.FixedEvasionBurstFraction != 1f)
                return new MovementIntent(intent.DesiredDirection,
                    Mathf.Lerp(config.PreyLocomotion.CruiseSpeed, intent.DesiredSpeed, config.FixedEvasionBurstFraction));
            return intent;
        }

        internal MovementIntent Decide(in LocalObservation observation, Vector3 exploration,
            EvasionManeuver maneuver, float cohesionWeight)
        {
            neighbors.Clear();
            for (int i = 0; i < observation.Neighbors.Count; i++)
            {
                PerceivedAgent other = observation.Neighbors[i];
                if (other.Type == AgentType.Sardine)
                    neighbors.Add(new PreySample(other.Id, other.Position, other.Forward));
            }

            Vector3? threat = observation.NearestThreat.HasValue ? observation.NearestThreat.Value.Position : (Vector3?)null;
            Vector3 direction = Agent.Decide(
                new PreySample(observation.AgentId, observation.Position, observation.Forward),
                neighbors,
                exploration,
                config.PreySteering,
                config.SocialRules,
                observation.SimulationTime,
                threat,
                observation.Energy,
                maneuver,
                cohesionWeight);

            LocomotionSettings locomotion = config.PreyLocomotion;
            float speed = Agent.State == PreyState.Evading ? locomotion.BurstSpeed : locomotion.CruiseSpeed;
            return new MovementIntent(direction, speed);
        }

        public void ResetEpisode() => Agent.Reset();
    }
}
