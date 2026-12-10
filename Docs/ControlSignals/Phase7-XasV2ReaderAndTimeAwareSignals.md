# Control Signals Phase 7 - XAS v2 Reader and Time-Aware Signals

## Status

Design and plan for Control Signals Phase 7 in the
[Control Signals Framework](Overview.md). Written 2026-12-09.
**Implemented 2026-12-10 (M0 to M7).** Section 20 holds the results: spike
outcomes, measurements, deviations from this plan and what was not
verified. Sections 1 to 19 are the plan as it was written; where section 20
differs, section 20 describes what was built. For the system as it is, read
[Design](Design.md) §12.1 and [Manual](Manual.md) §4 and §5.2.

The decisions of section 21 were not confirmed before work started. The
implementation follows the recommended answer to each.

The audio pipeline (`sonosthesia-audio-pipeline`, branch `dev`, 3.0.0.dev0)
now writes **XAS version 2**. The format is specified in that repository's
`schemas/xas2.md`, the signals in `docs/Signals.md` and the response
vocabulary in `docs/Recipes.md`. This plan was written against pipeline
commit `936c273`; the conformance fixture was built at `86c8cce`. The
Python class `XasFile` (`reader.py`) is the reference reader.

What Unity had before this phase did not reach any of it:

- **The reader is closed around version 1.** `XasReader` accepts exactly
  version 1.0 and two streams with fixed record layouts. The descriptor's
  components, channels and interpolation are parsed and ignored.
- **The schema is fixed.** `XasTrackMixerBehaviour` offers 17 hard-coded
  signals (`xas.rms`, `xas.peak.lows`, ...). A v2 file holds a set of
  streams that differs per file: stems, musical time, drums, notes,
  sections, harmony, mood, lyrics, baked responses.
- **Nothing knows the future or the past.** Every event reaches the graph
  at or before the frame time, and stateful nodes restart on a seek. An
  envelope cannot start rising before a hit, and scrubbing into the middle
  of a decay shows 0.
- **Nothing knows musical time.** There is no beat, bar, phrase or section
  anywhere in the signals code. `Clock` ticks in seconds.

## 1. Objective

1. **Read XAS v2** at the *Full* reader level of the specification, with
   results equal to the reference reader's.
2. **Reach every signal from a graph without code.** A continuous
   component, an event stream or a segment stream (sections, chords, bars)
   is picked by name in a graph node. The file decides what exists; the
   graph decides what is used.
3. **Shape responses in the graph, per use.** Envelopes, anticipation
   ramps, lookahead, windowed smoothing and musical durations are node
   settings. The same kick can drive one target through a 40 ms attack and
   another through a half-beat decay. Nothing has to be baked into the
   file.
4. **Be exact under scrubbing.** A time-aware value is a function of the
   playhead position only. It is the same when playing, when scrubbing in
   either direction, after a seek, and in Edit Mode.
5. **Show what a file holds.** The analysis asset lists its signals, and
   clips on the Timeline show sections and bars.

Non-goals:

- No change to the executor's frame contract. Events stay
  `(timeOffset ≤ 0, payload)` (invariant 4 in `AGENTS.md`).
- No pre-roll or replay for stateful nodes after a seek.
- No change to the XAS v1 reader, track, nodes or demo scenes.
- No text in the graph (lyrics, chord names as strings).
- No live audio input.

## 2. Lookahead: where it is computed

The question behind this phase is how a graph node can act on something
that has not happened yet: a ramp into a drop, an envelope that peaks on a
kick, a colour that starts blending two bars before the next section.
Three designs were considered.

| | A. Future events in the graph | B. The source answers time questions | C. Baked in the file only |
| --- | --- | --- | --- |
| How | The Timeline source reads ahead and delivers events with positive offsets. Stateful nodes schedule against them | The source has the whole file. It computes "beats until the next kick" or "envelope value now" for the current time and writes it as an ordinary continuous input | The pipeline writes `baked.*` streams. Unity samples them |
| Frame contract | Changes: invariant 4 goes, every event operation needs a rule for future events, and port capacities grow | Unchanged | Unchanged |
| Seek and scrub | Each node must be primed with the events around the new position | Exact for free: every value is a function of time | Exact |
| Other sources | The code API and live inputs cannot supply the future, so the same node behaves differently per source | Any source may answer requests; others are unaffected | Not applicable |
| Per-use control | Yes | Yes | No: one response per baked stream, and changing a time means running the pipeline again |
| Complexity | High, across the executor and every event node | Medium, confined to the reader and the XAS source | Low |

**Decision: B.** The reader does read ahead, but it informs the target
with *values*, not with future events. A Timeline source has random access
to the file, so "what is the envelope at time t" can be answered directly
from the facts, without state.

**C needs no work and stays available.** A baked response is an ordinary
continuous stream, so the basic reader of this phase plays it like any
other signal. Baking is a convenience for simpler readers in other
engines. It is not required for anything in this plan, so lookahead does
not have to be baked into files.

**A is rejected.** What it would add over B is anticipation inside the
existing stateful nodes. Two cheaper measures cover most of that:

- A trigger can fire early by a fixed `lead` (§8.4), so the attack of the
  existing `Envelope` node ends on the hit.
- The source offers its own stateless envelope, approach and rate
  responses (§8.5), defined exactly as in the specification.

## 3. Decisions

| Topic | Decision | Reason |
| --- | --- | --- |
| Lookahead | Computed by the source as values (§2) | No contract change; exact when scrubbing |
| Where response parameters live | On graph nodes. A node with constant settings becomes a *request* the source answers. Nodes with ports take timing inputs and are evaluated in the graph (§9.2) | Per-use control. Constants cover most uses exactly; ports cover parameters that must be driven by another signal |
| Schema | Graph-driven. The source offers what the graph's inputs ask for, not a fixed list (§7) | A file's content is open-ended and requests carry parameters |
| Request identity | The request is the input's name, in a canonical text form written by the node | No change to the compiled graph format. Two nodes with the same settings share one input |
| Reader memory | The catalogue is always loaded. A stream is decoded whole the first time a request needs it and kept in its stored codec. No chunk cache | Proximity and envelope queries need random access. Files are 0.6 to 8 MB for a full track. This departs from the reference reader's advice; see §6.3 |
| Reader level | Full (specification §5) | Windows, proximity and envelopes are the point of the phase |
| Conformance | Fixtures and expected values come from the pipeline. Baked streams are recomputed from their recipes and compared (§14) | One definition of every operation, checked in both directions |
| File handling | A scripted importer makes `.xas` an asset holding the bytes, the catalogue and the preview data, if spike S4 passes. Otherwise a path into StreamingAssets, as for v1 | Works on platforms where StreamingAssets is not a folder; reimports when the file changes; no staleness scan |
| v1 | Untouched. New types sit beside it | The Phase 1, 2, 4 and 5 demo scenes and their tests use the v1 track |
| Durations | Text with a unit, as in recipes: `120 ms`, `2 bars`, `1/2 beat`, `1 phrase` | One vocabulary in the pipeline and in Unity |
| Seconds | Timeline seconds. The source converts with the clip speed. Musical units are not converted | An attack of 40 ms should look like 40 ms whatever the clip speed |
| Clip gain | None on v2 clips | Most v2 values are positions, times and states; scaling them is wrong. Scale in the graph |
| Text | Labels are matched by text when a file is opened. The graph sees numbers | Label indices differ per file |

