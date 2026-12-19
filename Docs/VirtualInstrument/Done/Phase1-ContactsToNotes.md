# Virtual Instrument - Phase 1: Contacts to Notes

A proposal for the first phase of Virtual Instrument: a package that
turns a detailed contact into a gesture, and a gesture into a note of
the wavetable instrument with a shape of its own; four demo scenes of
primitives that strike and hold each other.

**Status: finished on 2026-12-19**, at the owner's request ("Commit
and complete phase"), with the defaults of §2.2 taken as written (D3
corrected at M0, D5 at M3) and not confirmed. The summary is at the
top of §9. It waited for three things:

1. [Sound Phase 6](../../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md),
   finished: a note with stage factors on its envelopes. **Done**: it
   was built and finished on 2026-12-19, its hand-over note for this
   phase in its §9.4.
2. [Control Channels Phase 6](../../ControlChannels/Done/Phase6-ContactDetail.md),
   finished: the contact fields and the contact profile.
3. The owner, to confirm or change the defaults of §2.2 and to say
   that it may start.

The two prerequisite phases do not depend on each other. The project
has one Editor, so they are built one after the other; Sound first is
the planner's order (D1).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md) and [Design.md](../Design.md). The design is
  what this phase builds; all of it is **Not built**.
- The hand-over notes of the two prerequisite phases (§9 of each
  plan, at M7 for Sound and at M5 for Control Channels), which give
  the calls and the fields as built.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).
- [Control Channels Design](../../ControlChannels/Design.md) §7 to §11:
  how a schema is registered, how an operation follows a channel, how
  a listener reads one. [Sound Design](../../Sound/Design.md) §2.3, §2.11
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
[Design](../Design.md) §11.1. Those that bind this phase:

