# Link - Design

The architecture of Link, and the reasons for the decisions taken so
far.

**Phase 1 built** (2026-12-17 to 2026-12-18; its plan and log are
[Done/Phase1-HubAndUnityClient.md](Done/Phase1-HubAndUnityClient.md)):
the specification and its fixtures, the hub (§3) with its application,
the mock of Live (§10), the Unity client (§13) and seven scenes exist
and are tested, and the delays are measured (§7.1).

**Phase 2 built** (2026-12-18 to 2026-12-19; its plan and log are
[Done/Phase2-AbletonLive.md](Done/Phase2-AbletonLive.md)): the
investigations of sources in Live (§18), the comparison and the
owner's choice (§19), the device and the hub's Live bridge (§20), the
Remote Script beside it (§21), a clip's notes (§22) and the delays
through Live (§23). **Phase 3 built** (2026-12-19; its plan and log
are [Done/Phase3-ChannelsAndRouting.md](Done/Phase3-ChannelsAndRouting.md)):
control channels as a fourth kind of feed, sent as the hub demands;
a peer's kind and description; routes, mappings and hub sessions in
the hub; hub channels and note outputs that play contacts as notes;
the hub's own state feed, shown in a scene; the window in tabs; and
what all of it costs (§24). What comes after is not built: a chapter
or paragraph that describes something not built says so with
**Not built**. **Phase 4, mapping graphs, was built and finished on 2026-12-23**
([plan and log](Done/Phase4-MappingGraphs.md)): a route's mapping as
a graph of nodes, worked by the hub and by a scene, edited in the
hub's window and in Graph Toolkit, with ranges declared by schemas
(§25).
**Phase
numbers:** the owner gave Phase 3 its number on 2026-12-19 and asked
for mapping graphs as Phase 4 on 2026-12-22. Sound analysis, a
session in space and wider protocols, proposed as phases 3 to 5 at
first and numbered 4 to 6 between those two days, were 5 to 7 until
the owner asked for ease of use as Phase 5 on 2026-12-23
(built and finished the same day: [plan and
log](Done/Phase5-EaseOfUse.md), §26), and are 6 to 8 on this page; the documents in [Done](Done/) keep the earlier numbers. The owner's decisions are in §15.1; the planner's
defaults, accepted by the owner when the phase started, in
[Phase 1](Done/Phase1-HubAndUnityClient.md) §2.2; what the work changed, in
§15.3.

What is sent between a hub and its peers, byte by byte, is not on this
page: it is in the protocol specification,
[`Link/Specs/Protocol.md`](../../Link/Specs/Protocol.md). This page
explains the architecture and the reasons.

Facts marked **[memory]** were written from the planner's memory and
not checked against a source. The spikes of Phase 1 checked some of
them (§3.4, §11, §13.3); the others still carry the mark.

## Contents

