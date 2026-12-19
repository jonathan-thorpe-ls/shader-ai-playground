# Link channels

What is a contract between the hub and its peers about control
channels and is not a frame: the schemas that travel, the words a peer
describes itself with, the tree of the hub's own state feed, and the
hub's mappings, routes and session files. The frames are in
[Protocol.md](Protocol.md) §6, §8 and §16. Written at M2 of the plan of
Phase 3 of the section
([Docs/Link/Phase3-ChannelsAndRouting.md](../../Docs/Link/Phase3-ChannelsAndRouting.md)),
on 2026-12-19. Reasons are not here: they are in
[Docs/Link/Design.md](../../Docs/Link/Design.md).

| | |
| --- | --- |
| Version | 1, with protocol 0.2 |
| State | Schemas, descriptions, `hub/state`, mappings, routes and hub sessions specified at M2. The note output and the pitched schemas (§8) are written at M10 |
| Fixtures | [`Fixtures/mapping`](Fixtures/mapping) and [`Fixtures/hubsession`](Fixtures/hubsession) (§9) |

## Contents

1. [Words](#1-words)
2. [Schemas that travel](#2-schemas-that-travel)
3. [Descriptions](#3-descriptions)
4. [The tree of hub/state](#4-the-tree-of-hubstate)
5. [Mappings](#5-mappings)
6. [Routes](#6-routes)
7. [Hub sessions](#7-hub-sessions)
8. [Hub channels and note outputs](#8-hub-channels-and-note-outputs)
9. [Fixtures](#9-fixtures)

## 1. Words

| Word | Meaning |
| --- | --- |
| **Channel**, **stream**, **field**, **schema** | As in Control Channels: a channel holds streams; each stream has a row of fields described by the channel's schema. Here a channel is always one a peer or the hub shares through a channel feed |
| **Owner** | The peer that declared a channel feed, or the hub |
| **Readable**, **writable** | Said from outside the owner: the owner sends a readable channel's streams; it takes a writable one's from the hub |
| **Route** | A rule of the hub: the streams of one channel, through a mapping, into another |
| **Mapping** | How each field of a route's destination is worked out from a source stream |
| **Hub channel** | A channel the hub owns, declared in its hub session (§8) |
| **Hub session** | Everything the hub is set to do with channels, kept as one file (§7) |

## 2. Schemas that travel

A schema travels as its name and its fields, in each declaration
(Protocol §16.1), so a channel of any schema can be shared. The schemas
below are those the hub knows by name, for hub channels and for the
window. A client of another engine that shares a channel of one of
these names gives it these fields, in this order. Units are those of
the Control Channels section; its Design (§4.1, §10.4) is the
reference.

Types: `float`, `vector2`, `vector3`, `quaternion`, `colour`, `id` (a
whole number held in a float). Modes: `fixed`, `changing`, `final`.

**`pointer`**: a pointer on a pad.

| Field | Type | Mode | Holds |
| --- | --- | --- | --- |
| `source` | id | fixed | The pad |
| `pointer` | id | fixed | Which pointer: 1 the mouse, 2 a pen, 16 and more a finger |
| `startPosition` | vector2 | fixed | Where it began, 0 to 1 across the pad |
| `startWorld` | vector3 | fixed | Where it began, in metres in the world |
| `position` | vector2 | changing | 0 to 1 across the pad |
| `world` | vector3 | changing | Metres in the world |
| `speed` | float | changing | Pad widths a second |
| `pressure` | float | changing | 0 to 1 |

**`collision`**: two bodies in contact. Metres, kilograms, seconds and
degrees, in the world.

| Field | Type | Mode | Field | Type | Mode |
| --- | --- | --- | --- | --- | --- |
| `source` | id | fixed | `mass` | float | fixed |
| `actor` | id | fixed | `momentum` | float | fixed |
| `point` | vector3 | fixed | `sourceSharpness` | float | fixed |
| `normal` | vector3 | fixed | `sourceHardness` | float | fixed |
| `impulse` | float | fixed | `actorSharpness` | float | fixed |
| `speed` | float | fixed | `actorHardness` | float | fixed |
| `relativeVelocity` | vector3 | changing | `contacts` | float | changing |
| `force` | float | changing | `slideSpeed` | float | changing |
| `incidence` | float | fixed | `slide` | float | changing |
| `approachSpeed` | float | fixed | `twistRate` | float | changing |
| `grazeSpeed` | float | fixed | `twist` | float | changing |
| `tangent` | vector3 | fixed | `partSpeed` | float | final |

The fields are in the order of the left column, then the right.

**`touch`**: an actor in a touch volume, in the volume's frame.

| Field | Type | Mode | Field | Type | Mode |
| --- | --- | --- | --- | --- | --- |
| `source` | id | fixed | `momentum` | float | fixed |
| `actor` | id | fixed | `sourceSharpness` | float | fixed |
| `startPosition` | vector3 | fixed | `sourceHardness` | float | fixed |
| `position` | vector3 | changing | `actorSharpness` | float | fixed |
| `velocity` | vector3 | changing | `actorHardness` | float | fixed |
| `speed` | float | changing | `depth` | float | changing |
| `distance` | float | changing | `normal` | vector3 | changing |
| `twist` | float | changing | `slideSpeed` | float | changing |
| `pinch` | float | changing | `slide` | float | changing |
| `curl` | float | changing | `rotation` | quaternion | changing |
| `grip` | float | changing | `twistRate` | float | changing |
| `incidence` | float | fixed | `partSpeed` | float | final |
| `approachSpeed` | float | fixed | | | |
| `grazeSpeed` | float | fixed | | | |
| `mass` | float | fixed | | | |

The fields are in the order of the left column, then the right.

**`note`**: a note, as the MIDI section's bridge holds it.

| Field | Type | Mode | Holds |
| --- | --- | --- | --- |
| `pitch` | float | changing | A note number, which may have a fraction |
| `velocity` | float | fixed | 0 to 1 |
| `bend` | float | changing | Semitones |
| `pressure` | float | changing | 0 to 1 |
| `slide` | float | changing | 0 to 1 |
| `channel` | id | fixed | A MIDI channel, 0 for none chosen |
| `releaseVelocity` | float | final | 0 to 1 |

A field's **component** is written after a dot: `x`, `y`, `z`, `w` for
vectors and quaternions, `r`, `g`, `b`, `a` for a colour.

## 3. Descriptions

The keys of a describe frame (Protocol §6) that the hub and the Unity
client understand. Values are text. A peer gives those it knows and
leaves out the others; a key not listed is shown as it is.

| Key | Holds | Example |
| --- | --- | --- |
| `engine` | The engine or program | `Unity`, `Ableton Live` |
| `engine.version` | Its version | `6000.7.0f1`, `11.3.22` |
| `mode` | `editor` (an editor, not playing), `play` (playing inside an editor), `build` | `play` |
| `build` | For a build: `development` or `release` | `development` |
| `platform` | The platform the program was built for | `macOS`, `Android` |
| `os` | The operating system and its version | `macOS 15.4` |
| `device` | The machine's model | `MacBookPro18,3` |
| `xr` | The device XR runs on, or `none` | `none` |
| `product` | The product or project | `SoundSynthesis` |
| `product.version` | Its version | `0.1` |
| `scene` | The active scene | `2 Shared Channels` |
| `host` | The machine's name | `studio-mac` |
| `client` | The client library and its version | `com.sonosthesia.link 2.0.0` |

A scene may add pairs of its own (`role: stage left`); they are shown
after the known ones.

## 4. The tree of hub/state

The state feed `hub/state` (Protocol §16.6). Paths are as Protocol §11
writes them; `<id>` is a peer id in decimal; a name of a port or a
channel is one segment (each `/` replaced by `-`).

| Path | Value |
| --- | --- |
| `hub/name`, `hub/id`, `hub/version`, `hub/address` | Text: the hub's name, its id (16 hexadecimal digits), the protocol version (`0.2`) and the address it listens on |
| `hub/session` | Text: the name of the hub session |
| `ports/in/<port>/open`, `ports/out/<port>/open` | Boolean: each MIDI port the hub knows and whether it is open |
| `peers/<id>/name`, `peers/<id>/application` | Text: from the peer's hello |
| `peers/<id>/kind` | Text: `other`, `engine`, `workstation`, `tool` |
| `peers/<id>/address` | Text: where it connected from; `inside the hub` for the Live bridge |
| `peers/<id>/since` | Integer: the hub clock when it connected |
| `peers/<id>/about/<key>` | Text: each pair of its description |
| `peers/<id>/channels/<name>/access` | Text: `r`, `w` or `rw` |
| `peers/<id>/channels/<name>/schema` | Text: the schema's name |
| `peers/<id>/channels/<name>/on` | Boolean: the feed's switch |
| `peers/<id>/channels/<name>/wanted` | Boolean: the hub's last demand |
| `peers/<id>/channels/<name>/rate` | Integer: the rate the hub asks for |
| `peers/<id>/channels/<name>/streams` | Integer: its streams in flight |
| `channels/<name>/schema`, `channels/<name>/streams` | The hub's own channels |
| `routes/<name>/on`, `routes/<name>/bound` | Boolean |
| `routes/<name>/from`, `routes/<name>/to` | Text: `owner/channel` |
| `routes/<name>/errors` | Text: the route's errors, one a line, empty when bound |
| `routes/<name>/streams` | Integer: its streams in flight |
| `notes/<name>/port`, `notes/<name>/mode` | Text (since M10) |
| `notes/<name>/bound`, `notes/<name>/sounding` | Boolean, integer (since M10) |

- The hub declares a node before setting it, and removes a peer's
  subtree when the peer leaves.
- Values that change with every stream (`streams`, `sounding`) are
  told at most four times a second; the others within a tenth of a
  second of their change.

## 5. Mappings

A mapping is JSON: one assignment for each destination field, or
component of one, that it writes.

```json
{ "assignments": [
    { "to": "level", "kind": "remap", "from": "speed", "in": [0, 2], "out": [0, 1] },
    { "to": "tint.r", "kind": "curve", "from": "force", "in": [0, 10], "out": [0, 1], "curve": { "type": "power", "exponent": 2 } },
    { "to": "size", "kind": "modulation",
      "base": { "from": "impulse", "in": [0, 20], "out": [0.1, 1] },
      "modulators": [ { "from": "incidence", "in": [0, 1], "out": [0, 1], "amount": 1, "op": "multiply" } ] },
    { "to": "key", "kind": "constant", "value": 60 },
    { "to": "where", "kind": "copy", "from": "position" } ] }
```

**`to`**: a destination field, or one component (`tint.r`). An
assignment to a whole field of width more than one writes every
component the same way; a constant may give an array instead, one
number a component.

**Sources** (`from`): a source field, one component of it
(`position.x`), or `age`, the seconds from the stream's begin to the
record being mapped. A whole field of width more than one as a source
of a remap, curve or modulation is read as its first component.

**Kinds**:

| Kind | Fields | Gives |
| --- | --- | --- |
| `constant` | `value` | The value |
| `copy` | `from` | The source as it is, component by component. A destination field with no assignment is a copy of the source field of the same name and type, when there is one; otherwise it is not written |
| `remap` | `from`, `in`, `out`, `clamp` | `t = (v − in[0]) / (in[1] − in[0])`, clamped to 0..1 unless `clamp` is false, then `out[0] + t × (out[1] − out[0])`. `in[0] = in[1]` gives `t = 0`. `clamp` is true by default |
| `curve` | the fields of `remap`, `curve` | The same, with `t` passed through the curve before the second step |
| `modulation` | `base`, `modulators`, `clamp` | The base (a remap, or a curve when it has `curve`, of its own `from`), then each of up to three modulators in turn. A modulator is a remap or a curve of another source giving `m`, with an `amount` (1 by default) and an `op`: `multiply` gives `r × (1 − amount + amount × m)`; `add` gives `r + amount × m`; `max` and `min` the larger and the smaller of `r` and `amount × m`. The result is clamped to the base's `out` range unless `clamp` is false |

**Curves** take `t` in 0..1 and give a value in 0..1 (points may leave
it):

| `type` | Fields | Gives |
| --- | --- | --- |
| `linear` | | `t` |
| `power` | `exponent` (> 0) | `t^exponent` |
| `smoothstep` | | `t × t × (3 − 2t)` |
| `steps` | `count` (≥ 1) | `floor(t × count) / count`, and 1 at `t = 1` |
| `points` | `points`: two to eight `[x, y]`, `x` rising | Straight lines between the points; before the first point its `y`, after the last its `y` |

**Steps.** Every kind may end with `step`: `{ "size": 1 }` rounds to
the nearest multiple of the size; `{ "scale": { "root": 60, "degrees":
[0, 2, 4, 5, 7, 9, 11] } }` rounds to the nearest note of the scale
(the degrees are semitones above the root, in each octave; between two
notes at equal distance the lower). The step is applied before the
clamp of a modulation.

**When.** Every kind may say `"when": "begin"` (worked out at the begin
and held) or `"always"` (the default: at the begin and whenever one of
its sources changes). A fixed destination field is worked out at the
begin only, and a final one at the end only, whatever `when` says.

**Applying a mapping.** The hub keeps the last value of each source
field of each stream (Protocol §16.3).

- **At a begin**, every fixed and changing destination field that an
  assignment or the default copy writes is worked out and sent.
- **At a set**, each changing destination field whose assignment reads
  a source the set carries (or `age`) and whose `when` is `always` is
  worked out; it is sent when its value differs from the one last
  sent for that stream.
- **At an end**, each final destination field is worked out and sent
  with the end, with the source's reason.
- A destination stream begins when its source stream begins (if the
  route admits it, §6) and ends when the source stream ends.

**Unknown kinds.** A reader that meets a kind, a curve type or an `op`
it does not know reports the assignment as an error (*unknown kind*)
and works the others.

## 6. Routes

```json
{ "name": "pad to lights", "on": true,
  "from": { "owner": "Left", "channel": "pad", "schema": { } },
  "to": { "owner": "Right", "channel": "lights", "schema": { } },
  "mapping": { "assignments": [ ] },
  "admit": { "field": "speed", "min": 0.1 },
  "streams": 64, "whenFull": "refuse", "rate": 0 }
```

- **`from`, `to`**: an owner's name and a channel's name. The owner is a
  peer's name as its hello gave it, `hub` for a hub channel, or `*` for
  every peer that shares a channel of that name. With `*` at both ends,
  each stream goes back to a channel of the peer it came from.
- **`schema`**: the schema each end was made for, as `{ "name",
  "fields": [ { "name", "type", "mode" } ] }`, with the type and mode
  as their words. Kept so that a route whose peer is absent can still
  be read and edited, and so that a channel that changed is told field
  by field.
- **`admit`**: a stream is admitted when, at its begin, the field's
  first component is at least `min` and at most `max` (either may be
  left out). A stream that is not admitted is counted and never
  travels.
- **`streams`**, **`whenFull`**: the most streams the route has in
  flight; at the most, a begin is refused (`refuse`) or ends the
  oldest of the route's streams with the reason *stolen*
  (`stealOldest`). Refused and stolen streams are counted. 64 and
  `refuse` by default.
- **`rate`**: the most frames of sets a second the route writes to its
  destination, 0 for no limit. A set held back waits, with the latest
  value of each field, for the interval to pass; a begin or an end
  goes at once, after the waiting sets of its stream.
- **Bound.** A route is bound while each end exists, the source is
  readable, the destination writable, and the mapping fits both
  schemas. An assignment that does not fit is an error of the route,
  and the others work. A route that is off is not bound and shows no
  error.
- **Loops.** A route from a hub channel into a hub channel that would
  close a cycle of hub channels is refused when it is made.
- **Demand.** What the hub asks of the owner of a readable channel
  (Protocol §16.2) is the union of the fields the bound routes reading
  it read, every field while the window watches it, and the lowest
  rate that the hub is set to for that channel (100 by default).

## 7. Hub sessions

A hub session is one JSON file, `<name>.hubsession.json`:

```json
{ "format": "sonosthesia-link-hub-session", "version": 1,
  "name": "Loopback Mapping",
  "channels": [ { "owner": "Left", "channel": "pad", "on": true, "rate": 100 } ],
  "hubChannels": [ ],
  "routes": [ ],
  "noteOutputs": [ ] }
```

- **`channels`**: the switch and the rate of each peer's channel, by
  its owner's name and its own. A channel not listed is on, at 100.
- **`hubChannels`** and **`noteOutputs`**: §8.
- **`routes`**: §6, in the order the window shows them. Route names are
  unique within a session.
- Names, never numbers of a connection: a session holds across
  restarts of the hub and of its peers.
- A reader ignores members it does not know; a writer keeps none it
  read and does not know.
- The hub keeps its present session beside its settings
  (`hub-session.json` in the folder of `hub.json`), written at each
  change and read at the next start.

**Loading does what it can.** Nothing a file holds is dropped because
it cannot be bound now. Each route and each output is bound, or
carries its errors, each saying what and why:

| Error | Code | When |
| --- | --- | --- |
| Missing client | `missing-client` | No peer of the owner's name is connected |
| Missing channel | `missing-channel` | The peer is there and shares no channel of that name |
| Wrong access | `wrong-access` | The source is not readable, or the destination not writable |
| Incompatible channel | `incompatible` | A field the mapping reads or writes is gone, or of another type or mode. The error names the fields; the assignments that still fit work |
| Missing hub channel | `missing-hub-channel` | A hub channel a route or an output names is not in the session |
| Missing port | `missing-port` | An output's port does not exist and cannot be made |
| Unknown kind | `unknown-kind` | An assignment of a kind, curve or `op` the hub does not know |
| Invalid assignment | `invalid` | An assignment that cannot be read: no `to`, no `from`, `in` or `out` that are not two numbers, a curve's points out of order |
| Cycle | `cycle` | The route closes a cycle of hub channels |

- An error clears when its cause does: a client that connects later
  binds its routes.
- Loading ends the streams and notes of what it replaces.

## 8. Hub channels and note outputs

Specified at M10, with the note output and the pitched schemas. Until
then a session's `hubChannels` and `noteOutputs` are kept as they are
read.

## 9. Fixtures

**Mapping fixtures** (`Fixtures/mapping/<name>.json`): a source schema,
a destination schema, a mapping, the records that go in and those that
must come out.

```json
{ "from": { "name": "...", "fields": [ ] }, "to": { "name": "...", "fields": [ ] },
  "mapping": { "assignments": [ ] },
  "route": { "admit": null, "streams": 64, "whenFull": "refuse" },
  "in": [ { "record": "begin", "stream": 1, "time": 0, "fields": { "speed": [1] } } ],
  "out": [ { "record": "begin", "stream": 1, "time": 0, "fields": { "level": [0.5] } } ],
  "errors": [ ] }
```

Times are microseconds. Output streams are numbered from 1 in the
order they begin. Each output record lists exactly the fields it must
carry. Values are numbers that a 32-bit float holds exactly, or are
compared within 10⁻⁵.

**Hub session fixtures** (`Fixtures/hubsession/<name>.json`): a
session, the peers present with the channels they share, and, for each
route, whether it is bound and its errors by code.

```json
{ "session": { },
  "peers": [ { "name": "Left", "channels": [ { "channel": "pad", "access": "r", "schema": { } } ] } ],
  "expect": { "routes": { "pad to lights": { "bound": false, "errors": ["missing-client"] } } } }
```
