# Link channels

What is a contract between the hub and its peers about control
channels and is not a frame: the schemas that travel, the words a peer
describes itself with, the tree of the hub's own state feed, and the
hub's mappings, routes and session files. The frames are in
[Protocol.md](Protocol.md) §6, §8 and §16. Written at M2 of the plan of
Phase 3 of the section
([Docs/Link/Done/Phase3-ChannelsAndRouting.md](../../Docs/Link/Done/Phase3-ChannelsAndRouting.md)),
on 2026-12-19. Reasons are not here: they are in
[Docs/Link/Design.md](../../Docs/Link/Design.md).

| | |
| --- | --- |
| Version | 3, with protocol 0.4 (version 2 went with protocol 0.3, version 1 with 0.2) |
| State | Schemas, descriptions, `hub/state`, mappings, routes and hub sessions specified at M2 of Phase 3; the note output and the pitched schemas (§8) at its M10. Version 2, at M2 of Phase 4 (2026-12-22): ranges of fields (§2.1), a route's mapping as a graph ([Graphs.md](Graphs.md)) with its `tick` and `tail` (§6), the errors of a graph (§7), hub sessions of version 2. Version 3, at M2 of Phase 5 (2026-12-23): a schema written by its name (§6.1), a route's warnings and the revision of its graph and a peer's version in `hub/state` (§4), and the call that gives a route's graph (§4.1). A hub session keeps version 2: what a hub writes has not changed |
| Fixtures | [`Fixtures/mapping`](Fixtures/mapping) and [`Fixtures/hubsession`](Fixtures/hubsession) (§9); [`Fixtures/graph`](Fixtures/graph) ([Graphs.md](Graphs.md) §10) |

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
| **Mapping** | How each field of a route's destination is worked out from a source stream: a graph ([Graphs.md](Graphs.md)), or assignments of the earlier form (§5) |
| **Range** | The least and the most a field's values are expected to take (§2.1) |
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

**`pitchedPointer`**, **`pitchedCollision`**, **`pitchedTouch`**: the
schemas `pointer`, `collision` and `touch` with one more field, last:

| Field | Type | Mode | Holds |
| --- | --- | --- | --- |
| `pitch` | float | fixed | The note number of the **target**: the pad, the touch volume, or the body that carries the collision source, which the stream's `source` names. It may have a fraction |

A keyboard is then a row of targets, each with its pitch, and a
contact anywhere on one plays the note of what it met. The Unity
client writes the field from a component on the target, with a
default for a target that has none ([Link Design](../../Docs/Link/Design.md) §24.9).

### 2.1 Ranges

Since version 2, a field may declare a **range**: the least and the
most its values are expected to take, one pair for every component,
written `"range": [least, most]` in JSON and sent in a channel's
declaration (Protocol §16.1). A range is expected, never enforced:
nothing clamps a value to it. Ids, quaternions and positions in the
world declare none. A declaration's ranges are the channel's own: one
channel may say its strikes reach 4 where the schema below says 2.

The ranges of the schemas the hub knows, from the default mappings
(§8.4) and from what the scenes of Phase 3 gave (balls struck at 1.1
to 5.9 m/s with impulses of 0.14 to 1.95 N·s); the owner has not read
them yet. The same table for programs is
[SchemaRanges.json](SchemaRanges.json); the hub and Unity each test
theirs against it:

