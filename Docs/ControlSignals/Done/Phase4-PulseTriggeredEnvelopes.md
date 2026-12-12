# Control Signals Phase 4 - Pulse-Triggered Envelopes

## Status

Implemented phase for the [Control Signals Framework](../Overview.md).

Control Signals Phases 1-3 established provider-neutral pulse frames, XAS
Timeline playback, a compiled control graph, typed float routing, frame
aggregation, and native curve authoring. Phase 4 links the existing discrete
pulse model to continuous float control by evaluating an envelope for every
pulse start.

The completion slice is a generated XAS file containing a known sequence of
pulse events. The test scene routes one XAS pulse channel through a graph
`Pulse Envelope` node and routes the resulting float to
`TransformHeightControlSlot`, raising a cube while one or more envelopes are
active.

## Implementation status

The required Phase 4 path is implemented:

- `PulseEnvelope` provides bounded multi-voice ADSR and compiled custom-curve
  evaluation;
- graph options configure `Max`/`Add` overlap and no/strength/magnitude
  scaling;
- Unity 6000.6 uses a graph-referenced `PulseEnvelopeShape` asset because
  direct `AnimationCurve` node options did not persist their assigned value;
- the shape is baked into 64 fixed runtime samples and the graph importer
  tracks the shape artifact;
- `ControlSignalTarget` exposes live envelope diagnostics in its UI Toolkit
  Inspector;
- the Editor builder creates the deterministic 11-event XAS fixture, graph,
  Timeline, shape, and two-cube comparison scene;
- the generated scene routes Max and Add results through
  `TransformHeightControlSlot`;
- EditMode coverage verifies envelope math, overlap, scaling, graph import,
  zero-allocation evaluation, XAS parsing, and zero-duration trigger values;
- 123 EditMode tests and 12 PlayMode regression tests pass;
- live Play Mode verification advanced the Editor and observed distinct Max
  and Add cube heights.

Runtime wire/node illumination remains deferred. The available phase
implementation was verified without adding an Editor/runtime visualization
bridge or a second graph evaluator.

## 1. Objective

Add a graph-authored, deterministic conversion from pulse events to continuous
signals.

Phase 4 supports:

1. ADSR pulse envelopes;
2. custom normalized envelope shapes authored with a curve editor;
3. overlapping envelope voices;
4. configurable `Max` and `Add` overlap merge strategies;
5. optional scaling by pulse strength or pulse magnitude;
6. seek and discontinuity behavior compatible with Timeline playback;
7. one fixed-capacity, zero-allocation runtime node;
8. a generated XAS pulse fixture driving cube height.

## 2. Current contract and gap

`ControlPulse` already exposes:

```csharp
float Strength;
float Magnitude;
bool Started;
```

The current graph runtime also exposes source operations for strength,
magnitude, and started state. `PulseDecay` links a pulse to a float, but it
stores only one decaying value, replaces that value on retrigger, and supports
only a linear release.

Phase 4 supersedes `PulseDecay` as the main pulse-to-continuous conversion
with a real multi-voice envelope operation. `PulseDecay` remains for
compatibility and existing graphs.

A pulse event remains discrete input. Its envelope output is a normal
`Continuous` float that can use existing clamp, remap, smooth, math, and float
output nodes.

## 3. Scope

### In scope

- A graph `Pulse Envelope` node with one `PulsePort` input and one `float`
  output.
- ADSR configuration:
  - attack duration;
  - decay duration;
  - sustain level;
  - sustain duration;
  - release duration.
- Custom envelope mode:
  - one editable normalized curve;
  - curve duration in seconds;
  - one defined response outside the curve's key range.
- Overlap merge:
  - `Max`;
  - `Add`.
- Optional trigger scaling:
  - none;
  - pulse strength;
  - pulse magnitude.
- Bounded polyphony per envelope node.
- Retrigger, voice stealing, and capacity behavior.
- Deterministic forward playback and defined seek/discontinuity behavior.
- A fixed-rate sampled runtime representation for custom curves.
- A generated XAS fixture with isolated and closely overlapping pulse events.
- A cube-height Timeline scene using `TransformHeightControlSlot`.
- Diagnostics for active voices, last trigger, chosen voice values, and final
  merged output.
