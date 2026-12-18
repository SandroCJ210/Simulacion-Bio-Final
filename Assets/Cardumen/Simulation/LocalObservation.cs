using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    public enum AgentType
    {
        Sardine,
        Marlin
    }

    // Another agent as seen by the observer during this tick.
    public readonly struct PerceivedAgent
    {
        public PerceivedAgent(int id, AgentType type, Vector3 position, Vector3 velocity, Vector3 forward)
        {
            Id = id;
            Type = type;
            Position = position;
            Velocity = velocity;
            Forward = forward;
        }

        public int Id { get; }
        public AgentType Type { get; }
        public Vector3 Position { get; }
        public Vector3 Velocity { get; }
        public Vector3 Forward { get; }
    }

    // Everything an agent may use to decide, built from the shared snapshot of the
    // tick. Neighbors is a reused buffer: it is only valid during the Decide call.
    public readonly struct LocalObservation
    {
        public LocalObservation(
            int agentId,
            AgentType type,
            Vector3 position,
            Vector3 velocity,
            Vector3 forward,
            float energy,
            float simulationTime,
            bool isDecisionStep,
            IReadOnlyList<PerceivedAgent> neighbors,
            PerceivedAgent? nearestThreat)
        {
            AgentId = agentId;
            Type = type;
            Position = position;
            Velocity = velocity;
            Forward = forward;
            Energy = energy;
            SimulationTime = simulationTime;
            IsDecisionStep = isDecisionStep;
            Neighbors = neighbors;
            NearestThreat = nearestThreat;
        }

        public int AgentId { get; }
        public AgentType Type { get; }
        public Vector3 Position { get; }
        public Vector3 Velocity { get; }
        public Vector3 Forward { get; }
        // Normalized to [0, 1].
        public float Energy { get; }
        public float SimulationTime { get; }
        // True every SimulationConfig.DecisionInterval (0.5 s): time to pick a Q action.
        public bool IsDecisionStep { get; }
        // Sardine: sardines within its perception radius.
        // Marlin: sardines within radius and field of view, plus marlins within radius.
        public IReadOnlyList<PerceivedAgent> Neighbors { get; }
        // Sardine: nearest marlin within PreyThreatRadius, if any. Marlin: always null.
        public PerceivedAgent? NearestThreat { get; }
    }

    // What an agent wants; the simulation applies turn, acceleration, speed and energy limits.
    public readonly struct MovementIntent
    {
        public MovementIntent(Vector3 desiredDirection, float desiredSpeed)
        {
            DesiredDirection = desiredDirection;
            DesiredSpeed = desiredSpeed;
        }

        public Vector3 DesiredDirection { get; }
        // Scene units per second; clamped to [0, BurstSpeed], and to CruiseSpeed with no energy.
        public float DesiredSpeed { get; }
    }

    // Integration seam for sardines. The learning side can supply its own implementation.
    public interface IPreyController
    {
        PreyState State { get; }
        MovementIntent Decide(in LocalObservation observation, Vector3 exploration);
        // Short-term memory only; learned values must survive this call.
        void ResetEpisode();
    }

    // Physical state of a body after a tick, for views and metrics.
    public readonly struct AgentBody
    {
        public AgentBody(Vector3 position, Vector3 forward, float speed, float energy)
        {
            Position = position;
            Forward = forward;
            Speed = speed;
            Energy = energy;
        }

        public Vector3 Position { get; }
        public Vector3 Forward { get; }
        public float Speed { get; }
        public float Energy { get; }
        public Vector3 Velocity => Forward * Speed;
    }
}
