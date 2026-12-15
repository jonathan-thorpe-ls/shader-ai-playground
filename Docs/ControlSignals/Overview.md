# Control Signals

Control Signals takes named, typed signals from any source (audio
analysis files, Timeline curves, the Inspector, code), processes them in
a compiled graph, and writes the results to named slots on scene
components. It lives in the repository's Unity project, `Unity/`, in the
packages `com.sonosthesia.signals`, `com.sonosthesia.signals.timeline`,
`com.sonosthesia.signals.xas` and `com.sonosthesia.xas`.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its parts, and where it is going |
| [Design](Design.md) | The architecture, the data model, the reasons for the decisions, how to extend it |
| [Demos](Demos.md) | The demo scenes: how to build them and what each one shows |
| [Backlog](Backlog.md) | Candidate work, by priority, and the checks still owed |
| [Manual](Manual.md) | Day-to-day use: every node, source and slot, troubleshooting, limits |
| [Done](Done/) | The plans and logs of finished phases. A log, not a description of the current state |

Neighbouring sections:
[Reactive Geometry](../ReactiveGeometry/Overview.md) owns geometry
generation, simulation, deformation and rendering, and receives signals
through slots. [XR Interaction](../XRInteraction/Overview.md) owns
hands, controllers and gestures, which are to arrive as one more source.
[Sound](../Sound/Overview.md) owns audio synthesis and takes no
dependency on Control Signals for now. Since 2026-12-15 its packages are
in the same Unity project, so a bridge needs no change of project.

## 1. Purpose

A scene that reacts to music needs many small connections: this drum
makes that light flash, the loudness of the bass scales that mesh, the
section of the song sets the colour of everything. Written as scripts,
each connection ties one source to one consumer, and changing either
means changing code.

Control Signals puts one path between them:

- a **source** only knows the names of the signals it provides;
- a **consumer** only knows the names of the slots it accepts;
- a **graph**, authored visually and compiled to a flat program, is the
  only place where the artistic mapping lives.

The source can then change (another track, a live input, a hand) without
touching the consumer, and the same graph can drive a transform, a
material, a light, a physics force or a procedural mesh.

## 2. What the section explores

### 2.1 Signals with a kind and a type

Every signal has a **kind**, continuous (a value at every moment) or
event (zero or more time-stamped payloads per frame), and a **value
type**: float, Vector2, Vector3, Quaternion, Color, or a registered
custom type. The two are independent, so an event can carry a colour and
a rotation can be continuous. Wires connect matching kinds and types;
conversion nodes (envelopes, threshold crossings, hold) change one into
the other.

### 2.2 Sources

| Source | What it provides |
| --- | --- |
| XAS 2 track | An analysis file written by `sonosthesia-audio-pipeline`: named streams that differ per file (stems, drums, harmony, structure, spectrum, notes, mood). The graph asks for what it needs by name |
| XAS track (version 1) | The older fixed set: RMS, bands and peaks |
| Control Curve track | Named, typed channels drawn as Timeline curves, blended across clips |
| Control Inputs | Values and events set from the Inspector or from code |
| A custom source | Anything that implements the source contract |

Several sources can feed the same input; the target combines them by a
stated rule (blend, sum or max for values, merge for events).

### 2.3 The graph

Graphs are authored with Unity's Graph Toolkit and compiled on save into
an asset that the runtime executes with no dependency on the editor. The
operation set covers arithmetic and remapping, filters and slew,
oscillators and noise, vectors, rotations and colours, envelopes
triggered by events, event logic (every Nth, dispatch, clock), and the
conversions between kinds.

Two ideas go beyond a plain node graph:

- **Lanes.** One wire can carry up to 64 signals of the same kind and
  type, each with a key. A chain drawn once runs for every drum class,
  stem or spectrum band, and a route group fans the outputs out to a row
  of objects.
- **Time-aware requests.** An XAS 2 node can ask a file about the past
  and the future as well as the present: beats until the next snare, an
  envelope that peaks on the hit rather than after it, a colour that
  starts to change two bars before the next section. Each is a function
  of the time alone, so scrubbing, seeking and playing give the same
  picture.

