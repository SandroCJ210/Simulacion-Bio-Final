using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Cardumen
{
    // One batch: optional scenario C training, then frozen evaluation of every listed
    // scenario on the same held-out seeds. Physics, predators and population come from
    // BaseConfig; only Scenario changes between treatments.
    public sealed class ExperimentPlan
    {
        public string RunId = "run";
        public string OutputFolder;
        public SimulationConfig BaseConfig = new SimulationConfig();
        // Scenario C training episodes. 0 evaluates C with empty tables (random tie-breaking).
        public int TrainingEpisodes = 300;
        // Training episode e uses seed TrainingSeedStart + e.
        public int TrainingSeedStart = 100000;
        public int[] EvaluationSeeds = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        public Scenario[] EvaluationScenarios = { Scenario.Independent, Scenario.Social, Scenario.Adaptive };
        public float SampleIntervalSeconds = 1f;
        public float ClusterRadius = 3.5f;
        public bool WriteEvents = true;
        public string EvaluationCheckpoint;
        // Free-form provenance copied into config.json (commit, hardware, notes...).
        public Dictionary<string, string> Metadata = new Dictionary<string, string>();
    }

    public sealed class ExperimentRunner
    {
        private const string Na = "NA";

        private static readonly string[] EpisodeColumns =
        {
            "run_id", "scenario", "mode", "seed", "episode", "duration_sim_s", "ticks", "initial_prey",
            "alive_prey_final", "captures", "survival_final", "mean_polarization", "mean_cluster_size",
            "mean_nearest_neighbor_dist", "energy_spent_total", "episode_reward", "wall_time_s",
            "termination_reason", "predator_count", "attacks", "contacts", "mean_cluster_count",
            "mean_isolated_prey", "mean_max_cluster_size", "q_digest_before", "q_digest_after"
        };

        private static readonly string[] SeriesColumns =
        {
            "run_id", "scenario", "mode", "seed", "episode", "tick", "sim_time_s", "initial_prey", "alive_prey",
            "captured_prey", "predator_count", "survival_fraction", "polarization", "cluster_count",
            "isolated_prey", "mean_cluster_size", "max_cluster_size", "mean_nearest_neighbor_dist",
            "mean_energy", "energy_spent_cumulative", "reward_cumulative"
        };

        private static readonly string[] EventColumns =
        {
            "run_id", "scenario", "mode", "seed", "episode", "tick", "sim_time_s", "event_type",
            "agent_id", "other_agent_id", "event_value"
        };

        private readonly ExperimentPlan plan;
        private readonly Action<string> log;
        private StreamWriter episodes;
        private StreamWriter series;
        private StreamWriter events;

        public ExperimentRunner(ExperimentPlan plan, Action<string> log = null)
        {
            this.plan = plan ?? throw new ArgumentNullException(nameof(plan));
            this.log = log ?? (_ => { });
        }

        public string CheckpointPath => Path.Combine(plan.OutputFolder, "checkpoint_q.bin");

        public void Run()
        {
            Validate();
            Directory.CreateDirectory(plan.OutputFolder);
            var clock = Stopwatch.StartNew();
            string status = "aborted";
            int trained = 0;
            try
            {
                using (episodes = OpenCsv("episodes.csv", EpisodeColumns))
                using (series = OpenCsv("timeseries.csv", SeriesColumns))
                using (events = plan.WriteEvents ? OpenCsv("events.csv", EventColumns) : null)
                {
                    WriteConfig("running", 0, clock.Elapsed.TotalSeconds);
                    bool hasCheckpoint = false;
                    if (plan.TrainingEpisodes > 0)
                    {
                        trained = Train();
                        hasCheckpoint = true;
                    }
                    else if (!string.IsNullOrEmpty(plan.EvaluationCheckpoint))
                    {
                        File.Copy(plan.EvaluationCheckpoint, CheckpointPath);
                        hasCheckpoint = true;
                    }
                    foreach (Scenario scenario in plan.EvaluationScenarios)
                        Evaluate(scenario, hasCheckpoint);
                }
                status = "completed";
            }
            finally
            {
                episodes = series = events = null;
                WriteConfig(status, trained, clock.Elapsed.TotalSeconds);
            }
        }

        private void Validate()
        {
            if (string.IsNullOrWhiteSpace(plan.OutputFolder))
                throw new ArgumentException("OutputFolder is required.");
            if (Directory.Exists(plan.OutputFolder) && Directory.GetFileSystemEntries(plan.OutputFolder).Length > 0)
                throw new IOException($"Output folder is not empty; refusing to overwrite: {plan.OutputFolder}");
            if (plan.EvaluationSeeds == null || plan.EvaluationSeeds.Length == 0)
                throw new ArgumentException("At least one evaluation seed is required.");
            var seen = new HashSet<int>();
            foreach (int seed in plan.EvaluationSeeds)
            {
                if (!seen.Add(seed))
                    throw new ArgumentException($"Duplicate evaluation seed {seed}.");
                if (plan.TrainingEpisodes > 0 && seed >= plan.TrainingSeedStart && seed < plan.TrainingSeedStart + plan.TrainingEpisodes)
                    throw new ArgumentException($"Evaluation seed {seed} is also a training seed.");
            }
            if (plan.SampleIntervalSeconds < plan.BaseConfig.TimeStep)
                throw new ArgumentException("Sample interval must be at least one tick.");
            if (plan.BaseConfig.PreyCount <= 0)
                throw new ArgumentException("PreyCount must be positive.");
        }

        private int Train()
        {
            SimulationConfig config = ConfigFor(Scenario.Adaptive);
            var world = new SimulationWorld(config);
            AttachEvents(world);
            for (int e = 0; e < plan.TrainingEpisodes; e++)
            {
                RunEpisode(world, e, plan.TrainingSeedStart + e, RunMode.Train, null);
                if ((e + 1) % 25 == 0 || e + 1 == plan.TrainingEpisodes)
                    log($"train {e + 1}/{plan.TrainingEpisodes}: survival {world.AlivePreyCount}/{world.PreyCount}, " +
                        $"reward {QLearningDiagnostics.EpisodeReward(world):0.0}");
            }
            QLearningCheckpoint.Save(world, CheckpointPath);
            return plan.TrainingEpisodes;
        }

        private void Evaluate(Scenario scenario, bool hasCheckpoint)
        {
            SimulationConfig config = ConfigFor(scenario);
            var world = new SimulationWorld(config);
            AttachEvents(world);
            if (config.UsesLearning && hasCheckpoint)
                QLearningCheckpoint.Load(world, CheckpointPath);

            int captures = 0;
            for (int k = 0; k < plan.EvaluationSeeds.Length; k++)
            {
                string before = QLearningDiagnostics.Fingerprint(world);
                RunEpisode(world, k, plan.EvaluationSeeds[k], RunMode.Evaluate, before);
                captures += world.Captures;
            }
            log($"evaluate {Letter(scenario)}: {plan.EvaluationSeeds.Length} seeds, {captures} captures in total");
        }

        private SimulationConfig ConfigFor(Scenario scenario)
        {
            SimulationConfig config = ConfigReflection.Clone(plan.BaseConfig);
            config.Scenario = scenario;
            return config;
        }

        private void RunEpisode(SimulationWorld world, int episode, int seed, RunMode mode, string digestBefore)
        {
            var clock = Stopwatch.StartNew();
            int sampleTicks = Math.Max(1, (int)Math.Round(plan.SampleIntervalSeconds / world.Config.TimeStep));
            var means = new MetricMeans();

            world.ResetEpisode(episode, seed, mode);
            Sample(world, means, false);
            while (!world.IsEpisodeOver)
            {
                world.Step();
                if (world.Tick % sampleTicks == 0 || world.IsEpisodeOver)
                    Sample(world, means, true);
            }

            string digestAfter = digestBefore != null ? QLearningDiagnostics.Fingerprint(world) : null;
            int initial = world.PreyCount;
            int alive = world.AlivePreyCount;
            WriteRow(episodes, Identity(world),
                F(world.Time), I(world.Tick), I(initial), I(alive), I(world.Captures), F(alive / (float)initial),
                F(means.Polarization.Value), F(means.ClusterSize.Value), F(means.Nearest.Value),
                F(world.PreyEnergySpent), F(QLearningDiagnostics.EpisodeReward(world)),
                clock.Elapsed.TotalSeconds.ToString("0.####", CultureInfo.InvariantCulture),
                world.EndReason.ToString(), I(world.PredatorCount), I(world.AttackAttempts), I(world.ContactCount),
                F(means.ClusterCount.Value), F(means.Isolated.Value), F(means.MaxCluster.Value),
                digestBefore ?? Na, digestAfter ?? Na);
        }

        // Episode means skip the spawn sample (tick 0): random placement is not behaviour.
        private void Sample(SimulationWorld world, MetricMeans means, bool includeInMeans)
        {
            SchoolSample s = SchoolMetrics.Measure(world, plan.ClusterRadius);
            if (includeInMeans)
                means.Add(s);
            int initial = world.PreyCount;
            WriteRow(series, Identity(world),
                I(world.Tick), F(world.Time), I(initial), I(s.Alive), I(initial - s.Alive), I(world.PredatorCount),
                F(s.Alive / (float)initial), F(s.Polarization), I(s.ClusterCount), I(s.Isolated),
                F(s.MeanClusterSize), I(s.MaxClusterSize), F(s.MeanNearestNeighbor), F(s.MeanEnergy),
                F(world.PreyEnergySpent), F(QLearningDiagnostics.EpisodeReward(world)));
        }

        private void AttachEvents(SimulationWorld world)
        {
            if (events == null)
                return;
            world.Captured += e => WriteRow(events, Identity(world), I(e.Tick), F(e.Time), "capture",
                I(e.PreyId), I(e.PredatorId), Na);
            world.Attack += e => WriteRow(events, Identity(world), I(e.Tick), F(e.Time),
                e.Outcome == AttackOutcome.Started ? "attack_started" : "attack_failed",
                I(e.PredatorId), e.TargetId >= 0 ? I(e.TargetId) : Na, Na);
        }

        private string[] Identity(SimulationWorld world)
        {
            return new[] { plan.RunId, Letter(world.Config.Scenario), world.Mode.ToString(), I(world.Seed), I(world.Episode) };
        }

        public static string Letter(Scenario scenario) =>
            scenario == Scenario.Independent ? "A" : scenario == Scenario.Social ? "B" : "C";

        private StreamWriter OpenCsv(string name, string[] columns)
        {
            var writer = new StreamWriter(Path.Combine(plan.OutputFolder, name), false, new UTF8Encoding(false));
            writer.NewLine = "\n";
            writer.WriteLine(string.Join(",", columns));
            return writer;
        }

        private static void WriteRow(StreamWriter writer, string[] identity, params string[] values)
        {
            writer.Write(string.Join(",", identity));
            writer.Write(',');
            writer.WriteLine(string.Join(",", values));
        }

        private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static string I(int? value) => value.HasValue ? I(value.Value) : Na;
        private static string F(float value) => value.ToString("G7", CultureInfo.InvariantCulture);
        private static string F(float? value) => value.HasValue && !float.IsNaN(value.Value) ? F(value.Value) : Na;

        private void WriteConfig(string status, int trainedEpisodes, double wallSeconds)
        {
            var json = new StringBuilder();
            json.Append("{\n");
            Field(json, "run_id", Quote(plan.RunId));
            Field(json, "status", Quote(status));
            Field(json, "created_utc", Quote(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)));
            Field(json, "wall_time_s", wallSeconds.ToString("0.###", CultureInfo.InvariantCulture));
            Field(json, "training_episodes_planned", I(plan.TrainingEpisodes));
            Field(json, "training_episodes_completed", I(trainedEpisodes));
            Field(json, "training_seed_start", I(plan.TrainingSeedStart));
            Field(json, "training_seeds", plan.TrainingEpisodes > 0
                ? $"\"{plan.TrainingSeedStart}..{plan.TrainingSeedStart + plan.TrainingEpisodes - 1}\"" : "[]");
            var seeds = new List<string>();
            foreach (int seed in plan.EvaluationSeeds) seeds.Add(I(seed));
            Field(json, "evaluation_seeds", "[" + string.Join(", ", seeds) + "]");
            var scenarios = new List<string>();
            foreach (Scenario scenario in plan.EvaluationScenarios) scenarios.Add(Quote(Letter(scenario)));
            Field(json, "evaluation_scenarios", "[" + string.Join(", ", scenarios) + "]");
            Field(json, "evaluation_checkpoint", plan.TrainingEpisodes > 0 || !string.IsNullOrEmpty(plan.EvaluationCheckpoint) ? Quote("checkpoint_q.bin") : "null");
            if (!string.IsNullOrEmpty(plan.EvaluationCheckpoint))
                Field(json, "source_checkpoint", Quote(plan.EvaluationCheckpoint));
            Field(json, "sample_interval_s", F(plan.SampleIntervalSeconds));
            Field(json, "cluster_radius", F(plan.ClusterRadius));
            Field(json, "metric_definitions", Quote(
                "polarization=|mean unit heading| of living sardines; clusters=connected components of the proximity graph " +
                "(distance <= cluster_radius) with size >= 2; isolated_prey=components of size 1; mean_cluster_size excludes " +
                "singletons; max_cluster_size=largest component including singletons; episode means average the samples " +
                "after tick 0; energy_spent=sum of energy consumed by sardines (recovery not subtracted); reward=sum of " +
                "individual Q rewards over all initial sardines (NA in A/B)."));
            foreach (KeyValuePair<string, string> entry in plan.Metadata)
                Field(json, entry.Key, Quote(entry.Value));
            Field(json, "simulation_note", Quote("simulation.Scenario is overridden per treatment (A/B/C); everything else is shared."));
            json.Append("  \"simulation\": ");
            ConfigReflection.WriteJson(json, plan.BaseConfig, 1);
            json.Append("\n}\n");
            File.WriteAllText(Path.Combine(plan.OutputFolder, "config.json"), json.ToString(), new UTF8Encoding(false));
        }

        private static void Field(StringBuilder json, string name, string value)
        {
            json.Append("  ").Append(Quote(name)).Append(": ").Append(value).Append(",\n");
        }

        internal static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            foreach (char c in value ?? string.Empty)
            {
                if (c == '"' || c == '\\') result.Append('\\').Append(c);
                else if (c == '\n') result.Append("\\n");
                else if (c < ' ') result.Append(' ');
                else result.Append(c);
            }
            return result.Append('"').ToString();
        }

        private sealed class MetricMeans
        {
            public readonly Average Polarization = new Average();
            public readonly Average ClusterSize = new Average();
            public readonly Average Nearest = new Average();
            public readonly Average ClusterCount = new Average();
            public readonly Average Isolated = new Average();
            public readonly Average MaxCluster = new Average();

            public void Add(SchoolSample s)
            {
                Polarization.Add(s.Polarization);
                ClusterSize.Add(s.MeanClusterSize);
                Nearest.Add(s.MeanNearestNeighbor);
                ClusterCount.Add(s.ClusterCount);
                Isolated.Add(s.Isolated);
                MaxCluster.Add(s.MaxClusterSize);
            }
        }

        private sealed class Average
        {
            private double sum;
            private int count;
            public void Add(float? value) { if (value.HasValue) { sum += value.Value; count++; } }
            public void Add(int? value) { if (value.HasValue) { sum += value.Value; count++; } }
            public float? Value => count > 0 ? (float)(sum / count) : (float?)null;
        }
    }
}
