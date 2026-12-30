// unity command script run -- --file Tools/ForestFlowers/MoonstarBuilder.cs --entry MoonstarBuilder.Build
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Settings.Biome;

public class MoonstarBuilder
{
    readonly List<Vector3> points = new();
    readonly List<Vector2> uv = new();
    readonly List<Color> colors = new();
    readonly List<int> solid = new();
    readonly List<int> halos = new();
    static readonly Vector3 Up = Vector3.up;
    static Vector3 Ray(float angle) => new(Mathf.Cos(angle),0,Mathf.Sin(angle));

    void Add(Vector3 p, Color c, Vector2 tex = default)
    {
        points.Add(p);
        colors.Add(c);
        uv.Add(tex);
    }

    void Stem(Vector3 a, Vector3 b, float radius, Color color)
    {
        var axis = (b-a).normalized;
        var x = Vector3.Cross(axis, Vector3.right).normalized;
        var z = Vector3.Cross(axis,x);
        int first = points.Count;
        for(int i=0;i<5;i++)
        {
            float angle = i * 2*Mathf.PI/5;
            var d = radius*(x*Mathf.Cos(angle)+z*Mathf.Sin(angle));
            Add(a+d,color);
            Add(b+d*.87f,color);
            int j=first+i*2, k=first+((i+1)%5)*2;
            solid.AddRange(new[]{j,k,k+1,j,k+1,j+1});
        }
    }

    void Blade(Vector3 basePoint, Vector3 reach, Vector3 up, float height, float bend, float width, bool petal)
    {
        var side = Vector3.Cross(reach,up).normalized;
        for(int row=0;row<=6;row++)
        {
            float t=row/6f;
            float arch=Mathf.Sin(t*Mathf.PI);
            var mid=basePoint+reach*t+up*(t*height+arch*bend);
            float w=width*(.015f+arch*(.65f+.65f*t));
            var pigment=petal
                ? Color.Lerp(new Color(.085f,.38f,.62f,.44f),new Color(.59f,1,.91f,.97f),t)
                : Color.Lerp(new Color(.055f,.14f,.18f,0),new Color(.16f,.46f,.36f,.1f),t);
            for(int col=-2;col<=2;col++)
            {
                float x=col*.5f;
                var c=col==0 ? Color.Lerp(pigment,petal ? new Color(.86f,1,1,1) : new Color(.38f,.74f,.57f,.32f),.62f) : pigment;
                int i=points.Count;
                Add(mid+side*(x*w)+up*(w*(petal?.45f:-.35f)*Mathf.Abs(x)),c);
                if(row>0 && col>-2) solid.AddRange(new[]{i-6,i-5,i,i-6,i,i-1});
            }
        }
    }

    void Bloom(Vector3 center,float size,float angle)
    {
        var lean=Ray(angle);
        var normal=(Up+lean*.52f).normalized;
        var rotation=Quaternion.FromToRotation(Up,normal);
        var stem=new Color(.16f,.44f,.38f,.13f);
        Vector3 a=-Up*.08f;
        for(int i=1;i<=7;i++)
        {
            float t=i/7f;
            var b=Vector3.Lerp(-Up*.08f,center,t)-lean*(.09f*Mathf.Sin(t*Mathf.PI));
            Stem(a,b,.014f*size,stem);
            if(i==3 || i==5) Blade(b,Ray(angle+i*2f)*.15f,Up,.11f,.03f,.036f,false);
            a=b;
        }
        for(int i=0;i<12;i++)
        {
            var d=rotation*Ray(angle+i*Mathf.PI/6);
            bool inner=i%2==1;
            Blade(center,d*(size*(inner?.11f:.18f)),normal,size*(inner?.116f:.07f),-.023f*size,.05f*size,true);
        }
        for(int i=0;i<7;i++)
        {
            var tip=center+size*(normal*(i==0?.135f:.096f)+(i==0?Vector3.zero:rotation*Ray(i*Mathf.PI/3)*.046f));
            Stem(center,tip,.004f,new Color(.85f,.98f,.72f,.91f));
            Stem(tip,tip+normal*.019f,.012f,new Color(1,.83f,.32f,1));
        }
        // The halo shader expands these four coincident vertices in camera space.
        int first=points.Count;
        foreach(var corner in new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)})
            Add(center+normal*(.075f*size),new Color(1,1,1,.48f*size),corner);
        halos.AddRange(new[]{first,first+1,first+2,first,first+2,first+3});
    }

    Mesh Generate()
    {
        for(int i=0;i<15;i++)
        {
            float t=i/15f;
            Blade(Up*.025f,Ray(i*2.4f)*(.48f-.27f*t),Up,.09f+.38f*t,.12f,.062f,false);
        }
        Bloom(new Vector3(.05f,.88f,.01f),1,-1.3f);
        Bloom(new Vector3(-.26f,.57f,.09f),.79f,3.4f);
        Bloom(new Vector3(.24f,.45f,-.14f),.66f,-.55f);
        const string path="Assets/Models/Forest/Moonstar.asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!mesh)
        {
            mesh=new Mesh{name="Moonstar"};
            AssetDatabase.CreateAsset(mesh,path);
        }
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetUVs(0,uv);
        mesh.subMeshCount=2;
        mesh.SetTriangles(solid,0);
        mesh.SetTriangles(halos,1);
        mesh.RecalculateNormals();
        var bounds=mesh.bounds;
        bounds.Expand(1);
        mesh.bounds=bounds;
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        return mesh;
    }

    static Material MaterialFor(string name)
    {
        string path="Assets/Materials/Forest/"+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(mat) return mat;
        mat=new Material(Shader.Find("Stolen Sun/"+name));
        AssetDatabase.CreateAsset(mat,path);
        return mat;
    }

    public static string Build()
    {
        const string folder="Assets/Prefabs/Forest/Flowers";
        if(!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Prefabs/Forest","Flowers");
        var plant=new GameObject("Moonstar");
        try
        {
            var mesh=new MoonstarBuilder().Generate();
            plant.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=plant.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=new[]{MaterialFor("Moonstar"),MaterialFor("Moonstar Halo")};
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            var light=new GameObject("Petal light").AddComponent<Light>();
            light.transform.SetParent(plant.transform,false);
            light.transform.localPosition=Up*.62f;
            light.type=LightType.Point;
            light.color=new Color(.19f,.85f,1);
            light.range=2.35f;
            light.shadows=LightShadows.None;
            light.intensity=0;
            light.lightmapBakeType=LightmapBakeType.Realtime;
            plant.AddComponent<Gameplay.Moonstar>();
            var prefab=PrefabUtility.SaveAsPrefabAsset(plant,folder+"/Moonstar.prefab");
            if(!prefab) throw new System.Exception("Moonstar save failed");
            var biome=AssetDatabase.LoadAssetAtPath<BiomeData>("Assets/Terrain Assets/BiomeSettingsForCustomPerlin/Forest.asset");
            biome.moonstar=prefab;
            EditorUtility.SetDirty(biome);
            AssetDatabase.SaveAssetIfDirty(biome);
            return prefab.name+" "+mesh.vertexCount;
        }
        finally {Object.DestroyImmediate(plant);}
    }
}
