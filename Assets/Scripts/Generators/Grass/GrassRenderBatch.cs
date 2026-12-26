using UnityEngine.Pool;
using System.Collections.Generic;
using UnityEngine;

namespace Generators.Grass
{
    public class GrassRenderBatch
    {
        private static readonly int InstanceMatrices = Shader.PropertyToID("_InstanceMatrices");
        private readonly Mesh mesh;
        private readonly Material sourceMaterial;
        private Material material;
        public List<Matrix4x4> matrices { get; private set; } = ListPool<Matrix4x4>.Get();

        private ComputeBuffer matrixBuffer;
        private ComputeBuffer argsBuffer;
        private int instanceCount;
        
        public GrassRenderBatch(Mesh mesh, Material material)
        {
            this.mesh = mesh;
            sourceMaterial = material;
        }

        public void BuildBuffers()
        {
            instanceCount = matrices.Count;
            matrixBuffer = new ComputeBuffer(instanceCount, sizeof(float) * 16);
            matrixBuffer.SetData(matrices);
            ReleaseMatrices();

            argsBuffer = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);

            uint[] args = new uint[5];
            args[0] = mesh.GetIndexCount(0);
            args[1] = (uint)instanceCount;
            args[2] = mesh.GetIndexStart(0);
            args[3] = mesh.GetBaseVertex(0);
            args[4] = 0;

            argsBuffer.SetData(args);

            material = new Material(sourceMaterial)
            {
                enableInstancing = true
            };
            material.SetBuffer(InstanceMatrices, matrixBuffer);
        }

        public void Draw(Bounds bounds)
        {
            if (instanceCount == 0)
                return;

            Graphics.DrawMeshInstancedIndirect(mesh, 0, material, bounds, argsBuffer);
        }

        private void ReleaseMatrices()
        {
            if (matrices == null)
                return;

            ListPool<Matrix4x4>.Release(matrices);
            matrices = null;
        }

        public void Release()
        {
            ReleaseMatrices();
            if (matrixBuffer != null)
            {
                matrixBuffer.Release();
                matrixBuffer = null;
            }

            if (argsBuffer != null)
            {
                argsBuffer.Release();
                argsBuffer = null;
            }

            if (material)
            {
                Object.Destroy(material);
                material = null;
            }
        }
    }
}
