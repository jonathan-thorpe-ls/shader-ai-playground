# Model Importer - Demos

The demo scenes of the model importer: what each one shows, how to
build and run it, what it needs, and how it was last checked. Scenes
and their assets are under `Unity/Assets/Scenes/ModelImporter/`
(`ReactiveGeometry/Assets/TestScenes/ModelImporter` when they were
built, and `Unity/Assets/TestScenes/ModelImporter` for part of
2026-12-15). The models they use are under `Unity/Assets/Models/`. For
how imported models work, see [Design](Design.md).

**Status of this page:** 9 scenes, all listed as current; none is
known to be broken and none has been replaced. The first six were built and
checked by hand in Play Mode on 2026-12-08, on Unity 6000.6.9f1 in the
former `ReactiveGeometry` project, and the checks made then are given
with each scene. On 2026-12-15 the project moved to Unity 6000.7.0f1
and the scenes moved to this folder with their `.meta` files (GUIDs
kept); the builders name the new folder. The importer's 87 Edit Mode
tests passed after the move. **No run of these scenes is on record
since the move, and no test opens them.** Playing each once is the
first check in the [Backlog](Backlog.md).

Scenes 7 to 9 were added on 2026-12-16 by model importer phase 2:
`08_ImportedCurves` (M11), `07_ImportedFields` (M9b), which also added
a fourth station to scene 4, and `09_ImportedShapes` (M13). All three
were built and rendered from the command line, not played by hand;
scenes 7 and 9 are the scenes with a test (§14).

## Contents

