# Reactive Geometry - Demos

The demo scenes of `com.sonosthesia.procgeo`: what each one shows, how
to use it and what it needs. All paths are under
`Unity/Assets/Scenes/ReactiveGeometry/` (until 2026-12-15,
`Unity/Assets/TestScenes/`). The panel settings, theme and style sheet
that the scenes with a panel share (`TestScenePanelSettings.asset`,
`TestSceneRuntimeTheme.tss`, `TestSceneUi.uss`) are at the root of that
folder; the model importer builders use the same panel settings. For
how the geometry works, see [Design](Design.md).

**Status of this page:** 16 scenes, all listed as current; none is
known to be broken and none has been replaced. **That status rests on
little evidence.** The scenes are saved by hand, no test opens them,
and the phase logs record no run of them after the rework of
2026-12-08, which rewrote the components they use. What was checked on
2026-12-13, when this page was written, is the files only: every script
reference in every scene resolves, and no component is missing. The
scenes were not opened or played. Playing each of them once is the
first check in the [Backlog](Backlog.md). On 2026-12-15 the project
moved to Unity 6000.7.0f1 (the merged `Unity/` project); the scenes were
imported without errors but not opened, and the tests of §11 ran:
Play Mode 10 passed, Edit Mode 177 of 193 with one failure that is new
since the move ([Backlog](Backlog.md), P1 item 1). Later that day
the scenes moved to `Assets/Scenes/ReactiveGeometry` with their `.meta`
files (GUIDs kept) and were imported again without errors. No test
refers to them, so none was run again for the move; the scenes were
still not opened.

## Contents