## 4. Scope

### In scope

- XAS v2 reader in `com.sonosthesia.xas`, with the Basic and Full
  operations.
- Request contract in `com.sonosthesia.signals` (provider-neutral).
- XAS v2 analysis asset, Timeline track, clip and mixer in
  `com.sonosthesia.signals.xas`.
- XAS graph nodes: value, window, events, segment, envelope, approach,
  rate, musical time, metadata.
- Generic graph nodes for shaping and musical time (§9.2).
- Asset Inspector, clip preview and signal picking.
- A demo scene, tests, and updates to `Design.md` and `Manual.md`.

### Out of scope

- Chunk-bounded streaming for very long files.
- Lookahead across two clips on one track (§8.7).
- Values wider than four components as graph types (`mix.spectrum`,
  `harmony.chroma` are read one element at a time).
- Lyrics display, or any consumer of text.
- Readers for other engines.
- Removing v1.

## 5. Architecture

```text
track.xas (v2)
   | scripted importer: validate, catalogue, summary, preview data
   v
Xas2Analysis asset
   |
Xas2Clip on an Xas2Track (bound to a ControlSignalTarget)
   |
Xas2TrackMixerBehaviour : IControlRequestSource
   |   at bind and on graph change:
   |     graph inputs named "xas:..."  ->  parsed requests  ->  schema
   |   per clip, when its file is first used:
   |     request + file  ->  resolved sampler (streams decoded, labels matched)
   |   per frame:
   |     source time  ->  each sampler  ->  SetContinuous / AddEvent
   v
ControlSignalTarget -> ControlGraphExecutor -> routes -> slots   (unchanged)
```

Changes per assembly:

| Assembly | Change |
| --- | --- |
| `Sonosthesia.Xas.Runtime` | New v2 reader beside `XasReader`. No dependency added |
| `Sonosthesia.Signals.Runtime` | `IControlRequestSource`, request names, binding event capacity, new operations |
| `Sonosthesia.Signals.Editor` | Nodes for the new operations; source nodes with several outputs (spike S2) |
| `Sonosthesia.Signals.Xas.Runtime` | Analysis asset, track, clip, mixer, request resolution |
| `Sonosthesia.Signals.Xas.Editor` | Importer, Inspector, clip preview, XAS nodes, signal picker |

Type names in this document (`Xas2File`, `Xas2Track`, ...) are provisional.

## 6. Reader

### 6.1 Structure

| Type | Role |
| --- | --- |
| `Xas2File` | Opens from `ReadOnlyMemory<byte>`, a `Stream` or a path. Validates the header, descriptor and index (CRC-32C, limits). Owns the decoded streams |
| `Xas2Catalogue` | The descriptor as typed data: continuous components (name, stream, codec, `quant`, interpolation, period, dimension, unit, range, monotonic, window, live, baked, recipe), event streams (semantics, channels, labels, attributes, count, source), metadata, analysers, licence mode, baked list. Lookup by name |
| `Xas2Component` | One decoded component: start, period, frame count, dimension, values in the stored codec. `Sample(t, element)`, `Normalise(value)` |
| `Xas2Events` | One decoded event stream as parallel arrays: start, duration, channel, label and one array per attribute |
| `Xas2EventView` | A filtered, sorted subset of a stream (channel, label, minimum of an attribute), as an index array. Built once per distinct filter |
| `Xas2Ops` | The operations of specification §6 as static, allocation-free functions over those types |

The reader rejects what the specification says to reject (§4 there):
unknown magic, major version, header size, flags or stream encoding, and a
chunk that disagrees with its index entry. Unknown descriptor properties
are ignored. A v1 file is recognised by its magic and reported as such.

### 6.2 Operations

| Operation | Specification | Notes |
| --- | --- | --- |
| Sample | 6.1 | `linear`, `step`, `wrap`; clamps outside the stream |
| Normalise | 6.2 | Through the component's `range` |
| Events in a range, segment at a time | 6.3 | Binary search on starts |
| Since previous, until next | 6.4 | Seconds, or pulses, beats, bars, phrases, sections through the position signals. No such record: the length of the track in that unit, so results are always finite |
| Window | 6.5 | Evaluated at the two frames around `t` and interpolated, as specified |
| Envelope | 6.6 | Over the events whose envelope can be non-zero at `t` |
| Rate | 6.7 | Two binary searches |
| Approach | 6.8 | Envelope with fixed settings |
| Musical durations | 6.9 | Inverts a monotonic position signal by binary search |

The specification lists pulses, beats and bars as units. The reference
reader also accepts phrases and sections (`phrase.position`,
`section.position`), and so does this one. See §22.

Each resolved request keeps a cursor: the index found on the previous
frame. During forward playback the next search starts there, so the usual
cost is constant. The cursor is a hint only; results do not depend on it.

### 6.3 Memory and loading

The header, descriptor and index are parsed on open. A stream's chunks are
decoded the first time a request needs the stream, into one array per
component in the stored codec (`uint8`, `uint16`, `float32`), and
de-quantised when sampled. Memory for a bound component therefore equals
its size in the file. Event streams become parallel arrays.

The reference reader's comment recommends a bounded chunk cache for engine
readers. This design does not follow it:

- Proximity, envelope and leading-window queries read around the playhead
  in both directions, and seeks are common in an editor.
- The v2 files produced so far for full tracks are 0.6 to 7.7 MB, and
  only the bound streams are decoded.
- The API takes times and returns values. It exposes no arrays to the
  mixer, so a chunk-bounded implementation can replace the arrays later
  for hour-long files without changing callers.

CRC verification runs at import and is skipped at runtime by default.

### 6.4 Descriptor parsing

The v1 reader uses `JsonUtility`, which cannot represent the free-form
parts of a v2 descriptor (`metadata`, `recipe`, analyser `params`).
Options, to be settled by spike S3:

1. A small JSON reader bundled in `Sonosthesia.Xas.Runtime` (preferred:
   no dependency, and the reader stays usable outside Unity).
