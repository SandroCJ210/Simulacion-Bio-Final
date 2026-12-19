using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Cardumen;

internal static class Program
{
    private const string Usage = @"Headless A/B/C experiment runner (render-independent, fixed step).

  --run-id ID            batch id (default: timestamp)
  --out DIR              output folder, must be new or empty (default: Results/<run-id>)
  --train N              scenario C training episodes before evaluation (default 300; 0 = untrained C)
  --train-seed-start S   training episode e uses seed S+e (default 100000)
  --eval-seeds N         held-out evaluation seeds 1..N (default 20)
  --eval-seed-start S    first evaluation seed (default 1)
  --learning VARIANT    original, closing, danger, burst, decay, combined
  --checkpoint FILE     evaluate existing compatible checkpoint with --train 0
  --fixed-burst F       fixed A/B evasion burst fraction (default 1)
  --scenarios ABC        scenarios to evaluate (default ABC)
  --prey N               sardines (default from SimulationConfig: 30)
  --predators N          marlins (default from SimulationConfig: 1)
  --duration S           episode horizon in simulated seconds (default 60)
  --cluster-radius R     proximity threshold for school metrics (default 3.5)
  --sample-interval S    timeseries period in simulated seconds (default 1)
  --no-events            skip events.csv
  --replay-evidence FILE export verified positions of phase 4 scenario B, seed 12
  --notes TEXT           free text stored in config.json";

    private static int Main(string[] args)
    {
        try
        {
            var options = Parse(args);
            if (options.ContainsKey("help"))
            {
                Console.WriteLine(Usage);
                return 0;
            }
            if (options.TryGetValue("replay-evidence", out string replayFile))
            {
                ReplayEvidence(replayFile);
                return 0;
            }

            string root = RepositoryRoot();
            string runId = Get(options, "run-id", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            var config = new SimulationConfig();
            config.PreyCount = Int(options, "prey", config.PreyCount);
            config.PredatorCount = Int(options, "predators", config.PredatorCount);
            config.MaxEpisodeSeconds = Float(options, "duration", config.MaxEpisodeSeconds);
            config.FixedEvasionBurstFraction = Float(options, "fixed-burst", 1f);
            if (!(config.FixedEvasionBurstFraction >= 0f && config.FixedEvasionBurstFraction <= 1f))
                throw new ArgumentException("Fixed burst fraction must be in [0,1].");
            string variant = Get(options, "learning", "original");
            int trainingEpisodes = Int(options, "train", 300);
            if (variant == "closing" || variant == "combined") config.Learning.ClosingState = true;
            if (variant == "danger" || variant == "combined") config.Learning.DangerWeight = 1f;
            if (variant == "burst" || variant == "combined") config.Learning.VariableBurst = true;
            if (variant == "decay" || variant == "combined") config.Learning.DecayEpisodes = Int(options, "decay-episodes", Math.Max(1, trainingEpisodes - 1));
            if (!new[] { "original", "closing", "danger", "burst", "decay", "combined" }.Contains(variant))
                throw new ArgumentException("Unknown learning variant.");
            string checkpoint = Get(options, "checkpoint", null);
            if (checkpoint != null && trainingEpisodes != 0)
                throw new ArgumentException("--checkpoint requires --train 0.");

            var plan = new ExperimentPlan
            {
                RunId = runId,
                OutputFolder = Path.GetFullPath(Get(options, "out", Path.Combine(root ?? ".", "Results", runId))),
                BaseConfig = config,
                TrainingEpisodes = trainingEpisodes,
                TrainingSeedStart = Int(options, "train-seed-start", 100000),
                EvaluationSeeds = Enumerable.Range(Int(options, "eval-seed-start", 1), Int(options, "eval-seeds", 20)).ToArray(),
                EvaluationCheckpoint = checkpoint == null ? null : Path.GetFullPath(checkpoint),
                EvaluationScenarios = Get(options, "scenarios", "ABC").ToUpperInvariant().Select(ParseScenario).ToArray(),
                ClusterRadius = Float(options, "cluster-radius", 3.5f),
                SampleIntervalSeconds = Float(options, "sample-interval", 1f),
                WriteEvents = !options.ContainsKey("no-events"),
            };
            plan.Metadata["code_commit"] = Git(root, "rev-parse HEAD") ?? "unknown";
            plan.Metadata["code_dirty"] = string.IsNullOrWhiteSpace(Git(root, "status --porcelain -- Assets/Cardumen")) ? "false" : "true";
            plan.Metadata["runner"] = "Tools/ExperimentCli (headless .NET " + Environment.Version + ")";
            plan.Metadata["hardware"] = $"{RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; {Environment.ProcessorCount} logical CPUs";
            plan.Metadata["command_line"] = string.Join(" ", args);
            if (options.TryGetValue("notes", out string notes))
                plan.Metadata["notes"] = notes;

            Console.WriteLine($"Run {runId} -> {plan.OutputFolder}");
            Console.WriteLine($"  {config.PreyCount} sardines, {config.PredatorCount} marlins, {config.MaxEpisodeSeconds} s episodes, " +
                              $"{plan.TrainingEpisodes} training episodes, {plan.EvaluationSeeds.Length} evaluation seeds");
            var clock = Stopwatch.StartNew();
            new ExperimentRunner(plan, Console.WriteLine).Run();
            Console.WriteLine($"Done in {clock.Elapsed.TotalSeconds:0.0} s");
            return 0;
        }
        catch (Exception error) when (error is ArgumentException || error is IOException || error is FormatException)
        {
            Console.Error.WriteLine("Error: " + error.Message);
            return 1;
        }
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        var options = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--"))
                throw new ArgumentException($"Unexpected argument '{args[i]}'. Use --help.");
            string name = args[i].Substring(2);
            bool flag = name == "help" || name == "no-events";
            if (!flag && i + 1 >= args.Length)
                throw new ArgumentException($"--{name} needs a value.");
            options[name] = flag ? "" : args[++i];
        }
        return options;
    }

