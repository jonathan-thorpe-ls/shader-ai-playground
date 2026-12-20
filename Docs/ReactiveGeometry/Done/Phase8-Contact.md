# Reactive Geometry - Phase 8: Contact

Implementation plan for the eighth phase of `com.sonosthesia.procgeo`:
objects that touch a surface. Small spheres are simulated on the GPU,
are drawn to a membrane and bounce off it. Each touch starts a pulse of
deformation and a spread of glow that travel **over the surface**, along
its neighbour graph. What the pulse and the glow look like comes from
the properties of the sphere and the properties of the surface
together.

**Status: planned on 2026-12-16, not started. No milestone is built; the log (§9) is empty.**

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](../Design.md): §3 (the geometry resource), §5 (the host, a
  frame), §6 (simulation and fields), §8 (channels), §10 (controllable
  parameters), §11 (what runs where, the limit of 8 writable buffers),
  §12 (rendering), §13 (performance, the two kinds of budget), §15
  (testing), §16.1, §16.3 and §16.4 (the decisions this phase builds
  on).
- [Demos.md](../Demos.md) §1 and §12 (how scenes are built and tested).
- [Backlog.md](../Backlog.md): the items this phase takes, and §4
  "Contact, after Phase 8" (what it deliberately leaves, so that
  nothing built here closes those doors).
- `Unity/AGENTS.md`: build and test commands, the layout, the test
  assemblies.
- The repository's `AGENTS.md`, "Documentation structure". Rule 10 of
  §3 says what to update and when.

Where this document and an earlier one disagree, this document wins for
phase 8, and the disagreement goes in the implementation log.

## Contents

