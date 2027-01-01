using Managers.Chunks;
using System.Collections.Generic;
using Generators.Cliffs;
using Generators.MeshGenerator;
using Generators.ObjectGenerator;
using Settings.Biome;
using Settings.Prefabs;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;

namespace Generators.Nature
{
    public sealed class TalusSpawner : INatureObjectSpawner
    {
        public bool UsesChunkSeed => false;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext objectSpawnContext,
            IObjectDistributionStrategy objectDistributionStrategy, int seed, System.Action<GameObject> emit,
            float spacing = 6f) => SpawnTalus(objectSpawnContext, emit);

        private static IEnumerable<SpawnStep> SpawnTalus(ObjectSpawnContext objectSpawnContext,
            System.Action<GameObject> emit)
        {
            TerrainSpawnData terrainSpawnData = objectSpawnContext.terrainSpawnData;
            ContourSurface contourSurface = terrainSpawnData.heightMap.contours;
            if (contourSurface == null || contourSurface.talus.Count == 0)
                yield break;

            Vector2 origin = (Vector2)terrainSpawnData.chunkCoordinates * terrainSpawnData.meshSettings.meshWorldSize;
            foreach ((Vector3 local, int seed) in contourSurface.talus)
            {
                yield return SpawnStep.Checkpoint;
                if (!objectSpawnContext.biomeProvider.GetBiomeAtWorld(local, terrainSpawnData.meshSettings.meshScale,
                        out BiomeData biome)
                    || !biome.hasRocks || biome.rocks == null || biome.rocks.Length == 0) continue;

                SpawnablePrefab rock = biome.rocks[(int)(Roll(41) * biome.rocks.Length)];
                if (rock == null || !rock.prefab || rock.density <= 0)
                    continue;

                float height = TerrainSampler.SampleHeightContinuous(terrainSpawnData, local);
                if (height <= contourSurface.water)
                    continue;

                Vector3 normal = TerrainSampler.SampleNormalContinuous(terrainSpawnData, local);
                if (normal.y < 0.64f)
                    continue;

                // Mostly fragments, with occasional broad, partially buried slabs.
                bool slab = Roll(43) < 0.12f;
                float size = slab ? 0.85f : Mathf.Lerp(0.16f, 0.58f, Roll(47));
                float scale = size * Mathf.Lerp(rock.scaleMin, rock.scaleMax, Roll(53));
                Vector3 position = new(origin.x + local.x, height + rock.yOffset * size - 0.12f * scale,
                    origin.y + local.z);
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, normal) *
                                      Quaternion.Euler(24 * Roll(59) - 12, 360 * Roll(61), 0);
                GameObject instance =
                    objectSpawnContext.objectPoolManager.Spawn(rock.prefab, position, rotation,
                        objectSpawnContext.parent);
                instance.transform.localScale = slab ? new Vector3(1.45f, 0.66f, 1f) * scale : Vector3.one * scale;
                emit(instance);

                yield return SpawnStep.Activated;
                continue;

                float Roll(int channel) => 0.5f + 0.5f * CliffSurface.Sample(seed, channel);
            }
        }
    }
}