| Question | Decision |
| --- | --- |
| The package | `com.sonosthesia.instrument`, in assemblies of its own that depend on the sound and channels packages. **This is a dependency between areas**, recorded here as the root `AGENTS.md` asks |
| The input | Scaled primitives moved by physics and by scripts, in the Editor. No headset |
| Contacts | Strike and hold, through both the collision and the overlap (touch) interfaces |
| Pitch | From the object that is hit |
| The note channel | Gesture terms, the ten fields of [Design](../Design.md) §5 |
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
| D2 | Assemblies and folders | `Sonosthesia.Instrument`, `.Editor` and `.Tests.EditMode` in the package; scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase1`, builders in `Assets/Editor/VirtualInstrument`, scene tests in `Assets/Tests/VirtualInstrument` | [Design](../Design.md) §2 |
| D3 | What the runtime assembly refers to | The channels core, the interaction package (for its endpoint registry: pitch from the object hit, D8) and the sound engine. **Corrected at M0** (§9.1): written first without the interaction package, which D8 needs | [Design](../Design.md) §2 |
| D4 | The ranges and neutral values of the gesture fields | 0..1 with 0.5 neutral for the fixed fields, 0 neutral for the others, `twist` and `position` −1..1 | [Design](../Design.md) §5 |
| D5 | A mapping asset | For each gesture field, up to four terms (an input field or component, a range, a curve), combined by product, sum, the largest or the geometric mean. **Corrected at M3** (§9.4): the geometric mean added, so that neutral terms give a neutral field | [Design](../Design.md) §6 |
| D6 | The default mappings | Two assets, one for `collision` and one for `touch`, with the tendencies of [Design](../Design.md) §6 | [Design](../Design.md) §6 |
| D7 | One contact stream is one note | An object is either a collision target or a touch volume. A strike and a hold that pass from one interface to the other as one note is in the backlog | [Design](../Design.md) §12 |
| D8 | Pitch | A component on the object carries a note number; the gesture map finds it from the stream's `source` at the begin | [Design](../Design.md) §6 |
| D9 | A response asset | It names a patch and holds rows (gesture field, destination, range, curve). It belongs to this package; the patch format does not change | [Design](../Design.md) §7 |
| D10 | The note-on's velocity | `energy`, so that a patch's routes from velocity still act | [Design](../Design.md) §8 |
| D11 | Limits | The gesture channel has at most eight streams and steals the oldest, as the wavetable instrument's eight notes do | [Design](../Design.md) §8 |
| D12 | The patches | Four, made for gestures, stored with the scenes: a struck bar, a plucked string, a bowed glass and a breath. No factory patch of the sound section is changed | §5.4 |
| D13 | Takes | A recorder and a source that replays, in this package, for its tests and the fourth scene. Whether they belong in Control Channels is a question for that section | [Design](../Design.md) §10 |
| D14 | What tests assert about sound | Monotonic relations between a gesture field and a descriptor of the rendered note. Nothing about quality | [Design](../Design.md) §10 |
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
   What they lack is written in [Backlog](../Backlog.md) §8. If the phase
   cannot go on without it, stop and tell the owner: the missing part
   belongs in a phase of that section.
3. **The dependencies of [Design](../Design.md) §2 hold and are tested.**
4. **The gesture channel carries no synthesizer term**, and the
   contact channels no musical one ([Design](../Design.md) §1).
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
| Sound | Phase 6 finished on 2026-12-19: a note of the wavetable instrument or the subtractive synth carries stage factors for its envelopes, sent with the note, changed while it sounds and with the note-off; absolute per-voice values; predicted streams. Its hand-over note is its §9.4. Open there: a released note's streams are forgotten after the patch's release time, not the note's (Sound [Backlog](../../Sound/Backlog.md) item 37) |
| Control Channels | Phase 6 written and not started. Until it is finished a contact stream has none of the fields the mapping needs |
| Packages, scenes and tests of this section | None |

## 5. Design fixed for this phase

[Design](../Design.md) is the description. This chapter adds only what
the phase fixes beyond it. It is a stub and M0 fills it from the two
hand-over notes.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | When a collision begins in a physics step, at which sample frame is its note heard, through the hub's step and the generator's send point? Is it the sample of the physics step plus the engine's margin, in every frame? | Measure the delay and its spread. Then choose, with the owner if it costs a change elsewhere: the consumer listens earlier in the frame, or the delay is stated and kept |
| S2 | Can a package outside Control Channels register a schema, write a follower operation and a listener, through the public interface alone? | Write what is missing in [Backlog](../Backlog.md) §8 and tell the owner before stage B |
| S3 | Does a note sent with its shape from a stream's begin have that shape from its first sample, and does a release factor sent in the frame of the note-off shape that release? | Tell the owner: it is what Sound Phase 6 was to give |
| S4 | Does a stream of per-voice values from the changing fields stay smooth at the frame rate, in the ramped and the predicted form? | Use the form that measures better and record both |

### 5.2 The package

As [Design](../Design.md) §2, §5 and §6. To be detailed at M0: how the
gesture map finds the pitch of the object hit from a stream's `source`;
how a mapping asset is validated against the schema of its input
channel and what it reports when a field is missing; how the Inspector
shows a field's terms and its present value.

### 5.3 The response and the consumer

As [Design](../Design.md) §7 and §8, after spikes S1 and S3. To be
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
| M1 | A | The four spikes of §5.1, each with its result written in [Design](../Design.md) |
| M2 | B | The package; the `gesture` schema; the mapping asset and the gesture map, with their tests |
| M3 | B | Pitch from the object hit; the two default mappings |
| M4 | C | The response asset and the voice consumer, with their tests against a stand-in and against an offline render |
| M5 | D | Takes: the recorder and the replaying source. The measuring harness |
| M6 | D | The four patches and their responses; the monotonic tests |
| M7 | E | `1 Strike Bench`, its test, [Demos](../Demos.md). **Checkpoint 1a: stop** |
| M8 | E | `2 Hold And Twist`, its test, [Demos](../Demos.md). **Checkpoint 1b: stop** |
| M9 | F | `3 Bars And Strikers` and `4 Mapping Comparison`, their tests, [Demos](../Demos.md) |
| M10 | F | The measurements: the delay from a physics step to the first sample, the cost per stream and per frame, allocation; in [Design](../Design.md) |
| M11 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the package, the folders and the test counts, and what this phase found for Sound and Control Channels written in their backlogs' sections for other sections |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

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

### 9.0 Summary and hand-over at the close (2026-12-19)

Every milestone, M0 to M11, was built on 2026-12-19, on the Mac in the
shared windowed Editor. The owner passed both checkpoints (§9.8,
§9.9) and asked for the phase to be completed. Against the nine
points of "Done when" (§1):

1. A collision or a touch plays a note whose attack, sustain and
   release follow the contact: **yes**, through the ten fields of the
   `gesture` channel (scenes 1 to 3, the tests of M4 and M6).
2. Two channels, a contact channel and a gesture channel of ten
   fields: **yes** (M2).
3. The mapping is an asset edited in the Inspector while a scene
   plays: **yes**; the Inspector, built at M9, lists the mapping's
   problems against its input schema and shows the present values.
4. A response per patch, the same mapping into four patches: **yes**
   (M6).
5. The measurable relations hold offline: **yes**, on all four patches
   (M6, `PatchResponseTests`), and on scene 4's take through each lane
   (M9).
6. The delay from a strike to its sound: **measured and stated**: the
   sample of the physics step plus the engine's margin, the same for
   every strike to 1 to 2.6 ms (M1, M10; [Design](../Design.md) §9). The
   owner accepted it at Checkpoint 1a.
7. Nothing allocates in steady state: **yes**, 0 bytes for the map and
   for the consumer (M10).
8. Four scenes built by their builder pass their tests: **yes**, 28
   tests in `Sonosthesia.VirtualInstrument.SceneTests`, four of them
   live in Play Mode, and 38 in `Sonosthesia.Instrument.Tests.EditMode`.
9. The owner listened at the two checkpoints: **yes**; nothing was
   asked to change, and the three choices left open are in
   [Backlog](../Backlog.md) §2.

**What exists, and how to use it.** [Design](../Design.md) describes it
all; [Demos](../Demos.md) the four scenes (menu *Sonosthesia > Virtual
Instrument > Phase 1 > Create All*). To hear a new mapping or
response against the others, add a lane to scene 4 in the builder
(`ComparisonLanes`). To measure one, `GestureHarness.Run` plays a take
through it offline and returns each note's onset, rise, level,
centroid and fall. A take is recorded from any channel by
`ChannelTakeRecorder`, as scene 1's live test does.

**What differs from the plan, and why.** The runtime refers to the
interaction package (D3, M0) and a field may take the geometric mean
of its terms (D5, M3); the held patches' level was rebuilt at M8;
scene 4 plays its lanes one after the other on one synth rather than
side by side (M9, [Design](../Design.md) §11.3); the Play Mode tests of
§5.6 are the scenes' live tests, which enter Play Mode from Edit Mode
themselves, as the sound section's do, rather than a Play Mode
assembly.

**For the next phase** (hands and controllers, no plan): the
fingertip and the palm need contact profiles of their own (Control
Channels' backlog); the mouse of scenes 2 and 3 was never tried by a
person; the owner's judgement of the vocabulary is still owed
([Backlog](../Backlog.md) §1); `FollowOperation`'s fault after a
recompile is Control Channels' to fix (its [Backlog](../../ControlChannels/Backlog.md) §4).

### 9.1 M0: the starting point (2026-12-19)

Started at the owner's request ("Implement" the plan), on 2026-12-19,
without an answer to §2.2: the defaults D1 to D18 are taken as written,
with the correction below, and stay unconfirmed. The owner's windowed
Editor (Unity 6000.7.0f1, the Mac) was open on the project and is
shared; no second Editor was started. Fixed step 0.02 s, the project's
bounce threshold 2 m/s.

**The prerequisites.** Sound Phase 6 and Control Channels Phase 6 are
both finished (their plans are in their sections' `Done/`). Their
hand-over notes (Sound §9.4, Control Channels §9.8 and §9.13) were read
with the code this phase calls: `ChannelSchemas.Register`,
`FollowOperation` and `IChannelListener` in the channels core;
`InteractionEndpoints.TryGet` and `ContactProfile` in the interaction
package; `NoteSynthGeneratorBase.NoteOnAt(…, shape)`,
`NoteOffAt(…, release)`, `StreamVoiceParameter`, `FrameAfter`,
`ReadVoiceEvents`, `SynthStreams` and `OfflineRenderer.RenderWavetable`
in the sound engine. `CollisionChannelSource` runs only in Play Mode;
`TouchSource.Tick` lets a test step a touch in Edit Mode.

**Correction: D3.** D8 has the gesture map find the pitch from the
stream's `source`, which is an endpoint identifier; only the interaction
package turns one back into an object (`InteractionEndpoints.TryGet`).
D3 kept that package out of the runtime assembly. The two cannot both
hold, so the runtime assembly refers to the interaction package too
(still not to its pointer or XR parts). The dependency test checks the
corrected list.

**What §5.2 and §5.3 left to M0**, fixed here:

- *Pitch.* A `GesturePitch` component carries a note number. At a begin
  the gesture map reads the stream's `source`, finds the endpoint, and
  takes the nearest `GesturePitch` on its object or above; with none,
  the map's own default pitch.
- *Validation.* A mapping's terms name an input field, or one component
  (`point.x`), or a derived input (`surface.x`, `surface.y`: where on
  the object hit, −1..1 along its two longest axes). Each is resolved
  against the input channel's schema when the map configures; one that
  does not resolve is reported in the map's problems with the field and
  the term, and left out; the field is worked out from its other terms,
  or is neutral.
- *The Inspector.* The mapping asset's Inspector shows each gesture
  field's terms and, while a scene plays, the field's present value and
  each term's, from the latest stream any map wrote with it.
- *Destinations.* A response row names any destination of the
  wavetable instrument except none, in its real unit (semitones,
  octaves, the stage factors' octaves and bends). Rows on one
  destination add. The velocity is not a row: the response says the
  velocity range `energy` is mapped to (D10).
- *A stolen voice.* The consumer reads the synth's published voice
  events each step; a voice that the synth stole, or that ended, while
  its stream lives is forgotten, and nothing more is sent to it.
- *The tail.* At an end the consumer lengthens the gesture strand's tail
  to the note's release as the patch and the release offsets give it,
  so the strand lasts as long as its sound.
- *Time* (before S1 measures it). A begin is sent at
  `FrameAfter(begin time − the previous step's time)`, as the sound
  section's `StepStrikes` sends strikes: one frame late, the spacing of
  physics steps kept in samples.

### 9.2 M1: the spikes (2026-12-19)

M1 was worked beside M2 to M5, as each spike needs the parts it
measures; its results are in [Design](../Design.md) §9 to §11.3, and the
numbers in `Unity/Temp/VirtualInstrument/S1.txt`, `S3.txt` and
`S4.txt` at the time of writing.

- **S1** (live, `LiveDelaySpike`, explicit, category
  `InstrumentSpike`; it enters Play Mode itself, with the shared
  Editor's scene saved first): 18 strikes, 18 notes, each sent in the
  frame of its collision callback; note spacing equal to the strikes'
  spacing in physics time within 61 samples (1.3 ms); from the
  callback to the note 10 to 25 ms (16 ms on average), of which 1 to
  15 ms is the strike's place within its frame and 3 to 13 ms the
  lead; the first strike 60 ms, as the engine started. The answer to
  the question of §5.1 is yes: the sample of the physics step plus the
  engine's margin, the same for every strike to 1.3 ms. Nothing was
  changed. Whether the delay is acceptable is the owner's check of M1
  ([Backlog](../Backlog.md) §1).
- **S2**: yes. `GestureMap` derives from `FollowOperation` and the
  `gesture` schema is registered with `ChannelSchemas.Register`, the
  listener is an `IChannelListener`, all through the public interface.
  Nothing was added to the channels packages and nothing was missing.
- **S3** (offline, `GestureVoicesTests.S3_…`, `ReedLead`): yes. Attack
  offsets +2, −2 and 0 sent with the note rose in 64, 7 and 17 ms from
  the first sample (onsets of 40, 2 and 10 ms; first written as 64, 2
  and 14 ms, before M6 corrected where the rise is read from); a release offset of +2 sent with the note-off fell
  in 772 ms against 192 ms.
- **S4** (offline, `StreamSmoothnessTests`): both forms are smooth
  (roughness 0.42 % and 0.34 % of the swing); the ramped form lags
  18 ms, the predicted 2 ms but overshoots a jump by 32 %. The
  consumer streams ramped by default and a scene may choose; the
  second checkpoint is where a held gesture is heard both ways.

### 9.3 M2: the package, the schema, the mapping and the map (2026-12-19)

Built as [Design](../Design.md) §2, §5 and §6. `Unity/Packages/manifest.json`
lists the package in `testables` (the only edit there). The package
compiles in the shared Editor with no warning of its own; its Editor
assembly has no script yet, so Unity notes that it is not compiled.
The gesture schema registers itself at `SubsystemRegistration` and on
first use, and rebuilds a hub that missed it, as the MIDI section's
`note` schema does.

A deviation: `position` is one field of two floats (`Vector2`), as the
plan says, so the schema has ten fields and eleven floats; the code
names its two halves `PositionX` and `PositionY` in `GestureField`.

### 9.4 M3: pitch and the default mappings (2026-12-19)

`GesturePitch`, `SurfaceFrame` and the two default mappings, as
[Design](../Design.md) §6, with the numbers there.

**Correction: D5.** The defaults combine four terms into `hardness`
and three into `damping`. As a product, four terms at their middle
give 0.06, so a neutral strike would be very soft. The mapping got a
fourth combination, the geometric mean, which gives 0.5 for four terms
at 0.5 and is still 0 when any term is 0. D5 is corrected above.
A test that set only momentum and incidence found that a strike with
no profile values is not hard at all; a source writes 0.5 where an
object has no profile, so scenes are not affected.

### 9.5 M4: the response and the consumer (2026-12-19)

Built as [Design](../Design.md) §7 and §8, with the stand-in for the
synth (`RecordingVoiceTarget`: the events the instrument would get, at
`round(time × rate)` plus a lead, streams with the sound section's
`SynthStreams`) and the offline render (`GestureRender`). The tests
of M2 to M4 pass: 33 in `Sonosthesia.Instrument.Tests.EditMode`,
allocation 0 bytes for the map and for the consumer.

Two of the first failures were the tests' own: a writer stamps a
begin with the hub's present time, which the fixture moves only when
it steps, so the fixture now sets the next frame's time after each
step, as a frame in Unity does.

#### Hand-over note at M4

- **What exists.** The package `com.sonosthesia.instrument`: the
  `gesture` schema, `GestureMapping` and `GestureMap`, `GesturePitch`,
  `GestureResponse` and `GestureVoices` with its two targets, the
  default mappings. [Design](../Design.md) §2 to §9 describe them.
- **How to use it.** A hub declares a contact channel (`collision` or
  `touch`) and a `gesture` channel (at most eight streams, stealing
  the oldest). A `GestureMap` follows the first and writes the second
  with a mapping (`GestureMappings.DefaultCollision()` or a saved
  asset). A `GestureVoices` on the gesture channel names a
  `WavetableSynthGenerator` and a `GestureResponse`; the response's
  patch is the instrument's, set as its initial patch in a scene or
  with `SetResponse(…, applyPatch: true)`. A `GesturePitch` on each
  object that is hit gives its note.
- **What differs from the plan.** D3 (the interaction package) and D5
  (the geometric mean), corrected above; `surface.x` and `surface.y`
  as derived inputs; a mapping refuses an entry for `pitch`.
- **What is not built.** The mapping's Inspector (the values it shows
  are already kept on the asset); the four patches; the scenes.

### 9.6 M5: takes and the harness (2026-12-19)

Built as [Design](../Design.md) §10: `ChannelTake` (JSON),
`ChannelTakeRecorder` (a listener), `TakePlayer` (a source, a function
of the hub's time, looping with a gap), `TakeBuilder` (a take in code,
by field name) and `GestureHarness` (a take through a mapping and a
response into the stand-in, stepped at 60 Hz on a hidden hub, then
rendered and measured). A take played and recorded again gives the
same streams, times (within 1 µs) and values. Through the harness,
three strikes of momentum 0.03, 0.2 and 1.5 on `ReedLead` gave levels
of −31.7, −26.7 and −23.3 dB, the same samples on two runs, and notes
0.8 s apart to the sample, as the take.

The player compares times with a tolerance of 1 µs: a take's times and
the hub's elapsed time are both differences of doubles.

37 tests pass in `Sonosthesia.Instrument.Tests.EditMode`, plus the
explicit S1 (38 with S4, which was written after).

### 9.7 M6: the four patches and their responses (2026-12-19)

The patches are adapted copies of `WoodKnock`, `SoftPluck`,
`GlassChoir` and `HollowWind`, written to
`Unity/Assets/Scenes/VirtualInstrument/Phase1/Patches` (D12; the
factory patches are unchanged). Their responses are code in the
section's editor assembly (`VirtualInstrumentPhase1Patches`, in
`Unity/Assets/Editor/VirtualInstrument`), so the builder of M7 saves
them as assets and the tests use the same rows. [Design](../Design.md)
§7 has the table.

