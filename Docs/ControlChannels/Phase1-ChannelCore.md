# Control Channels - Phase 1: The Channel Core

Implementation plan for the first phase of Control Channels: the
channel itself (a table of strands that grows, with a life cycle), the
hub that names channels, consumers in code (listeners, stream handlers
and the stream pool), the first sources and the first demo scenes. It
uses no other Sonosthesia package.

**Status: planned on 2026-12-16. Nothing is built.** It is the first
phase of the section and can start at once. This plan replaces
`Phase1-StreamsAsLanes.md`, written earlier the same day and never
started: the owner separated channels from Control Signals
([Design](Design.md) §20.2). The earlier text is in git at `05cffa0`.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md), all of it. Sections 4 to 8, 10.1, 10.4, 11.1,
  11.2, 15, 16 and 17 are what this phase builds.
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the command line, how
  packages, demo scenes and scene tests are made in this project.
- The repository's [`AGENTS.md`](../../AGENTS.md), "Documentation
  structure". Rule 9 of §3 below says what to update and when.
- [Done/Preliminary.md](Done/Preliminary.md) §3 for the 1.x defects
  that the tests of this phase are named after. It is a log, not the
  design, and its central idea (strands as lanes) was set aside.

Do not read the Control Signals code for this phase. Nothing here
calls it.

Where this document and [Design.md](Design.md) disagree, stop and
correct one of them, and record which in the log.

## Contents

