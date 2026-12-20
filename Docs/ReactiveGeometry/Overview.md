# Reactive Geometry

Reactive Geometry generates procedural structures, keeps them on the
GPU, moves them every frame, and draws them with ordinary URP
materials. It lives in the repository's Unity project, `Unity/`, in the
package `com.sonosthesia.procgeo`, with two bridge packages:
`com.sonosthesia.procgeo.signals`, through which Control Signals drives
it, and `com.sonosthesia.procgeo.channels`, through which its touches
reach Control Channels and, from there, the sound engine. Its demo
scenes are under `Unity/Assets/Scenes/ReactiveGeometry`.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its parts, and where it is going |
| [Design](Design.md) | The architecture, the data, a frame, the reasons for the decisions, how to extend it |
| [Demos](Demos.md) | The demo scenes: how to run them and what each one shows |
| [Backlog](Backlog.md) | Candidate work, by priority, and the checks still owed |
| [Done](Done/) | The plans and logs of finished phases. A log, not a description of the current state |

Neighbouring sections:
[Control Signals](../ControlSignals/Overview.md) owns audio analysis,
Timeline curves, signal graphs and routing, and drives this geometry
through slots. [Model Importer](../ModelImporter/Overview.md) brings
models authored in Blender into the same pipeline.
[XR Interaction](../XRInteraction/Overview.md) owns hands, controllers
and gestures. The original briefs are in [Stubs](../Stubs/) and are not
maintained.

## 1. Purpose

