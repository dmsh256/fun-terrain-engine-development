using Managers.Chunks;
using System.Collections.Generic;
using Generators.ObjectGenerator;
using Settings.Biome;
using Settings.Prefabs;
using UnityEngine;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;
using Random = System.Random;

namespace Generators.Nature
{
    public class RockSpawner : INatureObjectSpawner
    {
        private const float maxLeanAngle = 24f;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext objectSpawnContext,
            IObjectDistributionStrategy objectDistributionStrategy,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            Vector2Int coord = objectSpawnContext.terrainSpawnData.chunkCoordinates;
            Random rng = new (seed ^ (coord.x * 73856093) ^ (coord.y * 19349663));
            foreach (Vector3? sample in objectDistributionStrategy.GeneratePositions(
                         objectSpawnContext.terrainSpawnData, seed, spacing))
            {
                yield return SpawnStep.Checkpoint;
                if (!sample.HasValue)
                    continue;
                
                Vector3 localPosition = sample.Value;
                (float rim, float foot) cliff = objectSpawnContext.terrainSpawnData.heightMap.CliffInfluence(localPosition);
                if (cliff.rim > 0.78f || cliff.foot > 0.94f)
                    continue;

                float terrainHeight =
                    TerrainSampler.SampleHeightContinuous(objectSpawnContext.terrainSpawnData, localPosition);

                Vector3 worldPosition =
                    new Vector3(
                        objectSpawnContext.terrainSpawnData.chunkCoordinates.x *
                        objectSpawnContext.terrainSpawnData.meshSettings.meshWorldSize,
                        terrainHeight,
                        objectSpawnContext.terrainSpawnData.chunkCoordinates.y *
                        objectSpawnContext.terrainSpawnData.meshSettings.meshWorldSize)
                    + localPosition;

                if (!objectSpawnContext.biomeProvider.GetBiomeAtWorld(localPosition,
                        objectSpawnContext.terrainSpawnData.meshSettings.meshScale, out BiomeData biome))
                    continue;

                if (!biome.hasRocks)
                    continue;

                if (biome.rocks == null || biome.rocks.Length == 0)
                    continue;

                SpawnablePrefab spawnable = biome.rocks[rng.Next(biome.rocks.Length)];
                if (spawnable == null || !spawnable.prefab)
                    continue;
                
                float densityNoise = Mathf.PerlinNoise(worldPosition.x * 0.075f + 14.2f, worldPosition.z * 0.075f + 43.8f);
                if (spawnable.density <= 0 || densityNoise > spawnable.density + 0.35f * cliff.foot)
                    continue;

                Vector3 terrainNormal =
                    TerrainSampler.SampleNormalContinuous(objectSpawnContext.terrainSpawnData, localPosition);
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
                Quaternion randomYaw = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);

                Quaternion finalRotation = leanRotation * randomYaw;

                float scale = Mathf.Lerp(spawnable.scaleMin, spawnable.scaleMax, (float)rng.NextDouble());
                placePosition.y -= 0.15f * scale * cliff.foot;
                GameObject instance = objectSpawnContext.objectPoolManager.Spawn(prefab, placePosition, finalRotation,
                    objectSpawnContext.parent);

                instance.transform.localScale = Vector3.one * scale;

                emit(instance);
                yield return SpawnStep.Activated;
            }
        }
    }
}
