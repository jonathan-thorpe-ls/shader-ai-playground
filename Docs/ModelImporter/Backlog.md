# Model Importer - Backlog

Candidate work for the model importer (`com.sonosthesia.modelimporter`,
`Blender/`) and for what imported models need from
`com.sonosthesia.procgeo`, highest priority first. When an item is
taken up it moves into a phase plan (`PhaseN-Name.md` at the root of
this folder) and leaves this file; when a phase finishes, what it left
open is added here.

**No phase is in progress.** Phase 2 (baked fields, curves as paths,
shape keys) was built and finished on 2026-12-16, at the owner's
request; its plan and log are in
[Done/Phase2-AttributesThatMoveAndShade.md](Done/Phase2-AttributesThatMoveAndShade.md),
and what it left open is below, marked "Phase 2". Phase 1 finished on
2026-12-08. The [phase 3](Phase3-PiecesAndHandMadeModels.md) plan is
written and not started: it is the first item of §3.

This file was written on 2026-12-15, when the section was converted to
the four-document structure. Bands P1 and P2 come from the phase 1 log,
the two plans and a reading of the code. **Much of P3 and all of P4 are
new proposals made on that day**, asked for by the owner as far-reaching
ideas; they are marked "New" and nobody has reviewed their order or
their worth. Reorder and delete freely.

Sources: "P1 M3" is the M3 entry of the
[phase 1 log](Done/Phase1-Foundation.md); "Plan 2 §2" and "Plan 3 §1"
are sections of the [phase 2 plan](Done/Phase2-AttributesThatMoveAndShade.md)
and the phase 3 plan, and "Phase 2 M13" an entry of the phase 2 log; "Overview 2026-12-08" is
[the overview as it was](Done/Overview-2026-12-08.md) before the
restructure; "Design" and "Demos" are the current documents; "New" is a
proposal of 2026-12-15.

Work on the motion stages themselves (the solver, tree generators, line
topology) is in the
[Reactive Geometry backlog](../ReactiveGeometry/Backlog.md). An item
here that reaches into another section's packages (Sound, XR
Interaction, Control Signals) needs the owner's decision first, by the
repository's rule that areas stay apart; such items say so.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to take](#2-decisions-to-take)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [Small fixes](#7-small-fixes)

