# Reactive Geometry - Backlog

Candidate work for `com.sonosthesia.procgeo`, highest priority first.
When an item is taken up it moves into a phase plan
(`PhaseN-Name.md` at the root of this folder) and leaves this file; when
a phase finishes, what it left open is added here.

No phase is in progress.

The last finished phase,
[Phase 9: Touches Seen and Heard](Done/Phase9-TouchesSeenAndHeard.md)
(planned 2026-12-20 at the owner's request, its decisions confirmed by
the owner the same day, built and finished on 2026-12-20; summary at
the top of its §9). It found why the ripples of a touched membrane
were jagged and fixed it (the wave's footprint and bending, the
shading of the contact scenes), measured how many spheres and how fine
a mesh fit a budget (the capacity sweep), reads touches back to the
CPU in procgeo, bridges them to Control Channels in
`com.sonosthesia.procgeo.channels`, and plays a note per touch in four
scenes through Virtual Instrument's gesture map. It took item 17
(contacts that other code can hear). What it left open, deferred or
unverified is marked below with the source "P9".

Before it,
[Phase 8: Contact](Done/Phase8-Contact.md) (planned 2026-12-16, built
and finished on 2026-12-20 at the owner's request, its defaults D1 to
D21 taken as written and unconfirmed; summary at the top of its §9,
hand-over at its §9.13). Spheres simulated on the GPU touch a
membrane; each touch starts a pulse of deformation and a spread of
glow that travel over the surface's neighbour graph. The owner chose
the subject and took its main decisions in discussion on 2026-12-16
(plan §2.1). What it took from this file is gone from it; what it
deliberately left for later, and what it found, is marked below with
the source "P8".

Before it,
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
The owner set the subject of Phase 8 directly on 2026-12-16; it was
not the top of this list.

