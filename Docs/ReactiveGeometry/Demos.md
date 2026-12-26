# Reactive Geometry - Demos

The demo scenes of `com.sonosthesia.procgeo`: what each one shows, how
to use it and what it needs. All paths are under
`Unity/Assets/Scenes/ReactiveGeometry/` (until 2026-12-15,
`Unity/Assets/TestScenes/`). The panel settings, theme and style sheet
that the scenes with a panel share (`TestScenePanelSettings.asset`,
`TestSceneRuntimeTheme.tss`, `TestSceneUi.uss`) are at the root of that
folder; the model importer builders use the same panel settings. For
how the geometry works, see [Design](Design.md).

**Status of this page:** 26 scenes, all current. The seventeenth,
`Phase7/01_TreeAndMembraneOnTrack` (Phase 7 M11, 2026-12-16), plays
the Control Signals demo track and needs it imported (§9). The four of
Phase 8 (contact, §10) were added on 2026-12-20 and run again at its
close the same day; Phase 9 built them again with the remedies of the
jagged ripples, and added `Phase9/01_ShadingBench` (§11), on
2026-12-20, then (M11, the same day) three scenes that play a note for
each touch: `Phase9/02_SwarmChimes`, `03_TouchPropertiesHeard` and
`04_ProbePad`, and (M12) `05_DenseSwarm`, the largest swarm this
machine carries less a fifth. At Phase 9's close (M14, 2026-12-20)
both scene tests ran again on all 26: every scene passed but the two
known exceptions (`Phase6/01_BranchGraphs` on Metal, the Phase 7 scene
without the demo track). Since 2026-12-16
(Phase 7 M6) two tests check every scene (§14). In Edit Mode, each
scene opens with no missing script and nothing logged, every host
generates with the vertex and triangle counts of its table, every
deformer, field and source has a host, and each panel has the elements
its controller looks up. In Play Mode, each scene plays 30 frames, then
its action (the *Impulse* button, or *Trigger Impulse* and *Trigger
Wave*), then 30 more; its controller has bound its panel, nothing is
logged, and its geometry has moved where the scene is meant to move and
stayed still where it is not. Both pass on all 16 scenes as they were
saved by hand, on Unity 6000.7.0f1. The Play Mode test found that
*Trigger Impulse* in `Phase4/04` did nothing; the fault was in the
package and is fixed (§6). Since Phase 7 M7 and M8 (2026-12-16) all 16
scenes are written by builders; both tests pass on the built scenes, and
each built scene was compared with the hand-saved one it replaced
(§14). Nobody has yet looked at the scenes or used their controls by
hand ([Backlog](Backlog.md) §1), except captures of the Phase 7 scene
taken while it was tuned (§9).

## Contents

