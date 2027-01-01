using Generators.Cliffs;
using Generators.MeshGenerator;
using UnityEngine;
using UnityEngine.Rendering;

namespace Generators.Rocks
{
    internal sealed class CliffRockBatch : MonoBehaviour
    {
        private Mesh mesh;

        internal sealed class Geometry
        {
            internal Vector3[] vertices, normals;
            internal Vector2[] uv, tags;
            internal int[] indices;
        }

        internal static Geometry Build(ContourSurface contourSurface, float size)
        {
            if (contourSurface == null || contourSurface.rocks.Count == 0)
                return null;

            int vertexCount = 0, indexCount = 0;
            foreach (CliffRocks.Instance rock in contourSurface.rocks)
            {
                vertexCount += rock.geometry.vertices.Length;
                indexCount += rock.geometry.triangles.Length;
            }

            Geometry batch = new()
            {
                vertices = new Vector3[vertexCount],
                normals = new Vector3[vertexCount],
                uv = new Vector2[vertexCount],
                tags = new Vector2[vertexCount],
                indices = new int[indexCount]
            };
            
            int vertex = 0, index = 0;
            foreach (CliffRocks.Instance rock in contourSurface.rocks)
            {
                RockFormationGenerator.Geometry rockGeometry = rock.geometry;
                foreach (int i in rockGeometry.triangles)
                    batch.indices[index++] = vertex + i;

                Vector3 scale = rock.scale;
                Vector3 inverse = new(1 / scale.x, 1 / scale.y, 1 / scale.z);
                for (int i = 0; i < rockGeometry.vertices.Length; i++, vertex++)
                {
                    Vector3 p = rock.pivot + rock.Rotate(Vector3.Scale(rockGeometry.vertices[i], scale));
                    batch.vertices[vertex] = p;
                    batch.normals[vertex] = rock.Rotate(Vector3.Scale(rockGeometry.normals[i], inverse)).normalized;
                    batch.uv[vertex] = new Vector2(Mathf.Clamp01(p.x / size), Mathf.Clamp01(p.z / size));
                    batch.tags[vertex] = new Vector2(0, 2);
                }
            }

            return batch;
        }

        internal static CliffRockBatch Attach(GameObject chunk, Geometry geometry, Material material, bool recalculateNormals)
        {
            GameObject child = new("Cliff rocks") { layer = chunk.layer };
            child.SetActive(false);
            child.transform.SetParent(chunk.transform, false);
            CliffRockBatch batch = child.AddComponent<CliffRockBatch>();
            batch.mesh = new Mesh
            {
                name = "Cliff rocks",
                indexFormat = geometry.vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = geometry.vertices,
                triangles = geometry.indices,
                uv = geometry.uv,
                uv2 = geometry.tags
            };
            
            if (recalculateNormals)
                batch.mesh.RecalculateNormals();
            else
                batch.mesh.normals = geometry.normals;
            
            child.AddComponent<MeshFilter>().sharedMesh = batch.mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
            
            return batch;
        }

        internal void EnableCollision() => gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;

        private void OnDestroy() => Destroy(mesh);
    }
}
