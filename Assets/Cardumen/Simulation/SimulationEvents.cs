using UnityEngine;

namespace Cardumen
{
    public enum SimulationEventType
    {
        EpisodeStarted,
        EpisodeEnded,
        AttackStarted,
        AttackFailed,
        // Raised while the prey is still alive so learners can close their transition.
        Capture
    }

    public enum EpisodeEndReason
    {
        None,
        TimeLimit,
        NoPreyLeft
    }

    public enum AgentType
    {
        Sardine,
        Marlin
    }

    // AgentId: predator for attacks and captures, -1 for episode events.
    // OtherAgentId: captured prey, or the attack target when known (-1 otherwise).
    // Value: seed for EpisodeStarted, (int)EpisodeEndReason for EpisodeEnded,
    // capture distance for Capture.
    public readonly struct SimulationEvent
    {
        public SimulationEvent(SimulationEventType type, int episode, int tick, float time, int agentId, int otherAgentId, float value)
        {
            Type = type;
            Episode = episode;
            Tick = tick;
            Time = time;
            AgentId = agentId;
            OtherAgentId = otherAgentId;
            Value = value;
        }

        public SimulationEventType Type { get; }
        public int Episode { get; }
        public int Tick { get; }
        public float Time { get; }
        public int AgentId { get; }
        public int OtherAgentId { get; }
        public float Value { get; }
    }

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
    }
}
