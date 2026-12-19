using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Cardumen
{
    public static class QLearningCheckpoint
    {
        private const int Schema = 1;
        private const string Magic = "CardumenQ";

        public static void Save(SimulationWorld world, string path)
        {
            QLearningPreyController[] controllers = GetControllers(world);
            if (world.EndReason == EpisodeEndReason.None || world.Mode != RunMode.Train)
                throw new InvalidOperationException("Save a completed training episode.");

            string target = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Magic);
                    writer.Write(Schema);
                    writer.Write(world.Config.Learning.States);
                    writer.Write(world.Config.Learning.Actions);
                    writer.Write(controllers.Length);
                    writer.Write(Signature(world.Config));
                    writer.Write(world.Episode);
                    writer.Write(world.Seed);
                    for (int i = 0; i < controllers.Length; i++)
                    {
                        writer.Write(i);
                        writer.Write(controllers[i].Updates);
                        foreach (float value in controllers[i].Table.CopyValues())
                            writer.Write(value);
                    }
                }
                if (File.Exists(target))
                    File.Replace(temporary, target, null);
                else
                    File.Move(temporary, target);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        public static (int Episode, int Seed) Load(SimulationWorld world, string path)
        {
            using (var stream = File.OpenRead(path))
                return Load(world, stream);
        }

        public static (int Episode, int Seed) Load(SimulationWorld world, byte[] data)
        {
            using (var stream = new MemoryStream(data, false))
                return Load(world, stream);
        }

        private static (int Episode, int Seed) Load(SimulationWorld world, Stream stream)
        {
            QLearningPreyController[] controllers = GetControllers(world);
            int size = world.Config.Learning.States * world.Config.Learning.Actions;
            var values = new float[controllers.Length][];
            var updates = new long[controllers.Length];
            int episode;
            int seed;
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadString() != Magic || reader.ReadInt32() != Schema ||
                    reader.ReadInt32() != world.Config.Learning.States || reader.ReadInt32() != world.Config.Learning.Actions ||
                    reader.ReadInt32() != controllers.Length || reader.ReadString() != Signature(world.Config))
                    throw new InvalidDataException("Incompatible Q-Learning checkpoint.");

                episode = reader.ReadInt32();
                seed = reader.ReadInt32();
                for (int i = 0; i < controllers.Length; i++)
                {
                    if (reader.ReadInt32() != i)
                        throw new InvalidDataException("Unexpected sardine ID.");
                    updates[i] = reader.ReadInt64();
                    if (updates[i] < 0)
                        throw new InvalidDataException("Invalid update count.");
                    values[i] = new float[size];
                    for (int j = 0; j < size; j++)
                    {
                        float value = reader.ReadSingle();
                        if (float.IsNaN(value) || float.IsInfinity(value))
                            throw new InvalidDataException("Non-finite Q value.");
                        values[i][j] = value;
                    }
                }
                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Unexpected checkpoint data.");
            }

            for (int i = 0; i < controllers.Length; i++)
                controllers[i].RestoreLearning(values[i], updates[i]);
            return (episode, seed);
        }

        public static void Clear(SimulationWorld world)
        {
            foreach (QLearningPreyController controller in GetControllers(world))
                controller.ClearLearning();
        }

        private static QLearningPreyController[] GetControllers(SimulationWorld world)
        {
            if (!world.IsEpisodeOver || !world.Config.UsesLearning)
                throw new InvalidOperationException("Checkpoint operations require scenario C between episodes.");
            var result = new QLearningPreyController[world.PreyCount];
            for (int i = 0; i < result.Length; i++)
                result[i] = world.GetPrey(i) as QLearningPreyController ??
                    throw new InvalidOperationException("Scenario C requires individual Q-Learning controllers.");
            return result;
        }

        private static string Signature(SimulationConfig config)
        {
            QLearningSettings q = config.Learning;
            PreySteeringSettings s = config.PreySteering;
            PredatorSettings p = config.Predator;
            var values = new[]
            {
                q.Alpha, q.Gamma, q.Epsilon, q.NearThreatFraction, q.MediumDensity, q.HighDensity,
                q.EnergyThreshold, q.LowCohesionMultiplier, q.HighCohesionMultiplier, q.SurvivalPerSecond,
                q.CapturePenalty, q.EnergyWeight, q.ContactPenalty,
                s.PerceptionRadius, s.SeparationRadius, s.ExplorationWeight, s.SeparationWeight,
                s.AlignmentWeight, s.CohesionWeight, s.EvasionWeight, s.ThreatMemorySeconds,
                s.MinimumRecoverySeconds, s.RecoveryEnergyThreshold,
                config.TimeStep, config.DecisionInterval, config.MaxEpisodeSeconds, config.PredatorCount,
                config.PreyThreatRadius, config.CaptureRadius, config.PreyBodyRadius, config.PredatorBodyRadius,
                config.HalfExtents.x, config.HalfExtents.y, config.HalfExtents.z, config.BoundaryMargin,
                config.ContainmentWeight, config.ExplorationNoise,
                p.PerceptionRadius, p.FieldOfViewHalfAngle, p.TargetMemorySeconds, p.AttackRange,
                p.AttackDurationSeconds, p.RecoverySeconds, p.MinEnergyToAttack, p.RecoveryEnergyThreshold,
                p.ChaseSpeed, p.RecoverSpeed, p.ExplorationWeight, p.AvoidanceRadius, p.AvoidanceWeight
            };
            var signature = new StringBuilder();
            foreach (float value in values)
                signature.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
            AppendLocomotion(signature, config.PreyLocomotion);
            AppendLocomotion(signature, config.PredatorLocomotion);
            if (q.ClosingState || q.DangerWeight != 0f || q.VariableBurst || q.DecayEpisodes > 0)
            {
                foreach (float value in new[] { q.ClosingState ? 1f : 0f, q.DangerWeight,
                    q.VariableBurst ? 1f : 0f, q.DecayEpisodes, q.FinalAlpha, q.FinalEpsilon })
                    signature.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
            }
            return signature.ToString();
        }

        private static void AppendLocomotion(StringBuilder signature, LocomotionSettings locomotion)
        {
            foreach (float value in new[] { locomotion.CruiseSpeed, locomotion.BurstSpeed,
                locomotion.Acceleration, locomotion.TurnRadiansPerSecond,
                locomotion.EffortEnergyPerSecond, locomotion.RecoveryEnergyPerSecond })
                signature.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        }
    }
}
