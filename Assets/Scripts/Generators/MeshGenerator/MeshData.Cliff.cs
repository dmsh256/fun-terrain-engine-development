using System;
using UnityEngine;

namespace Generators.MeshGenerator
{
    public partial class MeshData
    {
        internal void StitchCliff(CliffSurface cliffSurface, int[] grid, int stride)
        {
            // At LOD 0 the rim occupies consecutive vertex indices, strictly inside the chunk.
            int rim = grid[cliffSurface.row * stride + cliffSurface.first];
            int spans = cliffSurface.last - cliffSurface.first;
            int lower = vertices.Length;
            int face = lower + spans - 1;
            int count = face + 2 + (spans - 1) * (cliffSurface.rows + 1);
            Array.Resize(ref vertices, count);
            Array.Resize(ref uvs, count);
            Array.Resize(ref uv2s, count);
            Array.Resize(ref triangles, triangleIndex + 6 * cliffSurface.rows * (spans - 1));

            // Duplicate the rim for the low ground. Both ends remain a single terrain vertex.
            for (int i = 1; i < spans; i++)
            {
                int index = lower + i - 1;
                AddVertex(cliffSurface.FacePoint(vertices[rim + i], i, 0), uvs[rim + i], index);
                uv2s[index] = uv2s[rim + i];
            }

            float z = vertices[rim].z;
            for (int i = 0; i < triangleIndex; i += 3)
            {
                if (vertices[triangles[i]].z >= z && vertices[triangles[i + 1]].z >= z &&
                    vertices[triangles[i + 2]].z >= z)
                    continue;

                for (int j = i; j < i + 3; j++)
                {
                    int offset = triangles[j] - rim;
                    if (offset > 0 && offset < spans)
                        triangles[j] = lower + offset - 1;
                }
            }

            for (int col = 0; col <= spans; col++)
            {
                int levels = col == 0 || col == spans ? 0 : cliffSurface.rows;
                for (int level = 0; level <= levels; level++)
                {
                    int index = Index(col, level);
                    AddVertex(cliffSurface.FacePoint(vertices[rim + col], col, level), uvs[rim + col], index);
                    uv2s[index] = new Vector2(uv2s[rim + col].x, 1);
                }
            }

            for (int col = 0; col < spans; col++)
            for (int level = 0; level < cliffSurface.rows; level++)
            {
                int a = Index(col, level), b = Index(col + 1, level);
                int c = Index(col, level + 1), d = Index(col + 1, level + 1);
                if (a != c) AddTriangle(a, c, d);
                if (b != d) AddTriangle(d, b, a);
            }

            return;

            // Separate wall normals give a sharp lip. Collapse each end to a triangle fan.
            int Index(int col, int level)
            {
                if (col == 0)
                    return face;
                if (col == spans)
                    return count - 1;

                return face + 1 + (col - 1) * (cliffSurface.rows + 1) + level;
            }
        }
    }
}