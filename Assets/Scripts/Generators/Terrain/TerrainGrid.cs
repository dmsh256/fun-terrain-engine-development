using System.Collections.Generic;
using Generators.Cliffs;
using Generators.MeshGenerator;
using UnityEngine;

namespace Generators.Terrain
{
    // Each tile owns local vertex indices from the first cell onwards.
    internal sealed class TerrainGrid
    {
        internal readonly TileGeometry[] tileGeometries;
        private readonly int columns, cells, stride;
        internal readonly float spacing;
        internal readonly Vector2 origin;
        internal readonly uint[] borders;
        internal const int West = 0, East = 1, South = 2, North = 3;
        internal static uint Side(int direction) => 255u << (8 * direction);

        internal TerrainGrid(TerrainSurface terrainSurface, int[,] biomes, Vector2 origin, int coarseStep = 0)
        {
            this.origin = origin;
            cells = terrainSurface.Cells;
            spacing = terrainSurface.Spacing;
            stride = coarseStep > 0 ? coarseStep : Mathf.Clamp(Mathf.RoundToInt(8f / spacing), 2, 8);
            columns = (cells + stride - 1) / stride;
            tileGeometries = new TileGeometry[columns * columns];
            borders = new uint[tileGeometries.Length];
            float size = cells * spacing;
            ContourSurface contourSurface = terrainSurface.Map.contours;
            CliffSurface cliffSurface = terrainSurface.Map.cliff;
            Dictionary<(Vector3, bool), Vector3> sums = new();
            Dictionary<(Vector3, bool), int> local = new();
            List<bool> wallVertices = new();
            bool[] keepFullResolution = coarseStep > 0 ? FindDetailedBlocks() : null;
            for (int key = 0; key < tileGeometries.Length; key++)
            {
                TileGeometry tile = tileGeometries[key] = new TileGeometry();
                local.Clear();
                int x0 = key % columns * stride, z0 = key / columns * stride;
                int x1 = Mathf.Min(cells, x0 + stride), z1 = Mathf.Min(cells, z0 + stride);
                if (keepFullResolution != null && !keepFullResolution[key])
                {
                    EmitCoarseBlock();
                    continue;
                }

                for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    if (terrainSurface.IsRefined(x, z))
                    {
                        PersistentSurface detail = terrainSurface.detail;
                        (int start, int end) range = detail.Range(x, z);
                        for (int i = range.start; i < range.end; i += 3)
                            Face(Physical(i), Physical(i + 1), Physical(i + 2));
                        
                        continue;
                    }

                    int a = Corner(x, z), b = Corner(x + 1, z);
                    int c = Corner(x, z + 1), d = Corner(x + 1, z + 1);
                    bool below = cliffSurface != null && z == cliffSurface.row - 2 &&
                                 x >= cliffSurface.first - 1 && x < cliffSurface.last - 1;
                    if (below)
                    {
                        int col = x + 1 - cliffSurface.first;
                        Vector3 leftRim = tile.positions[c], rightRim = tile.positions[d];
                        int Left(int row) => Vertex(cliffSurface.FacePoint(leftRim, col, row), true);
                        int Right(int row) => Vertex(cliffSurface.FacePoint(rightRim, col + 1, row), true);
                        Wall(Left, Right, cliffSurface.rows);
                        c = Vertex(cliffSurface.FacePoint(leftRim, col, 0));
                        d = Vertex(cliffSurface.FacePoint(rightRim, col + 1, 0));
                    }

                    Ground(0, a, c, d);
                    Ground(1, d, b, a);
                    
                    continue;

                    void Ground(int half, int i, int j, int k)
                    {
                        if (contourSurface != null &&
                            contourSurface.patches.TryGetValue((z * cells + x) * 2 + half, out ContourSurface.Patch cut))
                        {
                            foreach ((Vector3 u, Vector3 v, Vector3 w) in cut.ground) 
                                Face(Top(u), Top(v), Top(w));

                            Wall(Left, Right, contourSurface.rows);
                            
                            return;

                            int Right(int r) =>
                                Vertex(
                                    r == 0 || !cut.right.HasHeight
                                        ? cut.right.bottom
                                        : contourSurface.WallPoint(cut.right, r), true);

                            int Left(int r) =>
                                Vertex(
                                    r == 0 || !cut.left.HasHeight
                                        ? cut.left.bottom
                                        : contourSurface.WallPoint(cut.left, r),
                                    true);

                            int Top(Vector3 p) => Vertex(p, false, contourSurface.GroundInfluence(p, cut));
                        }

                        Face(i, j, k, !below);
                        if (below) 
                            return;
                        
                        if (half == 0 && x == x0) 
                            Mark(West, z - z0);
                        
                        switch (half)
                        {
                            case 0 when z == z1 - 1:
                                Mark(North, x - x0);
                                break;
                            
                            case 1 when x == x1 - 1:
                                Mark(East, z - z0);
                                break;
                        }

                        if (half == 1 && z == z0) Mark(South, x - x0);
                    }
                }

                continue;

                void EmitCoarseBlock()
                {
                    int col = key % columns, row = key / columns;
                    bool west = col == 0 || keepFullResolution[key - 1];
                    bool east = col == columns - 1 || keepFullResolution[key + 1];
                    bool south = row == 0 || keepFullResolution[key - columns];
                    bool north = row == columns - 1 || keepFullResolution[key + columns];
                    int a = Corner(x0, z0), b = Corner(x1, z0);
                    int c = Corner(x0, z1), d = Corner(x1, z1);
                    if ((!west && !east && !south && !north) || (x1 - x0 == 1 && z1 - z0 == 1))
                    {
                        Face(a, c, d);
                        Face(d, b, a);
                        return;
                    }

                    // Fan each side to a shared interior point. Keep every base
                    // sample along edges adjoining detailed blocks or other chunks.
                    Vector3 p = new((x0 + x1) * spacing * .5f, 0, (z0 + z1) * spacing * .5f);
                    p.y = terrainSurface.Height(p);
                    int center = Vertex(p, false, contourSurface?.SampleGridInfluence(p) ?? default);
                    EmitSide(x0, z0, 0, 1, z1 - z0, west, a, c);
                    EmitSide(x0, z1, 1, 0, x1 - x0, north, c, d);
                    EmitSide(x1, z1, 0, -1, z1 - z0, east, d, b);
                    EmitSide(x1, z0, -1, 0, x1 - x0, south, b, a);
                    
                    return;

                    void EmitSide(int x, int z, int dx, int dz, int length, bool full, int start, int end)
                    {
                        if (full)
                            for (int i = 1; i < length; i++)
                            {
                                int vertex = Corner(x + i * dx, z + i * dz);
                                Face(start, vertex, center);
                                start = vertex;
                            }

                        Face(start, end, center);
                    }
                }

                void Mark(int side, int bit)
                {
                    if (coarseStep == 0) borders[key] |= 1u << (8 * side + bit);
                }

                void Wall(System.Func<int, int> left, System.Func<int, int> right, int rows)
                {
                    int l = left(0), r = right(0);
                    for (int row = 1; row <= rows; row++)
                    {
                        int u = left(row), v = right(row);
                        if (l != u) Face(l, u, v, wall: true);
                        if (r != v) Face(v, r, l, wall: true);
                        l = u;
                        r = v;
                    }
                }

                int Physical(int i)
                {
                    Vector3 p = terrainSurface.detail.IndexedPoint(i, terrainSurface);
                    return Vertex(p, false, contourSurface?.SampleGridInfluence(p) ?? default);
                }

                int Corner(int x, int z) => Vertex(terrainSurface.Vertex(x + 1, z + 1), false,
                    contourSurface?.GridInfluence(x, z) ?? default);

                int Vertex(Vector3 p, bool wall = false, Vector2 weight = default)
                {
                    if (local.TryGetValue((p, wall), out int id))
                    {
                        tile.weights[id] = Vector2.Max(tile.weights[id], weight);
                        
                        return id;
                    }

                    id = tile.positions.Count;
                    local.Add((p, wall), id);
                    int x = Mathf.Clamp(Mathf.RoundToInt(p.x / spacing), 0, cells);
                    int z = Mathf.Clamp(Mathf.RoundToInt(p.z / spacing), 0, cells);
                    tile.positions.Add(p);
                    wallVertices.Add(wall);
                    tile.uv.Add(new Vector2(p.x, p.z) / size);
                    tile.tags.Add(wall ? Vector2.up : new Vector2(biomes[x + 1, z + 1], 0));
                    tile.weights.Add(weight);
                    
                    return id;
                }

                void Face(int a, int b, int c, bool adaptive = false, bool wall = false)
                {
                    List<int> list = adaptive ? tile.indices : tile.fixedIndices;
                    list.Add(a);
                    list.Add(b);
                    list.Add(c);
                    Accumulate(tile.positions[a], tile.positions[b], tile.positions[c], wall);
                }
            }