- EditMode, PlayMode, importer, lifecycle, allocation, and manual graph tests.

### Explicitly out of scope

- Replacing XAS event data with live audio analysis.
- Audio playback synchronization changes.
- MIDI, note-off, or arbitrary gate inputs.
- A full synthesizer voice/modulation system.
- Sustain held indefinitely by an open gate.
- Envelope fan-out to vector, color, quaternion, or object values in this
  phase.
- Runtime curve editing.
- Unlimited voice allocation.
- Required Graph Toolkit wire animation or live wire highlighting.
- New arbitrary property-reflection routing.

## 4. Decisions

### Pulse semantics

An envelope voice is started only when the upstream pulse's `Started` value is
true for the evaluated frame. A pulse that is active but did not start a new
event contributes no new voice.

The voice's scale is captured at trigger time:

```text
scale = 1
        when scaling is None;
scale = pulse.Strength
        when scaling is Strength;
scale = pulse.Magnitude
        when scaling is Magnitude;
```

Scale is clamped to a finite, non-negative value. Strength and magnitude are
not re-read while the voice is active.

### Envelope time base

Envelope progression uses the frame's `TimelineTime`, not cumulative
`DeltaTime`. The trigger time is stored for every voice.

This prevents forward frame partitioning from changing the envelope's output:
the same pulse at a given Timeline time yields the same result whether it was
evaluated at 30, 60, or 120 Hz. It also avoids drift from repeated small
floating-point additions.

### Overlap strategies

For active voice values `v0 ... vn`:

```text
Max = max(v0, ..., vn)
Add = sum(v0, ..., vn)
```

The same scaling is applied per voice before merge.

The envelope node does not silently clamp `Add` to `1`; downstream `Clamp` or
`Remap` nodes decide the desired output range. This keeps the operation
general and makes accumulation from multiple close pulses observable.

### Pulse-frequency and frame-sampling policy

The phase inherits the source frame model: the node sees at most one started
event per pulse channel per evaluated target frame. Any same-frame pulse
coalescing remains the responsibility of the provider and is already
deterministic. A later source frame capable of carrying multiple pulses is a
separate contract extension.

Voice timing is relative to the evaluation frame in which `Started` is seen.
The XAS fixture spaces its events so that the intended isolated and overlap
cases are unambiguous at the documented playback rate.

## 5. ADSR mode

ADSR parameters are authored as graph-node options.

| Parameter | Meaning | Default |
| --- | --- | --- |
| Attack seconds | Time from zero to peak `1` | `0.05` |
| Decay seconds | Time from peak to sustain level | `0.15` |
| Sustain level | Level maintained during the sustain hold | `0.35` |
| Sustain seconds | Time spent at sustain after decay | `0.10` |
| Release seconds | Time from sustain level to zero | `0.40` |

Durations must be finite and non-negative. Attack and decay may be zero.
Sustain level must be finite and may be clamped at graph import to the
documented range `0..1`.

The attack, decay, and release portions are initially linear. The node shape
may optionally expose curve/exponent fields later, but those are not required
for this phase. Authors requiring arbitrary shaping use Custom mode.

The total ADSR voice duration is:

```text
attack + decay + sustain + release
```

At the end of release the voice is inactive and can be reused. Zero-duration
segments are skipped without division by zero. A trigger during attack, decay,
sustain, or release creates an independent voice rather than restarting the
current one unless voice capacity has been exhausted.

## 6. Custom curve mode

Custom mode exposes a Unity `AnimationCurve` in the graph-authoring node.

The intended graph UX is:

```text
XAS pulse
   |
Pulse Envelope
 - Mode: Custom
 - Curve: editable in node/Inspector
 - Duration: 0.8 s
 - Overlap: Max
 - Scale: Magnitude
   |
Float Output
```

The runtime does not evaluate `UnityEngine.AnimationCurve`.

At import, the node compiler:

