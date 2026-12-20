# Control Channels

Control Channels carries things that come and go while a scene runs,
each with an identity and several values: the notes held on a
keyboard, the fingers on a surface, the collisions of a body. It is
the 2.0 form of the channel and interaction packages of Sonosthesia
1.x, a library of its own in the repository's Unity project.

**Phases 1 to 3 are built** (1 and 2 on 2026-12-16, 3 on
2026-12-17), and **Phase 6 (contact detail) on 2026-12-19**: a
collision and a touch described in detail, a prerequisite of the new
[Virtual Instrument](../VirtualInstrument/Overview.md) section (§4).
**Phase 7 (pitched contacts)** was built on 2026-12-20: a pitch on a
target, which the pointer, collision and touch sources write into the
streams that meet it, the small phase Virtual Instrument's Phase 2
needs (§4). No phase is in progress, and **Phase 4 (notes)** has no
plan yet. The section was started on
2026-12-16 with a design and three phase plans. The same day the owner
changed its direction: channels and [Control Signals](../ControlSignals/Overview.md)
are separate libraries that meet only in an optional bridge package,
and the documents were rewritten for that. Phase 1 was built and
finished the same day: a channel package of its own with its hub, the
stream pool, the sequencer, a pointer source and a collision source,
and five demo scenes, all tested, using no other Sonosthesia package.
Phase 2 followed the same day: operations that shape channels and
derive one from another (map, envelope, smooth, admit, merge, split),
the bridge package through which a channel drives Control Signals
graphs and slots in three forms, with no change to that library, and
seven more scenes. Phase 3 followed on 2026-12-17: things in space
that touch each other (touch volumes and actors, endpoints with layers,
gates, nested groups, kill zones), hands and controllers as touch
actors in an XR package that never starts XR by itself, R3 as an
optional adapter at the edge, and seven more scenes. The owner has not
yet tried the scenes of any phase.

