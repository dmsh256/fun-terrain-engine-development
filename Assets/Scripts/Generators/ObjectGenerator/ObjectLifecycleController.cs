using System.Collections.Generic;
using Generators.BiomeMap;
using Generators.Grass;
using Managers.Chunks;
using Managers.Grass;
using Managers.Objects;
using Settings;
using UnityEngine;
using WorldGeneration.Biomes;

namespace Generators.ObjectGenerator
{
    public class ObjectLifecycleController : MonoBehaviour
    {
        [SerializeField]
        private int chunkLoadRadius = 1;
        
        private MeshSettings meshSettings;
        private WorldSettings worldSettings;
        
        private ObjectChunkManager objectManager;
        private GrassChunkManager grassManager;
        private ChunkSpawnScheduler chunkSpawnScheduler;
        
        [SerializeField]
        private GrassIndirectRenderer grassRenderer;
        
        [SerializeField] 
        private int maxChunkSpawnsPerFrame = 1;
        [SerializeField] 
        private int maxObjectsPerFrame = 10;
        [SerializeField, Min(0.1f)]
        private float spawnBudgetMilliseconds = 2f;
        
        [Header("Fallback only, optional")]
        [SerializeField]
        public Mesh grassMesh;
        public Material grassMaterial;
        
        private readonly List<Vector2Int> toRemove = new();
        private Vector2Int currentChunkCoord;
        
        public void Init(MeshSettings meshSettings, WorldSettings worldSettings)
        {
            this.meshSettings = meshSettings;
            this.worldSettings = worldSettings;
            
            if (!grassRenderer)
                grassRenderer = GetComponent<GrassIndirectRenderer>();
            if (!grassRenderer)
                grassRenderer = gameObject.AddComponent<GrassIndirectRenderer>();
            
            chunkSpawnScheduler = new ChunkSpawnScheduler(maxChunkSpawnsPerFrame, maxObjectsPerFrame, spawnBudgetMilliseconds, SpawnFromScheduler);
            objectManager = new ObjectChunkManager(transform, new ObjectPoolManager(transform));
            grassManager = new GrassChunkManager(grassRenderer, grassMesh, grassMaterial);
        }
        
        private void Update()
        {
            // Retire old instances before reusing their coordinates or spending the spawn budget.
            if (objectManager != null && objectManager.ProcessUnloading())
                return;
            chunkSpawnScheduler?.Update();
        }
        
        public void SetCurrentChunk(Vector2Int chunkCoord)
        {
            currentChunkCoord = chunkCoord;
        }
        
        public void OnTerrainChunkVisibilityChanged(TerrainChunk terrainChunk, bool visible)
        {
            Vector2Int terrainChunkCoordinates = terrainChunk.coordinates;
            grassManager.SetVisibility(terrainChunkCoordinates, visible);
            if (!visible)
                return;

            Vector2Int chunkCoord = new(terrainChunkCoordinates.x, terrainChunkCoordinates.y);
            if (!IsWithinRadius(chunkCoord, currentChunkCoord))
                return;

            if (objectManager.IsSpawned(terrainChunkCoordinates) || chunkSpawnScheduler.IsQueued(terrainChunkCoordinates))
                return;

            chunkSpawnScheduler.Enqueue(terrainChunk);
        }

        public void UpdateLoadedChunks(Vector2Int currentChunkCoordinates, List<TerrainChunk> visibleChunks)
        {
            toRemove.Clear();
            foreach (var coord in objectManager.SpawnedCoords)
            {
                if (!IsWithinRadius(coord, currentChunkCoordinates))
                    toRemove.Add(coord);
            }

            foreach (Vector2Int coord in toRemove)
            {
                chunkSpawnScheduler.CancelActive(coord);
                grassManager.Remove(coord);
                objectManager.Remove(coord);
            }

            foreach (TerrainChunk terrainChunk in visibleChunks)
            {
                Vector2Int coord = terrainChunk.coordinates;
                Vector2Int chunkCoord = new(coord.x, coord.y);
                if (!IsWithinRadius(chunkCoord, currentChunkCoordinates))
                    continue;

                if (objectManager.IsSpawned(coord) || chunkSpawnScheduler.IsQueued(coord))
                    continue;

                chunkSpawnScheduler.Enqueue(terrainChunk);
            }
        }
        
        private bool IsWithinRadius(Vector2Int sampleChunkCoordinates, Vector2Int currentChunksCoordinates)
        {
            return Mathf.Abs(sampleChunkCoordinates.x - currentChunksCoordinates.x) <= chunkLoadRadius &&
                   Mathf.Abs(sampleChunkCoordinates.y - currentChunksCoordinates.y) <= chunkLoadRadius;
        }

        private IEnumerator<SpawnStep> SpawnFromScheduler(TerrainChunk terrainChunk)
        {
            Vector2Int chunkCoordinates = terrainChunk.coordinates;
            if (!terrainChunk.IsVisible() || !IsWithinRadius(chunkCoordinates, currentChunkCoord) ||
                objectManager.IsSpawned(chunkCoordinates))
                yield break;

            TerrainSpawnData terrainSpawnData = new(
                new Vector2Int(chunkCoordinates.x, chunkCoordinates.y),
                meshSettings,
                terrainChunk.terrainContextMap.heightMap,
                terrainChunk.terrainLayerMask);

            IBiomeProvider biomeProvider = new LocalBiomeMapProvider(terrainChunk.terrainContextMap.biomeDensityMap,
                worldSettings.biomes);
            
            // Register before yielding so unloading also finds partially populated chunks.
            ObjectChunk objects = objectManager.Create(terrainSpawnData, biomeProvider);
            foreach (var step in grassManager.Spawn(terrainChunk, terrainSpawnData, biomeProvider))
                yield return step;
            foreach (var step in objects.Spawn())
                yield return step;

            terrainChunk.ObjectsSpawned();
        }
        
        private void OnDisable()
        {
            CleanupAllChunks();
        }

        private void OnDestroy()
        {
            CleanupAllChunks();
        }

        private void CleanupAllChunks()
        {
            chunkSpawnScheduler?.Clear();
            grassManager?.Clear();
            objectManager?.Clear();
        }
    }
}
