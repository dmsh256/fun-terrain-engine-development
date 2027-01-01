using System;
using System.Collections.Generic;
using Generators.Cliffs;
using Generators.MeshGenerator;
using UnityEngine;

namespace Generators.Terrain
{
    [Serializable]
    public struct SurfaceRefinement
    {
        [Tooltip("Maximum number of physical cells per chunk. Zero disables persistent refinement.")]
        [Range(0, 1024)] public int cellBudget;
        [Min(0)] public float minimumCurvature;
        [Range(0, 1)] public float slopeWeight;
        [Range(0, .3f)] public float rockRelief;
    }

    // Sparse physical cells. Indices below gridCount reference ordinary LOD0 vertices.
    // Other indices address the shared quarter-step lattice in extra.
    internal sealed class PersistentSurface
    {
        private readonly int cells, gridCount;
        private readonly float step;
        private readonly Dictionary<int, (int start, int end)> ranges = new();
        private readonly List<Vector3> extra = new();
        private readonly List<int> indices = new();
        internal int Count => ranges.Count;
        internal bool Contains(int x, int z) => ranges.ContainsKey(z * cells + x);

        internal PersistentSurface(TerrainSurface source, Vector2 origin, SurfaceRefinement settings,
            int seed)
        {
            cells = source.Cells;
            step = source.Spacing;
            gridCount = (cells + 1) * (cells + 1);
            List<int> chosen = SelectCells(source, settings);
            // Establish adjacency before emitting the first transition edge.
            foreach (int key in chosen) 
                ranges.Add(key, default);
            
            BuildGeometry(source, origin, settings.rockRelief, seed, chosen);
        }

        private List<int> SelectCells(TerrainSurface source, SurfaceRefinement settings)
        {
            List<(float score, int key)> candidates = new ();
            HeightMap.HeightMap map = source.Map;
            float[,] h = map.values;
            Dictionary<int, ContourSurface.Patch> cuts = map.contours?.patches;
            for (int z = 0; z < cells; z++)
                for (int x = 0; x < cells; x++)
                {
                    int key = z * cells + x;
                    // Leave split ground, vertical walls and their duplicated rims intact.
                    if ((cuts != null && (cuts.ContainsKey(2 * key) || cuts.ContainsKey(2 * key + 1))) ||
                        (map.cliff != null && (z + 2 == map.cliff.row || z + 1 == map.cliff.row)))
                        continue;
                    int i = x + 1, j = z + 1;
                    float a = h[i, j], b = h[i + 1, j], c = h[i, j + 1], d = h[i + 1, j + 1];
                    float bend = Mathf.Abs(a + d - b - c) + .5f *
                        (Mathf.Abs(h[i - 1, j] + b - 2 * a) + Mathf.Abs(h[i, j - 1] + c - 2 * a));
                    float slope = (Mathf.Abs(b - a) + Mathf.Abs(c - a)) / step;
                    float score = bend / step + settings.slopeWeight * slope - settings.minimumCurvature;
                    
                    if (score > 0) 
                        candidates.Add((score, key));
                }

            List<int> chosen = new(settings.cellBudget);
            candidates.Sort((a, b) => a.score == b.score ? a.key.CompareTo(b.key) : b.score.CompareTo(a.score));
            foreach ((float score, int key) candidate in candidates)
            {
                if (chosen.Count >= settings.cellBudget) break;
                chosen.Add(candidate.key);
            }
            
            return chosen;
        }