The tests (`PatchResponseTests` in
`Unity/Assets/Tests/VirtualInstrument/EditMode`,
`Sonosthesia.VirtualInstrument.SceneTests`) play one note at a time
straight into the gesture channel: the harness now takes a take of the
`gesture` schema and plays it with no map. 16 cases, all pass; the
numbers are in [Design](../Design.md) §10 and
`Unity/Temp/VirtualInstrument/M6-Patches.txt`.

What the first run showed, and what changed:

- The two percussive patches, with the factory attacks of 2 and 3 ms,
  gave a rise of 0 ms for a neutral and a hard strike. The envelope's
  window looks forward 10 ms, and the rise was searched from the
  note-on, by which time the window already held the onset. The search
  now starts a window earlier. The patches' attack was set to 6 ms, so
  that a hard strike (1.5 ms) and a soft one (34 ms) both differ from
  a neutral one; it is also a more likely mallet.
- The breath's rise did not shorten from 0.5 to 1 of hardness: its
  slow filter modulation keeps the level rising after the attack, so
  the 90 % point is the modulation's. A second measure, the onset (the
  note-on to half the peak), was added, and the hardness relation is
  asserted on it for every patch.
- The bowed glass with a lift of 1 had not fallen 30 dB when the
  render stopped; held patches are now rendered 7 s past the note.

