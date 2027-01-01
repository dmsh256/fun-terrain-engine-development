using Generators.Cliffs;
using Generators.MeshGenerator;
using UnityEngine;

namespace Generators.HeightMap
{
    public readonly struct HeightMap
    {
        public readonly float[,] values;
        private readonly float minValue;
        private readonly float maxValue;
        private readonly float heightMultiplier;
        
        public readonly CliffSurface cliff;
        public readonly ContourSurface contours;
        public bool HasWalls => cliff != null || contours?.HasWalls == true;

        public (float rim, float foot) CliffInfluence(Vector3 local)
        {
            if (cliff?.NearFace(local) == true) return (1,1);
            if (contours == null) return default;
            if (contours.InsideRock(local)) return (1, 1);
            Vector2 weights = contours.SampleInfluence(local);
            return (weights.x, weights.y);
        }

        public HeightMap(float[,] values, float minValue, float maxValue, float heightMultiplier = 1f,
            CliffSurface cliff = null, ContourSurface contours = null)
        {
            this.contours = contours;
            this.cliff = cliff;
            this.values = values;
            this.minValue = minValue;
            this.maxValue = maxValue;
            this.heightMultiplier = heightMultiplier;
        }
        
        public float GetHeight(int x, int y)
        {
            return values[x, y] * heightMultiplier;
        }
        
        public float GetRawHeight(int x, int y)
        {
            return values[x, y];
        }

        public float GetHeightMultiplier()
        {
            return heightMultiplier; 
        }
        
        public float GetMinHeightValue()
        {
            return minValue; 
        }
        
        public float GetMaxHeightValue()
        {
            return maxValue; 
        }
    }
}
