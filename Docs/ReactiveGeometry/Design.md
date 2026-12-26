# Reactive Geometry - Design

The architecture of `com.sonosthesia.procgeo` in the repository's Unity
project (`Unity/`) as it is now: after Phases 1 to 8, the rework that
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
`Unity/Packages/com.sonosthesia.procgeo/`. Diagrams use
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
10. [Controllable parameters](#10-controllable-parameters)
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
   value live in GPU buffers. Nothing is read back per frame but the
   touches of contact, and those only while a script listens for them,
   asynchronously, without waiting (since Phase 9, §6.5). Other
   readback happens once after generation (a failure flag and a
   validation result) and in editor tools and tests.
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
10. **The geometry does not know where control comes from.** A
    component lists its controllable parameters and takes values for
    them (§10); it does not know what sets them. The package depends on
    no control system: Control Signals (audio, Timeline, XR) reaches it
    through a bridge package that depends on both
    (`com.sonosthesia.procgeo.signals`).

## 2. Packages and assemblies

```mermaid
flowchart TB
    RT["Sonosthesia.ProcGeo.Runtime<br/>Runtime/"]
    GEN["Sonosthesia.ProcGeo.Generators<br/>Runtime.Generators/"]
    URP["Sonosthesia.ProcGeo.Runtime.URP<br/>Runtime.URP/"]
    ED["Sonosthesia.ProcGeo.Editor<br/>Editor/"]
    GED["Sonosthesia.ProcGeo.Generators.Editor<br/>Editor.Generators/"]
    BR["Sonosthesia.ProcGeo.Signals<br/>com.sonosthesia.procgeo.signals"]
    SIG["Sonosthesia.Signals.Runtime<br/>com.sonosthesia.signals"]
    BC["Sonosthesia.ProcGeo.Channels<br/>com.sonosthesia.procgeo.channels"]
    CH["Sonosthesia.Channels.Runtime<br/>com.sonosthesia.channels"]
    MI[com.sonosthesia.modelimporter]

    GEN --> RT
    URP --> RT
    BR --> RT
    BR --> SIG
    BC --> RT
    BC --> URP
    BC --> CH
    ED --> URP
    ED --> RT
    GED --> GEN
    GED --> ED
    MI --> RT
```

| Assembly | Owns | Must not |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Runtime` | The resource, attributes, topology, simulation and its stages, the surface wave (`Runtime/Waves`) and contact (`Runtime/Contact`), fields, paths with pose and clips, regions, channels, the CPU upload, the generator contract, the parameter interface (`Runtime/Parameters`, §10), every core compute shader | Name a concrete generator |
| `Sonosthesia.ProcGeo.Generators` | The icosphere, parametric and branch-tree generators, their settings classes, `Icosphere.compute` | Be referenced by anything but tests, scenes and its own editor assembly |
| `Sonosthesia.ProcGeo.Runtime.URP` | The host (`ProceduralMeshRenderer`), the authoring components, the debug overlays, three URP shaders | Reference `Generators`: it knows a generator only as `GeometryGeneratorSettings` |
| `Sonosthesia.ProcGeo.Editor` | Inspectors | |
| `Sonosthesia.ProcGeo.Generators.Editor` | The Inspector sections of the generators' settings | |
| `Sonosthesia.ProcGeo.Signals` (package `com.sonosthesia.procgeo.signals`) | `GeometryControlSlots`, the adapter from Control Signals slots to procgeo parameters; its Inspector is in `Sonosthesia.ProcGeo.Signals.Editor` | Be referenced by procgeo |
| `Sonosthesia.ProcGeo.Channels` (package `com.sonosthesia.procgeo.channels`, since Phase 9) | The bridge to Control Channels (§6.6): the `surfaceTouch` schema, `SurfaceTouchSource`, `SurfaceTouchPitch`; its Inspectors and the schema's registration in the Editor are in `Sonosthesia.ProcGeo.Channels.Editor` | Refer to anything but procgeo (`Runtime`, `Runtime.URP`) and the channels core; be referenced by procgeo or channels |

No procgeo assembly references Control Signals, Control Channels or the
sections built on it (the instrument, sound, MIDI, Link), no procgeo
`.asmdef` names them, and `package.json` lists none of their packages;
`DependencyTests` in `com.sonosthesia.testing` checks all three (§16.11). The bridges depend
on both sides, and have their rows in the same table; the name of the
bridge to channels does not begin `Sonosthesia.Channels`, so the rules do
not take it for one of Control Channels' own.
The instrument and sound are known only to the scenes that sound
(Phase 9, stage F):

```mermaid
flowchart LR
    PG[com.sonosthesia.procgeo]
    CH[com.sonosthesia.channels]
    BR[com.sonosthesia.procgeo.channels]
    IN[com.sonosthesia.instrument]
    SO[com.sonosthesia.sound]
    SC[Phase 9 scenes]
    BR --> PG
    BR --> CH
    IN --> CH
    IN --> SO
    SC --> BR
    SC --> IN
```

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
    B -- no --> D{UsesSurfaceStage?}
    D -- yes --> SF[SurfaceDeformationPipeline<br/>vertex deformers on the rest surface]
    D -- no --> C{Simulation Enabled?}
    C -- yes --> SM[NeighbourSimulation + SimulationScheduler + FieldAccumulator]
    C -- no --> ST[Static]
```

Exactly one of the four exists for a given geometry, and its buffers
are allocated only then. **Simulation and path deformation do not run on
the same geometry**: a tube or a tree cannot also be a spring mesh
(§17).

The surface stage was added by the model importer's phase 2 (M7,
2026-12-16) so that a geometry without paths can run the path
pipeline's vertex deformers: each update copies the rest surface into
the deformers' base buffers, runs them, clamps their offsets and
publishes, with normals recomputed or kept. No generator in this
package asks for it (`UsesSurfaceStage` is false by default); the
imported model's settings do. Its design and kernels are described in
[Model Importer Design](../ModelImporter/Design.md) §8.3, and the
attribute weight that deformers, channel effects and region deformers
share (`AttributeWeight`, `AttributeWeight.hlsl`) in §12.6 there.

Shape keys (model importer phase 2, M13) are not a fifth stage but a
pass in front of two of them. `ShapeStage` (`Runtime/Shapes`) holds a
`ShapeSetData` (names and model-space deltas) that the settings return
from `CreateShapes` (null by default, so no generator here has shapes).
Each update its `IShapeDriver`s add layers (a shape, a weight, an
optional attribute weight as a mask), and it accumulates them into one
offsets buffer, one dispatch of `Shapes.compute` per layer. The skin
kernel of the path pipeline adds the offsets to each vertex's rest
offset in its blended rest frame (the deltas are converted into those
frames when the pipeline is built), so a shape turns with the paths;
`PrepareSurface` adds them to the rest surface. With no layer both read
a flag and not the buffer, so the fused orders keep their dispatch
counts. Region-bound and simulated geometry gets no shapes. See
[Model Importer Design](../ModelImporter/Design.md) §8.5.

### 5.3 A frame

`Update()`, in Play Mode:

1. Run a pending regeneration.
2. If the renderer is not visible and *Update When Offscreen* is off,
   skip: clocks advance, pose drivers are driven, nothing is dispatched.
   Becoming visible catches up with one zero-time step.
3. Run the one motion stage (`IMotionStage`, `Runtime/Hosting`). The host
   makes it with the geometry and only steps, skips, catches up and resets
   it; the clock, the drivers and the pipeline are the stage's:
   - **path**: advance the path clock, drive the pose, execute the path
     pipeline with the registered path and vertex deformers (§7);
   - **region**: clear, record each region deformer, apply;
   - **simulation**: accumulate fields, ask the scheduler how many fixed
     steps are due, record that many steps (§6). Each step runs the
     solver, then the **simulation stages** in their order (since
     Phase 8: contact, §6.4, then the surface wave, §6.3); the stages see
     the positions the step wrote, and a force stage's force acts in the
     next step.
4. `MarkUpdated` with the expanded bounds.
5. Run the channel pipeline, if any, after the motion "so effects read
   the pose that is drawn" (§8).

There are two clocks: the motion stage's and the host's own for the
channels. No component reads `Time.time`; deformers receive time from the host, and
a reset of the base pose resets the clock.

Components find their host by walking up the hierarchy
(`HostBoundComponent`) and register on enable, through one pair of
methods: `IGeometryHost.Register` and `Unregister` take an
`IGeometryHostItem`, and what it does there is said by the interfaces it
implements (path, vertex or region deformer, channel effect, pose or
shape driver, stage source). `GeometryHostItems` keeps a list of each.
Fields given by a script (`RegisterField`) are kept apart, as they are
not components.
A **stage source** (`ISimulationStageSource`, Phase 8) is a component
that adds stages to the simulation. A source attaches its stages when it
registers, if the simulation exists, or when the host next generates
with one; it detaches them when the host releases its geometry, so a
stage never outlives the simulation it runs in.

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

**When the fields are recorded, and the event upload.** The host
records the fields only on a frame that takes at least one fixed step,
just before those steps; their forces act during the steps of that
frame. Each event field records the upload of the pool's events into the
command buffer (`DeformationEventPool.Prepare(CommandBuffer, float)`),
before its own dispatch, and the impulse field marks its impulses
consumed once it has recorded them. Both rules come from Phase 7 M6,
where the scene test of `Phase4/04_ImpulseAndWaveSources` found that
*Trigger Impulse* had no effect:

- the pool used to upload its events at once (`GraphicsBuffer.SetData`)
  while the dispatches ran later, with the command buffer. An
  `ImpulseWaveSource` puts an impulse field and a wave field on one pool,
  so the wave field's upload, made after the impulse was consumed,
  replaced the impulse field's before either dispatch ran;
- the fields used to be recorded on every frame, and a frame without a
  step (most frames, when the frame rate is above the 60 Hz step)
  consumed an impulse that no step then integrated.

`DeformationEventTests.ImpulseField_ActsWhenAWaveFieldSharesItsPool`
fails with the old upload. The force of an impulse still acts for every
step of the frame that records it, so its effect grows with the number
of steps in that frame ([Backlog](Backlog.md)).

`NoiseDeformationSource` and `ImpulseWaveSource` are the scene
components. They reference a host directly and register fields; their
transforms are the field origins.

### 6.3 Simulation stages and the surface wave

Since Phase 8 the solver's fixed step can carry **stages**: work that
must happen at the solver's rate and see its positions, without
reading anything back. `ISimulationStage` (`Runtime/Simulation`) is
called by `NeighbourSimulation` in a fixed order (`Order`, then the
order of addition): `BeginFrame` once per frame that steps,
`RecordStep` after each integrate, `RecordPublish` after the mesh is
published, `RecordReset` with the simulation's reset. A stage that is
also an `ISimulationForceStage` hands the solver a force buffer:
`NeighbourIntegrate` adds it to the external force, so the solver stays
the authority on position (§16.4). With no force (none given, or a
force gain of zero) the solver runs bit for bit as without the stage.

```mermaid
sequenceDiagram
    participant Host as ProceduralMeshRenderer
    participant Sim as NeighbourSimulation
    participant Wave as SurfaceWaveStage
    Host->>Sim: RecordFixedSteps(n)
    Sim->>Wave: BeginFrame (settings from SurfaceWave)
    loop n fixed steps
        Sim->>Sim: NeighbourIntegrate (+ the wave's force)
        Sim->>Wave: RecordStep: K x (footprint, WaveStep), then WaveBend
    end
    Sim->>Sim: PublishDynamicMesh
    Sim->>Wave: RecordPublish
    Host->>Host: channels (SurfaceWaveChannelEffect reads the wave)
```

**The surface wave** (`SurfaceWaveStage`, `Runtime/Waves`;
`SurfaceWave.compute`) is a state per vertex that travels over the
surface's neighbour graph. Two `float4` pairs, value `u` and rate `v`,
alternate like the solver's; x is the **deformation layer**, y, z and w
the **glow layer** as red, green and blue. Each layer has its own
speed `c`, damping `γ`, return `κ` and smoothing `ν`:

```text
(L u)_i = Σ_j (w_ij / A_i) (u_j − u_i)
a_i     = c² (L u)_i − γ v_i − κ u_i + ν (L v)_i
v_i    += dt_s · a_i ;  u_i += dt_s · v_i      dt_s = fixed step / K
```