## 1. Checks only the owner can make

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 1 | **Play each scene once**, following [Demos](Demos.md) | That each opens without errors on Unity 6000.7, moves as described, and that its buttons and Inspector checks work. No run of scenes 1 to 6 is on record since the move of 2026-12-15. `08_ImportedCurves` (phase 2, M11) was built and one frame rendered from the command line; nobody has played it: watch the ring's wave for a seam, the ribbon's tilt, and the kelp leaning to the attractor. `07_ImportedFields` (M9b) was built, rendered at three times and played from code by a test; nobody has played it: judge whether the frost reads as frost, whether the two horseshoes' ripples tell surface distance from straight-line distance at a glance, whether the fins' flutter stays off the body, and the coral's trace. Scene 4's first tentacle gained a band and bulge the same day: judge the band climbing to the tip. `09_ImportedShapes` (M13) was built, rendered at three times and played from code by a test; nobody has played it: judge whether the blob's four keys read as four distinct gestures and follow the music, whether the swallow reads as something travelling down the tentacle (and whether the bulge, 0.6 of the radius, is the right size), and whether the coral's tips open visibly at the scene's distance | Demos, status |
| 2 | **One interactive session through the MCP bridge** | Start Blender from the **Blender 5.2 LTS (MCP)** shortcut, approve the `blender` server, and have an agent make one call that takes a screenshot. The bridge has only been smoke-tested headless. On 2026-12-15 the registered server timed out on connecting in a session where Blender was not running, which is the expected failure and says nothing more | P1 S0; Plan 3 §2.6 (S9) |
| 3 | Look at the coral's junctions at the extremes of the sway | Whether the surface round a junction looks natural. It was measured (edges between 0.45 and 1.5 times rest length), not judged | P1 M2 |
| 4 | Compare a clip with Blender's own playback | Open the animated tentacle's recipe output in Blender and in `04_ImportedClips`: the bones are checked by the probe, the surface between them by nobody | P1 M4 |
| 5 | Judge the welded shading | Whether the smoothed edges and lost seams of the five models are acceptable as they are, or whether points and render vertices (Plan 3 §2.4) should come sooner than last | P1 M1; Design §4.2 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| **Where the unbuilt phase 3 plan lives** | It is kept at the section root as `Phase3-PiecesAndHandMadeModels.md`, planned and not started (as the phase 2 plan was until it was built). The alternative is to move it to `Done/` as a dated design and carry its items here | Restructure, 2026-12-15 |
| **Which comes first: phase 3, or trust** | Phase 3 is the next plan. Item 2 below (tests that open the other seven scenes) and check 1 could come before it, as Reactive Geometry chose for its phase 7. The owner chose phase 2 first on 2026-12-16 | Restructure, 2026-12-15 |
| Confirm or change the four assumptions of phase 2 | The simulation stays the default for a model without paths; node groups are built from Python, not kept in `.blend` files; curve-carried models have no clips; shapes are stored dense. The owner asked on 2026-12-16 for the plan to be built as written, and it was built on these four; none was confirmed one by one | Plan 2 §5 |
| The departures phase 2 made from its plan | Its log lists them per milestone. Those an owner may want to change: no new material slot component (the existing one serves, M9b); the straight-line ripple through a guide distance (M9b); scene 09's blob driven by the Control Signals Phase 4 analysis fixture rather than an analysis of an audio file (M13); shape deltas turned into rest frames when the host is built rather than at import (M13) | Phase 2 log |
| Confirm or change the five assumptions of phase 3 | A piece is rigid with one anchor; pieces sharing a point are an import error; markup conventions are `rgeo.` name prefixes; `.blend` sources are committed in Git LFS; welded import stays the default after G1 | Plan 3 §3 |
| The file extension | `.rglb` is a working name | Design §17.4 |
| Where demo models live | `Unity/Assets/Models` is in use and was called a placeholder | Overview 2026-12-08 §12 |
| The `README.md` in the scenes folder | It held the scene descriptions and manual checks. They are now in [Demos](Demos.md), and the README is a short pointer to it, so that there is one copy. Say if the full text should stay beside the scenes | Restructure, 2026-12-15 |
| `Done/Overview-2026-12-08.md` | The old overview was kept as a log because the phase 1 log cites its section numbers throughout. Reactive Geometry left its old overview to the git history instead | Restructure, 2026-12-15 |
| Any item below that names Sound, XR Interaction or new Control Signals sources | A dependency between areas is the owner's decision, recorded in the plan that adds it | Repository `AGENTS.md` |

## 3. P1: next

| # | Item | Note | From |
| --- | --- | --- | --- |
| 1 | **[Phase 3: pieces and hand-made models](Phase3-PiecesAndHandMadeModels.md)**, planned, not started | Two tracks. *Scattered pieces*: instances scattered by Geometry Nodes become regions that ride on a path-skinned body, with authored pivots and a hinge motion (gap G11): scales, polyps, crystals. *Hand markup*: face sets, seams, vertex groups and empties become regions, fields and sources; hand-made `.blend` files join the build; points and render vertices (gap G1) keep hard edges, UV seams and several materials. Needs phase 2's node library and fields | Plan 3 |
| 2 | **Tests that build, open and play the scenes** | Builders exist; only scenes 7 and 9 have a test (`ImportedFieldsSceneTests` and `ImportedShapesSceneTests`, phase 2 M9b and M13, in `Sonosthesia.ModelImporter.SceneTests`), each of which opens the built scene and plays it from code; neither runs the builder. Extend that assembly to the other scenes, as Reactive Geometry's scene tests do. A scene-test assembly as Control Signals has: run each builder, open the scene, step the director at a fixed rate, and assert no route, channel or player problem, no console error, finite positions, and for the coral the edge-length measure made by hand in M2. Small, and it turns check 1 into a regression | P1 M1 to M6 ("no test opens the scene"); Demos §14 |
| 3 | **Measure again on Unity 6000.7** | The budgets of Design §13.5 ran on 6000.7.0f1 on 2026-12-16 (phase 2; the rows of the models M13 changed were measured again then), but §13.1 to §13.4 are from 6000.6.9f1. Run the explicit `SkinningCostSpike` and record the results; the Reactive Geometry tests showed a behaviour change across the same move | Design §13; `Unity/AGENTS.md` |

**After another section's change.** Reactive Geometry phase 7 moved the
control slots into a bridge package on 2026-12-16, reran builders 2 to 5
and took the signals reference out of the importer's test assembly
(87 tests passed). Every route of the rebuilt scenes reaches its slots;
nobody has played them since. Play scenes 2 to 5 of [Demos](Demos.md) §2
once by hand.

