using System.Collections.Generic;
using Generators.ObjectGenerator;
using UnityEngine;
using WorldGeneration.Biomes;

namespace Managers.Objects
{
    public class ObjectChunkManager
    {
        private readonly Dictionary<Vector2Int, ObjectChunk> objectChunks = new();
        private readonly Queue<ObjectChunk> unloading = new();
        private readonly Transform parentTransform;
        private readonly ObjectPoolManager objectPoolManager;

        public ObjectChunkManager(Transform parentTransform, ObjectPoolManager objectPoolManager)
        {
            this.parentTransform = parentTransform;
            this.objectPoolManager = objectPoolManager;
        }

        public bool IsSpawned(Vector2Int coord)
        {
            return objectChunks.ContainsKey(coord);
        }

        public ObjectChunk Create(TerrainSpawnData terrainSpawnData, IBiomeProvider biomeProvider)
        {
            ObjectChunk objectChunk = new(terrainSpawnData, parentTransform, biomeProvider, objectPoolManager);
            objectChunks.Add(terrainSpawnData.chunkCoordinates, objectChunk);
            return objectChunk;
        }
        
        public Dictionary<Vector2Int, ObjectChunk>.KeyCollection SpawnedCoords => objectChunks.Keys;

        public void Remove(Vector2Int coord)
        {
            if (!objectChunks.TryGetValue(coord, out ObjectChunk objectChunk))
                return;

            unloading.Enqueue(objectChunk);
            objectChunks.Remove(coord);
        }

        public bool ProcessUnloading()
        {
            if (unloading.Count == 0)
                return false;

            if (unloading.Peek().Despawn(32))
                unloading.Dequeue();
            return true;
        }

        public void Clear()
        {
            while (unloading.Count > 0)
                unloading.Dequeue().Despawn();

            foreach (ObjectChunk objectChunk in objectChunks.Values)
                objectChunk.Despawn();

            objectChunks.Clear();
        }
    }
}
