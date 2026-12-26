using System.Collections.Generic;
using UnityEngine;
using WorldGeneration.Biomes;

namespace WorldGeneration.ObjectDistributionStrategies
{
    public interface IObjectDistributionStrategy
    {
        // A null sample lets the scheduler yield even when a search rejects every candidate.
        IEnumerable<Vector3?> GeneratePositions(TerrainSpawnData terrainSpawnData, int seed, float spacing);
    }
}