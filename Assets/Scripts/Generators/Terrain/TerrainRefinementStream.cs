using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Generators.Terrain
{
    // Main-thread ownership of the near tiles and transition buffers.
    internal sealed class TerrainRefinementStream : IDisposable
    {
        private const int MaxJobs = 4;
        private const int MaxTiles = 160;
        private const float BlendTime = 0.14f;
        private readonly TerrainRefinement settings;
        private readonly Vector2 phase;
        private readonly int size;
        private readonly float water;
        private readonly Dictionary<TerrainChunk, Region> regions = new();
        private readonly List<TerrainChunk> expiredChunks = new();
        private readonly List<Tile> tileCandidates = new();
        private readonly List<Tile> changes = new();
        private readonly Dictionary<Vector2Int, Tile> origins = new();
        private readonly List<(Tile tile, int previous)> promotions = new();
        private int reserved;
        private readonly Stack<TerrainTileMesh> buffers = new();
        private readonly List<(Tile tile, TerrainTileMesh data)> cache = new(16);
        private readonly Queue<Tile> blending = new();
        private readonly HashSet<TerrainChunk> loading = new();
        private readonly Dictionary<TerrainChunk, TerrainGrid> prepared = new();
        private Vector2 lastPosition;
        private float nextPlan;
        private int jobs;
        private bool disposed;
        private int Active { get; set; }
        private int Uploads { get; set; }

        private sealed class Region
        {
            internal readonly TerrainGrid terrainGrid;
            internal readonly MeshFilter meshFilter;
            internal readonly Material material;
            internal readonly Mesh originalMesh;
            internal readonly Tile[] tiles;
            internal readonly MeshRenderer renderer;
            internal readonly bool wasEnabled;
            internal bool retired;

            internal Region(TerrainChunk terrainChunk, TerrainGrid terrainGrid)
            {
                meshFilter = terrainChunk.SurfaceFilter;
                renderer = meshFilter.GetComponent<MeshRenderer>();
                wasEnabled = renderer.enabled;
                material = renderer.sharedMaterial;
                originalMesh = meshFilter.sharedMesh;
                this.terrainGrid = terrainGrid;
                tiles = new Tile[terrainGrid.tileGeometries.Length];
            }

            private int built;

            internal bool Prepare()
            {
                int end = Mathf.Min(built + 48, tiles.Length);
                for (; built < end; built++)
                {
                    Tile p = tiles[built] = new Tile(this, built);
                    p.display.Attach(this);
                    terrainGrid.tileGeometries[built].Upload(p.display.mesh);
                }
                if (built < tiles.Length) return false;
                renderer.enabled = false;
                foreach (Tile p in tiles) p.display.Show(wasEnabled);
                return true;
            }
        }

        private sealed class Tile
        {
            internal readonly Region region;
            internal readonly int key;
            internal readonly Rect bounds;
            internal int desired, ring;
            internal float distance, nextBlend;
            internal bool working, fading;
            internal readonly Display display = new();
            internal TerrainTileMesh current, ready;
            internal int Level => current?.level ?? 0;
            internal readonly Tile[] neighbours = new Tile[4];
            internal uint shared;
            internal int target;
            internal int limit;
            internal TerrainTileMesh TransitionMesh => target > Level ? ready : current;
            internal TerrainTileMesh Visible => fading ? TransitionMesh : current;

            internal int VisibleLevel => Visible?.level ?? 0;

            // Upgrades already display their final topology. Downgrades still
            // need to reserve compatibility with their upcoming lower level.
            private int MinimumLevel => fading ? target : Level;
            internal uint BuildMask => target == 1 ? region.terrainGrid.borders[key] : shared;

            // A peer may finish a downgrade while this tile is still fading.
            // Check both ends of its transition before exposing the next level.
            internal bool CanSwitch()
            {
                foreach (Tile neighbour in neighbours)
                {
                    if (neighbour == null) continue;
                    if (target > neighbour.MinimumLevel + 1 || target < neighbour.VisibleLevel - 1)
                        return false;
                }

                return true;
            }

            internal Tile(Region region, int key)
            {
                this.region = region;
                this.key = key;
                bounds = region.terrainGrid.Bounds(key);
            }

            internal int Cost(int depth) => depth == 0 ? 0 : (region.terrainGrid.tileGeometries[key].ordinaryCount / 3) << (2 * depth);
        }

        private sealed class Display
        {
            private readonly GameObject obj = new("Terrain tile");
            internal readonly Mesh mesh = new() { name = "Terrain tile" };
            private readonly MeshRenderer renderer;
            private readonly List<Vector3> coarse = new(), coarseNormals = new();
            private readonly List<Vector3> points = new(), normals = new();
            private float start, duration;
            private bool upgrading;
            private TerrainTileMesh terrainTileMesh;

            internal Display()
            {
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                mesh.MarkDynamic();
                renderer = obj.AddComponent<MeshRenderer>();
            }

            internal void Attach(Region region)
            {
                obj.transform.SetParent(region.meshFilter.transform, false);
                obj.layer = region.meshFilter.gameObject.layer;
                renderer.sharedMaterial = region.material;
                renderer.enabled = false;
            }

            internal void Begin(Tile tile, TerrainTileMesh transitionMesh)
            {
                upgrading = tile.target > tile.Level;
                terrainTileMesh = transitionMesh;
                terrainTileMesh.CoarseShape(coarse, coarseNormals);
                if (upgrading)
                    terrainTileMesh.Upload(mesh);

                start = Time.unscaledTime;
                duration = tile.distance < 12 ? BlendTime : BlendTime * 0.6f;
            }

            internal bool Animate(Tile tile)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - start) / duration);
                // Throttle intermediate updates, especially on high-refresh displays.
                float interval = duration / (tile.distance < 12 ? 5 : 2);
                tile.nextBlend = Mathf.Min(start + duration, Time.unscaledTime + interval);
                if (t >= 1 && !upgrading)
                {
                    ((TileGeometry)tile.ready ?? tile.region.terrainGrid.tileGeometries[tile.key]).Upload(mesh);

                    return true;
                }

                float weight = Mathf.SmoothStep(0, 1, upgrading ? t : 1 - t);
                points.Clear();
                normals.Clear();
                for (int i = 0; i < coarse.Count; i++)
                {
                    points.Add(Vector3.LerpUnclamped(coarse[i], terrainTileMesh.positions[i], weight));
                    normals.Add(Vector3.LerpUnclamped(coarseNormals[i], terrainTileMesh.normals[i], weight));
                }

                mesh.SetVertices(points);
                mesh.SetNormals(normals);

                return t >= 1;
            }

            internal void EndBlend() => terrainTileMesh = null;

            internal void Show(bool enabled) => renderer.enabled = enabled;

            internal void Destroy()
            {
                if (renderer) 
                    renderer.enabled = false;
                
                Object.Destroy(mesh);
                if (obj)
                    Object.Destroy(obj);
            }
        }

        internal TerrainRefinementStream(TerrainRefinement settings, int size, float water, int seed)
        {
            this.settings = settings;
            this.size = size;
            this.water = water;
            phase = new Vector2(seed & 1023, (seed >> 10) & 1023) + new Vector2(61.7f, 193.1f);
        }

        private static float Distance(Rect r, Vector2 p)
        {
            float x = p.x - Mathf.Clamp(p.x, r.xMin, r.xMax);
            float z = p.y - Mathf.Clamp(p.y, r.yMin, r.yMax);

            return Mathf.Sqrt(x * x + z * z);
        }

        internal void Tick(Vector2 viewer, List<TerrainChunk> visibleChunks)
        {
            Uploads = 0;
            bool retired = RetireDistantRegions(viewer);
            if (preparing != null || retired || (viewer - lastPosition).sqrMagnitude >= 0.75f * 0.75f ||
                Time.unscaledTime >= nextPlan)
            {
                bool activated = ActivateNextRegion(viewer, visibleChunks);
                DiscardStaleLayouts(viewer);
                if (retired || activated)
                    Connect();

                Plan(viewer);
                lastPosition = viewer;
                nextPlan = Time.unscaledTime + 0.12f;
            }

            int budget = Mathf.Clamp(settings.uploadsPerFrame, 1, 8);
            AdvanceBlends(budget);
            StartTransitions(budget);
            CommitSeams();
        }

        private bool RetireDistantRegions(Vector2 viewer)
        {
            expiredChunks.Clear();
            foreach (KeyValuePair<TerrainChunk, Region> chunkRegion in regions)
            {
                TerrainChunk terrainChunk = chunkRegion.Key;
                Region region = chunkRegion.Value;
                if (!terrainChunk.CanRefine || region.meshFilter.sharedMesh != region.originalMesh)
                {
                    // A sudden base LOD replacement cannot wait for workers. Return
                    // the whole connected set to its intact original meshes together.
                    if (TouchesFineNeighbour(region))
                    {
                        expiredChunks.Clear();
                        expiredChunks.AddRange(regions.Keys);
                        break;
                    }

                    expiredChunks.Add(terrainChunk);
                }
                else if (Distance(new Rect(region.terrainGrid.origin, Vector2.one * size), viewer) > Reach + 12 &&
                         !TouchesFineNeighbour(region))
                    expiredChunks.Add(terrainChunk);
            }

            foreach (TerrainChunk chunk in expiredChunks)
                Retire(chunk);

            return expiredChunks.Count != 0;
        }

        private Region preparing;
        private TerrainChunk preparingChunk;

        private void CancelPreparation()
        {
            if (preparing == null) 
                return;
            
            foreach (Tile tile in preparing.tiles) 
                tile?.display.Destroy();
            
            preparing = null;
            preparingChunk = null;
        }

        private bool ActivateNextRegion(Vector2 viewer, List<TerrainChunk> visibleChunks)
        {
            if (preparing != null)
            {
                if (!preparingChunk.CanRefine || preparing.meshFilter.sharedMesh != preparing.originalMesh ||
                    Distance(new Rect(preparing.terrainGrid.origin, Vector2.one * size), viewer) > Reach)
                    CancelPreparation();
                else
                {
                    if (!preparing.Prepare()) return false;
                    regions.Add(preparingChunk, preparing);
                    preparing = null;
                    preparingChunk = null;
                    return true;
                }
            }

            foreach (TerrainChunk chunk in visibleChunks)
            {
                if (!chunk.CanRefine || regions.ContainsKey(chunk))
                    continue;

                if (Distance(new Rect((Vector2)chunk.coordinates * size, Vector2.one * size), viewer) >
                    Reach) continue;

                if (!chunk.TakeInitialTiles(out TerrainGrid terrainGrid) && !prepared.Remove(chunk, out terrainGrid))
                {
                    if (loading.Count < 2 && loading.Add(chunk))
                        chunk.RequestTiles(result =>
                        {
                            loading.Remove(chunk);
                            if (disposed)
                                return;

                            if (result is Exception error)
                                Debug.LogException(error);
                            else if (chunk.CanRefine)
                                prepared[chunk] = (TerrainGrid)result;
                            nextPlan = 0;
                        });
                    continue;
                }

                preparingChunk = chunk;
                preparing = new Region(chunk, terrainGrid);
                return false;
            }

            return false;
        }

        private void DiscardStaleLayouts(Vector2 viewer)
        {
            expiredChunks.Clear();
            foreach (KeyValuePair<TerrainChunk, TerrainGrid> pair in prepared)
                if (!pair.Key.CanRefine || Distance(new Rect(pair.Value.origin, Vector2.one * size), viewer) > Reach)
                    expiredChunks.Add(pair.Key);

            foreach (TerrainChunk terrainChunk in expiredChunks)
                prepared.Remove(terrainChunk);
        }

        private void AdvanceBlends(int budget)
        {
            int count = blending.Count;
            while (Uploads < budget && count-- > 0)
            {
                Tile tile = blending.Dequeue();
                if (tile.region.retired)
                    continue;

                if (Time.unscaledTime < tile.nextBlend)
                    blending.Enqueue(tile);
                else
                    Animate(tile);
            }
        }

        private void StartTransitions(int budget)
        {
            // Start close upgrades first. If capacity is tight we can still retire
            // distant tiles without blocking on the next worker result.
            for (int i = changes.Count - 1; i >= 0; i--)
            {
                Tile tile = changes[i];
                if (tile.region.retired || tile.fading || tile.desired == tile.Level)
                {
                    changes.RemoveAt(i);

                    continue;
                }

                if (tile.working)
                    continue;

                if (tile.target > 0 && tile.ready == null)
                {
                    if (jobs < MaxJobs) Request(tile);
                    if (tile.ready == null)
                        continue;
                }

                if (Uploads >= budget || blending.Count >= budget * 5 || !tile.CanSwitch())
                    continue;

                // A downgrade to the base grid has no ready mesh. Blend the current mesh out.
                TerrainTileMesh transitionMesh = tile.TransitionMesh;
                if (transitionMesh == null)
                    continue;

                int extra = Mathf.Max(0, tile.Cost(tile.target) - tile.Cost(tile.Level));
                if (extra > 0 && (reserved + extra > settings.triangleBudget ||
                                  (tile.Level == 0 && Active >= MaxTiles))) continue;
                if (tile.Level == 0) Active++;

                tile.fading = true;
                tile.display.Begin(tile, transitionMesh);
                reserved += extra;
                Animate(tile);
                changes.RemoveAt(i);
            }
        }

        private void CommitSeams()
        {
            // All visible levels are now final for this frame. Commit both sides
            // of each changed seam before rendering, even with one upload per tick.
            foreach (Region region in regions.Values)
            {
                foreach (Tile tile in region.tiles)
                {
                    if (tile.Visible == null) continue;
                    TerrainTileMesh data = tile.Visible;
                    uint mask = 0;
                    for (int side = 0; side < 4; side++)
                        if ((tile.neighbours[side]?.VisibleLevel ?? 0) >= data.level)
                            mask |= TerrainGrid.Side(side);
                    mask &= tile.shared;
                    if (mask != data.stitched)
                    {
                        data.Stitch(mask);
                        tile.display.mesh.SetTriangles(data.indices, 0, false);
                    }
                }
            }
        }

        private static bool TouchesFineNeighbour(Region region)
        {
            foreach (Tile tile in region.tiles)
            {
                foreach (Tile peer in tile.neighbours)
                    if (peer != null && peer.region != region && peer.VisibleLevel > 1)
                        return true;
            }

            return false;
        }

        private void Connect()
        {
            origins.Clear();
            foreach (Region region in regions.Values)
                foreach (Tile tile in region.tiles)
                {
                    // Permanent geometry has no splittable edges or LOD state.
                    if (region.terrainGrid.tileGeometries[tile.key].ordinaryCount == 0) continue;

                    Array.Clear(tile.neighbours, 0, 4);
                    tile.shared = 0;
                    tile.limit = 4;
                    origins.Add(Vector2Int.RoundToInt(tile.bounds.min), tile);
                }

            // East and north use the actual bounds, including short remainder strips.
            foreach (Tile tile in origins.Values)
            {
                Vector2Int max = Vector2Int.RoundToInt(tile.bounds.max);
                Vector2Int min = Vector2Int.RoundToInt(tile.bounds.min);
                Link(tile, TerrainGrid.East, new Vector2Int(max.x, min.y));
                Link(tile, TerrainGrid.North, new Vector2Int(min.x, max.y));
            }

            foreach (Tile tile in origins.Values)
                for (int side = 0; side < 4; side++)
                {
                    if (tile.neighbours[side] == null && (tile.region.terrainGrid.borders[tile.key] & TerrainGrid.Side(side)) != 0)
                        tile.limit = 1;
                }

            void Link(Tile a, int side, Vector2Int position)
            {
                if (!origins.TryGetValue(position, out Tile b))
                    return;

                int other = side ^ 1;
                a.neighbours[side] = b;
                b.neighbours[other] = a;
                uint common = (a.region.terrainGrid.borders[a.key] >> (8 * side)) &
                              (b.region.terrainGrid.borders[b.key] >> (8 * other)) & 255u;
                a.shared |= common << (8 * side);
                b.shared |= common << (8 * other);
            }
        }

        private float Reach => settings.Reach;

        private void Plan(Vector2 viewer)
        {
            tileCandidates.Clear();
            changes.Clear();
            Vector2 movement = viewer - lastPosition;
            Vector2 ahead = movement.sqrMagnitude < 100 ? viewer + movement.normalized * settings.lookAhead : viewer;
            foreach (Region region in regions.Values)
                foreach (Tile tile in region.tiles)
                {
                    if (region.terrainGrid.tileGeometries[tile.key].ordinaryCount == 0) continue;

                    tile.desired = 0;
                    tile.distance = Distance(tile.bounds, viewer);
                    float distance = Mathf.Min(tile.distance, Distance(tile.bounds, ahead));
                    int ring = 0;
                    for (int depth = 4; depth > 0; depth--)
                        if (distance <= settings.Radius(depth) + (tile.ring >= depth ? settings.hysteresis : 0))
                        {
                            ring = depth;
                            break;
                        }

                    tile.ring = ring;
                    if (ring == 0)
                        continue;

                    tileCandidates.Add(tile);
                }

            tileCandidates.Sort((a, b) => a.distance.CompareTo(b.distance));
            int remaining = settings.triangleBudget, slots = MaxTiles;
            foreach (Tile tile in tileCandidates)
                for (int depth = Mathf.Min(tile.ring, tile.limit); depth > tile.desired; depth--)
                {
                    promotions.Clear();
                    int cost = remaining, capacity = slots;
                    if (Promote(tile, depth)) 
                        break;
                    
                    remaining = cost;
                    slots = capacity;
                    for (int i = promotions.Count - 1; i >= 0; i--)
                        promotions[i].tile.desired = promotions[i].previous;
                }

            bool Promote(Tile tile, int depth)
            {
                if (tile == null || depth <= tile.desired) 
                    return true;
                
                if (depth > tile.limit) 
                    return false;
                
                remaining -= tile.Cost(depth) - tile.Cost(tile.desired);
                if (tile.desired == 0)
                    slots--;
                
                if (remaining < 0 || slots < 0) 
                    return false;
                
                promotions.Add((tile, tile.desired));
                tile.desired = depth;
                foreach (Tile peer in tile.neighbours)
                    if (!Promote(peer, depth - 1))
                        return false;
                
                return true;
            }

            foreach (Region region in regions.Values)
                foreach (Tile tile in region.tiles)
                {
                    if (tile.fading)
                        continue;

                    tile.target = tile.Level + Math.Sign(tile.desired - tile.Level);
                    if (tile.ready != null &&
                        (tile.ready.level != tile.target || tile.ready.compatible != tile.BuildMask))
                    {
                        Recycle(tile.ready);
                        tile.ready = null;
                    }

                    if (tile.desired != tile.Level)
                        changes.Add(tile);
                }

            changes.Sort((a, b) => Priority(b).CompareTo(Priority(a)));

            static float Priority(Tile tile)
            {
                // Free expensive levels first and admit the support ring before
                // peripheral removals. A blocked fine tile waits for these peers.
                if (tile.desired < tile.Level)
                    return tile.Level >= 3 ? -tile.Level : 24 + 10f / (1 + tile.distance);
                
                return tile.distance;
            }
        }

        private void Request(Tile tile)
        {
            for (int i = cache.Count - 1; i >= 0; i--)
            {
                (Tile tile, TerrainTileMesh data) hit = cache[i];
                if (hit.tile != tile || hit.data.level != tile.target || hit.data.compatible != tile.BuildMask)
                    continue;

                tile.ready = hit.data;
                cache.RemoveAt(i);

                return;
            }

            jobs++;
            tile.working = true;
            int depth = tile.target;
            uint mask = tile.BuildMask;
            float relief = settings.relief;
            TerrainTileMesh terrainTileMesh = buffers.Count > 0 ? buffers.Pop() : new TerrainTileMesh();
            ThreadedDataRequester.RequestNearby(() =>
            {
                try
                {
                    MeshGenerator.MeshGenerator.GenerateTile(terrainTileMesh, tile.region.terrainGrid, tile.key,
                        depth, relief, phase, water, mask);
                }
                catch (Exception e)
                {
                    return e;
                }

                return null;
            }, error =>
            {
                jobs--;
                tile.working = false;
                if (error is Exception e)
                    Debug.LogException(e);

                if (disposed)
                    return;

                if (error != null || tile.region.retired || tile.target != depth || tile.BuildMask != mask)
                    Recycle(terrainTileMesh);
                else
                    tile.ready = terrainTileMesh;
            });
        }

        private void Animate(Tile tile)
        {
            Uploads++;
            if (!tile.display.Animate(tile))
            {
                blending.Enqueue(tile);

                return;
            }

            reserved -= Mathf.Max(0, tile.Cost(tile.Level) - tile.Cost(tile.target));
            if (tile.target != tile.desired) nextPlan = 0;
            if (tile.current != null)
            {
                if (cache.Count == 16)
                {
                    Recycle(cache[0].data);
                    cache.RemoveAt(0);
                }

                cache.Add((tile, tile.current));
            }

            tile.current = tile.ready;
            tile.ready = null;
            tile.fading = false;
            tile.display.EndBlend();
            if (tile.current == null) Active--;
        }

        private void Recycle(TerrainTileMesh data)
        {
            if (data != null && buffers.Count < 24) buffers.Push(data);
        }

        private void Retire(TerrainChunk terrainChunk)
        {
            Region region = regions[terrainChunk];
            region.retired = true;
            if (region.renderer)
                region.renderer.enabled = region.wasEnabled;

            foreach (Tile tile in region.tiles)
            {
                reserved -= tile.Cost(tile.VisibleLevel);
                if (tile.VisibleLevel > 0) Active--;
                tile.display.Destroy();

                Recycle(tile.current);
                Recycle(tile.ready);
            }

            for (int i = cache.Count - 1; i >= 0; i--)
            {
                if (cache[i].tile.region != region)
                    continue;

                Recycle(cache[i].data);
                cache.RemoveAt(i);
            }

            regions.Remove(terrainChunk);
        }

        public void Dispose()
        {
            disposed = true;
            expiredChunks.Clear();
            expiredChunks.AddRange(regions.Keys);
            foreach (TerrainChunk terrainChunk in expiredChunks)
                Retire(terrainChunk);

            CancelPreparation();
        }
    }
}