### 2.4 Targets, routes and slots

A **Control Signal Target** runs one graph once per frame and writes
each named output through a **route** to a **slot**. Slots exist for
transforms, material properties, lights, text, rigidbodies, force
fields, wind, particles, cloth and gravity, and for procedural geometry
(simulation parameters, impulses, every deformer). A **route group**
routes a whole lane pattern to the children of an object.

### 2.5 Time

A target is driven by a clock (Timeline, game time or unscaled time).
Stateful operations integrate only on forward, continuous frames and
reset on a seek, a loop or a change of direction, so that a scrub never
leaves a filter or an envelope in a state that playing would not reach.

### 2.6 Text from a file

Section names, chord names, lyrics lines and file metadata reach
TextMesh Pro labels through two components beside the graph. The graph
itself carries numbers only.

### 2.7 A showcase

Sixteen demo scenes show every family of signal on a fixture and on a
real track, and a master scene plays the music once and switches between
them. See [Demos](Demos.md).

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph Sources
        X2[XAS 2 track]
        X1[XAS track v1]
        CC[Control Curve track]
        CI[Control Inputs / code]
    end
    subgraph Target[Control Signal Target]
        A[Combine inputs] --> E[Run the compiled graph] --> R[Write routes]
    end
    G[(Signal graph<br/>.controlgraph)] -. compiled on save .-> E
    X2 --> A
    X1 --> A
    CC --> A
    CI --> A
    R --> S1[Transform, material, light, text]
    R --> S2[Physics: bodies, fields, wind, particles, cloth]
    R --> S3[Procedural geometry]