Sources: "P1" to "P7" are the phase documents in [Done](Done/) ("P6 M7"
is milestone 7 of Phase 6), "P8 M9" is milestone 9 of
[Phase 8](Done/Phase8-Contact.md), "P9 M13" milestone 13 of
[Phase 9](Done/Phase9-TouchesSeenAndHeard.md), "Rework" is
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
| 1 | **Play each of the 26 scenes once**, following [Demos](Demos.md) | That each one opens without errors, moves as described, and that its controls work. Since Phase 7 M6, tests open and play every scene: no error, every host generates with the expected counts, and the geometry moves or stays still as the scene intends ([Demos](Demos.md) §14). No test looks at the result or uses the controls by hand. All 16 scenes are rebuilt (M8, 2026-12-16): this check is due now (plan §7). The seventeenth, `Phase7/01_TreeAndMembraneOnTrack` (M11), needs the demo track; it was seen only in captures while its ranges were tuned: listen to it with the sound on, and say whether the ranges of [Demos](Demos.md) §9 suit the music. The four of Phase 8 (contact, [Demos](Demos.md) §10, 2026-12-20) were tuned from captures by the agent: whether a touch reads as a touch, and whether the three surfaces and three spheres of `02_TouchProperties` differ enough, is [Phase 8](Done/Phase8-Contact.md)'s check 3 (§7) | Demos, status; P8 M9 |
| 2 | Look at the trees | Whether the ring-hull mesh looks right at junctions and tips, at the three presets and for a few seeds. The quality tests measure triangle shape, not appearance. Phase 7 M3 is done: two-child junctions are smooth; junctions with three or more or splayed children still crease ([Design](Design.md) §16.9). Look at both kinds, for example Medium seed 23757 and 142542 (plan §7) | Rework §8 |
| 4 | **Look at the ripples** ([Phase 9](Done/Phase9-TouchesSeenAndHeard.md) §7 check 4, due since its M6, 2026-12-20) | `Phase9/01_ShadingBench`, left against right, and the four Phase 8 scenes, rebuilt with the remedies ([Design](Design.md) §16.14): are the ripples smooth in their lighting and in their colour. The measures say the fields meet the target; only the eye says the fault is gone. Also: (a) the dents still have flat bottoms where the solver's limits stop them (C3: a shape, not a roughness); (b) the remedied pulse is a little wider and softer (its error against the finest mesh rose from about 0.08 to 0.12 of its peak); (c) at a display faster than the 60 Hz step, frames with no step repeat the mesh (C11: say whether the motion stutters; R7 would fix it); (d) the Möbius strip's shading turns at its join; (e) whether MSAA may be turned on in the shared pipeline asset (the scenes use SMAA on their cameras meanwhile) | P9 M1, M6 |
| 5 | **Listen to the three scenes that sound** ([Phase 9](Done/Phase9-TouchesSeenAndHeard.md) §7 check 5, due since its M11, 2026-12-20; its hand-over note §9.14) | `Phase9/03_TouchPropertiesHeard`, `02_SwarmChimes`, `04_ProbePad`, and since M12 `05_DenseSwarm` ([Demos](Demos.md) §11): whether a touch sounds like that touch (heavy against light, hard against soft, small against large); in `04_ProbePad`, whether the notes sit on the beat, which time rule is right (**T**), how the pitch rules and strides sound, and whether the delay from a strike seen to its note heard is acceptable: measured at M13 ([Design](Design.md) §6.6, *Touches in time*), about 60 ms at 60 frames a second and 35 at 120 under *Soonest*, 77 and 67 under *Aligned*, plus the audio device's own latency. If it is not acceptable, a touch known before it happens is the next step (§4, item 19). The tests measure the gestures and the notes, not the sound | P9 M11, M13 |
| 6 | **Read the frontier** ([Phase 9](Done/Phase9-TouchesSeenAndHeard.md) §7 check 3) | Whether the sizes the capacity sweep reached are the sizes wanted ([Design](Design.md) §13.6: with the remedies and the touches read, 1,024 spheres up to 20,480 triangles, 424 at 128,000; the frame rate never broke), and whether the cap that broke first should be lifted by more work (§5, "A broad phase") | P9 M4, M12 |
| 3 | Look at motion at the limits | Whether clamped simulation (maximum preset) and length-preserving branches look natural or visibly constrained | P2 §5; Rework R4 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| **Confirm or change the defaults D1 to D21 of Phase 8** | The planner's defaults, built as written except where its log says (§9, summary). Two shape what a touch looks like most: the wave pushes the spring solver as a force and is not an offset added after it (D3), and a strike enters the wave at the three vertices of the triangle touched, over a short contact time, with nothing measured in a straight line (D4). D19 (what happens if a spike fails) was never needed: both spikes passed | [Phase 8](Done/Phase8-Contact.md) §2.2 |
| **Whether the cost of contact and of reading touches suits the target hardware** | The reference frame (frequency 16, 64 spheres, the wave, the glow, the sphere mesh) adds 0.108 ms on an Apple M3 Pro at Phase 8, 0.123 ms with Phase 9's touch record; with the remedies and a listener on the touches 0.313 ms, of which the listener about 0.15 ms, an upper bound measured with a wait each frame ([Design](Design.md) §13.5). The bridge adds about 0.5 µs a stream a frame. Nothing is measured on a headset (item 11). [Phase 9](Done/Phase9-TouchesSeenAndHeard.md)'s §7 check 6 asks the same | [Phase 8](Done/Phase8-Contact.md) §7 check 4; P9 M13 |
| **Whether the scale adapter belongs in a package** | `TouchScaleFromPitchSet` fills a pitch source's scale from a pitch set of Virtual Instrument Phase 2. It lives in the scenes' assembly (`Sonosthesia.ReactiveGeometry.Demos.Touch`), because the bridge may refer to procgeo and the channels core only and the instrument refers to neither (plan D18). Any scene of another section that wants a touch on a scale copies it. A home in a package would be a package on both the bridge and the instrument, or a dependency the owner adds to one of them ([Design](Design.md) §6.6) | P9 D18, M11 |
| **The choices Phase 9 made while building** | Its decisions D1 to D25 were confirmed before it was built; these were made by the agent and are open: the three patches and the mapping's ranges (tuned to measurable differences, not by ear); the order of a surface's sets and probes, now the hierarchy's (a change to procgeo's behaviour: a scene's spheres may start elsewhere; [Design](Design.md) §6.5); *Aligned*'s delay, 0.05 s, longer than the age of a touch at 60 frames a second by about a frame; `04_ProbePad`'s beat (0.5 s, eight points struck out of order) and its membrane's softer wave; `05_DenseSwarm`'s impulse threshold of 0.1 (about fifteen notes a second of some 530 touches) | P9 M9, M11, M12 |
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