1. validates at least one key;
2. samples the normalized curve at a fixed, bounded resolution;
3. stores the samples in the compiled graph curve table;
4. records the sample offset/count on the runtime operation;
5. evaluates a runtime voice by normalized time and linear interpolation
   between adjacent samples.

The initial sample count is fixed per compiled node, or selected from a small
documented preset. Runtime costs and graph asset size remain independent of
the source curve's key count.

Custom curve semantics:

- normalized time `0` corresponds to the first configured sample boundary;
- normalized time `1` corresponds to the end of the envelope;
- duration scales the normalized time;
- values outside `0..1` use explicit first/last-value behavior;
- negative or non-finite evaluated samples are rejected by import, or clamped
  only where the node's documented policy permits it;
- editing the graph curve invalidates/reimports the compiled graph.

Unity 6000.6's `AnimationCurve` graph option did not retain an authored curve
during the implementation spike. Custom mode therefore uses one graph-node-
referenced `PulseEnvelopeShape` ScriptableObject containing the editable
curve. The shape reference, duration, overlap strategy, and scaling choice
remain visibly configured from the graph/node Inspector.

Do not add a runtime dependency on Timeline or the previous phase's curve-bank
classes.

## 7. Runtime architecture

### Compiled operation

Extend `ControlOperationKind` with:

- `PulseEnvelope`

The existing fixed operation record can add small identifiers and bounded
configuration values, but large curve or voice data stays in dedicated arrays
owned by `CompiledControlGraph`.

Conceptual operation data:

```text
Kind: PulseEnvelope
Pulse input: operation index
Envelope mode: ADSR or Custom
ADSR durations and sustain level
Custom curve table offset/count and duration
Overlap strategy
Scale source
Maximum voice count
Voice-state offset
Output type: Continuous float
```

No managed object, `AnimationCurve`, delegate, dictionary lookup, or dynamic
dispatch is used in the warmed evaluation loop.

### Voice state

Each pulse-envelope node owns a bounded fixed section in executor state.
Each voice stores:

- trigger Timeline time;
- captured scale;
- active flag;
- optional sequence/order value if deterministic replacement is required.

The envelope shape is immutable compiled data shared by all voices.

The first implementation may update and compact a contiguous active list.
The order must not affect the output of `Max` or `Add` except for floating
point accumulation; if deterministic cross-platform output is required, use
documented voice-age ordering for `Add`.

### New pulse arrival

On each evaluation:

1. expire voices whose envelopes ended at or before `TimelineTime`;
2. if the input reports `Started`, allocate a voice with the current Timeline
   time and configured scale;
3. evaluate every active voice;
4. merge values with `Max` or `Add`;
5. expose the float result for normal graph routing.

When `MaximumVoices` is reached, the default policy is steal the oldest active
voice and count the replacement in diagnostics. A graph option may expose
`RejectNewest` versus `StealOldest`, but it is acceptable for the first gate
to fix `StealOldest` and document it.

## 8. Seek, direction, and lifecycle behavior

Pulse envelopes are stateful over event starts, so arbitrary seeking cannot be
reconstructed from only the current XAS frame without a bounded event history.

Phase 4 behavior is explicit:

### Forward continuous playback

Voices evaluate at absolute Timeline time and proceed normally.

### Discontinuous seek or direction change

The executor clears all envelope voices. It may start a voice only if the
first evaluation at the new time explicitly reports a pulse started at that
time. It must not retain a pre-seek release tail.

### Loop, stop, disable, and reset

Loop boundaries, PlayableGraph rebuilds, target disable, and graph replacement
clear voice state. Cached compiled graph data remains immutable and reusable.
No buffer is allocated during each reset.

### Pause

Paused Timeline playback continues to report the same Timeline time. No voice
advances and no new trigger is emitted unless `Started` semantics explicitly
change. Resuming a forward frame continues from the absolute time.

This phase does not add envelope history reconstruction. A future exact-seek
mode may query a bounded pulse history and seed all envelope voices whose
lifetimes include the seek point.

## 9. Graph authoring

