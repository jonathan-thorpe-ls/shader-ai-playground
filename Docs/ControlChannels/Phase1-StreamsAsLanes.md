# Control Channels - Phase 1: Streams as Lanes

Implementation plan for the first phase of Control Channels: the
channel itself (a table of strands with a life cycle), the hub that
names channels, channels in the signal graph as lanes with no change to
Control Signals, and the first sources, consumers and demo scenes.

**Status: planned on 2026-12-16. Nothing is built.** It is the first
phase of the section and can start at once.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md), all of it. Sections 4 to 9.1, 11.2, 13, 14
  and 15 are what this phase builds.
- Control Signals [Design](../ControlSignals/Design.md): §5.4 (lanes),
  §7.3 (events), §9 (sources, bindings, request sources), §10 (routes,
  route groups, slots, clocks), §15.3 to §15.7 (recipes).
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the command line, the
  Control Signals invariants, the Graph Toolkit notes, how demo scenes
  and scene tests are made.
- The repository's [`AGENTS.md`](../../AGENTS.md), "Documentation
  structure". Rule 9 of §3 below says what to update and when.
- [Done/Preliminary.md](Done/Preliminary.md) §3 for the 1.x defects
  that the tests of this phase are named after. It is a log, not the
  design.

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

The question: **does a channel with a fixed number of strands work as a
set of lanes, through the request-source contract, with no change to
`com.sonosthesia.signals`?** The study proposed it and nothing has
tested it.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline. The central idea tried by hand before anything is built on it, with its cost at 8, 16 and 64 strands | M0, M1 |
| B | The table: schema, strands, writer, life cycle, admission, tails, the frame step, listeners. The hub and its Inspector | M2 to M4 |
| C | The graph: *Channel Signals* beside a target, the *Channel Strands* and *Channel Count* nodes | M5, M6 |
| D | Sources and instances: the sequencer, the strand pool, the pointer source, the collision source | M7 to M10 |
| E | Five demo scenes with builders and tests, the measurements, the close | M11 to M13 |

**Done when:**

1. A stream written by a source drives slots on one object per strand
   through an ordinary graph, and `git diff` shows no change under
   `Unity/Packages/com.sonosthesia.signals*` (M5, M11).
2. The life cycle holds under test: no stream is left live when its
   source is disabled; every refused begin, stolen strand and cut tail
   is counted; hub, source and target enabled in each of the six
   orders give the same events (M3, M4, M5).
3. Writing, stepping and contributing allocate 0 bytes in steady
   state, measured with the profiler counter (rule 5; M3, M5, M12).
4. The cost of a channel in a graph is on record at 8, 16 and 64
   strands, with its conditions (M1, M12).
5. Five scenes are built by their builders and pass their scene tests
   (M11).

Not in phase 1, and not to be started: any change to
`com.sonosthesia.signals`, `signals.xas` or `signals.timeline`; strand
reset, the gate envelope, the One Euro filter (Phase 2); endpoints,
layers, gates, groups, touch volumes, XR (Phase 2); R3 (Phase 2);
channel wires, channel operations, MIDI (Phase 3); a consumer for the
sound engine; notes from an XAS file; recording or scrubbing a
channel; a schema authored as an asset.

1.x features this phase ports ([Design](Design.md) §16): `Channel`,
`ScriptableChannel`, `ChannelDriver`, `ChannelSequencer`,
`PointerSource`, `CollideSource`, `ChannelInstantiator` and its stream
handlers, `Trigger` accumulation and `ChannelCountSignal`,
`TriggerAffordance`, `PeakAffordance`, the static and dynamic
extractors, the *Bypass* and *Pulse* envelopes, the VFX event
affordance (as particle bursts), `PointerDragAffordance`, and the
*Max Concurrent*, *Block* and *Switch* of `TouchNode` as capacity and
policy.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

Answered from the eight questions of the study (§12.2 there) and from
four option questions. They are not open to reinterpretation.

