using Generators.Cliffs;
using Generators.Terrain;
using Settings;
using UnityEngine;

namespace Generators.MeshGenerator
{
    public static class MeshGenerator
    {
        internal static TerrainGrid GenerateTiles(TerrainSurface terrainSurface, int[,] biomes, Vector2 origin)
            => new(terrainSurface, biomes, origin);

        internal static void GenerateTile(TerrainTileMesh terrainTileMesh, TerrainGrid terrainGrid, int key, int level,
            float relief, Vector2 phase, float water, uint edges)
            => terrainTileMesh.Build(terrainGrid, key, level, relief, phase, water, edges);

        public static MeshData GenerateTerrainMesh(TerrainSurface terrainSurface, int[,] biomeMap, MeshSettings meshSettings, int levelOfDetail)
        {
            CliffSurface cliffSurface = terrainSurface.Map.cliff;
            ContourSurface contoursSurface = terrainSurface.Map.contours;
            bool split = contoursSurface?.HasWalls == true;
            if (levelOfDetail > 0)
            {
                TerrainGrid coarseGrid = new (terrainSurface, biomeMap, Vector2.zero, levelOfDetail * 2);
                
                return new MeshData(coarseGrid.tileGeometries, meshSettings.useFlatShading);
            }

            int stride = terrainSurface.Cells + 3;
            int outer = stride - 1;
            float invSize = 1f / terrainSurface.Cells;
            MeshData meshData = new(stride, meshSettings.useFlatShading);
            if (contoursSurface != null)
                meshData.cliffWeights = new Vector2[meshData.uv2s.Length];

            int[] grid = new int[stride * stride];
            int nextVertex = 0, nextPadding = -1;
            for (int z = 0; z < stride; z++)
            for (int x = 0; x < stride; x++)
            {
                bool padding = x == 0 || x == outer || z == 0 || z == outer;
                int vertex = padding ? nextPadding-- : nextVertex++;
                grid[z * stride + x] = vertex;
                meshData.AddVertex(terrainSurface.Vertex(x, z),
                    new Vector2((x - 1) * invSize, (z - 1) * invSize), vertex);
                if (padding) 
                    continue;
                
                meshData.uv2s[vertex] = new Vector2(biomeMap[x, z], 0);
                if (contoursSurface != null)
                    meshData.cliffWeights[vertex] = contoursSurface.GridInfluence(x - 1, z - 1);
            }

            for (int z = 0; z < outer; z++)
            for (int x = 0; x < outer; x++)
            {
                int i = z * stride + x;
                int a = grid[i], b = grid[i + 1], c = grid[i + stride], d = grid[i + stride + 1];
                meshData.AddTriangle(a, c, d);
                meshData.AddTriangle(d, b, a);
            }

            if (cliffSurface != null)
                meshData.StitchCliff(cliffSurface, grid, stride);
            if (split)
                meshData.StitchContours(contoursSurface, meshSettings.meshWorldSize);
            if (terrainSurface.detail != null)
                meshData.ApplySurface(terrainSurface);

            meshData.ProcessMesh();
            return meshData;
        }
    }

    public partial class MeshData
    {
        private Vector3[] vertices;
        private int[] triangles;
        private Vector2[] uvs;
        public Vector2[] uv2s;
        internal Vector2[] cliffWeights;
        private Vector3[] bakedNormals;

        private readonly Vector3[] outOfMeshVertices;
        private readonly int[] outOfMeshTriangles;

        private int triangleIndex;
        private int outOfMeshTriangleIndex;

        private readonly bool useFlatShading;

        internal MeshData(TileGeometry[] tiles, bool flatShading)
        {
            useFlatShading = flatShading;
            int vertexCount = 0, indexCount = 0;
            foreach (TileGeometry tile in tiles)
            {
                vertexCount += tile.positions.Count;
                indexCount += tile.indices.Count;
            }

            vertices = new Vector3[vertexCount];
            bakedNormals = new Vector3[vertexCount];
            uvs = new Vector2[vertexCount];
            uv2s = new Vector2[vertexCount];
            cliffWeights = new Vector2[vertexCount];
            triangles = new int[indexCount];
            int vertex = 0;
            foreach (TileGeometry tile in tiles)
            {
                tile.positions.CopyTo(vertices, vertex);
                tile.normals.CopyTo(bakedNormals, vertex);
                tile.uv.CopyTo(uvs, vertex);
                tile.tags.CopyTo(uv2s, vertex);
                tile.weights.CopyTo(cliffWeights, vertex);
                foreach (int index in tile.indices)
                    triangles[triangleIndex++] = vertex + index;
                
                vertex += tile.positions.Count;
            }

            if (flatShading) FlatShading();
        }

        internal MeshData(int numVertsPerLine, bool useFlatShading)
        {
            this.useFlatShading = useFlatShading;
            int side = numVertsPerLine - 2;
            vertices = new Vector3[side * side];
            uvs = new Vector2[vertices.Length];
            uv2s = new Vector2[vertices.Length];
            triangles = new int[6 * (side - 1) * (side - 1)];

            outOfMeshVertices = new Vector3[numVertsPerLine * 4 - 4];
            outOfMeshTriangles = new int[24 * (numVertsPerLine - 2)];
        }

        public void AddVertex(Vector3 vertexPosition, Vector2 uv, int vertexIndex)
        {
            if (vertexIndex < 0)
            {
                outOfMeshVertices[-vertexIndex - 1] = vertexPosition;
            }
            else
            {
                vertices[vertexIndex] = vertexPosition;
                uvs[vertexIndex] = uv;
            }
        }

