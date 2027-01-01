// Run after bootstrap via unity command script eval -- --file Tools/Terrain/CheckSurface.cs
using UnityEngine;
using Generators.Terrain;
using Generators.MeshGenerator;
using WorldGeneration.Biomes;
using WorldGeneration.Terrain;
using System.Reflection;
using System.Collections.Generic;

var generator = Object.FindAnyObjectByType<TerrainGenerator>();
var settings = generator.meshSettings;
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var chunks = (Dictionary<Vector2,TerrainChunk>)typeof(TerrainGenerator).GetField("terrainChunkDictionary",flags).GetValue(generator);
var filterField = typeof(TerrainChunk).GetField("meshFilter",flags);
int hits = 0, shared = 0, walls = 0;
float maxError = 0;
foreach (var chunk in chunks.Values)
{
    var filter = (MeshFilter)filterField.GetValue(chunk);
    var collider = filter.GetComponent<MeshCollider>();
    if (!filter.gameObject.activeInHierarchy || !collider.sharedMesh) continue;
    if (filter.sharedMesh == collider.sharedMesh) shared++;
    var surface = chunk.Surface;
    if (surface.Map.HasWalls) walls++;
    var spawn = new TerrainSpawnData(chunk.coordinates, settings, surface);
    for (int z = 0; z < surface.Cells; z += 5)
    for (int x = 0; x < surface.Cells; x += 5)
    {
        var p = new Vector3(x + .31f, 0, z + .73f) * surface.Spacing;
        float h = TerrainSampler.SampleHeightContinuous(spawn, p);
        // Probe the ground locally to avoid rocks above it.
        var start = filter.transform.TransformPoint(p + Vector3.up * (h + .1f));
        if (!collider.Raycast(new Ray(start,Vector3.down),out var hit,.2f))
            throw new System.Exception($"Missing ground at {start}");
        maxError = Mathf.Max(maxError, Mathf.Abs(hit.point.y - filter.transform.position.y - h));
        hits++;
    }
}
if (hits == 0 || maxError > .002f) throw new System.Exception($"Hits {hits}, error {maxError}");

int n = settings.numVerticesPerLine;
var grid = new float[n,n];
grid[2,2] = 1;
var synthetic = new TerrainSurface(new Generators.HeightMap.HeightMap(grid,0,1), settings.meshScale, Vector2.zero, default, 0);
var render = MeshGenerator.GenerateTerrainMesh(synthetic,new int[n,n],settings,0).CreateMesh();
var physics = ColliderMeshGenerator.GenerateColliderMesh(synthetic).CreateColliderMesh();
var obj = new GameObject("Surface validation");
try
{
    var meshCollider = obj.AddComponent<MeshCollider>();
    var spawn = new TerrainSpawnData(default,settings,synthetic);
    foreach (var mesh in new[]{render,physics})
    {
        meshCollider.sharedMesh = mesh;
        for (int z = 1; z < 10; z++)
        for (int x = 1; x < 10; x++)
        {
            var p = new Vector3(.1f*x,0,.1f*z)*settings.meshScale;
            float h = TerrainSampler.SampleHeightContinuous(spawn,p);
            if (Mathf.Abs(h - .1f*Mathf.Min(x,z)) > .0001f ||
                !meshCollider.Raycast(new Ray(p+Vector3.up*2,Vector3.down),out var hit,3) ||
                Mathf.Abs(hit.point.y-h) > .0001f ||
                (x!=z && Vector3.Dot(hit.normal,TerrainSampler.SampleNormalContinuous(spawn,p)) < .9999f))
                throw new System.Exception($"Synthetic mismatch at {p}");
        }
    }
}
finally
{
    Object.Destroy(obj);
    Object.Destroy(render);
    Object.Destroy(physics);
}
$"{hits} live samples, {shared} shared meshes, {walls} wall chunks, max error {maxError:F6} m. Both synthetic meshes passed."