        private void BuildGeometry(TerrainSurface source, Vector2 origin, float rockRelief,
            int seed, List<int> chosen)
        {
            Dictionary<Vector2Int, int> lattice = new ();
            Vector2 phase = new(seed & 1023, (seed >> 10) & 1023);
            foreach (int key in chosen)
            {
                int x = key % cells, z = key / cells;
                int start = indices.Count;
                for (int v = 1; v <= 2; v++)
                    for (int u = 1; u <= 2; u++)
                        Quad(Point(u, v), Point(u, v + 1), Point(u + 1, v + 1), Point(u + 1, v));

                Side(0, 0, 0, 1, x > 0 && Contains(x - 1, z));
                Side(0, 4, 1, 0, z + 1 < cells && Contains(x, z + 1));
                Side(4, 4, 0, -1, x + 1 < cells && Contains(x + 1, z));
                Side(4, 0, -1, 0, z > 0 && Contains(x, z - 1));
                ranges[key] = (start, indices.Count);

                void Side(int u, int v, int du, int dv, bool shared)
                {
                    int At(int k, int inset) => Point(u + k * du + inset * dv, v + k * dv - inset * du);
                    int a = At(0, 0), b = At(4, 0), l = At(1, 1), m = At(2, 1), r = At(3, 1);
                    if (!shared)
                    {
                        Face(a, b, m);
                        Face(a, m, l);
                        Face(b, r, m);
                        
                        return;
                    }
                    int p = At(1, 0), q = At(2, 0), t = At(3, 0);
                    Face(a, p, l);
                    Quad(p, q, m, l);
                    Quad(q, t, r, m);
                    Face(t, b, r);
                }

                int Point(int u, int v)
                {
                    if (u % 4 == 0 && v % 4 == 0)
                        return (z + v / 4) * (cells + 1) + x + u / 4;

                    Vector2Int id = new (4 * x + u, 4 * z + v);
                    if (lattice.TryGetValue(id, out int index)) 
                        return index;
                    
                    Vector2 local = (Vector2)id * (step * .25f);
                    Vector2 world = origin + local;
                    float ground = source.Height(new Vector3(local.x, 0, local.y));
                    Vector2 p = world * .83f + phase;
                    float offset = rockRelief == 0 ? 0 : RockNoise(p, rockRelief);
                    index = gridCount + extra.Count;
                    lattice.Add(id, index);
                    extra.Add(new Vector3(local.x, ground + offset, local.y));
                    
                    return index;
                }
            }
        }

        private static float RockNoise(Vector2 p, float amplitude)
            => amplitude * (2 * Mathf.PerlinNoise(p.x, p.y) - 1);

        private void Face(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        private void Quad(int a, int b, int c, int d)
        {
            Face(a, b, c);
            Face(c, d, a);
        }

        internal (int start, int end) Range(int x, int z) => ranges[z * cells + x];
        internal Vector3 IndexedPoint(int i, TerrainSurface surface) => Point(indices[i], surface);

        private Vector3 Point(int index, TerrainSurface source)
        {
            if (index >= gridCount) 
                return extra[index - gridCount];
            
            return source.Vertex(index % (cells + 1) + 1, index / (cells + 1) + 1);
        }

        internal bool TrySample(TerrainSurface source, Vector3 local, out float height, out Vector3 normal)
        {
            height = 0;
            normal = Vector3.up;
            if (local.x < 0 || local.z < 0 || local.x > cells * step || local.z > cells * step) 
                return false;
            
            int x = Mathf.Min((int)(local.x / step), cells - 1), z = Mathf.Min((int)(local.z / step), cells - 1);
            if (!ranges.TryGetValue(z * cells + x, out (int start, int end) range)) 
                return false;
            
            for (int i = range.start; i < range.end; i += 3)
            {
                Vector3 a = Point(indices[i], source);
                Vector3 ab = Point(indices[i + 1], source) - a, ac = Point(indices[i + 2], source) - a;
                Vector3 p = local - a;
                float det = ab.x * ac.z - ab.z * ac.x;
                float u = (p.x * ac.z - p.z * ac.x) / det;
                float v = (ab.x * p.z - ab.z * p.x) / det;
                if (u < -1e-5f || v < -1e-5f || u + v > 1.00001f) 
                    continue;
                
                height = a.y + u * ab.y + v * ac.y;
                normal = Vector3.Cross(ab, ac).normalized;
                
                return true;
            }
            
            return false;
        }

        // Both render and physics consume exactly the same triangle list.
        internal void Apply(ref Vector3[] points, ref int[] faces)
        {
            int first = points.Length;
            Array.Resize(ref points, first + extra.Count);
            extra.CopyTo(points, first);
            
            int write = 0;
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                if (a < gridCount && b < gridCount && c < gridCount)
                {
                    int corner = Mathf.Min(a, Mathf.Min(b, c));
                    if (Contains(corner % (cells + 1), corner / (cells + 1))) 
                        continue;
                }
                faces[write++] = a;
                faces[write++] = b;
                faces[write++] = c;
            }
            
            Array.Resize(ref faces, write + indices.Count);
            foreach (int id in indices) 
                faces[write++] = id < gridCount ? id : id + first - gridCount;
        }
    }
}
