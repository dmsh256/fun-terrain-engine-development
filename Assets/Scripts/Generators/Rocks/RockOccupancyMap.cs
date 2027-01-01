using System.Collections.Generic;
using Generators.Rocks;
using UnityEngine;

namespace Generators.MeshGenerator
{
    // Index the bounding circle of each footprint, then test the actual rotated ellipse.
    internal sealed class RockOccupancyMap
    {
        private const float CellSize = 8f;
        private readonly Dictionary<Vector2Int, List<int>> cells = new();
        private readonly IReadOnlyList<CliffRocks.Instance> rocks;

        internal RockOccupancyMap(IReadOnlyList<CliffRocks.Instance> rocks)
        {
            this.rocks = rocks;
            for (int i = 0; i < rocks.Count; i++)
            {
                CliffRocks.Instance rock = rocks[i];
                float radius = rock.FootprintRadius;
                Vector2Int min = Cell(rock.pivot, -radius);
                Vector2Int max = Cell(rock.pivot, radius);
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    Vector2Int key = new(x, z);
                    if (!cells.TryGetValue(key, out List<int> indices))
                        cells.Add(key, indices = new List<int>());
                    indices.Add(i);
                }
            }
        }

        private static Vector2Int Cell(Vector3 p, float offset = 0) =>
            new(Mathf.FloorToInt((p.x + offset) / CellSize), Mathf.FloorToInt((p.z + offset) / CellSize));

        internal bool Contains(Vector3 local)
        {
            if (!cells.TryGetValue(Cell(local), out List<int> indices)) 
                return false;
            
            foreach (int i in indices)
                if (rocks[i].Covers(local))
                    return true;
            
            return false;
        }
    }
}