using System.Collections.Generic;
using Generators.Cliffs;
using UnityEngine;

namespace Generators.MeshGenerator
{
    public partial class MeshData
    {
        internal void StitchContours(ContourSurface surface, float size)
        {
            List<Vector3> points = new (vertices);
            List<Vector2> uv = new (uvs);
            List<Vector2> tags = new (uv2s);
            List<Vector2> weights = new (cliffWeights);
            List<int> indices = new (triangleIndex);
            Dictionary<Vector3, int> ground = new ();
            Dictionary<Vector3, int> columns = new ();

            for (int i = 0; i < triangleIndex; i += 3)
            {
                if (!surface.patches.TryGetValue(i / 3, out var patch))
                {
                    indices.Add(triangles[i]);
                    indices.Add(triangles[i + 1]);
                    indices.Add(triangles[i + 2]);
                    continue;
                }

                for (int j = i; j < i + 3; j++)
                    ground[vertices[triangles[j]]] = triangles[j];
                foreach ((Vector3 a, Vector3 b, Vector3 c) in patch.ground)
                {
                    indices.Add(GroundVertex(a, patch));
                    indices.Add(GroundVertex(b, patch));
                    indices.Add(GroundVertex(c, patch));
                }

                // Shared vertical columns, independent normals at the lip and foot.
                int left = ColumnStart(patch.left, out int leftStride);
                int right = ColumnStart(patch.right, out int rightStride);
                for (int row = 1; row <= surface.rows; row++)
                {
                    int nextLeft = left + leftStride;
                    int nextRight = right + rightStride;
                    if (left != nextLeft)
                    {
                        indices.Add(left);
                        indices.Add(nextLeft);
                        indices.Add(nextRight);
                    }

                    if (right != nextRight)
                    {
                        indices.Add(nextRight);
                        indices.Add(right);
                        indices.Add(left);
                    }

                    left = nextLeft;
                    right = nextRight;
                }
            }

            vertices = points.ToArray();
            triangles = indices.ToArray();
            triangleIndex = triangles.Length;
            uvs = uv.ToArray();
            uv2s = tags.ToArray();
            cliffWeights = weights.ToArray();
            
            return;

            int GroundVertex(Vector3 p, ContourSurface.Patch patch)
            {
                if (!ground.TryGetValue(p, out int index))
                    ground.Add(p, index = AddContourVertex(p, false, surface.GroundInfluence(p, patch)));
                
                return index;
            }

            // All rows of a shared column are contiguous. Taper tips use a single vertex.
            int ColumnStart(ContourSurface.Column column, out int stride)
            {
                stride = column.HasHeight ? 1 : 0;
                if (columns.TryGetValue(column.bottom, out int start)) 
                    return start;
                
                start = AddContourVertex(column.bottom, true);
                columns.Add(column.bottom, start);
                for (int row = 1; row <= surface.rows * stride; row++)
                    AddContourVertex(surface.WallPoint(column, row), true);
                
                return start;
            }

            int AddContourVertex(Vector3 p, bool wall, Vector2 influence = default)
            {
                int index = points.Count;
                points.Add(p);
                uv.Add(new Vector2(p.x, p.z) / size);
                tags.Add(new Vector2(0, wall ? 1 : 0));
                weights.Add(influence);
                
                return index;
            }
        }
    }
}
