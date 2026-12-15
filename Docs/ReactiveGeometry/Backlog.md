# Reactive Geometry - Backlog

Candidate work for `com.sonosthesia.procgeo`, highest priority first.
When an item is taken up it moves into a phase plan
(`PhaseN-Name.md` at the root of this folder) and leaves this file; when
a phase finishes, what it left open is added here.

No phase is in progress. The last work on this package was the rework
after Phase 6 and the additions for the model importer, both of
2026-12-08.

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
| 1 | **Play each of the 16 scenes once**, following [Demos](Demos.md) | That each one opens without errors, moves as described, and that its controls work. No run of these scenes is on record since the rework rewrote their components | Demos, status |
| 2 | Look at the trees | Whether the ring-hull mesh looks right at junctions and tips, at the three presets and for a few seeds. The quality tests that fail (item 1 of §3) measure triangle shape, not appearance | Rework §8 |
| 3 | Look at motion at the limits | Whether clamped simulation (maximum preset) and length-preserving branches look natural or visibly constrained | P2 §5; Rework R4 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| **What the branch-mesh quality thresholds should be** | 13 tests have failed since they were written. Either the mesher improves or the thresholds were set too tight for a ring-hull mesh. Item 1 of §3 needs this answer | Design §15 |
| Whether wall-clock budgets stay as ordinary tests | `BranchPerformanceTests` fails whenever the Editor is slow, which hides real regressions | Design §13 |
| Whether this section's scenes get builders, or are replaced | The Control Signals and Model Importer scenes are generated and tested; these are saved by hand. Builders cost work for 16 scenes, some of which overlap | Demos §1 |
| Whether the Phase 1 to 3 panels are worth keeping | Later scenes use Inspectors only. The panels need controller scripts that live in the scene folders | Design §16.12 |
| Convert `Docs/ModelImporter` to the four-document structure | It extends this package and is where channels, regions and clips are documented | Repository `AGENTS.md` |

## 3. P1: next

| # | Item | Note | From |
| --- | --- | --- | --- |
| 1 | **Settle the 14 failing tests.** 13 in `BranchMeshQualityTests` (mean triangle quality above 0.85, neighbouring area ratio under 4, angle between neighbouring faces under 40 degrees) and `BranchPerformanceTests.Medium` | Until they pass or are changed, every run has to be compared with "the same 14" by hand. Start by listing which presets and which thresholds fail, and by how much. Then either improve the junction patches (`JunctionRemesher`) or set thresholds the construction can meet, with the owner's decision above. **Since the move to Unity 6000.7.0f1 (2026-12-15)** the run gives 12 `BranchMeshQualityTests` failures (the figures moved slightly; `FineRings` now fails at 4.04 against 4) and one new one, `Phase6BranchGraphTests.UnifiedMeshIsClosedAndSupportsFourChildrenPerNode`: two zero-area triangles in the unified mesh. The procgeo code had not changed since that test last passed on 6000.6.9f1, so the version change is the likely cause; not confirmed by running both versions | Design §15; `Unity/AGENTS.md` test table |
| 2 | **Scene tests.** Open each scene, check that the host generates, enter Play Mode for a few frames, check for console errors and that a buffer was written | Nothing notices today when a scene breaks. The Control Signals scene tests are the model | Demos §11 |
| 3 | **Scene builders**, at least for the scenes kept after the decision above | A scene can then be regenerated after a change to a component, and the stale details in [Demos](Demos.md) disappear | Demos §1 |
| 4 | **Record the missing measurements.** Simulation step cost per icosphere frequency; field cost; parametric generation; single-path deformation. Then assert them as budgets | Trees are the only measured part (P6 M7). The gates P1 M9, P2 M5, P3 M6, P4 M6 and P5 M6 asked for baselines and none is recorded. Without them the principle "budgets are tests" holds for one feature | Design §13 |
| 5 | **A scene of this section driven by music**: a tree and a membrane, their deformer and simulation slots routed from a control graph on the demo track | The slots have existed since the rework (R8) and are tested, and no scene here shows them. The showcase of Control Signals has no generated geometry in it | Demos §10; Rework R8 |

## 4. P2: soon

| # | Item | Note | From |
| --- | --- | --- | --- |
| 6 | **Simulation and paths on the same geometry.** A tube that also ripples; a tree whose surface reacts to fields | They exclude each other in the host. The simplest form is the simulation as a displacement on top of the skinned surface, in the vertex stage | Rework R7 "not done"; Design §17 |
| 7 | **A dynamic response for branches**: spring-back and overshoot when a force stops, per branch and scaled by response | The dynamic path mode exists and `DynamicPathWaveDeformer` uses it. No deformer makes a tree answer an impulse | P6 §8.4, status |
| 8 | **More vertex deformers**: noise and spring on the skinned surface | The vertex stage has one deformer. `VertexNoise` and `VertexSpring` were planned in Phase 5 | P5 §9, §10; Design §17 |
| 9 | **Bend branches by rotation** instead of offset plus projection | Stiffness becomes an angle limit per segment, and length is kept by construction. The projection was the cheaper fix | Rework P3 |
| 10 | **Fill the demo gaps**: offset, twist and wave deformers; one deformer on a tube and a tree together; the other tube types | Built and tested, shown nowhere | Demos §10 |
| 11 | **Measure on a second API or machine** | Everything on record is D3D12 on one laptop GPU. Vulkan and a standalone headset are unmeasured, and the limit of 8 writable buffers is a D3D finding | Design §17; P1 §3 (spikes S2, S3) |
| 12 | **Separate the wall-clock tests** from the correctness tests, as an explicit category or with a warm-up and a margin | Follows the decision in §2 | Design §13 |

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

| Fix | From |
| --- | --- |
| Save `Phase6/01_BranchGraphs` once to drop the old class names and the unused `meshSmoothingRadius` | Demos §8 |
| Save the two Phase 5 scenes once to drop `deformationEnabled` | Demos §7 |
| Rename *Noise Target Grid* in `Phase4/03_NoiseDeformation` (it is a torus), or make it a grid | Demos §6 |
| Add a `PathDebugOverlay` to `Phase4/02_KnotAndFrames`, which was meant to show frames | Demos §6 |
| Lower the saved frequency of `Phase2/02_NeighbourPropagation` so that propagation is visible step by step | Demos §4 |
| Bring the `README.md` files in the scene folders up to date, or replace each with a pointer to [Demos](Demos.md) | Demos §1 |
| Add `README` coverage for the Phase 5 and 6 folders, or the same pointer | Demos §1 |
| Unity 6.7 analyzer warnings (UAL0010, UAL0013, about 110 in procgeo): mark each type with static fields `NoAutoStaticsCleanup`, or make it `partial` with `AutoStaticsCleanup`. Warnings only. Also `PlayerSettings.gpuSkinning` in `SkinningCostSpike` (obsolete, use `meshDeformation`) | Move to Unity 6000.7.0f1, 2026-12-15 (`Unity/AGENTS.md`) |
