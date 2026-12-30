using System.Collections.Generic;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.Terrain;
using Random = System.Random;

namespace Generators.Nature
{
    // The pooled tree owns one reusable mesh. The imported spruce stays untouched.
    public sealed class SpruceRoots : MonoBehaviour
    {
        private Mesh mesh;
        private GameObject roots;

        public Mesh GetMesh(Material material)
        {
            if (!mesh)
            {
                roots = new GameObject("Surface roots") { layer = gameObject.layer };
                roots.transform.SetParent(transform, false);
                mesh = new Mesh { name = "Spruce roots" };
                roots.AddComponent<MeshFilter>().sharedMesh = mesh;
                roots.AddComponent<MeshRenderer>();
            }

            roots.GetComponent<MeshRenderer>().sharedMaterial =
                material ? material : GetComponent<MeshRenderer>().sharedMaterial;
            
            return mesh;
        }

        public void SetVisible(bool visible) => roots.SetActive(visible);

        private void OnDestroy()
        {
            if (mesh) Destroy(mesh);
        }
    }

    internal sealed class SpruceRootBuilder
    {
        // The first two rows blend into the trunk. Remaining rows span the exposed length.
        private static readonly float[] Reach = { 0, 0, .13f, .32f, .55f, .79f, 1 };
        private static readonly float[] Height = { .42f, .235f, .139f, .080f, .054f, .027f, -.035f };
        private static readonly float[] Width = { .085f, .115f, .097f, .070f, .048f, .029f, .014f };
        private const int Columns = 7;
        private readonly List<Vector3> vertices = new(350);
        private readonly List<Vector2> uv = new(350);
        private readonly List<int> indices = new(1512);

        public void Build(GameObject tree, TerrainSpawnData terrain, Vector3 local, float ground, Material material)
        {
            vertices.Clear();
            uv.Clear();
            indices.Clear();
            Transform treeTrunk = tree.transform;
            float scale = treeTrunk.lossyScale.x;
            // Offset the root collar to the leaning trunk's axis at ground level.
            Vector3 axis = treeTrunk.up;
            float depth = (ground - treeTrunk.position.y) / axis.y;
            Vector3 center = treeTrunk.position + axis * depth;
            center += treeTrunk.right * (Mathf.Lerp(-.025f, .022f, depth / (.49f * scale)) * scale);
            Vector3 chunkOrigin = treeTrunk.position - local;
            chunkOrigin.y = 0;
            float size = terrain.meshSettings.meshWorldSize;
            Random random = new(treeTrunk.position.GetHashCode());
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            float collar = Mathf.Lerp(.29f, .203f, depth / (.49f * scale)) * scale;
            float rootScale = Mathf.Min(scale, 2.6f + .27f * scale);
            int rootCount = random.Next(4, 7);
            float phase = Range(0, Mathf.PI * 2);
            Matrix4x4 toLocal = treeTrunk.worldToLocalMatrix;

            for (int root = 0; root < rootCount; root++)
            {
                float angle = phase + (root + Range(-.26f, .26f)) * Mathf.PI * 2 / rootCount;
                Vector3 outward = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 side = Vector3.Cross(outward, Vector3.up);
                float length = Range(.24f, .55f) * rootScale; // TODO move to settings?
                float curve = Range(-.32f, .32f) * length;
                float thickness = Range(.63f, 1.06f) * rootScale;
                float bark = Range(.754f, .891f);
                int start = vertices.Count;
                Vector3 previous = center;
                for (int row = 0; row < Reach.Length; row++)
                {
                    float t = Reach[row];
                    float rise = Height[row] * thickness;
                    float radius = row == 0 ? .53f * collar : .92f * collar + length * t;
                    Vector3 point = center + outward * radius + side * (curve * t * Mathf.Sin(4.8f * t));
                    point += (axis - Vector3.up * axis.y) * rise;
                    Vector3 halfWidth = side * (Width[row] * thickness);
                    Vector3 sample = point - chunkOrigin;
                    float step = Vector2.Distance(new Vector2(point.x, point.z), new Vector2(previous.x, previous.z));
                    if (!TryHeight(sample, out float middle) ||
                        !TryHeight(sample - halfWidth, out float left) ||
                        !TryHeight(sample + halfWidth, out float right) ||
                        Mathf.Abs(middle - previous.y) > .04f + step * .72f ||
                        Mathf.Max(Mathf.Abs(left - middle), Mathf.Abs(right - middle)) >
                        .04f + halfWidth.magnitude * .72f)
                    {
                        // Never bridge a cliff or sample outside the loaded height map.
                        if (row < 4)
                        {
                            vertices.RemoveRange(start, vertices.Count - start);
                            uv.RemoveRange(start, uv.Count - start);
                        }
                        else
                        {
                            // Bury the last supported cross-section before the break.
                            Vector3 sink = toLocal.MultiplyVector(Vector3.up * (Height[row - 1] * thickness + .05f));
                            for (int i = vertices.Count - Columns; i < vertices.Count; i++)
                                vertices[i] -= sink;
                        }

                        break;
                    }

                    previous = point;
                    previous.y = middle;
                    for (int col = 0; col < Columns; col++)
                    {
                        float a = Mathf.PI * (col / (Columns - 1f) - .5f);
                        float x = Mathf.Sin(a);
                        Vector3 v = point + halfWidth * x;
                        float floor = Mathf.Lerp(middle, x < 0 ? left : right, Mathf.Abs(x));
                        v.y = floor + Mathf.Lerp(-.055f * rootScale, rise, Mathf.Cos(a));
                        vertices.Add(toLocal.MultiplyPoint3x4(v));
                        uv.Add(new Vector2(row == 0 ? .149f : .117f - t * .088f, bark + a * .023f));
                    }
                }

                for (int i = start; i < vertices.Count - Columns; i++)
                {
                    if ((i - start + 1) % Columns == 0)
                        continue;

                    indices.Add(i);
                    indices.Add(i + 1);
                    indices.Add(i + Columns);
                    indices.Add(i + 1);
                    indices.Add(i + Columns + 1);
                    indices.Add(i + Columns);
                }
            }

            if (!tree.TryGetComponent(out SpruceRoots owner)) owner = tree.AddComponent<SpruceRoots>();
            Mesh mesh = owner.GetMesh(material);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            owner.SetVisible(indices.Count > 0);

            bool TryHeight(Vector3 p, out float y)
            {
                y = 0;
                if (p.x < 0 || p.z < 0 || p.x >= size || p.z >= size)
                    return false;

                (float rim, float foot) cliff = terrain.heightMap.CliffInfluence(p);
                if (cliff.rim > .55f || cliff.foot > .65f) 
                    return false;
                
                y = TerrainSampler.SampleHeightContinuous(terrain, p);

                return true;
            }
        }
    }
}