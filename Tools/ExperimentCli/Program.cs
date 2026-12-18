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
  --scenarios ABC        scenarios to evaluate (default ABC)
  --prey N               sardines (default from SimulationConfig: 30)
  --predators N          marlins (default from SimulationConfig: 1)
  --duration S           episode horizon in simulated seconds (default 60)
  --cluster-radius R     proximity threshold for school metrics (default 3.5)
  --sample-interval S    timeseries period in simulated seconds (default 1)
  --no-events            skip events.csv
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

            string root = RepositoryRoot();
            string runId = Get(options, "run-id", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            var config = new SimulationConfig();
            config.PreyCount = Int(options, "prey", config.PreyCount);
            config.PredatorCount = Int(options, "predators", config.PredatorCount);
            config.MaxEpisodeSeconds = Float(options, "duration", config.MaxEpisodeSeconds);

            var plan = new ExperimentPlan
            {
                RunId = runId,
                OutputFolder = Path.GetFullPath(Get(options, "out", Path.Combine(root ?? ".", "Results", runId))),
                BaseConfig = config,
                TrainingEpisodes = Int(options, "train", 300),
                TrainingSeedStart = Int(options, "train-seed-start", 100000),
                EvaluationSeeds = Enumerable.Range(1, Int(options, "eval-seeds", 20)).ToArray(),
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