| # | Item | Note | From |
| --- | --- | --- | --- |
| | No phase is planned. Phase 9 took this row's plan and finished it on 2026-12-20 | | |

The nearest candidates are the P2 items below, and among them the
contact items 15, 16 and 18, and item 19 if the owner finds the delay
from a touch to its note too long (§1 check 5).

Phase 9 took item 17 (contacts that other code can hear) and did it,
with option (a): an asynchronous readback, only while a script listens
([Design](Design.md) §6.5, §16.15).

Phase 8 took the P4 idea "Diffusion and second-order wave
propagation", the part of P3 "Collision with simple shapes" where
shapes collide with the surface, and the touch and impact part of P4
"Interaction as geometry attributes", and did them. Phase 7 took items 1 to 5 (settle the failing tests, scene tests,
scene builders, the missing measurements, a scene driven by music) and
did them all.

## 4. P2: soon

| # | Item | Note | From |
| --- | --- | --- | --- |
| 6 | **Simulation and paths on the same geometry.** A tube that also ripples; a tree whose surface reacts to fields | They exclude each other in the host. The simplest form is the simulation as a displacement on top of the skinned surface, in the vertex stage. The surface wave of Phase 8 gives a second form: its deformation layer as an offset along the normal of the skinned surface (item 16, layer b) | Rework R7 "not done"; Design §17 |
| 7 | **A dynamic response for branches**: spring-back and overshoot when a force stops, per branch and scaled by response | The dynamic path mode exists and `DynamicPathWaveDeformer` uses it. No deformer makes a tree answer an impulse. A touch is the natural source of one (item 16, layer c) | P6 §8.4, status |
| 8 | **More vertex deformers**: noise and spring on the skinned surface | The vertex stage has one deformer. `VertexNoise` and `VertexSpring` were planned in Phase 5 | P5 §9, §10; Design §17 |
| 9 | **Bend branches by rotation** instead of offset plus projection | Stiffness becomes an angle limit per segment, and length is kept by construction. The projection was the cheaper fix | Rework P3 |
| 10 | **Fill the demo gaps**: offset, twist and wave deformers; one deformer on a tube and a tree together; the other tube types | Built and tested, shown nowhere | Demos §13 |
| 13 | **A junction patch that starts on the surface**, not on the convex hull of the rings | At three or more children, or splayed children, the hull spans the open space between the children like a tent; the remesher cannot pull it into the well below without folding it, so vertices stay up to three edge lengths above the surface and neighbouring faces meet at up to about 160°. These cases set the smoothness thresholds, which therefore only guard against regressions. Two things that did not help are recorded ([Design](Design.md) §16.9). Candidates: march the hull vertices down the field in stages with remeshing between, or build the patch from the field (a local polygonisation) and stitch it to the rings. Measure with `BranchMeshQualityReport`; then tighten the thresholds. The M2 and M3 corrections also made generation 6 to 46 % slower ([Design](Design.md) §13.2); a patch that starts on the surface needs fewer remeshing rounds | P7 M3 |
| 14 | **An impulse independent of the frame rate** | An impulse is a force that acts for every fixed step of the frame that records it, so the same impulse is stronger on a frame with two steps than on a frame with one. Apply it in the first step only (a separate impulse buffer, read and cleared by the integrate kernel), or as a velocity change, as `ApplyImpulse` does for the host's own impulses. Phase 8 does not take this (its D20): a strike enters the surface wave inside a fixed step, and contact does not use the impulse field | P7 M6 ([Design](Design.md) §6.2) |
| 11 | **Measure on a second API or machine** | Everything on record until 2026-12-18 is D3D12 on one laptop GPU; Phase 8 runs on Metal on an Apple silicon Mac (its §4.1), where two old tests fail (§7) and the shaders needed a single return per function. Vulkan and a standalone headset are unmeasured, and the limit of 8 writable buffers is a D3D finding. Phase 8 adds two things to check there: the atomic minimum its contact search uses, and the cost of testing every triangle against every sphere on a mobile GPU. Phase 9 adds the age of a touch at delivery in a player (measured in the Editor only: two frames at 60 and 120 frames a second; no player was built for a scene that sounds) and the cost of the readback where a wait is not needed to deliver it | Design §17; P1 §3 (spikes S2, S3); P8; P9 M13 |

