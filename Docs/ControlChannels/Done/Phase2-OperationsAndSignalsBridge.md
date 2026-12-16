# Control Channels - Phase 2: Operations, and the Bridge to Control Signals

Implementation plan for the second phase of Control Channels. It has
two halves that do not depend on each other. In the core: operations
that shape streams and decide which streams exist (map, envelope,
smooth, admit, merge, split). In a new, optional package: the bridge
through which a channel reaches a Control Signals graph, with no
change to that library.

**Status: built and finished on 2026-12-16 (M0 to M12); the summary is
at the top of §9.** Planned the same day, after
[Phase 1](Phase1-ChannelCore.md) finished. It was written before
Phase 1 was built, against the design and not against code: M0
corrects it. This plan replaces `Phase2-StrandsAndInteraction.md`,
written earlier the same day and never started ([Design](../Design.md)
§20.2; the earlier text is in git at `05cffa0`). What that plan built
by changing Control Signals (state that starts with a stream, an
envelope held by a gate, the One Euro filter) is built here as
operations of the core; its interaction layer is now
[Phase 3](../Phase3-InteractionAndR3.md).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](../Design.md), as Phase 1 left it. Sections 9 and 12 are
  what this phase builds.
- The Phase 1 plan and its log (in `Done/` once it is finished): its
  rules, its measured costs and its deviations.
- For stage C only, Control Signals
  [Design](../../ControlSignals/Design.md): §9 (sources, bindings,
  request sources), §10 (the target, route groups, slots, clocks),
  §8 (time and discontinuities), §5.4 (lanes), §15.3 and §15.6 (the
  recipes for a source and for node tooltips); and
  [`Unity/AGENTS.md`](../../../Unity/AGENTS.md) for that library's
  invariants. This phase calls that code and does not change it.
- [Done/Preliminary.md](Preliminary.md) §2.2 (the 1.x parts) and
  §3.5. A log, not the design.

## Contents

