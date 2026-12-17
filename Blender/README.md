# Blender tooling

Blender-side tooling for the model importer. What the section is for is
in [Docs/ModelImporter/Overview.md](../Docs/ModelImporter/Overview.md); the
file format, the import and the reasons for the decisions are in
[Design.md](../Docs/ModelImporter/Design.md); the demo scenes that use the
models are in [Demos.md](../Docs/ModelImporter/Demos.md); what is planned
is in [Backlog.md](../Docs/ModelImporter/Backlog.md) and the two phase
plans beside it. The log of phase 1, which built everything here, is
[Done/Phase1-Foundation.md](../Docs/ModelImporter/Done/Phase1-Foundation.md).

## Layout

| Path | Contents |
| --- | --- |
| `sonosthesia_rgeo/` | The Python package (bpy, bmesh and numpy only): attribute IO, measures, preflight, export, bone chains (`paths.py`), curve paths (`curves.py`), fields (`nodes.py`), shape keys (`shapekeys.py`), clips (`clips.py`), regions (`regions.py`) and tube building (`shapes.py`) |
| `sonosthesia_rgeo/schema.json` | Attribute ids shared with the Unity importer; a Unity test checks them |
| `recipes/` | One module per model. A recipe builds, annotates and exports its model from an empty scene |
| `build.py` | Builds every model file from its recipe |
| `tests/run_tests.py` | Headless tests of the package |
| `spikes/` | Investigations kept for reference; `s1_export_roundtrip.py` records what the stock glTF exporter writes |
| `build/` | Scratch output, ignored by git |

## Building models and running tests

Both run in a headless Blender. In Git Bash, with `BLENDER_PATH` set as
below:

```bash
# from the repository root
"$BLENDER_PATH" --background --factory-startup --python-exit-code 1 --python Blender/build.py
"$BLENDER_PATH" --background --factory-startup --python-exit-code 1 --python Blender/build.py -- --only coral fixture_coral
"$BLENDER_PATH" --background --factory-startup --python-exit-code 1 --python Blender/tests/run_tests.py
```

`build.py` writes `.rglb` files (standard GLB under a private extension)
into the Unity project: demo models to `Unity/Assets/Models`,
test fixtures into the importer package. Unity reimports them, and hosts in
open scenes that use a rebuilt model regenerate.

Model files are build products. Change the recipe and rebuild; do not edit
a `.rglb`.

### Writing a recipe

A recipe module has `build(path, **parameters)`. It starts from an empty
scene, builds a triangulated mesh, writes attributes with
`attributes.write(mesh, schema.blender_name("Stiffness"), values)`, and
ends with `export.export_model(obj, path, specs)`, where `specs` lists the
model's attributes as `schema.spec("Stiffness")` entries. Register it in
`build.py`.

`export_model` bakes modifiers, stamps point ids, runs the preflight
(`validate.preflight`), writes the schema and manifest into the mesh, calls
the stock exporter with the profile's options, and reads the file back to
check that the welded mesh can be recovered. A failed preflight raises
`PreflightError`; its report lists each problem with element indices, and
`validate.select_issue(obj, issue)` selects them in Edit Mode.

Rules the preflight enforces: triangles only; every edge on one or two
faces; consistent face orientation; no loose points or edges; no zero-area
or duplicate faces; applied transforms; declared attributes present, finite
and inside their range. Vector attributes must declare a kind
(`direction`, `position` or `data`), because the exporter does not convert
custom vectors to glTF axes and the importer has to know whether to.

### Models that deform along paths

A model with an armature imports with paths: Unity turns each chain of bones
into one path and each point's bone weights into a binding to path samples,
so the path deformers (bend, wave, twist and the rest) drive it. A recipe
describes the skeleton as `paths.Chain` objects, not as bones:

```python
chains = [
    paths.Chain("trunk", trunk_points, response=trunk_response),
    paths.Chain("branch", branch_points, parent="trunk", parent_point=2),
]
rig = paths.build_armature("CoralRig", chains)
weights = paths.proximity_weights(points, chains, blend=0.18)
paths.bind(obj, rig, chains, weights)
```

- **A chain is a polyline.** Each segment becomes one bone, named
  `<chain>.000`, `<chain>.001` and so on, and each point becomes one path
  sample in Unity. A child chain starts on a point of its parent
  (`parent_point`, counted from 1, the last point by default) or away from
  it, in which case Unity adds a sample that bridges the gap.
- **Response** says how far each point of a chain follows deformers: one
  value for the chain or one per point, from 0 (held) to 1. A child chain
  already follows its parent, so its response is the motion it adds. Start
  it at zero where the chain leaves its parent, or the junction kinks.
