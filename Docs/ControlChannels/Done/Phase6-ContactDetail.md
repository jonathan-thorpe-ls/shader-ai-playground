# Control Channels - Phase 6: Contact Detail

A proposal for a phase of Control Channels that makes a collision and
a touch say much more about the contact: the angle it came in at, how
fast along and across the surface, with what mass and momentum, how
sharp and how hard the two bodies are, how deep, how it slides and
turns, and how the bodies part.

**Status: finished on 2026-12-19.** Written that day, started at the
owner's word ("implement" the plan) with the defaults of §2.2 taken as
written (not confirmed), built to the checkpoint of M7, then measured
and closed at the owner's word ("measure and close"). Summary at the
top of §9. It is a **prerequisite of
[Virtual Instrument Phase 1](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md)**,
which maps these fields to the character of a note. It is numbered 6
so that Phase 4 (notes) and Phase 5 (a graph), which the section's
documents already name, keep their numbers; neither has a plan, and
this phase does not wait for them.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md), and in [Design.md](../Design.md): §4 (the
  data model and the schemas), §5 (the life cycle), §6 (time and the
  frame step), §10 (sources and the interaction layer), §16
  (invariants), §17 (testing) and §20.18 (what the scenes of Phase 3
  showed).
- [Backlog.md](../Backlog.md) §5, "A contact at rest on a collision
  source": taken up here.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).
- [Virtual Instrument Design](../../VirtualInstrument/Design.md) §4 to
  §6: what the first user of these fields does with them.

## Contents