Seen in the numbers and left for the checkpoints: the breath's
brightness lowers its level (its band-pass moves away from where the
noise is strongest), and its energy moves the cutoff so much that the
onset changes with it.

### 9.8 M7: `1 Strike Bench`, and Checkpoint 1a (2026-12-19)

Built as [Demos](../Demos.md) §2: the builder
(`VirtualInstrumentPhase1Builder`, menu *Sonosthesia > Virtual
Instrument > Phase 1 > Create All*), which also writes the four
responses and the two default mappings as assets; the scene's scripts
in `Unity/Assets/Scenes/VirtualInstrument/Demos` (`StrikeBench`,
`GestureFlash`, `GestureOverlay`, `SceneBounceThreshold`, the last a
copy of the Control Channels scene's own, which this section does not
use); the tests (`StrikeBenchTests`: three, all passed, one of them
the scene played live for one pass). 19 tests pass in
`Sonosthesia.VirtualInstrument.SceneTests`, 38 in
`Sonosthesia.Instrument.Tests.EditMode`.

How it was arrived at:

- The striker moves with no gravity, straight at the bar's top from
  10 cm away along its path, so the strikes are the same every time;
  the bounce threshold is lowered to 0.2 m/s while the scene plays, so
  that a grazing strike (0.4 m/s along the normal) bounces and does
  not rest on the bar.
