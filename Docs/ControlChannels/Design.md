# Control Channels - Design

The architecture of Control Channels: what a channel is, how streams
live and end, how channels enter the signal graph, and why it is built
this way.

**Status: written on 2026-12-16. Nothing is built.** Every section
describes the design that the first three phase plans build. A section
marked **Not built (Phase N)** is built by that phase; a milestone that
builds part of it removes the mark from that part and corrects the text
against the code. Type and member names are proposals until then.

Related documents: [Overview](Overview.md), [Demos](Demos.md),
[Backlog](Backlog.md), the plans
[Phase 1](Phase1-StreamsAsLanes.md),
[Phase 2](Phase2-StrandsAndInteraction.md) and
[Phase 3](Phase3-ChannelWiresAndNotes.md), and the study this design
came from, [Done/Preliminary.md](Done/Preliminary.md) (a log: its review
of the 1.x code is the source of several rules here).

This section stands on Control Signals. Read its
[Design](../ControlSignals/Design.md) §5.4 (lanes), §7.3 (events), §9
(sources, request sources) and §10 (routes, route groups, slots) first.

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Terms](#2-terms)
3. [Packages and assemblies](#3-packages-and-assemblies)
4. [The data model](#4-the-data-model)
5. [The life cycle](#5-the-life-cycle)
6. [Time and the frame step](#6-time-and-the-frame-step)
7. [Writing and reading in code](#7-writing-and-reading-in-code)
8. [Names and the hub](#8-names-and-the-hub)
9. [Channels in the signal graph](#9-channels-in-the-signal-graph)
10. [Sources and the interaction layer](#10-sources-and-the-interaction-layer)
11. [Consumers](#11-consumers)
12. [The R3 adapter](#12-the-r3-adapter)
13. [Seeing what happens](#13-seeing-what-happens)
14. [Invariants](#14-invariants)
15. [Testing](#15-testing)
16. [How the 1.x features map](#16-how-the-1x-features-map)
17. [Known limits](#17-known-limits)
18. [Decisions and their reasons](#18-decisions-and-their-reasons)

## 1. Purpose and principles

A channel carries things that come and go at run time, each with an
identity and several values: the notes held on a keyboard, the fingers
on a surface, the collisions of a body. Sonosthesia 1.x modelled this
as a stream of streams (`IObservable` of `IObservable<T>`). Control
Signals 2.0 has static lanes and anonymous events, and cannot say "this
note, still held, with this pressure". Control Channels adds that.

```mermaid
flowchart LR
    subgraph Sources
        SQ[Sequencer]
        PT[Pointer]
        PH[Touch volumes,<br/>collisions]
        XR[Hands, controllers]
        MI[MIDI, MPE]
    end
    subgraph Hub[Channel Hub]
        CH[(Channels:<br/>N strands each)]
    end
    subgraph Target[Control Signal Target]
        CS[Channel Signals] --> G[Compiled graph,<br/>one lane per strand] --> R[Routes,<br/>route groups]
    end
    Sources -- "begin, set, end" --> CH
    CH -- "fields, gate, begin, end" --> CS
    R --> SL[Slots on N pooled objects]
    CH -- "listeners" --> CO[Code consumers:<br/>MIDI out, synth voices]
```

Principles:

- **A channel is a table, read once per frame.** Sources write
  commands when their callbacks fire. The channel applies them at one
  moment of the frame, so every reader sees the same state, and a
  reader that arrives late sees the streams in flight.
- **Fixed capacity.** A channel has N strands. What happens at stream
  N + 1 is a stated rule of the channel, and it is counted.
- **Strands are lanes.** Strand `k` of a channel is lane `k` of a graph
  wire. The mapping from a stream to what it drives is drawn once, in
  the existing graph, with the existing nodes.
- **Values are plain data.** A field is a number or a small vector.
  Scene objects are named by identifiers, never held as references, so
  a stream can be produced in a test with no scene.
- **One life cycle.** Begin, live, end with a reason, a tail, free.
  Only the channel changes the phase of a strand.
- **Nothing is lost silently.** A refused begin, a stolen strand and a
  cut tail are counted and shown. An end always applies.
- **Names, not object fields.** A source, a graph and a consumer each
  know a channel's name. A hub in the hierarchy resolves it.
- **The Control Signals invariants hold** wherever channels meet the
  graph ([`Unity/AGENTS.md`](../../Unity/AGENTS.md)): no allocation in
  steady state, strings resolved at setup, problems reported and not
  thrown.

## 2. Terms

| Term | Meaning |
| --- | --- |
| **Channel** | A named table of streams with a schema and a capacity |
| **Stream** | One thing that begins, changes and ends: a note, a touch, a collision. It has an identifier that is never reused |
| **Strand** | One of the N fixed places of a channel. A stream takes a free strand when it begins and keeps it until its tail is over. The owner chose the word on 2026-12-16, in place of "voice" (§18.4) |
| **Field** | A named, typed value of the schema. *Fixed* fields are set when the stream begins; *changing* fields may be set while it lives; *final* fields are set when it ends |
| **Tail** | The time after the end of a stream during which its strand stays addressable, so that a fade or a release can finish |
| **Hub** | The component that declares the channels of a part of the hierarchy and resolves their names |

"Channel" has three other meanings in this repository: a named curve of
a Control Curve clip, a per-vertex value in `com.sonosthesia.procgeo`,
and the *Channel* option of the XAS onset nodes. MIDI adds a fourth.
Here the word is kept for the section and the table; code says
`ControlChannel`, in the namespace `Sonosthesia.Channels`, and MIDI's
own channels are always written "MIDI channel".

## 3. Packages and assemblies

**Not built.** The owner decided on 2026-12-16 that the core is a
package of its own that depends on Control Signals, and that
interaction for touch, pointer, XR and others goes in extension
packages (§18.3).

```mermaid
flowchart TB
    SIG[com.sonosthesia.signals]
    CH[com.sonosthesia.channels<br/>Phase 1]
    INT[com.sonosthesia.channels.interaction<br/>Phase 1: pointer, collisions<br/>Phase 2: endpoints, gates, touch]
    R3P[com.sonosthesia.channels.r3<br/>Phase 2, optional]
    XRP[com.sonosthesia.channels.xr<br/>Phase 2]
    MID[com.sonosthesia.channels.midi<br/>Phase 3]
    IS[Input System]
    R3[R3, from NuGet and git]
    XRH[XR packages]
    RT[jp.keijiro.rtmidi]
    CH --> SIG
    INT --> CH
    INT -.-> IS
    R3P --> CH
    R3P --> R3
    XRP --> INT
    XRP --> XRH
    MID --> CH
    MID --> RT
```

| Package | Assemblies | Contents | Phase |
| --- | --- | --- | --- |
| `com.sonosthesia.channels` | `Sonosthesia.Channels.Runtime`, `.Editor`, `.Tests.EditMode` | Schema, table, writer, life cycle, hub, *Channel Signals*, the graph nodes, the sequencer source, the strand pool, Inspectors | 1 |
| `com.sonosthesia.channels.interaction` | `Sonosthesia.Channels.Interaction.Runtime` (physics), `.Pointer` (its own assembly, the only one that needs the Input System), `.Editor`, tests | Pointer and collision sources (Phase 1); endpoints, layers, gates, groups, touch volumes (Phase 2) | 1, 2 |
| `com.sonosthesia.channels.r3` | `Sonosthesia.Channels.R3`, tests | A channel as `Observable<ChannelStream>` and a writer fed by observables | 2 |
| `com.sonosthesia.channels.xr` | `Sonosthesia.Channels.XR`, tests | Hands and controllers as touch actors; hand fields; a hand-shape gate | 2 |
| `com.sonosthesia.channels.midi` | `Sonosthesia.Channels.Midi`, tests | Note and MPE sources, MIDI and MPE output | 3 |

Rules:

- Every package is at the version of the others (2.0.0) and is listed
  in `testables` of `Unity/Packages/manifest.json`.
- The core depends on `com.sonosthesia.signals` and on nothing else.
  It names no Input System, physics, XR, R3 or MIDI type.
- Nothing in `com.sonosthesia.signals` depends on a channels package.
  Phases 2 and 3 change the signals packages (§9.2, §9.3); those
  changes are general features of the graph that name no channel type.
- Scenes are under `Unity/Assets/Scenes/ControlChannels/PhaseN`, their
  builders under `Unity/Assets/Editor/ControlChannels`, scripts that
  only a scene uses under `Unity/Assets/Scenes/ControlChannels/Demos`,
  and scene tests under `Unity/Assets/Tests/ControlChannels`.

## 4. The data model

**Not built (Phase 1).**

```mermaid
classDiagram
    direction LR
    class ControlChannelHub {
        <<MonoBehaviour>>
        +TryFind(from, name, out channel) bool
        +EnsureStepped()
        +Problems
    }
    class ControlChannel {
        +Name
        +Schema ChannelSchema
        +Capacity int
        +Strands ReadOnlySpan~StrandState~
        +Values(strand) ReadOnlySpan~float~
        +Begun ReadOnlySpan~StrandEvent~
        +Ended ReadOnlySpan~StrandEvent~
        +Counters ChannelCounters
        +CreateWriter() ChannelWriter
        +AddListener(IChannelListener)
        +Step(time)
    }
    class ChannelSchema {
        +Name
        +FieldCount int
        +Width int
        +GetHandle(name) ChannelFieldHandle
    }
    class ChannelField {
        <<struct>>
        Name
        ValueType int
        Mode Fixed, Changing, Final
        Offset, Width int
    }
    class StrandState {
        <<struct>>
        StreamId Id, Parent
        StrandPhase Phase
        double BeginTime, EndTime
        StreamEndReason EndReason
        int Generation
    }
    class ChannelWriter {
        <<struct>>
        +Begin(timeOffset, parent) StreamId
        +Set(id, field, value)
        +End(id, reason, timeOffset)
        +EndAll(reason)
    }
    class IChannelListener {
        <<interface>>
        +OnBegin(channel, strand)
        +OnEnd(channel, strand, reason)
        +OnFree(channel, strand)
    }
    ControlChannelHub o-- ControlChannel : declares
    ControlChannel --> ChannelSchema
    ChannelSchema o-- ChannelField
    ControlChannel o-- StrandState : N
    ControlChannel ..> ChannelWriter
    ControlChannel ..> IChannelListener
```

### 4.1 Schema and fields

A schema is an ordered list of fields. Each field has a name, a value
type from the Control Signals registry (`ControlValueTypes`: float,
Vector2, Vector3, Quaternion, Color, or a registered type), and a mode.

| Mode | Set | Example |
| --- | --- | --- |
| Fixed | In the frame the stream begins. Later writes are ignored and counted | The pitch of a note; where a touch started |
| Changing | At any time while the stream lives. The last value written in a frame is the value of that frame | Pressure; the position of a finger |
| Final | When the stream ends. It reads as the type's default before | Release velocity |

The split replaces the static and dynamic extractors of 1.x, and makes
part of the declaration a rule that the 1.x MIDI sink could only check
at run time.

A schema is made once, in code, and registered by name
(`ChannelSchemas`), as value types are. The standard schemas:

| Schema | Fixed | Changing | Final | Phase |
| --- | --- | --- | --- | --- |
| `pointer` | `source`, `pointer`, `startPosition` (Vector2), `startWorld` (Vector3) | `position` (Vector2), `world` (Vector3), `speed`, `pressure` | | 1 |
| `collision` | `source`, `actor`, `point` (Vector3), `normal` (Vector3), `impulse`, `speed` | `relativeVelocity` (Vector3), `force` | | 1 |
| `touch` | `source`, `actor`, `startPosition` (Vector3) | `position`, `velocity` (Vector3), `speed`, `distance`, `twist`, `pinch`, `curl`, `grip` | | 2 |
| `note` | `pitch`, `velocity`, `midiChannel` | `pressure`, `slide`, `bend` | `releaseVelocity` | 3 |

A project adds its own with `ChannelSchema.Create`. The names `gate`,
`active`, `age`, `release`, `begin`, `end`, `count`, `refused`,
`stolen`, `begun` and `ended` belong to the channel (§9.1) and a field
may not use them. A
channel name holds letters, digits, `_` and `-`, and no dot.

Fields that name scene objects (`source`, `actor`, `pointer`) hold
identifiers, as floats. A registry turns an identifier into an object
for the consumers that need one (§10.2).

### 4.2 The table

A channel of capacity N and schema width W owns, allocated once:

- N strand states (`StrandState`);
- two blocks of N × W floats: the values readers see, and the values
  sources are writing for the next step;
- a list of pending begins, each with a row of W floats for its
  initial values, and a list of pending ends;
- the events of the current frame: `Begun` and `Ended`, each entry a
  strand, a time offset and, for an end, the reason;
- counters (§5.3).

A stream identifier (`StreamId`) is a serial number that the channel
issues at `Begin` and never issues again. A derived stream carries its
parent's identifier (`Parent`), which 1.x lost.

## 5. The life cycle

**Not built (Phase 1).**

```mermaid
stateDiagram-v2
    [*] --> Pending : Begin (identifier issued)
    Pending --> Live : step, a strand is found
    Pending --> [*] : step, refused (counted)
    Live --> Live : Set
    Live --> Released : End (time, reason)
    Released --> Free : the tail is over
    Released --> Free : the strand is taken (tail cut, counted)
    Live --> Free : stolen (end with reason Stolen)
    Free --> [*]
```

### 5.1 Phases and reasons

A strand is `Free`, `Live` or `Released`. Only `ControlChannel.Step`
changes it.

| End reason | When |
| --- | --- |
| `Released` | The source ended the stream normally |
| `Killed` | Something else ended it: a kill zone, code |
| `Gated` | A gate that was open at the begin closed (Phase 2) |
| `TimedOut` | The source's own limit on the length of a stream |
| `Stolen` | The channel gave the strand to a newer stream |
| `SourceLost` | The source was disabled or destroyed |
| `Reset` | The channel or its hub was cleared |

A consumer can therefore tell a release from a steal, which 1.x could
not, and a final value from an update.

### 5.2 Admission

At a begin, the channel looks for a strand in this order:

1. the `Free` strand that has been free the longest;
2. the `Released` strand that was released first (its tail is cut);
3. by the channel's policy: `Refuse` (1.x *Block*), `StealOldest`
   (1.x *Switch*), or `StealLowest` with a ranking field (the quietest
   note).

A stolen stream ends with the reason `Stolen` at the time of the begin
that took its strand. Writes to a stream that was refused or stolen are
ignored; a source can ask whether a stream is still live.

### 5.3 Counters

Per channel, since the last reset and for the current frame: begun,
ended, refused, stolen, tails cut, fixed-field writes ignored, begins
dropped because the pending list was full. They are in the Inspector
(§13), and `refused` and `stolen` are also signals (§9.1).

### 5.4 Tails

A channel has a tail length in seconds (0 by default). A strand stays
`Released` for that long after its end; its fields keep their last
values, with the final fields set. A consumer in code may lengthen the
tail of one strand before it expires (`ExtendTail`), for a release
whose length depends on how the stream ended. This replaces the
`Observable.Timer` that each 1.x affordance started for its own
release.

### 5.5 No stuck stream

- The pending list holds a bounded number of begins. A begin that does
  not fit is dropped and counted, and its identifier never becomes
  live. An end needs no room in that list: there is one place for it
  per strand and per pending begin.
- A source ends its streams when it is disabled (`EndAll` with
  `SourceLost`). A writer that is dropped without doing so is found by
  the channel when its owner is destroyed.
- Clearing a channel or disabling its hub ends every stream with
  `Reset`.

## 6. Time and the frame step

**Not built (Phase 1).**

```mermaid
sequenceDiagram
    participant S as Sources (Update, FixedUpdate, input callbacks)
    participant C as Channel
    participant H as Hub (LateUpdate, order 900)
    participant T as Target (LateUpdate, order 1000)
    participant K as Slots and listeners
    S->>C: Begin / Set / End, stamped with the hub's time
    H->>C: Step(frame time)
    Note over C: free the strands whose tail is over<br/>apply begins and ends in time order<br/>copy the written values<br/>fill Begun and Ended
    C->>K: listeners: OnFree, OnEnd, OnBegin
    T->>C: Channel Signals: Contribute
    C->>T: one value per field and strand, begin and end events
    T->>T: evaluate the compiled graph once
    T->>K: routes and route groups write slots
```

- **Commands carry a time.** A command is stamped with the hub's clock
  when it is issued, plus an optional offset (≤ 0) when the source
  knows better. Inside `FixedUpdate` Unity's time is the fixed time,
  so a physics source is stamped with the time of its physics step
  with no work of its own. At the step, the stamp becomes an offset
  relative to the frame time, as for any Control Signals event (§7.3
  there).
- **Sets collapse, begins and ends do not.** Several writes of one
  field in a frame leave the last value. Begins and ends keep their
  times and are applied in time order (ties in arrival order).
- **One step per frame.** The hub steps its channels in `LateUpdate`
  at execution order 900, before targets (1000). A reader that comes
  first makes the step happen (`EnsureStepped`); the step never runs
  twice in a frame.
- **The clock** is the hub's: game time by default, unscaled time as an
  option, and a manual time for tests. Table code never reads
  `UnityEngine.Time`.
- **Live channels do not scrub** (owner, 2026-12-16). A channel does
  not follow a Timeline. When the target's clock is a Timeline, a
  channel still contributes its current state each evaluation.
- **Edit Mode.** Channels are declared and their names resolve, so
  problems show while authoring. No source runs, every strand is free,
  and every channel signal is unavailable (its type's default).
- **Code that reads a table** does so in a listener or after the step
  (`LateUpdate` after order 900). In `Update` it sees the last frame.

## 7. Writing and reading in code

**Not built (Phase 1).**

```csharp
// Setup: names become handles once.
ControlChannel channel = hub.Find(transform, "pad");          // or TryFind
ChannelWriter writer = channel.CreateWriter(owner: this);
ChannelFieldHandle pressure = channel.Schema.GetHandle("pressure");

// A source, in any callback on the main thread.
StreamId id = writer.Begin();
writer.Set(id, pitch, 60f);          // a fixed field: taken in the frame of the begin
writer.Set(id, pressure, 0.4f);      // every frame, or when it changes
writer.End(id, StreamEndReason.Released);

// A consumer that polls, after the step.
ReadOnlySpan<StrandState> strands = channel.Strands;
ReadOnlySpan<float> values = channel.Values(strand);          // W floats, by field offset

// A consumer that is told.
channel.AddListener(this);                                    // IChannelListener
```

- `Begin` returns the identifier at once; the strand is found at the
  step. Values set before that step are the stream's initial values.
- `Set<T>` exists for the multi-component types.
- Listeners are called from the step, in the order the commands were
  applied: `OnFree` for the strands whose tail ended, then each `OnEnd`
  and `OnBegin` in time order. This is the 1.x `AffordanceController`
  (`Setup`, `Update`, `Teardown`) with one definition of the life
  cycle: `OnBegin` is the setup, the consumer's own per-frame code
  reads `Values`, and `OnFree` is the teardown, which may come after
  `OnEnd` by the length of the tail.
- Nothing here allocates after setup.
- Writers are for the main thread. A source fed from another thread
  (MIDI) hands its messages over through its own queue (§10.5).

## 8. Names and the hub

**Not built (Phase 1).** The owner chose a hub scoped by the hierarchy
on 2026-12-16 (§18.5).

A **Channel Hub** (`ControlChannelHub`) sits on a root object. It
holds a list of channel declarations, one row each:

| Property | Meaning |
| --- | --- |
| Name | The channel's name in this hub |
| Schema | The name of a registered schema |
| Strands | Capacity, 1 to 64 |
| When full | `Refuse`, `Steal Oldest` or `Steal Lowest` with a field |
| Tail | Seconds a strand stays released |

The channels of a scope are therefore in one Inspector, with their live
state (§13). A channel exists as soon as its hub is asked for it,
whether or not the hub has been enabled yet, so the order in which
objects are enabled does not change what a lookup finds.

**Resolution.** A component asks for a name from its own transform:

1. the nearest hub on the transform or above it that declares the
   name;
2. failing that, the hub marked *Scene default* in the component's
   scene (at most one per scene).

A prefab that holds a hub, its sources and its consumers carries its
wiring with it. Two instances do not meet, because each resolves to its
own hub.

**Problems.** A name that does not resolve is reported once, on the
component that asked and on the hub it reached, with the names that
were available. A schema that does not fit (a field that is missing or
of another type) is reported the same way. Nothing throws, and the
other channels go on working. A hub that appears or disappears later
raises a version number; components that resolved names check it each
frame (one integer) and resolve again.

No component of this section has a serialized reference to a channel,
a source or a consumer. Routes on a Control Signal Target remain the
one table of object references, as in Control Signals.

## 9. Channels in the signal graph

The owner asked for one phase per level (2026-12-16). Each level stands
on the one before.

### 9.1 Level 1: strands as lanes

**Not built (Phase 1).** No change to `com.sonosthesia.signals`.

**The component.** *Channel Signals* (`ChannelSignals`) sits beside a
`ControlSignalTarget` and binds to it. It is a request source
(`IControlRequestSource`, Control Signals Design §9.4) and a pull
source (`IControlFrameContributor`). When the target resolves, it
claims every graph input in the namespace `channel`, finds each channel
through the hub scope of its own transform, and checks the field, the
kind and the type. Each evaluation it makes sure the hub has stepped,
then writes one value per claimed entry and the frame's events.

**Request names.**
`channel:<channel>.<signal>[;strand=<k>][;payload=<field>]`

| Signal | Kind, type | Per strand | Value |
| --- | --- | --- | --- |
| a field of the schema | continuous, the field's type | yes | The field's value while the strand is live or released. Unavailable while it is free |
| `gate` | continuous float | yes | 1 while live, otherwise 0 |
| `active` | continuous float | yes | 1 while live or released, otherwise 0 |
| `age` | continuous float | yes | Seconds since the begin |
| `release` | continuous float | yes | Seconds since the end while released, otherwise 0 |
| `begin` | event float | yes | One event at the stream's time. The payload is 1, or the field named by `payload` |
| `end` | event float | yes | One event at the end's time. The payload is the reason's number, or the field named by `payload` |
| `count` | continuous float | no | The number of live streams |
| `refused`, `stolen` | continuous float | no | Totals since the last reset |
| `begun`, `ended` | event float | no | Every begin and end of the channel; the payload is the strand |

**The nodes** (category *Channels*, derived from `ControlSourceNode`,
as the XAS 2 nodes are):

- **Channel Strands**: options *Channel* (a name), *Schema* (a
  registered schema name), *Strands* (1 to 64) and *Begin Payload*.
  One output port per field of the schema, and `Gate`, `Active`,
  `Age`, `Release`, `Begin`, `End`. Each connected port carries one
  lane per strand, keyed `0` to `Strands − 1`, and writes one request
  per lane. A port nothing is connected to costs nothing.
- **Channel Count**: `Count`, `Refused`, `Stolen`, `Begun`, `Ended`
  for a channel.

Every node after *Channel Strands* runs once per strand, because the
builder copies it per lane (Control Signals Design §5.4). With what
exists, this gives:

| Need | How | 1.x |
| --- | --- | --- |
| A mapping per stream | Draw the chain once | Configuration assets, extractors |
| A value held from the start | A fixed field; or *Sample And Hold* triggered by `Begin` | Static extractor |
| A value relative to the start | The field minus its held value | `DragAffordance` |
| A shape per stream | *Envelope* triggered by `Begin` | *Pulse* envelope |
| Many streams as one signal | *Reduce Lanes* (sum, max, mean); `Count` | `Trigger` accumulation, `ChannelCountSignal` |
| One object per stream | An output named with `{i}` and a route group over N pooled objects (§11.2) | `ChannelInstantiator` |
| A burst per stream | `Begin` to an event slot | `VFXEventAffordance` |

**A strand that is taken over in one frame.** When a strand is stolen,
its lanes carry an `end` and a `begin` in the same frame and `gate`
stays at 1. A consumer that must restart reads `begin`.

**What Level 1 does not give** is in §17: state that carries over from
one stream to the next on the same strand, a sustained envelope, and
any operation that makes or moves streams.

### 9.2 Level 2: strands in the builder

**Not built (Phase 2).** These are changes to
`com.sonosthesia.signals`, each a general feature that names no
channel type.

- **Strand reset.** A stateful operation (a filter, a hold, a
  counter) on lane `k` starts afresh when a new stream takes strand
  `k`. A source node may name, per lane, an event input that resets
  the lane; the builder records it on each stateful operation of that
  lane, and the executor clears the operation's state when the event
  is present, as it does for the whole graph on a discontinuity.
  *Channel Strands* names `begin`. A graph that uses no reset compiles
  to the same data as before, apart from the format version.
- **Gate Envelope.** A new operation: attack and decay when its gate
  rises, sustain while it stays up, release when it falls. This is the
  1.x *Hold* envelope, and "sustain held by an open gate" of the
  Control Signals backlog.
- **One Euro.** A new operation: the adaptive low-pass filter that 1.x
  offered on every interactive envelope, for hand and pointer values.
- **Idle strands.** The copies of a free strand still run. Phase 1
  measures the cost; Phase 2 decides from that number whether to build
  a skip or leave the item in the backlog.

### 9.3 Level 3: channel wires

**Not built (Phase 3).** The Phase 3 plan starts with the spikes that
this design depends on. What is fixed here is the shape.

- **A channel is one wire in the editor.** A port type of its own
  carries a channel: its schema and its strand count. *Channel*
  (in), *Channel Field* (a field, `Gate` or `Begin` as lanes),
  *Channel Out* (fields, a gate and events back into a channel). The
  editor lowers a channel wire to the lanes of Level 1, so the
  executor still sees floats.
- **Operations that make or move streams run on tables**, beside the
  executor: *Limit*, *Admit*, *Merge*, *Split*, *Delay*, *Arpeggio*.
  Each produces a **derived channel** in the hub, with strands of its
  own, visible like any other. The float register file carries no
  identity, and these operations are about identity (§18.9).
- **Channel Out** writes a channel from graph outputs. The target
  gains an **output claim**, the mirror of a request source: a bound
  component claims outputs by namespace and reads them after each
  evaluation, with no route and no object per strand.
- **Order of a frame.** Source channels step; derived channels step in
  dependency order; targets evaluate; channels written by a graph step
  when their target has evaluated. A channel that is asked for early
  pulls what it depends on. A cycle is reported as a problem.

## 10. Sources and the interaction layer

### 10.1 The source contract

A source is any code that holds a `ChannelWriter`. The rules it
follows:

1. It names its channel and resolves it through the hub (§8).
2. It computes **raw fields** at capture time and applies no mapping.
   The graph maps. This is principle 2 of Control Signals.
3. It ends its streams when it is disabled.
4. It takes its input through a small provider interface (pointers,
   hand poses, MIDI messages), with a scripted provider for tests, so
   that no test needs a device.

### 10.2 Endpoints

**Not built (Phase 2).** The 1.x model of a *source* and an *actor*,
each with layers, a domain and gates, is kept as an idea.

- An **endpoint** is a component on a scene object that takes part in
  interaction. It has an identifier (a small integer given at run
  time), a set of layers (a 32-bit mask of the section's own, with no
  XR type) and a domain (a name).
- A stream names its two endpoints in the fields `source` and `actor`.
  A registry turns an identifier into the endpoint, for a consumer
  that needs a transform (a drag line).
- "The streams of this actor" is a filter on one channel, not a second
  push as in 1.x.

### 10.3 Admission in the interaction layer

**Not built (Phase 2).**

- **Gates** decide whether a stream may begin: layers and domains
  match, the direction of approach, the shape of a hand. A gate marked
  *continuous* is checked again every frame and ends the stream with
  `Gated` when it closes. In 1.x an affordance gate ran once.
- **Groups** limit the number of concurrent streams across several
  sources, along the hierarchy. Each group applies its own limit and
  its own rule; in 1.x a child's rule was applied to its ancestors.
- **Kill zones** end the streams of the actors that enter them, with
  `Killed`.

### 10.4 The sources

| Source | Package | Streams | Phase |
| --- | --- | --- | --- |
| Sequencer | core | An authored list of streams with times, lengths and values, looped or once. Deterministic: it is the test source | 1 |
| Pointer | interaction | One per pointer on a pad (a collider seen by a camera, or a screen rectangle). Mouse, pen and touch screen through the Input System | 1 |
| Collision | interaction | One per pair of colliding bodies, ended when they part or after a maximum length | 1 |
| Touch | interaction | One per actor inside a source's trigger volume, with the raw fields of the `touch` schema | 2 |
| Hands and controllers | xr | Touch actors on fingertips, palms and controllers, with `pinch`, `curl` and `grip` | 2 |
| MIDI notes, MPE | midi | One per held note; MPE folds slide, pressure and bend of the note's MIDI channel into the stream | 3 |

### 10.5 MIDI

**Not built (Phase 3).** Messages arrive on a thread of the MIDI
library. The package queues them with their arrival time and writes
them into the channel on the main thread. A note-off ends the stream
with its release velocity as a final field, where 1.x sent it as one
more value and its sink logged an error.

## 11. Consumers

### 11.1 Slots, through routes

Everything Control Signals can drive, a strand can drive: transforms,
materials, lights, text, rigid bodies, particle bursts, wind, and the
deformers of `com.sonosthesia.procgeo`. Nothing of this section is
involved; the graph's outputs are ordinary.

### 11.2 One object per stream

**Not built (Phase 1).** A **Strand Pool** makes N copies of a prefab
as children of its object, at edit time, so that a route group
(*Children*) finds them when the target rebuilds. Each copy carries
whatever slot components the prefab has, and a **Strand Presence**
slot that shows the copy while `active` is 1. Copy `k` is strand `k`.
This is the 1.x `ChannelInstantiator`, with the release handled by the
channel's tail.

### 11.3 Listeners in code

A consumer that needs a begin with its exact time, or an object per
stream that a slot cannot express, implements `IChannelListener`
(§7).

### 11.4 MIDI and MPE output

**Not built (Phase 3).** A listener: note-on at the begin, pressure,
slide and bend when their fields change, note-off with the release
velocity at the end, and every note ended when the component is
disabled. For MPE the strand index is the member channel, so a channel
that feeds an MPE zone has at most 15 strands.

### 11.5 The sound engine

Not planned in the first three phases. The owner stated on 2026-12-16
that Sound will depend on Control Signals by the time channels drive
its voices; a strand then maps to a voice handle, a changing field to
a per-voice offset, and a begin's offset to a sample frame
([Backlog](Backlog.md)).

## 12. The R3 adapter

**Not built (Phase 2).** Optional (owner, 2026-12-16). The package
`com.sonosthesia.channels.r3` presents a channel in the 1.x shape for
code that wants it:

```csharp
Observable<ChannelStream> streams = channel.ObserveStreams();   // streams in flight first, then new ones
// ChannelStream: Id, Parent, Strand, Values, Updated (once per frame while live), Ended (the reason), Freed
```

and lets a pipeline write: an `Observable` of begins whose inner
observables set fields and complete.

- A stream is always hot and always has a current value, so the number
  of subscribers does not change behaviour, and a subscriber that
  arrives late receives the streams in flight. These were the open
  points of the 1.x model.
- It is for the edge: gesture logic, one-off temporal rules. It
  allocates per stream and per operator, so it is never in the path of
  the signal graph.
- No other package depends on it. Code in an interaction package that
  wants R3 lives in an assembly that compiles only when R3 is present.

## 13. Seeing what happens

**Not built (Phase 1).** The hub's Inspector shows, per channel, one
row per strand: phase, stream identifier, age, the fields, the end
reason, and the channel's counters. In Play Mode it follows the table.
The *Channel Signals* Inspector lists the claimed requests and their
problems. 1.x had a button that logged the number of streams.

## 14. Invariants

Breaking one of these is a defect even if tests pass. They apply to
every channels package, with the eight Control Signals invariants
wherever a channel meets a target.

1. **Fields are plain data.** No field, command or event holds a
   reference to an object.
2. **No allocation in steady state.** Writer calls, the step, listener
   dispatch and `Contribute` allocate nothing after setup.
3. **Strings resolve at setup.** Channel and field names become
   handles when a component binds or a hub changes, never per frame.
4. **Only the step changes a strand's phase**, once per frame, and
   readers see one consistent table.
5. **Order of enabling changes nothing.** A consumer enabled after a
   stream began sees it.
6. **No stuck stream, nothing lost silently.** An end always applies;
   a disabled source ends its streams; every refusal, steal and cut
   tail is counted.
7. **Problems are reported, not thrown**, on the hub and on the
   target, and one bad name does not disable the others.
8. **Dependencies point at the core.** The core depends only on
   Control Signals; no input, physics, XR, MIDI or R3 type appears in
   it.
9. **Time comes from the hub's clock.** Table code never reads
   `UnityEngine.Time`; a test steps with explicit times.

## 15. Testing

1.x had no test in any package. Here:

- **The table is tested as data**: commands in, strand states, values
  and events out, with explicit times and no scene. Every rule of §5
  and §6 has a test, and every defect of the 1.x review that the model
  is meant to prevent has one named after it.
- **Frame-rate independence**: the same commands stepped at 30 and at
  120 frames per second give the same events at the same times.
- **Order of enabling**: hub, source and target enabled in every
  order give the same result.
- **Allocation** is measured with the profiler counter *GC Allocated
  In Frame* (`ProfilerRecorder`). `GC.GetAllocatedBytesForCurrentThread`
  returns 0 in this Editor whatever is allocated (Reactive Geometry
  [Design](../ReactiveGeometry/Design.md) §13.1), so a test built on
  it proves nothing.
- **Sources are tested through scripted providers**; devices are for
  the owner's checks.
- **Every demo scene has a builder and a scene test**, as in Control
  Signals.

## 16. How the 1.x features map

Where each part of the 1.x packages goes. "Graph" means existing
nodes, with no code of this section.

| 1.x | 2.0 | Phase |
| --- | --- | --- |
| `Channel<T>`, `ScriptableChannel<T>`, `IChannel<T>` | `ControlChannel` with a schema, declared on a hub | 1 |
| `ChannelDriver<T>` | `ChannelWriter` | 1 |
| `ChannelSequencer` | Channel Sequencer | 1 |
| `PointerSource`, `PointerEvent` | Pointer source, `pointer` schema | 1 |
| `CollideSource`, `CollideEvent` | Collision source, `collision` schema | 1 |
| `ChannelInstantiator`, `IStreamHandler` | Strand Pool, Strand Presence, route groups, the tail | 1 |
| `Trigger` accumulation, `ChannelCountSignal` | *Reduce Lanes*; `count` | 1 |
| `TriggerAffordance`, `PeakAffordance`, `SchedulerAffordance` | Graph | 1 |
| Static and dynamic extractors, processors | Fixed and changing fields, then graph | 1 |
| `InteractiveEnvelopeSettings`: *Bypass*, *Pulse* | The field itself; *Envelope* on `Begin` | 1 |
| `VFXEventAffordance`, `SpawnChannelVFXEvent` | `Begin` to an event slot (particle bursts). A Visual Effect Graph slot is in the Control Signals backlog | 1 |
| `InteractiveEnvelopeSettings`: *Hold*; One Euro filter | *Gate Envelope*; *One Euro* | 2 |
| `InteractionEndpoint`, layers, domains | Endpoints (§10.2) | 2 |
| `InteractionGate`, `InteractionAffordanceGate`, `InteractionLayerMatch` | Gates (§10.3) | 2 |
| `TouchNode`: *Max Concurrent*, *Block*, *Switch* | Channel capacity and policy; groups | 1, 2 |
| `ZoneTouchStreamKiller` | Kill zone | 2 |
| `TouchSource`, `TouchActor`, `TouchEvent` | Touch source and actors, `touch` schema | 2 |
| XR hands in `com.sonosthesia.interaction` | `com.sonosthesia.channels.xr` | 2 |
| `TorqueAffordance` | Graph to `RigidbodyControlSlot` | 2 |
| `DragAffordance`, `PointerDragAffordance` | A pooled line between `startWorld` and `world`, or between the endpoints | 1, 2 |
| `MeshNoiseAffordance`, `PathNoiseAffordance` | Graph to the deformer slots of `com.sonosthesia.procgeo` | 2 |
| `InteractionAffordance`, `AffordanceController` | The graph; `IChannelListener` for code | 1 |
| `ChannelAffordance` (`MIDINoteAffordance`, `MPENoteAffordance`), configurations | Graph between two channels: *Channel*, the mapping, *Channel Out* | 3 |
| `ChannelLink`, `LinkMapper` (`MIDISpawnChannelLink`) | Graph between two channels | 3 |
| `ChannelMerger`, `ChannelDispatcher` | *Merge*, *Split* | 3 |
| `ScheduledArpeggiator` and its modulators, followers, terminators | *Arpeggio*, with the parent kept | 3 |
| `Aftertoucher` | Graph, per lane | 3 |
| `MIDINote`, `MPENote`, note sources and sinks | `note` schema, MIDI and MPE sources and outputs | 3 |
| `SpawnPayload`, spawn sequencer | A schema of the project's own, the sequencer, a Strand Pool | 3 |
| `FMODEmitterAffordance`, `FMODPlayAffordance` | Not ported: the sound engine replaces FMOD (§11.5) | |
| `sculpt`, `visualflow` (depend on channels in 1.x) | Not read by the study. To review ([Backlog](Backlog.md)) | |
| `InterfaceReference` links, `GetComponent` conventions | Names and the hub | 1 |

## 17. Known limits

What the design does not do. Work that would lift a limit is in the
[Backlog](Backlog.md).

- **At most 64 strands**, the limit of lanes, and the count is fixed
  while the scene runs.
- **Each strand is a copy of the chain.** 16 strands through 10 nodes
  are 160 operations per frame, live or not, until §9.2 decides
  otherwise.
- **At Level 1, state carries over** from one stream to the next on a
  strand: a *Smooth* glides from the last stream's value. Phase 2
  lifts this.
- **A field has one value per frame.** A consumer cannot see two
  updates of a field within a frame. Begins and ends keep their times.
- **Live channels do not scrub or record.**
- **Physics slots act at the next physics step**, as in Control
  Signals, so an impulse from a `begin` lands up to one step late.
- **MIDI output is sent at the frame**, not at the event's time within
  it.
- **Names are text.** Graph Toolkit cannot fill a dropdown from the
  hub or the schema registry (Control Signals Design §18.11), so a
  channel and a schema are typed in the node, and checked when the
  target resolves.

## 18. Decisions and their reasons

Each entry gives the decision, the reason and what was rejected.
"Study" is [Done/Preliminary.md](Done/Preliminary.md).

### 18.1 A table of strands, not a stream of streams

- **Decision** (owner, 2026-12-16). The core is a table of strands
  updated once per frame, with no third-party dependency. R3 is an
  optional adapter on top of it.
- **Reason.** The table is the 2.0 design applied once more: flat
  floats, handles, no allocation, bounded work, counted drops. Strands
  become lanes with no change to the signals core, and a strand index
  maps to a synthesizer voice or an MPE member channel. A late reader
  sees the streams in flight because the table is state.
- **Rejected.** `Observable<Observable<T>>` on R3 as the core (study
  §7): it allocates per stream and per operator, a graph cannot be
  compiled to it as data, and the core R3 library comes from NuGet,
  which a `package.json` cannot declare.

### 18.2 A fixed number of strands

- **Decision** (owner, 2026-12-16). Capacity is fixed per channel.
- **Reason.** It is what makes lanes work, and what a synthesizer and
  MPE impose anyway. The rule at capacity becomes visible and counted,
  where 1.x had no limit except in its MPE sink, which leaked.

### 18.3 A package of its own, and extension packages

- **Decision** (owner, 2026-12-16). The core is
  `com.sonosthesia.channels`, depending on `com.sonosthesia.signals`;
  it may be merged into signals later if the split becomes cumbersome.
  Interaction for touch, pointer, XR and others goes in extension
  packages, which may depend on the R3 adapter.
- **Reason.** In 1.x `interaction` depended on ten Sonosthesia packages
  and on XR, and `touch` on fourteen (study §3.3).
- **Proposed by the planner, not confirmed:** five packages (§3), with
  pointer, collisions and touch in one interaction package split by
  assembly; no interaction package depends on R3 (§12).

### 18.4 The word "strand"

- **Decision** (owner, 2026-12-16). The study said "voice"; the owner
  found it too tied to sound and synthesizers and chose "strand" from
  four proposals (lane, strand, row, seat).
- **Reason.** A strand has no other meaning in the repository. On a
  graph wire a strand is a lane, and the documents say so where the
  two meet.

### 18.5 Names through a hub in the hierarchy

- **Decision** (owner, 2026-12-16), from three options: a hub scoped
  by the hierarchy, the Control Signal Target as the hub, or assets as
  names.
- **Reason.** Prefabs carry their wiring and nothing is dragged. An
  asset as a name is an object field again, which is what
  `ScriptableChannel` was.
- **Cost.** Names are text. A name that does not resolve must be
  reported clearly, with the names that exist (§8).

### 18.6 Live channels do not scrub

- **Decision** (owner, 2026-12-16).
- **Reason.** A keyboard or a hand has nothing to scrub. A file of
  notes is another kind of source, a function of the time, and is in
  the backlog.

### 18.7 One graph level per phase, with ports in each

- **Decision** (owner, 2026-12-16). Levels 1, 2 and 3 of §9 are one
  phase each, and each phase also ports a group of 1.x features so
  that it ends with demo scenes. Pointer, physics touch and
  collisions, MIDI and MPE, and XR hands and controllers are all
  inside the first three phases.

### 18.8 Sets collapse, begins and ends keep their time

- **Proposed by the planner, not confirmed.**
- **Reason.** Nothing planned needs two values of a field within a
  frame: the graph evaluates once per frame, MIDI output at 60 Hz is
  finer than a controller's own rate, and the sound engine's streams
  ramp from one frame's value to the next. Not queueing sets removes
  the largest queue and the one overflow that could not be handled
  well.
- **Rejected.** A log of every update (study §8.1). It can be added
  beside the table if a consumer needs it.

### 18.9 Operations on streams run on tables, beside the executor

- **Proposed by the planner, not confirmed. Phase 3 tests it first.**
- **Reason.** Limit, merge and arpeggio decide which stream is on
  which strand. The executor's registers are floats with no identity,
  and its operations have fixed, small port lists. A derived channel
  in the hub is also visible in the same Inspector as its inputs.
- **Rejected.** A third signal kind inside the executor (study
  §10.1). It changes the compiled format, the executor and every
  place that switches on the kind.

### 18.10 Sound

- **Decision** (owner, 2026-12-16). "Sound will have a dependency on
  Signals by the time we get there." Channels do not wait for Sound
  Phase 4 and do not shape it; the consumer that drives the engine's
  voices is planned when that dependency exists.

### 18.11 What the 1.x review showed

The study's §3 is the source of these rules, each a defect or a gap of
1.x that the model must make impossible:

| 1.x | Rule here |
| --- | --- |
| Hot or cold streams; one run per subscriber | The table is state; sets collapse; one step (§6) |
| Streams in flight not replayed | Invariant 5 |
| Values that hold scene objects | Invariant 1 |
| No time on values | Commands carry a time (§6) |
| The end has no data of its own | End reasons and final fields (§5.1, §4.1) |
| A release timer in every consumer | The tail (§5.4) |
| Derived streams lose their origin | `Parent` (§4.2) |
| A subclass per pairing of a payload with a component | One channel type, schemas as data |
| Leaked subscriptions, notes that stick, a pool never released | Invariant 6, and no subscription in the core |
| No test | §15 |
