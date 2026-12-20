# Reactive Geometry - Phase 9: Touches Seen and Heard

Implementation plan for the ninth phase of `com.sonosthesia.procgeo`.
[Phase 8](Phase8-Contact.md) made spheres touch a membrane. This
phase makes those touches look right, finds how many of them the
machine can carry, and lets other code hear them:

- the ripples of a touched membrane are jagged, in their lighting and
  in their colour. The phase finds where that comes from, then fixes
  it;
- a script raises the size of the membrane and the number of spheres
  until a budget breaks, and reports how far they went;
- a touch reaches the CPU, in procgeo, with no dependency on Control
  Channels; a bridge package turns it into a stream of a channel made
  for it;
- in the demo scenes each touch plays a short percussive note, shaped
  by what the touch was like.

**Status: planned on 2026-12-20, its decisions confirmed by the owner the same day (§2); built and finished on 2026-12-20, at the owner's request ("Implement Docs/ReactiveGeometry/Phase9-TouchesSeenAndHeard.md"). The log is §9, with a summary at its top.** Its scenes that sound (stage F) needed [Virtual Instrument Phase 2](../../VirtualInstrument/Done/Phase2-PitchedLayouts.md), which was finished on 2026-12-20 before this phase started: the gate of D20 is open (§9.0).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Phase 8](Phase8-Contact.md): its §2.1 (the owner's decisions,
  still in force except where §2.1 here says so), §5 (the design this
  phase builds on) and the summary at the top of its §9.
- [Design.md](../Design.md): §5.3 (a frame), §6.3 (stages and the surface
  wave), §6.4 (contact), §8 (channels), §12 (rendering), §13
  (performance, the two kinds of budget, §13.5 the costs of contact),
  §15 (testing).
- [Demos.md](../Demos.md) §1, §10 (the Phase 8 scenes) and §13 (how
  scenes are built and tested).
- [Backlog.md](../Backlog.md): item 17 (contacts that other code can
  hear), which this phase takes, and §5 "Contact".