- **Weights.** `proximity_weights` weights each point to the nearest bones,
  blended over `blend` (a distance) and limited to four bones. Any weights
  of shape `(points, bones)` in `paths.bone_names(chains)` order will do.
- **Surface.** `shapes.add_tube` builds a ring-and-cap tube along a chain.
  For a branching model, build one closed tube per chain, let them overlap
  and fuse them with a voxel Remesh modifier, as `recipes/coral.py` does:
  that gives a closed surface with clean junctions. The Skin modifier
  pinches where several branches meet.

The preflight adds rules for a rigged model: the armature has no transform
of its own; the mesh has one Armature modifier; every deforming bone is at
least 0.1 mm long and has a deforming parent or none; a chain does not fork
(two children of one bone cannot carry on the same chain name); responses
lie in 0 to 1; every point is weighted to a bone. More than four bones on a
point is a warning: the exporter keeps the four strongest.

In the file, the manifest gains `joints`, each joint node carries
`rgeo_length`, `rgeo_chain`, `rgeo_response` and, on the first bone of a
chain, `rgeo_head_response`, and the primitive carries `JOINTS_0` and
`WEIGHTS_0`.

### Models with clips

An armature's actions travel with the model and play in Unity as clips: the
animated shape takes the place of the rest shape, and path deformers add to
it. A recipe makes a clip from a function of time:

```python
def pose(t):  # t runs from 0 to 1 over the clip
    return {name: clips.about((1, 0, 0), 0.3 * math.sin(2 * math.pi * t))
            for name in paths.bone_names(chains)}

clips.add_clip(rig, "Nod", seconds=2.0, pose=pose)
```

- **`pose(t)`** returns a quaternion `(w, x, y, z)` per bone: its rotation
  from rest, in the bone's own axes. Y runs along the bone, so a turn about
  Y twists the model about its path and a turn about X or Z bends it.
  `clips.about(axis, angle)` and `clips.multiply(a, b)` build them. Bones
  left out stay at rest.
- **Looping.** A clip loops in Unity when its last frame is its first, so
  make `pose(0)` equal `pose(1)`.
- **One key per frame** at 30 frames a second (`clips.FPS`). Only rotations
  are keyed. The importer also reads translation keys, should a
  hand-animated action have them, and ignores scale with a warning.
- **Several clips.** Each `add_clip` stashes its action on a muted NLA
  track of its own; the exporter writes every one as a glTF animation named
  after the action. An action left active on the armature that `add_clip`
  did not make fails the export: the file would hold an animation the
  manifest does not name.

In the file, the manifest gains `clips` (the names) and `clip_probes`: for
each clip, where Blender put every deforming bone at one frame. Unity
bakes clips with its own arithmetic and refuses a file whose bake does not
reproduce that pose, so a disagreement about axes fails the import rather
than showing up as a wrong animation.

### Models that move as pieces

A region is a set of faces with one id (the `RegionId` face attribute).
Unity can move each region as a rigid piece about its own centre: plates
of a shell that lift, turn and fly apart. `regions.py` has what a recipe
needs:

```python
labels = regions.cells(surface, 40, seed=5)     # divide a surface into 40 patches of faces
...                                             # cut it along regions.border_edges, give it thickness
regions.from_islands(mesh)                      # every separate part becomes a region
centres = regions.centres(mesh)
regions.write(mesh, "RegionAxis", centres / np.linalg.norm(centres, axis=1, keepdims=True))
regions.write(mesh, "RegionOrder", order)       # one value per region
```

- **Separate parts.** Regions that are to move apart must not share
  points. A point used by faces of two regions can only go with one of
  them, and the faces across the border stretch. Unity reports how many
  such points a model has. `recipes/shell.py` gives each plate its own
  points and an inner side, so every plate is a closed part.
- **The `Region` domain.** An attribute declared in it has one value per
  region. Blender and glTF have no such domain, so `regions.write` stores
  the value on every face of the region, and the preflight checks that it
  stayed constant (`region_attribute_varies`), that the model has region
  ids (`region_attribute_without_regions`) and that every id from 0 up is
  used (`region_unused`). Unity collapses it back to one value per region.
- **`RegionAxis`** (a direction) is the way a region lifts and the axis it
  spins about. The mean normal of a closed piece is zero, so Unity cannot
  measure it. Without the attribute Unity points each region away from the
  middle of the model.
- **`RegionOrder`** (0 to 1) is what a band or a front travels over in
  Unity, so that plates go in turn. The shell measures it as the angle
  from an impact point. Any per-region scalar will do, under any id.

### Models with fields

