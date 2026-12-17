# MIDI - Design

The packages proposed for MIDI, and the reasons for the decisions taken
so far.

**Not built: everything on this page is a proposal.** The section was
started on 2026-12-17 and has no code. The owner's decisions of that
day are in §9.1; the rest is the planner's and is listed for
confirmation in [Backlog](Backlog.md) §2 and
[Phase 1](Phase1-NotesAndChannelsBridge.md) §2.2. As each milestone of
a phase is built, its part of this page is corrected against the code
and its **Not built** mark removed.

Facts marked **[memory]** were written from the planner's memory and
not checked against a source. The first milestone of Phase 1 checks
them.

## Contents

1. [Vocabulary](#1-vocabulary)
2. [The packages](#2-the-packages)
3. [Messages](#3-messages)
4. [Inputs and outputs](#4-inputs-and-outputs)
5. [Notes](#5-notes)
6. [The bridge to Control Channels](#6-the-bridge-to-control-channels)
7. [Local ports](#7-local-ports)
8. [MIDI 2.0](#8-midi-20)
9. [Decisions and their reasons](#9-decisions-and-their-reasons)
10. [What exists elsewhere](#10-what-exists-elsewhere)
11. [Open questions](#11-open-questions)

## 1. Vocabulary

| Word | Meaning here |
| --- | --- |
| **Message** | One MIDI message, held as Universal MIDI Packet (UMP) words |
| **Timed message** | A message with the time it was captured or is meant for |
| **Input** | Something that gives timed messages |
| **Output** | Something that takes timed messages |
| **Note** | What lasts from a note-on to its note-off: a pitch, a velocity, and a bend, a pressure and a slide that change while it lasts |
| **Zone** | In MPE, a master channel and the member channels it governs |
| **Channel** | Always a MIDI channel (1 to 16) on this page. A channel of Control Channels is called a "control channel" where both appear |

## 2. The packages

```mermaid
flowchart TB
    MI["com.sonosthesia.midi<br/>messages, inputs and outputs, notes"]
    MC["com.sonosthesia.midi.channels<br/>bridge: notes as streams"]
    MR["com.sonosthesia.midi.rtmidi<br/>local ports"]
    CH["com.sonosthesia.channels"]
    RT["jp.keijiro.rtmidi"]
    LK["com.sonosthesia.link<br/>(Link section)"]
    MC --> MI
    MC --> CH
    MR --> MI
    MR --> RT
    LK --> MI
```

| Package | Holds | Depends on |
| --- | --- | --- |
| `com.sonosthesia.midi` | Messages, conversion from and to bytes, the input and output interfaces, the note decoder and encoder | Nothing |
| `com.sonosthesia.midi.channels` | The `note` schema, the note source and the note output | `com.sonosthesia.midi`, `com.sonosthesia.channels` |
| `com.sonosthesia.midi.rtmidi` | Local MIDI ports as inputs and outputs | `com.sonosthesia.midi`, `jp.keijiro.rtmidi` |

- The core package is a leaf. Any section may use it without meeting
  another.
- The bridge is the only package that knows both MIDI and Control
  Channels, as `com.sonosthesia.channels.signals` and
  `com.sonosthesia.procgeo.signals` are for their two sides. It does
  not know Link or ports: it works with any input and output.
- Nothing here knows Link. The Link client depends on the core package
  and gives the hub's MIDI feeds as inputs and outputs.

Scenes are in `Unity/Assets/Scenes/MIDI`.

## 3. Messages

A message is held as UMP words, in memory as on the Link hub's wire
([the Link protocol](../../Link/Specs/Protocol.md) §9).

| UMP message type | Words | Carries | Phase |
| --- | --- | --- | --- |
| 1 | 1 | System common and real time: clock, start, stop, continue, song position | 1 |
| 2 | 1 | MIDI 1.0 channel voice: notes, controllers, pitch bend, pressure, program change | 1 |
| 3 | 2 | System exclusive in 7-bit data | 1, read and passed on |
| 4 | 2 | MIDI 2.0 channel voice | 2 |

- One value type holds a message of any length the section handles.
  Reading a field of a message costs a shift and a mask, and nothing
  is allocated.
- The package converts between a MIDI 1.0 byte stream and messages,
  with running status understood on the way in and never written on
  the way out. Local ports need this; the Link hub does it itself.

Why UMP in memory, and not a set of types per message as 1.x had: one
type passes through buffers and interfaces with no boxing and no
switch on a class; MIDI 2.0 arrives later as more message types of the
same value; and what the Link client receives is already in this form,
so nothing is converted between the socket and the scene.

## 4. Inputs and outputs

Two interfaces, and nothing else, stand between a way of carrying MIDI
and everything that uses it.

- **An input** gives the timed messages that arrived since it was last
  read, in order. It is read once per frame. It also says when it was
  interrupted (a connection lost, a port unplugged), so that whatever
  decodes notes from it ends them.
- **An output** takes timed messages. It can be asked to silence
  everything it has sounding.
- **Time.** A timed message carries microseconds on a clock that its
  input states, with what that clock reads now. A decoder can then
  tell how old a message is, whatever carried it.
- **A second way to read**, for a consumer that cannot wait for a
  frame (a synthesizer): an input may offer its messages on the thread
  that receives them. Phase 1 defines the interface; nothing in this
  section uses it.
- **For tests**: a scripted input that plays a recorded sequence at
  stated times, and an output that records what it was given.

How a component finds its input or output in a scene (on its own
object, in its parents, by a reference) is set at the first milestone
of Phase 1, in the way the components of Control Channels find their
channel hub.

## 5. Notes

### 5.1 The model

A note has an id, a pitch, a velocity and, while it lasts, a bend in
semitones, a pressure and a slide, then a release velocity.

- **The same key pressed twice gives two notes**; a note-off ends the
  oldest. This is the rule Control Channels wrote for its own note
  sources.
- A note belongs to one decoder. Ids are not reused while a consumer
  may still hold one.

### 5.2 Decoding

| Mode | Bend | Pressure | Slide |
| --- | --- | --- | --- |
| Plain MIDI | The channel's, for every note on it | The channel's, and polyphonic pressure for its note | Controller 74 of the channel, for every note on it |
| MPE | The member channel's for its note, plus the master channel's for all | The member channel's | Controller 74 of the member channel |

- **Zones** are set by hand or by the MPE configuration message. The
  default is one lower zone with fifteen member channels.
- **Bend ranges** default to 48 semitones on member channels and 2 on
  the master, and follow the registered parameter that sets them.
- Sustain and the other controllers are passed to the consumer as
  controllers; the decoder does not hold notes for a pedal. Whether it
  should is an open question (§11).

The decoder is plain C# with no Unity type, tested with recorded
sequences, and allocates nothing per message.

### 5.3 Encoding

The encoder takes notes that begin, change and end, and writes
messages.

- In MPE it gives each note a member channel: a free one first, then
  the one whose note ended longest ago. With more notes than member
  channels, notes share a channel and their expression with it; the
  count is reported.
- It sends a change only when the value changed by a step of the
  message's resolution.
- Told to stop, it ends every note it started.

## 6. The bridge to Control Channels

**Not built.** Package `com.sonosthesia.midi.channels`. No channels
package is changed for it, and it uses only the public interface of the
channels core.

| Component | Does |
| --- | --- |
| Note source | Decodes the notes of an input and writes them to a control channel: a stream begins at each note and ends with it, and its fields follow the note |
| Note output | Reads a control channel and sends each stream as a note to an output, as plain MIDI or as MPE with a member channel per stream |

The streams use a `note` schema, registered by the bridge through the
public registration call of the channels core:

| Field | Value |
| --- | --- |
| Pitch | A MIDI note number with a fraction |
| Velocity, pressure, slide | 0 to 1 |
| Bend | Semitones |
| Channel | The MIDI channel the note came on |

The first three rows are what Control Channels wrote for the schema in
its backlog; the MIDI channel is the planner's addition. The two
sections must agree on the fields before the bridge is built
([Backlog](Backlog.md) §8).

**What this replaces.** Control Channels planned, for its Phase 4, a
package `com.sonosthesia.channels.midi` over RtMidi with this schema
and with note and MPE sources and outputs. The owner decided that MIDI
is handled in packages of its own and bridged to channels. The planner
reads that as: the schema, the note source and the note output are
built here, and Control Channels Phase 4 builds what remains on top
(the arpeggio, the instrument mappings, its account of 1.x), with
local ports from this section (§7). That reading is not confirmed, and
the documents of Control Channels still describe the earlier plan.

## 7. Local ports

**Not built.** Package `com.sonosthesia.midi.rtmidi`, over
`jp.keijiro.rtmidi`, which is already in the project for the
synthesizer.

- An input component names a port, or takes the first, and gives its
  messages; an output component does the same in the other direction.
- Messages are read on the thread the library calls on, stamped there,
  and handed to the frame through a buffer allocated at set-up.
- A port that goes away and comes back is opened again.
- Tests use scripted inputs. No test opens a real port.

Two things are for a spike: whether a second package can open ports
beside `com.sonosthesia.sound.midi`, and whether one input port can be
opened twice on Windows, where the classic MIDI interface gives a port
to one program at a time **[memory]**.

Including local ports in Phase 1 is the planner's default, so that the
section's scenes work with a keyboard and no hub. It is not confirmed.

## 8. MIDI 2.0

Later. What Phase 1 does so that it fits:

- The message type has room for the two-word messages of type 4.
- A note's velocity, pressure, slide and bend are held with more
  resolution than MIDI 1.0 gives.
- A note has a place for per-note controllers beyond the three of MPE.

What it needs from others: a port or a hub that delivers MIDI 2.0. The
Link protocol reserves the message type
([the Link protocol](../../Link/Specs/Protocol.md) §9).

## 9. Decisions and their reasons

### 9.1 Taken by the owner on 2026-12-17

| # | Decision | Reason |
| --- | --- | --- |
| 1 | MIDI, MPE and MIDI 2.0 are handled in Sonosthesia packages, existing ones enhanced or new ones made, and a bridge takes them to Control Channels | Asked where MPE decoding and the `note` schema should live, the owner answered with this. MIDI is not Link's alone: a local port, the synthesizer and Control Channels need the same handling |
| 2 | MIDI is a section of its own in `Docs/` | The owner's word, asked whether the MIDI package should stay documented inside Link |
| 3 | MIDI and MPE first; MIDI 2.0 later | From the brief of the Link section |
| 4 | Documents only for now | The owner's word. Phase 1 is a proposal until the owner starts it |

### 9.2 Why a new package and not an existing one

No package of the 2.0 repository handles MIDI in general.
`com.sonosthesia.sound.midi` is the synthesizer's input from a local
port and depends on the sound engine, so nothing else can build on it
without depending on Sound. A leaf package had to be new. Whether the
synthesizer's input should then be rebuilt on it is for the owner of
Sound ([Backlog](Backlog.md) §8).

## 10. What exists elsewhere

- **`com.sonosthesia.sound.midi`** (2.0, Sound): MIDI input for the
  synthesizer through RtMidi, on a thread of its own with hot-plug,
  with a direct path to the audio thread
  ([Sound Overview](../Sound/Overview.md)). Its code was not read for
  this stub; M0 of Phase 1 reads it.
- **Control Channels** (2.0): no MIDI code. Its plan for Phase 4 is
  described in §6.
- **1.x**, from a reading of its repository on 2026-12-17, as
  background and not as a base: `com.sonosthesia.adaptivemidi` held a
  type per message (note on, note off, control, both pressures, bend,
  clock, sync, song position) and input and output abstractions;
  `com.sonosthesia.midi` built MPE notes (note, velocity, slide,
  pressure, bend in semitones) assuming a 48 semitone range;
  `com.sonosthesia.rtmidi` opened ports; `com.sonosthesia.timelinemidi`
  played MIDI files on the Timeline; `com.sonosthesia.metronome`
  followed MIDI clock.

## 11. Open questions

1. How a component finds its input or output in a scene (§4).
2. Whether the decoder should hold notes while the sustain pedal is
   down, or leave the pedal to the consumer (§5.2).
3. Whether a note's pitch in the `note` schema includes its bend, or
   the two stay apart as written (§6).
4. Whether local ports belong in Phase 1, and under which package
   name (§7).
5. Whether MIDI clock read from a local port should become musical
   time in Unity, as the Link hub does for its own ports.
