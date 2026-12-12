# Control Signals Phases 1–4: Code Review

Review of the code built for the Phase 1–4 plans in this folder. Reviewed at
commit `306ee94` ("First draft phase 4 implementation") on `dev`.

The implementation is not in `ReactiveGeometry/AgentScripts`, which is empty.
It is in these embedded packages and editor scripts:

| Area | Location |
| --- | --- |
| Core runtime (frames, graph, executor, target, routing, bank) | `ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core` |
| Graph Toolkit nodes and importer | `ReactiveGeometry/Packages/com.sonosthesia.signals/Editor` |
| XAS Timeline bridge | `ReactiveGeometry/Packages/com.sonosthesia.signals.xas` |
| XAS reader | `ReactiveGeometry/Packages/com.sonosthesia.xas` |
| Manual track and cube-height slot | `ReactiveGeometry/Packages/com.sonosthesia.signals.timeline` |
| Demo builders and the Phase 4 XAS writer | `ReactiveGeometry/Assets/Editor` |

Method: static reading of the code against the plans. Nothing was compiled
or run, and no tests were executed. Each finding below says how it was checked.

## Summary

The overall structure follows the plans. The core package has no XAS,
Timeline or geometry dependency, and the importer compiles graphs to a flat
runtime asset. The executor uses fixed buffers, and the Phase 4 envelope node
implements ADSR and custom-curve modes, Max/Add merge and voice stealing.

The main problems are in the edges between systems rather than in the core
maths:

1. Some Timeline frames give stateful nodes a negative or zero `DeltaTime`,
   and some nodes then drift (Slew, Pulse Decay, Delay).
2. Clip gain has no effect on XAS continuous values.
3. A `ControlSignalTarget` with a `ParameterBank` throws every frame when no
   graph is assigned. With a graph assigned, it allocates every frame and can
   switch time base silently.
4. Some features the plans describe as done are only partly there: Phase 4
   Inspector diagnostics, graph node markers, curve validation and lifecycle
   tests.

## Findings

Findings are ranked by severity:

- **Bug:** wrong behaviour that users will hit.
- **Gap:** a plan requirement that is missing or only partly done.
- **Nit:** a smaller quality issue.

### B1 — Reverse scrubbing and stationary frames corrupt Slew, Pulse Decay and Delay state (Bug)

