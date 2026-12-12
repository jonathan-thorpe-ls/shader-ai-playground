# Control Signals Phase 5 - Typed Signal Graph, Sources and Control Curves

## Status

Implementation plan for Control Signals Phase 5 in the
[Control Signals Framework](../Overview.md).

**Implementation (2026-12-06, `dev`, uncommitted):** M1-M6 are implemented,
and the project compiles. All EditMode suites pass:

| Suite | Tests |
| --- | --- |
| Signals | 43 |
| Spikes | 8 |
| XAS reader | 4 |
| XAS fixture | 2 |
| Timeline | 1 |
| ProcGeo regression | 85 |
| Control Signals scene checks | 7 |

The demo builders are
`Assets/Editor/ControlSignalsPhase{1..5}DemoBuilder.cs`, under the menu
*Sonosthesia/Control Signals/Phase N*. They replace the old `Phase7/8/9`
scenes, which have been deleted.

Remaining work:

- M7 performance budgets.
- The `ControlSignalsPhase3/CurveAuthoringSpikes.unity` comparison scene is
  not recreated; the S1/S2 spike tests cover it.

Phases 1-4 proved the end-to-end path: provider frames, XAS Timeline
playback, Graph Toolkit authoring compiled to an engine-free runtime graph,
typed routing, frame aggregation, native curve authoring, and pulse
envelopes. The [Phase 1-4 code review](Review-Phases1-4.md) found that the main
remaining problems come from the internal representations, not the pipeline:

- one `ControlSignalType` enum mixes *when* a signal has a value
  (continuous or pulse) with *what* the value is (float, Vector2, Vector3,
  Color);
- operations are duplicated per value type (`Vector2Add`, `Vector3Add`, ...)
  and every operation record carries every operation's configuration;
- discrete data is limited to one `(strength, magnitude, started)` pulse per
  channel per frame;
- each source family integrates differently: fixed XAS channels,
  `channelXX` ParameterBank names, and no general code API;
- time-step, direction and time-base rules are applied inconsistently, so
  stateful nodes misbehave on reverse scrub and on pause.

Phase 5 replaces the graph type system, operation model, source contract and
Timeline curve authoring before XR work. XR interaction (now the
[XR Interaction](../../XRInteraction/Overview.md) area) needs vector and rotation events, which
the current pulse model cannot carry. Phase 5 keeps
the Phase 1 pipeline and package boundaries.

Phase 5 is a deliberate, breaking migration. Phase 1-4 graph assets,
`ParameterBank`, `ManualControlTrack` and the rejected Phase 3 prototypes
are not kept for compatibility. Every Phase 1-4 test scene is recreated with
equivalent or better functionality from regenerated builders (§15).

## Spike results (M0)

Run on Unity 6000.6.9f1 / Timeline 6.6.0. The spike tests remain in
`com.sonosthesia.signals/Tests/Spikes` and
`com.sonosthesia.signals.timeline/Tests/Spikes`, so the results can be
re-checked after an upgrade.

| Spike | Result | Evidence |
| --- | --- | --- |
| S1 fixed-slot template | **Pass.** 1, 4 and 16 animated template fields reach the mixer's behaviour clones, in memory and after save/reload | `FixedSlotTemplateSpikeTests` |
| S1 root cause of the Phase 3 rejection | Timeline binds a template field by the field name alone (`channel00`), because `AnimatedParameterUtility.GetAnimatedParameterBindingName` strips the template field. The Phase 3 builder wrote `template.channel00`, which never binds, so the clones kept their defaults. A binding type from a test-only assembly is rejected with `Invalid type`, so slot clips must live in a runtime assembly | same |
| S2 mirrored curves | Not run: not needed once S1 passed (§11.2 decision table) | — |
| S3a option-driven ports | **Pass.** Setting an option redefines ports automatically, both data type and port count | `GraphToolkitTypingSpikeTests` |
| S3b connections across count changes | **Pass.** Connections on unchanged ports survive a count change and save/reload; connections on removed ports are dropped | same |
| S3c generic marker port types | **Pass.** `SpikeEvent<Vector3>` connects only to the same closed type; not to `SpikeEvent<float>` or `float` | same |
| S3d `AnimationCurve` node option | **Fail.** `TrySetValue` returns false and the default is kept after reload. `PulseEnvelopeShape` stays | same |

Decisions:

- `ControlCurveTrack` uses **V1 fixed slots**: 64 float template fields plus
  a per-clip channel table.
- Nodes use one class per operation with a `Type` option and option-driven
  port counts.
- Event ports use `ControlEvent<T>` marker types.

## 1. Objective

Deliver a control graph and source model in which:

1. every port has a **kind**, Continuous or Event, and a **value type**;
   the two are independent;
2. value types include `float`, `Vector2`, `Vector3`, `Quaternion` and
   `Color`. A new type is added through one registry entry, its
   type-specific operations and a slot writer;
3. nodes convert between kinds: threshold and edge detection, envelopes,
   sample-and-hold, counters, gates and clocks;
4. every source uses one schema-and-handle contract: XAS, a new Timeline
   control-curve track, a code API, and later interaction providers;
5. a custom Timeline track holds named, typed variables that authors create
   on the fly, and blends them across clips and tracks;
6. the time step, direction and time base follow one shared rule;
7. warmed evaluation stays at zero managed allocation with bounded
   capacities.

## 2. Decisions

| Topic | Decision |
| --- | --- |
| Pipeline | Keep: Graph Toolkit authoring → importer → engine-free `CompiledControlGraph` → executor → routes |
| Package boundaries | Keep the Phase 1 dependency direction; the core references no XAS, Timeline, geometry or Graph Toolkit runtime |
| Signal model | `Port = (Kind, ValueType)` |
| Value storage | Flat float register file; each value takes `width` slots |
| Events | Bounded per-port event buffers; each event has a sub-frame time offset and a payload of the port's value type |
| Operations | Compact opcode records plus a shared constants table and side tables; operations are generic over width where possible |
| Port counts | Operations take variable-length input *and* output lists. Authoring nodes may set their port count from an option (for example a dispatcher with N outputs) |
| Allocation | Allocate only at bind, compile or rebuild. Per-frame paths follow the §19 rules and are enforced by allocation tests |
| Dispatch | Opcode `switch` over flat arrays, so the executor can later be compiled with Burst |
| Authoring nodes | One node per operation with a `Type` option, subject to spike S3 |
| Validation | One compiler pass serves both `OnGraphChanged` node markers and the importer |
| Sources | Declared schema `(name, kind, valueType, combine)`; handles are resolved once at bind |
| Curves in Timeline | New `ControlCurveTrack` with variables created on the fly; the exact implementation depends on spikes S1 and S2 |
| ParameterBank | Removed. Timeline authoring moves to `ControlCurveTrack`; code input moves to the code API |
| Route gain/bias | Removed. Artistic mapping belongs in the graph (Overview §3, principle 2) |
| Compatibility | No runtime migration of Phase 1-4 graph assets; builders regenerate every demo graph |

