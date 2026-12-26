using System.Collections.Generic;
using Settings;
using Settings.WorldStructuralModifiers;
using UnityEngine;
using WorldGeneration.WorldStructuralModifiers;

namespace WorldGeneration.Geology
{
    public sealed class CliffPlan
    {
        public readonly struct Segment
        {
            public readonly Vector2 a, b, downhill;
            public readonly float startDrop, endDrop;
            public readonly int pathId;
            public readonly float startDistance, endDistance;

            public Segment(Vector2 a, Vector2 b, Vector2 downhill, float startDrop, float endDrop,
                int pathId, float startDistance, float endDistance)
            {
                this.pathId = pathId;
                this.startDistance = startDistance;
                this.endDistance = endDistance;
                this.a = a;
                this.b = b;
                this.downhill = downhill;
                this.startDrop = startDrop;
                this.endDrop = endDrop;
            }
        }

        private readonly Dictionary<Vector2Int, List<Segment>> chunks = new();
        public readonly float shoulder, water, displacement;
        public readonly float rimVariation, bedThickness;
        public readonly float formationDepth, formationScale, outcropBreaks;
        public readonly float talusHeight, talusDensity;
        internal readonly float rimExposureWidth, recessErosion;
        internal readonly float talusPocketScale, talusSpread, talusSpacing;
        internal readonly Generators.MeshGenerator.CliffRocks rocks;
        public readonly int seed, rows;
        public int PathCount { get; private set; }

        public IReadOnlyList<Segment> At(Vector2Int coord) =>
            chunks.TryGetValue(coord, out List<Segment> segments) ? segments : null;

        public static CliffPlan Build(WorldStructure structure, WorldSettings world, HeightMapSettings heights,
            MeshSettings mesh)
        {
            CliffSettings settings = world.cliffSettings;
            GeologySettings g = settings.geology ?? new GeologySettings();
            float span = 2f * (world.worldSizeInChunksX / 2) * mesh.meshWorldSize;
            GeologyMap map = GeologyMap.Generate(structure, world, heights, mesh, WorldContextSettings.Seed,
                g.resolution + 1, Vector2.zero, span, g.radius, g.fullRelief, g.rockScale);
            List<List<Vector2>> paths = GeologyContours.Select(map, g.interval, g.threshold, g.minLength, g.separation);

            return new CliffPlan(map, paths, settings, mesh.meshWorldSize, mesh.meshScale);
        }

        internal CliffPlan(GeologyMap map, List<List<Vector2>> paths, CliffSettings settings, float chunkSize,
            float step)
        {
            seed = map.seed;
            water = map.water;
            shoulder = Mathf.Max(step * 2, settings.shoulderWidth);
            displacement = Mathf.Clamp(settings.displacement, 0, step * 0.8f);
            rimVariation = Mathf.Clamp(settings.rimVariation, 0, shoulder * 0.25f);
            formationDepth = Mathf.Clamp(settings.formationDepth, 0, shoulder * 0.35f);
            formationScale = Mathf.Max(8f, Mathf.Max(settings.formationScale, 4f * formationDepth));
            outcropBreaks = Mathf.Clamp01(settings.outcropBreaks);
            talusHeight = Mathf.Clamp(settings.talusHeight, 0, shoulder * 0.2f);
            talusDensity = Mathf.Clamp01(settings.talusDensity);
            rimExposureWidth = Mathf.Clamp(settings.rimExposureWidth, 0.1f, shoulder);
            recessErosion = Mathf.Clamp01(settings.recessErosion);
            talusPocketScale = Mathf.Max(1f, settings.talusPocketScale);
            talusSpread = Mathf.Max(0f, settings.talusSpread);
            talusSpacing = Mathf.Max(0.5f, settings.talusSpacing);
            if (settings.generateRockFormations && settings.rockCoverage > 0)
                rocks = new Generators.MeshGenerator.CliffRocks(settings, seed);
            bedThickness = Mathf.Max(1f, settings.bedThickness);
            float spacing = Mathf.Min(step, bedThickness * 0.25f);
            rows = Mathf.Clamp(Mathf.CeilToInt(settings.height / spacing), 3, 48);

            float Elevation(Vector2 p)
            {
                float u = Mathf.Clamp(p.x, 0, map.size - 1), v = Mathf.Clamp(p.y, 0, map.size - 1);
                int x = Mathf.Min((int)u, map.size - 2), y = Mathf.Min((int)v, map.size - 2);
                GeologyMap.Sample[,] h = map.samples;

                return Mathf.Lerp(Mathf.Lerp(h[x, y].height, h[x + 1, y].height, u - x),
                    Mathf.Lerp(h[x, y + 1].height, h[x + 1, y + 1].height, u - x), v - y);
            }

            int pathId = 0;
            foreach (List<Vector2> path in paths)
            {
                pathId++;
                int last = path.Count - 1;
                bool closed = path[0] == path[last];
                float[] distance = new float[path.Count];
                Vector2[] normals = new Vector2[path.Count];
                float vote = 0;
                for (int i = 1; i <= last; i++)
                {
                    Vector2 d = path[i] - path[i - 1];
                    distance[i] = distance[i - 1] + d.magnitude * map.step;
                    Vector2 n = new Vector2(-d.y, d.x).normalized;
                    Vector2 mid = (path[i] + path[i - 1]) * 0.5f;
                    vote += d.magnitude * (Elevation(mid - n * 0.25f) - Elevation(mid + n * 0.25f));
                    normals[i] += n;
                    normals[i - 1] += n;
                }

                if (closed)
                    normals[0] = normals[last] = normals[0] + normals[last];

                float sign = vote >= 0 ? 1 : -1;
                float[] drops = new float[path.Count];
                for (int i = 0; i <= last; i++)
                {
                    Vector2 probe = normals[i].normalized * (sign * shoulder / map.step);
                    float h = Elevation(path[i]);
                    float budget = Mathf.Min(Elevation(path[i] - probe) - h,
                        h - Mathf.Max(water, Elevation(path[i] + probe)));
                    float fade = closed
                        ? 1
                        : Mathf.SmoothStep(0, 1,
                            Mathf.Min(distance[i], distance[last] - distance[i]) /
                            Mathf.Min(shoulder, distance[last] * 0.35f));
                    drops[i] = Mathf.Clamp(2 * budget * settings.reliefFraction, 0, settings.height) * fade;
                }

                bool active = false;
                for (int i = 1; i <= last; i++)
                {
                    Vector2 a = map.origin + path[i - 1] * map.step, b = map.origin + path[i] * map.step;
                    Vector2 d = b - a;
                    if (d.sqrMagnitude < 0.000001f || Mathf.Max(drops[i - 1], drops[i]) < 0.01f) continue;
                    Segment segment = new(a, b, new Vector2(-d.y, d.x).normalized * sign, drops[i - 1], drops[i],
                        pathId, distance[i - 1], distance[i]);
                    Vector2 margin = Vector2.one * (shoulder + rimVariation + formationDepth + 2 * step);
                    Vector2Int min = Vector2Int.FloorToInt((Vector2.Min(a, b) - margin) / chunkSize);
                    Vector2Int max = Vector2Int.FloorToInt((Vector2.Max(a, b) + margin) / chunkSize);
                    for (int z = min.y; z <= max.y; z++)
                    for (int x = min.x; x <= max.x; x++)
                    {
                        Vector2Int coord = new(x, z);
                        if (!chunks.TryGetValue(coord, out List<Segment> list)) chunks.Add(coord, list = new());
                        list.Add(segment);
                    }

                    active = true;
                }

                if (active)
                    PathCount++;
            }
        }
    }
}
