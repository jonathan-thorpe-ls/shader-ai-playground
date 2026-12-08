# Model Importer - Preliminary Design

Proposals for authoring meshes in Blender, driven by an agent through a
Blender MCP server, so that they carry the structural metadata the
[Reactive Geometry framework](../ReactiveGeometry/Overview.md) uses for
real-time deformation, fields and shading, and for loading that data into the
framework's GPU buffers in Unity.

Written 2026-12-08, and revised the same day with the decisions in
[section 12](#12-decisions-and-open-points). **No Unity or Python code
exists yet.** Blender and the MCP server are installed and smoke-tested
(section 6.1); everything else is design. Statements about the framework
come from reading the code in
`ReactiveGeometry/Packages/com.sonosthesia.procgeo`. Statements about Blender
and Unity come from the sources in [section 13](#13-sources), which also says
how far each was verified. Section 11 lists the spikes that turn the
unverified ones into facts.

Terms used throughout:

- **Point**: a Blender vertex. One position, shared by every face around it.
- **Render vertex**: a vertex as exported to glTF and drawn by Unity. One
  point becomes several render vertices wherever its faces disagree about a
  UV, a normal, a colour or a per-face value.
- **Profile**: the restricted subset of glTF, plus naming rules, that our
  exporter writes and our importer accepts.
- **Channel**: a per-vertex value other than position that is computed on the
  GPU each frame for shading (colour, glow strength, a mask).

## 1. Summary

Recommended direction:

1. **Import through the generator contract, not through a Unity `Mesh`.** An
   imported model supplies the same three things a procedural generator does
   (`CpuGeometryData`, optionally `PathSkinningData`, and a
   `GeometryGeneratorSettings` subclass). Topology build, attribute
   operators, deformers, simulation, fields, debug overlays and control slots
   then apply to it without change.
2. **One `.glb` file per model, no companion file.** Per-vertex metadata
   travels as glTF custom attributes, the path hierarchy as an armature, and
   the schema (what each attribute means, its unit and range) as a small JSON
   block in glTF `extras`. The stock Blender exporter can write all of this.
   A companion file becomes worthwhile only for data glTF attributes cannot
   hold (section 5.4).
3. **A narrow reader of our own on the Unity side** rather than a general
   glTF importer, because the data is wanted as raw arrays for GPU upload and
   the exporter's vertex splitting has to be undone using an id we write
   ourselves (section 4.1).
4. **MCP drives the loop; a Python package in `Blender/` holds the logic.**
   The agent uses MCP to run, look and iterate. Everything that decides what
   ends up in the file lives in version-controlled Python that also runs
   headless, so a model can be rebuilt without an agent.
5. **The path pipeline is already a skinned-mesh pipeline.** Blender bone
   chains map onto path sets, and every existing path deformer then drives
   the imported model.
6. **Animation clips become a pose layer.** Clips stay in the file from the
   first version. They are baked at import to per-sample poses and played
   through our own API; the animated pose replaces the rest pose as the
   reference that deformers add to (section 8.5). The first skinned
   milestone uses the skeleton as structure only; clip playback follows.
7. **Colour, glow and similar outputs need one framework addition**: a
   dynamic channel stream on the mesh, written by compute like positions are
   today, readable by Shader Graph as vertex colour and extra UV sets
   (section 8.4).
8. **ProcGeo is split first.** Generators move out of the core assembly
   before any importer code is written, so the importer depends only on the
   manipulation pipeline (section 7.1).

Answers to the two questions in the brief:

- *Skinned-mesh-like deformation with comparable performance, affecting more
  than positions?* Yes in design, to be measured. Per-vertex work is the
  same kind and size as Unity's GPU skinning. The current pipeline costs more
  per object (several dispatches and passes where Unity uses one, batched),
  which matters for crowds and not for a handful of hero objects. Channels
  are an addition to the pipeline, not a different technique. Details in
  section 8.
- *Companion files, or everything in glb/gltf?* Everything needed for the
  first milestones fits in one `.glb` written by the stock exporter. Details
  in section 5.

Blender 5.2.5 LTS and the official MCP server are installed on this machine
(section 6.1).

## 2. Goals and non-goals

Goals:

- Use Blender for what it is good at: topology, modelling, UVs, weight
  painting, rigging, and computing structural measures with Geometry Nodes.
- Carry semantic metadata from Blender into the framework's attribute system
  with its meaning intact (id, domain, format, unit, range).
- Load it once into GPU buffers and deform, simulate and shade it with the
  existing compute pipeline.
- Keep the importer in its own package and assemblies, depending on the
  manipulation pipeline and not on the procedural generators.
- Make the whole loop drivable by an agent: build in Blender, validate,
  export, import in Unity, run tests, look at the result.

Non-goals for now:

- A general glTF importer. Files outside the profile are rejected with a
  reason.
- Runtime topology changes, per-frame readback or per-frame CPU deformation
  (already excluded by the framework).
- Importing Blender materials. Materials are authored in Unity.
- Loading models at runtime. Import happens in the Editor only.
- Batching several models into one set of buffers.
- Playing imported clips through Unity's Animator or Timeline animation
  tracks. Clips play through our own API (section 8.5).
- Hand-modelled `.blend` files, for now. The first models are built by
  recipes; support for annotating hand-made files comes later.

## 3. How an imported model enters the framework

### 3.1 The existing seam

| Framework type | What it is | What the importer supplies |
| --- | --- | --- |
| `CpuGeometryData`, `CpuGeometryGenerator` ([CpuGeometry.cs](../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Generators/CpuGeometry.cs)) | Mesh streams and extra attributes built on the CPU, uploaded straight into a `GeometryResource` | Positions, normals, tangents, UV0, triangles, per-triangle region ids, unique edge count, bounds, extra attributes |
| `PathSkinningData` = `PathSetData` + `SkinBindingData` ([PathSetData.cs](../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Paths/PathSetData.cs)) | A parent-first hierarchy of sampled paths, and a binding of each vertex to four samples | Built from Blender bone chains and vertex weights |
| `GeometryGeneratorSettings` ([GeometryGeneratorSettings.cs](../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Generators/GeometryGeneratorSettings.cs)) | Serialized description held by the host through `[SerializeReference]` | An `ImportedModelGeneratorSettings` that references the imported asset |
| `AttributeSet` | One GPU buffer per attribute descriptor, keyed by an open string id | Imported attributes appear beside the built-in ones |
| `ProceduralMeshRenderer` | The host: generate, build topology, derive attributes, validate, then run the path pipeline or the simulation | Unchanged, apart from the gaps below |

Wrapping a Unity `Mesh` produced by a general importer was considered and
rejected: the framework would still need the raw arrays, the welded topology
and the attribute schema, none of which a `Mesh` holds.

### 3.2 Framework gaps that imported models expose

These are changes to `com.sonosthesia.procgeo`, not to the importer. They are
listed because the importer's milestones depend on them.

| # | Gap | Why imported models hit it | Proposed change |
| --- | --- | --- | --- |
| G1 | A vertex is at once a simulation node, a deformation element and a render vertex. Every generator produces welded meshes | Exported meshes split points at UV seams, hard edges and region borders. Skinning and per-vertex deformers are unaffected (copies of a point move identically), but neighbour simulation, graph distance and face-based normal recomputation stop at every split | Short term: import the welded point mesh (section 4.1). Later: separate points from render vertices in `GeometryResource`, with a gather at publish time |
| G2 | Validation rejects any edge with zero or more than two faces, and degenerate triangles ([Validate.compute](../../ReactiveGeometry/Packages/com.sonosthesia.procgeo/Runtime/Shaders/Resources/ProcGeo/Validate.compute), `TopologyValidator`). The layout needs the exact unique edge count up front | Hand-modelled meshes are often non-manifold | Enforce the same rules in a Blender preflight (section 6.5) so failures surface where they can be fixed. The importer counts edges on the CPU |
| G3 | `CpuGeometryData` accepts only per-vertex `float` and `uint` extras, although `AttributeSet` supports every format and domain | Directions, colours and four-band sensitivities are vectors; region tables are per region | Add vector and non-vertex overloads to the CPU upload |
| G4 | `AttributeDescriptor` has no unit, range or producer, which [Overview section 7](../ReactiveGeometry/Overview.md#7-geometry-attributes-and-metadata) calls for | The file carries them; without a place to keep them the debug view needs a manual range | Extend the descriptor, or keep a side table on the imported asset |
| G5 | The mesh layout is fixed (position and normal; tangent and UV0), and the host creates and assigns its own URP Lit material | No per-vertex value reaches a fragment shader, and an authored material is overwritten | Static-semantics and dynamic-channel streams (section 8.4); a host option to keep the assigned material |
| G6 | The only skin is the path-frame skin, and final normals are always recomputed from faces | Recomputing from faces is wasted work for a skin-only model and creases split meshes | A "skinned normals" mode that keeps the normal the skin stage already produces; later a matrix-palette skin stage (section 8.2) |
| G7 | Simulation and path deformation exclude each other ([Rework R7](../ReactiveGeometry/Rework.md#9-implementation-plan-and-log)) | Skin plus secondary motion is the usual wish for imported characters and plants | Not blocking; noted |
| G8 | The host Inspector's generator menu is a hard-coded list | A settings class in another assembly does not appear | Discover settings types with `TypeCache` |
| G9 | Generators and the manipulation pipeline share one assembly, `Sonosthesia.ProcGeo.Runtime` | The importer cannot reference one without the other | Split first: milestone M0, section 7.1 |

## 4. What to carry from Blender

| Data | Authored in Blender as | Carried in glTF as | Becomes in ProcGeo |
| --- | --- | --- | --- |
| Rest positions, normals, tangents, UV0, triangles | Mesh | `POSITION`, `NORMAL`, `TANGENT`, `TEXCOORD_0`, indices | `CpuGeometryData` streams |
| Point identity | Vertex index, written by our tool | `_POINT_ID`, point attribute | The weld map (section 4.1) |
| Scalar weights and masks: stiffness, mass, deformation weight, sensitivity, tip weight | Float point attributes, or vertex groups painted by hand and converted by our tool | `_NAME`, scalar float | Vertex `Float` attributes |
| Vectors: preferred direction, four-band audio sensitivity, colour | Vector, colour or quaternion-typed point attributes | `_NAME`, VEC3 or VEC4 float | Vertex `Float3` / `Float4` attributes |
| Structural measures: distance from root, distance to tip, local position along a branch, depth | Computed in Blender (section 6.4) | `_NAME`, scalar float | The existing ids (`DistanceFromRoot`, `DistanceToTip`, ...) |
| Region identity | Face attribute, set from material slot, mesh island or selection | `_REGION_ID`, face attribute | Primitive `RegionId`, region count |
| Path hierarchy | Armature bone chains | glTF skin: joint nodes and inverse bind matrices | `PathSetData` |
| Per-sample values: response, radius | Bone custom properties | `extras` on joint nodes | `PathSetData.Responses`, attributes |
| Binding | Vertex groups (automatic weights, weight paint) | `JOINTS_0`, `WEIGHTS_0` | `SkinBindingData` |
| Schema: id, domain, format, interpolation, unit, range, vector kind | Our tool | `extras` on the mesh | Attribute descriptors |
| Expected counts and checksums | Our tool | `extras` on the mesh | Import-time assertions (section 7.4) |

### 4.1 Points and render vertices

This is the detail most likely to cause quiet damage, so it is fixed in the
file format from the first version.

The Blender exporter builds one glTF vertex per unique combination of point
and corner data, so points are duplicated wherever UVs, normals, colours or
any corner- or face-domain custom attribute differ. It also reorders
vertices, and has no option to export the original index. The profile
therefore requires a point attribute, `_POINT_ID`, holding each point's
index. All scalar attributes are exported as 32-bit floats, which hold
integers exactly up to 16,777,216; the preflight rejects larger meshes.

With `_POINT_ID` the importer can always rebuild the welded point mesh. It
offers two modes:

- **Welded (first milestone).** ProcGeo receives one vertex per point.
  Normals are the average of the point's render-vertex normals and UV0 is
  taken from one of them, so hard edges become smooth and UV seams are lost.
  The import report counts both. Suitable for the organic and abstract shapes
  the framework has dealt with so far.
- **Split (after G1).** ProcGeo simulates and deforms points and draws
  render vertices. No re-export is needed, because the file already holds
  both.

Face-domain attributes split vertices along region borders. That is what
gives each triangle a single region id, and the weld map removes the split
again for topology.

### 4.2 Vectors and axes

The exporter converts positions, normals and tangents from Blender's Z-up to
glTF's Y-up, but writes custom vector attributes unconverted. Unity then
needs a further handedness change. The schema therefore tags every vector
attribute with a kind (`direction`, `position` or `data`), and one function
in the importer applies both conversions to the first two kinds. Untagged
vectors are an import error, not a guess.

## 5. File format

### 5.1 Options

| Option | For | Against |
| --- | --- | --- |
| **A. One `.glb`, stock exporter**: custom attributes, armature, `extras` | No exporter code to maintain. Opens in any glTF viewer. Blender's skinning tools apply directly | Everything is float32. Vertices are split and reordered. Custom vectors are not axis-converted. Edge-domain attributes are not exported. Bone tails are not stored. Large tables do not fit in JSON `extras` |
| **B. One `.glb`, stock exporter plus an exporter extension** that adds binary accessors inside a private extension object | Large non-vertex tables in the same file | The exporter's serializer does accept accessors inside extension objects, but there is no documented example and the route uses internal API |
| **C. `.glb` plus a sidecar** (`model.rgeo.json`, `model.rgeo.bin`) written by our Python | Any data, any type, no dependence on exporter internals | Two files to keep in step, in git and in Unity's import dependencies |
| **D. One `.glb` written entirely by our own Python writer** | Full control of vertex order, types and layout; still standard glTF; immune to exporter changes | We maintain a writer, and lose the stock exporter's material, texture and animation export |
| FBX | | Cannot carry arbitrary attributes |
| USD | Carries curves and typed attributes with interpolation natively | A much heavier dependency on both sides; Unity-side maturity not assessed |

### 5.2 Recommendation

Start with **A**. Each of its drawbacks has a workaround already described:
`_POINT_ID` for splitting and order, float ids under 2^24, tagged vectors,
and bone length written as a bone property. Per-edge authored data is the one
thing A cannot express, and nothing in the framework consumes authored edge
data today.

Treat **D** as the fallback if the workarounds accumulate, and decide after
the exporter round-trip spike (S1). Because the Unity reader is ours either
way, switching writers later does not change the Unity side as long as the
profile stays the same.

Pin the Blender and exporter versions and record them in the file, because
option A depends on exporter behaviour that is not a documented contract.

### 5.3 Profile sketch

- One surface mesh object, triangulated in Blender, transforms applied,
  one material slot for the first version.
- Custom attributes: point or face domain, names beginning with `_`. The
  exporter upper-cases them (`_region_id` becomes `_REGION_ID`).
- At most one armature. Deform bones only; each bone has a `length` property.
- Animation: every Blender action is exported as a sampled glTF animation
  from the first version, so clips are kept even though the reader ignores
  them until the clip milestone. The exporter's animation options were not
  part of the research and are added to spike S1.
- `export_attributes`, `export_extras` and Y-up on; shape keys, Draco and
  sparse accessors off for the first version. Applying modifiers on export
  prevents shape-key export, so models that need both bake their modifiers in
  the recipe instead.
- Schema under one `extras` key on the mesh:

```json
"extras": {
  "sonosthesia_rgeo": {
    "profile": 1,
    "blender": "5.2.5", "exporter": "5.2.42",
    "attributes": {
      "_STIFFNESS":  { "id": "BranchStiffness", "format": "Float",
                       "range": [0, 1], "unit": "normalised" },
      "_FLOW":       { "id": "FlowDirection", "format": "Float3",
                       "kind": "direction" },
      "_REGION_ID":  { "id": "RegionId", "domain": "Primitive",
                       "format": "UInt", "interpolation": "Flat" }
    },
    "manifest": { "points": 12480, "triangles": 24956, "edges": 37434,
                  "regions": 12 }
  }
}
```

The list of known attribute ids lives in one JSON file that both the Python
package and a Unity test read, so the Blender names and `AttributeIds` cannot
drift apart unnoticed.

### 5.4 When a companion file is justified

- Large binary tables that are not per-vertex: region adjacency, authored
  per-edge data, volumetric fields such as a signed distance grid.
- Baked caches.

Even then, option B or D keeps one file. Data that describes how Unity should
*use* a model (which deformers, which control routes, which material) does
not belong in the model file at all; it stays in Unity scenes and assets.

## 6. Blender side

### 6.1 MCP server

| | Official Blender Lab `blender_mcp` | Community `mcp-for-blender` (formerly `blender-mcp`) |
| --- | --- | --- |
| Blender | 5.1 or later | 3.0 or later |
| Python execution | `execute_blender_code`, and a background twin that runs in a separate headless Blender | `execute_blender_code` |
| Seeing results | Area and window screenshots, viewport and thumbnail renders | `look` (viewport, camera, multi-angle) |
| Other | Blend-file and object summaries; search of the Python API and manual | Asset search and import, generative-model integrations |
| Concerns | Runs model-written code without guards | No socket authentication; telemetry on by default; published code-injection CVEs; third-party integrations we do not need |

Decided: the **official server on Blender 5.2 LTS** (supported to
July 2028). It has what this work needs and nothing else, and the built-in
API documentation search is useful to an agent writing `bpy` code. Either
server executes arbitrary Python inside Blender with your privileges; the
official add-on calls its own guard a "weak sandbox". Keeping the logic in
the repository (below) keeps what runs reviewable.

Installed on 2026-12-08 (details in [Blender/README.md](../../Blender/README.md)):

- Blender 5.2.5 LTS, unpacked from the official zip after checking its
  SHA-256, under `%LOCALAPPDATA%\Programs\Blender`. winget offers 5.3 and
  the 4.x LTS lines but not 5.2, and the zip needs no administrator rights.
  Its bundled glTF exporter is version 5.2.42.
- The MCP add-on 1.0.3, built from the official repository's `v1.0.3` tag
  and enabled.
- The MCP server, registered for this project in `.mcp.json` and run with
  `uvx` from the same tag, so nothing is installed globally.

The add-on will not open its local socket unless Blender allows online
access. The Start Menu shortcut created for it passes `--online-mode`
instead of changing the stored preference.

Smoke test, run headless: bridge started, server listed its 26 tools, and
`execute_blender_code` created a mesh with a `_stiffness` point attribute and
returned the versions above. The interactive (windowed) bridge has not been
exercised yet; that needs a Claude Code restart to load the server.

### 6.2 Layout of `Blender/`

```text
Blender/
  README.md             Blender version, MCP setup, how to run headless
  sonosthesia_rgeo/     Python package: bpy and numpy only, no MCP dependency
    schema.json         attribute ids, domains, formats, units (shared with Unity)
    attributes.py       fast attribute read/write; vertex group -> attribute
    paths.py            curve -> bone chain; chain rules; bone properties
    measures.py         root and tip distance, branch-local position, regions
    validate.py         preflight with the framework's rules
    export.py           profile-conformant export and manifest
  recipes/              one script per model: build, annotate, validate, export
  tests/                headless checks (blender -b -P ...)
  models/               .blend sources for models with hand work
```

Two rules:

- **MCP calls stay short.** A call imports the package and invokes one
  function. Logic pasted into MCP calls is unreviewable and unrepeatable.
- **Recipes are the source of truth for agent-built models.** The `.blend`
  and `.glb` are build outputs. Hand-modelled or hand-painted models keep
  their `.blend` under `models/` and a recipe that only annotates and exports.

Model files (`.glb`, `.rglb`) and `.blend` should be added to Git LFS in
`.gitattributes`.

### 6.3 Authoring loop

```text
agent --MCP--> Blender: run recipe step, take screenshot, inspect summary
                  |
            validate.py  -- fails --> fix in Blender, repeat
                  |
            export.py  --> ReactiveGeometry/Assets/Models/<name>.rglb
                  |
   Unity reimports --> import report + manifest assertions
                  |
   unity command test run / capture  --> agent reads results, repeats
```

The Unity half uses the CLI workflow already described in
`ReactiveGeometry/AGENTS.md`.

### 6.4 Metadata Blender can compute

| Wanted | Blender mechanism |
| --- | --- |
| Distance from root or from any source set, along edges | Geometry Nodes *Shortest Edge Paths* (total cost output) |
| Regions from connected parts | Geometry Nodes *Mesh Island*; `bpy_extras.mesh_utils.mesh_linked_triangles` |
| Smooth masks from hard selections | Geometry Nodes *Blur Attribute* |
| Transferring attributes from a guide mesh | Geometry Nodes *Sample Nearest Surface* |
| Skin weights | Automatic weights from an armature (bone heat), then weight paint |
| Hand-painted masks | Vertex groups, converted to named attributes by `attributes.py` |
| Nearest-point and ray queries | `mathutils.bvhtree`, `mathutils.kdtree` |
| Bulk attribute IO | `mesh.attributes.new`, `foreach_set` / `foreach_get` with numpy |

Attributes written by a Geometry Nodes modifier should export when modifiers
are applied on export, as long as they exist on the realised evaluated mesh.
That is inferred from the exporter source and is part of spike S1.

These measures overlap with GPU operators the framework already has
(`GraphDistanceOperator`, curvature, boundary weight). Blender-computed
values are also a reference to test those operators against.

### 6.5 Preflight

`validate.py` applies the framework's acceptance rules before export, so the
agent gets the failure in Blender with element indices it can select:

- triangulated; every edge has one or two faces; no loose vertices or edges
  on the surface object; no zero-area or duplicate faces; finite coordinates;
- applied scale and rotation;
- fewer than 2^24 points;
- every profile attribute present, finite and inside its declared range;
- weights normalised; at most four influences per vertex unless the model
  opts into more;
- armature rules from section 8.2;
- a warning, not an error, for very high-valence points (the topology
  builder's per-vertex neighbour sort is quadratic in valence).

## 7. Unity side

### 7.1 Package and assemblies

A new local package, `com.sonosthesia.modelimporter`, beside the existing
ones.

| Assembly | References | Contents |
| --- | --- | --- |
| `Sonosthesia.ModelImporter.Format` (Editor only) | Newtonsoft JSON only | GLB container and accessor reader for the profile; a neutral `ModelDocument` of plain arrays and schema. No ProcGeo types |
| `Sonosthesia.ModelImporter.Runtime` | `Format`, `Sonosthesia.ProcGeo.Runtime` | `ReactiveModelAsset`; adapters to `CpuGeometryData` and `PathSkinningData`; `ImportedModelGeneratorSettings` |
| `Sonosthesia.ModelImporter.Editor` | `Format`, `Runtime` | The scripted importer, the bake from document to asset (welding, binding, clips), its Inspector and the import report |
| `Sonosthesia.ModelImporter.Tests.EditMode` | all of the above | Fixture models, manifest and parity tests |

Channels, the normals mode, the matrix skin stage and the host changes are
framework features and belong in `com.sonosthesia.procgeo`.

Because import is Editor-only, the reader and all baking stay out of player
builds. The runtime assembly holds only the baked asset and the thin adapter
that hands its arrays to the framework.

#### Splitting ProcGeo first (milestone M0)

Generators and the manipulation pipeline share `Sonosthesia.ProcGeo.Runtime`
today. The split happens before any importer code, so the importer never
sees a generator type.

```text
Sonosthesia.ProcGeo.Runtime          core: resource, attributes, topology,
   ^        ^         ^              simulation, fields, paths, scheduling,
   |        |         |              CPU upload, generator contract
   |        |    Sonosthesia.ModelImporter.Runtime
   |   Sonosthesia.ProcGeo.Generators       icosphere, parametric, branches
Sonosthesia.ProcGeo.Runtime.URP             host, authoring components, debug
```

- **The core keeps the name `Sonosthesia.ProcGeo.Runtime`.** Generators move
  out to a new `Sonosthesia.ProcGeo.Generators` assembly in the same package.
  Everything that stays keeps its assembly name, and shader include paths
  and `Resources` paths do not change.
- **What moves:** `IcosphereGenerator`, `IcospherePlan`,
  `ParametricGeometryGenerator`, the whole `Branches` folder, and the three
  concrete settings classes. `IGeometryGenerator`, the
  `GeometryGeneratorSettings` base class and `CpuGeometry.cs` stay: they are
  the contract the importer implements.
- **The one reference from core to generators** is
  `PathSetData.FromBranchPlan`. It becomes a factory beside
  `BranchGraphPlan`.
- **Host.** `ProceduralMeshRenderer` names generator types in its default
  settings and in convenience members (`SetIcosphereSettings`,
  `SetParametricSettings`, `SetBranchSettings`, `Frequency`, `Radius`,
  `BranchPlan`). Call sites switch to `SetGeneratorSettings` and to casting
  `Generator`, so the host knows only the contract. The Inspector's
  generator-specific code moves to a generators editor assembly, and its
  menu is built with `TypeCache` (G8).
- **Serialized data.** The 18 scenes hold 24 managed references that name
  the settings classes with `asm: Sonosthesia.ProcGeo.Runtime` (11
  icosphere, 12 parametric, 1 branch tree). A `MovedFrom` attribute naming
  the old assembly on each class should let them load unchanged. Confirm on
  one scene first; the fallback is the migration recipe used in Rework R7.
- **Common code to extract into the core** while moving things:
  - construction of transported rest frames that matches the resolve kernel.
    The tube generator (`BuildTubeFrames`) and the branch planner
    (`BuildFrame`) each have a private version, and the importer needs the
    same rule (section 8.2);
  - unique-edge and degree counting from a triangle list. Generators know
    their counts analytically; an importer does not.
- **Timing.** The `Branches` folder has uncommitted changes from the Phase 6
  session. The split waits until those land.

### 7.2 Reading the file

A narrow reader of our own is recommended over a general importer:

- the target is `CpuGeometryData` and `PathSkinningData`, not a `Mesh`;
- custom attributes, joint data and `extras` must be read as raw accessors;
- we write the files, so the reader can support exactly the profile (float
  attributes, no compression, no sparse accessors) and reject the rest.

Neither general importer gets custom attributes to us today:

| | Custom `_` attributes | Raw accessor access | Mesh hook |
| --- | --- | --- | --- |
| Unity glTFast 6.21 | Dropped when the JSON is parsed: the primitive schema has a fixed list of semantics | The byte-slice accessor calls are obsolete and valid only during loading; the current typed call returns only accessors glTFast converted itself | Add-on API exists, but with no attribute names to work from |
| UnityGLTF 2.25 | Kept in the parsed schema, never loaded into the mesh | Through its own schema types | Plugin callbacks for nodes, materials, textures and scenes; none for meshes |

Both also concatenate primitives into one mesh with vertex offsets, which
would have to be undone.

GLB is a 12-byte header followed by a JSON chunk and a binary chunk, and
accessor decoding for the profile is a few typed copies (element address is
view offset plus accessor offset plus index times stride). The reader has no
Unity engine dependency beyond the JSON package, so it can be tested without
a graphics device.

With materials authored in Unity, no general glTF importer is needed in the
project at all.

### 7.3 Asset and host integration

- The scripted importer produces a `ReactiveModelAsset` as its main object:
  the welded arrays, the render-vertex arrays and weld map, the attribute
  table with units and ranges, the path set and binding if present, and the
  import report.
- `ImportedModelGeneratorSettings : GeometryGeneratorSettings` references
  that asset. `CreateGenerator` returns a `CpuGeometryGenerator` over the
  asset's arrays; `CreatePathBinding` returns the stored `PathSkinningData`.
- Reimporting a changed model file makes the host regenerate, which closes
  the authoring loop without manual steps.
- File extension: use a private one (working name `.rglb`) for what is
  otherwise a standard GLB. glTFast registers itself as the default importer
  for `.glb` and `.gltf`, and when two importers claim the same default
  extension Unity rejects both. The alternative, an override importer on
  `.glb`, has to be selected per asset (Inspector drop-down or
  `AssetDatabase.SetImporterOverride`). The cost of a private extension is
  that a viewer needs the file renamed to open it.

### 7.4 Checks at import

- The manifest's point, triangle, edge and region counts match what the
  reader produced.
- Every attribute named in the schema exists with the declared type; every
  `_` attribute in the file is named in the schema.
- Weld map consistency: every render vertex has a point, every point has at
  least one render vertex, and render vertices of one point share a position.
- The framework's own GPU validation then runs as for any generator.

## 8. GPU skinning and non-positional outputs

### 8.1 What exists

`PathDeformationPipeline` already does what a skinned mesh renderer does,
with paths in place of bones:

```text
path deformers -> resolve paths (one dispatch per hierarchy depth)
  -> skin vertices to 4 samples -> vertex deformers
  -> compose -> recompute normals -> publish to the mesh's vertex buffer
```

A path sample has a position and an orthonormal frame, which is a rigid
transform. `SkinBindingData` holds four sample indices and weights per vertex
and one rest offset expressed in the blended frame. The difference from
classic linear-blend skinning is that it blends frames and applies one
offset, where linear-blend skinning transforms the vertex by each bone and
blends the results.

### 8.2 Binding models for imported meshes

**Bone chains as paths (recommended first).** A chain of connected bones
becomes one path: the head of the first bone and the tail of every bone are
its samples. A bone with several children ends a path, and each child chain
becomes a path attached at that sample. The bone's roll gives the rest
normal. Per-bone properties give response and radius. The importer then
converts bone weights to sample weights: for each influencing bone, the
vertex is projected onto the bone axis and the weight is shared between the
bone's two end samples; the four largest sample weights are kept and
normalised, and `SkinBindingData.FromRestPose` computes the offset so the
rest pose is reproduced exactly.

Every existing path deformer (bend, twist, wave, noise, turbulence,
attractor, dynamic wave) and its control slots then work on the imported
model, and Blender's pose mode previews roughly what the bones can do.

Constraints the preflight enforces: `PathSetData` wants paths packed parent
first, at least two samples each, with children attached at a parent sample.
A child bone that does not start at its parent's tail gets a bridging sample
at the attachment point. glTF stores only bone heads, so each bone's length
is written as a property.

One rule the importer must follow: **rest frames are built by the resolve
kernel's transport rule, not copied from bone roll.** The pipeline copies
rest frames only while every contribution is zero; as soon as one is not, it
recomputes tangents by central differences and carries the normal along the
path from the first sample. Rest frames built any other way would make the
surface jump on the first non-zero contribution. Bone roll seeds the first
sample's normal; any remaining roll difference along a chain becomes a rest
twist or is dropped with a warning. The binding stores offsets in whatever
rest frames the importer chose, so the rest pose is still exact.

**Matrix-palette skin (not planned).** A second skin kernel doing classic
linear-blend skinning from a buffer of bone matrices, writing the same base
position, normal and tangent buffers. It would reproduce Blender's own
skinning exactly, but path deformers could not layer on it. It stays in
reserve in case the frame-blend skin proves too far from the Blender preview
for some rigs (section 8.5).

**No skin.** A welded imported mesh runs the neighbour simulation and fields
as an icosphere does, with imported attributes as mass, stiffness and
deformation weight.

**Polyline paths (alternative carrier).** For dense, script-generated paths
an armature with hundreds of bones is awkward. The exporter can write a
loose-edge mesh as a line primitive with point attributes, and a
`_SAMPLE_INDEX` attribute restores the order it scrambles. This maps onto
`PathSetData` even more directly but gives up Blender's weighting tools. Kept
as an alternative to evaluate in spike S3.

### 8.3 Performance against a skinned mesh renderer

Nothing below has been measured for imported meshes. The existing
measurement is the branch-tree presets in
[Phase 6 M7](../ReactiveGeometry/Phase6-BranchingGraphs.md): 0.12 to 0.14 ms
CPU per update, 13 to 14 dispatches, no steady-state allocation. GPU time has
not been measured in any phase.

Expected, to be confirmed by spike S4:

| Aspect | Skinned mesh renderer (GPU skinning) | Path pipeline today | Closing the gap |
| --- | --- | --- | --- |
| Per-vertex skin arithmetic | Four weighted matrix transforms | Four weighted frame reads, one orthonormalisation, one offset | Comparable as it is |
| Passes over the vertices | One | Five or more: skin, clear, deformers, compose, normals, publish | A fused skin-and-publish kernel when no vertex deformer is active |
| Normals | Skinned with the position | Recomputed from incident faces, the most expensive pass | Skinned-normals mode (G6) |
| Dispatches per object | One per mesh and per active blend shape; shared across renderers in the batched mode, which is Unity 6's default and applies from three batchable meshes per frame | 6 + hierarchy depth + deformers | Not planned: batching is out of scope for now |
| Skeleton evaluation | CPU transform hierarchy and animation | On the GPU, per path | Already an advantage when motion is procedural |
| Culling | Skips offscreen renderers | Runs every frame | Gate updates on renderer visibility |
| Motion vectors | Provided | Previous positions are reserved, not wired up | Shader Graph's custom motion-vector output, fed with current minus previous position; a separate spike, already noted in the framework overview |

Expectation: on a par for a few to a few tens of objects once the fused path
and skinned normals exist, and behind for crowds, which are not a target.
Unity publishes no skinning benchmarks, so S4 is the only way to know.

Note the compute-kernel limit already met in this project: Direct3D 11 at
feature level 11.0 allows eight writable buffers per kernel, and that is the
safe number to design for. It bounds how much a fused kernel can write.

### 8.4 Channels: colour, glow and other shading inputs

Three tiers, cheapest first. Prefer the lowest tier that can express the
effect.

1. **Static semantics plus uniforms, no compute.** Put static attributes
   (`DistanceFromRoot`, local branch position, a glow mask) in the mesh and
   let the fragment shader compute the effect per pixel from a few control
   values. A glow front travelling from root to tip is
   `smoothstep` of `DistanceFromRoot - speed * time`: free, and sharper than
   the vertex density.
2. **Dynamic channels, computed per vertex.** For values that depend on
   simulation state or on accumulated or propagated state: excitation spread
   over the graph, displacement magnitude, strain, speed.
3. **Textures** baked in Blender, for masks finer than the mesh.

Channel sources, all writing into the same per-vertex channel buffers with
an explicit blend rule, as [Overview section 8](../ReactiveGeometry/Overview.md#8-deformation-fields)
already requires of fields:

- **Vertex effects**: a kernel per vertex reading attributes, controls and
  the skinned pose. Registered and given control slots the way
  `IVertexDeformer` components are.
- **Skinned sample values**: an effect evaluated per path sample (hundreds of
  elements, not hundreds of thousands) and carried to vertices by the same
  skin indices and weights that carry positions. This is the direct answer to
  "skinning that affects more than position": each sample carries a small
  payload beside its frame.
- **Derived values**: by-products of deformation such as offset length.

Getting channels to the rasteriser:

| | A. Mesh vertex streams | B. Buffers indexed by vertex id |
| --- | --- | --- |
| How | Add a static stream (imported semantics, uploaded once) and a dynamic stream (channels, written by compute each frame) using vertex colour and spare UV sets | Bind attribute buffers to the material and index them with `SV_VertexID`, as `ProcGeoAttributeDebug.shader` does now |
| Shader authoring | Stock Shader Graph nodes (Vertex Color, UV); depth and shadow passes work unchanged | Custom shader, or Shader Graph's Vertex ID node with a file-based custom function, since Shader Graph has no buffer property |
| Capacity | Vertex colour plus UV sets 1 to 3, 6 and 7: 24 components shared between static semantics and channels. Unity allows four streams per mesh. URP gives UV sets 4 and 5 motion-vector meanings, so they are left free | Unlimited, any format, no copy for static attributes |
| Batching | Unaffected | Per-renderer property blocks break the SRP Batcher; whether buffers set on the material do is undocumented |
| Ids that must not interpolate | Only correct where a triangle's three vertices agree | Same, unless read per primitive |

Recommendation: **A as the contract for authored materials**, with a
per-asset table that maps named semantics and channels to stream components
and a Shader Graph sub-graph that exposes them by name. Keep B for debug
views and for effects that outgrow A's capacity. Unity documents compute
writes to mesh vertex buffers without limiting them to the position stream,
but says nothing explicit about colour or UV streams, so spike S2b confirms
that a compute-written colour stream behaves like the position stream does
today and that Shader Graph reads every UV set the table assumes.

### 8.5 Animation clips as a pose layer

Decided: Blender-authored clips are kept, played through our own API, and
our deformations layer additively on the animated pose. Timeline animation
tracks are not required.

Today the pipeline has one fixed reference, the rest pose: buffers of rest
positions, distances, tangents, normals and binormals that deformers read
and that the resolve stage starts from. The design adds a **pose**: the same
set of buffers, equal to the rest pose unless a clip is playing. Deformers
and the resolve stage bind the pose where they bind rest today. The skin
binding stays expressed in rest frames and does not change.

```text
clip frames -> blend two frames -> pose positions and twist
            -> rebuild pose frames (one dispatch per depth)
            -> path deformers add to the pose -> resolve -> skin -> ...
```

- **Baking at import.** The exporter samples each action to per-joint keys.
  The importer evaluates the joint hierarchy at a fixed rate and stores, for
  every path sample and frame, a position and a twist about the tangent:
  four floats. A hundred samples at 30 frames per second for ten seconds is
  about half a megabyte. Clip bounds are baked too, for culling.
- **Playback.** One small kernel blends the two neighbouring frames (and two
  clips, for a cross-fade) into pose positions and twist; the pose frames
  are then rebuilt with the resolve stage's own transport rule. Both passes
  run over samples, not vertices.
- **Layering.** Deformers contribute relative to the pose, so "the animated
  version is the new rest reference" holds literally. Length preservation
  uses the pose's segment lengths. Vertex deformers, normals and channels
  are untouched.
- **API.** A clip player component on the host: clip by name, time, speed,
  weight, loop, cross-fade. Time and weight are also control slots, so
  Control Signals can drive or scrub a clip, and Timeline reaches it through
  the existing control-curve tracks.

Limits to accept:

- The frame-blend skin is not Blender's linear-blend skin, so playback
  approximates the Blender preview. It is closest for chain-like rigs
  (tentacles, plants, tails, limbs) and weakest for rigs with many short,
  unconnected bones such as faces.
- Bone scaling changes segment lengths but not cross-sections. Scaled bones
  are reported at import.

Difficulty: moderate and contained. It is one new stage plus the
rest-to-pose indirection in the path pipeline, and it needs the skeleton
import of M2 first. So M2 treats the skeleton as structure only, as you
allowed, and clips follow as their own milestone without a format change.

## 9. Related avenues

- **Regions and cells from Blender.** Fracturing or Voronoi tools in Blender
  can produce cells with stable ids, shared boundaries and per-cell centres.
  That would deliver the regional semantics the framework overview lists as
  a future Voronoi generator, without writing that generator.
- **Shape keys as deformation bases.** Morph targets become sparse delta
  buffers blended by control signals: art-directed deformation alongside
  procedural fields.
- **Curves as line geometry.** Hair, cables and wireframe output need a
  line-backed resource, which [Rework section 10](../ReactiveGeometry/Rework.md#10-r9-evaluation-paths-as-line-topology-geometry)
  names as the trigger to revisit paths as line topology.
- **Baked fields.** Thickness, ambient occlusion, higher-quality curvature,
  multi-source geodesic distance, or a rest-space signed distance volume for
  collision and field sampling.
- **Blender as a test oracle.** Reference values for graph distance and
  curvature to check the GPU operators against.
- **Unity to Blender.** A small writer for the same profile would let
  procedural output (a branch tree) be opened in Blender for inspection, and
  gives the importer a round-trip test with no Blender in the loop.
- **Simulation on skinned models (G7).** The first imported plant or
  creature will ask for it.

## 10. Risks and unknowns

| Risk | Mitigation |
| --- | --- |
| Option A relies on exporter behaviour that is not a documented contract and was read from source, not run | Spike S1; pinned versions recorded in the file; manifest assertions at import; option D as fallback |
| Welded import silently degrades UVs and hard edges | The import report counts affected points; G1 is a planned milestone, not an afterthought |
| Frame-blend skin behaves differently from Blender's own skinning, so the Blender preview and clip playback are only approximate | Parity fixture in M2; a clip fixture in M4; matrix-palette skin held in reserve |
| The exporter facts were read from the exporter's `main` branch (5.4.23); the installed Blender bundles 5.2.42 | S1 runs against the installed version before anything is built on those facts |
| `MovedFrom` may not cover managed references that change assembly | Check one scene at the start of M0; fall back to the R7 migration recipe |
| Agent-written Blender code runs with only a weak guard | Short MCP calls into reviewed package code; online access granted per launch, not stored; no third-party integrations |
| Schema drift between Python and C# | One shared `schema.json`, checked by a Unity test |
| Hand-modelled meshes fail the manifold rules | Preflight with selectable failures; decide later whether the validator needs a permissive mode for imports |

## 11. Spikes and milestones

Spikes first. They are small, and each settles a decision above.

| Spike | Question | Settles |
| --- | --- | --- |
| S0 | Install Blender 5.2 LTS and the official MCP server; run code headless | **Done** (section 6.1). Still to do: one interactive call with a screenshot after restarting Claude Code |
| S1 | Export a small annotated, rigged, animated mesh with the installed exporter and dump the GLB: attribute names and types, `_POINT_ID`, face attribute splits, `extras`, joints, sampled animation, Geometry Nodes attributes | Option A or D; the profile's export settings |
| S2 | Read that GLB in Unity into `CpuGeometryData`, generate through the host, colourise an imported attribute | Sections 7.2 and 7.3 |
| S2b | Add a compute-written colour stream to a generated mesh and read it in Shader Graph | Section 8.4, option A |
| S3 | Bone chain to `PathSetData` and binding on one tentacle; compare with a polyline carrier | Section 8.2 |
| S4 | GPU and CPU time: skinned mesh renderer against the path pipeline at 10k, 100k and 500k vertices, for 1 and 10 objects | Section 8.3 |

Milestones, each ending with tests and a demo scene as the framework's
definition of done requires:

| # | Milestone | Depends on |
| --- | --- | --- |
| M0 | **Split ProcGeo.** Generators assembly, shared code extracted, host and Inspector freed of generator types, scenes load unchanged, all existing tests pass | Phase 6 changes landed |
| M1 | **Static import.** Profile v1, Python package, first recipes, reader, asset, settings, welded mode, import report. An imported blob with stiffness and mass attributes runs the simulation and fields; its attributes show in the debug overlay | M0; G2, G3, G4 |
| M2 | **Path-skinned import.** Bone chains to paths and binding, skeleton as structure only. An imported plant is driven by the existing path deformers and their control slots. Parity test against a procedural tube | G6 (normals mode) |
| M3 | **Channels.** Static and dynamic streams, vertex effects, skinned sample values, a Shader Graph sample with audio-driven glow | G5 |
| M4 | **Clip playback.** Pose layer, import-time clip bake, clip player with control slots; deformers layered on an animated fixture | M2 |
| M5 | **Regions.** Region tables and a fractured-shell fixture | M1 |
| M6 | **Performance.** Fused skin path, visibility gating, budgets for imported presets. No batching | S4 |
| Later | **Points and render vertices** (UV seams, hard edges, several materials), together with support for hand-modelled `.blend` files and a more tolerant preflight | G1 |
| Unscheduled | Matrix-palette skin, morph targets, simulation on skinned models | |

Fixture models, all built by recipes: a welded blob (M1), a tentacle and a
branching coral (M2, M3), an animated tentacle (M4), a fractured shell (M5).

## 12. Decisions and open points

Decided on 2026-12-08:

| # | Question | Decision |
| --- | --- | --- |
| 1 | Animation clips | Keep them. Play them through our own API with deformations layered additively on the animated pose (section 8.5). Timeline animation tracks are not required. The first skinned milestone may use the skeleton as structure only |
| 2 | First kind of model | Organic or abstract shapes that tolerate welded import |
| 3 | Authoring mode | Agent-built recipes first; hand-modelled `.blend` files later |
| 4 | ProcGeo assemblies | Split early and extract shared code (milestone M0) |
| 5 | Runtime loading | No. Editor import only |
| 6 | Blender and MCP server | Blender 5.2 LTS with the official server; installed |
| 7 | Materials | Authored in Unity only |
| 8 | Batching | Not for now |

Still open, none of them blocking:

- **Path carrier.** Armature bone chains are the working assumption; spike
  S3 compares them with polyline objects for dense, script-generated paths.
- **Stock exporter or our own writer.** Decided after S1.
- **File extension.** `.rglb` is a working name.
- **`.mcp.json`.** It is in the repository root and holds no machine-specific
  path. Whether to commit it is your call.
- **Where exported models live** in the Unity project; `Assets/Models` is a
  placeholder.

## 13. Sources

Framework: the code under `ReactiveGeometry/Packages/com.sonosthesia.procgeo`
and the documents in `Docs/ReactiveGeometry`, read on 2026-12-08.

Blender exporter (custom attributes, vertex splitting, `extras`, hooks,
skinning, curves, axes): read from the glTF-Blender-IO source on `main`
(add-on 5.4.23), **not run in Blender**. The installed Blender 5.2.5 bundles
exporter 5.2.42, so spike S1 re-checks these against that version.
<https://github.com/KhronosGroup/glTF-Blender-IO/tree/main/addons/io_scene_gltf2>

Official MCP server: the repository at tag `v1.0.3`, cloned and read, then
installed and smoke-tested headless on 2026-12-08.
<https://projects.blender.org/lab/blender_mcp>

Community MCP server: repository and README.
<https://github.com/ahujasid/mcp-for-blender>; CVE-2026-10688.

Blender versions: 5.2.5 LTS confirmed from the official download server and
the installed build. Support dates come from release announcements found by
search; blender.org itself could not be fetched.

glTF 2.0: application-specific attribute semantics, the advice against
32-bit unsigned integer vertex attributes, and accessors referenced from
extensions. <https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html>

Unity. The documentation read was for Unity 6000.3; the project is on
6000.6, so re-check anything that a spike depends on.

- glTFast 6.21 features, changelog and API reference; the fixed attribute
  schema and accessor behaviour were read from its source.
  <https://docs.unity3d.com/Packages/com.unity.cloud.gltfast@6.21/manual/features.html>,
  <https://github.com/Unity-Technologies/com.unity.cloud.gltfast>
- UnityGLTF 2.25 schema and plugin API, read from source.
  <https://github.com/KhronosGroup/UnityGLTF>
- Scripted importer extension rules and override selection.
  <https://docs.unity.com/en-us/engine/6000.3/manual/assets-and-media/import-assets/scripted-importers>
- Mesh deformation modes and the batched default.
  <https://docs.unity.com/en-us/engine/6000.3/script-reference/unityeditor/playersettings/meshdeformation>
- Vertex streams and attribute list.
  <https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/rendering/vertexattributedescriptor>
- Shader Graph Vertex ID node, and buffers through a custom function (the
  latter from a Unity forum answer).
  <https://docs.unity3d.com/Packages/com.unity.shadergraph@17.3/manual/Vertex-ID-Node.html>
- URP motion vectors; the UV set 4 and 5 conventions were read from the URP
  shader source.
  <https://docs.unity.com/en-us/engine/6000.3/manual/cameras/urp/motion-vectors/shader-support>
- Writable-buffer limit at Direct3D 11 feature level 11.0.
  <https://learn.microsoft.com/en-us/windows/win32/direct3d11/overviews-direct3d-11-resources-limits>

Not verified anywhere: per-API availability of batched skinning, the
compute-buffer limits Unity applies on Direct3D 12, Vulkan and Metal, and
how many UV sets Shader Graph's UV node exposes.
