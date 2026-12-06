# Control Signals - Design

Developer reference for the Control Signals packages as implemented in
Phase 5. It describes the architecture, the runtime data model, the frame
lifecycle, and how to extend the system. For usage, see the
[Manual](Manual.md); for history and rationale, see the
[Overview](Overview.md), the phase plans and the [Review](Review.md).

Diagrams use [Mermaid](https://mermaid.js.org/) and render on GitHub and in
most Markdown previewers.

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Packages and assemblies](#2-packages-and-assemblies)
3. [Core concepts](#3-core-concepts)
4. [Value types](#4-value-types)
5. [Authoring and compilation](#5-authoring-and-compilation)
6. [Compiled graph format](#6-compiled-graph-format)
7. [Executor](#7-executor)
8. [Time and discontinuities](#8-time-and-discontinuities)
9. [Sources and aggregation](#9-sources-and-aggregation)
10. [Target and routing](#10-target-and-routing)
11. [Timeline integration](#11-timeline-integration)
12. [XAS integration](#12-xas-integration)
13. [Frame lifecycle end to end](#13-frame-lifecycle-end-to-end)
14. [Performance and allocation rules](#14-performance-and-allocation-rules)
15. [Extension guide](#15-extension-guide)
16. [Testing](#16-testing)
17. [Known limitations](#17-known-limitations)

---

## 1. Purpose and principles

Control Signals turns named, typed signals from any source (XAS audio
analysis, Timeline curves, code, Inspector values) into values and events
written to named slots on scene components. A compiled graph does the
processing in between.

```mermaid
flowchart LR
    subgraph Sources
        XAS[XAS Timeline track]
        Curves[Control Curve track]
        Inputs[ControlInputs / code]
    end
    subgraph Target[ControlSignalTarget]
        Agg[Aggregate inputs] --> Exec[ControlGraphExecutor] --> Routes[Route writers]
    end
    Graph[(CompiledControlGraph asset)] -.-> Exec
    XAS --> Agg
    Curves --> Agg
    Inputs --> Agg
    Routes --> Slots[Slot components<br/>transform, material, procgeo, ...]
```

Design principles:

- **Sources and consumers are decoupled.** Sources only know signal names;
  consumers only know slot names. The graph and its routes connect them.
- **Typed ports.** Every port has a *kind* (continuous or event) and a
  *value type* (float, Vector2, Vector3, Quaternion, Color, or a registered
  custom type). Kind and value type are independent.
- **Engine-free core.** Compilation and execution live in the runtime
  assembly and depend only on `UnityEngine` math types. Graph Toolkit is
  used only by the editor adapter.
- **One signature table.** `ControlOpSignatures.TryCreate` defines ports,
  parameters and state for every operation. The builder, the executor and
  the editor nodes all read it.
- **Deterministic time.** Stateful operations integrate only on forward,
  continuous frames and reset on discontinuities. They never read the raw
  frame delta directly.
- **No steady-state allocation.** After warm-up, evaluation allocates
  nothing. This is enforced by a test.

## 2. Packages and assemblies

```mermaid
flowchart TB
    subgraph signals[com.sonosthesia.signals]
        SR[Sonosthesia.Signals.Runtime]
        SE[Sonosthesia.Signals.Editor]
    end
    subgraph signals.xas[com.sonosthesia.signals.xas]
        XSR[Sonosthesia.Signals.Xas.Runtime]
        XSE[Sonosthesia.Signals.Xas.Editor]
    end
    subgraph signals.timeline[com.sonosthesia.signals.timeline]
        TR[Sonosthesia.Signals.Timeline.Runtime]
        TE[Sonosthesia.Signals.Timeline.Editor]
    end
    XASR[Sonosthesia.Xas.Runtime<br/>com.sonosthesia.xas]
    PG[Sonosthesia.ProcGeo.Runtime.URP<br/>com.sonosthesia.procgeo]
    GT[UnityEditor.GraphToolkitModule]
    TL[Unity.Timeline]

    SE --> SR
    SE --> GT
    XSR --> SR
    XSR --> XASR
    XSR --> TL
    XSE --> XSR
    XSE --> SE
    TR --> SR
    TR --> TL
    TE --> TR
    PG --> SR
```

| Assembly | Folder | Contents |
| --- | --- | --- |
| `Sonosthesia.Signals.Runtime` | `Runtime/Core` | ids, value types, frames, compiled graph, executor, sources, target, routes, generic slots (`TransformControlSlot`, `UrpLitColorControlSlot`, `HybridControlConsumer`), `ControlInputs` |
| | `Runtime/Compilation` | `ControlOpcode`, `ControlOpSignatures`, `ControlGraphBuilder` |
| `Sonosthesia.Signals.Editor` | `Editor/Graph` | Graph Toolkit graph, nodes, the adapter (`ControlSignalGraphCompiler`), the `.controlgraph` importer, `PulseEnvelopeShape` |
| | `Editor` | target and `ControlInputs` Inspectors |
| `Sonosthesia.Signals.Xas.Runtime` | | `XasAnalysisAsset`, `XasPlayableAsset`, `XasTrack` and its mixer, `XasControlSignals` (signal names and schema) |
| `Sonosthesia.Signals.Xas.Editor` | | XAS preset input nodes, analysis asset Inspector |
| `Sonosthesia.Signals.Timeline.Runtime` | | `ControlCurveTrack`, `ControlCurveClip`, `ControlCurveBehaviour`, `TransformHeightControlSlot` |
| `Sonosthesia.Signals.Timeline.Editor` | | `ControlCurveClipUtility` (curve authoring), `ControlCurveClipEditor` |

`com.sonosthesia.procgeo` implements slots (`ProceduralMeshControlSlots`) and
therefore depends on the signals runtime, never the other way round.

## 3. Core concepts

| Concept | Type | Role |
| --- | --- | --- |
| Signal id | `ControlSignalId` | 64-bit FNV-1a hash of a name; used for inputs, outputs and slots |
| Kind | `ControlSignalKind` | `Continuous` (a value every frame) or `Event` (zero or more time-stamped payloads per frame) |
| Value type | `int` id, `ControlValueTypes` registry | width, default, blend rule, codec |
| Compiled graph | `CompiledControlGraph` | immutable asset: inputs, outputs, ops, operands, constants, initial registers |
| Executor | `ControlGraphExecutor` | runs a compiled graph; owns registers, event buffers and state |
| Source | `IControlSource` | declares a schema of named, typed inputs |
| Binding | `ControlSourceBinding` | one source attached to one target; holds the source's values and events |
| Target | `ControlSignalTarget` | MonoBehaviour: aggregates sources, evaluates, writes routes |
| Route | `ControlRoute` | serialized `(output name → object, slot name)` |
| Slot | `IControlSlotTarget` + writer interfaces | a named, typed destination on a component |

### 3.1 Core class diagram

```mermaid
classDiagram
    direction LR
    class ControlSignalTarget {
        -CompiledControlGraph graph
        -ControlClock clock
        -ControlRoute[] routes
        -List~ControlSourceBinding~ _bindings
        -ControlGraphExecutor _executor
        -IControlRouteWriter[] _routeWriters
        +SetGraph(graph)
        +SetRoutes(routes)
        +SetClock(clock)
        +Bind(IControlSource) ControlSourceBinding
        +Evaluate() bool
        +Evaluate(in ControlFrameHeader) bool
        +Rebuild()
        +TryGetOutput~T~(name, out T) bool
        +TryGetInputValue~T~(name, out T) bool
        +IsInputAvailable(int) bool
        +Problems IReadOnlyList~string~
    }
    class CompiledControlGraph {
        <<ScriptableObject>>
        +FormatVersion int
        +InputCount int
        +OutputCount int
        +EventCapacity int
        +GetInput(int) ControlGraphInput
        +GetOutput(int) ControlGraphOutput
        +GetOperation(int) ControlOp
        +TryGetInputIndex(name, out int) bool
        +TryGetOutputIndex(name, out int) bool
    }
    class ControlGraphExecutor {
        -float[] _registers
        -float[] _state
        -double[] _doubleState
        -int[] _intState
        -int[] _eventCounts
        +Evaluate(in ControlFrameHeader)
        +Reset(ControlDiscontinuity)
        +SetInput~T~(int, in T)
        +AddInputEvent~T~(int, float, in T) bool
        +GetOutput~T~(int) T
        +GetOutputEvent(int, int, out float) ReadOnlySpan~float~
    }
    class ControlSourceBinding {
        +Source IControlSource
        +GetHandle(name) ControlInputHandle
        +SetContinuous~T~(handle, in T, weight)
        +AddEvent~T~(handle, offset, in T)
        +BeginFrame()
        +Submit(in ControlFrameHeader)
        +RefreshSchema()
        +Dispose()
    }
    class IControlSource {
        <<interface>>
        +Schema ReadOnlySpan~ControlInputDescriptor~
    }
    class IControlFrameContributor {
        <<interface>>
        +Contribute(ControlSourceBinding)
    }
    class ControlRoute {
        +Enabled bool
        +Output string
        +Target Object
        +Slot string
    }
    class IControlSlotTarget {
        <<interface>>
        +TryGetControlSlot(id, out handle, out info) bool
    }
    class IControlRouteWriter {
        <<interface>>
        +Write(ControlGraphExecutor)
    }

    ControlSignalTarget --> CompiledControlGraph
    ControlSignalTarget *-- ControlGraphExecutor
    ControlSignalTarget *-- "0..*" ControlSourceBinding
    ControlSignalTarget *-- "0..*" ControlRoute
    ControlSignalTarget *-- "0..*" IControlRouteWriter
    ControlSourceBinding --> IControlSource
    IControlFrameContributor --|> IControlSource
    ControlGraphExecutor --> CompiledControlGraph
    IControlRouteWriter ..> IControlSlotTarget : writes
    ControlRoute ..> IControlSlotTarget : resolved to
```

## 4. Value types

`ControlValueTypes` is a static registry indexed by a small integer id. Each
entry (`ControlValueTypeInfo`) holds:

| Field | Meaning |
| --- | --- |
| `Id` | 1-5 built-in, 32-63 custom (`ControlValueType.FirstCustom`..`MaximumId`) |
| `Name`, `ClrType` | display name and the unmanaged CLR type |
| `Width` | number of floats, 1..16 (`MaximumWidth`) |
| `Default` | value used for unconnected and unavailable inputs |
| `Blend` | `WeightedMean` or `QuaternionNlerp` (hemisphere-aligned) |
| `Arithmetic` | whether arithmetic ops (Add, Remap, Smooth, ...) accept it |
| `RouteWriterFactory` | creates typed route writers for slots of this type |

| Built-in | Id | Width | Blend | Arithmetic | Default |
| --- | --- | --- | --- | --- | --- |
| `float` | 1 | 1 | weighted mean | yes | 0 |
| `Vector2` | 2 | 2 | weighted mean | yes | (0, 0) |
| `Vector3` | 3 | 3 | weighted mean | yes | (0, 0, 0) |
| `Quaternion` | 4 | 4 | nlerp | no | identity |
| `Color` | 5 | 4 | weighted mean | yes | (0, 0, 0, 1) |

`ControlValueCodec<T>` caches the id and the read and write delegates per
CLR type, so generic APIs (`SetInput<T>`, `GetOutput<T>`, `SetContinuous<T>`,
`AddEvent<T>`) convert without boxing. All values are stored as flat `float`
spans everywhere at runtime.

`ControlValueTypeOption` is an enum mirror of the built-in ids, used for
serialized fields and node options.

## 5. Authoring and compilation

### 5.1 Pipeline

```mermaid
flowchart LR
    A[.controlgraph<br/>Graph Toolkit asset] -->|ControlSignalGraphImporter| B[ControlSignalGraphCompiler<br/>editor adapter]
    B -->|AddInput / AddOperation / Connect| C[ControlGraphBuilder<br/>runtime IR]
    C -->|Build: validate, order, allocate| D[ControlGraphData]
    D -->|CompiledControlGraph.Create| E[(CompiledControlGraph<br/>main imported object)]
    S[ControlOpSignatures] -.-> B
    S -.-> C
    S -.-> X[ControlGraphExecutor]
    E --> X
```

- `ControlSignalGraph` (Graph Toolkit) is the authored asset with the
  extension `.controlgraph`. `OnGraphChanged` runs the same compiler and
  reports errors on nodes and ports while editing.
- `ControlSignalGraphImporter` (`[ScriptedImporter(5, "controlgraph")]`)
  compiles on import. If there are errors it logs them and produces no
  compiled object. Dependencies such as a `PulseEnvelopeShape` are
  registered so the graph reimports when they change.
- `ControlGraphBuilder` is engine-free and can also be driven from code and
  tests.

### 5.2 Editor node model

```mermaid
classDiagram
    direction TB
    class Node { <<Graph Toolkit>> }
    class ControlNode {
        <<abstract>>
        #ReadOption~T~(name, fallback) T
        #TryReadNumber(name, out float) bool
    }
    class ControlInputNode {
        Name, Kind, Type, Combine options
        output port "Value"
        #IsPreset / PresetName / PresetKind / PresetValueType
    }
    class XasInputNode { <<preset>> }
    class ControlOutputNode {
        Name, Kind, Type options
        input port "Value"
    }
    class ControlGraphSettingsNode { Event Capacity option }
    class ControlOpNode {
        <<abstract>>
        +Opcode ControlOpcode
        Type option, Count option
        one option per signature parameter
        +TryGetSignature(out sig, out error) bool
        +BuildParameters(sig, errors, out float[]) bool
        +Dependencies IEnumerable~Object~
    }
    class EnvelopeNode { Shape option; samples the curve into 64 values }
    class PaletteNode { Color 0..3 options }
    class GradientNode { Start, End, Wrap options }

    Node <|-- ControlNode
    ControlNode <|-- ControlInputNode
    ControlInputNode <|-- XasInputNode
    ControlNode <|-- ControlOutputNode
    ControlNode <|-- ControlGraphSettingsNode
    ControlNode <|-- ControlOpNode
    ControlOpNode <|-- EnvelopeNode
    ControlOpNode <|-- PaletteNode
    ControlOpNode <|-- GradientNode
```

Each concrete op node is a few lines: it names its `Opcode`, and optionally a
default type, whether the type is fixed (`HasTypeOption`), the option type of
a parameter (enum, int, bool), and extra options. Ports are not declared by
hand. `OnDefinePorts` asks `ControlOpSignatures` for the signature of the
current Type and Count options, so changing an option rebuilds the ports.

The port data type encodes both kind and value type. Continuous ports use
the CLR type (`float`, `Vector3`, ...). Event ports use the marker type
`ControlEvent<T>`. Graph Toolkit therefore refuses wires between mismatched
kinds or types, and `ControlPortTypes.TryParse` recovers `(kind, type)`
during compilation.

The adapter also accepts Graph Toolkit **constant nodes** (`IConstantNode`,
as a `Constant` op) and **variable nodes** (`IVariableNode`, as an input
named after the variable, combined with `Blend`).

### 5.3 Builder validation

`ControlGraphBuilder.Build()` returns a `ControlGraphBuildResult` with
`Errors`. Each `ControlGraphError` carries the node, port and context
object, so the editor can mark the right element. It checks, in order:

1. **Signatures.** Each op's `(opcode, type, count, parameters)` is valid
   (parameter ranges, budgets such as voices and delay entries).
2. **Connections.** Endpoints exist; kind and value type match exactly; an
   input port has at most one wire.
3. **Required inputs.** Required event inputs (for example Envelope
   `Trigger`) must be connected. Continuous inputs fall back to their
   defaults.
4. **Inputs.** Several input nodes with the same name are merged into one
   graph input; they must agree on kind, type and combine rule.
5. **Outputs.** Names are unique and every output is connected. A
   non-empty graph needs at least one output.
6. **Cycles.** An iterative depth-first search; the cycle is reported on
   its nodes.
7. **Budgets.** Operations ≤ 4096, registers ≤ 2^20, event ports ≤ 1024,
   state ≤ 2^20, envelope voices ≤ 1024 per graph.

Ops are then emitted in topological order. Registers are allocated for every
continuous output, and event ports for every event output. Unconnected
continuous inputs are lowered to **preloaded registers**: the default value
is written into `InitialRegisters` once, so there is no `Constant` op and
no per-frame cost.

## 6. Compiled graph format

`CompiledControlGraph` (format version 5) stores flat arrays:

```mermaid
classDiagram
    direction LR
    class CompiledControlGraph {
        ControlGraphInput[] inputs
        ControlGraphOutput[] outputs
        ControlEventPort[] eventPorts
        ControlOp[] operations
        string[] operationLabels
        int[] operands
        int[] results
        float[] constants
        float[] initialRegisters
        int eventCapacity
        int eventPayloadCount
        int stateCount
        int doubleStateCount
        int intStateCount
    }
    class ControlGraphInput {
        string Name
        long Id
        ControlSignalKind Kind
        int ValueType
        ControlCombine Combine
        int Location
    }
    class ControlGraphOutput {
        string Name
        long Id
        ControlSignalKind Kind
        int ValueType
        int Location
    }
    class ControlEventPort {
        int ValueType
        int Width
        int PayloadOffset
    }
    class ControlOp {
        ushort Opcode
        byte ValueType
        byte Width
        ushort Count
        OperandOffset / OperandCount
        ResultOffset / ResultCount
        ConstantOffset / ConstantCount
        StateOffset / StateCount
        DoubleStateOffset / DoubleStateCount
        IntStateOffset / IntStateCount
    }
    CompiledControlGraph *-- ControlGraphInput
    CompiledControlGraph *-- ControlGraphOutput
    CompiledControlGraph *-- ControlEventPort
    CompiledControlGraph *-- ControlOp
```

**Operands and results** are encoded as `(kind << 28) | index`
(`ControlOperand`):

| Kind | Value | Index refers to |
| --- | --- | --- |
| `None` | 0 | unconnected optional event input |
| `Register` | 1 | first float of a value in the register file |
| `Event` | 2 | an event port |

A continuous input or output `Location` is a register operand; an event one
is an event-port operand. Parameters (`ControlParameterSpec`) are stored in
`constants`. Ops that accept a tail (`Envelope` curve samples, `Constant`
values, `Gradient` and `Palette` keys) append extra constants after the
fixed parameters.

## 7. Executor

### 7.1 Memory

| Store | Type | Contents |
| --- | --- | --- |
| Registers | `float[]` | every continuous value; initialised from `InitialRegisters` |
| Event buffers | per port: count, dropped, sorted time offsets, payloads | capacity `EventCapacity` (default 8, max 32) per port |
| State | `float[]`, `double[]`, `int[]` | per-op slices: filter memories, voice trigger times (double), counters and ring indices (int) |
| Diagnostics | `int[]` | per-op activity (for example active voices) and counters (for example voice steals) |

All stores are allocated in the constructor. `Evaluate` never allocates.

### 7.2 Evaluate

```mermaid
flowchart TD
    A["Evaluate(header)"] --> B{"first evaluation<br/>or pending Reset?"}
    B -->|yes| C["override the discontinuity<br/>(header, pending or Initial)"]
    B -->|no| D
    C --> D["step = ControlTimeStep.From(header)"]
    D --> E{step.Reset?}
    E -->|yes| F["clear state, activity;<br/>LastResetReason = reason"]
    E -->|no| G
    F --> G["clear non-input event ports"]
    G --> H["for each op in topological order:<br/>Execute(op, step)"]
    H --> I[EvaluationCount++]
```

Input event ports are filled by the caller (the target) before `Evaluate`
and cleared by `ClearInputEvents`. All other event ports are cleared at the
start of every evaluation, so events last exactly one evaluation.

### 7.3 Events

An event is `(timeOffset, payload)`. `timeOffset` is in seconds, relative to
the frame time and ≤ 0 (earlier within the frame). Event-producing ops
compute offsets where the time is known. For example, `Clock` ticks on
absolute multiples of its interval, `Delay Events` keeps sub-frame timing,
and XAS peaks carry their exact start. `Threshold Crossing`, `Peak Pick` and
`Change` stamp events at the frame time (offset 0).
Consumers use the offsets, for example `Envelope` sets
`trigger = now + offset`. Results are therefore frame-rate independent,
which a test checks at 30 fps and 120 fps.

```mermaid
flowchart TD
    A["AddEvent(port, offset, payload)"] --> B{port full?}
    B -->|no| C["insert sorted by offset (stable)"]
    B -->|yes| D{"offset earlier than<br/>the latest stored?"}
    D -->|yes| E["drop the latest, insert sorted;<br/>dropped++"]
    D -->|no| F["reject; dropped++"]
```

The earliest events are kept on overflow so behaviour stays causal. Drops
are counted per port (`GetDroppedEvents`, `TotalDroppedEvents`) and shown
in the target Inspector.

### 7.4 Operation catalogue

`ControlOpcode` groups (numeric ranges leave room for growth):

| Range | Group | Opcodes |
| --- | --- | --- |
| 1-22 | Generic (any type, arithmetic where noted) | Constant, Add, Subtract, Multiply, Divide, Scale, Min, Max, Clamp, Remap, Lerp, Select, Smooth, AttackRelease, Slew, Delay, SampleAndHold, Change, SwitchN, SelectN, Split, Compose |
| 40-46 | Float | Smoothstep, Invert, Abs, Pow, Sin, Cos, Threshold |
| 60-69 | Vector | Normalize, Length, Dot, Cross, Polar, Cylindrical, Spherical, DirectionWithLength, Oscillator, Brownian |
| 80-87 | Quaternion | FromEuler, ToEuler, AxisAngle, LookRotation, RotationMultiply, Inverse, Slerp, Rotate |
| 90-95 | Colour | FromHsv, ToHsv, Gradient, Palette, Tint, MultiplyScalar |
| 100-109 | Continuous ↔ event | ThresholdCrossing, PeakPick, Clock, Envelope, Decay, Counter, Toggle, Gate, Rate, Hold |
| 120-126 | Event → event | Merge, Filter, EveryNth, Probability, DelayEvents, MapPayload, Dispatch |

Variable port counts (`SwitchN`, `SelectN`, `Merge`, `Dispatch`) take a
`Count` from 1 to 16 (`ControlOpSignatures.HasCount`). Port names come from
the signature, for example `Out 0`..`Out N-1`.

Notable semantics:

| Op | Behaviour |
| --- | --- |
| `Smooth` | one-pole; `alpha = 1 - exp(-dt / time)`; snaps to the input on reset |
| `Delay` | time-stamped ring buffer sized `delay × maximumRate`; interpolates at `t - delay`; resets on a discontinuity |
| `SwitchN` | routes to the indexed output; others hold (or use the default, per `Rest`); a reset seeds all held outputs with the input |
| `Envelope` | N voices with double-precision trigger times; ADSR or a sampled custom curve; `Max` or `Add` overlap; scale by payload; steals the oldest voice when full (counted) |
| `Clock` | ticks at `offset + k × interval`; the payload is `k`; emits `k` on reset only if exactly on a tick |
| `Dispatch` | round-robin, seeded random, or by payload, to N event outputs |
| `Probability` | `Random01(seed, counter)`: deterministic per seed |

## 8. Time and discontinuities

### 8.1 Frame header and time step

```mermaid
classDiagram
    class ControlFrameHeader {
        <<readonly struct>>
        double Time
        double DeltaTime
        ControlPlaybackDirection Direction
        ControlDiscontinuity Discontinuity
        +Forward(time, dt)$ ControlFrameHeader
    }
    class ControlTimeStep {
        <<readonly struct>>
        double Time
        float Integrate
        bool Reset
        ControlDiscontinuity Reason
        +Advancing bool
        +From(in header)$ ControlTimeStep
    }
    class ControlPlaybackTracker {
        <<struct>>
        +Advance(time, frameDeltaTime) ControlFrameHeader
        +Invalidate(reason)
        +Clear()
    }
    ControlPlaybackTracker ..> ControlFrameHeader : produces
    ControlFrameHeader ..> ControlTimeStep : From
```

Operations read only `ControlTimeStep`:

| Frame | `Integrate` | `Reset` |
| --- | --- | --- |
| Forward, continuous | `DeltaTime` | no |
| Stationary (pause, redraw) | 0 | no |
| Reverse, continuous | 0 | no |
| Any discontinuity | 0 | yes |

`ControlDiscontinuity` values: `Initial`, `Seek`, `DirectionChange`,
`Rebuild`, `ClockChange`, `GraphChange`, `Reset`. A change in the set of
active Timeline clips is deliberately **not** a discontinuity; clip weights
blend it.

### 8.2 Playback tracker

Every source that measures time (Timeline mixers, the game clock) owns a
`ControlPlaybackTracker`:

```mermaid
stateDiagram-v2
    [*] --> NoHistory
    NoHistory --> Tracking : Advance → Initial
    Tracking --> Tracking : |Δt| ≤ max(4·dt, 0.05 s), same moving direction → None
    Tracking --> Tracking : |Δt| > tolerance → Seek
    Tracking --> Tracking : moving direction flips → DirectionChange
    Tracking --> Tracking : Δt = 0 → None (Stationary)
    Tracking --> Tracking : Invalidate(reason) → reason on next Advance
    Tracking --> NoHistory : Clear()
```

The tracker remembers the last *moving* direction, so reverse → pause →
forward is still reported as a direction change.

## 9. Sources and aggregation

### 9.1 Source model

```mermaid
classDiagram
    direction LR
    class IControlSource {
        <<interface>>
        +Schema ReadOnlySpan~ControlInputDescriptor~
    }
    class IControlFrameContributor {
        <<interface>>
        +Contribute(binding)
    }
    class ControlInputDescriptor {
        <<readonly struct>>
        string Name
        ControlSignalId Id
        ControlSignalKind Kind
        int ValueType
    }
    class ControlInputHandle {
        <<readonly struct>>
        schema entry index
        +IsValid bool
    }
    class XasTrackMixerBehaviour
    class ControlCurveMixerBehaviour
    class ControlInputs { <<MonoBehaviour>> }

    IControlFrameContributor --|> IControlSource
    XasTrackMixerBehaviour ..|> IControlSource : push (Timeline)
    ControlCurveMixerBehaviour ..|> IControlSource : push (Timeline)
    ControlInputs ..|> IControlFrameContributor : pull
    IControlSource ..> ControlInputDescriptor
```

- **Push sources** (Timeline mixers) write during `ProcessFrame` and call
  `binding.Submit(header)`. That hands the target a Timeline frame header
  and requests an evaluation.
- **Pull sources** (`IControlFrameContributor`, for example `ControlInputs`)
  are asked to `Contribute` at the start of every evaluation.
- Code can also hold a binding directly: `target.Bind(source)`, then
  `SetContinuous` and `AddEvent`.

### 9.2 Binding

`ControlSourceBinding` holds one source's contribution:

- **Handles are schema indices.** They stay valid when the target's graph
  changes. `Remap` recomputes `schema entry → graph input` (or −1) after
  every graph change, and reports type mismatches in `target.Problems`.
- **Continuous values** are stored with a weight and *held* until the source
  calls `BeginFrame()`. This lets a push source write only on its own
  frames.
- **Events** are queued (capacity 64 per binding) and consumed by the next
  evaluation.
- `Dispose()` unbinds; `RefreshSchema()` handles schema changes.

### 9.3 Aggregation

For each graph input, the target folds the contributions of all bindings in
binding order:

| `ControlCombine` | Continuous | Event |
| --- | --- | --- |
| `Blend` | Σ value·w / Σ w, using the type's blend rule (nlerp for Quaternion) | union |
| `Max` | component-wise max of values (weights ignored) | union |
| `Sum` | Σ value·w | union |
| `Last` | last contributor in binding order | union |

An input with no contribution this evaluation is **unavailable**. Its
registers receive the type default and `IsInputAvailable` returns false.
Normalisation in `Blend` means a lone clip at weight 0.3 is not attenuated;
clip gain (XAS) is the attenuation control.

## 10. Target and routing

### 10.1 Rebuild and route resolution

```mermaid
sequenceDiagram
    participant U as SetGraph / SetRoutes / OnValidate
    participant T as ControlSignalTarget
    participant B as ControlSourceBinding
    participant R as ControlValueTypes registry
    participant S as Slot component

    U->>T: Rebuild()
    T->>T: new ControlGraphExecutor(graph), Reset(Rebuild)
    T->>T: allocate accumulators per input
    loop every binding
        T->>B: Remap(graph, problems)
    end
    loop every enabled route
        T->>T: graph.TryGetOutputIndex(route.Output)
        T->>S: TryGetControlSlot(slotId, out handle, out info)
        Note over T,S: on route.Target, or any MonoBehaviour<br/>on its GameObject
        T->>T: check kind and value type match
        T->>R: CreateRouteWriter(type, slot, handle, location, kind)
        R-->>T: ContinuousRouteWriter~T~ or EventRouteWriter~T~
    end
    T->>T: log problems as warnings
```

Every resolution failure (missing output, missing slot, type mismatch,
missing writer interface) is added to `Problems` and skipped. A bad route
never stops the others.

### 10.2 Slots

```mermaid
classDiagram
    direction LR
    class IControlSlotTarget {
        <<interface>>
        +TryGetControlSlot(ControlSignalId, out int handle, out ControlSlotInfo) bool
    }
    class IControlSlotWriter~T~ {
        <<interface>>
        +Write(int handle, in T value)
    }
    class IControlEventSlotWriter~T~ {
        <<interface>>
        +WriteEvent(int handle, float timeOffset, in T payload)
    }
    class ControlSlotDefinition {
        <<struct>>
        string Name
        ControlSignalId Id
        ControlSlotInfo Info
        +TryFind(defs, id, out handle, out info)$ bool
    }
    class TransformControlSlot
    class TransformHeightControlSlot
    class UrpLitColorControlSlot
    class HybridControlConsumer
    class ProceduralMeshControlSlots

    TransformControlSlot ..|> IControlSlotTarget
    TransformControlSlot ..|> IControlSlotWriter~T~ : float, Vector3, Quaternion
    TransformHeightControlSlot ..|> IControlSlotWriter~T~ : float
    UrpLitColorControlSlot ..|> IControlSlotWriter~T~ : Color
    HybridControlConsumer ..|> IControlSlotWriter~T~ : Vector2, Vector3
    ProceduralMeshControlSlots ..|> IControlSlotWriter~T~ : float
    ProceduralMeshControlSlots ..|> IControlEventSlotWriter~T~ : float
```

Writers receive a handle (an index into the slot's own table), never a
string. One component may implement several `IControlSlotWriter<T>`; the
registry picks the interface that matches the output type.

### 10.3 Clocks and evaluation scheduling

| `ControlClock` | Frame time |
| --- | --- |
| `Auto` (default) | Timeline once any Timeline source has submitted, otherwise Game |
| `Timeline` | the latest submitted Timeline header; stationary if none this frame |
| `Game` | `Time.timeAsDouble` / `Time.deltaTime` through a playback tracker |
| `Unscaled` | `Time.unscaledTimeAsDouble` |

A change of effective clock raises `ClockChange`. The target is
`[ExecuteAlways]` with `[DefaultExecutionOrder(1000)]` and evaluates in
`LateUpdate`, after Timeline and gameplay scripts:

- **Play Mode:** at most once per frame.
- **Edit Mode:** only when requested (Timeline submission, Inspector edit,
  `RequestEvaluation`) or when a pull source is bound. Requests call
  `EditorApplication.QueuePlayerLoopUpdate`, so scrubbing updates the scene
  immediately.

`Evaluate(in header)` bypasses the clock, for tests and custom drivers.

## 11. Timeline integration

```mermaid
classDiagram
    direction LR
    class ControlCurveTrack {
        <<TrackAsset>>
        binding: ControlSignalTarget
        +CreateTrackMixer() ControlCurveMixerBehaviour
        +CollectChannels(schema, problems)
    }
    class ControlCurveClip {
        <<PlayableAsset, ITimelineClipAsset>>
        ControlCurveBehaviour template
        List~ControlCurveChannel~ channels
        +AddChannel(name, type, rest) ControlCurveChannel
        +RemoveChannel(name) bool
        +RenameChannel(old, new)
        +ChangeChannelType(name, type, rest) ControlCurveChannel
        +MoveChannel(from, to)
        +FindChannel(name) ControlCurveChannel
        +FreeSlotCount int
        +Validate() string
        +SlotProperty(slot)$ string
    }
    class ControlCurveChannel {
        string name
        ControlValueTypeOption type
        int slot
        bool enabled
        +Width int
    }
    class ControlCurveBehaviour {
        <<PlayableBehaviour>>
        float slot00 .. slot63
        +Get(slot) float
    }
    class ControlCurveMixerBehaviour {
        <<IControlSource>>
        schema = union of channel names
        +ProcessFrame()
    }
    ControlCurveTrack *-- ControlCurveClip
    ControlCurveClip *-- ControlCurveChannel
    ControlCurveClip --> ControlCurveBehaviour : template
    ControlCurveTrack ..> ControlCurveMixerBehaviour : creates
```

**Why fixed slots.** Timeline animates clip curves through serialized
fields of the clip's template behaviour. `ControlCurveBehaviour` exposes 64
float fields (`slot00`..`slot63`), and a channel is a named, typed view onto
a contiguous slot range. The curve binding is
`EditorCurveBinding.FloatCurve("", typeof(ControlCurveClip), "slotNN")`; the
binding type must be a runtime type. Quaternion channels use three slots of
Euler degrees, which the mixer converts to a quaternion. This lets users
author with ordinary Timeline curves while channel names stay free-form and
renameable. Spike S1 validated it, and `Sonosthesia.Signals.Timeline.Tests.Spikes`
covers it.

**Mixer.** On creation the mixer builds the schema as the union of channel
names across clips; type conflicts become problems. Each frame:
`BeginFrame()`; for each clip with weight > 0, `SetContinuous` each enabled
channel with the clip weight; then `Submit(header)`. Overlapping clips
therefore blend through the target's `Blend` aggregation. Muting the track
stops all writes, so its inputs become unavailable.

**Editor authoring.** `ControlCurveClipUtility` (editor) holds every
channel operation the Inspectors use. Clip operations are `AddChannel`,
`DuplicateChannel`, `RemoveChannel`, `RenameChannel`, `ChangeChannelType`,
`MoveChannel`, `SetEnabled` and `SetRestValue`. Track operations are
`AddChannelToAllClips`, `RenameChannelEverywhere`, `RemoveChannelEverywhere`
and `AddChannelsFromInputs`. Each operation:

1. records undo on the clip asset and on `TimelineClip.curves`, creating
   the curves clip first, and collapses multi-clip changes into one undo
   group;
2. allocates or frees slots itself; slots are never chosen by hand, and
   freed slots are reset to 0;
3. creates a flat one-key curve per component at the rest value when a
   channel is added, and deletes the slot curves when it is removed;
4. calls `TimelineEditor.Refresh(ContentsAddedOrRemoved | ContentsModified)`.
   The mixer builds its schema when the graph is created, so the rebuild is
   what lets a new channel reach the target (Phase 6 spike S4).

`ControlCurveClipInspector` and `ControlCurveTrackInspector` (UI Toolkit)
are thin views over these operations. They suggest names from the bound
graph's inputs, found through
`TimelineEditor.inspectedDirector.GetGenericBinding(track)`, and report name,
type and track conflicts. The clip Inspector edits each component's curve
directly, because Timeline's Curves view cannot show channel names (§17).
`ControlCurveClipEditor` (a `ClipEditor`) puts the channel-to-slot mapping
in the clip tooltip.

## 12. XAS integration

```mermaid
classDiagram
    direction LR
    class XasTrack {
        <<TrackAsset>>
        binding: ControlSignalTarget
    }
    class XasPlayableAsset {
        XasAnalysisAsset source
        double sourceTrimSeconds
        double playbackSpeed
        float gain
        bool includeEvents
    }
    class XasAnalysisAsset {
        streaming-assets relative path
        display name
        duration
        XasPreviewMode previewMode
        XasPeakChannelMask previewPeakChannels
        float previewMinimumPeakStrength
        XasAnalysisSummary summary
        +ResolvePath() string
    }
    class XasTrackMixerBehaviour {
        <<IControlSource>>
        Dictionary~asset, XasReader~ readers
        17-entry schema
    }
    class XasReader { <<com.sonosthesia.xas>> }
    XasTrack *-- XasPlayableAsset
    XasPlayableAsset --> XasAnalysisAsset
    XasTrack ..> XasTrackMixerBehaviour : creates
    XasTrackMixerBehaviour --> XasReader : one per asset
```

Schema (`XasControlSignals`):

| Name | Kind |
| --- | --- |
| `xas.rms`, `xas.lows`, `xas.mids`, `xas.highs`, `xas.centroid` | continuous float |
| `xas.peak.<c>` | event float, payload = strength × gain |
| `xas.peak.<c>.magnitude` | event float, payload = magnitude |
| `xas.peak.<c>.active` | continuous float, max strength of the peaks active now |

with `<c>` ∈ `main`, `lows`, `mids`, `highs`.

**Event detection** per clip and frame:

```mermaid
flowchart TD
    A[frame header] --> B{discontinuous?}
    B -->|yes| C["window [t, t] inclusive<br/>(clip start, t = 0, loop, seek)"]
    B -->|no| D{forward?}
    D -->|no| E[no starts detected]
    D -->|yes| F{"clip had a<br/>previous frame?"}
    F -->|yes| G["window (previous, t]"]
    F -->|no| H["window [t - dt, t] inclusive,<br/>clamped to clip start"]
    C --> I["emit started peaks with<br/>offset = clamp(start - t, -dt, 0) / speed"]
    G --> I
    H --> I
```

Each started peak carries only its own payload. Errors opening a reader are
logged once per asset.

**Editor summary and preview.** The runtime never opens the file to
describe it. The editor does it in three layers:

| Layer | Type | Lifetime |
| --- | --- | --- |
| Scan | `XasAnalysisScanner.Scan(asset)` reads every frame and peak once and fills `XasAnalysisSummary`: file details, min/mean/max per stream, and per-channel peak statistics. It also sets `durationSeconds` | runs on create, on path change, on *Rescan*, and when an inspected asset is stale (`IsStale` compares file size and last-write time) |
| Cache | `XasPreviewCache` holds an `XasPreviewData` per file: a min/max pyramid (`XasMinMaxPyramid`) per stream and sorted peak arrays | static and editor only, keyed by path, size and mtime, capped at 32 MB (LRU), cleared by domain reload; built only when the mode is not `Off` |
| Draw | `XasPreviewRenderer` computes one envelope column per pixel from a single pyramid level, and the strongest peak per column, then draws GL quads | Repaint only; shared by the Inspector strip and `XasPlayableAssetEditor.DrawBackground` |

The clip maps local time to source time as `trim + t × speed`, as the
mixer does. Values are normalised to the file's min..max, not scaled by
gain. The summary is serialized on the asset, so builds and the clip
tooltip use it without the file.

## 13. Frame lifecycle end to end

```mermaid
sequenceDiagram
    autonumber
    participant D as PlayableDirector
    participant XM as XasTrackMixer
    participant CM as ControlCurveMixer
    participant CI as ControlInputs
    participant T as ControlSignalTarget
    participant E as ControlGraphExecutor
    participant W as Route writers
    participant S as Slots

    D->>XM: ProcessFrame
    XM->>XM: tracker.Advance → header
    XM->>T: binding.BeginFrame, SetContinuous, AddEvent
    XM->>T: binding.Submit(header) → ReceiveTimelineFrame
    D->>CM: ProcessFrame
    CM->>T: BeginFrame, SetContinuous (clip weights), Submit(header)
    Note over T: LateUpdate (order 1000)
    T->>T: NextHeader() from clock
    T->>CI: Contribute(binding)
    T->>T: AggregateInputs (combine, defaults, availability)
    T->>E: InputRegisters / AddInputEvent
    T->>E: Evaluate(header)
    E->>E: ControlTimeStep.From, reset?, run ops
    loop each route writer
        T->>W: Write(executor)
        W->>S: Write(handle, value) / WriteEvent(handle, offset, payload)
    end
```

## 14. Performance and allocation rules

- **Allocation is confined to setup.** Only constructors, `Rebuild`, `Bind`
  and `RefreshSchema` allocate. `Evaluate`, aggregation, `SetContinuous`,
  `AddEvent` and route writes must not allocate.
  `ControlSourceTests.SteadyStateEvaluation_DoesNotAllocate` asserts zero
  bytes over 300 frames through the full target path.
- **No strings at runtime.** Names are hashed once to `ControlSignalId`, and
  handles are indices.
- **Typed spans.** Use `stackalloc float[ControlValueType.MaximumWidth]` for
  scratch, and generic codecs instead of boxing.
- **Bounded work.** Event capacity per port, voice counts, delay history,
  `MaximumOperations`, and similar limits are compile-time budgets checked
  by the builder.
- **One reader per XAS asset per mixer.** Readers cache chunks.

## 15. Extension guide

### 15.1 Add an operation

1. Add an opcode in `ControlOpcode.cs`, in the right numeric range.
2. Add its signature in `ControlOpSignatures.TryCreate`: inputs (`In`,
   `InF`, `InEvent`), outputs, parameters with defaults and validation, and
   state counts (`StateCount`, `DoubleStateCount`, `IntStateCount`). Set
   `AcceptsTail` if it takes variable constants; add it to `HasCount` if it
   has a variable port count.
3. Implement it in `ControlGraphExecutor.Operations.cs`. Read time only
   through `_step` and the `dt` passed from `Integrate`; handle `reset`;
   write events with `AddEvent(port, offset, payload)`; do not allocate.
4. Add an editor node in `ControlTypedNodes.cs` with
   `[Serializable, Node("Signals/<Group>", null, "<Title>"), UseWithGraph(typeof(ControlSignalGraph))]`
   and the opcode. Override `ParameterOptionType` for enum or int
   parameters.
5. Add executor tests in `Tests/EditMode`, including a frame-rate test if
   it is time-dependent.

### 15.2 Add a value type

```csharp
ControlValueTypes.Register<MyStruct>(
    id: 32, name: "MyStruct", width: 6, blend: ControlBlendRule.WeightedMean,
    defaultValue: new float[6], arithmetic: true,
    write: (in MyStruct v, Span<float> d) => { /* pack */ },
    read: s => new MyStruct(/* unpack */));
```

Register before graphs are imported or targets rebuilt (for example from
`[InitializeOnLoadMethod]` and `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`).
Generic ops (Add, Lerp, Smooth, Select, SampleAndHold, Hold, Merge, ...)
then work for it. Slots implement `IControlSlotWriter<MyStruct>`. Graph
Toolkit ports need a node type that exposes it; `ControlPortTypes` maps
ids to port types.

### 15.3 Add a source

Implement `IControlSource` with a stable `Schema`, then:

```csharp
_binding = target.Bind(this);
var handle = _binding.GetHandle("my.signal");   // once
// each frame:
_binding.BeginFrame();
_binding.SetContinuous(handle, value, weight);
_binding.AddEvent(eventHandle, timeOffset, payload);
_binding.Submit(header);   // push sources driven by their own clock
```

Pull sources implement `IControlFrameContributor` instead and write in
`Contribute`. Call `RefreshSchema()` when the schema changes and `Dispose()`
when done. Measure time with a `ControlPlaybackTracker`.

### 15.4 Add a slot component

```csharp
public sealed class MySlots : MonoBehaviour, IControlSlotTarget,
    IControlSlotWriter<float>, IControlEventSlotWriter<float>
{
    static readonly ControlSlotDefinition[] Slots =
    {
        new("my.level", ControlSlotInfo.Continuous<float>()),
        new("my.hit", ControlSlotInfo.Event<float>()),
    };
    public bool TryGetControlSlot(ControlSignalId id, out int handle, out ControlSlotInfo info) =>
        ControlSlotDefinition.TryFind(Slots, id, out handle, out info);
    public void Write(int handle, in float value) { /* handle 0 */ }
    public void WriteEvent(int handle, float timeOffset, in float payload) { /* handle 1 */ }
}
```

### 15.5 Build a graph from code

Graphs generated by builders, fixtures and tools must be readable when
opened in the Graph Toolkit window:

1. **No overlapping nodes.** Node rectangles, grown by a 40 px margin, do
   not intersect.
2. **No wires behind nodes.** A wire does not cross the rectangle of any
   node other than its endpoints.
3. **Left-to-right flow.** Every wire goes to a later column. Input,
   preset and constant nodes are in the first column, Output nodes in the
   last.
4. **One band per chain.** Nodes feeding one output form a horizontal
   band; bands are at least 80 px apart.
5. **Stable layout.** Building twice gives identical positions.
6. **No hand-placed coordinates.** Call `ControlGraphLayout.Apply(graph)`
   after adding and connecting nodes. `ControlSignalsDemoUtility.Compile`
   does this for the demo builders.

`ControlGraphLayout` (`Sonosthesia.Signals.Editor`) estimates node sizes
from port and option counts. Graph Toolkit does not expose rendered sizes,
so the constants were measured from its node view (Phase 6 spike L1).
Columns are assigned by longest path: Input nodes in the first column,
other sources beside their first consumer, and Output nodes in the last
column. Bands come from connected components, and rows are ordered by the
mean position of their predecessors. Nodes are then pushed down until no
wire, modelled as Graph Toolkit's horizontal cubic Bézier, passes behind
them.

`ControlGraphLayout.Check(graph)` returns the rule 1-3 violations as text.
`ControlGraphLayoutTests` asserts it is empty for every generated graph,
and that a deliberately overlapping fixture fails and then passes after
`Apply`. Re-measure the constants after a Graph Toolkit upgrade.

## 16. Testing

| Assembly | Location | Covers |
| --- | --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | `com.sonosthesia.signals/Tests/EditMode` | ops, events and overflow, envelope frame-rate independence, clock, dispatch, time-step table, tracker, builder errors, aggregation, handles across graph changes, zero allocation |
| `Sonosthesia.Signals.Tests.Spikes` | `.../Tests/Spikes` | Graph Toolkit typed ports and variable counts (S3) |
| `Sonosthesia.Signals.Timeline.Tests.*` | `com.sonosthesia.signals.timeline/Tests` | fixed-slot curves reach the mixer (S1), slots, channel operations with undo and refresh |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | `com.sonosthesia.signals.xas/Tests` | Phase 4 XAS fixture contents, summary scan, staleness, preview pyramid and column mapping |
| `Sonosthesia.ControlSignals.SceneTests` | `Assets/Tests/EditMode` | opens each generated demo scene and plays its Timeline frame by frame against independent references; graph layout rules |

Shared helpers: `ControlTestGraphs` (build, dispose, frame headers, ADSR
parameters) and `ControlSignalsSceneDriver` (additive scene, director
stepping at 1/60 s, output readers).

The scene tests depend on the generated scenes. Regenerate them with
*Sonosthesia/Control Signals/Phase N/…* after changing builders, nodes or
slots; missing scenes are reported as ignored.

## 17. Known limitations

- **Slot names in the Curves view.** Timeline's Curves view lists clip
  parameters from the template's fields, so it shows all 64 slots as
  `Slot 00`…`Slot 63`. It has no display-name hook for clip parameters,
  and it hides curves on properties that don't exist (Phase 6 spike S2
  failed). Channel names appear in the clip Inspector, which also edits
  each curve, and in the tooltip.
- **XAS preview budget.** With dense peaks (thousands visible), a clip
  preview costs about 0.26 ms in a Debug-optimised Editor, above the
  0.2 ms target. Use mode `Off` or `Rms` for such files.
- **`Max` ignores weights.** Under `Max`, a fading clip can dominate. `Sum`
  multiplies by weight, and `Blend` normalises.
- **No warm-up.** Stateful history (Delay, filters) restarts on seeks;
  there is no pre-roll yet.
- **XAS durations unused.** XAS events with durations expose activity
  through `.active`, but `Envelope` does not yet use the event duration.
- **No custom-type ports.** Custom value types have no built-in Graph
  Toolkit port types.
- **Frame-quantised detection.** `Threshold Crossing`, `Peak Pick` and
  `Change` stamp events at the frame time; they do not interpolate the
  crossing within the frame.
- **Performance budgets (Phase 5 M7)** are not yet measured.
