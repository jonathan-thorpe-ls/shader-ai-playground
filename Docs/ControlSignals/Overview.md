# Control Signals Framework

Design and implementation roadmap for source-independent audio, Timeline,
and manual control signals in the `ReactiveGeometry` Unity project.

This area owns signal acquisition, Timeline authoring, typed graph processing,
provider aggregation, and routing. Geometry generation, simulation,
deformation, and rendering are owned by the
[Reactive Geometry overview](../ReactiveGeometry/Overview.md). XR and
spatial interaction sources, volumes and constraints are owned by the
[XR Interaction overview](../XRInteraction/Overview.md); they plug into the
source and slot contracts described here.

For the implemented system, see the [Manual](Manual.md) (usage) and
[Design](Design.md) (architecture and extension).

## 1. Vision

Build one provider-neutral control path for precomputed audio, live audio,
manual values, authored curves, and other control sources. Inputs
are normalised, merged, processed by a compiled graph, and routed to named
slots without coupling providers to consumers.

The graph and target contracts must allow a control source to change without
changing a geometry consumer. Likewise, a geometry target must not determine
how an audio or Timeline source acquires its values.

## 2. Scope

### In scope

- Provider-neutral control frames and discrete pulse/event data.
- XAS Timeline ingestion and deterministic seeking/scrubbing.
- Graph Toolkit authoring compiled to an engine-free runtime graph.
- Scalar, Vector2, Vector3, and Color graph values.
- Control routes, stable slot identifiers, and typed target interfaces.
- Manual parameter banks and native Timeline animation authoring.
- Provider-frame aggregation and one graph evaluation per target frame.
- Low-allocation warmed evaluation.
- Generic adapters for procedural geometry, transforms, and material values.
- Editor usability: channel authoring, asset summaries, Timeline clip
  previews, and readable generated graphs.

### Out of scope

- Audio formats leaking into graph execution or targets.
- Geometry generation or simulation implementation.
- A custom replacement for Unity's curve/keyframe editor.
- Arbitrary reflection-based property binding.
- Provider-specific geometry code in the generic signal layer.
- XR and spatial interaction (see [XR Interaction](../XRInteraction/Overview.md)).
- Runtime graph authoring unless introduced by a future dedicated phase.

## 3. Design principles

1. **Providers and consumers are independent.** Neither owns the other's
   implementation.
2. **The graph is the transformation boundary.** Source values are raw
   provider-neutral inputs; artistic mapping belongs in the graph.
3. **Source identity is stable.** Named inputs and slots have explicit,
   deterministic identifiers.
4. **Continuous values and discrete events differ.** Frame blending and
   event merging have distinct semantics.
5. **Runtime execution is engine-neutral.** Graph Toolkit assets are compiled
   and are not evaluated directly at runtime.
6. **Types are explicit.** Scalar, vector, and color routes are checked by
   graph compilation and routing contracts.
7. **Frame aggregation is atomic.** A target consumes a coherent provider
   frame and evaluates once after all current submissions are available.
8. **Warmed evaluation has no steady-state managed allocation.** Hot paths
   use persistent buffers and bounded capacities.

## 4. Architecture

```text
XAS clip ----+
             |
manual bank -+---- provider-neutral ControlSignalFrame
             |                  |
live / code -+                  v
                        ControlSignalTarget
                         - aggregate sources
                         - retain named values
                         - merge pulse/events
                                 |
                                 v
                      CompiledControlGraphRuntime
                                 |
                                 v
                         typed route bindings
                                 |
                                 v
                    IControlSlotTarget adapters
                                 |
                                 +--> geometry controls
                                 +--> transforms
                                 +--> material properties
                                 +--> future consumers
```

The intended dependency direction is:

```text
consumer packages
        |
        v
com.sonosthesia.signals
        ^
        |
integration packages (XAS, Timeline, live audio, other providers)
```

`com.sonosthesia.signals` depends on neither XAS nor procedural geometry.
Integration packages adapt provider-specific data into the shared contracts.
Consumer packages depend only on the shared interfaces needed to receive
typed routed values.

## 5. Provider and target contracts

### Continuous values

Initial audio-oriented values include:

- bass, mids, and highs;
- RMS;
- onset or beat strength;
- provider-specific named continuous controls;
- smoothed values where supplied by a provider or graph operation.

The generic frame carries stable signal identifiers, current values, and
optional metadata. It does not prescribe geometry behaviour.

