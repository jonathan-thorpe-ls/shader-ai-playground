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

- [Design.md](Design.md): §3 (the geometry resource), §5 (the host, a
  frame), §6 (simulation and fields), §8 (channels), §10 (controllable
  parameters), §11 (what runs where, the limit of 8 writable buffers),
  §12 (rendering), §13 (performance, the two kinds of budget), §15
  (testing), §16.1, §16.3 and §16.4 (the decisions this phase builds
  on).
- [Demos.md](Demos.md) §1 and §12 (how scenes are built and tested).
- [Backlog.md](Backlog.md): the items this phase takes, and §4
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

What it does not deliver is in the [Backlog](Backlog.md) §4, "Contact,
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
- **Dispatches added per fixed step:** 3 for contact (Advance, Broad,
  Resolve) and K for the wave (K from 1 to 4, default 1). **Per frame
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
| Brightness of the glow | `min(sphere glow × glow gain × impulse, glow limit)` | glow, and through the impulse its mass and speed | glow gain, glow limit |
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

Nothing is built yet.
