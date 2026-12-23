# Control Channels - Design

The architecture of Control Channels: what a channel is, how streams
live and end, how channels are shaped and consumed, where they meet
Control Signals, and why it is built this way.

**Status: rewritten on 2026-12-16, the day the section started;
phases 1 and 2 built the same day, Phase 3 on 2026-12-17, Phase 6
(contact detail) on 2026-12-19, Phase 7 (pitched contacts) on
2026-12-20.** The first
design of that day made each strand a lane of the Control Signals
graph. The owner replaced it the same day: channels and signals are
separate, and meet only in a bridge package (§20.2). Every section
describes the design that the phase plans build. What Phase 1 built
(the core package and the interaction package's pointer and collision
sources: §3 to §8, the Phase 1 rows of §10.4, §11.1, §11.2, §15, §17,
the costs of §20.14), what Phase 2 built (the operations of §9 and
their part of §6 and §15; the bridge of §12; the costs of §20.15) and
what Phase 3 built (endpoints, gates, groups and touch in §10.2 to
§10.4, hands and controllers in §10.4, the R3 adapter of §13; §20.16
to §20.19) describe the code as it is, as does what Phase 6 built
(the fields of §4.1 and §10.4 marked *since Phase 6*, the contact
profile, the hold of a collision, §20.20 to §20.22) and what Phase 7
built (the pitched schemas of §4.1, *Pitched contacts* in §10.4,
§20.23). A section marked **Not built (Phase N)** is built by that phase; a
milestone that builds part of it removes the mark from that part and
corrects the text against the code. Type and member names in those
sections are proposals until then.

Related documents: [Overview](Overview.md), [Demos](Demos.md),
[Backlog](Backlog.md), the plans
[Phase 1](Done/Phase1-ChannelCore.md),
[Phase 2](Done/Phase2-OperationsAndSignalsBridge.md) and
[Phase 3](Done/Phase3-InteractionAndR3.md) and
[Phase 6](Done/Phase6-ContactDetail.md) and
[Phase 7](Done/Phase7-PitchedContacts.md), and the study this design came
from, [Done/Preliminary.md](Done/Preliminary.md) (a log: its review of
the 1.x code is the source of several rules here; its central idea,
strands as lanes, is the one the owner set aside).