| Question | Decision |
| --- | --- |
| Which track | **A table of strands as the core, R3 as an optional adapter package** |
| A fixed number of strands | **Yes** |
| Where the code lives | **A package of its own that depends on signals** (`com.sonosthesia.channels`); it may be merged later if the split becomes cumbersome. Interaction for touch, pointer, XR and others in **extension packages**, which may depend on the R3 adapter |
| Sound | **"Sound will have a dependency on Signals by the time we get there."** Channels do not wait for Sound and do not touch it |
| How far into the graph | **One phase per level.** This phase is Level 1 |
| Must live channels scrub | **No** |
| The word for the place a stream occupies | **Strand**, not "voice" |
| Documents | **Yes**: the section has the four documents and is in `AGENTS.md` |
| How the phases are cut | **Each phase adds one graph level and ports a group of 1.x features**, so that each ends with demo scenes |
| Sources inside the first three phases | **All four kinds**: pointer; physics touch and collisions; MIDI and MPE in and out; XR hands and controllers. This phase takes pointer and collisions |
| How names resolve | **A hub in the hierarchy** |

### 2.2 Proposed by the planner; to be confirmed by the owner

The defaults the plan is written with. If the owner changes one,
correct this table and the sections it points to, and note the change
in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The packages of this phase | `com.sonosthesia.channels` (core) and `com.sonosthesia.channels.interaction` (pointer and collisions now, touch in Phase 2). The pointer source is in an assembly of its own, the only one that needs the Input System | Design §3 |
| D2 | Updates within a frame | The last write of a field in a frame wins; begins and ends keep their times. No log of every update | Design §6, §18.8 |
| D3 | The order in which a strand is found | The strand free the longest, then the strand released first (its tail is cut), then the policy: *Refuse*, *Steal Oldest*, *Steal Lowest* by a field | Design §5.2 |
| D4 | The tail | A length per channel, 0 by default; code may lengthen one strand's tail | Design §5.4 |
| D5 | A free strand's fields | Not written, so the graph input is unavailable and reads the type's default | Design §9.1 |
| D6 | The clock | The hub's: game time, or unscaled; a manual time for tests. Commands issued in `FixedUpdate` take the fixed time | Design §6 |
| D7 | When the step runs | The hub's `LateUpdate` at execution order 900, or earlier in the frame if a reader asks first | Design §6 |
| D8 | Schemas | Made in code and registered by name. The node names a registered schema; a *Fields* text (`pressure, world:vector3`) is the fallback for a schema the editor does not know | §5.5 |
| D9 | Request names | `channel:<channel>.<signal>;strand=<k>`, channel names without a dot, eleven reserved signal names | Design §9.1 |
| D10 | A graph that reads fewer strands than the channel has | Allowed, and reported as a problem on the target, because streams on the other strands are not seen | §5.4 |
| D11 | The scene-wide fallback | A hub marked *Scene default*, at most one per scene | Design §8 |
| D12 | Pointer pads | Two kinds: a collider seen by a camera, and a rectangle of the screen. Input through a provider interface, with an Input System provider and a scripted one | §5.8 |
| D13 | Collision streams | One per pair of bodies, from the first contact to the parting or a maximum length (2 s by default); the fixed fields are read at the first contact | §5.9 |
| D14 | Where demo code lives | Builders in `Unity/Assets/Editor/ControlChannels` (the default editor assembly, beside `ControlSignalsDemoUtility`, which they use); scripts that only a scene uses in `Unity/Assets/Scenes/ControlChannels/Demos` (`Sonosthesia.ControlChannels.Demos`); scene tests in `Unity/Assets/Tests/ControlChannels` | §5.10 |
| D15 | The node reference | In `Design.md` §9 and `Demos.md` of this section, not in the Control Signals `Manual.md` | §3 rule 9 |
| D16 | Checkpoints | Hand-over notes at M6 and M11, and the work goes on | §8 |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.channels*`,
   `Unity/Assets/Scenes/ControlChannels`,
   `Unity/Assets/Editor/ControlChannels`,
   `Unity/Assets/Tests/ControlChannels`, `Docs/ControlChannels`, the
   `testables` list and nothing else of `Unity/Packages/manifest.json`,
   and the lines about this section in the two `AGENTS.md` files.
2. **Control Signals is not changed in this phase.** If something
   cannot be done without changing it, stop: that is the answer to the
   phase's question, and the owner decides what follows. Reading its
   code and calling its public API is expected.
3. **The working tree holds other sections' uncommitted work**
   (Reactive Geometry Phase 7, Sound Phase 3). Do not edit, stage,
   revert or format it.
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
   test first shows that its meter sees a deliberate allocation.
6. **A number is recorded with its conditions**: the machine, the
   Unity version, windowed or headless, focus, strand count, the graph,
   the median and the range of at least five runs, the commit.
7. **The invariants of [Design](Design.md) §14 and of
   [`Unity/AGENTS.md`](../../Unity/AGENTS.md)** apply to every
   milestone. A test that passes while one is broken is a defect.
8. **Tests come with the code.** A milestone is not done while a rule
   it implements has no test. Tests named in §6 after a 1.x defect
   keep that name.
9. **Documents are part of each milestone.** Each has a **Docs**
   line. `Design.md` loses its **Not built** mark for what a milestone
   builds and is corrected against the code; `Demos.md` gains each
   scene when it exists; `Backlog.md` takes what a milestone leaves
   open, with the source "P1" and the milestone. This plan holds the
   plan, the log and the hand-over notes.
10. **Scenes are made by their builders** and have scene tests.
    Generated graphs follow the layout rules (Control Signals Design
    §15.5); every node, option and port has a tooltip (§15.6).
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

Commit `31c6246` on `dev` (2026-12-15), with uncommitted work of other
sections in the tree. `Unity/Packages` holds nine
`com.sonosthesia.*` packages, none of them for channels.
`Unity/Packages/manifest.json` holds Unity packages (among them
`com.unity.inputsystem` 6.7.0 and the physics module) and
`jp.keijiro.rtmidi`.

### 4.3 The code this phase stands on

Read on 2026-12-16. Paths are under
`Unity/Packages/com.sonosthesia.signals`.

- **Request sources** (`Runtime/Core/ControlSources.cs`).
  `IControlRequestSource.Resolve(in ControlRequestContext)` is called
  by `ControlSignalTarget.Bind` and on every rebuild, before the
  schema is read. The context gives `InputCount`, `GetInput(index)`
  and `Report(problem)`. `EventCapacity` sets the size of the
  binding's event queue (64 when 0 or less).
- **Pull sources.** `IControlFrameContributor.Contribute(binding)` is
  called at the start of every evaluation
  (`ControlSignalTarget.EvaluateInternal`). In Edit Mode a target with
  a pull source evaluates on every Editor tick.
- **Bindings.** `ControlSourceBinding.GetHandle(int entry)` gives the
  handle of a schema entry by index; `SetContinuous(handle, span)` and
  `AddEvent(handle, timeOffset, span)` write. An entry that is not
  written in an evaluation is unavailable. `RefreshSchema()` re-reads
  the schema and remaps; it does not call `Resolve` again
  (`ControlSignalTarget.OnBindingSchemaChanged`). The target's graph
  is public (`ControlSignalTarget.Graph`, with `InputCount` and
  `GetInput`), so a source can rebuild its own schema from it.
- **Request names** (`Runtime/Core/ControlRequestName.cs`):
  `TryParse`, `IsIn(name, namespace)`, `With(key, value)`,
  `ToString()`. The characters `% ; = |` are escaped.
- **Lanes** (`Runtime/Compilation/ControlLaneSet.cs`,
  `ControlGraphBuilder.Lanes.cs`). `AddInputLanes(names, keys, ...)`
  makes one node whose output carries one lane per name. At most 64
  lanes. `ControlLaneSet.Range(count)` gives the keys `0` to
  `count − 1`.
- **Source nodes** (`Editor/Graph/ControlSignalNodes.cs`).
  `ControlSourceNode` has `LaneKeys` and
  `TryDescribeOutput(port, lane, out ControlSourceOutput, out error)`;
  each connected port becomes one graph input per lane.
  `Xas2ElementsNode`
  (`com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs`) is the model
  for a node whose single port carries N lanes.
- **Events in the executor.** A port holds 8 events per frame by
  default and 32 at most; the earliest are kept and drops are counted.
- **Route groups** (`Runtime/Core/ControlSlots.cs`,
  `ControlRouteGroup`). Output names with `{i}` are paired, in lane
  order, with the direct children of a parent that have the slot.
- **The target** is `[ExecuteAlways]`, `[DefaultExecutionOrder(1000)]`,
  and evaluates in `LateUpdate`, at most once per frame in Play Mode.
- **Tooltips and layout.** `ControlNodeTooltipTests` and
  `ControlGraphLayoutTests` (in `Sonosthesia.ControlSignals.SceneTests`)
  find every `ControlNode` type in any package. The new nodes must
  pass them.
- **Allocation tests in Control Signals** use
  `GC.GetAllocatedBytesForCurrentThread` (for example
  `ControlSourceTests`, `ControlLaneTests`). By rule 5 they may prove
  nothing on this Editor. This phase does not change them; M0 records
  the finding for the Control Signals backlog through the owner.

## 5. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices that later work
depends on. Type and method names are proposals: keep them unless the
code gives a reason, and record a change. [Design.md](Design.md) holds
the reasons; this section holds what the milestones need beyond it.

### 5.1 The spike (M1)

A throwaway, in `Tests/Spikes` of the new core package (assembly
`Sonosthesia.Channels.Tests.Spikes`), kept afterwards as a record:

- A test-only class that implements `IControlRequestSource` and
  `IControlFrameContributor` over arrays: N strands, two float fields,
  a gate, a begin event.
- A graph made with `ControlGraphBuilder`: for each field
  `AddInputLanes` with names `channel:spike.<field>;strand=k`; a chain
  of ten operations per lane that includes `Smooth`, `Remap`, an
  `Envelope` on the begin event and a `Sample And Hold`; *Reduce*
  (max) to one output; outputs named with `{i}`; a route group to N
  cubes with a `TransformControlSlot`.
- Checks: each lane carries its strand's value; a begin with an offset
  of −5 ms triggers the envelope 5 ms early; the same script at 30 and
  at 120 frames per second gives the same envelope times; 0 bytes per
  evaluation (rule 5).
- Cost: microseconds per `Evaluate` at 8, 16 and 64 strands, with all
  strands live and with none live (rule 6).

**The gate.** If lanes cannot carry a channel without a change to
Control Signals, stop and report to the owner (rule 2). If they can,
record the numbers in `Design.md` and go on.

### 5.2 The table (M2, M3)

As [Design](Design.md) §4 to §7. Plain C#, in
`Runtime/Core` of `com.sonosthesia.channels`, with no `MonoBehaviour`
and no read of `UnityEngine.Time`.

- `ChannelSchema`, `ChannelField`, `ChannelFieldHandle`,
  `ChannelSchemas` (the registry), `ChannelFieldMode`.
- `ControlChannel`: constructed from a name, a schema and
  `ChannelSettings` (capacity 1 to 64, policy, ranking field, tail,
  pending capacity, default 2 × capacity).
- `StreamId`, `StrandState`, `StrandPhase`, `StreamEndReason`,
  `StrandEvent`, `ChannelCounters`.
- `ChannelWriter`, a struct that holds the channel and an owner tag;
  `EndAll` ends the streams that this writer began.
- `IChannelListener`.

Rules the tests pin down:

| Rule | Test idea |
| --- | --- |
| Begins and ends apply in time order, ties in arrival order | Commands issued out of order |
| A fixed field takes the values set in the frame of the begin; later writes are ignored and counted | |
| A stream that begins and ends in one frame gives a `begin` and an `end`, in order, and the gate never reads 1 | The collision case |
| A zero tail frees the strand in the step of its end | |
| A strand whose tail is cut is counted | |
| `Steal Oldest` and `Steal Lowest` end the victim with `Stolen` at the time of the new begin | |
| A refused begin never becomes live; writes to it do nothing | |
| An end for a live stream always applies, even with the pending list full | 1.x: notes that stick |
| `EndAll` leaves no live stream of that writer | 1.x defects 8 and 13 |
| The same identifier is never issued twice | 1.x defect 5 |
| A reader added after a begin finds the stream in `Strands` | 1.x: streams in flight not replayed |
| Stepped at 30 and at 120 frames per second, the same commands give the same event times | |
| A step with no command allocates 0 bytes; so does a step with N begins, N sets and N ends after warm-up | Rule 5 |

### 5.3 The hub (M4)

`ControlChannelHub`, `[ExecuteAlways]`, `[DefaultExecutionOrder(900)]`,
in `Runtime/Unity`.

- Serialized: a list of declarations (name, schema name, strands,
  policy, ranking field, tail), the clock (game or unscaled), *Scene
  default*.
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
  `SourceLost` ([Design](Design.md) §5.5).
- `Problems`: duplicate names, an unknown schema, a second scene
  default, names asked for and not found.
- The Inspector (UI Toolkit, in the Editor assembly): the declarations,
  and per channel the live table of [Design](Design.md) §13, refreshed
  while playing. It is checked by building it from code and reading
  its elements.

### 5.4 Channel Signals (M5)

`ChannelSignals`, `[ExecuteAlways]`,
`[RequireComponent(typeof(ControlSignalTarget))]`, with no serialized
reference.

- `OnEnable` binds to the target on its object; `OnDisable` disposes
  the binding.
- `Resolve`: for each graph input with `ControlRequestName.IsIn(name,
  "channel")`, parse, split the signal at its dot, find the channel
  from this transform, and build an entry: the schema descriptor named
  exactly as the input, the channel, the field handle or the built-in
  signal, the strand, the payload field. Report, through
  `context.Report`: a name that does not parse; a channel that is not
  found (with the names within reach); a field the schema lacks (with
  its fields); a kind or type that differs; a strand beyond the
  capacity; a graph that reads fewer strands than the channel has
  (D10).
- `EventCapacity`: four times the number of claimed event entries, at
  least 64.
- `Contribute`: `EnsureStepped` on each hub in use; then, per entry,
  `SetContinuous` for a strand that is live or released (a free strand
  is not written, D5) and for channel-wide signals; then the frame's
  `Begun` and `Ended` through a table from strand to handle, with
  their offsets.
- When `ControlChannelHub.Version` changes, resolve again:
  `RefreshSchema` does not call `Resolve` (§4.3), so the component
  rebuilds its entries from the target's graph itself and then
  refreshes, or disposes its binding and binds again. M5 takes the
  cheaper one that is correct and records it.
- Helpers for graphs made in code: `ChannelRequestNames` (the
  canonical names) and an extension of `ControlGraphBuilder` that adds
  one field of a channel as N input lanes.

### 5.5 The nodes (M6)

In `Editor/Graph` of the core package, category *Channels*, each
`[UseWithGraph(typeof(ControlSignalGraph))]` and wide (a text option).

**Channel Strands** (`ChannelStrandsNode : ControlSourceNode`)

| Option | Type | Meaning |
| --- | --- | --- |
| Channel | text | The channel's name |
| Schema | text | A registered schema name. Its fields become the ports |
| Fields | text | Used when *Schema* is empty: `name` or `name:type`, separated by commas (D8) |
| Strands | int, 1 to 64 | The number of lanes; normally the channel's capacity |
| Begin Payload | text | A float field whose value is the payload of `Begin`; empty gives 1 |

Ports: one per field (continuous, the field's type), then `Gate`,
`Active`, `Age`, `Release` (continuous float), `Begin`, `End` (event
float). `LaneKeys` is `ControlLaneSet.Range(Strands)`. A schema name
that is not registered is a node error that names the registered ones.

**Channel Count** (`ChannelCountNode : ControlSourceNode`): option
*Channel*; ports `Count`, `Refused`, `Stolen` (continuous float),
`Begun`, `Ended` (event float). One lane.

Both follow the tooltip rules (a `Description`, `WithTooltip` on every
option and port) and must pass `ControlNodeTooltipTests` and
`ControlGraphLayoutTests`.

### 5.6 The sequencer (M7)

`ChannelSequencer`, in the core package: a source that plays an
authored list.

- Serialized: the channel name; a list of steps (start time, length,
  and a value per field of the schema, edited as a row of floats);
  the loop length (0 plays once); *Play On Enable*.
- It issues each begin and end with the exact offset of its time
  within the frame, so that its events do not depend on the frame
  rate. A test shows the same event times at 30 and 120 frames per
  second.
- `Configure(...)` for builders and tests. It has no reference to
  anything.
- Not ported from 1.x: pushing a cold observable per element
  ([study](Done/Preliminary.md) §3.1).

### 5.7 One object per stream (M8)

- `StrandPool`: a prefab and a count. *Rebuild* (a context menu, and
  `Configure` for builders) makes the children at edit time, named
  `Strand 00` onwards, so that a route group with *Children* resolves
  when the target rebuilds. It warns when its count differs from the
  capacity of the channel it is used with (a field for the channel
  name, used only for that check).
- `StrandPresenceSlot`: a slot component (`IControlSlotTarget`,
  `IControlSlotWriter<float>`) with one slot, `strand.active`. Above
  0.5 it shows a list of renderers and child objects; below, it hides
  them. It never deactivates the object that holds the slot
  components, and it hides everything at rest, in Edit Mode included.
- No code here knows a channel: the pool is plain children, and the
  graph does the rest (`Active` to `strand.active/{i}`).

### 5.8 The pointer source (M9)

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

### 5.9 The collision source (M10)

- `CollisionChannelSource`, on a rigid body or a collider: the channel
  name, a minimum impulse, a maximum length (D13).
- A stream per other collider, keyed by the collider's instance
  identifier, never by the `Collision` object, which Unity reuses
  (1.x defect 9). It begins in `OnCollisionEnter`, updates
  `relativeVelocity` and `force` in `OnCollisionStay`, and ends in
  `OnCollisionExit`, at the maximum length, or when either object is
  disabled.
- `source` and `actor` are instance identifiers in this phase; Phase 2
  replaces them with endpoint identifiers.
- Issued in the physics step, so the stamps are fixed times
  ([Design](Design.md) §6). A test with `Physics.Simulate` checks the
  offsets.

### 5.10 The scenes (M11)

Under `Unity/Assets/Scenes/ControlChannels/Phase1`, each made by a
builder in `Unity/Assets/Editor/ControlChannels`
(**Sonosthesia > Control Channels > Phase 1 > ...**), with its graph
built from code through `ControlSignalsDemoUtility`.

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Sequencer Lamps` | A sequencer plays a loop of overlapping streams on a channel of 8 strands. One graph: an *Envelope* on `Begin` per strand, a colour from the `pitch` field, `Reduce` (max) to a bar, `Count` to a number. A strand pool of 8 lamps | Scene test with a manual clock: lamp `k` follows strand `k`; the bar equals the maximum; exact event times |
| `2 Pointer Pad` | A pad. Each pointer is a stream: a pooled marker at `world`, its size from `speed`, a line from `startWorld` to `world`. A scripted pointer plays three fingers when no one touches it | Scene test with the scripted provider: three markers, the lines start where the fixed field says |
| `3 Collisions` | Balls fall on a floor. Each collision is a short stream with a tail of 0.4 s: a particle burst at `point`, a flash scaled by `impulse` | Play Mode test: bursts counted equal collisions counted; no stream live after the balls rest |
| `4 Limits` | Three channels of 4 strands fed by the same sequencer, which asks for 6 at once: *Refuse*, *Steal Oldest*, *Steal Lowest*. The counters are on screen | Scene test: the counters match values worked out by hand |
| `5 Listener` | A consumer written in code against `IChannelListener`: a trail per stream, faded over the tail | Scene test: one trail per begin, none left after the tails |

