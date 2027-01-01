using System.Collections.Generic;
using UnityEngine;

namespace Generators.Terrain
{
    internal class TileGeometry
    {
        internal readonly List<int> fixedIndices = new();
        internal int ordinaryCount;
        internal readonly List<Vector3> positions = new(), normals = new();
        internal readonly List<Vector2> uv = new(), tags = new(), weights = new();
        internal List<int> indices = new();

        internal void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = positions.Count > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, tags);
            mesh.SetUVs(2, weights);
            mesh.SetTriangles(indices, 0);
        }
    }

    internal sealed class TerrainTileMesh : TileGeometry
    {
        private List<int> next = new();
        private readonly Dictionary<(int, int), int> edges = new();
        private readonly List<(int a, int b)> parents = new();
        private readonly List<float> offsets = new();
        private readonly List<Vector3> slopes = new();
        private readonly List<uint> boundary = new();
        private readonly List<(int a, int b, int c, int ab, int bc, int ca)> rim = new();
        private int interiorCount, lastStart;
        internal int level;
        internal uint compatible;
        internal uint stitched;

        internal void Build(TerrainGrid grid, int key, int requested, float relief, Vector2 phase, float water,
            uint compatibleEdges)
        {
            level = requested;
            compatible = compatibleEdges;
            Rect bounds = grid.Bounds(key);
            bounds.position -= grid.origin;
            boundary.Clear();
            rim.Clear();
            positions.Clear();
            normals.Clear();
            uv.Clear();
            tags.Clear();
            weights.Clear();
            indices.Clear();
            parents.Clear();
            offsets.Clear();
            slopes.Clear();
            TileGeometry tile = grid.tileGeometries[key];
            positions.AddRange(tile.positions);
            normals.AddRange(tile.normals);
            uv.AddRange(tile.uv);
            tags.AddRange(tile.tags);
            weights.AddRange(tile.weights);
            for (int i = 0; i < tile.ordinaryCount; i++) indices.Add(tile.indices[i]);
            for (int i = 0; i < positions.Count; i++)
            {
                boundary.Add(0);
                offsets.Add(0);
                slopes.Add(Vector3.zero);
            }

            for (int depth = 1; depth <= level; depth++)
            {
                edges.Clear();
                next.Clear();
                if (depth == level) next.AddRange(tile.fixedIndices);
                int first = positions.Count;
                float scale = grid.spacing / (1 << depth);

                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    Visit(a, b);
                    Visit(b, c);
                    Visit(c, a);
                }

                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    int ab = edges[Pair(a, b)], bc = edges[Pair(b, c)], ca = edges[Pair(c, a)];
                    if (depth == level && (Border(ab) | Border(bc) | Border(ca)) != 0)
                        rim.Add((a, b, c, ab, bc, ca));
                    else Split(a, b, c, ab, bc, ca);
                }

                if (depth == level)
                {
                    lastStart = first;
                    interiorCount = next.Count;
                    foreach ((int a, int b, int c, int ab, int bc, int ca) face in rim)
                        Split(face.a, face.b, face.c, face.ab, face.bc, face.ca);
                }

                (next, indices) = (indices, next);

                // Accumulate only this octave's slope, preserving the original
                // smooth terrain normals at every fixed edge and parent vertex.
                for (int i = 0; i < indices.Count; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    Vector3 u = positions[b] - positions[a], v = positions[c] - positions[a];
                    u.y = Delta(b) - Delta(a);
                    v.y = Delta(c) - Delta(a);
                    Vector3 n = Vector3.Cross(u, v);
                    if (a >= first) slopes[a] += n;
                    if (b >= first) slopes[b] += n;
                    if (c >= first) slopes[c] += n;
                }

                for (int i = first; i < positions.Count; i++)
                {
                    if (boundary[i] != 0) 
                        continue;
                    
                    Vector3 s = slopes[i];
                    s /= Mathf.Max(s.y, 0.000001f);
                    s.y = 0;
                    normals[i] = (normals[i] + s * normals[i].y).normalized;
                }

                float Delta(int i) => i < first ? 0 : offsets[i];

                void Visit(int a, int b)
                {
                    (int, int) edge = Pair(a, b);
                    uint seam = Segment(positions[a], positions[b]);
                    if (seam == 0)
                    {
                        if (edges.TryAdd(edge, -1)) 
                            return;
                    }
                    else if ((seam & compatibleEdges) == 0)
                    {
                        edges[edge] = -1;
                        
                        return;
                    }

                    boundary.Add(seam);
                    edges[edge] = positions.Count;
                    Vector3 p = (positions[a] + positions[b]) * 0.5f;
                    Vector3 normal = (normals[a] + normals[b]).normalized;
                    Vector2 world = grid.origin + new Vector2(p.x, p.z);

                    Vector2 q = world * (0.73f / scale) + phase;
                    float noise = Mathf.Clamp(2 * Mathf.PerlinNoise(q.x, q.y) - 1, -1, 1);
                    float mask = Mathf.InverseLerp(0.1f, 0.5f, p.y - water) *
                                 (seam == 0 ? Mathf.InverseLerp(0.35f, 0.8f, normal.y) : 1f);
                    float delta = relief * mask * noise / (1 << depth);
                    p.y += delta;
                    positions.Add(p);
                    normals.Add(normal);
                    offsets.Add(delta);
                    slopes.Add(Vector3.zero);
                    parents.Add((a, b));
                    uv.Add((uv[a] + uv[b]) * 0.5f);
                    tags.Add((tags[a] + tags[b]) * 0.5f);
                    weights.Add((weights[a] + weights[b]) * 0.5f);
                }
            }

            stitched = compatibleEdges;
            
            return;

            uint Segment(Vector3 a, Vector3 b)
            {
                int direction;
                float distance;
                if (Mathf.Approximately(a.x, b.x) &&
                    (Mathf.Approximately(a.x, bounds.xMin) || Mathf.Approximately(a.x, bounds.xMax)))
                {
                    direction = Mathf.Approximately(a.x, bounds.xMin) ? TerrainGrid.West : TerrainGrid.East;
                    distance = (a.z + b.z) * 0.5f - bounds.yMin;
                }
                else if (Mathf.Approximately(a.z, b.z) &&
                         (Mathf.Approximately(a.z, bounds.yMin) || Mathf.Approximately(a.z, bounds.yMax)))
                {
                    direction = Mathf.Approximately(a.z, bounds.yMin) ? TerrainGrid.South : TerrainGrid.North;
                    distance = (a.x + b.x) * 0.5f - bounds.xMin;
                }
                else 
                    return 0;

                return 1u << (8 * direction + (int)(distance / grid.spacing));
            }
        }

        private uint Border(int vertex) => vertex < 0 ? 0 : boundary[vertex];

        // With a 2:1 level bound only the final split can differ. Rebuild the
        // small boundary index tail, leaving the worker's vertex buffers intact.
        internal void Stitch(uint mask)
        {
            mask &= compatible;
            if (mask == stitched) 
                return;
            
            stitched = mask;
            indices.RemoveRange(interiorCount, indices.Count - interiorCount);
            (next, indices) = (indices, next);
            foreach ((int a, int b, int c, int ab, int bc, int ca) f in rim)
                Split(f.a, f.b, f.c, Cut(f.ab), Cut(f.bc), Cut(f.ca));
            
            (next, indices) = (indices, next);
            
            return;

            int Cut(int id) => (Border(id) & ~mask) == 0 ? id : -1;
        }

        private static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);

        private void Triangle(int a, int b, int c)
        {
            next.Add(a);
            next.Add(b);
            next.Add(c);
        }

        private void Split(int a, int b, int c, int ab, int bc, int ca)
        {
            if (ab < 0 && bc < 0 && ca < 0)
            {
                Triangle(a, b, c);
                return;
            }

            // Rotate one cut to AB or two to AB and CA, keeping winding.
            while (ab < 0 || (ca < 0 && bc >= 0))
            {
                (a, b, c) = (b, c, a);
                (ab, bc, ca) = (bc, ca, ab);
            }

            if (ca < 0)
            {
                Triangle(a, ab, c);
                Triangle(ab, b, c);
                return;
            }

            Triangle(a, ab, ca);
            if (bc < 0)
            {
                Triangle(ab, b, c);
                Triangle(c, ca, ab);
                return;
            }

            Triangle(ab, b, bc);
            Triangle(ca, bc, c);
            Triangle(ab, bc, ca);
        }

        internal void CoarseShape(List<Vector3> points, List<Vector3> directions)
        {
            points.Clear();
            directions.Clear();
            int roots = positions.Count - parents.Count;
            for (int i = 0; i < positions.Count; i++)
            {
                // A seam is independent of each tile's animation clock.
                if (i < lastStart || boundary[i] != 0)
                {
                    points.Add(positions[i]);
                    directions.Add(normals[i]);
                }
                else
                {
                    (int a, int b) = parents[i - roots];
                    points.Add((points[a] + points[b]) * 0.5f);
                    directions.Add((directions[a] + directions[b]) * 0.5f);
                }
            }
        }
    }
}