Only §12 needs Control Signals. For it, read that section's
[Design](../ControlSignals/Design.md) §9 (sources, request sources)
and §10 (the target, slots).

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Terms](#2-terms)
3. [Packages and assemblies](#3-packages-and-assemblies)
4. [The data model](#4-the-data-model)
5. [The life cycle](#5-the-life-cycle)
6. [Time and the frame step](#6-time-and-the-frame-step)
7. [Writing and reading in code](#7-writing-and-reading-in-code)
8. [Names and the hub](#8-names-and-the-hub)
9. [Operations on channels](#9-operations-on-channels)
10. [Sources and the interaction layer](#10-sources-and-the-interaction-layer)
11. [Consumers](#11-consumers)
12. [The bridge to Control Signals](#12-the-bridge-to-control-signals)
13. [The R3 adapter](#13-the-r3-adapter)
14. [A graph for channels](#14-a-graph-for-channels)
15. [Seeing what happens](#15-seeing-what-happens)
16. [Invariants](#16-invariants)
17. [Testing](#17-testing)
18. [How the 1.x features map](#18-how-the-1x-features-map)
19. [Known limits](#19-known-limits)
20. [Decisions and their reasons](#20-decisions-and-their-reasons)

## 1. Purpose and principles

A channel carries things that come and go at run time, each with an
identity and several values: the notes held on a keyboard, the fingers
on a surface, the collisions of a body. Sonosthesia 1.x modelled this
as a stream of streams (`IObservable` of `IObservable<T>`). Control
Channels is that idea built again, as a library of its own.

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
        CH[(Channels:<br/>strands that grow)]
        OP[Operations:<br/>map, envelope, smooth,<br/>merge, split]
        CH --> OP --> CH
    end
    Sources -- "begin, set, end" --> CH
    CH --> HD[Stream handlers:<br/>one pooled object per stream]
    CH --> LI[Listeners in code:<br/>MIDI out, synth voices]
    CH --> RX[R3 adapter<br/>optional]
    CH --> BR[Bridge<br/>optional]
    BR --> SG[Control Signals:<br/>targets, graphs, slots]
```

Principles:

- **Channels stand alone.** The core depends on no other Sonosthesia
  package, and Control Signals is never changed for channels. A signal
  is static: it is there for the whole life of its graph. A stream is
  not: it is created and it ends. Each library has the concepts,
  operators and tools that fit its own case. They meet in one optional
  bridge package that neither core knows (§12).
- **Channels are declared, streams are dynamic.** The channels of a
  scene are rows of a hub. The streams of a channel come and go, and
  the table that holds them grows as they need, up to a maximum that
  the channel states. Storage that was allocated is kept and reused.
- **A channel is a table, read once per frame.** Sources write
  commands when their callbacks fire. The channel applies them at one
  moment of the frame, so every reader sees the same state, and a
  reader that arrives late sees the streams in flight.
- **Work follows the streams that exist.** Readers walk the strands in
  use, so a channel that may hold a thousand streams and holds three
  costs three.
- **Operators know what a stream is.** State belongs to a stream and
  starts with it. A release is the tail of the stream. An operation
  that decides which streams exist works on streams, with their
  identity, not on values that happen to share an index.
- **Values are plain data.** A field is a number or a small vector.
  Scene objects are named by identifiers, never held as references, so
  a stream can be produced in a test with no scene.
- **One life cycle.** Begin, live, end with a reason, a tail, free.
  Only the channel changes the phase of a strand.
- **Nothing is lost silently.** A refused begin, a stolen strand and a
  cut tail are counted and shown. An end always applies.
- **Names, not object fields.** A source, an operation and a consumer
  each know a channel's name. A hub in the hierarchy resolves it.
- **The discipline of 2.0.** No allocation in steady state, strings
  resolved at setup, problems reported and not thrown, time from a
  clock that a test can set (§16).

## 2. Terms

| Term | Meaning |
| --- | --- |
| **Channel** | A named table of streams with a schema, declared on a hub |
| **Stream** | One thing that begins, changes and ends: a note, a touch, a collision. It has an identifier that is never reused |
| **Strand** | One place of a channel's table. A stream takes a free strand when it begins and keeps it until its tail is over. The table gains strands as streams need them. The owner chose the word on 2026-12-16, in place of "voice" (§20.8) |
| **Field** | A named, typed value of the schema. *Fixed* fields are set when the stream begins; *changing* fields may be set while it lives; *final* fields are set when it ends |
| **Tail** | The time after the end of a stream during which its strand stays addressable, so that a fade or a release can finish |
| **Hub** | The component that declares the channels of a part of the hierarchy and resolves their names |
| **Operation** | A component that reads channels and writes another channel of the same hub, inside the hub's step (§9) |
| **Derived channel** | A channel that an operation writes. It is declared on the hub like any other |
| **Handler** | A component on a pooled object that is given one stream for as long as it lasts (§11.1) |
| **Bridge** | The package `com.sonosthesia.channels.signals`, the one place where channels and Control Signals meet (§12) |

"Channel" has three other meanings in this repository: a named curve of
a Control Curve clip, a per-vertex value in `com.sonosthesia.procgeo`,
and the *Channel* option of the XAS onset nodes. MIDI adds a fourth.
Here the word is kept for the section and the table; code says
`ControlChannel`, in the namespace `Sonosthesia.Channels`, and MIDI's
own channels are always written "MIDI channel".

## 3. Packages and assemblies

The owner decided on 2026-12-16 that the core is a package of its own
with no dependency on Control Signals, that the two meet in a bridge
package, that R3 is an optional adapter, and that interaction for
touch, pointer, XR and others goes in extension packages (§20.2,
§20.4). **Phase 1 built** `com.sonosthesia.channels` and the Phase 1
part of `com.sonosthesia.channels.interaction`. Phase 2 built
`com.sonosthesia.channels.signals` (*Channel Signals*, *Stream
Signals*, their nodes). Phase 3 built `com.sonosthesia.channels.r3`
(§13), `com.sonosthesia.channels.xr` (§10.4) and the rest of the
interaction package (endpoints, gates, groups, kill zones, touch). `com.sonosthesia.channels.midi` is **Not built**.

```mermaid
flowchart TB
    CH[com.sonosthesia.channels<br/>Phase 1: table, hub, handlers<br/>Phase 2: operations]
    INT[com.sonosthesia.channels.interaction<br/>Phase 1: pointer, collisions<br/>Phase 3: endpoints, gates, touch]
    BR[com.sonosthesia.channels.signals<br/>Phase 2, the bridge, optional]
    R3P[com.sonosthesia.channels.r3<br/>Phase 3, optional]
    XRP[com.sonosthesia.channels.xr<br/>Phase 3]
    MID[com.sonosthesia.channels.midi<br/>Phase 4]
    SIG[com.sonosthesia.signals<br/>not changed]
    IS[Input System]
    R3[R3, from NuGet and git]
    XRH[XR packages]
    RT[jp.keijiro.rtmidi]
    INT --> CH
    INT -.-> IS
    BR --> CH
    BR --> SIG
    R3P --> CH
    R3P --> R3
    XRP --> INT
    XRP --> XRH
    MID --> CH
    MID --> RT
```

| Package | Assemblies | Contents | Phase |
| --- | --- | --- | --- |
| `com.sonosthesia.channels` | `Sonosthesia.Channels.Runtime` (`Runtime/Core`: the table, with no Unity component; `Runtime/Unity`: hub, binding, pool, sequencer; `Runtime/Operations`: the operations of §9), `.Editor` (the hub's and the operations' Inspectors), `.Tests.EditMode`, `.Tests.Runtime` (handlers that the tests put on pooled objects: a component must live in a runtime assembly to be added) | Schema, table, writer, life cycle, hub, listeners, stream handlers and the stream pool, the sequencer source, the hub's Inspector (Phase 1); operations (Phase 2) | 1, 2 |
| `com.sonosthesia.channels.interaction` | `Sonosthesia.Channels.Interaction.Runtime` (the pointer source, the scripted provider, the collision source), `.Pointer` (the Input System provider; its own assembly, the only one that names the Input System, compiled only when that package is present), `.Tests.EditMode` (with the Input System's test fixture; since Phase 3 also the endpoint, touch, gate and group tests, through `TouchRig`), `.Tests.PlayMode` (physics), `.Tests.Runtime` (Phase 3: `CountingGate`, a gate for tests, which must be in a runtime assembly to be added), `.Editor` (Phase 3: the layer mask's drawer). Phase 3 added `Runtime/Endpoints` (endpoints, layers, gates, groups, kill zones; since Phase 6 `ContactProfile`, since Phase 7 `ContactPitch`) and `Runtime/Touch` (the touch source and actor, the overlap test) | Pointer and collision sources (Phase 1); endpoints, layers, gates, groups, kill zones, touch volumes (Phase 3); the profile of a contact (Phase 6); the pitch of a target (Phase 7) | 1, 3, 6, 7 |
| `com.sonosthesia.channels.signals` | `Sonosthesia.Channels.Signals.Runtime` (*Channel Signals*, *Stream Signals*, `ChannelRequestNames`), `.Editor` (*Channel Summary*, *Channel Strands*, *Stream*), `.Tests.EditMode`, `.Tests.Spikes` (the four spikes of Phase 2, kept as a record, §12.5) | The bridge: *Channel Signals*, *Stream Signals*, and their nodes for the Control Signals graph | 2 |
| `com.sonosthesia.channels.r3` | `Sonosthesia.Channels.R3` (namespace `Sonosthesia.Channels.Reactive`: `ChannelObservables`, `ChannelStream`), `.Tests.EditMode`, `.Tests.Spikes` (the M1 spike, kept as a record). All three compile only when `com.cysharp.r3` is present | A channel as `Observable<ChannelStream>` and a writer fed by observables (§13) | 3 |
| `com.sonosthesia.channels.xr` | `Sonosthesia.Channels.XR` (the provider interfaces and hand state, the scripted providers, `XRControllerPoseProvider` over Unity's XR input devices, `HandTouchActors`, `ControllerTouchActor`, `HandShapeGate`), `.Hands` (`XRHandsPoseProvider`; its own assembly, the only one that names XR Hands, compiled only when `com.unity.xr.hands` is present), `.Tests.EditMode` (scripted providers only), `.Tests.PlayMode` (XR is not running after entering Play Mode) | Hands and controllers as touch actors, with `pinch`, `curl` and `grip`; a hand-shape gate (§10.4) | 3 |
| `com.sonosthesia.channels.midi` | `Sonosthesia.Channels.Midi`, tests | Note and MPE sources, MIDI and MPE output | 4 |

Rules:

- Every package is at the version of the others (2.0.0) and is listed
  in `testables` of `Unity/Packages/manifest.json`.
- **The core depends on no Sonosthesia package** and on no package
  beyond Unity's own modules. It names no Control Signals, Input
  System, physics, XR, R3 or MIDI type.
- **`com.sonosthesia.channels.signals` is the only package that
  depends on both channels and signals.** What every assembly and
  package may refer to is one table for the whole project,
  `DependencyTable` in `com.sonosthesia.testing`; `DependencyTests`
  there reads the assembly definitions, the `package.json` files and the
  compiled assemblies against it, and says why a channels assembly other
  than the bridge may refer to no other section.
- **`com.sonosthesia.channels.r3` is the only package that refers to
  R3** (Phase 3, D2). The same test checks it on the definitions, the
  `package.json` files and the references the compiled assemblies
  hold (§13).
- **XR is installed and does not start** (Phase 3, D6). OpenXR is set
  up for the desktop target only, with *Initialize XR on Startup* off;
  the Android target has no XR settings. No test needs a device: the
  tests use the scripted providers, and a Play Mode test checks that
  no XR display or input subsystem runs (§20.17).
- **Nothing in `com.sonosthesia.signals*` is changed for this
  section**, in any phase. The bridge uses that library's public API
  as it finds it. What the bridge would need and does not find is
  written in [Backlog](Backlog.md) §8 for the owner, and the bridge
  goes without.
- Scenes are under `Unity/Assets/Scenes/ControlChannels/PhaseN`, their
  builders under `Unity/Assets/Editor/ControlChannels`, scripts that
  only a scene uses under `Unity/Assets/Scenes/ControlChannels/Demos`,
  and scene tests under `Unity/Assets/Tests/ControlChannels`. A scene
  may use any package; a package may not.

## 4. The data model

Built in Phase 1 (`Runtime/Core`), except the `touch` and `note`
schemas.

```mermaid
classDiagram
    direction LR
    class ControlChannelHub {
        <<MonoBehaviour>>
        +TryFind(from, name, out channel, out hub) bool
        +EnsureStepped()
        +StepManual(time)
        +Problems
    }
    class ControlChannel {
        +Name
        +Schema ChannelSchema
        +Capacity int
        +MaximumCapacity int
        +Strands ReadOnlySpan~StrandState~
        +ActiveStrands ReadOnlySpan~int~
        +Values(strand) ReadOnlySpan~float~
        +Begun ReadOnlySpan~StrandEvent~
        +Ended ReadOnlySpan~StrandEvent~
        +Counters ChannelCounters
        +CreateWriter(owner) ChannelWriter
        +AddListener(IChannelListener)
        +Reserve(strands)
        +Step(time)
    }
    class ChannelSchema {
        +Name
        +Fields ReadOnlySpan~ChannelField~
        +Width int
        +GetHandle(name) ChannelFieldHandle
        +TryExtend(schema, text, out extended, out error) bool
    }
    class ChannelField {
        <<struct>>
        Name
        ChannelFieldType Type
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
        +OnStepped(channel)
        +OnCapacityChanged(channel, capacity)
    }
    ControlChannelHub o-- ControlChannel : declares
    ControlChannel --> ChannelSchema
    ChannelSchema o-- ChannelField
    ControlChannel o-- StrandState : grows
    ControlChannel ..> ChannelWriter
    ControlChannel ..> IChannelListener
```

### 4.1 Schema and fields

A schema is an ordered list of fields. Each field has a name, a type
and a mode.

The types are the section's own (`ChannelFieldType`), since the core
knows no other library:

| Type | Floats | Note |
| --- | --- | --- |
| `Float` | 1 | |
| `Vector2` | 2 | |
| `Vector3` | 3 | |
| `Quaternion` | 4 | |
| `Color` | 4 | |
| `Id` | 1 | An identifier of a scene object or of anything else, a whole number held exactly (up to 16,777,216) |

Every value of a stream is a row of floats. The bridge maps these
types to the value types of Control Signals (§12); the core does not
know that it does.

| Mode | Set | Example |
| --- | --- | --- |
| Fixed | In the frame the stream begins. Later writes are ignored and counted | The pitch of a note; where a touch started |
| Changing | At any time while the stream lives, and during its tail by whoever writes the channel: an operation goes on writing its output's changing fields every step until the strand is freed (an envelope's release). The last value written in a frame is the value of that frame | Pressure; the position of a finger |
| Final | When the stream ends. It reads as the type's default before | Release velocity |

The split replaces the static and dynamic extractors of 1.x, and makes
part of the declaration a rule that the 1.x MIDI sink could only check
at run time.

A schema is made once, in code, and registered by name
(`ChannelSchemas`). The standard schemas:

| Schema | Fixed | Changing | Final | Phase |
| --- | --- | --- | --- | --- |
| `empty` | | | | 1. No field: a hub row adds what it needs (`pitch:fixed, level`). The scenes of Phase 1 declare their sequenced channels this way |
| `pointer` | `source`, `pointer` (Id), `startPosition` (Vector2), `startWorld` (Vector3) | `position` (Vector2), `world` (Vector3), `speed`, `pressure` | | 1 |
| `collision` | `source`, `actor` (Id), `point` (Vector3), `normal` (Vector3), `impulse`, `speed`; since Phase 6 `incidence`, `approachSpeed`, `grazeSpeed`, `tangent` (Vector3), `mass`, `momentum`, `sourceSharpness`, `sourceHardness`, `actorSharpness`, `actorHardness` | `relativeVelocity` (Vector3), `force`; since Phase 6 `contacts`, `slideSpeed`, `slide`, `twistRate`, `twist` | since Phase 6 `partSpeed` | 1, 6. 14 floats before Phase 6, 32 since. The fields of Phase 6 and their units: §10.4 |
| `touch` | `source`, `actor` (Id), `startPosition` (Vector3); since Phase 6 `incidence`, `approachSpeed`, `grazeSpeed`, `mass`, `momentum`, `sourceSharpness`, `sourceHardness`, `actorSharpness`, `actorHardness` | `position`, `velocity` (Vector3), `speed`, `distance`, `twist`, `pinch`, `curl`, `grip`; since Phase 6 `depth`, `normal` (Vector3), `slideSpeed`, `slide`, `rotation` (Quaternion), `twistRate` | since Phase 6 `partSpeed` | 3, 6. 17 floats before Phase 6, 38 since. In the touch volume's frame: its position and rotation without its scale, so metres, metres per second and degrees (§10.4). `pinch`, `curl` and `grip` are 0 for an actor that is not a hand (D4) |
| `pitchedPointer`, `pitchedCollision`, `pitchedTouch` | the plain schema's, then `pitch` | the plain schema's | the plain schema's | 7. `pointer`, `collision` and `touch`, every field in its order and at its place in the row, then a fixed float `pitch`, last: the note number of the stream's **target** (the pad, the body that carries the collision source, the touch volume), fractions allowed. Built from the plain schema (`ChannelSchemas.Pitched`), so a field added to a plain schema later is in its pitched schema too. As `Link/Specs/Channels.md` §2 specifies them. The sources write `pitch` (§10.4, *Pitched contacts*) |
| `note` | `pitch`, `velocity`, `midiChannel` | `pressure`, `slide`, `bend` | `releaseVelocity` | 4 |

Phase 6 added its fields after those that were there, so every
earlier field keeps its place in the row, its name, its type and its
meaning. A source writes the fields of Phase 6 only when its channel's
schema has them: a schema registered by a project with the earlier
fields only (under another name) gets exactly the writes it got before
(tested for both sources). The cost of the wider rows is in §20.22.

A project adds its own with `ChannelSchema.Create`. A hub row may also
add fields to a registered schema without code (§8), which is how a
derived channel gets the field an operation writes.

Every stream also has **built-in values**, which are not fields and
cost no storage: `gate` (1 while live), `active` (1 while live or
released), `age` (seconds since the begin) and `release` (seconds
since the end, 0 before). Operations, handlers and the bridge read
them by these names. A field may not use them, nor `begin`, `end`,
`count`, `refused`, `stolen`, `begun` or `ended`, which name a
channel's events and counters wherever a channel is read by name. A
channel name holds letters, digits, `_` and `-`, and no dot.

Fields that name scene objects (`source`, `actor`) hold identifiers.
Since Phase 3 (M3) they are the identifiers of **endpoints** (§10.2):
the pointer, collision and touch sources write the identifier of the
enabled `InteractionEndpoint` on the object or above it, and 0 where
there is none, and `InteractionEndpoints.TryGet` turns one back into
the endpoint. An endpoint's identifier is a small whole number issued
at its first use and never issued again in the session. An instance
identifier is not used: it can be larger than a float holds exactly.
`pointer` is the provider's own number for the pointer.

### 4.2 The table

A channel of capacity N and schema width W owns:

- N strand states (`StrandState`);
- two blocks of N × W floats: the values readers see, and the values
  sources are writing for the next step;
- the list of strands in use (`ActiveStrands`: live or released, in
  strand order), which every reader walks in place of the whole table;
- a list of pending begins, each with a row of W floats for its
  initial values, and a list of pending ends;
- the events of the current frame: `Begun` and `Ended`, each entry a
  strand, a time offset and, for an end, the reason;
- counters (§5.3).

A stream identifier (`StreamId`) is a serial number that the channel
issues at `Begin` and never issues again. A derived stream carries its
parent's identifier (`Parent`), which 1.x lost.

### 4.3 Growth

The owner asked on 2026-12-16 for a table that grows, keeps what it
allocated, and has a high maximum (§20.3).

- A channel is declared with an **initial** number of strands (16 by
  default) and a **maximum** (1024 by default; 1 to 65,536).
- When a begin finds no free strand and the capacity is below the
  maximum, the table grows: the capacity doubles, up to the maximum,
  the blocks are allocated at the new size and the old contents are
  copied. Strand indices do not change.
- **The table never shrinks.** A strand that was allocated stays for
  reuse, as do the pooled objects of a stream pool (§11.1).
- Growth is the one allocation after setup. It is counted (`grown`),
  listeners are told (`OnCapacityChanged`) so that they can size their
  own per-strand state, and a scene that knows its need calls
  `Reserve` at load, or sets the initial number, so that nothing grows
  while it plays.
- A span taken from a channel (`Strands`, `Values`) is valid until the
  channel's next step, and no longer.
- A low maximum is a limit on polyphony: a channel with a maximum of 4
  and the policy *Steal Oldest* is the 1.x *Max Concurrent* with
  *Switch*.

## 5. The life cycle

Built in Phase 1 (`ControlChannel`). `Gated` and `Killed` are not
used by any Phase 1 source except the pointer pad (§10.4).

```mermaid
stateDiagram-v2
    [*] --> Pending : Begin (identifier issued)
    Pending --> Live : step, a strand is found or made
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
| `Gated` | A gate that was open at the begin closed (Phase 3) |
| `TimedOut` | The source's own limit on the length of a stream |
| `Stolen` | The channel gave the strand to a newer stream |
| `SourceLost` | The source was disabled or destroyed |
| `Reset` | The channel or its hub was cleared |

A consumer can therefore tell a release from a steal, which 1.x could
not, and a final value from an update.

### 5.2 Admission

At a begin, the channel looks for a strand in this order:

1. the `Free` strand with the lowest index, so that the strands in use
   stay at the low end of the table;
2. a new strand, if the capacity is below the maximum (§4.3);
3. at the maximum, the `Released` strand that was released first (its
   tail is cut);
4. by the channel's policy: `Refuse` (1.x *Block*), `StealOldest`
   (1.x *Switch*), or `StealLowest` with a ranking field (the quietest
   note).

A stolen stream ends with the reason `Stolen` at the time of the begin
that took its strand. Writes to a stream that was refused or stolen are
ignored; a source can ask whether a stream is still live.

### 5.3 Counters

Per channel, since the last reset and for the current frame: begun,
ended, refused, stolen, tails cut, grown, fixed-field writes ignored,
begins dropped because the pending list was full, and the highest
number of strands in use at once. They are in the Inspector (§15).

### 5.4 Tails

A channel has a tail length in seconds (0 by default). A strand stays
`Released` for that long after its end; its fields keep their last
values, with the final fields set, unless the channel's writer goes on
setting its changing fields. A consumer or an operation may
lengthen the tail of one strand before it expires (`ExtendTail`), for
a release whose length depends on how the stream ended. This replaces
the `Observable.Timer` that each 1.x affordance started for its own
release. *Envelope* (§9.2) does this at its input's end: the output's
tail reaches the time the level is 0 for good. A released strand is
freed at the start of a step at which its tail is over, so a strand
whose end and whose end of tail fall in the same frame is freed one
frame later (with a tail of 0, it is freed right after `OnEnd`).

### 5.5 No stuck stream

- The pending list grows with the table and is bounded by the
  channel's maximum. A begin that does not fit is dropped and counted
  (`dropped`), and its identifier never becomes live. An end needs no
  room in that list: there is one place for it per strand and per
  pending begin. **A consequence found in Phase 1:** more begins in one
  frame than the maximum are dropped before admission, so the policy
  never sees them. On a channel with a maximum of 4, six begins in one
  frame give two drops, not two refusals or two steals. Scene
  `4 Limits And Growth` spreads its bursts over several frames for that
  reason (6 begins within 50 ms, 40 within 400 ms; at 60 frames per
  second no frame holds more than two), and its scene test checks that
  nothing is dropped. A long frame in Play Mode can still drop.
- A source ends its streams when it is disabled (`EndAll` with
  `SourceLost`). A writer whose owner is destroyed without doing so
  is found by the hub before each step
  (`ControlChannel.EndStreamsOfGoneOwners`), and its streams end with
  `SourceLost`.
- Clearing a channel or disabling its hub ends every stream with
  `Reset`.

## 6. Time and the frame step

Built in Phase 1; the operations of the diagram were built in Phase 2
(§9). An operation that follows streams is a listener of its inputs:
it begins, ends and copies as each input applies a begin or an end
(so a stream that begins and ends within one frame, on a channel with
no tail, is followed with its values), and writes its changing fields
when the hub runs it. The step's order within a channel, as built: growth first
(the capacity the frame needs is worked out from the strands in use,
the tails that expire and the pending begins, so `OnCapacityChanged`
comes before anything else), then the strands whose tail is over are
freed, the written values are copied (changing fields always, final
fields when a stream is released), and the begins and ends are
applied in time order with the listeners called as each applies. An
end with no tail frees its strand right after `OnEnd`, which may still
call `ExtendTail`. `OnStepped` comes last.

```mermaid
sequenceDiagram
    participant S as Sources (Update, FixedUpdate, input callbacks)
    participant C as Channel
    participant H as Hub (LateUpdate, order 900)
    participant O as Operation
    participant D as Derived channel
    participant K as Listeners, handlers
    S->>C: Begin / Set / End, stamped with the hub's time
    H->>C: Step(frame time)
    Note over C: free the strands whose tail is over<br/>apply begins and ends in time order, growing if needed<br/>copy the written values<br/>fill Begun and Ended
    C->>K: OnCapacityChanged, OnFree, OnEnd, OnBegin, OnStepped
    C->>O: OnBegin, OnEnd (a follower is a listener)
    O->>D: Begin / End, with the times, reason and parent of what it follows
    H->>O: Run (its inputs have stepped)
    O->>D: Set the changing fields (also during the tail)
    H->>D: Step(frame time)
    D->>K: the same callbacks
```

- **Commands carry a time.** A command is stamped with the hub's clock
  when it is issued, plus an optional offset (≤ 0) when the source
  knows better. Inside `FixedUpdate` Unity's time is the fixed time,
  so a physics source is stamped with the time of its physics step
  with no work of its own. At the step, the stamp becomes an offset
  relative to the frame time.
- **Sets collapse, begins and ends do not.** Several writes of one
  field in a frame leave the last value. Begins and ends keep their
  times and are applied in time order (ties in arrival order).
- **One step per frame.** The hub steps its channels in `LateUpdate`
  at execution order 900, walking one order of channels and operations:
  each operation after every channel it reads, each channel after the
  operation that writes it (§9.3). A reader that comes first makes the step happen
  (`EnsureStepped`); the step never runs twice in a frame.
- **The clock** is the hub's (`ChannelClockMode`): game time by
  default, unscaled time as an option (inside a physics step, the
  unscaled time of that step), and a manual time for tests
  (`ManualTime`, `StepManual`). A hub on a manual clock never steps by
  itself. Table code never reads `UnityEngine.Time`.
- **Live channels do not scrub** (owner, 2026-12-16). A channel does
  not follow a Timeline.
- **Edit Mode.** Channels are declared and their names resolve, so
  problems show while authoring. No source runs and every strand is
  free.
- **Code that reads a table** does so in a listener or after the step
  (`LateUpdate` after order 900). In `Update` it sees the last frame.

## 7. Writing and reading in code

Built in Phase 1. [Demos](Demos.md) §2 has a ten-line writer and a
ten-line handler that compile and are tested.

```csharp
// Setup: names become handles once. A ChannelBinding resolves again
// only when a hub changed (one integer compared per frame).
readonly ChannelBinding binding = new();
if (binding.Refresh(this, "pad") && binding.Channel != null)  // or ControlChannelHub.TryFind
{
    writer = binding.Channel.CreateWriter(this);
    pressure = binding.Channel.Schema.GetHandle("pressure");
}

// A source, in any callback on the main thread.
StreamId id = writer.Begin();
writer.Set(id, pitch, 60f);          // a fixed field: taken in the frame of the begin
writer.Set(id, pressure, 0.4f);      // every frame, or when it changes
writer.End(id, StreamEndReason.Released);

// A consumer that polls, after the step.
foreach (int strand in channel.ActiveStrands)
{
    StrandState state = channel.Strands[strand];
    ReadOnlySpan<float> values = channel.Values(strand);      // W floats, by field offset
}

// A consumer that is told.
channel.AddListener(this);                                    // IChannelListener
```

- `Begin` returns the identifier at once; the strand is found at the
  step. Values set before that step are the stream's initial values.
- `Set<T>` exists for the multi-component types.
- `StreamView` is a small struct (a channel and a strand) that reads
  one stream: its identifier, phase, built-in values and fields by
  handle. Handlers and operations are given one.
- Listeners are called from the step, in the order the commands were
  applied: `OnCapacityChanged` if the table grew, `OnFree` for the
  strands whose tail ended, then each `OnEnd` and `OnBegin` in time
  order, then `OnStepped` once.
- Nothing here allocates after setup, growth apart (§4.3).
- Writers are for the main thread. A source fed from another thread
  (MIDI) hands its messages over through its own queue (§10.5).

## 8. Names and the hub

Built in Phase 1 (`ControlChannelHub`, `ChannelDeclaration`,
`ChannelBinding`). The owner chose a hub scoped by the hierarchy
on 2026-12-16 (§20.9), and confirmed the same day that channels are
declared statically: only their streams are dynamic.

A **Channel Hub** (`ControlChannelHub`) sits on a root object. It
holds a list of channel declarations, one row each:

| Property | Meaning |
| --- | --- |
| Name | The channel's name in this hub |
| Schema | The name of a registered schema |
| Added Fields | Optional fields added to that schema for this channel, as text: `level`, `hue:color`, `key:float:fixed`. A field is a changing float unless it says otherwise |
| Initial Strands | The strands allocated at start, 16 by default |
| Maximum Strands | The most the table may grow to, 1024 by default |
| When Full | At the maximum: `Refuse`, `Steal Oldest` or `Steal Lowest` with a field |
| Tail | Seconds a strand stays released |

The channels of a scope are therefore in one Inspector, with their live
state (§15), whether a source or an operation writes them. A channel
exists as soon as its hub is asked for it, whether or not the hub has
been enabled yet, so the order in which objects are enabled does not
change what a lookup finds.

**Resolution.** A component asks for a name from its own transform:

1. the nearest hub on the transform or above it that declares the
   name;
2. failing that, the hub marked *Scene default* in the component's
   scene (at most one per scene).

A prefab that holds a hub, its sources and its consumers carries its
wiring with it. Two instances do not meet, because each resolves to its
own hub.

**Problems.** A name that does not resolve is reported once, on the
component that asked (its `Problem`) and on the hub it reached (its
`Problems`, and a warning in Play Mode), with the names that were
available. A row that cannot be built is reported on the hub: an
invalid or repeated name, an unknown schema, added fields that do not
parse, *Steal Lowest* without a float ranking field (it then steals the
oldest), more initial strands than the maximum, a maximum beyond
65,536. Nothing throws, and the other channels go on working. A hub
that is enabled, disabled or changed raises a version number
(`ControlChannelHub.Version`); a `ChannelBinding` compares it each
frame (one integer) and resolves again. Registering a schema raises
the same number: a hub that met the schema's name before it was
registered (a scene open as the Editor starts) builds that row when it
is next asked, and keeps its other channels. A package that brings a
schema therefore only calls `ChannelSchemas.Register`. A row that changes keeps its
channel if the row is the same, and otherwise ends its streams with
`Reset` and builds it again.

**A schema that does not fit.** A source leaves out a field its channel
does not have, on purpose: a schema may be the earlier, narrower one,
or have no `pitch`. A channel with none of the fields a source writes
is a problem of the source (§10.1). A handler still leaves out a field
in silence ([Backlog](Backlog.md)).

No component of this section has a serialized reference to a channel,
a source or a consumer.

## 9. Operations on channels

Built in Phase 2 (stage B of its plan, 2026-12-16) in
`com.sonosthesia.channels/Runtime/Operations`; *Arpeggio* is for
Phase 4. This is where a mapping lives in the core: what 1.x did with
extractors, processors, envelopes, links, mergers and dispatchers, and
what the first design of this section sent through the signal graph.
How to set one up in a scene is in [Demos](Demos.md) §3.

### 9.1 What an operation is

An operation is a component (`ChannelOperation`) that names its input
channels and its output channels, all declared on one hub, which it
finds from its own transform as any component does (§8). It is a
consumer and a source in one, run by the hub inside the step: it reads
its inputs after they have stepped and writes its outputs before they
step, so the output is of the same frame.

```mermaid
flowchart LR
    PAD[(pad<br/>pointer)] --> MAP[Map] --> KEYS[(keys<br/>note)]
    KEYS --> ENV[Envelope] --> LIT[(lit<br/>note + level)]
    LIT --> POOL[Stream Pool]
    KEYS --> OUT[MIDI output<br/>Phase 4]
```

```mermaid
classDiagram
    class ChannelOperation {
        <<abstract>>
        +Problems
        +Hub
        +IsBound
        +ClosesCycle
        #DeclareChannels(inputs, outputs)
        #OnConfigure(problems)
        #OnBind() / OnUnbind()
        #OnRun(time)
        #MarkChanged()
    }
    class FollowOperation {
        <<abstract>>
        +FollowedCount
        +NotFollowed
        #ChooseOutput(input, stream) int
        #OnFollowBegin / OnFollowUpdate / OnFollowEnd
        #KeepUntil(slot, input) double
        #ExcludeFromCopy(output, field)
    }
    ChannelOperation <|-- FollowOperation
    FollowOperation ..|> IChannelListener
    FollowOperation <|-- ChannelMap
    FollowOperation <|-- ChannelEnvelope
    FollowOperation <|-- ChannelSmooth
    FollowOperation <|-- ChannelAdmit
    FollowOperation <|-- ChannelMerge
    FollowOperation <|-- ChannelSplit
```

- **Every operation of Phase 2 is a follower** (`FollowOperation`): it
  keeps, for each input stream it takes, one output stream. It is a
  listener of its inputs, so it sees each begin and end as the input
  applies it, with the stream's values at that moment. At an input
  begin it chooses an output (or none: *Admit*, *Split*), begins a
  stream there at the same time, with the input stream as `Parent`; at
  the input's end it ends that stream at the same time and with the
  same reason, and lengthens its tail to the input's, or to what the
  operation needs (*Envelope*). Each step it writes the changing
  fields of every stream it follows, during the tail included, until
  the output strand is freed.
- **A derived channel is an ordinary channel.** It is a row of the
  hub, with its own strands, maximum, policy, tail and counters, and
  it appears in the Inspector beside its inputs. It admits the
  operation's begins by its own rules: a refused begin leaves the input
  stream with no output, a stolen output stream is dropped, and both
  are that channel's counters. Into a channel with a lower maximum, a
  follower is a limit.
- **Fields are copied by name and type.** An output field that the
  operation does not write itself takes the input field of the same
  name and type: a fixed field at the begin, a changing field at the
  begin and every step, a final field at the end. Otherwise it keeps
  its default.
- **State is per stream.** A follower keeps what it needs per followed
  stream in a slot, taken at the begin and given back when the output
  strand is freed; slots grow with the streams and are kept. Nothing
  carries over from the stream that held a strand before (each
  operation has a test of this: two streams in turn on one strand).
- **Order of enabling changes nothing.** Enabled while input streams
  are in flight, a follower begins an output stream for each, at the
  present time.
- **Settings are checked against the schemas** when the operation
  binds, and each mismatch is a problem on the operation (an output
  field missing, of another type or mode, a component a field does not
  have). A bad setting is left out; the others work.
- **Parameters are constants** in Phase 2. A parameter driven by a
  signal or by another channel is in the [Backlog](Backlog.md).
- An operation allocates nothing per frame (each has a test at 0
  bytes over 100 frames under eight looping streams), and when it is
  disabled it ends every stream it began with `SourceLost` and gives
  up its outputs (`ChannelWriter.Release`), leaving its inputs alone.

### 9.2 The operations

Those that shape the streams they follow:

| Operation | Does | 1.x |
| --- | --- | --- |
| **Map** (`ChannelMap`) | A list of assignments, each writing an output field or one component of it (`position.x`, or `.r` to `.a`) from a source: a field of the input or one component of it, a built-in value (`gate`, `active`, `age`, `release`), or a constant. Through an optional range (*From* to *To*, clamped or not), curve over the normalised value, and step (1 for a semitone); a colour field may take a float through a gradient. *When*: at the begin or all through the stream; a fixed output field takes its value at the begin whatever it says, and a final one at the end. A range on a vector applies to each component, and a float source may fill every component of a vector. A field assigned twice is a problem (the last wins) | Extractors, processors, `ChannelLink` and its mappers, the instrument configurations |
| **Envelope** (`ChannelEnvelope`) | Writes one changing float field (`level` by default) from the life of the stream. *Hold*: attack, decay, sustain while the stream lives, release after its end, from the level reached (an end during the attack releases from there). *Pulse*: attack and decay from the begin, whatever the length. The stages are linear. The level is a function of the begin time, the end time and the hub's frame time, so it does not depend on the frame rate. It may be multiplied by a float field read at the begin (*Scale*, a velocity). At the input's end the output's tail is lengthened to the time the level is 0 for good; with *Pulse*, an input longer than the pulse keeps its length, at level 0 | *Hold* and *Pulse* of `InteractiveEnvelopeSettings`; the release timers |
| **Smooth** (`ChannelSmooth`) | Filters the changing fields it names, per component and per stream: One Euro (minimum cutoff, beta, derivative cutoff; Casiez, Roussel and Vogel, 2012, written from the authors' reference, which the file names) or a time constant. Each filter starts at the stream's first value, integrates with the hub's time step and holds on a frame with no time. A quaternion or an id named there is a problem and is copied | The One Euro filter of the interactive envelopes |

A limit on the number of streams needs no operation of its own: a
*Map* with no assignment into a channel with a lower maximum is the
1.x limit, with that channel's policy and counters (*Refuse* is 1.x
*Block*, *Steal Oldest* is *Switch*; a test is named after them).

Those that decide which streams exist and where they go, at the begin
only: a stream stays where it was sent until its end, whatever its
fields do later.

| Operation | Does | 1.x |
| --- | --- | --- |
| **Admit** (`ChannelAdmit`) | Lets a begin through by the rules that are on, in this order: a float field within a range (ends included); every n-th of the begins that passed; a probability drawn from a seeded generator. Begins not admitted are counted (`NotAdmitted`) | Affordance gates |
| **Merge** (`ChannelMerge`) | The streams of several inputs on one output, fields matched by name and type per input (a field an input lacks keeps its default). *Origin* writes the index of each stream's input into an id field. Into a lower maximum it is a shared limit | `ChannelMerger` |
| **Split** (`ChannelSplit`) | The streams of one input shared among several outputs: in turn, at random (seeded), or by field, one range per output, the first that holds the value winning (a keyboard split); a value in no range goes nowhere and is counted | `ChannelDispatcher` |
| **Arpeggio** (Phase 4, **Not built**) | Derives a schedule of streams from each held stream | `ScheduledArpeggiator` |

The seeded generator (`ChannelRandom`, SplitMix64) starts again from
its seed when the operation binds, so the same seed gives the same
choices for the same begins. *In Turn* also starts again.

### 9.3 Order

The hub builds one order of its channels and operations when its
`Version` changes (an operation enabled, disabled or changed raises
it, as a hub does): each operation after every channel it reads, each
channel after the operation that writes it; the rest keep the order of
their rows. `DescribeOrder` gives it as text, and the hub's Inspector
shows it (§15).

- **One writer.** A channel may be written by one operation, or by any
  number of sources, not both. A second operation writing a channel
  does not run, and the problem is on the hub and on both operations.
  A source writing a channel that an operation writes is found at each
  step, by one integer per written channel
  (`ControlChannel.WriterVersion`), and reported on the hub and on the
  operation, naming the source.
- **Cycles.** A cycle is found when the order is built: it is broken at
  the first operation found on it, which is reported (on the hub, once,
  and on that operation, `ClosesCycle`) and reads its input as it was
  in the last frame. A stream that goes round arrives one frame later.

## 10. Sources and the interaction layer

### 10.1 The source contract

A source is any code that holds a `ChannelWriter`. The rules it
follows:

1. It names its channel and resolves it through the hub (§8).
2. It computes **raw fields** at capture time and applies no mapping.
   Operations map (§9).
3. It ends its streams when it is disabled.
4. It takes its input through a small provider interface (pointers,
   hand poses, MIDI messages), with a scripted provider for tests, so
   that no test needs a device.

**The base class.** `ChannelSource` (core, `Runtime/Unity`) holds what
every source component repeated: the channel's name, the binding, the
writer, and its release when the channel changes or the component is
disabled, so that the streams end and the hub no longer counts the
source as a writer of the channel it left. A source calls `Bind` before
it writes, resolves its handles in `OnChannelChanged` with `Field`, and
forgets the streams it follows in `OnStreamsReleased`. The sequencer,
the pointer, collision and touch sources, the MIDI section's note
source, procgeo's surface touch source and Virtual Instrument's take
player derive from it. It gives them one list of problems (the name
does not resolve, the schema has none of the fields, what the source
says of its own: no provider, no volume), logged once in Play Mode, and
one Inspector, `ChannelSourceEditor` (§15). It is not required: rule 1
to 4 are the contract, and code that holds a `ChannelWriter` is a source
without it. Its name, `channelName`, is serialized as it was in each
source, so scenes made before it load as they were.

### 10.2 Endpoints

**Built in Phase 3 (M3)**, in `com.sonosthesia.channels.interaction`
(`Runtime/Endpoints`). The 1.x model of a *source* and an *actor*,
each with layers, a domain and gates, is kept.

- An **endpoint** (`InteractionEndpoint`) is a component on a scene
  object that takes part in interaction: a touch pad, a touch actor, a
  pointer pad, a body that collides. It has a domain (a name), layers
  (`InteractionLayers`, a 32-bit mask of the section's own, with no XR
  type; D3) and, at run time, an identifier.
- **The registry** (`InteractionEndpoints`) issues the identifiers at
  an endpoint's first use, one after another from 1, and never issues
  one again in the session, even when its endpoint is destroyed. It
  finds an endpoint while it is enabled, and forgets it when it is
  disabled or destroyed (`TryGet` then answers false); the identifier
  stays the endpoint's own.
- **The rule.** Two endpoints may interact when their layers intersect
  and their domains are equal or one of them is empty. It is not a
  gate: it always applies.
- **Layer names** are in one `InteractionLayerSettings` asset (32
  names; layer 0 is *Default*, the others *Layer N* until named). Only
  the Editor reads it: the mask's drawer
  (`com.sonosthesia.channels.interaction`'s editor assembly) shows the
  names from the first such asset in the project.
- A stream names its two endpoints in `source` and `actor` (§4.1).
  `InteractionEndpoint.IdOf(component)` gives the identifier of the
  nearest enabled endpoint on a component's object or above it (a
  disabled one is passed over), or 0. A consumer that needs a
  transform (a drag line) asks the registry for the endpoint.
- "The streams of this actor" is a filter on one channel, not a second
  push as in 1.x.
- The components run in Edit Mode as well (`ExecuteAlways`), so that
  they register there and tests can drive them; their work per step
  runs only in Play Mode or when a test calls it.

### 10.3 Admission in the interaction layer

**Built in Phase 3 (M5, M6)**, in `Runtime/Endpoints`. A touch
source asks, in this order, at each physics step for an actor inside
it with no stream yet:

```mermaid
flowchart TB
    A[Actor inside, no stream, not waiting] --> K{In a kill zone?}
    K -- yes --> W1[No begin this step; asked again next step]
    K -- no --> R{Endpoints may interact?<br/>layers, domains}
    R -- no --> W1
    R -- yes --> G{Every gate of both endpoints allows?}
    G -- no --> W1
    G -- yes --> L{Every group above the source admits?}
    L -- a full group refuses --> W2[Refused: the actor waits until it leaves]
    L -- yes; full groups that steal end their oldest --> B[Begin]
```

- **Gates** (`InteractionGate`, on an endpoint: the source's or the
  actor's). `Allows(in InteractionCandidate)` gets the two endpoints,
  the actor, its position and velocity in the source's frame now and
  at entry, the `distance` and the hand values. Every gate of both
  endpoints is asked once at the begin; a gate that refuses is asked
  again, once, at each later step until it allows. A gate marked
  *Continuous* is asked once at every step while the stream lives,
  and when it closes the stream ends with `Gated`; the actor then
  waits until it leaves. In 1.x an affordance gate ran once (defect
  12), and gates were asked twice per step (defect 10). Built in:
  - *Approach Gate*: the actor came from within a cone (60° by
    default) about an axis of the source's frame (up by default). The
    direction it came from is the reverse of its velocity at entry, or,
    for an entry slower than 5 cm/s (or the first sample of an actor),
    the direction from the centre to where it entered. It reads the
    entry only.
  - *Distance Gate*: `distance` within a range; continuous by default.
- **Groups** (`InteractionGroup`, one per object, anywhere above
  sources): *Maximum Concurrent* and *When Full* (`Refuse` or `Steal
  Oldest`). A begin asks every enabled group on its source's object
  and above it, nearest first. If any full group refuses, nothing
  begins and nothing is stolen; otherwise each full group that steals
  ends its oldest stream with `Stolen`, whichever source and channel
  it is on. So each group applies its own limit and its own rule; in
  1.x a child's rule was applied to its ancestors (defect 11). A
  stream counts in its groups from its begin until it ends, however it
  ends (a group also drops a stream its channel refused or stole). A
  channel's own maximum (§4.3) still limits that channel. Counters:
  admitted, refused, stolen, peak.
- **Kill zones** (`InteractionKillZone`, a collider): an actor inside
  one has its streams ended with `Killed` at the next step of each
  source, and none begins while it is inside. A zone acts on the
  actors whose endpoint layers intersect its own. It holds no state,
  so the order of zones and sources in a step changes nothing.
- After any end but a release (refused, stolen, timed out, gated,
  killed), the actor begins no new stream on that source until it has
  left it. A condition that only holds a begin back (a kill zone, the
  rule, a gate) does not make it wait: it begins as soon as the
  condition allows.
- `InteractionGroups.TryAdmit` and `Register` are public, for any
  other source of streams that wants groups.

### 10.4 The sources

| Source | Package | Streams | Phase |
| --- | --- | --- | --- |
| Sequencer | core | An authored list of streams with times, lengths and values, looped or once. Deterministic: it is the test source | 1 |
| Pointer | interaction | One per pointer on a pad (a collider seen by a camera, or a screen rectangle). Mouse, pen and touch screen through the Input System | 1 |
| Collision | interaction | One per pair of colliding bodies, ended when they part or after a maximum length | 1 |
| Touch | interaction | One per actor inside a touch volume, with the raw fields of the `touch` schema | 3 (built) |
| Hands and controllers | xr | Touch actors on fingertips, palms and controllers, with `pinch`, `curl` and `grip` | 3 (built) |
| MIDI notes, MPE | midi | One per held note; MPE folds slide, pressure and bend of the note's MIDI channel into the stream | 4 |

The three sources of Phase 1, as built:

- **Channel Sequencer** (`ChannelSequencer`, core). A list of steps
  (start, length, a row of floats in the schema's order), played once
  or in a loop from the channel's time at `Play`. Each begin and end is
  issued with the offset of its exact time within the frame, so the
  events are the same at 30 and at 120 frames per second (tested to
  10⁻⁶ s). When its channel changes, the streams on the old one end
  with `SourceLost` and the sequence goes on; disabling it ends its
  streams with `SourceLost`. It plays from `Update` in Play Mode; a
  test calls `Play` and `Tick`.
- **Pointer Channel Source** (`PointerChannelSource`, interaction).
  A provider (`IPointerProvider`) fills a span of samples once per
  frame: the Input System provider gives the mouse's left button
  (pointer 1), the pen's tip (2, with its pressure) and each finger
  (16 plus the touch's own number); the scripted provider plays
  strokes in viewport coordinates or pixels, once or in a loop, and
  may stand in for a live provider while no one presses (the scene's
  three fingers). The pad is a collider seen by a camera (its two
  longest local axes are x and y) or a rectangle of the screen. A
  pointer pressed on the pad begins a stream; the fixed fields hold
  where it began; `position` is 0 to 1 across the pad, `world` the hit
  point, `speed` in pad widths per second (the first frame's is 0). It
  ends at the release (`Released`), on leaving the pad if the source
  is set to (`Gated`: the pad works as a gate that closed; with *Keep
  Until Release* the stream goes on and `position` leaves 0 to 1, on
  the plane of the last hit), and when the source is disabled
  (`SourceLost`). A pointer whose stream was refused or stolen waits
  for its release; it does not ask again every frame. A pointer
  pressed off the pad that slides onto it begins a stream there.
- **Collision Channel Source** (`CollisionChannelSource`,
  interaction), on a body or a static collider. One stream per other
  collider, keyed by the collider object, never by the reused
  `Collision` (1.x defect 9; tested with `reuseCollisionCallbacks` on).
  It begins at the first contact if the impulse reaches the minimum
  (the fixed fields are read then), follows `relativeVelocity` and
  `force` (the impulse over the fixed step) in `OnCollisionStay`, and
  ends when the bodies part (`Released`), when the contact reaches the
  maximum length (`TimedOut`, at the exact time; no new stream until
  they part; checked in `FixedUpdate` too, since a body at rest gets no
  `OnCollisionStay`), or when either object is disabled
  (`SourceLost`). Commands are issued in the physics step, so they
  carry its time: a test with `Physics.Simulate` and a manual clock
  finds each begin at the time of its physics step. **What Phase 1
  showed:** a ball at rest on the floor, or rolling, leaves and touches
  it again now and then, with an impulse of about m·g·Δt (0.2 N·s for
  1 kg at 50 Hz); with a minimum below that, each touch is a new
  stream. Scene `3 Collisions` uses a minimum of 1 N·s, against about
  10 N·s for a ball's first bounce.

The pointer and collision sources write endpoint identifiers in
`source` and `actor` since Phase 3 (§4.1).

The touch source of Phase 3 (M4), as built:

- **Touch Source** (`TouchSource`, interaction, `Runtime/Touch`), on
  an object with a collider, its volume. **Touch Actor** (`TouchActor`)
  on anything that touches: a body, a scripted finger, a tracked
  fingertip. Each has an endpoint (added with it). The actor needs no
  rigidbody.
- **Contact by overlap, not triggers.** At each physics step
  (`FixedUpdate`; a test calls `Tick`) the source tests every enabled
  actor against its volume with `Physics.ComputePenetration` at the
  two colliders' poses, after a bounding-sphere reject
  (`TouchGeometry`). Chosen because a test drives it frame by frame in
  Edit Mode, with no simulation step, no trigger callback, no
  rigidbody and no transform sync; trigger callbacks arrive only from
  a simulation step, with a rigidbody on one side. The cost is a test
  per actor per source per step (measured in M10).
- **Raw fields** in the source's frame: its transform's position and
  rotation, without its scale, so lengths are in metres whatever the
  pad's size. `position` and `startPosition` (where it was at the
  begin), `velocity` (the actor's world velocity in the frame's axes,
  by finite difference of its positions at the times it is sampled;
  each actor is sampled once per step whichever source asks first, and
  sampled while outside too, so its velocity at entry is known),
  `speed`, `distance` (from the centre, or along the up axis: an
  option), `twist` (the actor's turn about the frame's up axis since
  the begin, in degrees, accumulated step by step so that it goes past
  ±180°), and `pinch`, `curl`, `grip` from the actor (`SetHandValues`,
  clamped to 0 to 1).
- **Ends:** the actor leaves (`Released`); *Maximum Length* passes
  (`TimedOut`, issued with the offset of the exact time; it ends only
  its own stream, and the actor begins again only after leaving: 1.x
  defect 10); the actor or its collider is disabled or destroyed, or
  the source is disabled (`SourceLost`); and the ends of §10.3
  (`Gated`, `Killed`, `Stolen`). A begin the channel refuses makes the
  actor wait until it leaves.
- **No allocation per step**: eight actors circling a pad, crossing in
  and out, allocate 0 bytes over 120 steps (`AllocationProbe`).

**Contact detail (Phase 6).** Both sources describe a
contact more fully since Phase 6: how it came in, what met, how it
moves while it lasts and how it ends. The numbers come from what
physics gives a source at each moment, which the spikes of Phase 6
measured (§20.20).

- **The contact profile** (`ContactProfile`, interaction,
  `Runtime/Endpoints`): a component beside an endpoint with
  `sharpness` and `hardness`, 0 to 1, authored per object (not
  measured from the geometry), and a `mass` for an object that physics
  does not move (a touch actor, a kinematic body; 0 means not known).
  A source reads the nearest enabled profile on the object or above
  it; with none, both values read 0.5 (`ContactProfile.Neutral`). A
  body's mass is its rigidbody's when the rigidbody is not kinematic,
  otherwise the profile's, otherwise infinite (static). The pair's
  mass is m1·m2 / (m1 + m2), the other body's when one is infinite,
  and 0 when both are.
- **Normals.** The new fields measure along a normal that points
  **from the source's body towards the other** (the actor), averaged
  over all the contact points weighted by their impulse (equally when
  none was applied). The `normal` field of Phase 1 keeps its meaning,
  the first contact point's normal as Unity gives it, which points
  from the other body towards the source's: the opposite sense.
- **At the begin (fixed fields).** From `Collision.relativeVelocity`,
  which at the first contact is the velocity of the other body minus
  this one's before the solver acted (S1): `approachSpeed` the closing
  speed along the normal (0 if they were not closing), `grazeSpeed`
  the speed across it, `tangent` the world direction of that movement
  (zero when there is none), `incidence` = approach / speed, 0
  grazing to 1 perpendicular. `mass` the pair's mass, `momentum` =
  mass × approach (kg·m/s). The two profiles: `source*` of the
  source's collider, `actor*` of the other.
- **While it lasts (changing fields).** `contacts`, the number of
  points; `slideSpeed`, the speed at which the surfaces slide over each
  other at the contact, from both bodies' point velocities, across the
  normal; `slide`, its sum over the steps (metres since the begin);
  `twistRate`, the other body's turn relative to this one about the
  normal, degrees per second (positive in the sense of Unity's angles
  about that axis, so with the normal up, as the touch source's
  `twist`); `twist`, its sum (degrees since the begin, past ±180°).
  These use the bodies' velocities in the callback, which are those
  after the solver, the ones physics moved them by in the step (S1),
  so the sums are the distance and the angle: 60 s of turning on a
  tilting, turning plate drift by 0.65° in 7939° (S4).
- **At the end (final field).** `partSpeed`, the speed along the last
  normal at which the bodies separate, from the relative velocity of
  the exit, which is after the solver (S1): a bounce of 0.8 from 3 m/s
  gives 2.4. It is 0 unless the bodies part (a `TimedOut` or
  `SourceLost` end). **A strike parts with a speed only if it bounces**,
  and PhysX bounces nothing that arrives slower than
  `Physics.bounceThreshold` along the normal, whatever the materials:
  the project's is Unity's default, 2 m/s. Below it the body stays on
  the surface and parts at 0, or along the normal of an edge it slides
  over. Above it, the materials' combined bounciness gives the share
  that comes back (S5, §20.20). Scene `1 Strike Detail` lowers the
  threshold to 0.2 m/s while it plays (`PhysicsBounceThreshold`, a demo
  script) so that every strike bounces ([Demos](Demos.md) §8.1).
- **A contact at rest: the hold (D9).** A pair that parts is not ended
  at once. The stream stays live, with its end stamped at the time of
  the parting, until either `holdTime` passes (default 0.1 s) or the
  bodies are further apart along the normal than when they touched by
  more than the sum of their colliders' contact offsets plus
  `holdDistance` (default 5 mm). Contacts in PhysX only exit once the
  surfaces are further apart than those offsets (about 2 cm with the
  defaults), so the distance is counted beyond them. A contact that
  comes back within the hold continues the same stream (`Rejoined`
  counts them). A hold time of 0 ends the stream at the exit, as
  before Phase 6. What M4 measured is in §20.21: in the tests, a ball
  at rest or rolling never parts from its floor, and in scene
  `3 Collisions` no bounce comes back within the hold, so the hold
  changes nothing there; it is for the lighter bounces of a body that
  settles.
- **Touch.** The touch source works out the same from what it has: the
  direction of the overlap and its depth from
  `Physics.ComputePenetration` (turned to point out of the volume, in
  the volume's frame), the actor's velocity at entry, the actor's mass
  (its rigidbody's when physics moves it, otherwise its profile's,
  otherwise 0, not known; the volume is not moved, so this is the
  pair's mass). Fixed: `incidence`, `approachSpeed`, `grazeSpeed`,
  `mass`, `momentum` and the two profiles (the volume's and the
  actor's). Changing: `depth` (metres, the shortest way out),
  `normal` (out of the volume, in its frame), `slideSpeed` and `slide`
  across that normal, `rotation` (the actor's rotation since the
  begin, in the volume's frame), `twistRate` (degrees per second about
  the up axis, the rate of `twist`). Final: `partSpeed`, the actor's
  speed out along the last normal when it leaves (0 for an end that is
  not a release). The depth is the shortest way out, so past the middle
  of a thin volume it shrinks again and the normal turns to the far
  face (S3).
- **Not built:** sharpness from geometry or the contact patch (the
  owner decided it is authored); profiles for the joints of a hand
  (D10: the phase that puts a headset on).

**Pitched contacts (Phase 7).** A target can carry a pitch, and the
three sources write it into the streams that meet it, so that a row
of targets is a keyboard and a contact anywhere on one plays the note
of what it met.

- **The pitch** (`ContactPitch`, interaction, `Runtime/Endpoints`,
  beside `ContactProfile`): one float, a note number from 0 to 127
  with fractions allowed (60 is middle C), with `Configure(float)` for
  builders and tests. It holds no note name, scale or tuning: whoever
  lays out an instrument (Virtual Instrument Phase 2) works those out
  and writes the number.
- **Which pitch a stream takes (D3).** The nearest enabled
  `ContactPitch` on the source's object or above it, read at each
  begin, so that a pitch changed while a scene runs is in the next
  contact; a disabled one is passed over. For the pointer source that
  is the object the *Pointer Channel Source* is on, which is also what
  its `source` names: put it on the pad. A target with none takes the
  source's **`defaultPitch`** (a setting of each of the three sources,
  60 unless set; D4), and the source counts those streams
  (`Defaulted`, since it was enabled), which its Inspector shows (§15).
  The number's default and range are `ChannelPitch`, in the core, for
  the packages that write a pitch and may not refer to this one.
- **When it is written.** Each source takes a handle to a float
  `pitch` when it binds, with its other handles, and writes it at the
  begin only where the handle is valid: on a channel of a pitched
  schema, or of any schema with a float `pitch` (a hub row may add one,
  §8). On `pointer`, `collision` and `touch` nothing is written or
  counted, and the row is what it was. The collision source writes it
  before its fields of Phase 6, so a pitched schema with only some of
  those still gets it.
- **A consumer of a plain channel (D6)** gets the same pitch from a
  stream's `source` with `ContactPitch.TryFind(endpointId, out pitch)`:
  the endpoint the registry finds, then the nearest pitch on its
  object or above it. That starts at the endpoint's object, where the
  source starts at its own: they differ only for a pitch put on an
  object below the endpoint, which a source sees and `TryFind` does
  not.
- **Cost.** One walk up the hierarchy and one write per begin; nothing
  per step and nothing allocated (§17).

Hands and controllers (Phase 3, M7 and M8), as built, in
`com.sonosthesia.channels.xr`. A hand is not a source: it is a set of
touch actors, and the touch source does the rest.

```mermaid
flowchart LR
    XRH[XR Hands<br/>XRHandsPoseProvider] --> IHP[IHandPoseProvider]
    SCH[ScriptedHandProvider] --> IHP
    IHP --> HTA[HandTouchActors<br/>one per hand]
    HTA --> A1[TouchActor<br/>index tip]
    HTA --> A2[TouchActor<br/>palm]
    XRC[XRControllerPoseProvider] --> ICP[IControllerPoseProvider]
    SCC[ScriptedControllerProvider] --> ICP
    ICP --> CTA[ControllerTouchActor] --> A3[TouchActor]
    A1 & A2 & A3 --> TS[TouchSource]
    HSG[HandShapeGate] -. asked by .-> TS
```

- **Providers.** `IHandPoseProvider.ReadHand(side, state)` fills a
  `HandState`: tracked or not, seven joint poses (wrist, palm, the five
  tips), `pinch`, a `curl` per finger and `grip`, all 0 to 1.
  `IControllerPoseProvider.ReadController(side)` gives a pose, a
  trigger and a grip. Each has a scripted implementation, the one the
  tests and the scenes without a headset use: a hand worked out from a
  wrist pose and the three numbers (or a transform it follows, or every
  joint given), a controller at a pose or following a transform. Each
  has an implementation over the XR packages:
  - `XRControllerPoseProvider` reads Unity's XR input devices at the
    left and right hand nodes (`isTracked`, position, rotation,
    `trigger`, `grip`);
  - `XRHandsPoseProvider` (assembly `.Hands`) reads the first running
    `XRHandSubsystem` and works the shape out from the joints: `pinch`
    from the distance between the thumb and index tips (1 at 1.5 cm or
    less, 0 at 7 cm or more), each finger's `curl` from how much
    shorter the straight line from its proximal joint to its tip is
    than the finger (0 straight, 1 at 35 % of its length), `grip` the
    mean curl of the middle, ring and little fingers. These thresholds
    are first guesses, for the owner to tune with a headset.

  Both take an optional origin transform, since XR poses are relative
  to the XR origin. Neither starts XR: with XR not running, nothing is
  tracked.
- **`HandTouchActors`**, one per hand, makes a child per chosen joint
  (the five tips and the palm by default): a trigger sphere (1 cm for a
  tip, 3 cm for the palm) and a `TouchActor`, not saved with the scene.
  Each step (before the touch sources, by execution order; a test calls
  `Tick`) it reads the provider, moves each child to its joint and
  gives it the hand's `pinch` and `grip` and the joint's `curl` (its
  finger's; the palm's is the mean of the four fingers). The actors
  carry the hand's endpoint settings (domain, layers).
- **Tracking lost.** The actors are disabled, so the touch source ends
  their streams with `SourceLost`. Found again, they begin new streams;
  their samples are reset, so the first velocity is not a jump from
  where the hand was lost.
- **`ControllerTouchActor`** moves its own object (with its collider
  and `TouchActor`) to the controller's pose and gives `pinch` = the
  trigger, `curl` = 0, `grip` = the grip. Not tracked: disabled.
- **`HandShapeGate`**, an `InteractionGate` (§10.3) with a range for
  each of `pinch`, `curl` and `grip`; by default a pinch of at least
  0.7 and any curl or grip. *Continuous* ends a stream with `Gated`
  when the hand leaves the ranges; otherwise it is asked at the begin
  only. An actor that is not a hand reads 0 for all three, so it passes
  only ranges that hold 0.
- **Tests** use the scripted providers: an actor per chosen joint
  follows its pose; the three numbers reach the `touch` fields; losing
  tracking ends the streams with `SourceLost`; the gate, continuous
  and not; a controller as an actor; both XR providers report nothing
  tracked while XR is not running. The tracked hand is the owner's
  check (Phase 3 §7, M9).

### 10.5 MIDI

**Not built (Phase 4, which has no plan yet).** Messages arrive on a
thread of the MIDI library. The package queues them with their arrival
time and writes them into the channel on the main thread. A note-off
ends the stream with its release velocity as a final field, where 1.x
sent it as one more value and its sink logged an error.

## 11. Consumers

### 11.1 One object per stream: handlers and the pool

Built in Phase 1 (`IStreamHandler`, `StreamPool`). The usual
consumer: each stream gets an object of its own for as long as it
lasts, tail included.

```csharp
public interface IStreamHandler
{
    void OnStreamBegin(in StreamView stream);
    void OnStreamUpdate(in StreamView stream);                 // once per frame while live or released
    void OnStreamEnd(in StreamView stream, StreamEndReason reason);
    void OnStreamFree();
}
```

- A **Stream Pool** (`StreamPool`) names a channel and holds a prefab.
  At a begin it takes an instance from its pool, or makes one if the
  pool is empty; at the free it puts the instance back. Instances are
  kept for reuse, as strands are, and a *Prewarm* count makes them at
  load.
- The handlers of an instance are the components on it that implement
  `IStreamHandler`, found once when the instance is made. The pool is
  a listener of its channel and calls them from the channel's step:
  the instance is activated before `OnStreamBegin`, and deactivated
  after `OnStreamFree` unless the pool is told to leave it active. A
  handler that throws is logged and the others are still called. Free
  instances are taken first in, first out. A pool enabled after
  streams began takes them up (ending at once those already
  released), so the order of enabling changes nothing (invariant 6;
  tested in all six orders of hub, source and pool).
- This is the 1.x `ChannelInstantiator` and `IStreamHandler`, and its
  `AffordanceController` (`Setup`, `Update`, `Teardown`), with one
  definition of the life cycle: `OnStreamBegin` is the setup,
  `OnStreamFree` the teardown, which may come after `OnStreamEnd` by
  the length of the tail. In 1.x a handler never released its pooled
  object; here only the pool holds one.
- A handler reads fields by handle and is written once per kind of
  thing it drives, not once per pairing of a payload with a component,
  because every stream is the same type with a schema as data.
- The core ships the contract and the pool, and no library of
  handlers. Phase 1's scenes use small handlers of their own. Rich
  consumers come through the bridge (§12.3); whether the core should
  also carry general handlers is in the [Backlog](Backlog.md).

### 11.2 Listeners in code

A consumer that needs every begin with its exact time, or that keeps
one thing for the whole channel, implements `IChannelListener` (§7).
Built in Phase 1. Scene `5 Listener` has one written in a page of
code (`StreamTrails`: a line per stream, kept per strand, sized at
`OnCapacityChanged`, drawn at `OnStepped`, given back at `OnFree`).
A listener may remove itself or another during a step; the one
removed is not called again. A listener that throws is logged and the
others are still called. Commands that a listener issues during a step
are kept for the next step.

### 11.3 MIDI and MPE output

**Not built (Phase 4).** A listener: note-on at the begin, pressure,
slide and bend when their fields change, note-off with the release
velocity at the end, and every note ended when the component is
disabled. For MPE the output gives each stream a member channel of its
own and holds at most 15 notes, so the channel that feeds it is
declared with a maximum of 15 strands.

### 11.4 The sound engine

**Not built**, and not planned in this section. A strand maps to a
voice handle, a changing field to a per-voice offset, and a begin's
offset to a sample frame. Since the core no longer depends on Control
Signals, this consumer needs a package that depends on channels and on
the sound engine and on nothing else. On 2026-12-19 the owner decided
that dependency between areas: the consumer belongs to the
[Virtual Instrument](../VirtualInstrument/Overview.md) section, in
`com.sonosthesia.instrument`, whose first phase is planned and not
started (§20.12).

## 12. The bridge to Control Signals

**Built (Phase 2, M7 to M9)**: *Channel Signals* (§12.2), *Stream
Signals* (§12.3) and their three nodes. The owner
asked for a bridge on 2026-12-16, after the pattern of
`com.sonosthesia.procgeo.signals` (§20.6).

`com.sonosthesia.channels.signals` depends on both libraries, and
neither knows it. It gives a channel to a signal graph in the forms a
static graph can take without learning what a stream is.

```mermaid
flowchart LR
    subgraph Channels
        CH[(Channel)]
        SP[Stream Pool]
        CH --> SP
    end
    subgraph Bridge
        CS[Channel Signals<br/>one target, the whole channel]
        SS[Stream Signals<br/>one target per stream]
    end
    subgraph Signals[Control Signals, unchanged]
        T1[Target, graph] --> S1[Slots]
        T2[Target on each<br/>pooled object, shared graph] --> S2[Slots on that object]
    end
    CH --> CS --> T1
    SP --> SS --> T2
```

### 12.1 Rules

- It uses the public API of Control Signals as it is: a request source
  and a pull source bound to a target (`IControlRequestSource`,
  `IControlFrameContributor`, Control Signals Design §9), source nodes
  in the graph editor (`ControlSourceNode`), and slots. It adds no
  concept to that library.
- If something cannot be done with that API, the bridge does not do
  it. The need is written in [Backlog](Backlog.md) §8 and the owner
  decides, as the owner of Control Signals, whether that library
  should offer it for its own reasons.
- The bridge is optional. Every other channels package compiles and
  passes its tests with the bridge and Control Signals removed from
  the project.

### 12.2 A channel summarised: Channel Signals

*Channel Signals* (`ChannelSignals`) sits beside a
`ControlSignalTarget`. It claims the graph inputs in the namespace
`channel`, resolves each channel through the hub scope of its own
transform, and each evaluation makes sure the hub has stepped, then
writes the values.

`channel:<channel>.<signal>[;reduce=<rule>][;strand=<k>][;payload=<field>]`

| Signal | Kind, type | Value |
| --- | --- | --- |
| `count` | continuous float | The number of live streams |
| `begun`, `ended` | event float | Every begin and end of the channel, at its time within the frame. The payload is 1, or the field named by `payload` |
| `refused`, `stolen` | continuous float | Totals since the last reset |
| a field, with `reduce` | continuous, the field's type | The field over the live streams: `max`, `min`, `sum`, `mean`, or the value of the `latest` or the `oldest` stream. Unavailable while no stream is live, except `sum`, which is 0 |
| a field or a built-in value, with `strand` | continuous | The value on strand `k`. Unavailable while the strand is free |
| `begin`, `end`, with `strand` | event float | The events of strand `k` |

These are signals in the sense of that library: each exists for the
whole life of the graph. Two nodes for the Control Signals graph
editor write the requests:

- **Channel Summary**: a channel and a schema; ports `Count`, `Begun`,
  `Ended`, and one port per field with the node's *Reduce* rule.
- **Channel Strands**: the first K strands of a channel as K lanes,
  one port per field and built-in value. A convenience for a small,
  fixed set, such as eight pads. Its limits are stated on the node: a
  stream on a strand beyond K is not seen (and that is reported);
  state in the graph carries over from one stream to the next on a
  strand; every lane runs whether its strand is in use or not. For
  streams as such, use §12.3.

**As built (M7).** The component is in `Sonosthesia.Channels.Signals.Runtime`
with `ChannelRequestNames`, which writes the canonical names (the
nodes and graphs made in code use it) and reads them back
(`ChannelRequest`). Field types map to the value type of the same
name, and an `id` field to a float (D11). A rule fits a type as
follows: `latest` and `oldest` fit every type; `max` and `min` fit
every type but a quaternion; `sum` and `mean` fit neither a
quaternion nor an id. `latest` and `oldest` compare begin times, then
stream identifiers. A payload is a float or an id field.

- **What it claims.** Every graph input of the namespace, with the
  kind and type the graph gives it, so the schema depends only on the
  graph and never changes while the graph is the same. A request that
  cannot be answered is reported on the target (once, as Control
  Signals keeps its problems) and is never written, so its input is
  unavailable. The problems are:
  - a name that does not read (no dot, an unknown key, a field with
    neither `reduce` nor `strand`, both, a built-in without `strand`);
  - a channel not found, with the names within reach;
  - a field the schema lacks, with its fields;
  - a kind or a type that differs from the graph's;
  - a rule that does not fit the type;
  - a payload that is not a float.
- **When a hub changes** (`ControlChannelHub.Version`), the requests
  are resolved again in place: the channels, the field handles. This
  happens before the target evaluates (the component runs its
  `LateUpdate` at order 950, between the hubs at 900 and the target at
  1000), and again at the start of `Contribute`. The target is rebuilt
  (`ControlSignalTarget.Rebuild`) only when that changes the list of
  problems, because a rebuild is the only way to take a stale problem
  off the target's list. A rebuild resets the graph's state. Disposing
  of the binding and binding again would do the same at a higher cost,
  so that way was not used.
- **Each evaluation**, `Contribute` calls `BeginFrame`, then
  `EnsureStepped` on each hub in use, then writes:
  - `count`, `refused` and `stolen`;
  - the events with their offsets (exact to 10⁻⁶ s in the tests);
  - a reduced field, in one pass over the active strands, live streams
    only;
  - a strand's value while the strand is in use, during its tail
    included.

  The binding holds 64 events a frame for each `begun` or `ended`
  request and 4 for each strand event, and at least 64 in all.
- **Edit Mode.** Values are written only from a hub on a manual clock
  (tests step it). Otherwise no hub steps, and the inputs are
  unavailable, while the names resolve and the problems show.
- **A stream beyond the strands read.** When a channel is read only by
  strand (no `count`, events or reduced field of it in the graph), the
  first stream that begins on a strand beyond the highest one read is
  reported on the target. That stream is not seen. A graph that also
  reads the channel as a whole does see it, so it is not reported
  then.

The tests (`Sonosthesia.Channels.Signals.Tests.EditMode`,
`ChannelSignalsTests`) cover the following:
- every signal against the channel;
- each rule on each type it fits;
- the problems, each once, with the other inputs still working;
- the six orders in which hub, component and target can be enabled;
- a hub enabled after the target;
- a table that grows from 4 to 64 strands under the target;
- Edit Mode;
- 0 bytes over 100 frames with 64 live streams, five fields and
  events every frame.

**The nodes as built (M8)** are in `Sonosthesia.Channels.Signals.Editor`
(`ChannelNodes.cs`), category *Channels*, wide.

- **Shared options.** Both take *Channel*, *Schema* (a registered
  schema, `empty` by default) and *Fields* (the fields the hub row
  adds, in the row's own text). Their field ports are made from that
  schema. The ports and the inputs are made from one list, so they
  cannot disagree.
- **Channel Summary.** *Reduce* applies to every field port, and a
  field the rule does not fit has no port. *Event Payload* names a
  float or id field for `Begun` and `Ended`.
- **Channel Strands.** *Strands* (K, 1 to 64, 8 by default) gives the
  lane keys `0` to `K−1`, and lane k reads strand k. Its ports are the
  fields, then `Gate`, `Active`, `Age`, `Release`, `Begin` and `End`.
  *Begin Payload* applies to `Begin`.
- **Errors.** Each of these is an error on the node at compile, when a
  port is connected:
  - an unknown schema, or added fields that do not read;
  - an empty or invalid channel name;
  - a payload that is missing or not a float;
  - *Strands* out of range.

The tests (`ChannelNodeTests`) make graph assets in code. They check
four things:
- the compiled inputs are the names `ChannelRequestNames` writes, with
  the right kinds and types;
- the port types follow the schema;
- the errors above;
- a *Channel Strands* graph runs through *Channel Signals* with lane k
  on strand k.

They also apply `ControlGraphLayout.Check` to each graph, since
`ControlGraphLayoutTests` reads only the Control Signals scenes.
`ControlNodeTooltipTests` covers both nodes. K4's test now uses
*Channel Summary*, and the spike node was removed.

### 12.3 A graph per stream: Stream Signals

*Stream Signals* (`StreamSignals`) is a stream handler (§11.1) that
sits on a pooled object beside a `ControlSignalTarget`. It claims the
inputs in the namespace `stream` and feeds them from the one stream
its object was given: `stream:<signal>`, where the signal is a field,
`gate`, `active`, `age`, `release`, or the events `begin` and `end`.

- Every pooled object has its own target and executor, and all of them
  share one compiled graph. The graph is an ordinary one with single
  wires: an envelope on `begin`, a colour from a field, slots on the
  object.
- The number of streams is the pool's, with no limit from lanes.
- An object that holds no stream is inactive, so its target does not
  evaluate: idle strands cost nothing.
- A **Stream** node for the graph editor writes the requests, with one
  port per field of a schema.
- **State at a new stream.** A pooled object's graph starts afresh
  when the object is given a new stream: at `OnStreamBegin` the
  handler asks the target's executor for a reset, which the public API
  allows with no allocation (§12.5, K2).

**As built (M9).** `StreamSignals` is in
`Sonosthesia.Channels.Signals.Runtime`, and the *Stream* node
(`StreamNode`, options *Schema*, *Fields* and *Begin Payload*) is in
the Editor assembly. Names: `stream:<signal>[;payload=<field>]`
(`ChannelRequestNames.Stream`), the payload only on `begin` and
`end`.

- **Two checks.** The component names a schema (*Schema*, *Fields*,
  as the node does), because a prefab resolves before it holds any
  stream. The graph's requests are checked against that schema when
  the target resolves, and against the real channel at the first
  stream on a channel. A mismatch is a problem on the target, and that
  input is never written.
- **What it writes.** It holds the stream from `OnStreamBegin` to
  `OnStreamFree`. Each evaluation it writes the fields and built-in
  values of that stream, tail included, and `begin` and `end` in the
  evaluation after they happen, with their offsets. All of it is
  unavailable while it holds no stream.
- **The reset.** At `OnStreamBegin` it calls
  `target.Executor.Reset(ControlDiscontinuity.Reset)` (K2). A reused
  object starts afresh, whether the pool deactivates it or not
  (tested both ways).
- **The binding is kept while the object is inactive.** It is disposed
  only when the component is destroyed, so that a pool that
  deactivates free objects does not bind again at each stream. A
  target rebuilt with the same graph is answered from what was read
  before.
- **The cost of deactivating.** Control Signals rebuilds a target
  (a new executor) whenever its object is activated. With the pool's
  *Deactivate When Free*, each begin therefore costs from about 1.4 KB
  (1411 bytes measured, a graph of 2 inputs) to about 2 KB (1928 and
  2304 bytes per begin in two runs of scene 6, whose target has three
  routes into two slots). In return, a free object costs
  nothing a frame. With objects kept active, begins and ends allocate
  nothing, but every made object evaluates every frame, about 4 to
  5 µs for a graph of nine operations (§12.5). Choose by the number of
  objects and the rate of begins. The need is in
  [Backlog](Backlog.md) §8.

The tests (`StreamSignalsTests`) cover the following:
- an object's graph sees its own stream's fields, colour, built-in
  values and events, with exact offsets and the payload;
- two objects do not see each other's streams;
- a reused object restarts its *Counter*, with the pool deactivating
  objects and without;
- the problems, against the named schema and against the channel;
- 0 bytes over 100 frames with 64 live objects;
- 0 bytes with a begin and an end every frame on objects kept active.

That an inactive object's target does not evaluate is Unity's player
loop (no `LateUpdate` on an inactive object). An Edit Mode test cannot
tick it, so the Play Mode test of scene 6 checks it: over 9 s of the
scene, about 14,400 frames of free objects and none of them evaluated,
while each object in use evaluated at most once a frame (Phase 2
M10).

### 12.4 What the bridge does not do

- A signal graph does not write a channel. Mapping one channel to
  another is an operation (§9).
- It does not make the signal graph aware of streams: no reset per
  lane, no channel wire, no change to the compiled format.

### 12.5 What the spikes showed

Phase 2 asked four questions of the public API of Control Signals
before building the bridge on it (M6, 2026-12-16; the tests are kept
in `com.sonosthesia.channels.signals/Tests/Spikes`). All four answers
were yes, and nothing in Control Signals was changed:

- **A request source fed by a channel** (K1). A source bound to a
  target claims the graph inputs of its namespace and writes values
  and events with their offsets each evaluation; the graph sees the
  offsets exactly. It calls `ControlSourceBinding.BeginFrame()` at
  the start of `Contribute`, because a binding clears what it held
  only at the first write of an evaluation: without it, an entry left
  unwritten keeps the last frame's value instead of being unavailable.
  The table can grow under the target. 0 bytes per frame.
- **A fresh graph for a new stream** (K2).
  `ControlSignalTarget.Executor` and `ControlGraphExecutor.Reset` are
  public: a reset asked for before an evaluation clears every
  operation's state in that evaluation, with no allocation and without
  touching the target's clock. *Stream Signals* does this at each
  `OnStreamBegin`.
- **Many targets on one graph** (K3). Each target makes its own
  executor from the shared compiled graph. With a graph of 9
  operations: about 4 to 5 µs per target per frame (8, 64 and 256
  targets: 0.03, 0.30 and 1.19 ms, Debug code, i7-11800H), in
  proportion; about 3.1 KB per target at setup; 0 bytes per frame.
  Scene 6 measured the same in use: §20.15.
- **Nodes in this package** (K4). A `ControlSourceNode` in another
  package's editor assembly is found, compiles and passes the
  tooltip and layout tests of Control Signals, as the XAS 2 nodes do.

## 13. The R3 adapter

Optional (owner, 2026-12-16). **Built in Phase 3 (M1, M2)**: the
package `com.sonosthesia.channels.r3`, namespace
`Sonosthesia.Channels.Reactive` (so that `R3` stays the name of the
library). It presents a channel in the 1.x shape for code that wants
it:

```csharp
using R3;
using Sonosthesia.Channels.Reactive;

IDisposable reading = channel.ObserveStreams().Subscribe(stream =>
{
    // stream: Channel, Strand, Id, Parent, BeginTime, View, Values, IsLive, EndReason
    stream.Updated.Subscribe(s => Debug.Log(s.View.GetFloat(level)));   // once per step while live
    stream.Ended.Subscribe(reason => Debug.Log(reason));                // the reason, kept for late subscribers
    stream.Freed.Subscribe(_ => { });                                   // after the tail
});

// Writing: each inner observable begins a stream, sets a field with each value, ends it when it completes.
IDisposable writing = channel.WriteStreams(touches, "level");          // Observable<Observable<float>>
IDisposable custom = channel.WriteStreams(poses, (in ChannelWriter w, StreamId id, Pose p) =>
    w.Set(id, position, p.position));
```

```mermaid
sequenceDiagram
    participant C as ControlChannel
    participant S as ChannelStreamSource (one per channel)
    participant P as ChannelStream (pooled)
    participant O as Subscribers
    O->>S: ObserveStreams().Subscribe
    S->>C: AddListener (first subscriber)
    S-->>O: the streams in flight
    C->>S: OnBegin(strand)
    S->>P: Begin (from the pool)
    S-->>O: OnNext(stream)
    C->>S: OnStepped
    S->>P: Updated, each live stream
    C->>S: OnEnd(strand, reason)
    P-->>O: Ended(reason), then complete
    C->>S: OnFree(strand)
    P-->>O: Freed; back to the pool
    O->>S: Dispose (last subscriber)
    S->>C: RemoveListener; streams abandoned
```

- **Driven by a listener** (§7). One `ChannelStreamSource` per channel,
  shared by its subscribers and counted by them: the first adds the
  listener, the last removes it. It keeps only the `ChannelStream`
  object of each strand; the life cycle is the table's. It follows a
  table that grows (`OnCapacityChanged`).
- **Always hot, always a current value.** A subscriber that arrives
  late is given the streams in flight first, and `Ended` keeps the
  reason for one that subscribes after the end. So the number of
  subscribers does not change behaviour. These were the open points of
  the 1.x model; the M1 spike showed them again on a hand-made
  `Subject` of `Subject`s, whose late subscriber saw none of the
  streams in flight (§20.16).
- **The writer.** `WriteStreams` subscribes to an observable of
  observables. Each inner observable begins a stream; each value is
  written by the given delegate (or to one float field); completion
  ends the stream with `Released`, an error with `Killed`; disposing
  the subscription ends every stream it holds with `SourceLost`.
- **Cost** (M1, M2; Debug code, windowed Editor): a frame where one
  stream ends and another begins, with one subscriber on `Updated` and
  `Ended`, allocates 176 B (R3's subscriptions and closures), against
  160 B per stream for the hand-made `Subject` shape and 0 B for the
  channel itself; a frame of updates only allocates nothing, and takes
  0.010 ms for 8 live streams. It is for the edge: gesture logic,
  rules in time. It is never in the path of a channel's step.
- **R3 stays at the edge.** No other package depends on it. The
  adapter's assemblies compile only when `com.cysharp.r3` is present
  (a version define, `SONOSTHESIA_R3`, as their constraint), and the
  core compiles and passes without the adapter (checked in M2 by taking
  the package out). `DependencyTests` fails if a definition
  outside the adapter names R3, if a package other than the adapter
  lists it, or if a compiled channels assembly other than the
  adapter's references it. The check is on compiled references because
  R3's DLLs are auto-referenced (§20.16). Code in an interaction
  package that wants R3 goes in an assembly that compiles only when R3
  is present.
- **How R3 is installed** is in §20.16 and in
  [`Unity/AGENTS.md`](../../Unity/AGENTS.md).

## 14. A graph for channels

**Not built (Phase 5, which has no plan yet).** The owner decided on
2026-12-16 that the core comes first and that a graph of the section's
own is a later phase, designed against sources, operations and
consumers that work (§20.5).

What is fixed here is the direction, not a design:

- It is a graph type of this section, with its own nodes, its own
  asset and its own importer. It shares nothing with the Control
  Signals graph and does not extend it.
- A wire is a channel. A node is an operation of §9, or a source or a
  consumer named by its channel. Drawing a graph declares the derived
  channels and the operations that a hub would otherwise list by hand,
  and the same operation code runs them.
- The mapping node shows the parts of a stream's life as places to put
  work: at the begin, while it lives, at the end.
- It starts with spikes, as Control Signals did: what Graph Toolkit
  allows for a port that carries a channel and for a node with parts.
  Control Signals found that Graph Toolkit cannot fill a dropdown from
  a registry (its Design §18.11), so names are likely to be text here
  too.

Until then a mapping is set up in the Inspector: a row per channel on
the hub and a component per operation.

## 15. Seeing what happens

Built in Phase 1 (`ControlChannelHubEditor`, UI Toolkit). The hub's
Inspector shows its problems, then, per channel, a summary (capacity
of maximum, strands in use, live streams, tail, policy), the counters,
and the strands in use, one row each: strand, phase, stream
identifier, parent, age, the fields, the end reason. In Play Mode it
follows the table every 200 ms. It was checked by building it from
code in a test (capturing an Inspector crashed the Editor; plan rule
12); how readable it is while a scene plays is the owner's check
([Backlog](Backlog.md) §1). Since Phase 2 it also shows the order of
the step (`hub-order`: channels and operations, as `DescribeOrder`
gives it) and, per channel, who writes it (an operation, named with
its type, or sources). Every operation has an Inspector of its own
(`ChannelOperationEditor`): its settings, its problems (with those of
the order: a cycle, a second writer, a source on its output), the hub
it runs on and its step, and the number of streams it follows and of
those it did not. Every source has one too (`ChannelSourceEditor`): its
settings, its problems, and its counters in one line. 1.x had a button that
logged the number of streams. The scenes of Phase 1 also show their
channels' numbers in the Game view, with a text of their own
(`ChannelStatusOverlay`).

## 16. Invariants

Breaking one of these is a defect even if tests pass. They apply to
every channels package.

1. **Channels and signals are separate.** No channels assembly but
   the bridge refers to a Control Signals assembly, and no file of
   `com.sonosthesia.signals*` is changed for this section.
2. **Fields are plain data.** No field, command or event holds a
   reference to an object.
3. **No allocation in steady state.** Writer calls, the step,
   operations, listener and handler dispatch allocate nothing once a
   channel and its pools have reached the size their use needs. Growth
   is the one exception: it is counted, and it can be done at load.
4. **Strings resolve at setup.** Channel and field names become
   handles when a component binds or a hub changes, never per frame.
5. **Only the step changes a strand's phase**, once per frame, and
   readers see one consistent table.
6. **Order of enabling changes nothing.** A consumer enabled after a
   stream began sees it.
7. **No stuck stream, nothing lost silently.** An end always applies;
   a disabled source or operation ends its streams; every refusal,
   steal, cut tail and growth is counted.
8. **Problems are reported, not thrown**, on the hub and on the
   component concerned, and one bad name does not disable the others.
9. **Dependencies point at the core.** The core depends on no
   Sonosthesia package; no input, physics, XR, MIDI, R3 or Control
   Signals type appears in it.
10. **Time comes from the hub's clock.** Table and operation code
    never reads `UnityEngine.Time`; a test steps with explicit times.
11. **Work follows the streams in use**, not the capacity of the
    table.

## 17. Testing

1.x had no test in any package. Here:

- **The table is tested as data**: commands in, strand states, values
  and events out, with explicit times and no scene. Every rule of §4.3,
  §5 and §6 has a test, and every defect of the 1.x review that the
  model is meant to prevent has one named after it.
- **Frame-rate independence**: the same commands stepped at 30 and at
  120 frames per second give the same events at the same times. Each
  operation has the same test on its output.
- **Order of enabling**: hub, source and consumer enabled in every
  order give the same result.
- **Growth**: a channel that grows under load keeps every stream, its
  strand index and its values; a second run of the same load allocates
  nothing.
- **Allocation** is measured with the profiler counter *GC Allocated
  In Frame* (`ProfilerRecorder`). `GC.GetAllocatedBytesForCurrentThread`
  returns 0 in this Editor whatever is allocated (Reactive Geometry
  [Design](../ReactiveGeometry/Design.md) §13.1), so a test built on
  it proves nothing.
- **Separation**: `DependencyTests` (§3), and from Phase 2 a
  check that `git diff` shows no change under the signals packages.
- **Sources are tested through scripted providers**; devices are for
  the owner's checks. The Input System provider's mapping is tested
  with the Input System's own test fixture (`InputTestFixture`: the
  test makes a mouse, a pen and a touch screen).
- **Physics** is tested in Play Mode with `Physics.Simulate` called by
  the test and the hub on a manual clock, each physics step given its
  own time.
- **Every demo scene has a builder and a scene test.** The Edit Mode
  scene tests open a scene additively, put its hub on a manual clock
  and drive it at 60 frames per second; the Play Mode tests play each
  scene for ten seconds with no warning in the Console, and leave a
  capture of its camera in `Unity/Temp/ControlChannelsScenes`. A test
  checks that no scene and no pooled prefab holds a component of
  another Sonosthesia package.
- **Contacts with known answers** (Phase 6): a sphere sent at a plate
  at seven angles, three speeds and three masses, a box turned and
  slid, a bounce, a lift within and past the hold, all by
  `Physics.Simulate` on a manual clock; an actor scripted into a pad
  at known angles and speeds, pressed, slid, turned and lifted. Each
  field is checked against its known value, and a channel declared
  with the earlier fields only against the writes it had before.
- **Pitched contacts** (Phase 7): each source on a channel of its
  pitched schema, with a pitch on the target, above it, none (the
  default, counted), disabled, and changed between two contacts (the
  stream keeps the pitch it began with, the next one takes the new);
  on a plain channel, nothing written or counted. The pointer and
  touch sources in Edit Mode (`PitchedContactTests`), the collision
  source in Play Mode with `Physics.Simulate` (`PitchedCollisionTests`),
  each also over 120 steps on a pitched channel with no allocation.
  The schemas against their plain ones in the core
  (`ChannelSchemaTests`).
- **Measurements** are explicit tests of the category
  `ChannelsPerformance` (§20.14); the zero-allocation checks are not
  explicit and run with the others.

## 18. How the 1.x features map

Where each part of the 1.x packages goes. Phases 4 and 5 have no plan
yet ([Backlog](Backlog.md) §3).

| 1.x | 2.0 | Phase |
| --- | --- | --- |
| `Channel<T>`, `ScriptableChannel<T>`, `IChannel<T>` | `ControlChannel` with a schema, declared on a hub | 1 |
| `ChannelDriver<T>` | `ChannelWriter` | 1 |
| `ChannelSequencer` | Channel Sequencer | 1 |
| `PointerSource`, `PointerEvent` | Pointer source, `pointer` schema | 1 |
| `CollideSource`, `CollideEvent` | Collision source, `collision` schema | 1 |
| `ChannelInstantiator`, `IStreamHandler` | Stream Pool, `IStreamHandler`, the tail | 1 |
| `InteractionAffordance`, `AffordanceController` | `IStreamHandler` on a pooled object; `IChannelListener` for code | 1 |
| `TouchNode`: *Max Concurrent*, *Block*, *Switch* | A channel's maximum and policy; groups | 1, 3 |
| `InterfaceReference` links, `GetComponent` conventions | Names and the hub | 1 |
| `PointerDragAffordance`, `DragAffordance` | A handler that draws a line between `startWorld` and `world`, then between the endpoints | 1, 3 |
| `VFXEventAffordance`, `SpawnChannelVFXEvent` | A handler that bursts at the begin; through the bridge, `begin` to a particle slot | 1, 2 |
| Static and dynamic extractors, processors | Fixed and changing fields, then *Map* | 1, 2 |
| `InteractiveEnvelopeSettings`: *Bypass*, *Pulse*, *Hold* | The field itself; *Envelope* in its two modes | 2 |
| The One Euro filter | *Smooth* | 2 |
| `ChannelLink`, `LinkMapper` | *Map* between two channels | 2 |
| `ChannelMerger`, `ChannelDispatcher` | *Merge*, *Split* | 2 |
| Affordance gates on a value | *Admit* | 2 |
| `Trigger` accumulation, `ChannelCountSignal` | The bridge: `count` and reduced fields as signals | 2 |
| `TriggerAffordance`, `PeakAffordance`, `SchedulerAffordance` | The bridge: `begun` and reduced fields into a signal graph; or *Envelope* and a handler | 2 |
| `InteractionEndpoint`, layers, domains | Endpoints (§10.2) | 3 |
| `InteractionGate`, `InteractionAffordanceGate`, `InteractionLayerMatch` | Gates (§10.3) | 3 |
| `ZoneTouchStreamKiller` | Kill zone | 3 |
| `TouchSource`, `TouchActor`, `TouchEvent` | Touch source and actors, `touch` schema | 3 |
| XR hands in `com.sonosthesia.interaction` | `com.sonosthesia.channels.xr` | 3 |
| `TorqueAffordance` | The bridge: a stream's `twist` to `RigidbodyControlSlot` | 3 |
| `MeshNoiseAffordance`, `PathNoiseAffordance` | The bridge: a graph per stream to the deformer slots of `com.sonosthesia.procgeo.signals` | 3 |
| `ChannelAffordance` (`MIDINoteAffordance`, `MPENoteAffordance`), configurations | *Map* from a pad's channel to a `note` channel | 4 |
| `MIDISpawnChannelLink`, `SpawnPayload`, spawn sequencer | *Map* into a schema of the project's own, the sequencer, a Stream Pool | 4 |
| `ScheduledArpeggiator` and its modulators, followers, terminators | *Arpeggio*, with the parent kept | 4 |
| `Aftertoucher` | A source for *Map* that varies in time; decided in the Phase 4 plan | 4 |
| `MIDINote`, `MPENote`, note sources and sinks | `note` schema, MIDI and MPE sources and outputs | 4 |
| Configuration assets as the place of a mapping | Operation components; then the graph of §14 | 2, 5 |
| `FMODEmitterAffordance`, `FMODPlayAffordance` | Not ported: the sound engine replaces FMOD (§11.4) | |
| `sculpt`, `visualflow` (depend on channels in 1.x) | Not read by the study. Reviewed with the account of 1.x in Phase 4 | |

## 19. Known limits

What the design does not do. Work that would lift a limit is in the
[Backlog](Backlog.md).

- **Until Phase 5 a mapping is set up in the Inspector**, a row per
  channel and a component per operation. There is no drawn graph of
  channels before then.
- **The core drives nothing by itself.** A handler is code. The
  ready-made slots for transforms, materials, lights, physics and
  deformers are those of Control Signals, reached through the bridge.
- **The basic shaping exists twice in the repository**: a range, a
  curve, a filter and an envelope in channel operations, and their
  counterparts in the signal graph. This is the price of the
  separation (§20.2). The channel side is kept to what a stream
  needs.
- **Operation parameters are constants.**
- **An envelope's stages are linear**, and *Smooth* does not filter a
  quaternion (it is copied, and the operation reports it).
- **An operation decides at the begin.** *Admit* and *Split* do not
  move a stream later, and a follower whose output refused or stole a
  stream counts it as followed until its next run, one frame later.
- **A field has one value per frame.** A consumer cannot see two
  updates of a field within a frame. Begins and ends keep their times.
- **Growth allocates**, once per doubling, and a pool makes objects
  when it runs out. A scene that must not hitch reserves at load.
- **At most 65,536 strands per channel.**
- **Live channels do not scrub or record.**
- **A target per stream has a cost**: about 4 to 5 µs a frame for a
  graph of nine operations (Debug code) and about 3 KB at setup, per
  active pooled object (§12.5). A pool that deactivates free objects
  makes each begin rebuild the target in Control Signals, 1.4 to 2.3 KB
  as measured;
  one that keeps them active makes every object evaluate every frame
  (§12.3).
- **Through the bridge:** a signal graph cannot write a channel;
  *Channel Strands* sees only the first K strands and carries state
  from one stream to the next; an event port of a signal graph holds a
  bounded number of events per frame (8 by default, 32 at most, read
  on 2026-12-16), so `begun` on a busy channel may drop events there,
  which that library counts; a hub and a target on different clocks
  agree on the frame, not on absolute time; the `ended` payload of a
  stream that was stolen, or whose tail was cut, in the step that gave
  its strand to a new stream is 0, since its values are gone (§12.2).
- **MIDI output is sent at the frame**, not at the event's time within
  it.
- **Names are text**, and checked when a component resolves.
- **A burst larger than the maximum in one frame is dropped**, not
  refused or stolen (§5.5).
- **A schema that lacks a field a component needs is not reported**
  (§8): the field is left out.
- **A collision source needs a minimum impulse** above what a body at
  rest makes, or a resting contact begins stream after stream (§10.4).
  Since Phase 6 the hold keeps a stream through a short parting; it
  does not lower the impulse a new contact needs.
- **A collision's impulse at the begin is not the whole impact**
  (S1, §20.20): the solver spreads it over steps, and the first step
  gave 0 to 0.6 of m·v·sin θ. `momentum` is worked out from the
  velocities and is.
- **Sharpness and hardness are authored**, not measured; an object
  with no profile reads 0.5.
- **A touch's depth is the shortest way out** of the volume, so it is
  the depth only while the actor is nearer the face it came in by.
- **`partSpeed` of a collision is 0 for a strike too gentle to
  bounce**: below `Physics.bounceThreshold` along the normal (2 m/s in
  this project, Unity's default), whatever the materials (§10.4, S5).
  The threshold is a project setting; the source reports what physics
  does. A scene that wants gentle bounces lowers it, as
  `1 Strike Detail` does while it plays.

## 20. Decisions and their reasons

Each entry gives the decision, the reason and what was rejected.
"Study" is [Done/Preliminary.md](Done/Preliminary.md). "The first
design" is this document and the three plans as committed at `05cffa0`
on 2026-12-16, which git keeps.

### 20.1 A table of strands, not a stream of streams

- **Decision** (owner, 2026-12-16). The core is a table of strands
  updated once per frame, with no third-party dependency. R3 is an
  optional adapter on top of it.
- **Reason.** Flat floats, handles, no allocation in steady state,
  bounded work, counted drops. A late reader sees the streams in
  flight because the table is state. A strand index gives a consumer a
  stable place for what it keeps per stream.
- **Rejected.** `Observable<Observable<T>>` on R3 as the core (study
  §7): it allocates per stream and per operator, and the core R3
  library comes from NuGet, which a `package.json` cannot declare.

### 20.2 Channels and signals are separate

- **Decision** (owner, 2026-12-16, replacing the first design). The
  channels core does not depend on Control Signals, Control Signals is
  not changed for channels, and each has its own operators, nodes and
  graph.
- **The owner's reasons.** The first design reused the signal
  infrastructure and, to do so, brought into it concepts that signals
  do not need. Signals are static, and lanes are a convenience for
  grouping and processing them together; channels and strands are
  created dynamically, and the tools of each should reflect what it
  is. Future work on the signals library could be hampered by what
  channels had added to it.
- **What the first design showed**, on paper, since none of it was
  built:
  - Its own §18.9 found that the executor's registers "carry no
    identity", and put limit, merge, split and arpeggio on tables
    beside the executor. Its third level was therefore a second
    system, declared through the signals importer and stored in the
    signals compiled format.
  - Strands as lanes needed workarounds: every strand's copy of a
    chain ran whether the strand was in use or not (16 strands through
    10 nodes, 160 operations a frame); at most 64 strands, fixed while
    a scene ran; state leaked from one stream to the next on a strand;
    a stolen strand kept its gate at 1.
  - Control Signals would have gained, for channels alone: a reset
    event per operation and a new compiled format version (its Phase
    2); output claims on the target, extension data in the compiled
    graph, an extension point in the importer and a channel port type
    (its Phase 3).
  - Its plans gated these changes behind spikes that could stop the
    phase (Phase 2 M1, Phase 3 K1 to K3).
- **Cost, accepted.** Channels do not get the signal graph's nodes,
  slots and routes for nothing. The core has its own small set of
  operations, and the basic shaping exists twice (§19). A drawn graph
  of channels waits for Phase 5.
- **Rejected.** Strands as lanes of the signal graph, at any of its
  three levels. A third signal kind in the executor (study §10.1).

### 20.3 A table that grows

- **Decision** (owner, 2026-12-16). The table grows as streams need;
  what was allocated stays for reuse; there is a maximum, and it is
  high.
- **Reason.** A fixed number of strands was what made lanes work, and
  lanes are gone. A stream is dynamic; a scene should not have to
  guess its count. Keeping the storage gives no allocation once a
  scene has reached its size, and a maximum keeps the work bounded and
  the rule at the limit visible and counted.
- **Proposed by the planner, not confirmed:** 16 strands at start,
  1024 at most by default, doubling; the lowest free strand first
  (§5.2); a low maximum as the way to limit polyphony.
- **Rejected.** A fixed capacity (the first design, §18.2 there). A
  table with no maximum: an unbounded leak in a source would show as
  memory, not as a counter.

### 20.4 A package of its own, and extension packages

- **Decision** (owner, 2026-12-16). The core is
  `com.sonosthesia.channels`. Interaction for touch, pointer, XR and
  others goes in extension packages, which may depend on the R3
  adapter.
- **Reason.** In 1.x `interaction` depended on ten Sonosthesia packages
  and on XR, and `touch` on fourteen (study §3.3).
- **Proposed by the planner, not confirmed:** six packages (§3), with
  pointer, collisions and touch in one interaction package split by
  assembly; no interaction package depends on R3 (§13).

### 20.5 The core first, a graph later

- **Decision** (owner, 2026-12-16). The first phases build a core of
  code and components. A graph of the section's own is a later phase.
- **Reason.** A graph designed before its sources, operations and
  consumers exist is designed against guesses. The first design drew
  its graph first, on another library's editor, and half of its
  problems came from there.
- **Proposed by the planner, not confirmed:** operations are
  components whose derived channels are rows of the hub (§9), so that
  a graph, when it comes, has only to declare what a person would
  otherwise set up by hand.

### 20.6 A bridge package

- **Decision** (owner, 2026-12-16). An optional package,
  `com.sonosthesia.channels.signals`, is the one place where the two
  libraries meet.
- **Reason.** A touch must still light a lamp or bend a mesh, and the
  slots for that belong to Control Signals. With no crossing point,
  channels would rebuild them, which is the 1.x affordance problem
  again. The repository already has the pattern:
  `com.sonosthesia.procgeo.signals` (Reactive Geometry Phase 7).
- **Proposed by the planner, not confirmed:** the three forms of §12
  (a summary, the first K strands as lanes, a graph per stream); the
  rule that the bridge goes without what the public API does not
  offer.

### 20.7 Phases

- **Decision** (owner, 2026-12-16). Each phase ends with demo scenes.
  Full parity with 1.x may come in phases after the third.
- **Proposed by the planner, not confirmed:** 1, the core, with
  pointer and collision sources; 2, operations and the bridge; 3,
  interaction, XR and R3; 4, notes (MIDI, MPE, arpeggio, the
  instrument mappings, the account of every 1.x type); 5, the graph.
  Phases 1 to 3 have plans.
- **Decision** (owner, 2026-12-19). A sixth phase, contact detail, for
  Virtual Instrument, numbered 6 so that 4 and 5 keep their numbers;
  built the same day.
- **Decision** (owner, 2026-12-19). A seventh, pitched contacts, for
  Virtual Instrument's Phase 2 and Link's question of who writes a
  pitch; built on 2026-12-20 at the owner's request (§20.23).

### 20.8 The word "strand"

- **Decision** (owner, 2026-12-16). The study said "voice"; the owner
  found it too tied to sound and synthesizers and chose "strand" from
  four proposals (lane, strand, row, seat).
- **Reason.** A strand has no other meaning in the repository.

### 20.9 Names through a hub in the hierarchy

- **Decision** (owner, 2026-12-16), from three options: a hub scoped
  by the hierarchy, the Control Signal Target as the hub, or assets as
  names. Channels are declared on it statically.
- **Reason.** Prefabs carry their wiring and nothing is dragged. An
  asset as a name is an object field again, which is what
  `ScriptableChannel` was.
- **Cost.** Names are text. A name that does not resolve must be
  reported clearly, with the names that exist (§8).

### 20.10 Live channels do not scrub

- **Decision** (owner, 2026-12-16).
- **Reason.** A keyboard or a hand has nothing to scrub. A file of
  notes is another kind of source, a function of the time, and is in
  the backlog.

### 20.11 Sets collapse, begins and ends keep their time

- **Proposed by the planner, not confirmed.**
- **Reason.** Nothing planned needs two values of a field within a
  frame: handlers and operations run once per frame, MIDI output at
  60 Hz is finer than a controller's own rate, and the sound engine's
  streams ramp from one frame's value to the next. Not queueing sets
  removes the largest queue and the one overflow that could not be
  handled well.
- **Rejected.** A log of every update (study §8.1). It can be added
  beside the table if a consumer needs it.

### 20.12 Sound

- **Decision** (owner, 2026-12-16). Channels do not wait for Sound and
  do not shape it.
- The owner also said that day, of the first design, "Sound will have
  a dependency on Signals by the time we get there". With the
  separation that is no longer what a voice consumer needs: it needs
  channels and the sound engine (§11.4).
- **Decision** (owner, 2026-12-19). The voice consumer is built by a
  section of its own, [Virtual Instrument](../VirtualInstrument/Overview.md),
  in a package that depends on the channels core and on the sound
  engine. No channels package depends on either. What that section
  needs of a contact (its incidence, momentum, sharpness and more) is
  added to the `collision` and `touch` schemas and their sources here,
  in [Phase 6](Done/Phase6-ContactDetail.md), built on 2026-12-19
  (§10.4).

### 20.13 What the 1.x review showed

The study's §3 is the source of these rules, each a defect or a gap of
1.x that the model must make impossible:

| 1.x | Rule here |
| --- | --- |
| Hot or cold streams; one run per subscriber | The table is state; sets collapse; one step (§6) |
| Streams in flight not replayed | Invariant 6 |
| Values that hold scene objects | Invariant 2 |
| No time on values | Commands carry a time (§6) |
| The end has no data of its own | End reasons and final fields (§5.1, §4.1) |
| A release timer in every consumer | The tail (§5.4) |
| Derived streams lose their origin | `Parent` (§4.2) |
| A subclass per pairing of a payload with a component | One channel type, schemas as data |
| Leaked subscriptions, notes that stick, a pool never released | Invariant 7, the pool owns its objects (§11.1), and no subscription in the core |
| No test | §17 |

### 20.14 Measured costs (Phase 1)

Measured on 2026-12-16 by the explicit tests of the category
`ChannelsPerformance` (`ChannelsPerformanceTests`, plan M10): an
11th Gen Intel Core i7-11800H at 2.30 GHz, Unity 6000.7.0f1, a
windowed Editor with focus, code in Debug mode (the Editor's default),
working tree at commit `e446ece` with Phase 1 uncommitted. Each time is
the median of 7 runs of many calls, with the range; growth is 5 runs.
Allocation is read with the profiler counter *GC Allocated In Frame*,
shown to count by `AllocationProbeTests` (§17).

| What | Result |
| --- | --- |
| The step, 8 strands in use, no write, at capacity 16 / 256 / 1024 | 0.4 / 0.5 / 0.6 µs. Close, as invariant 11 asks: the cost follows the strands in use. 0 bytes |
| The step with every strand in use, 5 fields set per stream per frame (the writes counted), at capacity 16 / 256 / 1024 | 0.022 / 0.40 / 1.55 ms, about 1.4 to 1.5 µs per stream. 0 bytes. The writes were not timed apart from the step; each `Set` looks up the stream and the field, so Phase 2 may want a way to set a row at once |
| Growth by `Reserve`, schema of 6 floats, each doubling from 16 to 1024 | 16→32: 0.007 ms, 15 KB; 32→64: 0.008 ms, 29 KB; 64→128: 0.011 ms, 59 KB; 128→256: 0.017 ms, 116 KB; 256→512: 0.023 ms, 234 KB; 512→1024: 0.044 ms, 471 KB (one run of the last took 4.8 ms; not explained). About 460 bytes per strand, of which the six floats are 48: the strand state, the pending lists and the lookup take the rest |
| A stream pool, 2 handlers per object, a frame in which every stream sets one field, at 8 / 64 / 256 streams | 2.8 / 25 / 97 µs. 0 bytes |
| The same pool when every stream ends and a new one begins in one frame | 0.037 / 0.39 / 2.4 ms. 0 bytes. Not timed apart: deactivating and activating the objects is a likely part, which a pool told not to deactivate would avoid |
| Each scene's scripts over 1000 frames after 1000 frames of warm-up (scenes 1, 2, 4 and 5 in Edit Mode at 60 frames per second; scene 3 in Play Mode over 1000 physics steps simulated by the test, a ball lifted every 25 steps) | 0 bytes in every scene, with 42, 12, 417, 44 and 80 streams begun while measured. The status text of the scenes is not in it: it is made again only when a number changes |

### 20.15 Measured costs (Phase 2)

Measured on 2026-12-16 by the explicit tests of the category
`ChannelsPerformance` (plan M11): `ChannelOperationPerformanceTests`
(the channels package), `BridgePerformanceTests` (the bridge) and
`ControlChannelsPhase2Measurements` (scene 6). Same machine and
conditions as §20.14: i7-11800H, Unity 6000.7.0f1, a windowed Editor
with focus, Debug code, working tree on `d4b75c3` with Phase 2
uncommitted; medians of 7 runs. Phase 1's six measurements, run again
in the same batch, gave the numbers of §20.14 to within the spread of
runs.

**The operations.** Each case writes four fields of every input stream
each frame and steps the hub. The cost of the operation is the frame
with it, less the same frame without it (the writes and the step of the
input row alone).

| Operation (set-up) | 8 streams | 64 streams | 256 streams |
| --- | --- | --- | --- |
| *Map* (a range, a step, a component) | 9 µs (1.2 µs a stream) | 104 µs (1.6) | 410 µs (1.6) |
| *Envelope* (*Hold*, scaled by a field) | 6.5 µs (0.8) | 54 µs (0.8) | 180 µs (0.7) |
| *Smooth* (One Euro on x, y, z) | 21 µs (2.7) | 134 µs (2.1) | 518 µs (2.0) |
| *Admit* (a range of a field, every stream admitted) | 13 µs (1.7) | 165 µs (2.6) | 466 µs (1.8) |
| *Merge* (two inputs, one live; an origin id) | 16 µs (2.0) | 76 µs (1.2) | 364 µs (1.4) |
| *Split* (in turn, two outputs) | 14 µs (1.7) | 108 µs (1.7) | 302 µs (1.2) |
| *Map*, then *Envelope*, then *Smooth* | 61 µs (7.6) | 368 µs (5.7) | 1375 µs (5.4) |

Every case: 0 bytes in steady frames. An operation costs about 1 to
2.5 µs a stream a frame in Debug code, which is about what the step
with five writes costs per stream (§20.14): an output row is a table
like any other, written by the operation as a source would. The chain
costs about the sum of its parts. The spread between runs is wide (up
to a third at 64 streams), so differences under a factor of 1.5
between operations mean little.

**The bridge.** One evaluation of a target whose graph reads a
channel through *Channel Signals* (the source's `Contribute` and the
graph together), with the hub stepped outside the timing:

| Graph | No stream | 8 streams | 64 streams |
| --- | --- | --- | --- |
| *Channel Summary*: count, begun, ended, three fields reduced | 4.5 µs | 8.3 µs | 19 µs (about 0.2 to 0.5 µs a stream) |
| *Channel Strands*, 8 strands: level, gate and begin of each | 9.4 µs | 21 µs | 20 µs (only 8 strands are read) |

Both: 0 bytes.

**Scene 6 at 8, 64 and 256 objects** (the scene's graph per object:
an envelope, an HSV colour, three routes into a material slot and a
light slot), with the hub step, the pool and every target's evaluation
in each frame:

| Objects | A frame | Per object | First begin of every object |
| --- | --- | --- | --- |
| 8 | 0.050 ms | 6.2 µs | 116 KB (14.5 KB each) |
| 64 | 0.34 ms | 5.3 µs | 807 KB (12.6 KB each) |
| 256 | 1.46 ms | 5.7 µs | 3.2 MB (12.6 KB each) |

0 bytes in steady frames. Beside spike K3 (§12.5: 4 to 5 µs per
target for a graph of nine operations, evaluation alone), a stream's
object costs about 1 µs more a frame for its share of the step, the
pool and the routes into two slots. The first begin of an object is
the pool making it (the prefab's objects and components) and the
target building its executor (about 3 KB of it); later begins of the
same object cost the target's rebuild only, 1.4 to 2.3 KB (§12.3), or
nothing when the pool keeps its objects active.

**Each scene's scripts over 1000 frames** after 2000 frames of warm-up
(Phase 2's scene tests, at 60 frames per second): 0 bytes in scenes 1
to 5 and 7, with 14, 60, 14, 121, 9 and 26 to 48 streams begun while
measured; scene 6, 1928 and 2304 bytes per begin in two runs (88
begins each), all of it the target's rebuild. The status texts are not
in it.

### 20.16 R3: how it is installed, and what it costs (Phase 3)

Found by Phase 3 M1 on 2026-12-17 (the plan's log has the detail).

**The install.** As R3's README says (D1), with one change of place:

| What | Version | Licence | From |
| --- | --- | --- | --- |
| `com.github-glitchenzo.nugetforunity` (NuGetForUnity) | 4.5.0 | MIT | its git URL, in `Unity/Packages/manifest.json` |
| `com.cysharp.r3` (`R3.Unity`, with `R3.Unity.Editor`, `R3.Unity.TextMeshPro`, `R3.Unity.XRInteractionToolkit`) | 1.3.1 | MIT | its git URL, in the manifest |
| R3 (the core library) | 1.3.1 | MIT | NuGet, through NuGetForUnity |
| Microsoft.Bcl.TimeProvider, System.ComponentModel.Annotations, System.Threading.Channels (R3's dependencies) | 8.0.0, 5.0.0, 8.0.0 | MIT | NuGet, with R3 |

- NuGetForUnity puts its packages under `Unity/Assets/Packages` by
  default, with `NuGet.config` and `packages.config` in `Unity/Assets`.
  There, Unity's preview importer failed on `Assets/NuGet.config` in a
  loop (about eight errors a second, hundreds in all), and Unity warned
  that it could not import it as a plug-in. NuGetForUnity's other
  placement, *In Packages Folder*, removed both: it keeps everything in
  an embedded package, `Unity/Packages/nuget-packages` (its own
  `package.json`, `NuGet.config`, `packages.config` and
  `InstalledPackages/`). Nothing of R3 is under `Unity/Assets`.
- No account, licence prompt or download outside the Package Manager
  and NuGetForUnity was asked for.
- Unity 6000.7 provides `Microsoft.Bcl.AsyncInterfaces` (10.0.0.8 is
  loaded in the Editor), so the README's extra step for recent Unity
  versions was not needed.
- **The DLLs are auto-referenced**, as NuGetForUnity imports them, so
  every assembly that does not override its references is offered R3.
  Making them explicit broke `R3.Unity.Editor`, which relies on it, so
  they were left so. Hence D2 is checked on what the compiled
  assemblies reference (§3, §13), not on import settings.
- A player build with IL2CPP was not made: no Windows IL2CPP module is
  installed, and the Android one is the sound section's target, which
  needs the owner's agreement (plan §7).

**After the install**, the Editor session that had done it allocated
456 bytes on a background thread every 15.6 ms (one Windows timer
tick), and so every allocation test whose window lasted more than a
tick failed with 456 bytes or a multiple: 20 tests across the bridge,
the channels scenes and procgeo's performance tests. The source was
not found in R3 or NuGetForUnity, neither of which runs a timer in the
Editor. After the Editor was restarted, every one passed. A first run
of the tests after installing a package should be made in a fresh
Editor.

**The cost** (Debug code, windowed Editor, i7-11800H):

| Case | Allocation | Time |
| --- | --- | --- |
| Phase 1's `1 Sequencer Lamps` (10 steps, a 4 s loop, 40 streams) as a hand-made `Subject` of `Subject`s | 160 B per stream; 0 B in frames of updates only. A late subscriber saw none of the streams in flight | |
| The same as a channel | 0 B per stream, 0 B per frame | |
| The adapter, 8 live streams, 1 subscriber on `Updated` and `Ended` of each: a frame where one stream ends and one begins | 176 B | 0.019 ms |
| The same, a frame of updates only | 0 B | 0.010 ms |

R3 costs an allocation per stream and per operator, as the study said
([Done/Preliminary.md](Done/Preliminary.md) §7); its per-frame path
does not allocate. That is the reason it stays at the edge.

### 20.17 XR: what is installed, and how it is kept off (Phase 3)

Installed by Phase 3 M7 on 2026-12-17 (D6; the plan's log has the
detail). Through the Package Manager, with no account, licence prompt
or other download asked for:

| What | Version | Licence | Why |
| --- | --- | --- | --- |
| `com.unity.xr.hands` (XR Hands) | 1.10.0 | Unity Package Distribution License | Hand joints, read by `XRHandsPoseProvider` |
| `com.unity.xr.management` (XR Plug-in Management) | 6.0.0 | the same | Loaders and their settings per target |
| `com.unity.xr.openxr` (OpenXR) | 1.19.0 | the same | The runtime for desktop headsets |
| `com.unity.xr.core-utils`, `com.unity.xr.legacyinputhelpers` | 6.0.0, 6.0.0 | the same | Pulled in by the above |

What the install wrote outside `Unity/Packages`:

- `Unity/Assets/XR`: `XRGeneralSettingsPerBuildTarget.asset` (settings
  for **Standalone only**, the OpenXR loader assigned, *Initialize XR
  on Startup* off), `Loaders/OpenXRLoader.asset`, and
  `Settings/OpenXR Package Settings.asset`, which holds a feature set
  for Standalone and one for Android, written by OpenXR itself. Every
  feature was off; hand tracking and the Oculus Touch controller
  profile were turned on **for Standalone only**, as defaults for the
  owner to confirm. Every Android feature is off, and Android has no XR
  settings, so no loader.
- `Unity/ProjectSettings/EditorBuildSettings.asset`: two entries in
  `m_configObjects` (`com.unity.xr.management.loader_settings` and
  `com.unity.xr.openxr.settings4`), which is how XR Management finds
  its settings. `ProjectSettings.asset` is unchanged, Android's player
  settings with it.

The project already took input from the Input System alone, so
OpenXR asked for no change there. After the install the Editor was
restarted before the allocation tests (§20.16), and every test
assembly gave the counts it gave before, apart from one timing check
of the sound section that failed once and passed three times alone. The Play Mode test
`XRNotStartedTests` shows that after entering Play Mode no XR device
is active, no XR display or input subsystem runs, XR Management does
not initialise on start and no loader is active.

### 20.18 What the scenes of Phase 3 showed (M9)

The seven scenes ([Demos](Demos.md) §7) passed their tests at the
first full run but two, and both of those were mistakes in the tests.
Their captures, opened and looked at, showed four faults that no test
had caught. Each is fixed, and two are now tested.

- **A vertex deformer on a parametric plane does nothing.** Procgeo
  runs vertex deformers in its path stage (geometry bound to a path:
  its tubes and branch trees) or on the surface stage (an imported
  model). A parametric plane has neither, so scene 5's deformers
  registered, took their slots' values and changed nothing. M0 had
  read how a deformer attaches to its host, not which hosts run it.
  Scene 5 now deforms a *Line Tube*, and its test checks that the host
  runs vertex deformers.
- **A rigidbody with no collider has an inertia of 1 on each axis.**
  Scene 4's wheel turned at 0.2 rad/s at most under torques of up to
  0.4 N·m. The builder now gives it a disc's inertia, and the Play
  Mode test reads its angular velocity.
- **Invisible actors make a scene hard to read.** Hands give touch
  actors that are triggers with no renderer; scene 6 showed two small
  boxes and nothing of the fingers. `HandJointDots` draws them.
- **Labels sized by guess overlapped.** The pad labels are now
  centred on their pads, at a size set so that 40 letters span 50 cm.

**Allocation is counted in frames.** The Editor allocated about
3.5 KB/s on threads other than the main one on 2026-12-17, measured
with the main thread asleep, before and after a restart. *GC Allocated
In Frame* counts every thread, so a window of 1000 frames measured in
bytes was rarely 0 even for scenes that allocate nothing. Split call
by call, the bytes came as single events of odd sizes (17 to 458
bytes) at no begin, gate or steal. Phase 3's scene tests count the
frames in which the meter moved: a cost per frame would show in all
1000, and a cost per begin in each frame that begins. A scene passes
with at most 10 such frames, and fewer than half its begins. They
read 2 or 3 frames on 2026-12-17. Scenes 5 and 7 allocate at each
begin by design: about 1.5 KB for scene 5 (a target rebuilt when its
pooled object comes back, §19) and about 146 bytes for scene 7 (R3's
inner observable and its operators, §20.16). Each stayed the same per
begin over four runs (1455 to 1547 bytes, and 136 to 147). The source of the Editor's allocation is not known
([Backlog](Backlog.md) §5).

### 20.19 Measured costs (Phase 3)

Measured on 2026-12-17 (M10) by the explicit tests of the category
`ChannelsPerformance`, on an i7-11800H, Unity 6000.7.0f1, windowed
Editor, Debug code, the working tree on `72c8ec3`. Each time is the
median of 7 runs, with the range of the runs in brackets. Reports are
in `Unity/Temp/ChannelsPerformance`. The other 16 measurements of the
category (Phases 1 and 2) passed in the same run.

| What | Per call | Allocation |
| --- | --- | --- |
| A physics step of four touch pads (`TouchSource.Tick` for each, then the hub's step), 2 actors | 0.061 ms (0.048 to 0.081) | 0 bytes in 500 steps |
| The same, 8 actors | 0.216 ms (0.165 to 0.238) | 877 bytes in 2 of 500 steps, 35 begins |
| The same, 32 actors (about 20 live, 2.7 begins a step) | 0.758 ms (0.601 to 1.475) | 2809 bytes in 4 of 500 steps, 185 begins |
| A frame of scene `1 Touch Pads`: 4 movers, 5 actors, 3 pads, its pool and the hub | 0.154 ms (0.129 to 0.205) | |
| A frame of scene `6 Hands`: 2 puppets, 2 hands of 6 actors, 3 pads, its pool, the hub with *Smooth* on two channels | 0.403 ms (0.358 to 0.580) | |
| The R3 adapter, 8 live streams, 1 subscriber on `Updated` and `Ended` of each: a frame where one stream ends and one begins | 0.028 ms (0.020 to 0.050) | 176 B |
| The same, a frame of updates only | 0.019 ms (0.017 to 0.026) | 0 B |

- **A touch step costs about 24 µs per actor with four pads.** Each
  actor is sampled once a step and tested against every pad from the
  transforms, with no broad phase. That is about 6 µs per actor and
  pad, and the cost grows with their product. A scene with many actors
  and many pads would want a broad phase: physics triggers, or a grid
  of the pads ([Backlog](Backlog.md) §5).
- **The allocations are the Editor's.** The steps with bytes are a
  few in 500, against tens or hundreds of begins (§20.18): no begin,
  end or step of the touch source allocates.
- **The adapter costs what M1 measured by hand** (§20.16): the same
  176 B where a stream ends and one begins, and nothing in a frame of
  updates. Its times are 0.01 ms above M1's, within the spread of runs
  that short.

### 20.20 What physics tells a source (Phase 6 spikes)

Measured on 2026-12-19 on the Mac (Apple M3 Pro, Unity 6000.7.0f1,
PhysX, `reuseCollisionCallbacks` on), by explicit tests that write to
`Unity/Temp/ChannelsSpikes` (`ContactSpikes`, Play Mode, and
`TouchSpikes`, Edit Mode, in the interaction package; S4 is
`CollisionDetailTests.S4_...`).

- **S1, at the first contact** (`OnCollisionEnter`):
  `relativeVelocity` is the velocity **before** the solver acted, the
  other body's minus this one's (a ball at 3 m/s onto a floor reads
  3 m/s while its own velocity already reads the 2.4 m/s of its
  bounce). `ContactPoint.normal` points from the other body towards
  this one. Every point has its own impulse. The impulse of that first
  step is **not** the whole impact: the solver spreads it, and the
  tests saw 0 to 0.6 of m·v·sin θ. So the source works the approach,
  the incidence and the momentum out from the velocities, and keeps
  `impulse` as the solver's.
- **S1, while it lasts** (`OnCollisionStay`): the bodies' velocities
  are those after the solver, and summing them times the step gives
  the bodies' actual displacement; so slide and twist are summed step
  by step from them.
- **S1, at the end** (`OnCollisionExit`): no contact point and no
  impulse; `relativeVelocity` is after the solver (the 2.4 m/s of the
  bounce). So `partSpeed` is read there, along the last normal kept
  from the stay.
- **S1, at rest and rolling:** a ball at rest and one rolling for 10 s
  on a floor each made one enter and no exit. The parting of a ball at
  rest that Phase 1 saw needs a bounce, which PhysX gives only above
  its bounce threshold (2 m/s by default): the hold is for the
  settling of a bouncing body (§20.21).
- **S3, `Physics.ComputePenetration`** for a sphere, a capsule and a
  cube entering a slab at 15° (the sphere and the cube also at 60°,
  where they go deeper): the direction is steady, and the depth is how
  far the actor's lowest point is under the top, to 10⁻⁵ m. The three
  runs at 15° had no change of direction over 1° and no decrease of
  depth. The two at 60° went past the middle of the slab; there the
  shortest way out is through the far face: the direction flips once
  and the depth decreases (18 steps in each). No
  smoothing was needed. A collider scaled after it was made needs
  `Physics.SyncTransforms` before the call, or it is tested at its old
  size.
- **S4, twist without drift:** a slab spun for 60 s on a kinematic
  plate that tilts ±5° and turns at 20°/s: the slab turned 7938.78°
  relative to the plate and `twist` read 7939.42°, the largest
  difference over the minute 0.646°. A kinematic plate's angular
  velocity is read (up to 0.361 rad/s), so its turn is taken off. The
  first form of D7 holds: `twist` about the moving normal, summed.
- **S5, bounces** (after the checkpoint, at the owner's question:
  `ContactSpikes.S5_...`, `Temp/ChannelsSpikes/S5.txt`). A ball thrown
  straight down at a floor, no gravity, at 0.1 to 3 m/s:

  | Bounce threshold | Materials (bounciness, combine) | Comes back |
  | --- | --- | --- |
  | 2 m/s (the project's) | any: 0.5 average on a default floor, 0.5 and 0.6 average, 1 maximum, 0.8 and 0.8 maximum | **nothing at 1.9 m/s and below**; at 2.1 and 3 m/s 0.25, 0.55, 1.0, 0.8 of the speed |
  | 0.5 m/s | the same | nothing at 0.5 and below; from 1 m/s the same shares |
  | 0.1 m/s | the same | nothing at 0.1; from 0.25 m/s the same shares |
  | 0.2 m/s | 0.7 and 0.7 maximum, radius 0.06 or 0.5 m, discrete or continuous dynamic | 0.59 to 0.64 below about 1 m/s, 0.70 from 1.1 m/s; continuous speculative 0.57 to 0.64 throughout |

  So the materials set how bouncy a contact feels, exactly, and the
  threshold decides whether a slow one bounces at all: no material
  makes a ball bounce below it. Below about 1 m/s PhysX gives back a
  little less than the material says.

### 20.21 A contact at rest: what M4 measured

D9 asked for a hold, with defaults from measurements. Measured on
2026-12-19 (`CollisionDetailTests.M4_...` and
`ControlChannelsPhase6PlayModeTests.M4_...`, explicit; reports in
`Unity/Temp/ChannelsSpikes/M4.txt` and
`Unity/Temp/ControlChannelsScenes/m4.txt`):

| Case, no hold | Streams | Gaps between a parting and the next contact (time / how far apart) |
| --- | --- | --- |
| A ball at rest, 10 s | 1 | none |
| A ball rolling at 1 m/s, 10 s | 1 | none |
| Dropped 0.5 m, bounciness 0 | 1 | none |
| Dropped 0.5 m, bounciness 0.3 | 2 | 80 ms / 4.7 mm |
| Dropped 0.5 m, bounciness 0.55 | 2 | 340 ms / 121 mm |
| Scene 3's ball, dropped 2 m | 4 | 640 ms / 474 mm, 380 / 153, 200 / 37 |
| Scene `3 Collisions`, 20 s | 110 | 102 gaps, the shortest 200 ms / 28 mm |

Scene `3 Collisions` run with and without a hold of 0.1 s gave the
same 110 streams and no rejoin. The one gap a hold would join is the
settling bounce (80 ms, 4.7 mm). Hence the defaults: **0.1 s and
5 mm beyond the contact offsets**. Measuring from the moment of the
exit did not work: PhysX reports the exit only when the surfaces are
further apart than the sum of the two colliders' contact offsets
(about 2 cm with the defaults), so the distance is counted from the
gap the bodies had while they touched, beyond those offsets. The
scene run was made with 10 mm; at 5 mm nothing changes, the shortest
gap being 28 mm and 200 ms.

### 20.22 Measured costs (Phase 6)

Measured on 2026-12-19 by the explicit tests of the category
`ChannelsPerformance` (`ContactDetailPerformanceTests`), on an Apple
M3 Pro, Unity 6000.7.0f1, windowed Editor not focused, Debug code, the
working tree on `f4b85f4`. Medians of 7 runs. Reports in
`Unity/Temp/ChannelsPerformance`.

**S2: the wider rows.** A frame of 256 live streams: the changing
fields a source writes each step set on each stream, then the hub's
step.

| Row | Floats | Fields set | Per frame | Per stream |
| --- | --- | --- | --- | --- |
| `collision`, Phase 1 | 14 | 2 | 0.0552 ms | 216 ns |
| `collision`, Phase 6 row, Phase 1 writes | 32 | 2 | 0.0575 ms | 224 ns |
| `collision`, Phase 6 | 32 | 7 | 0.1771 ms | 692 ns |
| `touch`, Phase 3 | 17 | 8 | 0.1996 ms | 780 ns |
| `touch`, Phase 6 row, Phase 3 writes | 38 | 8 | 0.2055 ms | 803 ns |
| `touch`, Phase 6 | 38 | 14 | 0.3571 ms | 1395 ns |

No run allocated. **The width costs 3 to 4 %; the writes cost about
85 ns each.** So the first form of D1 was kept: the fields are in the
registered schemas, and a channel pays for the fields it is written
(a schema without them is not written them). Setting a row in one
call would take most of the cost of the writes away
([Backlog](Backlog.md) §5).

**A touch step** (4 pads, 8 actors, 695 begins over the run): 0.0376
ms with the fields of Phase 3, 0.0441 ms with those of Phase 6, 0.0379
ms with Phase 3's again: **+17 %**.

**A collision step** (M8, `CollisionDetailTests.M8_...`, Play Mode):
64 boxes sliding and turning on a plate, each a live stream, the whole
physics step timed (simulation, the source's check, the hub's step),
medians of 7 runs of 50 steps:

| Source | Per step | The source, per stream |
| --- | --- | --- |
| Disabled (physics and the callbacks' dispatch) | 0.0698 ms | |
| Writing the fields of Phase 1 (a 14-float schema) | 0.0961 ms | 412 ns |
| Writing the fields of Phase 6 | 0.1314 ms (0.1311 again) | 959 ns |

The detail more than doubles what the source costs a stream, about
0.55 µs more: reading every contact point, two point velocities and
seven more writes. The whole step is 37 % dearer at 64 contacts.
**Allocation:** none per step, begins and partings included
(`TheSourceAllocatesNothingPerStep`: at most 3 frames of 120 with
bytes, the Editor's; the touch source's own test as in Phase 3).

### 20.23 Pitched contacts in the core (Phase 7)

Three packages needed the pitch of the object a contact met, and each
had found it its own way: Virtual Instrument's `GesturePitch`, Link's
`LinkPitch`, both looked up from a stream's `source` through the
registry of endpoints, and Link's `LinkPitchOperation`, which copied a
whole contact channel into a pitched one to add one field. The owner
decided on 2026-12-19 that the component and the pitched schemas are
this section's, and that the sources write `pitch`
([Phase 7](Done/Phase7-PitchedContacts.md) §2.1). The reasons:

- **A fixed field is set when a stream begins, and the source begins
  it.** The source already knows its target; anyone after it has to
  find the target again from an identifier, or copy the stream.
- **One component, not three.** `GesturePitch` and `LinkPitch` held
  the same number for the same purpose. Each section that kept its own
  would make an instrument author put two components on every key.
- **Schemas of the core, not a hub row.** A hub row can add
  `pitch:fixed` to `touch` (§8), but the schema it makes is named
  `touch+pitch`, and it is not the one `Link/Specs/Channels.md` names
  and the hub knows. The three names were already in Link's
  specification; the core now registers them, built from the plain
  schemas (D5), so they cannot drift apart.
- **The change to Link.** The core refuses a second schema of a name
  already registered, and Link's bridge registered these three. In the
  same change that added them to the core, `LinkPitchedSchemas` was
  made to hand back the core's schemas and register nothing (the
  plan's rule 2, the only change outside this section's packages).
  Virtual Instrument retired `GesturePitch` in its Phase 2, and Link
  its three classes on 2026-12-23.
- **What it costs.** Nothing measurable: one walk up a short hierarchy
  and one write at a begin, nothing per step. Not measured further.
