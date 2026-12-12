# Control Signals - Manual

How to drive scene objects from audio analysis, Timeline curves and code
with Control Signals. This manual is for Unity users authoring scenes; for
internals and extension, see [Design](Design.md).

## Contents

1. [What it does](#1-what-it-does)
2. [Quick start](#2-quick-start)
3. [Signal graphs](#3-signal-graphs)
4. [Node reference](#4-node-reference)
5. [Sources](#5-sources)
6. [Control Signal Target](#6-control-signal-target)
7. [Slots](#7-slots)
8. [Playback, scrubbing and time](#8-playback-scrubbing-and-time)
9. [Using Control Signals from code](#9-using-control-signals-from-code)
10. [Demo scenes](#10-demo-scenes)
11. [Troubleshooting](#11-troubleshooting)
12. [Limits](#12-limits)

---

## 1. What it does

```mermaid
flowchart LR
    S1[Audio analysis<br/>XAS track] --> T
    S2[Timeline curves<br/>Control Curve track] --> T
    S3[Inspector / code<br/>Control Inputs] --> T
    T[Control Signal Target<br/>runs a Signal Graph] --> R1[Transform]
    T --> R2[Material colour]
    T --> R3[Procedural mesh]
```

- **Sources** provide named signals, such as `xas.rms` or `cube.a`.
- A **signal graph** (`.controlgraph`) processes them: remapping, smoothing,
  envelopes, vectors, colours, rotations and events.
- A **Control Signal Target** component runs the graph and sends each named
  output through a **route** to a **slot** on a component, such as
  `transform.position` or `material.color`.

Every signal has a **kind**:

- **Continuous:** a value at every moment, for example a loudness or a
  position.
- **Event:** something that happens at an instant, for example an audio
  peak or a clock tick. It carries a payload value.

Every signal also has a **type**: Float, Vector2, Vector3, Quaternion
(rotation) or Color. Wires only connect matching kinds and types; use
conversion nodes to change them.

## 2. Quick start

This example makes a cube grow with the loudness of an audio analysis.

1. **Create a graph.** *Assets > Create > Sonosthesia > Control Signal
   Graph*, name it `Loudness`.
2. **Edit the graph.** Double-click it, then add:
   - *XAS > Continuous > RMS*;
   - *Signals > Math > Remap*: connect RMS to `In`, set `In Min` −45,
     `In Max` −15, `Out Min` 0.2, `Out Max` 3 on the unconnected ports;
   - *Signals > Outputs > Output*: set *Name* `cube.height`, connect Remap
     to `Value`.
3. **Save.** The graph compiles when saved. Errors are shown on the nodes
   and in the Console.
4. **Add a target.** Create an empty GameObject, add **Control Signal
   Target**, and assign the graph.
5. **Add a slot.** On a cube, add **Transform Height Control Slot**.
6. **Add a route.** In the target's *Routes*, add an entry: *Output*
   `cube.height`, *Target* the cube, *Slot* `height`.
7. **Add a Timeline.** Create a Timeline on a GameObject with a **Playable
   Director**. Add an **XAS Track**, bind it to the target, and add a clip
   that uses your XAS analysis asset (see §5.1).
8. **Play or scrub.** The cube follows the audio in Play Mode and while
   scrubbing in Edit Mode.

The demo builders in §10 generate complete scenes like this one.

## 3. Signal graphs

### 3.1 Inputs and outputs

- **Input** (*Signals > Sources > Input*): set *Name*, *Kind*, *Type* and
  *Combine*.
  - The name must match what a source provides, such as `cube.a` or
    `xas.rms`.
  - *Combine* decides what happens when several sources provide the same
    name (§6.2).
  - Several Input nodes with the same name are the same input; they must
    agree on kind, type and combine.
  - *Lanes* (empty by default) makes one Input node stand for several
    inputs on one wire: *Name* `band.{i}` with *Lanes* `0..7` reads
    `band.0` to `band.7` (§3.7).
- **XAS** nodes (*XAS > Continuous*, *XAS > Peaks*) are ready-made inputs
  with the right names and types, for XAS version 1 files.
- **XAS 2** nodes (*XAS 2*) read XAS version 2 files (§5.2). A node can
  have several outputs; each output you connect becomes an input, and an
  unconnected output costs nothing. Two nodes with the same settings share
  one input.
- **Output** (*Signals > Outputs > Output*): set *Name*, *Kind* and *Type*.
  Routes refer to outputs by name. Output names must be unique. With `{i}`
  in *Name*, the node makes one output per lane of its wire (§3.7).
- **Graph variables** (the Blackboard) also work as continuous inputs, named
  after the variable.

### 3.2 Types and counts

Most math nodes have a **Type** option (Float, Vector2, Vector3,
Quaternion, Color). Changing it changes the port types. Nodes with a
variable number of ports (*Switch N*, *Select N*, *Merge*, *Dispatch*) have
a **Count** option from 1 to 16.

### 3.3 Unconnected ports

An unconnected continuous input uses the value typed into the port; it
costs nothing at runtime. Event inputs such as `Trigger` must be connected
when they are required (the node shows an error otherwise).

### 3.4 Graph settings

Add *Signals > Graph Settings* to change **Event Capacity**: the maximum
number of events one port can hold per frame (default 8, maximum 32). If
more events arrive, the earliest are kept and the rest are counted as
dropped (§6.3).

### 3.5 Errors

The graph is checked while you edit and again on import. Common errors:

| Message | Fix |
| --- | --- |
| *expects Continuous float but is connected to Continuous Vector3* | insert a conversion (Split, Length, ...) or change the node Type |
| *Output 'x' is not connected* | connect it or delete it |
| *Output name 'x' is used more than once* | rename one |
| *Input 'x' is declared with ...* | make all Input nodes named `x` agree |
| *... cycle* | graphs cannot loop; use *Delay* outside the graph or restructure |
| *Custom curve mode needs a Pulse Envelope Shape* | assign a shape asset on the Envelope node |
| *The graph contains a node whose type no longer exists* | the graph was made with an older version; delete the broken node or recreate the graph |
| *Decay '300 msec' is not a duration* | write seconds (`0.25`, `250 ms`) or a musical length (`1/2 beat`, `4 bars`) |
| *'Next Value' needs the Value option* | on an XAS 2 node, name the attribute to read (`velocity`, `cluster`) |

An **XAS Reference** node adds warnings (not errors): *the reference file
'song' cannot answer 'Until': ...* means the file you named lacks a signal,
label, attribute or musical unit that an XAS 2 node asks for.

A graph with errors produces no compiled graph. Fix the errors and save
again; targets pick up the new graph automatically.

### 3.6 Help on the nodes

Every node explains itself in the graph window. Hover:

- **the header** of a node for what the node does and when to use it;
- **an option's label** for what the option means, with each choice of a
  dropdown explained;
- **a port's name** for what the port carries, followed by its kind and
  type, such as *Input: float events. Must be connected.* or *Output:
  continuous Color.*

If a node is too narrow for its title, the title is cut short and hovering
the title text shows the full title; hover the rest of the header for the
description.

Nodes with a text field that names a signal (Input, Output and the XAS 2
nodes) are twice as wide as the others, so that names such as
`structure.sections` can be read in full.

### 3.7 Lanes: one wire, many signals

A wire can carry several signals of the same kind and type, called
**lanes**: the 24 bands of a spectrum, the loudness of every stem, a
punch per drum class. Each lane has a **key** (`0`, `1`, ... or `kick`,
`snare`, ...). Every node after the wire runs once per lane, and an
Output with `{i}` in its name publishes one output per lane. A chain
written once replaces 24 hand-made copies of it.

**Lane sets.** Wherever lanes are named, the text is a *lane set*:

| Form | Text | Keys |
| --- | --- | --- |
| Range | `0..23` | 0 to 23, both included |
| Range with a step | `0..22:2` | every second number |
| List | `kick, snare, hat` | the items |

At most 64 lanes; a key cannot appear twice; lanes do not nest.

**Where lanes come from.**

| Node | How |
| --- | --- |
| Input | *Name* `band.{i}`, *Lanes* `0..7` |
| Any XAS 2 node | *Lanes*, with `{i}` in a text option: *Signal* `{i}.loudness`, *Lanes* `bass, drums, melody` (§4, *XAS 2*) |
| XAS Elements | *Outputs* Lanes: one wire of *Count* elements, up to 64 |
| Lanes | several single wires, one per port, for signals whose names follow no pattern |
| Lane Numbers, Lane Switch, Lane Dispatch | a number, a switched value or events per lane (§4, *Lanes*) |

**What runs per lane.** A node runs as many lanes as the widest wire
into it. A wire with one lane is shared by every lane: a Remap of 24
bands can take one *Out Max* typed into the port or one shared signal.
A wire with another count is an error. The keys come from the first
connected input, in port order, that has the most lanes. Each lane is a
full copy of the node, so nodes with memory (Smooth, Envelope, ...) keep
one state per lane, and a node with a *Seed* gets *Seed* + lane
position, so random lanes do not move together.

**Names.** `{i}` in an Output's *Name* is replaced by each lane's key:
`spectrum.{i}.height` gives `spectrum.0.height` to `spectrum.23.height`.
`{i:00}` formats a numeric key (`band.05`). An Output with its own
*Lanes* names its outputs from that list instead; fed one lane, it
publishes that lane under every name.

**Seeing lanes.** After a save, an output port that carries more than
one lane shows it after its name: `Out ×24`. Lanes cost what the copies
would cost: the compiler expands them when the graph is imported, and
the operation limit (§12) counts the expanded graph.

**Back to one wire.** *Lane* picks one lane, *Split Lanes* gives each
lane a port, *Reduce Lanes* combines them (sum, mean, minimum or
maximum), *Lane Select* picks one by a signal, and *Lane Merge* puts the
events of every lane on one wire.

| Message | Fix |
| --- | --- |
| *Remap: input 'Out Max' carries 12 lanes, but the node runs 24 (from 'In')* | give both wires the same lanes, or feed one lane |
| *Output 'height' receives 24 lanes. Put {i} in its name, or reduce the lanes to one.* | name it `height.{i}`, or add Reduce Lanes |
| *Output 'x' has {i} in its name, but its wire carries one lane with no key* | feed it lanes, or give the Output a *Lanes* list |
| *Lanes '0..': write a range (0..23) or a list (kick, snare, hat)* | fix the lane set |

Route groups (§6.4) send every lane of an output to the objects of a
row in one entry.

## 4. Node reference

Defaults are shown in brackets. *Arithmetic types* means Float, Vector2,
Vector3 and Color.

### Math (*Signals > Math*)

| Node | Ports | Notes |
| --- | --- | --- |
| Add, Subtract, Multiply, Minimum, Maximum | A, B → Out | component-wise, arithmetic types |
| Divide | A, B → Out | *Fallback* when dividing by zero |
| Scale | In, Scale (float) → Out | multiply any arithmetic type by a float |
| Clamp | In, Min, Max → Out | |
| Remap | In, In Min, In Max, Out Min, Out Max → Out | linear, not clamped |
| Lerp | A, B, T → Out | also blends rotations |
| Select | A, B, Selector → Out | B when Selector ≥ *Threshold* |
| Split / Compose | vector or colour ↔ floats | |

### Routing (*Signals > Routing*)

| Node | Notes |
| --- | --- |
| Switch N | sends In to output `Out <Index>`; other outputs hold (or reset, per *Rest*) |
| Select N | picks input `In <Index>` |

### Filters (*Signals > Filters*)

| Node | Notes |
| --- | --- |
| Smooth | eases toward the input; *Time* (0.1 s) |
| Attack Release | separate rise and fall times |
| Slew | maximum change per second |
| Delay | output from *Delay* seconds ago; history size = *Delay × Maximum Rate* |
| Threshold | 0/1 with optional hysteresis |

### Float (*Signals > Float*)

Smoothstep, Invert (1 − x), Abs, Power, Sin, Cos.

| Node | Ports | Notes |
| --- | --- | --- |
| Fract | In → Out | the part after the decimal point, 0 to 1: the phase within a beat or bar |
| Floor | In → Out | the whole number at or below: a bar number from a bar position |
| Modulo | In, Divisor [1] → Out | the remainder, from 0 up to Divisor even when In is negative; 0 when Divisor is 0 |
| Quantise | In, Step [1] → Out | snaps to a multiple of Step; *Mode* Floor (default), Round or Ceiling. A Step of 0 or less passes In through |

### Shaping (*Signals > Shaping*)

These nodes have no memory: the output depends on the inputs of this frame
alone, so it is the same when playing, scrubbing or after a seek. They turn
the timing outputs of the XAS 2 nodes (§5.2) into shapes, and work with any
other source.

| Node | Ports | Notes |
| --- | --- | --- |
| Ease | In → Out | In clamped to 0..1 through a curve; *Curve* Linear, Ease In, Ease Out, Ease In Out [default] or Exponential; *Direction* Rise (0 → 1) or Fall (1 → 0). The same curves as the audio pipeline's responses |
| Curve | In, In Min [0], In Max [1] → Out | reads a *Shape* (a Pulse Envelope Shape asset, sampled when the graph is saved) between In Min and In Max |
| Ramp To | Until, Length [1] → Out | 0 rising to 1 as Until falls from Length to 0: anticipation. *Curve* |
| Ramp From | Since, Length [1] → Out | 1 falling to 0 as Since grows from 0 to Length: a decay. *Curve* |
| Pulse Shape | Since, Until, Attack [0.04], Hold [0], Decay [0.2], Previous Strength [1], Next Strength [1] → Out | a whole envelope from two timings: the attack ends on the next moment, the hold and decay follow the previous one. *Rise* and *Fall* curves. Every time is a port, so a slider or a curve can drive it |
| Phase | Position, Rate [1], Offset [0] → Out | Position × Rate + Offset, wrapped to 0..1: a cycle locked to beats or bars that follows tempo changes. Feed Sin or Curve |

### Vector (*Signals > Vector*)

| Node | Notes |
| --- | --- |
| Polar | Angle, Radius → Vector2 (*Degrees* on by default) |
| Cylindrical | Angle, Radius, Height → Vector3 |
| Spherical | Azimuth, Elevation, Radius → Vector3 |
| Direction With Length, Normalize, Length, Dot, Cross | |
| Oscillator | Frequency, Amplitude, Excitation, Phase → periodic motion |
| Brownian | Amplitude, Frequency, Excitation → smooth noise; *Seed*, *Octaves* |

### Rotation (*Signals > Rotation*)

From Euler, To Euler, Axis Angle, Look Rotation, Rotation Multiply, Inverse,
Slerp, Rotate Vector.

### Colour (*Signals > Color*)

| Node | Notes |
| --- | --- |
| From HSV / To HSV | hue 0..1 |
| Gradient | *Start* → *End* over Time, with a *Wrap* mode |
| Palette | four colours; Time 0..1 moves across them and repeats |
| Tint, Multiply Scalar | |

### Constants (*Signals > Constants*)

Float, Vector2, Vector3, Rotation (Euler), Color.

### Conversion: continuous ↔ event (*Signals > Conversion*)

| Node | From → to | Notes |
| --- | --- | --- |
| Threshold Crossing | continuous → event | *Edge* Rising, Falling or Both; *Hysteresis*; payload = value or *Fixed Value*; fires on the frame the crossing is seen |
| Peak Pick | continuous → event | local maxima above *Threshold*, at least *Minimum Interval* apart |
| Change | continuous → event | fires when the value changes by more than *Tolerance* |
| Clock | → event | ticks every *Interval* seconds of playback time; the payload is the tick number |
| Grid Trigger | continuous → event | fires each time Position passes a multiple of Division (plus Offset): sixteenths from a beat position with Division 0.25. The payload is the step number, and each event sits at its exact place within the frame. Nothing fires on a seek, backwards, or when a frame crosses more than *Maximum Per Frame* [8] steps (a jump). Output `Step` |
| Envelope | event → continuous | one shape per event: ADSR or a custom curve (*Shape*: a Pulse Envelope Shape asset, from *Assets > Create > Sonosthesia > Control Signals > Pulse Envelope Shape*; *Duration*); *Overlap* Max or Add; *Scale* by payload; *Voices* |
| Decay | event → continuous | jumps to the payload, then decays (*Rate*, Linear or Exponential) |
| Counter | event → continuous | counts events, wrapping at *Modulo* (0 = never) |
| Toggle | event → continuous | flips 0 ↔ 1 |
| Gate | event → continuous | 1 for *Duration* after each event |
| Rate | event → continuous | events per second over *Window* |
| Sample And Hold | continuous + event → continuous | captures Value at each Trigger |
| Hold Payload | event → continuous | keeps the last payload |

### Events (*Signals > Events*)

| Node | Notes |
| --- | --- |
| Merge | combines N event streams in time order |
| Filter | keeps float events with payload between *Minimum* and *Maximum* |
| Every Nth | keeps one event in *N* |
| Probability | keeps each event with *Probability* (repeatable per *Seed*) |
| Delay Events | re-emits events *Delay* seconds later |
| Map Payload | payload × Gain + Offset |
| Dispatch | spreads events over N outputs: round robin, random, or by payload |
| Event Gate | passes the events of `In` while `Gate` is at or above *Threshold* [0.5]: hits in the peak sections only. The gate is read once per frame. Any value type |

### Lanes (*Signals > Lanes*)

Nodes for wires with several lanes (§3.7). Wiring nodes add nothing to
the compiled graph.

| Node | Options | Notes |
| --- | --- | --- |
| Lanes | *Kind*, *Type*, *Count* [4] (1 to 16), *Keys* (empty: 0 to Count − 1) | `In 0` .. `In N−1` → one wire of lanes. Wiring only |
| Split Lanes | *Kind*, *Type*, *Count* [4] | one wire of exactly Count lanes → `Out 0` .. `Out N−1`. Wiring only |
| Lane | *Kind*, *Type*, *Index* [0] | the lane at *Index*. Wiring only |
| Lane Numbers | *Lanes* [`0..7`], *Value* Key, Index [default] or Fraction | a float per lane: the key as a number, the position from 0, or the position from 0 to 1. Into a port, each lane's number is that port's value and no operation is added |
| Reduce Lanes | *Type*, *Mode* Sum [default], Mean, Min or Max | every lane into one value |
| Lane Switch | *Type*, *Lanes* [`0..3`], *Rest* | Switch N with its outputs on one wire: `In` goes to the lane at `Index`, the others rest. Memory |
| Lane Select | *Type* | Select N with its inputs on one wire: the lane at `Index` |
| Lane Merge | *Type* | the events of every lane, in time order, on one wire |
| Lane Dispatch | *Type*, *Lanes* [`0..3`], the options of Dispatch | each event goes to one lane |

The last four are limited to 16 lanes, as the N-port nodes are.

### XAS (*XAS > Continuous*, *XAS > Peaks*)

| Node | Signal | Kind |
| --- | --- | --- |
| RMS, Lows, Mids, Highs, Centroid | `xas.rms` ... `xas.centroid` | continuous (dB for levels) |
| Main / Lows / Mids / Highs Peak | `xas.peak.<band>` | event, payload = strength × clip gain |
| ... Peak Magnitude | `xas.peak.<band>.magnitude` | event, payload = magnitude |
| ... Peak Active | `xas.peak.<band>.active` | continuous, strength of peaks in progress |

These nodes read XAS version 1 files through the XAS track (§5.1).

### XAS 2 (*XAS 2*)

These nodes read XAS version 2 files through the XAS 2 track (§5.2). What
a file holds differs per file: its Inspector lists the signals, and each
row has a **Copy** button for the name.

| Node | Options | Outputs |
| --- | --- | --- |
| XAS Value | *Signal* [`mix.loudness`]; *Mode* Raw, Normalised (0..1 over the signal's range) or Circle (a wrapping signal as a point on the unit circle, Vector2); *Element* for signals with several values per frame; *Offset* (`2 bars` reads ahead, `-0.5 s` behind); *Type* Float, Vector2, Vector3 or Color; *Combine* (use Last for positions) | `Value` |
| XAS Window | *Signal*; *Width* [`400 ms`]; *Alignment* Centred [default], Trailing or Leading; *Shape* Box, Triangular or Gaussian; *Statistic* Mean, Maximum, Minimum or Slope; *Offset*; *Element*; *Normalised* | `Value`: the signal smoothed over the window. Centred smoothing has no lag, because the file knows what comes next |
| XAS Elements | *Signal* [`harmony.chroma`]; *First* [0]; *Count* [12] (1 to 16); *Group* [1]; *Mode* Raw or Normalised; *Offset*; *Combine* | `Out 0` to `Out <Count − 1>`: output `k` reads element `First + k × Group`, or with *Group* above 1 the mean of *Group* elements from there. *Count* 8, *Group* 3 gives 24 bands as 8. *Outputs* Ports [default] or Lanes: with Lanes the node has one output, `Out`, carrying *Count* lanes (up to 64) keyed 0 to Count − 1, so one node gives all 24 bands |
| XAS Events | *Stream* [`drums.hits`] and filter; *Value* (an attribute, for the value outputs and the Trigger payload); *Label Map*; *Unit* for Since and Until; *Lead* for Trigger | `Trigger` (event), `Since` (the previous event), `Until` (the next event), `Previous Value`, `Next Value`, `Count` (events so far), `Active` (the largest value among events sounding now, or 1) |
| XAS Segment | *Stream* [`structure.sections`] and filter; *Value*; *Label Map*; *Unit* for Elapsed and Remaining; *Lead* for Start and End | `Active` (1 inside a segment), `Progress` (0..1 through it), `Elapsed`, `Remaining`, `Value` (held for the segment), `Next Value`, `Previous Value` (the last segment that started at or before the playhead, held until the next one starts: inside a segment it is the current one, in a gap the one that just ended), `Index`, `Start` and `End` (events) |
| XAS Glide | *Stream* [`structure.sections`] and filter; *Value* [`intensity`]; *Label Map*; *Length* [`1 beat`]; *Curve* [Ease In Out]; *Placement* Before [default], Centre or After the boundary; *Wrap* [0: none] | `Value`: each record's value, held until the next record starts, gliding from one to the next over *Length* so that the glide ends on the boundary (Before), is centred on it or starts on it (After). Glides are shortened so that two never overlap. With *Wrap* (12 for a chord root, 1 for a hue) the value goes the short way round. `From`, `To` and `Mix` (0 outside a glide) for a category: `From` and `To` into two Select N of colours and `Mix` into Lerp, so that going from section A to C does not pass through the colour of B |
| XAS Envelope | *Stream* and filter; *Attack* [`40 ms`]; *Hold*; *Decay* [`300 ms`]; *Lead* [`attack`: the envelope peaks on the event]; *Rise* and *Fall* curves; *Scale By* (an attribute such as `velocity`), *Scale Low*, *Scale High*; *Combine* Maximum or Sum | `Value`: one envelope per event, exact with overlapping events of different strengths |
| XAS Approach | *Stream* and filter; *Length* [`4 bars`]; *Curve* [Ease In]; *Release* [`1 beat`] | `Value`: 0 rising to 1 over Length before each event, then released |
| XAS Rate | *Stream* [`mix.onsets`] and filter; *Width* [`1 s`]; *Alignment* | `Value`: events per second |
| XAS Musical Time | | `Pulse Position`, `Beat Position`, `Bar Position`, `Phrase Position`, `Section Position` (each counts up through the track), `Pulse Tempo`, `Beat Tempo` |
| XAS Metadata | *Key* [`metre.tempo`]: a number in the file's metadata, by path | `Value`, constant for the clip |
| XAS Reference | *Analysis*: a `.xas` file | none. The graph is checked against this file when saved; what the file cannot answer is a warning. Other files can still be played |

Every XAS 2 node also has *Source* [`xas`]: the namespace of the track that
answers it (§5.2).

**Lanes.** Every XAS 2 node also has *Lanes*, empty by default. With a
lane set, `{i}` in any of its text options is replaced by each key, and
every connected output carries one lane per key (§3.7). Number options
take no `{i}`. A lane set with no `{i}` anywhere, or `{i}` with *Lanes*
empty, is an error on the node.

| Wanted | Node | Options |
| --- | --- | --- |
| The loudness of every stem | XAS Window | *Signal* `{i}.loudness`, *Lanes* `bass, drums, instruments, melody` |
| A punch per drum class | XAS Envelope | *Stream* `drums.hits`, *Label* `{i}`, *Lanes* `kick, snare, hat` |
| A punch per accent level | XAS Envelope | *Stream* `director.accents`, *Minimums* `level={i}`, *Lanes* `1..5` |
| Onsets per band | XAS Envelope | *Stream* `mix.onsets`, *Channel* `{i}`, *Lanes* `full, low, mid, high` |
| Unrelated signals | XAS Value | *Signal* `{i}`, *Lanes* `harmony.majorness, harmony.tension` |

Each lane is an ordinary request: the clip's *Requests* list, the
reference-file warnings (which name the key) and *Save Selection* see
every lane.

**Durations** are text: seconds (`0.25`, `250 ms`, `2 s`) or musical
lengths (`1/2 beat`, `4 bars`, `1 phrase`). A musical length follows the
tempo and metre of the file at each moment. Seconds are Timeline seconds:
they keep their length when a clip plays at another speed.

**Filters.** Event nodes take *Channel* and *Label* (names separated by
commas, empty for all) and *Minimums* (`velocity=0.5, weight=0.2`: only
events at or above these values).

**Values.** *Value* names an attribute of the stream, such as `velocity`
for hits or `cluster` for sections; `@label` and `@channel` give the
event's label or channel number. A label number belongs to one file. For a
value that means the same in every file, use an attribute: sections carry
`cluster` and `intensity`, chords carry `root`, `major` and `fifths`.

**Label Map.** Streams such as `structure.roles`, `beat.feel` and
`drums.patterns` carry no attribute that means the same in every file, and
their label tables differ per file. With *Value* `@label`, a *Label Map*
gives each label a number of your choosing: `intro=0, main=1, peak=2,
*=-1`. A label that is not in the map gives the `*` number (−1 if left
out); a label in the map that a file does not have is ignored, so one map
can serve many files. The map applies to the value outputs, Active and the
Trigger payload. A map with another *Value* is an error on the node.

**With no previous or next event**, Since and Until give the length of the
track, so values stay finite, and value outputs give 0. Outside any
segment, Active and Progress are 0 and Index is −1.

**Combine.** Values and responses default to Blend, so overlapping clips
crossfade. Positions, timings and segment state default to Last: a mixture
of two songs' bar positions means nothing.

#### Which response to use

| Need | Use |
| --- | --- |
| A fixed shape that is exact with overlapping events of different strengths | XAS Envelope, XAS Approach, XAS Rate or XAS Window |
| A time driven by another signal (an attack from a curve, a length from a slider) | `Since` and `Until` into Pulse Shape, Ramp To or Ramp From |
| A custom shape | `Since`, `Until` or `Progress` into Curve |
| Sustain while a note or section lasts | `Active` into Attack Release |
| Existing nodes with memory (Envelope, Decay, Counter) that should anticipate | `Trigger` with a *Lead* |
| A response the audio pipeline already baked into the file | XAS Value on the `baked.*` signal |

The shaping nodes see the previous and the next event only. That is exact
when envelopes of events further apart cannot overlap, or when all
strengths are equal. Otherwise use XAS Envelope.

## 5. Sources

### 5.1 XAS track (audio analysis, XAS version 1)

1. Put the `.xas` file under `Assets/StreamingAssets/`.
2. Create an **XAS Analysis Asset**. Select the `.xas` file and use
   *Assets > Create > Sonosthesia > XAS Analysis Asset From File*, or use
   *Assets > Create > Sonosthesia > XAS Analysis Asset* and drag the file
   onto its *XAS File* field. The path is stored relative to
   `StreamingAssets`, and you can type a path to a file outside the
   project.
3. In a Timeline, add an **XAS Track** and bind it to the Control Signal
   Target.
4. Add a clip and assign the analysis asset. Clip settings:
   - *Gain* multiplies values and peak strengths; the Timeline blend weight
     only crossfades.
   - *Source Trim* skips into the analysis.
   - *Playback Speed* changes the rate.
   - *Include Events* turns peaks on or off.

**The analysis asset Inspector** reads the file for you:

- *Duration* comes from the file and is read-only. The status line says
  whether the file was found, and **Rescan** reads it again. The asset
  rescans by itself when the file's size or date changes.
- *Summary* lists the file details (format, sample rate, hop, frame count,
  timeline origin, size). It also gives the min, mean and max of each
  continuous stream (`rms`, `lows`, `mids`, `highs` in dB, `centroid`),
  and per peak channel the count, peaks per second, strength range, largest
  magnitude, first and last peak, and longest duration.
- *Timeline Preview* sets what XAS clips draw on the Timeline:

  | Setting | Values |
  | --- | --- |
  | *Mode* | `Off`, `Rms`, `Peaks`, `RmsAndPeaks` (default), `Bands` (lows, mids and highs in three lanes) |
  | *Peak Channels* | any of main (default), lows, mids, highs |
  | *Minimum Peak Strength* | hides weaker peak markers (0-1) |

  A strip under the settings shows the whole file as it will be drawn. Use
  `Off` for long files when you don't need the preview: nothing is loaded
  or drawn.

On the Timeline, each XAS clip draws its RMS (or bands) as a filled curve,
and each peak as a tick whose height follows its strength. Dense passages
show the strongest peak per pixel. The drawing follows the clip's trim and
speed. Values are scaled to the file's own range and ignore the clip's
gain. Peaks are dimmed when *Include Events* is off. Hover a clip for a
summary; a missing or unreadable file shows as a clip error.

Peaks fire once when playback passes their start, including at the start
of a clip and right after a seek or loop. They never fire while playing
backwards.

### 5.2 XAS 2 track (XAS version 2 files)

XAS version 2 files hold a different set of signals per file: stems,
musical time, drum hits, notes, sections, chords and more. A graph asks
for what it needs with the XAS 2 nodes (§4), and the track answers from
whichever file is playing.

1. **Import the file.** Put the `.xas` file anywhere under `Assets/`
   except `StreamingAssets`. It imports as an analysis asset, and reimports
   when the file changes. A broken file shows its error on the asset. A
   version 1 file imports with a note that points to the XAS track (§5.1);
   files under `StreamingAssets` are left alone.
2. **Look at what it holds.** The asset's Inspector shows:
   - the duration, sample rate, tool, profile, licence mode, stems and
     source file;
   - *Signals*: every continuous signal and event stream, with its unit,
     range, rate, labels and attributes in the tooltip. Type in the search
     field to filter (every word must match), and press **Copy** to copy a
     name for a node's *Signal* or *Stream* option;
   - *Metadata and analysers*: tempo, key and metre summaries by the path
     an XAS Metadata node takes (`metre.tempo`);
   - *Baked responses*: responses the audio pipeline computed, each with
     its recipe. Play one with XAS Value.
3. **Add the track.** In a Timeline, add an **Xas 2 Track** and bind it to
   the Control Signal Target. Add a clip and assign the analysis.
4. **Build the graph** with XAS 2 nodes. Add an **XAS Reference** node
   naming the file, so that a misspelt signal is a warning when you save.

Clip settings are Timeline's own: *Clip In* skips into the file, *Speed
Multiplier* changes the rate, and overlapping clips crossfade. There is no
gain; scale in the graph.

**The clip Inspector** lists the *Requests* of the bound target's graph
against the clip's file: ✓ answered, ✗ not answered with the reason
(*the file has no continuous signal 'vocals.loudness'*, *'drums.hits' has
no label 'clap'*, a musical unit the file lacks). An unanswered request
leaves its input unavailable while that clip plays; the same line appears
in the target's *Problems*. The list needs the Timeline window to show the
Timeline that holds the clip.

**Shipping a subset.** A full analysis holds about fifty streams and is
0.6 to 8 MB for a track; a scene reads a handful. Ship a *subset*, a
second `.xas` file with only the signals the graphs ask for:

1. **Write the selection.** Open the scenes whose directors play the
   Timelines, select the Timeline assets in the Project window and run
   *Assets > Sonosthesia > Write XAS Selection...*. It reads every XAS 2
   track of those Timelines and the graph of each target bound to it, and
   writes a `.xsel.json` with the signal of every request and the position
   signal of every musical unit a request uses (`beat.position` for
   `unit=beat`). A track that no director in the open scenes binds, or a
   target without a graph, is named in the Console and skipped; the file
   is still written. The selection names no track, so one file serves
   every song of a project.
2. **Make the subset** with the audio pipeline:
   `sonosthesia-audio subset Track.xas --selection piece.xsel.json`, or
   with the export panel of a viewer. Musical time (bars, beats, pulses,
   tempos, positions) is kept by default. Hand-made additions belong in a
   second file or `--keep` beside `--selection`: writing the selection
   again replaces the file.
3. **Replace the file.** Keep the full analysis with the audio work,
   outside `Assets/`, and copy the subset into the project under the name
   the clips use. The asset reimports; clips keep their reference.

The analysis Inspector of a subset has a *Subset* line (`17 of 60 signals
of Track.xas`) and a *Selection of the subset* foldout with the patterns
it was made with. A request for a signal the subset left out reads
*'mix.peak' is not in this subset*, in the clip Inspector and in the
target's *Problems*. The clip Inspector then offers **Write
selection...** for the Timeline on view; make the subset again from the
full analysis.

**On the Timeline**, a clip draws its sections as blocks coloured by
repetition letter (A, B, A ...), bar lines when zoomed in far enough, and
the loudness curve. *Timeline Preview > Mode* on the file's Inspector
selects `SectionsAndLoudness` (default), `Sections`, `Loudness` or `None`.

**Looking ahead.** The file knows the whole track, so a response can start
before its event: an XAS Envelope peaks on the hit, an XAS Approach builds
into a drop, `Until` counts down to the next event. These values depend on
the playhead position alone. They are the same when playing, scrubbing in
either direction and after a seek, in Play Mode and in Edit Mode.

**Events.** `Trigger`, `Start` and `End` fire when playback passes the
event, as XAS version 1 peaks do: once, also at the start of a clip and
right after a seek onto the event, never backwards. With a *Lead* they
fire that long before the event, so a node with memory (Envelope with a
50 ms attack, fed a 50 ms lead) peaks on the hit.

**Clips and several files.**

- A clip's requests see only the part of the file the clip plays. A ramp
  never leads to an event the clip will not reach.
- A request does not see into the next clip on the track. Near the end of
  one song, `Until` gives the length of the track, not the first event of
  the next song.
- The track's *Signal Namespace* [`xas`] is the *Source* its nodes name.
  Give two tracks different namespaces to play two files into one graph,
  for example a song and a separately analysed vocal take.

**Text.** Section names, chords, the key and other names in the file are
shown by text components that follow the track, not by the graph (§5.6).

### 5.3 Control Curve track (authored curves)

A **Control Curve Track** holds clips of named curves, such as `cube.a` or
`light.colour`. Clips that overlap blend their channels.

1. Add a **Control Curve Track** to the Timeline and bind it to the target.
2. Add a **Control Curve Clip** and select it. In its Inspector:
   - **Add Channel** adds a Float channel with a free name, or **Add From
     Graph ▾** adds the bound graph's inputs that the clip lacks (or all of
     them at once).
   - Each channel row has an *enabled* toggle, a *name* (the ▾ menu
     suggests graph inputs and names used on the track), and a *type*.
     Changing the type asks first, because it replaces the curves.
   - Each component has a **curve field** labelled with its slot, for
     example `X (Slot 03)`. Click it to edit the curve. A component without
     a curve shows its rest value and an **Add Curve** button.
   - ↑ / ↓ reorder channels, **Duplicate** copies a channel with its curves,
     and **Remove** deletes it and its curves.
   - Warnings show a name with no graph input, a type that differs from the
     graph input, and a name used with another type elsewhere on the track.
3. In the graph, add Input nodes with the channel names and matching types,
   or start from the graph and use **Add From Graph**.

Slots are assigned for you: each clip has 64; a Float uses one, a Vector3
three, a Color four, and a rotation three (Euler degrees). Every operation
can be undone. A new channel starts with a flat curve at its rest value, so
it plays at once.

**Timeline's Curves view** can also edit the curves, with keys and
tangents. It lists properties by slot (`Slot 00` … `Slot 63`), not by
channel name, and shows all 64 slots. The clip Inspector and the clip
tooltip (`cube.a → Slot 00`) tell you which slot is which.

**The track Inspector** (select the track) lists every channel used by its
clips, with its type (or *mixed types*), how many clips have it, and
whether the bound graph has a matching input. From there you can:

- rename a channel in every clip at once (channels match by name across
  clips, so renaming one clip alone splits the signal);
- **Add To All** clips that lack it, or **Remove** it from every clip;
- **Add Channel To All Clips** or **Add From Graph ▾** for the whole track.

Tips:

- **Keep names consistent across clips.** The same channel name in several
  clips is one signal; it blends across overlaps. A clip that does not have
  a channel leaves it to the other clips.
- **Renaming keeps curves.** Rename the graph Input to match.
- **Muting releases the inputs.** Muting the track makes its inputs
  unavailable: they fall back to defaults or to other sources.
- **Scripts can author curves.** The Inspector's operations are public in
  `ControlCurveClipUtility` (`AddChannel`, `RemoveChannel`,
  `RenameChannel`, `ChangeChannelType`, `AddChannelToAllClips`, ...), with
  undo. `ControlCurveClipUtility.SetCurve(clip, name, component, curve)`
  writes a curve.

### 5.4 Control Inputs (Inspector and code)

Add **Control Inputs** to any GameObject and assign the target. Each
*entry* has a name, kind, type and value:

- **Continuous entries** keep their value until changed, in Play Mode and
  in Edit Mode. Edit them in the Inspector or from code.
- **Event entries** show a **Trigger** button in the Inspector; the
  entry's value is the payload. From code, call `Trigger`.

### 5.5 Several sources on one input

Any number of sources can provide the same input name; the input's
*Combine* rule merges them (§6.2).

### 5.6 Text from an XAS 2 file

The graph carries numbers; the file also has names: the section's letter,
the chord, the drum pattern, the key, a line of lyrics. Two components
show them on a TextMesh Pro text, outside the graph. Each follows the
XAS 2 track bound to a *Target*, through the track's *Source* namespace
[`xas`], and shows what the leading clip's file says at the playhead (the
clip Last takes when two overlap). They scrub in Edit Mode and need no
graph on the target.

**XAS Label Text** (*Add Component > Sonosthesia > XAS Label Text*) shows
a record of an event stream:

| Field | Meaning |
| --- | --- |
| *Stream* [`structure.sections`] | The event stream. The **▾** button lists the streams of the file playing now; below the field are the stream's labels, channels and tokens |
| *Channel*, *Label*, *Minimums* | The filter, written as on the nodes (§4) |
| *Which* | **Current**: the record the playhead is in (a section; a note still sounding; nothing in a rest). **Latest**: the last record started, ended or not (the hit that just happened). **Next**: the first record after the playhead. **Previous**: the one before Latest |
| *Lead* | Read this much ahead (`0.5 s`, `1 beat`), so that a line appears a little before it is sung |
| *Format* [`{label}`] | The text, with tokens: `{label}`, `{channel}`, `{number}` (from 1 among the records the filter and the clip keep), `{count}`, `{start}` and `{duration}` in seconds, and any attribute of the stream (`{bars}`, `{intensity}`). A number takes a format after a colon: `{bars:0}`, `{duration:0.0}`. `{{` and `}}` are braces |
| *Text* | The TextMesh Pro text; default the one on the GameObject |
| *Empty Text* | Shown with no clip playing, when no record matches (Current in a gap, Next after the last), or when the file cannot answer |

For example `Section {label} · {bars:0} bars` on `structure.sections`;
`{label}` on `harmony.chords`; *Which* Next and `next: {label}`;
`pattern {label}` on `drums.patterns`. A stream of lyric lines
(`vocals.lines`, a segment per line with the text as its label) shows
lyrics line by line.

**XAS Metadata Text** (*Add Component > Sonosthesia > XAS Metadata Text*)
shows a value of the file's metadata: *Key* [`harmony.key`] is a path, as
on the XAS Metadata node (the **▾** button lists the paths of the file
playing now), and *Format* [`{0}`] a .NET composite format (`{0:0} BPM`).
A list is joined with commas.

The text is set only when the record changes, so a component costs
nothing between changes. What the file cannot answer (a stream it lacks,
an unknown token) is shown in the Inspector and listed once in the
target's *Problems*. The Inspector also shows the text shown now.

## 6. Control Signal Target

### 6.1 Fields

| Field | Meaning |
| --- | --- |
| Graph | the compiled `.controlgraph` asset |
| Clock | *Auto* (Timeline when a Timeline drives it, otherwise game time), *Timeline*, *Game*, or *Unscaled* |
| Routes | list of *Output* → *Target* object → *Slot* name, each with *Enabled* |
| Route Groups | one entry per row of objects: every lane of an output to its own object (§6.4) |

The *Target* of a route can be the slot component itself or its GameObject;
the first component on it that provides the slot is used.

### 6.2 Combine rules

| Combine | Several continuous sources give |
| --- | --- |
| Blend (default) | the weighted average. A single source is used as-is, whatever its weight |
| Max | the largest value (weights ignored) |
| Sum | the sum of value × weight |
| Last | the most recently bound source |

Events from all sources are always merged.

### 6.3 Inspector diagnostics

The target Inspector shows, live:

- **Summary:** evaluations, effective clock, frame time and direction,
  last reset reason, source count, resolved routes, dropped events.
- **Problems:** routes whose output or slot is missing, type mismatches,
  and sources providing a name with the wrong type.
- **Inputs:** each input's current value, or *unavailable* when no source
  provided it this frame.
- **Operations:** activity and counters for Envelope (active and stolen
  voices) and Delay Events nodes.
- **Rebuild and Reset:** reloads the graph and routes, and clears state.
  Reordering or adding children in the Hierarchy does not rebuild a
  target in Edit Mode: press it after changing a route group's objects.

### 6.4 Route groups

A route group sends the outputs of one lane pattern to a row of
objects, the first output to the first object, and so on:

| Field | Meaning |
| --- | --- |
| Enabled | off: the group makes no routes |
| Output | a name with `{i}`, such as `spectrum.{i}.height` |
| Lanes | a lane set naming the outputs; empty takes every output of the graph that fits *Output*, in the graph's order (lane order) |
| Targets | *Children*: the direct children of *Parent* that have the slot, in Hierarchy order. *List*: the objects of the list, in order |
| Parent / List | the objects, as *Targets* says |
| Slot | the slot every object receives, such as `transform.scale3` |

Under each group the Inspector shows what it resolved to: *24 of 24
routes*, with the first and last names. Group routes count with the
others in the summary. Problems go to *Problems*, and a bad group never
stops the others:

- *Route group 'spectrum.{i}.height': the graph has no output that
  fits.*
- *... 24 outputs and 23 objects under 'Bars'.* The pairs that exist are
  still made.
- A pair that fails is reported as a route's failure is, three at most,
  then *and N more*.

A group resolves when the target rebuilds, into ordinary routes: it
costs nothing more per frame.

## 7. Slots

| Component | Slot | Kind / type |
| --- | --- | --- |
| Transform Control Slot | `transform.position` | Vector3, added to the rest position |
| | `transform.rotation` | Quaternion, applied after the rest rotation |
| | `transform.scale` | Float, uniform scale × rest scale |
| | `transform.scale3` | Vector3, per-axis scale |
| Transform Height Control Slot | `height` | Float, clamped to min..max; the bottom stays on the ground |
| URP Lit Color Control Slot | `material.color` | Color |
| Hybrid Control Consumer | `hybrid.position2`, `hybrid.position3` | Vector2, Vector3 |
| Procedural Mesh Control Slots | `procgeo.field.pulseAmplitude`, `procgeo.field.directionalStrength`, `procgeo.simulation.stiffness`, `procgeo.simulation.damping` | Float |
| | `procgeo.impulse.trigger` | Float **event**; a payload > 0 fires an impulse |
| Path Offset Deformer | `procgeo.pathOffset.offset` | Vector3, host local space |
| Path Bend Deformer | `procgeo.pathBend.angle` (degrees), `.falloffStart`, `.falloffEnd` | Float |
| Path Twist Deformer | `procgeo.pathTwist.angle` (degrees), `.falloffStart`, `.falloffEnd` | Float |
| Path Wave Deformer | `procgeo.pathWave.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.pathWave.direction` | Vector3 |
| Dynamic Path Wave Deformer | `procgeo.dynamicPathWave.forceAmplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.dynamicPathWave.direction` | Vector3 |
| Path Noise Deformer | `procgeo.pathNoise.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| Path Turbulence Deformer | `procgeo.pathTurbulence.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.pathTurbulence.windDirection` | Vector3 |
| Path Attractor Deformer | `procgeo.pathAttractor.strength`, `.power` | Float |
| | `procgeo.pathAttractor.target` | Vector3, host local space; replaces the attractor transform |
| Vertex Normal Offset Deformer | `procgeo.vertexNormalOffset.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| Region Motion Deformer | `procgeo.regionMotion.amount`, `.position`, `.width`, `.speed`, `.lift`, `.spin` (degrees), `.tumble` (degrees), `.scale` | Float. As with the band effect, the band or front is at position + speed × time, so drive `.position` to place it |
| | `procgeo.regionMotion.drift` | Vector3, the deformer's local space |
| Attribute Band Channel Effect | `procgeo.channelBand.amplitude`, `.position`, `.width`, `.speed` | Float. The band's centre is position + speed × time, so drive `.position` to place the band and leave `.speed` for a steady drift |
| Displacement Channel Effect | `procgeo.channelDisplacement.gain` | Float |
| Path Sample Channel Effect | `procgeo.channelPathSample.gain` | Float |
| Region Activity Channel Effect | `procgeo.channelRegion.gain` | Float |
| Path Clip Player | `procgeo.clip.time`, `.weight`, `.speed` | Float. A value routed to `.time` replaces the player's clock (seconds into the clip), so a curve can scrub the clip; `.weight` 0 is the rest shape |
| Text Value Control Slot | `text.value`, `text.value1`, `text.value2`, `text.value3` | Float: arguments `{0}` to `{3}` of *Format*, each shown by its *Mode* (below) |
| | `text.color` | Color, the text colour |
| | `text.alpha` | Float, 0 to 1 |
| Light Control Slot | `light.intensity`, `light.range` | Float, × the rest value (*Capture Rest*) |
| | `light.color` | Color |
| Material Property Control Slot | `material.<name>` | One per entry: Float, Color or Vector3, × *Gain*, written to the entry's shader property (`_EmissionColor`) through a property block |
| Rigidbody Control Slot | `rigidbody.force`, `rigidbody.torque` | Vector3, applied each physics step while written. Play Mode |
| | `rigidbody.thrust` | Float, a force of that size along *Direction*. Play Mode |
| | `rigidbody.impulse` | Vector3 **event**, an impulse. Play Mode |
| | `rigidbody.kick`, `rigidbody.spin` | Float **event**, an impulse along *Direction* or a torque impulse about *Axis*, of *Impulse Scale* × the payload (with *Scale By Payload*). Play Mode |
| Control Force Field | `field.strength` | Float, the force at the centre on every body in the sphere, each physics step while written. Play Mode |
| | `field.radius` | Float, × *Radius* |
| | `field.direction` | Vector3, replaces forward for a Directional field (zero is ignored) |
| | `field.pulse` | Float **event**, one change of velocity of payload × *Pulse Scale* to every body in range. Play Mode |
| Wind Zone Control Slot | `wind.main`, `wind.turbulence`, `wind.pulseMagnitude`, `wind.pulseFrequency` | Float, the Wind Zone's property |
| | `wind.direction` | Vector3, the zone's forward (zero is ignored) |
| | `wind.yaw` | Float, degrees about Y from the rest rotation |
| Particle System Control Slot | `particles.rate`, `particles.speed`, `particles.size`, `particles.lifetime` | Float, × the rest emission rate, start speed, size, lifetime |
| | `particles.color` | Color, the start colour |
| | `particles.burst` | Float **event**, emits payload × *Burst Count* particles. Play Mode |
| Physics World Control Slot | `physics.gravity` | Vector3, the scene's gravity. Play Mode; one per scene; restored when disabled |
| | `physics.gravityScale` | Float, × the gravity found when enabled |
| Cloth Control Slot | `cloth.externalAcceleration`, `cloth.randomAcceleration` | Vector3. Play Mode; restored when disabled |

Deformer and channel effect slots override the component's serialized field
while the component is enabled; disabling it, or `ClearControlOverrides()`,
returns to the serialized value. Routed values never change the scene.
Non-finite values are ignored. Route to the component itself when a GameObject
has two of the same type, as the glow demo does with its two band effects.

Channel effects write per-vertex values for a material to read (glow, masks),
where deformers move the surface. They are described in
[the model importer log](../ModelImporter/Phase1.md#m3-channels-2026-12-08).

A *Path Clip Player* plays an animation that came with the geometry (an imported
model's Blender actions) as the shape the deformers add to. Its slots override
its fields in the same way. It is described in
[the same log](../ModelImporter/Phase1.md#m4-clip-playback-2026-12-08).

A *Region Motion Deformer* moves the pieces of a model that was authored in
regions (the plates of a shell), each as a rigid piece about its own centre,
and a *Region Activity Channel Effect* gives a material how far each piece has
been moved. Both need geometry hosted with its regions on, and are described
in [the same log](../ModelImporter/Phase1.md#m5-regions-2026-12-08).

**Text Value Control Slot** shows numbers on a TextMesh Pro text through
*Format*, a .NET composite format such as `bar {0} · beat {1} · {2:0} BPM`.
Each argument has a *Mode*:

| Mode | Shows |
| --- | --- |
| Number | The value rounded to a multiple of *Step* [0.1], through the format item (`{0:0.0}`) |
| Integer | `floor(value + Add)`: *Add* 1 turns an index from 0 into a count from 1 |
| Note Name | A MIDI note as `F#3` (60 is C4) |
| Pitch Class | 0 to 11 as `C` to `B`; below 0 as `–` |
| Time | Seconds as `m:ss` |

The text is formatted only when what it shows changes: a value moving below
its *Step* costs nothing. Names from the file (sections, chords) are shown
by XAS Label Text instead (§5.6).

**Light Control Slot** and **Particle System Control Slot** multiply **rest
values** captured from the component (context menu *Capture Rest*), so a 0
to 1 signal dims an authored light without knowing its intensity, and a
scene saved while a value was routed does not drift. Colours are absolute.
**Material Property Control Slot** needs the material's emission keyword
on to show `_EmissionColor`; a property the material lacks is a warning.

**Physics slots** (Rigidbody, Control Force Field, the burst of particles,
Physics World, Cloth) act in Play Mode only: physics does not run in Edit
Mode, and gravity written there would change the project's settings. They
store what the target writes each frame and act at the physics step. A
continuous force stops when it was not written in the current or the
previous frame, so forces stop when the Timeline stops. Events apply once,
at the next physics step. A **Control Force Field** acts on every rigid
body with a collider inside a sphere around it: *Shape* Radial (away from
the centre; a negative strength attracts), Directional (along forward) or
Vortex (around its up axis); *Falloff* None, Linear (0 at the radius) or
Inverse Square (1 / (1 + d²), d in metres); *Force Mode* [Acceleration, so
bodies of different mass move alike]; *Maximum Bodies* [64], more being
reported once. A Wind Zone moves particles (with *External Forces*) and
trees, not bodies or cloth: route the same wind to a force field and to
Cloth Control Slots.

*Transform Control Slot* writes relative to a **rest pose**. After adding
the component or moving the object by hand, use its context menu *Capture
Rest Pose*; otherwise positions are offsets from the origin.

The route's output kind and type must match the slot exactly. For example,
to drive `transform.scale` from a Vector3, use `transform.scale3`; to fire
`procgeo.impulse.trigger`, route an **event** output.

## 8. Playback, scrubbing and time

| Situation | Smoothing, filters, envelopes, counters |
| --- | --- |
| Playing forward | run normally |
| Paused | hold |
| Playing backwards | hold |
| Seek, loop, scrub jump, reversing direction, graph or clock change | reset to the current input |

Consequences:

- **Seeking is safe.** Scrubbing gives repeatable results and never
  replays a burst of old events.
- **Results don't depend on frame rate.** Envelopes, clocks and filters
  give the same result at 30 or 144 fps.
- **A reset snaps filters.** Right after a seek, Smooth and Attack Release
  start from the current value rather than easing into it.
- **Overlapping clips don't reset.** Clips starting, ending or overlapping
  blend smoothly.
- **XAS 2 responses have no memory.** The outputs of the XAS 2 nodes and of
  the Shaping nodes (§4) are computed from the playhead position, so a
  scrub into the middle of a decay shows the decay, and a build is at the
  right height wherever you land. Nodes with memory downstream (Smooth,
  Envelope, Counter) still reset as in the table.
- **Text from the file scrubs too.** XAS Label Text and XAS Metadata Text
  (§5.6) read the file at the playhead, so a section name or a chord is
  right wherever you land. Text Value (§7) shows what the graph gives it,
  so it scrubs when its inputs do.

In Edit Mode the target updates whenever Timeline is scrubbed or an
Inspector value changes.

What scrubs in Edit Mode and what needs Play Mode:

| Scrubs in Edit Mode | Play Mode only |
| --- | --- |
| Transform, text, light, material property, Wind Zone and particle rate, speed, size, lifetime and colour slots; XAS Label Text and XAS Metadata Text; every ProcGeo slot that the Phase 1 demo scrubs | Forces, impulses and kicks (Rigidbody Control Slot), every Control Force Field slot, particle bursts, gravity (Physics World), cloth accelerations. Physics does not run in Edit Mode, and gravity written there would change the project's settings |

So a physics scene (§10) shows its labels, lights and colours while you
scrub, but its bodies move only in Play Mode.

## 9. Using Control Signals from code

### Set values and fire events with Control Inputs

```csharp
ControlInputs inputs = GetComponent<ControlInputs>();
inputs.Define("player.speed", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
inputs.Define("player.jump", ControlSignalKind.Event, ControlValueTypeOption.Vector3);

ControlInputHandle speed = inputs.Resolve("player.speed");   // resolve once
ControlInputHandle jump = inputs.Resolve("player.jump");

inputs.Set(speed, 3.5f);                    // each frame or when it changes
inputs.Trigger(jump, new Vector3(0, 2, 0)); // when it happens
```

### Write your own source

```csharp
public sealed class MySensor : MonoBehaviour, IControlSource
{
    [SerializeField] ControlSignalTarget target;
    static readonly ControlInputDescriptor[] schema =
        { ControlInputDescriptor.Continuous<float>("sensor.level") };
    public ReadOnlySpan<ControlInputDescriptor> Schema => schema;

    ControlSourceBinding binding;
    ControlInputHandle level;

    void OnEnable()  { binding = target.Bind(this); level = binding.GetHandle("sensor.level"); }
    void OnDisable() { binding?.Dispose(); binding = null; }

    void Update()
    {
        binding.BeginFrame();
        binding.SetContinuous(level, ReadSensor());
        target.RequestEvaluation();
    }

    float ReadSensor() => 0f;
}
```

### Read outputs and inputs

```csharp
if (target.TryGetOutput("cube.height", out float height)) { /* ... */ }
if (target.TryGetInputValue("xas.rms", out float rms)) { /* ... */ }
```

### Configure a target

```csharp
target.SetGraph(graph);
target.SetRoutes(new ControlRoute("cube.height", cube, "height"));
target.SetClock(ControlClock.Game);
```

## 10. Demo scenes

Each builder creates its assets and scene under
`Assets/TestScenes/ControlSignalsPhaseN/`. Run it from the menu
*Sonosthesia > Control Signals > Phase N*:

| Menu item | Scene | Shows |
| --- | --- | --- |
| Phase 1 / Create XAS Procedural Mesh Demo | `XasProceduralMesh` | RMS and Lows drive a procedural mesh; each audio peak fires an impulse |
| Phase 2 / Create Hybrid Typed Controls Demo | `HybridTypedControls` | XAS plus two overlapping curve clips drive Vector2, Vector3 and Color outputs |
| Phase 3 / Create Curve Cube Heights Demo | `CurveCubeHeights` | four named curves (one overlapping accent clip) drive cube heights; *Control Inputs* drives a fifth cube from the Inspector |
| Phase 4 / Create Pulse Envelope Demo | `PulseEnvelopeCube` | peaks → envelopes with Max vs Add overlap, a magnitude payload, and an RMS threshold crossing |
| Phase 5 / Create Typed Events Showcase | `TypedEventsShowcase` | blended rotation curves, Vector3 events (use the *Trigger 'showcase.nudge'* button on Control Inputs), RMS crossings through a palette, a blinking clock, and peaks dispatched round-robin across four cubes |
| Phase 7 / Create XAS Time-Aware Signals Demo | `XasTimeAwareSignals` | an XAS version 2 file: section colours that blend into the next section two bars early, a kick envelope that peaks on the hit, a four-bar build into each drop, and sixteenth notes strobing in the peak sections only. Scrub the Timeline: every cube but the strobe shows the same as when playing |

Running a builder again regenerates the scene and its assets, overwriting
any edits. The builders lay out their graphs automatically, so nodes never
overlap and wires never run behind nodes.

### Phase 9: text, consumers and a real track

The Phase 9 scenes are under *Sonosthesia > Control Signals > Phase 9*,
in `Assets/TestScenes/ControlSignalsPhase9/Display` and `.../Physics`.
Each has a title, a caption that says what drives what, and a label
beside each element naming its signal. *Create All* builds every scene
it can.

**Import a track first.** Only *0 Fixture Showcase* plays the committed
conformance fixture. The others play a real track, which is never
committed:

- *Import Demo Track (Anubis)* copies `Anubis/Anubis.xas` and
  `Anubis.mp3` from the music folder: `XAS2_MEASUREMENT_FOLDER` when it
  is set, otherwise `music/` beside the repository.
- *Import Demo Track...* asks for any XAS version 2 analysis and takes
  the audio file of the same name beside it (mp3, wav or ogg).

Either way the files land in `ControlSignalsPhase9/Track` (ignored by
git) as `DemoTrack.xas` and `DemoTrack.<ext>`, with fixed GUIDs. The
scenes and the shared Timeline (`ControlSignalsPhase9/DemoTimeline.playable`)
then find them whichever track was imported. After importing another
track, run *Create All* again: a builder leaves out each element whose
signal the track lacks and says so in the Console, so a scene never asks
the file for something it does not have.

| Menu item | Shows |
| --- | --- |
| Display / 0 Fixture Showcase | On the fixture: section, chord and title text from the file; bar, beat and bass note through Text Value; glides between sections and chords; roles through a label map; eight spectrum bars; the timbre point; the kick light |
| Display / 1 Structure | Sections, roles, phrases, drops and builds; the section colour glides over two bars; the drop column rises over four |
| Display / 2 Musical Time | Bars, beats and tempo: an arm that swings once per two beats, a hand that turns once per bar, a lamp per beat of the bar. The sixteenth ticker uses an envelope with memory, so it is exact only when played |
| Display / 3 Harmony | Twelve chroma spheres on the circle of fifths, a pointer at `harmony.fifths`, the key and chord names, the chord as a hue that glides the short way round |
| Display / 4 Mood and Direction | Valence and arousal as a point and where it will be four bars on; tension; accents by level; the climax approaching |
| Display / 5 Stems and Layers | One column per stem: loudness, grey when silent, brightness, onsets, the number of layers playing |
| Display / 6 Drums | A pad per drum class, punched by its hits and scaled by velocity, with its count; the pattern, feel and fills; density and rates |
| Display / 7 Spectrum | The spectrum in 24 bars and in 8 groups (one XAS Elements each, its elements as lanes); the seven bands; onsets by band; readouts; the loudness of the past and the coming bar |
| Display / 8 Notes | Bass and lead lanes: pitch as height and hue, note names, the pitch class on twelve keys, voicing, note rate |
| Physics / 1 Kick Shockwave | Kicks throw a pile of 60 bodies from below, snares lift it, the strongest accents blow it apart |
| Physics / 2 Wind | Loudness, noisiness and accents as a Wind Zone, turned by the chord; the same wind on particles, cloth flags and hanging bodies |
| Physics / 3 Gravity and Structure | Gravity weakens as a drop approaches and in breaks; the drop slams the bodies down |
| Physics / 4 Attractor | The bass pulls a swarm of 80 bodies in, arousal spins it, each chord pushes it out; the centre follows the timbre |
| Physics / 5 Particle Fountains | A fountain per drum class bursts on its hits; an ambient fountain follows the onset rate and the chord; the balance blows them sideways |
| Physics / 6 Springs | A body per stem on a spring, pulled by its loudness and kicked by its onsets; a rope plucked by the lead's notes, high at one end and low at the other |
| Physics / 7 ProcGeo Membrane | The Phase 1 membrane on the track: kicks strike it, snares pulse its field, arousal stiffens it, section intensity damps it |

The display scenes scrub in Edit Mode and show the same picture as when
playing, except where a caption names a node with memory. The physics
scenes move only in Play Mode (§8).

**Hierarchy.** Since Phase 10 each scene has one root, named after the
scene, with three groups:

- *Stage*: the camera (with the scene's Audio Listener), the light, the
  floor, the title and the caption;
- *Playback*: the Control Signal Target and the Timeline;
- *Content*: one group per family of elements (*Spectrum*, *Stems*,
  *Drums*, ...). A row of elements driven by one lane pattern has a
  group of its own (*Bars*, *Lamps*, ...) that a route group targets,
  and a family's static labels go in its *Labels*.

Groups sit at the origin, so nothing moves in the world. The graphs use
lanes wherever a row repeats one chain (§3.7), and the targets use
route groups for every such row (§6.4).

**Showcase View.** The root holds a *Showcase View*. Played on its own,
a scene starts its director from the view (the director does not play on
awake) and behaves as before. Loaded by the showcase below, the view
hands its camera and sound to the showcase and follows its music.

### Phase 10: the showcase

*Phase 10 > Create Showcase Scene* writes
`Assets/TestScenes/ControlSignalsPhase10/Showcase.unity`, a master
scene that plays the demo track's music once, looping, and shows the
fifteen track scenes one at a time (not *0 Fixture Showcase*, which
plays another file). Import the demo track and run *Phase 9 > Create
All* first.

- **Panel** at the bottom: a list of the views (*Display · Structure*,
  ...), *Previous* and *Next* (also the left and right arrow keys), and
  the music's time.
- **Changing view** fades to the background colour, unloads the old
  scene, loads the new one, and fades back, in about a second (the fades
  take 0.25 s out and 0.35 s in). The music never stops; the new view
  starts at the music's time and follows it.
- One view is loaded at a time, so the physics scenes never share the
  world's gravity or wind.

*Add Showcase Scenes To Build Settings* adds the master scene and its
views to the Build Settings, for a player build (not verified). In the
Editor nothing needs to be in the Build Settings.

## 11. Troubleshooting

| Symptom | Check |
| --- | --- |
| Nothing moves | Target Inspector *Problems*; the route output name matches the graph Output; the Timeline track is bound to the target |
| An input shows *unavailable* | no source provides that name with that type: check spelling, the XAS clip covers the time, the curve track is not muted, the Control Inputs target is set |
| *slot 'x' is unavailable on ...* | the route *Target* lacks a component providing slot `x`, or the slot name is misspelt |
| *output is Event float, slot is Continuous float* | kind mismatch: convert in the graph (Envelope, Hold Payload, Threshold Crossing, ...) |
| Events seem to be missing | Inspector *dropped events*: raise *Event Capacity* in Graph Settings, or thin events with Every Nth / Filter |
| Envelopes cut off | raise *Voices*; stolen voices are counted in the Inspector |
| Values jump after scrubbing | expected: filters reset on seeks (§8) |
| A graph change has no effect | the graph failed to compile; check the Console and the node errors |
| A new curve channel does nothing | the Curve clip Inspector warns if no graph input has that name or type; add the Input node, or use **Add From Graph** |
| The Curves view shows `Slot NN`, not channel names | expected (§5.3); the clip Inspector shows which slot belongs to which channel |
| An XAS clip draws nothing | the analysis asset's *Mode* is `Off`, or its status shows the file is missing |
| An XAS 2 input is *unavailable* | select the clip: its *Requests* list says what the file cannot answer (a signal, label, attribute or musical unit it lacks). Check the track's *Signal Namespace* matches the nodes' *Source*, and that a clip covers the time |
| A `.xas` file shows as a plain file, with no signal list | it is under `StreamingAssets`, which Unity does not import; move version 2 files elsewhere under `Assets/` |
| An XAS 2 clip says *is an XAS version 1 file* | play version 1 files on an XAS Track (§5.1) |
| A ramp or `Until` never reaches an event near the end of a clip | requests see only the part of the file the clip plays, and not the next clip (§5.2) |
| *... visits up to N records per frame* in Problems | a warning: a long envelope over dense events costs time every frame. Shorten Attack, Hold or Decay, or filter the stream |
| Grid Trigger fires nothing | it never fires on a seek or backwards, or when one frame crosses more than *Maximum Per Frame* steps |
| A Phase 9 builder says *Import a demo track first* | run *Phase 9 > Import Demo Track (Anubis)* or *Import Demo Track...* (§10) |
| A text label shows its *Empty Text* | no clip plays at the playhead, *Which* Current is in a gap between records, *Which* Next is past the last record, or the file lacks the stream (the target's *Problems* says so) |
| XAS Events *Active* gives a pitch, not 1 | with *Value* set, *Active* is the largest value among the records sounding now. For an on/off signal, add a second XAS Events node on the same stream without *Value* |
| Bodies, cloth or particle bursts do nothing while scrubbing | expected: physics slots act in Play Mode only (§8) |
| A Control Force Field leaves some bodies alone | they lack a collider or a Rigidbody, are outside *Radius*, or there are more than *Maximum Bodies* in range (a warning in the Console says so) |
| An emission colour does not show | the material's emission keyword is off; Material Property Control Slot writes `_EmissionColor` but cannot turn emission on |
| *input 'X' carries 12 lanes, but the node runs 24* | two wires with different lanes meet; see §3.7 |
| *Output 'x' receives N lanes* | put `{i}` in its name, or add Reduce Lanes (§3.7) |
| A route group makes fewer routes than outputs | *Problems* says *N outputs and M objects*: with *Children*, only children that have the slot count; after changing the children press *Rebuild and Reset* |
| A route group drives the objects in the wrong order | *Children* follows the Hierarchy order; reorder the children or use *List* |
| A Phase 9 scene opened on its own does not play | its root lacks a *Showcase View*, which starts the director: run *Phase 9 > Create All* again |
| The showcase logs *has no Showcase View on its root* | the Phase 9 scenes predate Phase 10: run *Phase 9 > Create All*, then *Create Showcase Scene* |

## 12. Limits

| Limit | Value |
| --- | --- |
| Ports on N-port nodes | 16 |
| Events per port per frame | 8 by default, up to 32 |
| Queued events per source between evaluations | 64 (Control Inputs: 32) |
| Envelope voices per node | 64 |
| Curve slots per Control Curve clip | 64 (free count shown in the clip Inspector) |
| XAS preview cache (editor) | 32 MB, least recently used dropped first |
| Queued events per XAS 2 track between evaluations | 16 per connected event output, at least 64 and at most 1024; the per-port limit above still applies |
| Curve node samples | 64, taken when the graph is saved |
| Grid Trigger steps per frame | 8 by default, up to 256 |
| Operations per graph | 4096, counted after lanes are expanded |
| Lanes per wire | 64; lanes do not nest |
| Lanes on Lane Switch, Lane Select, Lane Merge, Lane Dispatch | 16 |
| XAS Elements outputs per node | 16 as ports, 64 as lanes |
| Text Value Control Slot arguments | 4 (`{0}` to `{3}`) |
| Bodies a Control Force Field acts on | *Maximum Bodies*, 64 by default |
