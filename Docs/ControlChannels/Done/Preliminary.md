# Control Channels - Preliminary study

A review of the channel and interaction packages of Sonosthesia 1.x, and
ideas for building the same concept again in the 2.0 packages of this
repository.

**Status: written on 2026-12-15. Nothing is built and no decision is
taken.** This is a study for the owner to react to. It is not one of the
four documents of a section (`Overview.md`, `Design.md`, `Demos.md`,
`Backlog.md`); the owner asked for it before the section starts. When
the section starts, what is kept goes into those documents and this file
moves to `Done/`.

What was read:

- The 1.x repository,
  [sonosthesia-unity-packages](https://github.com/jbat100/sonosthesia-unity-packages),
  at commit `37996b68` (2026-01-16), packages at version 1.12.0:
  `com.sonosthesia.channel` and `com.sonosthesia.interaction` in full,
  and the packages built on them: `touch`, `pointer`, `collide`,
  `trigger`, `midi`, `instrument`, `link`, `sequencer`, `arpeggiator`,
  `spawn`, `vfx`, `fmodinteraction` and `deforminteraction`.
- In this repository: Control Signals
  ([Overview](../../ControlSignals/Overview.md),
  [Design](../../ControlSignals/Design.md)), Sound
  ([Design](../../Sound/Design.md) §2.11 and §9, the
  [Phase 4 plan](../../Sound/Done/Phase4-FineGrainedControl.md)) and
  [XR Interaction](../../XRInteraction/Overview.md).

The findings on the 1.x code come from reading it. Nothing was run, so
each defect in §3.5 is a reading of the code, not a reproduced failure.

## Contents

1. [Summary](#1-summary)
2. [What a channel is in 1.x](#2-what-a-channel-is-in-1x)
3. [Review of the 1.x code](#3-review-of-the-1x-code)
4. [What 2.0 already has](#4-what-20-already-has)
5. [Aims of a rewrite](#5-aims-of-a-rewrite)
6. [Common ground for both tracks](#6-common-ground-for-both-tracks)
7. [Track A: with R3](#7-track-a-with-r3)
8. [Track B: without R3](#8-track-b-without-r3)
9. [The two tracks compared](#9-the-two-tracks-compared)
10. [The front end](#10-the-front-end)
11. [How the 1.x features map](#11-how-the-1x-features-map)
12. [Spikes and questions](#12-spikes-and-questions)

## 1. Summary

- A 1.x channel is a stream of streams. Each inner stream has an
  identifier, a value that changes while it lives, and an end. It is a
  MIDI note (on, aftertouch, off) made general. The idea is sound and is
  the part worth porting.
- The 1.x implementation has three kinds of problem. The model leaves
  too much open (hot or cold streams, values that are object references,
  no time stamps, no notion of a tail after the end). The Unity side
  needs a concrete subclass for every pairing of a payload type with a
  component, and wires everything through object fields and
  `GetComponent` conventions. And there are defects: leaked
  subscriptions, notes that can stick, a handler that never releases its
  pooled object. There are no tests.
- 2.0 already has most of what a rewrite needs: typed signals and
  events with time offsets, a compiled graph, lanes, a source contract
  that resolves names at setup, slots, and in the sound engine a voice
  model with per-note expressions.
- The central idea of this study: **a channel with a fixed number of
  voices is a set of lanes.** Stream `k` occupies voice `k`; each field
  of the stream is one lane of a continuous signal; its start and end
  are events on the same lane. Seen this way, a channel can enter the
  existing graph through the existing request-source contract, and most
  of what 1.x did with configuration assets and "extractors" becomes
  ordinary graph nodes.
- Two tracks are described. **Track A** keeps the 1.x shape,
  `Observable<Observable<T>>`, on R3. It is the most expressive in code
  and the furthest from the 2.0 rules (no allocation, deterministic
  time, graphs compiled to data). **Track B** is a table of voices
  updated once per frame, with no dependency. It fits 2.0 directly and
  is weaker for one-off temporal logic written in code.
- The suggestion is to make Track B the core and, if the owner wants
  the reactive style, to offer R3 as an optional adapter package on top
  of it. The spikes in §12 are meant to test that suggestion, not to
  assume it.

## 2. What a channel is in 1.x

### 2.1 The contract

```csharp
public interface IChannel<T> : IChannel          // IChannel: Ids, a reactive collection of Guid
{
    IReadOnlyReactiveDictionary<Guid, T> Values { get; }                 // latest value of each live stream
    IObservable<KeyValuePair<Guid, IObservable<T>>> Observable { get; }  // every new stream
    void Push(KeyValuePair<Guid, IObservable<T>> pair);                  // add a stream
}
```

`Channel<T>` is a `MonoBehaviour` and `ScriptableChannel<T>` a
`ScriptableObject`; both wrap `ChannelImplementation<T>`. `Push`
subscribes to the stream to keep `Ids` and `Values` up to date, then
passes the pair to the subscribers of `Observable`. `ChannelDriver<T>`
is the helper for producers: `BeginStream`, `UpdateStream`, `EndStream`
over one `BehaviorSubject<T>` per stream.

### 2.2 The parts built on it

```mermaid
flowchart LR
    subgraph Producers
        TS[TouchSource<br/>physics triggers]
        PS[PointerSource<br/>EventSystem]
        CS[CollideSource<br/>collisions]
        MS[MIDI / MPE note source]
        SQ[ChannelSequencer]
    end
    subgraph Transformers
        AF[ChannelAffordance<br/>event to note]
        LK[ChannelLink<br/>map T to U]
        AR[Arpeggiator, Aftertoucher]
        MG[Merger, Dispatcher]
        TN[TouchNode<br/>limits, parent chain]
    end
    subgraph Consumers
        SK[MIDI / MPE note sink]
        IN[ChannelInstantiator<br/>prefab per stream]
        AC[Affordances<br/>trigger, peak, torque, drag,<br/>VFX, FMOD, mesh noise]
        CT[Channel count signal]
    end
    Producers --> Transformers --> Consumers
    Producers --> Consumers
```

| Role | 1.x types | What it does |
| --- | --- | --- |
| Producer | `TouchSource`, `PointerSource`, `CollideSource` | One stream per contact, pointer or collision. The value is an event struct (`TouchEvent`, `PointerEvent`, `CollideEvent`) that names the two endpoints |
| Producer | `MIDINoteChannelSource`, `MPENoteChannelSource` | One stream per held note. MPE caches slide, pressure and bend per MIDI channel and folds them into the note |
| Producer | `ChannelSequencer<T, TElement>` | Plays an authored list of streams with delays and durations |
| Admission | `InteractionGate` on endpoints, `InteractionAffordanceGate` on affordances, `InteractionLayerMatch`, `TouchNode` | Decide whether a stream may start: layers, domains, direction of approach, hand shape; a maximum of concurrent streams with *Block* or *Switch* (end the oldest) |
| Transformer | `ChannelAffordance<TValue, TEvent>` (`MIDINoteAffordance`, `MPENoteAffordance`) | Turns an interaction stream into a value stream on another channel, through "extractors" read from a configuration asset |
| Transformer | `ChannelLink<TSource, TTarget>` | Maps each value, with the first value of the stream as a reference (`MIDISpawnChannelLink`) |
| Transformer | `ScheduledArpeggiator<T>`, `Aftertoucher<T>` | Derives new streams from one stream on a schedule; modulates a stream every frame |
| Transformer | `ChannelMerger`, `ChannelDispatcher` | Many channels into one; one channel into several in turn |
| Consumer | `ChannelInstantiator<T>` and `IStreamHandler<T>` | Takes a pooled prefab per stream. Handlers on the prefab drive signals from the stream, and say when they have finished, which may be after the stream ends (a fade out) |
| Consumer | `InteractionAffordance<TEvent>` and `AffordanceController` | One controller object per stream with `Setup`, `Update`, `Teardown`. Subclasses: `TriggerAffordance`, `PeakAffordance`, `SchedulerAffordance`, `TorqueAffordance`, `DragAffordance`, `VFXEventAffordance`, `FMODEmitterAffordance`, `MeshNoiseAffordance`, `PathNoiseAffordance` |
| Consumer | `MIDINoteChannelSink`, `MPENoteChannelSink` | Note on at the first value, aftertouch, slide and bend on changes, note off at the end. MPE gives each stream a member channel |
| Reduction | `Trigger` and `TriggerImplementation`, `ChannelCountSignal` | Many streams into one float signal: each stream is an entry with a value and an envelope weight, combined by sum, max, min or weighted mean; or simply the number of live streams |
| Settings | `InteractiveEnvelopeSettings`, `InteractiveTriggerSettings`, static and dynamic extractors | How a number is read from a stream: once at the start (static) or followed (dynamic), then shaped by an attack envelope, held, and released with a duration that is itself extracted from the final value |

### 2.3 What the approach makes possible

These are the capabilities a port must keep. The 1.x types are only one
way to provide them.

1. **Identity.** Two streams on the same key, or two fingers on one
   surface, stay separate from start to end, across every hop.
2. **A life cycle.** A start with initial values, updates, an end.
   Consumers allocate at the start and free at the end.
3. **A tail owned by the consumer.** The sound, the deformation or the
   prefab may outlive the stream by a release time that depends on how
   the stream ended.
4. **A reference at the start.** Mappings can use the first value: the
   drag from where a touch began, pitch fixed at the start while
   pressure follows.
5. **Admission.** Gates, layers, limits on concurrent streams with a
   stated rule when the limit is reached, and a way to end streams from
   outside (`ZoneTouchStreamKiller`).
6. **Mapping across domains.** Touch to MPE note, MIDI note to spawn
   payload, collision to FMOD parameters.
7. **One instance per stream.** A prefab, a particle burst, an emitter,
   a synthesizer voice.
8. **Reduction.** Any number of streams folded into one signal.
9. **Derivation.** New streams made from a stream (arpeggio).

## 3. Review of the 1.x code

### 3.1 The model

- **Hot or cold is not defined.** `Push` accepts any `IObservable<T>`.
  Sources push a `BehaviorSubject` (hot, replays the latest value);
  `ChannelSequencer` pushes `Observable.Return(start).Concat(Timer)`
  (cold); `ChannelLink` pushes a cold `Select` chain; `Aftertoucher`
  pushes a `CombineLatest` with `EveryUpdate`. Every hop subscribes
  again: the channel itself (for `Values`), each consumer, and
  `InteractionAffordance` twice (once for the first value, once for the
  controller). On a cold stream each subscription is a separate run. A
  sequenced stream therefore runs one timer per subscriber, and a
  `ChannelLink` runs its mappers once per subscriber per value, so a
  mapper with a random driver (`MIDIFaderMapper`, `Driver.Random`)
  gives each consumer a different value.
- **Streams in flight are not replayed.** `Observable` is a plain
  `Subject`. A consumer enabled after a stream began never sees it, so
  behaviour depends on the order in which objects are enabled.
- **Values are references, not data.** `TouchEvent` holds an
  `ITouchData` object with the collider, the source and the actor;
  `TouchSource.UpdateStream` re-emits the same struct every
  `FixedUpdate` (`subject.OnNext(subject.Value)`) as a tick.
  `PointerEvent` holds the `PointerEventData` that the EventSystem
  reuses. `CollideEvent` holds a `Collision`. A stream cannot be
  recorded, replayed, sent over a network or produced in a test without
  a scene.
- **No time on values.** Everything reads `Time.time`, in sources,
  envelope sessions, trigger entries and handlers. There is no time
  stamp on a start, an update or an end, no timing below the frame, and
  no way to run the same streams at another time or backwards. Updates
  arrive at the rate of whatever produced them (`FixedUpdate`, pointer
  events, MIDI messages) while consumers evaluate in `Update`.
- **The end has no data of its own.** `EndStream(id, value)` is one more
  `OnNext` followed by completion. A consumer cannot tell a final value
  from an update, nor why the stream ended (released, killed by a node,
  source disabled, error). §3.5 row 6 is a defect that follows from
  this.
- **The tail is written again in every consumer.** `TorqueAffordance`,
  `FMODEmitterAffordance` and `MeshNoiseAffordance` each start their own
  `Observable.Timer` for the release; `IStreamHandler` returns a second
  observable for "handler finished". The model knows "stream ended" and
  not "voice finished".
- **Derived streams lose their origin.** The arpeggiator gives each
  derived stream a new `Guid` with no link to its parent.
- **`Values` costs on every hop.** Each channel a stream passes through
  subscribes to it and writes a `ReactiveDictionary` on every update,
  which also raises a replace event. A touch stream pushed to the
  source's node, the actor's node, each parent node and a relay is
  mirrored that many times per physics step.
- **A payload is a closed struct.** `MIDINote`, `MPENote`,
  `SpawnPayload`. Which fields may change during a stream is not stated
  anywhere: `MIDINoteChannelSink` checks at run time that channel, note
  and velocity did not change and logs an error if they did.

### 3.2 The Unity side

- **A subclass per pairing.** Unity cannot serialize an open generic
  component, so each pairing of an event type with an affordance needs
  a concrete class and usually a concrete configuration asset
  (`TouchTriggerAffordance`, `PointerTriggerAffordance`,
  `CollideTriggerAffordance`, `MIDINoteTriggerAffordance`, ... and
  `TouchMPENoteConfiguration : MPENoteConfiguration<TouchEvent,
  MIDIPitchExtractorSettings<TouchEvent>, FloatTouchStaticExtractorSettings,
  FloatTouchDynamicExtractorSettings>`). In the nine packages built on
  channels, 109 of the 206 runtime files are 13 lines or shorter,
  nearly all of them empty classes that close a generic type. The code
  says so itself: "The number of handler subclasses multiplied by the
  number of concrete typed subclasses is getting unwieldy"
  (`StreamHandler.cs`).
- **Wiring through object fields.** Every link is an
  `InterfaceReference<IChannel<T>>` field on a component: source to
  channel, channel to affordance, affordance to relay, affordance to
  output channel, sink to channel, sink to MIDI output. The data flow of
  a scene exists only as these fields, spread over many objects.
  `ScriptableChannel` exists to cross scene boundaries.
- **Wiring through conventions that cannot be seen.**
  `ChannelAffordanceController` pushes the output stream to any
  `IChannel<TValue>` it finds with `GetComponent` on the actor and on
  the source. `TouchSource` pushes to the source's node and to the
  actor's node. `AffordanceGroupInputs` collects channels with
  `GetComponent` from a group. `ZoneTouchStreamKiller` finds a channel
  with `GetComponentInParent`. None of this appears in an Inspector.
- **Mapping lives in enums.** An extractor is a serialized settings
  class with an enum (`Custom`, `Constant`, `Velocity`, `Distance`,
  `Twist`, `Height`), axes, a processor chain, and a property drawer
  per event type. An interactive envelope adds *Bypass*, *Pulse* or
  *Hold*, an attack extractor, a release extractor and an optional One
  Euro filter. This is a small mapping language written as Inspector
  fields, repeated for touch, pointer, collide, MIDI note and MPE note.
  It is the work a graph does.
- **Many parts for one behaviour.** A surface that plays MPE notes from
  touch needs: a `TouchSource`, its `TouchNode`, a `TouchActor` with
  its node on each finger, a `TransformDynamicsMonitor` on each
  endpoint (added automatically), a `TouchMPENoteAffordance`, a `TouchMPENoteConfiguration`
  asset, an `MPENoteChannel`, an `MPENoteChannelSink` and the MIDI
  output, with six or more object references between them.
- **Little to look at.** The only view of a running channel is a *Debug
  State* button that logs the number of streams.

### 3.3 Dependencies

- **UniRx and UniTask.** UniRx is the base of every package. Its author
  now presents R3 as "the new future of dotnet/reactive and UniRx".
- **XR in the core.** `com.sonosthesia.interaction` depends on the XR
  Interaction Toolkit (2.5.4) and XR Hands, for `InteractionLayerMask`
  on every endpoint and for one hand-shape gate. Pointer and collision
  sources carry that dependency too.
- **Depth.** `interaction` depends on ten Sonosthesia packages and
  `touch` on fourteen. A pairing of two domains needs a package of its
  own (`fmodinteraction`, `deforminteraction`, `link` for MIDI to
  spawn), so the number of bridge packages grows with the product of
  the domains.

### 3.4 Cost at run time

- Each stream allocates a `Guid`, a `BehaviorSubject`, a controller,
  several session objects and closures, and one subscription per hop.
- `ATouchSource.FixedUpdate`, its trigger callbacks and
  `TouchNode.RequestPermission` use LINQ with closures on every physics
  step.
- Log calls build their interpolated string before the log switch is
  tested, on every stream start, update and end.
- `ChannelImplementation.Register` searches the list of identifiers on
  every value.

None of this was measured. It matters here because the 2.0 signal path
allows no allocation in steady state (Control Signals invariant 2).

### 3.5 Defects found by reading

| # | Where | What the code does | Effect |
| --- | --- | --- | --- |
| 1 | `ScriptableChannel.Push` | Calls `_implementation.Push`, the field, where every other member uses the lazy `Implementation` property | A null reference if `Push` is the first call. The implementation is never disposed, so with domain reload off its state survives between Play sessions |
| 2 | `ChannelCountAffordance.OnEnable` | Subscribes to each input and never adds the subscription to `_subscriptions`; iterates the inputs as `AbstractChannel` | Subscriptions are never disposed and double on each enable. A `ScriptableChannel` input would fail the cast |
| 3 | `EvaluationStreamHandler` | Subscribes with an `OnNext` only and never calls `Complete` when the stream ends | Its "finished" observable never completes, so `ChannelInstantiator` never returns the prefab to the pool |
| 4 | `ChannelImplementation.Push` | Keeps no handle on its subscription to the stream | Callbacks reach a disposed collection if the channel is destroyed while streams live. A stream counts in `Ids` only after its first value |
| 5 | `ChannelDriver`, `TouchSource`, `PointerSource`, `CollideSource` | Dispose the `BehaviorSubject` straight after `OnCompleted`. `BeginStream` with an identifier in use replaces the earlier subject | A late subscriber meets a disposed subject where it should receive a completion (to confirm against UniRx). The replaced stream never ends |
| 6 | `MIDINoteChannelSource` with `MIDINoteChannelSink` | The source ends a stream by emitting the note-off as a last value. The sink rejects any value whose velocity differs from the first | An "Unexpected velocity mismatch" error on every note whose release velocity differs from its attack velocity, which is the usual case |
| 7 | `MPENoteChannelSink` | Searches member channels with `i = 1; i < 15`. With *Force Channel 0* it releases channel 0, not the channel it took. Inner subscriptions are not kept | 14 member channels where MPE has 15. With the debug flag on, no channel is free after 14 notes. Disabling the sink does not end the notes in flight. The MIDI note sink shares the last point |
| 8 | `PointerSource`, `PointerEvent` | `IInteractionEvent.StartTime` returns 0, not the field. `Actor` is null. No `OnDisable` | Age and envelopes that read the interface see time 0. A stream whose pointer-up is never delivered stays alive |
| 9 | `CollideSource` | Uses the `Collision` object as a dictionary key and stores it in the event. Logs unconditionally in `FixedUpdate` for every residue entry | Unity reuses `Collision` instances between callbacks by default, so the key does not identify a contact and the stored data changes under the consumer |
| 10 | `ATouchSource.AttemptStream`, `EndStream` | The *Auto End* timer is never cancelled, and `EndStream` removes the entry by actor, not by stream | If the actor has started a new stream when the old timer fires, the new entry is removed and the old identifier cleaned up: the new stream never completes. `FixedUpdate` also checks the gates twice in a row |
| 11 | `TouchNode.RequestPermission` | Walks up the parents and applies this node's *Per Collider* and *Conflict Resolution* to each of them | An ancestor's own *Per Collider* and *Conflict Resolution* are ignored when the request comes from a child (its *Max Concurrent* is used). `TouchNodeAvailability` reads the ancestor's setting, so the two can disagree |
| 12 | `InteractionAffordance.OnStream` | Awaits the first value in an `async UniTaskVoid`. Gates run once, on that value | A stream that completes with no value throws inside the task. An affordance gate that closes later has no effect. Only the endpoint gates are checked again, by `ATouchSource` with *End On Gates* |
| 13 | `ScheduledArpeggiator.HandleStream` | Keeps neither the per-stream arpeggiator nor its subscriptions | Disabling the component does not stop arpeggios in flight |
| 14 | `ChannelSequencer.PlayElement` | The `HOT` branch is dead code; if enabled it would push each stream twice | None today |
| 15 | `StaticArpeggiator`, `FloatBinsSession`, `MIDIControlAffordance` | Empty shells | Features that look present and are not |

There is no test in any package of the repository.

### 3.6 What not to port

The `Guid`-keyed `IObservable` of pairs as the public contract; the
reactive mirror of values on every hop; payloads that hold scene
objects; the generic component hierarchy and its concrete subclasses;
extractor settings and their drawers; `ScriptableChannel` as a relay;
`InterfaceReference` links; `Time.time` anywhere but the edge; XR types
in the core.

## 4. What 2.0 already has

| Need of channels | What exists | Where |
| --- | --- | --- |
| Typed values | Value types with a width, a default and a blend rule, in one float register file | Control Signals [Design](../../ControlSignals/Design.md) §4, §18.3 |
| Moments | Events: `(timeOffset ≤ 0, payload)` per frame, sorted, bounded, drops counted | §7.3 |
| Many of the same thing | Lanes: one wire carries up to 64 keyed signals; a chain drawn once runs per lane; a route group fans the outputs out to a row of objects | §5.4, §18.9 |
| Signals named by the graph | Request sources: the graph asks for `namespace:signal;key=value`, the source claims what it can answer, names resolve once | §9.4 |
| Destinations | Slots with handles, for values and for events; physics, particles, materials, text, geometry | §10.2 |
| One event, one shape | `Envelope`: N voices per node, steals the oldest, sum or max | §7.4 |
| Deterministic time | `ControlTimeStep`: state integrates forward only and resets on a seek | §8, invariant 3 |
| Voices with identity | The sound engine: a handle per note, sample-frame timing, two expressions per note; per-voice offsets and streams are planned | Sound [Design](../../Sound/Design.md) §2.11, §9.2; [Phase 4](../../Sound/Done/Phase4-FineGrainedControl.md) |
| Notes from a file | XAS 2 streams of notes and drum hits, with requests about the past and the future | Control Signals Design §12.1, [Demos](../../ControlSignals/Demos.md) (*8 Notes*) |

What is missing is exactly the channel: a set of things that come and
go at run time, each with an identity and several values. Today the
graph has static lanes and anonymous events. An event carries one
payload and has no duration (Design §18.3), so "this note, still held,
with this pressure" cannot be said.

Three constraints of 2.0 weigh on the design:

- **Graph Toolkit.** A graph is compiled to data on save. Graph Toolkit
  offers no port for a custom type, no dropdown filled from an asset and
  no editable list option (Design §17, §18.11). A "channel wire" needs a
  spike before it is assumed.
- **The invariants.** No allocation in steady state, time through
  `ControlTimeStep`, strings resolved at setup, problems reported and
  not thrown (`Unity/AGENTS.md`).
- **The areas.** Sound has no dependency on Control Signals by the
  owner's decision. XR Interaction is to arrive as a source. A channel
  layer touches both, so where it lives is the owner's decision (§12.2).

One word needs care. "Channel" already means three other things in this
repository: a named curve on a Control Curve clip, a per-vertex value
for materials in `com.sonosthesia.procgeo` (`Runtime/Channels`), and the
*Channel* option of the XAS onset nodes. MIDI adds a fourth. The section
is named Control Channels; in code, names such as `ControlStream` and
`Voice` for the inner things would avoid most of the confusion.

## 5. Aims of a rewrite

From the owner's brief:

1. **A better front end.** One place where a mapping can be seen and
   changed. Fewer components. A live view of the streams.
2. **Integration with Graph Toolkit and the 2.0 signals.** Channels
   processed by the same graph, with the same nodes where possible.
3. **No object fields for links and set-up.** Sources and consumers
   know names; something else connects them.

Added by this study, from §3 and §4:

4. **Values are plain data** with time stamps, so that streams can be
   recorded, tested without a scene and produced from a file.
5. **One definition of the life cycle,** including the tail and the
   reason for the end.
6. **The 2.0 invariants hold** wherever channels meet the signal graph.
7. **Live and file sources behave alike.** A note from a keyboard and a
   note from an XAS file drive the same consumers, and the file case
   scrubs.

Five scenarios would serve to judge any design. Each is taken from
something 1.x does or 2.0 plans:

| # | Scenario | Tests |
| --- | --- | --- |
| S1 | A pad where each finger is a voice of the sound engine, with pitch fixed at the touch and two values that follow the finger | Identity, static and dynamic fields, a consumer with voices. The Sound Phase 4 plan builds this with code of its own (`TouchSurface`) |
| S2 | A MIDI or MPE keyboard that lights one pooled object per note, each fading after release, plus one "any key held" signal | Instance per stream, tail, reduction |
| S3 | The notes of an XAS 2 file on a Timeline (the streams that the *8 Notes* demo scene shows per stem) driving the consumers of S2, scrubbed back and forth | File source, determinism |
| S4 | An arpeggio derived from held notes | Derivation, timing below the frame |
| S5 | Collisions between rigid bodies as short streams that end by themselves, driving particle bursts and a deformation | Physics rate, automatic end, many short streams |

## 6. Common ground for both tracks

These ideas do not depend on the choice between the tracks.

### 6.1 A stream is a record with a schema

A channel declares its **fields**: a name, a value type from the
existing registry, and whether the field is fixed at the start or may
change.

| Channel | Fixed at the start | May change |
| --- | --- | --- |
| Note | `pitch`, `velocity` | `pressure`, `slide`, `bend` |
| Touch | `source`, `actor`, `startPosition` | `position`, `velocity`, `distance`, `twist`, `curl`, `pinch`, `colliding` |
| Collision | `source`, `actor`, `impulse`, `point`, `normal` | `relativeVelocity` |

The fixed and changing split replaces the static and dynamic extractors
of 1.x, and makes the rule that `MIDINoteChannelSink` checked at run
time part of the declaration. A schema replaces `Channel<T>` for every
`T`: one channel type, one source contract, one sink contract. Code that
wants a typed view can map an unmanaged struct onto the fields, as slot
components map names onto handles today.

Fields that name scene objects (`source`, `actor`) are identifiers, not
references. A registry beside the channel turns an identifier into a
transform for the consumers that need one, such as a drag visual.

### 6.2 The life cycle

```mermaid
stateDiagram-v2
    [*] --> Live : begin (time, initial values)
    Live --> Live : update (time, changed fields)
    Live --> Released : end (time, reason, final values)
    Released --> Released : consumers run their tails
    Released --> [*] : every tail finished, or the voice is stolen
    Live --> [*] : stolen or reset (seek, source disabled)
```

- `begin`, `update` and `end` each carry a time, as an offset within
  the frame like any 2.0 event.
- `end` carries a reason (released, killed, stolen, source lost, reset)
  and its own values (release velocity), apart from the last update.
- **Released** is a state of the model. A consumer declares the length
  of its tail; the voice stays addressable until the tails are over.
  This replaces the timers of §3.1.
- A stream that is derived from another keeps its parent's identifier.

### 6.3 Voices, and a channel as lanes

Give a channel a capacity of N voices. A stream takes a free voice at
`begin` and keeps its index until it is over. Then:

- field `f` of the channel is N lanes of a continuous signal;
- `begin` and `end` are N lanes of events, with the stream's time
  offset;
- `gate` (1 while live) and `age` are N lanes more.

```mermaid
flowchart LR
    SRC[Channel source<br/>voices 0..N-1] -- "pad.pitch ×N<br/>pad.pressure ×N<br/>pad.gate ×N<br/>pad.begin ×N (events)" --> G[Ordinary nodes,<br/>run once per lane]
    G -- "Reduce (max, sum)" --> ONE[One signal]
    G -- "outputs with {i}" --> RG[Route group] --> OBJ[N objects or N synth voices]
```

This is how a polyphonic synthesizer is built, and it is what the 2.0
`Envelope` operation already does inside one node. It gives, with what
exists:

- **Per-stream mapping** by drawing a chain once (1.x: configuration
  asset, extractors, envelope settings).
- **Reduction** with the *Reduce* lane node: max, sum, mean (1.x:
  `Trigger` accumulation modes, `ChannelCountSignal`).
- **An instance per stream** with a route group over N pooled objects,
  each switched by its `gate` lane (1.x: `ChannelInstantiator`).
- **A value held from the start** with the existing *Sample And Hold*
  node triggered by the `begin` event (1.x: static extractor).

The limit on concurrent streams and the rule when it is reached (refuse,
or steal the oldest, the quietest, the one on the same key) become
properties of the channel. This is `TouchNode`'s *Max Concurrent*,
*Block* and *Switch*, and it is voice stealing in the sound engine.

What lanes do not give:

- **More than 64 voices**, or a count that changes. Lanes are copies of
  the chain (Design §17), so 16 voices through 10 nodes are 160
  operations per frame whether or not a voice is live.
- **State reset per voice.** A filter on voice 3 must start afresh when
  a new stream takes voice 3. Stateful operations reset today only on a
  time discontinuity for the whole graph.
- **Streams created inside the graph** (arpeggio, S4). An arpeggio makes
  M streams from one; that is a second channel, with its own voices.
- **A sustained envelope.** `Envelope` plays one shape per event and
  events have no duration. A note held for an unknown time needs an
  envelope driven by a gate.

### 6.4 Sources and consumers by name

A channel source publishes its fields under a name. A consumer asks for
a channel by name. Neither holds a reference to the other. §10 gives
the options for who resolves the names.

### 6.5 The interaction layer

The endpoint model of 1.x (a source and an actor, each with layers, a
domain and gates) is kept as an idea and belongs to
[XR Interaction](../../XRInteraction/Overview.md), which already lists
volumes, events and constraints as its scope. What changes:

- The source computes a **documented set of raw fields** at capture
  time (relative position, velocity, distance, twist, finger curl). The
  graph does the mapping. This is principle 2 of Control Signals:
  sources provide raw values, consumers apply what they are given.
- Layers and domains are the section's own small types, with no XR
  package in the core.
- A stream names both endpoints. "The streams of this actor" is a
  filter over one channel, not a second push.

## 7. Track A: with R3

### 7.1 Shape

The 1.x shape on R3, with the open points of §3.1 closed by the type:

```csharp
public sealed class ControlStream<T> where T : unmanaged
{
    public StreamId Id { get; }
    public StreamId Parent { get; }
    public double BeginTime { get; }
    public T Initial { get; }
    public T Current { get; }                 // always readable, no subscription needed
    public Observable<T> Updates { get; }     // hot and shared; completes at the end
    public Observable<StreamEnd<T>> Ended { get; }   // reason, time, final value
}

public abstract class ControlChannel<T> where T : unmanaged
{
    public Observable<ControlStream<T>> Streams { get; }   // live streams first, then new ones
    public IReadOnlyList<ControlStream<T>> Live { get; }
}
```

- A stream is always hot and holds its latest value, so the number of
  subscribers no longer changes behaviour.
- Subscribing to a channel delivers the streams in flight first, so the
  order of enabling no longer matters.
- The channel owns the stream objects and pools them. Producers call
  `Begin`, `Update`, `End` on a writer and never build an observable.
- Operators are extension methods over
  `Observable<ControlStream<T>>`: `SelectStream`, `WhereStream`
  (admission), `Limit(n, policy)`, `MergeChannels`, `WithTail`,
  `Derive` (arpeggio), `Reduce` to an `Observable<float>`.

### 7.2 What R3 changes compared with UniRx

From the R3 README (read on 2026-12-15):

- The core types are the abstract classes `Observable<T>` and
  `Observer<T>`, not the `IObservable<T>` interfaces. An exception in a
  handler goes to `OnErrorResume` and **does not end the
  subscription**; `OnCompleted(Result)` says whether the end was a
  success or a failure. 1.x treated any error as the end of the stream.
- Time and frames come from a `TimeProvider` and a `FrameProvider` in
  place of schedulers. Unity providers exist for each phase of the
  player loop (`UnityFrameProvider.Update`, `FixedUpdate`,
  `PostLateUpdate`, ...), and `FakeTimeProvider` and
  `FakeFrameProvider` for tests. A provider driven by a Control Signal
  Target's clock is possible in principle.
- `ObservableTracker`, with an Editor window, lists live subscriptions.
  Most defects of §3.5 are subscriptions nobody kept.
- `Subject` is written to avoid the array allocation on subscribe and
  unsubscribe that the README attributes to dotnet/reactive.
- Reactive collections are a separate package, ObservableCollections.
- It is installed in two parts: the core from NuGet (through
  NuGetForUnity) and `R3.Unity` from a git URL. Unity 2021.3 is the
  minimum. The README names an extra step about
  `Microsoft.Bcl.AsyncInterfaces` for recent Unity versions; it has to
  be checked on 6000.7. The licence is MIT.

### 7.3 Strengths

- **Temporal logic in code is short.** Debounce, timeout, "the second
  touch within 300 ms", an arpeggio as `Derive` over a frame interval,
  a gesture as a sequence. XR gesture recognition is of this kind.
- **Derivation is natural** (S4): a stream that produces streams.
- **It is the model the owner knows,** and the README of 1.x describes
  channels in these terms.
- **Tests without a scene** become possible with the fake providers.

### 7.4 Costs and risks

- **Allocation.** Each stream that passes through an operator chain
  allocates observers and closures per operator. Pooling the stream
  objects does not remove this. Inside the signal path it breaks
  invariant 2, so R3 pipelines must stay outside the executor and meet
  it at a source or a slot.
- **A graph cannot be compiled to it as data.** A Graph Toolkit graph
  would compile to a list of operator descriptions from which the
  runtime builds an R3 chain per channel. That is a second runtime
  beside `ControlGraphExecutor`, with its own nodes, and the two cannot
  share operations. A chain drawn per stream would be an R3 chain per
  stream, not lanes.
- **State is in closures.** There is no reset on a seek and no way to
  ask "what is live at time t". A file source (S3) has to end every
  stream and begin again on each seek, and scrubbing backwards produces
  events in the wrong order. Deterministic time (invariant 3) holds
  only for forward play.
- **A dependency for every user of the packages.** Today the manifest
  holds Unity packages and RtMidi only. The NuGet part of R3 cannot be
  declared in a `package.json`, so everyone who installs the Sonosthesia
  packages installs it by hand. 1.x had the same friction with scoped
  registries.
- **To verify:** IL2CPP on Android (the sound section ships an APK),
  and whether `Subject.OnNext`, which is not thread safe, meets any
  source that calls from another thread.

## 8. Track B: without R3

### 8.1 Shape

A channel is a table with one row per voice, written by sources during
the frame and read by consumers at one defined moment.

```csharp
public readonly struct ChannelSchema { /* fields: name, id, value type, fixed or changing, offset */ }

public struct VoiceHeader
{
    public StreamId Id, Parent;
    public VoicePhase Phase;          // Free, Live, Released
    public double BeginTime, EndTime;
    public StreamEndReason EndReason;
    public int Generation;            // rises each time the voice is reused
}

public sealed class ChannelBuffer     // capacity N, allocated once
{
    public ChannelSchema Schema { get; }
    public ReadOnlySpan<VoiceHeader> Voices { get; }
    public ReadOnlySpan<float> Values(int voice);          // the fields of one voice
    public ReadOnlySpan<VoiceEvent> Begun { get; }         // this frame, with time offsets
    public ReadOnlySpan<VoiceEvent> Ended { get; }
}

public interface IChannelWriter       // for sources; callable from any callback on the main thread
{
    StreamId Begin(ReadOnlySpan<float> initial, float timeOffset = 0f);
    void Set(StreamId id, int field, float value);
    void End(StreamId id, StreamEndReason reason, float timeOffset = 0f);
}
```

```mermaid
sequenceDiagram
    participant S as Sources (physics, pointer, MIDI, file)
    participant C as Channel
    participant T as Control Signal Target
    participant K as Consumers (slots, synth, pool)
    S->>C: Begin / Set / End, queued as commands
    Note over C: LateUpdate, before the target evaluates
    C->>C: apply commands in time order,<br/>allocate or steal voices,<br/>advance Released voices
    C->>T: fields as lanes, begin and end as events
    T->>T: run the compiled graph once
    T->>K: write outputs per lane
    C->>K: or read the table directly
```

- Sources queue commands whenever their callbacks fire. The channel
  applies them once per frame, which fixes the order and the rate.
- Several updates of one field in a frame collapse to the last. `begin`
  and `end` keep their offsets. A consumer that needs every update at
  its exact time (the sound engine) reads the command list, not the
  table.
- A transform is a function from table to table: map (per voice), admit
  (at `begin`), merge (with the voice indices remapped), limit, derive
  (a second table).
- A file source writes the table from the time alone, so S3 scrubs like
  any other XAS request.
- Code that prefers callbacks implements a listener (`OnBegin`,
  `OnUpdate`, `OnEnd`) that the channel calls from the frame step. This
  is the 1.x `AffordanceController` with one definition of the life
  cycle.

### 8.2 Strengths

- **It is the 2.0 design applied once more.** Flat floats, handles, no
  allocation, bounded work, counted drops, time through
  `ControlTimeStep`. The tests are arrays in and arrays out.
- **Lanes come for free** (§6.3), so the existing graph, nodes, route
  groups and slots apply on the first day.
- **It matches the sound engine.** A voice index maps to a voice handle,
  a changing field to a per-voice offset or an expression, a time
  offset to a sample frame. For MPE output the voice index is the
  member channel.
- **No dependency.**
- **A live view is simple:** the table is the view.

### 8.3 Costs and risks

- **Temporal logic in code is longer.** A debounce or a timeout is a
  small state machine, or a node. Nothing composes as `Throttle` does.
- **Derivation needs its own mechanism** (S4): an operation that owns a
  second table and writes streams into it on a schedule.
- **Capacity is fixed.** Choosing N, and what happens at N + 1, is part
  of authoring. 1.x had no such limit, although its MPE sink did.
- **More to write here.** The transforms, the admission rules and the
  listeners are code of this repository, where Track A borrows a
  library's operators.
- **Every channel is visited every frame,** live or not. The cost is
  small and constant; it should be measured with the lanes cost of
  §6.3.

## 9. The two tracks compared

| | Track A: R3 | Track B: table of voices |
| --- | --- | --- |
| Shape | `Observable<ControlStream<T>>` | Rows of voices, read once per frame |
| Allocation in steady state | Per stream and per operator | None |
| Time | Providers; forward only | `ControlTimeStep`; seeks and scrubbing |
| Updates within a frame | Each delivered | Last value in the table; all in the command list |
| Graph Toolkit | A second compiled runtime that builds operator chains | The existing graph, through lanes |
| Per-stream chain drawn once | A chain of operators per stream | N lanes |
| Derived streams (S4) | Natural | A dedicated operation |
| Logic written in code | Short, composable | State machines or listeners |
| Streams from a file (S3) | Ends and restarts on each seek | A function of time |
| Sound engine voices | Adapter per stream | Index to handle |
| Number of streams | Unbounded | N, fixed |
| Dependency | R3 from NuGet plus `R3.Unity` from git | None |
| Tests without a scene | With fake providers | Plain arrays |
| Debugging | Observable Tracker; stack traces through operators | The table in an Inspector |

A combination is possible and looks the most useful to explore: Track B
as the core, and an **optional package** that presents a channel as
`Observable<ControlStream<T>>` and lets an R3 pipeline write into a
channel. The core keeps no dependency, which is the rule Control Signals
already follows (Design §18.2). People who want the reactive style, and
the gesture logic of XR Interaction, get it at the edge. Whether the
adapter earns its place is a question for the spikes: if the scenarios
of §5 are comfortable without it, it need not exist.

## 10. The front end

### 10.1 Levels of integration with the graph

Each level stands on the one before and costs more.

**Level 1: a channel as a source of lanes. No change to the signals
core.**

- A channel source implements `IControlRequestSource`. The graph asks
  for `channel:pad.pressure;voice=3`; the source claims it and writes
  the value each frame. A lane node writes one request per lane, as the
  XAS 2 nodes do today (Design §9.4).
- One new node, *Channel Voices*: a channel name, a list of fields, a
  number of voices. Its outputs are one port per field with N lanes,
  plus `Gate`, `Age`, `Begin` and `End`.
- In the other direction, outputs named with `{i}` and a route group
  write to a slot component that rebuilds streams from the gate and
  the events: a synthesizer, a MIDI or MPE output, a pool of objects.
- The executor, the compiled format and the signature table stay as
  they are, as they did for lanes in Phase 10.

**Level 2: voices in the builder.**

- State reset for the lane whose voice begins a new stream.
- An envelope driven by a gate (attack, sustain while held, release).
- Skipping the copies of voices that are free.
- A bundle, so that the fields of a channel travel on one wire. Without
  it a channel with six fields is six wires.

**Level 3: a channel as a kind of wire.**

- A third signal kind beside continuous and event, with channel
  operations: admit, limit, merge, split, derive, delay, quantise to a
  beat.
- Channel outputs routed to channel slots (`IControlChannelSlotWriter`).
- This needs a Graph Toolkit port for a new type, which §4 flags as
  unproven, and it changes the compiled format.

Level 1 is enough for S1, S2, S3 and S5. S4 needs Level 3, or an
arpeggiator that lives in the source and is not drawn.

### 10.2 Naming in place of object fields

1.x links objects. 2.0 signals link names, and resolve them once. Three
ways to do the same for channels, which can be combined:

| Option | How | For | Against |
| --- | --- | --- | --- |
| **Scope by hierarchy** | A *Channel Hub* component on a root. Sources below it publish by name; consumers below it look names up; a lookup that fails continues at the next hub above | Prefabs carry their own wiring. No reference to drag. A scene root hub gives scene-wide names | Names are text; a typing error must be reported clearly (invariant 8) |
| **The target as the hub** | Channel sources bind to a Control Signal Target as other sources do; routes and route groups stay the one table of object references | Nothing new to learn. One list on one component | Routes are still object references, though all in one place |
| **Assets as names** | A small asset stands for a channel, and both ends refer to it | Renames are safe; usage can be searched | It is `ScriptableChannel` again unless the asset holds no state |

In all three, the mapping itself (what 1.x put in configuration assets
and extractor enums) lives in the graph.

### 10.3 The same set-up, before and after

The touch surface that plays MPE notes (§3.2), as it could look at
Level 1:

1. A *Touch Surface* source on the pad. It publishes the channel `pad`
   with the fields of §6.1.
2. One graph: *Channel Voices* (`pad`, 8 voices), a *Remap* from
   position to pitch, held by *Sample And Hold* at `Begin`, pressure from `distance`, and
   outputs `note.pitch/{i}`, `note.pressure/{i}`, `note.gate/{i}`.
3. A Control Signal Target with one route group to the synthesizer's
   voice slots (or to an MPE output).

Three places in place of ten components and an asset, and the mapping
can be read and changed in one of them.

### 10.4 Seeing what happens

A live table in the Inspector of a channel: one row per voice with its
phase, age, fields and end reason, plus counters for refused and stolen
streams. In Track B this is the data itself. In Track A it is the `Live`
list together with the Observable Tracker.

## 11. How the 1.x features map

Assuming Track B at Level 1 or 2. "New" marks what does not exist.

| 1.x | 2.0 candidate |
| --- | --- |
| `Channel<T>`, `ScriptableChannel<T>` | A channel with a schema and N voices (new) |
| `ChannelDriver<T>` | `IChannelWriter` (new) |
| `TouchSource`, `PointerSource`, `CollideSource` | Channel sources owned by XR Interaction, publishing raw fields (new) |
| `MIDINoteChannelSource`, `MPENoteChannelSource` | A note channel source beside `com.sonosthesia.sound.midi` (new) |
| `ChannelSequencer` | A Timeline clip of notes, or the notes of an XAS 2 file as a channel source (new source, existing data) |
| Static and dynamic extractors | Fixed and changing fields, then graph nodes |
| `InteractiveEnvelopeSettings` (*Bypass*, *Pulse*, *Hold*) | The field itself; `Envelope` on `Begin`; a gate envelope (new) |
| One Euro filter on a session | A filter node per lane, if one is added to the operation set |
| `Trigger` accumulation, `ChannelCountSignal` | *Reduce* over the lanes; the sum of `Gate` |
| `ChannelInstantiator`, `IStreamHandler` | A route group over N pooled objects, each with slots and a `Gate` |
| `TriggerAffordance`, `PeakAffordance` | Graph only |
| `TorqueAffordance` | `RigidbodyControlSlot` (`rigidbody.torque`, `rigidbody.spin`) |
| `VFXEventAffordance`, `SpawnChannelVFXEvent` | An event slot fed by `Begin`; `ParticleSystemControlSlot` has bursts, VFX Graph has no slot yet |
| `FMODEmitterAffordance` | The sound engine's voices, through a channel slot (new, and a decision: §12.2) |
| `MeshNoiseAffordance`, `PathNoiseAffordance` | Deformer slots of `com.sonosthesia.procgeo` per lane |
| `DragAffordance` | A pooled object with transform slots and a line; needs endpoint positions as fields |
| `MIDINoteChannelSink`, `MPENoteChannelSink` | A MIDI output slot; the voice index is the MPE member channel (new) |
| `ChannelLink`, link mappers | Graph only |
| `ChannelMerger`, `ChannelDispatcher` | Channel operations (Level 3), or done in the source |
| `ScheduledArpeggiator`, `Aftertoucher` | A derive operation (Level 3); per-lane modulation with existing nodes |
| `InteractionGate`, `InteractionAffordanceGate`, layers, domains | Admission rules on the channel and on the source |
| `TouchNode` limits, *Block*, *Switch* | Capacity and stealing policy of the channel |
| `ZoneTouchStreamKiller` | `End` with reason *killed* |

## 12. Spikes and questions

### 12.1 Spikes

Small, each answering one question, in the order that removes the most
doubt first.

| # | Spike | Question |
| --- | --- | --- |
| K1 | Level 1 by hand: a test source that implements `IControlRequestSource` with 8 voices, a graph with lanes, a route group to 8 cubes | Does a channel work as lanes with no change to the core? What does it cost per frame at 8, 16 and 64 voices? |
| K2 | The same scenario (S2, driven by a script) written on R3: `Observable<ControlStream<T>>`, a pool, a reduce | Allocation per stream and per update, measured. Installation on 6000.7 and an Android IL2CPP build |
| K3 | State reset per voice in the builder | Can a lane's stateful operations reset on an event without touching the executor? |
| K4 | A Graph Toolkit port of a custom type | Is a channel wire (Level 3) or a bundle (Level 2) possible at all? |
| K5 | The notes of an XAS 2 file as a channel source, scrubbed | Does voice allocation stay stable when the same notes are reached by a seek and by playing? |
| K6 | S4 in both tracks | How much code is the arpeggio in each, and how exact is its timing? |
| K7 | An R3 adapter over the table of K1 | Is the combination of §9 thin enough to keep? |

### 12.2 Questions for the owner

1. **Which track, or the combination?** K1 and K2 are meant to inform
   this. Is a third-party dependency acceptable in a core package, or
   only in an optional one?
2. **Is a fixed number of voices acceptable?** It is what makes lanes
   work, and what the sound engine and MPE already impose.
3. **Where does the code live?** A new package
   (`com.sonosthesia.channels`?) that depends on
   `com.sonosthesia.signals`, or inside the signals package? Sources for
   touch, pointer and collision in XR Interaction?
4. **Sound.** A channel is the natural way to drive voices, and Sound
   Phase 4 builds a touch surface and per-voice streams with its own
   code. Sound has no dependency on Control Signals by the decision of
   2026-12-11. Should channels wait for Phase 4, shape it, or stay
   apart and meet it later in a bridge package?
5. **How far into the graph?** Level 1 is cheap. Level 3 is a phase or
   more and rests on K4.
6. **Must live channels scrub?** For a file source, yes (S3). For a
   keyboard or a hand there is nothing to scrub, but recording a
   performance onto the Timeline would make it a file source.
7. **Names.** "Channel" has three other meanings here (§4). Keep it for
   the section and use `ControlStream` and `Voice` in code?
8. **Documents.** This folder holds one file outside the structure of
   `AGENTS.md`. Should the section be added to the table there when it
   starts, with the four documents?
