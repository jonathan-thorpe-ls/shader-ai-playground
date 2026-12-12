# Control Signals Phase 6 - Authoring Usability

## Status

Implementation plan for Control Signals Phase 6 in the
[Control Signals Framework](../Overview.md). Plan written 2026-12-06;
**M0-M6 implemented 2026-12-07** (not yet committed). Spike S2 failed, so
the Curves view keeps V1 slot labels (§4.4). Results, measurements and
deviations from this plan are in §14.

Phase 6 was previously reserved for XR and interaction providers. That work
moved to its own area, [XR Interaction](../../XRInteraction/Overview.md), and
Phase 6 is now a consolidation phase focused on editor usability.

Phase 5 delivered the typed graph, the source contract and the
`ControlCurveTrack`, but authoring is still hard:

- **Curve channels are hard to manage.** A Control Curve clip uses the
  default serialized-list Inspector. Users pick slot numbers by hand, the
  list's `+` button duplicates the last channel (same name, same slot), and
  removing an entry leaves its curves behind. A new channel does not appear
  in Timeline's Curves view until a key is recorded, and it then appears as
  `Slot NN`, not by name. The Phase 5 §11.3 authoring tools (channel list,
  track Inspector, "create channels from graph inputs") were not built.
- **XAS assets and clips show almost nothing.** The XAS Analysis Asset
  Inspector shows the path and a "Ready: N seconds" label. The duration is
  typed in by hand. XAS clips on the Timeline are blank rectangles, so users
  cannot see where the loud passages or the peaks are when placing clips or
  curves.
- **Generated graphs are unreadable.** The demo builders place Graph Toolkit
  nodes at hard-coded coordinates about 240 px apart. Nodes are larger than
  that, so nodes overlap each other and wires run behind nodes.

## 1. Objective

1. Authors create, rename, retype, reorder and remove Control Curve
   channels from the clip Inspector, with no slot numbers to manage. A new
   channel appears in Timeline's Curves view immediately. Track-level
   actions keep channels consistent across clips.
2. The XAS Analysis Asset Inspector shows a summary of the analysis:
   duration, peaks, value ranges and file details. The duration is read
   from the file.
3. XAS clips on the Timeline show an RMS curve and peak markers. A display
   mode on the analysis asset selects what is drawn, so drawing costs
   nothing when it is not wanted.
4. Every generated `.controlgraph` has no overlapping nodes and no wires
   running behind nodes. A layout helper and a test enforce this for future
   builders, and the rules are written into the agent and design docs.

Non-goals: no change to the runtime graph format, the executor, the source
contract or aggregation semantics. A Phase 5 scene must behave identically
after Phase 6.

## 2. Decisions

| Topic | Decision | Reason |
| --- | --- | --- |
| Channel names in the Curves view | Run the deferred **S2 mirrored-curves spike**. Adopt V2 (curves stored under channel names) only if it passes its gate; otherwise keep V1 fixed slots and label the slots everywhere else | Names in the Curves view are the largest single usability gain, but V1 is proven and V2 changes storage |
| New channel visibility | Adding a channel always creates a flat curve per component, keyed at the rest value | Timeline's Curves view lists only bindings that have a curve |
| Slot management | Slots are allocated and freed by the editor only. The slot index is read-only in the UI | Hand-picked slots caused overlaps and duplicate channels |
| XAS display mode | Per **XasAnalysisAsset**, shared by every clip that uses the asset | Chosen by the user; one place to turn previews off for a heavy file |
| XAS summary storage | Scalar statistics are serialized on the asset. Preview data (RMS pyramid, peak list) lives in an editor-only memory cache built on demand | Statistics are small and useful without the file; preview data can be large and must not cost anything when the mode is Off |
| Graph layout | Layered (column per dependency depth) automatic layout in `ControlSignalsDemoUtility`; builders stop passing coordinates | Hand-placed coordinates are what broke; one algorithm can be tested |

## 3. Scope

### In scope

- Custom Control Curve clip Inspector and track Inspector.
- Channel operations with undo: add, duplicate, rename, retype, reorder,
  enable, remove; track-wide add/rename/remove; create from graph inputs.
