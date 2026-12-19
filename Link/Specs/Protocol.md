# Link protocol

The specification of what a hub and its peers send each other. It is
the contract between implementations: the hub and the mock in Rust,
the Unity client in C#, and later clients for other engines. An
implementation is written from this document and tested against the
fixtures (§14).

| | |
| --- | --- |
| Protocol version | **0.1** (major 0, minor 1) |
| State | Complete for Phase 1 of the section: every frame that the hub, the mock and the Unity client send is specified here, with its fixtures. Written on 2026-12-17 from the outline of the same day |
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
- Types: `u8`, `u16`, `u32`, `u64` are unsigned integers of 8 to 64
  bits; `i32`, `i64` signed; `f32`, `f64` floats.
- `str8` is text: a `u8` length in bytes, then that many bytes of
  UTF-8. `str16` is the same with a `u16` length. A name (of a peer, a
  feed, a node, an action) is a `str8`, so it is at most 255 bytes.
- A **time** is an `i64` count of microseconds of the hub clock, which
  starts at zero when the hub starts and never goes back.
- "Must" marks what an implementation is tested on.
- Bits are numbered from the least significant, bit 0 = `0x01`.

## 2. Transport

- A frame is the unit of the protocol. Each transport says how a frame
  is delimited.
- **WebSocket** is the first transport: one binary message is one
  frame. Text messages are not used; a receiver ignores one.
- The hub is the server. Its WebSocket request path is **`/link`** and
  its subprotocol name is **`sonosthesia-link`**. A client should ask
  for the subprotocol; the hub accepts a request that does not name it.
- The hub's default port is **47400**. When the port is taken, the hub
  takes a free port and announces that one (§13).
- Implementations must turn Nagle's algorithm off on the socket.
- Another transport, if one is added, carries the same frames.

## 3. Frames

A frame is a header of 8 bytes and a body. The header is fixed; the
body depends on the kind, and runs to the end of the frame.

| Offset | Type | Field |
| --- | --- | --- |
| 0 | `u8` | Kind (§4) |
| 1 | `u8` | Flags. No flag is defined in version 0.1: a sender writes 0 and a receiver ignores the bits |
| 2 | `u16` | Feed id; 0 for frames about the connection itself |
| 4 | `u32` | Sequence number |

**Sequence numbers.** A sender counts the frames it sends on each feed:
the first is 0, each next one is one more, and the count wraps after
`0xFFFFFFFF`. Frames of feed 0 carry 0 and are not counted.

- A receiver takes the number of the first frame it receives on a feed
  as the start, after it subscribed or after the feed was switched on
  again.
- A receiver that then finds a number other than the next one must
  treat the feed as interrupted: it ends what it holds for an events
  feed, and asks for a snapshot of a state feed (§11).
- The hub may count a feed once for all its subscribers. A frame it
  does not send to one subscriber, because it was dropped (Design
  §3.5), shows as a gap to that subscriber only.
- The hub counts a state feed for each client on its own, because
  each client receives only the part it subscribed to.

## 4. Kinds

| Number | Kind | Feed id | Sent by | Chapter |
| --- | --- | --- | --- | --- |
| `0x01` | Hello | 0 | Peer | §6 |
| `0x02` | Welcome | 0 | Hub | §6 |
| `0x03` | Refuse | 0 | Hub | §6 |
| `0x04` | Goodbye | 0 | Either | §6 |
| `0x10` | Ping | 0 | Peer | §7 |
| `0x11` | Pong | 0 | Hub | §7 |
| `0x12` | Client statistics | 0 | Peer | §7 |
| `0x20` | Feed list | 0 | Hub | §8 |
| `0x21` | Declare | 0 | Peer | §8 |
| `0x22` | Subscribe | 0 | Peer | §8 |
| `0x23` | Unsubscribe | 0 | Peer | §8 |
| `0x24` | Feed switched | The feed | Hub | §8 |
| `0x30` | Events | The feed | Either | §9 |
| `0x40` | Time | The feed | Source, then hub | §10 |
| `0x50` | Snapshot | The feed | Source, then hub | §11 |
| `0x51` | Changes | The feed | Source, then hub | §11 |
| `0x52` | Snapshot request | The feed | Client | §11 |
| `0x60` | Command | The feed | Client, then hub | §12 |
| `0x61` | Command result | The feed | Source, then hub | §12 |

