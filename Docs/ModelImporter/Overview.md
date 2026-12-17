# Model Importer

The Model Importer brings models authored in Blender into the
[Reactive Geometry](../ReactiveGeometry/Overview.md) pipeline with
their structure intact: the measures, weights, skeleton, pieces and
animation that let music bend, light and break them on the GPU. It
lives in the repository's Unity project, `Unity/`, in the package
`com.sonosthesia.modelimporter`, and in the `Blender/` folder.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its parts, and where it is going |
| [Design](Design.md) | The file format, the Blender tooling, the import, hosting, measurements, the reasons for the decisions, how to extend it |
| [Demos](Demos.md) | The demo scenes: how to build and run them and what each one shows |
| [Backlog](Backlog.md) | Candidate work, by priority, and the checks still owed |
| [Phase 3 plan](Phase3-PiecesAndHandMadeModels.md) | The next plan, written and not started |
| [Done](Done/) | The plans and logs of phases 1 and 2, and the overview as it was before 2026-12-15. A log, not a description of the current state |

Neighbouring sections:
[Reactive Geometry](../ReactiveGeometry/Overview.md) owns the pipeline
an imported model runs in: the simulation, paths, regions, channels and
the component that hosts a piece of geometry.
[Control Signals](../ControlSignals/Overview.md) owns audio analysis,
Timeline curves, signal graphs and routing, and drives imported models
through slots. [Sound](../Sound/Overview.md) and
[XR Interaction](../XRInteraction/Overview.md) do not touch this
section today.

## 1. Purpose

A generated tree knows which vertex is on which branch and how far it
is from the root. That knowledge is what lets a wave travel "from the
root to the tips" and lets a bass note bend the trunk more gently than
the twigs. A mesh modelled by hand, or by an agent, knows nothing of
the kind, and an ordinary import throws away the little it does know.

This section makes a modelling tool a **source of structure** as well
as of shape. A model arrives in Unity already knowing:

- where each point is in its structure (how far from the base, how
  near a tip, which way "along" is);
- how each point should respond (how heavy, how stiff, how sensitive);
- its skeleton, as paths that every existing deformer can drive;
- its pieces, each able to move as a rigid part;
- its animation, as a pose that deformations add to;
- what each of those numbers means: its unit, its range, the kind of
  vector it is.

It then moves, glows and comes apart under the same control signals as
generated geometry, with no code that knows it was imported.

## 2. What the section explores

### 2.1 Blender for what it is good at

Topology, modelling, UVs, rigging, weight painting, animation, and
measures that need a search over the whole mesh: distance along the
surface, connected parts, thickness. Unity computes none of these
cheaply at run time. Baked once, each costs one buffer read per vertex.

### 2.2 One file that carries meaning

A model is one standard glTF binary file under a private extension.
Per-vertex data travels as custom attributes, the skeleton as an
armature, animation as actions, and a small schema says what every
attribute means. The stock Blender exporter writes all of it. The same
file opens in any glTF viewer.

### 2.3 Models as build products

A model is described by a **recipe**: a short, version-controlled
Python module that builds the mesh, annotates it and exports it. The
model file is the recipe's output and is never edited by hand. A
rebuild needs no person and no agent.

### 2.4 An agent in the loop

An agent drives Blender through an MCP server: it runs a recipe step,
looks at a screenshot, reads the validation report, fixes, exports,
then asks Unity to import, run tests and capture the result. Everything
that decides what ends up in the file stays in reviewed code; the agent
only calls it.

### 2.5 Three kinds of model

| Model | Moves by | Example |
| --- | --- | --- |
| A surface with weights | The neighbour simulation and fields, with imported mass and deformation weight | A blob that wobbles when struck |
| A surface with a skeleton | Paths: every path deformer, and animation clips as the pose they add to | A coral that sways, a tentacle that curls |
| A surface in pieces | Regions: each piece a rigid part with its own centre and axis | A shell whose plates lift and fly apart |

A model moves in exactly one of these ways today.

### 2.6 More than position

Per-vertex values other than position (a glow, a tint, a mask) are
**channels**: written on the GPU every frame, or uploaded once, and
read by an ordinary Shader Graph as vertex colour and extra UV sets. A
band of light can run from root to tip in time with the music; plates
can light up as they move.