A scene's builder names the folder in one constant
(`ControlChannelsDemoUtility.SceneRoot`). The tests open the scenes
additively, as `ControlSignalsSceneDriver` does.

## 6. Milestones

Each lists what to build, the machine checks, and the documents to
update. "Core checks" means: the core test assembly passes, the
allocation tests show 0 bytes with a meter that was shown to work
(rule 5), and `git status` shows nothing changed outside rule 1.

### Stage A: ground

#### M0: start of phase

- `unity status`; the git commit; whether the tree holds other
  sections' work.
- Run the Control Signals assemblies of
  [`Unity/AGENTS.md`](../../Unity/AGENTS.md) and record the counts:
  they are the baseline that this phase must not change.
- Check §4.3 against the code, item by item, and correct §5 where it
  no longer fits. List every correction in the log.
- Record, for the owner, that the Control Signals allocation tests use
  a counter that rule 5 calls unreliable. Do not change them.

**Docs:** `Backlog.md`: the first item names this plan as in progress.
`Overview.md`: the phase table shows Phase 1 in progress.

#### M1: the idea, by hand

§5.1.

Checks: those of §5.1; the gate. The numbers, with their conditions.

**Docs:** `Design.md`: a new subsection in §17 or §18 with the
measured cost and the answer to the phase's question so far.
`Backlog.md`: anything found.

