# Adaptive terrain

The Terrain Generator component owns the refinement settings. Use the Play Mode check below to inspect the active geometry.

| Distance in metres | Subdivisions | Interior spacing on a 2 m base grid |
| ---: | ---: | ---: |
| 5 | 4 | 0.125 m |
| 10 | 3 | 0.25 m |
| 20 | 2 | 0.5 m |
| 40 | 1 | 1 m |

Distance is measured to the closest point of a tile in XZ. The defaults use 8 m tiles with a smaller final strip at the chunk border. Look Ahead extends the request in the direction of travel. Hysteresis keeps a tile at its current level slightly longer as the viewer leaves. Each level subdivides the previous level. Adjacent tiles share the finer vertices up to the coarser of their two visible levels. Borders against unrefined terrain and split cliff triangles retain the original edges.

The budget covers the full triangles of visible detail tiles. The base terrain, fixed cliffs and rock meshes are separate. Planning reserves the full subdivision cost of a tile and the neighbours needed for its 2:1 transition. If that group exceeds the budget the planner retries at a lower level. The update limit counts tile updates including blend steps. Seam index changes are committed together before rendering and are separate from the per-frame tile upload limit. Each tile keeps one renderer across all levels. Profile draw calls as well as triangles when tuning the radii.

## Stitching

The stream connects tiles by world-space bounds, including remainder strips across chunks. Each side records which grid segments have an ordinary terrain face on both sides. Workers build those segments using deterministic world samples. The last subdivision stores alternate triangle connections so a finer tile can skip every other boundary vertex when its neighbour is one level coarser.

Each visible tile changes by one level at a time. Both ends of a pending blend must remain within one level of every neighbour. Interior vertices blend independently while common edge vertices keep the same positions. A missing chunk temporarily limits its neighbour along the border to level one. If a chunk loses its base mesh while a fine seam is active, the stream can restore the original meshes together and rebuild.

## Integration

Chunk meshes use the same distance thresholds on plain and cliff terrain. Distant meshes simplify ordinary ground and retain the original triangles around walls and permanent surface features. Near the viewer, smooth-shaded chunks can switch from the base renderer to adaptive tiles. MeshGenerator builds each tile directly from TerrainSurface on a worker. Each owns local vertices and indices, including permanent cells and walls. Only ordinary faces subdivide.

The original chunk mesh stays available for fallback and wall collision. The stream stages up to 48 hidden tile renderers per frame, then switches the entire region together. Revisiting a chunk requires only the surface and biome samples.

Relief is visual and seeded in world space. Set it to zero for a pure topology test. Collision, spawning and terrain height queries retain their original data. Larger traversable features should be generated in a shared physical surface before visual refinement.

## Shared ground

TerrainChunk publishes a TerrainSurface after height modifiers and cliff shaping. Sample in chunk-local XZ metres. Height returns ground elevation in metres, and Sample also returns the upward face normal. The stable grid uses the same diagonal as LOD0. At seams, heights match while adjacent triangle normals can differ. Queries beyond a chunk can use one cell of padding and clamp beyond it.

Ordinary collision uses LOD0 triangles even when the collision distance is selected by another LOD index. A physics-only grid can be generated before LOD0 arrives. Wall chunks use the stitched mesh for terrain collision. Cliff rocks use a separate mesh and collider owned by the chunk. Surface queries return ground beneath decorative rocks. Distant simplification and animated detail displacement affect rendering only.

## Persistent surface features

The Terrain Generator's Physical Surface settings are captured when a chunk is scheduled. They are independent of the camera, the visual refinement toggle and its upload budget. Set Cell Budget to zero to disable physical refinement. The default budget allows up to 160 cells per chunk. Each selected cell replaces two triangles with 20–32 triangles. Interior spacing is one quarter of the base interval (0.5 m on a 2 m grid). The automatic selector ranks bends and steep slopes. Rock Relief controls the seeded displacement of new samples in metres.

Selected cells share edge samples where they meet. At chunk boundaries and beside unselected cells the triangulation tapers to the existing edge. Render tiles, ground collision and placement queries use the same refined surface.

## Verification

With a running scene, wait until terrain loads and refinement settles, then run

```powershell
unity command script eval -- --file Tools/Terrain/CheckRefinement.cs
unity command script eval -- --file Tools/Terrain/CheckSurface.cs
unity command script eval -- --file Tools/Terrain/CheckPersistent.cs
```

Repeat near a chunk corner and after returning. The check compares the live render meshes with stream counters, checks planned and visible 2:1 balance, verifies seam masks and winding, and checks interior edge incidence including joins to the base mesh. It also checks that subdivided segments across chunk borders match exactly in world space. Toggle refinement off to verify the original terrain is restored.