### 2.7 Cost as a requirement

The pipeline was measured against Unity's own skinned mesh renderer,
and each demo model has an update and memory budget that a test
enforces.

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph AUTH[Authoring]
        AG[Agent or author] -->|MCP or headless| BL[Blender]
        RC[Recipe] --> BL
        BL --> PF{Preflight}
    end
    PF -->|passes| F[(One model file<br/>shape + structure + schema)]
    PF -.->|fails, with the<br/>elements to fix| AG

    F --> IMP[Import in the Unity Editor<br/>checks the file against<br/>what Blender counted]
    IMP --> AS[(Model asset)]
    AS --> HOST[The Reactive Geometry host]

    HOST --> MOVE{One way to move}
    MOVE --> SIM[Simulation + fields]
    MOVE --> PATH[Paths + deformers + clips]
    MOVE --> REG[Regions]
    SIM --> LIVE[(Live geometry on the GPU)]
    PATH --> LIVE
    REG --> LIVE
    LIVE --> CH[Channels]
    LIVE --> MAT[URP materials]
    CH --> MAT

    CS[Control Signals] -. slots .-> PATH
    CS -. slots .-> REG
    CS -. slots .-> CH
    IMP -.->|reimport regenerates<br/>open scenes| HOST
```

The importer's own code ends at the model asset. From there an imported
model is one more generator: the host, the motion stages, the channel
effects and the slots belong to Reactive Geometry, and
[Design](Design.md) says what an imported model needs from each.

## 4. Terms

- **Point**: a Blender vertex. One position, shared by every face
  around it.
- **Render vertex**: a vertex as exported and drawn. One point becomes
  several wherever its faces disagree about a UV, a normal or a
  per-face value.
- **Profile**: the subset of glTF, plus naming rules, that the export
  writes and the importer accepts.
- **Recipe**: the Python module that builds one model.
- **Preflight**: the checks run in Blender before export, with the
  framework's own acceptance rules.
- **Path**: a chain of samples, each a position and a frame, that
  vertices are skinned to. The framework's equivalent of a bone chain.
- **Pose**: the shape of a model's paths while a clip plays; the
  reference that deformers add to.
- **Region**: the triangles that share one region id, moved as a rigid
  piece.
- **Channel**: a per-vertex value other than position, for a material
  to read.

## 5. Principles

1. **An imported model is a generator.** Nothing downstream knows it
   was imported.
2. **One file, standard, no companion.**
3. **Recipes are the source; files are build products.**
4. **Both ends check the same facts**, and a disagreement stops the
   import with a reason.
5. **Meaning travels with the data**: id, unit, range, vector kind.
6. **Nothing is guessed.** What is not declared is an error.
7. **Import is Editor work**; a player holds only the baked asset.
8. **Logic lives in the repository**, not in calls made by an agent.
9. **Problems are reported where the author sees them**: in Blender
   with the elements selected, on the asset, in the Inspector of the
   component that could not do its work.
10. **Cost is measured, and budgets are tests.**

## 6. What has been built

| Phase | What it adds | State | Plan and log |
| --- | --- | --- | --- |
| 1. Foundation | The file format; Blender tooling and recipes; static, skinned, animated and fractured models; channels; performance against a skinned mesh renderer | Done 2026-12-08 | [Phase 1](Done/Phase1-Foundation.md) |
| 2. Attributes that move and shade vertices | Fields baked with Geometry Nodes that drive deformation and looks; curves as paths; shape keys | Done 2026-12-16 | [Phase 2](Done/Phase2-AttributesThatMoveAndShade.md) |
| 3. Pieces and hand-made models | Scattered pieces that ride on a bending body; hand markup as structure; hand-made files; hard edges and UV seams that survive import | **Planned, not started**; builds on phase 2 | [Phase 3 plan](Phase3-PiecesAndHandMadeModels.md) |

Phase 1 left five models (a blob, a tentacle, an animated tentacle, a
coral, a fractured shell), six demo scenes, and a set of additions to
Reactive Geometry that any geometry can use: channels, regions, clips
as a pose, skinned normals, and skipping the update of what no camera
sees.

Phase 2 made the data drive the surface and its look. Fields computed
by Geometry Nodes in Blender (distance along the surface, arrival time,
flow, thickness, sharpness) place deformers that work on any model, a
new surface stage for models without paths, channel effects and
per-pixel looks: a frost that spreads, ripples that follow a bend, fins
that flutter. Paths can be drawn as curves, closed or by the hundred,
with no armature. Shape keys sculpted in Blender are played by signals,
under the skin, and masked by a field so that a shape travels along a
tentacle. It left five more models and three more scenes.

**How solid it is.** The importer has 132 Edit Mode tests, its scenes 3
scene tests, and the Blender package 62 headless tests, all passing when
last run (2026-12-16). The demo scenes are generated by builders. The
first six were checked by hand when built, and none has been played
since the project moved to Unity 6000.7 on 2026-12-15; the three of
phase 2 were rendered from the command line, and two of them are
played from code by a test. Nobody has played those three by hand.
Every model so far was built by a recipe: no hand-made file has been
through the loop, and the interactive MCP bridge has only been
smoke-tested. These are in the
[Backlog](Backlog.md).

## 7. Direction

In rough order; the [Backlog](Backlog.md) has the items.

1. **Let the data drive the surface and its look.** A model's
   attributes shape where its surface moves and how it shines: a front
   of frost that follows the surface, not straight-line space; a shape
   sculpted by hand that travels along a tentacle. Phase 2 did this;
   what it left (veins traced on a surface, normals that follow a shape
   key, a ridge that swells by sharpness) is in the Backlog.
2. **Widen what a model can be made of, and who can make it.** Scales,
   leaves and crystals that ride on a body that bends; models sculpted
   and marked up by a person; hard edges and textures that survive.
   This is phase 3.
3. **Make it trustworthy.** Tests that open and play the scenes, a
   second machine and graphics API, a first real session through the
   interactive bridge.
4. **Let the ways to move combine.** A skinned model that also ripples;
   pieces with weight that fall and collide.
5. **Close the distance between the two tools.** A preview in Blender
   of what Unity will do, models rebuilt from Unity with a slider, an
   agent that looks at the rendered result and edits the recipe.
6. **Models that are instruments.** A model whose structure decides
   not only how it moves to music but what it does when touched, and
   what it sounds like: the long view, and a decision for the owner
   wherever it crosses into another section.

## 8. Scope

**In scope:** the file format and its profile; the Blender package,
recipes, preflight and build; the MCP setup; the Unity reader, bake,
asset and settings class; the demo models and scenes; measurements of
imported models; saying what framework features imported models need.

**Out of scope:** the motion stages, deformers, channel effects and
host themselves (Reactive Geometry, even when this section's phases
add to them); signal graphs, Timeline tracks and routing (Control
Signals); Blender materials, which are authored in Unity; a general
glTF importer (files outside the profile are rejected with a reason);
loading models at run time; per-frame work on the CPU.

## 9. How work is done here

What holds for every phase of this section, on top of the repository's
rules in `AGENTS.md`:

- **Spikes first.** Anything a design infers and has not run is a
  spike, small and throwaway, kept under `Blender/spikes` or as an
  explicit test. Its result goes in the phase's log.
- **A milestone ends with tests, a demo scene and a log entry.** The
  scene is generated by a builder and described in [Demos](Demos.md)
  with manual checks. Build and play the scene: tests alone have missed
  faults that a scene showed at once.
- **Models are built by recipes.** Demo models and test fixtures are
  both outputs of the build script and are never edited by hand.
- **The profile grows by addition.** A new attribute id goes in the
  shared schema file. A change to what the file holds bumps the profile
  number and the importer version.
- **Framework features stay in Reactive Geometry.** The importer
  package holds the reader, the bake and the asset. Every new control
  slot gets a row in the Control Signals manual.
- **Budgets are tests.** Each demo model has an update and a memory
  budget.
- **Counts in the regression suites only go up**, with the same known
  failures as before the work.
- **The documents follow the code**: when a milestone is built,
  [Design](Design.md) and [Demos](Demos.md) are updated then; when a
  phase finishes, its plan moves to [Done](Done/) and the
  [Backlog](Backlog.md) takes what it left open.