2. `JsonUtility` for the typed parts plus the small reader for the
   free-form parts.
3. `com.unity.nuget.newtonsoft-json`, which the project already resolves
   for the model importer. It would become a dependency of the reader.

## 7. Requests: how a graph asks for signals

### 7.1 Why the schema must follow the graph

Today a source publishes a fixed `Schema`, and `ControlSourceBinding.Remap`
matches entries to graph inputs by name. That cannot work for v2. The set
of signals differs per file, and a request such as "beats until the next
snare" or "loudness, centred 400 ms Gaussian window" has parameters, so
the space of possible entries is unbounded.

So the direction reverses: the graph states what it needs, and the source
builds its schema from that.

### 7.2 Contract (in `Sonosthesia.Signals.Runtime`)

```csharp
/// A source whose schema depends on what the graph asks for.
public interface IControlRequestSource : IControlSource
{
    /// Called at bind and whenever the target's graph changes, before
    /// the schema is read. The source inspects the graph's inputs,
    /// claims the ones it can provide and rebuilds its Schema.
    void Resolve(in ControlRequestContext context);
}
```

`ControlRequestContext` exposes the graph's inputs (name, kind, value
type) and lets the source report problems, which go to
`ControlSignalTarget.Problems` (invariant 8). After `Resolve`, the binding
re-reads `Schema` and `Remap` runs as today. Schema entries carry the same
names as the inputs they answer, so matching by `ControlSignalId` is
unchanged, and handles stay schema indices (invariant 5).

Nothing else in the target or executor changes. A request is an ordinary
graph input. Other sources can write to it too, and aggregation applies.

### 7.3 Request names

A request is the input's name in a canonical text form:

```text
<namespace>:<signal>[;<key>=<value>]...        keys in a fixed order

xas:mix.loudness;mode=normalised
xas:drums.hits;label=kick;measure=until;unit=beat
xas:drums.hits;label=kick;op=envelope;attack=40ms;decay=1/2beat;lead=40ms;scale=velocity
xas:structure.sections;measure=remaining;unit=bar
```

- Nodes write names. Users never type them.
- `ControlRequestName` (core) parses and formats the namespace, signal and
  key-value pairs. Keys and values are interpreted by the source. The
  exact grammar is fixed in M0.
- Two nodes with identical settings produce the same name and share one
  input. Different settings give different inputs. That is how one signal
  drives several targets through different responses.
- The namespace is a property of the track (default `xas`). Two tracks
  with different namespaces feed different inputs on one target, for
  example a song and a separately analysed vocal take.
- All parsing happens in `Resolve`. Nothing parses text per frame.

### 7.4 Resolution per file

`Resolve` knows what the graph asks for but not which file will play. Each
clip's file is matched when the clip first becomes active:

1. Find the component or event stream by name in the catalogue.
2. Match channel and label names to indices. Match attribute names.
3. Decode the streams needed, including position signals for musical
   units, and build or reuse the filtered view.
4. Store a sampler: a small struct with the operation, its parameters in
   source units and its cursor.

A request a file cannot answer (signal absent, unknown label, no position
signals for a musical unit) is left unwritten for that clip. The graph
input is then unavailable and holds its default. The problem is logged
once per asset and request, and the clip Inspector lists it (§12.2).

### 7.5 Request catalogue

**Continuous components**

| Request | Parameters | Result |
| --- | --- | --- |
| Value | Mode raw or normalised; element index for wide components; time offset (a duration, positive reads ahead) | Float. Vector2, Vector3 or Color for dimension 2, 3 or 4. For `wrap` components, optionally a point on the unit circle as Vector2 |
| Window | Width, alignment, shape, statistic, offset | Float |

**Event streams** (point or segment), with an optional filter: channel,
label, and minimum values for attributes (as `min_level` and `min_weight`
in recipes).

| Request | Parameters | Result |
| --- | --- | --- |
| Trigger | Payload attribute (or 1); lead; edge (start, or end for records with a duration) | Event, float payload |
| Since previous, until next | Unit | Float |
| Previous value, next value | Attribute | Float, the attribute of the record before or after the playhead |
| Count | | Float, the number of records started so far |
| Active | Attribute (or 1) | Float, the largest value among records sounding now |
| Envelope | Attack, hold, decay, lead, rise and fall curves, scale attribute and range, combine | Float |
| Approach | Length, curve, release | Float |
| Rate | Width, alignment | Float, events per second |

**Segment streams**, with an optional channel and label filter.

| Request | Parameters | Result |
| --- | --- | --- |
| Active | | 1 inside a segment, else 0. With a label filter: 1 while that label is active |
| Progress | | 0 to 1 through the current segment |
| Elapsed, remaining | Unit | Float |
| Value | Attribute, or the label index | Float, held for the segment |
| Next value, previous value | Attribute, or the label index | Float |
| Index | | Float, the ordinal of the current segment |
| Start, end | Payload attribute; lead | Event |

**Metadata**

| Request | Parameters | Result |
| --- | --- | --- |
| Metadata | Key path into the descriptor's `metadata` | Float, constant for the clip |

A label index is specific to a file. For values that must mean the same
thing across files, use an attribute: sections carry `cluster` and
`intensity`, chords carry `root`, `major` and `fifths`.

## 8. Semantics

### 8.1 Time base

