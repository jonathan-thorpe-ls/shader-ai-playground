# Model Importer - Design

How a model authored in Blender becomes geometry that the
[Reactive Geometry](../ReactiveGeometry/Overview.md) pipeline deforms,
animates, breaks apart and shades on the GPU, as the code is now: after
phase 1 (2026-12-08) and the move into the one Unity project
(2026-12-15). It describes the file format, the Blender tooling, the
import, how an imported model is hosted, what was measured, and why
each part is built the way it is (§17).

For the purpose and direction of the section, see the
[Overview](Overview.md); for the scenes, [Demos](Demos.md); for what is
planned, the [Backlog](Backlog.md) and the two phase plans at the root
of this folder. The plan and log of phase 1 are in [Done](Done/): they
are the source of the measurements and decisions cited here. Where a
document in `Done/` and this one disagree, this one describes the code.

The section owns:

| What | Where |
| --- | --- |
| The Unity importer | `Unity/Packages/com.sonosthesia.modelimporter` |
| The Blender package, recipes, build script and tests | `Blender/` |
| Demo models (build products) | `Unity/Assets/Models` |
| Demo scenes and their assets | `Unity/Assets/Scenes/ModelImporter` |
| Demo builders | `Unity/Assets/Editor/ModelImporter*DemoBuilder.cs`, `ShaderGraphWriter.cs` |

Channels, regions, the pose layer and the path pipeline are **framework
features**: their code is in `com.sonosthesia.procgeo` and its
architecture is in [Reactive Geometry Design](../ReactiveGeometry/Design.md).
This document describes them as far as an imported model meets them:
what the file must carry, what the import produces, and what the author
of a model has to know.