- Spike S2 and, if it passes, migration to named curves.
- XAS Analysis Asset Inspector: file picker, automatic duration, summary,
  preview, display settings.
- XAS clip background drawing in Timeline.
- Automatic graph layout for demo builders, a layout test, and regenerated
  demo graphs.
- Documentation: Manual, Design, AGENTS.md and the Overview.

### Out of scope

- XR and interaction providers (see [XR Interaction](../../XRInteraction/Overview.md)).
- Additive and override layers on `ControlCurveTrack`.
- Curve previews inside Control Curve clips (later work).
- Auto-layout inside the Graph Toolkit window for user-authored graphs.
  Phase 6 lays out generated graphs only.
- Performance budgets left over from Phase 5 M7. They stay tracked in the
  Phase 5 plan.

## 4. Control Curve channel authoring

### 4.1 Clip Inspector

A UI Toolkit `Editor` for `ControlCurveClip` replaces the default
Inspector. It hides `template` and the raw slot fields.

```text
Control Curve Clip                                   [ Add from graph ▾ ]
┌────────────────────────────────────────────────────────────────────────┐
│ ≡  [x]  cube.a          Float     rest 0.0          slot 0     ● curve │
│ ≡  [x]  light.colour    Color     rest (1,1,1,1)    slots 1-4  ● curve │
│ ≡  [ ]  spin            Rotation  rest (0,0,0)      slots 5-7  ○ none  │
└────────────────────────────────────────────────────────────────────────┘
 [ + Add ]  [ Duplicate ]  [ Remove ]            58 of 64 slots free
 ⚠ 'spin' is Quaternion here but Vector3 in clip 'Tumble'
```

Each row shows the enabled toggle, the name, the type, the rest value as a
typed field, the read-only slot range, and the curve state. A drag handle
reorders rows; order is cosmetic and does not move slots.

- **Name.** A text field with a dropdown of suggestions: the input names
  of the bound target's graph that match the row's type, and the channel
  names already used by other clips on the track. A name that matches no
  graph input shows a warning icon (not an error: the graph may change
  later).
- **Add.** Adds a Float channel with a unique name (`control.value`,
  `control.value 1`, ...), allocates its slots and creates its curves
  (§4.3).
- **Duplicate.** Copies name (made unique), type, rest value and curves
  into new slots.
- **Remove.** Removes the channel, its curves, and resets its slot defaults
  to 0.
- **Type change.** Asks for confirmation when curves have keys, then
  removes the old curves, reallocates slots of the new width and creates
  flat curves at the new rest value. The name is kept.
- **Add from graph.** Lists the bound graph's continuous inputs that the
  clip lacks, with their types; selected entries are added in one undo
  step. Replaces the planned "Create channels from bound graph inputs" menu
  action.
- **Status line.** Free slots, plus the same problems the clip tooltip
  shows (`ControlCurveClip.Validate`), plus type conflicts with other clips
  on the track.

The bound target is found through
`TimelineEditor.inspectedDirector.GetGenericBinding(track)`. With no
director, name suggestions fall back to the names on the track.

### 4.2 Track Inspector

A custom `Editor` for `ControlCurveTrack` shows the union of channels
across its clips:

| Channel | Type | Clips | Graph input |
| --- | --- | --- | --- |
| `cube.a` | Float | Cubes, Accent | ✓ Float |
| `cube.b` | Float | Cubes, Accent | ✓ Float |
| `spin` | Quaternion / Vector3 ⚠ | Spin, Tumble | ✓ Quaternion |

Row actions:

- **Add to all clips**: adds the channel to clips that lack it, with the
  same type and rest value.
- **Rename everywhere**: renames the channel in every clip of the track.
  Channels match by name across clips, so renaming one clip alone splits
  the signal.
- **Remove everywhere**, with its curves.

Track actions: **Add channel to all clips**, and **Add from graph** (as in
§4.1, applied to every clip).

### 4.3 Curves view visibility

`ControlCurveClipUtility` gains the channel operations. Every operation:

1. records undo on the clip asset and on `TimelineClip.curves`
   (`Undo.RecordObjects`), creating `curves` first if needed
   (`clip.CreateCurves`);
2. on add, writes one curve per component with a single key at time 0 at
   the rest value (`AnimationUtility.SetEditorCurve`);
