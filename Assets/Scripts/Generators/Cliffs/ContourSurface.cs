using System.Collections.Generic;
using Generators.MeshGenerator;
using Generators.Rocks;
using UnityEngine;
using WorldGeneration.Geology;
using TerrainHeights = Generators.HeightMap.HeightMap;
using CliffSample = Generators.Cliffs.CliffTerrainModifier.CliffSample;

namespace Generators.Cliffs
{
    // A continuous, world-planned cut. Grid edges own their column, including on chunk borders.
    public sealed class ContourSurface
    {
        // Edge cuts use world distances except for the dimensionless edge inset and normal dot.
        private const float EdgeDistanceTolerance = 0.001f;
        private const float MinimumDistanceSum = 0.0001f;
        private const float EdgeInset = 0.005f;
        private const float MinimumHalfDrop = 0.05f;
        private const float MinimumNormalDot = -0.5f;
        private const int MaxPathSteps = 4;

        private const float BlockWidthFraction = 0.34f;
        private const float BlockHeightInBeds = 1.5f;
        private const float BedSlopeX = 0.09f;

        private const float BedSlopeZ = -0.06f;

        // Block dimensions are fractions of the tilted bed and joint spacing.
        private const float RoofHeight = 0.77f, RoofVariation = 0.16f;
        private const float JointWidth = 0.84f, WidthVariation = 0.14f;
        private const float JointDepth = 0.83f, DepthVariation = 0.15f;
        private const float MaxDip = 0.85f, MaxStrike = 0.42f;
        private const float FaceResistance = 1.42f, ResistanceVariation = 0.52f;
        private const float RoofTaper = 0.22f;
        private const float SideTaper = 0.315f;
        private const float MaxDisplacementFraction = 0.22f;
        private const float JoinSlopeLimit = 1.35f;

        public readonly struct Column
        {
            public readonly Vector3 top, bottom;
            public readonly Vector2 outward;
            internal readonly int pathId;
            internal readonly float distance;

            // Taper tips share one vertex. Keep every positive span joined to both ground edges.
            internal bool HasHeight => top.y > bottom.y;

            public Column(Vector3 top, Vector3 bottom, Vector2 outward, int pathId = 0, float distance = 0)
            {
                this.pathId = pathId;
                this.distance = distance;
                this.top = top;
                this.bottom = bottom;
                this.outward = outward;
            }
        }

        public sealed class Patch
        {
            public readonly List<(Vector3 a, Vector3 b, Vector3 c)> ground = new(3);
            public Column left, right;
        }

        public readonly Dictionary<int, Patch> patches = new();
        internal readonly List<(Vector3 local, int seed)> talus = new();
        internal readonly List<CliffRocks.Instance> rocks = new();
        internal readonly float water;
        public readonly int rows;
        internal readonly float phase;
        private readonly float step, displacement, bedThickness, blockWidth;
        private readonly int seed;
        private readonly int intervalCount;

        private readonly Vector2 origin;
        internal readonly CliffGroundSampler ground;
        private RockOccupancyMap occupancy;

        public bool HasWalls => patches.Count != 0;

        internal ContourSurface(CliffPlan cliffPlan, Vector2 origin, int intervals, float step)
        {
            this.origin = origin;
            this.step = step;
            intervalCount = intervals;
            displacement = cliffPlan.displacement;
            water = cliffPlan.water;
            bedThickness = cliffPlan.bedThickness;
            blockWidth = Mathf.Max(4 * step, cliffPlan.formationScale * BlockWidthFraction);
            seed = cliffPlan.seed;
            phase = (cliffPlan.seed & 1023) * 0.17f;
            rows = cliffPlan.rows;
            ground = new CliffGroundSampler(patches, intervalCount, step);
        }

        public static TerrainHeights Shape(TerrainHeights terrainHeights, CliffPlan cliffPlan, Vector2Int coord,
            float step)
            => CliffTerrainModifier.Shape(terrainHeights, cliffPlan, coord, step);

