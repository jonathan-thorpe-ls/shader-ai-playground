# Control Channels - Phase 2: Strands in the Builder, and Interaction

Implementation plan for the second phase of Control Channels: the
graph learns that a lane can be a strand (state that starts afresh with
each stream, an envelope held by a gate), the interaction layer of 1.x
is rebuilt on channels (endpoints, gates, groups, touch volumes, hands
and controllers), and R3 is offered as an optional adapter.

**Status: planned on 2026-12-16. Nothing is built. It starts when
[Phase 1](Phase1-StreamsAsLanes.md) is finished.** It was written
before Phase 1 was built, against the design and not against code: M0
corrects it.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md), as Phase 1 left it. Sections 9.2, 10 and 12
  are what this phase builds.
- The Phase 1 plan and its log (in `Done/` once it is finished): its
  rules, its measured costs (M1, M12) and its deviations.
- Control Signals [Design](../ControlSignals/Design.md): §5.4 and
  §18.9 (lanes), §6 (the compiled format), §7 (the executor), §8
  (time), §15.1 (adding an operation), §15.7.
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the Control Signals
  invariants and recipes. This phase changes that code.
- [XR Interaction Overview](../XRInteraction/Overview.md): the area
  whose scope the XR package of this phase enters (§2.2, D9).
- [Done/Preliminary.md](Done/Preliminary.md) §3.5 (defects 10 to 12)
  and §7.2 (what was read about R3). A log, not the design.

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

Phase 1 shows a stream on a strand. Its limit is that the graph does
not know a strand from any other lane: a filter glides from the last
stream's value into the next one's, and an envelope cannot be held for
as long as a finger stays down. This phase lifts that limit, then
builds on it the part of 1.x that needed it most: spatial interaction.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline after Phase 1, and this plan corrected against the code | M0 |
| B | In Control Signals: strand reset, the *Gate Envelope* and *One Euro* operations, and a decision on idle strands | M1 to M5 |
| C | R3: whether it installs and what it costs, then the adapter package | M6, M7 |
| D | The interaction layer: endpoints, layers, the `touch` schema, touch volumes and actors, gates, groups, kill zones | M8 to M11 |
| E | XR: hands and controllers as touch actors | M12, M13 |
| F | Nine demo scenes, the measurements, the close | M14 to M16 |

**Done when:**

1. A stateful chain on a strand starts each stream from that stream's
   own values (M2), and every graph compiled before the change gives
   the same outputs as before (the Control Signals assemblies and
   scene tests pass with their Phase 1 counts).
2. *Gate Envelope* and *One Euro* are ordinary operations, with the
   tests the recipe asks for (M3, M4).