## 3. Scope

### In scope

- Kind and value-type model, value-type registry and type-aware blending.
- Runtime register file, event buffers, operation records and executor.
- Width-generic and type-specific operations, including Quaternion.
- Kind-conversion node family (§7).
- Reworked Graph Toolkit nodes, the shared compiler and node markers.
- Source schema, frame writer, target aggregation and the time base.
- XAS bridge migrated to the source contract, with events that carry
  sub-frame time and their own payloads.
- `ControlCurveTrack` and its clip, with authoring tools.
- Code API source.
- Generic slot contract and migration of every existing slot implementation.
- Removal of `ParameterBank`, `ParameterBinding`, `ManualControlTrack`,
  `Runtime/Rejected`, per-type slot interfaces and route gain/bias.
- Spikes S1-S3 with recorded evidence.
- Recreated Phase 1-4 test scenes and one new Phase 5 showcase scene.
- Fixes for the [review](Review-Phases1-4.md) findings, as listed in §14.

### Explicitly out of scope

- XR providers and interaction volumes (moved to [XR Interaction](../../XRInteraction/Overview.md)).
- Live audio analysis.
- Runtime graph authoring or runtime curve editing.
- Additive or override clip layering on `ControlCurveTrack` (§19).
- Exact Delay reconstruction across a seek (§12).
- Burst compilation of the executor. The design allows it; Phase 5 does
  not do it.
- Matrix, string, object or array value types.
- Graph Toolkit live wire highlighting.

## 4. Architecture

```text
 XAS clips ─┐
 ControlCurveTrack clips ─┤   IControlSource schema + handles
 code API (ControlInputs) ─┤   ─────────────────────────────►  ControlSignalTarget
 (later: other sources) ───┘                                    - one clock
                                                               - per-input combine
                                                               - event buffers
                                                               - evaluate ≤ once per frame
                                                                        │
                                                                        ▼
                                                        ControlGraphExecutor
                                                        - float register file
                                                        - event buffers
                                                        - opcode switch
                                                                        │
                                                                        ▼
                                                        resolved routes (typed)
                                                                        │
                                                                        ▼
                                                IControlSlotWriter<T> adapters
```

Package layout is unchanged:

```text
com.sonosthesia.signals            core types, registry, executor, target, code API, editor nodes/compiler
com.sonosthesia.signals.xas        XAS source, XasTrack, XAS preset nodes
com.sonosthesia.signals.timeline   ControlCurveTrack/Clip, TransformHeightControlSlot
com.sonosthesia.procgeo            ProceduralMeshControlSlots (migrated to new slot contract)
```

## 5. Signal kinds and value types

### Kinds

| Kind | Meaning | Storage |
| --- | --- | --- |
| `Continuous` | Has a value every evaluated frame, which may be marked unavailable | `width` registers plus an availability flag |
| `Event` | Zero to N occurrences in the current frame | Bounded event buffer; each event is `{TimeOffset, payload[width]}` |

`TimeOffset` is in seconds relative to the frame's `Time`. It is `≤ 0` in
forward playback and lies within `(-DeltaTime, 0]`. A source that does not
know sub-frame timing writes `0`.

An event has no duration. A source that has durations, such as XAS peaks,
exposes them as separate ports (§10.3).

### Value-type registry

```csharp
public readonly struct ControlValueType
{
    public readonly ushort Id;        // stable, serialized
    public readonly string Name;      // "float", "Vector3", ...
    public readonly byte Width;       // floats
    public readonly ControlBlendRule Blend;
    // Default value, validation (finite, normalised quaternion, ...) and
    // editor display are also registered here.
}
```

Initial registry:

| Type | Width | Default | Blend rule |
| --- | ---: | --- | --- |
| `float` | 1 | 0 | weighted mean |
| `Vector2` | 2 | (0,0) | component-wise weighted mean |
| `Vector3` | 3 | (0,0,0) | component-wise weighted mean |
| `Quaternion` | 4 | identity | weighted normalised lerp with hemisphere sign alignment to the first contributor |
| `Color` | 4 | (0,0,0,1) | component-wise weighted mean, linear space |

The registry is used by:

- the compiler, for port compatibility;
- the executor, to pick generic or type-specific operations;
- source aggregation (§10.2) and Timeline blending (§11);
- route resolution (§13).

Type IDs are serialized into compiled graphs. They are append-only and are
never reused.

### Adding a type

A later type such as `int` or `bool` requires:

1. a registry entry;
2. any type-specific opcodes;
3. an `IControlSlotWriter<T>` binding (§13);
4. tests for blend, validation and routing.

It requires no change to the existing operations, executor storage, frame
layout or source contract.

## 6. Runtime representation

### Compiled graph

```csharp
public sealed class CompiledControlGraph : ScriptableObject
{
    ControlInputDescriptor[]  inputs;        // name, id, kind, valueType, combine
    ControlOutputDescriptor[] outputs;       // name, id, kind, valueType, register/event slot
    ControlOp[]               operations;    // topological order
    int[]                     operandTable;  // variable-length input operand lists
    int[]                     resultTable;   // variable-length output lists
    float[]                   constants;     // per-op parameters, curve samples, gradient keys
    int                       registerCount; // floats
    int                       eventPortCount;
    int                       eventCapacity; // events per port per frame
    int                       stateFloatCount;
    int                       stateIntCount;
    int                       formatVersion;
}

[Serializable]
public struct ControlOp
{
    public ushort Opcode;
    public ushort ValueType;
    public byte   Width;
    public byte   Flags;
    public int    OperandOffset, OperandCount;   // into operandTable
    public int    ResultOffset, ResultCount;     // into resultTable
    public int    ConstantOffset, ConstantCount; // into constants
    public int    StateOffset, IntStateOffset;
}
```

Notes:

- No managed reference types inside `ControlOp`. Gradients, palettes and
  curve samples live in `constants`.
- `operandTable` and `resultTable` entries encode `(kind, index)`: a
  register base for continuous values, an event-port index for events.
  Operations therefore have any number of inputs and outputs, and each
  output can have its own kind and value type. Examples:
  - `Split` (Vector3 → 3 floats) and `ToHsv` (Color → 3 floats) have
    several continuous outputs;
  - `Dispatch` (§7) has N event outputs;
  - `Merge` has N inputs.
