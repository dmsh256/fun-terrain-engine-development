using System.Collections.Generic;
using Generators.ObjectGenerator;
using Managers.Chunks;
using UnityEngine;
using WorldGeneration.ObjectDistributionStrategies;
using WorldGeneration.Terrain;

namespace Generators.Nature
{
    public sealed class RuinSpawner : INatureObjectSpawner
    {
        readonly IReadOnlyList<GameObject> placed;
        public RuinSpawner(IReadOnlyList<GameObject> placed) => this.placed = placed;

        public IEnumerable<SpawnStep> Spawn(ObjectSpawnContext context, IObjectDistributionStrategy distribution,
            int seed, System.Action<GameObject> emit, float spacing = 6f)
        {
            var data = context.terrainSpawnData;
            var coord = data.chunkCoordinates;
            var random = new System.Random(seed ^ coord.x * 73856093 ^ coord.y * 19349663);
            if (random.NextDouble() > .55) yield break;
            float size = data.meshSettings.meshWorldSize;
            var origin = new Vector3(coord.x * size, 0, coord.y * size);
            for (int i = 0; i < 32; ++i)
            {
                yield return SpawnStep.Checkpoint;
                var local = new Vector3((float)random.NextDouble(),0,(float)random.NextDouble()) * (size - 24)
                            + new Vector3(12,0,12);
                if (!context.biomeProvider.GetBiomeAtWorld(local, data.meshSettings.meshScale, out var biome)
                    || biome.isWater || !biome.stoneRuin) continue;
                var normal = TerrainSampler.SampleNormalContinuous(data, local);
                if (normal.y < .956f) continue;
                // Run the wall along the contour so both foundations sit at the same elevation.
                var forward = new Vector3(normal.x,0,normal.z);
                float yaw = forward.sqrMagnitude < .002f ? 360 * (float)random.NextDouble()
                    : Mathf.Atan2(forward.x,forward.z) * Mathf.Rad2Deg + 180 * random.Next(2);
                var rotation = Quaternion.Euler(0,yaw,0);
                var pos = origin + local;
                pos.y = TerrainSampler.SampleHeightContinuous(data,local);
                if (!Fits(pos,local,rotation)) continue;
                var ruin = context.objectPoolManager.Spawn(biome.stoneRuin,pos,rotation,context.parent);
                ruin.transform.localScale = Vector3.one;
                emit(ruin);
                yield return SpawnStep.Activated;
                if (biome.groundMist)
                {
                    GroundMistSpawner.Place(context,biome.groundMist,pos,normal,18,emit);
                    yield return SpawnStep.Activated;
                }
                yield break;
            }

            bool Fits(Vector3 position, Vector3 local, Quaternion rotation)
            {
                for (int x = -4; x <= 4; x++)
                for (int z = -1; z <= 1; z++)
                {
                    var p = local + rotation * new Vector3(x,0,z);
                    var cliff = data.heightMap.CliffInfluence(p);
                    if (cliff.rim > .3f || cliff.foot > .4f ||
                        Mathf.Abs(TerrainSampler.SampleHeightContinuous(data,p) - position.y) > .44f) return false;
                }
                foreach (var obj in placed)
                    if (obj && (obj.transform.position - position).sqrMagnitude < 30.25f) return false;
                foreach (var bush in data.placementBlockers)
                    if ((bush - position).sqrMagnitude < 6.25f) return false;
                return true;
            }
        }
    }
}