1. [What phase 8 delivers](#1-what-phase-8-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 8 delivers

| Stage | Deliverable | Backlog item | Milestones |
| --- | --- | --- | --- |
| A | Baseline, then two time-boxed spikes: the closest triangle to each sphere found on the GPU, and a wave equation on the neighbour graph. Each is measured before anything is built on it | | M0 to M2 |
| B | **The surface wave**: a state per vertex that travels over the graph, with a deformation layer that pushes the spring solver and a glow layer that a channel carries to the material. It can be struck from code, without spheres | P4 "Diffusion and second-order wave propagation" | M3, M4 |
| C | **Spheres and contact**: spheres simulated and drawn on the GPU, exact contact with the live surface, the bounce, the strike that starts a wave, the rule that combines the properties of both sides, and probes that follow a transform | P3 "Collision with simple shapes" (the part where shapes collide with the surface); P4 "Interaction as geometry attributes" (touch and impact) | M5 to M8 |
| D | Four demo scenes with a builder and scene tests; measurements and budgets; the close | | M9 to M11 |

What it does not deliver is in the [Backlog](../Backlog.md) §4, "Contact,
after Phase 8": a press that lasts (item 15), contact on tubes and
trees (item 16), contacts that other code can hear (item 17), spheres
on XR fingertips (item 18).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

Answered in discussion before this plan was written. They are not open
to reinterpretation.

| Question | Decision |
| --- | --- |
| The subject | **Contact.** Objects, simple spheres to start, touch the surface. A touch makes a pulse of deformation and a spread of glow. The character of both comes from the touching object's properties and the surface's properties |
| Unity physics | **Not used.** No collider, no rigidbody, no physics callback anywhere in this |
| Strike or press | **Strike only in this phase.** A press that lasts is later |
| Where contact is found | **Exact contact, with the spheres simulated on the GPU, and no readback.** Contact against the rest surface on the CPU was offered and refused. Performance is crucial |
| How the pulse travels | **A wave over the neighbour graph.** No distance measured in a straight line |
| Which geometry | **The simple cases**: geometry that the spring solver moves. Tubes and trees are not in this phase; approaches for them are recorded in the Backlog |
| The colour of the glow | **The sphere's colour multiplied by the surface's tint** |
| Name and place | **Phase 8: Contact**, scenes in `Assets/Scenes/ReactiveGeometry/Phase8`. Detail for later work goes in the Backlog |
| The demo | Little spheres that are attracted to the geometry and bounce off it. Later the same spheres could sit on the fingertips of XR hands; not in this phase |

### 2.2 Proposed by the planner; to be confirmed by the owner

These are the defaults the plan is written with. If the owner changes
one, correct this table and the sections it points to, and note the
change in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | How the closest triangle is found | Every triangle tests every sphere, and each sphere keeps the smallest result through an atomic minimum (`InterlockedMin`). No spatial grid in this phase. Spike S1 measures it, and names the fall-back | §5.4 |
| D2 | What "exact" means | The closest point on the live triangle mesh at that fixed step, recomputed in full precision on the triangle chosen. The choice between two triangles at almost the same distance is quantised (at least 15 bits over the sphere's range). One contact per sphere per step: the closest | §5.4 |
| D3 | How the wave moves the surface | As a **force** on the spring solver, along the rest normal, so stiffness and damping shape the visible pulse (Design §16.4). Not as an offset added after the solver. The wave writes the force itself, once per fixed step, and the solver's kernel adds it | §5.2 |
| D4 | Where a strike enters the wave | At the **three vertices of the triangle touched**, by barycentric weight, spread over a short contact time. A softer or larger sphere has a longer contact time, which is what makes its pulse wider. Nothing is measured in a straight line, not even inside the contact patch | §5.5 |
| D5 | One operator for both | The deformation and the glow are layers of one wave state (`float4`: deformation, then red, green, blue), advanced by one kernel with a speed, a damping and a return per layer | §5.2 |
| D6 | The weights of the wave | Cotangent weights and vertex areas from the rest shape, computed once on the GPU at generation, clamped to zero where a triangle is obtuse. Speed is in object units per second on every mesh. A vertex where the asked speed would be unstable runs slower; it never blows up | §5.2 |
| D7 | How the properties combine | The fixed formulas of §5.5: plain fields on the sphere set and on the surface, no combine-mode asset | §5.5 |
| D8 | How spheres are drawn | Through a mesh whose vertex buffer a kernel writes, as the geometry itself is drawn (Design §16.1), with a stock or Shader Graph material. No instanced or procedural draw path | §5.6 |
| D9 | The space spheres live in | The host's object space. A host that moves carries its spheres with it. The host's scale must be uniform, or the contact components report a problem and do nothing | §5.3 |
| D10 | When spheres move | On the solver's fixed steps, after the solver's own step. On a frame with no step, neither the mesh nor the spheres move (as today for the mesh) | §5.1 |
| D11 | Probes that follow a transform | Built in this phase (M8): they are how a test places a sphere exactly, and what an XR fingertip will be. They strike; they do not bounce and are not pushed out | §5.3 |
| D12 | Limits | 64 spheres and probes per surface by default, 256 at most; triangle count at most 131,072 on a surface that takes contact. One surface per sphere set and per probe | §5.3, §5.4 |
| D13 | Sphere against sphere | No collision between spheres | §5.3 |
| D14 | Striking from code | `SurfaceWave.Strike(vertex, ...)` and an event parameter, with a few reserved strike records. It is how the wave is tested without spheres, and it lets a control graph strike a point of the surface | §5.5 |
| D15 | Diagnostics | Counters on the GPU (strikes, spheres in contact, clamped speeds, invalid values), read on request by tests and Inspectors, never per frame, as `SimulationState.ReadStatus` is | §5.8 |
| D16 | Controllable parameters | The tables of §5.7. Their names go in the slot table of the Control Signals Manual §7, the one document of another section this phase edits | §5.7 |
| D17 | The scenes | The four of §5.9, built by `Assets/Editor/ReactiveGeometryPhase8/ReactiveGeometryPhase8Builder.cs`, which has no assembly definition so that it can use `ShaderGraphWriter` as it is (as the Phase 7 builder does for the Phase 9 kit) | §5.9 |
| D18 | The value of a budget | As Phase 7 D13: twice the median of the baseline, rounded up to two significant figures. A reference frame (§5.8) that costs more than 0.5 ms is reported to the owner before a budget is set | §5.8 |
| D19 | The gate after the spikes | If S1 or S2 misses its criteria and its fall-back does too, stop and ask the owner. Otherwise write the hand-over note and go on | §6 |
| D20 | Backlog item 14 (an impulse independent of the frame rate) | Not taken. A strike enters the wave inside a fixed step, so it does not depend on the frame rate; the old impulse field is not used by contact and stays as it is | §5.5 |
| D21 | Checkpoints | Hand-over notes after M2, M7 and M9, and the work goes on | §8 |

## 3. Rules

1. **Areas.** This phase edits `Unity/Packages/com.sonosthesia.procgeo`,
   `Unity/Assets/Scenes/ReactiveGeometry`,
   `Unity/Assets/Editor/ReactiveGeometryPhase8` (new),
   `Unity/Assets/Tests/ReactiveGeometry`, `Docs/ReactiveGeometry`, the
   procgeo rows of `Unity/AGENTS.md`, and the slot table of
   `Docs/ControlSignals/Manual.md` §7 (D16). It uses
   `Assets/Editor/ShaderGraphWriter.cs` and does not change it. Nothing
   in `com.sonosthesia.signals*`, `com.sonosthesia.procgeo.signals`,
   `com.sonosthesia.modelimporter`, the sound packages or
   `Docs/XRInteraction` changes. If something there seems to need a
   change, stop and ask the owner.
2. **No Unity physics** (owner, §2.1). No assembly of the package
   references the physics module for this, and no scene of this phase
   has a collider or a rigidbody on a sphere or on a surface.
3. **Nothing is read back while a scene runs** (owner, §2.1; Design
   principle 1). Contact, the bounce, the strike and the response all
   happen on the GPU. Readback is allowed at generation (once), in
   tests, and for diagnostics on request (D15). Asynchronous readback
   counts as readback.
4. **No distance in a straight line in the response** (owner, §2.1).
   The wave and the strike use the graph, its weights and vertex
   indices. Straight-line geometry is used for one thing: finding where
   a sphere touches a triangle.
5. **Bounded work, fixed steps** (Design principle 5). Sphere speed is
   clamped so that a sphere cannot cross the surface in one step; the
   wave's sub-steps are a setting with a maximum; pools have a fixed
   capacity; nothing allocates in steady state.
6. **Determinism.** The same seed and the same sequence of steps give
   the same sphere state and the same wave state, bit for bit, on one
   machine. A sum whose order is not fixed is not allowed; a minimum is
   (its result does not depend on the order).
7. **Cost is part of the design** (owner, §2.1). Every milestone that
   adds a dispatch says how many per step and per frame, and the count
   is asserted. Time is measured with `PerformanceProbe` in the
   category `ProcGeoPerformance`, never in the regression run.
8. **A measurement is a number with its conditions**: machine, GPU,
   graphics API, Unity version, windowed or headless, focus, commit,
   sizes, number of runs, statistic.
9. **What exists keeps working.** The budgets of Design §13.3 are run
   again after the solver's kernel changes (M3), with no wave and no
   contact, and must pass. The sixteen scenes of Phases 1 to 6 and the
   Phase 7 scene keep passing their tests.
10. **Documents are part of each milestone.** Each milestone has a
    **Docs** line. `Design.md` and `Demos.md` are brought up to date
    when a milestone is built; `Backlog.md` takes what a milestone
    leaves open, with source "P8" and the milestone; `Overview.md`
    changes at M11. This plan holds the plan, the log and the hand-over
    notes (repository rule 6).
11. **One `MonoBehaviour` per file** in `Runtime.URP/Authoring`, or
    scenes cannot refer to it (`Unity/AGENTS.md`).
12. **New code adds no analyzer warning** (UAL0010, UAL0013): a new
    type with static fields carries `NoAutoStaticsCleanup` or is
    `partial` with `AutoStaticsCleanup`.
13. **The Editor.** One Editor on `Unity/`, shared with any other
    session. The procgeo GPU tests need the windowed, graphics-enabled
    Editor.
14. **Commit or push only when the owner asks.** `.meta` files go with
    their files.

## 4. Environment and starting point

### 4.1 Environment

Unity 6000.7.0f1, URP, the project `Unity/`. Every measurement on
record was taken on an RTX 3060 Laptop GPU, Direct3D 12, in the
windowed Editor. The Unity CLI is at `~/AppData/Local/Unity/bin/unity`;
run it from `Unity/`.

**Corrected at M0 (2026-12-20):** this phase is built on a Mac (Apple
M3 Pro, Metal), with the CLI at `~/.unity/bin/unity`. Its measurements
are Metal's; criterion (a) of S1 reads "on Metal" (§9.1).

### 4.2 Test counts at the start

From `Unity/AGENTS.md`, 2026-12-16, at the close of Phase 7:

| Assembly | Count |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 221 passed |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | 10 passed |
| Category `ProcGeoPerformance` (explicit) | 42 passed |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 19 passed |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` | 17 passed |

M0 runs them again and records what it finds.

### 4.3 The code today

Read from the code on 2026-12-16. M0 checks each statement and corrects
§5 where one is wrong.

- **The step.** `ProceduralMeshRenderer.StepSimulation` asks the
  scheduler how many fixed steps are due; with none it returns. It
  records the fields once, then calls
  `NeighbourSimulation.RecordFixedSteps`, which records each step
  (`RecordStep`, kernel `NeighbourIntegrate`), then the publish, then
  executes. The fixed step is 1/60 s in the nominal preset and between
  1/30 s and 1/120 s overall.
- **The solver's state.** Positions and velocities are
  `StructuredBuffer<float3>` pairs that alternate
  (`SimulationState.Position(i)`, `Velocity(i)`). The integrate kernel
  reads `_ExternalForces`, which the field accumulator fills once per
  frame. Displacement and velocity are clamped (0.35 and 12 in the
  nominal preset).
- **Atomics are already used.** `NeighbourIntegrate` counts problems
  with `InterlockedAdd` on a status buffer, which
  `SimulationState.ReadStatus` reads on request.
- **Topology.** `TopologyBuffers` holds the neighbour lists
  (`NeighbourOffsets`, `Neighbours`, `NeighbourEdge`), rest lengths per
  edge, and the faces of each vertex (`VertexFaceOffsets`,
  `VertexFaces`). The index buffer is bound to the solver as
  `_Indices`. There is no cotangent weight and no vertex area.
- **Fields** are forces accumulated once per frame, in registration
  order (`FieldAccumulator`): one clear, then three dispatches per
  field. The impulse and wave fields read a pool of at most 256 events
  and measure distance in a straight line from the event's centre in
  rest space (`EventFields.compute`).
- **Channels.** A host declares dynamic channels
  (`ChannelDeclaration`: name, vertex attribute, first component,
  width up to 4). `ChannelPipeline` clears them and runs each
  `IChannelEffect` after the motion, every frame. An effect component
  derives from `ChannelEffectComponent`, which wraps a
  `ChannelEffectOperation`; kernels are in
  `Channels/ChannelEffects.compute`.
- **Components.** `HostBoundComponent` (in
  `Runtime.URP/Authoring/SpatialDeformerComponent.cs`) finds its host
  up the hierarchy, registers on enable and carries the parameter
  table (`FloatParameter`, `Vector3Parameter`, `Controlled`).
  `ImpulseWaveSource` is the exception: it names its host in a field.
- **A weight per vertex exists.** The attribute
  `AttributeIds.DeformationWeight` scales event forces; generators fill
  it with 1 unless told otherwise.
- **Drawing.** A `MeshRenderer` draws the mesh whose buffers the
  kernels write. There is no instanced or procedural draw.
- **Materials from code.** `Assets/Editor/ShaderGraphWriter.cs`
  (internal, in `Assembly-CSharp-Editor`) builds a URP Lit Shader Graph
  by reflection; the model importer's glow scene uses it to read a
  channel as emission.
- **Nothing collides** (Design §17).

## 5. Design fixed for this phase

Names of types, kernels and files are the plan's; an implementer may
change one for a good reason and says so in the log. The behaviour is
what is fixed.

### 5.1 The frame and the step

Contact and the wave run inside the solver's fixed steps, through a new
hook: a **simulation stage** (`ISimulationStage`, core assembly) that
`NeighbourSimulation` calls after each step it records, with the
command buffer and a context (the buffers that now hold the current
positions and velocities, the step's duration, its index, the
simulation time). Stages run in registration order. The surface wave
and the contact stage are the two stages of this phase.

```mermaid
sequenceDiagram
    participant H as Host
    participant S as Solver
    participant C as Contact stage
    participant W as Surface wave
    participant P as Channels

    H->>H: steps due? (none: return)
    H->>H: record the fields (once per frame, as today)
    loop each fixed step
        H->>S: NeighbourIntegrate (adds the wave's force of the step before)
        S->>C: after the step
        C->>C: Advance: forces, clamp, move the spheres
        C->>C: Broad: every triangle against every sphere, atomic minimum
        C->>C: Resolve: exact closest point, push out, bounce, strike
        S->>W: after the step
        W->>W: Wave, K sub-steps: inject strikes, propagate, write the force
    end
    H->>S: publish the mesh
    H->>C: publish the sphere mesh
    H->>P: glow layer to its channel (every frame, after the motion)
```

- **Order.** The solver moves first, so a sphere is resolved against
  the surface as it will be drawn: at the end of a frame no sphere is
  inside the surface. The wave's force acts on the next solver step.
  That lag of one step is the price of an explicit coupling, and it is
  the same at every frame rate.
- **Dispatches added per fixed step:** 5 for contact (Advance, then
  Broad and Resolve twice; 3 until M9, §9.9) and K for the wave (K from 1 to 4, default 1). **Per frame
  that steps:** 1 for the sphere mesh. **Per frame:** 1 for the glow
  channel effect. Resolve resets its own entry of the minimum buffer,
  so no clear is dispatched. These counts are asserted (§5.8).
- **Frames with no step** move nothing (D10). At a display rate above
  the step rate the spheres advance on some frames only, as the mesh
  does today.
- **Not visible.** A host that skips its update skips its stages.
- **Reset.** Resetting the simulation zeroes the wave and returns the
  spheres to their seeded start.
- **Edit Mode.** Stages are created at generation. Spheres are seeded
  and drawn at their start; nothing moves outside Play Mode, as today.

### 5.2 The surface wave

**State.** Two `float4` values per vertex, alternating like the
solver's: the value `u` and its rate `v`. Component x is the
**deformation layer**; y, z and w are the **glow layer**, as red, green
and blue.

**Operator.** For each layer, with its own speed `c`, damping `γ`,
return `κ` and smoothing `ν`:

```text
(L u)_i = (1 / A_i) · Σ_j w_ij (u_j − u_i)
a_i     = c² (L u)_i − γ v_i − κ u_i + ν (L v)_i
v_i    += dt_s · a_i
u_i    += dt_s · v_i            dt_s = fixed step / K
```

- `w_ij` is the cotangent weight of the edge, half the sum of the
  cotangents of the two angles opposite it, clamped at zero. `A_i` is a
  third of the area of the triangles at vertex `i`. Both come from the
  rest shape and are computed once, by a setup kernel at generation,
  from the faces of each vertex. They are stored as one normalised
  weight per neighbour slot and one sum per vertex. With them the
  operator is the Laplacian of the surface, so `c` is a speed in object
  units per second whatever the resolution, and a diagonal in a grid of
  quads carries no weight (uniform weights would make the wave faster
  along the diagonals).
- **Damping and return.** With little damping a layer is a ring that
  travels; with much, a bloom that spreads and fades. The return pulls
  the layer back to zero. One operator gives both characters.
- **Smoothing** damps the shortest wavelengths, which the graph carries
  badly and which would trail behind a pulse as ripples.
- **Stability.** The explicit scheme is stable where
  `c · dt_s · √Λ_i ≤ 1`, with `Λ_i = (2 / A_i) Σ_j w_ij`. The kernel
  lowers `c` at any vertex that would break this, so the wave is slower
  there and never unstable. The largest speed that needs no lowering is
  read back once, at generation, and shown in the Inspector; asking for
  more is reported as a problem that names the sub-steps as the remedy.
- **Boundaries.** At the edge of an open surface the wave reflects.

**The force (D3).** In its last sub-step the wave kernel writes, per
vertex, `forceGain · u.x · restNormal · weight` into a force buffer.
`NeighbourIntegrate` adds that buffer to the external force when a
stage provides one. So the solver stays the authority on position
(Design §16.4): a strike pushes the membrane inward, and the membrane's
own stiffness and damping decide how it dips, overshoots and settles
behind the front. `weight` is the vertex's deformation weight.

**The glow.** A channel effect copies `max(0, u.yzw)` to a dynamic
channel three wide, after the motion (§5.6).

**Cost.** One dispatch per sub-step over the vertices, each reading its
neighbours once for all four components. Memory is about 100 bytes per
vertex. Inside the limit of 8 writable buffers: the kernel writes
three (value, rate, force).

### 5.3 Spheres

One buffer per surface holds its spheres and probes, with a fixed
capacity (D12). A sphere set and a probe each take a range of it.

| Per sphere | Holds |
| --- | --- |
| Properties (uploaded when they change) | radius, mass, softness (0 hard to 1 soft), bounciness, colour, glow, kind (free or driven) |
| State (on the GPU only) | position, velocity, whether it is in contact, the side of the surface it is on, the closest point and normal found at the last step |
| Strike (on the GPU only) | the record of §5.5 |

**Free spheres** are moved by the Advance kernel, in the host's object
space (D9), by:

- attraction, towards the closest point of the surface found at the
  last step, or towards a point (the sphere set's transform) when the
  surface is out of range or the set says so;
- gravity, a direction and a strength, zero by default;
- drag;
- turbulence, a seeded noise, so that a swarm does not fall into a
  pattern;
- a speed limit of half a radius per step relative to the surface, at
  most (rule 5), counted when it applies.

They start on a seeded shell around the set's transform, with
properties drawn from the set's ranges by the same seed.

**Driven probes** (D11) take their position from a transform. Each
frame the CPU uploads where the probe was and where it is, in the
host's space; Advance places it along that line by the step's share of
the frame, and its velocity is the line over the frame's time. A probe
strikes; it is not pushed out and does not bounce. Uploading a few
positions per frame is not a readback.

Spheres do not collide with each other (D13).

### 5.4 Exact contact

**Broad kernel**, one thread per triangle of the live surface, reading
the positions the solver has just written. For each sphere in range:

1. a cheap rejection: the distance to the triangle's centre minus the
   triangle's radius is a lower bound on the true distance; if that
   bound is beyond the sphere's range, or cannot beat the value the
   sphere already holds, skip;
2. otherwise the exact distance from the sphere's centre to the
   triangle (closest point on a triangle, in a shared include);
3. pack the distance and the triangle's index in one `uint`, distance
   in the high bits, and `InterlockedMin` it into the sphere's entry.

The value read in step 1 is read without a lock. That is safe: the
entry only ever decreases, so a stale read can only cause an atomic
that was not needed, never a wrong result. The minimum does not depend
on the order of the threads, so the result is deterministic (rule 6).
The distance is mapped through a monotone curve before it is packed, so
that the bits are spent near contact. With 17 bits for the triangle
(D12), 15 are left for the distance.

**Resolve kernel**, one thread per sphere:

1. unpack the triangle, then recompute the closest point `q`, the
   barycentric weights and the distance in full precision; reset the
   entry;
2. the normal is from `q` to the centre. The side of the surface the
   sphere is on is kept from the last step at which it was clear, so a
   sphere that has crossed an open surface is pushed back to the side
   it came from, and both faces of a plane take contact;
3. the gap is the distance minus the radius. If it is negative, for a
   free sphere: move the centre out along the normal by the gap; take
   the surface's velocity at `q` from the three vertices; if the sphere
   approaches, reflect the normal part of the relative velocity with
   the restitution of §5.5 and damp the tangential part by the
   surface's friction; apply the set's launch speed if it has one;
4. **the life cycle.** A sphere that was clear and is now in contact,
   with an approach speed above the surface's rest speed, **strikes**
   (§5.5). A sphere in contact that approaches slower than that is
   resting, and does not strike. A sphere is clear again when its gap
   exceeds a tenth of its radius. So a sphere that lies on the surface
   does not strike every step, and a probe held in the surface strikes
   once;
5. count strikes, spheres in contact and invalid values in the status
   buffer (D15). An invalid sphere returns to its start.

**What exact covers (D2).** The closest point is on the triangles as
the solver has them at that step, so a sphere bounces on a bulge where
the bulge is. The limits are stated: one contact per sphere per step;
the choice between triangles at nearly the same distance is quantised
(the closest point is then recomputed exactly on the one chosen); a
sphere may not move more than half its radius per step.

**Cost.** Triangles times spheres cheap tests per step, a handful of
exact tests, a few atomics per sphere. S1 measures it at 5,120 and
20,480 triangles with 16, 64 and 256 spheres. **Fall-back if S1
fails** (the atomic is refused by the compiler, or the cost breaks
D18): one thread per sphere that walks all triangles, with no atomic;
then a grid. Both are measured before the owner is asked (D19).

### 5.5 The strike and the properties

**The strike record**, one per sphere, written by Resolve when the
sphere strikes and advanced by it every step: the three vertices of the
triangle, their weights, the impulse, the colour, the contact time and
the time elapsed. A new strike replaces a record still running. A few
more records at the end of the buffer are reserved for strikes from
code (D14).

**Injection.** In each sub-step the wave kernel, for its vertex, walks
the strike records and takes those that name it. It adds to the rate of
the deformation layer and to the value of the glow layer, by the
vertex's barycentric weight over its area, shaped over the contact time
by an envelope whose sum is 1. Walking the records is a gather: two
spheres on one vertex add in a fixed order (rule 6). The contact time
is never shorter than the time the wave takes to cross two edges at
that vertex, so a strike is never sharper than the mesh can carry.

**The properties (D7).**

| Result | Formula | From the sphere | From the surface |
| --- | --- | --- | --- |
| Impulse | `mass × approach speed × strike gain × vertex weight` | mass; its speed towards the surface, relative to the surface's own motion | strike gain; the deformation weight where it is touched |
| Width of the pulse | contact time × wave speed, with contact time = `contact scale × radius × (0.5 + 1.5 × softness) / wave speed` | radius, softness | contact scale |
| Speed, decay and ringing of the pulse | the deformation layer and the solver | | wave speed, damping, return, force gain; the solver's stiffness and damping |
| Colour of the glow | `sphere colour × surface tint` (owner, §2.1) | colour | tint |
| Brightness of the glow | `min(sphere glow × glow gain × impulse, glow limit)`, a peak over the sphere's footprint: the record holds it times the footprint's area, `π (radius × (0.5 + 1.5 × softness))²`, since the wave takes a total (corrected at M9, §9.9) | glow, and through the impulse its mass and speed; radius and softness | glow gain, glow limit |
| Spread and fade of the glow | the glow layer | | glow speed, glow fade |
| Bounce | `bounciness × restitution` | bounciness | restitution |
| Slide | tangential speed × `(1 − friction)` | | friction |
| Whether a touch strikes | approach speed above the rest speed | | rest speed |

A strike from code gives the vertex, the impulse, the colour and the
contact time directly.

**Frame rate (D20).** A strike is found, recorded and injected inside
fixed steps. The same run at 30, 60 and 120 frames per second takes the
same steps and gives the same result.

### 5.6 Glow and sphere drawing

- **`SurfaceWaveChannelEffect`**, a `ChannelEffectComponent`: writes
  the glow layer to a dynamic channel of width 3, with the blend and
  the factor every effect has. A second mode writes the deformation
  layer's magnitude to a channel of width 1, for a material that wants
  it. One dispatch per frame.
- **The surface's material** reads the channel as emission. The
  builder writes a Shader Graph for it with `ShaderGraphWriter`, as the
  model importer's glow scene does.
- **The sphere mesh (D8).** One mesh holds a small geodesic sphere per
  slot of the buffer (92 vertices each by default). A kernel writes
  its vertex buffer on each frame that steps: position and normal from
  the sphere's state, the sphere's colour, and how long ago it last
  struck, so a material can flash the sphere when it hits. A slot that
  is not in use collapses to a point. The mesh is drawn by an ordinary
  `MeshRenderer`; its bounds are the surface's bounds grown by the
  spheres' range.

### 5.7 Components and parameters

Core assembly (`Runtime/Waves`, `Runtime/Contact`; kernels in
`Runtime/Shaders/Resources/ProcGeo/SurfaceWave.compute` and
`Contact.compute`; the closest-point and packing functions in an
include):

| Type | Role |
| --- | --- |
| `ISimulationStage` | The hook of §5.1 |
| `SurfaceWaveStage` | The wave's buffers, weights, kernel, parameters, strikes from code |
| `ContactStage` | The sphere buffer, the minimum buffer, the three kernels, the status, the sphere mesh |

Authoring (`Runtime.URP/Authoring`, one file each):

| Component | On | Holds |
| --- | --- | --- |
| `SurfaceWave` | the host or below it | Both layers' speed, damping, return, smoothing; force gain; sub-steps. Owns the wave stage |
| `SurfaceWaveChannelEffect` | the host or below it | The channel, as §5.6 |
| `ContactSurface` | the host or below it | The surface's side of §5.5: strike gain, contact scale, rest speed, restitution, friction, tint, glow gain, glow limit; the capacity. Needs a `SurfaceWave`. Owns the contact stage |
| `ContactSphereSet` | below the host | Count, seed, the ranges of the sphere properties, the motion of §5.3, the sphere mesh's detail and material. Its transform is the centre of the start shell and the fall-back attractor |
| `ContactProbe` | anywhere | A reference to a `ContactSurface`, and the properties of one sphere. Its transform is the sphere |

Each reports what an author can get wrong (no simulation on the host,
no `SurfaceWave`, a channel that is not declared or not three wide, a
scale that is not uniform, more spheres than the capacity, too many
triangles) as a problem, once, and does nothing. Each has an Inspector
section as the other components do.

**Controllable parameters** (D16), by the existing interface, so the
bridge makes slots of them with no change:

| Name | Kind |
| --- | --- |
| `procgeo.surfaceWave.speed`, `.damping`, `.force` | float |
| `procgeo.surfaceWave.glowSpeed`, `.glowFade` | float |
| `procgeo.surfaceWave.strike` | event; the payload is the impulse, at the component's strike vertex with its strike colour |
| `procgeo.surfaceWaveChannel.gain` | float (added at M4: every channel effect has a gain) |
| `procgeo.contactSurface.strikeGain`, `.glowGain`, `.restitution` | float |
| `procgeo.contactSurface.tint` | Vector3 |
| `procgeo.contactSpheres.attraction`, `.turbulence`, `.drag` | float |

### 5.8 Tests and budgets

Tests may read back; the code under test may not (rule 3).

| Subject | Test |
| --- | --- |
| Wave weights | On a flat grid the operator applied to a quadratic gives its Laplacian; weights are finite and not negative on every generator |
| Wave speed | A strike's front reaches a known graph distance at the time the speed says, within the tolerance S2 sets, on the icosphere at three resolutions, a plane at two, and the torus |
| Wave on the surface | On a thin folded shape a strike on one sheet reaches the facing sheet only by going round |
| Stability | 10,000 steps at the highest allowed settings stay finite and bounded on every generator; asking for more than the stable speed lowers it and reports once |
| The force | A struck membrane dips inward at the struck vertex and returns to rest; with zero force gain the solver's output is the same as with no wave, bit for bit |
| Closest point | Against a CPU reference written for the tests: random spheres around each simulated generator, at rest and deformed; the distance agrees within the quantum of D2 |
| The bounce | A sphere dropped on a plane at rest leaves with the restitution's share of its speed; it never ends a step inside the surface; a sphere at the speed limit does not pass through |
| The life cycle | One strike per bounce; a resting sphere strikes once; a probe held in the surface strikes once and again only after it has left |
| The properties | Each row of §5.5: twice the mass, twice the impulse; the colour is the product; softness widens the pulse |
| Frame rate | The same run recorded as one, two and four steps per frame gives the same state, bit for bit |
| Determinism | Two runs from one seed give the same sphere and wave buffers after 600 steps |
| Reset and lifecycle | Reset returns to the start; every buffer is released (`GpuBufferRegistry`); regeneration rebuilds the stages |
| Structural budgets | Dispatches per step and per frame as §5.1 says; 0 bytes in steady state (`PerformanceProbe.SteadyAllocation`); GPU bytes |
| What exists | Rule 9 |

**Time budgets** (category `ProcGeoPerformance`, D18), on the icosphere
at frequencies 16 and 32:

- the wave alone, K = 1 and K = 4;
- contact with 16, 64 and 256 spheres;
- the **reference frame**: frequency 16, 64 spheres, the wave, the
  glow channel and the sphere mesh, at 60 frames per second, as cost
  added to the simulation alone.

### 5.9 Scenes

In `Assets/Scenes/ReactiveGeometry/Phase8`, built by the Phase 8
builder (D17), listed in `ReactiveGeometryDemoCatalogue`, each with an
Edit Mode and a Play Mode scene test. The Play Mode test reads the
status once at its end: strikes happened, the wave is not zero, the
mesh moved, nothing is invalid.

| Scene | Shows |
| --- | --- |
| `01_SphereSwarm` | An icosphere membrane and a swarm of small spheres drawn to it. Each bounce sends a ring over the sphere and a glow in the sphere's colour |
| `02_TouchProperties` | Three flat membranes with different surfaces (fast and crisp; slow and heavy; long glow), each struck in a loop by the same three kinds of sphere (small, light and hard; large, heavy and soft; one between). The same sphere on three surfaces, three spheres on the same surface |
| `03_ContactAcrossSurfaces` | A torus, a Möbius strip, a sine surface and a cylinder, each with a few spheres: the pulse goes round the tube and across the twist, and never jumps a gap |
| `04_DrivenProbe` | A probe on a transform that a small script of the demos assembly moves along a path: it touches a plane, stays, leaves, returns. One strike per touch. The probe can also be moved by hand in the Scene view while playing |

## 6. Milestones

Each milestone ends with its tests run and its **Docs** line done, and
with an entry in §9.

### Stage A: ground and spikes

**M0. Baseline.**
- Start the windowed Editor (or share the running one). Run the
  assemblies of §4.2 and record counts.
- Check every statement of §4.3 against the code and correct §5 where
  it is wrong.
- **Docs**: §9 baseline.

**M1. Spike S1: the closest triangle.** Time box: one working session.
- In the test assembly, not the runtime: the Broad and Resolve kernels
  reduced to the search, on the icosphere at frequencies 16 and 32,
  at rest and deformed, with 16, 64 and 256 random spheres.
- Criteria: (a) `InterlockedMin` on a `uint` buffer compiles and runs
  on D3D12; (b) the distance agrees with a CPU reference within the
  quantum, for every sphere, in 100 seeded configurations; (c) two
  runs agree bit for bit; (d) the cost of the search, as a table.
- If (a) or (d) fails, measure the fall-backs of §5.4.
- **Docs**: §9, the figures and the choice.

**M2. Spike S2: the wave on the graph.** (checkpoint, D21) Time box:
one working session.
- In the test assembly: the weights and the wave kernel, on the
  icosphere at 8, 16 and 32, a plane at 32 × 32 and 128 × 128, and the
  torus.
- Criteria: (a) front speed within 10 % of the speed asked, at every
  resolution; (b) on the plane, speed along a diagonal within 10 % of
  speed along an axis; (c) 10,000 steps bounded at the stability
  limit; (d) the shape of a strike (peak and width at a fixed graph
  distance) within 20 % across the three icosphere resolutions; (e)
  the cost of a sub-step, as a table.
- Choose the default smoothing and the envelope from what (d) shows.
- If a criterion fails: try the remedies the result suggests (more
  smoothing, a longer shortest contact time, mass lumping), then D19.
- **Docs**: §9, the figures, the tolerances the tests of §5.8 will
  use, and the hand-over note.

### Stage B: the surface wave

**M3. The wave and the solver.**
- `ISimulationStage` and its call in `NeighbourSimulation`;
  `SurfaceWaveStage`: weights at generation, state, kernel, stability,
  the force buffer and its use in `NeighbourIntegrate`; strikes from
  code (D14); reset and disposal.
- Tests: the wave rows of §5.8. Rule 9: the §13.3 budgets again, with
  no stage.
- **Docs**: Design §5.3 (the step with stages), §6 (a new subsection
  for the surface wave), §11 (kernels), §16 (a decision entry: a wave
  on the graph, and why not straight-line distance).

**M4. The wave for authors.**
- `SurfaceWave`, `SurfaceWaveChannelEffect`, their parameters and
  Inspector sections; the problems they report.
- Tests: parameters as the other components'; the channel carries the
  glow layer; allocation and dispatch counts.
- **Docs**: Design §8 (the fifth channel effect), §10 (parameter
  targets); the Control Signals Manual §7 rows (D16).

### Stage C: spheres and contact

**M5. Spheres.**
- `ContactStage` without contact: properties, seeded start, Advance
  (attraction to a point, gravity, drag, turbulence, the speed limit),
  the sphere mesh and its kernel; `ContactSurface` and
  `ContactSphereSet`.
- Tests: determinism, reset, lifecycle, bounds, allocation.
- **Docs**: Design §12 (the sphere mesh), a new section for contact
  begun.

**M6. Exact contact.**
- Broad and Resolve as §5.4: the search, the push out, the bounce, the
  side, the life cycle's states, the status; attraction to the closest
  point.
- Tests: closest point, the bounce, the speed limit, on the icosphere
  and each parametric surface, at rest and with the solver moving.
- **Docs**: Design, the contact section: the search, what exact
  covers, the limits.

**M7. The strike.** (checkpoint, D21)
- The strike record, injection in the wave kernel, the formulas of
  §5.5, the life cycle's strikes.
- Tests: the life cycle, the properties, the frame rate, the folded
  shape.
- **Docs**: Design, the contact section complete, with the property
  table; Design §17 (limitations: what this phase leaves).

**M8. Driven probes.**
- `ContactProbe`, the upload, Advance for the driven kind.
- Tests: a probe placed and moved by the test strikes when and where
  expected, once per touch.
- **Docs**: Design, the contact section: probes.

### Stage D: scenes, measures, close

**M9. Scenes.** (checkpoint, D21)
- The builder, the four scenes, the materials, the catalogue rows,
  the scene tests. Look at each scene in Play Mode with a capture and
  tune until a touch reads as a touch; the log gives the final values.
- **Docs**: Demos (a Phase 8 section, the table of scenes, "Last
  checked"); `Unity/AGENTS.md` (layout rows, test counts).

**M10. Measurements and budgets.**
- The time budgets of §5.8, three runs each; the structural budgets.
  A reference frame above 0.5 ms is reported before its budget is set
  (D18).
- **Docs**: Design §13 (a new subsection with the tables).

**M11. Close.**
- Full runs: `ProcGeo` Edit Mode and Play Mode, the performance
  category, the bridge tests, both Reactive Geometry scene assemblies.
  Counts in §9 and in `Unity/AGENTS.md`.
- The documents as repository rule 3 says: this plan to `Done/`;
  Design, Demos, Backlog (what is left, with source "P8"; items 15 to
  18 stay, corrected by what was learned; the plan's row leaves P1);
  Overview (phase table, "How solid it is", direction).

## 7. Checks only the owner can make

| # | Check | When | What to look for |
| --- | --- | --- | --- |
| 1 | Confirm or change D1 to D21 | Before M3; D1 and D19 before M1 | §2.2. D3 and D4 shape what a touch looks like most |
| 2 | Read the spike results | After M2 | Whether the cost of the search and the accuracy of the wave are acceptable; the hand-over note gives the figures |
| 3 | Watch the four scenes | After M9 | Whether a touch reads as a touch; whether the difference between spheres and between surfaces is visible in `02_TouchProperties`; the speeds and the glow |
| 4 | The reference frame's cost | After M10 | Whether the figure is acceptable for the target hardware; nothing is measured on a headset (Backlog item 11) |

## 8. Working method and hand-over

- Work milestone by milestone, in order. Within a milestone, run the
  tests it names before writing its log entry.
- Use the running Editor; check `unity status` before launching one.
- At the checkpoints (D21: after M2, M7, M9) write hand-over notes in
  §9: what is built, what is measured, what is open, what the owner
  should look at. Then go on, unless D19 says to stop.
- When something in this plan turns out wrong, correct the plan where
  it is wrong, and say so in the log.
- Keep `Docs/ReactiveGeometry` to its structure: this plan is the only
  extra document in the section while the phase runs.
- Commit only when the owner asks (rule 14).

## 9. Implementation log

Started on 2026-12-20 at the owner's request ("Implement
Docs/ReactiveGeometry/Phase8-Contact.md"). The defaults D1 to D21 are
taken as written and **unconfirmed**, as earlier phases did; §7 lists
what only the owner can check.

**Summary (finished 2026-12-20).** Built as planned, M0 to M11, on a
Mac (Apple M3 Pro, Metal), not the Windows machine §4.1 assumed. Both
spikes passed, so D19 was never needed. What exists:

- **The surface wave** (`SurfaceWaveStage`, `SurfaceWave.compute`): a
  damped wave equation on the neighbour graph with cotangent weights,
  inside the solver's fixed step, in two layers: deformation, which
  pushes the solver as a force, and glow, which `SurfaceWaveChannelEffect`
  writes to a channel. Components `SurfaceWave` and
  `SurfaceWaveChannelEffect`, with Inspectors and controllable
  parameters.
- **Contact** (`ContactStage`, `Contact.compute`): spheres simulated on
  the GPU (`ContactSphereSet`) and driven probes (`ContactProbe`) on a
  `ContactSurface`; the exact closest triangle to each sphere, every
  triangle against every sphere, resolved twice a step; one strike per
  touch, entered into the wave at the triangle touched; the spheres
  drawn as one mesh. No Unity physics and no readback.
- **Four scenes** in `Assets/Scenes/ReactiveGeometry/Phase8`, by
  `ReactiveGeometryPhase8Builder`, with their Shader Graphs and tests.
- **Budgets** (M10): the reference frame adds 0.108 ms (Design §13.5).

Changed from the plan, each said where it happened: contact is five
dispatches a step, not three (§5.1, M9); the glow is a brightness over
the footprint of the touch (§5.5, M9); the glow layer's default return
is 6.25; one time budget is from ten runs, not three (§9.11); and
fourteen older shader functions were rewritten with one return for
Metal (M0, M9). The hand-over notes are §9.4, §9.8, §9.10 and §9.13.

### 9.1 M0: baseline (2026-12-20)

**The machine is not the one §4.1 assumed.** The development machine
is now a Mac (Apple M3 Pro, macOS 15, **Metal**), with the running
windowed Editor (Unity 6000.7.0f1) driven by the Unity CLI at
`~/.unity/bin/unity`. Every figure of this log is Metal on that GPU;
none is comparable with the D3D12 figures of Design §13. §4.1 is
corrected below.

Counts at commit `a6817f7`, before any change:

| Assembly | Found | §4.2 said |
| --- | --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 245: 244 passed, 1 failed | 221 (model importer phase 2 added 24 since) |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed | 6 |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | 10 passed | 10 |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 19: 14 passed, 2 skipped (no demo track), 3 failed | 19 |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` | 17: 10 passed, 1 skipped, 6 failed | 17 |

The failures, none caused by this phase:

- `NeighbourSimulationTests.Simulation_RemainsAtRestWithoutImpulse`
  drifts just over its 2e-5 tolerance on Metal.
- Seven scene cases (two Edit Mode, five Play Mode, and Phase 1's
  in both) fail on **shader warnings that Metal gives and D3D does
  not**: "potentially uninitialized variable" from functions that
  return early in five kernels (`Icosphere.compute`'s
  `ProjectRecursive`, `PathPipeline.compute`'s `ResolvedTwist`,
  `NeighbourSimulation.compute`'s `LimitInwardDisplacement`,
  `NoiseFields.compute`'s `sampleNoise`, `EventFields.compute`'s
  `eventDirection`). Each was rewritten with one return and the same
  result. Every new kernel of this phase is written so too.
- `Phase6/01` counts 6943 vertices in its branch graph against 6944
  expected: a difference of the Mac, not of this phase.

The statements of §4.3 hold, except that the fields of a frame are
recorded only on a frame that steps (Design §6.2, Phase 7 M6), which
changes nothing for this phase. Two facts §5 needs that §4.3 did not
say: `HostBoundComponent.RaiseEvent` always threw (no component took an
event before this phase: M4 makes it call a virtual `OnEvent`), and
the index buffer is raw, bound to kernels as `StructuredBuffer<uint>`.

### 9.2 M1: spike S1, the closest triangle (2026-12-20)

`Tests/EditMode/Spikes/ContactSearchSpike.compute` and
`ContactSearchSpikeTests.cs` (explicit, category `ProcGeoSpike`): the
Broad and Resolve kernels reduced to the search, and the fall-back
walk. `ContactGeometry.hlsl` (the closest point, Ericson's
region test as one chain of branches; the lower bound per triangle; the
packing) is already the runtime include.

The packing: 15 bits of distance level through a square-root curve
(`level = round(√(d / range) · 32767)`, finer near the surface, where
the choice matters), 17 bits of triangle (D12's 131,072).

| Criterion | Result |
| --- | --- |
| (a) `InterlockedMin` on `uint` | Compiles and runs on Metal |
| (b) Accuracy | 100 configurations of 32 spheres, rest and deformed, icosphere 16: 2,800 spheres found, 400 out of range as expected. Largest difference from the CPU reference (double precision, brute force) 2.93e-5, 41 % of the quantum at that distance |
| (c) Determinism | Two runs equal bit for bit |
| (d) Cost | Below |

The search (clear, broad, resolve) against the walk fall-back, in ms of
GPU time, median of the runs:

| Triangles | Spheres | Atomic search | Walk |
| --- | --- | --- | --- |
| 5,120 | 16 | 0.017 | 9.6 |
| 5,120 | 64 | 0.032 | 17.1 |
| 5,120 | 256 | 0.105 | 17.8 |
| 20,480 | 16 | 0.022 | 39.9 |
| 20,480 | 64 | 0.049 | 75.9 |
| 20,480 | 256 | 0.192 | 79.7 |

An empty submission costs 0.005 to 0.007 ms. **D1 holds**: the atomic
minimum is accurate, deterministic and cheap; the walk is two to three
orders of magnitude slower and is not needed.

### 9.3 M2: spike S2, the wave on the graph (2026-12-20)

**Deviation:** S2 ran against the runtime kernel
(`Runtime/Shaders/Resources/ProcGeo/SurfaceWave.compute`, written in
full for it), not a copy in the test assembly, so that M3 tests what was
measured. The spike is `Tests/EditMode/Spikes/SurfaceWaveSpikeTests.cs`
(explicit, `ProcGeoSpike`), stepping the stage alone at 60 Hz
(`WaveTestRig`). Distances on the torus are Dijkstra distances over the
graph's rest lengths; elsewhere geodesic.

**The operator as built.** `WaveWeights` runs once at generation: per
vertex, over its faces in their sorted order (so the sum is
deterministic), it adds a third of each face's area, and half the
cotangent of each angle to the slot of the edge opposite. A negative
weight (an obtuse triangle) or one that is not finite becomes 0, and an
edge that is not structural carries none. A slot stores `w_ij / A_i`;
the vertex keeps `S_i = Σ w_ij / A_i`, its area and its mean edge
length. `WaveStep` is symplectic Euler, `v += dt·a`, then
`u += dt·v`, with the speed lowered per vertex to
`1 / (dt · √(2 S_i))` where the asked one would be unstable, the
smoothing capped at `0.3 / (dt · S_i)`, the damping at `0.6 / dt` and
the return at `0.5 / dt²`.

**The envelope.** A strike enters over its contact time by the raised
cosine `E(x) = x − sin(2πx) / 2π`, whose increments sum to 1; the share
of a sub-step is `E(t₁/T) − E(t₀/T)`, with the elapsed time
`(step − start step) · fixed dt + sub-step · dt_s`. The contact time is
never under two mean edge lengths over the speed at that vertex.

| Criterion | Result |
| --- | --- |
| (a) Front speed, asked against measured | Icosphere 8: 0.927 (−7.3 %); 16: 0.953 (−4.7 %); 32: 0.972 (−2.8 %, 2 sub-steps). Plane 32: 0.473 of 0.5 (−5.4 %); 128: 0.491 (−1.7 %, 2 sub-steps). Torus: 0.514 of 0.5 (+2.7 %). All within 10 % |
| (b) Diagonal against axis, on the plane | 1.020 at 32, 1.011 at 128 |
| (c) 10,000 steps at the stability limit | Bounded and finite on icosphere 16, plane 32 and torus (stable speeds at 60 Hz: 1.146, 1.083, 1.296). The largest value is the same early and late (195, 512, 209). Asking twice the stable speed lowers it and stays bounded |
| (d) Shape across icosphere 8, 16, 32 | With a contact time of 0.45 s: peak within 2 to 4 %, width within 14 to 16 % for every smoothing from 0.001 up; with no smoothing the width spreads 29 %. With 0.3 s the width spread 29 to 54 %: at icosphere 8 the shortest contact time the mesh carries is about 0.3 s, so a sharper strike is limited there by the mesh, as §5.5 intends |
| (e) Cost of a step, icosphere 16 or 32 | 1 sub-step: 0.010 to 0.011 ms; 4 sub-steps: 0.027 to 0.036 ms |

**Chosen:** smoothing 0.002 for both layers (the width criterion holds
from 0.001; 0.002 leaves a margin); the raised-cosine envelope. Default
settings: deformation speed 1.2, damping 1.2, return 0.5; glow speed
0.6, damping (fade) 5, return 2; force gain 60; one sub-step.

**Tolerances for the tests of §5.8:** speed within 10 %; the shape
within 20 % for strikes the mesh carries (contact time at least
0.45 s on the icosphere 8).

### 9.4 Hand-over note after M2 (checkpoint, D21)

- **Built:** the contact include and the search spike (S1), the wave
  kernel and stage (S2), and the Metal warning fixes of M0.
- **Measured:** S1 and S2 meet every criterion on Metal; no fall-back
  was needed, so D19 does not stop the work. The figures are in §9.2
  and §9.3.
- **Open:** nothing is measured on D3D12 or on a headset (Backlog
  item 11); the M0 failures that are differences of the Mac remain.
- **For the owner (§7 check 2):** whether 0.1 to 0.2 ms for the search
  at 256 spheres and about 0.01 ms per wave step are acceptable, and
  whether a strike that the coarsest mesh widens (icosphere 8 below
  about 0.3 s) is.

### 9.5 M3: the wave and the solver (2026-12-20)

- **The stage hook.** `ISimulationStage` (`Runtime/Simulation`):
  `Order`, `BeginFrame`, `RecordStep`, `RecordPublish`, `RecordReset`;
  `ISimulationForceStage` adds `StageForce`. `NeighbourSimulation`
  keeps its stages sorted by order (contact 0, wave 10), calls
  `BeginFrame` once per frame that steps, `RecordStep` after each
  integrate, `RecordPublish` after the publish and `RecordReset` in its
  reset. Its `Time` and `StepSequence` give a stage the step's index.
  `DispatchCount` stays the solver's own.
- **The force (D3).** `NeighbourIntegrate` adds `_StageForces[vertex]`
  when `_StageForceEnabled`; the force of the first force stage whose
  `StageForce` is not null. With none, the rest-normal buffer is bound
  as a read-only placeholder (D3D refuses a buffer bound both ways).
  A force gain of 0 makes `StageForce` null, and the solver then gives
  the same bits as with no wave (tested).
- **Strikes from code (D14)** are written at once into one of 8
  reserved records, round robin, with the step they start at, rather
  than advanced each step as §5.5 says of contact records: the kernel
  computes the elapsed time from the start step, so neither kind of
  record needs advancing. Records are 48 bytes.
- **Tests** (`SurfaceWaveTests`, 27 passed): weights finite and not
  negative on the icosphere and seven parametric surfaces; on a flat
  grid the operator gives 4 for `x² + z²` and no weight on a diagonal;
  the front speed of S2 as regression cases; on a thin fold (two sheets
  0.06 apart, a test generator) a strike on one sheet reaches the
  facing point only by going round; 10,000 steps at the highest settings
  bounded on all eight surfaces; a struck membrane dips inward and
  returns to rest; zero force gain is bit-identical; reset and disposal.
  The fold needs 2 sub-steps at speed 0.5 (its fold is fine-meshed).
- **Rule 9:** `SimulationPerformanceTests` with no stage, 18 passed;
  a step of the icosphere 16 costs 0.011 ms, as before the hook.

### 9.6 M4: the wave for authors (2026-12-20)

- **`SurfaceWave`** (`Runtime.URP/Authoring`): owns the stage while the
  host's simulation exists. The host keeps a list of stage sources
  (`ISimulationStageHost`): a source attaches when it registers, if the
  simulation exists, or when the host generates with one, and detaches
  on release. The component gives the stage its settings at the start
  of each frame that steps (`ISurfaceWaveSettingsSource`), so a
  parameter set from outside acts at the next step. Its problems (no
  host, no simulation, a second wave on the host, a mesh that is not
  triangles, a speed above the stable one, with the remedy) are logged
  once per change and shown in its Inspector, which also gives the
  stable speed and a button that strikes.
- **The strike event.** `HostBoundComponent.RaiseEvent` now checks the
  kind and calls a virtual `OnEvent`; `SurfaceWave` strikes its strike
  vertex with the payload as impulse and its strike colour times the
  impulse's magnitude as glow, over its strike contact time, at the
  next step. The event's time offset is not used: a step is the finest
  time the wave has.
- **`SurfaceWaveChannelEffect`**: the glow layer into a channel three
  wide, or the deformation's magnitude into one wide (kernel
  `WriteSurfaceWave`). The plan called it the fifth channel effect; it
  is the eighth. It has a gain, `procgeo.surfaceWaveChannel.gain`, which §5.7
  did not list: every component exposes at least one parameter
  (`GeometryParameterTests`), and every other channel effect a gain;
  §5.7 is corrected. A width that does not match the mode, or no wave, is
  its problem in the channel effect Inspector.
- **Tests** (`SurfaceWaveComponentTests`, 7 passed): the parameter
  table; the wave following the host (generation, a new geometry,
  disable, simulation off and on, destruction releasing every buffer);
  a second wave; the speed problem; the channel equal to the glow
  layer times the value at every vertex; the effect's problems; three
  dispatches a step at three sub-steps and no allocation over sixteen
  frames of strikes, parameter writes, steps and the channel.
  `GeometryParameterTests` now expects 25 components and lets an event
  parameter through.
- **Runs after M4:** `Sonosthesia.ProcGeo.Tests.EditMode` 279, 278
  passed, the one failure the Metal drift of M0;
  `Sonosthesia.ProcGeo.Signals.Tests.EditMode` 6 passed.
- **Docs:** Design §5.3 (the step with stages, stage sources), §6.3
  (new: stages and the surface wave), §8 (the eighth effect), §10, §11
  (kernels, includes, the Metal rule), §16.13 (a wave on the graph);
  the Control Signals Manual §7 rows.

### 9.7 M5 to M8: spheres, exact contact, the strike, probes (2026-12-20)

Built together, since the four share one kernel file and one stage, and
tested milestone by milestone.

- **`ContactStage`** (`Runtime/Contact`) and `Contact.compute`: five
  kernels, `ContactReset`, `ContactAdvance`, `ContactBroad`,
  `ContactResolve`, `ContactSphereMesh`. Structures: properties 64
  bytes, state 80, a set 48, as §5.3 lists, plus a search range per
  sphere. Three dispatches a step, one a frame for the sphere mesh, as
  §5.1 says; the reset is one dispatch and is not per frame.
- **The strike's sign is the rest normal's**, interpolated at the
  point, and not the triangle's winding (§5.5 said "−side"): found while
  writing the tests, since the side of §5.4 is relative to the face
  normal, and a surface wound the other way would have been struck
  outward.
- **A driven sphere ends each frame exactly on its transform** (the
  last step takes the end of the line, not a `lerp` that rounds), so a
  probe is where it is put.
- **Stage sources attach in an order** (`ISimulationStageSource.AttachOrder`:
  the wave 0, contact 10). Contact needs the wave's strike records; when
  a source is added or removed while the simulation exists, the host
  detaches the sources after it and attaches them again in order.
- **The sphere mesh's vertex buffer is taken again** whenever its
  submeshes change: changing a mesh's indices from the CPU gave it a new
  vertex buffer, and the kernel wrote into the old one
  (`TheSphereMeshFollowsTheSpheres` found it).
- **Components:** `ContactSurface` (on the host or below; owns the
  stage and the hidden sphere renderer; gathers the sets below the host
  and the probes that name it; sets first, then probes, what does not
  fit is reported), `ContactSphereSet` (seeded ranges with
  `ContactRandom`, an xorshift, the same on every machine; the motion of
  §5.3; a material), `ContactProbe` (a `MonoBehaviour`, not a host-bound
  component: it may be anywhere and names its surface). Inspectors for
  the three; the surface reads its counters on a button.
- **Defaults** (D7's fields, unconfirmed): strike gain 0.05, contact
  scale 3, rest speed 0.05, restitution 0.8, friction 0.1, glow gain 20,
  glow limit 4, tint white; a set of 24 spheres, radius 0.04 to 0.07,
  shell 1.6, range 0.6, attraction 3, drag 0.5, turbulence 1 at
  frequency 1.5. M9 tunes them by eye.
- **Tests:**
  - `ContactStageTests` (26 passed): start and reset; two runs from one
    seed equal bit for bit after 600 steps, spheres and wave; 240 steps
    recorded 1, 2 or 4 to a frame equal bit for bit; no free sphere ends
    a step inside the icosphere while the wave moves it; a sphere
    dropped on a plane leaves at 0.8 of its approach (2.453 in, 1.962
    out); a sphere at the speed limit does not pass through; the closest
    point against the CPU reference on the icosphere and the seven
    parametric surfaces, at rest and deformed (16 cases); the sphere
    mesh; three dispatches a step and one a frame, no allocation; the
    buffers released; the limits refused.
  - `ContactStrikeTests` (6 passed): one strike per bounce, and a sphere
    that lands without bouncing strikes once and stays in contact; a
    probe strikes where it touches, once per touch, not again while held
    or within a tenth of its radius; the formulas of §5.5 (twice the
    mass, twice the impulse; colour times tint; the glow limit; softness
    1 gives four times the contact time of softness 0; the record names
    the point under the probe); a strike from contact dips the membrane;
    on the fold a contact strike goes round; a probe strikes at the
    same step whatever the steps per frame.
  - `ContactComponentTests` (6 passed): the parameter tables; a surface
    with a set runs, lays out again when the set changes, and after 240
    steps has struck and lit the wave; the same seed gives the same
    spheres; no wave, a stretched host and too many spheres are
    reported; a probe follows its transform in the host's space
    (moved and scaled) and strikes once per touch; no allocation over
    sixteen frames of contact, the wave and the channel; everything
    released.
- **Runs after M8:** `Sonosthesia.ProcGeo.Tests.EditMode` 317, 316
  passed, the one failure the Metal drift of M0 (`GeometryParameterTests`
  now counts 27 components); `Sonosthesia.ProcGeo.Signals.Tests.EditMode`
  6 passed.
- **Docs:** Design §2, §5.3, §6.4 (new: contact), §11, §12 (the sphere
  mesh), §17; the Control Signals Manual §7 rows.

### 9.8 Hand-over note after M7 (checkpoint, D21)

- **Built:** the surface wave and its components (M3, M4), spheres,
  exact contact, the strike and probes (M5 to M8), with their tests.
- **Measured:** correctness only so far (§9.7); the costs come at M10.
- **Changed from the plan:** the strike's sign (rest normal), the
  attach order of stage sources, the channel effect's gain, the code
  strikes' start step (§9.5), and S2 run against the runtime kernel.
- **Open:** whether a touch reads as a touch is for the scenes (M9) and
  the owner (§7 check 3). The defaults of §9.7 are guesses until then.
- **For the owner:** nothing blocks; D19 was not needed.

### 9.9 M9: the scenes (2026-12-20)

- **Built.** `ReactiveGeometryPhase8Builder`
  (`Unity/Assets/Editor/ReactiveGeometryPhase8`, no assembly
  definition, D17): two Shader Graphs written with `ShaderGraphWriter`
  (*Contact Glow*: the glow channel as emission over a dark base;
  *Contact Sphere*: vertex colour as base, an emission flash that fades
  over a third of a second from each strike), five materials, and the
  four scenes of §5.9 in `Assets/Scenes/ReactiveGeometry/Phase8`, with
  `ContactProbePath` (the probe's loop of touches) in the demos
  assembly. The four are rows of `ReactiveGeometryDemoCatalogue`, with a
  new action, `ContactStrikes`. The Edit Mode scene test checks every
  contact surface, wave, set and probe, and that no collider or
  rigidbody is in a contact scene; the Play Mode test lets a contact
  scene play 3 s more (`ContactSeconds`) and then reads its counters
  once: strikes, no invalid sphere or wave value, a wave that holds
  something. Each scene was captured in Play Mode and tuned from the
  captures (`Unity/Temp/ReactiveGeometryScenes/p8_*.png`, not in git).
- **Faults found and fixed:**
  - *Parameter overrides after a domain reload.* Unity's hot reload
    serialized `HostBoundComponent`'s private override arrays and gave
    a null one back empty; `SurfaceWave.CurrentSettings` then read past
    its end and the wave did not attach in the open scene. The arrays
    are `[NonSerialized]` now, and the read checks the index.
  - *A false "no Surface Wave" on opening a scene.* The contact surface
    can be enabled before the wave beside it registers; it now waits
    for an enabled wave on the host, which attaches next.
  - *The Play Mode test's frames.* Its 60 frames ran 5 fixed steps, too
    few for any sphere to arrive: a contact scene now plays 3 s more.
  - *The glow's scale.* The wave takes a strike's glow as a total and
    divides it by the vertex's area (as it does an impulse), so a glow
    of 1 became about 200 at a vertex of the frequency 16 icosphere and
    the swarm lit the whole sphere white. Contact now gives the glow as
    a brightness times the area of the sphere's footprint (§5.5,
    corrected); `TheStrikeFollowsTheFormulasOfTheProperties` checks it,
    and that a soft sphere's glow is 16 times a hard one's.
  - *The glow's default fade.* Glow return 2 with damping 5 (§9.3) is
    overdamped, with a mode that decays at 0.44 per second: the glow
    built up. The default is critically damped now, return 6.25 (about
    0.4 s).
  - *Metal's shader warnings* in the path pipeline, the falloff, the
    attribute weight, the bend and twist masks and the event fields
    (one return each now). Every procgeo compute shader compiles on
    Metal with no message, and `Phase4/02` and `Phase4/04` pass their
    scene tests again.
- **Tuned from the captures:**
  - Every membrane's wave runs at two sub-steps: at one, the default
    speeds were above the stable speed of the scenes' meshes (the
    component warned).
  - The swarm pressed every sphere onto the surface (32 of 32 in
    contact), hopping and striking without pause: its sets now have
    attraction 2, launch 1.2, turbulence 2, drag 0.3.
  - The bouncers of `02` left their membranes off tilted dents and fell
    for good (at the speed limit, which applies with no surface: §5 of
    the backlog): each is drawn to its transform as well (attraction 3).
  - Strike gains of 0.05 to 0.08 with a force of 120 pushed the
    membranes to the solver's limits, with square pits and jagged
    edges: the scenes use 0.025 to 0.03.
  - The probe eased into each touch and struck at an approach of 0.09;
    it now falls (as the square of time) and strikes at about 3.7. Its
    second touch did not strike, the membrane still 0.06 low from the
    first: the probe membrane's deformation is critically damped
    (damping 3, return 2.25) and its glow fades in about 0.8 s.
- **A trial taken back: the solver's inward limit.** Every scene's
  largest displacement sat at 0.125 to 0.14 against a limit of 0.25:
  the limit's knee is a smoothstep from half the maximum, applied to the
  position every step, with slope 0 where it starts. A limit applied to
  the step instead let dents reach 0.25, and contact then failed
  against them: a sphere ended a step 2.4e-3 inside an icosphere, and
  another passed through a dent. Two passes of search and resolve per
  step brought the first to 2.8e-4 (a third did not help); the second
  needs contact to follow a fast surface. The limit is back as it was,
  the two passes are kept (§5.1, corrected: five dispatches a step),
  and both questions are in the backlog. A test that pushed a vertex
  for 40 steps passed with the present limit, so the stall is of
  moderate pushes only; it was not kept.
- **Runs after M9** (the running Editor on the Mac):
  `Sonosthesia.ProcGeo.Tests.EditMode` 317, 316 passed, the Metal drift
  of M0 the one failure; `Sonosthesia.ProcGeo.Signals.Tests.EditMode` 6
  passed; `Sonosthesia.ProcGeo.Tests.PlayMode` 10 passed;
  `Sonosthesia.ReactiveGeometry.SceneTests` 23: 20 passed, 2 ignored
  (no demo track), `Phase6/01` failing on its vertex count as at M0;
  `Sonosthesia.ReactiveGeometry.PlayModeTests` 21: 20 passed, 1 ignored.
  In the last, the contact scenes struck 14 to 54 times in their 3 s,
  with nothing invalid.
- **Docs:** Demos §10 (new) and §13, Design §6.3, §6.4, §10, §11, the
  Backlog (§1, §5 Contact, §7).

### 9.10 Hand-over note after M9 (checkpoint, D21)

- **Built:** everything up to the scenes: the wave and its components,
  contact, the strike, probes, four scenes with their builder and tests.
- **Measured:** correctness and the scenes' counters (§9.9). The costs
  are M10's; contact now runs two passes of search and resolve, which
  M10 measures as built.
- **Changed from the plan:** the glow is a brightness over the
  footprint (§5.5), contact is five dispatches a step (§5.1), the glow's
  default return is 6.25, a contact scene's Play Mode test plays 3 s
  more, and the scenes' settings are those of Demos §10, not the
  defaults.
- **Open:** whether a touch reads as a touch is the owner's (§7 check
  3); the solver's inward limit and contact against deep dents, the
  speed limit far from the surface, and fronts that follow a grid are
  in the backlog.
- **For the owner:** nothing blocks; D19 was not needed.

### 9.11 M10: budgets (2026-12-20)

`ContactPerformanceTests` (`Tests/EditMode`, category
`ProcGeoPerformance`, explicit, except the structural cases): the wave
at K = 1 and 4 and contact at 16, 64 and 256 spheres, on the icosphere
at frequencies 16 and 32; the reference frame on the host; GPU bytes.
Three runs on the Mac (Metal, the windowed Editor), then budgets at
twice the median, rounded up to two significant figures (D18); the
tables are in Design §13.5. A fourth and a fifth run checked them: 13
passed.

- **The reference frame** added 0.102, 0.113 and 0.108 ms: under
  0.5 ms, so its budget (0.22 ms) was set without asking (D18). It
  measures the compute of a frame; drawing is not in it.
- **Corrected rule, one case.** Contact with 16 spheres at frequency
  16 read 0.045, 0.015 and 0.015 ms in the three runs, so twice the
  median was 0.030 ms, and the fourth run failed it at 0.054. Six
  runs of that case alone read 0.047 to 0.055. The two runs at
  0.015 were the outliers, not the rule: the budget is twice the
  median of the ten runs, 0.097 ms. The warm-up was widened to the
  size of the first case (it was a frequency 4 sphere).
- **Structural.** The first form of the structural test counted the
  buffers after making the geometry, and the solver's, which belong to
  its resource and are made at the first step, were still held when
  it checked: it found 51 against 50. It now counts around the
  geometry.
- **Costs as built.** Contact runs two passes of search and resolve
  (§9.9), about half of its cost. 256 spheres on 20,480 triangles adds
  0.68 ms, the one case near a millisecond.
- No change to the code under test.

### 9.12 M11: close (2026-12-20)

Full runs in the running windowed Editor on the Mac, through the
Unity CLI, with an empty scene open:

| Assembly | Result |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 319: 318 passed; `Simulation_RemainsAtRestWithoutImpulse` failed, the Metal drift found at M0 |
| `ProcGeoPerformance` (category, explicit included) | 53 passed: the 42 earlier ones (budgets set on D3D12, all met on Metal) and the 11 of M10 |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | 10 passed |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 23: 20 passed, 2 ignored (no demo track), `Phase6/01_BranchGraphs` failed (6943 vertices against 6944, as at M0) |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` | 21: 20 passed, 1 ignored (no demo track) |

Against M0 (§9.1): 245 to 319 procgeo tests, 74 added by this phase;
the seven scene cases that failed on Metal's shader warnings pass; the
two failures left are the Mac's, not this phase's.

Documents brought to the state of the code: this plan moved to
`Done/`; Design (§6.3, §6.4, §13.5, §16.13, §17), Demos (§10, §13),
Backlog (the plan's row left P1; items 15 to 18 kept and corrected;
what the phase left, with source "P8"), Overview (the phase table,
how solid it is, the direction) and `Unity/AGENTS.md`.

### 9.13 Hand-over note at the close

- **Built and tested:** everything the plan names (summary above).
- **For the owner** (§7): confirm or change D1 to D21; watch the four
  scenes (check 3: whether a touch reads as a touch); say whether
  0.108 ms for the reference frame suits the target hardware (check
  4; nothing was measured on a headset). Whether a contact may ever be
  read back for sound or channels is the owner's decision (Backlog §2,
  item 17).
- **Left open,** in the Backlog with source "P8": the press, contact on
  tubes and trees, contacts other code can hear, fingertips (items 15
  to 18); the solver's inward limit, contact against deep dents, the
  speed limit far from the surface, fronts that follow a grid, a broad
  phase (§5 Contact).
- **Not changed:** no package outside procgeo, no signals package,
  `ShaderGraphWriter.cs`, the model importer, sound or
  `Docs/XRInteraction`.

