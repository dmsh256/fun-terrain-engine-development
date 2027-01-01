using System.Collections.Generic;
using Generators.MeshGenerator;
using UnityEngine;
using WorldGeneration.Geology;
using TerrainHeights = Generators.HeightMap.HeightMap;

namespace Generators.Cliffs
{
    internal static class CliffTerrainModifier
    {
        private const float RecessDepthForFullShelter = 4f;
        private const float OutcropScaleFraction = 0.69f;
        private const float OutcropBlendRange = 0.55f;
        private const float BareFootWidth = 5f;
        private const float TalusBaseWidth = 3f;
        private const float MaxDepositPerHalfDrop = 0.4f;
        private const float BaseDebrisSupply = 0.45f;
        private const float ShelterBonus = 0.32f;

        public static TerrainHeights Shape(TerrainHeights terrainHeights, CliffPlan cliffPlan, Vector2Int coord,
            float step)
        {
            IReadOnlyList<CliffPlan.Segment> segments = cliffPlan.At(coord);
            if (segments == null)
                return terrainHeights;

            float[,] heights = terrainHeights.values;
            int intervalCount = heights.GetLength(0) - 3;
            Vector2 origin = (Vector2)coord * (intervalCount * step);
            CliffSample[,] field = new CliffSample[intervalCount + 3, intervalCount + 3];
            ContourSurface surface = new(cliffPlan, origin, intervalCount, step);
            SampleSegments(segments, field, heights, cliffPlan, origin, step, surface.phase);
            ShapeShoulders(field, heights, cliffPlan, step, surface.phase);
            bool hasInfluence = SetInfluence(field, surface.ground, cliffPlan.rimExposureWidth, intervalCount);
            (float low, float high) = surface.BuildPatches(heights, field);

            if (surface.HasWalls && cliffPlan.rocks != null)
            {
                cliffPlan.rocks.Place(surface, heights, intervalCount * step);
                surface.IndexRocks();
            }

            if (hasInfluence && cliffPlan.talusDensity > 0 && cliffPlan.talusHeight > 0)
                TalusGenerator.Scatter(surface, field, cliffPlan, coord, step);

            return new TerrainHeights(heights, low, high, terrainHeights.GetHeightMultiplier(),
                contours: hasInfluence || surface.HasWalls ? surface : null);
        }

        private static void SampleSegments(IReadOnlyList<CliffPlan.Segment> segments, CliffSample[,] field,
            float[,] heights, CliffPlan cliffPlan, Vector2 origin, float step, float phase)
        {
            int intervalCount = heights.GetLength(0) - 3;
            float rimNoiseScale = Mathf.Max(4 * step, 5 * cliffPlan.rimVariation);

            void SamplePosition(int x, int y, ref CliffSample sample)
            {
                Vector2 worldPosition = origin + new Vector2(x - 1, y - 1) * step;
                float formationU = (CliffPattern.Cosine * worldPosition.x + CliffPattern.Sine * worldPosition.y)
                    / cliffPlan.formationScale + phase;
                float formationV = (CliffPattern.Cosine * worldPosition.y - CliffPattern.Sine * worldPosition.x)
                    / cliffPlan.formationScale - phase;
                // Fixed noise offsets keep the two warp axes independent.
                sample.formationOffset = cliffPlan.formationDepth * new Vector2(
                    CliffSurface.Noise(formationU + 11, formationV),
                    CliffSurface.Noise(formationV - 29, formationU + 47));
                float rimU = worldPosition.x / rimNoiseScale + phase, rimV = worldPosition.y / rimNoiseScale - phase;
                sample.warpedPosition = worldPosition - sample.formationOffset + cliffPlan.rimVariation * new Vector2(
                    CliffSurface.Noise(rimU, rimV), CliffSurface.Noise(rimV + 31, rimU - 17));
            }

            foreach (CliffPlan.Segment segment in segments)
            {
                Vector2 segmentDirection = segment.b - segment.a;
                Vector2 margin = Vector2.one * (cliffPlan.shoulder + cliffPlan.rimVariation + cliffPlan.formationDepth);
                Vector2Int min = Vector2Int.FloorToInt((Vector2.Min(segment.a, segment.b) - origin - margin) / step) +
                                 Vector2Int.one;
                Vector2Int max = Vector2Int.CeilToInt((Vector2.Max(segment.a, segment.b) - origin + margin) / step) +
                                 Vector2Int.one;
                for (int y = Mathf.Max(0, min.y); y <= Mathf.Min(intervalCount + 2, max.y); y++)
                for (int x = Mathf.Max(0, min.x); x <= Mathf.Min(intervalCount + 2, max.x); x++)
                {
                    ref CliffSample sample = ref field[x, y];
                    if (!sample.sampled)
                    {
                        sample.sampled = true;
                        SamplePosition(x, y, ref sample);
                        sample.originalHeight = heights[x, y];
                        sample.distance = cliffPlan.shoulder;
                    }

                    Vector2 delta = sample.warpedPosition - segment.a;
                    float segmentFraction =
                        Mathf.Clamp01(Vector2.Dot(delta, segmentDirection) / segmentDirection.sqrMagnitude);
                    Vector2 offset = delta - segmentDirection * segmentFraction;
                    if (offset.sqrMagnitude >= sample.distance * sample.distance)
                        continue;

                    sample.distance = offset.magnitude;
                    sample.pathId = segment.pathId;
                    sample.pathDistance = Mathf.Lerp(segment.startDistance, segment.endDistance, segmentFraction);
                    sample.downhill = segment.downhill;
                    sample.uphill = Vector2.Dot(offset, segment.downhill) <= 0;
                    // Recesses weather down into saddles between resistant spurs.
                    float projection = Vector2.Dot(sample.formationOffset, sample.downhill);
                    float erosion = Mathf.SmoothStep(0, cliffPlan.recessErosion,
                        -projection / RecessDepthForFullShelter);
                    sample.halfDrop = Mathf.Clamp(
                        0.5f * (1 - erosion) * Mathf.Lerp(segment.startDrop, segment.endDrop, segmentFraction),
                        0, Mathf.Max(0, sample.originalHeight - cliffPlan.water));
                }
            }
        }

