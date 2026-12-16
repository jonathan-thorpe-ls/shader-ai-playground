# Control Channels - Phase 3: Interaction, XR and the R3 Adapter

Implementation plan for the third phase of Control Channels: the
interaction layer of 1.x rebuilt on channels (endpoints, layers,
gates, groups, kill zones, touch volumes), hands and controllers as
touch actors, and R3 offered as an optional adapter.

**Status: planned on 2026-12-16. Nothing is built. It can start:
[Phase 2](Done/Phase2-OperationsAndSignalsBridge.md) finished the same day.** It was
written before Phases 1 and 2 were built, against the design and not
against code: M0 corrects it. This plan takes the stages C to F of
`Phase2-StrandsAndInteraction.md`, written earlier the same day and
never started, and replaces `Phase3-ChannelWiresAndNotes.md`
([Design](Design.md) §20.2; the earlier texts are in git at
`05cffa0`). The notes of that third plan (MIDI, MPE, the arpeggio) are
now Phase 4, which has no plan yet ([Backlog](Backlog.md) §3).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md), as Phase 2 left it. Sections 10.2, 10.3,
  10.4 and 13 are what this phase builds.
- The plans and logs of Phases 1 and 2 (in `Done/` once finished):
  their rules, costs and deviations.
- [XR Interaction Overview](../XRInteraction/Overview.md): the area
  whose scope the XR package of this phase enters (§2.2, D5).
- [Done/Preliminary.md](Done/Preliminary.md) §3.5 (defects 10 to 12)
  and §7.2 (what was read about R3). A log, not the design.

## Contents

