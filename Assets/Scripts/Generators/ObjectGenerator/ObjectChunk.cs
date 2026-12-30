using Managers.Chunks;
using Generators.Nature;
using Managers.Objects;
using WorldGeneration;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;
using System.Collections.Generic;
using UnityEngine;

namespace Generators.ObjectGenerator
{
    public class ObjectChunk
    {
        private readonly ObjectSpawnContext objectSpawnContext;
        private readonly List<INatureObjectSpawner> spawners = new();
        private readonly List<GameObject> spawnedObjects = new();
        private readonly System.Random random = new(WorldContextSettings.Seed);
        private readonly IObjectDistributionStrategy distributionStrategy = new PoissonDiskDistribution();

        public ObjectChunk(TerrainSpawnData terrainSpawnData, Transform parent, IBiomeProvider biomeProvider, 
            ObjectPoolManager objectPoolManager)
        {
            objectSpawnContext = new ObjectSpawnContext(terrainSpawnData, parent, biomeProvider, objectPoolManager);
            spawners.Add(new TreeSpawner());
            spawners.Add(new RockSpawner());
            spawners.Add(new TalusSpawner());
            spawners.Add(new StumpSpawner(spawnedObjects));
            spawners.Add(new MossyLogSpawner(spawnedObjects));
            spawners.Add(new MoonstarSpawner(spawnedObjects));
            spawners.Add(new RuinSpawner(spawnedObjects));
            spawners.Add(new GroundMistSpawner());
        }

        public IEnumerable<SpawnStep> Spawn()
        {
            foreach (var spawner in spawners)
            {
                int seed = spawner.UsesChunkSeed ? random.Next() : 0;
                foreach (var step in spawner.Spawn(objectSpawnContext, distributionStrategy, seed, spawnedObjects.Add))
                    yield return step;
            }
        }

        public bool Despawn(int limit = int.MaxValue)
        {
            while (spawnedObjects.Count > 0 && limit-- > 0)
            {
                int last = spawnedObjects.Count - 1;
                GameObject gameObject = spawnedObjects[last];
                spawnedObjects.RemoveAt(last);
                if (!gameObject)
                    continue;

                PooledObject pooled = gameObject.GetComponent<PooledObject>();
                if (pooled && pooled.Prefab)
                    objectSpawnContext.objectPoolManager.Despawn(gameObject, pooled.Prefab);
                else
                    Object.Destroy(gameObject);
            }
            
            return spawnedObjects.Count == 0;
        }
    }
}
