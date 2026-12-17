# MIDI - Phase 1: Notes, and the Bridge to Control Channels

A proposal for the first phase of MIDI: a package for messages, inputs
and outputs, and notes with MPE; a bridge that makes a stream of each
note in Control Channels and a note of each stream; local ports; demo
scenes.

**Status: proposed on 2026-12-17. Not started, and nothing is built.**
The owner asked for documents only. This is a stub: the milestones are
outlined, not detailed. Before work starts, the owner confirms or
changes the defaults of §2.2 and says that the phase may start. M0
then corrects this plan against the code and details the milestones.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md) and [Design.md](Design.md). The design is
  what this phase builds; all of it is **Not built**.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md): the rules of the
  repository and of the Unity project, and how tests are run.
- [Control Channels Design](../ControlChannels/Design.md): how a
  source writes a control channel, how a consumer reads one, how a
  schema is registered. And its [Backlog](../ControlChannels/Backlog.md)
  §3, item 4: what that section had planned for notes.
- [Link Phase 1](../Link/Phase1-HubAndUnityClient.md): the phase that
  waits for this one's M2.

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
| B | The core package: messages, bytes, inputs and outputs, scripted ones for tests | M2 |
| C | Notes: the decoder and the encoder, plain and MPE | M3, M4 |
| D | The bridge to Control Channels | M5 |
| E | Local ports | M6 |
| F | Five demo scenes, the measurements, the close | M7 to M9 |

**Link waits for M2.** The Unity client of
[Link Phase 1](../Link/Phase1-HubAndUnityClient.md) needs the message
type and the two interfaces, and nothing else of this phase. After M2
the two phases can be built side by side. Link's scenes that show
notes as streams need this phase's M5.

**Done when:**

1. `com.sonosthesia.midi` reads and writes MIDI 1.0 messages as UMP,
   converts from and to bytes, and refers to no other package (M2).
2. Plain and MPE messages decode to notes with bend, pressure and
   slide, and notes encode back, under test with recorded sequences
   (M3, M4).
3. Notes reach a control channel as streams, and a control channel
   plays notes out, with no change to any channels package (M5).
4. A keyboard on a local port plays a scene, and a scene plays a synth
   on a local port, with no hub; no test opens a port (M6; the keyboard
   and the synth are the owner's check).
5. Nothing on the path of a message allocates (M8).
6. Five scenes are built by their builder and pass their tests (M7).

Not in phase 1, and not to be started: MIDI 2.0 messages; anything of
Link; the arpeggio and the instrument mappings (Control Channels); any
change to `com.sonosthesia.sound.midi` or to a channels package; MIDI
files and the Timeline; a consumer for the synthesizer; musical time
from MIDI clock.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-17

| Question | Decision |
| --- | --- |
| Where MIDI is handled | **In Sonosthesia packages made or enhanced for MIDI, MPE and MIDI 2.0**, not inside the Link client |
| How it reaches Control Channels | **Through a bridge.** It is a dependency between areas and is recorded here as the root `AGENTS.md` asks |
| Documents | **MIDI is a section of its own** |
| Order | **MIDI and MPE first**, MIDI 2.0 later |
| When it starts | **Not yet: documents only** until the owner says |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The section's folders | `Docs/MIDI`, and scenes in `Unity/Assets/Scenes/MIDI` | [Design](Design.md) §2 |
| D2 | The packages | `com.sonosthesia.midi` (depends on nothing), `com.sonosthesia.midi.channels` (the bridge), `com.sonosthesia.midi.rtmidi` (local ports). A new core package, because no 2.0 package handles MIDI in general | [Design](Design.md) §2, §9.2 |
| D3 | A message in memory | UMP words in one value type, as on the Link hub's wire | [Design](Design.md) §3 |
| D4 | Inputs and outputs | Two interfaces. Read once per frame; an optional second way on the receiving thread, defined and not used. Times in microseconds on a clock the input states | [Design](Design.md) §4 |
| D5 | The note | An id, pitch, velocity, bend in semitones, pressure, slide, release velocity. The same key twice is two notes; a note-off ends the oldest | [Design](Design.md) §5.1 |
| D6 | MPE | Zones by hand or by the configuration message; one lower zone of fifteen by default; bend ranges of 48 and 2 that follow the registered parameter | [Design](Design.md) §5.2 |
| D7 | The sustain pedal | Passed on as a controller. The decoder does not hold notes for it | [Design](Design.md) §5.2 |
| D8 | The encoder's channels | A free member channel first, then the one whose note ended longest ago; beyond that notes share, and the count is reported | [Design](Design.md) §5.3 |
| D9 | The `note` schema | Pitch as a note number with a fraction, velocity, pressure and slide from 0 to 1, bend in semitones apart from the pitch, the MIDI channel. Registered by the bridge | [Design](Design.md) §6 |
| D10 | What the bridge replaces | The `note` schema and the note and MPE sources and outputs that Control Channels planned for its Phase 4 in `com.sonosthesia.channels.midi`. That phase then builds the rest on this bridge | [Design](Design.md) §6 |
| D11 | Local ports | In this phase, over the RtMidi package already in the project, whose manifest entry is not changed. `com.sonosthesia.sound.midi` is not touched | [Design](Design.md) §7 |
| D12 | The scenes | The five of §5.6. Their tests use scripted inputs and recording outputs | §5.5, §5.6 |
| D13 | Checkpoints | Hand-over notes at M2, for Link, and at M5, and the work goes on | §8 |

## 3. Rules

1. **Work only on** the packages `Unity/Packages/com.sonosthesia.midi`,
   `com.sonosthesia.midi.channels` and `com.sonosthesia.midi.rtmidi`,
   this section's folders under `Unity/Assets` (`Scenes/MIDI`,
   `Editor/MIDI`, `Tests/MIDI`), `Docs/MIDI`, and the lines about this
   section in the two `AGENTS.md` files. `Unity/Packages/manifest.json`
   is edited only to list the three packages' tests.