- **The operator is the Laplacian of the rest surface.** `WaveWeights`
  runs once at generation: `w_ij` is half the sum of the cotangents
  opposite edge `ij`, clamped at zero where a triangle is obtuse, and
  `A_i` a third of the area of the faces at `i`, summed over the faces
  in their sorted order so the result is deterministic. So `c` is a
  speed in object units per second at every resolution, and a diagonal
  of a quad carries no weight. On a flat grid the operator gives 4 for
  `x² + z²`.
- **Stability.** The explicit scheme needs `c · dt_s · √(2 S_i) ≤ 1`,
  with `S_i = Σ_j w_ij / A_i`. The kernel lowers `c` at a vertex that
  would break it and counts it; the stage reads the largest `S_i` once,
  at generation, for the stable speed the Inspector shows. Smoothing,
  damping and return are capped where they would be unstable. More
  sub-steps (up to 4) carry a faster wave on a finer mesh.
- **Strikes.** A strike record (48 bytes) names a triangle's three
  vertices and their weights, an impulse, a glow colour, a contact time
  and the step it starts at. The kernel gathers, per vertex, the
  records that name it: the impulse enters the deformation layer's rate
  and the glow its value, by barycentric weight over the area, spread
  over the contact time by a raised cosine whose sum is 1. Both are
  totals over the surface: divided by the vertex's area, they are the
  same on a fine mesh and a coarse one. Contact therefore gives a
  strike's glow as a brightness times the area of the sphere's
  footprint (§6.4). The contact
  time is never under the time the **layer** takes to cross two edges at
  that vertex, so a strike is never sharper than the mesh carries. Each
  layer's floor uses its own speed: until Phase 9 both used the
  deformation layer's, so the glow, half as fast by default, entered in
  half the time its own mesh could carry (a fault, fixed where it was:
  Phase 9 R1, §16.14). A
  record needs no advancing: the elapsed time is computed from its
  start step. 1,024 records are contact's (one per sphere; 256 until
  Phase 9 raised the cap, §13.6); 8 more, after them,
  round robin, are for strikes from code (`SurfaceWave.Strike`, and its
  event parameter).
- **The footprint** (Phase 9 R2, `SurfaceWaveSettings.footprintRings`,
  0 to 8, default 0; the Phase 8 scenes have 4). A strike at one vertex,
  or at the three of a triangle, is a pulse narrower than the mesh can
  carry, and the wave showed it as saw teeth (§16.14). With rings,
  each sub-step first gathers what the strikes put in at each vertex
  (`WaveInject`), then spreads it over that many rings of the graph
  (`WaveSpread`, ping-pong, a rate of `0.5 / max(S_i, S_j)` times the
  slot weight, so the sum over the area is unchanged to 1e-4 %), and the
  step reads the spread amount (`WaveStepInjected`) instead of
  gathering it. Each ring is one more dispatch per sub-step: 2 + rings
  with rings, 1 without. With 0 the kernels and the bits are those of
  Phase 8.
- **Bending** (Phase 9 R4, `SurfaceWaveSettings.bending`, 0 to 100,
  default 0; the Phase 8 scenes have 1). The solver's surface came out
  rougher than the wave that pushed it at a strike's peak (§16.14). A
  bending term adds, after the sub-steps, `min(bending, 1 / (dt² S_i))
  · L(d) · deformation weight · rest normal` to the wave's force, where
  `d` is the displacement along the rest normal and `L` the same
  cotangent Laplacian; the cap keeps it within one step's stability.
  One dispatch per step (`WaveBend`); at 0 there is none, and the bits
  are those of Phase 8. The stage hands the solver a force buffer when
  the force gain or the bending is above 0.
- **The force.** In the last sub-step the kernel writes
  `forceGain · u.x · deformation weight · rest normal`; the solver adds
  it in the next step. A strike thus pushes the membrane, and the
  membrane's own stiffness and damping shape how it dips and settles.
- **Status.** Invalid values, lowered speeds and steps are counted on
  the GPU and read on request (`ReadStatus`), never per frame.
- **Fading.** A layer with `κ = γ² / 4` is critically damped: after a
  strike it returns at `γ / 2` per second, with no slow tail. The glow
  layer's default is so (speed 0.6, damping 5, return 6.25: about
  0.4 s). It was return 2 until Phase 8 M9: overdamped, with a mode
  that decays at 0.44 per second, and in the swarm scene the glow of
  one strike after another built up over the whole sphere. An
  overdamped layer fades at about `κ / γ`; an underdamped one rings.

What spike S2 measured, on Metal ([Phase 8 plan](Done/Phase8-Contact.md) §9.3): the front travels
within 7.3 % of the speed asked on the coarsest icosphere and within
3 % on finer meshes, the same along a diagonal of a grid as along an
axis (2 %), stays bounded for 10,000 steps at the stability limit, and
keeps the shape of a strike within 4 % (peak) and 16 % (width) across
three resolutions. A step costs about 0.01 ms at one sub-step; the
footprint and bending of the scenes (4 rings, bending 1) take the wave
at two sub-steps from 0.014 to 0.053 ms at frequency 16 and from 0.091
to 0.268 ms at frequency 64 (§13.5).

**The components.** `SurfaceWave` (on the host or below it) owns the
stage while the simulation exists, holds both layers' settings, the
force gain and the sub-steps, and strikes its strike vertex on its
event. `SurfaceWaveChannelEffect` carries the glow layer to a channel
three wide, or the deformation's magnitude to one wide (§8). One wave
per host.

### 6.4 Contact

Since Phase 8 small spheres touch a simulated surface, with **no Unity
physics and nothing read back** (owner, 2026-12-16). `ContactStage`
(`Runtime/Contact`, `Contact.compute`) is a simulation stage of order
0, so it runs after the solver and before the wave in every fixed step.
It holds a fixed number of slots (64 by default, 1,024 at most, D12;
256 at most until Phase 9's sweep, §13.6) in
the host's object space (D9), each a free sphere of a `ContactSphereSet`
or a driven sphere of a `ContactProbe`.

```mermaid
sequenceDiagram
    participant Sim as NeighbourSimulation
    participant C as ContactStage
    participant W as SurfaceWaveStage
    Sim->>C: BeginFrame: sets, surface settings, probe positions (ContactSurface)
    loop each fixed step
        Sim->>Sim: NeighbourIntegrate
        Sim->>C: Advance (move), then twice: Broad (closest triangle), Resolve (push out, bounce, strike)
        C-->>W: strike records
        Sim->>W: WaveStep: injects the strikes
    end
    Sim->>C: RecordPublish: the sphere mesh
```

**Five dispatches a step, one a frame**: Advance, then Broad and
Resolve twice (below).

- **Advance**, one thread per slot. A free sphere is drawn towards the
  closest point of the surface found at the last step (or towards its
  set's transform when the surface is out of its range, or always if
  the set says so), with gravity, drag and a seeded turbulence. Its
  speed relative to the surface is capped at half its radius per step,
  so it cannot cross the surface in a step, and the cap is counted. A
  driven sphere is placed along the line from where its transform was
  at the last frame that stepped to where it is now, by the step's share
  of the frame, ending the frame exactly on the transform; its velocity
  is that line over the frame's time.
- **Broad**, one thread per triangle of the live surface, as the solver
  has just left it. For each sphere: the distance to the triangle's
  centroid less the triangle's reach is a lower bound; if it is beyond
  the sphere's range, or cannot beat what the sphere already holds,
  skip; otherwise the exact closest point (`ContactGeometry.hlsl`), and
  `InterlockedMin` of the packed (distance level, triangle) into the
  sphere's entry. The level is `round(√(d / range) · 32767)` in 15 bits,
  finer near the surface; the triangle takes 17 (131,072 triangles at
  most). The read used to skip is not locked: the entry only decreases,
  so a stale read costs an atomic, never a result, and a minimum does
  not depend on the order of the threads, so the result is
  deterministic (D1).
- **Resolve**, one thread per slot: it resets its own entry (no clear
  is dispatched), recomputes the closest point and its barycentric
  weights in full precision on the triangle chosen, and takes the
  surface's velocity there from the three vertices. The normal runs
  from the closest point to the centre on the side the sphere came
  from, so edges and corners are round; a sphere that has crossed an
  open surface is pushed back along the face normal to that side, which
  is kept from the last step it was clear. A free sphere in the surface
  is moved out along the normal, and if it approaches, the normal part
  of its speed relative to the surface is reflected by its bounciness
  times the surface's restitution (at least the set's launch speed) and
  the tangential part damped by the friction. Probes are not pushed out
  and do not bounce.
- **Twice.** A push out of one triangle can put a sphere into the next
  one where the surface is concave, in a dent. A second search and
  resolve (`ContactStage.ResolvePasses`) resolves it against that one.
  A sphere cannot strike twice in a step, since it is in contact after
  the first pass; the counters of spheres in contact count on the last
  pass. Added at Phase 8 M9, when a trial of a softer solver limit let
  the dents grow deeper: with one pass a sphere of radius 0.05 ended a
  step 2.4e-3 inside the surface, with two 2.8e-4 (a third did no
  better; [Backlog](Backlog.md) §5).

**The life cycle.** A sphere that was clear and now overlaps the
surface **strikes** if it approaches faster than the surface's rest
speed; slower, it **rests** and does not strike. It is clear again only
when its gap passes a tenth of its radius. So a sphere lying on the
surface does not strike every step, a bounce strikes once, a probe held
in the surface strikes once, and the small hops at the end of a run of
bounces, which never clear, strike no more.

**The strike** writes the sphere's strike record in the wave (§6.3):
the triangle's three vertices and weights, and the step it starts at.

| Result | Formula |
| --- | --- |
| Impulse | `mass × approach speed × strike gain × deformation weight at the point`, negative (inward) from the side the rest normal points to |
| Contact time (width of the pulse) | `contact scale × radius × (0.5 + 1.5 × softness) / wave speed`, never under two edge lengths at the wave's speed (§6.3) |
| Glow | `sphere colour × surface tint × min(sphere glow × glow gain × impulse, glow limit) × π (radius × (0.5 + 1.5 × softness))²`: a brightness over the footprint, the disc whose radius the contact time is drawn from, given to the wave as a total (§6.3). Without the footprint (until M9) a glow of 1 was about 200 at a vertex of the frequency 16 icosphere and lit the whole sphere |
| Bounce | `bounciness × restitution` of the approach speed; tangential speed × `(1 − friction)` |
| Whether a touch strikes | approach speed above the rest speed |

The sign comes from the rest normal interpolated at the point, not the
triangle's winding, so a surface wound either way is struck inward.

**What exact covers (D2).** The closest point is on the triangles as
the solver has them at that step: a sphere bounces on a bulge where the
bulge is. One contact per sphere per step, the closest; the choice
between two triangles at nearly the same distance is quantised, and the
point is then exact on the one chosen. Spheres do not touch each other
(D13).

**Determinism and frame rate.** Every step's work depends only on the
state and the step: the same seed and steps give the same spheres and
wave bit for bit, and the same steps recorded one, two or four to a
frame give the same state (D20). A probe's strike falls at the same
step whatever the steps per frame.

**Status** (`ReadStatus`, on request, D15): strikes, spheres in contact
and resting at the last step, speed limits applied, invalid values (a
sphere that is not finite returns to its start), steps.

**The touch record** (since Phase 9, `ContactStage.TouchRecord`, 80
bytes, one per slot in `ContactStage.Touches`). Resolve writes it at
every pass, adding one writable buffer (five of the limit of 8, §11)
and no dispatch:

| Field | Holds |
| --- | --- |
| `Sequence` | Strikes of the slot since its reset; 0: never struck |
| `StrikeStep`, `Triangle` | The step and the triangle of the latest strike |
| `Position`, `Normal`, `RestPosition` | The point struck on the live surface, the normal from the surface to the sphere, and the same barycentric point on the rest shape, in the host's object space |
| `ApproachSpeed`, `GrazeSpeed`, `SurfaceSpeed` | The normal and tangential parts of the sphere's speed relative to the surface, and the surface's own speed towards the sphere, at the strike (before the bounce) |
| `Impulse`, `ContactTime` | As given to the wave (computed with no wave too, over a wave speed of 1) |
| `State` | Clear, in contact or resting, at the last pass (packed with the triangle: 30 bits and 2) |
| `Depth`, `SlideSpeed` | Now: how far the sphere is in the surface and its tangential speed against it; 0 when clear |
| `PartSpeed` | The speed it left at, set at the step it became clear (also when it left the range of every triangle), 0 again at its next strike |