Item 12 (separate the wall-clock tests) was taken into Phase 7 on
2026-12-15 and done in its M1 ([Design](Design.md) §13.1).

### Contact, after Phase 8

What [Phase 8](Done/Phase8-Contact.md) left on purpose, with enough of the
thinking to start from. The owner asked for this detail on 2026-12-16.
Nothing here is decided; the order is the planner's. Phase 8 is built
so that none of it needs a redesign: contact reads its positions from
whatever buffer it is given, strikes are records that any stage can
gather, and a probe is a sphere on a transform.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 15 | **A press that lasts** | Phase 8 answers the moment of a touch. A fingertip also rests and pushes. Three parts. (1) The surface yields: a force on the solver's vertices that are inside a sphere, pushing them out along the line from the sphere's centre, against live positions. It is a gather per vertex over the spheres, so a sphere that covers many triangles needs no list of contacts. (2) The life cycle gains outputs while a touch is held and when it ends: glow fed into the glow layer for as long as the sphere stays, by its depth, and a second, smaller pulse at the release. (3) A free sphere that comes to rest then sinks into a soft membrane instead of sitting on it. Phase 8 keeps the states (clear, in contact, resting; a probe held in the surface is in contact) and acts only on the first strike. What it learned: the solver's soft inward limit holds a lasting moderate push near half its value, and contact failed against deeper, faster dents when that limit was softened (§5, Contact): both come before a surface that yields | P8, owner 2026-12-16 ("strike in this phase, press later"); P8 M9 |
| 16 | **Contact on tubes and trees** | See the discussion under this table | P8, owner 2026-12-16 |
| 19 | **A touch known before it happens** | A touch reaches the CPU two frames after its step (about 34 ms at 60 frames a second, 17 at 120), and a note then follows a frame and the engine's lead later ([Design](Design.md) §6.6, *Touches in time*). For a driven probe the CPU knows where the probe will be: a record written a few steps early from a prediction against the rest surface (option (b) of the old item 17), or a strike found a step ahead on the GPU, would let a note start on time. Only if the owner finds the delay too long (§1 check 5) | P9 §5.4, M13 |
| 20 | **Touches drive Control Signals** | A `surfaceTouch` channel can already reach Control Signals through the channels' bridge (`com.sonosthesia.channels.signals`: *Channel Signals*, *Stream Signals*), with no new code; no scene or test shows it. A scene where touches light or move something through a graph would show the second listener item 17 named | P9 (item 17) |
| 18 | **Spheres on XR fingertips** | A `ContactProbe` on a tracked transform is all procgeo needs; tracking belongs to [XR Interaction](../XRInteraction/Overview.md). That section's overview (§4) puts spatial queries in its own adapter; with Phase 8 the query of a sphere against a surface is procgeo's, on the GPU, and that document needs a line saying so when XR work starts (Phase 8 does not edit it). It will want the press (item 15), a smoothed velocity (a tracked point is noisy, and the impulse of a strike is mass times speed), and probably capsules for the segments of a finger (§5) | P8, owner 2026-12-16 |

