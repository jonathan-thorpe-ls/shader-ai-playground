# Model Importer - Phase 3: Pieces and Hand-Made Models

Phase 2 makes attributes move vertices. Phase 3 widens what a model can be
made of and who can make it: many small rigid pieces riding on a body that
bends, and models shaped and marked up by hand instead of built by a recipe.
Two tracks:

| Track | In one line | New in Blender | New in Unity |
| --- | --- | --- | --- |
| 3. Scattered pieces | Instances scattered by Geometry Nodes become regions that ride on a path-skinned body | Scatter with captured pivots, axes and order | Regions on paths (gap G11); authored pivots; a hinge motion |
| 5. Hand markup | Face sets, seams, vertex groups and markers become regions, fields and weights; hand-made `.blend` files join the loop; UV seams and hard edges survive | Markup conversion; a recipe that annotates a `.blend` | Points and render vertices (gap G1); several materials |

**State: planned, not started. Nothing here is built.** Written on
2026-12-08 as a design; kept at the section root as a plan since the
documents were restructured on 2026-12-15. How imported models work today
is in [Design.md](Design.md), and the rules every phase follows are in
[Overview.md](Overview.md#9-how-work-is-done-here). The log of phase 1 is
[Done/Phase1-Foundation.md](Done/Phase1-Foundation.md); milestone names
such as M5 and M6 refer to its entries. Phase 3 builds on the node
library, the fields and the surface mode of
[phase 2](Done/Phase2-AttributesThatMoveAndShade.md) (built 2026-12-16). Track numbers are the ones
the tracks were proposed under. Spikes and milestones continue the numbering
of phase 2.

What is known and what is inferred:

- **Run on this machine** (Blender 5.2.5, 2026-12-08): the scatter nodes
  exist (*Distribute Points on Faces*, *Instance on Points*, *Realize
  Instances*, *Capture Attribute*, *Sample Nearest Surface*, *Sample Index*).
  Sculpt face sets are a face attribute, `.sculpt_face_set`, an integer.
  Seams and sharp edges are edge attributes, `uv_seam` and `sharp_edge`,
  booleans; creases and bevel weights are `crease_edge` and
  `bevel_weight_edge`, floats.
- **Confirmed in phase 1**: the exporter drops edge-domain attributes, so
  edge marks cannot travel as they are. A per-region value travels on the
  faces of its region and the manifest says it is per region (M5). The
  asset already keeps the render-vertex arrays and the weld map beside the
  welded arrays.
- **Read from the code**: a host moves its geometry by paths, by regions or
  by the simulation, never two at once, and a model with both paths and
  regions is hosted on its paths. Region centres are measured at import as
  area-weighted means. `RegionMotionDeformer` has lift, drift, spin, tumble
  and scale.
- **Inferred, and so a spike below**: that values captured on instances
  reach the realised mesh through the bake and the exporter; how the
  interactive MCP bridge behaves on a real file (it has only been
  smoke-tested headless); whether the host can draw render vertices
  gathered from point buffers without a second copy of every stage.

## 1. Track 3: Scattered pieces as regions that ride on paths

### 1.1 The idea

Scales on a tentacle, leaves and polyps on a coral, feathers, bristles,
crystals on a rock. In Blender these are one small mesh instanced hundreds
of times over a surface by a node group. In the framework each is a
**region**: a rigid piece with a pivot and an axis, moved whole, which is
what phase 1 built for the plates of the shell.

Two things are missing. The shell's plates do not ride on anything: paths
and regions exclude each other (gap G11), so pieces cannot sit on a body
that bends. And the shell's pivots are measured (the centre of each plate),
where a scale should turn about the edge it is attached by. A scatter knows
both: where each instance was placed and how it was turned.

### 1.2 What crosses from Blender to Unity

Every row but the first two is a per-region value, carried as M5 carries
`RegionAxis` and `RegionOrder`: on the faces of the region, declared per
region in the manifest.

| Data | In Blender | Attribute | In Unity |
| --- | --- | --- | --- |
| Which piece a triangle belongs to | The instance index, captured before *Realize Instances*, plus one; the body's faces get 0 | `RegionId` (exists) | Region tables, as now |
| Which regions are the body | Declared by the recipe | Manifest: `body_regions` | Those regions are skinned or left at rest, never moved as pieces |
| Pivot | The scatter point: the instance's position | `RegionPivot`, Float3, `position` | The point a piece turns and scales about, in place of the measured centre |
| Axis | The instance's rotation applied to its local up | `RegionAxis` (exists) | Lift and spin, as now |
| Hinge | The instance's rotation applied to a local sideways axis | `RegionHinge`, Float3, `direction` | The axis of the new hinge motion |
| Order | A field of the body sampled at the scatter point: `SurfaceDistance`, `ArrivalTime`, `DistanceFromRoot` | `RegionOrder` (exists) | Bands and fronts over the pieces that follow the body's structure |
| Size and chance | The instance's scale; a random value per instance | `RegionSize`, `RegionSeed`, floats | Motion scaled by size; variation that is authored, not hashed |
| Anchor | The index of the body point nearest the scatter point (*Sample Nearest*) | `RegionAnchor`, an integer as a float (exact below 2^24, like point ids) | The piece takes that body point's path binding |

How the two sides interact, step by step:

1. **Recipe.** The body is built and bound as in phases 1 and 2. The recipe
   then calls `scatter.pieces(body, piece, density, order="SurfaceDistance",
   align="normal")`, which adds a node group: distribute points on the
   body's faces, instance the piece on them aligned to the surface, capture
   the values above on the instances, realise, and join with the body.
2. **Look.** Through MCP the agent views the result coloured by
   `RegionOrder` or by a random colour per region, and checks the density
   and that no piece is buried.
3. **Preflight.** New rules: every piece is its own connected part and
   shares no point with the body or another piece (M5 reported shared
   points; here they are an error); pivots are finite; every anchor is a
   body point; region ids run from 0 without gaps.
4. **Import.** `ImportedRegionSet` gains pivots, hinges, sizes, seeds and a
   kind per region (body or piece). For a path-bound body, each piece gets a
   binding: the four sample indices and weights of its anchor point, and
   its pivot's rest offset in that blended frame. The asset Inspector reads,
   for example, "Regions: 241 (1 body, 240 pieces on paths), pivots and
   hinges authored".
5. **Use.** The model is hosted on its paths with **Use Regions** on, which
   phase 1 ignores for a path-bound model and phase 3 honours. Path
   deformers and clips move the body; region deformers move the pieces
   relative to the body.

### 1.3 What Unity gains

**Regions on paths.** One new step and one changed step in the path
pipeline, when the geometry has pieces:

```text
clip -> pose -> path deformers -> resolve paths
  -> piece frames: one thread per piece, its blended frame at its anchor
  -> region deformers: one thread per piece, as in M5 (lift, spin, hinge, ...)
  -> skin: a body vertex as now;
           a piece vertex = piece frame · (region transform · (rest - pivot)) + skinned pivot
  -> vertex deformers -> normals -> publish -> channels
```

A piece does not bend: all its vertices use the one frame of its anchor. Its
region transform is applied in that frame, so "lift along the axis" means
along the axis as the body has carried it. The skin kernels gain a read of
the point's region and of the region's frame and transform; nothing is
written that was not written before, so the eight-buffer limit is not
approached. The fused orders of M6 keep their counts, plus one dispatch for
piece frames and one per region deformer.

**A body in region mode.** For a model without paths (crystals on a rock)
the region stage of M5 runs as now, with body regions left at rest.

**Authored pivots.** Where `RegionPivot` exists the stage turns and scales a
piece about it instead of the measured centre. The shell is unaffected.

**Hinge.** `RegionMotionDeformer` gains a sixth motion beside lift, drift,
spin, tumble and scale: a rotation about `RegionHinge` through the pivot,
which is how a scale lifts or a petal opens. Slot (proposed):
`procgeo.regionMotion.hinge`. **Size** scales any motion by `RegionSize`,
and variation may read `RegionSeed` in place of its hash.

Everything else carries over: the shapes (uniform, band, front), the
activity channel effect, the limits that pad the bounds.

### 1.4 Use cases, for tests and the demo

| # | Use case | Model | Shows | Checked by |
| --- | --- | --- | --- | --- |
| 1 | **Scales.** A band travels from root to tip of a tentacle that is curling in a clip; the scales it passes lift on their hinges and settle | The animated tentacle with about 150 scales | Regions on paths; hinge; order sampled from the body | Every piece is rigid (distances between its points equal rest within 1e-4) at every clip pose; each pivot stays at its rest distance from its anchor point |
| 2 | **Anemone.** Polyps on the coral sway with their branches; a front from a touched branch makes them shrink into the surface, and they return | The coral with polyps on the outer branches | Scale about an authored pivot; a front over a body field | A polyp scaled to its minimum lies within a small radius of its pivot; the body is unmoved by region deformers |
| 3 | **Pinecone.** A front opens the scales from the base upwards | A static body with overlapping scales | Regions on a body without paths; hinge with size | Opening angle against the hinge slot; body at rest |
| 4 | **Crystals.** Crystals grow out of a rock in the order frost would reach them | A rock with crystals of varying size; order from a multi-source `ArrivalTime` | Lift and scale by a front; authored size and seed | Pieces ahead of the front have zero scale; counts match the scatter |

Fixture: `FixtureScales.rglb`, the fixture tentacle with twelve plates in
three rings, placed by a deterministic rule, not a random scatter, so every
pivot, hinge and anchor has a value the tests can compute.

Demo: `10_ImportedScales`: use cases 1, 2 and 4, with a control graph
driving the bands and fronts.

### 1.5 Implementation plan

| Step | Work | Done when |
| --- | --- | --- |
| **S8** spike | A scatter node group built from Python on the tentacle: capture index, position, rotation, a sampled body field and the nearest body point on the instances; realise, join, bake, export, read back. Check each value per face against the instances Blender reports | The table of section 1.2 is confirmed row by row, or a row is replaced by a value computed in Python after realising |
| **M14** scatter in Blender | `sonosthesia_rgeo/scatter.py`; new ids in `schema.json`; `body_regions` in the manifest; preflight rules; recipes for scales, polyps, pinecone and crystals; `FixtureScales`; Blender tests | Headless tests pass; files verify |
| **M15** pieces at import | `ImportedRegionSet`: pivots, hinges, sizes, seeds, kinds, anchors and piece bindings; import errors (a piece sharing a point, an anchor that is not a body point); Inspector line; importer version bump; importer tests | The fixture imports with the tables the tests compute |
| **M16** regions on paths | The piece-frame kernel and the skin kernels' piece branch; body regions in the region stage; authored pivots; hinge, size and seed in `RegionMotionDeformer`, with its slot and manual row; host: **Use Regions** on a path-bound model; tests for the four use cases, rest pose, allocation and budgets; demo `10_ImportedScales` | Tests, demo and log entry |

## 2. Track 5: Hand markup as structure

### 2.1 The idea

So far a recipe computes every piece of structure. A person shaping a model
by hand already has tools that say the same things, and uses them for other
reasons: face sets to organise a sculpt, seams to unwrap it, sharp edges and
creases to shade it, vertex groups to rig it, empties to mark places. Track
5 reads those marks as structure, brings hand-made `.blend` files into the
build, and removes the one thing that makes hand-made models look wrong
after import: the weld, which smooths every hard edge and discards every UV
seam (gap G1).

It has three parts that can be built and used separately: markup
conversion, the hand-made file workflow, and points and render vertices.

### 2.2 Markup: what crosses from Blender to Unity

| Mark in Blender | Stored as | Converted by the package into | In Unity |
| --- | --- | --- | --- |
| Sculpt face sets | `.sculpt_face_set`, face integer | `RegionId`, renumbered from 0; optionally cut along the borders so each region owns its points, as the shell recipe does | Regions (M5), or pieces (track 3) when they are separate parts |
| Material slots | Face material index | `RegionId`, as an alternative to face sets; later, submeshes (section 2.4) | Regions; materials |
| Seams | `uv_seam`, edge boolean | Region borders (flood fill of faces that does not cross a seam); `DistanceToSeam`, the distance along the surface to the nearest seam | Regions; bands that hug panel lines |
| Sharp edges | `sharp_edge`, edge boolean | `DistanceToSharp`; and, after G1, hard shading | Effects on ridges; correct normals |
| Creases, bevel weights | `crease_edge`, `bevel_weight_edge`, edge floats | A point attribute: the largest value on the edges at each point | Weights |
| Vertex groups named `rgeo.<Id>` | Vertex group weights | The attribute `<Id>`, declared from `schema.json` (`rgeo.Stiffness`, `rgeo.Mass`, `rgeo.DeformationWeight`), or as a free 0 to 1 mask for an unknown id | Simulation parameters; weights for phase 2's deformers |
| Colour attributes | Point or corner colours | `Tint`, or a named `data` vector | Static channels |
| Empties named `rgeo.source.<Name>` | Objects | A source set: the model's points inside the empty's radius | Sources for `SurfaceDistance` and `ArrivalTime` (phase 2), computed by the same node groups |

Edge marks are the reason for the conversion step: the exporter drops the
edge domain, so each mark becomes something on points or faces before
export. Distances are measured with phase 2's surface-distance node group,
taking the points of the marked edges as sources.

A new module, `sonosthesia_rgeo/markup.py`, holds one function per row and
one that applies every convention it finds and reports what it did:
"3 face sets -> 3 regions, cut along 212 border edges; 2 vertex groups ->
Stiffness, Mass; 1 source: Impact (14 points); 96 seam edges ->
DistanceToSeam".

### 2.3 Hand-made files in the loop

| Step | What happens |
| --- | --- |
| Source | The `.blend` lives in `Blender/models/`, committed (Git LFS needs a `*.blend` rule, as `.rglb` has) |
| Recipe | `recipes/<name>.py` names the file and the object. It opens the file, works on a copy of the object, and never saves the source |
| Repair | Steps a recipe opts into by name, applied to the copy: triangulate, apply scale and rotation, merge by distance, delete loose points and edges. Nothing is repaired silently |
| Markup | `markup.apply` converts what it finds |
| Preflight | The framework's rules as now. A failure names its elements, and `validate.select_issue` selects them |
| Export, import | Unchanged |
| The person's side | In an interactive session the agent, through MCP, opens the file, runs the recipe's steps, shows a screenshot with the failing elements selected, and the person fixes them in the viewport. This is the first use of the windowed MCP bridge, which phase 1 installed and only smoke-tested headless |

What a hand-made model can do once imported, without G1: everything phase 1
and 2 offer, welded. The import report counts the hard edges that became
smooth and the UV seams that were lost. For sculpted, organic models that is
often acceptable. For anything with panels, bevels or a texture it is not,
which is what section 2.4 is for.

Non-manifold meshes stay rejected (an edge with three faces has no place in
the framework's topology). The preflight finds them and the person fixes
them; a permissive import mode is not planned unless real models make the
case.

### 2.4 Points and render vertices (gap G1)

Today one vertex is a simulation node, a deformation element and a drawn
vertex at once, so the importer welds every model to its points. The file
and the asset already hold both views: the points, the render vertices and
the map from each render vertex to its point.

The change is to draw render vertices while everything else keeps working on
points:

| | Points | Render vertices |
| --- | --- | --- |
| Count | One per Blender vertex | One per distinct combination of point, normal, UV and face value |
| Topology, simulation, fields, paths, regions, vertex deformers, shapes | Yes, unchanged | No |
| Final positions | Computed | Gathered: the position of the vertex's point |
| Normals | | Recomputed over the faces that use that render vertex, so faces on either side of a hard edge no longer average; or the authored normal turned with the skin |
| Tangents, UV0, static channels | | Their own, from the file |
| Dynamic channels | Computed | Gathered |
| Index buffer | Triangles of points, for topology | Triangles of render vertices, for drawing |

So the publish step of every stage becomes a gather through the weld map,
the mesh is built with the render-vertex count, and the normal pass runs
per render vertex. A model with no splits has identical counts and must
behave exactly as it does today, which is the regression test. Material
slots become submeshes of the one mesh, with one material each on the host.

This is the largest change to ProcGeo in phases 2 and 3: it touches the
resource layout, the publish kernels of the path, surface, region and
simulation stages, the channel streams, the debug overlays (which index
buffers by vertex id) and the host's mesh. It is last for that reason, and
it is split so that each step leaves everything working:

1. the resource, the layout and the publish gather for the path and surface
   stages, with recomputed normals;
2. regions, simulation, channels and debug overlays;
3. submeshes and materials, and skinned normals per render vertex.

### 2.5 Use cases, for tests and the demos

| # | Use case | Model | Shows | Needs G1 | Checked by |
| --- | --- | --- | --- | --- | --- |
| 1 | **Plated sculpt.** Face sets painted on a sculpted head become plates that lift in a wave; a glow runs along the seams | A hand-sculpted `.blend` | Face sets to regions with cut borders; `DistanceToSeam`; the hand-made file workflow | No | Region count equals the face-set count; no shared points after the cut; seam distance is zero on seam points |
| 2 | **Soft spots.** A sculpt with `rgeo.Stiffness` and `rgeo.Mass` painted on it, poked in simulation mode | The same or a second sculpt | Vertex groups as simulation parameters | No | Attribute values against the group weights; soft areas displace more under the same impulse |
| 3 | **Marked source.** An empty `rgeo.source.Impact` placed by hand; frost spreads from it | Any of the above | Markers as sources for phase 2's fields | No | The source set against the points inside the empty's radius |
| 4 | **Panelled prop.** A hard-surface shell with bevelled panels and a texture: panels lift on a front, panel lines glow, and the bevels and the texture stay intact while it moves | A hand-modelled prop with seams, sharp edges and UVs | G1; regions from seams; submeshes | Yes | A cube first: 8 points and 24 render vertices; after any deformation the three copies of a point coincide and each face is still flat-shaded; UVs equal the file's |

Fixtures are built by script, with marks set from Python, so the tests run
headless: `FixtureMarkup` (a subdivided cube with three face sets, a seam
loop, two vertex groups and an empty) and `FixtureHardCube` (the cube of use
case 4, with sharp edges and a UV seam). One small `.blend`, written once by
a script and committed, exercises the open-a-file path.

Demos: `11_ImportedSculpt` (use cases 1 to 3) and `12_ImportedPanels` (use
case 4). Both need a model made by a person. Until one is supplied, each
uses a stand-in built through MCP and saved as a `.blend`.

### 2.6 Implementation plan

| Step | Work | Done when |
| --- | --- | --- |
| **S9** spike | An interactive MCP session on a saved `.blend`: open it, summarise it, take a viewport screenshot, run a preflight that fails, select the failing elements, screenshot again | The loop of section 2.3 has been walked once; what the bridge cannot do is written down |
| **M17** markup | `markup.py`, one function per row of section 2.2 and `apply`; `regions.from_face_sets`, `regions.from_seams` and `regions.split_borders`; new ids in `schema.json`; `FixtureMarkup`; Blender tests for each conversion; importer tests on the fixture | Headless tests pass; the fixture imports with the regions and attributes expected |
| **M18** hand-made files | `Blender/models/`, the LFS rule, the source-file recipe form, opt-in repairs, the committed test `.blend`; `Blender/README.md` on preparing a model by hand; demo `11_ImportedSculpt` | Tests, demo and log entry |
| **S10** spike | On `FixtureHardCube`: a host that draws 24 render vertices gathered from 8 deformed points, with normals recomputed per render vertex | The gather works with one extra buffer and no second copy of a stage, or the design of section 2.4 changes |
| **M19** split, first step | Resource and layout with two counts; the importer's split mode beside the welded one; publish gather and per-render-vertex normals in the path and surface stages; the no-split regression | Hard cube and UV-seam tests pass on path and surface hosts; every existing test passes with welded models |
| **M20** split, second step | Regions, simulation, channel streams and debug overlays | The same tests on region and simulation hosts; channel tests on a split model |
| **M21** split, third step | Material slots as submeshes; skinned normals per render vertex; budgets for split models; demo `12_ImportedPanels` | Tests, demo and log entry |

## 3. Order, dependencies and risks

```text
Phase 2: M7 (nodes.py, surface mode), M8 (fields)
            |
   S8 -- M14 -- M15 -- M16        track 3: pieces on paths
   S9 -- M17 -- M18               track 5: markup, hand-made files
          S10 -- M19 -- M20 -- M21   track 5: points and render vertices
```

- Track 3 needs phase 2's node library, and its fields for `RegionOrder`.
  It does not need the surface mode or shapes.
- Markup (M17) needs the surface-distance node group for edge distances and
  markers. The hand-made workflow (M18) needs nothing else.
- Points and render vertices can start any time after phase 2's surface
  stage exists, since that stage is one of the things it changes. It is
  independent of track 3, but the piece branch of the skin kernels (M16)
  and the publish gather (M19) touch the same kernels: build one, then the
  other.

| Risk | Mitigation |
| --- | --- |
| Captured instance values do not survive realise, bake or export | Spike S8; every value in section 1.2 can also be computed in Python from the realised mesh, at the cost of speed |
| Hundreds of pieces crowd one anchor, or anchors land on a junction where the body's binding is poor | Anchors are body points, which already have a binding that works; the preflight reports pieces whose anchor lost weight at import |
| A piece on a strongly bending body visibly detaches at its far end | Pieces are rigid by design; keep them small relative to the bend, and say so in the Blender README |
| The interactive bridge is less capable than assumed | Spike S9 comes before any workflow code; everything in the workflow also runs headless |
| Hand-made models fail the manifold rules in ways a person will not fix | Preflight with selectable failures; revisit a permissive mode only with real cases |
| Points and render vertices ripples through every stage | Three steps, each ending with the full regression; welded import stays the default, and a model without splits must behave as it does today |
| Demos 11 and 12 need models nobody has made yet | Stand-ins built through MCP; the workflow is tested on scripted fixtures regardless |

Decisions this design assumes, to confirm or change before building:

1. A piece is rigid and takes one frame from one anchor point.
2. Pieces sharing a point with the body or each other are an import error,
   not a report line.
3. Markup conventions are name prefixes (`rgeo.`), not custom properties.
4. `.blend` sources are committed, in Git LFS.
5. Welded import stays the default after G1; split mode is chosen per
   model in the import settings.

## 4. Implementation log

Nothing yet. Entries are added here as spikes and milestones finish, in the
form the [phase 1 log](Done/Phase1-Foundation.md#3-implementation-log) uses.