3. on remove, writes `null` curves for the channel's slots;
4. calls `TimelineEditor.Refresh(RefreshReason.ContentsAddedOrRemoved)` so
   the Curves view lists the new curves and the PlayableGraph is rebuilt.
   The mixer builds its schema (the union of channel names) when the graph
   is created, so a rebuild is what makes a new channel reach the target.

Spike S4 (§8) verifies that an open Curves view and the mixer schema both
update without the user reselecting the clip.

### 4.4 Channel names in the Curves view (S2)

With V1 the Curves view shows `Slot NN`, because the binding is a template
field. Spike S2 tests V2 from the Phase 5 plan: curves stored in
`TimelineClip.curves` under property names that equal the channel names,
mirrored into serialized `AnimationCurve`s that the mixer evaluates.

S2 gate (unchanged from Phase 5 §18): the Curves view lists and edits the
named curves, keys and tangents included; a modification hook keeps the
mirror in sync through undo, save and reload; Timeline logs no warnings for
the missing properties.

- **S2 passes →** M3 migrates `ControlCurveClip` to V2. The clip keeps a
  `formatVersion`; an `OnValidate`/editor upgrade step converts V1 slot
  curves into named curves once. Renaming a channel then renames its
  bindings. The 64-slot limit is lifted to a documented maximum channel
  count. The S1 template path and `ControlCurveBehaviour.slotNN` are
  removed after the scene checks pass.
- **S2 fails →** V1 stays. The slot labels appear in the clip Inspector
  (slot range column), the clip tooltip (`cube.a → Slot 00`) and the
  Manual. The result is recorded here with its evidence, like S1.

### 4.5 Validation

`ControlCurveClip.Validate` keeps its checks. The editor adds:

- type conflicts for the same name across clips on one track (already a
  mixer problem at runtime; now visible while authoring);
- a channel whose type differs from the bound graph input of that name;
- channels with no curve (`○ none`), which play their rest value.

## 5. XAS Analysis Asset Inspector

### 5.1 File and duration

- A **file field** accepts a `.xas` file under `Assets/StreamingAssets/`
  and writes the relative path. The text path stays editable for files
  outside the project.
- **Duration is read from the file** (`XasReader.DurationSeconds`) whenever
  the path or the file changes. The serialized `durationSeconds` stays, so
  builds and clips do not open the file, but it becomes read-only.
- *Assets > Create > Sonosthesia > XAS Analysis Asset* on a selected
  `.xas` file creates an asset already pointing to it.

### 5.2 Summary

A **Summary** foldout, computed by an editor scan of the file
(`XasAnalysisSummary`) and serialized on the asset:

| Group | Values |
| --- | --- |
| File | format version, file size, sample rate, analysis hop, ticks per second, frame period, frame count, chunk counts, timeline origin |
| Duration | seconds and `mm:ss.fff` |
| Continuous | per stream (`rms`, `lows`, `mids`, `highs`, `centroid`): min, max, mean |
| Peaks | per channel (`main`, `lows`, `mids`, `highs`): count, peaks per second, strength min/max/mean, max magnitude, first and last peak time, longest duration |
| Freshness | file size and last-write time used for the scan; a **Rescan** button; a "summary is stale" warning when they no longer match |

Values are shown with three significant decimals. Missing streams show
"—", not 0.

### 5.3 Preview and display settings

A **Preview** strip in the Inspector draws the whole file with the same
renderer as the Timeline clip (§6). Settings, serialized on the asset:

| Setting | Values | Default |
| --- | --- | --- |
| Display mode | `Off`, `Rms`, `Peaks`, `RmsAndPeaks`, `Bands` | `RmsAndPeaks` |
| Peak channels | flags: main, lows, mids, highs | main |
| Minimum peak strength | 0..1, hides weaker markers | 0 |

`Bands` draws lows, mids and highs as three thin lanes instead of RMS. With
`Off`, nothing is drawn and no preview data is built.

### 5.4 Scan and cache

- The scan reads every continuous frame through `TryEvaluateContinuous`
  and every event through `GetEventsOverlapping`, in one pass, with a
  progress bar for files over a few seconds of scan time.
