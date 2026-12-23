# Link mapping graphs

What a route does to each stream, drawn as nodes and wires: the file,
the types and roles of nodes, how a graph is checked and worked out,
and what every node type gives. The list of node types with their
ports and options is the catalogue, [GraphNodes.json](GraphNodes.json),
beside this document. Routes, hub sessions and the schemas that travel
are in [Channels.md](Channels.md); the frames in
[Protocol.md](Protocol.md). Written at M2 of the plan of Phase 4 of
the section
([Docs/Link/Done/Phase4-MappingGraphs.md](../../Docs/Link/Done/Phase4-MappingGraphs.md)),
on 2026-12-22. Reasons are not here: they are in
[Docs/Link/Design.md](../../Docs/Link/Design.md).

| | |
| --- | --- |
| Version | Graph files 1; catalogue 1; with protocol 0.4 and Channels.md 3 |
| State | Specified at M2 of Phase 4. Changed at M2 of Phase 5 (2026-12-23): a `declared` range with nothing declared is 0 to 1 with a warning (§3.3, §5), where it was an error; a schema may be written by its name (§2). Not confirmed by the owner |
| Fixtures | [`Fixtures/graph`](Fixtures/graph) (§10) |

## Contents

1. [Words](#1-words)
2. [The file](#2-the-file)
3. [Types, values and ranges](#3-types-values-and-ranges)
4. [Roles and the catalogue](#4-roles-and-the-catalogue)
5. [How a graph is checked](#5-how-a-graph-is-checked)
6. [How a graph is worked out](#6-how-a-graph-is-worked-out)
7. [The nodes](#7-the-nodes)
8. [Keys and eases](#8-keys-and-eases)
9. [Mappings of the earlier form](#9-mappings-of-the-earlier-form)
10. [Fixtures](#10-fixtures)

## 1. Words

| Word | Meaning |
| --- | --- |
| **Graph** | What a route does to each stream of its source: nodes joined by wires. Always a mapping graph here |
| **Node** | One step of a graph, of a **type** the catalogue lists. It has ports and options |
| **Port** | Where a value enters (an input) or leaves (an output) a node. It has a name and a type |
| **Wire** | From an output port to an input port of the same type |
| **Option** | A setting of a node that is written and never wired |
| **Evaluation** | One working-out of a graph for one stream, at one time |
| **Tick** | An evaluation made because time passed, not because a record came |
| **Hold** | What a node does when it keeps its stream alive after the source stream has ended |
| **Tail** | The time between the end of a source stream and the end of its destination stream |
| **Declared range** | The range a schema says a field's values are expected in (§3.3) |

## 2. The file

A graph is JSON:

```json
{ "format": "sonosthesia-link-graph", "version": 1, "name": "strike to glow",
  "from": { "name": "collision", "fields": [ { "name": "impulse", "type": "float", "mode": "fixed", "range": [0, 2] } ] },
  "to": { "name": "glow", "fields": [ { "name": "level", "type": "float", "mode": "changing" } ] },
  "nodes": [
    { "id": "source", "type": "source", "at": [0, 0] },
    { "id": "n1", "type": "remap", "at": [240, 40], "options": { "in": "declared", "out": [0.1, 1] } },
    { "id": "n2", "type": "envelope", "at": [480, 40], "inputs": { "time": 1.5 } },
    { "id": "destination", "type": "destination", "at": [760, 0] } ],
  "wires": [ { "from": "source.impulse", "to": "n1.value" },
             { "from": "n1.value", "to": "n2.amplitude" },
             { "from": "n2.value", "to": "destination.level" } ] }
```

| Member | Holds |
| --- | --- |
| `format`, `version` | `sonosthesia-link-graph`, 1. Only in a file that stands alone |
| `name` | Text; for a person |
| `from`, `to` | The schemas the graph was made for, as Channels.md §6 writes a route's (with ranges, §3.3), field by field or by its name. Only in a file that stands alone: in a route, the route's own schemas are the graph's |
| `nodes` | Each: `id` (text, unique in the graph, with no `.`), `type` (a type of the catalogue), `at` (its place, two numbers, the left and top of the node in the editor's units; a reader that cannot place nodes lays them out by depth), `options` (by name; an option left out has its default), `inputs` (by input port name: the value of a port with no wire, a number for every component or one number a component) |
| `wires` | Each: `from`, an output port written `node.port`; `to`, an input port written the same way |

- **A graph in a route** is the route's member `graph` (Channels.md
  §6), without `format`, `version`, `from` and `to`.
- **A graph as a file** is `<name>.linkgraph.json`. Graphs are kept in
  a folder of graphs (`Link/Graphs` in the repository), found as the
  folder of sessions is (Channels.md §7). A file imported into a route
  whose schemas differ from its own is checked against the route's:
  wires whose ports exist work, the others are errors (§5).
- **The file of a route** is the one named after it in the folder of
  graphs, a `/`, `\` or `:` of its name written `-`. It is how a graph
  made elsewhere (exported from Unity) reaches a route: the hub never
  takes it by itself. Its window offers **Import** beside the route
  while the file says another graph than the route's (their revisions
  differ, Channels.md §4.1) and was written after the route's graph was
  last changed: in the hub, or, for a route loaded with a session,
  when the session was saved. A route made in the hub whose graph was
  not changed since is offered any file of its name.
- **Templates** are graph files in `Link/Graphs/Templates`. A template
  **fits** a route when every Source and Destination port it wires,
  and every Destination port it gives a value, exists in the route's
  schemas with the type it has in the template's own. The six default
  mappings of contacts to notes (Channels.md §8.4) are templates of a
  hub, which a file of the same name replaces.
- **What a reader does not know it keeps.** A node of an unknown type,
  an option of an unknown name, and members it does not know are kept
  and written back as they were read.

## 3. Types, values and ranges

### 3.1 Types

The six types of a field (Channels.md §2), with their widths in floats
and their defaults. The catalogue gives each a colour, the same in
every editor.

| Type | Width | Default | Components |
| --- | --- | --- | --- |
| `float` | 1 | 0 | |
| `vector2` | 2 | 0 0 | `x y` |
| `vector3` | 3 | 0 0 0 | `x y z` |
| `colour` | 4 | 0 0 0 1 | `r g b a` |
| `quaternion` | 4 | 0 0 0 1 | `x y z w` |
| `id` | 1 | 0 | A whole number held in a float |

- **A wire joins two ports of one type.** Nothing converts by itself;
  nodes convert (*Split*, *Combine*, *Length*, *Gradient*, *To Float*,
  *To Id*).
- **A typed node** has the option `type`, one of the types its
  catalogue entry lists, the first of them by default unless it says
  otherwise. Its ports of type `T` take that type. A port with
  `types` exists only when the node's type is one of them.
- **Values** are 32-bit floats. Arithmetic is component by component.
  A value written in `inputs` or a default given as one number serves
  every component.

### 3.2 Values of ports with no wire

An input port with no wire takes, in order: the value `inputs` gives
it; the catalogue's `default` for that port; the type's default. A
Destination port is the exception: with no wire and no value in
`inputs`, it writes nothing (§6.2).

### 3.3 Ranges

A field of a schema may declare the range its values are **expected**
in: `"range": [least, most]`, one pair for every component. Nothing
clamps a value to it; editors mark a value outside it. Ids,
quaternions and positions in the world declare none.

A port's range, when it has one:

| Port | Range |
| --- | --- |
| A Source or Destination port | Its field's range |
| An output whose catalogue entry gives two numbers | Those |
| An output whose catalogue entry names an input port (`"range": "value"`) | The range of what is wired to that input; none when nothing is |
| An output whose catalogue entry names an option (`"range": "out"`) | That option's range, resolved |
| Any other port | None |

A *Remap* or a *Curve* may set `in` to `declared`: the range of what is
wired to its `value` input. It may set `out` to `declared`: the range
of the first Destination port its output is wired to (in the order of
`wires`). Declared ranges are resolved when a graph is checked against
the schemas of the channels it works between (§5), so one graph serves
channels whose ranges differ.

**When there is no range to take, `declared` is 0 to 1**, and the node
carries the warning `no-range` (§5), one for each option:

- `in`, when a wire that works reaches `value` and the port it comes
  from has no range;
- `out`, when a wire that works leaves the node's output, and the first
  Destination port it reaches has no range, or it reaches none.

With no such wire the option is 0 to 1 and there is no warning: a node
just added to a graph is not yet wrong.

## 4. Roles and the catalogue

| Role | Ports | Types |
| --- | --- | --- |
| `input` | Outputs only | *Source*, *Stream*, *Constant* |
| `output` | Inputs only | *Destination* |
| `process` | Both | Every other |

A graph has exactly one *Source* and exactly one *Destination*. The
ports of *Source* are the fields of the source schema, those of
*Destination* the fields of the destination schema, each with the
field's name, type and range (catalogue: `"schema": "from"` and
`"to"`).

**A new graph** for a route has a *Source*, a *Stream* and a
*Destination*, and a wire from each Source port to the Destination port
of the same name and type.

**The catalogue**, [GraphNodes.json](GraphNodes.json), declares every
node type:

| Member | Holds |
| --- | --- |
| `types`, `eases`, `categories` | The six types (name, width, colour, default), the names of eases (§8.2), and the categories in the order a menu lists them |
| `type`, `role`, `category`, `title` | Its name in files, its role, where a menu puts it, and the words an editor shows |
| `typed` | When present: the types its option `type` may take, and the default |
| `inputs`, `outputs` | Each port: `name`, `type` (a type, or `T`), `default` (inputs), `range` (outputs), `types` (§3.1) |
| `options` | Each option: `name`, `kind`, `default`, and for some kinds `values` or `declared`. `when` names another option and the value for which this one is shown; it is read whatever `when` says |
| `schema` | `from` or `to`: the ports are a schema's fields |
| `time` | `true` when the node depends on time; or the outputs whose being wired makes it so (*Stream*) |
| `holds` | `true` when the node may hold its stream (§6.4) |

Kinds of options:

| Kind | Value |
| --- | --- |
| `number` | A number |
| `bool` | `true` or `false` |
| `choice` | One of `values` |
| `ease` | One of the catalogue's `eases` |
| `range` | Two numbers, or `declared` when the option allows it |
| `numbers` | An array of numbers |
| `values` | An array of numbers, one a component of the node's type; its default is the type's (`"default": "type"`) |
| `keys` | One to sixteen keys (§8.1) |
| `stops` | Two to eight stops, each `[t, r, g, b, a]`, `t` rising |

## 5. How a graph is checked

A graph is checked against the schemas of the two channels it works
between, when its route binds and whenever the graph changes. Checking
gives the order of its nodes, its errors, the nodes it works out and
the fields it reads and writes.

**Errors**, each on its node, or on its node and port:

| Code | When |
| --- | --- |
| `unknown-node` | A node of a type the catalogue does not have. It is kept as it is, and what depends on it is not written. The wires to and from it carry nothing and have no error of their own |
| `type-mismatch` | A wire between ports of two types: among them a wire to a Source or Destination field retyped since it was drawn |
| `cycle` | A wire that closes a loop. The nodes of the loop are in error |
| `missing-port` | A wire from or to a port its node does not have: a field gone from a schema, a component gone with a node's type. The wire is kept |
| `invalid` | An option that cannot be read (a range that is not two numbers, keys out of order, a choice not listed); a second wire into one input; a second *Source* or *Destination*, or none; a wire that names no node |

**Warnings.** A warning says that something was assumed. It sits where
an error would, has a code and a text as an error does, and stops
nothing: the node is worked out, the fields that depend on it are
written, the route is bound. Warnings are kept apart from errors
wherever they are told (Channels.md §4, §7).

| Code | When |
| --- | --- |
| `no-range` | A remap's or a curve's `in` or `out` set to `declared` where there is no range to take: 0 to 1 was taken (§3.3). On the node |

The text of `no-range` names the option, the field and its schema when
the port is a field's, what was taken, and the two remedies: type the
range in the node, or declare one for the field.

- **Where an error sits.** An error of a wire sits on the port the wire
  reaches (`type-mismatch`, a second wire into one input); `missing-port`
  on the port that is missing, at whichever end; `cycle`,
  `unknown-node` and an option that cannot be read on the
  node. An error of the route as a whole (no *Source*, a graph that
  holds with `tick` 0) has no node.
- A wire in error carries nothing: the input it reaches takes its
  value as if it had no wire. Of two wires into one input, the first in
  the order of `wires` works and the second is in error.
- A node in error is not worked out, and nothing that depends on it
  is: **a Destination field whose way back to the inputs passes a node
  in error is not written.** The others work.
- A graph with no *Destination* writes nothing.

**What is worked out.** Only nodes from which a path of wires reaches
a Destination port are worked out, in an order where every node comes
after the nodes that feed it. The others are drawn and checked, and
show no value.

**Demand.** The source fields a graph **reads** are the Source ports on
a path to a Destination port that is written. The hub asks the
source's owner for those (Channels.md §6).

**A graph of time** is one where a worked-out node is of time
(catalogue `time`), or a *Stream* port that makes it so is wired on a
path to the Destination. **A graph that holds** is one where a
worked-out node may hold and its option `holds` is true.

## 6. How a graph is worked out

### 6.1 Moments

Each stream of the source is worked out by itself: nothing in a graph
sees another stream. Each evaluation has a time on the hub clock (or a
scene's clock); its **age** is the seconds since the source stream
began and its **step** `dt` the seconds since the stream's last
evaluation (0 at the begin).

| Moment | What is read | What is written |
| --- | --- | --- |
| The source begins | The fields its begin carries | The destination's begin: every Destination field of mode fixed or changing that is written |
| A set of the source | The fields it carries | A set of the changing Destination fields whose value differs from the one last sent |
| A tick (§6.3) | Nothing new | The same |
| The source ends | Its final fields | When nothing holds (§6.4): the destination's end, with its final fields and the source's reason. Otherwise a set as above, and the tail begins |
| The tail ends | | The destination's end, with its final fields and the source's reason |

- A Source port gives the stream's last value of its field. A field
  the stream has not carried gives its type's default; so does a
  final field until the source ends.
- **The evaluation that ends a destination stream sends no set**: its
  end carries only its final fields.
- **Fixed** Destination fields are worked out at the begin and kept.
  **Changing** ones at every evaluation. **Final** ones at the
  evaluation that ends the destination stream.
- An evaluation works out every node that is worked out (§5), in
  order, whatever changed.
- **No node reads a clock.** A node of time depends only on the times
  of the evaluations, so the same records give the same curve at any
  rate of ticks, sampled elsewhere.

### 6.2 The destination's fields

A Destination port with a wire gives its field the value of the wire;
one with a value in `inputs` gives that value; one with neither is not
written: it is left out of the destination's records.

### 6.3 Ticks

A route has a **tick**: the most evaluations a second it makes of each
stream when no record comes (Channels.md §6; 100 by default, 0 for
none). Only a graph of time is ticked. A tick evaluates every stream in
flight, those in their tail included.

### 6.4 Holding and tails

A node that may hold (*Envelope*, *Tracked Envelope*) **holds** its
stream after the source has ended while it has not finished (§7.7),
when its option `holds` is true. At the source's end, and at each tick
after it:

- if no node holds, the destination stream ends at that evaluation;
- if the time since the source's end has reached the route's `tail`
  (seconds; 10 by default), the destination stream ends there, and
  the route counts it (`tailCut`);
- otherwise the destination stays, its changing fields sent as they
  change.

A graph that holds needs ticks: a route whose graph holds and whose
tick is 0 has the error `invalid`, and its streams end with their
source.

- **A stream in its tail is in flight**: it counts against the route's
  most streams, and *steal oldest* takes the oldest stream in its tail
  before any whose source lives (Channels.md §6).
- **Ends that do not wait.** A source lost, a route changed in its ends,
  removed or switched off, and a hub session loaded end the
  destination streams at once, those in their tail too.
- **A source stream number used again** while the stream of the earlier
  use is in its tail: the earlier destination stream ends at once
  (reason reset), and the new one begins.

### 6.5 A graph changed while streams pass

The next evaluation of each stream uses the new graph. A node keeps its
state when the new graph has a node of the same id and type with the
same type option; others start as at a begin, at that evaluation.
Fixed Destination fields keep what they had.

## 7. The nodes

Every type is in the catalogue with its ports and options. Below, a
port is named by its name; `v` is the node's `value` input. Formulas
are per component unless said. `ease(u)` is §8.2; `keys(t)` is §8.1.

### 7.1 Input and output

| Node | Gives |
| --- | --- |
| *Source* | Each field of the stream (§6.1) |
| *Stream* | `gate`: 1 until the source's end, 0 from that evaluation on. `age`: the age. `release`: 0 until the source's end, then the seconds since it |
| *Constant* | Its option `value` |
| *Destination* | Writes (§6.2) |

### 7.2 Math

| Node | Gives |
| --- | --- |
| *Add*, *Subtract*, *Multiply* | `a + b`, `a − b`, `a × b` |
| *Divide* | `a / b`; 0 where `b` is 0 |
| *Min*, *Max* | The smaller, the larger |
| *Negate*, *Abs* | `−v`, `|v|` |
| *Power* | `v ^ exponent` when `v > 0`; when `v = 0`, 1 if `exponent` is 0 and 0 otherwise; 0 when `v < 0` |
| *Clamp* | `min(max(v, min), max)` |
| *Mix* | `a + (b − a) × t`, not clamped |
| *Select* | `a` when `value ≥ threshold`, else `b` |
| *Scale* | `v × by` |

### 7.3 Shape

**Remap.** With `in = [i0, i1]` and `out = [o0, o1]`, resolved (§3.3):
`t = (v − i0) / (i1 − i0)`, or 0 when `i0 = i1`; `t` clamped to 0..1
when `clamp`; the output is `o0 + t × (o1 − o0)`.

**Curve.** As *Remap*, with `t` passed through its shape before the
last step:

| `shape` | Gives |
| --- | --- |
| `linear` | `t` |
| `power` | `max(t, 0) ^ exponent`; `exponent` above 0 |
| `smoothstep` | `t × t × (3 − 2t)` |
| `steps` | `floor(t × n) / n`, and 1 when `t ≥ 1`; `n` is `count` rounded down, at least 1 |
| `keys` | `keys(t)` (§8.1) |

**Quantise.** `mode` `size`: `round(v / size) × size`, a half rounded
away from zero; `v` itself when `size` is not above 0. `mode` `scale`:
the note `root + 12k + d`, for any whole `k` and any `d` of `degrees`,
nearest to `v`; between two at equal distance the lower; `v` itself
when `degrees` is empty.

**Modulate.** With `r = base`, `m = modulator` and `amount`: `multiply`
gives `r × (1 − amount + amount × m)`; `add` gives `r + amount × m`;
`max` and `min` the larger and the smaller of `r` and `amount × m`.

**Gradient.** Its stops `[t, r, g, b, a]`, `t` rising: the colour of
the first stop at or below its `t`, that of the last at or above its
`t`, and between two stops their mix, component by component, by
where `v` falls between their `t`.

### 7.4 Vectors

| Node | Gives |
| --- | --- |
| *Split* | Each component of `v`, as its own port |
| *Combine* | The value of its type from its component ports |
| *Length* | `sqrt(x² + y² (+ z²))` |
| *HSV* | The colour of hue `h` (wrapped: `h − floor(h)`), saturation `s` and value `v` (each clamped to 0..1) and alpha `a`, by the usual six sectors: with `i = floor(6h) mod 6`, `f = 6h − floor(6h)`, `p = v(1 − s)`, `q = v(1 − fs)`, `u = v(1 − (1 − f)s)`, `(r, g, b)` is `(v,u,p)`, `(q,v,p)`, `(p,v,u)`, `(p,q,v)`, `(u,p,v)`, `(v,p,q)` for `i` from 0 to 5 |
| *To Float*, *To Id* | The number as it is, under the other type |

### 7.5 Time without state of its own

| Node | Gives |
| --- | --- |
| *Latch* | `at` `begin`: what `v` was at the begin, from then on. `at` `end`: `v` as it is until the source's end, then what it was at that evaluation |
| *Change* | `mode` `difference`: `v` less what it was at the begin. `ratio`: `v` divided by what it was at the begin; 0 where that was 0 |

### 7.6 Filters

Each keeps a state for each stream. At the begin it starts as said;
at an evaluation whose `dt` is 0 its output does not change.

| Node | Starts | At each evaluation |
| --- | --- | --- |
| *Smooth* | `y = v` | `τ = rise` where `v > y`, else `fall`; `k = 1` when `τ ≤ 0`, else `1 − exp(−dt / τ)`; `y = y + (v − y) × k` |
| *One Euro* | `y = v`, `d = 0` | `α(c) = 1 / (1 + 1 / (2π c dt))`; `d = d + α(dCutoff) × ((v − y) / dt − d)`; `c = minCutoff + beta × |d|`; `y = y + α(c) × (v − y)` |
| *Slew* | `y = v` | `y = y + clamp(v − y, −fall × dt, rise × dt)`; a `rise` or `fall` not above 0 does not limit |
| *Speed* | `y = 0`, `p = v` | `s = (v − p) / dt`; `p = v`; `k` as *Smooth* with `τ = smooth`; `y = y + (s − y) × k` |

A filter's output is `y`. *One Euro* is the filter of the One Euro
paper (Casiez, Roussel and Vogel, 2012), as Control Channels' *Smooth*
has it, the derivative taken from the last output.

### 7.7 Envelopes

Stage times below 1 ms count as no time: the stage is skipped. A stage
from `a` to `b` over `T` seconds with an ease gives, at `u` seconds
into it, `a + (b − a) × ease(u / T)`.

**Envelope** plays one shape from the begin, whatever the source does
after. `amplitude` and `time` are read at the begin; `modulation` at
every evaluation.

- `mode` `stages`: with `A = attack × time`, `D = decay × time`,
  `H = hold × time`, `R = release × time`: from 0 to 1 over `A`
  (`attackEase`); from 1 to `sustain` over `D` (`decayEase`); `sustain`
  for `H`; from `sustain` to 0 over `R` (`releaseEase`); then 0. It is
  **finished** when the age reaches `A + D + H + R`.
- `mode` `keys`: `keys(age / time)`, with the keys' times in seconds;
  finished when `age / time` reaches the last key's time. A `time` not
  above 0 counts as 1.
- `weight` is the shape; `value` is `weight × amplitude`, then
  modulated by `modulation` as *Modulate* does with its `op` and
  `amount`.

**Tracked Envelope** follows its stream: attack, decay and sustain
while the source lives; a release from the level reached when it ends.

| Port | Read |
| --- | --- |
| `amplitude` | At the begin; with `track`, at every evaluation until the source's end, the value at that evaluation kept after it |
| `time` | At the begin: it multiplies `attack` and `decay` |
| `releaseTime` | At the source's end: it multiplies `release`. A final field of the source may feed it |
| `modulation` | At every evaluation, the tail's included |

- While the source lives: from 0 to 1 over `attack × time`
  (`attackEase`); from 1 to `sustain` over `decay × time`
  (`decayEase`); then `sustain`.
- At the source's end the **level reached** `L` is the weight at that
  evaluation, worked out as above, the end of an attack or a decay
  included. Then from `L` to 0 over `release × releaseTime`
  (`releaseEase`), counted from the source's end; then 0. It is
  **finished** when that time has passed: at once when it is no time.
- `weight` and `value` as *Envelope*'s.

## 8. Keys and eases

### 8.1 Keys

A curve of keys is one to sixteen keys, each
`{ "t": time, "v": value, "in": slope, "out": slope, "to": "smooth" }`,
in rising `t` (two keys may share a `t`). `in` and `out` are 0 and `to`
is `smooth` when left out. `keys(t)`:

- at or before the first key's `t`: its `v`; at or after the last
  key's `t`: its `v`;
- otherwise between key `i` and key `i + 1`, the first pair with
  `t_i ≤ t < t_{i+1}`, with `h = t_{i+1} − t_i` and
  `u = (t − t_i) / h`, by the `to` of key `i`:
  - `linear`: `v_i + u (v_{i+1} − v_i)`;
  - `step`: `v_i`;
  - `smooth`: `(2u³ − 3u² + 1) v_i + (u³ − 2u² + u) h out_i
    + (−2u³ + 3u²) v_{i+1} + (u³ − u²) h in_{i+1}`, the cubic of
    Hermite that Unity's animation curves use.

### 8.2 Eases

`ease(u)` for `u` in 0..1 (clamped to it):

| Name | Gives |
| --- | --- |
| `linear` | `u` |
| `inQuad`, `outQuad` | `u²`; `1 − (1 − u)²` |
| `inOutQuad` | `2u²` below a half; `1 − (2 − 2u)² / 2` from it |
| `inCubic`, `outCubic` | `u³`; `1 − (1 − u)³` |
| `inOutCubic` | `4u³` below a half; `1 − (2 − 2u)³ / 2` from it |

## 9. Mappings of the earlier form

A route may still hold a `mapping` of assignments (Channels.md §5)
instead of a `graph`. A reader turns it into a graph against the
schemas it is checked with, value for value:

| Assignment | Becomes |
| --- | --- |
| `copy`, and the copy by name of a field with no assignment | A wire; through *Split*, *Combine*, *To Float* or *To Id* where the widths or types ask |
| `constant` | A value in the Destination's `inputs`, or in a *Combine*'s for a component |
| `remap`, `curve` | *Remap*, *Curve* (`points` become keys joined `linear`) |
| `modulation` | The base's *Remap* or *Curve*; for each modulator its own and a *Modulate*; then a *Clamp* to the base's `out` range, sorted, unless `clamp` is false |
| `step` | *Quantise*, before the clamp |
| `when: begin` | *Latch*, just before the Destination |
| A source component (`position.x`), or the first component of a wide field read by a remap, curve or modulation | *Split* |
| A destination component (`tint.r`) | *Combine*, its other components at their type's default |
| `age` | *Stream*'s `age` |

- An assignment that cannot be turned is an error of the route with the
  code and words Channels.md §7 gives it (`unknown-kind`,
  `incompatible`, `invalid`), and its field is not written.
- A route of the earlier form has `tick` 0: it is worked out when
  records come, as it was.
- A hub session is written in the later form (Channels.md §7).

## 10. Fixtures

`Fixtures/graph/<name>.json`, each written by hand from this document,
before either engine read it:

```json
{ "about": "what it holds",
  "from": { "name": "...", "fields": [ ] }, "to": { "name": "...", "fields": [ ] },
  "graph": { "nodes": [ ], "wires": [ ] },
  "route": { "tick": 100, "tail": 10, "streams": 64, "whenFull": "refuse" },
  "in": [ { "record": "begin", "stream": 1, "time": 0, "fields": { "impulse": [1] } },
          { "record": "tick", "time": 10000 },
          { "record": "end", "stream": 1, "time": 20000, "reason": 1, "fields": { } } ],
  "out": [ ],
  "errors": [ { "node": "n2", "port": "value", "code": "type-mismatch" } ],
  "warnings": [ { "node": "n3", "code": "no-range" } ],
  "ports": [ { "time": 10000, "stream": 1, "port": "n2.weight", "value": [0.2] } ] }
```

- Times are microseconds. A `tick` record is an evaluation of every
  stream in flight at its time, as the route's tick would make it; a
  fixture gives its ticks so that both engines tick at the same times.
- `out` lists every record that must come out, in order, with exactly
  the fields it carries, as the mapping fixtures of Channels.md §9 do.
  Destination streams are numbered from 1 in the order they begin.
- `errors` lists every error, by node, port where it has one, and code.
  `warnings` lists every warning in the same way; a fixture without it
  must have none.
- `ports` gives the value expected at an output port of a stream right
  after the record at that time; `stream` is the source stream's number.
- `counters`, where given, are the route's counts at the end: `begun`,
  `ended`, `stolen`, `tailCut`, `refused`, `notAdmitted`.
- Values are compared within 10⁻⁵, or within `"tolerance"` where the
  fixture gives one.
- A fixture with `"mapping"` in place of `"graph"` is a mapping of the
  earlier form, turned as §9 says.

The fixtures of `Fixtures/mapping` of Phase 3 are run through §9
unchanged.
