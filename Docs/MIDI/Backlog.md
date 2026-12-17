# MIDI - Backlog

The work proposed for MIDI and the candidates after it, highest
priority first. When an item is taken up it moves into a phase plan and
leaves this file; when a phase finishes, what it left open is added
here.

Written on 2026-12-17, the day the section started. Nothing is built.
Sources: "Design" is [Design.md](Design.md); "P1" is the plan proposed
for [Phase 1](Phase1-NotesAndChannelsBridge.md); "Link" is the
[Link](../Link/Overview.md) section, where this section's first ideas
were written.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next, after the phases](#4-p1-next-after-the-phases)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

The plan of Phase 1 lists its checks in its §7, and the milestone that
names one adds it here. These are open before anything is built.

| From | Check |
| --- | --- |
| P1, before M0 | Say that Phase 1 may start. Until then the section has documents only |
| P1, before M0 | Confirm or change the defaults D1 to D13 of [Phase 1](Phase1-NotesAndChannelsBridge.md) §2.2 (also §2 below) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §9.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The thirteen defaults of Phase 1 | [P1](Phase1-NotesAndChannelsBridge.md) §2.2 | Among them: the three packages and their names (D2); UMP words as the message in memory (D3); the `note` schema's fields (D9); local ports in this phase (D11) |
| The section's folder is `Docs/MIDI` | This folder | The owner said MIDI is its own section and did not name the folder. Scenes follow as `Unity/Assets/Scenes/MIDI` |
| The bridge is named `com.sonosthesia.midi.channels` and belongs to this section | [Design](Design.md) §2, §6 | Control Channels had planned `com.sonosthesia.channels.midi`. Say if the bridge should carry that name or belong to that section |
| The bridge takes the place of part of Control Channels Phase 4 | [Design](Design.md) §6 | The `note` schema and the note and MPE sources and outputs would be built here first. That phase keeps the arpeggio, the instrument mappings and its account of 1.x |
| The order of this phase and Link's | [P1](Phase1-NotesAndChannelsBridge.md) §1 | Link's Unity client waits for this phase's M2. Say which phase starts first, or whether they run side by side |
| The section has no brief and no `Done/` folder | This folder | It was started from two answers of the owner and from what Link had planned. A brief of the owner's would go in `Done/` |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: Notes, and the bridge to Control Channels](Phase1-NotesAndChannelsBridge.md).** The core package (messages, bytes, inputs and outputs, notes with MPE); the bridge; local ports; five scenes | **Proposed on 2026-12-17, not started.** The owner asked for documents only. It waits for the defaults of its §2.2 and for the owner's word to start |
| 2 | **Phase 2: MIDI 2.0.** No plan. The two-word channel voice messages read and written; a note's values at full resolution; per-note controllers and per-note pitch on the note; the encoder writing MIDI 2.0 when its output takes it | After Phase 1. It needs something that delivers MIDI 2.0: the Link hub (its Phase 5), or a local port through an interface that speaks it, which RtMidi does not **[memory]** |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **The synthesizer played by notes of this section** | A consumer that takes messages on the receiving thread, not once per frame, and gives them to the sound engine. The interface is defined in Phase 1 and nothing uses it. A dependency between areas, for the owner to decide | Design §4 |
| **MIDI clock as musical time in Unity** | A follower that reads clock, start, stop and song position from an input. The Link hub does this for its own ports; a scene with a local port and no hub has nothing | Design §11 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Notes held by the sustain pedal | If consumers turn out to need it from the decoder | P1 D7 |
| A bridge to Control Signals | A controller as a signal, the count of held notes, an event at each note | |
| Local ports on a phone or a headset | RtMidi's reach on Android is not known **[memory]**; the Link hub is the other way in there | Design §7 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| MIDI files as an input | A file played against a clock gives timed messages like any input. 1.x played them on the Timeline | Design §10 |
| Recording an input to a file | The reverse | |
| Another library for local ports | One that speaks MIDI 2.0, or the system's own interface on each platform | §3 item 2 |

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
  depending on Sound ([Design](Design.md) §9.2).

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change.

- **Control Channels: its Phase 4.** That section plans, in its
  [Backlog](../ControlChannels/Backlog.md) §3, a package
  `com.sonosthesia.channels.midi` over RtMidi with the `note` schema
  and note and MPE sources and outputs. As planned here, the schema,
  the note source and the note output are in
  `com.sonosthesia.midi.channels`, and local ports in
  `com.sonosthesia.midi.rtmidi`. Phase 4 would then build on them: the
  arpeggio, the instrument mappings, the account of 1.x. Its documents
  still describe the earlier plan and were not edited from here.
- **Control Channels: the `note` schema's fields** are taken from that
  backlog's words (pitch as a note number with a fraction, values from
  0 to 1, bend in semitones; the same key twice is two streams; a
  note-off ends the oldest; an MPE output holds 15 streams), with the
  MIDI channel added. The two sections must agree on them before the
  bridge is built.
- **Sound.** `com.sonosthesia.sound.midi` reads a local port for the
  synthesizer with its own reading of messages. The owner's decision
  allows existing packages to be enhanced: it could read its port
  through `com.sonosthesia.midi` once that exists. Two packages
  opening the same port may also conflict on Windows (P1 S2). Both are
  for the owner of Sound to decide.
- **Link.** Its Unity client depends on `com.sonosthesia.midi` and
  waits for this section's M2
  ([Link Phase 1](../Link/Phase1-HubAndUnityClient.md)).
