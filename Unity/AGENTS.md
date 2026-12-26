# Agent guide: the Unity project

The one Unity project of the repository: Unity 6000.7.0f1, URP. Every
development area lives here as embedded packages under
`Packages/com.sonosthesia.*`, all at the same version (2.0.0), with the
scenes, builders and scene tests of each area under `Assets/`. This
guide covers the layout, how to build and test from the command line,
and the rules for the **Control Signals** packages. For geometry,
simulation and rendering (`com.sonosthesia.procgeo`), read
`../Docs/ReactiveGeometry/Design.md` first; for sound
(`com.sonosthesia.sound*`), `../Docs/Sound/Design.md`.

The project was made on 2026-12-15 by merging `ReactiveGeometry/`
(6000.6.9f1) and `SoundSynthesis/` (6000.7.0f1). Its project settings
are those of `SoundSynthesis` (Android player settings, audio DSP buffer
256 frames at 48 kHz, run in background); the product name and Android
identifier stay `SoundSynthesis` and `com.sonosthesia.soundsynthesis`,
because user patches and measurements are stored under the product's
`persistentDataPath`.

The rules for the documents under `../Docs/` (what goes in `Overview.md`,
`Design.md`, `Demos.md`, `Backlog.md` and `Done/`, and what to update
when a phase finishes) are in the repository guide, `../AGENTS.md`. They
apply to every change made here, as do its rules for the packages (one
version for all, one Editor at a time, areas kept apart).

## Read first

