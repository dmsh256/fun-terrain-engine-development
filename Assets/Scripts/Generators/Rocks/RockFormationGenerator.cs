using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = System.Random;

namespace Generators.MeshGenerator
{
    [System.Serializable]
    public sealed class RockFormationSettings
    {
        public int seed = 155;
        internal static readonly Vector3 DefaultSize = new(6, 12, 5);
        public Vector3 size = DefaultSize;
        [Range(4, 64)] public int resolution = 32;
        [Range(4, 14)] public int sides = 8;
        [Range(-0.4f, 0.7f)] public float taper = 0.28f;
        [Range(-0.65f, 0.65f)] public float lean = 0.12f;
        [Range(0, 1)] public float bevel = 0.48f;
        [Range(0, 12)] public int fractures = 6;
        [Range(0, 0.45f)] public float fractureDepth = 0.24f;
        [Range(0, 0.15f)] public float weathering = 0.055f;
        [Range(0, 180)] public float creaseAngle = 38;
    }

    // One closed outcrop, in metres, with the pivot at the centre of its footprint.
    // Generate can run on a terrain worker. CreateMesh belongs on Unity's main thread.
    public static class RockFormationGenerator
    {
        public sealed class Geometry
        {
            public readonly Vector3[] vertices, normals;
            public readonly int[] triangles;

            internal Geometry(Vector3[] vertices, Vector3[] normals, int[] triangles)
            {
                this.vertices = vertices;
                this.normals = normals;
                this.triangles = triangles;
            }

