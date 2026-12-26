using System.Collections.Generic;
using UnityEngine;
using Column = Generators.MeshGenerator.ContourSurface.Column;
using Patch = Generators.MeshGenerator.ContourSurface.Patch;

namespace Generators.MeshGenerator
{
    internal sealed class CliffGroundSampler
    {
        private const float FullInfluenceDrop = 2f;
        private const float BarycentricTolerance = 0.0001f;

        private readonly Dictionary<int, Patch> patches;
        private readonly int intervalCount;

        private readonly float step;

        // X is exposed rim, Y is debris at the foot. Keep the field on chunks
        // touched only by a shoulder so the material crosses chunk borders.
        private readonly Vector2[,] influence;

        internal CliffGroundSampler(Dictionary<int, Patch> patches, int intervals, float step)
        {
            this.patches = patches;
            intervalCount = intervals;
            this.step = step;
            influence = new Vector2[intervalCount + 1, intervalCount + 1];
        }

        internal void SetInfluence(int x, int z, Vector2 value) => influence[x, z] = value;
        internal static float Strength(float drop) => Mathf.SmoothStep(0, 1, drop / FullInfluenceDrop);

        internal Vector2 GridInfluence(int x, int z) => influence[x, z];

        internal Vector2 GroundInfluence(Vector3 p, Patch patch)
        {
            Column column = p.Equals(patch.left.top) || p.Equals(patch.left.bottom) ? patch.left : patch.right;
            float drop = column.top.y - column.bottom.y;
            if (!(drop > 0))
                return influence[Mathf.RoundToInt(p.x / step), Mathf.RoundToInt(p.z / step)];

            if (p.Equals(column.top))
                return new Vector2(Strength(drop), 0);

            return p.Equals(column.bottom)
                ? new Vector2(0, Strength(drop))
                : influence[Mathf.RoundToInt(p.x / step), Mathf.RoundToInt(p.z / step)];
        }

        public Vector2 SampleInfluence(Vector3 local)
        {
            if (TryGround(local, out _, out _, out Vector2 weights))
                return weights;

            int x = Mathf.Clamp((int)(local.x / step), 0, intervalCount - 1), z = Mathf.Clamp((int)(local.z / step), 0, intervalCount - 1);
            float u = Mathf.Clamp01(local.x / step - x), v = Mathf.Clamp01(local.z / step - z);

            return influence[x, z] * (1 - Mathf.Max(u, v)) + influence[x + 1, z + 1] * Mathf.Min(u, v)
                                                           + (u > v ? influence[x + 1, z] : influence[x, z + 1]) *
                                                           Mathf.Abs(u - v);
        }

        // Match the split ground at the cliff and the LOD0 triangle diagonal
        // elsewhere. Beyond this chunk only the padded edge samples are known.
        internal float FootprintHeight(Vector3 local, float[,] heights)
        {
            if (TrySample(local, out float ground)) return ground;
            float x = Mathf.Clamp(local.x / step + 1, 0, intervalCount + 2);
            float z = Mathf.Clamp(local.z / step + 1, 0, intervalCount + 2);
            int i = Mathf.Min((int)x, intervalCount + 1), j = Mathf.Min((int)z, intervalCount + 1);
            float u = x - i, v = z - j;

            return u <= v
                ? heights[i, j] * (1 - v) + heights[i, j + 1] * (v - u) + heights[i + 1, j + 1] * u
                : heights[i, j] * (1 - u) + heights[i + 1, j] * (u - v) + heights[i + 1, j + 1] * v;
        }

        public bool TrySample(Vector3 local, out float height) => TryGround(local, out height, out _, out _);

        public bool TryGround(Vector3 local, out float height, out Vector3 normal, out Vector2 weights)
        {
            height = 0;
            normal = Vector3.up;
            weights = default;
            int x = Mathf.Clamp((int)(local.x / step), 0, intervalCount - 1), z = Mathf.Clamp((int)(local.z / step), 0, intervalCount - 1);
            int key = 2 * (z * intervalCount + x) + (local.x - x * step > local.z - z * step ? 1 : 0);
            if (!patches.TryGetValue(key, out Patch patch))
                return false;

            foreach ((Vector3 a, Vector3 b, Vector3 c) in patch.ground)
            {
                Vector3 edgeAB = b - a, edgeAC = c - a, fromA = local - a;
                float determinant = edgeAB.x * edgeAC.z - edgeAB.z * edgeAC.x;
                float weightB = (fromA.x * edgeAC.z - fromA.z * edgeAC.x) / determinant;
                float weightC = (edgeAB.x * fromA.z - edgeAB.z * fromA.x) / determinant;
                if (weightB < -BarycentricTolerance || weightC < -BarycentricTolerance || weightB + weightC > 1f + BarycentricTolerance)
                    continue;

                height = a.y + weightB * edgeAB.y + weightC * edgeAC.y;
                normal = Vector3.Cross(edgeAB, edgeAC).normalized;
                weights = GroundInfluence(a, patch) * (1 - weightB - weightC) + GroundInfluence(b, patch) * weightB + GroundInfluence(c, patch) * weightC;

                return true;
            }

            return false;
        }
    }
}
