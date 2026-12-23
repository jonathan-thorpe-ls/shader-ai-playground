# Link

Link connects digital audio workstations to game engines in real time:
notes, musical time, the state of a session and, later, sound analysis
travel from the workstation to a running scene, and notes and commands
travel back. Everything passes through one application, the hub.

**[Phase 1](Done/Phase1-HubAndUnityClient.md) is built** (2026-12-17
to 2026-12-18): the protocol specified with its fixtures; the hub, with
a window and without; a mock of Ableton Live that publishes a session
and its musical time and takes commands; the Unity package, which reads
and sends MIDI, follows musical time, mirrors a session and sends it
commands; and seven demo scenes. Nothing in it needs Ableton Live or
Max for Live, which were not available then.
**[Phase 2](Done/Phase2-AbletonLive.md) (Live itself) is built**
(2026-12-18 to 2026-12-19, on a Mac with Live 11). It began as an
investigation: several ways of reaching Live were built small and
measured, and the owner chose the source from the comparison
([Design](Design.md) §19): **one Max for Live device**, which reaches
the hub through a Live bridge inside it. A large set's whole tree
proved too costly for a device ([Design](Design.md) §20.4), so the
owner added **a Remote Script beside it**: the script mirrors the
session at a small part of the cost, and the device carries out
commands and gives the music's time ([Design](Design.md) §21). Either
works alone. Scenes now show a set open in Live, follow its time and
the notes of its clips, and launch its clips; at 64 samples a change in
Live reaches a scene's client in about a millisecond ([Design](Design.md)
§23). The section was started on 2026-12-17 from the owner's brief
([Done/Ideas.md](Done/Ideas.md)), and the owner answered the planner's
questions (§7).
**[Phase 3](Done/Phase3-ChannelsAndRouting.md) finished** on
2026-12-19, built at the owner's request: **control channels** shared
between the hub and its clients, each readable, writable or both and
sent only as the hub asks; **routes** in the hub that map one channel
into another, between clients or back to the same one, kept in hub
sessions; **notes from contacts**: touches, collisions and pointers
that carry the pitch of what they touch, played by the hub as MIDI or
MPE on a port of its machine; the hub and its peers **shown in a
scene**; and the hub's window in tabs ([Design](Design.md) §24). The
hub's part of a contact to its note is a tenth of a millisecond; a
scene's frame is the delay ([Design](Design.md) §24.10). The notes
have not yet been heard through an instrument: that is the owner's
check ([Backlog](Backlog.md) §1).
**[Phase 4](Done/Phase4-MappingGraphs.md), mapping graphs, was
built and finished** on 2026-12-22 and 23: a route's mapping drawn as a graph of
nodes, edited in the hub's window and in Unity, with envelopes and
filters, and schemas that declare the ranges of their values. The hub
works graphs, and its window draws and edits them, with live values
and templates; the owner passed its first checkpoint. In Unity, a
scene's channels declare their ranges and a package of its own works
graphs as the hub does, held to the same fixtures. A scene runs a
graph with no hub, Graph Toolkit draws and edits it, and one file goes
between Unity and the hub. Four scenes show envelopes that outlive a
strike, the tracked envelope of 1.x on a touch, curves and declared
ranges, and one graph worked in the scene and in the hub side by side.
The owner passed the second checkpoint, and the costs are measured:
a graph in a scene costs about what a *Map* operation does.
**[Phase 5](Done/Phase5-EaseOfUse.md), ease of use, was built and
finished on 2026-12-23**: a window in the Unity Editor shows a scene's
channels with their live streams, the hub, its peers and routes, and
what is wrong, and makes a channel, a share, a map and a test stream
with no script; a mapping works before any range is declared; a route's
graph is taken into Unity with one press, and sent back with another
when the hub's user allows it. The first tutorial was rewritten on it.
The owner passed its two checkpoints. No phase is in progress.

Sonosthesia 1.x explored some of these ideas. This section is not a
port of it: the owner said that 1.x is a source of ideas and not a
constraint.

The section was first named Live Link and renamed the same day. "Link"
here is never Ableton Link, the tempo protocol, which these documents
always call by its full name.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The architecture and the reasons for the decisions taken so far. What is not built yet is marked **Not built** |
| [The protocol](../../Link/Specs/Protocol.md) | What a hub and its peers send each other, version 0.4, with its fixtures. It is in `Link/Specs`, beside the code, with [Channels.md](../../Link/Specs/Channels.md) for what channels carry and what the hub does with them, and [Graphs.md](../../Link/Specs/Graphs.md) for mapping graphs |
| [Demos](Demos.md) | The demo scenes built so far, and how to start the hub they connect to |
| [Backlog](Backlog.md) | The phases proposed, candidate work, and what the owner has still to confirm |
| [Tutorials](Tutorials/) | How to use the tools from scratch, step by step, and what each tutorial found about their ease of use. The first: [channels, the hub and mappings](Tutorials/ChannelsAndMappings.md) |
| [Done](Done/) | The owner's brief, and the plans and logs of Phases 1 to 5. A log, not a description of the current state |

