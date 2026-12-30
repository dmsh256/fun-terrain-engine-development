// unity command script run -- --file Tools/DeadFirs/WatcherMotes.cs --entry WatcherMotes.Build
using UnityEditor;
using UnityEngine;

public static class WatcherMotes
{
    const string PrefabPath = "Assets/Prefabs/Forest/Trees/Watcher.prefab";
    const string MaterialPath = "Assets/Materials/Forest/Watcher Motes.mat";
    const string MeshPath = "Assets/Models/Forest/Watcher Motes.asset";

    public static string Build()
    {
        var shader = Shader.Find("Stolen Sun/Watcher Motes");
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new System.Exception("Watcher Motes shader unavailable");
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        const int count = 24;
        var positions = new Vector3[4 * count];
        var corners = new Vector2[4 * count];
        var seeds = new Vector2[4 * count];
        var indices = new int[6 * count];
        var rng = new System.Random(528);
        float Roll() => (float)rng.NextDouble();
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.4f + Roll() * .55f;
            float radius = Mathf.Lerp(1.05f, 2.65f, Roll());
            float height = .86f + 5.5f * Mathf.Pow(Roll(), 1.55f);
            var center = new Vector3(Mathf.Cos(angle)*radius - height*.11f, height, Mathf.Sin(angle)*radius);
            var seed = new Vector2(Roll()*Mathf.PI*2, Roll());
            int k = 4*i;
            for (int j = 0; j < 4; j++)
            {
                positions[k+j] = center;
                corners[k+j] = new Vector2(j==0 || j==3 ? -1 : 1, j<2 ? -1 : 1);
                seeds[k+j] = seed;
            }
            new[]{k,k+1,k+2,k,k+2,k+3}.CopyTo(indices,6*i);
        }
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (!mesh)
        {
            mesh = new Mesh {name="Watcher Motes"};
            AssetDatabase.CreateAsset(mesh, MeshPath);
        }
        mesh.Clear();
        mesh.vertices = positions;
        mesh.uv = corners;
        mesh.uv2 = seeds;
        mesh.triangles = indices;
        // Allow for shader displacement and billboard expansion.
        var bounds = mesh.bounds;
        bounds.Expand(2.2f);
        mesh.bounds = bounds;
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);

        var tree = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var motes = tree.transform.Find("Night motes");
            if (!motes)
            {
                motes = new GameObject("Night motes",typeof(MeshFilter),typeof(MeshRenderer)).transform;
                motes.SetParent(tree.transform, false);
            }
            motes.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = motes.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            PrefabUtility.SaveAsPrefabAsset(tree, PrefabPath, out bool saved);
            if (!saved) throw new System.Exception("Unable to save Watcher");
        }
        finally { PrefabUtility.UnloadPrefabContents(tree); }
        return count + " motes per Watcher";
    }
}
