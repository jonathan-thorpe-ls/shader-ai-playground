# Reactive Geometry - Review and Rework Proposals

Review of Phases 1-6 of the [Reactive Geometry overview](../Overview.md) against
the code in `ReactiveGeometry/Packages/com.sonosthesia.procgeo`, written on
2026-12-07 while Phase 6 was unfinished.

The review comes from reading the code and docs. No tests were run and no
scenes were opened, so the findings in section 4 are predictions to confirm,
not observed failures.

Code paths are in `ReactiveGeometry/Packages/com.sonosthesia.procgeo/`.

## 1. Summary

Phases 1-5 are broadly coherent. Phase 6 works as a demo, but it was built as
a second copy of the Phase 5 path system rather than an extension of it:
`BranchPathResource`, `BranchPathDeformationPipeline`, `IBranchPathDeformer`,
`BranchDeformerComponent` and `BranchPathDeformation.compute` duplicate their
Phase 5 equivalents. Removing that duplication is the main step needed to
finish Phase 6, and the rest of this document builds on it.

## 2. Phase 6 status against its definition of done

This table is the review snapshot taken before the rework. After R0-R10
(section 9) every item is met: the branch stack runs on the Phase 5 path
pipeline (#3, #8), branch attributes are generated once (#5), GPU tests drive
the shipping components including a thick-versus-tip test (#7, #11), presets
meet published budgets (#12, Phase 6 M7), and deformers have control slots
(#15). The vertex deformer stage runs after branch skinning, and dynamic
response uses the shared dynamic path mode.

| Item ([Phase 6 §15](Phase6-BranchingGraphs.md#15-definition-of-done)) | Status | Notes |
| --- | --- | --- |
| #1, #4: deterministic plan, stable IDs, children stay attached | Met | Attachment holds by construction in `ResolveBranchDepth` |
| #2: line/glyph and closed mesh from one plan | Met | `BranchGraphDebugOverlay` and the unified mesh |
| #3: branch paths reuse Phase 5 sampling and frame reconstruction | Not met | Reimplemented in a separate resource, pipeline and shader |
| #5: metadata generated once and available on the GPU | Partly met | Mesh vertices carry branch attributes, but path deformers read separate per-sample buffers because the attribute system has no path-sample domain |
| #6: deformation acts on the path, not final vertices | Met | |
| #7: lower and thicker branches respond less than tips | Partly met | Tested on the CPU plan only, not on GPU output |
| #8: single paths and branch paths share deformer implementations | Not met | `PathNoiseDeformer` cannot target branches; turbulence and attractor cannot target tubes |
| #9: deterministic, bounded, resettable | Met | |
| #10: inspectors and test scene | Met | |
| #11: topology, attachment, deformation, rendering, lifecycle tests | Partly met | GPU tests drive test doubles, not the shipping deformer components |
| #12: presets meet real-time budgets (M7) | Not started | |
| #13: closed, manifold mesh | Met | Tested |
| #14: no readback or topology rebuild at runtime | Met | Per-frame managed allocation still occurs (§3.5) |
| #15: audio drives branch path controls through Control Signals | Not met | No control slots exist for path or branch deformers |
| §8.4 dynamic mode | Not implemented | |
| Phase 5 vertex deformer stage after branch skinning | Not implemented | |

The Phase 6 "Implementation status" section claims more than the code
delivers. It describes "Phase 5-compatible" packed resources, but there is no
`PathSetResource`, and the package layout in §11 does not match the files.

## 3. Architectural problems across phases

### 3.1 Each phase added a mode, not a reusable stage

The Overview describes one flow: generator, attributes, controls,
simulation or deformation, render. The code has three separate paths:

- [`ProceduralMeshRenderer.Update`](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime.URP/ProceduralMeshRenderer.cs)
  takes the path pipeline for tube geometry and returns early, so simulation,
  fields and Phase 4 deformation sources never run on tubes.
- The generator is chosen by a hard-coded `GeneratorKind` enum, so branches
  needed a second host,
  [`ProceduralBranchRenderer`](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime.URP/ProceduralBranchRenderer.cs).
  Its generate, validate, readback and material code is copied from the first
  host.
- Each pipeline allocates its own base and final position buffers
  (`PathDeformationBuffers`, `BranchPathDeformationBuffers`). Meanwhile every
  `GeometryResource` always allocates the full simulation ping-pong state
  through `LiveStateBuffers`
  ([GeometryResource.cs](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Core/GeometryResource.cs)), even for
  path-only geometry that never simulates.

### 3.2 Deformers depend on pipeline internals

A deformer looks up a kernel inside the pipeline's compute shader by name,
every frame, and binds the pipeline's buffers by their string names (for
example
[`BranchTurbulenceDeformer.Record`](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime.URP/Authoring/BranchTurbulenceDeformer.cs)).
Adding a deformer therefore means editing the pipeline's shader, and porting
a deformer from paths to branches means rewriting it.

### 3.3 No shared HLSL

The package has no `.hlsl` include files. `SafeNormalize`, `SpatialFalloff`,
`Hash22`, `ValueNoise`, fBM and the 24-byte vertex strides are copied between
compute shaders. The Phase 1 risk table planned shared include files to
prevent this.

### 3.4 Most geometry is generated on the CPU

Only the icosphere is generated by compute shaders. The parametric and branch
meshes are built on the CPU, uploaded into temporary buffers (about 16 for a
branch mesh), then copied into the resource by dedicated kernels
(`ParametricCopy.compute`, `BranchGeometry.compute`). That extra layer exists
only to satisfy `IGeometryGenerator.Record(CommandBuffer, ...)`.

### 3.5 Per-frame allocation and scaling

Overview §2 and every phase forbid steady-state managed allocation, yet each
frame:

- `GeometryCommandScheduler.Record(command => ...)` allocates a closure in
  both deformation pipelines;
- `foreach` over `IReadOnlyList<T>` allocates an enumerator;
- deformers call `FindKernel` and use string property names.

Separately, `BuildPathFrames` in
[PathDeformation.compute](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Shaders/Resources/ProcGeo/PathDeformation.compute)
runs on a single GPU thread (`numthreads(1,1,1)`) over the whole path. This
is fine at current sizes but does not scale.

## 4. Likely correctness problems in Phase 6

All references are to
[BranchGeometryGenerator.cs](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime.Generators/Branches/BranchGeometryGenerator.cs)
and
[BranchPathDeformation.compute](../../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Shaders/Resources/ProcGeo/BranchPathDeformation.compute).

1. **Smooth-min makes branches thicker than planned.** `EvaluateDistance`
   folds every segment into a running smooth-min, including neighbouring
   segments of the same branch. Where the two distances are equal, smooth-min
   subtracts `k/4`, about 0.03 at the default 0.12 smoothing radius. On a
   twig of radius about 0.063 that is roughly a 50% bulge at each sample,
   giving a beaded profile. The result also depends on segment order.
   Smooth-min should apply only between different branches at junctions.
   This comes from the arithmetic, not from a measurement; a test comparing
   mesh radius with planned radius would confirm it.
2. **The grid is too coarse for twigs.** The default 0.08 cell against a tip
   radius of about 0.063 gives about 1.5 cells across the twig diameter.
   Nothing ties the cell size to the smallest radius.
3. **Skin binding ignores topology.** `BuildSkinBindings` binds each vertex
   to its 4 nearest samples by straight-line distance, from any branch. Where
   two unrelated branches pass close together, a vertex can bind to both, and
   the surface will tear once they deform.
4. **Branches stretch.** `AddBranchTurbulence` and `AddBranchAttractor` add
   position offsets perpendicular to the rest tangent, capped at 1.5 units.
   Bending by offset lengthens the branch. Two related issues:
   - `ResolveBranchDepth` adds the child's offset after the parent's
     rotation, but in the child's rest orientation, so the offset gains a
     component along the live tangent.
   - The attractor aims from rest positions, so it never re-aims as the
     branch moves.
5. **Generation cost grows badly.** Every grid point is evaluated against
   every segment with no spatial index, and new `List` and `HashSet` objects
   are allocated for every tetrahedron. The grid is capped at 4M samples.
   With `autoGenerate` enabled this makes Inspector editing slow.

## 5. Proposals

Ordered by payoff. P1, P2 and P6 are needed to meet the Phase 6 definition of
done; the others can follow.

### P1. Merge the path and branch stacks

A single path is a path set with one entry and no parent.

- One `PathSet` resource whose headers hold sample offset, sample count,
  closed flag, parent path, parent sample and depth.
- One pipeline: clear, path deformers, depth-ordered attachment (a single
  pass when there is no hierarchy), frames (one thread per path, with
  closed-seam correction), skinning, vertex deformers, normals, publish.
- One skin binding with N influences, each a sample index, weight and
  rest-local offset. The Phase 5 tube binding is the 2-influence case.
- Per-sample flexibility becomes an optional "response" input that defaults
  to 1, so every deformer works on tubes and branches.

This closes DoD #3, #5 and #8, gives branches the vertex deformer stage, and
removes most of the branch-specific code.

### P2. Make deformers self-contained

- Each deformer owns its kernel or shader file.
- The pipeline provides a helper such as
  `context.BindPathInputs(command, shader, kernel)`, so deformers never name
  pipeline buffers.
- Property and kernel IDs are cached once.
- Add shared includes: `ProcGeoCommon.hlsl`, `Noise.hlsl`, `Falloff.hlsl`,
  `VertexLayout.hlsl`, `PathFrames.hlsl`.

A further option is to describe deformers as data: a descriptor buffer
evaluated in one combined dispatch, which also bounds the dispatch count for
M7.

### P3. Bend branches by rotation instead of by offset

Deformers output per-sample bend angles, accumulated from root to tip as
rotations. Hierarchy attachment becomes the same accumulation carried across
branch boundaries. This keeps branch lengths fixed, lets the attractor act as
an aim constraint that converges, and maps stiffness naturally to
per-segment angle limits. Phase 5's `AddPathBend` already rotates.

A cheaper interim fix is a length-correction pass after the offsets
(follow-the-leader). Do one or the other before the hierarchy code grows
further.

### P4. One host component with a composable stage list

- Replace `GeneratorKind` and the second renderer with serialized generator
  settings (`[SerializeReference]` or a ScriptableObject).
- Build the pipeline from stages that declare their requirements, as
  Overview principle 5 already states.
- Allocate simulation and path state only when a stage needs it.

This also allows simulation on tubes and Phase 4 fields on branch meshes.

### P5. Accept CPU generation

Split the generator contract:

- CPU generators produce mesh and attribute data (Burst jobs), written
  straight into attribute and mesh buffers by one generic upload path;
- GPU generators keep recording commands.

This removes the copy kernels and temporary buffers. For the branch mesher:

- a spatial grid of segments, with distances evaluated only in a narrow band
  around the surface;
- smooth-min only between different branches;
- cell size validated against the smallest radius, or tubes swept per branch
  with only junctions meshed from the distance field;
- skin binding limited to the vertex's own branch and its neighbours at
  junctions, projected onto segments rather than nearest samples.

### P6. Generic control slots for deformers

Each deformer declares a table of controllable parameters, following the
`ControlSlotDefinition[]` pattern Control Signals already uses, so any
deformer can be driven by Control Signals. This closes DoD #15. Time should
come from a fixed-step clock rather than `Time.*` read in components.

### P7 (longer term). Represent a path as a line-topology `GeometryResource`

Path samples would then get the attribute system, CSR topology, validation,
graph distance (`DistanceFromRoot`), neighbour simulation (a dynamic path
mode through structural and bending edges) and the debug overlays without
new code. Skinning becomes a binding between two geometries.

This was the Phase 1 M8 plan ("line topology through the whole pipeline").
It is blocked only by the `NotSupportedException` that `GeometryResource`
throws for resources without mesh backing. P1 is a step in this direction.

## 6. Documentation fixes

- [Overview §15](../Overview.md) marks only Phase 1 complete;
  Phases 2 and 4 have no status section.
- [Phase 3](Phase3-FieldsOperatorsDebugging.md) refers to a "Phase 11" that
  does not exist.
- [Phase 6](Phase6-BranchingGraphs.md) §2.2 and DoD #15 send XR to Control
  Signals Phase 6, which is now Authoring Usability; XR has moved to
  [XR Interaction](../../XRInteraction/Overview.md).
- Phase 6's status section and §11 should list where the code departs from
  the plan instead of describing the plan as done.

## 7. Suggested order to finish Phase 6

1. P1: merge the path and branch stacks.
2. P2: self-contained deformers and shared includes.
3. Fix mesh problems 1-3 from section 4.
4. Point the GPU tests at the shipping deformer components, and add a GPU
   test showing that thick branches move less than tips.
5. P6: control slots.
6. M7: performance presets and budgets.

P3, P4, P5 and P7 can follow; P3 should come before more hierarchy work.

## 8. Branch mesh: ring-hull construction

Replaces the marching-tetrahedra mesher (section 4, problems 1-3 and 5).

1. **Tubes.** Each branch is swept as rings of `n` vertices, where `n`
   depends on the branch radius and is constant along the branch. Rings use
   the plan's transported frames, so ring vertex `k` sits at angle
   `2πk/n` in the (normal, binormal) plane. Quads between rings are split
   into two triangles.
2. **Cut-back.** At a junction, the parent's last ring and each child's
   first ring are moved back from the node until every ring's plane is a
   supporting plane of all the junction's rings, with a margin: every other
   ring lies strictly on the node side. Children always attach at the
   parent's last sample, so every junction is one incoming and 1-4 outgoing
   branches.
3. **Junction patch.** Take the convex hull of the incident rings, plus one
   apex per ring placed just outside the ring's centre. Remove every hull
   face that touches an apex. Because each ring plane is a supporting plane
   with a margin, every ring vertex is a hull vertex and each apex's faces
   are exactly that ring's polygon, so the hole left is the ring itself. The
   patch adds no vertices and closes against the tubes by construction.
4. **Caps.** Terminal tips and the root are closed with rings that shrink to
   a pole.
5. **Binding.** Every vertex is a ring vertex, bound to the two path
   samples either side of its ring with an offset in the blended frame (the
   Phase 5 rule). No binding crosses branches.

Limits: when sibling branches are nearly parallel, the cut-back needed grows
as `r / tan(angle / 2)`. The generator rejects settings where the cut-back
exceeds a fraction of a branch's length, instead of producing a bad mesh.

Tests: closed, manifold, two triangles per edge, positive volume, no
self-intersection, triangle aspect-ratio and edge-length bounds, ring radius
equals planned radius, and stress presets (1-4 children, small angles, large
radius ratios, short branches).

## 9. Implementation plan and log

Milestones run in this order. Each ends with the ProcGeo EditMode and
PlayMode suites passing in the running Editor.

| # | Milestone | Proposals | Status |
| --- | --- | --- | --- |
| R0 | Baseline test run | | Done: EditMode 85/85, PlayMode 8/8 |
| R1 | Shared HLSL includes; no behaviour change | P2 | Done: `ProcGeoCommon`, `VertexLayout`, `Noise`, `SpatialFalloff` includes; four shaders moved onto them |
| R2 | Unified path set: `PathSetData`, `PathSetResource`, N-influence skin binding with frame blending, one pipeline with hierarchy, twist, closed seams, dynamic mode and vertex stage; branch stack removed | P1 | Done: `PathPipeline.compute` + `PathClear.compute`; branch renderer, components and tests on the shared pipeline; Phase 5/6 scenes load unchanged (GUID-preserving renames) |
| R3 | Self-contained deformers: own kernels, `BindInputs`, cached IDs, zero-allocation recording; tests drive the real deformer code | P2 | Done: `PathDeformerOperations.cs` + `Deformers/*.compute`; `SteadyStateExecuteDoesNotAllocate` measures 0 bytes |
| R4 | Length preservation (follow-the-leader projection on open paths); attractor fixes | P3 | Done: `Inextensible` on branches by default; attractor aims from the previous base pose and settles without oscillating |
| R5 | CPU generator contract and generic upload; copy kernels removed | P5 | Done: `CpuGeometryData` / `CpuGeometryUpload` / `CpuGeometryGenerator`; `ParametricCopy.compute` and `BranchGeometry.compute` deleted; parametric and branch generators upload directly |
| R6 | Ring-hull branch mesher (section 8) with quality and stress tests | P5 | Done: `BranchRingHullMesher` + `ConvexHull3`; `BranchMeshQualityTests` (closed, oriented, genus 0, positive volume, no self-intersection, quality, ring radius, same-branch binding; 1-4 children, small angle, radius ratio, short, fine rings, full default). Cut-back budget: 75% at a branch start, end gets the rest above a 10% tube. `TreeBranchGenerator` sibling placement fixed (symmetric spread, golden-angle turn per node): the old placement put default siblings about 21 degrees apart and leaned every tree to one side |
| R7 | Single host component, generator settings, lazy simulation state; `ProceduralBranchRenderer` removed; scenes migrated | P4 | Done: `ProceduralMeshRenderer` holds `[SerializeReference] GeometryGeneratorSettings` (icosphere, parametric, branch tree). Path-bound geometry gets the path pipeline, other geometry the simulation (only when enabled) and fields (only when used). `BranchGraphDebugOverlay` became `PathDebugOverlay` (any path set). All 18 scenes migrated in place, GUIDs kept. Not done: simulation and path deformation on the same geometry; they still exclude each other |
| R8 | Control slots for path and vertex deformers | P6 | Done: every deformer component is a slot target (`procgeo.<deformer>.<parameter>`, float and Vector3, table in Control Signals `Manual.md` §7). Routed values override serialized fields without changing them and clear on disable. The host owns the deformer clock (`PathDeformationTime`, reset with the base pose); the field pulse uses the fixed-step simulation time; no component reads `Time.time`. Tested end to end with a compiled graph route |
| R9 | Paths as line-topology geometry (evaluated after R7) | P7 | Evaluated, deferred: see section 10 |
| R10 | M7 performance presets and measurements; documentation fixes (section 6) | | Done: `BranchTreePresets` (Small 7, Medium 21, Large 85 branches) with budgets in `BranchPerformanceTests` and results in Phase 6 M7: update 0.12-0.14 ms, 13-14 dispatches, 0 B steady-state allocation. Seed sweep found the Medium tree (4 children in 120 degrees) failed to mesh for half the seeds: Medium and the Phase 6 scene now use 180 degrees. Section 6 fixes applied; Phase 2/4 status sections added; generation errors shown in the host Inspector |

## 10. R9 evaluation: paths as line-topology geometry

Decision: **keep `PathSetResource`; do not move paths into `GeometryResource`
yet.** Revisit when one of the triggers below appears.

What line topology would need today:

- `GeometryResource` only supports mesh-backed triangle resources; anything
  else throws `NotSupportedException`. Lines need either a line submesh or a
  resource without a mesh.
- `TopologyBuilder` rejects non-triangle layouts, and the topology, normals
  and validation kernels index triangle corners. Each needs a line variant
  (two corners per primitive, no faces, no normals from faces).
- Skinning would become a binding between two resources. Today the skin
  binding indexes path samples directly.

What it would buy, measured against what exists after R1-R8:

| Promised benefit | Status without line topology |
| --- | --- |
| Attributes on path samples | Responses, distances and depth are per-sample arrays in `PathSetData`; branch attributes already reach the mesh through generation |
| CSR topology and graph distance | `DistanceFromRoot` is computed exactly on the CPU plan and stored as a mesh attribute |
| Validation | `PathSetData` validates ordering, parents and depth ranges on construction, which CSR validation would not express |
| Neighbour simulation on paths | The dynamic path integrator, follow-the-leader projection and closed-seam correction already run per path |
| Debug overlays | `PathDebugOverlay` draws any path set |

The path pipeline also depends on structure that CSR topology does not
carry: contiguous parent-first sample ranges, one dispatch per depth,
transported frames and pinned attachment samples. Those would sit beside the
line resource rather than in it, so the merge removes little code.

Triggers to revisit:

1. Paths rendered as lines without tubes (hair, cables, wireframe output).
   That needs a line-backed resource anyway.
2. Coupling between paths beyond parent attachment, such as springs between
   siblings or path-path collision. Neighbour simulation over line edges
   would then pay for itself.
3. Field operators (Phase 3/4) evaluated on path samples rather than on the
   skinned mesh.

Order of work if triggered: line-backed `GeometryResource` (line submesh) →
line variants of topology build and validation → `PathSetResource` as a view
over a line resource (frames and depth ranges stay CPU-built) → skin binding
between resources.