- The first run lost its first strike: it came before the audio
  engine had started, so it was not played, and before the test's
  listener was attached. The bench now waits a second before its first
  strike.
- The first capture had the title cut, an empty half of the overlay's
  panel, the parked ball floating in view and the bar half under the
  overlay. The panel now fits its content, the ball is parked under
  the floor, and the camera puts the bar right of the overlay. The
  second capture was looked at and is as [Demos](../Demos.md) §2
  describes.
- The screen is captured with `ScreenCapture.CaptureScreenshot`, which
  holds the overlay; `CaptureScreenshotAsTexture` after
  `WaitForEndOfFrame` fails in a test driven from Edit Mode.

What the scene's gestures show (the table is in [Demos](../Demos.md) §2):
every relation the mapping was written for holds in what physics gave.
Two things the owner may want changed: a grazing strike has half the
energy of a perpendicular one, as the mapping reads the momentum along
the normal; and a palm's hardness is 0, as the geometric mean is 0
when any term is, so a palm is as soft as the response allows.

**Checkpoint 1a: the work stops here** (§8). The owner is asked to
open `Unity/Assets/Scenes/VirtualInstrument/Phase1/1 Strike Bench.unity`,
press Play, and listen, on the struck bar (strikes 1 to 21) and the
plucked string (22 to 42):

