using Managers.Chunks;
using System.Collections.Generic;
using Settings.Biome;
using UnityEngine;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;
using Random = System.Random;

namespace Generators.Grass
{
    public class GrassChunkGenerator
    {
        private const float maxGrassLeanAngle = 12f;
        private const float maxSlopeAngle = 35f;
        
        public IEnumerable<SpawnStep> Generate(GrassChunk chunk, TerrainSpawnData terrainSpawnData, IBiomeProvider biomeProvider,
            IObjectDistributionStrategy objectDistributionStrategy, int seed, float spacing = 1f,
            Mesh fallbackMesh = null, Material fallbackMaterial = null)
        {
            int chunkSeed = seed ^ (terrainSpawnData.chunkCoordinates.x * 73856093) ^ (terrainSpawnData.chunkCoordinates.y * 19349663);
            Random random = new (chunkSeed);
            // One stream per layer per chunk, shared across biomes and independent of layer order.
            Dictionary<int, Random> streams = new ();
            float size = terrainSpawnData.meshSettings.meshWorldSize;
            Vector3 origin = new(terrainSpawnData.chunkCoordinates.x * size, 0, terrainSpawnData.chunkCoordinates.y * size);

            int samples = 0;
            foreach (Vector3? sample in objectDistributionStrategy.GeneratePositions(terrainSpawnData, seed, spacing))
            {
                if (++samples % 64 == 0)
                    yield return SpawnStep.Checkpoint;
                
                if (!sample.HasValue)
                    continue;
                
                Vector3 localPosition = sample.Value;
                (float rim, float foot) cliff = terrainSpawnData.heightMap.CliffInfluence(localPosition);
                if (cliff.rim > 0.92f || cliff.foot > 0.82f)
                    continue;
                
                if (!biomeProvider.GetBiomeAtWorld(localPosition, terrainSpawnData.meshSettings.meshScale, out BiomeData biomeData))
                    continue;
             
                Vector3 worldPosition = origin + localPosition;
                foreach (PlantLayer layer in biomeData.plantLayers)
                {
                    if (layer == null || layer.density <= 0) continue;
                    if (!streams.TryGetValue(layer.seedOffset, out Random rng))
                    {
                        rng = new Random(chunkSeed ^ layer.seedOffset);
                        streams.Add(layer.seedOffset, rng);
                    }

                    if (rng.NextDouble() >= layer.density * spacing * spacing || !layer.Contains(worldPosition, cliff))
                        continue;

                    PlacePlant(chunk, terrainSpawnData, localPosition, worldPosition, layer.variants, rng,
                        layer.blocksPlacement ? terrainSpawnData.placementBlockers : null);
                }

                if (!biomeData.hasGrass)
                    continue;

                // Keep openings continuous across chunk boundaries.
                float densityNoise = 0.65f * Mathf.PerlinNoise(worldPosition.x * 0.12f, worldPosition.z * 0.12f)
                                   + 0.35f * Mathf.PerlinNoise(worldPosition.x * 0.52f, worldPosition.z * 0.52f);
                if (densityNoise < biomeData.grassDensity + 0.08f*cliff.rim + 0.22f*cliff.foot)
                    continue;
                
                float terrainHeight = TerrainSampler.SampleHeightContinuous(terrainSpawnData, localPosition);

                if (!TryPickVariant(biomeData.grassVariants, random, out BiomeGrassVariant grassVariant))
                {
                    if (!fallbackMesh || !fallbackMaterial)
                        continue;

                    grassVariant = new BiomeGrassVariant
                    {
                        mesh = fallbackMesh,
                        material = fallbackMaterial,
                        weight = 1f,
                        scale = 1f
                    };
                }

                Vector3 terrainNormal = TerrainSampler.SampleNormalContinuous(terrainSpawnData, localPosition); 
                float slopeAngle = Vector3.Angle(Vector3.up, terrainNormal);
                if (slopeAngle > maxSlopeAngle)
                    continue;

                float leanAngle = Mathf.Min(slopeAngle, maxGrassLeanAngle);
                Vector3 leanAxis = Vector3.Cross(Vector3.up, terrainNormal);
                if (leanAxis.sqrMagnitude < 1e-6f)
                    leanAxis = Vector3.forward;
                else
                    leanAxis.Normalize();

                Quaternion leanRotation = Quaternion.AngleAxis(leanAngle, leanAxis);
                Quaternion randomYaw =
                    Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);

                Quaternion finalRotation = leanRotation * randomYaw;

                Vector3 position = worldPosition;
                position.y = terrainHeight + grassVariant.yOffset;
                chunk.AddInstance(grassVariant.mesh, grassVariant.material, new GrassInstance
                {
                    position = position,
                    rotation = finalRotation,
                    scale = Mathf.Lerp(0.77f, 1.23f, (float)random.NextDouble()) * Mathf.Max(0.01f, grassVariant.scale),
                });
            }
        }

        private static void PlacePlant(GrassChunk chunk, TerrainSpawnData terrain, Vector3 local, Vector3 root,
            BiomeGrassVariant[] variants, Random rng, List<Vector3> roots = null)
        {
            if (!TryPickVariant(variants, rng, out BiomeGrassVariant biomeGrassVariant)) 
                return;
            
            Vector3 normal = TerrainSampler.SampleNormalContinuous(terrain, local);
            if (normal.y <= 0.84f) 
                return;

            root.y = TerrainSampler.SampleHeightContinuous(terrain, local) + biomeGrassVariant.yOffset;
            roots?.Add(root);
            Quaternion lean = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, normal, 0.45f));
            chunk.AddInstance(biomeGrassVariant.mesh, biomeGrassVariant.material, new GrassInstance
            {
                position = root,
                rotation = lean * Quaternion.Euler(0, (float)rng.NextDouble() * 360f, 0),
                scale = biomeGrassVariant.scale * Mathf.Lerp(0.78f, 1.14f, (float)rng.NextDouble())
            });
        }

        private static bool TryPickVariant(BiomeGrassVariant[] variants, Random rng, out BiomeGrassVariant selected)
        {
            selected = default;
            if (variants == null || variants.Length == 0)
                return false;

            float totalWeight = 0f;
            foreach (BiomeGrassVariant variant in variants)
            {
                if (!variant.mesh || !variant.material)
                    continue;

                float weight = Mathf.Max(0f, variant.weight);
                if (weight <= 0f)
                    continue;

                totalWeight += weight;
            }

            if (totalWeight <= 0f)
                return false;

            float roll = (float)rng.NextDouble() * totalWeight;
            float cumulative = 0f;
            foreach (BiomeGrassVariant variant in variants)
            {
                if (!variant.mesh || !variant.material)
                    continue;

                float weight = Mathf.Max(0f, variant.weight);
                if (weight <= 0f)
                    continue;

                cumulative += weight;
                if (roll <= cumulative)
                {
                    selected = variant;
                    
                    return true;
                }
            }

            return false;
        }
    }
}
