using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cardumen;
using UnityEngine;
using Random = System.Random;

internal static class Program
{
    private static int failures;
    private static int passed;

    private static int Main()
    {
        SteeringChecks();
        GridChecks();
        PredatorChecks();
        WorldChecks();
        ContractChecks();
        LearningChecks();
        MetricsChecks();
        DefaultScenarioSummary();

        Console.WriteLine();
        Console.WriteLine(failures == 0 ? $"OK: {passed} checks passed" : $"FAILED: {failures} of {passed + failures} checks");
        return failures == 0 ? 0 : 1;
    }

    private static void Check(string name, bool condition, string detail = "")
    {
        if (condition)
        {
            passed++;
            Console.WriteLine($"  ok   {name}");
        }
        else
        {
            failures++;
            Console.WriteLine($"  FAIL {name} {detail}");
        }
    }

    private static float Angle(Vector3 a, Vector3 b) => Mathf.Acos(Mathf.Clamp(Vector3.Dot(a.normalized, b.normalized), -1f, 1f));

    private static void SteeringChecks()
    {
        Console.WriteLine("Steering");
        Vector3 turned = SteeringMath.RotateTowards(Vector3.forward, Vector3.right, 0.1f);
        Check("turn is limited to the max angle", Mathf.Abs(Angle(Vector3.forward, turned) - 0.1f) < 1e-4f);
        Check("turn moves toward the target", Angle(turned, Vector3.right) < Angle(Vector3.forward, Vector3.right));
        Check("turn reaches a close target", SteeringMath.RotateTowards(Vector3.forward, new Vector3(0.01f, 0f, 1f).normalized, 0.1f) == new Vector3(0.01f, 0f, 1f).normalized);
        Vector3 opposite = SteeringMath.RotateTowards(Vector3.forward, Vector3.back, 0.2f);
        Check("turn handles opposite direction", Mathf.Abs(Angle(Vector3.forward, opposite) - 0.2f) < 1e-4f);
        Vector3 vertical = SteeringMath.RotateTowards(Vector3.forward, Vector3.up, 0.3f);
        Check("turn works on the vertical axis", vertical.y > 0.2f);

        float crossing = SteeringMath.ClosestApproach(new Vector3(-5, 0, 0), new Vector3(5, 0, 0), new Vector3(0, 0, -5), new Vector3(0, 0, 5));
        Check("capture sweep detects paths that cross mid-tick", crossing < 1e-4f);
        float apart = SteeringMath.ClosestApproach(Vector3.zero, Vector3.right, new Vector3(0, 3, 0), new Vector3(1, 3, 0));
        Check("capture sweep keeps parallel distance", Mathf.Abs(apart - 3f) < 1e-4f);

        Check("field of view accepts ahead", SteeringMath.InFieldOfView(Vector3.zero, Vector3.forward, new Vector3(0, 0, 5), Mathf.Cos(60f * Mathf.Deg2Rad)));
        Check("field of view rejects behind", !SteeringMath.InFieldOfView(Vector3.zero, Vector3.forward, new Vector3(0, 0, -5), Mathf.Cos(60f * Mathf.Deg2Rad)));

        Vector3 inward = SteeringMath.Containment(new Vector3(24f, -11f, 0f), new Vector3(25f, 12f, 25f), 5f);
        Check("containment pushes inward on every axis", inward.x < 0f && inward.y > 0f && inward.z == 0f);
    }

    private static void GridChecks()
    {
        Console.WriteLine("SpatialGrid vs brute force");
        var random = new Random(7);
        const int count = 400;
        var positions = new Vector3[count];
        var active = new bool[count];
        for (int i = 0; i < count; i++)
        {
            positions[i] = new Vector3(Next(random, 20f), Next(random, 10f), Next(random, 20f));
            active[i] = random.NextDouble() > 0.15;
        }
        // Points exactly on cell borders and on the origin.
        positions[0] = Vector3.zero;
        positions[1] = new Vector3(3f, -3f, 6f);

        var grid = new SpatialGrid(3f);
        grid.Build(positions, active);
        var fromGrid = new List<int>();
        var expected = new List<int>();
        bool allMatch = true;
        foreach (float radius in new[] { 0f, 1.5f, 3f, 7.5f, 25f })
        {
            for (int q = 0; q < count; q += 7)
            {
                Vector3 center = positions[q];
                grid.Query(center, radius, q, fromGrid);
                expected.Clear();
                for (int i = 0; i < count; i++)
                {
                    if (i != q && active[i] && (positions[i] - center).sqrMagnitude <= radius * radius)
                        expected.Add(i);
                }
                if (!SameList(fromGrid, expected))
                    allMatch = false;
            }
        }
        Check("grid equals brute force (negatives, borders, radius > cell, inactive)", allMatch);

        grid.Query(new Vector3(500f, 500f, 500f), 2f, -1, fromGrid);
        Check("grid returns nothing far away", fromGrid.Count == 0);
    }

    private static PerceivedAgent Sardine(int id, Vector3 position) => new PerceivedAgent(id, AgentType.Sardine, position, Vector3.zero, Vector3.forward);

    private static LocalObservation MarlinView(float time, float energy, params PerceivedAgent[] neighbors)
    {
        return new LocalObservation(100, AgentType.Marlin, Vector3.zero, Vector3.forward * 3f, Vector3.forward, energy, time, false, neighbors, null);
    }

