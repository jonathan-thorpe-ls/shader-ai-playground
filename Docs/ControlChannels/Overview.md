# Control Channels

Control Channels carries things that come and go while a scene runs,
each with an identity and several values: the notes held on a
keyboard, the fingers on a surface, the collisions of a body. It is
the 2.0 form of the channel and interaction packages of Sonosthesia
1.x, built on [Control Signals](../ControlSignals/Overview.md) in the
repository's Unity project.

**Nothing is built yet.** The section was started on 2026-12-16 with a
design and three phase plans.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The architecture, the reasons for the decisions, how the 1.x features map |
| [Demos](Demos.md) | The demo scenes. None exists yet |
| [Backlog](Backlog.md) | The phases planned, candidate work after them, and what the owner has still to confirm |
| [Phase 1](Phase1-StreamsAsLanes.md), [Phase 2](Phase2-StrandsAndInteraction.md), [Phase 3](Phase3-ChannelWiresAndNotes.md) | The plans. Phase 1 is the one to build next |
| [Done](Done/) | The study the section came from. A log, not a description of the current state |

Neighbouring sections:
[Control Signals](../ControlSignals/Overview.md) owns the graph, its
sources and its slots; channels enter it as one more source and, from
Phase 2, change it. [XR Interaction](../XRInteraction/Overview.md) owns
gestures and constraints; hands and controllers reach channels as
touch actors. [Sound](../Sound/Overview.md) owns synthesis; its voices
are a consumer for later.
[Reactive Geometry](../ReactiveGeometry/Overview.md) is driven through
its slots, with no code in common.

## 1. Purpose

A scene that reacts to a performer needs more than values and
moments. A finger on a pad is not a value: it starts somewhere, moves,
presses, and lifts, and while it is down it must stay distinct from
the finger beside it. A note is the same thing, and so is a collision.
Each needs something of its own for as long as it lasts: a light, a
particle, a deformation, a synthesizer voice, and often a little
longer, while that thing fades.

Sonosthesia 1.x called this a channel: a stream of streams. The idea
was sound and it made a wide range of interactions possible with a few
general parts. Its implementation was hard to live with: a class for
every pairing of a payload with a component, links through object
fields on many objects, the mapping spread over configuration assets,
leaks, and no test.

Control Signals 2.0 already has the rest: typed signals, a compiled
graph, lanes that run one chain many times, slots on scene objects.
Control Channels adds the missing piece and puts the mapping where the
graph is.

## 2. What the section explores

### 2.1 A channel as a table of strands

A channel has a fixed number of places, its **strands**. A stream
takes a free strand when it begins and keeps it until it is over.
Sources write when their callbacks fire; the channel applies what they
wrote once per frame; every reader then sees the same table. The rule
for the stream that finds no free strand is stated, and every refusal
is counted.

### 2.2 Strands as lanes

Strand 3 of a channel is lane 3 of a graph wire. The chain from a
touch to a colour is drawn once and runs for every strand. Holding a
value from the start, shaping an envelope, folding all the streams
into one signal, sending each to its own object: these are nodes that
exist.

### 2.3 One life cycle, with a tail

A stream begins, lives, and ends with a reason. Its strand then stays
addressable for a tail, so that whatever it drove can finish. In 1.x
every consumer ran its own timer for this.

### 2.4 Names in place of links

A source, a graph and a consumer each know the name of a channel. A
hub on a root object declares the channels of what is below it and
resolves the names. A prefab carries its wiring; nothing is dragged
from one object to another.

### 2.5 Raw sources, mapping in the graph

A source reports what it measures: where a finger is, how fast, how
hard. What that means is drawn in the graph, in one place, and can be
changed without touching the source or the thing it drives.

### 2.6 Reactive code at the edge

For rules that are easier to write as a pipeline (a double tap, a
gesture as a sequence), an optional package presents a channel in the
1.x shape on R3. The core does not depend on it.

## 3. How the parts fit

```mermaid
flowchart LR
    S["Sources:<br/>sequencer, pointer, touch,<br/>collisions, hands, MIDI"] -- "begin, set, end" --> H["Hub:<br/>channels by name"]
    H -- "one lane per strand" --> G["Control Signals graph"]
    G --> O["Slots on one object per strand"]
    G -- "a channel written by the graph" --> H
    H --> C["Consumers in code:<br/>MIDI out, synthesizer voices"]
```

## 4. Where it stands

| Phase | Graph level | Ports from 1.x | State |
| --- | --- | --- | --- |
| [1: Streams as lanes](Phase1-StreamsAsLanes.md) | Channels read by the graph, with no change to Control Signals | The channel itself, the sequencer, pointer and collision sources, one object per stream, reduction | Planned on 2026-12-16; next |
| [2: Strands in the builder, and interaction](Phase2-StrandsAndInteraction.md) | State that starts afresh with each stream; an envelope held by a gate | Endpoints, gates, groups, touch volumes, hands and controllers; the R3 adapter | Planned; after Phase 1 |
| [3: Channel wires and notes](Phase3-ChannelWiresAndNotes.md) | A channel as one wire; a graph that writes a channel; operations that make and move streams | MIDI and MPE in and out, the arpeggiator, merge and split, the instrument mappings | Planned; after Phase 2 |

The study that led here is in [Done](Done/Preliminary.md). It read the
1.x code and ran nothing, and it listed fifteen defects of that code;
the design's rules and the names of many tests come from them.

## 5. Vision and direction

- **A full port of what 1.x could do**, with tests and many demo
  scenes. Phase 3 ends with an account of every 1.x type: ported,
  replaced by the graph, or left out with the reason.
- **One place for a mapping.** A touch that plays a note took ten
  components and an asset in 1.x. The aim is a source, a graph and a
  consumer.
- **Live and file sources alike.** A note from a keyboard and a note
  from an analysed track should drive the same consumers. The file
  source is not planned yet.
- **The synthesizer's voices as strands**, once Sound depends on
  Control Signals: a finger that is a voice, with its pitch fixed at
  the touch and two values that follow it.

## 6. Scope

In scope: channels and their life cycle; names and the hub; channels
in the graph; sources for pointers, physics, hands, controllers and
MIDI; the interaction layer of 1.x (endpoints, layers, gates, limits);
consumers per stream; the R3 adapter.

Out of scope: gesture recognition, grab constraints and haptics (XR
Interaction); synthesis (Sound); geometry and deformation (Reactive
Geometry); scrubbing or recording a live channel; FMOD.

## 7. Rules the owner has set

Decided on 2026-12-16 ([Design](Design.md) §18 has the reasons):

- The core is a table of strands with no third-party dependency. R3 is
  an optional adapter.
- A channel has a fixed number of strands.
- The core is a package of its own that depends on Control Signals.
  Interaction for touch, pointer, XR and others is in extension
  packages.
- The word is "strand", not "voice".
- Names resolve through a hub in the hierarchy.
- Live channels do not scrub.
- One graph level per phase, and each phase ports a group of 1.x
  features and ends with demo scenes.
- Sound will depend on Control Signals by the time channels drive its
  voices; channels do not wait for it.
