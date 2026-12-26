namespace Generators.MeshGenerator
{
    internal static class CliffPattern
    {
        // Rotate the terrain warp and wall joints into the same geological frame.
        internal const float Cosine = 0.8f;
        internal const float Sine = 0.6f;

        // These multipliers and the sample channels determine saved worlds' layouts.
        internal static int CellSeed(int seed, int x, int z, int layer = 0) =>
            unchecked(seed ^ x * 73856093 ^ z * 19349663 ^ layer * 83492791);
    }
}
