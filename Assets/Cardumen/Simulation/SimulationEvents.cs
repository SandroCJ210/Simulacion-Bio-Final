namespace Cardumen
{
    public enum RunMode
    {
        Train,
        Evaluate
    }

    public enum EpisodeEndReason
    {
        None,
        TimeLimit,
        NoPreyLeft
    }

    public enum AttackOutcome
    {
        Started,
        Failed
    }

    // Every event carries the episode, the tick it happened in and the simulation time
    // at the end of that tick.

    public readonly struct EpisodeStartedEvent
    {
        public EpisodeStartedEvent(int episode, int seed, RunMode mode, Scenario scenario)
        {
            Episode = episode;
            Seed = seed;
            Mode = mode;
            Scenario = scenario;
        }

        public int Episode { get; }
        public int Seed { get; }
        public RunMode Mode { get; }
        public Scenario Scenario { get; }
    }

    public readonly struct EpisodeEndedEvent
    {
        public EpisodeEndedEvent(int episode, int seed, RunMode mode, int tick, float time, EpisodeEndReason reason)
        {
            Episode = episode;
            Seed = seed;
            Mode = mode;
            Tick = tick;
            Time = time;
            Reason = reason;
        }

        public int Episode { get; }
        public int Seed { get; }
        public RunMode Mode { get; }
        public int Tick { get; }
        public float Time { get; }
        public EpisodeEndReason Reason { get; }
    }

    // Raised once per sardine, while it is still alive, before it is retired.
    public readonly struct CaptureEvent
    {
        public CaptureEvent(int episode, int tick, float time, int predatorId, int preyId)
        {
            Episode = episode;
            Tick = tick;
            Time = time;
            PredatorId = predatorId;
            PreyId = preyId;
        }

        public int Episode { get; }
        public int Tick { get; }
        public float Time { get; }
        public int PredatorId { get; }
        public int PreyId { get; }
    }

    // Raised when two bodies start touching (not every tick they stay in contact).
    public readonly struct ContactEvent
    {
        public ContactEvent(int episode, int tick, float time, int agentA, int agentB, float magnitude)
        {
            Episode = episode;
            Tick = tick;
            Time = time;
            AgentA = agentA;
            AgentB = agentB;
            Magnitude = magnitude;
        }

        public int Episode { get; }
        public int Tick { get; }
        public float Time { get; }
        public int AgentA { get; }
        public int AgentB { get; }
        // Relative speed at the moment of contact.
        public float Magnitude { get; }
    }

    // Net signed change of normalized energy since the previous EnergyChanged of that
    // agent. Raised for each active agent at the end of every decision interval, for a
    // sardine right before its CaptureEvent, and for everyone before EpisodeEnded.
    public readonly struct EnergyChangedEvent
    {
        public EnergyChangedEvent(int episode, int tick, float time, int agentId, float delta)
        {
            Episode = episode;
            Tick = tick;
            Time = time;
            AgentId = agentId;
            Delta = delta;
        }

        public int Episode { get; }
        public int Tick { get; }
        public float Time { get; }
        public int AgentId { get; }
        public float Delta { get; }
    }

    // For metrics (attempts and success rate). A successful attack ends in a CaptureEvent.
    public readonly struct AttackEvent
    {
        public AttackEvent(int episode, int tick, float time, int predatorId, int targetId, AttackOutcome outcome)
        {
            Episode = episode;
            Tick = tick;
            Time = time;
            PredatorId = predatorId;
            TargetId = targetId;
            Outcome = outcome;
        }

        public int Episode { get; }
        public int Tick { get; }
        public float Time { get; }
        public int PredatorId { get; }
        // -1 when the predator had no remembered target.
        public int TargetId { get; }
        public AttackOutcome Outcome { get; }
    }
}
