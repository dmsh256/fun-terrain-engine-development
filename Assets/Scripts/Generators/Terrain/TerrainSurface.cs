using Generators.MeshGenerator;
using UnityEngine;
using TerrainHeights = Generators.HeightMap.HeightMap;

namespace Generators.Terrain
{
    public readonly struct TerrainSurface
    {
        internal readonly PersistentSurface detail;
        
        public (float rim, float foot) CliffInfluence(Vector3 local) => Map.CliffInfluence(local);

        public bool IsRefined(int x, int z) => x >= 0 && z >= 0 && x < Cells && z < Cells &&
                                               detail != null && detail.Contains(x, z);

        public readonly TerrainHeights Map;
        public readonly float Spacing;
        public int Cells => Map.values.GetLength(0) - 3;

        private TerrainSurface(TerrainHeights map, float spacing)
        {
            detail = null;
            Map = map;
            Spacing = spacing;
        }

        public TerrainSurface(TerrainHeights map, float spacing, Vector2 origin, SurfaceRefinement settings,
            int seed) : this(map, spacing)
        {
            if (settings.cellBudget <= 0) 
                return;
            
            PersistentSurface persistentSurface = new(this, origin, settings, seed);
            if (persistentSurface.Count > 0)
                detail = persistentSurface;
        }

        internal Vector3 Vertex(int x, int z)
            => new((x - 1) * Spacing, Map.values[x, z], (z - 1) * Spacing);

        public float Height(Vector3 local) => Sample(local, out _);

        public float Sample(Vector3 local, out Vector3 normal)
        {
            if (detail != null && detail.TrySample(this, local, out float refined, out normal))
                return refined;

            if (Map.contours != null && Map.contours.TryGround(local, out float ground, out normal, out _))
                return ground;

            return SampleGrid(Map.values, Spacing, local, Map.cliff, out normal);
        }

        // The visible outer edge uses the last interior triangle. Footprints
        // extending beyond the chunk can still sample one cell of padding.
        private static int Cell(float p, int cells) =>
            p < 0 ? 0 : p > cells ? cells + 1 : Mathf.Min((int)p + 1, cells);

        internal static float SampleGrid(float[,] heights, float step, Vector3 localCoords, CliffSurface cliffSurface,
            out Vector3 normal)
        {
            float x = localCoords.x / step, z = localCoords.z / step;
            int i = Cell(x, heights.GetLength(0) - 3);
            int j = Cell(z, heights.GetLength(1) - 3);
            float u = Mathf.Clamp01(x - (i - 1)), v = Mathf.Clamp01(z - (j - 1));
            float a = heights[i, j], b = heights[i + 1, j];
            float c = heights[i, j + 1], d = heights[i + 1, j + 1];
            if (cliffSurface != null && j + 1 == cliffSurface.row && i >= cliffSurface.first && i < cliffSurface.last)
            {
                c = cliffSurface.foot[i - cliffSurface.first];
                d = cliffSurface.foot[i + 1 - cliffSurface.first];
            }

            // Match the a-c-d / d-b-a diagonal, including the tie at u == v.
            float dx = u <= v ? d - c : b - a;
            float dz = u <= v ? c - a : d - b;
            normal = new Vector3(-dx, step, -dz).normalized;

            return u <= v
                ? a * (1 - v) + c * (v - u) + d * u
                : a * (1 - u) + b * (u - v) + d * v;
        }
    }
}