1. [Before you open a scene](#1-before-you-open-a-scene)
2. [All scenes](#2-all-scenes)
3. [Phase 1: generation](#3-phase-1-generation)
4. [Phase 2: simulation](#4-phase-2-simulation)
5. [Phase 3: fields, operators and debugging](#5-phase-3-fields-operators-and-debugging)
6. [Phase 4: surfaces and sources](#6-phase-4-surfaces-and-sources)
7. [Phase 5: path deformation](#7-phase-5-path-deformation)
8. [Phase 6: trees](#8-phase-6-trees)
9. [Scenes in other sections](#9-scenes-in-other-sections)
10. [What no scene shows](#10-what-no-scene-shows)
11. [Tests](#11-tests)
12. [Keeping this page current](#12-keeping-this-page-current)

## 1. Before you open a scene

- **Unity 6000.7, the `Unity/` project.** A GPU with compute
  shaders is required; everything on record ran on D3D12. Every run on
  record before 2026-12-15 was on Unity 6000.6.9f1, in the former
  `ReactiveGeometry` project.
- **Geometry appears in Edit Mode; it moves only in Play Mode.** The
  host generates when the scene opens. Simulation, fields and deformers
  run in Play Mode.
- **Two kinds of interface.** The Phase 1 to 3 scenes have a panel on
  screen (UI Toolkit) and a controller script in their folder. From
  Phase 4 on there is no panel: select the named object and use the
  Inspector of its component, in Play Mode.
- **Moving a source moves its effect.** Fields and deformers are centred
  on the transform of their component. Drag the object in the Scene view
  while playing.
- **Regeneration** happens when a generator setting changes and *Auto
  Generate* is on, or from the *Regenerate Geometry* button of the
  host's Inspector. Moving a source or triggering an event never regenerates.
- **No builders.** These scenes cannot be regenerated from code. A scene
  that breaks has to be repaired by hand in the Editor.
- Folders `Phase1` to `Phase4` each hold a `README.md` with manual
  checks written when the phase was built. They predate the rework and
  are not kept up to date; this page is.

## 2. All scenes

Status values: **Current** (believed to work and to show the present
state), **Obsolete** (broken or replaced: the row says what to open
instead). "Stale detail" marks a scene that works as far as is known
but differs from what its name or its phase document says; the scene's
section explains.

| Scene | Shows | Interface | Status |
| --- | --- | --- | --- |
| `Phase1/01_IcosphereGeneration` | Icosphere detail presets | Panel | Current |
| `Phase1/02_MetadataAndTopology` | The counts of a generated sphere | Panel | Current |
| `Phase1/03_DetailAndRegeneration` | Repeated regeneration at high detail | Panel | Current |
| `Phase2/01_RestAndRecovery` | One impulse, and the return to rest | Panel | Current |
| `Phase2/02_NeighbourPropagation` | An impulse spreading through neighbours | Panel | Current. Stale detail |
| `Phase2/03_StabilityStress` | Repeated impulses at the limits | Panel | Current |
| `Phase3/01_GraphDistance` | Colour by graph distance from a chosen vertex | Panel | Current |
| `Phase3/02_FieldComposition` | A graph pulse and a directional field together | Panel | Current |
| `Phase3/03_DebugInspection` | The debug overlay: colour, wireframe, picking | Panel | Current |
| `Phase4/01_ParametricGallery` | The seven parametric surfaces | Inspector | Current |
| `Phase4/02_KnotAndFrames` | A torus-knot tube | Inspector | Current. Stale detail |
| `Phase4/03_NoiseDeformation` | A movable noise source on a simulated surface | Inspector | Current. Stale detail |
| `Phase4/04_ImpulseAndWaveSources` | Movable impulse and wave sources | Inspector | Current |
| `Phase5/01_PathAndVertexDeformers` | Bend, wave and normal offset on a knot | Inspector | Current |
| `Phase5/02_SpatialDeformerSources` | The same deformers as movable sources | Inspector | Current |
| `Phase6/01_BranchGraphs` | A tree with turbulence and an attractor | Inspector | Current. Stale detail |

**Where to start:** `Phase4/04_ImpulseAndWaveSources` for the
simulation, `Phase5/02_SpatialDeformerSources` for paths,
`Phase6/01_BranchGraphs` for trees. To see geometry driven by music,
open the scenes in §9.

## 3. Phase 1: generation

Three scenes with one icosphere and the panel `Phase1Controls.uxml`,
driven by `Phase1SceneController`. The panel has quality presets
(frequency 1, 4 and 8, and a stress preset of 16), fields for radius and
frequency, a regenerate button, and a readout of the counts.

| Scene | Do | Expect |
| --- | --- | --- |
| `01_IcosphereGeneration` | Switch between the presets | The vertex and triangle counts change; the sphere stays smooth and keeps its radius |
| `02_MetadataAndTopology` | Regenerate and read the counts | Vertices, faces, edges, corners, regions and attributes agree with one closed sphere: for frequency n, 10n² + 2 vertices and 20n² triangles |
| `03_DetailAndRegeneration` | Use the stress preset and regenerate repeatedly | No compute, validation or buffer error in the Console |

**Needs:** nothing beyond the project.

## 4. Phase 2: simulation

Three scenes with a simulated icosphere and the panel
`Phase2Controls.uxml`, driven by `Phase2SceneController`: impulse,
reset, pause and resume, single step, sliders for the simulation
parameters, the presets gentle, nominal and maximum, and the frequency
with a regenerate button. The controller holds the impulse (vertex,
direction, magnitude) as serialized fields.

| Scene | Set-up | Do | Expect |
| --- | --- | --- | --- |
| `01_RestAndRecovery` | Impulse at vertex 0, magnitude 8 | Press *Impulse*; then pause and single-step | A visible dent that rings and returns to rest |
| `02_NeighbourPropagation` | Impulse at vertex 20, magnitude 6 | Press *Impulse*; change stiffness and damping | The displacement spreads outwards through neighbours, not by distance in space |
| `03_StabilityStress` | Impulses repeat every 0.75 s, maximum preset | Switch presets; reset and regenerate while it runs | The mesh stays bounded. The clamp and dropped-time readouts show when a setting is outside the stable range |

**Stale detail, `02_NeighbourPropagation`:** its README calls the sphere
coarse, and the saved frequency is 4. Lower the frequency on the panel
to see the propagation step by step.

## 5. Phase 3: fields, operators and debugging

Three scenes with a simulated icosphere, a `GeometryDebugOverlay`, and
the panel `Phase3Controls.uxml` driven by `Phase3SceneController`, which
runs in a different mode in each scene.

| Scene | Do | Expect |
| --- | --- | --- |
| `01_GraphDistance` | Choose a source vertex and apply the recipe; inspect a vertex | The mesh is coloured by normalised graph distance from the source; the inspected vertex shows its distance, curvature and boundary value as numbers |
| `02_FieldComposition` | Enable the graph pulse and the directional field; change source, amplitude and width; pause and reset | A pulse travels over the surface from the source while the directional field pushes the whole mesh; diagnostics stay finite |
| `03_DebugInspection` | Switch colouring between graph distance and curvature; toggle the rest wireframe; pick vertices | Colour and wireframe change without disturbing the simulation |

## 6. Phase 4: surfaces and sources

No panel. Select the named object and use its Inspector.

### `01_ParametricGallery`

Seven hosts side by side, one per surface type: *Plane*, *Sine*,
*Saddle*, *Twist*, *Cylinder*, *Torus*, *Mobius*. Change a host's
generator settings (resolution, size, the type itself) to regenerate it.
Nothing moves.

### `02_KnotAndFrames`

*Torus Knot Tube*: a (2, 3) torus knot swept as a tube with transported
frames. Nothing moves.

**Stale detail:** the Phase 4 plan promised glyphs for the centreline
and the frames in this scene, and they are not there. Add a
`PathDebugOverlay` to the object to see the path and its frames, or open
`Phase6/01_BranchGraphs`, which has one.

### `03_NoiseDeformation`

*Noise Target Grid*, a simulated surface, and *Simplex Voronoi Source*,
a `NoiseDeformationSource`. In Play Mode, move the source and change its
noise type (simplex or Voronoi), amplitude, frequency and falloff: the
surface is pushed by noise around the source and settles when the source
leaves.

**Stale detail:** the target is named a grid and is a torus of 100 × 50.

### `04_ImpulseAndWaveSources`

*Impulse Wave Grid*, a simulated plane of 40 × 40, with *Impulse Source*
and *Wave Source*, two `ImpulseWaveSource` components. In Play Mode,
press *Trigger Impulse* or *Trigger Wave* in a source's Inspector: an
impulse strikes the plane at the source's position, or a ring expands
from it. *Reset Active Events* clears them. Move a source and trigger again.

## 7. Phase 5: path deformation

No panel. Both scenes use a torus-knot tube of 64 × 12 that is bound to
its path, so it is not simulated.

### `01_PathAndVertexDeformers`

*Phase 5 Knot* carries the host and three deformers on the same object:
`PathBendDeformer`, `DynamicPathWaveDeformer` and
`VertexNormalOffsetDeformer`. In Play Mode, enable them one at a time
and change their amounts: the tube bends as a whole, a wave travels
along it, the surface swells along its normals. Its cross-section does
not collapse and its vertex count does not change.

### `02_SpatialDeformerSources`

*Phase 5 Spatial Knot* with four deformers on objects of their own:
*Path Bend Source*, *Dynamic Path Wave Source*, *Path Noise Source*,
*Vertex Normal Source*. Each acts only within its falloff. In Play Mode,
move a source along the knot: its effect follows it.

Both scene files still hold a `deformationEnabled` value from before the
rework. Nothing reads it; it disappears when the scene is next saved.

## 8. Phase 6: trees

### `01_BranchGraphs`

*Phase 6 Branch Graph*: a tree from the Medium preset (21 branches),
with a `PathDebugOverlay`; *Branch Turbulence*, a
`PathTurbulenceDeformer`; and *Branch Attractor*, a
`PathAttractorDeformer`.

In Play Mode the tree sways: twigs more than the trunk, because each
path sample carries a response. Move *Branch Attractor*: branches within
its range lean towards it and settle, and keep their length. Change the
seed or the preset on the host to grow another tree. Turn on the overlay
to see the paths, their samples and frames.

**Stale detail:** the scene was saved before the rework renamed the two
deformers (they were `BranchTurbulenceDeformer` and
`BranchAttractorDeformer`). The references resolve, and the file still
carries the old names and one unused value (`meshSmoothingRadius`).
Saving the scene once in the Editor cleans this up.

Some generator settings are rejected: sibling branches that are almost
parallel cannot be meshed, and the host reports the error instead of
drawing a bad mesh ([Design](Design.md) §16.9).

## 9. Scenes in other sections

Later features of this package have their scenes elsewhere, with
builders and tests. Paths are under `Unity/Assets/Scenes/`:

| To see | Open | Described in |
| --- | --- | --- |
| A Control Signals graph driving a simulated mesh | `ControlSignals/Phase1/XasProceduralMesh.unity` | [Control Signals Demos](../ControlSignals/Demos.md) |
| An imported model run by the simulation | `ModelImporter/01_ImportedBlob.unity` | `ModelImporter/README.md` in the scenes folder; [Model Importer](../ModelImporter/Overview.md) |
| Path deformers driven by a Timeline and a control graph | `ModelImporter/02_ImportedCoral.unity` | as above |
| Channels: per-vertex values read by a Shader Graph | `ModelImporter/03_ImportedGlow.unity` | as above |
| Clips played as a pose under the deformers | `ModelImporter/04_ImportedClips.unity` | as above |
| Regions moved as rigid pieces | `ModelImporter/05_ImportedShell.unity` | as above |
| Many imported models at once | `ModelImporter/06_ImportedGrove.unity` | as above |

## 10. What no scene shows

Built and tested, with no scene in this section:

- `PathOffsetDeformer`, `PathTwistDeformer` and `PathWaveDeformer` (the
  twist appears in the Model Importer's coral scene);
- a path deformer on a tree and on a tube in one scene, which is what
  the single path pipeline made possible;
- the five tube types other than the torus knot;
- deformer slots driven by a control graph on generated (not imported)
  geometry;
- the performance presets of trees (Small, Large).

These are candidates in the [Backlog](Backlog.md).

## 11. Tests

No test opens these scenes. The package's tests build their own
geometry in code:

| Assembly | What it covers that the scenes rely on |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | Every generator, the simulation, the fields, the deformers, the path pipeline |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | That a host renders, simulates and deforms in Play Mode |

Run them as `Unity/AGENTS.md` describes, in the running
Editor. Passing tests mean the components work; they do not mean a
saved scene still loads with the values it had.

## 12. Keeping this page current

When a change touches the host, a generator's settings, a field, a
deformer or the simulation:

1. Open every scene in §2 that uses what changed, enter Play Mode, and
   do what its section says. Check the Console.
2. If a scene needs repair, repair and save it, with its `.meta`.
3. If a scene cannot be repaired, or another scene now shows the same
   thing better, mark it **Obsolete** in §2 with the reason and what to
   open instead. Do not delete it without the owner's word.
4. Add a new scene to §2 and give it a section.
5. Update the status paragraph at the top: the date, and what was
   checked and how.

A serialized field that is renamed needs `[FormerlySerializedAs]`, and a
class that moves between assemblies or namespaces needs `[MovedFrom]`,
or the scenes lose their values without an error. The generator settings
classes already rely on `[MovedFrom]`: the scenes were saved when those
classes were in the core assembly.
