# Virtual Instrument - Phase 1: Contacts to Notes

A proposal for the first phase of Virtual Instrument: a package that
turns a detailed contact into a gesture, and a gesture into a note of
the wavetable instrument with a shape of its own; four demo scenes of
primitives that strike and hold each other.

**Status: written on 2026-12-19, not started.** It waits for three
things:

1. [Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md),
   finished: a note with stage factors on its envelopes. **Done**: it
   was built and finished on 2026-12-19, its hand-over note for this
   phase in its §9.4.
2. [Control Channels Phase 6](../ControlChannels/Done/Phase6-ContactDetail.md),
   finished: the contact fields and the contact profile.
3. The owner, to confirm or change the defaults of §2.2 and to say
   that it may start.

The two prerequisite phases do not depend on each other. The project
has one Editor, so they are built one after the other; Sound first is
the planner's order (D1).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md) and [Design.md](Design.md). The design is
  what this phase builds; all of it is **Not built**.
- The hand-over notes of the two prerequisite phases (§9 of each
  plan, at M7 for Sound and at M5 for Control Channels), which give
  the calls and the fields as built.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).
- [Control Channels Design](../ControlChannels/Design.md) §7 to §11:
  how a schema is registered, how an operation follows a channel, how
  a listener reads one. [Sound Design](../Sound/Design.md) §2.3, §2.11
  and §2.14: the host's calls, per-voice offsets, the wavetable
  instrument.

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

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the spikes | M0, M1 |
| B | The package, the gesture schema, the gesture map and its mapping asset, pitch from the object hit | M2, M3 |
| C | The response of a patch and the voice consumer | M4 |
| D | Takes, the measuring harness, four patches with their responses | M5, M6 |
| E | The strike bench and the first checkpoint; hold and twist and the second | M7, M8 |
| F | The two other scenes, the measurements, the close | M9 to M11 |

**Done when:**

1. A collision or a touch between two primitives plays a note of the
   wavetable instrument whose attack, sustain and release follow the
   contact: its incidence, the sharpness and hardness of the bodies,
   its momentum, the movement and turn while it lasts, and how the
   bodies part (M4).
2. The path has two channels: a contact channel of Control Channels,
   and a gesture channel of ten fields in gesture terms (M2).
3. The mapping between them is an asset, edited in the Inspector
   while a scene plays (M2).
4. Each patch has a response to gestures, and the same mapping plays
   four patches (M6).
5. The relations that can be measured hold, on offline renders of
   recorded contacts: a harder gesture rises faster, a stronger one is
   louder, a brighter one has a higher centroid, and `lift` changes
   the fall (M6).
6. A strike is heard at the sample of its physics step, or the delay
   that stands between them is measured and stated (M1, M10).
7. Nothing on the path from a contact to an engine event allocates in
   steady state (M10).
8. Four scenes are built by their builder and pass their tests (M7 to
   M9).
9. The owner has listened at the two checkpoints, and what the owner
   said is acted on or in the backlog (M7, M8).

Not in phase 1, and not to be started: hands, controllers or a
headset; voice or facial expressions; any part for Control Signals;
the subtractive synth or the scraped resonator as instruments of a
gesture channel; any change to a sound or a channels package;
sharpness from geometry; a note across both kinds of contact on one
object; MIDI notes into the gesture channel.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

The whole list, with what each replaced, is in
[Design](Design.md) §11.1. Those that bind this phase:

| Question | Decision |
| --- | --- |
| The package | `com.sonosthesia.instrument`, in assemblies of its own that depend on the sound and channels packages. **This is a dependency between areas**, recorded here as the root `AGENTS.md` asks |
| The input | Scaled primitives moved by physics and by scripts, in the Editor. No headset |
| Contacts | Strike and hold, through both the collision and the overlap (touch) interfaces |
| Pitch | From the object that is hit |
| The note channel | Gesture terms, the ten fields of [Design](Design.md) §5 |
| The mapping | An operation of this package with a mapping asset |
| The instrument | The wavetable instrument only |
| Control Signals | No part in this phase |
| The scenes | A strike bench, hold and twist, bars and strikers, a comparison of mappings |
| The owner's checks | The agent stops at named checkpoints |
| When it starts | **Not yet: documents only** until the owner says |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The order of the three phases | Sound Phase 6, then Control Channels Phase 6, then this one | Above |
| D2 | Assemblies and folders | `Sonosthesia.Instrument`, `.Editor` and `.Tests.EditMode` in the package; scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase1`, builders in `Assets/Editor/VirtualInstrument`, scene tests in `Assets/Tests/VirtualInstrument` | [Design](Design.md) §2 |
| D3 | What the runtime assembly refers to | The channels core and the sound engine. Not the interaction package: the scenes use it | [Design](Design.md) §2 |
| D4 | The ranges and neutral values of the gesture fields | 0..1 with 0.5 neutral for the fixed fields, 0 neutral for the others, `twist` and `position` −1..1 | [Design](Design.md) §5 |
| D5 | A mapping asset | For each gesture field, up to four terms (an input field or component, a range, a curve), combined by product, sum or the largest | [Design](Design.md) §6 |
| D6 | The default mappings | Two assets, one for `collision` and one for `touch`, with the tendencies of [Design](Design.md) §6 | [Design](Design.md) §6 |
| D7 | One contact stream is one note | An object is either a collision target or a touch volume. A strike and a hold that pass from one interface to the other as one note is in the backlog | [Design](Design.md) §12 |
| D8 | Pitch | A component on the object carries a note number; the gesture map finds it from the stream's `source` at the begin | [Design](Design.md) §6 |
| D9 | A response asset | It names a patch and holds rows (gesture field, destination, range, curve). It belongs to this package; the patch format does not change | [Design](Design.md) §7 |
| D10 | The note-on's velocity | `energy`, so that a patch's routes from velocity still act | [Design](Design.md) §8 |
| D11 | Limits | The gesture channel has at most eight streams and steals the oldest, as the wavetable instrument's eight notes do | [Design](Design.md) §8 |
| D12 | The patches | Four, made for gestures, stored with the scenes: a struck bar, a plucked string, a bowed glass and a breath. No factory patch of the sound section is changed | §5.4 |
| D13 | Takes | A recorder and a source that replays, in this package, for its tests and the fourth scene. Whether they belong in Control Channels is a question for that section | [Design](Design.md) §10 |
| D14 | What tests assert about sound | Monotonic relations between a gesture field and a descriptor of the rendered note. Nothing about quality | [Design](Design.md) §10 |
| D15 | What the scenes show | Plain primitives; a flash for each stream; an overlay with the values of both channels and the envelope of each note | §5.5 |
| D16 | The mouse in `3 Bars And Strikers` | A body is picked up and thrown through a spring to the pointer, with the Input System | §5.5 |
| D17 | Checkpoints | Two: at M7 (the strike bench) and at M8 (hold and twist). The agent stops at each | §7 |
| D18 | Cost | Measured and reported, with no budget: the mapping and the consumer per stream and per frame | §6, M10 |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.instrument`, this
   section's folders under `Unity/Assets` (`Scenes/VirtualInstrument`,
   `Editor/VirtualInstrument`, `Tests/VirtualInstrument`),
   `Docs/VirtualInstrument`, and the lines about this section in the
   two `AGENTS.md` files. `Unity/Packages/manifest.json` is edited
   only to list the package's tests.
2. **No package of another section is changed.** The package uses the
   public interfaces of the channels core and of the sound engine.
   What they lack is written in [Backlog](Backlog.md) §8. If the phase
   cannot go on without it, stop and tell the owner: the missing part
   belongs in a phase of that section.