1. [Vocabulary](#1-vocabulary)
2. [The parts and where their code lives](#2-the-parts-and-where-their-code-lives)
3. [The hub](#3-the-hub)
4. [Feeds](#4-feeds)
5. [The wire format](#5-the-wire-format)
6. [MIDI on the wire](#6-midi-on-the-wire)
7. [Clocks and delay](#7-clocks-and-delay)
8. [Musical time](#8-musical-time)
9. [State feeds and commands](#9-state-feeds-and-commands)
10. [The mock of Live](#10-the-mock-of-live)
11. [Discovery](#11-discovery)
12. [MIDI in Unity](#12-midi-in-unity)
13. [The Unity client](#13-the-unity-client)
14. [Notes as streams](#14-notes-as-streams)
15. [Decisions and their reasons](#15-decisions-and-their-reasons)
16. [What 1.x showed](#16-what-1x-showed)
17. [Open questions](#17-open-questions)
18. [Sources in Live: what the investigations found](#18-sources-in-live-what-the-investigations-found)
19. [Sources in Live: the comparison](#19-sources-in-live-the-comparison)
20. [The source in Live: the device and the bridge](#20-the-source-in-live-the-device-and-the-bridge)
21. [The Remote Script beside the device](#21-the-remote-script-beside-the-device)
22. [A clip's notes (M13)](#22-a-clips-notes-m13)
23. [The delays through Live (M15)](#23-the-delays-through-live-m15)
24. [Control channels through the hub (Phase 3)](#24-control-channels-through-the-hub-phase-3)
25. [Mapping graphs (Phase 4)](#25-mapping-graphs-phase-4)
26. [Ease of use (Phase 5)](#26-ease-of-use-phase-5)

## 1. Vocabulary

Some words of the brief are already taken, in this repository or among
musicians, so this section fixes what each means here.

| Word | Meaning here | Not to be confused with |
| --- | --- | --- |
| **Link** | This section and what it builds | Ableton Link, the tempo protocol, always written with both words |
| **Hub** | The application that everything connects to | The hub component of Control Channels, which declares the channels of a scene. Where both appear, this page says "channel hub" for that one |
| **Port** | Something on the hub's machine that the hub opens: a MIDI input or output | |
| **Feed** | A named flow of messages of one kind that the hub carries. The brief calls it a communication channel | A MIDI channel (1 to 16), and a channel of Control Channels |
| **Source** | An application that publishes a workstation's data to the hub: a Max for Live patch, the mock | A source of Control Channels, which writes streams |
| **Client** | An application that uses the hub's feeds: the Unity Editor, a build, later other engines | |
| **Peer** | A source or a client: anything connected to the hub | |

"Feed" is the planner's word and is not confirmed
([Backlog](Backlog.md) §2).

## 2. The parts and where their code lives

```mermaid
flowchart TB
    subgraph link["Link/ (not Unity)"]
        SP["Link/Specs<br/>the protocol specification<br/>and its fixtures"]
        HC["Link/Hub<br/>protocol crate, hub core,<br/>headless binary,<br/>Tauri application"]
        LM["Link/Live/Mock<br/>the mock of Live"]
        LP["Link/Live/Session<br/>the Max for Live device"]
        LS["Link/Live/Script<br/>the Remote Script"]
        LM --> HC
    end
    subgraph unity["Unity/Packages"]
        UC["com.sonosthesia.link<br/>client: protocol, transport,<br/>discovery, feeds, commands"]
        MI["com.sonosthesia.midi<br/>(MIDI section)"]
        UC --> MI
        LC["com.sonosthesia.link.channels<br/>(Phase 3: channels shared)"]
        CC["com.sonosthesia.channels<br/>(Control Channels)"]
        LC --> UC
        LC --> CC
    end
    SP -. "implemented by" .- HC
    SP -. "implemented by" .- UC
```

| Part | Where | Language | Phase |
| --- | --- | --- | --- |
| Protocol specification | [`Link/Specs/Protocol.md`](../../Link/Specs/Protocol.md) | A document | 1 |
| Fixtures | `Link/Specs/Fixtures` | Data files: `.hex` and `.json` | 1 |
| Hub | `Link/Hub` | Rust; TypeScript for the window | 1 |
| Mock of Live | `Link/Live/Mock` | Rust (§10) | 1 |
| Max for Live device | `Link/Live/Session` | Max, generated by Python, with `js` | 2 |
| Remote Script | `Link/Live/Script` | Python 3.7, as Live 11's | 2 |
| Live specification | [`Link/Specs/LiveSession.md`](../../Link/Specs/LiveSession.md), fixtures in `Link/Specs/Fixtures/session` | A document; `.json` | 2 |
| Channels specification | [`Link/Specs/Channels.md`](../../Link/Specs/Channels.md), fixtures in `Link/Specs/Fixtures/{channels,mapping,hubsession}` | A document; `.hex`, `.json` | 3 |
| Channel engine | `Link/Hub/channels` (`link-channels`): schemas, the streams in flight, mappings, routes, hub sessions | Rust, no input or output | 3 |
| Probe | `Link/Hub/probe` (`link-probe`): a peer that shares scripted channels | Rust | 3 |
| Unity client | `Unity/Packages/com.sonosthesia.link`; since Phase 3 its assembly `Sonosthesia.Link.UI` shows the hub and its peers in a scene (§24.6) | C# | 1 |
| Channels bridge | `Unity/Packages/com.sonosthesia.link.channels`: shares control channels with the hub (§24.5) | C# | 3 |
| Demo scenes | `Unity/Assets/Scenes/Link` | | 1 |

The Unity client depends on one other Sonosthesia package:
`com.sonosthesia.midi`, the leaf package of the
[MIDI](../MIDI/Overview.md) section, for the message type and the
input and output interfaces (§12). It knows nothing of Control
Channels; notes reach that section through the MIDI section's bridge
(§14), and channels are shared with the hub through Link's own bridge,
`com.sonosthesia.link.channels`, which depends on it and on the
channels core (§24.5).

The protocol has two implementations in Phase 1: Rust (the hub and the
mock share one crate) and C# (the Unity client). Neither is generated
from the other. They are held together by the specification and by its
fixture files, which both decode and encode in their tests.

## 3. The hub

### 3.1 What it does

- Opens MIDI input and output ports and turns each into a feed.
- Accepts connections from peers, and carries each feed to the peers
  that subscribed to it.
- Keeps the last state of every state feed, so that a client that
  subscribes late gets a snapshot from the hub without the source
  being asked.
- Carries a command from a client to the source of a state feed, and
  the answer back (§9.2).
- Keeps one clock that every time stamp refers to (§7).
- Follows MIDI clock on a port the user chooses and publishes it as a
  musical time feed (§8).
- Advertises itself on the local network (§11).
- Shows the ports, the peers, the feeds, what is passing and the delay
  measured for each client, and lets the user switch each port and
  each feed on and off.

### 3.2 Structure

One Cargo workspace at `Link/` (`Link/Cargo.toml`), so that the mock
uses the hub's protocol crate:

| Crate | Where | Holds |
| --- | --- | --- |
| `link-protocol` | `Link/Hub/protocol` | Encoding and decoding of frames, UMP and MIDI 1.0 bytes, patterns, segments. No input or output, so it is tested against the fixtures alone |
| `link-hub-core` | `Link/Hub/core` | Ports (`PortBackend`: midir, or scripted for tests), feeds, the router, peer sessions, the state store, the MIDI clock follower, discovery, the WebSocket server, the settings, a test pattern, and `Peer`, a Rust peer for tests and the mock. A library with no user interface |
| `link-hub` | `Link/Hub/headless` | The core with a command line, for tests, for end-to-end runs with the Editor, and for running without a window |
| `link-hub-app` | `Link/Hub/app` (`src-tauri` for the Rust, `src` for the window) | The core with a window: Tauri 2 (2.13), and the window in TypeScript with Vite; no framework until Phase 3 (D4), Preact with `htm` since (§24.7) |
| `link-mock` | `Link/Live/Mock` | The mock of Live (§10): its engine, its runner, the binary `link-mock`, and the demo session and script in `sessions/` |

The user interface is not on the path of any message. The core gives it
summaries (`Hub::summary`: ports, feeds, peers with their delays, the
last messages and commands) and takes commands from it (open a port,
switch a feed, the test pattern). A slow or closed window cannot delay a
note.

**The application.** `link-hub-app` starts the core as the headless hub
does (the settings file, then `--local-only`, `--port`, `--name`,
`--test-pattern` for one run) and opens one window. A thread of its own
takes a summary at a fixed rate, 10 a second by default (2 to 30 from
the window), and sends it to the window as a Tauri event; the window's
controls call Tauri commands (switch a feed or its commands, open or
close a port, follow a port's MIDI clock, the test pattern, the rate,
the settings for the next start). The window never speaks the Link
protocol. It shows the hub (address, whether it is on the network and
announced), the peers with their four delays (§7), the feeds with
their switches, publisher, subscribers and counts, the ports, a
monitor of the last messages with a filter and a pause, and the
commands with their results and delays. Its view is pure functions of
a summary (`src/view.ts`), tested with Vitest against a summary the
real hub wrote; controls act on pointer down, because the tables are
replaced several times a second. Since Phase 3 that page is the *Hub*
tab of a window in tabs, made with Preact (§24.7). Closing the window stops the hub with
a goodbye to every peer. Spike S4 measured the cost of the summaries
(§3.3).

**Threads, not an async runtime.** The core uses plain threads: one
listening, two per peer (reading, writing), one per open output port,
one watching for ports that come and go. The WebSocket layer is its own
(the handshake with `sha1_smol` and `base64`, frames read and written
by hand), so that a frame meant for many peers is encoded once,
WebSocket header included, and the same bytes (`Arc<[u8]>`) are queued
to each. The planner had proposed `tokio` with `tokio-tungstenite`
(D3); the change is in §15.3. Crates used: `midir` 0.11 (MIDI ports),
`mdns-sd` 0.23 (DNS-SD), `crossbeam-channel` (bounded queues), `clap`
(command line), `serde`, `dirs`, `getrandom`; for the application,
`tauri` 2.13 (with `wry` 0.58 over WebView2 on Windows, and `tao`),
and in the window `@tauri-apps/api`, with TypeScript 7.1, Vite 8.4,
Vitest 5.1 and `@tauri-apps/cli` 2.13 to build and test it; since
Phase 3, Preact 11.3 and `htm` 3.1, with `preact-render-to-string` 6.8
and Playwright 1.66 to test it (§24.7).

A hub in debug serving two peers at about 10,000 messages a second
drops nothing; at 60,000 a second unpaced it dropped frames for a peer
that read them all. A MIDI port gives at most about 11,000 a second
([MIDI Design](../MIDI/Design.md)). A release hub, one message a
frame, carries 50,000 a second to a client on the same machine and
drops for it at 100,000 (§7.1, measured at M14 of Phase 1).

The hub keeps its settings (its name, its id, the ports to open) in
`<the system's configuration folder>/Sonosthesia/Link/hub.json`
(`%APPDATA%` on Windows), made at its first run.

The headless hub: `link-hub [--port N] [--name N] [--local-only]
[--no-discovery] [--inputs a,b|*|-] [--outputs …] [--clock-port P]
[--signature 4/4] [--test-pattern] [--list-ports] [--for SECONDS]
[--summary SECONDS] [--json]`, and on its standard input `s` (a
summary), `t` (the test pattern on or off), `q` (quit).

The hub is built and tested on Windows for now. Nothing is chosen that
prevents macOS: `cargo check --workspace --target aarch64-apple-darwin`
passes. Linking and running on a Mac are the owner's check.

### 3.3 The path of a MIDI message

```mermaid
sequenceDiagram
    participant D as MIDI driver thread
    participant R as Router
    participant S as Peer session
    participant U as Unity receive thread
    participant F as Unity frame
    D->>R: message, stamped with the hub clock on arrival
    R->>S: frame for each subscribed peer, if the feed is on
    S->>U: WebSocket binary message, sent at once
    U->>U: decode into a ring buffer, no allocation
    U->>F: drained at the start of the next frame
```

Rules for this path:

- The time stamp is taken on the driver's thread, before any queue.
  midir's own time stamps are not used.
- Nothing waits to fill a batch: the driver's thread encodes the
  frame and queues it to each subscriber's writing thread at once.
- Sockets have Nagle's algorithm off.
- No lock is held across input or output, and nothing on this path
  writes a log line or touches the user interface.
- MIDI clock (`F8`) and active sensing (`FE`) do not go into a
  `midi/in` feed unless the hub is told to pass them: clock becomes a
  time feed (§8), and the two together are most of what a port sends.

First numbers on one machine (Phase 1 M4, the hub in release, the
Editor in Debug code, the hub's test pattern): hub delay 0.109 ms, age
at arrival 0.154 ms (medians). The measurements of record are in
§7.1.

**The window's summaries and the router (spike S4).** A summary takes
the registry's lock while it is copied, so a window could delay a note
that waits for that lock. Measured (`Link/Hub/core/tests/s4_summaries.rs`,
ignored by default; release, i7-11800H, 2026-12-18): 3000 messages one a
millisecond to one peer, while another thread takes summaries and makes
them JSON, as the window gets them:

| Summaries a second | Hub delay median | 99th percentile | Worst | One summary as JSON (5.5 KB): median, 99th percentile |
| --- | --- | --- | --- | --- |
| none | 0.050 ms | 0.136 ms | 0.333 ms | |
| 10 | 0.047 ms | 0.111 ms | 0.173 ms | 0.052 ms, 0.078 ms |
| 30 | 0.048 ms | 0.134 ms | 0.167 ms | 0.053 ms, 0.120 ms |
| 100 | 0.048 ms | 0.138 ms | 1.177 ms | 0.045 ms, 0.115 ms |
| 1000 | 0.051 ms | 0.136 ms | 0.186 ms | 0.041 ms, 0.078 ms |

No rate up to 1000 a second moves the median or the 99th percentile;
the one worst of 1.2 ms at 100 a second is a single sample of one run
(the run with no summaries had a worst of 0.33 ms). The window's 10 a
second, at most 30, costs the router nothing measurable. What WebView2
then does with the event is on the window's side, not on the path.

### 3.4 How a workstation sees the hub

The hub opens MIDI ports that exist on its machine. For a workstation
on the same machine to exchange MIDI with the hub, a loopback port is
needed between them.

- **macOS** (built in Phase 2, M1): the hub makes **virtual ports** of
  its own through CoreMIDI, one input and one output, both named by the
  setting `virtual_port` (`Link Hub` by default; none or empty for no
  virtual ports; `--virtual-port` and `--no-virtual-port` for the
  headless hub). Other programs see the input as a destination and the
  output as a source, with no driver. The port backend lists them among
  the machine's ports, so the hub's rules for opening ports apply to
  them and their feeds are `midi/in/Link Hub` and `midi/out/Link Hub`;
  closing them, or stopping the hub, removes them from the system. The
  backend leaves the hub's own virtual ports, seen from the other side,
  out of what it lists, or the hub would send to itself; a port of
  another program with the same name is hidden too. Tested through
  CoreMIDI by `Hub/core/tests/virtual_ports.rs`, which plays into the
  input and reads the output from a second client in the process. The
  same code would serve Linux (ALSA), untried.
- **Windows**: the classic MIDI API has no virtual ports. A loopback
  driver such as loopMIDI provides them, and Windows MIDI Services (the
  new MIDI stack of Windows 11) has loopback endpoints and lets an
  application create a virtual device **[memory]**. Spike S3 (Phase 1)
  found on the development machine: midir sees the Windows multimedia
  ports (one output, the GS Wavetable Synth, and no input); the Windows
  MIDI Services service is installed but not its SDK or tools; no
  loopMIDI. The hub opens whatever ports exist and needs no particular
  driver. Which loopback to install is the owner's choice (D18,
  [Backlog](Backlog.md) §1).

Tests never need a real port: the core has scripted ports that exist
only in the process (`ScriptedBackend`). The hub also has a **test
pattern**: a port of its own, "Link Test Pattern", that plays an
arpeggio with bends and pressure at 120 beats a minute, so that a scene
can be tried with no device.

### 3.5 When a peer is too slow

Each session has a bounded queue. When it overflows, the hub drops
frames for that peer, and the gap shows in the feed's sequence
numbers. A client that sees a gap resets what it holds for that feed:
it ends every note, and asks for a new snapshot of a state feed. The
hub counts every dropped frame and shows the count. Nothing is dropped
silently, and one slow peer never delays another.

### 3.6 Who may connect

Anything on the local network may connect, with no approval; the owner
accepted this for now (§15.1). The hub has a switch to listen on its
own machine only. Approval of peers is a candidate for later
([Backlog](Backlog.md) §5).

## 4. Feeds

A feed has a name, a kind and an id
([the protocol](../../Link/Specs/Protocol.md) §8).

| Kind | Carries | A late subscriber gets | Phase 1 examples |
| --- | --- | --- | --- |
| **Events** | Ordered messages, each stamped with its time; every one matters | Nothing from before it subscribed | `midi/in/<port>`, `midi/out/<port>` |
| **Time** | Musical time as segments (§8) | The current segment and any announced | `time/midi-clock/<port>`, `live/time` |
| **State** | A tree of values: a snapshot, then changes; commands in the other direction (§9) | A snapshot | `live/state` |

- **Names** are paths. A client subscribes by name or by a pattern, and
  the subscription holds whether or not the feed exists yet: a scene
  set to `midi/in/*` starts receiving when a port is opened. Ids are
  given by the hub and are what frames carry.
- **Publishing.** A feed is published either by the hub itself (a MIDI
  input, the MIDI clock follower) or by a peer that declares it (the
  mock declares `live/state`). A feed of a MIDI output is one that
  peers publish to and the hub plays on the port.
- **Switches.** Each feed is on or off in the hub. A feed that is off
  carries nothing, and its subscribers are told that it is off. A
  state feed has a second switch, for the commands sent to it.
- **Feeds are declared, their content is dynamic**: the same rule as
  the channels of Control Channels.

## 5. The wire format

**The specification is
[`Link/Specs/Protocol.md`](../../Link/Specs/Protocol.md)**, beside the
code, as the owner decided (§15.1). It says what is sent and is the
contract that every implementation is written from. This chapter says
why. Version 0.1 is complete (Phase 1 M2): every kind of frame, with 22
fixtures written by hand from it, which the Rust and the C#
implementations both decode and encode.

The choices behind it:

1. **One WebSocket binary message is one frame.** The transport gives
   the length, and another transport later carries the same frames.
2. **A small fixed header, then a body per kind.** A receiver finds
   the feed and the sequence number without reading the body.
3. **No name travels with a message.** Names of feeds and paths of
   state are declared once and then referred to by number. 1.x sent a
   text address with every message (§16).
4. **Sequence numbers per feed**, counted by the sender. A gap is seen
   at once, and a receiver knows which feed to reset (§3.5). The
   receiver takes the first number it gets as the start, so the hub can
   count an events feed once for every subscriber and encode each frame
   once; it counts a state feed per client, because each gets its own
   part.
5. **Times on one clock**, the hub's, in every frame (§7).
6. **Versions that let the protocol grow**: within a major version a
   receiver skips what it does not know.
7. **Fixtures as the test.** Each implementation decodes and encodes
   the same files of bytes, so two implementations written apart agree
   without one being generated from the other.

## 6. MIDI on the wire

**MIDI travels as Universal MIDI Packet (UMP) words**, the form that
the MIDI 2.0 specifications define for every MIDI message
([the protocol](../../Link/Specs/Protocol.md) §9). A record is a time
offset and one message; a MIDI 1.0 message costs 8 bytes, time
included.

Why UMP:

- A MIDI 1.0 message has a fixed size in it, which a byte stream does
  not give (running status, messages of one to three bytes).
- The same parser reads MIDI 2.0 later without a second format.
- The operating systems' new MIDI interfaces speak it.
- It is the form the [MIDI](../MIDI/Design.md) section holds a message
  in, so the Unity client converts nothing between the socket and the
  scene.

The hub converts between the bytes a MIDI 1.0 port gives and UMP at the
port. **MPE** needs nothing from the wire: it is MIDI 1.0 messages on
several channels, decoded in Unity by the MIDI section.

## 7. Clocks and delay

- **The hub clock** counts microseconds from the moment the hub
  started, from a monotonic source. Every time on the wire is a hub
  clock time.
- **A peer learns the offset** between its own clock and the hub's from
  pings: it keeps the samples with the shortest round trip over a
  window and takes the offset from them. The mock stamps what it
  publishes in hub time the same way.
- **What a client can then do**: know how old an event is when it
  applies it, and place a future musical event (a bar line, an
  announced tempo change) on its own time line.

Delays that are measured, each with its name:

| Name | From | To |
| --- | --- | --- |
| Hub delay | The message stamped on the driver thread | Its frame written to the socket |
| Round trip | A ping sent | Its pong received |
| Age at arrival | The message stamped | Decoded on the client's receive thread |
| Age at application | The message stamped | The frame that applies it. At 60 frames a second this adds up to 16.7 ms, and no network makes it smaller |
| Loop | A message stamped by a client and sent through the hub to a MIDI output | The same message stamped at the hub's MIDI input, through a loopback port (scene 7) |
| Command | A command sent by a client | Its result received |

A client sends its statistics to the hub, which shows them per client.
A consumer that cannot wait for a frame (a synthesizer) takes events on
the receive thread instead; the MIDI section defines that interface
and the client offers it, and nothing uses it yet.

The Unity client takes the offset from the pong with the shortest
round trip among the last 32. Its first ten pings after the welcome
come every 20 ms, then one every 250 ms. Until a pong comes it uses the
welcome's hub time, which is late by one way of the trip.

### 7.1 Measured

Each with how it was measured (rule 8 of Phase 1).

**Of record** (Phase 1 M14, 2026-12-18; i7-11800H; the hub and the mock
in release; the client in the Unity 6000.7.0f1 Editor, Debug code; one
machine, 127.0.0.1; tests `LinkMeasurements`, explicit, reports in
`Unity/Temp/LinkPerformance`):

| What | How | Samples | Median | 99th percentile | Worst |
| --- | --- | --- | --- | --- | --- |
| Hub delay | Test pattern; the hub's own summary | 128 | 0.092 ms | 0.150 ms | 0.154 ms |
| Round trip | Play Mode, 60 frames a second, 30 s; the client's summary of each second (median of the 30 medians; highest p99; worst) | 119 | 0.208 ms | 0.330 ms | 0.330 ms |
| Age at arrival | The same | 285 | 0.099 ms | 0.194 ms | 0.194 ms |
| Age at application | The same; every message, read by the frame | 285 | 8.46 ms | 16.67 ms | 16.67 ms |
| Frame length | The same | 1799 | 16.67 ms | 16.80 ms | 19.45 ms |
| Command, call to result | 200 sets of a parameter of the mock, one at a time, the client read in a tight loop | 200 | 0.133 ms | 0.229 ms | 2.58 ms |
| Command, call to its value back as state | The same | 200 | 0.145 ms | 0.246 ms | 2.85 ms |
| Loop | Not measured: no loopback port is installed (scene 7 measures it when there is one) | | | | |

**On the Mac** (Phase 2 M1, 2026-12-18; Apple M3 Pro, macOS 15.7.3;
the same tests, builds and conditions; these are the numbers Live's
delays are compared with):

| What | Samples | Median | 99th percentile | Worst |
| --- | --- | --- | --- | --- |
| Hub delay | 129 | 0.021 ms | 0.051 ms | 0.065 ms |
| Round trip | 120 | 0.133 ms | 0.223 ms | 0.223 ms |
| Age at arrival | 289 | 0.082 ms | 0.198 ms | 0.198 ms |
| Age at application | 285 | 7.86 ms | 16.36 ms | 16.40 ms |
| Frame length | 1783 | 16.67 ms | 17.61 ms | 17.67 ms |
| Command, call to result | 200 | 0.088 ms | 0.189 ms | 0.274 ms |
| Command, call to its value back as state | 200 | 0.089 ms | 0.190 ms | 0.277 ms |

The limits: with the default ring, the first loss is again at 50,000
a second (274 of 150,000, ring overflow); a ring of 16,384 carries
100,000 a second whole, and **the hub dropped nothing at 100,000 a
second**, where on Windows it dropped about 140,000 in four seconds:
the client's socket keeps up on this machine. Allocation: the Editor
allocates less by itself here (median 12,125 B a frame in Play Mode
against 18,323 B); with the hub, the mock, an input and a clock the
median is 11,393 B, and with a mirror of the mock's state 11,427 B, so
events and time still allocate nothing.

On one machine the network path (hub delay and arrival) is a fifth of
a millisecond; what a message waits is the frame, up to one frame and
half of one at the median, as expected. Across a network, from a
player build and on a headset, nothing is measured yet
([Backlog](Backlog.md)).

**The limits** (M14, `M14_TheRateBeforeTheFirstDrop`): the hub's load
port (`--load <rate>`) sends note on and off at a rate, each as its own
frame, as a driver gives them; a client reads them every 16.7 ms, three
seconds a rate. With the default ring of 1024 messages, nothing is lost
up to 20,000 a second; at 50,000 the ring overflows (7,476 of 150,000
dropped), and a ring of 16,384 carries it whole. At 100,000 a second
the client's socket does not keep up with one frame per message: the
hub drops for it (about 140,000 in four seconds) whatever the ring. A
MIDI port gives about 11,000 a second at most (the MIDI section
measured 11,265), so the default leaves room; a scene that reads a
faster source raises its input's capacity.

**Allocation** (M14, `M14_AllocationInPlayMode`, Play Mode, 20 s a
phase, *GC Allocated In Frame* on every thread): the Editor allocates
18,323 B every frame by itself in Play Mode, and that is both the least
and the median of every phase. Connected to the hub and the mock with
an input and a clock, the average is unchanged (18,491 B against
18,514 B without Link): events and time allocate nothing. A mirror of
the mock's state adds about 300 B for each value that changes (192
changes, 57 KB in 20 s): state changes are decoded through objects
(§13.3), which rule 9 allows because they are not on a message's path;
[Backlog](Backlog.md) has the item to remove it.

**Before M14**, the spikes' (M1):

| What | Build and connection | Samples | Median | 99th percentile | Worst |
| --- | --- | --- | --- | --- | --- |
| Round trip of an empty ping, the Unity client's own WebSocket over a socket | Hub in release, Editor in Debug code, one machine (127.0.0.1), i7-11800H, 2026-12-18 | 2000 | 0.070 ms | 0.117 ms | 0.158 ms |
| The same with Mono's `ClientWebSocket` | Same | 2000 | 0.261 ms | 0.400 ms | 0.529 ms |
| Hub delay, test pattern | Same | 20 | 0.109 ms | 0.141 ms | 0.141 ms |
| Age at arrival, test pattern | Same | 11 | 0.154 ms | 0.176 ms | 0.176 ms |

The spike tests are `LinkHubSpikes` in the package's Edit Mode tests,
explicit; they start the headless hub on this machine only.

## 8. Musical time

A time feed does not send ticks. It sends **segments**, each a
statement that holds until the next
([the protocol](../../Link/Specs/Protocol.md) §10): from this time, the
position is this beat, at this tempo, in this signature, playing or
not.

A client computes the beat at any moment of the segment as
`beat + (now − effective time) × tempo / 60`, and from it the bar and
the position in the bar. A frame carries the current segment and every
later one that the source already knows. That is the lookahead the
brief asks for: the client learns of a change before it happens.

Sources of musical time in Phase 1:

- **The mock** (§10), which publishes a scripted transport with tempo
  and signature changes announced in advance, as the Live patches are
  meant to.
- **MIDI clock** on a port chosen in the hub: 24 clocks per quarter
  note, with start, stop, continue and song position. The hub
  estimates the tempo and publishes segments. It cannot look ahead and
  it knows no time signature; the user sets one in the hub. It works
  with any workstation.

**The MIDI clock follower** (built at Phase 1 M3, `clock_follower.rs`)
fits a line through the times of the last 48 clocks (two beats), which
smooths a driver's jitter. When the last eight clocks part from that
line by more than 3 %, the tempo changed, and the window starts again
from the last four, so a new tempo is followed within a beat. It
publishes a segment on each beat, and at once when the tempo moves by
more than 0.5 %. Start, continue and song position are jumps; stop
holds the position. Its time feed is `time/midi-clock/<port>`, made
while the clock port is open.

The hub's test pattern sends MIDI clock too (M10): 24 a beat at 120
from a start, with its notes on the eighth notes. With the clock port
set to `Link Test Pattern` the follower takes it as a driver's port,
which gives musical time on a machine with no MIDI device.

**Measured** (Phase 1 M10, `M10_TheClientFollowsTheHubsMidiClock`,
2026-12-18; one machine, the hub in release, the client in the Editor):
the follower's tempo was 120.02. The beat the client computed at each
note's time was within 0.51 ms of the note's eighth note over 32 notes
(median 0: a note on the beat falls where a segment was published; the
error is in the off-beats, half a beat from the last segment).

Ableton Link is a third possible source and is not planned
([Backlog](Backlog.md) §5).

## 9. State feeds and commands

### 9.1 State

A state feed is a tree of named nodes that hold values
([the protocol](../../Link/Specs/Protocol.md) §11). The session of a
workstation is one: song, tracks, clip slots, clips, devices,
parameters.

- **Declared once, then numbered.** A node is declared with its parent
  and its name, and referred to by id after that.
- **Snapshot and changes.** A subscriber gets the whole tree with a
  revision number, then each step with the next revision. A client
  that misses a revision asks for a snapshot.
- **A client subscribes to a part**: patterns on the path
  (`tracks/*/name`, `tracks/*/clips/*/playing`). The hub sends only
  what matches. This is the selectable subset the brief asks for.
- **The hub holds the tree.** The source sends each change once, and
  the hub serves snapshots and filters for every client.
- **Filtering a step for a client** is done after the step is applied
  to the hub's tree, with what the client was sent. A step that
  removes several siblings (Live's tracks when one is inserted at the
  start) told only the first removal until Phase 2's M9: forgetting
  what the first left out of the tree took the others' ids too, and the
  client kept the old nodes beside the new. Each removal of a step is
  now told.

### 9.2 Commands

The owner put commands in Phase 1, against the mock (§15.1). A command
goes from a client to the source of a state feed and names a node of
its tree ([the protocol](../../Link/Specs/Protocol.md) §12).

| Command | Means | Examples |
| --- | --- | --- |
| **Set** | Give this node this value | A parameter's value, a track's mute, the tempo |
| **Call** | Carry out this named action on this node, with these values | Launch a clip, stop a track, start or stop the transport |

```mermaid
sequenceDiagram
    participant C as Client
    participant H as Hub
    participant S as Source
    C->>H: command (its number, node, set or call, values)
    alt the feed's command switch is on
        H->>S: command
        S->>H: result (done, or refused with a reason)
        H->>C: result
        S->>H: changes of the state, if any
        H->>C: changes, as to every subscriber
    else off, or no source
        H->>C: result (refused)
    end
```

- **The effect is the state.** A client does not change its mirror when
  it sends a command. It learns what happened as every other client
  does, from the changes the source publishes. The result says only
  whether the source took the command.
- **The hub decides whether commands pass**: a switch per state feed,
  and every command is shown in the monitor with its sender.
- **A value being dragged** sends many sets for one node. The hub keeps
  only the latest one waiting for a node from a peer, so a slow source
  gets the last value and not a queue of old ones.
- A source says which actions a node takes with an Actions record of
  the tree, and a result gives one of eight reasons when refused
  ([the protocol](../../Link/Specs/Protocol.md) §11, §12; settled at
  M2, used by the mock since M12). The hub gives the first four
  (commands off, no publisher, no such node, not in the client's
  part); the source the others (no such action, a value it does not
  take, a node that cannot be set, another reason in text).

## 10. The mock of Live

A development tool in `Link/Live/Mock` that connects to the hub as a
source and stands in for the Max for Live patches: it declares a state
feed (`live/state`) and a time feed (`live/time`), publishes them, and
takes commands.

- It reads a **session file**: tracks, clip slots, clips, devices and
  parameters, a tempo map and a signature map.
- It runs a **script** on its own musical time: launch this clip at
  bar 5, move this parameter over four bars, change the tempo at bar 9.
- It **carries out commands** on its session: a clip that is launched
  plays from the next bar, a parameter that is set changes, the
  transport starts and stops. What it does is published as state.
- It runs with no window, started from a command line, and is
  deterministic when no command arrives: the same files give the same
  frames at the same beats.

The owner said the mock is a development tool and may be written in
whatever is easiest. The planner chose **Rust**: the mock is a member
of the hub's workspace and uses its protocol crate, so the protocol is
written twice (Rust and C#) and not three times.

In Phase 1 the shape of the mock's tree and its commands were a guess
made from the names of the Live Object Model. **Since Phase 2's M11
(2026-12-19) the mock publishes the tree of
[`LiveSession.md`](../../Link/Specs/LiveSession.md) §3**, the tree that
the device and the Remote Script publish for the same set, and it
behaves as Live was seen to. The session fixtures hold it: given each
fixture's set, the mock must publish that fixture's tree node by node,
in order, values within 1e-6 (`tests/session_fixtures.rs`).

**Built** (Phase 1 M11 and M12, rebuilt at Phase 2 M11): the crate
`link-mock`, a library and the binary `link-mock`. Its engine (`Mock`)
has no clock and no network: it is given hub times and commands and
returns the frames to publish, which is what makes it deterministic
and testable. The runner connects through the hub core's peer,
declares the two feeds, sends a snapshot and the time, then sleeps
until the next thing to do or a command; it connects again a second
after the hub goes. It stays a peer from outside the hub: the Live
bridge in the hub publishes the same two feeds, so the mock and Live
are not run on one hub together.

*Files* (`Link/Live/Mock/sessions`, read with `--session` and
`--script`; the demo pair is built in). Bars are counted from 1 in
them, as a workstation shows them.

| File | Holds |
| --- | --- |
| Session | A Live set as LiveSession §8 writes it (`song`, `tracks` with `clips` and `devices`, `scenes`, `returns`, `master`, `source`): the session fixtures, and what the capture writes, are such files. The mock adds `changes`, a tempo and signature map at bars, which acts as the Arrangement's automation. The demo format of Phase 1 (a name, a tempo, tracks of clips in bars, `loop_bars`) is still read and made into a set: one MIDI track a demo track, a scene a slot, a launch quantisation of one bar, the Arrangement's loop over `loop_bars` |
| Script | Events at bars: `launch` a track's clip, `stop` a track, `ramp` a parameter to a value over some bars (a step a sixteenth note), `mute` a track. They play again after each loop |

The demo session has four tracks of up to four clips, tempo 120 in 4/4,
96 from bar 9, 3/4 from bar 13, and a loop of 16 bars (33.5 s).

*Time* (`live/time`). Each section of the map is a segment. A frame
carries the current segment, every later section and the jump at the
loop's end, so a client knows a change of tempo or signature, and the
loop, before they happen. Bars are counted from each section's origin,
which keeps them counted from the start across a change of signature.
A frame is sent when the transport starts, stops or continues, at the
loop's jump and a locator's, when the tempo or the loop is set, and
when a scene brings its tempo or signature.

*The tree* (`live/state`) is LiveSession §3, all of it: the song with its quantisation, loop, scale and
locators; tracks with id, type, group, mute, solo, arm, volume, pan,
sends, playing and fired slots, clips (with loop, `start_beat`, and on
MIDI tracks the `notes` of a clip that plays or is triggered, §22) and
devices (with class, on, and each parameter's display and quantized);
scenes; returns; the master; `names`; and `source`, which says `mock`
unless the file says otherwise. The mock's sets have no changes of
structure.

*What it does* (LiveSession §5), as measured in Live on 2026-12-19
(Phase 2 M11, through LinkSpike on the test set, 120 in 4/4, launch
quantisation one bar) where Design §18.6 did not already say:

| Command | Live, and the mock |
| --- | --- |
| A clip's `launch`, playing | `fired_slot` and `triggered` at once, with `start_beat`: the next boundary of the clip's launch quantisation, else the song's, counted from the bars and strictly after now (as the device counts it). At the boundary the slot plays and `fired_slot` is −1. With no quantisation (0) it plays at once |
| A clip's `launch`, stopped | **Measured:** the clip plays at once and Live starts the transport from where it stopped |
| The transport's stop, then `continue` | **Measured:** the clips keep their playing slot, and play on with continue |
| `stop_clips` | **Measured:** every track's `fired_slot` is −2 at once, also tracks that play nothing; each stops at the boundary (`playing_slot` −1). While stopped, at once |
| A track's `stop` | **Measured:** the same for one track |
| A session file that was playing, with a slot triggered | The mock plays on from the file's position, and the slot starts at its `start_beat` if that is still ahead, at once otherwise. Its own choice, not measured (Live opens no set playing). Until Phase 2's M14 every pending action started at once on a start or a continue; scene 3's test against the mock found it |
| A scene's `launch` | The scene is `triggered`, and each slot of its row is triggered as a launch; a track whose slot in the row is empty stops (not measured: the test set has a clip in every slot). At the boundary the scene's tempo and signature, where it has them, hold from that beat, and bars are counted on from it (S7). While stopped, at once, and the transport starts |
| A locator's `jump` | At the boundary; no node shows it pending, the time tells it with a jump (S7). While stopped, at once |
| Sets | Tempo (20 to 999), playing, quantisation (0 to 13), the loop and its start and length, mute, solo, arm, volume, pan, sends, and a parameter's value (its display follows, as `0.00`) |

A tempo set holds until the next change of the map. A scene's tempo or
signature replaces the map from its beat, as a tempo set in Live does
when no automation holds it; a start or the loop's jump puts back the
file's map when it has changes, and otherwise keeps the tempo and
signature of the moment, as Live does. Refusals are those of
LiveSession §5: reason 7 for a node with no set, 6 for a value of the
wrong type or range, 5 for an action the node does not list.

*The capture.* `link-mock --capture <file>` plays nothing: it
subscribes to the whole of `live/state` and to `live/time` on the hub,
and writes the set they tell as a session file, the transport's
position from the time. It listens until the tree is whole, since a
source in Live may still be walking it. What the tree does not tell is
left at Live's defaults: a clip's own launch quantisation, and the
Arrangement's tempo automation, which Live does not show (§18.6).
`source/form` is written as `mock`.

**Measured** (2026-12-19): Live's 64×32 test set (25,778 nodes, from
the Remote Script) was captured through the hub into a file of 583 KB
(64 tracks, 32 scenes, 2,048 clips, 2 returns) in about 0.4 s. The
mock read that file and played it on a second hub, and the capture of
the mock gave the same file again, value for value: the mock stands in
for that set.

**Measured** (Phase 1 M12, `M11_M12_...`, release hub and mock on this
machine, the client in the Editor): a launch's result came back 4.7 ms
after it was sent and its `triggered` state 5.2 ms after, read by a
test loop that sleeps 2 ms; the clip played at the next bar. On the
Mac at Phase 2 M11: 2.3 ms and 2.3 ms, the clip at the next bar.

## 11. Discovery

- The hub registers a DNS-SD service on the local network through
  multicast DNS ([the protocol](../../Link/Specs/Protocol.md) §13):
  its name, its port, and a text record with the protocol version and
  the hub's id.
- A client browses for that service, lists what it finds, and connects
  to the hub it is set to (by name) or to the first found.
- A typed address always works and skips discovery.
- The Unity client browses with a small implementation of its own,
  `DnsSdBrowser` (a query, and the reading of the PTR, SRV, TXT and A
  records). Unity has none built in.
- **The multicast DNS port.** On Windows the system's resolver holds
  port 5353. The browser does not bind it: it sends its query from an
  ephemeral port, and a responder answers such a "legacy" query by
  unicast to the port it came from (RFC 6762 §6.7). Spike S2 checked
  that `mdns-sd`, the hub's crate, does so (it answers at once, with
  TTLs capped). The browser connects to the address the answer came
  from, and is tested on a built answer.
- **Three ways to send the query** (since 2026-12-19, during Phase 3's
  checkpoint 1). Each is tried whatever became of the others:
  1. To the multicast group on the loopback interface.
  2. To the multicast group on the network.
  3. To port 5353 of this machine.

  The first was added when the scenes did not find a hub started from
  VS Code's terminal on the Mac. Under macOS 15 such a program runs
  with its terminal's Local Network permission, which VS Code did not
  have. A send to the group on the network then fails with "No route
  to host", so the hub's `mdns-sd` announces and listens on `lo0`
  only; Bonjour (`dns-sd -L`) resolved it on interface 1 alone. The
  browser's two earlier ways missed it:
  - Its query to the group went out on the network, where the hub does
    not hear.
  - Its query to `127.0.0.1:5353` reached only one of the sockets
    sharing that port, mostly the system's mDNSResponder, which does
    not answer for the hub. It found the hub once in several tries.

  On the loopback interface, a query to the group reaches every
  responder of the machine. Sent so from the same terminal, it was
  answered three times out of three. With it, Unity's browser found
  that hub in about 20 ms each time. Before the change, each send went
  in one `try`, so a failed first send also kept the second from being
  sent. A hub that other machines should find still needs the Local
  Network permission of whatever starts it.
- **The test against the real hub.** It is the explicit
  `M7_TheBrowserFindsTheRealHub`. It failed on the Mac at the close of
  Phase 2. On 2026-12-19, after the change above, its method was called
  in the Editor and every check passed: the browser found the hub the
  test started, on its port, and connected to it by name. It still has
  to be run through the test runner, which writes its report.
- **Reconnection.** A client that loses its hub (a goodbye, a closed
  socket, a greeting that times out) waits and tries again, from 0.5 s
  doubling to 8 s, and keeps its subscriptions: they are sent again
  after the next welcome, and its feeds are interrupted in between.
  Against the real hub stopped and started again on the same port, the
  client was back 0.47 s after the new hub listened, and read events
  with no new subscription (Phase 1 §9.9).
- Receiving multicast on Android needs a lock and a permission
  **[memory]**; unicast answers to a legacy query may not. Not tried.

## 12. MIDI in Unity

MIDI is not handled in this section. The owner decided on 2026-12-17
that MIDI, MPE and MIDI 2.0 are handled in packages made for that, and
that MIDI is a section of its own (§15.1):
[MIDI](../MIDI/Overview.md).

What Link takes from it is small: the message type, and the two
interfaces for something that gives timed messages and something that
takes them ([MIDI Design](../MIDI/Design.md) §3, §4). A MIDI feed of
the hub is one or the other in a scene. Notes, MPE, the `note` schema
and local ports are all that section's.

The Unity client can be built once that section's core package exists,
at milestone M2 of its Phase 1.

## 13. The Unity client

Package `com.sonosthesia.link` (Phase 1 M4). It depends on
`com.sonosthesia.midi` (§12) and on no other Sonosthesia package;
the project's table of dependencies (`DependencyTests` in
`com.sonosthesia.testing`) fails otherwise.

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.Link` | `Runtime/Core` | Everything but the components. No engine references; refers to `Sonosthesia.Midi` only |
| `Sonosthesia.Link.Unity` | `Runtime/Unity` | The components (§13.6) |
| `Sonosthesia.Link.Tests.Runtime` | `Tests/Runtime` | `ScriptedHub`, the hub in memory of the tests, with its transport. Compiled only where tests are |
| `Sonosthesia.Link.Tests.EditMode` | `Tests/EditMode` | The fixtures, the client against `ScriptedHub`, allocation; explicit spikes against the real hub |

### 13.1 Layers

```mermaid
classDiagram
    class LinkFrames {
        encode and decode every kind
        no UnityEngine type
    }
    class ILinkTransport {
        <<interface>>
        Open, Send, Close
    }
    class WebSocketTransport {
        own client over a Socket
    }
    class LoopbackTransport {
        to a ScriptedHub, pumped
    }
    class LinkClient {
        connection state
        clock offset
        subscriptions and routes
        commands waiting
    }
    class ILinkHubBrowser {
        <<interface>>
    }
    class DnsSdBrowser
    class LinkEventsFeed {
        IMidiInput, IMidiThreadInput
    }
    class LinkEventsOutput {
        IMidiOutput
    }
    class LinkTimeFeed {
        merged segments
    }
    class LinkStateFeed {
        mirror tree
        Set and Call
    }
    ILinkTransport <|.. WebSocketTransport
    ILinkTransport <|.. LoopbackTransport
    ILinkHubBrowser <|.. DnsSdBrowser
    LinkClient --> ILinkTransport
    LinkClient --> LinkFrames
    LinkClient --> ILinkHubBrowser
    LinkClient --> LinkEventsFeed
    LinkClient --> LinkEventsOutput
    LinkClient --> LinkTimeFeed
    LinkClient --> LinkStateFeed
```

A subscription is a `LinkFeedSink` made by the client
(`SubscribeEvents`, `SubscribeTime`, `SubscribeState`) and ended by
disposing it. Several subscriptions of one pattern are sent once, with
the union of their path patterns. A state subscription names one feed,
not a pattern, because commands go to one feed.

### 13.2 Connection

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Browsing: enabled, no address typed
    Idle --> Connecting: enabled, address typed
    Browsing --> Connecting: hub found
    Connecting --> Greeting: socket open
    Greeting --> Connected: welcome
    Greeting --> Waiting: refused or timed out
    Connecting --> Waiting: failed
    Connected --> Waiting: connection lost
    Waiting --> Browsing: after a delay that grows
    Waiting --> Connecting: after a delay that grows, address typed
    Connected --> Idle: disabled
```

When a connection is lost, the client marks its MIDI inputs as
interrupted, so that whatever decodes notes from them ends every note,
and marks its state mirrors as stale; commands waiting for a result are
answered `Lost`. It reconnects by itself and subscribes again. The
delay before the next try starts at 0.5 s and doubles up to 8 s; a
welcome sets it back. 1.x had neither discovery nor reconnection (§16).

An events input is also interrupted by a gap in the sequence numbers,
by its feed being switched off, and by its feed going away. A state
mirror that finds a gap asks for a snapshot.

### 13.3 Threads and allocation

- The socket is read on a thread of the transport's own. Events, time
  frames and pongs are decoded there straight into the feeds: events
  into a ring per subscription made at set-up, segments into a
  timeline of fixed capacity, pongs into the offset. None of it
  allocates.
- Frames about the connection, feed lists, state and command results
  are decoded there too (they allocate: names, text values) and queued
  for the main thread. Feed lists update the routes from feed ids to
  subscriptions on the receiving thread itself, so that events that
  follow a binding are not lost.
- `LinkClient.Update`, called once per frame on the main thread
  (`LinkConnection` runs early in the frame), applies what was queued
  and sends pings and statistics. A MIDI input is read when the MIDI
  section's components gather it, once per frame.
- Sending (events, pings, commands) is done on the calling thread,
  under a lock, with a buffer made once: a frame goes to the socket at
  once. The plan's ring emptied by the socket thread was not needed.
- **Measured** (Phase 1 M4): receiving 256 messages and a time frame,
  draining and reading them allocates 0 bytes (`LinkAllocationTests`,
  *GC Allocated In Frame*); 2000 round trips of pings over the real
  socket allocate 0 bytes on all threads.

**The WebSocket client is the package's own** (D14's fallback). Spike
S1 found that Mono 6.13's `ClientWebSocket`, which Unity 6000.7 uses,
has no way to turn Nagle's algorithm off, runs its continuations on
pool threads, and allocated about 2 KB per round trip; its round trip
was 3.7 times longer (§7.1). `WebSocketTransport` does only what the
protocol needs: the opening handshake with the subprotocol, binary
messages (fragments joined), ping answered, close; client frames
masked with a key from a xorshift generator, which is enough on a local
network and allocates nothing.

### 13.4 MIDI

A MIDI feed of the hub is, in a scene, a MIDI input or a MIDI output of
the MIDI section (§12). The client adds nothing to the messages but
their time, on the hub clock. Notes, MPE and everything else about
MIDI are the MIDI section's.

- `LinkEventsFeed` is an `IMidiInput` whose clock is the hub clock as
  the client knows it (`LinkHubClock`: this machine's clock minus the
  offset), and an `IMidiThreadInput` whose receivers are called on the
  receiving thread. Messages of three or four words, and utility
  messages, are skipped and counted: the MIDI section's message holds
  two words. A pattern such as `midi/in/*` merges every feed it
  matches.
- `LinkEventsOutput` is an `IMidiOutput` on a feed the client may send
  on (flag Writable or Yours). It sends one frame per message, at
  once; a time before now is sent as now. Messages sent while the feed
  is missing, off or the connection down are counted as unsent.
  `Silence` ends the notes it has sounding (`MidiSoundingNotes`).
- An output names its feed exactly or by a pattern (Phase 1 M9). A
  pattern takes the matching feed of lowest id that may be sent on, so
  `midi/out/*`, the default of `LinkMidiOutput`, is the hub's first
  MIDI output whatever its port is called; if that feed goes, the next
  match is taken. A feed that is switched off keeps the output: it
  sends nothing and counts it until the feed is on again, rather than
  moving to another port behind the user's back. A feed switched on
  again, or a new feed, starts its sequence numbers again.
- The output looks for its feed again whenever the client's list of
  feeds has changed, when it sends and when it is asked `IsOpen` or
  `FeedId` (M13). Before that it looked only when sending, so a scene
  that waits for an open output before sending, such as the loop probe
  of scene 7, never sent.

### 13.5 Musical time, state and commands

Built in the core and as components (Phase 1 M4). Tested end to end
against the hub's MIDI clock follower (M10) and against the mock (M11,
M12: `LinkHubEndToEndTests`). Shown by the scenes `5 Musical Time`
and `6 Mock Session` (M13; [Demos](Demos.md)), the second tested
against the release hub and mock too.

- A **clock** component (`LinkClock`) follows a time feed and gives,
  for the current frame, the beat, the bar, the position in the bar,
  the beat in the bar, the tempo, the signature, and the next segment
  announced; it raises an event when a bar or a beat begins, and gives
  the time of a coming beat. Corrections are applied as they come, not
  eased (the specification allows easing; [Backlog](Backlog.md)).
- A **state mirror** (`LinkStateMirror`, over `LinkStateFeed`) holds
  the part of a state feed that the scene subscribed to, lets code read
  a node by path or id and be told of value and tree changes, and says
  whether it is current or stale.
- **Commands** are sent through the mirror: `Set` a path's value, or
  `Call` an action on it. The caller may pass a function that receives
  the result. The mirror itself changes only when the hub sends the
  change (§9.2).

### 13.6 Components

One connection component for a scene, `LinkConnection`, on a root
object, with the hub to use (first found, by name, or an address). It
connects in Play Mode, and in Edit Mode only when told. It runs early
in each frame (`DefaultExecutionOrder(-1000)`) and moves the client on.
Given transports that are pumped (`PumpedTransports`), it uses them in
place of a hub and pumps them each frame: this is how the scenes' tests
run, against `ScriptedHub`, a hub in memory in the tests' own assembly.
That hub is written by hand from the specification, so it is held to the
real one: both must write the leaves of `hub/state` that
`Link/Specs/Fixtures/hubstate` lists for the same rig.

Feed components below it name a feed and find the connection in their
parents, as the components of Control Channels find their channel hub.
Nothing is dragged from one object to another: `LinkMidiInput` (a
`MidiInputComponent`), `LinkMidiOutput` (a `MidiOutputComponent`),
`LinkClock`, `LinkStateMirror`.

A `LinkMidiInput` is also an `IMidiThreadInput`: what cannot wait for the
next frame takes its messages on the thread that receives them. The
synthesizers of the Sound section do ([Sound Design](../Sound/Design.md)
§2.8), so a `MidiSynthInput` whose field `input` names a `LinkMidiInput`
plays a feed of the hub.

## 14. Notes as streams

The owner put a bridge to Control Channels in Phase 1 (§15.1). After
the decision on MIDI it is not a package of this section: the
[MIDI](../MIDI/Design.md) section's bridge,
`com.sonosthesia.midi.channels`, makes a stream of each note of any
MIDI input and a note of each stream to any MIDI output, and a MIDI
feed of the hub is such an input or output.

A scene then needs a Link connection, a MIDI feed component, and the
bridge's note source or note output on a channel of Control Channels.
With them a touch pad plays a synth in a workstation, and a keyboard
in the workstation makes streams in a scene. Link's Phase 1 shows both
in its scenes, and no package of Link refers to Control Channels.

Built at Phase 1 M9 as the scenes `3 Notes From The Hub` and
`4 Pad To Synth` ([Demos](Demos.md)): the first is the MIDI section's
note source on a `LinkMidiInput`; the second a pointer pad of Control
Channels mapped to the `note` schema and played by the MIDI section's
note output, with MPE, into a `LinkMidiOutput` through a
`MidiOutputMonitor` that shows what was sent. Nothing was added to any
package for them: the scenes are made of the three sections' components.

## 15. Decisions and their reasons

### 15.1 Taken by the owner on 2026-12-17

| # | Decision | Reason |
| --- | --- | --- |
| 1 | Workstations never talk to clients directly, only through the hub | From the brief. One place to see, switch and measure everything |
| 2 | 1.x is not a constraint | The owner's word: some ideas were explored there, no more |
| 3 | Non-Unity code under `Link/`: the hub in `Link/Hub`, the patches and the mock in `Link/Live` | The owner created the folders and said so |
| 4 | Only documents for now | The owner's word. Phase 1 is a proposal until the owner starts it |
| 5 | The hub is a Rust core with a Tauri user interface | No garbage collector and threads under control on the path of a message; a rich interface in web technology; a core that runs without a window for tests. The cost is that the protocol is written once per language |
| 6 | WebSocket first, behind a transport interface, measured | The quickest to a working, inspectable connection. On a wired or local connection its delay is small. On Wi-Fi one lost packet holds back everything behind it, so the delay is measured from the start and a UDP lane is added if the numbers call for it |
| 7 | Phase 1 adds musical time, state feeds with a mock of Live, and MPE note decoding to the baseline. No OSC yet | The Unity side can be built against all three kinds of feed before Live is available |
| 8 | Phase 1 includes a bridge to Control Channels | Notes as streams is the first use of the section. It is a dependency between areas, which the owner decides |
| 9 | DNS-SD for discovery, and a typed address | A standard that other tools and later clients can use |
| 10 | A binary format of the section's own, with MIDI as UMP | Compact, no allocation to decode, and MIDI 2.0 fits later (§6) |
| 11 | `Ideas.md` moved to `Done/` | The section keeps to the structure of the other sections. The owner first put the specification in a chapter of this page, then moved it (decision 19) |
| 12 | The mock is a development tool, written in whatever is easiest | The planner chose Rust for it (§10) |
| 13 | Commands to the mock are in Phase 1 | Launching a clip and setting a parameter can be built and tried before Live is there (§9.2) |
| 14 | Anything on the local network may connect, with no approval, for now | Accepted by the owner as the starting point (§3.6) |
| 15 | MIDI, MPE and MIDI 2.0 are handled in Sonosthesia packages, existing ones enhanced or new ones made, and a bridge takes them to Control Channels | MIDI is not Link's alone: a local port, the synthesizer and Control Channels need the same handling |
| 16 | Windows for now; a Mac will be tested soon | The development machine is Windows. Nothing may be chosen that prevents macOS |
| 17 | The section is named Link, not Live Link, and its Unity client is `com.sonosthesia.link` | The owner renamed the section and then confirmed the package name. Earlier the same day the owner had chosen `com.sonosthesia.livelink`, knowing that 1.x published a `com.sonosthesia.link` with another purpose and that "Link" alone means Ableton Link to musicians |
| 18 | MIDI is a section of its own in `Docs/` | The owner's word. The MIDI package, MPE, notes and the bridge to Control Channels are described in [MIDI](../MIDI/Design.md), and decisions 7, 8 and 15 are carried out there for those parts |
| 19 | The protocol is specified in `Link/Specs` | The owner's word. The specification is beside the code that implements it, where the writer of a client for another engine will look for it; this page keeps the reasons (§5) |

### 15.2 Why not an existing network MIDI protocol

RTP-MIDI and Network MIDI 2.0 over UDP both carry MIDI between
machines **[memory]**. Neither carries musical time with lookahead or
the state of a session, Unity has an implementation of neither, and the
hub would still be needed for the rest. The hub speaking one of them as
a kind of port, so that an instrument on another machine reaches it, is
a candidate for later ([Backlog](Backlog.md) §6).

### 15.3 Changed or settled while building Phase 1

| # | What | Reason |
| --- | --- | --- |
| 1 | The hub uses threads and a WebSocket layer of its own, not `tokio` with `tokio-tungstenite` (D3) | A frame for many peers is encoded once, header included, and shared; a fixed number of threads is easy to reason about for delay; there is nothing for an async runtime to do with tens of peers. The cost is a small WebSocket implementation to keep, tested by the hub's tests and by the Unity client |
| 2 | The Unity client has its own WebSocket client over a socket (D14's fallback) | Spike S1: Mono's client cannot turn Nagle off and allocates per message; ours took a quarter of its round trip and allocates nothing (§7.1, §13.3) |
| 3 | Sequence numbers are the sender's, per feed, and the receiver takes the first as the start | Lets the hub encode an events frame once for all subscribers; a subscriber that joins late or after a switch on starts cleanly (§5) |
| 4 | Clock and active sensing are left out of `midi/in` feeds unless asked for | They are most of what a port sends and nobody in a scene wants them as messages; clock becomes a time feed (§8) |
| 5 | A hub of version 0.1 plays messages to an output at once, whatever their time | Scheduling at the port is a feature for later, when a workstation sends ahead of time; the time is in the frame already |
| 6 | No discovery when the hub listens on its machine only | An advertisement of an address nobody else can reach would mislead |
| 7 | The default port is 47400 (D13) | Free of the registered services the planner knew of; a free port is taken if it is in use |
| 8 | A switch of a feed with the flag Writable (a hub's MIDI output) is sent to every peer, not only to its subscribers and publisher (M9, Protocol §8) | Nobody subscribes to an output, and any peer may send on it: without this a client writing to an output switched off in the hub was never told, and the hub dropped what it sent without a word. A peer does not send on a feed it knows to be off. The frame did not change, so no fixture did |
| 9 | An output named by a pattern stays on its feed while that feed is off (M9) | Moving to another output when the user switches one off in the hub would send the notes somewhere the user did not choose |

## 16. What 1.x showed

From a reading of the 1.x repository on 2026-12-17
(`../sonosthesia-unity-packages/packages`). Nothing was run. It is
recorded as background, not as a base to build on (§15.1, decision 2).

- The transport was a WebSocket client in Unity
  (`com.sonosthesia.pack`) that sent MessagePack envelopes: an address
  as text and a content encoded a second time. There was no version,
  no time stamp and no sequence number.
- The address was typed (`ws://127.0.0.1` by default). There was no
  discovery and no automatic reconnection.
- Messages were taken from the socket in `Update`, decoded on the
  thread pool and brought back to the main thread.
- `com.sonosthesia.packmidi` carried notes, controllers, bend and both
  pressures, each with the name of a Live track. A clock address was
  declared and never used; no musical time crossed the wire.
- `com.sonosthesia.packaudio` carried the energy of three or five bands
  per track.
- The repository holds no hub, no server and no Max for Live device.

What 1.x did with MIDI itself is in [MIDI Design](../MIDI/Design.md)
§10.

## 17. Open questions

For the owner ([Backlog](Backlog.md) §2), or the spikes of the next
phases:

1. Answered by spike S1: the Unity package uses a WebSocket client of
   its own (§13.3, §15.3).
2. Whether the hub's interface should also be reachable from a browser
   on another machine.
3. How a source declares the actions its nodes take, and what a result
   may say (§9.2).
4. Answered at Phase 2's M5: a `js` script with Max's own `udpsend`,
   to a Live bridge in the hub, measured by one bench against a
   compiled external, a Remote Script and two existing tools (§18,
   §19).
5. Answered at Phase 2's M13: the mock publishes the notes of its
   clips that play or are triggered, as Live does (§10, §22).
6. Whether the specification should be split into several files as it
   grows, and whether it carries its own version history.

## 18. Sources in Live: what the investigations found

Phase 2 ([plan](Done/Phase2-AbletonLive.md) §5) compared several forms
of source in Live before one was chosen. This section holds what each
spike found, with its numbers, whether it helped or not (the plan's
rule 16). The comparison and the choice, made at the plan's M5, are
§19. Measured on the Mac of Design §7.1: Live 11.3.22
Suite, the default set (4 tracks, 2 returns), audio at 512 samples and
48 kHz (Live's log; the 44.1 kHz first written here was wrong),
transport stopped, Live in front, unless said otherwise.

### 18.1 Working with Live as an agent

- **Start and stop.** `open -a "Ableton Live 11 Suite"` starts Live in
  about 2 s. `osascript -e 'tell application "Ableton Live 11 Suite" to
  quit'` quits it cleanly in about 1 s, with no prompt on this machine.
  `kill -TERM` stops it too, but Live takes it as a crash and writes a
  crash report at its next start.
- **Its log.** Live appends to
  `~/Library/Preferences/Ableton/Live 11.3.22/Log.txt`; a launch's part
  begins at `Init: Pid: <pid>`. A Remote Script's `log_message` and
  Python `logging` land there. The log also lists, as text, the
  control-surface slots and every MIDI port with its switches.
- **Remote Scripts** are read from
  `~/Music/Ableton/User Library/Remote Scripts` at Live's start. A
  symbolic link there to a folder of the repository works, so a script
  lives in the repository. Live imports every script in the folder,
  chosen or not.
- **Choosing a control surface without the window.** `Preferences.cfg`
  is binary; its strings are a `u32` count of characters and UTF-16LE.
  It ends with the 21 strings of the seven slots, three a slot
  (surface, input, output), so slot *n*'s surface is string 3(*n*−1)
  from the first of them. Rewriting a slot's strings with Live closed
  works: Live started with `LinkSpike` in slot 4, its input `Link
  Hub`, and on 2026-12-19 with `SonosthesiaLink` in slot 5 (a name
  written one string early, as slot 4's output, was ignored without a
  word). The file was kept as it was beside each change (a backup),
  and nothing else in it was touched. Live did not rewrite the slots
  at its quit.
- **Loading a device.** The Live Object Model in Max cannot load from
  the browser. A Remote Script can (`application.browser.load_item`),
  and the browser's Places (`browser.user_folders`) can hold the
  repository's `Link/Live` folder, added once by the owner. ableton-mcp
  does not walk Places, so LinkSpike does it (`{"op": "load", "names":
  ["Live", "Spikes", "S1-Device", "S1"], "track": 0}`).
- **After a crash** Live asks at its next start whether to recover the
  set, and waits; an Apple event cannot quit it then. Moving
  `CrashDetection.cfg`, `CrashRecoveryInfo.cfg`, `BaseFiles`, `Undo`
  and `Crash` out of the preferences folder before the start (they
  were kept aside, not deleted) gives a clean start with no dialog.
- **A device written as a file** (S1): `Link/Live/Spikes/S1-Device`,
  made by `make_device.py`, never opened in the Max editor, loads in
  Live as a MIDI effect. Its `js` file and its Node script beside it
  are found; the `js` object reads the tempo with `LiveAPI` once
  `live.thisdevice` says the device is ready; `node.script
  @autostart 1` starts Node 16.6.0 by itself; a `live.dial` shown in
  the device's view becomes a parameter of the device in Live. Both
  scripts report over UDP (OSC). **A patcher whose `project` block
  lacks keys of Max's template (`searchpath`, `layout`) crashed Live
  as it loaded** (`EXC_BAD_ACCESS` in Max's
  `project_deserialize_searchpath`): a generator copies that block
  whole, and an untried device is first loaded into a set that does
  not matter.
- **One turn of work** (S2): a Remote Script's handlers reloaded on
  request (`importlib.reload`), 0.3 s; a device's `js` file reloaded
  by `autowatch` 1.3 s after it is saved; its Node script restarted
  by `@watch` 0.1 s after; the device deleted and loaded again through
  LinkSpike, 0.39 s from the request to its scripts running, which is
  how a changed patcher is taken. A Remote Script's own module
  (`surface.py`) still needs Live to start again.
- **Seeing what happened** (S3): Max's console (`post`, `maxApi.post`)
  does not reach Live's log. A device reports what it needs to over
  its own connection; Max's `console` object, which gives the console
  as messages in a patch, is to be tried with candidate A.

**Quitting with a changed set.** The Apple-event quit waits on
"Save changes to "Untitled" before closing?". The rest of Live keeps
running behind it, and so does a Remote Script, which can read the
dialog (`Application.open_dialog_count`, `current_dialog_message`,
`current_dialog_button_count`: 1, the text, 3) and press a button
(`press_current_dialog_button`). Button 1 is Cancel: the quit fails
with -128 and Live goes on. Button 2 is Yes: Live opens its save
panel, which the API cannot see (one dialog, no text, no buttons), so
Live had to be stopped. Button 0 is No: pressed through LinkSpike on
2026-12-19, Live quit cleanly, with no crash state left. This is the
way to quit Live with a changed set. Live writes its preferences at
such a quit, including the audio device it has at that moment.

**At start, a missing audio output blocks Live** behind "Audio is
disabled", before any Remote Script runs. Only the owner can answer
that.

### 18.2 A request served by a Remote Script

A Remote Script runs on Live's own thread, only when Live calls it:
at its display tick, about every 100 ms, and when MIDI arrives on the
input of its slot. Its own threads (a socket's reader) take Python's
interpreter lock only while Live runs Python, so a request read on a
thread waits for Live's next call however fast it arrives.

Reading the song's tempo, one request at a time, 100 requests (200 for
the wake), `link-bench latency`:

| Candidate | How it is served | Median | 99th percentile | Worst | Best |
| --- | --- | --- | --- | --- | --- |
| LinkSpike (prototype C) | Display tick | 96.3 ms | 97.5 ms | 198.7 ms | 95.7 ms |
| LinkSpike, **woken by MIDI** | A sysex `F0 7D 4C 4B F7` sent through the hub's virtual port to the script's input; served at once if it comes before the tick (136 of 200) | 15.6 ms | 107.1 ms | 215.9 ms | 5.0 ms |
| AbletonOSC | Display tick | 96.3 ms | 97.0 ms | 97.4 ms | 90.4 ms |
| ableton-mcp's script | Display tick, then a second tick to answer | 196.3 ms | 296.8 ms | 296.8 ms | 195.9 ms |

Inside Live, from the request queued by the script's thread to its
start on Live's thread: 0.05 ms at the median when woken, 1.1 ms at the
tick. The time is lost before the script's thread can read the
request, which confirms the paragraph above. The wake is the first way
found past the tick; the MIDI path to a script costs about 5 to 15 ms
by itself, not explained yet. Not yet measured: with Live behind
another application, playing, at 64 samples, and a request carried by
the MIDI message itself, with no socket thread.

**The job of the bench** (plan §5.4; `link-bench job <candidate>`, one
run each, the test set of 8 tracks by 8 scenes, audio at 512 samples
and 48 kHz, **Live behind** the editor of the agent, 2026-12-18):

| Step | LinkSpike, tick | LinkSpike, woken | AbletonOSC | ableton-mcp |
| --- | --- | --- | --- | --- |
| 1 Walk: names, mutes, volumes, 64 slots (88 values) | 85 ms, one request | 99 ms | 852 ms, nine requests (the volume is not in its bulk request) | 1,812 ms, nine requests (103 values) |
| 2 Changes pushed | Yes, any property | Yes | Yes, its list of properties | **No**: only polled |
| 3 Set track 1's mute, command to its answer (200, one at a time) | 92.6 / 103.5 / 103.9 ms | **12.9 / 83.8 / 94.3 ms**, best 1.6 ms | No answer to a set | 302.8 / 413.8 / 414.1 ms |
| 3 The same, command to its change told | 92.9 / 103.7 / 104.1 ms | **13.1 / 84.0 / 94.5 ms**, best 1.8 ms | 92.6 / 95.4 / 96.4 ms | Not told |
| 3 A burst of 200 volume sets, to the last value told | 88 ms (2,265 a second) | 45 ms (4,401 a second) | 61 ms (3,255 a second) | 3 a second, each waiting for its answer |
| 4 A launch while playing, command to triggered told (5) | 38.5 ms, worst 117 | 29.8 ms, worst 40 | 70.6 ms, worst 101 | Not told |
| 5 Pairs of time and beat while playing (10 s) | 65 a second; 1.2 / 9.7 / 10.8 ms from the line | the same | 63 a second; 1.5 / 9.7 / 10.3 ms | None |

Each cell is median / 99th percentile / worst unless said. What the
job showed besides:

- **Live tells a value once per call of the script**, however many
  times it changed in it: 200 sets served in one call give one change
  told, with the last value. A burst is measured by the time to its
  last value, and toggling a value back and forth tells nothing.
- **A slot's `playing_status` stays 0 while its clip plays**; the
  track's `fired_slot_index` and `playing_slot_index` are right. With
  the transport stopped, a launch starts at once and is never
  triggered.
- **The song's time is told about 65 times a second**, from Live's own
  thread, about 10 ms from a straight line at worst: no Python form can
  give musical time better than that. Spike S6 looks to a device.
- AbletonOSC's listeners outlive the client that asked for them; the
  bench stops them, or they would load Live while another candidate is
  measured. ableton-mcp refuses a change of a track until the client
  has read that track's identity token, and checks each change over
  three ticks.

**A request carried in the MIDI message** (2026-12-19; target
`spike-sysex`). The bench puts the request's JSON in a sysex
`F0 7D 4C 4B 'R' … F7`, sent through the hub's virtual port, and
LinkSpike serves it in `receive_midi`. The answer still comes back
over TCP. Two runs of 200 each alternate with the woken script, under
the same conditions: the 8 × 8 test set and Live behind, but **no
audio device** (the adapter was gone, §18.1).

| Run | Request in sysex | Woken by sysex, request over TCP |
| --- | --- | --- |
| 1 | 26.1 / 36.7 / 37.1 ms (best 15.3); all 200 served by MIDI | 16.5 / 36.5 / 65.0 ms (best 5.8); 158 by MIDI, 42 at the tick |
| 2 | 16.5 / 36.6 / 78.5 ms (best 14.7); all by MIDI | 16.5 / 36.3 / 73.5 ms (best 5.8); 156 by MIDI, 44 at the tick |

Each request is served 0.01 ms after it is queued. The rest is Live's
wait before it hands the MIDI to the script, never less than about
15 ms. Carrying the request in the message makes every request go
through MIDI, but no faster. **The Remote Script's delay is set by
Live, not by the way in**: a device stays 3–4 times faster (§18.3).

**With Live in front** (the same job, the same day, after S8):

| Step | LinkSpike tick | LinkSpike woken | AbletonOSC |
| --- | --- | --- | --- |
| 1 walk (88 values) | 313 ms | 20 ms | 843 ms |
| 3 command to change told | 92.6 / 95.0 / 95.4 ms | 13.0 / 104.0 / 105.5 ms | 93.0 / 103.7 / 104.4 ms |
| 3b burst (sets a second) | 47 ms (4,250) | 33 ms (6,123) | 71 ms (2,838) |
| 4 triggered told (median / worst) | 50.8 / 111.6 ms | 31.2 / 48.9 ms | void (see below) |
| 5 time pairs | 68/s; 3.7 / 7.9 / 8.1 ms | 69/s; 3.7 / 7.8 / 8.3 ms | void |

The audio output ("Hi Res USB-C AUDIO", a USB-C adapter) disappeared
from the Mac at 23:46:13, during AbletonOSC's run. That run's steps 4
and 5, which need the transport, are void. Every other measurement of
§18 ran before then, with audio.

Being in front changes no conclusion for the Remote Scripts. The
woken script still has a tail of one display tick, 104 ms at the 99th
percentile.

### 18.3 A request served by a device

Candidates A and A2 (`Link/Live/Spikes/A-Device`: one
generated MIDI effect on track 8 whose `js` object answers LinkSpike's
requests through `LiveAPI`, reached through Node over TCP for A, and
through Max's `udpreceive` and `udpsend` for A2; the same conditions,
Live behind a browser):

| Step | A: js and Node | A2: js and Max's UDP objects |
| --- | --- | --- |
| Reading the tempo, request to answer (100) | 6.96 / 8.00 / 8.00 ms | 6.89 / 7.89 / 7.92 ms |
| 1 Walk (88 values) | 36 ms | 35 ms |
| 3 Set track 1's mute, command to its answer | 4.52 / 12.71 / 14.56 ms | **4.44 / 6.17 / 6.84 ms** |
| 3 The same, command to its change told | 4.16 / 12.49 / 14.25 ms | **4.06 / 5.49 / 6.08 ms** |
| 3 A burst of 200 volume sets, to the last value told | 67 ms (2,989 a second); **all 200 changes told** | 66 ms (3,035 a second); all 200 told |
| 4 A launch while playing, command to triggered told | 21.6 ms, worst 28 (4 of 5 seen) | 27.2 ms, worst 30 (4 of 5) |
| 5 Pairs of time and beat while playing | 67 a second; 1.6 / 9.5 / 10.5 ms from the line | 69 a second; 1.9 / 9.1 / 10.0 ms |

What this says:

- **H1 of the plan is wrong.** A device answers a command and tells its
  effect in about 4 ms at the median and 6 ms at the 99th percentile;
  the best Remote Script, woken by MIDI, takes 13 ms at the median and
  84 ms at the 99th, and 93 ms on Live's tick. Max serves the Live API
  on its low-priority thread at once; Live calls a Remote Script only
  when it chooses to.
- **The way out of the device costs little.** A and A2 take the same
  time to read a value (6.9 ms): the wait is Max's queue for the Live
  API, not Node or UDP. Node adds a tail (12.5 ms at the 99th
  percentile against 5.5 ms).
- **A device's observers are told every change**, where a Remote
  Script's listener hears the last value of a call.
- **Neither form gives musical time** better than about 65 pairs a
  second within 10 ms: the Live API's observer of the song's time
  runs at that rate in both. Spike S6 looks at Max's transport on the
  scheduler thread, and at an external (candidate B).
- One of five launches was not seen as triggered in each device run:
  not explained yet.

### 18.4 Musical time from the audio thread

The first part of spike S6 (plan §5.5), with candidate B. `linkb~`
(`Link/Live/Spikes/B-External`) is an external in C built on the Max
SDK (`max-sdk-base`, MIT, cloned into the folder's `third_party`, not
committed) with CMake, as a universal binary signed ad hoc
(`codesign -s -`). Max finds it through a link in
`~/Documents/Max 8/Packages/LinkSpikes/externals`. The device `B.amxd`
polls `plugsync~` with `metro 1`. Max for Live runs Max's scheduler in
the audio interrupt, so the poll runs on the audio thread (none of
19,619 reads were on the main thread), several times a signal vector.
`linkb~` stamps each list with `mach_absolute_time`, the clock of the
hub's `Instant`. A ring of one producer and one consumer, emptied by a
thread of its own, sends one UDP packet a list to the bench. B2 sends
the same list through Max's `udpsend`, with no compiled code, and the
bench stamps it on arrival. The bench's `transport` command plays the
test set for 10 s.

What was found on the way:

- **Max's own transport does not follow Live.** The global time
  manager that the SDK gives (`itm_getglobal`, named "internal") stays
  at state 0 and tick 0 while Live plays. The clock sources are
  "internal" and "live".
- **`itm_getfromarg` with no name crashes Live** (a null symbol, in
  the object's constructor).
- **`plugsync~` gives the host's transport** (playing, beats at 1 PPQ,
  tempo, the host's sample count), updated once a signal vector of 64
  samples, whatever Live's buffer.
- **Its tempo outlet gives beats a minute** in Live 11.3, not samples
  a beat as its reference says.
- **A changed external needs Live restarted:** Max keeps a loaded
  external in memory. Quitting Live then raises "save the changes?",
  which an agent cannot answer without Accessibility, so Live is
  stopped and its crash files moved aside (§18.1). Each stop leaves a
  macOS "quit unexpectedly" notice on the owner's screen.

Measured with Live behind a browser, the test set playing at 120, a
buffer of 512 samples at 48 kHz, so one audio callback each 10.67 ms
that computes 8 vectors in a burst. Each figure is the distance of a
pair from the line fitted through all pairs, median / p99 / worst
(rule 9):

| Pairs (beat, clock) | Pairs | Distance from the line |
| --- | --- | --- |
| The host's sample count against the beat | 17,492 | 0.00 ms: exact |
| B, every read stamped in Live | 17,492 | 3.06 / 4.67 / 4.88 ms |
| **B, the first read of each audio buffer, stamped in Live** | 938 | **0.01 / 0.07 / 0.26 ms** |
| B, every read stamped on arrival at the bench | 17,492 | 2.66 / 4.72 / 5.10 ms |
| **B2, the first arrival of each burst, stamped at the bench** | 949 | **0.02 / 0.17 / 8.22 ms** |
| For comparison: the Live API's song time, devices (§18.3) | about 680 | 1.6–1.9 / 9.1–9.5 / 10.0–10.5 ms |
| For comparison: a Remote Script's listener (§18.2) | about 650 | 1.2 / – / 10–11 ms |

B's stamp to its arrival at the bench: 0.68 / 1.17 / 11.24 ms (the
sending thread sleeps 0.5 ms between passes). No pair was lost.

What this says:

- **Musical time is exact on the audio thread and only there.** The
  host gives the beat at each vector's first sample. The clock read
  when an audio callback starts lies within 0.07 ms (p99) of the
  line: about 140 times closer than the Live API's 10 ms.
- **Only the first read of a callback carries the time.** The other
  vectors of a buffer are computed in the same burst, so their clock
  readings are up to one buffer early. A source must keep the first
  pair of each buffer, or derive the rest from the sample count.
- **The precision does not need compiled code.** B2 gets nearly the
  same through `udpsend`, stamped on arrival, apart from a rare
  late packet (8 ms once in 949). The external's gain is a stamp
  taken in Live, which the network cannot delay.
- **With Live in front** (the same day, the same set): B's first
  reads are at 0.01 / 0.07 / 0.22 ms and B2's at 0.02 / 0.12 /
  5.76 ms. The devices: A answers in 4.39 / 5.82 / 14.11 ms and A2 in
  3.21 / 5.19 / 5.86 ms, and A2 tells the change in 2.71 ms (median).
  Launches are triggered in 29–30 ms. The Live API's time pairs get
  worse in front: 4.2–4.3 / 7.7–7.9 / 8.1–8.3 ms. Whether Live is in
  front changes nothing for B.
**End to end against notes** (S6's last part; `link-bench notes`,
two runs, 21 notes each). Track 2 of the test set plays its clip,
with a note on every beat, out of Live's MIDI port "Link Hub". The
hub is stopped, and the bench opens a virtual destination of that
name, so that Live sees the same port. Each note-on is stamped on
arrival with B's clock. The time that B's line gives for the note's
beat is subtracted:

| Run | Note-on after B's time for its beat | Distance from the run's mean |
| --- | --- | --- |
| 1 | 12.15 / 12.18 / 12.18 ms | 0.01 / 0.03 / 0.03 ms |
| 2 | 12.13 / 12.18 / 12.18 ms | 0.01 / 0.05 / 0.05 ms |

- **B's beat is the beat Live computes, and it runs ahead of what is
  heard by a fixed amount.** Notes leave Live 12.14 ms after B's time
  for their beat, every time within 0.05 ms. Phase 1's MIDI clock had
  0.51 ms at worst (M10).
- **The offset is not Live's reported output latency.** Live logs an
  output latency of 15.2 ms and an overall latency of 25.9 ms at this
  buffer, and the offset matches neither. Live sends the MIDI at the
  time (CoreMIDI's stamp is 0.1 ms before arrival), not ahead with a
  future stamp.
- **The offset can be measured, not guessed.** A clip routed to the
  hub's port gives it in 10 seconds. That is better than a fixed
  offset that the user sets (the plan's fallback).
- **Another output, the same offset** (2026-12-19). On the MacBook
  Pro Speakers (output latency 13.7 ms in Live's log, against 15.2 ms
  on the adapter) at 512 samples:
  - notes arrived 12.18 / 12.21 / 12.21 ms after B's time, within
    0.05 ms of their mean;
  - B's first read of each buffer was at 0.01 / 0.07 / 0.29 ms;
  - B2's was at 0.03 / 1.40 / 13.56 ms, a longer tail than before.

  The offset does not follow the device's latency.
- **Not measured yet:** the offset at 64 samples, and against the
  audio heard (a loopback of the interface).
- **A setting found on the way:** the owner's visit of 2026-12-18 set
  Track on for the "Link Hub" input only. Its output was set on by
  writing Preferences.cfg with Live closed: the byte after the output
  entry's two names is its Track flag.

### 18.5 Undo

Spike S10 (`Link/Live/Spikes/S10-Undo/undo.py`, on the test set,
2026-12-18). The script asks the same thing of a Remote Script
(LinkSpike) and of a device (A), which speak the same requests. Before
each action, track 8 is renamed: a rename is undoable, so it serves as
a marker. Then the action runs, and one undo follows. Whichever of the
two the undo takes back shows whether the action made a step.

| Action | Remote Script | Device | Remote Script, inside `begin_undo_step` / `end_undo_step` |
| --- | --- | --- | --- |
| Mute, mixer volume, an instrument's parameter, tempo | Undoable, joined to the change before | The same | **A step of its own** |
| Song time (a jump), clip launch, scene launch, stop all clips, transport stop | No step | No step | No step |

- **Launches and the transport never touch the undo history**, from
  either form. A performer who launches from a client leaves no
  steps.
- **Every change to a value is undoable, but without a step of its
  own.** Live joins it to the change before, made by anyone, so one
  undo can take back the user's own edit together with it.
- **A Remote Script can mark the steps.** With `song.begin_undo_step`
  and `song.end_undo_step` around a command, the command is one step
  of its own. A device calling the same functions through the Live
  API changed nothing.
- **Not answered:** whether a command marks the set as changed. No
  interface reads that, and quitting then raises the save dialog
  (§18.4), which suggests that any change does.

### 18.6 What Live knows in advance

Spike S7 (`Link/Live/Spikes/S7-Ahead`, 2026-12-18, on the test set).

**What can be read** (`reach.py`, each through LinkSpike and through
device A; both forms read all of these alike unless said):

- **Triggered and waiting:** the global launch quantisation, each
  clip's own, a slot's `is_triggered`, a track's `fired_slot_index`,
  a scene's `is_triggered`.
- **A scene's own tempo and signature:** `tempo` / `tempo_enabled`,
  `time_signature_numerator` / `_denominator` / `_enabled`.
- **The Arrangement:** `loop`, `loop_start`, `loop_length`, the
  locators with their names and times.
- **D17's musical data:** `root_note`, `scale_name`,
  `scale_intervals` (the device also has `scale_mode`; the script
  does not), a clip's length, loop and playing position. The notes are
  read through `get_notes_extended`, as the test set is written.
- **Not readable:** the Arrangement's tempo automation and its
  signature changes. Of the song tempo's parameter, only the
  automation's state can be read. A tempo that automation will change
  can therefore not be known in advance.

**When it is told** (`ahead.py`). LinkSpike's listeners tell each
change with Live's `time.perf_counter`, which is not the
`mach_absolute_time` of the rest. The offset between them comes from
the shortest of 40 requests (82.6 ms), so each time below is known to
within ±41 ms, or ±0.08 beat. B places each time on the beat. The test
set plays at 120 in 4/4, with a launch quantisation of one bar.

| At beat | Told | Heard (B) |
| --- | --- | --- |
| 4.99 | Command: fire scene 4 (100 bpm, 3/4) | |
| 4.96 | `is_triggered` and `fired_slot_index`: **known 3 beats (1.5 s) ahead** | |
| 7.96 | Playing; `tempo` = 100 and `signature_numerator` = 3 | 8.000: tempo 120 → 100 |
| 12.18 | Command: fire scene 1 (no tempo of its own) | |
| 12.30 | Triggered | |
| 13.94 | Playing; tempo stays 100, the signature 3/4 | (the bar of 3 at beat 14) |
| 17.35 | Command: jump to locator 3 (beat 32) | |
| – | **Nothing** | 20.000: the beat jumps to 32, at the next bar |

- **A launch is known from its command to the next quantisation
  boundary,** up to a bar. A scene's tempo and signature can be read
  with it, so a client can know the change before it is heard. Live
  itself tells the change only when it happens.
- **A jump to a locator is told by nothing until it is heard.** It
  waits for the quantisation like a launch, but no property shows it
  pending. A source must watch the beat for discontinuities, as B
  sees them.
- **The Arrangement loop can be predicted** from its start and
  length. Tempo automation cannot.

### 18.7 The cost of observing

Spike S8 (`Link/Live/Spikes/S8-Cost`, 2026-12-18, Live behind, 512
samples at 48 kHz, transport stopped). Each set is built by LinkSpike
(MIDI tracks with a 4-beat clip in every slot, two returns, Operator on
track 1), with device A on its last track. The walk reads the same
values from both forms:
- each track's name, mute, solo, volume, panning and sends;
- every device parameter;
- each slot's `has_clip`, and each clip's name and colour;
- each scene's name.

"Observe" puts a listener on each of them. The changes are driven by
AbletonOSC, the same driver for both forms (rule 10). It sets each
track's volume, panning and two sends in turn, every set a change. A
second LinkSpike connection samples Live's CPU
(`average_process_usage`, in percent) and LinkSpike's display ticks,
which Live calls on its main thread 10 times a second.

| Set | Values | Built | Walk: script / device | Observe all: script / device |
| --- | --- | --- | --- | --- |
| 8 × 8 | 452 | 1.4 s | 3.0 ms / 62 ms | 5 ms / 136 ms |
| 32 × 16 | 1,972 | 3.8 s | 11 ms / 265 ms | 18 ms / 996 ms |
| 64 × 32 | 6,820 | 19.2 s | 29 ms / 930 ms | 38 ms / **8,234 ms** |

While observing everything:

| Set | Changes a second | Live's CPU, script / device (peak) | Display ticks a second |
| --- | --- | --- | --- |
| 8 × 8 | 0 / 10 / 100 / 1,000 | 0.8 / 0.9 / 1.0 / 1.6 % (9.8) and the same for the device (7.4) | 10.0 throughout |
| 32 × 16 | the same | 0.9 / 1.0 / 1.2 / 1.9 % (8.9); device 0.9 / 0.9 / 1.2 / 1.7 % (7.9) | 9.9–10.0 |
| 64 × 32 | the same | 1.0 / 1.0 / 1.3 / 2.1 % (9.0); device 1.0 / 1.1 / 1.2 / 1.9 % (**24.7**) | 10.0 |

At 1,000 a second both forms were told 4,988 of 5,000 changes on the
two larger sets. On 8 × 8 they were told 1,600: AbletonOSC applies its
sets at each of its ticks, and Live tells a value once a tick (32
values × 10 ticks × 5 s). Below that rate, sets that left a value
unchanged are not told. No change was seen lost.

- **Observing costs Live almost nothing once it is in place,** in
  either form, up to 6,820 observed values and 1,000 changes a second.
  The device's one peak of 24.7 % is the only exception.
- **A device's walk blocks Live's main thread.** The `js` object's Live
  API runs on Live's main thread. While device A walked the 64 × 32
  set, Live made no display tick and answered nothing
  (`block.py`): Live's interface is frozen for the whole walk. The
  Remote Script does the same walk in 29 ms.
- **A device's observers outlive `forget`.** After two rounds of
  observing everything and forgetting, the device's plain walk took
  6.4 s and then 12.4 s instead of 0.93 s. A fresh copy of the device
  walked in 0.92 s again. Setting an observer's property to "" does
  not free it.
- **Meters were tried but are inconclusive** (`meters.py`,
  2026-12-19, MacBook Pro Speakers, Operator on every track, scene 1
  playing):
  - While playing, each track's `output_meter_level` read a constant
    0.742 and the master's 1.0, in front and behind. Both read 0
    after the stop.
  - The values never changed, so no listener fired, from the script
    or the device (11 and 35 meters).
  - Live's CPU rose from 4.3 % to 5.4–5.7 % on 8 tracks while the
    meters were observed, and from 8.7 % to 8.9–11.2 % on 32 tracks.
  - Whether meters move for another sound, or only when shown, is not
    known.
- **Not measured yet:** the cost of a track added in the middle with
  index names (D14), and the interface's own frame rate beyond the
  display tick.

### 18.8 What a Remote Script reaches that a device does not

Spike S9 (`Link/Live/Spikes/S9-Reach/compare.py`, 2026-12-18). The
names of Live's Python interface are read from Live itself, class by
class, through LinkSpike. The Live Object Model's names come from its
reference in Live's Max (38 classes, Live 11.2). A property's
listeners count as the property. Names that a device subclass inherits
are left out, as are `canonical_parent` and the `View` classes. The
LOM has no member that Python lacks.

**In the Python interface only:**

| Class | Names | What they give |
| --- | --- | --- |
| Song | `begin_undo_step`, `end_undo_step` | A command as one undo step (§18.5) |
| Song, Track | `get_data`, `set_data` | **Data kept in the set itself**, saved with it: a source could keep its mappings there |
| Application | `browser` | Loading devices, presets and samples, and listing the Places (used by LinkSpike to load A and B) |
| Application | `has_option`, `unavailable_features` | Options.txt and the edition's limits |
| Clip | `automation_envelope`, `create_automation_envelope` | **Automation in clips**, read and written |
| Clip, Sample | `beat_to_sample_time`, `sample_to_beat_time`, `seconds_to_sample_time` | The clip's warping, beat to sample |
| DeviceParameter | `begin_gesture`, `end_gesture`, `short_value_items` | A change recorded into automation as a touch, and short value names |
| MixerDevice | `crossfade_assignments`, `panning_modes` | The names of those values |
| SimplerDevice.View | sample start, end, loop and fades | Simpler's sample region |

**Outside the classes, only for a script** (its `ControlSurface`
framework, plan §4.2): the session highlight (the box a controller
shows on the clips), the script's own MIDI ports with MIDI mapped to
it ahead of the tracks (`receive_midi`, used for the wake), and a call
on Live's display tick.

**For a device only:** its place on a track, where it hears and plays
that track's MIDI and audio (Phase 6's analysis); Max's scheduler and
audio threads (`plugsync~`, §18.4); and the LOM's `ControlSurface`
class. Through that class a device can take a control of a running
control surface script (`grab_control`, `release_control`), have the
surface's MIDI forwarded to it (`grab_midi`), and send MIDI or sysex
through the surface's ports.

**In both:** `Application.current_dialog_message`,
`open_dialog_count` and `press_current_dialog_button`: Live's message
boxes can be read and answered.

**Not reached by either:** the Arrangement's automation (§18.6) and
the interface's selection beyond `Song.View`.

For Phase 7 (controllers), the list is:
- the session highlight and MIDI mapped ahead of the tracks, which
  only a script has;
- taking a running script's controls, which only a device has;
- data saved in the set, which only a script has.

### 18.9 At 64 samples

On 2026-12-19, on the MacBook Pro Speakers at 48 kHz, with the buffer
set to 64 samples by the owner. Live logs an output latency of
4.33 ms and an overall latency of 5.67 ms. The test set is 8 × 8, with
Live behind. Figures are median / p99 / worst.

| Measure | 512 samples (§18.2 to §18.4) | 64 samples |
| --- | --- | --- |
| B, first read of each buffer against the beat | 0.01 / 0.07 / 0.26 ms | **0.00 / 0.01 / 0.07 ms** (7,501 pairs) |
| B2, the same through `udpsend` | 0.02 / 0.17 / 8.22 ms | 0.02 / 0.05 / 0.96 ms |
| Note-on after B's time for its beat (two runs) | 12.15 ms ± 0.05 | **2.94 ms** ± 0.04 |
| A, command to change told | 4.16 / 12.49 / 14.25 ms | 2.09 / 3.14 / 3.52 ms |
| A2, command to change told | 4.06 / 5.49 / 6.08 ms | **1.65 / 2.82 / 3.35 ms** |
| A and A2, launch to triggered told | 21.6–27.2 ms | 9.8–11.8 ms |
| A and A2, the Live API's time pairs | 1.6–1.9 / 9.1–9.5 / 10.0–10.5 ms | 0.27–0.29 / 1.46–1.62 / 2.2 ms |
| LinkSpike woken, command to change told | 13.1 ms (median) | 84.1 and 55.8 ms (two runs); p99 104 ms |
| LinkSpike at its tick | 92.9 ms | 94.1 / 105.1 / 119.1 ms |
| A, A2, burst of 200 sets | 66–67 ms | 59–69 ms |

What this says:

- **The offset of the notes is one audio buffer plus about 1.6 ms.**
  From 512 to 64 samples it fell by 9.23 ms, and the buffers differ
  by 9.33 ms (448 samples). Live sends a note's MIDI one buffer after
  it computes the beat. The hub can therefore turn B's beat into the
  time of Live's MIDI from the buffer size, or measure it with a clip
  (§18.4).
- **The Live API follows the buffer.** A device's commands, launches
  and time pairs all get faster with a smaller buffer. Live applies
  them and tells them on audio buffer boundaries.
- **A Remote Script does not gain from it.** The wake reached the
  script less often in time at 64 samples (26 of 50 requests served
  by MIDI in a short check), and the job's median rose to 55–84 ms.
  The cause is not known. Its tick stays at about 94 ms.
- **The ordering of §18.3 and §18.4 holds**: the device is fastest
  for commands, and the audio thread is exact for time.

## 19. Sources in Live: the comparison

Phase 2's M5 (plan §5.5), written on 2026-12-19 from the measurements
of §18. One row per candidate. Delays are median / p99 for a command
to its change told, at 512 samples and then 64. "Told" means the
candidate's own push, unless it has none.

| Candidate | Delay, 512 | Delay, 64 | Rate (burst of 200 sets) | Time (best pairs, p99) | Reach | Cost to Live | Phase 6 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **A**: device, `js` and Node | 4.2 / 12.5 ms | 2.1 / 3.1 ms | 2,989 a second; every change told | The Live API's: 9.5 ms (512), 1.6 ms (64) | The LOM (§18.8) | Walk and observers on Live's main thread: 0.93 s and 8.2 s on 64 × 32, the interface frozen; observers outlive `forget` | On a track, where the audio is |
| **A2**: device, `js` and `udpsend` | **4.1 / 5.5 ms** | **1.7 / 2.8 ms** | 3,035 a second; every change told | As A | As A | As A; no Node process | As A |
| **B**: device, `plugsync~` stamped by an external | – (time only) | – | – | **0.07 ms (512), 0.01 ms (64)**, stamped in Live | Transport only | None seen; a build and a signature per system | The audio thread is its own |
| **B2**: device, `plugsync~` through `udpsend` | – | – | – | 0.17 ms (512), 0.05 ms (64), stamped on arrival; rare late packets (up to 13.6 ms) | Transport only | None seen; no compiled code | As A |
| **C**: Remote Script at its tick | 92.9 / 103.5 ms | 94.1 / 105.1 ms | 2,265 a second; one change told a call | The Live API's, through listeners: ~10 ms | **The most**: undo steps, set data, browser, clip automation, controllers (§18.8) | **Walk 29 ms and observers 38 ms on 64 × 32**; ~2 % CPU observing 6,820 values at 1,000 changes a second | None: no audio, no sample clock |
| **C**, woken by MIDI | 13.1 / 83.8 ms | 55.8–84.1 / 104 ms | 4,401 a second | As C | As C | As C, plus a MIDI port | None |
| **C**, request in sysex | 16.5–26.1 / 36.7 ms (no audio) | – | – | As C | As C | As C | None |
| **D1**: AbletonOSC | 92.6 ms (median) | – | 3,255 a second | As C | Its own OSC set | Walk of 88 values 852 ms | None |
| **D2**: ableton-mcp | 302.8 / 413.8 ms (answer), no push | – | 3 a second | None | Its own commands | Walk of 88 values 1.8 s | None |

**Everywhere:**
- launches and the transport leave no undo step (§18.5);
- launches and scene tempos are known up to a bar ahead, locator jumps
  are not (§18.6);
- Live sends a note's MIDI one buffer plus about 1.6 ms after the
  beat that B reports (§18.9).

**The planner's expectations, against the measurements:**

- **H1 is wrong.** A Remote Script is the slowest form for commands:
  Live hands it work only at its display tick or with incoming MIDI,
  after 13 to 100 ms. A device is served at the next audio buffer.
  The second half of H1 holds: only a script reaches the browser, the
  undo steps and a controller's ways.
- **H2 holds in part.** No external was needed to reach the Live API.
  The hop to Node costs only a tail (12.5 against 5.5 ms at p99); the
  old engine's real cost is its walk on Live's main thread (§18.7).
- **H3 holds, and more simply than expected.** Exact time comes from
  the audio thread through `plugsync~`, polled on the scheduler. An
  external stamps it in Live (B), but Max's own `udpsend` comes within
  0.05–0.17 ms at p99 (B2).
- **H4 stands**, untested: only a device is on a track and has the
  audio thread.
- **H5:**
  - A device is dropped on a track and saved with the set.
  - A Remote Script is a folder and a slot in the preferences.
  - The external would also need a build and a signature per system
    (§18.4).

### 19.1 Recommendation

**Chosen by the owner on 2026-12-19: the device alone, as
recommended; then, the same day after M9 (§20.4), the device and the
Remote Script together, which was alternative 2 below (§21).** The plan of Phase 2 is rewritten for it (its §5.6). The
device reaches the hub through a Live bridge inside the hub, over OSC
and UDP (its D24). **The specification is written** (M6, 2026-12-19):
[`Link/Specs/LiveSession.md`](../../Link/Specs/LiveSession.md) gives
the tree of `live/state`, the commands, `live/time` and the device's
OSC messages. Its session fixtures are in `Link/Specs/Fixtures/session`.
The mock's present tree is a strict subset of that tree, with the same
names and types; only the song's action `stop_clips` and the new nodes
are missing from it. **The bridge and the device are built** (M7 and
M8, 2026-12-19): §20.

**One Max for Live device as the source, in the form of A2 and B2,
with no compiled external and no Node.** The device is the only form
that does all three of these things:
- carries commands in 2–4 ms;
- gives exact musical time;
- can grow into Phase 6's analysis.

It would:
- answer commands and push changes through the Live API in `js`;
- reach the hub over Max's own `udpsend` and `udpreceive`. The hub
  would speak to it over UDP, so the protocol of the device's side is
  chosen at M6;
- send `plugsync~`'s pairs from the scheduler, taking the first of
  each audio buffer.

Its known weakness is the walk. On 64 × 32 it froze Live's interface
for 0.9 s to read the set and 8.2 s to observe it all, and its
observers are not freed. So the device would:
- observe only what clients ask for (the interest of clients, plan
  S8's fallback);
- walk in slices between Max's idle calls;
- keep its own `LiveAPI` objects, reused, never left to `forget`.

M9's budget follows from §18.7.

**A companion Remote Script, optional, later:** for what only a
script reaches (undo steps around commands, data kept in the set, the
browser, a controller's session highlight), and as a faster first
walk of a large set. It is not needed for Phase 2's own goals, and
each user would have to install it. It fits Phase 7 (controllers).

**Alternatives for the owner's choice:**

1. **The recommendation:** the device alone (A2 + B2), with the
   script left for later.
2. **The device and the Remote Script together from the start.** The
   script walks and observes the tree, and the device carries commands
   and time. The tree is cheap at every size, but there are two
   installs and two programs to keep in step.
3. **The compiled external (B) for time,** if a stamp taken in Live
   matters more than one build per system. B2's rare late packet
   (13.6 ms once) is the case for it.
4. **A Remote Script alone (C):** state with the most reach, but
   commands at 13 to 100 ms, no exact time and no Phase 6. Not
   recommended.

**Open before building** (they do not change the order of the
candidates):
- the offset against the audio heard (a loopback);
- a change made in Live's interface, timed to its telling (the bench
  times only its own commands);
- the cost of a track added in the middle (D14);
- why the woken script got slower at 64 samples;
- why the meters stay constant;
- the clean quit through the save dialog's button 0.

## 20. The source in Live: the device and the bridge

Built at Phase 2's M7 to M10 (2026-12-19), from the choice of §19.1.
The messages are specified in
[`LiveSession.md`](../../Link/Specs/LiveSession.md) §7. This section
says how the two halves are made and why.

```mermaid
flowchart LR
    subgraph Live["Ableton Live"]
        LOM["Live API"]
        subgraph Dev["Link.amxd on the master track"]
            JS["js link.js<br/>walk, observers, commands"]
            PS["metro 1 → plugsync~<br/>(scheduler, audio interrupt)"]
            US["udpsend → 47401"]
            UR["udpreceive 47402"]
        end
        LOM <--> JS
        JS --> US
        PS -->|"/link/time"| US
        UR --> JS
    end
    subgraph Hub["link-hub"]
        BR["Live bridge (live.rs)<br/>a peer inside the hub"]
        REG["registry: feeds,<br/>state store, commands"]
        BR <--> REG
    end
    US -->|"OSC over UDP"| BR
    BR -->|"welcome, interest,<br/>commands, pings"| UR
    REG <-->|"WebSocket"| C["clients"]
```

### 20.1 The bridge

**The bridge is a peer inside the hub.**
- It registers in the hub's registry as a source with no connection.
  Its frames go through the same dispatch as those of a peer that
  connects, and what the hub sends it arrives on a channel.
- The hub's handling of names, subscriptions, parts, commands
  (waiting sets, replaced sets) and removal therefore applies to it
  unchanged, and the protocol's bytes did not change.
- It is the only part that knows the device's messages. It gives ids
  and declares ancestors, so that the device names nodes by path only.
- It stamps the device's time pairs with the hub's clock on arrival;
  the device and the hub share one machine (§18.4).

- It applies the device's steps of changes in order, and holds a later
  step behind one not yet whole. A step is lost only when its slices
  stop for 1 s: one that walks 64 tracks again takes a minute (§20.4).
- It counts any message as a sign of life, the time pairs included, so
  a busy `js` is not taken for a device gone.

### 20.2 Time

**Time pairs become segments** (`TimeLine`; LiveSession §6.4):
- **Only the first pair of each of Live's bursts is a pair.** Live
  computes a buffer's signal vectors in one burst, and the device's
  metro reads `plugsync~` between them. The later vectors arrive with
  the first, with beats up to a buffer ahead (§18.4). A pair is the
  first new sample count after a gap of more than 250 µs. Once the
  buffer is known, it must also lie at the sample count where most
  bursts start, since a poll can catch a burst half done.
  - Found at M12, in Live. Taking every new sample count as a pair
    pulled the line 8.8 ms early at 512 samples (seven vectors of 64).
- The line is held at the earliest arrivals. Pairs more than 0.5 ms
  above it are dropped as late; one more than 0.1 ms below it moves
  it; a second of pairs all late by more than 0.1 ms moves it later.
  This follows the drift between the audio clock and the hub's. The
  correction threshold is 0.1 ms (M12).
- A start, a stop or a break of more than 50 ms of beat is a jump.
- **The bar origin** is counted on across a change of signature. Live
  changes the signature at a bar line, the last one at or before the
  beat where the pairs first show it, and bars go on being counted
  from the start. S7's scene of 3/4 from beat 8 puts a bar at beat 14,
  as Live does.

### 20.3 The device's walk, and what Max does to messages

**The walk** (§18.7):
- It runs in units of at most 5 ms a Task (one slot, or eight of a
  device's parameters), and sends a slice of about 3 KB at a time.
- Observers come from a pool, taken again at each walk, never left to
  `forget` (whose cost grew in A). §20.4 says why the pool is kept
  small and never cleared.
- It observes only what a client asked for, joined by the bridge from
  the subscriptions, beyond the song, the names and the source.
- What observes more (a clip added, a track's devices changed) runs in
  the next Task, not in Live's notification, where Live forbids
  changes.
- **Changes of structure** (LiveSession §4): tracks from the first
  index that changed, all locators, or a track's devices, are removed
  and walked again as one step; scenes and returns as a new snapshot.

**What Max does to messages** (M8):
- `js` reads a symbol that looks like a number as the number, and
  `udpsend` cut messages of about 5 KB.
- Texts therefore travel after a guard `:` (results' texts too, since
  M10), and the device keeps every message under 3 KB.
- Max ignores `"id N"` given as a LiveAPI's path; setting `id` works,
  but costs as much as the path (Max finds the path from the id).
- A freshly loaded device can read Live's version as 0.0.0 at its first
  bang: it reads it again at each walk.

### 20.4 The cost of the Live API, and the whole tree (M9)

**What the Live API costs a device** (M9, Live 11.3.22, 64 samples,
measured inside the device with `Date.now()` on a fresh copy, 100
repetitions):

| LiveAPI objects the device has | Change of path, then a get | Get, no change of path | Property set | New LiveAPI, then a get |
| --- | --- | --- | --- | --- |
| 0 | 0.25 ms | 0.10 ms | 0.05 ms | 0.30 ms |
| 1,000 | 0.34 ms | 0.06 ms | 0.10 ms | 0.51 ms |
| 2,000 | 0.55 ms | 0.09 ms | 0.16 ms | 0.74 ms |
| 4,000 | 0.98 ms | 0.14 ms | 0.27 ms | 1.19 ms |
| 8,000 | 2.05 ms | 0.24 ms | 0.51 ms | 2.35 ms |

- **Every change of any LiveAPI's path or property costs Live about
  0.25 µs for each LiveAPI the device has**: objects with no property
  cost as much as observers, in either follow mode. A path's length
  does not matter (a song and a clip cost about the same).
- **A LiveAPI is never freed**: there is no `freepeer`, and neither a
  cleared property nor a dropped reference frees it. A device's objects
  go only when the device is removed. A `js` reloaded (autowatch, when
  `link.js` is saved) leaves the old ones in Live: after an evening of
  reloads a get cost 3.3 ms and a clip's 15 ms. Load a fresh device
  before measuring.
- Live holds a device's objects on its main thread: `sample` of Live
  during a slow walk had two thirds of the main thread under
  `jsliveapi_setproperty` → `jsliveapi_path`.

**What the device does about it:**
- The getter is pointed again only when its path changes, and it
  follows its path (`mode` 1), so that a track inserted before what it
  last read cannot make it read the wrong object.
- An observer released keeps its property (clearing costs as much as
  pointing it, and frees nothing; its calls are ignored), and one is
  taken again, when it can be, from those of the same property, so
  that only its path changes. A second walk makes no new object and
  sets no property again.
- The pool grows only to the most values observed at once. **That
  high-water mark stays the device's cost for as long as it is
  loaded.**

**The whole tree** (`link-bench walk`, a fresh device for each size,
the set built by LinkSpike with no device on it; Live had been open
for three hours and built many sets, 1.5 GB resident):

| Set | Nodes | First walk | Second walk | Live's longest stall in the first | Display ticks a second |
| --- | --- | --- | --- | --- | --- |
| 8 × 8 | 2,760 | 1.6 s | 0.54 s | 60 ms | 9.3 |
| 32 × 16 | 8,184 | 18.0 s | 4.3 s | 365 ms | 8.4 |
| 64 × 32 | 25,784 | 88.6 s, and 351 s in a later Live | 60 to 63 s | 1.6 s, and 4.3 s | 7.5, and 4.1 |

**A track added and deleted** (D14) with the whole tree observed:

| Set | Added at the start: Live's call, the tree whole again | Deleted: Live's call, the tree whole again | Added at the end: the tree whole again |
| --- | --- | --- | --- |
| 8 × 8 | 62 ms, 0.54 s | 72 ms, 0.50 s | 0.15 s |
| 32 × 16 | 94 ms, 5.8 s | 457 ms, 5.7 s | 1.1 s |
| 64 × 32 | 156 ms, 84 s (Live held for 14 s once) | 6.5 s, 85 s | not measured: the step of the deletion before it was still being walked |

- A track deleted costs Live itself in proportion to the device's
  objects: 6.5 to 7.4 s inside Live's call on 64 × 32, even when no
  client was subscribed any more, since the pool stays.
- D14's step on 64 × 32 is a minute, since every track after the first
  is walked again at the cost above. A track at the end costs only
  itself.
- **Observing the whole 64 × 32 tree once in place** costs Live 1.8 %
  of CPU idle, 1.8 / 1.9 / 2.3 % at 10 / 100 / 1,000 changes a second
  (peak 13 %), with the display at 10 ticks a second; 4,988 of 5,000
  changes were told.

**What this means for the source:** a device can mirror the whole of a
small or a medium set (8 × 8 in 1.6 s; 32 × 16 in 18 s, with stalls of
a third of a second), but not the whole of a large one: on 64 × 32 the
walk is minutes, Live is held for seconds, and every track added or
deleted afterwards costs Live seconds. Spike S8's Remote Script walked
the same values of 64 × 32 in 29 ms and observed them in 38 ms. M9's
test was not met on 64 × 32; this is for the owner (Backlog §1).

### 20.5 Commands (M10)

Every command of LiveSession §5 was driven through the hub to the
device in Live (`link-bench commands`, 8 × 8 set, 64 samples): 35
checks, none failed. Sets were answered in 0.8 to 2.4 ms and their
effect told with the answer; the transport's in 9 to 19 ms; launches
and stops at the next bar (1.8 s at 133 a minute); a locator's jump
moved the song from beat 4 to 16. The refusals came with reasons 5, 6
and 7. The hub's switch refuses with reason 1 before the device
(`the_hubs_switch_stops_commands_to_the_device`).

| Through the hub, 8 × 8, 64 samples (M10) | Median | p99 | Worst |
| --- | --- | --- | --- |
| A change made in Live to a client | 0.94 ms | 1.39 ms | 1.46 ms |
| A client's command (set the tempo) to its change told | 2.35 ms | 3.12 ms | 3.14 ms |
| The same command to its answer | 2.65 ms | 3.33 ms | 3.37 ms |

M8 had 1.17 / 3.38 / 3.57 ms on the same set (plan §9.12); the
difference is within what a run varies.

At 512 samples (the owner's buffer, 2026-12-19, the device alone, the
editor in front): a change in Live to a client 1.60 ms median (p99
2.33); a command to its change told 6.74 ms (p99 11.51); to its answer
7.13 ms (p99 11.86). A command waits for the next audio buffer, 10.7 ms
at 48 kHz, as M5 found (§19). With the script telling the tree: §21.3.

### 20.6 Not built yet

- an offset to Live's output that holds at every buffer size: at 64
  samples the constant of 1.14 ms is 0.43 ms short (§23.2);
- a way for the device alone to observe a large set (§20.4): the
  Remote Script is the answer when it is installed (§21); the device
  alone stays for small sets.

### 20.7 What Live's time knows, and when the notes sound (M12)

**Live's buffer, from the pairs.** `adstatus` answered nothing in the
device, and the Remote Script cannot know the buffer. The bridge reads
it from the time pairs instead:
- **The buffer** is the most common step in the sample count from one
  burst's first pair to the next.
- **The sample rate** is the sample count over two seconds of hub time,
  taken as the nearest of the usual rates within 2 %.
- In Live at 512 samples on the MacBook's speakers, this gave 512 at
  48,000 Hz.
- The bridge puts both into `source/buffer` and `source/output_offset`
  where the teller says nothing (the script always, the device when
  `adstatus` fails). A value the teller does give is kept.

**The offset to Live's MIDI output** is the buffer plus 1.14 ms.
- Measured with `link-bench beats` (2026-12-19; 512 samples at 48 kHz,
  64 × 32 test set, the device and the script, release hub with its
  port open). Track 2 plays a note on every beat into the hub's own
  port; the hub stamps each on arrival. Its time is compared with the
  time that `live/time` gives for its beat.
- Three runs of 40 notes: median 11.80–11.82 ms after the beat, with
  the notes spread over 0.4 ms. That is the buffer (10.67 ms) plus
  1.14 ms.
- §18.9 found 1.6 ms against a line stamped inside Live (B), before the
  UDP path. The hub's line is drawn from the hub's arrival times, and
  the published offset is the one a client of the hub needs.
- **M12's test, with 1.14 ms:** two runs of 40 notes. Every note was
  within 0.23 ms and 0.22 ms of its beat plus the offset (median 0.07
  and 0.10 ms). **Met at 512 samples.** At 64 samples the notes come
  1.57 ms after the buffer, not 1.14, and the test is met in one run of
  two (§23.2).
- The hub of those runs was the headless one started in the
  background, whose main loop spun one core when its standard input
  was closed (a fault of Phase 1, found and fixed at M13). Run again
  at M13 with the fault fixed, same conditions: median 11.73 ms, every
  note within 0.30 ms of its beat plus the offset. The spinning core
  made no difference that matters.

**What is announced in advance** (LiveSession §6.2). The bridge
watches, besides what clients ask for:
- the song's loop, its start and length;
- the launch quantisation;
- each scene's `triggered`, tempo and signature.

It asks the teller for the scene nodes in its interest. When a scene
with a tempo or a signature of its own is triggered, the bridge
reckons its start at the next boundary of the quantisation, as the
device reckons a clip's. It then sends a frame: the current segment,
the scene's segment at its start, and the loop's jump when the
transport is inside the loop.

Measured with `link-bench ahead` (2026-12-19, same conditions; the
loop over 0–12, scene 4 of the test set at 100 in 3/4 fired just after
beat 2, quantisation one bar):

| | Announced | Ahead of it | Live's own segment against the announced time |
| --- | --- | --- | --- |
| The scene's tempo and signature at beat 4 | 28–32 ms after the fire | 877–962 ms | 0.43–0.68 ms later, bar origin the same (1) |
| The loop's jump back to 0 | With each segment | 773 ms (the last frame before it) | 0.55 ms later |

Live's own segments come about half a millisecond after what was
announced. A fresh segment, a jump or a change, starts at one pair's
arrival, not at the line of the earliest arrivals. The line's next
corrections bring it back (Backlog). Locator jumps and tempo
automation are announced by nothing, as S7 found.

## 21. The Remote Script beside the device

Built on 2026-12-19, at the owner's choice after M9 found that a
device cannot observe a large set (§20.4): "implement both remote
script and device". This is alternative 2 of §19.1. The messages are
in [`LiveSession.md`](../../Link/Specs/LiveSession.md) §7.7.

```mermaid
flowchart LR
    subgraph Live["Ableton Live"]
        PY["Live's Python API"]
        LOM["Live API (Max)"]
        subgraph Script["SonosthesiaLink (Remote Script, slot 5)"]
            SS["session.py<br/>walk, listeners, steps"]
        end
        subgraph Dev["Link.amxd on the master track"]
            JS["link.js<br/>commands; the tree only when alone"]
            PS["plugsync~ → /link/time"]
        end
        PY <--> SS
        LOM <--> JS
    end
    subgraph Hub["link-hub"]
        BR["Live bridge (live.rs)<br/>one source, two ends"]
    end
    SS -->|"tree: snapshot, changes"| BR
    BR -->|"interest, again"| SS
    JS -->|"results"| BR
    PS --> BR
    BR -->|"commands, /link/tree 0 or 1"| JS
```

### 21.1 Why two programs

Each does what the measurements of §18 and §20 say it does best:

- **The script for the tree.** Live's Python API reads a value and
  adds a listener at a small, fixed cost. A listener is freed when it
  is removed, or when Live deletes what it observes. A device's LiveAPI
  objects are never freed, and each makes every later call slower
  (§20.4).
- **The device for commands and time.** Live hands a Remote Script
  its messages only at its display tick, about every 100 ms (§18.2).
  A device is served at the next audio buffer, and only a device has
  the audio clock (`plugsync~`, §20.2).

The bridge makes them one source, with the same feeds and the same
tree. The protocol and the hub's clients did not change.
- **The teller** of the tree is the script when it is there, else the
  device.
- Commands go to the device when it is there, else to the script.
- Time comes from the device only.

Either program alone is a complete source: the device as M8 to M10
built it, and the script with commands at its tick and no `live/time`.

### 21.2 How the script works

`Link/Live/Script/SonosthesiaLink`:
- `surface.py` is the control surface. It holds a UDP socket on
  `127.0.0.1:47403`, read without blocking at each display tick.
- `session.py` is the session itself. It imports nothing of Live, so
  its tests run it on a fake Live built from the session fixtures
  (`tests/fake_live.py`).
- `osc.py` encodes and decodes OSC.

How the session works:
- **It walks as the device does** and emits the same records, in the
  same order. Its snapshot of each fixture is the fixture's tree, apart
  from `source` and the ids.
- **It sends from inside Live's notification.** A listener's change
  leaves as a step of changes at once, so a change made in Live does
  not wait for the tick.
- **A track added or deleted** is walked again from the first index
  that changed, in that notification, as one step (LiveSession §4). It
  adds and removes listeners inside the notification; Live 11.3.22
  allowed it, with no error in its log.
- **A walk runs at most 40 ms at a time, then waits for the next
  tick.** Changes it observes meanwhile go as later steps of the same
  generation, which the bridge holds until the snapshot is whole
  (LiveSession §7.3). A change of structure during a walk starts the
  whole walk again.
- **Its messages are up to 7,000 bytes**, under macOS's 9,216 on the
  loopback; Max's 5 KB limit does not apply to it.
- **No listener on a clip's length.** Live has none, so the length is
  told again with the loop's start, end and looping. The device's
  `watch` of `length` never fired.
- **Ids** are `_live_ptr`, Live's own identity of the object; the
  LOM's ids are Max's.
- **`/link/reload`**, sent to its port, reloads `osc.py` and
  `session.py` from disk without starting Live again. It is for work on
  the script; `surface.py` still needs Live started again (§18.1).

Installed by a symbolic link in the User Library's `Remote Scripts`,
and chosen in control-surface slot 5 with no input and no output,
written into `Preferences.cfg` with Live closed (§18.1).

### 21.3 What it measured

**Set-up:** Live 11.3.22, 512 samples at 48 kHz on MacBook Pro
Speakers (the owner's buffer of 2026-12-19), Live started again that
morning. The test sets were built by LinkSpike, with a fresh device on
the master track for each size, told not to walk. `link-bench walk`
was run as at M9, the editor in front.

| Set | Nodes | First walk, to the client | Second | Live held (log) | LinkSpike's longest wait meanwhile | Display ticks a second |
| --- | --- | --- | --- | --- | --- | --- |
| 8 × 8 | 2,754 | 125 ms | 79 ms | | 40 ms | |
| 32 × 16 | 8,178 | 161 ms | 180 ms | | 40 ms | 10.1 |
| 64 × 32, in one go | 25,778 | 363 ms | 358 ms | 107 ms walking and 63 ms sending, in one block | 114 ms | 7.5 |
| 64 × 32, 40 ms at a time | 25,778 | 338 ms | 381 ms | 169 ms over 232 ms, in four stretches | 45 ms | 10.1 |

- LinkSpike answers at its own tick, so 40 ms is its usual wait, with
  nothing walking.
- The first 64 × 32 run walked in one go and held Live 170 ms. The walk
  was then given its budget, and the second run of that row is with it.

**D14** (a track added at the start and deleted, with the whole tree
observed):

| Set | Added at the start: Live's call, the tree whole again | Deleted: Live's call, the tree whole again | Added at the end: whole again |
| --- | --- | --- | --- |
| 8 × 8 | 71 ms, 87 ms | 60 ms, 78 ms | 75 ms |
| 32 × 16 | 102 ms, 166 ms | 87 ms, 164 ms | 102 ms |
| 64 × 32, 40 ms at a time | 146 ms, 607 ms | 129 ms, 599 ms | 152 ms |

**Observing the whole 64 × 32 tree** (13,608 listeners), Live's CPU as
LinkSpike reads it:

| Changes a second | 0 | 10 | 100 | 1,000 |
| --- | --- | --- | --- | --- |
| Live's CPU (peak) | 2.6 % (3.5) | 2.6 % (5.4) | 2.7 % (6.9) | 3.0 % (11.8) |

Nothing observed, the same Live: 2.54 % (20 reads). Observing
everything therefore costs Live about 0.1 % at rest and 0.5 % at 1,000
changes a second; 4,988 of 5,000 changes were told.

**Against the device alone** (§20.4). The device's figures were taken
at 64 samples in a Live open three hours, these at 512 in a fresh one.
The CPU figures are therefore not compared; the times differ by far
more than those conditions could explain:

| 64 × 32 | Device alone | Script with the device |
| --- | --- | --- |
| The whole tree to a client | 88.6 s (351 s in a later run) | 0.34 s |
| Live's longest stall meanwhile | 1.6 s (4.3 s) | about 40 ms |
| A track added at the start, the tree whole again | 84 s | 0.61 s |
| A track deleted, Live's own call | 6.5 s | 0.13 s |

**Commands and delays**, 8 × 8, 512 samples, the script telling the
tree. `link-bench commands`: 35 checks, none failed. `link-bench
device -n 100`, a run with Live in front, then one with the editor:

| Through the hub | Device alone, editor in front | With the script, Live in front | With the script, editor in front |
| --- | --- | --- | --- |
| A change made in Live to a client | 1.60 ms | 1.41 ms | 1.50 ms |
| A command to its change told | 6.74 ms | 10.60 ms | 8.25 ms |
| The same command to its answer | 7.13 ms | 11.08 ms | 8.74 ms |
| The whole 8 × 8 tree to a client | 669 ms | 131 ms | 144 ms |

The answer comes from the device in every column, and its spread
matches that of the change told. The script plays no part in that
path, and a wait for the next of 10.7 ms buffers spans 0 to 10.7 ms.
So the three columns differ by what a run varies at 512 samples. A
change in Live reaches a client from the script's listener as fast as
from the device's observer.

### 21.4 What it costs, and what is open

- **Each user installs the script**: a folder in the User Library
  and a choice in Live's preferences, beside the device on the master
  track. Without the script the device works alone, and a large set
  then costs what §20.4 says.
- **The device's choice of a part** (`source/part`) does not reach the
  script, which publishes `all`; clients' interest still narrows it.
- **Commands through the script alone** (no device) are built and
  tested on the fake, not measured in Live; they wait for its tick.
- A device that walked before the script came keeps its LiveAPI
  objects until it is removed; the bridge tells it not to walk as soon
  as the script says hello.

## 22. A clip's notes (M13)

A clip's `notes` node (LiveSession §3.3) holds five numbers a note
(pitch, start and duration in beats of the clip, velocity, muted),
sorted by start then pitch, **while the clip plays or is triggered**,
and nothing otherwise. It is only on slots with a clip on a MIDI
track. The script, the device and the mock publish it the same way,
and the session fixtures hold it.

**Why only while it can sound.** The large test set has 2,048 clips.
Every note of every clip in the snapshot would make it several times
larger, and an observer on every clip's notes would add 2,048 to the
16,000 listeners that the script already holds (§21.3). A client that
shows what is about to play gets the notes when the clip is triggered,
a quantum ahead of its `start_beat`, which is when it needs them. The
listener on a clip's notes is added with the clip, and a change is
told only while the clip is active.

**Why a single value, and a cap.** One `floats` value keeps a clip's
notes in one record: a client reads them whole, never half updated.
The limit is the message:

| Teller | Its limit | Most notes | One record at the most |
| --- | --- | --- | --- |
| Script | A datagram of 9,216 bytes (macOS's `net.inet.udp.maxdgram`); its slices stay under 7,000 | 256 | about 5.3 KB |
| Device | Max's `udpsend` cut messages of about 5 KB (M8); its slices stay under 3,000 | 128 | about 2.7 KB |

A clip with more notes gives its first by start. Both tellers now
start a new slice **before** a record that would take the slice past
its limit; before M13 a slice was flushed only after it passed, which
a record of 5 KB could have taken past the datagram. On the fake, a
4 × 4 set of 1,000-note clips gave records of 5,295 bytes and slices
of at most 7,016.

**Live's call.** `get_notes_extended(0, 128, -16384, 32768)` covers
every pitch and every time: a clip's notes may start before its
start marker. Live 11.3.22 accepted the negative start. From Python it
gives `MidiNote` objects; from Max's `js` it gives a JSON text, which
the device parses. Live gives the notes in no promised order, so both
tellers sort them.

**Checked in Live** (2026-12-19; Live 11.3.22, 512 samples at 48 kHz,
the 64 × 32 test set, the device and the script, the script telling
the tree): clip 0 of track 0 launched gave its four notes to a client
of the hub, and stopped gave nothing. A note added to it while it
played (LinkSpike's `set_notes`) was told sorted into place, and its
removal was told too. The device's notes are tested on its fake only:
with the script present, the device tells no tree in Live.

**A client placing the notes in time** (Phase 2 scene 3, `LinkClipNotes`
in the demos) needs three things the tree gives and one it does not:
the notes, the clip's loop, the beat it started at (its `start_beat`,
seen while it was triggered) and the beat that sounds now, the
clock's beat less `source/output_offset` in beats. What it lacks is
where a clip was when the client joined while it played (LiveSession
§9, point 9): the scene then counts from the moment it saw the clip
play. It also takes a clip to start at its loop's start, since the
start marker is not published. Against the mock, a chord triggered for
beat 8 lit at beat 8.006 and 8.016 as the scene computed it, in Edit
Mode at 60 Hz (M14).


## 23. The delays through Live (M15)

What Phase 1 measured against the mock (§7.1), measured again with
Live as the source. Every figure is from one machine: the Apple M3
Pro, macOS 15, Live 11.3.22 on the 64 × 32 test set with the device on
the master track and the Remote Script telling the tree, the release
hub (`--inputs "Link Hub" --outputs "Link Hub"`), MacBook Pro Speakers
at 48 kHz. Live was behind the editor unless said.

### 23.1 At 512 samples (2026-12-19)

| What | How | Samples | Median | p99 | Worst |
| --- | --- | --- | --- | --- | --- |
| A change made in Live to a client | `link-bench device -n 200` | 200 | 1.54 ms | 2.58 ms | 3.01 ms |
| A command (the tempo) to its answer | The same | 200 | 10.19 ms | 13.89 ms | 13.98 ms |
| A command to its change told | The same | 200 | 9.59 ms | 13.23 ms | 13.27 ms |
| The whole tree (27,826 nodes) to a client | The same | 1 | 657 ms | | |
| A command to its effect (`tracks/0/mute` toggled, seen in the client's mirror) | `M15_TheDelaysThroughLive`: scene 4 (Phase 2) stepped at 60 Hz in real time, in Edit Mode, 30 s | 31 | 17.51 ms | 17.95 ms | 17.95 ms |
| The loop: a note from the client, through the hub's port, track 64 of the set monitoring it and sending it back to the hub's port | The same | 122 sent, 122 back | 6.32 ms | 12.55 ms | 12.56 ms |
| Round trip to the hub | The same | | 0.35 ms | 0.88 ms | 0.88 ms |
| Age at arrival | The same | | 0.21 ms | 0.98 ms | |
| Age when read by the frame | The same | | 11.29 ms | 15.69 ms | |
| A note on Live's beat, at the hub, against `live/time` plus the published offset | `link-bench beats`, 40 notes (§20.7) | 40 | 11.73 ms after the beat | | within 0.30 ms of the offset |

`link-bench commands` passed its 35 checks on the 64 × 32 set.

- **Commands wait for Live's audio buffer.** The answer and the change
  told spread over one buffer (10.7 ms), as at 8 × 8 (§21.3).
- **The effect seen by a scene is counted in frames.** The scene sends
  in one frame and reads the state in the next, so a command to its
  effect is a frame (16.7 ms) and the read, whatever the buffer: 17.5 ms
  here, 17.3 ms at 64 samples (§23.2). The bench's command to its
  change told is the delay of the path itself.
- **The loop through Live** is a note in and out of a track, so it
  waits for one buffer on the way in at most (6.3 ms at the median,
  12.6 at worst). Phase 1 had no loop to measure.
- **The size of the set barely shows.** A change in Live reached a
  client in 1.54 ms on 64 × 32 against 1.50 ms on 8 × 8 (§21.3); only
  the whole tree takes longer, 657 ms against 144 ms.
- **Live's cost** at the three sizes is §21.3's: the script's walk and
  the observers of the whole 64 × 32 tree cost Live about 0.1 % of its
  CPU at rest and 0.5 % at 1,000 changes a second. The device alone at
  the three sizes was measured at 64 samples only (§20.4).

**Allocation in Unity with Live** (`M14_AllocationInPlayMode` with
`LINK_LIVE_HUB`, Play Mode, 20 s a phase, *GC Allocated In Frame* on
every thread; the set playing its first scene, track 2 sending its
notes to the hub's port):

| Phase | Frames | Median a frame | Average | Most |
| --- | --- | --- | --- | --- |
| Without Link | 1,191 | 290 B | 324 B | 29,723 B |
| Connected, an input on `midi/in/*` (80 messages) and a clock on `live/time` (89 beats) | 1,191 | 290 B | 354 B | 29,947 B |
| And a mirror of `live/state` (27,826 nodes, none changed in the window) | 1,189 | 290 B | 331 B | 30,271 B |

The median is the Editor's own in every phase, and the averages are
within what the Editor's other threads vary: events and time from Live
allocate nothing, as from the mock (§7.1). The 27,826-node mirror
costs nothing while no value changes; a changing value costs what
§7.1 says.

### 23.2 At 64 samples (2026-12-19)

The same conditions, the buffer at 64 samples (1.33 ms) by the owner.

| What | How | Samples | Median | p99 | Worst |
| --- | --- | --- | --- | --- | --- |
| A change made in Live to a client | `link-bench device -n 200` | 200 | 0.90 ms | 1.66 ms | 5.24 ms |
| A command (the tempo) to its answer | The same | 200 | 2.67 ms | 3.74 ms | 3.91 ms |
| A command to its change told | The same | 200 | 2.40 ms | 3.51 ms | 3.75 ms |
| The whole tree (27,826 nodes) to a client | The same | 1 | 570 ms | | |
| A command to its effect, seen by the scene | `M15_TheDelaysThroughLive`, as at 512 | 31 | 17.26 ms | 17.51 ms | 17.51 ms |
| The loop through track 64 | The same | 124 sent, 124 back | 2.47 ms | 3.39 ms | 3.84 ms |
| Round trip to the hub | The same | 134 | 0.20 ms | 9.82 ms | 9.82 ms |
| Age at arrival | The same | 236 | 0.11 ms | 1.87 ms | |
| A note on Live's beat, at the hub, after `live/time`'s beat | `link-bench beats`, two runs of 40 notes | 80 | 2.92 and 2.88 ms | | spread 0.12 and 0.09 ms |

`link-bench commands` passed its 35 checks; sets were answered in 2.0
to 2.9 ms.

**What the buffer changes.** Commands and the loop wait for the next
buffer, so they shrink with it: a command to its answer from 10.19 to
2.67 ms, the loop from 6.32 to 2.47 ms. A change made in Live does not
wait for a buffer (1.54 against 0.90 ms: Live's own tick, then the
script's or device's message). What a scene sees stays a frame long.

**The offset to Live's output at 64 samples is not the buffer plus
1.14 ms.** Notes reach the hub 2.90 ms after their beat, which is the
buffer (1.33 ms) plus 1.57 ms, where at 512 samples it was the buffer
plus 1.06 to 1.15 ms. The bridge publishes 2.47 ms, so every note lands
about 0.43 ms after the published time, steadily (the spread is
0.1 ms). M12's test (every note within 0.5 ms) was met in one run
(worst 0.45 ms) and missed in the other (worst 0.52 ms). Two buffer
sizes do not say how the constant varies with the buffer: the sizes
between are not measured ([Backlog](Backlog.md)). The constant is
unchanged.

## 24. Control channels through the hub (Phase 3)

Built by [Phase 3](Done/Phase3-ChannelsAndRouting.md) (M2 to M14,
2026-12-19). The channels and routes in the hub (§24.1 to §24.4), the
client and the bridge (§24.5), the hub seen from a scene (§24.6), the
window (§24.7), routes in scenes (§24.8), notes from contacts (§24.9)
and the measurements (§24.10).

```mermaid
flowchart LR
    subgraph A["Peer A"]
        AR[("pad<br/>readable")]
    end
    subgraph H["Hub"]
        RL["A's reading thread:<br/>streams frames"]
        CH["ChannelHub<br/>(its own lock)"]
        T["StreamTable of pad:<br/>last values per stream"]
        R["RouteRun:<br/>admit, limit, mapping"]
        RT["link-routes thread:<br/>sets held by a rate"]
        HS["link-hub-state thread:<br/>hub/state, session file"]
        RL --> CH --> T --> R
        RT --> R
    end
    subgraph B["Peer B"]
        BW[("lights<br/>writable")]
    end
    AR -- "streams, as demanded" --> RL
    CH -- "demand" --> AR
    R -- "streams, queued at once" --> BW
```

### 24.1 The protocol, version 0.2

[`Protocol.md`](../../Link/Specs/Protocol.md) §16 and
[`Channels.md`](../../Link/Specs/Channels.md). Everything was added
by the rules of the protocol's §5, and the fixtures of 0.1 are
unchanged. What differs from the plan's draft, and why:

- **Each field of a record carries the count of its floats.** A
  receiver reads and skips a record without the schema, so a reader
  that lost a description, or a field of a later version, never
  misreads what follows. One byte a field.
- **A frame of its own to withdraw a feed** (`0x25`): a scene that
  stops sharing a channel, or changes its schema, needs to take its
  feed away without leaving; 0.1 had no way.
- **A declaration refused** for another reason than a taken name is
  answered with an entry of id 0 and the flag Removed, so a client
  shows why its channel is not shared.
- **A demand carries the sequence number 0** and is not counted, as
  feed switched is, since it is about a feed and not on it.
- **A reader of 0.1** given a feed list with a channel feed keeps the
  entry and binds nothing to it: the Rust reader reads the kind as a
  number, and the C# client of 0.1 binds a sink only to a feed of its
  own kind. A test of `link-protocol` reads the 0.2 frames as 0.1 did.

### 24.2 The engine: `link-channels`

A crate with no input, output or thread, tested on the fixtures alone
as `link-protocol` is:

- **`Schema`**: fields with their offsets in a row of floats, from a
  description or from JSON, and the four schemas that travel
  (`Channels.md` §2).
- **`StreamTable`**: for each stream number, its begin and the last
  value of every field. Slots and rows are made once and reused.
- **`CompiledMapping`**: an assignment for each destination field,
  worked out once when a route binds (sources resolved to offsets,
  curves to their points); a default copy for each destination field
  of the same name and type that has no assignment. An assignment that
  cannot be read or whose kind is unknown is an error on that
  assignment alone.
- **`RouteRun`**: one route between one source feed and one
  destination feed: admission at the begin, the limit with *refuse*
  or *steal oldest*, the hub's numbers for destination streams, sets
  sent only for fields whose value changed, a rate that keeps the
  latest value and sends it when the interval has passed, and the
  waiting sets of a stream before its end. It counts what it refused,
  stole, did not admit and held back.
- **`bind`**: a route against the channels shared now, with the
  errors of `Channels.md` §7, `*` owners included; each end saved
  with its schema, so an incompatible field is named.

Records are read in place (`StreamsReader`) and written into a
reusable buffer (`StreamsWriter`, `OutFrame`): once a route is bound,
a record allocates nothing. A frame for the destination is one
allocation, the WebSocket frame queued for its owner. A counting
allocator checks this (`channels/tests/allocation.rs`): no allocation
in 20 cycles of 32 streams, each begun, moved 20 times and ended,
through a mapping of six fields, with no rate and with a rate of 30.

The fixtures cover every kind of mapping, curve, modulation op and
step, components read and written, `when`, and sessions bound against
a client that is absent, present, or present with a channel changed
since the session was saved (a field gone, a field retyped), with
assignments that cannot be read or are of a kind not known. Each was
written by hand from `Channels.md` before the engine was run on it.

### 24.3 In the hub

- **A lock of its own.** Channel feeds, routes and the hub session are
  in `ChannelHub`, behind a mutex that the MIDI path never takes. A
  frame of streams is read on its peer's thread with that lock alone;
  a route works out its records and queues the destination's frame
  before the lock is released. The registry's lock and this one are
  never held together: a declaration takes the registry's, then this
  one, each in turn. So no MIDI message waits while a mapping is
  worked out (plan rule 6). Spike S3 measured it (below).
- **The feed in two places.** The registry holds the channel feed as
  it holds any feed (its id, name, flags, publisher), so feed lists,
  switches and removal work as before. `ChannelHub` holds its
  description, schema, demand, table and counters.
- **Demand.** For each readable channel of a peer: wanted while it is
  on and a bound route reads it or the window watches it; its mask is
  the union of the fields the routes read (mapping and admission),
  every field while watched; its rate the channel's setting. A demand
  is sent at the declaration, and whenever it changes. A channel no
  longer wanted forgets its streams in flight.
- **Loss.** A gap in a channel feed's sequence numbers, the feed
  switched off, its withdrawal or its owner leaving ends each stream
  it carried through every route, with the reason *source lost*. A
  route whose ends change ends its streams with *reset*; a mapping
  changed while streams pass applies to the next sets. A route keeps
  the counts of the runs it no longer has (a destination that left, a
  route whose ends changed), so that its counters never go back (plan
  rule 7).
- **The schemas a route keeps.** An end made with no schema (a route
  made by command, as the window does) takes the schema of the channel
  it finds, each end on its own, so that a route whose other end is
  missing still shows the one that is there. A schema an end already
  has is never replaced: the errors of a channel that changed since
  are told against it, field by field.
- **A rate's timer.** The thread `link-routes` sends what routes held
  back for their rate, every millisecond while something waits and
  every four otherwise.
- **`hub/state`.** A state feed of the hub's own, publisher 0. The
  thread `link-hub-state` builds the tree of `Channels.md` §4 ten
  times a second from the registry and from `ChannelHub`, each locked
  in turn, and sends only what changed (`TreeWriter`); counts of
  streams are told every third pass. It refuses commands with *hub/state
  is read-only*.
- **A peer's kind and description** are kept on its entry, shown in
  the summary and in `hub/state`. The Live bridge describes the Live
  it speaks for (`product`, its version, which of the device and the
  script tells the tree); the mock and the probe say they are tools.
- **The hub session.** The present one is kept in
  `hub-session.json` beside `hub.json`, written by the state thread
  when it changed (never under the lock), and read at start; the
  headless hub and the application take `--hub-session` with a path
  or a session's name, and the headless hub `--no-session` to neither
  read nor keep it. Sessions as files are kept in a folder of their
  own, `Link/Sessions` in the repository (`HubSettings::sessions_dir`:
  `LINK_SESSIONS` if set, else that folder when the hub runs where it
  was built, else `Sessions` beside `hub.json`). A name given to
  `--hub-session` is found there, and the window's *Open…* and *Save
  as…* show the system's file dialog there (the Tauri dialog plugin,
  called from the hub's side, so the page asks for no path); *Save
  as…* ends the name `.hubsession.json`. The present session notes the file it was
  last opened from or saved to (`file`), which the hub takes out when
  it reads it at start, so that a session saved later does not carry
  it. Loading ends the streams of the routes it replaces; a route
  that cannot bind keeps its errors until its cause goes (a client
  that connects later binds it).
- **The test pattern** also plays strokes on `channel/hub/testPattern`,
  a `touch` channel of the hub's own: one every two seconds, forty
  sets a second.

**What S3 asked**, whether routes worked out on a reading thread and
the timer of a route's rate move the hub delay of a MIDI message, and
what one record costs through a mapping of six fields: they do not
move it, and a record costs well under a microsecond. Notes were
played one a millisecond to a subscribed peer while a second peer
streamed a channel of six fields, a set of four of them for every
stream each 10 ms, through a route of six assignments (constant, copy,
remap, modulation, a power curve stepped to a scale, a final remap)
into a third (`core/tests/s3_routes.rs`, release, on the Mac, two
runs):

| Load | Records a second | Hub delay of a note: median | p99 | Worst of 3000 |
| --- | --- | --- | --- | --- |
| No route | 0 | 14 µs | 17–18 µs | 22–25 µs |
| 16 streams, no rate | 1,600 | 12 µs | 20 µs | 64–69 µs |
| 16 streams, rate 30 | 1,600 | 11–12 µs | 19–20 µs | 53–109 µs |
| 100 streams, no rate | 10,000 | 11 µs | 18–19 µs | 67–328 µs |
| 100 streams, rate 30 | 10,000 | 12 µs | 17 µs | 24–82 µs |

The median and the 99th percentile do not move. The worst single note
of 3000 rises by up to a third of a millisecond, with the test's other
two peers and their threads running on the same machine; which load
gives the worst changes from one run to the next. So routes keep their lock and run on the
reading thread of their source, and the rate's timer on a thread of
its own, as built; the fallback (a thread for routes) is not needed.
In the engine alone (`channels/tests/allocation.rs`, release), a
record through the same mapping, encoding included, costs 0.26 µs
when a frame carries 100 streams, 0.45 µs at 16 and 0.62 µs at one,
and the frames carry 22 to 51 bytes a record.

### 24.4 The probe

`link-probe` shares channels that a script plays (`--share
touch:pad`, `pointer`, `collision`), takes channels the hub writes
(`--take lights:guest`) and prints each record with its delay, and
prints each demand. What it sends follows the owner's rules of
Protocol §16.3; it is the first implementation of them, before the
Unity bridge's. A loop from its `touch` channel back to its own
`lights` channel through the hub, on this Mac in a debug build,
arrived 10 to 15 ms after it was written; that includes the probe's
own 10 ms between two reads, and is not a measurement (M13 measures).

### 24.5 The Unity client and the bridge

In the client's core (`com.sonosthesia.link`, which still refers to
the MIDI core alone), a **channel feed** (`LinkChannelFeed`) knows
nothing of Control Channels: a description is names, types and modes,
a record a number, a time on the hub clock and spans of floats.

- **Sharing.** `LinkClient.ShareChannel` declares a channel after each
  welcome, under `channel/<client name>/<channel>`; a refusal, a name
  another peer of the same name holds, or a description that cannot be
  read is a problem on the feed, never an exception. Disposing a feed
  withdraws it. The hello says the peer is an engine; `SetDescription`
  keeps the pairs, sent after each welcome and when they change.
- **Out.** The owner writes a frame in place (`BeginFrame`, `Record`,
  `Field`, `Send`); the client puts in the feed's id and next sequence
  number as it sends. Nothing is sent while the feed is not shared.
- **In.** Streams frames are read on the receiving thread into one of
  two batches made at set-up, as events are: records with their times
  and fields, taken whole on the main thread (`TakeIncoming`). A gap
  in the sequence numbers, the feed switched off or the connection
  lost adds one *lost* record, which ends every stream the hub wrote.
- **Demand** is kept on the feed (wanted, rate, mask, a version that
  changes with it) and read by the owner at each step.

`LinkConnection` describes the scene: the engine and its version, the
mode (editor, play mode, build), the build's kind, platform, system,
device, product and its version, the scene it is in (the active one
for a connection kept across loads), the host and the client, then the
scene's own pairs (`xr`, for example), sent again when that scene or
the mode changes. The check is two comparisons a frame. The connection
names its own scene rather than the active one so that a scene opened
beside others, as the scene tests open them, is named right.

The **bridge** is a package of its own, `com.sonosthesia.link.channels`
(assembly `Sonosthesia.Link.Channels`), which refers to the Link
client and the channels core and changes neither. `LinkChannelShares`
has a row per channel; each row that resolves is a `LinkChannelShare`:

- **Out** (readable), a listener of the channel. A begin and an end
  are written with the time of the event on the hub clock (the
  channel's time moved by the difference of the two clocks at that
  moment). A begin carries the demanded fixed and changing fields, an
  end the demanded final ones. At each step the demanded changing
  fields of each stream are compared with what was last sent, and the
  differences go as one set a stream, in one frame for the step.
  Admission was decided by the channel before any listener heard of
  the stream, so a refused stream never travels.
- **The rate** is the most frames with sets in any second: the next
  frame with sets may go one period after the last, or one period
  after now when the stream was quiet longer than that, so no burst
  follows a pause. Simulated at 60, 90 and 144 steps a second against
  rates of 30 to 100, it never put more than the rate into a
  one-second window and used all of it; a rule that waited one period
  from each send used as little as 72 of 100 at 144 steps. A held
  value is not lost: it differs from what was sent, so it goes at the
  next frame allowed, or as a set just before the stream's end.
- **A new demand.** Wanted again, the streams in flight begin at once
  with their present values; a wider mask sends every asked field
  again; not wanted, what was sent is forgotten.
- **In** (writable), in `Update`, before the channel hub steps: a
  begin through a writer at the offset of its time (0 when more than a
  second old), sets, an end with its reason. A stream the channel
  refused, or stole, is counted, and what follows for it dropped. A
  lost record ends them all with *source lost*.
- **Both.** The streams the share's own writer began are remembered
  until they end, and are not sent back (D5).

**What S1 asked**, whether a package outside Control Channels can do
this through the public interface alone: yes. The listener's events
in time order, `ActiveStrands`, a strand's values and times, the
schema's fields with their offsets, a writer with offsets and
`IsLive` were enough; nothing was missing, and no allocation is made
once the tables are at the channel's size. Its second question, an
operation that writes a pitched channel, waits for M10.

**What S2 measured** (`LinkChannelSharesPerformanceTests` in Unity, a
debug build of the scripts in the Editor; `s2_streams` in
`link-hub-core`, release; Apple M3 Pro), with every changing field of
every stream changed at every step, 100 steps a second:

| Streams of `touch` | Fields demanded | Bridge, a step | Bytes a frame | Hub, a frame into its table | Hub, through a route |
| --- | --- | --- | --- | --- | --- |
| 10 | every one | 27 µs | 1,316 | 1.0 µs | 5.1 µs |
| 10 | six | 14 µs | 516 | 0.3 µs | 3.4 µs |
| 100 | every one | 284 µs | 13,016 (1.3 MB/s) | 10 µs | 51 µs |
| 100 | six | 135 µs | 5,016 | 3.2 µs | 34 µs |

The bytes counted on the two sides agree. None of it allocates. The
cost on Unity's side is the comparison and the writing, about 2.8 µs
a stream a step with every field and half that with six; the hub's,
through a route, is a fifth of it. The cap of 100 frames a second stays the
default: a scene of a hundred touches is not usual, and its cost is
the scene's to choose with the rate of its channel.

### 24.6 The hub seen from a scene

What a scene shows of the hub is read from `hub/state` alone, the
read-only state feed every peer may subscribe to (Channels.md §4), so
a scene cannot change the hub (rule 11 of the plan) and needs no
command to show it.

```mermaid
classDiagram
    class LinkHubView {
        Peers, Routes, NoteOutputs, HubChannels
        Revision
        Changed
    }
    class LinkHubDirectory {
        View
        Revision
        Changed
    }
    class LinkHubPanel {
        Bind(root)
        Refresh()
    }
    class LinkPeerObjects {
        Refresh()
        MarkerOf(peer)
    }
    class LinkPeerMarker {
        Show(peer)
        ChannelPosition(channel)
    }
    LinkHubDirectory --> LinkHubView : makes, on its connection's client
    LinkHubPanel --> LinkHubDirectory : reads
    LinkPeerObjects --> LinkHubDirectory : reads
    LinkPeerObjects --> "*" LinkPeerMarker : pools, by peer
```

- **The model**, `LinkHubView` in the client's core, subscribes to
  `hub/state` and makes its lists again only once a frame of the feed
  has been applied and something in it changed, or when the client's
  own peer number changed (a reconnection), and then raises
  `Changed`. Peers are sorted by number; the client's own is marked,
  and its description summarised in one line (product, engine, mode,
  platform, `xr`). `LinkHubDirectory`, in the Unity assembly, holds a
  view on its connection's client.
- **The panel**, `LinkHubPanel` in a new assembly of the package,
  `Sonosthesia.Link.UI` (it refers to the core and the Unity assembly
  only, so the package still refers to the MIDI core alone): one UI
  Toolkit document, `LinkHubPanel.uxml`, one style sheet and a theme,
  drawn by a `PanelRenderer` on the screen or in the world. Its rows
  are made again when the directory's revision or the connection's
  state changes, its line of delays when a median changes; nothing
  otherwise. On the screen it is a column at the right
  (`link-panel--screen`, set when the panel settings draw on the
  screen); in the world it fills its quad at one pixel a millimetre.
  It is read-only, so it needs no pointer and no collider.
- **The objects**, `LinkPeerObjects`: one pooled `LinkPeerMarker` a
  peer, from a prefab the scene gives, in a row or an arc around the
  hub's own marker, each facing the way the component does so that its
  label reads from the front; a ball coloured by kind, a disc under
  this scene, a cube a channel coloured by its access and lit while it
  is wanted or carries streams, and a curve for each bound route
  between the channels it joins (a ring for a channel routed back to
  itself; an owner `*` joins every peer with a channel of that name).
- **When the panel can be seen.** The renderer gives the panel its
  document through its reload callback, which UI Toolkit calls in its
  own update. That update runs in Play Mode and while the Editor is in
  front; in Edit Mode with the Editor behind, as the command line runs
  the tests, it does not run, the panel has no document and
  `camera.Render()` draws no world panel. The scene tests in Edit Mode
  therefore bind a copy of the document themselves, and the captures
  are made in Play Mode (`LinkPhase3PlayTests`).

**What S5 asked**, whether one document made by the builder shows the
directory on the screen and on a panel in the world, readable from a
metre, and refreshed without allocating while nothing changes: yes.
The same document is drawn in scene 1 on a world panel of 1 m by
1.1 m and in scene 2 as a column on the screen; captured in Play Mode
from a metre at a field of view of 90 degrees, as a headset sees it,
its smallest text (14 to 20 pixels, as many millimetres) reads
clearly. Measured in Play Mode in the Editor on the Mac
(`Temp/LinkScenes/S5.txt`):

| What | Time | Allocated |
| --- | --- | --- |
| 200 refreshes of the panel and the objects, nothing changed | | 0 bytes |
| The rows made again, 4 peers and a route | 0.48 ms | 38.9 KB |
| The objects made again, the same | 0.50 ms | 2.4 KB |

The rows are made again whole. The hub writes `hub/state` ten times a
second and its counts (streams of a channel or a route) four times at
most, so while streams flow the rows are made again up to four times a
second: about 2 ms and 156 KB of garbage a second with four peers.
That is acceptable on a desktop; for a headset, updating the counts in
place and making rows only when the peers, channels or routes change
is in the Backlog (§5). A headset would also need the panel's
settings to allow a pointer if the panel ever became editable; read
only, it needs nothing more than a world-space panel.

### 24.7 The hub's window in tabs

The window (`Link/Hub/app/src`) is made with Preact, through `htm`'s
tagged templates so that the build has no JSX step (D26 of the plan).
Above the tabs, on every one, a bar holds the hub session: its name
(sent when the field is left), its file or "not saved yet", *New*,
*Open…* and *Save as…* (the system's file dialog, in the sessions
folder; until 2026-12-19 a path typed in a field), *Save*, and the count of the session's errors, which opens their
list with the route each belongs to. The tabs are *Hub*, *Channels*,
*Routes* and *Notes*.

- **Hub** is the page the window showed before, made from the same
  functions of a summary (`view.ts`), with the peers' table now a
  component: each peer gains its kind (engine, workstation, tool or
  other) and a *Description* that opens its key-value pairs and stays
  open while summaries arrive.
- **Channels** is one table with a header row for each owner, the
  hub's first: each channel with its access (R, W, RW), its schema and
  fields (opened, the fields the hub asks for in bold), the demand in
  words ("wanted at 100/s, every field", "not wanted", "written by the
  hub" for a channel only the hub writes), its streams in flight
  against the most it declared, its counters, and the routes that read
  (→) or write (←) it. A readable channel has its rate (10 to 100 a
  second) and *Watch*; a peer's channel has its switch. The watched
  channel's streams are shown below, a row each, with a bar for each
  component scaled by the largest magnitude of that field.
- **Routes** lists the routes (source, destination, bound or the codes
  of its errors, streams in flight, begun and ended, sets, refused,
  stolen and not admitted, held back by its rate) with a switch each,
  and a form to make one from two ends typed as `owner/channel`
  (proposed from the channels shared; `*` and `hub` are typed). A row
  selected opens its editor: its name (changed with `rename_route`),
  *Copy*, *Remove* (asked twice), admission (a field, at least, at
  most), the most streams, *when full*, the rate; the source's fields
  with their present values; and each destination field with what
  writes it (its assignments, each in an `AssignmentEditor`, the
  default copy, or nothing), with *Assign* and *Another*. While the
  editor is open it watches the route's source, as the Channels tab
  does, and stops when it closes if it was the one that started. A
  route whose client is absent is edited against the schemas it kept;
  while the destination's schema has never been seen, a field is
  assigned by its name. Every change is one `set_route` of the whole
  route. A route's own delay is not shown: the core does not measure
  it per route (Backlog §5).
- **Notes** (M11, `notes.ts`) lists the session's hub channels (made,
  or why not, and their streams in flight) with a form to make one of
  a schema the hub knows by name. Each note output is a card: what it
  plays and on which port, its state (playing, off, or the codes of
  its errors), *On*/*Off*, *Panic*, *Test note* (only when its port is
  open) and *Remove* (asked twice). A keyboard strip shows the notes
  sounding: the key lit, its member channel written on it, the
  pressure filling it from below, and a red mark where the bend takes
  the note, a semitone being the distance between two keys' centres.
  Below are its counts and the routes that feed it. Its settings
  (channel, port, mode; zone and members for MPE, or the MIDI channel
  and polyphonic pressure; bend range, slide controller, velocities,
  least length) are a draft sent whole by *Apply*. The switch acts on
  the output as the hub has it and leaves the draft alone. The port is
  chosen from a list, not typed, so that a name cannot be mistyped
  (asked for by the owner on 2026-12-20): this machine's output ports
  (`note_ports`, asked again each time the list opens), the ports the
  hub made for note outputs (named by an output whose port is open and
  not among the machine's), the present choice marked *not found* when
  it is neither, and, where the system can make ports, *New port…*,
  which shows a field for its name. A new output's *Make* waits for a
  port. A last form
  starts a route from a peer's contact channel into a hub channel of
  the note schema with the default mapping (`make_note_route`), to be
  edited in *Routes*.

```mermaid
classDiagram
    class Backend {
        invoke(command, args)
        onSummary(callback)
    }
    class App {
        tab
        summary
    }
    class SessionBar
    class HubTab
    class Peers
    class ChannelsTab
    class AssignmentEditor {
        draft
        onChange(assignment)
    }
    class CurveView
    Backend <|.. tauriBackend : the core, by Tauri
    Backend <|.. standInBackend : recorded summaries, for tests
    App --> Backend
    App --> SessionBar
    App --> HubTab
    App --> ChannelsTab
    HubTab --> Peers
    AssignmentEditor --> CurveView
```

**What the window talks to.** `backend.ts` gives the window one
interface, `invoke` and `onSummary`, over Tauri, or over a stand-in
that plays recorded summaries in turn and records every command sent.
The page opened with `?harness=channels-1,channels-2` takes the
stand-in and the two summaries in `tests/fixtures`, which the real hub
wrote (`core/tests/window_fixtures.rs`, run with `--ignored`: three
peers of three kinds, five channels, a route bound with a curve and
one whose client is missing). Every view stays a function of a
summary: an editor holds its own draft, so that a summary arriving ten
times a second re-renders it without losing what is typed.

**The assignment editor** of Phase 3 left the window in Phase 4: a
route is edited as a graph (§25.8). What it was, as Phase 3 built it:
`AssignmentEditor`: the kind of an
assignment (copy, constant, remap, curve, modulation) chooses its
form; changing kind keeps what the two share (the source, the
ranges). A source is a field, one of its components or `age`. A curve
is drawn from its definition and the points of a `points` curve are
dragged, kept between their neighbours. A modulation has its base (a
remap, or a curve) and up to three modulators, each with its op and
amount. Every kind but a constant may have a step (to a size, or to a
scale: major, minor, pentatonic, chromatic, from a root) and a
`when`. A kind the window does not know is kept as it is. Beside the
source is its present value from the watched channel's latest
stream, and the value the assignment gives, worked out by the window
(`curve.ts`) with the formulas of `link-channels`; the window's tests
check them at the begin of every mapping fixture of Channels.md. It
sends the whole route with `set_route` when a value is set: when a
field is left, a choice made or a point let go, never at each
keystroke or each move of a drag. It takes the assignment again only
when the route changed elsewhere.

**How an agent sees it** (D27): `npm run capture` serves the page with
Vite, opens it in a headless Chromium with the stand-in, drives its
controls, checks the commands they sent and writes a capture of each
state to `captures/` (ignored by Git). The component tests
(`tests/app.test.ts`) render the same states to text with
`preact-render-to-string`.

**What S6 asked** (of Phase 3), whether the harness shows a tab as the Tauri window
does, and whether one editor holds its state while summaries arrive:
the editor holds. A kind changed to remap held over ten summaries that
still said curve; a drag of a curve's point sent one route, when the
point was let go, carrying the point moved and the route's other
assignments; a description opened and a path being typed held across
summaries. The harness shows the page Tauri loads, from the same files
and the same summaries, in Chromium where the window on the Mac is
WebKit: what differs is the engine's drawing of controls and fonts,
not the layout. The real window was started on the Mac and ran with
no error, but this machine does not let an agent capture another
application's window, so how it looks there is the owner's check
(Backlog §1).

### 24.8 Routes in scenes: a loopback and two clients

Two scenes of M9 put routes to work between Unity clients
([Demos](Demos.md) §5): `3 Loopback Mapping`, where a route maps a
scene's channel into another channel of the same scene, and `4 Two
Clients`, where two connections of one scene are routed to each
other. Each has a hub session of its name in `Link/Sessions`, written
by the builder (beside the scene until the sessions folder was made,
after the phase).

```mermaid
flowchart LR
    subgraph S3["3 Loopback Mapping"]
        F["Floor:<br/>CollisionChannelSource"] --> ST[("strike<br/>collision, readable")]
        GL[("glow<br/>glow, writable")] --> P["Pool of<br/>LinkGlowDot"]
    end
    subgraph H["Hub"]
        R["strike to glow:<br/>copy, remaps, curve,<br/>modulation by age"]
    end
    ST -- "as demanded" --> R --> GL
```

**A schema of the scene's own.** The destination of the loopback is a
channel of a schema no section defines, `glow` (`where`, `tint`,
`level`, `size`), registered by the scene's scripts
(`LinkGlowSchema`) through the channels core's public registration, as
the MIDI bridge registers `note`: once at load in the Editor and at
the start of the player, and once by each glow drawn; a channel hub
that missed it hears of it and builds the row. It shares no field name with
`collision`, so the default copy writes nothing and every field the
scene draws comes from the mapping: what the window changes is all
there is.

**What the mapping can move.** `point`, `impulse` and `approachSpeed`
are fixed fields of `collision` (Channels.md §3), sent at the begin
only, so the assignments that read only them are worked out once per
strike. The size is a modulation whose modulator is `age`: at each set
of the strike (a ball still in contact sends its changing fields), the
size is worked out again, so a disc shrinks while its ball rests and
stays when the ball has left. The ranges of the remaps and the curve
were set from what the balls give: speeds of 1.1 to 5.9 m/s and
impulses of 0.14 to 1.95 N·s over 9 s in Play Mode, against 0 to 6
and 0 to 2 in the mapping, once the balls were held kinematic until
their first turn (before that, the last of them fell 8 m and struck at
13.7 m/s). The engine runs the scene's session itself in
`link-channels`' `scene_sessions` tests, which read the file the
builder wrote, so a session that stops binding or a mapping whose
values drift fails there; the Unity scene test gives the scripted hub
a function that maps a begin as the session does.

**A demand begins what is live.** A strike already in contact when
the route is made comes through too: the share begins its live
streams when the hub first wants the channel, as rule 9 of the plan
asks (the last value always arrives). The scene test counts it.

**Two clients in one scene.** Each side of `4 Two Clients` is a root
with its channel hub, its pad, its pools and its connection under it;
the shares and the pointer source find their hub by walking up from
themselves (`ControlChannelHub.TryFind`), so neither hub is the
scene's default, and with both marked default the channels core
reports the second. Two peers of one name cannot both share a channel
of one name (Protocol §8), so a build of the scene joins with both its
sides' channels refused unless its connections are named otherwise.
With a side gone, the routes that name it say `missing-client`; the
scene test disables `Right` and sees the strokes it sent to `Left` end,
source lost, and the panel list `Left` alone.

**The delay of a route, scene to scene.** With `2 Shared Channels`
against the release hub, its session loaded (the explicit
`M9_TheDelayOfARouteThroughTheReleaseHub`, Play Mode at 60 frames a
second, this Mac), a stroke came back on `guest` with a median age of
16.5 ms over 14 strokes: one frame of the scene, since the share sends
what a frame wrote and the bridge writes what arrived at the next. The
worst, 113 ms, was one stroke, which fits a stroke already live when
the hub's demand came (it comes through with its whole age, as above).
The hub's own part is microseconds (§24.3, S3). The scripted hub gives
the same frame (16 to 18 ms in the Play Mode captures).

**An error that said the opposite.** Loaded in the real hub with
`link-probe` sharing only `strike`, the loopback's route said
`'Loopback Mapping' shares a channel 'glow'`: the text of
`missing-channel` for a named owner had lost its negation since M7. It
now says `'Loopback Mapping' shares no channel 'glow'`, checked by a
test on the scene's session.


### 24.9 Notes from contacts (M10)

```mermaid
flowchart LR
    subgraph S["A scene"]
        CS["Collision Channel Source"]
        LP["Contact Pitch<br/>on each target"] -.-> CS
        CS --> PC[("pitched<br/>pitchedCollision, readable")]
    end
    subgraph H["The hub"]
        R["route: the default mapping<br/>of Channels.md §8.4"] --> N[("hub channel 'notes'<br/>schema note")]
        N --> O["note output<br/>NoteEncoder"]
        O --> W["the port's writer thread"]
    end
    PC -- "streams" --> R
    W --> P["a MIDI port:<br/>one of the machine, or made by name"]
```

**Who writes the pitch (O2).** The sources do, since Control Channels
Phase 7: a pointer, collision or touch source on a channel of a pitched
schema (`pitchedPointer`, `pitchedCollision`, `pitchedTouch`, schemas of
the channels core with the names and fields of Channels.md §2) writes
`pitch` at each begin, from the `ContactPitch` on its target or above
it, or else its own default, and counts each default. Phase 3 was built
before that, while O2 had no answer, with an operation of Link's bridge
that followed a plain contact channel and wrote a pitched one
(`LinkPitchOperation`, with `LinkPitch` and `LinkPitchedSchemas`). It
showed that an operation outside Control Channels can do so through the
public interface alone, at the price of a channel and a frame per
contact. The three classes and their assembly were retired on
2026-12-23, and Link's bridge no longer refers to the interaction
package.

**Hub channels.** A session lists them (Channels.md §8.1). The hub
makes a feed of owner 0, readable and writable, for each, and removes
the feeds the session no longer lists. This is `sync_notes`, which
takes the channels' lock and the registry's one at a time, never both
at once. Routes bind to a hub channel as to any other, with the owner
`hub`. A route's frame into a hub channel does not go to a queue: it
is kept in a list of the channel hub and read before the call that
wrote it returns. Routes that read that hub channel, and note outputs
that play it, see it at once, in the same call. Frames that go round
more than eight times are counted and dropped (`too_deep`). A route
between hub channels that would close a cycle of them is refused when
it is made, with the cycle named (`c → a → b → c`); one that a session
file holds is left unbound with the error `cycle`, and the routes
before it work. The list
and its buffers are reused, so a stream through a hub channel
allocates nothing once it runs.

**Note outputs.** A note output (Channels.md §8.2) holds a
`NoteEncoder` (`link-channels`, `notes.rs`), which follows the rules
of the MIDI section's `MidiNoteEncoder`, and a sender of UMP words to
a port's writer thread. The port's writer is:
1. the hub's own writer for that port, when the hub has the port open
   (its own virtual port `Link Hub` included);
2. otherwise, a writer of the note outputs' own, on a port of the
   machine;
3. otherwise, on macOS and Linux, a virtual port of that name.

So a send never waits for a lock, as rule 6 asks. An output with no
port plays nothing: what it would have begun is not begun, so no
note-off is ever owed. Ports that no output holds close at the hub's
periodic check, about once a second, and not when an output is
removed. This is so that an output removed and made again keeps its
port: closing and reopening at once raced the old writer for the port
in a test. Rule 8 is met in each of these cases, with every note-off
counted in the tests (`link-hub-core`, `tests/notes.rs`):
- a peer leaves;
- the output is switched off, changed or removed;
- a session is loaded;
- *panic* is pressed;
- the hub stops.

**The encoder held to the MIDI section's.** Three note fixtures in
`Link/Specs/Fixtures/notes` were written by hand from Channels.md
§8.3. Their values avoid an exact half wherever the rounding of Rust
(away from zero) and of C# (to even) would differ. The hub's encoder
gives their bytes. `MidiNoteEncoder` gives the bytes of the two that
use only its options (`LinkNoteFixtureTests` in the client's tests).
The third uses a least length and a stream's own channel, which the
MIDI encoder lacks, and is told as ignored.

**The default mappings** (Channels.md §8.4) are written as JSON
assignments in `link-channels` (`defaults.rs`). Their tests check
that each compiles against its six schemas with no error, and that a
pitched strike of momentum 1.5 at incidence 1 gives its target's pitch
at full velocity. *Make a note route* in the window and the hub's
`make_note_route` use them. The bend from where a stroke began is a
modulation that adds the start, mapped the other way, to the
position, unclamped.

**What sounds, told to the scenes (M12).** `hub/state` tells each
note output under `notes/<name>` (Channels.md §4): its port, its mode,
whether it plays (on, its hub channel and port found, the port open),
its errors, the count of notes sounding, and the keys they sound, as
decimal numbers in order. The count changes with every stream, so it
is told four times a second at most, as the streams of a channel are.
The keys change only at a begin or an end, so they are told within a
tenth of a second. A scene needs no MIDI to show what the hub plays.
The client reads these values into `LinkNoteOutputInfo` (`Keys`,
`Errors`, `Sounds(key)`), the panel lists each output with its keys,
and the scenes' `LinkSoundingKeys` lights the targets whose key
sounds. The scripted hub lists note outputs a test sets
(`AddNoteOutput`), so that the scene tests see a scene light without
a real hub.

**The scenes of notes.** `5 Touch To MPE` and `6 Strikes To Notes`
declare channels of the pitched contact schemas, which their sources
write, and share them. Each target carries an endpoint and a
`ContactPitch`: the touch volumes have an endpoint by their source, and
the pads and bars are given one. Their sessions are written by the builder with the default
mappings as JSON text. `link-channels`' `scene_sessions` test fails
when that text and `defaults.rs` differ (numbers compared within a
millionth). Both sessions play on `Link Notes`, a port the hub makes
by name: scene 5 in MPE, scene 6 in plain MIDI with a least length of
80 ms, as a strike may part within a step. In Play Mode, 17 strikes
in 10 s fell on all eight bars, each with its bar's pitch.

**A stroke laid out for one aspect.** The scripted strokes of scenes
2, 4 and 5 are viewport points, worked out from the scene's camera
when the builder runs. The camera then had the aspect of the Game
view, and the scene tests render at 16:9, so the strokes of a scene
built with the Game view at another shape missed their pads: two
tests of M9 failed after a rebuild at M12. The builder now works the
points out at 16:9 (`LinkPhase3Builder.Viewport`), and the tests
pass whatever the Game view. In a Game view of another shape, a
stroke still falls elsewhere than written. That is the nature of a
viewport stroke, and Demos says so.

**MIDI stamped with the time, for Live** (found on 2026-12-20). The
hub writes MIDI through midir, which stamped each CoreMIDI packet 0
unless its option `coremidi_send_timestamped` is on. Live reads the
stamps: a packet stamped 0 is dropped, and so is everything that comes
after it on the same port, from any program, until Live reopens its
MIDI devices (when a port appears or goes, or when the hub quits).
MIDI Monitor and rtmidi ignore stamps and saw every message, which hid
it. It was measured on the IAC bus with two builds of one small midir
program: stamped with the host time, four notes reached a track of
Live and the port kept working; stamped 0, nothing reached it and the
port stayed dead for notes stamped properly by another program. The
same cause explains the notes of `Link Notes` that Live never played
and the loop of `M15_TheDelaysThroughLive` that failed at Phase 3's
close on `Link Hub`. The workspace now turns the option on for every
program that uses midir (`Link/Cargo.toml`); through the hub, a
probe's strikes routed to a note output on the IAC bus then played in
Live, and the port stayed open.

### 24.10 What channels cost and how long they take (M13)

Measured on the Mac (Apple M3 Pro, macOS 15). The hub's figures come
from `link-hub-core`'s `tests/m13.rs`, run in release
(`cargo test --release -p link-hub-core --test m13 -- --ignored --nocapture --test-threads 1`):
a hub in the process, its peers on TCP on the same machine, and its
note output on the scripted port, which stamps each message when the
port's writer takes it. The scene's figures come from scene
`7 Channel Latency` in Play Mode at 60 frames a second against the
release hub, from the explicit `M13_TheChannelLatencySceneThroughTheReleaseHub`.

| What | Median | 99th percentile | Worst | Over |
| --- | --- | --- | --- | --- |
| A begin from a peer, through a route, back to the same peer: from its send to its read (hub, two sockets) | 192 µs | 309 µs | 399 µs | 400 |
| A pitched strike from its send to its note-on at the port | 101–103 µs | 166–178 µs | 207–222 µs | 400 |
| Eight strikes in one frame: the first note-on after the send | 130–135 µs | 215–252 µs | 288–380 µs | 200 |
| The same: from the first note-on to the eighth | 184–197 µs | 415–479 µs | 431–491 µs | 200 |
| Scene 7: the round trip to the hub | 0.17 ms | 0.19 ms | 0.19 ms | 4 |
| Scene 7: a stroke back through `pad back`, at arrival | 0.33 ms | 0.39–1.87 ms | 0.39–1.87 ms | 7–11 |
| Scene 7: the same, begun in `echo` | 16.6 ms | 17.0–61.9 ms | 17.0–61.9 ms | 7–11 |
| Scene 7: the hub's own figure for a strike to its bytes | 7.6–8.9 ms | 16.7 ms | 16.7 ms | 32–33 |

Ranges are two runs. What the figures say:

- **The hub's part is a tenth of a millisecond.** A contact through a
  route, the encoder and the port's writer costs about 0.1 ms; a loop
  back to a peer costs twice that, with two sockets. It is small
  against a frame of the scene.
- **A scene's frame is the delay.** A stroke that comes back arrives
  0.33 ms after it was given, and waits for the scene's next frame to
  be begun in the channel: 16.6 ms at 60 frames a second. A worst of
  62 ms in one run was a frame of the Editor that came late. Phase 1
  measured the same for MIDI (§7.1).
- **The hub's own figure counts the contact's wait too.** Each
  note-on's time is the one its writer stamped, the time of the
  contact in the scene. A collision is stamped at the physics step and
  sent at the end of the frame, so the scene's figure of 7.6 to 8.9 ms
  (median) is half a frame of waiting and the rest the hub's tenth of
  a millisecond. In the tests in the process, where the record is
  stamped when it is sent, the hub's figure was 283 µs against the
  101 µs measured at the port: the difference is the writer's estimate
  of the hub clock. The figure is published as
  `notes/<name>/delay/…` (Channels.md §4); the window shows its median
  and worst on each output, and scene 7 draws it.
- **Eight notes of one frame are 0.2 ms apart from first to last.**
  The encoder writes them in the order of the frame, and the port's
  writer sends them one by one. Within one MIDI cable at 31.25 kbaud
  the same eight would take 7.7 ms; on a virtual port they do not.
- **No drop up to 409,600 sets a second.** A writer sent sets to 64
  streams through a route to a peer that read all the time, each
  rate for a second, a frame each millisecond, doubling from 6,400 to
  409,600 records a second. The reader got every record, the hub
  dropped no frame for it, and the route refused, stole and held
  nothing. Each step took 1.21 s to send its second of frames on the
  test's loop. So the limit of a route is not the hub's at the rates
  a scene makes (100 frames a second of 100 streams is 10,000 records
  a second); a slow reader is, which the hub counts as frames dropped
  for it (rule 7).
- **The hub delay of a MIDI message while routes run** (S3, run again
  at M13 with the note outputs in the hub) has not moved: 12 µs median,
  18 to 21 µs at the 99th percentile, whatever the routes (§24.3).
- **The bytes with and without a narrowed demand** (S2, run again):
  the same as in §24.5, 1,316 against 516 bytes a frame for ten
  touches, 13,016 against 5,016 for a hundred.
- **Allocation.** The note encoder allocates nothing once warm, in
  MPE and in plain MIDI, 16 notes over three rounds with a least
  length (`channels/tests/allocation.rs`); the route's engine and the
  bridge's step allocate nothing as before (§24.3, §24.5). The age
  rings the client keeps (`LinkChannelFeed.ArrivalAges`,
  `LinkChannelShare.ApplicationAges`) are made once.

Not measured: delays from a player build and across a network
(Backlog, "The delays from a player build, and across a network"),
and a contact to its sound through a synth (checkpoint 2, Backlog §1).

## 25. Mapping graphs (Phase 4)

Phase 4 ([plan](Done/Phase4-MappingGraphs.md)) replaces a route's list of
assignments by a graph of nodes with typed ports, in the manner of
Graph Toolkit. What a graph is, how it is checked and how each node
works out its value is specified in
[`Link/Specs/Graphs.md`](../../Link/Specs/Graphs.md); the nodes are
listed once, in [`Link/Specs/GraphNodes.json`](../../Link/Specs/GraphNodes.json),
which the engine and the window read. This chapter gives the reasons,
what the spikes found, how the hub works graphs, how the window edits
them (§25.8), graph files and templates (§25.9), the engine in
Unity (§25.10), a graph run in a scene (§25.11), the editor in
Unity (§25.12), the scenes that show it all (§25.13), what it
costs (§25.14) and the earlier scenes against the hub of 0.3 (§25.15).

### 25.1 What the spikes found (M1)

**S1, the front end of the graph view.** React Flow 13.1, the library
most graph editors on the web use, was tried through Preact's
`compat`. Rendered to a string, as the window's tests render, it drew
no node and no wire: it measures each node in the DOM before it draws
the wires, so it needs a live DOM, which the tests do not have. It
added 277,522 bytes minified (97 KB gzipped) to a window whose
`index.js` is 71 KB (24 KB gzipped). Rete.js and LiteGraph were not
tried: both bring a renderer of their own, which the window would
have to style to look like Graph Toolkit anyway. **The window draws
its own graph view, in Preact and SVG** (D23 of the plan stands): it
renders in tests and adds a few kilobytes.

**S2, graphs made by script in Graph Toolkit (6000.7).** Everything
the importer needs works by script: `GraphDatabase.CreateGraph`, a
node whose ports come from a schema written in its options, options
set, ports joined, nodes placed, the asset saved and the places of the
nodes read back for an export. `OnGraphChanged` is not called for
edits made by script, so an importer must not count on it.

**S3, a node's own view.** `AnimationCurve` and `Gradient` options
still do not persist in 6000.7 (`TrySetValue` gives false, as Control
Signals found): a curve's keys are kept as a text option in the file's
form (Graphs.md §8.1) and shown by a `NodeView<T>` with a curve field.
Undo needs `Undo.undoRedoPerformed` and `SetValueWithoutNotify`. Live
values can be shown by polling and by the port previews of
`GraphVisualization.Registry` (`PortReference.SetPreview`). A capture
is `Unity/Temp/LinkPhase4Spikes/s3_node_view.png` (not kept).

**S4, ticks and the MIDI path.** First with a stand-in of twenty nodes
(M1): with no tick, a note's hub delay was a median of 8 to 9 µs and a
p99 of 13 to 15; with a hundred streams ticked at 100 Hz, 8 to 9 and
14 to 41 (noise of one run). Then with the engine (M4,
`Link/Hub/core/tests/s4_ticks.rs`, release, this Mac): a peer shares a
hundred streams, a route works a graph of twenty nodes of time on
them, and the hub's own `link-routes` ticks it at 100 Hz and sends
9,400 sets a second to a second peer, while a note a millisecond is
played:

| Run | Median | p99 | Worst |
| --- | --- | --- | --- |
| No route | 14 to 15 µs | 16 µs | 26 to 27 µs |
| 100 streams ticked | 14 µs | 19 to 21 µs | 76 to 95 µs |

A tick of the hundred streams costs 46 µs, encoding included (0.46 µs
a stream of twenty nodes). Ticks share `link-routes` and the channels'
lock with the sets held back by a rate; the MIDI path never takes that
lock (Phase 3, rule 6), and no thread of their own is needed.

**S5, Rust and C# agree.** A filter and an envelope over a thousand
evaluations, in Rust and in C# (`dotnet`):
with `MathF`, 998 of 1,000 rows were identical and the worst
difference 5·10⁻⁹; with `Math` and casts to `float`, 938 and 3·10⁻⁷.
Both are within the fixtures' 10⁻⁵, so no formula was changed for C#.
The Unity engine (M7) is to use `MathF`. The filters' fixture allows
2·10⁻⁵, for the exponentials of a hundred steps in a row.

**S6, an operation outside Control Channels.** A `FollowOperation`
subclass in a Link assembly keeps a row of state for each stream,
writes through a tail and lengthens it (`KeepUntil`,
`writer.ExtendTail`), with no allocation, through the public
interface. Missing: a way to shorten a tail, and a callback when a
slot drops. The error of `FollowOperation.EnsureSlots` at a domain
reload meets subclasses too (after a reload `_slots` is empty and
`_freeSlots` 16: an `IndexOutOfRange` at `FollowOperation.cs:305`). It
is Control Channels' to fix (`[NonSerialized]` on the slots), in
[Backlog](Backlog.md) §8.

**S7, ranges and the clients of 0.2.** The decoder of 0.2, in Rust
(`Link/Hub/protocol/tests/s7_ranges.rs`) and in the Unity client,
reads a description with a block of ranges after its fields and
ignores the block. So ranges travel in the description itself
(Protocol §16.1), written only when there are ranges, and the bytes of
0.2 are unchanged.

### 25.2 The graph and its check

A graph is nodes (an id, a type from the catalogue, a place, options,
values for unwired inputs) and wires from an output port to an input
port, named `node.port`. Members a reader does not know are kept and
written back, as everywhere in Link's files.

`CompiledGraph::compile` (`link-channels`, `graph.rs`) checks a graph
against the schemas of the two channels it works between, every time
its route binds and every time the graph changes. It gives:

- **the order** of the nodes that reach the *Destination*, each after
  the nodes that feed it (Kahn's order). Nodes that reach nothing are
  checked and shown, never worked out;
- **errors**, each on its node or its node and port (Graphs.md §5). A
  node in error is not worked out, nor anything fed by it, so **only
  the destination fields whose way back passes a node in error go
  unwritten**; the rest of the route works. This is Phase 3's rule
  ("an error on that assignment alone") carried to graphs;
- **the values row**: the source's fields first (so a stream's row in
  the feed's table is copied in as it is), then the *Stream* node's
  `gate`, `age` and `release`, then each constant and each output.
  *Split*, *To Float*, *To Id* and *Constant* have no work of their
  own: their outputs are places in the row of what feeds them;
- **the state row** of the nodes that remember (latch, change,
  filters, envelopes), each with a flag of its first evaluation, so a
  new stream starts with zeros;
- **what it reads and writes**: the source fields on a path to a
  written destination field (the demand made of the source's owner)
  and the destination fields written;
- **whether it is of time** and **whether it holds**, from the
  catalogue's `time` and `holds`.

The program is a flat list of operations on offsets into the two rows.
An evaluation is a pass over that list: no allocation, no lookup by
name, no node object.

### 25.3 Time, ticks and tails

A graph of time changes when no record comes: an envelope's attack, a
smoother catching up. The hub evaluates such a graph at the route's
`tick` (100 a second by default) for every stream in flight. **No node
reads a clock**: a node sees only the age and the step of the
evaluation, so the same records and ticks give the same values in the
hub, in Unity and in a fixture, at any rate of ticks. The fixtures give
their ticks as records for that reason.

An *Envelope* or *Tracked Envelope* **holds** its stream after the
source ends, until its release is over. The destination stream then
lives on in its **tail**, sending its changing fields as they move, and
ends with the source's reason when nothing holds it, or when the
route's `tail` (10 s by default) is reached, which is counted as
`tailCut`. A stream in its tail counts against the route's most
streams, and *steal oldest* takes the oldest stream in its tail before
any whose source lives: a fading glow is the cheapest thing to lose. A
graph that holds needs ticks, so a route whose graph holds with `tick`
0 is in error.

The evaluation that ends a destination stream sends no set: its end
carries the final fields alone, as in Phase 3.

### 25.4 The earlier form, kept working

A route may still hold a `mapping` of Phase 3. It is not run by an
engine of its own: `convert.rs` turns it into a graph when the route
binds, against the live schemas. The conversion compiles the mapping
as Phase 3 did (`CompiledMapping`) and turns what that resolved into
nodes, so the two forms read the same offsets, curves and steps. Its
errors keep Phase 3's codes (`unknown-kind`, `incompatible`,
`invalid`), and a route of the earlier form keeps Phase 3's check of
fields changed since the route was saved. It works at tick 0, so it
sends exactly what it sent.

Every test of Phase 3 passes with every route run this way: its four
mapping fixtures, its two hub session fixtures, the six sessions of
its scenes and its allocation test. Three of the four mapping fixtures
were also written in the later form and give the same records (the
fourth holds an unknown kind, and stays in the earlier form).

**Saving** writes the later form (hub session version 2): each route
whose two schemas were saved is written as its graph, at tick 0. A
route whose schemas were never saved, or that holds an assignment that
cannot be turned, is written as it was. A session of version 2 read
again checks its graph against the live channels, so a field retyped
since it was saved gives `type-mismatch` on the wire from it, not
Phase 3's `incompatible`.

### 25.5 In the hub

- **Ticks.** `link-routes` (`flush_due`) ticks each route whose graph
  is of time, or holds, and that has streams in flight, when its tick
  is due, under the channels' lock, and delivers what changed as it
  delivers held sets. It sleeps a millisecond while a route ticks and
  four otherwise.
- **The summary** carries a route without its graph or mapping, with a
  `revision` that changes whenever the route or its binding changes,
  its `form` and the streams `inTail`. The window asks for a route's
  graph (`route_graph`) when it sees a new revision: the graph worked,
  the schemas it was checked against (live or saved), its errors by
  node and port, its ports with types and ranges, and what it reads and
  writes. Ten summaries a second no longer carry every graph whole.
- **The probe.** `watch_graph(route, stream)` puts the value at every
  port of one stream (the newest by default) in the summary's
  `graphProbe`. Nothing is worked out for it: the row is the one the
  route keeps. It costs nothing while nothing is watched.
- **Ranges** (Channels.md §2.1) come from a channel's description,
  from the table of the known schemas when a schema is known by name,
  and are shown on each field of the summary. A *Remap* or *Curve*
  whose `in` is `declared` takes the range of what feeds it; whose
  `out` is `declared`, the range of the destination field it is wired
  to.
- **`set_route`** of a route that exists, sent with neither a graph
  nor a mapping, keeps the one the route has: a change of a route's
  settings alone need not carry its graph. A new route sent so has an
  empty mapping.
- **`make_note_route`** gives the route the template of notes of its
  source's schema (§25.9), a graph, where Phase 3 gave the default
  mapping.

### 25.6 Allocation and cost

A counting allocator (`channels/tests/allocation.rs`) finds no
allocation in ten warm rounds of sixteen streams through a graph of a
tracked envelope, a smoother, a One Euro filter, a curve of keys, a
gradient and a speed: begun, set thirty times, ticked, ended, and
ticked through their tails until each ended. A tick of a hundred
streams through twenty nodes costs 46 µs with the records encoded
(§25.1, S4).

### 25.7 `link-graph`

A binary of `link-channels`: `check <file>…` reads a graph file
(`.linkgraph.json`), a graph fixture or a hub session and prints each
graph's errors (exit 1 if any); `run <fixture>` prints the records a
fixture gives, its errors, its ports and its counts; `convert <session>
[-o <file>]` writes a session of Phase 3 in the later form;
`templates <folder>` writes the six templates of notes from the
default mappings (§25.9). Build and run it from `Link/` with
`cargo run -p link-channels --bin link-graph --`.

### 25.8 The graph view in the window (M5, M6)

The *Routes* tab opens a route as its graph. The view is the window's
own, in Preact and SVG (S1, D23): `graph.ts` is the model (the
catalogue, read from `Link/Specs/GraphNodes.json` as the engine reads
it; a node's ports, worked out from its type option and the two
schemas; where each port sits; the edits; the menu; undo), `curve.ts`
draws the shapes with the formulas of Graphs.md §7 and §8 (keys,
eases, envelopes, gradients), and `graphview.ts` is the view.

```mermaid
flowchart LR
  S[summary, 10 a second] -->|revision changed| F[route_graph]
  F --> D[the view's draft]
  D -->|edits| H[undo history]
  D -->|a change finished| R[set_route: the route, its graph, no mapping]
  R --> HUB[hub] --> S
  P[watch_graph] --> HUB
  S -->|graphProbe| V[values at the ports]
```

- **The canvas.** Nodes are boxes laid over an SVG of wires, both in
  one layer moved and scaled by the view: a drag on the canvas selects
  in a box, with ⌥, the middle or the right button it pans, ⌘ and the
  wheel or a pinch zoom, F frames all. Selected nodes are moved,
  duplicated (⌘D), copied and pasted (⌘C, ⌘V, between routes too),
  removed (⌫); ⌘Z and ⇧⌘Z undo and redo the draft.
- **Wires** are dragged from a port. While one is dragged, the ports
  it can join light up: of its type, on the other side, of another
  node. Dropped on an input that has a wire, it replaces it; taken
  from an input, the wire comes away from its output; dropped on a
  port of another type, it is refused and the view says why; dropped
  on nothing, it opens the menu of nodes with only those that take it,
  and joins the one picked. A wire is coloured by its type
  (`GraphNodes.json`), and drawn faint when what it feeds reaches no
  destination field.
- **Nodes** are drawn from the catalogue. An input with no wire shows
  its value, to be typed; *Source* and *Destination* show each field's
  mode and range. Options are edited in the node, and in full in the
  panel beside the canvas when the node is selected. A node that
  reaches nothing is not worked out by the hub (it is not in the
  graph's order) and is drawn dimmed. Errors (Graphs.md §5) sit on
  their node or port, with their code and words.
- **The panel** shows a curve's keys, dragged, with double-click to add
  one and fields for a key's time, value, slopes and the
  interpolation to the next; a gradient's stops; an envelope's shape,
  with a mark where the probed stream is in it. With no node selected
  it holds the route's settings: what it admits, its streams, what it
  does when full, its rate, its ticks a second and its tail.
- **Live values** come from the probe (§25.5), which the view starts
  when it opens and stops when it closes: at each port a number and a
  bar scaled by its range (the declared range of a field, or the range
  a *Remap* or *Curve* gives), a swatch for a colour, and the last
  seconds of a selected port as a trace.
- **The draft.** The view holds its own copy of the graph; a summary
  ten times a second does not touch it. It asks the hub for the graph
  again (`route_graph`) when the route's revision changes, and takes
  what comes back only when it is not one of the graphs it sent
  lately: an echo of its own change in flight is not taken for a
  change made elsewhere. A change is sent when it is finished (a node
  let go, a wire dropped, a field left, a key let go) as one
  `set_route` of the whole route, with its graph and no mapping.
- **A route of the earlier form** is shown as the graph the hub turned
  it into, and the first change saves it as a graph. If that graph is
  of time (it reads the stream's age) it keeps tick 0, so that it
  works as it did. A filter, a speed or an envelope put in a route at
  tick 0 sets its tick to 100, and the view says so: an envelope that
  holds its stream at tick 0 would be an error.
  When one of its schemas has never been seen, the view shows it and
  does not edit it: what cannot be turned yet would be lost.

The assignment editor left (D21, O4 by default). Tested by 56
component tests (`npx vitest run`: the model against the catalogue,
the shapes against the engine's fixtures, the tab rendered from
summaries and graphs the hub recorded, `graph-*.json`) and by the
capture harness (`npm run capture`), which drives the page in
Chromium: a node dragged, a wire replaced and undone, a wire of
another type refused, the menu from a right click and from a wire
dropped on nothing, ten summaries passing over a draft, a curve's key
dragged, an envelope drawn, a node removed, the tick sent with the
draft, templates, import and export, and a route of the earlier form
not edited. The real window, started with `3 Loopback Mapping`, ran
with no error; how it looks on the Mac is the owner's check.

### 25.9 Graph files and templates (M6)

A **graph file**, `<name>.linkgraph.json` (Graphs.md §10), is a graph
with its name and the two schemas it was made for. The folder of
graphs is `Link/Graphs`, found as the folder of sessions is
(`LINK_GRAPHS` if set, the repository's when the hub runs from it,
else `Graphs` beside the hub's settings). *Export…* writes a route's
graph with the schemas it is checked against. *Import…* puts a file's
graph in the route shown, as one change that Undo takes back; made
for other channels, it is bound as a session is, its missing ports
shown.

A **template** is a graph file in `Link/Graphs/Templates`. It fits a
route when every field it wires or sets at its *Source* or
*Destination* exists there, and every field of the schemas it was made
for that exists there has the same type (`templates::file_fits`, and
`templateFits` in the window). The view offers those that fit; the
form that makes a route offers them once both its channels are known.
The six default mappings of contacts to notes (Channels.md §8.4) are
six templates, compiled into `link-channels`, so that a hub has them
wherever it runs, and a file of the same name in the folder replaces
one. `link-graph templates` writes them again from the mappings; a
test holds the files to the mappings turned (save where the nodes
sit), and a strike through each gives the records its mapping gave.
`make_note_route` applies the one of its source's schema, so a route
to notes is a graph from the start.

When a mapping is turned into a graph its nodes are laid out by depth,
each column spaced by the height the window draws each node at, so
that a converted curve of keys does not sit over its neighbour.

### 25.10 Graphs in Unity: protocol 0.3, ranges and the engine (M7)

The Unity client speaks **0.3**: a channel's description carries the
ranges of its fields after them (Protocol §16.1), written only when
there is one, so that a hub of 0.2 reads it as before. The ranges a
scene declares come from a **table**, `LinkSchemaRanges`, of the
schemas Link knows, by schema and field name: the hub's own table
(Channels.md §2.1). Both are held by a test each to one file,
`Link/Specs/SchemaRanges.json` (since 2026-12-23), with the
pitched three, and those a scene registers for a schema of its own.
The plan offered ranges carried by the channels core's schemas
instead; that would change a package of Control Channels, and O2's
default, a table of Link's, was taken. A channel may still declare
other ranges than the table's (the description has `SetRange`).

The engine is the package **`com.sonosthesia.link.graph`**. Its core
assembly, `Sonosthesia.Link.Graph`, refers to `Sonosthesia.Json` only
(its own reader until 2026-12-23) and to no Unity type: it reads and
writes a graph's JSON keeping what it does not know,
holds a copy of the catalogue, checks a graph against two schemas and
runs it stream by stream. It is a port, line for line, of
`link-channels`' `graph.rs` and `route.rs`, and the graph fixtures are
its judge as they are the hub's: the same records, errors, values at
ports and counts, within the fixtures' tolerance. A port rather than a
shared native library: a Rust library in Unity would need building for
every platform the scenes run on (Android among them), and the
fixtures keep two engines in step as they keep two codecs of the
protocol.

```mermaid
classDiagram
    class LinkGraph {
        Nodes
        Wires
        Extra
        Parse(text)
        ToJson()
    }
    class LinkGraphSchema {
        Name
        Fields
        Width
    }
    class LinkCompiledGraph {
        Template
        StateWidth
        Dest
        Errors
        Ports
        Compile(graph, from, to)$
        Evaluate(row, state, context) bool
        CarryState(old, oldState, newState)
    }
    class LinkGraphRun {
        Counters
        OnBegin(src, time, row, records)
        OnSet(src, time, row, records)
        OnEnd(src, time, row, reason, records)
        OnTick(now, records)
        SetGraph(graph, settings)
    }
    class LinkGraphRecords {
        Records
        Fields
        Values
    }
    class LinkGraphCatalogue
    class LinkSchemaRanges
    LinkGraphRun --> LinkCompiledGraph
    LinkCompiledGraph ..> LinkGraph : compiled from
    LinkCompiledGraph ..> LinkGraphCatalogue
    LinkCompiledGraph --> LinkGraphSchema : from, to
    LinkGraphRun ..> LinkGraphRecords : writes
    LinkSchemaRanges ..> LinkGraphSchema : ranges of
```

Three things the port found:

- **Single precision is not given.** The Editor's Mono works out sums
  of floats in double. An envelope whose stages add up to 0.5 s in
  single precision added up to 0.50000001, so at 0.5 s its release was
  not yet over and the stream stayed in its tail one tick longer than
  in the hub. Every sum that meets a threshold (the stages, steps,
  scales) is cast to `float`, which the runtime must honour. Spike S5
  had found `MathF` enough for values within 10⁻⁵; a threshold is not
  a tolerance.
- **No allocation in steady state** is held by a test that begins,
  sets, ends and holds streams for 200 frames once warm. It found a
  `foreach` over an `IReadOnlyList` at every begin: its enumerator is
  boxed.
- **Records come out in a buffer**, `LinkGraphRecords`, the frame the
  hub would write, cleared by whoever reads it and kept from one frame
  to the next.

The catalogue's copy is a C# string written from `GraphNodes.json` by
the package's `Tools~/write_catalogue.py`; a test fails until it is
run after the catalogue changes.

### 25.11 A graph run in a scene (M8)

A scene runs a graph with no hub through **`LinkGraphMap`**, a
`FollowOperation` of Control Channels between two channels of a
channel hub, in the assembly `Sonosthesia.Link.Graph.Channels` of the
graph package. That assembly refers to the core and to the channels
core only, not to the Link client: a scene with no hub uses it, and
the package now depends on `com.sonosthesia.channels`. It takes its
graph from a `LinkGraphAsset` (the text of a graph or of a graph file;
M9's importer makes one from a `.linkgraph`), from a `.linkgraph.json`
file as a text asset, or from a graph given by script, which comes
first.

```mermaid
sequenceDiagram
    participant In as input channel
    participant Map as LinkGraphMap
    participant G as LinkCompiledGraph
    participant Out as output channel
    In->>Map: begin (step t0)
    Map->>G: Evaluate(row, state, age 0)
    Map->>Out: begin, fixed and changing fields
    loop each step
        In->>Map: values at the step
        Map->>G: Evaluate(age, dt)
        Map->>Out: the changing fields that changed
    end
    In->>Map: end
    Map->>G: Evaluate(at the end)
    Map->>Out: end, finals; tail of one margin if the graph holds
    loop while the graph holds
        Map->>G: Evaluate(since the end)
        Map->>Out: ExtendTail(since + margin), changing fields
    end
    Note over Map,Out: the graph lets go: the tail lapses within a margin
```

**The moments are the channel hub's.** The input's begin is the
engine's begin (age 0); each step of the channel hub is both a set
and a tick, so a graph of time moves at the frame rate; the input's
end is the end. In the hub the moments come from records and from
the route's ticks; here the step is the tick. A test drives both with
the same values at the same times, on 64 steps a second, and the
output channel holds what the hub's engine sends at every step,
through the release, within 10⁻⁵.

**Tails are Control Channels' own** (plan D29). The output stream ends
with its input. When the graph holds it (an envelope releasing), the
operation keeps it with `ExtendTail`, one margin (0.05 s by default)
past each step, until the graph lets go or the bound `tail` (10 s, as
a route's) is reached, as that section's *Envelope* does. A tail
cannot be shortened, so an output outlives the graph letting go by at
most a margin; in the test, the map's output was freed within that of
the hub's end. The final fields are written at the input's end, from
the evaluation at the end; the hub writes them when the tail is over.
A scene reading a final field reads it earlier than a client of the
hub would, with the same value unless a node changes it in the
release.

**Errors** are the compiler's, in `GraphErrors`, and one line in the
operation's `Problems`; the rest of the graph runs, as in the hub. No
graph at all is a problem too, and the output streams begin with
their defaults. **A graph changed while streams pass** applies at the
next step, and the nodes it keeps keep their state
(`LinkCompiledGraph.CarryState`); the values row is filled again at
that step's evaluation, so a port read between the change and the
step reads the template. **Nothing is allocated** while 64 streams
begin, are set, end and are held (a test over 100 frames once warm).
The probe (`TryGetPort`, `TryGetNewest`) reads the newest stream's
values, for M9's live values.

**The scripted hub takes a graph.** `ScriptedHub`, the hub in memory
of the client's tests, takes a route whose work is an
`ILinkRouteWork`: it is given the source's frames, ticked at each
`Pump`, and told to end what it wrote when the route is removed or
its source goes. The client's core still refers to the MIDI core
alone; the work that runs a graph, `LinkGraphRoute`, is in the tests of
the bridge `com.sonosthesia.link.channels`
(`Sonosthesia.Link.Channels.Tests.Runtime`), which refer to the graph
package.
It wraps `LinkGraphRun`, the port of the hub's route, so a scene
tested without the hub sees what a graph in the hub would send, ticks
and tails included: an envelope's stream outlives its source by its
release on the hub's ticks.

### 25.12 The editor in Unity (M9)

A mapping graph in Unity is a Graph Toolkit graph, `LinkMappingGraph`,
kept as a `.linkgraph` asset, in the assembly
`Sonosthesia.Link.Graph.Editor` (on the package's two assemblies and
the channels core). It is the same graph as a graph file: one
conversion, `LinkGraphConvert`, turns it into a `LinkGraphFile` and
back, and everything else reads that conversion. The importer makes a
`LinkGraphAsset` of the file, the errors on nodes are the compiler's
on the file, an export writes the file, an import builds the asset from
one, and live values are looked up by the file's ids.

```mermaid
classDiagram
    class LinkMappingGraph {
        .linkgraph
        OnGraphChanged(logger)
    }
    class LinkCatalogueNode {
        NodeType
        ports and options from the catalogue
        id, kept
    }
    class LinkSchemaNode {
        schema, fields
    }
    class LinkGraphConvert {
        ToFile(graph) LinkGraphFile
        Build(file, path) LinkMappingGraph
    }
    class LinkGraphCheck {
        Messages: text, node or port
    }
    class LinkMappingGraphImporter
    class LinkGraphLiveValues
    LinkCatalogueNode <|-- LinkSchemaNode
    LinkMappingGraph o-- LinkCatalogueNode
    LinkGraphCheck ..> LinkGraphConvert
    LinkMappingGraph ..> LinkGraphCheck : errors on nodes
    LinkMappingGraphImporter ..> LinkGraphCheck : makes LinkGraphAsset
    LinkGraphLiveValues ..> LinkGraphMap : TryGetPort
```

**The catalogue stays the one list of nodes.** Graph Toolkit lists a
node in its menu only when it has a class with a `[Node]` attribute, so
`Tools~/write_catalogue.py` writes a class for each type, a few lines
each, and an enum for each choice, ease and typed node's types,
beside the catalogue's text. A class holds only the type's name: its
ports and options are built from the catalogue when the node is
defined, through Graph Toolkit's untyped `AddOption(name, type)` and
`WithDataType(type)`. A test fails when a type has no class, a port or
an option differs from the catalogue, or an enum's names are not the
catalogue's values. Ports are of the CLR types Graph Toolkit already
colours (float, `Vector2`, `Vector3`, `Color`, `Quaternion`) and an
id of the package's own (`LinkGraphId`).

**Options as Graph Toolkit holds them.** A number is a float, a bool a
bool, a choice or an ease an enum. A range is two numbers, with a
toggle *declared* where the catalogue allows it. The numbers of a scale
are text between commas, and a constant's value is a `Vector4` cut to
its type's width. Keys and stops are the file's own JSON in a text
option, because curves and gradients do not persist as options (spike
S3). The node's own view (`NodeView<T>`) shows them as the Editor's
curve or gradient field, which writes that text inside one undo record
of the graph. A gradient keeps its times in 16 bits, so a stop's time
is written to four decimals.

**A file goes through the editor unchanged.** What a file left at its
default stays out of the export: an option or an input equal to the
catalogue's default is not written. What the editor cannot show is
kept in the node, in an option seen only in the Inspector, and written
back:

- a member it does not know;
- an option or an input it cannot hold;
- a wire Graph Toolkit will not draw: a missing port, ports of two
  types (it throws rather than refuses, so the converter asks
  `IsConnectionAllowed` first);
- the graph's own members, on the Source.

A node of an unknown type is a node with no ports that holds its JSON
and its wires. Each node keeps its id in the file. A test takes each
template and each graph fixture through the editor and back, and
again after the asset is reopened from its file. Each comes back as
the same graph (options and inputs at their defaults left out,
numbers in single precision) with the same errors.

**Places.** A file's `at` is in the units of the hub's window, where a
node is 210 wide and its options take a row each. Graph Toolkit's
nodes are as wide but about twice as tall. Its places are the file's
with the heights doubled, and an export halves them, so a graph laid
out in the window does not overlap in Unity and comes back to the
window where it was. A file with no places is laid out by depth.

**Errors on nodes.** `OnGraphChanged` checks the graph as the hub does,
against the schemas its Source and Destination hold (their fields as
text, one a line, `name:type:mode` and a range `least..most`, so a
graph opens where its schemas are not registered). Each error goes on
the node or port Graphs.md §5 puts it on. The importer makes the asset
even when there are errors; their text goes on the asset (`Errors`)
and the import gives warnings.

**Live values** are Graph Toolkit's port previews (spike S3). In Play
Mode, ten times a second, every open mapping graph shows at each output
port the value it has for the newest stream of the `LinkGraphMap` that
runs it: the selected one, else the first found. A preview is drawn
only while the graph is open in its window.

**A new graph** is made from two schemas registered with Control
Channels: from *Assets > Create > Sonosthesia > Link > Mapping Graph*,
which asks for them in a small window of its own, or from the
Inspector of a `LinkGraphMap`, for its two channels. It is the graph
`LinkGraph.NewFor` gives, as in the hub. *Assets > Sonosthesia > Link >
Export Mapping Graph* writes a `.linkgraph.json` file (to `Link/Graphs`
by default), and *Import Mapping Graph* makes an asset from one. The
Inspector of `LinkGraphMap` shows the graph's errors against the two
channels, what the map counted, and, in Play Mode, the newest stream's
values.

### 25.13 The scenes (M10)

Four scenes in `Unity/Assets/Scenes/Link/Phase4` show graphs worked
in a scene and by the hub ([Demos](Demos.md) §6). `LinkPhase4Builder`
makes them, and their five graphs go one way only. Each is written as
a graph file and imported into a `.linkgraph` asset by the editor of
§25.12, which lays it out. What the asset then holds, as the editor
exports it, is written to `Link/Graphs` and into the routes of the
scenes' hub sessions (version 2). So the scene, the window and the hub
work the same text. The Rust test `scene_sessions` checks each session
against its file, and the scene tests check each file against its
asset.

**Who works a graph.** A scene works its graphs with `LinkGraphMap`
and needs no hub. With the hub and the scene's session, the route
reads the same source. Writing the destination twice would draw each
stream twice, so `LinkGraphHandOver` switches the map off while the
hub demands the source (`LinkChannelShare.Wanted`: Protocol.md §16.2),
and the hub writes the destination, shared writable. When the hub
goes, the map takes the graph back. Scene 4 works one graph in both
places at once, into two channels, and draws the difference.

**The difference between the two places.** Against the scripted hub,
whose route works the graph with the engine of §25.10, the echoes'
pressure differs by a median of 0.0001 and a peak of 0.08. The hub's
echo comes one frame after the scene's, and the peak is that frame
on the attack. In Play Mode on the system's clock, the median was
0.0005 and the peak 0.39 over 6.5 s, the Editor's frames being uneven.
Pairing needed care. The scripted fingers reuse their pointer ids,
and a finger comes back while its last echo still releases, so each
side's newest stream of a pointer is paired. Pairing the first found
gave peaks of 0.74 that were not the graph's.

**Held streams in Unity.** A graph that holds (an envelope releasing)
keeps a destination stream after its source ends. In the hub the
stream stays live until the graph lets it go. In a scene, the map
ends it with its source and lengthens its tail step by step (§25.11).
So a held glow is a released stream there, and Phase 3's `LinkGlowDot`
dimmed it by its tail's progress: the glow faded twice, once by the
envelope and once by the tail. It has a switch, *Fade In Tail*, on
for Phase 3 and off for Phase 4's scenes. A glow there is drawn at the
level the graph gives until it is freed. The scene tests count a glow
as gone when it is freed, not when it is released.

**Declared ranges in a scene.** Scene 3 registers a schema of its own,
`centredPointer`: the fields of a pointer with positions from -1 to 1
and speeds to 8. It registers it with Control Channels and with Link's
table of ranges (§25.10), so its description gives the hub the ranges
too. The graph `pad glow`, whose remaps take `declared` ranges, draws
the same picture from `pad` and from `centred`: the same size to
10⁻⁴, the same tint, and the same level to 5·10⁻³ after a change,
since the right pad's stream passes one map more and its filter may be
a step behind. Phase 3's `glow` schema still declares no ranges, so a
remap into it is given its output range in the graph.

**The client's local clock.** `LinkConnection.LocalClock` was read only
when the client was made, which a scene's connection does as it
opens, before a test can give it a manual clock. In scene 4, the
client's hub clock then followed wall time while everything else
followed the manual clock. Records lagged 1.38 s and crept by half a
millisecond a frame, and the hub's echo differed by a median of 0.16.
Making a new client when the clock changes broke twelve Phase 3 tests,
because the directory, the status and the shares keep the client they
were first given. Now `LinkClient.UseLocalClock` changes the clock of
an idle client, and the connection's setter disconnects the client and
gives it the clock. The client is the same object, so what holds it
keeps it, and it connects again at the next step.

**Quiet empty graphs.** Graph Toolkit saves a graph while it is being
made, before it has nodes, and the importer warned then that it had no
Source or Destination. It now warns only of a graph with nodes.

### 25.14 What a graph costs (M11)

The plan's budgets (D32) were:
- no allocation on a stream's path;
- a record through a graph that does what Phase 3's six assignments
  did costs at most twice what it cost then;
- the hub delay of a MIDI message unchanged while a hundred streams
  tick.

All three hold. Measured on this Mac (Apple silicon), the hub in
release and Unity's Editor in its usual Debug code. Unity's engine was
also measured with the Editor switched to Release code, as a player
runs it, then switched back. A player's IL2CPP was not measured.

**An evaluation by graph size.** Both engines time the same graphs,
made by the same rule:
- `math n`: a float through `n` nodes, multiply and add in turn;
- `time n`: a float through `n` *Smooth* nodes;
- the five graphs of the scenes, read from `Link/Graphs`.

Each test evaluates a hundred streams 2,000 times, their source fields
changed at each step. The hub's numbers come from
`channels/tests/m11_cost.rs`, Unity's from `LinkGraphCostTests` (the
graph package, explicit, category `LinkPerformance`; reports in
`Unity/Temp/LinkPerformance`). Nanoseconds for one evaluation of one
stream:

| Graph | Nodes | Hub (Rust, release) | Unity (Editor, Release code) | Unity (Editor, Debug code) |
| --- | --- | --- | --- | --- |
| math 1 | 4 | 4.6 | 25 | 66 |
| math 16 | 19 | 31 | 94 | 245 |
| math 64 | 67 | 115 | 276 | 808 |
| math 256 | 259 | 440 | 1,128 | 3,083 |
| time 1 | 4 | 8.5 | 44 | 120 |
| time 16 | 19 | 221 | 370 | 652 |
| time 64 | 67 | 997 | 1,239 | 2,345 |
| time 256 | 259 | 4,551 | 4,615 | 9,211 |
| strike glow | 9 | 28 | 135 | 303 |
| touch level | 12 | 43 | 144 | 340 |
| pad glow | 12 | 37 | 225 | 378 |
| pad centred | 7 | 22 | 51 | 140 |
| pad echo | 5 | 20 | 103 | 186 |

What the table shows:
- The cost grows with the nodes and nothing else.
- A node of arithmetic costs 1.7 ns in the hub, 4.3 in Unity's
  Release code and 12 in its Debug code.
- A *Smooth* node computes an exponential at each evaluation. It costs
  16 to 18 ns in the hub and in Unity's Release code, and 36 in Debug.
- The graphs of the scenes cost 20 to 43 ns an evaluation in the hub,
  and 51 to 225 ns in Unity's Release code. At a hundred streams and
  60 frames a second that is at most 1.4 ms a second.
- In the first run, the hub's smallest graphs were not yet warm (17 ns
  for `math 1`); the second run is the one given.

**Phase 3's mapping, converted.** A route of Phase 3's form is
converted to a graph when it binds (§25.4). Through it, Phase 3's
six-field route (`s3_the_cost_of_a_record_through_six_fields`,
release, encoding included) costs what it did as assignments. The
budget was twice.

| Streams in a frame | Phase 3, assignments | Phase 4, the converted graph | Bytes a record |
| --- | --- | --- | --- |
| 100 | 0.26 µs | 0.27 µs | 22.5 |
| 16 | 0.45 µs | 0.41 µs | 36.1 |
| 1 | 0.62 µs | 0.40 µs | 51.1 |

**The hub delay of MIDI while routes run.** S4's run on the engine
(`core/tests/s4_ticks.rs`, release) and Phase 3's S3 run
(`s3_routes.rs`, whose routes are now graphs) were each run twice:
- With routes, the median was 11 to 12 µs and the p99 16 to 17 µs
  (once 26). With no route: 13 to 15 µs and 17 to 21.
- A tick of a hundred streams through twenty nodes costs 40 to 46 µs,
  encoding included.
- The worst single note of 3,000 reached 1 to 2.4 ms in some runs,
  with routes and without them alike. It is the machine's, as in
  Phase 3 (§24.3).

**A step of `LinkGraphMap` beside *Map*.** The test is
`M11_AStepOfAGraphMapBesideAMap`. On a channel hub of a manual clock,
a hundred streams each have three fields set a frame. *Map* of
Control Channels and `LinkGraphMap` do the same four things (two
remaps, a curve of the default keys, a constant), and their outputs
agree. Each rig is timed against a rig with no operation, best of five
runs of 600 frames:

| Code | No operation | *Map*, over it | `LinkGraphMap`, over it |
| --- | --- | --- | --- |
| Debug | 28.8 µs a frame | 759 ns a stream | 805 ns a stream |
| Release | 12.3 µs a frame | 343 ns a stream | 393 ns a stream |

A graph in a scene costs what *Map* costs, 6 to 15 % more. Most of a
step is the operation's work on the channels, which both share
(`FollowOperation`), not the evaluation. Neither allocates.

**The difference between the two places in scene 4, with the real
hub.** `M11_OneGraphTwoPlacesThroughTheReleaseHub`
(`LinkPhase4PlayTests`, explicit) plays scene 4 in Play Mode for 20 s
at 60 frames a second. The release hub has the scene's session loaded,
so the route works the same file as the scene. Four runs:
- Paired frames: about 1,094 of 1,172.
- Difference of the echoes' pressure: a median of 0.0004 to 0.0006,
  a 90th percentile of 0.008 to 0.010, a 99th of 0.034 to 0.056, and a
  peak of 0.08 to 0.30. The peak falls on an attack, where the hub's
  echo is a frame late.
- The hub's echo comes back to the client a median of 0.22 to 0.26 ms
  after the pad's stroke.
- The share begins it a median of 16 to 17 ms after, at the next
  frame. The p99 was 21 to 87 ms when an Editor frame was slow.

So the hub works a graph as the scene does, and the difference is the
frame the trip costs. The scripted hub's figures (§25.13) are the same
graph without the trip.

**Allocation.**
- The hub's engine allocates nothing once warm
  (`a_graph_route_of_time_allocates_nothing_once_warm`, §25.6), nor
  does a converted mapping (`a_bound_route_allocates_nothing_per_record`).
- In Unity, `LinkGraphMap` allocates nothing while streams pass:
  `NothingIsAllocatedWhileStreamsPass` (§25.11), and 0 bytes in each
  run above.
- Scene 4 in Play Mode with the release hub allocated a median of
  12,371 B a frame on every thread (*GC Allocated In Frame*). In the
  same Play Mode, with the scene's objects inactive, the Editor alone
  allocated 13,287 B a frame. So the scene, its shares, its map and
  its labels add nothing that can be told from the Editor's own.

### 25.15 The earlier scenes against the hub of 0.3 (M12)

The eighteen scenes of phases 1 to 3 were played in Play Mode against
the release hub of 0.3 (`LinkEarlierScenesTests`, explicit, 4 s a
scene). Each connected with no problem. Phase 3's six hub sessions are
of version 1, routes of assignments. The hub converts each mapping to
a graph when it binds (§25.4) and keeps the route of the earlier form
(Channels.md §7). Each session loaded with no error, and its routes,
nine in all, were bound. The deeper explicit tests of those phases,
against the release hub and the mock, passed too.

**Delays through the hub are Phase 3's.** Phase 3's
`core/tests/m13.rs` was run again in release:
- a loop back to a peer: a median of 229 to 238 µs;
- a pitched strike to its note-on: 120 to 145 µs.

Phase 3's table (§24.10) says 192 and 101 to 103. To tell the graphs
from the day, the hub as committed at the end of Phase 3 was built
from a scratch worktree, and the two run in turn three times:

| Hub | A strike to its note-on (median) | A loop back to a peer (median) |
| --- | --- | --- |
| Phase 3 | 124–141 µs | 207–234 µs |
| Phase 4 | 128–145 µs | 229–236 µs |

The two are alike. The machine was slower that day than on Phase 3's,
and a converted route costs what an assignment did (§25.14). Through
scene 7 the figures are Phase 3's too:
- round trip 0.18 ms;
- a stroke back at arrival 0.43 ms, begun 16.5 ms;
- the hub's own strike to bytes 9.0 ms.

**Scripted strokes follow the view.** A scripted pointer provider (of
Control Channels) reads strokes in viewport coordinates. The builders
of phases 3 and 4 wrote them from points of a pad seen at 16:9
(`LinkPhase3Builder.StrokeAspect`), once. In a Game view of another
shape, the same viewport point is elsewhere in the world. In a nearly
square view (1482×1179), the second stroke of `2 Shared Channels`
missed its pad, and that scene's play test failed; at 16:9 it passed.

`LinkStrokesFollowView` (demo scripts) now holds the point of the
world behind each point of each stroke. When the camera's pixel size
changes, it projects them again, writing the strokes' points in place:
the script is not restarted and nothing is allocated. The builders
give it to every pad they script (`LinkPhase3Builder.ScriptOnPad`,
which records the points as the strokes are made). The interaction
package is not changed.

## 26. Ease of use (Phase 5)

What [Phase 5](Done/Phase5-EaseOfUse.md) built (2026-12-23): ranges that do not stop a
first mapping, smaller defaults, protocol 0.4, a window in the Unity
Editor, a route's graph taken into Unity and sent back, the hub window's part, and the first tutorial done again on all of
it.

### 26.1 What the spikes found (M1)

| # | Question | Found |
| --- | --- | --- |
| S1 | A client of the Editor's own | It works in Edit Mode, driven from `EditorApplication.update`. The project enters Play Mode without a domain reload, so one connection lives through it. After a script reload it is made again, as one new peer with one socket and one thread; when the window closes none is left |
| S2 | The cost of reading live streams | About 51 µs for three channels and six streams in Play Mode. Reading the scene (`FindObjectsByType`) costs 160 to 250 µs, so it is done twice a second and the streams ten times (§26.6 has the final figures) |
| S3 | A graph as the result of a command | `CommandResult` gains an optional value after its text. A client of 0.3 reads up to the text and ignores the rest. A text is at most 65,535 bytes |
| S4 | The hub's programs started from the Editor | An Editor started from the Dock has only the system's `PATH`: no `cargo`, no `npm`. The built programs run directly; `q` and a new line stop the headless hub in about 0.1 s |
| S5 | What the fallback to 0 to 1 changes | Nothing in the committed sessions and graphs. One node of the fixture `graph/errors.json`, which was there for that error |
| S6 | A `.linkgraph` rewritten while open | Making the asset again blanks its Graph Toolkit window. Changing the graph in place (record for undo, remove the nodes, fill, save) works, can be undone and keeps the asset's GUID. An option's label is separate from its id, so labels can change under saved assets |

### 26.2 Ranges that were not declared

An option left at `declared` takes the range of what feeds it. When
none is declared it takes **0 to 1**, and the node carries the
**warning** `no-range` (Graphs.md §3). Before, it was an error, and it
stopped the first mapping of nearly every newcomer, since a channel of
`empty` and added fields declares nothing.

A warning never stops a route. It travels apart from the errors:
`routes/<name>/warnings` in `hub/state`, `link-graph check` (which
exits with 0), `LinkCompiledGraph.Warnings` and the `Severity` of a
`LinkGraphError` in Unity. Both editors write on the node what was
taken.

The reason for a warning and not silence: a field that runs 0 to 127
is then mapped wrongly, and the text has to say why.

**A range for an added field** is a row of the component *Link Field
Ranges* (`LinkFieldRanges`, in the graph package): channel, field,
least, most. It registers them in `LinkSchemaRanges`, in Edit Mode
too, where shares and maps already look. The table is keyed by the
schema's name, so two channels of one schema share a field's range:
the first declared holds, and the component says so. A range that a
script registered is never replaced.

**A schema by name.** A route's end in a session file may give its
schema as text: `"pointer"`, or `"empty: x:fixed, level"` as a channel
hub's row writes it. The hub, `link-graph` and Unity read both forms;
the hub's window writes the full one.

### 26.3 Smaller defaults

- **A new share** is `Readable`, with the first channel not yet
  shared.
- **`First Found` tries this machine too** (Protocol §13). A hub
  started with `--local-only` is not advertised, so a default
  connection never found the safest hub there is. The client now also
  tries `127.0.0.1:47400`; a hub found on the network before that one
  answers wins. With neither, `LastProblem` names what was tried.
- **`hub.sh`** builds `link-probe` and `link-graph` with the rest and
  runs them (`probe`, `graph`). `link-graph new` writes a graph file,
  or a route into a session. The probe stays within the range of
  `pointer`.

### 26.4 Protocol 0.4

- `peers/<id>/version`, so that an old program is seen as old.
- `routes/<name>/warnings`, and `routes/<name>/revision`: a **hash of
  what the graph does** (53 bits; the places of nodes are left out).
  The plan asked for a number that rises. A hash is the same after an
  undo and after the hub starts again, where a count is not. So it
  says that two graphs *differ*, and never which is newer.
- The call `graph` on `routes/<name>` answers with the route's graph
  as a graph file. It changes nothing and any peer may ask.

A hub of 0.4 reads a client of 0.3 and the reverse.

### 26.5 The Link window

*Window > Sonosthesia > Link*, in the Editor assembly
`Sonosthesia.Link.Channels.Editor` of the bridge package. Nothing of
it is in a player, and no runtime type has a field for it.

```mermaid
flowchart LR
    SC["open scenes"] --> M["LinkSceneModel<br/>twice a second"]
    H["hub/state"] --> W["LinkHubWatch<br/>its own client, kind tool"]
    F["a session file"] --> S["LinkSessionFile"]
    M --> P["LinkProblems"]
    W --> P
    M --> S
    P --> V["LinkWindow"]
    M --> V
    W --> V
    S --> V
    V -- "a click, one step of Undo" --> A["LinkSceneActions"] --> SC
    V --> T["LinkTestStream<br/>Play Mode"] --> SC
    V --> R["LinkHubProcess"]
```

- **It reads, and acts only on a click.** Every action is one step of
  Undo; the window never saves a scene. It asks the hub for a graph or
  sends it one (§26.7), and nothing else.
- **Which hub**: a typed address, else the hub the window started,
  else where the scene's connection goes, else the first found. It
  says which it took and why. The address of a hub it started is read
  from what the hub prints, because **a hub silently takes another
  port when 47400 is in use**.
- **Outside Play Mode it says so first**, with a *Play* button: a
  scene declares its channels to the hub only while it plays, unless
  its connection has *Connect In Edit Mode*. The owner was stopped by
  this at the first try.
- **Problems are asked again at each reading.** Components keep old
  answers in Edit Mode: a channel hub remembers a name that was asked
  for, and a *Stream Pool* that woke before its channel hub (after a
  script reload) says there is none. The window drops the second and
  offers *Look again* for the first.
- **Sections are made again only when what they show changes**, so a
  value being typed survives the ten draws a second. The bars of the
  streams are kept and written in place.
- **Ranges are edited on the field's own line**, and not in a dialog
  as the plan had it: the range is wanted where its absence is seen.
- **A test stream** is refused on a channel that an operation writes,
  which has one writer.

In the hub's window, **the ends of a new route are lists** of the
channels shared now, filled in with a likely pair (`suggestedEnds` in
`routes.ts`). An end not chosen follows what is shared; one whose
client left stays and says so; `owner/channel` can still be typed for
a client that is not connected.

**A graph file of a route's name is offered beside the route**
(Graphs.md §2), which is how a graph worked on in Unity returns to a hub
that accepts none from tools (§26.7). It is offered and not taken, since
the hub's session is its user's. `Hub::graph_offers` compares
revisions, so nodes moved offer nothing, and holds the file's time
against the last change of the route's graph, so an old file does not
come back after an edit. Each route keeps that time in memory only: for
a session loaded it is the session file's.

**A route that waits is not in error** (`waitingFor` in `routes.ts`): it
is what every session looks like before its clients start, and a red
count at each start teaches its reader to ignore it. The same rule is in
Unity's `LinkRouteInfo.IsWaiting`. Warnings are counted apart, and are
drawn on their node.

### 26.6 What the window costs

`LinkWindowCostTests` (explicit, category `LinkCost`), Play Mode,
eight channels of eight streams set each frame, the release hub, each
state twice; the two runs agreed:

| Window | Main thread, median | Allocated a frame, median (mean) | A draw, median (95 %) |
| --- | --- | --- | --- |
| Closed | 16.6–16.7 ms | 10,211 B (10.3 kB) | |
| An empty window | 16.7 ms | 10,211 B (10.3 kB) | |
| Hidden behind a tab | 16.6 ms | 10,211 B (10.3–10.4 kB) | none |
| Open | 16.6–16.7 ms | 10,211–10,247 B (11.1 kB) | 20 µs (0.7 ms) |
| Open, all eight channels unfolded | 16.8 ms | 10,299–10,391 B (12.2–12.7 kB) | 1.4 ms (2.0 ms) |

- The 10 kB are the Editor's own. Closed or hidden, the window adds
  nothing. The frame is held to 60 a second, so the median shows only
  that no frame was lost; with every channel unfolded the 95 % point
  rises from 20 to 25 ms.
- What an open window allocates, it allocates in its draws. **A
  stream's path allocates nothing** with it open
  (`AStreamsPathAllocatesNothingWithTheWindowOpen`), nor does its
  connection (0 bytes in 1,000 updates against the release hub).
- The first run, against the hub in memory of the tests, showed 14 kB
  a frame more even when hidden: it was that hub's, not the window's.

**Measured again at the close (M10)**, this time with the frame not
held to 60 a second, so that a cost would show in the median (about
2,300 frames a state, two runs each):

| Window | Main thread, median (95 %) | Allocated a frame, median (mean) | A draw, median (95 %) |
| --- | --- | --- | --- |
| Closed | 1.02–1.04 ms (1.21–1.25) | 10,473 B (10.6 kB) | |
| An empty window | 1.01–1.02 ms (1.20–1.24) | 10,473 B (10.6 kB) | |
| Hidden behind a tab | 1.01–1.03 ms (1.13–1.18) | 10,473 B (10.6 kB) | none |
| Open | 1.01–1.06 ms (1.15–1.21) | 10,473 B (10.6 kB) | 8 µs (0.24 ms) |
| Open, all eight channels unfolded | 1.06–1.07 ms (1.22–5.37) | 10,473 B (10.7 kB) | 0.55 ms (0.79 ms) |

Closed, hidden and open are the same within the runs' own spread.

### 26.7 A route's graph, in the hub and in Unity

A route's graph is the hub's session's. Any peer may read it. A
**tool** may replace it, once the hub's user has allowed it; for a hub
that does not, the graph goes back as a file:

```mermaid
sequenceDiagram
    participant W as Link window (Unity)
    participant H as Hub
    participant P as Hub's window
    W->>H: call graph on routes/&lt;name&gt;
    H-->>W: a graph file, with its revision
    Note over W: beside the scene, as &lt;name&gt;.linkgraph
    Note over W: changed in Graph Toolkit, saved
    alt the hub accepts graphs from tools
        W->>H: Send: call set-graph, with the revision it replaces
        H-->>W: the new revision, or why not
        H-->>P: the route's new graph, one step of Undo
    else it does not
        W->>W: Export: Link/Graphs/&lt;name&gt;.linkgraph.json
        P->>H: which files are newer and differ
        P->>H: Import, on a click
    end
```

**Who may send one.** The owner decided in Phase 3 that a scene changes
nothing in the hub, and on 2026-12-23 that a tool may send a graph.
Both hold: the call `set-graph` (Channels.md §4.1) is refused to a peer
of any kind but `tool`, whatever the switch says, and the Link window's
own connection is the only one of Unity's that is a tool. The switch
*Accept graphs from tools* is in the hub's window, off until its user
puts it on, and kept in the hub's settings (`--accept-graphs` for one
run, which a headless hub needs). `hub/accepts-graphs` tells it, so
that Unity dims the button and says why, and does not find out by being
refused.

**What protects a working route:**
- The sender names the revision of the graph it replaces. A graph
  edited in the hub meanwhile has another, and the call is refused
  where a plain write would lose the edit without a word.
- A graph with an error against the route's schemas is refused with the
  first error, and the route goes on with the graph it has. The hub's
  own window does take such a graph, since a draft there is half made
  most of the time; one that is sent is meant to work.
- Only the graph changes: not the route's name, ends, rate or switch.
  Its tick follows the rule of the window (Graphs.md §6.3).
- A route open in the hub's window shows the graph sent, says who sent
  it, and takes it back with Undo. One not open there has no Undo, so
  Unity asks first when both sides changed.

**The asset remembers its route** in its importer's user data (its
`.meta`): the route, the hub's revision when a click last compared the
two, and a mark of the graph as taken and as exported. A mark is a hash
of `LinkGraph.Canonical()`: nodes, options, values and wires, in one
order, without places. The state follows:

| The hub's revision | The asset | State |
| --- | --- | --- |
| as remembered | as taken | *graph as in the hub* |
| as remembered | as exported | *exported: Import it…* |
| as remembered | otherwise | *changed here* |
| another | as the hub's graph is now | *graph as in the hub* |
| another | as taken or as exported | *hub's graph differs* |
| another | otherwise | *changed here and in the hub* |

A revision is the hub's own affair and Unity does not compute one, so
in the last three rows the window asks the hub for the graph, once a
revision, and compares marks. That is also how it learns that the hub
took an export: the hub's revision changes, and its graph is the
asset's.

**Changed in place.** *Get graph* on an asset that exists removes the
nodes and fills the graph again, which keeps its GUID and its open
window. Undo is recorded only while a window shows the graph: without
one Graph Toolkit restores a graph with no wires.

**A graph made where one was deleted gets an identity of its own.**
Graph Toolkit forgets a deleted graph only while one of its windows is
open. Unity gives an asset made at the same path the deleted one's
GUID, so after a script reload Graph Toolkit could give the deleted
graph for the new asset, and a save wrote it over the new one: this
happened at M9. `LinkGraphConvert.Build` now makes such a graph under a
name never used and moves it into place, which keeps its GUID. Writing
a `.meta` with a new GUID first does not work: Graph Toolkit asks for
the GUID before Unity reads it.

**Run in the scene** adds a *Link Graph Map* from the route's source.
A channel has one writer, and the destination is usually written by the
hub, so the map then writes a copy, `<name>-local`, and the two can be
compared.

**One set of names.** Options and ports have the catalogue's names in
both editors.

### 26.8 What it changed for a first mapping

The [tutorial](Tutorials/ChannelsAndMappings.md) is the measure. It was
counted before the phase and again once rewritten (M9):

| Measure | Before | Now |
| --- | --- | --- |
| Lines of script before a stream is seen moving | 107 | 0 |
| Errors and warnings met doing nothing wrong | 4, or 5 with a local hub | 0 with the range declared, one warning without |
| Times the mapping's graph is made | 2 | 1, and one click to have it in the scene |
| Numbered steps to both mappings running | About 26 | 16 |
| Places to look to learn why nothing moves | 5 | 1 |

The plan aimed at half the steps, 13. What is left is mostly the route,
which is made in the hub's window: a tool may send a graph to a route
that exists (§26.7), and none makes a route. The files that the tutorial prints are read
by a test, `Link/Hub/channels/tests/tutorial.rs`.

### 26.9 The hub's delay, and the earlier scenes (M10)

**A graph asked for or sent does not hold back a note.** Release hub in
process, a note a millisecond for three seconds, a route with a graph of
63 nodes (`m10_notes_while_a_graph_is_asked_for` in
`Link/Hub/core/tests/route_graph.rs`, ignored, two runs of each):

| Meanwhile a tool | Hub delay of a note, median | p99 | Worst |
| --- | --- | --- | --- |
| does nothing | 9 µs | 17–18 µs | 122–252 µs |
| asks for the graph 100 times a second | 8–9 µs | 13–14 µs | 60–105 µs |
| sends one 100 times a second | 9 µs | 17 µs | 64–79 µs |

The worst of 3,000 notes is the machine's: it is highest with nothing
asked.

**The twenty-two scenes of phases 1 to 4** were played in Play Mode for
4 s each against the release hub of 0.4 (`LinkEarlierScenesTests`,
explicit). Each connected with no problem. The sessions of phases 3 and
4 loaded with no error, Phase 3's routes still of the earlier form and
Phase 4's as graphs, and each route between the scene's own clients was
bound.