            // Materials use triplanar projection in rock or world space.
            public Mesh CreateMesh()
            {
                Mesh mesh = new Mesh { name = "Rock Formation" };
                if (vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.vertices = vertices;
                mesh.normals = normals;
                mesh.triangles = triangles;
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        private struct Joint
        {
            public Vector3 normal, exposedSide;
            public float offset, width, depth;
        }

        public static Geometry Generate(RockFormationSettings settings)
        {
            int n = Mathf.Clamp(settings.resolution, 4, 64);
            int sides = Mathf.Clamp(settings.sides, 4, 14);
            Random rng = new (settings.seed);

            // Each plane is stored as normal / distance. Intersect rays from
            // the center with a ring of sloping faces and two broken shoulders.
            List<Vector3> planes = new (3 * sides + 2);
            float rotation = Next(0, 2 * Mathf.PI);
            for (int i = 0; i < sides; i++)
            {
                float a = rotation + (i + Next(-0.24f, 0.24f)) * 2 * Mathf.PI / sides;
                Vector3 side = new(Mathf.Cos(a), 0, Mathf.Sin(a));
                float radius = Next(0.79f, 1.15f);
                planes.Add((side + Vector3.up * Next(-0.18f, 0.18f)) / radius);
                float bevel = Mathf.Clamp01(settings.bevel);
                planes.Add((side + Vector3.up * Next(0.85f, 1.15f)) / (radius + 1 - bevel * Next(0.65f, 1.12f)));
                planes.Add((side - Vector3.up) / (radius + 1 - bevel * Next(0.35f, 0.9f)));
            }

            planes.Add(new Vector3(Next(-0.34f, 0.34f), 1, Next(-0.34f, 0.34f)));
            planes.Add(new Vector3(0, -1, 0));

            // Related sets of steep joints and dipping beds cut through the solid.
            Joint[] joints = new Joint[Mathf.Clamp(settings.fractures, 0, 12)];
            for (int i = 0; i < joints.Length; i++)
            {
                float a = rotation + (i % 3) * 1.35f + Next(-0.24f, 0.24f);
                joints[i] = new Joint
                {
                    normal = i % 3 == 2
                        ? new Vector3(Next(-0.3f, 0.3f), 1, Next(-0.25f, 0.25f)).normalized
                        : new Vector3(Mathf.Cos(a), Next(-0.23f, 0.23f), Mathf.Sin(a)).normalized,
                    exposedSide = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a)) * (i % 2 == 0 ? 1 : -1),
                    offset = Next(-0.78f, 0.78f), width = Next(0.12f, 0.25f),
                    depth = Next(0.45f, 1) * Mathf.Clamp(settings.fractureDepth, 0, 0.45f)
                };
            }

            float phase = Next(10, 900);

            // Weld cube-face boundaries by exact integer keys before sculpting.
            Dictionary<Vector3Int, int> ids = new ();
            List<Vector3> points = new (6 * n * n + 2);
            List<int> indices = new (36 * n * n);
            int[,] grid = new int[n + 1, n + 1];

            Vector3Int X = Vector3Int.right;
            Vector3Int Y = Vector3Int.up;
            Vector3Int Z = new (0, 0, 1);
            Face(X, Y, Z);
            Face(-X, Z, Y);
            Face(Y, Z, X);
            Face(-Y, X, Z);
            Face(Z, X, Y);
            Face(-Z, Y, X);

            Vector3 min = points[0], max = min;
            foreach (Vector3 point in points)
            {
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }

            Vector3 size = Vector3.Max(settings.size, Vector3.one * 0.1f);
            Vector3 scale = new(size.x / (max.x - min.x), size.y / (max.y - min.y), size.z / (max.z - min.z));
            Vector3 pivot = new((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f);
            for (int i = 0; i < points.Count; i++) 
                points[i] = Vector3.Scale(points[i] - pivot, scale);
            
            return SplitCreases(points, indices.ToArray(), settings.creaseAngle);

            float Next(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rng.NextDouble());

            Vector3 Sculpt(Vector3 ray)
            {
                float support = 0;
                foreach (Vector3 plane in planes) 
                    support = Mathf.Max(support, Vector3.Dot(ray, plane));
                
                Vector3 p = ray / support;
                float grain = CliffSurface.Noise(phase + p.x * 2 + p.y, p.z * 2 - p.y * 0.7f);
                float crack = 0;
                foreach (Joint joint in joints)
                {
                    float d = Mathf.Abs(Vector3.Dot(p, joint.normal) - joint.offset + 0.035f * grain);
                    if (d >= joint.width) 
                        continue;
                    
                    float exposure = Mathf.SmoothStep(0, 1, Vector3.Dot(p, joint.exposedSide) + 0.35f);
                    crack = Mathf.Max(crack, joint.depth * exposure * (1 - d / joint.width));
                }

                float chips = CliffSurface.Noise(phase - p.z * 6 + p.y * 4, p.x * 6 + p.y * 3);
                p *= 1 - crack + Mathf.Clamp(settings.weathering, 0, 0.15f) * (grain + 0.4f * chips);
                float taper = Mathf.Max(0.3f, 1 - Mathf.Clamp(settings.taper, -0.4f, 0.7f) * p.y * 0.6f);
                return new Vector3(p.x * taper + p.y * Mathf.Clamp(settings.lean, -0.65f, 0.65f), p.y, p.z * taper);
            }

            void Face(Vector3Int normal, Vector3Int right, Vector3Int up)
            {
                for (int y = 0; y <= n; y++)
                for (int x = 0; x <= n; x++)
                {
                    Vector3Int key = normal * n + right * (2 * x - n) + up * (2 * y - n);
                    if (!ids.TryGetValue(key, out int index))
                    {
                        ids.Add(key, index = points.Count);
                        points.Add(Sculpt((Vector3)key / n));
                    }

                    grid[x, y] = index;
                    if (x == 0 || y == 0) 
                        continue;
                    
                    int a = grid[x - 1, y - 1], b = grid[x, y - 1], c = grid[x - 1, y], d = index;
                    if ((points[a] - points[d]).sqrMagnitude > (points[b] - points[c]).sqrMagnitude)
                        (a, b, d, c) = (b, d, c, a);
                    indices.Add(a);
                    indices.Add(b);
                    indices.Add(d);
                    indices.Add(a);
                    indices.Add(d);
                    indices.Add(c);
                }
            }
        }

        private static Geometry SplitCreases(List<Vector3> points, int[] indices, float angle)
        {
            // Connect triangle corners only across shared edges below the crease
            // threshold. A split duplicates the normal, never the position in space.
            int[] parent = new int[indices.Length];
            Vector3[] faces = new Vector3[indices.Length / 3];
            Dictionary<(int, int), int> edges = new ();
            float threshold = Mathf.Cos(Mathf.Clamp(angle, 0, 180) * Mathf.Deg2Rad);

            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = points[indices[i]], b = points[indices[i + 1]], c = points[indices[i + 2]];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                faces[i / 3] = cross / cross.magnitude;
                parent[i] = i;
                parent[i + 1] = i + 1;
                parent[i + 2] = i + 2;
                for (int j = i; j < i + 3; j++)
                {
                    int k = Next(j);
                    if (!edges.TryGetValue((indices[k], indices[j]), out int other))
                    {
                        edges.Add((indices[j], indices[k]), j);
                        continue;
                    }

                    if (Vector3.Dot(faces[i / 3], faces[other / 3]) < threshold) 
                        continue;
                    
                    parent[Root(j)] = Root(Next(other));
                    parent[Root(k)] = Root(other);
                }
            }

            List<Vector3> vertices = new (points.Count);
            List<Vector3> normals = new (points.Count);
            Dictionary<int, int> groups = new ();
            for (int i = 0; i < indices.Length; i++)
            {
                int root = Root(i);
                if (!groups.TryGetValue(root, out int id))
                {
                    groups.Add(root, id = vertices.Count);
                    vertices.Add(points[indices[i]]);
                    normals.Add(Vector3.zero);
                }

                normals[id] += faces[i / 3];
                indices[i] = id;
            }

            for (int i = 0; i < normals.Count; i++) normals[i] = normals[i].normalized;
            
            return new Geometry(vertices.ToArray(), normals.ToArray(), indices);

            int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;

            int Root(int i)
            {
                while (parent[i] != i)
                {
                    parent[i] = parent[parent[i]];
                    i = parent[i];
                }

                return i;
            }
        }
    }
}