| Need | Document |
| --- | --- |
| Sound synthesis (`com.sonosthesia.sound*`): architecture, decisions, scenes, open work, the next phase | `../Docs/Sound/Design.md`, `Demos.md`, `Backlog.md`. No Sound phase is in progress. Phase 9 (instruments, drones and effects drawn in Graph Toolkit) finished on 2026-12-26, its Checkpoint 9a passed by the owner, who listened to the graphs at 9b; its defaults D2 to D11 are unconfirmed (plan and log in `Done/Phase9-ModularGraphInstrument.md`, its summary at the top of §10). Its tutorial is `Tutorials/ASoundGraphFromScratch.md`. The twelve factory graphs are written by `FactoryGraphs` (*Sonosthesia > Sound > Graphs > Write Factory Graphs*): change the code, not the files. All of it is in `com.sonosthesia.sound.graph`; the three earlier sound packages do not name it, and `com.sonosthesia.sound` gets public APIs for it only when they say nothing of graphs (its §5.1), which `GraphIsolationTests` and `DependencyTable` check. After a change to its catalogue of nodes run *Sonosthesia > Sound > Graphs > Write Node Classes*; after a change of what a program means raise `SoundProgram.CurrentVersion`. Phase 8 (modules, effects beside any source, a reverb that sources share, a semi-modular instrument, a tutorial) finished on 2026-12-25, its two listening checkpoints passed by the owner, its D1 and D8 confirmed and D10 decided, the other defaults unconfirmed (plan and log in `Done/Phase8-ModulesEffectsAndSemiModular.md`, its summary at the top of §10, the hand-over note for phase 9 in §10.16). Phase 7 (consolidation: the known issues of the backlog investigated, improved and settled, and their targets corrected) finished on 2026-12-25, its defaults confirmed and its play checkpoint passed by the owner (plan and log in `Done/Phase7-Consolidation.md`, its summary at the top of §11, the hand-over note for the modular phase in §11.9; what each block of a voice costs in Design §10.27). Phase 6 (a note with envelopes of its own, absolute per-voice values, streams without their delay, the scene `ShapePlay`) finished on 2026-12-19, its defaults confirmed by the owner (plan and log in `Done/Phase6-PerNoteShapeAndDirectControl.md`, its summary at the top of §9, the hand-over note for Virtual Instrument in §9.4). Its tests: `StageFactorTests` (Edit Mode), `PredictedStreamTests` (`PlayTests`), and explicit `StageFactorSpikes` (category `SoundSpike`) and `NoteCostTests` (category `SoundPerformance`). Phase 5 (a wavetable instrument, 44 new patches, the environment kit and three environments, the scene menu of eight scenes) finished on 2026-12-18 (plan and log in `Done/Phase5-WavetableInstrumentAndEnvironments.md`, its summary at the top of §9). Phase 4 (per-voice control, the published state, the scraped resonator, the demo scenes and their scene menu) finished on 2026-12-16 (plan and log in `Done/Phase4-FineGrainedControl.md`) |
| Control Signals: architecture, data model, invariants, extension recipes | `../Docs/ControlSignals/Design.md` |
| Control Signals: user-facing behaviour (what a change must preserve) | `../Docs/ControlSignals/Manual.md` |
| Control Signals: what is planned, what is still owed, and its priority | `../Docs/ControlSignals/Backlog.md`. No Control Signals phase is in progress; a phase plan in progress would be at the root of that folder as `PhaseN-Name.md` |
| Control Signals: the demo scenes, how to build them, what each shows, how each was last checked | `../Docs/ControlSignals/Demos.md` |
| Procedural geometry (`com.sonosthesia.procgeo`, and its bridges `com.sonosthesia.procgeo.signals` and, since Phase 9, `com.sonosthesia.procgeo.channels`): architecture, scenes, open work | `../Docs/ReactiveGeometry/Design.md`, `Demos.md`, `Backlog.md`. No phase is in progress. Phase 9 (the jagged ripples fixed, a capacity sweep, touches read back to the CPU, a bridge to Control Channels, scenes that play a note per touch) finished on 2026-12-20, its decisions confirmed by the owner before it was built (plan and log in `Done/Phase9-TouchesSeenAndHeard.md`, its summary at the top of §9; the owner's checks in `Backlog.md` §1). Its budgets and measurements (M13): `ContactPerformanceTests` (each kept remedy alone, the reference frame with a listener and with everything; category `ProcGeoPerformance`), the bridge's `SurfaceTouchCostTests` and the Play Mode `TouchDelayMeasurement` (the age of a touch and the delay from a strike to its note in `04_ProbePad`, at 60 and 120 fps by both time rules; it needs an audio device; report `Temp/ReactiveGeometryScenes/touch_delay.txt`), all explicit in that category; Design §13.5 and §6.6. Its capacity sweep (Design §13.6) raised contact's sphere cap from 256 to 1,024 (M4), and at M12 measured again with the remedies and the touches read (its switches `remedies` and `reading` in the folder's `settings.txt`, both on by default; M4's runs are in `run1` to `run3`, M12's in `m12`): *Sonosthesia > Reactive Geometry > Phase 9 > Run Capacity Sweep*, or `unity command script eval --code "return Sonosthesia.ProcGeo.DemoTools.ContactCapacitySweep.Run();"`, which returns at once; it runs the explicit tests of the category `ProcGeoCapacity`, then plays `Assets/Scenes/ReactiveGeometry/Phase9/Sweep.unity`, and writes `Temp/ProcGeoCapacity/frontier.md` (about 20 minutes; both passes resume from the points already in the folder's CSV files, so move them away to measure again). *Build Capacity Sweep Player (macOS)* builds that scene alone to `Builds/CapacitySweep`; run its binary with `-capacityOut <folder> -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`. The shading bench's diagnosis and remedies are the explicit category `ProcGeoShading` (with the captures of the contact scenes and the bench, named after `Temp/ReactiveGeometryScenes/capture_label.txt`) and the readback spike S1 `ProcGeoSpike`. Its remedies (M5, M6; Design §16.14) are two settings of the wave, `footprintRings` and `bending` (0 gives Phase 8's bits; the Phase 8 scenes, rebuilt, have 4 and 1), a soft knee in the *Contact Glow* graph, SMAA and a neutral tone mapper on each contact scene's camera and volume (never the shared pipeline asset), and both faces on open surfaces; `Phase9/01_ShadingBench` shows them beside the old drawing. Since M7 and M8 a touch reaches the CPU: the touch records of contact are read back asynchronously, only while a script listens (`ContactSurface.AddTouchListener`, Design §6.5; tests `ContactTouchTests`, `ContactSurfaceTouchTests`, which wait with `AsyncGPUReadback.WaitAllRequests`), and since M9 and M10 the bridge `com.sonosthesia.procgeo.channels` writes them to a channel of the schema `surfaceTouch` (Design §6.6). Phase 8 (contact: spheres simulated on the GPU and driven probes, exact contact with no readback and no Unity physics, a wave over the neighbour graph that pushes the solver and lights a channel; four scenes in `Assets/Scenes/ReactiveGeometry/Phase8`) finished on 2026-12-20, its defaults unconfirmed (plan and log in `Done/Phase8-Contact.md`, its summary at the top of §9, the hand-over in §9.13; its costs in Design §13.5). It runs on the Mac, on Metal, where every procgeo kernel function that returns a value has one return. Before it, Phase 7 (finished 2026-12-16, log in `Done/Phase7-ReliabilityAndMusic.md`), took procgeo's dependency on Control Signals away: its components list controllable parameters, and `com.sonosthesia.procgeo.signals` makes slots of them |
| Control Channels (`com.sonosthesia.channels*`): streams with an identity (notes, touches, collisions), in a library of its own. It does not depend on Control Signals and never changes it; the two meet only in the bridge `com.sonosthesia.channels.signals` (*Channel Signals*, *Stream Signals* and their nodes) | `../Docs/ControlChannels/Design.md`, `Demos.md`, `Backlog.md`. No phase is in progress; Phase 4 (notes) has no plan yet. Phase 7 (pitched contacts: `ContactPitch`, the schemas `pitchedPointer`, `pitchedCollision` and `pitchedTouch` in the core, the three sources writing `pitch` at each begin, the scene `1 Pitched Targets` in `Assets/Scenes/ControlChannels/Phase7` by `ControlChannelsPhase7Builder`) finished on 2026-12-20, its defaults unconfirmed (plan and log in `Done/Phase7-PitchedContacts.md`, the hand-over note for Virtual Instrument in §9.4); the pitch operation Link's bridge had before it was retired on 2026-12-23. Phase 6 (contact detail in the `collision` and `touch` schemas, `ContactProfile`, the hold of a parting collision, two scenes in `Assets/Scenes/ControlChannels/Phase6` by `ControlChannelsPhase6Builder`) finished on 2026-12-19 (plan and log in `Done/Phase6-ContactDetail.md`, the hand-over notes for Virtual Instrument in §9.8 and §9.13). Phase 1 (the core, the hub, the stream pool, the sequencer, pointer and collision sources, five scenes) and Phase 2 (the operations in `Runtime/Operations`: Map, Envelope, Smooth, Admit, Merge, Split; the bridge; seven scenes) finished on 2026-12-16, and Phase 3 (touch, endpoints, gates, groups and kill zones; hands and controllers in the XR package; the R3 adapter; seven scenes) on 2026-12-17 (plans and logs in `Done/Phase1-ChannelCore.md`, `Done/Phase2-OperationsAndSignalsBridge.md` and `Done/Phase3-InteractionAndR3.md`, each with its summary at the top of §9) |
| MIDI (`com.sonosthesia.midi*`): messages as UMP words, inputs and outputs, notes with MPE, the bridge to Control Channels, local ports. The core package depends on nothing; the bridge on it and the channels core; the ports on it and RtMidi | `../Docs/MIDI/Design.md`, `Demos.md`, `Backlog.md`. No phase is in progress. Phase 1 finished on 2026-12-17 (plan and log in `Done/Phase1-NotesAndChannelsBridge.md`, its summary at the top of §9, with a hand-over note for the Link client in §9.3). Its defaults are unconfirmed |
| Link (`com.sonosthesia.link`): the Unity client of the Link hub, which connects workstations to scenes. MIDI feeds as inputs and outputs of the MIDI section, musical time, a mirror of a session's state, commands, and since Phase 3 control channels shared with the hub. It refers to `com.sonosthesia.midi` only; its bridge `com.sonosthesia.link.channels` refers to it, the channels core and, since Phase 4 M7, `com.sonosthesia.link.graph` (mapping graphs: its core assembly refers to `Sonosthesia.Json` only). The hub, the mock of Live and the protocol's specification are outside this project, in `../Link` (Rust) | `../Docs/Link/Design.md`, `Demos.md`, `Backlog.md`, and the specifications `../Link/Specs/Protocol.md`, `Channels.md` and `Graphs.md`. No phase is in progress. Phase 5 (ease of use: a window in the Editor for the scene's channels, the hub and its routes, which takes a route's graph into Unity and sends it back; Design §26) finished on 2026-12-23, through its two checkpoints, which the owner passed (plan and log in `Done/Phase5-EaseOfUse.md`, its summary at the top of §9); its defaults O3 to O7 are unconfirmed; the tutorial it answers is `Tutorials/ChannelsAndMappings.md`. Phase 4 (mapping graphs) finished on 2026-12-23, through its two checkpoints, which the owner passed; its defaults (O2 to O5) are unconfirmed (plan and log in `Done/Phase4-MappingGraphs.md`, its summary at the top of §9, the close in §9.14). It built protocol 0.3 in the client, the ranges table `LinkSchemaRanges`, the package `com.sonosthesia.link.graph` and its engine on the graph fixtures (Design §25.10), a graph run in a scene by `LinkGraphMap` and as a route of `ScriptedHub` by the bridge's `LinkGraphRoute` (§25.11), the editor in Graph Toolkit (`.linkgraph`, its importer, files both ways, live values; §25.12), four scenes in `Assets/Scenes/Link/Phase4` by `LinkPhase4Builder` (§25.13), the measurements (§25.14: `LinkGraphCostTests` in the graph package and `M11_OneGraphTwoPlacesThroughTheReleaseHub` in `LinkPhase4PlayTests`, explicit, category `LinkPerformance`; in `../Link`, `channels/tests/m11_cost.rs`, ignored, run in release), and the eighteen scenes of phases 1 to 3 checked against the release hub of 0.3 (`LinkEarlierScenesTests`, explicit; §25.15). Its spikes are kept in `Assets/Tests/Link/Phase4Spikes` (`Sonosthesia.Link.Phase4.Spikes` and its `Runtime`, 15 tests, S7 explicit since M7: it asserted what the client of 0.2 did). Phase 3 (control channels shared with the hub, routes and mappings there, notes from contacts played as MIDI or MPE, the hub seen from a scene, the hub's window in tabs, seven scenes; Design §24) finished on 2026-12-19 (plan and log in `Done/Phase3-ChannelsAndRouting.md`, its summary and hand-over at the top of §9); its checkpoint 2 was not held at the owner's request, and its checks, with the loop through Live that failed at the close, are in `Backlog.md` §1. Phase 2 (Ableton Live: a Max for Live device and a Remote Script as the source, `../Link/Specs/LiveSession.md` for the tree, four scenes) finished on 2026-12-19 (plan and log in `Done/Phase2-AbletonLive.md`, its summary at the top of §9, the hand-over note in §9.22). Phase 1 finished on 2026-12-18 (plan and log in `Done/Phase1-HubAndUnityClient.md`, its summary at the top of §9, the last hand-over note in §9.17). Their defaults are unconfirmed |
| Virtual Instrument (`com.sonosthesia.instrument`): touches and collisions that shape the notes of the sound engine, through a contact channel, a gesture channel, a sound mapping and a voice channel; and pitched layouts, many objects that play one instrument, each with a pitch | `../Docs/VirtualInstrument/Overview.md`, `Design.md`, `Demos.md`, `Backlog.md`. No phase is in progress. Phase 4 (sound as channels) finished on 2026-12-26, its defaults confirmed and both checkpoints passed by the owner (plan and log in `Done/Phase4-SoundAsChannels.md`, its summary and hand-over at the top of §10); it changed the sound packages too. Design §14 and §15 describe what it built, and its tutorial is `Tutorials/PlayASynthFromAChannel.md`. Tests at its close (2026-12-26, the shared windowed Editor on the Mac, unlocked): `Sound.Channels` 78, `Instrument` 37, `Instrument.Pitch` 90, `Instrument.Layout` 403, `Instrument.Layout.Splines` 69, `VirtualInstrument.SceneTests` 74, `Testing` 156. Explicit: `SoundChannelCostTests` (category `InstrumentPerformance`) and `LiveDelaySpike` (category `InstrumentSpike`). After it, the same day, the older way from a gesture to the wavetable instrument was removed (Design §11.6) and the scenes that used it, with those of XR Interaction and Reactive Geometry, were built again: `Sound.Channels` 82, `Instrument` 37, `VirtualInstrument.SceneTests` 70 (four comparisons with the older way went with it), `XR.Instrument` 80, `XRInteraction.SceneTests` 15, `Testing` 156, `ReactiveGeometry.SceneTests` 41 with the known Metal failure, `ReactiveGeometry.PlayModeTests` 25, 1 skipped; the explicit cost and delay measurements passed. Phase 3 (shaping layouts) finished on 2026-12-26, its defaults unconfirmed, both checkpoints passed by the owner (plan and log in `Done/Phase3-ShapingLayouts.md`, its summary at the top of §9). It added `ElementSizes`, `FaceFighting` and `PitchedLayoutHandles`, a layout that follows its properties in Edit Mode and Play Mode, the arrangements *Curve* and *Two Curves* (`CurvePath`, `Arrangements.Curves.cs`), layouts on Unity's splines (`LayoutCurveSource` and its follower in the layout's assemblies; `LayoutSplines` in `Sonosthesia.Instrument.Layout.Splines` and its Editor assembly, compiled only with `com.unity.splines`; tests `Sonosthesia.Instrument.Layout.Splines.Tests`; Design §13.14), and the rule that a field added to `LayoutDefinition` raises `PitchedLayout.HashRule`, unless it is the block of a new arrangement (`FollowingTests` says so). `Tests/Layout/Fixtures` holds a scene saved by Phase 2's code: never save it again. The handle tests drag with mouse events in the open Scene view, and switch its gizmos on for that. What a layout on curves costs: `ShapingCostTests`, explicit, in the splines' tests (category `InstrumentPerformance`; Design §13.15). Tests at its close (2026-12-26, the shared windowed Editor on the Mac): `Instrument.Layout` 403, `Instrument.Layout.Splines` 69, `Instrument.Pitch` 90, `Instrument` 37, `VirtualInstrument.SceneTests` 55. Its spikes are explicit (`ShapingSpikes`, category `InstrumentSpike`). Phase 2 (pitched layouts) finished on 2026-12-20, its defaults unconfirmed (plan and log in `Done/Phase2-PitchedLayouts.md`, its summary at the top of §9); the owner passed its Checkpoint 2a, and its Checkpoint 2b and judgement are in `Backlog.md` §1. Its assemblies: `Sonosthesia.Instrument.Pitch` (`Runtime/Pitch`, on `com.sonosthesia.pitch` and `com.sonosthesia.json` only), `Sonosthesia.Instrument.Layout` (`Runtime/Layout`, no sound, Link or MIDI), `Sonosthesia.Instrument.Layout.Editor` (`Editor/Layout`: the Inspector, the Scene view's tools, the window *Pitched Layouts*); the tunings, scales and the ten presets in `PitchLibrary/` (*Sonosthesia > Virtual Instrument > Pitched Layouts > Write Pitch Library* and *Write Presets* write the lists and the presets again). Phase 1 (the package, the gesture channel, the mapping and its Inspector, the response, the consumer, takes, four patches, four scenes) finished on 2026-12-19, its defaults unconfirmed (plan and log in `Done/Phase1-ContactsToNotes.md`, its summary and hand-over at the top of §9). Tests at the close of Phase 2 (2026-12-20, the shared windowed Editor on the Mac, through the Unity CLI): `Sonosthesia.Instrument.Pitch.Tests` 90 passed; `Sonosthesia.Instrument.Layout.Tests` 57 passed, plus explicit `LayoutSpikes` (S3, S5) and `LayoutCostTests` (M13, category `InstrumentPerformance`); `Sonosthesia.Instrument.Tests.EditMode` 45 passed, plus explicit the live spike S1 (category `InstrumentSpike`, which enters Play Mode itself) and the cost measurement (category `InstrumentPerformance`); `Sonosthesia.VirtualInstrument.SceneTests` 43 passed (Phase 1's 28, Phase 2's 15), eight of which play a scene live in Play Mode (Phase 1's four, about 17, 50, 15 and 40 s; Phase 2's four, 10 to 18 s); measurements and captures in `Temp/VirtualInstrument`. Allocation is read from *GC Allocated In Frame* (`AllocationProbe`); `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor. Running the scene tests rewrites the `_Color` of the Phase 1 materials (URP): put them back with git. Sound Phase 6 and Control Channels phases 6 and 7, which it needed, are finished |
| Visuals (`com.sonosthesia.visuals`): effects of Visual Effect Graph and Shader Graph driven by signals and by channels | `../Docs/Visuals/Overview.md`, `Design.md`, `Demos.md`, `Backlog.md`. No phase is in progress. Phase 1 (fifteen of Unity's samples opened to controls, events and points, a scene each) finished on 2026-12-24, its defaults unconfirmed (plan and log in `Done/Phase1-DrivenSamples.md`, its summary at the top of §9) |
| XR Interaction (`com.sonosthesia.xr`, `com.sonosthesia.xr.instrument`): the rig, handles, selection, the panel in the world, working without a headset | `../Docs/XRInteraction/Overview.md`, `Design.md`, `Demos.md`, `Backlog.md`. **Phase 1 is in progress** (`Phase1-HandlesAndLayouts.md` there, its log in §10): M0 to M8 are built, Checkpoints 1a and 1b are passed, and M9 (a headset, on the Windows machine) is made ready and not run (§10.6 there). Tests: `Sonosthesia.XR.Tests.EditMode`, `Sonosthesia.XR.Tests.PlayMode`, `Sonosthesia.XR.Instrument.Tests`, `Sonosthesia.XR.Instrument.Tests.PlayMode` and `Sonosthesia.XRInteraction.SceneTests`, by simulated controllers that a script moves (`ScriptedDevices`; Design §9), never a check on a headset; explicit spikes in `Assets/Tests/XRInteraction/Spikes` (category `Spike`). **Tests that press the panel bring the Editor to the front** and are inconclusive when it does not come (`EditorFocus`): `PanelTests`, `TuneAnInstrumentTests`, and the spikes `PanelSpike` and `FocusSpike`. A page for the panel is an `XRPage` beside its `XRPanel` (Design §7), tested by filling a bare element. The scene tests keep pictures from the head's camera when the EditorPrefs key `Sonosthesia.XR.Captures` names a folder. XR never starts by itself, and the Toolkit's setting that adds its simulator to every scene stays off |
| Importing models authored in Blender (`com.sonosthesia.modelimporter`, `../Blender/`) | `../Docs/ModelImporter/Design.md` (file format, Blender tooling, import, hosting, measurements, decisions), `Demos.md` (the scenes and their builders), `Backlog.md`, the phase 3 plan at the root of that folder (`Phase3-PiecesAndHandMadeModels.md`: written, not started; no phase is in progress), and `../Blender/README.md`. The logs of phases 1 and 2 are `Done/Phase1-Foundation.md` and `Done/Phase2-AttributesThatMoveAndShade.md` (phase 2 finished on 2026-12-16: baked fields, curves as paths, shape keys): logs that may be stale, never the description of the current state |
| Control Signals: why things are the way they are | `../Docs/ControlSignals/Design.md` §18 (decisions and their reasons). The plans and logs of the finished phases, with their results and what was not verified, are in `../Docs/ControlSignals/Done/` (`Phase1-...` to `Phase10-...`, `Review-Phases1-4.md`): a log that may be stale, never the description of the current state |

## Layout

| Path | Contents |
| --- | --- |
| `Packages/com.sonosthesia.signals/Runtime/Core` | value types, frames, compiled graph, executor (`ControlGraphExecutor*.cs`), sources, the base of the Timeline mixers (`ControlMixerBehaviour`), target, slots |
| `Packages/com.sonosthesia.signals/Runtime/Compilation` | `ControlOpcode`, `ControlOpSignatures` (single source of truth; `ControlOpSignatures.Parameters.cs` names the place of every parameter), `ControlGraphBuilder`; lanes: `ControlLaneSet` (lane sets, `{i}`), `ControlGraphBuilder.Lanes.cs` (inference and lowering) |
| `Packages/com.sonosthesia.signals/Runtime/Slots` | slots for text, light, material properties and physics (`Sonosthesia.Signals.Slots.Runtime`, its own assembly so only it depends on TextMesh Pro and the physics, particle, wind and cloth modules) |
| `Packages/com.sonosthesia.signals/Editor/Graph` | Graph Toolkit nodes, adapter (`ControlSignalGraphCompiler`), `.controlgraph` importer, `ControlGraphLayout`; the lane nodes (`ControlLaneNodes.cs`) |
| `Packages/com.sonosthesia.signals.xas` (`Runtime/V2`, `Editor/V2`) | XAS files on a Timeline: requests (`Xas2Request`, `Xas2RequestSet`, `Xas2Sampler`), the imported asset (`Xas2Analysis`), track, clip and mixer (`Xas2Track.cs`); the `.xas` importer and its Inspector, the `XAS 2` nodes (`Xas2Nodes.cs`), clip Inspector and preview. Version 1 was retired on 2026-12-23. `Runtime/V2/Text` (its own assembly) holds XAS Label Text and XAS Metadata Text |
| `Packages/com.sonosthesia.signals.timeline` | Control Curve track, clip and fixed-slot behaviour; editor channel operations (`ControlCurveClipUtility`), clip and track Inspectors |
| `Packages/com.sonosthesia.xas` | The XAS file reader (format version 2, owned by `sonosthesia-audio-pipeline`): `Runtime/V2` (`Xas2File`, `Xas2Ops`, ...). Plain C#, on `com.sonosthesia.json` only. `Tests/EditMode/Fixtures` holds the pipeline's conformance fixture and expected values |
| `Packages/com.sonosthesia.procgeo/Runtime` | ProcGeo core (`Sonosthesia.ProcGeo.Runtime`): resource, attributes, topology, simulation, fields, paths (with clips played as a pose: `PathPoseStage`, `PathClips`), channels (per-vertex values for materials: `Runtime/Channels`), regions (each moved as a rigid piece, the third way to move geometry beside paths and the simulation: `Runtime/Regions`), the surface stage (vertex deformers on the rest surface of geometry without paths, the fourth way, model importer phase 2: `Runtime/Surface`), shape keys played under the skin or on the surface stage (`Runtime/Shapes`, model importer phase 2 M13), the shared attribute weight (`Runtime/Attributes/AttributeWeight.cs` and `AttributeWeight.hlsl`), what a component registers with and the one motion stage a host steps (`Runtime/Hosting`: `IGeometryHost`, `IGeometryHostItem`, `IMotionStage`), CPU upload, controllable parameters (`Runtime/Parameters`: `IGeometryParameterTarget`, which the deformers, channel effects, clip player and `ProceduralMeshParameters` implement), the generator contract. Names no concrete generator. No dependency on the signals packages |
| `Packages/com.sonosthesia.procgeo/Runtime.Generators`, `Editor.Generators` | Procedural generators (icosphere, parametric, branch trees), their settings classes and Inspector sections. Nothing outside them may depend on them except tests and scenes |
| `Packages/com.sonosthesia.procgeo/Runtime.URP` | The host (`ProceduralMeshRenderer`), authoring components (path, vertex and region deformers, channel effects and the clip player, **one `MonoBehaviour` per file** or scenes cannot refer to them), debug overlays. Knows generators only as `GeometryGeneratorSettings` |
| `Packages/com.sonosthesia.procgeo.signals` | The bridge between procgeo and Control Signals (Reactive Geometry Phase 7, 2026-12-16): `GeometryControlSlots` turns a component's controllable parameters into slots of the same names; its Inspector; `Sonosthesia.ProcGeo.Signals.Tests.EditMode`. The only package that depends on both |
| `Packages/com.sonosthesia.procgeo.channels` | The bridge between procgeo and Control Channels (Reactive Geometry Phase 9, 2026-12-20; `../Docs/ReactiveGeometry/Design.md` §6.6): `Runtime` (`Sonosthesia.ProcGeo.Channels`: the `surfaceTouch` schema, `SurfaceTouchSource`, which writes a stream per touch of a `ContactSurface`, Aligned or Soonest, and `SurfaceTouchPitch`, a scale and a rule), `Editor` (the schema's registration, the two Inspectors), `Tests/EditMode` (`Sonosthesia.ProcGeo.Channels.Tests.EditMode`). It refers to procgeo (`Runtime`, `Runtime.URP`) and the channels core only; neither refers to it. Its assembly's name does not begin `Sonosthesia.Channels`, which would make it one of Control Channels' own. It changes nothing in the channels packages |
| `Packages/com.sonosthesia.json` | Reading and writing JSON where Unity's `JsonUtility` cannot (free-form parts, order kept, no engine): `JsonText` (`Parse`, `Write` in three styles, `Same`, `Clone`; strict, nested at most 64 deep) and `JsonObject`. Since 2026-12-23; before, the graph package, the pitch library, the XAS reader and Link's tests each had their own. Depends on nothing; a core that refers to no other section may refer to it |
| `Packages/com.sonosthesia.pitch` | `NoteNames` (a note number as a name, with sharps, middle C is C4) and `NoteFrequency` (note number to frequency and back). No engine, depends on nothing, for every section that shows or tunes a note, since 2026-12-23. Pitch theory (tunings, scales) stays in `Sonosthesia.Instrument.Pitch`, and the sound engine keeps its Burst mathematics |
| `Packages/com.sonosthesia.testing` | What the test assemblies of every section share (2026-12-23, `../Docs/General/CodeHealth.md` X2): `AllocationMeter` and `AllocationProbe` (*GC Allocated In Frame*), `RepositoryPaths` (folders outside the Unity project), `TestAssets` (one folder under `Assets` for what a test writes, ignored by git), `BufferReads` (a GPU buffer as an array), `OwnedObjects` (what a test makes and destroys in its tear-down), `RuntimeState` (finds the private fields of components that Unity would keep across a script reload by accident). Its own tests (`Sonosthesia.Testing.Tests.EditMode`) run `RuntimeState` over every package: a field that only holds run-time state is marked `[NonSerialized]`, and the table `NotYet` counts those left per assembly, exactly, so it only goes down. `DependencyTable` there is the dependency graph of the project: what every package and assembly may refer to, and which sections stay apart and why; `DependencyTests` fails when a reference is not in it, so a new package, assembly or reference is a change to that file. `ComponentMenuTests` holds every component to the menu `Sonosthesia/<Section>/<Name>`. Only test assemblies refer to it, and no `package.json` lists it |
| `Packages/com.sonosthesia.channels` | Control Channels core (Phase 1, 2026-12-16; `../Docs/ControlChannels/Design.md` §3): `Runtime/Core` (schema, the table of strands, writer, life cycle, step, listeners; no Unity component), `Runtime/Unity` (`ControlChannelHub`, `ChannelBinding`, `ChannelSource`, the base of every source component, `StreamPool` and `IStreamHandler`, `ChannelSequencer`), `Runtime/Operations` (Phase 2: `ChannelOperation`, `FollowOperation` and the six operations, `../Docs/ControlChannels/Design.md` §9), `Editor` (the hub's, the operations' and the sources' Inspectors), `Tests/EditMode`, `Tests/Runtime` (test handlers). Depends on no other package of this repository |
| `Packages/com.sonosthesia.channels.signals` | The bridge between Control Channels and Control Signals (Control Channels Phase 2, 2026-12-16; `../Docs/ControlChannels/Design.md` §12): `Runtime` (`ChannelSignals`, a channel summarised for one target; `StreamSignals`, a target per pooled stream; `ChannelRequestNames`, the names `channel:` and `stream:`), `Editor` (the nodes *Channel Summary*, *Channel Strands*, *Stream*), `Tests/EditMode`, `Tests/Spikes` (the four spikes of that phase). The only channels package that depends on Control Signals, and it changes nothing there |
| `Packages/com.sonosthesia.channels.interaction` | Pointer and collision sources (`PointerChannelSource`, `ScriptedPointerProvider`, `CollisionChannelSource`); `Runtime/Pointer` (`Sonosthesia.Channels.Interaction.Pointer`, compiled only with the Input System) holds `InputSystemPointerProvider`. Since Control Channels Phase 3 (`../Docs/ControlChannels/Design.md` §10.2 to §10.4): `Runtime/Endpoints` (endpoints, layers and domains and their registry, gates with `ApproachGate` and `DistanceGate`, nested `InteractionGroup`s, `InteractionKillZone`; since Phase 6 `ContactProfile`; since Phase 7 `ContactPitch`, the pitch the sources write on a channel of a pitched schema) and `Runtime/Touch` (`TouchSource`, `TouchActor`; the `touch` schema is in the core). Tests in Edit Mode (`TouchPerformanceTests` explicit; the Input System provider's in `Tests/InputSystem`, `Sonosthesia.Channels.Interaction.InputSystem.Tests.EditMode`, compiled only with the Input System), Play Mode (`Physics.Simulate`) and `Tests/Runtime` (a counting gate) |
| `Packages/com.sonosthesia.channels.r3` | The optional R3 adapter (Control Channels Phase 3; `../Docs/ControlChannels/Design.md` §13): `ChannelObservables` (`ObserveStreams`, `WriteStreams`), `ChannelStream`; namespace `Sonosthesia.Channels.Reactive`. Every assembly compiles only when `com.cysharp.r3` is present (`SONOSTHESIA_R3`). The only package that refers to R3 |
| `Packages/com.sonosthesia.channels.xr` | Hands and controllers as touch actors (Control Channels Phase 3; `../Docs/ControlChannels/Design.md` §10.4): the provider interfaces, scripted providers, `XRControllerPoseProvider`, `HandTouchActors`, `ControllerTouchActor`, `HandShapeGate`; `Runtime/Hands` (`Sonosthesia.Channels.XR.Hands`, compiled only with `com.unity.xr.hands`) holds `XRHandsPoseProvider`. Tests use the scripted providers; no test needs a headset |
| `Packages/com.sonosthesia.midi` | MIDI core (MIDI Phase 1, 2026-12-17; `../Docs/MIDI/Design.md` §3 to §5): `Runtime/Core` (`Sonosthesia.Midi`, no engine references and no static field: `MidiMessage`, bytes and `MidiByteParser`, `IMidiInput`, `IMidiOutput`, clocks, `ScriptedMidiInput`, `RecordingMidiOutput`, `MidiNoteDecoder`, `MidiNoteEncoder`, `MidiPattern`), `Runtime/Unity` (`Sonosthesia.Midi.Unity`: `MidiInputComponent`, gathered once per frame and shared, `MidiInputHost`, `MidiPatternInput`, `MidiInputSwitch`, `MidiOutputComponent`, `MidiOutputHost`, `MidiOutputMonitor`), `Tests/EditMode`. Depends on no other package |
| `Packages/com.sonosthesia.midi.channels` | The bridge between MIDI and Control Channels (`../Docs/MIDI/Design.md` §6): `MidiNoteSchema` (the `note` schema), `MidiNoteSource`, `MidiNoteOutput`. Its assembly is `Sonosthesia.Midi.Channels`: a name starting `Sonosthesia.Channels` would be one of Control Channels' own. It changes nothing in the channels packages |
| `Packages/com.sonosthesia.midi.rtmidi` | Local ports over RtMidi (`../Docs/MIDI/Design.md` §7): `MidiPorts` and `IMidiPortLibrary` (`RtMidiPortLibrary`, `ScriptedPortLibrary` for tests), `MidiPortInput`, `MidiPortOutput`, and `MidiEveryPortInput`, every local port as one input (since 2026-12-23; it starts RtMidi). A port opens in Play Mode only unless told; with a `MidiPortInput` or `MidiPortOutput` that names no port, RtMidi is not started. No test opens a real port: they set `MidiPorts.Library` |
| `Assets/Scenes/MIDI` | **MIDI** demos (`../Docs/MIDI/Demos.md`): `Phase1` holds five scenes with their `Materials/` and `Prefabs/`, generated by `Assets/Editor/MIDI/MidiPhase1Builder.cs` (menu *Sonosthesia > MIDI > Phase 1 > Create All*; change the builder, not the scene; the folder constant is `MidiDemoUtility.SceneRoot`). `Demos/` holds the scenes' scripts (`Sonosthesia.Midi.Demos`). The scenes hold only MIDI and Control Channels components, and play a scripted pattern until a port is named |
| `Assets/Editor/MIDI` | `Sonosthesia.Midi.Demos.Editor`: `MidiDemoUtility` and `MidiPhase1Builder`, which holds the scene names and constants the tests read (`autoReferenced` for that) |
| `Packages/com.sonosthesia.instrument` | Virtual Instrument (`../Docs/VirtualInstrument/Design.md` §2): `Runtime` (`Sonosthesia.Instrument`: the `gesture` schema, `GestureMapping` and `GestureMap`, and `GestureSoundMappings`, the default sound mappings of a gesture; what plays a gesture is in `com.sonosthesia.sound.channels`), `Runtime/Takes` (takes, their recorder, player and builder), `Runtime/Measure` (`Sonosthesia.Instrument.Measure`, for tests: `GestureRender`, `GestureHarness`, `RecordingVoiceTarget`), `Runtime/Pitch` and `Runtime/Layout` (Phase 2: pitch theory with no engine; pitched layouts, their arrangements, solver, templates and presets), `PitchLibrary/` (tunings and scales, each naming its source, and `Presets/`), `Editor` (`GestureMappingEditor`, the mapping's Inspector; `Editor/Layout`, the layout's Inspector, Scene view, tools, window and importers), `Tests/EditMode` (with the explicit `LiveDelaySpike` and `GestureCostTests`), `Tests/Pitch`, `Tests/Layout`. Refers to the channels core, the interaction package, and the sound engine with its bridge `com.sonosthesia.sound.channels` (the gestures only); of the packages only `com.sonosthesia.xr.instrument` refers to it |
| `Packages/com.sonosthesia.sound.channels` | The bridge between Control Channels and the sound engine (Virtual Instrument phase 4, 2026-12-26; `../Docs/VirtualInstrument/Design.md` §15): `Runtime` (`Sonosthesia.Sound.Channels`: the schemas `soundVoice` and `soundShared`; `VoicePlayer`, a stream a voice; `SharedPlayer`, streams that pull together on a host; `ISoundTarget` and `SoundTarget`, what each field moves on each host; `SoundMapping` and `SoundMap`, an asset of rows between two schemas; `SoundSwitch`, a patch and its mapping exchanged together), `Editor` (`Sonosthesia.Sound.Channels.Editor`: the Inspectors of the two players and of a mapping, over `SoundFieldRows`), `Mappings` (*Note To Voice*, written from `SoundMappings` by *Sonosthesia > Virtual Instrument > Phase 4 > Write Default Sound Mappings*: change the code, not the asset), `Tests/EditMode` (`Sonosthesia.Sound.Channels.Tests.EditMode`). It refers to the channels core and the sound engine; neither refers to it. The mappings of a gesture are in `com.sonosthesia.instrument/Mappings` |
| `Assets/Scenes/VirtualInstrument` | **Virtual Instrument** demos (`../Docs/VirtualInstrument/Demos.md`): `Phase1` holds the four patches (JSON, written by hand), a sound mapping for each (`SoundMappings`), the default gesture mappings, materials and the scenes, generated by `Assets/Editor/VirtualInstrument/VirtualInstrumentPhase1Builder.cs` (menu *Sonosthesia > Virtual Instrument > Phase 1 > Create All*; change the builder, not the scene; the folder constant is `VirtualInstrumentDemoUtility.SceneRoot`). `Phase1/Takes` holds the take scene 4 plays, recorded by scene 1's live test and copied there by hand. `Phase2` holds the four scenes of pitched layouts (`1 Keyboard`, `2 Raga Harp`, `3 Kit And Bars`, `4 Dome And Grid`) and their materials, by `VirtualInstrumentPhase2Builder.cs` (menu *Sonosthesia > Virtual Instrument > Phase 2 > Create All*), which uses Phase 1's mappings. `Phase3` holds three scenes of layouts on curves (`1 Bars On A Curve`, `2 Between Two Curves`, `3 Between Two Unity Splines`), by `VirtualInstrumentPhase3Builder.cs` (menu *Sonosthesia > Virtual Instrument > Phase 3 > Create All*). `Demos/` holds the scenes' scripts (`Sonosthesia.VirtualInstrument.Demos`, which refers to the Input System for the mouse and keys; for Phase 2 `LayoutPlayer`, `LayoutDropper`, `LayoutSwitcher`; for Phase 3 `LayoutShaper`). Each scene of phases 1 to 3 plays the wavetable instrument. `Phase4` holds four scenes of sound channels (`1 One Mapping, Many Synths`, `2 Tug Of War`, `3 Voice And Room`, `4 Keys And Strikes`), by `VirtualInstrumentPhase4Builder.cs` (menu *Sonosthesia > Virtual Instrument > Phase 4 > Create All*) |
| `Assets/Tests/VirtualInstrument/EditMode` | `Sonosthesia.VirtualInstrument.SceneTests`: the four patches and their sound mappings measured offline, and the fifteen scenes (Phase 4's in `SoundChannelSceneTests`; `GestureSoundMappingTests` holds the default mappings of a gesture to their code), each played live in Play Mode by one of its tests (the test enters it; a scene with unsaved changes open in the Editor makes it ignored), the Phase 2 scenes also stepped on the hub's manual clock and their Scene view captured with the layout's tool active; `KitAndDomeSceneTests` holds M12, a layout changed while scene 4 plays; `CurveSceneTests` holds the three scenes of Phase 3. It refers to the package's Editor assemblies, for the mapping's problems and the layout's tool |
| `Assets/Tests/MIDI/EditMode`, `PlayMode` | MIDI scene tests: `Sonosthesia.Midi.SceneTests` (Edit Mode, the hub on a manual clock, the pattern on a manual MIDI clock) and `Sonosthesia.Midi.PlayModeTests` (each scene eight seconds, captures and readings in `Temp/MidiScenes`) |
| `Packages/com.sonosthesia.link` | The Link client (Link Phase 1, 2026-12-18; `../Docs/Link/Design.md` §13): `Runtime/Core` (`Sonosthesia.Link`, no engine references, refers to `Sonosthesia.Midi` only: the protocol, `LinkClient`, its own WebSocket transport, the feeds as MIDI inputs and outputs, time, state and commands, `DnsSdBrowser`), `Runtime/Unity` (`Sonosthesia.Link.Unity`: `LinkConnection`, `LinkMidiInput`, `LinkMidiOutput`, `LinkClock`, `LinkStateMirror`), `Runtime/UI` (`Sonosthesia.Link.UI`, since Link Phase 3: `LinkHubPanel` with its uxml, uss and theme, `LinkPeerObjects`, `LinkPeerMarker`; it reads `LinkHubDirectory` of the Unity assembly, the hub's `hub/state`), `Tests/Runtime` (`Sonosthesia.Link.Tests.Runtime`: `ScriptedHub`, a hub in memory for tests, held to the real one by the fixture `hubstate`), `Tests/EditMode` (with the fixtures of `../Link/Specs/Fixtures`, and the explicit tests against the real hub). The hub and the mock it talks to are built in `../Link` with `cargo` |
| `Packages/com.sonosthesia.link.graph` | Mapping graphs in Unity (Link Phase 4, since M7; `../Docs/Link/Design.md` §25.10): `Runtime/Core` (`Sonosthesia.Link.Graph`, no engine and on `Sonosthesia.Json` only: the model `LinkGraph` and `LinkGraphFile`, `LinkGraphSchema`, the catalogue `LinkGraphCatalogue` and its text `LinkGraphCatalogueText`, the check and program `LinkCompiledGraph`, the run `LinkGraphRun` writing `LinkGraphRecords`, the ranges table `LinkSchemaRanges`), `Runtime/Channels` (`Sonosthesia.Link.Graph.Channels`, since M8, on the core and the channels core only, no Link client: `LinkGraphAsset`, `LinkGraphMap`, the Control Channels operation that works a graph between two channels of a scene, `LinkGraphChannelSchemas`, and since Phase 5 `LinkFieldRanges`, the ranges of added fields), `Editor` (`Sonosthesia.Link.Graph.Editor`, since M9: the Graph Toolkit graph `LinkMappingGraph` (`.linkgraph`) and its importer, which makes a `LinkGraphAsset`; the node classes and their enums in `LinkGraphNodes.Generated.cs`, written with the catalogue's text by `Tools~/write_catalogue.py`, so run it after `GraphNodes.json` changes; `LinkGraphConvert`, a graph to a graph file and back; menus *Assets > Create > Sonosthesia > Link > Mapping Graph* and *Assets > Sonosthesia > Link > Export / Import Mapping Graph*; the node views of keys and stops; live values as port previews; the Inspector of `LinkGraphMap`. Graph Toolkit's `Graph` is `GtGraph` there: the namespace hides it), `Tests/Editor` (`Sonosthesia.Link.Graph.Editor.Tests`: every node, the templates and the graph fixtures through the editor and back; its assets go to `TestAssets.Folder` and are deleted; the live values test opens a graph window), `Tests/EditMode` (`Sonosthesia.Link.Graph.Tests.EditMode`: the graph fixtures of `../Link/Specs/Fixtures/graph`, the catalogue against `../Link/Specs/GraphNodes.json`, the ranges against `../Link/Specs/SchemaRanges.json`, which a test of the hub reads too, the templates of `../Link/Graphs/Templates`, dependencies, allocation, and since M8 `LinkGraphMapTests`, the map against the engine step by step). `Tools~/write_catalogue.py` writes the catalogue's text again after `GraphNodes.json` changes. Single precision is forced by casts where a sum meets a threshold: the Editor's Mono sums floats in double |
| `Packages/com.sonosthesia.link.channels` | The bridge between the Link client and Control Channels (Link Phase 3; `../Docs/Link/Design.md` §24.5): `LinkChannelShares` (a row per channel shared, readable, writable or both) and `LinkChannelShare`; `Tests/Runtime`: `LinkGraphRoute`, a graph as the work of a route of `ScriptedHub`, so that a test without the hub sees what a graph in the hub would send; `Tests/EditMode` (`Sonosthesia.Link.Channels.Tests.EditMode`, with the explicit S2 measurement). Since Link Phase 5, `Editor` (`Sonosthesia.Link.Channels.Editor`, which refers to the graph package's editor too): the window *Window > Sonosthesia > Link* (`LinkWindow` over `LinkSceneModel`, `LinkHubWatch`, `LinkProblems`, `LinkSceneActions`, `LinkTestStream`, `LinkSessionFile`, `LinkHubProcess`, and since M7 `LinkRouteGraphs`, a route's graph, its asset and the call that sends it back; Design §26.5, §26.7) and the Inspector of the shares; `Tests/Editor` (`Sonosthesia.Link.Channels.Editor.Tests`, against `ScriptedHub`; explicit against the release hub: categories `LinkHub` and `LinkCost`). It changes nothing in the channels packages |
| `Assets/Scenes/Link` | **Link** demos (`../Docs/Link/Demos.md`): `Phase1` holds seven scenes with their `Materials/` and `Prefabs/`, generated by `Assets/Editor/Link/LinkPhase1Builder.cs` (menu *Sonosthesia > Link > Phase 1 > Create All*; change the builder, not the scene; the folder constant is `LinkDemoUtility.SceneRoot`). `Phase2` holds four scenes of a set open in Live (or the mock), generated by `Assets/Editor/Link/LinkPhase2Builder.cs` (menu *Sonosthesia > Link > Phase 2 > Create All*), which shares Phase 1's parts. `Phase3` holds the seven scenes of Link Phase 3 (`1 Hub Directory`, `2 Shared Channels`, `3 Loopback Mapping`, `4 Two Clients`, `5 Touch To MPE`, `6 Strikes To Notes`, `7 Channel Latency`), and their panel settings, by `Assets/Editor/Link/LinkPhase3Builder.cs`, which writes each scene's hub session to `../Link/Sessions` (menu *Sonosthesia > Link > Phase 3 > Create All*); the sessions are also read by `link-channels`' `scene_sessions` tests in `../Link`, so build them again after changing the builder. Scene 3 shares a channel of a schema of its own, `glow`, registered by `LinkGlowSchema` in `Demos/`. `Phase4` holds the four scenes of Link Phase 4 (`1 Strike Envelopes`, `2 Tracked Touch`, `3 Curves And Ranges`, `4 One Graph Two Places`) and in `Phase4/Graphs` their five `.linkgraph` assets, by `Assets/Editor/Link/LinkPhase4Builder.cs` (menu *Sonosthesia > Link > Phase 4 > Create All*), which imports each graph with the graph package's editor, writes its export to `../Link/Graphs` and each scene's hub session (version 2, routes holding graphs) to `../Link/Sessions`; `scene_sessions` in `../Link` checks those too. Scene 3 registers the schema `centredPointer` (`LinkCentredPointerSchema`) with Link's table of ranges. Since Phase 4 the demo assembly also refers to `Sonosthesia.Link.Graph` and `Sonosthesia.Link.Graph.Channels`, and since its M12 to the interaction package, for `LinkStrokesFollowView`, which keeps a pad's scripted strokes on the pad whatever the Game view's shape (the builders add it through `LinkPhase3Builder.ScriptOnPad`). `Demos/` holds the scenes' scripts (`Sonosthesia.Link.Demos`, which refers to the client's assemblies, the bridge, the MIDI core, the channels core and the Input System; the package refers to none of the last three but the MIDI core). Scenes 5 and 6, which play notes from contacts, hold components of the interaction package (its sources write the pitch, from a `ContactPitch` on each target), which the builder and the scene tests refer to. Each scene connects to the first hub found, or to an address |
| `Assets/Editor/Link` | `Sonosthesia.Link.Demos.Editor`: `LinkDemoUtility`, `LinkPhase1Builder`, `LinkPhase2Builder`, `LinkPhase3Builder` and `LinkPhase4Builder`, which hold the scene names and constants the tests read (since Phase 4 the assembly refers to the graph package's three assemblies). With no Editor open, a batch Editor runs a builder: `Unity -batchmode -quit -projectPath . -executeMethod Sonosthesia.Link.Demos.Editor.LinkPhase2Builder.CreateAll -logFile <log>` |
| `Assets/Tests/Link/EditMode` | `Sonosthesia.Link.SceneTests`: each scene against the scripted hub, stepped frame by frame (`LinkSceneTests` for Phase 1, `LinkPhase2SceneTests` for Phase 2, `LinkPhase3SceneTests` for Phase 3, `LinkPhase4SceneTests` for Phase 4); `LinkPhase3PlayTests` and `LinkPhase4PlayTests` enter Play Mode themselves, as does the explicit `LinkEarlierScenesTests` (each scene of phases 1 to 4 for 4 s against the release hub, the mock for Phase 2's, the sessions of phases 3 and 4), where UI Toolkit draws the hub's panel (in Edit Mode with the Editor behind it does not), capture the Game view to `Temp/LinkScenes` and leave an empty scene open; explicit tests against the release hub and mock, and against Live through the hub whose address is in `LINK_LIVE_HUB` |
| `Assets/XR` | XR Management and OpenXR settings, written by their packages (Control Channels Phase 3 M7). Standalone only, *Initialize XR on Startup* off; the Android target has no XR settings and every OpenXR feature for it is off. Keep it so: the sound section's Android build must not start XR (`../Docs/ControlChannels/Design.md` §20.17) |
| `Packages/nuget-packages` | NuGet packages installed by NuGetForUnity (`com.github-glitchenzo.nugetforunity`, placement *In Packages Folder*): R3 1.3.1 and its three dependencies, with `NuGet.config` and `packages.config`. An embedded package, so nothing NuGet is under `Assets/`. Managed with *NuGet > Manage NuGet Packages*; do not edit by hand |
| `Packages/com.sonosthesia.modelimporter` | `.rglb` importer: `Format` (Editor-only GLB reader, no Unity types), `Runtime` (`ReactiveModelAsset`, `ImportedPathSet`, `ImportedRegionSet`, `ImportedModelGeneratorSettings`), `Editor` (scripted importer, `ModelBaker`, `PathBaker` for bones to paths, `CurvePathBaker` for curves to paths, `ClipBaker` for actions to clips), tests with fixtures built by `../Blender/build.py` |
| `Assets/Editor/ControlSignalsPhase{1..5,7}DemoBuilder.cs` | demo scene builders + `ControlSignalsDemoUtility`, `XasFixtures` (writes the two small analyses the scenes of phases 1, 2, 4 and 5 and two of the model importer play) |
| `Assets/Editor/Phase9` | Phase 9: `Phase9DemoTrack` (track import), `Phase9DemoKit` (stage, hierarchy groups, labels, bars, lamps, lane rows, routes and route groups), `Phase9DisplayScenes` (D0 to D8), `Phase9PhysicsScenes` (P1 to P7) |
| `Assets/Showcase/Runtime` | Phase 10 showcase (`Sonosthesia.ControlSignals.Showcase`): `ShowcaseView` (on the root of each Phase 9 scene), `ShowcaseHost`, `ShowcaseCatalogue`, `ShowcaseFade`, the panel's uxml, uss and theme |
| `Assets/Editor/Phase10` | `Phase10Showcase`: builds the master scene, its catalogue, music Timeline and panel settings |
| `Assets/Tests/EditMode` | scene-check tests for the generated demo scenes |
| `Assets/Editor/ReactiveGeometry` | `Sonosthesia.ReactiveGeometry.Editor`: the Reactive Geometry scene builders (`ReactiveGeometryDemoUtility`, `ReactiveGeometryPhaseNBuilder`, `ReactiveGeometryBuilders.BuildAll`), `SceneSnapshot` (scene content as JSON, menu *Sonosthesia > Reactive Geometry > Snapshots*, files in `Temp/ReactiveGeometryScenes`) and, since Phase 9, `ContactCapacitySweep` (the capacity sweep and its player; it refers to the test runner and to `Sonosthesia.ReactiveGeometry.Demos.Touch` for the runner's constants) |
| `Assets/Editor/ReactiveGeometryPhase9` | `ReactiveGeometryPhase9Builder` (Reactive Geometry Phase 9, menu *Sonosthesia > Reactive Geometry > Phase 9*): the scenes `01_ShadingBench` and `Sweep`, and the bench's material in `Phase9/Materials`; and, in `ReactiveGeometryPhase9SoundScenes.cs` (the same partial class, since M11), the scenes that sound (`02` to `05`, *Create Sound Scenes*) with the gesture mapping and the sound mappings they use (*Write Mappings*, which keeps the assets' GUIDs). It uses the Phase 8 builder's rig, membrane, sets, bouncers, wave and surface settings and materials (`internal` there). No assembly definition, for the same reason as Phase 8's; the bridge, the channels core, the instrument and the sound engine it uses are auto-referenced |
| `Assets/Editor/ReactiveGeometryPhase7` | `ReactiveGeometryPhase7Builder` (Reactive Geometry Phase 7, menu *Sonosthesia > Reactive Geometry > Phase 7*): the tree and membrane on the Control Signals demo track, staged with `Phase9DemoKit`. No assembly definition: it compiles into `Assembly-CSharp-Editor` with the kit, which an assembly with a definition cannot reference |
| `Assets/Editor/ReactiveGeometryPhase8` | `ReactiveGeometryPhase8Builder` (Reactive Geometry Phase 8, menu *Sonosthesia > Reactive Geometry > Phase 8*): the four contact scenes, and the Shader Graphs and materials they use in `Assets/Scenes/ReactiveGeometry/Phase8/Materials`. No assembly definition: it writes the graphs with `ShaderGraphWriter`, which is in `Assembly-CSharp-Editor` |
| `Assets/Tests/ReactiveGeometry/EditMode`, `PlayMode` | Reactive Geometry scene tests: `Sonosthesia.ReactiveGeometry.SceneTests` (Edit Mode) and `Sonosthesia.ReactiveGeometry.PlayModeTests` (Play Mode), one case per scene of the catalogue |
| `Assets/Tests/ModelImporter/EditMode` | `Sonosthesia.ModelImporter.SceneTests` (model importer phase 2, M9b): the scene and render tests of the model importer's demos |
| `Assets/Tests/PlayMode` | Play Mode tests (`Sonosthesia.ControlSignals.PlayModeTests`): physics slots on the fixture, the Phase 9 scenes, the showcase, and the Phase 10 spikes (explicit) |
| `Assets/Scenes/<Section>` | The demo scenes, one folder per section of `../Docs/` (`ControlChannels`, `ControlSignals`, `Link`, `MIDI`, `ModelImporter`, `ReactiveGeometry`, `Sound`; sorted so on 2026-12-15, before which most were in `Assets/TestScenes`). A new scene goes in its section's folder, and a builder names that folder in one constant. The tests of the packages write their fixtures in `Assets/TestTemporary` (`TestAssets`) |
| `Assets/Scenes/ControlSignals/Demos` | `Sonosthesia.ControlSignals.Demos`: scripts only the demo scenes use (`HybridControlConsumer`, Phase 2) |
| `Assets/Scenes/ControlSignals/PhaseN` | generated; Control Signals demos (root: `ControlSignalsDemoUtility.SceneRoot`). `Phase9/Track` is git-ignored and holds the imported demo track. `Phase10` holds the showcase master scene |
| `Assets/Scenes/ReactiveGeometry/Phase1..8` | **Reactive Geometry** demos (`../Docs/ReactiveGeometry/Demos.md`): unrelated to Control Signals phase numbers; generated, each folder by `Assets/Editor/ReactiveGeometry/ReactiveGeometryPhase{1..6}Builder.cs`, `Assets/Editor/ReactiveGeometryPhase7/ReactiveGeometryPhase7Builder.cs` or `Assets/Editor/ReactiveGeometryPhase8/ReactiveGeometryPhase8Builder.cs` (menu *Sonosthesia > Reactive Geometry*; change the builder, not the scene). `Phase7` needs the demo track (*Phase 9 > Import Demo Track*); without it its tests are ignored; do not touch for signals work. The root holds `Sonosthesia.ReactiveGeometry.Demos` (the Phase 1 to 3 controllers and `ReactiveGeometryDemoCatalogue`, the table the scene tests read, with the folder constant `SceneRoot`). The panel settings, theme and style sheet at the root of `Assets/Scenes/ReactiveGeometry` are shared by its scenes and used by the model importer builders |
| `Assets/Scenes/ReactiveGeometry/Phase9` | **Reactive Geometry** Phase 9 (finished 2026-12-20): `01_ShadingBench.unity` (surfaces drawn as Phase 8 drew them beside the remedied ones, struck from code; in the catalogue, action `WaveStrikes`), the four scenes that play a note per touch (`02_SwarmChimes`, `03_TouchPropertiesHeard`, `04_ProbePad`, and `05_DenseSwarm`, the sweep's finest mesh with a fifth to spare; action `TouchNotes`) with their `Patches/` (JSON, written by hand), `SoundMappings/` and `Mappings/` (written by the builder), and `Sweep.unity`, the scene of the capacity sweep's frame-rate pass (not a demo, not in the catalogue), by `ReactiveGeometryPhase9Builder`. `Demos/` holds `Sonosthesia.ReactiveGeometry.Demos.Touch`: `CapacitySweepRunner` and its search, `ShadingBenchStriker`, and for the scenes that sound `TouchScenes` (names and numbers), `TouchScenePatches` (the gesture mapping and the rows of the sound mappings), `TouchScaleFromPitchSet` (the scale adapter), `ProbePadBeat` and `TouchSceneOverlay` (keys and overlay). It refers to procgeo, the bridge, the channels core, the instrument (`Instrument`, `.Pitch`, `.Layout`), the sound engine and the Input System (plan D22); both Reactive Geometry scene test assemblies refer to it and to the same packages |
| `Assets/Scenes/ControlChannels/Phase3` | **Control Channels** Phase 3 demos (`../Docs/ControlChannels/Demos.md` §7): seven scenes and, in `Graphs/`, the graphs of scenes 4 and 5. Scenes 1 to 3, 6 and 7 by `Assets/Editor/ControlChannels/ControlChannelsPhase3Builder.cs`, which holds every Phase 3 scene's names and numbers for the tests; scenes 4 and 5 by `Assets/Editor/ControlChannelsBridge/ControlChannelsPhase3BridgeBuilder.cs`. Menu *Sonosthesia > Control Channels > Phase 3 > Create All* writes the seven. Scenes 1 to 3, 6 and 7 hold no component of another Sonosthesia package; 4 and 5 use the bridge, and 5 procgeo and its bridge too. Scene 7 needs R3: its rule is in `Demos/R3` (`Sonosthesia.ControlChannels.Demos.R3`, compiled only with `com.cysharp.r3`) |
| `Assets/Scenes/ControlChannels/Phase6` | **Control Channels** Phase 6 demos (`../Docs/ControlChannels/Demos.md` §8): `1 Strike Detail` and `2 Touch Detail`, by `Assets/Editor/ControlChannels/ControlChannelsPhase6Builder.cs` (menu *Sonosthesia > Control Channels > Phase 6 > Create All*), which holds their names and numbers for the tests. Channels packages alone. Scene 1 lowers `Physics.bounceThreshold` to 0.2 m/s while it plays (`PhysicsBounceThreshold`) and puts the project's back when it stops |
| `Assets/Scenes/ControlChannels/Phase7` | **Control Channels** Phase 7 demo (`../Docs/ControlChannels/Demos.md` §9): `1 Pitched Targets`, by `Assets/Editor/ControlChannels/ControlChannelsPhase7Builder.cs` (menu *Sonosthesia > Control Channels > Phase 7 > Create All*), which holds its name and numbers for the tests. Channels packages alone. Its scripts (`TargetTapper`, `TargetHopper`, `PitchFlash`, `PitchLabel`) are in `Demos/` |
| `Assets/Scenes/ControlChannels/Phase1`, `Phase2`, `Demos` | **Control Channels** demos (`../Docs/ControlChannels/Demos.md`), generated with their `Materials/` and `Prefabs/` (change the builder, not the scene; the folder constant is `ControlChannelsDemoUtility.SceneRoot`). `Phase1`: five scenes by `Assets/Editor/ControlChannels/ControlChannelsPhase1Builder.cs` (menu *Sonosthesia > Control Channels > Phase 1*). `Phase2`: seven scenes and, in `Graphs/`, the signal graphs of scenes 5 to 7; scenes 1 to 4 by `Assets/Editor/ControlChannels/ControlChannelsPhase2Builder.cs`, which also holds every Phase 2 scene's names and numbers for the tests, and scenes 5 to 7 by `Assets/Editor/ControlChannelsBridge/ControlChannelsBridgeBuilder.cs` (menu *Sonosthesia > Control Channels > Phase 2 > Create All* writes the seven). `Demos/` holds the scenes' handlers and scripts (`Sonosthesia.ControlChannels.Demos`). The Phase 1 scenes and Phase 2's scenes 1 to 4 hold no component of another Sonosthesia package; scenes 5 to 7 use the bridge |
| `Assets/Editor/ControlChannelsBridge` | `ControlChannelsBridgeBuilder` (Control Channels Phase 2) and `ControlChannelsPhase3BridgeBuilder` (Phase 3, scenes 4 and 5, constants in `ControlChannelsPhase3Builder`): the bridge scenes and their graphs, made with `ControlSignalsDemoUtility`, which it calls and does not change. No assembly definition: it compiles into `Assembly-CSharp-Editor` with that utility, as `ReactiveGeometryPhase7Builder` does. Its constants are in `ControlChannelsPhase2Builder`, which the test assemblies can reference (the section's editor and demo assemblies are `autoReferenced` for that) |
| `Assets/Tests/ControlChannels/EditMode`, `PlayMode` | Control Channels scene tests: `Sonosthesia.ControlChannels.SceneTests` (Edit Mode, the hub on a manual clock, targets evaluated by the test) and `Sonosthesia.ControlChannels.PlayModeTests` (each scene ten seconds, captures and readings in `Temp/ControlChannelsScenes`). Both reference the bridge and Control Signals for the bridge scenes, and the scene tests procgeo and the XR and R3 demo assemblies for Phase 3 |
| `Packages/com.sonosthesia.sound` | Sound engine (MIT): `Runtime/Dsp` (primitives, Burst), `Runtime/Engine` (voices, modulation, effects; since Sound phase 8 `Modules`, the modules a slot can hold and the chain of effects made of them), `Runtime/Unity` (the generator host, presets, measurement; since Sound phase 8 `SoundEffects`, effects beside any source, `SoundBus` with `SoundSend`, effects that sources share, and `SemiModularSynthGenerator`, the semi-modular instrument); `Editor` (since Sound phase 5: the importer of `.wavetable` recipes, `Sonosthesia.Sound.Editor`; since phase 8 of `.soundsample` recipes too, each a generator or a WAV file); `Tests/EditMode` (`Sonosthesia.Sound.Tests`), `Tests/PlayMode` (`Sonosthesia.Sound.PlayTests`, live tests on the core alone) |
| `Packages/com.sonosthesia.sound.ui` | UI Toolkit controls (`Runtime/Controls`), the synth panel and its binding (`Runtime/Synth`), Inspector (`Editor`) |
| `Packages/com.sonosthesia.sound.graph` | Sound graphs (Sound phase 9; `../Docs/Sound/Design.md` §2.21): `Runtime/Core` (`Sonosthesia.Sound.Graph`: the model, the catalogue of nodes, the builder, the program, the engine and `GraphPlayer`, which exchanges one program for another while notes sound; no Unity audio), `Runtime/Unity` (`.Unity`: `SoundGraphAsset`, `GraphSynthGenerator`, `SoundGraphEffect`, `GraphHost`), `Runtime/UI` (`.UI`: the panel made from a graph), `Editor` (`.Editor`: the `.soundgraph` drawing, its importer, node classes written to `SoundGraphNodes.Generated.cs`, layout, live values, *Listen*; `Editor/Factory`, the twelve factory graphs as code, an offline player `SoundGraphPlayer` and their bounce), `Factory` (those graphs and their patches, written by that code). The only sound package that knows of graphs; no other refers to it. Tests: `Sonosthesia.Sound.Graph.Tests`, `.Editor.Tests`, `.PlayTests` (live; they enter Play Mode themselves). Graph Toolkit's `Graph` is `GtGraph` there |
| `Assets/Tests/Sound/EditMode` | `Sonosthesia.Sound.SceneTests` (since 2026-12-23): the sound tests that need the scenes, the panels or several packages (`SceneTests`, the touch surfaces, `NotesAcrossResetTests`, `PanelLayoutChecks`); they enter Play Mode themselves. The demo scenes with scripts in `Assets/Scenes/Sound/Demos` have theirs beside them |
| `Packages/com.sonosthesia.sound.midi` | The synthesizers played by MIDI: `MidiSynthInput` receives from any input of the MIDI section on the thread it arrives on, and from every local port when it is given none; `MidiSynthMapper` turns messages into notes and parameters. Since 2026-12-23 it is on `com.sonosthesia.midi` and `com.sonosthesia.midi.rtmidi`, and has no parser or ports of its own |
| `Assets/Scenes/Sound` | Sound scenes, each in the folder of the phase that made it since 2026-12-25 (`Phase1` to `Phase8`, their paths from `SoundFolders.Scene`) (`SynthPlay`, `SynthWorldSpace`, `SubtractiveSynth`, `Probe`, `ControlGallery`, and since Sound phase 4 `VoiceSwarm`, `TouchSurface` and `ScrapeTable`; since Sound phase 5 `WavetablePlay`, `Drift`, `Orbits` and `Storm`; since Sound phase 6 `ShapePlay`; since Sound phase 8 `EffectBench`, which plays `Assets/Music` and is therefore in no build and no scene menu, and `SemiModularPlay`; since Sound phase 9 `Phase9/GraphPlay`, by `SoundSceneBuilders.Graphs.cs`, whose path is not in `SoundFolders` and which is in no scene menu; its scripts and their tests are in `Phase9/Demos`, `Sonosthesia.Sound.Graph.Demos` and `.Demos.Tests`), rebuilt by `Assets/Editor/SoundSceneBuilders.cs` (**Sonosthesia > Sound > Scenes**). `Demos/` (Sound phase 4) holds the scripts only the demo scenes use (`Sonosthesia.Sound.Demos`, for example `VoiceSwarm`, and since Sound phase 5 the environment kit, the three environments' scripts and `SceneSoundMeasurement`, which measures a scene in the player with `-soundScene`) and their tests (`Demos/Tests`, `Sonosthesia.Sound.Demos.Tests`, with the `SceneTests` of the phase 4 and 5 demo scenes); `PhaseN/Materials/` the materials the builders write |
| `Assets/Scenes/SampleScene.unity` | The URP template's scene and the project's template default scene. Since Sound phase 4 (M16) the Build Settings list the sound play scenes (since Sound phase 8 ten: `SynthPlay`, `WavetablePlay`, `TouchSurface`, `VoiceSwarm`, `ScrapeTable`, `Drift`, `Orbits`, `Storm`, `ShapePlay`, `SemiModularPlay`, written by *Sonosthesia > Sound > Scenes > Set Build Settings*: their scene menu loads scenes by name), then this one, disabled; kept at the root until the owner decides what to do with it (`../Docs/Sound/Backlog.md`) |
| `Assets/Editor/SoundGraphPlayerBuild.cs` | The Mac player of `GraphPlay` alone (`Builds/GraphPlay`); `-graphCheck <file>` makes it play every graph, write the result and quit |
| `Assets/Editor/SynthPlay*Build.cs` | Android APK and Windows player builds of the ten sound play scenes (nine until Sound phase 8) (*Build the Demo Scenes for Android / Windows (development)*), starting in `SynthPlay`, written to `Builds/` (not in git) |
| `Assets/Probe`, `Native/` | Phase 1 pipeline probe and its comparison kernels (`Sonosthesia.Sound.Probe`); `Native/build.bat` builds the C++ DLLs into `Assets/Plugins/x86_64` (not in git) |
| `Assets/UI` | Panel settings and theme of the sound scenes |
| `Packages/com.sonosthesia.sound/Factory/Patches` | The factory patches (under `Assets/Patches` until Sound phase 7, 2026-12-24); since Sound phase 8 `SemiModular/`, the 32 of the semi-modular instrument |
| `Packages/com.sonosthesia.sound/Factory/Samples` | The eight factory samples (Sound phase 8): recipes in JSON, rendered by `SampleGenerators` when they are imported, and `FactorySamples.asset`, the set |
| `Packages/com.sonosthesia.sound/Factory/Wavetables` | (Under `Assets/Wavetables` until Sound phase 7.) The sixteen factory wavetable recipes (Sound phase 5, M2): small JSON files, imported into tables in `Library` by `WavetableImporter`, and `FactoryWavetables.asset`, the set of the sixteen, written by the `WavetablePlay` builder (M13) |
| `Assets/Music` | Three tracks any section may play, each as its mix, four stems and `.xas` analysis, in Git LFS (2026-12-24, for `../Docs/Visuals`) |
| `Packages/com.sonosthesia.visuals` | Visuals (`../Docs/Visuals/Design.md` §2): `Runtime/Core` (`Sonosthesia.Visuals`: controls, events and points of a visual effect or a material; `Runtime/Shaders/VisualPoints.hlsl`), `Runtime/Signals` (`VisualControlSlots`), `Runtime/Channels` (`ChannelVisualEvents`, `ChannelVisualPoints`); the last two do not refer to each other. `Tests/EditMode` (`Sonosthesia.Visuals.Tests.EditMode`, 30 tests) |
| `Assets/Editor/Visuals` | `Sonosthesia.Visuals.Demos.Editor`: `VisualsSamples` (copies Unity's samples with new GUIDs), `VisualsOpeners` (what is changed in each), `SignalGraphKit` (writes the signal graphs), `VisualsPhase1Builder` (three files; menu *Sonosthesia > Visuals > Phase 1*). `Graphs` and `ShaderGraphs` hold two assemblies named as Unity's own test assemblies on purpose: the names give access to the internal classes of the graph editors. Do not rename them |
| `Assets/Scenes/Visuals` | **Visuals** demos (`../Docs/Visuals/Demos.md`): `Demos` (the stage the scenes share, its finger, balls and field), `Phase1` (generated; change the builder, not the scene or the copied samples) |
| `Assets/Tests/Visuals/EditMode`, `PlayMode` | `Sonosthesia.Visuals.SceneTests` (105) and `Sonosthesia.Visuals.PlayModeTests` (37, about four minutes: run them in parts by name; they copy Unity's originals to `Assets/TestTemporary` and delete them). `VisualsMeasurements`, explicit, category `VisualsPerformance`, measures cost and delay |
| `Packages/com.sonosthesia.xr` | XR Interaction (`../Docs/XRInteraction/Design.md` §4): `Runtime/Core` (`Sonosthesia.XR`: workspace, history, the mathematics of a pull, no Toolkit), `Runtime/Toolkit` (the rig, holds, handles, on the XR Interaction Toolkit), `Runtime/UI` (`XRPanel`, its pages and controls, its style sheet; `XRPanelSettings.asset` is written by the scene builder), `Runtime/Channels` (the rig as touch actors), `Runtime/Simulation` (`ScriptedDevices`) |
| `Packages/com.sonosthesia.xr.instrument` | An instrument of Virtual Instrument held, reshaped (`LayoutEditing`) and tuned from the panel (`InstrumentPage`) |
| `Assets/Scenes/XRInteraction`, `Assets/Editor/XRInteraction` | **XR Interaction** demos (`../Docs/XRInteraction/Demos.md`): `Phase1` (three scenes, generated by `XRInteractionPhase1Builder`), `Shared` (the rig's prefab, materials), `Demos` (what a scene does by itself, and who moves the simulated devices) |
| `Assets/Tests/XRInteraction` | `PlayMode` (`Sonosthesia.XRInteraction.SceneTests`), `Spikes` (explicit) |
| `Assets/Samples/XR Interaction Toolkit`, `Assets/XRI` | The Toolkit's input actions and simulator, imported by Unity, and its settings. Not edited |
| `Assets/Settings` | URP assets and volume profiles shared by every scene |
| `Assets/Scenes/ModelImporter`, `Assets/Models` | Model importer demo scenes (built by `Assets/Editor/ModelImporterDemoBuilder.cs`, `ModelImporterPathDemoBuilder.cs`, `ModelImporterGlowDemoBuilder.cs`, which also generates a Shader Graph through `ShaderGraphWriter.cs`, `ModelImporterClipDemoBuilder.cs`, `ModelImporterRegionDemoBuilder.cs`, `ModelImporterPerformanceDemoBuilder.cs` and `ModelImporterCurveDemoBuilder.cs`, `ModelImporterFieldDemoBuilder.cs`, which also writes the field Shader Graphs through `ShaderGraphWriter.cs`'s helpers, and `ModelImporterShapeDemoBuilder.cs`) and the `.rglb` models they use (built by `../Blender/build.py`; do not edit by hand) |

## Build and test (Unity CLI against a running Editor)

The CLI is at `~/.unity/bin/unity` on the Mac, the development machine
since 2026-12-18, and at `~/AppData/Local/Unity/bin/unity` on Windows;
run it from `Unity/` (or pass `--project-path`). It talks to the open Editor through the
Pipeline package. Only one Editor can have the project open: check
`status` before launching, and share the running Editor with any other
session.

```bash
U=~/.unity/bin/unity                        # Windows: ~/AppData/Local/Unity/bin/unity
$U status                                   # is an Editor running? (port 7800)
$U open . --until-ready                     # launch if not

# Compile after editing C#; poll until completed/up_to_date. Errors come back as JSON.
$U command script eval --code "UnityEditor.AssetDatabase.Refresh(); return 1;" --json
$U command script recompile --json
$U command script recompile_status --json   # {"status":"completed","failed":false,"errors":[...]}

# EditMode tests (output is JSON lines, one object per test with "status")
$U command test run --mode editor --filter Sonosthesia.Signals.Tests.EditMode --filter-type Assembly --json
$U command test run --mode editor --filter <Full.Test.Name> --filter-type TestName --json

# Run a menu item (e.g. regenerate a demo scene), then read new warnings/errors
$U command editor invoke_menu --path "Sonosthesia/Control Signals/Phase 4/Create Pulse Envelope Demo"
$U command console get --level warn --tail 50 --json
```

Notes:

- **Reloads.** During a domain reload the Pipeline is briefly unreachable
  (`PIPELINE_UNREACHABLE`, or "closed the connection"). Wait for
  `recompile_status` to answer, then retry. Don't treat this as a failure.
- **`unity recompile`** refuses while compile errors exist; use
  `command script recompile` plus `recompile_status` instead.
- **Refresh first.** `command script recompile` can answer `idle` without
  compiling files edited outside the Editor. Run `AssetDatabase.Refresh()`
  through `script eval` first, as above. If in doubt, compare the
  timestamps in `Library/ScriptAssemblies`.
- **Compile errors at startup.** An Editor launched while a script has a
  compile error stops at the Safe Mode prompt, and `unity open
  --until-ready` never returns. Compile in the running Editor before
  closing it.
- **`unity test`** starts its own Editor and refuses while the project is
  open. With `-nographics`, the ProcGeo GPU tests fail ("Kernel not
  found"), so use the running, graphics-enabled Editor.
- **PlayMode tests** need `--mode playmode --async-tests true` and
  polling (`unity command test status --json` until `"status":"completed"`),
  because entering Play Mode reloads the domain. A `[UnityTest]` fed by
  `TestCaseSource` needs `.Returns(null)` on each `TestCaseData`, or
  NUnit fails it with *Method has non-void return value*.
- **Edit Mode does not tick in the background.** With the Editor not
  the active application, `EditorApplication.QueuePlayerLoopUpdate` does
  nothing, so a seek made from the command line does not reach a target
  or a text component. Call `Evaluate` (and the text components'
  `Refresh`) yourself, as the scene tests do.
- **Explicit tests** (the skinning cost spike, `SkinningCostSpike`, which
  takes minutes, and the XAS version 2 cost measurements,
  `Xas2CostMeasurements`, which need a real track in `../../music` or in
  the folder named by `XAS2_MEASUREMENT_FOLDER`) are only selected with
  `--include-explicit true`.
- **Files written while the Editor starts.** A script created during the
  Editor's first import can get a `.meta` and still be left out of
  compilation (`CompilationPipeline.GetAssemblies` does not list it, and
  `AssetDatabase.GetMainAssetTypeAtPath` is null). Touching it does not
  help; moving it with `AssetDatabase.MoveAsset` (and back) does.
- **No sleep loops.** Use `until <check>; do sleep 3; done` rather than
  long `sleep`s.
- **After installing a package, restart the Editor before trusting
  allocation tests.** After the R3 install (2026-12-17) the Editor
  session allocated 456 bytes on a background thread every 15.6 ms,
  and 20 allocation tests across channels and procgeo failed with 456
  bytes or a multiple; all passed after a restart
  (`../Docs/ControlChannels/Design.md` §20.16).
- **XR packages** (XR Hands 1.10.0, XR Management 6.0.0, OpenXR
  1.19.0, installed 2026-12-17) are in the project but XR never starts
  by itself: no scene or test may turn on *Initialize XR on Startup*
  or give the Android target a loader. `XRNotStartedTests`
  (`Sonosthesia.Channels.XR.Tests.PlayMode`) fails if XR runs after
  entering Play Mode.
- **NuGet packages** go to `Packages/nuget-packages`, not `Assets/`:
  under `Assets/`, `NuGet.config` sent the preview importer into a
  loop of errors. NuGetForUnity's DLLs are auto-referenced.
- **New package folders.** A new folder under `Packages/` is not seen by a
  recompile. Run `$U command script eval --code "UnityEditor.PackageManager.Client.Resolve(); return 1;"`
  and wait for its `.meta` files to appear.
- **Assets and new scenes.** `EditorSceneManager.NewScene` and `OpenScene`
  unload assets nothing refers to. In builders, load assets after creating
  the scene, or a loaded asset compares equal to `null` afterwards.
- **First launch takes long.** `unity open . --until-ready` gives up
  after 300 s; a first import of the whole project takes longer. Then
  wait with `$U status --until-ready --timeout 1800`.
- **Headless Editors.** Sound tests, live ones included, pass in a
  headless Editor (`Unity.exe -batchmode -projectPath <Unity> -logFile
  <log>` started in the background without `-quit`, then `status
  --until-ready`; close it with `unity close <Unity> --if-saved`; on the
  Mac the binary is
  `/Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/MacOS/Unity`). The
  ProcGeo GPU tests do not (see `unity test` above). The sound phase
  logs (`../Docs/Sound/Done/`) record the commands that worked.

After any change to a package's references or to a component's fields,
run `Sonosthesia.Testing.Tests.EditMode` (126 passed on 2026-12-23, a few
seconds): the dependency graph and the run-time fields of every package.
The counts below are those of the dates they name; on 2026-12-23 the
dependency tests moved there from seven assemblies, which count that many
fewer (`../Docs/General/CodeHealth.md` X3).

After the code health work ([`../Docs/General/CodeHealth.md`](../Docs/General/CodeHealth.md)
§11; 2026-12-23, the running windowed Editor on the Mac) the counts were:

| Section | Passed |
| --- | --- |
| Testing, shared | `Testing` 126; `Json` 23; `Pitch` 17 |
| Control Channels | `Channels` 173; `Channels.Interaction` 64, `.PlayMode` 89, `.InputSystem` 5; `Channels.R3` 9; `Channels.XR` 8, `.PlayMode` 1; `Channels.Signals` 53; `ControlChannels.SceneTests` 79; `ControlChannels.PlayModeTests` 25 (`5 Deform` with them, now that procgeo's shaders give no warning on Metal) |
| Control Signals | `Signals` 468, `.Tests.Spikes` 6; `Signals.Slots` 39; `Signals.Timeline` 10, `.Tests.Spikes` 4; `Signals.Xas` 112; `Signals.Xas.Text` 6; `Xas` 41; `ControlSignals.SceneTests` 39, 31 skipped (no demo track); `ControlSignals.PlayModeTests` 2, 17 skipped (no demo track) |
| Reactive Geometry, model importer | `ProcGeo` 374, and `Simulation_RemainsAtRestWithoutImpulse` failing on Metal as before; `ProcGeo.Tests.PlayMode` 10; `ProcGeo.Signals` 6; `ProcGeo.Channels` 22; `ModelImporter` 132, its scene tests 3; `ReactiveGeometry.SceneTests` 41, 2 skipped, `Phase6/01_BranchGraphs` failing on Metal as before; `ReactiveGeometry.PlayModeTests` 25, 1 skipped |
| MIDI | `Midi` 69; `Midi.Channels` 11; `Midi.RtMidi` 15; `Midi.SceneTests` 15; `Midi.PlayModeTests` 5 |
| Link | `Link` 150, 1 skipped; `Link.Channels` 25; `Link.Graph` 44; `Link.Graph.Editor` 28; `Link.SceneTests` 63; `Link.Phase4.Spikes` 11 |
| Sound | `Sound.Tests` 890; `Sound.PlayTests` 92, `DirectPathTests.ClockIsMonotonic` failing on 3 late events (all 93 in an earlier run that day); `Sound.Midi` 9; `Sound.Midi.PlayTests` 6; `Sound.UI` 113; `Sound.SceneTests` 19, `WavetablePlayWorks` failing in a nearly square Game view as before; `Sound.Demos.Tests` 26, `OrbitsWorks` failing on late events in the full run and passing alone; `Sound.Probe` 12, 3 skipped (no native DLLs) |
| Virtual Instrument | `Instrument.Pitch` 90; `Instrument.Layout` 57 (403 at the close of Phase 3, 2026-12-26, with `Instrument.Layout.Splines` 69); `Instrument` 37; `VirtualInstrument.SceneTests` 43 (55 at the close of Phase 3) |

In the last runs of that day the Editor, up since before two packages
were added, allocated 456 bytes on a thread of its own about every 10 ms
with nothing running. Six allocation tests failed on multiples of 456
(`Xas2ReaderTests.Evaluation_DoesNotAllocate`,
`Xas2EditorTests.Preview_IsWithinTheBudget`, three
`SimulationPerformanceTests` and Control Channels' Play Mode
`Collisions_ScriptsAllocateNothing...`); they are counted as passed above
because each passed earlier that day. Run them again after a restart of the
Editor (see *After installing a package* above).

The explicit tests (measurements, spikes, the release hub, Live) were not
run for it, except that the golden renders are among `Sound.PlayTests`.

Test assemblies to run after Sound changes (`../Docs/Sound/Demos.md` §16
says what each covers):

| Assembly | Count (2026-12-18, at the close of Sound phase 5, Unity 6000.7.0f1, windowed Editor on Windows; the machine locked unless said; the close of phase 4, 2026-12-16, headless and unlocked, in brackets) |
| --- | --- |
| At the close of Virtual Instrument Phase 4 (2026-12-26, the running windowed Editor on the Mac, unlocked, through the Unity CLI), which changed the hosts, the macros and the factory patches | One run, no failure: `Sound.Tests` 1246 passed, 2 skipped; `PlayTests` 212 (11 minutes); `UI.Tests` 137; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 40; `Sound.Graph.Tests` 246, `.Editor.Tests` 190, `.PlayTests` 21, `.Demos.Tests` 2; `Sound.Channels.Tests.EditMode` 78 |
| At the close of Sound phase 9 (M15, 2026-12-25 to 26, the running windowed Editor on the Mac, unlocked, through the Unity CLI) | Three whole runs in a row, no failure: `Sound.Tests` 1213 passed, 2 skipped; `PlayTests` 177; `UI.Tests` 132; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 40; `Probe.Tests` 12, 3 skipped (no native DLLs); `Sound.Graph.Tests` 246, `Sound.Graph.Editor.Tests` 190, `Sound.Graph.PlayTests` 21, `Sound.Graph.Demos.Tests` 2; beside them `Testing.Tests.EditMode` 153, `Instrument.Tests.EditMode` 37, and once `VirtualInstrument.SceneTests` 55. Explicit, passed: the graphs' four measurements (category `SoundPerformance`). A run takes about 30 minutes, `PlayTests` class by class; close every graph window first |
| At Sound phase 9 M14 (2026-12-25, the same Editor) | `Sound.Graph.Editor.Tests` 190 (`SoundGraphToolbarTests`); `Sound.Graph.Tests` 246, `.PlayTests` 21, `.Demos.Tests` 2, `Sound.UI.Tests` 132, `Testing.Tests.EditMode` 153. The others not run again: nothing of theirs changed |
| At Sound phase 9 M13 (2026-12-25, the same Editor) | New: `Sound.Graph.Demos.Tests` 2 passed (every graph of the list played live, about 40 s). `Sound.Graph.PlayTests` 21; `Sound.Graph.Tests`, `Sound.Graph.Editor.Tests`, `Testing.Tests.EditMode` and the other sound assemblies as at M12 below, `UI.Tests` 132 |
| At Sound phase 9 M12 (2026-12-25, the same Editor) | `Sound.Graph.Tests` 246 passed, `Sound.Graph.Editor.Tests` 189 (`FactoryGraphTests` 141 of them, about a minute, twelve golden renders among them), `Sound.Graph.PlayTests` 19, `Testing.Tests.EditMode` 153. Explicit: `EachPlaysAtLeastFourTimesFasterThanItSounds` (category `SoundPerformance`). The other sound assemblies as at M10 below, but `UI.Tests` 132 only once every graph window was closed. **Close them before a test run**: Graph Toolkit may ask whether to save a graph, saved or not, and the Editor stands still until someone answers |
| At Sound phase 9 M11 (2026-12-25, the same Editor) | `Sound.Graph.Tests` 246 passed, `Sound.Graph.Editor.Tests` 48, `Sound.Graph.PlayTests` 19; every other assembly as at M10 below. `GraphLiveEditTests` skip themselves while another graph window has unsaved edits |
| At Sound phase 9 M10 (2026-12-25, the running windowed Editor on the Mac, unlocked) | New: `Sound.Graph.Tests` 247 passed, `Sound.Graph.Editor.Tests` 37, `Sound.Graph.PlayTests` 19 (live, about 50 s). As at the close of phase 8: `Sound.Tests` 1213, 2 skipped; `PlayTests` 177; `UI.Tests` 132; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 40; `Probe.Tests` 12, 3 skipped; `Instrument.Tests.EditMode` 37. `Testing.Tests.EditMode` 153. `PlayTests` takes about thirteen minutes: give the command a longer `--timeout`, or run it class by class; one that ends at 600 s leaves the Editor playing, and the next run is refused |
| At the close of Sound phase 8 (M19, 2026-12-25, the running windowed Editor on the Mac, unlocked, through the Unity CLI) | Three whole runs in a row: `Sound.Tests` 1213 passed, 2 skipped; `PlayTests` 177; `UI.Tests` 132; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 40; `Probe.Tests` 12, 3 skipped (no native DLLs); beside them `Testing.Tests.EditMode` 148, `Instrument.Tests.EditMode` 37 and `VirtualInstrument.SceneTests` 55. No failure in any run. Explicit, passed: the three mood tests of the environments, about four minutes each. A run of all of them takes about 28 minutes |
| At Sound phase 8 M16 (2026-12-25, the running windowed Editor on the Mac) | `Sound.Tests` 1213 passed, 2 skipped; `PlayTests` 177; `UI.Tests` 132; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 28; `Probe.Tests` 12, 3 skipped; `Testing.Tests.EditMode` 148; `Instrument.Tests.EditMode` 37; `VirtualInstrument.SceneTests` 55. Open a saved scene before each run: after an untitled one the run is refused, and the status still shows the earlier result |
| At Sound phase 8 M7 (2026-12-25, the same Editor) | `Sound.Tests` 1007 passed; `PlayTests` 144; `UI.Tests` 119; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 20; `Demos.Tests` 28; `Probe.Tests` 12, 3 skipped; `Testing.Tests.EditMode` 148; `Instrument.Tests.EditMode` 37; `VirtualInstrument.SceneTests` 55. Give `Probe.Tests` more than a minute: a run cut short leaves the Editor playing an untitled scene |
| At the close of Sound phase 7 (2026-12-24, the running windowed Editor on the Mac, through the Unity CLI) | Three whole runs in a row, each the same: `Sound.Tests` 896 passed; `PlayTests` 103 (the 8 golden renders among them); `UI.Tests` 115; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 20; `Demos.Tests` 27; `Probe.Tests` 12, 3 skipped (no native DLLs). Beside them `Sonosthesia.Testing.Tests.EditMode` 148, `Sonosthesia.Instrument.Tests.EditMode` 37 and `Sonosthesia.VirtualInstrument.SceneTests` 55. New: `HostFaultTests` (events of one moment, and events sent after a pause in a frame, are not late); explicit, category `SoundPerformance`: `PatchCostTests` (every factory patch at eight notes) and `WavetableEffectTests.CostCard` (what each block costs). A run of all eight sound assemblies takes about 19 minutes, the machine unlocked |
| At the close of Sound phase 6 (2026-12-19, headless Editor on the Mac) | `Sound.Tests` 881 passed at M8, and `MeasuredTimesFollowTheFactors` (M9) since (882); `PlayTests` 118: 114 passed, 4 failed as before the phase in a headless Editor on the Mac, the 8 golden renders among those passed; `UI.Tests` 114 passed; `Demos.Tests` 27: 25 passed, `OrbitsWorks` and `StormWorks` on late events (`StormWorks` passed alone; `OrbitsWorks` failed at M0 too); `Midi.Tests` 21 and `Probe.Tests` 12 passed, 3 skipped, at M0. Explicit: `SoundSpike`, `SoundPerformance` and `P6M9` |
| `Sonosthesia.Sound.Tests` | 778 passed (491). The golden renders are in `PlayTests` (`GoldenRenderTests`, Edit Mode): the wavetable instrument's is frozen (`0xB917648774699046` since phase 7), and a change that needs a new hash is the owner's decision. The wavetable voice's cost budgets are explicit (category `SoundPerformance`), and met since phase 7 corrected them. The two speed budgets (`EightVoicesWithEffectsRenderFasterThanRealTime`, `EightVoicesWithEightSlotsRenderFasterThanRealTime`, at least 20 times real time) measured 33 to 37 times at the close of phase 3; on 2026-12-15 they measured 16 to 20 and failed; since phase 7 they compare with a fixed piece of arithmetic instead |
| `Sonosthesia.Sound.PlayTests` (live tests enter Play Mode themselves; run with `--mode editor`) | 113: unlocked, 112 passed, the churn test (corrected in phase 7) the one failure; locked, 98 (the eight golden renders and the nine `SceneTests` among them), the 15 failures all live timing (81 passed, every live test included). **With the machine locked** (a `LogonUI` process), the Editor stalls and the live tests fail on late events: run them unlocked |
| `Sonosthesia.Sound.SceneTests` (`Assets/Tests/Sound/EditMode`) and `Sonosthesia.Sound.Midi.PlayTests`, run as `PlayTests` is | 20: 19 passed on 2026-12-23, `WavetablePlayWorks` failing because the Game view was nearly square (rows overlap by 1.3 px at 1486 × 1273; fixed in phase 7); `Midi.PlayTests` 6 passed. Part of `PlayTests` until 2026-12-23, so counted there above |
| `Sonosthesia.Sound.UI.Tests` | 114 passed (83) |
| `Sonosthesia.Sound.Midi.Tests` | 21 passed (21) |
| `Sonosthesia.Sound.Demos.Tests` (`Assets/Scenes/Sound/Demos/Tests`, Sound phase 4: the demo scenes' tests, offline and live; the live ones enter Play Mode themselves, run with `--mode editor`, machine unlocked) | 25: 24 passed (unlocked at the start, locked by the end; `SixVoicesStreamedLiveEqualOffline` short of frames, corrected in phase 7); locked, 23 (17 passed). `Drift` has a band of its own since phase 7. Since phase 5 with the environment kit and the `Drift`, `Orbits` and `Storm` scene tests; explicit, with the machine unlocked: the three mood descriptor tests (about four minutes each) and `StormAtFullEnergyStaysFinite` (about sixteen) |
| `Sonosthesia.Sound.Probe.Tests` (ignored without the native DLLs of `Native/build.bat`, which git does not keep: rebuild them after changing a `Dsp` primitive the kernels use) | 15 passed (15; the DLLs were present) |

Test assemblies to run after Control Channels changes
(`../Docs/ControlChannels/Demos.md` §10 says what the scene tests
cover):

| Assembly | Count (2026-12-17, at the close of Control Channels Phase 3, Unity 6000.7.0f1, windowed Editor on Windows; where a row says so, 2026-12-19 at the close of Phase 6, windowed Editor on the Mac) |
| --- | --- |
| At the close of Phase 7 (2026-12-20, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Channels.Tests.EditMode` 174 passed (the pitched schemas); `Sonosthesia.Channels.Interaction.Tests.EditMode` 69 (`PitchedContactTests`); `.PlayMode` 89 (`PitchedCollisionTests`); `Sonosthesia.Channels.Signals.Tests.EditMode` 53; `Sonosthesia.Channels.R3.Tests.EditMode` 9; `Sonosthesia.Channels.XR.Tests.EditMode` 8; `Sonosthesia.ControlChannels.SceneTests` 79 (Phase 7's 2); `Sonosthesia.ControlChannels.PlayModeTests` 25: 24 passed, Phase 3's `5 Deform` failing on the Metal shader warnings as before. Run with them, since Phase 7 changed `LinkPitchedSchemas`: `Sonosthesia.Link.Channels.Tests.EditMode` 26 and `Sonosthesia.Link.SceneTests` 48 passed; `Sonosthesia.Instrument.Tests.EditMode` 38 passed |
| `Sonosthesia.Channels.Tests.EditMode` | 170 passed (with the operations and the dependency tests, since 2026-12-23 in `Sonosthesia.Testing.Tests.EditMode`), plus explicit measurements, category `ChannelsPerformance` (`--filter ChannelsPerformance --filter-type Category --include-explicit true`, which also runs the bridge's, the touch step's, the R3 adapter's and the scenes'; reports in `Temp/ChannelsPerformance`; all 22 passed on 2026-12-17). Allocation is measured with `AllocationProbe` (*GC Allocated In Frame*), never `GC.GetAllocatedBytesForCurrentThread`. That recorder also counts the Editor's other threads, which allocate about 3.5 KB/s by themselves: long windows count the frames that allocate rather than the bytes (`../Docs/ControlChannels/Design.md` §20.18) |
| `Sonosthesia.Channels.Signals.Tests.EditMode` (the bridge) | 53 passed, plus 2 explicit (`BridgePerformanceTests`) |
| `Sonosthesia.Channels.Signals.Tests.Spikes` | 4 passed (the four spikes of Phase 2, kept as a record) |
| `Sonosthesia.Channels.Interaction.Tests.EditMode` | Phase 6: 61 passed (the Input System provider's tests run with `InputTestFixture`; endpoints, gates, groups, kill zones, touch, the touch detail of Phase 6), plus explicit `TouchPerformanceTests`, `TouchSpikes` (S3) and `ContactDetailPerformanceTests` (S2, the touch step) |
| `Sonosthesia.Channels.Interaction.Tests.PlayMode` (`--mode playmode --async-tests true`) | Phase 6: 85 passed (the collision detail: 63 strikes and the rest, physics stepped by the test), plus explicit `ContactSpikes` (S1, S5; reports in `Temp/ChannelsSpikes`) and the M4 and M8 measurements of `CollisionDetailTests` |
| `Sonosthesia.Channels.R3.Tests.EditMode` | 9 passed, plus explicit measurements. Compiled only with R3 |
| `Sonosthesia.Channels.R3.Tests.Spikes` | 1 passed (the M1 spike, kept as a record) |
| `Sonosthesia.Channels.XR.Tests.EditMode` | 8 passed (scripted providers; no headset) |
| `Sonosthesia.Channels.XR.Tests.PlayMode` (`--mode playmode --async-tests true`) | 1 passed (`XRNotStartedTests`) |
| `Sonosthesia.ControlChannels.SceneTests` | Phase 6: 77 passed (Phase 1's 15, Phase 2's 29, Phase 3's 30, Phase 6's 3), plus explicit (Phase 2 scene 6 at 8, 64 and 256 objects; the Phase 3 scenes' frame costs). A scene open in the Editor is skipped: open a new scene after running a builder |
| `Sonosthesia.ControlChannels.PlayModeTests` (`--mode playmode --async-tests true`, about 5 minutes) | Phase 6, on the Mac: 24, 23 passed: the twenty-one scenes ten seconds each, Phase 1 scene 3 bursts and allocation, Phase 2 scene 6 free objects; Phase 3's `5 Deform` fails on the Mac on procgeo's Metal shader warnings, as before Phase 6 (`../Docs/ControlChannels/Backlog.md` §8). Plus explicit: the M4 measurement on Phase 1's scene 3. Once during Phase 3 a run gave 21 passed and 1 failed, not identified; the reruns passed |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` | 6 passed (Phase 3's scene 5 uses it) |

The bridge's nodes are also checked by `Sonosthesia.Signals.Tests.EditMode` (its tooltip and layout tests find every node type in every package): 141 passed at the close of Control Channels Phase 3, and again during Phase 6. Control Channels changes nothing in the signals packages; `git diff` there stays empty.

Test assemblies to run after MIDI changes (`../Docs/MIDI/Demos.md` §7
says what the scene tests cover):

| Assembly | Count (2026-12-17, at the close of MIDI Phase 1, Unity 6000.7.0f1, windowed Editor) |
| --- | --- |
| `Sonosthesia.Midi.Tests.EditMode` | 74 passed, plus explicit measurements, category `MidiPerformance` (`--filter MidiPerformance --filter-type Category --include-explicit true`, which also runs the bridge's; reports in `Temp/MidiPerformance`; all 4 passed). Allocation is measured with `AllocationProbe` (*GC Allocated In Frame*) |
| `Sonosthesia.Midi.Channels.Tests.EditMode` (the bridge) | 11 passed, plus 1 explicit (`MidiBridgePerformanceTests`) |
| `Sonosthesia.Midi.RtMidi.Tests.EditMode` (ports, against `ScriptedPortLibrary`) | 11 passed |
| `Sonosthesia.Midi.SceneTests` | 15 passed. A scene open in the Editor is skipped: open a new scene after running the builder |
| `Sonosthesia.Midi.PlayModeTests` (`--mode playmode --async-tests true`) | 5 passed |
| `Sonosthesia.Channels.Tests.EditMode` (regression) | 170 passed: the bridge changes nothing there |

Test assemblies to run after Link changes (`../Docs/Link/Demos.md`
says what the scene tests cover). Run `cargo test --workspace` in
`../Link` too after changing the hub, the mock or the protocol, and
rebuild the hub and the mock in release (`cargo build --release -p
link-hub -p link-mock`) before the explicit tests, which start them.
On the Mac (since Link Phase 2) no Editor was kept open: the tests ran
with `~/.unity/bin/unity test . --mode EditMode --filter <name> -o
<xml> --non-interactive`, which starts its own Editor. A filter that
matches by name (`Sonosthesia.Link`) selects the explicit tests too.
**It hides compile errors**: it says only that Unity exited with code
1 or 2. To read them, run the Editor itself, `Unity -batchmode
-projectPath . -runTests -testPlatform EditMode -testFilter <name>
-testResults <xml> -logFile <log>`, and read the log:

| Assembly | Count (2026-12-19, at the close of Link Phase 2, Unity 6000.7.0f1, batch Editors on the Mac; the close of Phase 1, 2026-12-18, windowed on Windows, in brackets) |
| --- | --- |
| `Sonosthesia.Link.Tests.EditMode` | 93 passed (93) (the fixtures both ways, the client against the scripted hub, allocation), plus explicit tests of category `LinkPerformance` (`--filter LinkPerformance --filter-type Category --include-explicit true`, which also runs the scenes'): the spikes, the end-to-end tests against the release hub and mock, and `LinkMeasurements` (M14), two of which enter Play Mode themselves (the project does not reload the domain on entering Play Mode); reports in `Temp/LinkPerformance`. Each passed when it was last run, one by one, during Link Phase 1 (2026-12-17 and 2026-12-18), except `M7_TheBrowserFindsTheRealHub`, never run: it needs the hub on the network, and the firewall prompt is the owner's to answer. Running the whole category runs it too; until the owner has answered, run the others by name. At the close of Phase 2 the 11 explicit tests ran with the rest: 10 passed, and `M7_TheBrowserFindsTheRealHub` failed. `M14_AllocationInPlayMode` measures Live's session instead of the mock when `LINK_LIVE_HUB` names a hub that Live is connected to. Allocation is measured with `AllocationProbe` (*GC Allocated In Frame*) |
| At the close of Link Phase 5 (M10, 2026-12-23, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 158 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 26; `Sonosthesia.Link.Channels.Editor.Tests` 26; `Sonosthesia.Link.Graph.Tests.EditMode` 54; `Sonosthesia.Link.Graph.Editor.Tests` 33; `Sonosthesia.Testing.Tests.EditMode` 126; `Sonosthesia.Link.SceneTests` 63. Explicit, after `Link/hub.sh build` and with no hub running: `LinkEarlierScenesTests` 22 (under two minutes), `AGraphIsSentToTheReleaseHub`, `TheReleaseHubIsStartedReadAndStopped`, and `TheCostOfTheWindow`, which wants the Link window closed. `cargo test --workspace` in `../Link` 157 passed; `npm test` 63 |
| At Link Phase 5 M9 (2026-12-23, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 158 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 26; `Sonosthesia.Link.Channels.Editor.Tests` 26; `Sonosthesia.Link.Graph.Tests.EditMode` 54 (its allocation test failed on some earlier runs, on multiples of 456 B); `Sonosthesia.Link.Graph.Editor.Tests` 33; `Sonosthesia.Testing.Tests.EditMode` 126; `Sonosthesia.Link.SceneTests` 63 at M7. Explicit, with no hub running: `TheReleaseHubIsStartedReadAndStopped`. A run may leave an untitled scene open, which stops the next one: open a saved scene between them. `cargo test --workspace` in `../Link` 154 passed; `npm test` 63 |
| At Link Phase 5 M5 (2026-12-23, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 158 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 26; `Sonosthesia.Link.Channels.Editor.Tests` 23 (one enters Play Mode); `Sonosthesia.Link.Graph.Tests.EditMode` 52 of 54, two allocation tests failing on multiples of 456 B, which the Editor allocates by itself (one of them passes alone); `Sonosthesia.Link.Graph.Editor.Tests` 29; `Sonosthesia.Link.SceneTests` 63; `Sonosthesia.Testing.Tests.EditMode` 126. `cargo test --workspace` in `../Link` 151 passed, run with nothing beside it; `npm test` 57 |
| At the close of Link Phase 4 (2026-12-23, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 30; `Sonosthesia.Link.Graph.Tests.EditMode` 46; `Sonosthesia.Link.Graph.Editor.Tests` 29; `Sonosthesia.Link.Phase4.Spikes` 11; `Sonosthesia.Link.SceneTests` 63 passed. The explicit tests as at M11 and M12 below. `cargo test --workspace --no-fail-fast` in `../Link`: 144 passed, 13 ignored, the clock test under load failing (`../Docs/Link/Backlog.md` §5); `npm test` in `../Link/Hub/app` 56 passed |
| At Link Phase 4 M12 (2026-12-23, the same Editor) | `Sonosthesia.Link.SceneTests` 63 passed (the Game view nearly square: the scripted strokes now follow its shape); explicit, against the release hub and mock: `LinkEarlierScenesTests` 18 passed, `M5_TheTestPatternLightsTheMonitor`, `M13_TheSessionSceneDrivesTheMock`, `M14_ClipNotesLightTheChordTheMockStarts`, `M9_TheDelayOfARouteThroughTheReleaseHub` and `M13_TheChannelLatencySceneThroughTheReleaseHub` passed |
| At Link Phase 4 M11 (2026-12-23, the same Editor) | `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed, plus the explicit `LinkGraphCostTests` (2, category `LinkPerformance`, reports `Temp/LinkPerformance/m11_evaluation.txt` and `m11_step.txt`); `Sonosthesia.Link.SceneTests` 63: 62 passed, Phase 3's `SharedChannels_TheStrokesComeBackOnTheScreen` failing because the Game view had been resized (its scripted strokes are in viewport coordinates; it passes at 16:9; `../Docs/Link/Done/Phase4-MappingGraphs.md` §9.12), plus the explicit `M11_OneGraphTwoPlacesThroughTheReleaseHub` (needs the release hub). In `../Link`, `channels/tests/m11_cost.rs` is ignored and run in release |
| At Link Phase 4 M10 (2026-12-22, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.SceneTests` 63 passed (`LinkPhase4SceneTests` 12, `LinkPhase4PlayTests` 3, which enter Play Mode themselves); `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 30; `Sonosthesia.Link.Graph.Tests.EditMode` 46; `Sonosthesia.Link.Graph.Editor.Tests` 29; `Sonosthesia.Link.Phase4.Spikes` 11. `cargo test --workspace --no-fail-fast` in `../Link`: 144 passed, the clock test under load failing (`../Docs/Link/Backlog.md` §5) |
| At Link Phase 4 M9 (2026-12-22, the same Editor) | `Sonosthesia.Link.Graph.Editor.Tests` 29 passed; `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed |
| At Link Phase 4 M8 (2026-12-22, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed; `Sonosthesia.Link.Channels.Tests.EditMode` 30 passed (`LinkGraphRouteTests`); `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped; `Sonosthesia.Link.SceneTests` 48 passed; `Sonosthesia.Link.Phase4.Spikes` 11 passed |
| At Link Phase 4 M7 (2026-12-22, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Graph.Tests.EditMode` 38 passed; `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 27 passed; `Sonosthesia.Link.SceneTests` 48 passed; `Sonosthesia.Link.Phase4.Spikes` 11 passed (S7 explicit) |
| At the close of Link Phase 3 (2026-12-19, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 133 passed, 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 26 passed; `Sonosthesia.Link.SceneTests` 48 passed (the eleven scenes of phases 1 and 2 and the seven of Phase 3; six enter Play Mode). Explicit, passed: `M9_TheDelayOfARouteThroughTheReleaseHub`, `M13_TheChannelLatencySceneThroughTheReleaseHub` (the release hub, which it starts), and Phase 2's `M5`, `M13` and `M14` against the release hub and mock; against Live, `M16_TheSessionSceneDrivesLive` passed and `M15_TheDelaysThroughLive` failed its loop (`../Docs/Link/Backlog.md` §1). `cargo test --workspace` in `../Link`: see the plan's §9.0; `npm test` in `../Link/Hub/app` 49 passed |
| At Link Phase 3 M9 (2026-12-19, the same Editor) | `Sonosthesia.Link.Tests.EditMode` 130 passed; `Sonosthesia.Link.Channels.Tests.EditMode` 20 passed; `Sonosthesia.Link.SceneTests` 39 passed (four of which enter Play Mode, about 10 s each; scene 3's plays its physics), plus the explicit `M9_TheDelayOfARouteThroughTheReleaseHub` (category `LinkPerformance`, needs the release hub; passed). In this long-running Editor, Play Mode captures sometimes showed the hub panel's letters missing; clearing the run-time font assets and a domain reload brought them back (`../Docs/Link/Backlog.md` §6) |
| At Link Phase 3 M5 (2026-12-19, the running windowed Editor on the Mac, through the Unity CLI) | `Sonosthesia.Link.Tests.EditMode` 130 passed; `Sonosthesia.Link.Channels.Tests.EditMode` 20 passed, plus 4 explicit (`S2_TheCostOfAStepOfTouch`, category `LinkPerformance`); `Sonosthesia.Link.SceneTests` 33 passed (two of which enter Play Mode, about 10 s each) |
| `Sonosthesia.Link.SceneTests` | 24 passed (16): Phase 1's 16 and Phase 2's 8. Plus explicit: `M5_TheTestPatternLightsTheMonitor`, `M13_TheSessionSceneDrivesTheMock` and `M14_ClipNotesLightTheChordTheMockStarts` against the release hub and mock (passed); `M15_TheDelaysThroughLive` and `M16_TheSessionSceneDrivesLive` against Live, ignored without `LINK_LIVE_HUB` (`127.0.0.1:47400`: a hub with `--inputs "Link Hub" --outputs "Link Hub"`, Live with the device and the test set; both passed on 2026-12-19). A scene open in the Editor is skipped: open a new scene after running the builder |

Test assemblies to run after Control Signals changes:

| Assembly | Count (2026-12-12, after Phase 10; rows marked 2026-12-14 were run again after subsets were removed) |
| --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | 141 (2026-12-14: 141 passed) |
| `Sonosthesia.Signals.Tests.Spikes` | 6 |
| `Sonosthesia.Signals.Timeline.Tests.EditMode` | 11 |
| `Sonosthesia.Signals.Timeline.Tests.Spikes` | 4 |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 120, plus 2 explicit (2026-12-14: 120 passed) |
| `Sonosthesia.Signals.Xas.Text.Tests.EditMode` | 6 (2026-12-14: 6 passed) |
| `Sonosthesia.Signals.Slots.Tests.EditMode` | 38 |
| `Sonosthesia.Xas.Tests.EditMode` | 45 (2026-12-14: 45 passed) |
| `Sonosthesia.ControlSignals.SceneTests` | 67, plus 1 explicit (`Phase10BaselineTests.Write`). 2026-12-14, with the demo track: 51 passed, 16 ignored (the Phase 10 baseline checks, no `Temp/Phase10Baseline`). 15 of them are the Phase 9 real-track scenes, and 30 the Phase 10 hierarchy and baseline checks of those scenes, ignored without the demo track (the baseline checks also without `Temp/Phase10Baseline`). 2026-12-16, after Reactive Geometry Phase 7 M10 rebuilt the XAS Procedural Mesh, P7 and showcase scenes: 51 passed, 16 ignored |
| `Sonosthesia.ControlSignals.PlayModeTests` (`--mode playmode --async-tests true`, about 5 minutes) | 19, plus 4 explicit (the Phase 10 spikes V1 to V4): the fixture test, the P1 test, one case per generated Phase 9 scene and the showcase test. Without the demo track, only the fixture test and D0 run. Each scene case writes its cost and a capture to `Temp/Phase9PlayMode`; the showcase test writes its timings and captures to `Temp/Phase10Showcase`. 2026-12-16 (after Reactive Geometry Phase 7 M10): 19 passed (282 s) |
| `Sonosthesia.ProcGeo.Tests.EditMode` (regression) | At the close of Reactive Geometry Phase 9 (M14, 2026-12-20, the running windowed Editor on the Mac): 356, 355 passed, `Simulation_RemainsAtRestWithoutImpulse` failing on Metal as below. `ProcGeoPerformance` (Edit Mode, every assembly): 66, 65 passed in the full run; `Wave16K2Time` read 0.041 ms in one noisy sample against 0.028 and passed three times alone at 0.014 (Phase 9 added the remedies' budgets, the reference frame with a listener and with everything, and the bridge's `SurfaceTouchCostTests`). `ProcGeoCapacity`: 6 passed (its geometry pass in `Temp/ProcGeoCapacity/m14`). At Phase 9 M11 (2026-12-20, the same Editor): 356, 355 passed, the same Metal failure as below (Phase 9 added `ContactTouchTests` and `ContactSurfaceTouchTests` among others). At the close of Reactive Geometry Phase 8 (2026-12-20, the running windowed Editor on the Mac, Metal): 319, 318 passed; `Simulation_RemainsAtRestWithoutImpulse` fails on Metal by a hair (`../Docs/ReactiveGeometry/Backlog.md` §7). `ProcGeoPerformance`: 53 passed (`ContactPerformanceTests` added 11, and 2 structural cases in the regression run). Before: 221 passed, no failure (2026-12-16, at the close of Reactive Geometry Phase 7, about 70 s from the command line). 231 passed later the same day, after model importer phase 2 M7 added `AttributeWeightTests` and `SurfaceStageTests`; 237 passed after M9a added `VertexAttributeDeformerTests`; 242 passed after M9b added `FieldChannelEffectTests`; 245 passed after M13 added `ShapeStageTests` (phase 2 finished). Wall-clock budgets are not in this run since Phase 7 M1: they are explicit tests of the category `ProcGeoPerformance`, run with `--filter ProcGeoPerformance --filter-type Category --include-explicit true` (42 tests: trees, simulation, fields, parametric generation, single paths; reports in `Temp/ProcGeoPerformance`; 42 passed on 2026-12-16). Allocation is measured with `AllocationProbe.SteadyAllocation`: `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor whatever is allocated (`../Docs/ReactiveGeometry/Design.md` §13.1) |
| `Sonosthesia.ModelImporter.Tests.EditMode` | 132 (2026-12-16, at the close of model importer phase 2, after M13: 132 passed) |
| `Sonosthesia.ModelImporter.SceneTests` (`Assets/Tests/ModelImporter/EditMode`, model importer phase 2 M9b) | 3 passed (2026-12-16, after M13): scenes `07_ImportedFields` and `09_ImportedShapes` played from code, and the frost graph rendered on a quad. Ignored when a scene or the graph has not been built, and a scene test when its scene is open |
| `Sonosthesia.ProcGeo.Signals.Tests.EditMode` (the bridge) | 6 passed (2026-12-16; again at the close of Phase 9, 2026-12-20; at the close of Phase 8, 2026-12-20) |
| `Sonosthesia.ProcGeo.Channels.Tests.EditMode` (the bridge to Control Channels, since Reactive Geometry Phase 9) | 25 passed at the close of Phase 9 (M14, 2026-12-20), plus the explicit `SurfaceTouchCostTests` (category `ProcGeoPerformance`, report `Temp/ProcGeoPerformance/bridge_cost.txt`). 25 passed at M10 and again at M11 (2026-12-20, the running windowed Editor on the Mac): the dependencies, the schema, the source on a struck surface and on touches delivered by hand, allocation, the pitch source. Run `Sonosthesia.Channels.Tests.EditMode` with it (174 passed then): the bridge changes nothing there |
| `Sonosthesia.ReactiveGeometry.SceneTests` (Edit Mode) | At the close of Phase 9 (M14, 2026-12-20): 44, 41 passed, 2 ignored, `Phase6/01_BranchGraphs` failing on Metal. At Phase 9 M12 (2026-12-20): 44, 41 passed, 2 ignored, the same failure. At Phase 9 M11 (2026-12-20, on the Mac, no demo track): 42, 39 passed, 2 ignored, `Phase6/01_BranchGraphs` failing on Metal as before; 15 of them are `TouchSceneTests` (the scenes that sound, the scale adapter, the mapping, the whole path offline through `GestureHarness`, figures in `Temp/ReactiveGeometryScenes/touch_offline.tsv`). At Phase 8 M9 and its close, M11 (2026-12-20, on the Mac, no demo track): 23, 20 passed, 2 ignored, `Phase6/01_BranchGraphs` failing on Metal (6943 vertices; `../Docs/ReactiveGeometry/Backlog.md` §7). Before: 19 passed (2026-12-16, after Phase 7 M11, demo track present): one case per Reactive Geometry scene, a snapshot test, and `TreeAndMembraneOnTrackTests` for the Phase 7 scene (ignored without the demo track). A scene open in the Editor is reported as ignored |
| `Sonosthesia.ReactiveGeometry.PlayModeTests` (`--mode playmode --async-tests true`) | At the close of Phase 9 (M14, 2026-12-20): 26, 25 passed, 1 ignored; plus the explicit `TouchDelayMeasurement` (four cases, about three minutes, needs an audio device; passed three times at M13). At Phase 9 M12 (2026-12-20): 26, 25 passed, 1 ignored. At Phase 9 M11 (2026-12-20, on the Mac, no demo track): 25, 24 passed, 1 ignored; a scene that sounds also has its touches, streams, notes and pitches checked (`TouchNotesProbe`; about 4 s each). At Phase 8 M9 and its close, M11 (2026-12-20, on the Mac, no demo track): 21, 20 passed, 1 ignored; a contact scene plays 3 s more and reads its counters. Before: 17 passed (2026-12-16, after Phase 7 M11, 19 s; the Phase 7 case plays the demo track 5 s and is ignored without it). Each case appends its readings to `Temp/ReactiveGeometryScenes/playmode.txt` |
| `Sonosthesia.ProcGeo.Tests.PlayMode` (after host or pipeline changes) | 10, plus the explicit spike (2026-12-20, at the close of Phase 9: 10 passed; 2026-12-16: 10 passed; 2026-12-20, at the close of Phase 8 on the Mac: 10 passed) |

On 2026-12-15, after the merge into this project (Unity 6000.7.0f1,
windowed Editor, demo track present): every Control Signals and XAS
assembly above passed with the counts given (141, 6, 11, 4, 120, 6, 38,
45); `SceneTests` 51 passed and 16 ignored (no baseline); Play Mode 19
passed (311 s); `ModelImporter` 87 passed; `ProcGeo` Play Mode 10 passed.
`ProcGeo` Edit Mode: 177 passed, 16 failed: 12 `BranchMeshQualityTests`
(one fewer than before; the figures moved slightly), the three
`BranchPerformanceTests` budgets, and one **new** failure,
`BranchGraphTests.UnifiedMeshIsClosedAndSupportsFourChildrenPerNode`
(two zero-area triangles). The procgeo code had not changed since its
last pass, so the change of Unity version is the likely cause.
Reactive Geometry Phase 7 settled all 16 on 2026-12-16
(`../Docs/ReactiveGeometry/Design.md` §15).

**Static state.** The project enters Play Mode without a domain reload,
so a static keeps its value from one Play to the next. Every type with a
static field carries `[NoAutoStaticsCleanup]` (written so, with a `using`
of `Unity.Scripting.LifecycleManagement`), which says that what it keeps
may be kept: a table, a cache, a registry that its users empty. A static
that must not outlive a Play is reset by a method marked
`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`
(`ControlPhysics`). Without the attribute Unity's analyzer warns (UAL0010,
UAL0013); an assembly without engine references cannot name it and
disables the two warnings in the file, with the reason. There are none
left since 2026-12-23.

**Test categories** name a purpose: `<Section>Performance`,
`<Section>Spike`, and for sound `SoundLive`, `SoundLong` and
`SoundGolden`. A test on what Unity itself does, kept to fail first when
Unity changes, is named a canary (`GraphToolkitTypingCanaryTests`).

### Unsaved-changes dialogs

An Editor that asks whether to save or discard changes stands still, and
no CLI command can answer it. **Never pause the work or wait for the owner
because of one**: the owner allowed agents on 2026-12-26 to answer these
dialogs in this project. From the repository's root:

1. **Before every test run, build or scene change by an agent**, run
   `python3 Unity/dialogs.py prepare`. It saves windows that have unsaved
   changes and closes the graph windows, whose question Graph Toolkit may
   ask even for a saved graph.
2. **When one opens all the same**, answer it at once:
   - `python3 Unity/dialogs.py save` unless you know that the changes are
     your own or a test's. It loses nothing: the files are first copied to
     `Unity/Logs/DialogCopies`.
   - `python3 Unity/dialogs.py discard` when you know that they are.
3. Look at `git diff` for what was written, go on, and say in the report
   which dialog was answered, how, and what it changed.
4. If the script cannot answer (macOS asks for the *Accessibility*
   permission of the app the agent runs in, which only the owner can
   give), say so once and go on with all the work that needs no Editor.

This covers questions about unsaved changes only. The script refuses any
other dialog and any Editor that has another project open; ask the owner
about those. It is written for the Mac and not for Windows.

## Control Signals invariants

Breaking any of these is a bug even if tests pass.

1. **`ControlOpSignatures.TryCreate` is the only definition of an op's
   ports, parameters and state.** The builder, executor and editor nodes
   read it. Never hard-code port lists in nodes or the executor.
2. **No allocation in steady state.** Nothing in `Evaluate`, aggregation,
   `SetContinuous`, `AddEvent`, route writes or mixer `ProcessFrame`
   allocates: no LINQ, closures, boxing, strings or `new`. Use spans and
   `stackalloc float[ControlValueType.MaximumWidth]`.
   `SteadyStateEvaluation_DoesNotAllocate` must stay at 0 bytes.
3. **Time goes through `ControlTimeStep`.** Ops integrate only by
   `Integrate`/`dt`, which is > 0 only on forward continuous frames, and
   reset on `Reset`. Never read `header.DeltaTime` or `Time.*` in an op.
4. **Events are `(timeOffset ≤ 0, payload)` relative to the frame time.**
   Keep offsets exact where the time is known, and keep buffers sorted.
   Overflow keeps the earliest events and counts drops.
5. **Strings resolve at setup only.** Names become `ControlSignalId` or
   handles at bind or rebuild time. Handles are schema indices and survive
   graph changes.
6. **Clip-set changes are not discontinuities.** Only seeks, loops,
   direction changes, rebuilds, and clock or graph changes reset state.
7. **Dependencies flow one way.** The signals runtime has no dependency on
   Graph Toolkit, Timeline, XAS or procgeo. The Graph Toolkit, Timeline
   and XAS packages depend on it. Procgeo does not depend on it either:
   `com.sonosthesia.procgeo.signals` depends on both and makes slots of
   procgeo's controllable parameters. Nor do the Control Channels
   packages: `com.sonosthesia.channels.signals` depends on both and
   feeds a channel to a target as a request source.
8. **Problems are reported, not thrown.** Binding and route problems go to
   `ControlSignalTarget.Problems`; build errors become `ControlGraphError`s
   with node and port context. One bad route must not disable the others.

## Synth control rules

The owner set these on 2026-12-25 for every synthesizer, present and
future, and asked on 2026-12-26 that they be kept as rules. They hold for
any work on a sound instrument, its patches or its effects. The reasons
are in `../Docs/Sound/Design.md` §13.13. What the engine has for them is in §2.22
there (`StreamContribution`, `StreamVoiceMacro`, `SoundWords`, and
`PatchWords`, which measures a patch's words); the channels, and the numbers
a default stands behind (fades, amounts), are in
`../Docs/VirtualInstrument/Design.md` §15. `FactoryPatchTests` checks rules 3 to 5 on every factory patch of the
wavetable and semi-modular instruments, and writes what it measured to
`Temp/SoundPatches/<instrument>-words.txt`.

1. **Two channels for every synth.** A *voice* channel, whose streams each
   start, shape and end one voice, and a *shared* channel, whose streams
   act together on what all voices share (reverb, compressor, equaliser,
   master). An instrument is not finished until both can play it. A host
   with no voices (an effect chain, a bus) has the shared one.
2. **Common fields first.** A field that applies to every synth is used
   wherever one fits. A name that belongs to one synth is for what no
   common field says, and is that parameter's or destination's own
   identifier. **A simple synth may offer only some of the common fields**
   (the owner, 2026-12-26), where the others make no sense on it, but it
   tries each one first: look for a parameter, a destination or an effect
   that does what the field says before leaving it out. What is left out
   is listed with the reason, is reported by name when a channel writes
   it, and is never given to a parameter that does something else.
3. **Seven common words**, in this order: `brightness` (more high
   frequencies), `grit` (rougher, more distorted), `motion` (more movement
   within the held sound), `air` (more noise and breath), `body` (more
   weight in the low end), `ring` (longer, more resonant), `space` (a
   larger or wetter room, more echo; shared channel only). They mean the
   same on every synth and in both channels.
4. **A macro is named for what it does.** It takes a common word wherever
   one fits, judged by its routes and its measured effect and never by
   how the old name sounds. Evocative names (*Dawn*, *Rust*) are not used.
   A name of its own is for what no word says (*Vowel*, *Sync*). No patch
   has a word twice. A new patch puts its words first, in the order above;
   an existing patch keeps its macros in their slots. A factory patch has
   `brightness` and at least two more words, unless its synth is too
   simple for them (rule 2).
5. **Macros are signed**: −1 to 1, and 0 is the patch's own sound. Below 0
   a word does the opposite of what it does above, or nothing.
6. **The rest value is the patch's, never the synth's.** Every shared
   parameter rests at the value the loaded patch gives it and returns to
   it exactly when no stream is left. There is no table of rest values
   for an instrument, in the engine or in a bridge.
7. **Shared streams add up.** Each contributes an amount around the rest,
   the amounts are summed, and the result is clamped once, so that equal
   and opposite pulls cancel. No contributor replaces another.
8. **A contribution is never kept.** It is not stored in a patch, not
   shown as the patch's value and not left behind by a stream that ended.
9. **A macro can be moved for one voice**, by an amount added to the
   shared one, on every instrument that has both notes and macros.
10. **Not used means not there.** With no contribution and no voice macro
    an engine renders bit for bit what it did, at the cost it had.
11. **Easier control is a mapping.** A higher-level channel (a gesture, a
    note, a contact) reaches these two through a mapping asset, not
    through code written for one instrument.
12. **Sound does not know channels.** The bridge
    `com.sonosthesia.sound.channels` refers to both sides, and neither
    refers to it. What it needs of a host is a virtual member with a
    default that means "not offered", never a new abstract one.

A new instrument, module host or factory patch is checked against this
list before it is called done. The graph instruments of Sound phase 9
predate it and are out of its scope by the owner's word (2026-12-26): how a
graph declares its channel fields, and which are per voice, is to be worked
out first (`../Docs/Sound/Backlog.md` §5).

## Recipes

- **A contact, a note or any channel that plays a synth:** there is one way
  (the owner, 2026-12-26). In the hub, a row of schema `soundVoice` beside the
  input's, with `SoundMapping.AddedFields(...)` as its added fields; a `SoundMap`
  with a mapping asset from the input to it; a `VoicePlayer` on the synth. A
  contact goes through a `GestureMap` and the `gesture` channel first. Start from
  `Gesture To Voice` or `Note To Voice`; for a patch's own details write a mapping
  of its own (`GestureSoundMappings.Row`), common fields first. `SoundSwitch`
  changes a patch with its mapping; a `SharedPlayer` moves what all voices share.
  Never send notes to a synth from a listener of your own on a channel.
  `../Docs/VirtualInstrument/Design.md` §7, §8, §15.
- **New channel source:** derive from `ChannelSource`
  (`../Docs/ControlChannels/Design.md` §10.1). Mark every private field
  that holds run-time state `[NonSerialized]`: Unity otherwise carries it
  across a script reload beside objects it does not carry.
- **Allocation tests:** `AllocationMeter` of `com.sonosthesia.testing`,
  never `GC.GetAllocatedBytesForCurrentThread`, which returns 0 in this
  Editor whatever is allocated.

- **New op:** follow `Design.md` §15.1 (opcode → parameter indices → signature → executor
  case → editor node → tooltip texts in `ControlNodeDocs` → tests). Add a
  frame-rate-independence test for anything time-based.
- **New node, port or option:** each needs a tooltip (`Design.md` §15.6):
  an entry in `ControlNodeDocs` for an op, otherwise a `Description`
  override and `WithTooltip` on options and ports. A node with a text
  option takes `ControlNode.WideStylesheet` as the fourth `[Node]`
  argument. `ControlNodeTooltipTests` checks all of it for every node type
  in every package.
- **New slot component:** `IControlSlotTarget` plus
  `IControlSlotWriter<T>` and/or `IControlEventSlotWriter<T>`, with a
  static `ControlSlotDefinition[]` table (`Design.md` §15.4). Add a row to
  the slot table in `Manual.md` §7.
- **New source:** `IControlSource` (push, call `Submit`) or
  `IControlFrameContributor` (pull). Track time with a
  `ControlPlaybackTracker` (`Design.md` §15.3). A source whose signals
  depend on what the graph asks for implements `IControlRequestSource`
  (`Design.md` §9.4); its nodes derive from `ControlSourceNode` and write
  request names (`<namespace>:<signal>[;key=value]...`), one graph input
  per connected output port.
- **New XAS 2 request or node:** add the operation to `Xas2Request`
  (`ToName` and `TryParse` must round-trip), bind it in `Xas2Sampler`,
  compute it with a function of the time in `Xas2Ops` (no state: playing,
  scrubbing and seeking must give the same value), then the node in
  `Xas2Nodes.cs`, or `Xas2EventNodes.cs` if it plays events. Add it to the scrub-exactness and allocation tests in
  `Xas2SourceTests`, and to `Manual.md` §4.
- **Lanes:** an operation needs nothing to work with lanes; the builder
  copies it per lane (`Design.md` §5.4). Name a random parameter `Seed` so
  lanes differ. A graph without lanes must still build the same data
  (`ControlLaneTests` checks every graph of the other tests).
- **Compiled-format change:** bump `CompiledControlGraph.CurrentFormatVersion`
  **and** the importer version in `[ScriptedImporter(N, ...)]` so assets
  reimport.
- **Docs:** update `Design.md` and `Manual.md` in the same change when
  behaviour, node names or slots change. Keep the node reference in
  `Manual.md` §4 in sync with the `[Node(...)]` attributes. When a scene
  is added, changed or broken, update `Demos.md`; when work is finished
  or deferred, update `Backlog.md`. `../AGENTS.md` has the full rules,
  including what to do when a phase finishes.

## Graph Toolkit gotchas (building graphs from code)

- **Setting options.** Create the node, `graph.AddNode(node)`, set options
  with `node.GetNodeOptionByName(name).TrySetValue<T>(value)`, then call
  `node.DefineNode()` so ports reflect Type and Count. `T` must be the
  option's exact type: `int` vs `float` and enums matter. A wrong type
  returns `false` silently. `ControlSignalsDemoUtility.SetOption` converts
  values to the option's `DataType`.
- **Unconnected port values.** Set them with
  `node.GetInputPortByName(name).TrySetValue<T>(value)`.
- **Port names.** They come from the signature: binary ops `A`, `B` → `Out`;
  unary ops `In` → `Out`; Remap `In`, `In Min`, `In Max`, `Out Min`,
  `Out Max`; event conversions `Trigger`; N-port ops `In N`/`Out N`;
  Input and Output nodes use `Value`.
- **Stale node types.** Graphs saved with node types that no longer exist
  load with `null` nodes that cannot be removed. Delete and recreate the
  asset (`NewGraph` does this).
- **Layout (required).** Generated graphs must be readable in the Graph
  Toolkit window. Follow the layout rules in `Design.md` §15.5: no
  overlapping nodes (40 px margin), no wire passing behind a node, flow
  left to right with inputs first and outputs last, one band per chain,
  80 px between bands. Call `ControlGraphLayout.Apply(graph)` after
  connecting nodes (`ControlSignalsDemoUtility.Compile` does it) and never
  pass coordinates; `ControlGraphLayoutTests` must pass. If a new node type
  renders larger than its estimate, fix the constants in
  `ControlGraphLayout`, not the builder.
- **Editor captures.** `unity command capture editor_window` works for the
  Graph Toolkit and Timeline windows, but capturing the Inspector crashed
  the Editor (D3D12 fault in `GrabIntoRenderTexture`). Check Inspectors by
  building them from code (`Editor.CreateEditor(...).CreateInspectorGUI()`)
  and reading their fields.
- **Spike graphs.** The spike tests use their own `SpikeGraph` type so the
  control-graph importer does not reject spike nodes. Don't put
  non-control nodes in a `ControlSignalGraph`.

## Demo scenes and scene tests

- **Temporary assets.** A test that writes an asset writes it in
  `TestAssets.Folder` (`Sonosthesia.Testing`): `Begin` in the set-up,
  `Clear` in the tear-down. Git ignores the folder.
- **Regenerate after changes.** Scenes are generated; after changing
  nodes, slots, builders or the XAS fixture, rerun the builder menus.
  Builders overwrite their folder's assets.
- **Scene tests.** `Sonosthesia.ControlSignals.SceneTests` opens scenes
  additively and steps the director at 1/60 s. It reports itself as ignored
  if a scene is missing.
- **XAS files.** A `.xas` file outside `StreamingAssets` is imported by
  `Xas2Importer` as an `Xas2Analysis` (bytes, summary, preview data);
  errors appear on the asset. Unity imports nothing under
  `StreamingAssets`. Version 1 files are refused with a message.
- **XAS conformance fixture.** `conformance.xas` and
  `conformance.expected.json` in
  `Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures` are written by
  the pipeline (`sonosthesia-audio conformance -o <folder>`). Never edit
  them; regenerate both together. The Phase 7 demo builder copies the
  fixture into its folder, so rerun it afterwards. Real tracks are not
  committed, except those of `Assets/Music`.
- **Shared music.** `Assets/Music` holds Anubis, Kepler and Wrenched with
  their stems and analyses, in Git LFS (owner's decision, 2026-12-24;
  its `README.md` has their source, rights and how they were analysed).
  Do not add, change or re-analyse a track there without the owner's
  word. The Phase 9 demo track below is still a separate, ignored copy.
- **Full XAS files only.** Unity reads complete analyses. Subsets and
  selections (`.xsel.json`, Phase 8) were removed on 2026-12-14 (owner's
  decision; `../Docs/ControlSignals/Design.md` §18.7). The reader ignores a descriptor's
  `subset` property like any unknown property.
- **Phase 9 demo track.** D1 to D8 and P1 to P7 play a real track,
  imported with *Phase 9 > Import Demo Track (Anubis)* (from
  `XAS2_MEASUREMENT_FOLDER` or `../../music`) into
  `Assets/Scenes/ControlSignals/Phase9/Track`, which git ignores.
  Never commit it, and never `git add -f` it. Its `.xas` and audio take
  fixed GUIDs (`Phase9DemoTrack`), so the scenes and the shared
  `DemoTimeline.playable` stay valid whatever track is imported; rerun
  *Phase 9 > Create All* after importing another. Without the track,
  only D0 (on the committed fixture) builds, and the other scene tests
  and Play Mode tests report themselves as ignored.
- **Phase 9 scene hierarchy (Phase 10).** Each scene has one root named
  after it with *Stage*, *Playback* and *Content*, a `ShowcaseView` on the
  root, and a director that does not play on awake (the view starts it).
  Builders put elements in families with `using (kit.Group("..."))`; rows
  of one lane pattern go through the kit's lane helpers, which make the
  lane group and the route group. `Phase10HierarchyTests` checks every
  scene. `Phase10BaselineTests` compares the scenes with a baseline in
  `Temp/Phase10Baseline` (written by its explicit `Write`), and is ignored
  where there is none.
- **Showcase (Phase 10).** *Phase 10 > Create Showcase Scene* writes
  `Assets/Scenes/ControlSignals/Phase10/Showcase.unity` from the Phase 9 scenes on disk;
  run it after *Phase 9 > Create All*. `ShowcasePlayModeTests` plays it
  (ignored without the demo track). *Add Showcase Scenes To Build
  Settings* changes `EditorBuildSettings`: run it by hand only, and do not
  commit that change.
- **XAS demo fixtures.** `Phase1/Synthetic.xas` and
  `Phase4/PulseEnvelopes.xas` under `Assets/Scenes/ControlSignals` are
  written by `XasFixtures` when a builder runs and asserted by
  `XasFixtureTests`. Change both together.

## Housekeeping

- **`.meta` files.** Unity creates `.meta` files for new assets and scripts
  under `Assets/` and `Packages/`. Commit them with their files; delete them
  with their files.
- **Git.** Work happens on `dev`. Commit or push only when asked.
