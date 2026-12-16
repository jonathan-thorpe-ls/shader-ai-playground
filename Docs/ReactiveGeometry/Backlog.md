# Reactive Geometry - Backlog

Candidate work for `com.sonosthesia.procgeo`, highest priority first.
When an item is taken up it moves into a phase plan
(`PhaseN-Name.md` at the root of this folder) and leaves this file; when
a phase finishes, what it left open is added here.

**No phase is in progress.** The last one,
[Phase 7: Reliability and Music](Done/Phase7-ReliabilityAndMusic.md)
(planned 2026-12-15, finished 2026-12-16), took every P1 item, the four
decisions on tests and scenes, P2 item 12 and the scene fixes of §7. It
settled the failing tests, measured every part, gave every scene a
builder and tests, moved the Control Signals slots out of procgeo into
a bridge package, and added a scene driven by the demo track. What it
left open is below, with the source "P7".

The order was proposed when the documents were restructured on
2026-12-13, from the phase logs, the rework log and a reading of the
code and the scenes. The owner has not reviewed it: reorder freely.

Sources: "P1" to "P6" are the phase documents in [Done](Done/) ("P6 M7"
is milestone 7 of Phase 6), "Rework" is
[Done/Rework-AfterPhase6.md](Done/Rework-AfterPhase6.md), "Design" and
"Demos" are the current documents, "Overview 2026-12" is the overview as
it was before the restructure (in the git history).

Work on imported models (materials, more clips, Phase 2 and 3 of the
importer) is planned in the
[Model Importer backlog](../ModelImporter/Backlog.md), not here.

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
| 1 | **Play each of the 17 scenes once**, following [Demos](Demos.md) | That each one opens without errors, moves as described, and that its controls work. Since Phase 7 M6, tests open and play every scene: no error, every host generates with the expected counts, and the geometry moves or stays still as the scene intends ([Demos](Demos.md) §12). No test looks at the result or uses the controls by hand. All 16 scenes are rebuilt (M8, 2026-12-16): this check is due now (plan §7). The seventeenth, `Phase7/01_TreeAndMembraneOnTrack` (M11), needs the demo track; it was seen only in captures while its ranges were tuned: listen to it with the sound on, and say whether the ranges of [Demos](Demos.md) §9 suit the music | Demos, status |
| 2 | Look at the trees | Whether the ring-hull mesh looks right at junctions and tips, at the three presets and for a few seeds. The quality tests measure triangle shape, not appearance. Phase 7 M3 is done: two-child junctions are smooth; junctions with three or more or splayed children still crease ([Design](Design.md) §16.9). Look at both kinds, for example Medium seed 23757 and 142542 (plan §7) | Rework §8 |
| 3 | Look at motion at the limits | Whether clamped simulation (maximum preset) and length-preserving branches look natural or visibly constrained | P2 §5; Rework R4 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| **Confirm or change the defaults D1 to D16 of Phase 7** | The planner's defaults, built as written except for the departures its log records, §9 (scene name and staging, the parameter interface and adapter, test assemblies, budget values, the mesher time box, how thresholds are set, the scene fixes of D11). To undo one, change the code or the builder that applies it | [Phase 7](Done/Phase7-ReliabilityAndMusic.md) §2.2 |
| **The Phase 7 scene in the Control Signals showcase** | `Phase7/01_TreeAndMembraneOnTrack` is built as a Phase 9 scene is (one root, *Stage*, *Playback*, *Content*, a `ShowcaseView`), so the showcase could host it. Adding it changes the showcase's catalogue (`Phase10Showcase`), which belongs to Control Signals | P7 D3 |
| **The allocation tests of the other areas measure nothing** | `GC.GetAllocatedBytesForCurrentThread()` returns 0 in the Editor whatever is allocated, so every "does not allocate" test that uses it passes regardless. Procgeo's tests were moved to a profiler counter in Phase 7 M4, which then found 1.5 KB per frame in the simulation ([Design](Design.md) §13.1). The same call is in tests of Control Signals (`ControlLaneTests`, `ControlRouteGroupTests`, `ControlShapingTests`, `ControlSourceTests`, `DisplaySlotTests`, `PhysicsSlotTests`; invariant 2 rests on `SteadyStateEvaluation_DoesNotAllocate`), XAS, the model importer (`ImportedPerformanceTests`) and the sound probe. Phase 7 may not edit those packages: decide who changes them. `PerformanceProbe.SteadyAllocation` (procgeo tests) shows one way | P7 M4 |

`Docs/ModelImporter` was converted to the four-document structure on
2026-12-15, at the owner's request: channels, regions and clips, as an
imported model meets them, are in its
[Design](../ModelImporter/Design.md).

