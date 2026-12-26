using UnityEngine;

namespace Settings.Biome
{
    [System.Serializable]
    public sealed class PlantLayer
    {
        public string name;
        [Tooltip("Keep this unique per species and consistent across biomes.")]
        public int seedOffset;
        [Tooltip("Maximum plants per square metre inside patches.")]
        [Min(0)] public float density;
        public BiomeGrassVariant[] variants;
        public bool blocksPlacement;

        [Header("Patch distribution")]
        [Min(0)] public float frequency = .1f;
        public Vector2 offset;
        [Range(0, 1)] public float threshold = .55f;
        [Range(0, 1)] public float rimPenalty = .25f;
        [Range(0, 1)] public float footPenalty = .16f;

        public bool Contains(Vector3 world, (float rim, float foot) cliff)
        {
            float noise = Mathf.PerlinNoise(world.x * frequency + offset.x, world.z * frequency + offset.y);
            return noise > threshold + cliff.rim * rimPenalty + cliff.foot * footPenalty;
        }
    }
}