        internal (float low, float high) BuildPatches(float[,] heights, CliffSample[,] field)
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (float height in heights)
            {
                low = Mathf.Min(low, height);
                high = Mathf.Max(high, height);
            }

            for (int z = 1; z <= intervalCount; z++)
            for (int x = 1; x <= intervalCount; x++)
            {
                int key = 2 * ((z - 1) * intervalCount + x - 1);
                Vector3 a = Point(x, z), b = Point(x + 1, z), c = Point(x, z + 1), d = Point(x + 1, z + 1);
                Triangle(key, a, c, d, field[x, z], field[x, z + 1], field[x + 1, z + 1]);
                Triangle(key + 1, d, b, a, field[x + 1, z + 1], field[x + 1, z], field[x, z]);
            }

            return (low, high);

            Vector3 Point(int x, int z) => new((x - 1) * step, heights[x, z], (z - 1) * step);

            // Follow the warped rim, smoothing the turn at segment boundaries.
            // The padded samples give adjacent chunks the same gradient.
            Vector2 Outward(Vector3 vertex)
            {
                int x = Mathf.RoundToInt(vertex.x / step) + 1, z = Mathf.RoundToInt(vertex.z / step) + 1;

                return new Vector2(field[x + 1, z].SignedDistance - field[x - 1, z].SignedDistance,
                    field[x, z + 1].SignedDistance - field[x, z - 1].SignedDistance);
            }

            // Only edges spanning the selected path may split. Keep interpolation
            // canonical from high to low so both triangles produce identical vertices.
            bool Cut(Vector3 a, Vector3 b, CliffSample sampleA, CliffSample sampleB, out Column column)
            {
                column = default;
                if (sampleA.uphill == sampleB.uphill || sampleA.downhill == Vector2.zero ||
                    sampleB.downhill == Vector2.zero ||
                    sampleA.distance + sampleB.distance >
                    (sampleA.warpedPosition - sampleB.warpedPosition).magnitude + EdgeDistanceTolerance ||
                    Vector2.Dot(sampleA.downhill, sampleB.downhill) < MinimumNormalDot) return false;

                if (!sampleA.uphill)
                {
                    (a, b) = (b, a);
                    (sampleA, sampleB) = (sampleB, sampleA);
                }

                float distanceSum = Mathf.Max(MinimumDistanceSum, sampleA.distance + sampleB.distance);
                float edgeFraction = Mathf.Clamp(sampleA.distance / distanceSum, EdgeInset, 1f - EdgeInset);
                float halfDrop = Mathf.Lerp(sampleA.halfDrop, sampleB.halfDrop, edgeFraction);
                if (halfDrop < MinimumHalfDrop)
                    return false;

                Vector3 cutPoint = Vector3.Lerp(a, b, edgeFraction);
                cutPoint.y = Mathf.Lerp(sampleA.originalHeight, sampleB.originalHeight, edgeFraction);
                float depositDepth = Mathf.Lerp(sampleA.depositDepth, sampleB.depositDepth, edgeFraction);
                low = Mathf.Min(low, cutPoint.y - halfDrop + depositDepth);
                high = Mathf.Max(high, cutPoint.y + halfDrop);
                Vector2 direction = Vector2.Lerp(Outward(a), Outward(b), edgeFraction).normalized;
                // Never interpolate an arc length across the wrap of a closed contour.
                bool samePathSection = sampleA.pathId == sampleB.pathId &&
                                       Mathf.Abs(sampleA.pathDistance - sampleB.pathDistance) < MaxPathSteps * step;
                column = new Column(cutPoint + Vector3.up * halfDrop, cutPoint - Vector3.up * (halfDrop - depositDepth),
                    direction,
                    samePathSection ? sampleA.pathId : 0,
                    Mathf.Lerp(sampleA.pathDistance, sampleB.pathDistance, edgeFraction));

                return true;
            }

