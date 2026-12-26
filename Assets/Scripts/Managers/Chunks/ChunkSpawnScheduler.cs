using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Managers.Chunks
{
    public enum SpawnStep { Checkpoint, Activated }

    public class ChunkSpawnScheduler
    {
        private readonly Queue<TerrainChunk> queue = new();
        private readonly HashSet<Vector2Int> queuedCoords = new();
        private readonly int maxChunkSpawnsPerFrame;
        private readonly int maxObjectsPerFrame;
        private readonly long budgetTicks;
        private readonly Func<TerrainChunk, IEnumerator<SpawnStep>> spawn;
        private IEnumerator<SpawnStep> active;
        private Vector2Int activeCoord;

        public ChunkSpawnScheduler(int maxChunks, int maxObjects, float milliseconds,
            Func<TerrainChunk, IEnumerator<SpawnStep>> spawn)
        {
            maxChunkSpawnsPerFrame = Math.Max(1, maxChunks);
            maxObjectsPerFrame = Math.Max(1, maxObjects);
            budgetTicks = (long)(Math.Max(0.1f, milliseconds) * Stopwatch.Frequency / 1000);
            this.spawn = spawn;
        }

        public void Enqueue(TerrainChunk chunk)
        {
            if (queuedCoords.Add(chunk.coordinates))
                queue.Enqueue(chunk);
        }

        public bool IsQueued(Vector2Int coord) => queuedCoords.Contains(coord);

        public void Update()
        {
            if (active == null && queue.Count == 0)
                return;

            long deadline = Stopwatch.GetTimestamp() + budgetTicks;
            int started = 0;
            int activated = 0;
            do
            {
                if (active == null)
                {
                    if (queue.Count == 0 || started >= maxChunkSpawnsPerFrame)
                        return;

                    TerrainChunk chunk = queue.Dequeue();
                    activeCoord = chunk.coordinates;
                    active = spawn(chunk);
                    started++;
                }

                if (!active.MoveNext())
                    CancelActive(activeCoord);
                else if (active.Current == SpawnStep.Activated && ++activated >= maxObjectsPerFrame)
                    return;
            }
            while (Stopwatch.GetTimestamp() < deadline);
        }

        public void CancelActive(Vector2Int coord)
        {
            if (active == null || activeCoord != coord)
                return;

            active.Dispose();
            active = null;
            queuedCoords.Remove(coord);
        }

        public void Clear()
        {
            CancelActive(activeCoord);
            queue.Clear();
            queuedCoords.Clear();
        }
    }
}