```

One frame, in order: Timeline and scripts submit their values and
events; in `LateUpdate` the target picks the frame's time, combines what
the sources sent, runs the graph once, and writes each output to its
slot. Nothing in that path allocates after warm-up.

Dependencies point one way. The signals runtime knows nothing of Graph
Toolkit, Timeline, XAS or geometry; the integration packages and the
consumers depend on it. The file reader (`com.sonosthesia.xas`) is plain
C# with no dependency on signals, and is checked against fixtures that
the audio pipeline writes.

## 4. Principles

1. **Sources and consumers are independent.** Neither names the other.
2. **The graph is the only place for mapping.** Sources provide raw
   values; consumers apply what they are given.
3. **Kind and value type are explicit** and checked when the graph is
   built and when routes are resolved.
4. **Names resolve at setup, never per frame.** At run time everything
   is an index.
5. **Time is deterministic.** What a scene shows at a time does not
   depend on how the playhead got there, except where a node is
   documented as having memory.
6. **One evaluation per frame**, after every source has submitted.
7. **No allocation in steady state**, enforced by tests.
8. **Problems are reported, not thrown.** A bad route or a missing
   signal appears in the target's Inspector and leaves the rest running.

[Design](Design.md) §1 and the invariants in
`Unity/AGENTS.md` state these in terms of the code.

## 5. Where it stands

Ten phases are finished. What Phase 8 added was removed again on
2026-12-14. Their plans and logs are in [Done](Done/).

| Phase | Finished | What it added |
| --- | --- | --- |
| [1](Done/Phase1-AudioTimelineControlSignals.md) | before 2026-12-06 | XAS version 1 on a Timeline track, a float and pulse graph, routes and slots, a procedural mesh driven by audio |
| [2](Done/Phase2-HybridTimelineVectorColorControls.md) | before 2026-12-06 | Vector and colour values, several sources combined on one target |
| [3](Done/Phase3-TimelineControlCurveAuthoring.md) | before 2026-12-06 | Authored curves on the Timeline (a parameter bank, replaced in Phase 5) |
| [4](Done/Phase4-PulseTriggeredEnvelopes.md) | before 2026-12-06 | Envelopes triggered by pulses |
| [Review](Done/Review-Phases1-4.md) | before 2026-12-06 | A code review of Phases 1 to 4; its findings shaped Phase 5 |
| [5](Done/Phase5-TypedSignalGraphAndControlCurves.md) | 2026-12-06 | The present core: kind and value type on every port, the source contract, the Control Curve track, Control Inputs, deterministic time |
| [6](Done/Phase6-AuthoringUsability.md) | 2026-12-07 | Channel authoring in the clip Inspector, XAS summaries and Timeline previews, automatic graph layout |
| [7](Done/Phase7-XasV2ReaderAndTimeAwareSignals.md) | 2026-12-10 | A reader for XAS version 2, inputs that follow what the graph asks for, time-aware requests |
| [8](Done/Phase8-XasSubsetFiles.md) | 2026-12-11 | Reading subset files, and writing the selection of what the graphs ask for. **Removed on 2026-12-14** by the owner's decision: Unity reads full XAS files only |
| [9](Done/Phase9-XasTextConsumersAndDemos.md) | 2026-12-11 | Text from files; slots for text, light, materials and physics; glide, span and label maps; sixteen demo scenes |
| [10](Done/Phase10-SignalLanesAndShowcaseScene.md) | 2026-12-12 | Lanes, route groups, a hierarchy in the demo scenes, the showcase master scene |

What is not there yet, in short: nothing has run in a player build, the
performance budgets set in Phase 5 were never measured, most demo scenes
need a music track that is not in the repository, and several Inspectors
and dialogs were checked from code but never looked at on screen.
[Backlog](Backlog.md) has the full list.

## 6. Vision and direction

The aim is that someone who has a piece of music and its analysis can
make a scene follow it in an afternoon, without writing code, and that
the same scene can then be driven by other things: a live input, hands
in XR, a synthesizer's own state.

Directions, roughly in order of how soon they matter:

1. **Trust what exists.** A player build of the showcase, the owed
   on-screen checks, sound and signals measured in step, and the
   performance numbers. Most of the top of the backlog is of this kind.
2. **Make authoring quicker.** Nodes shaped like the music (Drums, Stem,
   Structure, Harmony) with dropdowns in place of typed names, and demo
   scenes that build on any machine from a committed track analysis.
3. **Wider data.** A slot that takes every lane of an output as one
   buffer, then signals wider than 64 (a full spectrogram) as a buffer
   or a texture.
4. **More sources.** XR hands and controllers through the same source
   contract (owned by [XR Interaction](../XRInteraction/Overview.md));
   live audio; the sound engine's state, if the owner reopens the bridge
   described in the Sound [Design](../Sound/Design.md).
5. **One file format.** Present version 1 files through the version 2
   track and retire the version 1 path.

## 7. Scope

In scope: signal contracts, sources and their Timeline integration,
graph authoring, compilation and execution, aggregation, routing, generic
slots, and the editor tooling for all of these.

Out of scope:

- audio analysis itself, which belongs to `sonosthesia-audio-pipeline`
  (it owns the XAS formats and their specification);
- geometry generation and simulation
  ([Reactive Geometry](../ReactiveGeometry/Overview.md));
- XR tracking and gesture interpretation
  ([XR Interaction](../XRInteraction/Overview.md));
- a replacement for Unity's curve editor;
- binding to arbitrary component properties by reflection: a consumer
  declares its slots;
- editing graphs at run time.

## 8. When a phase is done

A Control Signals phase is finished only when:

1. sources and consumers remain independent of each other;
2. building a graph and resolving routes reject incompatible kinds and
   types, with an error that names the node and port;
3. seeking, scrubbing and overlapping sources behave as documented;
4. a target evaluates its graph once per frame;
5. warmed execution allocates nothing;
6. tests cover the feature in Edit Mode, and in Play Mode where physics
   or sound is involved;
7. existing graphs and scenes still load, or are migrated on purpose;
8. the Console and the importers are clean;
9. a demo scene shows the feature, the earlier demo scenes still work,
   and [Demos](Demos.md) says so;
10. costs are measured against stated limits;
11. the plan has moved to [Done](Done/), and [Design](Design.md), the
    [Manual](Manual.md) and [Backlog](Backlog.md) describe the result.