### Discrete data

Pulses and events carry separate identity, timestamp, and strength semantics.
Overlapping providers may merge compatible events; continuous inputs use the
aggregation or blending rule documented by the integration.

### Control slots

Slots are stable named destinations implemented by adapter components.
Examples include:

- scalar field amplitude or simulation stiffness;
- Vector2/Vector3 positions or directions;
- color and intensity;
- transform scale or position.

Arbitrary reflected component properties are intentionally not part of the
core API.

## 6. XAS and Timeline

XAS is the initial audio source. The XAS integration:

- reads `.xas` files from supported Unity streaming assets;
- exposes continuous and peak data through Timeline clips;
- supports deterministic seeking and scrubbing;
- blends continuous values from overlapping clips;
- merges discrete events;
- shares reader lifetime rather than opening per-frame;
- submits provider-neutral frames without exposing file details to consumers.
- describes each analysis in the editor (duration, stream ranges, peak
  statistics) and previews RMS, bands and peaks on Timeline clips, with a
  per-asset display mode that can turn previews off.

Timeline is a source and authoring layer, not a graph executor or geometry
owner. A XAS track, manual track, or native animation track terminates at a
`ControlSignalTarget`.

## 7. Graph processing

The authored graph is compiled into a fixed-capacity runtime representation.
Compilation assigns stable input, operation, route, and slot references, and
runtime evaluation uses persistent buffers.

### Signal types

- `float`;
- pulse/event;
- Vector2;
- Vector3;
- Color.

Future values require a deliberate extension of the graph type system,
compiler, operation set, execution storage, and route interfaces.

### Operation families

- arithmetic and comparison;
- input/source nodes;
- smoothing, attack/release, and filtering;
- delay and pulse envelopes;
- scalar-to-vector and scalar-to-color generation;
- polar, cylindrical, and spherical generation;
- deterministic oscillator, noise, and Brownian paths;
- gradient, HSV, palette, and tint operations;
- typed output and control-route nodes.

Stateful operations define reset, seek, reverse-scrub, and deterministic-time
behavior. They must not depend on replay history when absolute Timeline
evaluation is required.

## 8. Manual control

Manual controls may enter through custom Timeline clips or a serialized
parameter bank. The selected shared authoring direction is a data-only bank:

- a fixed set of serialized scalar channels;
- stable names or explicit channel-to-input bindings;
- Inspector, code, and native `AnimationTrack` modification;
- no graph work or Timeline dependency inside the bank;
- target aggregation of animated bank values with provider submissions;
- one graph evaluation in `LateUpdate` after update sources are current.

The `AnimationTrack` remains Unity's curve editor. The bank is the animated
data surface, and the target remains the graph destination.

[Phase 5](Phase5-TypedSignalGraphAndControlCurves.md) replaces the bank. Its
`ControlCurveTrack` holds named, typed channels that authors create on the
fly and that blend across clips. A `ControlInputs` source takes over
Inspector and code input.

## 9. Aggregation and frame semantics

`ControlSignalTarget` is responsible for:

- accepting provider submissions;
- merging bank and provider values by stable identifier;
- retaining the current provider frame;
- merging events using documented semantics;
- evaluating the graph at most once per Unity frame;
- routing typed outputs after evaluation;
- clearing transient frame state at the intended boundary.

Same-frame intermediate output is not valid. Stateful graph nodes must not
advance multiple times because several tracks submitted values.

## 10. Geometry and other consumers

Procedural geometry implements additive control-slot adapters, not signal
acquisition. The generic signal package does not reference geometry.

This separation enables the same graph to drive:

- a simulated procedural mesh;
- a path or branch control;
- a transform;
- a material property;
- a debug or test consumer.

Geometry response profiles decide how routed values affect deformation. The
same normalised control can therefore influence force, stiffness, damping,
excitation, visual intensity, path parameters, or branch behavior without
being owned by the source.

## 11. Validation and performance

Validate:

- deterministic XAS seek and reverse scrub;
- overlap blending and event merge;
- typed graph compilation and route compatibility;
- provider and parameter-bank aggregation;
- at-most-once graph evaluation per frame;
- state reset and deterministic noise/Brownian behavior;
- slot and material/transform updates;
- no per-frame source or graph allocation after warmup;
- bounded graph, route, and provider capacities;
- no provider or Timeline types in the core package;
- clean consumer integration with Reactive Geometry regression suites.

