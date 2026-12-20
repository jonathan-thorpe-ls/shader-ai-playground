# Reactive Geometry - Phase 9: Touches Seen and Heard

Implementation plan for the ninth phase of `com.sonosthesia.procgeo`.
[Phase 8](Done/Phase8-Contact.md) made spheres touch a membrane. This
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

**Status: planned on 2026-12-20, its decisions confirmed by the owner the same day (§2), not started. No milestone is built; the log (§9) is empty.** Its scenes that sound (stage F) wait for [Virtual Instrument Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md), which is written and not started (D20).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Phase 8](Done/Phase8-Contact.md): its §2.1 (the owner's decisions,
  still in force except where §2.1 here says so), §5 (the design this
  phase builds on) and the summary at the top of its §9.
- [Design.md](Design.md): §5.3 (a frame), §6.3 (stages and the surface
  wave), §6.4 (contact), §8 (channels), §12 (rendering), §13
  (performance, the two kinds of budget, §13.5 the costs of contact),
  §15 (testing).
- [Demos.md](Demos.md) §1, §10 (the Phase 8 scenes) and §13 (how
  scenes are built and tested).
- [Backlog.md](Backlog.md): item 17 (contacts that other code can
  hear), which this phase takes, and §5 "Contact".
- [Control Channels Design](../ControlChannels/Design.md) §4 (schemas),
  §5 and §6 (channels, the hub's step), §16 (invariants), and how the
  MIDI bridge registers its `note` schema.
- [Virtual Instrument Design](../VirtualInstrument/Design.md): the
  whole of it is short. §5 (the gesture schema), §6 (the mapping), §7
  (the response), §8 (the consumer), §9 (time). The plan the owner
  named, [Contacts to Notes](../VirtualInstrument/Done/Phase1-ContactsToNotes.md),
  is its log.
- [Virtual Instrument Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md)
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
   [Design](Design.md) §13;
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
| Reading touches back | **Allowed.** This settles the decision left open by Phase 8 ([Backlog](Backlog.md) §2, "Whether contacts may be read back") and changes its "no readback" for this one thing. Rule 3 (§3) says how narrowly |
| Where the reading lives | **In procgeo, with no dependency on Control Channels.** A **bridge** carries the touches to Control Channels, with **a channel schema made for them** |
| The demo scenes | They **map the touches to short percussive synth notes, modulated by the characteristics of the touch**, as [Virtual Instrument Phase 1](../VirtualInstrument/Done/Phase1-ContactsToNotes.md) did for collisions |
| The pitch of a touch | This phase **depends on [Virtual Instrument Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md)**, and does not change the instrument package itself (D20). Then **a pitch source gives each touch its pitch: it selects on a configurable scale, at random, ascending or descending, with strides** (D18) |
| The time of a note | **An option switches** between the two rules of D19 |
| The planner's other defaults | **As recommended.** D1 to D17 and D21 to D25 are confirmed as written |

Still in force from [Phase 8](Done/Phase8-Contact.md) §2.1: no Unity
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
| D6 | What "the geometry calculations" are | Everything procgeo records and the GPU executes for one frame of a host that takes one fixed step: the solver, the stages (contact, the wave), the publish, the channel effects, the sphere mesh and the request for the touches. Measured as [Design](Design.md) §13.1 measures every cost: many updates closed by one readback, no camera. **5.0 ms**, on the median | §5.3 |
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
| D20 | The gesture map and the pitch | **Set by the owner: a dependency, not an edit.** The planner had proposed a small change to `GestureMap` in this phase. The owner made the phase depend on [Virtual Instrument Phase 2](../VirtualInstrument/Done/Phase2-PitchedLayouts.md) instead: its M4 makes the gesture map copy the `pitch` of its input, and its M2 and M3 give tunings, scales and pitch sets as data. Nothing in `com.sonosthesia.instrument` is changed here. What this phase needs of that plan is written at its top. Stages A to E do not need it; stage F does, and waits | §5.7 |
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
  that fronts follow the grid ([Backlog](Backlog.md) §5).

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
  ([Design](../VirtualInstrument/Design.md) §9).
- `InstrumentDependencyTests` fails if any other package refers to the
  instrument. Assemblies of scenes may.
- **Virtual Instrument Phase 2 is written and not started.** As
  planned, its M2 and M3 give `Tuning`, `Scale` and `PitchSet` (a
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
| C4 | **No bending.** Springs along edges let neighbours slide in the surface and fold at an edge, so a ripple shows saw teeth | The solver; [Backlog](Backlog.md) §5 "Shear and bending edges" | Roughness of the displacement against the roughness of the wave's own deformation layer, which has no solver |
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
goes to the [Backlog](Backlog.md) with its measured share.

| # | Remedy | For | Notes |
| --- | --- | --- | --- |
| R1 | **Faults fixed where they are**: the glow's floor on its own speed (C8), and anything else M1 finds that the code does not intend | C8 | D4: a fault, so the tests that pinned the old behaviour change and the log names them |
| R2 | **A strike with a footprint.** The total enters the vertices within the footprint, found by walking the graph from the triangle touched (a bounded number of rings), weighted so that the sum is unchanged. Or the same result by a few smoothing passes on the injected amount before it joins the layer | C2 | Rule 4: rings of the graph, no straight line. The totals of Design §6.3 (the same on a fine mesh and a coarse one) must still hold, and are tested |
| R3 | **Meshes that carry their pulses.** The scenes' membranes rise to a size at which the narrowest pulse is four edges wide or more, if the sweep (stage B) shows the cost is small; the floor of the contact time becomes a setting in edges (2 today); `SurfaceWave` notes a mesh too coarse for its settings | C1 | D5. Vertex counts in `ReactiveGeometryDemoCatalogue` change with the scenes |
| R4 | **Limits that do not crease.** The inward limit and the clamps eased so that they neither reset the velocity at a single vertex nor stall at half their value; and, if C4 has a share, a **bending term**: a force along the normal from the Laplacian of the displacement, with the cotangent weights the wave already has | C3, C4 | The bending term's default is 0, and the solver then gives the old bits. The inward limit was tried at Phase 8 M9 and taken back because contact failed against deeper dents: read its §9.9 and [Backlog](Backlog.md) §5 first, and run `ContactStageTests` after every change |
| R5 | **Better normals.** Angle weights in the publish kernel; if that is not enough, one smoothing pass over the normals, as a setting of the host | C5 | Angle weights change every simulated scene's normals a little: run every scene test. A pass is one more dispatch per frame that steps, asserted |
| R6 | **The material and the camera.** In the *Contact Glow* graph, a soft knee on the emission that keeps its hue; a soft floor in place of the hard `max` (C7); a lower smoothness if C5 says so. On each scene's camera, anti-aliasing; on a volume of the scene, a neutral tone mapper | C6, C7, C10 | D4: per scene, never the shared pipeline asset. MSAA is a setting of that asset and is the owner's to turn on (§7) |
| R7 | **Motion between steps.** On a frame with no step the host publishes the positions advanced by their velocity for the time since the last step, and the sphere mesh likewise | C11 | Only if M1 finds the stutter visible at the display's rate. It changes Phase 8's D10 and adds a dispatch on frames that do not step; the simulation's state is not touched |
| R8 | **Both faces.** The glow material drawn on both sides for open surfaces | C12 | The Möbius join is described in Demos if it stays |

Not a remedy of this phase: drawing a subdivided surface on top of the
simulated mesh ([Backlog](Backlog.md) §5, "A secondary-surface mode").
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
([Backlog](Backlog.md), at the close).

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
[Design](../VirtualInstrument/Design.md) §7: `energy` to velocity,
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

Empty. The phase is not started.