3. **The dependencies of [Design](Design.md) §2 hold and are tested.**
4. **The gesture channel carries no synthesizer term**, and the
   contact channels no musical one ([Design](Design.md) §1).
5. **Tests need no person and no device.** Contacts come from
   `Physics.Simulate` on a manual clock, from sources that are a
   function of the time, or from takes. Sound is rendered offline.
6. **Nothing on the path allocates in steady state.**
7. **Hearing safety first**: the sound section's clamp, guard and
   limiter stay in every scene, and the master gain keeps its default.
8. **Look at every scene's capture**, not only its test result.
9. **One Editor.** Never start a second one on `Unity/`. Keep the
   project compiling at every step.
10. **Git.** Work on `dev`. Commit or push only when asked.
11. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
12. **Stop at the checkpoints of M7 and M8** and wait for the owner.
    What the owner says about a mapping or a response is applied
    before the phase goes on.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15). Unity 6000.7.0f1, one project in `Unity/`; the CLI is `~/.unity/bin/unity` |
| Sound | Phase 6 finished on 2026-12-19: a note of the wavetable instrument or the subtractive synth carries stage factors for its envelopes, sent with the note, changed while it sounds and with the note-off; absolute per-voice values; predicted streams. Its hand-over note is its §9.4. Open there: a released note's streams are forgotten after the patch's release time, not the note's (Sound [Backlog](../Sound/Backlog.md) item 37) |
| Control Channels | Phase 6 written and not started. Until it is finished a contact stream has none of the fields the mapping needs |
| Packages, scenes and tests of this section | None |

## 5. Design fixed for this phase

[Design](Design.md) is the description. This chapter adds only what
the phase fixes beyond it. It is a stub and M0 fills it from the two
hand-over notes.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | When a collision begins in a physics step, at which sample frame is its note heard, through the hub's step and the generator's send point? Is it the sample of the physics step plus the engine's margin, in every frame? | Measure the delay and its spread. Then choose, with the owner if it costs a change elsewhere: the consumer listens earlier in the frame, or the delay is stated and kept |
| S2 | Can a package outside Control Channels register a schema, write a follower operation and a listener, through the public interface alone? | Write what is missing in [Backlog](Backlog.md) §8 and tell the owner before stage B |
| S3 | Does a note sent with its shape from a stream's begin have that shape from its first sample, and does a release factor sent in the frame of the note-off shape that release? | Tell the owner: it is what Sound Phase 6 was to give |
| S4 | Does a stream of per-voice values from the changing fields stay smooth at the frame rate, in the ramped and the predicted form? | Use the form that measures better and record both |

### 5.2 The package

As [Design](Design.md) §2, §5 and §6. To be detailed at M0: how the
gesture map finds the pitch of the object hit from a stream's `source`;
how a mapping asset is validated against the schema of its input
channel and what it reports when a field is missing; how the Inspector
shows a field's terms and its present value.

### 5.3 The response and the consumer

As [Design](Design.md) §7 and §8, after spikes S1 and S3. To be
detailed at M0: the destinations a row may name; how the consumer
learns that the synth stole a voice; the channel's tail against the
longest release.

### 5.4 Patches, takes and measurements

Four patches of the wavetable instrument, each with its response:

| Patch | What the gesture should do to it |
| --- | --- |
| Struck bar | A percussive note: hardness is the click of the onset, energy the level and the length of the ring, damping cuts it |
| Plucked string | Hardness and brightness set the pluck; position moves the timbre; lift lets it ring or stops it |
| Bowed glass | A held note: pressure and motion are the sound; twist bends it; hardness only colours the start |
| Breath | Noise and air: energy and pressure open it; brightness and motion move it |

Takes are recorded from the scenes' scripted contacts and kept as
test fixtures. The measuring harness plays a take through a mapping,
a response and an offline render, and returns for each note its rise
time, level, spectral centroid and fall time.

### 5.5 Scenes

