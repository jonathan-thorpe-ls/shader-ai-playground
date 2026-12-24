> **Superseded on 2026-12-24.** This was the section's only page, written
> on 2026-12-06, before Control Channels existed. It is kept as a log. The
> section as it is now: [Overview](../Overview.md). Only the links below
> were changed.

# XR Interaction

Design and roadmap for XR and spatial interaction in the repository's
Unity project (`Unity/`): hands, controllers and gestures that drive geometry and
other consumers.

This area was split out of the
[Control Signals Framework](../../ControlSignals/Overview.md) on 2026-12-06.
Until then it was planned as Control Signals Phase 6; that phase number now
belongs to
[Control Signals Phase 6 — Authoring Usability](../../ControlSignals/Done/Phase6-AuthoringUsability.md).
XR Interaction phases are numbered independently.

Control Signals owns signal acquisition, Timeline authoring, graph
processing, aggregation and routing. Geometry generation, simulation and
rendering are owned by [Reactive Geometry](../../ReactiveGeometry/Overview.md).
XR Interaction owns tracking providers, gesture interpretation, spatial
queries and interaction constraints. It builds on the other two areas
without changing their contracts.

## 1. Vision

Make hands, controllers and gestures one more control source. An XR
provider publishes named, typed signals and events through the Control
Signals source contract (`IControlSource`, `ControlSourceBinding`). The
graph processes them like any other source, alone or mixed with audio and
authored curves. Geometry receives generic response fields and attributes,
never XR APIs.

## 2. Dependencies on Control Signals

XR Interaction relies on what Control Signals Phase 5 delivered:

- the schema-and-handle source contract (Control Signals
  [Design](../../ControlSignals/Design.md) §9);
- event ports with typed payloads. XR needs Vector3 and Quaternion events
  (contact points, grab poses), which the Phase 1-4 pulse model could not
  carry;
- typed control slots (`IControlSlotTarget`, `IControlSlotWriter<T>`,
  `IControlEventSlotWriter<T>`) for interaction targets and constraints;
- target aggregation, so XR, XAS and curve sources can feed one graph.

Dependency direction:

```text
consumer packages (procgeo, ...)
        |
        v
com.sonosthesia.signals
        ^
        |
XR integration package (planned)
```

`com.sonosthesia.signals` must not reference XR packages. The XR integration
package adapts provider data to the shared contracts.

## 3. Scope

### In scope

- Provider-independent XR interaction sources.
- Interaction volumes, events and constraints.
- Spatial queries for interaction (broad and narrow phase).
- XR targets and constraint slots on consumers.
- Graphs that mix audio and interaction signals.

### Out of scope

- XR-specific code in the generic signal layer.
- Provider-specific gesture or geometry code in `com.sonosthesia.signals`.
- Haptics, unless a later phase adds it.

## 4. Provider tracking and response

Provider tracking stays separate from response:

- hands and controllers expose position, velocity, orientation, a stable
  source ID, and trigger, pinch and grab strengths;
- gestures are interpreted as point/sphere, capsule, cone, box, grab or
  impulse volumes;
- touch, push, pinch, hit, grab, and two-hand stretch and twist are
  reusable interaction controls;
- continuous sources, discrete events and persistent grab constraints stay
  distinct;
- spatial broad and narrow queries belong to the interaction adapter, not
  to the provider-neutral graph;
- geometry consumes generic response fields and attributes, not XR APIs.

## 5. Slots and consumers

XR adds slot components for interaction targets, for example:

- XR constraints and interaction fields on procedural geometry;
- grab constraints that hold a pose while a grab event is active.

These use the Control Signals slot contract. Arbitrary reflected properties
remain out of scope.

## 6. Phase roadmap

1. **Planned — XR and interaction providers:** provider-independent
   interaction sources, reusable volumes and events, grab constraints, and
   one fingertip-to-grid vertical slice.

A detailed phase plan will be written when the phase starts.
