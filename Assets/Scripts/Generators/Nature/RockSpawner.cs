using Managers.Chunks;
using System.Collections.Generic;
using Generators.MeshGenerator;
using Generators.ObjectGenerator;
using Settings.Biome;
using Settings.Prefabs;
using UnityEngine;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;

namespace Generators.Nature
{
    public class RockSpawner : INatureObjectSpawner
    {
        private const float maxLeanAngle = 24f;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext objectSpawnContext, IObjectDistributionStrategy objectDistributionStrategy,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            foreach (var sample in objectDistributionStrategy.GeneratePositions(objectSpawnContext.terrainSpawnData, seed, spacing))
            {
                yield return SpawnStep.Checkpoint;
                if (!sample.HasValue)
                    continue;
                Vector3 localPosition = sample.Value;
                var cliff = objectSpawnContext.terrainSpawnData.heightMap.CliffInfluence(localPosition);
                if (cliff.rim > 0.78f || cliff.foot > 0.94f)
                    continue;
               
               float terrainHeight =
                    TerrainSampler.SampleHeightContinuous(objectSpawnContext.terrainSpawnData, localPosition);
               
               Vector3 worldPosition =
                   new Vector3(objectSpawnContext.terrainSpawnData.chunkCoordinates.x * objectSpawnContext.terrainSpawnData.meshSettings.meshWorldSize,
                       terrainHeight,
                       objectSpawnContext.terrainSpawnData.chunkCoordinates.y * objectSpawnContext.terrainSpawnData.meshSettings.meshWorldSize) 
                   + localPosition;
             
                if (!objectSpawnContext.biomeProvider.GetBiomeAtWorld(localPosition, objectSpawnContext.terrainSpawnData.meshSettings.meshScale, out BiomeData biome))
                    continue;

                if (!biome.hasRocks)
                    continue;

                if (biome.rocks == null || biome.rocks.Length == 0)
                    continue;

                SpawnablePrefab spawnable = biome.rocks[Random.Range(0, biome.rocks.Length)];
                if (spawnable == null || !spawnable.prefab)
                    continue;
                float densityNoise = Mathf.PerlinNoise(localPosition.x * 0.05f, localPosition.z * 0.05f);
                if (spawnable.density <= 0 || densityNoise > spawnable.density + 0.35f*cliff.foot)
                    continue;
                
                Vector3 terrainNormal = TerrainSampler.SampleNormalContinuous(objectSpawnContext.terrainSpawnData, localPosition); 
                float slopeAngle = Vector3.Angle(Vector3.up, terrainNormal);
                if (slopeAngle > 45f)
                    continue;

                Vector3 placePosition = worldPosition;
                placePosition.y = terrainHeight + spawnable.yOffset;

                GameObject prefab = spawnable.prefab;

                float leanAngle = Mathf.Min(slopeAngle, maxLeanAngle);
                Vector3 leanAxis = Vector3.Cross(Vector3.up, terrainNormal);
                if (leanAxis.sqrMagnitude < 1e-6f)
                    leanAxis = Vector3.forward;
                else
                    leanAxis.Normalize();

                Quaternion leanRotation = Quaternion.AngleAxis(leanAngle, leanAxis);
                Quaternion randomYaw = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                Quaternion finalRotation = leanRotation * randomYaw;
                
                float scale = Random.Range(spawnable.scaleMin, spawnable.scaleMax);
                placePosition.y -= 0.15f * scale * cliff.foot;
                GameObject instance = objectSpawnContext.objectPoolManager.Spawn(prefab, placePosition, finalRotation, objectSpawnContext.parent);

                instance.transform.localScale = Vector3.one * scale;
                
                emit(instance);
                yield return SpawnStep.Activated;
            }
            foreach (var step in SpawnTalus(objectSpawnContext, emit))
                yield return step;
        }

        private static IEnumerable<SpawnStep> SpawnTalus(ObjectSpawnContext context, System.Action<GameObject> emit)
        {
            var terrain = context.terrainSpawnData;
            var surface = terrain.heightMap.contours;
            if (surface == null || surface.talus.Count == 0) yield break;
            Vector2 origin = (Vector2)terrain.chunkCoordinates * terrain.meshSettings.meshWorldSize;
            foreach (var (local,seed) in surface.talus)
            {
                yield return SpawnStep.Checkpoint;
                if (!context.biomeProvider.GetBiomeAtWorld(local,terrain.meshSettings.meshScale,out BiomeData biome)
                    || !biome.hasRocks || biome.rocks == null || biome.rocks.Length == 0) continue;

                float Roll(int channel) => 0.5f + 0.5f*CliffSurface.Sample(seed,channel);
                var rock = biome.rocks[(int)(Roll(41)*biome.rocks.Length)];
                if (rock == null || !rock.prefab || rock.density <= 0) continue;
                float height = TerrainSampler.SampleHeightContinuous(terrain,local);
                if (height <= surface.water) continue;
                Vector3 normal = TerrainSampler.SampleNormalContinuous(terrain,local);
                if (normal.y < 0.64f) continue;

                // Mostly fragments, with occasional broad, partially buried slabs.
                bool slab = Roll(43) < 0.12f;
                float size = slab ? 0.85f : Mathf.Lerp(0.16f,0.58f,Roll(47));
                float scale = size*Mathf.Lerp(rock.scaleMin,rock.scaleMax,Roll(53));
                Vector3 position = new(origin.x+local.x,height + rock.yOffset*size - 0.12f*scale,origin.y+local.z);
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up,normal)
                                    * Quaternion.Euler(24*Roll(59)-12,360*Roll(61),0);
                var instance = context.objectPoolManager.Spawn(rock.prefab,position,rotation,context.parent);
                instance.transform.localScale = slab ? new Vector3(1.45f,0.66f,1f)*scale : Vector3.one*scale;
                emit(instance);
                yield return SpawnStep.Activated;
            }
        }
    }
}