**Item 16, tubes and trees: approaches.** Phase 8 covers geometry that
the spring solver moves. A tube or a tree is skinned to paths and has
no solver, so both halves of contact need another answer.

*Finding the contact.* The search of Phase 8 needs only a buffer of
positions and the triangles. On path geometry that buffer is the
skinned surface, written once per frame by the path stage, so spheres
would step once per frame against it (with a bounded step), not on the
solver's fixed steps. Two things are missing. The first is the
surface's own velocity at the point touched: none is on record
(`PreviousPositions` is refreshed only on reset; see "Motion vectors"
in §5), so until then the strength of a strike can use the sphere's
speed alone, which is wrong on a branch that swings into a sphere. The
second is cost: a large tree has 27,000 triangles. A tree offers a
cheaper first pass than a grid: its path samples are a few hundred
capsules and each vertex knows its branch, so a sphere can be tested
against the capsules and then against the triangles of the nearest
branches only.

*The response.* Three layers, which can be combined:

| Layer | What happens | Needs |
| --- | --- | --- |
| a. Glow on the skin | The surface wave runs on the skin's neighbour graph (a tree is one closed surface, so the glow crosses junctions with no extra work) and its glow layer goes to a channel, as in Phase 8 | The wave stage called by the host once per frame, with sub-steps, where there is no solver. The cheapest first step |
| b. A ripple of the skin | A vertex deformer offsets the skinned surface along its normal by the wave's deformation layer, beside `VertexNormalOffsetDeformer` | Layer a. This is also the simplest form of item 6 |
| c. The path answers | The strike is passed to the path under the triangle touched, and the branch bends and springs back. The owner suggested this on 2026-12-16 | See below. This is item 7 with a source |

*Layer c in more detail.* The vertices of the triangle touched carry
skin indices and weights, which name path samples. A path deformer
holds an offset and a rate per sample. In its kernel each sample
gathers the strikes that name it, as the wave gathers strikes by
vertex, so nothing is scattered and the order is fixed. The offset
then travels along the chain of samples as a damped wave in one
dimension, towards the tip and towards the root. Children follow their
parents as they do today. The response attribute and the radius scale
it, so a thin tip moves more than a trunk, and the existing projection
keeps each branch at its length. The direction of the push is the
contact normal, and its size the sphere's momentum. The dynamic path
mode and `DynamicPathWaveDeformer` are where to start.

Together: a heavy sphere bends the branch (c), every sphere ripples
the bark (b) and lights it (a), all from one strike record.

*Open questions.* How a bend crosses a junction (from a child's first
sample into its parent's sample, and with what loss). Whether a sphere
should bounce off a branch that has no velocity on record. Whether
contact against a pose that changes per frame, not per step, is exact
enough at low frame rates. Region geometry (rigid pieces) is a fourth
case: a struck piece would move as a whole (§5).

*A suggested order:* a, then c, then b.

## 5. P3: later

### Structure and rendering

| Item | Note | From |
| --- | --- | --- |
| Meshes that carry their pulses (Phase 9 R3, not built) | The mesh's resolution was the second source of the jagged ripples (C1: 77 to 93 % of the displacement's distance to the target before the remedies, [Design](Design.md) §16.14). The footprint and bending met the target without it, so the scenes keep their meshes. If the owner's eye (§1 check 4) wants more: raise the membranes until the narrowest pulse is four edges wide, make the contact time's floor (two edges) a setting, and have `SurfaceWave` say when a mesh is too coarse for its settings. The capacity sweep prices it: at frequency 32 the swarm keeps 1,024 spheres within 5 ms ([Design](Design.md) §13.6) | P9 M1, M5 |
| Motion between steps (Phase 9 R7, not built) | On a frame with no step the host would publish positions advanced by their velocity for the time since the last step, and the sphere mesh likewise, so a display faster than the step does not repeat the mesh. Only if the owner sees the stutter (§1 check 4 c); it changes Phase 8's D10 and adds a dispatch on frames that do not step | P9 M1 (C11) |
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
| The surface held back by simple shapes | Phase 8 makes spheres collide with the surface: they bounce, and the surface is not pushed aside. A surface that a shape holds back or dents is the press (item 15) | Design §17; P8 |
| Graph distance by frontier | The operator relaxes the whole graph a bounded number of times. Fine at the measured sizes | P3 status |
| A sort that copes with high-degree vertices | A vertex with more neighbours than the sort allows fails generation; a radix-sort fallback was noted | P1 §14 |

