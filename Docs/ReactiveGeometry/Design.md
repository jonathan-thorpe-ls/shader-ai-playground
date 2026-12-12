# Reactive Geometry - Design

The architecture of `com.sonosthesia.procgeo` in the `ReactiveGeometry`
Unity project as it is now: after Phases 1 to 6, the rework that
followed Phase 6, and the additions made for the model importer
(channels, regions, clips). It describes the data, the frame, how the
parts are extended, and why they are built this way (§16).

For the purpose and direction of the section, see the
[Overview](Overview.md); for the scenes, [Demos](Demos.md); for what is
planned, the [Backlog](Backlog.md). The plans and logs of finished
phases are in [Done](Done/): they are the source of the decisions in
§16, and much of what they describe was replaced by the
[rework](Done/Rework-AfterPhase6.md). Where a phase document and this
one disagree, this one describes the code.

Paths are relative to
`ReactiveGeometry/Packages/com.sonosthesia.procgeo/`. Diagrams use
[Mermaid](https://mermaid.js.org/).

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Packages and assemblies](#2-packages-and-assemblies)
3. [The geometry resource](#3-the-geometry-resource)
4. [Generators](#4-generators)
5. [The host](#5-the-host)
6. [Simulation and fields](#6-simulation-and-fields)
7. [Paths](#7-paths)
8. [Regions and channels](#8-regions-and-channels)
9. [Attributes, operators and debugging](#9-attributes-operators-and-debugging)
10. [Control slots](#10-control-slots)
11. [What runs where](#11-what-runs-where)
12. [Rendering](#12-rendering)
13. [Performance](#13-performance)
14. [Extension guide](#14-extension-guide)
15. [Testing](#15-testing)
16. [Decisions and their reasons](#16-decisions-and-their-reasons)
17. [Known limitations](#17-known-limitations)

---

## 1. Purpose and principles

The package generates procedural structures, keeps them on the GPU,
moves them every frame, and draws them through an ordinary Unity
`Mesh`. A generated structure is more than a mesh: it carries its rest
shape, its connectivity, typed attributes that describe it (distance
from the root, branch, region, curvature) and the live state of
whatever is moving it.

```mermaid
flowchart LR
    S[Generator settings] --> G[Generator]
    G --> R[(GeometryResource<br/>mesh buffers, topology, attributes)]
    R --> M{One motion stage}
    M --> SIM[Simulation + fields]
    M --> PATH[Path pipeline + deformers]
    M --> REG[Region pipeline]
    SIM --> R
    PATH --> R
    REG --> R
    R --> CH[Channel effects]
    R --> DRAW[MeshRenderer, URP]
    CS[Control Signals slots] -.-> SIM
    CS -.-> PATH
```

Principles:

1. **The GPU holds the truth.** Positions, velocities and every dynamic
   value live in GPU buffers. Nothing is read back per frame. Readback
   happens once after generation (a failure flag and a validation
   result) and in editor tools and tests.
2. **GPU buffers are the contract between modules.** A generator fills
   them, a motion stage rewrites the dynamic ones, the renderer draws
   them. No module calls into another's internals.
3. **Generation and motion are independent.** A new generator needs no
   new solver. The settings object says which motion stage its geometry
   takes (§5.2); the host does not know the generator.
4. **Rendering triangles and simulation connectivity are separate.**
   The index buffer is for drawing. Motion uses a neighbour graph in CSR
   form, built once.
5. **Each thread writes only its own output.** Compute kernels read
   neighbours and write one element, with ping-pong buffers where state
   feeds back. No atomics.
6. **Work is bounded.** Fixed simulation steps with a capped catch-up,
   bounded iteration counts, fixed-capacity event pools, no allocation
   in steady state, no topology rebuild at run time.
7. **Real-time cost is part of correctness.** Budgets for update time,
   dispatch count, GPU memory and allocation are test assertions
   (§13).
8. **Determinism is scoped.** Integer and topology buffers match bit
   for bit on the same GPU and API; floats within a tolerance. Identity
   across drivers is not promised.
9. **Deformers are self-contained.** Each owns its kernel and binds its
   inputs through a helper; none names a pipeline's buffers (§7.4).
10. **The geometry does not know where control comes from.** Audio,
    Timeline and XR arrive through Control Signals slots (§10). The
    package depends on the signals runtime and on nothing that produces
    signals.

## 2. Packages and assemblies

```mermaid
flowchart TB
    RT["Sonosthesia.ProcGeo.Runtime<br/>Runtime/"]
    GEN["Sonosthesia.ProcGeo.Generators<br/>Runtime.Generators/"]
    URP["Sonosthesia.ProcGeo.Runtime.URP<br/>Runtime.URP/"]
    ED["Sonosthesia.ProcGeo.Editor<br/>Editor/"]
    GED["Sonosthesia.ProcGeo.Generators.Editor<br/>Editor.Generators/"]
    SIG[Sonosthesia.Signals.Runtime]
    MI[com.sonosthesia.modelimporter]

    GEN --> RT
    URP --> RT
    URP --> SIG
    ED --> URP
    ED --> RT
    GED --> GEN
    GED --> ED
    MI --> RT
```

| Assembly | Owns | Must not |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Runtime` | The resource, attributes, topology, simulation, fields, paths with pose and clips, regions, channels, the CPU upload, the generator contract, every core compute shader | Name a concrete generator |
| `Sonosthesia.ProcGeo.Generators` | The icosphere, parametric and branch-tree generators, their settings classes, `Icosphere.compute` | Be referenced by anything but tests, scenes and its own editor assembly |
| `Sonosthesia.ProcGeo.Runtime.URP` | The host (`ProceduralMeshRenderer`), the authoring components, the debug overlays, three URP shaders | Reference `Generators`: it knows a generator only as `GeometryGeneratorSettings` |
| `Sonosthesia.ProcGeo.Editor` | Inspectors | |
| `Sonosthesia.ProcGeo.Generators.Editor` | The Inspector sections of the generators' settings | |

The model importer (`com.sonosthesia.modelimporter`, documented in
[Model Importer](../ModelImporter/Overview.md)) is a fourth source of
geometry. It implements the same settings contract from outside this
package, which is what the split between `Runtime` and `Generators` is
for.

Authoring components are **one `MonoBehaviour` per file**; a scene
cannot refer to a component otherwise.

## 3. The geometry resource

```mermaid
classDiagram
    class GeometryLayout {
        vertex, index, edge capacities
        attribute descriptors
        channel declarations
    }
    class GeometryResource {
        Mesh Mesh
        int Version
        +MarkUpdated(Bounds)
        +Dispose()
    }
    class TopologyBuffers {
        CSR neighbours
        edges, rest lengths
        vertex-to-face incidence
    }
    class AttributeSet {
        typed buffers by AttributeId
    }
    class LiveStateBuffers {
        DynamicVertices (alias of mesh stream 0)
        PreviousPositions
        SimulationState Simulation
    }
    class SimulationState {
        position, velocity ping-pong
        ExternalForces
        Status
    }
    class GpuBufferRegistry {
        <<static>>
        every live buffer, for leak checks
    }

    GeometryResource --> GeometryLayout : built from
    GeometryResource *-- TopologyBuffers
    GeometryResource *-- AttributeSet
    GeometryResource *-- LiveStateBuffers
    LiveStateBuffers *-- SimulationState : allocated only when simulating
    GeometryResource ..> GpuBufferRegistry : registers buffers
```

`GeometryResource` (`Runtime/Core/GeometryResource.cs`) is built from a
`GeometryLayout` and owns everything a piece of geometry needs on the
GPU, including the Unity `Mesh` that draws it.

**Mesh streams.** Stream 0 is dynamic (position and normal, rewritten
every frame). Stream 1 is static (tangent and UV0). Static channels and
dynamic channels follow when declared (§8). Compute shaders write
straight into the mesh's raw vertex and index buffers: `Indices`,
`Live.DynamicVertices`, `StaticVertices` and the channel buffers are
aliases of them, not copies. That is the **mesh bridge**: stock URP
materials, shadows and depth passes work because the renderer sees an
ordinary mesh.

**Topology.** `TopologyBuilder` builds, on the GPU and once, a neighbour
graph in CSR form ordered by vertex id, the committed edges with their
rest lengths, and the vertex-to-face incidence used for normals. It
supports triangle meshes only.

**Attributes.** Each attribute has a stable id, a domain (vertex,
corner, edge, primitive, region, geometry), a format, a static or
dynamic lifetime, and a producer. A consumer asks for an attribute by id
and fails clearly when it is missing; a matching stride is not enough.
`AttributeProcessor` produces the derived ones (normals, curvature);
generators produce the structural ones (for a tree: distance from the
root, depth, branch).

**Validation.** `GeometryValidator` runs on the GPU after generation:
index ranges, symmetric adjacency, finite positive rest lengths. The
host reads its result and the topology failure flag back once and throws
`GeometryGenerationException` on failure.

**Versioning.** `MarkUpdated(bounds)` sets the mesh bounds and
increments `Version`. Bounds are the rest bounds expanded by the largest
displacement the active stage allows; they are never computed from the
live positions.

**Commands.** `GeometryCommandScheduler` owns one `CommandBuffer` and
executes it. The host has one, and so does each pipeline. Every binding
is recorded into the command buffer on every update, because several
pipelines share one `ComputeShader` object.

## 4. Generators

```mermaid
classDiagram
    class GeometryGeneratorSettings {
        <<abstract, Serializable>>
        +Validate()
        +CreateGenerator() IGeometryGenerator
        +CreatePathBinding(generator) PathSkinningData
        +CreateRegionBinding(generator) RegionBindingData
        +Clone()
        +SameAs(other) bool
    }
    class IGeometryGenerator {
        <<interface>>
        +Plan() GeometryLayout
        +Record(CommandBuffer, GeometryResource)
    }
    class CpuGeometryGenerator {
        <<abstract>>
        builds CpuGeometryData
        uploads with CpuGeometryUpload
    }
    class IcosphereGenerator
    class ParametricGeometryGenerator
    class BranchGeometryGenerator
    class IcosphereGeneratorSettings
    class ParametricGeneratorSettings
    class BranchTreeGeneratorSettings
    class ImportedModelGeneratorSettings {
        com.sonosthesia.modelimporter
    }

    IGeometryGenerator <|.. IcosphereGenerator
    IGeometryGenerator <|.. CpuGeometryGenerator
    CpuGeometryGenerator <|-- ParametricGeometryGenerator
    CpuGeometryGenerator <|-- BranchGeometryGenerator
    GeometryGeneratorSettings <|-- IcosphereGeneratorSettings
    GeometryGeneratorSettings <|-- ParametricGeneratorSettings
    GeometryGeneratorSettings <|-- BranchTreeGeneratorSettings
    GeometryGeneratorSettings <|-- ImportedModelGeneratorSettings
    GeometryGeneratorSettings ..> IGeometryGenerator : creates
```

A generator plans its capacities on the CPU (`Plan`) and records the
commands that fill a resource (`Record`). The host holds the settings as
a `[SerializeReference]` field and never names a generator type.

| Generator | Where it runs | Produces |
| --- | --- | --- |
| `IcosphereGenerator` | GPU (`Icosphere.compute`), from index tables planned on the CPU | A geodesic sphere, frequency 1 to 64, welded, with regions |
| `ParametricGeometryGenerator` | CPU, uploaded | Seven surfaces (plane, sine, saddle, twist, cylinder, torus, Möbius) and five tubes (line, circle, helix, Lissajous, torus knot). A tube also yields a path binding |
| `BranchGeometryGenerator` | CPU, uploaded | A tree as one closed surface: a `BranchGraphPlan` from `TreeBranchGenerator`, meshed by `BranchRingHullMesher` with `ConvexHull3` and `JunctionRemesher`. Always yields a path binding. `BranchTreePresets` holds Small, Medium and Large |
| Imported model (model importer package) | CPU, uploaded | A mesh authored in Blender, with paths from bones, regions and clips |

**CPU generators** build a `CpuGeometryData` (positions, normals,
tangents, UVs, indices, attribute arrays) and `CpuGeometryUpload.Record`
writes it straight into the mesh streams and attribute buffers, with no
temporary GPU buffers and no copy kernels.

**The branch mesh** is built from rings. Each branch is swept as rings
of `n` vertices on the plan's transported frames. At a junction the
rings are cut back from the node until each ring's plane supports all
the others, and the gap is closed with the convex hull of the rings, so
the patch adds no vertex and closes against the tubes by construction.
Tips and the root end in poles. Every vertex is a ring vertex bound to
the two path samples either side of its ring, on its own branch. The
construction and its proof are in the
[rework log](Done/Rework-AfterPhase6.md) §8.

## 5. The host

`ProceduralMeshRenderer` (`Runtime.URP/ProceduralMeshRenderer.cs`) is
the one component that owns a piece of geometry. It is `[ExecuteAlways]`
and requires a `MeshFilter` and a `MeshRenderer`.

### 5.1 Generation

```mermaid
sequenceDiagram
    participant H as ProceduralMeshRenderer
    participant S as GeometryGeneratorSettings
    participant G as IGeometryGenerator
    participant R as GeometryResource
    participant GPU

    H->>H: release the previous resource
    H->>S: Validate(), CreateGenerator()
    S-->>H: generator
    H->>G: Plan()
    G-->>H: GeometryLayout
    H->>R: new GeometryResource(layout + dynamic channels)
    H->>GPU: one command buffer: generator.Record, TopologyBuilder.Record,<br/>AttributeProcessor.Record, GeometryValidator.Record
    GPU-->>H: readback: topology failure flag, validation result
    Note over H: throws GeometryGenerationException on failure
    H->>S: CreatePathBinding(), CreateRegionBinding()
    H->>H: create the motion stage (§5.2), the channel pipeline,<br/>assign mesh and material
```

`Generate()` runs on enable, when the settings or the dynamic channels
are replaced from code, and when *Simulation Enabled* changes. In the
Editor a changed setting regenerates only when *Auto Generate* is on.
Geometry is generated in Edit Mode; motion runs in Play Mode only.

### 5.2 One motion stage

The settings decide how the geometry moves, by what they return:

```mermaid
flowchart TD
    A{CreatePathBinding<br/>returns a binding?} -- yes --> P[PathDeformationPipeline<br/>tubes, trees, imported models with bones]
    A -- no --> B{CreateRegionBinding<br/>returns a binding?}
    B -- yes --> RG[RegionDeformationPipeline<br/>imported models with rigid pieces]
    B -- no --> C{Simulation Enabled?}
    C -- yes --> SM[NeighbourSimulation + SimulationScheduler + FieldAccumulator]
    C -- no --> ST[Static]
```

Exactly one of the three exists for a given geometry, and its buffers
are allocated only then. **Simulation and path deformation do not run on
the same geometry**: a tube or a tree cannot also be a spring mesh
(§17).

### 5.3 A frame

`Update()`, in Play Mode:

1. Run a pending regeneration.
2. If the renderer is not visible and *Update When Offscreen* is off,
   skip: clocks advance, pose drivers are driven, nothing is dispatched.
   Becoming visible catches up with one zero-time step.
3. Run the one motion stage:
   - **path**: advance the path clock, drive the pose, execute the path
     pipeline with the registered path and vertex deformers (§7);
   - **region**: clear, record each region deformer, apply;
   - **simulation**: accumulate fields, ask the scheduler how many fixed
     steps are due, record that many steps (§6).
4. `MarkUpdated` with the expanded bounds.
5. Run the channel pipeline, if any, after the motion "so effects read
   the pose that is drawn" (§8).

The host owns four clocks (path, region, simulation, channel). No
component reads `Time.time`; deformers receive time from the host, and
a reset of the base pose resets the clock.

Components find their host by walking up the hierarchy
(`HostBoundComponent`) and register on enable. The host keeps the lists
of fields, path deformers, vertex deformers, region deformers, channel
effects and pose drivers.

## 6. Simulation and fields

### 6.1 The model

A mass-spring system over the neighbour graph, integrated with
semi-implicit Euler at a fixed step:

```text
F_ij = k_s (d_ij − L_ij) (P_j − P_i) / d_ij
```

plus a restoring force towards the rest position, damping, and the
external force accumulated from fields. `NeighbourSimulation`
(`Runtime/Simulation`) has four kernels: `InitializeState`,
`ApplyImpulse`, `NeighbourIntegrate` and `PublishDynamicMesh`.

- Each vertex reads its neighbours and writes only its own next
  position and velocity, into the other half of a ping-pong pair.
- Velocity and displacement are clamped, with a smooth inward limit, so
  a maximum input cannot blow the mesh up.
- Normals are recomputed and the mesh is published once, after all the
  steps of the frame.
- `SimulationScheduler` turns frame time into a number of fixed steps,
  caps the catch-up, counts dropped time and supports pause and
  single-step.
- `SimulationParameters` are validated: stiffness, restoring, damping
  and the limits must stay inside the range the stability tests cover.

Only structural edges exist. `EdgeType` reserves shear, bending and
long-range edges; none is generated.

### 6.2 Fields

A field contributes a force per vertex. `FieldAccumulator`
(`Runtime/Fields/GeometryFields.cs`) clears the external-force buffer,
then for each field in registration order clears a contribution buffer,
lets the field record its kernel, and adds the contribution. The fixed
order makes the sum deterministic without atomics.

| Field | Force from |
| --- | --- |
| `GraphPulseField` | A pulse travelling over graph distance from a source vertex |
| `DirectionalField` | A constant direction and strength |
| `NoiseDeformationField` | Simplex or Voronoi noise around a transform, with falloff |
| `ImpulseDeformationField` | Impulses from a `DeformationEventPool` |
| `RadialWaveDeformationField` | Expanding waves from the same pool |

The event pool has a fixed capacity; an overflow replaces the oldest
event, and an impulse is applied once per sequence id. Noise is a field,
not a generator: the rest shape never changes, and the solver stays the
authority on position.

`NoiseDeformationSource` and `ImpulseWaveSource` are the scene
components. They reference a host directly and register fields; their
transforms are the field origins.

## 7. Paths

Tubes, trees and imported models with bones move by moving a **path
set** and skinning the surface to it.

### 7.1 Data

```mermaid
classDiagram
    class PathSkinningData {
        PathSetData Paths
        SkinBindingData Skin
        PathClipSetData Clips
    }
    class PathSetData {
        PathRecord[] parent-first
        samples: position, frame, response
        DepthRanges
    }
    class PathRecord {
        sample offset, sample count
        parent path, parent sample
        depth, PathFlags
    }
    class SkinBindingData {
        per vertex: up to 4 samples,
        weights, rest-local offsets
    }
    class PathSetResource {
        rest buffers
        live buffers
        pose buffers (optional)
    }
    class PathDeformationPipeline {
        +Execute(pathDeformers, vertexDeformers, dt, time)
    }
    class PathPoseStage {
        2 layers of clips
    }

    PathSkinningData *-- PathSetData
    PathSkinningData *-- SkinBindingData
    PathSetData *-- PathRecord
    PathDeformationPipeline *-- PathSetResource
    PathDeformationPipeline *-- PathPoseStage : optional
    PathDeformationPipeline ..> PathSkinningData : built from
```

A single tube is a path set with one path and no parent. A tree is a
path set whose records are ordered parent first, with a depth range per
level. One pipeline serves both.

### 7.2 The pipeline

`PathDeformationPipeline.Execute` records, in order:

1. **Pose** (when clips are playing): blend the layers, then build the
   posed frames, one dispatch per depth.
2. **Clear** the deformer contributions.
3. **Path deformers**: each enabled `IPathDeformer` records its own
   kernel, adding offsets, bend angles or twist per sample.
4. **Resolve**, one dispatch per depth range, root first. In the kernel:
   clamp the contributions and scale them by each sample's response;
   pin the first sample of a child to its parent; preserve length by
   follow-the-leader projection when the path is flagged
   `Inextensible`; compute tangents and transported frames with twist;
   correct the seam of a closed path; integrate when the path is
   dynamic.
5. **Surface**, in one of three forms:
   - no vertex deformer, skinned normals: `SkinAndPublish`, one
     dispatch;
   - with vertex deformers: `SkinForDeformers`, each `IVertexDeformer`,
     `ComposeVertexPositions`, then publish;
   - recomputed normals, no deformer: `SkinGeometry`, then
     `PublishRecomputedNormals`.

The kernels are in `PathPipeline.compute` and `PathClear.compute`. A
`SeparateStages` switch keeps the unfused order as a reference for
tests. The number of dispatches is 6, plus one per depth level, plus one
per deformer.

Children resolve after their parents because a child's first sample is
pinned to a sample of its parent's live path. That is why records are
parent-first and why there is one dispatch per depth and not one per
path.

### 7.3 Pose and clips

`PathPoseStage` plays clips as a pose layer under the deformers: a clip
gives each sample a posed position and frame, two layers can blend, and
the deformers then act on the pose instead of on the rest shape
(`PathSetResource.Reference*` returns the pose when a clip plays, else
rest). `PathClipPlayer` is the component. Clips come from the model
importer; see [Model Importer](../ModelImporter/Overview.md).

### 7.4 Deformers

```mermaid
classDiagram
    class IPathDeformer {
        <<interface>>
        +Record(CommandBuffer, in PathDeformerContext)
    }
    class IVertexDeformer {
        <<interface>>
        +Record(CommandBuffer, in VertexDeformerContext)
    }
    class PathBendOperation {
        <<plain C#>>
        cached kernel and property ids
    }
    class HostBoundComponent {
        <<abstract MonoBehaviour>>
        finds the host, registers on enable
        IControlSlotTarget
    }
    class SpatialDeformerComponent
    class PathDeformerComponent
    class VertexDeformerComponent
    class PathBendDeformer

    HostBoundComponent <|-- SpatialDeformerComponent
    SpatialDeformerComponent <|-- PathDeformerComponent
    SpatialDeformerComponent <|-- VertexDeformerComponent
    PathDeformerComponent <|-- PathBendDeformer
    PathDeformerComponent ..|> IPathDeformer
    VertexDeformerComponent ..|> IVertexDeformer
    PathBendDeformer --> PathBendOperation : wraps
```

A deformer is a plain C# **operation** (`Runtime/Paths/Deformers/PathDeformerOperations.cs`)
with its own compute file under `Shaders/Resources/ProcGeo/Deformers/`,
wrapped by a component. The operation caches its kernel and property
ids, binds the pipeline's buffers through the context's `BindInputs`,
and never names them. Tests run the operation directly, so they test
the code that ships.

| Component | Stage | Effect |
| --- | --- | --- |
| `PathOffsetDeformer` | Path | Moves samples by a vector |
| `PathBendDeformer` | Path | Bends by rotation |
| `PathTwistDeformer` | Path | Twists the frames |
| `PathWaveDeformer` | Path | A travelling wave along the path |
| `DynamicPathWaveDeformer` | Path | The same, through the dynamic path mode |
| `PathNoiseDeformer` | Path | Noise offsets |
| `PathTurbulenceDeformer` | Path | Wind-like turbulence, scaled by response, for trees |
| `PathAttractorDeformer` | Path | Pulls towards a target; aims from the previous pose and settles |
| `VertexNormalOffsetDeformer` | Vertex | Offsets the skinned surface along its normal |
| `RegionMotionDeformer` | Region | Moves a rigid piece (§8) |

Every spatial deformer has a falloff centred on its own transform, so
moving the component in the scene moves its influence.

**Response.** Each path sample carries a response between 0 and 1.
Deformer contributions are multiplied by it, which is how a trunk moves
less than a twig with no deformer knowing about trees.

## 8. Regions and channels

Both were added with the model importer and are part of the core
package.

**Regions** are the third way to move geometry, beside paths and the
simulation: a region is a set of vertices moved as one rigid piece.
`RegionDeformationPipeline` (`Runtime/Regions`) clears the region
transforms, lets each `IRegionDeformer` record, and applies them
(`RegionPipeline.compute`, `Deformers/RegionMotion.compute`).

**Channels** are per-vertex values for materials: extra mesh streams
that a shader reads as vertex data. Static channels are filled at
generation; dynamic channels are rewritten every frame by
`ChannelPipeline` (`Runtime/Channels`), which clears them and runs each
`IChannelEffect` in registration order after the motion stage. Four
effects exist: a band of an attribute (`AttributeBandChannelEffect`),
the displacement from rest (`DisplacementChannelEffect`), a value
sampled along a path (`PathSampleChannelEffect`) and the activity of a
region (`RegionActivityChannelEffect`).

How they are authored in Blender, and the scenes that show them, are in
[Model Importer](../ModelImporter/Overview.md).

## 9. Attributes, operators and debugging

- **Operators** (`Runtime/Attributes`) are GPU passes that produce an
  attribute from others: fill, remap, combine, normalise
  (`ScalarAttributeOperator`), and `GraphDistanceOperator`, which
  relaxes distance over the whole neighbour graph for a bounded number
  of iterations (at least 8, growing with the square root of the vertex
  count). `AttributeRecipe` runs a list of them.
- **`GeometryDebugOverlay`** (`Runtime.URP/Debug`) colours the mesh by
  an attribute, and draws the rest wireframe, vertices and normals. Its
  picking finds the nearest vertex on the CPU from a snapshot read back
  once.
- **`PathDebugOverlay`** draws any path set: samples, frames, hierarchy.
- Debug snapshots are taken on request, never per frame.
- Three URP shaders serve debugging: `ProcGeoAttributeDebug`,
  `ProcGeoChannelDebug`, `ProcGeoLines`.

## 10. Control slots

The package receives control through Control Signals slots
([Control Signals Design](../ControlSignals/Design.md) §10.2) and
through nothing else.

- **`ProceduralMeshControlSlots`** exposes the simulation and field
  parameters of a host (stiffness, damping, field amplitude) and an
  impulse event.
- **Every deformer component is a slot target.** Each declares a table
  of its parameters as `procgeo.<deformer>.<parameter>`, float or
  Vector3. A routed value overrides the serialized field without
  changing it, and clears when the component is disabled. The table of
  slots is in the Control Signals [Manual](../ControlSignals/Manual.md)
  §7.

So a control graph can bend a tree with the bass and strike a membrane
on the kick with no code in either package naming the other's types
beyond the slot interfaces.

## 11. What runs where

| CPU | Compute |
| --- | --- |
| Icosphere index tables | Icosphere vertices and indices |
| All parametric and tube geometry | Topology build |
| The tree plan, ring-hull mesh, hulls, junction remeshing | Normals and curvature |
| Skin, path-set and region binding data | Validation |
| Per-frame parameter marshalling and command recording | Graph distance and scalar operators |
| Step accumulation, pose layer selection | All fields |
| Debug overlay meshes and picking (readback once) | Simulation integrate and publish |
| The readback after generation | The whole path, pose, region and channel stages |

**Compute shaders** (`Runtime/Shaders/Resources/ProcGeo/`, loaded with
`Resources.Load`): `AttributeOps`, `EventFields`, `FieldOps`,
`GraphDistance`, `NeighbourSimulation`, `NoiseFields`, `Normals`,
`PathClear`, `PathPipeline`, `PathPose`, `RegionPipeline`,
`TopologyBuild`, `Validate`; `Channels/ChannelEffects`; and under
`Deformers/`: `PathAttractor`, `PathBend`, `PathNoise`, `PathOffset`,
`PathTurbulence`, `PathTwist`, `PathWave`, `RegionMotion`,
`VertexNormalOffset`. `Icosphere.compute` is in the generators assembly.

**Shared HLSL** (`Runtime/Shaders/Includes/`): `ProcGeoCommon`,
`VertexLayout`, `PathSet`, `RegionSet`, `Channels`, `SpatialFalloff`,
`Noise`, `VertexDeformer`. Vertex strides, noise and falloff are defined
once here.

**A limit to know:** a compute kernel may bind at most 8 writable
buffers (UAVs). The resolve kernel is at that limit, which is why
`PathSet.hlsl` declares the deformer outputs read-only there
(`PG_PATH_DEFORMER_OUTPUTS_READ_ONLY`). Adding a writable buffer to a
kernel can fail to compile on D3D.

## 12. Rendering

- **Mesh bridge only.** Geometry is drawn by a `MeshRenderer` from the
  mesh whose buffers the compute shaders write. There is no procedural
  or indirect draw path.
- **Materials** are stock URP or Shader Graph. `MaterialPropertyBlock`
  is avoided on these renderers because it breaks the SRP Batcher, and
  they are excluded from the GPU Resident Drawer.
- **Normals** are recomputed from vertex-to-face incidence after
  simulation, and either skinned or recomputed after path deformation.
- **Bounds** are rest bounds expanded by the stage's maximum
  displacement.
- **Motion vectors** are not written. `PreviousPositions` is allocated
  and refreshed only on reset.

## 13. Performance

The rules: no managed allocation in steady state, no readback per frame,
bounded dispatches, budgets as test assertions.

Measured for trees (Phase 6 M7, 2026-12-08; RTX 3060 Laptop, D3D12,
Editor), with the budget in brackets:

| Preset | Branches | Vertices | Triangles | Generation | Update | Dispatches | GPU memory |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Small | 7 | 1,177 | 2,350 | 12 ms (100) | 0.12 ms (0.5) | 13 | 0.75 MiB (2) |
| Medium | 21 | 2,906 | 5,808 | 30 ms (200) | 0.13 ms (0.5) | 13 | 1.9 MiB (4) |
| Large | 85 | 8,007 | 16,010 | 100 ms (500) | 0.14 ms (0.5) | 14 | 5.1 MiB (12) |

Steady-state allocation is 0 bytes. The update cost is flat across
sizes because it is bound by command submission, not by GPU work: that
is why the surface kernels are fused and the dispatch count is watched.

`BranchPerformanceTests` asserts these budgets. They are wall-clock
budgets and fail when the Editor is slow.

**Nothing else has been measured.** The simulation, the fields, the
parametric generators and single-path deformation have budgets in their
phase plans and no recorded results ([Backlog](Backlog.md)).

## 14. Extension guide

Outlines. Read an existing example of each before starting.

### 14.1 Add a generator

1. A settings class deriving from `GeometryGeneratorSettings`, in
   `Runtime.Generators` (or in another package, as the model importer
   does): `Validate`, `CreateGenerator`, `Clone`, `SameAs`.
2. A generator. Derive from `CpuGeometryGenerator` and fill a
   `CpuGeometryData` unless there is a measured reason to generate on
   the GPU.
3. To make it move by paths, return a `PathSkinningData` from
   `CreatePathBinding`; by rigid pieces, a `RegionBindingData` from
   `CreateRegionBinding`. Return neither to allow the simulation.
4. An Inspector section in `Editor.Generators`.
5. Tests: topology validation, attribute presence, a rendering smoke
   test, and a lifecycle test that leaves no buffer registered.

Nothing in `Runtime` or `Runtime.URP` changes.

### 14.2 Add a path or vertex deformer

1. An operation in `PathDeformerOperations.cs`, with cached ids.
2. A compute file of its own under `Deformers/`, using the shared
   includes and `BindInputs`. Mind the limit of 8 writable buffers.
3. A component in `Runtime.URP/Authoring`, in a file of its own,
   deriving from `PathDeformerComponent` or `VertexDeformerComponent`.
4. Its slot table (`ControlSlotDefinition[]`), and a row in the Control
   Signals Manual §7.
5. Tests that run the operation on a tube and on a tree, and the
   zero-allocation test.

### 14.3 Add a field

Implement `IGeometryField`, record one kernel that writes the
contribution buffer, and register it with the host from a component.
The accumulator and the solver do not change.

## 15. Testing

| Assembly | Location | Covers |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` (193 tests) | `Tests/EditMode` | Topology, the icosphere, CPU upload, the simulation (stability per frequency and preset), fields and operators, parametric generators, path deformation, path frames and pose, the surface stage, branch graphs, branch mesh quality, branch performance budgets, regions, channels, control slots on the mesh and on deformers |
| `Sonosthesia.ProcGeo.Tests.PlayMode` (10, plus an explicit spike) | `Tests/PlayMode` | Rendering smoke tests, field, path and branch rendering, the simulation in Play Mode, updates while off screen |

These tests need a GPU: run them in the running, graphics-enabled
Editor. With `-nographics` they fail with "Kernel not found".
`ReactiveGeometry/AGENTS.md` has the commands.

**Known failures.** On the last run on record (2026-12-12), 179 of the
193 Edit Mode tests passed. The 14 failures are all in branch meshing:
13 tests whose thresholds the current mesher does not meet on some
presets (`BranchMeshQualityTests`: mean triangle quality above 0.85,
neighbouring area ratio under 4, angle between neighbouring faces under
40 degrees), and `BranchPerformanceTests.Medium`. The three
`BranchPerformanceTests` are wall-clock budgets and also fail when the
Editor is slow (all three did on 2026-12-11). A change elsewhere is
judged against "the same failures, nothing new". See the
[Backlog](Backlog.md).

No test opens a demo scene ([Demos](Demos.md)).

## 16. Decisions and their reasons

Each entry gives the decision, the reason, what was rejected, and its
source in [Done](Done/) ("P1 §6" is section 6 of the Phase 1 document;
"Rework" is the review and rework log).

### 16.1 GPU buffers as the contract, a mesh as the output

- **Decision.** Compute shaders write straight into the raw vertex and
  index buffers of a `Mesh` drawn by a `MeshRenderer` (P1 §1.3, §6).
- **Reason.** No readback per frame, and stock URP materials, shadows
  and depth work unchanged. Spikes S1 and S4 confirmed it on D3D12 with
  no copy needed.
- **Rejected.** A CPU-side mesh as the canonical data. A procedural
  draw path was planned for lines and points and never built.

### 16.2 Topology separate from indices, committed once

- **Decision.** Simulation connectivity is a CSR graph ordered by vertex
  id, built once on the GPU (P1 §4).
- **Reason.** Determinism: the same integers on the same GPU and API.
  A fixed-width neighbour table was not stored, because nothing measured
  justified it.
- **Consequence.** A vertex with more neighbours than the sort allows
  fails generation; a radix-sort fallback was noted and not built (P1 §14).

### 16.3 A bounded mass-spring solver

- **Decision.** Semi-implicit Euler at a fixed step, capped catch-up,
  clamped velocity and displacement, ping-pong state (P2 §2, §5).
- **Reason.** Explicit Euler is unstable, and a frame must never cost
  an unbounded number of steps.
- **Rejected.** XPBD as the primary solver, bending and shear edges,
  collision: out of scope so far.

### 16.4 Fields add forces; the solver stays the authority

- **Decision.** A field writes a contribution buffer that is added in a
  fixed order. Noise is a field, not a generator. Continuous and event
  deformation are separate (P3 §6, P4 §3).
- **Reason.** A deterministic sum with no atomics; the rest shape never
  changes, so anything can be reset.

### 16.5 CPU generation is accepted

- **Decision.** Parametric and branch geometry are built on the CPU and
  uploaded by one generic path (Rework P5, R5).
- **Reason.** In Phase 4 and 6 these were already built on the CPU, then
  uploaded into about 16 temporary buffers and copied into the resource
  by dedicated kernels, only to satisfy a contract that said "record GPU
  commands". Generation is not a per-frame cost. The copy kernels were
  deleted.
- **Rejected.** Compute generation for everything, the Phase 1 plan.
  Only the icosphere keeps it.

### 16.6 One path pipeline for tubes and trees

- **Decision.** A single path is a path set of one. One pipeline, one
  skin binding with up to four influences, one set of deformers
  (Rework P1, R2).
- **Reason.** Phase 6 had been built as a second copy of the Phase 5
  path system: its own resource, pipeline, deformer interface and
  shader. Turbulence could not act on a tube and noise could not act on
  a tree. Merging closed three items of the Phase 6 definition of done.
- **Rejected for now.** Paths as line-topology `GeometryResource`s
  (Rework P7, R9). The path pipeline depends on structure that a CSR
  graph does not carry (parent-first ranges, one dispatch per depth,
  transported frames, pinned samples), so the merge would remove little
  code. Revisit when paths are drawn as lines without tubes, when paths
  couple beyond parent attachment, or when field operators should run
  on path samples.

### 16.7 Self-contained deformers

- **Decision.** Each deformer owns its kernel and binds inputs through a
  helper; operations are plain C# (Rework P2, R3).
- **Reason.** Before, a deformer looked up a kernel inside the
  pipeline's shader by name every frame and bound the pipeline's buffers
  by string. Adding a deformer meant editing the pipeline's shader, and
  each frame allocated. Now recording allocates nothing, and tests drive
  the shipping code instead of test doubles.

### 16.8 Branches keep their length

- **Decision.** Open paths flagged `Inextensible` are projected back to
  their rest segment lengths after the offsets (follow-the-leader), on
  by default for trees (Rework P3, R4).
- **Reason.** Turbulence and attraction add offsets across the tangent;
  without correction a bent branch gets longer.
- **Rejected for now.** Bending purely by accumulated rotation, which
  would make stiffness a per-segment angle limit. The projection was the
  cheaper fix.

### 16.9 The ring-hull branch mesh

- **Decision.** Sweep rings, cut them back at junctions, close each
  junction with the convex hull of its rings (Rework §8, R6).
- **Reason.** The first mesher (marching tetrahedra over a smooth-min
  distance field) made twigs about 50 % too thick, used a grid too
  coarse for the thinnest branches, bound vertices to the nearest
  samples of any branch so that close branches tore apart, and
  evaluated every grid point against every segment.
- **Consequence.** Siblings that are nearly parallel need a cut-back
  that grows as `r / tan(angle / 2)`; the generator rejects such
  settings instead of producing a bad mesh. Four children need a spread
  of 180 degrees for every seed to mesh: at 120 degrees half the seeds
  tested failed, which is why the Medium preset and the Phase 6 scene
  use 180. Siblings are placed symmetrically and each node is turned by
  the golden angle.

### 16.10 One host, and the settings choose the stage

- **Decision.** One `ProceduralMeshRenderer` holds serialized generator
  settings; state for a stage is allocated only when that stage is used
  (Rework P4, R7).
- **Reason.** A hard-coded generator enum had forced a second host for
  branches, with its generate, validate and material code copied; and
  every resource allocated full simulation state even when it never
  simulated.
- **Then.** The generators moved to their own assembly so that the host
  cannot name them, which let the model importer add a generator from
  another package ([Model Importer](../ModelImporter/Overview.md)).

### 16.11 Deformers as control slot targets, time from the host

- **Decision.** Every deformer declares a slot table; the host owns the
  clocks (Rework P6, R8).
- **Reason.** The Phase 6 definition of done asked that audio drive
  branch controls through Control Signals, and no slots existed. Time
  read from `Time.time` inside components could not be reset or stepped.

### 16.12 Inspectors as the interface

- **Decision.** From Phase 4 on, scenes have no run-time HUD; the
  component Inspectors are the interface (P4 §8).
- **Consequence.** The Phase 1 to 3 scenes have UI Toolkit panels and
  the later ones do not ([Demos](Demos.md)).

## 17. Known limitations

What the code does today. Work that would lift these is in the
[Backlog](Backlog.md).

- **Simulation and paths exclude each other.** Geometry bound to a path
  or to regions is never simulated. A tube cannot ripple as a spring
  mesh, and fields do not act on trees.
- **Triangles only.** `TopologyBuilder` and `GeometryResource` reject
  line and point topology. There is no procedural draw path.
- **Structural springs only.** No shear, bending, collision or volume
  constraint; no self-collision anywhere.
- **Graph distance relaxes the whole graph** for a bounded number of
  iterations instead of following a frontier.
- **Picking and debug snapshots are CPU work** on data read back once.
- **No motion vectors.**
- **Branch meshing has limits**: sibling angles that are too close are
  rejected, and the quality thresholds in the tests are not met on some
  presets.
- **One tree generator.** No L-system, root or vein generator, no
  multi-root or cyclic graph.
- **The vertex stage has one deformer** (`VertexNormalOffsetDeformer`).
- **One graphics API measured.** Everything on record is D3D12 on one
  machine.
