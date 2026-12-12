# Control Signals Phase 3 - Timeline Control Curve Authoring

## Status

Implementation and experimentation plan for Control Signals Phase 3 in the
[Control Signals Framework](../Overview.md).

Control Signals Phase 2 established typed control graphs, XAS/provider Timeline
ingestion and typed routing. Control Signals Phase 3 explores a simpler
provider model: one serializable 16-channel `ParameterBank` is the
authoring/data surface. It can be changed by Inspector, code or
`AnimationTrack`; the data source does not participate in graph evaluation.

## Implementation status

The selected Control Signals Phase 3 design is:

- `ParameterBank` is a data-only `MonoBehaviour` with channels 1-16;
- `ControlSignalTarget` stores the bank reference and optional serialized
  `ParameterBinding` entries that remap channels to stable graph input names;
- bindings are configured in one Inspector on `ControlSignalTarget`;
- when no explicit binding exists for a channel, it automatically maps to the
  same-named graph input (`channel01` through `channel16`);
- `AnimationTrack` is the only Timeline curve track needed by the test scene;
- `ControlSignalTarget` holds a `ParameterBank` reference;
- Timeline providers such as XAS submit provider frames to the target;
- the target aggregates all provider submissions and ParameterBank channels,
  then evaluates and routes the graph once in `LateUpdate`;
- `Process` remains available for synchronous/direct callers, while provider
  tracks use `Submit` to participate in frame aggregation.

Earlier clip-template, coordinator-track and direct-`AnimationCurve`
prototypes are retained only under `Runtime/Rejected` as implementation
evidence. They are not part of the selected authoring model.

Automated EditMode coverage verifies that ParameterBank and provider frames
merge into one graph evaluation. Live Unity verification checks that the
evaluation count advances at most once per Unity frame.

The recommended path is a plain `AnimationTrack` bound to `ParameterBank`.
The bank performs no graph work and has no Timeline dependency. The target
reads the latest animated/code/manual values at the end of the frame, so all
update sources have equal semantics.

A functional demo scene is also available at
`Assets/TestScenes/Phase9/Phase9-ParameterBankCubeHeights.unity`. Four native
`AnimationTrack` curves update `ParameterBank` channels 1-4. The
`ControlSignalTarget` references that bank, merges any submitted provider
frames with the current channel values, evaluates once, and routes the graph
outputs to generic `TransformHeightControlSlot` components. The slots update Y
scale while preserving the transform's grounded bottom edge.

The scene's visible authoring graph is
`Assets/TestScenes/Phase9/Phase9-ParameterBankCubeGraph.controlgraph`. Its importer
produces the `CompiledControlGraph` object used at runtime by the scene target.
Regenerating the demo rebuilds the authored nodes and connections rather than
constructing a runtime-only compiled asset.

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

Control Signals Phase 3 may add experimental classes under an explicitly experimental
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

Control Signals Phase 3 does not:

- replace Unity's curve/keyframe editor;
- route arbitrary reflected component properties;
- permit arbitrary runtime object references as control signals;
- add procedural geometry consumers;
- implement XR/provider interaction (see [XR Interaction](../../XRInteraction/Overview.md));
- complete broad Control Signals Phase 2 multi-provider aggregation unless an experiment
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

This approach is retained for comparison, not as the selected Control Signals Phase 3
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
the curves. It is not expected to satisfy the Control Signals Phase 3 goal because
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
| C. `AnimationTrack` + data-only `ParameterBank` | Selected: native curves update data; target samples it at end of frame |
| D. `AnimationTrack` + coordinator track | Superseded: target-owned aggregation removes the publishing track |
| E. direct `AnimationCurve` evaluation | Auxiliary fallback only; does not provide Timeline Curves View authoring |

The expected output is not necessarily one class set. A successful result may
combine a Timeline-supported animation source, a generated binding profile and
a small custom mixer/bridge. The preferred solution is the one with the least
custom Timeline behavior.

## 9. Implementation sequence

### M1 - Baseline and harness

- preserve the existing Control Signals Phase 2 `ManualControlTrack` as candidate A;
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

### M3 - AnimationTrack ParameterBank spike

- implement a data-only fixed-field `ParameterBank`;
- bind a scalar-only AnimationClip through `AnimationTrack`;
- make `ControlSignalTarget` sample the bank during end-of-frame aggregation;
- measure same-frame visibility and Edit Mode behavior.

**Gate:** the component/clip path either drives a target correctly or records
the exact lifecycle/evaluation limitation that prevents adoption.

**Implementation:** `ParameterBank` contains only serialized channel values and
name mappings. It has no Timeline references, graph logic or update callbacks.
`ControlSignalTarget` reads it in `LateUpdate` after Timeline providers have
submitted. Live Play Mode confirmed the graph evaluates once per Unity frame.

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
- update examples and Control Signals Phase 2 status to reference the decision.

**Gate:** one evidence-backed model is recommended, including explicit
rejected alternatives and known Unity-version constraints.

**Status:** the data-only `ParameterBank` model is selected. Timeline authors
edit one ordinary `AnimationTrack`; `ControlSignalTarget` is the sole graph
evaluator and aggregation point. Rejected playable-based approaches remain in
`Runtime/Rejected` as evidence.

## 10. Testing

### Edit Mode

- ParameterBank fields and bindings survive `AssetDatabase` save/import;
- fixed field/property paths are stable;
- duplicate and missing signal names fail visibly;
- AnimationTrack clip configuration creates no invalid bindings;
- graph profile compatibility is validated by stable IDs.
- provider submissions and ParameterBank channels evaluate once when flushed.

### Play Mode

- AnimationTrack updates ParameterBank channels;
- the target merges ParameterBank and submitted XAS/manual provider values;
- overlap and extrapolation match Timeline;
- seeks update stateless outputs exactly;
- stop, disable, mute, rebuild and replay clear stale values;
- target evaluation count and ordering are recorded;
- graph evaluation count does not exceed one per Unity frame;
- warmed evaluation stays within the selected budget.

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

Control Signals Phase 3 is complete when:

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
9. `ControlSignalTarget` evaluates no more than once per Unity frame while
   merging submitted providers and the current ParameterBank.

