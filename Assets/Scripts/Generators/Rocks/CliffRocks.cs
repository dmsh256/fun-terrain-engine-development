using System;
using System.Collections.Generic;
using Settings.WorldStructuralModifiers;
using UnityEngine;

namespace Generators.MeshGenerator
{
    internal sealed class CliffRocks
    {
        private const int VariantCount = 32;
        private const int VariantSeedStride = 104729;
        private const float MaxBurialMargin = 0.55f;
        private const float BurialMarginFraction = 0.1f;
        private const float BaseHeightFraction = 0.18f;
        private const float SlotInset = 0.24f;
        private const float BaseWidth = 2.2f;
        private const float WidthPerMetreOfDrop = 0.93f;
        private const float MaxBaseWidth = 9.5f;
        private const float WidthMultiplier = 0.77f, WidthVariation = 0.47f;
        private const float DepthToWidth = 0.59f, DepthVariation = 0.26f;
        private const float HeightToDrop = 0.63f, HeightVariation = 0.59f;
        private const float MinimumSpurDrop = 5f;
        private const float SpurSideOffset = 0.31f;
        private const float SpurForwardOffset = 0.24f;
        private const float SpurWidthFraction = 0.57f;
        private const float SpurDepthFraction = 0.72f;

        internal readonly struct Instance
        {
            public readonly RockFormationGenerator.Geometry geometry;
            public readonly Vector3 pivot, scale;
            private readonly Vector3 right;
            private readonly Vector3 forward;

            public Instance(RockFormationGenerator.Geometry geometry, Vector3 pivot, Vector3 size, float yaw)
            {
                this.geometry = geometry;
                this.pivot = pivot;
                Vector3 sourceSize = RockFormationSettings.DefaultSize;
                scale = new Vector3(size.x / sourceSize.x, size.y / sourceSize.y, size.z / sourceSize.z);
                forward = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
                right = new Vector3(forward.z, 0, -forward.x);
            }

            public Vector3 Rotate(Vector3 p) => right * p.x + Vector3.up * p.y + forward * p.z;

            private float RadiusX => 2.45f * scale.x;
            private float RadiusZ => 2.1f * scale.z;
            internal float FootprintRadius => Mathf.Max(RadiusX, RadiusZ);

            public bool Covers(Vector3 point)
            {
                // An inscribed ellipse leaves space for grass in the joints.
                Vector3 d = point - pivot;
                float u = Vector3.Dot(d, right) / RadiusX;
                float v = Vector3.Dot(d, forward) / RadiusZ;

                return u * u + v * v < 1;
            }
        }

        private readonly Lazy<RockFormationGenerator.Geometry>[] shapes = new Lazy<RockFormationGenerator.Geometry>[VariantCount];
        private readonly float spacing, coverage, minimumPillarDrop, spurChance;
        private readonly int seed;

        internal CliffRocks(CliffSettings cliffSettings, int seed)
        {
            this.seed = seed;
            spacing = Mathf.Clamp(cliffSettings.rockSpacing, 3, 15);
            coverage = Mathf.Clamp01(cliffSettings.rockCoverage);
            minimumPillarDrop = Mathf.Max(0, cliffSettings.minimumPillarDrop);
            spurChance = Mathf.Clamp01(cliffSettings.spurChance);
            int resolution = Mathf.Clamp(cliffSettings.rockResolution, 4, 16);
            for (int i = 0; i < shapes.Length; i++)
            {
                int variant = unchecked(seed + i * VariantSeedStride);
                shapes[i] = new Lazy<RockFormationGenerator.Geometry>(() =>
                    RockFormationGenerator.Generate(new RockFormationSettings
                    {
                        seed = variant, resolution = resolution,
                        taper = 0.25f + 0.26f * CliffSurface.Sample(variant, 11),
                        lean = 0.25f * CliffSurface.Sample(variant, 19),
                        bevel = 0.52f + 0.28f * CliffSurface.Sample(variant, 31),
                        fractureDepth = 0.17f, creaseAngle = 47
                    }));
            }
        }