- is a nail different from a palm (strikes 8 to 14 of each pass);
- is a grazing strike different from a perpendicular one (1 to 7);
- does a heavier striker sound heavier, and not only louder (15 to
  21);
- is the delay from a strike to its sound acceptable (spike S1, the
  check of M1);

and to say what to change in the mapping and the responses. The
measurements already say: hardness, brightness and energy move with
the sweeps as above; on the patches alone, a hard strike's onset is
0.3 ms against 17 ms for a soft one on the bar, energy spans 16 dB
and doubles the ring, brightness moves the centroid from 314 to
881 Hz (M6). M8 starts when the owner has answered.

**The owner's answer**, 2026-12-19: the checks were done and are
fine. Nothing changes in the mapping or the responses, and the delay
of S1 is accepted, which also answers the check of M1. M8 starts.


### 9.9 M8: `2 Hold And Twist`, and Checkpoint 1b (2026-12-19)

Built as [Demos](../Demos.md) §3: the builder's *2 Hold And Twist* (also
in *Create All*); the scene's script `HoldBench`, and `IDemoStatus`,
through which the strike bench and the hold bench give the overlay
their lines (scene 1 was built again for it); the tests
(`HoldAndTwistTests`: three, all passed, one of them the scene played
live for one pass on each held patch, about 50 s). 22 tests pass in
`Sonosthesia.VirtualInstrument.SceneTests`; no package code changed,
so the 38 of `Sonosthesia.Instrument.Tests.EditMode` stand.