            void Triangle(int key, Vector3 a, Vector3 b, Vector3 c, CliffSample sampleA, CliffSample sampleB,
                CliffSample sampleC)
            {
                bool cutsAB = Cut(a, b, sampleA, sampleB, out Column columnAB);
                bool cutsBC = Cut(b, c, sampleB, sampleC, out Column columnBC);
                bool cutsAC = Cut(c, a, sampleC, sampleA, out Column columnAC);
                if (!cutsAB && !cutsBC && !cutsAC)
                    return;

                // Rotate in winding order so AB is always split, and AC is the second cut.
                if (cutsBC && !cutsAC)
                {
                    (a, b, c) = (b, c, a);
                    (columnAB, _, columnAC) = (columnBC, columnAC, columnAB);
                    (sampleA, _, _) = (sampleB, sampleC, sampleA);
                }
                else if (cutsAC && !cutsAB)
                {
                    (a, b, c) = (c, a, b);
                    (columnAB, _, columnAC) = (columnAC, columnAB, columnBC);
                    (sampleA, _, _) = (sampleC, sampleA, sampleB);
                }

                bool hasTwoCuts = (cutsAB && cutsBC) || (cutsBC && cutsAC) || (cutsAC && cutsAB);
                Patch patch = new();
                Vector3 nearAB = sampleA.uphill ? columnAB.top : columnAB.bottom;
                Vector3 farAB = sampleA.uphill ? columnAB.bottom : columnAB.top;
                if (hasTwoCuts)
                {
                    Vector3 nearAC = sampleA.uphill ? columnAC.top : columnAC.bottom;
                    Vector3 farAC = sampleA.uphill ? columnAC.bottom : columnAC.top;
                    patch.ground.Add((a, nearAB, nearAC));
                    patch.ground.Add((farAB, b, c));
                    patch.ground.Add((farAB, c, farAC));
                }
                else
                {
                    patch.ground.Add((a, nearAB, c));
                    patch.ground.Add((farAB, b, c));
                    columnAC = new Column(c, c, Vector2.zero);
                }

                patch.left = sampleA.uphill ? columnAC : columnAB;
                patch.right = sampleA.uphill ? columnAB : columnAC;
                patches.Add(key, patch);
            }
        }

        private static float PlaneExit(float p, float velocity, float radius, float taper)
        {
            return Mathf.Min((radius - p) / (taper + velocity), (radius + p) / (taper - velocity));
        }

