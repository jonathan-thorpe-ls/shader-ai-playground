# Phase 9 - Timeline Control Curve Authoring

## Status

Planning and experimentation phase for
[GPU Audio-Reactive Procedural Geometry Framework](../ProceduralGeometryFramework.md).

Phase 8 established typed control graphs, XAS/provider Timeline ingestion and
typed routing. Its `ManualControlTrack` experiment also established an
authoring limitation: one serializable `template.value` per clip is usable in
the native Timeline Curves View, but the resulting clip-per-variable workflow
is not acceptable as the framework's general manual-control authoring surface.

No implementation in this phase should be considered final. The purpose is to
build several small, isolated prototypes, compare them under the same
acceptance tests and select or combine the smallest supported approach.

## Implementation status

The source-side candidate set is implemented under
`Sonosthesia.Signals.Timeline.Experimental`:

- candidate A remains the existing `ManualControlTrack` baseline;
- candidate B adds `FixedControlCurveTrack`, a serializable 16-channel
  `PlayableBehaviour` template, stable channel bindings, overlap normalization
  and direct `ControlSignalTarget` submission. On Unity 6000.6.9f1 its real
  AnimationClip binding serializes and reloads, but Play Mode evaluates the
  template defaults instead of the authored curves, so the approach is
  rejected;
- candidates C/D add `ControlCurveParameterBank`, an `AnimationTrack`-compatible
  serializable parameter component, optional direct submission and the
  `ControlCurveParameterTrack` coordinator. The direct component path applies
  the authored curves correctly. The coordinator reads values one frame behind
  the animation graph and is rejected as a default design;
- candidate E adds the direct `AnimationCurveControlTrack` negative control.

The selected support classes (`ControlCurveBinding`, `ControlCurveRuntime`,
`ControlCurveValues` and `ControlCurveParameterBank`) now live directly in the
Timeline package `Runtime` folder. Rejected candidate classes are isolated in
`Runtime/Rejected`; their namespace remains unchanged to preserve Unity asset
serialization during the comparison.

Automated EditMode coverage verifies 16 serializable fields, an actual
`template.values.channel15` AnimationClip binding, save/reimport, duplicate
binding validation, unavailable signals, default mapping and weighted
normalization. Automated PlayMode coverage verifies fixed-track delivery and
the 16-channel parameter-bank path through `ControlSignalTarget`.

The recommended direction is candidate C: a dedicated `AnimationTrack` bound
to a flat, 16-field `ControlCurveParameterBank`, with
`OnDidApplyAnimationProperties` submitting the sampled fields to
`ControlSignalTarget`. This preserves native Timeline curves, stable field
binding identity, Edit Mode scrubbing and the existing target/graph contract.
Nested `values.channelNN` properties were also tested and rejected: Unity
applied defaults rather than the authored curves for both custom playables and
the component animation bank.

An interactive Unity editor check remains for final visual polish: confirm
the labels in Timeline's Curves View and manually exercise keyframe/tangent
edits and clip operations. The generated Phase 9 comparison scene is available
from `Assets/TestScenes/Phase9/Phase9-CurveAuthoringComparison.unity`.

A functional demo scene is also available at
`Assets/TestScenes/Phase9/Phase9-CubeHeights.unity`. Four native
`AnimationTrack` curves feed `ControlCurveParameterBank`, pass through remap
and smoothstep graph operations, and route to generic
`TransformHeightControlSlot` components on cubes. The slots update Y scale
while preserving the transform's grounded bottom edge.

## 1. Objective

Find a Timeline control-curve authoring model which:

1. uses Unity's native curve editor, keyframe editing and tangent editing;
2. supports several named continuous variables in one authoring unit;
3. routes every evaluated value to `ControlSignalTarget`;
4. remains understandable to a technical Unity user;
5. survives scene, Timeline and asset save/reload;
6. supports Edit Mode scrubbing and Play Mode evaluation;
7. has defined overlap, extrapolation, mute and clip-duration behavior;
8. does not make `ControlSignalTarget` depend on Timeline or a specific
   authoring model.

