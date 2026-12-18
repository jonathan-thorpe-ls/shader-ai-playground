# MIDI - Backlog

The candidates for MIDI's work after Phase 1, highest priority first.
When an item is taken up it moves into a phase plan and leaves this
file; when a phase finishes, what it left open is added here.

Updated on 2026-12-17, when Phase 1 finished. No phase is in progress.
Sources: "Design" is [Design.md](Design.md); "P1" is the plan and log
of [Phase 1](Done/Phase1-NotesAndChannelsBridge.md); "Link" is the
[Link](../Link/Overview.md) section, where this section's first ideas
were written.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next](#4-p1-next)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

| From | Check |
| --- | --- |
| P1 §7, M1 | Read what spike S2 found ([Design](Design.md) §7): on Windows a port opens for one handle at a time. Can the synthesizer and this section share a keyboard, and should they share one port reader? |
| P1 S2 | Open an **input** port twice on Windows (a scene's port input and the synthesizer's input on the same keyboard). Only an output could be checked: the machine had no input port |
| P1 §7, M6 | Play a keyboard, and an MPE instrument if one is at hand, into [`2 MPE Notes`](Demos.md#3-2-mpe-notes) and [`3 Notes As Streams`](Demos.md#4-3-notes-as-streams): are bend, pressure and slide right? Type the port's name (or `*`) in *MIDI In/Port* |
| P1 §7, M6 | [`4 Pad To Notes`](Demos.md#5-4-pad-to-notes) into a synth, an MPE one ideally: do the ranges feel right (two octaves across the pad, slide up it, the pressure of a mouse press)? |
| P1 §7, M5 | Agree the fields of the `note` schema for both sections, and confirm what Control Channels Phase 4 now holds (D9, D10; §2 below) |
| P1 §7, M9 | Judge the phase: is this the right home for MIDI, and should the synthesizer's input be rebuilt on it (§8)? |
| P1 S3 | Allocation and cost in an IL2CPP player. Every measurement was made in the Editor, Debug code ([Design](Design.md) §8) |

## 2. Decisions to confirm

The documents and the code were written with these defaults. None is
confirmed. The decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §10.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The thirteen defaults of Phase 1, built as written | [P1](Done/Phase1-NotesAndChannelsBridge.md) §2.2 | Among them: the three packages and their names (D2); UMP words as the message in memory (D3); the sustain pedal left to the consumer (D7); the `note` schema's fields (D9); local ports over RtMidi (D11) |
| The decisions Phase 1 took on the way | [Design](Design.md) §10.4, [P1](Done/Phase1-NotesAndChannelsBridge.md) §9 | Among them: the bridge's assembly is `Sonosthesia.Midi.Channels`; the schema's field `releaseVelocity`; `pitch` changing and without the bend; the channel field 1 to 16; ports opened in Play Mode only by default |
| The bridge is named `com.sonosthesia.midi.channels` and belongs to this section | [Design](Design.md) §2, §6 | Control Channels had planned `com.sonosthesia.channels.midi`. Say if the bridge should carry that name or belong to that section |
| The bridge takes the place of part of Control Channels Phase 4 | [Design](Design.md) §6 | The `note` schema and the note sources and outputs are built here. That phase keeps the arpeggio, the instrument mappings and its account of 1.x |
| The section has no brief | [Done/](Done/) | It was started from two answers of the owner and from what Link had planned. A brief of the owner's would go in `Done/` |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 2 | **Phase 2: MIDI 2.0.** No plan. The two-word channel voice messages read and written; a note's values at full resolution; per-note controllers and per-note pitch on the note; the encoder writing MIDI 2.0 when its output takes it | Phase 1 left room for it ([Design](Design.md) §9). It needs something that delivers MIDI 2.0: the Link hub (its Phase 5), or a local port through a library that speaks it; RtMidi's C# wrapper 2.2.0 gives bytes only (read on 2026-12-17) |

## 4. P1: next

| Item | Note | From |
| --- | --- | --- |
| **The synthesizer played by notes of this section** | A consumer that takes messages on the receiving thread (`IMidiThreadInput`, built and not used) and gives them to the sound engine. A dependency between areas, for the owner to decide; it also settles who holds a port (§1) | Design §4.1, §7 |
| **MIDI clock as musical time in Unity** | A follower that reads clock, start, stop and song position from an input. The port input drops timing clock today; it would keep it for this | Design §12 |
| **An IL2CPP player build of the scenes** | To measure allocation and cost there, and to check S3 | P1 S3 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Notes held by the sustain pedal | If consumers turn out to need it from the decoder | P1 D7, Design §12 |
| A bridge to Control Signals | A controller as a signal, the count of held notes, an event at each note | |
| Local ports on a phone or a headset | The RtMidi package ships an Android plug-in; whether it finds a port there was not checked. The Link hub is the other way in there | Design §7 |
| Scheduled sending on a port | The port output sends at once; a message timed in the future is sent early. Worth it when a consumer sends ahead (an arpeggio, a sequencer) | Design §7 |
| Choosing a port from a list | A scene names its port as text; a drop-down of the ports there are, in the Inspector and in Play Mode | P1 M7 |
| The decoder reads UMP groups | It ignores the group today; a source with several groups (MIDI 2.0, or a hub feed with sixteen groups) would need them apart | Design §5.2 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| MIDI files as an input | A file played against a clock gives timed messages like any input. 1.x played them on the Timeline | Design §11 |
| Recording an input to a file | The reverse | |
| Another library for local ports | One that speaks MIDI 2.0, or the system's own interface on each platform | §3 |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- **MPE decoding inside the Link client**, with a bridge from Link to
  Control Channels. The first stub of the Link section; the owner
  asked for MIDI packages and a bridge from those.
- **A type per message**, as 1.x had in `com.sonosthesia.adaptivemidi`.
  Set aside for one value type of UMP words ([Design](Design.md) §3).
- **Enhancing `com.sonosthesia.sound.midi` into the general package.**
  It depends on the sound engine, so nothing could build on it without
  depending on Sound ([Design](Design.md) §10.2).

## 8. For other sections

Found while planning and building. They belong to other sections and
are not this section's to change.

- **Control Channels: a bug in the interaction package.**
  `InteractionEndpoints.Forget`
  (`Unity/Packages/com.sonosthesia.channels.interaction/Runtime/Endpoints/InteractionEndpoint.cs`,
  line 140, called from `OnDisable`) throws an index out of range when a scene that holds
  interaction endpoints is closed after a domain reload: the static
  list of endpoints is emptied by the reload while the endpoints keep
  their ids. Seen on 2026-12-17 when the MIDI builder replaced a
  Control Channels Phase 3 scene that was open. Not fixed here (P1 M7).
- **Control Channels: its Phase 4.** That section plans, in its
  [Backlog](../ControlChannels/Backlog.md) §3, a package
  `com.sonosthesia.channels.midi` over RtMidi with the `note` schema
  and note and MPE sources and outputs. They are now built here: the
  schema, `MidiNoteSource` and `MidiNoteOutput` in
  `com.sonosthesia.midi.channels`, and local ports in
  `com.sonosthesia.midi.rtmidi`. Phase 4 would build on them: the
  arpeggio, the instrument mappings, the account of 1.x. Its documents
  still describe the earlier plan and were not edited from here.
- **Control Channels: the `note` schema's fields** were taken from that
  backlog's words (pitch as a note number with a fraction, values from
  0 to 1, bend in semitones; the same key twice is two streams; a
  note-off ends the oldest; an MPE output holds 15 streams), with the
  MIDI channel and `releaseVelocity` added ([Design](Design.md) §6.1).
  The two sections have still to agree on them.
- **Sound.** `com.sonosthesia.sound.midi` reads every local input port
  for the synthesizer with its own parser. It could read through
  `com.sonosthesia.midi` now that it exists. Since a port opens for one
  handle at a time on Windows (S2), a scene of this section and the
  synthesizer cannot both open the same keyboard. Both are for the
  owner of Sound to decide.
- **Link.** Its Unity client can now be built on `com.sonosthesia.midi`
  ([Link Phase 1](../Link/Done/Phase1-HubAndUnityClient.md)); the hand-over
  note for it is in [P1](Done/Phase1-NotesAndChannelsBridge.md) §9.3.