    private static void PredatorChecks()
    {
        Console.WriteLine("PredatorAgent FSM");
        var settings = new PredatorSettings();
        var locomotion = new SimulationConfig().PredatorLocomotion;
        var agent = new PredatorAgent();
        agent.Reset();

        MovementIntent intent = agent.Decide(MarlinView(0f, 1f), Vector3.forward, settings, locomotion);
        Check("explores without visible prey, at cruise speed", agent.State == PredatorState.Exploring && intent.DesiredSpeed == locomotion.CruiseSpeed);

        intent = agent.Decide(MarlinView(0.1f, 1f, Sardine(3, new Vector3(0, 0, 10)), Sardine(1, new Vector3(0, 2, 8))), Vector3.right, settings, locomotion);
        Check("chases when prey is visible, at chase speed", agent.State == PredatorState.Chasing && intent.DesiredSpeed == settings.ChaseSpeed);
        Check("targets the nearest visible prey", agent.TargetId == 1);
        Check("chase heading points at the target", Vector3.Dot(intent.DesiredDirection, new Vector3(0, 2, 8).normalized) > 0.99f);

        var tieAgent = new PredatorAgent();
        tieAgent.Reset();
        tieAgent.Decide(MarlinView(0f, 1f, Sardine(4, new Vector3(0, 0, 9)), Sardine(6, new Vector3(0, 0, -9))), Vector3.forward, settings, locomotion);
        Check("ties pick the lowest id", tieAgent.TargetId == 4);

        var marlinOnly = new PredatorAgent();
        marlinOnly.Reset();
        marlinOnly.Decide(MarlinView(0f, 1f, new PerceivedAgent(101, AgentType.Marlin, new Vector3(0, 0, 3), Vector3.zero, Vector3.forward)), Vector3.forward, settings, locomotion);
        Check("never targets another marlin", marlinOnly.State == PredatorState.Exploring && marlinOnly.TargetId == null);

        agent.Decide(MarlinView(0.2f, 1f), Vector3.right, settings, locomotion);
        Check("keeps chasing from memory after losing sight", agent.State == PredatorState.Chasing && agent.TargetId == 1);
        agent.Decide(MarlinView(0.2f + settings.TargetMemorySeconds + 0.01f, 1f), Vector3.right, settings, locomotion);
        Check("returns to exploring when memory expires", agent.State == PredatorState.Exploring && agent.TargetId == null);

        PerceivedAgent close = Sardine(2, new Vector3(0, 0, 2));
        agent.Decide(MarlinView(3f, settings.MinEnergyToAttack - 0.01f, close), Vector3.right, settings, locomotion);
        Check("does not attack with low energy", agent.State == PredatorState.Chasing);
        intent = agent.Decide(MarlinView(3.02f, 1f, close), Vector3.right, settings, locomotion);
        Check("attacks a close visible prey at burst speed", agent.State == PredatorState.Attacking && intent.DesiredSpeed == locomotion.BurstSpeed);
        agent.Decide(MarlinView(3.04f, 1f), Vector3.right, settings, locomotion);
        Check("stays committed during the lunge", agent.State == PredatorState.Attacking);
        intent = agent.Decide(MarlinView(3.021f + settings.AttackDurationSeconds, 1f, close), Vector3.right, settings, locomotion);
        Check("failed attack ends in recovery at low speed", agent.State == PredatorState.Recovering && intent.DesiredSpeed == settings.RecoverSpeed);
        agent.Decide(MarlinView(3.02f + settings.AttackDurationSeconds + settings.RecoverySeconds + 0.1f, settings.RecoveryEnergyThreshold - 0.01f, close), Vector3.right, settings, locomotion);
        Check("recovery waits for energy", agent.State == PredatorState.Recovering);
        agent.Decide(MarlinView(10f, 1f, close), Vector3.right, settings, locomotion);
        Check("leaves recovery after cooldown and energy", agent.State != PredatorState.Recovering);

        var tired = new PredatorAgent();
        tired.Reset();
        tired.Decide(MarlinView(0f, 0f, Sardine(3, new Vector3(0, 0, 10))), Vector3.forward, settings, locomotion);
        Check("exhausted predator gives up the chase", tired.State == PredatorState.Recovering);

        var crowded = new PredatorAgent();
        crowded.Reset();
        intent = crowded.Decide(MarlinView(0f, 1f, new PerceivedAgent(101, AgentType.Marlin, new Vector3(0.5f, 0f, 0f), Vector3.zero, Vector3.forward)), Vector3.forward, settings, locomotion);
        Check("avoids nearby predators", intent.DesiredDirection.x < 0f);
    }