- It runs when the asset is created, when the path changes, on **Rescan**,
  and when a stale asset is inspected. It never runs during Timeline
  drawing.
- The preview cache (`XasPreviewCache`, editor-only, static) holds per
  asset:
  - a min/max pyramid of RMS and of the three bands, whose base level is
    one analysis frame and each level halves the resolution;
  - the peak list, sorted by time: time, channel, strength.
- Entries are keyed by resolved path, file size and last-write time; they
  are built on first draw when the mode is not `Off`; total memory is
  capped (32 MB, least-recently-used eviction). Domain reloads clear it.

## 6. XAS clips in the Timeline

`XasPlayableAssetEditor : ClipEditor` (in `Sonosthesia.Signals.Xas.Editor`):

- **Clip options.** Tooltip with the asset name, duration and peak counts;
  `errorText` when the asset is missing, invalid or its file is gone.
- **Background.** `DrawBackground(clip, region)` draws, for the visible
  `region` only:
  - the RMS (or bands) as a filled min/max envelope, picking the pyramid
    level whose bin width is closest to one pixel;
  - peaks as vertical ticks from the bottom edge, height proportional to
    strength, one colour per channel;
  - at most one tick per pixel column (the strongest), so dense passages
    stay readable and drawing cost is bounded by the clip width.
- **Time mapping.** Clip-local time `t` maps to source time
  `sourceTrimSeconds + t × playbackSpeed`, matching the mixer. Values are
  scaled by `gain` and clamped to the clip height, so the preview shows
  what the graph receives. Peaks are drawn dimmed when `includeEvents` is
  off.
- **Mode Off** returns immediately after the base draw.

Budget: under 0.2 ms per visible clip at 1920 px wide with a warm cache,
measured with the editor profiler in M5.

## 7. Readable generated graphs

### 7.1 Layout rules

These rules apply to every `.controlgraph` built from code: demo builders,
test fixtures and future tools.

1. **No overlapping nodes.** Node rectangles, grown by a 40 px margin, do
   not intersect.
2. **No wires behind nodes.** A wire's path does not cross the rectangle of
   a node other than its two endpoints.
3. **Left-to-right flow.** Every wire goes from a column to a later column.
   Inputs (Input nodes, XAS presets, constants) are in the first column
   and Output nodes in the last.
4. **One band per chain.** Nodes that only feed one output are grouped
   into a horizontal band; bands are stacked with at least 80 px between
   them.
5. **Stable layout.** Running a builder twice produces identical positions.
6. **No coordinates in builders.** Builders call the layout helper, never
   `new Vector2(x, y)`.

### 7.2 Layout helper

`ControlSignalsDemoUtility.Add` drops its `x, y` parameters. After a
builder has added and connected its nodes, it calls
`ControlGraphLayout.Apply(graph)`:

1. **Size.** Estimate each node's size from its title, option count and
   port count, using constants measured in spike L1.
2. **Columns.** Column = longest path from any source node; Output nodes
   are pushed to the last column.
3. **Dummy rows.** A wire that spans more than one column reserves a row
   slot in each column it passes, so no node is placed in its way.
4. **Order.** Within a column, order by the mean row of predecessors
   (barycenter), with two sweeps, ties broken by creation order.
5. **Place.** Column x = previous column x + widest node + 120 px; row y =
   stacked heights + 40 px; bands (connected components) stacked with
   80 px gaps.

The helper is editor code in `Assets/Editor`, next to the builders. It
moves to the signals editor package only if a user-facing *Arrange* command
is added later.

### 7.3 Layout test

`ControlGraphLayoutTests` (in `Sonosthesia.ControlSignals.SceneTests`)
loads every generated `.controlgraph` under
`Assets/TestScenes/ControlSignalsPhase*`. It checks rules 1-3 with the
estimated node sizes and with wires approximated as the cubic Bézier the
Graph Toolkit draws, sampled at 16 points. It reports the offending nodes
by title. A builder that forgets the layout helper fails this test.

### 7.4 Regenerated graphs

All five demo graphs are rebuilt with the helper: Phase 1
`XasProceduralMesh`, Phase 2 `HybridTypedControls`, Phase 3
`CurveCubeHeights`, Phase 4 `PulseEnvelopeGraph` and Phase 5
`TypedEventsShowcase`. Before migrating, M1 runs the §7.3 checks against
the current graphs and records which rules each one breaks, as a baseline.
Scene checks must still pass after regeneration: layout does not change
behaviour.