Numbers are grouped by sixteen so that a group can grow. Every other
number is free.

## 5. Versions

- The protocol has a major and a minor version. Hello and welcome
  state both.
- A hub must refuse a peer whose major version differs from its own,
  with a refuse frame of reason 1.
- Within a major version, a receiver must skip a frame whose kind it
  does not know, and must ignore bytes after the fields it knows.
- A change that an older receiver cannot skip or ignore is a new major
  version.
- While the major version is 0 the protocol is a draft: a minor
  version may change bytes, and the fixtures change with it.

## 6. Connection

```mermaid
sequenceDiagram
    participant P as Peer
    participant H as Hub
    P->>H: hello
    alt accepted
        H->>P: welcome
        H->>P: feed list (complete)
    else refused
        H->>P: refuse
        H--xP: close
    end
```

The first frame a peer sends must be hello, and the hub sends nothing
before it. A hub that receives another frame first refuses with reason
2. A hub that receives no hello within five seconds closes the
connection.

**Hello** (`0x01`)

| Type | Field |
| --- | --- |
| 4 bytes | The protocol's name: the ASCII bytes `SNLK` (`53 4E 4C 4B`) |
| `u16` | Major version |
| `u16` | Minor version |
| `u8` | Role, bits: `0x01` client (subscribes), `0x02` source (declares feeds). A peer may be both |
| `str8` | The peer's name, for a person: `Editor`, `Mock` |
| `str8` | The name of its application: `Unity 6000.7.0f1`, `link-mock 0.1.0` |

**Welcome** (`0x02`)

| Type | Field |
| --- | --- |
| `u16` | Major version of the hub |
| `u16` | Minor version of the hub |
| `u64` | The hub's id: a random number drawn when the hub's settings are first made, the same across restarts |
| `u32` | The peer's id: the hub's number for this connection, never 0, not reused while the hub runs |
| `i64` | The hub clock when the welcome was written |
| `str8` | The hub's name |

**Refuse** (`0x03`)

| Type | Field |
| --- | --- |
| `u16` | Reason: 1 the major version differs; 2 the first frame was not hello; 3 the hub takes no more peers; 4 a frame could not be read |
| `str16` | A text for a person |

After a refuse the hub closes the connection.

**Goodbye** (`0x04`)

| Type | Field |
| --- | --- |
| `u16` | Reason: 0 closing normally; 1 the hub is stopping; 2 a frame could not be read; 3 the peer was too slow and lost frames for too long |
| `str16` | A text for a person |

Either side may send it before closing. A receiver closes without
answering.

## 7. Clock

**Ping** (`0x10`), from a peer

| Type | Field |
| --- | --- |
| `i64` | The peer's own time when it wrote the frame, in microseconds of a clock of its own |

**Pong** (`0x11`), from the hub, for each ping, at once

| Type | Field |
| --- | --- |
| `i64` | The time of the ping, unchanged |
| `i64` | The hub clock when the hub wrote the pong |

