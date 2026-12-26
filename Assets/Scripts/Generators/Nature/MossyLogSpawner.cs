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
    public sealed class MossyLogSpawner : INatureObjectSpawner
    {
        private readonly IReadOnlyList<GameObject> placed;

        public MossyLogSpawner(IReadOnlyList<GameObject> placed) => this.placed = placed;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            TerrainSpawnData terrainSpawnData = context.terrainSpawnData;
            Vector2Int coord = terrainSpawnData.chunkCoordinates;
            Random rng = new (seed ^ (coord.x * 73856093) ^ (coord.y * 19349663));
            float meshWorldSize = terrainSpawnData.meshSettings.meshWorldSize;
            Vector3 origin = new(coord.x * meshWorldSize, 0, coord.y * meshWorldSize);
            bool nearStart = coord is { x: 0, y: 0 };
            
            const float border = 9f;
            
            if (meshWorldSize <= border * 2) 
                yield break;
            
            const int limit = 5;
            List<Vector3> sites = new (limit);

            const float halfLength = 3.2f;
            for (int i = 0; i < 120 && sites.Count < limit; i++)
            {
                yield return SpawnStep.Checkpoint;

                bool starter = nearStart && sites.Count == 0 && i < 20;
                float min = starter ? 8 : border;
                float max = starter ? Mathf.Min(meshWorldSize - border, 18 + i * .14f) : meshWorldSize - border;
                Vector3 center = new (Mathf.Lerp(min, max, (float)rng.NextDouble()), 0,
                    Mathf.Lerp(min, max, (float)rng.NextDouble()));
                Vector3 forward = Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0) * Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                if (!context.biomeProvider.GetBiomeAtWorld(center, terrainSpawnData.meshSettings.meshScale, out BiomeData biomeData)
                    || biomeData.isWater || !biomeData.mossyLog) continue;

                bool clear = true;
                foreach (Vector3 site in sites)
                    if ((site - center).sqrMagnitude < 18f * 18f)
                    {
                        clear = false;
                        break;
                    }

                if (!clear) 
                    continue;
                
                float left = Height(center - right * halfLength), end = Height(center + right * halfLength);
                float slope = (end - left) / (2 * halfLength);
                if (Mathf.Abs(slope) > .25f) 
                    continue;

                float floor = Mathf.Infinity, peak = Mathf.NegativeInfinity;
                for (int j = -8; j <= 8; j++)
                {
                    float x = halfLength * j / 8;
                    Vector3 p = center + right * x;
                    (float rim, float foot) cliff = terrainSpawnData.heightMap.CliffInfluence(p);
                    if (cliff.rim > .25f || cliff.foot > .35f ||
                        !context.biomeProvider.GetBiomeAtWorld(p, terrainSpawnData.meshSettings.meshScale, out BiomeData ground)
                        || ground.isWater || !ground.mossyLog)
                    {
                        clear = false;
                        break;
                    }

                    float y = Height(p) - slope * x;
                    floor = Mathf.Min(floor, y);
                    peak = Mathf.Max(peak, y);
                }

                if (!clear || peak - floor > .14f) 
                    continue;

                Vector3 worldCoordinates = origin + center;

                foreach (GameObject gameObject in placed)
                    if (gameObject && Blocks(gameObject.transform.position, 1.95f))
                    {
                        clear = false;
                        break;
                    }

                if (!clear) 
                    continue;
                
                foreach (Vector3 root in terrainSpawnData.placementBlockers)
                    if (Blocks(root, .95f))
                    {
                        clear = false;
                        break;
                    }

                if (!clear) 
                    continue;

                Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up - slope * right);
                const float embedDepth = .16f;
                emit(context.objectPoolManager.Spawn(biomeData.mossyLog,
                    worldCoordinates + Vector3.up * (floor - embedDepth), rotation, context.parent));
                sites.Add(center);
                
                yield return SpawnStep.Activated;
                continue;

                bool Blocks(Vector3 position, float gap)
                {
                    Vector3 delta = position - worldCoordinates;
                    delta.y = 0;
                    delta -= right * Mathf.Clamp(Vector3.Dot(delta, right), -halfLength, halfLength);
                    
                    return delta.sqrMagnitude < gap * gap;
                }
            }

            yield break;

            float Height(Vector3 p) => TerrainSampler.SampleHeightContinuous(terrainSpawnData, p);
        }
    }
}