### Contact

Smaller follow-ups to [Phase 8](Done/Phase8-Contact.md). The larger ones are
items 15 to 18.

| Item | Note | From |
| --- | --- | --- |
| A broad phase for many spheres or large meshes | Phase 8 tests every triangle against every sphere, and the wave reads every strike record at every vertex. Measured at Phase 8 M10 ([Design](Design.md) §13.5): 256 spheres on 20,480 triangles add 0.68 ms to a frame. Phase 9's capacity sweep (Design §13.6) raised the sphere cap to 1,024 and found the 5 ms of geometry reached at 968 spheres on 40,500 triangles, 624 on 81,920 and about 456 on 128,000; with the remedies and the touches read (M12), at 896, 584 and 424; the frame rate never broke (a player renders 1,024 spheres on 128,000 triangles at about 245 frames a second). The cost is the product of spheres and triangles (about 85 % of the frame at the finest frontier), but the sweep cannot tell contact's part from the wave's: on the icosphere the triangles are twice the vertices. First, a profile per dispatch (Broad, Resolve, the wave's sub-steps) at the frontier, to know which to relieve; the wave could also skip the records of slots no sphere uses, or keep a list of the live ones. Contact runs its search twice a step. Beyond that: a uniform grid built on the GPU, or each sphere walking the graph from the triangle it had at the last step, with a periodic search of the whole mesh so that it cannot stay on the wrong side of a hole | P8 D1, M10; P9 M4 |
| Sphere against sphere | Spheres pass through each other | P8 D13 |
| Spheres and probes on several surfaces | A sphere set and a probe belong to one surface. A probe that touches whatever is near needs a registry of surfaces and a test of bounds | P8 D12 |
| Other probe shapes | Capsules (a finger segment, a stick), boxes | P8 |
| A strike on region geometry | A piece that is struck moves as a whole: an impulse on the region's transform | P8 |
| Momentum given to the solver | A strike reaches the surface only through the wave. It could also change the velocity of the vertices touched, which would dent the surface under the sphere in the same step | P8 D3 |
| Spheres drawn between steps | At a display rate above the step rate the spheres move on some frames only, as the mesh does. The sphere mesh could be advanced by velocity for the frames between | P8 D10 |
| Spheres with inertia in the world | Spheres live in the host's space, so a host that moves carries them rigidly | P8 D9 |
| Instanced spheres | The sphere mesh is written vertex by vertex. Thousands of spheres would want an instanced draw from the sphere buffer, which needs a shader of the package and would be the first draw path that is not a mesh | P8 D8 |
| More from the wave | Edges that absorb instead of reflecting; a speed per vertex from an attribute, so that a wave slows in a region; the wave as an attribute that operators and the debug overlay can read | P8 |
| A touch scene on the demo track | The surface's contact values are controllable parameters, so music can change what a touch looks like. No scene is planned for it | P8 D16 |
| The solver's inward limit stalls a moderate push near half its value | The soft limit of the inward displacement is a smoothstep over [half the maximum, the maximum], applied to the position every step. Its slope is 0 where it starts, so a push that lasts but is not strong (the wave's force) holds the surface near half the limit: every Phase 8 scene peaked at 0.125 to 0.14 against a limit of 0.25. With a stronger wave, flat-bottomed pits with steep walls formed (seen at M9 with strike gain 0.08 and force 120, since lowered). A limit applied to the step instead (inward movement slowed in proportion to the depth reached) was tried at M9: dents then reached 0.25, and contact failed against them (next item), so it was taken back. A strong push does pass half the limit: a test that pushed 40 steps passed with the present limit | P8 M9 |
| Contact against deep, fast dents | With the trial limit above, a sphere ended a step 2.4e-3 inside an icosphere (radius 0.05; the test allows 2e-4), and once passed through a dent to the inside. Two passes of search and resolve per step (kept: `ContactStage.ResolvePasses`) brought the first to 2.8e-4; a third did not help, so the rest is something else, perhaps a sphere that has crossed being pushed along the face's normal near an edge. The surface's speed is not used to predict where it will be. Needed before the solver lets dents grow deeper | P8 M9 |
| The speed limit applies far from the surface | A free sphere is held to half its radius a step relative to the surface under it, and with no surface to that same speed: in the swarm scenes the limit applied 50 to 270 times in 185 steps, mostly to spheres falling back from beyond their range, and a sphere thrown off a membrane fell for ever at it. Limit only near the surface, or by the distance to it | P8 M9 |
| Wave fronts follow the grid | On the flat grids the glow's fronts are a little square, on the icosphere a little hexagonal, near where they start: the cotangent Laplacian of a regular grid (the five-point stencil on a plane, its diagonals weighing nothing) spreads a short wave unevenly. A finer mesh, or a contact time of a few edges, hides it | P8 M9 |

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
| Interaction as geometry attributes: push and grab weights that XR sources act through. Touch and impact are done ([Phase 8](Done/Phase8-Contact.md)), where the weight is the deformation weight; the press is item 15 | Overview 2026-12 §13; [XR Interaction](../XRInteraction/Overview.md) |
| Level of detail: several resolutions of one structure sharing a path set | |

