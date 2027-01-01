using System;
using UnityEngine;

namespace Generators.Terrain
{
    [Serializable]
    public sealed class TerrainRefinement
    {
        public bool enabled = true;

        [Tooltip("Distances in metres from the viewer to each tile. Finest first.")]
        public Vector4 distances = new(5, 10, 20, 40);

        [Range(0, 5)] public float hysteresis = 1.5f;
        [Range(0, 5)] public float lookAhead = 2;

        [Tooltip("Maximum local surface relief in metres. Visual only. Set to zero to inspect topology alone.")]
        [Range(0, 0.1f)]
        public float relief = 0.065f;

        [Range(10000, 200000)] public int triangleBudget = 90000;
        [Range(1, 8)] public int uploadsPerFrame = 3;

        internal float Reach => Mathf.Max(Mathf.Max(Radius(1), Radius(2)),
            Mathf.Max(Radius(3), Radius(4))) + hysteresis + lookAhead;

        internal float Radius(int level) => Mathf.Clamp(distances[4 - level], 0, 120);
    }
}