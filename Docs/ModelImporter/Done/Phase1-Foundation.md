# Model Importer - Phase 1: Foundation

The first phase of the model importer: from nothing to models built in
Blender that the Reactive Geometry framework deforms, shades, animates and
breaks apart on the GPU. Planned, built and measured on 2026-12-08. **Done.**

The approach, the file format and everything that later phases build on are
in [Overview.md](Overview-2026-12-08.md). This document holds what belongs to phase 1
alone: its spikes and milestones, two pieces of design that were written
before the build and are now history, and the implementation log, which is
the authority on what the code does.

What phase 1 left in place:

| Area | Result | Log entry |
| --- | --- | --- |
| ProcGeo assemblies | Generators split from the manipulation pipeline, so the importer depends only on the pipeline | [M0](#m0-procgeo-split-2026-12-08) |
| File format | One `.rglb` per model, written by Blender's stock glTF exporter | [S1](#s1-what-the-stock-exporter-writes-2026-12-08) |
| Static models | Welded import, attributes with units and ranges, neighbour simulation and fields | [M1](#m1-static-welded-import-2026-12-08) |
| Skinned models | Bone chains become paths; every path deformer drives an imported model | [M2](#m2-path-skinned-import-2026-12-08) |
| Shading inputs | Static and dynamic per-vertex channels that Shader Graph reads | [M3](#m3-channels-2026-12-08) |
| Animation | Blender actions baked to clips and played as a pose that deformers add to | [M4](#m4-clip-playback-2026-12-08) |
| Pieces | Regions moved as rigid pieces, with per-region attributes | [M5](#m5-regions-2026-12-08) |
| Cost | Measured against Unity's skinned mesh renderer; fewer passes, skinned normals, skipping out of view, budgets | [M6](#m6-performance-2026-12-08) |

Fixture and demo models, all built by recipes in `Blender/recipes`: a welded
blob (M1), a tentacle and a branching coral (M2, M3), an animated tentacle
(M4), a fractured shell (M5). Demo scenes `01_ImportedBlob` to
`06_ImportedGrove` are in `Unity/Assets/Scenes/ModelImporter` (`ReactiveGeometry/Assets/TestScenes/ModelImporter`
when built, `Unity/Assets/TestScenes/ModelImporter` from 2026-12-15 until
the scenes were sorted by section later that day).

Section numbers given without a document name, here and in the log, refer
to [Overview.md](Overview-2026-12-08.md).

## 1. Spikes and milestones

Spikes first. They were small, and each settled a decision in the overview.

| Spike | Question | Settles |
| --- | --- | --- |
| S0 | Install Blender 5.2 LTS and the official MCP server; run code headless | **Done** (section 6.1). Still to do: one interactive call with a screenshot after restarting Claude Code |
| S1 | Export a small annotated, rigged, animated mesh with the installed exporter and dump the GLB: attribute names and types, `_POINT_ID`, face attribute splits, `extras`, joints, sampled animation, Geometry Nodes attributes | **Done**: option A, with the export settings in [the S1 entry](#s1-what-the-stock-exporter-writes-2026-12-08) |
| S2 | Read that GLB in Unity into `CpuGeometryData`, generate through the host, colourise an imported attribute | **Done** as part of M1 |
| S2b | Add a compute-written colour stream to a generated mesh and read it in Shader Graph | **Done** as part of M3: option A works with stock Shader Graph nodes |
| S3 | Bone chain to `PathSetData` and binding on one tentacle; compare with a polyline carrier | Bone chains **done** as M2. The polyline carrier was not built: nothing yet needs it |
| S4 | GPU and CPU time: skinned mesh renderer against the path pipeline at 10k, 100k and 500k vertices, for 1 and 10 objects | **Done** in M6: numbers in [the M6 entry](#m6-performance-2026-12-08) |

Milestones, each ending with tests, a demo scene and a log entry:

| # | Milestone | Depends on |
| --- | --- | --- |
| M0 | **Split ProcGeo.** Generators assembly, shared code extracted, host and Inspector freed of generator types, scenes load unchanged, all existing tests pass. **Done** | Phase 6 changes landed |
| M1 | **Static import. Done.** Profile v1, Python package, first recipes, reader, asset, settings, welded mode, import report. An imported blob with stiffness and mass attributes runs the simulation and fields; its attributes show in the debug overlay | M0; G2, G3, G4 |
| M2 | **Path-skinned import. Done.** Bone chains to paths and binding, skeleton as structure only. An imported plant is driven by the existing path deformers and their control slots. Parity test against a procedural tube | M1 (G6 turned out not to be needed; it moves to M6) |
| M3 | **Channels. Done.** Static and dynamic streams, vertex effects, skinned sample values, a Shader Graph sample with audio-driven glow | G5 |
| M4 | **Clip playback. Done.** Pose layer, import-time clip bake, clip player with control slots; deformers layered on an animated fixture | M2 |
| M5 | **Regions. Done.** Region tables, per-region attributes, a stage that moves each region as a rigid piece, and a fractured-shell fixture | M1 |
| M6 | **Performance. Done.** Fused skin path, skinned-normals mode (G6), visibility gating, budgets for imported presets. No batching | S4 |
| Later | **Points and render vertices** (UV seams, hard edges, several materials), together with support for hand-modelled `.blend` files and a more tolerant preflight | G1 |
| Unscheduled | Matrix-palette skin, morph targets, simulation on skinned models | |

The two rows that were not scheduled in phase 1 are picked up or parked in
[Overview section 11](Overview-2026-12-08.md#11-phases).

## 2. Design written before the build

Kept for its reasoning. The log in section 3 of this document says what was
built instead.

### 2.1 Splitting ProcGeo (the plan for M0)

Generators and the manipulation pipeline share `Sonosthesia.ProcGeo.Runtime`
today. The split happens before any importer code, so the importer never
sees a generator type.

```text
Sonosthesia.ProcGeo.Runtime          core: resource, attributes, topology,
   ^        ^         ^              simulation, fields, paths, scheduling,
   |        |         |              CPU upload, generator contract
   |        |    Sonosthesia.ModelImporter.Runtime
   |   Sonosthesia.ProcGeo.Generators       icosphere, parametric, branches
Sonosthesia.ProcGeo.Runtime.URP             host, authoring components, debug
```

- **The core keeps the name `Sonosthesia.ProcGeo.Runtime`.** Generators move
  out to a new `Sonosthesia.ProcGeo.Generators` assembly in the same package.
  Everything that stays keeps its assembly name, and shader include paths
  and `Resources` paths do not change.
- **What moves:** `IcosphereGenerator`, `IcospherePlan`,
  `ParametricGeometryGenerator`, the whole `Branches` folder, and the three
  concrete settings classes. `IGeometryGenerator`, the
  `GeometryGeneratorSettings` base class and `CpuGeometry.cs` stay: they are
  the contract the importer implements.
- **The one reference from core to generators** is
  `PathSetData.FromBranchPlan`. It becomes a factory beside
  `BranchGraphPlan`.
- **Host.** `ProceduralMeshRenderer` names generator types in its default
  settings and in convenience members (`SetIcosphereSettings`,
  `SetParametricSettings`, `SetBranchSettings`, `Frequency`, `Radius`,
  `BranchPlan`). Call sites switch to `SetGeneratorSettings` and to casting
  `Generator`, so the host knows only the contract. The Inspector's
  generator-specific code moves to a generators editor assembly, and its
  menu is built with `TypeCache` (G8).
- **Serialized data.** The 18 scenes hold 24 managed references that name
  the settings classes with `asm: Sonosthesia.ProcGeo.Runtime` (11
  icosphere, 12 parametric, 1 branch tree). A `MovedFrom` attribute naming
  the old assembly on each class should let them load unchanged. Confirm on
  one scene first; the fallback is the migration recipe used in Rework R7.
- **Common code to extract into the core** while moving things:
  - construction of transported rest frames that matches the resolve kernel.
    The tube generator (`BuildTubeFrames`) and the branch planner
    (`BuildFrame`) each have a private version, and the importer needs the
    same rule (section 8.2);
  - unique-edge and degree counting from a triangle list. Generators know
    their counts analytically; an importer does not.
- **Timing.** The `Branches` folder has uncommitted changes from the Phase 6
  session. The split waits until those land.

### 2.2 Performance expected before spike S4

Before M6 nothing had been measured for imported meshes. The existing
measurement was the branch-tree presets in
[Phase 6 M7](../../ReactiveGeometry/Done/Phase6-BranchingGraphs.md): 0.12 to 0.14 ms
CPU per update, 13 to 14 dispatches, no steady-state allocation. GPU time has
not been measured in any phase.

Expected, before spike S4:

| Aspect | Skinned mesh renderer (GPU skinning) | Path pipeline today | Closing the gap |
| --- | --- | --- | --- |
| Per-vertex skin arithmetic | Four weighted matrix transforms | Four weighted frame reads, one orthonormalisation, one offset | Comparable as it is |
| Passes over the vertices | One | Five or more: skin, clear, deformers, compose, normals, publish | A fused skin-and-publish kernel when no vertex deformer is active |
| Normals | Skinned with the position | Recomputed from incident faces, the most expensive pass | Skinned-normals mode (G6) |
| Dispatches per object | One per mesh and per active blend shape; shared across renderers in the batched mode, which is Unity 6's default and applies from three batchable meshes per frame | 6 + hierarchy depth + deformers | Not planned: batching is out of scope for now |
| Skeleton evaluation | CPU transform hierarchy and animation | On the GPU, per path | Already an advantage when motion is procedural |
| Culling | Skips offscreen renderers | Runs every frame | Gate updates on renderer visibility |
| Motion vectors | Provided | Previous positions are reserved, not wired up | Shader Graph's custom motion-vector output, fed with current minus previous position; a separate spike, already noted in the framework overview |

Expectation: on a par for a few to a few tens of objects once the fused path
and skinned normals exist, and behind for crowds, which are not a target.
Unity publishes no skinning benchmarks, so S4 is the only way to know.

The measurements are in [M6](#m6-performance-2026-12-08).

## 3. Implementation log

What was built, in order. Where this log and the design in
[Overview.md](Overview-2026-12-08.md) disagree, the log describes the code.

### M0: ProcGeo split (2026-12-08)

`com.sonosthesia.procgeo` now has four runtime-side assemblies:

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Runtime` | `Runtime` | The core, unchanged in name. It no longer contains or names a generator |
| `Sonosthesia.ProcGeo.Generators` | `Runtime.Generators` | Icosphere, parametric and branch generators, their three settings classes, `Icosphere.compute`, and `BranchGraphPlan.ToPathSetData` (was `PathSetData.FromBranchPlan`) |
| `Sonosthesia.ProcGeo.Runtime.URP` | `Runtime.URP` | The host. It references the core only |
| `Sonosthesia.ProcGeo.Generators.Editor` | `Editor.Generators` | The parametric settings' Inspector section |

- **Serialized scenes load unchanged.** The settings classes carry
  `[MovedFrom(false, sourceAssembly: "Sonosthesia.ProcGeo.Runtime")]`.
  Checked by opening one scene per class (icosphere, parametric gallery,
  branch tree): every host resolved its settings in the new assembly, had no
  missing managed references, and generated. No scene file was rewritten.
- **Host API.** `SetIcosphereSettings`, `SetParametricSettings`,
  `SetBranchSettings`, `Frequency`, `Radius`, `BranchPlan` and `BranchCount`
  are gone. Use `SetGeneratorSettings(new XxxGeneratorSettings(...))`, cast
  `GeneratorSettings` or `Generator`, and `PathCount` for the number of
  paths.
- **A new host has no generator.** The default used to be an icosphere,
  which the host can no longer name. A host without settings reports
  "No generator is assigned." and renders nothing; the Inspector's menu
  starts at **None**. Code that relied on the default now sets icosphere
  settings explicitly (four test files and one demo builder did).
- **Inspector.** The generator menu lists every concrete
  `GeometryGeneratorSettings` found by `TypeCache` (gap G8). A settings
  class gets default fields unless an assembly supplies a
  `GeneratorSettingsSection` for it.
- **Shared code, partly deferred.** Unique-edge counting went into the core
  as `TriangleTopology.Analyse` (with M1, which needed it). Rest-frame
  construction was left where it was: the two generators build frames in
  different ways and neither is the rule the resolve kernel applies, so the
  shared version is written with M2, from the kernel.
- **Tests.** ProcGeo EditMode before and after: the same 14 failures, all in
  branch meshing (`BranchMeshQualityTests`, one `BranchPerformanceTests`
  budget, one `Phase6BranchGraphTests` case) and present before the split.
  PlayMode: 9 of 9.

### S1: what the stock exporter writes (2026-12-08)

[Blender/spikes/s1_export_roundtrip.py](../../../Blender/spikes/s1_export_roundtrip.py)
builds an annotated, rigged, animated tentacle, exports it with the
installed exporter (5.2.42) and reads the GLB back. Every assumption in
sections 4 and 5 that was read from source held when run:

| Question | Result |
| --- | --- |
| Custom attributes | Only names starting with `_`, upper-cased. Point, face and corner domains are written; edge domain is dropped |
| Types | Everything is 32-bit float: `FLOAT`, `INT` and `BOOLEAN` as scalars, `FLOAT2` as VEC2, `FLOAT_VECTOR` as VEC3, `FLOAT_COLOR` and `QUATERNION` as VEC4. Integers round-trip exactly |
| Vertex order and splitting | 106 points became 139 file vertices, reordered. `_POINT_ID` recovered the welded mesh exactly (points, triangles, edges) and positions matched after the Y-up conversion |
| Face attributes | Split vertices so that every triangle has one value |
| Custom vectors | Written unconverted, in Blender's axes |
| Extras | A nested dictionary on the mesh arrives as a JSON object. Properties on data bones arrive on joint nodes; properties on pose bones do not |
| Skin | Joints parent-first; non-deforming bones left out with `export_def_bones`; four float weights per vertex summing to one; a child joint sits at `(0, length, 0)` in its parent |
| Animation | One glTF animation per action, named after it. With size optimisation off, every channel has one LINEAR key per frame, including translation and scale for every joint. Time starts at frame 1 unless `export_anim_slide_to_zero` is on |
| Geometry Nodes attributes | Exported when modifiers are applied on export, not otherwise |
| Surprise | With default settings the active colour attribute is also written as a normalised 16-bit `COLOR_0`. The profile turns vertex colour export off |

Decision: **option A**, the stock exporter. The profile's export options
are the `EXPORT_OPTIONS` table in
[export.py](../../../Blender/sonosthesia_rgeo/export.py).

### M1: static welded import (2026-12-08)

**Blender** (`Blender/`, see its README): the `sonosthesia_rgeo` package
(schema, attribute IO, measures, preflight, export with read-back check),
the `blob` recipe, `build.py`, and 14 headless tests.

**Unity**: the `com.sonosthesia.modelimporter` package.

| Piece | Where | Notes |
| --- | --- | --- |
| GLB container and profile reader | `Format/GlbContainer.cs`, `ModelReader.cs` | No Unity engine reference. Rejects, with a reason: non-GLB, wrong profile, required extensions, several primitives, sparse accessors, a transformed mesh node, an undescribed `_` attribute, a described attribute that is absent, a vector without a kind |
| Neutral document | `Format/ModelDocument.cs` | Arrays in the file's own conventions |
| Bake | `Editor/ModelBaker.cs` | Space conversion, welding by point id, per-triangle regions, attribute mapping, topology and manifest checks. Returns the content or throws with the reason |
| Asset | `Runtime/ReactiveModelAsset.cs`, `ReactiveModelContent.cs` | Welded arrays, attributes, the render vertices and weld map (kept for the later split mode), and the import report |
| Host integration | `Runtime/ImportedModelGeneratorSettings.cs` | Appears in the host's generator menu as **Imported Model** |
| Importer | `Editor/ReactiveModelImporter.cs` | `.rglb`. A rejected file still produces an asset whose report holds the error, and a host using it reports that error |
| Reimport | `Editor/ReactiveModelReimportHook.cs` | Hosts in open scenes regenerate when their model is reimported |
| Inspector | `Editor/ReactiveModelAssetEditor.cs` | Counts, attribute table, warnings |

Conventions fixed in code and tests:

- **Axes.** Blender `(x, y, z)` becomes Unity `(-x, z, -y)`: Blender's front
  (-Y) is Unity's forward, and up stays up. The standard streams arrive in
  glTF space and are mirrored in X; custom vectors of kind `direction` or
  `position` arrive in Blender's axes and get the full conversion. The two
  routes are tied together by a test (a swirl field built from positions in
  Blender must still match the positions in Unity).
- **Winding and tangents.** The mirror reverses orientation, so two corners
  of each triangle are swapped and the tangent's handedness sign is negated.
- **Welding.** A point takes its position and UV from its first file vertex
  and the average of its normals. The report counts points on a UV seam and
  points on a hard edge, and says what was lost.
- **Roles.** `Mass` and `DeformationWeight` fill the pipeline's standard
  streams. `RegionId` becomes per-triangle regions. Other attributes become
  extra attributes; ids the pipeline computes itself (curvature, boundary
  weight and so on) are refused.

**Framework changes** in `com.sonosthesia.procgeo`:

| Gap | Change |
| --- | --- |
| G2 | `TriangleTopology.Analyse`: unique, boundary, non-manifold and inconsistently oriented edges, degenerate triangles and unused vertices, counted on the CPU. The importer refuses what the GPU validation would refuse, and names the element |
| G3 | `CpuGeometryData.AddAttribute(descriptor, array)` for any format and domain, with `Vector2/3/4` per-vertex overloads |
| G4 | `AttributeDescriptor.Metadata` (unit, range, producer), optional. `ProceduralMeshRenderer.SetDebugAttribute(id)` uses the declared range |
| G8 | Done with M0 |

**Demo.** `Assets/Scenes/ModelImporter/01_ImportedBlob.unity`, built by
the menu **Sonosthesia > Model Importer > Create Imported Blob Demo**: the
2562-point blob under the neighbour simulation, with a graph pulse from its
base and buttons that colour it by each imported scalar. Checked in Play
mode: no invalid simulation values, live motion within the displacement
limit, no console errors.

**Tests.** `Sonosthesia.ModelImporter.Tests.EditMode`: 26, all passing
(reader, baker, schema agreement with the Blender package, and host
generation through GPU validation with a simulation step). ProcGeo gained
six tests for `TriangleTopology` and the new `CpuGeometryData` overloads.

Departures from the design, and things to know:

- `Sonosthesia.ModelImporter.Runtime` does not reference `Format`. The
  format assembly is Editor-only, so the runtime asset holds plain Unity
  arrays and knows nothing of GLB.
- The standard `Mass` and `DeformationWeight` streams carry no range or unit
  in the layout; only extra attributes have metadata. The demo colours mass
  over the extent of its values.
- The host still creates its own URP Lit material. Keeping an authored
  material is gap G5, with the channel work in M3.
- Only welded import exists. A model with meaningful UV seams or hard edges
  imports, with warnings, but renders with smeared UVs and smooth edges.
- The interactive MCP bridge is still unexercised (S0). Everything so far
  ran in headless Blender, which needs no bridge.

### M2: path-skinned import (2026-12-08)

A model with an armature now imports with paths and a binding, and the
existing path deformers and their control slots drive it. The skeleton is
structure only: clips are M4.

**Blender.** Two new modules and two recipes (details in
[Blender/README.md](../../../Blender/README.md)):

| Piece | Where | Notes |
| --- | --- | --- |
| Chains to bones | `sonosthesia_rgeo/paths.py` | A recipe describes a skeleton as named polylines (`Chain`); `build_armature` makes one bone per segment and writes the bone properties; `proximity_weights` and `bind` weight a surface to it |
| Tubes | `sonosthesia_rgeo/shapes.py` | Ring-and-cap tubes along a polyline, with the frame convention Unity uses |
| Preflight | `validate.py` | Armature rules: no object transform, one Armature modifier, no bone under 0.1 mm, deforming parents only, no forked chain, responses in 0 to 1, every point weighted |
| Export | `export.py` | Skin options added to the profile; the read-back check requires one skin, `JOINTS_0`, `WEIGHTS_0`, no second influence set and a length on every joint |
| Recipes | `recipes/tentacle.py`, `recipes/coral.py` | Tentacle: one chain of 14 bones. Coral: 9 chains, 34 bones, 13330 points |

**Profile additions.** The manifest gains `joints`. Each joint node carries
`rgeo_length` (glTF stores only bone heads), `rgeo_chain`, `rgeo_response`
(the response at the bone's tail) and, on the first bone of a chain,
`rgeo_head_response`. The primitive carries `JOINTS_0` and `WEIGHTS_0`, four
influences. The reader refuses a second influence set, joints given as
matrices, scaled joints, a missing or non-positive length, a response
outside 0 to 1, and negative or non-finite weights.

**Unity.**

| Piece | Where | Notes |
| --- | --- | --- |
| Skin in the neutral document | `Format/ModelDocument.cs`, `ModelReader.cs` | Joints with parent, translation, rotation, length, chain and responses; four indices and weights per file vertex |
| Bones to paths | `Editor/PathBaker.cs` | The rules below |
| Baked paths | `Runtime/ImportedPathSet.cs` | Serialized arrays in the asset; `CreatePathSet` and `CreateSkinning` build the framework's `PathSetData` and binding |
| Host integration | `Runtime/ImportedModelGeneratorSettings.cs` | Path-bound when the model has paths and **Use Paths** is on. **Preserve Length** sets the inextensible flag. The path deformation limits are fields of the settings |
| Import option | `Editor/ReactiveModelImporter.cs` | **Samples Per Bone** (1 to 16) divides each bone into several path segments. Importer version 3 |
| Rest frames | ProcGeo `Runtime/Paths/PathFrames.cs` | The resolve kernel's frame rule on the CPU (the shared code deferred from M0) |

Conventions fixed in code and tests:

- **Chains.** A run of bones is one path: the head of the first bone and
  the tail of every bone are its samples. A child continues its parent's
  path when it has the parent's `rgeo_chain` name, or, in a file without
  chain names, when it is the only child. Every other child starts a new
  path attached at the parent bone's tail, which may be a sample in the
  middle of the parent's path. This replaces "a bone with several children
  ends a path" in section 8.2: a trunk can carry on past a branch.
- **Order.** Paths are emitted breadth first, which gives the parent-first,
  non-decreasing depth order `PathSetData` requires.
- **Offset children.** A child that does not start at its parent's tail
  gets a first sample at the attachment point and a second at its own head.
- **Rest frames.** `PathFrames.Build` applies the kernel's rule (central
  difference tangents, the normal carried along the path from the first
  sample). Only the roll of a path's first bone is used, as the seed of
  that normal. The roll of later bones is ignored without a warning.
- **Weights.** For each influencing bone the point is projected onto the
  bone's axis, clamped to the bone, and the weight is shared between the
  two samples around it. The four largest sample weights are kept and
  normalised. The report counts points that lost any weight, and warns only
  when a point lost more than 15%.
- **Branch bases bind to the parent.** Where a branch's first bone starts
  on its parent's path, weight that falls at the bone's head goes to the
  parent's sample at that position, not to the branch's own first sample.
  The two samples coincide, but the branch's one takes the branch's frame,
  and the parent's surface around the junction sheared when it was bound
  to that. Section 8.2 does not have this rule.
- **Response.** Each sample takes the response of the bone end it sits on,
  interpolated inside a subdivided bone.

**Parity.** `ImportedTube_DeformsLikeAProceduralTube` builds the same tube
twice, 16 segments by 12, once with the framework's line-tube generator and
once in Blender (`fixture_tube`), and applies bend, wave and twist to both.
Surface positions agree within 1e-3 at rest and deformed. Rest pose is
reproduced within 1e-5, and the first small contribution moves the surface
by less than 1e-3, so the rest frames match the kernel's.

**Demo.** `Assets/Scenes/ModelImporter/02_ImportedCoral.unity`, built by
**Sonosthesia > Model Importer > Create Imported Coral Demo**: the coral
with bend and wave deformers and the tentacle with bend and twist, driven
through a control graph from a Timeline curve track. Checked in Play mode at
the two extremes of the sway: no console errors or warnings, no control
route problems, finite path motion, and every triangle edge of the coral
between about 0.45 and 1.5 times its rest length (0.03 to 2.1 before the
response change described below). The measure is a script that reads the
final positions back and compares edge lengths with the asset's rest
positions; screenshots alone misled, because a branch swinging in front of
the trunk looks like a tear.

**Tests.** `Sonosthesia.ModelImporter.Tests.EditMode`: 45, all passing (19
new: path baking, skinned files and malformed skins in the reader, and
host tests for rest pose, first-contribution continuity, response, the
branching fixture and tube parity). Blender: 25 headless tests, all
passing. ProcGeo EditMode: 143, with six new `PathFramesTests` passing and
the same 14 branch-meshing failures as before. In the last full run two
more failed, `BranchPerformanceTests.Small` and `.Large`. They are
wall-clock budgets on branch meshing, which this milestone did not touch
(its sources were last changed in M0, and both passed after that); the
Editor was running slowly at the time (a domain reload took 225 s, and
the same test measured 627 ms and then 1373 ms minutes apart). Rerun them
on a fresh Editor before reading anything into them. ProcGeo PlayMode
tests were not rerun for M2.

Departures from the design, and things to know:

- **G6 was not needed and is not done.** Normals are still recomputed from
  faces after skinning. A skinned-normals mode saves time but changes no
  behaviour, so it moves to M6.
- **Spike S3 was folded in.** The bone-chain half is this milestone. The
  polyline carrier was not built or compared; nothing so far needs paths
  denser than an armature gives, and **Samples Per Bone** covers smoothness.
- **No radius on bones.** Section 8.2 mentions one. Nothing in the
  framework reads a path radius for an imported surface, so none is
  written; `BranchRadius` is an ordinary point attribute.
- **A branch's response is relative.** An attached path already follows its
  parent, and a deformer's contribution is added on top, scaled by the
  sample's response. With a response that carried on from the parent's
  value, each branch of the coral kinked at its base and the surface there
  stretched to twice its length. The coral's chains now each start at zero.
  This is authoring guidance, in the Blender README; the importer does not
  check it.
- **Bend compounds over levels.** The bend deformer rotates every sample
  about one pivot, so a twig moves with its branch, which moves with the
  trunk, and then adds its own rotation. The demo's 9 degrees at the control
  moves the coral's tips by more than a third of its height.
- **Coral surface.** The Skin modifier pinched wherever three branches met,
  visibly at rest. The recipe builds one closed tube per chain and fuses
  them with a voxel remesh, then checks that the result is a single closed
  surface without handles (V - E + F = 2), which catches a twig growing
  back into the trunk.
- **Where bones crowd, weight is lost.** A point near a junction of several
  branches can be shared by more than four samples. The coral puts one
  branch on each trunk point for that reason.
- **Frame-blend skin, not Blender's.** Posing the armature in Blender only
  approximates what Unity does with the same bones. Where a point blends
  two samples whose tangents nearly oppose, the blended frame is poorly
  conditioned; no fixture does this, and the importer does not detect it.
- **No simulation on a path-driven model** (gap G7). The demo hides its
  impulse button for such a host.

### M3: channels (2026-12-08)

A mesh can now carry per-vertex values for its material beside position and
normal, the host keeps a material you assign, and components write those
values on the GPU every frame. This closes gap G5 and spike S2b. Most of it
is in ProcGeo and works for any generator; the importer adds only the
mapping from a model's attributes.

**What a channel is.** A named run of one to four float components in a
spare vertex attribute of the mesh. Four attributes (slots) are offered,
each four floats wide:

| Slot | Shader Graph node | HLSL semantic |
| --- | --- | --- |
| `Color` | Vertex Color | `COLOR` |
| `TexCoord1`, `TexCoord2`, `TexCoord3` | UV, channel UV1 to UV3 | `TEXCOORD1` to `TEXCOORD3` |

A channel is **static** (uploaded once when the geometry is generated) or
**dynamic** (cleared and rewritten every frame). The generator declares
static channels and the host declares dynamic ones.

Conventions fixed in code and tests:

- **A slot is all static or all dynamic.** Static slots share mesh stream 2
  and dynamic slots share the stream after it (2 when there are no static
  slots), so the per-frame work touches one buffer. Streams 0 and 1 are
  unchanged. Within a stream, slots are laid out in the order of the table.
- **No copy.** Channel effects write straight into the mesh's vertex buffer
  from compute, as positions and normals already were.
- **Blend rule.** Each effect names a channel and a blend: `Replace`, `Add`
  or `Maximum`. The dynamic stream is cleared to zero, then effects run in
  the order they registered. Each effect also has a four-component value
  that scales what it writes: a colour for a three-wide channel.
- **Problems are reported, not thrown.** An effect naming a channel that is
  not declared, a static one, or one that needs paths on a host without
  them, is skipped and listed in `ProceduralMeshRenderer.ChannelProblems`
  and in both Inspectors. The other effects keep running. Declarations that
  overlap, repeat a name or mix rates in a slot stop generation with a
  message that names the channel.
- **No allocation per frame.** `Host_ChannelStep_DoesNotAllocate` holds the
  host's channel step at 0 bytes.

**ProcGeo.**

| Piece | Where | Notes |
| --- | --- | --- |
| Layout | `Runtime/Channels/ChannelLayout.cs` | `ChannelSlot`, `ChannelRate`, `ChannelBlend`, `ChannelDeclaration`, `ChannelLayout` (placement, strides, offsets, the rejections above). `GeometryLayout` carries one |
| Mesh | `Runtime/Core/GeometryResource.cs` | Adds the vertex attributes and the two channel streams when the layout has channels; a layout without channels makes the mesh it made before |
| Static upload | `Runtime/Generators/CpuGeometry.cs` | `CpuGeometryData.AddStaticChannel(declaration, values)`; uploaded with the rest of the geometry |
| Pipeline | `Runtime/Channels/ChannelPipeline.cs` | `IChannelEffect`, `IChannelEffectHost`; clears the dynamic stream and records each effect |
| Effects | `Runtime/Channels/ChannelEffectOperations.cs`, `Shaders/Resources/ProcGeo/Channels/ChannelEffects.compute`, `Shaders/Includes/Channels.hlsl` | Plain classes that tests use directly; `PG_WriteChannel` applies the blend |
| Host | `Runtime.URP/ProceduralMeshRenderer.cs` | **Material** (kept across regeneration; the debug overlay replaces it and **Lit** restores it), **Dynamic Channels**, `StepChannels`, `ChannelProblems` |
| Components | `Runtime.URP/Authoring/ChannelEffectComponent.cs` and one file per effect | Registered with the host and given control slots the way deformers are |
| Shared base | `Runtime.URP/Authoring/SpatialDeformerComponent.cs` | `HostBoundComponent` now holds the target, registration and control slots for deformers and channel effects alike. Serialized field names did not change |
| Inspectors | `Editor/ChannelEffectEditor.cs`, `Editor/ProceduralMeshRendererEditor.cs` | Each effect shows the channel it resolved to or why it is skipped; the host has a **Channels** section |
| Debug view | `Runtime.URP/Shaders/ProcGeoChannelDebug.shader` | `Sonosthesia/ProcGeo/ChannelDebug` shows one slot as colour |

The three effects:

| Component | Writes | Control slots |
| --- | --- | --- |
| Attribute Band Channel Effect | A soft band on a per-vertex scalar attribute, at position + speed × time over the attribute's range, optionally looping. On `DistanceFromRoot` it is a front running from root to tip | `procgeo.channelBand.amplitude`, `.position`, `.width`, `.speed` |
| Displacement Channel Effect | How far each vertex is from its rest position, scaled and limited | `procgeo.channelDisplacement.gain` |
| Path Sample Channel Effect | A value measured per path sample (distance from rest, or the sample's own offset) and carried to vertices by the skin's indices and weights, as positions are. Path-bound hosts only | `procgeo.channelPathSample.gain` |

The last is the "skinned sample values" source of section 8.4: 43 samples
are measured for the coral, not 13330 vertices.

**Importer.** `ImportedModelGeneratorSettings` has a **Static Channels**
list. Each entry names a per-point attribute of the model (`Mass` and
`DeformationWeight` included), a slot and a first component, and can map
the range the attribute declares to 0 to 1. The channel takes the
attribute's name and width. A name the model lacks stops generation with a
message listing the attributes it has.

**Spike S2b.** Confirmed on Direct3D 12 in the Editor: a URP Lit Shader
Graph reads the compute-written vertex colour and a static four-float UV1,
through the stock Vertex Color and UV nodes, with nothing custom in the
graph. Checked in Play mode two ways: the rendered frame shows the band,
tip glow and motion tint, and the dynamic stream read back from the mesh
holds the values the effects should have written (also asserted in tests
against CPU expectations). UV2 and UV3 use the same code path and are
covered by layout and upload tests but not by a rendered graph.

**Demo.** `Assets/Scenes/ModelImporter/03_ImportedGlow.unity`, built by
**Sonosthesia > Model Importer > Create Imported Glow Demo**. The coral has
its own material, whose Shader Graph takes base colour and smoothness from
two static channels (`DistanceFromRoot`, `TipWeight` in UV1) and emission
from two dynamic ones (`Glow` in vertex colour, `Motion` in its alpha).
An XAS track drives the glow through a control graph: each peak starts an
envelope routed to the amplitude of a travelling band, and RMS loudness
sets a second band held on the tips. Bend and wave come from a curve track
as in the second scene. In Play mode: no route problems, no channel
problems, no console errors.

The Shader Graph is generated by the builder too, through
`Assets/Editor/ShaderGraphWriter.cs`, so the file is whatever this Shader
Graph version writes and the demo is reproducible from code.

**Tests.** ProcGeo EditMode: 155, of which 141 pass and the same 14
branch-meshing tests fail as before this work (the two wall-clock tests
that failed in the M2 run pass again). Twelve are new, in `ChannelTests`:
layout placement and rejections, static upload read back from the mesh
stream, each effect against CPU expectations, blend order, skipped effects
and their problem texts, the host keeping its material, and the allocation
check. `Sonosthesia.ModelImporter.Tests.EditMode`: 48, all passing (three
new, in `ImportedChannelTests`: static channels from the coral fixture,
the missing-attribute message, band and path-sample effects on the coral
with a deformer running). ProcGeo PlayMode: 9, all passing, rerun because
the host's update and material code changed.
`Sonosthesia.ControlSignals.SceneTests`: 9, all passing. No test opens the
glow scene; it was checked by hand as described above.


Departures from the design, and things to know:

- **16 components, not 24.** UV6 and UV7 are not offered. Four slots cover
  everything so far, and Unity allows four streams, all now in use when a
  mesh has both static and dynamic channels.
- **No per-asset semantic table and no sub-graph.** Section 8.4 proposed a
  table in the asset and a sub-graph exposing channels by name. The mapping
  is instead declared where it is used, on the generator settings and the
  host, and a graph reads stock nodes. A material and its host must
  therefore agree on slots by hand; nothing checks that a graph reads the
  slot a channel was put in.
- **Tier 1 was not built as a feature.** The travelling band is computed
  per vertex (tier 2), which is what the milestone was about. A band
  computed per pixel from a static `DistanceFromRoot` channel and a
  material property is sharper than the mesh and costs no compute; the
  static channel it needs is there, but the material property would need a
  control slot of its own.
- **Not built:** excitation spreading over the mesh graph, strain and speed
  channels. Displacement is the only derived value.
- **Band speed.** The centre is position + speed × time, as the wave
  deformers do it. Changing speed while running therefore moves the band
  at once. Drive position for a controlled sweep.
- **One component per file.** The three effects first shared a source
  file. They worked when added from code, and every test passed, but Unity
  gave them no script asset: the saved scene held no script reference and
  control routes to them did not resolve. Building the demo scene found it.
- **The Shader Graph writer uses internals.** Shader Graph has no public
  authoring API, so the writer calls internal types by reflection and names
  the missing type or member if an update moves one. The generated
  `.shadergraph` is an ordinary asset and does not depend on the writer.
- **Channel time is the host's.** Effects run on the host's own clock, not
  the Timeline's, so scrubbing the Timeline does not scrub a band's drift.

### M4: clip playback (2026-12-08)

A model's Blender actions now come through the file and play in Unity as
the **pose** of its paths: the shape that path deformers add to and that
the resolve stage starts from, in place of the rest shape. This is the
design of section 8.5, built as described there except where the
departures below say otherwise.

**What a clip is.** For every frame and every path sample, four floats: the
sample's position and a **twist** in radians. Frames are evenly spaced.

The pipeline never stores frames of reference along a path. It rebuilds
them from positions every update: tangents by differences, each normal
carried over from the sample before it. A bone that rolls about its own
length moves no sample, so that roll would be lost. The twist is what
restores it: the extra turn about the tangent to apply at that sample,
after carrying the normal there. A twist is therefore a step, not a running
total, and a bone that rolls once turns everything after it.

**Pipeline.**

```text
drivers set up to two layers (clip, time, weight)
  -> BlendPose        pose = rest + sum of weight x (frame - rest); twists add the same way
  -> BuildPoseFrames  one dispatch per depth; a child path starts from its rest
                      normal, carried by its parent's posed frame
  -> path deformers   read the pose where they read rest
  -> ResolvePaths     adds each sample's pose twist when it rebuilds frames
  -> SkinGeometry and the rest, unchanged
```

- **One indirection.** `PathSetResource.Reference*` returns the pose
  buffers while a pose is active and the rest buffers otherwise, and
  `PathDeformerContext.BindInputs` binds them under the names the kernels
  already use. No deformer kernel changed. Rest distances stay rest: a
  sample's place along its path does not move with a clip.
- **No pose, no cost.** A model without clips has no pose stage. With
  clips and no layer set (no player, a weight of zero) nothing is
  dispatched and the paths are exactly at rest.
- **Length preservation** measures segments on the pose, so it holds the
  animated lengths.
- **Bounds.** The host's bounds enclose every sample of every frame of
  every clip, plus the widest margin the surface has round its samples at
  rest, plus the deformers' allowance as before. They are computed once
  when the geometry is generated, not per clip.
- **Cost.** Two small kernels over samples (15 for the demo tentacle), and
  one more dispatch per depth. The per-vertex work is unchanged.
- **No allocation per frame.** `PosedUpdate_DoesNotAllocate` (pipeline) and
  `PlayingHost_DoesNotAllocate` (host, with a cross-fade, a deformer and a
  routed slot) hold at 0 bytes.

**ProcGeo.** The pose layer works for any path-bound geometry; only the
importer makes clips so far.

| Piece | Where | Notes |
| --- | --- | --- |
| Clip data | `Runtime/Paths/PathClips.cs` | `PathClipData` (name, frame rate, frames, loops), `PathClipSetData` (validation, sample bounds, `Find`). `PathSkinningData.WithClips` attaches a set to a binding |
| Pose stage | `Runtime/Paths/PathPoseStage.cs`, `Shaders/Resources/ProcGeo/PathPose.compute` | `ClearLayers`, `AddLayer(clip, time, weight, loop)`; two layers. Also `IPathPoseDriver` and `IPathPoseHost` |
| Pose buffers | `Runtime/Paths/PathSetResource.cs` | Created only when the binding has clips |
| Resolve | `Shaders/Resources/ProcGeo/PathPipeline.compute` | `_PoseTwists`, `_PathPoseActive` |
| CPU rule | `Runtime/Paths/PathFrames.cs` | `BuildPose` mirrors `BuildPoseFrames`; given the normals wanted, it solves the twists instead of reading them. The importer bakes with it and tests compare the GPU with it |
| Host | `Runtime.URP/ProceduralMeshRenderer.cs` | `Clips`; runs registered drivers before each path update; posed bounds |
| Player | `Runtime.URP/Authoring/PathClipPlayer.cs`, `Editor/PathClipPlayerEditor.cs` | Below |

**Clip Player.** A component on the host or a child. Fields: **Clip**
(name; empty plays the first), **Playing**, **Speed** (negative plays
backwards), **Weight** (0 is the rest shape), **Loop** (off holds the last
frame), **Start Time**, **Cross Fade**. `Play(name, fadeSeconds)` starts a
clip from its beginning and fades from the one showing; setting `Clip`
switches at once. Control slots:

| Slot | Effect |
| --- | --- |
| `procgeo.clip.time` | Replaces the player's clock: seconds into the clip. Route a Timeline curve to it to scrub |
| `procgeo.clip.weight` | Overrides Weight |
| `procgeo.clip.speed` | Overrides Speed |

A clip name the geometry lacks plays nothing and is reported, with the
names it does have, in `PathClipPlayer.Problem` and in the Inspector, which
also lists the clips and their lengths.

**Importer.**

| Piece | Where | Notes |
| --- | --- | --- |
| Reading | `Format/ModelReader.cs`, `ModelDocument.cs` | `ModelClip`: rotation and translation tracks per joint (`ModelTrack`, linear or stepped keys). Rejected with a reason: cubic-spline keys, targets that are not joints of the skin, paths other than translation, rotation and scale, repeated names or channels, malformed accessors, no duration. Scale keys that leave 1 are noted and dropped |
| Baking | `Editor/ClipBaker.cs` | For each frame: compose the joints in glTF space, place each sample on its bone, take as the wanted normal the rest normal turned as that bone has turned since rest, and let `PathFrames.BuildPose` solve the twists. Twists are kept within half a turn of the previous frame's so that frames blend as numbers |
| Options | `ModelBakeOptions.clipFrameRate` | 1 to 120, default 30. Each clip uses the nearest rate that divides its length evenly |
| Storage | `Runtime/ImportedClip.cs`, `ReactiveModelContent.clips` | In the asset beside the paths. `ImportedModelGeneratorSettings` attaches them when the model is path-bound |
| Report | `ImportReport.clips`, the asset Inspector | One line per clip: length, frames, rate, whether it loops |

`PathBaker.Result` now also says, for each sample, which bone it lies on,
how far along, and which bone turns its frame. Importer version 4.

**File format.** No change to the profile's structure; two additions to
the manifest:

- `clips`: the names of the armature's clips. The file must hold exactly
  those animations.
- `clip_probes`: for each clip, where Blender itself put every deforming
  bone at one frame (tail position and Z axis, in the armature's space).
  The importer poses the skeleton with its own arithmetic at that time and
  refuses the file if a tail is more than a thousandth of the model's size
  away or a roll more than about a degree off. Axis conventions, handedness
  and rotation order are easy to get plausibly wrong; this is the one check
  against the source, and it runs on every import.

What the stock exporter does with the profile's animation options
(`export_animation_mode="ACTIONS"`, `export_force_sampling`,
`export_anim_slide_to_zero`, no size optimisation), which spike S1 had left
open: one glTF animation per action, including actions stashed on muted
NLA tracks; translation, rotation and scale channels for every deforming
bone; one `LINEAR` key per frame; rotations are each joint's whole local
rotation (rest and pose together), in glTF space.

**Blender.** `sonosthesia_rgeo/clips.py`: `add_clip(rig, name, seconds,
pose)` keys an action from a function of time and stashes it, so a model
can carry several; `clip_names`, `probes`, and the quaternion helpers
`about` and `multiply`. `recipes/tentacle.py` takes `animated=True` and
adds two looping clips: **Curl** (3 s, a bend travelling to the tip) and
**Swirl** (4 s, bones turning about their length while leaning). New build
targets: `tentacle_animated` (`Assets/Models/AnimatedTentacle.rglb`) and
`fixture_animated`.

**Demo.** `Assets/Scenes/ModelImporter/04_ImportedClips.unity`, built
by **Sonosthesia > Model Importer > Create Imported Clips Demo**: three
copies of the animated tentacle.

- Left: Curl on the player's clock, its speed routed from a Timeline
  curve, with a path wave whose amplitude another curve raises and lowers.
  The wave rides on the animation.
- Middle: Swirl with the clock off. One curve is the clip's time (forwards,
  a pause, back at twice the pace) and another its weight, so the tentacle
  rises out of its rest shape and sinks back.
- Right: Curl and Swirl in turn, cross-faded by a ten-line script.

In Play mode: no route problems, no player problems, no console errors.

**Tests.** ProcGeo EditMode: 167, of which 153 pass and the same 14
branch-meshing tests fail as before this work. Twelve are new, in
`PathPoseTests`, on a helix tube with a branch attached half way: clip data
validation; the CPU rule at rest, for a rigid turn and for a single twist;
the GPU stage against the CPU rule (positions, twists and all three frame
vectors); a rigid clip moving the surface rigidly; the first small
deformation not making a posed surface jump; a deformer adding to the pose;
two layers adding; frame blending, wrapping and holding; allocation.
`Sonosthesia.ModelImporter.Tests.EditMode`: 69, all passing. Twenty-one are
new: `ImportedClipTests` (reading, rejected files, track evaluation, bone
lengths kept in every frame, baked samples and twists against Blender's
probe, a hand-made clip on a branching skeleton with expected positions and
twists, frame rate, manifest and probe mismatches, scale warning) and
`ImportedClipHostTests` (live paths at Blender's probe, the player's clock,
slots, missing-clip message, cross-fade, deformers on a clip, bounds over
every clip, a rigid clip on the branching coral with and without length
preservation, allocation). ProcGeo PlayMode: 9, all passing.
`Sonosthesia.ControlSignals.SceneTests`: 9, all passing. Blender: 30, all
passing (five new, in `ClipTests`). No test opens the clip scene; it was
checked by hand as described above.

Departures from the design, and things to know:

- **The probe is new.** Section 8.5 had no check of the bake against
  Blender. It was added after the bake was written, to have one fact from
  outside the importer's own arithmetic. Its Blender test also found a bug
  in the first version of the probe itself (a bone that one clip does not
  key was left where the previous clip put it).
- **Two layers.** One clip, or two during a cross-fade. A third `AddLayer`
  in one update returns false. Layers add their differences from rest, so
  two clips at full weight overshoot; a cross-fade keeps the weights
  summing to one.
- **Frames blend in straight lines.** Between two frames a sample moves
  along the chord, so a turning chain is very slightly short between
  frames. At 30 frames a second it is not visible; at a clip frame rate of
  a few per second it is. Length preservation keeps whatever lengths the
  blended pose has.
- **A sample turns with the bone it lies on.** The sample at a joint uses
  the bone that ends there, not the one that starts. With more than one
  sample per bone, the extra samples stay on the straight bone, as at rest.
- **The skin is still the frame-blend skin**, so the surface follows the
  paths, not Blender's linear-blend skinning. The bones are where Blender
  had them (the probe); the surface between them is close for chains and
  is not compared against Blender by any test.
- **Scale is ignored**, with a warning naming the clip. Translation keys
  are honoured, so a clip may stretch a chain.
- **Clips need paths.** A model hosted with **Use Paths** off (simulated
  instead) has no pose stage and its clips do not play.
- **Clip time is the player's**, or whatever is routed to the time slot.
  The host's deformer clock and the Timeline's are separate; to keep a clip
  in step with a Timeline, route a curve to the time slot.
- **The displacement channel effect measures from rest**, so a playing clip
  shows in it. The path-sample effect measures from the pose, so it shows
  only what deformers add.
- **Size.** A clip costs 16 bytes per sample per frame, in the asset and
  again on the GPU: the demo model's two clips are 51 kB. An import whose
  clips need more than about four million values (64 MB) is refused with
  advice to lower the frame rate.
- **Not built:** events or markers on clips, root motion (the root's
  translation keys move the samples, nothing moves the host), a Timeline
  clip track for scrubbing by clip rather than by curve, closed paths in
  the twist solve (no imported model has one).

### M5: regions (2026-12-08)

A model can now be authored in pieces and moved in pieces. A **region** is
the set of triangles that share one `RegionId`. Since M1 the importer has
kept that id per triangle; M5 adds what is needed to do something with it:
a table of regions in the asset, attributes with one value per region, a
deformation stage that moves each region as a rigid piece, a deformer and a
channel effect for it, and a fractured shell built in Blender.

**The `Region` domain.** The profile has a third attribute domain beside
`Vertex` and `Primitive`. An attribute declared in it has one value per
region. Neither Blender nor glTF has such a domain, so the value is stored
on every face of the region and travels as an ordinary face attribute; the
manifest is what says it is per region. Two attributes are in the schema:
`RegionAxis` (a direction) and `RegionOrder` (0 to 1). A recipe may declare
others.

**Import.** When a model has region ids, the baker builds an
`ImportedRegionSet`:

| Table | Per | How it is measured |
| --- | --- | --- |
| `pointRegions` | point | The region of the triangles around the point. A point used by more than one region goes to the lowest id, and is counted in `sharedPoints` |
| `centres` | region | Mean of the triangle centres, weighted by area |
| `axes` | region | `RegionAxis` if the model has it, else the direction from the middle of the model's bounds to the region's centre |
| `radii` | region | Distance from the centre to the farthest point |
| `areas` | region | Sum of triangle areas |

Region-domain attributes are collapsed to one value per region and uploaded
as `AttributeDomain.Region` buffers. The import fails, naming the attribute
and the region, if the faces of a region disagree about a value, if a
region has no faces, or if a region attribute is declared on a model
without region ids. The asset Inspector shows one line, for example
"Regions: 40, separate pieces, axes from RegionAxis", or the number of
shared points and what they cost. The importer version is 5.

**Hosting.** `ImportedModelGeneratorSettings` has **Use Regions** (off by
default) and a **Region Deformation** block of limits. The host now picks
one of three ways to move its geometry, in this order: paths if the model
is path-bound, regions if **Use Regions** is on and the model has more than
one, otherwise the neighbour simulation. A model with both paths and
regions is hosted on its paths.

**The region stage** (`Runtime/Regions`, `RegionPipeline.compute`). Each
region has a transform for the frame: an offset, a rotation, a scale and an
**activity** (how strongly it was driven). Every update:

1. `ClearRegions` sets every transform to identity and activity to zero.
2. Each enabled region deformer runs one thread per region and adds to the
   transforms: offsets add, rotations compose in component order, scales
   multiply, activity keeps the largest weight.
3. `ApplyRegions` runs one thread per vertex:
   `position = centre + rotation · (scale · (rest − centre)) + offset`, and
   turns the rest normal and tangent by the same rotation.

That is two dispatches plus one per deformer. Nothing is carried from one
frame to the next: with no deformer the mesh is exactly at rest, and
scrubbing a Timeline backwards gives the same shapes as playing it
forwards. The settings clamp the offset's length (**Maximum Offset**,
default 4) and the scale (**Maximum Scale**, default 2), and the host grows
its bounds by the farthest a vertex can then be from rest. Lower the limits
on a model that moves little: the shell demo's bounds go from 13 to 6.4
units across.

**Region Motion Deformer.** One component, with a weight per region and a
motion at weight 1.

- *Weight* is shape × amount × the component's spatial falloff measured at
  the region's centre, so a region moves whole or not at all. The shapes
  are **Uniform** (every region), **Band** (regions whose value of a
  per-region scalar is within **Width** of **Position**, optionally
  wrapping) and **Front** (regions the position has passed, easing in over
  **Width**). The scalar is any `Region` `Float` attribute, named on the
  component: `RegionOrder` on the shell. Its range comes from the manifest
  unless the component gives one.
- *Motion*: **Lift** along the region's axis, **Drift** in a fixed
  direction, **Spin** about the axis, **Tumble** about a direction that
  differs per region, **Scale** about the centre. **Variation** makes
  regions differ in how far they go (never in which way), from a hash of
  the region id and **Seed**, so the same regions go far every time.

The position is `position + speed × time`, as on the band channel effect.
Slots: `procgeo.regionMotion.amount`, `.position`, `.width`, `.speed`,
`.lift`, `.spin`, `.tumble`, `.scale` and `.drift`. A band or front whose
attribute is missing, or is not a per-region scalar, moves nothing, and the
component's Inspector says why. So does a component on a host that is not
region-bound.

**Region Activity Channel Effect** writes activity × gain (up to a maximum)
× a value into a dynamic channel, the same for every vertex of a region. A
material can then light the pieces that are moving. Slot:
`procgeo.channelRegion.gain`. On geometry without regions it is skipped and
listed among the host's channel problems.

**Static channels** may now name a region attribute. The value is copied to
every point of the region at generation, so a shader can read, say, a
plate's order without a buffer of its own.

**Blender.** `sonosthesia_rgeo/regions.py` has what a recipe needs:
`from_islands` (every separate part becomes a region), `cells` (divide a
surface into a given number of connected patches of faces), `border_edges`,
`centres`, `areas`, and `write` (one value per region, stored on its
faces). The preflight has three new errors: `region_attribute_varies`,
`region_attribute_without_regions` and `region_unused` (ids must run from 0
without gaps). `recipes/shell.py` builds the fixture: a sphere divided into
plates, each given points of its own, pulled in slightly from its
neighbours to open a crack, and given an inner side, so every plate is a
closed part. It writes `RegionAxis` (outwards), `RegionOrder` (the angle
from an impact point, 0 to 1) and a vertex attribute `Outside` (1 on the
outer face, 0 inside). `Shell.rglb` has 40 plates, 6646 points and 13132
triangles; the test fixture has 6 plates and 448 points.

**Demo.** `Assets/Scenes/ModelImporter/05_ImportedShell.unity`, built
by **Sonosthesia > Model Importer > Create Imported Shell Demo**: the shell
around a glowing core, on a 14-second Timeline loop. A band travels over
the shell from the impact point and the plates it passes lift, turn a
little and light up (the activity channel, read by a generated Shader
Graph). The band returns, then a front goes the same way and the plates behind
it fly out, tumbling and shrinking, until the core is bare; the front
retreats and the shell closes. Three curves do it, routed to the two deformers'
`position` slots and the effect's `gain`.

In Play mode: 40 regions, no route problems, no channel problems, no
console errors.

**Tests.** ProcGeo EditMode: 183, of which 169 pass and the same 14
branch-meshing tests fail as before this work. Sixteen are new, in
`RegionDeformationTests`, on two tetrahedra that are two regions: the
lowest-id rule and the shared-point count; centres, radii and outward
axes; rejected bindings; rest with no deformer; lift along each axis; spin
and scale about each centre; tumble keeping every point at its distance
from the centre; band and front choosing regions by a per-region scalar;
a band without its attribute; a spatial source; two deformers adding up
within the limits; variation changing how far and not which way; activity
reaching every vertex of its region; the host choosing the region stage;
the components' messages; allocation.
`Sonosthesia.ModelImporter.Tests.EditMode`: 81, all passing. Twelve are
new, in `ImportedRegionTests`: region attributes collapsing to one value
per region; the tables against hand-computed values; outward axes without
`RegionAxis`; a model without region ids; the import errors; the reader's
domains; the shell importing as separate plates; the host moving it as
rigid plates (every point against the rigid transform of its plate, then
a band over `RegionOrder`); regions being a choice and paths coming
first; a static channel from a region value; the activity channel;
allocation. ProcGeo PlayMode: 9, all passing. `Sonosthesia.ControlSignals.SceneTests`: 9, all passing.
Blender: 37, all passing (seven new, in `RegionTests`). No test opens the
shell scene; it was checked by hand as described above.

Departures from the design, and things to know:

- **The design was one line.** The milestone table says "region tables and a
  fractured-shell fixture" and the overview's list of avenues named the idea. Everything above
  about how regions move was decided while building it.
- **Regions are a choice.** A model with region ids still imports and
  simulates as before; nothing moves by region until **Use Regions** is
  on. The blob of M1 has one region and is unaffected.
- **Paths, regions and the simulation exclude each other.** A region-bound
  model has no springs and takes no impulses, and a path-bound model
  ignores **Use Regions**. Regions that ride on a skinned model would be a
  second stage after the path resolve; it is not built.
- **Pieces are rigid.** A plate does not bend, and there is no physics:
  no gravity, no collisions, no velocity. Motion is whatever the deformers
  say this frame. Easing comes from the shapes' width and from the curves
  that drive them.
- **Shared points are reported, not fixed.** If two regions share a point
  (a model that was not cut along its region borders), the point goes with
  the lower id and the triangles of the other region stretch when the two
  move apart. The Inspector gives the count. The cure is in Blender: cut
  the borders, as the shell recipe does.
- **Adjacency is not imported.** Section 5.4 names region adjacency as a
  table a model might one day carry. Nothing here needs it: an effect that
  travels across a model travels over a per-region scalar instead, which
  the recipe chooses. A spread that follows neighbours (a crack running
  from plate to plate) would need it.
- **Plate borders follow triangle edges**, so they are jagged at the scale
  of the sphere's triangles. `cells` grows patches over faces; it does not
  cut them.
- **Axes of closed pieces must be authored.** A closed piece has no mean
  normal to measure. Without `RegionAxis` the importer points each region
  away from the middle of the model, which is right for a shell and
  arbitrary for most other things.
- **Normals turn, they are not recomputed**, which is exact for rigid
  pieces. Scale is uniform, so it needs no correction either.
- **No gizmo** shows region centres or axes.

### M6: performance (2026-12-08)

The last scheduled milestone. Spike S4 measured the path pipeline against
Unity's skinned mesh renderer, and three things were built from what it
found: the surface stage of the path pipeline runs in fewer passes, a model
can keep its own normals instead of having them recomputed every frame, and
a mesh that no camera sees can skip its update. The demo models have
budgets that a test enforces.

**S4: how it was measured.** One machine: an RTX 3060 Laptop GPU on
Direct3D 12, Unity 6000.6.9f1, in the Editor's Play mode. The mesh is a
straight tube with 33 path samples, at 10,000, 100,000 and 500,000
vertices. For the skinned mesh renderer the same tube has 33 bones and four
influences per vertex, with Unity's default GPU skinning (batched). Two
measurements, because neither is enough alone:

- **A, one update.** Queue 200 pipeline updates, then wait for the GPU once
  by reading one element back. The time divided by 200 is CPU and GPU work
  together for one update. Best of three, then the median of four runs.
- **B, a whole frame.** Move the bones or step each host, render a camera
  into a 1920 × 1080 texture, and stop the clock at the very end of the
  frame, after a readback that waits for the GPU. The same frame with a
  static mesh is subtracted, so the figure is what animating costs. The
  end of the frame matters: Unity skins a skinned mesh renderer after
  scripts have run, so a clock stopped after `camera.Render()` misses the
  skinning and makes it look free.

The spike is `SkinningCostSpike` in the ProcGeo PlayMode tests. It is
marked `Explicit`, takes several minutes and writes `Temp/S4-skinning.txt`.
Run it with `--include-explicit true`.

**S4: one update (A).** Milliseconds per update, with one path deformer
running; "with" adds one vertex deformer. Dispatches in brackets. The CPU
share is 0.03 to 0.04 ms in every case.

| Vertices | Order | No vertex deformer | With a vertex deformer |
| --- | --- | --- | --- |
| 10k | Separate stages (before M6) | 0.081 (8) | 0.089 (9) |
| 10k | Fused, recomputed normals | 0.069 (5) | 0.081 (7) |
| 10k | Fused, skinned normals | 0.064 (4) | 0.075 (6) |
| 100k | Separate stages | 0.177 | 0.196 |
| 100k | Fused, recomputed normals | 0.156 | 0.192 |
| 100k | Fused, skinned normals | 0.111 | 0.160 |
| 500k | Separate stages | 0.585 | 0.651 |
| 500k | Fused, recomputed normals | 0.538 | 0.683 |
| 500k | Fused, skinned normals | 0.277 | 0.500 |

**S4: a whole frame (B).** Milliseconds per frame beyond the same frame
with a static mesh; median of three runs.

| Scene | Skinned mesh renderer | Separate stages | Fused, recomputed | Fused, skinned normals |
| --- | --- | --- | --- | --- |
| 1 × 10k | 0.46 | 0.33 | 0.16 | 0.32 |
| 10 × 10k | 0.13 | 0.84 | 1.04 | 0.95 |
| 1 × 100k | 0.13 | 0.22 | 0.33 | 0.07 |
| 10 × 100k | 0.79 | 1.88 | 1.28 | 0.88 |
| 1 × 500k | 0.81 | 0.40 | 0.63 | 0.17 |
| 10 × 500k | 2.02 | 6.35 | 6.32 | 3.23 |

Runs of B differ by 0.3 to 0.5 ms, so the rows for one object, and both
10k rows, are below what the method resolves: read nothing into their
order. The 10 × 100k and 10 × 500k rows repeat well (10 × 500k over three
runs: 2.41, 2.01, 2.02 for the skinned mesh renderer; 3.84, 3.23, 3.05 for
skinned normals).

What the numbers say:

- **Every host has a fixed cost of about 0.1 ms a frame**, whatever its
  size: 0.04 to 0.05 ms of CPU to record its commands (against under
  0.01 ms for a skinned mesh renderer with 33 bones) and a handful of
  dispatches. Ten small objects cost about 1 ms where Unity's batched
  skinning costs 0.1. Without batching, which decision 8 rules out for
  now, this is the price of each additional object.
- **Recomputing normals is the expensive pass**: about 0.5 ms per million
  vertices. Keeping the skin's normals halves the per-vertex cost.
- **With skinned normals the pipeline is level with the skinned mesh
  renderer at 10 × 100k** (0.88 against 0.79 ms) **and 1.6 times slower at
  10 × 500k** (3.23 against 2.02 ms). With recomputed normals it is 1.6
  and 3 times slower.
- GPU memory is 592 bytes per vertex for the tube (6, 59 and 296 MB at the
  three sizes), most of it the buffers every ProcGeo resource has.

**Fewer passes.** The surface stage is everything after the paths are
resolved: skin the vertices, run vertex deformers, find normals, write the
mesh. It was five dispatches whatever the model needed. It now runs one of
four orders, chosen at each update from the normal mode and from whether
any vertex deformer is enabled:

| Normals | Vertex deformers | Kernels | Dispatches |
| --- | --- | --- | --- |
| Recomputed | Some | `SkinForDeformers`, the deformers, `ComposeVertexPositions`, `PublishRecomputedNormals` | 3 |
| Recomputed | None | `SkinGeometry` writing final positions directly, `PublishRecomputedNormals` | 2 |
| Skinned | Some | `SkinForDeformers`, the deformers, `PublishSkinnedNormals` | 2 |
| Skinned | None | `SkinAndPublish` | 1 |

`PathDeformationPipeline.CoreDispatchCount` is one to clear, one per
hierarchy depth to resolve, and the count above. The five-dispatch order is
still there as `SeparateStages`, a property for tests and for the spike:
`PathSurfaceStageTests` checks that every fused order publishes what it
does. Final positions and normals are written by every order. The base
buffers (the skin's result before vertex deformers) are only written when a
later pass reads them: `BasePositions` is not written without a vertex
deformer, and none of the three is written by `SkinAndPublish`. Code that
reads positions back should read `FinalPositions`.

One fusion does not always pay. Writing the mesh in the same pass that
recomputes normals is about 5% faster at 100k vertices (0.16 against
0.17 ms) and about 5% slower at 500k (0.535 against 0.507 ms). It is kept,
because imported models are at the small end and a dispatch has a fixed
cost. Fusing the skin with clearing the vertex offsets made no measurable
difference either way.

**Skinned normals** (gap G6). `PathDeformationSettings.normals`, shown as
**Normals** under **Path Deformation** on the generator settings:

- **Recomputed** (the default, and what every existing asset has): the
  mean of the normals of the faces around each vertex, from final
  positions. Follows everything, including vertex deformers.
- **Skinned**: the model's own normal, turned with the path frames that
  move the vertex. Cheaper, exact at rest (the normals are the ones
  Blender wrote), and right under bending and twisting. It does not see
  vertex deformers: a vertex pushed along its normal keeps the normal it
  had. It also does not see stretch along a path, as with any skin. Use it
  when a model is moved by paths and clips only, or when its vertex
  deformers are small.

The mode can change at run time (`host.PathDeformation.Settings`); the next
update uses it. The line a host logs when it generates an imported model
says "skinned normals" when the mode is on.

**Skipping what is out of view.** `ProceduralMeshRenderer` has **Update
When Offscreen**, on by default, which is the behaviour before M6. Turned
off, a host whose renderer no camera sees dispatches nothing that frame:

- Its clocks still advance: path time, clip players, region time and
  channel time. Anything that is a function of time (waves, clips, bands,
  region motion) is where it would have been when the mesh is seen again.
- Anything that is integrated stands still: the neighbour simulation, and
  path motion with inertia. They resume from where they stopped.
- When the mesh comes back into view, Unity calls `OnBecameVisible` while
  it culls, and the host runs one update with a time step of zero there,
  so the frame that shows it shows the current pose, not the one it left
  with. `OffscreenUpdateTests` checks this with a camera rendered by hand.
- "A camera" includes the Scene view and shadow passes: a mesh that only
  casts a shadow into view is updated, and with the Scene view open beside
  the Game view, what the Scene view sees is updated too.
- A mesh is in view when its bounds are, and the host pads its bounds by
  the stage's **Maximum Displacement** on every side (2 m by default for
  paths). With the default, a 2 m model has 6 m bounds and is rarely out
  of view. Lower the limit to what the deformers need: in the demo below
  it is 0.25 m, which took the models in view from about 16 of 24 to about 8.

`SkippedUpdateCount` counts skipped updates, for tests and displays.

**Budgets.** `ImportedPerformanceTests` hosts each demo model as its scene
does, queues 240 updates and waits for the GPU once. It fails over 0.5 ms
per update (3% of a 60 Hz frame, the budget the branch presets have), over
the buffer budget, or on any allocation.

| Model | Points | Stage | Update (ms) | Dispatches | GPU buffers | Budget |
| --- | --- | --- | --- | --- | --- | --- |
| Coral | 13,330 | 9 paths, recomputed normals | 0.088 | 8 | 8.2 MiB | 10 MiB |
| Coral | 13,330 | 9 paths, skinned normals | 0.072 | 7 | 8.2 MiB | 10 MiB |
| Tentacle | 786 | 1 path, skinned normals | 0.060 | 5 | 490 KiB | 640 KiB |
| Animated tentacle | 786 | 1 path, skinned normals, clip playing | 0.088 | 5 and the pose stage | 541 KiB | 704 KiB |
| Shell | 6,646 | 40 regions | 0.044 | 4 | 3.1 MiB | 4 MiB |

Dispatches include two deformers. At these sizes the time is nearly all
fixed cost, which is why the mode changes it so little; the update budget
has a wide margin because the Editor's timing varies. No update allocates.

**Demo.** `Assets/Scenes/ModelImporter/06_ImportedGrove.unity`, built
by **Sonosthesia > Model Importer > Create Imported Grove Demo**: 24 models
(12 corals with a wave, 12 animated tentacles playing a clip) in a ring
around a camera that turns on the spot, 169,392 points in all. Every model
has skinned normals and skips its update when out of view. A panel shows
how many updated and how many were skipped in the last frame, and three
buttons switch the normal mode, the skipping and the camera's turning.

In Play mode: 24 models generated, no clip-player problems, no console
errors; 7 to 9 models update and 15 to 17 are skipped as the camera turns;
with skipping off all 24 update. Averaged over 400 frames, three times each
way in turn, a frame took 4.5 to 5.5 ms with skipping and 5.4 to 6.4 ms
without: about 1 ms for the 16 models spared, in line with the 0.1 ms per
host that S4 found, and no more exact than that in the Editor.

**Tests.** ProcGeo EditMode: 193, of which 179 pass and the same 14
branch-meshing tests fail as before this work. Ten are new, in
`PathSurfaceStageTests`, on a helix tube: each of the four fused orders
publishing what the separate stages do (positions, normals, tangents, and
the mesh's own vertex streams); the order changing from one update to the
next; skinned normals at rest being the geometry's own; skinned normals
ignoring a vertex deformer that recomputed normals follow; the dispatch
count of every order; the settings keeping the mode; allocation. Four
places in older tests read `BasePositions` where no vertex deformer runs
and now read `FinalPositions`, and the dispatch count the branch presets
assert is two lower.
`Sonosthesia.ModelImporter.Tests.EditMode`: 87, all passing. Six are new,
in `ImportedPerformanceTests`: the tentacle's skinned normals being the
ones in the file at rest and agreeing with recomputed ones when it bends,
and the five budget cases above. ProcGeo PlayMode: 10, all passing; one
is new, `OffscreenUpdateTests`, in which a host that skips updates keeps
its clock beside a twin that does not, leaves its buffers alone while
unseen and is current in the first render that sees it again.
`Sonosthesia.ControlSignals.SceneTests`: 9, all passing. The spike is
explicit and is not in these counts. No test opens the grove scene; it was
checked by hand as described above.

Departures from the design, and things to know:

- **The comparison is fairer to Unity than expected** (section 2.2 of this
  document). That table counted on the pipeline's advantage where motion is
  procedural.
  Moving 33 bones from a script costs under 0.01 ms a renderer, so there is
  little to win there at these skeleton sizes. An Animator was not
  measured.
- **The numbers are from the Editor on one GPU.** They rank the orders and
  give the scale. A player build, another GPU or another graphics API will
  move them, and the crossover of the normals-and-publish fusion with
  them.
- **Skinned normals are a setting, not a detection.** The pipeline does
  not switch to recomputed normals when a vertex deformer is enabled. The
  model's author knows whether its vertex deformers are small enough.
- **Every path-skinned geometry gains from the fused orders**, not only
  imported models: the branch trees of Phase 6 take two dispatches fewer
  than the counts in that phase's log (three without a vertex deformer).
- **Skipping is off by default.** A host updates out of view unless
  **Update When Offscreen** is turned off, so that nothing that reads a
  host's buffers (another host, a debug overlay, a test) finds them stale
  without having asked for it.
- **The catch-up step has a time step of zero.** Integrated motion does
  not jump when a mesh returns, and it does not make up the time it
  missed either.
- **The region stage and the simulation were not changed**, only gated by
  visibility. The region stage is already two dispatches.
- **Budgets cover the update, not the draw.** Rendering 13,000 points is
  not where the time goes at these sizes, and S4's frame measurement
  includes it on both sides.
- **Not built:** batching several hosts into one dispatch (decision 8), a
  matrix-palette skin, motion vectors. Batching is what the per-host cost
  of 0.1 ms points at if a scene ever needs hundreds of small models.

## 4. Left open at the end of phase 1

| Item | State |
| --- | --- |
| Points and render vertices (gap G1): UV seams, hard edges, several materials | Not built. Models import welded. Planned with hand markup in [Phase 3](../Phase3-PiecesAndHandMadeModels.md) |
| Simulation on a path-driven model (gap G7) | Not built. Paths, regions and the neighbour simulation exclude each other |
| Regions that ride on a path-skinned model | Not built. Planned in [Phase 3](../Phase3-PiecesAndHandMadeModels.md) |
| Vertex deformers on a model without paths | Not built: vertex deformers run in the path pipeline only. Planned in [Phase 2](../Phase2-AttributesThatMoveAndShade.md) |
| Per-pixel effects from static channels (tier 1 of Overview section 8.4) | Not built as a feature: a material property has no control slot. Planned in [Phase 2](../Phase2-AttributesThatMoveAndShade.md), track 1 |
| Polyline carrier for paths (the unbuilt half of S3) | Planned in [Phase 2](../Phase2-AttributesThatMoveAndShade.md) as curves |
| Morph targets | Planned in [Phase 2](../Phase2-AttributesThatMoveAndShade.md) as shape keys |
| Matrix-palette skin, batching several hosts, motion vectors | Unscheduled |
| Interactive MCP bridge (S0) | Installed and smoke-tested headless; no interactive call has been made |
| `.mcp.json` | In the repository root, uncommitted; whether to commit it is undecided |