1. [What phase 1 delivers](#1-what-phase-1-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 1 delivers

The question: **does a channel work on its own?** A source, a table
that grows with its streams, and a consumer that gives each stream an
object, with tests, in a package that depends on nothing else of this
repository.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline, the package, and the test that keeps it separate | M0, M1 |
| B | The table: schema, strands, growth, writer, life cycle, admission, tails, the frame step, listeners. The hub and its Inspector | M2 to M4 |
| C | Consumers and sources: stream handlers and the stream pool, the sequencer, the pointer source, the collision source | M5 to M8 |
| D | Five demo scenes with builders and tests, the measurements, the close | M9 to M11 |

**Done when:**

1. A stream written by a source is given a pooled object through its
   handlers, from begin to the end of its tail, in scenes that hold no
   Control Signals component (M5, M9).
2. `ChannelsDependencyTests` passes, and `git diff` shows no change
   under `Unity/Packages/com.sonosthesia.signals*` (M1, M11).
3. The life cycle holds under test: no stream is left live when its
   source is disabled; every refused begin, stolen strand, cut tail
   and growth is counted; hub, source and consumer enabled in each of
   the six orders give the same events (M3, M4, M5).
4. A channel grows from its initial number of strands to its maximum
   without losing a stream, and a second run of the same load
   allocates 0 bytes (rule 5; M2, M3, M10).
5. The cost of the step follows the strands in use and is on record at
   three capacities (M10).
6. Five scenes are built by their builders and pass their scene tests
   (M9).

Not in phase 1, and not to be started: operations on channels and the
bridge to Control Signals (Phase 2); endpoints, layers, gates, groups,
touch volumes, XR, R3 (Phase 3); MIDI and the arpeggio (Phase 4); a
graph of channels (Phase 5); a consumer for the sound engine; notes
from an XAS file; recording or scrubbing a channel; a schema authored
as an asset; a library of general stream handlers.

1.x features this phase ports ([Design](Design.md) §18): `Channel`,
`ScriptableChannel`, `ChannelDriver`, `ChannelSequencer`,
`PointerSource`, `CollideSource`, `ChannelInstantiator` and its stream
handlers, `InteractionAffordance` and `AffordanceController` (as the
handler contract), `PointerDragAffordance` and the VFX event
affordance (as handlers of the demo scenes), and the *Max Concurrent*,
*Block* and *Switch* of `TouchNode` as a channel's maximum and policy.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

They are not open to reinterpretation.

| Question | Decision |
| --- | --- |
| Which track | **A table of strands as the core, R3 as an optional adapter package** |
| Channels and Control Signals | **Completely separate.** The core does not depend on signals; signals is not changed for channels; each has its own operators, nodes and graph. They meet in an optional **bridge package** (Phase 2) |
| What comes first | **The core, in code and components.** A graph of the section's own is a later phase |
| The number of strands | **Dynamic growth.** Allocated space stays for reuse. There is a maximum, and it is high |
| What is dynamic | **Only the streams.** Channels are declared statically, on a hub |
| Where the code lives | **A package of its own** (`com.sonosthesia.channels`). Interaction for touch, pointer, XR and others in **extension packages**, which may depend on the R3 adapter |
| Must live channels scrub | **No** |
| The word for the place a stream occupies | **Strand**, not "voice" |
| How names resolve | **A hub in the hierarchy** |
| Documents | The section has the four documents and is in `AGENTS.md` |
| How the phases are cut | **Each phase ends with demo scenes.** Full parity with 1.x may come after Phase 3 |

### 2.2 Proposed by the planner; to be confirmed by the owner

The defaults the plan is written with. If the owner changes one,
correct this table and the sections it points to, and note the change
in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The packages of this phase | `com.sonosthesia.channels` (core) and `com.sonosthesia.channels.interaction` (pointer and collisions now, touch in Phase 3). The pointer source is in an assembly of its own, the only one that needs the Input System | Design §3 |
| D2 | Updates within a frame | The last write of a field in a frame wins; begins and ends keep their times. No log of every update | Design §6, §20.11 |
| D3 | Growth | 16 strands at start and 1024 at most by default, both per channel; the capacity doubles; it never shrinks; `Reserve` grows ahead of need | Design §4.3 |
| D4 | The order in which a strand is found | The free strand with the lowest index; then a new strand; at the maximum, the strand released first (its tail is cut); then the policy: *Refuse*, *Steal Oldest*, *Steal Lowest* by a field | Design §5.2 |
| D5 | The tail | A length per channel, 0 by default; code may lengthen one strand's tail | Design §5.4 |
| D6 | Field types | The section's own: Float, Vector2, Vector3, Quaternion, Color, Id. Values are floats | Design §4.1 |
| D7 | The clock | The hub's: game time, or unscaled; a manual time for tests. Commands issued in `FixedUpdate` take the fixed time | Design §6 |
| D8 | When the step runs | The hub's `LateUpdate` at execution order 900, or earlier in the frame if a reader asks first | Design §6 |
| D9 | Schemas | Made in code and registered by name. A hub row may add fields as text (`level`, `hue:color`, `key:float:fixed`) | Design §4.1, §8 |
| D10 | The consumer contract | `IStreamHandler` on the objects of a `StreamPool`. The core ships no general handlers; the scenes have their own | Design §11.1 |
| D11 | The scene-wide fallback | A hub marked *Scene default*, at most one per scene | Design §8 |
| D12 | Pointer pads | Two kinds: a collider seen by a camera, and a rectangle of the screen. Input through a provider interface, with an Input System provider and a scripted one | §5.7 |
| D13 | Collision streams | One per pair of bodies, from the first contact to the parting or a maximum length (2 s by default); the fixed fields are read at the first contact | §5.8 |
| D14 | Where demo code lives | Builders in `Unity/Assets/Editor/ControlChannels`; scripts that only a scene uses in `Unity/Assets/Scenes/ControlChannels/Demos` (`Sonosthesia.ControlChannels.Demos`); scene tests in `Unity/Assets/Tests/ControlChannels`. The builders of this phase have helpers of their own and do not call `ControlSignalsDemoUtility` | §5.9 |
| D15 | Checkpoints | Hand-over notes at M5 and M9, and the work goes on | §8 |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.channels*`,
   `Unity/Assets/Scenes/ControlChannels`,
   `Unity/Assets/Editor/ControlChannels`,
   `Unity/Assets/Tests/ControlChannels`, `Docs/ControlChannels`, the
   `testables` list and nothing else of `Unity/Packages/manifest.json`,
   and the lines about this section in the two `AGENTS.md` files.
2. **No other Sonosthesia package is used or changed.** No assembly of
   this phase refers to one, no scene of this phase holds a component
   of one, and no file of one is edited. If something seems to need
   Control Signals, it belongs to the bridge of Phase 2: leave it and
   note it in the log.
3. **The working tree holds other sections' uncommitted work.** Do not
   edit, stage, revert or format it.
4. **One Editor.** Check `unity status` first. An open Editor may be
   another session's: share it, never start a second one, and never
   close one you did not open.
5. **Allocation is measured with the profiler counter** *GC Allocated
   In Frame* through a `ProfilerRecorder`, within one Editor frame
   (the technique of `PerformanceProbe.AllocationMeter` in
   `com.sonosthesia.procgeo/Tests/EditMode`, copied into this
   section's tests, not referenced).
   `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor
   whatever is allocated (Reactive Geometry
   [Design](../ReactiveGeometry/Design.md) §13.1). Each allocation
   test first shows that its meter sees a deliberate allocation. A
   test of steady state warms up first: growth and pool fills happen
   before the measured frames, and a separate test measures that they
   happened.
6. **A number is recorded with its conditions**: the machine, the
   Unity version, windowed or headless, focus, capacity, strands in
   use, the median and the range of at least five runs, the commit.
7. **The invariants of [Design](Design.md) §16** apply to every
   milestone. A test that passes while one is broken is a defect.
8. **Tests come with the code.** A milestone is not done while a rule
   it implements has no test. Tests named in §5 after a 1.x defect
   keep that name.
9. **Documents are part of each milestone.** Each has a **Docs**
   line. `Design.md` loses its **Not built** mark for what a milestone
   builds and is corrected against the code; `Demos.md` gains each
   scene when it exists; `Backlog.md` takes what a milestone leaves
   open, with the source "P1" and the milestone. This plan holds the
   plan, the log and the hand-over notes.
10. **Scenes are made by their builders** and have scene tests.
11. **Commit or push only when the owner asks.** Do not install
    software or accept a licence.
12. **An agent cannot see or hear.** A capture counts as a check only
    when the image was opened and what it shows is stated. Do not
    capture an Inspector (it crashed the Editor); build it from code
    and read its fields.

## 4. Environment and starting point

### 4.1 Environment

Unity 6000.7.0f1, URP, Windows 11. The Unity CLI is at
`~/AppData/Local/Unity/bin/unity`, run from `Unity/`. There is no
`python`; `node` is available. Commands, reload behaviour and the test
assemblies are in [`Unity/AGENTS.md`](../../Unity/AGENTS.md).

### 4.2 The repository when this plan was written

Commit `05cffa0` on `dev` (2026-12-16), with uncommitted work of other
sections in the tree. `Unity/Packages` holds `com.sonosthesia.*`
packages for signals, XAS, procedural geometry (with its bridge
`com.sonosthesia.procgeo.signals`), the model importer and sound, none
of them for channels. `Unity/Packages/manifest.json` holds Unity
packages (among them `com.unity.inputsystem` and the physics module)
and `jp.keijiro.rtmidi`. M0 records the versions.

### 4.3 What this phase stands on

Unity only. Two things in the repository are models to read, not code
to call:

- `ProcGeoDependencyTests` (in `com.sonosthesia.procgeo`): a test that
  reads assembly definitions and fails on a forbidden reference. M1
  writes the same for channels.
- `PerformanceProbe.AllocationMeter` (rule 5).

## 5. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices that later work
depends on. Type and method names are proposals: keep them unless the
code gives a reason, and record a change. [Design.md](Design.md) holds
the reasons; this section holds what the milestones need beyond it.

### 5.1 The package and its separation (M1)

- `com.sonosthesia.channels`: `package.json` at 2.0.0 with no
  dependency on a `com.sonosthesia.*` package; assemblies
  `Sonosthesia.Channels.Runtime`, `.Editor`, `.Tests.EditMode`; listed
  in `testables`.
- `ChannelsDependencyTests`: finds every assembly definition under
  `Packages/com.sonosthesia.channels*` and fails if one refers to an
  assembly whose name starts with `Sonosthesia.` and is not a channels
  assembly. One exception is named in the test, for Phase 2: the
  assemblies of `com.sonosthesia.channels.signals` may refer to
  `Sonosthesia.Signals` assemblies. The test first shows that it fails
  on a forbidden reference it is given.

### 5.2 The table (M2, M3)

As [Design](Design.md) §4 to §7. Plain C#, in `Runtime/Core`, with no
`MonoBehaviour` and no read of `UnityEngine.Time`.

- `ChannelFieldType`, `ChannelSchema`, `ChannelField`,
  `ChannelFieldHandle`, `ChannelFieldMode`, `ChannelSchemas` (the
  registry), and `ChannelSchema.Extend(schema, text)` for the fields a
  hub row adds.
- `ControlChannel`: constructed from a name, a schema and
  `ChannelSettings` (initial strands, maximum strands, policy, ranking
  field, tail).
- `StreamId`, `StrandState`, `StrandPhase`, `StreamEndReason`,
  `StrandEvent`, `ChannelCounters`, `StreamView`.
- `ChannelWriter`, a struct that holds the channel and an owner tag;
  `EndAll` ends the streams that this writer began.
- `IChannelListener`.

Rules the tests pin down:

| Rule | Test idea |
| --- | --- |
| Begins and ends apply in time order, ties in arrival order | Commands issued out of order |
| A fixed field takes the values set in the frame of the begin; later writes are ignored and counted | |
| A stream that begins and ends in one frame gives a `begin` and an `end`, in order, and is never seen live | The collision case |
| A zero tail frees the strand in the step of its end | |
| During a tail the channel's writer may still set changing fields, and readers see them; after the free, writes do nothing | Phase 2's envelope needs it for its release |
| The lowest free strand is taken first | Free strands 2 and 5: the next begin takes 2 |
| A begin with no free strand grows the table; indices, states and values of the streams in flight are unchanged; `grown` counts it; listeners get `OnCapacityChanged` before any other callback of that step | Initial 4, nine begins in one frame |
| The table never shrinks | All streams end; the capacity stays |
| `Reserve` grows ahead, and the begins that follow allocate 0 bytes | Rule 5 |
| At the maximum, a released strand is taken before the policy applies, and the cut tail is counted | |
| `Steal Oldest` and `Steal Lowest` end the victim with `Stolen` at the time of the new begin | |
| A refused begin never becomes live; writes to it do nothing | |
| An end for a live stream always applies, even with the pending list full | 1.x: notes that stick |
| `EndAll` leaves no live stream of that writer | 1.x defects 8 and 13 |
| The same identifier is never issued twice | 1.x defect 5 |
| A reader added after a begin finds the stream in `ActiveStrands` | 1.x: streams in flight not replayed |
| `ActiveStrands` holds exactly the live and released strands, in strand order | After any mix of begins, ends and frees |
| Stepped at 30 and at 120 frames per second, the same commands give the same event times | |
| A step with no command allocates 0 bytes; so does a step with N begins, N sets and N ends after warm-up | Rule 5 |

### 5.3 The hub (M4)

`ControlChannelHub`, `[ExecuteAlways]`, `[DefaultExecutionOrder(900)]`,
in `Runtime/Unity`.

- Serialized: a list of declarations (name, schema name, added fields,
  initial strands, maximum strands, policy, ranking field, tail), the
  clock (game or unscaled), *Scene default*.
- Channels are made lazily from the declarations: on `OnEnable`, on
  the first `TryFind`, and again when the declarations change in the
  Inspector (which ends every stream with `Reset`).
- `static bool TryFind(Transform from, string name, out
  ControlChannel channel, out ControlChannelHub hub)`: the hubs on
  `from` and above, then the scene default. Only enabled hubs on
  active objects count.
- `static int Version`: raised when a hub is enabled, disabled or
  changed. Components compare one integer per frame.
- `EnsureStepped()`: steps every channel of the hub once per frame, in
  Play Mode. `StepManual(time)` for tests. Before a step, the streams
  of a writer whose owner object was destroyed are ended with
  `SourceLost` ([Design](Design.md) §5.5). The step is written so that
  Phase 2 can put operations between channels (Design §9.3): the hub
  steps a list in order, and in this phase the list is the
  declarations.
- `Problems`: duplicate names, an unknown schema, added fields that do
  not parse or that use a reserved name, a second scene default, names
  asked for and not found.
- The Inspector (UI Toolkit, in the Editor assembly): the declarations,
  and per channel the live table of [Design](Design.md) §15, refreshed
  while playing. It is checked by building it from code and reading
  its elements.

### 5.4 Handlers and the stream pool (M5)

As [Design](Design.md) §11.1, in `Runtime/Unity`.

- `IStreamHandler`.
- `StreamPool`: the channel name, a prefab, a parent for the
  instances (itself by default), *Prewarm* (instances made on enable),
  *Deactivate When Free* (on by default).
  - It is an `IChannelListener`. At `OnBegin` it takes an instance
    (the one freed longest ago; a new one if none is free), records it
    for the strand, activates it and calls `OnStreamBegin` on its
    handlers. At `OnStepped` it calls `OnStreamUpdate` for every
    strand in use. At `OnEnd`, `OnStreamEnd`. At `OnFree`,
    `OnStreamFree`, then the instance goes back.
  - The handlers of an instance are found once, when it is made
    (`GetComponentsInChildren`), and kept in an array.
  - Its per-strand records grow at `OnCapacityChanged`.
  - Enabled while streams are in flight, it takes them up: a begin for
    each, with their current values (invariant 6). Disabled, it frees
    every instance.
  - Counters: instances made, in use, free.
- Tests: an instance per stream, from begin to free; the tail keeps
  the instance after the end; an instance is reused and a second run
  of the same load makes none and allocates 0 bytes; a pool enabled
  late takes up the streams in flight; a stolen strand gives
  `OnStreamEnd` with `Stolen`, `OnStreamFree`, then `OnStreamBegin`
  for the new stream; **a handler cannot keep its instance** (1.x: the
  handler that never released its pooled object), shown by ending
  every stream and counting the free instances.

### 5.5 The sequencer (M6)

`ChannelSequencer`, in the core package: a source that plays an
authored list.

- Serialized: the channel name; a list of steps (start time, length,
  and a value per field of the schema, edited as a row of floats);
  the loop length (0 plays once); *Play On Enable*.
- It issues each begin and end with the exact offset of its time
  within the frame, so that its events do not depend on the frame
  rate.
- `Configure(...)` for builders and tests. It has no reference to
  anything.
- Not ported from 1.x: pushing a cold observable per element
  ([study](Done/Preliminary.md) §3.1).

### 5.6 What the scenes need from a handler

The handlers of the demo scenes are scripts of
`Unity/Assets/Scenes/ControlChannels/Demos`, each a few lines over
`StreamView`. They are also the examples a reader copies:

| Handler | Does |
| --- | --- |
| `StreamPlacement` | Places the object at a Vector3 field, or along a line by a float field |
| `StreamGlow` | Sets a renderer's colour and emission (through a property block) from a float field, and fades it over the tail |
| `StreamScale` | Scales the object by a float field |
| `StreamLine` | A `LineRenderer` between two Vector3 fields |
| `StreamBurst` | Emits from a `ParticleSystem` at the begin, the count scaled by a field |

M5 builds `StreamPlacement` and `StreamGlow` for its checks; the
others come with their scenes.

### 5.7 The pointer source (M7)

In `com.sonosthesia.channels.interaction`.

- `IPointerProvider`: fills a span of `PointerSample` (identifier,
  screen position, pressed, pressure, time) once per frame.
  `InputSystemPointerProvider` reads the mouse, the pen and the touch
  screen (in the assembly `.Pointer`); `ScriptedPointerProvider` plays
  a list, for tests and for scenes that must run without a hand.
- `PointerChannelSource`: the channel name; the pad (a collider and
  the camera that sees it, or a screen rectangle); the provider (found
  on the same object, the Input System one by default).
- A stream begins when a pointer is pressed on the pad and ends when
  it is released, leaves the pad (an option: end, or keep until
  release), or the source is disabled. Fields of the `pointer` schema
  ([Design](Design.md) §4.1): `position` is 0 to 1 across the pad,
  `world` the hit point, `speed` in pad widths per second.
- 1.x defects that tests are named after: `StartTime` returned 0
  (defect 8: `age` is right from the first frame); no `OnDisable`
  (defect 8: disabling ends the streams).

### 5.8 The collision source (M8)

- `CollisionChannelSource`, on a rigid body or a collider: the channel
  name, a minimum impulse, a maximum length (D13).
- A stream per other collider, keyed by the collider's instance
  identifier, never by the `Collision` object, which Unity reuses
  (1.x defect 9). It begins in `OnCollisionEnter`, updates
  `relativeVelocity` and `force` in `OnCollisionStay`, and ends in
  `OnCollisionExit`, at the maximum length, or when either object is
  disabled.
- `source` and `actor` are instance identifiers in this phase; Phase 3
  replaces them with endpoint identifiers.
- Issued in the physics step, so the stamps are fixed times
  ([Design](Design.md) §6). A test with `Physics.Simulate` checks the
  offsets.

### 5.9 The scenes (M9)

Under `Unity/Assets/Scenes/ControlChannels/Phase1`, each made by a
builder in `Unity/Assets/Editor/ControlChannels`
(**Sonosthesia > Control Channels > Phase 1 > ...**). No scene holds a
component of another Sonosthesia package (rule 2), and a test of the
phase asserts it for all five.

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Sequencer Lamps` | A sequencer plays a loop of overlapping streams. A stream pool gives each a lamp, placed along a row by `pitch`, lit while the stream lives and faded over a tail of 0.5 s. A text shows the number of live streams | Scene test with a manual clock: a lamp per stream at the place its field says; none lit after the last tail; exact event times |
| `2 Pointer Pad` | A pad. Each pointer is a stream: a pooled marker at `world`, its size from `speed`, a line from `startWorld` to `world`. A scripted pointer plays three fingers when no one touches it | Scene test with the scripted provider: three markers, the lines start where the fixed field says |
| `3 Collisions` | Balls fall on a floor. Each collision is a short stream with a tail of 0.4 s: a particle burst at `point`, a flash scaled by `impulse` | Play Mode test: bursts counted equal collisions counted; no stream live after the balls rest |
| `4 Limits And Growth` | Four channels fed by the same sequencer, which asks for 6 streams at once, then 40. Three have a maximum of 4, one per policy (*Refuse*, *Steal Oldest*, *Steal Lowest*). The fourth starts at 4 strands and may grow to 64. Capacity and counters are on screen | Scene test: the counters and the capacity match values worked out by hand; the fourth refuses nothing |
| `5 Listener` | A consumer written in code against `IChannelListener`: a trail per stream, faded over the tail | Scene test: one trail per begin, none left after the tails |

A scene's builder names the folder in one constant
(`ControlChannelsDemoUtility.SceneRoot`). The tests open the scenes
additively and drive the hub with a manual clock.

## 6. Milestones

Each lists what to build, the machine checks, and the documents to
update. "Core checks" means: the core test assembly passes with
`ChannelsDependencyTests` in it, the allocation tests show 0 bytes
with a meter that was shown to work (rule 5), and `git status` shows
nothing changed outside rule 1.

### Stage A: ground

#### M0: start of phase

- `unity status`; the git commit; whether the tree holds other
  sections' work; the versions of Unity and of the Input System.
- Run the test assemblies of
  [`Unity/AGENTS.md`](../../Unity/AGENTS.md) that are quick and record
  the counts: this phase must not change them. Say which were not run.

**Docs:** `Backlog.md`: the first item names this plan as in progress.
`Overview.md`: the phase table shows Phase 1 in progress.

#### M1: the package, kept separate

§5.1. New package folders need a resolve
([`Unity/AGENTS.md`](../../Unity/AGENTS.md), "New package folders").

Checks: the project compiles; `ChannelsDependencyTests` passes and was
shown to fail on a forbidden reference; core checks.

**Docs:** `Design.md` §3 (the core package exists).

### Stage B: the table

#### M2: schema, table, growth, admission

Build §5.2 without the step's time ordering and listeners: field
types, schema, registry, `Extend`, channel, writer, admission, growth,
`Reserve`, `ActiveStrands`, counters.

Checks: the rules of §5.2 that do not need time; schema validation
(reserved names, duplicate names, an unknown type, the text of added
fields); core checks.

**Docs:** `Design.md` §4, §5.

#### M3: the step

Time ordering, offsets, tails, `ExtendTail`, the frame's events,
listeners and their order, `EndAll`, `StreamView`.

Checks: every row of the table in §5.2; core checks.

**Docs:** `Design.md` §5.4, §5.5, §6, §7.

#### M4: the hub

§5.3.

Checks: resolution through nested hubs, a prefab instantiated twice
(each instance finds its own hub), the scene default, a disabled hub;
each problem of §5.3 reported once; a changed declaration ends streams
with `Reset`; the version number; a row with added fields gives a
channel whose schema has them; the Inspector built from code shows one
row per strand in use, the capacity and the counters of a channel
driven by a test; core checks.

**Docs:** `Design.md` §8, §15.

### Stage C: consumers and sources

#### M5: handlers and the stream pool

§5.4, with `StreamPlacement` and `StreamGlow` of §5.6.

Checks: the tests of §5.4; hub, source and pool enabled in each of the
six orders give the same calls after two frames; core checks.

**Hand-over note** (checkpoint): a ten-line script that writes a
channel, and a ten-line handler that reads it.

**Docs:** `Design.md` §11.1, §11.2. `Demos.md`: a short "how to write
and read a channel" section.

#### M6: the sequencer

§5.5.

Checks: event times equal the authored times at 30 and 120 frames per
second; a loop; disabling ends the streams with `SourceLost`; core
checks.

**Docs:** `Design.md` §10.4.

#### M7: the pointer source

Create `com.sonosthesia.channels.interaction`. §5.7.

Checks, with the scripted provider: one stream per pointer; the fixed
fields hold the start; `position` and `world` follow; leaving the pad
under each option; disabling the source ends the streams; `age` is
right in the first frame; three pointers at once on a channel with a
maximum of two strands under each policy. The Input System provider is
compiled and its mapping from devices to samples is tested with the
Input System's test fixture if that assembly is available; otherwise
say that it was not run.

**Docs:** `Design.md` §3, §10.4.

#### M8: the collision source

§5.8.

Checks, with `Physics.Simulate`: one stream per pair; the key survives
Unity's reuse of `Collision` (two simultaneous contacts stay two
streams); the end at parting and at the maximum length; offsets equal
the physics step times; disabling either object ends the stream.

**Docs:** `Design.md` §10.4.

### Stage D: scenes, numbers, close

#### M9: the scenes

§5.9, with the remaining handlers of §5.6. The builders, the five
scenes, the scene tests and the Play Mode test of `3 Collisions`.

Checks: the tests of the table in §5.9; no scene holds a component of
another Sonosthesia package; a Game view capture of each scene, opened
and described (rule 12); no problem on any hub; no warning or error in
the Console while a scene plays for ten seconds.

**Hand-over note** (checkpoint): what to open, and what to try with a
mouse and a touch screen.

**Docs:** `Demos.md`: each scene, as the structure asks (path, how to
build and run, what it shows, what it needs, how it was last checked).

#### M10: the numbers

- The step alone, with 8 strands in use, at capacities of 16, 256 and
  1024: the three should be close (Design invariant 11).
- The step with every strand in use at the same capacities, with five
  fields set per stream per frame.
- One growth from 16 to 1024 by doubling: the time and the bytes of
  each doubling.
- A stream pool with 8, 64 and 256 streams and two handlers per
  object.
- 0 bytes over 1000 frames of each scene's script, after warm-up.

**Docs:** `Design.md`: a "Measured costs" entry in §19 or §20.

#### M11: phase report and close-out

Write the phase summary at the top of §9: what was built, each **Done
when** criterion with its evidence, each owner check and its state,
deviations, and what Phase 2 should reconsider.

**Docs** (the repository's `AGENTS.md`, rule 3, in the same change):

- move this plan to `Done/`, keeping its name; fix every link to it
  (search the repository for `Phase1-ChannelCore`);
- `Design.md`: read it through against the code; no **Not built
  (Phase 1)** mark is left;
- `Demos.md`: every scene checked, the status line dated;
- `Backlog.md`: the first item now names Phase 2; what this phase left
  open, deferred or unverified is added with the source "P1"; the
  owner checks of §7 that are still open;
- `Overview.md`: the phase table;
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the layout rows and the
  test assemblies of this section, with their counts.

## 7. Checks only the owner can make

List these in the log as open until the owner reports. Do not mark one
as passed on the owner's behalf. Add each to `Backlog.md` §1 at the
milestone that names it.

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D15 (§2.2) |
| M4 | Look at the hub's Inspector while a scene plays: is the live table readable; is one row per channel the right way to declare them; are 16 and 1024 the right defaults |
| M5 | Read the two ten-line examples: is this the amount of code a consumer should take |
| M9 | `2 Pointer Pad` with a mouse, then on a touch screen with several fingers: does each finger keep its marker; do the lines start where the finger did |
| M9 | `3 Collisions`: do the bursts match what is seen |
| M9 | `4 Limits And Growth`: are the three policies the ones wanted, and are their names right; is growth the behaviour wanted |
| M11 | Judge the core against the 1.x set-up it replaces: the number of components, and what is still missing before the bridge and the operations of Phase 2 |

## 8. Working method and hand-over

- **Starting.** Read §9 for the first milestone not marked done.
  Follow rule 4 for the Editor.
- **Order.** Milestones run in order, except: M6 may be built at any
  point after M3; M7 and M8 in either order.
- **Checkpoints** (D15). At M5 and M9, write the hand-over note and
  go on, unless the owner has asked to stop.
- **Commits.** Only when the owner asks. If asked to commit per stage,
  commit only the files of rule 1.
- **Log entry format:**

  ```text
  ### Mn: title (date)  Done | Partly done | Stopped
  Built: files and what they hold.
  Verified by machine: each check, with its numbers and conditions.
  Captures: each image looked at, and what it shows.
  Docs: each document and section changed.
  Owner checks open: ...
  Deviations: ...
  Notes for the next milestone: ...
  ```

- **When the plan is wrong.** Do the smallest thing that keeps the
  milestone's purpose, record it under Deviations and correct this
  document. If the change touches a decision of §2.1 or a rule of §3,
  stop and ask the owner. A default of §2.2 may be changed by the
  owner at any time; the agent changes one only with the owner's word.

## 9. Implementation log

State at hand-over (2026-12-16): nothing is built. This plan,
[Design.md](Design.md), [Overview.md](Overview.md),
[Demos.md](Demos.md), [Backlog.md](Backlog.md) and the plans of phases
2 and 3 were rewritten on that day, after the owner separated channels
from Control Signals and answered four questions (§2.1: a bridge, the
core first, growth, channels declared statically). The defaults of
§2.2 are not confirmed. No Editor was opened and no code was run for
this plan.
