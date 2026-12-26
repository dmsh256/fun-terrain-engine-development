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
    public sealed class FallenTreeSpawner : INatureObjectSpawner
    {
        private readonly IReadOnlyList<GameObject> placed;

        public FallenTreeSpawner(IReadOnlyList<GameObject> placed) => this.placed = placed;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            TerrainSpawnData terrainSpawnData = context.terrainSpawnData;
            Random rng = new (seed);

            // One landmark in the origin chunk. Search outwards from the starting clearing.
            for (int i = 0; i < 480; i++)
            {
                yield return SpawnStep.Checkpoint;
                
                float range = Mathf.Min(terrainSpawnData.meshSettings.meshWorldSize * .42f, 22 + i * .14f);
                if (range < 10) 
                    yield break;
                
                Vector3 center = new (Mathf.Lerp(10, range, (float)rng.NextDouble()), 0,
                    Mathf.Lerp(10, range, (float)rng.NextDouble()));
                Vector3 forward = Quaternion.Euler(0, 180 + (float)rng.NextDouble() * 100, 0) * Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                if (!context.biomeProvider.GetBiomeAtWorld(center, terrainSpawnData.meshSettings.meshScale, out BiomeData biomeData)
                    || biomeData.isWater || !biomeData.fallenTreeArch) continue;
                
                (float rim, float foot) cliff = terrainSpawnData.heightMap.CliffInfluence(center);
                if (cliff.rim > .25f || cliff.foot > .35f) 
                    continue;

                // Fit the two support bases, then reject humps and steep cross slopes.
                const float span = 4.4f;
                float snag = Height(center - right * span), slate = Height(center + right * span);
                float slope = (slate - snag) / (2 * span);
                if (Mathf.Abs(slope) > .14f)
                    continue;
                
                float mid = (snag + slate) * .5f;
                bool clear = true;
                for (int x = -4; x <= 4 && clear; x += 2)
                for (int z = -2; z <= 2; z += 2)
                {
                    Vector3 p = center + right * x + forward * z;
                    if (Mathf.Abs(Height(p) - mid - slope * x) > .47f ||
                        !context.biomeProvider.GetBiomeAtWorld(p, terrainSpawnData.meshSettings.meshScale, out BiomeData ground)
                        || ground.isWater) clear = false;
                }

                if (!clear) 
                    continue;

                foreach (GameObject gameObject in placed)
                    if (gameObject && Blocks(gameObject.transform.position, .85f))
                    {
                        clear = false;
                        break;
                    }

                if (!clear) 
                    continue;
                
                foreach (Vector3 root in terrainSpawnData.placementBlockers)
                    if (Blocks(root, -.5f))
                    {
                        clear = false;
                        break;
                    }

                if (!clear) 
                    continue;

                Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up - slope * right);
                GameObject arch = context.objectPoolManager.Spawn(biomeData.fallenTreeArch,
                    center + Vector3.up * mid, rotation, context.parent);
                emit(arch);
                
                yield return SpawnStep.Activated;
                
                yield break;

                bool Blocks(Vector3 pos, float margin)
                {
                    Vector3 d = pos - center;
                    float x = Mathf.Abs(Vector3.Dot(d, right)), z = Mathf.Abs(Vector3.Dot(d, forward));
                    
                    return (x < 6.6f + margin && z < 2 + margin) || (x < 1.5f + margin && z < 5 + margin);
                }
            }

            yield break;

            float Height(Vector3 p) => TerrainSampler.SampleHeightContinuous(terrainSpawnData, p);
        }
    }
}