## 4. P2: soon

| # | Item | Note | From |
| --- | --- | --- | --- |
| 4 | **A scene of this section that plays music** | The glow scene and scene 09's blob play a fixture (the blob's four keys were meant for "an XAS analysis of an audio file", Plan 2 §4.4). A coral and a shell on a real track through an XAS 2 analysis would be the first time an imported model is seen doing what the section is for. Reactive Geometry phase 7 built the equivalent for a tree and a membrane ([its Demos](../ReactiveGeometry/Demos.md) §9); reuse its staging | Demos §13; Phase 2 M13; New |
| 5 | **Consumers for the attributes nothing reads** | The blob carries `Stiffness`, `FlowDirection` and `Tint`, and the schema has `AudioSensitivity` (four bands per point). As far as the phase 1 log says, the importer consumes only `Mass` and `DeformationWeight`; check whether the solver reads a per-vertex stiffness. Then: per-vertex stiffness in the simulation; a channel effect and a vertex deformer that take **four signals and weight each by a point's `AudioSensitivity`**, so one model answers the bass at its base and the treble at its tips, painted in Blender | Design §5.2; New |
| 6 | **A second machine, graphics API and a player build** | Everything on record is Direct3D 12, one laptop GPU, in the Editor. The crossover of the fused orders, the 0.1 ms per host and the eight-buffer limit may all differ on Vulkan, Metal and a standalone headset. An Animator was never measured for the comparison | P1 M6, departures |
| 7 | **Make the channel contract checkable** | A material and its host agree on slots by hand. A small channel-map asset named by the generator settings, the host and the material's builder; a generated sub-graph that exposes channels by name; and a message when a material reads a slot nothing writes | P1 M3, departures; Design §12.5 |
| 8 | **Secondary motion on a skinned model** (gap G7) | The simplest form is the Reactive Geometry backlog's: the simulation as a displacement on top of the skinned surface. For imported models add jiggle driven by the acceleration of the path samples a vertex is bound to, weighted by an authored attribute: flesh that lags behind the bone | Design §18; [Reactive Geometry backlog](../ReactiveGeometry/Backlog.md) item 6 |
| 9 | **Clips: events, root motion, more layers** | Markers on a Blender action exported as clip events that fire a Control Signals event (a footfall lights a ring); root motion that moves the host; additive layers and more than two; a Timeline clip track that scrubs by clip; closed paths in the twist solve; clips on curve paths (an armature only to animate, or curve shape keys baked as clips) | P1 M4, "not built"; Plan 2 M11 |
| 10 | **Region tooling** | A gizmo for centres, axes and pivots; region adjacency in the file, and a deformer shape that spreads from plate to plate (a crack that runs) | P1 M5, departures |
| 11 | **Import warnings the author needs** | Warn when a child chain's response does not start at zero (the junction kinks); detect a point that blends samples with nearly opposed tangents; say which later bones had their roll ignored | P1 M2, departures; Design §9.4 |
| 12 | **Fill the demo gaps** | A rejected file and its report; one model at two import settings; the displacement effect; an imported coral beside a generated tree under one route; the Displacement Channel Effect lighting what a vertex deformer moves; a ridge that swells by `Sharpness` (Plan 2 use case 5) | Demos §13 |
| 13 | **Harden the profile against a Blender upgrade** | The profile depends on undocumented exporter behaviour. A conformance target that builds every model on a new Blender and compares manifests and decoded arrays with stored expectations; then a spike of the fallback, a writer of our own, on one model | Design §17.2 |
| 14 | **A Unity-to-Blender writer for the same profile** | Lets a generated tree be opened and annotated in Blender, and gives the importer a round-trip test with no Blender in the loop | Overview 2026-12-08 §9 |

## 5. P3: later

### Motion