| Schema | Ranges |
| --- | --- |
| `pointer` | `startPosition`, `position` 0..1; `speed` 0..4; `pressure` 0..1 |
| `collision` | `normal`, `tangent` −1..1; `impulse` 0..2; `speed`, `approachSpeed`, `grazeSpeed` 0..6; `relativeVelocity` −6..6; `force` 0..20; `incidence` 0..1; `mass` 0..2; `momentum` 0..1.5; the four of sharpness and hardness 0..1; `contacts` 0..8; `slideSpeed` 0..1; `slide` 0..1; `twistRate` −360..360; `twist` −90..90; `partSpeed` 0..2 |
| `touch` | `startPosition`, `position` −0.5..0.5; `velocity` −2..2; `speed` 0..2; `distance` 0..1; `twist` −90..90; `pinch`, `curl`, `grip` 0..1; `incidence` 0..1; `approachSpeed`, `grazeSpeed` 0..2; `mass` 0..2; `momentum` 0..1.5; the four of sharpness and hardness 0..1; `depth` 0..0.05; `normal` −1..1; `slideSpeed` 0..1; `slide` 0..1; `twistRate` −360..360; `partSpeed` 0..2 |
| `note` | `pitch` 0..127; `velocity` 0..1; `bend` −48..48; `pressure`, `slide`, `releaseVelocity` 0..1 |
| The pitched three | Those of the plain schema, and `pitch` 0..127 |

### 2.2 Components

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
| `hub/name`, `hub/id`, `hub/version`, `hub/address` | Text: the hub's name, its id (16 hexadecimal digits), the protocol version (`0.4`) and the address it listens on |
| `hub/session` | Text: the name of the hub session |
| `hub/accepts-graphs` | Boolean, since protocol 0.4: the hub takes graphs from tools (§4.1, `set-graph`) |
| `ports/in/<port>/open`, `ports/out/<port>/open` | Boolean: each MIDI port the hub knows and whether it is open |
| `peers/<id>/name`, `peers/<id>/application` | Text: from the peer's hello |
| `peers/<id>/kind` | Text: `other`, `engine`, `workstation`, `tool` |
| `peers/<id>/version` | Text, since protocol 0.4: the version the peer's hello gave, `major.minor`. A peer older than `hub/version` works, and may leave out what later versions tell (a tool of 0.2 declares no ranges) |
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
| `routes/<name>/errors` | Text: the route's errors, one a line, `code: text`; empty when it has none |
| `routes/<name>/warnings` | Text, since protocol 0.4: the warnings of its graph (Graphs.md §5), one a line, written as errors are; empty when it has none. A route with warnings and no error is bound and works |
| `routes/<name>/revision` | Integer, since protocol 0.4, from 1 to 2⁵³ − 1: a number that stands for the route's graph (§4.1) |
| `routes/<name>/streams` | Integer: its streams in flight |
| `notes/<name>/port`, `notes/<name>/mode` | Text: a note output's port, and `mpe` or `plain` |
| `notes/<name>/bound` | Boolean: on, its hub channel and its port found, its port open |
| `notes/<name>/errors` | Text: its errors, one a line |
| `notes/<name>/sounding` | Integer: the notes it sounds |
| `notes/<name>/keys` | Text: the keys it sounds, each once, in decimal, in order, separated by spaces |
| `notes/<name>/delay/count`, `…/median`, `…/p99`, `…/worst` | Integers: the hub's own delay of a contact to its bytes over its last 512 notes, in microseconds, from each note-on's time (the time its writer gave the record, on the hub clock) to its bytes given to the port's writer. It counts the writer's clock offset with the rest |

- The hub declares a node before setting it, and removes a peer's
  subtree when the peer leaves.
- Values that change with every stream (`streams`, `sounding`, `delay`) are
  told at most four times a second; the others within a tenth of a
  second of their change.

### 4.1 A route's graph

Since protocol 0.4 the node `routes/<name>` takes two actions
(Protocol §11, §12; its Actions record says so): `graph`, which reads
the route's graph, and `set-graph`, which replaces it.

**`graph`** has no argument. It changes nothing in the hub, and any
subscriber may call it.

- The result is *done*, with a value (Protocol §12): a text, the
  route's graph as a graph file (Graphs.md §2) named after the route.
  `from` and `to` are the schemas it is checked against now: those of
  the channels it is bound to, or those it was saved with. The file has
  one more member, `revision`, the number below for the graph it holds.
  It is no part of the graph: who reads the file leaves it out.
- A route of the earlier form gives its mapping turned into a graph
  (Graphs.md §9).
- It is refused with reason 8, and a text, when the graph cannot be
  told: a route whose two schemas are not known yet, or a graph file of
  more than 65,535 bytes.

