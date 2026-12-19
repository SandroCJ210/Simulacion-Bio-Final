using System;
using System.IO;
using System.Security.Cryptography;

namespace Cardumen
{
    // Read-only measurements for the experiment runner, including captured sardines.
    public static class QLearningDiagnostics
    {
        public static float? EpisodeReward(SimulationWorld world)
        {
            if (!world.Config.UsesLearning)
                return null;

            float total = 0f;
            for (int i = 0; i < world.PreyCount; i++)
                total += GetController(world, i).EpisodeReward;
            return total;
        }

        // Take before and after an evaluation episode, outside the per-tick loop.
        // Includes update counters so even updates that leave Q unchanged are detected.
        public static string Fingerprint(SimulationWorld world)
        {
            if (!world.Config.UsesLearning)
                return null;

            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            using (var hash = SHA256.Create())
            {
                writer.Write(world.Config.Learning.States);
                writer.Write(world.Config.Learning.Actions);
                writer.Write(world.PreyCount);
                for (int i = 0; i < world.PreyCount; i++)
                {
                    QLearningPreyController controller = GetController(world, i);
                    writer.Write(i);
                    writer.Write(controller.Updates);
                    foreach (float value in controller.Table.CopyValues())
                        writer.Write(value);
                }
                writer.Flush();
                stream.Position = 0;
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
        }

        private static QLearningPreyController GetController(SimulationWorld world, int id)
        {
            return world.GetPrey(id) as QLearningPreyController ??
                throw new InvalidOperationException("Scenario C requires individual Q-Learning controllers.");
        }
    }
}