A field is a value on every point that says where the point is in the
model's structure: how far along the surface from somewhere, when a
spreading process reaches it, which way is "along", how thick the model is
there. `sonosthesia_rgeo/nodes.py` computes them with Geometry Nodes groups
built from code, one modifier per field, which the export bakes:

```python
nodes.surface_distance(obj, sources=start)                  # metres along the surface
nodes.arrival_time(obj, sources={start: 0.0, other: 0.4})   # 0 to 1, several sources
nodes.flow_direction(obj, distance="SurfaceDistance")       # unit, along the surface
nodes.thickness(obj)                                        # metres, through the model
nodes.sharpness(obj)                                        # radians, mean edge angle
nodes.guide_distance(obj, guide)                            # metres to another object
nodes.blur(obj, "_mask", "SoftMask", iterations=8)          # a soft mask from a hard one
specs = [nodes.measured_spec(obj, "SurfaceDistance"), ...]  # the range as measured
```

- **Sources** are `"lowest"`, `"highest"`, a vertex group or point
  attribute name, or a list of point indices.
- **Ranges.** `measured_spec` reads the evaluated values and declares their
  range, so a band in Unity maps the real values to 0 to 1.
- **Look before exporting.** Through MCP, colour the viewport by the
  attribute: a field that runs the wrong way or leaks through a thin wall
  shows at once.
- `recipes/horseshoe.py` is the worked example; `tests/run_tests.py`
  (`FieldTests`) compares each group with closed-form values on it.

### Models swept along curves

A model can carry its paths as curves instead of bones (file profile 2).
The curves are resampled into `paths.Chain` objects, the surface is swept
along them with *Curve to Mesh*, and the export writes the paths into a
second mesh of lines that Unity reads as its path set. No armature, no
weights to paint: each point is bound to the place on its path where the
sweep made it.

```python
chains = curves.from_object(curve_obj, samples=48, name="band",         # a curve object, resampled evenly
                            response=lambda index, count: ...)          # 0 to 1 per sample, or a number
chains = curves.from_evaluated(holder, name="strand")                   # the curves a node group produces
chain.radius = ...                                                      # optional, per sample
obj = curves.sweep(chains, "Ribbon", profile=12, flatness=0.08)        # the surface (a tube, or a flat band)
ids, parameters = curves.bake(obj)                                      # apply; smooth; UV map; the binding
distance = curves.along(chains, ids, parameters)                        # or distance_from_root, for a hierarchy
export.export_model(obj, path, specs, curve_paths=chains)
```

- **Closed curves** (a cyclic spline) become closed paths: a ring with
  no ends, which Unity never makes inextensible. A closed path cannot
  hang from another one.