2. **No package of another section is changed**, and neither is the
   manifest entry of `jp.keijiro.rtmidi`. The bridge uses the public
   interface of `com.sonosthesia.channels`. What it lacks is written
   in [Backlog](Backlog.md) §8 and the bridge goes without.
3. **The dependencies of [Design](Design.md) §2 hold and are tested**:
   the core package refers to nothing; the bridge to the core and the
   channels core only; the ports package to the core and RtMidi only.
4. **One Editor.** Other sections are built in the same Editor. Never
   start a second one on `Unity/`. Keep the project compiling at every
   step.
5. **No test opens a MIDI port or needs a device.** Inputs are
   scripted and outputs record. Devices are for the owner's checks.
6. **Nothing on the path of a message allocates**, and the decoder has
   no Unity type.
7. **Facts marked [memory]** in the design were not checked. M0 and
   the spikes check each and correct the page.
8. **Git.** Work on `dev`. Commit or push only when asked.
9. **Documents with the work.** When a milestone is built,
   `Design.md` and `Demos.md` are updated then, and the log of §9.

## 4. Environment and starting point

On 2026-12-17:

| What | State |
| --- | --- |
| Unity | 6000.7.0f1, one project in `Unity/`, shared with the other sections |
| `jp.keijiro.rtmidi` | 2.2.0 in the manifest, from the Keijiro scoped registry, used by `com.sonosthesia.sound.midi` |
| Control Channels | Phases 1 to 3 built; a public call registers a schema (`ChannelSchemas.Register`). Its Phase 4 (notes) has no plan |
| Packages, scenes and tests of this section | None |

Reported by the other sections, and to be checked again at M0:

- Tests are run through the Unity command line tools against the one
  open Editor (`Unity/AGENTS.md` says how).