- [Control Channels Design](../../ControlChannels/Design.md) §4 (schemas),
  §5 and §6 (channels, the hub's step), §16 (invariants), and how the
  MIDI bridge registers its `note` schema.
- [Virtual Instrument Design](../../VirtualInstrument/Design.md): the
  whole of it is short. §5 (the gesture schema), §6 (the mapping), §7
  (the response), §8 (the consumer), §9 (time). The plan the owner
  named, [Contacts to Notes](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md),
  is its log.
- [Virtual Instrument Phase 2](../../VirtualInstrument/Done/Phase2-PitchedLayouts.md)
  §5.1 (the gesture map on pitched channels) and §5.4 (tunings,
  scales, pitch sets), and the note at its top on what this phase
  needs of it. This phase depends on it (D20).
- `Unity/AGENTS.md`: build and test commands, the layout, the test
  assemblies.
- The repository's `AGENTS.md`, "Documentation structure". Rule 10 of
  §3 says what to update and when.

Where this document and an earlier one disagree, this document wins for
phase 9, and the disagreement goes in the implementation log.

## Contents

1. [What phase 9 delivers](#1-what-phase-9-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 9 delivers

| Stage | Deliverable | Backlog item | Milestones |
| --- | --- | --- | --- |
| A | Baseline, then two time-boxed pieces of ground work: **the diagnosis of the shading** (a bench, two measures, and the share of the fault each candidate carries) and a spike on reading a small buffer back without waiting | | M0 to M2 |
| B | **The capacity sweep**: a script that raises the membrane's vertex count and the sphere count until the geometry costs 5 ms a frame or the scene falls under 100 frames a second, whichever breaks first, and writes the frontier | §5 "A broad phase": measured, not built | M3, M4 |
| C | **Smooth ripples**: the remedies the diagnosis calls for, in the order of their share, until the measures of §5.1 are met; the Phase 8 scenes built again | §5 "Wave fronts follow the grid"; §5 "The solver's inward limit", if the diagnosis names it | M5, M6 |
| D | **Touches on the CPU**: a record per sphere written on the GPU, read back without waiting, and given to listeners in procgeo as touches that begin, change and end | Item 17, option (a) | M7, M8 |
| E | **The bridge to Control Channels**: a new package, the `surfaceTouch` schema, a source that writes one stream per touch at its time, and a pitch source that picks each touch's note from a scale | Item 17 | M9, M10 |
| F | **Scenes that sound**: five scenes with a builder and tests; in three of them each touch is a short percussive note of the wavetable instrument, through a gesture mapping and a response per patch. **Waits for Virtual Instrument Phase 2** (D20) | Item 17 | M11, M12 |
| G | Measurements and budgets (the delay from a strike to its note among them); the close | | M13, M14 |

What it does not deliver: a press that lasts (item 15), contact on
tubes and trees (item 16), spheres on XR fingertips (item 18), a touch
that is known before it happens (§5.4, "Not in this phase"), and
anything measured on a headset or a second graphics API (item 11).

**Done when:**

1. the measures of §5.1 are met on the bench and on the four Phase 8
   scenes, and the log says which candidate caused what share of the
   fault;
2. the sweep runs from one command and its frontier is in
   [Design](../Design.md) §13;
3. a listener in procgeo is told of every touch, with nothing
   allocated in steady state and with the simulation bit for bit as it
   is with nobody listening;
4. procgeo refers to no channels assembly, and the bridge refers to
   procgeo and the channels core alone (both asserted by tests);
5. in three scenes a touch is a note whose loudness, onset, colour,
   place and pitch follow the touch, and the delay from the strike to
   the note is measured and stated;
6. every scene and test that passed before the phase passes after it.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-20

From the request that asked for this plan, and from the owner's answer
to the plan the same day (the last three rows). They are not open to
reinterpretation.

| Question | Decision |
| --- | --- |
| The subjects | Four: smoother shading; a script that pushes the parameters to a budget; touches read back to the CPU with a bridge to Control Channels; demo scenes in which touches play notes |
| The shading | The ripples on touched membranes are "very jagged, unsmooth, discontinuous (both in terms of lighting and colour) along faces". **Understand where it comes from, then fix it.** Candidates the owner named: material settings, normals, welded vertices, "and anything else you can think of" |
| The budget | The script raises **the target model's vertex count and the contact sphere count** up to **5 ms for the geometry calculations, or 100 frames a second overall, whichever breaks first** |
| Reading touches back | **Allowed.** This settles the decision left open by Phase 8 ([Backlog](../Backlog.md) §2, "Whether contacts may be read back") and changes its "no readback" for this one thing. Rule 3 (§3) says how narrowly |
| Where the reading lives | **In procgeo, with no dependency on Control Channels.** A **bridge** carries the touches to Control Channels, with **a channel schema made for them** |
| The demo scenes | They **map the touches to short percussive synth notes, modulated by the characteristics of the touch**, as [Virtual Instrument Phase 1](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md) did for collisions |
| The pitch of a touch | This phase **depends on [Virtual Instrument Phase 2](../../VirtualInstrument/Done/Phase2-PitchedLayouts.md)**, and does not change the instrument package itself (D20). Then **a pitch source gives each touch its pitch: it selects on a configurable scale, at random, ascending or descending, with strides** (D18) |
| The time of a note | **An option switches** between the two rules of D19 |
| The planner's other defaults | **As recommended.** D1 to D17 and D21 to D25 are confirmed as written |

Still in force from [Phase 8](Phase8-Contact.md) §2.1: no Unity
physics; contact is found on the GPU, exactly; the pulse travels over
the neighbour graph and no distance is measured in a straight line in
the response; the glow is the sphere's colour times the surface's tint.

### 2.2 Proposed by the planner; confirmed by the owner on 2026-12-20

The owner took these as recommended and changed three, D18, D19 and
D20, which are written here as the owner set them. Where a default's
value comes from a measurement of the phase (the factor of D3, the
delay of D19), the measurement sets it and the log says so. If the
owner changes one again, correct this table and the sections it points
to, and note the change in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | Name and place | **Phase 9: Touches Seen and Heard**; scenes in `Assets/Scenes/ReactiveGeometry/Phase9` | §5.9 |
| D2 | Diagnose before fixing | No remedy is written before the bench of M1 has given each candidate its share of the fault. Remedies are then applied one at a time, largest share first, and one is kept only if the measures improve | §5.1, §5.2 |
| D3 | What "smooth" means, as a number | Two measures on a repeatable strike: the **roughness** of a field (how far a vertex is from the mean of its neighbours) and the **resolution error** (how far the coarse mesh is from the same strike on a mesh sixteen times finer). The target is roughness within twice that of the fine mesh, and no colour channel clipped. The owner's eye decides after that | §5.1 |
| D4 | What a remedy may change | A fault is fixed where it is. Anything else that changes the solver's or the wave's output is a setting whose default gives the old output bit for bit. The shared URP asset (`PC_RPAsset`) is not changed: anti-aliasing and tone mapping are set on a scene's camera and volume | §5.2 |
| D5 | Mesh sizes of the scenes | They may rise to what the sweep shows is cheap. A wave whose narrowest pulse is under four edges wide on its mesh is reported by the component, as a note, not a problem | §5.2 |
| D6 | What "the geometry calculations" are | Everything procgeo records and the GPU executes for one frame of a host that takes one fixed step: the solver, the stages (contact, the wave), the publish, the channel effects, the sphere mesh and the request for the touches. Measured as [Design](../Design.md) §13.1 measures every cost: many updates closed by one readback, no camera. **5.0 ms**, on the median | §5.3 |
| D7 | What "100 frames a second overall" is | The median time of a rendered frame is **10.0 ms or less**, over 10 s of Play Mode, the Game view at 1920 × 1080, vertical sync off, the scene's own material and light. Measured in the Editor; the points of the frontier are run again in a macOS player if one builds in a session (time box), and the player's figure is the one that counts where both exist | §5.3 |
| D8 | The sweep | The icosphere at six sizes (2,562 to 64,002 vertices) against sphere counts doubled from 16 and then bisected; the workload of Phase 8's M10 (a swarm that strikes all the time); the nominal preset, two wave sub-steps. One table, one line of conditions | §5.3 |
| D9 | The form of the script | An Editor command, `ContactCapacitySweep`, with a menu item and a static method the Unity CLI calls. It runs the geometry pass as explicit tests of the category `ProcGeoCapacity`, the frame-rate pass in Play Mode, and joins the two. No shell script | §5.3 |
| D10 | When a cap breaks before a budget | The caps are 256 spheres and 131,072 triangles. If the sweep reaches one first, the sphere capacity is raised to 1,024 (one session, time box) and the sweep run again. A cap that needs a new algorithm to pass (a grid, another way to gather strikes, more bits for the triangle) is reported with its figures and goes to the Backlog | §5.3 |
| D11 | How touches are read back | One **touch record** per sphere slot (80 bytes), written by the Resolve kernel, requested with `AsyncGPUReadback` once per frame that steps, and only while something listens. Never a synchronous read, never a wait | §5.4 |
| D12 | What a touch is | It **begins with a strike**, lasts while the sphere is in contact, and ends when the sphere is clear. A sphere that settles onto the surface too slowly to strike is not a touch (the press is item 15) | §5.4 |
| D13 | A touch that is lost | If a slot strikes twice between two snapshots, or a snapshot is skipped because four are in flight, the earlier touch is lost. It is counted, not recovered | §5.4 |
| D14 | The form of the API in procgeo | A struct (`ContactTouch`) and a listener interface registered on `ContactSurface`. No `UnityEvent`, no delegate per touch, no list handed out. Times are on the host's clock | §5.5 |
| D15 | The gate after the spike | If reading back fails its criteria (§6, M2) and the fall-backs do too, stop and ask the owner. Otherwise write the hand-over note and go on | §6 |
| D16 | The bridge package | `com.sonosthesia.procgeo.channels`, assembly `Sonosthesia.ProcGeo.Channels`, on procgeo (`Runtime`, `Runtime.URP`) and the channels core, and nothing else. Named as `com.sonosthesia.procgeo.signals` is. A name that began `Sonosthesia.Channels` would fail `ChannelsDependencyTests` | §5.6 |
| D17 | The schema | **`surfaceTouch`**, 29 floats, the table of §5.6. Fields that mean what a field of `collision` or `touch` means take its name. It has no field named `source` or `actor` | §5.6 |
| D18 | Who writes the pitch | **Set by the owner.** A **pitch source** (`SurfaceTouchPitch`, a component of the bridge), which the touch source asks at each begin. It holds a scale as a list of note numbers and a rule. The owner's three rules: *Random*, *Ascending* and *Descending*, each with a stride. Two more of the planner's, which follow the touch: *By set* and *By place*. The scale is typed by hand, or filled from a pitch set of Virtual Instrument Phase 2 (a tuning, a scale, a root, a range) by a small adapter in the scenes' assembly, since no package may refer to the instrument | §5.6 |
| D19 | The time of a note | **Confirmed, with an option to switch (owner).** Two rules on the touch source, chosen by a setting that can be changed while a scene plays. **Aligned** (the default): a stream begins at its strike's time plus a fixed delay, so that notes keep the spacing of their strikes; the delay is set from what the spike measures. **Soonest**: a touch is sent in the frame it arrives | §5.6 |
| D20 | The gesture map and the pitch | **Set by the owner: a dependency, not an edit.** The planner had proposed a small change to `GestureMap` in this phase. The owner made the phase depend on [Virtual Instrument Phase 2](../../VirtualInstrument/Done/Phase2-PitchedLayouts.md) instead: its M4 makes the gesture map copy the `pitch` of its input, and its M2 and M3 give tunings, scales and pitch sets as data. Nothing in `com.sonosthesia.instrument` is changed here. What this phase needs of that plan is written at its top. Stages A to E do not need it; stage F does, and waits | §5.7 |
| D21 | Patches, responses, mapping | Three short percussive patches, adapted copies of factory percussion patches, stored in `Phase9/Patches`; their responses written by the builder; one gesture mapping asset for `surfaceTouch`. Nothing of the Virtual Instrument scenes is referred to | §5.7 |
| D22 | Assemblies of the scenes | A new demos assembly under `Phase9/Demos` that refers to procgeo, the bridge, the channels core, the instrument (its gesture and pitch assemblies) and the sound engine, so that `Sonosthesia.ReactiveGeometry.Demos` gains no reference. The builder has no assembly definition (it uses `ShaderGraphWriter`). The two scene test assemblies gain the references | §5.9 |
| D23 | The Phase 8 scenes | Built again with the remedies. They stay silent and read nothing back | §5.9 |
| D24 | The value of a budget | As Phase 8 D18: twice the median of the baseline, rounded up to two significant figures | §5.8 |
| D25 | Checkpoints | Hand-over notes after M2, M6 and M11, and the work goes on, except at the gates D15 (the spike) and D20 (stage F waits for Virtual Instrument Phase 2) | §8 |

## 3. Rules

1. **Areas.** This phase edits `Unity/Packages/com.sonosthesia.procgeo`,
   `Unity/Packages/com.sonosthesia.procgeo.channels` (new),
   `Unity/Assets/Scenes/ReactiveGeometry`,
   `Unity/Assets/Editor/ReactiveGeometry`,
   `Unity/Assets/Editor/ReactiveGeometryPhase8` (to build its scenes
   again), `Unity/Assets/Editor/ReactiveGeometryPhase9` (new),
   `Unity/Assets/Tests/ReactiveGeometry`, `Docs/ReactiveGeometry`,
   `Unity/Packages/manifest.json` (the new package among the
   `testables`), the procgeo rows of `Unity/AGENTS.md`, the folder
   table of the repository's `AGENTS.md`, and the slot table of
   `Docs/ControlSignals/Manual.md` §7 if a controllable parameter is
   added. It uses `Assets/Editor/ShaderGraphWriter.cs` and does not
   change it. **Nothing in the channels, interaction, instrument,
   sound or signals packages changes** (owner, D20), and none of their
   documents, but for the note of this phase's dependency at the top of
   `Docs/VirtualInstrument/Done/Phase2-PitchedLayouts.md`, written with this
   plan. If something there seems to need a change, stop and ask the
   owner.
2. **No Unity physics**, as in Phase 8. No collider and no rigidbody in
   a scene of this phase.
3. **One thing is read back while a scene runs: the touch records**
   (owner, §2.1). The reading is asynchronous, of fixed size, requested
   at most once per frame that steps, and off unless something listens.
   No code waits for it (`WaitForCompletion` is not called outside
   tests). Nothing on the GPU depends on it: the simulation, contact
   and the wave give the same bits with it on and off. Everything else
   stays as Phase 8's rule 3 had it. The sweep and the bench are tools
   and tests, which may read back.
4. **No distance in a straight line in the response**, as in Phase 8.
   A remedy that widens the footprint of a strike walks the graph.
5. **Bounded work, fixed steps, nothing allocated in steady state.**
   The reader's arrays, the pool of pending touches and the source's
   tables have a fixed capacity, taken at setup.
6. **Determinism.** The same seed and steps give the same spheres, the
   same wave and the same touch records, bit for bit, on one machine.
   When a touch reaches the CPU is not deterministic; what it says is.
7. **Cost is part of the design.** A milestone that adds a dispatch or
   a request says how many per step and per frame, and the count is
   asserted. Time is measured with `PerformanceProbe`, in an explicit
   category, never in the regression run.
8. **A measurement is a number with its conditions**: machine, GPU,
   graphics API, Unity version, Editor or player, windowed, focus,
   vertical sync, resolution, commit, sizes, number of runs, statistic.
9. **What exists keeps working.** The budgets of Design §13.3 and
   §13.5 are run again after the solver's, the wave's or the contact
   kernels change, and must pass. The tests of Phase 8 pass, or the log
   says which one changed and why (a fault fixed, D4). The 21 scenes of
   Phases 1 to 8 keep passing their tests.
10. **Documents are part of each milestone.** Each milestone has a
    **Docs** line. `Design.md` and `Demos.md` are brought up to date
    when a milestone is built; `Backlog.md` takes what a milestone
    leaves open, with source "P9" and the milestone; `Overview.md`
    changes at M14. This plan holds the plan, the log and the hand-over
    notes (repository rule 6).
11. **One `MonoBehaviour` per file** in `Runtime.URP/Authoring` and in
    the bridge's runtime, or scenes cannot refer to it.
12. **New code adds no analyzer warning** (UAL0010, UAL0013).
13. **Every kernel function that returns a value has one return**
    (Metal: Design §11).
14. **The Editor.** One Editor on `Unity/`, shared with any other
    session. The procgeo GPU tests need the windowed, graphics-enabled
    Editor. The frame-rate pass of the sweep needs it focused, with the
    Game view visible.
15. **Commit or push only when the owner asks.** `.meta` files go with
    their files.

## 4. Environment and starting point

### 4.1 Environment

A Mac (Apple M3 Pro, macOS 15, **Metal**), Unity 6000.7.0f1, URP, the
project `Unity/`. The Unity CLI is `~/.unity/bin/unity`; run it from
`Unity/`, against the running windowed Editor. Every figure of Phase 8
was taken there; the older figures of Design §13 are D3D12 on another
machine and are not comparable. The display of this Mac refreshes at up
to 120 Hz, which matters for §5.1 (frames with no step) and for D7.

### 4.2 Test counts at the start

From the close of Phase 8 (2026-12-20) and from `Unity/AGENTS.md`:

| Assembly | Count |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 319: 318 passed, `Simulation_RemainsAtRestWithoutImpulse` failing on Metal |
| Category `ProcGeoPerformance` (explicit) | 53 passed |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | 10 passed |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 23: 20 passed, 2 ignored (no demo track), `Phase6/01_BranchGraphs` failing on Metal |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` | 21: 20 passed, 1 ignored |
| `Sonosthesia.Channels.Tests.EditMode` | 174 passed (run again at M9: it holds `ChannelsDependencyTests`) |
| `Sonosthesia.Instrument.Tests.EditMode` | 38 passed; more after Virtual Instrument Phase 2 (run again at M11: the scenes use the package) |
| `Sonosthesia.VirtualInstrument.SceneTests` | 28 passed (run again at M11) |

M0 runs them again and records what it finds.

### 4.3 The code today

Read from the code on 2026-12-20. Paths are under `Unity/`; `P` is
`Packages/com.sonosthesia.procgeo`. M0 checks each statement and
corrects §5 where one is wrong.

**What draws a ripple.**

- **Normals.** `PublishDynamicMesh` (`P/Runtime/Shaders/Resources/ProcGeo/NeighbourSimulation.compute`)
  sums, for each vertex, the cross products of its faces from the live
  positions: weighted by area, not by angle. It runs once per frame
  that steps, after the last step. Tangents are written once, at
  generation. No setting changes any of this.
- **Welding.** Every generator shares its vertices: the icosphere has
  10 f² + 2, and a closed parametric surface wraps by index and has no
  seam column. There is no flat-shaded or split-vertex path. Grids
  split every quad along the same diagonal. The Möbius strip joins its
  two ends with the normals of one side against those of the other.
- **The vertex format.** Every attribute is 32-bit float: position,
  normal, tangent, UV and the channels. The glow is the channel *Glow*
  on `VertexAttribute.Color`, three wide. Nothing is quantised or
  clamped on the way.
- **The glow.** `WriteSurfaceWave` (`ChannelEffects.compute`) writes
  `max(0, u.yzw)` times the gain, every frame. A strike enters at the
  three vertices of the triangle touched, by barycentric weight over
  the vertex's area, over a contact time that is never under two mean
  edges at the **deformation** layer's speed, for the glow too. The
  smoothing is 0.002 on both layers.
- **The material.** *Contact Glow* is a URP Lit Shader Graph written by
  the Phase 8 builder: base colour, smoothness 0.6, metallic 0, and
  emission = vertex colour × *Glow Intensity* (3 or 4), in the fragment
  stage. Front faces only. The normal block is not connected.
- **The camera and the light.** One directional light with no shadows.
  The pipeline asset has HDR on and MSAA off; the cameras have no
  anti-aliasing and no post-processing, so nothing tone-maps the
  emission and nothing softens an edge.
- **The solver.** Springs act along edges only; there is no bending
  term. The inward displacement is limited by a smoothstep from 0.125
  to 0.25; the displacement is clamped at 0.35 and the speed at 12, and
  either clamp resets the velocity. The wave's force is along the rest
  normal and acts one step late.
- **The sizes.** A pulse is `contact scale × radius × (0.5 + 1.5 ×
  softness)` wide: 0.06 to 0.42 with the scenes' spheres. The
  membranes' edges are about 0.066 (icosphere of frequency 16, 2,562
  vertices) and 0.0625 (planes of 32 × 32). So a pulse is between one
  and six edges wide, and the narrow ones sit at the two-edge floor.
- **Frames with no step** dispatch nothing: the mesh of the last step
  is drawn again. The step is 1/60 s.
- **Already seen.** Phase 8 lowered its strike gains after "square pits
  and jagged edges" at the solver's limits (its §9.9), and recorded
  that fronts follow the grid ([Backlog](../Backlog.md) §5).

**What a touch is on the GPU.**

- `ContactStage` (`P/Runtime/Contact/ContactStage.cs`, `Contact.compute`)
  holds up to 256 slots (`MaximumCapacity`), on at most 131,072
  triangles (`MaximumTriangles`, 17 bits of the packed minimum). Five
  dispatches a step (`ResolvePasses` is 2), one a frame for the sphere
  mesh.
- Resolve keeps each sphere's state (80 bytes: position, velocity, in
  contact or not, the side, the closest point and its normal) and, at
  a strike, writes a `SurfaceWaveStage.StrikeRecord` (48 bytes: three
  vertices and weights, the start step, the impulse, the glow, the
  contact time). The record does not hold the point, the speeds or the
  sphere, and nothing says when a contact ends.
- The wave kernel walks every strike record for every vertex in every
  sub-step: its cost grows with vertices times records.
- The CPU knows each slot's properties (radius, mass, softness,
  bounciness, colour, glow), since it draws them from the seed
  (`ContactRandom`) and uploads them.
- `ReadStatus` reads counters on request. Nothing else comes back.

**What measures.** `PerformanceProbe` (`P/Tests/EditMode`, internal to
the test assembly) times 240 updates closed by one synchronous
readback, five runs, and writes a report line with the conditions.
`ContactPerformanceTests` holds the swarm workload of Phase 8's M10.
No test or tool measures a rendered frame.

**The other sections, as this phase meets them.**

- A schema is `ChannelSchema.Create(name, fields)`; a field is fixed,
  changing or final, of type float, vector, colour or id. A bridge
  registers its own schema as `MidiNoteSchema.EnsureRegistered` does:
  at subsystem registration, in each component's `OnEnable`, and in an
  Editor initializer.
- A source takes a `ChannelWriter` once; `Begin(timeOffset)` and
  `End(id, reason, timeOffset)` carry a time that is the hub clock's
  now plus an offset of zero or less. A stream may begin and end in one
  frame. The hub steps once a frame, in `LateUpdate` at order 900.
  Writers are for the main thread.
- `GestureMap` (`com.sonosthesia.instrument`) follows any channel and
  resolves a mapping's terms by field name against its schema; it is
  not tied to `collision` or `touch`. **Its pitch is not in the
  stream**: it reads the id in the field `source`, looks it up among
  the interaction package's endpoints, and takes that object's
  `GesturePitch`, or its own default pitch. Its derived inputs
  `surface.x` and `surface.y` need that endpoint's collider.
- `GestureVoices` sends a note-on at the stream's begin time and a
  note-off at its end. A patch whose amplitude envelope has no sustain
  rings out whatever the note-off, so a stream of one frame is a whole
  percussive note. `SynthVoiceTarget` places an event by
  `FrameAfter(time − the previous step's time)`, which cannot go back
  further than half the engine's lead: an event stamped more than a few
  milliseconds before the previous hub step loses its place.
- The wavetable instrument plays eight notes. Virtual Instrument's
  measured delay from a physics callback to its note is 8 to 26 ms,
  17 ms on average, the same for every strike to 1 to 2.6 ms
  ([Design](../../VirtualInstrument/Design.md) §9).
- `InstrumentDependencyTests` fails if any other package refers to the
  instrument. Assemblies of scenes may.
- **Virtual Instrument Phase 2 was finished on 2026-12-20**, before
  this phase started (M0 corrected this line, which said it was not
  started). As planned, its M2 and M3 give `Tuning`, `Scale` and `PitchSet` (a
  function from a whole step to a note number) in
  `Sonosthesia.Instrument.Pitch`, an assembly that refers to nothing,
  with a library of tunings and scales as data; its M4 makes the
  gesture map copy `pitch` from a channel of a pitched schema and
  removes `GesturePitch`. M11 reads that phase's hand-over note for
  what was built.

## 5. Design fixed for this phase

Names of types, kernels and files are the plan's; an implementer may
change one for a good reason and says so in the log. The behaviour is
what is fixed.

### 5.1 The shading: diagnosis

The owner sees one fault and it may have several causes. Each cause
below is a candidate with the evidence the code gives for it (§4.3) and
the experiment that isolates it. M1 runs every experiment and gives
each candidate a share. No remedy is written first (D2).

| # | Candidate | Evidence | Experiment |
| --- | --- | --- | --- |
| C1 | **The fields are under-resolved.** A pulse one to six edges wide cannot be smooth on its mesh, in shape or in glow | The sizes of §4.3 | The same strike at frequencies 16, 32 and 64; the resolution error against the finest |
| C2 | **A strike enters at three vertices.** For its first steps the glow is one lit triangle and its fan, and the dent a single facet | The injection; fronts that follow the grid | The same strike with its total spread by hand over the vertices within its footprint (walked on the graph) |
| C3 | **The solver's limits act per vertex.** The inward knee, the two clamps and their velocity resets flatten a dent and leave steps at its rim | Phase 8 §9.9; the knee | The same strike at a tenth of the force (no limit reached), scaled back for comparison |
| C4 | **No bending.** Springs along edges let neighbours slide in the surface and fold at an edge, so a ripple shows saw teeth | The solver; [Backlog](../Backlog.md) §5 "Shear and bending edges" | Roughness of the displacement against the roughness of the wave's own deformation layer, which has no solver |
| C5 | **The normals.** Area weights on grids split along one diagonal lean one way; normals of a jagged surface are jagged; smoothness 0.6 shows every one in the highlight | The publish kernel; the material | Normals by angle weight, computed in the test from the same positions; the capture at smoothness 0.2 |
| C6 | **The glow clips.** Emission of 3 or 4 times the glow, with no tone mapping, clips each colour channel at 1 on its own: flat patches with polygon borders, and hues that shift | The material; the camera | The share of vertices and of pixels over 1; the capture with a neutral tone mapper on a volume |
| C7 | **The glow's zero is a crease.** `max(0, ·)` cuts a ringing layer at a line that follows the mesh | `WriteSurfaceWave` | The glow layer's sign over time for the scenes' settings; a capture with a soft floor |
| C8 | **A fault in the floor of the contact time.** The glow's shortest spread uses the deformation layer's speed, not its own | `SurfaceWave.compute` | Read the kernel; the glow's roughness with the floor on its own speed |
| C9 | **The wave's weights.** Speeds lowered per vertex and weights clamped at zero on obtuse triangles make a front uneven | The wave kernel | The count of lowered speeds in the scenes (`ReadStatus`); the front's shape on a grid with alternating diagonals, built in the test |
| C10 | **No anti-aliasing.** Edges of triangles and silhouettes are stepped at the pixel | The pipeline asset, the cameras | The capture with anti-aliasing on the camera |
| C11 | **Frames with no step.** At 120 Hz half the frames repeat the last mesh: the motion stutters | The host | The share of repeated frames at the display's rate; a capture sequence |
| C12 | **Open surfaces.** Back faces are not drawn, and the Möbius strip's normals cancel at its join | The graph; the generator | The captures of `03_ContactAcrossSurfaces` from behind and at the join |

The owner's three named candidates are here: material settings (C5,
C6, C7), normals (C5, C12) and welded vertices. On welding the code
says the vertices are shared everywhere, so the lighting cannot break
at an edge for want of a shared normal; M1 confirms it with one test
(no two vertices of a generated mesh share a position) and the Möbius
join is the one exception (C12).

**The bench** (`ShadingBench`, in the test assembly, and the scene
`01_ShadingBench` of §5.9). One strike from code
(`SurfaceWave.Strike`), so that it is the same every run: on the
icosphere at frequency 16, on a plane of 32 × 32 and on the torus, at
the vertex nearest a fixed direction, with the impulse, the glow and
the three contact times that the scenes' smallest, middle and largest
spheres give. The readings are taken at fixed steps (5, 15, 30 and 60
after the strike).

**Two measures**, computed in the test from one readback of the
positions, the wave state and the normals:

- **Roughness** of a field `f` (the displacement along the rest
  normal, each glow colour, and the normal):
  `√(Σ A_i (f_i − mean of f over the neighbours of i)²) / √(Σ A_i f_i²)`,
  over the vertices where the field is above a hundredth of its peak.
  A smooth field varies little across one edge; saw teeth score near 1.
- **Resolution error**: the root mean square of the difference between
  the field at frequency 16 and the same strike at frequency 64, at the
  vertices they share (a geodesic sphere of frequency 64 holds the
  vertices of frequency 16; M1 checks it, and otherwise samples the
  fine field at the nearest vertex), over the field's peak at
  frequency 64.

And one for colour: the **clipped share**, the fraction of lit vertices
whose emission is above 1 in any channel, in the bench and in
`01_SphereSwarm` after 3 s.

**Captures.** The bench scene and the four Phase 8 scenes are captured
in Play Mode at fixed steps, from fixed cameras, into
`Unity/Temp/ReactiveGeometryScenes/p9_before_*.png` at M0 and
`p9_after_*.png` at M6. They are for the owner's eye and are not
committed.

**The target (D3).** At the scenes' sizes: the roughness of the
displacement, of the glow and of the normals within twice that of the
same strike at frequency 64; a clipped share of zero in the bench and
under one in a hundred in the swarm. M1 writes the baseline and may
correct the factor, with its reason, before any remedy is tried.

### 5.2 The shading: remedies

Applied in the order of the shares M1 measured, largest first; ties in
the order of this table. After each one the bench is run again: a
remedy that does not improve a measure by a tenth is taken back and the
log says so. The work stops when the target is met; what was not needed
goes to the [Backlog](../Backlog.md) with its measured share.

| # | Remedy | For | Notes |
| --- | --- | --- | --- |
| R1 | **Faults fixed where they are**: the glow's floor on its own speed (C8), and anything else M1 finds that the code does not intend | C8 | D4: a fault, so the tests that pinned the old behaviour change and the log names them |
| R2 | **A strike with a footprint.** The total enters the vertices within the footprint, found by walking the graph from the triangle touched (a bounded number of rings), weighted so that the sum is unchanged. Or the same result by a few smoothing passes on the injected amount before it joins the layer | C2 | Rule 4: rings of the graph, no straight line. The totals of Design §6.3 (the same on a fine mesh and a coarse one) must still hold, and are tested |
| R3 | **Meshes that carry their pulses.** The scenes' membranes rise to a size at which the narrowest pulse is four edges wide or more, if the sweep (stage B) shows the cost is small; the floor of the contact time becomes a setting in edges (2 today); `SurfaceWave` notes a mesh too coarse for its settings | C1 | D5. Vertex counts in `ReactiveGeometryDemoCatalogue` change with the scenes |
| R4 | **Limits that do not crease.** The inward limit and the clamps eased so that they neither reset the velocity at a single vertex nor stall at half their value; and, if C4 has a share, a **bending term**: a force along the normal from the Laplacian of the displacement, with the cotangent weights the wave already has | C3, C4 | The bending term's default is 0, and the solver then gives the old bits. The inward limit was tried at Phase 8 M9 and taken back because contact failed against deeper dents: read its §9.9 and [Backlog](../Backlog.md) §5 first, and run `ContactStageTests` after every change |
| R5 | **Better normals.** Angle weights in the publish kernel; if that is not enough, one smoothing pass over the normals, as a setting of the host | C5 | Angle weights change every simulated scene's normals a little: run every scene test. A pass is one more dispatch per frame that steps, asserted |
| R6 | **The material and the camera.** In the *Contact Glow* graph, a soft knee on the emission that keeps its hue; a soft floor in place of the hard `max` (C7); a lower smoothness if C5 says so. On each scene's camera, anti-aliasing; on a volume of the scene, a neutral tone mapper | C6, C7, C10 | D4: per scene, never the shared pipeline asset. MSAA is a setting of that asset and is the owner's to turn on (§7) |
| R7 | **Motion between steps.** On a frame with no step the host publishes the positions advanced by their velocity for the time since the last step, and the sphere mesh likewise | C11 | Only if M1 finds the stutter visible at the display's rate. It changes Phase 8's D10 and adds a dispatch on frames that do not step; the simulation's state is not touched |
| R8 | **Both faces.** The glow material drawn on both sides for open surfaces | C12 | The Möbius join is described in Demos if it stays |

Not a remedy of this phase: drawing a subdivided surface on top of the
simulated mesh ([Backlog](../Backlog.md) §5, "A secondary-surface mode").
If the target cannot be met at an affordable mesh size without it, M5
says so with the figures and it is the owner's decision.

### 5.3 The capacity sweep

**What is asked** (owner, §2.1): raise the vertex count of the model
and the number of contact spheres until the geometry costs 5 ms or the
scene runs under 100 frames a second, whichever breaks first.

**Two measures, two passes** (D6, D7), because one needs no camera and
the other needs one:

| Pass | Measures | How | Breaks when |
| --- | --- | --- | --- |
| Geometry | The time of one frame of the host with one fixed step: solver, contact, wave, publish, channel, sphere mesh, and the touch request once stage D exists | Edit Mode, `PerformanceProbe.Updates`: 240 updates closed by one readback, five runs, the median. Explicit tests of the category `ProcGeoCapacity` in the package's test assembly, on the host as Play Mode runs it | The median is over 5.0 ms |
| Frame rate | The time of a rendered frame | Play Mode, a runner component in the scene `Sweep` (below): vertical sync off, no frame-rate target, the Game view at 1920 × 1080, 2 s to settle and 10 s measured; the median, the 95th percentile and the worst frame; also the steps taken per frame | The median is over 10.0 ms |

**The grid** (D8).

- **Vertices**: the icosphere, which is generated on the GPU and has no
  upper setting, at frequencies 16, 23, 32, 45, 64 and 80: 2,562,
  5,292, 10,242, 20,252, 40,962 and 64,002 vertices (5,120 to 128,000
  triangles, the last just under the cap).
- **Spheres**: 16, then doubled until a budget breaks or the cap is
  reached, then bisected between the last that passed and the first
  that failed, to the nearest 8.
- **Fixed**: the nominal preset (a step of 1/60 s), the wave at two
  sub-steps, the glow channel, the sphere mesh, and the swarm of
  Phase 8's M10 (drawn to the surface, stirred, thrown off at each
  strike, so that spheres touch all the time). The step rate and the
  sub-steps are parameters of the command, for a second table at the
  maximum preset if the owner asks.

**The result.** For each vertex count, the largest sphere count inside
each budget, the smaller of the two, and which broke first: 5 ms,
100 frames a second, or a cap.

```text
vertices  triangles  spheres at 5 ms  spheres at 100 fps  frontier  first to break
   2,562      5,120              ...                 ...       ...  ...
```

`ContactCapacitySweep` (D9; `Assets/Editor/ReactiveGeometry`, assembly
`Sonosthesia.ReactiveGeometry.Editor`) has a menu item, *Sonosthesia >
Reactive Geometry > Phase 9 > Run Capacity Sweep*, and a static `Run`
that the CLI calls through `unity command script eval`. It runs the
geometry pass (the tests write one CSV line per point), opens the scene
`Sweep`, enters Play Mode for the frame-rate pass (the runner writes
the same), joins the two and writes
`Unity/Temp/ProcGeoCapacity/frontier.csv`, `frontier.md` and the line
of conditions (rule 8). A run that is interrupted resumes from the
points already written. The runner (`CapacitySweepRunner`, in the
Phase 9 demos assembly) changes the host's frequency and the set's
count between points, waits for generation, and never measures a frame
in which it changed something.

**Reading the frame rate honestly.** The Editor adds its own time to
every frame. The runner first measures an empty scene: if that alone is
under 100 frames a second in the Editor, the Editor's figures are
recorded and marked void, and only a player's count. A macOS player
that runs the same runner from a command-line argument is built if it
builds in one session (D7); the sound section's build scripts
(`Assets/Editor/SynthPlay*Build.cs`) show the way. With a step of
1/60 s and 100 frames a second or more, four frames in ten take no
step, so the geometry pass (one step in every frame) is the worst
frame, not the mean; the report says both.

**The caps (D10).** From Phase 8's figures (0.68 ms for 256 spheres on
20,480 triangles), 256 spheres on 128,000 triangles should cost
somewhere near 4 ms, so a cap may well break before a budget on the
small meshes. Then: the sphere capacity becomes a setting up to 1,024
(the strike records, the sphere buffer, the minimum buffer and the
sphere mesh are sized by it; `MaximumContactStrikes` follows), with
one session as its time box, and the sweep runs again. What that
shows about the two costs that grow with the product (every triangle
against every sphere; every vertex against every strike record) is
written in Design §13 and in the Backlog's "A broad phase". The
triangle cap is the 17 bits of the packed minimum and is not raised in
this phase.