The strike's fields are frozen at the strike; the rest follow the life
cycle. `ContactReset` clears the records of the slots it resets.

**The components.** `ContactSurface`, on the host or below it, holds
the surface's settings and the capacity, owns the stage while the
simulation exists, gathers the sets below the host and the probes that
name it, gives each its slots (sets first, then probes; what does not
fit is left out and reported), and before each frame that steps gives
the stage the sets' motion and the probes' positions. It needs a
`SurfaceWave` on the host; stage sources attach in order (the wave 0,
contact 10), and when one is added or removed those after it attach
again. `ContactSphereSet` draws its spheres' properties from ranges by
its seed (`ContactRandom`, the same on every machine), on a shell
around its transform. `ContactProbe` is one driven sphere that follows
its transform. Problems (no wave, no simulation, a scale that is not
uniform, too many triangles, spheres beyond the capacity) are reported
once and leave contact off. A wave on the host that is enabled but has
not attached yet is not a problem: while a scene opens, the surface can
be enabled before the wave beside it, which attaches next, and contact
attaches again after it.

### 6.5 Touches read back

Since Phase 9 a touch can reach the CPU, and only a touch: the touch
records of §6.4, read back asynchronously, and only while something
listens (§16.15). `ContactTouchReader` (`Runtime/Contact`, core
assembly; one per `ContactStage`, `TouchReader`) does the reading;
`ContactTouch`, `IContactTouchListener` and `ContactTouchEnd` are what
a listener sees. Nothing here names a channel.

```mermaid
sequenceDiagram
    participant H as Host
    participant C as ContactStage (GPU)
    participant R as ContactTouchReader
    participant L as Listeners
    H->>C: fixed steps of frame N (Resolve writes the touch records)
    C->>R: RecordPublish: the frame in the time table
    R->>C: request on the same command buffer, into a free array (if a listener)
    Note over C,R: two frames on Metal at 60 and 120 fps (spike S1)
    C-->>R: snapshot of frame N, at the start of frame N+2, before Update
    R->>R: per slot, against the last snapshot seen
    R->>L: TouchBegan, TouchChanged, TouchEnded, in slot order
```

- **When.** One request per frame that steps, queued in the stage's
  `RecordPublish` on the command buffer that holds the frame's steps
  (`CommandBuffer.RequestAsyncReadbackIntoNativeArray`), so the
  snapshot holds them. With no listener there is no request and no
  array: Phase 8's "nothing is read back" holds as before.
- **Without allocating.** Four native arrays of the buffer's size, made
  at the first listener, and one callback kept for the reader's life.
  With all four in flight a frame's snapshot is skipped and counted.
- **Decoding**, per slot against the last snapshot seen: a sequence
  that rose is a touch that **began** (if it rose by more than one, the
  strikes between are **lost** and counted; an open touch it replaces
  ends as `Lost`); an open touch whose state is clear has **ended**
  (`Clear`, with its part speed); an open touch still in contact has
  **changed**. A touch that began and ended between two snapshots
  gives both, in that order, in one delivery. A sequence that fell is a
  slot reset since.
- **Time.** A table of the last 64 frames that stepped (first step,
  steps, the simulation's time at the end, the step's length) gives a
  strike its time on the simulation's clock from its step
  (`StrikeTime`). Strikes older than the table are counted back from
  its oldest frame. `Age` is the time from the strike to the delivery:
  the simulation's time from the strike to the snapshot's last step,
  plus the game time (`Time.timeAsDouble`) from the frame that asked
  for the snapshot to the frame it arrived in; `StateAge` is the second
  part alone, the age of the state. A listener on another clock (a
  channel hub) places the strike at its own now less `Age`.
