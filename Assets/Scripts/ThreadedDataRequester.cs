using System.Collections.Generic;
using UnityEngine;
using System;
using System.Threading;

public class ThreadedDataRequester : MonoBehaviour
{
    private const int MaxCallbacksPerFrame = 1;
    
    private static ThreadedDataRequester instance;
    private readonly Queue<ThreadInfo> dataQueue = new();
    private readonly Queue<Work> pending = new();
    private readonly Queue<Work> nearby = new();
    private bool preferNearby = true;
    private int maxWorkers;
    private int inFlight;
    private volatile bool stopped;

    private readonly struct Work
    {
        public readonly Func<object> generate;
        public readonly Action<object> callback;

        public Work(Func<object> generate, Action<object> callback)
        {
            this.generate = generate;
            this.callback = callback;
        }
    }

    private void Awake()
    {
        instance = this;
        maxWorkers = Mathf.Clamp(SystemInfo.processorCount - 2, 1, 4);
    }

    private void OnDestroy()
    {
        stopped = true;
        if (instance == this)
            instance = null;
    }

    public static void RequestData(Func<object> generateData, Action<object> callback)
    {
        // Producers run on the main thread. Only completed results cross threads.
        instance.pending.Enqueue(new Work(generateData, callback));
    }

    // Interleave close-up work with world streaming without starving either queue.
    internal static void RequestNearby(Func<object> generate, Action<object> callback)
    {
        instance.nearby.Enqueue(new Work(generate, callback));
    }

    private void DataThread(object state)
    {
        if (stopped)
            return;

        var work = (Work)state;
        ThreadInfo result;
        try
        {
            result = new ThreadInfo(work.callback, work.generate());
        }
        catch (Exception error)
        {
            result = new ThreadInfo(value => Debug.LogException((Exception)value), error);
        }
        lock (dataQueue)
        {
            if (!stopped)
                dataQueue.Enqueue(result);
        }
    }

    private void Update()
    {
        int processed = 0;
        while (processed < MaxCallbacksPerFrame)
        {
            ThreadInfo threadInfo;

            lock (dataQueue)
            {
                if (dataQueue.Count == 0)
                    break;

                threadInfo = dataQueue.Dequeue();
            }

            inFlight--;
            threadInfo.callback(threadInfo.parameter);
            processed++;
        }

        // Include results waiting for the main thread in the limit to bound memory pressure.
        while (inFlight < maxWorkers && (pending.Count > 0 || nearby.Count > 0))
        {
            bool local = pending.Count == 0 || (preferNearby && nearby.Count > 0);
            preferNearby = !local;
            ThreadPool.QueueUserWorkItem(DataThread, local ? nearby.Dequeue() : pending.Dequeue());
            inFlight++;
        }
    }

    private struct ThreadInfo
    {
        public readonly Action<object> callback;
        public readonly object parameter;

        public ThreadInfo(Action<object> callback, object parameter)
        {
            this.callback = callback;
            this.parameter = parameter;
        }
    }
}
