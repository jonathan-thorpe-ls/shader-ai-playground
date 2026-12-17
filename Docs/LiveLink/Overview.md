# Live Link

Live Link connects digital audio workstations to game engines in real
time: notes, musical time, the state of a session and, later, sound
analysis travel from the workstation to a running scene, and notes and
commands travel back. Everything passes through one application, the
hub.

**Nothing is built.** The section was started on 2026-12-17 from the
owner's brief ([Done/Ideas.md](Done/Ideas.md)). The owner answered
eight questions that day (§7); these documents are stubs written from
the brief and those answers. [Phase 1](Phase1-HubAndUnityClient.md) is
proposed and not started: it builds the hub, a mock of Ableton Live and
the Unity packages. Ableton Live and Max for Live are not available
yet, so nothing in Phase 1 needs them.

Sonosthesia 1.x explored some of these ideas. This section is not a
port of it: the owner said on 2026-12-17 that 1.x is a source of ideas
and not a constraint.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The proposed architecture and the reasons for the decisions taken so far. All of it is **Not built** |
| [Demos](Demos.md) | The demo scenes. None exists yet |
| [Backlog](Backlog.md) | The phases proposed, candidate work, and what the owner has still to confirm |
| [Phase 1](Phase1-HubAndUnityClient.md) | The plan proposed for the first phase |
| [Done](Done/) | The owner's brief. A log, not a description of the current state |

Neighbouring sections:
[Control Channels](../ControlChannels/Overview.md) owns streams that
come and go; a bridge package gives it the notes that arrive from the
hub and sends the notes it makes.
[Control Signals](../ControlSignals/Overview.md) owns static signals
and their graph; a bridge to it (musical time, analysis) is later work.
[Sound](../Sound/Overview.md) owns synthesis inside Unity and has MIDI
input of its own from a local port; this section carries MIDI over a
network and does not replace that.

## 1. Purpose

A performance that joins music software and an immersive scene needs
the two to share what they know, with a delay small enough to play
through. MIDI alone carries notes and controllers between two programs
on one machine. It does not cross a network without set-up, it does not
say where the bar is or that the tempo will change in two bars, and it
says nothing of the tracks, clips and devices of the session.

Live Link carries all of that over one connection that a scene finds by
itself on the local network. Delay and its variation are measured in
every part, from the first milestone.

## 2. What the section explores

### 2.1 One hub between everything

The hub runs beside the workstation. Workstations and their patches
reach it on one side, scenes on the other, and the two sides never talk
to each other directly. The hub shows what is connected and what is
passing, and the user switches each flow on and off there.

### 2.2 MIDI across the network as the baseline

Any workstation can send and receive MIDI. The hub opens MIDI ports and
carries their messages to and from the scenes in a compact binary form,
with the time each message was captured. MPE is included from the
start; the form chosen leaves room for MIDI 2.0.

### 2.3 Feeds

Everything the hub carries is a named **feed** of one of three kinds:
events (MIDI), musical time, and state. A scene asks for the feeds it
wants and gets nothing else.

### 2.4 Musical time that looks ahead

Tempo, bar, beat and time signature arrive as a description a scene can
extrapolate from, not as a stream of ticks, and a change that the
workstation knows of in advance is announced before it happens. A scene
can then prepare for the next bar instead of reacting to it.

### 2.5 The session as state

The tracks, clips, devices and parameters of a session are published as
a tree: a snapshot when a scene subscribes, then only what changed. A
scene asks for the part it needs.

### 2.6 A mock of Live

The patches for Ableton Live come in a later phase. Until then a mock
publishes a scripted session and its musical time to the hub in the way
the patches will, so the hub and the Unity side are built and tested
against something that behaves like Live.

### 2.7 Found, not configured

The hub advertises itself on the local network. A scene lists the hubs
it sees and connects to one; a typed address always works too.

### 2.8 Unity packages that stand alone