- **Resets.** A reset of the simulation ends every open touch (`Reset`),
  drops the snapshots in flight when they arrive and clears the time
  table; setting or freeing slots does the same for those slots (the
  other slots' touches come with the next snapshot). The stage's
  disposal ends every open touch; an array still in flight is released
  when its snapshot arrives, which is dropped.
- **Listeners.** Called on the main thread, in the frame a snapshot
  arrives. The first listener starts the reading: strikes made before
  it are not reported. When the last is removed, the open touches are
  forgotten without events. A listener may remove itself while it is
  told.
- **Counters** (`Counters`, free): snapshots requested, received,
  skipped, discarded and failed; touches begun, ended and lost; the age
  of the last snapshot decoded in frames and milliseconds, and the
  largest.

`ContactTouch` carries the slot, its group (the stage's touch groups,
`SetTouchGroups`: one per set or probe that holds slots, drawn or not;
until they are given, the mesh groups stand for them) and its index
there, the sphere's properties from the CPU's own table, the strike
(step, time, triangle, point, normal, rest point, the three speeds,
impulse, contact time), the state, depth, slide and part speed, and the
sequence, in the host's object space.

**For authors.** `ContactSurface.AddTouchListener` and
`RemoveTouchListener` are the whole of it: a script that wants touches
implements `IContactTouchListener` and registers in `OnEnable`. There
is no switch: a listener is the switch. The surface keeps its
listeners and registers them on every stage it makes, so they outlive
a regeneration (the open touches then end with `Reset`).
`TouchOwner(group)` gives the `ContactSphereSet` or `ContactProbe` a
touch came from (the sets first, then the probes, each in the order
of the hierarchy), and `TouchToWorld` the touch in world space:
points and normal through the host's transform, radius, depth and
speeds times its scale (uniform, Phase 8 D9); impulse, mass and contact
time stay the solver's. The Inspector shows the listeners and the
counters, free. A probe a test holds in a struck place may stop
touching: the wave dents the surface under it (§6.3).

**The order of the groups.** At each layout the surface sorts its sets
and its probes as the Hierarchy window lists them (by scene, then
depth first by sibling index; `HierarchyOrder`), and gives them their
slots and groups in that order. Until M11 they kept the order they
registered in, which is the order of `OnEnable`, and a loaded scene
does not fix it: in `03_TouchPropertiesHeard` the three kinds of
sphere, made small, middle, large, took the groups in another order,
and the rule *By set* gave the small sphere the large one's note. A set
moved in the hierarchy takes its new place at the next layout
(`ContactSurfaceTouchTests`). The order also seeds each set's spheres
(the set's index), so a scene's spheres may start elsewhere than they
did before; no Phase 8 scene depends on where.

### 6.6 Touches as a channel: the bridge

Since Phase 9 the package `com.sonosthesia.procgeo.channels` writes
touches to a channel of Control Channels, the one way a touch leaves
procgeo. It is a touch listener (§6.5) like any script.

**The schema `surfaceTouch`** (`SurfaceTouchSchema`, registered as the
MIDI bridge registers `note`; 29 floats). Lengths, points and speeds
are in the world. Names shared with `collision` and `touch` mean the
same, so a mapping written for one reads much of the other. It has no
`source` and no `actor`: those name interaction endpoints in the core's
schemas, and a consumer would look a slot number up as one.

| Field | Mode | Type | Meaning |
| --- | --- | --- | --- |
| `set` | Fixed | Id | The sphere set or probe, by its index on the surface (`ContactSurface.TouchOwner`) |
| `sphere` | Fixed | Id | The slot |
| `point`, `normal` | Fixed | Vector3 | Where the strike was; from the surface to the sphere |
| `place` | Fixed | Vector3 | The rest point over the host's rest bounds, each axis from −1 to 1 |
| `incidence` | Fixed | Float | 0 grazing to 1 perpendicular: approach speed over the speed |
| `approachSpeed`, `grazeSpeed` | Fixed | Float | As in `collision` |
| `surfaceSpeed` | Fixed | Float | The surface's own speed towards the sphere |
| `mass`, `momentum` | Fixed | Float | The sphere's mass; `mass × approachSpeed` |
| `impulse` | Fixed | Float | As given to the wave, as a size |
| `radius`, `softness`, `bounciness` | Fixed | Float | The sphere's |
| `colour` | Fixed | Color | The sphere's colour times the surface's tint |
| `depth`, `slideSpeed` | Changing | Float | How far in and how fast along, now |
| `partSpeed` | Final | Float | As in `collision` |
| `pitch` | Fixed | Float | A note number, fractions allowed; last, as in the core's pitched schemas |

**The source** (`SurfaceTouchSource`). It names a surface (or finds
one above it) and a channel, registers as the surface's listener, keeps
what it is told in a fixed queue of 2,048 and writes it in `Update`,
before the hub steps in `LateUpdate`: a begin with every fixed field,
a change with the two changing ones (one change waits per touch, the
latest), an end with `partSpeed`. A touch's lengths and speeds go
through `TouchToWorld`.

- **The time** (D19), a setting that acts from the next touch.
  *Aligned* (the default): a begin is due at its strike's time on the
  hub's clock plus the delay (0.05 s), the strike's time being the
  hub's time at the delivery less the touch's `Age`; it is written in
  the frame that time falls in, with the offset that places it there.
  So two strikes a step apart are two begins a step apart, whatever
  frames their snapshots came in. A begin due before the frame it is
  written in is placed at the frame's start and counted late. Changes
  and ends are placed at the delivery less `StateAge`, plus the delay,
  never before their begin. *Soonest*: each is written in the frame it
  arrives.
- **Filters.** A touch with a smaller impulse than the smallest is not
  sent (counted); a stream that lives longer than the longest life
  (2 s) ends `TimedOut`.
- **Ends.** A touch that clears or is lost ends `Released`; a reset of
  the simulation or a regeneration ends it `Reset`. A slot whose last
  stream has not ended when its next touch begins ends it there.
- **Problems** (reported once, nothing written): no surface; no channel;
  a channel of another schema.
- **Counters:** streams begun and ended, timed out, live and waiting;
  touches filtered, late, dropped (queue full), refused by the channel.

**The pitch** (D18, the owner's). The source asks the
`SurfaceTouchPitch` it names once per begin, at the delivery, in the
order touches are delivered (by snapshot, then slot); with none, or an
empty scale, the stream carries the source's default pitch (60). The
pitch source holds a scale (note numbers, fractions allowed) and a
rule:

| Rule | The note of a touch | Settings |
| --- | --- | --- |
| *Random* | Drawn by `ContactRandom` from the seed: the same seed and touches give the same notes | The seed; whether the note just given may come again at once |
| *Ascending* | `stride` places above the last, round to the bottom at the top | The stride, where it starts |
| *Descending* | The same, downward | The stride, where it starts |
| *By set* | The note at the index of the touch's set or probe, going round | |
| *By place* | The note at the touch's `place` along an axis, the scale spread evenly from −1 to 1 | The axis |

`SetScale` replaces the list while a scene plays without allocating
when its length is unchanged, and the counter keeps its place. The
Inspector shows the scale as note names (60 is C4) and the note last
given. A scale taken from a tuning and a scale of the instrument's
library is given by an adapter in the scenes' assembly, since no
package may refer to the instrument: `TouchScaleFromPitchSet` (in
`Phase9/Demos`) makes a `PitchSet` from a tuning and a scale of a
`PitchLibrary` by their ids, a root and a range of steps, and gives
the pitch source the notes its `Pitch(step)` gives, when enabled and
whenever a setting changes. Whether it belongs in a package is the
owner's decision ([Backlog](Backlog.md)).

**From a touch to a note** (Phase 9 M11; the scenes in
[Demos](Demos.md) §11). The channel of `surfaceTouch` is read by the
Virtual Instrument's `GestureMap`, which copies the stream's `pitch`
(it copies it from any schema with a float `pitch`), with the mapping
`Phase9/Mappings/SurfaceTouch.asset`; a `SoundMap` with a sound mapping per
patch and a `VoicePlayer` play the gestures on the wavetable instrument
(Virtual Instrument [Design](../VirtualInstrument/Design.md) §7; before
2026-12-26, that section's gesture voices, since removed). The
gesture mapping, written from `TouchScenePatches`:

| Gesture | Combine | Terms (range) |
| --- | --- | --- |
| `energy` | Largest | `momentum`, logarithmic (0.2 to 12) |
| `hardness` | Mean | `softness` inverted, with a floor of 0.15; `incidence`; `radius` inverted (0.04 to 0.12), from 0.2 to 1 |
| `brightness` | Sum | `radius` inverted, from 0.1 to 0.8; `grazeSpeed` (0 to 2), up to 0.3 |
| `pressure` | Largest | `depth` (0 to 0.05) |
| `motion` | Largest | `slideSpeed` (0 to 1) |
| `damping` | Mean | `softness`; `depth` |
| `position` | Largest | `place.x` and `place.z` (−1 to 1) |
| `lift` | Largest | `partSpeed` (0 to 4) |

`Mean` is the instrument's geometric mean, where a term at 0 gives 0:
without its floor, the softest sphere had a hardness of 0 whatever its
size and incidence (M11). The three patches (*Membrane Chime*, *Knock*,
*Tom*, from the factory's *Metal Hit*, *Wood Knock* and *Deep Tom*) have
no sustain and ring 0.22 to 0.32 s. Their sound mappings share one set of
rows: hardness shortens the attack of the amplitude and of the first
envelope (the amplitude's from 4 octaves longer at 0 to 2 shorter at 1:
the chime's attack is 1 ms, and at 2.5 octaves its soft and middle
onsets measured the same), energy lengthens the decay and raises the
first envelope's peak, brightness opens the cutoff and moves the
table's position, damping cuts the decay and the level, position pans,
lift lets the note ring a little longer. Offline, through
`GestureHarness` (`TouchSceneTests`), on each patch: a momentum of
0.3, 1.5 and 8 gave levels of about −29, −21 and −17 dB; three spheres
from large and soft to small and hard, onsets of 1.3 to 5.3 ms, 0.33
and 0 ms; from large and square to small and glancing, centroids rising
by 1.8 to 3.5 times. In `03_TouchPropertiesHeard`, live, the three
kinds' gestures had hardness 0.98, 0.72 and 0.36 and energy 0.24, 0.59
and 0.77, small to large.

**Touches in time** (Phase 9 M13, 2026-12-20). Measured live in
`04_ProbePad`, in Play Mode in the windowed Editor on the Mac (Apple
M3 Pro, Metal, Unity 6000.7.0f1, 48 kHz, the direct path), the probe
striking every beat, through the source, the gesture map and the
consumer to the wavetable instrument, 52 strikes per case, three runs
of each (`TouchDelayMeasurement`, explicit, category
`ProcGeoPerformance`; report `Temp/ReactiveGeometryScenes/touch_delay.txt`).
For each note, the engine frame it was sent for against the engine
frame of its strike: the engine's frame when its touch was delivered,
less the touch's age. The spacing of the notes is against the spacing
of the strikes on the hub's clock (the delivery's game time less the
age), from the second strike, as Virtual Instrument measures its own.

| Measure | 60 fps | 120 fps |
| --- | --- | --- |
| A touch's age at delivery | 2 frames: 33.3 to 35.3 ms, 34 on average | 2 frames: 16.7 to 18.1 ms, 17 on average |
| Notes for strikes | 52 for 52 in every case; none late, none not played | the same |
| From the strike to the note, *Aligned* (delay 0.05 s) | 70 to 86 ms, 77 on average (sd 3) | 61 to 78 ms, 67 on average (sd 3) |
| From the strike to the note, *Soonest* | 54 to 75 ms, 60 on average (sd 3 to 4) | 29 to 43 ms, 35 on average (sd 3) |
| Of which the engine's lead (the schedule frame against the engine's frame) | 2 to 15 ms, 8 on average | 3 to 15 ms, 9 on average |
| Spacing of the notes against the spacing of the strikes, *Aligned* | within −53 to 94 samples (2.0 ms) | within −72 to 55 samples (1.5 ms) |
| Spacing, *Soonest* | within −67 to 249 samples (5.2 ms) | within −98 to 66 samples (2.0 ms) |

So a note is heard at its strike plus: under *Soonest*, the touch's
age (two frames, the readback) and then a frame and the engine's lead
(about 26 ms at 60 fps, 17 at 120); under *Aligned*, the delay of
0.05 s and then the same frame and lead, as long as the age is under
the delay (it is, at both rates). The spread, about 3 ms, is the
lead's: where in the engine's buffer the frame falls. *Aligned* costs
16 ms at 60 fps and 33 at 120 against *Soonest*, and keeps the
spacing to within 2 ms. In `04_ProbePad` *Soonest* keeps it nearly as
well, because every strike there is two frames old when it arrives
and one step falls in each frame; where ages differ (several steps a
frame, a slow frame) *Soonest* moves a note by the difference and
*Aligned* does not (the source's tests). The audio device's own output
latency is not in these numbers. Against Virtual Instrument's
collisions (from the physics callback to the note, 16 to 17 ms on
average), a touch arrives two frames later, the price of reading it
back without waiting (§16.15). No player was built for a scene that
sounds, so the age in a player is not measured.

The bridge's tests (`Sonosthesia.ProcGeo.Channels.Tests.EditMode`):
its dependencies, the schema field by field, a probe's strike on a
moved, turned and scaled host as one stream (its fields in the world,
its time, its end), both time rules and a switch between them on
touches delivered by hand, a late touch, an end held to its begin,
changes, filters, the longest life, a regeneration, the problems, 0
bytes for 32 touches written, and the pitch source's rules.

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

`PathDeformationPipeline.Execute` records, in order, after the shape
pass when a shape layer is active (one dispatch per layer, §5.2; the
surface kernels of step 5 add its offsets to the rest offsets):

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
| `VertexAttributeOffsetDeformer` | Vertex | Offsets by amount × an attribute weight, along the normal, a direction attribute (turned with the surface) or an axis (model importer phase 2) |
| `VertexAttributeWaveDeformer` | Vertex | A wave along the normal whose phase is a scalar attribute, under an attribute-weight envelope (model importer phase 2) |
| `VertexAttributeNoiseDeformer` | Vertex | Noise of the rest position along the normal, scaled by an attribute weight (model importer phase 2) |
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
`IChannelEffect` in registration order after the motion stage, except
that an effect which reads the channels (`IChannelReadingEffect`) runs
after every effect that writes them. Eight effects exist: a band of an
attribute (`AttributeBandChannelEffect`), the displacement from rest
(`DisplacementChannelEffect`), a value sampled along a path
(`PathSampleChannelEffect`), the activity of a region
(`RegionActivityChannelEffect`), and since model importer phase 2 (M9b)
crests whose phase is an attribute (`AttributeWaveChannelEffect`, which
can follow a `VertexAttributeWaveDeformer`), a thresholded noise
(`AttributeNoiseChannelEffect`, the same field as
`VertexAttributeNoiseDeformer`), an afterglow of another channel
(`TrailChannelEffect`), and since Reactive Geometry Phase 8 the surface
wave (`SurfaceWaveChannelEffect`: the glow layer of the host's
`SurfaceWave` into a channel three wide, or the magnitude of its
deformation layer into one wide, §6.3). The channel's width must match
the mode; a mismatch, or a host with no wave, is shown in the effect's
Inspector, and with no wave it writes nothing. The trail is the only channel effect with state:
a buffer per host that decays by the channel clock's advance, so a
skipped update still ages it, and that empties on a new geometry. The
noise of both the deformer and the effect is `PG_DriftingNoise3` in
`Noise.hlsl`, with a CPU twin (`ValueNoise`) for tests.

How they are authored in Blender, and the scenes that show them, are in
[Model Importer](../ModelImporter/Overview.md).

## 9. Attributes, operators and debugging

- **Operators** (`Runtime/Attributes`) are GPU passes that produce an
  attribute from others. There is one, `GraphDistanceOperator`, which
  relaxes distance over the whole neighbour graph for a bounded number
  of iterations (at least 8, growing with the square root of the vertex
  count). The scalar operators of Phase 3 (fill, remap, combine) and the
  recipe that ran a list of them were removed on 2026-12-23 (owner's
  decision): nothing but their tests used them. `AttributeDependency`
  says which attribute a field or a deformer needs.
- **`GeometryDebugOverlay`** (`Runtime.URP/Debug`) colours the mesh by
  an attribute, and draws the rest wireframe, vertices and normals. Its
  picking finds the nearest vertex on the CPU from a snapshot read back
  once.
- **`PathDebugOverlay`** draws any path set: samples, frames, hierarchy.
- Debug snapshots are taken on request, never per frame.
- Three URP shaders serve debugging: `ProcGeoAttributeDebug`,
  `ProcGeoChannelDebug`, `ProcGeoLines`.

## 10. Controllable parameters

A component says which of its values may be driven from outside, and
takes them by index; procgeo does not know who drives them. Control
Signals reaches them through a bridge package.

```mermaid
classDiagram
    class IGeometryParameterTarget {
        <<interface>>
        Parameters
        SetFloat(index, value)
        SetVector3(index, value)
        RaiseEvent(index, timeOffset, payload)
        ClearOverrides()
    }
    class HostBoundComponent
    class ProceduralMeshParameters
    class GeometryControlSlots {
        target
        For(component)$
    }
    class IControlSlotTarget {
        <<interface, Control Signals>>
    }
    IGeometryParameterTarget <|.. HostBoundComponent
    IGeometryParameterTarget <|.. ProceduralMeshParameters
    IControlSlotTarget <|.. GeometryControlSlots
    GeometryControlSlots --> IGeometryParameterTarget : forwards writes
```

- **A parameter** (`GeometryParameter`, `Runtime/Parameters`) is a
  full name, `procgeo.<component>.<parameter>`, and a kind: float,
  Vector3 or event. A component lists its parameters in a fixed order;
  the index is how values reach it.
- **Every deformer, channel effect, the clip player, the region
  motion deformer and, since Phase 8, the surface wave**
  (`HostBoundComponent`, 25 components) is a parameter target. The
  surface wave's `strike` is the first event of a `HostBoundComponent`:
  `RaiseEvent` checks the kind and calls the component's `OnEvent`. A set value overrides the serialized field without
  changing it, and clears when the component is disabled, on
  `ClearOverrides`, or on a domain reload (the overrides are not
  serialized: Unity's hot reload kept them, and gave back an array that
  was null as an empty one, which the component then read past its end;
  Phase 8 M9); `TryGetOverride` reads the value held, for tests and
  Inspectors. A value that is not finite is ignored; an index out
  of range or of another kind throws, since whoever drives the component
  checks the kinds once, when it binds. The table of names is in the
  Control Signals [Manual](../ControlSignals/Manual.md) §7.
- **`ProceduralMeshParameters`** exposes a host's field and simulation
  values (pulse amplitude, directional strength, stiffness, damping) and
  an impulse event that fires an `ImpulseWaveSource`. Its values go to
  the host at run time; on disable the host gets back the values it had
  when the component was enabled.
- **The bridge**, `GeometryControlSlots` (package
  `com.sonosthesia.procgeo.signals`), is a Control Signals slot target
  for one parameter target on its GameObject: each parameter becomes a
  slot of the same name and kind (a float or Vector3 continuous slot, or
  an event slot with a float payload), and the slot's handle is the
  parameter's index. Names are resolved once; writes are forwarded and
  allocate nothing. On disable it clears its target's overrides, so a
  routed value never outlives its route. Left empty, its target is the
  only one on the GameObject; none or several is a problem, reported
  once and exposing no slot. Routes name the adapter; builders add one
  with `GeometryControlSlots.For(component)`, which reuses the adapter a
  component already has.
- **Inspectors** list a component's parameters under *Controllable
  parameters*, with how to add the adapter.

So a control graph can bend a tree with the bass and strike a membrane
on the kick, and neither procgeo nor Control Signals names the other's
types: only the bridge names both. `Phase7/01_TreeAndMembraneOnTrack`
does exactly that, on the demo track ([Demos](Demos.md) §9).

## 11. What runs where

| CPU | Compute |
| --- | --- |
| Icosphere index tables | Icosphere vertices and indices |
| All parametric and tube geometry | Topology build |
| The tree plan, ring-hull mesh, hulls, junction remeshing | Normals and curvature |
| Skin, path-set and region binding data | Validation |
| Per-frame parameter marshalling and command recording | Graph distance |
| Step accumulation, pose layer selection | All fields |
| Debug overlay meshes and picking (readback once) | Simulation integrate and publish, and its stages (contact, the surface wave, the sphere mesh) |
| The readback after generation | The whole path, pose, region and channel stages |
| Decoding the touch records read back, asynchronously and only while listened to (since Phase 9, §6.5) | The touch records (Resolve) |

**Compute shaders** (`Runtime/Shaders/Resources/ProcGeo/`, loaded with
`Resources.Load`): `EventFields`, `FieldOps`,
`GraphDistance`, `NeighbourSimulation`, `NoiseFields`, `Normals`,
`PathClear`, `PathPipeline`, `PathPose`, `RegionPipeline`, `Shapes`
(since model importer phase 2 M13, the kernel `AccumulateShape`),
`SurfacePipeline`, `SurfaceWave` (since Phase 8: `WaveWeights`,
`WaveReset`, `WaveStep`; since Phase 9 `WaveInject`, `WaveSpread`,
`WaveStepInjected`, `WaveBend`), `Contact` (since Phase 8: `ContactReset`,
`ContactAdvance`, `ContactBroad`, `ContactResolve`,
`ContactSphereMesh`), `TopologyBuild`, `Validate`; `Channels/ChannelEffects` (since M9b with the kernels `WriteAttributeWave`, `WriteAttributeNoise` and `WriteTrail`, since Phase 8 `WriteSurfaceWave`); and under
`Deformers/`: `PathAttractor`, `PathBend`, `PathNoise`, `PathOffset`,
`PathTurbulence`, `PathTwist`, `PathWave`, `RegionMotion`,
`VertexAttribute` (three kernels), `VertexNormalOffset`. `Icosphere.compute` is in the generators assembly.

**Shared HLSL** (`Runtime/Shaders/Includes/`): `ProcGeoCommon`,
`VertexLayout`, `PathSet`, `RegionSet`, `Channels`, `SpatialFalloff`,
`Noise`, `VertexDeformer`, and since Phase 8 `ContactGeometry` (the
closest point on a triangle, the bound used to skip a triangle, the
packing of a distance and a triangle into one `uint` for an atomic
minimum) and `SurfaceWave` (the strike record and its envelope).
Vertex strides, noise and falloff are defined once here.

**Metal.** Since Phase 8 (built on a Mac) every kernel function that
returns a value has one return: Metal's compiler warns of a possibly
uninitialised variable after an early return where D3D does not, and
the scene tests fail on a shader warning. Older functions were
rewritten so: five at Phase 8 M0 ([Phase 8 plan](Done/Phase8-Contact.md) §9.1), and at M9 the path pipeline's
`BasePosition` and `BaseDirection`, `PG_FalloffShape`,
`PG_SpatialFalloff`, the attribute weight's three shape functions,
the bend's and twist's `SmoothMask` and the event fields'
`evaluateImpulse` and `evaluateWave`. Every procgeo compute shader now
compiles on Metal with no message.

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
- **Spheres** (Phase 8, D8) are drawn the same way: one mesh holds a
  geodesic sphere of frequency 3 (92 vertices) per slot, one submesh per
  sphere set or probe so each has its material, and a kernel writes its
  vertex buffer (position, normal, and a colour whose alpha is the
  seconds since the sphere last struck, for a flash) on each frame that
  steps. A slot not in use collapses to a point. The mesh is drawn by a
  hidden `MeshRenderer` that `ContactSurface` puts under the host; its
  bounds are the surface's grown by the sets' reach and the probes.
  The mesh's vertex buffer is taken again whenever its submeshes change,
  because changing a mesh from the CPU may give it a new buffer.
- **Motion vectors** are not written. `PreviousPositions` is allocated
  and refreshed only on reset.
- **The glow material and the camera** (Phase 9 R6, R8; §16.14). The
  *Contact Glow* graph (written by the Phase 8 builder) gives the glow
  channel's emission a **soft knee** that keeps its hue: below
  `_KneeStart` the emission passes, above it the largest channel rolls
  off towards `_KneeLimit` and the others are scaled with it. The
  graph's defaults (1000, 2000) leave the emission as it was; the
  scenes' materials set 1 and 2.5. Each Phase 8 scene's camera has
  SMAA (high) and post-processing, and a global volume of the scene
  holds a **neutral tone mapper** (`Phase8/Materials/ContactVolume.asset`).
  Neither is in the shared pipeline asset, which stays as it was (D4).
  Open surfaces (the Möbius strip, the sine surface, the cylinder) use
  *Contact Glow Both Faces*, the same graph drawn on both faces. The
  Möbius strip's normals still turn at its join, where its two edges
  meet face to face.
- **Normals** stay area-weighted: angle weights were measured no
  smoother on these meshes (Phase 9 C5), so they did not change.

## 13. Performance

The rules: no managed allocation in steady state, no readback per frame
(but the touches, when asked: §6.5), bounded dispatches, budgets as test
assertions.

### 13.1 Two kinds of budget

| Kind | What | Where it runs |
| --- | --- | --- |
| Structural | Dispatches per update, GPU bytes, steady-state allocation (0 B), every buffer released | The regression run: they do not depend on how busy the machine is |
| Time | Generation and update milliseconds | The explicit category `ProcGeoPerformance`, run on purpose |

Time budgets were in the regression run until Phase 7 and failed
whenever the Editor was slow; the owner moved them out on 2026-12-15.
They are measured by one harness, `PerformanceProbe`
(`Tests/EditMode`): a warm-up, five runs (of 240 updates closed by one
synchronous readback, so the time covers recording, submission and GPU
execution; or of one generation), the median and the range of the
runs, and one report line with the conditions (GPU, graphics API,
Unity version, windowed or batch mode, focus, code optimization, commit)
written to the log and to `Temp/ProcGeoPerformance/<test>.txt`. The
Editor compiles managed code in Debug mode, where `Vector3` operators
are method calls: CPU-heavy code such as the mesher runs slower there
than in a player. Run them with:

```bash
unity command test run --mode editor --filter ProcGeoPerformance --filter-type Category --include-explicit true --json
```

(not `Performance`: the sound probe's throughput tests use that name.)
A time budget is twice the median of the baseline measurement (the
median of three run medians), rounded up to two significant figures; a
GPU-memory budget is set the same way from the measured bytes.

**Allocation is counted with the profiler counter `GC Allocated In
Frame`** (`AllocationProbe.SteadyAllocation` in `com.sonosthesia.testing`), not with
`GC.GetAllocatedBytesForCurrentThread`, which returns 0 in the Editor
whatever is allocated (found in Phase 7 M4; tests that used it proved
nothing). The counter is exact but counts every thread, and the Editor
allocates on its own threads now and then, so a steady-state window is
measured up to three times and the smallest figure kept: code that
allocates every frame shows in every window. `PerformanceProbeTests`
checks that the counter sees a 4 KB array. The profiler marker
`GC.Alloc` records time, not bytes.

### 13.2 Trees

Measured in Phase 7 M3, after the junction work (2026-12-15; RTX 3060
Laptop, D3D12, Unity 6000.7.0f1, windowed Editor, Debug code;
generation is the median of three runs of five, update the range of the
three medians), with the budget in brackets. Update is the path
pipeline with turbulence, attractor, wave and normal offset:

| Preset | Branches | Vertices | Triangles | Generation | Update | Dispatches | GPU memory |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Small | 7 | 1,897 | 3,790 | 108 ms (220) | 0.14 to 0.16 ms (0.37) | 11 | 1.2 MiB (2.5) |
| Medium | 21 | 6,944 | 13,884 | 1,141 ms (2,300) | 0.15 to 0.24 ms (0.43) | 11 | 4.4 MiB (9) |
| Large | 85 | 13,616 | 27,228 | 1,012 ms (2,100) | 0.29 to 0.32 ms (0.71) | 12 | 8.6 MiB (17) |

Generation costs 6 to 46 % more than in Phase 7 M1 (102, 808 and
695 ms), before M2 and M3 made the junction patches correct and
smoother. The spread between runs is large: a third run measured Large
at 1,416 ms. In Phase 7 M5 a better hash for the remesher's edge tables
(§13.4) took 4 to 7 % off (Small 103, Medium 1,084, Large 945 ms), with
the same meshes. Steady-state allocation is 0 bytes. The update cost grows little with
size because it is bound by command submission more than by GPU work:
that is why the surface kernels are fused and the dispatch count is
watched. Generation is almost all CPU meshing, most of it the junction
remesher (§16.9); Medium costs more than Large because its nodes have
four children, so its junction patches are larger.

The Phase 6 M7 figures (Medium 2,906 vertices, 30 ms) were measured
before the junction remesher was added, the same day; they no longer
describe the mesher.

### 13.3 Simulation and fields

Measured in Phase 7 M4 on the icosphere (2026-12-15; same machine,
focused, Debug code), with the budget in brackets. Step is one fixed
step; frame is one frame at 60 fps as the host runs it (the steps the
scheduler gives, then the publish), with no field; both are the median
of three run medians. GPU memory is with every field.

| Frequency | Vertices | Step | Frame | GPU memory |
| --- | --- | --- | --- | --- |
| 4 | 162 | 0.030 ms (0.06) | 0.036 ms (0.072) | 100 KiB (0.2 MiB) |
| 8 | 642 | 0.024 ms (0.048) | 0.034 ms (0.068) | 383 KiB (0.75 MiB) |
| 16 | 2,562 | 0.025 ms (0.05) | 0.032 ms (0.064) | 1.5 MiB (3) |
| 32 | 10,242 | 0.022 ms (0.044) | 0.038 ms (0.076) | 5.9 MiB (12) |
| 16, maximum preset | 2,562 | 0.022 ms (0.044) | 0.019 ms (0.038) | |

A step costs the same at every size: below about 10,000 vertices the
time is recording and submission, not GPU work. The maximum preset steps
at 120 Hz, so at 60 fps it takes fewer steps per frame than the nominal
one.

What each field adds to a frame at frequency 16: graph pulse 0.029 ms
(0.058), directional 0.023 (0.046), simplex noise 0.033 (0.066), Voronoi
noise 0.043 (0.086), one impulse per frame 0.098 (0.2), a full impulse
pool (32 per frame) 0.155 (0.31), one wave 0.078 (0.16), a full wave
pool (32) 0.078 (0.16); all together 0.25 (0.5).

These budgets are tens of microseconds, and the medians of separate runs
differ by up to a factor of two, so a busy machine can fail one.

Structural, in the regression run: 0 bytes in 240 frames with every
field; dispatches: one integrate per step, one publish per frame that
steps, and for the fields one clear plus three per field (clear, the
field, add); 21 per frame at 60 fps with all six fields
(`NeighbourSimulation.DispatchCount`, `FieldAccumulator.DispatchCount`).
Until M4 a frame allocated about 1.5 KB (parameter validation and
closures), unseen because of the broken counter (§13.1).

### 13.4 Parametric surfaces, tubes and single paths

Measured in Phase 7 M5 (2026-12-15; same machine, focused, Debug code;
the median of three run medians), with the budget in brackets.
Generation covers the CPU build, upload, topology, attributes,
validation and the readback:

| Geometry | Vertices | Generation | GPU memory |
| --- | --- | --- | --- |
| A surface at 32 × 16 (the default) | 544 to 561 | 5.4 to 8.1 ms (11 to 17) | |
| A surface at 256 × 128 (the largest the settings allow) | 32,768 to 33,153 | 211 to 244 ms (430 to 490) | 15.4 to 15.5 MiB (31) |
| A tube at 32 × 16 (five types) | 512 or 528 | 4.9 to 5.7 ms (9.9 to 12) | 246 to 250 KiB (0.49 MiB) |

At 256 × 128 most of the generation is the CPU build (160 to 260 ms).
Each case has its own budget in `ParametricPerformanceTests`.

**Edge keys.** Vertex pairs packed in a 64-bit key, `(a << 32) | b`, are
hashed by the runtime as `a ^ b`; the edges of a mesh share few such
values (142 for the 98,304 edges of a 256 × 128 grid), so a dictionary of
them degrades towards a list. Until Phase 7 M5 this made a 256 × 128
surface take 5.5 to 9.6 s to generate. Every vertex-pair table in
procgeo takes `EdgeKeyComparer`, which multiplies the key by a 64-bit odd
constant first; a new one should too.

Single-path deformation on the torus-knot tube, one update with the
deformers named (the Phase 5 set is bend, dynamic wave and normal
offset; "every" is the seven path deformers and the normal offset):

| Tube | Vertices | None | Phase 5 set | Every deformer | GPU memory |
| --- | --- | --- | --- | --- | --- |
| 64 × 12 (the Phase 5 scenes) | 768 | 0.091 ms (0.19) | 0.146 ms (0.3) | 0.192 ms (0.39) | 475 KiB (0.93 MiB) |
| 256 × 24 | 6,144 | 0.193 ms (0.39) | 0.356 ms (0.72) | 0.356 ms (0.72) | 3.7 MiB (7.4) |

Dispatches: 4 with no deformer (clear, one resolve, the two passes of
the surface stage), plus one per deformer, plus one for the surface
stage when a vertex deformer runs: 8 with the Phase 5 set, 13 with
every deformer. 0 bytes allocated in steady state.

### 13.5 The surface wave and contact

Measured in Phase 8 M10 (2026-12-20; **Apple M3 Pro, Metal**, Unity
6000.7.0f1, the windowed Editor, Debug code; not comparable with the
D3D12 figures above), on the icosphere, the nominal preset, one fixed
step a frame (60 fps). Each figure is what the part **adds** to a
frame, measured against the frame without it in the same test: the
median of three run medians, with the budget in brackets
(`ContactPerformanceTests`, category `ProcGeoPerformance`).

The wave, against the solver alone:

| Frequency | Vertices | K = 1 | K = 4 |
| --- | --- | --- | --- |
| 16 | 2,562 | 0.008 ms (0.016) | 0.026 ms (0.052) |
| 32 | 10,242 | 0.010 ms (0.020) | 0.035 ms (0.070) |

At two sub-steps, the scenes' setting, without and with the remedies of
Phase 9 (4 footprint rings and bending 1, §6.3), measured at Phase 9 M5
(2026-12-20, one run of five medians; `RemediedWaveMeetsTimeBudget`):

| Frequency | Vertices | K = 2 | K = 2, 4 rings, bending 1 |
| --- | --- | --- | --- |
| 16 | 2,562 | 0.014 ms (0.028) | 0.053 ms (0.11) |
| 32 | 10,242 | 0.019 ms (0.038) | 0.069 ms (0.14) |
| 64 | 40,962 | 0.091 ms (0.19) | 0.268 ms (0.54) |

The footprint adds 2 + 4 dispatches per sub-step and bending one per
step, so at the small meshes submission is again most of it; at
frequency 64 the rings' work over the vertices shows.

Each kept remedy alone (Phase 9 M13, 2026-12-20, the median of three
runs; the same test). The two others the plan named, the normal pass
and motion between steps, were not kept (§16.14) and have no budget:

| Frequency | K = 2, 4 rings | K = 2, bending 1 |
| --- | --- | --- |
| 16 | 0.049 ms (0.098) | 0.020 ms (0.040) |
| 32 | 0.065 ms (0.13) | 0.024 ms (0.048) |

These are the whole wave with the one remedy: against the wave at
K = 2 alone (0.014 and 0.019 ms), the footprint adds about 0.035 and
0.046 ms and bending about 0.006 ms. The footprint is most of the
remedies' cost.

Contact, against the solver and the wave (K = 1): a swarm drawn to the
sphere, stirred and thrown off at each strike, so that spheres touch
all the time (450 to 11,000 strikes in a test):

| Frequency | Triangles | 16 spheres | 64 spheres | 256 spheres |
| --- | --- | --- | --- | --- |
| 16 | 5,120 | 0.049 ms (0.097) | 0.110 ms (0.22) | 0.412 ms (0.83) |
| 32 | 20,480 | 0.067 ms (0.14) | 0.150 ms (0.30) | 0.681 ms (1.4) |

**The reference frame** ([Phase 8 plan](Done/Phase8-Contact.md) §5.8): frequency 16, 64 spheres, the
wave, the glow channel and the sphere mesh written, on the host as Play
Mode runs it, against the host's simulation alone: **0.108 ms
(0.22)**. Drawing the spheres is not in it (no camera renders in the
test). It is under the 0.5 ms at which D18 would have had it reported
to the owner before setting a budget.

With Phase 9 (M13, 2026-12-20, three runs; `ReferenceFrameTime`,
`ReferenceFrameWithTouchesReadTime`, `ReferenceFrameWithEverythingTime`),
against the same host alone:

| The reference frame | Adds (budget) | Of which the listener |
| --- | --- | --- |
| As in Phase 8, the touch record written, no listener | 0.123 ms (0.22) | none |
| With a listener on the touches, and a wait each frame | 0.277 ms (0.56) | 0.135 ms |
| With the remedies (4 rings, bending 1), a listener and a wait | 0.313 ms (0.63) | 0.154 ms |

- **The touch record without a listener** costs about 0.015 ms more
  than Phase 8's frame: the record is written in the resolve pass,
  with no dispatch of its own (§6.5).
- **The wait is not the listener's.** In Edit Mode only
  `AsyncGPUReadback.WaitAllRequests` delivers a snapshot, and it stalls
  the CPU until the GPU is done. So the test times the same frame with
  the wait and no listener, then with the listener; the difference is
  the listener's: the request, its copy and the decoding of the
  snapshot, about 0.14 to 0.15 ms with the GPU waited for each frame.
  In Play Mode nothing waits, and a snapshot arrives two frames later
  (below, *Touches in time*); this figure bounds that cost, it does not
  measure it.
- **The budgets** are on what the whole adds; each test also writes the
  listener's part. 282 and 286 touches were read in each pass, none
  lost, every snapshot received.

What the figures say:

- **The wave costs little.** A sub-step is one dispatch over the
  vertices; four cost about three times one, and quadrupling the
  vertices adds about a third: submission, not GPU work, is most of it.
- **Contact grows with the spheres.** Each sphere's thread walks every
  triangle the broad phase gives it, so the cost grows with the spheres
  and, less, with the triangles; 16 spheres cost about half of 64,
  since the five dispatches cost something whatever runs in them.
  Contact runs search and resolve twice a step since Phase 8 M9
  (§6.4), so about half of these figures is the second pass.
- **256 spheres on 20,480 triangles** is the one case near a
  millisecond, and the case to watch if scenes grow. The broad phase is
  where to look first (Backlog).
- **Noise.** For the smallest case two of the three baseline runs read
  0.015 ms, and every one of seven runs after them 0.045 to 0.055 ms;
  its budget is from the median of the ten (0.0485 ms), not of the
  three. The other cases moved by less than 10 % between runs.

Structural, in the regression run:

- **GPU memory** of the solver, the wave and contact with every slot
  used: 316 KiB at frequency 16 with 64 spheres (640 KiB), 1,219 KiB
  at frequency 32 with 256 (2,500 KiB); every buffer released
  (`ContactMeetsStructuralBudget`).
- **Dispatches:** K per step for the wave (K × (2 + rings) with a
  footprint, and one more per step with bending:
  `SurfaceWaveRemedyTests`), five per step for contact
  (Advance, then Broad and Resolve twice), one per frame that steps
  for the sphere mesh, one per frame for the glow channel effect
  (`SurfaceWaveComponentTests`, `ContactStageTests`).
- **0 bytes** in steady state with contact, a probe, the wave and the
  channel (`ContactComponentTests`, `SurfaceWaveComponentTests`), and
  with touches read back to a listener, touches beginning and ending
  (`ContactSurfaceTouchTests`).
- **Reading touches** (since Phase 9): the touch records add 80 bytes a
  slot (80 KiB at the cap of 1,024) and no dispatch; with a listener,
  one asynchronous request a frame that steps and four arrays of the
  records' size on the CPU; without one, nothing. A listener changes
  no bit on the GPU (`ContactTouchTests`).

**The bridge's cost per stream** (Phase 9 M13, 2026-12-20; explicit
`SurfaceTouchCostTests`, category `ProcGeoPerformance`; report
`Temp/ProcGeoPerformance/bridge_cost.txt`), measured as Virtual
Instrument measured its gesture map: the hub stepped on a manual clock
with live touches whose depth and slide speed change every frame, once
written by a writer of the test's (the channel alone) and once told to
the source as the reader tells it and written in its tick; best of five
runs of 600 frames, the median of three such measurements, Edit Mode:

| Live streams | The channel alone (µs a frame) | With the source | The bridge | The bridge per stream |
| --- | --- | --- | --- | --- |
| 1 | 0.4 | 1.0 | 0.5 | 0.55 |
| 8 | 2.1 | 6.1 | 3.9 | 0.48 |
| 32 | 7.6 | 24.1 | 16.5 | 0.52 |
| 64 | 15.2 | 51.4 | 36.5 | 0.57 |

About half a microsecond a stream a frame, growing with the streams
and nothing else: the listener's queue and the writing of the fields.
It is a third of what the gesture map costs per stream
([Virtual Instrument's Design](../VirtualInstrument/Design.md) §10). There is no budget, as for the map.

### 13.6 The capacity sweep

Phase 9 (M3, M4; 2026-12-20) measured how far contact goes on this
machine: the icosphere at six sizes against a swarm that doubles from
16 spheres, until one frame of geometry costs **5 ms** or the scene
renders a median frame over **10 ms** (100 frames a second), whichever
breaks first, then bisected to the nearest 8 spheres
([plan](Done/Phase9-TouchesSeenAndHeard.md) §5.3).

**How it measures.** Two passes, because one needs a camera and the
other must not depend on one:

- **Geometry**, in Edit Mode: one frame of the host as Play Mode runs
  it with one fixed step (the solver, contact, the wave at two
  sub-steps, the publish, the glow channel, the sphere mesh), 240
  frames closed by one readback, five runs, the median
  (`PerformanceProbe.Updates`). The explicit tests
  `ContactCapacityTests` (category `ProcGeoCapacity`).
- **Frame rate**, in Play Mode: the scene `Phase9/Sweep` and its
  `CapacitySweepRunner`, vertical sync off, no frame-rate target; for
  each point 2 s to settle after the host has generated and 10 s
  measured. It records the median, the 95th percentile, the worst, the
  mean (1000 / frames a second), the median of the frames that step,
  and the steps per frame. It first measures the scene with its host
  off: if that alone were under 100 frames a second, the Editor's
  figures would be void.
- **The workload** is Phase 8's swarm (the sphere set's defaults, seed
  7, a launch of 1: drawn to the surface, stirred, thrown off at each
  strike; about two strikes per sphere per second), the nominal preset
  (a step of 1/60 s), the wave at two sub-steps.

`ContactCapacitySweep` (*Sonosthesia > Reactive Geometry > Phase 9 >
Run Capacity Sweep*, or `ContactCapacitySweep.Run()` from the CLI) runs
both and joins them into `Unity/Temp/ProcGeoCapacity/frontier.md`;
*Build Capacity Sweep Player (macOS)* builds the scene alone as a
player that runs the frame-rate pass with `-capacityOut <folder>`.

**The cap broke first.** At 256 spheres, the cap of Phase 8, every
size was inside both budgets: 256 spheres on 128,000 triangles cost
2.73 ms of geometry. So the cap was raised to **1,024**
(`SurfaceWaveStage.MaximumContactStrikes`, which
`ContactStage.MaximumCapacity` follows; the strike records grow by
36 KiB, and the code strikes start after the contact records through a
uniform, so a capacity of 256 or less runs as before) and the sweep
run again. The triangle cap (the 17 bits of the packed minimum) was
not reached: the largest size has 128,000 triangles.

**The frontier** (Apple M3 Pro, Metal, Unity 6000.7.0f1; geometry in
the windowed Editor, Debug code, not focused; frame rate in a macOS
player, not a development build, at 1920 × 1080, focused; three runs of
the Editor's two passes and one of the player):

| Vertices | Triangles | Spheres within 5 ms | Geometry at the frontier | Spheres at 100 fps | Player at 1,024 spheres: median / mean / 95th percentile | First to break |
| ---: | ---: | ---: | ---: | ---: | --- | --- |
| 2,562 | 5,120 | 1,024 | 2.10 ms | 1,024 | 0.62 / 0.69 / 0.95 ms | the sphere cap |
| 5,292 | 10,580 | 1,024 | 2.27 ms | 1,024 | 0.63 / 0.73 / 1.17 ms | the sphere cap |
| 10,242 | 20,480 | 1,024 | 3.45 ms | 1,024 | 0.66 / 0.85 / 1.90 ms | the sphere cap |
| 20,252 | 40,500 | **968** | 4.99 ms | 1,024 | 0.72 / 1.05 / 3.76 ms | 5 ms |
| 40,962 | 81,920 | **624** | 4.99 ms | 1,024 | 0.92 / 1.74 / 6.33 ms | 5 ms |
| 64,002 | 128,000 | **448 to 464** | 4.88 to 4.95 ms | 1,024 | 1.21 / 4.07 / 13.9 ms | 5 ms |

What the figures say:

- **The 5 ms of geometry breaks first at every size above 20,480
  triangles**, and the sphere cap below it. The frame rate never
  breaks: the player renders even 1,024 spheres on 128,000 triangles at
  about 245 frames a second, every one of the 60 steps a second taken.
  The geometry pass waits for the GPU at the end of its window; in a
  rendered frame the step's GPU work overlaps the frames that follow,
  so most frames take no step and cost about half a millisecond. The
  geometry pass is therefore the worst frame, not the mean, as the
  plan expected; the 95th percentile of the player shows the steps
  arriving (13.9 ms at the largest point).
- **Repeatable.** The three Editor runs agree within 1 % at every
  fixed point, and the frontier moved by one bisection step (464, 464,
  448) only at the finest size, where 448 to 472 spheres all cost
  4.9 to 5.1 ms.
- **The Editor's frame rates count, and are lower.** The empty scene
  renders at about 1,000 frames a second in the Editor (Game view
  1481 × 1125) and about 2,800 in the player; the Editor's mean frame
  at 1,024 spheres on 128,000 triangles is 4.8 ms, the player's 4.1.
- **The cost is the product.** A least-squares fit over the 58 points
  of one run gives about 0.0018 ms per sphere plus 8 × 10⁻⁸ ms per
  sphere and triangle (within 25 % from 256 spheres up): at the finest
  size's frontier the product is about 85 % of the frame. Two parts grow with it, every
  triangle against every sphere in contact's broad phase and every
  vertex against every strike record in the wave (it reads as many
  records as there are slots), and the frame cannot tell them apart:
  on the icosphere the triangles are twice the vertices. A profile per
  dispatch would; it is the first step of the Backlog's "A broad
  phase".

**Again with the remedies and the touches read** (M12, 2026-12-20).
The table above was measured before the remedies (§6.3: the footprint
of 4 rings and the bending of 1, which the scenes have) and before the
touches could be read. The sweep has two switches since, `remedies`
and `reading` in `settings.txt` (both on by default; `Run(remedies:,
reading:)`), named in each line's conditions and in the heading of
`frontier.md`. With both on, one run of the Editor's two passes:

| Triangles | Spheres within 5 ms: before (M4) / with both (M12) | Geometry at the frontier (M12) | Spheres at 100 fps (M12, Editor) | Editor frame at the frontier: median / mean |
| ---: | --- | ---: | ---: | --- |
| 5,120 | 1,024 / 1,024 | 2.50 ms | 1,024 | 1.41 / 1.44 ms |
| 10,580 | 1,024 / 1,024 | 2.55 ms | 1,024 | 1.42 / 1.57 ms |
| 20,480 | 1,024 / 1,024 | 3.96 ms | 1,024 | 1.49 / 1.56 ms |
| 40,500 | 968 / **896** | 4.97 ms | 1,024 | 1.57 / 1.90 ms |
| 81,920 | 624 / **584** | 4.98 ms | 1,024 | 1.77 / 3.33 ms |
| 128,000 | 448 to 464 / **424** | 4.78 ms | 1,024 | 1.60 / 2.08 ms (at 512) |

- **7 to 9 % fewer spheres** where 5 ms breaks; below 20,480 triangles
  the sphere cap still breaks first. At 1,024 spheres on the smallest
  mesh one frame of geometry rose from 2.10 to 2.50 ms. M13 parted the
  two on the reference frame (§13.5): the remedies add about 0.03 to
  0.05 ms at the small meshes, and the listener about 0.15 ms, a bound
  measured with a wait each frame. Measured again at Phase 9's close
  (M14), the geometry pass gave the same frontier within 3 %: 872, 576
  and 424 spheres.
- **How the geometry pass reads.** In Edit Mode only
  `AsyncGPUReadback.WaitAllRequests` delivers a snapshot, so with a
  listener each timed frame first takes the snapshot of the frame
  before: one frame in flight, where the frames without a listener run
  ahead to the end of the run. Without it the reader's ring of four
  filled in the first frames and every later request was skipped (1,316
  of 1,320). The figure is a bound on the reading's cost; the frame-rate
  pass reads as Unity delivers, once a frame.
- **The frame rate still never breaks**: all 42 points of the
  frame-rate pass within 10 ms, the largest (1,024 spheres on 128,000
  triangles) a median of 4.8 ms and a mean of 5.8 in the Editor, with
  19,103 strikes in its 10 s (about two a sphere a second) and a
  listener reading the touches (the sweep does not count those lost;
  `05_DenseSwarm`'s test does, and lost none).

`Phase9/05_DenseSwarm` takes the finest size with a fifth to spare:
336 spheres on 128,000 triangles ([Demos](Demos.md) §11).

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
4. Its parameter table (`GeometryParameter[]`, built with
   `FloatParameter` and `Vector3Parameter`, read through `Controlled`),
   and a row in the Control Signals Manual §7. The bridge needs no
   change: it reads the table.
5. Tests that run the operation on a tube and on a tree, and the
   zero-allocation test.

### 14.3 Add a field

Implement `IGeometryField`, record one kernel that writes the
contribution buffer, and register it with the host from a component.
The accumulator and the solver do not change.

## 15. Testing

| Assembly | Location | Covers |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` (218 in the regression run, 2026-12-16) | `Tests/EditMode` | Topology, the icosphere, CPU upload, the simulation (stability per frequency and preset), fields and operators, parametric generators, path deformation, path frames and pose, the surface stage, branch graphs, branch mesh quality, branch performance budgets, regions, channels, control slots on the mesh and on deformers |
| `Sonosthesia.ProcGeo.Tests.PlayMode` (10, plus an explicit spike) | `Tests/PlayMode` | Rendering smoke tests, field, path and branch rendering, the simulation in Play Mode, updates while off screen |
| `Sonosthesia.ReactiveGeometry.SceneTests` (17) | `Unity/Assets/Tests/ReactiveGeometry/EditMode` | Every demo scene opens, generates with the expected counts, binds its components to a host, and has the panel its controller needs |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` (16) | `Unity/Assets/Tests/ReactiveGeometry/PlayMode` | Every demo scene plays, binds its panel, and moves (or stays still) as intended |

These tests need a GPU: run them in the running, graphics-enabled
Editor. With `-nographics` they fail with "Kernel not found".
`Unity/AGENTS.md` has the commands.

**The regression run** is every test of the Edit Mode assembly that is
not `[Explicit]`. Wall-clock budgets are not in it: they are explicit
tests of the `ProcGeoPerformance` category (§13.1). Phase 9 added three
explicit categories: `ProcGeoCapacity` (the geometry pass of the
capacity sweep, §13.6; resumes from `Temp/ProcGeoCapacity/geometry.csv`,
so delete it to measure again), `ProcGeoShading` (the shading bench's
diagnosis, `Diagnosis_WritesTheShareOfEachCandidate`; the remedies
measured against the target, `Remedies_MeasureEachAgainstTheTarget`,
in `Temp/ProcGeoShading/remedies.md`; the hash of the wave's bits at
its defaults, `DefaultBits_WritesTheirHash`, which shows that a
setting at 0 leaves them unchanged; and in the Play Mode scene tests
the captures of the contact scenes and the shading bench, named after
`Temp/ReactiveGeometryScenes/capture_label.txt`) and `ProcGeoSpike` (spike S1, reading a small buffer
back; Play Mode, with its allocation half in Edit Mode). Reports that
measure without asserting (the mesh quality report, §16.9) are explicit
too.
`SurfaceWaveRemedyTests` (in the regression run) pins the remedies:
the glow of a short strike enters over its own two edges (R1), a
footprint keeps the totals at 1, 3 and 6 rings (R2), and each ring is
one more dispatch per sub-step.

**Touches.** `ContactTouchTests` checks the touch record and the
reader on the stage (§6.5): the record against the sphere's state,
the simulation identical with and without a listener, each case of the
decoding, the time of a strike, nothing lost in a swarm, and the
disposal with requests in flight; the tests wait for the snapshots
with `AsyncGPUReadback.WaitAllRequests`, which also runs their
callbacks in Edit Mode. `ContactSurfaceTouchTests` checks the same
through the surface: owners, world space, counters, listeners kept
through a regeneration, and no allocation. `DependencyTests`
fails if procgeo refers to Control Signals, Control Channels, the
instrument, sound, MIDI or Link.

**Branch mesh quality.** `BranchMeshQualityTests` meshes nine settings
cases (two, one, three and four children, a small branch angle, a large
radius ratio, short branches, fine rings, the default tree), and
`BranchPerformanceTests.PresetMeshes` meshes Small, Medium, Large and
Default for 30 seeds each. Two kinds of check:

| Kind | Checks | Rule |
| --- | --- | --- |
| Structural | Closed, oriented, manifold, genus 0, no self-intersection; worst triangle quality above 0.02; smallest triangle above 1e-4 cell² (the GPU validator's degenerate limit is 5.6e-5 cell² at the finest cell, 0.03) | Never relaxed. Every case and every seed |
| Smoothness | Mean quality above 0.74; area ratio of neighbouring triangles under 233; angle between neighbouring faces under 178.5°; vertices on tube rings above 30 % | The worst value measured over the cases and seeds, with 10 % margin (Phase 7 M3). The nine cases |

The smoothness thresholds are regression guards, not a description of
a smooth mesh: they are set by the crowded junctions (three or four
children, splayed children), where the junction patch does not reach
the surface (§16.9, §17). On the two-child trees most presets make, the
figures are far better: worst area ratio 5 to 10, worst face angle 93°
to 108°, mean quality 0.98. They started as 0.85, 4 and 40° (Phase 6),
which no tree with a junction met.

`BranchMeshQualityReport` (explicit, category `ProcGeoReport`) measures
the same cases and seeds without asserting, with where each worst
figure is (tube, cap or junction patch, branch, depth), the patches
that hit the remesher's vertex budget, and how far the patch vertices
are from their surface:

```bash
unity command test run --mode editor --filter ProcGeoReport --filter-type Category --include-explicit true --timeout 3600 --json
```

It writes `Temp/ProcGeoMeshQuality/report.md` (about 2 minutes). Run it
before and after any change to the branch mesher, and give both tables
in the change's log.

**State of the run.** At the start of Phase 7 (2026-12-15) 177 of 193
passed; the failures were 12 branch mesh quality cases, two zero-area
triangles in
`BranchGraphTests.UnifiedMeshIsClosedAndSupportsFourChildrenPerNode`,
and the three wall-clock budgets (since moved out of the run). Since
Phase 7 M3 the regression run has no failure; at the close of the phase
(2026-12-16) 221 passed in 70 s, the 42 performance tests passed, and so
did the 6 bridge tests. A change elsewhere is judged against that.

**Demo scenes** (Phase 7, M6 to M8, M11). The scenes live outside the
package, in `Unity/Assets/Scenes/ReactiveGeometry`, with their own
assembly, `Sonosthesia.ReactiveGeometry.Demos`: the Phase 1 to 3
controllers and `ReactiveGeometryDemoCatalogue`, the table of what each
scene must hold and do, which also names the scenes' folder. The two
scene test assemblies above read that table. Builders, in
`Sonosthesia.ReactiveGeometry.Editor` (`Unity/Assets/Editor/ReactiveGeometry`),
write the scenes at their paths and keep their GUIDs; `SceneSnapshot`,
in the same assembly, writes a scene's content as JSON so that a built
scene can be compared with the one it replaced. Every scene has a
builder, one per phase folder; none is saved by hand any more. The
Phase 7 builder is the exception to the assembly: it stages its scene
with the Control Signals Phase 9 kit, which compiles into
`Assembly-CSharp-Editor`, and an assembly with a definition cannot
reference that one, so it is in that assembly too
(`Unity/Assets/Editor/ReactiveGeometryPhase7`), and *Create All* at the
top of the menu does not build it. That scene needs the demo track,
which git ignores; the catalogue marks it, and both tests are then
ignored without the track. A builder
sets every value the saved scene set and leaves the rest at the code's
defaults, so a field added to a component later appears in the scene at
its default, and a field renamed or removed leaves no trace. How to run
all of it is in [Demos](Demos.md) §14.

```mermaid
flowchart LR
    DEMOS["Sonosthesia.ReactiveGeometry.Demos<br/>controllers, catalogue"]
    EDIT["Sonosthesia.ReactiveGeometry.Editor<br/>builders 1 to 6, SceneSnapshot"]
    P7["Assembly-CSharp-Editor<br/>Phase 7 builder, Phase 9 kit"]
    BR["com.sonosthesia.procgeo.signals"]
    ST["SceneTests<br/>(Edit Mode)"]
    PT["PlayModeTests"]
    PG["procgeo: Runtime, Generators, Runtime.URP"]
    DEMOS --> PG
    EDIT --> DEMOS
    ST --> EDIT
    ST --> DEMOS
    PT --> DEMOS
    P7 --> EDIT
    P7 --> BR
    ST --> BR
    BR --> PG
```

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
- **The junction patch is remeshed onto a surface** (`JunctionRemesher`,
  added 2026-12-08). The hull's triangles are long and flat, so each
  patch is refined towards the ring edge length (split long edges,
  collapse short ones, flip towards valence 6, relax tangentially) and
  projected onto the smooth union of the incident branch capsules. The
  blend radius of each pair stays below each ring's clearance from the
  other capsule, so the surface equals each tube at its ring. Tip caps
  use the same remesher on the capsule's hemisphere.
- **Projection is bounded, and every operation keeps the patch facing
  out** (Phase 7 M2). The first remesher projected with Newton steps
  (value over squared gradient length). In a crotch the blended gradient
  nearly cancels, so a step threw points onto another part of the
  surface: patches then split without end (403,000 vertices for four
  children) and folded, which made the zero-area triangles. Now a step
  goes along the normalised gradient by the field value and the total
  move is at most an edge length; splits, collapses, flips and relaxation
  moves are refused if a triangle turns by more than 60° or comes to face
  away from the field gradient; a vertex budget (8 times the ideal
  count) stops runaway work and has never been reached; a last pass
  removes slivers below quality 0.15. The cost: a field evaluation in
  every check (about 400,000 per Medium tree), so the field's capsule
  distance is written in plain floats (Phase 7 M3), because Vector3
  operators are method calls in the Editor's Debug code.
- **A move onto the surface is always allowed if the patch faces out
  afterwards** (Phase 7 M3). The 60° turn limit was measured against the
  triangles as they were; where a vertex had sunk inside the surface,
  those triangles were wrong, and the limit held the dent. A final pass
  projects the free vertices once more. This brought the two-child
  junctions back to their earlier figures with every patch vertex on its
  surface.
- **What did not help** (Phase 7 M3, measured with the report): more
  rounds (3, 6, 12 changed nothing at the worst vertices); a gradual
  descent of a quarter edge length per sweep (worse folds); a blend
  radius graded with the distance from the rings, up to one, two or four
  tube radii (no gain, then vertices off the surface on the default
  tree).
- **Open.** At junctions with three or more children, or splayed
  children, the convex hull spans the open space between the children
  like a tent, while the surface drops into a well towards the node.
  The remesher cannot pull the tent down without folding it, so vertices
  stay up to three edge lengths above the surface, and those cases set
  the smoothness thresholds (§15). A patch that starts on the surface
  instead of on the hull would remove the cause ([Backlog](Backlog.md)).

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

### 16.11 Controllable parameters, slots in a bridge, time from the host

- **Decision.** Every deformer declares a table of its controllable
  parameters; the host owns the clocks (Rework P6, R8). Since Phase 7
  (M9, M10) the table is procgeo's own (`IGeometryParameterTarget`), and
  Control Signals slots are made from it by a bridge package,
  `com.sonosthesia.procgeo.signals`; procgeo no longer depends on
  Control Signals, and `ProceduralMeshControlSlots` became
  `ProceduralMeshParameters`.
- **Reason.** The Phase 6 definition of done asked that audio drive
  branch controls through Control Signals, and no slots existed. Time
  read from `Time.time` inside components could not be reset or stepped.
  The bridge follows the owner's rule of 2026-12-15 for Phase 7: procgeo
  must not depend on Control Signals, so that either can change, or be
  used, without the other ([Phase 7 plan](Done/Phase7-ReliabilityAndMusic.md)
  §2.1).
- **Consequence.** One adapter per driven component, on its GameObject,
  and routes name the adapter. The names of the slots did not change, so
  graphs and the Manual's table stayed as they were; the scenes that
  routed to procgeo were rebuilt by their builders.

### 16.12 Inspectors as the interface

- **Decision.** From Phase 4 on, scenes have no run-time HUD; the
  component Inspectors are the interface (P4 §8).
- **Consequence.** The Phase 1 to 3 scenes have UI Toolkit panels and
  the later ones do not ([Demos](Demos.md)).

### 16.13 A wave on the graph, not distance in a straight line

- **Decision.** A touch spreads as a wave over the surface's neighbour
  graph, with the cotangent Laplacian of the rest shape, inside the
  solver's fixed steps (Phase 8, owner 2026-12-16 and D5, D6). Its
  deformation reaches the mesh as a force on the solver (D3), not as an
  offset.
- **Reason.** The event fields of Phase 4 measure distance from a point
  in a straight line, so a pulse on one side of a fold reaches the other
  side through the gap; a wave on the graph goes round
  (`SurfaceWaveTests.OnAFoldTheWaveGoesRoundAndNeverJumpsTheGap`).
  Uniform weights would make the wave faster along the diagonals of a
  grid; cotangent weights make the speed a property of the surface,
  the same at every resolution. As a force, the wave leaves the solver
  the authority on position (§16.4), and stiffness and damping shape
  what is seen.
- **Consequence.** The wave costs one dispatch per sub-step and about
  100 bytes per vertex; a fast wave on a fine mesh needs sub-steps or
  runs slower where it would be unstable, and the Inspector says so.

### 16.14 Where the jagged ripples came from, and the remedies

- **Measured.** Phase 9 diagnosed the jagged, saw-toothed ripples of
  the Phase 8 scenes on a bench: one strike from code, the totals a
  sphere gives, on the scenes' meshes and on meshes four times finer,
  with a roughness measure per field (displacement, glow, normal) and
  a target of twice the finest mesh's roughness ([Phase 9 plan](Done/Phase9-TouchesSeenAndHeard.md)
  §5.1, §9.1). On the scenes' meshes the roughness was 2.4 to 2.7 times
  the target for the displacement, 1.2 to 1.6 for the glow and 1.2 to
  1.3 for the normal. By share of the distance to the target: the
  strike entering at one vertex or one triangle (C2: 69 to 75 % of the
  displacement's, more than all of the glow's and the normal's), then
  the mesh's resolution (C1), then a solver surface rougher than the
  wave that pushes it (C4); for colour, emission clipping each channel
  at 1 (up to 62 % of lit vertices on the bench, 39 % in the scenes),
  which made flat patches and turned orange to yellow-white; and a
  fault, the glow's floor on the wrong layer's speed (C8). The normals'
  weighting (C5), the cut at zero of the glow (C7) and the solver's
  limits (C3) added no roughness by the measure, and every generated
  surface's vertices are welded.
- **Decision.** Fix the fault where it is (R1, §6.3); spread each
  strike over rings of the graph (R2, footprint, 4 rings in the
  scenes) and add a bending force (R4, 1 in the scenes), both settings
  of the wave whose default 0 gives Phase 8's bits; a soft knee in the
  glow material, anti-aliasing on the scenes' cameras and a neutral
  tone mapper on a volume of each scene (R6); both faces drawn on open
  surfaces (R8). Not done: R3 (finer meshes: the target is met
  without it, and the sweep prices it, §13.6), R5 (better normals: not
  needed), R7 (motion between steps at a display faster than the step:
  left to the owner's eye).
- **Result.** At 4 rings and bending 1, the roughness over the target
  on the icosphere of frequency 16, the plane 32 × 32 and the torus
  72 × 24 is 0.82 / 0.95 / 0.92 for the displacement, 0.50 / 0.61 / 0.53
  for the glow and 0.56 / 0.59 / 0.70 for the normal: every field meets
  the target, and the totals are kept (1.000). The cost is a smoother,
  slightly wider pulse: the resolution error of the displacement against
  the finest mesh rises from about 0.084 to 0.11 to 0.13 of its peak. In
  the scenes' captures no pixel clips (7 to 11 % of lit pixels did in
  the swarm and the touch properties), and the share of clipped vertices
  halves. The wave at two sub-steps costs 0.04 ms more at frequency 16
  and 0.18 ms more at frequency 64. The scene `Phase9/01_ShadingBench`
  shows the two side by side.

### 16.15 One reading of touches, asynchronous, and only when asked

- **Decision.** A touch reaches the CPU by one asynchronous readback of
  a record per sphere slot, requested once per frame that steps and
  only while a listener is registered (Phase 9, owner 2026-12-20,
  option (a) of the Backlog's "contacts that other code can hear"; plan
  D13 to D16). Nothing else is read back; the code never waits.
- **Reason.** A touch exists only on the GPU, where the strike is
  found, and sound, channels and signals need to know of it. A record
  per slot (80 bytes) needs no list, no count and no atomic append, and
  a snapshot of all of them says what happened since the last: a
  sequence per slot makes a missed strike visible and countable. Spike
  S1 measured the cost on Metal: two frames of age at 60 and 120 frames
  a second, under 0.05 ms of CPU a request, 0 bytes, in order, and the
  callback before `Update`. Waiting for the data would stall the frame
  on the GPU. A listener as the switch keeps Phase 8's scenes, which
  have none, exactly as they were.
- **Consequence.** A touch is known two frames after its step (about
  33 ms at 60 frames a second, 17 at 120); the bridge to Control
  Channels can either play it at once or keep the spacing of the
  strikes by a fixed delay (plan §5.6). Two strikes of one slot between
  two snapshots lose the first; with four arrays and one request a
  frame this happens only when snapshots are skipped. A touch known
  before it happens (a record written a few steps early) is not built.
  Phase 9 M13 measured the whole path in a scene: from a strike to its
  note about 60 ms at 60 frames a second and 35 at 120 at once, 77 and
  67 with the delay (§6.6, *Touches in time*).

## 17. Known limitations

What the code does today. Work that would lift these is in the
[Backlog](Backlog.md).

- **Simulation and paths exclude each other.** Geometry bound to a path
  or to regions is never simulated. A tube cannot ripple as a spring
  mesh, and fields do not act on trees.
- **Triangles only.** `TopologyBuilder` and `GeometryResource` reject
  line and point topology. There is no procedural draw path.
- **Structural springs only.** No shear, bending or volume constraint;
  no self-collision anywhere.
- **Contact is a strike on a simulated surface** (Phase 8). Spheres
  touch only geometry the solver moves (not tubes or trees), one surface
  each, at most 1,024 per surface, against at most 131,072 triangles; one
  contact per sphere per step; no sphere against sphere; a touch that
  lasts does not press (Backlog items 15 to 18). Every triangle is
  tested against every sphere: there is no spatial grid. A touch reaches
  the CPU two frames after its step, and only while something listens
  (§6.5).
- **Graph distance relaxes the whole graph** for a bounded number of
  iterations instead of following a frontier.
- **Picking and debug snapshots are CPU work** on data read back once.
- **No motion vectors.**
- **Branch meshing has limits**: sibling angles that are too close are
  rejected. Junctions with three or more children, or splayed children,
  leave junction vertices up to three edge lengths off the surface, with
  creases of up to about 160° between neighbouring faces; the smoothness
  thresholds of the tests are set by these cases, so they guard against
  regressions only (§15, §16.9). Two-child junctions are smooth.
- **One tree generator.** No L-system, root or vein generator, no
  multi-root or cyclic graph.
- **The vertex stage has four deformers**: `VertexNormalOffsetDeformer` and
  the three attribute-weighted ones the model importer's phase 2 added
  ([Model Importer Design](../ModelImporter/Design.md) §8.4). The
  procedural generators supply few attributes for them to follow.
- **One graphics API measured.** Everything on record is D3D12 on one
  machine.
