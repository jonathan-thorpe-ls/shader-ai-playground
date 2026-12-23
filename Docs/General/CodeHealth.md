# Code health check: `Unity/Packages`

A review of the 23 `com.sonosthesia.*` packages, made on 2026-12-23 at
commit `801ff87` (branch `dev`). It proposes simplifications,
factorizations and fixes; it changes no code.

This document is a snapshot, not a section document. A proposal that is
taken up belongs in the `Backlog.md` or phase plan of its section, citing
this file as its source. Line numbers are those of the commit above.

**Most of it was carried out on 2026-12-23**, the same day, at the
owner's request. Sections 1 to 10 are left as written; [§11](#11-progress)
says what was done, what was not and what waits for the owner.

**Paths.** A path that starts with a package's short name (`sound/…`,
`link.graph/…`) is under `Unity/Packages/com.sonosthesia.<name>/`.

**Effort.** S: under a day. M: a few days. L: more.

## 1. Summary

The packages are in better shape than their speed of construction
suggests. Dependencies flow one way and are tested, per-frame paths are
written without allocation, GPU buffers are tracked, network parsing is
bounded, and there is not one `TODO`, `FIXME` or commented-out block in
199,000 lines. 39% of the code is tests.

The debt has one cause. Each phase and each section was built apart from
the others, as the rules ask, so each solved the same small problems
again: a way to measure allocation, a way to test dependencies, a JSON
reader, a schema registration, a source component, a MIDI parser. Inside
a section, each new variant (a second instrument, a second XAS version, a
fourth motion stage) copied the previous one and the shared part was
never drawn out.

The twelve proposals worth the most:

| # | Proposal | Why | Effort | Section |
| --- | --- | --- | --- | --- |
| 1 | Measure allocation with the profiler counter in the Control Signals, XAS and model importer tests (X1) | Their zero-allocation tests use a call that the project's own guide says returns 0 in this Editor. The guard of Control Signals invariant 2 is among them | S–M | Control Signals, Model Importer |
| 2 | Fix the eight defects of §4 | Small, local, each with a clear fix | S each | several |
| 3 | A test that evaluates every opcode (C1) | 42 of 82 Control Signals opcodes are named in no test | S | Control Signals |
| 4 | One base class for channel sources, and schema registration in the core (H1, H2) | The same source skeleton is written seven times, with two different ways to release a writer; registration is copied five times | M | Control Channels |
| 5 | One test-support package: allocation meter, dependency checker, repository paths (X2, X3) | Eight copies of the meter, eleven places that test dependencies | M | all |
| 6 | Draw the shared engine shell and note life cycle out of the two synths (S1, S2) | 275 of 359 lines of one engine file match the other | M | Sound |
| 7 | Move test doubles and measuring code out of runtime assemblies (X7) | About 2,500 lines ship in players that only tests use | M | Link, Sound, Instrument |
| 8 | Put `sound.midi` on the MIDI core (X4) | Two MIDI parsers and two port libraries; the two cannot hold the same port on Windows; no MPE in the synth's input | M | Sound, MIDI |
| 9 | One motion-stage interface in the procgeo host (G1) | The choice between four stages is an `if/else` chain at six sites | M | Reactive Geometry |
| 10 | Tests for the C# and HLSL layouts, and for the Metal rule (G3, G4) | Struct sizes, strides and bit masks are held by comments only | S | Reactive Geometry |
| 11 | Retire what is already documented as retired: `LinkPitch*`, XAS version 1 (L4, C3) | About 3,200 lines, two assemblies | M, L | Link, Control Signals |
| 12 | One convention for manifests, assemblies and test categories (X9, X10) | Six conventions differ between the packages that came from each of the two former projects | S | all |

Several of these need a decision from the owner first, because they
cross sections or add a package. The eleven decisions are listed in §7.

## 2. Method and limits

- Five readers each read one area in depth (sound; procedural geometry
  and the model importer; Control Signals and XAS; Control Channels and
  Virtual Instrument; MIDI and Link). A sixth pass compared the packages
  with each other: manifests, assembly definitions, test layout, shared
  helpers, static state.
- **Nothing was compiled or run.** Every finding comes from reading the
  code. A defect described here was reasoned from the source, not
  reproduced.
- The findings of §4 and those marked *(checked twice)* were read a
  second time against the code by the author of this document. The
  others rest on one reader.
- Not read in depth: the DSP mathematics, the branch meshers
  (`BranchRingHullMesher`, `JunctionRemesher`), the sound UI controls,
  and the code under `Unity/Assets` except where a package depends on
  it.
- Items already in a section's backlog are named as such and not
  repeated in detail.

## 3. The packages in figures

| Package | Runtime | Editor | Tests | Test methods |
| --- | ---: | ---: | ---: | ---: |
| `sound` | 19,447 | 529 | 19,807 | 548 |
| `sound.ui` | 8,336 | 195 | 3,110 | 111 |
| `sound.midi` | 698 | 0 | 211 | 9 |
| `procgeo` | 21,731 | 1,533 | 14,212 | 275 |
| `procgeo.signals` | 205 | 45 | 219 | 6 |
| `procgeo.channels` | 913 | 104 | 801 | 26 |
| `modelimporter` | 2,202 | 1,935 | 4,959 | 116 |
| `signals` | 9,411 | 3,605 | 3,857 | 185 |
| `signals.timeline` | 764 | 1,009 | 381 | 15 |
| `signals.xas` | 3,472 | 3,643 | 4,429 | 122 |
| `xas` | 4,113 | 0 | 1,829 | 45 |
| `channels` | 5,483 | 191 | 4,498 | 181 |
| `channels.interaction` | 2,843 | 55 | 3,873 | 104 |
| `channels.xr` | 702 | 0 | 339 | 9 |
| `channels.r3` | 474 | 0 | 479 | 11 |
| `channels.signals` | 1,254 | 452 | 2,026 | 54 |
| `instrument` | 6,544 | 1,806 | 3,527 | 124 |
| `midi` | 2,667 | 0 | 1,578 | 77 |
| `midi.channels` | 596 | 15 | 482 | 12 |
| `midi.rtmidi` | 859 | 0 | 290 | 11 |
| `link` | 7,535 | 0 | 3,108 | 78 |
| `link.graph` | 4,073 | 2,256 | 1,754 | 32 |
| `link.channels` | 948 | 0 | 972 | 34 |
| **Total** | **105,270** | **17,373** | **76,741** | |

Lines of C#, counted with `wc -l`. A test method is a `[Test]`,
`[UnityTest]` or `[TestCase]` attribute, so a parameterised test counts
once per case attribute.

Of the 868 C# files, 10 are longer than 1,000 lines and 68 are between
500 and 1,000. The longest:

| File | Lines | Comment |
| --- | ---: | --- |
| `sound/Runtime/Engine/WavetableVoice.cs` | 1,612 | Shrinks with S2 |
| `signals.xas/Editor/V2/Xas2Nodes.cs` | 1,335 | Twelve node classes; split by family (C10) |
| `sound/Runtime/Engine/SubtractiveVoice.cs` | 1,284 | Shrinks with S2 |
| `signals/Runtime/Core/ControlGraphExecutor.Operations.cs` | 1,281 | One flat switch; readable as it is |
| `link/Runtime/Core/LinkClient.cs` | 1,264 | Coherent; partial files would help (L8) |
| `procgeo/Runtime.URP/ProceduralMeshRenderer.cs` | 1,150 | See G1 |
| `signals/Runtime/Compilation/ControlGraphBuilder.Lanes.cs` | 1,127 | Not reviewed for a split |
| `link/Runtime/Core/ScriptedHub.cs` | 1,035 | A test double in a runtime assembly (X7) |
| `procgeo/Runtime.Generators/Branches/BranchRingHullMesher.cs` | 1,033 | Not read in depth |
| `signals/Runtime/Compilation/ControlOpSignatures.cs` | 1,022 | One flat switch; readable as it is |

The dependencies the packages declare:

```mermaid
graph LR
  subgraph g_Sound["Sound"]
    p_sound["sound"]
    p_sound_ui["sound.ui"]
    p_sound_midi["sound.midi"]
  end
  subgraph g_Geometry["Geometry"]
    p_procgeo["procgeo"]
    p_modelimporter["modelimporter"]
  end
  subgraph g_Signals["Signals"]
    p_signals["signals"]
    p_xas["xas"]
    p_signals_timeline["signals.timeline"]
    p_signals_xas["signals.xas"]
  end
  subgraph g_Channels["Channels"]
    p_channels["channels"]
    p_channels_interaction["channels.interaction"]
    p_channels_xr["channels.xr"]
    p_channels_r3["channels.r3"]
  end
  subgraph g_MIDI["MIDI"]
    p_midi["midi"]
    p_midi_rtmidi["midi.rtmidi"]
  end
  subgraph g_Link["Link"]
    p_link["link"]
    p_link_graph["link.graph"]
    p_link_channels["link.channels"]
  end
  p_procgeo_signals["procgeo.signals"]
  p_procgeo_channels["procgeo.channels"]
  p_channels_signals["channels.signals"]
  p_midi_channels["midi.channels"]
  p_instrument["instrument"]
  p_sound_ui --> p_sound
  p_sound_midi --> p_sound
  p_modelimporter --> p_procgeo
  p_signals_timeline --> p_signals
  p_signals_xas --> p_signals
  p_signals_xas --> p_xas
  p_channels_interaction --> p_channels
  p_channels_xr --> p_channels_interaction
  p_channels_r3 --> p_channels
  p_midi_rtmidi --> p_midi
  p_link --> p_midi
  p_link_graph --> p_channels
  p_link_channels --> p_link
  p_link_channels --> p_link_graph
  p_link_channels --> p_channels_interaction
  p_procgeo_signals --> p_procgeo
  p_procgeo_signals --> p_signals
  p_procgeo_channels --> p_procgeo
  p_procgeo_channels --> p_channels
  p_channels_signals --> p_channels
  p_channels_signals --> p_signals
  p_midi_channels --> p_midi
  p_midi_channels --> p_channels
  p_instrument --> p_channels_interaction
  p_instrument --> p_sound
  p_sound_midi -. "proposed (X4)" .-> p_midi_rtmidi
```

The graph is acyclic and each bridge is a package of its own, as the
owner decided. What the graph does not show is in X8: the tests of
`sound` depend on `sound.ui`, `sound.midi` and an assembly under
`Assets/`.

## 4. Defects found on the way

These are faults and not debt. Each was read twice. None was reproduced.

| # | Where | What | Fix | Effort |
| --- | --- | --- | --- | --- |
| D1 | [WebSocketTransport.cs](../Unity/Packages/com.sonosthesia.link/Runtime/Core/WebSocketTransport.cs) 221–240 | A frame's 64-bit length is read into a `long` and only `len > MaximumMessage` is checked. A length with the top bit set is negative: `count` is negative, `consumed` can be 0, and the receive loop at line 172 never advances. `Close()` cannot stop that thread, and with domain reload off it outlives Play Mode | Refuse `len < 0` | S |
| D2 | The same file, line 99 | The socket has no send time-out, and every send of `LinkClient` is on the main thread. A hub that stalls (paused, suspended, a full TCP window) freezes the Editor or the player | A send time-out of about 250 ms, treated as a close | S |
| D3 | [LinkDiscovery.cs](../Unity/Packages/com.sonosthesia.link/Runtime/Core/LinkDiscovery.cs) 98–126, 183–186 | `Stop` clears `_running` and closes the socket without joining the thread; `Start` sets `_running` again with a new socket. A thread that was in its 200 ms receive wait sees `_running` true and carries on with the new socket, beside the new thread. `LinkClient.ConnectToHub` stops and starts back to back. Expired entries are also never removed | A socket and a cancellation token per run; prune expired entries in `CopyHubs` | S |
| D4 | [SynthMonitor.cs](../Unity/Packages/com.sonosthesia.sound/Runtime/Unity/SynthMonitor.cs) 64, 143 | The unmanaged `_slots` buffer is sized with `SubtractiveSynth.SlotCount` and written with `WavetableSynth.SlotCount`. The two are separate literals, both 9 today. Raising the wavetable instrument's polyphony overruns native memory with no check | One constant for both (S3) | S |
| D5 | `channels.interaction`: `PointerChannelSource.cs` 432, `CollisionChannelSource.cs` 512 and 531, `TouchSource.cs` 486 and 504 | On disable or a change of channel these three sources call `ChannelWriter.EndAll`. `ChannelWriter.cs` 96–101 says a source must call `Release`, "so that a hub does not count it as a writer". The sequencer, the MIDI note source and the surface touch source call `Release`. A disabled interaction source may therefore still be counted as a writer of its channel | Call `Release`; better, H1 | S |
| D6 | `procgeo`: `FindEdgeId` (`TopologyBuild.compute` 308), `PG_QuaternionOrIdentity` (`RegionSet.hlsl` 45) | Each has two `return` statements. `Unity/AGENTS.md` says every procgeo kernel function that returns a value has one, for Metal. They evidently compile today; the rule as written is not met and nothing enforces it | Rewrite the two; add the lint of G4 | S |
| D7 | `signals/Runtime/Core/UrpLitColorControlSlot.cs`, `HybridControlConsumer.cs`, `signals.timeline/Runtime/TransformHeightControlSlot.cs` | These three early slots throw `ArgumentOutOfRangeException` on a bad handle. Invariant 8 says problems are reported, not thrown, and the nine later slots ignore a bad handle. `UrpLitColorControlSlot` also instantiates materials through `GetMaterials` and never destroys them | C4 | M |
| D8 | `procgeo/Runtime/Fields/FieldChannelEffectOperations.cs` 268 | `TrailChannelOperation` creates its state buffer outside `GpuBufferRegistry`, so the leak assertions (37 of them, in 16 test files) cannot see it | Create it through the registry | S |

Already known and open: `FollowOperation` throws after a script reload
(`Docs/ControlChannels/Backlog.md`, P1). H3 proposes a fix for its whole
class.

Suspected, read once, not confirmed:

- `LinkClient`: a pending command never times out (lines 116, 437,
  1257), so a lost result keeps its callback until disconnect.
- `ControlChannelHub._orderVersion` (line 72) is kept across a script
  reload while `_order` is rebuilt empty and the static version restarts;
  two reloads with the same enable sequence could leave `EnsureOrder`
  skipping with an empty order.
- `ContactTouchReader` frees a persistent `NativeArray` that is in flight
  at `Dispose` only when its callback arrives (lines 222–226, 420–422);
  if the callback never comes the array leaks.
- `HostBoundComponent.ResolveTarget` (lines 166–174) writes the parent it
  found into the serialized `target`, so "defaults to the nearest parent"
  may stay after a reparent.

## 5. Proposals across packages

### X1. Allocation tests that probably measure nothing *(checked twice)*