Neighbouring sections:
[MIDI](../MIDI/Overview.md) owns MIDI inside Unity: messages, MPE,
notes, and the bridge that makes a stream of each note. The Link client
is built on its core package and hands it the MIDI of the hub.
[Control Channels](../ControlChannels/Overview.md) owns streams that
come and go; notes from the hub reach it through the MIDI section's
bridge, and no package of Link knows it.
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

Link carries all of that over one connection that a scene finds by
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

### 2.5 The session as state, and commands back

The tracks, clips, devices and parameters of a session are published as
a tree: a snapshot when a scene subscribes, then only what changed. A
scene asks for the part it needs, and can send a command to a part of
the tree: launch this clip, set this parameter.

### 2.6 A mock of Live

The patches for Ableton Live come in a later phase. Until then a mock,
a development tool, publishes a scripted session and its musical time
to the hub in the way the patches will, and takes commands. The hub and
the Unity side are built and tested against something that behaves
like Live.

### 2.7 Found, not configured

The hub advertises itself on the local network. A scene lists the hubs
it sees and connects to one; a typed address always works too.

### 2.8 MIDI handled elsewhere, once

What a scene does with MIDI (the messages, MPE, notes, and later
MIDI 2.0) is the [MIDI](../MIDI/Overview.md) section's, whatever
carried it. The Link client only delivers: a MIDI feed of the hub is,
in a scene, an input or an output of that section. Its bridge then
turns the notes into the streams of Control Channels and back.

### 2.9 A protocol written down

What a hub and its peers send each other is specified in a document
beside the code, [`Link/Specs`](../../Link/Specs/Protocol.md), with
files of bytes that every implementation is tested against.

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
        C["Link client:<br/>connection, feeds,<br/>musical time, state, commands"]
        MI["MIDI section:<br/>messages, MPE, notes"]
        B["MIDI section's bridge<br/>(optional)"]
        CC["Control Channels:<br/>a note is a stream"]
        C <--> MI
        MI <--> B
        B <--> CC
    end
    H <-- "local network" --> C