Geometry that reacts to music has to do three things that an ordinary
mesh does not: be generated from parameters instead of modelled, move
continuously under several influences at once, and know enough about its
own structure for those influences to be meaningful ("the tips", "along
the branch", "away from the root").

So a generated structure here is **more than a mesh**. It holds:

- the triangles that draw it;
- its rest shape;
- its connectivity, as a graph that motion can travel along;
- typed attributes that describe it (distance from the root, branch,
  region, curvature, how strongly each part responds);
- the live state of whatever is moving it.

All of it lives on the GPU. Generation, motion and rendering are
separate parts that meet only at those buffers, so a new generator needs
no new solver and a new deformer works on every shape that has the
structure it asks for.

## 2. What the section explores

### 2.1 Generation

| Generator | Produces |
| --- | --- |
| Icosphere | A geodesic sphere, generated on the GPU |
| Parametric surfaces | Plane, sine, saddle, twist, cylinder, torus, Möbius strip |
| Tubes | Line, circle, helix, Lissajous, torus knot, swept along a path with transported frames |
| Branching trees | A tree as one closed surface, from a seeded plan of branches |
| Imported models | Meshes authored in Blender, with paths from bones, regions and clips ([Model Importer](../ModelImporter/Overview.md)) |

Every generator fills the same resource through the same contract. The
host component does not know which one it is running.

### 2.2 Three ways to move

A piece of geometry moves in exactly one of three ways, decided by what
its generator provides:

| Way | For | How |
| --- | --- | --- |
| **Simulation** | Membranes and shells: the icosphere, parametric surfaces, imported blobs | A mass-spring system over the neighbour graph, pushed by **fields**: a pulse travelling along the graph, a direction, noise around a point, impulses and expanding waves |
| **Paths** | Tubes, trees, imported models with bones | The surface is skinned to a set of paths; **deformers** bend, twist, wave, disturb or attract the paths; children follow their parents |
| **Regions** | Imported models made of rigid pieces | Each region moves as one piece |

After the motion, **channel effects** can write per-vertex values that a
material reads: a band of light travelling from root to tip, a tint that
grows with displacement.

**Touch** (since Phase 8) works on simulated geometry. Small spheres,
simulated on the GPU or moved by a script, touch the surface exactly.
Each touch starts a wave over the surface's neighbour graph. Its
deformation pushes the simulation, and its glow reaches the material
through a channel. A wave goes round a fold rather than jumping the
gap, and what it looks like comes from the sphere (size, mass,
softness, colour) and the surface (how fast, how long, how bright)
together.

### 2.3 Structure as data

Attributes are what make one deformer work on many shapes. A wave that
travels "from the root" reads the distance-from-root attribute; a tree,
a tube and an imported coral all provide it. Operators derive new
attributes on the GPU (graph distance from any vertex, remaps,
combinations), and a debug overlay colours the mesh by any of them.

### 2.4 Control from outside

The geometry does not know where its control comes from. Every
simulation parameter and every deformer parameter is a **slot** that a
[Control Signals](../ControlSignals/Overview.md) graph can write, so
the bass can bend a tree and a kick can strike a membrane with no
script joining the two.

Control also goes the other way. Since Phase 9 a touch on a surface
reaches the CPU, read back without waiting and only while some script
listens, and a bridge package writes each one as a stream of Control
Channels, which Virtual Instrument plays as a note shaped by the touch.

### 2.5 Real-time cost as a requirement

Budgets for update time, dispatch count, GPU memory and allocation are
part of what "working" means, and are asserted by tests where they have
been measured.

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph SRC[Sources of geometry]
        ICO[Icosphere]
        PAR[Parametric surfaces and tubes]
        TREE[Branching trees]
        IMP[Imported models]
    end
    RES[(Geometry on the GPU<br/>mesh, topology, attributes)]
    ICO --> RES
    PAR --> RES
    TREE --> RES
    IMP --> RES

    RES --> MOVE{One way to move}
    MOVE --> SIM[Simulation + fields]
    MOVE --> PATH[Paths + deformers]
    MOVE --> REG[Regions]
    SIM --> LIVE[(Live positions<br/>and normals)]
    PATH --> LIVE
    REG --> LIVE
    LIVE --> CH[Channel effects]
    LIVE --> URP[URP materials]
    CH --> URP
    SPH[Spheres and probes] -- strikes --> WAVE[Surface wave]
    LIVE --> SPH
    WAVE -- force --> SIM
    WAVE -- glow --> CH

    CS[Control Signals] -. slots .-> SIM
    CS -. slots .-> PATH
```

One component, `ProceduralMeshRenderer`, owns a piece of geometry. It
holds the generator's settings, builds the resource, picks the way to
move, and runs it each frame in Play Mode. Fields, deformers and effects
are separate components placed in the scene; where a component sits is
where its influence is centred. [Design](Design.md) has the detail.

## 4. Principles

1. **The GPU holds the truth.** Nothing is read back per frame but
   the touch records, asynchronously, never waited for, and only while
   a script listens (since Phase 9).
2. **Generation and motion are independent.** A new shape needs no new
   solver; a new deformer needs no new shape.
3. **Drawing and connectivity are separate.** Triangles are for the
   renderer; a neighbour graph is for motion.
4. **Structures describe themselves** through typed attributes, and a
   consumer that needs a missing attribute fails clearly.
5. **Work is bounded**: fixed steps, capped catch-up, fixed pools, no
   allocation in steady state.
6. **Cost is measured**, and budgets are tests.
7. **Ordinary materials.** The output is a Unity mesh, so stock URP and
   Shader Graph materials, shadows and depth work.
8. **Control arrives through slots**, never through code that names a
   source.

## 5. What has been built

| Phase | What it added | Finished | Log |
| --- | --- | --- | --- |
| 1 | The resource contract, the icosphere, topology on the GPU, validation, the mesh bridge to URP | November 2026 | [Phase 1](Done/Phase1-GeometryGenerators.md) |
| 2 | The mass-spring simulation over the neighbour graph, with bounded steps | November 2026 | [Phase 2](Done/Phase2-DynamicNeighbourSimulation.md) |
| 3 | Attribute operators, graph distance, composable fields, the debug overlay | November 2026 | [Phase 3](Done/Phase3-FieldsOperatorsDebugging.md) |
| 4 | Parametric surfaces and tubes, noise as a field, impulse and wave sources | November 2026 | [Phase 4](Done/Phase4-SurfaceGeneratorsDynamicDeformation.md) |
| 5 | Path deformation: skinning a tube to a path, path and vertex deformers | November 2026 | [Phase 5](Done/Phase5-FundamentalPathDeformation.md) |
| 6 | Branching trees | 2026-12-08, with the rework | [Phase 6](Done/Phase6-BranchingGraphs.md) |
| Rework | A review after Phase 6 and ten steps of changes: one path pipeline for tubes and trees, one host component, self-contained deformers, CPU generators, a new branch mesher, deformers as control slots | 2026-12-08 | [Rework](Done/Rework-AfterPhase6.md) |
| For the model importer | Generators split into their own assembly; channels, regions and clips added to the core | 2026-12-08 | [Model Importer, phase 1](../ModelImporter/Done/Phase1-Foundation.md) |
| 7 | Reliability and music: the failing tests settled, the missing measurements, builders and tests for every scene, procgeo freed of its dependency on Control Signals through a bridge package, and a tree and a membrane driven by the demo track | 2026-12-16 | [Phase 7](Done/Phase7-ReliabilityAndMusic.md) |
| 8 | Contact: spheres simulated on the GPU, with no Unity physics and no readback, that touch a membrane exactly; each touch starts a pulse of deformation that pushes the surface and a spread of glow that reaches the material, both travelling over the surface's neighbour graph; driven probes; four scenes | 2026-12-20 | [Phase 8](Done/Phase8-Contact.md) |
| 9 | Touches seen and heard: the jagged ripples diagnosed and fixed (the wave's footprint and bending, the scenes' shading), a sweep of membrane size and sphere count up to a budget (the sphere cap raised to 1,024), touches read back to the CPU, the bridge `com.sonosthesia.procgeo.channels` to Control Channels, and five scenes, four of which play a note per touch | 2026-12-20 | [Phase 9](Done/Phase9-TouchesSeenAndHeard.md) |

Dates are from the commit history (Phases 1 to 5 between 2026-11-16 and
2026-11-20). The phase documents describe the plans
and what was found; the rework replaced much of what Phases 4 to 6
built, so read them as history.

**How solid it is.** At the end of Phase 9 (2026-12-20, on a Mac with
Metal), 355 of the package's 356 Edit Mode tests pass and its
10 Play Mode tests, with the 6 of its bridge to Control Signals and the
25 of its bridge to Control Channels; the
one failure is a tolerance of the simulation at rest that Metal misses
by a hair, and one tree scene counts one vertex fewer there than on
Windows. Every part has been measured: trees, the simulation and
fields, the parametric surfaces and tubes, single-path deformation, the
surface wave and contact, and since Phase 9 the remedies, the reading
of touches, the bridge's cost per stream and the delay from a touch to
its note, with budgets for time (run on purpose, apart from the
regression run), dispatches, GPU memory and allocation
([Design](Design.md) §13). Contact is checked against a reference
written on the CPU, and a sphere never ends a step inside the surface
in the tests; but contact against dents deeper than the solver now
allows failed when tried, so the solver's limit stays as it is. The
ripples meet a measured target of smoothness; whether they look smooth
is the owner's eye. Smoothness at crowded junctions of a tree is still
below what two-child junctions reach. Every demo scene is opened and
played by a test, which checks that it generates, binds its panel and
moves as intended; the four that sound also have their touches, notes
and pitches counted. Every scene is written by a builder. Nobody but
the agent that tuned them has looked at the built scenes, or listened
to the scenes that sound or the one on the demo track; that check is
the owner's. All of this is in the [Backlog](Backlog.md).

## 6. Direction

The [Backlog](Backlog.md) has the items. No phase is in progress.

**Just done: touches seen and heard.**
[Phase 9](Done/Phase9-TouchesSeenAndHeard.md) (finished 2026-12-20)
took the four subjects the owner set that day. The jagged ripples were
measured before anything was changed: most of the fault was each
strike entering the surface at one vertex or one triangle, then the
mesh's resolution, and for colour the emission clipping at 1. A strike
now spreads over a few rings of the graph, a bending force smooths the
surface, the glow has a soft knee, and each contact scene's camera is
anti-aliased with a neutral tone mapper. A sweep raised the membrane's size and the number of
spheres until the geometry cost 5 ms a frame; the sphere cap rose to
1,024 for it, and the frame rate never fell under 100 frames a second.
A touch now reaches the CPU, two frames after its step, through a small
buffer read back without waiting, and only while a script listens; a
bridge package writes it as a stream of Control Channels; and in four
scenes each touch plays a short percussive note of the sound engine,
shaped by the touch, at a pitch chosen on a scale. From a strike to its
note takes about 60 ms at 60 frames a second, or 77 when notes keep the
spacing of their strikes. Whether it looks and sounds right is for the
owner to say ([Backlog](Backlog.md) §1).

**Before that: contact.** [Phase 8](Done/Phase8-Contact.md) (finished
2026-12-20) made things touch the geometry, the subject the owner set
on 2026-12-16. Small spheres, simulated on the GPU with no use of
Unity's physics, are drawn to a membrane and bounce off it, and probes
moved by a script touch it too. Each touch starts a pulse of
deformation and a spread of glow that travel over the surface itself,
along its neighbour graph, and what they look like comes from the
properties of the sphere and of the surface together.

**Next, if contact goes on:** a press that lasts, the same on
tubes and trees, and the spheres on the fingertips of XR hands
([Backlog](Backlog.md) items 15, 16 and 18); a touch known before it
happens, if the delay to its note is too long (item 19).

The rest, in rough order:

1. **Finish making it trustworthy**: junction patches that start on
   the surface (crowded junctions of a tree still crease), an impulse
   whose strength does not depend on the frame rate, measurements on a
   second graphics API or machine, and the owner's look at every scene.
2. **Show geometry and signals together.** Procgeo's components list
   parameters that a bridge package makes into Control Signals slots,
   and one scene of this section, a tree and a membrane on the demo
   track, shows music moving them ([Demos](Demos.md) §9). The Control
   Signals and Model Importer sections have more such scenes. Next:
   more of the package under music (paths on tubes, regions, the
   simulation with fields), and the scene in the Control Signals
   showcase if the owner wants it.
3. **Let the ways to move combine**: a tube that also ripples, a tree
   that fields act on, branches with a dynamic response.
4. **More structure**: line and point geometry with a procedural draw
   path, other tree generators (L-systems, roots, veins), particle
   networks with spatial neighbours, Voronoi structures.
5. **A richer solver** where a scene needs it: bending and shear,
   constraints, a surface that shapes hold back.

## 7. Scope

**In scope:** generating geometry; the resource and its lifecycle;
topology and attributes; simulation, fields, paths, regions and
channels; spheres that touch the geometry, simulated on the GPU, and
their touches read back to the CPU for other code to hear; drawing
through URP; validation, debugging and measurement; slots through which
the geometry is controlled, and the bridges that carry its touches out.

**Out of scope:** audio capture and analysis, Timeline and curve
authoring, signal graphs and routing (Control Signals); gesture
recognition and XR tracking (XR Interaction); authoring models (Blender
and the Model Importer); per-frame deformation on the CPU; per-frame
readback from the GPU, except the touch records while a script
listens; what a touch sounds like (Virtual Instrument and Sound);
Unity physics.

## 8. When a phase is done

A phase is finished when:

1. Edit Mode and Play Mode tests cover it, and no test that passed
   before fails;
2. topology and numeric output are validated;
3. lifecycle tests leave no GPU buffer registered;
4. nothing is read back from the GPU per frame, except the touch
   records, asynchronously and only while a script listens;
5. what it adds works across generators, not for one;
6. a scene shows it, and that scene is in [Demos](Demos.md);
7. the console is clean of script, shader and validation errors;
8. its sizes are measured and its budgets for update time, dispatches,
   memory and allocation are met and asserted;
9. the documents are updated as the repository's `AGENTS.md` says: the
   plan moves to [Done](Done/), and Design, Demos and Backlog describe
   the new state.