Clip-local time comes from the clip playable, with Timeline's clip-in and
speed applied (the clip declares `ClipIn` and `SpeedMultiplier`, like the
Control Curve clip, replacing v1's trim and speed fields). That is the
source time `t` in seconds from the start of the analysed audio.

Durations in seconds on nodes are Timeline seconds. The sampler multiplies
them by the clip speed once, at resolution. Results in seconds are divided
by it. Musical units need no conversion.

### 8.2 Values

Sampling follows specification §6.1. A value request with an offset
samples at `t + offset`. The offset may be musical, converted at `t` by
specification §6.9. Reading ahead costs the same as reading now.

### 8.3 Proximity and segment state

Definitions are those of specification §6.3 and §6.4:

- A record that starts exactly at `t` is the previous record:
  `since_previous` is 0.
- With no previous or next record, the result is the length of the track
  in the unit asked. Graph values stay finite.
- `previous value`, `next value` and `count` use the same two records.
  With no such record, a value is the attribute's default, 0.
- Outside any segment, `active` and `progress` are 0, and `value` holds
  the default, 0.

All of these are functions of `t` alone, so they are correct after any
seek and while scrubbing backwards.

### 8.4 Triggers

Trigger detection keeps the v1 rules, which the review of Phases 1-4
settled:

| Frame | Records that fire |
| --- | --- |
| Forward, continuous | start in `(previous, t]` |
| Discontinuity (seek, loop, first frame) | start equal to `t` |
| Clip became active while playing | start in `[t - dt, t]`, not before the clip's start |
| Reverse or paused | none |

Offsets are exact and clamped to `[-dt, 0]`. With a `lead`, detection runs
at `t + lead`: the event fires `lead` before the record. This is the only
part of lookahead that reaches stateful nodes, and it needs no change in
them: a trigger with a 50 ms lead into the existing `Envelope` with a
50 ms attack peaks on the hit.

Event capacity per binding is a constant 64 today. It becomes a
constructor parameter, sized by the source from its number of event
requests. Drops are counted as now.

### 8.5 Responses

Envelope, approach and rate follow specification §6.6 to §6.8, and window
follows §6.5, parameter for parameter and curve for curve. A response
computed here equals the same recipe baked by the pipeline, up to
quantisation. The conformance tests assert this (§14).

For the envelope, the sampler visits only records that can contribute at
`t`: those starting in `[t + lead - attack - hold - decay, t + lead]`,
widened for musical durations by the largest conversion in range. The count is capped
(64 by default). Reaching the cap is counted and reported, not silent.

### 8.6 Which response to use

| Need | Use |
| --- | --- |
| Fixed shape, exact with overlapping events of different strengths | Source envelope, approach, rate or window request |
| A parameter driven by another signal (attack from a curve, length from a slider) | Timing request into a shaping node (§9.2) |
| A custom shape | Since or until into a `Curve` node |
| Sustain while a note or section lasts | `Active` into `Attack Release` |
| Existing stateful nodes that should anticipate | Trigger with a lead |
| The simplest possible graph, or another engine's basic reader | A `baked.*` stream through a Value request |

Shaping nodes see the previous and the next record only. That is exact
when envelopes of non-adjacent records cannot overlap, or when all
strengths are equal. Otherwise use the source envelope.

### 8.7 Clips, blending and several files

- **Clip range.** Proximity, response and trigger requests see only
  records inside the part of the file the clip plays. A ramp never leads
  to an event that will not happen.
- **Across clips.** A request does not see into the next clip on the
  track. Near the end of one song, `until next` reports the track length,
  not the first event of the following song. This is a known limit.
- **Blending.** Overlapping clips contribute by Timeline weight, as now.
  XAS nodes default the input's Combine by request type: `Blend` for
  values and responses, `Last` for positions, proximity and segment
  state, where a mixture of two songs' bar positions means nothing.
- **Clip-set changes are not discontinuities** (invariant 6). Requests
  hold no state, so nothing needs to reset.

## 9. Nodes

### 9.1 XAS nodes (`Sonosthesia.Signals.Xas.Editor`)

XAS nodes are source nodes: they compile to graph inputs whose names are
requests. Only connected output ports create inputs, so an unused port
costs nothing. Nodes with several outputs depend on spike S2; the fallback
is one node per measure with a Measure option.

| Node | Options | Outputs |
| --- | --- | --- |
| **XAS Value** | Signal, Mode, Element, Offset, Output type | Value |
| **XAS Window** | Signal, Width, Alignment, Shape, Statistic, Offset | Value |
| **XAS Events** | Stream, Channel, Label, Minimums, Value attribute, Unit, Lead | Trigger (event), Since, Until, Previous Value, Next Value, Count, Active |
| **XAS Segment** | Stream, Channel, Label, Value attribute, Unit, Lead | Active, Progress, Elapsed, Remaining, Value, Next Value, Previous Value, Index, Start (event), End (event) |
| **XAS Envelope** | Stream and filter, Attack, Hold, Decay, Lead, Rise, Fall, Scale By, Scale Range, Combine | Value |
| **XAS Approach** | Stream and filter, Length, Curve, Release | Value |
| **XAS Rate** | Stream and filter, Width, Alignment | Value |
| **XAS Musical Time** | | Pulse, Beat, Bar, Phrase and Section Position; Pulse and Beat Tempo |
| **XAS Metadata** | Key | Value |

Durations are text options (`40 ms`, `1/2 beat`, `4 bars`), validated at
import with an error on the node. The v1 preset nodes stay in their
`XAS/` menu entries; the new nodes go under `XAS 2/` until v1 is retired.

### 9.2 Generic nodes (`Sonosthesia.Signals`)

These work with any source. They are what makes timing inputs useful, and
they fill gaps the v2 signals expose. All but `Grid Trigger` and
`Event Gate` produce values that depend on the current inputs only, so
they are exact under scrubbing. Those two produce events, which follow
the usual rule: none on a seek or in reverse.

| Node | Inputs and options | Output | Use |
| --- | --- | --- | --- |
| **Ease** | In; Curve (the five recipe curves); Rise or Fall | Float | The same curves as the pipeline, so a graph shape matches a baked one |
| **Curve** | In, In Min, In Max; a curve asset sampled at import, as `Envelope` does | Float | Any shape from since, until or progress |
| **Ramp To** | Until, Length; Curve | Float, 0 rising to 1 as Until reaches 0 | Anticipation with a driven length |
| **Ramp From** | Since, Length; Curve | Float, 1 falling to 0 | Decay with a driven length |
| **Pulse Shape** | Since, Until, Attack, Hold, Decay, Previous Strength, Next Strength; Rise, Fall | Float | A full envelope from timing inputs, every time a port |
| **Fract**, **Floor**, **Modulo**, **Quantise** | In (and Step or Divisor) | Float | Phase within a bar, bar numbers, stepped values |
| **Phase** | Position, Rate, Offset | Float 0 to 1 | A cycle locked to beats or bars that follows tempo changes; feed `Sin` or `Curve` |
| **Grid Trigger** | Position, Division, Offset | Event, payload = step number | Events on a musical grid (sixteenths, triplets, every 2 bars) with sub-frame offsets |
| **Event Gate** | Trigger, Gate; Threshold | Event | Passes events while Gate is above Threshold: hits in the peak sections only |

`Grid Trigger` keeps the previous position as state. It fires for each
multiple of Division crossed on a forward, continuous frame, places each
event by linear interpolation within the frame, and fires nothing on a
reset. It replaces `Clock` wherever the grid should follow the music.

Existing nodes cover the rest: `Select N` and `Palette` for lookups by
section or chord index, `Polar` for wrapped phases, `Attack Release` and
`Smooth` after `Active`.

Each new operation follows the recipe in `Design.md` §15.1: opcode,
signature in `ControlOpSignatures.TryCreate`, executor case, node, tests.

## 10. Worked examples

1. **Kick punch that lands on the hit.** `XAS Envelope` (`drums.hits`,
   label `kick`, attack 40 ms, lead 40 ms, decay 300 ms ease-out, scale by
   `velocity`) into a scale slot.
2. **The same kicks, another response.** A second `XAS Envelope` with
   decay `1/2 beat` into a light intensity. Two requests, one stream.
3. **Build into a drop.** `XAS Approach` (`structure.drops`, length
   `4 bars`, ease-in, release `1 beat`) into bloom.
4. **The same, with the length on a Timeline curve.** `XAS Events`
   (`structure.drops`, unit bar) `Until` into `Ramp To`, whose `Length`
   comes from a Control Curve input.
5. **Section colours that blend early.** `XAS Segment`
   (`structure.sections`, value `cluster`, unit bar): `Value` and
   `Next Value` each into a `Palette`; `Remaining` into `Ramp To`
   (length 2) as the `Lerp` factor.
6. **Tempo-locked motion.** `XAS Musical Time` `Beat Position` into
   `Phase` (rate 0.5) into `Sin`.
7. **Sixteenth-note strobe in the peaks only.** `Grid Trigger` (beat
   position, division 0.25) into `Event Gate`, whose `Gate` is `Active`
   from `XAS Segment` (`structure.roles`, label `peak`), into `Envelope`.
8. **Smoothing without lag.** `XAS Window` (`mix.loudness`, 400 ms,
   centred, Gaussian).
9. **A camera that moves before the music does.** `XAS Value`
   (`director.tension`, offset `2 bars`).

Example 5 is the demo scene's centrepiece, with 1, 3 and 7 beside it.

## 11. Timeline track, clip and mixer

- **`Xas2Analysis`**: the imported asset (§12.1).
- **`Xas2Clip`**: a reference to an analysis. Clip caps `Blending`,
  `ClipIn` and `SpeedMultiplier`. Default duration is the file's.
- **`Xas2Track`**: bound to a `ControlSignalTarget`. Field: namespace.
- **`Xas2TrackMixerBehaviour : IControlRequestSource`**:
  - `Resolve` parses the claimed input names into requests and builds the
    schema. It allocates; it runs at setup only.
  - `ProcessFrame` advances a `ControlPlaybackTracker`, then for each
    active clip evaluates each resolved sampler at the clip's source time
    and writes it with the clip's weight, then submits the header. No
    allocation (invariant 2).
  - One `Xas2File` per analysis asset, shared by the clips of the mixer,
    as v1 shares readers.

Edit Mode preview, clocks and the frame lifecycle are as today.

## 12. Editor

### 12.1 Importer and asset

`Xas2Importer` (extension `.xas`) validates the file and produces an
`Xas2Analysis` holding the bytes, the catalogue summary and the preview
data. Import errors appear on the asset, not at play time. Changing the
file reimports it, which replaces the v1 staleness scan.

A v1 file is imported as an asset that says it is version 1 and points to
`XasAnalysisAsset`; it is never an error. Whether the importer can coexist
with the v1 files in `StreamingAssets` without double-including them in
builds is spike S4.

### 12.2 Inspectors

The analysis Inspector is a catalogue browser:

- Header: duration, sample rate, tool version, profile, licence mode,
  stems, source file.
- Signals: a searchable list of components and event streams, with unit,
  range, rate, dimension, record count, channels, labels and attributes.
  Each row can copy its name.
- Metadata: key, tempo and metre summaries, analysers with their licence
  class.
- Baked responses, each with its recipe.

The clip Inspector lists the requests of the bound target's graph against
the clip's file: which resolve, and which are missing and why.

### 12.3 Clip preview

Clips draw, from data prepared at import:

- section blocks, coloured by repetition letter, with the letter;
- bar lines when zoomed in far enough;
- the loudness curve, reusing the Phase 6 preview pyramid and renderer.

A display mode on the asset selects what is drawn, as in Phase 6. The
budget is the Phase 6 one: 0.2 ms per visible clip.

### 12.4 Picking signals in nodes

Signal, channel, label and attribute options should be dropdowns filled
from a reference analysis. Whether Graph Toolkit allows a custom control
for a node option is spike S5. The fallback is text options, the copy
buttons of §12.2 and validation: an `XAS Reference` node holds an analysis
asset for the graph, and nodes naming a signal it lacks get a warning.
Free text stays allowed in both cases, since a graph can play files that
differ from the reference.

## 13. Spikes (M0)

| Spike | Question | Gate |
| --- | --- | --- |
| S1 Request negotiation | Can `Resolve` run before `Remap` on bind, on `SetGraph` and on graph reimport in Edit Mode, with handles stable and no change for existing sources? | A test source claims two inputs by prefix and receives values through graph changes; all 43 core tests pass unchanged |
| S2 Source nodes with several outputs | Can one Graph Toolkit node compile to several graph inputs, creating inputs only for connected ports? | A node with three ports, two connected, compiles to two inputs. Otherwise: one node per measure |
| S3 Descriptor parsing | Which JSON route (§6.4) parses the largest real descriptor correctly, including `metadata` and `recipe`? | Parse under 5 ms, free-form parts intact. Otherwise the next option in the list |
| S4 Importer | Does a `.xas` scripted importer work with files up to 8 MB, coexist with v1 files in `StreamingAssets`, and avoid double inclusion in a build? | Import under 0.5 s per file; v1 scenes unchanged; build size checked. Otherwise: StreamingAssets path with an editor scan, as v1 |
| S5 Option pickers | Can a node option show a dropdown filled from an asset? | A node lists the reference analysis's signals. Otherwise: text plus validation (§12.4) |
| S6 Clip time and speed | Do the clip playable's time and speed give the source time and the conversion factor with `ClipIn` and `SpeedMultiplier`? | Source time matches a hand calculation at clip-in 3 s, speed 1.5 |
| S7 Cost | What do decoding and per-frame requests cost on the largest file? | Within the budgets of §16, or the budgets are revised with reasons |

## 14. Testing

| Area | Tests |
| --- | --- |
| Container | Header, descriptor and index validation; every rejection in specification §4; corrupt payload with CRC on; v1 file recognised |
| Conformance, basic | A fixture file and an expected-values file, both written by the pipeline: sample and normalise per interpolation and codec, events in a range, segment at a time |
| Conformance, full | Since and until in every unit; windows over the alignment, shape and statistic combinations; musical durations |
| Conformance, responses | For every `baked.*` stream in the fixture: compute the response from its `recipe` with `Xas2Ops` and compare with the stored stream, within its quantisation step. `difference` and `ratio` recipes are checked as arithmetic over two reader results |
| Requests | Name round trip; identical settings share an input; unknown signal, label and unit reported, not thrown |
| Source | Values equal direct reader calls; trigger windows for the four frame types of §8.4; lead; clip-in and speed; two clips blending; a missing signal leaves the input unavailable |
| Scrub exactness | For each request type: the value at `t` after a seek, after reverse scrubbing and during forward play is identical |
| Allocation | 300 frames through track, target and graph allocate 0 bytes |
| Nodes | Each new operation; frame-rate independence for `Grid Trigger`; `Pulse Shape` against the source envelope where they must agree |
| Scene | The demo scene stepped at 1/60 s against values computed from the reader |
| Regression | Every existing Control Signals assembly passes with unchanged counts |

The fixture is a small synthetic file built by the pipeline's test
synthesiser, so it is deterministic and holds no copyrighted audio. It
contains every codec and interpolation, a metre change, point and segment
streams with channels and labels, and at least one baked stream per recipe
operation. The pipeline gains a command that writes the expected values
with `XasFile` (§22). Real tracks are used for local smoke tests and cost
measurements only, and are not committed.

## 15. Milestones

### M0 - Spikes

Run S1 to S7. Record results in this document.

**Gate:** each spike passes or its fallback is adopted.

### M1 - Reader, basic level

`Xas2File`, `Xas2Catalogue`, decoding, sample, normalise, events and
segments. Fixture and expected values from the pipeline.

**Gate:** container and basic conformance tests pass. The reader assembly
has no new dependency.

### M2 - Reader, full level

Proximity, windows, musical durations, envelope, rate, approach, cursors.

**Gate:** full and response conformance tests pass. Scrub-exactness holds
at the reader level.

### M3 - Request contract and track

`IControlRequestSource`, request names, importer and asset, track, clip,
mixer with value, trigger and segment requests.

**Gate:** a test graph built from code plays values, events and section
state from the fixture; core tests unchanged; 0 bytes allocated.

### M4 - Time-aware requests

Proximity, previous and next values, count, active, window, envelope,
approach, rate, lead, offsets, musical units, clip-range rules.

**Gate:** source and scrub-exactness tests pass for every request type.

### M5 - Nodes

XAS nodes and the generic nodes, with `Manual.md` entries.

**Gate:** every worked example of §10 can be built in the graph window
and from code; node tests pass; generated graphs pass the layout rules.

### M6 - Editor

Inspectors, clip preview, signal picking and validation.

**Gate:** preview within budget; a missing signal is visible in the clip
Inspector and in the target's Problems.

### M7 - Demo, documentation, measurement

Demo scene and builder with scene tests; `Design.md`, `Manual.md`,
`AGENTS.md`; budgets measured.

**Gate:** the definition of done (§18).

## 16. Performance budgets

Targets for the largest measured file (7.7 MB), in the Editor. S7 gives
the first measurements.

| Item | Budget |
| --- | --- |
| Open: header, descriptor, index | 5 ms |
| Decode one bound stream | 2 ms |
| Resolve 32 requests against a file | 10 ms, once per clip |
| Per frame, 32 requests including 4 envelopes and 4 windows | 0.1 ms |
| Window, 8 bars wide | 0.02 ms per request |
| Managed allocation per frame | 0 bytes |
| Memory | File bytes plus decoded bound streams; under 2 × the file size |
| Clip preview | 0.2 ms per visible clip |

## 17. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Request names become a second language to maintain | Nodes are the only writers. One parser with round-trip tests. Keys mirror recipe parameter names |
| Graph Toolkit cannot do several outputs per source node or option dropdowns | Fallbacks defined in S2 and S5; neither blocks the runtime |
| Unity and Python results drift apart | Conformance fixtures regenerated by the pipeline; baked streams recomputed in tests |
| The specification changes while this is built | Pin the pipeline commit in the fixture's metadata; the importer reports the tool version |
| Many requests on dense material overflow event buffers | Capacity sized from the request count; drops counted and shown |
| Wide envelopes over dense events cost too much | Contribution range is bounded; cap with a visible counter; budget measured in S7 |
| Whole-stream decoding is wrong for very long files | The API hides the arrays; chunked decoding is later work |
| Users confuse source responses and shaping nodes | §8.6 goes into `Manual.md` as a decision table; examples for both |
| Importer changes how v1 files in StreamingAssets behave | S4 gate; the importer leaves v1 assets inert |
| Blended positions from two clips | `Last` as the default Combine for positions and state |

## 18. Definition of done

1. The reader passes the basic, full and response conformance tests.
2. A graph reaches any continuous component, event stream and segment
   stream of a v2 file by name, with no code.
3. Envelope, approach, rate and window responses are set per node, and
   two nodes on one signal give two independent responses.
4. Every request type gives identical values when played, scrubbed in
   either direction and sought.
5. Musical units work for durations, proximity and offsets, and follow
   tempo and metre changes in the fixture.
6. A baked stream plays through a Value request.
7. Steady-state evaluation allocates 0 bytes; budgets of §16 are measured
   and met or revised with reasons.
8. v1 scenes and all existing tests are unchanged.
9. Missing signals, labels and units are reported in Problems and in the
   clip Inspector, and never throw.
10. The demo scene exists with scene tests, and `Design.md`, `Manual.md`
    and `AGENTS.md` are updated.

## 19. Later work

- Chunk-bounded decoding for long files.
- Lookahead across clips on one track.
- Text consumers: a lyrics component fed from `vocals.lines` and
  `vocals.words` outside the graph.
- Wide values: spectrum and chroma as a texture or buffer slot.
- Pre-roll for stateful nodes after a seek.
- Timeline markers generated from sections and cues; aligning an XAS clip
  with its audio clip.
- A node created from a baked stream's recipe.
- Retiring v1, by presenting v1 files through the v2 track.
- Readers for other engines, checked with the same fixtures.

## 20. Results

Implemented 2026-12-10. Everything was run in the Unity 6000.6 Editor on
Windows, through the CLI against the open Editor.

### 20.1 What was built

| Milestone | Result | Where |
| --- | --- | --- |
| M0 Spikes | S1, S2, S3, S4 and S6 pass, S5 falls back, S7 measured (§20.2, §20.3) | |
| M1, M2 Reader | `Xas2File`, `Xas2Catalogue`, `Xas2Component`, `Xas2Events`, `Xas2EventView`, `Xas2EventFilter`, `Xas2Ops`, `Xas2Window`, `Xas2Envelope`, `Xas2Duration`, `Xas2JsonValue` | `Packages/com.sonosthesia.xas/Runtime/V2` |
| M3, M4 Requests and track | `IControlRequestSource`, `ControlRequestContext`, `ControlRequestName` (core); `Xas2Request`, `Xas2RequestSet`, `Xas2Sampler`, `Xas2Analysis`, `Xas2Track`, `Xas2Clip`, `Xas2TrackMixerBehaviour` | `Packages/com.sonosthesia.signals/Runtime/Core`, `Packages/com.sonosthesia.signals.xas/Runtime/V2` |
| M5 Nodes | Ten nodes under `XAS 2/` (Value, Window, Events, Segment, Envelope, Approach, Rate, Musical Time, Metadata, Reference) and twelve generic operations (Ease, Curve, Ramp To, Ramp From, Pulse Shape, Fract, Floor, Modulo, Quantise, Phase, Grid Trigger, Event Gate) | `Packages/com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs`, `Packages/com.sonosthesia.signals` |
| M6 Editor | `Xas2Importer` and its Inspector (catalogue browser with Copy buttons), clip Inspector with the request report, clip preview | `Packages/com.sonosthesia.signals.xas/Editor/V2` |
| M7 Demo and documents | `Assets/TestScenes/ControlSignalsPhase7/XasTimeAwareSignals.unity`, built by `Sonosthesia/Control Signals/Phase 7/Create XAS Time-Aware Signals Demo`, with four scene tests. `Design.md` §12.1 and §9.4, `Manual.md` §4 and §5.2, `AGENTS.md` | `Assets/Editor/ControlSignalsPhase7DemoBuilder.cs`, `Assets/Tests/EditMode/ControlSignalsPhase7SceneTests.cs` |

The demo plays the pipeline's conformance fixture, so it needs no audio
and no real track. It builds worked examples 1 (kick punch that lands on
the hit), 3 (build into a drop), 5 (section colours that blend into the
next section) and 7 (sixteenth-note strobe in peak sections only). The
node tests build and play all nine worked examples of §10 from code.

### 20.2 Spikes

| Spike | Outcome |
| --- | --- |
| S1 Request negotiation | **Pass.** `Resolve` runs before `Remap` on bind, on `SetGraph` and on graph reimport. Handles stay schema indices. The core tests that existed pass unchanged |
| S2 Several outputs per source node | **Pass.** One node compiles to one graph input per connected output port (`ControlSourceNode`). The one-node-per-measure fallback was not needed |
| S3 Descriptor parsing | **Pass**, first option: the bundled reader (`Xas2JsonValue`). The largest real descriptor (29.6 KB) parses in 2.6 to 3.4 ms with `metadata` intact. The reader assembly gains no dependency |
| S4 Importer | **Pass, with one part unchecked.** A 6.18 MiB file imports in 298 to 340 ms the first time and 194 to 236 ms again (gate 500 ms). Unity does not run scripted importers on files under `StreamingAssets`, so the version 1 files there stay as they were and version 1 scenes are unchanged. **Build size was not checked**: no player build was made |
| S5 Option pickers | **Fail; fallback adopted.** A Graph Toolkit node option cannot show a dropdown filled from an asset. Options are text, the analysis Inspector has a Copy button per signal, and the `XAS Reference` node gives import warnings for names its analysis lacks |
| S6 Clip time and speed | **Pass.** The clip playable's time is the source time with Timeline's clip-in and speed applied, checked against a hand calculation at clip-in 3 s and speed 1.5 |
| S7 Cost | Measured; two budgets revised (§20.3) |

### 20.3 Measurements

Largest version 2 file available locally: 6.18 MiB (6.48 MB), 247.7 s,
109 components, 26 event streams, 227 chunks. §16 assumed 7.7 MB. The
figures are from `Xas2CostMeasurements` (explicit tests, §20.6) and vary
from run to run on this machine, so most are ranges.

| Item | Budget | Measured | Verdict |
| --- | --- | --- | --- |
| Open: header, descriptor, index | 5 ms | 3.8 to 4.4 ms without checksums, 4.7 to 6.1 ms with | Met for the path that plays: the track opens without checksums, because the importer has already verified them. **Revised:** 5 ms without checksums, 8 ms with |
| Decode one bound stream | 2 ms | Median 0.06 to 0.08 ms. The widest stream (`mix.features`, 23,225 frames × 18 components) 9 to 27 ms. All 46 streams 41 to 74 ms | Met for all but the widest streams. **Revised:** 2 ms per 100,000 values, and 30 ms for the widest stream. Decoding is proportional to the values stored, and it happens once per file when the graph is built, not when a clip starts (§20.4) |
| Resolve 32 requests against a file | 10 ms, once per clip | 4.3 to 5.1 ms with the streams decoded; 16 to 28 ms including the first decode of the 6 streams they use | Met, read as excluding decode |
| Per frame, 32 requests including 4 envelopes and 4 windows | 0.1 ms | 15.4 µs | Met |
| Window, 8 bars wide | 0.02 ms | 22 µs (Gaussian, centred, `mix.loudness`) | 10% over. **Revised:** 0.03 ms. It was 62 to 72 µs before `Xas2Component.WeightedSum` and the cached weight tables; the frame budget above holds with four such windows |
| Managed allocation per frame | 0 bytes | 0 bytes | Met |
| Memory | Under 2 × the file | 1.35 × with 32 requests bound (6.18 MB file, 2.17 MB decoded). 2.0 × with every stream decoded | Met |
| Clip preview | 0.2 ms per visible clip | 55 to 69 µs at 1200 px | Met |

Cost per request per frame: Value 0.20 µs, Since 0.06, Until 0.07, Rate
0.22, Envelope 0.40, Window 1.73, Approach 1.75. The reader's own test
reports 1.6 to 1.8 µs per query averaged over 15 kinds of query. The
fixture (428 KB) imports in 53 to 102 ms.

### 20.4 Deviations from the plan

Requests and source:

- **Request grammar.** One `op` key selects the operation
  (`op=until`, `op=envelope`, ...); a plain value has none. The examples
  in §7.3 mixed `measure=` and `op=`. `mode=` is kept for raw, normalised
  and circle values.
- **`IControlRequestSource.EventCapacity`** was added to the contract of
  §7.2, so the binding's event queue is sized from the request count
  (16 per event request, at most 1024).
- **Files are matched when the graph is built**, not when a clip first
  becomes active (§7.4). On the first frame after a `Resolve`, the mixer
  binds the file of every clip of the track, playing or not. Decoding and
  Problems then land at a predictable moment instead of on the first
  frame of a clip.
- **Problems** go through a new `ControlSignalTarget.ReportProblem`, which
  drops duplicates, and to the clip for its Inspector. Nothing is logged
  per asset.
- **Envelopes are not capped** (§17). A request whose envelopes overlap
  more than 64 records at once gets a warning ("visits up to N records per
  frame") and is still computed exactly.
- **Checksums** are verified at import only.
- **Segment requests** (active, progress, elapsed, remaining, index) are
  accepted on any event stream, not only segment streams. Index is −1
  outside every segment.
- **Approach release** follows the build curve unless `releasecurve` is
  given.

Nodes:

- Every XAS 2 node has a **Source** option: the namespace of the track it
  reads (default `xas`).
- **XAS Value** has a Combine option. **XAS Window** has Element and
  Normalised options. Value outputs of the event nodes need the Value
  attribute option set.
- **Event Gate** ports are `In`, `Gate` and `Out`; the gate is read at the
  frame time, not at each event's time.
- **Quantise** has a Mode option (floor, round, ceiling). **Grid Trigger**
  has a "Maximum Per Frame" option.
- **Worked example 5** uses `Select N` over colour constants, not
  `Palette`.

Editor:

- **Version 1 files.** A version 1 file under `StreamingAssets` is not
  imported at all (Unity imports nothing there), so §12.1's inert asset
  appears only for a version 1 file placed elsewhere. The version 1
  Inspector is unchanged.
- **Preview.** The display mode is an importer setting, and the clip
  preview has its own renderer and data (`Xas2PreviewRenderer`,
  `Xas2PreviewData`) rather than reusing the Phase 6 classes, which are
  tied to the version 1 summary.
- **Clip Inspector.** The request report needs the Timeline window to be
  showing the clip's timeline, because that is where the bound target
  comes from.
- Timeline shows the track type as "Xas 2 Track".

### 20.5 Changes to existing code

Appended opcodes need no format change, so
`CompiledControlGraph.CurrentFormatVersion` is unchanged. Three fixes to
existing code came out of the demo and its tests:

- **`ControlGraphLayout.Apply`** rounded positions to the nearest even
  number on halves, which could shrink a 40-unit gap to 39. It now rounds
  halves up.
- **`ControlGraphLayout.ResolveWireCrossings`** looked for blocking nodes
  among all nodes, including bands already placed, whose coordinates could
  coincide with the local coordinates of the band being placed. It then
  moved nothing useful and left the real crossing. It now considers only
  the band being placed. `Check` still tests every node.
- **`UrpLitColorControlSlot.Write`** ignored writes in Edit Mode after a
  scene was reopened, because `OnEnable` had not run. It now initialises on
  first use. This also makes the colour in earlier demos follow scrubbing
  in a reopened scene.

The version 1 reader, track, nodes, fixture and demo scenes are unchanged.

### 20.6 Tests

| Assembly | Before | Now |
| --- | --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | 43 | 58 |
| `Sonosthesia.Signals.Tests.Spikes` | 4 | 4 |
| `Sonosthesia.Signals.Timeline.Tests.EditMode` | 11 | 11 |
| `Sonosthesia.Signals.Timeline.Tests.Spikes` | 4 | 4 |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 8 | 63, plus 2 explicit |
| `Sonosthesia.Xas.Tests.EditMode` | 4 | 45 |
| `Sonosthesia.ControlSignals.SceneTests` | 9 | 13 |
| `Sonosthesia.ModelImporter.Tests.EditMode` | 87 | 87 |
| `Sonosthesia.ProcGeo.Tests.EditMode` (regression) | 193, 14 failing | 193, 14 failing |

All pass except in the last row. Its 14 failures are in branch meshing
(`BranchMeshQualityTests`, `Phase6BranchGraphTests`) and one wall-clock
budget (`BranchPerformanceTests.Medium`): the count `AGENTS.md` recorded
on 2026-12-08, in a package this phase did not change. The 387 cases of the pipeline's expected-values file are checked
by `Xas2ConformanceTests`, and every `baked.*` stream of the fixture is
recomputed from its recipe.

After the phase, two tests were added to the scene tests
(`ControlNodeTooltipTests`: tooltips on every node, option and port, and
wide nodes for signal names; `Design.md` §15.6), which makes 15.

`Xas2CostMeasurements` holds the two explicit tests. They look for the
largest version 2 file in the folder named by `XAS2_MEASUREMENT_FOLDER`,
or in `music/` beside the repository, and report themselves ignored when
there is none. Run them with `--include-explicit true`; the figures are
logged in lines starting "XAS v2 cost:".

### 20.7 Not verified

- **No player build.** Build size and double inclusion (S4) are unchecked,
  and nothing was run outside the Editor.
- **Nothing was looked at.** The Inspectors, the clip preview and the
  generated graph in the Graph Toolkit window were built and read from
  code in tests, not seen on screen. The demo scene was stepped by tests,
  not watched.
- **Play Mode** was not entered. All tests are Edit Mode tests.
- **One Editor hang** during a domain reload, after a slow compile, was
  not explained. The log ended at "Begin MonoManager ReloadAssembly". It
  did not recur.
- **Real tracks** were used for the measurements only. No test asserts
  values on them.

## 21. Decisions to confirm

Each has a recommended answer; the plan above assumes it. None was
confirmed before the implementation, which follows the recommendation in
every row. For row 2, S4 passed except for the build-size check (§20.2).

| # | Question | Recommendation |
| --- | --- | --- |
| 1 | Lookahead computed by the source, with no future events in the graph (§2)? | Yes |
| 2 | `.xas` as an imported asset, not a StreamingAssets path (§12.1)? | Yes, if S4 passes |
| 3 | Keep v1 untouched this phase and retire it later? | Yes |
| 4 | Both source responses and shaping nodes (§8.6), or only one? | Both. They share the reader operations, and each covers a case the other cannot |
| 5 | Drop clip gain and v1's trim and speed fields in favour of Timeline's clip-in and speed? | Yes |
| 6 | A clip's requests see only the part of the file it plays (§8.7)? | Yes |
| 7 | Whole-stream decoding of bound streams, no chunk cache (§6.3)? | Yes |

## 22. Follow-ups in the audio pipeline

Small, and none blocks M0:

- A conformance fixture and an expected-values export written with
  `XasFile` (needed for M1).
- Specification §6.4 should list phrases and sections as units, as the
  reference reader already accepts them.
- The reference reader has no envelope, rate or approach methods; they
  exist only in the recipe path. Adding them would make the expected-values
  export cover responses directly.
- Publish or tag the pipeline commit the fixtures are built from.

Status on 2026-12-10: the first three are done and are in pipeline commit
`86c8cce`. `sonosthesia-audio conformance -o <folder>` writes the fixture
and the expected values, `XasFile` has `envelope`, `approach`, `rate` and
`span`, and `schemas/xas2.md` lists phrases and sections as units and has
a Conformance section. The fixture in
`Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures` was written at that
commit and records it. The commit is not tagged or published: a tag
publishes the pipeline to PyPI.