The downstream target is fixed for every experiment. Only the Timeline
source-side `TrackAsset`, `PlayableAsset`, `PlayableBehaviour`, bridge
component and serialized metadata may vary.

## 2. Scope

Phase 9 may add experimental classes under an explicitly experimental
namespace, for example `Sonosthesia.Signals.Timeline.Experimental`.

Experiments may use:

- different Timeline track and playable compositions;
- an `AnimationTrack` bound to a dedicated `MonoBehaviour`;
- a custom `TrackAsset`, `PlayableAsset` and `PlayableBehaviour`;
- a `MonoBehaviour` subclass whose serialized fields describe the named
  variables or curve binding map;
- fixed-capacity serialized scalar fields;
- ordinary `AnimationClip` bindings;
- `AnimationClip.SetCurve` or Editor-generated clips;
- clip Inspector/creator tools which only configure supported bindings;
- a small bridge that reads animated values and submits a
  `ControlSignalFrame` to `ControlSignalTarget`.

Each experiment must bind or resolve to a `ControlSignalTarget`; alternate
runtime consumers, reflection-based property routing and geometry-specific
targets are out of scope. For `AnimationTrack` experiments, a bound parameter
`MonoBehaviour` is only the animation source. It is not the destination:
the track coordinator or bridge must submit its sampled values to
`ControlSignalTarget`.

## 3. Non-goals

Phase 9 does not:

- replace Unity's curve/keyframe editor;
- route arbitrary reflected component properties;
- permit arbitrary runtime object references as control signals;
- add procedural geometry consumers;
- implement XR/provider interaction;
- complete broad Phase 8 multi-provider aggregation unless an experiment
  proves it is required to test curve authoring correctly;
- commit to the experimental classes as the final public API;
- duplicate XAS controls or vector/color graph operations.

## 4. Fixed contracts

### Destination

Every experiment terminates at the same interface:

```text
Timeline experiment
    -> named continuous values + signal metadata
    -> ControlSignalFrame
    -> ControlSignalTarget.Process(...)
    -> existing compiled control graph and routes
```

No experiment may animate a consumer directly. Graph input names, signal IDs,
availability and existing output routing continue to be owned by the Phase
7/8 contracts.

### Binding metadata

An experimental binding entry records at minimum:

- display name;
- stable `ControlSignalId` name;
- source field/channel;
- default value;
- enabled state.

Append-only numeric indices or stable serialized fields should be preferred to
name-derived Unity property paths. User-facing names are metadata, not
animation binding identity.

### Evaluation

Evaluation must preserve the Timeline frame used to produce the values:

- timeline time;
- delta time;
- forward/reverse/stationary/discontinuous direction;
- active clip weight;
- availability for inactive or unbound variables.

The prototype may initially reject duplicate IDs across active bindings.
Cross-track same-name blending and provider aggregation remain a later
selection criterion rather than an assumption.

## 5. Candidate approaches

All candidates are required even if an early spike fails, so that the reason
for rejection is recorded with reproducible Unity 6000.6 evidence.

### A. Current clip-per-variable custom track (baseline)

Keep the existing `ManualControlBehaviour`/`ManualControlPlayableAsset`/
`ManualControlTrack` model as the baseline:

- one float serialized field per clip;
- one stable `template.value` binding;
- signal name stored on the clip asset;
- mixer blending and direct submission to `ControlSignalTarget`.

This approach is retained for comparison, not as the selected Phase 9
solution.

**Questions**

- How many clips are practical in one track?
- Can clip display names and inspectors make one-clip-per-variable usable?
- Is Curves View editing reliable under overlap, trim and extrapolation?
- Does per-clip organization offset the lack of multi-channel group editing?

### B. Fixed-field Behaviour/PlayableAsset bank

Create a custom `PlayableAsset` whose serializable `PlayableBehaviour`
template has a supported fixed bank of scalar fields, for example
`channel0` through `channel15`.

A serializable binding profile on the asset maps fields to signal names. Each
field may be enabled or disabled. The custom mixer:

1. reads the animated clone values;
2. resolves stable field-to-signal mappings once;
3. blends active clips;
4. submits one frame to `ControlSignalTarget`.

This directly tests whether several stable serialized properties can be
animated in one clip without list-element binding paths.

**Questions**

- Does Timeline expose all fixed fields in Curves View?
- Can disabled fields stay out of the authoring UI?
- Is 8, 16 or 32 fields an appropriate documented ceiling?
- Does selecting a clip show the channel names or only C# field names?
- Can clip editor metadata rename signals without breaking curves?

### C. AnimationTrack on a generated parameter component

Create a `MonoBehaviour` subclass specifically for a control-curve bank. Its
serialized float fields are the animation surface; serialized entries map
those fields to names. Unity's `AnimationTrack` binds an `AnimationClip` to
that component, and a bridge component or track adapter submits sampled values
to a `ControlSignalTarget`.

Candidate layouts:

- hand-authored fixed fields;
- editor-generated subclass fields;
- one fixed field bank with a general binding component;
- a component subclass tailored by tests to a small known profile.

Generated component source is an editor authoring convenience only. Runtime
playback must not require compilation or reflection.

The experiment must state precisely which object is the Timeline AnimationTrack
binding and how its evaluated values reach the fixed `ControlSignalTarget`.
It must not bypass the target by animating graph outputs or consumer slots.

**Questions**

- Does `AnimationTrack` expose the needed curve editor without unwanted
  humanoid, avatar, transform or masking semantics?
- Is a generated clip with only scalar bindings practical?
- Does Timeline evaluate and submit the component values reliably in Edit Mode?
- Can Timeline clip weights/blends be read without a second frame delay?
- Does this require one bound component instance per target/profile?

### D. Custom track plus external MonoBehaviour animation bank

Create a dedicated `MonoBehaviour` source bank with serializable fields and
signal metadata, then use a small custom Timeline track that references or
resolves the bank and submits its current values to `ControlSignalTarget`.
The fields may be animated using an `AnimationTrack`; the custom track
coordinates provider submission and target timing.

This is different from C because the custom track, rather than an arbitrary
`MonoBehaviour` update method, owns `ControlSignalFrame` construction. The
target remains `ControlSignalTarget`.

**Questions**

- Can both tracks share a deterministic evaluation order?
- Is a second track visible and understandable to authors?
- Can the control track submit during the same Timeline evaluation rather
  than one frame later?
- Does this provide enough benefit over C to justify the extra authoring and
  lifecycle complexity?

### E. Evaluated `AnimationCurve` assets (negative-control spike)

Store one or more `AnimationCurve` objects on a custom `PlayableAsset` and
evaluate them directly from local clip time in a `PlayableBehaviour`.

This spike validates the fallback if no supported Timeline curve UI can show
the curves. It is not expected to satisfy the Phase 9 goal because
`AnimationCurve` serialization and custom inspectors may not expose Timeline's
Curves View.

It may still inform a data-import/export format or a non-Timeline fallback,
but cannot pass the primary acceptance gate unless Unity exposes its native
curve editor for the serialized curves through a supported path.

## 6. Shared prototype harness

Each approach must be exercised in a small generic test fixture without
procedural geometry:

- `ControlSignalTarget` with a compiled identity graph;
- a route or test sink that records float outputs;
- at least four signal names, including renamed and reordered metadata;
- two clips that overlap for one signal;
- one muted/inactive clip;
- a Timeline seek before, during and after each clip;
- play, pause, reverse scrub and director rebuild;
- save/reload of the Timeline and scene.

The harness must not encode assumptions about a particular candidate. It
records the following:

```text
signal name
timeline time
effective clip weight
evaluated value
availability
direction/discontinuity
target evaluation count
managed allocations
```

## 7. Authoring acceptance criteria

A candidate passes only if:

1. at least eight named values can be edited from one clip or one clearly
   grouped authoring unit;
2. the user can add, move and delete keyframes and edit tangents with Unity's
   curve editor;