### Stage B: the table

#### M2: package, schema, table, life cycle

Create `com.sonosthesia.channels` (package.json at 2.0.0, depending on
`com.sonosthesia.signals` 2.0.0; the three assemblies; `testables`).
New package folders need a resolve
([`Unity/AGENTS.md`](../../Unity/AGENTS.md), "New package folders").
Build §5.2 without the step's time ordering and listeners: schema,
registry, channel, writer, admission, counters.

Checks: the rules of §5.2 that do not need time; schema validation
(reserved names, duplicate names, an unknown value type); core checks.

**Docs:** `Design.md` §3 (the core package exists), §4, §5.

#### M3: the step

Time ordering, offsets, tails, `ExtendTail`, the frame's events,
listeners and their order, `EndAll`.

Checks: every row of the table in §5.2; core checks.

**Docs:** `Design.md` §5.4, §5.5, §6, §7.

#### M4: the hub

§5.3.

Checks: resolution through nested hubs, a prefab instantiated twice
(each instance finds its own hub), the scene default, a disabled hub;
each problem of §5.3 reported once; a changed declaration ends streams
with `Reset`; the version number; the Inspector built from code shows
one row per strand and the counters of a channel driven by a test;
core checks.

**Docs:** `Design.md` §8, §13.

### Stage C: the graph

