using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Cardumen
{
    // Render-independent simulation core. One Step() advances exactly one fixed tick:
    //   1. snapshot of every active body + spatial grid of live prey
    //   2. every agent decides from that same snapshot (local perception only)
    //   3. limits are applied once (turn, acceleration, speed, energy, volume)
    //   4. buffers swap, then captures are resolved on the new positions
    //   5. episode end is checked
    // Agent ids: prey use 0..PreyCount-1, predators use PreyCount..PreyCount+PredatorCount-1.
    public sealed class SimulationWorld
    {
        private readonly SimulationConfig config;
        private readonly PreyAgent[] prey;
        private readonly PredatorAgent[] predators;
        private readonly bool[] preyAlive;
        private readonly bool[] capturedThisTick;
        private readonly Vector3[] preyPositions;
        private readonly SpatialGrid grid;
        private readonly List<int> queryResults = new List<int>();
        private readonly List<PreySample> sampleBuffer = new List<PreySample>();
        private readonly List<Vector3> predatorBuffer = new List<Vector3>();
        private readonly List<SimulationEvent> events = new List<SimulationEvent>();
        private readonly List<(float distance, int predator, int prey)> captureCandidates =
            new List<(float distance, int predator, int prey)>();

        private AgentBody[] preyBodies;
        private AgentBody[] nextPreyBodies;
        private AgentBody[] predatorBodies;
        private AgentBody[] nextPredatorBodies;
        private Random behaviourRandom;
        private float predatorEnergySpent;
        private bool running;

        // Raised synchronously. A Capture is raised before the prey is marked inactive.
        public event Action<SimulationEvent> EventRaised;

        // preyAgents lets the learning side keep its own agent instances across worlds.
        public SimulationWorld(SimulationConfig config, IReadOnlyList<PreyAgent> preyAgents = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            if (preyAgents != null && preyAgents.Count != config.PreyCount)
                throw new ArgumentException("preyAgents must have PreyCount entries.", nameof(preyAgents));

            prey = new PreyAgent[config.PreyCount];
            for (int i = 0; i < prey.Length; i++)
                prey[i] = preyAgents != null ? preyAgents[i] : new PreyAgent();

            predators = new PredatorAgent[config.PredatorCount];
            for (int i = 0; i < predators.Length; i++)
                predators[i] = new PredatorAgent();

            preyAlive = new bool[prey.Length];
            preyPositions = new Vector3[prey.Length];
            capturedThisTick = new bool[predators.Length];
            preyBodies = new AgentBody[prey.Length];
            nextPreyBodies = new AgentBody[prey.Length];
            predatorBodies = new AgentBody[predators.Length];
            nextPredatorBodies = new AgentBody[predators.Length];

            PreySteeringSettings steering = config.PreySteering;
            grid = new SpatialGrid(Mathf.Max(steering.PerceptionRadius, steering.SeparationRadius));
        }

        public SimulationConfig Config => config;
        public int Episode { get; private set; }
        public int Seed { get; private set; }
        public int Tick { get; private set; }
        public float Time { get; private set; }
        public EpisodeEndReason EndReason { get; private set; }
        // True before the first ResetEpisode and after an episode ends.
        public bool IsEpisodeOver => !running;

        public int PreyCount => prey.Length;
        public int PredatorCount => predators.Length;
        public int AlivePreyCount { get; private set; }
        public int Captures { get; private set; }
        public int AttackAttempts { get; private set; }
        public float PreyEnergySpent { get; private set; }

        public IReadOnlyList<AgentBody> PreyBodies => preyBodies;
        public IReadOnlyList<AgentBody> PredatorBodies => predatorBodies;
        public IReadOnlyList<SimulationEvent> TickEvents => events;

        public bool IsPreyAlive(int index) => preyAlive[index];
        public PreyAgent GetPrey(int index) => prey[index];
        public PredatorAgent GetPredator(int index) => predators[index];
        public int PredatorId(int index) => prey.Length + index;

        // Physical state, short memories and RNG restart from the seed. The agent
        // objects are kept, so anything learned outside them (Q-tables) survives.
        public void ResetEpisode(int episode, int seed)
        {
            Episode = episode;
            Seed = seed;
            Tick = 0;
            Time = 0f;
            EndReason = EpisodeEndReason.None;
            running = true;
            Captures = 0;
            AttackAttempts = 0;
            PreyEnergySpent = 0f;
            predatorEnergySpent = 0f;
            events.Clear();

            // Separate streams: spawning never shifts because of behaviour noise.
            var spawnRandom = new Random(seed);
            behaviourRandom = new Random(unchecked(seed * 486187739 + 1013904223));
            Vector3 spawnExtents = Vector3.Max(Vector3.zero, config.HalfExtents - Vector3.one * config.BoundaryMargin);

            for (int i = 0; i < prey.Length; i++)
            {
                preyBodies[i] = Spawn(spawnRandom, spawnExtents, config.PreyLocomotion.CruiseSpeed);
                preyAlive[i] = true;
                prey[i].Reset();
            }

            for (int i = 0; i < predators.Length; i++)
            {
                predatorBodies[i] = Spawn(spawnRandom, spawnExtents, config.PredatorLocomotion.CruiseSpeed);
                predators[i].Reset();
            }

            AlivePreyCount = prey.Length;
            Raise(SimulationEventType.EpisodeStarted, -1, -1, seed);
        }

        public void Step()
        {
            if (IsEpisodeOver)
                return;

            events.Clear();
            float dt = config.TimeStep;
            float decisionTime = Time;
            Tick++;
            Time = Tick * dt;

            for (int i = 0; i < prey.Length; i++)
                preyPositions[i] = preyBodies[i].Position;
            grid.Build(preyPositions, preyAlive);

            StepPrey(decisionTime, dt);
            StepPredators(decisionTime, dt);

            (preyBodies, nextPreyBodies) = (nextPreyBodies, preyBodies);
            (predatorBodies, nextPredatorBodies) = (nextPredatorBodies, predatorBodies);

            ResolveCaptures();

            if (prey.Length > 0 && AlivePreyCount == 0)
                EndEpisode(EpisodeEndReason.NoPreyLeft);
            else if (Time >= config.MaxEpisodeSeconds - dt * 0.5f)
                EndEpisode(EpisodeEndReason.TimeLimit);
        }

        private void StepPrey(float time, float dt)
        {
            PreySteeringSettings steering = config.PreySteering;
            float queryRadius = Mathf.Max(steering.PerceptionRadius, steering.SeparationRadius);

            for (int i = 0; i < prey.Length; i++)
            {
                AgentBody body = preyBodies[i];
                if (!preyAlive[i])
                {
                    nextPreyBodies[i] = body;
                    continue;
                }

                grid.Query(body.Position, queryRadius, i, queryResults);
                sampleBuffer.Clear();
                for (int k = 0; k < queryResults.Count; k++)
                {
                    AgentBody other = preyBodies[queryResults[k]];
                    sampleBuffer.Add(new PreySample(queryResults[k], other.Position, other.Forward));
                }

                Vector3 exploration = body.Forward + RandomOffset(behaviourRandom) * config.ExplorationNoise;
                Vector3 desired = prey[i].Decide(
                    new PreySample(i, body.Position, body.Forward),
                    sampleBuffer,
                    exploration,
                    steering,
                    config.SocialRules,
                    time,
                    NearestVisiblePredator(body.Position),
                    body.Energy,
                    config.DefaultManeuver);

                LocomotionSettings locomotion = config.PreyLocomotion;
                float targetSpeed = prey[i].State == PreyState.Evading ? locomotion.BurstSpeed : locomotion.CruiseSpeed;
                float spent = 0f;
                nextPreyBodies[i] = Integrate(body, desired, targetSpeed, locomotion, dt, ref spent);
                PreyEnergySpent += spent;
            }
        }

        private void StepPredators(float time, float dt)
        {
            PredatorSettings settings = config.Predator;
            LocomotionSettings locomotion = config.PredatorLocomotion;
            float cosHalfAngle = Mathf.Cos(settings.FieldOfViewHalfAngle * Mathf.Deg2Rad);
            float avoidanceSquared = settings.AvoidanceRadius * settings.AvoidanceRadius;

            for (int j = 0; j < predators.Length; j++)
            {
                AgentBody body = predatorBodies[j];

                grid.Query(body.Position, settings.PerceptionRadius, -1, queryResults);
                sampleBuffer.Clear();
                for (int k = 0; k < queryResults.Count; k++)
                {
                    AgentBody other = preyBodies[queryResults[k]];
                    if (SteeringMath.InFieldOfView(body.Position, body.Forward, other.Position, cosHalfAngle))
                        sampleBuffer.Add(new PreySample(queryResults[k], other.Position, other.Forward));
                }

                predatorBuffer.Clear();
                for (int k = 0; k < predators.Length; k++)
                {
                    if (k != j && (predatorBodies[k].Position - body.Position).sqrMagnitude <= avoidanceSquared)
                        predatorBuffer.Add(predatorBodies[k].Position);
                }

                PredatorAgent agent = predators[j];
                PredatorState before = agent.State;
                int targetBefore = agent.TargetId ?? -1;
                Vector3 exploration = body.Forward + RandomOffset(behaviourRandom) * config.ExplorationNoise;
                Vector3 desired = agent.Decide(
                    new PreySample(PredatorId(j), body.Position, body.Forward),
                    sampleBuffer,
                    predatorBuffer,
                    exploration,
                    settings,
                    time,
                    body.Energy);

                if (before != PredatorState.Attacking && agent.State == PredatorState.Attacking)
                {
                    AttackAttempts++;
                    Raise(SimulationEventType.AttackStarted, PredatorId(j), agent.TargetId ?? -1, 0f);
                }
                else if (before == PredatorState.Attacking && agent.State != PredatorState.Attacking)
                {
                    Raise(SimulationEventType.AttackFailed, PredatorId(j), targetBefore, 0f);
                }

                float targetSpeed;
                switch (agent.State)
                {
                    case PredatorState.Chasing: targetSpeed = settings.ChaseSpeed; break;
                    case PredatorState.Attacking: targetSpeed = locomotion.BurstSpeed; break;
                    case PredatorState.Recovering: targetSpeed = settings.RecoverSpeed; break;
                    default: targetSpeed = locomotion.CruiseSpeed; break;
                }

                nextPredatorBodies[j] = Integrate(body, desired, targetSpeed, locomotion, dt, ref predatorEnergySpent);
            }
        }

        // Only attacking predators can capture. Each prey is captured once and each
        // predator captures at most one prey per tick; closest pairs win, then lower ids.
        private void ResolveCaptures()
        {
            captureCandidates.Clear();
            for (int j = 0; j < predators.Length; j++)
            {
                capturedThisTick[j] = false;
                if (predators[j].State != PredatorState.Attacking)
                    continue;

                for (int i = 0; i < prey.Length; i++)
                {
                    if (!preyAlive[i])
                        continue;

                    float distance = SteeringMath.ClosestApproach(
                        nextPredatorBodies[j].Position, predatorBodies[j].Position,
                        nextPreyBodies[i].Position, preyBodies[i].Position);
                    if (distance <= config.CaptureRadius)
                        captureCandidates.Add((distance, j, i));
                }
            }

            if (captureCandidates.Count == 0)
                return;

            captureCandidates.Sort();
            foreach ((float distance, int j, int i) in captureCandidates)
            {
                if (!preyAlive[i] || capturedThisTick[j])
                    continue;

                Raise(SimulationEventType.Capture, PredatorId(j), i, distance);
                preyAlive[i] = false;
                capturedThisTick[j] = true;
                AlivePreyCount--;
                Captures++;
                predators[j].NotifyCapture(Time);
            }
        }

        private AgentBody Integrate(AgentBody body, Vector3 desired, float targetSpeed, LocomotionSettings locomotion, float dt, ref float energySpent)
        {
            desired += SteeringMath.Containment(body.Position, config.HalfExtents, config.BoundaryMargin) * config.ContainmentWeight;
            Vector3 direction = desired.sqrMagnitude > 1e-6f ? desired.normalized : body.Forward;
            Vector3 forward = SteeringMath.RotateTowards(body.Forward, direction, locomotion.TurnRadiansPerSecond * dt);

            float maxSpeed = Mathf.Max(locomotion.CruiseSpeed, locomotion.BurstSpeed);
            if (body.Energy <= 0f)
                targetSpeed = Mathf.Min(targetSpeed, locomotion.CruiseSpeed);
            float speed = Mathf.MoveTowards(body.Speed, Mathf.Clamp(targetSpeed, 0f, maxSpeed), locomotion.Acceleration * dt);

            float burstRange = locomotion.BurstSpeed - locomotion.CruiseSpeed;
            float exertion = burstRange > 1e-5f ? Mathf.Clamp01((speed - locomotion.CruiseSpeed) / burstRange) : 0f;
            float energy = body.Energy;
            if (exertion > 0f)
            {
                float cost = Mathf.Min(energy, locomotion.EffortEnergyPerSecond * exertion * dt);
                energy -= cost;
                energySpent += cost;
            }
            else
            {
                energy = Mathf.Min(1f, energy + locomotion.RecoveryEnergyPerSecond * dt);
            }

            Vector3 position = SteeringMath.ClampToVolume(body.Position + forward * (speed * dt), config.HalfExtents);
            return new AgentBody(position, forward, speed, energy);
        }

        private Vector3? NearestVisiblePredator(Vector3 position)
        {
            Vector3? nearest = null;
            float bestSquared = config.PreyThreatRadius * config.PreyThreatRadius;
            for (int j = 0; j < predatorBodies.Length; j++)
            {
                float distanceSquared = (predatorBodies[j].Position - position).sqrMagnitude;
                if (distanceSquared <= bestSquared)
                {
                    bestSquared = distanceSquared;
                    nearest = predatorBodies[j].Position;
                }
            }
            return nearest;
        }

        private void EndEpisode(EpisodeEndReason reason)
        {
            EndReason = reason;
            running = false;
            Raise(SimulationEventType.EpisodeEnded, -1, -1, (int)reason);
        }

        private void Raise(SimulationEventType type, int agentId, int otherAgentId, float value)
        {
            var simulationEvent = new SimulationEvent(type, Episode, Tick, Time, agentId, otherAgentId, value);
            events.Add(simulationEvent);
            EventRaised?.Invoke(simulationEvent);
        }

        private static AgentBody Spawn(Random random, Vector3 extents, float speed)
        {
            Vector3 position = Vector3.Scale(RandomOffset(random), extents);
            Vector3 forward = RandomOffset(random).normalized;
            return new AgentBody(position, forward == Vector3.zero ? Vector3.forward : forward, speed, 1f);
        }

        private static Vector3 RandomOffset(Random random)
        {
            return new Vector3(
                (float)(2 * random.NextDouble() - 1),
                (float)(2 * random.NextDouble() - 1),
                (float)(2 * random.NextDouble() - 1));
        }
    }
}