```

## 4. Where it stands

| Phase | Builds | Needs | State |
| --- | --- | --- | --- |
| [1: Hub, mock and Unity client](Done/Phase1-HubAndUnityClient.md) | The protocol specified; the hub with MIDI ports, discovery and its monitor; a mock of Live that takes commands; the Unity client with MIDI feeds, musical time, state and commands; demo scenes and latency on record | No workstation. The core package of the [MIDI](../MIDI/Overview.md) section for its Unity client | **Finished** on 2026-12-18 |
| [2: Ableton Live](Done/Phase2-AbletonLive.md) | An investigation. The hub and the Unity client on the Mac. How an agent writes for Live and works with it. Several ways of publishing a session and taking commands, built small and measured against each other: Max for Live with scripts, with a compiled external, a MIDI Remote Script, existing tools. Then the chosen one built: the session's state, musical time with lookahead, musical data, commands carried out in Live. The mock is corrected against Live | Live and Max for Live (Live 11.3.22 is on the Mac, with Unity 6000.7.0f1); the Rust toolchain installed there | **Finished** on 2026-12-19. The source is a device with a Remote Script beside it |
| [3: Channels and routing](Done/Phase3-ChannelsAndRouting.md) | Control channels shared between clients and the hub, each readable, writable or both, and sent only as the hub demands; what each peer says of itself; the hub's window in tabs, with every peer's channels; routes that map streams between channels of different schemas, between clients or back to the same one, kept in hub sessions that are saved and loaded; touches, collisions and pointers mapped to notes, with the pitch of their target, and played as MIDI or MPE on a port the user chooses; the hub and its peers shown in a scene, made to serve in XR | Phase 1. A bridge package between the Link client and [Control Channels](../ControlChannels/Overview.md). Contact schemas that carry a pitch, whose writer is for the owner to decide | **Finished** on 2026-12-19. The owner passed checkpoint 1 and asked for the phase to be completed without stopping at checkpoint 2; the notes are not yet heard through an instrument. The bridge's operation writes the pitch (the owner did not choose a writer) |
| [4: Mapping graphs](Done/Phase4-MappingGraphs.md) | A route's mapping as a graph of nodes with typed ports, in the style of Graph Toolkit: input, output and processing nodes; arithmetic, remap, curves, filters, envelopes and the tracked envelope of 1.x; streams that outlive their source while an envelope releases; ranges declared by schemas; an editor in the hub's window and one in Unity on Graph Toolkit, with one file between them; a component that runs a graph in a scene | Phase 3. A new Unity package on the channels core. Ranges on the schemas of [Control Channels](../ControlChannels/Overview.md), whose writer is for the owner to decide | **Finished** on 2026-12-23. The owner passed both checkpoints and asked for no change. Ranges are declared by a table of Link's in Unity (O2's default); its defaults are unconfirmed |
| [5: Ease of use](Done/Phase5-EaseOfUse.md) | The friction the first [tutorial](Tutorials/ChannelsAndMappings.md) found, taken away: a first mapping that works with no range declared; a window in the Unity Editor that shows the scene's channels and their live streams, the hub it connects to, its peers and its routes, with the actions that make a channel, a share and a map, and the graphs and tools one click away; a route's graph taken from the hub into Unity and sent back; the hub's small defaults; the tutorial rewritten and done again | Phases 3 and 4 | **Finished** on 2026-12-23. The owner passed both checkpoints and allowed a tool to send a graph to the hub (O2). Its other defaults are unconfirmed |
| 6: Sound analysis | Per-track analysis in Live published as feeds; a bridge to Control Signals for reactive visuals | Phase 2 | No plan |
| 7: A session in space | An immersive, interactive view of the session that sends commands as a hardware controller would | Phase 2 | No plan |
| 8: Wider protocols | MIDI 2.0, OSC, a UDP lane if measurements call for one | Phase 1 | No plan |
| Later | Clients for Unreal and Godot, aligned on the Unity packages | | No plan |

The cut into phases after the first is the planner's and not confirmed
([Backlog](Backlog.md) §2). Phase 3 was asked for by the owner, who
gave it that number on 2026-12-19, and asked for mapping graphs as
Phase 4 on 2026-12-22, and for ease of use as Phase 5 on 2026-12-23.
Phases 6 to 8 were proposed as 3 to 5 at first, were 4 to 6 and then
5 to 7 between those days; the documents in
[Done](Done/) keep the numbers of their day.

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

In scope: the hub application; the protocol specification and its
fixtures; the mock of Live; the Max for Live patches; the Unity client
package; bridges from its musical time and state to other sections;
demo scenes; measurements of delay.

Out of scope: MIDI inside Unity, from messages to notes and their
bridge to Control Channels (MIDI); synthesis (Sound); what a scene
does with a note once it is a stream (Control Channels) or a signal
(Control Signals); offline
analysis of audio files (the audio pipeline repository and XAS files);
connections across the internet.

## 7. Rules the owner has set

Decided on 2026-12-17 ([Design](Design.md) §15 has the reasons):

- Workstations never talk to client applications directly, only
  through the hub.
- Performance and low delay come first everywhere.
- MIDI and MPE first; MIDI 2.0 in a later phase.
- 1.x is a source of ideas, not a constraint.
- The section is named Link, and its Unity client
  `com.sonosthesia.link`.
- Code that is not Unity's lives under `Link/` at the root of the
  repository: the hub in `Link/Hub`, the Max for Live patches and the
  mock in `Link/Live`.
- The hub is a Rust core with a Tauri user interface. It is built on
  Windows for now; a Mac will be tested soon.
- The mock is a development tool, written in whatever is easiest.
- The hub and its clients talk over WebSocket first, behind a transport
  interface, and the delay is measured. Another transport is added if
  the numbers call for it.
- The wire format is the section's own binary specification. MIDI
  travels as Universal MIDI Packet words. The specification is in
  `Link/Specs`.
- Clients find the hub through DNS-SD, and can be given an address.
- Anything on the local network may connect to the hub, with no
  approval, for now.
- MIDI, MPE and MIDI 2.0 are handled in Sonosthesia packages made or
  enhanced for that, and a bridge takes them to Control Channels. MIDI
  is a section of its own.
- Phase 1 has the hub and the Unity side only, with musical time,
  state feeds exercised by a mock of Live, commands to the mock, MPE
  note decoding, and the bridge to Control Channels. No OSC yet. The
  last two are now built by the MIDI section.
- Documents only until the owner says otherwise. The owner asked for
  Phase 1 to be built later the same day; a later phase waits for the
  owner's word too.

Said on 2026-12-18, with the request for the plan of Phase 2: the
development machine is now a Mac, Ableton Live is available on it, the
Rust toolchain needs to be installed there, and the phase must first
check how an agent can write Max for Live patches and interact with
Live. And after reading the plan: the phase is an investigation, in
which trying and comparing different approaches is encouraged and
spikes and performance tests inform the choice; an agent may open and
close Live; AbletonOSC and ableton-mcp may be installed; compiled Max
externals are worth investigating; Unity 6000.7 is installed.
