# Live Link - Design

The architecture proposed for Live Link, and the reasons for the
decisions taken so far.

**Not built: everything on this page is a proposal.** The section was
started on 2026-12-17 and has no code. The owner's decisions of that
day are in §14.1; the rest is the planner's and is listed for
confirmation in [Backlog](Backlog.md) §2 and
[Phase 1](Phase1-HubAndUnityClient.md) §2.2. As each milestone of a
phase is built, its part of this page is corrected against the code and
its **Not built** mark removed.

Facts marked **[memory]** were written from the planner's memory and
not checked against a source. The first milestone of Phase 1 checks
them.

## Contents

1. [Vocabulary](#1-vocabulary)
2. [The parts and where their code lives](#2-the-parts-and-where-their-code-lives)
3. [The hub](#3-the-hub)
4. [Feeds](#4-feeds)
5. [The wire format](#5-the-wire-format)
6. [MIDI on the wire](#6-midi-on-the-wire)
7. [Clocks and delay](#7-clocks-and-delay)
8. [Musical time](#8-musical-time)
9. [State feeds](#9-state-feeds)
10. [The mock of Live](#10-the-mock-of-live)
11. [Discovery](#11-discovery)
12. [The Unity client](#12-the-unity-client)
13. [The bridge to Control Channels](#13-the-bridge-to-control-channels)
14. [Decisions and their reasons](#14-decisions-and-their-reasons)
15. [What 1.x showed](#15-what-1x-showed)
16. [Open questions](#16-open-questions)

## 1. Vocabulary

Two words that the brief uses are already taken in this repository, so
this section avoids them.

| Word | Meaning here | Not to be confused with |
| --- | --- | --- |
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
        HC["Link/Hub<br/>Rust workspace: protocol crate,<br/>hub core, headless binary,<br/>Tauri application"]
        LM["Link/Live/Mock<br/>the mock of Live"]
        LP["Link/Live<br/>Max for Live patches<br/>(later phase)"]
        FX["Link/Fixtures<br/>frames as bytes, with<br/>what each decodes to"]
    end
    subgraph unity["Unity/Packages"]
        UC["com.sonosthesia.livelink<br/>client: protocol, transport,<br/>discovery, feeds, MPE notes"]
        UB["com.sonosthesia.livelink.channels<br/>bridge to Control Channels"]
        CH["com.sonosthesia.channels"]
        UB --> UC
        UB --> CH
    end
    FX -. "tested against" .- HC
    FX -. "tested against" .- UC
    FX -. "tested against" .- LM
```

| Part | Where | Language | Phase |
| --- | --- | --- | --- |
| Hub | `Link/Hub` | Rust; TypeScript for the user interface | 1 |
| Mock of Live | `Link/Live/Mock` | TypeScript on Node (proposed, §10) | 1 |
| Max for Live patches | `Link/Live` | Max, with scripts | 2 |
| Fixtures | `Link/Fixtures` (proposed) | Data files | 1 |
| Unity client | `Unity/Packages/com.sonosthesia.livelink` | C# | 1 |
| Bridge to Control Channels | `Unity/Packages/com.sonosthesia.livelink.channels` | C# | 1 |
| Demo scenes | `Unity/Assets/Scenes/LiveLink` | | 1 |

The client package depends on no other Sonosthesia package. The bridge
is the only package that depends on both the client and
`com.sonosthesia.channels`, as `com.sonosthesia.channels.signals` and
`com.sonosthesia.procgeo.signals` do for their two sides.

The wire format has three implementations in Phase 1 (Rust, C# and the
mock's). None is generated from another. They are held together by the
specification (§5) and by the fixture files, which every implementation
decodes and encodes in its tests.

## 3. The hub

### 3.1 What it does

- Opens MIDI input and output ports and turns each into a feed.
- Accepts connections from peers, and carries each feed to the peers
  that subscribed to it.
- Keeps the last state of every state feed, so that a client that
  subscribes late gets a snapshot from the hub without the source
  being asked.
- Keeps one clock that every time stamp refers to (§7).
- Follows MIDI clock on a port the user chooses and publishes it as a
  musical time feed (§8).
- Advertises itself on the local network (§11).
- Shows the ports, the peers, the feeds, what is passing and the delay
  measured for each client, and lets the user switch each port and
  each feed on and off.

### 3.2 Structure

A Cargo workspace in `Link/Hub`:

| Crate | Holds |
| --- | --- |
| Protocol | Encoding and decoding of frames. No input or output, so it is tested against the fixtures alone |
| Core | Ports, feeds, the router, peer sessions, the state store, the MIDI clock follower, discovery, the WebSocket server. A library with no user interface |
| Headless binary | The core with a command line, for tests, for the Unity scene tests that want a real hub, and for running without a window |
| Application | The Tauri shell and the user interface in TypeScript |

The user interface is not on the path of any message. The core gives it
summaries at a fixed rate (counts, rates, the last events of a feed it
is showing) and takes commands from it (open a port, switch a feed). A
slow or closed window cannot delay a note.

Crates the planner expects to use, to be confirmed by the spikes of
Phase 1 **[memory]**: `midir` for MIDI ports, `tokio` with
`tokio-tungstenite` for WebSocket, `mdns-sd` for DNS-SD, Tauri 2 for
the application. The user interface is TypeScript built with Vite and
tested with Vitest, without a framework unless one is needed, as the
web viewer of the audio pipeline repository is.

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
- Nothing waits to fill a batch. Messages that are already waiting
  when the session writes go in one frame; no timer holds one back.
- Sockets have Nagle's algorithm off.
- No lock is held across input or output, and nothing on this path
  writes a log line or touches the user interface.

### 3.4 How a workstation sees the hub

The hub opens MIDI ports that exist on its machine. For a workstation
on the same machine to exchange MIDI with the hub, a loopback port is
needed between them.

- **macOS**: an application can create virtual ports through CoreMIDI,
  so the hub can appear as a port by itself **[memory]**.
- **Windows**: the classic MIDI API has no virtual ports. A loopback
  driver such as loopMIDI provides them, and Windows MIDI Services (the
  new MIDI stack of Windows 11) has loopback endpoints and lets an
  application create a virtual device **[memory]**. Which of these the
  hub relies on is a spike of Phase 1. No loopMIDI was found on the
  development machine on 2026-12-17.

Tests never need a real port: the core has scripted ports that exist
only in the process.

### 3.5 When a peer is too slow

Each session has a bounded queue. When it overflows, the hub drops
frames for that peer, and the gap shows in the feed's sequence numbers
(§5.2). A client that sees a gap resets what it holds for that feed: it
ends every note, and asks for a new snapshot of a state feed. The hub
counts every dropped frame and shows the count. Nothing is dropped
silently, and one slow peer never delays another.

## 4. Feeds

A feed has a name, a kind and an id.

| Kind | Carries | A late subscriber gets | Phase 1 examples |
| --- | --- | --- | --- |
| **Events** | Ordered messages, each stamped with its time; every one matters | Nothing from before it subscribed | `midi/in/<port>`, `midi/out/<port>` |
| **Time** | Musical time as segments (§8) | The current segment and any announced | `time/midi-clock/<port>`, `live/time` |
| **State** | A tree of values: a snapshot, then changes (§9) | A snapshot | `live/state` |

- **Names** are paths. A client subscribes by name or by a pattern, and
  the subscription holds whether or not the feed exists yet: a scene
  set to `midi/in/*` starts receiving when a port is opened. Ids are
  given by the hub and are what frames carry.
- **Publishing.** A feed is published either by the hub itself (a MIDI
  input, the MIDI clock follower) or by a peer that declares it (the
  mock declares `live/state`). A feed of a MIDI output is one that
  peers publish to and the hub plays on the port.
- **Switches.** Each feed is on or off in the hub. A feed that is off
  carries nothing, and its subscribers are told that it is off.
- **Feeds are declared, their content is dynamic**: the same rule as
  the channels of Control Channels.

## 5. The wire format

The owner decided on a binary format of the section's own, specified in
this chapter (§14.1). This is its outline. Milestone M2 of Phase 1
replaces the outline with the full specification, every field with its
offset and size, and writes the first fixture files.

### 5.1 Principles

1. **One WebSocket binary message is one frame.** The transport gives
   the length. Another transport later carries the same frames.
2. **One byte order**, little-endian, for every integer and float.
3. **A fixed header**, then a body whose layout depends on the kind.
4. **No name travels with a message.** Names (feeds, state paths) are
   declared once and then referred to by number.
5. **Versions.** The first frame of each side states a major and a
   minor version. A different major version is refused with a reason.
   Within a major version, a receiver skips a kind it does not know and
   ignores bytes after the fields it knows.
6. **The specification is the contract**, and the fixtures are its
   test. A frame that an implementation writes for a fixture's content
   is the fixture's bytes exactly.

### 5.2 The frame header (proposed)

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 1 | Kind |
| 1 | 1 | Flags |
| 2 | 2 | Feed id; 0 for frames about the connection itself |
| 4 | 4 | Sequence number, counted per feed and per direction |

### 5.3 Kinds (proposed)

| Group | Kinds |
| --- | --- |
| Connection | Hello, welcome, refuse, goodbye |
| Clock | Ping, pong, client statistics |
| Feeds | Feed list, declare, subscribe, unsubscribe, feed switched |
| Events | An events frame: a base time, then records of a time offset and a message |
| Time | A time frame: one or more segments |
| State | Snapshot, changes, a request for a snapshot |

### 5.4 Connecting

```mermaid
sequenceDiagram
    participant C as Peer
    participant H as Hub
    C->>H: hello (versions, role, name)
    H->>C: welcome (hub name and id, hub clock now)
    H->>C: feed list
    C->>H: subscribe (names or patterns)
    loop every second or so
        C->>H: ping (peer time)
        H->>C: pong (peer time echoed, hub time)
    end
    H->>C: frames of the subscribed feeds
    C->>H: frames for the feeds it publishes to
```

## 6. MIDI on the wire

**MIDI travels as Universal MIDI Packet (UMP) words**, the form that
the MIDI 2.0 specifications define for every MIDI message.

| UMP message type | Size | Carries | Phase |
| --- | --- | --- | --- |
| 1 | One 32-bit word | System common and real time: clock, start, stop, continue, song position | 1 |
| 2 | One 32-bit word | MIDI 1.0 channel voice: notes, controllers, pitch bend, pressure, program change. MPE is these messages | 1 |
| 3 | Two words | System exclusive in 7-bit data | 1, if a port delivers it |
| 4 | Two words | MIDI 2.0 channel voice: 16-bit velocity, 32-bit controllers, per-note controllers and pitch | Later |

A record in an events frame is a 32-bit offset in microseconds from the
frame's base time, then one UMP message. The message type gives its
length, so no length is stored. A MIDI 1.0 message costs 8 bytes, time
included.

The hub converts between the bytes a MIDI 1.0 port gives and UMP at the
port. The group field of a UMP message is 0 in Phase 1; the port is
identified by the feed.

Why UMP: a MIDI 1.0 message has a fixed size in it, which a byte stream
does not give (running status, messages of one to three bytes); the
same parser reads MIDI 2.0 later without a second format; and the
operating systems' new MIDI interfaces speak it.

**MPE** needs nothing from the wire: it is MIDI 1.0 messages on several
channels. The client decodes it (§12.4).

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
| Loop | A message sent by the hub to a MIDI output | The same message read from a MIDI input through a loopback port |

A client sends its statistics to the hub, which shows them per client.
A consumer that cannot wait for a frame (a synthesizer) takes events on
the receive thread instead; the client offers that as an interface in
Phase 1, and nothing uses it yet.

## 8. Musical time

A time feed does not send ticks. It sends **segments**, each a
statement that holds until the next:

| Field | Meaning |
| --- | --- |
| Effective time | The hub clock time from which the segment holds. It may be in the future |
| Beat | The position in quarter notes at that time |
| Tempo | Quarter notes per minute |
| Signature | Numerator and denominator |
| Bar origin | The beat of a bar line, from which bars are counted |
| Playing | Whether the position advances |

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

Ableton Link, the tempo sync protocol, is a third possible source and
is not planned ([Backlog](Backlog.md) §5).

## 9. State feeds

A state feed is a tree of named nodes that hold values. The session of
a workstation is one: song, tracks, clip slots, clips, devices,
parameters.

- **Declared once, then numbered.** A record declares a node: its id,
  its parent and its name. After that the node is referred to by id.
- **Three records**: declare a node, set a node's value, remove a node
  with everything under it.
- **Snapshot and changes.** A snapshot is the records that build the
  whole tree, with a revision number. A changes frame is the records of
  one step, with the next revision. A client that misses a revision
  asks for a snapshot.
- **Values** are typed: nothing, boolean, integer, float, text, colour,
  an array of floats.
- **A client subscribes to a part**: patterns on the path
  (`tracks/*/name`, `tracks/*/clips/*/playing`). The hub sends only
  what matches. This is the selectable subset the brief asks for.
- **The hub holds the tree.** The source sends each change once, and
  the hub serves snapshots and filters for every client.

Commands from a client to a source (launch a clip, set a parameter) are
not designed yet and are not in Phase 1 ([Backlog](Backlog.md) §3).

## 10. The mock of Live

A program in `Link/Live/Mock` that connects to the hub as a source and
publishes what the Max for Live patches will: a state feed
(`live/state`) and a time feed (`live/time`).

- It reads a **session file**: tracks, clip slots, clips, devices and
  parameters, a tempo map and a signature map.
- It runs a **script** on its own musical time: launch this clip at
  bar 5, move this parameter over four bars, change the tempo at bar 9.
- It runs with no window, started from a command line, and is
  deterministic: the same files give the same frames at the same beats.

Proposed language: **TypeScript on Node**. A Max for Live device can
run a Node script **[memory]**, so the mock's protocol code may become
the patches' in Phase 2, and the mock then proves the path the patches
will take. The other choice is Rust, which reuses the hub's protocol
crate and proves less. This is the planner's default and is not
confirmed.

The shape of the mock's tree is a guess at what the patches will
publish, made from the names of the Live Object Model **[memory]**.
Phase 2 corrects it against Live. A client written against the mock may
need changes then, and this risk is accepted in return for starting the
Unity side now.

## 11. Discovery

- The hub registers a DNS-SD service on the local network through
  multicast DNS: its name, its port, and a text record with the
  protocol version and the hub's id. Proposed service type:
  `_sonosthesia._tcp`.
- A client browses for that type, lists what it finds, and connects to
  the hub it is set to (by name) or to the first found.
- A typed address always works and skips discovery.
- The Unity client browses with a small implementation of its own
  (a query, and the reading of the four record types it needs). Unity
  has none built in.
- Two things are for spikes: sharing the multicast DNS port with the
  resolver of the operating system on Windows, and receiving multicast
  on Android, which needs a lock and a permission **[memory]**.

## 12. The Unity client

**Not built.** Package `com.sonosthesia.livelink`, with no dependency
on another Sonosthesia package.

### 12.1 Layers

```mermaid
classDiagram
    class Protocol {
        encode and decode frames
        no UnityEngine type
    }
    class ITransport {
        <<interface>>
        connect, send, receive, close
    }
    class WebSocketTransport
    class LoopbackTransport {
        for tests
    }
    class LiveLinkClient {
        connection state
        clock offset
        subscriptions
    }
    class Discovery {
        browse DNS-SD
    }
    class MidiFeed
    class TimeFeed
    class StateFeed
    class MpeDecoder
    ITransport <|.. WebSocketTransport
    ITransport <|.. LoopbackTransport
    LiveLinkClient --> ITransport
    LiveLinkClient --> Protocol
    LiveLinkClient --> Discovery
    LiveLinkClient --> MidiFeed
    LiveLinkClient --> TimeFeed
    LiveLinkClient --> StateFeed
    MidiFeed --> MpeDecoder
```

### 12.2 Connection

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

When a connection is lost, the client ends every note it holds and
marks its state mirrors as stale. It reconnects by itself and
subscribes again. 1.x had neither discovery nor reconnection (§15).

### 12.3 Threads and allocation

- The socket is read on a thread of the client's own. Frames are
  decoded there into ring buffers allocated at set-up.
- The main thread drains the buffers once per frame, before scripts
  that read them.
- Nothing allocates per message once the connection is set up.
- Sending from the main thread writes into a ring that the socket
  thread empties at once.

### 12.4 MIDI and MPE notes

Two levels are offered:

- **Messages**: the UMP messages of a feed, each with its time, as they
  came.
- **Notes**: a decoder turns the messages into notes that begin, change
  and end. Each has an id, a pitch, a velocity and, while it lasts, a
  bend in semitones, a pressure and a slide.
  - Plain MIDI: the bend and the pressure of a channel apply to every
    note on it; polyphonic pressure applies to its note.
  - MPE: zones are set by hand or by the MPE configuration message. In
    a zone each member channel carries one note's bend, pressure and
    slide (controller 74), and the master channel's apply to all. Bend
    ranges default to 48 semitones per note and 2 for the master, and
    follow the registered parameter that sets them.
  - The same key pressed twice gives two notes; a note-off ends the
    oldest. This is the rule Control Channels states for its own note
    sources.

The decoder is plain C# with no Unity type, tested with recorded
message sequences. In the other direction an encoder gives each note a
member channel and sends its messages.

### 12.5 Musical time and state

- A **clock** component follows a time feed and gives, for the current
  frame, the beat, the bar, the position in the bar, the tempo, and the
  segments announced for later.
- A **state mirror** holds the part of a state feed that the scene
  subscribed to, lets code read a value by path and be told of changes,
  and says whether it is current or stale.

### 12.6 Components

One connection component for a scene, on a root object, with the hub to
use (by name, first found, or an address). Feed components below it
name a feed and find the connection in their parents, as the components
of Control Channels find their channel hub. Nothing is dragged from one
object to another.

## 13. The bridge to Control Channels

**Not built.** Package `com.sonosthesia.livelink.channels`, the only
one that depends on both `com.sonosthesia.livelink` and
`com.sonosthesia.channels`. No channels package is changed for it, and
it uses only the public interface of the channels core.

| Component | Does |
| --- | --- |
| Note source | Writes the notes of a MIDI feed to a channel: a stream begins at each note and ends with it, and its fields follow the note |
| Note output | Reads a channel and sends each stream as a note to a MIDI feed, as plain MIDI or as MPE with a member channel per stream |

The streams use a `note` schema: pitch as a MIDI note number with a
fraction, velocity, pressure and slide from 0 to 1, bend in semitones.
Control Channels plans this schema for its own Phase 4, which is not
built. The bridge registers it itself, following what that section's
backlog says of it, through the public registration call of the
channels core. When Control Channels builds its own, the bridge's is
removed in its favour ([Backlog](Backlog.md) §8).

With the two components and a hub, a touch pad of Control Channels
plays a synth in a workstation, and a keyboard in the workstation makes
streams in a scene.

## 14. Decisions and their reasons

### 14.1 Taken by the owner on 2026-12-17

| # | Decision | Reason |
| --- | --- | --- |
| 1 | Workstations never talk to clients directly, only through the hub | From the brief. One place to see, switch and measure everything |
| 2 | 1.x is not a constraint | The owner's word on 2026-12-17: some ideas were explored there, no more |
| 3 | Non-Unity code under `Link/`: the hub in `Link/Hub`, the patches and the mock in `Link/Live` | The owner created the folders and said so |
| 4 | Only documents for now | The owner's word on 2026-12-17. Phase 1 is a proposal until the owner starts it |
| 5 | The hub is a Rust core with a Tauri user interface | No garbage collector and threads under control on the path of a message; a rich interface in web technology; a core that runs without a window for tests. The cost is that the protocol is written once per language |
| 6 | WebSocket first, behind a transport interface, measured | The quickest to a working, inspectable connection. On a wired or local connection its delay is small. On Wi-Fi one lost packet holds back everything behind it, so the delay is measured from the start and a UDP lane is added if the numbers call for it |
| 7 | Phase 1 adds musical time, state feeds with a mock of Live, and MPE note decoding to the baseline. No OSC yet | The Unity side can be built against all three kinds of feed before Live is available |
| 8 | Phase 1 includes a bridge to Control Channels | Notes as streams is the first use of the section. It is a dependency between areas, which the owner decides |
| 9 | Unity packages are `com.sonosthesia.livelink` and `com.sonosthesia.livelink.*` | It matches the documents and the scene folder. `com.sonosthesia.link` was a 1.x package with another purpose, and "Link" alone means Ableton Link to musicians |
| 10 | DNS-SD for discovery, and a typed address | A standard that other tools and later clients can use |
| 11 | A binary format of the section's own, with MIDI as UMP | Compact, no allocation to decode, and MIDI 2.0 fits later (§6) |
| 12 | `Ideas.md` moved to `Done/`; the specification is a chapter of this page | The section keeps to the structure of the other sections |

### 14.2 Why not an existing network MIDI protocol

RTP-MIDI and Network MIDI 2.0 over UDP both carry MIDI between
machines **[memory]**. Neither carries musical time with lookahead or
the state of a session, Unity has an implementation of neither, and the
hub would still be needed for the rest. The hub speaking one of them as
a kind of port, so that an instrument on another machine reaches it, is
a candidate for later ([Backlog](Backlog.md) §6).

## 15. What 1.x showed

From a reading of the 1.x repository on 2026-12-17
(`../sonosthesia-unity-packages/packages`). Nothing was run. It is
recorded as background, not as a base to build on (§14.1, decision 2).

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
- `com.sonosthesia.midi` built MPE notes with a 48 semitone bend range.
- The repository holds no hub, no server and no Max for Live device.

## 16. Open questions

For the spikes of Phase 1, or for the owner
([Backlog](Backlog.md) §2):

1. Which WebSocket client the Unity package uses: the one in .NET, or
   a small one of its own over a socket, if the first cannot turn
   Nagle's algorithm off or allocates per message.
2. Whether the hub's interface should also be reachable from a browser
   on another machine.
3. Whether peers must be approved in the hub before they receive
   anything. Phase 1 proposes no approval and a local network only.
4. How commands reach a source, and how a client learns whether one was
   carried out.
5. How a Max for Live patch reaches the hub with the least delay: a
   Node script over WebSocket, or Max's own UDP objects.
6. Whether the mock should also publish the notes of its playing clips.
7. Which platforms the hub is built for first. Phase 1 proposes
   Windows, where it is developed, with nothing that prevents macOS.