3. signal names and display order are understandable without inspecting
   serialized `template.*` property paths;
4. renaming a signal does not invalidate its curve;
5. saving, closing and reopening the project preserves values, curves and
   mappings;
6. Edit Mode scrubbing updates `ControlSignalTarget`;
7. overlap blending is normalized and deterministic;
8. muted tracks/clips report unavailable rather than stale values;
9. reverse scrubbing uses Timeline semantics rather than replaying runtime
   history;
10. stopping/rebuilding the playable graph does not retain stale values;
11. missing mappings or duplicate IDs produce visible validation errors;
12. warmed evaluation has bounded allocations and no per-signal reflection;
13. no candidate changes the graph package's dependency direction.

Criterion 10 in the previous list depends on target frame completion; if a
prototype cannot observe all active providers safely, record that as a
separate selection risk rather than silently implementing last-submission
behavior.

## 8. Selection matrix

Score each prototype after evidence is captured:

| Criterion | Weight |
| --- | ---: |
| Native Curve/Timeline editor quality | 25 |
| Multiple named variables per authoring unit | 15 |
| Stable serialization and rename safety | 15 |
| Correct Timeline sampling/blending semantics | 15 |
| Low authoring complexity | 10 |
| Runtime allocation and lookup cost | 10 |
| Implementation/maintenance risk | 10 |

No candidate with a failing native-editor, save/reload, target-routing or
deterministic-scrubbing criterion may be selected, regardless of total score.

Provisional selection:

| Candidate | Result |
| --- | --- |
| A. clip-per-variable custom track | Usable baseline, rejected for authoring ergonomics |
| B. fixed-field custom playable bank | Rejected: serialized curves evaluate template defaults on Unity 6000.6.9f1 |
| C. `AnimationTrack` + parameter `MonoBehaviour` | Selected: native curves evaluate correctly and submit after animation application |
| D. `AnimationTrack` + coordinator track | Rejected: coordinator observes the previous animation frame |
| E. direct `AnimationCurve` evaluation | Auxiliary fallback only; does not provide Timeline Curves View authoring |

The expected output is not necessarily one class set. A successful result may
combine a Timeline-supported animation source, a generated binding profile and
a small custom mixer/bridge. The preferred solution is the one with the least
custom Timeline behavior.

## 9. Implementation sequence

### M1 - Baseline and harness

- preserve the existing Phase 8 `ManualControlTrack` as candidate A;
- add the candidate-neutral identity graph, sink and Timeline fixture;
- define editor screenshots/checklists for the native curve UI;
- establish save/reload, seek and overlap baseline measurements.

**Gate:** the same harness can run candidate A and at least one other
candidate with only fixture configuration changes.

**Implementation:** shared runtime, fixed-track fixture and parameter-bank
fixture are implemented. The automated suite shares the same target/identity
graph contracts and records save/reload, routing and availability behavior.

### M2 - Fixed-field custom playable spike

- implement a disposable fixed-field behaviour/asset prototype;
- test 8 and 16 fields through Timeline's supported serialized-property path;
- record field display, clip binding and reload behavior;
- compare one-clip versus clip-per-variable authoring.

**Gate:** either several fields pass native Curves View editing and reload
tests, or a reproducible failure report rejects the approach.

**Implementation:** a flattened 16-field template is implemented and its
actual animation binding survives save/import. Live Unity 6000.6.9f1 Play Mode
shows the binding evaluates template defaults instead of curve values, so
candidate B is rejected despite passing serialization tests.

### M3 - AnimationTrack component spikes

- implement the smallest fixed-field `MonoBehaviour` control-curve bank;
- bind a scalar-only AnimationClip through `AnimationTrack`;
- test direct and custom-track-assisted submission to `ControlSignalTarget`;
- measure same-frame visibility and Edit Mode behavior.

**Gate:** the component/clip path either drives a target correctly or records
the exact lifecycle/evaluation limitation that prevents adoption.