**`set-graph`** puts a graph in a route that exists. It is for a tool in
which a person edits a graph, such as the Unity Editor, and it is the
only thing of a hub session that a client may change. It has two
arguments:

| Argument | Value |
| --- | --- |
| 1 | Text: the graph as a graph file (Graphs.md §2), at most 65,535 bytes. Its `name`, `from` and `to` are not used: the route keeps its name and its ends |
| 2 | Integer: the `revision` of the hub's graph that this one replaces, as the sender last knew it |

It is refused, and nothing changes, in this order:

| When | Reason |
| --- | --- |
| the sender's kind is not `tool` (Protocol §6): a scene never changes the hub | 8 |
| the hub does not take graphs: a switch of the hub's own, off until its user puts it on, told by `hub/accepts-graphs` | 1 |
| the arguments are not the two above, or the text is not a graph file | 6 |
| the route's two schemas are not known yet | 8 |
| the second argument is not the route's revision now: the graph was changed in the hub meanwhile, and the sender must read it first | 8 |
| the graph has an error against the route's schemas (Graphs.md §5). A warning is no error | 8 |

Otherwise the result is *done* with a value, an integer: the route's
revision now. The new graph applies from the next records, as an edit
in the hub's window does, and the streams in flight go on. A route of
the earlier form then holds a graph. A route that does not tick begins
to, 100 times a second, when the graph brings it its first node of time
(Graphs.md §6.3).

**The revision** stands for what the graph is, not for when it changed.
It is worked out from the graph's nodes, options, values and wires, and
not from the places of its nodes nor from its schemas. So:

- it changes whenever an edit changes what the graph does or holds, and
  not when a node is moved;
- it is the same again when an edit is undone, and after the hub is
  started again with the same session;
- it says that two graphs **differ**, never which of them is newer. How
  it is worked out is the hub's own affair: a client compares it for
  equality with one that the same hub gave it, and does nothing else
  with it.

## 5. Mappings

Since version 2 a route's mapping is a graph, its member `graph`
([Graphs.md](Graphs.md)). This section is the **earlier form**, the
assignments of version 1, which the hub still reads and turns into a
graph as Graphs.md §9 says. A route holds one or the other: a `graph`
when it has one, else its `mapping`.

A mapping of the earlier form is JSON: one assignment for each
destination field, or component of one, that it writes.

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
  "graph": { "nodes": [ ], "wires": [ ] },
  "admit": { "field": "speed", "min": 0.1 },
  "streams": 64, "whenFull": "refuse", "rate": 0, "tick": 100, "tail": 10 }
