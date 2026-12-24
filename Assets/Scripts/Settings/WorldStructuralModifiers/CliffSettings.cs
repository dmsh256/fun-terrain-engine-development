using UnityEngine;

namespace Settings.WorldStructuralModifiers
{
    [System.Serializable]
    public class CliffSettings
    {
        public bool enabled;
        public Vector2Int chunk;
        [Min(2f)] public float length = 60f;
        [Min(1f)] public float height = 25f;
        [Min(0f)] public float displacement = 1.5f;
    }
}
