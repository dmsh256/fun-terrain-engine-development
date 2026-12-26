using Managers.Chunks;
using System.Collections.Generic;
using Generators.Grass;
using UnityEngine;
using WorldGeneration;
using WorldGeneration.Biomes;
using WorldGeneration.ObjectDistributionStrategies;

namespace Managers.Grass
{
    public class GrassChunkManager
    {
        private readonly Dictionary<Vector2, GrassChunk> grassChunks = new();
        private readonly List<GrassChunk> visibleGrassChunks = new();

        private readonly GrassIndirectRenderer grassRenderer;
        private readonly Mesh fallbackMesh;
        private readonly Material fallbackMaterial;
        
        private readonly IObjectDistributionStrategy objectDistributionStrategy = new JitteredGridDistribution();
        private readonly GrassChunkGenerator grassChunkGenerator = new();

        public GrassChunkManager(GrassIndirectRenderer grassRenderer, Mesh fallbackMesh, Material fallbackMaterial)
        {
            this.grassRenderer = grassRenderer;
            this.fallbackMesh = fallbackMesh;
            this.fallbackMaterial = fallbackMaterial;
        }

        public IEnumerable<SpawnStep> Spawn(TerrainChunk terrainChunk, TerrainSpawnData data, IBiomeProvider biomeProvider)
        {
            GrassChunk grassChunk = new();
            bool registered = false;
            try
            {
                foreach (var step in grassChunkGenerator.Generate(grassChunk, data, biomeProvider,
                             objectDistributionStrategy, WorldContextSettings.Seed, spacing: 0.5f,
                             fallbackMesh: fallbackMesh, fallbackMaterial: fallbackMaterial))
                    yield return step;

                foreach (var step in grassChunk.BuildBuffers())
                    yield return step;

                yield return SpawnStep.Checkpoint;
                grassChunks.Add(terrainChunk.coordinates, grassChunk);
                registered = true;
            }
            finally
            {
                if (!registered)
                    grassChunk.Release();
            }

            if (terrainChunk.IsVisible())
                SetVisibility(terrainChunk.coordinates, true);
        }

        public void Remove(Vector2 coord)
        {
            if (!grassChunks.TryGetValue(coord, out GrassChunk grassChunk))
                return;

            grassChunk.Release();
            visibleGrassChunks.Remove(grassChunk);
            grassRenderer?.SetVisibleChunks(visibleGrassChunks);
            grassChunks.Remove(coord);
        }

        public void SetVisibility(Vector2 coord, bool visible)
        {
            if (!grassChunks.TryGetValue(coord, out GrassChunk grassChunk))
                return;

            if (visible)
            {
                if (!visibleGrassChunks.Contains(grassChunk))
                    visibleGrassChunks.Add(grassChunk);

                grassRenderer?.SetVisibleChunks(visibleGrassChunks);
            }
            else
            {
                visibleGrassChunks.Remove(grassChunk);
                grassRenderer?.SetVisibleChunks(visibleGrassChunks);
            }
        }
        
        public void Clear()
        {
            foreach (GrassChunk grassChunk in grassChunks.Values)
                grassChunk.Release();

            grassChunks.Clear();
            visibleGrassChunks.Clear();
            grassRenderer?.SetVisibleChunks(visibleGrassChunks);
        }
    }
}
