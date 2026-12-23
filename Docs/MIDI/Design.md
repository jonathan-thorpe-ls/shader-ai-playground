# MIDI - Design

The packages of MIDI as they are built, and the reasons for the
decisions taken.

Phase 1 built everything on this page on 2026-12-17, except where a
part is marked **Not built** (MIDI 2.0, §9). Its plan and log are in
[Done/Phase1-NotesAndChannelsBridge.md](Done/Phase1-NotesAndChannelsBridge.md).
The owner's decisions are in §10.1. The rest are the planner's
defaults (D1 to D13 of that plan), built as written and not yet
confirmed ([Backlog](Backlog.md) §2).

## Contents

1. [Vocabulary](#1-vocabulary)
2. [The packages](#2-the-packages)
3. [Messages](#3-messages)
4. [Inputs and outputs](#4-inputs-and-outputs)
5. [Notes](#5-notes)
6. [The bridge to Control Channels](#6-the-bridge-to-control-channels)
7. [Local ports](#7-local-ports)
8. [Measurements](#8-measurements)
9. [MIDI 2.0](#9-midi-20)
10. [Decisions and their reasons](#10-decisions-and-their-reasons)
11. [What exists elsewhere](#11-what-exists-elsewhere)
12. [Open questions](#12-open-questions)

## 1. Vocabulary

| Word | Meaning here |
| --- | --- |
| **Message** | One MIDI message, held as Universal MIDI Packet (UMP) words |
| **Timed message** | A message with the time it was captured or is meant for, in microseconds on its input's or output's clock |
| **Input** | Something that gives timed messages |
| **Output** | Something that takes timed messages |
| **Note** | What lasts from a note-on to its note-off: a key, a velocity, and a bend, a pressure and a slide that change while it lasts, then a release velocity |
| **Zone** | In MPE, a master channel and the member channels it governs |
| **Channel** | Always a MIDI channel on this page, 1 to 16 in text and 0 to 15 in code. A channel of Control Channels is called a "control channel" where both appear |

## 2. The packages

```mermaid
flowchart TB
    subgraph MI["com.sonosthesia.midi"]
        CORE["Sonosthesia.Midi<br/>messages, bytes, interfaces, notes<br/>(no Unity type)"]
        UNI["Sonosthesia.Midi.Unity<br/>input and output components"]
        UNI --> CORE
    end
    MC["com.sonosthesia.midi.channels<br/>Sonosthesia.Midi.Channels<br/>note schema, source, output"]
    MR["com.sonosthesia.midi.rtmidi<br/>Sonosthesia.Midi.RtMidi<br/>local ports"]
    CH["com.sonosthesia.channels"]
    RT["jp.keijiro.rtmidi"]
    LK["com.sonosthesia.link<br/>(Link section, not built)"]
    MC --> MI
    MC --> CH
    MR --> MI
    MR --> RT
    LK -.-> MI
```

| Package | Assemblies | Holds | Depends on |
| --- | --- | --- | --- |
| `com.sonosthesia.midi` | `Sonosthesia.Midi` (`Runtime/Core`, no engine references), `Sonosthesia.Midi.Unity` (`Runtime/Unity`) | Messages and bytes, the input and output interfaces, scripted inputs and recording outputs, the note decoder and encoder, patterns; the input and output components | Nothing |
| `com.sonosthesia.midi.channels` | `Sonosthesia.Midi.Channels`, its Editor assembly | The `note` schema, the note source, the note output | `com.sonosthesia.midi`, `com.sonosthesia.channels` |
| `com.sonosthesia.midi.rtmidi` | `Sonosthesia.Midi.RtMidi` | Local ports as an input and an output component, over a library layer | `com.sonosthesia.midi`, `jp.keijiro.rtmidi` |

- The core package is a leaf. Its first assembly refers to no Unity
  assembly at all, so the decoder and the encoder run anywhere.
- The bridge is the only package that knows both MIDI and Control
  Channels. It knows no port and no Link: it works with any input and
  output.
- Nothing here knows Link. The Link client will depend on the core
  package and give the hub's feeds as inputs and outputs (§4.4).
- `DependencyTests` in `com.sonosthesia.testing` fails if a package
  lists another dependency, if the core's assembly gains a reference, or
  if a compiled MIDI assembly refers to a Sonosthesia assembly it may
  not: the project's one table of dependencies has a row for each.
- The bridge's assembly is named `Sonosthesia.Midi.Channels`, not
  `Sonosthesia.Channels.Midi`: the dependency rules treat every assembly
  whose name starts with `Sonosthesia.Channels` as one of Control
  Channels' own.

Scenes are in `Unity/Assets/Scenes/MIDI` ([Demos](Demos.md)).

## 3. Messages

A message is a `readonly struct MidiMessage` of two `uint` words, 8
bytes, in memory as on the Link hub's wire
([the Link protocol](../../Link/Specs/Protocol.md) §9). A
`TimedMidiMessage` adds a `long` time in microseconds.

| UMP message type | Words | Carries | State |
| --- | --- | --- | --- |
| 1 | 1 | System common and real time: clock, start, stop, continue, song position | Built |
| 2 | 1 | MIDI 1.0 channel voice: notes, controllers, pitch bend, pressure, program change | Built |
| 3 | 2 | System exclusive in 7-bit data, up to 6 bytes a packet | Built: read, written and passed on; nothing interprets it |
| 4 | 2 | MIDI 2.0 channel voice | Recognised as a kind; **Not built** (§9) |

- Every field is a shift and a mask: status, channel, key, velocity,
  controller, value, 14-bit bend, group. `Kind` names what a message
  is; `IsNoteStart` treats a note-on of velocity 0 as an end.
  Factories build each kind. Nothing allocates, and the type boxes
  nowhere on the message path (spike S3, §10.3).
- `MidiBytes.Write` writes a message as MIDI 1.0 bytes, never with
  running status. `MidiByteParser` reads a byte stream: running
  status, real-time bytes between the bytes of another message, system
  exclusive cut into packets of six, a status byte inside system
  exclusive ending it, and system common clearing running status. What
  it cannot read it counts (`Dropped`).

Why UMP in memory, and not a type per message as 1.x had: one type
passes through buffers and interfaces with no boxing and no switch on
a class; MIDI 2.0 comes later as more message types of the same value;
and what the Link client receives is already in this form.

## 4. Inputs and outputs

### 4.1 The interfaces

```mermaid
classDiagram
    class IMidiClock {
        long Now
    }
    class IMidiInput {
        string Name
        IMidiClock Clock
        int Read(Span~TimedMidiMessage~)
        long Interruptions
    }
    class IMidiOutput {
        string Name
        IMidiClock Clock
        Send(in TimedMidiMessage)
        Silence()
    }
    class IMidiThreadInput {
        AddReceiver(IMidiReceiver)
        RemoveReceiver(IMidiReceiver)
    }
    class IMidiReceiver {
        Receive(in TimedMidiMessage)
    }
    IMidiInput --> IMidiClock
    IMidiOutput --> IMidiClock
    IMidiThreadInput --> IMidiReceiver
```

- **An input** moves the messages that arrived since the last read
  into a span, oldest first. Fewer than the span holds means there are
  no more now. `Interruptions` rises each time it was interrupted (a
  port gone, a pattern restarted). A decoder that sees it change ends
  its notes.
- **An output** takes timed messages: a time at or before its clock's
  `Now` means now, and an output that cannot schedule sends at once.
  `Silence` ends every note it has sounding; `MidiSoundingNotes` (a
  bit set by group, channel and key) keeps the count for the outputs
  that need it.
- **Time.** Microseconds on the clock the input or output states.
  `StopwatchMidiClock` reads the system's high-resolution timer;
  `ManualMidiClock` is set by tests.
- **The second way to read.** `IMidiThreadInput` gives each message to
  receivers on the thread that receives it, for a consumer that cannot
  wait for a frame. The port inputs (§7) and Link's MIDI input offer it,
  and the synthesizer's `MidiSynthInput` takes its notes this way.
- **For tests.** `ScriptedMidiInput` plays messages added at stated
  times against its clock (`AddBytes` parses bytes) and can be
  interrupted. `RecordingMidiOutput` keeps what it was given, counts
  by kind and silences.

### 4.2 Components in a scene

A component that reads MIDI holds a `MidiInputComponent`; one that
writes holds a `MidiOutputComponent`. **A component finds its input or
output by its reference, or else on its own object or above it**
(`Find`), as the components of Control Channels find their hub. This
answers open question 1 of the first design.

`MidiInputComponent` gathers its source's messages **once per frame**,
at the first read of the frame, into a buffer that every reader of the
frame shares (`Messages`, `Interruptions`). So several components can
read one input, and none takes the others' messages. The buffer
starts at 1,024 messages and doubles, each time counted, up to 65,536;
beyond that a frame's messages are dropped and counted. In Edit Mode a
frame is a counter that tests move on
(`MidiInputComponent.AdvanceEditFrame`). One consequence: every
reader of a frame sees the same messages, and a component that does
not read in a frame misses that frame's messages.

| Component | Does |
| --- | --- |
| `MidiInputHost` | Gives an `IMidiInput` set in code: how the Link client, or a script, puts an input in a scene |
| `MidiPatternInput` | Plays a list of timed byte messages in a loop, at their exact times, against a stopwatch or a clock a test gives. Each start counts as an interruption. Its steps are serialised, so a scene keeps its pattern |
| `MidiInputSwitch` | Takes the first of its inputs that is available. A change of input counts as an interruption. The demo scenes put a port first and their pattern second, so the pattern plays until a port is open |
| `MidiOutputHost` | Sends to an `IMidiOutput` set in code |
| `MidiOutputMonitor` | Keeps the last 64 messages sent, counts by kind and the notes sounding, and passes everything on to a next output |
| `MidiPortInput`, `MidiPortOutput` | Local ports (§7) |

### 4.3 Patterns

`MidiPattern` builds the steps of a pattern in code: notes, bends,
pressures and slides, ramps of each, the MPE configuration and an MPE
note with its glide, swell and slide. The demo scenes and the tests
use it.

### 4.4 For the Link client

The Link client gives each feed of the hub as an `IMidiInput` (and an
`IMidiOutput`) on the hub's clock and puts it in a scene with
`MidiInputHost` (`MidiOutputHost`). Everything downstream, notes and
the bridge included, then works unchanged. The hand-over note of M2 in
the [plan's log](Done/Phase1-NotesAndChannelsBridge.md) says more.

## 5. Notes

### 5.1 The model

A `MidiNote` has an id, a channel, a key, a velocity, a bend in
semitones, a pressure and a slide, a release velocity, its begin time
and the time of its last change, and its role in MPE. Its `Pitch` is
the key plus the bend. Values are floats from 0 to 1, more resolution
than MIDI 1.0 gives.

- **The same key pressed twice gives two notes**, and a note-off ends
  the oldest of its channel and key. A note-off that matches nothing
  is counted (`UnmatchedEnds`).
- **Ids are never reused** by a decoder.
- A note takes its channel's bend, pressure and slide at its note-on,
  so the expression sent just before it applies (as MPE senders do).
- A consumer implements `IMidiNoteListener`: `OnNoteBegin`,
  `OnNoteChange` (with what changed: bend, pressure, slide), `OnNoteEnd`
  (with why: released, all notes off, interrupted, reconfigured,
  reset), and `OnControl` for every controller message.

```mermaid
stateDiagram-v2
    [*] --> Sounding: note-on (velocity above 0)
    Sounding --> Sounding: bend, pressure, slide
    Sounding --> [*]: note-off, or note-on of velocity 0 (Released)
    Sounding --> [*]: All Notes Off or All Sound Off (AllNotesOff)
    Sounding --> [*]: the input interrupted (Interrupted)
    Sounding --> [*]: MPE zones changed under it (Reconfigured)
```

### 5.2 Decoding

`MidiNoteDecoder` is plain C# with no Unity type. It takes timed
messages one at a time and tells a listener. It allocates nothing per
message, and holds at most `maximumNotes` (256) notes, counting the
rest.

| Mode | Bend | Pressure | Slide |
| --- | --- | --- | --- |
| Plain MIDI | The channel's, for every note on it, over the channel's range (2 semitones by default) | The channel's, and polyphonic pressure for its key | Controller 74 of the channel |
| MPE | The member channel's over its range (48), plus the master channel's over its range (2) for every note of the zone | The member channel's | Controller 74 of the member channel |

- **Zones.** One lower zone of fifteen members by default. When
  `followConfiguration` is on, the MPE configuration message
  (registered parameter 6 on channel 1 or 16) sets the zones; a note
  whose channel changes role ends as reconfigured, and the bend ranges
  return to their defaults. Notes on a master channel are played too;
  the master's pressure and slide apply to them only.
- **Bend ranges** follow registered parameter 0 (data entry, with
  cents). In MPE a range set on a member sets every member of the
  zone. A non-registered parameter in progress keeps data entry from
  changing a range.
- **All Notes Off and All Sound Off** end the notes of the channel, of
  the whole zone when sent on a master. **Reset All Controllers** sets
  bend and pressure back.
- **The sustain pedal** is passed on as a controller like any other.
  The decoder does not hold notes for it (D7).
- **Groups.** The decoder ignores the UMP group: the messages of every
  group are read as one.
- `Interrupt` ends every note as interrupted and forgets the
  channels' state; `EndAll` ends them with a reason given.

### 5.3 Encoding

`MidiNoteEncoder` takes notes that begin, change and end, as
`MidiNoteValues` (a pitch with a fraction, a velocity, a bend, a
pressure, a slide), and writes messages to an output.

- **Key and bend.** The key is the pitch at the begin, rounded. What
  is left of the pitch, plus the bend, is sent as pitch bend. A pitch
  that moves while the note lasts (a finger gliding on a pad) keeps
  its key and bends.
- **MPE channels.** Each note gets a member channel: the one with the
  fewest notes, then the one whose last note ended longest ago. With
  more notes than members, notes share a channel and its expression,
  and the encoder counts it (`Shared`).
- **Only changes are sent**: a bend, a pressure or a slide is sent
  when its value at the message's resolution changed. In MPE the order
  before a note-on is bend, slide (controller 74), pressure, then the
  note-on. In plain mode pressure is polyphonic and sent after the
  note-on.
- **Configuration.** Before its first note, the encoder sends the MPE
  configuration message on the master channel, and the bend range on
  the members when it is not 48 (in plain mode, when it is not 2).
- `End` sends the note-off with a release velocity; `EndAll` ends
  every note it started; a full encoder returns no handle and counts
  the note.

## 6. The bridge to Control Channels

Package `com.sonosthesia.midi.channels`. **No channels package was
changed for it**, and it uses only the public interface of the
channels core (spike S1, §10.3).

### 6.1 The `note` schema

Registered by the bridge with `ChannelSchemas.Register`.

| Field | Kind | Value |
| --- | --- | --- |
| `pitch` | changing | A note number with a fraction. From MIDI it is the key; a stream from a pad may glide |
| `velocity` | fixed | 0 to 1 |
| `bend` | changing | Semitones, apart from the pitch |
| `pressure`, `slide` | changing | 0 to 1 |
| `channel` | fixed, an id | The MIDI channel the note came on, 1 to 16 |
| `releaseVelocity` | final | 0 to 1, written at the end. Named so because `release` is taken by the channels core |

The pitch does not include the bend, as the first design proposed
(open question 3 is left as written; the note's own `Pitch` does
include it). The two sections have not agreed the fields yet
([Backlog](Backlog.md) §2).

**When it is registered.** At `SubsystemRegistration` in a player, by
an `[InitializeOnLoadMethod]` in the Editor, and by every component of
the bridge when it is enabled. A hub enabled before the schema was
registered has reported its `note` rows as unknown; it hears of the
registration and builds them (Control Channels
[Design](../ControlChannels/Design.md) §8).

### 6.2 The note source and the note output

```mermaid
sequenceDiagram
    participant In as MIDI input component
    participant Src as MidiNoteSource
    participant Dec as MidiNoteDecoder
    participant Ch as control channel
    participant Out as MidiNoteOutput
    participant Enc as MidiNoteEncoder
    participant O as MIDI output
    Note over Src: Update, before the hub steps
    Src->>In: Messages, Interruptions (gathered once per frame)
    Src->>Dec: Process(message), each in order
    Dec-->>Src: OnNoteBegin / OnNoteChange / OnNoteEnd
    Src->>Ch: Begin(offset), Set fields, End(reason, offset)
    Note over Ch: the hub steps (LateUpdate)
    Ch-->>Out: OnBegin, OnStepped, OnEnd (listener)
    Out->>Enc: Begin, Change, End
    Enc->>O: note-on, bend, pressure, slide, note-off
```

| Component | Does |
| --- | --- |
| `MidiNoteSource` | Decodes the notes of an input (plain or MPE, its own decoder settings) and writes each as a stream of a control channel. A stream begins at its message's time within the frame: the offset is the message's time from the input's clock now, at most 0, and 0 for a message more than a second old (another clock). An interruption of the input, or a change of input, ends the streams as `SourceLost`; all notes off and reconfiguration end them as `Killed`. It follows up to 256 streams and counts the notes beyond |
| `MidiNoteOutput` | Listens to a control channel and plays each live stream as a note: it begins in the hub's step, its expression follows the fields at each step, and it ends with the stream with its release velocity (0.5 without the field). Fields are found by name and can be renamed, so a channel need not have the `note` schema: without `velocity` a note plays at the default velocity (0.8), without `pitch` nothing plays and the component reports it. Times are mapped from the channel's clock to the output's. Disabling it ends every note it started |

Both report problems through `Problem` and do not throw. A test can
give the output an `IMidiOutput` in code (`OutputOverride`).

## 7. Local ports

Package `com.sonosthesia.midi.rtmidi`, over `jp.keijiro.rtmidi` 2.2.0,
which the synthesizer already used. Since 2026-12-23 it is the only
package that does: the synthesizer's MIDI input is built on it.

- **A library layer.** `IMidiPortLibrary` lists the input and output
  ports, counts them without allocating, and opens one by name.
  `RtMidiPortLibrary` is RtMidi's; `ScriptedPortLibrary` is one in
  code, used by every test, which opens a port once only as Windows
  does. `MidiPorts.Library` is the one the components use: RtMidi's,
  made at first use, unless a test sets another. A missing native
  plug-in leaves it null and the components say so.
- **`MidiThreadBuffer`** (in the core) is what an input that receives on a
  thread of its own keeps between two reads: the ring, the receivers and
  the counts. `MidiPortInput` and Link's events feed hold one each. The
  port calls its receivers under its own lock, so that one that was
  removed is not called again.
- **`MidiPortInput`** names a port, `*` for the first there is, or
  nothing for none. Bytes are parsed on RtMidi's thread, stamped there
  with the clock, given to the thread receivers, and kept in a ring
  made at set-up until the frame gathers them; a full ring drops the
  newest and counts them. RtMidi is told to keep system exclusive and
  to drop timing clock and active sensing.
- **`MidiEveryPortInput`** (2026-12-23) is every local input port as one
  input, for something to be played by whatever keyboard is plugged in.
  Each port has a UMP group of its own, so the same key on two of them is
  two notes for a reader that looks at the group. A port that goes away
  has its notes ended by note-offs, and the others play on; so that is
  not an interruption. A port that is refused is tried again every two
  seconds.
- **`MidiPortOutput`** names a port the same way, writes each message
  as bytes at once (it cannot schedule) and keeps the notes it has
  sounding. `Silence`, disabling and a lost port end or forget them.
- **Ports come and go.** A component counts the ports each frame, a
  call that allocates nothing, and lists them again (which allocates
  their names) only when the count changes, or once a second while the
  port it names is missing. A port that goes away interrupts the input
  and is opened again when it comes back.
- **Play Mode only.** A component opens its port in Play Mode, unless
  told to in Edit Mode too: a port the Editor holds is held from every
  other program. With no port named, RtMidi is not even started.
- **No test opens a real port** or needs a device.

What spike S2 found on Windows (2026-12-17, RtMidi on the Windows MM
interface): the machine had no input port and one output, the system's
GS Wavetable Synth. Opening that output a second time while it was
open failed ("error creating Windows MM MIDI output port"). So **a
port opens for one handle at a time**, even within one program. The
same was not checked for an input, for want of one. If it holds, a
scene's `MidiPortInput` and a `MidiEveryPortInput`, which the
synthesizer's `MidiSynthInput` uses when it is given no input, cannot
both have the same keyboard. In such a scene give the synthesizer the
`MidiPortInput`: several components read one input.

## 8. Measurements

Measured on 2026-12-17 in the Editor (Debug code, Intel i7-11800H),
by the explicit tests of the category `MidiPerformance`. Reports go to
`Unity/Temp/MidiPerformance`. The load is a dense MPE instrument:
fifteen notes held, each moving its bend, pressure and slide 250 times
a second, 11,265 messages a second.

| What | Cost | Budget of the test |
| --- | --- | --- |
| Parsing bytes into messages | 0.24 µs a message | 1 µs |
| Decoding MPE | 0.53 µs a message; 5.9 ms for one second of the load, 0.6 % of a core | 2 µs |
| Encoding MPE | 1.47 µs a change of three expressions | 3 µs |
| The bridge through: input, note source, hub, note output, recording output | 373 µs a frame at 60 frames a second (187 messages in, 42 out a frame); 2.0 µs a message in | 2 ms a frame |

Allocation is **0 bytes** in every one of these, and over 1,000 frames
of each demo scene's scripts after 1,000 of warm-up (the scene tests).
Measured with the profiler counter *GC Allocated In Frame*, the
smallest of three windows, because `GC.GetAllocatedBytesForCurrentThread`
reads 0 in this Editor. In Play Mode in the Editor every frame
allocates, the Editor's own threads included, so the Play Mode tests
report allocating frames and do not assert them. IL2CPP was not
measured ([Backlog](Backlog.md) §5).

## 9. MIDI 2.0

**Not built.** What Phase 1 did so that it fits:

- The message type holds two words, the size of the channel voice
  messages of type 4, and names them as a kind.
- A note's values are floats, with more resolution than MIDI 1.0.

What it needs: messages of type 4 read into notes and written by the
encoder; per-note controllers and per-note pitch; and a port or a hub
that delivers MIDI 2.0. RtMidi's C# wrapper 2.2.0 gives bytes only (it
was read on 2026-12-17). The Link protocol reserves the message type
([the Link protocol](../../Link/Specs/Protocol.md) §9).

## 10. Decisions and their reasons

### 10.1 Taken by the owner on 2026-12-17

| # | Decision | Reason |
| --- | --- | --- |
| 1 | MIDI, MPE and MIDI 2.0 are handled in Sonosthesia packages, existing ones enhanced or new ones made, and a bridge takes them to Control Channels | Asked where MPE decoding and the `note` schema should live, the owner answered with this. MIDI is not Link's alone: a local port, the synthesizer and Control Channels need the same handling |
| 2 | MIDI is a section of its own in `Docs/` | The owner's word, asked whether the MIDI package should stay documented inside Link |
| 3 | MIDI and MPE first; MIDI 2.0 later | From the brief of the Link section |
| 4 | Phase 1 is built | Asked the same day to implement its plan. The defaults of the plan were built as written and are still to be confirmed |

### 10.2 Why a new package and not an existing one

No package of the 2.0 repository handled MIDI in general.
`com.sonosthesia.sound.midi` is the synthesizer's input from a local
port and depends on the sound engine, so nothing else can build on it
without depending on Sound. A leaf package had to be new. The
synthesizer's input was rebuilt on it on 2026-12-23, with the owner's
word (Sound [Design](../Sound/Design.md) §13.10).

### 10.3 What the spikes of Phase 1 found

| # | Question | Answer |
| --- | --- | --- |
| S1 | Can a package outside Control Channels register a schema, write streams to a control channel and read them, through the public interface alone? | **Yes.** `ChannelSchemas.Register`, writers, listeners and the hub's declarations are public. The test `SpikeS1_...` in the bridge's tests keeps the check. A hub enabled before registration builds again when told (§6.1) |
| S2 | Can a second package open ports beside the synthesizer's input, and can one port be opened twice on Windows? | **A port opens for one handle at a time** (an output, checked; an input, not checked: no input port on the machine). See §7 |
| S3 | Does the message type pass through buffers and interfaces with no boxing and no allocation? | **Yes in the Editor**: 0 bytes through parsing, decoding, encoding, gathering and the bridge. IL2CPP was not checked |

### 10.4 Smaller decisions of Phase 1

| Decision | Reason |
| --- | --- |
| An input is gathered once per frame and shared | Several components read one input (a display and a note source in the same scene); none should take another's messages |
| An interruption is a counter, not an event | A reader that sees it change, whenever it reads, knows its notes are stale. No callback to register or miss |
| The schema's `pitch` is changing | A pad glides. The encoder keeps the key of the begin and bends, so a note from MIDI, whose pitch does not move, is unchanged |
| The channel field is 1 to 16 | What a musician reads. Code uses 0 to 15 everywhere else |
| The decoder ignores the group | Phase 1 reads MIDI 1.0 from one port or one feed; groups matter with MIDI 2.0 |
| Ports open in Play Mode only, by default | Edit Mode would hold a keyboard from every other program while a scene is merely open |
| A scene's port names none; `*` takes the first | The scenes must play their pattern on any machine; naming a port is the user's choice |
| The core's first assembly has no static field | The attribute that the Unity 6.7 analyser asks for on static fields is in a Unity assembly, which that assembly may not refer to |

## 11. What exists elsewhere

- **`com.sonosthesia.sound.midi`** (2.0, Sound): the synthesizer's
  input, a receiver on an input of this section since 2026-12-23. Until
  then it had a parser and a port layer of its own, which were the model
  for this section's.
- **Control Channels** (2.0): no MIDI code. Its documents still
  describe the package it had planned for its Phase 4
  (`com.sonosthesia.channels.midi`); see [Backlog](Backlog.md) §8.
- **1.x**, from a reading of its repository on 2026-12-17, as
  background and not as a base: `com.sonosthesia.adaptivemidi` held a
  type per message and input and output abstractions;
  `com.sonosthesia.midi` built MPE notes assuming a 48 semitone range;
  `com.sonosthesia.rtmidi` opened ports; `com.sonosthesia.timelinemidi`
  played MIDI files on the Timeline; `com.sonosthesia.metronome`
  followed MIDI clock.

## 12. Open questions

1. Whether the decoder should hold notes while the sustain pedal is
   down, or leave the pedal to the consumer (§5.2).
2. Whether the `note` schema's pitch should include the bend (§6.1).
3. Whether MIDI clock read from a local port should become musical
   time in Unity, as the Link hub does for its own ports. The port
   input drops timing clock today (§7).
4. Whether the synthesizer and this section should share a port
   reader, given that a port opens for one handle (§7).