## 8. Spikes (M0)

Each spike is time-boxed to about one day and records its result in this
document, with the evidence test kept in a `Spikes` assembly.

| Spike | Question | Gate |
| --- | --- | --- |
| **S2** mirrored curves | As in Phase 5 §18: do named curves on non-existent properties list, edit and stay in sync through undo, save and reload, without warnings? | Pass → V2 in M3; fail → V1 labels (§4.4) |
| **S4** refresh | After adding a channel from the Inspector, does an open Curves view show the new curve, and does the mixer schema include it, without reselecting the clip? Which `RefreshReason` is needed? | Both update with one refresh call |
| **S5** clip background | Is `ClipEditor.DrawBackground` called with the visible region only, how often, and at what cost with 1 000 drawn segments? | Budget in §6 reachable |
| **L1** node sizes | Measure rendered node rectangles in the Graph Toolkit window for a sample of nodes (Input, Remap, Envelope, Dispatch ×4, Palette). Can node size or position be read back from the editor API? | Size estimate within 10% of measured, or a readable API |

## 9. Testing

| Area | Tests |
| --- | --- |
| Channel operations | add allocates slots and creates one curve per component; remove clears curves and slots; duplicate copies curves; type change reallocates; rename across a track; undo and redo restore asset and curves; no operation leaves `Validate()` failing |
| Mixer | after add plus refresh, the schema contains the channel and the target sees its value |
| V2 migration (if S2 passes) | a V1 clip converts to identical values at 20 sample times; Phase 3 and Phase 5 scene checks pass |
| XAS summary | values match the Phase 4 fixture (`PulseEnvelopes.xas`), whose events are known; a stale file is detected |
| Preview cache | pyramid min/max per level; time-to-pixel mapping with trim and speed; one tick per pixel column keeps the strongest; mode `Off` builds nothing |
| Layout | §7.3 over all generated graphs; a deliberately overlapping fixture graph fails |
| Regression | all Phase 5 suites and scene checks; ProcGeo regression |

UI interaction (clicks in the Inspector) is covered by testing the
operations the UI calls, not the UI itself.

## 10. Milestones

### M0 - Spikes

S2, S4, S5 and L1 (§8). **Gate:** results recorded; the V1/V2 decision is
made.

### M1 - Graph layout

`ControlGraphLayout`, `Add` without coordinates, all five builders
migrated, graphs and scenes regenerated, layout test, rules in AGENTS.md
and Design.md. **Gate:** layout test and scene checks pass; each graph
inspected visually once.

M1 is independent of the other milestones and is done first because it is
small and every later demo benefits.

### M2 - Channel operations and clip Inspector

`ControlCurveClipUtility` operations with undo and refresh, clip Inspector,
graph-input suggestions, validation. **Gate:** channel operation tests pass;
a new channel appears in an open Curves view.

### M3 - Track Inspector and curve naming

Track Inspector and track-wide operations. V2 migration if S2 passed, or
V1 slot labels if not. **Gate:** track tests pass; Phase 3 and Phase 5
scene checks pass.

### M4 - XAS asset Inspector

File field, automatic duration, create-from-file menu, summary scan,
stale detection, display settings, preview strip. **Gate:** summary
matches the fixture.

### M5 - XAS clip drawing

`XasPlayableAssetEditor`, preview cache, display modes. **Gate:** cache
tests pass; the §6 budget is measured and recorded.

### M6 - Documentation and demos

Manual §5.1, §5.2, §10 and §12; Design §11, §12, §15 and §17; AGENTS.md;
Overview. The Phase 3 and Phase 5 demos use the new operations in their
builders where that simplifies them. **Gate:** definition of done (§12).

