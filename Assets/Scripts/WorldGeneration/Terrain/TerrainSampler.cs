using UnityEngine;

namespace WorldGeneration.Terrain
{
    public static class TerrainSampler
    {
        public static float SampleHeightContinuous(Biomes.TerrainSpawnData data, Vector3 position)
            => data.surface.Height(position);

        public static Vector3 SampleNormalContinuous(Biomes.TerrainSpawnData data, Vector3 position)
        {
            data.surface.Sample(position, out Vector3 normal);
            return normal;
        }
    }
}