**Used for.** The frontier sets the mesh sizes R3 may use, and the
scene `05_DenseSwarm` is built at a point inside it (§5.9). The sweep
is run at M4 and again at M12, with the remedies and the reading in.

### 5.4 The touch record and its reading

**On the GPU.** A new buffer in `ContactStage`, one **touch record**
per slot, written by Resolve on its last pass. 80 bytes; the exact
layout is the implementer's.

| Field | Holds |
| --- | --- |
| `sequence` | The number of strikes of this slot since the reset. 0: never struck |
| `strikeStep` | The step of the latest strike |
| `state` | Clear, in contact, or resting, at the last step |
| `triangle` | The triangle of the latest strike |
| `point`, `normal` | Where the strike was, on the live surface, and the normal from the surface to the sphere, in the host's space |
| `restPoint` | The same barycentric point on the rest shape |
| `approachSpeed`, `grazeSpeed` | The normal and the tangential part of the sphere's speed relative to the surface, at the strike |
| `surfaceSpeed` | The surface's own speed towards the sphere, at the strike |
| `impulse`, `contactTime` | As given to the wave |
| `depth`, `slideSpeed` | Now: how far the sphere is in the surface, and its tangential speed against it. Zero when clear |
| `partSpeed` | The speed at which the sphere left, set at the step it became clear |

The fields of the strike are frozen at the strike; `state`, `depth`,
`slideSpeed` and `partSpeed` follow the life cycle of Design §6.4.
Resolve already computes all of it. No dispatch is added; Resolve
writes one more buffer (M0 counts its writable buffers against the
limit of 8, Design §11).

**The reading** (`ContactTouchReader`, `Runtime/Contact`, core
assembly).

```mermaid
sequenceDiagram
    participant H as Host
    participant C as ContactStage (GPU)
    participant R as ContactTouchReader
    participant L as Listeners

    H->>C: fixed steps of frame N (Resolve writes the touch records)
    H->>R: frame N stepped: steps s..s+n, at host time t
    R->>C: AsyncGPUReadback of the records (if a listener, if an array is free)
    Note over C,R: one to three frames, measured by S1
    C-->>R: snapshot of frame N arrives in frame N+k
    R->>R: per slot: compare with the last snapshot seen
    R->>L: TouchBegan, TouchChanged, TouchEnded, in slot order
```

- **When.** One request per frame that steps, after the frame's steps
  are submitted, and only while at least one listener is registered.
  With none, no request is made and Phase 8's "nothing is read back"
  holds as before.
- **Without allocating.** The reader owns four native arrays of the
  buffer's size and requests into the free one
  (`AsyncGPUReadback.RequestIntoNativeArray`), with one callback kept
  for its life. If all four are in flight the frame's snapshot is
  skipped and counted.
- **Decoding.** Snapshots are taken in the order they were requested.
  For each slot, against the last snapshot seen: a `sequence` that
  rose is a touch that **began** (if it rose by more than one, the
  touches between are lost and counted, D13); a slot whose touch is
  open and whose state is clear has **ended**; an open touch still in
  contact has **changed**. A touch that began and ended between two
  snapshots gives both, in that order, in one delivery.
- **Time.** The reader keeps, for the last 64 frames that stepped,
  the first step, the number of steps and the host's time. So a
  record's `strikeStep` gives the time of the strike on the host's
  clock, and its age when it is delivered.
- **Reset and regeneration.** A reset of the simulation ends every
  open touch (reason: reset) and discards the snapshots in flight; so
  does the stage's disposal.
- **Counters**, read on the CPU at no cost: snapshots requested,
  received and skipped; touches begun, ended and lost; the age of the
  last delivery in frames and in milliseconds, and the largest.

**Not in this phase.** A touch known before it happens: a free sphere
that approaches at a known speed will strike in a time the GPU could
estimate, and a record written a few steps early would let a note
sound with its strike, not after it. It is the natural next step if
the measured delay is too long for the owner's ear, and it goes to the
Backlog with the figures of M13. So does the estimate on the CPU for
driven probes (item 17, option b).

### 5.5 Touches in procgeo

`Runtime/Contact`, core assembly; nothing here names a channel.

| Type | Role |
| --- | --- |
| `ContactTouch` | A struct: the slot; the index of its set or probe among the surface's, and the index of the sphere within it; the sphere's properties (radius, mass, softness, bounciness, colour, glow) from the CPU's own tables; the strike (point, normal, rest point, the three speeds, the impulse, the contact time), in the host's space; the state, depth and slide speed now; the part speed once ended; the strike's time on the host's clock and its step; its sequence |
| `IContactTouchListener` | `TouchBegan(in ContactTouch)`, `TouchChanged(in ContactTouch)`, `TouchEnded(in ContactTouch, ContactTouchEnd)`: called on the main thread, in the frame the snapshot arrives, in slot order |
| `ContactTouchEnd` | Clear, reset, or lost |
| `ContactTouchReader` | §5.4 |

