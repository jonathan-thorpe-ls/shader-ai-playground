# Link - Design

The architecture of Link, and the reasons for the decisions taken so
far.

**Phase 1 built** (2026-12-17 to 2026-12-18; its plan and log are
[Done/Phase1-HubAndUnityClient.md](Done/Phase1-HubAndUnityClient.md)):
the specification and its fixtures, the hub (§3) with its application,
the mock of Live (§10), the Unity client (§13) and seven scenes exist
and are tested, and the delays are measured (§7.1). Live and Max for
Live (Phase 2) and what comes after are not built: a chapter or
paragraph that describes something not built says so with
**Not built**. Phase 2 has a plan, written on 2026-12-18 and not
started ([Phase2-AbletonLive.md](Phase2-AbletonLive.md)); what was
checked on the Mac about Live and Max while planning is in its §4.2,
and comes to this page when its spikes are run. The owner's decisions are in §15.1; the planner's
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
        LP["Link/Live<br/>Max for Live patches<br/>(later phase)"]
        LM --> HC
    end
    subgraph unity["Unity/Packages"]
        UC["com.sonosthesia.link<br/>client: protocol, transport,<br/>discovery, feeds, commands"]
        MI["com.sonosthesia.midi<br/>(MIDI section)"]
        UC --> MI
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
| Max for Live patches | `Link/Live` | Max, with scripts | 2 |
| Unity client | `Unity/Packages/com.sonosthesia.link` | C# | 1 |
| Demo scenes | `Unity/Assets/Scenes/Link` | | 1 |

The Unity client depends on one other Sonosthesia package:
`com.sonosthesia.midi`, the leaf package of the
[MIDI](../MIDI/Overview.md) section, for the message type and the
input and output interfaces (§12). It knows nothing of Control
Channels; notes reach that section through the MIDI section's bridge
(§14).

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
| `link-hub-app` | `Link/Hub/app` (`src-tauri` for the Rust, `src` for the window) | The core with a window: Tauri 2 (2.13), and the window in TypeScript with Vite, no framework (D4) |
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
replaced several times a second. Closing the window stops the hub with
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
Vitest 5.1 and `@tauri-apps/cli` 2.13 to build and test it.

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

- **macOS**: an application can create virtual ports through CoreMIDI,
  so the hub can appear as a port by itself **[memory]**.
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

The shape of the mock's tree, and the commands it takes, are a guess at
what the patches will offer, made from the names of the Live Object
Model **[memory]**. Phase 2 corrects them against Live. A client
written against the mock may need changes then, and this risk is
accepted in return for starting the Unity side now.

**Built** (Phase 1 M11 and M12): the crate `link-mock`, a library and
the binary `link-mock`. Its engine (`Mock`) has no clock and no
network: it is given hub times and commands and returns the frames to
publish, which is what makes it deterministic and testable. The runner
connects through the hub core's peer, declares the two feeds, sends a
snapshot and the time, then sleeps until the next thing to do or a
command; it connects again a second after the hub goes.

*Files* (`Link/Live/Mock/sessions`, read with `--session` and
`--script`; the demo pair is built in). Bars are counted from 1 in
them, as a workstation shows them.

| File | Holds |
| --- | --- |
| Session | Name; tempo and signature at bar 1; `changes`, the tempo and signature map, each at a bar; `loop_bars`, after which the transport goes back to bar 1; the number of clip slots; tracks with name, colour, volume, mute, clips (name, length in bars, colour; `null` for an empty slot) and devices with parameters (name, value, min, max) |
| Script | Events at bars: `launch` a track's clip, `stop` a track, `ramp` a parameter to a value over some bars (a step a sixteenth note), `mute` a track. They play again after each loop |

The demo session has four tracks of up to four clips, tempo 120 in 4/4,
96 from bar 9, 3/4 from bar 13, and a loop of 16 bars (33.5 s).