`Unity/AGENTS.md` and `Docs/ReactiveGeometry/Design.md` §13.1 both say
that `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor
whatever is allocated. Procgeo, Control Channels, MIDI, Link and Virtual
Instrument therefore read the profiler counter *GC Allocated In Frame*.

Sixteen test files still assert on the old call:

| Package | Files |
| --- | --- |
| `signals` | `ControlSourceTests`, `ControlShapingTests`, `ControlLaneTests`, `ControlRouteGroupTests`, `Slots/PhysicsSlotTests`, `Slots/DisplaySlotTests` |
| `signals.xas` | `Xas2SourceTests`, `Xas2EditorTests`, `Xas2TextQueryTests`, `Xas2CostMeasurements`, `Text/Xas2TextComponentTests` |
| `xas` | `XasReaderTests`, `Xas2ReaderTests` |
| `modelimporter` | `ImportedPerformanceTests`, `ImportedClipHostTests`, `ImportedRegionTests` |

One of them is `SteadyStateEvaluation_DoesNotAllocate`
(`signals/Tests/EditMode/ControlSourceTests.cs` 171–213), the test that
Control Signals invariant 2 names as its guard. If the guide is right,
that guard cannot fail.

**Proposal.** Port the sixteen files to the profiler counter, through the
one meter of X2. Expect some tests to turn red: that is the purpose. A
read of the executor, the target, the bindings and the mixers found no
allocation, so the number should be small.

Effort S–M. It is in no backlog.

### X2. One test-support package

Three kinds of test helper are copied from package to package, each copy
saying in a comment that it was copied so as not to cross sections:

- **The allocation meter.** `SteadyAllocation` is defined eight times:
  `ChannelsProbe`, `LayoutProbe`, `MidiProbe`, `LinkProbe`, procgeo's
  `PerformanceProbe`, the model importer's own, and twice in the
  channels-to-signals bridge (`BridgeFixture.cs` 171–185,
  `BridgeSpikeTests.cs` 64–75). About 25 more sites create a
  `ProfilerRecorder` inline. `AllocationMeter` is declared in both
  `channels` and `procgeo`.
- **The path to files outside the Unity project.**
  `Application.dataPath/../../Link/…` is spelled at ten sites.
- **The dependency checker** (X3).

**Proposal.** A package that only test assemblies refer to, for example
`com.sonosthesia.testing`, with the meter, the repository paths and the
dependency checker. Test assemblies already cross packages
(`link.channels` tests refer to `Sonosthesia.Link.Tests.EditMode`,
`instrument` tests to `Sonosthesia.Channels.Tests.EditMode`), so this
adds no new kind of dependency, but it is a new package that every
section's tests would depend on: the owner decides.

Effort M, low risk.

### X3. Dependency rules in one table

The rule "this assembly may refer only to those" is tested in six files
(767 lines: channels 242, midi 155, instrument 151, link 87, procgeo 75,
link.graph 57) and in five more tests inside other files. Each declares
its own `AssemblyDefinition` JSON class, and the same regular expression
over `"dependencies"` appears four times.

**Proposal.** One test with one table: for each assembly or package
prefix, the Sonosthesia prefixes it may refer to, and the flags "no
references" and "no engine". It checks the assembly definitions, the
`package.json` files and the compiled references. The whole dependency
graph is then readable in one place, and §3's diagram can be generated
from it. Port each existing assertion so that no rule is lost.

Effort M.

### X4. Two MIDI stacks

`sound.midi` was written before the MIDI section. About 310 of its 698
runtime lines now exist twice:

| `sound.midi` | MIDI section | |
| --- | --- | --- |
| `MidiParser.cs` (125 lines), with its own `MidiMessage` and `MidiMessageKind` | `midi/Runtime/Core/MidiBytes.cs` (`MidiByteParser`), `MidiMessage` | The same type names in two namespaces |
| `MidiPorts.cs` (95 lines) | `midi.rtmidi/Runtime/RtMidiPortLibrary.cs` | The same code, with the same comments |
| `MidiSynthInput.Scan` and its `Port` class (about 90 lines) | `MidiPortInput`, `MidiPortWatcher` | Hot-plug scanning |

It costs more than lines:

- `MidiSynthInput` opens every port. `RtMidiPortLibrary.cs` 8–11 notes
  that on Windows this stops `MidiPortInput` from opening the same port.
- The synth's MIDI input has no MPE: `MidiSynthMapper.Apply` sends any
  channel's bend to the global bend. The MIDI core has `MidiNoteDecoder`,
  and the engine has had per-voice values since Sound Phase 6.
- `MidiSynthMapper` and `ISynthTarget` still speak `SubtractiveParam`,
  and `MidiSynthInput.cs` 118–136 translates back, so a bend is
  multiplied by the range, divided by it and multiplied again.

**Proposal.** `MidiSynthInput` becomes an `IMidiReceiver` on any
`MidiInputComponent` that is an `IMidiThreadInput` (an interface that
`Docs/MIDI/Design.md` says "nothing uses" yet, and that is called on the
port's thread, which is the timing property `sound.midi` exists for).
`MidiParser.cs` and `MidiPorts.cs` go. An "every port" input is added to
`midi.rtmidi`. As a consequence a Link feed could play the synth.

`sound.midi` would depend on `com.sonosthesia.midi` and
`com.sonosthesia.midi.rtmidi`; the sound engine itself would not change.
`Docs/MIDI/Backlog.md` already leaves this "for the owner of Sound to
decide". Effort M. Risk: timing (the two stacks use different clocks) and
hot-plug; `MidiThreadTests` and `Sonosthesia.Sound.Midi.Tests` cover the
logic, and the live timing needs a listen.

### X5. Four hand-written JSON readers

| Reader | File | Lines | |
| --- | --- | ---: | --- |
| `LinkJson` | `link.graph/Runtime/Core/LinkJson.cs` | 369 | Ordered objects, a writer; its recursion has no depth limit |
| `Xas2Json` | `xas/Runtime/V2/Xas2Json.cs` | 429 | Has a depth limit |
| `MiniJson` | `instrument/Runtime/Pitch/MiniJson.cs` | 138 | |
| `MiniJson` | `link/Tests/EditMode/LinkFixtures.cs` 294–426 | 133 | Tests only; no bounds checks |

Beside them, `JsonUtility` is used in ten packages and Newtonsoft in the
model importer's Editor-only reader. `LinkPhase3Builder` writes hub
sessions with a `StringBuilder` while `LinkPhase4Builder` uses
`LinkJson`.

Each reader exists because its assembly has no engine references and
"refers to nothing". **Proposal** (owner decides): one leaf package with
no engine references, for example `com.sonosthesia.json`, holding
`LinkJson` with a depth limit, as the one dependency such assemblies are
allowed. Failing that: add the depth limit to `LinkJson`, and make the
Phase 3 builder use it.

Effort M for the package, S for the minimum.

### X6. Pitch constants, note maths and note names

- **Note number to frequency** is written four times:
  `instrument/Runtime/Pitch/PitchMath.cs` 20, a private `MidiToHz` in
  `sound/Runtime/Engine/SubtractiveVoice.cs` 683 and in
  `WavetableVoice.cs` 894, and inline in `ScrapedResonator.cs` 523 (with
  `/ 12f` where the two voices write `* (1f / 12f)`).
- **The twelve note names** are in a table eight times: `instrument`,
  `link.graph`, `procgeo.channels`, `signals` (`TextValueControlSlot`),
  `sound.ui` (`PianoKeyboardModel`), and three under `Assets`.
- **The default pitch and its limits** (60, 0, 127) are literals in
  `GestureSchema.cs` 62, `GestureMap.cs` 64 and 93,
  `SurfaceTouchSource.cs` 74, `LinkPitch.cs` and
  `LinkPitchOperation.cs`, although `ContactPitch` has constants.

**Proposal.**

1. Inside Sound: one `EngineMath.MidiToHz` (part of S1). S.
2. Inside Control Channels: move `DefaultPitch`, `Minimum`, `Maximum` and
   `Clamp` to the core, beside `ChannelSchemas.PitchedFields`, so that
   `procgeo.channels`, which may not refer to the interaction package,
   can share them. S.
3. Across sections: sharing the note names and the conversion needs a
   package below all of them. `Sonosthesia.Instrument.Pitch` already has
   no references and no engine; whether pitch theory becomes a package of
   its own is the owner's decision. Until then, leave the copies.

### X7. Test doubles and measuring code in runtime assemblies

| Code | Lines | Used by | Proposal |
| --- | ---: | --- | --- |
| `link/Runtime/Core/ScriptedHub.cs`, with `LoopbackTransport`, `ILinkRouteWork`, and `link.channels`' `LinkGraphRoute` | about 1,150 | Tests only (12 files in the packages, 7 under `Assets/Tests`); no scene creates one | Type `LinkConnection` on a small interface (a transport factory that can be pumped) and move these to a `Tests/Runtime` assembly, as `channels` has (L1) |
| `sound/Runtime/Unity/SynthMeasurement.cs` | 705 | Players, by a command-line hook at start (`RuntimeInitializeOnLoadMethod`, line 664). Subtractive synth only; names the scene `SynthPlay` | An assembly of its own that a build includes when it measures |
| `sound/Runtime/Engine`: `WavetablePrimitivesBurst`, `ResonatorPrimitivesBurst`, `BandEnergyMeterBurst` | small | Tests only | The same assembly, or the tests |
| `instrument/Runtime/Measure` (`GestureRender`, `GestureHarness`) and `RecordingVoiceTarget` | 453 | Tests only | An assembly `Sonosthesia.Instrument.Measure`. `GestureRender` holds the package's only unsafe code and its only use of `Sonosthesia.Sound.Dsp`, so the runtime assembly loses its unsafe flag and that reference (H6) |
| `signals/Runtime/Core/HybridControlConsumer.cs` | 73 | The Phase 2 demo builder | Demo code (C4) |
| `midi`: `ScriptedMidi.cs`, `midi.rtmidi`: `ScriptedPortLibrary.cs` | 316 | Tests and scenes | Small; leave, or move with the first row |

`ScriptedHub` also re-implements the Rust hub by hand, and nothing but
explicit tests compares the two (L2).

Effort M in all. Risk: mechanical edits to about 20 test files and their
assembly definitions.

### X8. Package tests that depend upward, and on `Assets/`

- `sound/Tests/PlayMode/Sonosthesia.Sound.PlayTests.asmdef` refers to
  `Sonosthesia.Sound.Probe`, which is in `Assets/Probe`, and to
  `Sonosthesia.Sound.UI`, `.UI.Synth` and `Sonosthesia.Sound.Midi`:
  packages that themselves depend on `sound`. The core package cannot be
  compiled and tested alone. *(checked twice)*
- That assembly is in a folder named `PlayMode` and is Editor-only. It is
  deliberate (its tests enter Play Mode themselves), but the name
  misleads.
- Package code names project folders: 14 `"Assets/…"` literals in the
  sound packages (among them `sound/Editor/FactoryWavetables.cs` 20 and
  92: `Assets/Wavetables`, `Assets/Patches`), and
  `"Assets/Scenes/Sound"` as nine literals in eight files, against the
  rule of one constant per section. The Control Signals package tests
  spell `"Assets/Scenes/ControlSignals/…"` in five files.
- Spike tests write under `Assets/` (`Assets/Phase5SpikeOutput`,
  `Assets/Phase10SpikeOutput`, `Assets/Phase5SlotSpikeOutput`), and
  `sound.ui/Tests/EditMode/SynthInspectorTests.cs` 19 writes a prefab at
  the root of `Assets/`.

**Proposal.** Move the one probe test to `Sonosthesia.Sound.Probe.Tests`,
`MidiThreadTests` to `sound.midi`, and the scene and panel live tests to
`Assets/Tests/Sound`, where the other sections keep theirs. One constant
class per section for its folders. Temporary files under one folder that
is deleted. Whether the sixteen wavetable recipes and the factory patches
move into the sound package is the owner's decision.

Effort M. Risk: scene and asset references.

### X9. One convention for manifests and assemblies

The packages that came from the former `ReactiveGeometry` project
(procgeo, signals, xas, the model importer and their bridges) and those
written since differ in six ways:

| Subject | Now | Proposal |
| --- | --- | --- |
| How a test assembly gets NUnit | 15 use the legacy `optionalUnityReferences: ["TestAssemblies"]`; 22 use `overrideReferences` with `nunit.framework.dll` and the TestRunner references | The second everywhere |
| `com.unity.test-framework` in `package.json` | Declared as a dependency by 6 packages (procgeo, modelimporter, signals, signals.timeline, signals.xas, xas); not by the 17 others, whose tests use it as much | Remove it from the six: tests are not a dependency of a package |
| Runtime assembly name | `Sonosthesia.X.Runtime` (Channels, Signals, ProcGeo, ModelImporter, Xas) or `Sonosthesia.X` (Midi, Link, Sound, Instrument, and the bridges `ProcGeo.Signals`, `ProcGeo.Channels`, `Channels.XR`, `Channels.R3`) | Choose one for new assemblies; renaming existing ones is not worth it |
| Test assembly name | `…Tests.EditMode` and `…Tests.PlayMode`; but `Sonosthesia.Sound.Tests`, `Sonosthesia.Sound.PlayTests`, `Sonosthesia.Sound.UI.Tests`, `Sonosthesia.Sound.Midi.Tests`, `Sonosthesia.Instrument.Pitch.Tests`, `.Layout.Tests`, `Sonosthesia.Link.Graph.Editor.Tests` | The first for new assemblies |
| What a package ships beside code | `README.md` in 4 (the Control Signals ones); `LICENSE.md`, `author` and `license` in the 3 sound ones; nothing in the 16 others | One choice for all: at least the licence |
| Inspector menus | `AddComponentMenu` under `Sonosthesia/<Section>` in Channels, Link, MIDI, Instrument; flat (`Sonosthesia/Light Control Slot`) in Control Signals; none on procgeo's 38 components, nor in `sound.ui`, `sound.midi`, `signals.timeline` | `Sonosthesia/<Section>/<Name>` everywhere |

Single items, each S:

- `Packages/manifest.json` lists 22 packages in `testables` and omits
  `com.sonosthesia.link.graph`, whose tests run all the same: an embedded
  package is testable without being listed. Remove the list, or complete
  it.
- `sound/package.json` declares `com.unity.collections`; no assembly
  refers to it and no container type is used.
- `link.channels/package.json` omits `com.sonosthesia.midi`, which its
  assembly refers to.
- `instrument`: `Unity.Mathematics` is referenced by the runtime and test
  assemblies and used by neither; `Sonosthesia.Instrument.Editor` refers
  to `Sonosthesia.Sound.Engine` without using it. Compile to confirm.
- `Sonosthesia.Sound.Tests` refers to `Unity.Burst` without using it;
  `Sonosthesia.Signals.Xas.Editor` to `Unity.TextMeshPro` likewise
  (suspected).
- `Sonosthesia.ProcGeo.Runtime.URP` refers to two URP assemblies, but no
  C# file in it uses a URP or SRP Core type: its dependence on URP is
  three shaders and `Shader.Find`.
- `signals.timeline/Tests/PlayMode` holds an assembly definition and no
  code. Delete it. *(checked twice)*
- `xas` allows unsafe code for one line (`XasReader.cs` 964,
  `*(float*)&value`). `BitConverter.Int32BitsToSingle`, which version 2
  uses, removes the flag from two assemblies.
- `Sonosthesia.Channels.Interaction.Tests.EditMode` is compiled only with
  the Input System, but one of its twelve files needs it. Without that
  package eleven unrelated test files vanish silently. Split the one file
  out.
- `midi.rtmidi` has three names: the assembly `Sonosthesia.Midi.RtMidi`,
  the namespace `Sonosthesia.Midi.Ports`, the display name "Sonosthesia
  MIDI Ports". Choose one.
- `signals.timeline` is displayed as "Sonosthesia Manual Curve Signals",
  and its README describes `ManualControlTrack` and
  `ManualControlBehaviour`, which no longer exist, and says the package
  avoids a fixed channel bank, the opposite of the 64 fixed slots it has.
  The README of `signals` tells the reader to implement
  `IControlSignalProvider`, which does not exist either. Rewrite both,
  short, pointing to `Docs/ControlSignals`. *(checked twice)*
- `package.json` descriptions are stale in `channels` (no operations),
  `channels.interaction` (no touch, endpoints, gates or pitch) and
  `instrument` (no layouts).
- Assembly definitions are indented with 2 spaces in some packages and 4
  in others.

### X10. Names that record history instead of purpose

- **Test categories.** The sound package has 59 category names, nearly
  all milestones (`P4M12`, `P5M8`, and `M8`, `M10`, which no longer say
  which phase). The other sections name a purpose: `ChannelsPerformance`,
  `LinkPerformance`, `InstrumentPerformance`, `ProcGeoPerformance`.
  Procgeo has both `Spike` and `ProcGeoSpike`; `signals.xas` has
  `Measurement`.
  **Proposal:** per section `<Section>Performance`, `<Section>Spike`,
  `<Section>Live`, and for sound `SoundGolden`; the milestone stays in a
  comment. The commands that `Unity/AGENTS.md` and the documents give
  must change with them.
- **Files.** Thirteen test files are named after a phase
  (`Phase3FieldTests` … `Phase6BranchRenderingTests` in procgeo,
  `Phase5Spikes`, `Phase6Spikes`, `Phase6CostTests` in sound,
  `Xas2Phase9RequestTests`, `Phase10LaneSpikeTests`). Name them after
  what they test.
- **Comments.** Non-test code cites a phase or milestone in about 190
  files (77 in `sound`, 35 in `sound.ui`, 33 in `procgeo`). In procgeo 44
  comment lines cite a section or decision of a plan that is now in
  `Done/`, and two strings that a user sees do too ("(D12)" and "(D9)",
  `ContactSurface.cs` 22 and 282). A reference to `Design.md` ages
  better than one to a finished plan. Fix them when a file is touched,
  not in one sweep; fix the two strings now.
- **Spikes.** Nineteen test files are spikes. Some are explicit, some run
  with every pass (the r3 spike, the four of the channels-to-signals
  bridge, the ten of `signals` and `signals.timeline`,
  `PlatformSpikeTests`). Those kept as canaries on Unity's behaviour
  should say so in their name; the others should be explicit.

### X11. Static state: a policy and 220 warnings

The project enters Play Mode without a domain reload
(`ProjectSettings/EditorSettings.asset`: `m_EnterPlayModeOptions: 1`),
and Unity 6.7's analyzer asks each type with static fields for an
`AutoStaticsCleanup` or `NoAutoStaticsCleanup` attribute.

- The packages written in this project carry `[NoAutoStaticsCleanup]` at
  about 60 sites, spelled three ways (bare, qualified with
  `Unity.Scripting.LifecycleManagement.`, and with `global::`). The
  registries of enabled components are right to keep their state: they
  fill and empty in `OnEnable` and `OnDisable`.
- The packages that came from Unity 6.6 (procgeo, signals, xas, the model
  importer) have none, hence the 220 warnings `UAL0010` and `UAL0013`
  that `Unity/AGENTS.md` records.
- A few statics hold state with no reset at Play that this review
  found: `ControlPhysics.RunInEditMode`
  and `FrameOverride` (public test hooks in `signals/Runtime/Slots`),
  `PhysicsWorldControlSlot._active`, `MidiPortLibrary._library`,
  `LinkSchemaRanges.s_added`, `ChannelObservables.s_sources`. Whether any
  of them is wrong after a second Play was not tested.

**Proposal.** Decide per static, once: cleaned at Play, or kept and why.
Write the attribute one way. Bring the four older areas to it, which
clears the warnings. Effort M, mostly mechanical; the hooks above deserve
a look each.

### X12. "Channel" means two things

In procgeo a *channel* is a per-vertex value for a material (twelve
`Channel*` types in `procgeo/Runtime/Channels`). In Control Channels it
is a set of streams. `ChannelDeclaration` exists in both, and the bridge
`procgeo.channels` has to qualify the name
(`procgeo.channels/Runtime/SurfaceTouchSchema.cs` 114). `Timing` and
`AllocationMeter` are also declared in both.

**Proposal.** Rename procgeo's struct, for example
`VertexChannelDeclaration`, and say "vertex channel" in its documents.
It is a plain serializable struct inside components, so scenes should not
be affected; confirm before renaming. Effort S.

## 6. Proposals by area

### 6.1 Sound (`sound`, `sound.ui`, `sound.midi`)

Healthy at the surface: a deliberate real-time design, golden render
hashes as a net, consistent namespaces, no dead types. The debt is
structural: three instruments were added in turn and each copied the
previous one's engine shell, voice life cycle, parameter bookkeeping and
host. Phases 4 and 5 drew out part of it (`SynthRealtimeCore`,
`SynthControlCore`, `NoteSynthGeneratorBase`, `ParamControlBinder`); the
engine layer was never done, and shared vocabulary still lives on the
subtractive synth.

| # | Proposal | Evidence | Effort, risk |
| --- | --- | --- | --- |
| S1 | Draw the engine shell out of the two synths: an `EffectRack` (chorus, delay, reverb, gates, their memory), a `ParameterBlock` (smoothers and values), `EngineMemory.Alloc/Free`, `EngineMath` (`DbToGain`, `MidiToHz`, `PanGains`, `UnisonFactor`) | 275 of the 359 lines of `SubtractiveSynth.cs` match `WavetableSynth.cs`: `Alloc<T>` (a third copy in `ScrapedResonator.cs` 224), the effect set-up in `Create`, both `Render` loops line for line, `Switch`, `ClearEffect`, `StepGate`, `ProcessEffects` | M. Bit-exactness and inlining: keep expressions textually identical. `GoldenRenderTests` (8 hashes) and the cost tests guard it |
| S2 | A `NoteSlot` struct for the life of a note (active, fading, pending, id, age, expressions, absolute values), held by both voices | 179 matching lines between `SubtractiveVoice.cs` and `WavetableVoice.cs`: `TakePeak`, `Emit`, `MarkStart`, `Steal`, `Fade`, `SetPending`, `SetExpression`, `NoteOff`, `AllNotesOff`, `SetValue`, `AdvanceAbsolutes` | M. As S1; `VoiceStateTests`, `VoiceEventTests`, `StageFactorTests` |
| S3 | An `EngineLimits` class (`MaxVoices`, `SlotCount`, `ControlBlockFrames`, fade times) that both engines use; shared types in files of their own | D4. Shared code reaches into `SubtractiveSynth` for five constants and into `SubtractiveVoice` for three. `VoiceState` and `VoiceFlags` are declared in `SubtractiveVoice.cs`, `ParamSpec` and `NoteExpression` in `SubtractiveParameters.cs`, `EffectGate` in `SubtractiveSynth.cs` | S. None functional |
| S4 | One `ParamTable` per instrument (count, cached `ParamInfo[]`, a dictionary from name to index, specs) and one `ParameterTargets` helper for the three generators; `SynthPatch.Resolve(ParamTable)` replaces six methods | `SynthPatch.cs`: three `Create…Default` and three `Resolve…` with the same loops. `TryParse` three times, a linear scan that calls `Enum.ToString()` per candidate. 199 of the 276 lines of `SubtractiveSynthGenerator.cs` match `WavetableSynthGenerator.cs`. In Edit Mode, `WavetableBinding.Refresh` asks for 371 parameters and each request resolves the whole patch: a cubic cost (estimated, not measured) | M. Patch round trips; `SynthPatchTests`, `FactoryPatchTests`, `SynthPresetTests`, the UI tests. The typed public methods stay as one-line wrappers |
| S5 | One helper file for the sound tests | `FirstDifference` in 12 copies, `Inv(FormattableString)` in 30, note-to-frequency helpers in 7, `Db` in 5, `Rms` wrappers in 6, `RenderOffline` in 4 | S |
| S6 | Less glue per engine: one `TakeEvents(VoiceEventSink*, frame)`, and a generic constraint for the managed `OfflineRenderer` | `OfflineRenderer.cs` holds the same block loop four times; `SynthMonitor.TakeEvents` three times; the three `…Realtime.Process` bodies differ only in the engine's type. `Docs/Sound/Design.md` rejected a generic real-time struct for Burst's sake, so that part needs a spike first | S for the two named |
| S7 | UI copies and names | `WavetableTouchSurface.cs` repeats 80 of the 98 lines of `SynthTouchSurface.cs`; `SynthState.cs` and `ResonatorState.cs` share 87 of 111 lines. "Synth" means the subtractive synth in some names (`SynthTouchSurface`, `SynthState`, `SynthPatch.Resolve`) and any instrument in others (`SynthGeneratorBase`, `SynthPatch`). `KeyboardSynthInput` is computer keys; `SynthKeyboardInput` is the on-screen piano | S–M. Renames touch scenes; keep the GUIDs |
| S8 | `SequenceSynthInput.cs` 165 applies parameter steps only when the synth is a `SubtractiveSynthGenerator` | A leftover of the first instrument | S |

With S1 to S4 done, a fourth instrument (the semi-modular one that has no
plan yet) starts from parts instead of a third copy.

### 6.2 Reactive Geometry and the model importer

Healthy: the dependency directions hold, GPU buffers are tracked and
asserted, there is no orphan shader, the 28 authoring components are a
few lines each over shared bases, and the two bridges are consistent
with each other. The debt is in the host, which grew one stage at a
time; in compute plumbing that exists in two generations; and in
contracts between C# and HLSL that only comments hold.

| # | Proposal | Evidence | Effort, risk |
| --- | --- | --- | --- |
| G1 | An `IMotionStage` (`Step`, `Skip`, `CatchUp`, `Reset`, `MaximumReach`, `Dispose`) with four adapters, and one `IGeometryHost` with a generic registration | `ProceduralMeshRenderer.cs`: the choice between path, region, surface and simulation is an `if/else` chain at six sites (257–273, 288–303, 316–328, 418–449, 739–750, 838–847) *(first site checked twice)*, with four clocks. It implements six host interfaces that nothing else implements and holds seven near-identical `Register`/`Unregister` pairs. Every component finds its host as `IPathDeformerHost` and downcasts: 12 `as I…Host` casts, 13 checks for the concrete class | M. Registration order and clocks. About 250 host lines fewer, and it prepares backlog P2 item 6 (simulation and paths on the same geometry) |
| G2 | One generation of compute plumbing | Kernels: 11 files call `Resources.Load` and `FindKernel` themselves (52 calls); a dozen newer ones use `ComputeKernelReference`, which lives in `Runtime/Paths/PathTypes.cs`. Property identifiers: four styles, 314 declarations, 24 names declared two to four times; 89 calls pass a string, some per fixed step (`NeighbourSimulation.RecordStep` 244–280). Buffers: four private `Create(name, count, stride)` beside `GpuBuffers.Structured<T>`. `(n + 63) / 64` is written 31 times | S–M, mechanical; the Edit Mode suite covers it |
| G3 | A test of the C# and HLSL layouts | Hand-mirrored structs with no check: `SphereProperties` (64 bytes), `SphereSet` (48), `SphereState` (80), `TouchRecord` (80) in `ContactStage.cs` 126–203 against `Contact.compute` 18–65; `StrikeRecord`; `DeformationEventRecord`. Strides 48 and 8 as literals (`GeometryResource.cs` 21, 27). `GeometryHeader` defined in two compute files. The vertex stride as `* 6` at 16 test sites. A 17-bit triangle mask on both sides. One Edit Mode test can assert each size and parse the HLSL constants | S, no risk |
| G4 | A lint for the Metal rule | D6. About 30 lines of text search over the shader files, as an Edit Mode test | S |
| G5 | One face-normal function, and one convention | `FaceNormal` is identical in `PathPipeline.compute` 375 and `SurfacePipeline.compute` 76; the same loop is written twice more in `NeighbourSimulation.compute` and `Normals.compute`. Those two weight by area; path and surface average unit normals. So a mesh's normals depend on which stage moves it. The owner chooses the convention | S. Bit-exact tests (`PathSurfaceStageTests`) |
| G6 | Shared test helpers, and one `GeometryBuild.Run(generator)` in the runtime | `Read<T>(GraphicsBuffer)` in 9 private copies in procgeo's tests and 3 in the model importer's; `Host(…)` in 13; an `_owned` list with its tear-down in 16; the model importer's `Load(path)` in 10. The sequence generate, topology, attributes, validate exists once in the host (383–410) and seven times in tests | M, low risk |
| G7 | Model importer: one `SkeletonPose`; split two long methods | `PathBaker.Resolve` (364–393) and `ClipBaker.ParentFirst` with `Compose` (192–260) do the same joint mathematics, and `ClipBaker.cs` 68 says so and guards it at run time. `ModelBaker.Bake` is one method of about 400 lines, `PathBaker.Bake` about 280, both already divided by comments | S–M; 132 tests on 11 fixtures |
| G8 | Deformer Inspectors that cannot lose a field silently | `Editor/PathDeformerEditors.cs`: 12 editors whose only content is a list of serialized field names. `AddField` (236–242) skips a name it does not find, so a renamed field vanishes from the Inspector without an error, and no test refers to the Editor assembly | S |
| G9 | Types in files of their name | `HostBoundComponent`, the base of 28 components, is in `SpatialDeformerComponent.cs`; `GeometryValidator` in `AttributeProcessor.cs`; `ComputeKernelReference` in `PathTypes.cs`. `ISimulationStageHost` is in `Runtime.URP`, the five other host interfaces in `Runtime` | S; keep the `.meta` files |
| G10 | Vestiges | `AttributeStats` (`AttributeOperator.cs` 110) has no reference. `AttributeRecipe`, `ScalarAttributeOperator` and `AttributeOps.compute` are used only by `Phase3OperatorTests` (the design documents them: the owner's call). `PathDeformationPipeline.Record(deformers…)` executes despite its name and is used only by seven test calls. `meshSmoothingRadius` is serialized, validated and unused. The host logs "Generated …" at every generation (line 457), so once per host at every enable and reload | S |

### 6.3 Control Signals and XAS

The core is in good shape: the chain from opcode to signature to builder
to executor to target is coherent, all 82 opcodes have a signature, an
executor case, a documentation entry and a node, and the invariants hold
on reading. The weakness is the net under it (X1, C1). The largest debt
is XAS version 1 beside version 2.

| # | Proposal | Evidence | Effort, risk |
| --- | --- | --- | --- |
| C1 | A table-driven test that builds and evaluates a one-operation graph for every opcode and value type; then values for the mathematics, rotation and colour operations | 42 of the 82 opcodes are named in no test, by text search over every test file: among them Subtract, Divide, Min, Max, Select, Slew, Pow, Normalize, Dot, Cross, Slerp, FromHsv, ToHsv, Gradient, PeakPick, Gate, Hold, DelayEvents, Oscillator *(six checked twice)*. 31 of the 42 are used by no demo builder either. Nothing checks that the executor and the signatures agree on each operation. A test may reach one through a scene's graph; that was not excluded | S for the smoke test, M with values |
| C2 | Port the allocation tests | X1 | S–M |
| C3 | Retire XAS version 1 (backlog item 11, P2); do not merge the helpers of the two versions meanwhile | Version 1 is 1,740 lines in `signals.xas` and 1,126 in `xas`, outside tests. What exists twice because the versions share no code: two preview renderers, two min/max pyramids, three CRC-32C implementations, two little-endian readers, two track mixers with the same event-window table. Version 1 is still used by the Phase 1, 2, 4 and 5 builders and by two model importer builders (`ModelImporterGlowDemoBuilder`, `ModelImporterShapeDemoBuilder`), which the backlog item does not mention | L. Six or more scenes to rebuild in two sections |
| C4 | Bring the three early slots to the form of the nine in `Runtime/Slots` | D7. Each has a public `ControlSlotCount` that no interface declares and nothing reads, and no `AddComponentMenu`. `UrpLitColorControlSlot` duplicates an entry of `MaterialPropertyControlSlot`. `HybridControlConsumer` is a demo component in the runtime core. `TransformHeightControlSlot` is in the Timeline package and has nothing to do with Timeline | M. Serialized references in the Phase 2 to 5 and 7 scenes: rerun their builders; `Design.md` names these types |
| C5 | Lane ports stated once | The one exception to invariant 1: `ControlGraphBuilder.Lanes.cs` 130–174 defines the lane ports and each of the nine nodes in `ControlLaneNodes.cs` restates them. The chain that builds an output port is also written five times, once of them in `channels.signals/Editor/ChannelNodes.cs` | S–M. Port names are serialized in `.controlgraph` assets: keep them |
| C6 | Parameters with a type | `ControlParameterSpec(Name, Default)` has no type, hence 16 `ParameterOptionType(string)` overrides with string switches, and `ValidCurve` hard-codes the largest enum value. The executor reads 52 parameters by position and 12 by a named index. A reordered parameter still compiles | M. Serialized option names must not change |
| C7 | One base for the Timeline mixers | The three mixers share their fields, the start and end of `ProcessFrame`, `Bind`, `OnGraphStop` and `OnPlayableDestroy`, about 30 lines each. Do it after C3, which leaves two | S |
| C8 | Test fixtures | `TestSource` and `FloatSlot` are declared in two test files; `ControlTestGraphs.cs` exists for them. `ControlNodeTooltipTests` and `ControlGraphLayoutTests` are under `Assets/Tests/EditMode`, and `Unity/AGENTS.md` attributes them to the package's assembly | S |
| C9 | Small things | 26 `IsFinite` checks in the slots with one private helper. `ControlSourceBinding.SetContinuous` and `AddEvent` throw with interpolated strings on write paths. `Xas2RequestSet.Bind` catches only `InvalidDataException` where `Xas2Analysis.File` also catches `IndexOutOfRangeException`. `ControlCurveTrack.cs` writes `stackalloc float[4]` and not `ControlValueType.MaximumWidth`. `Xas2Request.cs` restates the wire defaults in four places | S |
| C10 | Files | Split `Xas2Nodes.cs` by family. `ControlSignalGraphCompiler` is in `ControlSignalGraphImporter.cs`; `ControlPhysics` in `ControlFreshness.cs` | S; keep the `.meta` files |

### 6.4 Control Channels and Virtual Instrument

The core is cohesive and well factored: six operations share one base
and one Inspector, per-frame paths are free of allocation, the execution
order is explicit. The debt is at the edges, where each phase and each
bridge copied a pattern instead of extending the core.

| # | Proposal | Evidence | Effort, risk |
| --- | --- | --- | --- |
| H1 | An abstract `ChannelSource` component in the core: the channel's name, the binding, the writer, `Release` on disable or change, a list of problems, a hook when the channel changes; and one Inspector for every source, modelled on `ChannelOperationEditor` | The same block is in `PointerChannelSource` (407–449), `CollisionChannelSource` (468–538), `TouchSource` (439–516), `ChannelSequencer` (179–207), `MidiNoteSource` (196–254), `SurfaceTouchSource` (441–478) and `TakePlayer` (103–125). D5 is a consequence. A source's problems ("No pointer provider", "No pad collider", "No camera", "No volume") are only in a property: no source has an Inspector and nothing logs them; two backlog items (P1 "report a schema that does not fit", P2 "pitch counters in an Inspector") are the same gap. The pitch-at-begin block is copied three times and the contact mathematics twice | M. Script GUIDs do not change, so scenes keep working. The MIDI and procgeo bridges adopt it later, in their sections |
| H2 | Registration that the hub hears: `ChannelSchemas.Register` raises a version or an event that a hub with an unknown schema compares | `EnsureRegistered` with `RebuildHubsThatMissedIt` (about 30 lines) is near-identical in `MidiNoteSchema.cs`, `SurfaceTouchSchema.cs`, `GestureSchema.cs` *(these three checked twice)* and in two demo schemas under `Assets/Scenes/Link/Demos`. Edit Mode registration is done three ways: an Editor class, `#if UNITY_EDITOR`, or not at all (`gesture`). The cause is that the hub reads the registry once | S. Each bridge then needs one line |
| H3 | Mark runtime-only fields `[NonSerialized]`, and one reflection test that fails on a private field of a serializable type in a component that is neither serialized on purpose, non-serialized nor read-only | The open P1 bug: `FollowOperation.cs` 53–60 keeps `_freeSlots` and `_freeCount` across a script reload, which Unity serializes for private fields of a live object, beside `_slots`, which it rebuilds. About 85 such fields in 27 runtime files of this area; 11 are marked | S–M, low risk. Closes the bug and its class. The test is worth running on every section |
| H4 | A field declared in fewer places | Adding one `touch` field means editing its name constant, the schema's list, a handle, a `Bind` line and the detail chain in `TouchSource`, and Link's `LinkSchemaRanges`. Nine private `Handle(schema, name)` helpers exist because `ChannelSchema.GetHandle` has no typed, null-safe form. (a) Add it: S. (b) A struct of resolved handles beside each core schema: M. (c) Carry the range on the field's definition, so that `LinkSchemaRanges` and `GestureSchema.RangeOf` read it: the owner's decision (Link's open question O2) | S to M |
| H5 | Pitch constants in the core | X6, point 2 | S |
| H6 | Instrument: measuring code in an assembly of its own; drop stale references | X7, X9 | S |
| H7 | Small duplicates | `field.component` parsing is in `ChannelMap.cs` 174–203 (accepts xyzw and rgba) and in `GestureMap.cs` 260–301 (xyzw only): one public `ChannelSchema.TryParseComponent`. The "list of fields for a message" helper is written three times | S |
| H8 | Dead code | `ChannelObjectIds` (in `channels/Runtime/Unity/ChannelBinding.cs`) has no user in `Packages` or `Assets`, and keeps every object it is given for the life of the process *(checked twice)*. `LayoutChannels.Of` is unused | S |
| H9 | Two splits worth making | The hub's step ordering and writer check (`ControlChannelHub.cs` 351–518) into a plain class that a test can use without a component; the pointer pad's geometry (`PointerChannelSource.cs` 297–405) into a struct | S each |
| H10 | Consistency | A problem is a `string Problem` on seven components and a list `Problems` on six. Counters are `int` in sources and `long` in operations. `GestureMappingEditor` is the only IMGUI Inspector of the area. `PointerChannelSource` and `CollisionChannelSource`, but `TouchSource` | S, with H1 |

A question for the owner: `instrument/Runtime/Takes` (528 lines) records
and replays a channel and depends on the channels core alone, apart from
one line. It is a Control Channels feature that lives in Virtual
Instrument.

### 6.5 MIDI and Link

Layering is strict and tested, binary decoding never reads past the end
of a frame, generated code is pinned by tests, and leaving Play Mode
closes sockets, threads and ports. The debts are the test double in the
runtime core, hand-written network code that only explicit tests run
(D1 to D3), and a retirement that is documented and not done.

| # | Proposal | Evidence | Effort, risk |
| --- | --- | --- | --- |
| L1 | Move `ScriptedHub` out of the runtime | X7 | M |
| L2 | Pin `ScriptedHub` to the hub with a fixture: a configuration and the leaves of `hub/state` it must give, asserted by a Rust test and a C# test | `ScriptedHub.cs` 218–301 is a line-by-line port of `hub_state_leaves` (`Link/Hub/core/src/hub.rs` 2140–2213), without the ports and the hub's own channels that the Rust writes. `LinkHubView` is tested against `ScriptedHub` only, so a leaf renamed in Rust passes every default test | S–M; it also needs a Rust test |
| L3 | Tests of the WebSocket transport that run by default, against a `TcpListener` in the test (the spike at `LinkHubSpikes.cs` 109 already has one): fragments, a ping inside a fragmented message, 16- and 64-bit lengths, a message too long, close, a bad accept key | `WebSocketTransport.cs` (388 lines) is exercised only by explicit tests. D1 and D2 are in it | S–M |
| L4 | Retire `LinkPitch`, `LinkPitchOperation`, `LinkPitchedSchemas` and the assembly `Sonosthesia.Link.Channels.Interaction` (`Docs/Link/Backlog.md` §4) | `LinkPitch` (47 lines) is a near copy of `ContactPitch`; `LinkPitchedSchemas` only forwards (`EnsureRegistered() => true`); the assembly refers to no Link assembly. Still used by `LinkPhase3Builder` (19 references), the scenes `5 Touch To MPE`, `6 Strikes To Notes` and `7 Channel Latency`, their tests, and `LinkPitchOperationTests`. `LinkPitch.cs` 11 cites a `GesturePitch` that does not exist | S–M. The three scenes and their hub sessions are rebuilt; `scene_sessions` in `Link/` reads them. About 310 lines, one assembly, one channel and one frame of delay per contact fewer |
| L5 | One by-name test of the three field-type enums | `ChannelFieldType`, `LinkFieldType` and `LinkGraphType` are joined by `(X)(byte)` casts at four sites. `ChannelFieldType` has implicit values and belongs to another section. One test covers three of the types | S |
| L6 | Smaller gaps in the mirrors | The graph templates of `Link/Graphs/Templates` have no count guard: a missing folder gives zero test cases without a failure (the fixtures have a guard). `LinkSchemaRanges` is pinned by a regular expression over the hub's `schema.rs` with a row count written in the test: a JSON table in `Link/Specs` read by both sides would be sturdier. `LinkNoteFixtureTests` has four `Assert.Ignore` branches for options the Unity encoder lacks; whether each of the three fixtures runs was not established | S each |
| L7 | A `MidiThreadBuffer` in the MIDI core | `LinkEventsFeed` (`LinkFeeds.cs` 66–175) and `MidiPortInput` implement `IMidiThreadInput` the same way: a ring, a lock, copy-on-write receiver lists, a drop counter | S; the allocation tests cover it |
| L8 | `LinkClient` in partial files | 1,264 lines: the state machine, subscriptions, the receive thread's dispatch, channels and sending. `LinkCompiledGraph` already does this. Also: `HasOffset` is a plain property written from two threads, and `_sendLock` guards a writer that only the main thread uses | S, optional |

The two Graph Toolkit editors (Link's mapping graphs and Control
Signals') share little worth drawing out: their nodes come from different
sources by design (a JSON catalogue, `ControlOpSignatures`). Leave them
unless a third editor appears.

## 7. Decisions for the owner

The rules say that areas stay apart unless a plan says otherwise. These
proposals touch that rule, or another standing decision:

1. **A test-support package** that every section's tests refer to (X2,
   X3).
2. **A leaf package for JSON** that assemblies "with no references" may
   refer to (X5).
3. **A home for pitch names and note mathematics** below the sections
   that use them (X6).
4. **`sound.midi` on the MIDI packages**: a dependency of Sound on MIDI
   (X4).
5. **Changes to the Control Channels core asked for by its users**: a
   source base class, registration the hub hears, pitch constants, a
   typed handle lookup (H1, H2, H4a, H5); and whether a field's range
   belongs on its definition (H4c, Link's O2).
6. **Retiring XAS version 1**, including two model importer scenes (C3).
7. **One normal convention** for every motion stage in procgeo (G5).
8. **Whether takes belong to Control Channels** (§6.4).
9. **Whether the factory wavetables and patches move into the sound
   package** (X8).
10. **The conventions of X9**: assembly and test assembly names, what a
    package ships, menu paths.
11. **A policy for static state** (X11).

## 8. A possible order

**First: the net, and the defects.** Small, local, low risk, and they
make everything after safer.

- X1 (allocation tests), C1 (every opcode), G3 and G4 (layouts, Metal).
- D1 to D8.
- H3 (non-serialized runtime fields and its test).
- The single items of X9; the READMEs.

**Second: shared pieces inside one section, or agreed between two.**

- H1 and H2 (sources and registration), then L4 (retire `LinkPitch*`).
- X2 and X3 (test support), once decided.
- X7 (test doubles out of runtime), with L2 and L3.
- S3, S5, G2, G6, G9, G10, C4, C8 to C10.

**Third: the larger restructurings, each worth a phase plan.**

- S1, S2 and S4 (the sound engine's shared parts), best done before the
  next instrument.
- G1 (motion stages), before simulation and paths share a geometry.
- X4 (`sound.midi` on MIDI).
- C3 (XAS version 1), then C7.
- C6 (typed parameters).

## 9. Found healthy

So that it is not checked again soon:

- No `TODO`, `FIXME`, `HACK`, `[Obsolete]` or commented-out code in any
  package.
- Every C# file's namespace matches its assembly's root namespace; every
  file and folder has its `.meta`, and no `.meta` is orphaned.
- No file outside tests holds two `MonoBehaviour` or `ScriptableObject`
  classes.
- The dependency graph is acyclic; the cores of channels, midi, signals,
  procgeo, xas and sound depend on no other Sonosthesia package; the
  three assemblies declared without engine references have none.
- **Sound.** `allowUnsafeCode` is justified wherever it is set;
  serialization is `JsonUtility` only, with the invariant culture; the
  generator's life cycle and the MIDI input's locking read correctly.
- **Procgeo.** All 100 kernels are named from C#; buffers are released on
  disable and destroy; the sphere cap of 1,024 is defined once and passed
  as a uniform; mutable static state is small.
- **Control Signals.** Invariants 1 (for operations), 3, 7 and 8 hold on
  reading; `Xas2File.Open` validates header, checksums, sizes and bounds
  on managed arrays; `Manual.md` names every node class.
- **Control Channels.** The operations and their Inspector; the static
  registries of enabled components; the execution order; `Arrangements`
  (seven pure functions over shared tables, not copies).
- **MIDI and Link.** `LinkReader` and its 16 MiB cap; the WebSocket's
  accept key, masking, fragments, ping and close; the freshness of the
  generated node classes and catalogue text; the protocol frames against
  33 fixture pairs.

## 10. Noticed outside `Unity/Packages`

Not reviewed, only seen on the way:

- `Unity/AGENTS.md` is 65 KB. Single table cells run to several thousand
  characters, and the test table keeps the history of counts by date,
  which the rules assign to `Done/`. It is loaded into every agent
  session.
- `Unity/Assets/Editor/Link/LinkPhase3Builder.cs` is 1,395 lines and
  writes JSON by hand (X5).
- `Docs/ControlChannels/Backlog.md` still lists shader functions that
  are now fixed (line 183), and asks at P3 for an Editor assembly that
  the interaction package now has.

## 11. Progress

The owner asked on 2026-12-23 for the proposals to be implemented. A
proposal that names one thing to do was done; one that names a choice,
or that removes something in use, was left for the owner. What changed is
described where it belongs, in each section's `Design.md`. The owner then
answered four of the questions the same day: retire XAS version 1 (C3, with
C7 after it), the finer meshes for the two Phase 9 scenes, remove
`AttributeRecipe` (G10), and create the shared packages (X5, X6 point 3).

### Done

| Subject | Items |
| --- | --- |
| Defects | D1 to D8 |
| Across packages | X1, X2, X3 (the package `com.sonosthesia.testing`, with the dependency table of every section), X4, X5 (the package `com.sonosthesia.json`), X6 (point 3 is the package `com.sonosthesia.pitch`), X7, X8 but for the factory assets, X10, X11, X12 |
| Sound | S1 to S6, S8; S7 but for the names |
| Reactive Geometry, model importer | G1 to G4, G6 to G10 |
| Control Signals | C1 to C10 |
| Control Channels, Virtual Instrument | H1, H2, H3, H4 (a), H5 to H9; H10 but for the names |
| MIDI and Link | L1 to L8 |

Of X9, the test assemblies' references, the manifests, the single items,
the indentation and the component menus (`Sonosthesia/<Section>/<Name>`,
held by `ComponentMenuTests`).

Some things came out otherwise than proposed:

- **C6.** Every number that is no value of its parameter's enum is now
  refused when a graph is built, not only for curves.
- **G1.** A geometry on the surface stage that has shape keys now has
  bounds that count both reaches, so they are larger than before.
- **H3.** The test runs on every section, as suggested. Fields of thirteen
  assemblies outside Control Channels and Virtual Instrument are counted
  in its table `NotYet` and left to their sections: some may hold what
  must survive a script reload.

- **X5.** Sound's patches stay on `JsonUtility`, which suits them. The XAS
  reader keeps its typed tree over the shared parser.
- **X6, point 3.** The sound engine keeps its own note mathematics, which
  Burst compiles and the golden renders freeze. Note names are written
  with `#` everywhere; the touch pitch Inspector used `♯`.
- **C3.** Version 1 files are refused, not converted or played through the
  version 2 track, as the backlog had it: only demo fixtures were left in
  that format, and the builders now write them as version 2.

The counts of the tests run after the work, and the few that fail, are in
`Unity/AGENTS.md`. The explicit tests (measurements, the release hub,
Live) were not run.

### Waiting for the owner

Each is also in the backlog of its section, under its decisions (§2):
G5 in [Reactive Geometry](ReactiveGeometry/Backlog.md); X8, S7 and the
licence (X9) in [Sound](Sound/Backlog.md); H4, H10 and the assembly
names (X9) in [Control Channels](ControlChannels/Backlog.md); takes in
[Virtual Instrument](VirtualInstrument/Backlog.md); the name of
`midi.rtmidi` (X9) in [MIDI](MIDI/Backlog.md). Update them there.

| Item | The question |
| --- | --- |
| G5 | Which normals: weighted by area, or the average of unit normals? It changes how some surfaces are shaded |
| §6.4, takes | Do takes move from Virtual Instrument to Control Channels? |
| H4 (b), (c) | A struct of handles per schema; a field's range on its definition (Link's O2)? |
| X8 | Do the factory wavetables and patches move into the sound package? |
| X9 | One form for assembly names; the licence each package ships; which of the three names of `midi.rtmidi` |
| S7, H10 | Names: `KeyboardSynthInput` and `SynthKeyboardInput` are too alike; `TouchSource` beside `PointerChannelSource` |
| X4 | The synthesizers played by a real MIDI keyboard: a listen ([Sound backlog](Sound/Backlog.md) §1) |