Create `PulseEnvelopeNode` in `Signals/Pulses`.

### Ports

- input: `Pulse` — `PortCapacity.Single`;
- output: `Float` — `PortCapacity.Multi`.

### Options

- mode: `ADSR` or `CustomCurve`;
- attack, decay, sustain level, sustain duration, release;
- custom curve or shape reference;
- custom duration;
- overlap strategy: `Max` or `Add`;
- scale source: `None`, `Strength`, `Magnitude`;
- maximum voices.

The node validates:

- exactly one required pulse input;
- finite non-negative durations;
- sustain level in the selected range;
- custom duration greater than zero;
- custom curve has enough valid samples;
- maximum voices between `1` and the runtime supported bound;
- total allocated voice count across the graph fits the compiled graph budget.

The graph importer emits normal node markers for invalid options and does not
produce a runtime asset for an invalid graph.

The implementation may add small shape preview or text summaries to the node.
These are authoring aids and must not become required runtime data.

## 10. XAS pulse fixture

Add an Editor utility or test builder that creates one deterministic `.xas`
file rather than depending on an external recording.

Suggested source path:

```text
Assets/StreamingAssets/ControlSignalsPhase4/PulseEnvelopes.xas
```

Suggested duration:

```text
8 seconds
```

The file contains one pulse channel with these representative events:

| Time | Strength | Magnitude | Purpose |
| --- | ---: | ---: | --- |
| 0.50 | 1.00 | 1.00 | isolated trigger |
| 1.50 | 0.55 | 0.55 | weaker isolated trigger |
| 2.50 | 0.80 | 1.20 | close-pulse start |
| 2.70 | 0.35 | 0.50 | short overlap |
| 3.30 | 0.65 | 0.80 | close-pulse start |
| 3.45 | 0.70 | 0.90 | maximum/add visible |
| 3.60 | 0.90 | 1.10 | three-voice overlap |
| 5.00 | 1.00 | 1.80 | strong trigger |
| 6.20 | 0.50 | 0.25 | small trigger |
| 7.10 | 0.75 | 0.75 | final overlap/release check |
| 7.25 | 0.40 | 0.65 | final close trigger |

The exact binary schema and ticks-per-second are derived from the current XAS
writer/reader contract, not reimplemented as guessed binary layout in the
scene. Prefer a small test/editor builder over hand-authored opaque bytes.

The fixture includes:

- flat continuous channels where required by the descriptor;
- all intended pulse event metadata;
- known duration and no hidden external source;
- deterministic regeneration on a builder menu invocation;
- an `XasAnalysisAsset` in the scene project referencing the StreamingAsset.

## 11. Test scene

Create a generated scene:

```text
Assets/TestScenes/ControlSignalsPhase4/PulseEnvelopeCube.unity
```

It contains:

1. camera and simple directional light;
2. one floor;
3. one `PlayableDirector`;
4. one `XasTrack` and clip using the generated pulse fixture;
5. one `ControlSignalTarget`;
6. one authored pulse-envelope control graph;
7. one cube with `TransformHeightControlSlot`;
8. simple functional UI Toolkit component Inspector diagnostics.

The scene graph uses:

```text
XAS Main Pulse
      |
Pulse Envelope
      |
Clamp / Remap (scene-side visual range only)
      |
Float Output "cube.height"
      |
TransformHeightControlSlot
```

The graph and routes are generated by an Editor builder as in the existing
Phase 7 and 8 demo scenes. Regenerating the scene rebuilds the authored graph;
it does not create a runtime-only compiled graph.

The Inspector exposes:

- envelope mode and high-level configuration on the graph node;
- active voice count;
- last trigger Timeline time;
- last strength and magnitude;
- per-node merged output;
- configured overlap strategy and scale source;
- voice-capacity replacement count;
- last discontinuity/reset reason.

The scene should make both overlap strategies easy to compare. The preferred
layout is two cubes:

- left cube: same pulse stream with `Max`;
- right cube: same pulse stream with `Add`.