    private static void WorldChecks()
    {
        Console.WriteLine("SimulationWorld");
        SimulationConfig config = NewConfig(preyCount: 40, predatorCount: 2, seconds: 45f);

        var a = new SimulationWorld(config);
        var b = new SimulationWorld(config);
        a.ResetEpisode(0, 11);
        b.ResetEpisode(0, 11);
        for (int t = 0; t < 600; t++)
        {
            a.Step();
            b.Step();
        }
        Check("same seed gives the same trajectory", SameBodies(a.PreyBodies, b.PreyBodies) && SameBodies(a.PredatorBodies, b.PredatorBodies));

        var c = new SimulationWorld(config);
        c.ResetEpisode(0, 12);
        for (int t = 0; t < 600; t++)
            c.Step();
        Check("different seed gives a different trajectory", !SameBodies(a.PreyBodies, c.PreyBodies));

        // Long run with several predators: invariants every tick and event bookkeeping.
        SimulationConfig busy = NewConfig(preyCount: 60, predatorCount: 5, seconds: 90f);
        busy.HalfExtents = new Vector3(15f, 8f, 15f);
        var world = new SimulationWorld(busy);
        var log = new EventLog(world);

        world.ResetEpisode(0, 99, RunMode.Evaluate);
        float minY = float.MaxValue, maxY = float.MinValue;
        bool finite = true, bounded = true, energyOk = true, frozen = true;
        var statesSeen = new HashSet<PredatorState>();
        var deadPositions = new Dictionary<int, Vector3>();
        int ticks = 0;
        while (!world.IsEpisodeOver)
        {
            world.Step();
            ticks++;
            for (int i = 0; i < world.PreyCount; i++)
            {
                AgentBody body = world.PreyBodies[i];
                finite &= Finite(body.Position) && Finite(body.Forward) && !float.IsNaN(body.Speed);
                bounded &= Inside(body.Position, busy.HalfExtents);
                energyOk &= body.Energy >= 0f && body.Energy <= 1f;
                minY = Mathf.Min(minY, body.Position.y);
                maxY = Mathf.Max(maxY, body.Position.y);
                if (!world.IsPreyAlive(i))
                {
                    if (deadPositions.TryGetValue(i, out Vector3 last))
                        frozen &= last == body.Position;
                    else
                        deadPositions[i] = body.Position;
                }
            }
            for (int j = 0; j < world.PredatorCount; j++)
            {
                AgentBody body = world.PredatorBodies[j];
                finite &= Finite(body.Position) && Finite(body.Forward);
                bounded &= Inside(body.Position, busy.HalfExtents);
                energyOk &= body.Energy >= 0f && body.Energy <= 1f;
                statesSeen.Add(world.GetPredator(j).State);
            }
        }

        Console.WriteLine($"       run: {ticks} ticks, {world.Captures} captures, {world.AttackAttempts} attacks, {world.ContactCount} contacts, {world.AlivePreyCount}/{world.PreyCount} alive, end={world.EndReason}, y range [{minY:F1}, {maxY:F1}]");
        Check("positions vary on Y (real 3D motion)", maxY - minY > 5f);
        Check("no NaN/Infinity", finite);
        Check("everyone stays inside the volume", bounded);
        Check("energy stays in [0, 1]", energyOk);
        Check("captures happen", world.Captures > 0);
        Check("each prey is captured once", !log.DuplicateCapture);
        Check("capture event arrives while prey is still alive", log.AliveWhenCaptured);
        Check("alive + captured = initial", world.AlivePreyCount + world.Captures == world.PreyCount && log.Captures == world.Captures);
        Check("captured prey no longer move", frozen);
        Check("captured prey get EnergyChanged right before Capture, nothing after", log.EnergyRightBeforeCapture && !log.EventAfterCapture);
        Check("attacks started = counter, >= captures", log.AttackStarts == world.AttackAttempts && log.AttackStarts >= world.Captures);
        Check("every attack ends in capture or failure (+ at most one per predator still running)",
            log.AttackStarts - world.Captures - log.AttackFails >= 0 && log.AttackStarts - world.Captures - log.AttackFails <= world.PredatorCount);
        Check("predators visit all four states", statesSeen.Count == 4, string.Join(",", statesSeen));
        Check("episode ended with a reason", world.EndReason != EpisodeEndReason.None);
        Check("one EpisodeStarted and one EpisodeEnded with seed and mode",
            log.Started.Count == 1 && log.Ended.Count == 1 &&
            log.Started[0].Seed == 99 && log.Started[0].Mode == RunMode.Evaluate &&
            log.Ended[0].Seed == 99 && log.Ended[0].Mode == RunMode.Evaluate && log.Ended[0].Reason == world.EndReason &&
            Mathf.Approximately(log.Ended[0].Time, world.Time));
        Check("contacts are reported with ordered ids", world.ContactCount > 0 && log.Contacts == world.ContactCount && log.ContactIdsOrdered);

        // Energy bookkeeping: the sum of signed deltas equals final - initial for each agent.
        bool energyBalances = true;
        for (int i = 0; i < world.PreyCount; i++)
            energyBalances &= Mathf.Abs(log.EnergySum(i) - (world.PreyBodies[i].Energy - 1f)) < 1e-3f;
        for (int j = 0; j < world.PredatorCount; j++)
            energyBalances &= Mathf.Abs(log.EnergySum(world.PredatorId(j)) - (world.PredatorBodies[j].Energy - 1f)) < 1e-3f;
        Check("EnergyChanged deltas add up to the final energy", energyBalances);
        Check("regular EnergyChanged only at 0.5 s boundaries", log.EnergyOffBoundary == 0, $"{log.EnergyOffBoundary} off-boundary");

        int tickAtEnd = world.Tick;
        world.Step();
        Check("Step after the end does nothing", world.Tick == tickAtEnd);

        // Reset reproduces the same start as a fresh world, keeping controllers.
        IPreyController sameController = world.GetPrey(0);
        world.ResetEpisode(1, 99);
        var fresh = new SimulationWorld(busy);
        fresh.ResetEpisode(0, 99);
        Check("reset restores the seeded start", SameBodies(world.PreyBodies, fresh.PreyBodies) && SameBodies(world.PredatorBodies, fresh.PredatorBodies));
        Check("reset revives every prey and clears counters", world.AlivePreyCount == world.PreyCount && world.Captures == 0 && world.ContactCount == 0 && world.Tick == 0 && world.Episode == 1);
        Check("reset keeps the same controllers", ReferenceEquals(sameController, world.GetPrey(0)) && world.GetPrey(0).State == PreyState.Exploring);
        for (int t = 0; t < 300; t++)
        {
            world.Step();
            fresh.Step();
        }
        Check("a reset world replays like a fresh one", SameBodies(world.PreyBodies, fresh.PreyBodies));

        // Without predators nobody is captured and nobody evades.
        var quiet = new SimulationWorld(NewConfig(preyCount: 30, predatorCount: 0, seconds: 20f));
        quiet.ResetEpisode(0, 5);
        bool evaded = false;
        while (!quiet.IsEpisodeOver)
        {
            quiet.Step();
            for (int i = 0; i < quiet.PreyCount; i++)
                evaded |= quiet.GetPrey(i).State == PreyState.Evading;
        }
        Check("no predators: no captures, no evasion, ends by time", quiet.Captures == 0 && !evaded && quiet.EndReason == EpisodeEndReason.TimeLimit);
    }

