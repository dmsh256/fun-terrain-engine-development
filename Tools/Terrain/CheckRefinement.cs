// Run in Play Mode after bootstrap with unity command script eval -- --file Tools/Terrain/CheckRefinement.cs
using System.Collections.Generic;
using System.Linq;
using Generators.Terrain;
using UnityEngine;

var generator = Object.FindAnyObjectByType<TerrainGenerator>();
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var stream = generator ? typeof(TerrainGenerator).GetField("terrainRefinementStream",flags).GetValue(generator) : null;
if (!Application.isPlaying || stream == null)
    throw new System.InvalidOperationException("Wait until terrain refinement is running in Play Mode.");
var type = stream.GetType();
int active = (int)type.GetProperty("Active",flags).GetValue(stream);
int updates = (int)type.GetProperty("Uploads",flags).GetValue(stream);
int QueueSize(string name) => ((System.Collections.ICollection)type.GetField(name,flags).GetValue(stream)).Count;
int pending = QueueSize("blending") + QueueSize("changes");
if (active == 0) throw new System.InvalidOperationException("Wait for visible refined tiles.");
int expected = 0;
var tileType = type.GetNestedType("Tile",System.Reflection.BindingFlags.NonPublic);
var byOrigin = (System.Collections.IDictionary)type.GetField("origins",flags).GetValue(stream);
var visibleLevel = tileType.GetProperty("VisibleLevel",flags);
var desired = tileType.GetField("desired",flags);
var adjacent = tileType.GetField("neighbours",flags);
var visibleMesh = tileType.GetProperty("Visible",flags);
var meshIndices = visibleMesh.PropertyType.GetField("indices",flags);
var stitched = visibleMesh.PropertyType.GetField("stitched",flags);
var sharedMask = tileType.GetField("shared",flags);
int Level(object p) => (int)visibleLevel.GetValue(p);
int Planned(object p) => (int)desired.GetValue(p);
var refined = new Dictionary<Mesh,int>();
int transitions = 0;
foreach (var p in byOrigin.Values)
{
    uint mask = 0;
    int side = 0;
    foreach (var peer in (object[])adjacent.GetValue(p))
    {
        if (peer != null)
        {
            int difference = Mathf.Abs(Level(p)-Level(peer));
            if (difference > 1 || Mathf.Abs(Planned(p)-Planned(peer)) > 1)
                throw new System.InvalidOperationException($"Neighbour levels {Level(p)}/{Level(peer)}, planned {Planned(p)}/{Planned(peer)} at {tileType.GetField("bounds",flags).GetValue(p)}");
            if (Level(peer) >= Level(p)) mask |= 255u << (side*8);
            if (difference == 1 && Level(peer) > Level(p)) transitions++;
        }
        side++;
    }
    if (Level(p) == 0) continue;
    var data = visibleMesh.GetValue(p);
    var display = tileType.GetField("display",flags).GetValue(p);
    var mesh = (Mesh)display.GetType().GetField("mesh",flags).GetValue(display);
    var region = tileType.GetField("region",flags).GetValue(p);
    var grid = region.GetType().GetField("terrainGrid",flags).GetValue(region);
    var roots = (System.Array)grid.GetType().GetField("tileGeometries",flags).GetValue(grid);
    var root = roots.GetValue((int)tileType.GetField("key",flags).GetValue(p));
    int fixedCount = ((List<int>)root.GetType().GetField("fixedIndices",flags).GetValue(root)).Count;
    refined.Add(mesh, fixedCount);
    expected += (((List<int>)meshIndices.GetValue(data)).Count - fixedCount) / 3;
    if ((uint)stitched.GetValue(data) != (mask & (uint)sharedMask.GetValue(p)))
        throw new System.InvalidOperationException("The visible edge mask is stale.");
}
// Verify that the union of tile roots covers every original face exactly once,
// including contour walls and permanent surface features.
int baseFaces = 0, matchedWeights = 0;
var regions = (System.Collections.IDictionary)type.GetField("regions",flags).GetValue(stream);
foreach (System.Collections.DictionaryEntry entry in regions)
{
    var region = entry.Value;
    TerrainSurface surface = ((TerrainChunk)entry.Key).Surface;
    var grid = region.GetType().GetField("terrainGrid",flags).GetValue(region);
    var roots = (System.Array)grid.GetType().GetField("tileGeometries",flags).GetValue(grid);
    var original = (Mesh)region.GetType().GetField("originalMesh",flags).GetValue(region);
    var faces = new Dictionary<(Vector3,Vector3,Vector3),int>();
    void CountFaces(IList<Vector3> points, IList<int> indices, int delta)
    {
        for (int i=0;i<indices.Count;i+=3)
        {
            var face = (points[indices[i]],points[indices[i+1]],points[indices[i+2]]);
            faces.TryGetValue(face,out int count);
            faces[face] = count + delta;
        }
    }
    var originalPositions = original.vertices;
    var originalWeights = original.uv3;
    var refinedWeights = new Dictionary<Vector3,Vector2>();
    bool InsideRefinedCell(Vector3 p)
    {
        float x = p.x / surface.Spacing, z = p.z / surface.Spacing;
        int cellX = Mathf.FloorToInt(x), cellZ = Mathf.FloorToInt(z);
        return x > cellX && z > cellZ && surface.IsRefined(cellX,cellZ);
    }
    for (int i = 0; i < originalPositions.Length; i++)
        if (InsideRefinedCell(originalPositions[i])) refinedWeights[originalPositions[i]] = originalWeights[i];

    CountFaces(originalPositions,original.triangles,1);
    foreach (var root in roots)
    {
        var points = (List<Vector3>)root.GetType().GetField("positions",flags).GetValue(root);
        var weights = (List<Vector2>)root.GetType().GetField("weights",flags).GetValue(root);
        CountFaces(points,(List<int>)root.GetType().GetField("indices",flags).GetValue(root),-1);
        for (int i = 0; i < points.Count; i++)
        {
            if (!InsideRefinedCell(points[i])) continue;
            if (!refinedWeights.TryGetValue(points[i],out var weight) ||
                (weights[i] - weight).sqrMagnitude > 1e-10f)
                throw new System.InvalidOperationException($"Cliff weights differ at {points[i]} in chunk {((TerrainChunk)entry.Key).coordinates}.");
            matchedWeights++;
        }
    }
    int mismatch = faces.Values.Count(value => value != 0);
    if (mismatch > 0) throw new System.Exception($"Tile geometry differs from the shared surface at {mismatch} faces.");
    baseFaces += faces.Count;
}
float size = generator.meshSettings.meshWorldSize;
var filters = Object.FindObjectsByType<MeshFilter>();
var chunks = filters.Where(f => f.name == "Terrain tile" && f.GetComponent<MeshRenderer>().enabled).GroupBy(f => f.transform.parent);
int triangles = 0, refinedTiles = 0, badEdges = 0, badFaces = 0;
float smallest = float.PositiveInfinity;
var shared = new Dictionary<(Vector3,Vector3),int>();
int crossings = 0;
foreach (var chunk in chunks)
{
    var counts = new Dictionary<(Vector3,Vector3),int>();
    var seams = new HashSet<(Vector3,Vector3)>();
    void Scan(Mesh mesh)
    {
        bool adaptive = refined.TryGetValue(mesh, out int start);
        if (adaptive) refinedTiles++;
        var positions = mesh.vertices;
        var indices = mesh.triangles;
        for (int i = 0; i < indices.Length; i += 3)
        {
            bool detail = adaptive && i >= start;
            if (detail)
            {
                var a = positions[indices[i]];
                var b = positions[indices[i+1]];
                var c = positions[indices[i+2]];
                float area = Vector3.Cross(b-a,c-a).y * 0.5f;
                if (!(area > 0)) badFaces++;
                smallest = Mathf.Min(smallest,area);
                triangles++;
            }
            for (int j = 0; j < 3; j++)
            {
                var p = positions[indices[i+j]];
                var q = positions[indices[i+(j+1)%3]];
                if (p.x > q.x || (p.x == q.x && p.z > q.z)) (p,q) = (q,p);
                if (detail) seams.Add((p,q));
                counts.TryGetValue((p,q),out int count);
                counts[(p,q)] = count + 1;
            }
        }
    }
    if (chunk.Key.GetComponent<MeshRenderer>().enabled)
        throw new System.InvalidOperationException("Fallback still rendered under tiles.");
    foreach (var tile in chunk) Scan(tile.sharedMesh);
    bool Border(float x) => Mathf.Approximately(x,0) || Mathf.Approximately(x,size);
    foreach (var (a,b) in seams)
    {
        if (a.x == b.x && Border(a.x) || a.z == b.z && Border(a.z))
        {
            // A segment shorter than one grid interval needs a matching peer,
            // including its exact height, in the neighbouring chunk.
            if (Mathf.Abs(a.x-b.x)+Mathf.Abs(a.z-b.z) < generator.meshSettings.meshScale * 0.99f)
            {
                var key = (a+chunk.Key.position,b+chunk.Key.position);
                shared.TryGetValue(key,out int count);
                shared[key] = count + counts[(a,b)];
                crossings++;
            }
            continue;
        }
        if (counts[(a,b)] != 2) badEdges++;
    }
}
badEdges += shared.Count(pair => pair.Value != 2);
if (badEdges != 0 || badFaces != 0 || refinedTiles != active ||
    triangles != expected || triangles > generator.refinement.triangleBudget ||
    updates > generator.refinement.uploadsPerFrame)
    throw new System.InvalidOperationException($"Invalid faces {badFaces}, unmatched interior edges {badEdges}, " +
        $"refinedTiles {refinedTiles}/{active}, triangles {triangles}/{expected}, " +
        $"updates {updates}.");
$"Frame {Time.frameCount}, {baseFaces} base faces, {matchedWeights} matching material samples, {refinedTiles} refined tiles, {triangles} triangles, smallest projected area {smallest:F6} m², {transitions} LOD transitions, {crossings} refined chunk edge samples, {pending} pending."
