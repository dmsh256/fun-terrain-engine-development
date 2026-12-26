using Settings;
using UnityEngine;

namespace WorldGeneration
{
    public static class WorldContextSettings
    {
        public static int Seed { get; private set; }

#if UNITY_EDITOR
        // The noise generators read Seed, while mountain placement uses UnityEngine.Random.
        public static T PreviewWithSeed<T>(int seed, System.Func<T> sample)
        {
            int previous = Seed;
            Random.State state = Random.state;
            try
            {
                Seed = seed;
                Random.InitState(seed);
                return sample();
            }
            finally
            {
                Seed = previous;
                Random.state = state;
            }
        }
#endif

        public static void Initialize(WorldSettings worldSettings)
        {
            Seed = worldSettings.useRandomSeed ? Random.Range(int.MinValue, int.MaxValue) : worldSettings.seed;

            Random.InitState(Seed);
        }
    }
}
