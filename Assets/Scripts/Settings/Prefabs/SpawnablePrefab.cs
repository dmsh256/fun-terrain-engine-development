using UnityEngine;

namespace Settings.Prefabs
{
    [System.Serializable]
    public class SpawnablePrefab
    {
        public GameObject prefab;

        [Range(0f, 1f)]
        public float density = 0.5f;

        [Range(-5f, 5f)]
        public float yOffset = -0.5f;

        [Range(0.1f, 35f)]
        public float scaleMin = 1f;
        
        [Range(0.1f, 35f)]
        public float scaleMax = 1f;
    }

    [System.Serializable]
    public sealed class TreePrefab : SpawnablePrefab
    {
        [Min(0f), Tooltip("Relative chance of being selected by the tree spawner.")]
        public float treeWeight = 1f;

        [Tooltip("Grow terrain-following roots using the living spruce bark atlas.")]
        public bool spruceRoots;
        public Material rootMaterial;
    }
}
