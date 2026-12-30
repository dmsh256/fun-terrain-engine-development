// unity command script run -- --file Tools/DeadFirs/HighPine.cs --entry HighPine.Build
using System.Collections.Generic;
using System.Linq;
using Settings.Biome;
using Settings.Prefabs;
using UnityEditor;
using UnityEngine;

public sealed class HighPine
{
    const string MeshPath = "Assets/Models/Forest/High Pine.asset";
    const string PrefabPath = "Assets/Prefabs/Forest/Trees/High Pine.prefab";
    readonly List<Vector3> points = new();
    readonly List<Vector2> uv = new();
    readonly List<int> triangles = new();
    readonly System.Random random = new(1753);
    float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)random.NextDouble());
    static Vector3 Radial(float a) => new(Mathf.Cos(a), 0, Mathf.Sin(a));
    static readonly Vector3 Up = Vector3.up;

    static Vector3 Spine(float y)
    {
        // Match the flare and offset sampled by the procedural roots.
        float x = Mathf.Lerp(-.025f, .022f, y / .49f);
        float h = Mathf.Max(y - .49f, 0);
        return new Vector3(x + h * .025f * Mathf.Sin(h * .74f), y, h * .02f * Mathf.Sin(h * 1.1f));
    }

    void Quad(int a, int b, int c, int d)
    {
        triangles.Add(a); triangles.Add(b); triangles.Add(c);
        triangles.Add(a); triangles.Add(c); triangles.Add(d);
    }

    void Wood(Vector3[] path, float[] radii, int sides, float repeats)
    {
        var axis = (path.Last() - path[0]).normalized;
        var right = Vector3.Cross(axis, Mathf.Abs(axis.y) > .94f ? Vector3.forward : Up).normalized;
        float distance = 0;
        for (int i = 0; i < path.Length; i++)
        {
            if (i > 0) distance += Vector3.Distance(path[i],path[i-1]);
            var tangent = (path[Mathf.Min(i+1,path.Length-1)] - path[Mathf.Max(i-1,0)]).normalized;
            var across = Vector3.Cross(tangent,right).normalized;
            right = Vector3.Cross(across,tangent);
            // Keep the coordinates inside the opaque wood island of the shared cutout atlas.
            float u = .045f + Mathf.PingPong(distance * .113f, 5f/17f);
            for (int j = 0; j <= sides; j++)
            {
                float t = j/(float)sides;
                float a = t * 2 * Mathf.PI;
                Vector3 outward = right * Mathf.Cos(a) + across * Mathf.Sin(a);
                int k = points.Count;
                points.Add(path[i] + outward * radii[i] * (1 + .035f*Mathf.Sin(5*a+i*.4f)));
                uv.Add(new Vector2(u,.733f + repeats*t/11f));
                if (i > 0 && j > 0) Quad(k-sides-2,k-sides-1,k,k-1);
            }
        }
    }

    // A folded spray with a lifted tip. The painted stem runs up the centre of the first atlas card.
    void Spray(Vector3 origin, float angle, float span, float lift, float width)
    {
        var forward = Radial(angle);
        var side = Vector3.Cross(forward,Up);
        float tilt = Range(-.48f,.48f);
        for (int i = 0; i <= 3; i++)
        {
            float t = i/3f;
            Vector3 mid = origin + forward * (span*t) + Up * (lift*t + span*.13f*t*t);
            for (int j = -1; j <= 1; j++)
            {
                int k = points.Count;
                points.Add(mid + width * (side*j + Up*(tilt*j - .31f*j*j)));
                uv.Add(new Vector2(.174f + j*.162f, .0095f + t*(j==0 ? .667f : .588f)));
                if (i > 0 && j > -1) Quad(k-4,k-3,k,k-1);
            }
        }
    }

    void Grow()
    {
        float[] levels = {-.14f,0,.22f,.49f,1.2f,2.45f,3.7f,4.95f,6,6.7f,7.4f,8,8.6f,9.1f,9.58f};
        Wood(levels.Select(Spine).ToArray(),
            new[]{.30f,.29f,.24f,.203f,.17f,.156f,.145f,.133f,.12f,.11f,.1f,.085f,.07f,.05f,.014f},12,2);
        for (int i = 0; i < 10; i++)
        {
            var p = Spine(Range(2.4f,6.1f));
            var d = Radial(i*2.4f) * Range(.24f,.57f);
            Wood(new[]{p,p+d*.72f+Up*.09f,p+d+Up*Range(.02f,.18f)},new[]{.052f,.034f,.019f},5,.28f);
        }
        // Offset each whorl and leave unequal gaps between the lifted fans of foliage.
        for (int i = 0; i < 22; i++)
        {
            float t = i/21f;
            float angle = i*2.4f + Range(-.27f,.27f);
            float span = Range(1.05f,1.56f) * (1-.7f*t*t);
            float lift = Range(.32f,.78f);
            var p = Spine(5.95f + 3.42f*t + Range(-.12f,.12f));
            var d = Radial(angle);
            var elbow = p + d*(span*.49f) + Up*(lift*.25f);
            var tip = p + Radial(angle+Range(-.19f,.19f))*span + Up*lift;
            Wood(new[]{p,elbow,tip},new[]{.068f-.033f*t,.041f-.015f*t,.009f},6,.36f);
            for(int j=0;j<7;j++)
            {
                float f = j/7f;
                var anchor = Vector3.Lerp(elbow,tip,f);
                float spread = (j%2==0 ? 1 : -1) * (1-f) * Range(.92f,1.55f);
                float size = Range(.72f,1.06f) * (1-.37f*t);
                Spray(anchor,angle+spread,size,Range(-.16f,.44f)*size,size*.47f);
            }
        }
        for(int i=0;i<7;i++)
            Spray(Spine(9.25f),i*2.4f,Range(.25f,.58f),Range(.62f,.94f),.26f);
    }

    public static string Build()
    {
        var pine = new HighPine();
        pine.Grow();
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (!mesh)
        {
            mesh = new Mesh {name="High Pine"};
            AssetDatabase.CreateAsset(mesh,MeshPath);
        }
        mesh.Clear();
        mesh.SetVertices(pine.points);
        mesh.SetUVs(0,pine.uv);
        mesh.SetTriangles(pine.triangles,0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        var forest = AssetDatabase.LoadAssetAtPath<BiomeData>("Assets/Terrain Assets/BiomeSettingsForCustomPerlin/Forest.asset");
        var spruce = forest.trees.Single(t=>t.prefab.name=="Living Spruce");
        var go = new GameObject("High Pine");
        try
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = spruce.prefab.GetComponent<MeshRenderer>().sharedMaterial;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go,PrefabPath);
            if (!prefab) throw new System.Exception("Could not save pine");
            if (!forest.trees.Any(t=>t.prefab==prefab))
            {
                var entry = new TreePrefab { prefab=prefab, treeWeight=.125f, density=spruce.density,
                    yOffset=-.45f, scaleMin=2.15f, scaleMax=3.35f, spruceRoots=true, rootMaterial=spruce.rootMaterial };
                forest.trees=forest.trees.Append(entry).ToArray();
                EditorUtility.SetDirty(forest);
                AssetDatabase.SaveAssetIfDirty(forest);
            }
        }
        finally {Object.DestroyImmediate(go);}
        return mesh.bounds+" "+pine.triangles.Count/3+" triangles";
    }
}