- A graph connection refers to a specific `(operation, output index)`, never
  only to an operation. The Phase 1-4 compiler assumed one output per node;
  Phase 5 does not.
- All counts and offsets are serialized. Nothing the executor depends on is
  recomputed and kept only in a non-serialized field (review N1).
- `formatVersion` is checked when an executor is created. A mismatch fails
  loudly and asks for a reimport.

### Executor storage

| Buffer | Size | Cleared |
| --- | --- | --- |
| `float[] registers` | `registerCount` | not cleared; each op writes its output every frame |
| `byte[] available` | continuous output count | per frame |
| `float[] eventTimes` | `eventPortCount × eventCapacity` | count reset per frame |
| `float[] eventPayloads` | `Σ width × eventCapacity` | count reset per frame |
| `int[] eventCounts` | `eventPortCount` | per frame |
| `float[] state`, `double[] stateTime`, `int[] intState` | compiled counts | on reset |
| diagnostics arrays | per op (§16) | on reset |

Absolute times such as envelope trigger times are stored as `double`
(review N1).

### Event capacity and overflow

The default `eventCapacity` is 8 per port per frame; the compiler accepts
1..32. When a buffer overflows, the earliest events are kept, the rest are
dropped, and a per-port drop counter is incremented. The counter is
visible in diagnostics and tests can assert on it. Phase 4's limit of one
started pulse per channel per frame is removed.

### Executor

```text
Evaluate(in ControlFrameHeader header, ControlInputBuffers inputs):
  step = ControlTimeStep.From(header)        // §12
  if step.Reset: reset state, diagnostics.LastResetReason = header.Reason
  copy/alias input registers and events
  for op in operations: switch (op.Opcode) { ... }
```

Generic opcodes loop over `op.Width`. Type-specific opcodes check `ValueType`
during compilation, not at runtime.

## 7. Operation set

### Width-generic (any registered numeric type)

`Constant`, `Add`, `Subtract`, `Multiply` (component-wise), `Scale` (by
float), `Divide` (with an explicit divide-by-zero value), `Min`, `Max`,
`Clamp`, `Remap`, `Lerp`, `Select` (by float threshold), `Smooth` (one-pole),
`AttackRelease`, `Slew`, `Delay` (§12).

For Quaternion, `Lerp` is normalised lerp. `Add`, `Subtract` and `Remap`
are rejected for Quaternion at compile time.

### Type-specific

| Type | Operations |
| --- | --- |
| float | `Smoothstep`, `Invert`, `Abs`, `Pow`, `Sin/Cos`, `Mix` |
| Vector2/3 | `Normalize`, `Length`, `Dot`, `Cross` (V3), `FromScalars`, `Split`, `Polar`, `Cylindrical`, `Spherical`, `DirectionWithLength`, `Oscillator`, `Brownian` |
| Quaternion | `FromEuler`, `ToEuler`, `AxisAngle`, `LookRotation`, `Multiply`, `Inverse`, `Slerp`, `Rotate(Vector3)` |
| Color | `FromHsv`, `ToHsv`, `Gradient`, `Palette`, `Tint`, `MultiplyScalar` (RGB only) |

All Phase 1-4 operations keep an equivalent. The mapping is verified by the
recreated test scenes (§15).

### Kind conversion

| Conversion | Node | Behaviour |
| --- | --- | --- |
| Continuous → Event | `Threshold Crossing` | rising, falling or both edges with hysteresis. Payload is the crossing value, or a fixed value |
| | `Change` | emits when the input changes by more than a tolerance. Payload is the new value |
| | `Peak Pick` | local maximum above a threshold with a minimum interval |
| | `Clock` | emits every N seconds, or at a rate from an input. Payload is the tick index as float. Ticks are derived from absolute time, so seeking is deterministic |
| Event → Continuous | `Envelope` | Phase 4 ADSR or custom curve, Max/Add overlap, voice stealing. Scale is `None` or `Payload` |
| | `Sample And Hold` | latches the payload of the latest event (any type) |
| | `Decay` | jumps to the payload and decays linearly or exponentially (replaces `PulseDecay`) |
| | `Counter` | event count since reset, with optional modulo |
| | `Toggle` / `Gate` | flips or opens for N seconds after each event |
| | `Rate` | events per second over a window |
| Event → Event | `Merge` | union of several inputs (multi-capacity port), ordered by time |
| | `Filter` | keeps events whose float payload is within a range |
| | `Every Nth`, `Probability` (seeded and deterministic), `Delay Events` |
| | `Dispatch` | one event input, N event outputs (N set by an option). Each event goes to one output, chosen by mode: `RoundRobin`, `Random` (seeded), or `ByPayload` (float payload selects the output index). Round-robin and random positions are state and reset on discontinuity (§12) |
| Continuous → Continuous (N) | `Switch` / `Demux` | routes one continuous input to one of N outputs by a float index; outputs that are not selected hold or fall to a default |
| Continuous (N) → Continuous | `Select N` | picks one of N continuous inputs by a float index |
| | `Map Payload` | applies a width-generic operation to every payload |

The Envelope uses each event's exact time (`frameTime + TimeOffset`) as the
trigger time. Envelope output therefore does not depend on frame rate even
for the start of an envelope, which Phase 4 §4 could not guarantee.

Stateful conversion nodes follow §12. On a discontinuity they clear their
voices or held state. They are seeded only by events that are reported at
the new time.

## 8. Graph authoring

### Port types

Graph Toolkit ports declare a C# data type. Phase 5 maps kinds and value
types onto C# types as follows:

- continuous ports use the value type directly: `float`, `Vector3`,
  `Quaternion`, `Color`, ...;
- event ports use the marker type `ControlEvent<T>`, for example
  `ControlEvent<Vector3>`.

The compiler maps both forms to `(Kind, ValueType)` through the registry.
Nothing at runtime refers to the marker types.

### One node per operation

Nodes that are generic over width expose a `Type` option. Their ports are
rebuilt from that option, so one `Add` node replaces the per-type add
nodes. This depends on spike S3. If option-driven ports are not
supported, the fallback is one node class per (operation, kind) and value
type, generated from a table.

### Variable port counts

Some nodes set their number of inputs or outputs from an integer option,
for example `Dispatch` outputs, `Merge` inputs or `Select N` inputs. They
use the same port-rebuild mechanism as the `Type` option, tested in spike
S3.

Rules:

- port names are stable and indexed (`Out 0`, `Out 1`, ...), so reducing
  the count removes only the highest ports and their connections;
