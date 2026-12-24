using TerrainHeights = Generators.HeightMap.HeightMap;
using Settings.WorldStructuralModifiers;
using UnityEngine;

namespace Generators.MeshGenerator
{
    // Local X runs along the rim, Y runs up the wall and the exposed side faces -Z.
    public sealed class CliffSurface
    {
        public readonly int first, last, row, rows;
        public readonly float[] foot;
        private readonly float amplitude, phase, spacing;

        private CliffSurface(int intervals, float step, CliffSettings settings, int seed)
        {
            spacing = step;
            int half = Mathf.Clamp(Mathf.RoundToInt(settings.length / (2 * step)), 2, intervals / 2 - 3);
            first = 1 + intervals / 2 - half;
            last = first + half * 2;
            row = 1 + intervals / 3;
            rows = Mathf.Clamp(Mathf.CeilToInt(settings.height / step), 2, 64);
            amplitude = Mathf.Clamp(settings.displacement, 0, settings.height * 0.15f);
            phase = (seed & 1023) * 0.17f;
            foot = new float[last - first + 1];
        }

        // Called once on the worker, after biome shaping and scaling, before publishing the map.
        public static TerrainHeights RaiseShelf(TerrainHeights map, float step, CliffSettings settings, int seed)
        {
            float[,] h = map.values;
            int intervals = h.GetLength(0) - 3;
            CliffSurface wall = new(intervals, step, settings, seed);
            int back = intervals - 1;
            for (int x = wall.first; x <= wall.last; x++)
            {
                wall.foot[x - wall.first] = h[x, wall.row];
                int edge = Mathf.Min(x - wall.first, wall.last - x);
                float lift = settings.height * Mathf.SmoothStep(0, 1, edge * 4f / (wall.last - wall.first));
                for (int z = wall.row; z < back; z++)
                {
                    float t = (z - wall.row) / (float)(back - wall.row);
                    h[x, z] += lift * (1 - Mathf.SmoothStep(0, 1, (t - 0.2f) / 0.8f));
                }
            }
            float min = float.MaxValue, max = float.MinValue;
            foreach (float value in h)
            {
                min = Mathf.Min(min, value);
                max = Mathf.Max(max, value);
            }
            foreach (float value in wall.foot)
                min = Mathf.Min(min, value);
            return new TerrainHeights(h, min, max, map.GetHeightMultiplier(), wall);
        }

        public bool NearFace(Vector3 local) =>
            local.x >= (first - 2) * spacing && local.x <= last * spacing &&
            Mathf.Abs(local.z - (row - 1) * spacing) <= amplitude + spacing;

        public Vector3 FacePoint(Vector3 top, int column, int level)
        {
            float bottom = foot[column];
            if (level == rows) return top;
            if (level == 0) return new Vector3(top.x, bottom, top.z);

            float t = level / (float)rows;
            float y = Mathf.Lerp(bottom, top.y, t);
            float x = top.x + phase;
            // Broad folds with smaller, tilted strata. Pin both seams and taper the ends.
            float relief = 0.65f * Noise(x * 0.16f, y * 0.07f)
                         + 0.35f * Noise(x * 0.09f, y * 0.38f + x * 0.05f);
            float envelope = 4 * t * (1 - t) * Mathf.Min(amplitude, (top.y - bottom) * 0.15f);
            return new Vector3(top.x, y, top.z - relief * envelope);
        }

        private static float Noise(float u, float v)
        {
            // Interpolate a stable lattice without touching Unity's global random state.
            static float Sample(int x, int y)
            {
                uint bits = unchecked((uint)(x * 374761393 + y * 668265263));
                bits = unchecked((bits ^ (bits >> 13)) * 1274126177u);
                return (bits >> 8) / 8388608f - 1f;
            }

            int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
            float a = Mathf.SmoothStep(0, 1, u - x);
            float b = Mathf.SmoothStep(0, 1, v - y);
            return Mathf.Lerp(Mathf.Lerp(Sample(x, y), Sample(x + 1, y), a),
                              Mathf.Lerp(Sample(x, y + 1), Sample(x + 1, y + 1), a), b);
        }
    }
}