        private static void ShapeShoulders(CliffSample[,] field, float[,] heights, CliffPlan cliffPlan, float step,
            float phase)
        {
            int intervalCount = heights.GetLength(0) - 3;
            // Form a wedge from the actual lower shoulder. Sample accumulation
            // along the source contour so each pocket spreads away from the face.
            for (int z = 0; z <= intervalCount + 2; z++)
            for (int x = 0; x <= intervalCount + 2; x++)
            {
                ref CliffSample sample = ref field[x, z];
                if (sample.halfDrop <= 0)
                    continue;

                Vector2 contourPosition = sample.warpedPosition - sample.downhill * sample.SignedDistance;
                if (cliffPlan.outcropBreaks > 0)
                {
                    // Weaken the whole cross-section together, including the shoulders.
                    // Wide weak zones retain the uncut hillside between outcrops.
                    float outcropScale = Mathf.Max(cliffPlan.formationScale * OutcropScaleFraction, 3 * step);
                    float strength = CliffSurface.Noise(contourPosition.x / outcropScale + phase,
                        contourPosition.y / outcropScale + 93f);
                    float threshold = cliffPlan.outcropBreaks - 1f;
                    sample.halfDrop *= Mathf.SmoothStep(0, 1, (strength - threshold) / OutcropBlendRange);
                    if (sample.halfDrop <= 0)
                        continue;
                }

                sample.footWidth = Mathf.Min(cliffPlan.shoulder, BareFootWidth);
                if (cliffPlan.talusHeight > 0)
                {
                    float pocket = CliffSurface.Noise(contourPosition.x / cliffPlan.talusPocketScale + phase,
                        contourPosition.y / cliffPlan.talusPocketScale - 53);
                    float shelter = Mathf.Clamp01(-Vector2.Dot(sample.formationOffset, sample.downhill) /
                                                  RecessDepthForFullShelter);
                    float supply = Mathf.SmoothStep(0, 1, BaseDebrisSupply + pocket + ShelterBonus * shelter);
                    sample.depositDepth = Mathf.Min(cliffPlan.talusHeight, MaxDepositPerHalfDrop * sample.halfDrop) *
                                          supply;
                    sample.footWidth = Mathf.Min(cliffPlan.shoulder,
                        TalusBaseWidth + cliffPlan.talusSpread * sample.depositDepth);
                }

                float blend = Mathf.SmoothStep(1, 0, sample.distance / cliffPlan.shoulder);
                float fill = sample.depositDepth * Mathf.Clamp01(1 - sample.distance / sample.footWidth);
                heights[x, z] = sample.originalHeight +
                                (sample.uphill ? sample.halfDrop * blend : fill - sample.halfDrop * blend);
            }
        }

        private static bool SetInfluence(CliffSample[,] field, CliffGroundSampler ground, float rimExposureWidth,
            int intervalCount)
        {
            bool hasInfluence = false;
            for (int z = 0; z <= intervalCount; z++)
            for (int x = 0; x <= intervalCount; x++)
            {
                ref CliffSample sample = ref field[x + 1, z + 1];
                if (sample.halfDrop <= 0) continue;
                float width = sample.uphill ? rimExposureWidth : sample.footWidth;
                float weight = Mathf.Clamp01(1 - sample.distance / width) *
                               CliffGroundSampler.Strength(2 * sample.halfDrop);
                if (weight <= 0) continue;
                ground.SetInfluence(x, z, sample.uphill ? new Vector2(weight, 0) : new Vector2(0, weight));
                hasInfluence = true;
            }

            return hasInfluence;
        }

        internal struct CliffSample
        {
            public float distance, halfDrop, originalHeight, depositDepth, footWidth;
            public float pathDistance;
            public int pathId;
            public Vector2 downhill, warpedPosition, formationOffset;
            public bool sampled, uphill;
            public float SignedDistance => uphill ? -distance : distance;
        }
    }
}