Record graph node count, buffer sizes, target count, submissions per frame,
evaluation count, warm and cold CPU cost, managed allocation, and source
read/buffering cost.

## 12. Phase roadmap

Control Signals phases are numbered independently from Reactive Geometry.

1. [Phase 1 — XAS Timeline and Control Signals](Phase1-AudioTimelineControlSignals.md)
2. [Phase 2 — Hybrid Timeline, Vector, and Color Controls](Phase2-HybridTimelineVectorColorControls.md)
3. [Phase 3 — Timeline Control Curve Authoring](Phase3-TimelineControlCurveAuthoring.md)
4. [Phase 4 — Pulse-Triggered Envelopes](Phase4-PulseTriggeredEnvelopes.md)
5. [Phase 5 — Typed Signal Graph, Sources and Control Curves](Phase5-TypedSignalGraphAndControlCurves.md)
6. [Phase 6 — Authoring Usability](Phase6-AuthoringUsability.md):
   channel authoring in the Control Curve clip Inspector, XAS asset
   summaries and Timeline previews, and readable generated graphs.
   Implemented 2026-12-07; Timeline's Curves view still shows slot names
   (spike S2 failed).
7. [Phase 7 — XAS v2 Reader and Time-Aware Signals](Phase7-XasV2ReaderAndTimeAwareSignals.md):
   a reader for the audio pipeline's XAS version 2, graph inputs that
   follow what the graph asks for, and envelopes, anticipation ramps and
   musical time computed from the file per node. Implemented 2026-12-10;
   results in its section 20. Signals are picked by typing their names,
   because Graph Toolkit options cannot list an asset's contents (spike
   S5 failed), and no player build has been made yet.
8. [Phase 8 — XAS Subset Files](Phase8-XasSubsetFiles.md): reading the
   lighter files the audio pipeline and its viewers are to write, which
   hold chosen signals only, and writing the selection of what the
   graphs ask for so that such a file can be made. Implemented
   2026-12-11; results in its section 11.

Later XAS work, not yet in any phase, is listed in [FUTURE.md](FUTURE.md).

XR and interaction providers, previously planned as Phase 6, moved to the
[XR Interaction](../XRInteraction/Overview.md) area on 2026-12-06.

A [code review of Phases 1-4](Review.md) records the findings that Phase 5
resolves.

Existing Unity asset and test-scene directories retain historical names such
as `Assets/TestScenes/Phase7`, `Phase8`, and `Phase9`. These are implementation
artifact names, not the Control Signals phase numbers. Phase 5 recreates
those scenes under `Assets/TestScenes/ControlSignalsPhaseN` and removes the
historical folders.

Dependency order is:

```text
Phase 1: Scalar/pulse control, XAS, graph, and routing
    |
Phase 2: Typed vector/color graph and provider aggregation
    |
Phase 3: Native manual curve authoring through ParameterBank
    |
Phase 4: Pulse-triggered continuous envelopes
    |
Phase 5: Typed kind/value graph, source contract, control-curve track
    |
Phase 6: Authoring usability (channels, XAS previews, graph layout)
    |
Phase 7: XAS v2 reader, graph-driven requests, time-aware signals
    |
Phase 8: XAS subset files, selections written from the graphs
```

The geometry vertical slice in Phase 1 integrates with Reactive Geometry
without moving source-specific dependencies into the geometry package.

## 13. Shared hardening

Cross-area hardening remains a shared future gate rather than another geometry
or signal phase:

- cross-backend regression;
- GPU and CPU performance baselines;
- memory and lifecycle reports;
- Render Graph integration;
- motion vectors;
- CI/GPU-agent coverage;
- representative sample captures;
- user-facing editor tooling.

## 14. Definition of done

A Control Signals phase is complete only when:

1. provider and target contracts remain independent;
2. compilation and routing reject incompatible types;
3. seeking/scrubbing and source overlap have deterministic semantics;
4. frame aggregation produces one coherent graph evaluation;
5. warmed execution remains within managed-allocation limits;
6. integration consumers have EditMode and/or PlayMode coverage;
7. existing graph and target compatibility is preserved or deliberately
   migrated;
8. console, importer, shader, and Timeline diagnostics are clean;
9. a representative scene demonstrates the complete path;
10. frame, source, graph, routing, and memory behavior is measured against
    documented limits.
