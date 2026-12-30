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
    public sealed class GroundMistSpawner : INatureObjectSpawner
    {
        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            TerrainSpawnData terrainSpawnData = context.terrainSpawnData;
            Vector2Int chunkCoordinates = terrainSpawnData.chunkCoordinates;
            float meshWorldSize = terrainSpawnData.meshSettings.meshWorldSize;
            Vector3 origin = new (chunkCoordinates.x * meshWorldSize, 0, chunkCoordinates.y * meshWorldSize);
            Random random = new (seed ^ chunkCoordinates.x * 73856093 ^ chunkCoordinates.y * 19349663);
            for (int i = 0; i < 36; i++)
            {
                yield return SpawnStep.Checkpoint;
                
                Vector3 p = new Vector3(i % 6 + .5f, 0, i / 6 + .5f) * (meshWorldSize / 6);
                p += new Vector3((float)random.NextDouble() - .5f, 0, (float)random.NextDouble() - .5f) * 8;
                if (!context.biomeProvider.GetBiomeAtWorld(p, terrainSpawnData.meshSettings.meshScale, out BiomeData biome)
                    || biome.isWater || !biome.groundMist) continue;
                
                Vector3 normal = TerrainSampler.SampleNormalContinuous(terrainSpawnData, p);
                if (normal.y < .973f) 
                    continue;
                
                float height = TerrainSampler.SampleHeightContinuous(terrainSpawnData, p);
                float basin = 0;
                for (int j = 0; j < 4; j++)
                {
                    Vector3 offset = (j < 2 ? Vector3.right : Vector3.forward) * (j % 2 == 0 ? 7 : -7);
                    basin += TerrainSampler.SampleHeightContinuous(terrainSpawnData, p + offset) - height;
                }

                if (basin < .15f) 
                    continue;
                
                Place(context, biome.groundMist, origin + p + Vector3.up * height, normal,
                    Mathf.Lerp(16, 29, (float)random.NextDouble()), emit);
                
                yield return SpawnStep.Activated;
            }
        }

        internal static void Place(ObjectSpawnContext context, GameObject prefab, Vector3 pos, Vector3 normal,
            float width, System.Action<GameObject> emit)
        {
            GameObject patch = context.objectPoolManager.Spawn(prefab, pos + Vector3.up * .42f,
                Quaternion.FromToRotation(Vector3.up, normal), context.parent);
            patch.transform.localScale = new Vector3(width, 3.1f, width * .83f);
            emit(patch);
        }
    }
}