using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    // Global measurements of the living sardines, for analysis only. Nothing here is
    // ever given to an agent. Undefined values are null (written as NA).
    public readonly struct SchoolSample
    {
        public SchoolSample(int alive, float? polarization, int? clusterCount, int? isolated,
            float? meanClusterSize, int? maxClusterSize, float? meanNearestNeighbor, float? meanEnergy)
        {
            Alive = alive;
            Polarization = polarization;
            ClusterCount = clusterCount;
            Isolated = isolated;
            MeanClusterSize = meanClusterSize;
            MaxClusterSize = maxClusterSize;
            MeanNearestNeighbor = meanNearestNeighbor;
            MeanEnergy = meanEnergy;
        }

        public int Alive { get; }
        // |mean of unit headings|; null with no moving fish.
        public float? Polarization { get; }
        // Connected components of size >= 2 under the cluster radius.
        public int? ClusterCount { get; }
        // Fish with no other fish within the cluster radius (components of size 1).
        public int? Isolated { get; }
        // Mean size of components of size >= 2; null when there is none.
        public float? MeanClusterSize { get; }
        // Largest component, singletons included (1 if every fish is isolated).
        public int? MaxClusterSize { get; }
        // Null with fewer than two fish.
        public float? MeanNearestNeighbor { get; }
        public float? MeanEnergy { get; }
    }

    public static class SchoolMetrics
    {
        private const float MinimumSpeed = 1e-4f;

        public static SchoolSample Measure(SimulationWorld world, float clusterRadius)
        {
            var alive = new List<AgentBody>(world.PreyCount);
            for (int i = 0; i < world.PreyCount; i++)
            {
                if (world.IsPreyAlive(i))
                    alive.Add(world.PreyBodies[i]);
            }
            return Measure(alive, clusterRadius);
        }

        // bodies: the living sardines only.
        public static SchoolSample Measure(IReadOnlyList<AgentBody> bodies, float clusterRadius)
        {
            var positions = new List<Vector3>(bodies.Count);
            Vector3 headingSum = Vector3.zero;
            int moving = 0;
            float energySum = 0f;
            for (int i = 0; i < bodies.Count; i++)
            {
                AgentBody body = bodies[i];
                positions.Add(body.Position);
                energySum += body.Energy;
                if (body.Speed > MinimumSpeed)
                {
                    headingSum += body.Forward.normalized;
                    moving++;
                }
            }

            int n = positions.Count;
            if (n == 0)
                return new SchoolSample(0, null, null, null, null, null, null, null);

            float? polarization = moving > 0 ? Mathf.Min(1f, (headingSum / moving).magnitude) : (float?)null;

            // Nearest neighbour and proximity graph in one O(n^2) pass; fine for a few hundred fish.
            var parent = new int[n];
            for (int i = 0; i < n; i++)
                parent[i] = i;
            var nearest = new float[n];
            for (int i = 0; i < n; i++)
                nearest[i] = float.PositiveInfinity;
            float clusterSquared = clusterRadius * clusterRadius;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    float squared = (positions[i] - positions[j]).sqrMagnitude;
                    if (squared < nearest[i]) nearest[i] = squared;
                    if (squared < nearest[j]) nearest[j] = squared;
                    if (squared <= clusterSquared)
                        Union(parent, i, j);
                }
            }

            float? meanNearest = null;
            if (n >= 2)
            {
                double sum = 0;
                for (int i = 0; i < n; i++)
                    sum += Mathf.Sqrt(nearest[i]);
                meanNearest = (float)(sum / n);
            }

            var sizes = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int root = Find(parent, i);
                sizes.TryGetValue(root, out int size);
                sizes[root] = size + 1;
            }

            int clusters = 0, isolated = 0, inClusters = 0, largest = 0;
            foreach (int size in sizes.Values)
            {
                if (size > largest) largest = size;
                if (size == 1)
                {
                    isolated++;
                }
                else
                {
                    clusters++;
                    inClusters += size;
                }
            }

            return new SchoolSample(n, polarization, clusters, isolated,
                clusters > 0 ? inClusters / (float)clusters : (float?)null,
                largest, meanNearest, energySum / n);
        }

        private static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        private static void Union(int[] parent, int a, int b)
        {
            int ra = Find(parent, a), rb = Find(parent, b);
            if (ra != rb)
                parent[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);
        }
    }
}