- the compiler takes the count from the node's ports, never from a separate
  setting that could disagree with them;
- the count is bounded: 1..16 by default, with a per-node maximum and a
  validation error above it.

If S3 shows that ports cannot be rebuilt from an option, there are two
fallbacks:

- for multi-input nodes, one multi-capacity input port. The compiler orders
  its connections deterministically by upstream node position, then ID;
- for multi-output nodes, fixed-size node variants (`Dispatch 2`,
  `Dispatch 4`, `Dispatch 8`) generated from one definition.

### Source and output nodes

- `Input` node: options `Name`, `Kind`, `Type`. It produces one input
  descriptor.
- Provider presets (XAS RMS, XAS Onset, ...) are `Input` nodes with fixed
  options and a provider category, as the XAS nodes are today.
- `Output` node: options `Name`, `Kind`, `Type`.
- Each graph input name has exactly one kind and value type. A conflict is
  a compile error.

### Validation and markers

`ControlSignalGraphCompiler` is the only validator. `OnGraphChanged` runs it
and reports each error against its node or port through `GraphLogger`. The
importer runs the same compiler and refuses to produce an asset on error
(review G2). Errors include:

- missing outputs or empty names;
- unconnected required inputs;
- kind or type mismatches, and operations used with unsupported types;
- cycles;
- duplicate output names, and input names declared with conflicting kinds
  or types;
- invalid options, which are rejected, never clamped silently (review G3):
  - durations must be non-negative and finite;
  - envelope voices must be 1..64, and the graph-wide voice budget must not
    be exceeded;
  - event capacity must be 1..32;
  - custom curve samples must be finite and non-negative unless the node's
    policy allows otherwise;
- register, state, constant or operation budgets exceeded.

### Custom curves in nodes

Phase 4's `PulseEnvelopeShape` ScriptableObject is kept for node-local
curves until spike S3 shows that a direct `AnimationCurve` option persists.
The importer keeps its dependency on the shape artifact.

## 9. Compiler pipeline

```text
ControlSignalGraph (editor)
  → IR build:   one IR node per graph node; ports carry (Kind, ValueType);
                connections are (node, output port index) → (node, input port index)
  → resolve:    Type options, input descriptor merge, preset expansion
  → validate:   §8 list; collect all errors, don't stop at the first
  → schedule:   topological order from outputs
  → allocate:   registers, event ports, state, constants
  → lower:      ControlOp records + tables
  → CompiledControlGraph (formatVersion = 5)
```

The compiler is a plain class with no `AssetImportContext` dependency, so
EditMode tests can call it directly on graphs built in code.

## 10. Sources

### 10.1 Contract

```csharp
public readonly struct ControlInputDescriptor
{
    public readonly string Name;
    public readonly ControlSignalId Id;
    public readonly ControlSignalKind Kind;
    public readonly ushort ValueType;
    public readonly ControlCombine Combine;   // provider default; graph may override
}

public interface IControlSource
{
    ReadOnlySpan<ControlInputDescriptor> Schema { get; }
}

// Obtained from the target once per bind; contains resolved handles.
public sealed class ControlSourceBinding
{
    public bool TryGetHandle(ControlSignalId id, out ControlInputHandle handle);
    public void SetContinuous(ControlInputHandle h, float value, float weight = 1f);
    public void SetContinuous<T>(ControlInputHandle h, in T value, float weight = 1f) where T : unmanaged;
    public void AddEvent(ControlInputHandle h, float timeOffset, float payload);
    public void AddEvent<T>(ControlInputHandle h, float timeOffset, in T payload) where T : unmanaged;
    public void Submit(in ControlFrameHeader header);
}
```

Binding rules:

- Handles are resolved when the source binds, the graph is replaced, or the
  schema changes. Strings are never hashed or compared per frame
  (review B4).
- Schema entries that the graph does not use resolve to a no-op handle.
- Graph inputs that no bound source provides stay unavailable. They are
  listed in the target Inspector (§16).
- The generic `T` overloads check `T` against the registry at bind time,
  not per call.

### 10.2 Aggregation in the target

For each graph input and frame, the target combines the contributions of
every source:

| `ControlCombine` | Continuous | Event |
| --- | --- | --- |
| `Blend` (default) | registry blend rule with the given weights; normalised, so a lone contribution is not attenuated | union |
| `Max` | component-wise maximum of the values (float and vectors only); weights are ignored | union |
| `Sum` | component-wise sum of value × weight | union |
| `Last` | last submitter in deterministic source order | union |

Event unions are time-ordered and capacity-bounded (§6). Source order is
the binding order, which is stable and shown in the Inspector.

### 10.3 XAS source

- The schema is built from the XAS descriptor; it is no longer a fixed
  five-plus-four layout.
- Continuous inputs: `xas.rms`, `xas.lows`, `xas.mids`, `xas.highs`,
  `xas.centroid`.
- For each peak channel `c`:
  - `xas.peak.<c>`: Event, float payload = strength;
  - `xas.peak.<c>.magnitude`: Event, float payload = magnitude, with the
    same occurrences;
  - `xas.peak.<c>.active`: Continuous float, the maximum strength of the
    events active at the frame time.
- Each event's start time becomes its `TimeOffset`. A started event's
  payload comes only from that event (fixes review B6).
- Start detection covers `(previous, time]` in forward playback. On a
  discontinuity it covers `[time, time]` inclusive, so events at clip start,
  at `t = 0` and on the first frame after a loop fire (fixes review B7).
- Clip gain multiplies values; only the Timeline weight normalises the
  blend (fixes review B2).
- One reader per XAS asset per `PlayableGraph`, shared by every clip that
  uses it (review G6).
- Read errors are logged once per clip and latched; no new error is logged
  each frame.
- A change in which clips are active marks a discontinuity (Phase 1 §7).

### 10.4 Code API source

`ControlInputs` is a component, or a plain class owned by any script, that
implements `IControlSource` with a schema authored in the Inspector. It
binds to a `ControlSignalTarget`:

```csharp
var height = inputs.Resolve("manual.height");   // once
inputs.Set(height, 0.7f);                        // per frame, no allocation
inputs.Trigger(hitHandle, hitPosition);          // Vector3 event, offset 0
```

Rules:

- Code values persist until changed. Events last for one frame.
- Code inputs contribute with weight 1 and use each input's combine rule.
- `ControlInputs` replaces `ParameterBank` for Inspector and script input.
  Values stay serialized, so a value set in the Inspector survives reload.

### 10.5 Clock and time base

Each target has one clock:

| Clock | Frame time comes from |
| --- | --- |
| `Timeline` (default when any Timeline source is bound) | the latest Timeline source submission. Frames without a Timeline submission (paused director) reuse the last Timeline time with `DeltaTime = 0`, `Direction = Stationary` |
| `Game` | `Time.timeAsDouble` |
| `Unscaled` | `Time.unscaledTimeAsDouble` |

The clock never switches silently. Changing it, or the first Timeline
submission after game-clock frames, raises a discontinuity whose reason is
recorded (fixes review B5).

Events from a code source get `TimeOffset = 0` on any clock.

## 11. Timeline control curves

### 11.1 Target design

```text
ControlCurveTrack : TrackAsset        [TrackBindingType(ControlSignalTarget)]
  ControlCurveClip : PlayableAsset, ITimelineClipAsset
    ClipCaps: Blending | Extrapolation | ClipIn | SpeedMultiplier
    channels: List<ControlCurveChannel>
      - name              (stable ID = hash of name; renaming changes ID, curves kept)
      - valueType         (float, Vector2, Vector3, Quaternion-as-Euler, Color)
      - curves[width]     (Euler: 3 curves → Quaternion at evaluation)
      - restValue         (used outside curve key range if extrapolation = hold)
      - enabled
  ControlCurveMixer : PlayableBehaviour
    on graph build: union of clip channel names → source schema; resolve handles
    per frame:      for each active clip (weight > 0):
                       localTime → evaluate each enabled channel
                       SetContinuous(handle, value, weight)   (combine = Blend)
                    Submit(header)
```

Behaviour:

- Channels can be created, renamed, reordered and removed from the clip
  Inspector. Names are free text, with a picker that suggests the bound
  target graph's input names.
- Channels with the same name blend across overlapping clips with the
  Timeline weights, including ease-in/out. They blend across tracks and
  other sources through target aggregation (§10.2).
- Each channel's type must be the same across clips and must match the
  graph input. A mismatch is a validation error in the track Inspector and
  in the target Inspector.
- A name that no active clip covers is unavailable, never a stale value.
- Muted tracks contribute nothing.
- Values depend only on local clip time, so seek, reverse scrub and pause
  are exact.
- Live edits in Edit Mode apply without rebuilding the PlayableGraph,
  because the mixer reads curve data by reference.

### 11.2 Where the curve data lives

How curves are stored and edited depends on spikes S1 and S2 (§18 M0). All
three variants keep the §11.1 contract, so the target, mixer semantics and
tests do not change.

