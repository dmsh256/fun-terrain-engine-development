using Generators.MeshGenerator;
using UnityEngine;
using WorldGeneration.Geology;
using CliffSample = Generators.Cliffs.CliffTerrainModifier.CliffSample;

namespace Generators.Cliffs
{
    internal static class TalusGenerator
    {
        private const float FullDensityDepth = 1.4f;
        private const float CellJitter = 0.38f;
        private const float FootEdgeMargin = 0.08f;

        // Each chunk owns a half-open range of jittered cells. Plan these on
        // the terrain worker without consuming the vegetation random stream.
        internal static void Scatter(ContourSurface surface, CliffSample[,] field, CliffPlan cliffPlan,
            Vector2Int coord,
            float step)
        {
            int intervalCount = field.GetLength(0) - 3;
            int subdivisions = Mathf.Max(1, Mathf.RoundToInt(step / cliffPlan.talusSpacing));
            float cellSize = step / subdivisions;
            for (int z = 0; z < intervalCount; z++)
            for (int x = 0; x < intervalCount; x++)
            {
                float footWeightSum = surface.GridInfluence(x, z).y + surface.GridInfluence(x + 1, z).y + surface.GridInfluence(x, z + 1).y + surface.GridInfluence(x + 1, z + 1).y;
                if (footWeightSum <= 0)
                    continue;

                float meanDeposit = 0.25f * (field[x + 1, z + 1].depositDepth + field[x + 2, z + 1].depositDepth + field[x + 1, z + 2].depositDepth + field[x + 2, z + 2].depositDepth);
                float baseChance = cliffPlan.talusDensity * Mathf.Clamp01(meanDeposit / FullDensityDepth) * Mathf.Min(1, cellSize * cellSize);
                for (int j = 0; j < subdivisions; j++)
                for (int i = 0; i < subdivisions; i++)
                {
                    int worldCellX = (coord.x * intervalCount + x) * subdivisions + i;
                    int worldCellZ = (coord.y * intervalCount + z) * subdivisions + j;
                    int cellSeed = CliffPattern.CellSeed(cliffPlan.seed, worldCellX, worldCellZ);
                    float roll = 0.5f + 0.5f * CliffSurface.Sample(cellSeed, 11);
                    if (roll >= TwoAttemptChance(baseChance))
                        continue;

                    Vector3 candidate = new(
                        x * step + cellSize * (i + 0.5f + CellJitter * CliffSurface.Sample(cellSeed, 17)), 0,
                        z * step + cellSize * (j + 0.5f + CellJitter * CliffSurface.Sample(cellSeed, 29)));
                    Vector2 weights = surface.SampleInfluence(candidate);
                    if (weights.x > 0 || weights.y < FootEdgeMargin || weights.y > 1f - FootEdgeMargin)
                        continue;

                    float weightedChance = baseChance * weights.y;
                    if (roll >= TwoAttemptChance(weightedChance) || surface.InsideRock(candidate))
                        continue;

                    surface.talus.Add((candidate, cellSeed));
                }
            }
        }

        // Same roll for the upper bound and the weighted test keeps existing fragments in place.
        private static float TwoAttemptChance(float probability) => probability * (2f - probability);
    }
}