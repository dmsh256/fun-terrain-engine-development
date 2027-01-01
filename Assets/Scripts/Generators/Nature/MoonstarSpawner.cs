using System.Collections.Generic;
using Generators.ObjectGenerator;
using Managers.Chunks;
using Settings.Biome;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;
using Random = System.Random;

namespace Generators.Nature
{
    public sealed class MoonstarSpawner : INatureObjectSpawner
    {
        private readonly IReadOnlyList<GameObject> placed;
        public MoonstarSpawner(IReadOnlyList<GameObject> placed) => this.placed = placed;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            TerrainSpawnData terrainSpawnData = context.terrainSpawnData;
            Vector2Int chunkCoordinates = terrainSpawnData.chunkCoordinates;
            float meshWorldSize = terrainSpawnData.meshSettings.meshWorldSize;
            Vector3 origin = new (chunkCoordinates.x * meshWorldSize, 0, chunkCoordinates.y * meshWorldSize);
            Random rng = new (seed ^ (chunkCoordinates.x * 73856093) ^ (chunkCoordinates.y * 19349663));
            // One chance per quadrant, with margins so neighboring chunks don't form clusters.
            for (int i = 0; i < 4; i++)
            {
                yield return SpawnStep.Checkpoint;
                
                Vector3 localCoordinates = new Vector3(i % 2 + .14f + .72f * (float)rng.NextDouble(), 0,
                    i / 2 + .14f + .72f * (float)rng.NextDouble()) * (meshWorldSize * .5f);
                if (!context.biomeProvider.GetBiomeAtWorld(localCoordinates, terrainSpawnData.meshSettings.meshScale, out BiomeData biome)
                    || biome.isWater || !biome.moonstar) 
                    continue;
                
                (float rim, float foot) cliff = terrainSpawnData.surface.CliffInfluence(localCoordinates);
                if (cliff.rim > .35f || cliff.foot > .5f) 
                    continue;
                
                Vector3 normal = TerrainSampler.SampleNormalContinuous(terrainSpawnData, localCoordinates);
                if (normal.y < .91f)
                    continue;
                
                Vector3 pos = origin + localCoordinates;
                pos.y = TerrainSampler.SampleHeightContinuous(terrainSpawnData, localCoordinates) - .025f;
                if (Occupied(pos, terrainSpawnData.placementBlockers)) 
                    continue;
                
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0);
                GameObject flower = context.objectPoolManager.Spawn(biome.moonstar, pos, rotation, context.parent);
                flower.transform.localScale = Vector3.one * (.9f + .3f * (float)rng.NextDouble());
                emit(flower);
                
                yield return SpawnStep.Activated;
            }
        }

        private bool Occupied(Vector3 pos, List<Vector3> blockers)
        {
            foreach (Vector3 root in blockers)
                if ((pos - root).sqrMagnitude < 1.44f)
                    return true;
            
            foreach (GameObject item in placed)
                if (item && (pos - item.transform.position).sqrMagnitude < 9f)
                    return true;
            
            return false;
        }
    }
}