## 7. Small fixes

The seven fixes to the demo scenes and their `README.md` files listed
here until 2026-12-15 are made by the Phase 7 builders (M7, M8; plan
D11, a planner default the owner has not confirmed: to undo one, change
its builder).

| Fix | From |
| --- | --- |
| **Stiffness ranges above what the host accepts** in two Control Signals scenes. The host clamps stiffness to 0 to 240 (`SetRuntimeSimulationControls`). P7 (`07_ProcGeoMembrane`) maps arousal to 120 to 540, so it sits on 240 whenever arousal is above −0.43 (on Anubis, the whole of 48 s to 78 s); Phase 7 M11 found this and gave its own scene 40 to 240. `XasProceduralMesh` drives stiffness from an envelope; its range was not checked. The builders are Control Signals': the owner decides who changes them | P7 M11 |
| **Two failures on Metal** (the Mac, since 2026-12-18; they pass on D3D12). `NeighbourSimulationTests.Simulation_RemainsAtRestWithoutImpulse`: a vertex drifts by more than 2e-5 at rest. The scene test of `Phase6/01_BranchGraphs`: the tree has 6943 vertices, not the table's 6944. Found at the baseline of Phase 8 (its §9.1), not caused by it. The shaders' early returns, which Metal's compiler warned about and two Phase 4 scenes failed on, were fixed in Phase 8 | P8 M0 |
| Unity 6.7 analyzer warnings (UAL0010, UAL0013, about 110 in procgeo): mark each type with static fields `NoAutoStaticsCleanup`, or make it `partial` with `AutoStaticsCleanup`. Warnings only. Also `PlayerSettings.gpuSkinning` in `SkinningCostSpike` (obsolete, use `meshDeformation`) | Move to Unity 6000.7.0f1, 2026-12-15 (`Unity/AGENTS.md`) |