A peer derives the offset between its clock and the hub's from pongs:
with `s` the ping's time, `r` its own time when the pong arrived and
`h` the hub time in the pong, the round trip is `r − s` and the offset
(its clock minus the hub's) is about `(s + r) / 2 − h`. How it filters
the samples is its own business. **Every time a peer writes in a
frame, other than in ping, must be a hub clock time.**

**Client statistics** (`0x12`), from a peer, about once a second

| Type | Field |
| --- | --- |
| `i64` | The offset the peer uses now: its clock minus the hub's, in microseconds |
| `u32` | Gaps in sequence numbers the peer found since its last report |
| 16 bytes | Round trip |
| 16 bytes | Age of events at arrival: from their time to their decoding on the peer's receiving thread |
| 16 bytes | Age of events at application: from their time to the frame of the application that used them |

Each measure covers the samples since the last report:

| Type | Field |
| --- | --- |
| `u32` | Number of samples; 0 when there were none, and the other fields are then 0 |
| `i32` | Median, in microseconds |
| `i32` | 99th percentile, in microseconds |
| `i32` | The worst, in microseconds |

## 8. Feeds

- A feed has a **name**, a **kind**, a **publisher** (the hub, or the
  peer that declared it) and an **id** that the hub gives, from 1. An id
  is not reused while the hub runs.
- A name is a path of segments separated by `/`, with no empty segment.
  Names of Phase 1: `midi/in/<port>`, `midi/out/<port>`,
  `time/midi-clock/<port>`, `live/time`, `live/state`. A port's name
  becomes one segment: each `/` in it is replaced by `-`.
- A **pattern** is a name in which a segment `*` stands for one segment
  and a segment `**` for any number of segments, none included.
  `midi/in/*` matches `midi/in/Keystation` and not `midi/in`;
  `live/**` matches `live/time` and `live/state`.

| Kind | Number | Carries |
| --- | --- | --- |
| Events | 1 | Events frames (§9) |
| Time | 2 | Time frames (§10) |
| State | 3 | Snapshot and changes frames, and commands (§11, §12) |

**Feed flags**, one `u8`, used by the feed list and by feed switched:

| Bit | Name | Means |
| --- | --- | --- |
| `0x01` | On | The feed carries frames. A feed that is off carries none |
| `0x02` | Commands on | The hub passes commands to the feed's publisher |
| `0x04` | Removed | The feed is gone (its port closed, its publisher left). Only in a feed list of changes |
| `0x08` | Subscribed | The peer that receives the list gets this feed's frames |
| `0x10` | Yours | The peer that receives the list is the feed's publisher |
| `0x20` | Writable | Peers may send events on this feed: a MIDI output of the hub |
| `0x40` | Takes commands | The publisher said it takes commands (a state feed) |

**Feed list** (`0x20`), from the hub

| Type | Field |
| --- | --- |
| `u8` | 0: the complete list, which replaces what the peer knew. 1: changes, entries that were added or changed |
| `u16` | Number of entries |
| per entry: `u16` | Feed id |
| `u8` | Kind |
| `u8` | Flags |
| `u32` | Publisher: the peer id of the peer that declared it, or 0 for the hub |
| `str8` | Name |

The hub sends the complete list after the welcome, and a list of
changes whenever a feed appears, goes, or binds to or leaves a
subscription of the peer. A peer may receive frames of a feed only
after the list that says it is subscribed.

**Declare** (`0x21`), from a peer that will publish a feed

| Type | Field |
| --- | --- |
| `u8` | Kind |
| `u8` | Flags: only `0x40` (takes commands) is read |
| `str8` | Name |

The hub answers with a feed list of changes whose entry for that name
has the flag Yours. If another peer already publishes the name, the
entry comes without Yours: the declaration was refused. A feed declared
by a peer is removed when the peer leaves.

**Subscribe** (`0x22`), from a peer

| Type | Field |
| --- | --- |
| `str8` | A feed name or a pattern |
| `u8` | Number of path patterns, for state feeds (§11); 0 for everything |
| per path pattern: `str8` | A path pattern |

- A subscription must hold when no feed matches yet. The hub binds it
  when a matching feed appears, and says so in a feed list.
- Subscribing again with the same name or pattern replaces the path
  patterns.
- A peer that matches a feed through several subscriptions receives
  it once. Its path patterns are those of all of them.

**Unsubscribe** (`0x23`), from a peer

| Type | Field |
| --- | --- |
| `str8` | The same name or pattern as subscribed |

**Feed switched** (`0x24`), from the hub, with the feed's id in the
header, to every peer that is subscribed to the feed or publishes it,
and, for a feed with the flag Writable (a hub's MIDI output), to every
peer, since any peer may send on it

| Type | Field |
| --- | --- |
| `u8` | The feed's flags `0x01` (on) and `0x02` (commands on) as they are now |

When a feed is switched on again, the next frame of it starts its
sequence numbers again (§3). A state feed switched on again sends each
subscriber a snapshot. A peer does not send on a feed it knows to be
off: the hub would drop what it sent.

## 9. Events and MIDI

An events frame carries a base time and one or more records. A record
is a time offset from the base time and one message.

**Events** (`0x30`)

| Type | Field |
| --- | --- |
| `i64` | Base time |
| then, per record: `u32` | Offset from the base time, in microseconds |
| 1 to 4 `u32` | One Universal MIDI Packet message, each word a little-endian `u32`. Its message type, the top four bits of its first word, gives its number of words |

MIDI messages are Universal MIDI Packet (UMP) messages, as the MIDI 2.0
specifications define them:

| UMP message type | Words | Carries | In version 0.1 |
| --- | --- | --- | --- |
| 0 | 1 | Utility | Skipped |
| 1 | 1 | System common and real time | Read |
| 2 | 1 | MIDI 1.0 channel voice. MPE is these messages | Read |
| 3 | 2 | System exclusive, 7-bit | Read |
| 4 | 2 | MIDI 2.0 channel voice | Carried, not read |
| 5 | 4 | Data, 8-bit | Skipped |
| 6, 7 | 1 | Reserved | Skipped |
| 8, 9, 10 | 2 | Reserved | Skipped |
| 11, 12 | 3 | Reserved | Skipped |
| 13, 14, 15 | 4 | Flex data, reserved, stream | Skipped |

- A receiver must skip a message type it does not handle, using its
  length, and go on with the next record.
- The group field is 0. The port is identified by the feed.
- Records of a frame must be in the order of their times.
- **From the hub** (a feed `midi/in/<port>`), a record's time is when
  the hub received the message from the port, stamped on the thread
  that received it.
- **To the hub** (a feed with the flag Writable, `midi/out/<port>`), a
  record's time is when the message is meant to play. A time at or
  before the hub's now means now. The hub of version 0.1 plays every
  message at once, in order, whatever its time.
- A hub converts between the bytes of a MIDI 1.0 port and UMP at the
  port, and must not send running status to a port.

## 10. Musical time

A time frame carries one or more segments. A segment holds from its
effective time until the effective time of the next.

**Time** (`0x40`)

| Type | Field |
| --- | --- |
| `u8` | Number of segments, at least 1 |
| per segment: `i64` | Effective time: from when the segment holds. It may be in the future |
| `f64` | Beat: the position in quarter notes at the effective time |
| `f64` | Tempo, in quarter notes per minute |
| `f64` | Bar origin: the beat of a bar line, from which bars are counted |
| `u8` | Signature numerator |
| `u8` | Signature denominator |
| `u8` | Flags: `0x01` playing (the position advances); `0x02` jump (see below) |
| `u8` | Reserved, 0 |

A segment is 36 bytes.

- While playing, the beat at a time `t` of the segment is
  `beat + (t − effective time) × tempo / 60 000 000`, with `t` in
  microseconds. While stopped, it is `beat`.
- A bar is `numerator × 4 / denominator` quarter notes. The bar at a
  beat `b` is `floor((b − bar origin) / bar length)`, counted from 0,
  and the position in the bar is what remains.
- A frame must carry the current segment first, then every later
  segment that the source knows, in order of effective time.
- A later frame replaces every segment whose effective time is not
  before the first segment it carries.
- **A jump** is a change of position that a client must not smooth: a
  seek, a loop, a start from another place. A segment with the flag
  `0x02` starts at its beat at once. A segment without it is a
  correction: the position it gives is the same music, and a client
  may ease towards it.
- The hub passes time frames from a source to subscribers unchanged.
  It keeps the last frame of each time feed and sends it to a client
  that subscribes later.

## 11. State

A state feed is a tree of nodes. A node has an id, a parent, a name and
a value. The **root** has the id 0 and no name; it is never declared.
Other ids are given by the publisher, from 1, and are not reused while
the publisher is connected. The **path** of a node is the names from
the root to it, joined by `/`: `tracks/0/clips/2/playing`.

**Values.** A value is a `u8` tag and what the tag says:

| Tag | Type | Then |
| --- | --- | --- |
| 0 | Nothing | Nothing. The value of a node that holds none, such as a group |
| 1 | Boolean | `u8`: 0 false, 1 true |
| 2 | Integer | `i64` |
| 3 | Float | `f64` |
| 4 | Text | `str16` |
| 5 | Colour | 4 `u8`: red, green, blue, alpha |
| 6 | Floats | `u16` count, then that many `f32` |

**Records.** A snapshot or a changes frame is a list of records, each a
`u8` tag and its fields:

| Tag | Record | Fields |
| --- | --- | --- |
| 1 | Declare | `u32` id, `u32` parent id, `str8` name. The node starts with the value nothing |
| 2 | Set | `u32` id, a value |
| 3 | Remove | `u32` id. Everything under it goes too |
| 4 | Actions | `u32` id, `u8` count, then that many `str8`: the actions the node takes (§12). Replaces the node's list |

A node is declared before any record that names it, and its parent
before it.

**Snapshot** (`0x50`)

| Type | Field |
| --- | --- |
| `u64` | Revision |
| then | Records that build the tree, parents before children |

**Changes** (`0x51`)

| Type | Field |
| --- | --- |
| `u64` | The revision after this step |
| then | The records of one step |

**Snapshot request** (`0x52`): no body. A client sends it when it found
a gap (§3) or when it wants the tree again.

- A source sends a snapshot after it declared the feed, then its
  changes, each step with the next revision. The hub holds the tree
  and answers clients itself: a source is never asked for a snapshot.
- A client receives a snapshot when it subscribes, when it asks, and
  when the feed is switched on again; then changes.
- **A client's part.** The path patterns of a subscription (§8) are
  written as feed patterns are: segments, `*` for one and `**` for any
  number. A node is in a client's part when its path matches one of
  them, or when a node under it does (its ancestors come with it). No
  path pattern means the whole tree. `tracks/*/name` gives each
  track's node and its name; `tracks/**` gives everything under
  `tracks`.
- The hub sends a client only the records of nodes in its part. A step
  that touches none of them is not sent to that client, so the
  revisions a client sees need not follow each other. Gaps are found
  by sequence numbers.
- A node that enters a client's part by a change (it is declared, or
  renamed by being removed and declared again) comes with its
  ancestors' declarations if the client was not sent them.

## 12. Commands

A command goes from a client to the publisher of a state feed, through
the hub. The feed's id is in the header.

**Command** (`0x60`)

| Type | Field |
| --- | --- |
| `u32` | The command's number, chosen by the sender. The hub numbers what it forwards again, and gives the client's number back in the result |
| `u32` | The node's id |
| `u8` | 1 set, 2 call |
| for set: a value | The value to give the node |
| for call: `str8` | The action's name |
| `u8` | Number of arguments |
| per argument: a value | |

**Command result** (`0x61`)

| Type | Field |
| --- | --- |
| `u32` | The command's number |
| `u8` | Status: 0 done; 1 refused; 2 replaced by a later set of the same node from the same client |
| `u8` | Reason, when refused: 0 none; 1 commands are off; 2 the feed has no publisher connected; 3 no such node; 4 the node is not in the client's part; 5 the node does not take that action; 6 the value is not one the node takes; 7 the node cannot be set; 8 another reason, in the text |
| `str8` | A text for a person, or empty |

- The hub must refuse a command when the feed's commands are off
  (reason 1), when the feed has no publisher connected (2), when the
  node is not in the tree (3), or when the node is not in the client's
  part (4).
- A source must answer every command it receives.
- A result says only whether the source took the command. What changed
  is told by changes frames, to every subscriber, the sender included.
- **Actions.** A source says which actions a node takes with an
  Actions record (§11). A call of an action the node did not list is
  refused by the source with reason 5. The actions of the mock are in
  [Design](../../Docs/Link/Design.md) §10.
- **Sets that wait.** The hub forwards at most one set for a node from
  a client at a time. A set that arrives while the previous one has no
  result yet waits; a later one replaces it, and the hub answers the
  replaced one with status 2. Calls are never replaced.

## 13. Discovery

- The hub registers a DNS-SD service through multicast DNS.
- Service type: **`_sonosthesia._tcp`**, domain `local`.
- The instance name is the hub's name. The service's port is the
  WebSocket port.
- The text record carries:

| Key | Value |
| --- | --- |
| `v` | The protocol version, `major.minor`: `0.1` |
| `id` | The hub's id as 16 lowercase hexadecimal digits |
| `path` | The WebSocket request path: `/link` |

- A hub answers a query sent from a port other than 5353 with a
  unicast answer to that port (multicast DNS, RFC 6762 §6.7), so that a
  client can browse without holding port 5353.

## 14. Fixtures

The tree that a source of Ableton Live publishes, and its own session
fixtures, are specified in [LiveSession.md](LiveSession.md).

Fixtures are in [`Fixtures/`](Fixtures/), one folder per group of
kinds.

- A fixture is two files of the same name: `<name>.hex` holds one
  frame as bytes, and `<name>.json` the content the bytes decode to.
- **The `.hex` file** is text: pairs of hexadecimal digits, one per
  byte. Spaces and line ends between pairs are ignored, and `#` starts
  a comment that runs to the end of its line.
- **The `.json` file** has `kind` (the name of the kind, in lower case
  with `-` between words: `hello`, `client-statistics`), `flags`,
  `feed`, `sequence`, and `body`, an object whose fields are named in
  [`Fixtures/README.md`](Fixtures/README.md).
- An implementation must decode each fixture to its description, and
  encode each description to the fixture's bytes exactly.
- The first fixture of each kind is written by hand from this
  document, not produced by an implementation.
- A change to this document that changes bytes changes the fixtures in
  the same commit.

## 15. Open points

1. Whether a frame should carry its own length, for transports that do
   not delimit messages. Not needed by WebSocket.
2. Whether events frames need a compact form for a single record. A
   record of a MIDI 1.0 message costs 8 bytes and its frame 24; measure
   before compacting.
3. ~~Whether text names need a length limit~~: names are `str8`, 255
   bytes at most (version 0.1).
4. How a source that is not the hub learns the hub clock well enough
   to stamp musical time that looks ahead. In version 0.1 it pings as a
   client does (§7); the mock does so.
5. Whether the hub should schedule MIDI sent to an output at its time
   rather than at once (§9).
6. **Planned for version 0.2, not specified here yet:** a fourth
   kind of feed that carries the streams of a control channel, each
   declared readable, writable or both with its schema; a demand by
   which the hub tells a publisher whether to send, which fields and
   how often (100 times a second at most); a kind in hello (game
   engine, workstation, tool) and a frame in which a peer describes
   itself (engine, version, platform, editor or build); a read-only
   state feed the hub publishes about itself and its peers. The draft
   is in the plan of Phase 3 of the section,
   [Docs/Link/Phase3-ChannelsAndRouting.md](../../Docs/Link/Phase3-ChannelsAndRouting.md)
   §5.2, written on 2026-12-19 with the owner's answers. Nothing of it
   is implemented, and this document changes, with its fixtures, at
   that plan's milestone M2. The owner decided the same day that the
   hub goes on playing a message sent to an output when it arrives
   (point 5): playing it at its time is not planned.
