using Managers.Chunks;
using System.Collections.Generic;
using Generators.ObjectGenerator;
using UnityEngine;
using WorldGeneration.ObjectDistributionStrategies;

namespace Generators.Nature
{
    public interface INatureObjectSpawner
    {
        bool UsesChunkSeed => true;

        IEnumerable<SpawnStep> Spawn(ObjectSpawnContext objectSpawnContext, IObjectDistributionStrategy objectDistributionStrategy,
            int seed, System.Action<GameObject> emit, float spacing = 6f);
    }
}