*Time* (`live/time`). Each section of the map is a segment. A frame
carries the current segment, every later section and the jump back to
bar 1 at the loop's end, so a client knows a change of tempo or
signature, and the loop, before they happen. The bar origin of each
segment keeps the bars counted from the start of the session across a
change of signature. A frame is sent when the transport starts, stops
or continues, at the loop's jump, and when the tempo is set.

*The tree* (`live/state`):

| Path | Value | Set | Actions |
| --- | --- | --- | --- |
| `song` | | | `start` (from bar 1), `stop`, `continue` |
| `song/name`, `tempo`, `numerator`, `denominator`, `playing` | text, float, integer, integer, bool | `tempo` (20 to 999), `playing` (as stop and continue) | |
| `tracks/<i>` | | | `stop` (at the next bar) |
| `tracks/<i>/name`, `colour`, `mute`, `volume`, `playing_slot` | text, colour, bool, float, integer (−1 for none) | `mute`, `volume` (0 to 1) | |
| `tracks/<i>/clips/<j>` | | | `launch` (at the next bar), only where there is a clip |
| `tracks/<i>/clips/<j>/has_clip`, `name`, `colour`, `length`, `playing`, `triggered` | bool, text, colour, float (beats), bool, bool | | |
| `tracks/<i>/devices/<k>/name`, `parameters/<p>/name`, `value`, `min`, `max` | text, then float | `value` (within min and max; it takes over from a ramp) | |

A launch, or a track's stop, waits for the next bar, as Live's launch
quantisation of one bar does; the slot is `triggered` until then. A
launch while the transport is stopped happens when it plays. A tempo
set holds until the next change of the map. Every other set is refused
as a node that cannot be set; a value of the wrong type or range as one
the node does not take; an action the node did not list as no such
action.

**Measured** (M12, `M11_M12_...`, release hub and mock on this machine,
the client in the Editor): a launch's result came back 4.7 ms after it
was sent and its `triggered` state 5.2 ms after, read by a test loop
that sleeps 2 ms; the clip played at the next bar.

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
  ephemeral port, to the multicast group and to this machine, and a
  responder answers such a "legacy" query by unicast to the port it
  came from (RFC 6762 §6.7). Spike S2 checked that `mdns-sd`, the hub's
  crate, does so (it answers at once, with TTLs capped). The browser
  connects to the address the answer came from. The browser is tested
  on a built answer. Its run against the real hub is the explicit test
  `M7_TheBrowserFindsTheRealHub`, **not yet run**: a hub that announces
  itself listens on the network, and its first run shows the system's
  firewall prompt, which is the owner's to answer (Phase 1 rule 11).
  It is to be run after that answer.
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
`LinkDependencyTests` fails otherwise.

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.Link` | `Runtime/Core` | Everything but the components. No engine references; refers to `Sonosthesia.Midi` only |
| `Sonosthesia.Link.Unity` | `Runtime/Unity` | The components (§13.6) |
| `Sonosthesia.Link.Tests.EditMode` | `Tests/EditMode` | The fixtures, the client against `ScriptedHub`, the dependency, allocation; explicit spikes against the real hub |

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
Given a `ScriptedHub`, it connects to that hub in memory and pumps it
each frame: this is how the scenes' tests run, and how a scene can be
shown with no hub.

Feed components below it name a feed and find the connection in their
parents, as the components of Control Channels find their channel hub.
Nothing is dragged from one object to another: `LinkMidiInput` (a
`MidiInputComponent`), `LinkMidiOutput` (a `MidiOutputComponent`),
`LinkClock`, `LinkStateMirror`.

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
4. How a Max for Live patch reaches the hub with the least delay: a
   script over WebSocket, or Max's own UDP objects. The mock, in Rust,
   does not answer this. Spike S5 of the
   [Phase 2 plan](Phase2-AbletonLive.md) (§5.3) is to measure it, with
   a MIDI Remote Script in Python as a third candidate.
5. Whether the mock should also publish the notes of its playing clips.
6. Whether the specification should be split into several files as it
   grows, and whether it carries its own version history.
