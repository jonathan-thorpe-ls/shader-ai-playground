# Reactive Geometry - Backlog

Candidate work for `com.sonosthesia.procgeo`, highest priority first.
When an item is taken up it moves into a phase plan
(`PhaseN-Name.md` at the root of this folder) and leaves this file; when
a phase finishes, what it left open is added here.

**Phase 7 is in progress:**
[Phase7-ReliabilityAndMusic.md](Phase7-ReliabilityAndMusic.md), planned
on 2026-12-15, nothing built yet. It took every P1 item, the four
decisions on tests and scenes, P2 item 12 and the scene fixes of §7
(see §3). Before it, the last work on this package was the rework after
Phase 6 and the additions for the model importer, both of 2026-12-08.

The order was proposed when the documents were restructured on
2026-12-13, from the phase logs, the rework log and a reading of the
code and the scenes. The owner has not reviewed it: reorder freely.

Sources: "P1" to "P6" are the phase documents in [Done](Done/) ("P6 M7"
is milestone 7 of Phase 6), "Rework" is
[Done/Rework-AfterPhase6.md](Done/Rework-AfterPhase6.md), "Design" and
"Demos" are the current documents, "Overview 2026-12" is the overview as
it was before the restructure (in the git history).

Work on imported models (materials, more clips, Phase 2 and 3 of the
importer) is planned in [Model Importer](../ModelImporter/Overview.md),
not here.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to take](#2-decisions-to-take)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [Small fixes](#7-small-fixes)

## 1. Checks only the owner can make

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 1 | **Play each of the 16 scenes once**, following [Demos](Demos.md) | That each one opens without errors, moves as described, and that its controls work. No run of these scenes is on record since the rework rewrote their components. Phase 7 adds tests that open and play them; this check is planned after its M8, on the rebuilt scenes (plan §7) | Demos, status |
| 2 | Look at the trees | Whether the ring-hull mesh looks right at junctions and tips, at the three presets and for a few seeds. The quality tests measure triangle shape, not appearance. Planned after Phase 7's M3, which works on the junction patches (plan §7) | Rework §8 |
| 3 | Look at motion at the limits | Whether clamped simulation (maximum preset) and length-preserving branches look natural or visibly constrained | P2 §5; Rework R4 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| **Confirm or change the defaults D1 to D16 of Phase 7** | The planner's defaults (scene name and staging, the parameter interface and adapter, test assemblies, budget values, the mesher time box, how thresholds are set) | [Phase 7](Phase7-ReliabilityAndMusic.md) §2.2 |
| Convert `Docs/ModelImporter` to the four-document structure | It extends this package and is where channels, regions and clips are documented | Repository `AGENTS.md` |

Taken by the owner on 2026-12-15 and recorded in
[Phase 7](Phase7-ReliabilityAndMusic.md) §2.1: the branch-mesh
thresholds (measure, improve the junction patches, then set them to what
the mesher meets); wall-clock budgets (a separate category, out of the
regression run); builders (for all 16 scenes, at their paths); the Phase
1 to 3 panels (kept); and the dependency on Control Signals (removed
from procgeo; a bridge package holds the slots).

## 3. P1: next

| # | Item | Note | From |
| --- | --- | --- | --- |
| # | Item | Note | From |
| --- | --- | --- | --- |
| 0 | **[Phase 7: Reliability and Music](Phase7-ReliabilityAndMusic.md)**, in progress | Took items 1 to 5 of this list (settle the failing tests, scene tests, scene builders, the missing measurements, a scene driven by music) and P2 item 12, on 2026-12-15. Their notes are in the plan, §1 and §4. Nothing built yet | Owner, 2026-12-15 |

No other P1 item.

## 4. P2: soon

| # | Item | Note | From |
| --- | --- | --- | --- |
| 6 | **Simulation and paths on the same geometry.** A tube that also ripples; a tree whose surface reacts to fields | They exclude each other in the host. The simplest form is the simulation as a displacement on top of the skinned surface, in the vertex stage | Rework R7 "not done"; Design §17 |
| 7 | **A dynamic response for branches**: spring-back and overshoot when a force stops, per branch and scaled by response | The dynamic path mode exists and `DynamicPathWaveDeformer` uses it. No deformer makes a tree answer an impulse | P6 §8.4, status |
| 8 | **More vertex deformers**: noise and spring on the skinned surface | The vertex stage has one deformer. `VertexNoise` and `VertexSpring` were planned in Phase 5 | P5 §9, §10; Design §17 |
| 9 | **Bend branches by rotation** instead of offset plus projection | Stiffness becomes an angle limit per segment, and length is kept by construction. The projection was the cheaper fix | Rework P3 |
| 10 | **Fill the demo gaps**: offset, twist and wave deformers; one deformer on a tube and a tree together; the other tube types | Built and tested, shown nowhere | Demos §10 |
| 11 | **Measure on a second API or machine** | Everything on record is D3D12 on one laptop GPU. Vulkan and a standalone headset are unmeasured, and the limit of 8 writable buffers is a D3D finding | Design §17; P1 §3 (spikes S2, S3) |

Item 12 (separate the wall-clock tests) was taken into Phase 7 on
2026-12-15.

## 5. P3: later

### Structure and rendering

| Item | Note | From |
| --- | --- | --- |
| Line and point topology, with a procedural draw path | `TopologyBuilder` and `GeometryResource` reject anything but triangles. Needed for hair, cables, wireframe output and particles | P1 §1.2; Design §17 |
| Paths as line geometry | Evaluated and deferred. Take it up when paths are drawn as lines without tubes, when paths couple beyond parent attachment (springs between siblings, collision), or when field operators should run on path samples | Rework §10 |
| Motion vectors | `PreviousPositions` is allocated and refreshed only on reset. Needed for temporal anti-aliasing and motion blur on moving geometry | P1 §3 (spike S7), §14; Design §12 |
| A secondary-surface mode: fine detail displaced in the vertex shader on top of the simulated mesh | Planned in Phase 1 as a post-phase kernel, and again in Phase 5 | P1 §6; P5 §11 |
| Tube end caps and Catmull-Rom paths through authored points | Tubes are open-ended or closed loops along analytic curves | Overview 2026-12 §9 |

### Solver

| Item | Note | From |
| --- | --- | --- |
| Shear and bending edges | `EdgeType` reserves them; only structural edges are generated. Surfaces fold more easily than cloth or skin would | P2 §2; Design §6.1 |
| Constraints: edge length, pinned vertices, area or volume | A path constraint deformer (`PathConstraint`) was also planned | P2 §2; P5 §9 |
| A position-based solver (XPBD) | Only if stiffness beyond what the explicit solver can hold is needed | P2 §2 |
| Collision with simple shapes | Nothing collides today | Design §17 |
| Graph distance by frontier | The operator relaxes the whole graph a bounded number of times. Fine at the measured sizes | P3 status |
| A sort that copes with high-degree vertices | A vertex with more neighbours than the sort allows fails generation; a radix-sort fallback was noted | P1 §14 |

### Generators

| Item | Note | From |
| --- | --- | --- |
| Other branching generators: L-systems, roots, veins; several roots; loops | One tree generator exists. The path set already allows any parent-first hierarchy | P6 §2; Design §17 |
| Relax the rejection of near-parallel siblings | Such settings fail generation. A junction built for that case would accept more trees | Rework §8 |
| GPU generation where it pays | Only the icosphere is generated on the GPU. Worth it only for geometry regenerated often | Rework P5 |

### Tools

| Item | Note | From |
| --- | --- | --- |
| Attribute recipes as assets, curve remaps, glyphs for vectors | Operators exist; recipes are built in code | P3 §4 |
| GPU picking and a "geometry lab" window | Picking is a CPU search over a snapshot | P3 status; P1 §10 |
| A buffer ownership report in the Editor | `GpuBufferRegistry` has the data; tests use it, no window shows it | Overview 2026-12 §14 |

## 6. P4: ideas

| Idea | From |
| --- | --- |
| A particle network: points with neighbours found through a spatial grid on the GPU, drawn as points and lines | Overview 2026-12 §9 |
| Voronoi structures with stable region identity and shared boundaries | Overview 2026-12 §9 |
| Cell-based (volume) geometry | Overview 2026-12 §3 |
| Interaction as geometry attributes: touch, push, grab and impact weights that XR sources act through | Overview 2026-12 §13; [XR Interaction](../XRInteraction/Overview.md) |
| Diffusion and second-order wave propagation as attribute operators, apart from the spring solver | Overview 2026-12 §10 |
| Level of detail: several resolutions of one structure sharing a path set | |

## 7. Small fixes

The seven fixes to the demo scenes and their `README.md` files listed
here until 2026-12-15 were taken into Phase 7, whose builders make them
(plan, D11). If the owner declines D11, they come back here.

| Fix | From |
| --- | --- |
| Unity 6.7 analyzer warnings (UAL0010, UAL0013, about 110 in procgeo): mark each type with static fields `NoAutoStaticsCleanup`, or make it `partial` with `AutoStaticsCleanup`. Warnings only. Also `PlayerSettings.gpuSkinning` in `SkinningCostSpike` (obsolete, use `meshDeformation`) | Move to Unity 6000.7.0f1, 2026-12-15 (`Unity/AGENTS.md`) |