| Item | Note | From |
| --- | --- | --- |
| **Fused junctions on curve models** | A curve model that branches is separate swept tubes today (`FixtureCurveBranch`). Fuse them (voxel remesh, as the coral does) and bind the junction to the parent, as bones do (Design §9.3): the swept binding gives each point its own tube's path, which a fused junction no longer has | Plan 2 M11 |
| A matrix-palette skin | Reproduces Blender's skinning exactly, for rigs the frame-blend skin suits badly (faces, many short bones). Path deformers cannot layer on it | Design §17.8 |
| Many hosts in one dispatch | Each host costs about 0.1 ms. Batch the updates of hosts that share a model, or go further: **instances** of one model that share its rest buffers and differ only in pose and per-instance values. A grove of hundreds | P1 M6, "not built"; Design §17.13 |
| Motion vectors for imported geometry | Shader Graph's custom motion-vector output, fed with current minus previous position | P1 §2.2; Reactive Geometry backlog |
| **Pieces with weight** | A second region mode that keeps state: a plate thrown by a signal falls, turns, bounces on simple shapes and comes to rest; another signal calls every piece home. The stateless mode stays for anything a Timeline scrubs | P1 M5 ("no physics"); New |
| **Articulated pieces** | Regions with a parent region and a hinge: petals in whorls, a ribcage, clockwork, a folding fan. The hierarchy is authored in Blender as empties or bones and resolved per depth, as paths are | New |
| Soft pieces | A piece that bends a little under its own motion: a per-region bend about the hinge, scaled by distance from the pivot | New |
| **Growth along a path** | A per-sample scale and a per-path "grown length": a coral that grows from its root as a signal rises, branch after branch in the order the recipe baked, and shrinks back. Needs radius on samples, which phase 1 chose not to write | P1 M2, departures; New |
| Levels of detail from one recipe | The same paths and regions at several resolutions, switched by distance, so that deformers and routes are unchanged | New |
| Per-pixel looks that follow a drifting weight source | A source's own speed has no per-pixel twin, so a per-pixel front stays on the routed position while the per-vertex one drifts on. Write the source's effective position to the material each frame (a property the source sets on its host's renderer), or a channel that carries it | Phase 2 M9b; Design §12.5 |
| **Normal deltas for shape keys** | Kept (skinned) normals do not follow a key, so a shaped model shades right only with recomputed normals (one more dispatch). Carry a normal delta per key (Blender's shaped normals minus the rest's, as another `displacement`-like attribute of a direction kind) and add it in the skin and surface kernels as the position deltas are | Plan 2 §4.2; Phase 2 M13; Design §18 |
| Shapes on regions and the simulation | Region-bound and simulated models play no keys (Plan 2 §4.2 left them out). On regions a key would be applied in each piece's rest frame before its rigid motion; under the simulation, as a rest shape the springs pull towards | Plan 2 §4.2; Phase 2 M13 |
| Sparse shapes and blended layers | Shapes are dense (12 bytes per point per shape) and each playing layer is a dispatch. If a model with many local keys shows either to matter: store a key as its moving points only, and blend the unmasked layers in one dispatch | Plan 2 §4.3; Phase 2 M13 |

### What a file can hold

| Item | Note | From |
| --- | --- | --- |
| **Point clips** | Baked per-vertex animation from Blender (cloth, a fluid surface, a sculpted sequence) as a clip of positions, played as a pose under the vertex deformers and blended like a path clip. The profile needs a binary table that is not per vertex, so this is where an exporter extension or our own writer is settled | Design §5.6; New |
| Textures baked in Blender | Ambient occlusion, thickness and curvature maps, and a mask finer than the mesh: the third tier of looks. Needs UVs that survive import (gap G1) | Design §12.4 |
| A volume beside the surface | A signed distance grid of the rest shape, for collision of pieces, for fields in space round the model, and for fog that takes the model's shape | Overview 2026-12-08 §5.4, §9; New |
| Authored edge data | Creases and seams as they are, for cracks that follow panel lines exactly. The stock exporter drops the edge domain | Design §5.6 |
| Material *parameters* from Blender | Not materials: per-model values (a palette, an emission tint, a roughness) carried in the schema and bound to a Unity material's properties at import | New |
| A reader that runs in a player | The format assembly has no engine reference, so the reader could run outside the Editor: models chosen by the user of a built application. Reverses a decision of 2026-12-08, with its reason (keeping baking out of players) | Design §17.13; New |
| Look again at USD | It carries curves and typed attributes with interpolation natively. Worth a spike once curves, shape keys and volumes are all wanted in one file | Design §17.2 |

### Authoring

| Item | Note | From |
| --- | --- | --- |
| **Veins: paths discovered on a surface** | Use case 4 of phase 2 (Plan 2 §3.4), not built: *Edge Paths to Curves* over shortest paths on the blob, swept into raised veins bound to their own paths, which then pulse. Checks the path count and hierarchy against the node group's output. Needs `curves.from_evaluated` on a surface-derived curve set and a model with both a surface and curve paths | Plan 2 M10 |
| **Recipe parameters in Unity's import settings** | The importer shows a recipe's parameters (seed, branch count, plate count); changing one runs a headless Blender build and reimports. A generated model with sliders, without leaving Unity. Needs `BLENDER_PATH` and a build that takes a minute | New |
| **A Blender add-on panel for people** | Preflight issues as a list that selects the elements; the model's attributes with their ranges, viewable as colour; one button to export into the Unity project. The same package, used without an agent or a terminal | Plan 3 §2.3; New |
| **A preview in Blender of what Unity will do** | Geometry Nodes groups that imitate the path deformers and a band over an attribute, on the same bones and fields, so the author sees the sway and the front before exporting. It is approximate by nature; the parity fixture says how far off | New |
| **The agent as critic** | The loop already lets an agent capture a frame from Unity. Give it a brief ("the tips should lead, the base should hardly move"), a set of captures at chosen control values, and the recipe: it edits the recipe until the captures match the brief, and stores the captures as a visual regression | Overview §2.4; New |
| **A library of species** | Recipes as families, each with a seed and a few parameters: anemone, jellyfish, kelp, fern, bracket fungus, radiolarian, nautilus, feather, crystal cluster, ribcage, dandelion head. Each chosen because it exercises a different structure (rings, closed paths, hinged pieces, shells in a spiral) | New |
| Populations | One recipe, many seeds, the same topology: siblings that can be morphed into each other and shown as a crowd of individuals | New |
| A build that knows what changed | Hash each recipe with the package and skip targets that are up to date; build models in continuous integration and fail on a manifest that changes without the recipe changing | New |

### Instruments

These cross into other sections and need the owner's decision.

| Item | Note | From |
| --- | --- | --- |
| **A model you can play** | Each region of a shell is a pad: touching or striking it sends a note to the sound engine and a signal to its own deformer, so the plate that sounds is the plate that moves. Needs a source of touch (XR Interaction, or a mouse ray) and a bridge to Sound | New |
| **Models that sound like themselves** | Bake a few resonant modes per piece in Blender (from its size, thickness and shape, by a small eigenvalue problem on its mesh) and carry them as per-region values. Sound's planned modal resonator (its phase 4) takes them as the frequencies and decays of that piece. A big plate rings low and long, a splinter high and short | New; [Sound phase 4 plan](../Sound/Done/Phase4-FineGrainedControl.md) |
| Touch zones authored in Blender | Vertex groups and empties that say where a model can be pushed, grabbed or plucked, and what each does: a handle that bends a branch, a patch that dents | [Reactive Geometry backlog](../ReactiveGeometry/Backlog.md) P4; New |

## 6. P4: ideas

Each is a direction, not a task. None has been examined for cost.

### The model resonates

**Mode shapes as deformation bases.** A surface has natural shapes of
vibration: the eigenvectors of its mesh Laplacian. The first few are
broad bends and swells, the later ones fine ripples, and each is one
float per point. Bake a few dozen in Blender, and drive the weight of
each from a band of the music's spectrum: low modes from the bass, high
modes from the treble. The model then moves as an equaliser of its own
shape, with patterns like the sand figures on a vibrating plate, and
with no deformer placed by hand. It needs only what phase 2 plans
(attribute-weighted vertex deformers, or shape keys from attributes).

**Sympathetic models.** Two models whose modes are close answer the
same note; a scene tuned so that a chord lights one cluster of objects
and a different chord another.

### A model as a score

- **Choreography written from the track.** An agent reads a track's
  analysis (sections, bars, onsets) and writes the model's actions to
  it: a curl that lasts exactly the chorus, a snap on each downbeat.
  The clips are baked with the model, and the clip time slot is driven
  by the track's own position, so the animation cannot drift from the
  music.
- **Clips as phrases.** A set of short clips per model and a signal
  graph that chooses and cross-fades them by the music's energy and
  section: a vocabulary of gestures instead of one loop.
- **The model talks back.** Clip markers and region events as a source
  of control signals, so a model's own motion triggers light, sound or
  another model's motion.

### Growth, decay and change

- **A life in one attribute.** Arrival time baked from a growth
  simulation in Blender (an L-system, a diffusion-limited aggregate, a
  frost front), played forwards as growth and backwards as decay by one
  signal. Phase 2's arrival time is the first step; this is whole
  models that exist only as far as the music has grown them.
- **Metamorphosis.** Two models built by one recipe on shared topology,
  the second stored as a shape of the first with its own attributes and
  paths: a blob that becomes a coral over a song, structure and all.
- **Seasons.** A model with several states of its pieces (bud, leaf,
  autumn colour, bare) as per-region values, moved between by a slow
  signal across a set of tracks.
- **Wear.** A persistent per-vertex channel that records where a model
  has been struck most over a session and shows it as patina.

### Any mesh becomes reactive

**An automatic annotator.** Given a mesh from anywhere (a scan, a
download, a sculpt), the package proposes its structure: a curve
skeleton and weights from Blender's own tools, regions from connected
parts and sharp creases, a base and tips from the skeleton's ends,
distance fields from those. An agent reviews the proposal in the
viewport, corrects it, and exports. The hand markup of phase 3 is the
manual half of this; the preflight already says what a mesh must be.

**Captured things.** Photogrammetry of a real object, decimated and
annotated automatically, with its texture: a real shell that shatters,
a real branch that sways.

### Beyond one surface

- **Strands.** Hair, grass, cables and tentacles too thin to be tubes,
  as line geometry driven by the same paths. Waits on line topology in
  Reactive Geometry.
- **Points and splats.** Point clouds and Gaussian splats with
  attributes, bound to paths and regions like vertices: a splat capture
  that bends.
- **Volumes.** Smoke or fog baked in Blender as a small volume
  sequence, advected by the same fields that move the surface.
- **Lettering.** Text set in Blender with one region per glyph and an
  order per line, so lyrics lift, turn and scatter on the beat. Control
  Signals already puts labels of a track's analysis on screen as flat
  text.
- **A stage.** A model of a set whose regions are panels and fixtures:
  the light show as channels, the moving scenery as regions, authored
  in one file.

### Crowds and places

- **Flocks.** Hundreds of instances of one animated model, each with a
  clip phase and a path through space, moved by fields in the scene.
- **A garden that persists.** Models placed and grown over many
  sessions, saved with what the music did to them.
- **Scatter at run time.** The scatter of phase 3 done in Unity: pieces
  that appear on a body where a signal says, instead of where a node
  group put them.

### Round trips and other places

- **Unity performs, Blender renders.** Record a performance (the posed
  paths, the region transforms, the channels, per frame) and write it
  back as an animated file that Blender opens, for a path-traced render
  of exactly what the music did.
- **The profile as an open format.** Publish the profile, with the
  conformance models; a reader for the web viewer of the audio
  pipeline's repository, which already shows analyses in a browser, so
  that a model and its attributes can be inspected without Unity; and
  readers for other engines.
- **Tuned recipes.** An agent searches a recipe's parameters against a
  measure (a budget, a silhouette, how evenly a front crosses the
  model), using the import report and captures as its feedback.

## 7. Small fixes

| Fix | From |
| --- | --- |
| Unity 6.7 analyzer warnings (UAL0010, UAL0013) in the importer package and in the builders under `Unity/Assets/Editor`: mark each type with static fields, as the Reactive Geometry backlog describes for procgeo. Warnings only | Move to Unity 6000.7.0f1, 2026-12-15 (`Unity/AGENTS.md`) |
| `ImportedPerformanceTests.DemoModelMeetsBudget` and `MovingShell_DoesNotAllocate` measure allocation with `GC.GetAllocatedBytesForCurrentThread`, which returns 0 in this Editor whatever is allocated: they prove nothing about allocation. Use the profiler counter, as `FieldModelMeetsBudget` does (phase 2 M9b) and `ShapedModelMeetsBudget` (M13) do | Phase 2 M9b; Reactive Geometry Design §13.1 |
| `SkinningCostSpike` uses the obsolete `PlayerSettings.gpuSkinning`; it is listed in the Reactive Geometry backlog and matters for item 3 here | Reactive Geometry backlog §7 |
| The Console warns at import that some `.rglb.meta` files name ScriptedImporter version 1, below the importer's minimum of 2. The assets import correctly; reimporting the models (or reserializing their `.meta` files) would remove the warning | Seen through phase 2, 2026-12-16 |
| The table "What is installed (2026-12-08)" in `Blender/README.md` will go stale at the next Blender or add-on update; date it again then | `Blender/README.md` |
| The first commit of the models holds them as ordinary files (about 3.6 MB); later commits hold Git LFS pointers. Nothing to do unless the history is ever rewritten | Overview 2026-12-08 §12 |
