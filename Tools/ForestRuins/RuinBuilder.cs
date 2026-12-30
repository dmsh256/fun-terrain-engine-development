// unity command script run -- --file Tools/ForestRuins/RuinBuilder.cs --entry RuinBuilder.Build
using System.Collections.Generic;
using Settings.Biome;
using UnityEditor;
using UnityEngine;

public sealed class RuinBuilder
{
    const string Folder = "Assets/Prefabs/Forest/Ruins";
    const string MeshPath = "Assets/Models/Forest/Sun Gate.asset";
    readonly List<Vector3> vertices = new();
    readonly List<Color> paint = new();
    readonly List<int> tris = new();
    readonly System.Random random = new(827);
    float R(float amplitude) => ((float)random.NextDouble()*2-1)*amplitude;

    // Chamfered masonry with worn corners. Arch stones widen towards the outside.
    void Stone(Vector3 center, Vector3 size, float roll=0, float yaw=0, float taper=0, bool carving=false)
    {
        var rotation=Quaternion.Euler(0,yaw,roll);
        float wear=Mathf.Min(.085f,Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.18f);
        int start=vertices.Count;
        float shade=.6f+R(.13f);
        for(int row=0;row<4;row++)
        {
            bool cap=row==0 || row==3;
            float sign=row<2?-1:1;
            float y=sign*(size.y*.5f-(cap?0:wear));
            float x=(size.x*.5f-(cap?wear:0))*(1+sign*taper);
            float z=size.z*.5f-(cap?wear:0);
            float cut=wear*1.28f;
            var ring=new Vector2[]{new(-x+cut,-z),new(x-cut,-z),new(x,-z+cut),new(x,z-cut),
                new(x-cut,z),new(-x+cut,z),new(-x,z-cut),new(-x,-z+cut)};
            for(int j=0;j<8;j++)
            {
                var v=rotation*new Vector3(ring[j].x+R(wear*.26f),y+R(wear*.19f),ring[j].y+R(wear*.26f));
                vertices.Add(center+v);
                float top=Mathf.InverseLerp(-.4f,.44f,v.y/size.y);
                float moss=.15f+.3f*top+R(.15f);
                paint.Add(carving?new Color(.97f,1,1,0):new Color(shade+.21f*top,top,top,moss));
                if(row==0)continue;
                int a=start+(row-1)*8+j, b=start+(row-1)*8+(j+1)%8;
                tris.AddRange(new[]{a,a+8,b+8,a,b+8,b});
            }
        }
        for(int j=1;j<7;j++)
            tris.AddRange(new[]{start,start+j,start+j+1,start+24,start+25+j,start+24+j});
    }

    void Box(GameObject root,Vector3 center,Vector3 size)
    {
        var box=root.AddComponent<BoxCollider>();
        box.center=center;
        box.size=size;
    }

    Mesh Masonry(GameObject root)
    {
        foreach(int side in new[]{-1,1})
        {
            float x=side*1.86f;
            Stone(new(x,.04f,0),new(1.65f,1.14f,1.58f));
            Stone(new(x,.72f,0),new(1.43f,.26f,1.39f));
            for(int i=0;i<4;i++)
                Stone(new(x+R(.025f),1.15f+i*.63f,R(.023f)),new(1.1f,.64f,1.09f),R(1.2f),R(3));
            Stone(new(x,3.43f,0),new(1.27f,.22f,1.26f));
            Stone(new(x,3.66f,0),new(1.53f,.27f,1.47f));
            Box(root,new(x,1.63f,0),new(1.16f,4.32f,1.14f));
            Box(root,new(x,.05f,0),new(1.59f,1.12f,1.51f));
            for(int i=0;i<(side<0?4:2);i++)
            {
                float angle=(i+.5f)*15;
                var dir=new Vector3(side*Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad),0);
                Stone(Vector3.up*3.78f+dir*1.86f,new(.49f,1.01f,1.08f),side*(angle-90),R(2),.27f);
            }
            // Rubble and the buried return wall.
            Stone(new(side*3.19f,-.07f,0),new(1.13f,1.05f,1.23f),R(7),R(7));
            Stone(new(side*3.32f,.52f,0),new(1.26f,.5f,1.13f),R(14),R(15));
            Box(root,new(side*3.22f,.09f,0),new(1.1f,1.27f,1.1f));
            for(int j=0;j<5;j++)
                Stone(new(side*(2.2f+R(1.1f)),.03f,R(1.65f)),new(.72f,.57f,.68f),R(40),R(50));
            // Raised sun discs on both faces of the piers.
            foreach(int face in new[]{-1,1})
            {
                var center=new Vector3(x,2.08f,face*.56f);
                Stone(center,new(.84f,.86f,.19f),0,0,0,false);
                center.z+=face*.107f;
                for(int j=0;j<12;j++)
                {
                    float a=j*30;
                    Vector3 d=Quaternion.Euler(0,0,a)*Vector3.up;
                    Stone(center+d*.164f,new(.095f,.054f,.065f),a,0,0,true);
                    if(j==side+3)continue;
                    Stone(center+d*.295f,new(.048f,j%2==0?.17f:.1f,.06f),a,0,.5f,true);
                }
            }
        }
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if(!mesh)
        {
            mesh=new Mesh{name="Sun Gate"};
            AssetDatabase.CreateAsset(mesh,MeshPath);
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(paint);
        mesh.SetTriangles(tris,0);
        mesh.RecalculateNormals();
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        return mesh;
    }

    public static string Build()
    {
        var shader=Shader.Find("Stolen Sun/Ground Mist");
        if(!shader || ShaderUtil.ShaderHasError(shader))throw new System.Exception("Check ground mist shader");
        if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets/Prefabs/Forest","Ruins");
        const string path="Assets/Materials/Forest/Ground Mist.mat";
        var fog=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!fog)
        {
            fog=new Material(shader);
            AssetDatabase.CreateAsset(fog,path);
        }
        var gate=new GameObject("Sun Gate");
        var mist=GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            gate.AddComponent<MeshFilter>().sharedMesh=new RuinBuilder().Masonry(gate);
            gate.AddComponent<MeshRenderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Forest/Mossy Slate.mat");
            mist.name="Ground Mist";
            Object.DestroyImmediate(mist.GetComponent<Collider>());
            var renderer=mist.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=fog;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            var forest=AssetDatabase.LoadAssetAtPath<BiomeData>("Assets/Terrain Assets/BiomeSettingsForCustomPerlin/Forest.asset");
            var ruinPrefab=PrefabUtility.SaveAsPrefabAsset(gate,Folder+"/Sun Gate.prefab");
            var mistPrefab=PrefabUtility.SaveAsPrefabAsset(mist,"Assets/Prefabs/Forest/Ground Mist.prefab");
            if(!ruinPrefab || !mistPrefab)throw new System.Exception("Could not save forest prefabs");
            forest.stoneRuin=ruinPrefab;
            forest.groundMist=mistPrefab;
            EditorUtility.SetDirty(forest);
            AssetDatabase.SaveAssetIfDirty(forest);
            return gate.GetComponent<MeshFilter>().sharedMesh.bounds.ToString();
        }
        finally {Object.DestroyImmediate(mist);Object.DestroyImmediate(gate);}
    }
}