    private static void ContractChecks()
    {
        Console.WriteLine("Contract (LocalObservation, scenarios)");
        SimulationConfig config = NewConfig(preyCount: 40, predatorCount: 2, seconds: 30f);
        config.HalfExtents = new Vector3(15f, 8f, 15f);
        var probes = new ProbeController[config.PreyCount];
        for (int i = 0; i < probes.Length; i++)
            probes[i] = new ProbeController(config);

        var world = new SimulationWorld(config, probes);
        foreach (ProbeController probe in probes)
            probe.World = world;
        world.ResetEpisode(0, 3);
        while (!world.IsEpisodeOver)
            world.Step();

        bool valid = true, decisionsOk = true;
        int sawThreat = 0;
        foreach (ProbeController probe in probes)
        {
            valid &= probe.Valid;
            sawThreat += probe.ThreatsSeen;
            if (world.IsPreyAlive(probe.Id))
                decisionsOk &= probe.DecisionSteps == 60; // 30 s / 0.5 s
        }
        Check("custom controllers are used for every sardine", probes[0].Calls > 0);
        Check("observation: own id/type/energy, neighbors are live sardines within radius, not self", valid, probes[0].Problem ?? "");
        Check("observation: threat is a marlin within PreyThreatRadius", sawThreat > 0 && valid);
        Check("IsDecisionStep fires every 0.5 s (60 times in 30 s)", decisionsOk);

        var independent = NewConfig(preyCount: 30, predatorCount: 0, seconds: 20f);
        independent.Scenario = Scenario.Independent;
        var aWorld = new SimulationWorld(independent);
        aWorld.ResetEpisode(0, 8);
        bool schooled = false;
        while (!aWorld.IsEpisodeOver)
        {
            aWorld.Step();
            for (int i = 0; i < aWorld.PreyCount; i++)
                schooled |= aWorld.GetPrey(i).State == PreyState.Schooling;
        }
        Check("scenario A has no social rules (nobody schools)", !independent.SocialRules && !schooled);

        var social = NewConfig(preyCount: 30, predatorCount: 0, seconds: 20f);
        var bWorld = new SimulationWorld(social);
        bWorld.ResetEpisode(0, 8);
        schooled = false;
        while (!bWorld.IsEpisodeOver)
        {
            bWorld.Step();
            for (int i = 0; i < bWorld.PreyCount; i++)
                schooled |= bWorld.GetPrey(i).State == PreyState.Schooling;
        }
        Check("scenario B schools; only C uses learning", social.SocialRules && schooled && !social.UsesLearning &&
            new SimulationConfig { Scenario = Scenario.Adaptive }.UsesLearning);

        // Mode is a reset argument and never changes the physics.
        var train = new SimulationWorld(social);
        var evaluate = new SimulationWorld(social);
        train.ResetEpisode(0, 21, RunMode.Train);
        evaluate.ResetEpisode(0, 21, RunMode.Evaluate);
        for (int t = 0; t < 300; t++)
        {
            train.Step();
            evaluate.Step();
        }
        Check("Train and Evaluate run identical physics for the rule-based controller", SameBodies(train.PreyBodies, evaluate.PreyBodies) && evaluate.Mode == RunMode.Evaluate);
    }