Paths in this document are relative to the repository root unless they
start with a package folder name. Diagrams use
[Mermaid](https://mermaid.js.org/).

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [The whole route](#2-the-whole-route)
3. [Packages, assemblies and folders](#3-packages-assemblies-and-folders)
4. [What a model carries](#4-what-a-model-carries)
5. [The file format](#5-the-file-format)
6. [The Blender side](#6-the-blender-side)
7. [Import in Unity](#7-import-in-unity)
8. [Hosting an imported model](#8-hosting-an-imported-model)
9. [Paths from bones](#9-paths-from-bones)
10. [Clips as a pose](#10-clips-as-a-pose)
11. [Regions](#11-regions)
12. [Channels](#12-channels)
13. [Performance](#13-performance)
14. [Control slots](#14-control-slots)
15. [Testing](#15-testing)
16. [Extension guide](#16-extension-guide)
17. [Decisions and their reasons](#17-decisions-and-their-reasons)
18. [Known limitations](#18-known-limitations)
19. [Sources](#19-sources)

---

## 1. Purpose and principles

A procedural generator knows its own structure: a tree knows which
vertex is on which branch and how far it is from the root. A mesh made
in a modelling tool knows none of that, and an ordinary import throws
away the little it does know. This section makes Blender a **source of
structure**, not only of shape: the model arrives with the measures,
weights, paths, pieces and animation that the framework's deformers,
fields and materials read.

Principles, each with its reason in §17:

1. **An imported model is a generator.** It supplies what a procedural
   generator supplies, through the same contract, so every stage of the
   framework applies to it unchanged.
2. **One file per model, and it is a standard GLB.** Nothing travels
   beside it.
3. **The file is a build product.** A recipe in version-controlled
   Python builds it; nobody edits it.
4. **Both ends check the same facts.** The export reads its own file
   back; the import checks the file against a manifest the export
   wrote. A disagreement stops the import with a reason.
5. **Meaning travels with the data.** An attribute arrives with its id,
   domain, format, unit and range, and a vector with the kind of thing
   it is.
6. **Nothing is guessed.** An untagged vector, an undescribed
   attribute, a pose the importer cannot reproduce: each is an error.
7. **Import is Editor work.** A player build holds the baked asset and
   a thin adapter.
8. **Problems are reported, not thrown.** A rejected file still makes an
   asset that says what is wrong; a component naming a missing clip or
   attribute does nothing and says why.
9. **Cost is measured and budgets are tests.**

## 2. The whole route

```mermaid
flowchart LR
    subgraph BL[Blender 5.2 LTS, headless or through MCP]
        REC[Recipe<br/>recipes/*.py] --> PKG[sonosthesia_rgeo<br/>attributes, paths, clips, regions]
        PKG --> PRE[Preflight<br/>validate.py]
        PRE --> EXP[Stock glTF exporter<br/>with the profile's options]
        EXP --> RB[Read-back check]
    end
    RB --> FILE[(model.rglb<br/>GLB + schema + manifest)]
    subgraph UN[Unity Editor]
        FILE --> RD[ModelReader<br/>Format assembly]
        RD --> DOC[ModelDocument<br/>plain arrays]
        DOC --> BK[ModelBaker, PathBaker, ClipBaker]
        BK --> AS[(ReactiveModelAsset)]
    end
    AS --> SET[ImportedModelGeneratorSettings]
    SET --> HOST[ProceduralMeshRenderer<br/>com.sonosthesia.procgeo]
    HOST --> GPU[(GPU buffers:<br/>mesh, topology, attributes,<br/>paths, clips, regions, channels)]
```

The authoring loop, as an agent or a person runs it:

```mermaid
sequenceDiagram
    participant A as Agent or author
    participant B as Blender
    participant P as sonosthesia_rgeo
    participant U as Unity Editor
    participant H as Hosts in open scenes

    A->>B: run a recipe step (MCP call or headless build.py)
    B->>P: build mesh, write attributes, rig, clips, regions
    A->>B: screenshot, object summary (MCP only)
    A->>P: export_model(obj, path, specs)
    P->>P: bake modifiers, stamp point ids, preflight
    alt preflight fails
        P-->>A: PreflightError with element indices
        A->>B: select_issue, fix, repeat
    else passes
        P->>B: bpy.ops.export_scene.gltf with EXPORT_OPTIONS
        P->>P: read the file back, compare with the mesh
        P-->>U: model.rglb written into the Unity project
    end
    U->>U: ReactiveModelImporter: read, bake, check the manifest
    U->>H: ReactiveModelReimportHook: Generate()
    A->>U: unity command test run, capture, console get
    U-->>A: results, and the loop repeats
```

The Unity half of the loop uses the command line described in
`Unity/AGENTS.md`. The Blender half runs headless without any MCP
server; the server adds looking (screenshots, summaries) and a person
at the viewport.

## 3. Packages, assemblies and folders

### 3.1 Unity

```mermaid
flowchart TB
    FMT["Sonosthesia.ModelImporter.Format<br/>Format/ (Editor only, no engine reference)"]
    RT["Sonosthesia.ModelImporter.Runtime<br/>Runtime/"]
    ED["Sonosthesia.ModelImporter.Editor<br/>Editor/"]
    TST["Sonosthesia.ModelImporter.Tests.EditMode<br/>Tests/EditMode/"]
    PG["Sonosthesia.ProcGeo.Runtime<br/>(core)"]
    URP["Sonosthesia.ProcGeo.Runtime.URP<br/>(host)"]
    GEN["Sonosthesia.ProcGeo.Generators"]
    JSON[Newtonsoft.Json]

    FMT --> JSON
    RT --> PG
    ED --> FMT
    ED --> RT
    ED --> PG
    ED --> URP
    TST --> ED
    TST --> FMT
    TST --> RT
    TST --> GEN
    TST --> URP
```

| Assembly | Owns | Must not |
| --- | --- | --- |
| `Sonosthesia.ModelImporter.Format` | The GLB container (`GlbContainer`), the profile reader (`ModelReader`), the neutral document (`ModelDocument` and its parts), `ModelFormatException` | Reference the Unity engine or any ProcGeo type. It compiles with `noEngineReferences`, so it is tested without a graphics device |
| `Sonosthesia.ModelImporter.Runtime` | The baked asset (`ReactiveModelAsset`, `ReactiveModelContent`, `ImportedAttribute`, `ImportReport`), the baked tables (`ImportedPathSet`, `ImportedClip`, `ImportedRegionSet`), the settings class and its generator | Reference `Format` (which is Editor-only) or a concrete procedural generator |
| `Sonosthesia.ModelImporter.Editor` | The scripted importer, the three bakers, the asset Inspector, the reimport hook | |
| `Sonosthesia.ModelImporter.Tests.EditMode` | Tests and the fixture models (`Fixtures/*.rglb`) | |

The package depends on `com.sonosthesia.procgeo` and on nothing else of
ours. Its test assembly also references `Sonosthesia.Signals.Runtime`,
because two test files route values to control slots;
[Reactive Geometry phase 7](../ReactiveGeometry/Phase7-ReliabilityAndMusic.md)
plans to remove that reference when the slots move to a bridge package
(§14).

Because the generators were split out of the ProcGeo core before any
importer code was written, the importer never sees a generator type:

```text
Sonosthesia.ProcGeo.Runtime          core: resource, attributes, topology,
   ^        ^         ^              simulation, fields, paths, regions,
   |        |         |              channels, CPU upload, generator contract
   |        |    Sonosthesia.ModelImporter.Runtime
   |   Sonosthesia.ProcGeo.Generators       icosphere, parametric, branches
Sonosthesia.ProcGeo.Runtime.URP             host, authoring components, debug
```

### 3.2 Blender

```text
Blender/
  README.md             Blender version, MCP setup, how to build and test,
                        how to write a recipe
  build.py              builds every model file from its recipe
  sonosthesia_rgeo/     Python package: bpy, bmesh and numpy only, no MCP
    schema.json         attribute ids, domains, formats, units (shared with Unity)
    schema.py           id <-> attribute name; per-file attribute descriptions
    attributes.py       fast attribute read and write; vertex group -> attribute
    measures.py         edge distance (Dijkstra), connected parts
    validate.py         the preflight, with the framework's rules
    export.py           profile export, manifest, read-back check
    glb.py              minimal GLB reader used by the read-back check
    paths.py            polyline chains -> armature; bone properties; weights
    shapes.py           tubes along a polyline
    clips.py            actions from a pose function; probes that check the bake
    regions.py          region ids, per-region values, cells, borders
  recipes/              one module per model: blob, tentacle, coral, shell
  spikes/               investigations kept for reference (s1_export_roundtrip.py)
  tests/run_tests.py    37 headless tests
  build/                scratch output, ignored by git
```

Two rules hold the Blender side together:

- **MCP calls stay short.** A call imports the package and invokes one
  function. Logic pasted into MCP calls is unreviewable and
  unrepeatable.
- **Recipes are the source of truth.** The `.rglb` is a build output,
  written into the Unity project: demo models to `Unity/Assets/Models`,
  test fixtures into the importer package. `.rglb` files are in Git LFS
  (`.gitattributes`). No `.blend` is committed; a hand-made model would
  keep its `.blend` under `Blender/models/` (**not built**:
  [phase 3 plan](Phase3-PiecesAndHandMadeModels.md) §2.3).

## 4. What a model carries

### 4.1 From Blender to the framework

| Data | Authored in Blender as | In the file as | Becomes in ProcGeo |
| --- | --- | --- | --- |
| Rest positions, normals, tangents, UV0, triangles | Mesh | `POSITION`, `NORMAL`, `TANGENT`, `TEXCOORD_0`, indices | `CpuGeometryData` streams |
| Point identity | Vertex index, stamped by the package | `_POINT_ID`, point attribute | The weld map (§4.2) |
| Scalar weights and masks (stiffness, mass, deformation weight, tip weight) | Float point attributes, or vertex groups converted by `attributes.py` | `_NAME`, scalar float | Per-vertex `Float` attributes; `Mass` and `DeformationWeight` fill the pipeline's standard streams |
| Vectors (flow direction, four-band sensitivity, tint) | Vector, colour or quaternion point attributes | `_NAME`, VEC3 or VEC4 float | Per-vertex `Float3` / `Float4` attributes |
| Structural measures (distance from root, distance to tip, position along a branch, depth) | Computed in the recipe (`measures.py`, or Geometry Nodes) | `_NAME`, scalar float | The framework's own ids (`DistanceFromRoot`, `DistanceToTip`, ...) |
| Region identity | Face attribute | `_REGION_ID`, face attribute | Per-triangle `RegionId`, region count |
| Per-region values | The same value on every face of a region | Face attribute, declared in the `Region` domain | One value per region (§11) |
| Path hierarchy | Armature bone chains | glTF skin: joint nodes, inverse bind matrices | `PathSetData` (§9) |
| Per-sample response | Bone custom properties | `extras` on joint nodes (`rgeo_*`) | `PathSetData.Responses` |
| Binding | Vertex groups | `JOINTS_0`, `WEIGHTS_0` | `SkinBindingData` |
| Animation | Actions on the armature | One sampled glTF animation per action | `PathClipSetData` (§10) |
| Schema: id, domain, format, interpolation, unit, range, vector kind | The recipe's `specs` | `extras` on the mesh | Attribute descriptors with metadata |
| Expected counts and probes | The export | `extras` on the mesh (the manifest) | Import-time assertions (§7.4) |

Materials are not carried: they are authored in Unity (§17.13). Data
that says how Unity should *use* a model (which deformers, which
routes, which material) stays in Unity scenes and assets and never goes
in the file.

### 4.2 Points and render vertices

A **point** is a Blender vertex: one position shared by every face
around it. A **render vertex** is a vertex as the exporter writes it.
The exporter makes one glTF vertex per distinct combination of point
and corner data, so a point is duplicated wherever its faces disagree
about a UV, a normal, a colour or a per-face value, and the vertices
are reordered. The exporter has no option to write the original index.

So the profile requires a point attribute, `_POINT_ID`, holding each
point's index. Everything is exported as 32-bit float, which holds
integers exactly up to 16,777,216; the preflight rejects larger meshes.
With the id the importer can always rebuild the point mesh.

```mermaid
flowchart LR
    P[Points in Blender<br/>N positions] -->|exporter splits at UV seams,<br/>hard edges, region borders| R[Render vertices in the file<br/>at least N, reordered]
    R -->|weld by _POINT_ID| W[Welded mesh in the asset<br/>N vertices: what ProcGeo runs on]
    R -->|kept as arrays| K[Render arrays and weld map<br/>in the asset, unused today]
```

- **Welded import is what is built.** ProcGeo receives one vertex per
  point. A point takes its position and UV from its first file vertex
  and the average of its normals, so hard edges become smooth and UV
  seams are lost. The import report counts both (`seamPoints`,
  `smoothedPoints`) and says what was lost.
- **Split import is not built.** The asset already keeps the render
  vertices and the map from each to its point, so drawing render
  vertices while everything else works on points needs no re-export.
  That is gap G1 (§18), planned in the
  [phase 3 plan](Phase3-PiecesAndHandMadeModels.md) §2.4.

Face-domain attributes split vertices along region borders. That split
is what gives each triangle a single region id; the weld removes it
again for topology.

### 4.3 Vectors and axes

Three coordinate systems are involved:

| Space | Up | Handedness | Who writes it |
| --- | --- | --- | --- |
| Blender | Z | Right | Custom vector attributes, bone probes |
| glTF | Y | Right | Positions, normals, tangents, joints (converted by the exporter) |
| Unity | Y | Left | What the asset holds |

The exporter converts the standard streams to glTF's axes and writes
custom vector attributes **unconverted**. So the schema tags every
vector attribute with a kind, and one pair of functions in `ModelBaker`
does all conversion:

| Kind | Meaning | Conversion |
| --- | --- | --- |
| `direction` | A direction of unit length | Blender `(x, y, z)` to Unity `(-x, z, -y)` |
| `position` | A point | The same |
| `data` | Numbers that happen to be a vector (four audio bands, a colour) | None |

Standard streams arrive in glTF space and are mirrored in X
(`(x, y, z)` to `(-x, y, z)`). Blender's front (-Y) becomes Unity's
forward and up stays up. The mirror reverses orientation, so two
corners of each triangle are swapped and the tangent's handedness sign
is negated. The two routes are tied together by a test: a swirl field
built from positions in Blender must still match the positions in
Unity.

An untagged vector is an import error, not a guess. A fourth kind,
`displacement` (axis-converted, with a length), is **not built**; the
[phase 2 plan](Phase2-AttributesThatMoveAndShade.md) §1.3 adds it for
shape-key deltas.

## 5. The file format

A `.rglb` file is a standard binary glTF 2.0 file under a private
extension (§17.4). **Profile 1** is the subset of glTF, plus naming
rules, that the export writes and the importer accepts. Rename a file
to `.glb` and any glTF viewer opens it.

### 5.1 Container and mesh

- GLB: a 12-byte header, one JSON chunk, one binary chunk.
- One mesh node with no transform, one mesh, **one primitive**,
  triangles, no material.
- No required extensions, no Draco, no sparse accessors, no morph
  targets, no `COLOR_0`.
- Custom attributes on the point or face domain, with names beginning
  with `_`, which the exporter upper-cases (`_region_id` becomes
  `_REGION_ID`). All are 32-bit float: `FLOAT`, `INT` and `BOOLEAN` as
  scalars, `FLOAT2` as VEC2, `FLOAT_VECTOR` as VEC3, `FLOAT_COLOR` and
  `QUATERNION` as VEC4.

### 5.2 Schema and manifest

Both live under one key in the mesh's `extras`. A model with paths,
clips and regions has all of this:

```json
"extras": {
  "sonosthesia_rgeo": {
    "profile": 1,
    "blender": "5.2.5", "exporter": "5.2.42",
    "attributes": {
      "_STIFFNESS":  { "id": "Stiffness", "format": "Float",
                       "range": [0, 1], "unit": "normalised" },
      "_FLOW":       { "id": "FlowDirection", "format": "Float3",
                       "kind": "direction" },
      "_REGION_ID":  { "id": "RegionId", "domain": "Primitive",
                       "format": "UInt", "interpolation": "Flat" },
      "_REGION_ORDER": { "id": "RegionOrder", "domain": "Region",
                         "format": "Float", "range": [0, 1] }
    },
    "manifest": { "points": 12480, "triangles": 24956, "edges": 37434,
                  "regions": 12, "joints": 34,
                  "clips": ["Curl", "Swirl"],
                  "clip_probes": [ "..." ] }
  }
}
```

- **Schema** (`attributes`): one entry per `_` attribute in the file.
  It gives the framework id, the domain (`Vertex`, `Primitive` or
  `Region`), the format, the interpolation, and optionally a unit, a
  range and a vector kind. The reader refuses an `_` attribute the
  schema does not describe, and a described attribute that is absent.
- **Manifest**: what the export counted in Blender. The import checks
  its own counts against it (§7.4).
- **Versions**: the Blender and exporter versions are recorded, because
  the profile relies on exporter behaviour that is not a documented
  contract (§17.2).

The known attribute ids are in one file, `Blender/sonosthesia_rgeo/schema.json`,
read by the Python package and by a Unity test (`SchemaTests`), so the
Blender names and the framework's `AttributeIds` cannot drift apart
unnoticed. It holds 17 ids today:

| Kind | Ids |
| --- | --- |
| Consumed by the importer (a `role`) | `PointId`, `RegionId`, `Mass`, `DeformationWeight` |
| Framework ids a model may supply | `DistanceFromRoot`, `DistanceToTip`, `LocalBranchPosition`, `TipWeight`, `BranchRadius`, `BranchId`, `GenerationDepth` |
| Ids of this section | `Stiffness`, `FlowDirection`, `AudioSensitivity` (four bands), `Tint` |
| Per region | `RegionAxis`, `RegionOrder` |

A recipe may declare ids of its own (the shell's `Outside`). Ids that
the pipeline computes itself (curvature, boundary weight and the like)
are refused.

### 5.3 Skin

A model has at most one armature, deform bones only.

- Joints are written parent first. A child joint sits at
  `(0, length, 0)` in its parent.
- glTF stores only bone heads, so each joint node carries properties in
  its `extras`: `rgeo_length`, `rgeo_chain` (the chain the bone belongs
  to), `rgeo_response` (the response at the bone's tail) and, on the
  first bone of a chain, `rgeo_head_response`.
- The primitive carries `JOINTS_0` and `WEIGHTS_0`: four influences per
  vertex, float weights summing to one.
- The reader refuses a second influence set, joints given as matrices,
  scaled joints, a missing or non-positive length, a response outside
  0 to 1, and negative or non-finite weights.

### 5.4 Animation

Every action on the armature is one glTF animation named after it,
including actions stashed on muted NLA tracks. With the profile's
options each has translation, rotation and scale channels for every
deforming bone, one `LINEAR` key per frame, with time starting at zero.
Rotations are each joint's whole local rotation (rest and pose
together), in glTF space.

The manifest names the clips (the file must hold exactly those
animations) and carries a **probe** per clip: where Blender itself put
every deforming bone at one frame (§10.3).

The reader refuses cubic-spline keys, targets that are not joints of
the skin, paths other than translation, rotation and scale, repeated
names or channels, malformed accessors and clips without duration.
Scale keys that leave 1 are noted and dropped, with a warning.

### 5.5 Export options

The profile's options are one table, `EXPORT_OPTIONS` in
`Blender/sonosthesia_rgeo/export.py`. The ones that matter and why:

| Option | Value | Why |
| --- | --- | --- |
| `export_format` | `GLB` | One file |
| `export_apply` | on | Geometry Nodes attributes are written only when modifiers are applied. (The package bakes modifiers itself first, so that point ids are stamped on the final mesh) |
| `export_attributes`, `export_extras` | on | Custom attributes; schema, manifest and bone properties |
| `export_yup` | on | glTF axes for the standard streams |
| `export_materials`, `export_vertex_color` | `NONE` | Materials are Unity's. With defaults the exporter also writes the active colour attribute as a normalised 16-bit `COLOR_0` |
| `export_morph` | off | Shape keys are not in profile 1 |
| `export_skins`, `export_def_bones` | on | Deform bones only |
| `export_influence_nb` | 4 | The binding holds four |
| `export_animation_mode` | `ACTIONS` | One animation per action |
| `export_force_sampling`, `export_optimize_animation_size` off | | One key per frame on every channel, so the importer never interpolates a curve type it does not know |
| `export_anim_slide_to_zero` | on | Time starts at 0, not at frame 1 |
| Draco | off | The reader decodes plain accessors only |

### 5.6 What the profile cannot hold

- **Edge-domain attributes.** The exporter drops them. Nothing in the
  framework consumes authored edge data today.
- **Large tables that are not per vertex**: region adjacency, a signed
  distance grid, baked caches. JSON `extras` is the wrong place for
  them. If one is ever needed, an exporter extension that adds binary
  accessors, or a writer of our own, keeps one file (§17.2).
- **Shape keys, curves, several materials, several primitives.** Each
  is a planned addition that bumps the profile number
  (phase [2](Phase2-AttributesThatMoveAndShade.md) and
  [3](Phase3-PiecesAndHandMadeModels.md) plans).

## 6. The Blender side

Blender 5.2.5 LTS with its bundled glTF exporter 5.2.42. Installation,
the MCP add-on and server, and the commands are in
[Blender/README.md](../../Blender/README.md).

### 6.1 A recipe

A recipe module has `build(path, **parameters)`. It starts from an
empty scene, builds a triangulated mesh, writes attributes, and ends
with `export.export_model(obj, path, specs)`, where `specs` lists the
model's attributes as `schema.spec("Stiffness")` entries. It is
registered in `build.py` under one or more target names.

| Recipe | Builds | Targets |
| --- | --- | --- |
| `blob.py` | A welded blob for the neighbour simulation, with stiffness, mass, deformation weight and a distance from its base | `blob`, `fixture_blob` |
| `tentacle.py` | A tapered tube on one chain of 14 bones. `straight=True` builds the open tube the parity test compares with a procedural one; `animated=True` adds two looping clips, Curl and Swirl | `tentacle`, `fixture_tentacle`, `fixture_tube`, `tentacle_animated`, `fixture_animated` |
| `coral.py` | A trunk with branches and twigs (9 chains, 34 bones, 13,330 points), fused into one closed surface | `coral`, `fixture_coral` |
| `shell.py` | A sphere cut into 40 plates with thickness, each a closed part and a region, with `RegionAxis`, `RegionOrder` and a per-point `Outside` | `shell`, `fixture_shell` |

### 6.2 What `export_model` does

```mermaid
flowchart TD
    A[bake_modifiers:<br/>apply every modifier except the armature] --> B[stamp _POINT_ID on the final points]
    B --> C{validate.preflight}
    C -- errors --> X[raise PreflightError<br/>issues carry element indices]
    C -- ok --> D[write schema and manifest<br/>into the mesh's custom properties]
    D --> E[bpy.ops.export_scene.gltf<br/>to a temporary file]
    E --> F{verify: read the file back with glb.py}
    F -- mismatch --> Y[raise ExportError]
    F -- ok --> G[copy to the target path]
```

The read-back check compares the written file with what Blender holds:
one primitive, every declared attribute present, the welded mesh
recoverable from `_POINT_ID` (points, triangles, edges), and for a
rigged model one skin, `JOINTS_0` and `WEIGHTS_0`, no second influence
set and a length on every joint. A change in exporter behaviour
therefore fails the build, not the scene.

### 6.3 The preflight

`validate.py` applies the framework's acceptance rules before export,
so the failure arrives in Blender with element indices that
`validate.select_issue(obj, issue)` selects in Edit Mode:

- **Mesh**: triangles only; every edge on one or two faces; consistent
  face orientation; no loose points or edges; no zero-area or duplicate
  faces; finite coordinates; applied scale and rotation; fewer than
  2^24 points.
- **Attributes**: every declared attribute present, finite and inside
  its declared range; vectors tagged with a kind.
- **Rig**: the armature has no transform of its own; the mesh has one
  Armature modifier; no bone under 0.1 mm; deforming parents only; no
  forked chain (two children of one bone cannot carry on the same chain
  name); responses in 0 to 1; every point weighted. More than four
  bones on a point is a warning: the exporter keeps the four strongest.
- **Regions**: `region_attribute_varies` (the faces of a region
  disagree), `region_attribute_without_regions`, `region_unused` (ids
  must run from 0 without gaps).
- **Warning only**: very high-valence points, because the topology
  builder's per-vertex neighbour sort is quadratic in valence.

### 6.4 What Blender can compute for a model

| Wanted | Blender mechanism | Used today |
| --- | --- | --- |
| Distance along edges from a source set | `measures.edge_distance` (Dijkstra in numpy); Geometry Nodes *Shortest Edge Paths* | The first |
| Regions from connected parts | `bpy_extras.mesh_utils.mesh_linked_triangles`; Geometry Nodes *Mesh Island* | The first (`regions.from_islands`) |
| Regions as patches of a surface | `regions.cells`: grow a given number of connected patches over faces | Yes (the shell) |
| Skin weights | `paths.proximity_weights`; automatic weights and weight paint | The first |
| Hand-painted masks | Vertex groups, converted by `attributes.py` | Converter exists; no recipe uses it |
| Fusing overlapping tubes | Voxel Remesh modifier, then an Euler-characteristic check | Yes (the coral) |
| Smooth masks, transfers from a guide, thickness, sharpness | Geometry Nodes *Blur Attribute*, *Sample Nearest Surface*, *Raycast*, *Edge Angle* | **Not built** ([phase 2 plan](Phase2-AttributesThatMoveAndShade.md) §2) |

Attributes written by a Geometry Nodes modifier reach the file when the
modifier is applied, as long as they exist on the realised mesh (spike
S1). These measures overlap with GPU operators the framework has
(`GraphDistanceOperator`, curvature, boundary weight), so
Blender-computed values are also a reference to test those operators
against.

### 6.5 The MCP server

The official Blender Lab server (`blender_mcp` 1.0.3) on Blender 5.2
LTS, registered for this repository in `.mcp.json` and run with `uvx`
from a pinned tag. It executes Python in a running Blender, takes
screenshots and renders, summarises files and objects, and searches the
Python API and the manual. The add-on opens its local socket only when
Blender allows online access; the Start Menu shortcut passes
`--online-mode` instead of changing the stored preference.

Everything built so far ran in **headless** Blender, which needs no
bridge. The windowed bridge was smoke-tested headless (26 tools listed,
code executed) and has never been used on a real modelling session:
that is an open check in the [Backlog](Backlog.md).

## 7. Import in Unity

### 7.1 Reader, document, bake, asset

```mermaid
classDiagram
    class ReactiveModelImporter {
        +int Version = 5
        +string Extension = rglb
        +ModelBakeOptions options
        +OnImportAsset(context)
    }
    class ModelBakeOptions {
        +int samplesPerBone = 1
        +float clipFrameRate = 30
    }
    class ModelReader {
        +Read(bytes) ModelDocument
    }
    class ModelDocument {
        +float[] Positions, Normals, Tangents, Coordinates
        +int[] Indices
        +List~ModelAttribute~ Attributes
        +ModelManifest Manifest
        +ModelSkin Skin
    }
    class ModelBaker {
        +Bake(document, options) ReactiveModelContent
        +Failed(name, error) ReactiveModelContent
    }
    class PathBaker
    class ClipBaker
    class ReactiveModelAsset {
        +ReactiveModelContent Content
        +ImportReport Report
        +bool IsValid
    }
    class ReactiveModelContent {
        +Vector3[] positions, normals
        +Vector3Int[] triangles
        +uint[] regions
        +float[] masses, deformationWeights
        +ImportedAttribute[] attributes
        +ImportedPathSet paths
        +ImportedClip[] clips
        +ImportedRegionSet regionSet
        +int[] renderPoints
        +ImportReport report
    }
    class ImportedModelGeneratorSettings {
        +ReactiveModelAsset model
        +bool usePaths
        +bool preserveLength
        +bool useRegions
        +List~ImportedStaticChannel~ staticChannels
        +CreateGenerator()
        +CreatePathBinding()
        +CreateRegionBinding()
    }
    class GeometryGeneratorSettings {
        <<procgeo>>
    }

    ReactiveModelImporter --> ModelReader : bytes
    ModelReader --> ModelDocument
    ReactiveModelImporter --> ModelBaker
    ReactiveModelImporter --> ModelBakeOptions
    ModelBaker --> PathBaker : skin
    ModelBaker --> ClipBaker : clips
    ModelBaker --> ReactiveModelContent
    ReactiveModelAsset *-- ReactiveModelContent
    ImportedModelGeneratorSettings --> ReactiveModelAsset
    GeometryGeneratorSettings <|-- ImportedModelGeneratorSettings
```

- **`ModelReader`** decodes the container and the accessors of the
  profile into a `ModelDocument`: plain arrays in the file's own
  conventions, with the schema, the manifest, and the skin with its
  clips. Accessor decoding is a few typed copies (an element's address
  is the view offset plus the accessor offset plus index times stride).
  Anything outside the profile throws `ModelFormatException` with the
  reason.
- **`ModelBaker`** turns the document into `ReactiveModelContent`: axis
  conversion, the weld by point id, per-triangle regions, attribute
  mapping, the topology count, the manifest checks, then paths, clips
  and regions.
- **`ReactiveModelAsset`** is the importer's main object. It holds the
  welded arrays, the attribute table with units and ranges, the
  render-vertex arrays and weld map, the path set and binding, the
  clips, the region tables and the import report.

### 7.2 Outcomes of an import

```mermaid
stateDiagram-v2
    [*] --> Reading
    Reading --> Baking : document accepted
    Reading --> Rejected : ModelFormatException
    Baking --> Valid : checks pass
    Baking --> Rejected : a check fails
    Valid --> ValidWithWarnings : warnings in the report
    Rejected --> [*] : asset whose report holds the error
    Valid --> [*] : asset written, hosts regenerate
    ValidWithWarnings --> [*] : asset written, warnings logged
```

A rejected file **still produces an asset**. Its report holds the
error, the Inspector shows it, and a host that uses the asset reports
the same error instead of generating. Nothing is left half-imported and
nothing throws in a scene.

Warnings so far: points on a UV seam and points on a hard edge (with
what was lost), a point that lost more than 15% of its weight when its
influences were trimmed to four samples, scale keys dropped from a
clip, points shared between regions.

### 7.3 Import options and versions

| Option | Range | Default | Effect |
| --- | --- | --- | --- |
| **Samples Per Bone** | 1 to 16 | 1 | Divides each bone into several path segments, so path deformers bend a finer path without more bones in Blender. The extra samples lie on the straight bone |
| **Clip Frame Rate** | 1 to 120 | 30 | Frames per second that clips are baked at. Each clip uses the nearest rate that divides its length evenly |

The importer version is **5**. It goes up whenever the baked content
changes, so existing files reimport. A change to what the file holds
bumps the profile number as well.

### 7.4 Checks at import

- The manifest's point, triangle, edge, region and joint counts match
  what the reader and the bake produced.
- Every attribute in the schema exists with the declared type; every
  `_` attribute in the file is in the schema.
- Weld consistency: every render vertex has a point, every point has at
  least one render vertex, and render vertices of one point share a
  position (within 1e-5).
- Topology, counted on the CPU by `TriangleTopology.Analyse` in the
  ProcGeo core: unique, boundary, non-manifold and inconsistently
  oriented edges, degenerate triangles, unused vertices. The importer
  refuses what the GPU validation would refuse, and names the element.
- The clips named in the manifest are exactly the animations in the
  file, and each clip's bake reproduces Blender's probe (§10.3).
- Region rules (§11.2).
- The framework's own GPU validation then runs when a host generates,
  as for any generator.

### 7.5 Reimport

`ReactiveModelReimportHook` is an asset postprocessor. When a `.rglb`
is reimported it finds the hosts in open scenes whose settings name
that model and calls `Generate()` on each. A host's settings do not
change on reimport, so it would not notice by itself. One host failing
does not stop the others or the import. This is what closes the
authoring loop without a manual step.

## 8. Hosting an imported model

### 8.1 The settings class

`ImportedModelGeneratorSettings` is a `GeometryGeneratorSettings`, held
by the host (`ProceduralMeshRenderer`) through `[SerializeReference]`.
It appears in the host's generator menu as **Imported Model**, because
that menu lists every concrete settings class found by `TypeCache`.

| Field | Default | Meaning |
| --- | --- | --- |
| **Model** | | The `ReactiveModelAsset` |
| **Use Paths** | on | Host a model that has paths on its paths |
| **Preserve Length** | on | Sets the inextensible flag on the paths |
| **Path Deformation** | | Limits of the path stage, **Maximum Displacement** (which also pads the bounds) and **Normals** (recomputed or skinned, §13.3) |
| **Use Regions** | off | Host a model that has more than one region as rigid pieces |
| **Region Deformation** | | **Maximum Offset** (default 4) and **Maximum Scale** (default 2), which pad the bounds |
| **Static Channels** | empty | Per-point attributes of the model to put in mesh streams for materials (§12.2) |

`CreateGenerator` returns an `ImportedModelGenerator`, a
`CpuGeometryGenerator` over the asset's arrays. `CreatePathBinding`
returns the stored `PathSkinningData` with the clips attached;
`CreateRegionBinding` returns the region binding. `Describe` is the
line a host logs when it generates.

### 8.2 One way to move

The host picks one motion stage from what the settings return
([Reactive Geometry Design](../ReactiveGeometry/Design.md) §5.2). For
an imported model that means:

```mermaid
flowchart TD
    A{Model has paths<br/>and Use Paths is on?} -- yes --> P[Paths:<br/>path deformers, clips, vertex deformers]
    A -- no --> B{Model has more than one region<br/>and Use Regions is on?}
    B -- yes --> R[Regions:<br/>each region a rigid piece]
    B -- no --> C{Simulation Enabled on the host?}
    C -- yes --> S[Neighbour simulation and fields,<br/>with imported mass and deformation weight]
    C -- no --> T[Static]
```

| Model | Hosted as | Demo |
| --- | --- | --- |
| Blob (no armature, one region) | Simulation | `01_ImportedBlob` |
| Tentacle, coral (armature) | Paths | `02`, `03`, `06` |
| Animated tentacle (armature and actions) | Paths with a pose | `04`, `06` |
| Shell (40 regions, no armature) | Regions | `05_ImportedShell` |

The three ways **exclude each other**. A path-bound model ignores
**Use Regions** and is never simulated; a region-bound model has no
springs and takes no impulses; clips need paths. Combining them is the
largest open theme of the section (§18).

## 9. Paths from bones

The framework's path pipeline is a skinned-mesh pipeline with paths in
place of bones: a path sample has a position and an orthonormal frame,
and each vertex is bound to four samples with weights and one rest
offset expressed in the blended frame. `PathBaker` turns an armature
into that.

### 9.1 Chains to paths

- **A run of bones is one path.** The head of the first bone and the
  tail of every bone are its samples.
- **Continuing or branching.** A child continues its parent's path when
  it has the parent's `rgeo_chain` name, or, in a file without chain
  names, when it is the only child. Every other child starts a new path
  attached at the parent bone's tail, which may be a sample in the
  middle of the parent's path: a trunk can carry on past a branch.
- **Order.** Paths are emitted breadth first, which gives the
  parent-first, non-decreasing depth order `PathSetData` requires.
- **Offset children.** A child that does not start at its parent's tail
  gets a first sample at the attachment point and a second at its own
  head.
- **Response.** Each sample takes the response of the bone end it sits
  on, interpolated inside a subdivided bone.

### 9.2 Rest frames

**Rest frames are built by the resolve kernel's transport rule, not
copied from bone roll.** The pipeline copies rest frames only while
every contribution is zero; as soon as one is not, it recomputes
tangents by central differences and carries the normal along the path
from the first sample. Rest frames built any other way would make the
surface jump on the first non-zero contribution.

`PathFrames.Build` in the ProcGeo core is that rule on the CPU. Only
the roll of a path's first bone is used, as the seed of the normal; the
roll of later bones is ignored without a warning. The binding stores
each vertex's offset in whatever rest frames were built, so the rest
pose is reproduced exactly.

### 9.3 Weights

For each influencing bone the point is projected onto the bone's axis,
clamped to the bone, and the weight is shared between the two samples
around it. The four largest sample weights are kept and normalised.
The report counts points that lost any weight (`trimmedPoints`) and
warns only when a point lost more than 15%.

**Branch bases bind to the parent.** Where a branch's first bone starts
on its parent's path, weight that falls at the bone's head goes to the
parent's sample at that position, not to the branch's own first sample.
The two samples coincide, but the branch's one takes the branch's
frame, and the parent's surface around the junction sheared when it was
bound to that.

### 9.4 What an author has to know

- **A branch's response is relative.** An attached path already follows
  its parent, and a deformer's contribution is added on top, scaled by
  the sample's response. Start each child chain's response at zero
  where it leaves its parent, or the junction kinks (the coral's
  surface there stretched to twice its length before this was fixed).
  The importer does not check it.
- **Bend compounds over levels.** The bend deformer rotates every
  sample about one pivot, so a twig moves with its branch, which moves
  with the trunk, and then adds its own rotation.
- **Where bones crowd, weight is lost.** A point near a junction of
  several branches can be shared by more than four samples. The coral
  puts one branch on each trunk point for that reason.
- **The skin is the frame-blend skin, not Blender's.** Posing the
  armature in Blender only approximates what Unity does with the same
  bones. Where a point blends two samples whose tangents nearly oppose,
  the blended frame is poorly conditioned; no fixture does this and the
  importer does not detect it.
- **Fusing branches.** The Skin modifier pinched wherever three
  branches met. The coral builds one closed tube per chain and fuses
  them with a voxel remesh, then checks that the result is a single
  closed surface without handles (V - E + F = 2).

### 9.5 Parity

`ImportedTube_DeformsLikeAProceduralTube` builds the same tube twice,
16 segments by 12: once with the framework's line-tube generator and
once in Blender (`fixture_tube`), and applies bend, wave and twist to
both. Surface positions agree within 1e-3 at rest and deformed. The
rest pose is reproduced within 1e-5, and the first small contribution
moves the surface by less than 1e-3, so the rest frames match the
kernel's.

## 10. Clips as a pose

A model's Blender actions play in Unity as the **pose** of its paths:
the shape that path deformers add to and that the resolve stage starts
from, in place of the rest shape. Deformations layer on animation
instead of competing with it.

### 10.1 What a clip is

For every frame and every path sample, four floats: the sample's
position and a **twist** in radians. Frames are evenly spaced.

The pipeline never stores frames of reference along a path. It rebuilds
them from positions every update: tangents by differences, each normal
carried over from the sample before it. A bone that rolls about its own
length moves no sample, so that roll would be lost. The twist restores
it: the extra turn about the tangent to apply at that sample, after
carrying the normal there. A twist is a step, not a running total, and
a bone that rolls once turns everything after it.

### 10.2 The bake

`ClipBaker`, for each frame of each clip:

1. compose the joints in glTF space from the clip's tracks;
2. place each path sample on its bone (`PathBaker` records, for every
   sample, which bone it lies on, how far along, and which bone turns
   its frame);
3. take as the wanted normal the rest normal turned as that bone has
   turned since rest;
4. let `PathFrames.BuildPose` solve the twists that give those normals.

Twists are kept within half a turn of the previous frame's, so that
frames blend as numbers. Clip bounds are baked too. A clip loops when
its last frame equals its first.

A clip costs 16 bytes per sample per frame, in the asset and again on
the GPU: the demo model's two clips are 51 kB. An import whose clips
need more than about four million values (64 MB) is refused with
advice to lower the frame rate.

### 10.3 The probe

Axis conventions, handedness and rotation order are easy to get
plausibly wrong, and a wrong bake still looks like an animation. So the
manifest carries, for each clip, where Blender itself put every
deforming bone at one frame: its tail position and Z axis in the
armature's space. The importer poses the skeleton with its own
arithmetic at that time and **refuses the file** if a tail is more than
a thousandth of the model's size away, or a roll more than about a
degree off. It is the one fact from outside the importer's own
arithmetic, and it runs on every import.

### 10.4 Playback

```mermaid
flowchart LR
    D[Pose drivers<br/>set up to two layers:<br/>clip, time, weight] --> BP[BlendPose<br/>pose = rest + sum of<br/>weight x frame - rest]
    BP --> BF[BuildPoseFrames<br/>one dispatch per depth]
    BF --> PD[Path deformers<br/>read the pose where<br/>they read rest]
    PD --> RS[ResolvePaths<br/>adds each sample's<br/>pose twist]
    RS --> SK[Skin, vertex deformers,<br/>normals, publish]
    SK --> CH[Channel effects]
```

- **One indirection.** The path resource returns the pose buffers while
  a pose is active and the rest buffers otherwise, bound under the
  names the kernels already use. No deformer kernel changed for clips.
- **No pose, no cost.** A model without clips has no pose stage. With
  clips and no layer set, nothing is dispatched and the paths are
  exactly at rest.
- **Two layers.** One clip, or two during a cross-fade. Layers add
  their differences from rest, so two clips at full weight overshoot; a
  cross-fade keeps the weights summing to one.
- **Length preservation** measures segments on the pose, so it holds
  the animated lengths.
- **Bounds** enclose every sample of every frame of every clip, plus
  the widest margin the surface has round its samples at rest, plus the
  deformers' allowance. They are computed once at generation.
- **Cost.** Two small kernels over samples (15 for the demo tentacle)
  and one more dispatch per depth. The per-vertex work is unchanged,
  and nothing allocates per frame.

### 10.5 The clip player

**Path Clip Player** is a component on the host or a child (in
`com.sonosthesia.procgeo`). Fields: **Clip** (a name; empty plays the
first), **Playing**, **Speed** (negative plays backwards), **Weight**
(0 is the rest shape), **Loop** (off holds the last frame), **Start
Time**, **Cross Fade**. `Play(name, fadeSeconds)` starts a clip from
its beginning and fades from the one showing. A clip name the geometry
lacks plays nothing and is reported, with the names it does have, in
the Inspector. Its slots are in §14.

### 10.6 Limits

- **Frames blend in straight lines.** Between two frames a sample moves
  along the chord, so a turning chain is very slightly short between
  frames. At 30 frames a second it is not visible; at a few per second
  it is.
- **A sample turns with the bone it lies on**: the sample at a joint
  uses the bone that ends there. With more than one sample per bone,
  the extra samples stay on the straight bone.
- **The surface is not compared with Blender.** The bones are where
  Blender had them (the probe); the surface between them follows the
  frame-blend skin, which is close for chains (tentacles, plants,
  tails, limbs) and weakest for rigs with many short, unconnected bones
  such as faces.
- **Scale is ignored**, with a warning naming the clip. Translation
  keys are honoured, so a clip may stretch a chain.
- **Clip time is the player's**, or whatever is routed to the time
  slot. To keep a clip in step with a Timeline, route a curve to the
  time slot.
- **Not built:** events or markers on clips; root motion (the root's
  translation keys move the samples, nothing moves the host); a
  Timeline clip track for scrubbing by clip and not by curve; closed
  paths in the twist solve; more than two layers.

## 11. Regions

A **region** is the set of triangles that share one `RegionId`. A model
authored in pieces can be moved in pieces: each region as one rigid
piece about its own centre.

### 11.1 The `Region` domain

The profile has a third attribute domain beside `Vertex` and
`Primitive`. An attribute declared in it has one value per region.
Neither Blender nor glTF has such a domain, so the value is stored on
every face of the region and travels as an ordinary face attribute; the
schema is what says it is per region. The import collapses it back to
one value per region and uploads it as a region-domain buffer.

Two ids are in the schema: `RegionAxis` (a direction: the way a region
lifts and the axis it spins about) and `RegionOrder` (0 to 1: what a
band or front travels over, so that pieces go in turn). A recipe may
declare others.

### 11.2 Region tables

When a model has region ids, the baker builds an `ImportedRegionSet`:

| Table | Per | How it is measured |
| --- | --- | --- |
| `pointRegions` | point | The region of the triangles around the point. A point used by more than one region goes to the lowest id and is counted in `sharedPoints` |
| `centres` | region | Mean of the triangle centres, weighted by area |
| `axes` | region | `RegionAxis` if the model has it, else the direction from the middle of the model's bounds to the region's centre |
| `radii` | region | Distance from the centre to the farthest point |
| `areas` | region | Sum of triangle areas |

The import fails, naming the attribute and the region, if the faces of
a region disagree about a value, if a region has no faces, or if a
region attribute is declared on a model without region ids. The asset
Inspector shows one line, for example "Regions: 40, separate pieces,
axes from RegionAxis".

### 11.3 The stage

The region stage is in the ProcGeo core
([Reactive Geometry Design](../ReactiveGeometry/Design.md) §8). Each
region has a transform for the frame: an offset, a rotation, a scale
and an **activity** (how strongly it was driven). Every update:

1. clear every transform to identity and activity to zero;
2. each enabled region deformer runs one thread per region and adds to
   the transforms: offsets add, rotations compose, scales multiply,
   activity keeps the largest weight;
3. apply, one thread per vertex:
   `position = centre + rotation · (scale · (rest − centre)) + offset`,
   turning the rest normal and tangent by the same rotation.

That is two dispatches plus one per deformer. **Nothing is carried from
one frame to the next**: with no deformer the mesh is exactly at rest,
and scrubbing a Timeline backwards gives the same shapes as playing it
forwards.

**Region Motion Deformer** gives each region a weight and a motion.
The weight is a shape (**Uniform**, **Band** or **Front** over any
per-region scalar, usually `RegionOrder`) times an amount times the
component's spatial falloff at the region's centre, so a region moves
whole or not at all. The motion is **Lift** along the axis, **Drift**
in a fixed direction, **Spin** about the axis, **Tumble** about a
direction that differs per region, and **Scale** about the centre.
**Variation** makes regions differ in how far they go, never in which
way, from a hash of the region id and a seed.

**Region Activity Channel Effect** writes each region's activity into a
dynamic channel, the same for every vertex of the region, so a material
can light the pieces that are moving.

### 11.4 What an author has to know

- **Regions are a choice.** A model with region ids imports and
  simulates as before; nothing moves by region until **Use Regions**
  is on.
- **Pieces must own their points.** If two regions share a point, the
  point goes with the lower id and the other region's triangles stretch
  when the two move apart. The cure is in Blender: cut the borders, as
  the shell recipe does. The Inspector gives the count.
- **Axes of closed pieces must be authored.** A closed piece has no
  mean normal to measure. Without `RegionAxis` each region points away
  from the middle of the model, which is right for a shell and
  arbitrary for most other things.
- **Pieces are rigid and there is no physics**: no gravity, collision
  or velocity. Motion is what the deformers say this frame; easing
  comes from the shapes' width and the curves that drive them.
- **Borders follow triangle edges**, so they are jagged at the scale of
  the triangles. `regions.cells` grows patches over faces; it does not
  cut them.
- **Lower the limits on a model that moves little.** The host grows its
  bounds by the farthest a vertex can be from rest: the shell demo's
  bounds go from 13 to 6.4 units across with tighter limits.
- **Adjacency is not imported**, and there is no gizmo for centres and
  axes.

## 12. Channels

A **channel** is a per-vertex value other than position that a material
reads: colour, glow strength, a mask. Channels are how deformation
"affects more than positions". The mechanism is in the ProcGeo core
([Reactive Geometry Design](../ReactiveGeometry/Design.md) §8) and
works for any generator; the importer adds the mapping from a model's
attributes.

### 12.1 Slots

A channel is a named run of one to four float components in a spare
vertex attribute of the mesh. Four slots are offered, each four floats
wide, sixteen components in all:

| Slot | Shader Graph node | HLSL semantic |
| --- | --- | --- |
| `Color` | Vertex Color | `COLOR` |
| `TexCoord1`, `TexCoord2`, `TexCoord3` | UV, channel UV1 to UV3 | `TEXCOORD1` to `TEXCOORD3` |

- A channel is **static** (uploaded once at generation) or **dynamic**
  (cleared and rewritten every frame). The generator settings declare
  static channels and the host declares dynamic ones.
- **A slot is all static or all dynamic.** Static slots share one mesh
  stream and dynamic slots the next, so the per-frame work touches one
  buffer. Unity allows four streams per mesh, and all four are in use
  when a mesh has both kinds.
- **No copy.** Channel effects write straight into the mesh's vertex
  buffer from compute, as positions and normals are.
- **Blend rule.** Each effect names a channel and a blend (`Replace`,
  `Add` or `Maximum`). The dynamic stream is cleared to zero, then
  effects run in the order they registered.
- UV sets 4 and 5 are left free because URP gives them motion-vector
  meanings; UV6 and UV7 are not offered.

### 12.2 Static channels from a model

Each entry of the settings' **Static Channels** list names a per-point
attribute of the model (`Mass` and `DeformationWeight` included), a
slot and a first component, and can map the range the attribute
declares to 0 to 1. The channel takes the attribute's name and width.
An entry may also name a **region** attribute: the value is copied to
every point of the region. A name the model lacks stops generation with
a message listing the attributes it has.

### 12.3 Dynamic channel effects

| Component | Writes | Needs |
| --- | --- | --- |
| **Attribute Band Channel Effect** | A soft band on a per-vertex scalar attribute, at position + speed × time over the attribute's range, optionally looping. On `DistanceFromRoot` it is a front running from root to tip | Any geometry with the attribute |
| **Displacement Channel Effect** | How far each vertex is from its rest position, scaled and limited. Measures from rest, so a playing clip shows in it | Any |
| **Path Sample Channel Effect** | A value measured per path sample (distance from the pose, or the sample's own offset) and carried to vertices by the skin's indices and weights. For the coral, 43 samples are measured, not 13,330 vertices | A path-bound host |
| **Region Activity Channel Effect** | Each region's activity × gain | A region-bound host |

An effect naming a channel that is not declared, a static one, or one
that needs paths or regions the host lacks, is skipped and listed in
the host's channel problems and in both Inspectors. The others keep
running. Channel time is the host's own clock, not the Timeline's, so
scrubbing a Timeline does not scrub a band's drift: drive the position
slot for a controlled sweep.

### 12.4 Three tiers of look

Prefer the lowest tier that can express an effect.

| Tier | How | State |
| --- | --- | --- |
| 1. Static channel and material | The fragment shader computes the effect per pixel from a static field and a few material properties. A glow front is a `smoothstep` of `DistanceFromRoot` against a property: free, and sharper than the mesh | The static channels exist. **Not built as a feature**: a material property has no control slot of its own, and there are no graph helpers ([phase 2 plan](Phase2-AttributesThatMoveAndShade.md) §2.4) |
| 2. Dynamic channel | One compute dispatch per effect per frame, per vertex. For values that depend on run-time state: displacement, path motion, region activity | Built: the four effects above |
| 3. Textures | Masks finer than the mesh, baked in Blender | **Not built**; needs UVs that survive import (gap G1) |

### 12.5 Materials

The host keeps a material you assign (the debug overlay replaces it and
**Lit** restores it). A stock URP Lit Shader Graph reads channels
through the stock Vertex Color and UV nodes, with nothing custom in the
graph (spike S2b, confirmed on Direct3D 12). The debug shader
`Sonosthesia/ProcGeo/ChannelDebug` shows one slot as colour.

**A material and its host agree on slots by hand.** The mapping is
declared where it is used, on the generator settings and the host;
nothing checks that a graph reads the slot a channel was put in.

The demos' Shader Graphs are generated from code by
`Unity/Assets/Editor/ShaderGraphWriter.cs`, so a demo is reproducible
from its builder. Shader Graph has no public authoring API: the writer
calls internal types by reflection and names the missing type or member
if an update moves one. A generated `.shadergraph` is an ordinary asset
and does not depend on the writer.

## 13. Performance

Measured in phase 1 on one machine: an RTX 3060 laptop GPU, Direct3D
12, Unity 6000.6.9f1, the Editor's Play mode. The method and the full
tables are in the
[phase 1 log](Done/Phase1-Foundation.md#m6-performance-2026-12-08);
the spike is `SkinningCostSpike` in the ProcGeo Play Mode tests
(explicit, several minutes). Nothing has been measured again since the
move to Unity 6000.7.

### 13.1 Against a skinned mesh renderer

The mesh is a straight tube with 33 path samples; the skinned mesh
renderer has the same tube with 33 bones, four influences and Unity's
default batched GPU skinning. Milliseconds per frame beyond the same
frame with a static mesh, median of three runs:

| Scene | Skinned mesh renderer | Path pipeline, recomputed normals | Path pipeline, skinned normals |
| --- | --- | --- | --- |
| 10 × 100,000 vertices | 0.79 | 1.28 | 0.88 |
| 10 × 500,000 vertices | 2.02 | 6.32 | 3.23 |

Rows for one object, and for 10,000 vertices, are below what the method
resolves (runs differ by 0.3 to 0.5 ms).

What to design around:

- **Every host costs about 0.1 ms a frame**, whatever its size: 0.04 to
  0.05 ms of CPU to record its commands and a handful of dispatches.
  There is no batching, so ten small objects cost about 1 ms where
  Unity's batched skinning costs 0.1. Prefer one model with many paths
  or regions to many models.
- **A dispatch has a fixed cost, a vertex a small one.** One update of
  a 13,000-point model takes 0.07 to 0.09 ms. Resolving paths is one
  dispatch per hierarchy depth, however many paths there are.
- **Recomputing normals is the expensive pass**: about 0.5 ms per
  million vertices.
- **With skinned normals the pipeline is level with a skinned mesh
  renderer at ten objects of 100,000 vertices** and about 1.6 times
  slower at ten of 500,000.
- **GPU memory is about 600 bytes per vertex**, most of it buffers
  every ProcGeo resource has.
- **Direct3D 11 at feature level 11.0 allows eight writable buffers per
  kernel.** That is the number to design a fused kernel for.

### 13.2 Fused orders

The surface stage (everything after the paths are resolved) runs one of
four orders, chosen at each update:

| Normals | Vertex deformers | Dispatches |
| --- | --- | --- |
| Recomputed | Some | 3 |
| Recomputed | None | 2 |
| Skinned | Some | 2 |
| Skinned | None | 1 |

Every path-skinned geometry gains from this, not only imported models.
Code that reads positions back should read the final positions: the
base buffers are written only when a later pass reads them.

### 13.3 Skinned normals

**Normals**, under **Path Deformation** on the generator settings:

- **Recomputed** (the default): the mean of the normals of the faces
  around each vertex, from final positions. Follows everything.
- **Skinned**: the model's own normal, turned with the path frames that
  move the vertex. Cheaper, exact at rest (the normals are the ones
  Blender wrote), right under bending and twisting. It does not see
  vertex deformers or stretch along a path. Use it when a model is
  moved by paths and clips only, or when its vertex deformers are
  small.

It is a setting, not a detection: the pipeline does not switch when a
vertex deformer is enabled.

### 13.4 Skipping what is out of view

The host's **Update When Offscreen** is on by default. Turned off, a
host whose renderer no camera sees dispatches nothing that frame. Its
clocks still advance, so anything that is a function of time is where
it would have been; anything integrated stands still and resumes. When
the mesh comes back into view the host runs one update with a time step
of zero, so the frame that shows it shows the current pose.

A mesh is in view when its bounds are, and the host pads its bounds by
the stage's **Maximum Displacement** (2 m by default for paths). Lower
the limit to what the deformers need: in the grove demo it is 0.25 m,
which took the models in view from about 16 of 24 to about 8.

### 13.5 Budgets

`ImportedPerformanceTests` hosts each demo model as its scene does,
queues 240 updates and waits for the GPU once. It fails over 0.5 ms per
update (3% of a 60 Hz frame), over the buffer budget, or on any
allocation.

| Model | Points | Stage | Update (ms) | Dispatches | GPU buffers | Budget |
| --- | --- | --- | --- | --- | --- | --- |
| Coral | 13,330 | 9 paths, recomputed normals | 0.088 | 8 | 8.2 MiB | 10 MiB |
| Coral | 13,330 | 9 paths, skinned normals | 0.072 | 7 | 8.2 MiB | 10 MiB |
| Tentacle | 786 | 1 path, skinned normals | 0.060 | 5 | 490 KiB | 640 KiB |
| Animated tentacle | 786 | 1 path, skinned normals, clip playing | 0.088 | 5 and the pose stage | 541 KiB | 704 KiB |
| Shell | 6,646 | 40 regions | 0.044 | 4 | 3.1 MiB | 4 MiB |

Budgets for a new model follow these: 0.5 ms per update, no allocation
in steady state, and a GPU buffer budget a fifth to a third above what
the model takes. Budgets cover the update, not the draw.

## 14. Control slots

Everything an imported model does at run time is driven through
[Control Signals](../ControlSignals/Overview.md) slots on the
framework's components. The slots this section's features added:

| Component | Slots |
| --- | --- |
| Path Clip Player | `procgeo.clip.time` (replaces the player's clock: seconds into the clip), `procgeo.clip.weight`, `procgeo.clip.speed` |
| Attribute Band Channel Effect | `procgeo.channelBand.amplitude`, `.position`, `.width`, `.speed` |
| Displacement Channel Effect | `procgeo.channelDisplacement.gain` |
| Path Sample Channel Effect | `procgeo.channelPathSample.gain` |
| Region Motion Deformer | `procgeo.regionMotion.amount`, `.position`, `.width`, `.speed`, `.lift`, `.spin`, `.tumble`, `.scale`, `.drift` |
| Region Activity Channel Effect | `procgeo.channelRegion.gain` |

The path deformers' slots apply to imported models as to any path-bound
geometry. The full table is in the Control Signals
[Manual](../ControlSignals/Manual.md) §7, and every new slot gets a row
there.

[Reactive Geometry phase 7](../ReactiveGeometry/Phase7-ReliabilityAndMusic.md)
(in progress) moves the slot adapters from `com.sonosthesia.procgeo`
into a bridge package, `com.sonosthesia.procgeo.signals`, keeping the
slot names. When that lands, the model importer builders are rerun so
their routes name the adapters, and the importer's test assembly drops
its reference to the signals runtime. Until then the slots are on the
components themselves.

## 15. Testing

| Suite | Count | Covers |
| --- | --- | --- |
| `Sonosthesia.ModelImporter.Tests.EditMode` | 87, all passing on 2026-12-15 (Unity 6000.7.0f1) | The reader and its rejections; the baker (axes, weld, regions, attributes, manifest); schema agreement with `schema.json`; path baking; clips (reading, baking against the probe, the player, cross-fade, bounds); regions (tables, errors, rigid motion); static and dynamic channels; hosts generating through GPU validation; tube parity; the budgets of §13.5 |
| Blender, `Blender/tests/run_tests.py` | 37, all passing on 2026-12-08 | Attribute IO, measures, the preflight's rules, export and read-back, chains and weights, clips and probes, regions |
| ProcGeo tests that exist because of this section | In the ProcGeo counts | `TriangleTopology`, `CpuGeometryData` overloads, `PathFrames`, `ChannelTests`, `PathPoseTests`, `RegionDeformationTests`, `PathSurfaceStageTests`, `OffscreenUpdateTests`, and the explicit `SkinningCostSpike` |

Fixtures are six `.rglb` files in the test folder (`FixtureBlob`,
`FixtureTentacle`, `FixtureTube`, `FixtureCoral`, `FixtureAnimated`,
`FixtureShell`), each a small build of a demo recipe. They are build
products of `Blender/build.py`.

How the tests are run is in `Unity/AGENTS.md`; the importer's GPU tests
need a graphics-enabled Editor.

What no test covers:

- **The six demo scenes.** No test opens them; each was checked by hand
  when built ([Demos](Demos.md)).
- **Rendered output.** Channel values are read back from the mesh
  stream and compared with CPU expectations; no test compares pixels.
- **The surface under a clip against Blender's.** Only the bones are
  compared (the probe).
- **The interactive MCP bridge.**
- **A second graphics API, a player build, another GPU.**

## 16. Extension guide

### 16.1 Add an attribute id

1. Add the id to `Blender/sonosthesia_rgeo/schema.json` with its
   domain, format and, where they apply, range, unit and vector kind.
   Mark it `"framework": true` only if it exists in the framework's
   `AttributeIds`; `SchemaTests` checks that.
2. Write it in a recipe and list it in the recipe's `specs`.
3. Nothing changes in the importer: an id without a role becomes an
   extra attribute with its metadata. The asset Inspector lists it and
   the host's debug view colours the mesh by it over the declared
   range.

### 16.2 Add a model

1. Write `Blender/recipes/<name>.py` with `build(path, **parameters)`
   ([Blender/README.md](../../Blender/README.md) has the conventions
   for paths, clips and regions).
2. Register a demo target and a small fixture target in `build.py`.
3. Build headless; fix what the preflight reports.
4. Add a budget case to `ImportedPerformanceTests` and a builder under
   **Sonosthesia > Model Importer** whose scene folder is the one
   constant `ModelImporterDemoBuilder.Folder`.
5. Describe the scene in [Demos](Demos.md), with how it was checked.

### 16.3 Change what the file holds

1. Bump `profile` in `schema.json` and in the export; the reader states
   which profiles it accepts.
2. Extend `ModelDocument`, `ModelReader` (with the rejections of
   malformed input and a test for each) and the read-back check in
   `export.py`.
3. Extend the bake and the asset; bump `ReactiveModelImporter.Version`
   so files reimport.
4. Rebuild every model and fixture with `build.py`.
5. Update §5 of this document.

### 16.4 Add a framework feature for imported models

Stages, deformers, effects and their slots belong in
`com.sonosthesia.procgeo`, not in the importer package. The importer
holds the reader, the bake and the asset. Follow the extension guide of
[Reactive Geometry Design](../ReactiveGeometry/Design.md) §14, keep
**one `MonoBehaviour` per file** (a scene cannot refer to a component
otherwise: the three channel effects first shared a file, every test
passed, and the saved scene held no script reference), and give a
component that names a missing attribute, clip or region a message in
its Inspector, never an exception.

## 17. Decisions and their reasons

The owner decided eight questions on 2026-12-08, before phase 1 was
built: keep animation clips and play them through our own API (§17.10);
start with organic shapes that tolerate welded import (§17.5);
agent-built recipes first, hand-made files later (§17.7); split the
ProcGeo assemblies early (§17.1); no runtime loading, materials
authored in Unity, no batching for now (§17.13); Blender 5.2 LTS with
the official MCP server (§17.7). The rest were settled by spikes and by
building.

### 17.1 Import through the generator contract, not through a `Mesh`

An imported model supplies `CpuGeometryData`, optionally
`PathSkinningData`, and a `GeometryGeneratorSettings` subclass: the
same three things a procedural generator does. Topology build,
attribute operators, deformers, simulation, fields, debug overlays and
control slots then apply to it without change. Wrapping a Unity `Mesh`
produced by a general importer was rejected: the framework would still
need the raw arrays, the welded topology and the attribute schema, none
of which a `Mesh` holds.

This needed the generators out of the core assembly first, so that the
importer could reference the pipeline without the generators (and the
host could find a settings class from another assembly through
`TypeCache`). The scenes survived the move through `[MovedFrom]` on the
settings classes; no scene file was rewritten.

### 17.2 One file, written by the stock exporter

| Option | For | Against |
| --- | --- | --- |
| **A. One `.glb`, stock exporter**: custom attributes, armature, `extras` | No exporter code to maintain. Opens in any glTF viewer. Blender's skinning tools apply directly | Everything is float32. Vertices are split and reordered. Custom vectors are not axis-converted. Edge-domain attributes are not exported. Bone tails are not stored. Large tables do not fit in JSON `extras` |
| B. Stock exporter plus an exporter extension that adds binary accessors in a private extension object | Large non-vertex tables in the same file | No documented example; uses internal API |
| C. `.glb` plus a sidecar written by our Python | Any data, any type | Two files to keep in step, in git and in Unity's import dependencies |
| D. One `.glb` written entirely by our own Python | Full control of order, types and layout; immune to exporter changes | We maintain a writer and lose the stock exporter's animation export |
| FBX | | Cannot carry arbitrary attributes |
| USD | Curves and typed attributes with interpolation natively | A much heavier dependency on both sides; Unity-side maturity not assessed |

**A** was chosen and then confirmed by running it (spike S1): every
assumption read from the exporter's source held. Each drawback has a
workaround: `_POINT_ID` for splitting and order, float ids under 2^24,
tagged vectors, bone length as a bone property. What S1 found beyond
the reading: properties on data bones arrive on joint nodes and
properties on pose bones do not; edge-domain attributes are dropped;
and with default settings the active colour attribute is also written
as a normalised 16-bit `COLOR_0`, which the profile turns off.

Option A relies on exporter behaviour that is not a documented
contract. So the versions are pinned and recorded in the file, the
export reads every file back, and the import checks the manifest: a
change in exporter behaviour fails loudly. **D is the fallback** if the
workarounds accumulate. Because the Unity reader is ours either way,
changing the writer does not change the Unity side as long as the
profile stays the same.

### 17.3 A narrow reader of our own

The target is raw arrays for GPU upload, not a `Mesh`; custom
attributes, joint data and `extras` must be read as raw accessors; and
we write the files, so the reader can support exactly the profile and
reject the rest. Neither general importer gets custom attributes to us:

| | Custom `_` attributes | Raw accessor access | Mesh hook |
| --- | --- | --- | --- |
| Unity glTFast 6.21 | Dropped when the JSON is parsed: the primitive schema has a fixed list of semantics | The byte-slice accessor calls are obsolete and valid only during loading | An add-on API exists, with no attribute names to work from |
| UnityGLTF 2.25 | Kept in the parsed schema, never loaded into the mesh | Through its own schema types | Plugin callbacks for nodes, materials, textures and scenes; none for meshes |

Both also concatenate primitives into one mesh with vertex offsets.
With materials authored in Unity, no general glTF importer is needed in
the project at all, and the reader has no engine dependency beyond the
JSON package, so it is tested without a graphics device.

### 17.4 A private extension

glTFast registers itself as the default importer for `.glb` and
`.gltf`, and when two importers claim the same default extension Unity
rejects both. An override importer on `.glb` would have to be selected
per asset. So the files are `.rglb`. The cost is that a viewer needs
the file renamed. The name is a working name the owner has not
confirmed ([Backlog](Backlog.md)).

### 17.5 Point ids in the file from the first version; welded import first

The split between points and render vertices is the detail most likely
to cause quiet damage, so `_POINT_ID` was fixed in the format from
profile 1 and the asset keeps both views. Welded import was built
first because the owner chose organic and abstract shapes as the first
kind of model, and those tolerate it. The price (smoothed hard edges,
lost UV seams) is counted in every import report, so it is never
silent.

### 17.6 Tagged vectors

The exporter converts standard streams and not custom vectors, and
nothing in the data says whether three floats are a direction or three
unrelated numbers. A wrong guess gives a field that is plausibly wrong:
mirrored, or pointing along the wrong axis. So the schema must say, and
an untagged vector is an error.

### 17.7 Agent-built recipes, short MCP calls, the official server

| | Official Blender Lab `blender_mcp` | Community `mcp-for-blender` |
| --- | --- | --- |
| Blender | 5.1 or later | 3.0 or later |
| Python execution | In the running Blender, and a background twin in a separate headless Blender | In the running Blender |
| Seeing results | Area and window screenshots, viewport and thumbnail renders | Viewport, camera, multi-angle |
| Other | Blend-file and object summaries; search of the Python API and manual | Asset search and import, generative-model integrations |
| Concerns | Runs model-written code without real guards | No socket authentication; telemetry on by default; published code-injection CVEs; integrations we do not need |

The official server on Blender 5.2 LTS (supported to July 2028) has
what this work needs and nothing else. Either server executes arbitrary
Python inside Blender with the user's privileges; the official add-on
calls its own guard a "weak sandbox". That is why the logic lives in
reviewed files in the repository and MCP calls stay short, and why
online access is granted per launch and not stored.

Recipes came before hand-made files because an agent can build, check
and rebuild a recipe with nobody at the viewport, and because a recipe
makes every fixture reproducible.

### 17.8 Bone chains as paths, and the frame-blend skin

Blender's armature tools (bones, weights, pose mode, actions) are the
natural way to author a hierarchy of paths, and mapping bone chains
onto path sets means every existing path deformer and its control slots
work on an imported model with no new skin.

The alternative, a **matrix-palette skin** (classic linear-blend
skinning from bone matrices), would reproduce Blender's skinning
exactly, but path deformers could not layer on it. It is **not built**
and stays in reserve in case the frame-blend skin proves too far from
the Blender preview for some rigs.

A **polyline carrier** for paths (a loose-edge mesh with a sample
index) was considered for dense, script-generated paths. It is **not
built**: nothing so far needs paths denser than an armature gives, and
**Samples Per Bone** covers smoothness. The
[phase 2 plan](Phase2-AttributesThatMoveAndShade.md) §3 takes it up as
curves.

No radius is written on bones: nothing in the framework reads a path
radius for an imported surface, and `BranchRadius` is an ordinary point
attribute.

### 17.9 Rest frames from the kernel's rule

See §9.2. The parity test (§9.5) is what holds it: an imported tube and
a generated one must deform alike, and the first small contribution
must not make the surface jump.

### 17.10 Clips as a pose layer, with a probe

The owner's decision: keep Blender-authored clips, play them through
our own API, and layer deformations additively on the animated pose.
Unity's Animator and Timeline animation tracks are not required. The
animated version becomes the new rest reference, literally: one
indirection in the path resource and no change to any deformer kernel.

Baking at import to a position and a twist per sample keeps playback to
two small kernels over samples. The probe was added after the bake was
written, to have one fact from outside the importer's own arithmetic;
its Blender test also found a bug in the first version of the probe
itself (a bone that one clip does not key was left where the previous
clip put it).

### 17.11 Regions: a choice, values on faces, no state

- Regions are opt-in so that a model with region ids keeps importing
  and simulating as it did.
- Per-region values travel on the faces of their region because neither
  Blender nor glTF has a region domain, and a face attribute is
  something the stock exporter carries. The preflight and the import
  both check that the value is constant over the region.
- The stage carries nothing between frames, so a Timeline scrubbed
  backwards shows the same shapes. That is why there is no gravity or
  velocity: they would be state.
- Normals turn with the piece and are not recomputed, which is exact
  for rigid pieces with uniform scale.

### 17.12 Channels as mesh streams

| | A. Mesh vertex streams | B. Buffers indexed by vertex id |
| --- | --- | --- |
| How | A static stream and a dynamic stream using vertex colour and spare UV sets | Attribute buffers bound to the material and indexed with `SV_VertexID` |
| Shader authoring | Stock Shader Graph nodes; depth and shadow passes work unchanged | A custom shader, or a file-based custom function |
| Capacity | Sixteen components as built | Unlimited, any format |
| Batching | Unaffected | Per-renderer property blocks break the SRP Batcher |

**A** is the contract for authored materials, because an artist can
read a channel with a stock node. Spike S2b confirmed that a
compute-written colour stream behaves like the position stream. **B**
stays for debug views (`ProcGeoAttributeDebug` uses it) and for effects
that outgrow A's capacity.

The design also proposed a per-asset table mapping named channels to
stream components and a Shader Graph sub-graph exposing them by name.
Neither was built: the mapping is declared where it is used and a graph
reads stock nodes. The cost is §12.5's hand agreement between material
and host.

### 17.13 Editor-only import, materials in Unity, no batching

The owner's decisions of 2026-12-08. Editor-only import keeps the
reader and all baking out of player builds. Materials authored in Unity
keep the file free of anything about looks and the project free of a
general glTF importer. Batching several hosts into one dispatch was
ruled out for now; the 0.1 ms per host that S4 found is its price, and
what batching would buy if a scene ever needs hundreds of small models.

### 17.14 Reports, not exceptions

A rejected file makes an asset with its error. A host reports "No
generator is assigned" or the model's error and renders nothing. An
effect or player naming something that is not there is skipped and
says so. One bad component never stops the others. This is the Control
Signals rule (problems are reported, not thrown) carried into authoring,
where the person who sees the problem is often not the person who
caused it.

### 17.15 Skipping is off by default; the catch-up step is zero

A host updates out of view unless **Update When Offscreen** is turned
off, so that nothing that reads a host's buffers (another host, a debug
overlay, a test) finds them stale without having asked for it. The
catch-up step has a time step of zero, so integrated motion does not
jump when a mesh returns, and does not make up the time it missed
either.

## 18. Known limitations

What the code does today. Work that would lift these is in the
[Backlog](Backlog.md). The gap numbers (G1 to G11) are the ones phase 1
gave the framework gaps that imported models expose; the phase plans
use them. G2 to G6, G8 and G9 were closed in phase 1.

| # | Limitation | Consequence |
| --- | --- | --- |
| G1 | **One vertex is a simulation node, a deformation element and a drawn vertex at once**, so models import welded | Hard edges are smoothed, UV seams lost, one material per model. Panelled or textured models look wrong |
| G7 | **Simulation and path deformation exclude each other** | No secondary motion on a skinned model |
| G10 | **Vertex deformers run only inside the path pipeline** | A model without paths can be moved only by the simulation or by regions. The baked fields of a blob cannot displace it |
| G11 | **Paths and regions exclude each other** | Pieces cannot ride on a body that bends: no scales on a tentacle |
| | **Clips need paths, and play two layers at most** | A simulated or region-bound model has no clips |
| | **The frame-blend skin is not Blender's** | The Blender preview and clip playback are approximate (§10.6) |
| | **Recipes only** | No hand-made `.blend` has been through the loop; non-manifold meshes are rejected |
| | **Editor import only**, one model per host, no batching | About 0.1 ms per host; no models loaded at run time |
| | **No Blender materials, no textures from Blender, no shape keys, no curves** | Profile 1 |
| | **A material and its host agree on channel slots by hand** | A graph reading the wrong slot shows the wrong value silently |
| | **No motion vectors** | Temporal effects smear moving imported geometry, as for all ProcGeo geometry |
| | **One machine, one graphics API measured**, in the Editor | The crossover points of §13 will move elsewhere |
| | **The demo scenes have no tests** | A change can break a scene without a test failing |

Designs for G1, G10 and G11 exist and are **not built**: the
[phase 2 plan](Phase2-AttributesThatMoveAndShade.md) (a surface stage
for every model, baked fields, curves as paths, shape keys) and the
[phase 3 plan](Phase3-PiecesAndHandMadeModels.md) (pieces on paths,
hand markup, points and render vertices).

## 19. Sources

How far each statement about Blender and Unity was verified. The
documentation read was for Unity 6000.3; phase 1 was built on
6000.6.9f1, and the project is on 6000.7.0f1 since 2026-12-15, so
re-check anything a spike depends on.

- **The framework**: the code under
  `Unity/Packages/com.sonosthesia.procgeo`, and
  [Reactive Geometry Design](../ReactiveGeometry/Design.md).
- **Blender exporter** (custom attributes, vertex splitting, `extras`,
  skinning, animation, axes): read from the glTF-Blender-IO source,
  then **run** on the installed Blender 5.2.5 with exporter 5.2.42
  (spike S1, `Blender/spikes/s1_export_roundtrip.py`).
  <https://github.com/KhronosGroup/glTF-Blender-IO/tree/main/addons/io_scene_gltf2>
- **Official MCP server**: the repository at tag `v1.0.3`, read,
  installed and smoke-tested headless on 2026-12-08.
  <https://projects.blender.org/lab/blender_mcp>
- **Community MCP server**: repository and README;
  CVE-2026-10688. <https://github.com/ahujasid/mcp-for-blender>
- **Blender versions**: 5.2.5 LTS confirmed from the official download
  server and the installed build. Support dates come from release
  announcements found by search.
- **glTF 2.0**: application-specific attribute semantics, the advice
  against 32-bit unsigned integer vertex attributes, accessors
  referenced from extensions.
  <https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html>
- **glTFast 6.21**: features, changelog, API reference; the fixed
  attribute schema and accessor behaviour were read from its source.
  <https://github.com/Unity-Technologies/com.unity.cloud.gltfast>
- **UnityGLTF 2.25**: schema and plugin API, read from source.
  <https://github.com/KhronosGroup/UnityGLTF>
- **Unity**: scripted importer extension rules and override selection;
  mesh deformation modes and the batched default; vertex streams and
  the attribute list; the Shader Graph Vertex ID node; URP motion
  vectors (the UV set 4 and 5 conventions were read from the URP shader
  source). Unity documents compute writes to mesh vertex buffers
  without limiting them to the position stream; spike S2b confirmed
  colour and UV streams by running.
- **Direct3D 11 writable-buffer limit**:
  <https://learn.microsoft.com/en-us/windows/win32/direct3d11/overviews-direct3d-11-resources-limits>

Not verified anywhere: per-API availability of batched skinning, the
compute-buffer limits Unity applies on Direct3D 12, Vulkan and Metal,
and how many UV sets Shader Graph's UV node exposes.