Both use the same generated XAS source and envelope shape. A single cube
remains acceptable for the minimum gate, but the two-cube comparison is the
desired acceptance scene because it visibly distinguishes merge behavior.

## 12. Optional graph pulse indication

Live wire highlighting is desirable but not required.

Before implementation, run a narrow Graph Toolkit Editor API spike to
determine whether a live Editor can:

- observe graph runtime values without holding graph execution in the Editor
  layer;
- associate runtime operation IDs with Editor wire/node instances;
- safely request a visual refresh during Play Mode;
- revert the highlight after a bounded duration.

If supported without a parallel execution/debug graph, pulse the source or
envelope node and connected wire for a short editor-only interval. A simpler
node-local counter or colour pulse is acceptable.

If this requires polling Unity objects across runtime/editor boundaries,
unsupported UI automation, or a second evaluator, defer it. Functional
envelope output and diagnostics always take priority.

## 13. Testing

### Runtime EditMode

- ADSR attack, decay, sustain, and release samples match reference values.
- Zero attack, decay, sustain hold, or release behaves without division by
  zero.
- Custom curve samples interpolate deterministically.
- custom duration scales the sampled shape;
- `Max` selects the strongest active voice at every sample;
- `Add` sums all active scaled voice values;
- scaling `None`, `Strength`, and `Magnitude` capture the correct trigger-time
  value;
- a pulse active without `Started` does not create a voice;
- repeated `Started` values trigger only according to source frame semantics;
- active voices expire and are reused;
- capacity overflow follows the selected replacement policy;
- negative, non-finite, or malformed options fail visibly;
- no pulse state leaks between independent graph executors.

### Compiler and graph tests

- the pulse input and continuous output compile to the intended types;
- incompatible continuous input is rejected;
- ADSR options compile to bounded runtime parameters;
- custom curves compile into runtime sample arrays with no
  `UnityEngine.AnimationCurve` in the runtime graph path;
- graph edit/import updates curve samples;
- output routes to an `IControlSlotTarget` float slot.

### Timeline and XAS PlayMode

- isolated fixture events produce exactly one envelope;
- close events retain independent voices;
- `Max` and `Add` produce visibly and numerically different overlap values;
- `Strength` and `Magnitude` scaling produce distinct expected outputs;
- forward Timeline playback drives `TransformHeightControlSlot`;
- reverse seek, jump seek, and loop clear stale voices;
- stop, disable, PlayableGraph rebuild, and scene reload leave no active voice;
- repeated playback produces the same envelope output for the same Timeline
  time.

### Performance and lifecycle

- warmed envelope evaluation allocates zero managed bytes;
- no allocation occurs on voice expiry, retrigger, or stealing;
- state storage fits the declared per-node voice budget;
- one graph with the documented route/node count remains within the 120 Hz
  CPU budget;
- target disable and graph replacement release no Unity objects or GPU
  resources.

## 14. Performance and memory plan

Phase 4 budget for the completion scene:

- 120 Hz target evaluation;
- two envelope nodes or up to four routes for comparison;
- up to 16 voices per envelope node;
- ADSR: fixed scalar voice state only;
- custom curve: up to 64 runtime samples per authored shape preset;
- zero managed allocation after graph/target warm-up;
- no per-frame array, list, iterator, or curve-object creation;
- no `AnimationCurve` evaluation on the runtime hot path;
- no full XAS file materialization.

Measure:

- per-evaluation CPU time and 99th percentile;
- worst-case voice evaluation cost;
- compiled graph bytes for curve samples;
- voice-state bytes per node;
- active, expired, and stolen voice counts;
- managed allocation during a trigger-heavy fixture;
- XAS reader/cache behavior inherited from Phase 1.

## 15. Milestones

### M1 - Runtime envelope semantics

- Add `PulseEnvelope` operation and fixed voice state.
- Implement ADSR evaluation.
- Implement `Max` and `Add`.
- Implement scaling by strength and magnitude.
- Add deterministic reset and voice-stealing behavior.

**Gate:** EditMode reference tests produce the expected isolated and
overlapping float outputs with zero steady-state allocations.

### M2 - Graph node and importer