Taken by the owner on 2026-12-15 and recorded in
[Phase 7](Done/Phase7-ReliabilityAndMusic.md) §2.1: the branch-mesh
thresholds (measure, improve the junction patches, then set them to what
the mesher meets: done in Phase 7 M3); wall-clock budgets (a separate category, out of the
regression run: done in Phase 7 M1); and the dependency on Control
Signals (removed from procgeo; a bridge package holds the slots). The
builders and the Phase 1 to 3 panels, also taken then, are done (Phase 7
M7 and M8: every scene has a builder, and the panels are kept).

## 3. P1: next

None. Phase 7 took items 1 to 5 (settle the failing tests, scene tests,
scene builders, the missing measurements, a scene driven by music) and
did them all. The next phase would start from P2, where items 13 and 14
came out of Phase 7.

## 4. P2: soon

| # | Item | Note | From |
| --- | --- | --- | --- |
| 6 | **Simulation and paths on the same geometry.** A tube that also ripples; a tree whose surface reacts to fields | They exclude each other in the host. The simplest form is the simulation as a displacement on top of the skinned surface, in the vertex stage | Rework R7 "not done"; Design §17 |
| 7 | **A dynamic response for branches**: spring-back and overshoot when a force stops, per branch and scaled by response | The dynamic path mode exists and `DynamicPathWaveDeformer` uses it. No deformer makes a tree answer an impulse | P6 §8.4, status |
| 8 | **More vertex deformers**: noise and spring on the skinned surface | The vertex stage has one deformer. `VertexNoise` and `VertexSpring` were planned in Phase 5 | P5 §9, §10; Design §17 |
| 9 | **Bend branches by rotation** instead of offset plus projection | Stiffness becomes an angle limit per segment, and length is kept by construction. The projection was the cheaper fix | Rework P3 |
| 10 | **Fill the demo gaps**: offset, twist and wave deformers; one deformer on a tube and a tree together; the other tube types | Built and tested, shown nowhere | Demos §11 |
| 13 | **A junction patch that starts on the surface**, not on the convex hull of the rings | At three or more children, or splayed children, the hull spans the open space between the children like a tent; the remesher cannot pull it into the well below without folding it, so vertices stay up to three edge lengths above the surface and neighbouring faces meet at up to about 160°. These cases set the smoothness thresholds, which therefore only guard against regressions. Two things that did not help are recorded ([Design](Design.md) §16.9). Candidates: march the hull vertices down the field in stages with remeshing between, or build the patch from the field (a local polygonisation) and stitch it to the rings. Measure with `BranchMeshQualityReport`; then tighten the thresholds. The M2 and M3 corrections also made generation 6 to 46 % slower ([Design](Design.md) §13.2); a patch that starts on the surface needs fewer remeshing rounds | P7 M3 |
| 14 | **An impulse independent of the frame rate** | An impulse is a force that acts for every fixed step of the frame that records it, so the same impulse is stronger on a frame with two steps than on a frame with one. Apply it in the first step only (a separate impulse buffer, read and cleared by the integrate kernel), or as a velocity change, as `ApplyImpulse` does for the host's own impulses | P7 M6 ([Design](Design.md) §6.2) |
| 11 | **Measure on a second API or machine** | Everything on record is D3D12 on one laptop GPU. Vulkan and a standalone headset are unmeasured, and the limit of 8 writable buffers is a D3D finding | Design §17; P1 §3 (spikes S2, S3) |

Item 12 (separate the wall-clock tests) was taken into Phase 7 on
2026-12-15 and done in its M1 ([Design](Design.md) §13.1).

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
here until 2026-12-15 are made by the Phase 7 builders (M7, M8; plan
D11, a planner default the owner has not confirmed: to undo one, change
its builder).

| Fix | From |
| --- | --- |
| **Stiffness ranges above what the host accepts** in two Control Signals scenes. The host clamps stiffness to 0 to 240 (`SetRuntimeSimulationControls`). P7 (`07_ProcGeoMembrane`) maps arousal to 120 to 540, so it sits on 240 whenever arousal is above −0.43 (on Anubis, the whole of 48 s to 78 s); Phase 7 M11 found this and gave its own scene 40 to 240. `XasProceduralMesh` drives stiffness from an envelope; its range was not checked. The builders are Control Signals': the owner decides who changes them | P7 M11 |
| Unity 6.7 analyzer warnings (UAL0010, UAL0013, about 110 in procgeo): mark each type with static fields `NoAutoStaticsCleanup`, or make it `partial` with `AutoStaticsCleanup`. Warnings only. Also `PlayerSettings.gpuSkinning` in `SkinningCostSpike` (obsolete, use `meshDeformation`) | Move to Unity 6000.7.0f1, 2026-12-15 (`Unity/AGENTS.md`) |