1. [What phase 6 delivers](#1-what-phase-6-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 6 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline on this machine, the spikes | M0, M1 |
| B | The contact profile: sharpness, hardness and mass authored on an object | M2 |
| C | The collision source and the `collision` schema; a contact at rest | M3, M4 |
| D | The touch source and the `touch` schema | M5 |
| E | Two demo scenes, the earlier scenes checked again, the checkpoint | M6, M7 |
| F | The measurements, the close | M8, M9 |

**Why.** The `collision` schema carries a point, a normal, an impulse,
a speed, the relative velocity and a force. The `touch` schema carries
positions, a velocity, a distance and a twist about one axis. Neither
says whether a contact was grazing or perpendicular, how heavy the
bodies are, or how they left each other, and the *Map* operation
takes one input per output, so it cannot work an angle out from a
normal and a velocity. A source reports what it measures
([Overview](../Overview.md) §2.6): these are measurements, and the source
is where the physics data is.

**Done when:**

1. A collision stream says, at its begin, the incidence, the speeds
   along and across the normal, the pair's effective mass and
   momentum, and both bodies' sharpness and hardness; while it lasts,
   how fast it slides, how far it has slid and how far it has turned
   about the normal; and at its end, how fast the bodies parted (M3).
2. A touch stream says the same of an actor entering a volume, and
   while it lasts its depth, its slide and its rotation (M5).
3. A body at rest or rolling keeps one stream, and does not begin a
   new one at each small bounce (M4).
4. Every field that existed before keeps its name, its type and its
   meaning, and the nineteen scenes of phases 1 to 3 pass their tests
   with their captures looked at (M7).
5. The fields are tested against contacts whose answer is known: a
   body sent at a plate at a set angle, speed and mass (M3, M5).
6. Nothing in a source allocates per step, and the cost of the wider
   rows is measured (M8).
7. Two scenes show the fields, built by code and opened by tests (M6).
8. The owner has looked at the two scenes at the checkpoint of M7.

Not in phase 6, and not to be started: anything of Phase 4 or Phase 5;
any change to a signals package; any dependency on the sound engine;
the mapping of a contact to a note and the synthesizer's voices as a
consumer (Virtual Instrument); sharpness worked out from a collider's
geometry or from the contact patch; a headset.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

| Question | Decision |
| --- | --- |
| Where the detailed contact description is built | **In the channels packages**: the `collision` and `touch` schemas and their sources are extended. Not in a new source or a deriving operation of another section |
| Where that work is planned | **In a phase of Control Channels of its own**, numbered 6, a prerequisite of Virtual Instrument Phase 1 |
| Where sharpness comes from | **Authored per object**, not measured from geometry |
| Where the authored values live | **In `com.sonosthesia.channels.interaction`, as fields of the stream**: a contact profile beside the endpoint, whose values the collision and touch sources write for both bodies |
| The owner's checks | **The agent stops at named checkpoints** |
| When it starts | **Not yet: documents only** until the owner says. The owner said to implement it later the same day |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default |
| --- | --- | --- |
| D1 | How the fields are added | To the registered `collision` and `touch` schemas, so that every channel of those schemas has them. S2 measures what the wider rows cost; if it matters, they become a set of fields that a hub row adds, and a source writes those its channel has |
| D2 | The fields | Those of §5.2 and §5.3. M0 corrects the list against the code and the spikes |
| D3 | Incidence | A number from 0 (grazing) to 1 (perpendicular): the share of the closing velocity that is along the normal. Not an angle in degrees, so that it maps without a trigonometric step |
| D4 | Mass and momentum | `mass` is the pair's effective mass, m1·m2 / (m1 + m2); a static or kinematic body counts as infinitely heavy, so the pair's mass is the other body's. `momentum` is that mass times the closing speed along the normal. `impulse` stays what the solver applied |
| D5 | The contact profile | A component `ContactProfile` beside an endpoint: `sharpness` and `hardness` from 0 to 1, and a `mass` used when the object has no rigidbody (a touch actor, a kinematic body). A body with no profile reads 0.5, 0.5 and its rigidbody's mass |
| D6 | Several contact points | `point` and `normal` keep their present meaning (the first contact) so that no scene changes. The new fields are worked out from all the contact points, weighted by their impulse. `contacts` gives their number |
| D7 | Turn and slide in a collision | `twist` is the relative turn of the two bodies about the contact normal since the begin, in degrees, accumulated step by step as the touch source does; `slide` is the distance travelled across the normal since the begin |
| D8 | How the bodies part | A final field, `partSpeed`: the speed along the last known normal at which they separate. S1 finds what the physics callbacks give at that moment |
| D9 | A contact at rest | A pair that has parted may not begin again until a short time has passed or the bodies are a set distance apart; until then the stream is kept alive. The time and the distance are settings of the source, with defaults from M4's measurements |
| D10 | Hands | `HandTouchActors` is not changed. Giving a fingertip and a palm profiles of their own belongs to the phase that puts a headset on (Virtual Instrument Phase 2) |
| D11 | The scenes | The two of §5.5, under `Unity/Assets/Scenes/ControlChannels/Phase6` |
| D12 | The checkpoint | One, at M7 |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.channels` and
   `com.sonosthesia.channels.interaction`, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, and the lines about
   this section in the two `AGENTS.md` files.
2. **Fields are added. None is renamed, removed or given another
   meaning.** A scene, an operation or a consumer written before this
   phase behaves as it did.
3. **Channels and Control Signals stay separate.** No signals package
   is changed, and the core depends on none. No channels package
   depends on the sound engine. `ChannelsDependencyTests` passes.
4. **A source reports what it measures.** What a measurement means
   (loud, bright, soft) is not decided here.
5. **No allocation per step** in a source, in steady state.
6. **Tests need no person and no device.** Bodies are moved by
   `Physics.Simulate` on a manual clock or by sources that are a
   function of the time.
7. **Look at every scene's capture**, not only its test result
   ([Design](../Design.md) §20.18).
8. **One Editor.** Never start a second one on `Unity/`. Keep the
   project compiling at every step.
9. **Git.** Work on `dev`. Commit or push only when asked.
10. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
11. **Stop at the checkpoint of M7** and wait for the owner.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15) since 2026-12-18. Phases 1 to 3 were built and measured on Windows |
| Unity | 6000.7.0f1, one project in `Unity/`. The CLI is `~/.unity/bin/unity`; `Unity/AGENTS.md` still gives the Windows instructions |
| `collision` | Fixed `source`, `actor`, `point`, `normal`, `impulse`, `speed`; changing `relativeVelocity`, `force`. `point` and `normal` are those of the first contact. The stream lasts while the bodies touch |
| `touch` | Fixed `source`, `actor`, `startPosition`; changing `position`, `velocity`, `speed`, `distance`, `twist`, `pinch`, `curl`, `grip`, in the volume's frame. The source tests overlap with `Physics.ComputePenetration` at each physics step and does not write the depth it finds |
| Known | A ball at rest or rolling touches its floor again now and then with an impulse of about m·g·Δt, and each touch above the minimum impulse is a new stream |

**Not known, for M0 to find:** whether the section's test assemblies
pass on the Mac, and what its measured costs are there.

## 5. Design fixed for this phase

[Design](../Design.md) is the description of what exists. This chapter
adds only what the phase fixes beyond it. M0 details it.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | What does physics give at the first contact, while the contact lasts and when it ends: the velocities before the solver acts, every contact point with its impulse, and anything at all at the exit? With `reuseCollisionCallbacks` on | Keep the bodies' velocities from the step before in the source, and work the closing and parting speeds out from them |
| S2 | What do the wider rows cost a channel of 256 streams, against the numbers of [Design](../Design.md) §20.14? | Take the second form of D1 |
| S3 | Are the direction and the depth that `Physics.ComputePenetration` returns steady for a sphere, a capsule and a box entering a box at a grazing angle? | Record where they are not; smooth in the source only if a test needs it, and say so |
| S4 | Can the relative turn about a moving contact normal be accumulated step by step without drift over a minute of rolling? | Give `twist` about the normal at the begin instead, and say so in the field's description |

### 5.2 The `collision` schema

The fields that exist stay. Added:

| Field | Mode | Type | Meaning |
| --- | --- | --- | --- |
| `incidence` | Fixed | Float | 0 grazing to 1 perpendicular (D3) |
| `approachSpeed` | Fixed | Float | The closing speed along the normal, m/s |
| `grazeSpeed` | Fixed | Float | The speed across the normal at the begin, m/s |
| `tangent` | Fixed | Vector3 | The direction of that movement, in the world |
| `mass` | Fixed | Float | The pair's effective mass, kg (D4) |
| `momentum` | Fixed | Float | `mass` times `approachSpeed`, kg·m/s |
| `sourceSharpness`, `sourceHardness` | Fixed | Float | The profile of the body the source is on (D5) |
| `actorSharpness`, `actorHardness` | Fixed | Float | The profile of the other body |
| `contacts` | Changing | Float | The number of contact points |
| `slideSpeed` | Changing | Float | The speed across the normal now, m/s |
| `slide` | Changing | Float | The distance slid since the begin, m (D7) |
| `twistRate` | Changing | Float | The relative turn about the normal, degrees per second |
| `twist` | Changing | Float | The turn since the begin, degrees (D7) |
| `partSpeed` | Final | Float | The speed at which the bodies part, m/s (D8) |

### 5.3 The `touch` schema

The fields that exist stay. Added:

| Field | Mode | Type | Meaning |
| --- | --- | --- | --- |
| `incidence` | Fixed | Float | As for a collision, from the actor's velocity and the direction of the overlap at entry |
| `approachSpeed`, `grazeSpeed` | Fixed | Float | As for a collision |
| `mass`, `momentum` | Fixed | Float | From the actor's rigidbody or its profile; a volume is not moved, so the pair's mass is the actor's |
| `sourceSharpness`, `sourceHardness`, `actorSharpness`, `actorHardness` | Fixed | Float | The two profiles |
| `depth` | Changing | Float | How far the actor is into the volume, m |
| `normal` | Changing | Vector3 | The direction of the overlap, in the volume's frame |
| `slideSpeed`, `slide` | Changing | Float | As for a collision, across `normal` |
| `rotation` | Changing | Quaternion | The actor's rotation since the begin, in the volume's frame. `twist` stays its turn about the up axis |
| `twistRate` | Changing | Float | Degrees per second about the up axis |
| `partSpeed` | Final | Float | The speed along `normal` at which the actor leaves |

### 5.4 Tests

| Where | What |
| --- | --- |
| Edit Mode, collision | A sphere sent at a plate at seven angles, three speeds and three masses, by `Physics.Simulate` on a manual clock: each fixed field against its known answer. A box turned on a plate: `twist`. A sphere dragged across: `slide`. A bounce: `partSpeed`. A ball at rest and one rolling for ten seconds: one stream each (D9) |
| Edit Mode, touch | A scripted actor into a pad at known angles and speeds, pressed to a known depth, slid, turned and lifted: every field against its answer |
| Edit Mode, compatibility | The tests of phases 1 to 3, unchanged, and a channel whose row is declared with the earlier fields only |
| Edit Mode, allocation | The sources over 120 steps, counted in frames that allocate |
| Play Mode | The two scenes, each ten seconds, with captures and readings |

### 5.5 Scenes

Proposed, under `Unity/Assets/Scenes/ControlChannels/Phase6`, made by
one builder. None exists.

| Scene | Shows |
| --- | --- |
| `1 Strike Detail` | A striker on a scripted swing meets a plate again and again while the angle of the swing, then its speed, then its mass sweeps. The normal, the tangent and the two speeds are drawn at the contact; bars show incidence, momentum and the parting speed of each strike |
| `2 Touch Detail` | A scripted actor is pressed into a pad, slid, turned and lifted. Bars show depth, slide, twist and the parting speed. Three actors differ only by their profiles, which are read off the stream |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the two sources, the schemas and the endpoint as they stand. Run the section's test assemblies on this machine and record what passes. Correct this plan and detail the milestones |
| M1 | A | The four spikes of §5.1, each with its result written in [Design](../Design.md) |
| M2 | B | `ContactProfile`, and how a source finds the profiles of both bodies |
| M3 | C | The collision source: the fields of §5.2, with the tests of known contacts |
| M4 | C | A contact at rest (D9), measured on the scene `3 Collisions` and on a rolling ball |
| M5 | D | The touch source: the fields of §5.3. **Hand-over note for Virtual Instrument** |
| M6 | E | The builder, the two scenes, their tests, [Demos](../Demos.md) |
| M7 | E | The nineteen earlier scenes: their tests run and their captures looked at. **Checkpoint: stop** |
| M8 | F | The measurements: the step with the wider rows, each source per stream, allocation; in [Design](../Design.md) §20 |
| M9 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given what changed |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D12. Say that the phase may start |
| M1 | Read what S1 and S3 found: what physics does and does not tell a source |
| M7 | **Checkpoint.** Open `1 Strike Detail` and `2 Touch Detail`: are the readings believable, and are these the right things to know about a contact |
| M9 | Judge the phase: may Virtual Instrument Phase 1 start on it |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the checkpoint of M7, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M5 and at the close: what
  exists, how to use it, what differs from this plan and why. The note
  of M5 is written for the agent building Virtual Instrument Phase 1,
  and gives every field as built, with its unit and its range.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

### 9.0 Summary of the phase (at the close, 2026-12-19)

Built, all on 2026-12-19 on the Mac: the fields of §5.2 and §5.3 in
the registered `collision` (32 floats) and `touch` (38) schemas,
written by both sources (and not written to a schema that lacks them);
`ContactProfile`; the hold of a parting collision (D9, 0.1 s and 5 mm
beyond the contact offsets); two scenes with their builder and tests;
spikes S1 to S5; the measurements of M8. Every field is tested against
contacts whose answer is known. The defaults D1 to D12 were taken as
written and are not confirmed.

What it showed that matters beyond this section:
- **A collision's first impulse is not the impact** (S1): use
  `momentum`.
- **Nothing bounces below `Physics.bounceThreshold`** (2 m/s in this
  project, Unity's default), whatever the materials (S5, §9.11): a
  gentle strike parts at 0. Materials set the share that comes back.
  Lowering the threshold is a project setting, the owner's decision
  ([Backlog](../Backlog.md) §1); scene `1 Strike Detail` lowers it while
  it plays.
- **The cost**: the collision source 0.96 µs a stream a step with the
  detail against 0.41 without; the touch step +17 %; the wider rows
  3 to 4 %, each write about 85 ns (M8, S2).

What it left open is in [Backlog](../Backlog.md) (P6 items). The owner
said "measure and close" after the checkpoint without answering its
question (are the readings believable): that stays an owner check.
The hand-over note for Virtual Instrument is §9.8, its update at the
close §9.13.

### 9.1 Summary at the checkpoint (2026-12-19)

The owner asked for the plan to be implemented on 2026-12-19, without
answering §2.2: the agent took the twelve defaults as written, and
they stay unconfirmed ([Backlog](../Backlog.md) §1, §2). M0 to M7 were
built the same day, on the Mac (Apple M3 Pro, macOS 15, Unity
6000.7.0f1, the owner's windowed Editor, shared), on the working tree
of `f4b85f4`, nothing committed. **The work stops at the checkpoint of
M7**: the two scenes are for the owner to open. Then M8 (the rest of
the measurements) and M9 (the close).

What exists: the fields of §5.2 and §5.3, as planned, in the
registered `collision` (32 floats) and `touch` (38) schemas;
`ContactProfile`; both sources writing them, and writing only the
earlier fields to a schema that lacks the new ones; the hold of a
parting contact (D9) with defaults from M4; two scenes, their builder
and their tests; the spikes S1 to S4 and S2's measurement; the
documents ([Design](../Design.md) §4.1, §10.4, §17, §19, §20.20 to
§20.22; [Demos](../Demos.md) §8; [Overview](../Overview.md); 
[Backlog](../Backlog.md)).

What differs from the plan (each in its milestone below): the hold is
counted beyond the contact offsets; the first impulse is not the whole
impact, so momentum comes from velocities; the scene of strikes has
no swing but a throw; one fix outside the plan's list, in the
endpoint's identifier (M6). And a finding the owner should hear
before Virtual Instrument: **a strike parts with a speed only if it
bounces, and PhysX bounces only above 2 m/s along the normal** (M7).

### 9.2 M0: the baseline

Read the schemas, both sources, the endpoint, the writer, the bridge's
nodes (they ask for fields by name, so appended fields leave Phase 2
and 3 graphs as they were) and the scene utilities. The section's
assemblies before any change, on the Mac:

| Assembly | Result |
| --- | --- |
| `Channels.Tests.EditMode` | 170 passed |
| `Channels.Interaction.Tests.EditMode` | 47 passed |
| `Channels.Signals.Tests.EditMode` | 53 passed |
| `Channels.XR.Tests.EditMode` | 8 passed |
| `Channels.R3.Tests.EditMode` | 9 passed |
| `Midi.Channels.Tests.EditMode` | 11 passed |
| `ControlChannels.SceneTests` | 73 passed, 1 failed: Phase 3's `TheScenesScriptsAllocateNothingOverAThousandFrames("4 Drag And Torque")`, 5 frames that allocated against 4 allowed. Run again alone twice: 7 of 7 passed (the Editor's own threads, [Design](../Design.md) §20.18) |
| `Channels.Interaction.Tests.PlayMode` | 7 passed |
| `ControlChannels.PlayModeTests` | 21 passed, 1 failed: `5 Deform`, on warnings from procgeo's Metal shaders (*potentially uninitialized variable* in `PathPipeline`, `VertexNormalOffset`): a Mac matter of another section, not of channels |

The plan stood as written; its milestones were detailed as below.

### 9.3 M1: the spikes

Results in [Design](../Design.md) §20.20 (S1, S3, S4) and §20.22 (S2).
In short:

- **S1.** At the enter, `relativeVelocity` is before the solver and
  every contact point has its impulse, but the impulse of that step is
  not the whole impact (0 to 0.6 of m·v·sin θ): `impulse` stays the
  solver's, and the new fields come from velocities. While it lasts,
  the bodies' velocities are those after the solver. At the exit, no
  point and no impulse, and the relative velocity after the solver:
  `partSpeed` is read there along the last normal. The spikes ran
  with `reuseCollisionCallbacks` on; the source keeps nothing of a
  `Collision` past its callback, since the object is reused.
- **S2.** The width costs 3 to 4 %, the writes about 85 ns each: the
  first form of D1 is kept.
- **S3.** Steady, and the depth exact, until the actor passes the
  middle of the volume: then the shortest way out is the far face. No
  smoothing.
- **S4.** 0.65° in 7939° over a minute: the first form of D7 is kept.

### 9.4 M2: the contact profile

`ContactProfile` (`Runtime/Endpoints`), as D5, with `ContactProfile.Of`
(the nearest enabled one on the object or above), `Read`, `MassOf`
(a non-kinematic rigidbody's mass, else the profile's when above 0,
else infinite) and `PairMass`. It does not need an endpoint beside it,
though the scenes put one.

### 9.5 M3: the collision source

As §5.2, with these choices:

- The new fields measure along a normal from the source's body to the
  other: Unity's points the other way (S1). The `normal` field of
  Phase 1 is still Unity's first point's, unchanged (rule 2).
- `point` of Phase 1 is still the first point's; the new fields use
  the impulse-weighted centre and normal of all points (D6), read with
  `GetContacts` into a static buffer of 32.
- `slideSpeed` is the sliding of the surfaces at the contact point,
  from both bodies' point velocities, so that a ball rolling without
  slipping reads 0 and a box sliding reads its speed.
- Tests (`CollisionDetailTests`, Play Mode, `Physics.Simulate` on a
  manual clock): 63 strikes (7 angles × 3 speeds × 3 masses) each
  against incidence, approach, graze, tangent, mass, momentum and the
  profiles; two moving bodies (the pair's mass); a kinematic plate
  (its profile's mass); a box turned (twist), slid (slide within 3 %),
  turned for a minute on a moving plate (S4); a bounce (`partSpeed`
  2.4 m/s, the end stamped at the parting); a timeout (`partSpeed` 0);
  no allocation per step (at most 3 frames of 120, the Editor's); a
  channel declared with the 14 floats of Phase 1.

### 9.6 M4: a contact at rest

Measured as [Design](../Design.md) §20.21. The plan's premise did not
hold in the tests: a ball at rest or rolling never parts from its
floor (PhysX bounces only above 2 m/s). In scene `3 Collisions`, no
bounce came back within 200 ms and 28 mm of its parting, so a hold
changes nothing there. The one gap a hold would join is the settling
bounce of a body (80 ms, 4.7 mm). **Deviation:** the plan's "a set
distance apart" could not be measured from the exit, since PhysX
reports the exit only once the surfaces are further apart than their
contact offsets (about 2 cm): the distance is counted from the gap
while touching, beyond those offsets. Defaults **0.1 s and 5 mm**.
The hold's tests: a lift within it keeps the stream (`Rejoined` 1);
past the distance, or held apart past the time, the stream ends at the
time of the parting; with no hold a new stream begins.

### 9.7 M5: the touch source

As §5.3. The direction and depth come from the overlap test the source
already made (`TouchGeometry.Overlaps` now returns them). Tests
(`TouchDetailTests`, Edit Mode): an actor into a turned pad at four
elevations and two speeds, each against incidence, approach, graze,
mass, momentum and the profiles; pressed, slid, turned and lifted
(depth, slide, rotation, twist rate, part speed); a press past the
middle (the normal turns down, S3); a rigidbody's mass over a
profile's; a timeout (`partSpeed` 0); a channel with the 17 floats of
Phase 3; the places of the earlier fields kept.

### 9.8 Hand-over note for Virtual Instrument Phase 1 (M5)

Written for the agent building
[Virtual Instrument Phase 1](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md).
What exists, as built on 2026-12-19; read the fields by name
(`ChannelSchemas.CollisionFields`, `ChannelSchemas.TouchFields`).

**`collision`** (`CollisionChannelSource`, one stream per pair of
colliders):

| Field | Mode | Unit, range | Meaning |
| --- | --- | --- | --- |
| `source`, `actor` | Fixed | endpoint id, 0 = none | As Phase 1/3 |
| `point`, `normal` | Fixed | world m; unit vector | Phase 1: the **first** contact point, and **Unity's** normal (from the actor towards the source). Not the normal of the fields below |
| `impulse` | Fixed | N·s, ≥ 0 | The solver's impulse in the first step: **not** the whole impact (0 to 0.6 of it). Use `momentum` for the size of a hit |
| `speed` | Fixed | m/s, ≥ 0 | The relative speed at the first contact |
| `incidence` | Fixed | 0 (grazing) to 1 (head on) | approach / speed; 0 when speed is 0 |
| `approachSpeed` | Fixed | m/s, ≥ 0 | Closing speed along the normal, before the solver |
| `grazeSpeed` | Fixed | m/s, ≥ 0 | Speed across the normal at the begin |
| `tangent` | Fixed | world unit vector, or zero | Direction of the actor's movement across the normal, relative to the source |
| `mass` | Fixed | kg, ≥ 0 | The pair's effective mass: m1·m2/(m1+m2); the moving one's against a static or kinematic body (whose profile mass counts if above 0); 0 when neither has a mass |
| `momentum` | Fixed | kg·m/s, ≥ 0 | mass × approachSpeed |
| `sourceSharpness`, `sourceHardness`, `actorSharpness`, `actorHardness` | Fixed | 0 to 1, 0.5 when no profile | From `ContactProfile` on the collider's object or above |
| `relativeVelocity` | Changing | world m/s | Phase 1: the other's velocity minus this one's (before the solver at the begin, after it later) |
| `force` | Changing | N | Phase 1: the step's impulse over the fixed step |
| `contacts` | Changing | count, ≥ 1 | Contact points this step |
| `slideSpeed` | Changing | m/s, ≥ 0 | Sliding of the surfaces at the contact, across the normal (rolling without slip reads 0) |
| `slide` | Changing | m, ≥ 0, grows | Sum of `slideSpeed` × step since the begin; 0 at the begin |
| `twistRate` | Changing | deg/s, signed | The actor's turn relative to the source about the normal (source → actor), positive in Unity's sense about that axis |
| `twist` | Changing | deg, signed, unbounded | Its sum since the begin; 0 at the begin |
| `partSpeed` | Final | m/s, ≥ 0 | Separation speed along the last normal at the parting. **0** for `TimedOut` and `SourceLost` ends, and **0 or near 0 for a strike that does not bounce** (below) |

The new fields' normal points **from the source's body to the
actor**, the opposite of `normal`. Ends: `Released` when the bodies
part, stamped at the time of the parting even though the end is issued
when the hold is over (up to 0.1 s later, or sooner once 5 mm beyond
the contact offsets apart); a contact that returns within the hold
continues its stream. `TimedOut` at *Maximum Length*; `SourceLost`.

**`touch`** (`TouchSource`, one stream per actor in a volume; vectors
in the volume's frame, metres, no scale):

| Field | Mode | Unit, range | Meaning |
| --- | --- | --- | --- |
| Phase 3's fields | | | Unchanged: `startPosition`, `position`, `velocity`, `speed`, `distance`, `twist` (deg about the frame's up axis), `pinch`, `curl`, `grip` |
| `incidence` | Fixed | 0 to 1 | As for a collision, from the actor's velocity at entry and the direction of the overlap |
| `approachSpeed`, `grazeSpeed` | Fixed | m/s, ≥ 0 | Along and across that direction at entry |
| `mass` | Fixed | kg, ≥ 0; **0 = not known** | The actor's rigidbody's mass if physics moves it, else its profile's; the volume does not move, so this is the pair's |
| `momentum` | Fixed | kg·m/s | mass × approachSpeed (0 when mass is not known) |
| the four profile fields | Fixed | 0 to 1, 0.5 by default | The volume's (`source*`) and the actor's (`actor*`, from its rigidbody's object or itself, or above) |
| `depth` | Changing | m, ≥ 0 | How far in, **the shortest way out**: past the middle of a thin volume it decreases again |
| `normal` | Changing | unit vector, frame | Out of the volume at the actor (it turns to the far face past the middle) |
| `slideSpeed`, `slide` | Changing | m/s; m since the begin | Across `normal`. A slanted entry slides too: depth / tan(elevation) |
| `rotation` | Changing | quaternion, frame | The actor's rotation since the begin |
| `twistRate` | Changing | deg/s | The rate of `twist` |
| `partSpeed` | Final | m/s, ≥ 0 | The actor's speed out along the last normal at a `Released` end; 0 for any other end |

How to use them: a hub row of schema `collision` or `touch` has them
all; a `ContactProfile` on an object sets its two values (and a mass
for an object physics does not move). The two scenes of
[Demos](../Demos.md) §8 read every field off the stream with
`StreamBars`, `StreamText` and `ContactArrows` (in
`Unity/Assets/Scenes/ControlChannels/Demos`): a small model of a
consumer.

Points that matter for a note:
1. **The size of a hit is `momentum`** (or `approachSpeed` with
   `mass`), not `impulse`.
2. **`partSpeed` is 0 unless the bodies bounce apart**, and PhysX
   bounces only when the approach along the normal is above
   `Physics.bounceThreshold` (2 m/s by default), whatever the
   materials; a gentle strike stays on the surface and slides off it
   (§9.10, §9.11). A release velocity should not rely on it for gentle
   contacts unless the threshold is lowered (as scene `1 Strike
   Detail` does while it plays, with `PhysicsBounceThreshold`).
3. **A touch has a mass only if its actor has one**: a scripted or
   tracked actor with no profile reads 0.
4. Everything per stream is written in the physics step; a consumer
   in `Update` reads the last step's values.

### 9.9 M6: the scenes

`ControlChannelsPhase6Builder` writes `1 Strike Detail` and
`2 Touch Detail` ([Demos](../Demos.md) §8), with seven scripts in
`Demos`: `StrikeLauncher`, `ContactArrows`, `StreamBars`,
`ColumnRow`, `StreamColumn`, `StreamText`, `PressScript`. Tests:
`ControlChannelsPhase6SceneTests` (Edit Mode, 3) and
`ControlChannelsPhase6PlayModeTests.Scene_PlaysTenSeconds_WithoutWarnings`
(Play Mode, 2, captures).

- **Deviation:** the plan's striker is "on a scripted swing"; it is
  thrown instead, placed so that it meets the plate 0.2 s later at the
  angle, speed and mass of the sweep, with no gravity: the angle and
  speed at the contact are then exactly those of the sweep, and the
  test compares them.
- The captures were looked at and the second scene changed after the
  first: its actors were at their start (their cycle ran on the
  physics clock from the Editor's start, not the scene's: it now starts
  when the script is enabled), the pad too large for 6 cm actors, the
  legend far from the bars, the bars too tall.
- The Edit Mode test found that a slanted entry adds to `slide` (the
  actor moves across the normal while going in): right, and the test
  expects it.
- **Fixed outside the plan's list:** `InteractionEndpoint` kept its
  identifier across a domain reload while the registry, a static list,
  was emptied, so every endpoint in an open scene threw in `OnEnable`
  after a recompile (`ArgumentOutOfRangeException` in
  `InteractionEndpoints.Register`). The identifier is now
  `[NonSerialized]`: after a reload an endpoint takes a new one. A
  Phase 3 defect, shown by the new scenes left open in the Editor;
  it is in the interaction package, which this phase may change.
- Analyzer warnings (UAL0010, UAL0013) on the phase's new types with
  static fields are answered with `NoAutoStaticsCleanup`.

### 9.10 M7: the earlier scenes, and the checkpoint

Every assembly of the section, after the changes:

| Assembly | Result |
| --- | --- |
| `Channels.Tests.EditMode` | 170 passed (`ChannelsDependencyTests` among them) |
| `Channels.Interaction.Tests.EditMode` | 61 passed (47 + 14) |
| `Channels.Signals.Tests.EditMode` | 53 passed |
| `Channels.Signals.Tests.Spikes` | 4 passed |
| `Channels.XR.Tests.EditMode` | 8 passed |
| `Channels.R3.Tests.EditMode`, `.Spikes` | 9 and 1 passed |
| `Midi.Channels.Tests.EditMode` | 11 passed |
| `ControlChannels.SceneTests` | 77 passed (74 + 3) |
| `ProcGeo.Signals.Tests.EditMode` | 6 passed |
| `Signals.Tests.EditMode` | 141 passed |
| `Channels.Interaction.Tests.PlayMode` | 85 passed (7 + 78) |
| `Channels.XR.Tests.PlayMode` | 1 passed |
| `ControlChannels.PlayModeTests` | 24: 23 passed, 1 failed, Phase 3's `5 Deform`, on procgeo's Metal shader warnings as at M0 (not channels) |

No signals package changed (`git diff` there is empty).

The captures of the nineteen earlier scenes, from this run, were looked
at: each shows what [Demos](../Demos.md) §5 to §7 describe (Phase 3's
`5 Deform` renders its deformed tube; only the warnings fail it). The
two new ones are described in [Demos](../Demos.md) §8.

**A finding of M7, for the owner and for Virtual Instrument.** In the
first capture of `1 Strike Detail` the steep strikes had no part
speed. The logged numbers showed why: at 2 m/s, no strike bounced.
PhysX bounces only above `Physics.bounceThreshold` (2 m/s along the
normal by default); below it, the striker stays on the plate, keeps
its speed across it and slides off the edge (the grazing strikes then
"part" at 0.5 to 0.9 m/s along the edge's normal) or is still there
at the next throw (0). The source reports this correctly; the scene
did not show bounces. The scene's base speed became 3 m/s (the speed
sweep 1 to 6 m/s) and the plate bouncy (0.6): from 44° up the strikes
part at 0.60 of their approach. The consequence for a note's release
is in the hand-over note (§9.8, point 2) and in
[Backlog](../Backlog.md) §5.

**Checkpoint: the agent stops here** (rule 11). For the owner
([Backlog](../Backlog.md) §1, P6 M7): open
`Unity/Assets/Scenes/ControlChannels/Phase6/1 Strike Detail.unity` and
`2 Touch Detail.unity` and press Play. Are the readings believable,
and are these the right things to know about a contact? The answer,
and any change it asks for, come before M8 and M9.

### 9.11 After the checkpoint: bounces (S5)

The owner's answer at the checkpoint: "That seems like a very high
threshold, have you tried playing with physics materials in Unity to
give objects a bouncier feel? Do that, then measure and close."

Spike S5 ([Design](../Design.md) §20.20) answered it: the materials
set exactly how much speed comes back (bounciness 1 with *Maximum*
gives it all back), but **no material bounces a ball slower than the
threshold**: at the project's 2 m/s, every pair returned nothing at
1.9 m/s. With the threshold at 0.5 or 0.1 m/s, every speed above it
bounces at the materials' share (a little less below about 1 m/s:
0.59 to 0.64 for 0.7). The threshold is in the project's physics
settings (`ProjectSettings/DynamicsManager.asset`, *Bounce Threshold*),
shared by every section, so it was not changed: that is for the owner
([Backlog](../Backlog.md) §1).

Scene `1 Strike Detail` changed again: back to the plan's gentler
sweep (2 m/s at 10° to 90°, 0.5 to 4 m/s, 0.2 to 5 kg), the striker
and the plate both 0.7 with *Maximum* combine, and a new demo script,
`PhysicsBounceThreshold`, which sets the threshold to 0.2 m/s while
the scene plays and puts the project's back when it stops (checked:
2 m/s after Play Mode). Every strike now bounces; the Play Mode test
checks that each parts at 0.5 to 0.75 of its approach (it read 0.55
to 0.70), and the Edit Mode test that the gentlest strike of the sweep
(0.35 m/s along the normal) is above the scene's threshold. The
capture: the part-speed bars grow with incidence from the first
column.

### 9.12 M8: the measurements

[Design](../Design.md) §20.22. S2 and the touch step were measured
before the checkpoint (M1, M5); M8 added the collision step: 64 boxes
sliding and turning, each a live stream, 0.0698 ms with the source
disabled, 0.0961 ms writing Phase 1's fields, 0.1314 ms writing
Phase 6's (412 against 959 ns a stream for the source). The first
attempt found no live stream: changing a channel ends the open streams
and a pair already in contact gets no new enter, so it never begins
again (Phase 1 behaviour, now said in the test). Allocation: the
existing per-step tests of both sources (begins and partings
included) pass.

### 9.13 M9: the close, and the hand-over note at the close

Done as rule 3 of the documentation structure: this plan moved to
`Done/` (its links corrected); [Design](../Design.md) (§4.1, §10.4,
§17, §19, §20.7, §20.12, §20.20 to §20.22), [Demos](../Demos.md) §8,
[Backlog](../Backlog.md) (Phase 6 out of §3; its checks and open items
in), [Overview](../Overview.md) and the lines of the two `AGENTS.md`
files brought up to date, and every link to this plan in the
repository changed to its new place.

The tests at the close (after the changes of §9.11 and §9.12):
`Channels.Tests.EditMode` 170 passed; `Channels.Interaction.Tests.EditMode`
61; `ControlChannels.SceneTests` 77; `Channels.Interaction.Tests.PlayMode`
85; `ControlChannels.PlayModeTests` 24, 23 passed, `5 Deform` failing
on procgeo's Metal warnings as at M0 (now in [Backlog](../Backlog.md)
§8 for that section). The other assemblies of §9.10 were not run again:
nothing they test changed since. The explicit S5 and M8 passed. The
project's bounce threshold read 2 m/s after the Play Mode runs. No
signals package changed.

For Virtual Instrument, since the note of §9.8: nothing changed in the
fields. Add to its point 2 that a scene or the instrument's project
may lower `Physics.bounceThreshold` (the owner's decision for this
repository's project), and that below about 1 m/s PhysX returns
slightly less than the materials say. Read a contact's size from
`momentum`; its feel from `incidence`, the profiles, `slideSpeed` and
`twistRate`; its release from `partSpeed` only where contacts bounce.