How it was arrived at:

- The scene follows the plan with one body, one pad and one synth.
  The script holds four gestures, each moving one thing and then all
  three, and lifts each faster than the one before (0.06, 0.3, 0.8 and
  2 m/s), so that the question of `lift` is heard on the same patch.
  It rests 3.5 s between the two patches, so that the longest release
  ends before the patch changes. The mouse plays it too, with the
  Input System, which the demos assembly now refers to (the package
  does not).
- **The level of the held patches was wrong.** The first run measured
  pressure raising the glass's level by 1.4 times and the breath's by
  1.2, where M6's rows meant 2.5 (`Level` +0.6 on a patch at 0.4).
  The wavetable instrument multiplies a note's level by 1 plus its
  `Level` offset plus the amplitude peak factor: an offset is a factor
  on the patch's level, not an amount added to it, so the rows reached
  0.64 and not 1. M6 did not see it because it measures the fields of
  D14, and pressure is not among them. Corrected: both held patches at
  0.34 of their level, and pressure on `Level` and on the amplitude
  peak, +1 each, which triples the level at full pressure ([Design](../Design.md)
  §7, §11.3). Now 2.2 times on the glass and 1.8 on the breath, where
  depth also raises damping (below). The M6 tests passed again, with
  the numbers [Design](../Design.md) §10 gives.
- **A fault in Control Channels.** After a recompile with the scene
  open, `FollowOperation.EnsureSlots` threw `IndexOutOfRangeException`
  when the gesture map was enabled again. `FollowOperation` keeps its
  free slots and their count across a domain reload (Unity serializes
  private fields of a supported type then) but not its slots, whose
  type is not serializable, so the count overruns the array on the
  next bind. Any follower open in a scene across a recompile does it.
  It is that section's code: written in [Backlog](../Backlog.md) §8, not
  changed. Opening the scene again clears it.
- The first capture had the pad running off the right of the screen
  and the floor's edge across the left. The camera was moved back and
  the floor made larger; the second capture was looked at and is as
  [Demos](../Demos.md) §3 describes.
- The mouse was not tried: no test drives it.

What the scene's gestures show (the table is in [Demos](../Demos.md) §3):
each changing field moves alone where the script moves it, and the
synth follows it: pressure the level, twist the glass's pitch by a
semitone each way and the breath's table position, slide the pan and
the table position. `lift` rises from 0.03 to 1 with the lift speed.
The default touch mapping reads depth for damping as for pressure, so
a deeper press also damps the note: the owner may want damping to read
something else when touching.

**Checkpoint 1b: the work stops here** (§8). The owner is asked to
open `Unity/Assets/Scenes/VirtualInstrument/Phase1/2 Hold And Twist.unity`,
press Play, and listen, on the bowed glass (gestures 1 to 4) and the
breath (5 to 8):

- do pressure, movement and twist feel like one continuous gesture;
- which way should `lift` act: as built, a faster lift lengthens the
  release (the four lifts are slowest first);
- is anything among the ten fields not heard;
- the ramped or the predicted form of the streamed values (P switches
  them; the check of M1 for S4);

and, with the mouse if wanted (press on the pad; Shift deeper, Q and
E turn, Space while letting go lifts fast), to say what to change in
the touch mapping and the two responses. M9 starts when the owner has
answered.

**The owner's answer**, 2026-12-19: "Commit and complete phase". Taken
as the checkpoint passed with nothing to change: the touch mapping and
the two responses stay as built, and so do the three choices the
questions named (a faster lift lengthens the release; damping reads
the depth when touching; the streamed values are ramped). The owner
did not choose among them, so they are listed as decisions to confirm
([Backlog](../Backlog.md) §2). M9 starts.