`XasTrackMixerBehaviour` marks only the *first* reverse frame as
discontinuous ([XasTrack.cs:69-76](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasTrack.cs#L69-L76)).
Later reverse frames arrive with `Direction = Reverse`, `IsDiscontinuous =
false` and a negative `DeltaTime`. `ControlGraphExecutor` never reads
`Direction`, so stateful nodes integrate with a negative time step:

- **Slew** ([ControlGraphExecutor.cs:371-383](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlGraphExecutor.cs#L371-L383)):
  `maxDelta` becomes negative, so `Mathf.Clamp(x, -maxDelta, maxDelta)` has
  min > max. The output then rises by `|rate·dt|` every frame, whatever the
  input.
- **Pulse Decay** ([ControlGraphExecutor.cs:437-442](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlGraphExecutor.cs#L437-L442)):
  `state - rate·dt` grows without bound while scrubbing backwards.
- **Delay** ([ControlGraphExecutor.cs:385-406](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlGraphExecutor.cs#L385-L406)):
  the ring buffer advances on every evaluation, including reverse frames and
  stationary frames with `dt = 0`. With `dt = 0`, `delaySamples` jumps to
  `capacity - 1`, so the delay length changes while the Timeline is paused or
  being redrawn.

Low Pass and Attack/Release only hold their value, because `Mathf.Lerp`
clamps a negative alpha.

The same thing happens after a reverse → stationary → forward sequence. The
direction check only compares against the immediately previous frame, so it
does not see the direction change.

**Plan reference:** Phase 1 §7 "Frame direction and discontinuity" and §10
"Stateful filter semantics" ("resume integration from the next forward
frame").

**Fix:** in `Evaluate`, treat any frame whose direction is not `Forward` as a
hold for integrating nodes: skip the state update, or reset as for a
discontinuity. In the mixers, remember the last *non-stationary* direction so
that reverse → pause → forward is reported as a discontinuity.

**How checked:** traced by reading the code. No test covers reverse scrubbing
(searching the tests for `Reverse` finds nothing).

### B2 — XAS clip gain is cancelled out for continuous values (Bug)

[XasTrack.cs:95](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasTrack.cs#L95)
folds `behaviour.Gain` into the blend weight. `XasSignalBlend` then
normalises by the summed weight
([XasSignalBlend.cs:36-49](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasSignalBlend.cs#L36-L49)).
For a single clip, `Σ(v·w·g) / Σ(w·g) = v`, so a gain of 0.5 has no effect.
Gain only changes the relative weights of overlapping clips and the pulse
strengths. A gain of `0` makes the channel *unavailable* rather than zero.

**Fix:** use the Timeline weight for normalisation and multiply the value by
gain: `sums += v·g·w; weights += w`.

### B3 — `ControlSignalTarget` with a ParameterBank and no graph throws every frame (Bug)

`Rebuild()` returns early when `graph == null` and never allocates the input
arrays. `LateUpdate` then calls `BeginPendingFrame`, which runs
`Array.Clear(_continuousInput, …)` on `null`
([ControlSignalTarget.cs:110-127](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L110-L127),
[:166-179](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L166-L179)).
The component is `[ExecuteAlways]`, so this also floods the console in Edit
Mode. It happens whenever someone adds a bank before assigning a graph, or
clears the graph field.

**Fix:** return early from `LateUpdate` and `EvaluatePendingFrame` when
`graph == null`, or always allocate empty arrays.

### B4 — ParameterBank path allocates every frame and hashes strings in the hot path (Bug)

`ApplyParameterBank` builds `$"channel{channel:00}"` for all 16 channels on
every `LateUpdate`, and hashes each binding's `SignalName` every frame
([ControlSignalTarget.cs:181-216](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L181-L216)).
That is 16 managed strings per frame per target. It breaks Overview §3
principle 8 ("no steady-state managed allocation") and Phase 1 §9 ("no …
string comparison … in evaluation").

The existing zero-allocation tests cover only `ControlGraphExecutor` and
`XasReader`, never the target. That is why they did not catch this.

**Fix:** resolve channel → profile index once in `Rebuild()`. Store it in an
`int[ChannelCount + 1]`, with explicit bindings taking precedence. Add a
warmed-allocation test that drives the target through `LateUpdate` or
`EvaluatePendingFrame` with a bank attached.

### B5 — Bank-only frames silently switch the time base (Bug)

When a `ParameterBank` is present and no provider submitted this frame,
`LateUpdate` uses `Time.timeAsDouble` as `TimelineTime`, with
`Direction = Forward` and *no discontinuity*
([ControlSignalTarget.cs:117-123](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L117-L123)).
In a hybrid XAS + bank setup, pausing the director stops XAS submissions, so
the target jumps from Timeline time (for example 3.5 s) to game time (for
example 120 s).

Time-based nodes all depend on this value. Pulse envelopes expire their
voices, oscillators and Brownian motion jump, and on resume time jumps back
without a discontinuity flag. The same frame also clears every XAS input to
unavailable.

This also contradicts Phase 4 §8 "Pause": a paused Timeline should keep
reporting the same time.

**Fix:** once any provider has submitted, keep reporting the last provider
time and set `DeltaTime = 0` on bank-only frames. Alternatively, flag the
first bank-only frame after provider frames as discontinuous.

### B6 — Pulse strength and magnitude are not paired with the event that started (Bug, real XAS data)

In `XasControlSignalProvider.TrySample`
([XasControlSignalProvider.cs:98-114](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasControlSignalProvider.cs#L98-L114)):

- the *active* branch takes the maximum strength but overwrites magnitude
  with whichever overlapping event came last;
- the *started* branch keeps the larger strength.

When a weak event starts while a stronger, longer event is still active, the
frame reports the strong event's strength with `Started = 1`. A Phase 4
envelope set to `Scale: Strength` therefore records the wrong trigger scale.
`Scale: Magnitude` can also record a magnitude from a different event than
the strength.

The Phase 4 fixture does not show this because all its events have zero
duration ([PulseEnvelopeXasWriter.cs:153](../../../ReactiveGeometry/Assets/Editor/PulseEnvelopeXasWriter.cs#L153)).
Real analysis files have event durations, so they will.

**Fix:** keep the started event's strength and magnitude in their own lanes
(for example `StartedStrength` and `StartedMagnitude`). Phase 4 §4 says to
capture the trigger-time value. At minimum, always update magnitude together
with the strength that won.

### B7 — Pulses at the first evaluated frame are never triggered (Bug, minor)

The first mixer frame is always discontinuous (`_previousTime` is NaN), and
start detection is turned off on discontinuous frames
([XasTrack.cs:69](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasTrack.cs#L69),
[:90](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasTrack.cs#L90)).
`XasPlayableBehaviour.Sample` also sets `previous = sourceTime` on its first
sample. As a result:

- an event at clip start or Timeline `t = 0` never produces `Started`;
- after a loop wrap, any event inside the first frame is lost.

Phase 4 §8 allows a voice to start "if the first evaluation at the new time
explicitly reports a pulse started at that time", but the code never does.
Use an inclusive `StartSeconds == time` check on discontinuous frames.

### G1 — Phase 4 Inspector diagnostics are incomplete and depend on graph shape (Gap)

`TryGetPulseEnvelopeDebug` only reports on an output whose operation *is*
the envelope node
([ControlGraphExecutor.cs:109-140](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlGraphExecutor.cs#L109-L140)).
The graph in Phase 4 §11 is `Pulse Envelope → Clamp/Remap → Float Output`.
With that graph the Inspector shows nothing. The demo builder avoids this by
skipping the Clamp/Remap step
([Phase4PulseEnvelopeDemoBuilder.cs:172-177](../../../ReactiveGeometry/Assets/Editor/Phase4PulseEnvelopeDemoBuilder.cs#L172-L177)).

The plan's list of diagnostics is also only partly implemented:

| Required by Phase 4 §11 | Status |
| --- | --- |
| Active voices, stolen count, merged output | Present |
| Last trigger time | Derived from *active* voices only, so it resets to `-1` once voices expire |
| Last strength / magnitude | Missing |
| Overlap strategy and scale source | Missing |
| Last discontinuity/reset reason | Missing |

"Implementation status" in Phase 4 currently describes this as done.

**Fix:** enumerate every `PulseEnvelope` operation, not only the outputs.
Store the last trigger time, scale, and reset reason in the per-operation
debug arrays.

### G2 — Validation errors are not shown as graph node markers (Gap)

`ControlGraphCompileException` carries the node in `Context`, but the
importer only calls `context.LogImportError`
([ControlSignalGraphImporter.cs:56-60](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalGraphImporter.cs#L56-L60)).
`ControlSignalGraph.OnGraphChanged` checks only for missing outputs, empty
names and unconnected required inputs
([ControlSignalGraph.cs:21-43](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalGraph.cs#L21-L43)).
Invalid ADSR values, type mismatches, cycles and missing shapes therefore
appear only in the console, with no node marker.

A graph with no output node returns from the importer silently, with no
error and no asset
([ControlSignalGraphImporter.cs:32-33](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalGraphImporter.cs#L32-L33)).

**Plan references:** Phase 1 §11 and Phase 4 §9 ("the graph importer emits
normal node markers for invalid options").

**Fix:** run `ControlSignalGraphCompiler` inside `OnGraphChanged`, and report
the exception's `Context` through `logger.LogError(message, node)`.

### G3 — Pulse Envelope options are clamped silently instead of validated (Gap)

- `Maximum Voices` is clamped to 1..64 instead of rejected when out of range
  ([ControlSignalNodes.cs:690-693](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L690-L693),
  and also at `FloatStateCount`).
- There is no check of the total voice budget across the whole graph
  (Phase 4 §9).
- Negative curve samples are accepted
  ([ControlSignalNodes.cs:728-740](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L728-L740)).
  Phase 4 §6 says they should be rejected, or clamped where the node's policy
  allows it. Neither happens.
- ADSR values are validated even in Custom mode, so a stray invalid ADSR
  field blocks a valid custom-curve node. This is a minor usability issue.

### G4 — Phase 4 test coverage is below the plan (Gap)

`PulseEnvelopeExecutorTests` has 7 tests. Phase 4 §13 asks for tests that are
not there:

- capacity overflow and voice stealing (searching the tests for `steal` or
  `Stolen` finds nothing);
- ADSR with zero-length attack, decay or release segments;
- `Strength` scaling, as distinct from `Magnitude`;
- voice expiry and reuse;
- "no pulse state leaks between executors";
- the Timeline/PlayMode lifecycle cases: reverse seek, jump seek, loop,
  stop, disable, rebuild, and repeated-playback determinism.

The phase's Definition of Done items 7 and 11 depend on these tests. B1, B5
and B7 would have been caught by the Timeline lifecycle tests.

### G5 — Delay is a frame ring buffer, not the exact time delay in the plan (Gap, Phase 1)

Phase 1 §10 specifies `output(t) = upstream(t − delay)`, exact on seek for a
stateless upstream. The implementation is a 256-sample ring buffer indexed by
`delay / currentDeltaTime`. As a result:

- the effective delay changes with frame rate;
- after a seek the buffer is filled with the current value, not the value
  from `t − delay`;
- at 120 Hz, delays over about 2.1 s are silently truncated.

The rule that a delay may not feed from a stateful upstream (Phase 1 §11) is
not enforced either.

Two smaller details in the same code: the integer state slot is passed
through `InputB`
([ControlSignalNodes.cs:608-609](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L608-L609)),
and the executor reads it with `Mathf.Max(InputB, 0)`. Any older Delay
operation with `InputB = -1` would therefore share slot 0. Use a dedicated
field such as `IntegerStateOffset`.

Either implement the planned semantics or change the plan to describe the
frame ring buffer.

### G6 — XAS reader per clip, not per source; errors logged every frame (Gap, Phase 1)

Each `XasPlayableBehaviour` creates its own `XasControlSignalProvider`, and
so its own `XasReader`
([XasPlayableAsset.cs:82](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasPlayableAsset.cs#L82)).
Phase 1 §6 asks for one reader per XAS asset per playback context.

When sampling fails, `Debug.LogError` runs on every frame
([XasPlayableAsset.cs:104-108](../../../ReactiveGeometry/Packages/com.sonosthesia.signals.xas/Runtime/XasPlayableAsset.cs#L104-L108)),
and the string it builds allocates. Phase 1 asks for errors to be reported
through the provider interface. Log once per behaviour and latch a failed
state.

The mixer also does not report a discontinuity when the clip selection
changes, which Phase 1 §7 requires.

### N1 — Nits

- **Nested node classes.** `SlewNode` and `ThresholdNode` are nested inside
  `AttackReleaseNode`; `PulseMergeNode` and `SampleAndHoldNode` are nested
  inside `PulseDecayNode`
  ([ControlSignalNodes.cs:495](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L495),
  [:527](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L527),
  [:784](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L784),
  [:798](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Editor/Graph/ControlSignalNodes.cs#L798)).
  This looks like an editing accident. Move them to the top level. Their
  type names are serialized into `.controlgraph` files, so check how Graph
  Toolkit handles the rename and migrate existing graphs before moving them.
- **Route bias on pulses.** Bias is added to pulse strength and magnitude
  ([ControlSignalTarget.cs:516-519](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L516-L519)),
  so an idle pulse slot receives a non-zero strength.
- **Negative route gain is blocked.** `[Min(0)]` and the clamp in
  `ControlRouteBinding.Configure` mean a route cannot invert a value.
  Document this, or allow negative gain.
- **Duplicated line.** `ResetEvaluationState` sets
  `_hasPendingProviderFrame = false` twice
  ([ControlSignalTarget.cs:104-105](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlSignalTarget.cs#L104-L105)).
- **Float trigger times.** Envelope trigger times are stored as `float` in
  `_states`
  ([ControlGraphExecutor.cs:485](../../../ReactiveGeometry/Packages/com.sonosthesia.signals/Runtime/Core/ControlGraphExecutor.cs#L485)).
  This is fine for short Timelines, but precision drops past about an hour.
  Phase 4 §4 chose absolute time specifically to avoid drift.
- **Add-mode order.** Add-mode voices are summed in slot order, not voice-age
  order (Phase 4 §16). The result is deterministic for a given input history,
  but it does not match the plan's wording.
- **Per-operation memory.** Every `ControlOperation` serializes a
  `GradientRuntimeData`, a `PulseEnvelopeRuntimeData` and a `Color[]`. Unity
  creates the class fields as non-null on load, so every operation carries
  both objects. `GetOperation` also copies a struct of over 100 bytes for
  each operation on each evaluation. Consider separate side tables indexed
  by operation.
- **Fallback state size.** The `CompiledControlGraph.Configure` fallback sets
  `StateComponentCount = 1` for `PulseEnvelope`. That gives
  `Mathf.Clamp(voices, 1, 0) = 0` voices, so the node does nothing. Only
  hand-built operations reach this path, but the fallback should be
  `2 × MaximumVoices`.
- **Hand-written XAS format.** `PulseEnvelopeXasWriter` writes the XAS binary
  layout by hand, which Phase 4 §10 advises against.
  `PulseEnvelopeXasFixtureTests` checks it against the reader, which reduces
  the risk. It also truncates `time * 48000` from `float`, so `7.10` becomes
  tick `340799`; round instead.
- **Dead code in the runtime assembly.** The rejected Phase 3 prototypes
  under `com.sonosthesia.signals.timeline/Runtime/Rejected` are still
  compiled into it. Move them to a sample or delete them.
- **Cached Timeline target.** `XasTrackMixerBehaviour` caches `_target` with
  `??=` and never refreshes it if the track binding changes while the graph
  is alive.

## What looks good

- Dependency direction matches the plan. `Sonosthesia.Signals.Runtime`
  references no XAS, Timeline or GraphToolkit assembly.
- Typed route checking happens once in `Rebuild()`, with clear errors.
- Each Unity frame evaluates at most once, and provider frames are merged
  into one.
- The envelope runtime has no managed objects in its loop. The custom curve
  is baked to 64 samples, and the importer registers a dependency on the
  shape asset so edits trigger a reimport.
- Envelope timing uses absolute `TimelineTime`, so results do not depend on
  frame rate during forward playback.
- The two-cube Max/Add comparison scene is generated by code and can be
  reproduced.

## Suggested order of work

1. B3 and B4: crash and per-frame allocation in the target; small fixes.
2. B1 and B5: time step and time base; together with the G4 lifecycle tests.
3. B2: clip gain.
4. B6 and B7: pulse trigger fidelity, before Phase 4 is run against real
   analysis files.
5. G1 and G2: authoring diagnostics.
6. G3, G5, G6 and the nits.