Authoring: `ContactSurface` gains `AddTouchListener` and
`RemoveTouchListener`, the counters in its Inspector, and
`TouchToWorld`, which gives a touch's point, normal and speeds in the
world (the host's scale is uniform, Phase 8 D9). It has no switch for
the reading: a listener is the switch.

A script that wants touches implements the interface and registers on
the surface in `OnEnable`. That is the whole of what procgeo offers,
and the bridge is one such script.

### 5.6 The bridge to Control Channels

**The package** (D16): `Unity/Packages/com.sonosthesia.procgeo.channels`,
version 2.0.0, with the runtime assembly `Sonosthesia.ProcGeo.Channels`
(on `Sonosthesia.ProcGeo.Runtime`, `Sonosthesia.ProcGeo.Runtime.URP`
and `Sonosthesia.Channels.Runtime`), an Editor assembly (the schema's
registration in the Editor, the source's Inspector) and Edit Mode
tests.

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

Procgeo knows neither channels nor the instrument. The bridge knows
neither the instrument nor sound. Only the scenes know all of them.
`ProcGeoDependencyTests` is widened to refuse any channels assembly in
procgeo; the bridge has its own dependency test.

**The schema `surfaceTouch`** (D17), registered as the MIDI bridge
registers `note`. Lengths, points and speeds are in the world.

| Field | Mode | Type | Meaning |
| --- | --- | --- | --- |
| `set` | Fixed | Id | The sphere set or probe, by its index on the surface |
| `sphere` | Fixed | Id | The slot |
| `point` | Fixed | Vector3 | Where the strike was |
| `normal` | Fixed | Vector3 | From the surface to the sphere |
| `place` | Fixed | Vector3 | The rest point over the rest bounds, each axis from −1 to 1 |
| `incidence` | Fixed | Float | 0 grazing to 1 perpendicular, as in `collision` |
| `approachSpeed` | Fixed | Float | As in `collision` |
| `grazeSpeed` | Fixed | Float | As in `collision` |
| `surfaceSpeed` | Fixed | Float | The surface's own speed towards the sphere |
| `mass` | Fixed | Float | The sphere's |
| `momentum` | Fixed | Float | `mass × approachSpeed` |
| `impulse` | Fixed | Float | As given to the wave: what the surface felt, after its strike gain and its weight there |
| `radius` | Fixed | Float | The sphere's |
| `softness` | Fixed | Float | 0 hard to 1 soft |
| `bounciness` | Fixed | Float | 0 to 1 |
| `colour` | Fixed | Color | The glow's colour: the sphere's times the surface's tint |
| `depth` | Changing | Float | How far in, now |
| `slideSpeed` | Changing | Float | As in `touch` |
| `partSpeed` | Final | Float | As in `collision` |
| `pitch` | Fixed | Float | A note number, fractions allowed; last, as in the pitched schemas of the core |

29 floats. The names shared with `collision` and `touch` mean the same,
so a mapping written for one reads much of the other. It has **no
`source` and no `actor`**: those hold interaction endpoints in the
core's schemas, and a gesture map would look a slot number up as one.

**The source** (`SurfaceTouchSource`, one `MonoBehaviour`). It names a
`ContactSurface` and a channel, registers as a touch listener, and
writes one stream per touch.

- Touches arrive when the snapshot does; the source keeps them in a
  fixed pool and writes them before the hub's step of that frame, or
  of the frame their time falls due.
- `TouchBegan`: `Begin` with the fixed fields; `TouchChanged`: the two
  changing fields; `TouchEnded`: `partSpeed` and `End` (released for
  clear, the matching reason for reset and lost).
- **Filters**: a smallest impulse under which a touch is not sent, and
  a longest life after which a resting sphere's stream is ended (timed
  out; 2 s as the collision source has).
- **The pitch (D18)** is asked of the pitch source the component
  names (below), once, at the begin. With none, the stream carries the
  component's default pitch (60).
- **The time (D19)**, a setting that can be changed while the scene
  plays; a change acts from the next touch. *Aligned*: the stream begins at the strike's
  time plus the component's delay, written in the frame that time
  falls in, with the offset that puts it at its place in the frame; so
  two strikes a step apart are two notes a step apart, whatever frames
  their snapshots came in. A touch that arrives after its time is sent
  at once and counted late. *Soonest*: every touch is sent in the frame
  it arrives, at that frame's time. The default is Aligned, with the
  delay M2 measures (the age that 99 touches in 100 are under, rounded
  up to a frame). An end is placed the same way, never before its
  begin.
- It reports what an author can get wrong (no surface, no channel, a
  channel of another schema) as a problem, once, and does nothing.
- Counters: streams begun and ended, touches filtered, late, and
  dropped because the pool was full.

**The pitch source** (`SurfaceTouchPitch`, one `MonoBehaviour` of the
bridge; D18, the owner's). It gives each touch its pitch. It holds
**a scale**, as an ordered list of note numbers (fractions allowed, so
any tuning fits), and **a rule** for choosing in it:

| Rule | The note of a touch | Settings |
| --- | --- | --- |
| *Random* | A note of the scale drawn by a seeded generator: the same seed and the same touches give the same notes | The seed; whether the note just played may come again |
| *Ascending* | The note `stride` places above the last one given, going round to the bottom at the top | The stride (1 or more), the place it starts |
| *Descending* | The same, downward | The stride, the place it starts |
| *By set* | The note at the index of the touch's sphere set or probe, going round | |
| *By place* | The note at the touch's `place` along a chosen axis, the scale spread evenly from −1 to 1 | The axis |

The first three are the owner's. A stride of 2 on a scale of seven
plays thirds; a stride that shares no factor with the scale's length
visits every note. The last two are the planner's, kept because they
make the pitch a characteristic of the touch: which sphere, and where
it landed. One counter serves the whole source: touches are counted in
the order they are delivered, which is the order of their strikes'
snapshots and, within one, of their slots. `SetScale` replaces the
list while a scene plays, without allocating when the length is
unchanged; the counter keeps its place. An empty scale is a problem,
reported once, and the touch source then uses its default pitch.

**Where the scale comes from.** The list can be typed in the
Inspector. To take it from a tuning, a scale, a root and a range, as
the owner asked ("a configurable scale"), a small adapter in the
scenes' assembly, `TouchScaleFromPitchSet`, resolves a pitch set of
Virtual Instrument Phase 2 over a range of steps into note numbers and
gives them to the pitch source, when the scene starts and whenever the
set changes. The adapter is not in the bridge because no package may
refer to the instrument (`InstrumentDependencyTests`); if the owner
wants it in a package, that is a decision for both sections
([Backlog](../Backlog.md), at the close).

### 5.7 From a touch to a note

```mermaid
sequenceDiagram
    participant GPU as Contact (GPU)
    participant PG as ContactSurface
    participant Src as SurfaceTouchSource
    participant Hub as Channel hub
    participant Map as Gesture Map
    participant GV as Gesture Voices
    participant Syn as Wavetable instrument

    GPU-->>PG: snapshot: the touch record of a slot changed
    PG->>Src: TouchBegan (with the strike's time)
    Src->>Hub: begin a surfaceTouch stream, at strike time + delay
    Hub->>Map: the stream began
    Map->>Hub: begin a gesture (pitch copied; energy, hardness, brightness)
    Hub->>GV: the gesture began
    GV->>Syn: note on with its shape, at that sample frame
    GPU-->>PG: the sphere is clear
    PG->>Src: TouchEnded
    Src->>Hub: end, with partSpeed
    GV->>Syn: note off (a patch with no sustain has rung out by itself)
```

The path from the channel on is the Virtual Instrument's, as its
Phase 2 leaves it.

**The gesture map and the pitch (D20).** Today `GestureMap` takes its
pitch from an interaction endpoint (§4.3), and a touch of a membrane
has none. Virtual Instrument Phase 2 changes that at its M4: the map
copies the `pitch` of its input channel. This phase waits for it and
does not make the change itself (owner). Two things it needs of that
plan, written in the note at its top:

1. the map copies `pitch` from **any** input whose schema has a float
   field of that name, not only from the three pitched schemas of the
   channels core: `surfaceTouch` is the bridge's schema;
2. a `PitchSet` can be made and read from a scene's assembly (the
   adapter of §5.6), from a tuning and a scale of its library.

If M4 is built with the first point missing, stop and tell the owner;
do not edit the instrument. Until Phase 2 is built, everything up to
the channel (stages A to E) can be built and tested, and a scene can be
heard only at the gesture map's one default pitch.

**The mapping** (`Phase9/Mappings/SurfaceTouch.asset`, a
`GestureMapping` written for `surfaceTouch` by the builder). The
ranges are tuned at M11 against the scenes' spheres; the shape is
fixed here.

| Gesture field | Combine | Terms |
| --- | --- | --- |
| `pitch` | | Copied from the stream |
| `energy` | Largest | `momentum`, logarithmic, across what the scene's spheres give |
| `hardness` | Mean | `softness` inverted; `incidence`; `radius` inverted across the scene's radii |
| `brightness` | Sum | `radius` inverted, on a line; `grazeSpeed` |
| `pressure` | Largest | `depth` |
| `motion` | Largest | `slideSpeed` |
| `damping` | Mean | `softness`; `depth` |
| `position` | Largest | `place.x`, and `place.z` (or the axis the scene lies in) |
| `lift` | Largest | `partSpeed` |
| `twist` | | None: a sphere does not turn. Neutral |

So a heavy, fast sphere is loud; a small hard one that lands square is
abrupt and bright; a large soft one is dull and slow to speak; a
glancing touch has more edge; where it lands pans it.

**The patches (D21).** Three, each an adapted copy of a factory
percussion patch of the wavetable instrument (candidates: *Metal Hit*,
*Wood Knock*, *Deep Tom*, *Noise Snap*; the choice is M11's), stored
in `Phase9/Patches`, with no sustain on the amplitude envelope, so a
note rings out whatever the stream does, and a ring of 0.4 s or less,
so that a swarm does not smear and eight voices are enough. Their
responses (`GestureResponse`) are written by the builder from rows in
code, following the tendencies of Virtual Instrument
[Design](../../VirtualInstrument/Design.md) §7: `energy` to velocity,
level and decay; `hardness` to the attack; `brightness` to the cutoff
and the wavetable position; `damping` to the decay; `position` to the
pan; `lift` to the decay.

**The limits agree.** Each scene's gesture channel has at most eight
streams and steals the oldest, as the instrument has eight voices. A
scene with many strikes raises the source's smallest impulse until the
notes can be told apart.

### 5.8 Tests and budgets

Tests may read back and may wait; the code under test may not (rule 3).

| Subject | Test |
| --- | --- |
| The bench | The measures of §5.1 on known fields: a constant has roughness 0, a checkerboard near 1, a smooth bump a known value. The baseline of M1 as recorded figures; after M5, the target as assertions (roughness within twice the fine mesh's; clipped share zero) |
| Welding | No two vertices of a generated surface share a position, on the icosphere and the seven parametric surfaces (the Möbius strip's join excepted, and described) |
| Remedies | Each one kept has its own: the footprint keeps a strike's totals at three resolutions; a bending term of 0 gives the solver's old bits; angle-weighted normals point outward and are unit on every generator; the dispatch counts |
| What exists | Rule 9: the tests and budgets of Phase 8 and before |
| The touch record | Against the test's own reading of the sphere state: at a strike the record holds the point, the speeds and the impulse of that strike; `sequence` rises by one per strike; the state follows the life cycle; `depth` is zero when clear; `partSpeed` is set at the step the sphere clears |
| Reading on and off | The same 600 steps with and without a listener give the same sphere, wave and touch buffers, bit for bit |
| The reader | One began and one ended for each bounce; a probe held gives began, changed, and ended only when it leaves; a touch inside one frame gives both; a second strike between snapshots is counted lost; a reset ends every open touch; the strike's time is its step's time to within a step |
| Nothing lost in the usual case | 240 steps of the swarm recorded 1, 2 and 4 to a frame: touches begun equal the strike counter of `ReadStatus` |
| Allocation | 0 bytes over 200 frames with the reader delivering touches to a listener, and with the source writing streams (`PerformanceProbe.SteadyAllocation`; `ChannelsProbe` for the hub) |
| Lifecycle | Every buffer and native array released; requests in flight at disposal are dropped without error; regeneration rebuilds the reader |
| Dependencies | Procgeo names no channels assembly; the bridge names procgeo and the channels core alone; `ChannelsDependencyTests` and `InstrumentDependencyTests` still pass |
| The schema | Registered at load and in the Editor; a hub row of `surfaceTouch` builds; its fields and modes are those of §5.6 |
| The source | On a manual hub clock with touches fed by the test: the fields of a stream are the touch's, in the world; its pitch is the pitch source's, or the default with none; the filter; the time-out; Aligned puts two touches a step apart at two times a step apart, whatever frames they arrive in, and a late one is sent at once and counted; Soonest sends at arrival; the rule changed while touches arrive acts from the next one; every problem is reported |
| The pitch source | Ascending and descending with strides 1, 2 and 3 on scales of 5 and 7 notes give the expected runs and go round; a stride with no common factor visits every note; the same seed gives the same random notes, and no note twice running when asked; by set and by place; a scale replaced while it plays; an empty scale; 0 bytes per touch |
| The scale adapter (scene tests, after Virtual Instrument Phase 2) | A pitch set and a range of steps give the note numbers its `Pitch(step)` gives, in order; a change of scale reaches the pitch source |
| The gesture map on `surfaceTouch` (scene tests, after Virtual Instrument Phase 2) | A stream's `pitch` is its gesture's and its note's |
| The whole path, offline | A take of `surfaceTouch` (built with `TakeBuilder`) through the mapping and each response, in `GestureHarness`: more momentum, a higher level; more hardness, a shorter onset; more brightness, a higher centroid, on each of the three patches |
| The scenes | §5.9 |

**Time budgets** (category `ProcGeoPerformance`, D24), on the icosphere
at frequencies 16 and 32:

- what each kept remedy adds to a frame (the footprint, the bending
  term, the normal pass, motion between steps);
- what the touch record and its request add to Phase 8's reference
  frame (frequency 16, 64 spheres), with a listener and without;
- the reference frame again, with everything.

**Not budgets, but measured and written down** (M13):

- the age of a touch at delivery, in frames and milliseconds, at 60 and
  at 120 frames a second, in the Editor and in the player if one was
  built;
- **the delay from a strike to its note**, in `04_ProbePad`: from the
  host's time of the strike's step to the engine frame of the note-on,
  for both time rules, over at least 50 strikes: the mean, the spread,
  and the spacing of the notes against the spacing of the strikes. The
  audio device's own latency is not in it;
- the cost of the bridge per stream, as Virtual Instrument measured its
  map.

### 5.9 Scenes

In `Assets/Scenes/ReactiveGeometry/Phase9`, built by
`Assets/Editor/ReactiveGeometryPhase9/ReactiveGeometryPhase9Builder.cs`
(no assembly definition, D22), listed in
`ReactiveGeometryDemoCatalogue`, each with an Edit Mode and a Play Mode
scene test. The scenes' scripts and the names and numbers the tests
read are in `Phase9/Demos` (`Sonosthesia.ReactiveGeometry.Demos.Touch`).

| Scene | Shows | Sound |
| --- | --- | --- |
| `01_ShadingBench` | Two membranes side by side under a low light, struck together in a loop by a strike from code: on the left as Phase 8 drew it (its settings, its material, the remedies off where they can be), on the right with the remedies. The same on a plane and a torus behind them | None |
| `02_SwarmChimes` | The swarm of Phase 8 on an icosphere, at the size R3 gives it. Each strike is a short metallic note; its pitch is drawn at *Random* from a pentatonic scale of the Virtual Instrument's library over two octaves (a key changes the rule to *By place*: how high on the sphere it lands), its loudness from the sphere's momentum, its colour from the sphere's size, its place in the stereo field from where it lands | Yes |
| `03_TouchPropertiesHeard` | The three membranes and the three kinds of sphere of Phase 8's `02_TouchProperties`. Each membrane has its own patch; each kind of sphere its own note (*By set*). The same sphere on three surfaces, three spheres on one surface, now by ear as well | Yes |
| `04_ProbePad` | A probe on a flat membrane. A script moves it in a steady beat over a row of points, so the timing can be judged; with the script off the probe follows the mouse. On the beat the pitch climbs the scale (*Ascending*, a stride of 2; a key reverses it to *Descending*, another changes the stride); with the mouse it comes from where along the membrane the probe lands (*By place*). A key switches the time rule between Aligned and Soonest, and an overlay shows the age of the last touch and the delay to its note | Yes |
| `05_DenseSwarm` | A point of the sweep's frontier with a fifth to spare: the largest swarm on the finest mesh this machine carries at 100 frames a second and 5 ms. Notes only for the strikes above an impulse, falling through a scale (*Descending*, a stride of 3) | Yes, sparse |
| `Sweep` | Not a demo: the scene the sweep's runner plays (§5.3). Not in the catalogue | None |

The four scenes of Phase 8 are built again by their own builder with
the remedies (D23). They gain no sound and no listener.

Scene tests, added to the two existing assemblies:

- **Edit Mode**: what the Phase 8 scenes check; and in a scene with
  sound, that the source and its pitch source have no problem, its channel and the gesture
  channel exist with the limits of §5.7, the gesture map's mapping has
  no problem against `surfaceTouch`, each response's patch is found,
  and the scene has no collider and no rigidbody.
- **Play Mode**: what the Phase 8 scenes check; and after the scene's
  seconds: touches begun are at least the strikes less those lost;
  streams begun equal touches begun less those filtered; note-ons were
  sent, each at a pitch of the scene's list; nothing was lost in
  `04_ProbePad` and each of its touches gave one note; nothing above a
  plain message is logged. `04_ProbePad`'s case also writes the delays
  to `Unity/Temp/ReactiveGeometryScenes`.

## 6. Milestones

Each milestone ends with its tests run and its **Docs** line done, and
with an entry in §9.

### Stage A: ground, the diagnosis and a spike

**M0. Baseline.**
- Start the windowed Editor (or share the running one). Run the
  assemblies of §4.2 and record counts.
- Check every statement of §4.3 against the code and correct §5 where
  one is wrong. Count the writable buffers of Resolve.
- Capture the four Phase 8 scenes at fixed steps (`p9_before_*`).
- **Docs**: §9 baseline.

**M1. The diagnosis of the shading.** Time box: one working session.
- In the test assembly: the bench, the measures and their own tests
  (§5.8, first row), the welding test, and the twelve experiments of
  §5.1.
- Output: the baseline of each measure on each surface; a table with a
  row per candidate (what was measured, what changed when it was taken
  away, its share, kept or ruled out); the order of the remedies; the
  factor of the target, corrected if needed.
- No runtime code changes in this milestone.
- **Docs**: §9, the table and the order.

**M2. Spike S1: reading a small buffer back.** (checkpoint, D25) Time
box: one working session.
- In the test assembly and one throwaway Play Mode test: a structured
  buffer of 256 × 80 bytes written by a kernel each frame with the
  frame's number, requested into a ring of four native arrays.
- Criteria: (a) it works on Metal for a compute buffer; (b) 0 bytes
  allocated per frame in steady state; (c) snapshots arrive in the
  order asked; (d) the age at arrival is three frames or fewer for 99
  in 100, at 60 and at 120 frames a second, in the Editor; (e) it adds
  0.05 ms or less to a frame; (f) where in the frame the callback
  runs, against the hub's step.
- Fall-backs: the plain `Request` and its own data; a request every
  second frame; fewer bytes (the fields of the strike only).
- If a criterion fails with every fall-back: D15.
- **Docs**: §9, the figures, the delay D19 will use, and the hand-over
  note.

### Stage B: the capacity sweep

**M3. The sweep.**
- The geometry pass (`ContactCapacityTests`, category
  `ProcGeoCapacity`), the scene `Sweep` and its runner, the command,
  the report. Run on three points by hand first and compare with
  Design §13.5.
- **Docs**: Design §13 (how the sweep measures, begun), §15;
  `Unity/AGENTS.md` (the command and the category).

**M4. The frontier.**
- Run the sweep, three times. The empty-scene check. The player, in
  its time box (D7). The caps (D10): if one breaks first, raise the
  sphere capacity, in its time box, and run again.
- **Docs**: Design §13 (a new subsection: the table, which budget
  broke first at each size, the conditions; what the two product costs
  showed); Backlog ("A broad phase", corrected by the figures).

### Stage C: smooth ripples

**M5. The remedies.**
- §5.2, in the order M1 gave, each with its tests, each measured on
  the bench, kept or taken back. Stop at the target.
- Rule 9 after each change to a kernel.
- **Docs**: Design §6.1 or §6.3 (what changed in the solver and the
  wave, and why), §12 (normals, the material, the camera), §16 (a
  decision entry: where the jagged ripples came from, with the shares);
  the Control Signals Manual §7 if a parameter was added.

**M6. The scenes, again.** (checkpoint, D25)
- The Phase 8 builder with the remedies and the sizes of R3; the four
  scenes built, tested, captured (`p9_after_*`); the catalogue's
  counts. The scene `01_ShadingBench`, with the Phase 9 builder and
  the demos assembly begun.
- **Docs**: Demos §10 (the Phase 8 scenes as they are now, "Last
  checked"), a new Phase 9 section begun; the hand-over note, with the
  before and after figures and where the captures are.

### Stage D: touches on the CPU

**M7. The touch record and the reader.**
- The record in Resolve; `ContactTouch`, `IContactTouchListener`,
  `ContactTouchReader`; the time table; reset and disposal.
- Tests: the touch record, reading on and off, the reader, nothing
  lost, lifecycle.
- **Docs**: Design §6.4 (the touch record), a new subsection for
  touches read back; §11 (what runs where); §16 (a decision entry: one
  reading, asynchronous, and why).

**M8. Touches for authors.**
- `ContactSurface`: listeners, counters in the Inspector, world space.
- Tests: allocation; the counters; a listener added and removed while
  playing; the dependency test widened.
- **Docs**: Design §1 (principle 1, reworded: nothing is read back per
  frame but the touches, when asked), §6.4, §13 (structural budgets).

### Stage E: the bridge

**M9. The package, the schema and the source.**
- The package and its assemblies; `manifest.json`; the schema and its
  registration; `SurfaceTouchSource` with its filters, its default
  pitch and the two time rules with their switch; its Inspector.
- Tests: dependencies, the schema, the source, allocation.
  `Sonosthesia.Channels.Tests.EditMode` again.
- **Docs**: Design §2 (packages and assemblies, with the diagram of
  §5.6), a new subsection for the bridge and the schema's table;
  `Unity/AGENTS.md` (layout rows, test assemblies); the repository's
  `AGENTS.md` (the folder table names the package).

**M10. The pitch source.**
- `SurfaceTouchPitch` with its five rules, strides and seed; the touch
  source asking it; its Inspector, which shows the scale as note names
  and the note last given.
- Tests: the pitch source; allocation.
- **Docs**: Design, the bridge's subsection: the pitch source and its
  rules.

### Stage F: scenes that sound

**M11. Patches, mapping and three scenes.** (checkpoint, D25; gate,
D20)
- **Needs Virtual Instrument Phase 2 built to its M4** (pitch sets, the
  library, the gesture map copying `pitch`). Read its hand-over note.
  If it is not built when the work reaches here, write the hand-over
  note of this phase, say what is ready (stages A to E), and stop: the
  plan stays at the section root until that phase is there. Do not
  edit the instrument.
- The adapter `TouchScaleFromPitchSet` and its test.
- The three patches and responses, the mapping, the whole path offline
  (§5.8); `02_SwarmChimes`, `03_TouchPropertiesHeard`, `04_ProbePad`
  with their scripts, catalogue rows and tests. Play each one, listen
  through the engine's meter and the recorded events, and tune until
  the differences of §5.7 can be measured in the notes; the log gives
  the final values.
- **Docs**: Demos (the Phase 9 section, the table of scenes, "Last
  checked"); `Unity/AGENTS.md`; the hand-over note, which says what to
  listen for.

**M12. The dense swarm, and the sweep again.**
- The sweep with the remedies and the reading in; `05_DenseSwarm` at a
  point inside the new frontier, with its test.
- **Docs**: Design §13 (the second table beside the first); Demos.

### Stage G: measures and close

**M13. Measurements and budgets.**
- The time budgets and the measurements of §5.8, three runs each.
- **Docs**: Design §13 (the tables), and the section on touches (the
  delay, stated as Virtual Instrument states its own).

**M14. Close.**
- Full runs: `ProcGeo` Edit Mode and Play Mode, the performance and
  capacity categories, the two bridges' tests, both Reactive Geometry
  scene assemblies; the instrument's and Virtual Instrument's, which the
  scenes use. Counts in §9 and in `Unity/AGENTS.md`.
- The documents as repository rule 3 says: this plan to `Done/`;
  Design, Demos, Backlog (item 17 leaves; what is left, with source
  "P9"; the plan's row leaves P1; whether the scale adapter belongs in a
  package is added to the decisions), Overview
  (the phase table, "How solid it is", the direction, principle 1 and
  the scope, which say today that no code on the CPU hears a touch).

## 7. Checks only the owner can make

| # | Check | When | What to look for |
| --- | --- | --- | --- |
| 1 | Say that Virtual Instrument Phase 2 may start | Before M11 | The decisions of this plan are confirmed (§2). Its stage F waits for that phase's M2 to M4 (D20), and that phase waits for the owner's word and has checkpoints of its own |
| 2 | Read the diagnosis and the spike | After M2 | Whether the shares of the candidates match what the eye sees; whether the age of a touch at delivery is acceptable before anything is built on it |
| 3 | Read the frontier | After M4 | Whether the sizes reached are the sizes wanted, and whether a cap that broke first should be lifted by more work (a broad phase) |
| 4 | **Look** at the ripples | After M6 | `01_ShadingBench`, left against right, and the four Phase 8 scenes: are the ripples smooth in their lighting and in their colour. The measures say the fields are smooth; only the eye says the fault is gone. Also: whether MSAA may be turned on in the shared pipeline asset |
| 5 | **Listen** to the three scenes | After M11 | Whether a touch sounds like that touch: heavy against light, hard against soft, small against large. In `04_ProbePad`: whether the notes sit on the beat, which time rule is right (the switch of D19), and how the pitch rules and strides sound. Whether the delay from the strike seen to the note heard is acceptable; if not, a touch known before it happens is the next step (§5.4) |
| 6 | The cost of reading | After M13 | Whether what the reading and the bridge add suits the target hardware; nothing is measured on a headset |

## 8. Working method and hand-over

- Work milestone by milestone, in order. Within a milestone, run the
  tests it names before writing its log entry.
- Use the running Editor; check `unity status` before launching one.
- At the checkpoints (D25: after M2, M6 and M11) write hand-over notes
  in §9: what is built, what is measured, what is open, what the owner
  should look at or listen to. Then go on, unless D15 says to stop.
  Stage F waits for Virtual Instrument Phase 2 (D20, M11). Nothing in
  this phase edits the instrument package.
- A remedy is one change, measured, kept or taken back. Do not stack
  two before measuring.
- When something in this plan turns out wrong, correct the plan where
  it is wrong, and say so in the log.
- Keep `Docs/ReactiveGeometry` to its structure: this plan is the only
  extra document in the section while the phase runs.
- Commit only when the owner asks (rule 15).

## 9. Implementation log

**Summary (finished 2026-12-20).** Built as planned, M0 to M14, in one
day, on the Mac (Apple M3 Pro, Metal), with the decisions of §2 as the
owner confirmed them. Both gates opened: the spike passed (D15) and
Virtual Instrument Phase 2 was finished before stage F (D20). What
exists:

- **Smooth ripples** (M1, M5, M6): a bench that measured the fault
  first (each strike entering at one vertex or triangle was most of
  it, then the mesh's resolution, and emission clipping for colour);
  two settings of the wave, `footprintRings` and `bending` (0 gives
  Phase 8's bits; the scenes have 4 and 1), a fault of the glow's floor
  fixed, a soft knee in the glow graph, SMAA and a neutral tone mapper
  on each contact scene's camera and volume, both faces on open
  surfaces. `PC_RPAsset` is unchanged (D4). R3, R5 and R7 were not
  kept. Design §16.14.
- **The capacity sweep** (M3, M4, M12): `ContactCapacitySweep`, a
  geometry pass (category `ProcGeoCapacity`) and a frame-rate pass
  (`Sweep.unity`, also built as a player). The sphere cap rose from 256
  to 1,024 (D10). With the remedies and the touches read, 5 ms of
  geometry is reached at 896 spheres on 40,500 triangles, 584 on
  81,920 and 424 on 128,000; the frame rate never fell under 100 frames
  a second. Design §13.6.
- **Touches on the CPU** (M2, M7, M8): a touch record per slot, read
  back asynchronously once a frame that steps and only while a
  listener is registered (`ContactSurface.AddTouchListener`,
  `ContactTouch`, `ContactTouchReader`); a touch arrives two frames
  after its step. The groups of a surface's sets and probes now follow
  the hierarchy's order. Design §6.5, §16.15.
- **The bridge** `com.sonosthesia.procgeo.channels` (M9, M10): the
  `surfaceTouch` schema (29 floats), `SurfaceTouchSource` (*Aligned* or
  *Soonest*, D19) and `SurfaceTouchPitch` (the owner's three rules and
  two more, D18), on procgeo and the channels core only. Design §6.6.
- **Five scenes** in `Phase9` (M6, M11, M12): the shading bench, and
  four that play a note per touch through Virtual Instrument's gesture
  map and three patches of their own, each with an overlay and keys;
  the scale adapter from a pitch set in the scenes' assembly. Demos
  §11.
- **Budgets and measurements** (M13): each kept remedy alone, the
  reference frame with the touch record (0.123 ms), with a listener
  (0.277) and with everything (0.313); the bridge about 0.5 µs a stream
  a frame; from a strike to its note about 60 ms at 60 frames a second
  (*Soonest*) and 77 (*Aligned*). Design §13.5, §6.6.

Changed from the plan, each said where it happened: the remedies the
plan counted on for normals and motion (R5, R7) were not kept, so they
have no budget (M6, M13); the reader's `Age` runs to the delivery and
a touch gained `StateAge` (M9); a surface's groups follow the
hierarchy (M11); in Edit Mode a test must wait for a snapshot
(`WaitAllRequests`), so the listener's cost is a bound (M12, M13). The
hand-over notes are §9.3, §9.8 and §9.14. What is left for the owner
is in the Backlog's §1 (checks 4, 5 and 6) and §2.

### 9.0 M0: baseline (2026-12-20)

Started at the owner's request. The windowed Editor on the Mac was
running (Apple M3 Pro, Metal, Unity 6000.7.0f1) and was shared; every
command went through the Unity CLI.

**Test counts at the start**, all as §4.2 expects (Virtual
Instrument's are those of its Phase 2 close):

| Assembly | Result |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 319: 318 passed, `Simulation_RemainsAtRestWithoutImpulse` failing on Metal by a hair, as before |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 23: 20 passed, 2 skipped (no demo track), `Phase6/01_BranchGraphs` failing on Metal (6943 vertices for 6944), as before |
| `Sonosthesia.Channels.Tests.EditMode` | 174 passed |
| `Sonosthesia.Instrument.Tests.EditMode` | 45 passed |
| `Sonosthesia.VirtualInstrument.SceneTests` | 43 passed; no material was rewritten |

**§4.3 against the code.** Every statement holds, with these notes:

- Virtual Instrument Phase 2 is finished (its §9), not "written and
  not started": the gesture map copies `pitch` from any input schema
  with a float field of that name (`GestureMap.Configure`), and
  `Sonosthesia.Instrument.Pitch` holds `Tuning`, `Scale` and
  `PitchSet`. The two needs written at the top of its plan are met.
  **The gate of D20 is open**; stage F does not wait.
- A strike **from code** (`SurfaceWaveStage.Strike`) enters at one
  vertex with weight 1, not three: the bench (M1) strikes that way, as
  §5.1 says, and writes records straight into the strike buffer for
  its experiments.
- The two clamps and the knee are as said. The knee is a smoothstep
  from half the inward limit (0.125 at the nominal preset) to the
  limit (0.25).
- **Resolve writes four buffers** (`_States`, `_Minimum`,
  `_ContactStatus`, `_Strikes`); the touch record makes five, under the
  limit of eight (Design §11).
- The membranes' material and camera are as said: no anti-aliasing,
  no post-processing, emission = vertex colour × 3 (4 on *Lasting*).

**Captures.** `ShadingCaptureTests` (explicit, category
`ProcGeoShading`, in `Sonosthesia.ReactiveGeometry.PlayModeTests`)
plays each contact scene at a fixed 60 frames a second
(`Time.captureFramerate`, so one step a frame and the same frames every
run), renders its camera at frames 60, 120 and 180 into
`Unity/Temp/ReactiveGeometryScenes/p9_before_<scene>_<frame>.png`, and
writes the clipped share of every membrane (below) to
`p9_before_clipped.txt`. The label comes from
`Temp/ReactiveGeometryScenes/capture_label.txt` (`before` without it).
In `02_TouchProperties` at frame 120 the fault is plain: the orange
sphere's glow is yellow-white where it clips, dark notches sit at the
centre of each strike, and the rings step from vertex to vertex.

### 9.1 M1: the diagnosis of the shading (2026-12-20)

**What was built** (no runtime code changed):
`ShadingBench` and `ShadingMeasures` (`Tests/EditMode/ShadingBench.cs`)
and `ShadingBenchTests`: the measures on known fields (a constant 0, a
checkerboard over 0.5, a smooth bump under 0.1 and halving at twice
the resolution), the nested geodesic spheres (every vertex of
frequency 16 within 1e-4 of one of frequency 64, so the resolution
error is read at shared vertices), the welding test on the icosphere
and the seven parametric surfaces, and the explicit
`Diagnosis_WritesTheShareOfEachCandidate` (category `ProcGeoShading`,
about two minutes), whose tables are in
`Unity/Temp/ProcGeoShading/diagnosis.md`.

**The bench.** The solver and the wave on one surface, struck from code
at the vertex nearest a fixed direction by the totals contact would
write (`WriteStrike`) for the scenes' smallest, middle and largest
spheres (radius 0.045 hard, 0.075 half soft, 0.11 soft; mass 1 at
2 m/s), the wave as the Phase 8 scenes have it (defaults, two
sub-steps, force gain 60) and the surface defaults. Readings 5, 15, 30
and 60 steps after the strike. On the icosphere (16, 32, 64), the plane
(32, 64, 128) and the torus (72 × 24, 144 × 48, 288 × 96).

**Two corrections to the method of §5.1, made before any remedy:**

1. **The finest mesh runs the wave at four sub-steps.** At two, the
   finest meshes lowered the wave's speed at almost every vertex
   (2.5 million vertex-steps on the icosphere of frequency 64): it was
   not the same wave, and no reference. At four, 720.
2. **The share is measured against the target, on the scene's mesh.**
   A first reading compared each experiment's ratio to the finest
   mesh with the baseline's: a remedy that smooths the fine mesh too
   then looks harmful. The share is now the part of the distance to
   the target (R(scene) − 2 R(finest), D3) that an experiment takes
   away on the scene's mesh. Mean over steps 15 and 30 and the three
   spheres.

**The baseline roughness** (scene's mesh against the finest, D3 target
is twice the finest):

| Surface | d (displacement) | g (glow channel) | n (normal) |
| --- | --- | --- | --- |
| Icosphere 16 | 0.322 (finest 0.059) | 0.550 (0.174) | 0.373 (0.144) |
| Plane 32 | 0.281 (0.052) | 0.517 (0.175) | 0.328 (0.134) |
| Torus 72 × 24 | 0.576 (0.123) | 0.661 (0.301) | 0.578 (0.216) |

**The candidates.** A share over 100 % meets the target alone; a
negative share made the field rougher.

| # | Measured | Share (icosphere 16 / plane 32 / torus) | Verdict |
| --- | --- | --- | --- |
| C1 | Resolution error of the glow against the finest mesh 0.06 to 0.39 of its peak; R(g) at frequency 16 is 1.6 to 9.6 times the finest's. What is left of d once the rest is removed | d: 89 / 93 / 77 % | **Kept**, second: R3 |
| C2 | The same totals spread over the vertices within the footprint (at least two mean edges, walked on the graph) | d 75 / 74 / 69 %; g 143 / 163 / 497 %; n 124 / 167 / 112 % | **Kept, largest**: R2 |
| C3 | A tenth of the force: no knee, no clamp | d −63 / −57 / −26 %; n −156 / −194 / −38 % | **Ruled out as roughness**: the limits flatten a dent, which the normalised measure reads as smoother. At full force the knee engages in every strike of the bench (up to 14 vertices past 0.125), so the pits are flat-bottomed: a matter of shape, left to the owner's eye (§7 check 4) |
| C4 | R(d) / R(u) with no limit reached | 1.2 to 2.5 at step 15 on the scenes' meshes (the solver's surface is rougher than the wave that pushes it at the strike's peak), under 1 by step 30 | **Kept**, smaller: R4 (bending) |
| C5 | Angle-weighted normals from the same positions | 1 / −22 / −28 % | **Ruled out**: angle weights are no smoother here. R5 not needed |
| C6 | Lit vertices whose emission clips (any channel over 1) | Bench: 0 to 62 % for the middle and large spheres at steps 15 and 30. Scenes (`p9_before_clipped.txt`): swarm 0.4 to 18 %, touch properties 13 to 39 %, peak emission up to 25 | **Kept for colour**: flat patches and a hue shift to yellow-white (the captures). R6 |
| C7 | The raw glow layer against max(0, ·) | g −152 / −175 / −197 % | **Ruled out**: the raw layer, with its negative ring, is rougher; the clip at zero removes it. No crease is measured |
| C8 | Read in the kernel: the glow's floor uses the deformation layer's speed (2 edges / 1.2 m/s instead of / 0.6 m/s). The experiment (the deformation at the glow's speed) also changes d and n | g −14 / +26 / −95 % (confounded) | **A fault**: fixed where it is (R1, D4), whatever its share |
| C9 | Slot weights clamped: none on the icosphere and plane, 1,720 on the torus 72 × 24; speeds lowered: none on the scenes' meshes. The glow's fourfold anisotropy at step 15: plane 32 0.17 (a square front), plane 128 0.006 | Part of C1 | **Ruled out apart from C1**: the square fronts go with resolution |
| C10 | No anti-aliasing: shading is smooth across faces, so it shows only on silhouettes | Not on faces | **Small**: R6 sets anti-aliasing per scene's camera |
| C11 | At 120 Hz half the frames repeat the last step's mesh (arithmetic; the captures run at 60 and cannot show it) | Not measured | **Deferred to the owner's eye** (§7 check 4): R7 only if it is seen |
| C12 | Möbius strip 96 × 12: 25 neighbour pairs whose rest normals point apart (the join); back faces not drawn | Open surfaces only | **Kept**, cheap: R8 |

The welding test confirms the owner's third candidate is not one:
no two vertices of any generated surface share a position, and no
neighbours' normals point apart except at the Möbius join.

**The order of the remedies**: R2 (footprint), R6 (the colour), R1
(the glow's floor, a fault), R4 (bending), R3 (mesh sizes, after the
sweep), R8 (both faces). Not needed: R5; R7 waits for the owner's eye.
**The target's factor stays 2.**


### 9.2 M2: spike S1, reading a small buffer back (2026-12-20)

`TouchReadbackSpike` (explicit, category `ProcGeoSpike`, in
`Sonosthesia.ProcGeo.Tests.PlayMode`, kernel `Spikes/TouchReadbackSpike.compute`)
and `TouchReadbackAllocationSpike` (explicit, Edit Mode), kept as a
record. A buffer of 256 × 80 bytes written by a kernel each frame with
the frame's number, requested each frame; 10 s measured after 1 s of
warm-up, `Application.targetFrameRate` set and vertical sync off, the
Editor focused. Reports in `Unity/Temp/ProcGeoSpikes/S1_*.txt`.

| Criterion | Into a ring of four native arrays | Plain request (fall-back) |
| --- | --- | --- |
| (a) works on Metal, compute buffer | Yes: 600 of 600 at 60 fps (58.9 measured), 1,200 of 1,200 at 120 (115.8); no error, no wrong data | The same |
| (b) bytes per frame | **0** over 200 requests and their callbacks (Edit Mode, `PerformanceProbe.SteadyAllocation`). In Play Mode the Editor allocates about 10 KB in every frame by itself (control without requests: 10.2 to 10.7 KB a frame), which hides any figure: (b) is read in Edit Mode | Not measured apart |
| (c) order | In the order asked, every time | The same |
| (d) age at arrival | **2 frames** at the median, the 99th percentile and the worst, at 60 and at 120 fps. In real time: 33.4 ms median, 35.1 ms p99 at 60; 17.0 ms median, 18.3 ms p99 at 120 | The same (one 25 ms outlier at 120) |
| (e) CPU cost of a request | 0.013 ms median, 0.025 ms p99 at 60; 0.009 ms and 0.031 ms at 120: **under 0.05 ms** | 0.006 to 0.009 ms median |
| (f) where the callback runs | **At the start of the frame, before any `Update`**: after the last `LateUpdate` of the frame before, so before the hub's step (at 900) of the frame it arrives in | The same |

**No fall-back is needed; the gate of D15 is passed.** The reader
requests into a ring of four arrays.

**The delay of D19's Aligned rule.** A touch arrives two frames after
the frame whose steps struck. Its time is the host's time of the
strike's step; the frame that steps may carry a remainder of up to one
step after it, so its age on the host's clock is two frame times plus
that remainder. The 99th percentile in real time is 35.1 ms at 60 fps;
rounded up to a frame at 60 fps, **the default delay is 0.05 s** (three
frames at 60, six at 120). At a lower frame rate, or with several steps
in a frame, a touch can arrive after its aligned time: it is then sent
at once and counted late (§5.6). M13 measures how often.

### 9.3 Hand-over note after M2 (checkpoint, D25)

**Built:** the shading bench and its measures, the welding test, the
diagnosis (§9.1), the captures before any remedy
(`Unity/Temp/ReactiveGeometryScenes/p9_before_*.png`), and spike S1
(§9.2). No runtime code has changed.

**For the owner to read (§7 check 2):**

1. **Where the jagged ripples come from**, by the measures: mostly a
   strike that enters at one vertex (or the three of one triangle),
   a pulse narrower than the mesh can carry (C2, then C1); then the
   glow clipping each colour channel at 1 with no tone mapping (C6),
   which makes flat patches and turns orange to yellow-white; then a
   solver surface rougher than the wave that pushes it (C4). The
   normals (C5), the solver's limits (C3) and the cut at zero of the
   glow (C7) do not add roughness by the measure, and the vertices are
   welded. The limits do flatten the bottom of most dents: that is a
   shape, for the eye. The captures show the fault before any remedy.
2. **A touch reaches the CPU two frames after its strike**, on this Mac,
   at 60 and at 120 frames a second: about 33 ms at 60 and 17 ms at 120,
   before the sound engine's own delay. The Aligned rule waits 50 ms
   after a strike so that notes keep the spacing of their strikes; the
   Soonest rule plays each when it arrives.

**Open:** C11 (frames with no step at 120 Hz) is the owner's to see;
nothing measures it. The work goes on to stage B.

### 9.4 M3: the sweep (2026-12-20)

Built:

- `ContactCapacityTests` (package Edit Mode tests, explicit, category
  `ProcGeoCapacity`): one test per size, the host as Play Mode runs it
  with one fixed step, `PerformanceProbe.Updates` (240 frames, five
  runs, the median), the search of D8, one CSV line per point. It reads
  the step rate and the sub-steps from `settings.txt` in the folder and
  writes both in every line.
- The scene `Phase9/Sweep` (`ReactiveGeometryPhase9Builder`, which
  makes the Phase 8 builder's rig, membrane and materials `internal`
  and uses them) and `CapacitySweepRunner` in the new demos assembly
  `Sonosthesia.ReactiveGeometry.Demos.Touch` (procgeo only for now;
  D22's other references come with the scenes that sound).
- `ContactCapacitySweep` in `Sonosthesia.ReactiveGeometry.Editor`: the
  menu items *Run Capacity Sweep*, *Join Capacity Sweep* and *Build
  Capacity Sweep Player (macOS)*, and `Run(stepRate, subSteps,
  geometry, frameRate)`. It runs the category through the Test Runner
  API (a category filter selects the explicit tests), opens `Sweep`,
  enters Play Mode, and joins when the runner leaves it. The Editor
  assembly now refers to the test runner and to the new demos
  assembly, for the runner's constants: when that assembly gains the
  sound engine and the instrument (M11), so does the Editor assembly's
  load. Moving the constants would undo that; not done.

**Three points against Design §13.5.** The sweep times the whole frame;
Phase 8 timed what contact adds. At frequency 16 with 256 spheres
0.498 ms against 0.412 ms of contact, at 32 with 256 0.751 against
0.681, at 16 with 64 0.171 against the reference frame's 0.108 added:
the remainder, 0.07 to 0.09 ms, is the solver and the wave at two
sub-steps. They agree.

**Deviations.**

- **The frame-rate figures.** The plan's budget is the median frame.
  The Editor renders this scene at about 900 frames a second and the
  player at about 2,000, so 90 % or more of the frames take no step and
  the median frame says little about the step. The runner also
  records the mean frame (1000 / frames a second) and the median of
  the frames that step, each delta paired with the steps of the frame
  it measures (a frame's length arrives as the next frame's delta). The
  budget stays the median; the report shows all three.
- **The Game view** in the Editor is 1481 × 1125, not 1920 × 1080: it
  could not be set from a script without reflection into the Editor.
  The player runs at 1920 × 1080 and its figures are the ones that
  count.

The sphere cap of 256 broke first at every size on the first run (256
spheres on 128,000 triangles: 2.73 ms), so D10 applied (§9.5).

### 9.5 M4: the frontier (2026-12-20)

**The cap (D10).** `SurfaceWaveStage.MaximumContactStrikes` went from
256 to **1,024**; `ContactStage.MaximumCapacity` follows it, and with it
the sphere set's and the surface's sliders. The strike records are
36 KiB larger; the sphere, state and minimum buffers and the sphere
mesh were already sized by the capacity, and the mesh already had
32-bit indices; the code strikes start after the contact records
through `_CodeStrikeStart`. A capacity of 256 or less runs as before:
the regression run gives 328 passed, the one failure the known
`Simulation_RemainsAtRestWithoutImpulse` on Metal; ProcGeo Play Mode 10
passed; Reactive Geometry Play Mode 20 passed, 1 ignored (Phase 7, no
demo track). (The last two are M0's missing baselines too.) Well inside
its session.

**Three runs** of the whole sweep in the Editor (the first in two
halves, before and after the cap), kept in
`Unity/Temp/ProcGeoCapacity/run1` to `run3`, and **one run of the
player** (`player/`), a macOS build of `Sweep` alone, not a development
build, built in a few minutes (D7):

| Triangles | Spheres within 5 ms (runs 1, 2, 3) | Within 100 fps, Editor and player | First to break |
| ---: | --- | --- | --- |
| 5,120 | 1,024, 1,024, 1,024 | 1,024 | the sphere cap |
| 10,580 | 1,024, 1,024, 1,024 | 1,024 | the sphere cap |
| 20,480 | 1,024, 1,024, 1,024 (3.45 ms) | 1,024 | the sphere cap |
| 40,500 | 968, 968, 968 | 1,024 | 5 ms |
| 81,920 | 624, 624, 624 | 1,024 | 5 ms |
| 128,000 | 464, 464, 448 | 1,024 | 5 ms |

- **The empty-scene check** passed: about 1,000 frames a second in the
  Editor, 2,800 in the player. The Editor's figures are valid; the
  player's are lower in cost (a mean of 4.1 ms against 4.8 at the
  largest point).
- **The frame rate never broke**, even at 1,024 spheres on 128,000
  triangles (player: median 1.21 ms, mean 4.07, 95th percentile 13.9,
  all 60 steps a second taken). The geometry pass waits for the GPU;
  a rendered frame does not, and the step's work overlaps the frames
  after it.
- **The two product costs** (every triangle against every sphere,
  every vertex against every strike record) grow together on the
  icosphere and the frame cannot separate them: Design §13.6, and the
  Backlog's "A broad phase", which now starts from a profile per
  dispatch.
- The three Editor runs agree within 1 % at every fixed point.

**For R3 and `05_DenseSwarm`.** On this machine the frontier allows
every mesh size the scenes use. `05_DenseSwarm` takes a fifth to spare
from the frontier: on 64,002 vertices (frequency 80) about 360 spheres
(448 less a fifth), or on 40,962 vertices about 500. M12 runs the sweep
again with the remedies and the touch reading in.

**Docs:** Design §13.6 (new), §6.3 and §6.4 and §17 (the cap), §15
(the three explicit categories); Backlog ("A broad phase", the first
item's status); `Unity/AGENTS.md` (the sweep, its command, the player,
the categories, the Phase 9 folders).

**Seen, not this phase's:** once, after the scene `Sweep` was built, the
console held an `IndexOutOfRangeException` from the channels package
(`FollowOperation.EnsureSlots`, called from `GestureMap.OnEnable`). No
scene of this phase holds a `GestureMap` yet; it came from another use
of the shared Editor and did not come back. To watch for at M11.

### 9.6 M5: the remedies (2026-12-20)

Built in M1's order, each measured on the bench against the target
(twice the finest mesh's roughness, D3), with the hash of the wave's
bits at its defaults before and after each change to a kernel (rule 9;
`ShadingBenchTests.DefaultBits_WritesTheirHash`, explicit, category
`ProcGeoShading`, writes `Unity/Temp/ProcGeoShading/bits.txt`).

| Remedy | What was built | Bits at the defaults | Kept |
| --- | --- | --- | --- |
| R2 footprint | `SurfaceWaveSettings.footprintRings` (0 to 8, default 0): kernels `WaveInject`, `WaveSpread` (ping-pong, rate `0.5 / max(S_i, S_j)` × slot weight, so the area total is kept) and `WaveStepInjected`; `WaveStep` became `StepVertex(vertex, injected)` with the default kernel unchanged | Unchanged | Yes, 4 rings in the scenes |
| R6 colour | A soft knee in the *Contact Glow* graph (`_KneeStart`, `_KneeLimit`; the graph's defaults 1000 and 2000 leave the emission as it was; the materials 1 and 2.5); SMAA high and post-processing on each Phase 8 camera; a global volume with a neutral tone mapper (`Phase8/Materials/ContactVolume.asset`). Nothing in `PC_RPAsset` | Not the wave's | Yes |
| R1 the glow's floor (fault, C8) | `Inject` takes the floor per layer, from each layer's own speed | Changed, as expected: the icosphere's and the torus's small and middle strikes; the large soft one is above both floors and did not change | Yes (D4: a fault, fixed where it is) |
| R4 bending | `SurfaceWaveSettings.bending` (0 to 100, default 0): kernel `WaveBend`, once per step after the sub-steps, `min(bending, 1 / (dt² S_i)) · L(d) · weight · n_rest` added to the wave's force; the stage has a force buffer when the force gain or the bending is above 0 | Unchanged (against R1's hash) | Yes, 1 in the scenes |
| R3 mesh sizes | Not built | | Not needed by the target: Backlog |
| R5 normals | Not built: C5 measured angle weights no smoother | | Not needed |
| R7 motion between steps | Not built | | For the owner's eye (C11): Backlog |
| R8 both faces | `ShaderGraphWriter.RenderFace` (new, additive: sets `UniversalTarget.renderFace`), the graph *Contact Glow Both Faces* and the material `ContactMembraneBothFaces`, on the open surfaces of `03_ContactAcrossSurfaces` | Not the wave's | Yes |

**The search** (`ShadingBenchTests.Remedies_MeasureEachAgainstTheTarget`,
explicit, `Unity/Temp/ProcGeoShading/remedies.md`; R/T is the roughness
over the target, 1 or less meets it; error d the resolution error of
the displacement against the finest mesh, over its peak):

| Configuration | Icosphere 16: R/T d, g, n | Plane 32: R/T d, g, n | Torus 72 × 24: R/T d, g, n | error d (ico, plane, torus) |
| --- | --- | --- | --- | --- |
| Baseline (with R1) | 2.72, 1.65, 1.29 | 2.70, 1.36, 1.23 | 2.35, 1.22, 1.34 | 0.084, 0.083, 0.163 |
| R2 3 rings | 1.40, 0.61, 0.93 | 1.65, 0.75, 0.95 | 1.38, 0.64, 0.93 | 0.079, 0.077, 0.126 |
| R2 3, R4 0.3 | 1.17, 0.61, 0.77 | 1.33, 0.75, 0.77 | 1.25, 0.64, 0.86 | 0.084, 0.084, 0.125 |
| R2 4, R4 0.3 | 1.03, 0.50, 0.70 | 1.21, 0.61, 0.72 | 1.08, 0.53, 0.78 | 0.087, 0.086, 0.122 |
| **R2 4, R4 1 (chosen)** | **0.82, 0.50, 0.56** | **0.95, 0.61, 0.59** | **0.92, 0.53, 0.70** | 0.113, 0.120, 0.129 |
| R2 6, R4 0.3 | 0.84, 0.40, 0.58 | 1.03, 0.45, 0.63 | 0.85, 0.39, 0.67 | 0.091, 0.089, 0.122 |
| R2 6, R4 1 | 0.69, 0.40, 0.48 | 0.83, 0.45, 0.52 | 0.74, 0.39, 0.60 | 0.115, 0.119, 0.131 |
| R2 6, R4 3 | 0.49, 0.40, 0.35 | 0.56, 0.45, 0.37 | 0.57, 0.39, 0.49 | 0.142, 0.147, 0.141 |

Every configuration keeps the area totals of both layers at 1.000.
**Stopped at the target**: 4 rings and bending 1 is the least that
meets it on all three surfaces in all three fields; 6 rings would also
meet it with bending 0.3 but for the plane's displacement (1.03), and
costs two more dispatches a sub-step. The price is a wider, softer
pulse: the displacement's error against the finest mesh rises from
about 0.08 to 0.11 to 0.13 of its peak (the torus's falls, from 0.16):
the owner's eye says whether it is too soft (§7 check 4).

**Before R1 the R2 sweep** (1, 2, 3, 4 and 6 rings, bending 0) showed
rings alone meet the glow's and the normal's target from 3 rings but
not the displacement's at any count up to 6: hence R4.

**Tests** (in the regression run, `SurfaceWaveRemedyTests`, 7):
`TheGlowOfAShortStrikeEntersOverItsOwnTwoEdges` (R1),
`AFootprintKeepsTheTotals` at 1, 3 and 6 rings (the torus 72 × 24,
within 1e-4 %), `EachRingIsOneMoreDispatchPerSubStep` (0 rings and 2
sub-steps, 3 and 2, 2 and 4). No test pinned the old glow, so R1
changed none. `ShadingBenchTests`' variants gained the rings and the
bending, and its readings the layer totals.

**The cost** (`ContactPerformanceTests.RemediedWaveMeetsTimeBudget`,
explicit, category `ProcGeoPerformance`, new; what the wave adds at
two sub-steps, one run of five medians, budget in brackets):
frequency 16, 0.014 ms (0.028) without, 0.053 ms (0.11) with 4 rings
and bending 1; frequency 32, 0.019 (0.038) and 0.069 (0.14); frequency
64, 0.091 (0.19) and 0.268 (0.54). The four Phase 8 wave cases, now
through the same method, passed again.

**Regression** after R1, with the cap: ProcGeo Edit Mode 328 passed and
the known Metal failure; again at M6, 335 passed and the same failure.

**Docs:** Design §6.3 (the floor per layer, the footprint, bending, the
diagram), §12 (the material, the camera and volume, both faces,
normals), §13.5 (the cost), §15 (the shading tests), §16.14 (new: where
the ripples came from, the decision, the result). The Control Signals
Manual has nothing to add: `footprintRings` and `bending` are settings
of `SurfaceWave`, not controllable parameters.

**Deviations.** `ShaderGraphWriter` (in `Assets/Editor`, shared with
the model importer's builders) gained `RenderFace`, an addition that
changes no graph written before. The Phase 8 builder's `Rig`,
`Membrane`, `SurfaceMaterial` and `SphereMaterial` became `internal`,
for the Phase 9 builder. Two test types of M1 and M2 (`BenchStrike`,
`TouchReadbackSpike`) had static fields without
`[NoAutoStaticsCleanup]` and warned UAL0010 and UAL0013 against rule
3: fixed at M6.

### 9.7 M6: the scenes, again (2026-12-20)

**Built.** The Phase 8 builder with the remedies (D23): every membrane
has 4 footprint rings and a bending of 1, the materials the knee, each
scene's camera SMAA and post-processing and a volume with the neutral
tone mapper, the open surfaces of `03` both faces. The four scenes,
three graphs, six materials and the volume profile were built again.
R3 changed no mesh, so the catalogue's counts are unchanged.

`01_ShadingBench` (Demos §11), with the Phase 9 builder: three pairs of
surfaces (the icosphere of frequency 16, the torus 72 × 24, the plane
32 × 32, the bench's), each drawn as Phase 8 drew it on the left (no
rings, no bending, `Phase9/Materials/BenchPhase8Membrane.mat`, the knee
out of reach) and with the remedies on the right, struck together every
second by `ShadingBenchStriker` (demos assembly) at a vertex the builder
chose, going round the bench's three strikes. The anti-aliasing and the
tone mapper are the scene's, so both sides have them; R1 is in the wave,
so both sides have it. Its strike gain is half the default and its glow
four times the default's brightness, so the glow reads under the low
light; the surfaces move about 0.13 at most at either gain (the solver's
limit is 0.35). In the catalogue with a new action, `WaveStrikes`: the
Edit Mode test checks the striker, a wave and vertex per host, and no
contact or physics; the Play Mode test lets it play 3 s and checks that
every wave was struck, holds something and has no invalid value. The
two Reactive Geometry scene test assemblies refer to the demos assembly
from now on.

**The captures** (`ShadingCaptureTests`, explicit, `ProcGeoShading`;
`Unity/Temp/ReactiveGeometryScenes/p9_after_*.png` and
`p9_after_clipped.txt`, beside `p9_before_*`; the bench's own at frames
60, 120 and 180). The clipped vertices are now counted after the
material's knee:

| Scene | Lit pixels with a channel at 255, before → after | Mean luma of lit pixels | Largest share of lit vertices over 1 (after the knee), before → after |
| --- | --- | --- | --- |
| `01_SphereSwarm` | 7.06 % → 0 | 93 → 89 | 0.180 → 0.075 |
| `02_TouchProperties` | 10.53 % → 0 | 90 → 86 | Crisp 0.228 → 0.136, Heavy 0.389 → 0.308, Lasting 0.351 → 0.274 |
| `03_ContactAcrossSurfaces` | 0.92 % → 0 | 56 → 63 (the backs now drawn) | Torus 0.118 → 0.060 |
| `04_DrivenProbe` | 0.64 % → 0 | 56 → 54 | 0.014 → 0.013 |

Seen in them: the rings of `02` are round and smooth where they were
stepped along the edges, and the orange no longer turns yellow-white;
the inside of the cylinder and the back of the Möbius strip are drawn;
the swarm's icosphere no longer shows faceted patches. In the bench,
left against right, the left rings come out in steps and the bright
centres go flat white, the right ones are round and roll off. The
pictures look a little darker overall: the tone mapper compresses the
bright end.

**Tests.** `Sonosthesia.ReactiveGeometry.SceneTests`: 24, 21 passed, 2
ignored (Phase 7, no demo track), `Phase6/01_BranchGraphs` failing on
Metal as before (6943 vertices). `Sonosthesia.ReactiveGeometry.PlayModeTests`:
22, 21 passed, 1 ignored; the bench's case read 24 strikes from code and
every wave holding something. The captures: 5 passed. ProcGeo Edit Mode
335 passed and the known Metal failure; ProcGeo Play Mode 10 passed.

**Housekeeping.** The shared `PC_RPAsset` had one line changed in the
working tree, `m_PrefilterXRKeywords` from 1 to 0: URP's build
preprocessing writes it, and the M4 player build is the likely cause.
Put back to 1 (D4). `UniversalRenderPipelineGlobalSettings.asset`,
`GraphicsSettings.asset` and `MultiplayerManager.asset` are rewritten by
the Editor with fields of this Unity version, and the five Virtual
Instrument Phase 1 materials by that section's scene tests (`_Color`,
`Unity/AGENTS.md`): neither is this phase's, and both are left for the
owner to keep or put back with git.

**Docs:** Demos (status, the table, §10 the Phase 8 scenes as they are
now with "Last checked", the new §11 for Phase 9 and its bench, §14 the
tests; §11 to §14 became §12 to §15, and the references to them were
followed in Backlog and Design); Backlog (§1 check 4, the look of the
ripples; R3 and R7 under P3); `Unity/AGENTS.md` (the remedies, the bench,
the folders).

### 9.8 Hand-over note after M6 (checkpoint, D25)

**Built since M2:** the capacity sweep and its frontier (§9.4, §9.5:
the cap is now 1,024 spheres); the remedies of the jagged ripples
(§9.6); the Phase 8 scenes built again with them and the scene
`Phase9/01_ShadingBench` (§9.7).

**For the owner to look at (§7 check 4, Backlog §1 check 4):**

1. **Open `Phase9/01_ShadingBench` and play it.** Left is Phase 8's
   drawing, right the remedied one, struck alike every second. Then the
   four Phase 8 scenes. By the measures every field now meets the
   target (roughness at or under twice the finest mesh's), and no pixel
   clips in the captures (7 to 11 % did); only the eye says whether the
   ripples look smooth.
2. **What it cost in look:** a pulse a little wider and softer (its
   error against a mesh four times finer rose from about 0.08 to 0.12
   of its peak), and a picture a little darker at the bright end (the
   tone mapper). If the pulse is too soft, 3 rings and bending 0.3 are
   rougher but sharper (§9.6); if the meshes should be finer instead,
   that is R3 (Backlog P3).
3. **What it cost in time:** 0.04 ms a frame at frequency 16, 0.18 ms
   at 64.
4. **Still open for the eye:** the flat bottoms of deep dents (the
   solver's limits), the stutter at a display faster than the step
   (C11, R7), the Möbius strip's join, and whether MSAA may go into the
   shared pipeline asset.

The captures before and after are in
`Unity/Temp/ReactiveGeometryScenes` (`p9_before_*`, `p9_after_*`). The
work goes on to stage D (M7, the touch record and its reader).

### 9.9 M7: the touch record and its reader (2026-12-20)

**Built.**

- `Contact.compute`: `TouchRecord` (80 bytes, §5.3) per slot in a new
  buffer `_Touches`, written by `ContactResolve` at every pass and
  cleared by `ContactReset`; the rest positions bound to Resolve so the
  record holds the point struck on the rest shape. Resolve now has five
  writable buffers of the limit of 8. The strike's record for the wave
  is made by `MakeStrike` and written to `_Strikes` only when a wave is
  there, so the touch record has the impulse and the contact time with
  no wave too. Metal: one return per function, as before; no shader
  message.
- `ContactStage`: the buffer, its C# twin `TouchRecord`, `ReadTouches`
  (tests), `GroupOf(slot)`, and `TouchReader`. `RecordPublish` hands the
  frame to the reader; `RecordReset`, `SetSpheres` and `ClearSpheres`
  tell it of resets.
- `ContactTouchReader`, `ContactTouch`, `IContactTouchListener`,
  `ContactTouchEnd`, `ContactTouchState`, `ContactTouchCounters`
  (`Runtime/Contact`): the reading of §5.4, as written. One choice the
  plan left open: a listener that removes itself while it is told is
  marked and taken out after the delivery, so the list is never copied.
- Docs: Design §6.4 (the record), §6.5 (new: touches read back), §11,
  §16.15 (new: the decision), §17.

**Tests** (`ContactTouchTests`, 15, all passed): the record against the
sphere's state through a strike, a hold, a slide, a clearing and a
second strike; on and off bit for bit over 600 steps (sphere states,
touch records, wave and surface: 48 spheres, 300 frames of two steps);
one began and one ended per bounce; a held probe; a touch between two
snapshots (the ring filled by frames that are not waited for), two
strikes between snapshots counted lost, and an open touch replaced
unseen ending `Lost`; a reset (ended `Reset`, the two snapshots in
flight discarded, the sequence counted again from 1); the strike time
at 1, 2 and 3 steps a frame (within 1e-4 s of its step's end); nothing
lost in a swarm of 64 at 1, 2 and 4 steps a frame (began = the status's
strikes, nothing skipped); no listener, no request and no array; a
listener removing itself; disposal with three requests in flight (open
touch ended `Reset`, nothing after, every buffer released, no error).

One test was wrong at first: to make a touch end unseen, the ring has
to fill while the probe is still in; the first version filled it with
the probe out, so the end was seen. Fixed in the test.

**Regression.** `Sonosthesia.ProcGeo.Tests.EditMode`, after the kernel
and stage changes and before the tests: 335 passed, 1 failed
(`Simulation_RemainsAtRestWithoutImpulse`, the known Metal failure);
with the new tests, see M8.

### 9.10 M8: touches for authors (2026-12-20)

**Built.**

- `ContactSurface`: `AddTouchListener`, `RemoveTouchListener`,
  `TouchListenerCount`, `TouchCounters`, `TouchOwner(group)` and
  `TouchToWorld`. The surface keeps its listeners and registers them
  on each stage it makes, so they outlive a regeneration.
- `ContactStage.SetTouchGroups`: a touch's group was first the mesh
  group, but a probe with no material, or a set given no slot, has no
  mesh group, so a touch from such a probe named no owner or the wrong
  one. The surface now gives the stage a touch group per set or probe
  that holds slots, drawn or not. Without them the mesh groups stand in,
  so the stage's own tests are unchanged.
- The Inspector of *Contact Surface*: a line with the listeners and the
  counters (`ContactTouchCounters.ToString`, so that a test without
  the Editor assembly can read it).
- `ProcGeoDependencyTests` widened: no procgeo assembly, `.asmdef` or
  package manifest names Control Channels, the instrument, sound, MIDI
  or Link, as well as Control Signals.
- Docs: Design §1 (principle 1), §6.5 (the groups, for authors), §13
  (the rule, the touches' structural costs), §15.

**Tests** (`ContactSurfaceTouchTests`, 4, passed): a listener hears a
probe's touch on a host moved, turned and scaled by 2, with its owner
(the sets first, then the probes) and in world space; the counters
(none without a listener, six requests and six received for six
frames, one begun and one ended, none after the listener goes); a
listener kept through a regeneration (its open touch ended `Reset`,
heard on the new stage) and one added and removed between steps; and
0 bytes over 16 frames with a listener while touches begin and end,
every buffer released. `ProcGeoDependencyTests` 3 passed.

One test was wrong at first: a probe held over one place on the
icosphere struck once and never again. The wave dents the surface
where it is struck, and the probe, 0.02 in, no longer reached it. That
is the physics, not the reader. The test now strikes a new place each
cycle.

**Regression.** `Sonosthesia.ProcGeo.Tests.EditMode`: 355, 354 passed,
`Simulation_RemainsAtRestWithoutImpulse` failing as before (Metal).
Stage D is done; stage E (the bridge package) follows.

### 9.11 M9: the package, the schema and the source (2026-12-20)

**Built.**

- `Unity/Packages/com.sonosthesia.procgeo.channels` (2.0.0, in the
  manifest's `testables`): `Sonosthesia.ProcGeo.Channels` (on procgeo
  `Runtime`, `Runtime.URP` and the channels core), its Editor assembly
  and `Sonosthesia.ProcGeo.Channels.Tests.EditMode`.
- `SurfaceTouchSchema`: the 29 floats of §5.6, registered at start, in
  the Editor on load, and by every component of the package, as the
  MIDI bridge registers `note`.
- `SurfaceTouchSource`, as §5.6 has it, with three choices the plan
  left open:
  - **Placing a touch on the hub's clock.** The strike's time is on
    the simulation's clock, which is not the hub's. The reader's `Age`
    now runs to the delivery (it adds the game time from the frame
    that asked for the snapshot to the frame it arrived in), and
    `ContactTouch.StateAge` (new) gives the age of the state. The
    source places a strike at the hub's now less `Age`, and a change
    or end at its now less `StateAge`, plus the delay.
  - **A late begin** is placed at the start of the frame it is written
    in (the earliest a step of the hub can take it) and counted.
  - **End reasons.** A touch that clears or is lost ends `Released`
    (it ended, seen or not), a reset `Reset`. `Stolen` is left to the
    channel, whose word it is.
- Procgeo gained what the source needed: `ProceduralMeshRenderer.RestBounds`
  (the generated bounds, before the margin for motion; the mesh's own
  bounds were 35 % larger on the test's icosphere, and the first
  `place` read 0.74 at the top) and `ContactSurface.RestBounds`.
- The two Inspectors: the source's problem or counters; the pitch
  source's scale as note names and its last note.
- Docs: Design §2 (the assembly, its rule, the diagram of §5.6), §6.5
  (`Age`, `StateAge`), §6.6 (new: the bridge, the schema's table, the
  source); `Unity/AGENTS.md` (layout row, the test assembly, the
  procgeo rows); the repository's `AGENTS.md` (the folder table).

**Tests** (`SurfaceTouchSourceTests`, 12, passed): the two assemblies'
references and the package's manifest; the schema field by field (29
floats, no `source` or `actor`, the shared names); a probe's strike on
a host moved, turned and scaled by 2 as one stream: its point, normal,
radius, speeds, depth, place and colour in the world, the default
pitch, its begin at the strike plus 0.05 s, its end released;
Aligned keeping a 0.01 s spacing in one delivery, Soonest at once,
and a switch between them acting from the next touch; a late touch;
an end held to its begin; changes (one waiting per touch), the
smallest impulse, the longest life; a regeneration ending the stream
`Reset` and the source still listening; a channel of another schema
and no surface as problems; 0 bytes for 32 touches written frame after
frame, with a pitch source asked once per begin.

Three faults were in the tests, not the source. The rig's channel
listener copied values while allocation was measured; it now stops
recording. A begin due exactly three frames on falls an ulp short of
three steps of 1/60 s, so the test waits a frame more. And 0.1 s as a
float is 0.10000000149 s.

**Regression.** `Sonosthesia.Channels.Tests.EditMode` 174 passed (as
at the close of Control Channels Phase 7); nothing in a channels
package changed. `Sonosthesia.ProcGeo.Tests.EditMode` 355, 354 passed,
the known Metal failure.

### 9.12 M10: the pitch source (2026-12-20)

**Built.** `SurfaceTouchPitch`, the five rules of §5.6, as written: the
stride and start of Ascending and Descending, the seed and the choice
to forbid a repeat of Random (a repeat is moved on by a second draw,
so the notes stay the seed's), the axis of By place. `SetScale`, and
`Restart`. The touch source asks it at the delivery of each begin. The
default scale of a new component is C major, C4 to C5. Docs: Design
§6.6 (the pitch, the rules' table).

**Tests** (`SurfaceTouchPitchTests`, 13, passed): Ascending by 2 over
seven notes (thirds, every note, round); Descending from a start; Random
the same for a seed, every note in 200, another seed other notes, no
repeat in 500 when forbidden; By set going round and with no group;
By place at −1, 0 and 1; a scale replaced while playing keeping the
place, 0 bytes; an empty scale giving no pitch, a problem, and the
source's default pitch; the source asking at each begin; the note
names of the Inspector. With M9's: 25 passed.

Stage E is done. Stage F (the scenes that sound) follows; before it,
whether Virtual Instrument Phase 2 left the gesture map copying
`pitch` from any input with a float field of that name (plan §5.7,
D20).

### 9.13 M11: patches, mapping and three scenes (2026-12-20)

**The gate (D20).** Virtual Instrument Phase 2 was built and finished
on 2026-12-20. Both things this plan needs of it hold, checked before
any code: `GestureMap` copies `pitch` from any input whose schema has a
float field of that name (its `TryResolve` and the copy in its step
read the input schema, not a list of the core's pitched schemas), and
a `PitchSet` can be made and read from a scene's assembly
(`Sonosthesia.Instrument.Pitch` has no references; `PitchLibrary`,
in `Sonosthesia.Instrument.Layout`, gives a tuning and a scale by id,
and the built-in 12-EDO when no asset names it). The instrument was
not edited.

**Built.**
- The three patches in `Phase9/Patches` (D21): *Membrane Chime* from
  *Metal Hit* (ring 0.32 s, −12 dB), *Membrane Knock* from *Wood Knock*
  (0.22 s, −7 dB, cutoff 1,500 Hz), *Membrane Tom* from *Deep Tom*
  (0.3 s, −11 dB); no sustain. *Noise Snap* was not taken: three are
  enough for the three membranes of `03`.
- `TouchScenePatches` (in `Phase9/Demos`): the mapping of §5.7 and the
  rows of the responses, in code, so that the builder writes them and
  the tests read the same; the builder's *Write Responses And Mapping*
  copies them over the assets it wrote before, so their GUIDs and the
  scenes' references stay.
- `TouchScaleFromPitchSet`, the adapter of §5.6.
- The scenes `02_SwarmChimes`, `03_TouchPropertiesHeard`, `04_ProbePad`
  (`ReactiveGeometryPhase9SoundScenes.cs`, a part of the builder; the
  Phase 8 builder's `Set`, `Bouncer`, `Wave` and `Surface` became
  `internal` for it), `ProbePadBeat`, `TouchSceneOverlay` (the keys of
  §5.9 and the overlay), the catalogue's rows and the action
  `TouchNotes`.
- Tests: `TouchSceneTests` (Edit Mode, 15) and `TouchNotesProbe` in
  the Play Mode scene test (both described in Demos §14).

**Tuning, and what it found.**
1. **By set gave the wrong notes** (a fault in procgeo, fixed). In
   `03` the recorded gestures had the small hard sphere's note on the
   loudest, softest strikes. The surface listed its sets in the order
   they registered, the order of `OnEnable`, which a loaded scene does
   not keep. The surface now sorts its sets and probes into the
   hierarchy's order at each layout (`HierarchyOrder`), and a test
   reverses three sets after they registered
   (`ContactSurfaceTouchTests.SetsTakeTheirGroupsInTheOrderOfTheHierarchy`).
   Design §6.5. The Phase 8 scene tests pass with it.
2. **The geometric mean.** The instrument's `Mean` is geometric, so a
   sphere of softness 1 had a hardness of 0 whatever else. The
   inverted softness term now has a floor of 0.15; the three kinds of
   `03` give hardness 0.98, 0.72 and 0.36.
3. **The chime's onset.** With the attack row at 2.5 octaves the
   chime's soft and middle strikes had the same onset offline (its
   attack is 1 ms). At 4 octaves they differ: 1.3, 0.33 and 0 ms.
4. **The probe missed beats.** In `04` at first 2 or 3 strikes came
   from 8 beats: the row ran off the 1 m plane (±0.7), and a strike's
   dent (0.14 deep at Phase 8's wave force) was deeper than the probe
   pressed when the next point, 0.11 m away, was struck half a second
   later. Now the row is ±0.4, the wave's force a third of Phase 8's
   probe scene, the points struck in the order 0, 3, 6, 1, 4, 7, 2, 5,
   the probe held down for a quarter of the beat (a long Editor frame
   could carry it over the membrane without a step in contact) and
   pressing 0.08, the beat starting 1 s in. Every beat now strikes.

**The final values** are those of Design §6.6 (the mapping's table,
the responses' rows) and of `TouchScenes` (scales, roots, steps, the
pad's beat).

**Measured.** Offline (`GestureHarness`, each patch): momentum 0.3,
1.5, 8 gave about −29, −21 and −17 dB; from a large soft sphere landing
obliquely to a small hard one landing square, onsets of 1.3 to 5.3 ms,
0.33 and 0 ms; from large and square to small and glancing, centroids
from 3.3 to 5.9 kHz on the chime, 0.5 to 1.0 kHz on the knock, 0.7 to
2.5 kHz on the tom. Live (the Play Mode cases, about 4 s each): `02` 73
strikes, 73 touches, none lost, 72 notes over all eleven notes of its
scale; `03` 21 strikes per membrane, none lost, 61 notes, the kinds'
gestures as in item 2 above, energy 0.24, 0.59 and 0.77 from small to
large; `04` 7 beats, 7 strikes, one note each. Every touch was read
about 33 ms (two frames at 60 fps) after its strike, under the
*Aligned* delay of 50 ms, so no begin was late. The delays from strike
to note over 50 strikes, and the bridge's cost, are M13's.

**Tests.** `Sonosthesia.ReactiveGeometry.SceneTests` 42: 39 passed, 2
ignored (no demo track), `Phase6/01_BranchGraphs` failing on Metal as
before. `Sonosthesia.ReactiveGeometry.PlayModeTests` 25: 24 passed, 1
ignored. `Sonosthesia.ProcGeo.Tests.EditMode` 356: 355 passed, the
known Metal failure. `Sonosthesia.ProcGeo.Channels.Tests.EditMode` 25
passed. Run again because the scenes use their packages, none of which
changed: `Sonosthesia.Channels.Tests.EditMode` 174,
`Sonosthesia.Instrument.Tests.EditMode` 45 and
`Sonosthesia.VirtualInstrument.SceneTests` 43, all passed (the last
rewrote the `_Color` of the Virtual Instrument's Phase 1 materials, as
`Unity/AGENTS.md` warns; they were already modified in the working
tree before this phase).

**Docs.** Demos (status, table, where to start, §11's three scenes and
what they share, §14); Design §6.5 (the order of the groups), §6.6
(the adapter, from a touch to a note, the mapping's table, the
responses); `Unity/AGENTS.md` (the builder's and the scenes' rows, the
test counts).

### 9.14 Hand-over note after M11 (checkpoint, D25)

**Built since M6:** touches read back to the CPU (§9.9, §9.10), the
bridge `com.sonosthesia.procgeo.channels` with its schema, source and
pitch source (§9.11, §9.12), and the three scenes that play a note per
touch (§9.13).

**For the owner to listen to (§8 item 5, Backlog §1):** nobody has
heard these scenes; the tests read the gestures and the notes, not the
sound. Open each, enter Play Mode, and listen:

1. **`Phase9/03_TouchPropertiesHeard` first.** Each membrane its own
   patch (chime, tom, knock, left to right), each kind of sphere its own
   note (small E5, middle A4, large E4). Does a touch sound like that
   touch? The small hard sphere should be the sharpest and brightest
   and the quietest; the large soft heavy one the loudest and the
   dullest, with the softest onset. If the differences are too small
   or too large, the ranges are in `TouchScenePatches` (the mapping's
   ranges, the responses' rows), and *Write Responses And Mapping*
   writes them again.
2. **`Phase9/02_SwarmChimes`.** The swarm as chimes on a pentatonic
   scale over two octaves. Whether 32 spheres are too many notes (the
   source's *Smallest Impulse* thins them), and whether *By place*
   (**R**) is more interesting than *Random*.
3. **`Phase9/04_ProbePad`.** Whether the notes sit on the beat; which
   time rule is right (**T**: *Aligned*, each note 50 ms after its
   strike, or *Soonest*, about 33 ms after, unevenly); how the pitch
   rules and strides sound (**D**, **S**), and the mouse (**M**, the
   pitch by place). Whether the delay from a strike seen to its note
   heard is acceptable; if not, a touch known before it happens is the
   next step (§5.4).

**Decided by the agent and open to the owner:** the three patches and
the mapping's ranges (D21, §5.7, tuned to measurable differences, not
by ear); the surface's sets in the hierarchy's order (a change to
procgeo's behaviour, Design §6.5); the pad's beat (0.5 s, eight points
struck out of order) and its membrane's softer wave.

The work goes on to M12 (the sweep again with the remedies and the
reading in, and `05_DenseSwarm`).

### 9.15 M12: the dense swarm, and the sweep again (2026-12-20)

**The sweep's switches.** The geometry pass built its swarm with the
wave's defaults (no footprint, no bending: Phase 8's wave) and neither
pass had a listener. Both now read `remedies` and `reading` from
`settings.txt` (on by default; `ContactCapacitySweep.Run` writes them),
name them in each line's conditions and in the heading of
`frontier.md`; with `remedies` the wave has the scenes' 4 rings and
bending of 1, with `reading` a listener counts the touches.

**A fault in the first try.** All six geometry cases failed at once
(no touch read): in Edit Mode only `AsyncGPUReadback.WaitAllRequests`
delivers a snapshot, so the reader's ring of four filled in the first
frames and 1,316 of 1,320 requests were skipped. With a listener each
timed frame now first takes the snapshot of the frame before (one frame
in flight): a bound on the reading's cost; the frame-rate pass reads as
Unity delivers. The failed run, in which the frame-rate pass had
started on its own, was stopped and moved to `m12_failed`.

**The frontier** (one run of both passes, about 21 minutes, kept in
`Unity/Temp/ProcGeoCapacity/m12`): 1,024 spheres up to 20,480
triangles (the cap), 896 at 40,500 (968 at M4), 584 at 81,920 (624),
424 at 128,000 (448 to 464): 7 to 9 % fewer where 5 ms breaks. The
frame rate never broke: all 42 points within 10 ms in the Editor.
Design §13.6.

**`05_DenseSwarm`**: 336 spheres (424 less a fifth, to the nearest 8
below) on frequency 80, as the sweep measures them. Two things found
while tuning it:
- The wave warned that its default speeds were above what it carries
  on this mesh at two sub-steps (0.446), which the scene test fails on;
  the scene's speeds are 0.4.
- The impulse filter is on the impulse's size; the first reading of
  the impulses, signed, put the threshold too high (no note), then too
  low. The sizes have a median of 0.043, 99 % under 0.11; the threshold
  is 0.1, about fifteen notes a second from some 530 touches.

The Play Mode probe now writes its readings before it checks (a
failure leaves them), with the touches' impulses.

**Tests.** `Sonosthesia.ReactiveGeometry.SceneTests` 44: 41 passed, 2
ignored, `Phase6/01_BranchGraphs` failing as before;
`Sonosthesia.ReactiveGeometry.PlayModeTests` 26: 25 passed, 1 ignored.
In `05_DenseSwarm`'s case: 2,312 strikes, 2,284 touches read by the
end, none lost, each read about 34 ms after its strike.

**Docs.** Design §13.6 (the second table and what it says); Demos (the
scene, the status, the table, the counts); `Unity/AGENTS.md` (the
sweep's switches, the scenes, the counts); Backlog §1 (checks 1 and 5).

Stage F is done. Stage G follows: M13, the budgets and measurements.

### 9.16 M13: budgets and measurements (2026-12-20)

**Budgets** (`ContactPerformanceTests`, category `ProcGeoPerformance`,
each at twice the median of three runs, `PerformanceProbe.BudgetFrom`):
- **Each kept remedy alone** at two sub-steps: 4 footprint rings
  0.049 ms at frequency 16 (budget 0.098) and 0.065 at 32 (0.13);
  bending 1 0.020 (0.040) and 0.024 (0.048). The normal pass and
  motion between steps, which the plan listed, were not kept at M6 and
  have none.
- **The reference frame** of Phase 8, now with the touch record
  written: 0.123 ms (Phase 8 measured 0.108; the budget 0.22 stays).
- **With a listener**: 0.277 ms (0.56), and **with everything** (the
  remedies and a listener) 0.313 ms (0.63). In Edit Mode a snapshot is
  delivered only by `AsyncGPUReadback.WaitAllRequests`, and the first
  version of the test read 0.36 to 0.69 ms, the wait's stall in it. The
  test now times the same frame with the wait and no listener too, and
  writes the listener's part: 0.135 ms, and 0.154 with everything. Its
  first version of that ran the listener's pass second and read no
  touch (the swarm of the reference frame strikes 282 times, all in
  the first pass); the listener's pass now comes first.
- One slip on the way, caught by the compiler: a script that replaced
  a slice of `ContactPerformanceTests.cs` found an empty slice and wrote
  the new text between every two characters. The file was recovered by
  removing the copies (the diff against the earlier version checked)
  and the edit made again.

**Measurements**, three runs each:
- **The bridge's cost per stream** (`SurfaceTouchCostTests`, explicit,
  new in the bridge's tests; the test rig takes a channel size):
  0.5, 3.9, 16.5 and 36.5 µs a frame for 1, 8, 32 and 64 live
  streams, about 0.5 µs a stream, a third of the gesture map's.
- **The age of a touch and the delay to its note**
  (`TouchDelayMeasurement`, explicit, in the Play Mode scene tests: four
  cases, 60 and 120 fps by *Aligned* and *Soonest*, 52 strikes each in
  `04_ProbePad`, a logging target around the synth as Virtual
  Instrument's spike S1 has). The first run stopped at 30 s with 41 to
  45 strikes (the wait was in time, not strikes); the limit is now 60 s.
  Age: two frames at both rates (34 and 17 ms). Strike to note:
  *Soonest* 60 and 35 ms on average, *Aligned* 77 and 67; sd about
  3 ms, the engine's lead; spacing within 2 ms under *Aligned*, 5.2 ms
  at worst under *Soonest*. 52 notes for 52 strikes in every case. No
  player was built for a scene that sounds: the age in a player is
  left to the backlog.

**Docs.** Design §13.5 (the remedies alone, the reference frame with
Phase 9, the bridge's cost), §6.6 (*Touches in time*, the delay stated
as Virtual Instrument states its own), §16.15 (a pointer to it).

Stage G's M13 is done. M14 follows: the full runs and the close.

### 9.17 M14: close (2026-12-20)

**Full runs**, the running windowed Editor on the Mac, through the
Unity CLI, an empty scene open:

| Assembly or category | Result |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 356: 355 passed, `Simulation_RemainsAtRestWithoutImpulse` failing on Metal by a hair, as at M0 |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | 10 passed |
| `ProcGeoPerformance` (Edit Mode) | 66: 65 passed. `Wave16K2Time` read 0.041 ms against its budget of 0.028 in one sample whose frame alone ranged 0.019 to 0.040 ms; run alone three times it passed at 0.014, the median its budget was set from |
| `ProcGeoCapacity` | 6 passed. The geometry pass measured again from nothing (M12's copies moved aside and put back after; the new pass is in `Temp/ProcGeoCapacity/m14`): the frontier at 1,024 spheres up to 20,480 triangles, 872 at 40,500 (896 at M12), 576 at 81,920 (584), 424 at 128,000 (424) |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Sonosthesia.ProcGeo.Channels.Tests.EditMode` | 25 passed, plus the explicit `SurfaceTouchCostTests` (M13) |
| `Sonosthesia.Channels.Tests.EditMode` | 174 passed: the bridge changes nothing there |
| `Sonosthesia.ReactiveGeometry.SceneTests` | 44: 41 passed, 2 ignored (no demo track), `Phase6/01_BranchGraphs` failing on Metal, as at M0 |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` | 26: 25 passed, 1 ignored (no demo track), plus the explicit `TouchDelayMeasurement` (M13) |
| `Sonosthesia.Instrument.Tests.EditMode` | 45 passed |
| `Sonosthesia.VirtualInstrument.SceneTests` | 43 passed |

No analyzer warning names a file of this phase. The Phase 1 materials
of Virtual Instrument were already rewritten by its scene tests before
this phase (`Unity/AGENTS.md` says to put them back with git); Unity
also rewrote `UniversalRenderPipelineGlobalSettings.asset`,
`GraphicsSettings.asset` and `MultiplayerManager.asset` on its own
during the phase. Nothing of the channels, interaction, instrument,
sound or signals packages changed.

**Docs.** This plan moved to `Done/`, with its links. Design (§6.6,
§13.5, §16.15 at M13); Demos (status, §11, §14); Backlog (the header;
item 17 out and the plan's row out of P1; checks 5 and 6; the
decisions on the cost, the scale adapter and the choices made while
building; items 19 and 20; the broad phase and item 11 with Phase 9's
figures); Overview (the bridges, control going out, principle 1, the
phase table, "How solid it is", the direction, the scope, §8);
`Unity/AGENTS.md` (the phase finished, its measurements, the counts)
and the repository's `AGENTS.md` (a paragraph on the phase).

Phase 9 is finished.