1. [Before you open a scene](#1-before-you-open-a-scene)
2. [All scenes](#2-all-scenes)
3. [Phase 1: generation](#3-phase-1-generation)
4. [Phase 2: simulation](#4-phase-2-simulation)
5. [Phase 3: fields, operators and debugging](#5-phase-3-fields-operators-and-debugging)
6. [Phase 4: surfaces and sources](#6-phase-4-surfaces-and-sources)
7. [Phase 5: path deformation](#7-phase-5-path-deformation)
8. [Phase 6: trees](#8-phase-6-trees)
9. [Phase 7: geometry on the demo track](#9-phase-7-geometry-on-the-demo-track)
10. [Phase 8: contact](#10-phase-8-contact)
11. [Phase 9: touches seen and heard](#11-phase-9-touches-seen-and-heard)
12. [Scenes in other sections](#12-scenes-in-other-sections)
13. [What no scene shows](#13-what-no-scene-shows)
14. [Tests](#14-tests)
15. [Keeping this page current](#15-keeping-this-page-current)

## 1. Before you open a scene

- **Unity 6000.7, the `Unity/` project.** A GPU with compute
  shaders is required; everything on record ran on D3D12 until
  2026-12-18, and on Metal (an Apple silicon Mac) since. Every run on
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
- **Every scene has a builder.** Menu *Sonosthesia > Reactive
  Geometry > Phase N > Create ...* rewrites one scene at its path, with
  its GUID kept; *Create All* (per phase, or at the top of the menu)
  rewrites all of them. The one at the top builds Phase 1 to 6; Phase 7
  has its own (*Phase 7 > Create All*), because it needs the demo track,
  and so has Phase 8 (*Phase 8 > Create All*), because it writes Shader
  Graphs from `Assembly-CSharp-Editor`. A builder replaces the open scene and asks first
  if it has unsaved changes. Change a builder, not a built scene. The
  scene tests (§14) tell whether a scene still works.
- The `README.md` of folders `Phase1` to `Phase4` points here
  (Phase 5 to 7 have none).
- **The Phase 7 scene needs the demo track**, which git ignores: import
  it with *Sonosthesia > Control Signals > Phase 9 > Import Demo Track
  (Anubis)* (from `../music` beside the repository, or the folder named
  by `XAS2_MEASUREMENT_FOLDER`). Without it the scene has no music and
  its tests report themselves as ignored.

## 2. All scenes

Status values: **Current** (believed to work and to show the present
state), **Obsolete** (broken or replaced: the row says what to open
instead). "Stale detail" marks a scene that works as far as is known
but differs from what its name or its phase document says; the scene's
section explains. "Last checked" gives the date and the check: "built"
means the scene was written by its builder, "tests" that both scene
tests of §14 passed; nobody has checked any scene by eye yet. Both
tests ran again on every scene at the close of Phase 9 (2026-12-20);
§14 has the results.

| Scene | Shows | Interface | Status | Last checked |
| --- | --- | --- | --- | --- |
| `Phase1/01_IcosphereGeneration` | Icosphere detail presets | Panel | Current | 2026-12-16, built, tests |
| `Phase1/02_MetadataAndTopology` | The counts of a generated sphere | Panel | Current | 2026-12-16, built, tests |
| `Phase1/03_DetailAndRegeneration` | Repeated regeneration at high detail | Panel | Current | 2026-12-16, built, tests |
| `Phase2/01_RestAndRecovery` | One impulse, and the return to rest | Panel | Current | 2026-12-16, built, tests |
| `Phase2/02_NeighbourPropagation` | An impulse spreading through neighbours | Panel | Current | 2026-12-16, built, tests |
| `Phase2/03_StabilityStress` | Repeated impulses at the limits | Panel | Current | 2026-12-16, built, tests |
| `Phase3/01_GraphDistance` | Colour by graph distance from a chosen vertex | Panel | Current | 2026-12-16, built, tests |
| `Phase3/02_FieldComposition` | A graph pulse and a directional field together | Panel | Current | 2026-12-16, built, tests |
| `Phase3/03_DebugInspection` | The debug overlay: colour, wireframe, picking | Panel | Current | 2026-12-16, built, tests |
| `Phase4/01_ParametricGallery` | The seven parametric surfaces | Inspector | Current | 2026-12-16, built, tests |
| `Phase4/02_KnotAndFrames` | A torus-knot tube and its path overlay | Inspector | Current | 2026-12-16, built, tests |
| `Phase4/03_NoiseDeformation` | A movable noise source on a simulated surface | Inspector | Current | 2026-12-16, built, tests |
| `Phase4/04_ImpulseAndWaveSources` | Movable impulse and wave sources | Inspector | Current | 2026-12-16, built, tests |
| `Phase5/01_PathAndVertexDeformers` | Bend, wave and normal offset on a knot | Inspector | Current | 2026-12-16, built, tests |
| `Phase5/02_SpatialDeformerSources` | The same deformers as movable sources | Inspector | Current | 2026-12-16, built, tests |
| `Phase6/01_BranchGraphs` | A tree with turbulence and an attractor | Inspector | Current | 2026-12-16, built, tests |
| `Phase7/01_TreeAndMembraneOnTrack` | A tree and a membrane driven by music through Control Signals | None: it plays the demo track | Current | 2026-12-16, built, tests, captures while tuning |
| `Phase8/01_SphereSwarm` | A swarm of spheres striking an icosphere: rings of glow and dents | Inspector | Current | 2026-12-20, built, tests, captures while tuning; rebuilt with the Phase 9 remedies, tests, captures |
| `Phase8/02_TouchProperties` | Three surfaces, three kinds of sphere: how a strike depends on both | Inspector | Current | 2026-12-20, built, tests, captures while tuning; rebuilt with the Phase 9 remedies, tests, captures |
| `Phase8/03_ContactAcrossSurfaces` | Contact and the wave on a torus, a Möbius strip, a sine surface and a cylinder | Inspector | Current | 2026-12-20, built, tests, captures while tuning; rebuilt with the Phase 9 remedies, tests, captures |
| `Phase8/04_DrivenProbe` | A probe moved by a script: one strike per touch | Inspector | Current | 2026-12-20, built, tests, captures while tuning; rebuilt with the Phase 9 remedies, tests, captures |
| `Phase9/01_ShadingBench` | The same strikes on surfaces drawn as Phase 8 drew them and with the remedies, side by side | None: it strikes by itself | Current | 2026-12-20, built, tests, captures |
| `Phase9/02_SwarmChimes` | Phase 8's swarm, each strike a chime on a pentatonic scale | Keys (R) and an overlay | Current | 2026-12-20, built, tests (with touches, streams, notes and pitches); not yet heard by the owner |
| `Phase9/03_TouchPropertiesHeard` | Three membranes and three kinds of sphere, by ear: a patch per membrane, a note per kind | Keys (R) and an overlay | Current | 2026-12-20, built, tests (with the gestures of each kind); not yet heard by the owner |
| `Phase9/04_ProbePad` | A probe striking on a beat, a note per strike: the timing, the pitch rules and the time rules | Keys (D, S, T, M, R), mouse, overlay | Current | 2026-12-20, built, tests (one note per touch, nothing lost); not yet heard by the owner |
| `Phase9/05_DenseSwarm` | 336 spheres on 128,000 triangles, a fifth inside this machine's frontier; notes for the strongest strikes only | Keys (R) and an overlay | Current | 2026-12-20, built, tests (2,284 touches read in 4 s, none lost); not yet heard by the owner |

**Where to start:** `Phase4/04_ImpulseAndWaveSources` for the
simulation, `Phase5/02_SpatialDeformerSources` for paths,
`Phase6/01_BranchGraphs` for trees, `Phase7/01_TreeAndMembraneOnTrack`
for geometry driven by music, `Phase8/02_TouchProperties` for contact,
`Phase9/01_ShadingBench` for how the ripples are drawn,
`Phase9/03_TouchPropertiesHeard` for touches heard and
`Phase9/04_ProbePad` for their timing. The scenes of other sections that use
this package are in §12.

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

**Needs:** nothing beyond the project. **Build:** *Sonosthesia >
Reactive Geometry > Phase 1* (`ReactiveGeometryPhase1Builder`).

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
| `02_NeighbourPropagation` | Frequency 2 (42 vertices); impulse at vertex 20, magnitude 6 | Press *Impulse*; change stiffness and damping | The displacement spreads outwards through neighbours, not by distance in space |
| `03_StabilityStress` | Impulses repeat every 0.75 s, maximum preset | Switch presets; reset and regenerate while it runs | The mesh stays bounded. The clamp and dropped-time readouts show when a setting is outside the stable range |

`02_NeighbourPropagation` is coarse on purpose, so that the propagation
can be followed vertex by vertex; until 2026-12-16 it was saved at
frequency 4, like the others.

**Build:** *Sonosthesia > Reactive Geometry > Phase 2*
(`ReactiveGeometryPhase2Builder`).

## 5. Phase 3: fields, operators and debugging

Three scenes with a simulated icosphere, a `GeometryDebugOverlay`, and
the panel `Phase3Controls.uxml` driven by `Phase3SceneController`, which
runs in a different mode in each scene.

| Scene | Do | Expect |
| --- | --- | --- |
| `01_GraphDistance` | Choose a source vertex and apply the recipe; inspect a vertex | The mesh is coloured by normalised graph distance from the source; the inspected vertex shows its distance, curvature and boundary value as numbers |
| `02_FieldComposition` | Enable the graph pulse and the directional field; change source, amplitude and width; pause and reset | A pulse travels over the surface from the source while the directional field pushes the whole mesh; diagnostics stay finite |
| `03_DebugInspection` | Switch colouring between graph distance and curvature; toggle the rest wireframe; pick vertices | Colour and wireframe change without disturbing the simulation |

`01_GraphDistance` does not move: in its mode the controller turns both
fields off, and the scene shows the distance as colour.

**Build:** *Sonosthesia > Reactive Geometry > Phase 3*
(`ReactiveGeometryPhase3Builder`).

## 6. Phase 4: surfaces and sources

No panel. Select the named object and use its Inspector.

### `01_ParametricGallery`

Seven hosts side by side, one per surface type: *Plane*, *Sine*,
*Saddle*, *Twist*, *Cylinder*, *Torus*, *Mobius*. Change a host's
generator settings (resolution, size, the type itself) to regenerate it.
Nothing moves.

### `02_KnotAndFrames`

*Torus Knot Tube*: a (2, 3) torus knot swept as a tube with transported
frames. Nothing moves. Its `PathDebugOverlay` draws the centreline,
its samples and frames: turn it on in the Inspector (since Phase 7 M8;
the Phase 4 plan had promised these glyphs and the hand-saved scene did
not have them).

### `03_NoiseDeformation`

*Noise Target Torus*, a simulated torus of 100 × 50, and *Simplex Voronoi Source*,
a `NoiseDeformationSource`. In Play Mode, move the source and change its
noise type (simplex or Voronoi), amplitude, frequency and falloff: the
surface is pushed by noise around the source and settles when the source
leaves.

Until Phase 7 M8 the target was named *Noise Target Grid*.

### `04_ImpulseAndWaveSources`

*Impulse Wave Grid*, a simulated plane of 40 × 40, with *Impulse Source*
and *Wave Source*, two `ImpulseWaveSource` components. In Play Mode,
press *Trigger Impulse* or *Trigger Wave* in a source's Inspector: an
impulse strikes the plane at the source's position, or a ring expands
from it. *Reset Active Events* clears them. Move a source and trigger again.
The sources sit 1 unit above the plane, so a wave takes about half a
second to reach it.

Until 2026-12-16 *Trigger Impulse* had no effect: the wave field
sharing the source's event pool overwrote the impulse before it ran, and
an impulse recorded on a frame without a simulation step was lost.
Phase 7 M6 fixed both in the package ([Design](Design.md) §6.2).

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

Each deformer has a switch of its own, `deformationEnabled`, first in
its Inspector, as well as the component's checkbox.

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

Some generator settings are rejected: sibling branches that are almost
parallel cannot be meshed, and the host reports the error instead of
drawing a bad mesh ([Design](Design.md) §16.9).

## 9. Phase 7: geometry on the demo track

### `01_TreeAndMembraneOnTrack`

A tree and a membrane that move with a piece of music: the first scene
of this section in which the package does what it is for. It is staged
like the Control Signals Phase 9 scenes, with their kit and their shared
Timeline (one root named after the scene, with *Stage*, *Playback* and
*Content*; a `ShowcaseView` that starts the director). Its control graph,
`01_TreeAndMembraneOnTrack.controlgraph`, is beside the scene.

- *Track Tree*: the tree of `Phase6/01` (Medium preset, 21 branches),
  with a `PathTurbulenceDeformer`, a `PathBendDeformer` (about the view
  axis) and a `VertexNormalOffsetDeformer` on the same object, none of
  them limited to a sphere around it. Each has its own Geometry Control
  Slots, set to it.
- *Track Membrane*: the plane of `Phase4/04` (40 × 40, simulated),
  tilted towards the camera, with `ProceduralMeshParameters` and one
  Geometry Control Slots. Its child *Impulse Source*, a little in front
  of the plane, carries the `ImpulseWaveSource` that the kicks trigger.
- *Readouts*: the section's label above, and under each object a line
  that says what drives it.

| Signal of the track | Through | Drives | Range |
| --- | --- | --- | --- |
| `bass.loudness` | *Value* (normalised), *Remap* | the tree's turbulence, `procgeo.pathTurbulence.amplitude` | 0.05 to 0.4 |
| `mood.arousal` | *Value* (raw), *Remap* | the tree's bend, `procgeo.pathBend.angle` | −10° to 25° |
| `drums.hits`, label *snare* | *Punch* (200 ms), *Remap* | the bark, `procgeo.vertexNormalOffset.amplitude` | 0 to 0.04 |
| `drums.hits`, label *kick* | *Events* | a strike, `procgeo.impulse.trigger` | one impulse of 90 per kick |
| `mood.arousal` | *Value* (raw), *Remap* | the membrane's stiffness, `procgeo.simulation.stiffness` | 40 to 240 |
| `structure.sections`, attribute *intensity* | *Glide* (1 bar), *Remap* | the membrane's damping, `procgeo.simulation.damping` | 4 (calm) to 0.5 (intense) |

**Do.** Enter Play Mode. The track plays from 48.24 s, where the drums
start on the Anubis track: the builder sets the director's initial time
one second before the first kick that seven more follow within eight
seconds. Each kick dents the membrane and a ring spreads from the dent;
the tree sways with the bass, leans with the mood, and its bark
roughens on snares. In intense sections the membrane rings for longer.
Scrubbing the Timeline in Edit Mode moves the routed values (the scene
test does that), not the geometry, which moves only in Play Mode (§1).

**What was measured** (2026-12-16, Anubis, while it was tuned). Over the
whole track the routes take: turbulence 0.05 to 0.39, bend −5° to 15°,
bark 0 to 0.04, 152 kicks, stiffness 67 to 185, damping the whole range.
The membrane's largest displacement from rest (object space, the plane
being about 2 units wide) was up to 0.18 between 48 s and 75 s and up
to 0.35 from 120 s, in the intense section; positions stayed finite.

Two ranges differ from the plan's starting values (plan §5.6). The
host clamps stiffness to 0 to 240 (the *Maximum* preset), so the plan's
120 to 540, taken from Control Signals P7, sat on the clamp whenever
arousal was above −0.43, which on Anubis was the whole of 48 s to 78 s;
40 to 240 goes from the *Gentle* to the *Maximum* preset. At the
source's default impulse (12) a strike moved the plane by 0.04 at most,
too little to see; 90 makes the dent and its ring plain.

**Needs:** the demo track (§1). Without it, the builder stops with an
error that says how to import it. If the imported track lacks a
signal, the route that needs it is left out and named in the Console when
the scene is built. **Build:** *Sonosthesia > Reactive Geometry > Phase
7 > Create Tree And Membrane On Track*
(`Unity/Assets/Editor/ReactiveGeometryPhase7/ReactiveGeometryPhase7Builder.cs`;
it is in `Assembly-CSharp-Editor` with the Phase 9 kit, not in
`Sonosthesia.ReactiveGeometry.Editor` with the other builders, which
cannot reference that assembly).

The scene is not in the Control Signals showcase, whose catalogue is
that section's; it is built so that it could be ([Backlog](Backlog.md)).

## 10. Phase 8: contact

Small spheres simulated on the GPU touch a membrane. Each touch
(a *strike*) sends a pulse through the surface, a deformation that
pushes the solver and a glow carried to the material, both as a wave
over the mesh's neighbour graph ([Design](Design.md) §6.3, §6.4). There
is no Unity physics in these scenes, no collider and no rigidbody, and
nothing is read back while they play. Every membrane has the same
components: a host with *Simulation* on and a dynamic channel *Glow*
(Color, from 0, three wide), a `SurfaceWave`, a
`SurfaceWaveChannelEffect` (mode *Glow*, blend *Replace*) on that
channel, and a `ContactSurface`, with `ContactSphereSet`s below the host
or `ContactProbe`s that name it. The wave runs at two sub-steps: at
one, its speeds were above the stable speed of these meshes, and the
component said so. Since Phase 9 (2026-12-20) each wave spreads a
strike over 4 rings of the graph and has a bending of 1, the remedies
of the jagged ripples ([Design](Design.md) §6.3, §16.14).

Two Shader Graphs, written by the builder into `Phase8/Materials`, draw
them. *Contact Glow* is the membranes' material: a dark base, and the
vertex colour (the glow channel) times *Glow Intensity* as emission,
through a soft knee that keeps the hue (*Knee Start* 1, *Knee Limit*
2.5 in these materials). *Contact Glow Both Faces* is the same graph
drawn on both faces, for the open surfaces of `03`. Each scene's camera
has SMAA and post-processing, and a volume *Post Processing* holds a
neutral tone mapper (`Phase8/Materials/ContactVolume.asset`); the
shared pipeline asset is not changed.
*Contact Sphere* is the spheres' material: their colour (vertex colour)
as base, and an emission flash that fades over a third of a second
from each strike (alpha is the seconds since the sphere last struck).

In each scene, select a membrane to see its *Contact Surface*'s status
and counters (*Read the counters*), its *Surface Wave*'s stable speed,
and a *Strike* button; select a set to change its spheres.

### `01_SphereSwarm`

*Contact Membrane*, an icosphere of frequency 16 (2562 vertices), and
below it *Sphere Swarm*, 32 spheres drawn to the closest point of the
surface, stirred by turbulence. Each strike throws a sphere off
(*Launch* 1.2) and the attraction (2) brings it back about a second
later. **Do.** Enter Play Mode: rings of glow in the spheres' colours
spread from the strikes and fade within half a second, the surface
dents where they land, and each sphere flashes white when it strikes.

### `02_TouchProperties`

Three flat membranes (32 × 32), each with the same three spheres
dropped from 0.7 above it and bouncing in place under gravity with a
launch speed: a small, light, hard sphere (blue-white), one between
(pink), and a large, heavy, soft one (orange). Each sphere is also drawn
to its own transform, so a bounce off a tilted membrane does not carry
it away.

| Membrane | Deformation (speed, damping) | Glow (speed, damping) | Force | Strike gain, restitution, glow gain, contact scale |
| --- | --- | --- | --- | --- |
| *Crisp Membrane* | 1.6, 0.6 | 1.0, 8 | 60 | 0.025, 0.9, 20, 3 |
| *Heavy Membrane* | 0.7, 2.5 | 0.5, 5 | 90 | 0.03, 0.5, 15, 3 |
| *Lasting Membrane* | 1.2, 1.2 | 0.45, 1.2 | 60 | 0.025, 0.8, 12, 6 |

**Do.** Compare one sphere across the three surfaces (a row), and the
three spheres on one surface (a column): the soft sphere's pulse is
wider and longer, the heavy one's deeper; the crisp surface rings fast,
the lasting one keeps its glow longest and spreads it furthest.

### `03_ContactAcrossSurfaces`

*Contact Torus* (72 × 24), *Contact Mobius* (96 × 12), *Contact Sine*
(40 × 40) and *Contact Cylinder* (64 × 16), each with ten spheres. The
three open surfaces are drawn on both faces, so their backs are seen;
the Möbius strip's shading still turns at its join, where its two
edges meet face to face. Their
strike gain is half the default (0.025): these meshes are finer than
the swarm's, and at the default the wave pushed them to the solver's
displacement limit, with jagged edges. **Do.** Watch a pulse go round
the torus's tube, across the Möbius strip's twist, and over the
cylinder's open edges: it follows the surface and never jumps a gap.

### `04_DrivenProbe`

*Probe Membrane* (40 × 40) and *Probe*, a `ContactProbe` (radius 0.08)
moved by `ContactProbePath`, a script of the demos assembly in
`Phase8/`: it falls onto a point of the plane, rests there 0.6 s, rises,
and moves to the next of four points. It falls with speed (the descent
goes as the square of time), so each touch is one strike; it does not
strike again while it rests. The membrane's deformation is critically
damped, so it settles between touches, and its glow fades in about
0.8 s. **Do.** Enter Play Mode and watch: one ring per touch. Turn
`ContactProbePath` off and move *Probe* by hand in the Scene view while
playing.

**Last checked** (2026-12-20, Phase 9 M6): rebuilt with the remedies;
both scene tests passed; captured in Play Mode at frames 60, 120 and
180 (`Unity/Temp/ReactiveGeometryScenes/p9_after_*.png`, beside the
captures before the remedies, `p9_before_*.png`). In the captures no
pixel clips any more (7 to 11 % of lit pixels did in `01` and `02`),
the rings are smooth, and the backs of the open surfaces are drawn.
At the close of Phase 8, M11: both
scene tests passed again. At M9: built; both scene tests passed; each scene captured in Play Mode and tuned from the captures
(the Play Mode test's readings for the four scenes: 14 to 54 strikes in
its 3 s, nothing invalid). The flat membranes show the wave's fronts a
little square and the icosphere's a little hexagonal near where they
start: the Laplacian of a regular grid spreads a short wave unevenly.
Nobody but the agent has looked at them yet ([Backlog](Backlog.md) §1).
**Build:** *Sonosthesia > Reactive Geometry > Phase 8 > Create All*, or
one scene at a time
(`Unity/Assets/Editor/ReactiveGeometryPhase8/ReactiveGeometryPhase8Builder.cs`;
in `Assembly-CSharp-Editor`, since it writes Shader Graphs with
`ShaderGraphWriter`, which is there). *Create All* writes the three
graphs, the six materials and the volume profile first.

## 11. Phase 9: touches seen and heard

Phase 9 finished on 2026-12-20 ([plan and log](Done/Phase9-TouchesSeenAndHeard.md)). Its
scenes are in `Phase9`, built by
`Unity/Assets/Editor/ReactiveGeometryPhase9/ReactiveGeometryPhase9Builder.cs`
(*Sonosthesia > Reactive Geometry > Phase 9 > Create All*, or one at a
time; in `Assembly-CSharp-Editor`, as Phase 8's). Their scripts are in
`Phase9/Demos` (`Sonosthesia.ReactiveGeometry.Demos.Touch`). The
folder also holds `Sweep.unity`, the scene of the capacity sweep's
frame-rate pass ([Design](Design.md) §13.6): not a demo, not in the
catalogue.

**The scenes that sound** (`02` to `05`) share one path, the
Virtual Instrument's ([Design](Design.md) §6.6): the membrane's
`ContactSurface` reads its touches back, a `SurfaceTouchSource` (on the
membrane's child *Touch Source*, with its `SurfaceTouchPitch` and, in
`02` and `04`, a `TouchScaleFromPitchSet` that fills the scale from the
instrument's pitch library) writes a stream of `surfaceTouch` per
touch to the channel `surfaceTouches` (32 streams), a `GestureMap`
under the hub (*Channels*, on the game clock) maps it to the channel
`gestures` with the mapping `Phase9/Mappings/SurfaceTouch.asset`
(8 streams, the oldest stolen, as the instrument has eight voices), a
`SoundMap` maps that to the channel `voices` with the mapping of the patch
(`Phase9/SoundMappings`), and a `VoicePlayer` plays it on a
`WavetableSynthGenerator`. The three patches are
in `Phase9/Patches` (JSON, adapted copies of factory percussion
patches with no sustain and a ring of 0.4 s or less): *Membrane Chime*
(from *Metal Hit*), *Membrane Knock* (*Wood Knock*), *Membrane Tom*
(*Deep Tom*). The mappings are written from
`TouchScenePatches` in `Phase9/Demos` (*Phase 9 > Write Mappings*; *Create Sound Scenes* writes them and the three scenes). The
camera has the scene's one `AudioListener`. They need the sound
engine, the instrument package and the factory wavetables
(`Unity/Packages/com.sonosthesia.sound/Factory/Wavetables/FactoryWavetables.asset`); no collider and
no rigidbody. Each has an overlay (`TouchSceneOverlay`) that gives the
keys, the pitch rule and the last note, the time rule, the age of the
last touch when it was read and the delay from its strike to its note,
and the touches, notes and late ones so far. The time rule is
*Aligned* (each note 50 ms after its strike, the touches' spacing kept)
and **T** switches it to *Soonest* (each note as soon as its touch is
read, about two frames after its strike).

**What to listen for** (the owner's check, plan §8 item 5): whether a
touch sounds like that touch, heavy against light, hard against soft,
small against large; in `04_ProbePad` whether the notes sit on the
beat, which time rule is better, how the pitch rules and strides sound,
and whether the delay from a strike seen to its note heard is
acceptable.

### `01_ShadingBench`

Six simulated surfaces in pairs, struck together from code: on the
left as Phase 8 drew them, on the right as the Phase 8 scenes now draw
them. In front *Phase 8 Icosphere* and *Remedied Icosphere* (frequency
32, 10,242 vertices), behind them two tori (256 × 50), at the back two
planes (200 × 128): the shading bench's three surfaces, on the finer
meshes the owner chose on 2026-12-23 (until then 16, 72 × 24 and
32 × 32). A finer mesh carries a slower wave: the dent's speed is 1.1
on the icospheres and tori, and both waves' is 0.4 on the planes, under
the stable limit of each mesh. The left ones have no footprint,
no bending and the material `Phase9/Materials/BenchPhase8Membrane.mat`
(the membrane's, with the knee out of reach); the right ones have 4
rings, a bending of 1 and the knee. The fault fixed in the wave (the
glow's floor) is fixed on both sides, and the camera's anti-aliasing
and the tone mapper, which are the scene's, apply to both. There is no
contact and no sphere: `ShadingBenchStriker` (on *Shading Bench
Striker*) strikes each surface every second at a vertex the builder
chose (the icosphere's facing the camera, near the plane's centre, on
top of the torus's tube), going round the bench's three strikes: what
contact would write for a small hard, a middle and a large soft sphere
(radius 0.045, 0.075, 0.11), in blue, pink and orange. Its strike gain
is half the default and its glow gain and limit four times the
default's brightness, so the glow reads under the low, grazing light.

**Do.** Enter Play Mode and compare left with right: on the left the
rings of glow come out in steps along the mesh's edges, the dent's
edge is crumpled and bright patches go flat white; on the right the
rings are round and smooth and the white rolls off. Change the
striker's *Interval* or *Kinds*, or a wave's *Footprint Rings* and
*Bending*, while playing.

**Last checked** (2026-12-20, Phase 9 M6): built; both scene tests
passed (the Play Mode case: 24 strikes from code in its 3 s, every
wave holds something, nothing invalid); built again on the finer meshes
and both scene tests passed on 2026-12-23; captured on the coarser ones at frames 60, 120 and
180 (`Unity/Temp/ReactiveGeometryScenes/p9_after_Phase9_01_ShadingBench_*.png`).
Nobody but the agent has looked at it yet.

### `02_SwarmChimes`

The swarm of `Phase8/01_SphereSwarm` (32 spheres), on an icosphere of
frequency 32 where that scene's is 16 (the owner's choice, 2026-12-23;
the dent's wave runs at 1.1), each strike a short metallic note (*Membrane Chime*).
Its pitch is drawn at *Random* (seed 9, no note twice running) from
the major pentatonic scale of the library on C5 (72) over eleven
steps, to 96; its loudness from the sphere's momentum, its colour
(brightness and the table's position) from the sphere's size, its pan
from where it lands (the rest shape's x).

**Do.** Enter Play Mode and listen. **R** switches the pitch rule
between *Random* and *By place*: how high on the sphere it lands, low
notes at the bottom, high at the top.

**Last checked** (2026-12-20, Phase 9 M11): built; both scene tests
passed. In the Play Mode case's 4.3 s, 73 strikes, 73 touches read, none
lost, 72 streams and 72 notes (the last stream waiting for its time),
the eleven pitches of the scale all heard, each touch read about 33 ms
(two frames) after its strike. Built again on the finer mesh and both
scene tests passed on 2026-12-23. Heard only through the recorded
gestures; not yet by the owner.

### `03_TouchPropertiesHeard`

The three membranes and the three bouncing spheres of
`Phase8/02_TouchProperties`, each membrane with its own patch, channel
pair, gesture map and instrument: *Crisp* the chime, *Heavy* the tom,
*Lasting* the knock. Each kind of sphere has its own note (*By set*):
the small hard light sphere E5 (76), the middle one A4 (69), the large
soft heavy one E4 (64). The same sphere on three surfaces, and three
spheres on one surface, can be told apart by ear.

**Do.** Enter Play Mode and listen; compare the three spheres on one
membrane, then one sphere across the three. **R** switches *By set*
with *Random*.

**Last checked** (2026-12-20, Phase 9 M11): built; both scene tests
passed. In the Play Mode case, 21 strikes per membrane, all read, none
lost, 61 notes. The gestures of each kind, the mean of each: the small
sphere (76) energy 0.24, hardness 0.98, brightness 0.77; the middle
(69) 0.59, 0.72, 0.52; the large (64) 0.77, 0.36, 0.20. The test checks
that the small one is the harder and the brighter and the large one
the louder, each by a margin. Not yet heard by the owner.

### `04_ProbePad`

A probe (radius 0.08) over a flat membrane (40 × 40, a third of
`Phase8/04_DrivenProbe`'s wave force, so that a strike's dent is gone
when the next one comes). `ProbePadBeat` (on *Probe Beat*) strikes eight
points along the membrane's x, one every 0.5 s from 1 s in, in the
order 0, 3, 6, 1, 4, 7, 2, 5 (a point struck is still dented for a
while); each note is a knock (*Membrane Knock*), its pitch climbing the
major scale on C4 (60) by a stride of 2 (*Ascending*): 60, 64, 67, 71,
74, ..., round fifteen steps.

**Do.** Enter Play Mode and listen to the beat. **D** reverses the
climb (*Descending*), **S** changes the stride (1, 2, 3), **T** the
time rule (*Aligned*, *Soonest*), **M** gives the probe to the mouse
(it follows the pointer over the membrane's plane; hold the left
button to strike) with the pitch from where along the membrane it lands
(*By place*), and back. **R** switches *Ascending* with *Descending* as
well. The overlay shows the age of the last touch and the delay from
its strike to its note.

**Last checked** (2026-12-20, Phase 9 M11): built; both scene tests
passed. In the Play Mode case, 7 beats and 7 strikes (the last still in
contact at the end), none lost, one note per touch, each touch read
about 33 ms after its strike. At M13 (the same day) it was measured
live, 52 strikes per case, three runs, at 60 and 120 frames a second
under both time rules ([Design](Design.md) §6.6, *Touches in time*):
each touch two frames old when it arrives; from a strike to its note
about 60 ms at 60 fps and 35 at 120 under *Soonest*, 77 and 67 under
*Aligned*, about 3 ms of spread; 52 notes for 52 strikes. The audio
device's own latency comes on top. Not yet heard by the owner.

### `05_DenseSwarm`

The largest swarm this machine carries on the finest mesh of the
capacity sweep, less a fifth ([Design](Design.md) §13.6): 336 spheres
(the frontier with the remedies and the touches read is 424) on an
icosphere of frequency 80 (64,002 vertices, 128,000 triangles), as the
sweep measures it (the sphere set's defaults, seed 7, a launch of 1).
The wave's speeds are lowered to 0.4, under what its explicit scheme
carries on this mesh at two sub-steps (about 0.45). Every touch is
read; only those with an impulse of 0.1 or more (about two in a
hundred) give a note, a tom falling through the minor pentatonic scale
on A3 by a stride of 3 (*Descending*): about fifteen notes a second.

**Do.** Enter Play Mode, look and listen. **R** switches *Descending*
with *Random*. The touch source's *Smallest Impulse* thins or thickens
the notes while it plays (the overlay counts them).

**Last checked** (2026-12-20, Phase 9 M12): built; both scene tests
passed. In the Play Mode case's 4.3 s, 2,312 strikes and 2,284
touches read by the end (the rest still on their way back), none lost,
each read about 34 ms after its strike; 66 streams and notes on all
eleven steps of the scale. The impulses of the touches
(as sizes): a median of 0.043, 90 % under 0.076, 99 % under 0.11. Not
yet heard by the owner.

## 12. Scenes in other sections

Later features of this package have their scenes elsewhere, with
builders and tests. Paths are under `Unity/Assets/Scenes/`:

| To see | Open | Described in |
| --- | --- | --- |
| A Control Signals graph driving a simulated mesh | `ControlSignals/Phase1/XasProceduralMesh.unity` | [Control Signals Demos](../ControlSignals/Demos.md) |
| An imported model run by the simulation | `ModelImporter/01_ImportedBlob.unity` | [Model Importer Demos](../ModelImporter/Demos.md) |
| Path deformers driven by a Timeline and a control graph | `ModelImporter/02_ImportedCoral.unity` | as above |
| Channels: per-vertex values read by a Shader Graph | `ModelImporter/03_ImportedGlow.unity` | as above |
| Clips played as a pose under the deformers | `ModelImporter/04_ImportedClips.unity` | as above |
| Regions moved as rigid pieces | `ModelImporter/05_ImportedShell.unity` | as above |
| Many imported models at once | `ModelImporter/06_ImportedGrove.unity` | as above |

## 13. What no scene shows

Built and tested, with no scene in this section:

- `PathOffsetDeformer`, `PathTwistDeformer` and `PathWaveDeformer` (the
  twist appears in the Model Importer's coral scene);
- a path deformer on a tree and on a tube in one scene, which is what
  the single path pipeline made possible;
- the five tube types other than the torus knot;
- the performance presets of trees (Small, Large).

These are candidates in the [Backlog](Backlog.md).

## 14. Tests

Two test assemblies open the scenes of §2 (since Phase 7 M6). Each has
one case per scene, from one table,
`ReactiveGeometryDemoCatalogue` (`Unity/Assets/Scenes/ReactiveGeometry`,
in the scenes' own assembly `Sonosthesia.ReactiveGeometry.Demos`, which
also holds the Phase 1 to 3 controllers). The table gives, per scene,
its hosts with their vertex and triangle counts, whether it has a panel,
its action, whether it moves, and whether it needs the demo track (the
Phase 7 scene: both tests report it as ignored without the track).

| Assembly | Folder | What it checks |
| --- | --- | --- |
| `Sonosthesia.ReactiveGeometry.SceneTests` (Edit Mode) | `Unity/Assets/Tests/ReactiveGeometry/EditMode` | The scene opens additively with no missing script and nothing logged; its hosts are those of the table, generated, without error, with the table's counts; every `HostBoundComponent`, `NoiseDeformationSource` and `ImpulseWaveSource` has a host; a scene with a panel has one `UIDocument` with its panel settings and tree, its controller beside it, and every element the controller looks up, of the type it asks for. In a contact scene (Phase 8): every `ContactSurface` runs with no problem, one per host; every `SurfaceWave` has no problem; every set and probe found its surface; there is no collider and no rigidbody. In a scene struck from code (Phase 9 `01_ShadingBench`): one `ShadingBenchStriker`, with a wave per host and a vertex on each; no contact surface, collider or rigidbody. A scene that sounds (Phase 9 `02` to `04`) is checked as a contact scene, and `TouchSceneTests` adds: a touch source per membrane, with its surface and a pitch source with no problem and a scale; every scale adapter with no problem; one hub with no problem, each touch channel of `surfaceTouch` with 32 streams, each gesture channel of `gesture` with 8 streams, the oldest stolen; a gesture map per source, of the mapping for `surfaceTouch`; voices per source with a response, its patch and an instrument; one `AudioListener`. Without a scene, it checks the scale adapter (a pitch set and a range of steps give the notes its `Pitch(step)` gives, and a change of scale reaches the pitch source), the mapping (each term a field of `surfaceTouch`, no twist) and each response's patch, the gesture map copying a stream's `pitch` to its gesture and its note, and the whole path offline: a take of `surfaceTouch` through the mapping and each patch's response in `GestureHarness`, more momentum a higher level, more hardness a shorter onset, a smaller and more glancing sphere a higher centroid (each figure in `Unity/Temp/ReactiveGeometryScenes/touch_offline.tsv`). Also: two snapshots of one scene (below) are equal. `TreeAndMembraneOnTrackTests` (Phase 7 scene, ignored without the track): every route reaches a Geometry Control Slots with a target and no problem, whose target has the route's slot; stepping the director at 1/60 s for 30 s from its initial time strikes the membrane and moves every other routed value (each deformer's override, the membrane's stiffness and damping) |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` (Play Mode) | `Unity/Assets/Tests/ReactiveGeometry/PlayMode` | The scene plays 30 frames; its controller has bound its panel (`IsBound`); the action of the table runs; 30 more frames (for the Phase 7 scene the action checks that the view started the director, and the test then lets the track play 5 s and checks that it advanced; a contact scene of Phase 8 and a scene struck from code play 3 s more, so that its spheres reach their membranes or its striker strikes); then one readback per host: every live position is finite, and the largest distance from the rest position is at least 0.001 where the scene moves and at most 0.00001 where it does not. For a contact scene, also the counters of its contact and its wave, read once: strikes happened, no sphere and no wave value is invalid, and the wave holds something; for a scene struck from code, the striker struck each wave, and each wave holds something with no invalid value. For a scene that sounds (`TouchNotesProbe`), also: touches read and lost are at least the strikes less those still on their way back (a twentieth, at least two); streams begun are the touches less those filtered and those waiting for their time; no stream dropped or refused; notes were sent, each gesture at a pitch of the scene's scales; in `04_ProbePad` nothing lost and one note per touch; in `03` the small sphere's gestures are harder and brighter and the large one's louder. Nothing above a plain message is logged. Each case appends its readings to `Unity/Temp/ReactiveGeometryScenes/playmode.txt`. Explicit, in the same assembly (category `ProcGeoPerformance`, Phase 9 M13): `TouchDelayMeasurement` plays `04_ProbePad` four times (60 and 120 fps, *Aligned* and *Soonest*), 52 strikes each, and writes each touch's age and the delay from its strike to its note to `Unity/Temp/ReactiveGeometryScenes/touch_delay.txt`; it needs an audio device |

Scenes that stay still in Play Mode: the three of Phase 1 (no
simulation), `Phase3/01` (graph-distance mode turns both fields off; the
scene shows distance as colour), `Phase4/01` (simulated, but nothing
drives it) and `Phase4/02` (no simulation, no deformer). On 2026-12-16,
on the built scenes, the moving scenes showed a largest displacement
between 0.0078 (`Phase4/04`, after its impulse) and 1.02 (`Phase5/01`);
the figures change a little from run to run, with the frame times.

Run them as `Unity/AGENTS.md` describes, in the running, windowed
Editor (they need compute shaders):

```bash
unity command test run --mode editor --filter Sonosthesia.ReactiveGeometry.SceneTests --filter-type Assembly --json
unity command test run --mode playmode --async-tests true --filter Sonosthesia.ReactiveGeometry.PlayModeTests --filter-type Assembly --json
```

On 2026-12-16, after Phase 7 M8, the Edit Mode run took 6 s from the
command line (17 tests) and the Play Mode run 12 s (16 tests). After
M11, with the Phase 7 scene and the demo track: 19 Edit Mode tests
passed and 17 Play Mode tests (19 s); in the Phase 7 case the tree
moved by 0.71 and the membrane by 0.064 at the readback, after 5 s of
the track from 49.8 s. On 2026-12-20, at Phase 8 M9, on the Mac (Metal), demo track absent:
23 Edit Mode tests, 20 passed, 2 ignored (the Phase 7 ones), and
`Phase6/01_BranchGraphs` failed as it did before the phase (6943
vertices against 6944, a Metal difference); 21 Play Mode tests, 20
passed, 1 ignored. At the close of Phase 8 (M11, the same day) both runs gave
the same. At Phase 9 M6 (2026-12-20, the Phase 8 scenes rebuilt with the
remedies and `Phase9/01_ShadingBench` added): 24 Edit Mode tests, 21
passed, 2 ignored, `Phase6/01_BranchGraphs` failing as before; 22 Play
Mode tests, 21 passed, 1 ignored. At Phase 9 M11 (the same day, the
three scenes that sound added): 42 Edit Mode tests (15 of them
`TouchSceneTests`), 39 passed, 2 ignored, `Phase6/01_BranchGraphs`
failing as before; 25 Play Mode tests, 24 passed, 1 ignored. At M12
(`05_DenseSwarm` added): 44 Edit Mode tests, 41 passed, the same 2
ignored and 1 failing; 26 Play Mode tests, 25 passed, 1 ignored. At
Phase 9's close (M14, the same day) both runs gave the same: 44 Edit
Mode tests, 41 passed, 2 ignored, `Phase6/01_BranchGraphs` failing;
26 Play Mode tests, 25 passed, 1 ignored; and the explicit
`TouchDelayMeasurement`'s four cases passed at M13. The Play Mode scene tests also hold the explicit captures
(`ShadingCaptureTests`, category `ProcGeoShading`): the contact scenes
and the bench at frames 60, 120 and 180, with the share of clipped
vertices, in `Unity/Temp/ReactiveGeometryScenes`. Before Phase 8 gave the procgeo shaders a single
return each, `Phase4/02` and `Phase4/04` failed on Metal's shader
warnings. A
scene that is open in the Editor is reported as ignored by the Edit Mode
test: open another scene first.

**Snapshots.** `SceneSnapshot` (`Unity/Assets/Editor/ReactiveGeometry`,
assembly `Sonosthesia.ReactiveGeometry.Editor`) writes what a scene holds
as JSON, one line per visible serialized property, keyed by hierarchy
path, component type and property path, with references as asset or
hierarchy paths, plus three lines that are not properties: whether each
object is active (`#active`), and each component's place on its object
(`#index`) and whether it is enabled (`#enabled`). Without
`#index`, a component with no visible property (an `AudioListener`)
would leave no line, and its loss would go unseen; that happened once
(below). Menu *Sonosthesia > Reactive Geometry > Snapshots*:
*Write Before (Saved Scenes)* writes `Unity/Temp/ReactiveGeometryScenes/before/`,
*Write After (Built Scenes)* writes `after/`, and *Compare Before And
After* writes the differences to `diff/`. The `before` snapshots are
of the 16 hand-saved scenes as they are in git before Phase 7 (written
on 2026-12-16, and again when `#index` was added, the Phase 1 to 3
ones then from copies of those files). Every difference the builders leave is
expected:

- URP's camera data, which the Phase 1 to 3 builders add to every
  camera and two saved scenes lacked (`Phase2/01`, `Phase2/03`);
- URP's light data, which four saved scenes had (`Phase2/02`,
  `Phase4/03`, `Phase5/02`, `Phase6/01`) with URP's default values,
  and the builders do not add;
- the changes D11 of the Phase 7 plan asked for: `Phase2/02` at
  frequency 2, the overlay on `Phase4/02`, the noise target renamed
  *Noise Target Torus*.

The first Phase 1 to 3 builders dropped the `AudioListener` of the
Phase 1 and 3 cameras and put the Phase 2 controller after its panel;
the snapshot showed neither until `#index` was added, and the
builders now keep both as saved. The comparison does not see fields
that a file lacks (Unity shows a missing field at its default) or keeps
after a rename: those the files show, and the builders write them as the
code has them now (`Phase5` and `Phase6` gained `material`,
`dynamicChannels` and `updateWhenOffscreen` on their hosts; `Phase6`
lost the old class names of its two deformers). Scene-level settings
(lighting, ambient, fog) are not in a snapshot; they are byte for byte
the same in the built files.

The package's own tests build their geometry in code:

| Assembly | What it covers that the scenes rely on |
| --- | --- |
| `Sonosthesia.ProcGeo.Tests.EditMode` | Every generator, the simulation, the fields, the deformers, the path pipeline |
| `Sonosthesia.ProcGeo.Tests.PlayMode` | That a host renders, simulates and deforms in Play Mode |

## 15. Keeping this page current

When a change touches the host, a generator's settings, a field, a
deformer or the simulation:

1. Run the scene tests (§14). Then open every scene in §2 that uses
   what changed, enter Play Mode, and do what its section says. Check
   the Console.
2. If a scene needs repair, change its builder
   (`Unity/Assets/Editor/ReactiveGeometry/ReactiveGeometryPhaseNBuilder.cs`;
   for Phase 7, `Unity/Assets/Editor/ReactiveGeometryPhase7/`)
   and run it again. Its `.meta` keeps the GUID.
3. If a scene cannot be repaired, or another scene now shows the same
   thing better, mark it **Obsolete** in §2 with the reason and what to
   open instead. Do not delete it without the owner's word.
4. Add a new scene to §2 and give it a section, write it with a
   builder, and add it to `ReactiveGeometryDemoCatalogue` so that the
   scene tests cover it.
5. Update the status paragraph at the top and the "Last checked"
   column: the date, and what was checked and how.

A serialized field that is renamed needs `[FormerlySerializedAs]`, and a
class that moves between assemblies or namespaces needs `[MovedFrom]`,
or the scenes lose their values without an error. The generator settings
classes carry `[MovedFrom]` from the time they were in the core
assembly; the built scenes name the generators' assembly, but other
scenes and assets saved before may still rely on it.
