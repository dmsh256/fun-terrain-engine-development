using Generators.Terrain;
using UnityEngine;

namespace Generators.MeshGenerator
{
    // Used when physics arrives before a full resolution render mesh.
    public static class ColliderMeshGenerator
    {
        public static ColliderMeshData GenerateColliderMesh(TerrainSurface terrainSurface)
        {
            if (terrainSurface.Map.HasWalls)
                throw new System.ArgumentException("Split terrain requires its stitched render mesh.");

            int side = terrainSurface.Cells + 1;
            ColliderMeshData data = new (side);
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                int a = z * side + x;
                data.vertices[a] = terrainSurface.Vertex(x + 1, z + 1);
                if (x == side - 1 || z == side - 1)
                    continue;

                int b = a + 1, c = a + side, d = c + 1;
                int offset = (z * (side - 1) + x) * 6;
                data.triangles[offset] = a;
                data.triangles[offset + 1] = c;
                data.triangles[offset + 2] = d;
                data.triangles[offset + 3] = d;
                data.triangles[offset + 4] = b;
                data.triangles[offset + 5] = a;
            }

            terrainSurface.detail?.Apply(ref data.vertices, ref data.triangles);

            return data;
        }
    }

    public sealed class ColliderMeshData
    {
        internal Vector3[] vertices;
        internal int[] triangles;

        internal ColliderMeshData(int sideSize)
        {
            vertices = new Vector3[sideSize * sideSize];
            triangles = new int[6 * (sideSize - 1) * (sideSize - 1)];
        }

        public Mesh CreateColliderMesh()
        {
            Mesh mesh = new ();
            if (vertices.Length > 65535)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            mesh.vertices = vertices;
            mesh.triangles = triangles;

            return mesh;
        }
    }
}