- **Hierarchies.** Set `chain.parent` (the parent's name) and `chain.parent_point`; the child
  must start exactly on that sample of its parent (within 0.1 mm). Unity
  packs paths by depth itself, so any parent-first order will do.
- **Tilt** on the curve is kept in the rest shape. Unity builds its own
  frames along the path, so the tilt is not a separate value there.
- **Bindings by parameter.** `_PATH_PARAMETER` runs by sample index (`k /
  (n - 1)` open, `k / n` closed), not by length. Uneven samples are fine.
- **A model has an armature or curve paths, never both.** The preflight
  says so (`carrier_and_armature`), and refuses a point bound to no path.
- **Files without curves stay profile 1**, so nothing else changes.
- `recipes/ribbon.py` (a drawn curve with tilt), `ring.py` (a closed
  knot) and `kelp.py` (200 strands grown by a node group) are the worked
  examples; `tests/run_tests.py` (`CurveTests`) checks the carrier and the
  binding.

### Models with shape keys

A shape key is a second position for every point, sculpted or computed;
Unity blends it by a control signal. Add keys **last**, after node
modifiers and the armature: `export_model` reads them before it bakes the
modifiers (baking drops keys), writes each as a point attribute
`_sk_<name>` (key minus its reference key), records its largest delta
and moving points in the manifest, and removes the keys.

```python
shapekeys.add(obj, "Bulge", lambda points: ...)   # (n, 3) deltas from the basis, or an array
export.export_model(obj, path, specs)             # the keys travel without a spec of their own
```

- A modifier still on the mesh must keep every point where it is (one that
  only stores attributes is fine); otherwise the export stops and says so.
- Key names become attribute names: two keys that differ only in case or
  punctuation are refused.
- Sculpted keys work the same way; nothing in the file says how a key was
  made.
- `recipes/tentacle.py` with `shapes=True` is the worked example
  (`fixture_shapes`); `tests/run_tests.py` (`ShapeKeyTests`) checks it.

### The recipes

| Recipe | Builds | Targets in `build.py` |
| --- | --- | --- |
| `blob.py` | A welded blob for the neighbour simulation; `fields=True` (the `blob` target) adds `ArrivalTime` from its top and one side; `shapes=True` (the `blob` target) four shape keys on top, Spikes, Swell, Pinch and Lobes | `blob`, `fixture_blob` |
| `tentacle.py` | A tapered tube on one chain. `straight=True` builds the open tube the Unity parity test compares with a procedural one; `animated=True` adds two looping clips, Curl and Swirl; `shapes=True` two shape keys, Bulge and Lean; `fields=True` (the `tentacle_animated` target) `FlowDirection` along `DistanceFromRoot`; `swallow=True` (the same target) the shape key Bulge, every ring but the root's and the last two's widened by 0.6 of its radius | `tentacle`, `fixture_tentacle`, `fixture_tube`, `tentacle_animated`, `fixture_animated`, `fixture_shapes` |
| `coral.py` | A trunk with branches and twigs, fused into one closed surface; `fields=True` (the `coral` target) adds `SurfaceDistance` from the root and `ArrivalTime` from three places; `bloom=True` (the `coral` target) the shape key Open, the twigs' tips swollen along the normal | `coral`, `fixture_coral` |
| `shell.py` | A sphere cut into plates with thickness, each a closed part and a region of its own, with `RegionAxis`, `RegionOrder` and a per-point `Outside` | `shell`, `fixture_shell` |
| `horseshoe.py` | A tube bent into an arch, with fields from `nodes.py`: `SurfaceDistance`, `ArrivalTime`, `FlowDirection`, `Thickness`; `straight=True` (the `horseshoe` target) adds `GuideDistance` to a speck at the first foot, the straight-line distance (`add_straight_distance`) | `horseshoe`, `fixture_fields` |
| `finned.py` | A rounded body with three thin fins, with `Thickness` and `Sharpness` | `finned` |
| `ring.py` | A (2, 3) torus knot swept along one closed curve path; `knot=False` gives a plain ring | `ring`, `fixture_ring` |
| `ribbon.py` | A thin band swept along a Bezier curve drawn with tilt | `ribbon` |
| `kelp.py` | 200 strands grown by a Geometry Nodes group, swept into tapered tubes | `kelp` |
| `curve_fixtures.py` | `tube`: the parity tube as a curve; `branch`: a trunk with two attached branches | `fixture_curve_tube`, `fixture_curve_branch` |

## What is installed (2026-12-08)

| Item | Version | Where |
| --- | --- | --- |
| Blender | 5.2.5 LTS (bundled glTF exporter 5.2.42) | `%LOCALAPPDATA%\Programs\Blender\blender-5.2.5-windows-x64` |
| MCP add-on (`mcp`, Blender Lab) | 1.0.3 | Blender user extensions, enabled |
| MCP server (`blender-mcp`) | 1.0.3 | Not installed globally: `uvx` runs it from the official repository's `v1.0.3` tag, as configured in `.mcp.json` at the repository root |

Blender was unpacked from the official zip
(`download.blender.org/release/Blender5.2/`) after checking its SHA-256.
There is no installer entry, so removing it means deleting the folder.

Also set: the user environment variable `BLENDER_PATH`, pointing at
`blender.exe`. The MCP server's background tools (`*_for_cli`) use it to
start a headless Blender.

## Using it

Interactive session, for the tools that act on a running Blender:

1. Start Blender from the Start Menu shortcut **Blender 5.2 LTS (MCP)**. It
   passes `--online-mode`, which the add-on requires before it opens its
   local socket. The add-on starts its bridge automatically on
   `localhost:9876`.
2. Start, or restart, Claude Code in this repository and approve the
   `blender` server from `.mcp.json`.

If the bridge reports that online access must be enabled, the shortcut's
flag did not reach Blender: turn on *Preferences > System > Network > Allow
Online Access* instead.

Headless bridge, no window:

```bash
"$BLENDER_PATH" --background --online-mode --command blender_mcp
```

Add `--port N` to use another port, and set `BLENDER_MCP_PORT=N` for the
server.

## Reinstalling the add-on

```bash
git clone --branch v1.0.3 https://projects.blender.org/lab/blender_mcp.git
"$BLENDER_PATH" --command extension build --source-dir blender_mcp/addon/blender_mcp_addon --output-dir .
"$BLENDER_PATH" --command extension install-file -r user_default --enable mcp-1.0.3.zip
```

## Caution

The MCP server runs model-written Python inside Blender with your user
privileges. The add-on's own guard is described by its authors as a weak
sandbox. Keep logic in reviewed files under this folder and keep MCP calls
short.
