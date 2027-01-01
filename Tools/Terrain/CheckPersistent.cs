// Run in Play Mode after world bootstrap.
using UnityEngine;
using Generators.Terrain;
using Generators.MeshGenerator;
using WorldGeneration.Biomes;
using WorldGeneration.Terrain;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;

var g = Object.FindAnyObjectByType<TerrainGenerator>();
var settings = g.meshSettings;
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var chunks = (Dictionary<Vector2,TerrainChunk>)typeof(TerrainGenerator).GetField("terrainChunkDictionary",flags).GetValue(g);
var field = typeof(TerrainChunk).GetField("meshFilter",flags);
int cells = 0, live = 0, changed = 0, tiled = 0;
float error = 0;
foreach (var chunk in chunks.Values)
{
    var filter = (MeshFilter)field.GetValue(chunk);
    var collider = filter.GetComponent<MeshCollider>();
    if (!filter.gameObject.activeInHierarchy || !collider.sharedMesh) continue;
    var surface = chunk.Surface;
    int chunkCells = 0;
    var original = new TerrainSurface(surface.Map,surface.Spacing, Vector2.zero, default, 0);
    var spawn = new TerrainSpawnData(chunk.coordinates, settings, surface);
    HashSet<Vector3> tilePoints = null;
    if (!filter.GetComponent<MeshRenderer>().enabled)
        tilePoints = new HashSet<Vector3>(filter.GetComponentsInChildren<MeshFilter>()
            .Where(f => f.name == "Terrain tile").SelectMany(f=>f.sharedMesh.vertices));
    for (int z=0;z<surface.Cells;z++)
    for (int x=0;x<surface.Cells;x++)
    {
        if (!surface.IsRefined(x,z)) continue;
        cells++;
        chunkCells++;
        if (tilePoints != null)
        {
            Vector3 middle = new Vector3(x+.5f,0,z+.5f)*surface.Spacing;
            middle.y = surface.Height(middle);
            if (!tilePoints.Contains(middle)) throw new System.Exception($"Missing tiled vertex at {middle}");
            tiled++;
        }
        for (int k=0;k<4;k++)
        {
            Vector3 p = new Vector3(x+.073f+.24f*k,0,z+.191f+.18f*k)*surface.Spacing;
            float h = TerrainSampler.SampleHeightContinuous(spawn,p);
            if (Mathf.Abs(original.Height(p)-h)>.001f) changed++;
            var start = filter.transform.TransformPoint(p + Vector3.up*(h+.04f));
            if (!collider.Raycast(new Ray(start,Vector3.down),out var hit,.08f))
                throw new System.Exception($"Missing ground {start}");
            error = Mathf.Max(error,Mathf.Abs(hit.point.y-h-filter.transform.position.y));
            live++;
        }
    }
    if (chunkCells > g.physicalSurface.cellBudget) throw new System.Exception("Budget exceeded");
}
if (changed==0 || error>.002f) throw new System.Exception($"Live samples {live}, changed {changed}, error {error}");

int n = settings.numVerticesPerLine;
var heights = new float[n,n];
for (int i=0; i<n; i++)
for (int j=0; j<n; j++)
    heights[i,j] = 200-i*.32f+1.3f*Mathf.Sin(j*.45f)+.3f*Mathf.Cos(i*.3f);
var map = new Generators.HeightMap.HeightMap(heights,0,210);
var options = new SurfaceRefinement
{
    cellBudget = 160, minimumCurvature = .03f, rockRelief = .09f
};
var test = new TerrainSurface(map,settings.meshScale,Vector2.zero,options,17);
int selected = 0;
for (int z = 0; z < test.Cells; z++)
for (int x = 0; x < test.Cells; x++)
    if (test.IsRefined(x, z)) selected++;
if (selected != options.cellBudget)
    throw new System.Exception($"Expected {options.cellBudget} refined cells, found {selected}.");
var render = MeshGenerator.GenerateTerrainMesh(test,new int[n,n],settings,0).CreateMesh();
var physics = ColliderMeshGenerator.GenerateColliderMesh(test).CreateColliderMesh();
try
{
    if (!render.vertices.SequenceEqual(physics.vertices) ||
        !render.triangles.SequenceEqual(physics.triangles)) throw new System.Exception("Geometry disagreement");
    var vertices = physics.vertices;
    var indices = physics.triangles;
    var plain = new TerrainSurface(map,settings.meshScale, Vector2.zero, default, 0);
    float rise=0, depth=0;
    for(int i=0; i<vertices.Length; i++)
    {
        var p = vertices[i];
        float delta = p.y-plain.Height(p);
        rise = Mathf.Max(rise,delta);
        depth = Mathf.Max(depth,-delta);
    }
    if (rise < .001f || depth < .001f)
        throw new System.Exception($"Missing relief, rise {rise} depth {depth}");
    var edges = new Dictionary<(int,int),int>();
    for (int i=0;i<indices.Length;i+=3)
    {
        Vector3 a=vertices[indices[i]],b=vertices[indices[i+1]],c=vertices[indices[i+2]];
        var p=(a+b+c)/3;
        float h=test.Sample(p,out var normal);
        Vector3 cross=Vector3.Cross(b-a,c-a);
        if(cross.y<=0 || Mathf.Abs(h-p.y)>.0001f || Vector3.Dot(cross.normalized,normal)<.9999f)
            throw new System.Exception($"Invalid face at {p}");
        for(int j=0;j<3;j++)
        {
            int u=indices[i+j],v=indices[i+(j+1)%3];
            var key=u<v?(u,v):(v,u);
            edges.TryGetValue(key,out int occurrences);
            edges[key]=occurrences+1;
        }
    }
    if(edges.Values.Count(v=>v==1)!=4*test.Cells || edges.Values.Any(v=>v>2))
        throw new System.Exception("Unexpected open edges");
}
finally
{
    Object.Destroy(render);
    Object.Destroy(physics);
}
$"{cells} physical cells, {tiled} tiled centers, {live} live hits, {changed} displaced, max error {error:F6} m. Synthetic topology passed."