1. [What phase 2 delivers](#1-what-phase-2-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 2 delivers

After Phase 1 a stream reaches an object, with the raw fields its
source measured. Nothing sits between: no touch position becomes a
pitch, no stream has an envelope, no two channels become one. And the
ready-made slots of Control Signals (materials, lights, physics,
deformers) are out of reach. This phase adds both, each on its own
side of the line between the two libraries.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline after Phase 1, and this plan corrected against the code | M0 |
| B | Operations in the core: the base and the order of the step, *Map*, *Envelope*, *Smooth*, *Admit*, *Merge*, *Split* | M1 to M5 |
| C | The bridge: spikes with a gate, the package, *Channel Signals* and its two nodes, *Stream Signals* and its node | M6 to M9 |
| D | Seven demo scenes, the measurements, the close | M10 to M12 |

**Done when:**

1. A mapping from a pad to a set of lamps, with a pitch fixed at the
   touch and an envelope held for as long as the finger stays, is set
   up with hub rows and operation components and no code (M2, M3,
   M10).
2. A stateful operation starts each stream from that stream's own
   values, and every operation gives the same output event times at 30
   and at 120 frames per second (M2 to M5).
3. Derived streams keep the parent, the times and the end reason of
   the streams they follow (M1).
4. A channel drives Control Signals slots in the three forms of
   [Design](../Design.md) §12, and `git diff` shows no change under
   `Unity/Packages/com.sonosthesia.signals*` (M7 to M9, M12).
5. With `com.sonosthesia.channels.signals` removed from the manifest,
   every other channels assembly compiles and passes (M12).
6. Seven scenes are built by their builders and pass their tests
   (M10).

Not in phase 2, and not to be started: any change to a signals
package; a signal graph that writes a channel; a reset per lane, a
channel port or any other notion of a stream inside the signal graph;
operation parameters driven by signals or by channels; *Delay* and
*Arpeggio*; endpoints, touch, XR, R3 (Phase 3); MIDI (Phase 4); a
graph of channels (Phase 5).

1.x features this phase ports ([Design](../Design.md) §18): the static
and dynamic extractors and the processors (as *Map*); the *Hold* and
*Pulse* envelopes and the One Euro filter; `ChannelLink` and its
mappers; `ChannelMerger`, `ChannelDispatcher`; gates on a value (as
*Admit*); `Trigger` accumulation and `ChannelCountSignal`,
`TriggerAffordance`, `PeakAffordance`, `SchedulerAffordance` (through
the bridge).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

As Phase 1 §2.1. Those that shape this phase:

| Question | Decision |
| --- | --- |
| Channels and Control Signals | **Completely separate.** Each has its own operators. Stage B builds the operators of channels, in the core |
| A bridge | **Yes**: an optional package, the only one that depends on both, after the pattern of `com.sonosthesia.procgeo.signals`. Control Signals is not changed for it |
| What comes first | **The core, in code and components.** The operations of this phase are components; a graph is Phase 5 |
| The number of strands | **Dynamic growth.** Operations and the bridge follow a table that grows |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | What an operation is | A component that names input channels and an output channel, run by the hub inside its step. A derived channel is an ordinary row of the hub | §5.1 |
| D2 | Who may write a channel | One operation, or any number of sources, not both | §5.1 |
| D3 | Writes during the tail | The writer of a channel may set changing fields until the strand is freed, so that an envelope's release is seen | §5.1 |
| D4 | Operation parameters | Constants | §5.1 |
| D5 | What *Map* can express | Per output field: a source (a field or one component of it, a built-in value, a constant), a range, a curve, a step, a gradient when the output is a colour; at the begin or all through. No expression language | §5.2 |
| D6 | *Envelope* | Two modes, *Hold* and *Pulse*; the level is a function of the begin and end times; the output's tail covers the release | §5.3 |
| D7 | *Smooth* | One Euro by default, a time constant as the other choice; the filter starts at the stream's first value | §5.4 |
| D8 | Limits and delays | A limit is a *Map* with no assignment into a channel with a lower maximum. *Delay* is not built ([Backlog](../Backlog.md)) | §5.2 |
| D9 | The forms of the bridge | Three: a channel summarised into one target; the first K strands as lanes; a target per pooled object, fed by its stream | Design §12 |
| D10 | Request names | `channel:<channel>.<signal>[;reduce=][;strand=][;payload=]` and `stream:<signal>` | Design §12.2, §12.3 |
| D11 | Types across the bridge | Float, Vector2, Vector3, Quaternion and Color to the signal types of the same names; `Id` to float | §5.7 |
| D12 | When the public API is not enough | The bridge goes without, the limit is stated, and the need is written in `Backlog.md` §8 for the owner | §3 rule 2 |
| D13 | Where the bridge's nodes are documented | In `Design.md` §12 and `Demos.md` of this section, not in the Control Signals `Manual.md` | §3 rule 9 |
| D14 | Builders of the bridge scenes | They call `ControlSignalsDemoUtility` to make graphs, and do not edit it | §5.10 |
| D15 | Checkpoints | Hand-over notes at M5, M9 and M10, and the work goes on | §8 |

## 3. Rules

The rules of Phase 1 §3 apply, with these changes and additions.

1. **Work only on** the channels packages, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, the `testables` list
   of the manifest, and the lines about this section in the two
   `AGENTS.md` files.
2. **Control Signals is not changed**, in any file, for any reason. In
   stage C its code is read and its public API is called. If the
   bridge cannot do something with that API, it does not do it: state
   the limit in `Design.md` §12 and §19, and write the need in
   `Backlog.md` §8 (D12). Do not make a member public, add an
   interface or add an extension point in a signals package.
3. **Only the bridge package refers to Control Signals.** Stage B
   uses no other Sonosthesia package. `ChannelsDependencyTests` runs
   in every milestone.
4. **An operation has a frame-rate test**: the same input commands
   stepped at 30 and at 120 frames per second give the same output
   event times and, for *Envelope*, the same levels at the same times.
5. **An operation has a new-stream test**: two streams in turn on one
   strand, far apart in value; the second starts from its own values.
6. **The Control Signals tests still pass with their counts.** Stage C
   runs that library's assemblies and scene tests before M6 and after
   M9. The bridge's nodes are found by `ControlNodeTooltipTests` and
   `ControlGraphLayoutTests` and must pass them.
7. **Facts marked [memory]** were not checked by the planner. Confirm
   each before relying on it, and record what was found.

## 4. Environment and starting point

### 4.1 Environment

As Phase 1 §4.1.

### 4.2 What Phase 1 is expected to leave

M0 checks each row against the code and corrects §5 where Phase 1
built something else.

| Phase 1 | What this phase expects | If it is not so |
| --- | --- | --- |
| M2, M3: the table | `ActiveStrands`, `StreamView`, `Parent` on a begin, `ExtendTail`, `OnCapacityChanged`, `OnStepped` | Add what is missing to the core, with tests |
| M4: the hub | It steps a list in order; rows may add fields to a schema; a version number tells components to resolve again | M1 changes the hub either way |
| M5: the stream pool | `IStreamHandler`; an object per stream, inactive when free | The bridge's *Stream Signals* is a handler |
| M6: the sequencer | A deterministic source for tests | As built |
| M10: the numbers | The cost of the step at three capacities | Measure them in M0 |
| Rule 5 of Phase 1 | An allocation meter that works in this Editor, in the core tests | Copy the technique again |

### 4.3 The Control Signals code the bridge stands on

Read on 2026-12-16 at `31c6246` by the planner of the first design,
and carried over; `ControlSignalTarget`'s public members were read
again at `05cffa0`. Paths are under
`Unity/Packages/com.sonosthesia.signals`. M6 checks each item.

- **Request sources** (`Runtime/Core/ControlSources.cs`).
  `IControlRequestSource.Resolve(in ControlRequestContext)` is called
  by `ControlSignalTarget.Bind` and on every rebuild, before the
  schema is read. The context gives `InputCount`, `GetInput(index)`
  and `Report(problem)`. `EventCapacity` sets the size of the
  binding's event queue (64 when 0 or less).
- **Pull sources.** `IControlFrameContributor.Contribute(binding)` is
  called at the start of every evaluation. In Edit Mode a target with
  a pull source evaluates on every Editor tick.
- **Bindings.** `ControlSourceBinding.GetHandle(int entry)` gives the
  handle of a schema entry by index; `SetContinuous(handle, span)` and
  `AddEvent(handle, timeOffset, span)` write. An entry that is not
  written in an evaluation is unavailable. `RefreshSchema()` re-reads
  the schema and remaps; it does not call `Resolve` again. The
  target's graph is public (`ControlSignalTarget.Graph`), so a source
  can rebuild its own schema from it.
- **Request names** (`Runtime/Core/ControlRequestName.cs`):
  `TryParse`, `IsIn(name, namespace)`, `With(key, value)`,
  `ToString()`. The characters `% ; = |` are escaped.
- **Lanes** (`Runtime/Compilation/ControlLaneSet.cs`,
  `ControlGraphBuilder.Lanes.cs`). `AddInputLanes(names, keys, ...)`
  makes one node whose output carries one lane per name. At most 64
  lanes.
- **Source nodes** (`Editor/Graph/ControlSignalNodes.cs`).
  `ControlSourceNode` has `LaneKeys` and
  `TryDescribeOutput(port, lane, out ControlSourceOutput, out error)`;
  each connected port becomes one graph input per lane.
  `Xas2ElementsNode` (`com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs`)
  is the model for a node whose port carries N lanes.
- **Events in the executor.** A port holds 8 events per frame by
  default and 32 at most; the earliest are kept and drops are counted.
- **The target** (`Runtime/Core/ControlSignalTarget.cs`) is
  `[ExecuteAlways]`, `[DefaultExecutionOrder(1000)]`, and evaluates in
  `LateUpdate`, at most once per frame in Play Mode. Public:
  `Bind(source)`, `SetGraph`, `Rebuild()`, `Evaluate()`,
  `Evaluate(in ControlFrameHeader)`, `RequestEvaluation()`,
  `ReportProblem`, `Problems`, `TryGetOutput<T>(name)`.
- **Discontinuities.** A frame header carries a `ControlDiscontinuity`
  (among them `Reset`), and a discontinuity resets the state of every
  operation (Control Signals Design §8.1). Push sources hand a header
  to the target with `binding.Submit(header)`.
- **Route groups** pair output names that hold `{i}` with the children
  of a parent, in lane order.
- **Tooltips and layout.** `ControlNodeTooltipTests` and
  `ControlGraphLayoutTests` find every `ControlNode` type in any
  package.

## 5. Design fixed for this phase

As Phase 1 §5: names are proposals, and anything not stated is the
implementer's choice, recorded when later work depends on it.

### 5.1 The operation base and the order of the step (M1)

In `Runtime/Operations` of the core ([Design](../Design.md) §9.1, §9.3).

- `ChannelOperation`, an abstract component: its input channel names,
  its output channel name, `Problems`. It resolves its channels
  through the hub from its own transform and registers with that hub.
  It has no serialized reference.
- **The hub's step** becomes: build, when the hub or its operations
  change, an ordered list of channels and operations (an operation
  after every channel it reads, the channel it writes after it); then
  each frame walk the list. A cycle is reported on the hub and on the
  operation that closes it, which then reads its input as it was in
  the last frame.
- **One writer kind per channel** (D2): a channel that an operation
  writes and that a source also asks a writer for is a problem on
  both.
- `FollowOperation`, the base of *Map*, *Envelope* and *Smooth*: for
  each stream of the input, one stream of the output.
  - At an input begin it begins an output stream with the same offset
    and the input stream as `Parent`; at an input end it ends it with
    the same reason and offset.
  - It keeps, per input strand, the output stream's identifier and
    whatever state the operation needs, in arrays that grow at
    `OnCapacityChanged`.
  - The output channel admits by its own rules. A begin it refuses
    leaves the input stream with no output; a stream it steals is
    ended there and the follower stops writing it. Both are that
    channel's counters.
  - Enabled while input streams are in flight, it begins an output
    stream for each. Disabled, it ends every stream it began with
    `SourceLost`.
- **Writes during the tail** (D3): the core lets the writer of a
  channel set changing fields of a released stream until its strand
  is freed. Check that Phase 1 built it so; if it restricted writes to
  live streams, lift that here with a test.
- `StreamView` gains what operations need if Phase 1 left it out:
  a field by handle as a span, the built-in values, the event offsets
  of the begin and the end.

Tests: the order with a chain of three operations and with two
operations that read one channel; a cycle; D2; a follower's parents,
times and reasons; refusal and steal on the output; enabling late;
disabling; growth of the input while the follower runs; 0 bytes per
frame.

### 5.2 Map (M2)

`ChannelMap : FollowOperation`. A list of assignments:

| Property | Meaning |
| --- | --- |
| Output | A field of the output schema, or one component of it (`position.x`) |
| Source | *Field* (a field of the input, or one component), *Built-in* (`age`, `release`, `gate`, `active`) or *Constant* |
| From, To | Two ranges: the source is taken from the first to the second. Optional |
| Clamp | Whether a value outside *From* is held at its ends |
| Curve | An `AnimationCurve` over the normalised value. Optional |
| Step | Rounds the result to a multiple (1 for a semitone). 0 for none |
| Gradient | When the output is a colour and the source a float: the colour along a gradient |
| When | *At Begin*, or *Always*. A fixed output field takes its value at the begin whatever this says |

- An output field with no assignment copies the input field of the
  same name and type, and otherwise keeps its default.
- A multi-component field is copied whole when source and output have
  the same type and no range is set.
- A final output field is assigned at the end.
- With no assignment at all, *Map* copies what matches. Into a channel
  with a lower maximum this is a limit (D8), and the test for it is
  named after the 1.x `TouchNode` limits.

Tests: each property against values worked out by hand; a fixed
output holds while its source moves (the pitch of a touch); a
component in and a component out; the copy by name; a final field;
rules 4 and 5.

### 5.3 Envelope (M3)

`ChannelEnvelope : FollowOperation`. It writes one float field of the
output, named by *Field* (`level` by default; the output row adds it
with *Added Fields*).

| Property | Meaning |
| --- | --- |
| Mode | *Hold*: attack, decay, sustain while the stream lives, release after its end. *Pulse*: attack and decay from the begin, whatever the length |
| Attack, Decay, Release | Seconds |
| Sustain | The level held, 0 to 1 (*Hold*) |
| Scale | Optional: a float field of the input, read at the begin, that multiplies the level (a velocity) |

- The level is computed from the begin time, the end time and the
  level at the end, each with its offset within the frame, so the same
  stream gives the same curve at any frame rate.
- At the input's end the operation lengthens the output stream's tail
  to cover what is left: the release in *Hold*, the rest of the pulse
  in *Pulse*. It goes on writing the level until the strand is freed
  (D3).
- An end during the attack releases from the level reached.
- Other fields are copied as *Map* does with no assignment.

Tests: each stage against values worked out by hand; an end during
the attack; a stream shorter than a frame in each mode; the output is
freed when the level reaches 0 and not before; the scale; rules 4 and
5.

### 5.4 Smooth (M4)

`ChannelSmooth : FollowOperation`. It filters the changing fields
named in *Fields* and copies the rest.

- *One Euro*: the adaptive low-pass filter of Casiez, Roussel and
  Vogel (2012) **[memory]**: read the paper or a permissively licensed
  implementation before writing it, and name the source in the file.
  Parameters: *Minimum Cutoff*, *Beta*, *Derivative Cutoff*.
- *Time Constant*: an exponential filter with one parameter in
  seconds.
- Both integrate with the hub's time step, hold on a frame with no
  time, apply per component, and start at the stream's first value.
- A quaternion field is not filtered in this phase; naming one is a
  problem.

Tests: a step input settles; a noisy still input is smoothed more than
a fast move (One Euro); rules 4 (within a tolerance that the test
states, since a filter integrates per frame) and 5.

### 5.5 Admit, Merge, Split (M5)

`ChannelOperation` subclasses that decide which streams exist. Each
keeps the times of what it passes on and sets `Parent`.

| Operation | Properties |
| --- | --- |
| `ChannelAdmit` | One input, one output. Any of: a float field within a range at the begin; a probability with a seed; every n-th begin. A begin that is not admitted is counted by the operation |
| `ChannelMerge` | Several inputs, one output. Output fields are matched to input fields by name and type; an input that lacks a field leaves its default. An *Origin* option writes the index of the input into an `Id` field |
| `ChannelSplit` | One input, several outputs. *In Turn*, *Random* (seeded), or *By Field*: a list of ranges of a float field, one per output (a keyboard split) |

Tests: each rule against streams worked out by hand; the same seed
gives the same choices; a stream admitted or routed at its begin stays
where it is until its end, whatever its fields do later; parents kept;
rules 4; disabling ends what it began; 0 bytes per frame.

### 5.6 The bridge's spikes (M6)

In a spike test assembly of the new package
(`Sonosthesia.Channels.Signals.Tests.Spikes`), kept afterwards as a
record. Each answers one question with the public API of Control
Signals as it is.

| # | Question | If the answer is no |
| --- | --- | --- |
| K1 | Can a component bound to a target claim requests in a namespace and write continuous values and events with their offsets each evaluation, with 0 bytes, from a channel whose table grows while it runs? | Stop stage C and report to the owner. Stage B and the rest of the section do not depend on it |
| K2 | Can a source bound to a target make that target reset the state of its graph at a chosen evaluation, with 0 bytes? Candidates: `Evaluate(in header)` with a header whose discontinuity is `Reset`; `Submit` of such a header | *Stream Signals* is built without it: state carries over when a pooled object is given a new stream. State the limit and write the need in `Backlog.md` §8 |
| K3 | What do 8, 64 and 256 targets that share one compiled graph of about ten operations cost per frame and in memory, and does an inactive object's target cost nothing? | Record the numbers. If the cost per target is out of proportion, say so and ask the owner before M9 |
| K4 | Does a `ControlSourceNode` in an editor assembly of another package appear in the graph editor, compile, and pass the tooltip and layout tests? (The XAS 2 nodes suggest yes.) | The bridge ships no nodes: graphs name the requests in ordinary Input nodes, and builders use a helper |

Record each answer in this plan's §5 and in `Design.md` §12 before M7.

**Answers (M6, 2026-12-16)**, from `BridgeSpikeTests` in
`com.sonosthesia.channels.signals/Tests/Spikes`:

| # | Answer |
| --- | --- |
| K1 | **Yes.** A request source bound to a target claims `channel:notes.count` and `channel:notes.begun`, writes the count and every begin with its offset each evaluation, and the graph sees them exactly (offsets to 10⁻⁶ s; a Counter on the events equals the begins). The channel grew from 4 to 128 strands under the target. 0 bytes over 100 frames with 90 live streams and 3 begins and 3 ends a frame. `BeginFrame` is called at the start of `Contribute` |
| K2 | **Yes**, by the first candidate: `target.Executor.Reset(ControlDiscontinuity.Reset)` makes the next evaluation start from fresh state (a Counter restarts), the reason is `Reset`, the clock is untouched (no Timeline frame), and a reset with its evaluation allocates nothing. The other two candidates were not needed |
| K3 | 8, 64 and 256 targets sharing one compiled graph of 9 operations, each with its own source: 0.031, 0.30 and 1.19 ms per frame, 3.9 to 4.7 µs per target, in proportion; about 3.1 KB of setup per target (the target, its executor, the binding); 0 bytes per frame (i7-11800H, Unity 6000.7.0f1, windowed Editor, Debug code). Whether an inactive object's target costs nothing depends on Unity's player loop (no `LateUpdate` on an inactive object), which an Edit Mode test cannot tick: it is checked in Play Mode with scene 6 (M10) |
| K4 | **Yes.** A `ControlSourceNode` in an editor assembly of this package is found by the type cache with `UseWithGraph(ControlSignalGraph)`, compiles in a graph made from code to the inputs it names, and passes `ControlNodeTooltipTests` and `ControlGraphLayoutTests`. The M8 nodes are built |

### 5.7 The package and Channel Signals (M7)

`com.sonosthesia.channels.signals`: `package.json` at 2.0.0 depending
on `com.sonosthesia.channels` and `com.sonosthesia.signals` at 2.0.0;
assemblies `Sonosthesia.Channels.Signals.Runtime`, `.Editor`,
`.Tests.EditMode`; in `testables`. `ChannelsDependencyTests` names it
as the one exception (Phase 1 §5.1).

`ChannelSignals`, `[ExecuteAlways]`,
`[RequireComponent(typeof(ControlSignalTarget))]`, with no serialized
reference ([Design](../Design.md) §12.2).

- `OnEnable` binds to the target on its object; `OnDisable` disposes
  the binding.
- `Resolve`: for each graph input in the namespace `channel`, parse,
  split the signal at its dot, find the channel from this transform,
  and build an entry: the descriptor named exactly as the input, the
  channel, the field handle or built-in value, and the rule (`reduce`,
  `strand` or neither). Report through the context: a name that does
  not parse; a channel that is not found (with the names within
  reach); a field the schema lacks (with its fields); a kind or type
  that differs; a field asked for with neither `reduce` nor `strand`;
  a rule that does not fit the type (`max` of a quaternion).
- Types (D11): each `ChannelFieldType` to the Control Signals value
  type of the same name; `Id` to float.
- `Contribute`: `EnsureStepped` on each hub in use; then per entry:
  - `count`, `refused`, `stolen`: always written;
  - a reduced field: one pass over `ActiveStrands`, live streams only.
    `max`, `min`, `sum` and `mean` are per component. `latest` and
    `oldest` take the stream with the latest or the earliest begin.
    With no live stream the entry is not written (unavailable), except
    `sum`, which is 0;
  - a strand entry: written while that strand is in use; a strand
    index beyond the capacity is simply not in use;
  - `begun`, `ended` and the strand events: the frame's `Begun` and
    `Ended` with their offsets.
- `EventCapacity`: sized from the claimed event entries, at least 64.
  A busy channel can give more events in a frame than a port of the
  graph holds (§4.3); that library counts the drops, and the limit is
  in `Design.md` §19.
- When `ControlChannelHub.Version` changes, resolve again by the
  cheaper of the two ways that is correct (rebuild the entries from
  the target's graph and refresh the schema, or dispose and bind
  again), and record which.
- Helpers for graphs made in code: `ChannelRequestNames` (the
  canonical names).

### 5.8 The nodes for a channel (M8)

In the bridge's Editor assembly, category *Channels*, each
`[UseWithGraph(typeof(ControlSignalGraph))]` and wide (a text option).
Built only if K4 passed.

**Channel Summary** (`ChannelSummaryNode : ControlSourceNode`)

| Option | Type | Meaning |
| --- | --- | --- |
| Channel | text | The channel's name |
| Schema | text | A registered schema name. Its fields become ports |
| Fields | text | Extra or replacement fields, as a hub row writes them (`level`, `hue:color`), for a schema the editor does not know or a row that adds fields |
| Reduce | choice | `Max`, `Min`, `Sum`, `Mean`, `Latest`, `Oldest`: the rule of every field port of this node |
| Event Payload | text | A float field whose value is the payload of `Begun` and `Ended`; empty gives 1 |

Ports: `Count` (continuous float), `Begun`, `Ended` (event float), then
one per field (continuous, the field's type; a field the rule does not
fit has no port). One lane each. A port nothing is connected to makes
no request.

**Channel Strands** (`ChannelStrandsNode : ControlSourceNode`):
options *Channel*, *Schema*, *Fields*, *Strands* (K, 1 to 64) and
*Begin Payload*. Ports: one per field, then `Gate`, `Active`, `Age`,
`Release` (continuous float), `Begin`, `End` (event float), each with
K lanes keyed `0` to `K − 1`. Its description states the three limits
of [Design](../Design.md) §12.2, and *Channel Signals* reports a problem
on the target when a channel read this way has had a stream on a
strand beyond K.

Both follow the tooltip rules and must pass
`ControlNodeTooltipTests` and `ControlGraphLayoutTests`.

### 5.9 Stream Signals (M9)

`StreamSignals`, `[RequireComponent(typeof(ControlSignalTarget))]`,
an `IStreamHandler`, an `IControlRequestSource` and an
`IControlFrameContributor` ([Design](../Design.md) §12.3).

- It sits on the prefab of a stream pool, beside a target whose graph
  is the one all the pooled objects share.
- `Resolve`: claims the inputs in the namespace `stream`. The schema
  it checks against is named on the component (*Schema*, *Fields*, as
  the nodes), since no stream is bound when a prefab resolves; the
  check against the real channel happens at the first
  `OnStreamBegin`, and a mismatch is a problem on the target.
- `OnStreamBegin` keeps the stream; `OnStreamFree` drops it.
  `Contribute` writes the fields and built-in values of the stream it
  holds, and its `begin` and `end` events in the frames they happen,
  with their offsets.
- At `OnStreamBegin` it resets the target's graph, in the way K2
  found, if K2 found one.
- The target evaluates by itself in `LateUpdate`, after the hub's step
  of the same frame. An object that holds no stream is inactive
  (the pool's *Deactivate When Free*), so nothing evaluates.
- **Stream** node (`StreamNode : ControlSourceNode`): options
  *Schema*, *Fields*, *Begin Payload*; ports one per field, then
  `Gate`, `Active`, `Age`, `Release`, `Begin`, `End`. One lane each.

Tests: an object's graph sees its stream's fields and events with
their offsets; two objects on two streams do not see each other's; an
object reused for a new stream starts afresh (if K2 passed) or carries
its state (if not, and the test says so); an inactive object's target
does not evaluate; 0 bytes per frame with 64 objects after warm-up.

### 5.10 The scenes (M10)

Under `Unity/Assets/Scenes/ControlChannels/Phase2`, as Phase 1 §5.9.
Scenes 1 to 4 hold no Control Signals component, and a test asserts
it. Scenes 5 to 7 are the bridge's; their graphs are built from code
(D14).

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Map` | A pad. *Map* turns each pointer into a stream of a schema of the scene's own: a place fixed at the touch and rounded to one of twelve steps, a brightness that follows the finger's height, a colour along a gradient. A lamp per stream stays where the touch began | Scene test with the scripted pointer: the fixed field holds while the pointer moves |
| `2 Envelopes` | A sequencer and two derived channels: *Hold* and *Pulse*. Lamps lit by `level`, released over the tail | Scene test against the envelope worked out by hand, at two frame rates |
| `3 Smooth` | A scripted pointer with jitter, shown raw and through *Smooth*. A second stream on the same strand starts at its own place | Scene test: the first frame of a stream equals its own value |
| `4 Merge Split Limit` | Two sequencers merged, then split by pitch into two rows of lamps; a limit of two on one row, every second stream admitted on the other. All of it readable in the hub's Inspector | Scene test against streams and counters worked out by hand |
| `5 Summary Graph` | Bridge. A pad's `count`, its fastest pointer (`speed`, `max`) and its `begun` events drive a room light, a text and a particle burst through one signal graph | Scene test with the scripted pointer: the outputs against values worked out by hand |
| `6 Stream Graphs` | Bridge. Each stream's pooled object has a target, and all share one graph: an envelope on `begin`, a colour from a field, a material slot and a light slot. The sequencer goes from 4 streams to 40 | Scene test: 40 objects, each with its own stream's values; no target evaluates on a free object |
| `7 Strand Lanes` | Bridge. The first eight strands of a channel as eight lanes into eight fixed lamps, through a route group. A ninth stream is not seen, and the target says so | Scene test: lamp `k` follows strand `k`; the problem is reported |

## 6. Milestones

"Core checks" as Phase 1 §6. "Signals checks" means: every Control
Signals assembly and the scene tests of
[`Unity/AGENTS.md`](../../../Unity/AGENTS.md) pass with the counts M0
recorded, and `git diff --stat` on the signals packages is empty.

### Stage A: ground

#### M0: start of phase

- Confirm Phase 1 is finished, or record the owner's word to start
  earlier.
- `unity status`, the commit, the tree. Run the channels assemblies
  and the Control Signals assemblies and record the counts.
- Go through §4.2 and §4.3 against the code. Correct §5 and the
  milestones, and list every correction in the log.

**Docs:** `Backlog.md` and `Overview.md` show Phase 2 in progress.

### Stage B: operations

#### M1: the base and the order

§5.1. Checks: its tests; the Phase 1 scenes still pass; core checks.

**Docs:** `Design.md` §6, §9.1, §9.3, §15 (operations in the
Inspector).

#### M2: Map

§5.2. Checks: its tests; core checks.

**Docs:** `Design.md` §9.2.

#### M3: Envelope

§5.3. Checks: its tests; core checks.

**Docs:** `Design.md` §4.1 (writes during the tail), §5.4, §9.2.

#### M4: Smooth

§5.4. Checks: its tests; the **[memory]** fact confirmed or corrected;
core checks.

**Docs:** `Design.md` §9.2.

#### M5: Admit, Merge, Split

§5.5. Checks: its tests; core checks.

**Hand-over note** (checkpoint): how to map a pad to lamps with a held
envelope, step by step, with no code.

**Docs:** `Design.md` §9.2. `Demos.md`: a short "how to set up an
operation" section.

### Stage C: the bridge

#### M6: the spikes

§5.6. Signals checks before starting.

Checks: each question answered with a test that is kept; the numbers
of K3 with their conditions; the gates.

**Docs:** this plan's §5, corrected; `Design.md` §12 (what the spikes
showed) and §19; `Backlog.md` §8 if K2 or K4 failed.

#### M7: the package and Channel Signals

§5.7. Checks, with graphs made in code:

- Every signal of [Design](../Design.md) §12.2 against the table,
  including each reduce rule on each type it fits.
- A reduced field is unavailable with no live stream; `count` is
  written.
- Event offsets reach the executor unchanged.
- Each problem of §5.7 appears in `target.Problems`, once, and the
  other inputs still work.
- Hub, source and target enabled in each of the six orders: the same
  outputs after two frames. A hub enabled after the target: the inputs
  resolve on the next frame.
- The channel grows while the target runs: values stay right.
- Edit Mode: the names resolve, the problems show, the inputs are
  unavailable.
- 0 bytes per evaluation with 64 streams, five fields, events every
  frame.
- `ChannelsDependencyTests` passes with the bridge as its one
  exception; signals checks.

**Docs:** `Design.md` §3, §12.2.

#### M8: the nodes for a channel

§5.8. Checks: a graph asset made from code with each node compiles to
the inputs M7 expects (names, kinds, types, lane order); each port
type follows the schema; an unknown schema is a node error; the
problem for a stream beyond K; tooltips and layout; signals checks.

**Docs:** `Design.md` §12.2 (the nodes as built). `Demos.md`: "how to
read a channel in a signal graph".

#### M9: Stream Signals

§5.9. Checks: its tests; signals checks.

**Hand-over note** (checkpoint): the three forms of the bridge, when
to use which, and what K2 decided.

**Docs:** `Design.md` §12.3, §19.

### Stage D: scenes, numbers, close

#### M10: the scenes

§5.10. Checks: the tests of its table; a Game view capture of each
scene, opened and described; no problem on any hub, operation or
target, other than the one scene 7 shows on purpose.

**Hand-over note** (checkpoint): what to open and what to try.

**Docs:** `Demos.md`: each scene; the Phase 1 scenes checked again and
their lines dated.

#### M11: the numbers

Each operation with 8, 64 and 256 streams; a chain of *Map*,
*Envelope* and *Smooth* at the same counts; `Contribute` of *Channel
Signals* with 8 and 64 streams; scene 6 at 8, 64 and 256 objects
beside K3; 0 bytes over 1000 frames of each scene's script.

**Docs:** `Design.md`: the measured costs.

#### M12: phase report and close-out

As Phase 1 M11, for this plan (search the repository for
`Phase2-OperationsAndSignalsBridge`), and in addition:

- remove `com.sonosthesia.channels.signals` from the manifest in a
  scratch state of the project, compile and run the other channels
  assemblies, restore it, and record the result (**Done when** 5). If
  that cannot be done safely with the shared Editor, say so and leave
  it as an owner check;
- `git diff --stat` on the signals packages over the whole phase;
- [`Unity/AGENTS.md`](../../../Unity/AGENTS.md): the bridge in the layout
  table and beside invariant 7 of Control Signals, as
  `com.sonosthesia.procgeo.signals` is.

## 7. Checks only the owner can make

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D15 (§2.2) |
| M5 | Set up the mapping of the hand-over note by hand from an empty scene. Is it few enough steps; are the names of the operations and their options right; what is missed most without a drawn graph |
| M6 | Read what the spikes found. If K2 failed: is a way for a source to reset a target something Control Signals should offer for its own reasons |
| M8 | Open a signal graph with *Channel Summary* and *Channel Strands* in the Graph Toolkit window: are the nodes readable; is anything of channels showing in the signals library that should not |
| M10 | `1 Map` and `2 Envelopes` with a mouse or a touch screen: does the held envelope feel right; is the fixed pitch what was wanted |
| M10 | `6 Stream Graphs` against `7 Strand Lanes`: is the graph per stream the right main road, and is the lanes form worth keeping |
| M12 | Judge the separation: does anything in the bridge pull the two libraries towards each other |

## 8. Working method and hand-over

As Phase 1 §8, with these changes.

- **Order.** Stage B and stage C do not depend on each other and may
  be built in either order after M0, except that M9 needs the stream
  pool of Phase 1 and scenes need both. Within stage B, M2 to M5 may
  come in any order after M1. Within stage C, M6 comes first.
- **Checkpoints** (D15): M5, M9 and M10.
- **Commits.** Only when the owner asks. The bridge package is a
  commit of its own if commits are per stage.

## 9. Implementation log

### Phase summary (M12, 2026-12-16): finished

**Built**, in one session on 2026-12-16, uncommitted, on commit
`d4b75c3` (Phase 1):

- In `com.sonosthesia.channels` (`Runtime/Operations`): the operation
  base (`ChannelOperation`, `FollowOperation`), its place in the hub's
  step (order, cycles, one writer per channel), and six operations:
  *Map*, *Envelope*, *Smooth*, *Admit*, *Merge*, *Split*, with their
  Inspector and the hub's view of the order.
- A new package, `com.sonosthesia.channels.signals`, the only one of
  the section that names Control Signals: *Channel Signals* (a channel
  summarised, or its first K strands as lanes, for one target),
  *Stream Signals* (a target per pooled stream), `ChannelRequestNames`,
  the nodes *Channel Summary*, *Channel Strands* and *Stream*, its
  tests and the four spikes.
- Seven scenes under `Unity/Assets/Scenes/ControlChannels/Phase2` with
  two builders, Edit Mode and Play Mode tests; the measurements as
  explicit tests.
- Fixed in the section's scene builder on the way: the emission of
  every emissive material of both phases (M10).

**Done when**, with the evidence:

| # | Criterion | Evidence |
| --- | --- | --- |
| 1 | A pad to lamps, a pitch fixed at the touch, an envelope held while the finger stays, with hub rows and operation components and no code | Scene `1 Map`: a hub with three rows, a *Channel Map* and a *Channel Envelope*, a pool and two demo handlers; its test checks the fixed step, the brightness, and the held and released envelope against the one worked out by hand (`Demos.md` §6.1). The same steps by hand are in `Demos.md` §3 (owner check M5). The scene's step stands for the pitch (twelve sockets) |
| 2 | A stateful operation starts each stream from its own values; the same output event times at 30 and 120 frames per second | `Rule5_…` in `ChannelMapTests`, `ChannelEnvelopeTests`, `ChannelSmoothTests`; `Rule4_…` in those three and in `ChannelRoutingTests` (Admit, Merge, Split) |
| 3 | Derived streams keep the parent, the times and the end reason | `ChannelOperationTests.AFollowerKeepsTheParentTheTimesAndTheReason`; `Merge_FieldsMatchedByNameAndType_TheOrigin_AndTheParents` |
| 4 | A channel drives Control Signals slots in the three forms; no change under `com.sonosthesia.signals*` | Scenes 5 (summary: a light, a text, particles), 6 (a graph per stream: a material and a light) and 7 (lanes: eight materials through a route group), each with its scene test. `git diff --stat d4b75c3` on `com.sonosthesia.signals`, `.signals.xas`, `.signals.timeline`, `com.sonosthesia.xas` and `ControlSignalsDemoUtility.cs` is empty, and nothing is untracked there |
| 5 | With the bridge removed from the project, every other channels assembly compiles and passes | **Not done; an owner check** (§7 and `Backlog.md` §1). With the shared Editor, removing the embedded package makes the section's scene tests and the bridge builder in `Assets` fail to compile, and the Editor does not reload. Checked instead: no channels package assembly names the bridge (only the bridge's own four and the section's two scene-test assemblies do), and `ChannelsDependencyTests` passes |
| 6 | Seven scenes built by their builders pass their tests | `Sonosthesia.ControlChannels.SceneTests` 44 passed (Phase 2's 29); `Sonosthesia.ControlChannels.PlayModeTests` 15 passed |

**Owner checks (§7): all open.** None was made; each is in
[Backlog](../Backlog.md) §1: D1 to D15 (M0), the mapping by hand (M5),
the spikes (M6), the nodes in the Graph Toolkit window (M8), `1 Map`
and `2 Envelopes` with a mouse or a touch screen, `6 Stream Graphs`
against `7 Strand Lanes` and the lamps' brightness (M10), the
separation (M12), and the removal of the bridge (fifth aim). For the
separation, a first answer: the bridge uses only what Control Signals
makes public, and two things of that library show through it, both
written in [Backlog](../Backlog.md) §8 or here: a target rebuilds when
its object is activated (1.4 to 2.3 KB at each begin on a pool that
deactivates), and a target's problem is also a warning in the Console
(scene 7 shows one on purpose, and its Play Mode test allows it). On
the scenes' side, the bridge builder must compile without an assembly
definition to call `ControlSignalsDemoUtility`, a demo utility that has
none.

**Numbers** (Debug code, i7-11800H; [Design](../Design.md) §20.15): an
operation about 1 to 2.5 µs a stream a frame; *Channel Signals* 4.5 to
20 µs an evaluation; a graph per stream 5 to 6 µs an object a frame;
0 bytes in steady frames everywhere; 1.4 to 2.3 KB at each begin on a
pool that deactivates its objects.

**What it leaves** ([Backlog](../Backlog.md)): the owner checks; an
envelope scale that follows its field; the cost of `Contribute` alone;
the numbers in a player build; the emission of other sections'
builders (§8).

State at hand-over (2026-12-16): nothing is built, and Phase 1 has not
started. This plan was rewritten on that day from the design, after
the owner separated channels from Control Signals. The owner's
decisions of §2.1 were given on that day; the defaults of §2.2 are not
confirmed. §4.3 comes from reading the Control Signals code, not from
running it; whether a source can reset a target (K2) is not known. The
One Euro reference is from memory (rule 7).

### M0: start of phase (2026-12-16) Done

Built: nothing in the packages. One test corrected (below).

Verified by machine: Phase 1 is finished (its plan is in `Done/`,
committed at `d4b75c3`). `unity status`: one Editor, pid 68816, port
7800, windowed, ready; this session shares it. Git: `dev` at `d4b75c3`,
tree clean. Baseline, Edit Mode:
`Sonosthesia.Channels.Tests.EditMode` 105 passed and 1 failed (below;
106 passed after the fix), `Sonosthesia.Channels.Interaction.Tests.EditMode`
17, `Sonosthesia.ControlChannels.SceneTests` 15;
`Sonosthesia.Signals.Tests.EditMode` 141, `Sonosthesia.Signals.Tests.Spikes`
6, `Sonosthesia.Signals.Timeline.Tests.EditMode` 11,
`Sonosthesia.Signals.Xas.Tests.EditMode` 120,
`Sonosthesia.Signals.Xas.Text.Tests.EditMode` 6,
`Sonosthesia.Signals.Slots.Tests.EditMode` 38, `Sonosthesia.Xas.Tests.EditMode`
45, `Sonosthesia.ProcGeo.Signals.Tests.EditMode` 6: the counts of
`Unity/AGENTS.md`. Not run here: the signals scene tests and Play Mode
suites (before M6).

§4.2 against the code, row by row: every member it names exists
(`ActiveStrands`, `StreamView`, `Parent` through `ChannelWriter.Begin`,
`ExtendTail`, `OnCapacityChanged`, `OnStepped`; the hub steps its
channels in row order, rows add fields, `ControlChannelHub.Version`;
`IStreamHandler`, the pool's *Deactivate When Free*; the sequencer; the
numbers in Design §20.14; `ChannelsProbe`). **D3 already holds:**
`ControlChannel.Set` does not look at the phase, so the writer of a
channel can set changing fields of a released stream until its strand
is freed, and the step copies them for every strand in use. M1 adds a
test for it, and changes nothing. `StreamView` lacks a field as a span
and the offsets of the begin and the end; M1 adds them.

§4.3 against the code (`com.sonosthesia.signals` at `d4b75c3`): every
item holds, with three additions that change §5:

- A pull source that writes nothing in an evaluation leaves its
  values of the evaluation before **set**: a binding clears what it
  holds only at the first write of an evaluation (`Open`). *Channel
  Signals* and *Stream Signals* call `ControlSourceBinding.BeginFrame()`
  at the start of `Contribute`, so that an entry not written is
  unavailable (§5.7).
- `ControlSignalTarget.Executor` is public, and
  `ControlGraphExecutor.Reset(reason)` is public: it sets a flag that
  makes the next evaluation reset every operation's state, and
  allocates nothing. It is the first candidate for K2, before
  `Evaluate(in header)` (which would evaluate out of `LateUpdate`) and
  `Submit` (which switches an *Auto* target to the Timeline clock).
- Each target makes its own `ControlGraphExecutor` from the shared
  compiled graph at `Rebuild`: K3 measures per-target state, not a
  shared one.

The One Euro reference (rule 7) was confirmed before M4: the authors'
page (gery.casiez.net/1euro) links their BSD-licensed reference
implementation (`github.com/casiez/OneEuroFilter`, `javascript/OneEuroFilter.js`);
keijiro's C# version (`github.com/keijiro/OneEuroFilter`, Unlicense),
which 1.x copied into `com.sonosthesia.utils`, computes the same
filter. Both: alpha = 1 / (1 + τ/Δt) with τ = 1 / (2π·cutoff); the
derivative from the previous **filtered** value; the derivative
smoothed with a cutoff of 1 Hz by default; cutoff = minimum cutoff +
β·|smoothed derivative|; defaults minimum cutoff 1 Hz, β 0. What the
plan said from memory is right.

Captures: none.

Docs: `Backlog.md` §3 item 2 (in progress) and §1 (D1 to D15);
`Overview.md` (status paragraph, documents table, phase table).

Owner checks open: D1 to D15 (§2.2), added to `Backlog.md` §1.

Deviations: `ChannelSchemaTests.TheRegistryHasTheStandardSchemasAndRefusesAClash`
failed on a second run in one Editor session: it registered a schema
under a fixed name, and the registry lives for the whole domain, so
the second run's schema was a different one under the same name and
was refused, as it should be. The test now takes a name of its own on
each run. A defect of the Phase 1 test, not of the registry.

Notes for the next milestone: the hub's `StepAll` is the one place the
order of the step is decided; operations go there.

### M1: the base and the order (2026-12-16) Done

Built: `com.sonosthesia.channels/Runtime/Operations`: `ChannelOperation`
(abstract component: names its inputs and outputs, resolves them
through `ChannelBinding`s from its transform, runs on the hub that
declares all of them, a static list of enabled operations, `Problems`,
`MarkChanged`), `FollowOperation` (one output stream per input
stream: listens to its inputs, begins and ends with the input's times,
reason and `Parent`, lengthens the output's tail to keep it as long as
the input's or as a subclass asks, writes changing fields every step,
during the tail included; per-stream slots that grow and are kept;
copies by name and type; takes up streams in flight; several inputs
and outputs, with a hook to choose the output or none). The hub:
`StepAll` walks an order of channels and operations built when
`Version` changes (each operation after the channels it reads, each
channel after the operation that writes it; a cycle broken at the first
operation found on it, reported on the hub and on that operation); a
second operation writing a channel does not run (problem on both); D2
checked each step by one integer per written channel
(`ControlChannel.WriterVersion`); `Operations`, `WriterOf`,
`DescribeOrder`. `ControlChannel`: `WriterVersion`, `WriterOwnerCount`,
`GetWriterOwner`, `ReleaseWriter`; `ChannelWriter.Release` (ends the
writer's streams and forgets its owner); the sequencer releases its
writer when it changes channel or is disabled. `StreamView.Field`,
`BeginOffset`, `EndOffset`. `Editor`: `ChannelOperationEditor` (every
operation: settings, problems, the hub and its step, streams followed);
the hub's Inspector shows the step and, per channel, who writes it.
`Tests/Runtime/TestRelay` (a follower with a limit, for the tests).

Verified by machine: `ChannelOperationTests` (14): a chain of three
operations declared in reverse order runs in order and carries a stream
in one frame, with the parents chained; two operations reading one
channel; a cycle (reported once on the hub, on the one operation that
closes it, and the stream that goes round arrives one frame later); D2
(on the hub and the operation, naming the source); two operations
writing one channel (the second does not run); a follower's begin and
end times equal the input's to 10⁻⁹ s, and the reasons (`Released`,
`SourceLost`); refusal and steal on the output (counted there, the
follower drops the stream at its next run); enabled late; disabled
(`SourceLost`, the input untouched); the input and the output growing
from 2 to 32 under 20 streams; D3 on the table; both Inspectors built
from code; a chain of two at 0 bytes over 100 frames after 300.
`Sonosthesia.Channels.Tests.EditMode` 120 passed (106 + 14),
`Sonosthesia.Channels.Interaction.Tests.EditMode` 17,
`Sonosthesia.ControlChannels.SceneTests` 15 (the Phase 1 scenes), and
`ChannelsDependencyTests` among the 120.

Captures: none (the Inspectors were built from code).

Docs: `Design.md` §6, §9.1, §9.3 and §15 are brought up to date at
the end of stage B (M5), with the operations they describe.

Owner checks open: none new.

Deviations:
- A follower is a listener of its inputs, not a reader of `Begun` and
  `Ended` after their step: a stream that begins and ends within one
  frame, on a channel with no tail, has left its strand (and its values)
  by the time the step is over; a listener sees it as it applies.
- `FollowOperation` takes several inputs and several outputs, so that
  *Admit*, *Merge* and *Split* (M5) are followers too: they keep one
  output stream per input stream, and choose where it goes, or none.
- `ChannelWriter.Release` is new: without it, an operation that had
  bound to a channel and moved on still counted as its writer, and D2
  reported it.
- A follower counts as followed a stream its output refused or stole
  until its next run, one frame later.

Notes for the next milestone: the copy by name lives in the base; a
subclass leaves out the fields it writes itself (`ExcludeFromCopy`).

### M2: Map (2026-12-16) Done

Built: `Runtime/Operations/MapAssignment.cs` (one assignment: output
field or component, source *Field* / *Built-in* / *Constant*, the two
ranges and *Clamp*, *Curve*, *Step*, *Gradient*, *When*; factories and a
fluent form for builders and tests) and `ChannelMap` (a follower: the
assignments compiled per output field when the operation is
configured, a held row per stream so that fixed fields and *At Begin*
components keep their value while the rest moves, final fields filled
at the end, everything else copied by name and type by the base).
Problems, each naming the assignment: an output or input field that is
not in its schema (the fields listed), a component that the field does
not have, a source and an output of different widths, a gradient on
anything but a whole colour from a float, a field assigned twice (the
last wins). A bad assignment is left out and the others work.
`Tests/EditMode/OperationFixture` (what the operation tests of M2 to M5
share: a hub on a manual clock, components configured before they are
enabled, frames stepped as Unity runs them, the events of each channel
gathered, a quiet step and a steady-allocation reading).

Verified by machine: `ChannelMapTests` (9): every property against
values worked out by hand (range, clamp and no clamp, curve, step,
gradient, a vector mapped per component, a component in and a component
out, a constant, the built-in age, the copy by name, a default); a final
field assigned at the end; the pitch of a touch held while the finger
moves and a changing field following it; the copy by name and type
with no assignment (a field of the same name and another type is not
copied); `TouchNodeMaxConcurrent_BlockAndSwitch_...` (a map with no
assignment into channels of maximum 2: *Refuse* keeps the first two
touches, as 1.x *Block*; *Steal Oldest* keeps the last two, as 1.x
*Switch*); the five problems and the assignment that still works; rule
4 (the same six output event times at 30 and 120 frames per second, to
10⁻⁹ s, and equal to the sequencer's); rule 5 (a second stream on the
same strand takes its own values); 0 bytes over 100 frames after 300
with five assignments under eight looping streams.
`Sonosthesia.Channels.Tests.EditMode` 129 passed (120 + 9),
`Sonosthesia.ControlChannels.SceneTests` 15.

Captures: none.

Docs: `Design.md` §9.2 is written at the end of stage B (M5) with the
other operations, as M1 says.

Owner checks open: none new.

Deviations:
- A range on a multi-component field applies to each component (the
  plan copies a vector whole only with no range; with one, it now maps
  each component the same way instead of refusing).
- A float source may fill every component of a vector output (a
  problem otherwise would forbid the common "one value to x and y").

Notes for the next milestone: an operation that writes its own field
calls `ExcludeFromCopy` in `OnConfigureFollow`, then sets its field in
`OnFollowBegin` / `OnFollowUpdate` after calling the base. A follower
writes during the tail: `OnFollowUpdate` is called until the output is
freed, with the input's view invalid once the input strand is freed.

### M3: Envelope (2026-12-16) Done

Built: `ChannelEnvelope` (a follower; `EnvelopeMode` *Hold* and
*Pulse*; attack, decay, sustain, release; *Field*, `level` by default;
optional *Scale*, a float input field read at the begin). The level is
`ChannelEnvelope.Evaluate`, a function of the time since the begin and
the time since the end, computed at the hub's frame time from the
input's exact begin and end times; the stages are linear. At the
input's end `KeepUntil` asks for the output's tail to reach the time
the level is 0 for good: the end plus the release (*Hold*), the later
of the end and the end of the pulse (*Pulse*); the level is written
each step until the strand is freed. Other fields are copied by name
and type. Problems: the level field missing (the message says to add
it with *Added Fields*), not a float, or not changing; the scale field
missing or not a float (the level is then not scaled).

Verified by machine: `ChannelEnvelopeTests` (9): *Hold* at the begin,
half the attack, the top, half the decay, the sustain, the end, a
quarter of the release, in the tail, and freed at the end of the
release; *Pulse* with a stream longer than the pulse (the output lives
on at 0 and ends with the input) and shorter (kept until the pulse is
over, then freed); an end during the attack releases from the level
reached; a stream shorter than a frame in each mode (begin and end at
their own times, the level at the frame worked out by hand); the scale;
the problems; rule 4 (the summed level of three overlapping streams the
same at 30 and 120 frames per second at every common time, to 10⁻⁵,
and the same event times); rule 5 (a second stream on the one strand of
a channel of maximum 1 starts its attack at 0, at its own scale);
0 bytes over 100 frames after 300 under eight looping streams.
`Sonosthesia.Channels.Tests.EditMode` 138 passed (129 + 9).

Captures: none.

Docs: with the other operations at the end of stage B (M5).

Owner checks open: none new.

Deviations:
- With *Pulse*, the output stream keeps the input's length when it is
  longer than the pulse (its level 0 after the pulse), so that every
  follower ends at its input's end; only a shorter input is lengthened.
- The output's tail is set to the envelope's own end, not to the
  input's tail: the envelope decides how long its output lasts.

Notes for the next milestone: the channel frees a strand at the step
after the one that applies its end, even when its tail is already over
at that step (Phase 1 behaviour): when a frame holds both the end and
the end of the release, the output is freed one frame later, with the
level written as 0. The tests step through the end.

### M4: Smooth (2026-12-16) Done

Built: `ChannelSmooth` (a follower; `SmoothMethod` *One Euro* with
*Minimum Cutoff*, *Beta*, *Derivative Cutoff*, and *Time Constant*;
*Fields*, the changing fields filtered, each read from the input field
of the same name and type; the rest copied). Per component, per stream:
the filtered value and the filtered speed, started at the stream's
first value with a speed of 0; each step integrates with the time since
the last one and holds when there is none or when the input strand has
gone (the tail). Problems: a field not in the output, a quaternion
("not filtered yet; it is copied"), an id, a field that is not
changing, an input with no field of that name and type.

The **[memory]** fact is confirmed: the One Euro filter is Casiez,
Roussel and Vogel, "1€ Filter", CHI 2012. The file names the source it
was written from, the authors' BSD reference
(`github.com/casiez/OneEuroFilter`, `javascript/OneEuroFilter.js`,
linked from `gery.casiez.net/1euro`): alpha = 1 / (1 + τ / Δt),
τ = 1 / (2π · cutoff), the derivative from the previous filtered value,
filtered at the derivative cutoff, cutoff = minimum + β · |derivative|.

Verified by machine: `ChannelSmoothTests` (10): a step through the time
constant equals 1 − e^(−T/τ) to 10⁻⁵ (exact whatever the frame rate
when the input holds between frames); a step through One Euro moves
part of the way in the first frame, never back, and settles within
10⁻³ in 3 s; a noisy still input (±0.01) keeps 0.249 of its deviation
while a ramp of 2 units per second lags by 0.035 with β = 2 against
0.318 with β = 0; a vector filtered per component, other fields copied;
a frame with no time holds; the six problems; rule 4 for each method: a
sine of 0.5 Hz filtered at 30 and 120 frames per second differs by at
most 0.035 (time constant 0.1 s) and 0.072 (One Euro, 1 Hz, β 0.5),
under the stated tolerance of 0.1, the largest difference of the
inputs themselves held between frames (π / 30 ≈ 0.105); rule 5 (a
second stream on the one strand starts at its own value, with no speed
carried over); 0 bytes over 100 frames after 300.
`Sonosthesia.Channels.Tests.EditMode` 148 passed (138 + 10).

Captures: none.

Docs: with the other operations at the end of stage B (M5).

Owner checks open: none new.

Deviations:
- An id field named in *Fields* is a problem too (it is copied, not
  filtered): filtering an identifier makes no sense.
- Rule 4's tolerance is 0.1, not a figure picked to pass: the filtered
  values of the two frame rates must differ less than their inputs do.

Notes for the next milestone: none.

### M5: Admit, Merge, Split (2026-12-16) Done

Built: `ChannelAdmit` (a range of a float field at the begin, every
n-th of the begins that passed, a seeded probability, in that order;
`NotAdmitted`), `ChannelMerge` (several inputs, one output, fields by
name and type per input; *Origin* writes the input's index into an id
field, which must be fixed or changing), `ChannelSplit` (*In Turn*,
*Random* seeded, *By Field* with one range per output, the first that
holds the value winning, a value in no range going nowhere and
counted), and `ChannelRandom` (SplitMix64, a struct; the generator and
the turn start again when the operation binds). All three are
followers (M1 deviation): they choose an output at the begin, or none,
and keep one output stream per input stream with its times and parent.

Verified by machine: `ChannelRoutingTests` (19): *Admit* by a range
(ends included; 2 not admitted), every second of the begins the range
passed (2 of 7), a probability of 0.5 over 200 begins (the same seed
gives the same 70 to 130 admitted, another seed others), a stream
admitted at its begin that stays and follows when its field leaves the
range, a range on a missing or non-float field (a problem; nothing
admitted); *Merge* with fields matched per input, defaults for what an
input lacks, the origin and the parents, a merge into a maximum of 3 as
a shared limit (one refusal), the origin field's three problems;
*Split* in turn over three outputs, at random (same seed, same split;
all 100 streams placed), by field (40 to *low*, 60 to *high*, 200
nowhere; a bend of *low* to 90 stays on *low*), a missing field; for
each of the three, rule 4 (the same output event times at 30 and 120
frames per second) and disabling (the output ends with `SourceLost`,
the input stream still active); a chain *Admit* → *Split* → *Merge* at
0 bytes over 100 frames after 300.
`Sonosthesia.Channels.Tests.EditMode` 167 passed (148 + 19),
`Sonosthesia.Channels.Interaction.Tests.EditMode` 17,
`Sonosthesia.ControlChannels.SceneTests` 15; `ChannelsDependencyTests`
among the 167.

Captures: none.

Docs: stage B is built, so the documents caught up here (M1 to M5):
`Design.md` status, §3 (the `Runtime/Operations` folder), §4.1
(writes during the tail), §5.4 (*Envelope* lengthens the tail; when a
released strand is freed), §6 (followers as listeners, the order, the
sequence diagram), §9 rewritten from the code (what an operation is,
a class diagram, the six operations, the seeded generator, the order,
one writer, cycles), §15 (the order and the writers in the hub's
Inspector, the operations' Inspector), §19 (linear stages, quaternions,
decisions at the begin). `Demos.md`: a new §3, "How to set up an
operation" (the sections after it renumbered; `Backlog.md` and
`Unity/AGENTS.md` follow), the status line. `AGENTS.md` and
`Unity/AGENTS.md`: Phase 2 in progress, the operations built; the
`Runtime/Operations` folder in the layout.

Owner checks open: none new.

Deviations:
- *Admit*'s rules apply in a fixed order (range, every n-th,
  probability), so "every n-th" counts the begins the range passed and
  the generator draws only for those the first two passed.
- A range is inclusive at both ends, in *Admit* and in *Split*.
- *Merge*'s origin is written at the begin, so a final origin field is
  a problem.

**Hand-over note (checkpoint): a pad to lamps with a held envelope,
with no code.** `Demos.md` §3 has the steps; in short:
1. On the hub, keep the pointer row `pad` and add two rows: `keys`
   (schema `empty`, *Added Fields* `pitch:fixed, bright`) and `lit`
   (schema `empty`, `pitch:fixed, bright, level`, tail 0).
2. Under the hub, a *Channel Map*: *Input* `pad`, *Output* `keys`;
   `pitch` from `position.x`, *From* 0–1 *To* 48–72, *Step* 1; `bright`
   from `position.y`, *When* *Always*.
3. A *Channel Envelope*: *Input* `keys`, *Output* `lit`, *Hold*, attack
   0.02, decay 0.2, sustain 0.6, release 0.8, *Field* `level`.
4. A *Stream Pool* on `lit` with a lamp prefab whose handlers read
   `pitch` (`StreamPlacement`) and `level` (`StreamGlow`).
5. Play. The hub's Inspector shows the order `pad, Map 'Map', keys,
   Envelope 'Envelope', lit` and who writes each channel; each
   operation's Inspector shows its problems and the streams it follows.
Scene `1 Map` of M10 is this set-up built by code.

Notes for the next milestone (M6, stage C): run the signals checks
before the spikes (§3 rule 2): the counts of M0 are the reference. The
bridge is the first package of this section that names Control
Signals; `ChannelsDependencyTests` must allow it and nothing else.

### M6: the spikes (2026-12-16) Done

Signals checks before starting: `git diff --stat` on
`com.sonosthesia.signals*` and `com.sonosthesia.xas` empty, no
untracked file there; `Sonosthesia.Signals.Tests.EditMode` 141,
`.Tests.Spikes` 6, `Signals.Timeline.Tests.EditMode` 11,
`Signals.Timeline.Tests.Spikes` 4, `Signals.Xas.Tests.EditMode` 120,
`Signals.Xas.Text.Tests.EditMode` 6, `Signals.Slots.Tests.EditMode` 38,
`Xas.Tests.EditMode` 45, `ProcGeo.Signals.Tests.EditMode` 6,
`ControlSignals.SceneTests` 51 passed and 16 ignored (no Phase 10
baseline in `Temp`), `ControlSignals.PlayModeTests` 19 passed (283 s):
the counts of `Unity/AGENTS.md`.

Built: the package `com.sonosthesia.channels.signals` (`package.json`
at 2.0.0 depending on `com.sonosthesia.channels` and
`com.sonosthesia.signals` at 2.0.0; in `testables`), with one assembly
so far, `Sonosthesia.Channels.Signals.Tests.Spikes`:
`BridgeSpikeTests` (K1 to K4) and the K4 node `SpikeChannelCountNode`.

Verified by machine: the four spikes pass; the answers are in §5.6.
`ControlNodeTooltipTests` and `ControlGraphLayoutTests` (in
`Sonosthesia.ControlSignals.SceneTests`) pass with the spike node
present.

Captures: none.

Docs: this plan's §5.6 (the answers); `Design.md` §12.3 (a fresh graph
per stream), a new §12.5 (what the spikes showed), §19 (the cost of a
target per stream). `Backlog.md` §8 unchanged: nothing failed.

Owner checks open: none new.

Deviations:
- The spike sources are plain classes, not components: what K1 and K2
  test is the interface and the binding, whoever implements them.
- K3's "an inactive object's target costs nothing" is not answered in
  Edit Mode (the test cannot tick Unity's player loop); it moves to
  the Play Mode test of scene 6 (M10).
- The K4 node will be removed in M8, when the real nodes exist, and
  K4's test will then use *Channel Summary*, so that the graph
  editor's node list does not keep a spike.

Notes for the next milestone: in `Contribute`, call `BeginFrame()`
first. `ControlRequestContext` cannot be made outside Control Signals
(its constructor is internal): a source re-reads the graph itself
(`target.Graph` is public) or asks the target to resolve again
(`Rebuild`, which resets the graph's state). Problems reported through
the context are cleared only by a rebuild.

### M7: the package and Channel Signals (2026-12-16) Done

Built:
- In `com.sonosthesia.channels.signals`, the assembly
  `Sonosthesia.Channels.Signals.Runtime`:
  - `ChannelSignals`: `[ExecuteAlways]`, `[RequireComponent(ControlSignalTarget)]`,
    order 950, no serialized field;
  - `ChannelRequestNames` (writes the canonical names, and reads them
    as `ChannelRequest`);
  - the enums `ChannelReduce` and `ChannelRequestKind`.
- `Sonosthesia.Channels.Signals.Tests.EditMode`: `BridgeFixture`, and
  `ChannelSignalsTests` with 31 tests (the names, each signal, each
  rule on each type, strands, problems, the six orders, a late hub,
  growth, Edit Mode, allocation).
- The `.Editor` assembly comes with the nodes, in M8.

Verified by machine:
- `Sonosthesia.Channels.Signals.Tests.EditMode`: 31 passed.
- `Sonosthesia.Channels.Tests.EditMode`: 167 passed, with
  `ChannelsDependencyTests` over the new assemblies.
- `Sonosthesia.Channels.Signals.Tests.Spikes`: 4 passed.
- `git diff --stat` on `com.sonosthesia.signals*` and
  `com.sonosthesia.xas`: empty.
- 0 bytes over 100 frames with 64 live streams, five fields, two
  begins and two ends a frame, and ten requests.

Captures: none.

Docs: `Design.md` §3 (the package as it stands), §12 (status), §12.2
(as built: claims, problems, re-resolution, Edit Mode, the stream
beyond K), §19 (the payload of a stolen stream's end).

Owner checks open: none new.

Deviations:
- **Re-resolution (§5.7, "record which").** It is done in place: the
  channels and field handles. The target is rebuilt only when that
  changes the problems, because only a rebuild takes a stale problem
  off its list. A rebuild resets the graph's state, but it happens
  only when a hub change settles or causes a problem.
- **The stream beyond K** is reported only when the channel is read by
  strand alone. A graph that also reads the channel as a whole sees
  that stream, and reporting it there was noise. The first version
  reported it there and failed its own allocation test.
- **The payload of an `ended` event is 0** when the stream was stolen
  (or its tail cut) in the step that gave its strand to a new stream,
  since the values are gone. Recorded in Design §19.
- **Rules by type.** `latest` and `oldest` fit every type. `max` and
  `min` do not fit a quaternion. `sum` and `mean` do not fit a
  quaternion or an id (a sum of identifiers means nothing). The plan
  named only "max of a quaternion".
- Every input of the namespace is claimed (§5.7 said "for each graph
  input ... build an entry"), the unusable ones never written: the
  schema then depends only on the graph.

Notes for the next milestone: the nodes write names with
`ChannelRequestNames` (`Count`, `Begun`, `Ended`, `Reduced`, `Strand`,
`StrandBegin`, `StrandEnd`) and take port types from
`ChannelRequestNames.ValueTypeOf` and `Fits`. K4's test moves to
*Channel Summary*, and the spike node is deleted.

### M8: the nodes for a channel (2026-12-16) Done

Built:
- `Sonosthesia.Channels.Signals.Editor`, with `ChannelNodes.cs`:
  - `ChannelNodeBase`, which holds the options and builds one port
    list from which both the ports and the inputs are made;
  - `ChannelSummaryNode` (*Channel Summary*);
  - `ChannelStrandsNode` (*Channel Strands*, lanes `0` to `K−1`).

  Category *Channels*, wide, with tooltips on the header, every
  option and every port.
- `ChannelNodeTests` (13 tests) in
  `Sonosthesia.Channels.Signals.Tests.EditMode`.
- K4's test now runs with *Channel Summary*, and
  `SpikeChannelCountNode` is deleted.

Verified by machine:
- `Sonosthesia.Channels.Signals.Tests.EditMode`: 44 passed.
- `.Tests.Spikes`: 4 passed.
- `ControlNodeTooltipTests` and `ControlGraphLayoutTests`
  (`Sonosthesia.ControlSignals.SceneTests`): 2 and 2 passed.
- Each node graph of the tests passes `ControlGraphLayout.Check`.
- A *Channel Strands* graph compiled from an asset runs through
  *Channel Signals* with lane k on strand k. The problem for a stream
  beyond K shows on the target.

Captures: none (the nodes are seen in the graph editor with the
scenes of M10).

Docs:
- `Design.md` §3 (assemblies), §12 (status) and §12.2 (the nodes as
  built).
- `Demos.md`: a new §4, "How to read a channel in a signal graph". The
  Phase 1 scenes are now §5 and the tests §6, and `Backlog.md` and
  `Unity/AGENTS.md` cite them so.
- `Unity/AGENTS.md`: the bridge's state in the Control Channels row.

Owner checks open: none new.

Deviations:
- **`ControlGraphLayoutTests` reads only the graphs under
  `Assets/Scenes/ControlSignals/Phase*`**, so by itself it does not
  check these nodes. The node tests apply its check
  (`ControlGraphLayout.Check`) to every graph they make, and the M10
  scene tests will do the same for the bridge scenes' graphs.
- *Begin Payload* of *Channel Strands* applies to `Begin` only; `End`
  carries 1.
- A wrong option is reported on the node. Control Signals also
  reports the output that the failed port feeds.

Notes for the next milestone: *Stream Signals* follows *Channel
Signals*. It claims the inputs of the namespace `stream` with the
graph's kinds and types, writes only the entries that resolve, and
resets the target's executor at `OnStreamBegin` (K2). `Demos.md` §4
has a placeholder ("§... when M9 builds it") to fill.

### M9: Stream Signals (2026-12-16) Done

Built:
- `StreamSignals` (runtime of the bridge), an `IStreamHandler` and a
  frame contributor on the pooled object, beside its
  `ControlSignalTarget`. It claims the inputs of the namespace
  `stream` with the graph's kinds and types. Each frame it writes the
  fields and built-in values of its own stream, and `begin` and `end`
  with their offsets in the frame. At `OnStreamBegin` it resets the
  target's executor (`Reset`, as K2 decided), so a reused object
  starts from rest.
- `ChannelRequestNames.Stream` and `TryParseStream` (the names
  `stream:<signal>[;payload=<field>]`).
- The node *Stream* (`StreamNode`), with one lane. The nodes now share
  a base, `ChannelSchemaNode` (schema, added fields, the port list);
  `ChannelNodeBase` adds the channel to it.
- `StreamSignalsTests` (7 tests) and a *Stream* test in
  `ChannelNodeTests`.

Verified by machine:
- `Sonosthesia.Channels.Signals.Tests.EditMode`: 53 passed.
  `.Tests.Spikes`: 4 passed.
- `Sonosthesia.Channels.Tests.EditMode`: 167 passed (with
  `ChannelsDependencyTests`).
- Signals checks, all at the counts M0 recorded:
  - `Signals.Tests.EditMode` 141, `.Spikes` 6, `Timeline` 11,
    `Timeline.Spikes` 4, `Xas` 120, `Xas.Text` 6, `Slots` 38,
    `Xas.Tests` 45, `ProcGeo.Signals` 6;
  - `ControlSignals.SceneTests` 51 passed and 16 ignored;
  - `ControlSignals.PlayModeTests` 19 passed (282 s);
  - `git diff --stat` on the signals and XAS packages is empty, and
    nothing is untracked there.
- Measured (`StreamSignalsTests`):
  - with a pool that deactivates free objects, **1411 bytes per
    begin** (100 begins on 8 objects): the target rebuilds when its
    object is activated (`OnEnable`);
  - with the objects kept active, 0 bytes;
  - 64 objects in steady frames, 0 bytes.

Captures: none (scene 6 of M10 shows it).

Docs: `Design.md` §12.3 (*Stream Signals* as built, the state at a
new stream) and §19 (the deactivation cost). `Demos.md` §4 (the
*Stream Signals* form). `Backlog.md` §8: "a target rebuilds when its
object is activated", the cost above, as a need of Control Signals.

Owner checks open: none new.

Deviations:
- **The binding is kept while the object is inactive.** It is made in
  `OnEnable` if there is none and disposed in `OnDestroy` only, so the
  frequent `SetActive` of a pool costs no new binding. The target's own
  rebuild at activation is a Control Signals behaviour, not changed
  (rule 1); it is the 1411 bytes.
- **The resolve is cached by the graph** the target holds. On a cache
  hit the problems found before are reported again, since a rebuild
  clears them.
- **The schema is checked twice**: against the declared schema at the
  resolve, and against the real channel at the first stream.
- **Whether a target evaluates on an inactive object** (K3) is checked
  by scene 6 in Play Mode (M10), not here: in Edit Mode a target
  evaluates only when asked.
- Problems are prefixed `Stream Signals: `, as those of *Channel
  Signals* are prefixed `Channel Signals: `.

**Hand-over note: the three forms of the bridge, and when to use which.**

1. **The channel summarised: *Channel Signals* and the node *Channel
   Summary*.** One target reads a channel as a whole: `count`, the
   `begun` and `ended` events, and each field reduced over the live
   streams (max, min, sum, mean, latest, oldest). Use it when the
   channel drives one thing: a room light by the number of touches, a
   text, a burst at each begin.
2. **The first K strands as lanes: *Channel Signals* and the node
   *Channel Strands*.** One target reads strands 0 to K−1 (K at most
   64) as lanes of one wire, each with its gate, age, fields and
   events. Use it for a fixed set of things that each follow a strand,
   through a route group. A stream beyond K is not seen, and the target
   says so.
3. **A graph per stream: *Stream Signals* and the node *Stream*.** The
   pool's prefab carries a target and *Stream Signals*; every object
   runs the same graph on its own stream, from rest at each begin. Use
   it when each stream has its own object: the main road for "a thing
   per note". Keep the pool's objects active (the pool's *Deactivate
   When Free* off) where begins are frequent, or each begin costs the
   target's rebuild (about 1.4 KB).

What K2 decided: a source can reset a target through
`ControlSignalTarget.Executor.Reset(ControlDiscontinuity.Reset)`,
which Control Signals already offers. *Stream Signals* does this at
each begin, and Control Signals is not changed.

Notes for the next milestone: the scenes. Scenes 1 to 4 are channels
alone; 5 to 7 build their graphs from code with
`ControlSignalsDemoUtility`, which is called and not changed (D14).

### M10: the scenes (2026-12-16) Done

Built:
- Seven scenes in `Unity/Assets/Scenes/ControlChannels/Phase2`, with
  their materials, prefabs and (for 5 to 7) graphs in `Graphs/`:
  `1 Map`, `2 Envelopes`, `3 Smooth`, `4 Merge Split Limit` (channels
  alone), `5 Summary Graph`, `6 Stream Graphs`, `7 Strand Lanes` (the
  bridge's three forms).
- `ControlChannelsPhase2Builder` (`Assets/Editor/ControlChannels`):
  scenes 1 to 4, and every scene's names and numbers, which the tests
  read. Menu *Sonosthesia > Control Channels > Phase 2*.
- `ControlChannelsBridgeBuilder` (`Assets/Editor/ControlChannelsBridge`,
  no assembly definition): scenes 5 to 7 and their graphs, built with
  `ControlSignalsDemoUtility`, called and not changed (D14). *Create
  All* writes the seven.
- Tests: `ControlChannelsPhase2SceneTests` (29 cases: one per scene as
  in §5.10, plus no foreign component in scenes 1 to 4, no problem
  after a second in any scene, the bridge graphs' layout, and 0 bytes
  over 1000 frames of each scene's scripts);
  `ControlChannelsPhase2PlayModeTests` (each scene ten seconds, a
  capture, and in scene 6 no target evaluating on a free object).
- `StreamGlow` (the section's demo handler) reads a colour field, and
  its fade over the tail can be turned off (for a level that falls by
  itself).

Verified by machine:
- `Sonosthesia.ControlChannels.SceneTests`: 44 passed (Phase 1's 15,
  Phase 2's 29).
- `Sonosthesia.ControlChannels.PlayModeTests`: 15 passed (162 s): the
  twelve scenes with no warning or error but scene 7's own; Phase 1's
  collisions (42 bursts for 42 collisions) and their 0 bytes; scene 6
  over 9 s, no target evaluated on a free object (14425 free-object
  frames, 40 objects made, a peak of 40 in use).
- Allocation over 1000 frames after 2000 of warm-up: 0 bytes in scenes
  1 to 5 and 7; scene 6, 1928 and 2304 bytes per begin in two runs (88
  begins each), all of it the target's rebuild when the pool activates
  an orb (M9).
- No problem on any hub, operation, pool, sequencer, source or target
  after a second, except scene 7's: "Channel Signals: …" naming the
  channel `notes`, because its ninth stream is on strand 8.
- *Create All* of both phases: no warning.

Captures: one of each scene (`Unity/Temp/ControlChannelsScenes`),
opened and described in `Demos.md` §6; Phase 1's five taken again and
compared with their lines in §5.

Docs: `Demos.md` §6 (the seven scenes, how each was checked, its
capture), §5 (Phase 1 checked again, dated), §4 (the cost of a begin
measured in scene 6), §7 (the tests). `Design.md` §12.3 and §19, and
`Backlog.md` §8: the cost of a begin, 1.4 to 2.3 KB. `Backlog.md` §1:
the two owner checks of M10.

Owner checks open: the two of §7 for M10 (in `Backlog.md` §1), with
one question added: are the lamps' brightness and colours right now
that their emission shows.

Deviations:
- **Identity comes through a copied field.** An operation's output
  stream has its own StreamId, so the tests of scenes 1 and 3 match an
  output to its input by the `pointer` id, which *Map* and *Smooth*
  copy by name. Scene 1's `keys` row declares `pointer:id:fixed` for
  that.
- **Emission had never shown, in either phase.** URP validates a
  material each time it loads it, and keeps `_EMISSION` only when the
  lighting flags include *Realtime Direct Emission*.
  `ControlChannelsDemoUtility.Lit` set the indirect flag alone, so the
  keyword went at the next load. Phase 1's lamps were lit through their
  base colour only, and scenes 6 and 7 (slots that write emission
  alone) stayed dark. `Lit` now sets both flags and saves the material
  at once. The emission given to `StreamGlow` came down from 4 to 1,
  and both phases were rebuilt and checked again.
- **The bridge builder has no assembly definition**, so that it
  compiles into `Assembly-CSharp-Editor` with
  `ControlSignalsDemoUtility` (as `ReactiveGeometryPhase7Builder` does).
  Its constants are in `ControlChannelsPhase2Builder`, which the test
  assemblies can reference. For that, the section's editor and demo
  assemblies are now `autoReferenced`.
- **Scene 7 warns once in the Console**: Control Signals logs a target's
  problem as a warning. The Play Mode test allows that warning and
  requires the problem.
- **Scene 6 allocates at each begin** (above); the other six allocate
  nothing.
- The scene test assemblies reference the Control Signals assemblies
  they need for scenes 5 to 7. Scenes 1 to 4 are checked for foreign
  components all the same.

**Hand-over note: what to open and what to try.** Run **Sonosthesia >
Control Channels > Phase 2 > Create All**, then open each scene in
`Assets/Scenes/ControlChannels/Phase2` and press Play.
- `1 Map`: press on the pad and drag up and down. The lamp stays at the
  step where you pressed and brightens as you go up. Drag sideways:
  it still stays. Select `Channels` to see `pad` and `keys` side by
  side in the hub's table.
- `2 Envelopes`: watch the hold row against the pulse row. The short
  note (64) never reaches its sustain; the hold lamps fade over 0.9 s
  after their note ends, the pulse lamps whatever the note's length.
- `3 Smooth`: the blue ball trails the shaking red one; at the second
  stroke it starts at its own place, not from where the first ended.
- `4 Merge Split Limit`: select `Channels` to read the order of the step
  and each row's counters (`low`: begun 4, stolen 1 per loop).
- `5 Summary Graph`: touch the pad with the mouse while the scripted
  fingers play: the count, the light and the bursts follow. Open
  `Graphs/5 Summary Graph` in the Graph Toolkit window.
- `6 Stream Graphs`: forty orbs, one graph each. Select one in use and
  look at its *Control Signal Target*; select the pool and untick
  *Deactivate When Free* to compare.
- `7 Strand Lanes`: eight lamps from eight strands; select `Signals` to
  see the problem the ninth stream raises.

Notes for the next milestone: the measurements' tests are written and
compile, not run: `ChannelOperationPerformanceTests` (the channels
package), `BridgePerformanceTests` (the bridge) and
`ControlChannelsPhase2Measurements` (scene 6 at 8, 64 and 256), all
explicit, category `ChannelsPerformance`.

### M11: the numbers (2026-12-16) Done

Built:
- `ChannelOperationPerformanceTests` (`com.sonosthesia.channels`,
  `Tests/EditMode`, on the operations' fixture): each operation, and
  the chain *Map*, *Envelope*, *Smooth*, at 8, 64 and 256 streams, four
  fields written per input stream per frame; the cost is the frame
  with the operation less the frame without it.
- `BridgePerformanceTests` (the bridge, `Tests/EditMode`): one
  evaluation of a target reading a channel through *Channel Signals*,
  summary and eight strands, at 0, 8 and 64 streams.
- `ControlChannelsPhase2Measurements` (`Assets/Tests/ControlChannels`):
  scene 6 at 8, 64 and 256 objects, a frame and the first begin of
  every object.
- All explicit, category `ChannelsPerformance`; reports in
  `Unity/Temp/ChannelsPerformance`.

Verified by machine: the category, with Phase 1's six: 16 passed
(87 s). Every case asserts 0 bytes in steady frames, and every one
holds. The allocation of each scene's scripts over 1000 frames is the
scene test of M10.

Measured (Debug code, i7-11800H; `Design.md` §20.15 has the tables):
- an operation, about 1 to 2.5 µs a stream a frame; the chain of
  three, 5.4 to 7.6 µs;
- *Channel Signals*: a summary graph 4.5 µs with no stream, 19 µs at
  64; eight strands, about 20 µs at 8 streams and beyond;
- scene 6: 5.3 to 6.2 µs per object a frame (K3 measured 4 to 5 µs for
  the evaluation alone); 12.6 to 14.5 KB at an object's first begin.

Captures: none.

Docs: `Design.md` §20.15 (new), §12.5 (points to it), the status at
the top.

Owner checks open: none new.

Deviations:
- **`Contribute` is not timed alone.** The bridge's numbers are of one
  evaluation of the target, which calls the source's `Contribute`, and
  then runs the graph. Timing `Contribute` apart would need a hook
  inside Control Signals' evaluation, which the bridge does not have
  (rule 1). The graph is small, and the difference with no stream
  gives the cost per stream.
- **An operation's cost is a difference**, the frame with and without
  it, because an operation cannot run without the step. The spread
  between runs is up to a third at 64 streams.
- The first begin of an object (12.6 to 14.5 KB) includes making it
  from the prefab, which the plan did not ask for; it is reported
  because a scene that must not hitch reserves its pool at load.

Notes for the next milestone: the close-out. The phase changed
nothing in the signals packages so far (M9 checked it); check it again
over the whole phase.

### M12: phase report and close-out (2026-12-16) Done

Built:
- Scene `1 Map` gained the held envelope of the first aim: a row
  `lit` and a *Channel Envelope* from `keys`, its lamps on `lit`. The
  hand-over note of M5 said scene 1 would be that set-up, and M10 had
  built the map alone. `StreamGlow` takes a second field that scales
  its level (the envelope times the finger's height), because the
  envelope reads its scale at the begin only. The scene test checks
  the envelope held and released against the one worked out by hand.
- The phase summary at the top of §9.

Verified by machine (the whole set, after the last change):
- `Sonosthesia.Channels.Tests.EditMode` 167 passed;
  `.Channels.Signals.Tests.EditMode` 53; `.Channels.Signals.Tests.Spikes`
  4; `.Channels.Interaction.Tests.EditMode` 17;
  `.Channels.Interaction.Tests.PlayMode` 7;
  `Sonosthesia.ControlChannels.SceneTests` 44;
  `Sonosthesia.ControlChannels.PlayModeTests` 15 (163 s).
- `Sonosthesia.Signals.Tests.EditMode` 141 passed, its tooltip and
  layout tests with them, which find the bridge's three nodes.
- The explicit `ChannelsPerformance` category: 16 passed (M11).
- `git diff --stat d4b75c3` on the signals and XAS packages and on
  `ControlSignalsDemoUtility.cs`: empty; nothing untracked there.
- The other Control Signals assemblies were not run again at M12: no
  file of theirs changed after M9, when they all passed (§9, M9).

Captures: scene 1 taken again with its envelope and looked at (the two
keys held at the sustain).

Docs: this plan moved to `Done/`; `Design.md` (status, §12.3, §12.5,
§19, §20.15), `Demos.md` (§3, §4, §6.1, the status), `Backlog.md`
(Phase 2 out of §3, the owner checks of the phase in §1, what it
leaves in §4 to §6 and §8), `Overview.md` (status, documents, phases),
`Phase3-InteractionAndR3.md` (its status and link);
`Unity/AGENTS.md` (read first, the layout of the scenes and the bridge
builder, the test counts, invariant 7 of Control Signals beside
`procgeo.signals`); the root `AGENTS.md` (the section's paragraph and
its line in the folder table). Every reference to this plan's path was
searched for (documents, `AGENTS.md`, code) and points to `Done/`.

Owner checks open: all of §7, and the fifth aim (above).

Deviations:
- **The removal of the bridge was not tried** (the fifth aim), as the
  plan allowed when it could not be done safely with the shared Editor.
- **Scene 1 changed at the close**, after M10 had described it; its
  description, test and capture were brought up to date with it.