#### M5: Channel Signals

§5.4.

Checks, with graphs made in code:

- Every signal of [Design](Design.md) §9.1, per strand and
  channel-wide, against the table.
- A free strand's field input is unavailable; `gate`, `active` and
  `count` are written.
- Event offsets reach the executor unchanged; a strand that turns over
  in one frame carries `end` then `begin`.
- Each problem of §5.4 appears in `target.Problems`, once, and the
  other inputs still work.
- Hub, source and target enabled in each of the six orders: the same
  outputs after two frames.
- A hub enabled after the target: the inputs resolve on the next
  frame.
- Edit Mode: the names resolve, the problems show, the inputs are
  unavailable.
- 0 bytes per evaluation with 16 strands, five fields, events every
  frame.
- `git diff --stat` on the signals packages is empty (**Done when**
  1).

**Docs:** `Design.md` §9.1.

#### M6: the nodes

§5.5.

Checks: a graph asset made from code with *Channel Strands* compiles
to the inputs M5 expects (names, kinds, types, lane order); each port
type follows the schema; the *Fields* fallback; an unknown schema is a
node error; `ControlNodeTooltipTests` and `ControlGraphLayoutTests`
pass with the new nodes; the Control Signals assemblies still pass
with the counts of M0.

**Hand-over note** (checkpoint): a ten-line example of a script that
writes a channel, and how to read it in a graph.

