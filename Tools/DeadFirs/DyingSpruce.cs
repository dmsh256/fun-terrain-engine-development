// unity command script run -- --file Tools/DeadFirs/DyingSpruce.cs --entry DyingSpruce.Build
using System.Collections.Generic;
using System.Linq;
using Settings.Biome;
using Settings.Prefabs;
using UnityEditor;
using UnityEngine;

public static class DyingSpruce
{
    const string Trees = "Assets/Prefabs/Forest/Trees/";
    const string Model = "Assets/Models/Forest/Dying Spruce.asset";
    const string MaterialPath = "Assets/Materials/Forest/Dying Spruce.mat";

    public static string Build()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Trees + "Living Spruce.prefab");
        var original = source.GetComponent<MeshFilter>().sharedMesh;
        var positions = original.vertices;
        var atlas = original.uv;
        var faces = original.triangles;
        // Each needle spray is a separate connected island in Pine_tree.FBX.
        var parent = Enumerable.Range(0, positions.Length).ToArray();
        int Find(int i)
        {
            while (parent[i] != i) i = parent[i];
            return i;
        }
        for (int i = 0; i < faces.Length; i += 3)
        {
            parent[Find(faces[i+1])] = Find(faces[i]);
            parent[Find(faces[i+2])] = Find(faces[i]);
        }
        var islands = Enumerable.Range(0, positions.Length).GroupBy(Find)
            .OrderBy(group => group.Average(j => positions[j].y));
        var verts = new List<Vector3>();
        var uv = new List<Vector2>();
        var colors = new List<Color>();
        var indices = new List<int>();
        var remap = Enumerable.Repeat(-1, positions.Length).ToArray();
        var rng = new System.Random(944);
        float Roll() => (float)rng.NextDouble();
        var olive = new Color(.78f,.81f,.34f).linear;
        var ochre = new Color(1f,.67f,.23f).linear;
        var rust = new Color(.89f,.38f,.16f).linear;
        int bare = 0;
        foreach (var island in islands)
        {
            bool spray = island.Count() == 12;
            int baseIndex = island.OrderBy(j => atlas[j].y).First();
            int tipIndex = island.OrderByDescending(j => atlas[j].y).First();
            var start = positions[baseIndex];
            var end = positions[tipIndex];
            float age = Mathf.InverseLerp(5.1f, 1.8f, start.y);
            if (spray && Roll() < Mathf.SmoothStep(0, .94f, age))
            {
                // Preserve the source bough's direction and droop, with a short broken tip.
                var axis = new Vector3(start.x, 0, start.z);
                start -= axis.normalized * .16f;
                end = Vector3.Lerp(start, end, .72f + .27f * Roll());
                var bend = Vector3.Lerp(start, end, .55f) + Vector3.up * .10f;
                var side = Vector3.Cross(Vector3.up, end - start).normalized;
                Limb(start, bend, end, .032f + age * .025f);
                for (int k = 0; k < 3; k++)
                {
                    float t = .32f + k * .22f;
                    var fork = t < .55f ? Vector3.Lerp(start,bend,t/.55f) : Vector3.Lerp(bend,end,(t-.55f)/.45f);
                    var offset = (end-start)*.15f + side * (k%2==0 ? .21f : -.21f) * (.55f+Roll());
                    Limb(fork, fork + offset*.56f, fork + offset - Vector3.up*(.06f+.14f*Roll()), .017f);
                }
                bare++;
                continue;
            }
            float dry = spray ? Mathf.Clamp01(age * .8f + Roll() * .68f - .24f) : 0;
            foreach (int j in island)
            {
                remap[j] = verts.Count;
                verts.Add(positions[j]);
                uv.Add(atlas[j]);
                float fade = dry + (spray ? .32f * atlas[j].y : 0);
                colors.Add(Color.Lerp(Color.Lerp(olive, ochre, Mathf.InverseLerp(.28f,.65f,fade)),
                    rust, Mathf.InverseLerp(.65f,.96f,fade)));
            }
        }
        foreach (int j in faces)
            if (remap[j] >= 0) indices.Add(remap[j]);

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Model);
        if (!mesh)
        {
            mesh = new Mesh { name = "Dying Spruce" };
            AssetDatabase.CreateAsset(mesh, Model);
        }
        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uv);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!mat)
        {
            mat = new Material(source.GetComponent<MeshRenderer>().sharedMaterial);
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        mat.SetFloat("_DyingSpruce", 1);
        mat.EnableKeyword("_DYING_SPRUCE");
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);
        var tree = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            tree.name = "Dying Spruce";
            var filter = tree.GetComponent<MeshFilter>();
            var renderer = tree.GetComponent<MeshRenderer>();
            filter.sharedMesh = mesh;
            renderer.sharedMaterial = mat;
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            var prefab = PrefabUtility.SaveAsPrefabAsset(tree, Trees + "Dying Spruce.prefab");
            if (!prefab) throw new System.Exception("Prefab save failed");
            var forest = AssetDatabase.LoadAssetAtPath<BiomeData>("Assets/Terrain Assets/BiomeSettingsForCustomPerlin/Forest.asset");
            if (!forest.trees.Any(t => t.prefab == prefab))
            {
                var live = forest.trees.Single(t => t.prefab == source);
                var dying = new TreePrefab { prefab = prefab, treeWeight = .09f, density = live.density,
                    scaleMin = live.scaleMin, scaleMax = live.scaleMax, yOffset = live.yOffset,
                    spruceRoots = live.spruceRoots, rootMaterial = live.rootMaterial };
                forest.trees = forest.trees.Append(dying).ToArray();
                EditorUtility.SetDirty(forest);
                AssetDatabase.SaveAssetIfDirty(forest);
            }
        }
        finally { Object.DestroyImmediate(tree); }
        return bare + " bare boughs, " + indices.Count / 3 + " triangles";

        void Limb(Vector3 a, Vector3 b, Vector3 c, float radius)
        {
            const int sides = 5;
            var direction = (c-a).normalized;
            var right = Vector3.Cross(direction, Vector3.up).normalized;
            var up = Vector3.Cross(direction, right);
            int first = verts.Count;
            for (int row = 0; row < 3; row++)
            {
                var point = row == 0 ? a : row == 1 ? b : c;
                for (int j = 0; j <= sides; j++)
                {
                    float angle = 2 * Mathf.PI * j / sides;
                    var normal = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    verts.Add(point + normal * radius * (1 - .47f * row));
                    // Sample inside the same trunk island used by ForestWood's bark pass.
                    uv.Add(new Vector2(.1f + row * .065f, .77f + .1f * j / sides));
                    colors.Add(Color.white);
                    if (j == sides || row == 2) continue;
                    int i = first + row*(sides+1) + j;
                    indices.AddRange(new[]{i,i+1,i+sides+1,i+1,i+sides+2,i+sides+1});
                }
            }
        }
    }
}
