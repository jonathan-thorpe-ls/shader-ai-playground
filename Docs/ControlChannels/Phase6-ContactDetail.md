# Control Channels - Phase 6: Contact Detail

A proposal for a phase of Control Channels that makes a collision and
a touch say much more about the contact: the angle it came in at, how
fast along and across the surface, with what mass and momentum, how
sharp and how hard the two bodies are, how deep, how it slides and
turns, and how the bodies part.

**Status: written on 2026-12-19, not started.** It waits for the owner
to confirm or change the defaults of §2.2 and to say that it may
start. It is a **prerequisite of
[Virtual Instrument Phase 1](../VirtualInstrument/Phase1-ContactsToNotes.md)**,
which maps these fields to the character of a note. It is numbered 6
so that Phase 4 (notes) and Phase 5 (a graph), which the section's
documents already name, keep their numbers; neither has a plan, and
this phase does not wait for them.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md), and in [Design.md](Design.md): §4 (the
  data model and the schemas), §5 (the life cycle), §6 (time and the
  frame step), §10 (sources and the interaction layer), §16
  (invariants), §17 (testing) and §20.18 (what the scenes of Phase 3
  showed).
- [Backlog.md](Backlog.md) §5, "A contact at rest on a collision
  source": taken up here.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).
- [Virtual Instrument Design](../VirtualInstrument/Design.md) §4 to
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
([Overview](Overview.md) §2.6): these are measurements, and the source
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
| When it starts | **Not yet: documents only** until the owner says |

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
   ([Design](Design.md) §20.18).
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

[Design](Design.md) is the description of what exists. This chapter
adds only what the phase fixes beyond it. M0 details it.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | What does physics give at the first contact, while the contact lasts and when it ends: the velocities before the solver acts, every contact point with its impulse, and anything at all at the exit? With `reuseCollisionCallbacks` on | Keep the bodies' velocities from the step before in the source, and work the closing and parting speeds out from them |
| S2 | What do the wider rows cost a channel of 256 streams, against the numbers of [Design](Design.md) §20.14? | Take the second form of D1 |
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
| M1 | A | The four spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | B | `ContactProfile`, and how a source finds the profiles of both bodies |
| M3 | C | The collision source: the fields of §5.2, with the tests of known contacts |
| M4 | C | A contact at rest (D9), measured on the scene `3 Collisions` and on a rolling ball |
| M5 | D | The touch source: the fields of §5.3. **Hand-over note for Virtual Instrument** |
| M6 | E | The builder, the two scenes, their tests, [Demos](Demos.md) |
| M7 | E | The nineteen earlier scenes: their tests run and their captures looked at. **Checkpoint: stop** |
| M8 | F | The measurements: the step with the wider rows, each source per stream, allocation; in [Design](Design.md) §20 |
| M9 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given what changed |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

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

Nothing yet.
