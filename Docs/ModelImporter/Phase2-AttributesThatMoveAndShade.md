# Model Importer - Phase 2: Attributes That Move and Shade Vertices

Phase 1 carried structure from Blender to Unity and moved models by their
paths and regions. Phase 2 makes the per-vertex metadata itself drive
vertices and their shading, and widens what Blender can author for that
purpose. Three tracks:

| Track | In one line | New in Blender | New in Unity |
| --- | --- | --- | --- |
| 1. Baked fields | Geometry Nodes compute structural fields; deformation and shading are shaped by them | A library of node groups built from Python | A surface stage for every model; attribute-driven vertex deformers; more channel effects; materials driven by fields and control signals |
| 2. Curves as paths | A model is driven by curves, not an armature | Curves to path samples; surfaces swept along them with exact bindings | A second path baker; closed paths |
| 4. Shape keys | Sculpted shapes become deformation bases blended by control signals | Shape keys to delta attributes | A shape stage under the skin; a shape deformer |

**State: planned, not started. Nothing here is built.** Written on
2026-12-08 as a design; kept at the section root as the plan of the next
phase since the documents were restructured on 2026-12-15. How imported
models work today (the file format, the import, channels, regions, clips)
is in [Design.md](Design.md), and the rules every phase follows are in
[Overview.md](Overview.md#9-how-work-is-done-here). The log of phase 1 is
[Done/Phase1-Foundation.md](Done/Phase1-Foundation.md); milestone names
such as M3 and M6 refer to its entries. Track numbers are the ones the
tracks were proposed under (tracks 3 and 5 are [Phase 3](Phase3-PiecesAndHandMadeModels.md)).
Spikes and milestones continue the numbering of phase 1.

What is known and what is inferred:

- **Run on this machine** (Blender 5.2.5, 2026-12-08): every Geometry Nodes
  node named below exists; curve control points have `radius` and `tilt`;
  shape keys can be created from Python; the exporter has `export_morph`,
  `export_morph_normal`, `use_mesh_edges` and `use_mesh_vertices`.
- **Confirmed by spike S1 in phase 1**: attributes written by a Geometry
  Nodes modifier reach the file when the modifier is applied; point, face
  and corner attributes are written as 32-bit floats; edge-domain attributes
  are dropped; nested dictionaries in `extras` arrive as JSON.
- **Read from the code**: vertex deformers run only inside the path
  pipeline; `PathSetData` supports closed paths, which may not be attached
  to a parent or be inextensible, and the importer never produces one; one
  vertex deformer exists (`VertexNormalOffsetDeformer`); a band exists for
  channels and a band and a front for regions, but neither for vertex
  displacement; four slots of four floats carry channels, each slot static
  or dynamic; the one material control slot is `material.color`.
- **Inferred, and so a spike below**: everything about how a node group
  built from Python behaves through `bake_modifiers` and export; whether a
  simulation zone can be stepped headless; what the exporter writes for a
  loose-edge mesh with point attributes; what `export_morph` writes when
  modifiers have already been baked.

## 1. Groundwork shared by the tracks

Four pieces that more than one track needs. They are milestone M7.

### 1.1 A surface stage for every model (gap G10)

Today a vertex deformer is a step of the path pipeline: it runs between the
skin and the normals, and a model without paths has no such step. The blob
of phase 1 can be moved only by the neighbour simulation.

The path pipeline's surface stage is, after M6, already separate in
structure: skin, vertex deformers, normals, publish. Phase 2 lets it run
without a skin:

| Host mode | Base pose comes from | Vertex deformers | Exists |
| --- | --- | --- | --- |
| Paths | The path skin (and a clip, if one plays) | Yes | Yes |
| Regions | Rest pose | No | Yes |
| Simulation | Rest pose plus the simulated state | No | Yes |
| **Surface** | Rest pose, copied | Yes | New |

The surface mode is one kernel that copies rest positions, normals and
tangents into the base buffers and clears the offsets (in place of
`SkinForDeformers`), then the existing deformers, compose and publish
kernels. Normals are recomputed, since displacement is all this mode does.
A new setting on `ImportedModelGeneratorSettings`, beside **Use Paths** and
**Use Regions**, chooses it for a model without paths; the simulation stays
the default so existing scenes do not change. Vertex deformers on region-bound and simulated models
are not planned here.

### 1.2 One definition of "weight from an attribute"

`AttributeBandChannelEffect` and `RegionMotionDeformer` each have their own
band. Phase 2 needs the same thing for vertices and for shape masks, so it
becomes one struct in C# and one HLSL include, used by all four:

| Shape | Weight for a vertex whose normalised attribute value is `a` |
| --- | --- |
| Uniform | 1 |
| Ramp | `a` (or `1 - a` when inverted): more where the attribute is larger |
| Band | 1 at `position`, falling to 0 at a distance of `width`; may wrap from 1 to 0 |
| Front | 0 ahead of `position`, 1 behind it, easing over `width` |

`a` is the attribute mapped to 0 to 1 by the range the model declares, or by
a range given on the component. `position` moves on its own at `speed`
ranges per second, as the channel band does. The weight is multiplied by the
component's spatial falloff and its amount. A missing attribute, or one that
is not a per-vertex float, gives weight 0 everywhere and a message in the
Inspector, never an exception. The attribute name is resolved to an id at
setup, not per frame.

**Weight sources.** A deformer and a channel effect that should act in the
same place (a swelling front and its glow) would each hold a copy of the
same attribute, shape, position and width, and drift apart when only one is
routed. So the weight can also live in a component of its own, an
**Attribute Weight Source**, with the slots `procgeo.attributeWeight.position`,
`.width`, `.speed` and `.amount`. A deformer, channel effect or shape mask
either holds its weight inline, as the band effect does today, or refers to
a source on the same host.

### 1.3 A vector kind for displacements

The schema tags each vector attribute as `direction` (axis-converted and
unit length), `position` (axis-converted, a point) or `data` (untouched).
Shape-key deltas and flow vectors with a magnitude are neither: they need
the axis conversion of a direction and the length of a position difference.
A fourth kind, `displacement`, is added to `schema.json`, the Python
package and the importer's one conversion function.

### 1.4 Geometry Nodes built from Python

A new module, `sonosthesia_rgeo/nodes.py`, builds node groups from code and
attaches them as modifiers. Recipes stay the source of truth: a node group
is described in version-controlled Python, not saved in a binary `.blend`.

- A node group ends in **Store Named Attribute** nodes that write
  `_name` attributes on the point or face domain.
- `export.bake_modifiers` already makes every modifier except the armature
  part of the mesh before point ids are stamped, so a node group may also
  change topology (scatter, sweep, realise) and its attributes belong to the
  final points.
- The recipe declares each attribute in its specs as now (id, format, kind,
  unit), and writes the measured minimum and maximum as the declared range,
  so a Unity band maps the real values to 0 to 1 without a hand-set range.
- The preflight checks them like any attribute: present, finite, in range.

Hand-authored node groups kept in a `.blend` asset library are a later
option (they fit [Phase 3](Phase3-PiecesAndHandMadeModels.md), with hand-made files).

## 2. Track 1: Baked fields driving deformation and shading

### 2.1 The idea

A field is a number or a vector on every point that says something about
where the point is in the model's structure: how far along the surface it is
from somewhere, which way "along" is, how thick the model is there. Blender
computes such fields well and Unity cannot cheaply: several need searches
over the whole mesh. Once baked, a field costs one buffer read per vertex at
run time, and whatever it shapes follows the model's structure instead of
straight-line space.

The strongest case is the **arrival time**. Any process that spreads over a
model (growth, frost, burning, a crack, paint) can be run once in Blender
and stored as one scalar per point: the time at which the process reaches
that point, normalised to 0 to 1. At run time a front whose position is a
control signal replays the process, forwards or backwards, at any speed.
`RegionOrder` on the shell of phase 1 is this idea per plate.

A field drives two things, and most effects want both at once:

- **Where the surface moves**: vertex deformers weighted by the field.
- **How the surface looks**: glow, colour, coverage and texture, through
  channels and materials. Frost is a swelling of the surface, and it is also
  a white crystalline coat with a bright edge and a glitter that fades.

Phase 1 has the plumbing for the second (channels, static and dynamic, and
one effect that puts a band on an attribute). This track adds the effects
and the material side, and keeps the look and the motion in step by letting
both read one weight (section 1.2).

### 2.2 What crosses from Blender to Unity

| Field | Blender mechanism | Attribute | Moves | Looks |
| --- | --- | --- | --- | --- |
| Distance along the surface from a source set | *Shortest Edge Paths* (total cost), sources from a selection, a vertex group or the lowest points | `SurfaceDistance`, float, metres | Bands and fronts that follow the surface; wave phase | Rings and pulses that run along the surface; a coordinate to scroll a pattern along |
| Arrival time | The same, normalised; or several sources with different start times (minimum of `distance / speed + start`); or a simulation zone, baked | `ArrivalTime`, float, 0 to 1 | Fronts that replay a process | Coverage behind the front, a rim on it |
| Flow direction | Gradient of the distance over the surface: at each point, the edge-weighted mean direction towards increasing distance, projected on the tangent plane | `FlowDirection`, Float3, `direction` (already in the schema) | Offsets along the surface | A direction to stretch or streak a pattern along |
| Thickness | *Raycast* from each point against the model along the inverted normal | `Thickness`, float, metres | Ramps: thin parts move more | Back-lit translucency in thin parts |
| Sharpness | Mean unsigned *Edge Angle* of the edges at a point | `Sharpness`, float, radians | Ramps and bands on ridges and creases | Edge highlights, wear, rim glow |
| Proximity to a guide | *Geometry Proximity* to another object (a hand-placed blob, a curve) | `GuideDistance`, float, metres; optionally `GuideDirection`, Float3 | Effects centred on an authored place that is not a point of the mesh | A hot spot or a stain centred there |
| Any hard mask, softened | *Blur Attribute* over a vertex group or a face selection | Whatever id the recipe gives it, float, 0 to 1 | Weights | Masks |

All of these are per point and float, which is what the stock exporter
carries. The existing ids `DistanceFromRoot`, `DistanceToTip` and
`LocalBranchPosition` stay what they are (measures along paths);
`SurfaceDistance` is the general one.

How the two sides interact, step by step:

1. **Recipe.** After building the surface, the recipe calls a function of
   `nodes.py` per field, naming its sources:
   `nodes.surface_distance(obj, sources="Base")`,
   `nodes.arrival_time(obj, sources={"Base": 0.0, "Tip": 0.4})`,
   `nodes.thickness(obj)`. Each adds a modifier.
2. **Look.** Through MCP the agent switches the viewport to the attribute
   (the viewer node, or a colour attribute written for preview only) and
   takes a screenshot, so a field that runs the wrong way or leaks through a
   thin wall is caught in Blender.
3. **Preflight and export.** Unchanged. The modifiers are baked, the
   attributes are checked against their declared ranges, and the read-back
   check confirms each reached the file.
4. **Import.** Unchanged in kind: the attributes appear in the asset with
   their units and ranges, the asset Inspector lists them, and the debug
   overlay colours the model by any of them. `GuideDirection` and the like
   use the `displacement` or `direction` kind.
5. **Use, for motion.** A vertex deformer names the attribute. Its Inspector
   shows the range it resolved, or why it does nothing.
6. **Use, for looks.** Two routes, described in section 2.4. Per vertex: a
   channel effect names the attribute and writes a dynamic channel. Per
   pixel: the generator settings put the field in a static channel (the
   **Static Channels** list of M3), and the material computes the effect
   from it and from properties that control signals drive.
7. **Check.** The Blender value is also the reference for the framework's
   own `GraphDistanceOperator`: both are shortest paths over edges, so a
   test compares them on the imported mesh.

### 2.3 What Unity gains: motion

Three vertex deformers, each a component with control slots, in
`Runtime.URP/Authoring`, with their operations in the core:

| Component | Offset of a vertex | Slots (proposed) |
| --- | --- | --- |
| **Vertex Attribute Offset Deformer** | `direction × amount × weight`. The direction is the base normal, a `Float3` attribute (`FlowDirection`), or a fixed axis. The weight is the shape of section 1.2 | `procgeo.vertexOffset.amount`, `.position`, `.width`, `.speed` |
| **Vertex Attribute Wave Deformer** | Along the base normal: `amplitude × sin(2π (cycles × a - speed × time)) × envelope`, where `a` is the normalised attribute. The wave's phase is the attribute, so crests are lines of equal surface distance | `procgeo.vertexWave.amplitude`, `.cycles`, `.speed`, and the envelope's `.position`, `.width` |
| **Vertex Attribute Noise Deformer** | Along the base normal: noise of the rest position and time, scaled by amplitude and weight | `procgeo.vertexNoise.amplitude`, `.frequency`, `.speed` |

Things that follow from the framework as it is:

- **Normals must be recomputed.** Skinned normals do not see vertex
  deformers (M6). A model that uses these deformers pays the normal pass:
  about 0.5 ms per million vertices.
- **Displacement is clamped** by the stage's maximum displacement, which
  also pads the bounds. The components' Inspectors show the limit.
- **They compose with everything that already exists.** On a path-skinned
  model they run on the skinned base pose, so a swelling front travels up a
  tentacle that is also bending and playing a clip.
- **Each enabled vertex deformer is one dispatch**, and with any of them
  the surface stage is three dispatches instead of two (recomputed normals).

### 2.4 What Unity gains: looks

There are two places to compute a look, and [Design](Design.md#124-three-tiers-of-look) §12.4
already ranks them: per pixel in the material where that is possible, per
vertex in a channel where it is not.

| | Per pixel: static channel and material | Per vertex: dynamic channel |
| --- | --- | --- |
| The field arrives as | A static channel, uploaded once | An attribute buffer the effect reads |
| Computed | In the fragment shader, from the field and a few material properties | By one compute dispatch per effect per frame |
| Sharpness | The pixel: a front can be a hairline on a coarse mesh | The mesh: a front is as soft as the triangles are large |
| Patterns finer than the mesh (crystals, veins, grain) | Yes: procedural nodes or textures, masked by the field | No |
| Can depend on what happened at run time (displacement, path motion, region activity, a trail that fades) | No | Yes |
| Moved by | A material property, driven by a control slot | A slot, or the effect's own drift |
| Cost | Nothing beyond the shader | About one dispatch each |

A field-only look (a front, a ring, a coat of frost) belongs per pixel.
Anything with memory or that reads the deformation belongs per vertex. Many
effects use both: the frost's coat and edge per pixel, its fading glitter
per vertex.

**Per vertex: channel effects.** One changed and three new, beside the
displacement, path-sample and region-activity effects that exist:

| Component | Writes | Slots |
| --- | --- | --- |
| **Attribute Band Channel Effect** (exists; gains shapes) | The weight of section 1.2: uniform, ramp, band or front, where today it is always a band. In a channel two wide it writes the coverage in the first component and the rim (the easing zone of a front) in the second. Band stays the default, so existing scenes do not change | `procgeo.channelBand.amplitude`, `.position`, `.width`, `.speed` (unchanged) |
| **Attribute Wave Channel Effect** | Crests whose phase is the attribute: the glow twin of the wave deformer, with the same parameters so the two stay in phase. A sharpness turns soft waves into thin rings or pulses | `procgeo.channelWave.amplitude`, `.cycles`, `.speed`, `.sharpness` |
| **Attribute Noise Channel Effect** | Animated noise of the rest position, scaled by the weight, with a threshold: a shimmer over thin parts, or sparse glitter | `procgeo.channelNoise.amplitude`, `.frequency`, `.speed`, `.threshold` |
| **Trail Channel Effect** | The only effect with memory. It keeps one value per vertex: each frame the larger of the decayed previous value and what another effect just wrote to a source channel. Behind a moving front it leaves an afterglow | `procgeo.channelTrail.decay`, `.gain` |

With vertex deformers in use, the existing **Displacement Channel Effect**
lights exactly what they move, with nothing to keep in step.

The trail holds state between frames, which nothing else in the channel
pipeline does (the dynamic stream is cleared every frame). Its buffer is
reset with the host, it does not rewind when a Timeline is scrubbed
backwards, and a skipped update out of view decays it by the time missed
when the host catches up.

**Per pixel: materials driven by fields.** Three pieces:

- **Fields in static channels.** Exists since M3: each entry of the
  generator settings' **Static Channels** list puts one attribute in a slot,
  mapped to 0 to 1 by its declared range.
- **Material Property Control**, a new component. M3 noted that a per-pixel
  band was not built because the material property had no control slot. This
  component lists properties of a renderer's material (a float, a colour or
  a vector each) and offers a control slot per entry, named `material.<name>`.
  It generalises the `URP Lit Color Control Slot` that exists for
  `material.color`. The front's position, its width, a ripple's phase and a
  colour are then routed like any deformer parameter, and unlike a channel
  effect's drift they follow the Timeline when it is scrubbed.
- **Graph helpers.** `ShaderGraphWriter` builds each demo's Shader Graph
  from code. It gains functions that emit a small cluster of stock nodes and
  return its output, so a graph is a few calls:

| Helper | Computes | From |
| --- | --- | --- |
| `Front` | Coverage (0 ahead, 1 behind) and rim (a bright line on the front) | A field in a static channel; position and width properties |
| `Rings` | Thin rings or broad waves of equal field value | A field; cycles, phase and sharpness properties |
| `Pattern` | A cellular or cloudy pattern in object space, with no texture asset | Stock *Voronoi* and *Gradient Noise* nodes; a scale property |
| `Scroll` | A pattern that slides along the surface | `SurfaceDistance` as one coordinate, object space for the rest; an offset property |
| `Translucency` | Light showing through thin parts | `Thickness`; a colour and a strength |
| `EdgeGlow` | A highlight on ridges | `Sharpness`; a threshold and a colour |

The helpers are code that writes nodes, not sub-graph assets: M3 found that
a graph reading stock nodes was enough, and whether the writer can produce
sub-graphs is not known.

**Keeping the look and the motion together.** A deformer and an effect that
each hold their own position drift apart as soon as one is routed and the
other is not. The weight source of section 1.2 is the answer for per-vertex
work: one component holds the weight, and the deformer and the channel
effects refer to it. For a per-pixel look the same control signal is routed
to the weight source's position and to the material's position property.

**Channel capacity.** A mesh has sixteen channel components in four slots,
and a slot is all static or all dynamic (M3). A layout that serves most of
this track:

| Slot | Rate | Holds |
| --- | --- | --- |
| UV1 | Static | `ArrivalTime`, `SurfaceDistance`, `Thickness`, `Sharpness` |
| UV2 | Static | `FlowDirection` (three), one spare |
| Vertex colour | Dynamic | Glow, rim, trail, shimmer |
| UV3 | Either | Spare: a second dynamic set, or more static fields |

A model cannot carry every field and every effect at once. The demo models
each take what their use case needs.

### 2.5 Use cases, for tests and the demo

| # | Use case | Model | Moves | Looks | Checked by |
| --- | --- | --- | --- | --- | --- |
| 1 | **Frost.** A front over `ArrivalTime`, from two sources that start at different times | The blob, in surface mode | The surface swells as the front passes and stays raised | Per pixel: a white coat with a crystal pattern behind the front, a bright rim on it. Per vertex: glitter on the rim that fades behind it (noise into a trail) | Every vertex behind the front is displaced by the amount, every vertex ahead is at rest. Coverage and rim channels against the same weight. The trail decays by the configured factor per second |
| 2 | **Ripple round a bend.** Waves spread from one end of a horseshoe-shaped tube. Beside it, the same wave driven by straight-line distance jumps the gap between the arms | A new `Horseshoe` model | A travelling wave along the normal | Crests glow, in phase with the wave (the wave channel effect); thin rings per pixel between them | Phase at a vertex equals its attribute value, for the deformer and the channel alike; the two arms differ |
| 3 | **Fins.** | A new `Finned` model: a body with thin plates | Noise scaled by inverted `Thickness`: thin fins flutter, the body is still | Light shows through the fins and not the body (per pixel); a shimmer runs over the thin parts (noise channel) | Displacement and shimmer of body vertices under a threshold; of fin tips above one |
| 4 | **Peristalsis.** A band over `DistanceFromRoot`, on a tentacle that is also playing a clip | The animated tentacle of phase 1, with the field added | The band offsets along `FlowDirection`: a bulge slides to the tip | The bulge carries a colour band (one weight source for both); a pattern scrolls along the surface ahead of it | Offsets are tangent to the skinned surface; the channel band's centre is the deformer's |
| 5 | **Ridges.** | The shell or the coral | A small swell on sharp edges | Edge glow from `Sharpness` | Attribute values against the angles Blender reports |
| 6 | **Nerves.** Nothing moves: pulses of light run outwards from several sources and leave a fading trace | The coral | None | Sharp rings over `SurfaceDistance` (wave channel) into a trail; the base colour from `ArrivalTime` | Shading only: the dynamic stream against CPU expectations over several frames |

Fixture for EditMode tests: `FixtureFields.rglb`, a short horseshoe tube with
`SurfaceDistance`, `ArrivalTime`, `FlowDirection` and `Thickness`. On a tube
of constant radius every one of them has a value known in closed form (the
distance is the arc length of the ring a point is on, the flow is the path
tangent, the thickness is the diameter), so the Blender tests compare the
node groups with arithmetic, and the Unity tests compare deformed positions
and channel values with arithmetic.

How looks are tested. Channel effects are checked as M3 checks them: the
dynamic stream is read back from the mesh and compared with values computed
on the CPU. Material Property Control is checked by reading the property
back from the material. The per-pixel helpers cannot be checked that way,
so one PlayMode test renders the fixture with a front at a known position
and compares the colour at pixels on either side of it. The demo's graphs
are otherwise checked by eye, from captures and the manual checks in the
scene's section of [Demos.md](Demos.md).

Demo: `07_ImportedFields`, stations for use cases 1, 2, 3 and 6 on a
Timeline with a control-curve track, and use case 4 added to the existing
clip demo's tentacle. Each station has a generated Shader Graph.

### 2.6 Implementation plan

| Step | Work | Done when |
| --- | --- | --- |
| **S5** spike | Build a node group from Python that stores a float and a vector attribute; bake, stamp point ids, export, read back. Compare *Shortest Edge Paths* with `measures.edge_distance` (the package's own Dijkstra) on the tentacle. Try a simulation zone: can it be advanced headless by setting frames, and does its result survive the bake. In Unity: have `ShaderGraphWriter` emit a *Voronoi* node, a *Gradient Noise* node and a vector property, and write a material property from a control slot | The S1 table has rows for node-built attributes; the simulation zone is in or out; the writer's reach is known |
| **M7** groundwork | Sections 1.1 to 1.4: the surface mode in the host and settings, the shared weight and the weight source (with the channel band and region shapes moved onto the shared weight without changing their behaviour), the `displacement` kind, `nodes.py` with its first group | The blob runs a `VertexNormalOffsetDeformer` in surface mode; existing band and region tests pass unchanged |
| **M8** field library | `nodes.py`: surface distance, arrival time (multi-source), flow direction, thickness, sharpness, guide proximity, blur. New ids in `schema.json`. Recipes `horseshoe` and `finned`; `FixtureFields`. Blender tests against closed-form values | Headless Blender tests pass; the fixtures import with the attributes and ranges expected |
| **M9a** motion | The three vertex deformer operations, kernels and components; slots and their rows in the Control Signals manual; Inspectors that show the resolved range or the problem; tests for each shape, for layering on a path-skinned model, for a missing attribute and for allocation; the graph-distance comparison | Tests and log entry |
| **M9b** looks | Shapes and the two-wide output on the band effect; the wave, noise and trail effects with slots, Inspectors and manual rows; `MaterialPropertyControl` in the signals package; the graph helpers in `ShaderGraphWriter`; channel tests against CPU expectations, the trail over several frames and across a skipped update, the render test; demo `07_ImportedFields` with its graphs; budgets for the new models | Tests, demo and log entry |

## 3. Track 2: Curves as paths

### 3.1 The idea

In phase 1 a path starts life as a polyline in a recipe, becomes a chain of
bones, travels as glTF joints and is turned back into path samples by
`PathBaker`, which also converts bone weights into sample weights by
projecting each point onto each bone. It works, and it gives clips. It also
has limits that come from the armature, not from the framework:

- a path cannot be closed, though `PathSetData` supports closed paths;
- a dense path means hundreds of bones;
- weights are lost where bones crowd (the coral puts one branch on each
  trunk point for that reason), and rings of a tube can shear slightly
  because nearby bones weight the points of one ring differently;
- nobody can draw an armature the way they can draw a curve.

A Blender curve is a path already: an ordered run of points with a radius
and a tilt, open or cyclic, editable by hand, and the native output of many
Geometry Nodes. And **Curve to Mesh** is the same construction as the
framework's skin: a profile carried along frames. A surface swept along a
curve knows, for every point, which curve it belongs to and how far along it
is, which is everything a binding needs.

### 3.2 What crosses from Blender to Unity

| Data | In Blender | In the file | In Unity |
| --- | --- | --- | --- |
| Path samples | Curve object, or curves produced by Geometry Nodes, resampled to a chosen count per spline | The path carrier (below) | `PathSetData` samples |
| Open or closed | The spline's cyclic flag | Per-path table | `PathFlags.Closed` |
| Hierarchy | Declared in the recipe: child spline, parent spline, parameter on the parent. The resample puts a sample at each attachment | Per-path table: parent path and parent sample | Parent-first paths attached at a sample |
| Response | A float attribute on curve points (or a rule in the recipe: 0 at the root, 1 at the tip) | Per-sample value | `PathSetData.Responses` |
| Binding | Captured on the curve before the sweep: the spline's index and the *Spline Parameter* factor. Both survive **Curve to Mesh** as point attributes | `_PATH_ID` and `_PATH_PARAMETER`, point attributes on the surface | Four sample indices and weights per vertex, computed from the parameter alone |
| Radius | The curve's radius scales the profile | Shapes the mesh; also written as `BranchRadius` | An ordinary attribute |
| Tilt | Turns the profile about the curve | **Not carried.** It shapes the mesh in Blender, and the binding stores each vertex's rest offset in whatever rest frames the importer builds, so any rest shape is reproduced exactly | Nothing |

**The carrier.** The samples need a place in the file that is not an
armature. Two candidates, to be settled by spike S6:

| | A. A polyline mesh | B. A table in `extras` |
| --- | --- | --- |
| How | A second object in the file: vertices and loose edges only, exported with `use_mesh_edges`, with point attributes `_SAMPLE_INDEX`, `_PATH_ID` and `_RESPONSE`. The per-path table (parent, parent sample, closed) is JSON in `extras` | Everything in the mesh's `extras`: positions and responses as arrays of numbers, plus the per-path table |
| For | Binary, compact at any size, visible in a glTF viewer | Certain to work: S1 showed nested `extras` arrive intact. A small change to the reader |
| Against | Not run: the exporter may reorder or merge vertices of a line primitive (hence `_SAMPLE_INDEX`), and whether point attributes are written for one is unknown | JSON grows with the sample count: about 150 KB for 2,000 samples. The rule of [Design](Design.md#56-what-the-profile-cannot-hold) §5.6 is that large tables do not belong in `extras` |

Prefer A if the spike shows it carries point attributes; otherwise B, with a
limit on the sample count stated in the preflight. Either way the profile
number goes to 2, and a file has an armature or a curve carrier, not both.

**The binding.** `PathBaker` projects points onto bones. The curve baker
does not look at geometry at all: a vertex with parameter `t` on a path of
`n` samples sits at `t × (n - 1)` between two samples and is bound to those
two with a linear blend, wrapping on a closed path. That is what the
framework's own tube generator does (`SkinBindingData.FromTube`). The
binding has room for four samples, so a smoother weighting is a later
change if the linear one shows facets between samples.
`SkinBindingData.FromRestPose` then computes the rest offset, so the rest
pose is exact as before. Every vertex of a ring has the same weights, so
rings stay rigid, and no weight is ever lost.

Where sweeps meet (a branch on a trunk), the recipe fuses the tubes as the
coral does, with a voxel remesh, and transfers `_PATH_ID` and
`_PATH_PARAMETER` from the tubes to the fused surface with
*Sample Nearest Surface*. The binding near a junction is then that of the
nearest tube, which is what the bone-projection rule approximated.

**Limits to accept in phase 2.**

- **No clips on curve-carried paths.** Clips are baked from actions on
  bones. A model that needs clips keeps an armature. Animated curves could
  be sampled per frame into the same clip format later; the format already
  holds a position and a twist per sample per frame.
- **Rest frames are the kernel's.** As in M2, frames are built by
  `PathFrames.Build`; the curve's own normals are not imported.
- **A closed path has no parent and is not inextensible**, which are the
  framework's rules.

### 3.3 Blender-side workflow

A new module `sonosthesia_rgeo/curves.py`:

- `from_object(curve_obj, samples)` and `from_evaluated(obj, samples)`
  return the package's existing `Chain` objects (with a `closed` flag added)
  from a curve object, or from the curves a Geometry Nodes modifier
  produces. The second reads the evaluated `Curves` data, so a node group
  that grows strands can be the author of the paths.
- `sweep(chains, profile, radius)` builds the surface with **Curve to
  Mesh** through a node group that captures the spline index and factor
  first, and stores them. `shapes.add_tube` remains for recipes that want
  explicit rings.
- `write_carrier(obj, chains)` writes the samples in the carrier the spike
  chose, and `paths.check` gains the closed-path rules.

The preflight adds: every surface point has a path id that exists and a
parameter in 0 to 1; no path has fewer than two samples; attachments sit on
a parent sample; closed paths are roots.

Through MCP the loop is the same as for bones, with one gain: a person can
grab a curve's handles in the viewport, and the agent re-runs the recipe's
export step on the edited curve.

### 3.4 Use cases, for tests and the demo

| # | Use case | Model | Shows | Checked by |
| --- | --- | --- | --- | --- |
| 1 | **Ring.** A closed loop that a wave travels round without end, and that a twist turns inside out | A torus knot swept from one cyclic curve | Closed paths, which bones cannot give | No seam: positions and normals are continuous across the first and last sample, at rest and deformed |
| 2 | **Ribbon.** A flat band drawn as a Bezier curve with tilt, bent and twisted by path deformers | One open curve, a flat profile, hand-set tilt | That tilt needs no carrier; hand-editable paths | Rest pose equals Blender's mesh within 1e-5 |
| 3 | **Kelp bed.** Two hundred strands grown by a node group, each its own path, swaying under one noise deformer and one attractor | Strands scattered on a base by Geometry Nodes | Paths authored by nodes; many paths in one model at the cost of one resolve dispatch | Budget: 200 paths, about 1,600 samples, within 0.5 ms; every strand's root sample fixed |
| 4 | **Veins.** Curves traced over a surface by *Edge Paths to Curves* from shortest paths, swept into raised veins that then pulse | The blob plus generated curves | Structure discovered by nodes becoming paths | Path count and hierarchy against the node group's output |
| 5 | **Parity.** The straight tube of phase 1's parity test, built a third way | `FixtureCurveTube` | That the curve route matches the generator and the bone route | Positions against the line-tube generator within 1e-3 under bend, wave and twist |

Fixtures: `FixtureCurveTube` (open), `FixtureRing` (closed, 16 samples),
`FixtureCurveBranch` (a parent and two attached children).

Demo: `08_ImportedCurves`: the ring, the ribbon and the kelp bed, each with
path deformers routed from a control graph.

### 3.5 Implementation plan

| Step | Work | Done when |
| --- | --- | --- |
| **S6** spike | Export a loose-edge mesh with `_SAMPLE_INDEX`, `_PATH_ID` and `_RESPONSE` beside a surface; read the file: primitive mode, vertex order, which attributes arrived. Capture spline index and factor before **Curve to Mesh** and confirm they are on the mesh after the bake. Read evaluated curves from a Geometry Nodes modifier headless | The carrier is chosen; the capture is confirmed or replaced by a computed parameter (nearest point on the path) |
| **M10** curves in Blender | `curves.py`; the `closed` flag on `Chain`; the carrier writer; preflight rules; profile 2 in `export.py` and its read-back check; recipes `ring`, `ribbon`, `kelp`; the three fixtures; Blender tests | Headless Blender tests pass; files verify against their manifests |
| **M11** curve import | The reader accepts profile 2 and the carrier; `CurvePathBaker` in the importer's Editor assembly (samples, hierarchy, closed flag, parameter binding); `ImportedPathSet` keeps the closed flag it now strips; importer version bump; tests for rest pose, first-contribution continuity, the seam of a closed path, attachments, parity, malformed carriers and the 200-path budget; demo `08_ImportedCurves` | Tests, demo and log entry |

## 4. Track 4: Shape keys as deformation bases

### 4.1 The idea

A shape key is a second position for every point, sculpted by hand: the
model swollen, pinched, opened, bristling. Procedural deformers cannot make
these, and an artist can make them in minutes. Blended by a control signal
they are art-directed deformation; multiplied by a field of track 1 they
become something Blender itself cannot easily do: **a shape that travels**.
A "swollen" key under a band over the surface distance is a bulge moving
along a tentacle.

### 4.2 What crosses from Blender to Unity

| Data | In Blender | In the file | In Unity |
| --- | --- | --- | --- |
| A shape | A shape key relative to the basis | The carrier (below): one delta per point | A dense buffer of deltas, one `Float3` per point per shape |
| Its name | The key's name | In the manifest | The name a component refers to, resolved at setup |
| Its size | Largest delta, measured at export | In the manifest | Bounds padding; a warning when a shape exceeds the displacement limit |
| Where it applies | Zero deltas elsewhere | Same | Counted at import (how many points move) for the Inspector |

**The carrier.** Two candidates, to be settled by spike S7:

| | A. Delta attributes | B. glTF morph targets |
| --- | --- | --- |
| How | The package reads each key, subtracts the basis and writes a point attribute `_SK_<NAME>`, a `Float3` of kind `displacement` (section 1.3). The stock exporter carries it like any attribute | `export_morph` on; the exporter writes position deltas per file vertex; the reader welds them by `_POINT_ID` |
| For | Every step is already built and tested: attribute write, export, read-back check, weld, axis conversion | Standard. A glTF viewer shows the shapes. Normal deltas can come along (`export_morph_normal`) |
| Against | Not standard; a viewer shows nothing | Not run. The profile exports with modifiers applied, and applying modifiers on export prevents shape-key export (read from the exporter's source, not run); our recipes bake modifiers themselves, which may or may not avoid that. Blender also refuses to apply modifiers to a mesh that has shape keys, so the order of operations in a recipe is constrained either way |

Prefer A unless the spike shows B working with the profile's options
unchanged. With either carrier a recipe adds shape keys **after** its
modifiers are baked, since the keys must belong to the final points.

**Where the delta is applied.** Blender applies shape keys before the
armature, so a shape rides with the skin. Unity should do the same, or the
Blender preview lies and a bulge on a bent tentacle points the wrong way.
The skin kernel already computes `position = frame origin + frame × rest
offset`, with the rest offset stored in the vertex's blended rest frame. So:

1. At import, each delta of a path-bound model is converted into the same
   blended rest frame as the vertex's rest offset.
2. At run time a **shape pass** runs before the skin: for every vertex,
   `shape offset = Σ weight × mask × delta` over the active shapes, written
   to one buffer.
3. The skin kernels add the shape offset to the rest offset. One more
   buffer read; no extra frame arithmetic.

On a model in surface mode (section 1.1) there are no frames and the delta
is added in rest space. Vertex deformers run afterwards as now, on a base
pose that already includes the shapes. Region-bound and simulated models
do not get shapes in this phase.

**Normals.** Recomputed normals follow shapes for free. Skinned normals do
not, as with vertex deformers; normal deltas (carrier B, or computed at
import from the shaped mesh) would fix that and are left for later.

### 4.3 What Unity gains

- **In the asset**: an `ImportedShapeSet` (names, deltas, largest delta and
  moving-point count per shape). The asset Inspector lists them.
- **In the core**: a shape buffer set on the path pipeline and the surface
  stage, and the shape pass. Storage is dense: 12 bytes per point per shape,
  160 KB for a shape on the coral. Sparse storage is worth building only if
  a model with many local shapes shows the memory or the pass to matter.
- **Shape Key Deformer**, one component per shape in use:

| Field | Meaning | Slot (proposed) |
| --- | --- | --- |
| Shape | The key's name. A name the model lacks does nothing and the Inspector lists the names it has, as the clip player does | |
| Weight | 0 is rest, 1 is the sculpted shape. Clamped to a range on the component (default -1 to 2) | `procgeo.shapeKey.weight` |
| Mask | Optional: the attribute weight of section 1.2 (attribute, shape, position, width, speed), inline or from a weight source, so a glow can travel with the shape | `procgeo.shapeKey.position`, `.width`, `.speed` |

Each enabled component is one dispatch of the shape pass, accumulating into
the shape offset; several components may use the same shape with different
masks. If a model with many shapes makes the count matter, unmasked shapes
can be blended in one dispatch.

### 4.4 Use cases, for tests and the demo

| # | Use case | Model | Shows | Checked by |
| --- | --- | --- | --- | --- |
| 1 | **Four shapes, four bands.** A blob with keys "Spikes", "Swell", "Pinch" and "Lobes", each weight driven by one audio band | The blob, in surface mode | Shapes as control targets; several shapes adding | At weight 1 of one shape, positions equal Blender's shaped mesh within 1e-4; at 0.5, halfway |
| 2 | **Swallow.** A "Bulge" key under a band over `DistanceFromRoot`: the bulge travels from tip to root of a tentacle that is curling in a clip | The animated tentacle with one key | A shape that travels; shapes under the skin; layering with clips | With the path bent 90 degrees the bulge is still radial: each delta is perpendicular to the skinned path tangent as it was at rest |
| 3 | **Bloom.** The coral's branch tips open ("Open" key) in a front over `ArrivalTime` from the base, then close | The coral with one key, sculpted at the tips only | Masks from track 1 fields; local shapes | Points outside the key's support never move; moving-point count matches the import report |
| 4 | **Overdrive.** Weight past 1 and below 0 | Any of the above | The clamp and the bounds padding | Bounds contain the mesh at the weight limits |

Fixture: `FixtureShapes.rglb`, the fixture tentacle with two keys whose
deltas are known in closed form: "Bulge" (radial, 10% of the radius, on the
middle third) and "Lean" (a constant sideways offset on the tip half).

Demo: `09_ImportedShapes`: the blob driven by an XAS analysis of an audio
file (use case 1), the tentacle (2) and the coral (3).

### 4.5 Implementation plan

| Step | Work | Done when |
| --- | --- | --- |
| **S7** spike | On the tentacle with baked modifiers and an armature: add a key, export with `export_morph` on and the rest of the profile unchanged, read the file. Then write the same key as a `_SK_` attribute. Compare both with Blender's shaped positions after welding | The carrier is chosen and the order of operations in a recipe is written down |
| **M12** shapes in Blender and at import | `sonosthesia_rgeo/shapekeys.py` (add a key from a function of the points, list keys, write the carrier, largest delta into the manifest); preflight (finite, declared, after bake); the reader and `ModelBaker` build `ImportedShapeSet`, converting deltas into rest frames for path-bound models; asset Inspector; importer version bump; `FixtureShapes`; Blender and importer tests | Fixture imports with both shapes; deltas match closed-form values |
| **M13** shape stage and deformer | Shape buffers and the shape pass in the path pipeline and the surface stage; the skin kernels read the shape offset (bound to a zero buffer when no shape is active, so the fused orders of M6 keep their dispatch counts); `ShapeKeyDeformer` with slots, Inspector and manual rows; bounds padding; tests for the four use cases, a missing shape, allocation; demo `09_ImportedShapes`; budgets | Tests, demo and log entry |

## 5. Order, dependencies and risks

```text
S5  S6  S7          spikes: all Blender-side, run first, together
 |   |   |
M7 --+---+--------  groundwork: surface mode, shared weight, displacement kind, nodes.py
 |   |   |
M8  M10  M12        Blender side of each track
 |   |   |
M9  M11  M13        Unity side, demo and log entry of each track
                    (M9 is M9a, motion, then M9b, looks)
```

- Track 1 comes first: the shared weight of M7 is what makes track 4's
  masks, and the fields of M8 are what the masks read.
- Track 2 depends on the groundwork only through `nodes.py` and can run
  beside the others.
- Track 4's Unity half (M13) needs M7 (surface mode and weights) and, for
  its masked use cases, the fields of M8.

| Risk | Mitigation |
| --- | --- |
| A node group built from Python behaves differently through bake and export than one applied by hand | Spike S5 before any library code; the read-back check already fails an export whose attributes did not arrive |
| Simulation zones cannot be baked headless | Arrival times from shortest paths need no simulation; process-driven arrival times fall back to numpy in the recipe |
| The line primitive loses its attributes or its order | Carrier B (`extras`) is certain; the choice is the point of spike S6 |
| Curve-carried models have no clips | Stated as a limit; the armature carrier remains for models that need them |
| Shape keys and baked modifiers conflict in Blender | Keys are added after the bake; carrier A does not go through the exporter's shape-key path at all |
| More dispatches per model (a vertex deformer, recomputed normals, a shape pass, each channel effect) erode the M6 gains | Budgets as tests for every demo model; the fused orders stay in force when no shape or vertex deformer is enabled |
| Sixteen channel components do not hold every field and every effect | A layout per model (section 2.4); per-pixel looks need only the static fields; UV6 and UV7 remain unused if a model outgrows four slots |
| The Shader Graph writer reaches Shader Graph internals by reflection, and the helpers add to what it touches | The spike tries the new node types first; a generated graph is an ordinary asset once written, and a hand-made graph can read the same channels |
| The trail effect is state that Timeline scrubbing does not rewind | Stated on the component; every other look is a pure function of time and controls |
| The surface mode becomes a fourth exclusive mode, and users want two at once | Out of scope here; regions on paths are [Phase 3](Phase3-PiecesAndHandMadeModels.md), simulation on paths is gap G7 |

Decisions this design assumes, to confirm or change before building:

1. The simulation stays the default for a model without paths; the surface
   mode is chosen in the settings.
2. Node groups are built from Python in recipes, not kept in `.blend` files.
3. Curve-carried models have no clips in this phase.
4. Shapes are stored dense.

## 6. Implementation log

Nothing yet. Entries are added here as spikes and milestones finish, in the
form the [phase 1 log](Done/Phase1-Foundation.md#3-implementation-log) uses.
