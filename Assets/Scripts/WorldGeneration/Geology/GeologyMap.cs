using Generators.HeightMap;
using Settings;
using UnityEngine;
using WorldGeneration;
using WorldGeneration.WorldStructuralModifiers;

namespace WorldGeneration.Geology
{
    public sealed class GeologyMap
    {
        public struct Sample
        {
            public float height, hardness, relief, potential;
            public Vector2 downhill;
        }

        public readonly Sample[,] samples;
        public readonly Vector2 origin;
        public readonly float step, water, radius;
        public readonly int size, seed;
        public float minHeight = float.PositiveInfinity, maxHeight = float.NegativeInfinity;
        public float maxRelief, maxPotential;

        public static GeologyMap Generate(WorldStructure structure, WorldSettings world, HeightMapSettings heights, MeshSettings mesh,
            int seed, int size, Vector2 center, float span, float radius, float fullRelief, float rockScale)
        {
            float step = span / (size - 1);
            Vector2 origin = center - Vector2.one * (span * 0.5f);
            float half = (world.worldSizeInChunksX / 2) * mesh.meshWorldSize;
            // Keep neighboring terrain around a regional view for the uphill/downhill probes.
            radius = Mathf.Min(radius, span * 0.5f);
            int pad = span >= 2 * half ? 0 : Mathf.CeilToInt(radius / step);
            int count = size + 2 * pad;
            Vector2 start = origin - Vector2.one * (step * pad);
            float scale = heights.useHeightMultiplier ? heights.heightMultiplier : 1f;
            Bounds area = new(new Vector3(center.x, 0, center.y), Vector3.one * (count * step + 2 * mesh.meshScale));
            var modifiers = structure.structuralModifiers.FindAll(m => m.bounds.Intersects(area));
            // The chunk mesh renders sample [1,1] at its local origin.
            float[,] raw = new StructuralHeightMapGenerator().GenerateStructuralHeightMap(count, count, heights,
                start + Vector2.one * mesh.meshScale, modifiers, step, world.worldStructureScale);
            for (int y = 0; y < count; y++)
            for (int x = 0; x < count; x++)
                raw[x,y] *= scale;

            var rng = new System.Random(seed ^ 0x342A);
            Vector2 offset = new(rng.Next(100, 5000), rng.Next(100, 5000));
            float Hardness(Vector2 pos)
            {
                Vector2 p = pos / rockScale + offset;
                float noise = 0.8f * Mathf.PerlinNoise(p.x, p.y) + 0.2f * Mathf.PerlinNoise(p.x * 3, p.y * 3);
                return Mathf.InverseLerp(0.22f, 0.78f, noise);
            }

            return new GeologyMap(raw, pad, origin, step, half, world.waterLevel * scale,
                seed, radius, fullRelief, Hardness);
        }

        // Four opposing pairs cover eight directions. Select the strongest consistent
        // hillside across three scales, without inferring a wall from one steep triangle.
        private static readonly Vector2[] Axes = {
            Vector2.right, Vector2.up, new(0.70710678f, 0.70710678f), new(-0.70710678f, 0.70710678f)
        };

        internal GeologyMap(float[,] h, int pad, Vector2 origin, float step, float half, float water,
            int seed, float radius, float fullRelief, System.Func<Vector2,float> hardness)
        {
            this.origin = origin;
            this.step = step;
            this.water = water;
            this.radius = radius;
            this.seed = seed;
            int last = h.GetLength(0) - 1;
            size = last + 1 - 2 * pad;
            samples = new Sample[size,size];
            float Read(Vector2 p)
            {
                int x = Mathf.Clamp(Mathf.FloorToInt(p.x), 0, last-1);
                int y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, last-1);
                return Mathf.Lerp(Mathf.Lerp(h[x,y], h[x+1,y], p.x-x),
                    Mathf.Lerp(h[x,y+1], h[x+1,y+1], p.x-x), p.y-y);
            }

            float[] radii = { radius / 7.5f, radius * 0.4f, radius };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new(x+pad, y+pad);
                Vector2 pos = origin + new Vector2(x,y) * step;
                ref Sample s = ref samples[x,y];
                s.height = h[x+pad,y+pad];
                s.hardness = hardness(pos);
                minHeight = Mathf.Min(minHeight, s.height);
                maxHeight = Mathf.Max(maxHeight, s.height);
                float best = 0;
                foreach (float distance in radii)
                {
                    float r = Mathf.Max(1, distance / step);
                    Vector2 gradient = Vector2.zero;
                    float strongest = 0, usable = 0, totalDrop = 0;
                    int pairs = 0;
                    foreach (Vector2 axis in Axes)
                    {
                        Vector2 d = axis * r;
                        float dx = Mathf.Abs(d.x);
                        if (p.x < dx || p.x > last-dx ||
                            p.y < d.y || p.y > last-d.y ||
                            Mathf.Abs(pos.x) + dx*step > half || Mathf.Abs(pos.y) + d.y*step > half)
                            continue;
                        float a = Read(p+d), b = Read(p-d);
                        float drop = Mathf.Abs(a-b);
                        totalDrop += drop;
                        strongest = Mathf.Max(strongest, drop);
                        // Both sides must contribute relief. Don't borrow submerged terrain.
                        float up = Mathf.Max(a,b) - s.height;
                        float down = s.height - Mathf.Max(water, Mathf.Min(a,b));
                        usable = Mathf.Max(usable, 2 * Mathf.Min(up, down));
                        gradient += axis * (b-a);
                        pairs++;
                    }
                    if (pairs < 2 || strongest < 0.001f) continue;
                    s.relief = Mathf.Max(s.relief, strongest);
                    // Normalize the vector sum against the response of an ideal planar slope.
                    float coherence = Mathf.Clamp01(1.21f * gradient.magnitude / totalDrop);
                    float score = Mathf.Clamp01(usable / fullRelief) * coherence;
                    if (score > best || s.downhill == Vector2.zero)
                    {
                        best = score;
                        s.downhill = gradient.normalized;
                    }
                }
                s.potential = s.hardness * best;
                maxRelief = Mathf.Max(maxRelief, s.relief);
                maxPotential = Mathf.Max(maxPotential, s.potential);
            }
        }
    }
}
