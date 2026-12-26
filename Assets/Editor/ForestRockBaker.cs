using System.Collections.Generic;
using Generators.MeshGenerator;
using UnityEditor;
using UnityEngine;
using Random = System.Random;

// Keep the cliff generator as the single source of stone shapes. Only the
// forest library is shaded and sunk around a ground-level pivot.
public static class ForestRockBaker
{
    const string MeshFolder = "Assets/Models/Forest/Rocks";
    const string PrefabFolder = "Assets/Prefabs/Forest/Rocks";
    const string MaterialFolder = "Assets/Materials/Forest";

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int split = path.LastIndexOf('/');
        string parent = path.Substring(0, split);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(split + 1));
    }

    [MenuItem("Tools/Stolen Sun/Rebuild Forest Rocks")]
    public static void Bake()
    {
        EnsureFolder(MeshFolder);
        EnsureFolder(PrefabFolder);
        EnsureFolder(MaterialFolder);
        string materialPath = MaterialFolder + "/Mossy Slate.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (!material)
        {
            material = new Material(Shader.Find("Stolen Sun/Forest Stone")) { enableInstancing = true };
            AssetDatabase.CreateAsset(material, materialPath);
        }

        for (int i = 0; i < 12; i++)
        {
            string name = new[] { "Slab", "Boulder", "Outcrop" }[i / 4] + " " + (i % 4 + 1);
            string meshPath = MeshFolder + "/" + name + ".asset";
            string prefabPath = PrefabFolder + "/" + name + ".prefab";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            bool create = !mesh;
            if (create) mesh = new Mesh { name = name };
            Sculpt(mesh, i);
            if (create) AssetDatabase.CreateAsset(mesh, meshPath);
            else
            {
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssetIfDirty(mesh);
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)) continue;
            var rock = new GameObject(name);
            try
            {
                rock.AddComponent<MeshFilter>().sharedMesh = mesh;
                rock.AddComponent<MeshRenderer>().sharedMaterial = material;
                rock.AddComponent<MeshCollider>().sharedMesh = mesh;
                PrefabUtility.SaveAsPrefabAsset(rock, prefabPath);
            }
            finally { Object.DestroyImmediate(rock); }
        }
    }

    static void Sculpt(Mesh mesh, int index)
    {
        var rng = new Random(8191 + index * 104729);
        float Roll(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var levels = new List<float>();
        var indices = new List<int>();
        int family = index / 4;
        float width = new[] { 0.95f, 1.55f, 2.65f }[family] * Roll(0.86f, 1.16f);
        float height = width * new[] { 0.34f, 0.78f, 0.93f }[family] * Roll(0.84f, 1.14f);
        float depth = width * Roll(0.59f, 0.94f);
        float moss = Roll(-0.18f, 0.15f);
        int pieces = 1 + family + index % 2;
        for (int p = 0; p < pieces; p++)
        {
            float ratio = p == 0 ? 1 : 0.56f / Mathf.Sqrt(p);
            float azimuth = p * 2.4f + index;
            var offset = p == 0 ? Vector3.zero :
                new Vector3(Mathf.Cos(azimuth) * width, 0, Mathf.Sin(azimuth) * depth) * 0.48f;
            var size = new Vector3(width, height * (p == 0 ? 1 : Roll(0.56f, 1)), depth) * ratio;
            var shape = RockFormationGenerator.Generate(new RockFormationSettings
            {
                seed = rng.Next(), size = size, resolution = p == 0 ? 5 + family : 4,
                sides = rng.Next(5, 9), taper = Roll(0.08f, 0.44f), bevel = Roll(0.46f, 0.78f),
                lean = Roll(-0.22f, 0.22f), fractures = rng.Next(3, 7),
                fractureDepth = Roll(0.12f, 0.24f), weathering = 0.036f, creaseAngle = 32
            });
            var rotation = Quaternion.Euler(Roll(-7, 7), Roll(-23, 23), Roll(-6, 6));
            offset.y = -size.y * 0.33f;
            int first = vertices.Count;
            for (int j = 0; j < shape.vertices.Length; j++)
            {
                Vector3 point = rotation * shape.vertices[j] + offset;
                vertices.Add(point);
                normals.Add(rotation * shape.normals[j]);
                levels.Add(Mathf.Clamp01(point.y / size.y + 0.33f));
            }
            foreach (int triangleIndex in shape.triangles)
                indices.Add(first + triangleIndex);

            // Preserve the original companion stone seeds after removing two
            // random paint samples per face from the old generator.
            for (int k = 0; k < shape.triangles.Length; k += 3)
            {
                rng.Next();
                rng.Next();
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(indices, 0);
        BakeExposure(mesh, vertices, indices, levels, moss, index);
    }

    static void BakeExposure(Mesh mesh, List<Vector3> points, List<int> indices,
        List<float> levels, float moss, int index)
    {
        // Area-weighted directions shared across split edges keep the baked
        // exposure and moss continuous while the light still sees sharp ridges.
        var directions = new Dictionary<Vector3, Vector3>();
        for (int i = 0; i < indices.Count; i += 3)
        {
            Vector3 a = points[indices[i]], b = points[indices[i+1]], c = points[indices[i+2]];
            Vector3 area = Vector3.Cross(b-a, c-a);
            for (int j = i; j < i+3; j++)
            {
                Vector3 p = points[indices[j]];
                directions.TryGetValue(p, out Vector3 sum);
                directions[p] = sum + area;
            }
        }

        var probe = new GameObject("Rock exposure probe") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            // Query this formation only, including its smaller satellite stones.
            var collider = probe.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            var paint = new Color32[points.Count];
            var cache = new Dictionary<Vector3, Color32>();
            float span = mesh.bounds.size.magnitude;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i];
                if (cache.TryGetValue(p, out paint[i])) continue;
                Vector3 n = directions[p].normalized;
                float sky = SkyVisibility(collider, p + n * (0.002f * span), n, span);
                float level = levels[i];
                float damp = Mathf.PerlinNoise(13 + index + p.x * 1.65f, 72 + p.z * 1.65f);
                float cover = damp + moss + n.y * 0.47f + level * 0.22f - 0.50f;
                paint[i] = new Color(sky, level, Mathf.Clamp01(n.y), Mathf.Clamp01(cover));
                cache.Add(p, paint[i]);
            }
            mesh.colors32 = paint;
        }
        finally { Object.DestroyImmediate(probe); }
    }

    static float SkyVisibility(MeshCollider collider, Vector3 origin, Vector3 normal, float span)
    {
        // Golden-angle hemisphere. Normalize by the cosine integral over a full
        // exposed horizontal surface, so overhangs naturally receive less sky.
        const int count = 96;
        float visible = 0;
        for (int i = 0; i < count; i++)
        {
            float y = (i + 0.5f) / count;
            float r = Mathf.Sqrt(1 - y*y);
            Vector3 dir = new(r * Mathf.Cos(i * 2.399963f), y, r * Mathf.Sin(i * 2.399963f));
            float cosine = Vector3.Dot(dir, normal);
            if (cosine > 0 && !collider.Raycast(new Ray(origin, dir), out _, span))
                visible += cosine;
        }
        return Mathf.Clamp01(2 * visible / count);
    }
}
