# MIDI

MIDI handles MIDI inside Unity wherever it comes from: the messages,
MPE, notes that begin, change and end, and later MIDI 2.0. A bridge
turns its notes into the streams of Control Channels and back.

The section was started on 2026-12-17, when the owner decided that
MIDI, MPE and MIDI 2.0 are handled in packages made for that, and then
that MIDI is a section of its own. **Phase 1 was built and finished the
same day**, at the owner's request: the core package, the bridge to
Control Channels, local ports and five scenes. Its plan and log are in
[Done/Phase1-NotesAndChannelsBridge.md](Done/Phase1-NotesAndChannelsBridge.md).
No phase is in progress. The defaults Phase 1 was built on are not yet
confirmed ([Backlog](Backlog.md) §2).

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The packages as built, their measurements, and the reasons for the decisions |
| [Demos](Demos.md) | The five demo scenes: how to build and run them, what each shows |
| [Backlog](Backlog.md) | Candidate work, the owner's checks, and what the owner has still to confirm |
| [Done/](Done/) | The plan and log of Phase 1 |

The section has no brief of its own.

Neighbouring sections:
[Link](../Link/Overview.md) brings MIDI from a workstation over the
network; its Unity client gives each MIDI feed of the hub as an input
or an output of this section.
[Control Channels](../ControlChannels/Overview.md) owns streams; this
section's bridge makes a stream of each note. That section had planned
the same for its own Phase 4.
[Sound](../Sound/Overview.md) has MIDI input of its own for the
synthesizer, from local ports; it is not changed by this section, and
on Windows the two cannot open the same port at once.

## 1. Purpose

MIDI reaches a scene in several ways: from a workstation through the
Link hub, from a keyboard plugged into the machine, from a file, from
code. What a scene wants is the same in every case: notes, each with
its pitch and its expression for as long as it lasts, and the means to
send notes back.

Without a place of its own, each way in would carry its own reading of
the messages and its own idea of a note. This section is that place.
It knows nothing of where a message came from or where a note goes.

## 2. What the section explores

### 2.1 One form for every message

A message is held as Universal MIDI Packet words, the form the MIDI
2.0 specifications give to every MIDI message. MIDI 1.0 and MPE fit in
it today; MIDI 2.0 messages fit later with no second type. It is also
the form the Link hub sends.

### 2.2 Inputs and outputs as small interfaces

Something that gives timed messages is an input; something that takes
them is an output. A feed of the Link hub, a local port and a test
script are all inputs and outputs, and nothing downstream can tell
them apart.

### 2.3 Notes

A decoder turns messages into notes: each begins, changes while it is
held (bend, pressure, slide) and ends. With MPE each note has its own
expression. An encoder does the reverse and gives each note a channel
of its own.

### 2.4 Notes as streams

A bridge package writes each note to a channel of Control Channels as
a stream, and sends each stream of a channel as a note. Everything
that Control Channels can do with a touch it can then do with a note,
and a touch can play a synth.

### 2.5 Local ports

A package gives the MIDI ports of the scene's own machine as inputs
and outputs, so that the section works with no hub.

### 2.6 MIDI 2.0

Higher resolution, per-note controllers and per-note pitch, on the
same note. Later, and on both sides of the Link hub.

## 3. How the parts fit

```mermaid
flowchart LR
    LK["Link client:<br/>MIDI feeds of the hub"]
    PT["Local ports"]
    SC["Scripts and tests"]
    subgraph midi["com.sonosthesia.midi"]
        IO["Inputs and outputs:<br/>timed messages"]
        N["Notes:<br/>decoder and encoder,<br/>plain and MPE"]
        IO <--> N
    end
    B["Bridge:<br/>com.sonosthesia.midi.channels"]
    CC["Control Channels:<br/>a note is a stream"]
    LK <--> IO
    PT <--> IO
    SC <--> IO
    N <--> B
    B <--> CC
```

## 4. Where it stands

| Phase | Builds | State |
| --- | --- | --- |
| [1: Notes, and the bridge to Control Channels](Done/Phase1-NotesAndChannelsBridge.md) | The MIDI package (messages, inputs and outputs, notes with MPE); the bridge to Control Channels; local ports; five demo scenes | Finished on 2026-12-17. A keyboard and a synth on real ports are still the owner's to try ([Backlog](Backlog.md) §1) |
| 2: MIDI 2.0 | MIDI 2.0 messages read and written, per-note expression at full resolution, with the Link hub carrying them | No plan |

Link's first phase needed the messages and the two interfaces of this
section's Phase 1 before its Unity client could be built; they exist
now, with a note for the agent who builds that client
([Phase 1](Done/Phase1-NotesAndChannelsBridge.md) §9.3).

The cut into phases is the planner's and not confirmed
([Backlog](Backlog.md) §2).

## 5. Vision and direction

- **One note, whatever its source.** A scene is built once and plays
  from a workstation, a keyboard or a file.
- **Expression kept whole**: MPE now, MIDI 2.0 later, with nothing
  rounded away between the instrument and the scene.
- **Instruments made in a scene** that play any synth, through a local
  port or through the hub.
- **A leaf that others build on.** The MIDI package depends on
  nothing, so Link, Control Channels and Sound can each use it without
  meeting each other.

## 6. Scope

In scope: MIDI messages and their conversion; inputs and outputs;
notes, MPE and later MIDI 2.0; the bridge to Control Channels; local
ports in Unity; demo scenes.

Out of scope: carrying MIDI over a network, the hub and its ports
(Link); what a stream does once it exists, the arpeggio and the
instrument mappings (Control Channels); synthesis and the
synthesizer's own MIDI input (Sound); musical time and tempo sync
(Link); MIDI files and the Timeline, which have no plan.

## 7. Rules the owner has set

Decided on 2026-12-17 ([Design](Design.md) §10.1 has the reasons):

- MIDI, MPE and MIDI 2.0 are handled in Sonosthesia packages made or
  enhanced for that, not inside the Link client.
- A bridge takes them to Control Channels.
- MIDI is a section of its own in `Docs/`.
- MIDI and MPE first; MIDI 2.0 in a later phase.
- Phase 1 was built when the owner asked for it. A later phase starts
  when the owner says so.