3. An actor that enters a touch volume makes a stream with the raw
   fields of the `touch` schema, whether the actor is a physics
   object, a scripted hand or a tracked hand (M9, M13; the tracked
   hand is the owner's check).
4. Gates, groups and kill zones hold under test, including the three
   1.x defects they replace (M9 to M11).
5. The R3 adapter passes its tests and its cost per stream is on
   record; or the install failed and the evidence is recorded (M6,
   M7).
6. Nine scenes are built by their builders and pass their tests
   (M14).

Not in phase 2, and not to be started: channel wires, *Channel Out*,
operations that make or move streams, MIDI (Phase 3); gestures beyond
the hand-shape gate (they belong to XR Interaction); grab constraints
and interaction fields on geometry (XR Interaction); haptics; a
consumer for the sound engine; any XR setting for the Android build
target; an Input System action asset of this section's own.

1.x features this phase ports ([Design](Design.md) §16): the *Hold*
envelope and the One Euro filter; `InteractionEndpoint`, layers and
domains; `InteractionGate`, `InteractionAffordanceGate`,
`InteractionLayerMatch`; the parent chain of `TouchNode`;
`ZoneTouchStreamKiller`; `TouchSource`, `TouchActor`, `TouchEvent` and
the touch extractors (as raw fields); the hand-shape gate;
`TorqueAffordance`, `DragAffordance`, `MeshNoiseAffordance`,
`PathNoiseAffordance`.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

As Phase 1 §2.1. Those that shape this phase:

| Question | Decision |
| --- | --- |
| How far into the graph | **One phase per level.** This phase is Level 2: strands in the builder. It changes `com.sonosthesia.signals`. The root `AGENTS.md` keeps areas apart "unless a plan says otherwise": this is that plan |
| R3 | **An optional adapter package.** Interaction packages may depend on it |
| Sources inside the first three phases | **Physics touch and collisions, and XR hands and controllers**, are this phase's |
| Where interaction code lives | **Extension packages**, not the core |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | How a strand's state is reset | A source node names, per lane, an event that resets the lane. The builder records it on each stateful operation of that lane; the executor clears that operation's state when the event is present. The compiled format goes from version 5 to 6 | §5.1 |
| D2 | What a reset reaches | Every stateful operation whose lanes come from the node, through any number of nodes, up to the first node that leaves lanes (*Reduce*, *Pick*). On by default in *Channel Strands*, with an option to turn it off | §5.1 |
| D3 | The gate envelope's timing | It follows a continuous gate, and takes optional `Begin` and `End` events for times within the frame. Its value is a function of those times, so it does not depend on the frame rate | §5.2 |
| D4 | Idle strands | Measured, and a proposal made. No skip is built without the owner's word | §5.4 |
| D5 | How R3 is installed | As its README says: the core library from NuGet through NuGetForUnity, `R3.Unity` from its git URL. This adds two entries to the manifest and files under `Unity/Assets` | §5.5 |
| D6 | Who may depend on R3 | Only `com.sonosthesia.channels.r3`. An interaction package that wants R3 puts that code in an assembly compiled only when R3 is present | §5.5 |
| D7 | Layers | A 32-bit mask of this section's own, with names in one settings asset. No XR Interaction Toolkit type | §5.6 |
| D8 | The `touch` schema | One schema for physics actors and hands. `pinch`, `curl` and `grip` read 0 for an actor that is not a hand | §5.6 |
| D9 | Where XR code lives | `com.sonosthesia.channels.xr`, built by this phase. [XR Interaction](../XRInteraction/Overview.md) keeps gestures, constraints and its own roadmap; its document is not edited here | §5.9 |
| D10 | Which XR packages | XR Plug-in Management, OpenXR and XR Hands, at the versions the Package Manager resolves for Unity 6000.7. No XR Interaction Toolkit. OpenXR is enabled for the desktop target only, and XR does not start with the application | §5.9 |
| D11 | Scenes that use `com.sonosthesia.procgeo` | Allowed in `Unity/Assets/Scenes/ControlChannels`: a scene may use any package. No channels package depends on procgeo | §5.10 |
| D12 | Checkpoints | Hand-over notes at M5, M11 and M14, and the work goes on | §8 |

## 3. Rules

The rules of Phase 1 §3 apply, with these changes and additions.

1. **Work only on** the channels packages, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, and, for stage B
   only, `Unity/Packages/com.sonosthesia.signals` with the Control
   Signals documents that describe what changed
   (`Docs/ControlSignals/Design.md`, `Manual.md`, `Backlog.md`) and
   the Control Signals lines of
   [`Unity/AGENTS.md`](../../Unity/AGENTS.md). Stages C and E add
   entries to `Unity/Packages/manifest.json` (D5, D10).
2. **A change to Control Signals is a general feature.** It names no
   channel type, follows the recipes of
   [`Unity/AGENTS.md`](../../Unity/AGENTS.md), and keeps the eight
   invariants. The signature table stays the only definition of an
   operation. A format change bumps
   `CompiledControlGraph.CurrentFormatVersion` and the importer
   version together.
3. **Graphs that existed before give the same outputs.** Each
   milestone of stage B runs every Control Signals assembly and the
   scene tests before and after, and regenerates the demo scenes
   where the format changed.
4. **A time-dependent operation has a frame-rate test** (30 and 120
   frames per second) and a reset test.
5. **Installing a package is recorded**: its name, the version
   resolved, its licence, and every file it added outside
   `Unity/Packages`. If an install asks for an account, a licence
   acceptance or a download outside the Package Manager and
   NuGetForUnity, stop and ask the owner.
6. **No XR setting touches the Android target**, which the sound
   section builds an APK from. XR does not initialise at start-up.
7. **No test needs a device.** Hands, controllers and pointers are fed
   by scripted providers. A device is for the owner's checks.
8. **R3 stays at the edge.** No R3 type in the core, in the path of
   `Contribute`, or in an assembly that compiles without R3.
9. **Facts marked [memory]** were not checked by the planner. Confirm
   each before relying on it, and record what was found.

## 4. Environment and starting point

### 4.1 Environment

As Phase 1 §4.1.

### 4.2 What Phase 1 is expected to leave

M0 checks each row against the code and corrects §5 where Phase 1
built something else.

| Phase 1 | What this phase expects | If it is not so |
| --- | --- | --- |
| M1, M12: costs at 8, 16 and 64 strands, live and idle | The numbers M5 reasons from | Measure them in M0 |
| M3: the step, end reasons, tails | `Gated` and `Killed` exist as reasons; a source can end a stream of its own at any time | Add what is missing to the core, with tests |
| M4: the hub | A component finds a channel by name from its transform | As built |
| M5, M6: *Channel Signals*, *Channel Strands* | The node is a `ControlSourceNode` with one lane per strand and a `Begin` port | §5.1 is written against whatever the node is |
| M9: pointer source | A provider interface with a scripted provider | The pattern is repeated for hands (§5.9) |
| M10: collision source | `source` and `actor` hold instance identifiers | M8 changes them to endpoint identifiers |
| Rule 5 of Phase 1 | An allocation meter that works in this Editor, in the core tests | Copy the technique again |

### 4.3 The code this phase changes

Read on 2026-12-16 at `31c6246`. Paths are under
`Unity/Packages/com.sonosthesia.signals`.

- **State per operation.** `ControlOp`
  (`Runtime/Core/CompiledControlGraph.cs`) holds `StateOffset`,
  `DoubleStateOffset` and `IntStateOffset`; the executor owns three
  arrays that every operation slices
  (`Runtime/Core/ControlGraphExecutor.cs`). A reset today is for the
  whole graph: `ControlTimeStep.Reset` clears the state and the
  activity.
- **Lowering** (`Runtime/Compilation/ControlGraphBuilder.Lanes.cs`,
  1127 lines): a node that runs N lanes becomes N copies; copy `k`
  keeps the node's context and its label gains the key. The compiled
  format, the executor and the signatures know nothing of lanes, and
  `ControlLaneTests` asserts that a graph with lanes builds the same
  data as N hand-made copies.
- **The format** is version 5. The importer carries its own version
  in `[ScriptedImporter(N, ...)]`.
- **Operations** are added by the recipe of Control Signals Design
  §15.1: opcode, signature, executor case, editor node, tooltip texts,
  tests. `Envelope` keeps its trigger times as doubles so that its
  value is a function of time.
- **Source nodes.** `ControlSourceNode` gives `LaneKeys` and a
  description per port and lane.

## 5. Design fixed for this phase

As Phase 1 §5: names are proposals, and anything not stated is the
implementer's choice, recorded when later work depends on it.

### 5.1 Strand reset (M1, M2)

```mermaid
flowchart LR
    N[Channel Strands<br/>lane k: fields, Begin] --> A[Smooth, lane k] --> B[Sample And Hold, lane k] --> R[Reduce]
    N -. "reset event of lane k = Begin, lane k" .-> A
    N -. " " .-> B
    R --> O[Output]
```

- **In the builder.** A node that makes lanes may declare a reset: one
  event per lane. Lane inference already gives each port its lanes and
  the input that set them; the same pass carries "these lanes reset on
  that node's event". At lowering, copy `k` of a stateful operation
  whose lanes carry a reset records the location of lane `k`'s event
  port. A node that leaves lanes (*Reduce*, *Pick*, *Unpack*) ends the
  reach of the reset (D2). When two inputs with lanes and different
  resets meet in one operation, the first connected input wins, as it
  does for keys.
- **In the format.** `ControlOp` gains one field: the event port that
  resets it, or −1. Version 6.
- **In the executor.** Before an operation with a reset port runs, if
  that port holds an event this frame, its state slices are cleared
  and it runs as on a discontinuity. Nothing else changes; an
  operation with −1 costs one comparison.
- **In the editor.** `ControlSourceNode` gains a way to name the reset
  port. *Channel Strands* names `Begin`, with a *Reset On Begin*
  option (on by default). When the option is on and nothing is
  connected to `Begin`, the node still creates the begin inputs.
- **M1 is a spike**: the smallest version of the above on one
  operation (`Smooth`), to find what the lowering pass needs and what
  `ControlLaneTests` must now assert. If the builder cannot carry the
  reset without a change to how lanes are inferred, stop and report
  before M2.

What the tests pin down:

| Rule | Test idea |
| --- | --- |
| With reset, `Smooth` on strand `k` starts a new stream at that stream's value | Two streams in turn on one strand, far apart in value |
| Without the option, the result is Phase 1's | |
| Only lane `k` resets | Strand 0 turns over; strand 1's filter is untouched |
| The reset stops at a node that leaves lanes | A `Smooth` after `Reduce` keeps its state |
| A graph with no reset compiles to the same data as before, apart from the version and the −1 fields | Every graph of the other tests |
| A graph with lanes and a reset equals N hand-made copies with the reset set by hand | |
| The reset costs 0 bytes | |

### 5.2 Gate Envelope (M3)

A new operation, float only.

| Port or parameter | Meaning |
| --- | --- |
| `Gate` (continuous float) | Up at or above *Threshold* |
| `Begin`, `End` (event float, optional) | The times of the rise and the fall within the frame. Without them, the frame time of the crossing |
| *Attack*, *Decay*, *Sustain Level*, *Release* | Seconds and a level, as `Envelope` |
| *Threshold* | 0.5 by default |
| *Scale* | None, or the payload of `Begin` |
| `Out` | The envelope |

- State: the time of the rise and of the fall as doubles, and the
  level at the fall. The value is computed from them, so the same
  events give the same curve at any frame rate.
- A rise during the release restarts the attack from the current
  level.
- On a reset (a discontinuity, or a strand reset) the envelope is at
  0, or at the sustain stage if the gate is up.
- The node goes in the group of `Envelope`; its tooltip says when to
  use which.

### 5.3 One Euro (M4)

A new operation for the arithmetic types: the adaptive low-pass filter
of Casiez, Roussel and Vogel (2012) **[memory]**: read the paper or a
permissively licensed implementation before writing it, and name the
source in the file. Parameters: *Minimum Cutoff*, *Beta*, *Derivative
Cutoff*. It integrates with the time step only, holds on a stationary
frame and snaps to its input on a reset. Its tests: a step input
settles; a noisy still input is smoothed more than a fast move; with a
strand reset it starts at the new stream's value.

### 5.4 Idle strands (M5)

Measure the cost of the copies of free strands on the Phase 1 graph and
on the largest graph of this phase, at 8, 16 and 64 strands. Write the
numbers and a proposal: leave it, skip the operations of a lane whose
`active` is 0, or the run-time loop over lanes that the Control Signals
backlog already lists. Build nothing without the owner's word (D4).

### 5.5 R3 (M6, M7)

What the study read in the R3 README on 2026-12-15
([Done/Preliminary.md](Done/Preliminary.md) §7.2): the core library is
installed from NuGet through NuGetForUnity, and `R3.Unity` from
`https://github.com/Cysharp/R3.git?path=src/R3.Unity/Assets/R3.Unity`;
Unity 2021.3 is the minimum; the README names an extra step about
`Microsoft.Bcl.AsyncInterfaces` for recent Unity versions; the licence
is MIT. Not confirmed: the NuGet dependencies, IL2CPP, the current
version.

**M6 is a spike with a gate.**

1. Install as the README of the day says (rule 5). Record every entry
   and file added.
2. Compile, and run the existing test assemblies of the project: none
   may change.
3. Write the scenario of Phase 1's `1 Sequencer Lamps` against a
   hand-made `Observable<Observable<T>>`, and measure allocation per
   stream and per update (the profiler counter).
4. Build a player with IL2CPP if a build module is installed (the
   Windows player first; Android through the route of the sound
   section's builder only if the owner agrees, since it shares that
   target). Say what was not run.

If the install fails, or changes another section's tests, remove it,
record the evidence and stop stage C: the adapter goes to the backlog.

**M7, the adapter** ([Design](Design.md) §12), in
`com.sonosthesia.channels.r3`:

- `ObserveStreams()` on a channel: an `Observable<ChannelStream>` that
  gives the streams in flight first. `ChannelStream` objects are
  pooled; each has `Id`, `Parent`, `Strand`, `Values`, and the
  observables `Updated` (once per frame while live), `Ended` (the
  reason) and `Freed`.
- A writer fed by observables: each inner observable sets fields and
  ends the stream when it completes; a subscription that is disposed
  ends its streams.
- It is driven by an `IChannelListener` and reads the table; it holds
  no state of its own about the life cycle.
- Tests with R3's fake providers: a late subscriber gets the stream in
  flight; two subscribers see the same values; disposal leaves no
  listener and no live stream; the cost per stream is recorded.

### 5.6 Endpoints, layers and the touch schema (M8)

In `com.sonosthesia.channels.interaction`
([Design](Design.md) §10.2).

- `InteractionEndpoint`: a component with a domain (a name), layers
  (`InteractionLayers`, a 32-bit mask), and at run time an identifier
  that the registry issues and does not reuse in a session.
  `InteractionEndpoints.TryGet(id, out endpoint)`.
- Layer names live in one `InteractionLayerSettings` asset that only
  the Editor reads, for the mask's drawer.
- Two endpoints may interact when their layers intersect and their
  domains are equal or one is empty.
- The `touch` schema is registered (Design §4.1). The pointer and
  collision sources of Phase 1 write endpoint identifiers in `source`
  and `actor` when an endpoint is present, and 0 otherwise.

### 5.7 Touch volumes and actors (M9)

- `TouchSource`: a collider that is a volume, a channel name, and the
  frame of reference for the raw fields (its own transform).
  `TouchActor`: a collider that enters volumes. Each has, or adds, an
  endpoint.
- A stream begins when an actor enters and the admission rules allow
  it (§5.8), and ends when it leaves (`Released`), after an optional
  maximum length (`TimedOut`), or when either side is disabled
  (`SourceLost`).
- Raw fields, computed at the physics step in the source's local
  space: `position`, `velocity`, `speed`, `distance` (from the
  source's centre, or along its local up axis: an option), `twist`
  (the actor's rotation about the source's up axis since the begin),
  and `pinch`, `curl`, `grip` from the actor if it provides them.
- Contact may be found with trigger callbacks, as in 1.x, or with
  overlap queries each step. M9 chooses the one that its tests can
  drive without a device and without flakiness, and records why.
- Tests named after 1.x: the maximum length ends only its own stream,
  and a new stream by the same actor is untouched (defect 10); the
  gates are checked once per step, not twice (defect 10); no LINQ and
  no allocation per step ([study](Done/Preliminary.md) §3.4).

### 5.8 Gates, groups and kill zones (M10, M11)

- `InteractionGate`: a component on an endpoint with
  `Allows(in InteractionCandidate)`, and a *Continuous* flag. Built
  in: *Approach* (the actor's direction of entry within a cone of the
  source's axis) and *Distance*. A continuous gate that closes ends
  the stream with `Gated`.
- `InteractionGroup`: on any object above sources. *Maximum
  Concurrent* and *When Full* (`Refuse`, `Steal Oldest`). A begin asks
  every group above its source, and each applies its own setting. A
  group that steals ends the oldest stream among its sources with
  `Stolen`, whichever channel it is on.
- `InteractionKillZone`: a volume. An actor that enters has its
  streams ended with `Killed`, and none begins while it is inside.
- Tests named after 1.x: an ancestor's own limit and rule are applied
  when the request comes from a child (defect 11); a gate that closes
  after the begin ends the stream (defect 12); a stream with no value
  cannot exist, so nothing throws (defect 12).

### 5.9 Hands and controllers (M12, M13)

In `com.sonosthesia.channels.xr`.

- **Packages** (D10): `com.unity.xr.management`, `com.unity.xr.openxr`
  and `com.unity.xr.hands` **[memory]**: confirm the names and take
  the versions the Package Manager resolves. Rules 5 and 6.
- **Providers.** `IHandPoseProvider` gives, per hand and per frame:
  whether it is tracked, the poses of its joints, and `pinch`, `curl`
  (per finger) and `grip` as numbers. `IControllerPoseProvider` gives
  a pose, a trigger and a grip. One implementation of each reads the
  XR packages; a scripted one plays recorded or procedural poses.
- **Actors.** `HandTouchActors` puts a `TouchActor` on the chosen
  joints (fingertips and palm by default) and feeds their poses and
  hand values. `ControllerTouchActor` does the same for a controller.
  From there a hand is a touch actor like any other.
- **Hand-shape gate.** An `InteractionGate` that allows a stream only
  while the hand's values are within given ranges (a pinch above 0.7;
  an open hand). This is the one 1.x gate that needed XR.
- M12 ends with the project compiling and every existing test
  unchanged, with XR installed and not started.

### 5.10 The scenes (M14)

Under `Unity/Assets/Scenes/ControlChannels/Phase2`, as Phase 1 §5.10.

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Strand Reset` | The same graph twice, with and without *Reset On Begin*: a smoothed colour and position per stream. Without it each new stream slides in from the last one | Scene test: with reset, the first frame of a stream equals its own value |
| `2 Held Envelope` | A pad where each pointer holds a light for as long as it is down: *Gate Envelope* beside the *Envelope* of Phase 1 | Scene test against the envelope worked out by hand, at two frame rates |
| `3 Touch Pads` | Three volumes and moving actors (scripted, and one that follows the mouse). Markers follow `position`; size follows `speed`; height follows `distance` | Play Mode test with scripted actors |
| `4 Gates` | A pad that answers only from above (*Approach*), and two layers that ignore each other | Play Mode test |
| `5 Groups And Kill Zone` | Six pads under two nested groups with limits of 2 and 3; a zone that ends what enters it. Counters on screen | Play Mode test against counts worked out by hand |
| `6 Drag And Torque` | A line per stream between its endpoints; a body turned by the `twist` of a touch | Play Mode test: the body turns; a line per stream |
| `7 Deform` | A procedural mesh pushed and rippled under each touch, through the deformer slots of `com.sonosthesia.procgeo` (D11) | Scene test: the slots receive one value per strand. M0 checks which package holds those slots after Reactive Geometry Phase 7 |
| `8 Hands` | Two hands (scripted when no headset is present) on the pads of scene 3; *One Euro* on the fingertip positions; a pad that needs a pinch | Scene test with the scripted provider. The tracked hand is the owner's check |
| `9 Double Tap` | A rule written with R3: two touches within 300 ms on one pad begin a stream on a second channel | Test with R3's fake time. Built only if M6 passed |

## 6. Milestones

"Signals checks" means: every Control Signals assembly and the scene
tests of [`Unity/AGENTS.md`](../../Unity/AGENTS.md) pass with the
counts M0 recorded, plus the new tests. "Core checks" as Phase 1 §6.

### Stage A: ground

#### M0: start of phase

- Confirm Phase 1 is finished, or record the owner's word to start
  earlier.
- `unity status`, the commit, the tree. Run every assembly this phase
  can affect and record the counts.
- Go through §4.2 and §4.3 against the code. Correct §5 and the
  milestones, and list every correction in the log.
- Find where the procgeo deformer slots are (scene 7).

**Docs:** `Backlog.md` and `Overview.md` show Phase 2 in progress.

### Stage B: strands in the builder

#### M1: spike, a reset for one operation

§5.1. Checks: the gate of §5.1; signals checks.

**Docs:** this plan's §5.1, corrected by what the spike found.

#### M2: strand reset

§5.1, for every stateful operation. Regenerate the Control Signals and
Phase 1 demo scenes (the format changed).

Checks: the table of §5.1; signals checks; the Phase 1 scene tests.

**Docs:** `Docs/ControlSignals/Design.md` §5.4, §6, §7, §15.7 and a
decision in §18; `Manual.md` (lanes; the format version); this
section's `Design.md` §9.2, §17.

#### M3: Gate Envelope

§5.2, by the recipe. Checks: attack, decay, sustain and release
against values worked out by hand; exact times from `Begin` and `End`
at 30 and 120 frames per second; a rise during the release; reset;
0 bytes; signals checks.

**Docs:** Control Signals `Design.md` §7.4, `Manual.md` §4 (the node),
`Backlog.md` (the idea "sustain held by an open gate" is done); this
section's `Design.md` §9.2.

#### M4: One Euro

§5.3, by the recipe. Checks: those of §5.3; signals checks.

**Docs:** as M3.

#### M5: idle strands

§5.4.

**Hand-over note** (checkpoint): the numbers, the proposal, and what
the graph can now do that it could not.

**Docs:** this section's `Design.md` §9.2 and §17; `Backlog.md`.

### Stage C: R3

#### M6: does it install, and what does it cost

§5.5. Checks: the four steps; the gate.

**Docs:** `Design.md` §12 and §18 (what was found); `Backlog.md` if
the gate closed.

#### M7: the adapter

§5.5. Checks: its tests; the core compiles and passes with the R3
package removed from the project (rule 8).

**Docs:** `Design.md` §3, §12.

### Stage D: interaction

#### M8: endpoints, layers, the touch schema

§5.6. Checks: identifiers are not reused; the registry finds and
forgets endpoints; the layer and domain rule; the Phase 1 sources
write endpoint identifiers; the Phase 1 scenes still pass.

**Docs:** `Design.md` §4.1, §10.2.

#### M9: touch volumes and actors

§5.7. Checks: each raw field against values worked out by hand for a
scripted path; the three ends; the tests named after defect 10;
0 bytes per physics step with eight actors.

**Docs:** `Design.md` §10.4.

#### M10: gates

§5.8. Checks: each built-in gate; a continuous gate ends with `Gated`;
the tests named after defect 12.

**Docs:** `Design.md` §10.3.

#### M11: groups and kill zones

§5.8. Checks: nested groups with different limits and rules; a steal
across two channels; a kill zone; the test named after defect 11.

**Hand-over note** (checkpoint): how to set up a pad and an actor, in
the fewest steps.

**Docs:** `Design.md` §10.3.

### Stage E: XR

#### M12: packages and providers

§5.9. Checks: rule 5's record; the project compiles; every existing
test assembly passes with the counts of M0; XR is not running after
entering Play Mode in a scene that does not ask for it; the scripted
providers give the poses they were given.

**Docs:** `Design.md` §3; [`Unity/AGENTS.md`](../../Unity/AGENTS.md)
(the XR packages and rule 6).

#### M13: hands and controllers as actors

§5.9. Checks, with scripted providers: an actor per chosen joint
follows its pose; `pinch`, `curl` and `grip` reach the `touch` fields;
a hand that loses tracking ends its streams with `SourceLost`; the
hand-shape gate, continuous and not.

**Docs:** `Design.md` §10.4.

### Stage F: scenes, numbers, close

#### M14: the scenes

§5.10. Checks: the tests of its table; a Game view capture of each
scene, opened and described; no problem on any target or hub.

**Hand-over note** (checkpoint): what to open, and what needs a
headset.

**Docs:** `Demos.md`: each scene; the Phase 1 scenes checked again and
their lines dated.

#### M15: the numbers

Evaluate cost of scenes 3 and 8 at their strand counts; the cost of a
physics step of the touch sources with 2, 8 and 32 actors; 0 bytes
over 1000 frames of each scene's script.

**Docs:** `Design.md`: the measured costs.

#### M16: phase report and close-out

As Phase 1 M13, for this plan (search the repository for
`Phase2-StrandsAndInteraction`), and in addition: Control Signals
`Design.md` and `Manual.md` read through for what stage B changed;
[`Unity/AGENTS.md`](../../Unity/AGENTS.md): the counts of every
assembly this phase touched.

## 7. Checks only the owner can make

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D12 (§2.2) |
| M5 | Decide on idle strands from the numbers |
| M6 | If a player build for Android is wanted for R3, say so |
| M11 | Set up a touch pad by hand from an empty scene. Is it few enough steps; are the names of the components and their options right |
| M12 | Confirm the XR packages and that OpenXR is enabled for the desktop only |
| M14 | `8 Hands` with a headset: do fingertips touch the pads where they are seen; do `pinch` and `curl` follow the hand; is *One Euro* tuned |
| M14 | `1 Strand Reset` and `2 Held Envelope`: is the difference clear on screen |
| M14 | `9 Double Tap`: is the reactive style worth keeping as a package |

## 8. Working method and hand-over

As Phase 1 §8, with these changes.

- **Order.** Stages run in order, except: stage C may be built at any
  point after M0; stage E needs stage D; M4 may come before M3.
- **Checkpoints** (D12): M5, M11 and M14.
- **Commits.** Only when the owner asks. Stage B's changes to Control
  Signals are a commit of their own if commits are per stage.

## 9. Implementation log

State at hand-over (2026-12-16): nothing is built, and Phase 1 has not
started. This plan was written from the design and from reading the
Control Signals code at `31c6246`. The owner's decisions of §2.1 were
given on that day; the defaults of §2.2 are not confirmed. The facts
about R3 come from its README as read on 2026-12-15; the XR package
names and the One Euro reference are from memory (rule 9).