**Docs:** `Design.md` §9.1 (the nodes as built). `Demos.md`: a short
"how to use a channel in a graph" section.

### Stage D: sources and instances

#### M7: the sequencer

§5.6.

Checks: event times equal the authored times at 30 and 120 frames per
second; a loop; disabling ends the streams with `SourceLost`; core
checks.

**Docs:** `Design.md` §10.4.

#### M8: the strand pool

§5.7.

Checks: *Rebuild* makes the children and a route group resolves N
routes; presence hides at rest and in Edit Mode, shows while `active`
is 1, never deactivates the slot holder; 0 bytes per write.

**Docs:** `Design.md` §11.2.

#### M9: the pointer source

Create `com.sonosthesia.channels.interaction`. §5.8.

Checks, with the scripted provider: one stream per pointer; the fixed
fields hold the start; `position` and `world` follow; leaving the pad
under each option; disabling the source ends the streams; `age` is
right in the first frame; three pointers at once on a channel of two
strands under each policy. The Input System provider is compiled and
its mapping from devices to samples is tested with the Input System's
test fixture if that assembly is available; otherwise say that it was
not run.

**Docs:** `Design.md` §3, §10.4.

#### M10: the collision source

§5.9.

Checks, with `Physics.Simulate`: one stream per pair; the key survives
Unity's reuse of `Collision` (two simultaneous contacts stay two
streams); the end at parting and at the maximum length; offsets equal
the physics step times; disabling either object ends the stream.

