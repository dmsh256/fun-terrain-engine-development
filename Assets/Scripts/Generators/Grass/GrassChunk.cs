using Managers.Chunks;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Generators.Grass
{
    public class GrassChunk
    {
        private readonly Dictionary<GrassRenderKey, GrassRenderBatch> batchesByRender = new(16);
        private readonly List<GrassRenderBatch> batches = new(16);
        
        private Bounds bounds;
        private bool hasBounds;

        public void AddInstance(Mesh mesh, Material material, GrassInstance instance)
        {
            if (!mesh || !material)
                return;

            GrassRenderKey key = new(mesh, material);
            if (!batchesByRender.TryGetValue(key, out GrassRenderBatch batch))
            {
                batch = new GrassRenderBatch(mesh, material);
                batchesByRender.Add(key, batch);
                batches.Add(batch);
            }
            
            Matrix4x4 matrix = Matrix4x4.TRS(
                instance.position,
                instance.rotation,
                Vector3.one * instance.scale
            );

            batch.matrices.Add(matrix);
            if (!hasBounds)
            {
                bounds = new Bounds(instance.position, Vector3.zero);
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(instance.position);
            }
        }

        public IEnumerable<SpawnStep> BuildBuffers()
        {
            foreach (GrassRenderBatch grassRenderBatch in batches)
            {
                yield return SpawnStep.Checkpoint;
                grassRenderBatch.BuildBuffers();
            }
        }

        public void Draw(Vector3 viewer)
        {
            // Include a margin for the longest blades beyond the last visible root.
            if (!hasBounds || bounds.SqrDistance(viewer) > 46f * 46f)
                return;

            foreach (GrassRenderBatch batch in batches)
                batch.Draw(bounds);
        }

        public void Release()
        {
            foreach (GrassRenderBatch batch in batches)
                batch.Release();
        }
        
        private readonly struct GrassRenderKey : IEquatable<GrassRenderKey>
        {
            private readonly Mesh mesh;
            private readonly Material material;

            public GrassRenderKey(Mesh mesh, Material material)
            {
                this.mesh = mesh;
                this.material = material;
            }

            public bool Equals(GrassRenderKey other)
            {
                return ReferenceEquals(mesh, other.mesh) && ReferenceEquals(material, other.material);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (mesh ? mesh.GetHashCode() : 0) * 397 ^ (material ? material.GetHashCode() : 0);
                }
            }
        }
    }
}