    // Exact headless replay of the selected event in principal_1m_t500.
    // The measured counts must match the source timeseries before exporting.
    private static void ReplayEvidence(string path)
    {
        var world = new SimulationWorld(new SimulationConfig { Scenario = Scenario.Social });
        world.ResetEpisode(11, 12, RunMode.Evaluate);
        var snapshots = new[] { (tick: 2050, largest: 16), (tick: 2150, largest: 12), (tick: 2300, largest: 27) };
        var rows = new List<string> { "scenario,seed,episode,tick,sim_time_s,agent_id,type,x,y,z,forward_x,forward_y,forward_z,largest_group" };
        foreach (var snapshot in snapshots)
        {
            while (world.Tick < snapshot.tick && !world.IsEpisodeOver)
                world.Step();
            SchoolSample observed = SchoolMetrics.Measure(world, 3.5f);
            if (world.Tick != snapshot.tick || observed.Alive != 29 || observed.MaxClusterSize != snapshot.largest)
                throw new InvalidDataException($"Replay differs from the experimental CSV at tick {snapshot.tick}: alive={observed.Alive}, largest={observed.MaxClusterSize}.");

            for (int i = 0; i < world.PreyCount; i++)
                if (world.IsPreyAlive(i))
                    AddReplayRow(rows, world, i, "sardine", world.PreyBodies[i], snapshot.largest);
            for (int i = 0; i < world.PredatorCount; i++)
                AddReplayRow(rows, world, world.PredatorId(i), "marlin", world.PredatorBodies[i], snapshot.largest);
            Console.WriteLine($"Verified tick {world.Tick}: {observed.Alive} living, largest group {observed.MaxClusterSize}");
        }
        string output = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        using (var file = new FileStream(output, FileMode.CreateNew))
        using (var writer = new StreamWriter(file))
            foreach (string row in rows)
                writer.WriteLine(row);
    }

    private static void AddReplayRow(List<string> rows, SimulationWorld world, int id, string type, AgentBody body, int largest)
    {
        var p = body.Position;
        var f = body.Forward;
        rows.Add(FormattableString.Invariant($"B,12,11,{world.Tick},{world.Time:R},{id},{type},{p.x:R},{p.y:R},{p.z:R},{f.x:R},{f.y:R},{f.z:R},{largest}"));
    }

    private static string Get(Dictionary<string, string> o, string name, string fallback) => o.TryGetValue(name, out string v) ? v : fallback;
    private static int Int(Dictionary<string, string> o, string name, int fallback) =>
        o.TryGetValue(name, out string v) ? int.Parse(v, CultureInfo.InvariantCulture) : fallback;
    private static float Float(Dictionary<string, string> o, string name, float fallback) =>
        o.TryGetValue(name, out string v) ? float.Parse(v, CultureInfo.InvariantCulture) : fallback;

    private static Scenario ParseScenario(char letter)
    {
        switch (letter)
        {
            case 'A': return Scenario.Independent;
            case 'B': return Scenario.Social;
            case 'C': return Scenario.Adaptive;
            default: throw new ArgumentException($"Unknown scenario '{letter}'.");
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")))
                return dir.FullName;
        return null;
    }

    private static string Git(string root, string arguments)
    {
        if (root == null)
            return null;
        try
        {
            var info = new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using (Process process = Process.Start(info))
            {
                string output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                return process.ExitCode == 0 ? output : null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}