Under `Unity/Assets/Scenes/VirtualInstrument/Phase1`, made by one
builder (menu *Sonosthesia > Virtual Instrument > Phase 1 > Create
All*). None exists. Each plays by itself when opened; each shows the
overlay of D15.

| Scene | Shows |
| --- | --- |
| `1 Strike Bench` | One scripted striker hits one bar again and again while a single quantity sweeps: the incidence from grazing to perpendicular, then the sharpness, then the momentum. The measuring scene, and the first checkpoint |
| `2 Hold And Twist` | A body pressed onto a pad, slid and turned on a scripted path or by the mouse, through a touch volume: aftertouch from relative movement and twist, and a release shaped by how the bodies part. The second checkpoint |
| `3 Bars And Strikers` | A row of pitched bars and a set of strikers (a nail, a palm, a heavy one, a light one) that are dropped, thrown or dragged with the mouse: everything together |
| `4 Mapping Comparison` | The same take replayed through two or three mappings and responses, side by side, with both channels' values and each note's envelope drawn |

### 5.6 Tests

| Where | What |
| --- | --- |
| Edit Mode, package | The schema; the gesture map against contacts of known answer, for both contact schemas; a mapping asset that names a missing field; the pitch of the object hit; the consumer against a recording stand-in for the synth (every begin a note-on at its frame, every end a note-off, the reasons, the steal); takes written and read; allocation; the dependencies of rule 3 |
| Edit Mode, sound | The measuring harness: the monotonic relations of D14 for each of the four patches |
| Edit Mode, scenes | Each scene stepped on a manual clock with its scripted contacts |
| Play Mode | Each scene ten seconds, with captures and readings; live equal to offline where the sound section's scenes assert it |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check that Sound Phase 6 and Control Channels Phase 6 are finished, and read their hand-over notes; if either is not, stop. Read the channels and sound code this phase calls. Correct this plan and detail the milestones |
| M1 | A | The four spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | B | The package; the `gesture` schema; the mapping asset and the gesture map, with their tests |
| M3 | B | Pitch from the object hit; the two default mappings |
| M4 | C | The response asset and the voice consumer, with their tests against a stand-in and against an offline render |
| M5 | D | Takes: the recorder and the replaying source. The measuring harness |
| M6 | D | The four patches and their responses; the monotonic tests |
| M7 | E | `1 Strike Bench`, its test, [Demos](Demos.md). **Checkpoint 1a: stop** |
| M8 | E | `2 Hold And Twist`, its test, [Demos](Demos.md). **Checkpoint 1b: stop** |
| M9 | F | `3 Bars And Strikers` and `4 Mapping Comparison`, their tests, [Demos](Demos.md) |
| M10 | F | The measurements: the delay from a physics step to the first sample, the cost per stream and per frame, allocation; in [Design](Design.md) |
| M11 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the package, the folders and the test counts, and what this phase found for Sound and Control Channels written in their backlogs' sections for other sections |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D18. Say that the phase may start |
| M1 | Read what S1 found: is the delay from a strike to its sound acceptable |
| M7 | **Checkpoint 1a.** In `1 Strike Bench`, on the struck bar and the plucked string: is a nail different from a palm; is a grazing strike different from a perpendicular one; does a heavier striker sound heavier and not only louder. Say what to change in the mapping and the responses |
| M8 | **Checkpoint 1b.** In `2 Hold And Twist`, on the bowed glass and the breath: do pressure, movement and twist feel like one continuous gesture; which way should `lift` act; is anything among the ten fields not heard |
| M9 | Play `3 Bars And Strikers` with the mouse: is it an instrument |
| M11 | Judge the phase: is the gesture vocabulary right, and is it ready for a hand |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M4 and at the close: what
  exists, how to use it, what differs from this plan and why.
- At a checkpoint, write in §9 what the owner is asked to open and
  listen for, with the scene's path, and what the measurements already
  say.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

Nothing yet.
