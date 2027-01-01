using System.Collections.Generic;
using Generators.HeightMap;
using Generators.Terrain;
using Settings;
using UnityEngine;

namespace WorldGeneration.Biomes
{
    public class TerrainSpawnData
    {
        public readonly Vector2Int chunkCoordinates;
        public readonly MeshSettings meshSettings;
        public readonly TerrainSurface surface;
        public HeightMap heightMap => surface.Map;
        // World positions of instanced plants that reserve space for later spawners.
        public readonly List<Vector3> placementBlockers = new();

        public TerrainSpawnData(Vector2Int chunkCoordinates, MeshSettings meshSettings, TerrainSurface surface)
        {
            this.chunkCoordinates = chunkCoordinates;
            this.meshSettings = meshSettings;
            this.surface = surface;
        }
    }
}