**Docs:** `Design.md` §10.4.

### Stage E: scenes, numbers, close

#### M11: the scenes

§5.10. The builders, the five scenes, the scene tests and the Play
Mode test of `3 Collisions`.

Checks: the tests of the table in §5.10; a Game view capture of each
scene, opened and described (rule 12); no problem on any target or
hub; no warning or error in the Console while a scene plays for ten
seconds.

**Hand-over note** (checkpoint): what to open, and what to try with a
mouse and a touch screen.

**Docs:** `Demos.md`: each scene, as the structure asks (path, how to
build and run, what it shows, what it needs, how it was last checked).

#### M12: the numbers

Repeat M1's cost measurement on the real implementation, with the
graph of `1 Sequencer Lamps` at 8, 16 and 64 strands, all live and
none live; the step alone; `Contribute` alone; 0 bytes over 1000
frames of each scene's script.

**Docs:** `Design.md`: the measured costs, beside M1's; §17 (the cost
of idle strands, which Phase 2 M5 decides on).

#### M13: phase report and close-out

Write the phase summary at the top of §9: what was built, each **Done
when** criterion with its evidence, each owner check and its state,
deviations, and what Phase 2 should reconsider.

**Docs** (the repository's `AGENTS.md`, rule 3, in the same change):

- move this plan to `Done/`, keeping its name; fix every link to it
  (search the repository for `Phase1-StreamsAsLanes`);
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
| M0 | Confirm or change the defaults D1 to D16 (§2.2) |
| M4 | Look at the hub's Inspector while a scene plays: is the live table readable; is one row per channel the right way to declare them |
| M6 | Open a generated graph in the Graph Toolkit window: are *Channel Strands* and its ports readable; is typing the channel and schema names acceptable |
| M11 | `2 Pointer Pad` with a mouse, then on a touch screen with several fingers: does each finger keep its marker; do the lines start where the finger did |
| M11 | `3 Collisions`: do the bursts match what is seen |
| M11 | `4 Limits`: are the three policies the ones wanted, and are their names right |
| M13 | Judge the front end against the 1.x set-up it replaces: the number of components, and whether the mapping can be read in one place |

## 8. Working method and hand-over

- **Starting.** Read §9 for the first milestone not marked done.
  Follow rule 4 for the Editor.
- **Order.** Milestones run in order, except: M7 and M8 may be built
  at any point after M5; M9 and M10 in either order.
- **Checkpoints** (D16). At M6 and M11, write the hand-over note and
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
2 and 3 were written on that day, after the owner answered the
questions of §2.1. The defaults of §2.2 are not confirmed. No Editor
was opened and no code was run for this plan: §4.3 comes from reading
the code at `31c6246`.