## 11. Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| S2 fails, so the Curves view keeps `Slot NN` | Slot labels in the Inspector and tooltip; channel order matches slot order by default |
| V2 migration breaks existing clips | one-time versioned upgrade, tested on the Phase 3 and Phase 5 demos before the V1 path is removed |
| Timeline refresh does not rebuild the Curves view or schema | S4 first; fall back to reselecting the clip from code (`Selection` plus `TimelineEditor.Refresh`) |
| Large XAS files make scans or previews slow | scan only on explicit events with a progress bar; pyramid sized to the visible width; mode `Off`; cache cap |
| Estimated node sizes drift after a Graph Toolkit update | L1 constants live in one place; the layout test uses 40 px margins; re-measure on upgrade |
| Summary serialized on the asset causes noisy diffs | summary changes only on rescan; values rounded before serialization |

## 12. Definition of done

Control Signals Phase 6 is complete when:

1. S2, S4, S5 and L1 are recorded with evidence;
2. channels can be added, duplicated, renamed, retyped, reordered and
   removed from the clip Inspector with undo, without touching slot
   numbers, and a new channel appears in the Curves view immediately;
3. the track Inspector shows the channel union and conflicts, and can add,
   rename and remove channels across clips;
4. Curves view labels are channel names (V2), or the slot mapping is shown
   in the Inspector and tooltip (V1), as decided by S2;
5. the XAS asset Inspector shows the §5.2 summary, reads the duration from
   the file and flags stale summaries;
6. XAS clips draw RMS or bands and peak markers per the asset's display
   mode, within the §6 budget, and draw nothing extra in mode `Off`;
7. every generated graph passes the layout test, and builders contain no
   node coordinates;
8. the layout rules are in AGENTS.md and Design.md;
9. all Phase 5 suites, scene checks and the ProcGeo regression pass;
10. the Manual, Design and Overview describe the new behaviour.

## 13. Later work

- Curve previews in Control Curve clip backgrounds.
- An *Arrange* command for user-authored graphs, using the same layout
  helper.
- Live value overlays on graph wires (Phase 5 later work).
- Additive and override layers on `ControlCurveTrack`.
- Channel names in the Curves view. This needs a Timeline change: a
  display-name hook for clip parameters, or a curve source that lists only
  keyed bindings (§14.1).

## 14. Results (2026-12-07)

### 14.1 Spikes

| Spike | Result | Evidence |
| --- | --- | --- |
| **S2** mirrored curves | **Failed. V1 kept.** Timeline's Curves view for clip parameters (`CurvesProxy`, `ClipParametersCurveDataSource`) lists every animatable field of the clip's template, so it always shows all 64 slots as `Slot 00`…`Slot 63`, whether or not they have curves. Curves bound to properties that do not exist on the template are never shown. Clip parameters have no display-name hook (`ModifyPropertyDisplayName` is not overridden for them) | Timeline source (`com.unity.timeline@da5138fccaf6`, `Editor/Animation`); Timeline window capture of the Phase 3 clip |
| **S4** refresh | **Passed.** `TimelineEditor.Refresh(ContentsAddedOrRemoved)` refreshes the window state; `ContentsModified` sets `rebuildGraph`. The channel operations pass both by default. After a rebuild, a newly added channel reaches the target | `ControlCurveChannelOperationTests.AddedChannel_ReachesTheTargetAfterGraphRebuild` |
| **S5** clip background | **Passed, with a caveat** (§14.3). `DrawBackground` is called per clip on repaint, with the visible region. Drawing uses GL quads with one cached material | timings in §14.3 |
| **L1** node sizes | **Measured.** Node size cannot be read back from the public Graph Toolkit API. The `CollapsibleInOutNodeView` layout gives height = 69 + 24 × max(inputs, outputs) + (options > 0 ? 12 + 22 × options : 0). Width is 200 px; 270 px when an unconnected input shows a value field; nodes with an object field grow by about 11.5 px per character of the field's text. Rendered heights have fractions (127.33), so the estimate adds 2 px | measured against the five demo graphs: 0 real overlaps after layout |

Because S2 failed, the clip Inspector itself is where curves are named.
Each component has a curve field labelled `X (Slot NN)`, and editing it
writes the slot curve. The Curves view stays available for detailed key
editing, with the slot mapping shown in the Inspector and the clip tooltip.

### 14.2 Deviations from the plan