        internal void Place(ContourSurface surface, float[,] heights, float chunkSize)
        {
            void Ground(int variant, Vector3 foot, Vector3 size, float yaw)
            {
                RockFormationGenerator.Geometry shape = shapes[(int)((uint)variant % (uint)shapes.Length)].Value;
                Instance rock = new(shape, foot, size, yaw);
                float margin = Mathf.Min(MaxBurialMargin, BurialMarginFraction * size.z);
                float burial = margin;
                // The source pivot is at the lowest point of a rounded base.
                // Sink its lower 18% under the actual slope, keeping the crown
                // fixed. A vertex at height fraction f moves down by (1-f)*burial.
                foreach (Vector3 vertex in shape.vertices)
                {
                    float heightFraction = vertex.y / RockFormationSettings.DefaultSize.y;
                    if (heightFraction > BaseHeightFraction)
                        continue;

                    Vector3 point = foot + rock.Rotate(Vector3.Scale(vertex, rock.scale));
                    float ground = surface.FootprintHeight(point, heights);
                    burial = Mathf.Max(burial, (point.y - ground + margin) / (1 - heightFraction));
                }

                // A nearby second cliff must not stretch this rock into a ravine.
                burial = Mathf.Min(burial, 0.5f * size.y + size.z);
                surface.rocks.Add(new Instance(shape, foot - Vector3.up * burial,
                    size + Vector3.up * burial, yaw));
            }

            // Half-open intervals give a shared column just one owner. Spacing
            // and variation follow the world path, independent of chunk order.
            HashSet<(int, int)> used = new();
            foreach (ContourSurface.Patch patch in surface.patches.Values)
            {
                ContourSurface.Column startColumn = patch.left;
                ContourSurface.Column endColumn = patch.right;
                if (startColumn.pathId == 0 || startColumn.pathId != endColumn.pathId) continue;
                if (startColumn.distance > endColumn.distance) (startColumn, endColumn) = (endColumn, startColumn);
                float segmentLength = endColumn.distance - startColumn.distance;
                if (segmentLength <= 0 || segmentLength > 4 * Vector3.Distance(startColumn.bottom, endColumn.bottom)) continue;
                for (int slot = Mathf.FloorToInt(startColumn.distance / spacing);
                     slot <= Mathf.FloorToInt(endColumn.distance / spacing);
                     slot++)
                {
                    int pillarSeed = CliffPattern.CellSeed(seed, startColumn.pathId, slot);
                    float Roll(int channel) => 0.5f + 0.5f * CliffSurface.Sample(pillarSeed, channel);
                    float pathDistance = (slot + SlotInset + (1f - 2f * SlotInset) * Roll(1)) * spacing;
                    if (pathDistance < startColumn.distance || pathDistance >= endColumn.distance || Roll(2) >= coverage)
                        continue;

                    float segmentFraction = (pathDistance - startColumn.distance) / segmentLength;
                    Vector3 foot = Vector3.Lerp(startColumn.bottom, endColumn.bottom, segmentFraction);
                    float drop = Mathf.Lerp(startColumn.top.y, endColumn.top.y, segmentFraction) - foot.y;
                    Vector2 outward = Vector2.Lerp(startColumn.outward, endColumn.outward, segmentFraction).normalized;
                    if (drop < minimumPillarDrop || outward == Vector2.zero || !used.Add((startColumn.pathId, slot)))
                        continue;

                    float width = Mathf.Min(BaseWidth + drop * WidthPerMetreOfDrop, MaxBaseWidth)
                                  * (WidthMultiplier + WidthVariation * Roll(3));
                    float depth = width * (DepthToWidth + DepthVariation * Roll(4));
                    float height = drop * (HeightToDrop + HeightVariation * Roll(5));
                    Vector3 normal = new(outward.x, 0, outward.y);
                    float yaw = Mathf.Atan2(outward.x, outward.y);
                    Vector3 pivot = foot + normal * (depth * (0.30f * Roll(6) - 0.21f));
                    Ground(pillarSeed, pivot, new Vector3(width, height, depth), yaw + 0.65f * (Roll(7) - 0.5f));

                    // A shorter spur embedded in the lower part of some pillars.
                    if (drop < MinimumSpurDrop || spurChance <= 0 || Roll(8) > spurChance)
                        continue;

                    Vector3 tangent = new(outward.y, 0, -outward.x);
                    Vector3 spur = pivot + tangent * (width * (Roll(9) > 0.5f ? SpurSideOffset : -SpurSideOffset)) +
                                   normal * (depth * SpurForwardOffset);
                    // The neighboring chunk owns the ground and debris beyond this edge.
                    if (spur.x < 0 || spur.x > chunkSize || spur.z < 0 || spur.z > chunkSize)
                        continue;

                    Vector3 spurSize = new(width * SpurWidthFraction, drop * (0.28f + 0.32f * Roll(10)),
                        depth * SpurDepthFraction);
                    Ground(pillarSeed + 13, spur, spurSize, yaw + Roll(11) - 0.5f);
                }
            }
        }
    }

    public partial class MeshData
    {
        internal void AppendRocks(List<CliffRocks.Instance> rocks, float size)
        {
            int vertex = vertices.Length, index = triangles.Length;
            int totalVertices = vertex, totalIndices = index;
            foreach (CliffRocks.Instance rock in rocks)
            {
                totalVertices += rock.geometry.vertices.Length;
                totalIndices += rock.geometry.triangles.Length;
            }

            Array.Resize(ref vertices, totalVertices);
            Array.Resize(ref uvs, totalVertices);
            Array.Resize(ref uv2s, totalVertices);
            Array.Resize(ref cliffWeights, totalVertices);
            Array.Resize(ref triangles, totalIndices);
            if (!useFlatShading) Array.Resize(ref bakedNormals, totalVertices);

            foreach (CliffRocks.Instance rock in rocks)
            {
                RockFormationGenerator.Geometry source = rock.geometry;
                foreach (int i in source.triangles) triangles[index++] = vertex + i;
                Vector3 s = rock.scale;
                Vector3 inverse = new(1 / s.x, 1 / s.y, 1 / s.z);
                for (int i = 0; i < source.vertices.Length; i++, vertex++)
                {
                    Vector3 p = rock.pivot + rock.Rotate(Vector3.Scale(source.vertices[i], s));
                    vertices[vertex] = p;
                    uvs[vertex] = new Vector2(Mathf.Clamp01(p.x / size), Mathf.Clamp01(p.z / size));
                    uv2s[vertex] = new Vector2(0, 2);
                    if (!useFlatShading)
                        bakedNormals[vertex] = rock.Rotate(Vector3.Scale(source.normals[i], inverse)).normalized;
                }
            }

            triangleIndex = index;
        }
    }
}