    private static void LearningChecks()
    {
        Console.WriteLine("Scenario C Q-Learning");
        var table = new QTable();
        table.Update(0, 3, 2f, null, 0.5f, 0.9f);
        table.Update(6, 1, 3f, 0, 0.5f, 0.9f);
        Check("Q arithmetic bootstraps from valid next actions", Math.Abs(table.Get(6, 1) - 1.95f) < 1e-5f);
        table.Update(6, 1, -10f, null, 1f, 0.9f);
        Check("terminal Q update has no bootstrap", table.Get(6, 1) == -10f);
        var rng = new Random(42);
        bool masked = true;
        for (int i = 0; i < 100; i++)
            masked &= table.Select(0, 1f, rng) % 3 == 0;
        Check("exploration respects the no-threat action mask", masked);
        Check("greedy action chooses highest valid Q", table.Select(0, 0f, rng) == 3);
        var extended = new QTable(150, 18);
        extended.Update(100, 17, 2f, null, 1f, 0f);
        Check("extended Q selects reduced burst actions while threatened", extended.Select(100, 0f, rng) == 17);
        Check("extended Q masks redundant burst when no threat", Enumerable.Range(0, 100).All(_ => extended.Select(0, 1f, rng) < 9));
        var schedule = new QLearningSettings { DecayEpisodes = 100 };
        Check("schedule declines to configured floor", schedule.Scheduled(0.2f, 0.02f, 0) == 0.2f &&
            Math.Abs(schedule.Scheduled(0.2f, 0.02f, 100) - 0.02f) < 1e-6f);
        table.Update(0, 1, 100f, null, 1f, 0f);
        table.Update(6, 2, 0f, 0, 1f, 1f);
        Check("bootstrap ignores invalid actions even with higher values", table.Get(6, 2) == 1f);

        var config = NewConfig(preyCount: 2, predatorCount: 0, seconds: 1.2f);
        config.Scenario = Scenario.Adaptive;
        var observed = new LocalObservation(0, AgentType.Sardine, Vector3.zero, Vector3.zero, Vector3.forward,
            1f, 0f, true, Array.Empty<PerceivedAgent>(), null);
        var approaching = new PerceivedAgent(2, AgentType.Marlin, Vector3.forward * 4f, Vector3.back, Vector3.back);
        var retreating = new PerceivedAgent(2, AgentType.Marlin, Vector3.forward * 4f, Vector3.forward, Vector3.forward);
        var approachObs = new LocalObservation(0, AgentType.Sardine, Vector3.zero, Vector3.zero, Vector3.forward,
            1f, 0f, true, Array.Empty<PerceivedAgent>(), approaching);
        var retreatObs = new LocalObservation(0, AgentType.Sardine, Vector3.zero, Vector3.zero, Vector3.forward,
            1f, 0f, true, Array.Empty<PerceivedAgent>(), retreating);
        config.Learning.ClosingState = true;
        Check("closing state distinguishes relative motion", QState.Encode(approachObs, approaching.Position, config) ==
            QState.Encode(retreatObs, retreating.Position, config) + 72);
        config.Learning.ClosingState = false;
        config.FixedEvasionBurstFraction = 0.5f;
        var fixedModerate = new RuleBasedPreyController(config);
        MovementIntent moderate = fixedModerate.Decide(approachObs, Vector3.forward);
        Check("fixed moderate control shares the same speed bounds", fixedModerate.State == PreyState.Evading &&
            Math.Abs(moderate.DesiredSpeed - (config.PreyLocomotion.CruiseSpeed + config.PreyLocomotion.BurstSpeed) * 0.5f) < 1e-5f);
        config.FixedEvasionBurstFraction = 1f;
        var directions = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left, Vector3.up, Vector3.down };
        var sectors = new HashSet<int>();
        foreach (Vector3 direction in directions)
        {
            sectors.Add(QState.Encode(observed, direction * (config.PreyThreatRadius * 0.25f), config));
            sectors.Add(QState.Encode(observed, direction * (config.PreyThreatRadius * 0.75f), config));
        }
        Check("state encoder distinguishes all twelve threat categories and absence",
            sectors.Count == 12 && sectors.All(value => value >= 6 && value < QState.StateCount) &&
            QState.Encode(observed, null, config) < 6);
        var world = new SimulationWorld(config);
        var first = (QLearningPreyController)world.GetPrey(0);
        var second = (QLearningPreyController)world.GetPrey(1);
        Check("scenario C uses independent per-fish tables", !ReferenceEquals(first.Table, second.Table));
        world.ResetEpisode(0, 19, RunMode.Train);
        world.Step();
        int action = first.CurrentAction;
        for (int i = 1; i < config.TicksPerDecision; i++)
            world.Step();
        Check("one action held until the decision boundary", first.CurrentAction == action && first.Updates == 0);
        while (!world.IsEpisodeOver)
            world.Step();
        Check("time limit closes partial interval exactly once", first.Updates == 3 && second.Updates == 3);
        float[] learned = first.Table.CopyValues();
        Check("real survival feedback updates Q", learned.Any(value => value > 0f));
        string trainedFingerprint = QLearningDiagnostics.Fingerprint(world);
        Check("learning diagnostics include all sardine rewards",
            QLearningDiagnostics.EpisodeReward(world) == first.EpisodeReward + second.EpisodeReward);
        world.ResetEpisode(1, 20, RunMode.Evaluate);
        Check("episode reset retains learned values", learned.SequenceEqual(first.Table.CopyValues()));
        while (!world.IsEpisodeOver)
            world.Step();
        Check("evaluation is frozen", first.Updates == 3 && learned.SequenceEqual(first.Table.CopyValues()));
        Check("Q fingerprint is unchanged across evaluation", QLearningDiagnostics.Fingerprint(world) == trainedFingerprint);

