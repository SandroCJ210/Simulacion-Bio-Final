using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Cardumen
{
    // Render-independent simulation core. One Step() advances exactly one fixed tick:
    //   1. every agent gets a LocalObservation built from the same snapshot
    //   2. each returns a MovementIntent; limits are applied once (turn, acceleration,
    //      speed, energy, volume) into the next buffer
    //   3. buffers swap; captures resolve (EnergyChanged + Capture before retiring)
    //   4. grid is rebuilt on the new snapshot; new contacts are reported
    //   5. at the end of each decision interval, EnergyChanged for every active agent
    //   6. episode end is checked (final EnergyChanged, then EpisodeEnded)
    // Agent ids: sardines 0..PreyCount-1, marlins PreyCount..PreyCount+PredatorCount-1.
    public sealed class SimulationWorld
    {
        private readonly SimulationConfig config;
        private readonly IPreyController[] prey;
        private readonly PredatorAgent[] predators;
        private readonly bool[] preyAlive;
        private readonly bool[] capturedThisTick;
        private readonly float[] preyEnergyPending;
        private readonly float[] predatorEnergyPending;
        private readonly Vector3[] preyPositions;
        private readonly SpatialGrid grid;
        private readonly int ticksPerDecision;
        private readonly List<int> queryResults = new List<int>();
        private readonly List<PerceivedAgent> perceived = new List<PerceivedAgent>();
        private readonly List<(float distance, int predator, int prey)> captureCandidates =
            new List<(float distance, int predator, int prey)>();
        private HashSet<long> contacts = new HashSet<long>();
        private HashSet<long> previousContacts = new HashSet<long>();

        private AgentBody[] preyBodies;
        private AgentBody[] nextPreyBodies;
        private AgentBody[] predatorBodies;
        private AgentBody[] nextPredatorBodies;
        private Random behaviourRandom;
        private bool running;

        // All raised synchronously during ResetEpisode/Step.
        public event Action<EpisodeStartedEvent> EpisodeStarted;
        public event Action<EpisodeEndedEvent> EpisodeEnded;
        public event Action<CaptureEvent> Captured;
        public event Action<ContactEvent> Contact;
        public event Action<EnergyChangedEvent> EnergyChanged;
        public event Action<AttackEvent> Attack;

        // preyControllers lets the learning side keep its own controllers (and Q-tables)
        // across episodes. By default scenario C learns and A/B use fixed controllers.
        public SimulationWorld(SimulationConfig config, IReadOnlyList<IPreyController> preyControllers = null)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            if (preyControllers != null && preyControllers.Count != config.PreyCount)
                throw new ArgumentException("preyControllers must have PreyCount entries.", nameof(preyControllers));

            prey = new IPreyController[config.PreyCount];
            for (int i = 0; i < prey.Length; i++)
            {
                prey[i] = preyControllers != null ? preyControllers[i] :
                    config.UsesLearning ? (IPreyController)new QLearningPreyController(config) : new RuleBasedPreyController(config);
                if (!config.UsesLearning && prey[i] is QLearningPreyController)
                    throw new ArgumentException("Q-Learning controllers require scenario C.", nameof(preyControllers));
            }

            if (config.UsesLearning)
                ConnectLearningEvents();

            predators = new PredatorAgent[config.PredatorCount];
            for (int i = 0; i < predators.Length; i++)
                predators[i] = new PredatorAgent();

            preyAlive = new bool[prey.Length];
            preyPositions = new Vector3[prey.Length];
            preyEnergyPending = new float[prey.Length];
            predatorEnergyPending = new float[predators.Length];
            capturedThisTick = new bool[predators.Length];
            preyBodies = new AgentBody[prey.Length];
            nextPreyBodies = new AgentBody[prey.Length];
            predatorBodies = new AgentBody[predators.Length];
            nextPredatorBodies = new AgentBody[predators.Length];

            PreySteeringSettings steering = config.PreySteering;
            grid = new SpatialGrid(Mathf.Max(steering.PerceptionRadius, steering.SeparationRadius));
            ticksPerDecision = config.TicksPerDecision;
        }

        public SimulationConfig Config => config;
        public int Episode { get; private set; }
        public int Seed { get; private set; }
        public RunMode Mode { get; private set; }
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
        public int ContactCount { get; private set; }
        // Energy consumed by sardines this episode (recovery not subtracted).
        public float PreyEnergySpent { get; private set; }

        public IReadOnlyList<AgentBody> PreyBodies => preyBodies;
        public IReadOnlyList<AgentBody> PredatorBodies => predatorBodies;

        public bool IsPreyAlive(int index) => preyAlive[index];
        public IPreyController GetPrey(int index) => prey[index];
        public PredatorAgent GetPredator(int index) => predators[index];
        public int PredatorId(int index) => prey.Length + index;

        private QLearningPreyController LearningPrey(int id)
        {
            return id >= 0 && id < prey.Length ? prey[id] as QLearningPreyController : null;
        }

        private void ConnectLearningEvents()
        {
            EpisodeStarted += e =>
            {
                for (int i = 0; i < prey.Length; i++)
                    LearningPrey(i)?.BeginEpisode(e, i);
            };
            EnergyChanged += e => LearningPrey(e.AgentId)?.EnergyChanged(e.Delta);
            Contact += e =>
            {
                LearningPrey(e.AgentA)?.Contact();
                LearningPrey(e.AgentB)?.Contact();
            };
            Captured += e => LearningPrey(e.PreyId)?.Captured(e.Time);
            EpisodeEnded += e =>
            {
                for (int i = 0; i < prey.Length; i++)
                    LearningPrey(i)?.EndEpisode(e.Time);
            };
        }

        // Physical state, short memories and RNG restart from the seed. Controllers are
        // kept, so anything learned inside them survives.
        public void ResetEpisode(int episode, int seed, RunMode mode = RunMode.Train)
        {
            Episode = episode;
            Seed = seed;
            Mode = mode;
            Tick = 0;
            Time = 0f;
            EndReason = EpisodeEndReason.None;
            running = true;
            Captures = 0;
            AttackAttempts = 0;
            ContactCount = 0;
            PreyEnergySpent = 0f;

            // Separate streams: spawning never shifts because of behaviour noise.
            var spawnRandom = new Random(seed);
            behaviourRandom = new Random(unchecked(seed * 486187739 + 1013904223));
            Vector3 spawnExtents = Vector3.Max(Vector3.zero, config.HalfExtents - Vector3.one * config.BoundaryMargin);

            for (int i = 0; i < prey.Length; i++)
            {
                preyBodies[i] = Spawn(spawnRandom, spawnExtents, config.PreyLocomotion.CruiseSpeed);
                preyAlive[i] = true;
                preyEnergyPending[i] = 0f;
                prey[i].ResetEpisode();
            }

            for (int i = 0; i < predators.Length; i++)
            {
                predatorBodies[i] = Spawn(spawnRandom, spawnExtents, config.PredatorLocomotion.CruiseSpeed);
                predatorEnergyPending[i] = 0f;
                predators[i].Reset();
            }

            AlivePreyCount = prey.Length;
            RebuildGrid();
            // Overlaps present at spawn are not reported as new contacts.
            DetectContacts(false);
            EpisodeStarted?.Invoke(new EpisodeStartedEvent(episode, seed, mode, config.Scenario));
        }

        public void Step()
        {
            if (IsEpisodeOver)
                return;

            float dt = config.TimeStep;
            float decisionTime = Time;
            bool decisionStep = Tick % ticksPerDecision == 0;
            Tick++;
            Time = Tick * dt;

            StepPrey(decisionTime, decisionStep, dt);
            StepPredators(decisionTime, decisionStep, dt);

            (preyBodies, nextPreyBodies) = (nextPreyBodies, preyBodies);
            (predatorBodies, nextPredatorBodies) = (nextPredatorBodies, predatorBodies);

            ResolveCaptures();
            RebuildGrid();
            DetectContacts(true);

            EpisodeEndReason reason = EpisodeEndReason.None;
            if (prey.Length > 0 && AlivePreyCount == 0)
                reason = EpisodeEndReason.NoPreyLeft;
            else if (Time >= config.MaxEpisodeSeconds - dt * 0.5f)
                reason = EpisodeEndReason.TimeLimit;

            if (Tick % ticksPerDecision == 0 || reason != EpisodeEndReason.None)
                FlushEnergy();

            if (reason != EpisodeEndReason.None)
            {
                EndReason = reason;
                running = false;
                EpisodeEnded?.Invoke(new EpisodeEndedEvent(Episode, Seed, Mode, Tick, Time, reason));
            }
        }

        private void StepPrey(float time, bool decisionStep, float dt)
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
                perceived.Clear();
                for (int k = 0; k < queryResults.Count; k++)
                    perceived.Add(Perceive(queryResults[k], AgentType.Sardine, preyBodies[queryResults[k]]));

                var observation = new LocalObservation(
                    i, AgentType.Sardine, body.Position, body.Velocity, body.Forward, body.Energy,
                    time, decisionStep, perceived, NearestThreat(body.Position));

                Vector3 exploration = body.Forward + RandomOffset(behaviourRandom) * config.ExplorationNoise;
                MovementIntent intent = prey[i].Decide(observation, exploration);

                float spent = 0f;
                nextPreyBodies[i] = Integrate(body, intent, config.PreyLocomotion, dt, ref spent);
                PreyEnergySpent += spent;
                preyEnergyPending[i] += nextPreyBodies[i].Energy - body.Energy;
            }
        }

        private void StepPredators(float time, bool decisionStep, float dt)
        {
            PredatorSettings settings = config.Predator;
            LocomotionSettings locomotion = config.PredatorLocomotion;
            float cosHalfAngle = Mathf.Cos(settings.FieldOfViewHalfAngle * Mathf.Deg2Rad);
            float radiusSquared = settings.PerceptionRadius * settings.PerceptionRadius;

            for (int j = 0; j < predators.Length; j++)
            {
                AgentBody body = predatorBodies[j];

                // Sardines need radius and field of view; other marlins only radius.
                grid.Query(body.Position, settings.PerceptionRadius, -1, queryResults);
                perceived.Clear();
                for (int k = 0; k < queryResults.Count; k++)
                {
                    AgentBody other = preyBodies[queryResults[k]];
                    if (SteeringMath.InFieldOfView(body.Position, body.Forward, other.Position, cosHalfAngle))
                        perceived.Add(Perceive(queryResults[k], AgentType.Sardine, other));
                }
                for (int k = 0; k < predators.Length; k++)
                {
                    if (k != j && (predatorBodies[k].Position - body.Position).sqrMagnitude <= radiusSquared)
                        perceived.Add(Perceive(PredatorId(k), AgentType.Marlin, predatorBodies[k]));
                }

                var observation = new LocalObservation(
                    PredatorId(j), AgentType.Marlin, body.Position, body.Velocity, body.Forward, body.Energy,
                    time, decisionStep, perceived, null);

                PredatorAgent agent = predators[j];
                PredatorState before = agent.State;
                int targetBefore = agent.TargetId ?? -1;
                Vector3 exploration = body.Forward + RandomOffset(behaviourRandom) * config.ExplorationNoise;
                MovementIntent intent = agent.Decide(observation, exploration, settings, locomotion);

                if (before != PredatorState.Attacking && agent.State == PredatorState.Attacking)
                {
                    AttackAttempts++;
                    Attack?.Invoke(new AttackEvent(Episode, Tick, Time, PredatorId(j), agent.TargetId ?? -1, AttackOutcome.Started));
                }
                else if (before == PredatorState.Attacking && agent.State != PredatorState.Attacking)
                {
                    Attack?.Invoke(new AttackEvent(Episode, Tick, Time, PredatorId(j), targetBefore, AttackOutcome.Failed));
                }

                float unused = 0f;
                nextPredatorBodies[j] = Integrate(body, intent, locomotion, dt, ref unused);
                predatorEnergyPending[j] += nextPredatorBodies[j].Energy - body.Energy;
            }
        }

        // Only attacking predators can capture. Each sardine is captured once and each
        // predator captures at most one per tick; closest pairs win, then lower ids.
        // After the swap, next* buffers hold the previous positions.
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
            foreach (var (_, j, i) in captureCandidates)
            {
                if (!preyAlive[i] || capturedThisTick[j])
                    continue;

                RaiseEnergy(i, ref preyEnergyPending[i]);
                Captured?.Invoke(new CaptureEvent(Episode, Tick, Time, PredatorId(j), i));
                preyAlive[i] = false;
                capturedThisTick[j] = true;
                AlivePreyCount--;
                Captures++;
                predators[j].NotifyCapture(Time);
            }
        }

        // Reports pairs that started touching this tick. Captured sardines are excluded.
        private void DetectContacts(bool raise)
        {
            (previousContacts, contacts) = (contacts, previousContacts);
            contacts.Clear();

            float preyPair = config.PreyBodyRadius * 2f;
            if (preyPair > 0f)
            {
                for (int i = 0; i < prey.Length; i++)
                {
                    if (!preyAlive[i])
                        continue;

                    grid.Query(preyBodies[i].Position, preyPair, i, queryResults);
                    for (int k = 0; k < queryResults.Count; k++)
                    {
                        int other = queryResults[k];
                        if (other > i)
                            AddContact(i, other, preyBodies[i], preyBodies[other], raise);
                    }
                }
            }

            float mixedPair = config.PreyBodyRadius + config.PredatorBodyRadius;
            float predatorPairSquared = 4f * config.PredatorBodyRadius * config.PredatorBodyRadius;
            for (int j = 0; j < predators.Length; j++)
            {
                if (mixedPair > 0f)
                {
                    grid.Query(predatorBodies[j].Position, mixedPair, -1, queryResults);
                    for (int k = 0; k < queryResults.Count; k++)
                        AddContact(queryResults[k], PredatorId(j), preyBodies[queryResults[k]], predatorBodies[j], raise);
                }

                for (int other = j + 1; other < predators.Length; other++)
                {
                    if ((predatorBodies[other].Position - predatorBodies[j].Position).sqrMagnitude < predatorPairSquared)
                        AddContact(PredatorId(j), PredatorId(other), predatorBodies[j], predatorBodies[other], raise);
                }
            }
        }

        // idA < idB always holds for the callers above.
        private void AddContact(int idA, int idB, AgentBody a, AgentBody b, bool raise)
        {
            long key = ((long)idA << 32) | (uint)idB;
            if (!contacts.Add(key) || !raise || previousContacts.Contains(key))
                return;

            ContactCount++;
            Contact?.Invoke(new ContactEvent(Episode, Tick, Time, idA, idB, (a.Velocity - b.Velocity).magnitude));
        }

        private void FlushEnergy()
        {
            for (int i = 0; i < prey.Length; i++)
            {
                if (preyAlive[i])
                    RaiseEnergy(i, ref preyEnergyPending[i]);
            }
            for (int j = 0; j < predators.Length; j++)
                RaiseEnergy(PredatorId(j), ref predatorEnergyPending[j]);
        }

        private void RaiseEnergy(int agentId, ref float pending)
        {
            EnergyChanged?.Invoke(new EnergyChangedEvent(Episode, Tick, Time, agentId, pending));
            pending = 0f;
        }

        private AgentBody Integrate(AgentBody body, MovementIntent intent, LocomotionSettings locomotion, float dt, ref float energySpent)
        {
            Vector3 desired = intent.DesiredDirection;
            if (!(desired.sqrMagnitude < float.PositiveInfinity))
                desired = body.Forward; // NaN or infinite intent: keep heading
            desired += SteeringMath.Containment(body.Position, config.HalfExtents, config.BoundaryMargin) * config.ContainmentWeight;
            Vector3 direction = desired.sqrMagnitude > 1e-6f ? desired.normalized : body.Forward;
            Vector3 forward = SteeringMath.RotateTowards(body.Forward, direction, locomotion.TurnRadiansPerSecond * dt);

            float maxSpeed = Mathf.Max(locomotion.CruiseSpeed, locomotion.BurstSpeed);
            float targetSpeed = intent.DesiredSpeed >= 0f ? Mathf.Min(intent.DesiredSpeed, maxSpeed) : 0f; // NaN -> 0
            if (body.Energy <= 0f)
                targetSpeed = Mathf.Min(targetSpeed, locomotion.CruiseSpeed);
            float speed = Mathf.MoveTowards(body.Speed, targetSpeed, locomotion.Acceleration * dt);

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

        private PerceivedAgent? NearestThreat(Vector3 position)
        {
            int nearest = -1;
            float bestSquared = config.PreyThreatRadius * config.PreyThreatRadius;
            for (int j = 0; j < predatorBodies.Length; j++)
            {
                float distanceSquared = (predatorBodies[j].Position - position).sqrMagnitude;
                if (distanceSquared <= bestSquared)
                {
                    bestSquared = distanceSquared;
                    nearest = j;
                }
            }
            return nearest < 0 ? (PerceivedAgent?)null : Perceive(PredatorId(nearest), AgentType.Marlin, predatorBodies[nearest]);
        }

        private void RebuildGrid()
        {
            for (int i = 0; i < prey.Length; i++)
                preyPositions[i] = preyBodies[i].Position;
            grid.Build(preyPositions, preyAlive);
        }

        private static PerceivedAgent Perceive(int id, AgentType type, AgentBody body)
        {
            return new PerceivedAgent(id, type, body.Position, body.Velocity, body.Forward);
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