```

- **`graph`**: the route's mapping ([Graphs.md](Graphs.md)). A route
  of the earlier form has `mapping` instead (§5). A route made by
  command with neither has a new graph (Graphs.md §4) once both its
  schemas are known; until then it writes nothing.
- **`tick`**: the most evaluations a second of each stream of a graph
  of time when no record comes (Graphs.md §6.3); 100 by default, 0 for
  none. 0 for a route of the earlier form.
- **`tail`**: the most seconds a destination stream outlives its source
  while a node of the graph holds it (Graphs.md §6.4); 10 by default.

- **`from`, `to`**: an owner's name and a channel's name. The owner is a
  peer's name as its hello gave it, `hub` for a hub channel, or `*` for
  every peer that shares a channel of that name. With `*` at both ends,
  each stream goes back to a channel of the peer it came from.
- **`schema`**: the schema each end was made for, as `{ "name",
  "fields": [ { "name", "type", "mode", "range" } ] }`, with the type and mode
  as their words and the range when the field has one (§2.1). Kept so that a route whose peer is absent can still
  be read and edited, and so that a channel that changed is told field
  by field. It may be written as a text instead (§6.1).
- **`admit`**: a stream is admitted when, at its begin, the field's
  first component is at least `min` and at most `max` (either may be
  left out). A stream that is not admitted is counted and never
  travels.
- **`streams`**, **`whenFull`**: the most streams the route has in
  flight; at the most, a begin is refused (`refuse`) or ends the
  oldest of the route's streams with the reason *stolen*
  (`stealOldest`). Refused and stolen streams are counted. 64 and
  `refuse` by default. A stream in its tail is in flight, and is stolen
  before any whose source lives.
- **`rate`**: the most frames of sets a second the route writes to its
  destination, 0 for no limit. A set held back waits, with the latest
  value of each field, for the interval to pass; a begin or an end
  goes at once, after the waiting sets of its stream.
- **Bound.** A route is bound while each end exists, the source is
  readable and the destination writable. What of its graph does not
  fit the schemas is an error of the route (Graphs.md §5), and the
  rest works; so is an assignment of the earlier form that does not
  fit. A route that is off is not bound and shows no
  error.
- **Loops.** A route from a hub channel into a hub channel that would
  close a cycle of hub channels is refused when it is made.
- **Demand.** What the hub asks of the owner of a readable channel
  (Protocol §16.2) is the union of the fields the bound routes reading
  it read (Graphs.md §5) and those their admissions read, every field while the window watches it, and the lowest
  rate that the hub is set to for that channel (100 by default).

### 6.1 A schema by its name

Wherever a hub session or a graph file has a schema, a reader takes an
object as above **or a text**, as a channel hub's row in Unity has it:
a name, then optionally `:` and added fields between commas or spaces.

| Text | Schema |
| --- | --- |
| `"pointer"` | A schema the hub knows (§2), with its ranges (§2.1) |
| `"empty: x:fixed, level"` | `empty`, which has no field, and the fields given. Its name is `empty+x+level` |
| `"pointer: hue"` | A schema the hub knows and the fields given; its name is `pointer+hue` |

- An added field is `name[:type][:mode]`, the type and the mode in
  either order. A type is `float`, `vector2`, `vector3`, `quaternion`,
  `colour` or `id`, and is `float` when left out; a mode is `fixed`,
  `changing` or `final`, and is `changing` when left out. A field added
  this way declares no range.
- A text that cannot be read (a name the reader does not know, a word
  that is neither a type nor a mode, a field given twice) does not stop
  the file from loading. It is an error `invalid` of the route, and the
  end is as if it had no schema.
- A writer writes the object. The text is for a file written by hand.

## 7. Hub sessions

A hub session is one JSON file, `<name>.hubsession.json`:

```json
{ "format": "sonosthesia-link-hub-session", "version": 2,
  "name": "Loopback Mapping",
  "channels": [ { "owner": "Left", "channel": "pad", "on": true, "rate": 100 } ],
  "hubChannels": [ ],
  "routes": [ ],
  "noteOutputs": [ ] }
```

- **`version`**: 2 since routes hold graphs. A reader reads version 1
  too: its routes are of the earlier form (§5). The hub writes version
  2, each route that it can turn (its two schemas known) as a graph.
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
- Sessions saved as files are kept in a folder of sessions
  (`Link/Sessions` in the repository), where the hub's window opens
  and saves them and where a session given by name is looked for.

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
| Invalid | `invalid` | An assignment that cannot be read: no `to`, no `from`, `in` or `out` that are not two numbers, a curve's points out of order. In a graph: an option that cannot be read, two wires into one input, no *Source* or no *Destination*; a graph that holds with `tick` 0 |
| Cycle | `cycle` | The route closes a cycle of hub channels; or a wire of its graph closes a loop (Graphs.md §5) |
| Unknown node | `unknown-node` | A node of a type the catalogue does not have (Graphs.md §5) |
| Type mismatch | `type-mismatch` | A wire between ports of two types |
| Missing port | `missing-port` | A wire to a port its node does not have: a field gone from a schema |

- An error clears when its cause does: a client that connects later
  binds its routes.
- A **warning** (`no-range`, Graphs.md §5) is not an error: it is told
  beside the errors, is not counted with them, and the route is bound.
- Loading ends the streams and notes of what it replaces.

## 8. Hub channels and note outputs

### 8.1 Hub channels

```json
"hubChannels": [ { "channel": "notes", "schema": "note", "streams": 64 } ]
```

- **`channel`**: its name, unique among the session's hub channels.
  Routes and outputs name it with the owner `hub`.
- **`schema`**: the name of a schema of §2, or a schema written out as
  `{ "name", "fields": [ { "name", "type", "mode" } ] }`. A name the hub
  does not know makes the hub channel an error of the outputs and routes
  that name it (`missing-hub-channel`, with the reason).
- **`streams`**: the most streams it holds, 64 by default.
- A hub channel is readable and writable: routes write into it and read
  from it. Nothing it holds is sent to a peer unless a route says so.
  It shows in `hub/state` and in the window under the owner `hub`.

### 8.2 Note outputs

```json
"noteOutputs": [ { "name": "keys", "channel": "notes", "port": "Link Notes", "on": true,
  "mode": "mpe", "zone": "lower", "members": 15, "bendRange": 48,
  "midiChannel": 1, "polyPressure": true, "slideController": 74,
  "velocity": 0.8, "releaseVelocity": 0.5, "leastLength": 0 } ]