- Add the `Pulse Envelope` authoring node.
- Compile node options and state requirements.
- Validate pulse input and float output.
- Preserve existing `PulseDecay` graphs.

**Gate:** a saved graph imports to an Editor-independent runtime asset and
executes its configured envelope node.

### M3 - Custom curve authoring

- Run the Graph Toolkit curve-option feasibility spike.
- Add direct node curve editing or the narrow ScriptableObject fallback.
- Bake bounded normalized samples into the compiled graph.
- Test edit/reimport and deterministic interpolation.

**Gate:** a custom curve survives save/reload, remains graph-configurable, and
requires no runtime `AnimationCurve` evaluation.

### M4 - Generated XAS fixture

- Add the deterministic XAS pulse fixture builder.
- Create the `XasAnalysisAsset`.
- Verify event strength, magnitude, count, and timestamps through the
  existing reader/provider path.
- Confirm isolated and overlapping event spacing.

**Gate:** the fixture opens with the production XAS reader and produces the
documented event sequence.

### M5 - Cube-height comparison scene

- Generate the graph, Timeline, target, routes, and scene.
- Route `Max` and `Add` variants to separate cube-height slots.
- Add simple functional UI Toolkit component diagnostics.
- Verify visual behavior for isolated, close, and stacked pulses.

**Gate:** the generated XAS Timeline visibly controls cube height and
distinguishes overlap strategies.

### M6 - Hardening and optional editor indication

- Add seek, loop, disable, rebuild, invalid-data, and allocation coverage.
- Publish timing/state/memory results.
- Run Control Signals Phases 1-4 and Reactive Geometry regression suites.
- Perform the optional live graph indication spike; defer it if unsupported.

**Gate:** required runtime and scene acceptance criteria pass; graph
indication is either narrowly implemented or documented as deferred with a
reproducible API limitation.

## 16. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Arbitrary Graph Toolkit curve options do not persist on Unity 6000.6 | graph-node `PulseEnvelopeShape` ScriptableObject fallback; retain graph-visible configuration |
| Runtime frame rate changes envelope timing | use absolute Timeline time relative to each trigger |
| Overlapping pulses exhaust fixed voices | configurable bounded cap with explicit oldest-voice stealing and diagnostics |
| `Add` creates values outside the consumer range | never silently clamp; route through explicit `Clamp`/`Remap` |
| A seek retains a stale release tail | clear all envelope voices on discontinuity and document no history reconstruction |
| A pulse is retriggered every frame | create voices only from the upstream `Started` lane |
| Strength and magnitude units differ by provider | profile metadata documents normalisation; phase uses captured raw normalized values without changing provider semantics |
| Custom curve key count causes asset/runtime growth | bake a bounded sample preset into compiled graph data |
| Floating-point order changes `Add` output | evaluate voices in deterministic active-age order |
| Graph debug highlighting requires a second evaluator | keep visualization optional and Editor-only; do not duplicate runtime evaluation |
| Pulse events fall between low-rate Timeline samples | fixture spacing and reader event query semantics are verified at the supported evaluation rate |

## 17. Definition of done

Control Signals Phase 4 is complete when:

1. pulse input produces a continuous float envelope;
2. ADSR and graph-authored custom curve modes work;
3. custom curves persist and are baked to bounded runtime samples;
4. `Max` and `Add` merge active voices with documented behavior;
5. strength and magnitude can independently scale trigger envelopes or be
   ignored;
6. retrigger and close pulse events retain independent bounded voices;
7. seek, loop, stop, disable, and graph rebuild clear or reset voice state
   explicitly;
8. warmed envelope evaluation and retrigger paths allocate zero managed bytes;
9. the generated XAS fixture contains the documented isolated and overlapping
   events;
10. the generated scene routes the resulting float to cube height through
    `TransformHeightControlSlot`;
11. importer, runtime, Timeline, and lifecycle tests pass;
12. performance, state, and curve-memory limits are documented;
13. optional wire/node highlighting is implemented only if the Graph Toolkit
    spike proves it is safe and narrow.