**How far the port of 1.x has come.** Of the 34 parts of 1.x that the
design maps ([Design](Design.md) §18), the 26 that phases 1 to 3 take
are ported: the channel itself, its sources, the operations, the
bridge, and the interaction and touch layer with hands. What is left
is the notes (MIDI, MPE, the arpeggio, the instrument mappings: five
parts, Phase 4), the mapping drawn as a graph (Phase 5), and two parts
left out or not yet read (FMOD, which the sound engine replaces; two
packages that Phase 4's account of 1.x will review).

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The architecture, the reasons for the decisions, how the 1.x features map, the measured costs |
| [Demos](Demos.md) | The twenty-two demo scenes of phases 1 to 3, 6 and 7; how to write and read a channel, set up an operation and read a channel in a signal graph |
| [Backlog](Backlog.md) | The phases planned, candidate work after them, and what the owner has still to confirm |
| [Done](Done/) | The study the section came from, and the plans and logs of phases 1 to 3, 6 and 7. A log, not a description of the current state |

Neighbouring sections:
[Control Signals](../ControlSignals/Overview.md) owns static signals,
their graph and its slots; channels do not depend on it and do not
change it, and a bridge package lets a channel feed a signal graph.
[XR Interaction](../XRInteraction/Overview.md) owns gestures and
constraints; hands and controllers reach channels as touch actors.
[Sound](../Sound/Overview.md) owns synthesis; its voices are a
consumer, which [Virtual Instrument](../VirtualInstrument/Overview.md)
plans to build in a package of its own.
[Reactive Geometry](../ReactiveGeometry/Overview.md) is driven through
the bridge and its own slots, with no code in common.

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

Control Signals 2.0 handles the other case: signals that are there for
the whole life of a graph. A stream is created and it ends, so it gets
a library of its own, with operators and tools made for that, built
with the same discipline: flat data, no allocation in steady state,
names resolved at setup, problems reported, tests.

## 2. What the section explores

### 2.1 A channel as a table of strands

A channel is a table. A stream takes a free place, a **strand**, when
it begins and keeps it until it is over. Sources write when their
callbacks fire; the channel applies what they wrote once per frame;
every reader then sees the same table.

### 2.2 Streams are dynamic, channels are declared

The channels of a scene are named rows on a hub. Their streams come
and go, and a table grows as its streams need, up to a maximum that
the channel states. What was allocated is kept for reuse. The rule at
the maximum is stated, and every refusal is counted. Work follows the
streams that exist, not the size of the table.

### 2.3 One life cycle, with a tail

A stream begins, lives, and ends with a reason. Its strand then stays
addressable for a tail, so that whatever it drove can finish. In 1.x
every consumer ran its own timer for this.

### 2.4 Operators that know what a stream is

A mapping is a chain of operations between channels: a touch position
becomes a pitch fixed at the touch, a stream gets an envelope held for
as long as it lives and released over its tail, two channels become
one. State belongs to a stream and starts with it; a derived stream
remembers the stream it came from.

### 2.5 Names in place of links

A source, an operation and a consumer each know the name of a channel.
A hub on a root object declares the channels of what is below it and
resolves the names. A prefab carries its wiring; nothing is dragged
from one object to another.

### 2.6 Raw sources

A source reports what it measures: where a finger is, how fast, how
hard. What that means is set in operations, in one place, and can be
changed without touching the source or the thing it drives.

### 2.7 Two libraries, one bridge

Channels and Control Signals do not know each other. An optional
bridge package gives a channel to a signal graph in the forms a static
graph can take: the channel summarised (how many streams, the
strongest pressure, an event at each begin), or one small graph per
stream on that stream's own object. Through it a stream reaches every
slot Control Signals has, and neither library carries the other's
concepts.

### 2.8 Reactive code at the edge

For rules that are easier to write as a pipeline (a double tap, a
gesture as a sequence), an optional package presents a channel in the
1.x shape on R3. The core does not depend on it.

## 3. How the parts fit

```mermaid
flowchart LR
    S["Sources:<br/>sequencer, pointer, touch,<br/>collisions, hands, MIDI"] -- "begin, set, end" --> H["Hub:<br/>channels by name,<br/>operations between them"]
    H --> P["Stream pool:<br/>one object per stream"]
    H --> C["Consumers in code:<br/>MIDI out, synthesizer voices"]
    H --> R["R3 adapter<br/>(optional)"]
    H --> B["Bridge<br/>(optional)"]
    B --> G["Control Signals:<br/>graphs and slots"]
```

## 4. Where it stands

| Phase | Builds | Ports from 1.x | State |
| --- | --- | --- | --- |
| [1: The channel core](Done/Phase1-ChannelCore.md) | The table that grows, the life cycle, the hub, handlers and the stream pool. No other Sonosthesia package | The channel itself, the sequencer, pointer and collision sources, one object per stream, limits | Done on 2026-12-16 (owner checks open) |
| [2: Operations, and the bridge](Done/Phase2-OperationsAndSignalsBridge.md) | Map, envelope, smooth, admit, merge, split in the core; the bridge to Control Signals in a package of its own | Extractors and processors, the envelopes, links, merge and split; triggers and counts through the bridge | Done on 2026-12-16 (owner checks open) |
| [3: Interaction, XR and R3](Done/Phase3-InteractionAndR3.md) | Endpoints, gates, groups, touch volumes; hands and controllers; the R3 adapter | The interaction and touch packages | Done on 2026-12-17 (owner checks open) |
| 4: Notes | MIDI and MPE in and out, the arpeggio, the instrument mappings, an account of every 1.x type | The MIDI, instrument, arpeggiator and spawn packages | Next; no plan yet |
| 5: A graph for channels | An editor graph of the section's own, in which a wire is a channel and a node an operation | The configuration assets, as something drawn | No plan yet |
| [6: Contact detail](Done/Phase6-ContactDetail.md) | Incidence, speeds along and across the normal, mass and momentum, authored sharpness and hardness, depth, slide, twist and the parting speed, in the `collision` and `touch` schemas and their sources; a contact at rest | Nothing of 1.x: asked for by Virtual Instrument | Done on 2026-12-19 (owner checks open; defaults unconfirmed). It did not wait for phases 4 and 5 |
| [7: Pitched contacts](Done/Phase7-PitchedContacts.md) | One component that gives an object a pitch; the schemas `pitchedPointer`, `pitchedCollision` and `pitchedTouch` in the core; the three sources writing `pitch` at the begin of a stream; one scene | Nothing of 1.x: asked for by Virtual Instrument, and the answer to a question Link's Phase 3 left open | Done on 2026-12-20 (owner check open; defaults unconfirmed). It did not wait for phases 4 and 5 |

The order of phases 4 and 5, and the cut of all five, are the
planner's and not confirmed ([Backlog](Backlog.md) §2).

The study that led here is in [Done](Done/Preliminary.md). It read the
1.x code and ran nothing, and it listed fifteen defects of that code;
the design's rules and the names of many tests come from them. Its
central proposal, a strand as a lane of the signal graph, is the one
the owner set aside.

## 5. Vision and direction

- **A full port of what 1.x could do**, with tests and many demo
  scenes, over as many phases as it takes. Phase 4 ends with an
  account of every 1.x type: ported, replaced, or left out with the
  reason.
- **One place for a mapping.** A touch that plays a note took ten
  components and an asset in 1.x. The aim is a source, a short chain
  of operations and a consumer, first set up in the Inspector, then
  drawn in a graph made for channels.
- **Two libraries that stay simple.** Control Signals can grow without
  carrying streams, and channels without being bent to a static graph.
- **Live and file sources alike.** A note from a keyboard and a note
  from an analysed track should drive the same consumers. The file
  source is not planned yet.
- **The synthesizer's voices as strands**: a finger that is a voice,
  with its pitch fixed at the touch and two values that follow it.

## 6. Scope

In scope: channels and their life cycle; names and the hub; operations
on channels; sources for pointers, physics, hands, controllers and
MIDI; the interaction layer of 1.x (endpoints, layers, gates, limits);
consumers per stream; the bridge to Control Signals; the R3 adapter; a
graph of the section's own.

Out of scope: anything inside Control Signals; gesture recognition,
grab constraints and haptics (XR Interaction); synthesis (Sound);
geometry and deformation (Reactive Geometry); scrubbing or recording a
live channel; FMOD.

## 7. Rules the owner has set

Decided on 2026-12-16 ([Design](Design.md) §20 has the reasons):

- Channels and Control Signals are completely separate. The channels
  core does not depend on signals, signals is not changed for
  channels, and each has its own operators, nodes and graph.
- They meet in an optional bridge package.
- The core is a table of strands with no third-party dependency. R3 is
  an optional adapter.
- The core is built first, in code and components. A graph is a later
  phase.
- A table grows with its streams and keeps what it allocated. There is
  a maximum, and it is high.
- Channels are declared statically; only their streams are dynamic.
- Interaction for touch, pointer, XR and others is in extension
  packages.
- The word is "strand", not "voice".
- Names resolve through a hub in the hierarchy.
- Live channels do not scrub.
- Each phase ends with demo scenes. Full parity with 1.x may come
  after the third phase.