1. [What phase 3 delivers](#1-what-phase-3-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 3 delivers

After Phase 2 a channel can be shaped and can drive what Control
Signals drives. Its sources are still a sequencer, a pointer and raw
collisions. This phase builds the part of 1.x that most of its scenes
were made of: things in space that touch each other, with rules about
who may touch what.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline after Phase 2, and this plan corrected against the code | M0 |
| B | R3: whether it installs and what it costs, then the adapter package | M1, M2 |
| C | The interaction layer: endpoints, layers, the `touch` schema, touch volumes and actors, gates, groups, kill zones | M3 to M6 |
| D | XR: hands and controllers as touch actors | M7, M8 |
| E | Seven demo scenes, the measurements, the close | M9 to M11 |

**Done when:**

1. An actor that enters a touch volume makes a stream with the raw
   fields of the `touch` schema, whether the actor is a physics
   object, a scripted hand or a tracked hand (M4, M8; the tracked
   hand is the owner's check).
2. Gates, groups and kill zones hold under test, including the three
   1.x defects they replace (M4 to M6).
3. The R3 adapter passes its tests and its cost per stream is on
   record; or the install failed and the evidence is recorded (M1,
   M2).
4. `ChannelsDependencyTests` passes: the new packages refer to no
   Control Signals assembly, and only `com.sonosthesia.channels.r3`
   refers to R3 (M11).
5. Seven scenes are built by their builders and pass their tests
   (M9).

Not in phase 3, and not to be started: any change to a signals
package; MIDI, the arpeggio, the instrument mappings (Phase 4); a
graph of channels (Phase 5); gestures beyond the hand-shape gate (they
belong to XR Interaction); grab constraints and interaction fields on
geometry (XR Interaction); haptics; a consumer for the sound engine;
any XR setting for the Android build target; an Input System action
asset of this section's own.

1.x features this phase ports ([Design](Design.md) §18):
`InteractionEndpoint`, layers and domains; `InteractionGate`,
`InteractionAffordanceGate`, `InteractionLayerMatch`; the parent chain
of `TouchNode`; `ZoneTouchStreamKiller`; `TouchSource`, `TouchActor`,
`TouchEvent` and the touch extractors (as raw fields); the hand-shape
gate; `DragAffordance`; and, through the bridge, `TorqueAffordance`,
`MeshNoiseAffordance` and `PathNoiseAffordance`.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

As Phase 1 §2.1. Those that shape this phase:

| Question | Decision |
| --- | --- |
| R3 | **An optional adapter package.** The core does not depend on it. Interaction packages may |
| Where interaction code lives | **Extension packages**, not the core |
| Channels and Control Signals | **Completely separate.** No package of this phase refers to Control Signals. A scene may use the bridge |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | How R3 is installed | As its README says: the core library from NuGet through NuGetForUnity, `R3.Unity` from its git URL. This adds two entries to the manifest and files under `Unity/Assets` | §5.1 |
| D2 | Who may depend on R3 | Only `com.sonosthesia.channels.r3`. An interaction package that wants R3 puts that code in an assembly compiled only when R3 is present | §5.1 |
| D3 | Layers | A 32-bit mask of this section's own, with names in one settings asset. No XR Interaction Toolkit type | §5.2 |
| D4 | The `touch` schema | One schema for physics actors and hands. `pinch`, `curl` and `grip` read 0 for an actor that is not a hand | §5.2 |
| D5 | Where XR code lives | `com.sonosthesia.channels.xr`, built by this phase. [XR Interaction](../XRInteraction/Overview.md) keeps gestures, constraints and its own roadmap; its document is not edited here | §5.5 |
| D6 | Which XR packages | XR Plug-in Management, OpenXR and XR Hands, at the versions the Package Manager resolves for Unity 6000.7. No XR Interaction Toolkit. OpenXR is enabled for the desktop target only, and XR does not start with the application | §5.5 |
| D7 | Smoothing of hand values | The *Smooth* operation of Phase 2 on the touch channel, not a filter inside the XR package | §5.6 |
| D8 | Scenes that use the bridge and `com.sonosthesia.procgeo` | Allowed in `Unity/Assets/Scenes/ControlChannels`: a scene may use any package. No package of this phase depends on either | §5.6 |
| D9 | Checkpoints | Hand-over notes at M6 and M9, and the work goes on | §8 |

## 3. Rules

The rules of Phase 1 §3 and Phase 2 §3 apply, with these changes and
additions.

1. **Work only on** the channels packages, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, and the lines about
   this section in the two `AGENTS.md` files. Stages B and D add
   entries to `Unity/Packages/manifest.json` (D1, D6).
2. **Control Signals is not changed, and no package of this phase
   refers to it.** A scene of this phase may use the bridge of
   Phase 2.
3. **Installing a package is recorded**: its name, the version
   resolved, its licence, and every file it added outside
   `Unity/Packages`. If an install asks for an account, a licence
   acceptance or a download outside the Package Manager and
   NuGetForUnity, stop and ask the owner.
4. **No XR setting touches the Android target**, which the sound
   section builds an APK from. XR does not initialise at start-up.
5. **No test needs a device.** Hands, controllers and pointers are fed
   by scripted providers. A device is for the owner's checks.
6. **R3 stays at the edge.** No R3 type in the core, in the path of a
   channel's step, or in an assembly that compiles without R3.
7. **Facts marked [memory]** were not checked by the planner. Confirm
   each before relying on it, and record what was found.

## 4. Environment and starting point

### 4.1 Environment

As Phase 1 §4.1.

### 4.2 What Phases 1 and 2 are expected to leave

M0 checks each row against the code and corrects §5 where an earlier
phase built something else.

| Earlier phase | What this phase expects | If it is not so |
| --- | --- | --- |
| P1 M3: the step, end reasons, tails | `Gated` and `Killed` exist as reasons; a source can end a stream of its own at any time | Add what is missing to the core, with tests |
| P1 M4: the hub | A component finds a channel by name from its transform | As built |
| P1 M5: the stream pool | `IStreamHandler` and `IChannelListener` | The R3 adapter is driven by a listener |
| P1 M7: pointer source | A provider interface with a scripted provider | The pattern is repeated for hands (§5.5) |
| P1 M8: collision source | `source` and `actor` hold instance identifiers | M3 changes them to endpoint identifiers |
| P1 M10, P2 M11: the numbers | The cost of the step and of the operations | Measure them in M0 |
| P2 M4: *Smooth* | One Euro per stream | Scene 6 shows raw values and says so |
| P2 stage C: the bridge | *Channel Signals* and *Stream Signals*. It may not exist if its gate closed | Scenes 4 and 5 use handlers of the scene, and scene 5 is dropped if it cannot be made without the bridge |

## 5. Design fixed for this phase

As Phase 1 §5: names are proposals, and anything not stated is the
implementer's choice, recorded when later work depends on it.

### 5.1 R3 (M1, M2)

What the study read in the R3 README on 2026-12-15
([Done/Preliminary.md](Done/Preliminary.md) §7.2): the core library is
installed from NuGet through NuGetForUnity, and `R3.Unity` from
`https://github.com/Cysharp/R3.git?path=src/R3.Unity/Assets/R3.Unity`;
Unity 2021.3 is the minimum; the README names an extra step about
`Microsoft.Bcl.AsyncInterfaces` for recent Unity versions; the licence
is MIT. Not confirmed: the NuGet dependencies, IL2CPP, the current
version.

**M1 is a spike with a gate.**

1. Install as the README of the day says (rule 3). Record every entry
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
record the evidence and stop stage B: the adapter goes to the backlog.

**M2, the adapter** ([Design](Design.md) §13), in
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
  no state of its own about the life cycle, and it follows a table
  that grows.
- Tests with R3's fake providers: a late subscriber gets the stream in
  flight; two subscribers see the same values; disposal leaves no
  listener and no live stream; the cost per stream is recorded.

### 5.2 Endpoints, layers and the touch schema (M3)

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

### 5.3 Touch volumes and actors (M4)

- `TouchSource`: a collider that is a volume, a channel name, and the
  frame of reference for the raw fields (its own transform).
  `TouchActor`: a collider that enters volumes. Each has, or adds, an
  endpoint.
- A stream begins when an actor enters and the admission rules allow
  it (§5.4), and ends when it leaves (`Released`), after an optional
  maximum length (`TimedOut`), or when either side is disabled
  (`SourceLost`).
- Raw fields, computed at the physics step in the source's local
  space: `position`, `velocity`, `speed`, `distance` (from the
  source's centre, or along its local up axis: an option), `twist`
  (the actor's rotation about the source's up axis since the begin),
  and `pinch`, `curl`, `grip` from the actor if it provides them.
- Contact may be found with trigger callbacks, as in 1.x, or with
  overlap queries each step. M4 chooses the one that its tests can
  drive without a device and without flakiness, and records why.
- Tests named after 1.x: the maximum length ends only its own stream,
  and a new stream by the same actor is untouched (defect 10); the
  gates are checked once per step, not twice (defect 10); no LINQ and
  no allocation per step ([study](Done/Preliminary.md) §3.4).

### 5.4 Gates, groups and kill zones (M5, M6)

- `InteractionGate`: a component on an endpoint with
  `Allows(in InteractionCandidate)`, and a *Continuous* flag. Built
  in: *Approach* (the actor's direction of entry within a cone of the
  source's axis) and *Distance*. A continuous gate that closes ends
  the stream with `Gated`.
- `InteractionGroup`: on any object above sources. *Maximum
  Concurrent* and *When Full* (`Refuse`, `Steal Oldest`). A begin asks
  every group above its source, and each applies its own setting. A
  group that steals ends the oldest stream among its sources with
  `Stolen`, whichever channel it is on. A group limits streams across
  channels; a channel's own maximum (Design §4.3) limits one channel.
- `InteractionKillZone`: a volume. An actor that enters has its
  streams ended with `Killed`, and none begins while it is inside.
- Tests named after 1.x: an ancestor's own limit and rule are applied
  when the request comes from a child (defect 11); a gate that closes
  after the begin ends the stream (defect 12); a stream with no value
  cannot exist, so nothing throws (defect 12).

### 5.5 Hands and controllers (M7, M8)

In `com.sonosthesia.channels.xr`.

- **Packages** (D6): `com.unity.xr.management`, `com.unity.xr.openxr`
  and `com.unity.xr.hands` **[memory]**: confirm the names and take
  the versions the Package Manager resolves. Rules 3 and 4.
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
- M7 ends with the project compiling and every existing test
  unchanged, with XR installed and not started.

### 5.6 The scenes (M9)

Under `Unity/Assets/Scenes/ControlChannels/Phase3`, as Phase 1 §5.9.
Scenes 1 to 3 and 6 use only channels packages. Scenes 4 and 5 use the
bridge (D8).

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Touch Pads` | Three volumes and moving actors (scripted, and one that follows the mouse). A pooled marker per stream follows `position`; its size follows `speed`; its height follows `distance` | Play Mode test with scripted actors |
| `2 Gates` | A pad that answers only from above (*Approach*), and two layers that ignore each other | Play Mode test |
| `3 Groups And Kill Zone` | Six pads under two nested groups with limits of 2 and 3; a zone that ends what enters it. Counters on screen | Play Mode test against counts worked out by hand |
| `4 Drag And Torque` | A line per stream between its endpoints, drawn by a handler through the endpoint registry; a body turned by the `twist` of the latest touch, through *Channel Signals* and `RigidbodyControlSlot` | Play Mode test: the body turns; a line per stream |
| `5 Deform` | A procedural mesh pushed and rippled under each touch, through the bridge and the deformer slots of `com.sonosthesia.procgeo.signals`. M0 reads how a deformer is attached to its mesh and chooses the form: a pooled deformer per stream (*Stream Signals*), or the first K strands to K deformers (*Channel Strands*) | Scene test: the slots receive each stream's values |
| `6 Hands` | Two hands (scripted when no headset is present) on the pads of scene 1; *Smooth* on the fingertip positions (D7); a pad that needs a pinch | Scene test with the scripted provider. The tracked hand is the owner's check |
| `7 Double Tap` | A rule written with R3: two touches within 300 ms on one pad begin a stream on a second channel | Test with R3's fake time. Built only if M1 passed |

## 6. Milestones

"Core checks" as Phase 1 §6. Every milestone also runs
`ChannelsDependencyTests` and shows that `git diff --stat` on the
signals packages is empty.

### Stage A: ground

#### M0: start of phase

- Confirm Phase 2 is finished, or record the owner's word to start
  earlier.
- `unity status`, the commit, the tree. Run every assembly this phase
  can affect and record the counts.
- Go through §4.2 against the code. Correct §5 and the milestones, and
  list every correction in the log.
- Read how a procgeo deformer is attached and driven (scene 5).

**Docs:** `Backlog.md` and `Overview.md` show Phase 3 in progress.

### Stage B: R3

#### M1: does it install, and what does it cost

§5.1. Checks: the four steps; the gate.

**Docs:** `Design.md` §13 and §20 (what was found); `Backlog.md` if
the gate closed.

#### M2: the adapter

§5.1. Checks: its tests; the core compiles and passes with the R3
package removed from the project (rule 6).

**Docs:** `Design.md` §3, §13.

### Stage C: interaction

#### M3: endpoints, layers, the touch schema

§5.2. Checks: identifiers are not reused; the registry finds and
forgets endpoints; the layer and domain rule; the Phase 1 sources
write endpoint identifiers; the scenes of Phases 1 and 2 still pass.

**Docs:** `Design.md` §4.1, §10.2.

#### M4: touch volumes and actors

§5.3. Checks: each raw field against values worked out by hand for a
scripted path; the three ends; the tests named after defect 10;
0 bytes per physics step with eight actors.

**Docs:** `Design.md` §10.4.

#### M5: gates

§5.4. Checks: each built-in gate; a continuous gate ends with `Gated`;
the tests named after defect 12.

**Docs:** `Design.md` §10.3.

#### M6: groups and kill zones

§5.4. Checks: nested groups with different limits and rules; a steal
across two channels; a kill zone; the test named after defect 11.

**Hand-over note** (checkpoint): how to set up a pad and an actor, in
the fewest steps.

**Docs:** `Design.md` §10.3.

### Stage D: XR

#### M7: packages and providers

§5.5. Checks: rule 3's record; the project compiles; every existing
test assembly passes with the counts of M0; XR is not running after
entering Play Mode in a scene that does not ask for it; the scripted
providers give the poses they were given.

**Docs:** `Design.md` §3; [`Unity/AGENTS.md`](../../Unity/AGENTS.md)
(the XR packages and rule 4).

#### M8: hands and controllers as actors

§5.5. Checks, with scripted providers: an actor per chosen joint
follows its pose; `pinch`, `curl` and `grip` reach the `touch` fields;
a hand that loses tracking ends its streams with `SourceLost`; the
hand-shape gate, continuous and not.

**Docs:** `Design.md` §10.4.

### Stage E: scenes, numbers, close

#### M9: the scenes

§5.6. Checks: the tests of its table; a Game view capture of each
scene, opened and described; no problem on any hub, operation or
target.

**Hand-over note** (checkpoint): what to open, and what needs a
headset.

**Docs:** `Demos.md`: each scene; the scenes of Phases 1 and 2 checked
again and their lines dated.

#### M10: the numbers

The cost of a physics step of the touch sources with 2, 8 and 32
actors; the step of scene 1 and of scene 6 with their operations; the
R3 adapter per stream beside M1's hand-made figure; 0 bytes over 1000
frames of each scene's script.

**Docs:** `Design.md`: the measured costs.

#### M11: phase report and close-out

As Phase 1 M11, for this plan (search the repository for
`Phase3-InteractionAndR3`), and in addition:

- `Overview.md` says how far the port of 1.x has come and names
  Phase 4 as next;
- `Backlog.md` §3: Phase 4 becomes the first item, to be planned, with
  what this phase learned that its plan needs;
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the counts of every
  assembly this phase touched.

## 7. Checks only the owner can make

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D9 (§2.2) |
| M1 | If a player build for Android is wanted for R3, say so |
| M6 | Set up a touch pad by hand from an empty scene. Is it few enough steps; are the names of the components and their options right |
| M7 | Confirm the XR packages and that OpenXR is enabled for the desktop only |
| M9 | `6 Hands` with a headset: do fingertips touch the pads where they are seen; do `pinch` and `curl` follow the hand; is *Smooth* tuned |
| M9 | `7 Double Tap`: is the reactive style worth keeping as a package |
| M11 | Order of what follows: notes (Phase 4) before the graph (Phase 5), or the other way |

## 8. Working method and hand-over

As Phase 1 §8, with these changes.

- **Order.** Stages run in order, except: stage B may be built at any
  point after M0; stage D needs stage C.
- **Checkpoints** (D9): M6 and M9.
- **Commits.** Only when the owner asks.

## 9. Implementation log

State at hand-over (2026-12-16): nothing is built, and Phases 1 and 2
have not started. This plan was rewritten on that day from the design,
after the owner separated channels from Control Signals. The owner's
decisions of §2.1 were given on that day; the defaults of §2.2 are not
confirmed. The facts about R3 come from its README as read on
2026-12-15; the XR package names are from memory (rule 7).