| Plan | Built | Why |
| --- | --- | --- |
| §7.2: helper in `Assets/Editor` | `ControlGraphLayout` is in `Packages/com.sonosthesia.signals/Editor/Graph` (`Sonosthesia.Signals.Editor`), with `Apply`, `Check` and `EstimateSize` public | `Assets/Editor` has no asmdef that the scene test assembly can reference; it also makes a later *Arrange* command trivial |
| §7.2: columns by longest path from any source | `ControlInputNode`s stay in column 0. Other source nodes (constants, XAS presets) are pulled next to their first consumer. Outputs go in the last column. After placement, nodes are pushed down until no wire passes behind them | Keeps constants and presets beside the node they feed, so their wires stay short |
| §7.3: Bézier sampled at 16 points | 24 points | Denser sampling for the crossing check |
| §4.1: drag handle to reorder | ↑ / ↓ buttons per row | Simpler; order is cosmetic |
| §4.1: rest value as one typed field | One row per component, showing a curve field when a curve exists, or a rest value field plus **Add Curve** when not | Curves cannot be named in the Curves view (S2), so they are edited here |
| §4.3: curves are needed for the Curves view to list a channel | The Curves view lists every slot anyway (S2). Flat curves are still created so that a new channel plays and keys at its rest value | — |
| §6: values scaled by `gain` | The preview normalises each stream to the file's own min..max (dB for RMS and bands) and ignores clip gain | The preview shows the shape of the analysis itself, which is what authors place clips and curves against |
| §5.4: progress bar for long scans | Not built. A scan reads the whole file once, when the asset is inspected and stale or on **Rescan** | Not needed at the current fixture sizes; see [FUTURE.md](../Backlog.md) |

### 14.3 Measurements

The preview work was timed on a synthetic 10-minute analysis (56 250
frames) at 1 920 columns. The Editor ran with Debug code optimisation and a
warm cache. The times cover computing the columns (envelope and peaks), not
the GL submission:

| Work | Time per draw |
| --- | --- |
| RMS envelope, whole file | 0.093 ms |
| RMS envelope, zoomed in | 0.061 ms |
| Peaks, 6 000 visible | 0.168 ms |
| Worst case (RMS and dense peaks) | about 0.26 ms |

Dense peaks put the worst case slightly over the 0.2 ms budget (§6).
Typical files with tens to hundreds of visible peaks are inside it. Release
code optimisation was not measured. The cache is capped at 32 MB. Mode
`Off` builds no data and draws nothing.

### 14.4 Layout baseline

Problems found by `ControlGraphLayout.Check` before and after regeneration:

| Graph | Before | After |
| --- | --- | --- |
| Phase 1 `XasProceduralMesh` | 5 | 0 |
| Phase 2 `HybridTypedControls` | 15 | 0 |
| Phase 3 `CurveCubeHeights` | 15 | 0 |
| Phase 4 `PulseEnvelopeGraph` | 32 | 0 |
| Phase 5 `TypedEventsShowcase` | 76 | 0 |

Each graph was also captured in the Graph Toolkit window and checked by
eye.

### 14.5 Tests

| Assembly | Count | New in Phase 6 |
| --- | --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | 43 | — |
| `Sonosthesia.Signals.Tests.Spikes` | 4 | — |
| `Sonosthesia.Signals.Timeline.Tests.EditMode` | 11 | `ControlCurveChannelOperationTests` (10) |
| `Sonosthesia.Signals.Timeline.Tests.Spikes` | 4 | — |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 8 | `XasSummaryAndPreviewTests` (6) |
| `Sonosthesia.Xas.Tests.EditMode` | 4 | — |
| `Sonosthesia.ControlSignals.SceneTests` | 9 | `ControlGraphLayoutTests` (2) |
| `Sonosthesia.ProcGeo.Tests.EditMode` | 85 | — |

All 168 pass. The Inspectors were checked by building them from code and
reading their fields back. The Timeline clip drawing was checked from
window captures (RMS and peaks, Bands).

### 14.6 Not done

- The Phase 3 and Phase 5 builders were not rewritten to use the channel
  operations (M6, optional). They already add each channel in one line
  through the `Channel` helper.
- Capturing the Inspector window through the Unity CLI crashed the Editor
  twice (D3D12 fault in `GrabIntoRenderTexture`), so the Inspector layout
  has not been checked from a screenshot. Check it by eye.