| Variant | Storage | Editing | Selected when |
| --- | --- | --- | --- |
| **V1 Fixed slots** | template behaviour with fixed fields (`slot00…slot31` floats); per-clip table `slot → {name, type, component}` | Timeline Curves View inline; slot labels come from the table only in the custom Inspector | S1 passes |
| **V2 Mirrored curves** | authored in `TimelineClip.curves` against per-channel property names that don't exist on the asset; an editor hook copies them into the clip's serialized `AnimationCurve`s on change | Timeline Curves View inline, showing channel names | S1 fails, S2 passes |
| **V3 Stored curves** | serialized `AnimationCurve`s per channel on the clip | clip Inspector `CurveField`s (Unity's native key/tangent editor popup) plus previews drawn by `ClipEditor` | S1 and S2 fail |

V3 is always implementable and is the guaranteed fallback. Its editor
tooling (§11.3) is built in every variant, because the channel Inspector
is needed anyway.

Runtime evaluation of `AnimationCurve` in the mixer is permitted. The "no
`AnimationCurve` on the hot path" rule (Phase 4 §6) applies to graph
execution, not to sources. A warmed mixer allocates nothing.

### 11.3 Authoring tools

- Clip Inspector: reorderable channel list with name, type, enabled, rest
  value and curve fields. Add, duplicate, rename and remove actions.
- `ClipEditor`: clip subtitle listing channel names, and small curve
  previews drawn in the clip background.
- Track Inspector: union of channels across clips, with type conflicts
  shown.
- Menu action: "Create channels from bound graph inputs".

### 11.4 Removed

- `ManualControlTrack`, `ManualControlPlayableAsset` and
  `ManualControlBehaviour`. Their one-value-per-clip model is a subset of
  `ControlCurveTrack`.
- `ParameterBank` and `ParameterBinding`, along with the `AnimationTrack`
  route to a bank.
- Everything under `com.sonosthesia.signals.timeline/Runtime/Rejected`.

The reasons each Phase 3 candidate was rejected stay recorded in the Phase
3 plan.

## 12. Time step, direction and stateful nodes

All stateful operations get their timing from one helper:

```csharp
readonly struct ControlTimeStep
{
    public readonly double Time;
    public readonly float  Integrate;   // seconds to integrate; ≥ 0
    public readonly bool   Reset;       // discontinuity this frame
}
```

| Frame | `Integrate` | `Reset` | Stateful behaviour |
| --- | --- | --- | --- |
| Forward, continuous | `DeltaTime` | no | integrate |
| Stationary (pause, redraw) | 0 | no | hold; history buffers do not advance |
| Reverse, continuous | 0 | no | hold |
| Direction change (including reverse → pause → forward) | 0 | yes | reset to the current input |
| Seek, loop, rebuild, clock change | 0 | yes | reset to the current input |

Rules:

- Sources record the last *non-stationary* direction, so reverse → pause →
  forward is reported as a discontinuity.
- A change in the set of active clips (a clip starting or ending, or two
  clips starting to overlap) is **not** a discontinuity. Clip weights already
  blend the change, and a reset there would make every stateful node jump at
  each clip boundary. A clip that starts during forward playback still
  detects events from its start (§10.3).
- No operation reads `DeltaTime` from the header directly. A unit test
  checks this by reflecting over the opcodes.
- Fixes review B1 for Slew, Decay, Delay and every new integrating node.

### Delay

The Phase 1 promise of exact `upstream(t - delay)` across seeks is
withdrawn. It would require re-sampling sources at arbitrary times, and the
code API and XR sources cannot do that. Delay becomes a time-stamped history:

- a ring buffer of `(time, value)` pairs, sized at compile time from
  `delay × maximumRate`. The default maximum rate is 240 Hz; the compiler
  rejects sizes above the budget;
- output is the value interpolated at `time - delay`;
- the delay therefore does not depend on frame rate;
- on reset the buffer is filled with the current value. This approximation
  is documented;
- `Integrate = 0` frames do not append to the buffer.

The Phase 1 plan §10 must be updated to reference this section when Phase 5
lands.

## 13. Routing and slots

```csharp
public interface IControlSlotTarget
{
    bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info); // kind + valueType
}
public interface IControlSlotWriter<T> where T : unmanaged
{
    void Write(int handle, in T value);
}
public interface IControlEventSlotWriter<T> where T : unmanaged
{
    void WriteEvent(int handle, float timeOffset, in T payload);
}
```

Rules:

- When routes are resolved, the target checks that the output and the slot
  agree on kind and value type, and that the slot implements the matching
  writer. It caches a typed delegate-free dispatch entry.
- `IControlVector2SlotTarget`, `IControlVector3SlotTarget` and
  `IControlColorSlotTarget` are removed.
- Route `gain` and `bias` are removed. Recreated scenes express them with a
  `Remap` or `Scale` node.
- Slot implementations to migrate:
  - `TransformHeightControlSlot`;
  - `UrpLitColorControlSlot`;
  - `HybridControlConsumer`;
  - `ProceduralMeshControlSlots` (procgeo). Its impulse trigger becomes an
    event slot.
- New generic slot: `TransformControlSlot`, with position (Vector3),
  rotation (Quaternion) and uniform/per-axis scale. It is used by the Phase 5
  showcase.

## 14. Review findings disposition

| Finding | Resolution in Phase 5 |
| --- | --- |
| B1 negative/zero time step in stateful nodes | §12 `ControlTimeStep` |
| B2 clip gain cancelled | §10.3 |
| B3 target with no graph throws | target guards; covered by a test |
| B4 bank allocation and string hashing | bank removed; handles resolved at bind (§10.1) |
| B5 silent time-base switch | §10.5 clock |
| B6 strength/magnitude not paired with the started event | §10.3 separate event ports with their own payloads |
| B7 first-frame events missed | §10.3 inclusive start on discontinuity |
| G1 envelope diagnostics | §16, per-operation diagnostics independent of outputs |
| G2 no node markers | §8 shared compiler |
| G3 silent clamping | §8 validation |
| G4 Phase 4 test gaps | §17 |
| G5 Delay semantics | §12 |
| G6 reader per clip, error spam | §10.3 |
| N1 nits | addressed by the new representation, or listed in M7 |

Fixes for B1-B7 should **not** be made in the Phase 1-4 code first, except
B3 if a working demo is needed in the meantime.

## 15. Test scene migration

Every Phase 1-4 scene is recreated by a builder under
`Assets/TestScenes/ControlSignalsPhaseN`, with matching
`Assets/StreamingAssets/ControlSignalsPhaseN` data. This retires the
historical `Phase7/8/9` folder names that the Overview mentions. The
builders are named `ControlSignalsPhaseNDemoBuilder` and live under the menu
`Sonosthesia/Control Signals/Phase N/...`.

Old scenes, graphs, Timelines and builders are deleted only after their
replacement passes its scene check below.

| Existing scene | What it demonstrates | Phase 5 replacement | Scene check |
| --- | --- | --- | --- |
| `Phase7/Phase7-XasSignals.unity` (`Phase7DemoBuilder`) | XAS RMS/Lows → Remap / Attack-Release → procgeo stiffness and amplitude; XAS main pulse → impulse trigger | `ControlSignalsPhase1/XasProceduralMesh.unity`: same graph with an `Input` preset and an `xas.peak.main` event output to the `ProceduralMeshControlSlots` event slot. `Synthetic.xas` moves to `StreamingAssets/ControlSignalsPhase1` | the mesh responds to RMS/Lows; each XAS peak fires one impulse; scrubbing back and forth never fires impulses in reverse |
| `Phase8/Phase8-HybridSignals.unity` (`Phase8DemoBuilder`) | XAS plus `ManualControlTrack` (`manual.radius/angle/height/hue`) → Polar, Cylindrical, HSV → Vector2/Vector3/Color outputs to `HybridControlConsumer` and `UrpLitColorControlSlot` | `ControlSignalsPhase2/HybridTypedControls.unity`: `XasTrack` plus a `ControlCurveTrack` with **two overlapping multi-channel clips** holding the four manual channels; the same typed graph using the generic nodes | Vector2, Vector3 and Color consumers update; the overlap region blends visibly; a muted curve track leaves those inputs unavailable |
| `Phase9/Phase9-CubeHeights.unity` (`Phase9CubeHeightDemoBuilder`, rejected `ControlCurveParameterTrack`) | named curves → Remap/Smoothstep → cube heights | merged into the next row | — |
| `Phase9/Phase9-ParameterBankCubeHeights.unity` (`Phase9ParameterBankDemoBuilder`) | `AnimationTrack` → `ParameterBank` channels 1-4 → four cube heights | `ControlSignalsPhase3/CurveCubeHeights.unity`: four named channels (`cube.a…d`) on one `ControlCurveTrack` clip plus a second, overlapping clip for two of them; a `ControlInputs` component drives a fifth cube from the Inspector/code | four cubes follow their curves; renaming a channel and its graph input keeps the curve; the fifth cube follows Inspector edits in Play and Edit Mode |
| `Phase9/Phase9-CurveAuthoringComparison.unity` (`Phase9CurveAuthoringDemoBuilder`) | side-by-side comparison of Phase 3 authoring candidates | `ControlSignalsPhase3/CurveAuthoringSpikes.unity`: the S1/S2 spike harnesses next to the selected variant, driving the same identity graph | each spike candidate shows its recorded pass/fail behaviour; the selected variant matches the reference values |
| `ControlSignalsPhase4/PulseEnvelopeCube.unity` (`Phase4PulseEnvelopeDemoBuilder`) | XAS pulses → Envelope Max vs Add → two cube heights | same folder, regenerated: `xas.peak.main` event → `Envelope` (Max, Add) → **Remap** → cube heights (route gain removed). **Add**: a third cube using `xas.peak.main.magnitude` as the payload, and a fourth using `Threshold Crossing` on `xas.rms` → `Envelope` | Max and Add cubes match the Phase 4 reference curve at fixed times; the magnitude cube differs as the fixture predicts; the threshold cube fires on RMS crossings |
| — | — | **New** `ControlSignalsPhase5/TypedEventsShowcase.unity` | see below |

### Phase 4 fixture changes

`PulseEnvelopeXasWriter` is updated so the fixture also covers the
behaviour that review findings B6 and B7 depend on:

- an event at `t = 0`;
- two events with durations, where the second starts inside the first;
- a non-flat RMS lane for the threshold cube;
- event ticks rounded rather than truncated.

The writer moves next to the builder and stays verified by the reader
fixture test.

### New Phase 5 showcase

`ControlSignalsPhase5/TypedEventsShowcase.unity`:

- **Quaternion:** a `ControlCurveTrack` Euler channel → `FromEuler` →
  `TransformControlSlot.rotation`, blended across two clips.
- **Vector3 events:** a `ControlInputs` source sends a Vector3 event on key
  press or Inspector button → `Sample And Hold` → `TransformControlSlot`
  position.
- **Conversions:** XAS RMS → `Threshold Crossing` → `Counter` → `Palette` →
  Color slot, plus `Clock` → `Toggle` → visibility scale.
- **Dispatch:** XAS peaks → `Dispatch` (4 outputs, round robin) → four
  `Envelope`s → four cube heights, so successive peaks visibly move across
  the row.
- **Diagnostics:** the target Inspector shows sources, unavailable inputs,
  event counts and drops, and the last reset reason.

## 16. Diagnostics

The `ControlSignalTarget` Inspector shows:

- clock, last frame time, direction and last reset reason;
- bound sources in combine order, and the inputs each one provides;
- graph inputs with no provider, and provided names the graph doesn't use;
- per input: current value or event count this frame, and drop counts;
- per stateful operation, not only per output:
  - Envelope: active voices, stolen count, last trigger time, last payload,
    overlap and scale configuration;
  - other stateful nodes: held value or counter;
- resolved route count, and route errors with the reason.

Diagnostics are written into preallocated per-operation arrays by the
executor and read by the Editor. The executor allocates nothing for them.

## 17. Testing

### Core EditMode

Registry and value types:

- blend rules per type; Quaternion sign alignment;
- validation rejects NaN and non-normalised input.

Executor:

- each width-generic operation for every allowed type;
- each type-specific operation against reference values;
- event buffers: ordering, capacity, overflow and drop counting.

Kind conversion:

- threshold hysteresis and edges;
- Clock determinism across seek;
- Envelope sub-frame trigger timing at 30, 60 and 120 Hz gives identical
  output;
- Envelope voice stealing, zero-length segments, expiry and reuse, and Max
  vs Add;
- `Dispatch`: round-robin order, seeded random repeatability, `ByPayload`
  index clamping, and reset on discontinuity; several events in one frame
  are spread across outputs in time order;
- `Split`, `ToHsv` and other multi-output operations write every output
  register;
- Sample And Hold for each type.

Time step:

- the §12 table row by row;
- Slew, Decay and Delay remain bounded under reverse and pause sequences;
- Delay length does not depend on frame rate.

Allocation:

- warmed evaluation allocates zero managed bytes, measured through
  `ControlSignalTarget` with every source type bound, not just the executor.

Isolation:

- two executors on one graph share no state.

### Compiler EditMode

- every §8 error produces a marker on the right node;
- variable port counts: increasing and decreasing the count keeps the
  connections on unchanged ports; the compiled operand and result lists
  match the ports;
- connections from a non-zero output index compile to the right register;
- an invalid graph produces no asset;
- operand lists with more than four inputs;
- format version mismatch;
- the shape artifact dependency triggers a reimport.

### Sources EditMode / PlayMode

XAS:

- schema matches the descriptor;
- B2, B6 and B7 cases;
- one shared reader per asset;
- an error is logged once.

`ControlCurveTrack`:

- overlap blending per type;
- unavailable outside clips;
- a mute;
- rename;
- save and reload;
- scrubbing in Edit Mode updates the target;
- the selected variant, V1, V2 or V3, passes the same suite.

`ControlInputs`:

- values persist and events last one frame;
- handles are resolved once.

Clock:

- a paused director keeps Timeline time;
- a clock change raises a discontinuity.

Aggregation:

- each `ControlCombine` mode with several sources.

Lifecycle:

- stop, disable, rebuild, graph replacement and scene reload leave no voice
  or held state.

### Scenes

Each §15 scene check is automated where possible: the PlayMode test loads
the scene, drives the director to fixed times, and asserts slot values. The
remaining checks are done by hand and recorded in the phase status.

### Regression

Reactive Geometry Phase 1-6 EditMode and PlayMode suites pass with the
migrated `ProceduralMeshControlSlots`.

## 18. Milestones

### M0 - Spikes

Each spike is time-boxed to about one day and records reproducible evidence
in this document.

**S1 - Fixed-slot template re-check.** Phase 2 showed that one
`template.value` field animates correctly. Phase 3 candidate B, with 16
fields, produced template defaults.

- Build a minimal track with a 4-field, then a 32-field, template.
- Author curves through Curves View, and separately through
  `AnimationClip.SetCurve` with binding paths copied from a Curves View
  edit.
- Read values in the mixer's `ProcessFrame`.
- Test in Edit Mode scrub and in Play Mode, before and after save/reload.
- Find the cause of the Phase 3 failure. Candidates: binding path, field
  visibility, the callback where values are read, or how the clone is
  created.

**Gate:** 32 fields animate correctly in Edit and Play Mode after reload →
V1 is available.

**S2 - Mirrored curves.** Add curves to `TimelineClip.curves` for property
names that don't exist on the clip asset.

- Does Curves View list and edit them, with keys and tangents?
- Does an `AnimationUtility.onCurveWasModified` hook, or equivalent, fire
  reliably so the curves can be copied into serialized `AnimationCurve`s?
- Does Timeline log warnings or errors at runtime for the missing
  properties?

**Gate:** inline editing works without errors and the copy stays in sync
through undo, save and reload → V2 is available.

**S3 - Graph Toolkit typing.** On Unity 6000.6:

- can an option rebuild a node's ports, including changing the port
  *count* (a `Dispatch` node with N outputs), with existing connections
  preserved on unchanged ports across save and reload?
- do multi-capacity input ports keep a stable connection order?
- can generic `ControlEvent<T>` types be port data types, and do they
  connect and persist?
- does an `AnimationCurve` node option persist yet?

**Gate:** decides the §8 node model and whether `PulseEnvelopeShape` stays.

**Gate for M0:** the variant (V1, V2 or V3) and the node model are recorded
in §11.2 and §8 before M1 starts.

### M1 - Type model and runtime

Registry, `ControlOp`, register file, event buffers, `ControlTimeStep`,
width-generic and type-specific operations, executor, diagnostics arrays.

**Gate:** core EditMode tests pass, including zero allocation, on graphs
compiled from code-built IR.

### M2 - Compiler and nodes

IR, validation, lowering, the node set from §7 in the S3-selected form,
node markers, presets.

**Gate:** compiler tests pass; an invalid graph shows node markers and
produces no asset.

### M3 - Source contract, target and code API

`IControlSource`, `ControlSourceBinding`, aggregation, clock, `ControlInputs`,
the new slot contract, `TransformControlSlot`, migration of every slot.

**Gate:** aggregation, clock and allocation tests pass through the target.

### M4 - XAS migration

XAS schema and event ports, shared reader, B2/B6/B7 fixes, updated Phase 4
fixture writer.

**Gate:** XAS source tests pass; the updated fixture produces the
documented events.

### M5 - Control curve track

`ControlCurveTrack` in the selected variant, authoring tools, removal of
`ManualControlTrack`, `ParameterBank` and `Runtime/Rejected`.

**Gate:** the curve-track suite passes; S1/S2 evidence is recorded.

### M6 - Scene migration

All §15 builders and scenes, the Phase 5 showcase, deletion of the old
scenes, builders and `Phase7/8/9` folders.

**Gate:** every §15 scene check passes; the Reactive Geometry regression
passes.

### M7 - Hardening

Performance measurements (§19), remaining nits, documentation updates:

- Overview §6-§9 and §13;
- Phase 1 §10 Delay;
- Phase 4 status notes that the plan has been superseded.

**Gate:** the definition of done (§21).

## 19. Performance and memory plan

### Allocation rules

Allocation is allowed only:

- in the compiler and importer;
- in executor creation;
- when a source binds or a graph is replaced;
- when routes are resolved;
- when a PlayableGraph is built.

After that, the following paths must allocate nothing:

- `ControlSignalTarget` per-frame work: aggregation, evaluation and route
  writes;
- every source's per-frame path: XAS mixer and reader, curve-track mixer,
  `ControlInputs`;
- executor evaluation and diagnostics writes;
- slot writers in the signals packages.

Rules for those paths:

- no LINQ, closures, lambdas or delegates created per frame; no `params`
  arrays; no string building or formatting; no `foreach` over interfaces
  or non-array collections;
- no boxing:
  - typed values cross the API only as generic `in T` with
    `T : unmanaged`, and are copied into float registers through
    `MemoryMarshal` / `Unsafe.As`, never through `object` or an
    interface;
  - slot writers are called through `IControlSlotWriter<T>` resolved at
    bind, never `is` / `as` checks per frame;
- no growing collections. Every buffer is sized at bind from compiled
  counts, and overflow is counted and dropped (§6);
- no Unity API calls that allocate (`GetComponents`, `name`, `tag`,
  `GetCurrentAnimatorClipInfo`, ...). Unity objects that are needed are
  cached at bind;
- logging from a per-frame path is latched to once per cause, and the
  message is built only at that moment;
- rebuilding the same graph reuses existing buffers when the compiled counts
  are unchanged, so toggling a target or editing in Edit Mode does not
  churn memory;
- Editor Inspectors and diagnostics UI may allocate. They read executor
  arrays and never call evaluation.

Allocation tests measure `GC.GetAllocatedBytesForCurrentThread` over at
least 1000 warmed frames for:

- the target with each source type bound, and with all of them together;
- a trigger-heavy event fixture that includes overflow, voice stealing and
  `Dispatch`;
- discontinuity and reset frames, which must also be allocation-free;
- the curve-track mixer during scrubbing in Edit Mode, through the PlayMode
  harness.

### Budgets

Budgets for the Phase 5 showcase and the recreated Phase 2 scene:

- 120 Hz target evaluation;
- up to 512 operations, 4096 registers and 64 event ports per graph;
- event capacity 8 per port (32 maximum);
- up to 64 envelope voices per node and 256 per graph;
- up to 64 curve channels per `ControlCurveTrack`;
- zero managed allocation after warm-up, across target, sources and
  executor;
- no string hashing, dictionary lookup or reflection per frame.

Measure:

- per-evaluation CPU time (mean and 99th percentile);
- curve-track mixer cost per channel;
- compiled asset size;
- register, state and event bytes;
- comparison with the Phase 4 executor on the recreated Phase 4 scene.

## 20. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Inline Curves View editing is unavailable for channels created on the fly | S1 and S2 first; V3 with native `CurveField` editing and clip previews as the guaranteed fallback |
| Graph Toolkit cannot rebuild ports from options or use generic port types | S3; fallback to generated per-type node classes from one table |
| Rewrite regresses Phase 1-4 behaviour | §15 scene checks with Phase 4 reference values; Reactive Geometry regression; old scenes deleted only after replacements pass |
| Quaternion blending surprises authors | author as Euler curves; document normalised-lerp blending with sign alignment; showcase scene covers it |
| Event buffers overflow silently | drop counters in diagnostics and tests |
| Opcode `switch` becomes large | width-generic operations keep it bounded; group type-specific operations in static helpers per type |
| Removing route gain/bias surprises users | builders show the `Remap`/`Scale` pattern; documented in the Overview |
| Breaking change for graph assets outside this repo | none are known; `formatVersion` makes stale assets fail loudly |

## 21. Definition of done

Control Signals Phase 5 is complete when:

1. spikes S1-S3 are recorded, and the curve variant and node model are
   selected with evidence;
2. ports carry independent kind and value type, and Quaternion is
   supported end to end;
3. adding a value type needs only the steps in §5, which a test type in the
   test assembly demonstrates;
4. the §7 kind-conversion nodes work, with deterministic seek behaviour;
5. XAS, `ControlCurveTrack` and `ControlInputs` all use the §10 source
   contract, and the target uses one documented clock;
6. `ControlCurveTrack` supports channels created on the fly, blending by
   name across clips and tracks, and save/reload;
7. stateful operations follow §12 and are bounded under reverse and pause;
8. validation shows graph node markers and an invalid graph produces no
   asset;
9. every review finding is resolved as listed in §14;
10. warmed evaluation through the target allocates zero managed bytes,
    including on reset frames and with every source type bound (§19);
    operations with variable input and output counts, including `Dispatch`,
    compile and run;
11. every §15 scene is recreated and passes its check, the old scenes and
    builders are removed, and the Phase 5 showcase exists;
12. the Reactive Geometry regression suites pass;
13. the Overview and the affected phase plans are updated;
14. the performance and memory figures in §19 are recorded.

## 22. Later work

- Additive and override layers on `ControlCurveTrack`.
- Exact-seek history for Envelope and Delay (bounded pre-roll).
- Burst-compiled executor.
- `int`, `bool` and matrix value types.
- Graph Toolkit live value inspection or wire highlighting.
- XR and interaction providers on the §10 source contract, in
  [XR Interaction](../../XRInteraction/Overview.md).
- Usability follow-ups in [Phase 6](Phase6-AuthoringUsability.md).
