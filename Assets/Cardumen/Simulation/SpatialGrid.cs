using System.Collections.Generic;
using UnityEngine;

namespace Cardumen
{
    // Uniform 3D hash grid over one snapshot. Queries return candidate indices that
    // pass the exact distance test, sorted by index for a stable order.
    public sealed class SpatialGrid
    {
        private readonly float cellSize;
        private readonly Dictionary<(int, int, int), List<int>> cells = new Dictionary<(int, int, int), List<int>>();
        private IReadOnlyList<Vector3> positions;

        public SpatialGrid(float cellSize)
        {
            this.cellSize = Mathf.Max(0.01f, cellSize);
        }

        public void Build(IReadOnlyList<Vector3> snapshotPositions, IReadOnlyList<bool> active)
        {
            foreach (List<int> cell in cells.Values)
                cell.Clear();

            positions = snapshotPositions;
            for (int i = 0; i < snapshotPositions.Count; i++)
            {
                if (!active[i])
                    continue;

                (int, int, int) key = CellOf(snapshotPositions[i]);
                if (!cells.TryGetValue(key, out List<int> cell))
                {
                    cell = new List<int>();
                    cells.Add(key, cell);
                }
                cell.Add(i);
            }
        }

        public void Query(Vector3 center, float radius, int excludeIndex, List<int> results)
        {
            results.Clear();
            if (positions == null || radius < 0f)
                return;

            float radiusSquared = radius * radius;
            (int minX, int minY, int minZ) = CellOf(center - Vector3.one * radius);
            (int maxX, int maxY, int maxZ) = CellOf(center + Vector3.one * radius);

            for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
            for (int z = minZ; z <= maxZ; z++)
            {
                if (!cells.TryGetValue((x, y, z), out List<int> cell))
                    continue;

                for (int k = 0; k < cell.Count; k++)
                {
                    int index = cell[k];
                    if (index != excludeIndex && (positions[index] - center).sqrMagnitude <= radiusSquared)
                        results.Add(index);
                }
            }

            results.Sort();
        }

        private (int, int, int) CellOf(Vector3 position)
        {
            return (
                Mathf.FloorToInt(position.x / cellSize),
                Mathf.FloorToInt(position.y / cellSize),
                Mathf.FloorToInt(position.z / cellSize));
        }
    }
}