1. [Before you open a scene](#1-before-you-open-a-scene)
2. [All scenes](#2-all-scenes)
3. [`01_ImportedBlob`: a model run by the simulation](#3-01_importedblob-a-model-run-by-the-simulation)
4. [`02_ImportedCoral`: paths from bones](#4-02_importedcoral-paths-from-bones)
5. [`03_ImportedGlow`: channels](#5-03_importedglow-channels)
6. [`04_ImportedClips`: clips as a pose](#6-04_importedclips-clips-as-a-pose)
7. [`05_ImportedShell`: regions](#7-05_importedshell-regions)
8. [`06_ImportedGrove`: cost](#8-06_importedgrove-cost)
9. [`07_ImportedFields`: fields that move and shade](#9-07_importedfields-fields-that-move-and-shade)
10. [`08_ImportedCurves`: paths drawn as curves](#10-08_importedcurves-paths-drawn-as-curves)
11. [`09_ImportedShapes`: shape keys played](#11-09_importedshapes-shape-keys-played)
12. [The models](#12-the-models)
13. [What no scene shows](#13-what-no-scene-shows)
14. [Tests](#14-tests)
15. [Keeping this page current](#15-keeping-this-page-current)

## 1. Before you open a scene

- **Unity 6000.7, the `Unity/` project.** A GPU with compute shaders is
  required; everything on record ran on Direct3D 12.
- **The scenes are generated.** Each has a builder under the menu
  **Sonosthesia > Model Importer**, in `Unity/Assets/Editor/`. Running
  a builder writes the scene and its assets afresh, so a scene that
  breaks is rebuilt, not repaired. Do not hand-edit a scene and expect
  the edit to survive.
- **The models are generated too**, by `Blender/build.py` from the
  recipes in `Blender/recipes` (§12). They are committed (in Git LFS),
  so Blender is not needed to open a scene.
- **Geometry appears in Edit Mode; it moves only in Play Mode.**
- **Timelines.** Scenes 2 to 5 and 7 to 9 are driven by a Timeline with a Control
  Curve track through a control graph. Pause the director and scrub to
  see what follows the Timeline and what runs on a clock of its own.
- **The panel** in scenes 1 to 3 uses the panel settings, theme and
  style sheet at the root of `Unity/Assets/Scenes/ReactiveGeometry`,
  which the Reactive Geometry scenes share.
- **Rebuilding a model with a scene open** regenerates the hosts that
  use it, in Edit Mode, with no manual step.
- **Routes name a Geometry Control Slots** beside each driven component
  (package `com.sonosthesia.procgeo.signals`), not the component itself.
  Builders 2 to 5 were changed and rerun for this by
  [Reactive Geometry phase 7](../ReactiveGeometry/Done/Phase7-ReliabilityAndMusic.md)
  (M10, 2026-12-16).

## 2. All scenes

Status values: **Current** (believed to work and to show the present
state), **Obsolete** (broken or replaced: the row says what to open
instead).

| Scene | Shows | Builder (menu **Sonosthesia > Model Importer**) | Status | Last checked |
| --- | --- | --- | --- | --- |
| `01_ImportedBlob` | A welded model with imported mass and weights under the neighbour simulation; its attributes as colour | *Create Imported Blob Demo* (`ModelImporterDemoBuilder.cs`) | Current | Played by hand 2026-12-08 (6000.6) |
| `02_ImportedCoral` | Bone chains as paths; path deformers driven by a Timeline through a control graph | *Create Imported Coral Demo* (`ModelImporterPathDemoBuilder.cs`) | Current | Played by hand 2026-12-08, with an edge-length measurement at the extremes of the sway. Rebuilt 2026-12-16 (Reactive Geometry phase 7 M10): every route reaches a Geometry Control Slots with no problem; not played since |
| `03_ImportedGlow` | Static and dynamic channels read by a Shader Graph; glow driven by an audio analysis | *Create Imported Glow Demo*, *Create Channel Glow Shader Graph* (`ModelImporterGlowDemoBuilder.cs`) | Current | Played by hand 2026-12-08; the dynamic stream read back. Rebuilt 2026-12-16 (Reactive Geometry phase 7 M10): every route reaches a Geometry Control Slots with no problem; not played since |
| `04_ImportedClips` | Blender actions played as a pose, scrubbed, weighted, cross-faded, with a deformer on top; on the first tentacle, a band that slides a bulge to the tip and lights it (phase 2, use case 4) | *Create Imported Clips Demo* (`ModelImporterClipDemoBuilder.cs`; its material's graph by *Create Field Shader Graphs*) | Current | Played by hand 2026-12-08. Rebuilt 2026-12-16 (Reactive Geometry phase 7 M10), and again the same day with the band (model importer phase 2 M9b): no console warning, frames at 4 s and 7 s rendered from the scene camera and looked at; not played since |
| `05_ImportedShell` | Regions moved as rigid pieces; a band and a front over a per-region order; activity as glow | *Create Imported Shell Demo*, *Create Shell Plates Shader Graph* (`ModelImporterRegionDemoBuilder.cs`) | Current | Played by hand 2026-12-08. Rebuilt 2026-12-16 (Reactive Geometry phase 7 M10): every route reaches a Geometry Control Slots with no problem; not played since |
| `06_ImportedGrove` | What an update costs; skinned normals; skipping what is out of view | *Create Imported Grove Demo* (`ModelImporterPerformanceDemoBuilder.cs`) | Current | Played by hand 2026-12-08; frame time averaged over 400 frames |
| `07_ImportedFields` | Fields baked by Geometry Nodes move and shade four models: a frost spreading over the blob, ripples round a horseshoe along its surface beside a twin whose ripples follow straight-line distance, fins that flutter and let light through, pulses running out over the coral with a fading trace | *Create Imported Fields Demo*, *Create Field Shader Graphs* (`ModelImporterFieldDemoBuilder.cs`) | Current | Built 2026-12-16 from the command line with no console warning; frames at 3, 6 and 9 s rendered from the scene camera and looked at; `ImportedFieldsSceneTests` plays it from code. Not played by hand |
| `08_ImportedCurves` | Paths drawn as curves in Blender, no armature: a closed ring, a hand-drawn ribbon with tilt, a bed of 200 strands grown by a node group; path deformers driven by a Timeline | *Create Imported Curves Demo* (`ModelImporterCurveDemoBuilder.cs`) | Current | Built 2026-12-16 from the command line with no console error, every route reaching its slots; one frame rendered from the scene camera and looked at. Not played by hand |
| `09_ImportedShapes` | Shape keys sculpted in Blender, played by control signals: four keys on a blob driven by an audio analysis, a bulge that travels along a curling tentacle under a band and lights it, the coral's tips opening behind a front | *Create Imported Shapes Demo* (`ModelImporterShapeDemoBuilder.cs`) | Current | Built 2026-12-16 from the command line with no new console warning; frames at 2, 4.5 and 6.5 s rendered from the scene camera and looked at; `ImportedShapesSceneTests` plays it from code. Not played by hand |

**Where to start:** `03_ImportedGlow` shows the most in one place (a
skinned model, motion from a Timeline, and light driven by audio).
`05_ImportedShell` is the one to scrub backwards.

To build every scene from the command line, with the Editor running
(`Unity/AGENTS.md` has the set-up):

```bash
U=~/AppData/Local/Unity/bin/unity
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Blob Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Coral Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Glow Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Clips Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Shell Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Grove Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Field Shader Graphs"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Fields Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Curves Demo"
$U command editor invoke_menu --path "Sonosthesia/Model Importer/Create Imported Shapes Demo"
$U command console get --level warn --tail 50 --json
```

## 3. `01_ImportedBlob`: a model run by the simulation

`Assets/Models/Blob.rglb`: a welded blob of 2,562 points, generated
through the ordinary host and run by the neighbour simulation.

- The mass the simulation integrates with and the deformation weight
  the graph pulse is scaled by both come from the file.
- The buttons colour the mesh by each per-point scalar the model
  carries, over the range the file declares.
- An impulse is applied every 1.2 s, and by the **Impulse** button. A
  graph pulse runs from the base.

**Needs:** `Blob.rglb`; the shared panel settings;
`ImportedModelDemoController.cs` in the scenes folder.

**Do and expect:**

1. Enter Play Mode. The blob renders lit, pulses from its base, and
   wobbles when an impulse lands.
2. Press each attribute button. Stiffness and distance from root shade
   smoothly; mass is highest at the base; deformation weight is zero at
   the base and one at the top.
3. Select `Assets/Models/Blob.rglb`: the Inspector shows 2562 points,
   5120 triangles, 7680 edges, four regions and a UV-seam warning.
4. Rebuild the model (`Blender/build.py`) with the scene open: the host
   regenerates on reimport.
5. Check the Console for import, validation or buffer errors.

**Checked when built:** no invalid simulation values, live motion
within the displacement limit, no console errors.

## 4. `02_ImportedCoral`: paths from bones

`Coral.rglb` and `Tentacle.rglb`. Both carry an armature, which the
import turns into paths: nine for the coral (a trunk, four branches,
four twigs), one for the tentacle. Nothing in the scene is simulated;
the ordinary path deformers move the models.

- A Timeline with a Control Curve track drives a control graph
  (`ImportedCoral.controlgraph`), whose outputs are routed to the
  deformers' control slots: bend and wave on the coral, bend and twist
  on the tentacle.
- How far each part moves comes from the response values authored on
  the bones: the coral's base and the start of every branch are held.
- The buttons colour the coral by its imported scalars. There is no
  impulse button, because a path-driven host has no simulation.

**Needs:** the two models; `ImportedCoral.controlgraph`,
`ImportedCoral.playable`; the shared panel settings.

**Do and expect:**

1. Enter Play Mode. The coral sways from its base and ripples; the
   tentacle swings and twists about its own axis. Both loop every 8 s.
2. Watch the junctions: branches stay attached to the trunk and twigs
   to their branches, and the surface around a junction stretches
   smoothly without tearing or folding. A branch swinging in front of
   the trunk can look like a tear in a still image; it is not.
3. The status text reads "Paths: 9 with 43 samples".
4. Select `Assets/Models/Coral.rglb`: the Inspector shows 13330 points
   and "Paths: 9 from 34 bones, 43 samples, 3 level(s)". Raise
   **Samples Per Bone** in the import settings and apply: the sample
   count grows and the motion stays the same shape, only smoother.
5. On the coral host, turn **Use Paths** off in the generator settings:
   the model stops moving and behaves like a static import.
6. Check the Console for import, validation or buffer errors.

**Checked when built:** at the two extremes of the sway, no console
errors or warnings, no control route problems, finite path motion, and
every triangle edge of the coral between about 0.45 and 1.5 times its
rest length (measured by reading the final positions back).

## 5. `03_ImportedGlow`: channels

The coral again, with its own material, `ChannelGlow.mat`, whose shader
is the Shader Graph `ChannelGlow.shadergraph`. The graph reads
**channels**: per-vertex values carried in spare vertex attributes of
the mesh.

| Channel | Where the graph reads it | Written by |
| --- | --- | --- |
| `DistanceFromRoot` | UV1 x | The model, once (a static channel in the generator settings) |
| `TipWeight` | UV1 y | The model, once |
| `Glow` | Vertex colour, red green blue | Two **Attribute Band Channel Effect** components, every frame |
| `Motion` | Vertex colour, alpha | A **Path Sample Channel Effect**, every frame |

- Base colour runs from the root colour to the tip colour along
  `DistanceFromRoot`, and `TipWeight` is the smoothness.
- A cyan band travels from root to tip. Its brightness follows an
  envelope started by each peak of an audio analysis (XAS) track.
- The tips glow warm with the loudness (RMS) of the same track.
- Branches pick up a violet tint as they move away from their rest
  position.
- Motion is the bend and wave of the second scene, from a curve track
  on the same Timeline.
- The Shader Graph is generated too (*Create Channel Glow Shader
  Graph*), through `Assets/Editor/ShaderGraphWriter.cs`. Edit it in the
  Shader Graph window to experiment; running the builder writes it
  afresh.

**Needs:** `Coral.rglb`; the Control Signals pulse-envelope fixture
(the version 1 XAS file written by the Control Signals phase 4 builder,
which this builder calls); `ImportedGlow.controlgraph`,
`ImportedGlow.playable`, `ImportedGlow-Xas.asset`; the shared panel
settings. It plays a fixture, not music: there is no audio to hear.

**Do and expect:**

1. Enter Play Mode. The coral is lit, darker at the root than at the
   tips, and sways as in the second scene.
2. A cyan band climbs from the root and splits into every branch. It
   brightens sharply on each audio peak and fades between them.
3. The tips glow orange, brighter and dimmer over a four-second cycle
   (the loudness of the fixture track).
4. Branches turn violet at the extremes of the sway and lose the tint
   as they pass through rest.
5. Select the coral. Under **Channels** the host lists `Glow` and
   `Motion` as dynamic channels and reports no problems. Rename the
   channel on one effect to something undeclared: the effect's
   Inspector and the host both say the channel is unknown, and the
   other effects keep working.
6. Change **Glow Intensity** or the colours on `ChannelGlow.mat` while
   playing: the look changes at once, with no regeneration.
7. Give the host a material that uses
   **Sonosthesia/ProcGeo/ChannelDebug** and pick a slot: the raw
   channel values show as colour.
8. Press an attribute button, then **Lit**: the debug view replaces the
   glow material and **Lit** brings it back.
9. Check the Console for import, validation, route or buffer errors.

**Checked when built:** no route problems, no channel problems, no
console errors; the rendered frame shows the band, tip glow and motion
tint, and the dynamic stream read back from the mesh holds the values
the effects should have written.

## 6. `04_ImportedClips`: clips as a pose

Three copies of `AnimatedTentacle.rglb`, a tentacle whose armature
carries two Blender actions: **Curl** (3 s, a bend that travels to the
tip) and **Swirl** (4 s, the bones turn about their length while
leaning). Each copy has a **Path Clip Player**, which plays a clip as
the shape the path deformers add to.

| Tentacle | Shows |
| --- | --- |
| Left, `Tentacle (clock)` | Curl on the player's own clock. A Timeline curve is routed to `procgeo.clip.speed`. A **Path Wave Deformer** on the same host ripples the tentacle while it curls: deformers add to the animation. Since phase 2 (M9b, use case 4) it also carries a band: one **Attribute Weight Source** (a band over `DistanceFromRoot`, its position routed from `squeeze`) drives a **Vertex Attribute Offset Deformer** along the normal (a bulge), a second on the child *Push Along The Flow* along `FlowDirection`, and an **Attribute Band Channel Effect** that lights it; its material (`FieldPeristalsis`) scrolls a cloud along the surface ahead of the band, whose position the same signal writes through a **Material Property Control Slot** |
| Middle, `Tentacle (scrubbed)` | Swirl with **Playing** off. One curve is routed to `procgeo.clip.time` and scrubs the clip forwards, holds, and runs it back twice as fast; another is routed to `procgeo.clip.weight` and fades the clip in from the rest shape and out again |
| Right, `Tentacle (cross-fade)` | Curl and Swirl in turn. `ClipCrossFadeDemo` calls `PathClipPlayer.Play(name, 1)` every three seconds and the player fades between them |

The Timeline loops every 12 seconds.

**Needs:** `AnimatedTentacle.rglb`; `ImportedClips.controlgraph`,
`ImportedClips.playable`; `ClipCrossFadeDemo.cs` in the scenes folder;
for the band, `FieldPeristalsis.shadergraph` (*Create Field Shader Graphs*)
and the tentacle's `FlowDirection` (rebuilt 2026-12-16).

**Do and expect:**

1. Enter Play Mode. All three tentacles move, smoothly and without the
   surface tearing or flipping; their bases stay put.
2. Left: the curl speeds up and slows down over the Timeline's 12
   seconds, and between about 3 and 9 seconds a fine ripple runs along
   it on top of the curl.
   A bright band climbs from the root to the tip over ten seconds,
   swelling the tentacle where it is; ahead of it the surface carries a
   drifting pattern, behind it none.
3. Middle: for the first second and a half the tentacle rises from its
   rest shape into the swirl; it then follows the Timeline (pause the
   director and scrub: the tentacle follows the playhead); in the last
   second and a half it sinks back to rest.
4. Right: every three seconds the motion changes character over one
   second, without a jump.
5. Select a tentacle. The **Path Clip Player** lists "Clips: Curl (3 s,
   loops), Swirl (4 s, loops)". Type a clip name the model lacks: the
   box turns into a warning naming the clips it has, and the tentacle
   rests.
6. Select `Assets/Models/AnimatedTentacle.rglb`: the Inspector shows
   one line per clip with its length, frame count and rate. Outside
   Play Mode, lower **Clip Frame Rate** in the import settings and
   apply: the frame counts drop and the tentacles in the open scene
   regenerate.
7. Check the Console for import, validation, route or buffer errors.

**Checked when built:** no route problems, no player problems, no
console errors. With the band (2026-12-16): no console warning, and
frames rendered at 4 s and 7 s show the band and its bulge part way up
the curling tentacle.

## 7. `05_ImportedShell`: regions

`Shell.rglb`: a sphere broken into 40 plates, each a closed part with
its own points, around a glowing core. The model is hosted with **Use
Regions** on, so it is moved neither by paths nor by the simulation but
as 40 rigid pieces, each about its own centre.

| Object | Does |
| --- | --- |
| `Wave`, a **Region Motion Deformer** (Band) | Plates near the band's position lift along their axis and turn about it |
| `Shatter`, a **Region Motion Deformer** (Front) | Plates the front has passed fly outwards, tumble and shrink |
| **Region Activity Channel Effect** on the shell | Writes how strongly each plate is driven into the `Glow` channel, which `ShellPlates.shadergraph` adds as emission |

- Both deformers travel over `RegionOrder`, a value per plate that the
  recipe sets to 0 at an impact point and 1 on the far side.
- A Timeline with a Control Curve track (14 s, looping) drives three
  curves through `ImportedShell.controlgraph`: the band's position (out
  and back in the first six seconds), the front's position (out from
  6.5 s, held, back by 13.5 s) and the glow's gain (lowered while the
  shell is apart).
- The shader also reads two static channels from UV1: `RegionOrder`
  shades the plates from near to far, and `Outside` darkens their inner
  faces.
- The Shader Graph is generated (*Create Shell Plates Shader Graph*).

**Needs:** `Shell.rglb`; `ImportedShell.controlgraph`,
`ImportedShell.playable`; `ShellPlates.mat`, `ShellPlates.shadergraph`,
`ShellCore.mat`.

**Do and expect:**

1. Enter Play Mode. For the first six seconds a ring of plates lifts
   and glows orange; it travels from one side of the shell to the other
   and back. Plates move whole: none bends, and none stretches towards
   a neighbour.
2. From about 6.5 s the shell comes apart, starting at the same side.
   The plates tumble, each its own way, and shrink; the core shows
   through. They return and the shell is closed again before the loop
   restarts.
3. Pause the director and scrub the Timeline backwards: the shell shows
   the same shape at the same time in either direction.
4. Select the shell. The host's summary line counts 40 regions, the
   **Region Deformation** section replaces the simulation one, and no
   channel problems are listed.
5. On `Wave`, change **Attribute** to a name the model lacks: the
   Inspector says the geometry has no such attribute, and the band
   stops moving plates while `Shatter` keeps working.
6. In the generator settings turn **Use Regions** off and regenerate:
   the shell stays closed, both deformers say the geometry is not
   region-bound, and the host lists the activity effect as a channel
   problem.
7. Select `Assets/Models/Shell.rglb`: the Inspector reads "Regions: 40,
   separate pieces, axes from RegionAxis".
8. Check the Console for import, validation, route or buffer errors.

**Checked when built:** 40 regions, no route problems, no channel
problems, no console errors.

## 8. `06_ImportedGrove`: cost

What an update costs, and two ways to pay less. Twenty-four models
stand in a ring around a camera that turns on the spot: twelve
`Coral.rglb` with a **Path Wave Deformer**, and twelve
`AnimatedTentacle.rglb` playing `Curl` or `Swirl` under a small wave:
169,392 points in all. Each moves in its own time.

| Setting | In this scene | Does |
| --- | --- | --- |
| **Normals** (generator settings, **Path Deformation**) | Skinned | The model keeps the normals Blender wrote, turned with its paths, instead of recomputing them from faces every frame |
| **Update When Offscreen** (host) | Off | A model no camera sees skips its update; its clocks still run, so it is in step when it comes back |
| **Maximum Displacement** (generator settings, **Path Deformation**) | 0.25 | The host pads its bounds by this much, and a model is in view when its bounds are. With the default of 2, most of the ring would count as in view |

`Grove Demo` (`ImportedGroveDemo.cs`) turns the camera and draws a
panel: the number of models and points, how many models updated in the
last frame and how many were skipped, the dispatches one model's
pipeline takes without its deformers, and the frame time. Three buttons
switch the normal mode, the skipping and the turning. The light casts
no shadows: a model behind the camera whose shadow fell into view would
have to be updated.

**Needs:** `Coral.rglb`, `AnimatedTentacle.rglb`;
`ImportedGroveDemo.cs` in the scenes folder.

**Do and expect:**

1. Open the scene with the Game view in front of the Scene view (a
   model the Scene view shows counts as seen) and enter Play Mode.
   Corals sway and tentacles curl as the camera turns past them.
2. The panel reads "24 models"; about 7 to 9 are updated and the rest
   skipped, and the two numbers change as the camera turns.
3. Watch a model enter at the edge of the view: it is already moving,
   in step with its neighbours, and never appears frozen in an old
   pose.
4. Press **Out of view: skipped**. The panel now counts 24 updated and
   0 skipped. Press it again.
5. Press **Normals: skinned**. The dispatch count on the panel rises by
   one, and the shading hardly changes. Press it again.
6. Press **Camera: turning** to stop the camera; the counts hold still.
7. Bring the Scene view forward beside the Game view and look at the
   whole ring: every model it shows is updated, whatever the Game view
   sees.
8. Check the Console for import, validation or buffer errors.

**Checked when built:** 24 models generated, no clip-player problems,
no console errors; 7 to 9 models update and 15 to 17 are skipped as the
camera turns. Averaged over 400 frames, three times each way, a frame
took 4.5 to 5.5 ms with skipping and 5.4 to 6.4 ms without: about 1 ms
for the 16 models spared, and no more exact than that in the Editor.

## 9. `07_ImportedFields`: fields that move and shade

Four models carry fields that Geometry Nodes computed in Blender
([Design](Design.md) §6.4), and the deformers, channel effects and
materials of phase 2 read them ([Design](Design.md) §8.4, §12.3 to
§12.5). Each model has a Shader Graph of its own, generated by the
builder from `ShaderGraphWriter`'s helpers. A control graph fed by a
12-second looping Timeline drives them.

| Station | Model and fields | Moves | Looks |
| --- | --- | --- | --- |
| `Frost (Blob)`, left | `Blob.rglb`; `ArrivalTime` from the top and, later, one side | An **Attribute Weight Source** (a front over `ArrivalTime`) drives a **Vertex Attribute Offset Deformer**: the surface swells behind the front and stays raised | Per pixel (`FieldFrost`): a pale coat with a crystal pattern behind the front and a bright rim on it. Per vertex: glitter (an **Attribute Noise Channel Effect** on a second source, a band on the front's edge, child *Frost Edge*) into a **Trail Channel Effect**, so it fades behind the front. One signal (`frost`) places the two sources and the coat |
| `Ripple Along The Surface`, `Ripple In A Straight Line`, centre left | `Horseshoe.rglb`; `SurfaceDistance` on the first, `GuideDistance` (straight-line distance from the first foot) on the second | A **Vertex Attribute Wave Deformer** with that field as its phase: on the first the ripples go up one leg, round the arch and down the other; on the second they reach the second leg across the gap | An **Attribute Wave Channel Effect** following the deformer lights the crests (`FieldRipple`, vertex colour R); thin rings per pixel between them, their phase routed (`rings`) |
| `Fins (Finned)`, centre right | `Finned.rglb`; `Thickness`, `Sharpness` | A **Vertex Attribute Noise Deformer** weighted by inverted `Thickness` (0.035 to 0.25 m): the fins flutter, the body is still | Light through the fins and a highlight on their edges per pixel (`FieldFins`); a shimmer over the thin parts (the noise channel effect, same field) |
| `Nerves (Coral)`, right | `Coral.rglb`; `SurfaceDistance` from the root, `ArrivalTime` from three places | Nothing | Sharp rings over `SurfaceDistance` (the wave channel effect, sharpness 24) run out from the root and leave a fading trace (a trail); the base colour runs with `ArrivalTime` under a cloud scrolling along the surface (`FieldNerves`, `drift` routed) |

The blob carries the panel of `ImportedModelDemoController`. The
material properties are written by **Material Property Control Slot**
components on a child *Material Properties* of each host.

**Needs:** `Blob.rglb`, `Horseshoe.rglb`, `Finned.rglb`, `Coral.rglb`
as built on 2026-12-16 (the blob, coral and horseshoe gained fields
then: build them with `Blender/build.py` if the builder reports a field
missing); `ImportedFields.controlgraph`, `ImportedFields.playable`, the
four `Field*.shadergraph` graphs and their materials, all written by the
builder.

**Do and expect:**

1. Open the scene. In Edit Mode the five models stand at rest.
2. Enter Play Mode. Over eight seconds the frost spreads from the top of
   the blob and, a little later, from its side; the surface swells
   behind it, a bright line runs along its edge with glitter that fades
   behind it, and it melts back before the loop.
3. The two horseshoes ripple. On the left one the crests follow the
   tube round the arch; on the right one they cross from the first leg
   to the second at the same moment, as if the gap were not there. The
   crests glow; fine rings move between them.
4. The fins flutter and glow orange where they are thin; the body stays
   still. Between about 3 and 7 seconds the flutter and the shimmer are
   strongest.
5. Rings of light run up the coral from its root and leave a pink
   trace; they stop between 5 and 7 seconds and start again.
6. Pause the director and scrub: the frost, the ripple amplitude, the
   rings and the drift follow the playhead; the noise, the wave crests'
   travel and the trail keep their own clocks.
7. Check the Console for import, validation, route or channel problems.

**Checked when built:** the builder ran with no console warning.
Frames at 3, 6 and 9 seconds, rendered from the scene camera after
playing the Timeline from code, show the frost part way and nearly
complete, crest glows and rings on both horseshoes, glowing fins on a
still body, and pulses with their trace on the coral.
`ImportedFieldsSceneTests` passes (§14). The scene was not played by
hand; that is in the [Backlog](Backlog.md).

## 10. `08_ImportedCurves`: paths drawn as curves

Three models whose paths were drawn as curves in Blender and travel in
the file without an armature ([Design](Design.md) §5.7 and §9.6). Each
is hosted on paths like the coral, with path deformers routed from a
control graph fed by a 12-second looping Timeline.

| Model | Path | Deformers and what drives them |
| --- | --- | --- |
| `Imported Ring`, left, stood up to face the camera | A (2, 3) torus knot on **one closed path** of 120 samples | A **Path Wave Deformer** (`run`, 0 to 0.12): the wave runs round the loop with no end to stop at and no seam where the path closes. A **Path Twist Deformer** (`turn`, -180 to 180 degrees) turns the tube about the path |
| `Imported Ribbon`, centre | A Bezier curve drawn with handles and hand-set tilt, resampled to 48 samples; a thin elliptical band, so both faces show | A **Path Bend Deformer** (`turn`, 50 to -50 degrees) and a **Path Twist Deformer** (`run`, 0 to 160 degrees): the drawn tilt is the rest shape, and the twist adds to it |
| `Imported Kelp`, right | 200 open paths of 8 samples, grown by a Geometry Nodes group (roots on a jittered grid, random heights, bent by noise) | One **Path Noise Deformer** (`sway`, 0 to 0.25) sways every strand, and one **Path Attractor Deformer** (`pull`, 0 to 0.6) draws them all towards a point above and left of the bed, from 5 s to 10 s of the loop |

The ring carries the panel of `ImportedModelDemoController`.

**Needs:** `Ring.rglb`, `Ribbon.rglb`, `Kelp.rglb`; the shared panel
settings at the root of `Unity/Assets/Scenes/ReactiveGeometry`.

**Do and expect:**

1. Open the scene. In Edit Mode the three models stand at rest: a knot,
   a curled band, and a bed of thin strands.
2. Enter Play Mode. The wave runs round the ring without a seam, and
   the ring twists one way and then the other; the ribbon bends and
   twists; the kelp sways, and between 5 s and 10 s of the loop leans
   towards the upper left and comes back.
3. Pause the director and scrub: the deformers follow the Timeline, and
   the kelp's noise keeps its own clock.
4. Select a model and read its asset's Inspector: "Paths: N from curves
   (k closed)".
5. Check the Console for import, validation or route problems.

**Checked when built:** the builder ran with no console error and every
route reached its Geometry Control Slots. One frame rendered from the
scene camera, with the deformers set by hand to mid values, showed the
three models where they belong and none torn or inside out. The scene
was not played by hand; that is in the [Backlog](Backlog.md).

## 11. `09_ImportedShapes`: shape keys played

Shape keys sculpted in Blender, played by the shape stage of phase 2
([Design](Design.md) §5.8, §8.5). Each key is a **Shape Key Deformer**
whose weight, and for two of them whose mask, a control graph drives.
The graph is fed by an audio analysis and two Timeline curves, over an
8-second loop (the length of the analysis).

| Station | Model and keys | What drives it | Shows |
| --- | --- | --- | --- |
| `Four Shapes (Blob)`, left | `Blob.rglb` on the surface stage; Swell, Spikes, Lobes, Pinch, one deformer each on a child | The analysis: the low band to Swell (−0.6 to 1.6, so it shrinks below 0 and overdrives past 1), the high band to Spikes, the loudness to Lobes, and each main peak, through an envelope, to Pinch | Shapes as control targets; four keys adding up; weights outside 0 to 1 (use cases 1 and 4) |
| `Swallow (Animated Tentacle)`, centre | `AnimatedTentacle.rglb` on its paths, curling (clip Curl at half speed, weight 0.8); Bulge | One **Attribute Weight Source** (a band 0.1 wide over `DistanceFromRoot`) is the Bulge's mask and the place of an **Attribute Band Channel Effect** that lights it (`ChannelGlow`). The `swallow` curve moves the band from the tip (1.1) to the root (−0.1) over the first 6 s | A shape that travels; a key under the skin and on top of a clip; a glow that rides with it (use case 2) |
| `Bloom (Coral)`, right | `Coral.rglb` on its paths; Open, sculpted at the twigs' tips only | The key's own mask, a front 0.15 wide over `ArrivalTime`. The `bloom` curve moves it from −0.15 to 1.15 by 4 s, holds until 5.5 s, and takes it back by 7.5 s | A mask from a baked field; a local key: the tips open from the base outwards, then close (use case 3) |

The blob carries the panel of `ImportedModelDemoController`.

**Needs:**

- `Blob.rglb`, `AnimatedTentacle.rglb` and `Coral.rglb` as built on
  2026-12-16, after M13 gave them their keys. The builder stops and
  names the model if a key is missing: rebuild it with
  `Blender/build.py`.
- The Control Signals Phase 4 analysis fixture, which the builder
  rewrites (`StreamingAssets/ControlSignalsPhase4/PulseEnvelopes.xas`)
  and refers to as `ImportedShapes-Xas.asset`.
- `ImportedShapes.controlgraph` and `ImportedShapes.playable`, written
  by the builder.
- The `ChannelGlow` material of scene 3.

**Do and expect:**

1. Open the scene. In Edit Mode the three models stand at rest.
2. Enter Play Mode. The blob changes shape with the analysis: it swells
   and shrinks with the lows, bristles with the highs, grows lobes as it
   gets louder, and draws in a waist on each peak.
3. The tentacle curls while an orange glowing ring, wider than the
   tentacle, travels from its tip to its root over six seconds. The ring
   stays round as the tentacle bends.
4. The coral's twig tips swell open, the lower twigs first, hold, and
   close again before the loop ends.
5. Select a deformer: its Inspector lists the model's keys, with how
   many points each moves and how far. Type a name the model lacks and
   the Inspector says so and lists the names it has.
6. Pause the director and scrub: every key follows the playhead; only
   the clip keeps its own clock.
7. Check the Console for import, route or shape problems.

**Checked when built:** the builder ran with no new console warning, and
every host generated with its shapes and no problem. Frames at 2, 4.5
and 6.5 seconds, rendered from the scene camera after playing the
Timeline from code, show:

- the glowing bulge near the curling tentacle's tip, then at its root,
  then gone;
- the blob spiky and lobed;
- the coral's tips swollen at 4.5 s and closing at 6.5 s.

The Swell weight read −0.45 at 2 s and 1.45 at 6.5 s.
`ImportedShapesSceneTests` passes (§14). The scene was not played by
hand; that is in the [Backlog](Backlog.md).

## 12. The models

All are build products of `Blender/build.py`; change the recipe and
rebuild, never edit a `.rglb`.

| Model (`Unity/Assets/Models`) | Recipe | Carries | Used by |
| --- | --- | --- | --- |
| `Blob.rglb` | `blob.py`, `fields=True`, `shapes=True` | 2,562 points; stiffness, mass, deformation weight, distance from root; four regions; since 2026-12-16 `ArrivalTime` and four shape keys (Spikes, Swell, Pinch, Lobes) | Scenes 1, 7, 9 |
| `Tentacle.rglb` | `tentacle.py` | 786 points; one chain of 14 bones | Scene 2 |
| `AnimatedTentacle.rglb` | `tentacle.py`, `animated=True`, `fields=True`, `swallow=True` | The tentacle with two looping clips, Curl (3 s) and Swirl (4 s); since 2026-12-16 `FlowDirection` and the shape key Bulge (736 points) | Scenes 4, 6, 9 |
| `Coral.rglb` | `coral.py`, `fields=True`, `bloom=True` | 13,330 points; 9 chains, 34 bones, 3 levels; `DistanceFromRoot`, `TipWeight` and other scalars; since 2026-12-16 `SurfaceDistance`, `ArrivalTime` and the shape key Open (1,046 points at the twigs' tips) | Scenes 2, 3, 6, 7, 9 |
| `Shell.rglb` | `shell.py` | 6,646 points, 13,132 triangles; 40 plates; `RegionAxis`, `RegionOrder`, `Outside` | Scene 5 |
| `Horseshoe.rglb` | `horseshoe.py` | 2,186 points, 4,368 triangles; a tube of radius 0.12 bent into an arch; `SurfaceDistance`, `ArrivalTime`, `FlowDirection`, `Thickness`; since 2026-12-16 `GuideDistance` from a speck at the first foot (straight-line distance) | Scene 7 |
| `Finned.rglb` | `finned.py` | 2,666 points, 5,316 triangles; a body with three fins 0.035 thick; `Thickness`, `Sharpness` | Scene 7 |
| `Ring.rglb` | `ring.py` | 1,440 points; one closed curve path of 120 samples, a (2, 3) torus knot; `LocalBranchPosition`, `DistanceFromRoot` | Scene 8 |
| `Ribbon.rglb` | `ribbon.py` | 576 points; one open curve path of 48 samples, drawn with tilt; a closed elliptical band | Scene 8 |
| `Kelp.rglb` | `kelp.py` | 9,600 points; 200 curve paths, 1,600 samples, grown by a node group; tapered tubes | Scene 8 |

To rebuild, in Git Bash from the repository root, with `BLENDER_PATH`
set as [Blender/README.md](../../Blender/README.md) describes:

```bash
"$BLENDER_PATH" --background --factory-startup --python-exit-code 1 --python Blender/build.py
"$BLENDER_PATH" --background --factory-startup --python-exit-code 1 --python Blender/build.py -- --only coral fixture_coral
```

The same script writes the eleven test fixtures into
`Unity/Packages/com.sonosthesia.modelimporter/Tests/EditMode/Fixtures`.

## 13. What no scene shows

Built and tested, with no scene:

- **Two import options side by side**: the same model at 1 and at 8
  samples per bone, or a clip at 30 and at 5 frames a second.
- **A rejected file.** The asset that holds its own error, and the host
  that reports it, are covered by tests only.
- **Region attributes in a static channel** on their own (the shell
  scene uses one, among much else).
- **The Displacement Channel Effect.** The glow scene uses the band and
  path-sample effects; the shell scene the region-activity effect.
- **A model with region ids hosted as a simulation** (the blob has four
  regions and nothing shows them).
- **Imported and generated geometry under one deformer**: a coral
  beside a generated tree, both bent by the same route.
- **`Tint`** (the blob carries it) **and `AudioSensitivity`** (no model
  writes it): in the schema, read by no component. `FlowDirection` is
  read since phase 2 (scene 4's push along the flow). The blob scene's buttons show scalars only.
- **Music.** The glow scene plays a fixture. No scene of this section
  plays a real track.
- **A curve model that branches.** `FixtureCurveBranch` (a trunk with
  two branches attached at its samples) is in the tests only.
- **`Sharpness` moving anything**: scene 7 shades the fins' edges by it,
  and no ridge swells (use case 5 of the phase 2 plan).
- **The Displacement Channel Effect lighting what the vertex deformers
  move** (the plan's remark in §2.4): it works, and no scene uses it.

These are candidates in the [Backlog](Backlog.md).

## 14. Tests

Two tests open a scene (scenes 7 and 9). What the scenes rely on is
tested on fixtures:

| Assembly | Covers |
| --- | --- |
| `Sonosthesia.ModelImporter.Tests.EditMode` (132) | Reading and baking every fixture; hosts generating through GPU validation; paths from bones and from curves, clips, regions, fields and channels on a host; the vertex deformers and the looks that follow them; shape keys played on paths and on the surface stage; the budgets of the demo models, the field and shaped models included |
| `Sonosthesia.ModelImporter.SceneTests` (3, `Unity/Assets/Tests/ModelImporter/EditMode`) | Scene 7 played from code (routes, hosts, channels, the coat and the front agreeing, the blob swelling); scene 9 played from code (routes, every key finding its shape, the swell past its limits with the blob inside its bounds, the band lighting, the coral opening and closing); the frost graph rendered on a quad (the rim where the formula puts it). Ignored when the scene or graph is missing, and the scene test when the scene is open |
| `Sonosthesia.ProcGeo.Tests.EditMode`, `.PlayMode` | The framework stages the scenes use |
| `Sonosthesia.ControlSignals.SceneTests` | Nothing of this section: it opens the Control Signals scenes |
| `Blender/tests/run_tests.py` (62) | The package that builds the models |

Run them as `Unity/AGENTS.md` describes, in the running Editor. Passing
tests mean the components and the models work; they do not mean a
generated scene still builds, loads and routes.

## 15. Keeping this page current

When a change touches the importer, a recipe, the host, a path, region
or channel component, a slot name, or a builder:

1. Rebuild the models if a recipe or the profile changed, then rerun
   the builders of every scene in §2 that uses what changed. A change to
   a field graph's helpers: rerun *Create Field Shader Graphs*.
2. Open each of those scenes, enter Play Mode, and do what its section
   says. Check the Console.
3. If a scene cannot be made to work, or another scene now shows the
   same thing better, mark it **Obsolete** in §2 with the reason and
   what to open instead. Do not delete it without the owner's word.
4. Add a new scene to §2 and give it a section with its needs and its
   manual checks. A new builder names the scenes folder through the one
   constant `ModelImporterDemoBuilder.Folder`.
5. Update the status paragraph at the top and the *Last checked* column:
   the date, the Unity version, and what was checked and how.

A serialized field that is renamed needs `[FormerlySerializedAs]`, and
a class that moves between assemblies or namespaces needs `[MovedFrom]`,
or a scene loses its values without an error. A component must be alone
in its file, or a saved scene holds no reference to it.