```

A note output plays the streams of a hub channel as notes on a MIDI
port of the hub's machine, one note a stream.

| Member | Default | Holds |
| --- | --- | --- |
| `name` | | Unique among the session's outputs |
| `channel` | | The hub channel it plays. Its schema needs a float field `pitch`; it reads `velocity`, `bend`, `pressure`, `slide`, `channel` and `releaseVelocity` when it has them, by name (the `note` schema of §2 has them all) |
| `port` | | An output port of the hub's machine, by name. A name that is no port of the machine makes a virtual port of that name where the system has them (macOS, Linux); elsewhere the output shows `missing-port` until a port of that name appears |
| `on` | `true` | Off, it plays nothing, and what it played ends |
| `mode` | `mpe` | `mpe` or `plain` |
| `zone` | `lower` | MPE: `lower` (master channel 1, members from 2 up) or `upper` (master channel 16, members from 15 down) |
| `members` | 15 | MPE: the member channels, 1 to 15 |
| `bendRange` | 48 in MPE, 2 in plain | Semitones at full bend |
| `midiChannel` | 1 | Plain: the channel, 1 to 16 |
| `polyPressure` | `true` | Plain: pressure as polyphonic key pressure, or as channel pressure |
| `slideController` | 74 | The controller that carries `slide` |
| `velocity` | 0.8 | The velocity of a begin that carries no `velocity` |
| `releaseVelocity` | 0.5 | The release velocity of an end that carries no `releaseVelocity` |
| `leastLength` | 0 | Seconds. An end that comes sooner after its begin waits until then |

**Errors**, shown on the output as a route shows its own (§7):
`missing-hub-channel` (no hub channel of that name, or one whose schema
is unknown), `incompatible` (its schema has no float `pitch`),
`missing-port` (the port does not exist and cannot be made, or could
not be opened, with the system's reason).

### 8.3 The encoder

The encoder is that of the MIDI section's bridge
([MIDI Design](../../Docs/MIDI/Design.md) §5.3), and the fixtures of
§9 hold both to the same bytes. MIDI channels below are numbered from 1
as a person reads them; on the wire they are 0 to 15.

- **Configuration**, before the first note after the output starts or
  its settings change: in MPE, on the master channel, RPN 6 (the MPE
  configuration) with the number of members, then, when `bendRange` is
  not 48, RPN 0 (the bend range) on each member channel; in plain
  MIDI, RPN 0 on the channel when `bendRange` is not 2. An RPN is sent
  as controllers 101 and 100 (its number), 6 (the value), 38 for RPN 0
  (the cents), then 101 and 100 at 127.
- **The key** is the pitch at the begin rounded to the nearest whole
  number (a half away from zero), clamped to 0..127. What is left, and
  the stream's `bend`, make the note's bend: `(pitch − key + bend) /
  bendRange`, clamped to −1..1, sent as a 14-bit value, `8192 + round(u
  × 8191)` above the centre and `8192 + round(u × 8192)` below.
- **The velocity** is `round(velocity × 127)` clamped to 1..127; the
  release velocity, pressure and slide are `round(v × 127)` clamped to
  0..127. A half rounds away from zero.
- **The channel.** In MPE each note takes the member channel with the
  fewest notes sounding; among those, the one whose last note ended
  longest ago, a channel never used first, and among those the lowest.
  More notes than members share a channel, and each such note is
  counted. In plain MIDI every note is on `midiChannel`, or on the
  stream's `channel` when that is 1 to 16.
- **A begin** sends, in MPE, the bend, the slide and the channel
  pressure of its channel, then the note-on. In plain MIDI it sends
  the bend and the slide, the note-on, then the key's pressure when it
  is not 0 (polyphonic), or the channel pressure (when `polyPressure`
  is false, before the note-on).
- **A set** sends what changed of the bend, the slide and the
  pressure, in that order. A value is sent only when its 7-bit or
  14-bit form differs from the one last sent on that channel (on that
  key, for polyphonic pressure).
- **An end** sends the note-off with the release velocity: at once, or
  `leastLength` after the begin when that is later.
- **Rule 8.** Whatever ends an output's notes other than their streams
  (the output switched off, changed or removed, its port closed, the
  session loaded, the hub closing) sends the note-off of each note
  sounding, oldest first, with release velocity 0. *Panic* does the
  same; *test note* plays key 60 at velocity 0.8 for half a second, on
  a channel chosen as for any note.

### 8.4 Default mappings

The window starts a route from a contact channel into a hub channel of
the `note` schema with the mapping below, as a start to edit. Since
version 2 each is a template graph (`Link/Graphs/Templates`,
`<schema> to note.linkgraph.json`), worked out as the assignments below
are. A
pitched schema copies `pitch`; a plain one maps a position onto two
octaves from C3 (48) on the major scale of C. Units are those of §2.

| `note` field | From `touch` | From `collision` | From `pointer` |
| --- | --- | --- | --- |
| `pitch` | Pitched: a copy. Plain: `startPosition.x` −0.5..0.5 to 48..72, on the scale | Pitched: a copy. Plain: `point.x` −1.5..1.5 to 48..72, on the scale | Pitched: a copy. Plain: `startPosition.x` 0..1 to 48..72, on the scale |
| `velocity` | `approachSpeed` 0..2 to 0.2..1, a power of 0.5, multiplied by `incidence` 0..1 to 0.5..1 | `momentum` 0..1.5 to 0.15..1, a power of 0.5, multiplied by `incidence` 0..1 to 0.5..1 | 0.8 |
| `pressure` | `depth` 0..0.05 to 0..1 | `force` 0..20 to 0..1 | `pressure` (a copy by name) |
| `slide` | `position.z` −0.5..0.5 to 0..1 | `slideSpeed` 0..1 to 0..1 | `position.y` 0..1 to 0..1 |
| `bend` | `position.x` −0.5..0.5 to −12..12, plus `startPosition.x` −0.5..0.5 to 12..−12, not clamped | `twist` −90..90 to −2..2 | `position.x` 0..1 to −12..12, plus `startPosition.x` 0..1 to 12..−12, not clamped |
| `releaseVelocity` | `partSpeed` 0..2 to 0..1 | `partSpeed` 0..2 to 0..1 | 0.5 |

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

**Note fixtures** (`Fixtures/notes/<name>.json`): a note output, the
records of a hub channel of the `note` schema that go in, and every MIDI
message that must come out, in order, with its time.

```json
{ "output": { "mode": "mpe" },
  "in": [ { "record": "begin", "stream": 1, "time": 0, "fields": { "pitch": [60.5], "velocity": [0.6] } } ],
  "out": [ { "time": 0, "bytes": "B0 65 00" } ] }
```

Times are microseconds; an end held back by `leastLength` comes out at
its later time. `bytes` are one message in hexadecimal.
