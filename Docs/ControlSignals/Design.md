# Control Signals - Design

Developer reference for the Control Signals packages as they are now
(through Phase 10). It describes the architecture, the runtime data
model, the frame lifecycle, how to extend the system, and why it is
built this way (§18). For the purpose and direction of the section, see
the [Overview](Overview.md); for usage, the [Manual](Manual.md); for
the scenes that show it working, [Demos](Demos.md); for what is planned,
the [Backlog](Backlog.md). The plans and logs of finished phases are in
[Done](Done/): they are the source of the decisions in §18, not a
description of the current code.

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
18. [Decisions and their reasons](#18-decisions-and-their-reasons)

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
    SLR[Sonosthesia.Signals.Slots.Runtime] --> SR
    SLR --> TMP
    XTR[Sonosthesia.Signals.Xas.Text.Runtime] --> XSR
    XTR --> TMP[Unity.TextMeshPro]
    XSE --> XTR
    TR --> SR
    TR --> TL
    TE --> TR
    PG --> SR
```

| Assembly | Folder | Contents |
| --- | --- | --- |
| `Sonosthesia.Signals.Runtime` | `Runtime/Core` | ids, value types, frames, compiled graph, executor, sources, target, routes, generic slots (`TransformControlSlot`, `UrpLitColorControlSlot`, `HybridControlConsumer`), `ControlInputs` |
| | `Runtime/Compilation` | `ControlOpcode`, `ControlOpSignatures`, `ControlGraphBuilder` |
| `Sonosthesia.Signals.Slots.Runtime` | `Runtime/Slots` | slots that need a module or package the core does not (Phase 9): `TextValueControlSlot` (TextMesh Pro), `LightControlSlot`, `MaterialPropertyControlSlot`, and the physics slots `RigidbodyControlSlot`, `ControlForceField`, `WindZoneControlSlot`, `ParticleSystemControlSlot`, `PhysicsWorldControlSlot`, `ClothControlSlot` with `ControlPhysics` and `ControlFreshness`. `Sonosthesia.Signals.Runtime` keeps no references, so a project without them loses this assembly, not the core |
| `Sonosthesia.Signals.Editor` | `Editor/Graph` | Graph Toolkit graph, nodes, the adapter (`ControlSignalGraphCompiler`), the `.controlgraph` importer, `PulseEnvelopeShape` |
| | `Editor` | target and `ControlInputs` Inspectors |
| `Sonosthesia.Signals.Xas.Runtime` | | `XasAnalysisAsset`, `XasPlayableAsset`, `XasTrack` and its mixer, `XasControlSignals` (signal names and schema) |
| | `Runtime/V2` | XAS version 2 (§12.1): `Xas2Analysis`, `Xas2Clip`, `Xas2Track` and its mixer (with `Xas2Playhead`), `Xas2Request`, `Xas2RequestSet`, `Xas2Sampler`, `Xas2FilterText`, `Xas2TextQuery` |
| `Sonosthesia.Signals.Xas.Text.Runtime` | `Runtime/V2/Text` | text from the file on a TextMesh Pro text (§12.1): `Xas2TextBehaviour`, `Xas2LabelText`, `Xas2MetadataText`. Its own assembly so that only it depends on `Unity.TextMeshPro` |
| `Sonosthesia.Signals.Xas.Editor` | | XAS preset input nodes, analysis asset Inspector |
| | `Editor/V2` | the `.xas` importer and its catalogue Inspector, the XAS 2 nodes, clip preview, clip request report, the text components' Inspector (`Xas2TextEditors.cs`) |
| `Sonosthesia.Xas.Runtime` | `Runtime` | `XasReader` (version 1) |
| | `Runtime/V2` | the version 2 reader: `Xas2File`, `Xas2Catalogue`, streams, `Xas2Ops`. No dependency on the signals packages |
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
    C -->|Build: lower lanes, validate, order, allocate| D[ControlGraphData]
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
  tests. Its first step lowers lanes (§5.4), so the rest of `Build` and
  everything after it see only ordinary inputs, operations and outputs.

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

**Source nodes** (`ControlSourceNode`, Phase 7) are nodes with several
output ports that each compile to a graph input. The adapter asks
`TryDescribeOutput(port, out ControlSourceOutput, out error)` for every
**connected** output port and adds one input per answer, so an unused port
creates nothing and an invalid option on an unused port is not an error.
Inputs with the same name merge as usual. A source node can also add import
warnings (`CollectWarnings`) and asset dependencies. The XAS 2 nodes are
source nodes whose input names are requests (§9.4, §12.1).

**Lanes in the editor** (Phase 10). Input and Output nodes have a *Lanes*
option; the adapter calls `AddInputLanes` and `AddOutputLanes` when it or
`{i}` is present. A source node with lanes returns their keys from
`LaneKeys` and describes each lane with `TryDescribeOutput(port, lane, ...)`
(the one-lane overload stays and is the default); each connected port then
becomes one `AddInputLanes`. The lane nodes (`ControlLaneNodes.cs`, menu
*Signals > Lanes*) derive from `ControlLaneNode` and compile to one
`AddLaneNode` each; Lane Switch, Lane Select, Lane Merge and Lane Dispatch
read their parameters from the signature of the opcode they become
(invariant 1). Operation nodes are passed as before: the builder infers
their lanes. After each compile `ControlSignalGraph.ShowLanes` gives every
node the lane count of its output ports, and a port that carries more than
one shows `Name ×N` as its display name; the port's name, and so its
wires, do not change.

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
   state ≤ 2^20, envelope voices ≤ 1024 per graph, all counted on the
   lowered graph.

Lane checks (§5.4) run before these, on the graph as added.

Ops are then emitted in topological order. Registers are allocated for every
continuous output, and event ports for every event output. Unconnected
continuous inputs are lowered to **preloaded registers**: the default value
is written into `InitialRegisters` once, so there is no `Constant` op and
no per-frame cost.

### 5.4 Lanes

A wire can carry several signals of one kind and type, its **lanes**, each
with a key (Phase 10). Lanes exist only in the builder: the compiled format
(version 5), the executor and the signatures know nothing of them.

- **Lane sets.** `ControlLaneSet` (`Runtime/Compilation`) parses the text
  that names lanes: `0..23`, `0..22:2` or `kick, snare, hat`, at most 64
  keys, none twice. `TryFormat` replaces `{i}` (or `{i:00}`) with a key,
  `TryMatch` is its reverse. Empty text is "no lanes".
- **Adding.** `AddInputLanes(names, keys, ...)` makes one node whose
  output carries `names.Length` lanes. `AddOutputLanes(name, keys, ...)`
  takes a name with `{i}`; with `keys` null the wire's keys name the
  outputs. `AddOutput` with `{i}` in the name is treated as
  `AddOutputLanes(name, null, ...)`. `AddLaneNode(ControlLaneOp, ...)` adds
  Pack, Unpack, Pick, Numbers, Reduce, Switch, Select, Merge or Dispatch.
  One input lane set is keyed `0` (a deviation from the plan, for
  consistency with every other single lane).
- **Inference.** In dependency order, every output port gets a lane count
  and keys. An operation runs the largest count among its connected
  inputs; its keys are those of the first connected input, in port order,
  that has that count. A connected input with another count (not one) is
  an error on that port, worded with both counts and the port that set
  them. Outputs with `{i}` need lanes or keys of their own; an Output with
  no `{i}` fed several lanes is an error.
- **Lowering.** A node that runs N lanes becomes N copies. Copy `k` keeps
  the node's context, its label gains ` [key]`, and a parameter named
  `Seed` becomes `Seed + k`. An input with N lanes connects copy `k` to
  lane `k`; an input with one lane connects every copy to it. Inputs and
  outputs are emitted in lane order, so the compiled graph lists them that
  way, which route groups rely on (§10.1). Lane nodes become wiring, a
  `Constant` per lane (Numbers into an Output), the lane's number as a
  port default (Numbers into an operation, with no operation), a chain of
  `Add`, `Min` or `Max` (Reduce, with a `Scale` for Mean), or one N-port
  operation (`SwitchN`, `SelectN`, `Merge`, `Dispatch`, limited to 16).
- **Errors.** An error of a lowered copy is reported once per original
  node and port. `ControlGraphBuildResult` exposes `LaneCount(node, port)`
  and `LaneKeys(node, port)` of the graph as added, and `OperationCount`
  after lowering.
- **What stays true.** A graph with no lanes builds the same
  `ControlGraphData` as before, field for field, and a graph with lanes
  builds the same data as N hand-made copies, apart from labels. Both are
  asserted (`ControlLaneTests`).

Cost: N lanes cost N copies, as hand-made graphs do. A runtime loop over
adjacent registers could lower that later without changing any graph.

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
| 47-56 | Shaping and float (Phase 7) | Ease, Curve, RampTo, RampFrom, PulseShape, Fract, Floor, Modulo, Quantise, Phase |
| 60-69 | Vector | Normalize, Length, Dot, Cross, Polar, Cylindrical, Spherical, DirectionWithLength, Oscillator, Brownian |
| 80-87 | Quaternion | FromEuler, ToEuler, AxisAngle, LookRotation, RotationMultiply, Inverse, Slerp, Rotate |
| 90-95 | Colour | FromHsv, ToHsv, Gradient, Palette, Tint, MultiplyScalar |
| 100-110 | Continuous ↔ event | ThresholdCrossing, PeakPick, Clock, Envelope, Decay, Counter, Toggle, Gate, Rate, Hold, GridTrigger |
| 120-127 | Event → event | Merge, Filter, EveryNth, Probability, DelayEvents, MapPayload, Dispatch, EventGate |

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
| `Ease`, `RampTo`, `RampFrom`, `PulseShape` | stateless; the maths is `ControlEase`, which is the same as the reader's `Xas2Ops.Rise` and `Fall` (a test asserts it), so a shape made in the graph equals the same recipe baked by the pipeline. `PulseShape` takes the larger of the attack toward the next moment and the hold and decay after the previous one |
| `Curve` | reads up to 256 samples stored after its `Sample Count` parameter, between `In Min` and `In Max`; the node samples a `PulseEnvelopeShape` to 64 |
| `Phase` | `fract(position × rate + offset)`, computed in double |
| `GridTrigger` | keeps the previous position (double) as state; on a forward continuous frame fires each grid line `k × division + offset` in `(previous, position]` at offset `-dt × (1 - fraction)`, payload `k`; nothing on a reset, on a backward move, or when more than `Maximum Per Frame` lines are crossed |
| `EventGate` | copies the events of `In` to `Out` when `Gate ≥ Threshold` at the frame time; any value type |

The Phase 7 opcodes were appended, so compiled graphs from before them
stay valid and the format version did not change.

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

### 9.4 Request sources

A source whose signals are not known in advance (an XAS version 2 file
holds a different set per file, and a request such as "beats until the next
snare" has parameters) builds its schema from what the graph asks for:

```csharp
public interface IControlRequestSource : IControlSource
{
    void Resolve(in ControlRequestContext context);   // setup only; may allocate
    int EventCapacity { get; }                        // queue size for the binding
}
```

- **When.** The target calls `Resolve` when the source binds and on every
  rebuild (graph change, reimport in Edit Mode), **before** `Remap`. The
  source reads the graph's inputs from the context, claims the ones it can
  answer and rebuilds its `Schema` with entries named exactly as those
  inputs. Matching by `ControlSignalId` and handles as schema indices are
  unchanged (invariant 5).
- **Names.** A request is the input's name:
  `<namespace>:<signal>[;key=value]...`. `ControlRequestName` (core) splits
  and joins the namespace, signal and pairs; what keys mean belongs to the
  source. Nodes write names in a canonical form (fixed key order, defaults
  left out), so two nodes with the same settings share an input.
- **Problems.** `context.Report` and `ControlSignalTarget.ReportProblem`
  add to `target.Problems` (invariant 8); a problem reported twice is
  listed once.
- **Nothing else changes.** A request is an ordinary graph input: other
  sources can write to it and aggregation applies. A source that does not
  implement the interface behaves exactly as before.
- **Lanes.** A source node with lanes writes one request per lane (§5.2,
  §12.1); the source sees N ordinary requests and needs nothing new.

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

**Route groups** (Phase 10, `ControlRouteGroup` in `ControlSlots.cs`). A
target also holds `ControlRouteGroup[]` (`RouteGroups`, `SetRouteGroups`),
empty in scenes saved before. After the routes, `ResolveRoutes` turns each
enabled group into ordinary route writers:

1. **Names.** *Lanes* filled: `TryFormat` of *Output* for each key. Empty:
   every graph output that `TryMatch`es *Output*, in the graph's order,
   which is lane order (§5.4).
2. **Objects.** *Children*: the direct children of *Parent* that have the
   slot, in sibling order. *List*: the entries in order.
3. **Pairs.** Name `k` goes to object `k` through the same path a route
   takes (`TryFindSlot`, the kind and type check, `CreateRouteWriter`).

Problems are worded per group; a count mismatch still makes the pairs that
exist, and at most three failed pairs are listed, then *and N more*. Each
group leaves a summary (`RouteGroupSummaries`, shown under it in the
Inspector: *24 of 24 routes, first … last*), and
`ResolvedGroupRouteCount` counts its routes. All of it is setup work, so
the per-frame path is unchanged (invariants 2 and 5). Reordering children
does not rebuild a target in Edit Mode; the Inspector's *Rebuild and Reset*
does.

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

Phase 9 added slot components in their own assembly,
`Sonosthesia.Signals.Slots.Runtime` (`com.sonosthesia.signals/Runtime/Slots`,
§2), so that only it depends on TextMesh Pro and the physics, particle,
wind and cloth modules: `TextValueControlSlot` (float, Color),
`LightControlSlot` (float, Color), `MaterialPropertyControlSlot` (float,
Color, Vector3 through a property block), `RigidbodyControlSlot` and
`ControlForceField` (float, Vector3, and float and Vector3 events),
`WindZoneControlSlot`, `ParticleSystemControlSlot` (with a float event for
bursts), `PhysicsWorldControlSlot` and `ClothControlSlot`. They follow the
rules of §15.4. The physics ones store what the target writes and act in
`FixedUpdate`. A shared check, `ControlFreshness`, stops a continuous
force that was not written in the current or the previous frame. Every
physics slot does nothing in Edit Mode; `ControlPhysics.RunInEditMode`
lets tests with `Physics.Simulate` turn them on.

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

### 12.1 XAS version 2

XAS version 2 (specification: `schemas/xas2.md` in
`sonosthesia-audio-pipeline`) is a container of named streams that differ
per file: continuous components, point events and segments, with baked
responses and metadata. Nothing about a file's content is fixed in code.
The version 1 classes above are untouched and know nothing of version 2.

```mermaid
flowchart LR
    F[.xas file] -->|Xas2Importer| A[Xas2Analysis<br/>bytes, summary, preview data]
    C[Xas2Clip] --> A
    T[Xas2Track] -->|creates| M[Xas2TrackMixerBehaviour<br/>IControlRequestSource]
    G["graph inputs<br/>xas:drums.hits;label=kick;op=until"] -->|Resolve| R[Xas2RequestSet]
    M --> R
    R -->|Bind per clip| S["Xas2Sampler[]"]
    A -->|File| X[Xas2File]
    S --> X
```

**Reader** (`Sonosthesia.Xas.Runtime`, `Runtime/V2`; plain C#, no signals
dependency):

| Type | Role |
| --- | --- |
| `Xas2File` | opens a byte array: header, descriptor and index, each validated, every structural problem an `InvalidDataException` that says what is wrong. A stream is decoded whole the first time one of its signals is asked for, and kept (`DecodedBytes`, `DecodedStreams`). `Probe` tells version 1, version 2 and other files apart |
| `Xas2Catalogue` | what the descriptor declares: components, event streams, analysers, metadata, and for a subset what it was taken from (`Subset`). Parsed by the bundled `Xas2JsonValue`, which keeps free-form parts (`metadata`, `recipe`) intact |
| `Xas2Component` | one continuous signal: `Sample`, `Normalise`, and for position signals `SamplePosition` and `TimeOf` |
| `Xas2Events`, `Xas2EventView` | the records of a stream, and the records a filter (channels, labels, attribute minimums) keeps. One view per distinct filter, shared |
| `Xas2Ops` | the operations of specification §6 as functions of a time: `Span` and `Seconds` (musical durations), `Distance`, `SegmentAt`, `Progress`, `SincePrevious`, `UntilNext`, `Rate`, and the curves `Rise` and `Fall` |
| `Xas2Window`, `Xas2Envelope` | a window and an envelope prepared once (musical durations measured per record) and evaluated without allocation |
| `Xas2Glide` | the value of each record held to the next start, with a glide into each one over a window before, around or after the boundary (Phase 9). Windows are computed once and clamped so that no two overlap, which keeps the result a function of the time; `Mix` goes the short way round a wrapped value. Not in the pipeline's specification: the values come from the caller, so label maps and attribute kinds stay in the sampler |
| `Xas2Duration` | seconds or a musical length (`40 ms`, `1/2 beat`, `4 bars`) |

The reader is checked against the reference reader (`XasFile` in the
pipeline): the pipeline's `conformance` command writes a synthetic fixture
and an expected-values file, and the tests compare sampling, events,
proximity, windows and durations with them. Every `baked.*` stream of the
fixture is recomputed from its recipe and compared with the stored stream.

**Lanes** (Phase 10). Every XAS 2 node has a *Lanes* option. With a lane
set, the node replaces `{i}` in each of its text options by each key before
it builds the request, and every connected port carries one lane per key:
a node with N lanes writes N ordinary request names, so `Xas2Request`, the
sampler and the mixer are unchanged. A lane set with no `{i}` in any text
option, or `{i}` with no lane set, is a node error. `CollectWarnings`
checks every lane against the reference file and names the key. XAS
Elements has *Outputs* Ports or Lanes: as lanes it has one port, `Out`,
with up to 64 elements keyed `0` .. `Count−1`.

**Subsets** (Phase 8). A subset is an ordinary version 2 file with some
signals of a full analysis (specification section 9). The reader needs
nothing new: streams are found by id through `StreamSlots`, so gaps in ids
are fine, and frames decode by the descriptor, so a stream that lost
components reads at its new `frameSize`. `Xas2Catalogue.Subset`
(`Xas2SubsetInfo`) holds the descriptor's `subset` object, null for a full
analysis; `Xas2Analysis` copies it into its summary (`IsSubset`,
`SubsetOf`, `SubsetSummary`). When the file is a subset, `Xas2Sampler`
words an absent signal or position signal as *not in this subset*, which
reaches the clip Inspector and `target.Problems` unchanged.

Unity writes selections, not subsets: one writer, the pipeline's
`subset.py`, held to its fixture. `Xas2Request.CollectSignals` names what a
request needs (its signal, and `Xas2Catalogue.PositionName` of every
musical unit in its parameters; metadata adds nothing).
`Xas2SelectionWriter` (Editor) gathers those over the XAS 2 tracks of
chosen Timelines, through the targets bound by the directors of the loaded
scenes, and writes `{"format": "sonosthesia-xas-selection", "version": 1,
"keep": [...], "note": ...}` with names in ordinal order and
`musicalTime` left to its default. `Tests/EditMode/Fixtures/export` is a
copy of the pipeline's `fixtures/export`; `Xas2SubsetTests` checks the
container, the catalogue, identical values for every kept signal, failures
for dropped ones, and recomputes a baked response only when its recipe's
sources are in the file.

**Requests** (`Xas2Request`). One class holds every request a graph can
make, independent of any file. `ToName` writes the canonical name and
`TryParse` reads any key order. The `op` key selects the operation (absent
for a plain value): `window`, `trigger`, `since`, `until`, `previous`,
`next`, `count`, `active`, `progress`, `elapsed`, `remaining`, `current`,
`index`, `envelope`, `approach`, `rate`, `metadata`, `glide`. Other keys
are the operation's parameters (`label`, `channel`, `min.<attribute>`,
`unit`, `attr`, `lead`, `attack`, `decay`, `width`, ...). Nodes are the
only writers of names; all parsing happens in `Resolve`.

Phase 9 added three requests that exist in Unity only (the pipeline's
reader does not know them): `op=glide` (`Xas2Glide`, keys `length`,
`curve`, `place`, `wrap`, `part`); `span=<n>` on a plain value, the mean of
`n` consecutive elements from `element` (Float, not with `mode=circle`),
which the *XAS Elements* node writes; and the label map, `map.<label>=<n>`
and `mapelse=<n>` (default −1) on every operation that reads
`attr=@label` (trigger, previous, next, current, active, glide). The
sampler turns a map into a `float[]` indexed by label at bind; labels in
the map that the file lacks are ignored. The filter text of the nodes
(`List`, `TryMinimums`, `TryLabelMap`) is parsed by the runtime class
`Xas2FilterText`, so components outside the graph read the same syntax.

**Source** (`Xas2TrackMixerBehaviour`):

- `Resolve` parses the inputs in the track's namespace into an
  `Xas2RequestSet` and builds the schema. It bumps a version.
- On the first frame after a `Resolve`, the file of every clip of the
  track is matched once, playing or not: `Xas2RequestSet.Bind(file, range)`
  creates one `Xas2Sampler` per request (signal, labels and attributes
  found, streams decoded, views built, trigger times tabulated). A request
  the file cannot answer has no sampler: its input is unavailable while
  that clip plays, and the reason goes to `target.Problems` and to the
  clip's `Problems` for the clip Inspector. This step allocates and costs
  milliseconds per file (it decodes the streams asked for), which is why
  it runs when the graph is built and not when a clip starts playing.
- `ProcessFrame` advances a `ControlPlaybackTracker`, then for each clip
  with weight evaluates each sampler at the clip's source time
  (`Playable.GetTime()` of the clip, which has Timeline's clip-in and speed
  applied) and writes it with the clip's weight. No allocation.
- **Triggers** use the version 1 detection table above, on a sorted table
  of fire times (`start − lead`, or the end for `edge=end`). Offsets are
  exact. The binding's event queue is sized from the number of event
  requests (`EventCapacity`: 16 per request, 64 to 1024).
- **Clip range.** `Xas2ClipRange` (start, end, speed) limits proximity,
  response and trigger requests to the part of the file the clip plays.
  Durations in seconds are Timeline seconds: the sampler scales them by
  the clip speed once, at bind.

**Time-aware values hold no state.** Since, until, window, envelope,
approach and rate are functions of the source time alone. That is what
makes them exact under scrubbing, and why clip-set changes need no reset
(invariant 6). Lookahead never puts a future event into the graph
(invariant 4): the source computes the response, or a trigger fires a lead
early.

**Text outside the graph** (Phase 9). The graph has no text type; names
in the file reach the screen through components that read the file
beside it. `Xas2TrackMixerBehaviour.TryGetPlayhead` gives the leading
clip's analysis, file, source time and range (`Xas2Playhead`), set in
`ProcessFrame` and dropped in `OnGraphStop`; `Find(target, namespace)`
walks the target's bindings for the mixer, preferring one whose graph is
still valid (`IsLive`: Timeline rebuilds its graph often in Edit Mode,
and the old mixer can stay bound). Neither allocates. `Xas2TextQuery`
(no Unity object) holds a filtered view, the clip range and a parsed
format: `PositionAt(t)` finds the record for *Current*, *Latest*,
*Next* or *Previous* without allocating, and `TextAt(position)` formats
it. `Xas2TextBehaviour` (order 1100, after the target) prepares a query
when the file, the range or a field changes, asks its subclass for a key
each `LateUpdate`, and sets the text only when the key changes (§14).
Problems are worded as the sampler's and reported once to the target.

**Editor:**

| Type | Role |
| --- | --- |
| `Xas2Importer` | `ScriptedImporter` for `.xas`. Validates with checksums and creates the `Xas2Analysis` (bytes, summary fields, `Xas2PreviewData`: section blocks, bar times, a min/max pyramid of the loudness curve). A version 1 file imports as an inert asset that says so. Unity does not run importers under `StreamingAssets`, so version 1 files there stay `DefaultAsset`s |
| `Xas2ImporterEditor`, `Xas2CatalogueView` | the catalogue Inspector: header, searchable signals with copy buttons, metadata, baked responses with recipes; the preview mode is an importer setting |
| `Xas2Nodes.cs` | `Xas2Node : ControlSourceNode` and the twelve *XAS 2* nodes. A port maps to an operation; options become request fields; `Xas2ReferenceNode` names a file to validate against |
| `Xas2ClipEditor`, `Xas2PreviewRenderer` | clip background from the preview data; one pyramid level read per pixel column |
| `Xas2ClipInspector`, `Xas2ClipReport` | the requests of the bound target's graph against the clip's file |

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
- **Text allocates on change only.** A string is the one value that
  cannot be written without allocating. Text components (XAS Label Text,
  XAS Metadata Text, the Text Value slot) reduce each frame to a key
  without allocating (a record's position, a value rounded to what is
  displayed) and format only when the key changes. Between changes they
  allocate nothing; tests hold them to it.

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
5. Add its entry to `ControlNodeDocs.Build` (§15.6): a summary, and a text
   for every port and every option. `ControlNodeTooltipTests` fails
   without it.
6. Add executor tests in `Tests/EditMode`, including a frame-rate test if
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

Rules the Phase 9 slots follow: ignore non-finite values; scale **rest
values** captured into serialized fields (with a *Capture Rest* context menu
and a `Configure` for builders) rather than the component's current value,
so that a saved scene does not drift; build a table from serialized entries
(`MaterialPropertyControlSlot`) in `OnEnable`, `OnValidate` and lazily in
`TryGetControlSlot`, since a target can rebuild before `OnEnable` in Edit
Mode. A slot that must act at the physics step stores the value with a
`ControlFreshness` and acts in `FixedUpdate` only while it is fresh (written
this frame or the last), accumulates events until the next step, and does
nothing unless `ControlPhysics.Active` (Play Mode, or tests that step
physics by hand). A slot that changes global state (`Physics.gravity`)
restores it in `OnDisable` and is `[ExecuteAlways]` so that `OnDisable`
also runs in Edit Mode.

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
from port and option counts, and from whether the node is wide (§15.6). Graph Toolkit does not expose rendered sizes,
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

Positions are snapped to whole units with halves always rounded up
(`Mathf.Round` rounds halves to even, which could bring two nodes exactly
40 units apart to 39). Source nodes (`ControlSourceNode`) are placed in the
first column like Input nodes.

### 15.6 Node tooltips and wide nodes

Every node has a tooltip on its header, on each option and on each port.
This is editor-only text and never reaches the compiled graph.

- **Header.** `ControlNode.Description` is the text. `ControlNode` copies
  it to Graph Toolkit's `Node.Tooltip` in `OnEnable` and when options are
  defined (`ApplyDescription`). It only assigns when the text differs, so
  opening a graph does not mark it as changed.
- **Operation nodes.** `ControlNodeDocs` (`Editor/Graph/ControlNodeDocs.cs`)
  holds one `ControlNodeDoc` per `ControlOpcode`: a summary and a text per
  input, output and option. It is keyed by the names in
  `ControlOpSignatures`, so the signature stays the only definition of what
  ports exist; the table only describes them. A name ending in a number
  falls back to the same name with `#` (`In #`, `Out #`, `Color #`).
  `ControlOpNode` reads the table for its header, options and ports.
- **Ports.** `ControlNodeDocs.Port(text, kind, valueType, input, required)`
  appends a line with the port's kind and type, and for inputs whether the
  port must be connected. Graph Toolkit shows a port's name and type by
  default, and a custom tooltip replaces that, which is why the type is
  written into the text.
- **Other nodes** (Input, Output, Graph Settings, the XAS presets, the XAS 2
  nodes) override `Description` and pass `WithTooltip` to their options and
  ports. An `Xas2Port` carries its own tooltip.

A node with a text option is drawn twice as wide: its `[Node]` attribute
names `ControlNode.WideStylesheet` (`ControlWideNode.uss`, a minimum width
of 368 px) as its fourth argument. Graph Toolkit's default node is 184 px
wide with a 100 px text field, too short for names such as
`structure.sections`. `ControlGraphLayout.IsWide` reads the attribute and
estimates such nodes at twice the base width.

`ControlNodeTooltipTests` (scene tests) finds every concrete `ControlNode`
type by reflection, in any package, and asserts for the node as created and
for every value of its enum options and Count: a header tooltip, a tooltip
on each option, and on each port a description followed by the kind and
type line. It also asserts that the nodes with a text option are exactly
the wide ones, and that the layout estimate is at least the rendered width.

### 15.7 Lanes and new operations

An operation needs nothing to work with lanes: the builder copies it per
lane. If it has a random seed, name the parameter `Seed`, so that lanes get
`Seed + k` and do not move together. A new node with a lane set or a
`{i}` name is a wide node (§15.6) and documents the lane set in its
tooltip.

## 16. Testing

| Assembly | Location | Covers |
| --- | --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | `com.sonosthesia.signals/Tests/EditMode` | ops, events and overflow, envelope frame-rate independence, clock, dispatch, time-step table, tracker, builder errors, aggregation, handles across graph changes, zero allocation. Phase 10: lane sets, inference and lowering against hand-made copies, every graph of the other tests unchanged (`ControlLaneTests`); the editor's Input, Output and lane nodes and a graph saved before Phase 10 (`ControlLaneNodeTests`); route groups and the target Inspector built from code (`ControlRouteGroupTests`) |
| `Sonosthesia.Signals.Tests.Spikes` | `.../Tests/Spikes` | Graph Toolkit typed ports and variable counts (S3) |
| `Sonosthesia.Signals.Timeline.Tests.*` | `com.sonosthesia.signals.timeline/Tests` | fixed-slot curves reach the mixer (S1), slots, channel operations with undo and refresh |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | `com.sonosthesia.signals.xas/Tests` | Phase 4 XAS fixture contents, summary scan, staleness, preview pyramid and column mapping. XAS version 2: request names, the source against direct reader calls, trigger windows, scrub exactness per request type, clip-in and speed, blending, allocation; nodes and the nine worked examples; importer, catalogue view, clip report, preview. `Xas2CostMeasurements` is explicit and needs real tracks |
| `Sonosthesia.Xas.Tests.EditMode` | `com.sonosthesia.xas/Tests` | version 1 reader; version 2 container validation and conformance with the reference reader (fixture and expected values written by the pipeline) |
| `Sonosthesia.Signals.Xas.Text.Tests.EditMode` | `com.sonosthesia.signals.xas/Tests/Text` | XAS Label Text and XAS Metadata Text in an `Xas2Rig`: text at known times, the empty text, problems reported once, set only on change, zero allocation between changes, the Inspectors built from code |
| `Sonosthesia.Signals.Slots.Tests.EditMode` | `com.sonosthesia.signals/Tests/Slots` | each Phase 9 slot: Text Value modes and *Step*, light and particle rest values, material property blocks, forces, fields, pulses, wind, gravity restored, cloth; physics through `Physics.Simulate` with `ControlPhysics.RunInEditMode`; zero bytes per write |
| `Sonosthesia.ControlSignals.SceneTests` | `Assets/Tests/EditMode` | opens each generated demo scene and plays its Timeline frame by frame against independent references; graph layout rules; tooltips on every node, option and port, and the width of nodes with a text option. Phase 9: D0 exactly against the reader; each real-track scene for problems, finite outputs and played equal to sought (ignored without the demo track). Phase 10: each Phase 9 scene against the baseline taken before its graphs used lanes (`Phase10BaselineTests`, which also write the baseline when run explicitly), and its hierarchy, route groups and Showcase View (`Phase10HierarchyTests`) |
| `Sonosthesia.ControlSignals.PlayModeTests` | `Assets/Tests/PlayMode` | the first XAS 2 tests in Play Mode: a kick on the fixture moves a body through a Control Force Field; P1 throws its pile; every Phase 9 scene plays with no problems and no Console errors, and writes its evaluation cost and a capture to `Temp/Phase9PlayMode` (ignored without the demo track). Phase 10: the showcase changes views while the music plays (`ShowcasePlayModeTests`, captures and measurements in `Temp/Phase10Showcase`); the spikes V1 to V4 are explicit |

Shared helpers: `ControlTestGraphs` (build, dispose, frame headers, ADSR
parameters), `ControlSignalsSceneDriver` (additive scene, director
stepping at 1/60 s, output readers) and `Xas2Rig` (a director, an XAS 2
track on the conformance fixture, a target and a pass-through graph).

The scene tests depend on the generated scenes. Regenerate them with
*Sonosthesia/Control Signals/Phase N/…* after changing builders, nodes or
slots; missing scenes are reported as ignored.

## 17. Known limitations

What the code does today. Work that would lift these limits is listed,
by priority, in the [Backlog](Backlog.md).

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
- **XAS 2 requests stop at the clip.** A request sees only the part of the
  file its clip plays and never the next clip on the track, so near the end
  of a song `until` reports the track length.
- **XAS 2 streams decode whole.** A stream is decoded on first use and
  kept; there is no chunk cache for very long files.
- **XAS 2 option pickers are text.** Graph Toolkit's option builder has no
  hook for a dropdown filled from an asset (Phase 7 spike S5), so signal,
  label and attribute options are typed or pasted, and checked against an
  `XAS Reference` file.
- **Shaping nodes see two events.** `Pulse Shape`, `Ramp To` and
  `Ramp From` work from the previous and the next event only; overlapping
  envelopes of events further apart need the source envelope.
- **No text in the graph.** Names from a file reach a text through XAS
  Label Text and XAS Metadata Text, beside the graph; the graph can only
  show numbers (Text Value). Text cannot be routed or combined.
- **Physics in Play Mode only.** Forces, impulses, field pulses, bursts,
  gravity and cloth do nothing in Edit Mode, and impulses apply at the
  next physics step, not at the event's time within the frame.
- **Glide, Elements' span and label maps are Unity-only.** The pipeline's
  specification has no `glide`, `span` or `map.*` operations, so another
  reader of the same file cannot reproduce those values.
- **Lanes are copies.** A wire of N lanes costs N operations per node; there
  is no runtime loop over lanes. At most 64 lanes on a wire, 16 on the
  gathered lane nodes, and lanes do not nest (stems × pitch classes is two
  wires).
- **Lists are text.** Graph Toolkit draws no editable list option that
  could be checked from the command line (Phase 10 spike G1), so lane sets
  are typed, or made from ports with the Lanes and Split Lanes nodes.
- **Wide values are not lanes.** Signals wider than 64 (a full
  spectrogram) need a buffer or a texture, which no slot takes yet
  ([Backlog](Backlog.md), item 8).
- **The showcase is not built for a player.** Its loading code has a
  player path (`SceneManager` with the same paths), never run.
- **Demo scenes need a local track.** Fifteen of the sixteen Phase 9
  scenes play a real track that is never committed; on a machine without
  one they cannot be built, and their tests are ignored.

## 18. Decisions and their reasons

Why the system has the shape described above. Each entry gives the
decision, the reason, what was rejected, and the phase document in
[Done](Done/) that records it ("P5 §12" is section 12 of the Phase 5
document). Read this before changing something that looks arbitrary.

### 18.1 A compiled graph, not a graph run by the editor

- **Decision.** Graph Toolkit is used for authoring only. A scripted
  importer compiles the graph to a flat `CompiledControlGraph`, and the
  runtime never references `Unity.GraphToolkit.Editor` (P1 §3, §9).
- **Reason.** The editor package does not exist in a player, and a flat
  program of opcodes over arrays can run without allocation and can
  later be compiled with Burst.
- **Rejected.** Running graph assets at run time.
- **Consequence.** One compiler (`ControlGraphBuilder`) is the only
  validator, for node markers and for the importer alike. Invalid options
  are rejected, never clamped (P5 §8). A change of the compiled format
  has no migration: `formatVersion` makes stale assets fail loudly and
  reimport (P5 §2, §6).

### 18.2 Dependencies point at the core

- **Decision.** The signals runtime depends on neither XAS, Timeline nor
  geometry. `signals.xas` and `signals.timeline` are bridges; consumers
  depend only on the core (P1 §4, P2 §5).
- **Reason.** File and Timeline details cannot leak into consumers, and
  a live or XR source can reuse the contracts.
- **Rejected.** The direct chain Timeline → renderer → XAS reader.
- **Later, the same rule again.** Slots that need TextMesh Pro or the
  physics modules sit in their own assemblies
  (`Sonosthesia.Signals.Slots.Runtime`,
  `Sonosthesia.Signals.Xas.Text.Runtime`), so a project without those
  modules loses the slots and not the core. A separate package was
  rejected as more than the split needs (P9 §3).

### 18.3 Kind and value type, and a float register file

The Phase 1 to 4 code had one enum that mixed "when" (value or pulse)
with "what" (float, vector, colour), operations duplicated per type, one
pulse per channel per frame, and a different integration rule in each
source. A [code review](Done/Review-Phases1-4.md) found the bugs this
caused: stateful nodes that drifted when scrubbing backwards (B1), clip
gain that cancelled out (B2), a target that threw every frame with a
bank and no graph (B3), per-frame allocation and string hashing (B4),
and a time base that switched silently (B5). Phase 5 rewrote the core
in answer (P5 Status, §14).

- **Decision.** A port is a pair (kind, value type), the two
  independent. Values live in one flat register file of floats, and
  operations are generic over width (P5 §2, §5).
- **Reason.** A new type needs a registry entry, its own opcodes if any,
  a slot writer and tests, with no change to the executor. An event can
  carry any type, which XR needs (contact points, grab poses).
- **Events** are bounded buffers per port (8 by default, up to 32) of
  `(timeOffset ≤ 0, payload)`. Overflow keeps the earliest events and
  counts the drops. Events have no duration, so XAS durations are
  separate ports (P5 §6, §10.3).
- **Rejected.** A four-component `ControlValue` with operations per type
  (Phase 2); generated node classes per type, which spike S3 showed were
  not needed: one node class per operation with a *Type* option works
  (P5 Spike results).
- **Quaternions** are authored as Euler curves and blended by normalised
  lerp with the hemisphere aligned; `Add`, `Subtract` and `Remap` reject
  them (P5 §5, §7).

### 18.4 One rule for time

- **Decision.** Every stateful operation reads `ControlTimeStep`:
  integrate only on forward, continuous frames; hold on reverse and
  pause; reset on a seek, a loop or a change of direction (P5 §12).
- **Reason.** Review finding B1: with raw frame deltas, Slew, Decay and
  Delay drifted when the playhead went backwards or stood still.
- **A change of the active clips is not a reset**, because otherwise
  every filter would jump at each clip boundary (P5 §12, invariant 6).
- **Envelopes** use the time since their trigger, not accumulated frame
  deltas, so the output is the same at 30, 60 and 120 Hz (P4 §4).
- **Delay** is a time-stamped ring buffer sized from the delay at 240 Hz.
  Exact reconstruction after a seek was withdrawn, because code and XR
  sources cannot be sampled again at another time (P5 §12).
- **Noise and Brownian nodes** are functions of the absolute time.
  A random walk was rejected because it depends on the frames that came
  before (P2 §9).

### 18.5 Sources declare, the target aggregates

- **Decision.** A source declares a schema of named, typed inputs;
  handles are resolved once at bind. The target is the only aggregator
  and evaluator, once per frame in `LateUpdate` (P3 Implementation
  status, P5 §10.1).
- **Reason.** In Phase 2, with several tracks, the last track won, the
  graph ran once per track, and stateful nodes advanced several times a
  frame (P2 Multi-track status).
- **Combine modes** are `Blend`, `Max`, `Sum` and `Last`. `Blend` is
  normalised, so a lone contribution is not attenuated and a 50/50
  crossfade keeps its amplitude (P1 §7, P5 §10.2).
- **One clock per target**, which never switches silently (review
  finding B5; P5 §10.5).
- **Routes have no gain or bias.** They did in Phase 1; mapping belongs
  in the graph (P5 §2).
- **Slots are declared, with typed writers.** Binding to arbitrary
  properties by reflection was rejected in Phase 1: it allocates and
  breaks on rename (P1 §3, §12).

### 18.6 Curve authoring: fixed slots

Phase 3 compared five ways to author curves with Unity's own curve
editor and chose a 16-channel `ParameterBank` animated by an
`AnimationTrack`. Phase 5 removed it.

- **Decision.** `ControlCurveTrack` clips have 64 float template fields
  (the slots) and a table per clip that maps channels to slots
  (P5 §11.2).
- **Reason.** Spike S1 showed that Timeline binds a template field by
  its field name alone. Phase 3 had rejected this approach because its
  builder wrote the wrong binding path; the limit was never Unity's
  (P5 Spike results). Named, typed channels that blend across clips then
  fit in one track, with no bank component.
- **Rejected.** Curves on list elements or dynamic property paths: they
  fail on Unity 6000.6 with "Invalid type" (P2 §7). An `AnimationTrack`:
  it carries Animator and transform meaning (P2 §7).
- **What failed.** Timeline's Curves view lists every animatable
  template field, so it shows `Slot 00` to `Slot 63`, with no hook for a
  display name (spike S2, P6 §14.1). Channels are therefore named and
  edited in the clip Inspector, slots are allocated by the editor and
  read-only, and a new channel always gets a flat curve at its rest
  value so that it plays at once (P6 §2).
- **`AnimationCurve` is evaluated in source mixers, never in the
  graph.** Curves used by graph nodes are baked to 64 samples when the
  graph is saved (P4 §6, P5 §11.2). `PulseEnvelopeShape` exists as an
  asset because an `AnimationCurve` node option does not persist in
  Graph Toolkit (spike S3d).

### 18.7 XAS version 2: the source answers questions about time

- **Decision.** Anything that looks ahead or back in a file (time until
  the next snare, an envelope that leads its hit, a glide into the next
  section) is computed by the source as an ordinary value, a function of
  the time alone (P7 §2, §3).
- **Reason.** The Timeline source has random access to the file. The
  frame contract (events at `timeOffset ≤ 0`) stays as it is, and
  scrubbing and seeking are exact with no extra work. Requests hold no
  state, so nothing needs resetting.
- **Rejected.** Future events in the graph: they break invariant 4,
  every stateful node would need priming after a seek, and code and live
  sources cannot supply the future. Baked streams alone: they give no
  control per use (they remain available as ordinary streams).
- **The schema follows the graph.** A file's signals differ per file and
  requests carry parameters, so no fixed schema is possible.
  `IControlRequestSource.Resolve` runs before `Remap` (§9.4).
- **A request is the graph input's name**, in canonical text
  (`namespace:signal;key=value`). The compiled format did not change;
  two nodes with the same settings share one input (P7 §7.3).
- **Both source responses and shaping nodes exist.** Constant settings
  become a request (exact, overlapping envelopes); nodes with ports are
  evaluated in the graph (driven parameters). Each covers a case the
  other cannot (P7 §8.6).
- **The reader is its own package with no dependency**, with a bundled
  JSON reader, so that it stays usable outside Unity. `JsonUtility`
  cannot hold the free-form parts of a descriptor, and Newtonsoft would
  have become a dependency (P7 §6.4).
- **A stream is decoded whole on first use**, against the reference
  reader's advice to cache chunks: proximity and window queries read
  both ways round the playhead, seeks are common, and files are under
  8 MB. The API exposes no arrays, so chunks can replace this later
  (P7 §6.3).
- **A `.xas` file is an imported asset** holding its bytes, catalogue
  and preview data. It works where `StreamingAssets` is not a folder and
  reimports on change. Checksums are verified at import only (P7 §3).
- **Conformance comes from the pipeline.** It writes the fixture and the
  expected values (387 cases), and every baked stream is recomputed from
  its recipe: one definition of each operation, checked both ways
  (P7 §14).
- **Unity writes selections; the pipeline writes subsets.** One writer,
  tested against one fixture. A subset takes the full file's place under
  the same name, so clips keep their references (P8 §3).
- **Glide clamps its windows so that two never overlap**, which keeps
  the value a function of the time (P9 §4.1).
- **Label maps exist because label indices differ per file**; the graph
  sees numbers (P7 §7.5, P9 §4.3).

### 18.8 Text beside the graph, physics on its own step

- **Text is not a graph type.** It would change the value types, the
  compiled format, every generic operation and the executor, for labels
  that change a few times a minute. Text components read the file
  through the mixer's playhead instead, and may allocate only when the
  shown text changes: the one stated exception to invariant 2 (P9 §3).
- **Physics slots store in `LateUpdate` and apply in `FixedUpdate`.** A
  continuous force not written in this frame or the last is not applied,
  so forces stop when the Timeline stops. Events apply once, at the next
  physics step (P9 §3).
- **Physics slots do nothing in Edit Mode.** Physics does not simulate
  there, and writing `Physics.gravity` would change project settings.
- **Slots colour through property blocks**, so shared materials are
  never changed (P2 §12).

### 18.9 Lanes are lowered by the builder

- **Decision.** A wire can carry several signals; an existing node runs
  once per lane. The builder expands lanes into copies as the first step
  of `Build` (owner's decision, 2026-12-12; P10 §3).
- **Reason.** A second, array-shaped variant would have doubled about
  120 node types; lanes added nine. The builder is free of the editor,
  so tests and code get lanes too. The executor, the compiled format and
  the signature table are untouched, and a graph with no lanes compiles
  to the same data as before, which a test asserts.
- **Rejected.** A multi-dimensional variant of every node; a sub-graph
  repeated N times.
- **A port's type does not change with its lane count.** Graph Toolkit
  refuses wires between different types, so the count is inferred and
  checked at compile and shown as `×N` on the port.
- **At most 64 lanes, and no nesting.** Each lane is a full copy of the
  chain; beyond a few dozen a buffer is the right tool. Lanes and wide
  values stay separate (owner's decision).
- **The placeholder is `{i}`.** It matches the other tokens, cannot be
  part of a signal name, and takes a format (`{i:00}`).
- **Route groups resolve at rebuild into ordinary route writers**, so
  they add no work per frame.

### 18.10 The showcase: one host owns the music

- **Decision.** The master scene owns the music and the clock; each view
  keeps its own director and target (owner's decision; P10 §3).
- **Reason.** No track is rebound and no playable graph is rebuilt when
  the view changes, so the music cannot glitch.
- **Rejected.** A cross-dissolve between two live views; a prefab per
  view.
- **One view at a time**, unloaded before the next loads, because the
  physics scenes change gravity and wind for the whole world.
- **Views follow the host in clock mode**: both directors on the DSP
  clock, the view's time set once on entry. Manual mode had no offset
  but turned every long frame into a seek, because
  `director.Evaluate()` passes no frame delta (spike V1).
- **A view silences itself by setting its Audio Source volume to 0.**
  Muting the source or zeroing the audio output weight left sound
  (spike V2: RMS 0.757 playing, 0.601 and 0.126 muted, 0.000 at volume
  0).
- **Directors do not play on awake**; the Showcase View starts them, so
  a hosted view never plays a frame of sound at time 0.

### 18.11 Spikes that failed

What was tried and does not work, so that it is not tried again without
a new reason.

| Spike | Question | Result | What was done instead |
| --- | --- | --- | --- |
| P2 list binding | Can an `AnimationClip` bind to a list element? | No, on Unity 6000.6 | Fixed template fields (§18.6) |
| P5 S3d | Does an `AnimationCurve` node option persist? | No: `TrySetValue` returns false. The test is kept, to run again after an upgrade | `PulseEnvelopeShape` asset, baked to 64 samples |
| P6 S2 | Can Timeline's Curves view show channel names? | No | Names in the clip Inspector |
| P6 L1 | Can a node's size be read? | Not from the public API | Estimated sizes in `ControlGraphLayout` |
| P7 S5 | Can a node option be a dropdown filled from an asset? | No | Typed names, checked against an `XAS Reference` file |
| P10 G1 | Does Graph Toolkit draw an editable list option? | Could not be checked from the command line | Lane sets as text, or from ports |
| Inspector capture | Can the command line capture an Inspector? | It crashed the Editor (D3D12 fault) | Inspectors built from code and their fields read |

### 18.12 Measured costs

Numbers on record, to compare against after a change. Development
machine, Editor.

| What | Cost | Source |
| --- | --- | --- |
| XAS 2: 32 requests per frame | 15.4 µs | P7 §20.3 |
| XAS 2 per request: Value 0.20, Since 0.06, Until 0.07, Rate 0.22, Envelope 0.40, Window 1.73, Approach 1.75 | µs | P7 §20.3 |
| XAS 2 eight-bar window | 22 µs (budget revised to 30) | P7 §20.3 |
| XAS 2 import, 6.18 MiB file | 298 to 340 ms first, 194 to 236 ms again | P7 §20.2 |
| XAS 2 open, with and without checksums | 4.7 to 6.1 ms, 3.8 to 4.4 ms | P7 §20.3 |
| XAS 2 decode of the widest stream | 9 to 27 ms (budget 30) | P7 §20.3 |
| XAS 2 memory | 1.35 × the file with 32 requests bound, 2.0 × fully decoded | P7 §20.3 |
| XAS 2 clip preview at 1200 px | 55 to 69 µs | P7 §20.3 |
| Subset of a track | 8.3 % of the size (4.72 MB to 0.39 MB), load 70.2 to 5.8 ms | P8 §11.3 |
| XAS 1 clip preview, dense peaks | about 0.26 ms (target 0.2) | P6 §14.3 |
| `Evaluate`, Phase 9 display scenes | 0.027 to 0.121 ms (*8 Notes* highest), about 2 × spread between runs | P9 §17.4 |
| `Evaluate`, Phase 9 physics scenes | 0.005 to 0.011 ms | P9 §17.4 |
| Graph size with lanes | *7 Spectrum* 211 to 49 nodes, *5 Stems* 91 to 34, *8 Notes* 125 to 63 | P10 §16.4 |
| Showcase: slowest scene load | 83 ms to the second frame | P10 §16.1 |
| Showcase: view behind the music | 14 to 39 ms, no discontinuity | P10 §16.4 |
| Showcase: longest view change | 1.07 s (target 1 s) | P10 §16.4 |

Not measured: the Phase 5 budgets (120 Hz evaluation with up to 512
operations, 4096 registers and 64 event ports; mixer cost per curve
channel; memory per graph). See the [Backlog](Backlog.md), item 4.