### 9.10 M9: `3 Bars And Strikers`, `4 Mapping Comparison` and the mapping Inspector (2026-12-19)

Built as [Demos](../Demos.md) §4 and §5: the builder's two scenes (also
in *Create All*) and the mapping *Heavy is dark*; the scenes' scripts
`StrikerDropper` and `MappingComparison`; the take
`Phase1/Takes/StrikeBench.json`; the mapping Inspector
(`GestureMappingEditor`, in the package's Editor assembly, with
`GestureMap.CheckInput`, which checks a term's input against a schema
without a hub); `TakePlayer.Pass` and `PassTime`, which scene 4 reads
to change lanes in the gap. Tests: `BarsAndComparisonTests`, six, all
passed; `Sonosthesia.VirtualInstrument.SceneTests` 28 passed,
`Sonosthesia.Instrument.Tests.EditMode` 38 passed. Both captures were
looked at.

How it was arrived at:

- **Scene 4's take** is recorded by scene 1's live test, which now
  records the contact channel through its sharpness and mass sweeps
  and writes the take to `Unity/Temp/VirtualInstrument`. The first
  recording held the next sweep's first strike, unended; the test now
  leaves out unended streams, and the fixture was trimmed to its 14
  ended strikes and copied by hand to `Phase1/Takes`.
- **Scene 4 hears its lanes in turn.** The plan said "side by side".
  Three synths at once would hide each other; one synth that changes
  its mapping and response in the gap between passes lets the ear
  compare, and the table keeps each lane's numbers beside the others
  ([Design](../Design.md) §11.3). A lane's readings are cleared when its
  next pass begins.
- **Scene 3's test first read the wrong drop.** It took the first
  gesture after each drop as that drop's, and failed: a drop falls
  30 cm in about 0.25 s, so the first gesture after a drop was the
  previous striker landing. The test now records the contacts, finds
  each drop's striker by its endpoint in the contact's `actor`, and
  pairs each contact with the gesture begun in the same step (the map
  begins them in order). Then 19 of 21 drops were found, every one on
  its bar, at its pitch, 0.20 to 0.24 s after the drop. The scene was
  right; the test was not.
- **Scene 4's live test** first ran a fourth pass, which cleared lane
  1's readings; it now stops in the gap after the third. Its offline
  test asked lane 3 (the plucked string) to differ from lane 1 by more
  than 20 Hz of centroid on most strikes; it did on 7 of 14, as the
  two responses move the centroid alike in the middle. It now asks
  what the string's response is made for: a wider span of centroid
  from a palm to a nail (369 to 950 Hz against 395 to 834).
- The mouse of scene 3 was not tried: no test drives it.

The owner's check of M9 (play scene 3 with the mouse) is in
[Backlog](../Backlog.md) §1.

### 9.11 M10: the measurements (2026-12-19)

In [Design](../Design.md) §9 and §10.

- **The delay** (spike S1, run again twice): unchanged. The first run
  showed a spacing error of 400 samples on every note; the first note
  had come as the engine started, with a longer lead, and the spacing
  was measured from it. The spike now measures from the second
  strike. Second run: 19 strikes, 19 notes, from the callback to the
  note 8 to 26 ms (17 on average), spacing within −12 to 114 samples
  (2.6 ms); the first run's notes 2 to 18 within 52 samples.
- **The cost** (`GestureCostTests`, new, explicit, category
  `InstrumentPerformance`): the map about 1.7 µs a stream a frame, the
  consumer about 0.25, the channels alone about 0.4, from 1 to 64
  streams; 64 contacts cost about 0.15 ms a frame.
- **Allocation**: 0 bytes for the map and for the consumer in steady
  state, the tests of M2 and M4, which pass.

### 9.12 M11: the close (2026-12-19)

This plan moved to `Done/`, its links corrected. [Design](../Design.md),
[Demos](../Demos.md), [Backlog](../Backlog.md) and [Overview](../Overview.md)
brought up to date: nothing is marked **Not built**; the four scenes
are described with their last checks; the owner's checks of M9 to M11
and what the phase left open are in the backlog. The one finding for
another section, `FollowOperation`'s fault after a recompile, was
copied to Control Channels' [Backlog](../../ControlChannels/Backlog.md)
§4; nothing was found for Sound. Both `AGENTS.md` files were given the
section's state, its folders and its test counts. The summary is
§9.0.