The Unity client depends on no other Sonosthesia package. Bridges give
its feeds to the other sections: first to Control Channels, where a
note is a stream.

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph daw["Workstation machine"]
        M["MIDI ports:<br/>instruments, any workstation"]
        L["Ableton Live:<br/>Max for Live patches<br/>(later phase)"]
        K["Mock of Live<br/>(Phase 1)"]
        H["Hub:<br/>feeds, routing, switches,<br/>monitor, discovery"]
        M <--> H
        L <-.-> H
        K <--> H
    end
    subgraph scene["Client: Unity Editor or build"]
        C["Live Link client:<br/>MIDI, MPE notes,<br/>musical time, state"]
        B["Bridge<br/>(optional)"]
        CC["Control Channels:<br/>a note is a stream"]
        C --> B --> CC
        CC --> B --> C
    end
    H <-- "local network" --> C
```

## 4. Where it stands

| Phase | Builds | Needs | State |
| --- | --- | --- | --- |
| [1: Hub, mock and Unity client](Phase1-HubAndUnityClient.md) | The hub with MIDI ports, the wire format, discovery and its monitor; a mock of Live; the Unity client with MPE notes, musical time and state; the bridge to Control Channels; demo scenes and latency on record | No workstation | Proposed, not started |
| 2: Ableton Live | The Max for Live patches: the session's state, musical time with lookahead, commands from scenes. They replace the mock | Live and Max for Live | No plan |
| 3: Sound analysis | Per-track analysis in Live published as feeds; a bridge to Control Signals for reactive visuals | Phase 2 | No plan |
| 4: A session in space | An immersive, interactive view of the session that sends commands as a hardware controller would | Phase 2 | No plan |
| 5: Wider protocols | MIDI 2.0, OSC, a UDP lane if measurements call for one | Phase 1 | No plan |
| Later | Clients for Unreal and Godot, aligned on the Unity packages | | No plan |

The cut into phases after the first is the planner's and not confirmed
([Backlog](Backlog.md) §2).

## 5. Vision and direction

- **Instruments in a scene that play synths in the workstation**, with
  the expression MPE allows and, later, MIDI 2.0.
- **The session made visible and touchable**: its tracks, clips and
  devices around the performer, and gestures that launch, stop and
  shape them.
- **Visuals that know the music**: where the bar is, what is about to
  change, what each track sounds like now.
- **Low delay, measured.** Each phase records the delay and the
  variation of what it adds.
- **One protocol for every engine.** The wire format is specified
  apart from any implementation, with fixture files, so that a client
  for another engine is written from the specification.

## 6. Scope

In scope: the hub application; the wire format and its fixtures; the
mock of Live; the Max for Live patches; the Unity client packages and
their bridges to other sections; demo scenes; measurements of delay.

Out of scope: synthesis (Sound); what a scene does with a note once it
is a stream (Control Channels) or a signal (Control Signals); offline
analysis of audio files (the audio pipeline repository and XAS files);
MIDI from a port on the scene's own machine (Sound and, later, Control
Channels have that); connections across the internet.

## 7. Rules the owner has set

Decided on 2026-12-17 ([Design](Design.md) §14 has the reasons):

- Workstations never talk to client applications directly, only
  through the hub.
- Performance and low delay come first everywhere.
- MIDI and MPE first; MIDI 2.0 in a later phase.
- 1.x is a source of ideas, not a constraint.
- Code that is not Unity's lives under `Link/` at the root of the
  repository: the hub in `Link/Hub`, the Max for Live patches and the
  mock in `Link/Live`.
- The hub is a Rust core with a Tauri user interface.
- The hub and its clients talk over WebSocket first, behind a transport
  interface, and the delay is measured. Another transport is added if
  the numbers call for it.
- The wire format is the section's own binary specification. MIDI
  travels as Universal MIDI Packet words. The specification is a
  chapter of [Design](Design.md).
- Clients find the hub through DNS-SD, and can be given an address.
- The Unity packages are named `com.sonosthesia.livelink` and
  `com.sonosthesia.livelink.*`.
- Phase 1 has the hub and the Unity side only, with musical time,
  state feeds exercised by a mock of Live, MPE note decoding, and a
  bridge to Control Channels. No OSC yet.