        string path = Path.Combine(Path.GetTempPath(), "cardumen-check-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            world.ResetEpisode(2, 21, RunMode.Train);
            while (!world.IsEpisodeOver)
                world.Step();
            Check("training changes the Q fingerprint", QLearningDiagnostics.Fingerprint(world) != trainedFingerprint);
            learned = first.Table.CopyValues();
            QLearningCheckpoint.Save(world, path);
            QLearningCheckpoint.Save(world, path);
            var restored = new SimulationWorld(config);
            var saved = QLearningCheckpoint.Load(restored, path);
            var restoredFirst = (QLearningPreyController)restored.GetPrey(0);
            Check("checkpoint round-trips all tables and metadata", saved.Episode == 2 && saved.Seed == 21 &&
                learned.SequenceEqual(restoredFirst.Table.CopyValues()) &&
                second.Table.CopyValues().SequenceEqual(((QLearningPreyController)restored.GetPrey(1)).Table.CopyValues()) &&
                restoredFirst.Updates == first.Updates);
            Check("checkpoint restores the exact fingerprint", QLearningDiagnostics.Fingerprint(restored) == QLearningDiagnostics.Fingerprint(world));
            var bundled = new SimulationWorld(config);
            QLearningCheckpoint.Load(bundled, File.ReadAllBytes(path));
            Check("bundled checkpoint bytes restore the same frozen policy", QLearningDiagnostics.Fingerprint(bundled) == QLearningDiagnostics.Fingerprint(world));
            config.Learning.EnergyThreshold = 0.4f;
            bool rejected = false;
            try { QLearningCheckpoint.Load(restored, path); }
            catch (InvalidDataException) { rejected = true; }
            Check("checkpoint rejects incompatible state mapping without changing Q", rejected && learned.SequenceEqual(restoredFirst.Table.CopyValues()));
            QLearningCheckpoint.Clear(restored);
            Check("explicit clear resets Q and training counter", restoredFirst.Updates == 0 && restoredFirst.Table.CopyValues().All(value => value == 0f));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        var risky = NewConfig(preyCount: 40, predatorCount: 3, seconds: 45f);
        risky.Scenario = Scenario.Adaptive;
        risky.HalfExtents = new Vector3(12f, 7f, 12f);
        var hunt = new SimulationWorld(risky);
        var captureUpdates = new Dictionary<int, long>();
        bool terminalOnce = true;
        hunt.Captured += e =>
        {
            var fish = (QLearningPreyController)hunt.GetPrey(e.PreyId);
            long expected = (e.Tick + risky.TicksPerDecision - 1) / risky.TicksPerDecision;
            terminalOnce &= fish.Updates == expected && !captureUpdates.ContainsKey(e.PreyId);
            captureUpdates[e.PreyId] = fish.Updates;
        };
        hunt.ResetEpisode(0, 99, RunMode.Train);
        while (!hunt.IsEpisodeOver)
            hunt.Step();
        Check("real captures close the pending transition exactly once", hunt.Captures > 0 && terminalOnce &&
            captureUpdates.All(pair => ((QLearningPreyController)hunt.GetPrey(pair.Key)).Updates == pair.Value));
        Check("captured fish retain negative Q feedback", captureUpdates.Keys.All(id =>
            ((QLearningPreyController)hunt.GetPrey(id)).Table.CopyValues().Any(value => value < 0f)));
        string capturePath = Path.Combine(Path.GetTempPath(), "cardumen-capture-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            QLearningCheckpoint.Save(hunt, capturePath);
            var captureRestored = new SimulationWorld(risky);
            QLearningCheckpoint.Load(captureRestored, capturePath);
            Check("checkpoint includes captured sardines' exact tables", captureUpdates.Keys.All(id =>
                ((QLearningPreyController)hunt.GetPrey(id)).Table.CopyValues().SequenceEqual(
                    ((QLearningPreyController)captureRestored.GetPrey(id)).Table.CopyValues())));
        }
        finally
        {
            if (File.Exists(capturePath))
                File.Delete(capturePath);
        }
        hunt.ResetEpisode(1, 100, RunMode.Evaluate);
        Check("captured fish revive with retained training tables", captureUpdates.All(pair =>
            hunt.IsPreyAlive(pair.Key) && ((QLearningPreyController)hunt.GetPrey(pair.Key)).Updates == pair.Value));
    }

