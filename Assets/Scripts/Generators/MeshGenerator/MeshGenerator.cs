using Settings;
using UnityEngine;

namespace Generators.MeshGenerator
{
    public static class MeshGenerator
    {
        public static MeshData GenerateTerrainMesh(float[,] heightMap, int[,] biomeMap, MeshSettings meshSettings,
            int levelOfDetail, CliffSurface cliffSurface = null, ContourSurface contoursSurface = null)
        {
            bool split = contoursSurface?.HasWalls == true;
            if (cliffSurface != null || split) 
                levelOfDetail = 0;
            
            int skipIncrement = levelOfDetail == 0 ? 1 : levelOfDetail * 2;
            int numVerticesPerLine = meshSettings.numVerticesPerLine;

            Vector2 bottomLeft = new (0, 0);

            MeshData meshData = new (numVerticesPerLine, skipIncrement, meshSettings.useFlatShading);
            if (contoursSurface != null) 
                meshData.cliffWeights = new Vector2[meshData.uv2s.Length];

            int[] vertexIndicesMap = new int[numVerticesPerLine * numVerticesPerLine];
            int meshVertexIndex = 0;
            int outOfMeshVertexIndex = -1;

            int numVerticesPerLine1 = numVerticesPerLine - 1;
            int numVerticesPerLine2 = numVerticesPerLine - 2;
            int numVerticesPerLine3 = numVerticesPerLine - 3;
            float invSize = 1f / (numVerticesPerLine - 3);
            
            for (int y = 0; y < numVerticesPerLine; y++)
            {
                for (int x = 0; x < numVerticesPerLine; x++)
                {
                    bool isOutOfMeshVertex = y == 0 || y == numVerticesPerLine1 || x == 0 || x == numVerticesPerLine1;
                    bool isSkippedVertex = x > 2 && x < numVerticesPerLine3 && y > 2 && y < numVerticesPerLine3 &&
                                           ((x - 2) % skipIncrement != 0 || (y - 2) % skipIncrement != 0);
                    if (isOutOfMeshVertex)
                    {
                        vertexIndicesMap[y * numVerticesPerLine + x] = outOfMeshVertexIndex;
                        outOfMeshVertexIndex--;
                    }
                    else if (!isSkippedVertex)
                    {
                        vertexIndicesMap[y * numVerticesPerLine + x] = meshVertexIndex;
                        meshVertexIndex++;
                    }
                }
            }
            
            for (int y = 0; y < numVerticesPerLine; y++)
            {
                for (int x = 0; x < numVerticesPerLine; x++)
                {
                    bool isSkippedVertex = x > 2 && x < numVerticesPerLine3 && y > 2 && y < numVerticesPerLine3 &&
                                           ((x - 2) % skipIncrement != 0 || (y - 2) % skipIncrement != 0);

                    if (isSkippedVertex) 
                        continue;
                
                    bool isOutOfMeshVertex = y == 0 || y == numVerticesPerLine1 || x == 0 || x == numVerticesPerLine1;
                    bool isMeshEdgeVertex =
                        (y == 1 || y == numVerticesPerLine2 || x == 1 || x == numVerticesPerLine2) &&
                        !isOutOfMeshVertex;
                    bool isMainVertex = (x - 2) % skipIncrement == 0 && (y - 2) % skipIncrement == 0 &&
                                        !isOutOfMeshVertex && !isMeshEdgeVertex;
                    bool isEdgeConnectionVertex =
                        (y == 2 || y == numVerticesPerLine3 || x == 2 || x == numVerticesPerLine3) &&
                        !isOutOfMeshVertex && !isMeshEdgeVertex && !isMainVertex;

                    int vertexIndex = vertexIndicesMap[y * numVerticesPerLine + x];
                    Vector2 percent = new ((x - 1) * invSize, (y - 1) * invSize);
                    Vector2 vertexPosition2D =
                        split ? new Vector2(x - 1, y - 1) * meshSettings.meshScale :
                        bottomLeft + new Vector2(percent.x, percent.y) * meshSettings.meshWorldSize;
                    
                    float height = heightMap[x, y];
                    int biomeId = biomeMap[x, y];
                    if (vertexIndex >= 0)
                    {
                        meshData.uv2s[vertexIndex] = new Vector2(biomeId, 0);
                        if (contoursSurface != null)
                            meshData.cliffWeights[vertexIndex] = contoursSurface.GridInfluence(x - 1,y - 1);
                    }
                    
                    if (isEdgeConnectionVertex)
                    {
                        bool isVertical = x == 2 || x == numVerticesPerLine3;
                        int dstToMainVertexA = (isVertical ? y - 2 : x - 2) % skipIncrement;
                        int dstToMainVertexB = skipIncrement - dstToMainVertexA;
                        float dstPercentFromAToB = dstToMainVertexA / (float)skipIncrement;

                        float heightMainVertexA = heightMap[isVertical ? x : x - dstToMainVertexA,
                            isVertical ? y - dstToMainVertexA : y];
                        float heightMainVertexB = heightMap[isVertical ? x : x + dstToMainVertexB,
                            isVertical ? y + dstToMainVertexB : y];

                        height = heightMainVertexA * (1 - dstPercentFromAToB) + heightMainVertexB * dstPercentFromAToB;
                    }

                    meshData.AddVertex(new Vector3(vertexPosition2D.x, height, vertexPosition2D.y), percent,
                        vertexIndex);
                    
                    bool createTriangle = x < numVerticesPerLine1 && y < numVerticesPerLine1 &&
                                          (!isEdgeConnectionVertex || (x != 2 && y != 2));

                    if (createTriangle)
                    {
                        int currentIncrement = isMainVertex && x != numVerticesPerLine3 && y != numVerticesPerLine3
                            ? skipIncrement
                            : 1;

                        int row = y * numVerticesPerLine;
                        int nextRow = (y + currentIncrement) * numVerticesPerLine;
                        int a = vertexIndicesMap[row + x];
                        int b = vertexIndicesMap[row + x + currentIncrement];
                        int c = vertexIndicesMap[nextRow + x];
                        int d = vertexIndicesMap[nextRow + x + currentIncrement];
                        
                        meshData.AddTriangle(a, c, d);
                        meshData.AddTriangle(d, b, a);
                    }
                }
            }

            if (cliffSurface != null)
                meshData.StitchCliff(cliffSurface, vertexIndicesMap, numVerticesPerLine);
            if (split)
                meshData.StitchContours(contoursSurface, meshSettings.meshWorldSize);
            meshData.ProcessMesh();
            if (split && contoursSurface.rocks.Count > 0)
                meshData.AppendRocks(contoursSurface.rocks,meshSettings.meshWorldSize);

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

        public MeshData(int numVertsPerLine, int skipIncrement, bool useFlatShading)
        {
            this.useFlatShading = useFlatShading;

            int numMeshEdgeVertices = (numVertsPerLine - 2) * 4 - 4;
            int numEdgeConnectionVertices = (skipIncrement - 1) * (numVertsPerLine - 5) / skipIncrement * 4;
            int numMainVerticesPerLine = (numVertsPerLine - 5) / skipIncrement + 1;
            int numMainVertices = numMainVerticesPerLine * numMainVerticesPerLine;

            vertices = new Vector3[numMeshEdgeVertices + numEdgeConnectionVertices + numMainVertices];
            uvs = new Vector2[vertices.Length];
            uv2s = new Vector2[vertices.Length];
            
            int numMeshEdgeTriangles = 8 * (numVertsPerLine - 4);
            int numMainTriangles = (numMainVerticesPerLine - 1) * (numMainVerticesPerLine - 1) * 2;
            triangles = new int[(numMeshEdgeTriangles + numMainTriangles) * 3];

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

        public Mesh CreateMesh()
        {
            Mesh mesh = new ();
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
