using System.Collections.Generic;
using Generators.ObjectGenerator;
using Managers.Chunks;
using Settings.Biome;
using Settings.Prefabs;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;
using Random = System.Random;

namespace Generators.Nature
{
    public sealed class StumpSpawner : INatureObjectSpawner
    {
        private readonly IReadOnlyList<GameObject> placed;

        public StumpSpawner(IReadOnlyList<GameObject> placed) => this.placed = placed;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            TerrainSpawnData terrainSpawnData = context.terrainSpawnData;
            Vector2Int coord = terrainSpawnData.chunkCoordinates;
            Random rng = new (seed ^ (coord.x * 73856093) ^ (coord.y * 19349663));
            float meshWorldSize = terrainSpawnData.meshSettings.meshWorldSize;
            Vector3 origin = new(coord.x * meshWorldSize, 0, coord.y * meshWorldSize);
            
            foreach (Vector3? sample in distribution.GeneratePositions(terrainSpawnData, seed, spacing * 1.65f))
            {
                yield return SpawnStep.Checkpoint;
                
                if (!sample.HasValue) 
                    continue;
                
                Vector3 local = sample.Value;
                if (!context.biomeProvider.GetBiomeAtWorld(local, terrainSpawnData.meshSettings.meshScale, out BiomeData biomeData)
                    || biomeData.isWater || biomeData.stumps == null || biomeData.stumps.Length == 0) 
                    continue;
                
                SpawnablePrefab stump = biomeData.stumps[rng.Next(biomeData.stumps.Length)];
                if (stump == null || !stump.prefab || rng.NextDouble() >= stump.density) 
                    continue
                        ;
                (float rim, float foot) cliff = terrainSpawnData.heightMap.CliffInfluence(local);
                if (cliff.rim > 0.35f || cliff.foot > 0.5f)
                    continue;
                
                Vector3 normal = TerrainSampler.SampleNormalContinuous(terrainSpawnData, local);
                if (normal.y < 0.91f) 
                    continue;

                Vector3 position = origin + local;
                position.y = TerrainSampler.SampleHeightContinuous(terrainSpawnData, local) + stump.yOffset;
                float scale = Mathf.Lerp(stump.scaleMin, stump.scaleMax, (float)rng.NextDouble());
                
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, normal)
                                      * Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0);
                if (Occupied(position, scale, terrainSpawnData.placementBlockers)) 
                    continue;
                
                GameObject instance = context.objectPoolManager.Spawn(stump.prefab, position, rotation, context.parent);
                instance.transform.localScale = Vector3.one * scale;
                emit(instance);
                
                yield return SpawnStep.Activated;
            }
        }

        private bool Occupied(Vector3 position, float scale, List<Vector3> placementBlockers)
        {
            float clearance = 0.64f + 0.48f * scale;
            foreach (Vector3 root in placementBlockers)
            {
                Vector3 offset = root - position;
                
                if (offset.x * offset.x + offset.z * offset.z < clearance * clearance) 
                    return true;
            }

            float gap = 1.35f + 0.65f * scale;
            foreach (GameObject gameObject in placed)
            {
                if (!gameObject) 
                    continue;
                
                Vector3 delta = gameObject.transform.position - position;
                if (delta.x * delta.x + delta.z * delta.z < gap * gap) 
                    return true;
            }

            return false;
        }
    }
}