    private static void MetricsChecks()
    {
        Console.WriteLine("Experiment metrics and runner");
        AgentBody Fish(float x, float y, float z, Vector3 forward, float energy = 1f) =>
            new AgentBody(new Vector3(x, y, z), forward, 1f, energy);

        SchoolSample none = SchoolMetrics.Measure(new List<AgentBody>(), 3f);
        Check("metrics are NA with no fish", none.Alive == 0 && !none.Polarization.HasValue &&
            !none.MeanNearestNeighbor.HasValue && !none.MeanEnergy.HasValue && !none.ClusterCount.HasValue);

        SchoolSample single = SchoolMetrics.Measure(new[] { Fish(0, 0, 0, Vector3.forward, 0.4f) }, 3f);
        Check("one fish: isolated, no neighbour distance", single.Isolated == 1 && single.ClusterCount == 0 &&
            single.MaxClusterSize == 1 && !single.MeanClusterSize.HasValue && !single.MeanNearestNeighbor.HasValue &&
            Mathf.Abs(single.MeanEnergy.Value - 0.4f) < 1e-6f);

        var aligned = new[] { Fish(0, 0, 0, Vector3.up), Fish(1, 0, 0, Vector3.up), Fish(0, 5, 0, Vector3.up) };
        Check("aligned headings give polarization 1", Mathf.Abs(SchoolMetrics.Measure(aligned, 3f).Polarization.Value - 1f) < 1e-5f);
        var opposed = new[] { Fish(0, 0, 0, Vector3.forward), Fish(1, 0, 0, Vector3.back) };
        Check("opposed headings give polarization 0", SchoolMetrics.Measure(opposed, 3f).Polarization.Value < 1e-5f);

        // Two schools in different depths (a chain of 3 and a pair) plus one isolated fish.
        var groups = new[]
        {
            Fish(0, 0, 0, Vector3.forward), Fish(2, 0, 0, Vector3.forward), Fish(4, 0, 0, Vector3.forward),
            Fish(0, 20, 0, Vector3.forward), Fish(0, 21, 0, Vector3.forward),
            Fish(-30, -10, 0, Vector3.forward)
        };
        SchoolSample s = SchoolMetrics.Measure(groups, 2.5f);
        Check("proximity components are counted in 3D", s.ClusterCount == 2 && s.Isolated == 1 && s.MaxClusterSize == 3,
            $"{s.ClusterCount} {s.Isolated} {s.MaxClusterSize}");
        Check("mean school size excludes isolated fish", Mathf.Abs(s.MeanClusterSize.Value - 2.5f) < 1e-5f);
        float expectedNearest = (2 + 2 + 2 + 1 + 1 + new Vector3(-30, -10, 0).magnitude) / 6f;
        Check("mean nearest-neighbour distance is exact", Mathf.Abs(s.MeanNearestNeighbor.Value - expectedNearest) < 1e-4f);

        string folder = Path.Combine(Path.GetTempPath(), "cardumen-runner-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plan = new ExperimentPlan
            {
                RunId = "check",
                OutputFolder = folder,
                BaseConfig = new SimulationConfig { PreyCount = 12, MaxEpisodeSeconds = 6.03f },
                TrainingEpisodes = 3,
                TrainingSeedStart = 500,
                EvaluationSeeds = new[] { 7, 8 },
            };
            new ExperimentRunner(plan).Run();
            string[] episodes = File.ReadAllLines(Path.Combine(folder, "episodes.csv"));
            string[] series = File.ReadAllLines(Path.Combine(folder, "timeseries.csv"));
            Check("runner writes one row per training and evaluation episode", episodes.Length == 1 + 3 + 3 * 2);
            // 6.03 s horizon: samples at 0..6 s plus the final partial one.
            Check("timeseries has tick 0, every second and the final tick", series.Length == 1 + 9 * 8,
                series.Length.ToString());
            string[] header = episodes[0].Split(',');
            int before = Array.IndexOf(header, "q_digest_before"), after = Array.IndexOf(header, "q_digest_after");
            var digests = episodes.Skip(1).Select(l => l.Split(',')).Where(c => c[1] == "C" && c[2] == "Evaluate").ToList();
            Check("frozen C evaluation keeps one Q digest", digests.Count == 2 &&
                digests.All(c => c[before] == c[after] && c[before] == digests[0][before] && c[before].Length == 64));
            Check("A and B report NA reward", episodes.Skip(1).Select(l => l.Split(','))
                .Where(c => c[1] != "C").All(c => c[Array.IndexOf(header, "episode_reward")] == "NA"));
            Check("checkpoint and config are saved", File.Exists(Path.Combine(folder, "checkpoint_q.bin")) &&
                File.ReadAllText(Path.Combine(folder, "config.json")).Contains("\"status\": \"completed\""));
            bool refused = false;
            try { new ExperimentRunner(plan).Run(); }
            catch (IOException) { refused = true; }
            Check("runner refuses to overwrite a previous run", refused);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    private static void DefaultScenarioSummary()
    {
        Console.WriteLine("Default scene configuration (informational)");
        var defaults = new SimulationWorld(new SimulationConfig());
        for (int seed = 1; seed <= 5; seed++)
        {
            defaults.ResetEpisode(seed, seed);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (!defaults.IsEpisodeOver)
                defaults.Step();
            Console.WriteLine($"       seed {seed}: {defaults.Captures}/{defaults.PreyCount} captured, {defaults.AttackAttempts} attacks, {defaults.ContactCount} contacts, prey energy spent {defaults.PreyEnergySpent:F1}, {stopwatch.ElapsedMilliseconds} ms for {defaults.Tick} ticks");
        }
    }

    // Wraps the rule-based controller and validates every observation it receives.
    private sealed class ProbeController : IPreyController
    {
        private readonly RuleBasedPreyController inner;
        private readonly SimulationConfig config;
        private int id = -1;

        public ProbeController(SimulationConfig config)
        {
            this.config = config;
            inner = new RuleBasedPreyController(config);
        }

        public SimulationWorld World;
        public int Id => id;
        public int Calls;
        public int DecisionSteps;
        public int ThreatsSeen;
        public bool Valid = true;
        public string Problem;
        public PreyState State => inner.State;

        public MovementIntent Decide(in LocalObservation o, Vector3 exploration)
        {
            Calls++;
            if (id < 0)
                id = o.AgentId;
            if (o.IsDecisionStep)
                DecisionSteps++;

            AgentBody self = World.PreyBodies[o.AgentId];
            Expect(o.AgentId == id && o.Type == AgentType.Sardine, "id/type");
            Expect(World.IsPreyAlive(o.AgentId), "dead prey asked to decide");
            Expect(o.Position == self.Position && o.Energy == self.Energy && o.Velocity == self.Velocity, "self state");

            float radius = Mathf.Max(config.PreySteering.PerceptionRadius, config.PreySteering.SeparationRadius);
            for (int i = 0; i < o.Neighbors.Count; i++)
            {
                PerceivedAgent n = o.Neighbors[i];
                Expect(n.Type == AgentType.Sardine && n.Id != o.AgentId, "neighbor type/self");
                Expect(World.IsPreyAlive(n.Id), "dead neighbor");
                Expect((n.Position - o.Position).magnitude <= radius + 1e-4f, "neighbor beyond radius");
            }

            if (o.NearestThreat.HasValue)
            {
                ThreatsSeen++;
                PerceivedAgent threat = o.NearestThreat.Value;
                Expect(threat.Type == AgentType.Marlin && threat.Id >= World.PreyCount, "threat type/id");
                Expect((threat.Position - o.Position).magnitude <= config.PreyThreatRadius + 1e-4f, "threat beyond radius");
            }

            return inner.Decide(o, exploration);
        }

        public void ResetEpisode() => inner.ResetEpisode();

        private void Expect(bool condition, string what)
        {
            if (!condition && Valid)
            {
                Valid = false;
                Problem = what;
            }
        }
    }

    // Subscribes to every typed event and checks ordering rules as they arrive.
    private sealed class EventLog
    {
        private readonly SimulationWorld world;
        private readonly HashSet<int> captured = new HashSet<int>();
        private readonly Dictionary<int, float> energy = new Dictionary<int, float>();
        private (int agent, int tick) lastEnergy = (-1, -1);

        public EventLog(SimulationWorld world)
        {
            this.world = world;
            world.EpisodeStarted += e => Started.Add(e);
            world.EpisodeEnded += e => Ended.Add(e);
            world.Attack += e =>
            {
                if (e.Outcome == AttackOutcome.Started) AttackStarts++;
                else AttackFails++;
            };
            world.Contact += e =>
            {
                Contacts++;
                ContactIdsOrdered &= e.AgentA < e.AgentB;
                EventAfterCapture |= captured.Contains(e.AgentA) || captured.Contains(e.AgentB);
            };
            world.EnergyChanged += e =>
            {
                EventAfterCapture |= captured.Contains(e.AgentId);
                energy[e.AgentId] = EnergySum(e.AgentId) + e.Delta;
                lastEnergy = (e.AgentId, e.Tick);
                bool boundary = e.Tick % world.Config.TicksPerDecision == 0;
                bool final = world.Time >= world.Config.MaxEpisodeSeconds - world.Config.TimeStep * 0.5f || world.AlivePreyCount == 0;
                if (!boundary && !final)
                    EnergyOffBoundary++; // allowed only right before a capture (undone below)
            };
            world.Captured += e =>
            {
                Captures++;
                AliveWhenCaptured &= world.IsPreyAlive(e.PreyId);
                DuplicateCapture |= !captured.Add(e.PreyId);
                bool energyFirst = lastEnergy == (e.PreyId, e.Tick);
                EnergyRightBeforeCapture &= energyFirst;
                if (energyFirst && e.Tick % world.Config.TicksPerDecision != 0)
                    EnergyOffBoundary--; // that one was the pre-capture flush
            };
        }

        public readonly List<EpisodeStartedEvent> Started = new List<EpisodeStartedEvent>();
        public readonly List<EpisodeEndedEvent> Ended = new List<EpisodeEndedEvent>();
        public int Captures, AttackStarts, AttackFails, Contacts, EnergyOffBoundary;
        public bool AliveWhenCaptured = true, DuplicateCapture, EnergyRightBeforeCapture = true, EventAfterCapture, ContactIdsOrdered = true;

        public float EnergySum(int agentId) => energy.TryGetValue(agentId, out float sum) ? sum : 0f;
    }

    private static SimulationConfig NewConfig(int preyCount, int predatorCount, float seconds)
    {
        return new SimulationConfig
        {
            PreyCount = preyCount,
            PredatorCount = predatorCount,
            MaxEpisodeSeconds = seconds
        };
    }

    private static bool SameBodies(IReadOnlyList<AgentBody> x, IReadOnlyList<AgentBody> y)
    {
        if (x.Count != y.Count)
            return false;
        for (int i = 0; i < x.Count; i++)
        {
            if (x[i].Position != y[i].Position || x[i].Forward != y[i].Forward || x[i].Speed != y[i].Speed || x[i].Energy != y[i].Energy)
                return false;
        }
        return true;
    }

    private static bool SameList(List<int> x, List<int> y)
    {
        if (x.Count != y.Count)
            return false;
        for (int i = 0; i < x.Count; i++)
        {
            if (x[i] != y[i])
                return false;
        }
        return true;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    private static bool Inside(Vector3 p, Vector3 h) => Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;

    private static float Next(Random random, float extent) => (float)(2 * random.NextDouble() - 1) * extent;
}
