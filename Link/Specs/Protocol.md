# Link protocol

The specification of what a hub and its peers send each other. It is
the contract between implementations: the hub and the mock in Rust,
the Unity client in C#, and later clients for other engines. An
implementation is written from this document and tested against the
fixtures (§14).

| | |
| --- | --- |
| Protocol version | 0.0: a draft. No implementation exists |
| State | **Outline**, written on 2026-12-17. It states what each part must carry. Field offsets and sizes are given only where marked *proposed*; the rest is fixed by the milestone named in each chapter of [Phase 1](../../Docs/Link/Phase1-HubAndUnityClient.md) |
| Reasons | Not here. [Docs/Link/Design.md](../../Docs/Link/Design.md) explains why the protocol is as it is |
| Words | Hub, peer, source, client, port and feed are defined in [Design](../../Docs/Link/Design.md) §1 |

The owner decided on 2026-12-17 that the protocol is specified here, in
`Link/Specs`, beside the code that implements it.

## Contents

1. [Conventions](#1-conventions)
2. [Transport](#2-transport)
3. [Frames](#3-frames)
4. [Kinds](#4-kinds)
5. [Versions](#5-versions)
6. [Connection](#6-connection)
7. [Clock](#7-clock)
8. [Feeds](#8-feeds)
9. [Events and MIDI](#9-events-and-midi)
10. [Musical time](#10-musical-time)
11. [State](#11-state)
12. [Commands](#12-commands)
13. [Discovery](#13-discovery)
14. [Fixtures](#14-fixtures)
15. [Open points](#15-open-points)

## 1. Conventions

- Every integer and float is little-endian. Floats are IEEE 754.
- Text is UTF-8 with its length in bytes before it.
- A time is a count of microseconds of the hub clock, which starts at
  zero when the hub starts and never goes back.
- "Must" marks what an implementation is tested on.

## 2. Transport

- A frame is the unit of the protocol. Each transport says how a frame
  is delimited.
- **WebSocket** is the first transport: one binary message is one
  frame. Text messages are not used. The hub is the server.
- Implementations must turn Nagle's algorithm off on the socket.
- Another transport, if one is added, carries the same frames.

To be fixed at M2: the path and the subprotocol name of the WebSocket
request, and the default port.

## 3. Frames

A frame is a header and a body. The header is fixed; the body depends
on the kind.

*Proposed* header, 8 bytes:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 1 | Kind (§4) |
| 1 | 1 | Flags |
| 2 | 2 | Feed id; 0 for frames about the connection itself |
| 4 | 4 | Sequence number, counted per feed and per direction, starting at 0 |

A receiver that finds a sequence number other than the next one for a
feed must treat the feed as interrupted: it ends what it holds for an
events feed, and asks for a snapshot of a state feed.

## 4. Kinds

| Group | Kinds | Chapter | Fixed at |
| --- | --- | --- | --- |
| Connection | Hello, welcome, refuse, goodbye | §6 | M2 |
| Clock | Ping, pong, client statistics | §7 | M2 |
| Feeds | Feed list, declare, subscribe, unsubscribe, feed switched | §8 | M2 |
| Events | Events | §9 | M2 |
| Time | Time | §10 | M10 |
| State | Snapshot, changes, snapshot request | §11 | M11 |
| Commands | Command, command result | §12 | M12 |

The number of each kind is given at the milestone that fixes it.

## 5. Versions

- The protocol has a major and a minor version. Hello and welcome
  state both.
- A hub must refuse a peer whose major version differs from its own,
  with a refuse frame that says so.
- Within a major version, a receiver must skip a frame whose kind it
  does not know, and must ignore bytes after the fields it knows.
- A change that an older receiver cannot skip or ignore is a new major
  version.

## 6. Connection

```mermaid
sequenceDiagram
    participant P as Peer
    participant H as Hub
    P->>H: hello
    alt accepted
        H->>P: welcome
        H->>P: feed list
    else refused
        H->>P: refuse
    end
```

| Frame | Carries |
| --- | --- |
| Hello | The protocol's name as fixed bytes, the versions, the peer's role (source or client), its name, the name of its application |
| Welcome | The versions, the hub's name and id, the hub clock now |
| Refuse | A reason as a number, and a text for a person |
| Goodbye | A reason. Either side may send it before closing |

The first frame a peer sends must be hello, and the hub sends nothing
before it.

## 7. Clock

| Frame | Carries |
| --- | --- |
| Ping | The peer's own time when it sent the frame |
| Pong | That time, unchanged, and the hub clock when the hub answered |
| Client statistics | What a client measured since its last report: round trip, and the age of events at arrival and at application, each as a count, a median, a 99th percentile and a worst |

A peer derives the offset between its clock and the hub's from pongs.
How it filters them is its own business. Every time a peer writes in a
frame must be a hub clock time.

## 8. Feeds

- A feed has a **name**, a **kind** (events, time or state), a
  **publisher** (the hub, or the peer that declared it) and an **id**
  that the hub gives.
- A name is a path of segments separated by `/`. Names of Phase 1:
  `midi/in/<port>`, `midi/out/<port>`, `time/midi-clock/<port>`,
  `live/time`, `live/state`.

| Frame | From | Carries |
| --- | --- | --- |
| Feed list | Hub | Every feed, or the feeds that changed: id, name, kind, publisher, whether it is on, whether it takes commands |
| Declare | Peer | A feed the peer will publish: name and kind. The hub answers with a feed list that gives its id |
| Subscribe | Peer | A name or a pattern, and for a state feed the path patterns wanted (§11) |
| Unsubscribe | Peer | The same name or pattern |
| Feed switched | Hub | A feed's id and its new state: on or off, commands on or off |

- A pattern is a name in which `*` stands for one segment.
- A subscription must hold when no feed matches yet. The hub binds it
  when a matching feed appears, and the feed list says so.
- A feed that is off carries no frame.

## 9. Events and MIDI

An events frame carries a base time and one or more records. A record
is a time offset from the base time and one message.

*Proposed* body:

| Size | Field |
| --- | --- |
| 8 | Base time |
| then, per record: 4 | Offset from the base time, in microseconds |
| 4, 8 or more | One Universal MIDI Packet message. Its message type gives its length |

MIDI messages are Universal MIDI Packet (UMP) messages, as the MIDI 2.0
specifications define them:

| UMP message type | Words | Carries | Version |
| --- | --- | --- | --- |
| 1 | 1 | System common and real time | 0 |
| 2 | 1 | MIDI 1.0 channel voice. MPE is these messages | 0 |
| 3 | 2 | System exclusive, 7-bit | 0 |
| 4 | 2 | MIDI 2.0 channel voice | Later |

- A receiver must skip a message type it does not handle, using its
  length.
- The group field is 0. The port is identified by the feed.
- Records of a frame must be in the order of their times.
- A hub converts between the bytes of a MIDI 1.0 port and UMP at the
  port, and must not send running status.

## 10. Musical time

A time frame carries one or more segments. A segment holds from its
effective time until the effective time of the next.

| Field | Meaning |
| --- | --- |
| Effective time | The time from which the segment holds. It may be in the future |
| Beat | The position in quarter notes at the effective time |
| Tempo | Quarter notes per minute |
| Signature | Numerator and denominator |
| Bar origin | The beat of a bar line, from which bars are counted |
| Playing | Whether the position advances |

- While playing, the beat at a time `t` of the segment is
  `beat + (t − effective time) × tempo / 60 000 000`, with `t` in
  microseconds.
- A frame must carry the current segment first, then every later
  segment that the source knows, in order.
- A later frame replaces every segment whose effective time is not
  before the first segment it carries.

To be fixed at M10: sizes, and how a jump of position is told from a
correction.

## 11. State

A state feed is a tree of nodes. A node has an id, a parent, a name and
a value.

| Record | Carries |
| --- | --- |
| Declare | A node's id, its parent's id, its name |
| Set | A node's id and its value |
| Remove | A node's id. Everything under it goes too |

| Frame | Carries |
| --- | --- |
| Snapshot | A revision number, then the records that build the tree, parents before children |
| Changes | The revision this follows, then the records of one step |
| Snapshot request | Nothing. A client sends it when it missed a revision |

- Values are typed: nothing, boolean, integer, float, text, colour, an
  array of floats.
- A client's subscription carries patterns on the path from the root.
  The hub must send a client only the nodes that match and their
  ancestors.
- A source sends its snapshot and its changes to the hub. The hub
  holds the tree and answers clients itself.

To be fixed at M11: the tag of each value type, the size of ids, how a
pattern is written.

## 12. Commands

A command goes from a client to the publisher of a state feed, through
the hub.

| Frame | Carries |
| --- | --- |
| Command | A number chosen by the client, a node's id, the command (set or call), and for set a value, for call the action's name and its values |
| Command result | The command's number, and done or refused with a reason |

- The hub must refuse a command when the feed's commands are off, when
  the feed has no publisher connected, or when the node is not one the
  client was sent.
- A source must answer every command it receives.
- A result says only whether the source took the command. What changed
  is told by changes frames, to every subscriber.
- When several set commands for one node from one peer wait in the
  hub, the hub may forward only the latest, and must then answer the
  others as replaced.

To be fixed at M12: how a source declares the actions of a node, and
the list of reasons.

## 13. Discovery

- The hub registers a DNS-SD service through multicast DNS.
- *Proposed* service type: `_sonosthesia._tcp`.
- The instance name is the hub's name. The service's port is the
  WebSocket port.
- The text record carries the protocol's major and minor version and
  the hub's id.

To be fixed at M7: the keys of the text record.

## 14. Fixtures

*Proposed* place: `Link/Specs/Fixtures`.

- A fixture is a file of frames as bytes, and beside it a description
  of the content they decode to.
- An implementation must decode each fixture to its description, and
  encode each description to the fixture's bytes exactly.
- The first fixture of each kind is written by hand from this
  document, not produced by an implementation.
- A change to this document that changes bytes changes the fixtures in
  the same commit.

## 15. Open points

1. Whether a frame should carry its own length, for transports that do
   not delimit messages.
2. Whether events frames need a compact form for a single record.
3. Whether text names in hello and in the feed list need a length
   limit.
4. How a source that is not the hub learns the hub clock well enough
   to stamp musical time that looks ahead.