        private float RockExit(Vector3 point, Vector2 outward, float amplitude)
        {
            // Start at the recessed bedrock. Each tilted bed contains staggered
            // blocks. Intersect planes within a block, then union the blocks.
            float x = point.x + origin.x - outward.x * amplitude;
            float z = point.z + origin.y - outward.y * amplitude;
            float u = (CliffPattern.Cosine * x + CliffPattern.Sine * z) / blockWidth;
            float v = (CliffPattern.Cosine * z - CliffPattern.Sine * x) / blockWidth;
            float deltaU = (CliffPattern.Cosine * outward.x + CliffPattern.Sine * outward.y) * amplitude / blockWidth;
            float deltaV = (CliffPattern.Cosine * outward.y - CliffPattern.Sine * outward.x) * amplitude / blockWidth;
            float blockHeight = Mathf.Max(BlockHeightInBeds * bedThickness, 2 * amplitude);
            float bedPosition = (point.y + BedSlopeX * x + BedSlopeZ * z) / blockHeight;
            float bedDelta = (BedSlopeX * outward.x + BedSlopeZ * outward.y) * amplitude / blockHeight;
            int layer = Mathf.FloorToInt(bedPosition);
            float furthestExit = 0;

            for (int bedIndex = layer; bedIndex <= layer + 1; bedIndex++)
            {
                float localHeight = bedPosition - bedIndex;
                float staggeredU = u + 0.5f * CliffSurface.Sample(seed, bedIndex);
                float staggeredV = v + 0.5f * CliffSurface.Sample(bedIndex, seed + 31);
                int firstBlockU = Mathf.FloorToInt(staggeredU), firstBlockV = Mathf.FloorToInt(staggeredV);
                for (int j = firstBlockV; j <= firstBlockV + 1; j++)
                for (int i = firstBlockU; i <= firstBlockU + 1; i++)
                {
                    int blockSeed = CliffPattern.CellSeed(seed, i, j, bedIndex);
                    float localU = staggeredU - i, localV = staggeredV - j;
                    float roof = RoofHeight + RoofVariation * CliffSurface.Sample(blockSeed, 11);
                    float extent = PlaneExit(localHeight, bedDelta, roof, RoofTaper);
                    if (extent <= furthestExit)
                        continue;

                    float width = JointWidth + WidthVariation * CliffSurface.Sample(blockSeed, 17);
                    extent = Mathf.Min(extent, PlaneExit(localU, deltaU, width, SideTaper));
                    if (extent <= furthestExit)
                        continue;

                    float depth = JointDepth + DepthVariation * CliffSurface.Sample(blockSeed, 23);
                    extent = Mathf.Min(extent, PlaneExit(localV, deltaV, depth, SideTaper));
                    if (extent <= furthestExit)
                        continue;

                    // The front plane controls burial, dip and strike independently
                    // of the joint planes. Its tilt can expose a small overhang.
                    float dip = MaxDip * CliffSurface.Sample(blockSeed, 29);
                    float strike = MaxStrike * CliffSurface.Sample(blockSeed, 37);
                    float resistance = FaceResistance + ResistanceVariation * CliffSurface.Sample(blockSeed, 43);
                    float faceExit = (resistance + dip * localHeight + strike * (localU - localV))
                                     / (1 - dip * bedDelta - strike * (deltaU - deltaV));
                    furthestExit = Mathf.Max(furthestExit, Mathf.Min(extent, faceExit));
                }
            }

            return Mathf.Min(furthestExit, 2);
        }

        public Vector3 WallPoint(Column column, int level)
        {
            if (level == 0 || !column.HasHeight)
                return column.bottom;

            if (level == rows)
                return column.top;

            float t = level / (float)rows;
            Vector3 point = Vector3.Lerp(column.bottom, column.top, t);
            if (displacement <= 0f)
                return point;

            float amplitude = Mathf.Min(displacement, (column.top.y - column.bottom.y) * MaxDisplacementFraction);
            float offset = (RockExit(point, column.outward, amplitude) - 1) * amplitude;
            // Clip against the two ground joins without rounding every block.
            float limit = JoinSlopeLimit * Mathf.Min(point.y - column.bottom.y, column.top.y - point.y);

            return point + new Vector3(column.outward.x, 0, column.outward.y) * Mathf.Clamp(offset, -limit, limit);
        }

        internal void IndexRocks()
        {
            if (rocks.Count != 0)
                occupancy = new RockOccupancyMap(rocks);
        }

        internal bool InsideRock(Vector3 local) => occupancy?.Contains(local) == true;

        internal Vector2 GridInfluence(int x, int z) => ground.GridInfluence(x, z);
        internal Vector2 GroundInfluence(Vector3 p, Patch patch) => ground.GroundInfluence(p, patch);
        internal Vector2 SampleGridInfluence(Vector3 local) => ground.SampleGridInfluence(local);
        public Vector2 SampleInfluence(Vector3 local) => ground.SampleInfluence(local);
        internal float FootprintHeight(Vector3 local, float[,] heights) => ground.FootprintHeight(local, heights);
        public bool TrySample(Vector3 local, out float height) => ground.TrySample(local, out height);

        public bool TryGround(Vector3 local, out float height, out Vector3 normal, out Vector2 weights)
            => ground.TryGround(local, out height, out normal, out weights);
    }
}