            // The padded ring supplies the other half of chunk-edge normals.
            // It contributes no rendered faces.
            for (int i = -1; i <= cells; i++)
            {
                Pad(i, -1);
                Pad(i, cells);
                if (i < 0 || i == cells) 
                    continue;
                
                Pad(-1, i);
                Pad(cells, i);
            }

            // Vertex flags follow tile order and each tile's local vertex order.
            int flagIndex = 0;
            foreach (TileGeometry tile in tileGeometries)
                foreach (Vector3 tilePosition in tile.positions)
                {
                    sums.TryGetValue((tilePosition, wallVertices[flagIndex++]), out Vector3 n);
                    tile.normals.Add(n.normalized);
                }

            foreach (TileGeometry tile in tileGeometries)
            {
                tile.ordinaryCount = tile.indices.Count;
                tile.indices.AddRange(tile.fixedIndices);
            }

            return;

            bool[] FindDetailedBlocks()
            {
                bool[] detailed = new bool[tileGeometries.Length];

                if (contourSurface != null)
                    foreach (int triangle in contourSurface.patches.Keys)
                    {
                        int cell = triangle / 2;
                        Keep(cell % cells, cell / cells);
                    }

                if (cliffSurface != null)
                    for (int x = cliffSurface.first - 1; x < cliffSurface.last - 1; x++)
                        Keep(x, cliffSurface.row - 2);

                if (terrainSurface.detail != null)
                    for (int z = 0; z < cells; z++)
                    for (int x = 0; x < cells; x++)
                        if (terrainSurface.IsRefined(x, z)) Keep(x, z);

                return detailed;

                void Keep(int x, int z) => detailed[z / stride * columns + x / stride] = true;
            }

            void Accumulate(Vector3 a, Vector3 b, Vector3 c, bool wall = false)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                Add(a);
                Add(b);
                Add(c);
                
                return;

                void Add(Vector3 p)
                {
                    sums.TryGetValue((p, wall), out Vector3 sum);
                    sums[(p, wall)] = sum + n;
                }
            }

            void Pad(int x, int z)
            {
                Vector3 a = terrainSurface.Vertex(x + 1, z + 1), b = terrainSurface.Vertex(x + 2, z + 1);
                Vector3 c = terrainSurface.Vertex(x + 1, z + 2), d = terrainSurface.Vertex(x + 2, z + 2);
                Accumulate(a, c, d);
                Accumulate(d, b, a);
            }
        }

        internal Rect Bounds(int key)
        {
            int x = key % columns * stride, z = key / columns * stride;
            return new Rect(origin.x + x * spacing, origin.y + z * spacing,
                Mathf.Min(stride, cells - x) * spacing, Mathf.Min(stride, cells - z) * spacing);
        }
    }
}