**Implementation:** the serializable parameter component, direct submission
path and custom coordinator track are implemented. Live Play Mode shows the
direct `OnDidApplyAnimationProperties` path evaluates current curves, while
the coordinator observes the previous animation frame. Candidate C is
recommended and candidate D is retained only as ordering evidence.

### M4 - Direct AnimationCurve fallback

- spike direct `AnimationCurve` evaluation with a custom asset;
- verify serialization and available editors;
- classify it as primary candidate, auxiliary import format or rejected
  fallback.

**Gate:** no fallback is accepted solely because it is easy to implement.

**Implementation:** the direct curve evaluator is implemented as an automated
negative-control/runtime fallback and is not selected for native Timeline
authoring.

### M5 - Selection and implementation decision

- complete the scoring matrix with captured evidence;
- identify rejected code for removal;
- define the selected public authoring model;
- specify any narrowly required changes to `ControlSignalTarget`;
- split implementation-ready work into a future phase;
- update examples and Phase 8 status to reference the decision.

**Gate:** one evidence-backed model is recommended, including explicit
rejected alternatives and known Unity-version constraints.

**Status:** candidate C is selected based on Unity 6000.6.9f1 live evidence.
Final interactive Curves View polish and the removal of rejected experimental
classes are the remaining cleanup work.

## 10. Testing

### Edit Mode

- serialized binding survives `AssetDatabase` save/import;
- fixed field/property paths are stable;
- duplicate and missing signal names fail visibly;
- clip configuration creates no invalid AnimationClip bindings;
- graph profile compatibility is validated by stable IDs.

### Play Mode

- each candidate writes the expected values to `ControlSignalTarget`;
- overlap and extrapolation match Timeline;
- seeks update stateless outputs exactly;
- stop, disable, mute, rebuild and replay clear stale values;
- target evaluation count and ordering are recorded;
- warmed evaluation stays within the allocation budget selected by the
  comparison harness.

### Manual/editor verification

- create and edit a multi-variable control clip using only Unity UI;
- rename variables;
- inspect curves and tangents;
- save, close and reopen the scene/project;
- test common clip operations: trim, split, duplicate, mute and delete.

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Timeline only exposes a subset of serializable fields in Curves View | compare fixed-field playable and AnimationTrack paths before selecting a custom asset model |
| Dynamic list bindings are not supported | use fixed fields, stable indices or generated concrete fields; never depend on list-element AnimationClip paths |
| Renaming breaks serialized animation bindings | separate stable field identity from user-facing signal metadata |
| AnimationTrack is evaluated after a custom track | measure order and use a supported same-frame coordinator if required; never retain one-frame-delayed values silently |
| Generated `MonoBehaviour` fields are cumbersome | prefer a fixed bank if it is accepted; use source generation only if field count or ergonomics materially improve |
| A bridge submits values more than once per Timeline frame | count evaluations and define one owning submission point per prototype |
| Candidate code becomes accidental API | keep it experimental, isolated and removable until selection |
| `AnimationClip` authoring drifts toward general component animation | restrict generated bindings to documented scalar control fields |
| A custom editor obscures Unity-native curves | editors configure metadata only; curve editing remains in Unity's native UI |
| Cross-track aggregation is conflated with authoring | keep it visible in the harness and defer a broad aggregation rewrite unless required for deterministic target evaluation |

## 12. Definition of done

Phase 9 is complete when:

1. all listed candidate approaches are tested or explicitly rejected with a
   reproducible Unity 6000.6 reason;
2. the multi-candidate harness exists and writes every prototype through
   `ControlSignalTarget`;
3. native curve-editor usability, Timeline semantics and persistence are
   demonstrated for the selected approach;
4. no selected path depends on Timeline-internal APIs;
5. the signal rename, reorder and duplicate-ID behavior is documented;
6. Edit Mode, Play Mode, scrubbing, overlap and rebuild behavior are
   measurable;
7. warmed runtime performance and allocation evidence is recorded;
8. experimental code is either classified as retained foundation or marked
   for removal;
9. a concrete implementation phase selects the public classes, scene workflow
   and migration from the existing Phase 8 manual track.