        public void AddTriangle(int a, int b, int c)
        {
            if (a < 0 || b < 0 || c < 0)
            {
                outOfMeshTriangles[outOfMeshTriangleIndex] = a;
                outOfMeshTriangles[outOfMeshTriangleIndex + 1] = b;
                outOfMeshTriangles[outOfMeshTriangleIndex + 2] = c;
                outOfMeshTriangleIndex += 3;
            }
            else
            {
                triangles[triangleIndex] = a;
                triangles[triangleIndex + 1] = b;
                triangles[triangleIndex + 2] = c;
                triangleIndex += 3;
            }
        }

        private Vector3[] CalculateNormals()
        {
            Vector3[] vertexNormals = new Vector3[vertices.Length];
            int triangleCount = triangles.Length / 3;
            for (int i = 0; i < triangleCount; i++)
            {
                int normalTriangleIndex = i * 3;
                int vertexIndexA = triangles[normalTriangleIndex];
                int vertexIndexB = triangles[normalTriangleIndex + 1];
                int vertexIndexC = triangles[normalTriangleIndex + 2];

                Vector3 triangleNormal = SurfaceNormalFromIndices(vertexIndexA, vertexIndexB, vertexIndexC);
                vertexNormals[vertexIndexA] += triangleNormal;
                vertexNormals[vertexIndexB] += triangleNormal;
                vertexNormals[vertexIndexC] += triangleNormal;
            }

            int borderTriangleCount = outOfMeshTriangles.Length / 3;
            for (int i = 0; i < borderTriangleCount; i++)
            {
                int normalTriangleIndex = i * 3;
                int vertexIndexA = outOfMeshTriangles[normalTriangleIndex];
                int vertexIndexB = outOfMeshTriangles[normalTriangleIndex + 1];
                int vertexIndexC = outOfMeshTriangles[normalTriangleIndex + 2];

                Vector3 triangleNormal = SurfaceNormalFromIndices(vertexIndexA, vertexIndexB, vertexIndexC);
                if (vertexIndexA >= 0)
                    vertexNormals[vertexIndexA] += triangleNormal;

                if (vertexIndexB >= 0)
                    vertexNormals[vertexIndexB] += triangleNormal;

                if (vertexIndexC >= 0)
                    vertexNormals[vertexIndexC] += triangleNormal;
            }

            for (int i = 0; i < vertexNormals.Length; i++)
                vertexNormals[i].Normalize();

            return vertexNormals;
        }

        private Vector3 SurfaceNormalFromIndices(int indexA, int indexB, int indexC)
        {
            Vector3 pointA = indexA < 0 ? outOfMeshVertices[-indexA - 1] : vertices[indexA];
            Vector3 pointB = indexB < 0 ? outOfMeshVertices[-indexB - 1] : vertices[indexB];
            Vector3 pointC = indexC < 0 ? outOfMeshVertices[-indexC - 1] : vertices[indexC];

            Vector3 sideAB = pointB - pointA;
            Vector3 sideAC = pointC - pointA;
            return Vector3.Cross(sideAB, sideAC).normalized;
        }

        public void ProcessMesh()
        {
            if (useFlatShading)
                FlatShading();
            else
                BakeNormals();
        }

        private void BakeNormals()
        {
            bakedNormals = CalculateNormals();
        }

        private void FlatShading()
        {
            Vector3[] flatShadedVertices = new Vector3[triangles.Length];
            Vector2[] flatShadedUvs = new Vector2[triangles.Length];
            Vector2[] flatShadedUv2s = new Vector2[triangles.Length];
            Vector2[] flatWeights = cliffWeights == null ? null : new Vector2[triangles.Length];

            for (int i = 0; i < triangles.Length; i++)
            {
                flatShadedVertices[i] = vertices[triangles[i]];
                flatShadedUvs[i] = uvs[triangles[i]];
                flatShadedUv2s[i] = uv2s[triangles[i]];
                if (flatWeights != null)
                    flatWeights[i] = cliffWeights[triangles[i]];
                triangles[i] = i;
            }

            vertices = flatShadedVertices;
            uvs = flatShadedUvs;
            uv2s = flatShadedUv2s;
            cliffWeights = flatWeights;
        }

        internal void ApplySurface(TerrainSurface terrainSurface)
        {
            int first = vertices.Length;
            
            terrainSurface.detail.Apply(ref vertices, ref triangles);
            triangleIndex = triangles.Length;
            System.Array.Resize(ref uvs, vertices.Length);
            System.Array.Resize(ref uv2s, vertices.Length);
            System.Array.Resize(ref cliffWeights, vertices.Length);
            int side = terrainSurface.Cells + 1;
            
            for (int index = first; index < vertices.Length; index++)
            {
                Vector3 point = vertices[index] / terrainSurface.Spacing;
                int x = (int)point.x, z = (int)point.z;
                float u = point.x - x, v = point.z - z;
                int a = z * side + x, d = a + side + 1;
                int third = u > v ? a + 1 : a + side;

                uvs[index] = Interpolate(uvs);
                uv2s[index] = Interpolate(uv2s);
                cliffWeights[index] = terrainSurface.Map.contours?.SampleGridInfluence(vertices[index]) ?? default;

                continue;

                Vector2 Interpolate(Vector2[] channel) => channel[a] * (1 - Mathf.Max(u, v)) + channel[d] * Mathf.Min(u, v) + channel[third] * Mathf.Abs(u - v);
            }
        }

        public Mesh CreateMesh()
        {
            Mesh mesh = new();
            if (vertices.Length > 65535)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uvs;
            mesh.uv2 = uv2s;
            mesh.uv3 = cliffWeights ?? new Vector2[vertices.Length];

            if (useFlatShading)
                mesh.RecalculateNormals();
            else
                mesh.normals = bakedNormals;

            return mesh;
        }
    }
}