- `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor.
  Allocation is measured with the profiler counter *GC Allocated In
  Frame*, and tests count the frames that allocate.
- A Play Mode test assembly lists no platform. Tests that format or
  parse numbers use the invariant culture.

## 5. Design fixed for this phase

[Design](Design.md) is the description. This chapter adds only what the
phase fixes beyond it. It is a stub and M0 fills it.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Can a package outside Control Channels register a schema, write streams to a control channel and read them, through the public interface alone? | Write what is missing in [Backlog](Backlog.md) §8, and tell the owner before stage D |
| S2 | Can a second package open ports through RtMidi beside the synthesizer's input, and can one input port be opened twice on Windows? | Record the limit; an input shared by both is then a question for the owner of Sound |
| S3 | Does the message value type pass through buffers and interfaces with no boxing and no allocation, in the Editor and under IL2CPP? | Change the type before anything is built on it |

### 5.2 The core package

As [Design](Design.md) §3 and §4. To be detailed at M0: the message
type and its size, the two interfaces, how an input says it was
interrupted, how a component finds its input or output.

### 5.3 Notes

As [Design](Design.md) §5. To be detailed at M0: the note type, how a
consumer is told of begins, changes and ends, the recorded sequences
the tests use.

### 5.4 The bridge and local ports

As [Design](Design.md) §6 and §7, after spikes S1 and S2.

### 5.5 Tests

| Where | What |
| --- | --- |
| Edit Mode, core | Messages read and written; bytes to messages and back, with running status; the decoder and the encoder with recorded sequences, plain and MPE; allocation; the dependencies of rule 3 |
| Edit Mode, bridge | A scripted input gives the streams expected; a control channel gives the messages expected in a recording output |
| Edit Mode, ports | The port components against a scripted library layer. No real port |
| Play Mode | Each scene with scripted inputs |

### 5.6 Scenes

Proposed, under `Unity/Assets/Scenes/MIDI/Phase1`, made by one
builder. None exists. Each plays a scripted pattern by default and a
local port when one is chosen.

| Scene | Shows |
| --- | --- |
| `1 Monitor` | Keys that light as messages arrive, with the controllers and the bend of each channel |
| `2 MPE Notes` | An object per note, in code: bend moves it, pressure sizes it, slide colours it |
| `3 Notes As Streams` | The bridge: notes become streams of a control channel, and a stream pool gives each an object |
| `4 Pad To Notes` | A pointer pad of Control Channels plays MPE notes out: to a local port, and to a display of the messages sent |
| `5 Through` | Notes in, changed by operations of Control Channels, notes out |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the channels code and `com.sonosthesia.sound.midi` as they stand. Check every **[memory]** fact of the design. Correct this plan and detail the milestones |
| M1 | A | The three spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | B | `com.sonosthesia.midi`: messages, bytes, the input and output interfaces, the scripted input and the recording output. **Hand-over note for Link** |
| M3 | C | The note model and the decoder for plain MIDI |
| M4 | C | MPE: zones, the decoder, the encoder and its channels |
| M5 | D | `com.sonosthesia.midi.channels`: the `note` schema, the note source, the note output. **Hand-over note** |
| M6 | E | `com.sonosthesia.midi.rtmidi`: the port components |
| M7 | F | The builder, the five scenes, their tests, [Demos](Demos.md) |
| M8 | F | The measurements: allocation, and the cost per message and per note at the rates an MPE instrument gives |
| M9 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the packages, folders and test counts |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D13. Say that the phase may start |
| M1 | Read what the spikes found, S2 above all: can the synthesizer and this section share a port |
| M5 | Agree the fields of the `note` schema for both sections, and confirm what Control Channels Phase 4 now holds (D9, D10) |
| M6 | Play a keyboard, and an MPE instrument if one is at hand, into `2 MPE Notes` and `3 Notes As Streams`: are bend, pressure and slide right |
| M6 | `4 Pad To Notes` into a synth: do the ranges feel right |
| M9 | Judge the phase: is this the right home for MIDI, and should the synthesizer's input be rebuilt on it ([Backlog](Backlog.md) §8) |

## 8. Working method and hand-over

- Work the milestones in order. The work goes on after a hand-over
  note; it does not wait for an answer unless a rule says to ask.
- A hand-over note is written in §9 at M2 and M5 and at the close:
  what exists, how to use it, what differs from this plan and why. The
  note of M2 is written for the agent building the Link client.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

Nothing yet. The phase is not started.
