# Sound Synthesis - Design

The architecture of the sound synthesis engine in the repository's Unity
project, `Unity/` (Unity 6000.7.0f1): what is built, the research it rests
on, and the reasons for its decisions. It describes the code after
phase 9 (finished 2026-12-26). What that phase built is in
[§2.21](#221-sound-graphs-phase-9), and in a package of its own.

For the purpose and direction of the section, see the
[Overview](Overview.md); for the scenes, [Demos](Demos.md); for what is
planned, the [Backlog](Backlog.md). What
[phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md) (modules, effects and a
semi-modular instrument, 2026-12-25) built is marked "phase 8". What
phase 5 (a wavetable instrument and environments, 2026-12-18) built is
marked "phase 5" with its milestone; its
[plan and log](Done/Phase5-WavetableInstrumentAndEnvironments.md) has
its summary at the top of §9, and the owner's decisions for it are in
[§13.8](#138-taken-by-the-owner-on-2026-12-17-for-phase-5). What
phase 4 built is marked "phase 4" with its milestone.
The plans and logs of phases 1 to 9 are in [Done](Done/).

Sections 4 to 9 began as research written on 2026-12-11, before any code
existed. They are kept because the decisions rest on them, and each now
says what was built and what was not. Facts in them are marked by how
they were established:

- **[doc]** read in the Unity 6000.6 manual or scripting reference;
- **[api]** read by reflection from a running Editor (6000.6.9f1, or
  6000.7.0f1 where the text says so);
- **[web]** found in a public source listed in [§14](#14-sources);
- **[memory]** recalled, not re-checked; verify before relying on it;
- "(phase 1, M4)" and the like: measured in that milestone, whose log is
  in [Done](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) §10.

Diagrams use [Mermaid](https://mermaid.js.org/).

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [What is built](#2-what-is-built)
3. [Findings](#3-findings)
4. [Unity audio pipeline assessment](#4-unity-audio-pipeline-assessment)
5. [Alternatives](#5-alternatives)
6. [Open source references](#6-open-source-references)
7. [Architecture](#7-architecture)
8. [Primitive catalogue](#8-primitive-catalogue)
9. [Control beyond MIDI](#9-control-beyond-midi)
10. [Measurements](#10-measurements)
11. [Known limitations](#11-known-limitations)
12. [Risks](#12-risks)
13. [Decisions](#13-decisions)
14. [Sources](#14-sources)

## 1. Purpose and principles

The engine produces sound inside Unity in real time, from first
principles, with every parameter open to continuous control. It is
written in Burst-compatible C# and hosted by Unity's scriptable audio
pipeline.

Principles, each with the place that enforces or explains it:

1. **The DSP does not know its host.** Primitives, voices and the synth
   are unmanaged structs with no reference to `UnityEngine.Audio`. The
   Unity generator is one thin adapter, so a change in Unity's young
   audio API touches one file. `HostIndependenceTests` reads the
   assembly definitions and fails if the Dsp or Engine assembly
   references the audio module ([§7.1](#71-layers)).
2. **Nothing on the audio thread allocates, locks, logs or throws.**
   Checked with the Profiler per thread: 0 `GC.Alloc` on the audio thread
   over 17 542 frames ([§10](#10-measurements)).
3. **Every timed change is an event with a time in sample frames.** The
   engine splits its blocks at event times, so a sequence rendered live
   equals its offline render bit for bit
   ([§7.4](#74-events-and-timing)).
4. **Parameters are targets, not values.** The main thread writes a
   target; the audio thread ramps towards it, so control at the frame
   rate is heard as continuous ([§7.3](#73-parameters-and-modulation)).
5. **A note is identified by the caller, not by its pitch.** Two voices
   on the same key are separate, which MIDI cannot express
   ([§9](#9-control-beyond-midi)).
6. **The UI controls do not know the engine.** `Sonosthesia.Sound.UI`
   references neither the engine nor the Unity host
   (`AssemblyBoundaryTests`); one binding class connects a panel to a
   synth ([§2.7](#27-the-panel)).
7. **Write only what a milestone uses.** No assembly, type or parameter
   exists for a later phase (owner, 2026-12-11).
8. **A permissive core.** The core is MIT and written from papers and
   permissive sources; GPL code may live only in extension assemblies
   that the core never references ([§6.1](#61-licence-position)).
9. **Protect the listener.** The engine ends with a peak limiter at
   -1 dBFS, which the generator always turns on (phase 3, M10); every
   host also clamps its output, replaces non-finite samples with silence
   and resets the engine; and the default master gain is -12 dB
   ([§12](#12-risks)).

## 2. What is built

Four instruments on one engine and one host base. A subtractive
synthesizer of eight voices (phases 1 to 3), with four ways to play it
and a panel to shape it; a scraped modal resonator with no notes
(phase 4, [§2.13](#213-the-scraped-resonator)); a wavetable
instrument of eight voices in the manner of a modern wavetable
synthesizer (phase 5, [§2.14](#214-the-wavetable-instrument-phase-5)),
whose panel is generated from its parameter metadata; and a semi-modular
instrument (phase 8, [§2.20](#220-the-semi-modular-instrument-phase-8)).
Every input plays any of the three that have notes. Around them: per-voice control and the state
published back to the scene (phase 4), and an environment kit of
positioned emitters, moods and an energy control on which three
environments are played by physics (phase 5,
[§2.15](#215-the-environment-kit-phase-5) and
[§2.16](#216-the-environments-phase-5)). Code paths are under `Unity/`,
the repository's Unity project ([§4.8](#48-the-unity-project)).

### 2.1 Packages and assemblies

```mermaid
flowchart TB
    subgraph sound[com.sonosthesia.sound]
        DSP[Sonosthesia.Sound.Dsp]
        ENG[Sonosthesia.Sound.Engine]
        UNI[Sonosthesia.Sound.Unity]
        EDT[Sonosthesia.Sound.Editor]
    end
    subgraph midi[com.sonosthesia.sound.midi]
        MID[Sonosthesia.Sound.Midi]
    end
    subgraph ui[com.sonosthesia.sound.ui]
        UI[Sonosthesia.Sound.UI]
        UIS[Sonosthesia.Sound.UI.Synth]
        UIE[Sonosthesia.Sound.UI.Editor]
    end
    PRB[Sonosthesia.Sound.Probe<br/>Assets/Probe]
    DEM[Sonosthesia.Sound.Demos<br/>Assets/Scenes/Sound/Demos]
    MCO[Sonosthesia.Midi, .Unity, .RtMidi<br/>the MIDI section]
    AUD[UnityEngine.Audio]

    ENG --> DSP
    UNI --> ENG
    UNI --> AUD
    EDT --> UNI
    EDT --> ENG
    MID --> UNI
    MID --> MCO
    UIS --> UI
    UIS --> UNI
    UIE --> UIS
    PRB --> DSP
    PRB --> AUD
    DEM --> UNI
    DEM --> UIS
```

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.Sound.Dsp` | `Packages/com.sonosthesia.sound/Runtime/Dsp` | Unmanaged primitives: `Phasor`, `SineOscillator`, `PolyBlepOscillator`, `StateVariableFilter`, `LadderFilter`, `OnePoleLowPass`, `WhiteNoise`, `AdsrEnvelope`, `Lfo`, `LinearSmoother`; for the effects `DelayLine`, `StereoChorus`, `StereoDelay`, `FdnReverb`; `PeakLimiter` (phase 3, M10); the four-lane forms `PolyBlepOscillator4`, `LadderFilter4`, `StateVariableFilter4` (phase 3, M14); `BandEnergyMeter` (phase 4, M7: eight band-pass SVFs, 62.5 Hz to 8 kHz an octave apart, Q 1.41 scaled to unity gain at the centre, a mean square per band between two `Take` calls; a band centred above 0.45 of the sample rate is not computed); `ModalBank` and `ScrapeExciter` (phase 4, M11: the resonator's modes and a contact's excitation, [§8.7](#87-exotic-processors-to-be-planned)); since M12 the bank's weights can ramp across a control block. Since phase 5: `WavetableDescriptor` (M2: where a table's levels are in native memory), `WavetableOscillator` and `WarpMode` (M3), `WavetableKernel` (M3: the 12-tap sinc that reads a table's low levels; [§2.14](#214-the-wavetable-instrument-phase-5)). References nothing |
| `Sonosthesia.Sound.Engine` | `.../Runtime/Engine` | `SynthEvent`, `EventQueue`, the parameter table (`SubtractiveParam`, `ParamSpec`, `ParamInfo`, the modulation enums `ModSource`, `ModDestination`, `NoteExpression`), `ModulationText` (managed labels and amount text for a UI), `SubtractiveVoice`, `SubtractiveSynth`, `OfflineRenderer`, one host loop for every engine through `IRenderedEngine`; what the instruments share ([§2.2](#22-main-types), *What the instruments share*): `EngineMemory`, `EngineMath`, `ParameterBlock`, `EffectRack`, `NoteSlot`, `ParamTable`; the scraped resonator (phase 4, M12, [§2.13](#213-the-scraped-resonator): `ScrapedResonator`, `ScrapedResonatorBurst`, `ResonatorParam`, `ContactParam`, `ResonatorParameters`, `ResonatorEvents`, `ContactState`); since phase 5 the wavetables' builder (M2: `WavetableBuilder`, `WavetableData`, `WavetableGenerators` and `WavetableRecipe`, managed, beside `ModulationText`) and `WavetablePrimitivesBurst` (M3) |
| `Sonosthesia.Sound.Unity` | `.../Runtime/Unity` | The host. Since phase 4 (M13) an instrument's generator derives from `SynthGeneratorBase` (the audio source, the direct path's link and clock, the schedule and stream frames, captures, the report and the monitor's reads) and keeps its control and real-time structs on the shared halves of `SynthHostCore.cs` (`SynthControlCore`, `SynthRealtimeCore`: allocation, arrival and stamps, the ring drain, the safety stage, the monitor's common part); since phase 5 (M10) the note instruments derive from `NoteSynthGeneratorBase` (notes, expressions, per-voice parameters, held notes across a reset, the performance controls); the three generators are `SubtractiveSynthGenerator`, `WavetableSynthGenerator` (with `WavetableBank`, phase 5, M10, [§2.14](#214-the-wavetable-instrument-phase-5)) and `ResonatorGenerator` (with `ResonatorState`, [§2.13](#213-the-scraped-resonator)); `SynthReport`, `SynthMonitor`, `NoteSynthState` (phase 4, M5), `SynthCapture`; `SynthPatch`; `SynthPresetLibrary` and the `SynthPresets` component; `ComputerKeyboardInput`, `SequenceSynthInput`; the direct path: `SynthDirectLink` (clock, rings, voice-id counter), `SynthThreadInput`, `SynthArrival` (phase 3, M7); for measuring, `FrameRecorder` and `SynthMeasurement` (phase 3); since phase 5 (M2) the tables' assets and their store: `WavetableAsset`, `WavetableSet`, `WavetableStore` |
| `Sonosthesia.Sound.Measure` | `.../Runtime/Measure` | `SynthMeasurement`: a five-minute measurement of the subtractive synth wherever it runs (§10.8), started by a player's `-soundMeasure` or the phone layout's Status tab |
| `Sonosthesia.Sound.Editor` | `Packages/com.sonosthesia.sound/Editor` | Phase 5 (M2): `WavetableImporter`, the scripted importer of `.wavetable` recipes, and `WavReader` (16, 24 and 32-bit PCM and 32-bit float WAV, mono or the first channel). Editor only |
| `Sonosthesia.Sound.Midi` | `Packages/com.sonosthesia.sound.midi/Runtime` | `MidiSynthMapper`, `MidiSynthInput`. The messages, their parsing and the ports are the MIDI section's (`com.sonosthesia.midi`, `com.sonosthesia.midi.rtmidi`) since 2026-12-23. In its own package so that the core depends on nothing outside Unity |
| `Sonosthesia.Sound.UI` | `Packages/com.sonosthesia.sound.ui/Runtime/Controls` | UI Toolkit controls, each an element and a model: `Knob`, `PianoKeyboard`, `Wheel`, `EnvelopeGraph`, `Meter`, `TouchPad` (phase 4, M9, [§2.7](#27-the-panel)), `WavetableView`, `BreakpointEditor`, `StepEditor` (phase 5, M12); `Scope`, `VoiceLamps`; the theme. References nothing |
| `Sonosthesia.Sound.UI.Synth` | `.../Runtime/Synth` | `ParamControlBinder` (phase 4, M13: binds knobs, choices, toggles, drop-downs and sliders to parameters by index, for both panels), `SubtractiveSynthBinding`, `SubtractiveSynthPanel`, the resonator's `ResonatorBinding`, `ResonatorPanel` and `ResonatorPanel.uxml` (M13), `PianoKeyboardInput`, `SynthPresetBar`, the panel's UXML and USS; the phone layout: `SynthCompactLayout`, `SynthLayoutChooser`, the compact UXML and USS; `SynthBand.uxml` and `.uss`, the band of the phase 4 demo scenes (M8: the scene's name from the panel's `title`, the preset walker, the voice lamps, the meter; pointers pass through below it); the touch surface (M10): `NoteTouchSurface` (since 2026-12-23 the base of the two note instruments' surfaces), `SubtractiveTouchSurface`, `SynthTouchMapping`, `SubtractiveTouchSurface.uxml`, its compact form and `.uss` ([§2.8](#28-inputs)); on the resonator (M14): `ResonatorTouchSurface`, `ResonatorTouchMapping` and `TouchInstrumentSwitch`, the documents gaining the switch, the resonator's band group and its parameter overlay; the scene menu (M16): `SceneMenu`, `SceneMenuEntry` and `SceneMenu.uss`, the Scenes button and the list of scenes ([§2.12](#212-the-android-build)) |
| `Sonosthesia.Sound.UI.Editor` | `.../Editor` | `SubtractiveSynthGeneratorEditor`: the same panel as an Inspector |
| `Sonosthesia.Sound.Probe` | `Assets/Probe` | Phase 1 measurement code: `ProbeGenerator` and the comparison kernels. Not part of the engine |
| `Sonosthesia.Sound.Demos` | `Assets/Scenes/Sound/Demos` | The scripts only the demo scenes use (phase 4, D14): `VoiceSwarmTrajectory` (M4), `SwarmMapping` and `VoiceSwarm` (M8), `ScrapeTable`, `ScrapeMarble` and `ScrapeTableMapping` (M15), with the scrape table's band (`ScrapeTableBand.uxml`, `.uss`). Since phase 5 (M16) the environment kit ([§2.15](#215-the-environment-kit-phase-5)): `SoundEmitter`, `ListenerRig`, `EnvironmentMood`, `EnvironmentDirector`, `EnvironmentBand` (with `IEnvironmentTouch`), `ResonatorStrikeBound`, the band's documents and the phone bands of `VoiceSwarm` and `ScrapeTable`; the environments ([§2.16](#216-the-environments-phase-5)): `Drift`, `DriftLantern`, `ChimeRod`, `DriftMapping` and `StepStrikes` (M17: strikes timed from their physics step, shared by the three), `Orbits`, `OrbitBody`, `OrbitImpact` and `OrbitsMapping` (M18), `Storm`, `StormElectrode`, `StormArc`, `StormPlate`, `StormBall` and `StormMapping` (M19); and `SceneSoundMeasurement` (M20: a scene's generators measured together in the player, [§2.12](#212-the-android-build)). Since phase 6 (M8) `ShapePlay` and `ShapePlayMapping`, with the scene's panel (`ShapePlay.uxml`, `.uss`; [§2.17](#217-per-note-shape-and-direct-control-phase-6)). References the core, Unity.Mathematics and, since phase 4's M15, `Sonosthesia.Sound.UI.Synth` (the scrape table binds its band's `stage` and buttons, a `ResonatorPanel`'s document); since M16 also `Sonosthesia.Sound.UI` (the band's slider, lamps and meter) and the Input System (the rig's keys); the swarm's band is a `SubtractiveSynthPanel` the builder adds. Not part of any package; its tests are `Sonosthesia.Sound.Demos.Tests` (`Demos/Tests`), whose `SceneTests` play the phase 4 scenes, since the package's `SceneTests` cannot reference an assembly of `Assets/` |

Tests are Editor-only assemblies: `Sonosthesia.Sound.Tests` (primitives
and engine), `.PlayTests` (live audio; they enter Play Mode themselves),
`.Midi.Tests`, `.UI.Tests`, `.Probe.Tests`. On 2026-12-14 (phase 3,
M6): core 297, MIDI 19, Probe 15, PlayTests 36, UI 68: 435. At M7
(2026-12-16) PlayTests has 42 (the three live-equals-offline tests run
on both paths, plus `DirectPathTests`), and two explicit long runs
(now category `SoundLong`), all passed in a windowed Editor on an unlocked machine. At M8
(2026-12-16) MIDI has 21 and PlayTests 47 (`MidiThreadTests`, five);
all M8 tests passed, while the machine was locked the eight live tests
that count late events failed as at M6 (see the phase 3 log). At M10
core has 304 (`LimiterTests`, seven) and PlayTests 48 (a live test
with the limiter working); core, UI, MIDI, Probe and the golden renders
all passed. At M11 core has 306 (the spare slot's occupancy and cost) and
`GoldenRenderTests` two explicit helpers for rule 4 of the phase 3 plan
(`SaveRenders`, `CompareWithSavedRenders`). At M12 PlayTests has 49
(`NotesAcrossResetTests`, which also references the Input System to
add a keyboard device); it passed, as did the M8 tests and MIDI. At M13
core has 307 (`FourPointBlepMeetsTheAliasingTarget`), all passed, and
the golden renders were recorded again. At M14 core has 326 (`SimdTests`,
19), all passed; golden 3 and UI 68 passed. At M16 core has 355
(`SmoothModulationTests`, 29); core, golden 3, UI 68, MIDI 21 and
Probe 15 all passed (the live tests were not run). At M5 all
of them but the two M6 tests passed in a headless Editor. At M6, in a
windowed, unfocused Editor with the machine locked, 431 passed. Three
live tests that compare with an offline render reported late events
(8, 20, 42), and `MonitorShowsALiveNote` missed a note-off within
0.1 s: what the stalls of
[§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6) do.
Phase 4 added `Sonosthesia.Sound.Demos.Tests` (`Assets/Scenes/Sound/Demos/Tests`,
which references `Sonosthesia.Sound.Demos`, an assembly of `Assets/`
that a package test cannot see). At its close (2026-12-16, headless
Editor, machine unlocked) core 491, PlayTests 81, UI 83, MIDI 21, Probe
15 and Demos 17 all passed: 708, with every live test, the first whole
run of the live tests since phase 3's M7. `SceneTests` opens each demo scene in Play Mode (and `SynthPlay` a
second time with its layout forced to Compact). Since 2026-12-23 it is,
with the touch surfaces' tests and `NotesAcrossResetTests`, in
`Sonosthesia.Sound.SceneTests` (`Assets/Tests/Sound/EditMode`), which may
reference the UI, the MIDI input and `Sonosthesia.Sound.Probe`, and the
MIDI input's live tests are in `Sonosthesia.Sound.Midi.PlayTests`:
`.PlayTests` references the core package alone. The counts above are from
before the move.
`Sonosthesia.Sound.UI.Synth` references `Unity.InputSystem`, for
Android's Back key (phase 3, M5).

The demo scenes are made by `Assets/Editor/SoundSceneBuilders.cs`
(Assembly-CSharp-Editor, which sees `Sonosthesia.Sound.Demos` because that assembly is auto-referenced), one menu item per scene under **Sonosthesia >
Sound > Scenes** (phase 3, M2; [Demos](Demos.md) §2).

`Native/kernels.cpp` and `Native/build.bat` build the C++ kernels that
phase 1 compared with Burst ([§10.1](#101-burst-against-c)). The engine
does not use them.

### 2.2 Main types

```mermaid
classDiagram
    class SynthGeneratorBase {
        <<abstract MonoBehaviour, IAudioGenerator>>
        int latencyFrames
        SynthInputPath inputPath
        +StreamFrame long
        +FrameAfter(seconds) long
        +ApplyPatch(patch) bool
        +CapturePatch(name) SynthPatch
        +LatestReport SynthReport
        +ReadScope(), ReadPeaks()
        +ReadVoiceEvents(), RequestBands(), ReadBands()
        event StoredParameterChanged
    }
    class NoteSynthGeneratorBase {
        <<abstract, phase 5 M10>>
        +NoteOn(At), NoteOff(At), AllNotesOff
        +SetNoteExpression(At)
        +SetVoiceParameter(At), StreamVoiceParameter (destination index)
        +SetPerformance(control, value), GetPerformance
        +VoiceDestination(ModDestination) int
        +ReadVoices(), HeldNoteCount, RestartedNotes
        held notes across a reset, SynthStreams
        event NoteStarted, NoteEnded, AllNotesEnded, PerformanceChanged
    }
    class WavetableSynthGenerator {
        <<MonoBehaviour, phase 5 M10>>
        WavetableSet tables
        SynthPatch initialPatch
        +SetParameter(At), StreamParameter
        +SetVoiceParameter(id, WavetableDestination, value)
        current bank, retired banks
    }
    class ResonatorGenerator {
        <<MonoBehaviour>>
        SynthPatch initialPatch
        +ContactOn(position, pressure) int
        +StreamContact(id, param, value)
        +ContactOff(id)
        +Strike(At)(position, strength)
        +SetParameter(param, value)
        +ReadContacts(), ReadModes()
    }
    class ResonatorState {
        <<MonoBehaviour, order -100>>
        +Contacts, ModeLevels, ModeFrequencies
        event ContactStarted, ContactReleased, ContactTaken, ContactEnded, Struck
    }
    class SynthControlCore {
        <<struct>>
        scratch, monitor, capture, link
    }
    class SynthRealtimeCore {
        <<struct>>
        arrival, ring drain, safety stage, monitor writes
    }
    class SubtractiveSynthGenerator {
        <<MonoBehaviour>>
        SynthPatch initialPatch
        +NoteOn(pitch, velocity) int
        +NoteOff(voiceId)
        +SetNoteExpression(voiceId, X or Y, value)
        +SetParameter(param, value)
        +StreamFrame long
        +FrameAfter(seconds) long
        +NoteOnAt(pitch, velocity, frame) int
        +SetVoiceParameter(At)(voiceId, destination, value)
        +StreamVoiceParameter(voiceId, destination, value)
        +StreamParameter(param, value)
        +SetParameterAt(param, value, frame, ramp)
        +ReadVoices()
        event NoteStarted, NoteEnded, ParameterChanged
    }
    class NoteSynthState {
        <<MonoBehaviour, order -100>>
        +Voices IReadOnlyList~VoiceState~
        +TryGetVoice(voiceId) VoiceState
        +SecondsSince(engineFrame) double
        +BlockFrame, EngineFrame
        +EventsLost long
        event VoiceStarted, VoiceReleased, VoiceEnded, VoiceStolen
        bool bands
        +Bands, BandDb(band)
    }
    class SubtractiveSynthControl {
        <<struct, IControl>>
        +Configure()
        +OnMessage()
        +Update()
        +Dispose()
    }
    class SubtractiveSynthRealtime {
        <<struct, IRealtime, Burst>>
        +Update(pipe)
        +Process(buffer)
    }
    class SubtractiveSynth {
        <<unmanaged, native memory>>
        long Frame
        +Enqueue(SynthEvent)
        +Render(left, right, frames)
    }
    class Effects {
        StereoChorus
        StereoDelay
        FdnReverb
        3 on/off gates, 20 ms
    }
    class EventQueue {
        1024 slots, sorted by time
        +Push(event) bool
        +TryPopDue(frame)
    }
    class SubtractiveVoice {
        one note
        1 to 4 UnisonPart: 2 PolyBlepOscillator,
        WhiteNoise, StateVariableFilter or LadderFilter, pan gains
        2 AdsrEnvelope
        Lfo (LFO 2, per note)
        2 expression smoothers (X, Y)
        reads the 8 modulation slots
    }
    class SynthStreams {
        <<main thread>>
        per note: 10 latest offsets, last send of each stream
        per parameter: last send of its stream
        +VoiceStream() ramp
        +GlobalStream() ramp
        +Sweep()
    }
    class SynthMonitor {
        <<native, read without a lock>>
        scope ring 4096
        block peaks 64
        9 VoiceState (SlotCount), versioned
        voice event ring 256
        8 band energies, versioned
    }
    class OfflineRenderer {
        +Render(events, frames) float[]
        +RenderWavetable(events, frames, bank)
    }
    class WavetableSynth {
        <<unmanaged, native memory, phase 5>>
        371 WavetableParam
        bank: 16 WavetableDescriptor
        +SetBank(descriptors)
        +Enqueue(SynthEvent)
        +Render(left, right, frames)
    }
    class WavetableVoice {
        one note
        1 to 4 WavetablePart: 3 WavetableOscillator,
        NoiseColour, 2 filters (SVF, ladder, drive, comb), pan gains
        BreakpointEnvelope (envelope 4), glide
    }

    SynthGeneratorBase <|-- NoteSynthGeneratorBase
    NoteSynthGeneratorBase <|-- SubtractiveSynthGenerator
    NoteSynthGeneratorBase <|-- WavetableSynthGenerator
    WavetableSynthGenerator ..> WavetableSynth : hosts, as the synth
    SynthGeneratorBase <|-- ResonatorGenerator
    SubtractiveSynthControl *-- SynthControlCore
    SubtractiveSynthRealtime *-- SynthRealtimeCore
    ResonatorGenerator ..> ScrapedResonator : hosts, as the synth
    ResonatorState --> ResonatorGenerator : reads once a frame
    SubtractiveSynthGenerator ..> SubtractiveSynthControl : creates
    SubtractiveSynthGenerator ..> SubtractiveSynthRealtime : creates
    SubtractiveSynthControl --> SubtractiveSynth : owns (allocates, frees)
    SubtractiveSynthControl --> SynthMonitor : owns
    SubtractiveSynthRealtime --> SubtractiveSynth : renders through a pointer
    SubtractiveSynthRealtime --> SynthMonitor : writes
    SubtractiveSynthGenerator --> SynthMonitor : reads
    NoteSynthState --> NoteSynthGeneratorBase : reads once a frame
    SubtractiveSynth *-- VoiceEventSink : 512 VoiceEvent
    NoteSynthGeneratorBase *-- SynthStreams
    SubtractiveSynth *-- "9 (SlotCount)" SubtractiveVoice
    SubtractiveSynth *-- EventQueue
    SubtractiveSynth *-- "72" LinearSmoother
    SubtractiveSynth *-- Lfo
    SubtractiveSynth *-- Effects
    OfflineRenderer ..> SubtractiveSynth : drives the same code
    WavetableSynth *-- "9 (SlotCount)" WavetableVoice
    WavetableSynth *-- EventQueue
    WavetableSynth *-- VoiceEventSink
    OfflineRenderer ..> WavetableSynth : drives the same code
```

- `SubtractiveSynthGenerator` is the only type a scene or a script
  talks to for the synth (`WavetableSynthGenerator` for the wavetable
  instrument, `ResonatorGenerator` for the resonator). It
  requires an `AudioSource`, assigns itself as the source's
  generator and starts it.
- **The shared host (phase 4, M13).** Everything that is not about
  one instrument was extracted from `SubtractiveSynthGenerator`,
  unchanged in behaviour, before the resonator's generator was written:
  `SynthGeneratorBase` holds the `AudioSource`, the timing and capture
  fields, the direct path's link and clock, the schedule and stream
  frames, the report, the query, the monitor's reads and the patch
  interface the presets use (`PatchInstrument`, `CurrentPatch`,
  `ApplyPatch`, `CapturePatch`, `CreateDefaultPatch`,
  `UserPatchFolderName`, `StoredParameterChanged`). The control and
  real-time structs stay one per instrument, because Unity's
  `IControl<T>` and `IRealtime` are generic over the struct, but each
  holds a `SynthControlCore` or a `SynthRealtimeCore`
  (`SynthHostCore.cs`): the scratch buffers, the monitor and capture,
  the arrival counts and stamps, the drain of the direct path's rings,
  the safety stage (clamp, non-finite check and reset count) and the
  monitor's common writes. An instrument's real-time struct is then the
  engine's calls and its own monitor section. After the extraction, and
  before anything else was added, every sound test passed with no test
  changed, but for two live tests that failed with the machine locked:
  `DirectPathTests.ClockIsMonotonic`, which passed when run again
  alone, and `NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset`,
  which in the headless Editor fails on its computer-keyboard note only
  (an Input System device; the code it runs did not change) and passes
  in a windowed one. `SynthMonitor` has a part every instrument writes
  (scope, peaks, events, bands, the block's end) and one section per
  instrument (the synth's slots; the resonator's contacts and modes).
- **The note base (phase 5, M10).** Before the wavetable instrument's
  host was written, everything about notes that is not about one
  instrument's parameters moved from `SubtractiveSynthGenerator` into
  `NoteSynthGeneratorBase`, between it and `SynthGeneratorBase`: notes
  and their identifiers, expressions, per-voice parameters and their
  streams by destination index (`SynthStreams` takes the destination
  and parameter counts), the held notes and their resend after a reset,
  `ReadVoices` and the note events. An instrument says how many
  destinations and parameters it has, maps the subtractive synth's
  `ModDestination` to its own (`VoiceDestination`, 0 when it has none),
  and maps four **performance controls** (`PerformanceControl`: bend,
  mod wheel, gain, brightness) to its parameters (`MapPerformance`):
  the inputs speak only that vocabulary. The subtractive generator
  keeps its typed API as overloads. After the extraction, with no test
  changed, every sound test passed but two that have failed before
  without it (a cost test on a locked machine, and the thread ring's
  churn test; both corrected in phase 7).
- **The wavetable instrument's host (phase 5, M10).**
  `WavetableSynthGenerator`, `WavetableSynthControl` and
  `WavetableSynthRealtime` follow the subtractive synth's on the shared
  cores; the monitor's slot section is the same shape. Its tables are a
  `WavetableSet`: `Osc1Table` to `Osc3Table` are indices into it, and
  slot i of an instance's **bank** (`WavetableBank`, sixteen
  descriptors in native memory, reference counted) holds table i. A
  table is acquired from `WavetableStore` and written into the bank on
  the main thread when it is first chosen, before the event that
  chooses it is sent; the engine reads the bank through a pointer, and
  a slot is never rewritten while the bank lives, so nothing it reads
  changes under it. A new instance (an audio reset) gets a new bank;
  the old one is retired, and its tables are released once its
  instance has let go (the bank's count falls to the generator's own).
  A bank still held when the component goes is handed to the store,
  which releases it the same way (`WavetableStore.ReleaseWhenFree`,
  settled on every use of the store, every frame of a wavetable
  generator and every Editor update). The limiter is always on; for
  the safety stage's test its gain can be poisoned
  (`PoisonNextInstance`).
- Unity calls `CreateInstance`; the generator fills a control struct
  with the seed and the 72 initial values of `initialPatch` and
  allocates the processor.
- `SubtractiveSynthControl.Configure` allocates the synth, two
  1024-frame scratch buffers and the monitor in native memory, hands
  their pointers to the real-time struct and declares stereo output.
  `Dispose` frees them. A mono output gets the mid signal, (L + R) / 2;
  channels past the second get silence.
- `SubtractiveSynth` and everything under it is the engine. It has no
  Unity audio type, and `OfflineRenderer` runs the same code in a test
  with no audio device.

**What the instruments share** (2026-12-23, [code health check](../General/CodeHealth.md)
S1, S2, S4, S7). Each engine and each generator had its own copy of the
same parts; they are now one of each, and the golden renders and the cost
per voice did not move.

| Type | Holds | Used by |
| --- | --- | --- |
| `EngineMemory` | The allocation of an engine's native arrays | The three engines |
| `EngineMath` | `DbToGain`, `MidiToHz`, `PanGains`, `UnisonFactor`, `RampUpdates` | Engines and voices. The resonator tunes its modes by a formula of its own (`/ 12f`): the same pitch, other last bits |
| `ParameterBlock` | The smoothed values of an instrument's parameters and their targets | The three engines |
| `EffectRack`, `EffectGate` | Chorus, delay, reverb: their memory, the order they run in, the time each keeps running after it is switched off | The two synths |
| `NoteSlot`, `AbsoluteValues` | What a voice knows of its note whatever makes its sound: identifier, pitch, velocity, expressions, offsets, absolute values | `SubtractiveVoice`, `WavetableVoice` |
| `ParamTable` | An instrument's parameters by index and by identifier, made once from its specs; the parameters' `Info` and a patch's identifiers read it, so neither allocates | `SynthPatch`, the generators, a sequence's steps |
| `ParameterTargets` | The targets a generator's main thread knows, and which are written back to the patch | The three generators |
| `SynthStateBase` | The published state read once a frame, the bands, the time since an engine frame | `NoteSynthState`, `ResonatorState` |
| `NoteTouchSurface` | A touch as a voice: start, stream, lift, marks | `SubtractiveTouchSurface`, `WavetableTouchSurface` |

A new instrument starts from these. What stays its own is its voice, its
parameters and what it does with them.

### 2.3 From a key press to sound

```mermaid
sequenceDiagram
    participant In as Input (main thread)
    participant Gen as SubtractiveSynthGenerator
    participant Ctl as Control half
    participant Rt as Real-time half (audio thread)
    participant Syn as SubtractiveSynth

    In->>Gen: NoteOn(pitch, velocity, arrival)
    Note over Gen: voice id = next value of the counter every thread shares
    Gen-->>In: voice id, at once
    alt pipe (inputPath = Pipe)
        Note over Gen: time = estimated engine frame + latencyFrames (1056)
        Gen->>Ctl: ControlContext.SendMessage(SynthEvent)
        Ctl->>Rt: pipe.SendData (arrives at the next mix cycle)
        Rt->>Syn: Update: Enqueue(event), counted late if its time has passed
    else direct (inputPath = Direct)
        Note over Gen: time = shared clock's frame at arrival + directLatencyFrames
        Gen->>Rt: write to the main-thread ring (no message)
    end
    loop each block
        Rt->>Rt: Process: publish (engine frame, timestamp) to the clock;<br/>drain both rings into the queue, counted late if past
        Rt->>Syn: Render(left, right, n)
        Note over Syn: pop due events, run control every 32 frames,<br/>render up to the next event or control boundary,<br/>then the effects, the master gain and the limiter
        Rt->>Rt: per channel: guard non-finite, clamp to ±1, copy to ChannelBuffer
        Rt-->>Ctl: pipe.SendData(SynthReport)
    end
```

The delay of 1056 frames (22 ms) is the price of exact timing. A message
takes 10 to 28 ms to reach the audio thread whatever the block size
([§4.5](#45-gaps), gap 10), so an event stamped "now" would land at an
unpredictable frame. Stamped 22 ms ahead, every event lands on its
frame.

The generator estimates the engine's frame on the main thread from the
latest `SynthReport` (the engine frame and the DSP time of a block) plus
the DSP time that has passed since.

**Streams** (phase 4, M4). A script that moves a value every frame
calls a stream method once per frame for each value:

```mermaid
sequenceDiagram
    participant S as Script, frame k
    participant G as SubtractiveSynthGenerator
    participant E as Engine
    S->>G: StreamVoiceParameter(id, Cutoff, v[k])
    Note over G: T[k] = StreamFrame (one per frame, never back)<br/>ramp = T[k] - T[k-1], 32 to 2400 frames
    G->>E: VoiceParameter(time T[k], target v[k], ramp)
    Note over E: at T[k] the offset has reached v[k-1];<br/>it reaches v[k] at T[k] + ramp, about T[k+1]
```

- **One schedule frame per rendered frame.** `StreamFrame` is worked out
  at its first use in a frame (the shared clock plus
  `directLatencyFrames` on the direct path, the estimate plus
  `latencyFrames` on the pipe) and reused for the rest of the frame, so
  every stream of a frame shares one time, the ramps of successive
  frames join end to end, and a frame costs one query for the sample
  rate however many streams it sends. It never goes back within an
  instance and starts again with a new one. **On the direct path it moves
  on after a pause** (phase 7): each use reads the clock, and once a
  quarter of the lead (2 ms) has passed since the time was worked out, it
  is worked out again. Blocks leave as little as 2.7 ms of the 8, so until
  then an event sent after a pause in its frame could be late: 31 of 60
  notes sent 5 ms into a frame were, and none since
  (`HostFaultTests.ANoteSentAfterAPauseInItsFrameIsNotLate`).
- **No garbage.** A stream call allocates nothing once its note is
  known; `StreamParameter` writes the patch through the parameter's
  name in its table (`ParamTable`), made once.
- **The ramp of a stream** is the time since that stream's last send
  (a stream is a note and a destination, or a global parameter), at
  least one control block and at most 50 ms. The first send ramps over
  0 when the note's `NoteOnAt` carried the same frame (a script that
  starts a voice already quiet or to one side: `NoteOnAt(pitch,
  velocity, StreamFrame)`, then its first offsets), otherwise over
  10 ms; after a pause the next send ramps over 50 ms. A stream is
  therefore heard one frame late, on top of the margin, by design: no
  extrapolation.
- **The memory** is `SynthStreams`, on the main thread: per note, its
  ten latest offsets and each stream's last send; per global parameter,
  its last send. A note is forgotten when its release has ended (the
  patch's release plus 0.1 s has passed since its note-off and, since
  phase 7, no voice slot the engine published still carries its
  identifier: a stage factor, a route or an absolute value may make a
  release longer than the patch's), at once on `AllNotesOff`, or after
  5 s idle if it is not held. After an audio
  configuration reset, the held notes are sent again (phase 3, M12) and
  their offsets with them, at the note-on's frame, ramp 0.
- **A global stream is the parameter** (`StreamParameter`): it clamps,
  writes `initialPatch` for a stored parameter and raises
  `ParameterChanged`, as `SetParameter` does, and sends a
  `RampParameter` event with the stream's ramp. `SetParameterAt(param,
  value, frame, ramp)` does the same with a ramp of the caller's.
- **Time offsets.** `FrameAfter(seconds)` is `StreamFrame` plus the
  offset rounded to a frame; an offset earlier than half the lead (4 ms
  on the direct path) is held there, since the event could otherwise
  arrive late. A source that knows when within the frame something
  happened passes it to an `...At` method: `NoteOnAt`, `NoteOffAt`,
  `SetVoiceParameterAt`, `SetParameterAt`.
- **`SetVoiceParameter`** moves one offset over 10 ms at the present
  timing, like `SetParameter`. Per-voice calls raise no C# event (64 a
  frame would only make garbage); a scene sees voices through the
  monitor ([§2.4](#24-from-the-audio-thread-back)).

**The direct path** (phase 3, M7; the default, `inputPath = Direct`,
since M9; the pipe stays as the other value). It skips the control half
and the pipe:

- **A shared clock.** At the start of every block, the audio thread
  publishes the block's engine frame and its Profiler timestamp, under a
  sequence lock that never makes it wait. The mapping from a timestamp to
  a frame is the upper envelope of (frame − timestamp × rate) over the
  blocks: a block above it raises it at once, and it falls by at most
  1000 ppm, to follow an audio clock slower than the CPU's. Blocks come
  in bursts ([§4.5](#45-gaps), gap 10), and the envelope sits on the
  latest block of each burst, so a frame mapped from "now" has not been
  rendered yet. Each producer keeps the frames it hands out from going
  back. **An engine can stand still**: while its source or the listener
  is paused, no block of it runs. So the clock goes at most four blocks,
  and never less than 50 ms, past the last block; and a block that finds
  the envelope further ahead than that starts it again from itself. What
  is played during a pause is heard when it ends. Until phase 8 (M7)
  neither was so, and after a pause of half a second every note sounded
  half a second late, until the slow fall had made it up.
- **The pipe reads the same clock** since phase 8 (M7), for its estimate
  of the engine's frame. It compared `AudioSettings.dspTime` with the
  pipeline's own time before, and a pause of the listener parts the two
  for the rest of the session ([§4.9](#49-effects-and-root-outputs-measured)):
  every event sent by the pipe was then late. `AudioSettings.dspTime`
  serves only until the first block.
- **Two rings.** Each is a single-producer, single-consumer ring of 1024
  events in native memory: one for the main thread, one for one other
  thread (`CreateThreadInput`, for MIDI at M8). `Process` drains both
  into the engine's queue at the start of every block, so an event waits
  for the next block, not for the next mix cycle. A block takes all that
  a ring holds, up to the free room of the engine's queue; what does not
  fit stays in the ring. Until phase 7 it took 256 events, fewer than
  one wavetable patch, and the rest could arrive late
  ([§2.16](#216-the-environments-phase-5), the end). Only `Interlocked`
  operations cross threads.
- **Arrival.** An input passes the time its input happened, as a Profiler
  timestamp (`SynthArrival`); 0 means now. The event is scheduled at
  the clock's frame for that time plus `directLatencyFrames`, and never
  less than `directMarginFrames` after now (both 384 frames, 8 ms, since
  M9). The floor matters for inputs read once per frame: a key press is
  handled up to a frame after it happened, and is then played at once
  rather than counted late. MIDI, read on its own thread, arrives with
  no such delay, so its latency to the engine is the constant 384
  frames.
- **Ownership.** The clock, the rings and the voice-id counter are one
  native block (`SynthDirectLink`) owned by reference count: the
  component holds one for its life, each instance one, a thread producer
  one. Each instance has a generation; an event stamped for an instance
  that has ended is dropped and counted, never applied to the next one.

**The send point** (phase 5, M1). There is no point of the player loop
after which a frame's events wait for the next frame: each event is
stamped when it is sent (on the direct path, the shared clock's frame
for that moment plus the latency; on the pipe, the estimate plus the
latency) and is written at once, to the ring or to the pipe. A probe
sent a note every tenth frame from `FixedUpdate`, `Update`, a
coroutine, `LateUpdate` and a UI callback (`Canvas.willRenderCanvases`),
one generator for each, twenty seconds, in the windowed Editor with
the machine unlocked. Every point gave the same margin before the
event's frame: on the direct path a median of 486 to 493 frames
(smallest 128 to 150), on the pipe 1056 (smallest 544), with no late
event. The rule of phase 4 still holds, for a reason other than a send
point: a **stream** shares the time worked out at its frame's first
use (`StreamFrame`, above), so a stream sent later than that, as
phase 4's coroutine sent a contact's end, has less margin. Since phase 7
that time follows a pause on the direct path, so such a stream is on
time; on the pipe the lead is 22 ms. Send streams from `Update` all the
same, so that a frame's streams keep one time.

### 2.4 From the audio thread back

- **Report.** Each block ends with a `SynthReport` through the pipe. The
  control half keeps the latest; the main thread reads it by sending a
  `SynthQuery` message that is filled in place (`TryQuery`).
- **Monitor.** The audio thread writes `SynthMonitor` every block: a
  ring of the last 4096 samples, the peak of each of the last 64 blocks,
  a count of clamped samples and the state of every note slot
  (`SubtractiveSynth.SlotCount`, 9). The main thread reads it without a
  lock (`ReadScope`, `ReadPeaks`, `ReadVoices`). A torn read of the
  scope or the peaks is accepted, because it is drawn once and replaced
  a frame later. The slots are written between two increments of a
  version counter (odd while writing), and `ReadVoices` copies them
  again when the counter moved, a few times at most: a scene that
  follows a voice gets the slots of one block, with the engine frame at
  its end (phase 4, M5). The audio thread never waits.
- **Voice state** (phase 4, M5). Each slot's `VoiceState` holds the
  note's identifier, flags, envelope stage and `level` (envelope ×
  velocity), its base `pitch` (after glide), and:

  | Field | Meaning |
  | --- | --- |
  | `soundingPitch` | MIDI note units after glide, bend, LFO, slots and offsets, before unison detune, as of the last control update |
  | `cutoffHz` | The cutoff the filter was given at the last control update (envelope, LFO, key tracking, slots and offsets included) |
  | `pan` | −1..1 after slots and offsets (unison spread not included) |
  | `velocity` | 0..1 |
  | `startFrame` | The engine frame of the note's first sample: its note-on's frame, or the sample after the steal fade it waited for |
  | `outputPeak` | The largest magnitude of the slot's own signal (the sum of its unison voices after the filter and the envelope, before pan, effects and master gain) over the host block just rendered |

  The peak is kept where the voice sums its unison parts (beside the
  test tap), one `max(|sum|)` per sample, and taken by the host at the
  end of each block (`SubtractiveSynth.TakeVoiceState`, which clears
  it; a host with no monitor clears it with `ClearVoicePeaks`). It is
  the peak of the slot, so a block in which a stolen note fades and the
  next note starts in the same slot reports the larger of the two. It
  costs nothing measurable (§10.11).
- **`NoteSynthState`** (phase 4, M5), in `Sonosthesia.Sound.Unity`: a
  component beside a generator (or given one), execution order −100, so
  it reads before the scene's scripts. Once a frame it copies the slots
  (`Voices`, one per slot; free slots have identifier −1), the engine
  frame at the end of their block (`BlockFrame`) and the estimated
  engine frame playing now (`EngineFrame`). `TryGetVoice(voiceId)` finds
  a note (sounding, released or fading after a steal);
  `SecondsSince(engineFrame)` measures from a frame such as a note's
  `startFrame` to now, and it raises the voice events below. It
  allocates nothing per frame.
- **Band energies** (phase 4, M7). Only while asked: a reader calls
  `RequestBands` (and `ReleaseBands`; the generator counts readers, and
  a new instance starts measuring if any asks), which sends a
  `SynthBandRequest` message through the control part to the real-time
  part (the main thread never writes the monitor). While on, the host
  runs a `BandEnergyMeter` on the mid signal after the safety stage
  (the scratch buffer, once read, holds it) and at each block's end
  writes the eight mean squares and the block's number to the monitor,
  under their own version counter; `ReadBands` copies them, all of one
  block. While off the meter does not run and the block number does not
  move. `NoteSynthState.bands` (serialized) asks for them; `Bands` gives
  the eight values (empty when not asked), `BandsBlock` the block, and
  `BandDb(band)` 10 log10 of a value (a full-scale sine at a centre
  reads −3 dB; −120 for silence or none). The meter costs about 15 µs
  per 256-frame block, 0.3 % (§10.11).
- **Voice events** (phase 4, M6). The engine records what happens to
  each note as it renders, as a `VoiceEvent` (frame, voice identifier,
  kind, slot, two values, the other note's identifier):

  | Kind | Frame | Carries |
  | --- | --- | --- |
  | `Started` | The note's first sample: its note-on's frame, or the sample after the steal fade it waited for | Pitch, velocity |
  | `Released` | Its note-off's (or all-notes-off's) frame, once: a second note-off adds nothing | |
  | `Ended` | The first silent frame: the control update of the note that found its envelope finished, the sample after a steal's fade, or the frame of a reset | |
  | `Stolen` | The frame another note took it | The note that took it |

  The voices and the synthesizer write them to a buffer of 512 in the
  engine (`VoiceEventSink`; one that does not fit is dropped and
  counted, `VoiceEventsDropped`, also in `SynthReport`). After each
  block the host takes the complete ones (frames before the next to
  render; an event stamped at the frame about to render, a fade ending
  on the block's last sample, waits for the next block) ordered by
  frame, then slot, keeping the order of one slot's events, into a ring
  of 256 in the monitor; each entry is written before the count that
  publishes it. That order makes the list the same for every host block
  size, and the same live as offline: `OfflineRenderer` returns it
  (`voiceEvents`). Readers follow the ring with their own cursors
  (`ReadVoiceEvents`); one more than 256 events behind gets the latest
  256 and the number lost, entries overwritten while it copied included.
  `NoteSynthState` reads them each frame and raises `VoiceStarted`,
  `VoiceReleased`, `VoiceEnded` and `VoiceStolen` in order (a listener
  that throws is logged and does not stop the others), counting
  `EventsLost`. On its first read it starts from the events written by
  then; for a later instance (after a reset) it raises all that the
  instance kept. These events come about a margin after the generator's
  own `NoteStarted` and `NoteEnded`, raised when a note is sent (what
  lights a key at once); they are the only report of steals and of the
  end of a release.
- **Capture.** Tests attach a `SynthCapture` to record the rendered
  samples and compare them with an offline render.

### 2.5 The render loop

`SubtractiveSynth.Render` repeats until the block is full:

1. pop every event that is due (`EventQueue.TryPopDue`) and apply it;
2. at each frame that is a multiple of 32, run the control update:
   parameter smoothers, the global LFO, the master gain ramp;
3. render up to the next control boundary or the next event time,
   whichever comes first. Each active voice adds into the left and right
   mix, then the effects run over the same frames
   ([§2.10](#210-stereo-and-effects)), then the master gain.

The event kinds are `NoteOn`, `NoteOff`, `AllNotesOff`,
`SetParameter`, `NoteExpression` and, appended in phase 4,
`RampParameter` (M2: a global parameter moves to its target over the
event's own ramp, [§2.9](#29-parameters-and-patches)) and
`VoiceParameter` (M3: one note's offset on a modulation destination
moves to its target over the event's ramp,
[§2.11](#211-modulation-and-note-expressions)). A ramp is a number of
frames rounded up to whole control blocks, one block at least; it
begins at the first control update at or after the event's frame (at
most 31 frames later), the same at every host block size. Note events
apply at their exact frame. An event for a note that is neither
sounding nor waiting is counted (`VoiceEventsUnmatched`, in the
generator's report as `voiceEventsUnmatched`) and otherwise ignored.

A voice updates its glide, both envelopes, LFO 2, its two expressions,
the modulation slots ([§2.11](#211-modulation-and-note-expressions)),
pitch (bend and LFO), oscillator shapes, levels, pan and its filter
coefficients every 32 frames counted from its own start. Per sample it computes oscillator 1 plus
oscillator 2 plus noise (saw and pulse corrected over the two samples
either side of each step by the integrated cubic B-spline, phase 3,
M13; [§10.3](#103-the-synthesizer)), through the state variable filter or the
ladder, times the interpolated amplitude and the velocity. A constant of
1e-18 is added before the filter to keep its state out of denormal
range ([§4.5](#45-gaps), gap 8).

Because the engine cuts its own blocks, the host's block size does not
change the output: renders with host blocks of 37, 64, 256 and 1024
frames are bit-identical. That test is the centre of the engine's test
suite.

### 2.6 Voices

```mermaid
stateDiagram-v2
    [*] --> Free
    Free --> Playing : NoteOn (a slot is free) / Started
    Playing --> Released : NoteOff / Released
    Released --> Free : amplitude envelope ends / Ended
    Playing --> Fading : stolen / Stolen
    Released --> Fading : stolen / Stolen
    Fading --> Free : 5 ms fade done (the slot is the next spare) / Ended
    Fading --> Playing : 5 ms fade done, a waiting note starts (burst only) / Ended, Started
    Playing --> Free : Reset / Ended
    Released --> Free : Reset / Ended
    Fading --> Free : Reset / Ended
```

Since phase 4 (M6) each transition records a voice event (after the
slash) with the engine frame it happened at; [§2.4](#24-from-the-audio-thread-back)
says how they reach the scene. A note that waits and is cancelled (by
its note-off, or replaced by a later waiting note) never started, and
records nothing.

There are nine slots for eight notes (`SlotCount`, `MaxVoices`; phase 3,
M11). Below eight notes, `NoteOn` takes a free slot. At eight (notes
sounding or waiting) it steals the oldest released note, or failing that
the oldest note: the stolen note fades over 5 ms in its own slot while
the new note starts on its own frame in the free one, and the faded slot
becomes the spare. Only when no slot is free, in a burst of notes within
one fade, does a new note wait: in the stolen note's slot, as before
phase 3, or, with no note left to steal, in place of the oldest waiting
one. So at most eight notes sound, at most nine slots render, and notes
at least 5 ms apart never fade more than one slot at a time. `NoteOff`
releases by voice identifier, or cancels a note that is still waiting.
The engine counts steals and the frame of the first (`Steals`,
`FirstStealFrame`).

**Unison.** A note slot holds up to four unison voices (`UnisonPart`):
each has its own two oscillators, noise and filter, and its own pan
gains; the note owns the envelopes, glide, expressions, LFO 2, the
modulation offsets and its per-voice offsets (phase 4, M3). Polyphony stays at eight notes, and stealing works
on notes, so a steal fades all of a note's unison voices together.
`UnisonVoices` (1 to 4, default 1) is read when a note starts and kept
for its life; `UnisonDetuneCents` (0 to 50, default 12) and
`UnisonSpread` (0 to 1, default 0.5) apply live. For n voices, voice k
sits at f = 2k / (n − 1) − 1 (0 for one voice): it is detuned by
detune × f cents and panned to the note's pan plus spread × f. Each
voice's output is divided by the square root of n, so n detuned voices
are as loud as one. Voice k starts its oscillators k / n of a cycle
along, so a render is deterministic. Voice 0 keeps the slot's noise
seed and the others derive theirs from it. At one voice every factor is
0 and the gain 1, so the arithmetic is phase 1's: the golden renders
hold.

**Unison parts in lanes** (phase 3, M14). A note of two to four voices
runs its parts' oscillators and filter in the four lanes of a `float4`:
`PolyBlepOscillator4` (one per oscillator; the parts share shape and
pulse width, not frequency or phase) and `LadderFilter4` or
`StateVariableFilter4` (the parts share their coefficients, so they
are computed once). Lanes the note does not use are held at 0. The
noise, the amplitude and the pan stay per part. A note of one voice
keeps the scalar loop, unchanged, and the path is chosen when a note
starts, in two separate loops (a branch per sample cost the scalar
loop 7 %). Each lane does the scalar arithmetic; the output still
differs in a few samples by up to 3e-8 (7.2e-7 with sine oscillators),
where Burst compiles the two loops differently (fused multiply-adds,
its vector sine). `SubtractiveSynth.SetScalarParts` turns the lanes
off, for tests. Eight ladder notes at unison 4 render twice as fast
(15.0 to 29.5 times real time), eight SVF notes at unison 4 1.4 times;
[§10.3](#103-the-synthesizer).

Not built in the subtractive synth: mono and legato modes (the
wavetable instrument has them since phase 5, [§2.14](#214-the-wavetable-instrument-phase-5)); packing the parts of several notes
into one group of lanes (which would help notes of one voice).

### 2.7 The panel

```mermaid
classDiagram
    class SubtractiveSynthPanel {
        <<MonoBehaviour, beside a PanelRenderer>>
        bool showKeyboard
    }
    class SubtractiveSynthGeneratorEditor {
        <<Editor>>
    }
    class SubtractiveSynthBinding {
        +Poll()
        beforeChange, afterChange hooks
    }
    class PianoKeyboardInput
    class Knob
    class EnvelopeGraph
    class PianoKeyboard
    class Scope
    class Meter
    class VoiceLamps

    SubtractiveSynthPanel --> SubtractiveSynthBinding : creates on UI reload
    SubtractiveSynthPanel --> PianoKeyboardInput : creates if showKeyboard
    SubtractiveSynthGeneratorEditor --> SubtractiveSynthBinding : same UXML, same binding
    SubtractiveSynthBinding --> SubtractiveSynthGenerator : SetParameter, ParameterChanged, monitor
    SubtractiveSynthBinding *-- ParamControlBinder : knobs, choices, toggles, sliders
    ResonatorPanel --> ResonatorBinding : creates on UI reload
    ResonatorBinding *-- ParamControlBinder
    ResonatorBinding --> ResonatorGenerator : SetParameter, ParameterChanged, monitor
    ParamControlBinder --> Knob : by element name = parameter id
    SubtractiveSynthBinding --> EnvelopeGraph
    SubtractiveSynthBinding --> Scope : feeds each Poll
    SubtractiveSynthBinding --> Meter
    SubtractiveSynthBinding --> VoiceLamps
    PianoKeyboardInput --> PianoKeyboard : notePressed, noteMoved, noteReleased
    PianoKeyboardInput --> SubtractiveSynthGenerator : NoteOn, NoteOff, SetNoteExpression
```

- The panel is one UXML document. An element with the class
  `sound-param` whose name is a parameter id is bound to that parameter:
  a `Knob` for a continuous value, a `ToggleButtonGroup` or a
  `DropdownField` for a choice, a `Toggle` for on and off (the three
  effects), a `Slider` for a slot's amount, with its value text in a
  label of class `sound-param__readout` beside it. An `EnvelopeGraph`
  named `AmpEnvelope` or `FilterEnvelope` is bound to four of them.
- The top row holds the oscillator, filter, LFO, output and unison
  sections; the unison section's `UnisonVoices` knob has three steps
  and shows a whole number.
- Below the top row, a `TabView`
  holds two pages of one fixed height (236 px), so the keyboard keeps
  its size when the page changes: **Envelopes and effects**, and
  **Modulation** (the slot table in two columns of four rows: source,
  scale, destination, amount, value, the scale column added in phase 3,
  M16; then the four macros and LFO 2's rate). A
  slot's amount is shown in its destination's unit (`+12.0 st` for half
  the amount on pitch) and its text changes when the destination does.
  In the Inspector the pages take their content's height and a slot's
  row wraps.
- A change made on a control calls `SetParameter`. A change made
  elsewhere (MIDI, a script, the other panel) arrives as
  `ParameterChanged` and moves the control without notifying, so there
  is no echo.
- The same document and binding serve three contexts: a screen panel, a
  world-space panel and the Inspector of the generator. The Inspector
  adds undo and dirty marking through the binding's two hooks, and polls
  every 50 ms in Play Mode.
- Each control is an element and a model. The model holds the behaviour
  (value, taper, drag arithmetic) and is tested without a panel.
- Every press on the on-screen keyboard is its own `NoteInstance` and
  its own voice, including the same key twice. A drag from the press
  point is that note's expression: X is the horizontal travel over an
  octave's width, Y the upward travel over the keyboard's height, each
  clamped to ±1. `PianoKeyboardInput.Flush`, which the panel calls once
  per frame, sends each changed value once with `SetNoteExpression`, so
  a note sends at most one X and one Y per frame however many pointer
  events arrived.
- The screen panel (`ScreenPanelSettings`) scales with the screen from
  a reference of 1920 x 1080 in `Expand` mode: the panel always has at
  least that many units, and a screen of another shape adds width or
  height, which the keyboard takes. At 16:9 this is the same as before;
  at 20:9 and 4:3 the earlier match mode left the panel too small.

**The shared binding and the resonator's panel** (phase 4, M13). The
part of `SubtractiveSynthBinding` that binds an element to a parameter
by its name is `ParamControlBinder`: it binds knobs, choices, toggles,
drop-downs and sliders (with their readouts) to parameter indices
through delegates for the parameter's `ParamInfo`, its target, the
setter and the value text, calls the two hooks around a change, moves a
control without notifying, and tells a parameter-changed handler which
change is its own echo (`IsSending`). `SubtractiveSynthBinding` keeps
on top of it what is the synth's alone: the envelope graphs, the slot
amount's text in its destination's unit and the envelope readouts (on
the binder's `TextShown`), and the voice lamps. Every UI test that
existed passed unchanged after the extraction.

`ResonatorBinding` binds `ResonatorPanel.uxml` through the same binder:
the twelve parameters as knobs in three sections (Body: Tune, Shape,
Modes, Decay, Damping, Brightness; Excitation: Roughness, Hardness;
Output: Width, Master, Reverb, Reverb Decay), `Modes` stepped to whole
numbers, `Shape` shown by its bodies ("Bar", or "Bar > Plate 40%"
between two). Its header has the preset bar, four contact lamps
(`#contacts`: each contact touching or fading, in slot order, its
brightness the excitation's peak), the scope and the meter, and it
takes the synth panel's style sheet with a small one of its own.
`ResonatorPanel`, beside a `PanelRenderer`, makes the binding and the
preset bar and polls the monitors every frame. The panel has no
playing surface of its own: the touch surface (M14) and `ScrapeTable`
(M15) play the resonator. The same generated page is the Inspector of
`ResonatorGenerator` (`ResonatorGeneratorEditor`, phase 7).

**The phone layout** (phase 3, M5). A second document,
`SubtractiveSynthCompact.uxml`, holds a band, the keyboard and a
settings overlay. `SynthLayoutChooser`, beside the `PanelRenderer` in
`SynthPlay`, decides which document the panel shows before the panel
binds it.

```mermaid
classDiagram
    class SynthLayoutChooser {
        <<MonoBehaviour, beside a PanelRenderer>>
        SynthLayout layout : Auto, Full, Compact
        float simulatedDpi
        +Choose(requested, dpi, width, height)$
        +Apply()
    }
    class SubtractiveSynthPanel
    class SynthCompactLayout {
        +FitKeys(width)
        +OpenSettings(tab)
        +CloseSettings()
        +Back() bool
        +Update()
    }
    class SubtractiveSynthBinding
    class SynthPresetBar
    class PianoKeyboard {
        lowest-note, white-keys
    }

    SynthLayoutChooser --> SubtractiveSynthPanel : sets the document and Panel Settings
    SubtractiveSynthPanel --> SubtractiveSynthBinding : the same binding for both documents
    SubtractiveSynthPanel --> SynthPresetBar
    SubtractiveSynthPanel --> SynthCompactLayout : creates if the document is compact
    SynthCompactLayout --> PianoKeyboard : as many white keys as fit
```

- **The choice.** `Auto` gives Compact when the screen's shorter side
  is under 9 cm by `Screen.dpi`, and Full when the DPI is unknown (0).
  The field forces either; `simulatedDpi` makes the Editor's Game view
  act as a phone of that DPI (it copies the compact Panel Settings with
  a scaled reference DPI). The chooser runs before the panel
  (`DefaultExecutionOrder(-100)`) and again when the screen's size or
  DPI changes. One scene serves every device.
- **Physical size.** The compact document uses `CompactPanelSettings`
  (constant physical size, reference and fallback DPI 96), so one panel
  unit is 1/96 inch on any screen and the USS is written in those units:
  34 units are 9 mm. The band is 34 units tall; every touch target in
  the overlay is at least 34 units, including the tab headers, the
  choice buttons, the effect switches, the slot rows, the envelope
  handles (`handle-hit-radius="17"`) and the pages' scroll bars (34
  wide, no arrow buttons).
- **One binding.** The binding finds controls by element name across
  the whole root, so every stored parameter appears exactly once in
  the compact document (in the overlay) and is bound by the same code.
  The pitch wheel is not on the phone: a sideways drag bends a note. The
  mod wheel is in the Modulation tab.
- **The band**: settings button; previous patch, name, next patch;
  octave down, the range (`C3-D5`), octave up; the eight voice lamps;
  the meter; a status mark showing the buffer size, which turns amber
  when the generator's late event count has risen since the Status tab
  was last shown. Pressing it opens the Status tab.
- **The keyboard** takes every remaining pixel (84 % of the height on
  a 6.5-inch phone). `SynthCompactLayout.FitKeys` shows as many white
  keys as fit at 9 mm or more (16 on a 6.5-inch phone in landscape,
  C3 to D5), counted again when the keyboard's width changes.
  `PianoKeyboard` takes a lowest note and a number of white keys
  (`white-keys`; 0 keeps whole octaves, as the desktop panel does); the
  range may end on any white key and is clamped to MIDI. The octave
  buttons move it by 12 semitones; held notes keep their pitch.
- **The overlay** covers the band and the keyboard. Its `TabView` has
  eight tabs: Oscillators, Filter, Envelopes, LFO and voice, Effects,
  Modulation (the eight slots one below the other, each source, scale,
  destination, amount; macros, LFO 2's rate, the mod wheel), Patches, Status (audio configuration and late
  events; M6 adds its measurement). Each page scrolls vertically.
  Opening it releases nothing: held notes keep sounding, and no new
  note can start under it. The close button and Android's Back key
  (read as Escape through the Input System) close it.
- **A USS pitfall.** The compact root carries both `sound-ui` and
  `synth-compact`, so an override of the shared styles must use the
  compound selector `.sound-ui.synth-compact X`. The descendant form
  `.sound-ui .synth-compact X` matches nothing, and the M5 layout check
  found the choice buttons at 5 mm because of it.

**The touch pad** (phase 4, M9). `TouchPad` and `TouchPadModel`, in
`Sonosthesia.Sound.UI` (no engine, as every control): a surface on which
every pointer is a touch.

- **The model** tracks up to ten touches (an eleventh pointer is
  ignored; so is a second press of a pointer that has one). Each has its
  pointer identifier, its start and current position in 0..1 (x to the
  right, y upwards), its speed in pad widths per second (vertical travel
  counted in widths too), smoothed by a one-pole of 50 ms, its pressure
  (the pointer's for a touch or a pen that reports one; 1 for a mouse
  and for a device reporting 0), and whether it is a tap so far (under
  0.25 s and within 2 % of the width of its start; once a drag, always a
  drag). Times are given by the caller, on any clock. `started` and
  `ended` are raised at once; `moved` once per `Flush`, for each touch
  that moved since the last, as the keyboard sends its expressions once
  per frame. A flush also lets the speed of a still touch fall.
- **The element** captures a pointer at its press, so a touch that
  leaves the pad lasts until it lifts, its position held at the edge,
  and is followed by its identifier when it comes back. It draws a grid
  whose lines are set from outside (`SetGrid`: vertical and horizontal
  lines in 0..1 and stronger accent lines, for example one per semitone
  and the octaves), and each touch as a disc and a ring with a trail of
  its last 24 points. A mark's size (a factor of `mark-radius`, 22 px)
  and colour are set from outside (`SetMark`), so a binding can show the
  state of the voice under the finger (M10). Since M14 it also draws a
  curve set from outside (`SetWave`: values in -1..1 at evenly spaced
  x, drawn at y = h · 0.5 · (1 - v), after the grid and before the
  marks), which the resonator's surface uses for its standing wave.
  Colours: `--pad-line-color`, `--pad-accent-line-color`,
  `--pad-mark-color` (the accent), `--pad-wave-color`.
- The tests (`TouchPadTests`) drive the model with known times, and the
  element through a panel with touch pointer events, as the keyboard's
  tests do.

**Three controls for the wavetable instrument** (phase 5, M12), in
`Sonosthesia.Sound.UI` like the others: each an element and a model,
knowing no engine. The generated panel of M13 binds them to the
instrument's parameters.

- **`WavetableView`** (`WavetableViewModel`). A table is a run of
  frames of one cycle each, set from outside as floats
  (`SetFrames(samples, frameCount, frameLength)`, copied; drawing
  scales them to their peak), and a position from 0 to 1. A position
  reads the two frames either side of position × (frames - 1),
  crossfaded, as the engine's oscillator does. The frames are drawn as
  a stack going back diagonally (the first at the front, bottom left;
  at most 16, the first and last among them, faded by depth), the
  cycle at the position in front of them at its depth, and a marker on
  a rail along the stack's corners. A drag moves the position by the
  pointer's movement along the diagonal, relative to where it was (a
  press never makes it jump; 120 px or the diagonal's length, whichever
  is longer, for the whole range), and raises `changed`.
- **`BreakpointEditor`** (`BreakpointEditorModel`). An envelope of 2 to
  8 points, as the engine's breakpoint envelope
  ([§2.14](#214-the-wavetable-instrument-phase-5)): point 0 the level
  at the start, each later point a time from the one before, a level
  and the curve of the segment that ends at it (drawn with the
  engine's shape, (e^(6cu) - 1) / (e^(6c) - 1)); a sustain point and a
  loop, each optional. Indices are 0-based; the engine's parameters
  are 1-based with 0 for none, and the binding maps them. Time runs
  left to right, linearly, over the envelope's length and 15 % more,
  and the span is kept for the whole of a drag, so nothing rescales
  under the pointer. Gestures: a point drags in time and level (point
  0 in level only; the later points keep their own times, so they move
  with it); a segment's middle handle drags up and down to bend it,
  the curve chosen so the segment passes through the pointer half way
  through its time; a double tap (a click count of 2) on a point
  removes it and elsewhere adds one, so no other point moves in time;
  a tap on the bottom lane sets the sustain at the nearest point or
  clears it; a drag along the top lane sets the loop on release (a tap
  clears it). The loop is kept at or before the sustain, as the engine
  plays it only so: a loop past the sustain moves the sustain to the
  loop's end, and a sustain before the loop's end clears the loop. The
  lanes are 8 px from the curve's area, so a point at level 0 or 1 is
  not pressed through a lane. `liveLevel`, from outside, draws a line
  where a held note's envelope is: in Play Mode the wavetable panel sets
  it from the newest voice (phase 7). Each change is raised once, with its
  field, its point and its value; UXML sets the points as text
  (`point-values="time level curve; ..."`) and the loop as `loop="2 3"`.
- **`StepEditor`** (`StepEditorModel`). Up to sixteen bars from -1 to 1
  from a zero line. A press sets the bar under it; a drag paints
  across bars, each bar passed taking the height of the pointer's path
  at that bar's middle, so a fast stroke leaves no bar out.
  `playingStep`, from outside, marks the step playing: the wavetable
  panel sets it as it does `liveLevel`.
- The tests (`WavetableControlTests`, 21) drive the
  models for every gesture and each element through a panel with mouse
  pointer events. They lay the panel out first (the window's
  `RepaintImmediately`, by reflection): otherwise layout runs during
  the first event and the element moves between that event and the
  next. Colours: `--wavetable-*`, `--envelope-*` (shared with
  `EnvelopeGraph`, plus `--envelope-marker-color`) and `--steps-*`, in
  `WavetableControls.uss`.

**The generated panel** (phase 5, M13). The wavetable instrument has
371 parameters, too many to write a UXML element for
each. Its panel is made in code from the parameter table and a short
**layout list** that names, per page and section, the parameters in
the order they are shown. Everything is in `Sonosthesia.Sound.UI`
(`Runtime/Synth`).

```mermaid
classDiagram
    class ParamLayout {
        pages : ParamPage[]
        loose : ParamSection[]
        labels : short labels by parameter
        dropdowns : parameters always drop-downs
    }
    class ParamSection {
        name, title
        parameters : int[]
        rows : int[][] (a table), headings, firstRow
        custom : builder function
        claims : parameters a custom part binds
    }
    class ParamPanelBuilder {
        +Control(p, inRow) VisualElement
        +Build(layout) ParamPanel
    }
    class ParamPanel {
        Root : TabView
        Placed, Other, Loose
    }
    class WavetablePanelLayout {
        +Create() ParamLayout
        +Populate(root) ParamPanel
    }
    class WavetableBinding {
        +Poll()
        beforeChange, afterChange hooks
    }
    class WavetableSynthPanel {
        <<MonoBehaviour, beside a PanelRenderer>>
    }
    class WavetableSynthGeneratorEditor {
        <<Editor>>
    }

    WavetablePanelLayout --> ParamLayout : the instrument's list
    ParamLayout *-- ParamSection
    ParamPanelBuilder --> ParamLayout : reads
    ParamPanelBuilder --> ParamPanel : builds
    WavetableSynthPanel --> WavetablePanelLayout : Populate on UI reload
    WavetableSynthGeneratorEditor --> WavetablePanelLayout : the same pages
    WavetableSynthPanel --> WavetableBinding
    WavetableSynthGeneratorEditor --> WavetableBinding : with undo and dirty hooks
    WavetableBinding *-- ParamControlBinder : knobs, choices, toggles, drop-downs, sliders
    WavetableBinding --> WavetableView : OscN position, the table's frames
    WavetableBinding --> BreakpointEditor : 28 parameters each
    WavetableBinding --> StepEditor : 16 steps each
    WavetableBinding --> WavetableSynthGenerator : SetParameter, ParameterChanged, monitor
    WavetableSynthPanel --> SynthCompactLayout : the phone form
```

- **The control follows the parameter.** `ParamPanelBuilder.Control`
  makes a `Knob` for a continuous parameter (a `Slider` with its value
  text when in a table row), a `ToggleButtonGroup` for a choice of at
  most four (more, or listed in `dropdowns`, or in a row: a
  `DropdownField`), and a `Toggle` for on and off. Each is named by the
  parameter's id with the class `sound-param`, so `ParamControlBinder`
  binds it as it binds the hand-written panels: generating the panel
  changed nothing in the binding.
- **A section** is a list of parameters laid out in a wrapping row, or
  a table (`rows`: one row per route, with headings and the first row's
  number), or a custom part made by a function, which declares the
  parameters it binds itself (`claims`). Sections are placed on pages
  of a `TabView`, each page a horizontal scroll view; `loose` sections
  are built apart (the macro strip).
- **Nothing is lost.** The builder counts what it placed; every stored
  parameter that the list does not place lands in a section **Other**
  on the last page. A new parameter therefore shows up at once, and the
  tests require **Other** to be empty for the instrument's list. The
  same builder, given the resonator's twelve parameters and a list of
  three lines, makes its panel (a test, not used by the resonator).
- **The instrument's list** (`WavetablePanelLayout.Create`): seven
  pages. *Oscillators*: three oscillator columns (each a custom part:
  the table drop-down, a `WavetableView` bound to the position, then
  warp, amount, pitch, level, balance, restart), the modulation
  oscillator, noise and feedback. *Filters*: two filters, their
  routing, two inserts. *Envelopes*: one custom part, a selector (1
  Amp, 2, 3, 4) over four `BreakpointEditor`s, one shown, and a
  readout. *Modulators*: four, each kind, trigger, rate, sync and
  division, then an LFO group (shape) or a sequence group (steps,
  glide, a `StepEditor`), shown by the kind. *Routes*: two tables of
  eight rows (source, scale, destination, amount). *Effects*: chorus,
  delay, reverb, EQ, output. *Voice*: amplitude, unison, voicing. The
  macros are the loose strip under the pages. Short labels ("Pitch"
  for `Osc2Pitch` inside Oscillator 2) are in the list.
- **`WavetableBinding`** binds the generic controls through
  `ParamControlBinder`, and what is the instrument's alone: a table
  drop-down lists the set's table names (not the parameter's sixteen
  slots), and a table change draws that table's frames in its view
  (read once per table at 128 samples a frame and kept); a
  `BreakpointEditor` named `EnvelopeN` is bound to its 28 parameters
  (count, sustain, loop and seven points of time, level and curve),
  mapping the editor's 0-based indices to the engine's 1-based ones,
  and a patch load or a change from elsewhere moves it without
  notifying; a `StepEditor` to its sixteen steps and its step count;
  the modulator's kind shows its LFO or sequence group, also when the
  change is its own echo; a macro knob's label is the patch's macro
  name or "Macro N", refreshed when the patch changes, and so is the
  macro in every route's source and scale list; the envelope
  readout follows the selector. `Poll` feeds the scope, the meter and
  the nine voice lamps.
- **Three contexts, as the synth's panel.** `WavetableSynthPanel`
  (beside a `PanelRenderer`) populates `WavetableSynthPanel.uxml` (the
  subtractive header, the pages' host, the macro strip's host, the
  keyboard) and adds the preset bar, with the category chooser and
  Audition of M11. `SynthLayoutChooser` picks
  `WavetableSynthCompact.uxml` on a phone: the subtractive band, the
  macro strip, the keyboard, and the overlay holding the same pages as
  tabs plus a Status tab. `SynthCompactLayout` now takes any note
  generator (`SynthGeneratorBase`); its buffer measurement stays the
  subtractive synth's and its button is hidden for another. The
  Inspector (`WavetableSynthGeneratorEditor`) builds the same pages and
  binds them with undo and dirty marking.
- **Styles.** `ParamPanel.uss` holds the generic page, section and
  table styles and their phone sizes (34 units, rows 38); the
  instrument's widths and heights are in `WavetableSynthPanel.uss`, by
  section name, so the 1920 × 1080 pages need no scroll bar.
- **What it does not show.** The envelope's live level and the
  sequence's playing step: the controls can draw them, but no voice
  publishes them yet ([Backlog](Backlog.md)).
- **The layout check.** `PanelLayoutChecks` (Play Mode tests) walks a
  laid-out panel: every visible control lies inside the panel, or
  within its scroll view's width; no two controls of one scroll view
  overlap; on a phone every target is 34 units or more (a knob by its
  dial, a drop-down and a toggle by their input). `SceneTests` runs it
  on every page, and an explicit test at five screen sizes. Labels are
  not checked: the captures are still looked at.

### 2.8 Inputs

All inputs run on the main thread and call the generator's public
methods. On the direct path ([§2.3](#23-from-a-key-press-to-sound)) the
keyboards pass the time their input happened: the Input System device's
last event time (`lastUpdateTime`) of this frame, as a Profiler
timestamp. UI Toolkit's pointer events carry the time they were made,
during the frame's UI update, not the time of the input, so the
on-screen keyboard reads the pointer device instead. A device time
older than the last two frames is taken as now (phase 3, M7).

| Input | Reads | Notes |
| --- | --- | --- |
| `PianoKeyboardInput` | The on-screen `PianoKeyboard` and the two `Wheel`s | Velocity from the height of the press; a drag is the note's X and Y expression. The pitch wheel bends ±2 semitones, the modulation wheel sets `ModWheel` |
| `ComputerKeyboardInput` | The computer keyboard (Input System), 26 keys | Z row from note 48, Q row an octave up |
| `MidiSynthInput` | An input of the MIDI section, on the thread that receives it (`IMidiThreadInput`): the one in its field `input`, or on its object or above it (a named port, a feed of the Link hub), or else every local port (`MidiEveryPortInput`, which it adds and which closes with it) | CC 1 to `ModWheel`, CC 7 to master gain (capped at -12 dB), CC 74 to cutoff, CC 123 all notes off. Each message is mapped and written to the generator's thread ring on the port's thread (phase 3, M8), stamped at its arrival, so MIDI keeps its time while the main thread stalls. The generator's events (keys light, knobs move) and the patch write-back are handed to the main thread through a preallocated queue and raised in `Update`. A port plugged in later is opened at the next frame, a vanished one closed and its held notes released; an input that is interrupted or disabled has its held notes released too |
| `SequenceSynthInput` | A built-in looped sequence of 4 seconds | Scheduled 0.1 s ahead in absolute frames |
| `SubtractiveTouchSurface` (phase 4, M10) | A `TouchPad` ([§2.7](#27-the-panel)) | Every touch is a voice, shaped by per-voice offsets ([§2.6](#26-voices)); below |
| `ResonatorTouchSurface` (phase 4, M14) | A `TouchPad` | Plays the resonator ([§2.13](#213-the-scraped-resonator)): a touch is a contact, a tap a strike; below |
| `WavetableTouchSurface` (phase 5, M15) | A `TouchPad` | Plays the wavetable instrument ([§2.14](#214-the-wavetable-instrument-phase-5)): every touch is a voice, its height the table position, its pressure note Y; draws the table's cycle at each touch; below |
| `ScrapeTable` (phase 4, M15; `Sonosthesia.Sound.Demos`, a script of its scene) | Pointers on a bar in a 3D scene (rays from the camera onto its collider) and the collisions of physics marbles with the bar | Plays the resonator: a pointer or a rolling marble is a contact, a landing a strike timed from its physics step; below |

**Either note instrument** (phase 5, M10). `PianoKeyboardInput`,
`ComputerKeyboardInput`, `MidiSynthInput`, `SequenceSynthInput`,
`SubtractiveTouchSurface` and `NoteSynthState` take a `NoteSynthGeneratorBase`,
so each plays the subtractive synth or the wavetable instrument; a
serialized reference to a subtractive generator still resolves. Notes,
expressions and per-voice offsets go through the base. The wheels,
MIDI's CC 1, 7 and 74 and the pitch bend are **performance controls**
(`SetPerformance`), which each instrument maps to its own parameters:

| Control | Subtractive synth | Wavetable instrument |
| --- | --- | --- |
| Bend (an amount, −1 to 1) | `PitchBendSemitones` = amount × the input's range (2 semitones) | `PitchBend` = amount; the patch's `BendRange` gives the semitones |
| Mod wheel | `ModWheel` | `ModWheel` |
| Gain (dB) | `MasterGainDb` | `MasterGainDb` |
| Brightness (Hz) | `CutoffHz` | `Filter1Cutoff` |

MIDI's bend is an amount from −1 to 1, mapped on the MIDI thread. The touch surface's destinations
are named in the subtractive synth's vocabulary and mapped by the
instrument (`VoiceDestination`; one it lacks is skipped). A
sequence's parameter step names its parameter by the identifier patches
use (`SequenceParameter.id`), on any instrument; one the instrument does
not have is reported once and left out. A step with no identifier is one
of the subtractive synth's, as before, and is sent to it only.
`ComputerKeyboardInput` ignores a key press while a text input of any
panel (`TextField`, an integer, float, long or double field, or an
element inside one) has the focus.

**The pad as an input** (phase 4, M10). `SubtractiveTouchSurface`, in
`Sonosthesia.Sound.UI.Synth`, binds a pad to a generator;
`SubtractiveSynthPanel` makes one when its document has a `TouchPad`
named `pad`, and updates it every frame after the keyboard.

- **A touch is a voice.** When a touch starts, the surface starts its
  note with `NoteOnAt` at the generator's `StreamFrame` and sends the
  touch's four offsets at once, so they hold from the note's first
  sample (an offset sent in the frame of its note-on has no ramp). When
  it lifts, `NoteOffAt` at the stream frame. Before the generator has a
  stream frame (its first frames), plain `NoteOn` and `NoteOff`.
- **Every frame** (`Update`): the pad is flushed, each touch that did
  not start this frame streams its four offsets (pitch, cutoff, level,
  pan), and the marks are set from `ReadVoices`: size from the voice's
  output peak (0.7 to 2 times the mark radius), colour from its envelope
  stage. Sending all four every frame, moved or not, keeps the code
  simple; four events per touch per frame is 2 400 a second for ten
  touches at 60 Hz, well under what the streams measured at M1
  ([§10.11](#1011-control-at-60-hz-phase-4)).
- **The mapping** (`SynthTouchMapping`, a serialisable struct, the
  panel's `touchMapping` field) is a plain function of the touch's start,
  position and speed, so the tests compute what each voice should hold.
  The note is the start's x over `semitonesAcross` from `lowestNote`,
  rounded when `snap` is on; the pitch offset is the slide from the
  start at the same scale, so the bend is continuous from the rounded
  note and a touch that has not moved sounds the exact semitone. Height
  is the cutoff offset (±`cutoffOctaves`, 0 in the middle); speed takes
  the level offset from `stillLevel` (a still touch is quieter) to 0 at
  `fullSpeed`; x is also the pan (±`panRange`). Velocity is fixed: a
  touch screen reports no force at the press.
- **Why offsets, not expressions.** The note expressions of phase 2
  (X, Y, pressure) go through the patch's modulation slots, so what a
  slide does depends on the patch. The offsets set pitch, cutoff, level
  and pan directly on the voice, whatever the patch, which is what a
  surface that means "the finger is the note" needs (phase 4 plan §5.5,
  D13).
- **Checked** by `SubtractiveTouchSurfaceTests` (`PlayTests`): the mapping;
  three touches read back from `VoiceState` (sounding pitch, pan and
  cutoff within 2 % of the mapping, the level offset from
  `TryGetVoiceOffset`); a move that changes only its voice, 1.2
  semitones for 5 % of the width; a lift that ends only its voice; two
  touches at one place as two voices; and five seconds of three moving
  touches live equal to offline on both channels with no event late.
  The documents and their layout are in [Demos](Demos.md) §9.

**The pad on the resonator** (phase 4, M14). `ResonatorTouchSurface`,
in `Sonosthesia.Sound.UI.Synth`, binds a pad to a `ResonatorGenerator`
the same way.

- **A touch is a contact, a tap a strike.** While a touch could still be
  a tap (under `tapSeconds`, 0.12 s, and within `tapDistance`, 2 % of
  the width: the surface sets these on the pad's model while it is
  attached and puts the pad's own back when it is disposed), it makes no
  contact. Nothing is lost by waiting: a still contact makes no sound,
  because the exciter is exactly 0 at speed 0. Once the touch is longer
  or further, its contact begins with `ContactOnAt` at the stream frame
  and from then streams `Speed`, `Pressure` and `Position` every frame.
  When it lifts, `ContactOffAt`. A touch that lifts while still a tap is
  `StrikeAt` its x, at the stream frame.
- **The mapping** (`ResonatorTouchMapping`, the panel's
  `resonatorMapping` field) is a plain function, as the synth's is: x is
  the contact's position on the body; the speed is the touch's speed
  over `fullSpeed` (2 pad widths a second), clamped to 1; height is the
  pressure, from `pressureRange.x` (0.2) at the bottom to 1 at the top,
  since a touch screen reports no force; a tap's strength goes from
  `strikeRange.x` (0.25) at the bottom to 1 at the top.
- **What it draws.** Each touch's mark is sized by its contact's
  excitation peak (0.7 to 2.2 times the mark radius), orange while in
  contact, grey while it may still be a tap. Behind the marks, the
  standing wave: the sum of each sounding mode's level × sin(π k x) at
  97 points across the pad (the string's mode shapes, which the bar
  and plate also use for excitation, §2.13), scaled by the larger of
  its peak and 0.05, so a quiet body draws a small wave and a loud one
  fills the height. The grid shows the quarters of the body: a contact
  on a line excites none of the modes with a node there.
- **The switch.** `TouchInstrumentSwitch` gives the pad to one surface
  at a time, chosen in the band (`#instrumentSwitch`, Synth or
  Resonator). Choosing lifts every touch first, so the instrument left
  ends its notes or contacts and rings out; both generators run all the
  time. The band shows the chosen instrument's group: the synth's
  (presets, voice lamps, meter) or the resonator's (presets, a
  Parameters button, four contact lamps, meter). Parameters opens an
  overlay over the pad: the twelve parameters on one scrolling page in
  three sections, bound by a `ResonatorBinding` that only looks at
  controls of class `resonator-param`, because two of the names
  (`ReverbMix`, `MasterGainDb`) are synth parameters too and the synth's
  binding searches the whole root. Opening it lifts the touches; its
  Close button or Back (Escape) closes it. `SubtractiveSynthPanel`
  makes the switch when its `resonator` field is set and its document
  has the switch; without a resonator it hides the switch and the
  resonator's parts and works as at M10.
- **Checked** by `ResonatorTouchSurfaceTests` (`PlayTests`, live): a
  held touch makes no contact at first, then one at the mapping's
  position and pressure that is silent while still (output peak 0); a
  touch moved at 0.6 widths a second streams speed 0.3, the mapping's,
  and sounds; lifting ends its contact; a tap is one strike at its x and
  no contact; switching from the synth ends its two notes, and back ends
  the resonator's contact; the overlay binds every resonator parameter
  once and the synth's binding none. `SceneTests.TouchSurfaceWorks` does
  the same through touch pointer events in the scene.

**The pad on the wavetable instrument** (phase 5, M15).
`WavetableTouchSurface`, in `Sonosthesia.Sound.UI.Synth`, binds a pad
to a `WavetableSynthGenerator` as `SubtractiveTouchSurface` binds one to the
subtractive synth, on the wavetable instrument's own destinations.

- **A touch is a voice**, started with `NoteOnAt` at the stream frame
  with its offsets sent at once and ended with `NoteOffAt`, as on the
  synth. Every frame it streams four per-voice offsets: `Pitch`,
  `Position`, `Level` and `Pan` (the instrument's
  `WavetableDestination`s, so nothing is mapped through the subtractive
  vocabulary).
- **The mapping** (`WavetableTouchMapping`, the panel's
  `wavetableMapping` field) is the synth's with the height changed:
  note, slide, speed and pan as `SynthTouchMapping`; height is a
  position offset of ±`positionRange` (0.5), 0 on the middle line, so
  the middle of the pad plays the patch's own position and the whole
  table is within reach from there. `Position` moves the three
  oscillators together, adding to each one's position as the patch's
  own routes do; the engine clamps each sum to 0..1.
- **Pressure to note Y.** With `pressureToNoteY` on, a touch's pressure
  is sent as note Y (`SetNoteExpressionAt`) every frame, but only once
  its device has reported a pressure below 1. The Input System gives a
  mouse, and a touch screen that measures none, a pressure of 1; sending
  that would hold every touch at full note Y. So a patch that routes
  note Y hears it from a device that measures pressure and is left at 0
  (the voice's default) otherwise. `TouchPad` was not changed for this.
- **What it draws.** The marks as on the synth (size from the output
  peak, colour from the envelope stage). A `TouchCycleLayer`, a child
  of the pad drawn over the marks and taking no pointer, draws at each
  touch one cycle of oscillator 1's table (64 points, three mark radii
  each side, 1.2 high, at 0.8 opacity in the mark's colour) at the
  table position the voice publishes (`VoiceState.position`, after
  modulation), so a finger sees the wave it is on and sees it move when
  the patch's modulators move it. The table is the one the patch's
  `Osc1Table` names, read through `WavetableBinding.DrawnSamples` (the
  same reduction `WavetableView` draws) and cached per table. The grid
  shows a line per semitone, the Cs stronger, and the middle line.
- **The band.** `TouchInstrumentSwitch` gained **Wavetable** (appended
  to `TouchInstrument`). Its group holds a preset bar of the 32
  patches, on the desktop the first four macros as small knobs, nine
  voice lamps and a meter; on the phone no macros (and the switch's
  label is "Wave", which leaves the resonator's patch name its room).
  The macro knobs are bound by a `WavetableBinding` on the group that
  only looks at controls of class `wavetable-param` (a constructor
  argument added for this), for the reason the resonator's binding
  looks only at `resonator-param`: the synth's binding searches the
  whole root, and two bindings must not share a control. Choosing the
  instrument makes the surface; choosing another disposes it, which
  takes the cycle layer off the pad and ends its notes. Without a
  `wavetable` on the panel, the choice and the group are hidden, and a
  saved choice of Wavetable starts on the synth.
- **Checked** by `WavetableTouchSurfaceTests` (`PlayTests`): the
  mapping, and live, three touches on a patch with a route from note Y
  to oscillator 1's position, read back from `VoiceState.position`
  (0.8, 0.2 and, with pressure 0.4 on the third, 0.58), a move to the
  top giving 1.0, the cycles drawn, a lift ending only its voice and the
  layer removed on dispose; and by `SceneTests.TouchSurfaceWorks` and
  the explicit `TouchSurfaceLayoutAtEverySize` in the scene
  ([Demos](Demos.md) §9). The scene starts on Sync Lead: a legato or
  mono patch plays every touch on one voice, which is right for the
  patch and wrong for a first look at a pad of voices.

**Objects in a scene on the resonator** (phase 4, M15). `ScrapeTable`,
the script of the `ScrapeTable` scene ([Demos](Demos.md) §10), shows
how a scene's own objects play the resonator. It lives in the demos
assembly, not in a package: it is an example of using the generator's
public methods, not a component to reuse.

- **Pointers.** The band's `stage` element (a UI Toolkit element under
  the band, filling the screen) takes the pointer events; each pointer
  is a ray from the camera through its position. Up to four pointers.
  In `Update`, a pointer whose ray hits the bar's collider has a
  contact, begun with `ContactOnAt` at the stream frame on its first
  frame on the bar (no tap rule here: nothing else is done with a
  press), and streams `Speed`, `Pressure` and `Position` every frame;
  when it lifts or its ray leaves the bar, the contact ends. The
  mapping (`ScrapeTableMapping`): the place along the bar is the
  position, the hit point's speed (smoothed over 50 ms) over 0.8 m/s
  the scraping speed, and nearness to the bar's centre line the
  pressure (1 on it, 0.3 at the long edges).
- **Landings are strikes.** A marble's `OnCollisionEnter` and
  `OnCollisionStay` with the bar go to the table. The first physics
  step of a touch whose impulse reaches `minImpulse` (0.002 N·s) is a
  strike, of strength impulse / 0.04 N·s, at the contact point's place
  along the bar. Not only `OnCollisionEnter`: with short physics steps
  (4 ms) the contact is made within the contact offset, before the
  bodies meet, and that step's impulse is 0; the impact comes in a
  following step, in `OnCollisionStay`. Strikes are queued with the
  step's time and sent in the next `Update` (§9.4).
- **Rolling marbles are contacts.** A marble that has stayed on the bar
  0.12 s (a bounce is not a contact) and moves along it faster than
  0.01 m/s begins a contact; its speed along the bar over 0.15 m/s is
  the scraping speed, and the force pressing it on the bar (the step's
  normal impulse over the step) against its weight the pressure, from
  0.3 to 1. A marble still for 0.3 s, or off the bar, ends its contact.
  At most four contacts, the engine's `MaxContacts` (not
  `ContactSlots`, which has one more slot for a contact fading out: a
  fifth contact would take the oldest in the engine while its owner
  kept streaming to it). A pointer comes first: with four taken, the
  marble that has been still longest gives its contact up. PhysX has no
  rolling resistance, so the marble's spin is damped (angular damping
  1.5) and a rolling marble slows to rest in a few seconds.
- **Ends are sent from `Update`.** Contacts end from many places: a
  pointer lifted by UI Toolkit or a script, a marble removed by a
  button or by a drop beyond twelve, a coroutine. A contact's end
  carries its frame's stream frame, worked out at the frame's first
  stream ([§2.3](#23-from-a-key-press-to-sound)). Measured at M15: a
  pointer lifted by a test coroutine after `Update` sent its contact's
  end at that frame's stream frame, which arrived 19 616 frames
  (409 ms) late after a stall of the locked machine, and live no longer
  equalled offline; three of nine runs. Phase 4 read this as a send
  point after `Update`, past which events waited for the next frame;
  phase 5's M1 found no such point (events sent alone have the same
  margin from anywhere in the frame, §2.3), so the cause is the stream
  frame's shared time, older by the stall when the coroutine ran. So
  the table queues every end and sends the queue from its own `Update`,
  at its stream frame (and at once in `OnDisable`, which no `Update`
  follows). The same holds for any caller that streams: send streams
  from `Update` (or earlier in the frame), not from a coroutine resumed
  after it or from `LateUpdate`.
- **What it draws** from `ResonatorState`: the standing wave on a line
  above the bar (as the touch surface does, 97 points), eight bars from
  the band energies, a flash on the marble whose strike's `Struck` event
  came back (matched by the frame it was sent for), and a mark at each
  pointer's hit point sized by its contact's excitation.
- **Checked** by `ScrapeTableOfflineTests` (the mappings, and the offsets
  of steps against the frame's start) and three `SceneTests` of
  `Sonosthesia.Sound.Demos.Tests` ([Demos](Demos.md) §16): a contact
  following a dragged touch, landings struck and flashed, the four
  contacts and the pointer's priority; the strike timing of §9.4; and
  ten seconds live equal to offline.

### 2.9 Parameters and patches

`SubtractiveParam` lists the 80 parameters: the 27 of phase 1, then 12
for the effects, then 30 for modulation (`ModWheel`, `Macro1` to
`Macro4`, `Lfo2RateHz` and the 24 slot parameters), then 3 for unison,
then the 8 slot scales (`Mod1Scale` to `Mod8Scale`, phase 3, M16), each
group appended
so that earlier indices are unchanged. For each, `ParamSpec` gives
the range, the default and the smoothing time (10 ms for most, 5 ms for
bend, 20 ms for master gain, 50 ms for delay time and reverb decay,
none for shapes, filter type, envelope times, glide, the effect
toggles and a slot's source, scale and destination), and `ParamInfo` gives
what a UI needs: group, unit, taper, `ToNormalised`, `FromNormalised`
and `Format`. Both are in the instrument's `ParamTable`, with the
identifiers of its patches.

**The smoothing time is a default** (phase 4, M2). A `SetParameter`
event ramps over it. A `RampParameter` event carries its own ramp in
frames and the parameter moves linearly from its current value to the
target over that ramp, rounded up to whole 32-frame updates
(`LinearSmoother.SetTargetOver`), for that move only: the next
`SetParameter` uses the smoothing time again, and a ramp sent before
the last has ended starts from where the value is. A ramp of 0 puts the
value in force at the next update. A parameter with no smoothing time
ignores the ramp and changes at once. The ramp is in the parameter's
own unit: decibels for `MasterGainDb`, hertz for `CutoffHz`
([§10.11](#1011-control-at-60-hz-phase-4)). Streams sent every frame
use it so that a value moves for the whole frame instead of ramping
for 10 ms and holding for 6.7.

A `SynthPatch` is a name, a format version and a list of (parameter id,
value). The id is the name of the enum value, so the order of the enum
can change without breaking a stored patch. The generator holds one
(`initialPatch`), applies it when an instance is created, and writes
every change back to it, in Play Mode too, so the Inspector shows live
values.

**The instrument field** (phase 4, M13). A patch also names its
instrument: `instrument` is empty for the subtractive synth, and is
absent from every file written before it existed, so every earlier file
loads as before (`AnOldSubtractivePatchFileLoadsAsBefore`); it is
`"Resonator"` for the scraped resonator, whose patches resolve against
`ResonatorParameters` (`ResolveResonator`). A generator refuses another
instrument's patch: `ApplyPatch` returns false and logs a warning that
names the patch and both instruments, and changes nothing. One file
shape and one format version serve both, so the preset library and bar
are shared.

**Presets.** A patch file is the JSON of a `SynthPatch`, one file per
patch, named after the patch. `SynthPresetLibrary` lists factory
patches (text the caller supplies, in its order) and then the user
folder's files by name; previous and next walk that list and wrap. A
`SynthPresets` component beside the generator takes the factory patches
as `TextAsset`s (the six in `Packages/com.sonosthesia.sound/Factory/Patches`) and keeps user patches in
`Application.persistentDataPath/Patches`. Since phase 4 (M13) it works
with either instrument's generator (any `SynthGeneratorBase`): its
library takes the generator's instrument, leaves out factory patches
for another instrument and refuses to load a user file for another; the
resonator's user patches are in `persistentDataPath/ResonatorPatches`.
The resonator's three factory patches are in `Packages/com.sonosthesia.sound/Factory/Patches` too, one
per shape, written from values at −12 dB for the owner to judge:
**Steel String** (string, Tune 40, 24 modes, decay 6 s, damping 0.3,
brightness 0.2, roughness 0.35), **Wooden Bar** (bar, Tune 60, 12 modes,
decay 1.2 s, damping 0.7, brightness −0.3, roughness 0.6) and **Bronze
Plate** (plate, Tune 48, 32 modes, decay 8 s, damping 0.2, brightness
0.4, width 0.8, reverb 0.3 over 4 s). Decisions:

- **Loading is `ApplyPatch`.** Every stored parameter is set through
  the normal event, so smoothed parameters ramp and sounding notes go
  on. A load raises one `ParameterChanged` per stored parameter and no
  note event.
- **Factory patches are read-only by name.** A user patch may not take a
  factory patch's name (case ignored), and a user file with such a name
  is not listed. Save over a factory patch is refused; save as is the
  way to keep a change.
- **Names are sanitised, not rejected, where possible.** Characters
  other than letters, digits, space, `.`, `-`, `_` and parentheses
  become `_`; spaces and dots are trimmed at the ends; 64 characters at
  most. Empty results and Windows device names (`CON`, `LPT1`...) are
  refused. So a name typed on any platform makes a file that opens on
  every platform.
- **Modified** is set by a change to a stored parameter after a load or
  a save; performance values (bend and the mod wheel, the two parameters
  a patch does not store) do not count. The bar shows it as ` *` after the name.

The preset bar (`SynthPresetBar`) is in the panel's header: previous,
name, next; save, save as (a name field replaces the buttons until OK
or Cancel), revert, init. A panel whose synth has no `SynthPresets`
hides the buttons and keeps the name. The Inspector hides the bar.
Typing a name also plays notes through `ComputerKeyboardInput`, which
reads the keyboard whatever has focus (known, not fixed).

**Texts and tags** (phase 5, M11). A patch carries two more optional
fields, absent from every earlier file, so every earlier file loads as
before and the format version does not change
(`EarlierPatchFilesLoadAsBefore` loads each one in `Packages/com.sonosthesia.sound/Factory/Patches`):

- `texts`, a list of (id, text). The wavetable instrument keeps there
  the names of its three tables (`Osc1Table` to `Osc3Table`) and of its
  macros (`Macro1Name` to `Macro8Name`). A table's name is resolved
  against the generator's `WavetableSet` and overrides the stored
  index (`ResolveWavetable`), so a patch still names the right table
  after the set is reordered. An unknown name gives the first table and
  a warning that names the patch, the table and the set
  (`AnUnknownTableNameGivesTheFirstTableAndAWarning`). `CapturePatch`
  writes the table names and macro names. Setting a text to null or
  empty removes it.
- `tags`, a list of strings: one category (`Bass`, `Lead`, `Pad`,
  `Pluck`, `Motion`, `Drone`, `Percussion`, `Effect`, in that order in
  `SynthPatch.Categories`) and one energy band (`Calm`, `Flowing`,
  `Charged`). The six subtractive patches of M14 carry a category and
  no energy band (the energy band is the wavetable harness's); the
  earlier subtractive patches and every resonator patch carry none.

The wavetable instrument's factory patches are in
`Packages/com.sonosthesia.sound/Factory/Patches/Wavetable`, its user patches in
`persistentDataPath/WavetablePatches`. **The library filters by
category**: `SynthPresetLibrary.Categories` lists the categories
present, in that order (factory patches by their tags, user files by
reading theirs), and `Step(index, step, category)` walks only the
patches of one category, wrapping; `SynthPresets.CategoryFilter` holds
the bar's choice. **Audition**: `SynthPresets.Audition()` plays the
current patch's category phrase once
(`StandardPhrases.ForCategory`: P4 for Bass, P2 for Pad, P3 for Pluck
and Percussion, P1 for the others and for a patch with no tag) through
a hidden `SequenceSynthInput` in its new once mode (`loop` off), on
either note instrument; the resonator has no audition. The preset
bar's code has a category chooser (`#presetCategory`, hidden where the
library has no categories) and an **Audition** button
(`#presetAudition`); the wavetable panel of M13 shows them on its full
form (a row under the preset actions), and the earlier panels' UXML
and the phone forms do not have them.

**The descriptor harness.** The descriptors of
[§10.16](#1016-instances-and-positioned-generators-phase-5-m1) (`SoundDescriptors`) and the standard
phrases P1 to P5 (`StandardPhrases`) moved from the tests into the
engine assembly (`Runtime/Engine/Analysis`), so the Editor can use
them; they are for tests and the Editor, never the audio thread
(they allocate). Each phrase starts its first note 0.1 s in, at
velocity 0.8. **P1** holds note 48 for 4 s; **P2** holds the chord 48,
52, 55, 59 for 2 s; **P3** is a line of eight notes over two octaves,
one every 0.5 s, each held 0.25 s; **P4** holds note 24 for 2 s;
**P5** is P1 with one macro swept from 0 to 1 over the held 4 s.

`FactoryPatchTests.WavetablePatchesMeetTheirWindows` renders every wavetable factory patch offline (`PatchRenderer`: the
engine made directly, limiter on, seed 1, 256-frame blocks at 48 kHz)
and checks it against these windows, fixed at M11 on the first eight
patches ([§10.22](#1022-the-first-eight-wavetable-patches-phase-5-m11)):

| Check | Fixed at M11 |
| --- | --- |
| Tags | One category and one energy; every table name known |
| Words | Since 2026-12-26: no name twice; `brightness` and at least two more of the seven common words; each word at 1 gives more of what it names and at −1 the opposite or nothing; with any macro at −1 the patch is healthy, at most 12 dB under the level window and at most −3 dBFS at its peak ([§2.22](#222-rest-contributions-and-words-virtual-instrument-phase-4)) |
| Playable | Note X and note Y routed; at least four macros named, each routed, each moving at least one descriptor of the category's phrase, at 1 against 0, by at least 0.1 octave of centroid, 0.05 octave of motion, 1 dB of RMS, 2 dB of width, 0.01 of roughness or 0.05 of low share |
| Level | On the category's phrase RMS -30 to -20 dBFS and peak at most -6 dBFS; on P5 (each macro swept) peak at most -3 dBFS with the limiter never engaged; DC under 0.01; no non-finite sample |
| Energy | **Calm**: roughness under 0.01 and centroid at most 1500 Hz; **Charged**: roughness over 0.04 or centroid at least 3000 Hz; **Flowing** between. Measured on P1, except for Percussion, measured on its own phrase |
| Bass | P4: low share at least 0.5, attack at most 30 ms, mono or legato |
| Lead | P1: attack at most 30 ms, centroid at least 1000 Hz, note X routed to a pitch |
| Pad | P2: attack at least 150 ms, release at least 500 ms, width above -12 dB |
| Pluck | P3's line with the notes short and with each held to the next: every note 12 dB under its peak 480 ms after its start |
| Motion | P1: motion at least 0.4 octave, from a step modulator or a looping envelope |
| Drone | One note held 20 s: in the last 5 s the centroid's standard deviation at least 0.02 octave, and at most 5 crossings of its mean (slower than 0.5 Hz) |
| Percussion | P3's line with the notes 1 s apart: every note 40 dB under its peak 600 ms after its start |
| Effect | Free: health and level only |
| Distinct | On (log2 of centroid/1000 Hz, log10 of attack ms + 1, log10 of release ms + 1, motion/0.25, width/12, roughness/0.02) of P1, no two patches nearer than 0.5 |

The test logs every patch's descriptors, window and macro deltas
(`P5M11 factory patches:` in the Console), so a patch that fails says
by how much. Since M14, with 32 patches or more, it also fails when an
energy band holds fewer than eight (`MinPerEnergyBand`).

**The factory sets** (phase 5, M14). The wavetable instrument has 32
factory patches, four in each category, in `WavetablePatchNames`'s
order in the preset bar (the eight of M11, then the 24 of M14 by
category). Each was written from values and descriptors, never by ear,
and tuned until the harness passed ([§10.23](#1023-the-factory-sets-phase-5-m14)
has the figures and what the tuning showed). Energy: 10 Calm, 12
Flowing, 10 Charged. Macros are listed in their slots; the common words
([§2.22](#222-rest-contributions-and-words-virtual-instrument-phase-4)) are bold.

| Category | Patch | Energy | Macros |
| --- | --- | --- | --- |
| Bass | Deep Growl | Calm | **Brightness**, Growl, **Grit**, Resonance, **Ring** |
| Bass | Sub Pulse | Calm | **Brightness**, **Ring**, Thin, **Grit** |
| Bass | Fold Bass | Flowing | Fold, Bite, **Ring**, **Body**, **Brightness** |
| Bass | Ring Bass | Charged | Clang, Growl, **Brightness**, **Grit**, **Body** |
| Lead | Glass Lead | Flowing | Dark, Sync, Detune, Partials, **Brightness**, **Air**, **Ring** |
| Lead | Reed Lead | Flowing | Reed, **Air**, **Motion**, Hollow, **Brightness** |
| Lead | Sync Lead | Flowing | Sync, Pulse, Detune, **Brightness**, **Air**, **Body** |
| Lead | Hollow Lead | Calm | Hollow, Drawbars, Bend, **Brightness**, **Air**, **Ring** |
| Pad | Vowel Pad | Calm | Vowel, **Air**, **Brightness**, Sweep, **Ring** |
| Pad | Glass Choir | Calm | Glass, Vowel, Shimmer, **Brightness**, **Motion**, **Ring** |
| Pad | Drift Strings | Flowing | **Brightness**, Ensemble, Far, **Motion**, **Ring** |
| Pad | Noise Pad | Charged | **Air**, Comb, **Brightness**, **Grit** |
| Pluck | Bell Pluck | Calm | **Brightness**, Index, **Body**, Clang, **Ring** |
| Pluck | Soft Pluck | Calm | **Brightness**, Layer, Shade, Muffle, **Grit**, **Ring** |
| Pluck | Drawbar Pluck | Calm | Drawbars, Snap, Odd, Detune, **Brightness**, **Air**, **Ring** |
| Pluck | Bit Pluck | Charged | Bits, Crush, Clang, **Brightness**, **Air**, **Ring** |
| Motion | Step Sweep | Flowing | **Motion**, Rate, **Ring**, Width, **Brightness** |
| Motion | Vowel Steps | Calm | **Motion**, Vowel, **Brightness**, **Body** |
| Motion | Loop Bells | Calm | **Motion**, Strike, **Brightness**, Side, **Air** |
| Motion | Gate Storm | Charged | **Motion**, Rate, **Grit**, **Brightness** |
| Drone | Slow Drift | Flowing | **Motion**, Depth, **Brightness**, **Air** |
| Drone | Deep Hum | Flowing | **Motion**, **Brightness**, Octave, Far, **Air** |
| Drone | Hollow Wind | Flowing | **Air**, Howl, Hollow, Depth, **Brightness**, **Motion**, **Ring** |
| Drone | Ring Drone | Charged | Clang, Layer, Comb, **Motion**, **Brightness**, **Body** |
| Percussion | Metal Hit | Charged | Clang, **Brightness**, **Air**, Metal, **Ring** |
| Percussion | Wood Knock | Flowing | Pitch Drop, Hollow, **Brightness**, Click, **Grit**, **Ring** |
| Percussion | Deep Tom | Flowing | Tune, Skin, Drop, Snare, **Brightness**, **Body**, **Ring** |
| Percussion | Noise Snap | Charged | **Air**, **Body**, **Brightness**, Crush, **Ring** |
| Effect | Comb Wash | Charged | Tune, **Ring**, **Brightness**, Echo, **Body** |
| Effect | Crush Rain | Charged | **Motion**, Crush, Far, Pitch, **Brightness**, **Ring** |
| Effect | Feedback Choir | Flowing | Feedback, Vowel, Comb, Far, **Brightness**, **Motion**, **Air** |
| Effect | Metal Swarm | Charged | Swarm, Metal, Spread, Chaos, **Brightness**, **Motion**, **Ring** |

The subtractive synth gained six patches and the resonator six (both in
`Packages/com.sonosthesia.sound/Factory/Patches`, listed by the scene builders after the earlier ones):

| Instrument | Patch | Category (subtractive) and makeup |
| --- | --- | --- |
| Subtractive | Sub Bass | Bass: a sine and a triangle an octave up (0.25) through the ladder at 300 Hz, 30 ms glide |
| Subtractive | Soft Keys | Pluck: a triangle and a sine an octave up (0.3) through the low-pass at 1800 Hz, key tracking 0.5, no sustain (decay 1.2 s), chorus |
| Subtractive | Wide Pad | Pad: two saws 9 cents apart, three unison voices 15 cents apart spread wide, attack 0.8 s, chorus and reverb |
| Subtractive | Sweep Lead | Lead: two saws a fifth apart; the filter envelope also raises oscillator 2's pitch (amount 0.5, a sync-like sweep); the wheel scales a vibrato route of LFO 1 (5.5 Hz) to pitch, 0.02 |
| Subtractive | Resonant Sweep | Motion: a saw and a pulse an octave down through the ladder at 400 Hz, resonance 0.75, LFO 1 at 0.3 Hz sweeping 2 octaves, delay |
| Subtractive | Noise Wash | Effect: noise (0.8) and a little saw through the band-pass at 1200 Hz, LFO 1 at 0.15 Hz over 1.5 octaves, attack 1 s, release 2 s, reverb over 5 s |
| Resonator | Small Glass | Tune 76, shape 1.3 (bar towards plate), 16 modes, decay 1.5 s, hardness 0.9 |
| Resonator | Long Tube | Tune 43, shape 0.3 (near the string), 28 modes, decay 8 s, damping 0.2 |
| Resonator | Dry Block | Tune 67, bar, 8 modes, decay 0.25 s, damping 0.9, roughness 0.7 |
| Resonator | Low Gong | Tune 36, plate, 32 modes, decay 12 s, damping 0.15, reverb over 6 s |
| Resonator | Bright Chime | Tune 79, bar, 12 modes, decay 1.2 s, damping 0.4, brightness 0.2, roughness 0.8, hardness 1 |
| Resonator | Dull Stone | Tune 55, shape 1.6 (plate-like), 10 modes, decay 0.4 s, damping 0.95, brightness -0.8, hardness 0.2 |

`FactoryPatchTests.OtherInstrumentsPatchesMeetHealthAndLevel`
renders every subtractive patch on its category's
phrase (P3 with no tag) and every resonator patch on R1 to R3. Every
patch must have no non-finite sample; a new patch also needs DC under
0.01, a peak at most -6 dBFS with the limiter idle and, for the
subtractive ones, RMS -30 to -20 dBFS. **A resonator's level is its R2
scrape peak, -18 to -6 dBFS** (`MinScrapePeakDb`): its RMS on R2 says
little, as a high body that rings long scrapes quietly whatever its
gain (Bright Chime measured -62 dB at master 0 before it was retuned).
**The nine earlier patches** (`EarlierPatches`: Init, Ladder Bass, Slow
Pad, Pulse Lead, Noise Pluck, Touch Lead and the three bodies of phase
4) are checked for health only and their figures logged: on P3 two of
them are outside the windows (Noise Pluck RMS -38.2 dB; Pulse Lead DC
-0.027), and a first draft of the test, on P2, had Pulse Lead reach the
limiter (DC -0.11) and Ladder Bass at DC 0.012. Changing an earlier
patch's sound is the owner's call. Since phase 7 (M3) each has a window
of its own: Noise Pluck −40 dB RMS, Pulse Lead −17 dB RMS and DC 0.035
(its pulse width of 0.28 makes it), Bronze Plate a scrape of −24 dBFS.
The test logs
`P5M14 other instruments:` and asserts at least six new patches of
each instrument.

**The bounce.** *Sonosthesia > Sound > Bounce Factory Patches*
(`PatchBounce`, Editor) renders every factory patch of the three
instruments offline as `PatchRenderer` does and writes 32-bit float
stereo WAV files (`WavWriter`) to
`Unity/Builds/Audition/<instrument>/<patch>-<phrase>.wav`, with one
`descriptors.txt` per instrument, one line a render: subtractive
patches on P1 to P4, wavetable patches on P1 to P4 and P5 for each
named macro, resonator patches on R1 (a strike at 0.3, strength 0.8),
R2 (a contact scraping from 0.2 to 0.8 over 2 s at a speed rising from
0.1 to 1, pressure 0.6) and R3 (five strikes along the body, 0.5 s
apart; `StandardPhrases.ResonatorPhrases`). The Editor assembly allows
unsafe code for the wavetable bank. `FactoryWavetables` lists the
sixteen factory recipes in the plan's order and makes their
`WavetableSet` in memory, or as an asset through *Sonosthesia > Sound >
Create Factory Wavetable Set*.

### 2.10 Stereo and effects

```text
voices (each panned) -> L/R sum -> chorus -> delay -> reverb -> master gain -> limiter -> host: guard, clamp -> output
```

**Stereo.** Every voice adds into a left and a right mix through
`EngineMath.PanGains`, a balance law: at pan 0 both gains are 1,
and towards one side the other channel's gain falls linearly to 0 at
±1. Gains ramp over a control block. Only a modulation slot whose
destination is `Pan` moves a voice from the centre; without one the two
channels are equal before the effects. At centre pan the synth equals the phase 1 mono
engine bit for bit: `GoldenRenderTests` hashes two renders recorded from
commit `ebb8bdf` (the block-invariance sequence and the default loop of
`SequenceSynthInput`, both channels). The hash is tied to this machine
and Burst 2.0.0 as installed; a Burst or CPU change may need it
recorded again from that commit.

**Effects.** Each is a Dsp primitive over memory the synth allocates
once when it is created (about 1.3 MB at 48 kHz, mostly the two 2 s
delay lines), and each runs
inside the engine's own block cutting, so block-size invariance holds
with all of them on.

| Effect | Built from | Parameters (range, default) |
| --- | --- | --- |
| `DelayLine` (primitive) | Power-of-two ring; fractional read by four-point Catmull-Rom (Hermite) interpolation (Dattorro, "Effect Design" part 2, 1997) | |
| `StereoChorus` | Dattorro part 2: one line per channel, tapped at 8 ms ± up to 5 ms, swept by the sine (left) and cosine (right) of one LFO | `ChorusOn`, `ChorusRateHz` 0.05-5 Hz (0.8), `ChorusDepth` 0-1 of ±5 ms (0.5), `ChorusMix` (0.5) |
| `StereoDelay` | One feedback line per channel, up to 2 s, a 6 kHz one-pole low-pass in the loop | `DelayOn`, `DelayTimeSeconds` 0.01-2 s (0.35), `DelayFeedback` 0-0.95 (0.35), `DelayMix` (0.3) |
| `FdnReverb` | The phase 1 probe kernel K3 promoted: eight lines (3203 to 6217 samples at 48 kHz) mixed by a Hadamard matrix, a gain per line from the decay time (Jot), a one-pole per line for damping, four Dattorro input all-pass diffusers; fed the mid signal, two decorrelated outputs | `ReverbOn`, `ReverbDecaySeconds` 0.2-10 s (2), `ReverbDamping` 0-1 (0.3), `ReverbMix` (0.25) |

- **Mix.** Each effect's output is dry × (1 − m) + wet × m, with m the
  mix times the effect's gate level. At mix 0 the output is the input
  exactly.
- **On and off.** An effect that is off is not processed. Switching it
  on starts its gate at 0 and raises it to 1 over 20 ms; switching it
  off lowers it over 20 ms, then the effect is skipped and its lines and
  filters are cleared, so turning it on again starts from silence and
  not from an old tail. `EffectActive(i)` reports whether an effect is
  being processed.
- **Feedback paths** (delay loop, reverb lines) add the phase 1
  anti-denormal constant, 1e-18.
- **The chorus LFO keeps its phase in double precision.** A float phase
  advanced by 1e-5 per frame (0.5 Hz) loses about 0.3 % of its rate to
  rounding, which moved the 240-sample sweep by 1.5 samples in the test;
  the synth's own `Phasor` stays float so that the golden holds.

What was measured is in [§10.5](#105-effects-phase-2-stage-c).

### 2.11 Modulation and note expressions

```mermaid
flowchart LR
    subgraph note[per note, every 32 frames]
        V[Velocity] & K[Key] & AE[Amp env] & FE[Filter env] & L2[LFO 2] & X[Note X] & Y[Note Y]
    end
    subgraph global[global]
        L1[LFO 1] & MW[Mod wheel] & M[Macros 1-4]
    end
    S[8 slots:<br/>amount x source x scale]
    O[offset per destination]
    VO[the note's own offsets, real units:<br/>VoiceParameter events, ramped]
    D[pitch, osc 2 pitch, pulse width,<br/>3 levels, cutoff, resonance,<br/>level, pan; clamped]
    R[per-sample ramp across the block:<br/>phase increments, pulse width,<br/>filter coefficients]
    note --> S
    global --> S
    S -- sum, scaled to real units --> O --> D
    VO -- added --> O
    D -- pitch, pulse width, cutoff routed or moving --> R
```

**Note expressions.** A note carries two expressions, X and Y, each
in −1..1, starting at 0. `SetNoteExpression(voiceId, X or Y, value)`
sends a `NoteExpression` event, timed like any other, that reaches only
the note with that identifier; the note glides to the value over 20 ms
at the control rate. An expression sent to a note that waits for a
stolen slot is kept and applies when it starts; one sent to a note that
is fading out after a steal is ignored. This is the engine's answer to
[§9.1](#91-what-midi-10-cannot-express): two fingers on one key are two
notes, each with its own X and Y.

**Slots.** Eight, each four parameters, `ModNSource`, `ModNDestination`,
`ModNAmount` (−1..1) and `ModNScale` (phase 3, M16). Being parameters,
they travel by the existing events, are stored in patches by name, and
bind to the panel like any other. Every 32 frames each note reads its
sources, adds amount × source × scale for each slot whose source and
destination are both set, and applies the sums to the base values. The
scale is a second source from the same list; at `None` (the default) it
scales by 1, so a patch without scales sounds as before. The mod wheel
as the scale of a route from `Lfo1` to `Pitch` is wheel-controlled
vibrato:

| Source | Value |
| --- | --- |
| `Velocity` | 0..1 |
| `Key` | (pitch − 60) / 60 |
| `AmpEnvelope`, `FilterEnvelope` | The note's envelope, 0..1 |
| `Lfo1` | The global LFO of phase 1, −1..1 |
| `Lfo2` | A sine per note at `Lfo2RateHz` (0.01-50 Hz, 2), restarted when the note starts |
| `NoteX`, `NoteY` | The note's expressions, −1..1 |
| `ModWheel` | The global parameter (0..1, not stored in patches); CC 1 and the on-screen wheel set it |
| `Macro1` to `Macro4` | Global parameters, −1..1 since 2026-12-26 (0..1 before), and an amount of each note's own ([§2.22](#222-rest-contributions-and-words-virtual-instrument-phase-4)). As a slot's scale a macro below 0 counts as 0 |

| Destination | One unit of amount | Applied |
| --- | --- | --- |
| `Pitch`, `Osc2Pitch` | 24 semitones | Pitch is not clamped; oscillator 2's offset is clamped to its ±24 |
| `PulseWidth` | 0.49 | Clamped to the parameter's range |
| `Osc1Level`, `Osc2Level`, `NoiseLevel`, `Resonance` | 1 | Clamped |
| `Cutoff` | 8 octaves | The base cutoff times 2^(8m), clamped; the envelope, LFO and key tracking octaves apply after |
| `Level` | Gain × (1 + m), not below 0 | |
| `Pan` | 1 | Clamped to ±1 |

The hard-wired routes of phase 1 (`FilterEnvOctaves`,
`LfoToPitchSemitones`, `LfoToCutoffOctaves`, `FilterKeyTrack`) stay as
they are, beside the slots.

**Per-voice offsets** (phase 4, M3). Each note also has its own offset
on each of the ten destinations, in real units, which a script moves
with `VoiceParameter` events addressed by the note's identifier
(`SynthEvent.VoiceParameter(time, voiceId, destination, value,
rampFrames)`). The offsets are added to the slots' sums, after those
are scaled to real units, so the set of destinations is the matrix's by
construction:

| Destination | Unit of the offset | Clamped at the event to | Applied |
| --- | --- | --- | --- |
| `Pitch` | Semitones | ±96 | Added to the note's pitch; not clamped further |
| `Osc2Pitch` | Semitones | ±48 | Added; the result is clamped to the parameter's ±24 |
| `PulseWidth` | Fraction of the period | ±0.49 | Added; clamped to the parameter's range |
| `Osc1Level`, `Osc2Level`, `NoiseLevel`, `Resonance` | The parameter's own, 0..1 | ±1 | Added; clamped |
| `Cutoff` | Octaves | ±10 | The base cutoff times 2^(slots + offset), clamped; envelope, LFO and key tracking after |
| `Level` | Gain offset | −1..1 | Gain × max(0, 1 + slots + offset): −1 is silence, +1 twice the gain |
| `Pan` | −1..1 | ±2 | Slots plus offset, clamped to ±1 |

- **Life.** A note starts with every offset at 0. An offset sent at the
  note-on's frame, after it, with a ramp of 0 is in force from the
  note's first sample (pan included: the pan gains do not glide from
  the centre over the first block when an offset is set). Offsets apply
  through the release and are forgotten when the note ends or its slot
  is stolen; the next note in the slot starts at 0. A note waiting for
  a steal fade keeps the offsets sent to it and starts with them in
  force, as it keeps X and Y.
- **Ramps.** Each offset is a `LinearSmoother` advanced at the note's
  control updates; an event moves it over its ramp, rounded up to whole
  blocks ([§2.5](#25-the-render-loop)). While an offset on `Pitch`,
  `Osc2Pitch`, `PulseWidth` or `Cutoff` moves, the destination ramps per
  sample across the block, exactly as when a slot routes to it.
- **No offset, no change.** A note keeps a flag that is set while any of
  its offsets is non-zero or moving. With the flag clear and no active
  slot it skips the offsets altogether, so the golden renders hold and
  a note nobody addresses costs what it did
  ([§10.11](#1011-control-at-60-hz-phase-4)).
- **Not built:** absolute per-voice values (an offset is always relative
  to the patch) and offsets on global parameters. The generator sends
  these events through `SetVoiceParameter`, `SetVoiceParameterAt` and
  `StreamVoiceParameter` ([§2.3](#23-from-a-key-press-to-sound)).

- **No active slot, no change.** A note with no slot whose source and
  destination are both set skips the offsets altogether, so the
  arithmetic is phase 1's and the golden renders still hold. Slots at
  `None` and expressions on such a synth leave the output bit-identical.
- **Evaluated at the control rate, ramped per sample** (phase 3, M16).
  Every route is evaluated per 32-frame block. While a slot routes to
  `Pitch` or `Osc2Pitch`, the oscillators' phase increments ramp
  linearly from the last block's values to this block's across the 32
  frames, instead of stepping at the block's start (an interpolated
  increment, not an exponential per sample). While one routes to
  `PulseWidth`, the width ramps the same way; while one routes to
  `Cutoff`, the filter's four coefficients do (`Coefficients` on
  `LadderFilter`, `StateVariableFilter` and their lane forms: no tangent
  per sample). The ramp takes the whole increment or coefficient, so
  glide, bend, LFO 1's hard-wired routes and the envelope's cutoff
  octaves are smoothed the same way while such a slot is active. A
  note's first block, and a block where the filter type changed, take
  their values at once. The other destinations (levels, resonance,
  level, pan) step per block as before; the amplitude and pan already
  ramp. With no routed destination the per-sample code is skipped, so
  the golden renders hold. A 50 Hz LFO 2 on `Pitch` changed the
  increment by at most 3.46e-6 per frame, against 1.11e-4 at the block
  edges when stepped (32 times less); the cutoff ramp costs 2.9 %
  ([§10.10](#1010-smooth-modulation-phase-3-m16)).
  `SubtractiveSynth.SetSteppedDestinations(true)` turns the ramps off,
  for tests that compare both.
- **The mod wheel is only a source.** In phase 1 CC 1 set the LFO's
  pitch depth. Since phase 2 it sets `ModWheel`, which does nothing until
  a slot routes it; wheel-controlled vibrato is a slot from `Lfo1` to
  `Pitch` scaled by `ModWheel`. No subtractive factory patch before phase 5
  has one; Sweep Lead does.
- **Touch Lead**, the sixth factory patch, routes `NoteX` to `Pitch`
  (0.5, so an octave's width of travel bends 12 semitones), `NoteY` to
  `Cutoff` (0.25, two octaves) and `ModWheel` to `Cutoff` (0.2).

`ModulationText` gives the labels of sources and destinations and
formats an amount in its destination's unit; it is managed code in the
Engine assembly, kept out of the Burst-compiled `SubtractiveParameters`.
What was measured is in [§10.6](#106-modulation-phase-2-stage-d).

### 2.12 The Android build

The play scenes build as one Android development APK (ARM64,
IL2CPP, minimum API 26) from **Sonosthesia > Sound > Build the Demo
Scenes for Android (development)**, written by
`Assets/Editor/SynthPlayAndroidBuild.cs` to
`Unity/Builds/Android/SynthPlay.apk` (the file kept its name). Since
phase 4 (M16) the APK holds `SynthPlay` (the first scene, where it
starts), `TouchSurface`, `VoiceSwarm` and `ScrapeTable`, the list
`SoundSceneBuilders.PlayScenePaths()` gives: 51.4 MB, about ten and a
half minutes with both switches, on 2026-12-16; since phase 5 (M20) all
eight play scenes of then, 86.1 MB and 760 s on 2026-12-18; since
phase 7 `ShapePlay` too, not built since. Before, it held
`SynthPlay` alone (45.5 MB and 785 s for the build on 2026-12-16 after
the merge of [§4.8](#48-the-unity-project); 47 MB before it). The menu
item switches the active target to Android and back.

**The scene menu** (phase 4, M16; plan §5.8). `SceneMenu`
(`Sonosthesia.Sound.UI.Synth`) sits beside a scene's `PanelRenderer`.
It holds the list of entries (scene name, title, one line of
description), which the scene builders write, the same in every scene
(`SoundSceneBuilders.MenuEntries`). On each reload of the document it
finds the slot named `bandButtons` (in the full panel's header, the
phone layout's band, the touch surface's band and the scrape table's
band; each document names `SceneMenu.uss`), puts a **Scenes** button in
it styled like the buttons beside it, and lays a full-screen list over
the document: a title, Close, and one row per scene, the current one
outlined. Choosing a row loads that scene with
`SceneManager.LoadScene` (single), after checking that the build holds
it; choosing the current scene only closes the list. Leaving a scene
ends its sound: the generator goes with the scene, and the next scene's
generator starts its own (checked by `SceneMenuSwitches`, which goes
round the play scenes: four in phase 4, eight since phase 5, M20, and
nine with `ShapePlay` since phase 7, ten since phase 8). Escape, which is the Back key on Android,
closes the list. `SceneMenu.backOpens` makes it open the list too; phase
4 set it in `VoiceSwarm` and `ScrapeTable`, whose bands then had only
desktop sizes and a Scenes button of about 2.5 mm on a phone. Since
phase 5 (M16) those bands have a phone form
([§2.15](#215-the-environment-kit-phase-5)) and no scene sets it. On
the phone, the touch surface's band hides its title when the Scenes
button is present, to keep the room for the instrument switch and the
name; the environments' band and the two phase 4 bands do the same.

**Build Settings** are written by **Sonosthesia > Sound > Scenes >
Set Build Settings** (`SoundSceneBuilders.SetBuildSettings`): the play
scenes (eight since phase 5, M20), enabled, then `SampleScene`, disabled. Loading a scene by
name needs it in the list, in Play Mode as in a build; the build
scripts pass their own list and do not read it.
The player settings it relies on are stored in the project: landscape
left and right only; the application identifier
`com.sonosthesia.soundsynthesis`; no rendering outside the safe area,
so no control sits under a camera cut-out. On a phone the panel is the
phone layout of [§2.7](#27-the-panel): the band, as many 9 mm keys as
fit, and the settings in tabs (phase 3, M5). On a larger screen (a
tablet, shorter side 9 cm or more) it is the desktop panel, scaled as
§2.7 says. Every control is driven by pointer events, so each touch is
a pointer and two fingers on the keyboard are two note instances.
Android's Back key closes the settings overlay. The build exists to
test multitouch without a multitouch screen; MIDI is not expected on
Android (owner, 2026-12-14, [§13.5](#135-taken-by-the-owner-on-2026-12-14-for-phase-3)).
RtMidi ships an Android library, and `MidiSynthInput` carries on without
MIDI if it fails. With no hardware keyboard, `ComputerKeyboardInput` does
nothing.

**Not known:** whether the APK installs, starts and makes sound;
whether the scriptable audio pipeline and the Enhanced foundation run
on Android; the buffer size Android grants; how many touches are
tracked. It has not been run on a device ([§11](#11-known-limitations)).
On a device, the phone layout's Status tab shows the sample rate and
buffer granted, and its **Measure for 5 minutes** button runs the
measurement of [§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6),
which writes its result to the log (`adb logcat`, a line starting
`M6`) and to a JSON file under the app's persistent data path.

**A Windows player** of the same scenes is built by **Sonosthesia >
Sound > Build the Demo Scenes for Windows (development)**
(`Assets/Editor/SynthPlayWindowsBuild.cs`,
`Unity/Builds/Windows/SynthPlay.exe`: 179.5 MB with four scenes on
2026-12-16, 235.2 MB with eight on 2026-12-18, 470 s from a cold start).
It starts in `SynthPlay`. Run with `-soundMeasure 300` it measures in
`SynthPlay` for five minutes and quits. The build, like the Android
one, leaves Unity's reserialised settings to discard.

**A scene measured in the player** (phase 5, M20; plan §5.15). With
`-soundScene <name>` beside `-soundMeasure`, `SynthMeasurement` stands
aside and `SceneSoundMeasurement` (in the demos' assembly, as it knows
the environments' scripts) loads that scene, disables its scripts
(those implementing `IEnvironmentTouch`), restarts every generator with
a block history, enables the scripts again and, after a few seconds,
measures. Unity renders every generator on one thread, one after
another ([§10.16](#1016-instances-and-positioned-generators-phase-5-m1)), so the scene's
cost is the sum, per block of the audio thread, of each generator's
time: the blocks are matched by their `dspTime`, and only blocks in
which every generator rendered count. Its median against the block's
period is the share of one core, its p99 the worst case; D14 asks at
most 20 % and under half the period. `-soundEnergy` sets an
environment's energy. Measured at M20 ([Demos](Demos.md) §3): the
three environments at energy 1 take 16.1 to 18.8 % at the median and
26.8 to 33.1 % at p99, with no late event.

### 2.13 The scraped resonator

An instrument with no notes (phase 4, M12; plan §5.6). A **body** of up
to 32 modes rings when **contacts** scrape it (up to four at once) and
when it is **struck**. `ScrapedResonator` (`Engine`) has the shape of
`SubtractiveSynth`: native memory (`Create`, `Destroy`), `Enqueue` and
`Render` real-time safe, the same `EventQueue`, 32-frame control blocks
at multiples of 32 engine frames, rendering cut at control boundaries
and at event times, so the output does not depend on the host's block
size, and the same voice-event sink for its account of contacts and
strikes. Its live host is `ResonatorGenerator` (M13, below); it is
played on the touch surface (M14) and by the objects of the
`ScrapeTable` scene (M15), [§2.8](#28-inputs).

| Parameter (`ResonatorParam`) | Range, default | Meaning |
| --- | --- | --- |
| `Tune` | Notes 24 to 96, 45 | The lowest mode's pitch |
| `Shape` | 0 to 2, 0 | 0 a string (whole multiples), 1 a free bar ((β_k/β_1)², 1, 2.757, 5.404, 8.933, ...), 2 a plate (a thin rectangular plate simply supported, sides 1 and 1.3, m² + n²/1.69 sorted). Between whole values each mode's ratio is interpolated in log frequency |
| `Modes` | 4 to 32, 24 | Modes that sound; stepped. A mode beyond the count keeps its frequency and decay and is no longer driven, so it rings out |
| `DecaySeconds` | 0.1 to 20, 3 | The lowest mode's T60 |
| `Damping` | 0 to 1, 0.4 | Mode k's T60 is `DecaySeconds` × ratio_k^(−2 × Damping) (at least 5 ms) |
| `Brightness` | −1 to 1, 0 | The modes' gains, ratio_k^Brightness (±6 dB per octave), normalised so their squares sum to one |
| `Roughness` | 0 to 1, 0.5 | The contacts' noise, from raw (a hiss) to held (coarse) |
| `Hardness` | 0 to 1, 0.6 | A strike's pulse, a Hann window of unit area from 5 ms to 0.2 ms long |
| `Width` | 0 to 1, 0.5 | Modes 1, 3, 5, ... lean left and 2, 4, 6, ... right: the far side's gain is 1 − `Width` |
| `ReverbMix`, `ReverbDecaySeconds` | 0.2; 0.2 to 10 s, 2.5 | The `FdnReverb`, skipped (and cleared) at mix 0 |
| `MasterGainDb` | −60 to 0, −12 | Interpolated across each control block |

Events are `SynthEvent`s, with factories in `ResonatorEvents`:
`ContactOn` (a `NoteOn`: the caller's identifier, position, pressure;
speed starts at 0), `Contact` (a `VoiceParameter` on `ContactParam`
`Speed`, `Pressure` or `Position`, each 0..1, with a ramp as in
[§2.11](#211-modulation-and-note-expressions)), `ContactOff`,
`AllContactsOff`, `Strike` (appended to `SynthEventKind`: position and
strength, at its exact frame), `Set` and `Ramp` on a `ResonatorParam`.

```mermaid
flowchart LR
    C1[Contact: ScrapeExciter<br/>speed, pressure, roughness] -->|"weights 1 × √(1−r_k²) × sin(π k x)"| B
    S1[Strike: Hann pulse<br/>of unit area] -->|"weights 0.25 × sin(π k x)"| B
    B[ModalBank<br/>32 modes, 8 inputs] -->|"gains: Brightness tilt<br/>pans: Width"| RV[FdnReverb]
    RV --> MG[MasterGainDb] --> LIM[PeakLimiter<br/>when on]
```

- **Inputs.** Five contact slots (four contacts touch; the fifth slot
  lets a taken contact fade while its replacement starts) and three
  strike slots feed the bank's eight inputs. A contact or strike at x
  drives mode k with sin(π k x), the string's mode shapes, also used for
  the bar and the plate (an approximation, stated as such). A contact's
  weights also carry √(1 − r_k²) of each mode (r_k its decay per
  sample), so a steady scrape sounds as loud whatever the decay.
- **Weights move per sample.** When a contact's position moves, its
  weights ramp linearly across the control block (`ModalBank.StartRamps`
  and `RampWeight`), reaching their targets on the block's last sample.
  Stepped once per block instead, they differed from the ramped ones by
  −31.6 dB on signal Z6 ([§10.13](#1013-the-scraped-resonator-phase-4-m12)),
  so the ramps stay (`interpolateWeights`, true by default).
- **Contacts.** A fifth contact takes the oldest touching one's place,
  which fades over 5 ms in its own slot (a `Stolen` event names both).
  Released, a contact's pressure fades to 0 over 5 ms (eight control
  blocks) while the body rings on, then the slot is free (`Ended`).
  An event for an identifier that is not active is counted
  (`VoiceEventsUnmatched`) and ignored.
- **Bounded output** (rule 8). With the drives above, four contacts at
  full speed and pressure and a strike every 10 ms peak at 0.80
  (−2.0 dBFS) at the default master gain, at the worst of `Shape`,
  `DecaySeconds` and `Brightness` (bar, 20 s, −1). Twice those drives
  gave 1.59, so they were halved (M12). The limiter is off by default in
  the engine, as in the synth; a host turns it on.
- **State.** For each contact slot a `ContactState` (identifier,
  touching, speed, pressure, position, the peak of its excitation since
  last taken); for each mode its frequency (`ModeFrequency`) and peak
  (`ModePeak`, `TakeModePeaks`); and voice events: `Started` (position,
  pressure), `Released`, `Ended`, `Stolen`, and `Struck` (appended to
  `VoiceEventKind`: identifier −1, slot 5 + strike slot, position,
  strength).

```mermaid
stateDiagram-v2
    [*] --> Touching: ContactOn
    Touching --> Fading: released, or taken by a fifth contact
    Fading --> [*]: after 5 ms (Ended)
    Touching --> Touching: Contact (speed, pressure, position)
```

`OfflineRenderer.RenderResonator` renders an event list as a host
would, as `Render` does for the synth.

**The live host** (M13). `ResonatorGenerator` derives from
`SynthGeneratorBase` ([§2.2](#22-main-types)) and hosts the resonator as
the synth's generator hosts the synth: the same pipe and direct path,
the same safety stage (a non-finite sample resets the engine and is
counted in `nonFiniteResets`), the limiter always on, the same capture
and recorded events, so a live run is compared with
`RenderStereo` of its recorded events. Contacts begin with
`ContactOn` (an identifier at once, as `NoteOn` gives), move by
`StreamContact` (once per frame: each stream ramps over the time since
its own last send, one control block to 50 ms, the first over 0 when
the contact began in the same frame, else 10 ms) or `SetContactAt`,
and end with `ContactOff`; `Strike` and `StrikeAt` land on their frame;
`SetParameter`, `StreamParameter` and `ApplyPatch` as for the synth.
The report's `voicesActive` counts active contacts. Contacts that
touch during an audio reset begin again on the new instance, with their
identifiers and latest values, as the synth's held notes do (phase 7).
The monitor's resonator
section holds the contact slots and each mode's peak over the block and
frequency, written at the end of every block under a version counter;
`ResonatorState` (order −100) reads them once a frame with the band
energies, and raises `ContactStarted`, `ContactReleased`,
`ContactTaken` (a fifth contact took its place), `ContactEnded` and
`Struck` with their engine frames, as `NoteSynthState` does for notes.

### 2.14 The wavetable instrument (phase 5)

Phase 5 ([plan and log](Done/Phase5-WavetableInstrumentAndEnvironments.md),
finished 2026-12-18) built a third instrument, a wavetable synthesizer,
whole: this subsection describes it, milestone by milestone.

**Tables (M2).** A table is 2 to 64 frames, each one cycle of 2048
samples, stored as 11 levels: level k holds the harmonics up to
1024 >> k, so level 0 holds 1024 and level 10 the fundamental alone.
`WavetableBuilder` (Engine, managed) builds every level at import: it
removes DC, takes each frame's spectrum by FFT and writes each level by
the inverse FFT of the spectrum cut at the level's limit. A table of 32
frames takes 2 883 584 bytes (2.75 MiB), every level at full length.

```mermaid
flowchart LR
    R["Recipe (.wavetable, JSON)<br/>generator and values, or a WAV file"]
    I["WavetableImporter (Editor)"]
    A["WavetableAsset<br/>every level in one array"]
    S["WavetableStore (main thread)<br/>a native copy per asset, counted"]
    D["WavetableDescriptor<br/>pointer and frame count"]
    O["WavetableOscillator"]
    R --> I --> A --> S --> D --> O
```

A recipe is a small JSON file: either a generator of
`WavetableGenerators` with its values, frame count and seed, or a WAV
file beside it cut into frames of a given length (any power of two:
longer frames lose what lies above harmonic 1024, shorter ones have
nothing there). The sixteen factory recipes are in
`Unity/Packages/com.sonosthesia.sound/Factory/Wavetables`; the tables themselves are in `Library`, not
in git. Importing a recipe twice gives the same bytes. At run time
`WavetableStore` keeps one native copy per asset, reference counted,
and frees it when the last holder releases it (and every copy before
an assembly reload in the Editor). The instrument's bank of
descriptors, written before any event names them, is M6 to M10's.

**The oscillator (M3).** `WavetableOscillator` (Dsp) keeps a phase in
double precision (in single precision it drifted by 0.026 cent at note
24) and per control block a frequency, a position along the frames, a
warp amount and extra levels, each ramped per sample; phase and
position offsets per sample are added on top. Per sample it warps the
phase, reads the two frames either side of the position at one level,
crossfades them, and in the upper half of each octave crossfades to
the next level, so that a sweep has no step.

- **Which level.** The level coordinate is log2 of the note's top
  harmonic over the limit; the level read is its ceiling. The limit is
  the sample rate less 20 kHz (28 kHz at 48 kHz), not half the sample
  rate: a harmonic between 24 and 28 kHz folds to between 20 and 24 kHz,
  above what is heard, and the tables keep an octave more of their top
  at each pitch. Level 0 is never read (below).
- **The read along the cycle.** Levels 1 to 3 hold harmonics up to a
  quarter, an eighth and a sixteenth of the frame's rate. A four-point
  Hermite read leaves images of those that fold into the band: on
  `Spectral Noise` at note 24, -31 dB at 2.3 kHz. They are read through
  `WavetableKernel`, a 12-tap Kaiser-windowed sinc (beta 8.6, cutoff
  half the frame's rate, about -87 dB from three quarters of it),
  tabulated at 256 fractions and interpolated between them; the levels
  above with Hermite. Level 0 fills the frame's band to its top, so no
  short read of it is clean; at the pitches that would call for it
  (below about 27 Hz) level 1 is read.
- **Warps** remap the phase before the read, each with one amount:
  `Bend` (-1 to 1) reads as p + b (1 - cos 2πp) / 2π, faster in the
  first half and slower in the second (or the reverse), b up to 0.9;
  `Sync` (0 to 1) reads the cycle 1 to 8 times in the period under a
  raised-cosine window that closes at the reset; `Mirror` (0 to 1) reads
  forwards to a point of reflection, which moves from the end to the
  middle, and back to the start; `Squeeze` (0 to 1) reads the cycle in a
  part of the period that shrinks to a tenth, and holds its start for
  the rest, never in fewer than 8 samples (high notes squeeze less);
  `Spectrum` (0 to 1) reads up to six levels higher. Each map's slope
  has no jump, the cycle's join included: Mirror and Squeeze move from
  the straight map to a smooth one (half-cosine speeds) as the amount
  goes from 0 to 0.1, so amount 0 is the plain read, sample for sample.
  A warp speeds the read up, which raises the harmonics: the level
  follows the steepest slope of the warped phase through the cycle,
  with one level of margin under Bend, Mirror and Squeeze, because a
  warp spreads a harmonic past its instantaneous frequency as frequency
  modulation does. Taken at each sample instead, the slope gave worse
  results: for `Mirror` and `Squeeze`, whose slope swings from 0 to its
  peak within a few samples, the switching of levels spread the top
  harmonics; for `Bend` the read aliased 10 to 18 dB above its target
  at note 84 on nine of the sixteen tables. The cost is a level with
  fewer harmonics in the slow part of the cycle.

**Modulators (M4).** `BreakpointEnvelope` (Dsp) has up to eight points,
each a time, a level and a curve (an exponential segment,
(e^(6cu) - 1) / (e^(6c) - 1), straight at 0), with an optional sustain
point and an optional loop between two points; it runs at the control
rate. A note starts from the first point's level, or from the present
value when the envelope is still sounding. A release heads for the
point after the sustain, or after the loop's end. A change of the
point being approached re-aims the segment from the present value,
with no jump. `StepModulator` (Dsp) plays up to sixteen steps at a
free rate or one of sixteen tempo divisions (`SyncDivision`: four bars
to a thirty-second, dotted and triplet), gliding into each step over a
share of it; its position is computed from a count of updates, so it
does not drift. The `Lfo` gained five shapes, appended (ramp up, ramp
down, square, sample-and-hold and smooth random, seeded with
xorshift32); its sine and triangle are unchanged, sample for sample,
and so are the golden renders.

**Filters and shapers (M5)**, each in `Dsp`:

- `CombFilter` is a feedback comb tuned by frequency, read from a
  2048-sample `DelayLine` (down to 23.4 Hz at 48 kHz), with feedback up
  to 0.98 of either sign and a trapezoidal one-pole low-pass in its
  loop. The delay is the period less the one-pole's phase delay at the
  tuned frequency, so the first peak stays in tune whatever the
  damping. The higher peaks are not corrected: with damping at 1.5 kHz
  the fourth is 18 cents sharp. Delay, feedback and damping ramp per
  sample across a block.
- `DriveFilter` is the trapezoidal state variable filter with tanh on
  its driven input (drive 1 to 16, scaled back by its square root) and
  on its band-pass state after each step. The resonance therefore
  compresses, and the filter stays bounded at any Q. The saturator sits
  after the linear step: the loop is not solved with it inside. At
  small levels it is the linear filter.
- `Shaper` has three modes. `Drive` (tanh) and `Fold`
  (sin(π/2 · x)) use first-order antiderivative anti-aliasing, with
  half a sample of delay, and fall back to the shaper at the midpoint
  when two inputs are closer than 1e-2 (1e-4 until phase 7, where the
  quotient's rounding showed at −95 dB). `NextTwice` (phase 7, M6) runs
  the same form at twice the rate, between two half-band filters
  (`HalfBand`, six allpass coefficients in two chains: flat to 22 kHz,
  −75 dB from 28 kHz), with the dry part mixed inside so that both
  shares have the same delay, about two samples. `Crush` holds samples
  and rounds to a bit depth, aliasing on purpose.
- `Biquad` provides the cookbook's low shelf, peak and high shelf for
  the EQ. Its coefficients are computed in double and run in float.
- `NoiseColour` tilts `WhiteNoise` from a one-pole low-pass at 500 Hz
  (−1) to the rest above a one-pole at 4 kHz (+1). Each end is scaled
  to the white noise's power, and each mix by its power computed from
  the ends' correlation with the white noise, so a sweep keeps its
  level within 0.05 dB.

The comb, the drive filter and the EQ add 1e-18 to their input or
their loop, as `StereoDelay` does, so a decaying tail never reaches
denormal range.

**The voice (M6).** `WavetableSynth` (Engine, native memory, `Create`
and `Destroy`) has the shape of `SubtractiveSynth`: `Enqueue` and
`Render` are real-time safe, the same `EventQueue` and voice-event
sink, control blocks of 32 frames cut at event times, nine slots for
eight notes, the oldest note stolen with a 5 ms fade while the new one
starts in the spare slot. The slot and steal logic was **written
again, not shared**: sharing it would have meant changing
`SubtractiveSynth`, whose output must stay bit-identical (plan rule 3),
for no gain in what either instrument does.

```mermaid
flowchart LR
    subgraph part["Each unison part (1 to 4), per sample"]
        O1["Osc 1"] & O2["Osc 2"] & O3["Osc 3"] & N["Noise (colour)"] --> BAL["Balance per source"]
        BAL -- "1 - balance" --> F1["Filter 1"]
        BAL -- "balance" --> F2["Filter 2"]
        F1 -- "x FilterSerial" --> F2
        F1 & F2 --> MIX["g1 y1 + g2 y2"]
        MIX --> PAN["Pan gains (part spread)"]
    end
    subgraph note["Per note, every 32 frames"]
        E4["Envelope 4"] --> AMP["Amplitude: envelope 4 x level<br/>x velocity sensitivity"]
        G["Glide"] --> PITCH["Pitch, bend, detune"]
    end
    AMP --> MIX
    PITCH --> O1 & O2 & O3
    PAN --> SUM["Sum of notes"] --> MG["Master gain"] --> LIM["Limiter (host on)"]
```

- **Parameters.** `WavetableParam` (`WavetableParameters.cs`) holds all
  371 parameters of the plan's §5.8, every group declared at M6 so that
  indices are fixed once: the three oscillators, the modulation
  oscillator, noise and feedback, two filters, two inserts, amplitude,
  four envelopes of eight points, four modulators of sixteen steps,
  eight macros, sixteen routes, voicing, the effects and the EQ. The
  parameters of later milestones (modulation oscillator, feedback and
  inserts, built at M7; envelopes 1 to 3, modulators, macros and
  routes, built at M8; effects and EQ at M9) exist from M6; the
  effects' and the EQ's still do nothing. Choices,
  toggles, counts, times, points and steps are not smoothed; the
  continuous values ramp over 10 ms. Only the smoothed parameters are
  advanced in a block. Envelope 4 drives the amplitude; its points are
  read when a note starts, and again when one of them changes.
- **Sources.** Each oscillator reads a table of the bank (16 slots of
  `WavetableDescriptor`, written by the host before any event names
  them), at a position, with a warp and its amount, at a pitch in
  semitones from the note, with a level and a balance between the two
  filters. With `PhaseRestart` on, part k of n starts at phase k/n;
  off, at a phase drawn from the synth's seed. The noise is
  `NoiseColour`, measured once in `Create` and copied into each part,
  then reseeded.
- **Filters.** Each is one of `Off`, 12 and 24 dB low-pass (the state
  variable filter and the ladder), band-pass, high-pass, notch (the
  SVF's low plus high), comb and drive, with a cutoff, a resonance from
  0 to 1, a key tracking and a level. The resonance maps to Q =
  0.707 · 2^(5.14 r) (0.707 to 25) for the SVF types and the drive
  filter, to r times the ladder's largest feedback, and to the comb's
  feedback (0 to 0.98 after its own clamp); the drive filter's drive is
  2^(4r), so it saturates more as it resonates. The comb is tuned to
  the cutoff and damped at 12 kHz. Key tracking multiplies the cutoff
  by 2^(k (note − 60) / 12), within 20 Hz to 20 kHz. Coefficients are
  computed once per control block and per part, interpolated across the
  block when the cutoff or resonance moves, and held when neither did;
  a type change clears that type's state at the block boundary. The
  SVF and the ladder add 1e-18 to their input, as the comb and the
  drive filter do.
- **Serial and mix.** With serial s and mix m, filter 2 takes its
  balance share plus s · y1, and the output is g1 y1 + g2 y2 with
  g1 = (1 − s) · min(1, 2 − 2m) and g2 = (1 − s) · min(1, 2m) + s. At
  s = 0 the mix keeps both filters at full level in the middle and
  takes each alone at its ends; at s = 1 only filter 2 is heard, after
  filter 1. In the plan this was "a crossfade"; a linear crossfade
  halves each filter in the middle, which is where the factory patches
  sit.
- **Modes.** Poly; mono, where every new note takes the one voice and
  restarts its envelopes; legato, where a note played while another is
  held glides the pitch and keeps the envelopes. Both keep the held
  notes on a stack of eight; releasing the top note returns to the
  note below it, which restarts the envelopes in mono and not in
  legato. A retarget reports `Ended` for the old note and `Started` for
  the new one at the same frame. `GlideSeconds` moves the pitch on a
  straight line in all three modes, from the pitch sounding.
- **Unison.** The voice count is read when a note starts. Part k of n
  is detuned by `UnisonDetuneCents` times the subtractive synth's
  factor 2k/(n−1) − 1, panned by `UnisonSpread` times the same factor
  with the same balance law, and moved along the table by
  `UnisonPositionSpread` times it; the parts sum at 1/√n.
- **The loop.** Per control block the note runs its envelope and
  glide and computes each oscillator's block and each filter's
  coefficients for every part. Per sample, part by part, it reads the
  three oscillators and the noise, runs the two filters and the mix,
  and multiplies by the amplitude, every control value ramped across
  the block. The inner loop works on a copy of the part kept on the
  stack and writes it back after the block: Burst cannot prove that the
  output does not alias the voice's state, and with the copy the loop
  keeps its values in registers. Each slot owns 2 × 4 combs of 4096
  floats, about 1.2 MB for the synth (`MemoryBytes`).
- **Since M8 and M9.** `VoiceParameter` events and note expressions act
  (M8, below); the effects and the EQ run after the notes (M9, below).

**Audio-rate modulation, feedback and inserts (M7).** All three are
inside the per-sample loop of each unison part, so the feedback path is
one sample long and every modulation acts at the sample rate.

- **The modulation oscillator** is a sine per part, at the part's pitch
  plus `ModOscPitch` (±48 semitones) or at `ModOscFixedHz` (0.1 Hz to
  8 kHz). It is kept as a unit vector rotated each sample (four
  multiplications; brought back to length 1 once a block, since the
  rotation's rounding lets it drift), starts at phase 0 with each note,
  and runs only in blocks where one of its four amounts is above 0.
- **Its four amounts**, each with a target, 0 to 1, ramped across the
  block as every other value: ring modulation multiplies the target
  oscillator by 1 − a + a·m, so at 1 the carrier is gone and each
  sideband is half of it; phase modulation adds a·m cycles to the
  target's phase (index 2πa radians; a = 1/2π is index 1); position
  modulation adds 0.5·a·m to the target's position (at 1, the whole
  table around its middle); filter FM multiplies the target filter's
  cutoff by 2^(4·a·m) (±4 octaves at 1).
- **The aliasing they add is held at the source where it can be.**
  Phase modulation raises the target's level by log2(1 + 2πa·f_m / f):
  a harmonic h moves by up to h·2πa·f_m, a factor the table read cannot
  see. Ring modulation shifts every harmonic up by f_m, so it raises the
  target's level by log2(L / (L − f_m)), L the oscillator's harmonic
  limit (28 kHz at 48 kHz). Filter FM and feedback add none of their
  own beyond the filters' and the tanh's; the figures are in §10.18.
- **Filter FM** computes the target filter's coefficients for every
  sample from the block's ramped cutoff and resonance, with a [5/4]
  Padé approximant of the tangent (relative error 6.7e-6 up to 20 kHz
  at 48 kHz, 3.1e-5 at 44.1 kHz) in place of `math.tan`. The comb is
  modulated through its delay (divided by the same factor); its loop
  filter's phase delay is not recomputed, so a modulated comb is in
  tune at the centre only.
- **Feedback** takes the filters' mix of the previous sample (after an
  insert placed after the filters), passes it through the inserts
  placed in the feedback, multiplies it by `FeedbackAmount` and through
  a tanh, and adds it to the two filters' inputs by `FeedbackBalance`,
  as one more source. The tanh bounds what the loop adds to 1 a
  sample; the filters can still raise it (below).
- **Two inserts**, each a type (`Drive`, `Fold`, `Crush`: the M5
  `Shaper`), a place (before the filters, on both filter inputs, each
  with its own state; after filter 1, before it feeds filter 2; after
  the filters; in the feedback), an amount and a mix. Drive and Fold
  take a drive of 2^(5·amount), 1 to 32; Crush keeps one sample in
  2^(5·amount) and 16 − 14·amount bits. An insert fades in over its
  first tenth of amount, as the warps do (M3), so amount 0 is no
  insert, sample for sample, and a move from 0 has no jump. Two inserts
  at one place run in order, 1 then 2. A change of type clears the
  insert's state. Before the filters and after them, Drive and Fold run
  at twice the rate (phase 7, M6), which delays the whole signal by
  about two samples, and a feedback loop with it. After filter 1 the
  path beside it would be left two samples ahead, and what returns in the
  feedback is saturated again at the plain rate, so there they keep it:
  half a sample of delay, and a partial mix with the undelayed input
  dips by up to 2 dB at 20 kHz.
- **Nothing that is off costs or changes anything.** An amount at 0 at
  both ends of a block skips its code: the plain voice's output did not
  change by one bit (the golden hash of M6 held before the sequence was
  extended).
- **The bound** (plan §5.6): eight notes from 24 to 96 at full velocity,
  unison 4, both filters of each type at full resonance, feedback 1,
  both inserts at full drive, every modulation amount at 1, three warps
  at full amount and the noise, on each of the sixteen tables. Every
  sample is finite; with the limiter the peak stays at −1 dBFS; without
  it the peak reached 31.6 dBFS on two combs in series (§10.18): the
  tanh bounds what the feedback adds, not the filters' own gain (a comb
  at feedback 0.98 rises by up to 34 dB at its peaks).

**Modulation (M8).** The note owns four envelopes, four modulators
restarted with it, its glide, two expressions and its offsets; the
synth owns four free-running modulators, the mod wheel and eight
macros. Once a control block (32 frames) each note sums sixteen routes,
adds its offsets, and every destination ramps across the block to the
result, as every value of the voice does (plan rule 5).

```mermaid
flowchart LR
    subgraph synth["WavetableSynth, every 32 frames"]
        FM["Free modulators 1 to 4<br/>(trigger Free)"] & W["Mod wheel"] & MA["Macros 1 to 8"] --> GS["Shared sources"]
    end
    subgraph note["WavetableVoice, every 32 frames"]
        OFF["Offsets: advance their ramps"]
        S["Velocity, Key, Random,<br/>Envelopes 1 to 4, own modulators,<br/>Note X and Y"]
        R["16 routes: amount x source x scale,<br/>summed per destination"]
        U["x unit of the destination<br/>+ the note's offset"]
        M["_mod: 38 destinations, real units"]
        A["Added to the parameters where they act,<br/>clamped to their ranges"]
        OFF --> U
        S --> R --> U --> M --> A
    end
    GS --> R
    M -- "Modulator rates,<br/>at the next update" --> S
```

- **Sources** (`WavetableSource`, 23 with None): velocity; key,
  (pitch − 60)/60 after glide; a random value in −1..1 fixed for the
  note, hashed from the slot's start-phase stream and the note's
  identifier without drawing from it, so a patch with no route draws
  the same start phases as before M8; envelopes 1 to 4 (4 is the
  amplitude's); modulators 1 to 4; the note's X and Y (−1..1, a 20 ms
  glide, as the subtractive synth's); the mod wheel; macros 1 to 8.
  Envelopes 1 to 3 are gated with the note, released with it, and
  reread when a point changes, as envelope 4 is.
- **Modulators** (`WavetableModulator`): an LFO (the seven shapes of
  `Lfo`) or a step sequence of up to sixteen steps with glide, at a
  rate in hertz or, when synced, a division of `Tempo`. Trigger Note:
  the voice runs its own copy, restarted (phase 0, seeded from the
  slot) when the note starts and when a mono note restarts the
  envelopes. Trigger Free: the synth runs one copy, every update
  whether a note sounds or not, and every note reads its value. A step
  sequence's rate is set only when it changes, since setting it rebases
  the position (M4).
- **Routes**: `RouteNSource`, `RouteNScale`, `RouteNDestination`,
  `RouteNAmount` (−1 to 1, smoothed), sixteen of them, parameters like
  any other. A route adds amount × source × scale (a scale of None is
  1) to its destination; routes to one destination add. A route whose
  source, destination or amount is none or 0 is skipped.
- **Destinations and their units** (`WavetableModulation.Unit`), and
  the limits a per-voice offset is clamped to when it is sent
  (`OffsetLimits`), both in the destination's real unit:

  | Destinations | A whole amount is | Offset limits | Where it acts |
  | --- | --- | --- | --- |
  | `Pitch` (all oscillators and the modulation oscillator) | 24 semitones | ±96 | Added to the note's pitch after bend |
  | `Osc1Pitch` to `Osc3Pitch`, `ModOscPitch` | 24 semitones | ±48 | Added to that oscillator's pitch |
  | `Position` (all), `Osc1Position` to `Osc3Position` | The whole table | ±1 | Added to the position, clamped to 0..1 by the oscillator |
  | `Osc1Warp` to `Osc3Warp` | The whole amount | ±2 | Added to the warp amount, clamped by the oscillator |
  | `Osc1Level` to `Osc3Level`, `NoiseLevel` | The parameter's range | ±1 | Clamped to 0..1 |
  | `NoiseColour` | 1 | ±2 | Clamped to −1..1 |
  | `RingAmount`, `PhaseAmount`, `PositionAmount`, `FilterFmAmount`, `FeedbackAmount`, `Insert1Amount`, `Insert2Amount` | The parameter's range | ±1 | Clamped to 0..1; a routed amount turns its code on |
  | `Cutoff` (both filters), `Filter1Cutoff`, `Filter2Cutoff` | 8 octaves | ±10 | Octaves after key tracking, clamped to 20 Hz to 20 kHz |
  | `Filter1Resonance`, `Filter2Resonance`, `FilterSerial`, `FilterMix` | The parameter's range | ±1 | Clamped to 0..1 |
  | `Level` | 1 | ±1 | Amplitude × max(0, 1 + m) |
  | `Pan` | 1 | ±2 | Clamped to −1..1 |
  | `UnisonDetune` | 50 cents | ±50 | Clamped to 0..100 cents |
  | `Modulator1Rate` to `Modulator4Rate` | 4 octaves | ±8 | Rate × 2^m, at the next update |

- **No modulation, no change.** A destination with no route and no
  offset adds 0 where it acts, and a cutoff is multiplied by 2^m only
  when m is not 0, so the voice's output did not change by one bit
  (the golden hash of M7 held with the M8 code in, before the sequence
  was extended).
- **Per-voice offsets** follow phase 4's rules ([§2.11](#211-modulation-and-note-expressions)):
  `VoiceParameter` events name a destination by its index and carry a
  value in its real unit and a ramp in frames, rounded up to whole
  control blocks; an offset is zero when a note starts, in force from
  the first update when sent with the note at ramp 0, kept through the
  release, kept for a note waiting for a stolen slot (with its
  expressions), and counted when no note matches. Another note taking
  the slot (a mono retarget) starts with none.
- **A modulator's rate** is modulated in octaves. A note-triggered
  modulator takes the sum of its note's routes; a free one only the
  routes whose source and scale are shared (the mod wheel, the macros,
  the free modulators), since one copy serves every note. Either takes
  it at the next update, a delay of one control block.
- **The published position.** `VoiceState` gained one field, appended:
  `position`, oscillator 1's table position after the control-rate
  modulation (its parameter, `Position` and `Osc1Position`), clamped to
  0..1; position modulation at audio rate and the unison spread are
  not in it. The subtractive synth and the resonator publish 0.
  `cutoffHz` is filter 1's after modulation, `soundingPitch` the pitch
  with bend and `Pitch` modulation, `level` the amplitude with `Level`
  modulation.
- **A silent oscillator keeps time.** An oscillator whose level is 0 at
  both ends of a block is not read (M6); since M8 its phase still
  advances (`WavetableOscillator.Skip`, the block's increments summed at
  once). Before, a level modulated to 0 and back returned with the
  oscillator shifted against the others; on signal Z9 that showed as a
  stream 3.7 dB above its floor at a lag of 16 frames.

**Effects and the EQ (M9).** After the notes, before the master gain
and the limiter, the instrument runs the subtractive synth's chorus,
delay and reverb with the same parameters and the same gates, then a
three-band EQ:

- **The chain is written again**, not shared: the subtractive synth's
  effects live in its own struct, and moving them out would touch an
  instrument whose golden is fixed. The wavetable synth holds its own
  `StereoChorus`, `StereoDelay` and `FdnReverb` over one block of effect
  memory, and the same `EffectGate` logic: an effect switched on fades
  in over 20 ms (`SubtractiveSynth.EffectFadeSeconds`) from a cleared
  state, and one switched off fades out and then stops running. With
  every gate closed the output equals the instrument without the chain,
  sample for sample (M8's golden holds with the effects off).
- **The EQ** (`WavetableEq`) is a low shelf at 200 Hz, a peak at
  `EqMidHz` with Q 0.7, and a high shelf at 4 kHz, each ±18 dB, as RBJ
  biquads per channel in that order. It is gated like the effects, so
  switching it on or off does not click; its coefficients are recomputed
  once per control block, and only for the bands whose settings moved.
  At 0 dB on every band it is transparent (difference 0). The corners
  and the Q were chosen at M9; the plan named only the three bands.
- `EffectActive(effect)` (0 chorus, 1 delay, 2 reverb, 3 EQ) says
  whether an effect still runs, for tests.

**A table chosen while notes sound (M10).** When an oscillator's table
changes, the oscillator reads both the old and the new table for one
control block (32 frames) and crossfades linearly from the old read to
the new, with the same phase, position and level; from the next block
it reads the new table alone (`WavetableOscillator.Crossfading` says
whether a block fades). The first block after a reset takes its table
at once, and choosing the same table again starts no fade. The step
between two samples across a change is then bounded by the steady
signals' own steps plus their largest difference divided by 32; an
abrupt change could jump by the whole difference. The golden render,
which chooses no table while a note sounds, did not change. The bank
holds every table ever chosen by its instance, so the old table's
memory stays valid for the fade. The host that plays the instrument
is in [§2.2](#22-main-types).

The figures are in [§10.14](#1014-the-wavetable-oscillator-phase-5-m3)
(the aliasing table by table, the choice of read, the cost),
[§10.15](#1015-modulators-filters-and-shapers-phase-5-m4-and-m5),
[§10.17](#1017-the-wavetable-voice-phase-5-m6),
[§10.18](#1018-audio-rate-modulation-feedback-and-inserts-phase-5-m7),
[§10.19](#1019-the-wavetable-instruments-modulation-phase-5-m8),
[§10.20](#1020-the-wavetable-instruments-effects-and-cost-phase-5-m9) and
[§10.21](#1021-the-wavetable-instruments-host-phase-5-m10).

### 2.15 The environment kit (phase 5)

Phase 5's environments (its plan's §5.14) are scenes of sources placed
in space and played by physics. Since M16 they share a kit of scene
scripts in `Assets/Scenes/Sound/Demos` (`Sonosthesia.Sound.Demos`), not
in a package: nothing in it is an engine part, and it may use the
Input System and the UI package as the demo scenes do.

```mermaid
flowchart LR
    PH["Bodies, joints, forces<br/>(FixedUpdate)"] --> DR["Scene drivers (Update):<br/>per-voice streams, timed strikes"]
    DIR["EnvironmentDirector:<br/>mood, energy"] -- "values" --> PH
    DIR -- "patches, macros" --> EM
    DR --> EM["SoundEmitter x N:<br/>a generator on a positioned AudioSource"]
    EM --> SP["Unity: distance, panning"] --> L["AudioListener on the ListenerRig"]
    EM -- "SoundSend, as heard" --> BUS["SoundBus: one reverb"] --> OUT["The output"]
    L --> OUT
    DIR -- "its decay, its damping" --> BUS
    EM -- "peaks" --> VIS["Visuals, EnvironmentBand"]
    BAND["EnvironmentBand:<br/>moods, energy, pointers"] --> DIR
    BAND --> L
```

- **`SoundEmitter`**: a generator (any `SynthGeneratorBase`) on its
  `AudioSource`, with a **role** (the name a mood gives patches by). It
  sets the source as spike 2 measured it
  ([§10.16](#1016-instances-and-positioned-generators-phase-5-m1)):
  spatial blend 1, logarithmic roll-off from `minDistance` (1 m) to
  `maxDistance` (200 m), Doppler 0 (a generator's output is not
  resampled, so Doppler would do nothing), spread 0. Each frame it reads
  the generator's peaks into a held `Peak` (released over 0.12 s), the
  frame's left and right peaks and the samples clamped, for the visuals
  and the band. `TryParameter`, `StreamParameter` and
  `GetParameterTarget` reach the parameters of whichever instrument it
  holds by their identifiers, so the director need not know which. It
  runs before the scene scripts (execution order −50). The fallback of
  the plan's §5.1 (a source's own gain and balance) was not needed and
  is not built.
- **`ListenerRig`**: the camera and the `AudioListener` on a slow
  ellipse round the scene's centre (radii 7 and 5 m, 2 m high, one turn
  in 150 s), looking at it. `Look` turns the view (yaw and pitch
  offsets; pitch held within ±50°) and `Move` moves it on the ground
  relative to the view (W, A, S, D or the arrows through the Input
  System, 2.5 m/s; within 15 m of the path). After ten seconds with no
  look or move, both offsets decay with a 1.5 s time constant, so the
  rig eases back onto its path, which kept turning meanwhile.
- **`EnvironmentDirector`**: the scene's **moods** (`EnvironmentMood`:
  a name; a patch per role; named values, each a range over energy;
  macros, each a role, a macro and a range over energy; a scale, as a
  root and degrees; a palette) and its **energy**. `SetMood` applies
  each role's patch with `ApplyPatch` (sounding notes carry on; a patch
  is parsed once and cached) and binds the mood's macros; `Value` and
  `Colour` ease from the mood left to the new one over two seconds
  (smoothstep). Energy is the band's slider, 0 to 1; left alone it
  breathes ±0.06 round its setting over 40 s, and the energy applied
  (`EffectiveEnergy`) is clamped to 0..1. Every frame the director
  streams each bound macro at its range's value for that energy. Only
  macros are bound, since a macro's range is what the patch was checked
  over: a mood that names another parameter (a master gain, say) is
  reported in `Problems`, logged once, and left out. This is how rule 6
  of the plan holds, energy cannot raise a scene past its patches at
  full macros.
- **One reverb for the scene** (`EnvironmentReverb`, since phase 8, M17;
  [§2.19](#219-modules-effects-on-any-source-and-a-shared-bus-phase-8)). Until then every
  patch ran its own, so each source stood in a room of its own, in mono, at
  its own place. Now an environment has one `SoundBus` with a reverb in it,
  and each emitter a `SoundSend`. The factory patches are not edited, since
  other scenes play them: the director applies a copy without its reverb. A
  patch's reverb gives `dry · (1 − mix) + reverb(dry) · mix`. The copy keeps
  the first part, its master gain lowered by `1 − mix` (up to 3.7 dB at a mix
  of 0.35), and the emitter sends `mix / (1 − mix)` of what is heard, which
  makes the second. Offline the two add up to the patch as it was
  (`EnvironmentReverbTests`, within a thousandth of its peak); in the scene
  the difference is that the reverb is stereo and around the listener. A patch
  with no reverb sends nothing. The sends add nothing with distance
  (`farLevelDb` 0), so that the patches' balance is kept. The reverb's decay
  and damping are values of the mood (`Reverb Decay`, `Reverb Damping`) and
  ease with its others. Choruses and delays stay in the patches.
- **`EnvironmentBand`** (`EnvironmentBand.uxml` on a desktop,
  `EnvironmentBandCompact.uxml` on a phone, chosen by
  `SynthLayoutChooser`): the Scenes button, the scene's name, the mood
  walker, the energy slider, a lamp per emitter (lit by its peak) and a
  meter of the loudest emitter's peaks, with the count of samples
  clamped. Under the band a stage covers the screen and takes pointers:
  a pointer goes first to the scene's handler (`IEnvironmentTouch`,
  given a ray from the camera), which takes it or not; the first pointer
  it does not take turns the view (0.15° per panel unit) and a second
  moves the rig (2 cm per unit). On a phone (`env-band--compact`, one
  unit 1/96 inch) the band is 34 units high, every target 34 units
  (9 mm), the title hidden beside the Scenes button and the caption
  dropped. `VoiceSwarm` and `ScrapeTable` use the same phone frame for
  their own bands (`VoiceSwarmBandCompact.uxml`,
  `ScrapeTableBandCompact.uxml`), so `SceneMenu.backOpens`, the stopgap
  of phase 4 for their 2.5 mm Scenes button, is no longer set in any
  scene ([§2.12](#212-the-android-build)).
- **`ResonatorStrikeBound`**: a resonator struck at a mode's own period
  builds up past full scale, more the longer it rings
  ([§10.24](#1024-the-resonators-periodic-bound-phase-5-m16)). A scene
  that repeats strikes multiplies their strength by
  `Scale(decay, master)` = min(1, 1.2 s / decay), lowered further when
  the master gain is above the −12 dB it was measured at. It is applied
  in the scene's mapping, not in the engine. `SoundEmitter.StrikeScale` gives
  it for the master gain the patch asks for: what is taken from that gain with
  the reverb must not make the strikes stronger.
- **Timing**, as in `ScrapeTable` ([§9.4](#94-rate-mismatch), physics
  contacts):
  physics events are stamped from their physics step and sent from
  `Update`; streams are sent once a frame from `Update`.

**Tests.** `EnvironmentChecks` holds what every environment's scene test
checks: every emitter reports audio blocks and keeps reporting; nothing
late, dropped or non-finite; one emitter of each instrument restarted
with capture and recording on (the scene's scripts paused meanwhile)
sounds live as the offline render of the events it was sent, on both
channels. `EnvironmentKitTests` checks the kit itself in an empty
scene, and `ResonatorPeriodicBoundTests` the bound
([Demos](Demos.md) §16).

### 2.16 The environments (phase 5)

Scenes made with the kit ([Demos](Demos.md) §12). Their builders are
in `Assets/Editor/SoundSceneBuilders.Environments.cs`, a part of the
sound scenes' builder class; their scripts are in
`Assets/Scenes/Sound/Demos`.

**`Drift`** (M17). Five lanterns (`DriftLantern`) and a chime of six
rods (`ChimeRod`) round a clapper, run by `Drift`:

- **The water is a function, not a mesh.** `Drift.Swell(x, z, t, a)`,
  three slow sines, gives the water's height anywhere; `FixedUpdate`
  pushes each lantern towards it (weight held up, a damped spring to
  the swell 0.1 m above it, a current turning round the pool, drag, the
  pool's edge), so the lanterns ride it without Unity's buoyancy or a
  moving mesh. The plane drawn under them is flat.
- **The lanterns' mapping** is a value type, `DriftMapping`, whose
  functions turn a lantern's height, speed, nearest neighbour and the
  water's height under it into the four offsets it streams each frame
  on its voice (`Position`, `Cutoff`, `PhaseAmount`, `Level`). The
  ranges are its fields, for the owner to tune ([Demos](Demos.md)
  §12.1 lists them). Each lantern holds one note, replaced every 20 to
  40 s at a degree of the mood's scale between two the mood names.
- **The chime is joints and contacts.** Each rod is a capsule on a
  `ConfigurableJoint` hung from the frame (swing limited to 35°, no
  twist), the clapper a sphere on a joint below the frame; the wind is
  a force with gusts from smooth noise on the clapper and, 8 % of it,
  on each rod. A new contact (`OnCollisionEnter`, or the first
  `OnCollisionStay` with an impulse when the entering step reported
  none) becomes a strike at the contact's place along the rod, with a
  strength from the impulse (none under 0.004 N·s, full at 0.08 N·s),
  times the periodic bound's factor (§2.15).
- **`StepStrikes`** holds the strikes found during the physics steps
  of a frame, each stamped with its step's time, and sends them from
  `Update` at `FrameAfter(step time − previous frame's time)`, as
  `ScrapeTable` does ([§9.4](#94-rate-mismatch)). It keeps the last 256
  sent, with the frame each was sent for, for the tests and for
  `ChimeRod`, which records the frame of each `Struck` event the
  resonator publishes and flashes then.
- **Back from the sound.** A lantern's glow is its voice's peak (from
  `ReadVoices`), coloured between the mood's first two colours by the
  voice's published table position; a rod's glow is the sum of its
  modes' levels (`ReadModes`) and its flash.
- **Night with bloom.** The camera renders URP post-processing with a
  bloom profile written by the builder; the sky is none and the
  reflections are off (the default sky lit the water grey).

**`Orbits`** (M18). Eight bodies (`OrbitBody`, rigid bodies frozen to a
horizontal plane, no Unity gravity) round two attractors that go slowly
round the centre, two impact resonators (`OrbitImpact`), run by
`Orbits`:

- **Orbits held, not free.** Every physics step each body gets: the
  softened pull of its home attractor (the bodies take the two in
  turn), and 0.3 of the other's; a spring towards its own ring round its
  home, at the mood's radius times 0.6 to 1.4 across the four bodies of
  a home; a governor that draws its velocity, at 1.2 per second, to a
  circular motion round its home at the speed that attractor's pull
  gives there, times the mood's factor, in one direction for all, plus
  the home's own velocity; a stiff core (100 × the attraction per metre,
  inside 0.5 m) that pushes it out of any attractor; and the bound
  (7 m). Energy raises the attraction and narrows the rings, so the
  bodies circle tighter and faster and pass close. Free motion under the
  attractors' pull was tried first and did not hold (M18, three
  models): with a pull towards the mood's speed and radius round the
  centre, the bodies fell onto the attractors and stayed (distances
  0.14 to 0.44 m, 49 collisions in 30 s at energy 0.5); with rings round
  the nearer attractor and the full pull of both, bodies whose ring
  reached the other attractor came to rest in clumps at its core, and a
  body nearly at rest flipped its direction of travel each step, the
  governor's two pulls cancelling. Homes, a weaker other pull and one
  direction fixed all three; a dragged attractor now takes its bodies
  with it, as the touch means.
- **The mapping** is a value type, `OrbitsMapping`, as in `Drift`: the
  distance to the home attractor to `Pitch` (log scale, ±7 semitones
  between 0.4 and 5 m), the speed to `Position` and `Cutoff`, the
  acceleration to `Level` (down to half at rest; never above the
  patch's own, rule 6) and `Osc1Warp`, the nearest body to
  `PhaseAmount`, and that body's pitch, as last sent, to `ModOscPitch`.
  A mood value, `steps`, blends the pitch between the free glissando and
  the nearest note of the scale.
- **Impacts** are `Drift`'s `StepStrikes`: a collision between two
  bodies (the lower index reports it) gives a strike on the next of the
  two resonators, whose emitter moves to the contact in `Update`,
  before the strikes are sent.
- **One tempo per mood.** A mood with a tempo (Clockwork, 96 BPM) sets
  every body's `Tempo`, syncs its step modulator and sets the division
  to sixteenths, over what the patch holds, so the bodies' steps tick
  together.

**`Storm`** (M19). Six electrodes (`StormElectrode`), a pool of four arcs
(`StormArc`, each a wavetable emitter and a line), the hum, three
hanging plates and the floor (`StormPlate`, resonator emitters) and
twelve balls (`StormBall`, rigid bodies), run by `Storm`:

- **Charge is a number per electrode**, not a field. Each gathers the
  mood's rate times a slow wander (±60 % from Perlin noise, its own
  phase), or 1.5 a second while held; it keeps charging while it arcs,
  so the four emitters can all be busy. The rate crosses the mood's
  range as the energy squared (`rateCurve`): with a linear rate the
  director's breath (±0.06 round the setting) alone gave an arc every 3
  to 4 s at energy 0, not the "rare small spark" asked; squared, about
  one in 18 s. When nothing waits, the pair of opposite polarity whose
  charges sum highest past the mood's threshold discharges (for two
  opposite charges their sum is the difference of potential the plan
  names), with a current of that sum (1 at `fullCurrent`).
- **Discharges are requests.** `Discharge(a, b, current)` queues one
  (refused if the pair already arcs or waits, or eight wait); each
  `Update` serves the queue to free arcs, oldest first. An arc starts
  its note with `NoteOnAt` at the frame's `StreamFrame` and ends it with
  `NoteOffAt` the same way, from `Update`, so start and release are the
  frames the instrument publishes (the test reads `NoteSynthState`'s
  `VoiceStarted` and `VoiceReleased`). The note's degree is
  `(a + 2b) mod 7 − 2` of the mood's scale, so each pair has its own
  (with `a + b`, five of the nine pairs fell on one note).
- **The mapping** is a value type, `StormMapping`: length to `Pitch`
  (linear, +7 semitones at 2 m to −7 at 6 m), jitter (the mean distance
  the path's points moved since the last frame) to `Position` and
  `Osc1Warp`, current (decaying as e^(−3t/duration)) to `Level`
  (−0.6 to 0, never above the patch), `Insert1Amount` and
  `FeedbackAmount`; a mood value `steps` blends the pitch to the scale,
  and a tempo (Coil) syncs the arcs' step modulators as in `Orbits`.
- **The throw is not an explosion force.** `AddExplosionForce` at the
  arc's ends, tips 1.4 to 2 m above the floor, pushed the balls under
  them down into the floor: in a 40 s probe at energy 1 no ball rose
  above its resting 0.1 m. Each ball is now given an impulse away from
  the point under each end, with an equal upward part, falling off
  linearly to 4.5 m. The floor is dished (a pull toward the centre of
  0.12 of the ball's weight at the rim), so the balls gather between
  the electrodes rather than at the rim, where no throw reached them;
  and the hanging plates stand in front of electrodes 0, 2 and 4, on
  the lines along which the opposite electrodes throw (between the
  electrodes, they were struck 0 to 4 times in 40 s at energy 1; in
  front of them, 10 to 20).
- **Strikes** are `Drift`'s `StepStrikes`: the first step of a touch
  with an impulse of at least 0.15 N·s (resting balls gave 0.06 to
  0.1), at most one per ball in 0.1 s (a landing's small bounces do not
  strike); a ball on the floor past 0.06 s holds a scrape contact on
  the floor's resonator (at most its four), streamed with its speed,
  load and distance from the centre, as in `ScrapeTable`.
- **Back from the sound.** An arc's width and brightness follow its
  voice's peak, an electrode's glow its charge and one of the hum's
  band energies (`NoteSynthState` with bands on), a plate's flash its
  `Struck` events; the floor shows a tenth of its flash, as it is
  struck many times a second and fills the view.

**Events sent outside a frame's streams use a fresh frame** (found at
M18, and ended at its cause in phase 7: `StreamFrame` now follows a pause,
[§2.3](#23-from-a-key-press-to-sound)). `StreamFrame` is worked out at its first use in a frame and kept,
so a frame's streams share one time. A note-off sent later in the same
frame, from a coroutine or `OnDisable` (a test changing the mood, the
kit's capture disabling the scene), was stamped with that frame and
arrived late by the time it reached the engine: one late event per
body each time, with the machine unlocked as well as locked (which path
the bodies were on was not checked; the direct path's lead is 8 ms).
`Orbits` (on a mood change
and when disabled, and its direct strike) and `Drift` (when disabled)
now use `NoteOff` and `Strike`, which schedule at the frame of the
moment they are called.

**Emission written through property blocks needs the GI flag** (found
at M17). URP checks a material when it is loaded and keeps `_EMISSION`
on only when its global illumination flags hold
`RealtimeDirectEmission`. The sound builders set the flags to `None`,
so the keyword was dropped at the next load and the glow the scenes
write through property blocks never showed: in `Drift`, and, since
phase 4, in `VoiceSwarm` and `ScrapeTable` too. `EnsureMaterial` now
sets the realtime flags, as the Control Channels builders do; the
three scenes were rebuilt.

**A patch is more events than the queue held** (found at M16). A mood
change applies a patch to every emitter while its notes sound.
`ApplyPatch` sets every persisted parameter at one frame, the latency
ahead: 371 events for the wavetable instrument (80 for the subtractive
synth, 12 for the resonator). Each instance's `EventQueue` held 256
events until they were due, so the last 115 parameters of a wavetable
patch were dropped and counted; the patch was applied in part. The
mood test found it (114 dropped, the capture differing from its offline
render from the mood change on). It happened as well wherever a
wavetable patch was chosen while the instrument played (the preset
walker of `WavetablePlay` and `TouchSurface`), unseen because those
scenes' tests apply patches before playing. The queue now holds 1024
events (`EventQueue.Capacity`), the size of the direct link's ring;
the goldens are unchanged, as no offline render reached 256 queued
events. The same patch met the same number once more, one step earlier:
the audio thread took at most 256 events a block from the ring, so the
last 113 waited for the next block, and were late whenever the first
ones had arrived with less than a block to spare. That was the cause of
the late events of `Orbits`, taken for a slow frame until phase 7 (M3).
A block now takes the whole ring (`APatchAppliedLiveIsNotLate`: 122
events late of twelve patches before, none since).

**The moods measured (M21).** Thirty seconds of each environment's mix
per mood, at energy 0 and 1, described as the factory patches are
([§10.23](#1023-the-factory-sets-phase-5-m14)) and held to a band:
`Orbits` holds Tidal and Clockwork Flowing and Ember Charged at energy
1; `Storm` is Charged in every mood at energy 1 (centroid 4.1 to
5.7 kHz), though Static plays Flowing patches; `Drift` is outside the
Calm band in every mood (Dusk and Glass centroid 2.4 to 3.3 kHz, Deep
roughness 0.04 to 0.08). A scene's band is not its patches': Drift's
lanterns play an octave or two above the chord their pads were
measured on, its Deep lanterns are five bass notes re-struck with a
6 ms attack, and the beating of lanterns that drift together is
roughness by design. Since phase 7 the scene has a band
of its own: a centroid of at most 3,600 Hz and a roughness of at most
0.10.

**On one reverb (phase 8, M17).** The scenes measured again in the same way
keep their centroid, roughness and peak; the mix is wider, since the reverb is
stereo now. Placed by Unity's panning, no patch changes its level by more than
0.5 dB. The bus takes 10 to 11 µs a block with nine to eleven senders, and a
mood whose patches all had a reverb costs 50 to 60 µs a block less. In a Mac
player at energy 1 (12 seconds each), a whole scene takes 257 (`Storm`) to 317
(`Drift`) µs a block, 4.8 to 5.9 % of it, and the bus 8.

### 2.17 Per-note shape and direct control (phase 6)

Phase 6 was built and finished on 2026-12-19
([plan and log](Done/Phase6-PerNoteShapeAndDirectControl.md)); its
defaults (D1 to D15 of the plan, as corrected in its §9.1) were
confirmed by the owner at its play checkpoint. Before it, an envelope belonged to the patch: two
notes of one patch always rose and fell the same way. Now each note
can carry the shape of its own envelopes, hold its own value of a
destination in place of the patch's, and be streamed without the
interval of delay.

**Stage factors.** Every envelope of a note has six factors, zero
meaning "as the patch":

| Factor | Unit | What it does |
| --- | --- | --- |
| Attack, Decay, Release | octaves, clamped to ±6 | The stage's segment times are multiplied by 2^x |
| Attack curve, Release curve | a bend, clamped to ±2 | Added to the curve of each segment of the stage; the sum clamped to ±1 |
| Peak | −1..1 | Envelopes 1 to 3 of the wavetable instrument and the subtractive filter envelope: their output is multiplied by max(0, 1 + v). The amplitude envelopes (wavetable envelope 4, subtractive amp): **added to `Level`**, so that no factor raises a note above what `Level` allows |

The stages of a breakpoint envelope of up to eight points (D2): the
**attack** is the first segment after a gate on; the **release** is
every segment after a gate off that has somewhere to go (after the
sustain point, or after the loop's end); the **decay** is everything
else, the segments of a loop included. A one-shot envelope (no
sustain, no loop) has no release: the gate off changes nothing on it,
and all after its attack is decay. On the factory patches this cut
is the one heard ([§10.25](#1025-stage-factors-absolute-values-and-predicted-streams-phase-6-m1)).
The subtractive synth's `AdsrEnvelope` has no curve, so it takes the
times and the peak and no bend (D8: 8 factors, not 12).

```mermaid
flowchart LR
    P[Patch: the envelope's points] --> E
    O[Per-voice offsets and absolute values] --> F
    R[Routes or slots to a factor] --> F
    F[The note's factors, worked out<br/>before its envelopes advance] --> E
    E[The note's envelope:<br/>time x 2^x, curve + bend] --> V[The voice:<br/>peak on the envelope's output,<br/>or added to Level]
```

- **Where they live.** `BreakpointEnvelope.SetStageFactors(attack,
  decay, release, attackBend, releaseBend)` and `ClearStageFactors`
  (`Reset` calls it); the envelope reads the patch's points through
  them (`EffectiveTime`, `EffectiveCurve`) and tags each segment with
  its `EnvelopeSegmentStage`. `AdsrEnvelope.SetTimeScales(attack,
  decay, release)`. The patch's points are never copied or changed,
  and a factor never bumps the shared version that makes every voice
  read its envelopes again (D7): only the addressed note changes.
- **Addressed as destinations** (D4). The wavetable instrument's 24
  (`Env1Attack` to `Env4Peak`, after the 38 of phase 5:
  `WavetableParameters.StageDestination(envelope, factor)`), the
  subtractive synth's 8 (`AmpAttack`, `AmpDecay`, `AmpRelease`,
  `AmpPeak`, `FilterAttack` ... `FilterPeak`, after its 10). A per-voice
  offset reaches them with the calls of [§2.11](#211-modulation-and-note-expressions),
  and so does a route or a slot: one whole amount is 6 octaves for a
  time and 1 for a bend or a peak, so velocity to `Env4Attack` at
  amount 1/6 adds `velocity` octaves to the attack.
- **When they are worked out.** At each control update, in a pass
  **before** the envelopes advance, so that a factor sent with the note
  (an offset at the note-on's frame, ramp 0) is in force from the first
  sample. That pass reads this update's velocity, key, random value,
  shared sources (macros, wheel, free modulators) and LFO 1, and the
  previous update's envelopes, note-triggered modulators, note X and Y
  and LFO 2: a route from an envelope to a factor of another is one
  update (0.67 ms) late. The per-voice offsets are advanced at the top
  of the update for the same reason; the arithmetic of everything else
  is unchanged. With no factor routed, offset or absolute, the pass
  returns at once: a note that nobody addresses renders bit for bit as
  before (the golden renders hold), at the cost it had
  ([§10.25](#1025-stage-factors-absolute-values-and-predicted-streams-phase-6-m1)).
  On the subtractive synth the synth finds once per control block
  whether any slot reaches a factor, so its voices do not each look.
- **A change while the note sounds** (D6). A time factor that changes
  in the middle of a segment keeps the value's place along the
  segment's curve (the elapsed and the whole length are both
  rescaled), so the value goes on from where it was and only its speed
  changes. A bend changed in the middle re-aims the rest of the segment
  from the present value with the new curve, as a change of the patch
  always did: no jump in the value, a kink in its slope. The ADSR
  re-enters its stage from the present value over the rescaled
  remaining time. A release factor sent during the release lengthens or
  shortens what is left. `ReleaseSeconds`, which the host uses to keep a
  released note's streams at least that long, reads the patch and
  ignores factors; the published voices tell it when the note has
  really ended ([§2.6](#26-voices)).

**Absolute per-voice values** (D9, M5). A voice can hold its own value
of a destination, in the parameter's own unit, in place of the patch's:
`SynthEvent.VoiceValue(time, id, destination, value, rampFrames)`, a new
event kind (`value0` the value, `value1` the ramp; NaN clears it,
`SynthEvent.ClearVoiceValue`). A voice with any absolute value copies
the patch's values into a fixed buffer of its own at each update and
writes its absolute values over the parameters they replace
(`WavetableModulation.BaseParameters`: `Position` covers the three
oscillators and `Cutoff` both filters; `Level` is `AmpLevel`), so
routes and offsets still add to it. An absolute `Pitch` replaces the
note's pitch, glide included. An absolute stage factor replaces the
factor's base of 0. On the subtractive synth `Level` (a gain whose base
is 1) and `Pan` (base 0) are added as their difference from the base.
The first send ramps from the patch's value; a clear returns to the
patch at the next update. Without an absolute value the voice reads the
patch's values as before, with no copy.

**Streams without their delay** (D10, M6). `StreamMode.Predict`: each
point of a stream aims at the value expected when its ramp ends, on the
straight line through the last two values,
`v + (v − previous) × ramp / interval`
(`SynthStreams.Predict`), clamped to the destination's offset limits.
After a first send, a pause longer than the longest ramp (50 ms) or a
ramp of 0, it sends the value itself. The stream remembers the values,
never the predictions. `StreamMode.Ramp` stays the default
(`NoteSynthGeneratorBase.VoiceStreamMode`); measured in
[§10.25](#1025-stage-factors-absolute-values-and-predicted-streams-phase-6-m1).

**The host's calls** (M7), on `NoteSynthGeneratorBase` and therefore on
the wavetable and subtractive generators:

| Call | What it does |
| --- | --- |
| `NoteOn(pitch, velocity, ReadOnlySpan<VoiceOffset> shape)`, `NoteOnAt(..., engineFrame, shape)` | The note-on and an offset per pair, all at its frame with a ramp of 0: in force from the first sample. Returns the voice's identifier at once, as `NoteOn` does |
| `NoteOff(id, ReadOnlySpan<VoiceOffset> release)`, `NoteOffAt(id, engineFrame, release)` | The offsets first, then the note-off, at one frame: the release they shape is that note-off's |
| `SetVoiceValue`, `SetVoiceValueAt(..., rampFrames)`, `ClearVoiceValue`, `ClearVoiceValueAt`, `TryGetVoiceValue` | Absolute values, clamped to the destination's range (`ClampVoiceValue`); typed forms on each generator. Held notes restarted after an audio reset get theirs again |
| `StreamVoiceParameter(id, destination, value, StreamMode)` and the `VoiceStreamMode` property | A stream in either mode |
| `WavetableSynthGenerator.Offset(envelope, StageFactor, value)`, `Offset(destination, value)`, `SubtractiveSynthGenerator.Offset(...)` | Build the `VoiceOffset` pairs |

On the wavetable generator the instrument-neutral names `AmpAttack`,
`AmpDecay`, `AmpRelease` and `AmpPeak` of a `ModDestination` map to
envelope 4's factors.

**The scene** (M8): `ShapePlay` ([Demos](Demos.md) §13) plays all of
it on the wavetable instrument. For its two graphs the envelope editor
of `com.sonosthesia.sound.ui` (`BreakpointEditor`) gained `fixedSpan`,
a time axis held whatever the points (NaN, the default, fits the
envelope as before), so that the patch's envelope and a note's can be
compared on one axis.

### 2.18 Not built

So that nobody looks for them: audio-rate modulation in the subtractive
synth and the resonator (sources computed per sample; phase 3 ramps the
destinations between control blocks, it does not evaluate sources
faster; the wavetable instrument has its own, a sine oscillator per
part with four amounts, built at phase 5's M7,
[§2.14](#214-the-wavetable-instrument-phase-5)), hanging plates that swing when struck (`Storm`'s are fixed), and
any bridge to Control Signals. They are in the
[Backlog](Backlog.md).

### 2.19 Modules, effects on any source, and a shared bus (phase 8)

What the milestones M2 to M7 of phase 8 built. The
instrument made of modules is in [§2.20](#220-the-semi-modular-instrument-phase-8).

**A module** is a block of sound processing that a slot can hold. Its state
is a plain struct, its memory is handed to it, and its values are up to
eight **cells**. `ModuleCatalogue` says what each cell of each module means
(range, default, smoothing) for the audio thread, and `ModuleInfo` what it
is called for panels and patches. Adding a module is one struct, one line
in the enum, its cases in the catalogue and its line in the list; the
common tests then run on it without being told.

```mermaid
classDiagram
    class IStereoModule {
        Init(lines, sampleRate)
        Reset()
        Begin(context)
        Process(context, left, right, step, n)
    }
    class ModuleContext {
        from[8] to[8]
        beatSeconds
        fresh
    }
    class EffectSlot {
        type, on, mix, level
        fades and swaps
    }
    class EffectChain {
        events, clock
        limiter
    }
    class EffectRealtimeCore {
        direct path, safety, monitor, report
    }
    class EffectHostBase {
        <<component>>
        SetModule, SetParameter, StreamParameter
        ApplyPatch, CapturePatch
    }
    IStereoModule ..> ModuleContext
    EffectSlot --> IStereoModule : through ModuleCatalogue
    EffectChain *-- "4" EffectSlot
    EffectRealtimeCore --> EffectChain
    EffectHostBase <|-- SoundEffects : beside a source
    EffectHostBase <|-- SoundBus : root output
    SynthHostBase <|-- EffectHostBase
    SynthHostBase <|-- SynthGeneratorBase
    SoundSend --> SoundBus : a buffer each
    EffectRenderer --> EffectChain : offline
```

**One switch a block.** Which module runs is decided by a `switch` on its
type once per control block (32 frames) or part of one, not per sample and
not by a virtual call, which Burst has none of. The loops inside stay small
enough to be vectorised, so a voice made of such blocks costs less than the
hand-written one (measured: 0.81 times, phase 8's M1).

**Changes make no click.** A value ramps across the control block. What
cannot ramp (another module, a choice such as the number of stages, the
switch) goes through a fade: out over 5 ms, the change at the next control
block, in over 5 ms, on smooth curves. What enters a module that has just
opened fades in too, since its delay lines are empty. A slot owns memory for
the largest module, so a change allocates nothing.

**The effects.** The chorus, delay, reverb and equaliser are the primitives
of [§2.10](#210-stereo-and-effects), equal to them sample for sample. Nine
are new:

| Effect | What it is | Its cells |
| --- | --- | --- |
| `Compressor` | Feed-forward, in decibels, one gain for both sides | Threshold, ratio, make-up, attack, release, knee |
| `Plate` | Dattorro's plate reverberator | Decay, damping, size, pre-delay, diffusion, bandwidth, modulation |
| `Phaser` | 2 to 12 all-pass stages, their feedback solved without a delay | Centre, feedback, depth, rate, stages, spread |
| `Flanger` | A delay under 10 ms that sweeps, feedback of either sign | Delay, feedback, depth, rate, spread |
| `Echoes` | Three taps of one line, the last fed back, in seconds or beats | Time, feedback, spacing, low cut, high cut, width, wobble, unit |
| `CombBank` | Six tuned combs that ring as a chord | Tune, feedback, spread, damping, chord, width |
| `Tube` | A waveguide, entered at one point and heard at two | Tune, feedback, damping, input, two pickups, ends |
| `Bodies` | Three bodies of eight modes, as strings, bars or plates | Size, decay, brightness, shape, spread, drive |
| `GrainDelay` | Up to 16 grains of the last 2.5 seconds, moved, transposed and fed back | Rate, length, transpose, feedback, delay, jitter, tone, spread |

**The host.** `SynthHostBase` is what everything that runs an engine on the
audio thread shares: the link and its clock, streams, capture, monitor,
patches. `SynthGeneratorBase` adds what is about generating. An effect's
`Process` is given no pipe, so its report goes through the monitor, under a
version counter as the voice slots do. An effect is not run while its source
is stopped ([§4.9](#49-effects-and-root-outputs-measured)); when it runs
again the chain skips the frames it missed, so that its clock is again the
one the main thread schedules by, and starts from silence.

**A patch of effects** stores a slot's module by its name (`Slot1`:
`Plate`), and only the values that module has, under the names it gives them
(`Slot1.Decay`). It can be read by a person, and a module added later
changes no patch. The tempo is the music's and is not stored.

**The bus.** `SoundSend`, beside a source, copies what is heard of it into a
buffer of its own. `SoundBus` adds the buffers stamped with its own block
and runs four effects on the sum, with no delay, since a root output's last
stage comes after every source. Up to 32 sources send to one bus. A source
that stops, goes away or is switched off leaves a stamp that is old, which
counts as silence, so nothing has to be taken off a list while the audio
thread reads it. The buffers are counted by reference: the bus and its
senders can be destroyed in any order.

- What is sent has fallen with the source's volume and distance already.
  `farLevelDb` adds to it between a near and a far distance, because in a
  room a far sound is mostly reverberation. A send at -60 dB is shut, whatever
  the distance.
- The sources are heard already, so in a bus a module starts at a mix of
  100 %, and a bus with no effect in it is silent.
- A tail on a bus outlasts its source. A tail in `SoundEffects` ends with it.
- Volume, the source's or the listener's, acts on what goes into the effects
  and not on what comes out. A compressor beside a source works less when the
  source is turned down, and a tail that rings in a bus goes on when the
  listener is turned down ([§11](#11-known-limitations)).
- Unity calls the control part of an effect only when it is spoken to, so a
  sender that has changed its bus asks each frame, until the audio thread has
  left the old one, for its place there to be given back.

### 2.20 The semi-modular instrument (phase 8)

A fourth instrument, made of the modules of [§2.19](#219-modules-effects-on-any-source-and-a-shared-bus-phase-8)
and of two more kinds of them, sources and inserts. The places are fixed and
what is in them is chosen. It is meant for sounds that go on changing for as
long as a note is held.

```mermaid
flowchart LR
    subgraph note["Per note (8 notes, 9 slots)"]
        direction LR
        A[Source A] --> A1[Insert] --> A2[Insert] --> PA["Envelope 1, level, pan"]
        B[Source B] --> B1[Insert] --> B2[Insert] --> PB["Envelope 2, level, pan"]
        C[Source C] --> C1[Insert] --> C2[Insert] --> PC["Envelope 3, level, pan"]
        A -. "moves" .-> B
        A -. "moves" .-> C
        B -. "moves" .-> C
        PA & PB & PC --> N1["Note slot 1"] --> N2["Note slot 2"]
    end
    N2 --> SUM[Sum of notes] --> O1[Output slot 1] --> O2[Output slot 2] --> O3[Output slot 3] --> M["Master gain, limiter"]
```

| Type | Role |
| --- | --- |
| `SemiModularSynth`, `SemiModularVoice` | The engine and one of its notes |
| `VoiceModule` | A slot of a note: a source or an insert, its fades and its cells |
| `SemiModularParameters` | The 382 parameters. What a slot's cells mean depends on its module |
| `EnvelopeShape`, `EnvelopeRun` | An envelope of up to 64 points as data, and one being played |
| `SemiModularSynthGenerator`, `SemiModularBank` | The component, and the tables, samples and envelope shapes its instance reads |
| `SemiModularPatches` | What a patch stores |
| `SampleAsset`, `SampleSet`, `SampleStore` | Samples, as wavetables are kept |

**Sources.** `Wave`, `Double`, `Fm` and `Ring` have up to four unison
copies; the others one.

| Source | What it is |
| --- | --- |
| `Wave` | The wavetable oscillator, with its position and its warps |
| `Double` | Two of them an interval apart, one fading into the other |
| `Fm` | One table shakes the phase of another |
| `Ring` | Two multiplied |
| `Cascade` | A wave and up to five quieter copies at whole multiples of its frequency, each from its own band-limited level |
| `CycleGrains` | Overlapping windowed grains of the wave, one started for each cycle of the note: a formant that stays while the pitch moves |
| `Noise` | Coloured noise, or sparse impulses |
| `Sample` | A recording, tuned to the note |
| `Grains` | Grains of a recording, from a place that can stand still, so that a moment lasts as long as the note |

**Inserts**, on one channel, each with a mix and a level: `Filter`, `Ladder`,
`Drive`, `Comb`, `LoopFilter` (something else in the feedback: a shaper, a
shift or a ring modulation), `RingMod`, `FreqShift`, `Shaper`, `TableShaper`
(a wavetable as the curve) and `InsertPhaser`. A note slot runs one on both
sides; an output slot takes an insert or an effect.

**Aliasing** is under -60 dB below 10 kHz up to note 84 for every source and
for the shapers, which was the target. `TableShaper` needed most: it reads a
smoother level of its table the faster the sound moves.

**Envelopes are data, not parameters.** Eight of 64 points with a curve, a
macro and an amount each would be thousands of parameters. The main thread
writes a shape into a free cell of a bank of 32, and an event names the cell.
A cell is used again only when the audio thread has said that it reads
another. A shape is in seconds or in beats, with a sustain, a loop or a
retrigger, and the time or the level of a point can follow a macro. The
first three are the levels of the channels.

**Modulation.** Twenty-four routes, each a source, a second source that
scales it, a destination and an amount. Per note: the first four cells of a
source and three of an insert, each channel's level, pan and pitch, what one
channel moves of another, the rates of the modulators and the six stage
factors, all with offsets and absolute values as in
[§2.17](#217-per-note-shape-and-direct-control-phase-6). The output slots are
shared by the notes, so only macros, the mod wheel and free modulators reach
them. A cell whose range spans more than 20 to 1 moves in octaves.

**What a silent part costs.** A channel whose envelope is at 0 is not worked
out, unless another listens to its source. A note ends when the envelopes of
all its channels have; its note slots may then ring for up to 4 seconds.

**Reasons.**

- *Fixed places*: the order of processing is known when Burst compiles, a
  panel can draw it, and a patch is short. An instrument with free
  connections is phase 9 (§2.21).
- *Names in patches*: a module can gain cells, and a set of tables can be in
  another order, without touching a patch. Only the two ends of a route are
  numbers, so those lists grow at their end alone.
- *A guard on Burst*: a call that Burst refuses makes the whole engine run
  as managed code, twenty times slower and with the same sound. It happened
  during phase 8, and only the cost card showed it. `CompiledEngineTests`
  now compiles every engine's entry point and fails if one is refused.

**The factory set.** Thirty-two patches in eight categories, in
`Factory/Patches/SemiModular`, and eight samples in `Factory/Samples`. A
sample is a recipe: a generator, a seed and a length, rendered when it is
imported (`SampleGenerators`), so no recording is kept or licensed. The
patches pass the checks of the wavetable instrument's
([§10.23](#1023-the-factory-sets-phase-5-m14)) and one more: of a note held
for 24 seconds, the least distance between a spectrum after the tenth second
and all those before it. Fifteen come at least 3 dB away. Making them taught
two things. A macro that raises a layer is heard only if the layer sounds
from the start of the note. And grains of a sample are 10 to 20 dB quieter
than an oscillator, so such a patch needs its levels near their top.

### 2.21 Sound graphs (phase 9)

An instrument, a drone or an effect drawn in Graph Toolkit and run by one
Burst-compiled engine. The measurements are from the log of
[phase 9](Done/Phase9-ModularGraphInstrument.md) (§10).

**Apart from everything else.** All of it is in `com.sonosthesia.sound.graph`,
which the other sound packages do not know. The owner asked for this, so that
the instruments of §2.2 to §2.20 stay as simple as they are. It is built on what
is public in `com.sonosthesia.sound`, as any other instrument of notes could be:
`NoteSlot` and `NoteAllocator` (the life of a note), `ParameterBlock`,
`VoiceEventSink`, `ModuleCatalogue`, and the two cores of a host. These were made
public for it on 2026-12-25, by the owner's decision that such APIs say nothing of
graphs. `GraphIsolationTests` and `DependencyTable` keep it so, and it was tried: a
copy of the project without the package, its scene folder and its two builder files
compiles, and the tests of the other sound packages pass.

```mermaid
flowchart LR
    D[".soundgraph<br/>SoundGraphDrawing"] --> M[SoundGraphModel]
    S["A script or a test"] --> M
    M --> B[SoundGraphBuilder]
    B -- "errors, on the node" --> D
    B --> P["SoundProgram<br/>flat, versioned"]
    P --> A[SoundGraphAsset]
    A --> G[GraphSynthGenerator] --> H[GraphHost]
    A --> E[SoundGraphEffect] --> H
    H --> L["GraphPlayer, GraphEngine<br/>audio thread"]
```

| Assembly | Holds |
| --- | --- |
| `Sonosthesia.Sound.Graph` | The model, the catalogue of nodes (`SoundNodeCatalogue`: the modules of §2.19 and the graph's own operations), the builder, the program, the engine |
| `Sonosthesia.Sound.Graph.Unity` | The asset, the two components, and what they share (`GraphHost`: values, envelopes, patches, the change to another program) |
| `Sonosthesia.Sound.Graph.UI` | The panel made from a graph's parameters and envelopes, with a pad for two parameters of a drone or an effect |
| `Sonosthesia.Sound.Graph.Editor` | The drawing, its node classes (written from the catalogue), importer, views, layout, live values, Inspectors, and the factory graphs. The only one that knows Graph Toolkit |

**How a program runs.** The builder orders the nodes, drops what nothing hears,
gives every wire a place and splits the operations in two lists. `Voice Mix` is
the border: what is before it runs for each note, what is after it once. The
engine works through a list, one `switch` an operation and 32 frames at a time,
with the life of a note, the stealing and the events of the fixed instruments.
A loop needs a `Feedback` node, which is 34 samples late or more.

**What an edit does.**

```mermaid
stateDiagram-v2
    [*] --> Plays
    Plays --> Plays: only numbers changed, sent as events
    Plays --> Fades: another shape, a new engine is offered
    Fades --> Plays: 20 ms later, the old engine is freed
    Fades --> Fades: more edits wait, the last is taken
    Plays --> Plays: an error, nothing changes
```

Held notes begin again on the new engine, with their values and their age. No
filter or delay line is carried across: two shapes have no common state.

**Parts.** A drawing with inputs or outputs of its own is a part, which others hold
as a node. `SoundGraphReader` takes parts apart when it reads a drawing, so the
model is flat and only the editor assembly knows of them.

**Twelve factory graphs**, with two patches each, are in the package's `Factory`
folder: seven instruments, two drones, three effects ([Demos](Demos.md) §14.2). They
are written by code (`FactoryGraphs`), so that a change to a node changes them all
and a test can hold each file to it. To change one by hand, copy it.

**Findings.**

- *Interpreting is cheap at 32 frames.* The subtractive voice as a graph costs
  1.36 times the hand-written one with its cheapest filter, 1.05 times with the
  ladder; three patches of the semi-modular instrument 1.01 to 1.07 times. The
  smaller the work of an operation, the more its `switch` weighs.
- *Paths must meet in time.* A shaper is 2.48 samples late, and mixed with its
  own input would cut a notch, so the builder delays the shorter path.
- *All envelopes on a note's level must end for the note to end.* One that steps start
  again for ever holds it, so a rhythm needs the key to close its gates.
- *A loop's filter is late too.* A string of a tuned `Feedback` and a low-pass b octaves
  above the note is flat by about 4 · 2^−b semitones; made up for, it is within 8 cents
  up to G5.
- *A large graph needs its places searched for.* Pushing nodes out of the way of wires,
  enough for twenty nodes, stretches fifty until they cannot be read.
- *A swap is an event.* Taken out of the queue in its place, it leaves no doubt
  about which program a value was meant for.
- *Levels are measured only while a window shows them*, by one test of a pointer
  for each operation, and change no sample.

### 2.22 Rest, contributions and words (Virtual Instrument phase 4)

Built on 2026-12-26 as stages B and C of
[Virtual Instrument Phase 4](../VirtualInstrument/Done/Phase4-SoundAsChannels.md),
for the channels that play every synth
([Virtual Instrument, Design §15](../VirtualInstrument/Design.md#15-sound-channels)),
which this section does not know of. What is here can be used by any script. The rules it follows are the
owner's ([§13.13](#1313-taken-by-the-owner-on-2026-12-25-for-every-synth-control-by-channels)).

**A rest and a contribution.** Every parameter that all voices share rests
at the value of the loaded patch. Something that pulls on it for a while
does not set it: it holds a *contribution*, and the engine is sent
`clamp(rest + contribution)`. When the contribution is 0 again the
parameter is at its rest, to the bit.

```mermaid
flowchart LR
    PA[Patch, panel, setters] --> R[Rest]
    X[A script, later a channel] --> C[Contribution, 0 with nobody there]
    R --> S((sum, clamped))
    C --> S
    S -- ramp event --> E[Engine]
    PA -. never sees .- C
```

- It is on `SynthHostBase`, so the four instruments, `SoundEffects` and
  `SoundBus` have it alike: `StreamContribution(parameter, amount)` once a
  frame, `ClearContributions`, `GetRest`, `GetContribution`,
  `GetSoundingValue`. A contribution is never stored in a patch, never
  shown as the patch's value and raises no event.
- **Units.** A macro, a gain in decibels and what no patch stores (the bend,
  the wheel, the tempo) take a contribution in their own unit. Everything
  else moves by fractions of its control's travel, so a cutoff moves by
  octaves (`ContributesInOwnUnit`). A switch, a choice, a table and a count
  take none (`CanContribute`).
- **What changes the rest under it.** A knob, a patch or a setter on another
  thread changes the rest, and the contribution stays on top. A new instance
  starts with the sum. Another module in a slot forgets the contributions to
  that slot's cells, which mean something else from then on.
- **Names.** `FindSharedParameter(id)` compares strings: once, at setup.
  `NamesVersion` goes up when a name may mean something else.

**Signed macros.** A macro runs from −1 to 1 and rests at 0, the patch as it
was made. As the source of a route it turns the route over below 0. As the
*scale* of a route it closes it and goes no further, since a vibrato turned
over is a vibrato (`VoiceMacros.AsScale`). A patch saved before is the same
at rest and from 0 to 1.

**A note's own macros.** Each note can have an amount of each macro, −2 to
2, added to the shared one; the note's routes read the sum, held within −1
to 1 (`SetVoiceMacro`, `StreamVoiceMacro`, or `VoiceMacroDestination(m)`
wherever a destination is taken, so also with the note-on). It follows the
rules of an offset ([§2.11](#211-modulation-and-note-expressions)) and lasts
through the release. It does not reach what is worked out once for all
notes: the rate of a free modulator, an output slot of the semi-modular
instrument, a point of an envelope that follows a macro. The amounts have
numbers of their own from 128, since a note marks its destinations in the 64
bits of one number and the wavetable instrument's 62 leave no room for eight.

**The seven words.** `SoundWords` holds them in their order. A patch has a
word when one of its macros has that name, in any slot. What a word means is
what is measured of it (`PatchWords.More`), each at the smallest change that
counts:

| Word | Measured as |
| --- | --- |
| `brightness` | the centroid, a tenth of an octave |
| `grit` | roughness, 0.01; or the centroid, by the harmonics it adds |
| `motion` | how much the centroid moves, 0.05 octave; or how much the level sways, 0.5 dB |
| `air` | the level of the noise, 1.5 dB |
| `body` | the level of the low end, 1 dB |
| `ring` | the decay, a fifth of an octave; else how far a resonance stands out, 1 dB; else the level of the tail, 2 dB |
| `space` | the level of the tail, 2 dB; or the width, 2 dB |

What the measures get wrong: vibrato reads as `air`, a bit crusher is not
heard as `grit`, a resonance under 600 Hz is not seen, and `ring` is unsure
on a patch that moves by itself. The windows that every factory patch must
pass are in [§2.9](#29-parameters-and-patches).

- **The 64 patches.** All of them have `brightness` and at least two more
  words, 77 of their macros being new. At rest they render as they did, to
  the bit. No wavetable patch has `space`, as that instrument's routes do not
  reach its effects. 72 of the words do nothing that counts below 0, most of
  them where the patch has none of it at rest. The names before and after are
  in the phase's plan, §10.
- **On the panels** of the wavetable and the semi-modular instrument, since
  2026-12-26:
  - The macros have the patch's names on their knobs and wherever they are
    chosen (`MacroNames`): a route's source and scale, the points of an envelope.
  - A macro that moves nothing is dimmed, whether it has a name or not. It moves
    something as the source or the scale of a route that has an amount and
    reaches something, or through a point of an envelope. It still turns.
  - A knob that a macro or the mod wheel moves has a ring (`SharedReach`,
    `Knob.SetReach`): faint over all that they can do together, strong from the
    knob's value to where they take it now, with a dot. The knob itself stays at
    the patch's value. The view of a wavetable shows the same along its line.
    What a channel pulls on a macro is in it, as it is what the macro is worth
    then.
  - 424 of the 480 routes of the 64 factory patches that have a macro are drawn
    this way. The other 56 are left out: there a macro is the depth of an envelope,
    an LFO or something of the note, so the value is another for each note
    ([Backlog §5](Backlog.md#the-depth-of-a-moving-source-on-a-knob)).
- **The simple synths** have no named macros. Which parameter stands for
  which word on them, and which words were tried and left out, is in the
  plan's §5.4 until the package that uses it is built.
- `Temp/SoundPatches/<instrument>-words.txt`, written by
  `FactoryPatchTests`, has every reading.

**What it costs** (2026-12-26, on the Mac, in the Editor with Burst;
`NoteCostTests` and `VoiceMacroSpikes`, explicit, category
`SoundPerformance`). A note with no amount of its own costs what it did:
66.3 ns per note-sample on the wavetable instrument and 54.3 on the
subtractive synth, against 65.3 to 66.0 and 54.4 to 54.7 at phase 6
([§10.25](#1025-stage-factors-absolute-values-and-predicted-streams-phase-6-m1)). With all
eight macros of every note held at 0.2, or ramping without a pause:

| Eight held notes | None, ns | Held | Moving |
| --- | --- | --- | --- |
| Wavetable, Drift Strings | 186.6 | +1.7 % | +2.5 % |
| Wavetable, Glass Lead (one voice) | 11.7 | +23 % | +27 % |
| Wavetable, Fold Bass (one voice) | 7.7 | +1.3 % | +26 % |
| Semi-modular, Bell Jar | 21.9 | +6.5 % | +10.5 % |
| Semi-modular, Broken Radio | 149.2 | +2.0 % | +2.1 % |
| Semi-modular, Machine Song | 81.3 | +2.2 % | +5.1 % |
| Subtractive ladder, four slots | 55.9 | none | +1.7 % |

The change includes what the macros open (noise that was silent, a sync that
was off), so the two large percentages, which are 2 to 3 ns of patches that sound one
voice, are not the price of the amounts alone. That was not measured apart.

**How much fits in a frame.** Eight notes that each stream all their macros
and offsets are 176 events a frame; with forty contributions beside them,
216. Over eight seconds at 60 frames a second nothing was refused, dropped
or late, and the audio block's 99th percentile went from 147 to 157 µs. The
forty contributions take about 90 µs of the main thread in the Editor.

## 3. Findings

The conclusions of the research of 2026-12-11, and what phase 1 found
when it tested them.

1. **Unity's scriptable audio pipeline is an adequate host.** In 6000.6 a Burst-compiled
   struct can generate audio for an `AudioSource`, receive lock-free
   parameter data from the main thread, and be rendered offline in a test.
   That covers a complete synthesizer, because a synthesizer carries its
   own effect chain inside the generator.
2. **Three properties of the pipeline shape the design.** Control data
   reaches the audio thread once per mix cycle, so sample-accurate timing
   needs timestamps and the engine must split blocks itself
   ([§7.4](#74-events-and-timing)). Scriptable effects on an `AudioSource`
   arrive only in 6.7; there is no scriptable Audio Mixer effect in any
   version read. Unity's default DSP buffer of 1024 frames (21.3 ms at
   48 kHz) is too coarse for playing an instrument. The sound project was
   put on 6.7 with a 256-frame buffer for these reasons, and the one Unity
   project of the repository keeps both ([§4.8](#48-the-unity-project)).
3. **Write the engine in Burst-compatible C#, not as a native C++
   library.** The deciding factors are iteration speed, a single build for
   every platform, direct use of Unity's job, asset and test tooling, and
   freedom from the licences of the C++ engines worth reusing
   ([§5](#5-alternatives)). The risk is performance and the youth of the
   API. Phase 1 measured the first against like-for-like C++ kernels:
   Burst is level on oscillator and filter voices and behind on a delay
   network, and the owner kept Burst ([§10.1](#101-burst-against-c)).
4. **Keep the DSP layer independent of the host.** Primitives and voices
   are plain unmanaged structs with no reference to `UnityEngine.Audio`.
   The scriptable generator is one thin adapter. If the pipeline proves
   inadequate, the same code runs under `OnAudioFilterRead`, a root output
   or a test harness, and individual kernels can move to native code
   behind a function pointer.
5. **Most of the best reference synthesizers are GPL-3.0.** Translating
   their C++ into C# makes the result a derivative work under the GPL.
   The engine core is therefore permissive and written from published
   papers and permissively licensed sources. Ports of GPL code are allowed
   only in separate extension assemblies that the core never references
   ([§6.1](#61-licence-position)).

6. **The pipe sets the latency, not the block size.** Found in phase 1:
   a message from the main thread reaches the audio thread 15 to 27 ms
   later at 256, 128 and 64 frames alike, because the mixer renders
   blocks in bursts about 10 ms apart. The engine schedules live events
   22 ms ahead to make timing exact, so the target of 20 ms from key
   press to sound is not met ([§10.3](#103-the-synthesizer)). Lowering
   it means bypassing the pipe for input ([§7.4](#74-events-and-timing)).
   Phase 3 built that bypass (M7) and made it the default (M9): an event
   is scheduled 8 ms after its arrival, MIDI included
   ([§4.6](#46-latency)).

The owner's decisions are recorded in [§13](#13-decisions).

## 4. Unity audio pipeline assessment

### 4.1 What it is

Unity calls it the **scriptable audio pipeline**; the units are
**scriptable processors** **[doc]**. It "lets you extend the Unity audio
engine at specific integration points using Burst-compatible HPC#". The
types are in `UnityEngine.Audio`, inside the built-in audio module, so no
package is needed **[api]**.

Every processor has two halves, each an unmanaged struct:

- a **control** part (`IControl<TRealtime>`), which configures and manages
  the processor from game logic, normally on the main thread;
- a **real-time** part (`IRealtime`), which produces samples on the audio
  thread or a job worker, and can carry `[BurstCompile]`.

A `ControlContext` owns processors. `ControlContext.builtIn` is the one
tied to Unity's audio system. `ControlContext.CreateManualControlContext`
creates a separate one that the caller drives with `BeginMix`, `Process`
and `EndMix`, documented for "offline rendering, audio analysis,
visualization, and automated tests" **[doc]**.

### 4.2 What each Unity version offers

Read from the scripting reference index of each version **[doc]** and from
the 6000.6.9f1 Editor **[api]**.

| Processor | Integration point | 6000.2 | 6000.3 to 6000.6 | 6000.7 | 7000.0 |
| --- | --- | --- | --- | --- | --- |
| Generator (`GeneratorInstance`, `IAudioGenerator`) | `AudioSource.generator`; nested in another processor | no | yes | yes | yes |
| Root output (`RootOutputInstance`) | Main output, after and outside the mixer; has job system access | no | yes | yes | yes |
| Effect (`EffectInstance`, `IAudioEffect`) | Component beside an `AudioSource`, in filter-component order; nested | no | no | yes | yes |
| Audio Mixer effect | Mixer group insert | no | no | none found | none found |

The pipeline first shipped in Unity 6.3; `AudioClip` became usable as a
nested generator in 6.5; Unity 6.7 LTS was released on 2026-12-09
**[web]**. No experimental or preview label was seen on the manual pages.

7000.0 also lists `RealtimeMessageContext` (messages delivered on the
real-time side) and `SeekMessage`. The 6000.7 effects page states that an
effect's input and output buffers may alias and that `EffectInstance.Setup`
"is reserved for future configure-time output", and it names a placeholder
`Sidechain` struct, so that part of the API is still moving **[doc]**.

The generator contract in 6000.6 **[api]**:

```csharp
// Factory, implemented on a MonoBehaviour or ScriptableObject.
interface IAudioGenerator : GeneratorInstance.ICapabilities
{
    GeneratorInstance CreateInstance(ControlContext context,
        AudioFormat? nestedFormat,
        ProcessorInstance.CreationParameters creationParameters);
}

// Real-time half.
interface GeneratorInstance.IRealtime
{
    bool isFinite { get; }  bool isRealtime { get; }  DiscreteTime? length { get; }
    void Update(UpdatedDataContext context, Pipe pipe);          // once per mix cycle
    GeneratorInstance.Result Process(in RealtimeContext context, Pipe pipe,
        ChannelBuffer buffer, GeneratorInstance.Arguments args); // fill the block
}

// Control half.
interface GeneratorInstance.IControl<TRealtime>
{
    void Configure(ControlContext context, ref TRealtime realtime,
        in AudioFormat format, out GeneratorInstance.Setup setup,
        ref GeneratorInstance.Properties properties);            // rate, channels
    void Update(ControlContext context, Pipe pipe);              // once per frame
    Response OnMessage(ControlContext context, Pipe pipe, Message message);
    void Dispose(ControlContext context, ref TRealtime realtime);
}
```

Differences read from the 6000.7.0f1 Editor **[api]**:
`IAudioGenerator.CreateInstance` also exists with
`GeneratorInstance.CreationParameters`, and the 6.7 manual example uses
that form; `ProcessorInstance.IRealtime` gains
`Response OnMessage(RealtimeMessageContext, Pipe, Message)`, paired with
`RealtimeContext.SendMessage<T>`; `ControlContext` gains the effect
methods. Measured in phase 1 (M2): both `CreateInstance` overloads have
default implementations and the one taking
`ProcessorInstance.CreationParameters` is `[Obsolete]`, so a generator
implements the `GeneratorInstance.CreationParameters` form;
`IRealtime.OnMessage` has a default implementation and need not be
written.

### 4.3 Threads and communication

```mermaid
flowchart LR
    subgraph Main["Main thread (per rendered frame)"]
        G["Game logic<br/>MIDI, control slots, XR"]
        C["IControl<br/>OnMessage / Update"]
    end
    subgraph Audio["Audio thread (per mix cycle)"]
        U["IRealtime.Update"]
        P["IRealtime.Process"]
    end
    G -- "ControlContext.SendMessage<br/>(blocking, by reference)" --> C
    C -- "Pipe.SendData<br/>(lock-free, no allocation)" --> U
    U --> P
    P -- "Pipe.SendData<br/>(meters, voice state)" --> C
    P --> O["ChannelBuffer<br/>to AudioSource"]
```

- **Messages** go from any script to a processor's control part and are
  handled immediately; the handler may write an answer into the message
  **[doc]**.
- **Pipes** carry small unmanaged structs between the two halves, in both
  directions, without locks or allocation. Data sent from control in one
  frame arrives in the real-time `Update` of one mix cycle and "is
  available for only one mix cycle" **[doc]**. Data sent back is visible to
  control for one frame.
- **Updates** can be throttled per side: never, only when data is waiting
  (the default), or always **[api]**.
- `ChannelBuffer` is a channel-by-frame view over float samples and hides
  whether storage is planar or interleaved **[doc]**.
- `RealtimeContext.dspTime` gives the DSP time at which the mix cycle
  began, as a `ulong` **[api]**. Its unit is sample frames: it advances
  by the block size each block (phase 1, M2). It is not
  `AudioSettings.dspTime` in another unit: after a pause of the listener
  the two differ ([§4.9](#49-effects-and-root-outputs-measured)).

Real-time rules stated by Unity: no managed or native allocation, no
locks, no blocking calls, no logging, no exceptions and no `UnityEngine`
API inside `Process` **[doc]**.

### 4.4 Adequacy against the requirements

| Requirement | Verdict | Basis |
| --- | --- | --- |
| Generate audio on the audio thread from C# | Met | Generator **[doc][api]** |
| Compiled, vectorisable DSP code | Met | `Process` runs under Burst. Against the best C++ build, Burst was at 1.01 on oscillator and SVF voices, 1.23 on the `tanh` ladder and 2.13 on an eight-line FDN (MSVC; 1.11 against clang-cl). The owner accepted that result (phase 1, M6 and M7). Phase 3 (M15) brought the FDN kernel to 1.14 to 1.23 against MSVC by changing its C# |
| No garbage collection on the audio path | Met | 0 `GC.Alloc` on the audio thread over 1094 Profiler frames (phase 1, M4) |
| Route a synth through `AudioSource` volume, spatializer and mixer | Met | Generator feeds the `AudioSource` **[doc]** |
| Effects inside a synth (insert and master chains) | Met | They are code inside the generator |
| Effects on arbitrary existing audio sources | Met in the project (6.7); not in 6000.6 | `EffectInstance`, `IAudioEffect` and `AudioSource.GetEffectInstance` present in 6000.7.0f1 **[doc][api]** |
| Custom effects on Audio Mixer groups | Not met | Only the native audio plugin SDK does this |
| Continuous parameter control from the main thread | Met, block-quantised | Pipe, once per mix cycle **[doc]** |
| Sample-accurate event timing | Met | A sequence rendered live with fixed-latency scheduling is bit-identical to its offline render (phase 1, M10) |
| Low-jitter live MIDI | Partly met | Fixed latency removes the pipe's jitter: live notes sent from the main thread at 1056 frames (22 ms) all arrived on time, the closest 32 frames early (phase 1, M12). MIDI polled once per frame still adds up to one frame of jitter, and the total is above the 20 ms target ([§4.6](#46-latency)) |
| Metering and analysis back to the scene | Met | Pipe from real-time to control **[doc]** |
| Deterministic offline rendering for tests | Met | Manual control context **[doc]**; "can currently only be used for offline usage" |
| Multi-core voice rendering | Only as a root output | Root outputs schedule jobs; generators run inline **[doc]** |
| Layering clips with synthesis | Met | `AudioClip` implements `IAudioGenerator` and nests **[doc]** |
| Desktop, Android, iOS | Not stated per platform | Only Web is excluded on the pages read **[doc]**; no Quest build has been tried. A Windows development player of `SynthPlay` runs the pipeline as the Editor does: 48 kHz, 256-frame buffer, no gap, no late event in five minutes (phase 3, M6, [§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6)). An Android APK of the synth builds (phase 2, M15; rebuilt in phase 3, M5, and in phase 4, M16, with the four play scenes); it has not been run, as no device was attached at phase 3's M6 or phase 4's M16. The player of the four scenes measured 0 late events in 60 s (phase 4, M16, [§2.12](#212-the-android-build)) |
| Web | Not met | "not supported on the Web Platform" **[doc]** |

### 4.5 Gaps

1. **Block-quantised control.** Everything sent through the pipe lands at
   a mix-cycle boundary. At the project's current settings that is every
   21.3 ms.
2. **One-cycle data lifetime.** A real-time part that does not consume
   pipe data in `Update` loses it. The engine must copy events into its
   own queue every cycle.
3. **Pipe capacity is undocumented.** `Pipe.SendData` returns `bool`
   **[api]**, so it can refuse. Measured in phase 1 (M4): 10 000 small
   messages in one frame were all accepted and arrived, at about 2 us of
   main-thread time each.
4. **No standalone effects until 6.7 and no mixer insert at all.** A
   scriptable effect sits on one `AudioSource`. A shared reverb for
   several synth instances still has three routes: a built-in mixer
   effect, a root output that sums the instances itself, or one generator
   that hosts several instruments.
5. **A generator renders inline on the audio thread.** Polyphony inside
   one generator is single-threaded.
6. **The API is young.** It appeared in 6000.3 and gains types in each
   release read. Signatures may change on upgrade. A thin host adapter
   contains that risk ([§7.1](#71-layers)).
7. **Per-sample buffer access goes through an indexer.** Whether Burst
   reduces `buffer[channel, frame]` to a plain store was measured in
   phase 1 (M4): writing through the indexer costs about 2 ns per sample
   under Burst, small beside the DSP. The engine renders into its own
   contiguous scratch buffers and copies out once per block, so the answer
   affects only the copy.
8. **Denormal handling on the audio thread is not documented.** Recursive
   filters and reverb tails decay into denormal floats, which are slow on
   x86 unless flush-to-zero is set. Unity does not set it: the audio
   thread runs with flush-to-zero and denormals-are-zero off, and a bank of
   one-poles decayed into denormals ran about 20 times slower (phase 1,
   M4). The engine guards its feedback paths.
9. **The generator instance does not survive reconfiguration.**
   `AudioSettings.Reset` and a domain reload in Play Mode dispose the
   instance and stop the `AudioSource`; the component must call `Play()`
   again (phase 1, M4). The generator does, and keeps the notes on its
   side: since phase 3 (M12) it holds, on the main thread, every note
   started and not ended (identifier, pitch, velocity, latest X and Y),
   whichever input started it (MIDI notes through its main-thread queue,
   tagged with the instance they were sent to), and sends them to the new
   instance with the same identifiers once its schedule frame is known.
   The notes start again from their attack; the voice state, effect tails
   and smoothed parameters are not carried over. A note released while
   there is no instance, or before the notes are sent again, is not
   restarted. A MIDI note-off that the port's thread scheduled before the
   restart is sent again from the main thread, so the note cannot hang.
10. **Blocks are rendered in bursts.** The mixer renders several blocks
    back to back about every 10 ms, whatever the block size, so a message
    reaches the audio thread 15 to 27 ms after it is sent, median 20.5 ms,
    at 256, 128 and 64 frames alike (phase 1, M4, Enhanced foundation).
    The Classic foundation does not keep real time at 128 and 64 frames on
    the development machine.

### 4.6 Latency

The former `ReactiveGeometry` project reported 48 000 Hz, stereo, DSP
buffer 1024 frames, 4 buffers **[api]** (`ProjectSettings/AudioManager.asset`
had `m_DSPBufferSize: 1024`, Unity's default). The sound project was set
to 256, and the merged `Unity/` project keeps 256 for every section.

| DSP buffer | Block duration at 48 kHz | Use |
| --- | --- | --- |
| 1024 (Unity default, "Best performance") | 21.3 ms | Unplayable as an instrument; acceptable for ambient generative sound |
| 512 ("Good latency") | 10.7 ms | Marginal |
| 256 ("Best latency", the project's setting) | 5.3 ms | Baseline for the POCs |
| 128 | 2.7 ms | Accepted at run time **[api]**; no missed blocks in five minutes under Enhanced, but no lower message delay than 256 (phase 1, M4) |
| 64 | 1.3 ms | As 128 (phase 1, M4) |

Block duration is only one term. The path from a key press to sound is:
input device and driver, the hop to the thread that reads it, the wait for
the next mix cycle, the block itself, the output ring buffer and the
operating system mixer. The total is to be measured with a loopback
recording (never done, [§11](#11-known-limitations)). The part up to the audio thread
was measured: 15 to 27 ms from a main-thread send to the block that
applies it (phase 1, M4), and 9.6 to 27.8 ms (median 21.1) with the
synthesizer playing (M12). To remove that jitter, the generator schedules
live events 1056 frames (22 ms) after the estimated engine frame; all
arrived in time. With MIDI polled once per frame, a key press therefore
reaches the engine 22 to 39 ms before output-path latency, which is not
measured. A provisional target for a playable instrument on desktop is
under 20 ms total with under 3 ms of jitter; the synthesizer does not
meet it (phase 1, M12). Standalone VR headsets have
higher output latency and need their own measurement.

**Since phase 3 (M9)** input goes through the direct path
([§2.3](#23-from-a-key-press-to-sound)): the audio thread reads it at
the start of the next block, and the event is scheduled 384 frames
(8 ms) after its arrival. Between the send and the block that applies
it, a Windows player measured 0 to 11.2 ms (median 5.1), which uses
about 240 of the 384 frames: the smallest margin over 1000 live notes
was 148 frames (3.1 ms), and none of 4082 sequence events was late in
five minutes. So, before the output path:

| Input | To the engine | Jitter |
| --- | --- | --- |
| MIDI (its own thread) | 8 ms | None from the synthesizer; the driver's own is not measured |
| On-screen and computer keyboard (read once per frame) | 8 ms after the frame that reads it: 8 to 25 ms from the press at 60 frames per second | Up to one frame (16.7 ms) |

The keyboard's jitter could be traded for latency by raising
`directLatencyFrames` above `directMarginFrames` by a frame (to about
1200 frames, 25 ms constant). The Editor figures for the chosen margin
were owed, as the machine was locked when it was chosen (phase 3 log,
M9); whole runs of the live tests on the Mac replaced them (phase 7). At the close of phase 3 (M17) a player
rebuilt with every phase 3 change and run with its built defaults
(direct, 384 frames, no command-line override; machine locked) had no
late event either: smallest margins 327 frames over the sequence and
135 over 1000 live notes, send to block median 5.1 ms, p99 10.4, max
11.2.

The DSP buffer size is a project-wide setting, and lowering it raises the
cost of all audio in a project. That is one reason the work has its own
project. It can also be changed at run time:
the `AudioSettings.Reset` reference lists sizes from 32 to 8192 frames,
with "no guarantee that the exact settings specified are used", and a
reset destroys script-created clips and stops playback **[web]**.
`AudioConfiguration.dspBufferSize` "doesn't include additional latency
caused by multiple DSP buffers or buffers from your platform's audio
system" **[web]**. No published output-latency figure for Unity 6 on
Windows or Quest was found.

### 4.7 Older Unity routes

| Route | State in 6000.6 | Use here |
| --- | --- | --- |
| `MonoBehaviour.OnAudioFilterRead` | Documented, no deprecation notice; managed callback on the audio thread; not on Web **[web]** | Fallback host only. Unity presents generators as the replacement "without the hiccups resulting from garbage collection spikes". A Quest 3 report measured 80 to 110 ms mixer stalls from garbage collection in this callback **[web]**. |
| DSPGraph (`com.unity.audio.dspgraph`) | Last release 0.1.0-preview.22, January 2022; "no plans for further release" (Unity staff, 2023) **[web]** | None. Its ideas (Burst kernels, lock-free control) live on in the scriptable pipeline. |
| Native audio plugin SDK (C or C++, `AudioPluginInterface.h`) | Still the documented SDK for mixer effects **[web]** | The only way to put custom DSP on an Audio Mixer group today. Parameters are floats applied per block; no event API **[memory]**. Candidate for a shared effect bus if one is needed before Unity offers scriptable mixer effects. |
| `AudioClip.Create` with `PCMReaderCallback` | Present; managed `float[]` callback **[web]** | None. |
| `AudioSampleProvider` | Experimental namespace; taps audio out of objects such as `VideoPlayer` **[api][web]** | None for synthesis. |

Unity's stated direction **[web]**: scriptable effects on an `AudioSource`
shipped in 6.7 (released 2026-12-09), with seeking, real-time messages
and a profiler view; "support for effects on Audio Mixer groups is coming
later"; the pipeline is "only additive functionality for the built-in
Unity audio system". Unity publishes examples at
`Unity-Technologies/audio-examples` (random container, effect rack,
seeking). No sample synthesizer was found.

### 4.8 The Unity project

The sound packages live in `Unity/`, the one Unity project of the
repository, beside the packages of the other sections (procedural
geometry, Control Signals, the model importer). That project was made
on 2026-12-15 by merging two:

- `SoundSynthesis/`, created on 2026-12-11 for this section alone, on
  Unity 6000.7.0f1, with the settings below;
- `ReactiveGeometry/`, on 6000.6.9f1, which held the other sections.

The owner merged them so that every package can depend on any other
without crossing projects, the case in view being the Control Signals
bridge ([§9.3](#93-control-signals-bridge)), and set every
`com.sonosthesia.*` package to version 2.0.0. The merged project took
the sound project's settings whole (Unity version, player and Android
settings, the audio settings below), so nothing in this section's
configuration changed; the geometry and Control Signals packages moved
up to 6.7 with it. The product name and the Android identifier stay
`SoundSynthesis` and `com.sonosthesia.soundsynthesis`, so user patches
and measurements under the persistent data path did not move.

What the merge changes for this section: only one Editor can have the
project open, so sound work and other work share it; the project is
larger, so a first import, a switch to Android and a player build take
longer; and the other sections' `Resources` folders go into every
player build. The rule that sound work leaves the other sections'
packages alone still holds ([§13.7](#137-taken-by-the-owner-on-2026-12-15-one-unity-project)).

The sound project as created on 2026-12-11:

| Item | Value |
| --- | --- |
| Unity | 6000.7.0f1 (6.7 LTS, released 2026-12-09), installed through the Hub |
| Template | Universal 3D (`com.unity.template.urp-blank`); not linked to Unity Cloud |
| Packages added | Burst 2.0.0, Collections 6.7.0, Test Framework 1.9.0, Performance Testing 6.7.0, Pipeline 1.1.0 (drives the Editor from the command line). Input System 6.7.0 and URP 17.7.0 come with the template |
| Packages removed | Cinemachine, which the project creation command adds to every 3D project |
| Source control | Committed on `dev` since phase 1. The native comparison DLLs under `Assets/Plugins/x86_64` are ignored |
| Android | The Android module with its own SDK (build tools 36.0.0), NDK and OpenJDK, installed by the owner on 2026-12-13 ([§2.12](#212-the-android-build)) |

6.7 was chosen over the 7000.0 alpha because both list the same audio
types **[doc]** and 6.7 is a supported release. Presence of
`EffectInstance`, `IAudioEffect`, `RealtimeMessageContext`, `SeekMessage`,
`ControlContext.AllocateEffect` and `AudioSource.GetEffectInstance` was
confirmed in the installed Editor **[api]**.

Audio settings, in `ProjectSettings/AudioManager.asset`:

| Setting | Value | Reason |
| --- | --- | --- |
| DSP Buffer Size | Best latency (256 frames) | 5.3 ms blocks. Phase 1 found that 128 and 64 miss no blocks but bring no lower delay, so 256 stays ([§10.2](#102-the-pipeline)) |
| Audio Foundation | Enhanced | New in 6.7. Device start, stop and enumeration run off the main thread, so a device change does not stall the frame **[doc]** |
| Output Channel Layout | Stereo | An explicit layout and rate stop the audio engine from resetting, and all playing sound from stopping, when the default device changes **[doc]** |
| Output Sampling Rate | 48 000 Hz | As above. Also gives tests and wavetables one known rate; the foundation converts if the device differs **[doc]** |
| Enable Output Suspension | Off | Editor only. Stops the output being suspended after a long silence, which would delay the next sound |
| Max Real Voices, Max Virtual Voices | 32, 512 (defaults) | One synth instance is one voice to Unity, whatever its polyphony |
| Spatializer Plugin | None (default) | Out of scope |

Other settings: Run In Background is on (set by project creation), so
audio and control keep running when the window loses focus; incremental
garbage collection is on (default).

Read back from the Editor after applying **[api]**: 48 000 Hz, stereo,
256 frames, 4 buffers. Run-time requests through `AudioSettings.Reset` for
128 and for 64 frames were both accepted and reported back as granted.
That shows the configuration is accepted, not that playback is free of
drop-outs at those sizes; the Editor was running headless with no sound
playing.

Settled by phase 1, and one thing still open:

- **Buffers below 256.** Not adopted: no missed blocks at 128 and 64
  under the Enhanced foundation, and no gain in delay.
- **Classic against Enhanced.** Equal at 256; Classic does not keep real
  time at 128 and 64 on the development machine. Enhanced stays.
- **VSync and target frame rate (open).** The control part runs once per
  rendered frame, so the frame period adds to control latency (16.7 ms
  at 60 Hz). No policy has been fixed; the probe scene sets 60.

**Running unfocused (phase 3, M1).** A windowed Editor that does not
have focus keeps time. Five minutes of the default sequence
(`SynthHostTests.FiveMinuteProbe`, Profiler off, target 60 frames per
second), on 2026-12-14, machine on mains with the "High performance"
power plan:

| Editor | Interaction Mode | Frames | Median, p99 | Longest | Over 50 ms | Late events |
| --- | --- | --- | --- | --- | --- | --- |
| Headless | No Throttling | 18 001 | 16.63, 17.65 ms | 24 ms | 0 | 0 |
| Windowed, unfocused all along | No Throttling | 18 008 | 16.62, 18.58 ms | 38 ms | 0 | 0 |
| Windowed, unfocused all along | Default | 18 003 | 16.61, 18.61 ms | 130 ms | 2 | 0 |

What the project relies on:

- **Player settings** Run In Background and Visible In Background, on
  (in the project). The Editor uses them in Play Mode.
- **Editor preference "Interaction Mode": No Throttling**
  (`EditorPrefs` `InteractionMode` 1, `ApplicationIdleTime` 0). It was
  already set on the development machine; Default made no measurable
  difference to late events, so it is recommended, not required.
- **No file written into the project during a live run.** Auto Refresh
  stays on (`kAutoRefreshMode` 1): a script written during a run would
  compile and reload the domain.
- **Windows.** Nothing had to change: the process's power-throttling
  state is left to Windows (`GetProcessInformation` reads control 0,
  state 0) and no frame was throttled.

The late events that phase 2 saw in an unfocused Editor were not a
throttled Editor. With the window unfocused, the send-to-audio delay
measured 4 to 24 ms (median 17.2), and the closest of 1000 live notes
arrived 32 frames before its time (`LiveNoteMargin`): the 1056-frame
margin is on the edge with or without focus, and an event sent "now"
can be late after any delay over about 22 ms. A test that compares a
live render with an offline one and sends events "now" therefore uses
twice the margin; whether the margin is enough is measured on its own
(phase 3, M9).

Phase 1 ran the Editor headless; stage A of phase 2 also used a windowed
Editor, for screen captures. Since phase 3 the live tests run in either.
In the headless Editor, Play Mode starts and `AudioSettings.dspTime`
advances in real time (3.69 s over 3.69 s of wall clock) **[api]**, so
live generator tests can run without a window. The frame rate there is
uncapped (about 1500 frames per second in an empty scene), so any
measurement that depends on the control rate sets a target frame rate.

`Unity.Mathematics` is part of the Editor in 6.7
(`UnityEngine.MathematicsModule`) **[api]**; there is no package to add.

### 4.9 Effects and root outputs, measured

What Unity's manual does not say of `IAudioEffect` and of a root output,
measured with the installed Editor (6000.7.0f1) at phase 8's M1. The tests
are explicit and can be run again on another version: `EffectAndBusSpikes`.
The last two rows of the table were measured in the final mix at M6
(`SoundBusTests.WhatOfABusIsHeard`), after M1 had drawn the wrong conclusion
from `GetOutputData`.

| Question | Answer |
| --- | --- |
| Where an effect sits | Beside a clip or a generator, **after** the source's volume, pan and distance. It always has two channels in and two out |
| Several on one object | They run in the order of the components |
| One that is switched off | Bypassed: its `Process` is not called |
| Its source is stopped | It is not run. The instance and its state stay, and go on where they were when the source plays again |
| Its `Process` | Is given no `Pipe`, unlike a generator's, so it cannot send the main thread a message. Reports go through shared memory |
| Threads | Every source, its effects, and the three stages of a root output run on one thread |
| Order in a block | A root output's `EarlyProcessing` and `Process`, then every source, then its `EndProcessing` |
| What a root output is handed | An empty buffer, not the mix of the sources |
| What it obeys | Nothing of the listener. `AudioListener.volume` acts on each source, **before** its effects, so it scales what a source sends and not what a root output adds; `AudioListener.pause` stops neither it nor the sources' processing |
| Time across `AudioListener.pause` | `AudioSettings.dspTime` stands still and the pipeline's `dspTime` goes on. They stay apart by the length of the pause for the rest of the session |
| What `AudioListener.GetOutputData` holds | The sources and their effects, and **not** what a root output adds. `AudioRenderer`, which records the final mix, holds both |

```mermaid
sequenceDiagram
    participant U as Unity's audio thread
    participant B as Root output (the bus)
    participant S as Each source and its effects
    U->>B: EarlyProcessing, Process
    loop every AudioSource that plays
        U->>S: generator or clip, volume, pan, distance
        S->>S: effects, in the order of the components
    end
    U->>B: EndProcessing: what the sources left is there
```

One thread and this order are what Unity does today and not what it
promises. Nothing here rests on the thread: each source writes a buffer of
its own, stamped with its block. If the order changed, the bus would hear
silence, and `SoundBusTests` would say so.

## 5. Alternatives

### 5.1 Options

| Option | What it is | Verdict |
| --- | --- | --- |
| A. Burst C# on the scriptable pipeline | Engine written in this repository as unmanaged structs; hosted by a generator | **Recommended** |
| B. C# under `OnAudioFilterRead` | Same engine, older managed callback | Fallback host if A fails on a platform |
| C. Own C++ engine as a native library | Engine in C++; a Burst generator calls it once per block through `[DllImport]` | Not taken: phase 1 kept Burst ([§10.1](#101-burst-against-c)). Single kernels can still move behind a native call |
| D. Native audio plugin (mixer effect) | C++ against Unity's plugin SDK, placed on a mixer group | Only for mixer-bus effects, if needed |
| E. Embed an existing engine | Csound, ChucK, Pure Data, Faust, RNBO or Cmajor inside Unity | Useful as a reference oracle; not as the engine |
| F. Audio middleware plugin | Custom DSP inside FMOD Studio or Wwise | Not pursued |

### 5.2 Burst C# against a native C++ library

| Criterion | A. Burst C# | C. Native C++ |
| --- | --- | --- |
| Iteration | Edit, recompile in the open Editor, run EditMode tests in seconds | Separate build; the Editor does not unload a loaded native plugin, so a change usually means a restart **[memory]** |
| Platforms | One code base; Burst targets each platform's instruction set | One binary per platform and ABI: Windows DLL, macOS bundle, Android `.so` per ABI, iOS static library linked as `__Internal` **[web]** |
| Throughput | LLVM-compiled, vectorised; Unity claims parity with C++ in its own example **[web]**; no audio benchmark found | Known quantity; hand-tuned SIMD libraries exist |
| Reuse of existing DSP code | Algorithms are re-implemented | C++ sources compile directly, subject to their licences |
| Licences | Engine carries only the licences of what is ported | Linking GPL engines makes the whole application GPL |
| Failure mode | Burst safety checks in the Editor; a fault is usually an exception or a caught error | A fault crashes the Editor and loses unsaved scene work |
| Debugging | C# debugger with Burst disabled; Burst Inspector for generated code | Native debugger attached to Unity |
| Unity integration | Jobs, native collections, importers and the test runner are in the same language | Every asset and parameter crosses a C boundary |
| Language constraints | No managed objects, virtual calls or exceptions in real-time code; polymorphism through enums, generics or function pointers | None |
| Control granularity | Identical: both sit behind the same once-per-cycle pipe | Identical |

The two are not exclusive. Burst supports `[DllImport]` calls into native
plugins with primitive, pointer and handle-struct parameters **[web]**, so
a Burst generator can call a native kernel with no managed transition on
the audio thread. The Dsp layer keeps each primitive behind a narrow
`Process(block)` call so that a heavy kernel (a large FFT, a convolution)
can be replaced by a native one without changing its callers.

The rule set before phase 1 was to stay with A unless the Burst kernel
was slower than the C++ kernel by more than a factor of 1.5, or the
pipeline showed defects that a native route would avoid. One kernel of
three failed the factor (2.13 against MSVC, 1.11 against clang-cl); the
owner accepted it on 2026-12-12 and option A stands
([§10.1](#101-burst-against-c)). Phase 3 found the cause (a store that
the next sample's vector load cannot forward from) and brought that
kernel to 1.14 to 1.23 against MSVC by changing the C# alone.

### 5.3 Embedding an existing engine

| Engine | Licence | Unity hook | Notes |
| --- | --- | --- | --- |
| Csound (CsoundUnity) | LGPL-2.1 | `OnAudioFilterRead`; opt-in `IAudioGenerator` and root output in 4.0 alpha (November 2026) | Active. Windows, macOS, Android tested. The first third-party user of the scriptable pipeline found **[web]** |
| ChucK (Chunity) | MIT | Native library | Asset Store 2.2.1, July 2025 **[web]** |
| Pure Data (LibPdIntegration) | MIT | Component beside an `AudioSource` | "No longer maintained" **[web]** |
| Pure Data compiled (hvcc) | Compiler GPL-3.0 | Generates a native mixer plugin and C# wrapper | Active; Android and iOS supported **[web]** |
| Faust (`faust2unity`) | Compiler LGPL-2.1-or-later; libraries licensed per function | Generates a native mixer plugin | Android targets limited to older ABIs without build edits **[web]** |
| RNBO (Cycling '74) | Adapter MIT; RNBO itself commercial | Native mixer plugin | "Experimental"; Quest 2 listed **[web]** |
| Cmajor | GPL-3.0-or-later or commercial | None; exports dependency-free C++ | Would be wrapped by hand **[web]** |

These give sound quickly and are worth installing to hear a reference
patch or to generate test signals. They do not meet the goal: the
instrument would be defined in another language with its own scheduler and
parameter model, control would pass through a text or message interface,
per-voice control from the scene would be awkward, and each brings a
native library per platform. Faust deserves separate mention as an
**oracle**: a primitive written in Faust in a few lines gives a reference
impulse response to test the C# version against.

### 5.4 Middleware and other engines

FMOD Studio and Wwise both host custom DSP (FMOD through
`FMOD_DSP_DESCRIPTION`; Wwise has a source plugin type for synthesizers)
**[web]**. Either would replace Unity's audio system for the whole project
and put the engine in C++ under a second licence. Not pursued.

Unreal's MetaSounds is the closest shipped analogue of the goal: a sound
source defined as a node graph, rendered in the audio engine, with
sample-accurate triggers and audio-rate inputs on many nodes **[web]**.
Unity has no equivalent; the scriptable pipeline is the substrate on which
one could be built. [Sound graphs](#221-sound-graphs-phase-9) (phase 9) are
the first step in that direction.

## 6. Open source references

Repositories, licences and status were checked on 2026-12-11 from the
projects' own pages **[web]**. Folder names marked **[memory]** were not
opened.

### 6.1 Licence position

Not legal advice; confirm with counsel before the engine ships
commercially.

- A translation of source code into another language is generally treated
  as a derivative work. A C# port of GPL-3.0 C++ would normally have to be
  distributed under GPL-3.0, and so would the application it is combined
  with.
- Copyright covers expression, not algorithms, equations or filter
  topologies. Code written from a published paper, with its own structure
  and naming, does not take on another project's licence. Patents and
  trademarks are separate questions.
- The risky middle is "fresh" code that follows a GPL file's structure,
  constants and tables closely.

**Decision (owner, 2026-12-11): a permissive core, with GPL code allowed
only in separate extension assemblies.**

| | Core | GPL extensions |
| --- | --- | --- |
| Package | `com.sonosthesia.sound`; MIDI input in `com.sonosthesia.sound.midi`, so the core carries no third-party dependency | `com.sonosthesia.sound.gpl`, created when first needed |
| Assemblies | `Sonosthesia.Sound.Dsp`, `.Engine`, `.Unity`; `.Midi` in its own package | `Sonosthesia.Sound.Gpl.*` |
| Licence | MIT (owner, 2026-12-11), matching `sonosthesia-audio-pipeline` | GPL-3.0-or-later |
| May contain | Code written from papers; ports from permissive sources with their notices kept | Ports and adaptations of GPL code (Surge XT and its libraries, Vital, Odin 2, Dexed outside msfa, ZynAddSubFX), with their notices kept |
| May reference | Unity, Burst, Collections, Mathematics | The core |

Rules that keep the split real:

1. **One direction only.** No core assembly definition references a GPL
   assembly. An EditMode test reads the `.asmdef` files and fails if one
   does.
2. **The core is complete without the extensions.** Every POC instrument
   and every tier P1 and P2 primitive exists in the core. An extension adds
   alternatives (another ladder model, another oscillator); it never fills
   a hole.
3. **Extensions plug in through core contracts.** A GPL primitive is an
   unmanaged struct that satisfies the same `Init`, `Reset` and
   `Process(block)` shape as a core primitive, used by instruments defined
   in the extension assembly. When graph-defined instruments exist,
   an extension registers extra operations with the graph
   compiler. The core holds no list of extension types.
4. **Every source file states its licence and origin**: an SPDX identifier
   on the first line, then the paper or the upstream file and its
   copyright notice.
5. **No copying across the line.** Code moves from core to extension
   freely; nothing moves from an extension into the core. A person who has
   just ported a GPL filter does not then write the core version of that
   filter from memory of it; the core version is written from the paper.
6. **Distribution.** An application built with a GPL extension is
   distributed under GPL-3.0 as a whole. A build that leaves the extension
   package out is not. The package boundary is what makes leaving it out a
   one-line change to the manifest.

GPL projects remain listening and measurement references for the core in
any case.

Sources safe to port into the core, with notices kept: Mutable Instruments STM32
code and `stmlib` (MIT), DaisySP (MIT, not DaisySP-LGPL), msfa
(Apache-2.0), `sst-voicemanager` (MIT), Signalsmith DSP and Stretch (MIT),
Airwindows (MIT), CloudSeed (MIT), `chowdsp_wdf` (BSD-3-Clause), HIIR
(WTFPL), Soundpipe and sndkit (MIT), STK (MIT-style), Freeverb (public
domain), and Monique under its MIT option.

### 6.2 Synthesizers

| Project | Licence | Status | What to study |
| --- | --- | --- | --- |
| Surge XT (`surge-synthesizer/surge`) | GPL-3.0-or-later | Active; XT 1.3.4, nightlies | Whole-synth architecture: `src/common/dsp/{oscillators,filters,modulators,effects}`, `QuadFilterChain` (four voices per SIMD filter), `SurgeVoice`, `Wavetable.cpp`, modulation routing |
| `sst-filters`, `sst-waveshapers`, `sst-effects`, `sst-basic-blocks` | GPL-3.0 (three MIT headers in basic-blocks: Lanczos resampler, Hilbert transform, elliptic BLEP oscillators) | Active | The widest open filter collection (ladders, K35, diode, comb, tri-pole); saturators and folders; templated effects (`EffectCore.h`) |
| `sst-voicemanager` | MIT | Active | Voice allocation, stealing and MPE handling **[memory]** |
| Vital (`mtytel/vital`) | GPL-3.0; commercial licence on request | Last push 2023 | Spectral-warp wavetable oscillator, `src/synthesis/{producers,filters,modulators,effects}`, `src/common/wavetable` |
| Helm (`mtytel/helm`) | GPL-3.0 | Archived 2022 | `mopo/src`: a small, readable modular engine; good first read |
| Dexed (`asb2m10/dexed`) | GPL-3.0; `source/msfa` Apache-2.0 | Active; 1.1.1 | Six-operator FM: `fm_core.cc`, `dx7note.cc`; engine variants |
| msfa (`google/music-synthesizer-for-android`) | Apache-2.0 | Archived 2021 | The permissive DX7 core that Dexed builds on |
| ZynAddSubFX; Yoshimi | GPL-2.0-or-later | Active | Additive, subtractive and PADsynth engines (`src/Synth`) |
| Odin 2 (`TheWaveWarden/odin2`) | GPL-3.0 | Active | Semi-modular routing, many oscillator types: `Source/audio/{Oscillators,Filters,FX}` |
| OB-Xd | Current builds freeware, no source; original GPL-3.0 source at `2DaT/Obxd` | Moved to a closed product in 2026 | Filters survive in `sst-filters` |
| amsynth | GPL-2.0 | Active; 2.0.1 | Compact classic virtual analogue (`src/core/synth`) |
| Monique (`surge-synthesizer/monique-monosynth`) | Dual GPL-3.0 / MIT | Last push 2024 | A complete monosynth with a permissive option |
| Mutable Instruments (`pichenettes/eurorack`, `pichenettes/stmlib`) | STM32 code MIT; AVR code GPL-3.0; name is a trademark | Maintained as an archive | **Best permissive reference.** `plaits/dsp/engine` (many macro-oscillator models), `rings/dsp` and `elements/dsp` (modal and string resonators), `clouds/dsp` (granular, reverb), `warps/dsp` (cross-modulation), `stmlib/dsp` (PolyBLEP, SVF, utilities **[memory]**) |
| VCV Rack; Fundamental; Cardinal | GPL-3.0-or-later | Active | Modular engine scheduling; simple reference VCO, VCF, ADSR modules |
| Vaporizer2 (`VASTDynamics/Vaporizer2`) | GPL-3.0 | Not checked | Wavetable synth |
| SocaLabs Wavetable (`FigBug/Wavetable`) | BSD-3-Clause | Not checked | A permissively licensed wavetable synth |

No open source synthesizer that sets out to reproduce MASSIVE or ABSYNTH
was found in one search pass. Vital and Surge XT are the nearest to the
first (wavetables with a flexible modulation matrix); Odin 2 is the
nearest to the second (semi-modular routing).

### 6.3 DSP libraries

| Project | Licence | Status | What to study |
| --- | --- | --- | --- |
| DaisySP (`daisyaudio/DaisySP`) | MIT | Active | Embedded-sized modules: `Source/{Synthesis,Filters,PhysicalModeling,Drums,Effects,Control}` |
| DaisySP-LGPL | LGPL-2.1 | Last push 2023 | Csound-derived modules, kept apart for the licence |
| Soundpipe; sndkit (Paul Batchelor) | MIT; sndkit code MIT or Unlicense | GitHub copy archived; sndkit live | Many small C modules; sndkit explains each algorithm in prose |
| STK (`thestk/stk`) | STK licence (MIT-style) | 5.0.1 | Physical models and classic unit generators |
| Faust and `faustlibraries` | Compiler LGPL-2.1-or-later; libraries tagged per function (mostly STK-4.3 and MIT; `compressors.lib` mostly GPL-3.0; `aanl.lib` MIT) | Very active; 2.95.5 | Concise reference definitions of filters, oscillators, anti-aliased nonlinearities. Has a `-lang csharp` backend that emits managed class-based code (not Burst-ready as generated) and `faust2unity` (native plugin) |
| Cmajor | GPL-3.0-or-later or commercial; generated C++ from one's own code is one's own | Active | Language design for DSP graphs; a model for a graph-defined instrument |
| Airwindows | MIT | Active | Hundreds of small effects, each one idea |
| Signalsmith DSP; Signalsmith Stretch | MIT | Active | Delay and FDN building blocks; spectral time and pitch stretching |
| `chowdsp_utils` | Per module: BSD for core, math, SIMD, buffers; GPL-3.0 for the DSP modules | Active | Read for technique; DSP modules are GPL |
| `chowdsp_wdf` | BSD-3-Clause | Active | Wave digital filters for circuit-style stages |
| Freeverb | Public domain | Static | Schroeder-Moorer comb and all-pass reverb |
| zita-rev1; Dragonfly Reverb; Valley Plateau | GPL | Stable | FDN, freeverb3-based and Dattorro-plate reverbs to listen against |
| CloudSeed (`ValdemarOrn/CloudSeed`, `GhostNoteAudio/CloudSeedCore`) | MIT | Core last push 2024 | A large algorithmic reverb; the `legacy-v1` branch is in **C#** |
| HIIR (Laurent de Soras) | WTFPL | 1.50 | Polyphase IIR half-band resamplers, Hilbert transform |
| musicdsp.org | No licence stated | Live | Ideas only |
| JUCE | AGPL-3.0 or commercial | Active | Context: any JUCE-based synth inherits this |

.NET projects: NAudio (MIT, active; I/O, biquads, FFT), NWaves (MIT,
dormant since 2022; the widest pure C# DSP set), CSCore (MS-PL; mostly
I/O), MeltySynth (MIT; a pure C# SoundFont synthesizer with clean managed
voice code). None is written for Burst, and none is a dependency
candidate; NWaves and MeltySynth are readable C# references.

### 6.4 Literature

| Work | Where |
| --- | --- |
| Zavalishin, *The Art of VA Filter Design*, rev. 2.1.2 | `archive.org/details/the-art-of-va-filter-design-rev.-2.1.2` (the Native Instruments URLs now return 404) |
| J. O. Smith, online books (filters, physical audio signal processing, spectral audio) | `ccrma.stanford.edu/~jos/` |
| Välimäki and Huovilainen, "Antialiasing Oscillators in Subtractive Synthesis" (2007) | IEEE, paywalled |
| Stilson and Smith, band-limited impulse trains | `ccrma.stanford.edu/~stilti/papers/blit.pdf` |
| Huovilainen, nonlinear Moog ladder (DAFx 2004) | `dafx.de/paper-archive/2004/P_061.PDF` |
| Simper (Cytomic), linear trapezoidal SVF | `cytomic.com/files/dsp/SvfLinearTrapOptimised2.pdf` |
| Dattorro, "Effect Design" parts 1 and 2 | `ccrma.stanford.edu/~dattorro/EffectDesignPart1.pdf` |
| Parker, Zavalishin and Le Bivic, antiderivative anti-aliasing (DAFx 2016) | `dafx16.vutbr.cz/dafxpapers/20-DAFx-16_paper_41-PN.pdf` |
| Signalsmith, "Let's Write A Reverb" | `signalsmith-audio.co.uk/writing/2021/lets-write-a-reverb/` |
| Pirkle, *Designing Software Synthesizer Plug-Ins in C++* | Commercial book |

### 6.5 Reading order

1. Helm's `mopo` for the shape of a small complete engine.
2. Mutable Instruments `stmlib/dsp` and Plaits for compact, permissive,
   embedded-grade primitives. Their constraints (fixed memory, no
   allocation, small blocks) match the audio thread's.
3. Zavalishin and Simper before writing any filter.
4. Surge XT for voice-parallel SIMD, modulation routing and the breadth of
   a mature synth.
5. Vital for the wavetable oscillator and its spectral warps, before
   a wavetable instrument.
6. Dattorro and the Signalsmith write-up before the first reverb; CloudSeed
   in C# as a worked example.

## 7. Architecture

The design the engine follows. [§2](#2-what-is-built) describes the part
that exists, type by type; this section gives the whole design and the
reasoning, and each subsection ends by saying what of it is built.

### 7.1 Layers

```mermaid
flowchart TB
    subgraph Inputs
        MIDI["Sound.Midi<br/>device input"]
        SIG["Sound.Signals (deferred)<br/>control slots and source"]
        XR["XR Interaction<br/>(through Control Signals)"]
    end
    subgraph Hosts["Sound.Unity (hosts)"]
        GEN["Generator host<br/>AudioSource"]
        ROOT["Root output host<br/>(later)"]
        OFF["Offline host<br/>tests, bounce"]
    end
    subgraph Engine["Sound.Engine (unmanaged, Burst)"]
        EVT["Event queue"]
        VM["Voice manager"]
        MOD["Parameters and modulation"]
        INST["Instruments"]
    end
    subgraph Dsp["Sound.Dsp (unmanaged, Burst, no Unity audio types)"]
        PRIM["Oscillators, filters, envelopes,<br/>dynamics, delays, reverbs, shapers"]
    end
    MIDI --> GEN
    SIG --> GEN
    XR --> SIG
    GEN --> EVT
    ROOT --> EVT
    OFF --> EVT
    EVT --> VM --> INST
    MOD --> INST
    INST --> PRIM
```

| Assembly | Depends on | Holds |
| --- | --- | --- |
| `Sonosthesia.Sound.Dsp` | Nothing | Primitives as unmanaged structs with `Init`, `Reset`, `Process(block)`. No `UnityEngine.Audio`. |
| `Sonosthesia.Sound.Engine` | Dsp, Burst | Events, voices, parameter tables, instruments; the modulation matrix when it is built. |
| `Sonosthesia.Sound.Unity` | Engine, `UnityEngine.Audio`, Input System | `IAudioGenerator` components, control and real-time adapters, patches, the computer-keyboard and sequence inputs. |
| `Sonosthesia.Sound.Midi` | Unity host, the MIDI section's core and ports | Device input mapped to engine events. In its own package, `com.sonosthesia.sound.midi`. |
| `Sonosthesia.Sound.UI` | Nothing | UI Toolkit controls. In `com.sonosthesia.sound.ui` (phase 2). |
| `Sonosthesia.Sound.UI.Synth`, `.UI.Editor` | UI, Unity host | The synth panel, its binding and its Inspector (phase 2). |
| `Sonosthesia.Sound.Signals` (deferred, not created) | Unity host, `com.sonosthesia.signals` | Slot target and control source. |

The first two layers are the engine. They can be compiled and tested
without an audio device, and they are what would move to another host.

The diagram above is the design of 2026-12-11; the UI layer was added
by phase 2 and is drawn in [§2.1](#21-packages-and-assemblies).

The first three assemblies are the MIT core, in the package
`com.sonosthesia.sound`; the MIDI adapter is MIT too, in a package of its
own so that the core depends on nothing outside Unity. GPL-derived
primitives and instruments live in `Sonosthesia.Sound.Gpl.*` assemblies in
a further package that depends on the core and is never referenced by it
([§6.1](#61-licence-position)). All are embedded packages under
`Unity/Packages/` ([§4.8](#48-the-unity-project)), and
each is created only when a phase needs it. The Control Signals bridge is
not built for now: the engine takes no dependency on Control Signals.
Since 2026-12-15 both are in the same project, so the bridge can be a
package that depends on both ([§13.2](#132-still-open)).

### 7.2 Processing model

- **Blocks inside blocks.** The host asks for one mix block (256 to 1024
  frames). The engine cuts it into fixed control blocks of 32 frames
  (0.67 ms at 48 kHz) and at event timestamps. Modulators, envelopes and
  coefficient updates run once per control block. Audio paths run per
  sample inside it. Surge XT uses the same 32-frame block **[memory]**.
- **Per-sample feedback stays inside a primitive.** A filter, a feedback
  FM operator or a waveguide loop is one struct with a per-sample loop.
  Feedback between primitives costs one control block of delay unless the
  instrument is written as a fused per-sample loop.
- **Voices in SIMD lanes.** Voice state is laid out as structure of arrays
  so four voices (`float4`) run per instruction on both SSE and NEON.
  Surge XT and Vital both process voices in SIMD groups **[memory]**.
- **Scratch buffers.** Each instrument owns contiguous float buffers
  allocated at configure time. The copy into `ChannelBuffer` happens once
  per mix block.
- **Sample rate.** Nothing assumes 48 kHz. Coefficients are recomputed in
  `Configure`, which Unity also calls on a device change **[doc]**.
- **Oversampling.** Nonlinear stages run at 2x or 4x through half-band
  filters where antiderivative anti-aliasing is not enough.
- **Denormals.** Feedback paths add a tiny constant or alternate-sign
  offset, and the host sets flush-to-zero where the platform allows.

**Built:** the 32-frame control block with splits at event times,
per-sample loops inside primitives, scratch buffers with one copy per
block, coefficients from the configured rate, a constant on feedback
paths against denormals; and, since phase 3 (M14), SIMD lanes within a
note: the unison parts of one note run their oscillators and filter as
`float4` lanes ([§2.6](#26-voices)). **Not built:** lanes across notes
(a note of one voice is scalar), oversampling, flush-to-zero set by the
host.

### 7.3 Parameters and modulation

- A parameter is an index into a flat table with a range, a scaling curve
  (linear, exponential, decibel, semitone) and a smoothing time.
- A parameter is **global** (one value) or **per voice** (one value per
  voice, with the global value as the default).
- The main thread writes **targets**; the audio thread ramps towards them
  over the smoothing time, so a value updated at 60 or 90 Hz is heard as a
  continuous change.
- A **modulation matrix** holds routes of source, destination, depth and
  an optional second source that scales the first. Sources are
  envelopes, LFOs, key tracking, velocity, per-voice expression
  dimensions, macros and external control inputs. Routes are evaluated per
  control block; selected destinations (oscillator phase and frequency,
  filter cutoff) accept audio-rate modulation.
- Fixed instruments declare their parameters and routes in code. A
  graph-defined instrument ([§2.21](#221-sound-graphs-phase-9)) declares them in
  data.

**Built:** the flat table with range, taper and smoothing time
(`ParamSpec`, `ParamInfo`), targets written by the main thread and
ramped on the audio thread; a modulation matrix of eight slots
evaluated per note at the control rate, with per-note X and Y
expressions, two LFOs, velocity, key, both envelopes, the mod wheel and
four macros as sources ([§2.11](#211-modulation-and-note-expressions));
a second source per route that scales it, and per-sample ramps across
each control block for pitch, pulse width and cutoff (phase 3, M16);
ramp events that override a parameter's smoothing time for one move
(phase 4, M2); per-voice offsets on the ten modulation destinations, in
real units, ramped (phase 4, M3; [§2.11](#211-modulation-and-note-expressions)).
The wavetable instrument (phase 5, M8) has its own: sixteen routes with
scales over 23 sources (four envelopes, four modulators free or per
note, eight macros) and 38 destinations, each with a unit and a
per-voice offset ([§2.14](#214-the-wavetable-instrument-phase-5)).
**Not built:** absolute per-voice values for every parameter (the owner
chose offsets, [§13.6](#136-taken-by-the-owner-on-2026-12-15-for-phase-4)), and audio-rate modulation proper (sources
evaluated per sample, and the oscillator phase as a destination).

### 7.4 Events and timing

Every change that must be timed is an event with a timestamp in sample
frames:

```text
Event { time (frames, absolute), kind, voice or note id, parameter id, value(s) }
kinds: NoteOn, NoteOff, VoiceParameter, GlobalParameter, Ramp, AllOff
```

- The control part sends events through the pipe. The real-time `Update`
  copies them into the engine's own time-ordered queue, because pipe data
  lasts one cycle.
- `Process` splits the block at each event time. An event stamped for
  frame 137 of the block takes effect at frame 137.
- An event with time zero means "as soon as possible", which is the next
  block boundary.
- **Fixed-latency scheduling.** A live source stamps each event with its
  arrival time plus a constant delay slightly longer than one frame plus
  one block. Every event then lands at the right offset: latency is
  constant and jitter is removed. This is how plugin hosts deliver live
  MIDI.
- **Direct queue (built in phase 3, M7).** A producer writes into a
  native single-producer, single-consumer ring that the real-time struct
  drains at the start of every block, skipping the control half, the
  pipe and the wait for the next mix cycle. Unity advises against
  cross-thread communication outside the pipe **[doc]**; the answer here
  is a design that needs no lock and a test that attacks it: a second
  thread writing at 1 kHz while the instance is disabled, reset, stopped
  and finally destroyed with Play Mode, with every event counted and no
  allocation on the audio thread ([§10.2](#102-the-pipeline)). Events are
  stamped from a clock the audio thread publishes
  ([§2.3](#23-from-a-key-press-to-sound)), so fixed-latency scheduling
  still holds and live still equals offline.

The event model follows the CLAP plugin standard's process call: a
time-sorted event list per block, note identifiers, and per-note
expression and modulation **[memory]**. CLAP is a specification to learn
from here, not a dependency.

**Built:** the event type and queue, block splitting, fixed-latency
scheduling (1056 frames through the pipe), the direct queue with its
shared clock, offline equal to live on both paths. Kinds in use: note
on, note off, parameter, all off, note expression, and since phase 4
ramp (`RampParameter`, M2) and per-voice parameter (`VoiceParameter`,
M3); [§2.5](#25-the-render-loop). The generator sends the last two
through its streams and `...At` methods (M4,
[§2.3](#23-from-a-key-press-to-sound)).

### 7.5 Voices

- A fixed-capacity pool per instrument; no allocation on note-on.
- Allocation policies: oldest, quietest, same-note retrigger; mono modes
  with legato and glide.
- `NoteOn` returns a **voice identifier** to the caller. Later events
  address the voice by it, not by pitch or channel. This is the main
  departure from MIDI ([§9](#9-control-beyond-midi)). As built, the
  caller's side chooses the identifier (a counter in the generator), so
  it is returned at once with no round trip to the audio thread.
- Stolen voices fade over a few milliseconds to avoid clicks.
- Unison is a voice-level multiplier with detune, pan and phase spread.

**Built:** eight notes in nine slots, stealing with a 5 ms fade (oldest
released, then oldest) while the new note starts at once in the spare
slot (phase 3, M11), identifiers, glide, unison of up to four voices per note
with detune, pan spread and phase offsets ([§2.6](#26-voices)), and the
engine's account of each note (started, released, ended, stolen) with
its frame (phase 4, M6; [§2.4](#24-from-the-audio-thread-back)). **Not
built:** quietest-voice and same-note policies, mono and legato modes.
[§2.6](#26-voices) has the states.

The scraped resonator (phase 4, M12) has **contacts** in place of
voices: four touching in five slots, the oldest taken by a fifth with a
5 ms fade, identifiers chosen by the caller as for notes, and the same
account of each (started, released, ended, stolen), plus strikes
([§2.13](#213-the-scraped-resonator)).

### 7.6 Memory and assets

- The real-time struct is unmanaged. Large state (delay lines, wavetables,
  voice arrays) lives in native memory allocated with a persistent
  allocator in `Configure` or at creation and freed in `Dispose`.
- Wavetables and impulse data are immutable blobs built at import time by
  a scripted importer, with band-limited mip levels computed there, not at
  note-on. The repository already imports custom binary formats this way
  (XAS).
- Swapping a wavetable or a patch at run time passes a pointer through
  the pipe; the old block is freed on the control side after the real-time
  side confirms the swap.

**Built:** unmanaged state in native memory, allocated in `Configure`
and freed in `Dispose`. Since phase 5 (M2), wavetables: a scripted
importer builds every level of a `.wavetable` recipe at import into a
`WavetableAsset`, and `WavetableStore` keeps one native copy per asset,
reference counted, on the main thread ([§2.14](#214-the-wavetable-instrument-phase-5)).
**Not built:** run-time swapping (phase 5 gives each instance a bank of
descriptors written before any event names them, M6 to M10).

### 7.7 Hosts

- **Generator host (first).** A `MonoBehaviour` implementing
  `IAudioGenerator`, assigned to `AudioSource.generator`. One component is
  one instrument instance at one position in space. The generator reports
  `isRealtime` true and `isFinite` false.
- **Offline host.** Renders an instrument and an event list to a float
  array. Used by EditMode tests and to bounce reference files. It has two
  forms: the engine called directly (no Unity audio types), and the same
  generator under a manual control context to test the adapter.
- **Root output host** (phase 8: `SoundBus`). A chain of effects on what
  sources send it. It bypasses the mixer and has no place of its own. Voices
  rendered on several cores would be another use, and are not built.
- **Effect host** (phase 8: `SoundEffects`). A chain of effects as an
  `IAudioEffect` component beside an `AudioSource`
  ([§2.19](#219-modules-effects-on-any-source-and-a-shared-bus-phase-8)).

**A positioned generator** (phase 5, M1, spike 2;
[§10.16](#1016-instances-and-positioned-generators-phase-5-m1)). Unity
spatialises a generator like any `AudioSource`, and what the listener
hears can be read with `AudioListener.GetOutputData`. With spatial
blend 1, logarithmic roll-off and minimum distance 1:
- the level follows −20 log10 d within 0.1 dB from 1 to 16 m;
- the balance follows azimuth: one side silent at ±90°, equal and 3 dB
  down in front, and the same behind (no front and back);
- a stereo generator is summed to mono: panned hard left, it is heard
  6 dB down in both ears. `spread` 180 sends a hard-left signal to the
  left only, 3 dB down. An emitter's own pan therefore means nothing
  under spatial blend 1;
- the Doppler setting does not bend a generator's pitch, even at 1
  with the source moving at 40 m/s, so a Doppler effect would have to
  be the engine's;
- after a jump from left to right, the balance turns within 4 frames
  at 60 fps, as read through 4096-sample windows (85 ms) that smear it.

The phase 5 plan's spatial settings (its D17: Unity's 3D panning,
spatial blend 1, logarithmic roll-off, Doppler 0) are kept. The
fallback that would apply the gain and the pan in the engine is not
needed.

### 7.8 MIDI input

MIDI is a test harness, so the choice is by convenience on the
development platform. Unity has no built-in MIDI input that this research
found.

| Package | Platforms | Notes |
| --- | --- | --- |
| Minis (keijiro) | Windows x64, macOS, Linux x64, iOS, Android arm64, Web | Unlicense. MIDI devices as Input System devices, on top of the RtMidi package. Input only: notes, controllers, pitch bend, aftertouch. No MPE or MIDI 2.0 mentioned. Version 1.3.2 declares dependencies on `com.unity.mathematics` 1.3.2, Burst 1.8.21 and Input System 1.0.1, which may not resolve on 6.7, where Mathematics is an engine module **[web]** |
| `jp.keijiro.rtmidi` | Same | MIT, version 2.2.0, no dependencies. Low-level input and output of raw messages; the route to a driver-thread callback **[web]** |
| DryWetMIDI (melanchall) | Device API on Windows and macOS only | MIT. Strong MIDI file support, useful for playing test sequences offline **[web]** |
| MIDI Plugin for Mobile and Desktop (kshoji) | Includes Android Bluetooth | Paid Asset Store package; MPE marked experimental **[web]** |

Recommendation of 2026-12-11: `jp.keijiro.rtmidi`, polled once per frame, with
a small parser of raw messages in the `Sound.Midi` adapter. It has no
dependencies to resolve and gives raw bytes, which is all the adapter
needs. Minis is the fallback if the RtMidi wrapper proves unusable on 6.7.
**Built:** phase 1 (M11) installed `jp.keijiro.rtmidi` 2.2.0 from the npm
scoped registry; it resolved on 6000.7.0f1 with no other package, and
`com.sonosthesia.sound.midi` polled it once per frame. Minis was not
needed. **Since phase 3 (M8)** the component sets `MidiIn.MessageReceived`
instead: RtMidi calls it on its own thread, which parses, maps and
writes to the generator's thread ring ([§2.3](#23-from-a-key-press-to-sound));
the callbacks of all ports take one spin lock, which the main thread
also takes to release notes (never the audio thread).
**Since 2026-12-23** the ports, the parser and the thread they run on
are the MIDI section's ([Design](../MIDI/Design.md) §7), which had grown
the same code; `MidiSynthInput` is a receiver on that thread. The arrival
is stamped when the message reaches it, on the Profiler's clock, and not
taken from the message, whose time is on its input's clock. MIDI on a standalone
Quest is unverified and is not needed so far; VR scenes use the
engine's own control model ([§9](#9-control-beyond-midi)). MPE, if wanted
later, is a small amount of channel bookkeeping over the same raw
messages.

### 7.9 Testing

- **Unit tests on primitives**, in EditMode, with no audio device:
  impulse and step responses, filter magnitude against the analytic
  response, envelope timing to the sample, oscillator frequency and DC.
- **Aliasing measurements.** Render a sweep, take a spectrum, and report
  the strongest component that is not a harmonic.
- **Golden renders.** A patch and an event list rendered offline, compared
  to a stored file within a tolerance. They catch unintended changes.
- **Real-time safety checks.** Zero managed allocation over a long render;
  no denormal slow-down on a decaying tail; worst-case block time, not the
  average.
- **Benchmarks.** Voices at a fixed CPU budget, per instrument, per
  platform, recorded in the phase document.

## 8. Primitive catalogue

The primitives the engine is meant to offer. Tiers: **P1** needed by the
first synthesizer, **P2** by modulation, effects and a wavetable
instrument, **P3** later. The reference column names where the algorithm
is described. Entries are from memory of the literature and are checked
when each primitive is implemented.

**Built so far** (all P1): the sine and phase accumulator; saw and
pulse with the four-sample PolyBLEP of the integrated cubic B-spline
(phase 3, M13), triangle with the four-sample PolyBLAMP (phase 7, M6); white noise; the one-pole
low-pass; the trapezoidal state variable filter; a four-pole nonlinear
ladder (a P2 entry, brought forward); the ADSR; an LFO; a linear
smoother. Phase 2 added a fractional delay line, a stereo chorus, a
feedback delay and the reverb (a feedback delay network), and a second
LFO per note ([§2.10](#210-stereo-and-effects)). Phase 5 added, so far,
the wavetable and its warps (M2, M3), the breakpoint envelope, the step
modulator and five LFO shapes (M4), and the comb, the drive filter, the
shapers, the EQ sections and the noise tilt (M5)
([§2.14](#214-the-wavetable-instrument-phase-5)); the rows marked
**Built** say which. Phase 8 added a cascade of
multiples, grains of a cycle and of a sample, a frequency shifter, a filter
with something in its loop, a table shaper and nine effects
([§2.19](#219-modules-effects-on-any-source-and-a-shared-bus-phase-8),
[§2.20](#220-the-semi-modular-instrument-phase-8)). Everything else in the tables below is not built.

### 8.1 Generators

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Sine, phase accumulator | P1 | Polynomial or table lookup |
| Saw, pulse, triangle (virtual analogue) | P1 | PolyBLEP and PolyBLAMP (Välimäki and Huovilainen 2007); for saw and pulse the four-sample integrated B-spline PolyBLEP (Välimäki, Pekonen and Nam, JASA 2012). Built. 2x oversampling with a polyphase half-band IIR (de Soras, HIIR) was the next option and was not needed |
| Hard sync, pulse-width modulation | P2 | minBLEP (Brandt, "Hard sync without aliasing") |
| White noise | P1 | Xorshift or PCG per voice |
| Pink, brown, velvet, sample-and-hold, crackle | P2 | Filtered white (Kellet); Voss-McCartney; sparse impulses. A tilt only is built (phase 5, M5): `NoiseColour`, white through one-poles from dark to bright |
| Wavetable with morph position | P2 | Mip-mapped frames, cubic interpolation across frames and samples. **Built** (phase 5, M2 and M3): one level per octave built at import by FFT truncation; harmonics allowed up to the sample rate less 20 kHz; levels 1 to 3 read through a 12-tap Kaiser-windowed sinc, the others with four-point Hermite; level 0 never read; frames and levels crossfaded linearly ([§2.14](#214-the-wavetable-instrument-phase-5)) |
| Wavetable warps (bend, sync, formant, mirror, phase distortion) | P2 | Phase remapping before lookup. **Built** (phase 5, M3): Bend, Sync, Mirror, Squeeze, Spectrum, each map smooth in slope, the level following the warped phase's slope ([§2.14](#214-the-wavetable-instrument-phase-5)); no formant warp |
| Supersaw and unison stacks | P2 | Detuned stack with high-pass (Szabo, "How to Emulate the Super Saw"). Unison of up to four voices built (§2.6); no high-pass, no supersaw detune curve |
| FM and phase modulation operators, feedback operator | P2 | Chowning; six-operator algorithms as in the DX7 |
| Sample and loop playback | P2 | Hermite or windowed-sinc interpolation |
| Additive, harmonic editing | P3 | Inverse FFT or oscillator bank |
| PADsynth | P3 | Nasca's algorithm (band-spread harmonics, inverse FFT) |
| Plucked string, waveguide | P2 | Karplus-Strong; extended by Jaffe and Smith |
| Modal resonator bank | P3 | Parallel band-pass resonators, struck or bowed |
| Granular (file and live input) | P3 | Windowed grains with scatter in time, pitch and position |
| Formant, vocal (FOF, VOSIM) | P3 | Rodet; Kaegi and Tempelaars |
| Chaotic and noise-driven oscillators | P3 | Lorenz, logistic map, with band limiting |
| Vector and wave-terrain synthesis | P3 | Two-dimensional table lookup |

### 8.2 Filters

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| One-pole low-pass and high-pass, DC blocker | P1 | Topology-preserving one-pole (Zavalishin) |
| State variable filter: LP, HP, BP, notch, peak, all-pass | P1 | Trapezoidal SVF (Simper, Cytomic; Zavalishin) |
| Biquad set: shelves, peaking, notch | P2 | RBJ audio EQ cookbook. **Built** (phase 5, M5): `Biquad`, low shelf, peak and high shelf (slope 1), transposed direct form II, coefficients computed in double and run in float ([§2.14](#214-the-wavetable-instrument-phase-5)); no notch |
| Transistor ladder, 12 and 24 dB | P2 | Huovilainen nonlinear model; zero-delay form (Zavalishin) |
| Diode ladder, Sallen-Key (MS-20 style), OTA | P3 | Zavalishin; Pirkle application notes |
| State variable filter with drive | P2 | Zavalishin, "The Art of VA Filter Design", nonlinear SVF. **Built** (phase 5, M5): `DriveFilter`, tanh on the driven input and on the band-pass state after each linear step (not solved inside the loop) |
| Comb, feed-forward and feedback, tuned | P2 | Fractional delay with damping (Smith, "Physical Audio Signal Processing"). **Built** (phase 5, M5): `CombFilter`, feedback only, a Hermite read of 2048 samples, a trapezoidal one-pole in the loop whose phase delay is taken off the delay so the first peak stays in tune |
| All-pass, Schroeder and nested | P2 | Building block for phasers and reverbs |
| Formant filter bank | P3 | Parallel band-pass with vowel tables |
| Crossover | P2 | Linkwitz-Riley, for multiband processing |
| Half-band resampler | P2 | Polyphase all-pass IIR (de Soras, HIIR) |
| Fractional delay interpolators | P1 | Linear, Hermite, Thiran all-pass |

### 8.3 Modulators

| Primitive | Tier | Notes |
| --- | --- | --- |
| ADSR with curved segments | P1 | Exponential segments, retrigger and legato modes |
| LFO | P1 | Shapes, tempo sync, phase, fade-in, per-voice or global |
| Multi-stage breakpoint envelope | P2 | Loop and sustain points, per-point curve; ABSYNTH-style envelopes need this. **Built** (phase 5, M4): `BreakpointEnvelope`, eight points, exponential curves, re-aimed with no jump when the point approached changes |
| Step sequencer and pattern modulator | P2 | As MASSIVE's Stepper and Performer. **Built** (phase 5, M4): `StepModulator`, sixteen steps with glide, free or at sixteen tempo divisions |
| Envelope follower | P2 | Peak and RMS, attack and release |
| Random: sample-and-hold, smooth noise | P2 | **Built** (phase 5, M4) as `Lfo` shapes, with ramps and square, seeded xorshift32 |
| Slew limiter, lag, quantiser | P1 | |
| Macro controls | P2 | One source fanned out to several destinations. Built: four macros as slot sources ([§2.11](#211-modulation-and-note-expressions)) |
| Key, velocity, per-voice expression sources | P1 | Built: `Velocity`, `Key`, `NoteX`, `NoteY` |

### 8.4 Dynamics

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Compressor | P2 | Log-domain detector and gain computer (Giannoulis, Massberg and Reiss) |
| Peak limiter, no look-ahead | Built (phase 3, M10) | `PeakLimiter`: stereo-linked, instant attack, exponential release (100 ms), ceiling -1 dBFS; the gain is exactly 1 under the ceiling. The engine's last stage |
| Limiter with look-ahead | P2 | Cleaner on transients than the peak limiter, at the cost of latency |
| Gate, expander | P3 | |
| Multiband compressor | P3 | Crossover plus compressors |
| Transient shaper | P3 | Difference of fast and slow followers |

### 8.5 Nonlinear

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Soft and hard clip, tanh, asymmetric shapers | P2 | Antiderivative anti-aliasing (Parker, Zavalishin and Le Bivic). **Built** (phase 5, M5): `Shaper` `Drive`, tanh with first-order antiderivative anti-aliasing; no hard clip, no asymmetric shaper |
| Wavefolder | P2 | Folding functions with anti-aliasing. **Built** (phase 5, M5): `Shaper` `Fold`, a sine folder with first-order antiderivative anti-aliasing |
| Bit and sample-rate reduction | P2 | **Built** (phase 5, M5): `Shaper` `Crush` |
| Chebyshev and table shapers | P3 | |
| Tube and diode stage models | P3 | Wave digital or Newton-solved stages |
| Ring modulation, frequency shifter | P2 | Hilbert pair for the shifter |

### 8.6 Delay, modulation and space

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Delay: stereo, ping-pong, tempo-synced, filtered feedback | P2 | Stereo with filtered feedback built: `StereoDelay` ([§2.10](#210-stereo-and-effects)) |
| Chorus, flanger, ensemble, vibrato | P2 | Modulated fractional delays. Built: `StereoChorus`, `FlangerModule` ([§2.19](#219-modules-effects-on-any-source-and-a-shared-bus-phase-8)) |
| Phaser | P2 | All-pass cascade with feedback. Built: `PhaserModule` |
| Tremolo, auto-pan, rotary | P3 | |
| Algorithmic reverb, plate | P2 | Dattorro, "Effect Design, Part 1". Built: `PlateModule` |
| Algorithmic reverb, feedback delay network | P2 | Jot; Signalsmith's reverb design write-up. Built: `FdnReverb` |
| Simple reverb | P1 optional | Freeverb (Schroeder-Moorer) |
| Shimmer and pitch-shifting feedback | P3 | Built with grains: `GrainDelayModule` |
| Convolution reverb | P3 | Partitioned FFT |
| Parametric EQ | P2 | Biquads or SVF |

### 8.7 Exotic processors, to be planned

Each needs its own design note before work starts.

- **Spectral:** STFT freeze, blur, spectral gate, bin shifting, spectral
  morph between two sources, phase vocoder time and pitch.
- **Granular delay and clouds:** live-input granulation with scatter,
  as in ABSYNTH's Aetherizer and Mutable Instruments Clouds.
- **Resonator and comb banks:** tuned parallel combs and resonators
  excited by any input, as in ABSYNTH's Resonators and Multicomb.
  **Built so far** (phase 4, M11), as primitives for the scraped
  resonator of phase 4 (the instrument is M12):
  - `ModalBank`: up to 32 modes over memory the caller gives, four to a
    `float4`. Each mode is a decaying complex phasor,
    z[n] = r e^(iω) z[n−1] + g x[n], heard as Re z: the update is a
    rotation scaled by r, so changing ω moves the phase and leaves the
    amplitude alone, which the direct form (two stored outputs that
    imply an amplitude for the old ω) does not. r = 10^(−3 / (T60 fs))
    gives 60 dB in T60; an impulse of 1 peaks at the gain g on its first
    sample. Each mode takes a weighted sum of up to eight inputs (the
    weights are where a contact touches the body) and its own left and
    right gains; a mode at or above 0.45 fs, or at 0 Hz, is silent. The
    bank keeps each mode's peak until cleared. States under 1e−20 after
    a block are set to 0, so a tail never enters denormal range. It was
    derived here. M. Mathews and J. O. Smith, "Methods for synthesizing
    very high Q parametrically well behaved two pole filters" (2003),
    read in phase 7, has the same rotation and gives the same reason for
    it. It differs in two ways. It hears the imaginary part, so a strike
    starts from 0 and not at its peak, a softer first sample. And it
    computes in 64 bits, offering two other forms for shorter words;
    the bank computes in 32 and meets its measured targets.
  - `ScrapeExciter`: one contact's excitation. White noise, held for
    1/rate seconds with a rate from 60 Hz at speed 0 to 15.4 kHz at
    speed 1 (eight octaves), crossfaded with the raw noise by the
    roughness; the one-pole low-pass with a cutoff from 200 Hz to
    18 kHz (6.5 octaves); a gain of pressure × speed. Speed and pressure
    move linearly across each block from their last values, so the gain
    has no step at a block boundary; the cutoff and roughness are set
    per block. At speed 0 the output is exactly 0. The reading of a
    rough profile at the contact's speed is the idea of van den Doel,
    Kry and Pai, "FoleyAutomatic" (2001), read in phase 7. Theirs differs
    in three ways. The profile is fractal noise (a power spectrum that
    follows a power of the frequency, which is their roughness) through
    a resonant filter whose frequency follows the speed, so a scrape has
    a pitch that moves; here a held noise and a low-pass do that work,
    with no peak. The loudness follows √(speed × force), the friction's
    power; here pressure × speed, which is quieter at slow and light
    contacts. And a hard strike is a burst of impulses at the first
    modes' frequencies within 15 ms. None was adopted: the owner
    is satisfied with the resonator. They are the first things to try if
    a scrape should sound more like a given material.
  - Measured in [§10.12](#1012-the-resonators-primitives-phase-4-m11).
  - Since M12, the bank's weights can also ramp linearly across a
    control block (`StartRamps`, `RampWeight`: each weight's target and
    step, the weight sounding at a sample being the target less the
    step times the samples still to go), so a contact that moves along
    the body leaves no steps. The instrument built on both is
    [§2.13](#213-the-scraped-resonator).
- **Waveguide effects:** a string or tube model with movable pickups, as
  in ABSYNTH's Pipe.
- **Vocoder:** channel vocoder; formant shifting.
- **Physical models:** bowed and struck strings, tubes, membranes, modal
  objects driven by physics contacts or hand motion.
- **Feedback networks:** matrix-mixed delay networks with nonlinear
  elements.
- **Scanned and wave-terrain synthesis** driven by geometry from
  Reactive Geometry.
- **Audio-rate modulation by external signals**, including a generator
  nested inside another.

## 9. Control beyond MIDI

### 9.1 What MIDI 1.0 cannot express

- Values are 7-bit, with 14-bit pairs for a few controllers.
- A note is identified by channel and key. Two voices on the same key on
  one channel cannot be addressed separately.
- Per-note expression needs MPE, which spends a channel per note and gives
  three dimensions.
- A sound with no "note" (a drone shaped by a hand, a contact that scrapes
  for as long as it lasts) has to be forced into note-on and note-off.

### 9.2 What the engine offers instead

| Capability | Engine | MIDI mapping |
| --- | --- | --- |
| Value resolution | 32-bit float | 7 or 14 bit, scaled |
| Voice identity | Handle from `NoteOn` | Channel and key |
| Per-voice parameters | Any parameter marked per voice | MPE: pitch bend, pressure, CC 74 |
| Timing | Sample frame | Arrival time, fixed-latency scheduled |
| Continuous streams | Targets with ramps, per frame or faster | Controller messages |
| Pitch | Hertz or fractional semitone | Key plus bend |
| Voice lifetime | Explicit start, sustain as long as driven, release | Note-on to note-off |
| Number of controls | Unlimited named parameters | 128 controllers |

MIDI devices map onto this model through one adapter. MPE and MIDI 2.0
per-note controllers map onto per-voice parameters without loss.

The last row of §9.1 is the scraped resonator (phase 4, M12): a contact
is neither a note nor a controller. It begins where it touches, moves
by speed, pressure and position streams for as long as it lasts, and
ends with a fade while the body rings on; strikes land on their exact
frame ([§2.13](#213-the-scraped-resonator)).

Built so far: the voice handle, sample-frame timing, float targets with
ramps, and two per-note expressions (X and Y) that any slot can route
([§2.11](#211-modulation-and-note-expressions)); the on-screen keyboard
drives them from drags. Phase 4 added, in the engine, ramp events whose
length the sender chooses (M2) and per-voice offsets on the ten
modulation destinations in real units (M3): "per-voice parameters" in
the table above are these offsets; and the generator's streams and time
offsets (M4, [§2.3](#23-from-a-key-press-to-sound)): a script moves six
voices' pitch, cutoff, level and pan every frame, each voice
independent. Phase 5 (M8) gives the wavetable instrument an offset
on every one of its 38 destinations, under the same rules
([§2.14](#214-the-wavetable-instrument-phase-5)): oscillator pitches,
positions, warps and levels, cutoffs, resonances, the audio-rate
amounts, feedback, inserts, pan, detune and the modulators' rates. The MIDI input does not read MPE.

### 9.3 Control Signals bridge

**Deferred (owner, 2026-12-11).** The engine has no dependency on Control
Signals for now, and nothing below is built or scheduled. The engine's
event and parameter API ([§9.2](#92-what-the-engine-offers-instead)) is
the only control surface until the owner reopens this. The design is kept
here because it shows that API is enough to carry the bridge later. It
is listed in the [Backlog](Backlog.md).

The slot contract already carries what the engine needs
(Control Signals [Design](../ControlSignals/Design.md) §10.2):

- a `SynthControlSlots` component implements `IControlSlotTarget`. Slot
  names resolve once to parameter indices, which serve as handles;
- `IControlSlotWriter<float>.Write(handle, value)` sets a parameter
  target. The control graph evaluates once per frame in `LateUpdate`, and
  the engine ramps between frames;
- `IControlEventSlotWriter<float>.WriteEvent(handle, timeOffset, payload)`
  becomes a timestamped engine event. `timeOffset` carries sub-frame
  timing, so an onset detected in an XAS file can trigger a voice at the
  right sample;
- in the other direction, a `SynthControlSource` implements
  `IControlSource` and publishes voice levels, envelope stages and band
  energies that the real-time part sends back through the pipe. Geometry
  can then follow the synth's internal state, not only its input.

XR interaction reaches the synth the same way, as one more control source
([XR Interaction](../XRInteraction/Overview.md) §1).

### 9.4 Rate mismatch

Control arrives at the display rate (60 to 120 Hz); audio runs at 48 kHz.
Three measures keep that inaudible:

1. every continuous parameter is ramped over at least one control frame;
2. fast gestures are sent as events with time offsets when the source
   knows them (physics contacts, analysed onsets);
3. where a control must run at audio rate (a bow velocity, an excitation
   signal), the source is itself a generator or a short buffer written
   each frame and read with interpolation.

Built (phase 4): measure 1 as streams whose ramp is the time since
their last send, so a value moves for the whole frame
([§2.3](#23-from-a-key-press-to-sound), M4), with the zipper measure of
[§10.11](#1011-control-at-60-hz-phase-4); measure 2 as `FrameAfter` and
the `...At` methods. Measure 3 is not built.

**Physics contacts** (phase 4, M15, the `ScrapeTable` scene,
[§2.8](#28-inputs)). A collision callback runs inside a physics step,
and there `Time.time` reads that step's time: it equals
`Time.fixedTime` (measured: the difference was exactly 0 in every
callback of four strikes). The steps of a rendered frame lie between
the previous frame's time and this one's. So a landing is stamped with
`Time.fixedTimeAsDouble` in the callback and sent in the next `Update`
at `FrameAfter(fixedTime − previous frame's time)`: the offset is
positive, at most one frame, and the spacing of the steps is kept in
samples. Measured with a 4 ms physics step at 15 frames a second: two
marbles landing 12.0 ms of physics apart in one frame were sent 576.0
samples apart (offsets 44.8 and 56.8 ms) and the engine struck at
exactly the frames sent; `ScrapeTableStrikesKeepTheirPhysicsSteps`
checks it. The phase 4 plan (§5.7) gave the offset as `Time.fixedTime −
Time.time`, which is 0 in a callback; an offset from the end of the
frame (`fixedTime − Time.time` read in `Update`) would be negative and
`FrameAfter` clamps negative offsets at half the lead, which would
crowd the steps of a long frame together. The price is a delay: a
strike sounds up to one frame plus the latency after its step, where
an offset from the frame's end would have been up to half the lead
early and then clamped.

**Physics as a source in the environments** (phase 5, M17 to M19,
[§2.16](#216-the-environments-phase-5)). The three environments use
physics three ways, and what each showed:

- **Contacts timed from their steps** work as in `ScrapeTable`, shared
  as `StepStrikes`: in every check (`Drift`'s chime and its stamped
  pair, `Orbits`' forced collision, `Storm`'s debris) each strike was
  struck at the frame sent, with its offset inside its frame, the
  machine locked or not; with the machine locked, frames of up to
  330 ms were seen and the offsets stayed inside them.
- **Free motion is a poor instrument.** `Orbits`' bodies under the
  attractors' pull alone fell onto them or parked in their cores; the
  bodies are held to rings by a spring and a speed governor, and the
  physics only bends their paths and finds their collisions. `Storm`'s
  balls, thrown by an impulse, needed a dished floor and plates on the
  lines of the throw before the hanging plates were struck at all.
  What the physics gives is the events and the irregularity; where they
  happen has to be designed.
- **Contacts are many.** A ball bouncing strikes at every landing: the
  `Storm` floor took about twelve strikes a second at energy 1 until a
  ball was limited to one strike in 0.1 s and its bounciness lowered,
  and it still takes most of them. A resonator struck that often is a
  texture, not a series of hits; the floor's flash had to be dimmed for
  the same reason.
- **A threshold on impulse separates touch from rest**, and needs
  measuring per scene: 0.004 N·s for `Drift`'s light rods, 0.02 for
  `Orbits`' bodies, 0.15 for `Storm`'s steel balls, whose resting
  contacts report 0.06 to 0.1.

## 10. Measurements

Numbers on record, with the decision each one supports. All are from
phase 1 unless a row says otherwise; the full tables and the method of
each are in the
[phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) §10.

**Conditions.** A headless Editor on the development machine (Intel
i7-11800H), Windows, 48 kHz, Burst on, unless the section says
otherwise. [§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6)
adds windowed Editors and a Windows player (phase 3). Nothing has been
measured on a phone or a headset.

### 10.1 Burst against C++

The same three kernels were written in Burst C# and in C++ (MSVC and
clang-cl, precise and fast float modes), called once per block, and
compared sample by sample before being timed. Nanoseconds per voice per
sample, best build of each:

| Kernel | Burst | C++ | Ratio |
| --- | --- | --- | --- |
| K1: 64 voices, PolyBLEP saw into the SVF | 2.36 | 2.33 | 1.01 |
| K2: 16 voices, four-pole ladder with `tanh` per stage | 25.51 | 20.76 | 1.23 |
| K3: eight-line feedback delay network | 24.47 | 11.47 (MSVC) | 2.13 (1.11 against clang-cl) |

The rule set beforehand was to stay with Burst unless it was slower by
more than a factor of 1.5. K3 failed it against MSVC. The owner accepted
the result on 2026-12-12 and kept Burst: the kernel costs 0.12 % of a
core, and against the compiler built on the same back end as Burst the
gap is 1.11.

**Why MSVC did better on K3** (phase 3, M15). The listings show it. The
kernel keeps eight read positions in an array in its state, adds one to
each per sample and stores it back. LLVM, under Burst and under
clang-cl alike, vectorises the address computation: every sample it
loads the eight positions with one 32-byte load right after the
previous sample stored them with eight 4-byte stores. A load that spans
several smaller stores cannot be forwarded from them, so the loop waits
for the stores to reach the cache on every sample. It then moves the
addresses from the vector registers to general registers one by one.
MSVC compiles the same loop as scalar code, which forwards normally.
Two changes to the C# kernel, both leaving its output identical
(0 difference from MSVC `/fp:precise`, as before):

| Change | K3 scalar, Burst Strict, ns per sample | Against the step before |
| --- | --- | --- |
| None (rebuilt DLLs, same session) | 23.15 | |
| 1. Positions in locals for the block, written back at its end | 16.32 | 1.42 x |
| 2. Line starts and lengths in locals; one pointer per line and sample, read then written | 13.28 and 15.00 (two runs) | 1.23 x |

MSVC `/fp:precise` measured 10.55 to 12.17 in the same runs, so the gap
is now 1.14 to 1.23 (it was 2.19 in the same session), inside the rule.
Burst's fast float mode gave 7.6 to 8.1, faster than any C++ build (its
output differs by 1.2e-7). clang-cl stays at about 20: the C++ kernels
were not changed, so that the comparison keeps its starting point. The
`float4` form of K3 was not changed (Burst 24.9, MSVC SSE 10.0).
Conditions: windowed Editor, unfocused, machine locked, 256-frame
blocks, 20 measurements after 3 warm-ups.

`FdnReverb`, the engine's reverb, was not changed. Its delay lines are
separate `DelayLine` structs with power-of-two masks, and Burst compiles
its `Next` to scalar loads and stores per line, with no vector load over
stored positions: the stall that the two changes removed is not there.
Keeping its positions in locals would also need a block interface, since
it is called once per frame. The effects speed figure stays as in §10.3.

The C++ kernels are loaded with `LoadLibraryW` and called through Burst
function pointers, because `[DllImport]` locks the DLL until the Editor
quits. The scalar K1 kernel uses the engine's `PolyBlepOscillator`, so
since phase 3 (M13) it runs the four-sample BLEP, and its C++ form was
changed to match (M15); the K1 row above was measured with the
two-sample BLEP, which the `float4` K1 kernels still use.

### 10.2 The pipeline

| Question | Result | Consequence |
| --- | --- | --- |
| Managed allocation on the audio thread | 0 `GC.Alloc` over 1094 Profiler frames (probe) and 17 542 frames (synth) | Principle 2 holds. Measured per thread with the Profiler: `GC.GetAllocatedBytesForCurrentThread` returned 0 for everything and proved nothing |
| Delay from a main-thread send to the block that applies it | 15 to 27 ms, median 20.5 ms, at 256, 128 and 64 frames alike; 26.6 ms at 1024 | The buffer stays at 256: smaller blocks miss none but gain nothing. Blocks are rendered in bursts about 10 ms apart at every size |
| Classic against Enhanced foundation | Equal at 256; Classic delivers about 9 600 frames per second at 128 and 64 | Enhanced |
| Pipe capacity | 10 000 messages in one frame, none refused, 21.9 ms of main-thread time | No batching needed |
| DSP time gaps | 0 in six runs of five minutes | |
| `ChannelBuffer` indexer | About 2 ns per sample | Render to scratch, copy once per block |
| Denormals | Flush-to-zero and denormals-are-zero are off on the audio thread; a block took 83.4 µs with denormal states against 5.0 µs | A constant of 1e-18 on every feedback path |
| Offline against live | Identical when both run Burst code; Mono's `math.sin` differs in 10 361 of 48 000 samples | Tests compare Burst with Burst |
| `AudioSettings.Reset`, domain reload | Dispose the instance and stop the source | The component plays again on `OnAudioConfigurationChanged` |
| Notes across `AudioSettings.Reset` (phase 3, M12): four notes held, two from the on-screen keyboard (one dragged), one from the computer keyboard (a keyboard device added by the test), one from a MIDI port's thread; one on-screen note released straight after the reset | The other three sounded again with their identifiers (1, 3, 4) and velocities, the dragged note's X and Y (0.018, 0.188) were sent again, the released note was not restarted, and the three releases left no voice and no held note | Held notes continue; they restart from their attack |
| Direct path (phase 3, M7): the shared clock over five minutes, read from the main thread every frame (17 977 readings) and from a second thread every millisecond (221 938) | No reading went back. Per block, the clock's offset moved by 0 frames at the median, 10 at p99 (0.21 ms), 34 at p99.9, 62 at most (1.3 ms), apart from one rise of 254 frames as the first burst arrived. Blocks start 246 frames (median) and up to 689 below the clock: the bursts | Stamps from the clock jitter by well under the 3 ms target |
| Direct against pipe, same session, live notes and stamps sent from `Update` (M7) | Pipe, 1056 frames ahead: smallest margin 544, median 1056; stamp to block median 4.6 ms, p99 11.2. Ring, 512 frames ahead: smallest margin 264, median 634; stamp to block median 4.9 ms, p99 10.8. No late event on either | The ring is reached at the next block, not the next mix cycle; its smallest margin (264 of 512) leaves room to schedule closer, which M9 decides |
| Ring safety (M7): a second thread writing at 1 kHz for two minutes while the instance was disabled and enabled 31 times, reset by `AudioSettings.Reset` 31 times and stopped 30 times, then Play Mode exited under it | 121 226 attempts: 118 865 applied, 1104 dropped as written for an instance that had ended, 931 refused with no instance live, 326 left unread when Play Mode ended, 0 refused as full; no crash; 0 `GC.Alloc` on the audio thread over 6625 Profiler frames | The direct path is used for MIDI at M8 |

### 10.3 The synthesizer

| Target | Result | Met |
| --- | --- | --- |
| Total latency under 20 ms, jitter under 3 ms | Since phase 3 (M9): MIDI reaches the engine 8 ms after it arrives, with no jitter from the synthesizer; the keyboards 8 ms after the frame that reads them (8 to 25 ms from the press). Before, 22 to 39 ms. The output path is not measured (owner's loopback check), so the total is not known | MIDI: to the engine, yes. Keyboards: no (one frame of jitter) |
| Timing correct to the sample | Offline: yes. A live sequence equals its offline render bit for bit; live notes arrived with a margin of at least 32 frames | Yes |
| No clicks | A stolen voice fades over 5 ms (largest step 0.042, against 0.340 before the fade was added); parameters are smoothed. The owner heard nothing amiss (2026-12-24) | By machine |
| Aliasing: no non-harmonic component above -60 dB below 10 kHz, up to note 84 | Since phase 3 (M13, the four-sample PolyBLEP): -83.9 dB at note 84, -81.8 at 96 and under -86 at 108, saw and pulse alike, through the voice with the filter open. Before: -61.6 dB at note 72, -58.0 at 84, about -53 above. The cost: harmonics near 10 kHz 2.4 dB under the ideal saw's (1.2 before), near 15 kHz 5.7 (2.9), near 20 kHz 10.6 (5.3) | Yes |
| Eight voices under 5 % of one core | Offline 0.72 % (SVF) and 3.35 % (ladder); live median 0.57 % and 2.82 %, longest ladder block 4.4 % | Yes |
| No drop-outs | The audio path was clean for thirty minutes in phase 1, but 108 and 1276 events arrived late after main-thread stalls of up to 737 ms. Phase 3 (M4, three thirty-minute runs, Profiler off): the stalls come with Windows' display-off state on an unattended machine (up to 845 ms, 20 to 40 s apart, none before the display went off); with the display kept on there was no frame over 34 ms, headless or windowed, and no late event or gap. No run had a late event; whether the audio itself pauses while the display is off was not measured | Yes while the display is on |

The ladder's `tanh` is an approximation (error 3.9e-8): with
`math.tanh` the ladder ran at 16 times real time and failed its speed
test.

### 10.4 The interface (phase 2, stage A)

No performance numbers were taken. What was learnt, from the
[phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md) §11:

- an unfocused windowed Editor gave 17, 2 and 15 late events in three
  runs of the live tests, so phase 2 ran them headless. Phase 3 (M1)
  found the cause in the scheduling margin, not the focus
  ([§4.8](#48-the-unity-project)): the live tests now pass in
  a windowed, unfocused Editor (three runs in a row on 2026-12-14);
- screen captures must come from a windowed Editor: headless drops most
  glyphs;
- UI assemblies hold no static fields, so that entering Play Mode
  without a domain reload works;
- a stepped parameter is snapped before it is sent
  (`FromNormalised(29/48)` gave 4.9999995).

### 10.5 Effects (phase 2, stage C)

Measured by `EffectPrimitiveTests` and `EffectTests` on 2026-12-13, same
conditions as above.

| Question | Result |
| --- | --- |
| Golden equality, effects off and centre pan | Both channels bit-identical to the phase 1 engine (`ebb8bdf`), for the block-invariance sequence at host blocks 256 and 37 and for 4.5 s of the default loop |
| Each effect at mix 0 | Bit-identical to the effect off |
| Block-size invariance, all three effects on, switched on and off mid-sequence | Host blocks 37, 64 and 1024 equal 256 bit for bit, both channels |
| Live against offline, all three effects on | 288 256 frames, 101 events, both channels bit-identical, 0 late |
| Whole delays (2, 480, 12 000, 96 000 samples) | The impulse lands on its sample |
| Fractional delays (333.91, 1000.37, 2400.5) | Within 0.01 sample, by the phase of a 300 Hz sine and by the signed centroid of an impulse |
| Delay feedback 0.3, 0.7, 0.95 | Each echo's sum is the previous one's times the feedback, within 0.001 |
| Chorus sweep, depth 0.25 and 1 at 0.5 and 2 Hz | Measured tap delay within 0.01 sample of the LFO's; the extremes seen by impulses 25 ms apart within 3 samples of 8 ms ± 5 ms × depth |
| Reverb decay time (Schroeder, −5 to −35 dB) | Primitive: 0.806 s for 0.8 s, 3.998 s for 4 s. Through the synth: 1.039 s for 1 s, 2.417 s for 2.5 s |
| Reverb at its largest settings (decay 10 s), 10 s of full-scale 1 kHz square | Peak 1.37, finite |
| Reverb tail slow-down (the phase 1 denormal test) | 120 chunks of 0.25 s, median 6.3 ms, slowest 12.3 ms; none over 3 × median |
| Switching an effect off while a note sounds | Largest sample step during the 20 ms fade 0.0288, against 0.0288 after it (sine at 440 Hz) |
| Speed, eight ladder voices, all three effects on | 24 × real time (4.1 % of one core, offline). Without effects, eight ladder voices now run at 29 × |

### 10.6 Modulation (phase 2, stage D)

Measured by `ModulationTests`, `SynthHostTests` and `SynthPanelTests` on
2026-12-13, same conditions as above.

| Question | Result |
| --- | --- |
| Golden equality, no slot active | Both channels still bit-identical to `ebb8bdf`; slots with a source or a destination at `None`, a macro moved and an expression sent leave a render bit-identical |
| An expression reaches only its note | Two notes on key 60, X routed to `Pitch` at 0.5, X = 1 sent to one: that note measures 523.25 Hz, the other stays at 261.63 Hz |
| Expression smoothing, 0 to −0.8 | −0.427 after 10 ms, −0.773 one control block before 20 ms, −0.800 at 20 ms |
| Each source moves `Pitch` by its value times 24 semitones × amount | Velocity, key, both envelopes, X, Y, mod wheel, the four macros; LFO 1 and LFO 2 sweep at their rates, LFO 2 restarts with each note |
| Each destination moves what it names | A slot from velocity 1 at amount 0.25 against a render that makes the same change directly: largest sample difference 0 for the eight parameter destinations; 8.3e-7 for `Level` (against oscillator 1's level × 1.25); for `Pan`, the right channel unchanged and the left at 0.75 |
| Eight slots on one destination; clamping | The contributions add; results clamp at the parameter ranges; `Level` never goes below silence |
| Block-size invariance with slots and expression events | Host blocks 37, 64 and 1024 equal 256 bit for bit, both channels |
| Live against offline, four slots (X to pitch, Y to cutoff, LFO 2 to pan, a macro to pulse width) and expressions sent every frame | 288 768 frames, 3127 events of which 2836 expressions, both channels bit-identical, 0 late |
| On-screen keyboard | Three drags of one note between two frames send one X and one Y, the latest; two instances of one key dragged apart send their own values to their own voices; a release discards an unsent drag |
| Speed, eight ladder voices, eight active slots and both expressions, effects off | 24.7 × real time (4.05 % of one core, offline). The effects speed test ran at 21.0 × in the same session, against 24 × at stage C: some of that is the slot loop every note now runs, some is run-to-run variation; not separated |

### 10.7 Unison (phase 2, stage E)

Measured by `UnisonTests` on 2026-12-13, same conditions as above.

| Question | Result |
| --- | --- |
| Golden equality at one voice | Both channels bit-identical to `ebb8bdf` after the voice was split into parts; one voice ignores detune and spread |
| Components at the stated detunings (sine, A4, detune 40 cents, Hann window, Goertzel) | n = 2, 3, 4: each component at 0.354, 0.289, 0.250, that is 0.5 / √n, at the cents the factors give (±40; 0; ±13.3); nothing between components or beyond the outer ones |
| Detune sets the outer voices | Spread 1, two voices: at 10 cents left 437.465 Hz, right 442.549 Hz; at 50 cents 427.474 Hz and 452.894 Hz |
| Spread | Spread 1 puts the outer voices hard left and hard right (n = 2 and 4); spread 0 leaves both channels equal |
| Total level against one voice (sines detuned up to 50 cents, RMS over 4 s) | −0.01 dB, −0.02 dB, +0.03 dB for n = 2, 3, 4 |
| A steal | Every unison voice of the stolen note is silent within the 5 ms fade |
| Block-size invariance at four voices | Host blocks 37, 64 and 1024 equal 256 bit for bit |
| A change of `UnisonVoices` while a note sounds | The note keeps its count; the next note takes the new one |
| Speed, eight ladder notes at unison 4, effects off | Phase 2: 10 s rendered in 1086 ms: 9.2 × real time, 10.9 % of one core, offline. Four parts cost about three times one, as the envelopes, modulation and smoothing are per note. Phase 3 (M14, windowed Editor, machine locked, same session): parts one by one 15.0 ×, in lanes 29.5 to 30.5 × (1.96 to 2.03 times faster), 3.35 % of one core |
| Lanes against parts one by one (M14): every filter at unison 2, 3 and 4, every oscillator shape at unison 4; eight notes, modulation, two filter-type changes, releases | Unison 3 SVF bit-identical; otherwise up to 475 of 160 000 samples differ, by at most 3.0e-8, and 7.15e-7 with sine oscillators (Burst's vector sine); the plan's bound is 1e-6. Block-size invariance holds with lanes (37, 1024) |
| Speed of the other cases, same session (M14) | Eight SVF notes at unison 4: 45.1 to 63.6 × (1.27 to 1.41 times faster). At unison 1 nothing changed: SVF 156.8 × (154 to 164 before), ladder 39.8 × (38.6), with effects 34.6 × (34.3 to 34.6) |

### 10.8 Measurements outside the headless Editor (phase 3, M6)

`SynthMeasurement` (in `Sonosthesia.Sound.Measure`) runs the same
measurement wherever the synth runs. In a test, it is
`SynthMeasurementComponentTests.FiveMinutesInAnEmptyScene` or
`FiveMinutesInSynthPlay`. In a player it is `-soundMeasure 300`, and on
the phone layout the Status tab's button. One run lasts five minutes:

1. 259 s of the default sequence, with its arrival margins, late events
   and every main-thread frame;
2. 1000 live events, one note-on and one note-off per frame;
3. 500 stamps (the delay from a send to the block that applies it);
4. 5 s of blocks at eight ladder notes, unison 1 and then unison 4.

Each part restarts the instance (the capture is sized when it is
created), and the patch is put back at the end. It writes one line
starting `M6` and a JSON file to
`Application.persistentDataPath/Measurements`.

Measured on 2026-12-14 on the machine of the conditions above, on mains
with the power plan "High performance". The display was kept on by the
measuring process ([§11](#11-known-limitations)). 48 kHz and a 256-frame
buffer (four DSP buffers) were granted everywhere. The machine was
**locked** (the lock screen running) during the player run and the
fresh-Editor runs (23:18 to 23:34); it was not checked for the earlier
runs.

| | Headless Editor | Windowed Editor, unfocused | Windowed Editor, unfocused, `SynthPlay` panel at 1920 × 1080 | Windows development player, `SynthPlay` at 1920 × 1080 |
| --- | --- | --- | --- | --- |
| Runs | 1 | 3 (two in an Editor open for over an hour, one freshly opened) | 2 (one at 1280 × 720 in the old Editor, one at 1920 × 1080 freshly opened) | 1 |
| Frames per second of audio | 48 002 | 48 001 to 48 002 | 48 001 to 48 002 | 48 002 |
| Main thread: median, p99 | 16.67, 16.87 ms | 16.67, 16.86 to 16.89 ms | 16.67, 16.92 to 16.94 ms | 16.67, 17.02 ms |
| Longest frame; frames over 100 ms | 808 ms; 20 | 451 to 456 ms; 34 to 49 | 462 to 464 ms; 64 to 74 | **18.7 ms; 0** |
| Sequence: late events (clusters) | 165 (20) | 248 to 297 (28 to 44) | 175 to 234 (48 to 67) | **0** |
| Sequence: smallest margin, median | −28 064, 5 408 frames | −15 584 to −14 816, 5 408 | −16 064 to −15 648, 5 296 to 5 408 | 544, 5 344 |
| Live notes: smallest margin, median; late | 800, 1 056; 0 | 544, 1 056; 0 | 544, 1 056; 0 | 544, 1 056; 0 |
| Message to audio: median, p99 | 5.41, 11.09 ms | 4.55 to 5.16, 10.20 to 11.12 ms | 6.33 to 6.43, 12.15 to 12.64 ms | 5.94, 11.40 ms |
| Block, the sequence: median, p99.9 | 21.6, 181 µs | 22.1 to 25.0, 172 to 205 µs | 23.6 to 27.2, 166 to 202 µs | 28.9, 202 µs |
| Eight ladder notes, unison 1: median (% of a block) | 124 µs (2.3 %) | 123 to 162 µs (2.3 to 3.0 %) | 131 to 132 µs (2.5 %) | 169 µs (3.2 %) |
| Eight ladder notes, unison 4: median (% of a block) | 318 µs (6.0 %) | 312 to 405 µs (5.9 to 7.6 %) | 334 to 347 µs (6.3 to 6.5 %) | 428 µs (8.0 %) |
| Dropped, clamped, resets, dspTime gaps | 0 | 0 | 0 | 0 |

What the table shows:

- **The Editor stalled, the player did not.** Every Editor run had
  periodic main-thread stalls: about 450 ms windowed, 700 to 800 ms
  headless, on average every 3.5 to 13 s, often in pairs 16 s apart.
  None came with a GC, a compile, an asset refresh or a change of focus.
  The player, in the same locked session, had none. Phase 3's M1 and M4
  measured the same Editor configurations, with the machine in use,
  with no frame over 38 ms. The likeliest common factor is the locked
  session, like M4's display-off state. **Confirmed on 2026-12-16**
  (before M7): `FiveMinutesInAnEmptyScene` in a windowed, unfocused
  Editor on the merged `Unity/` project, the machine unlocked
  throughout (no lock screen process before or after): longest frame
  26.8 ms, none over 50 ms, 0 late events in 4 082, smallest margin 544;
  live notes 0 late; message to audio median 5.05 ms, p99 10.91 ms;
  eight ladder notes 2.37 % of a block (6.00 % at unison 4). The same
  figures as M1 and M4 unlocked, and the merge changed nothing measurable.
- **Stalls make the sequence's events late.** Unlike M4's display-off
  run, the audio kept running through these stalls (no dspTime gap), so
  the events scheduled 0.1 s ahead arrived up to 28 064 frames (0.58 s)
  late. That is the late-event mechanism phase 1 saw: the lookahead
  covers a stall shorter than about 0.1 s, no more.
- **Live notes and stamps were unaffected** (0 late). Their parts are
  short (about 8 s each) and no stall fell in them.
- **The block cost is the same everywhere** within run-to-run variation:
  eight ladder notes take 2.3 to 3.2 % of a block, 5.9 to 8.0 % at
  unison 4. It is highest in the player, which also drew its panel.
- **The delay and the margin depend on where in the frame the send is
  made.** The component sends from a coroutine. Phase 1's tests send
  from the test runner's enumerator. In the same headless Editor on the
  same evening:

  | Figure | Phase 1 test | Component |
  | --- | --- | --- |
  | `MessageToAudioDelay`, median | 21.28 ms | 5.41 ms |
  | `LiveNoteMargin`, median | 288 frames | 1 056 frames |
  | `LiveNoteMargin`, smallest | 32 frames | 800 frames |
  | `LiveBlockDuration`, eight ladder notes | 122.8 µs | 124.3 µs |

  The block cost agrees. The other two differ by almost exactly one
  frame (16.7 ms, or 800 frames at 48 kHz): messages seem to be handed
  to the audio side once per frame, and a send made after that point
  waits for the next frame. This is consistent with the figures, not
  proven. It matters for M9: an input that sends late in the frame
  loses a frame of margin.
- **Android was not measured**: no device was attached.

### 10.9 The limiter (phase 3, M10)

Offline, through the Burst-compiled renderer, 2026-12-16.

| Case | Without the limiter | With it |
| --- | --- | --- |
| The worst case: eight saw notes, both oscillators at full level, filter open, delay feedback 95 % at mix 1, reverb 10 s at mix 1, master 0 dB, held 4 s, 10 s rendered | Peak 19.8 (+25.9 dBFS); 8.65 s of 10 over 0 dBFS, the longest run over it 13 ms (the signal swings through zero) | Peak 0.891251, the ceiling; no sample over it |
| A full-scale square (two pulse oscillators, note 45) | Peak 2.39 | 0.891251 |
| The phase 1 sequence 30 dB down (peak 0.152) | | Bit-identical to the render without the limiter |
| Release after a burst 6 dB over the ceiling | | Gain 0.5 during the burst; 63 % of the way back in 100.0 ms; exactly 1 after 1.31 s |
| Cost on the worst case with the ladder | 54 to 68 times real time | 3.7 to 13.4 % more time in three comparisons (noisy: the machine was locked) |
| Host block sizes 64, 37, 1024 against 256, limiter working | | Bit-identical |

The first version decayed the gain itself towards 1, which stalls about
1.4e-4 short of 1 (one release step becomes smaller than half a float
step near 1), so after any limiting the gain never came back to exactly
1. The limiter now keeps the reduction (1 − gain) as its state.

### 10.10 Smooth modulation (phase 3, M16)

Offline, through the Burst-compiled renderer, 2026-12-16 (windowed
Editor, machine locked; `SmoothModulationTests`).

| Case | Result |
| --- | --- |
| A slot from `Velocity` (1) to `Pitch`, two semitones, with no scale, then scaled by `Macro2` at 0.5 and at 0, on each of the eight slots | 2.000, 1.000 and 0.000 semitones |
| LFO 1 to `Pitch` scaled by `ModWheel` at 0, 0.5, 1: vibrato peak to peak | 0.000, 1.000, 2.000 semitones |
| LFO 2 at 50 Hz to `Pitch`: largest change of the phase increment from one frame to the next, stepped against ramped | 1.108e-4 against 3.462e-6 at unison 1; 1.100e-4 against 3.438e-6 at unison 3 (32 times less) |
| Cost of the ramp, eight ladder notes at unison 1 with a route from LFO 2 (7 Hz), best of four 10 s renders | `Cutoff` 2.9 % (38.6 against 37.5 times real time), `Pitch` 1.8 % |
| Each destination routed, stepped against ramped: first frame that differs | `Pitch` and `Osc2Pitch` 4833, `PulseWidth` 4919, `Cutoff` 4832 (the note starts at 4800; its first block takes its values at once, so the ramps start with the second, at 4832); every other destination identical |
| Host block sizes 37, 64 and 1024 against 256, at unison 1 and 3, with four scaled routes (pitch, cutoff, pulse width, oscillator 2 pitch) under note expressions | Bit-identical |
| Unison parts in lanes against one by one (M14's test, unison 4, ladder), ramps on | Up to 1.43e-6 with sine oscillators (7.15e-7 stepped), at most 5.96e-8 with the other shapes |
| Golden renders; phase 2 modulation tests | Unchanged; passed |

### 10.11 Control at 60 Hz (phase 4)

Measured on 2026-12-16 in the windowed Editor of the merged project
(Unity 6000.7.0f1), engine as phase 3 left it plus phase 4's M2 and M3
(uncommitted, on `05cffa0`).

**The zipper measure** (`ZipperMeasure`, `ZipperTests`). One voice is
rendered offline at 48 kHz, 5.46 s analysed, while one quantity follows
a smooth trajectory: Z1 the level of a 1 kHz sine (−1 to 0 at 2 Hz), Z2
the pitch of a 440 Hz sine (±12 semitones at 1 Hz), Z3 the cutoff of a
saw at note 48 through the SVF low-pass, resonance 0.5 (±2 octaves
around 1 kHz at 2 Hz), Z4 the pan of a 1 kHz sine (±1 at 2 Hz). Each is
sent three ways: a **stream** (a target every 800 frames, or at the
intervals of a recorded frame sequence, each ramping over the time since
the previous send, 32 to 2400 frames); the **reference** (a target
every 32 frames, ramp 32, along the trajectory delayed by the stream's
own intervals, so that the comparison shows the shape and not the
designed delay of one interval); and the **floor** (the same, along the
straight lines between the stream's points: what linear ramps cost by
themselves). The numbers: the **residual**, RMS of stream minus
reference over the reference's RMS, both channels, at the best lag; for
Z2 the same on the two pitch tracks (from interpolated zero crossings,
in semitones), because a waveform residual integrates any pitch error
into phase and means nothing; and for Z1 and Z4 the **sidebands**, the
strongest component within 6 Hz of the carrier ± k × 60 Hz (k 1 to 8)
relative to the carrier, from a Blackman-Harris spectrum of 262 144
points. The jitter sequences are the frame intervals of two five-minute
runs (`Tests/EditMode/Fixtures/FrameIntervals-Editor.txt`, a windowed
unfocused Editor, 15 543 frames, median 16.67 ms, p99 17.13, longest
25.8; `FrameIntervals-Player.txt`, the Windows player, 17 950 frames,
median 16.67, p99 17.03, longest 19.5). The helper's own checks: a
stream sent every 32 frames gives a residual under −100 dB (it is the
reference); a staircase held for 800 frames gives sidebands of −34.95
dB against −35.28 worked out by hand.

| Signal, route | Every 800 frames: residual; sidebands | Jittered (Editor, player) | Floor |
| --- | --- | --- | --- |
| Z1, `SetParameter` on `MasterGainDb` (before phase 4) | −35.0; −59.4 | −35.0, −35.1; −59.5 | |
| Z1, note expression through a slot (before) | −38.3; −64.3 | −38.4, −38.5; −64.3 | |
| Z1, `RampParameter` on `MasterGainDb` (M2) | −50.0; −59.3 | −49.0, −49.2; −59.3, −59.4 | −52.8; −64.3 |
| Z1, the note's `Level` offset (M3) | −52.8; −64.2 | −51.6, −51.8; −63.7, −63.9 | −52.8; −64.2 |
| Z2, note expression through a slot (before) | −45.4 | −45.2, −45.4 | |
| Z2, the note's `Pitch` offset (M3) | −60.2 | −58.4, −58.9 | −60.2 |
| Z3, `SetParameter` on `CutoffHz` (before) | −17.3 | −17.8, −17.7 | |
| Z3, note expression through a slot (before) | −18.6 | −19.0, −19.0 | |
| Z3, `RampParameter` on `CutoffHz` (M2) | −30.7 | −29.8, −30.0 | −33.8 |
| Z3, the note's `Cutoff` offset (M3) | −33.8 | −32.9, −33.1 | −33.8 |
| Z4, note expression through a slot (before) | −37.2; −62.9 (reference −64.7) | −37.7, −37.7; −62.0, −62.1 | |
| Z4, the note's `Pan` offset (M3) | −51.8; −61.8 (reference −64.2) | −50.6, −51.1; −61.9, −61.8 | −51.8; −61.8 |

All figures in dB. What they show:

- **The per-voice offsets sit on the floor**: within 0.1 dB of it when
  sent every 800 frames, within 1.7 dB with jitter. Rounding a ramp to
  32-frame blocks adds nothing measurable; what is left is the error of
  joining the points with straight lines (D2), which only a curve
  through the points (extrapolation, excluded) would reduce.
- **Linear ramps have sidebands of their own.** A chord between points
  1/60 s apart on Z1's curve is off by a parabola of period 1/60 s; its
  60 Hz component, modulated by the curvature at 2 Hz, is −65 dB against
  the carrier by hand, −64.2 measured. So sidebands cannot fall 20 dB
  below the baseline's: the note expression's 20 ms smoothing is itself
  close to a ramp over the interval and already reaches the floor.
- **A global parameter ramps in its own unit.** `MasterGainDb` ramps in
  decibels and `CutoffHz` in hertz, while the trajectories move a level
  and octaves: their residuals are 2.8 and 3.1 dB above the floor, and
  through `MasterGainDb` the sidebands stay where `SetParameter` left
  them (−59.3 dB), because a level that dips towards silence is strongly
  curved in decibels. The voice's `Level` and `Cutoff` offsets, in a
  gain and in octaves, reach the floor.
- **Z3's floor is −33.8 dB**, above the plan's −40: a resonant filter's
  output moves a lot for a small error of cutoff. The baseline was −17
  to −19 dB.
- **Z4's reference has components 20 to 500 Hz from the carrier at
  −46 dB**: the balance law's corner at the centre
  ([§2.10](#210-stereo-and-effects)) makes harmonics of the 2 Hz pan.
  The stream adds nothing to them.

The targets, fixed at M1 from these figures (`ZipperTargets`; the
reasoning is in the phase 4 log): a stream at most 1 dB above its floor
(3 dB with jitter) in residual and sidebands, and 1.5 dB above it 20 to
500 Hz from the carrier; where the floor allows (−41 dB or lower), a
residual of at most −40 dB (−34 jittered) and sidebands of at most
−60 dB; through a global parameter, at most 4 dB above the floor and,
through `MasterGainDb`, sidebands no worse than the baseline's. Every
route of M2 and M3 meets them.

**Ramp events and offsets** (`RampParameterTests`, `VoiceParameterTests`):
a ramp of 800 frames sent at frame 100 moves at updates 128 to 896 in
equal steps and ends one block after its length at most; ramps are
bit-identical at host blocks of 37, 64, 1024 and 256; each destination's
unit holds (+12 semitones doubles 220 Hz within 0.1 %; +1 octave equals
the base cutoff doubled, −0.5 on a level of 0.8 equals a level of 0.3,
−0.25 on a width of 0.5 equals 0.25, all within 1e-4 once the
reference's own `SetParameter` glide is over; `Level` −1 is silence and
+1 is 6.02 dB; `Pan` +1 leaves the left channel at 0 from the first
sample); two notes of one pitch with different offsets each equal the
note rendered alone; a ramp sent at frame 100 to a note started at
frame 5 begins at its update at 101; ten offsets streamed on eight notes
are bit-identical at every host block size. The golden renders passed
before M2 and after M3.

**Capacity of the direct path** (`StreamCapacityTests`), live in the
windowed Editor, machine unlocked (no `LogonUI` before or after), 60
frames a second, eight notes held, per-voice events (note expressions)
sent from a component's `Update`, 10 s per level:

| Events a frame | Frames | Refused, dropped, late | Smallest margin | Sends: median, longest a frame | Block p99 |
| --- | --- | --- | --- | --- | --- |
| 16 | 600 | 0, 0, 0 | 140 frames | 23, 145 µs | 142 µs |
| 32 | 600 | 0, 0, 0 | 148 | 37, 387 µs | 141 µs |
| 64 | 600 | 0, 0, 0 | 128 | 70, 377 µs | 128 µs |
| 128 | 600 | 0, 0, 0 | 129 | 139, 3233 µs | 143 µs |
| 256 | 600 | 0, **3 104 dropped**, 0 | 104 | 277, 1501 µs | 157 µs |
| 64 through `StreamVoiceParameter` (M4), 5 s | 300 | 0, 0, 0 | 171 | 49, 268 µs | 204 µs |

Sixty-four events a frame, twice the largest scene's need, pass with
nothing refused, dropped or late, so no remedy was built. At 256 the
engine's queue of 256 events drops (the ring of 1024 refuses nothing).
The queue holds 1024 since phase 5, M16: a wavetable patch is 371
parameters set at one frame, and a patch applied while the instrument
played lost its last 115 ([§2.16](#216-the-environments-phase-5)).
An earlier sweep with the machine locked ran at 39 frames a second and
gave the same pattern (0 late, 4 520 dropped at 256).

**The streams live** (M4, `VoiceSwarmLiveTests`, same conditions): six
voices with four offsets each streamed from `Update` for 5 s (7 206
events, 300 frames) render offline bit for bit as captured, both
channels, with the margin doubled as in phase 3's expression test (one
run at the default margin had one frame's 24 events late: a stream has
the margin of any event sent now); `StreamFrame` never changed within a
frame nor went back; all 7 176 ramps were the differences of successive
stream frames and every first send ramped over 0. Sixty-four stream
calls take 70 to 87 µs of the main thread a frame (median); 1 280 calls
in one frame allocated 0 bytes (the per-frame windows saw 725 to 1 143
bytes in 5 to 8 frames of 100, the Editor's own threads). After a forced
audio configuration reset both held notes came back and their three
offsets were sent at the note-on's frame, ramp 0.

**The cost of a note nobody addresses** (rule 3 of the phase,
`BlockCostTests`, offline, 256-frame blocks, best of interleaved runs):
eight ladder notes took 157.7 to 171.8 µs a block (unison 1) and 215.9
to 246.3 µs (unison 4) with the voice update as phase 3 left it, and
167.3 to 174.9 µs and 223.2 to 228.1 µs with M3's, in one session; after
M3's last change, 152.6 and 202.8 µs. Runs vary by 10 to 20 % with the
machine's state, so the comparison is made within one session. With all
ten offsets of eight notes moving every 800 frames (a pulse and ladder
patch with a slot on the cutoff): 131.1 against 154.1 µs at unison 1,
176.4 against 201.3 µs at unison 4, about 25 µs more a block. M5's
output peak (one `max(|sum|)` per sample of each sounding note), in one
session with it on, off, on: eight ladder notes 161.2, 169.7, 160.4 µs
(unison 1) and 222.0, 224.7, 208.1 µs (unison 4); the busy patch without
offsets 140.6, 154.7, 139.8 µs and 186.4, 193.4, 186.3 µs. Nothing
measurable.

**Published state** (M5, `VoiceStateTests` offline, `SynthStateTests`
live in the windowed Editor, machine unlocked): each field reads what
fixes it (a `Pitch` offset of +7 on note 57 gives a sounding pitch of
64 with the base pitch 57; a bend of −2 gives 58; a cutoff of 1000 Hz
with the filter envelope at its peak and 2 octaves of envelope reads
4000 Hz, and a `Cutoff` offset of −1 reads 500 Hz; a slot of 0.3 on pan
from velocity 1 plus an offset of 0.2 reads 0.5, an offset of 1.5 reads
1; the start frame is the note-on's frame at host blocks 37 and 256, and
for a note that waited for a steal fade, the frame after the fade); the
peak taken after each host block equals the largest magnitude of the
slot's tap over the block, exactly, at unison 1 and 3, in lanes and in
scalar parts. Live, a note scheduled at `FrameAfter(0)` showed in
`NoteSynthState` one frame after it was sent (the estimated engine frame
passed its start a block later, at the second frame), with its start
frame, pitch, velocity 0.7, level 0.56 and peak 0.5600; 0.5 s after a
0.1 s release the note was gone and every slot's peak was 0. 1 000
refreshes and reads in one frame allocated 0 bytes (100 frames of one
refresh each saw 927 bytes in 4 frames, the Editor's own threads).

**Voice events** (M6, `VoiceEventTests` and `SynthMonitorEventTests`
offline, `SynthStateTests` live, windowed Editor, machine unlocked): a
note on at 1001 and off at 5007 gives `Started` at 1001 (pitch,
velocity), `Released` at 5007 and `Ended` at one of the note's own
control updates after its 20 ms release; a busy list (60 random notes,
177 events, 51 steals) is identical at host blocks of 37, 64, 256 and
1024; nine and ten notes give `Stolen` with the identifier that took
the slot, `Ended` 240 frames (5 ms) later, and the waiting note's
`Started` at the end of the fade in the stolen note's slot; a note
cancelled while waiting records nothing; a second note-off and an
all-notes-off add no second `Released`; a reset ends every note at its
frame; events nobody takes stop at 512 and the rest are counted. The
ring: a reader each block gets the whole offline list; one that reads
once after 360 events gets the latest 256 and 104 lost; writing and
reading 64 blocks allocated 0 bytes. Live, the sequence over 6 s
raised 128 events (43 started, 41 released, 40 ended, 4 stolen) equal
in order to the offline list of the recorded events, none lost, none
dropped, none late. Rule 3, emission on, off, on, one session (machine
locked; offline timings): eight ladder notes 163.8, 169.5, 168.8 µs
(unison 1), 230.1, 233.3, 218.7 µs (unison 4): nothing measurable.

**Band energies** (M7, `BandEnergyMeterTests` offline,
`SynthStateTests` live): sines at each centre and half an octave either
side read every band within 1 dB of the analytic response of its filter
(bands more than 40 dB down not compared); white noise rises 3.29,
3.03, 2.76, 2.90, 2.81, 2.53, 1.89 dB per octave from band to band (the
last band, at 8 kHz, is narrowed by the bilinear transform's warping);
silence reads 0; at 16 kHz the 8 kHz band is not computed and reads 0.
Through Burst the meter takes 15.4 µs per 256-frame block at 48 kHz,
0.29 % of a block (target: under 1 %). Live, with one sine note: the
block number stayed at −1 while not asked; while asked it advanced each
block and a 1 kHz sine put the fifth band on top at −16.9 dB (0.8
sustain under the −12 dB master gain: −16.95 expected), the others
falling about 7 dB per octave away; released, the block number stopped.
Median block 17.5 µs without the meter and 33.6 µs with it (p99 63.4
and 128.6 µs), of a 5 333 µs block.

**A scene streaming from its objects** (M8, the `VoiceSwarm` scene,
[Demos](Demos.md) §8). Six bodies stream four offsets each every frame
from their transforms (pan from x, pitch from height, level from depth,
cutoff from speed smoothed over 50 ms) and follow the published state
(scale from the output peak with a 50 ms fall, colour from the stage,
brightness from the cutoff, bars from the band energies, a ring at
`VoiceStarted`). The positions are a function of the stream frame, not
of `Time`, so the motion follows the audio clock. Ten seconds of the
scene, captured live from a fresh instance (482 304 frames, 13 571
events: 8 note-ons, 3 note-offs, 13 560 offsets), equal the offline
render of its events on both channels; none late, dropped or refused,
at the scene's own margins. After a second of play the published pan
was within 0.03 and the sounding pitch within 0.13 semitone of what each
body had just sent; across 5 s with a release and a restart, the
bodies' scales and their voices' peaks correlated at 0.953. The voice
peaks reach 1.26: a slot's peak is taken before the master gain.

### 10.12 The resonator's primitives (phase 4, M11)

`ResonatorPrimitiveTests`, offline, through Burst
(`ResonatorPrimitivesBurst`, in the tests) except where a gain trace is read; 48 kHz,
on 2026-12-16 in the windowed Editor ([§8.7](#87-exotic-processors-to-be-planned)
for the primitives).

- **Frequency and decay.** Single modes at 55, 440, 2 000 and 9 000 Hz
  with T60 of 0.5 and 3 s, from an impulse: frequency by zero crossings
  over the first 0.5 s, 55.000, 440.000, 2000.000 and 9000.007 Hz;
  T60 from the RMS of two windows of whole periods (0.1 s in and 0.8 T60
  in), 0.500 and 2.998 to 3.001 s.
- **Peak.** Gains 0.37, 1 and 2.5 gave peaks of 0.37, 1 and 2.5 (to
  1e−6), on the first sample, and the bank reported the same.
- **Superposition.** 32 modes of random frequency (60 Hz to 15 kHz),
  decay, gain, weight and pan, driven by noise in host blocks of 37:
  the bank against the sum of 32 one-mode banks differs by at most
  4.6e−5 on a peak of 209 (2.2e−7 of it, rounding).
- **Sweep.** One mode ringing at 110 Hz, swept to 440 Hz over 100 ms in
  32-frame steps: peak during the sweep 0.7862 (unswept 0.7860), after
  it 0.6297 (unswept 0.6309), 440.00 Hz after; finite throughout.
- **Above 0.45 fs** (0.45, 0.46, 0.6 of the rate): exactly 0 out, from
  an impulse and noise; at 0.449 fs it rings.
- **Tail.** 32 modes with T60 0.3 s, 30 s from one impulse in chunks of
  0.25 s: 1.071 ms a chunk while ringing, 0.836 ms after 25 s (ratio
  0.78).
- **The exciter.** Exactly 0 at speed 0 at full pressure, from the
  first block that ends at speed 0 after moving, and at pressure 0.
  Level against pressure 1, 0.5, 0.25, 0.1 at speed 0.5: 0.00, −6.02,
  −12.04, −20.00 dB (the gain is exactly pressure × speed, with the same
  seed). Spectral centroid at speeds 0.1, 0.3, 0.5, 0.7 and 0.9: 47,
  161, 556, 1 642 and 3 936 Hz. Gain over 400 blocks of 32 frames with
  random targets: the largest change between samples 0.047 at a block
  boundary and 0.050 inside one, never beyond the bound of the two
  linear ramps. The same seed gives the same output; another seed does
  not.
- **Cost.** 32 modes with four scraping contacts (four exciters into
  the bank, 32-frame blocks, four weighted inputs per mode): 27.6 µs per
  256-frame block, 0.52 % of the block; eight held notes of the state
  variable low-pass through the synth, measured in the same rounds:
  48.7 µs (0.91 %). Ratio 0.57. The instrument (M12) adds the weights,
  the strikes, the reverb and the output stage.

### 10.13 The scraped resonator (phase 4, M12)

`ScrapedResonatorTests` (25 tests), offline through
`ScrapedResonatorBurst`, 48 kHz, on 2026-12-16 in a headless Editor
([§2.13](#213-the-scraped-resonator) for the instrument). Spectral
peaks are the strongest Blackman-Harris bin near the expected frequency,
interpolated by a parabola on the log magnitudes; reverb off unless
stated.

- **Tune.** The lowest peak after a strike, notes 45, 57 and 33.5:
  110.002, 220.002 and 56.614 Hz (expected 110, 220 and 56.612).
- **Shape.** Strike at 0.13, 8 modes, no damping, 2^17 frames: the peaks
  lie within 0.0006 % (string, 8 peaks), 0.0014 % (bar, against the
  textbook 1, 2.7565, 5.4039, 8.9330, 13.3443) and 0.0006 % (plate,
  8 peaks) of the expected ratios. The plan asked for 0.2 %.
- **Modes.** The fifth mode against the first: −9.3 dB with 8 modes,
  −107.9 dB with 4 (the window's floor).
- **DecaySeconds and Damping.** T60 from one mode's magnitude in two
  windows apart (the window cancels): the lowest mode 1.0001 and
  3.9981 s for 1 and 4 s; with `Damping` 0.5 and 3 s, modes 1 to 4 at
  2.9996, 1.5002, 1.0002 and 0.7501 s (expected 3, 1.5, 1, 0.75).
- **Brightness.** The second mode against the first, relative to
  `Brightness` 0: −6.021 dB at −1, +6.021 dB at +1.
- **Roughness.** A scrape at speed 0.25 (noise held at 240 Hz): the
  sixth mode's power against the first, −0.4 dB smooth (0), −19.1 dB
  coarse (1).
- **Hardness.** The eighth mode against the first after a strike at
  0.07: −57.3 dB with the 5 ms pulse, −10.9 dB with the 0.2 ms one.
- **Width.** 0: both channels identical. 1: the first mode in the right
  channel −119.2 dB against the left, the second in the left −122.7 dB
  against the right.
- **ReverbMix, ReverbDecaySeconds.** After a strike on a 0.1 s body, the
  RMS from 1 s to 1.5 s is exactly 0 at mix 0 and 1.2e−5 at mix 0.5;
  from 1.5 s to 2 s, 165 dB more with a 5 s reverb than a 0.5 s one.
- **MasterGainDb.** −24 against −12 dB on a scrape and a strike: the
  largest difference from 10^(−12/20) times the louder, 8.4e−9 on a
  peak of 0.23.
- **A contact at 0.5 on the string**, 8 modes: the even modes' highest
  peak −124.6 dB below the odd modes' lowest (plan: 30 dB).
- **Strikes on their frame.** At frames 1 000, 1 037 and 4 099, host
  blocks of 37 and 256: the first nonzero sample and the `Struck`
  event are on the frame.
- **Four contacts independent.** Each contact streaming speed and
  position alone (the others touching at speed 0) against all four:
  the sum differs by at most 1.4e−6 on a peak of 0.47.
- **A fifth contact** takes the oldest (identifier 1, then 2 for a
  sixth), which ends 280 frames later (5 ms rounded up to control
  blocks); five slots active during the fade, four after.
- **Bound (rule 8).** Four contacts at speed and pressure 1 and a strike
  every 10 ms at random positions, 8 s, reverb 0.2, master −12 dB, for
  `Shape` 0, 1, 2 × `DecaySeconds` 0.1, 20 × `Brightness` −1, 1: worst
  peak 0.7955 (−2.0 dBFS, bar, 20 s, −1) without the limiter. Before
  the drives were halved it was 1.5911 (+4.0 dBFS), and 0.8913 with the
  limiter.
- **State.** `ModeFrequency` equals f0 times the shape's ratio,
  log-interpolated, within 1e−4 at `Shape` 0, 0.5, 1, 1.5 and 2; the
  contact's state follows its events (speed, pressure, position after a
  ramp, released while fading, free after).
- **Streams (Z5, Z6; [§10.11](#1011-control-at-60-hz-phase-4)).** One
  contact, roughness 0 (the raw noise, the same in every render):

  | Signal | Every 800 frames | Jitter, Editor | Jitter, player |
  | --- | --- | --- | --- |
  | Z5 speed 0 to 1 at 2 Hz | −52.9 dB (floor −52.9) | −51.4 (−52.7) | −51.5 (−52.7) |
  | Z6 position 0.1 to 0.9 at 1 Hz | −38.9 dB (floor −38.9) | −36.6 (−39.0) | −37.5 (−39.0) |

  Each sits within 1 dB of its floor (3 dB jittered). Z6's floor is above
  −40 dB, so the absolute target does not apply: the weights
  sin(π k x) bend fast in x for high modes, and straight lines in x
  between 60 Hz points miss that bend by itself. The reference with the
  weights stepped per block against the same with them ramped:
  −31.6 dB, so the ramps were kept.
- **Host block, allocation, cost.** Four contacts streaming at random,
  strikes, a tune ramp, reverb 0.2: bit-identical output and events at
  host blocks of 1, 37 and 256; no GC allocation over 100 blocks
  (`Is.Not.AllocatingGCMemory`); with 32 modes, 52.5 µs per 256-frame
  block, 102 times real time.

### 10.14 The wavetable oscillator (phase 5, M3)

Measured on 2026-12-18 in the owner's windowed Editor (Unity 6000.7.0f1,
Burst, 48 kHz, control blocks of 32 frames), by `WavetableOscillatorTests`
(and the explicit `SoundLong`). Aliasing is the
oversampled measure of the phase 5 plan §5.1: the same note rendered at
48 and 192 kHz, the second brought down through a 511-tap Kaiser
low-pass; a component of the 48 kHz render that the reference lacks by
20 dB is aliasing. It is given relative to the strongest component,
below 10 kHz and up to 20 kHz, with the bins of the note's harmonics
left out (aliases of a periodic sound never land there; what differs
there is timbre).

- **Pitch.** Within 0.00006 cent at notes 24, 60 and 108.
- **A sine** (`Basics` at position 0, through the whole chain): the
  residual after fitting a sine is −126.6 dB at note 24, −141.2 dB at
  note 60 and −141.0 dB at note 96 with the Hermite read; −128.9 dB at
  note 60 with a linear one.
- **No warp, every table** (positions 0, 0.5 and 1 and a sweep of the
  position, notes 24 to 108 by octaves; targets −80 dB below 10 kHz,
  −60 dB up to 20 kHz). Every table meets them. The worst of each:

  | Table | Worst, below 10 kHz and up to 20 kHz | Where |
  | --- | --- | --- |
  | Spectral Noise | −87.9 dB | position 1, note 24 |
  | Glass | −96.2 | position 1, note 60 |
  | Bell | −102.1 | position 1, note 36 |
  | Drawbars | −104.9 (−104.4 up to 20 kHz) | sweep, notes 36 and 24 |
  | Polynomials | −106.0 | position 1, note 36 |
  | Pulse Width | −107.6 | position 1, note 60 |
  | Fold | −108.0 | position 1, note 36 |
  | Comb Spectrum, Sync Sweep | −110.5, −110.6 | |
  | Vowels, Odd Even | −112.8, −112.7 | |
  | Growl, Hollow, Basics | −115.1, −119.1, −119.4 | |
  | Harmonic Sweep | −127.8 | |

  `Bit Steps` is reported only (its steps are meant to be hard); it
  measures as `Basics` (−119.4 dB).
- **The read along the cycle.** Six choices, on `Basics`,
  `Spectral Noise`, `Vowels` and `Glass` at notes 24 to 96 (worst below
  10 kHz; cost per sample at notes 36 and 72):

  | Read | Worst | Cost |
  | --- | --- | --- |
  | Sinc below level 4, Hermite above (kept) | −87.9 dB | 22.8 and 16.2 ns |
  | Sinc below level 3 | −69.3 (`Spectral Noise`, note 48) | 24.4 and 18.9 |
  | Sinc below level 5 | −87.9 | 22.8 and 15.3 |
  | Hermite everywhere | −31.2 (`Spectral Noise`, note 24) | 17.8 and 17.1 |
  | Sinc below level 4, linear above | −72.2 (`Glass`, note 60) | 21.0 and 14.1 |
  | Linear everywhere | −27.0 | 19.8 and 20.6 |

  Level 4 is where the Hermite read stops leaving images above the
  target; the sinc costs little because it reads at most three levels.
- **The warp maps.** Each map's slope against a numerical derivative:
  error at most 0.11 (Sync at 0.5, whose slope is a step at the window);
  the largest step of the slope between samples 0.0094 (Mirror at 0.1,
  where the smooth map has just begun), under 0.0032 elsewhere.
- **Warps, every table** (Bend, Sync, Mirror, Squeeze and Spectrum at
  amounts 0.5 and 1, position 0.37, notes 24, 48, 72 and 84 held to
  −60 dB below 10 kHz; 96 and 108 reported). Every table meets the
  target. The worst of each warp at notes up to 84, below 10 kHz (up to
  20 kHz in brackets):

  | Warp | Worst | Where |
  | --- | --- | --- |
  | Squeeze | −64.0 dB (−41.5) | `Basics`, amount 1, note 84 |
  | Sync | −65.1 (−45.1) | `Drawbars`, amount 0.5, note 84 |
  | Mirror | −67.7 (−61.5) | `Vowels`, amount 0.5, note 84 |
  | Bend | −110.0 (−108.4) | `Spectral Noise`, note 24 |
  | Spectrum | −120.0 (−100.3) | `Spectral Noise` and `Glass`, note 24 |

  Bend first took its level from the slope at each sample and missed
  the target at notes 72 and 84 on nine tables (worst −42.4 dB below
  10 kHz, −30.6 dB up to 20 kHz, `Spectral Noise` at amount 1, note
  84); from the cycle's steepest slope it is clean. Above note 84
  (reported): at note 96 the worst is −49.9 dB (`Basics`, Sync 1); at
  note 108 Sync 1 aliases at full level (−19.4 dB below 10 kHz, 0 dB up
  to 20 kHz), since eight cycles of a 4186 Hz note put the fundamental
  at 33 kHz, beyond any level; Mirror 0.5 gives −41.9 dB. Since phase 7
  (M6) `Sync` reads no faster than 0.3 of the sample rate
  (`SyncTopShare`, once a block), which acts from 1.8 kHz up at the
  whole amount: at
  note 108 −34.0 dB below 10 kHz and −21.6 up to 20 kHz, at note 96
  −50.9 (`Drawbars`).
- **Cost** (Vowels, note 60, the position between two frames, warp
  amount 0.6, best of seven runs of 65 536 samples; three runs the same
  day, which differ by up to half): no warp 15.5 to 22.9 ns a sample;
  Bend 46.2 (63.8 to 75.0 with the level from the local slope); Sync
  37.2 to 50.5; Mirror 50.8 to 77.6; Squeeze 41.2 to 63.7; Spectrum
  16.6 to 24.8; a linear read 11.8 to 17.6; at note 36, which reads a
  sinc level, 20.8 to 29.7 with no warp and 48.7 to 88.7 with Mirror.
  The test holds the plain read under 100 ns.

### 10.15 Modulators, filters and shapers (phase 5, M4 and M5)

Measured on 2026-12-18 in the owner's windowed Editor, by
`BreakpointAndStepTests` and `FilterAndShaperTests`, at 48 kHz.

- **Comb.** At 440 Hz and feedback 0.9, the first peak sits within
  0.001 cent with damping at 20 kHz, 0.039 cent at 5 kHz and 0.53 cent
  at 1.5 kHz (target: a cent). The higher peaks drift with damping, since
  only the first is compensated: the fourth is 0.014, 0.64 and 18.5
  cents sharp. Sixty seconds of white noise at feedback ±0.98, at
  440 Hz and at 23.4 Hz: finite throughout, peak 8.96 to 9.92, RMS 1.90
  to 1.95 over the last ten seconds (the input's 0.577). A sweep from 200
  to 600 Hz over half a second of a 110 Hz sine: no sample-to-sample
  step larger than 0.0156 (the sine's own steps reach 0.0144).
- **Drive filter.** At an input of 1e-3 it is the linear state variable
  filter within −107 dB of the peak; the low-pass gain at its cutoff is
  Q within 0.001 dB at Q 0.71, 2 and 8. At every corner (low-pass,
  band-pass, high-pass; cutoff 1 Hz, 20 Hz, 1 kHz, 23.5 kHz; Q 0.025,
  0.71, 50, 1000; drive 1 and 16; full-scale noise, a square at 50 Hz, a
  sine at the cutoff) it stays finite, its largest output 1.48.
- **Shapers.** Against the plain shaper at 192 kHz, a full-scale sine at
  1031 Hz (not 1 kHz: 48 kHz is a multiple of 1 kHz, so every alias of a
  1 kHz sine lands on a harmonic):

  | Shaper, drive | Plain, below 10 kHz / up to 20 kHz | Anti-aliased | Gained |
  | --- | --- | --- | --- |
  | Drive 2 | no aliasing | −126.2 / −125.9 dB | |
  | Drive 8 | −71.0 / −57.0 dB | −83.6 / −63.6 | 12.6 / 6.6 dB |
  | Drive 16 | −45.7 / −38.5 | −58.2 / −45.0 | 12.5 / 6.5 |
  | Drive 32 | −35.8 / −31.7 | −48.2 / −38.2 | 12.4 / 6.5 |
  | Fold 2 and 8 | no aliasing (harmonics to about 14 kHz at drive 8) | −130.9, −135.1 | |
  | Fold 16 | −75.4 / −19.5 | −84.8 / −22.6 | 9.4 / 3.0 |
  | Fold 32 | 0.0 / 0.0 | −11.7 / −4.2 | 11.7 / 4.2 |

  First-order antiderivative anti-aliasing gains about 12 dB below
  10 kHz and 6 dB up to 20 kHz, short of the plan's starting target of
  20 dB: its smoothing is a short average, which hardly attenuates the
  aliases that fold to near the top of the band. Both shapers follow
  their curve at the half-sample midpoint within 6.1e-4 at drive 3.

  **At twice the rate** (phase 7, M6; the Mac, through Burst): the plan
  kept it for 20 dB below 10 kHz at no more than the shaper's cost again.

  | Shaper, drive, sine | At the plain rate, below 10 kHz / up to 20 kHz | At twice the rate |
  | --- | --- | --- |
  | Drive 8, 1031 Hz | −83.6 / −63.6 dB | −131.4 / −121.1 |
  | Drive 16, 1031 Hz | −58.2 / −45.0 | −106.1 / −91.1 |
  | Drive 32, 1031 Hz | −48.2 / −38.2 | −76.6 / −65.2 |
  | Drive 8, 4186 Hz | −47.5 / −25.8 | −65.1 / −54.9 |
  | Drive 32, 4186 Hz | −39.8 | −47.6 |
  | Fold 32, 1031 Hz | −11.7 / −4.2 | −52.7 / −52.7 |
  | Fold 8, 4186 Hz | −20.6 / −7.5 | −56.7 / −54.1 |
  | Fold 32, 4186 Hz | −10.8 / −5.1 | −23.6 / −15.3 |

  Drive costs 17.6 ns a sample against 9.9, within the rule. Fold costs
  10.6 against 4.2, over it by its own cost once more.
- **EQ sections.** At 1 and 10 kHz, gains of −12 and +6 dB: the peak
  has its gain at its frequency within 0.001 dB and none at DC; each
  shelf its gain on its side, half of it at its frequency, none on the
  other, within 0.003 dB. At 30 Hz the float coefficients move the gain
  at DC by up to 0.06 dB (poles within 0.004 of 1).
- **Noise colour.** Centroid 1067 Hz at −1, 5808 at −0.5, 12 060 white,
  13 626 at 0.5, 14 188 at 1; RMS within 0.05 dB of the white noise
  at all five.
- **Tails.** A tenth of a second of noise, then 19.9 s of silence
  through the comb, the drive filter and a 12 dB peak at 100 Hz: no
  subnormal sample, and the last second costs less than the first.
- **Cost through Burst** (ns a sample, best of seven runs of 65 536
  samples, two runs the same day): comb 10.0 to 17.6; drive filter 17.3
  to 26.1; `Drive` 24.4 to 28.6 (10.7 plain); `Fold` 13.5 to 14.6;
  `Crush` 3.0 to 3.1; an EQ section 6.1 to 6.5; the noise colour 6.0 to
  6.6.

### 10.16 Instances and positioned generators (phase 5, M1)

Measured on 2026-12-18 in the owner's windowed Editor (Unity
6000.7.0f1, 48 kHz, DSP buffer 256 frames, so 5333 µs a block, 60 fps,
an empty scene), by `ManyInstancesSpikes` (explicit, category `SoundSpike`;
live, each entering Play Mode itself). The machine was unlocked at the
start and the end of the run reported here. A first run, started while
the machine was locked, gave medians within 15 % of these except the
first configuration's (a single synth's median block was 78 µs, not
35 µs). Each configuration ran for 20 s, not the plan's sixty, and the
Windows player was not run (M20 measures the environments there).

**The measures** of phase 5 (its plan §5.1, test helpers in
`Sonosthesia.Sound.Tests`, since M11 in the engine assembly: `SoundDescriptors`, `StandardPhrases`,
`OversampledAliasing`), checked on known signals by `MeasureToolTests`
(13 passed):

- **Descriptors.** A 440 Hz sine at −6 dB: peak −6.0 dB, RMS −9.0 dB,
  centroid 440 Hz, motion 0.000, roughness 0.0000, width −120 dB. A
  decaying sine: attack 105.0 ms, release 306 ms. Independent
  white noise in each channel: centroid 10 029 Hz, width 0.0 dB, low
  share 0.012. Roughness is 0.0000 for a 4 Hz tremolo and 0.137 for a
  60 Hz one. Roughness is measured on a 10 ms Hann-weighted RMS
  envelope with its mean removed and windowed before the FFT. Without
  the mean removed and the window, a steady sine read 0.0025, which was
  leakage from DC.
- **The decimator** of the aliasing measure passes 15 and 20 kHz at
  0.00 dB and stops 60 kHz at −165 dB, each tone measured alone in time.
- **Against phase 3's measure**, on the subtractive saw at notes 60, 84
  and 96: −93.0, −83.9 and −81.8 dB below 10 kHz, the same as the
  harmonic measure (target within 3 dB).

**Spike 1: many instances.** N generators, each on its own
`AudioSource`: the synth holding two ladder notes (resonance 0.5, a
second oscillator, master gain −30 dB), or the resonator struck once a
second. Audio time per block is the sum over the instances of their
blocks at one DSP time.

| Instances | Audio per block, median | p99 | One read per instance per frame | Memory |
| --- | --- | --- | --- | --- |
| synth × 1 | 35 µs | 68 µs | 13 µs | +0.9 MB |
| synth × 4 | 138 | 294 | 19 | +8.5 MB |
| synth × 8 | 276 | 489 | 29 | +17 MB |
| synth × 16 | 542 | 878 | 44 | +34 MB |
| synth × 24 | 812 (15 % of the block) | 1485 (28 %) | 60 | +50 MB |
| resonator × 1 | 20 | 49 | 13 | 0 |
| resonator × 4 | 79 | 135 | 19 | +4.4 MB |
| resonator × 8 | 152 | 250 | 26 | +8.8 MB |
| resonator × 16 | 283 | 555 | 42 | +17 MB |
| resonator × 24 | 407 (8 %) | 686 (13 %) | 55 | +26 MB |

- **One thread.** In no block did two instances overlap in time: Unity
  renders a scene's generators one after another on one thread, and
  their cost adds up, about 34 µs a synth (two ladder notes) and 17 µs
  a resonator.
- **No late event**, and the frame time stays at 16.67 ms (p99 under
  16.9 ms) at every count.
- **Memory** per instance is about 2.1 MB for the synth and 1.1 MB for
  the resonator. Both include the test's capture of 16 384 blocks,
  which an emitter would not keep.
- **The budget** in the phase 5 plan (its D14) is at most 20 % of one
  core and a p99 block under half the block's period. Twenty-four
  instances of the earlier instruments meet it in the Editor. The
  environments' counts (at most a dozen emitters a scene) are well
  inside it. The wavetable voice's own cost, from M9, decides how many
  of its notes an emitter may hold.

**Spike 2: a positioned generator.** A synth holding a 440 Hz sine on
an `AudioSource` with spatial blend 1, logarithmic roll-off, minimum
distance 1, moved around an `AudioListener`, read through
`AudioListener.GetOutputData` (4096 samples):

- **Distance**, in front: 0.0, −6.0, −12.0, −18.1 and −24.1 dB at 1, 2,
  4, 8 and 16 m, exactly −20 log10 d.
- **Azimuth** at 2 m (left / right): −90° −15.0 / silent, −45° −15.3 /
  −26.8, 0° −18.0 / −18.0, 45° −26.8 / −15.3, 90° silent / −15.0, 180°
  as in front.
- **A stereo generator**, in front at 2 m: centred −18.0 / −18.0;
  panned hard left −24.0 / −24.0 (summed to mono); hard left with
  spread 180 −21.0 / silent.
- **Doppler** 0 and 1, the source crossing in front at 40 m/s: 440.0 Hz
  heard either way.
- **A jump** from 2 m left to 2 m right: the right side is louder after
  4 frames; the balance per frame (right less left) is −9, −5, 0, 3, 6,
  then fully right.

**The send point.** See [§2.3](#23-from-a-key-press-to-sound): from
`FixedUpdate`, `Update`, a coroutine, `LateUpdate` and a UI callback
the margins are the same (direct path: median 486 to 493 frames,
smallest 128 to 150; pipe: median 1056, smallest 544), with no late
event.

### 10.17 The wavetable voice (phase 5, M6)

Checked by `WavetableSynthTests` (27 tests) and the
golden render, in a windowed Editor on 2026-12-18 with the machine
unlocked, 48 kHz, offline:

- A note of `Basics` at position 0, through filters set off, equals the
  oscillator alone times envelope 4, rendered by hand from the
  primitives: largest difference 1.79e-7. With a position spread over
  unison parts: 1.19e-7.
- `FilterSerial` at 0, 0.5 and 1, at `FilterMix` 0.5 and 0.25, against
  renders by hand through the same primitives: the difference grows
  from about 1e-6 near frame 200 to 2.2e-4 at a peak of 1.75, the
  rounding of Burst's code against the managed code's in two resonant
  filters in series. The tests allow 1e-3 of the peak.
- A filter type change clears the state: a ringing SVF at 0.82 before
  the change, 7.9e-19 after. Every change between the eight types at
  resonance 1 stays finite, largest sample 5.32 (the comb and the
  drive filter at full resonance).
- Glide reaches 66.00 halfway from 60 to 72 in poly, mono and legato.
- Unison against one part, at the same settings: +0.13 dB at 2 parts,
  +0.25 dB at 3, −0.31 dB at 4.
- The same output at host blocks of 37, 64, 256 and 1024 frames; the
  same seed gives the same noise, another seed other noise; no
  allocation in `Render`.
- The golden render (`GoldenRenderTests.WavetableMatchesItsGolden`, the
  sequence of `WavetableSynthTests.Sequence` over two oscillators, a
  sync warp, noise, unison 2, the comb and a bend, two seconds) gives
  the same hash at host blocks of 256 and 37. It is recorded at M6 and
  again as M7 to M9 add to the voice; the three earlier instruments'
  hashes did not move. **It was frozen at M9** (plan D13): a change that
  needs a new hash is the owner's decision.

**The Plain cost** (eight notes held, three oscillators of `Basics`
with no warp, two 12 dB low-pass filters in parallel, unison 1, no
effect; ns per note and per sample, offline, the Burst render calls
timed alone, Editor):

| Configuration | ns per note-sample | Times real time |
| --- | --- | --- |
| Plain | 105.0 to 126.2 | 20.6 to 24.8 |
| Filters off | 107.6 | |
| One oscillator, filters off | 52.4 | |
| No oscillator, filters on | 24.1 | |
| No oscillator, filters off | 22.6 | |
| Every note at 72 (higher levels of the table) | 89.1 | |

The budget was 25 times real time; Plain missed it by a little, after
one session of optimisation (control values in locals per segment, the
part copied to the stack, coefficients held when unchanged). Runs
differ by about 20 %. Each oscillator costs about 27 ns in the voice
against 15 to 21 ns alone (§10.14), probably cache pressure from three
tables; about 23 ns with no oscillator and no filter is the voice's
own loop, envelope and pan. By the plan's stop rule the profile is
recorded and the work goes on: lanes over unison parts and other
optimisation are in the [Backlog](Backlog.md). The test
(`PlainCostAgainstRealTime`) reports the figure against 25 and fails
only under 15.

### 10.18 Audio-rate modulation, feedback and inserts (phase 5, M7)

`WavetableAudioRateTests` (46 tests; explicit:
`SoundLong`, `SoundPerformance`), windowed Editor, 2026-12-18, 48 kHz, offline:

- **Ring modulation** of a 440 Hz sine by 300 Hz: at amount 1 the
  carrier is 0.00000 of the plain one and each sideband 0.50000; at 0.5,
  0.50000 and 0.25000 (the hand values, within 1e-5).
- **Phase modulation** at index 1 by 100 Hz: the nine components from
  40 to 840 Hz equal |J_n(1)| within 1.05e-7.
- Each modulation at amount 0, feedback at 0, and each insert of each
  type at each place at amount 0 equals the voice without it, sample for
  sample (with the modulation oscillator and feedback running).
- **Filter FM's coefficients** at a cutoff scaled to 1750 Hz equal the
  primitives' exactly, and at 17.5 kHz differ by under 7.9e-6 (peak
  about 1.3): the Padé tangent.
- **The bound**: 128 ten-second runs (sixteen tables × eight filter
  types, limiter on), every sample finite, the largest peak 0.8913
  (−1.00 dBFS); eight runs without the limiter, finite, the largest
  peak 37.9 (31.6 dBFS: two combs in series at full resonance). The
  one-second version in the regular run peaked at 539 (54.6 dBFS) on
  the same filters.
- The golden render, extended to every M7 feature, gives the same hash
  at host blocks of 37, 64, 256 and 1024; before the extension the M6
  hash held with the M7 code in.

**Aliasing** (the oversampled measure of §5.1 of the plan, one note
held, mid signal, the strongest component absent from the reference,
relative to the strongest component):

| Configuration | Note 48 | Note 72 | Note 84 |
| --- | --- | --- | --- |
| Typical (warps on two oscillators, phase modulation of the third, ladder into band-pass, a drive insert of 2.8 after the filters) | −77.2 dB | −84.3 dB | −67.5 dB |
| The same, filters off | −53.6 dB (12.1 kHz) | −32.3 dB (7.6 kHz) | −51.6 dB (19.2 kHz) |
| Filters off, no insert | −98.5 dB | −77.1 dB | −60.8 dB |
| Filters off, no insert, no warp, no phase modulation | −117.9 dB | −125.4 dB | −143.1 dB |
| Phase modulation alone (oscillator 3, an octave down, index 0.94) | none | −92.7 dB (above 10 kHz) | −67.3 dB (above 10 kHz) |
| The insert alone on oscillator 3 | −75.5 dB | −64.0 dB | −57.7 dB |

Since phase 7 (M6) the insert runs at twice the rate. Below 10 kHz:

| Configuration | Note 48 | Note 72 | Note 84 |
| --- | --- | --- | --- |
| Typical, before and after | −77.2, −77.1 dB | −84.3, −84.3 | −67.5, −67.5 |
| Filters off | −88.6, −101.9 | −32.3, −81.9 | −60.6, −61.8 |
| The insert alone on oscillator 3 | −97.3, −131.8 | −86.2, −127.1 | −79.8, −130.7 |

What is left in all three is the warps' own. Up to 20 kHz the insert
alone is at −127.0, −115.2 and −109.3 dB.

What aliased was the drive insert on a bright signal, then the warps as
M3 measured them; phase modulation, with its target's level raised
(§2.14), adds nothing below 10 kHz. Up to 20 kHz the figures are "up
to 20 kHz"; below 10 kHz they are lower or equal.

**Costs** (eight notes held, ns per note-sample, the Burst render calls
alone, best of three 5 s runs, Editor, machine unlocked):

| Configuration | ns per note-sample | Times real time |
| --- | --- | --- |
| Plain | 121.7 | 21.4 |
| Plain, the modulation oscillator running (ring at 0.01) | 118.3 | 22.0 |
| Plain, filter FM on filter 1 (SVF) | 155.6 | 16.7 |
| Plain, filter FM on filter 1, the ladder | 200.9 | 13.0 |
| Plain, feedback 0.5 | 137.8 | 18.9 |
| Plain, a drive insert after the filters | 176.5 | 14.8 |
| Plain, a drive insert before the filters (two states) | 177.9 | 14.6 |
| Typical, without its effects (M9 adds chorus and reverb) | 270.4 | 9.6 |

The modulation oscillator costs nothing measurable; filter FM about
34 ns on the SVF; feedback about 16 ns; a drive insert about 55 ns,
whether it runs once or twice a sample. Typical misses its budget of
15 times real time before its effects are added. M9 measures the three
budgets in one session with a profile and applies the stop rules; the
figures here are the starting point ([§10.20](#1020-the-wavetable-instruments-effects-and-cost-phase-5-m9)).

### 10.19 The wavetable instrument's modulation (phase 5, M8)

`WavetableModulationTests` (62 tests; explicit
`SixteenRoutesCost`, `SoundPerformance`), windowed Editor, 2026-12-18, 48 kHz,
offline, machine locked (functional figures; the cost below is
indicative):

- **Units.** Each of the 38 destinations, routed at amount 0.5 from a
  macro at 1, carries half its unit, and every other destination 0.
  Through the state: a pitch route of +6 semitones sounds at 66 for a
  note at 60 (the note's own `pitch` stays 60); `Cutoff` and
  `Filter1Cutoff` at one octave each take 1 kHz to 4000.0 Hz; `Pan`
  0.5; positions 0.2 + 0.25 + 0.25 publish 0.700; `Level` −0.5 halves
  the amplitude (0.3200 against 0.6400).
- **Routes sound as the parameters moved**, sample for sample (largest
  difference 0): a pitch route of half a unit is the note an octave up;
  filter 1 an octave up, the level halved, a position, a warp amount
  and an oscillator level each equal the parameter set to the sum.
- **Adding, scaling, clamping.** A route and an offset on one
  destination add (6 + 3 semitones); sixteen routes to one destination
  add; a scale by macro 2 at 0.5, 0 and 1 gives 6, 0 and 12 semitones
  (none: 12). Offsets clamp to their limits when sent (pitch 500 to 96,
  cutoff −50 to −10 octaves, level −9 to −1, detune 90 to 50); the sums
  clamp where they act (cutoff 20 Hz and 20 kHz, position 0 and 1, pan
  ±1, level not below 0).
- **Offsets follow the note**: sent in the release, in force; a ramp
  of four blocks reached; the next note in the slot starts at 0; a note
  with no voice counted once; a note waiting for a stolen slot keeps its
  offset and its expression, in force once it starts.
- **Sources**: velocity 0.5 gives half the route; key (72 − 60)/60 and
  (30 − 60)/60; six notes' random values −0.983, −0.071, −0.970, 0.811,
  0.179, −0.920, the same in a second render; envelopes 1 and 3 at their
  sustain of 0.8, then released; X glides to its value in 20 ms; the
  mod wheel and a macro reach every note, and a wheel move moves them
  all.
- **Modulators**: a free 1 Hz LFO gives two notes started 0.25 s apart
  the same value (−8.468 semitones both); note-triggered, −8.468 and
  8.503. A rate route of 0.25 (one octave) takes 1 Hz to 2 Hz, free or
  per note (8 and 15 sign changes in 4 s); a quarter-note step sequence
  changes 8 times in 4 s at 120 and 16 at 240, after a tempo change
  mid-note.
- **Extremes**: every destination at its limit by route and offset on
  two notes (unison 2, ladder and comb), limiter on: finite, peak
  0.891 (−1.0 dBFS) at +1; at −1, the levels left out, 0.033.
- The golden render, extended to modulators, routes, offsets and an
  expression, gives the same hash at host blocks of 37, 64, 256 and
  1024 (P5M6); before the extension M7's hash held with the M8 code in.
  `Sonosthesia.Sound.Tests` whole: 759 passed.

**Streams Z7 to Z10** through the note's own offsets (the zipper
measure of [§10.11](#1011-control-at-60-hz-phase-4)), residual against the floor of
linear ramps, and the energy the stream adds to the floor's, both
relative to the reference:

| Signal | Every 800 frames | Jitter, Editor | Jitter, player |
| --- | --- | --- | --- |
| Z7 position 0.1 to 0.9 at 1 Hz (Basics, sine to square, note 48) | on the floor, −66.1 dB | 3.2 dB above (adds −65.7 dB) | 2.2 above (−67.8) |
| Z8 `Filter1Cutoff` ±2 octaves at 2 Hz (ladder, 1 kHz, resonance 0.5, saw at note 48) | on the floor, −43.2 dB | 1.2 above (−48.2) | 0.7 above (−50.5) |
| Z9 `Osc1Level` −1 to 0 at 2 Hz (a 1 kHz sine) | on the floor, −52.8 dB; sidebands −64.2 | 1.2 above (−57.8); −63.6 | 1.0 above (−58.9); −63.9 |
| Z10 `Osc1Warp` ±0.8 at 1 Hz (Bend, a sine at note 48) | on the floor, −65.7 dB | 2.0 above (−67.9) | 1.5 above (−69.7) |

Z9 equals phase 4's Z1 (the same trajectory on the subtractive voice's
`Level` offset) to 0.1 dB: the two voices' offsets behave alike. Every
800 frames all four sit on their floors. With jitter, a stream's ramp
is cut short when the next send comes early, which adds −64 to −70 dB
of the reference whatever the signal (phase 4's Z2 adds −63 dB): over
a floor of −66 dB that is up to 3.2 dB, over Z8's −43 dB a little over
1 dB. The plan's target ("1.5 dB jittered") was corrected at M8 to
1.5 dB or at most −60 dB added. Before a silent oscillator kept time
(§2.14), Z9's player run sat 3.7 dB above its floor at a lag of 16
frames.

**Cost** (`SixteenRoutesCost`, eight notes of Plain, the Burst render
calls alone, best of three 5 s runs; the machine was **locked**, so
indicative): Plain 114.6 ns per note-sample (22.7 times real time);
with four modulators (two free, two per note) and sixteen routes, two
of them scaled, 123.3 (21.1 times). The routes add 8.6 ns per
note-sample, 8 %. M9's session ran the same test again, still locked:
116.2 and 141.7 ns, the routes adding 25.6; locked runs differ that
much ([§10.20](#1020-the-wavetable-instruments-effects-and-cost-phase-5-m9)).

### 10.20 The wavetable instrument's effects and cost (phase 5, M9)

`WavetableEffectTests` (17 tests; explicit
`ThreeBudgets` and `WorstProfile`, `SoundPerformance`), windowed Editor,
2026-12-18, 48 kHz, offline, machine **locked** throughout (a `LogonUI`
process before and after every run; the costs are therefore
indicative, as M8's):

- **Off equals bypass.** Each effect set up and switched off, and the EQ
  with its bands set and off, equal the instrument with none, sample for
  sample.
- **Fades.** Each effect switched on at frame 9600 leaves everything
  before it untouched and fades in: the largest change from the bypass
  in the first 2 ms against after 20 ms is 1.54e-2 / 0.476 (chorus),
  1.16e-2 / 0.192 (delay), 1.16e-2 / 0.208 (reverb), 3.61e-2 / 0.407
  (EQ). Switched off at frame 30000, each has stopped running 1024
  frames later.
- **Host blocks.** With every effect and the EQ on, hosts of 37, 64 and
  1024 frames equal 256, sample for sample.
- **The EQ against its analytic response** (low +6 dB, mid 800 Hz
  −9 dB, high +4 dB; a sine at each frequency, least-squares amplitude
  against the RBJ formulas in double):

  | Hz | 30 | 100 | 200 | 500 | 800 | 2500 | 4000 | 8000 | 16000 |
  | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
  | Measured, dB | 5.967 | 5.290 | 1.731 | −5.856 | −8.969 | −1.456 | 1.201 | 3.639 | 3.978 |
  | Analytic, dB | 5.966 | 5.289 | 1.731 | −5.856 | −8.969 | −1.456 | 1.201 | 3.639 | 3.978 |

  At 0 dB on every band the EQ is transparent (difference 0).
- **Worst is bounded**: peak 0.8913 (−1.0 dBFS) with the limiter.
- **The golden**, extended to every effect and the EQ at moderate
  settings, gives the same hash at host blocks of 256 and 37; M8's hash
  holds with them off (`WavetableWithoutEffectsMatchesItsGolden` since phase 7). It is frozen
  from here (plan D13), and was recorded once more in phase 7, on the
  owner's word, for the shapers at twice the rate and the cap on `Sync`. `GoldenRenderTests` 8 passed;
  `Sonosthesia.Sound.Tests` whole 776 passed, the subtractive synth's
  two speed budgets included (eight ladder voices with every effect:
  35.5 times real time against 20).

**The three budgets** (`ThreeBudgets`; eight notes held, ns per
note-sample, the Burst render calls alone, best of three 5 s runs,
Editor, locked; two runs of the session, the second after a warm-up
render was added; the first configuration of the first run came out
about 20 % slow):

| Configuration | Budget | Run 1 | Run 2 |
| --- | --- | --- | --- |
| Plain (three oscillators of `Basics`, no warp, two 12 dB low-pass filters in parallel, unison 1, no effect) | 25 | 141.2 ns, 18.4× | 116.5 ns, 22.4× (missed) |
| Typical (M7's: warps on two oscillators, phase modulation of the third, ladder into band-pass, a drive insert; with chorus and reverb) | 15 | 289.8 ns, 9.0× | 274.7 ns, 9.5× (missed) |
| Typical without its effects | | 286.0 ns, 9.1× | 276.6 ns, 9.4× |
| Worst (unison 4, three warps, ring, phase, position modulation and filter FM, two drive filters, feedback 0.4, both inserts, four LFOs and sixteen routes, every effect and the EQ) | 3 | 1561.1 ns, 1.7× | 1561.4 ns, 1.7× (missed) |
| Worst without its effects and EQ | | 1560.2 ns, 1.7× | 1529.9 ns, 1.7× |
| Plain with every effect and the EQ | | 132.6 ns, 19.6× | 133.6 ns, 19.5× |

The effects and the EQ together cost about 17 ns per note-sample at
eight notes, about 140 ns per stereo sample whatever the voices do:
they are not the cause of any miss. All three budgets are missed.
`PlainProfile` in the same session: Plain 131.2 ns with the timing of
the whole call, 118.6 for the render calls alone; filters off 106.3;
one oscillator 51.8; no oscillator 28.0; every note at 72 93.7, the same
shape as at M6 (§10.17).

**Where Worst's cost goes** (`WorstProfile`, one feature taken away at
a time, ns per note-sample):

| Worst | Unison 1 | No inserts | No warps | 12 dB filters for the drive filters | Insert 1 after the filters | No ring, phase, position modulation | No feedback | No routes | No filter FM |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1537.7 | 399.1 | 1113.5 | 1239.1 | 1382.8 | 1497.6 | 1506.9 | 1485.8 | 1517.2 | 1573.0 |

Unison is the factor: four parts cost 3.85 times one, so a single
part of Worst costs about 385 ns, three times Plain. Of that, the two
inserts (one of them running twice a sample, before the filters) take
about 28 %, the warps about 19 % and the drive filters 10 %; the
modulations, feedback and routes a few percent each, within the noise
of a locked machine. By the plan's stop rules (its §5.6) the profile is
recorded and the work goes on: lanes over the unison parts, and the
cheaper shaper of the inserts, were the Backlog's item 30.

**On the Mac, and settled** (phase 7, M0 and M5; Apple M3 Pro, eight
notes, render calls alone). The machine's own pace moved by 8 % between
M0 and M5, so what M6 changed is read from two engines measured in one
session:

| Configuration | M0 | M5, the engine before M6 | M5, after M6 | Budget |
| --- | --- | --- | --- | --- |
| Plain | 65.9 ns, 39.5× | 71.9 ns, 36.2× | 72.5 ns, 35.9× | 25, met |
| Typical | 185.6 ns, 14.0× | 200.4 ns, 13.0× | 210.7 ns, 12.4× | 10 (it was 15), met |
| Worst | 944.7 ns, 2.8× | 1034.3 ns, 2.5× | 1151.8 ns, 2.3× | Real time (it was 3) |
| Drift Strings, the heaviest factory patch | 176.0 ns, 14.8× | 191.9 ns, 13.6× | 190.0 ns, 13.7× | 4 (new), met |

What a patch may cost is the budget that matters, and `PatchCostTests`
holds it. No patch comes near Worst.

*Lanes over the unison parts* were not built. `WhereTheHeaviestPatchesSpend`
takes the oscillators, whose table reads have no gather on NEON, out of
the four heaviest patches (ns per note-sample):

| Patch | Whole | No oscillators | No filters | Neither |
| --- | --- | --- | --- | --- |
| Drift Strings | 189.0 | 66.6 | 176.6 | 57.7 |
| Metal Swarm | 178.1 | 77.8 | 167.5 | 72.9 |
| Vowel Pad | 152.4 | 52.9 | 143.1 | 46.1 |
| Noise Pad | 146.4 | 64.7 | 135.8 | 56.4 |

Four lanes would save 26 to 33 % if everything but the oscillators ran
four at once. Most of that is the voice's own loop, its envelopes,
routes and effects, which lanes over parts do not reach; the filters,
which they do, are 5 to 12 ns, so about 5 % of the patch. A *cheaper
integral* in the drive shaper was not tried either: no heavy patch has
one.

### 10.21 The wavetable instrument's host (phase 5, M10)

2026-12-18, windowed Editor, 48 kHz, DSP buffer 256 frames. The live
tests were run twice: first with the machine locked (a `LogonUI`
process), then again between 13:51 and 13:53 with it unlocked (no
`LogonUI` before or after). The figures below are from the unlocked
run unless marked.

| Check | Result |
| --- | --- |
| Live against offline: notes, an X expression, a per-voice position stream, a macro stream, a cutoff move, a table chosen while notes sound, 5.8 s | Pipe: 279 040 frames, 882 events (450 voice streams, 330 ramps), 0 late, both channels bit-identical to the offline render. Direct: the same, 279 296 frames. While locked, the pipe had 10 and then 14 late events, and its output differed from the first late one; the direct path was identical |
| The audio thread under the Profiler, four notes with streams, 10 s | No managed allocation on the thread that runs `Process` (578 of 578 frames profiled); block cost over 1893 blocks of 256 frames: median 162.9 µs, 99th percentile 371.4 µs, largest 920.7 µs, against 5333 µs a block (3.1 % of the block at the median). Locked: median 151 to 154 µs, largest 332 to 440 µs |
| The safety stage (a limiter gain of minus infinity from the first block) | One reset, before the note; none after it; no non-finite sample in the output; RMS of the last 0.5 s −32.4 dBFS (0.0241) |
| Held notes across `AudioSettings.Reset` | Both notes restarted on the new instance and shown by `NoteSynthState`; one bank held; references to the first table 1 before the reset, 1 after, 0 once the component was destroyed |
| The inputs | `SequenceSynthInput` started 9 notes in 1.2 s; `MidiSynthInput` (a fake port) started its note, and full bend, wheel and CC 7 reached `PitchBend` 1.0, `ModWheel` 1.0 and `MasterGainDb` −12 dB; no note held after the note-off |

**A table chosen while a note sounds** (offline, Edit Mode): a note at
57 on Basics at position 0.5, oscillators 2 and 3 off, filters off;
Vowels chosen at frame 9600, then Bell at 19 200; compared with the
note rendered on each table alone.

| Change | Largest step across it | Steady steps (old, new) | Largest difference between the tables | Bound (steady + difference ÷ 32) |
| --- | --- | --- | --- | --- |
| Basics to Vowels | 0.2134 | 0.2310, 0.1533 | 0.4012 | 0.2435 |
| Vowels to Bell | 0.1484 | 0.1532, 0.1185 | 0.5909 | 0.1717 |

A block before a change the output equals the old table's render, and
three blocks after it the new table's, to within 1e-6 (the frames the
test compares). An abrupt
change could have stepped by up to the difference itself (0.40 and
0.59).

**After the extraction of the note base** (before anything else was
added, no test changed; started locked, ended unlocked): UI 83, MIDI
21, Probe 15 and Demos 17 passed; core 775 passed and 1 failed
(`SmoothModulationTests.RampCost(Cutoff)`, which passed alone);
PlayTests 90 passed and 1 failed
(`DirectPathTests.ThreadProducerSurvivesInstanceChurn`, ring full 5
times, which also failed alone, unlocked; both are timing tests that
have failed before without any runtime change, [Backlog](Backlog.md)
§7). **At the end of M10** (locked at the start, unlocked at the end):
core 778, UI 83, MIDI 21 and Demos 17 passed; PlayTests 99 passed and 1
failed (`DirectPathTests.ClockIsMonotonic`, 26 late events, which
passed when run again unlocked); the churn test passed. Every earlier
scene's `SceneTests` passed.

### 10.22 The first eight wavetable patches (phase 5, M11)

2026-12-18, windowed Editor, offline renders (`PatchRenderer`: 48 kHz,
256-frame blocks, limiter on, seed 1), by
`FactoryPatchTests.WavetablePatchesMeetTheirWindows`. The eight patches were written to exercise the harness and
to fix its thresholds ([§2.9](#29-parameters-and-patches)); the
figures are after the second revision, when all eight passed.

| Patch | Category, energy | Own phrase: peak, RMS | P1: centroid, motion, roughness, attack, release, width |
| --- | --- | --- | --- |
| Deep Growl | Bass, Calm | -18.5, -22.1 dB | 161 Hz, 0.021 oct, 0.0005, 6 ms, 126 ms, mono |
| Glass Lead | Lead, Flowing | -14.3, -25.0 dB | 1978 Hz, 0.116 oct, 0.0011, 21 ms, 1388 ms, -9.5 dB |
| Vowel Pad | Pad, Calm | -9.7, -25.6 dB | 1332 Hz, 0.146 oct, 0.0070, 392 ms, 1624 ms, -3.4 dB |
| Bell Pluck | Pluck, Calm | -11.9, -24.7 dB | 554 Hz, 0.002 oct, 0.0035, 6 ms, 254 ms, mono |
| Step Sweep | Motion, Flowing | -16.2, -24.9 dB | 530 Hz, 1.242 oct, 0.0176, 9 ms, 204 ms, mono |
| Slow Drift | Drone, Flowing | -15.4, -24.8 dB | 672 Hz, 0.067 oct, 0.0295, 823 ms, 3963 ms, -12.3 dB |
| Metal Hit | Percussion, Charged (on P3: 2680 Hz, roughness 0.1234) | -7.8, -27.0 dB | 1489 Hz, 0.017 oct, 0.0000, 5 ms, 0 ms, mono |
| Comb Wash | Effect, Charged | -12.3, -24.5 dB | 8150 Hz, 0.028 oct, 0.0066, 170 ms, 2404 ms, -22.3 dB |

Windows: Deep Growl low share 1.00, attack 9 ms, mono; Pluck: the
least drop 480 ms after a note 27.7 dB (held) and 40.7 dB (short);
Step Sweep motion 1.242 octave from its step modulator; Slow Drift's
last 5 s of 20: centroid standard deviation 0.086 octave, 2 crossings
of its mean; Metal Hit: every hit more than 200 dB down at 600 ms (its
release is 0). Every P5 sweep peaked between -19.1 and -7.8 dBFS with
the limiter idle. Nearest pair on the distance vector: Glass Lead and
Vowel Pad, 1.50 apart (threshold 0.5).

**What the first run showed.** On the first drafts 8 of 8 failed:

- **Energy tags.** Five patches were tagged by ear in the spec and
  measured in another band. The thresholds were kept (roughness 0.01
  and 0.04, centroid 1500 and 3000 Hz) and the tags set to what was
  measured, which gives three Calm, three Flowing and two Charged.
- **Percussion's energy on P1 is meaningless.** A hit with no release
  is over long before P1's note ends, so P1 measured Metal Hit as
  silence (roughness 0.0000) though its hit is rough (0.1234 on P3).
  Percussion is now classified on its own phrase.
- **Macros against P5 missed what a macro does to a short sound.** The
  first harness compared P5 (the macro swept under one held note) with
  P1. On Metal Hit and Bell Pluck the note had decayed before the macro
  moved, so four macros measured nothing. The harness now renders the
  category's phrase with the macro at 0 and at 1 from the start, and
  keeps P5 for the peak check.
- **Macros that moved nothing audible.** Routes with too small an
  amount (Glass Lead's vibrato at 0.012, Slow Drift's depth), routes to
  a parameter that the held sound does not use (Deep Growl's oscillator
  1 shape under a 220 Hz low-pass; Bell Pluck's ring amount and Vowel
  Pad's unison detune at one voice) and a macro that scaled an
  envelope route (Bell Pluck's hardness) were moved: Deep Growl's drive
  after the filter, its growl on oscillator 2's table, its fourth macro
  on resonance; Bell Pluck's hardness also on the cutoff directly
  (centroid +0.37 octave); Vowel Pad's third macro on the cutoff and its
  fourth scaling the vowel LFO.
- **Levels.** Comb Wash (-33.5 dB), Vowel Pad (-32.9 dB) and Metal Hit
  (-30.0 dB) were raised by their master gain to about -25 dB.

Least margins: Comb Wash's Tune macro passes on low share alone (0.06
against 0.05) and Vowel Pad's Sweep on roughness (0.011 against 0.01).
The bounce of the six subtractive, eight wavetable and three resonator
factory patches wrote 97 files (24, 64 and 9) in one run.

### 10.23 The factory sets (phase 5, M14)

2026-12-18, windowed Editor, offline renders as in §10.22, by
`FactoryPatchTests.WavetablePatchesMeetTheirWindows` (all 32 wavetable
patches pass) and `OtherInstrumentsPatchesMeetHealthAndLevel` (the
subtractive and resonator patches). The eight patches
of §10.22 measure as there. The 24 new wavetable patches, after the
third run of the harness. The energy is measured on P1's centroid and
roughness, except Percussion, on its own phrase. The window column is
the category's measurement: low share, attack and voice mode (1 mono,
2 legato) for Bass; for Drone, the centroid's standard deviation and
crossings in the last 5 s of 20; for Percussion and Pluck, the least
drop of a note at 600 ms or 480 ms.

| Patch | Category, energy | Own phrase: peak, RMS | Energy: centroid, roughness | Own phrase: motion (oct), attack, release | Window |
| --- | --- | --- | --- | --- | --- |
| Sub Pulse | Bass, Calm | -19.7, -23.2 dB | 179 Hz, 0.0005 | 0.024, 8 ms, 498 ms | low share 1.00, attack 8 ms, mono |
| Fold Bass | Bass, Flowing | -15.6, -23.1 dB | 531 Hz, 0.0140 | 0.180, 14 ms, 153 ms | low share 0.98, attack 14 ms, legato |
| Ring Bass | Bass, Charged | -20.5, -28.3 dB | 273 Hz, 0.0936 | 0.223, 7 ms, 106 ms | low share 0.89, attack 7 ms, mono |
| Hollow Lead | Lead, Calm | -18.3, -27.4 dB | 1299 Hz, 0.0031 | 0.052, 10 ms, 571 ms | attack 10 ms, centroid 1299 Hz |
| Reed Lead | Lead, Flowing | -20.5, -26.3 dB | 1426 Hz, 0.0123 | 0.003, 18 ms, 472 ms | attack 18 ms, centroid 1426 Hz |
| Sync Lead | Lead, Flowing | -13.6, -25.9 dB | 2805 Hz, 0.0197 | 0.068, 9 ms, 155 ms | attack 9 ms, centroid 2805 Hz |
| Glass Choir | Pad, Calm | -9.7, -25.0 dB | 1303 Hz, 0.0023 | 0.119, 591 ms, 3984 ms | attack 591 ms, release 3984 ms, width -3.0 dB |
| Drift Strings | Pad, Flowing | -11.0, -25.9 dB | 1546 Hz, 0.0032 | 0.143, 494 ms, 1191 ms | attack 494 ms, release 1191 ms, width -3.0 dB |
| Noise Pad | Pad, Charged | -12.8, -29.0 dB | 8786 Hz, 0.0110 | 0.018, 443 ms, 1800 ms | attack 443 ms, release 1800 ms, width -3.1 dB |
| Soft Pluck | Pluck, Calm | -13.9, -25.8 dB | 212 Hz, 0.0000 | 0.607, 6 ms, 155 ms | attack 6 ms, drop at 480 ms over 200 dB |
| Drawbar Pluck | Pluck, Calm | -7.1, -27.8 dB | 981 Hz, 0.0000 | 0.499, 6 ms, 107 ms | attack 6 ms, drop at 480 ms over 200 dB |
| Bit Pluck | Pluck, Charged | -8.9, -25.6 dB | 4147 Hz, 0.0000 | 0.146, 4 ms, 58 ms | attack 4 ms, drop at 480 ms over 200 dB |
| Vowel Steps | Motion, Calm | -12.3, -21.5 dB | 723 Hz, 0.0059 | 0.419, 186 ms, 405 ms | motion 0.419 oct |
| Loop Bells | Motion, Calm | -14.1, -20.9 dB | 1078 Hz, 0.0009 | 0.462, 10 ms, 692 ms | motion 0.462 oct |
| Gate Storm | Motion, Charged | -17.2, -25.2 dB | 3219 Hz, 0.0116 | 0.756, 7 ms, 204 ms | motion 0.756 oct |
| Deep Hum | Drone, Flowing | -19.3, -26.8 dB | 404 Hz, 0.0356 | 0.116, 1083 ms, 3560 ms | sd 0.359 oct, 1 crossing |
| Hollow Wind | Drone, Flowing | -13.7, -26.5 dB | 1034 Hz, 0.0345 | 0.410, 962 ms, 3294 ms | sd 0.093 oct, 1 crossing |
| Ring Drone | Drone, Charged | -14.8, -27.9 dB | 1309 Hz, 0.1990 | 0.212, 839 ms, 2501 ms | sd 0.377 oct, 3 crossings |
| Wood Knock | Percussion, Flowing | -12.3, -25.2 dB | 425 Hz, 0.0385 | 0.383, 5 ms, 11 ms | drop at 600 ms over 200 dB |
| Deep Tom | Percussion, Flowing | -10.6, -23.6 dB | 815 Hz, 0.0337 | 0.361, 5 ms, 106 ms | drop at 600 ms over 200 dB |
| Noise Snap | Percussion, Charged | -6.3, -28.2 dB | 10849 Hz, 0.0452 | 0.032, 5 ms, 58 ms | drop at 600 ms over 200 dB |
| Crush Rain | Effect, Charged | -8.6, -22.1 dB | 6128 Hz, 0.0097 | 0.102, 663 ms, 1538 ms | free |
| Feedback Choir | Effect, Flowing | -11.6, -24.9 dB | 1473 Hz, 0.0100 | 0.108, 220 ms, 2424 ms | free |
| Metal Swarm | Effect, Charged | -11.4, -25.5 dB | 7781 Hz, 0.0043 | 0.023, 141 ms, 1002 ms | free |

Every P5 sweep
stayed at or under -3 dBFS with the limiter idle.

**Nearest the edges.** Level: Noise Snap's peak -6.3 dBFS (limit -6),
Loop Bells' RMS -20.9 dB and Vowel Steps' -21.5 dB (limit -20), Noise
Pad's -29.0 dB (limit -30). Energy: Feedback Choir's roughness 0.0100
sits on the Calm line (0.01) and its centroid 1473 Hz just under 1500;
Drift Strings is Flowing by its centroid, 1546 Hz against 1500; Sync
Lead's centroid 2805 Hz is under Charged's 3000 and Gate Storm's 3219 Hz
just over; Wood Knock's roughness 0.0385 is under Charged's 0.04.
Windows: Vowel Steps' motion 0.419 octave (at least 0.4); Ring Drone's 3
crossings (at most 5). Macros, by the largest ratio of a descriptor's
change to its threshold: Metal Swarm's Chaos 1.00 (RMS exactly 1 dB),
Ring Bass's Growl 1.04 (motion), Drawbar Pluck's Odd and Vowel Pad's
Sweep 1.10 (roughness), Soft Pluck's Decay 1.14 (motion), Comb Wash's
Tune, Glass Choir's Vowel and Noise Snap's Body 1.20.

**Nearest pairs** on the distance vector (threshold 0.5): Feedback
Choir and Vowel Pad 0.52; Glass Choir and Vowel Pad 0.60; Drift Strings
and Vowel Pad 0.62; Deep Growl and Sub Pulse 0.62; Drift Strings and
Glass Choir 0.64; Metal Swarm and Noise Pad 0.68. The pads crowd
together, as their windows leave the descriptors of the vector little
room.

**What the tuning showed.** The first run of the 24 drafts failed 37
checks (11 levels, 7 energies, 3 windows, 13 macros, 3 distances); the
second 4; the third none.

- **Levels by spec were 5 to 13 dB off.** Eleven patches measured
  outside -30..-20 dB RMS (Crush Rain -35.6, Fold Bass -18.1): a
  patch's level depends on its filter, its envelopes and its phrase too
  much to set from the master gain alone. Each was set from its
  measured RMS towards -25 dB.
- **Energy by spec missed in eight patches** over the first two runs,
  as in M11: the energy is a measurement, not a description. Where the
  patch was right otherwise the tag was set to what was measured (Sync
  Lead, Reed Lead, Hollow Lead, Drawbar Pluck, Loop Bells, Wood Knock,
  Deep Hum); Feedback Choir was brightened (cutoff 5000 Hz) instead. Deep
  Hum's second oscillator a fifth up beat into the roughness band
  (0.053, Charged); an octave measured 0.0356.
- **Macros that changed nothing** (13 of 96): a route to a destination
  the patch did not let through (Ring Drone's Beat on the modulator
  oscillator's pitch while its pitch is fixed; Crush Rain's Rain, a
  sample-and-hold on oscillator 1's pitch, exactly 0 change in every
  descriptor; Metal Swarm's Swarm on the unison detune), or too small an
  amount. Each now moves a cutoff, a resonance or an oscillator's level,
  and the names changed where the meaning did (Deep Hum's Octave, Ring
  Drone's Body, Vowel Steps' Vowel, Sub Pulse's Resonance).
- **Distance.** Sub Pulse first measured 0.09 from Deep Growl; a longer
  release (0.5 s) and a brighter filter took it to 0.62. Drift Strings
  and Glass Choir (0.47) and Glass Choir and Vowel Pad (0.48) moved
  apart when their macros and Glass Choir's release (4 s) changed.
- **Windows.** Reed Lead was dark (centroid 783 Hz, Lead needs 1000);
  Loop Bells' loop moved its cutoff too little (0.226 octave, Motion
  needs 0.4); Hollow Wind's noise made its centroid flutter (23
  crossings, Drone allows 5). Each was changed at the parameter the
  window measures.

The resonator patches are measured on R2 for their level (§2.9). Their
R2 scrape peaks: Small Glass -16.0, Long Tube -9.6, Dry Block -10.3,
Low Gong -10.5, Bright Chime -15.8, Dull Stone -10.4 dBFS. The earlier
bodies, for comparison: Steel String -17.7, Wooden Bar -15.5, Bronze
Plate -22.3 (under the new window's -18). The new subtractive patches,
on their category's phrase: Sub Bass P4 -24.6 dB RMS, Soft Keys P3
-28.6, Wide Pad P2 -24.5, Sweep Lead P1 -22.1, Resonant Sweep P1 -25.0,
Noise Wash P1 -29.2.

### 10.24 The resonator's periodic bound (phase 5, M16)

2026-12-18, offline, `ResonatorPeriodicBoundTests` (Edit Mode, about
20 s on all cores). Rule 8 of phase 4 bounds a resonator struck every
10 ms at random places; a scene that strikes in step with a mode can
do worse, since each strike adds to the mode in phase. Measured: the
resonator at the extremes of rule 8 (string, bar and plate; brightness
−1 and 1; decay 0.1 to 20 s; master −12 dB; reverb 0.2; no limiter),
struck at full strength at the antinode of one of its first eight modes
every period of that mode (or, in a second table, every multiple of the
period of at least 20 ms), for ten seconds. The worst case was always
the bar, brightness −1, mode 1 (110 Hz), whose modes are the
lowest:

| Decay (s) | 0.1 | 0.3 | 0.5 | 1 | 1.2 | 1.5 | 2 | 3 | 5 | 10 | 14 | 20 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Peak, every period | 0.092 | 0.233 | 0.373 | 0.728 | 0.870 | 1.084 | 1.440 | 2.153 | 3.580 | 7.130 | 9.911 | 13.823 |
| Peak, every period ≥ 20 ms | 0.054 | 0.096 | 0.141 | 0.257 | 0.305 | | 0.495 | 0.733 | 1.209 | 2.390 | 3.316 | 4.619 |

The peak grows about in proportion to the decay time, as a mode's
build-up under periodic forcing does. Full scale is passed from 1.5 s
in step with the mode, and from about 4 s with strikes 20 ms apart or
more. **The factor**: `ResonatorStrikeBound.Scale` = min(1, 1.2 s /
decay), applied to a strike's strength in the scene, keeps every case
of the first table under 0.9 (the test asserts it: the worst scaled peak
is 0.870 at 1.2 s). The engine is unchanged, so a patch played by hand
still relies on the limiter (on in every host) for this case
([§11](#11-known-limitations)). A looser factor for scenes that cannot
strike faster than 20 ms (about 3.7 s / decay) is left to the owner
([Backlog](Backlog.md) §2).

### 10.25 Stage factors, absolute values and predicted streams (phase 6, M1)

Measured on the Mac (Apple silicon, macOS 15), Unity 6000.7.0f1, a
headless Editor, on 2026-12-19: the first sound figures not taken on
Windows. The tests named are in `Sonosthesia.Sound.Tests`
(`StageFactorTests`, `NoteCostTests`) and
`Sonosthesia.Sound.PlayTests` (`PredictedStreamTests`, `StageFactorSpikes`).

**S1: the stages on the 32 factory wavetable patches**
(`StageFactorSpikes.S1_FactorsOnTheFactoryWavetablePatches`, explicit). Each
patch played one note of 2 s at pitch 57, velocity 0.9, with envelope
4's attack and release factors both at −3, 0 and +3 octaves; the attack
and release measured by the descriptors (attack: to half the peak of
the 10 ms RMS; release: to 40 dB under the held level).

- Envelope 4 has the same form on every patch: 25 have four points
  with the sustain at point 2 (attack, one decay, one release
  segment); 7, the plucks and percussion, have three points and no
  sustain (attack and one decay, no release). So D2's cut is the one
  the patches were written with: the first segment is what is heard as
  the attack, and the last, where there is one, is the release.
- **Releases follow the factor on every patch that has one**: 19 of the
  19 that could be measured both ways (the other 6 had not reached
  −40 dB within 12 s at +3 octaves). For example Bell Pluck 39 / 254 /
  1986 ms, Deep Growl 23 / 126 / 956 ms, Vowel Pad 1526 / 2056 /
  11881 ms (−3 / 0 / +3).
- **Attacks**: of the 13 over 20 ms, 10 follow both ways (Comb Wash 28 /
  185 / 1191 ms, Metal Swarm 24 / 130 / 889 ms). The 3 that do not are
  pads with long attacks (Deep Hum, Hollow Wind, Drift Strings) whose
  2 s note ends before the slowed attack peaks, so the measure says
  nothing there. Attacks of 10 ms or less measure at the descriptor's
  floor of 10 ms whatever the factor; at +3 octaves they become 12 to
  85 ms.
- On a one-shot the release factor does nothing and the decay factor
  is what shortens or lengthens the hit.

**S2: a change in the middle of a segment** (`StageFactorTests`, the
`SoundSpike` category). A one-second attack segment (1500 updates) changed
at update 600:

| Change | Step before | Step at the change | Step after |
| --- | --- | --- | --- |
| Time −3 octaves, curve 0 | 6.67e-4 | 4.26e-3 | 5.32e-3 |
| Time −1, curve 0 | 6.67e-4 | 1.33e-3 | 1.33e-3 |
| Time +1, curve 0 | 6.67e-4 | 3.33e-4 | 3.33e-4 |
| Time +3, curve −1 | 3.65e-4 | 4.55e-5 | 4.54e-5 |
| Bend +1 (to curve 1) | 6.67e-4 | 9.98e-6 | (the new curve's) |
| Bend −1 (to curve −1) | 6.67e-4 | 4.00e-3 | (the new curve's) |

A time change keeps the value's place along the curve: the step at the
change is the new speed's own step, never larger than the steps after
it, and the segment ends within 2 updates of the time asked for, on
curves −1, 0 and 0.6, at ±1 and ±3 octaves. A bend changed in the
middle re-aims the rest of the segment from the present value: the
value does not jump, its slope does (6 times steeper at a bend of −1,
the steepest a curve gives at its start). A release factor sent during
a release moves its end to within 2 updates of the rescaled remainder.
So D6 holds as written.

**S3: cost** (`NoteCostTests.PhaseCosts`, explicit, category
`SoundPerformance`): eight held notes, the best of five interleaved rounds, in
nanoseconds per note-sample. M0 took the baseline on the code before
phase 6 (two runs); the other figures are after M7 (three runs, the
last after the subtractive change below).

| Case | M0 | After M7 | Change |
| --- | --- | --- | --- |
| Wavetable Plain, nobody addresses the notes | 65.90, 65.93 | 65.47, 65.34, 65.98 | none |
| ... a shape of 24 factors sent with each | | 67.41, 67.45, 67.57 | +2.3 to +2.5 % |
| ... all 24 factors ramping on each, resent every 3200 frames | | 67.56, 67.29, 68.25 | +2.1 to +3.6 % |
| ... 16 routes from the modulators to factors | | 67.68, 67.64, 68.50 | +2.6 to +3.9 % |
| Subtractive ladder, unison 1, nobody addresses the notes | 54.11, 54.16 | 54.70, 54.70; 54.38 | +1.1 %; then +0.5 % |
| ... a shape of 8 factors sent with each | | 56.25, 56.24, 56.32 | +3.9 to +4.0 % |
| ... 8 slots from LFO 2 to factors | | 56.71, 56.69, 56.77 | +4.8 to +4.9 % |

The first two subtractive runs were 1.1 % over the baseline, outside
M0's spread (under 1 %): every voice scanned the eight slots at each
update to learn whether one reached a factor. The synth now finds that
once per control block and tells its voices, and the third run is
within the spread. D13 holds: a note that nobody addresses costs what
it did, and one with every factor moving costs at most 4.9 % more. The
factors were kept in the destination set (S3's alternative, a block of
their own, was not needed).

**S4: predicted streams** (`PredictedStreamTests`, `SoundSpike`). The
control (the offset the voice follows, each send ramping linearly over
its ramp): on a 2 Hz sine sent every 800 frames, the ramped stream is
best aligned 800 frames late (a whole interval, 16.7 ms), the predicted
one 28 frames late; against the sine as it is, their RMS errors are
0.146 and 0.028. On a step of 1, the ramped stream reaches 1 and stops;
the predicted one reaches **2** (the ramp equals the interval, so the
line through the last two points doubles the step) and is above 1 for
25 ms. The sound, through the zipper measure's Z1 (a level offset on a
1 kHz carrier, [§10.11](#1011-control-at-60-hz-phase-4)), against the
trajectory sent every control block with no delay:

| Schedule | Ramped: residual at no lag | Ramped: at its best lag | Predicted: residual | Sidebands, ramped / predicted |
| --- | --- | --- | --- | --- |
| Every 800 frames | −18.7 dB | −52.8 dB (lag 768) | −33.8 dB (lag 0) | −64.2 / −63.9 dB |
| Editor jitter | −18.4 dB | −47.2 dB (lag 816) | −33.6 dB (lag 48) | −63.7 / −63.3 dB |
| Player jitter | −18.4 dB | −46.9 dB (lag 816) | −33.6 dB (lag 48) | −63.9 / −63.6 dB |

Prediction takes away the interval of delay and brings the stream 15
dB closer to the trajectory as it happens, at the cost of the shape: a
ramped stream, once its delay is allowed for, follows the trajectory
19 dB more closely than a predicted one does, and the prediction
overshoots every change of slope (a whole step, for a step). The
sidebands are the same. Prediction is worth having where the delay is
felt (a dragged finger) and the trajectory is smooth; the ramp stays
the default.

**Equivalences** (`StageFactorTests`, offline renders): a wavetable note
with seven factors sent with it differs from the same note on a patch
edited to the same shape by at most 1.2e-7 (peak 0.885); the
subtractive case by 0. A route from velocity to `Env4Attack`, a release
shape sent with the note-off, an envelope 1 peak against a halved
route, and absolute values on nine wavetable and six subtractive
destinations each equal their edited patch within 1e-5.

### 10.26 The accuracy of the stage factors (phase 6, M9)

`StageFactorTests.MeasuredTimesFollowTheFactors` (Edit Mode), the Mac, 2026-12-19. One oscillator at 880 Hz, no filter,
envelope 4 in straight lines (attack 80 ms to 1, decay 50 ms to a
sustain of 0.5, release 200 ms to 0), one factor at a time from −3 to
+3 octaves sent with the note. Each time is read where the output's
envelope (the peak of each 64-frame window, 1.33 ms) has gone 90 % of
the way through its stage, against 0.9 of the stage's time times 2^x:

| Factor | −3 | −2 | −1 | 0 | +1 | +2 | +3 octaves |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Attack, expected / measured ms | 9.0 / 9.3 | 18.0 / 17.3 | 36.0 / 36.0 | 72.0 / 70.7 | 144.0 / 144.0 | 288.0 / 288.0 | 576.0 / 574.7 |
| Decay (from the note-on) | 85.6 / 85.3 | 91.3 / 92.0 | 102.5 / 102.7 | 125.0 / 125.3 | 170.0 / 170.7 | 260.0 / 260.0 | 440.0 / 440.0 |
| Release (from the note-off) | 22.5 / 22.7 | 45.0 / 45.3 | 90.0 / 90.7 | 180.0 / 180.0 | 360.0 / 360.0 | 720.0 / 720.0 | 1440.0 / 1440.0 |

Every time is within 1.3 ms of what its factor asks, the size of the
measure's window; the test allows 1.5 ms plus 1 %. The engine itself
places a segment's end within an update (0.67 ms,
[§10.25](#1025-stage-factors-absolute-values-and-predicted-streams-phase-6-m1), S2).
With the cost and the stream modes of §10.25, these are phase 6's
measurements (its plan's M9).

### 10.27 What each block costs (phase 7, M8)

`WavetableEffectTests.CostCard` (explicit, `SoundPerformance`, about 11
seconds), the Mac (Apple M3 Pro), 2026-12-24, Editor, the Burst render
calls alone. Eight held notes of one plain oscillator with no filter, and
one block added at a time; the best of three interleaved rounds, in ns
per note-sample.

| Block | ns | | Block | ns |
| --- | --- | --- | --- | --- |
| The voice's own loop: envelopes, mix, pan | 15.5 | | Insert `Drive`, at twice the rate | 39.8 |
| An oscillator, no warp | 10.6 to 14.6 | | Insert `Fold`, at twice the rate | 30.5 |
| Noise | 2.7 | | Insert `Crush` | 3.5 |
| Modulation oscillator, as ring or phase | 4.5, 3.7 | | Feedback | 2.0 |
| Filter, 12 dB state variable | 2.3 | | Unison, each further part | 25.8 |
| Filter, 24 dB ladder | 33.0 | | A route | Under 0.1 |
| Filter, comb | 3.6 | | An LFO of the note, routed | 0.5 |
| Filter, drive | 11.4 | | Steps of the note, routed | 1.3 |
| 12 dB filter with audio-rate FM | 16.3 | | | |

The effects are shared by the voices, so theirs is the cost of a stereo
sample: chorus 17.0 ns, delay 7.5, reverb 13.8, equaliser 5.6.

A warp adds, alone and at note 60 against 7.7 ns with none: `Spectrum` 2,
`Sync` 10, `Squeeze` 14, `Bend` 16, `Mirror` 17.

**To read it.** Eight notes at four times real time, a quarter of one core,
is 651 ns per note-sample. An insert costs two to three times its primitive measured alone
([§10.15](#1015-modulators-filters-and-shapers-phase-5-m4-and-m5)); a
filter less than its own. The machine's pace moves by up to 8 % in a day,
so compare figures of one session only.

**The effects as modules** (phase 8, M2 to M4, `ModuleTests.EffectCostCard`,
2026-12-25), slot and limiter included, in ns a stereo sample: `Plate` 47.6,
`CombBank` 35.4, `Phaser` 29.2, `Echoes` 27.0, `Flanger` 25.1, `Bodies` 24.2,
`Tube` 22.5, `Compressor` 19.7, `Chorus` 19.2, `Reverb` 16.6, `GrainDelay`
16.4, `Delay` 11.9, `Equaliser` 9.5; an empty chain 1.1. A block of 256 frames
lasts 5,333 µs, so four of the dearest take about 1 % of it.

**The semi-modular instrument** (phase 8, M8 to M12, 2026-12-25), eight held
notes: a patch of three `Double`, two inserts a channel, one note slot and a
reverb runs 14.0 times faster than real time (186 ns a note-sample); one
`Wave` alone 155.9 times (16.7); every slot at its dearest 3.0 to 3.6 times
(720 to 866), which no factory patch comes to: the dearest of the 32, Rising Swarm, runs
8.5 times faster than real time (308), and half of them more than 25 times. The inserts alone, in ns a
mono sample: `Filter` 5.0 (24 dB 8.2), `Ladder` 52.4, `Drive` 13.3, `Comb`
6.6, `LoopFilter` 24.0 (a shift in its loop 41.1), `RingMod` 5.1, `FreqShift`
19.6, `Shaper` 22.3, `TableShaper` 25.0, `InsertPhaser` 23.5 (twelve stages
54.3).

## 11. Known limitations

What the code does today, after phase 9.
Work that would lift these is in the [Backlog](Backlog.md).

- **Sound graphs** (phase 9, [§2.21](#221-sound-graphs-phase-9)).
  - A note whose level is shaped by envelopes that steps start again can sound for
    ever, when they overlap. The factory graphs avoid it; a graph drawn by hand may not.
  - A plucked string is up to 12 cents sharp near C6.
  - The patch *Busy Wires* of `SlowNetwork` loses level in mono.
  - Held notes start again when a connection changes, and an edit is heard only while
    its window is drawn.
  - The builder's estimate of the cost is low, by 17 to 30 % in three graphs measured.
  - That swaps leak no native memory was seen by counting engines, not by measuring it.
  - Unity's graph window may call a graph unsaved when nothing in it differs, and ask;
    the whole Editor waits for the answer. Close graph windows before a test run.
- **The listener's volume does not turn down a tail in a `SoundBus`** (phase
  8, M6). What enters the bus is scaled, what already rings is not: with
  `AudioListener.volume` at 0 a long reverberation dies at its own pace.
  Switching the bus off silences it at once
  ([§4.9](#49-effects-and-root-outputs-measured)).
- **The keyboards have a frame of jitter.** On the direct path (the
  default since phase 3, M9) MIDI reaches the engine a constant 8 ms
  after it arrives, but the on-screen and computer keyboards are read
  once per frame: 8 to 25 ms from a press at 60 frames per second
  ([§4.6](#46-latency)). The pipe, still selectable (`inputPath = Pipe`),
  gives 22 to 39 ms. The output path is not measured, so the total to
  sound is not known.
- **Stalls while Windows has turned the display off.** On an unattended
  machine, once the display goes off, the Editor's main thread stops for
  0.7 to 0.85 s every 20 to 40 s (phase 3, M4). No event was late in
  those runs, which suggests the audio stops with it (a drop-out rather
  than late events); that was not measured. While the display is on
  there are no such stalls. Long tests run unattended keep the display
  on with `EditorProcessQoS.KeepDisplayOn` (`ThirtyMinuteStallRunDisplayOn`,
  the M6 runs); `ThirtyMinuteSequenceRun` does not.
- **Stalls in the Editor while the machine is locked, display on**
  (phase 3, M6). In a locked session the Editor's main thread stopped
  for about 450 ms (windowed) or 700 to 800 ms (headless) every 3.5 to
  13 s on average, with no GC, compile or refresh. The audio kept
  running, so the sequence's events arrived late (up to 0.58 s). A
  Windows player in the same state did not stall, and the same Editor
  run unlocked did not either (2026-12-16,
  [§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6)).
  Run live measurements in the Editor with the machine unlocked (check
  that no `LogonUI` process runs), or in a player.
- **Late events when the main thread stalls.** A stall longer than the
  scheduling margin (22 ms) makes events sent "now" late; a sequence
  scheduled ahead (0.1 s) absorbs shorter stalls. Phase 2's late events
  in the Editor were the margin, not focus ([§4.8](#48-the-unity-project)).
- **A send made late in the frame waits a frame.** Messages appear to
  reach the audio side once per frame. A send from a coroutine or
  `Update` arrived about 5 ms before its block (median). One from the
  test runner's enumerator, later in the frame, arrived about 21 ms
  before it, with 768 frames less margin (phase 3, M6, §10.8).
- **An insert still aliases when it is driven hard on a high note**
  (phase 7, M6). At twice the rate a full-scale sine of 4186 Hz leaves
  −48 dB at Drive 32 and −24 dB at Fold 32; at 1 kHz and
  Drive 16 it is under −90 dB ([§10.15](#1015-modulators-filters-and-shapers-phase-5-m4-and-m5)).
  An insert after filter 1 or in the feedback keeps the plain rate,
  8 to 48 dB worse. Reopened by a patch that is heard to alias. The warps
  give what M3 measured (−60 to −77 dB at notes 72 and 84 here); phase
  modulation, with the target's level raised, adds nothing below
  10 kHz ([§10.18](#1018-audio-rate-modulation-feedback-and-inserts-phase-5-m7)).
- **The top octave is a little duller.** The four-sample PolyBLEP that
  removed the aliasing (phase 3, M13) also lowers the harmonics near
  15 kHz by 5.7 dB and near 20 kHz by 10.6 dB (twice the two-sample
  version's loss). The
  triangle has the four-sample PolyBLAMP since phase 7 (M6): under
  −92 dB below 10 kHz up to note 108, where two samples left −79 at
  note 96.
- **A voice is centred unless a slot or its offset pans it.** There is
  no global pan parameter; only a slot whose destination is `Pan`, the
  note's `Pan` offset (phase 4, M3), the chorus and the reverb make the
  channels differ.
- **A value sent every frame with `SetParameter` or as an expression
  ramps and then holds.** `SetParameter` ramps over the parameter's smoothing time
  (10 ms for most) and a note expression over 20 ms, so a value sent
  every 16.7 ms moves for part of each frame and then waits: residuals
  of −17 to −38 dB against a smooth reference, sidebands at multiples of
  60 Hz of −59 to −64 dB ([§10.11](#1011-control-at-60-hz-phase-4)).
  Streams lift it (phase 4: `StreamVoiceParameter`, `StreamParameter`;
  residuals of −30 to −60 dB, at the floor of linear ramps); the old
  methods keep their behaviour.
- **Linear ramps between frames leave a floor.** Joining the points of
  a stream with straight lines (phase 4, D2) gives sidebands of about
  −64 dB at multiples of 60 Hz on a level moving at 2 Hz, and a residual
  of −33.8 dB on a resonant cutoff moving two octaves at 2 Hz. A ramp on
  a global parameter is linear in the parameter's unit (decibels for
  `MasterGainDb`, hertz for `CutoffHz`), which adds up to 3 dB to the
  residual and, for a level dipping towards silence through
  `MasterGainDb`, leaves the sidebands at −59 dB; the note's `Level` and
  `Cutoff` offsets do not have that cost ([§10.11](#1011-control-at-60-hz-phase-4)).
- **Events sent at frame 0 are smoothed like any other.** A patch sent
  as events to an engine that has just started ramps over its smoothing
  time (10 ms for most). A component does not do that: its instance
  starts with its patch's values in place (`Initialise`).
- **The ladder gets quieter as resonance rises.** There is no gain
  compensation; whether to add it is a listening decision.
- **The ladder costs four times the state variable filter** at one voice
  per note (39.8 against 156.8 times real time for eight notes): notes
  of one voice are not vectorised, only the unison parts of a note are
  (phase 3, M14).
- **Notes held across an audio configuration reset start again.** The
  generator sends them to the new instance (phase 3, M12), but from
  their attack, and the effect tails of the old instance are gone. A
  domain reload in Play Mode still loses them, with the component's state.
- **The mod wheel does nothing until a slot routes it.** CC 1 and the
  on-screen wheel set `ModWheel`; only Touch Lead among the factory
  patches uses it (on `Cutoff`). Wheel-controlled vibrato is a slot from
  `Lfo1` to `Pitch` scaled by the wheel (phase 3, M16), which no factory
  patch has.
- **A note's unison count is fixed when it starts.** Moving
  `UnisonVoices` changes the next notes, not the sounding ones. Detune
  and spread apply live.
- **Unison still costs.** Eight ladder notes at four voices run at
  about 30 × real time offline in lanes (phase 3, M14; 15 × with the
  parts one by one), against 40 × at one voice. The noise, amplitude and
  pan of each part are still scalar.
- **Modulation is evaluated at the control rate.** Every route updates
  every 32 frames (0.67 ms). Pitch, pulse width and cutoff ramp linearly
  between those updates (phase 3, M16), so a fast LFO on them is a
  piecewise-linear curve at 1500 points a second rather than a staircase;
  a 50 Hz sine is followed closely, faster shapes are not. Levels,
  resonance, level and pan still step per block. The cutoff ramp
  interpolates the filter's coefficients, not its frequency, which is
  exact at the block edges and close between them for the changes one
  block makes.
- **Text is small** in the world-space panel and at 720p, and run-time
  text has vanished after a long Editor session (restart).
- **Not verified** (2026-12-24). The owner has played the synth, on a
  phone and from a MIDI keyboard too, and is satisfied. Three things were
  never checked: a change of the audio device while notes are held (a
  reset of the configuration on the same device is tested), the total
  latency to the ear by a loopback recording, and the pressure of a pen
  or a screen as note Y or as a contact's pressure.
- **Android is a development aid.** The phone layout (phase 3, M5: band
  9 mm, keys and touch targets at least 9 mm) was measured in the Editor
  at three simulated sizes and played by the owner on a phone. Its cost
  on a phone was not measured. On a tablet the desktop panel is shown,
  with knobs of about 52 units.
- **The phone shows about two octaves.** Sixteen 9 mm white keys fit
  on a 6.5-inch phone; the octave buttons reach the rest. The pitch
  wheel is not on the phone layout.
- **The scraped resonator is approximate** (phase 4, M12 to M15). The
  bar and the plate are driven with the string's
  mode shapes sin(π k x), which is not where their modes are silent.
  The bound of rule 8 holds for strikes every 10 ms at random positions;
  strikes repeated at a mode's own period build up further, to 13.8
  (+22.8 dBFS) at 20 s of decay
  ([§10.24](#1024-the-resonators-periodic-bound-phase-5-m16)). The
  environments scale such strikes by min(1, 1.2 s / decay) in their
  mapping; anything else that strikes in step with a mode relies on the
  limiter (on in a host). Signal Z6 sits at its
  floor, −38.9 dB, above the −40 dB the other streams reach
  ([§10.13](#1013-the-scraped-resonator-phase-4-m12)).
- **Accepted in phase 7, each until something needs it.** An accepted
  limitation is proposed again only when a patch needs it, it is heard,
  or the platform changes.
  - The three levels, resonance, level and pan offsets of the
    subtractive synth change once per 32-frame block; pitch, pulse width
    and cutoff ramp per sample.
  - Only a comb's first peak is in tune at heavy damping: the fourth of
    440 Hz is 18 cents sharp at 1.5 kHz
    ([§10.15](#1015-modulators-filters-and-shapers-phase-5-m4-and-m5)).
  - `Sync` opens less above 1.8 kHz, and still aliases above note 84
    ([§10.14](#1014-the-wavetable-oscillator-phase-5-m3)).
  - A route from an envelope to a stage factor reads the envelope one
    update late (0.67 ms); the resonator takes no stage factor, and
    `NoteSynthState` publishes none.
  - `Drift` is brighter and rougher than the Calm patches it plays.
  - The C++ kernels of the probe are not kept in step with the engine;
    their tests are ignored without the DLLs.
  - A player build leaves settings that Unity wrote again, on the Mac too
    (`PC_RPAsset.asset` and a material there): put them back with git.

## 12. Risks

| Risk | Effect | Mitigation |
| --- | --- | --- |
| The scriptable pipeline changes between Unity versions | Rework of the host on upgrade | Host is a thin adapter; engine has no Unity audio types |
| Burst throughput falls short of C++ | Lower polyphony, most of all on standalone VR | Measured in phase 1 ([§10.1](#101-burst-against-c)): level on two kernels, behind on one, accepted. Kernels can move behind a native call |
| Audio drop-outs under frame load at small buffers | Unusable as an instrument | Measured in phase 1 at 256, 128 and 64: no missed blocks. Phase 3 (M4): thirty minutes headless and windowed with no frame over 34 ms and no late event while the display is on; the long stalls come with the display-off state of an unattended machine, where a drop-out is possible and not measured ([§11](#11-known-limitations)) |
| 6000.7.0f1 is the first 6.7 release and the Enhanced audio foundation is new | Defects in the output layer or the effect API | Classic foundation is one setting away; the POCs need only generators |
| GPL code leaks from an extension into the core | Core can no longer be distributed permissively | One-way assembly references checked by a test; origin recorded per file ([§6.1](#61-licence-position)) |
| Main-thread jitter on live input | Loose timing | Fixed-latency scheduling, built. Since phase 3 (M7, M9) the direct path schedules an event 8 ms after its arrival, which a main-thread stall does not delay for MIDI; the keyboards are still read once per frame ([§11](#11-known-limitations)) |
| Core code written too close to a GPL reference | Core forced to GPL | Core primitives are written from papers and permissive sources; record the source of every algorithm |
| DSP quality takes longer than expected (aliasing, filter stability, reverb colour) | Slow progress per primitive | Tiers; measured targets; start from published designs |
| Scope growth across the catalogue | No instrument finished | POC gates; an instrument is the unit of delivery, not a primitive |
| Hearing safety during development (feedback paths, unstable filters) | Loud output in headphones or a headset | A peak limiter at -1 dBFS ends the engine in the generator (phase 3, M10): the worst case measured, 25.9 dBFS without it, stays at the ceiling; the clamp and non-finite guard stay behind it in every host; default master gain -12 dB. The limiter does not make a loud patch quiet: -1 dBFS of sustained feedback is still loud in headphones |

## 13. Decisions

### 13.1 Taken by the owner on 2026-12-11

| Question | Decision | Effect |
| --- | --- | --- |
| Licence of the engine | A permissive core; GPL code only in separate extension assemblies | [§6.1](#61-licence-position): one-way references, a core that is complete alone, SPDX and origin in every file |
| Unity version | Install the latest Unity as needed; beta acceptable | 6000.7.0f1 (6.7 LTS) installed; scriptable effects, real-time messages and the Enhanced audio foundation are available ([§4.8](#48-the-unity-project)) |
| Where the code lives | A new Unity project in this repository, for this work only | `SoundSynthesis/` created; engine packages embedded under `SoundSynthesis/Packages/`. Replaced on 2026-12-15 by one project for every section ([§13.7](#137-taken-by-the-owner-on-2026-12-15-one-unity-project)) |
| Audio settings | Set whatever gives the most responsive and smooth real-time interaction | 256-frame buffer, Enhanced foundation, explicit 48 kHz stereo, output suspension off; smaller buffers were tried in phase 1 and not adopted ([§4.8](#48-the-unity-project)) |
| C++ comparison | Include it in the first phase | Done: [§10.1](#101-burst-against-c) |
| Which permissive licence | MIT | Every core source file starts with `// SPDX-License-Identifier: MIT`; `LICENSE.md` in each package ([§6.1](#61-licence-position)) |
| Control Signals | No dependency for now | The bridge of [§9.3](#93-control-signals-bridge) is deferred; `Sonosthesia.Sound.Signals` is not created |
| `ReactiveGeometry` | Leave the project alone | No file under `ReactiveGeometry/` is edited, moved or depended on, and its Editor is not driven by sound work. Restated on 2026-12-15, when the projects were merged: sound work edits and depends on none of the other sections' packages or assets ([§13.7](#137-taken-by-the-owner-on-2026-12-15-one-unity-project)) |
| How much to build | Write only what is needed | An assembly, type or parameter exists only when a milestone uses it; no scaffolding for later phases |
| Implementation | By other agents, from a written plan | [Phase 1](Done/Phase1-PipelineProbeAndSubtractiveSynth.md), then [phase 2](Done/Phase2-PlayableInterfaceAndModulation.md) |

### 13.2 Still open

1. **The licence of every package**, one question for all sections
   ([Backlog](Backlog.md) §2).
2. **Whether and how a Control Signals bridge is added.** Deferred by the
   owner. The plans of phases 8 and 9 leave it out (phase 8, §2.3): it
   stays a package of its own, when the owner wants it. Since 2026-12-15, `com.sonosthesia.signals` and the sound
   packages are embedded in the same project, so a bridge can be a small
   package of its own that depends on both.

What stood here before was settled on 2026-12-24
([§13.11](#1311-taken-by-the-owner-on-2026-12-24-for-phase-7)).

### 13.3 Taken by the owner on 2026-12-12, for phase 2

Recorded in full in the phase 2 plan, §2. In short:

| Question | Decision |
| --- | --- |
| Burst against C++ | Keep Burst C#, accepting the gap on the delay-network kernel ([§10.1](#101-burst-against-c)) |
| Phase 2 scope | A UI Toolkit keyboard and patch panel first; then presets, basic effects, modulation matrix and unison. The input latency rework and serious performance testing wait |
| Envelope editing | A custom ADSR graph element; Unity's curve editor is Editor-only |
| UI contexts | Screen panel, world-space panel and Editor Inspector from the same controls; XR with a headset later |
| Note model | Note instances are independent, including the same key twice; per-note X and Y are modulation sources routed by the patch |
| Modulation routing | A slot table |
| UI checking by agents | A windowed Editor with screenshots |

### 13.4 Taken during implementation

Choices the implementing agents made, with the reason and what was
rejected. Sources: the [phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md)
§10, the [phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md) §11,
the [phase 3 log](Done/Phase3-LatencyRobustnessAndPhoneLayout.md) §9,
the [phase 4 log](Done/Phase4-FineGrainedControl.md) §9,
and the [phase 5 log](Done/Phase5-WavetableInstrumentAndEnvironments.md) §9.

| Decision | Reason | Rejected |
| --- | --- | --- |
| Live events are scheduled 1056 frames ahead | Exact timing: live equals offline bit for bit. The smallest margin seen was 32 frames | Time zero, meaning the next block start: jitter of a whole burst |
| The caller chooses voice identifiers | `NoteOn` answers at once, with no round trip to the audio thread | Identifiers assigned by the engine |
| A 32-frame control block, with invariance to the host's block size as the central test | Host blocks of 37, 64, 256 and 1024 give identical output | |
| An approximation of `tanh` in the ladder (error 3.9e-8) | With `math.tanh` the ladder ran at 16 times real time | `math.tanh` |
| Two-point PolyBLEP, and PolyBLAMP for the triangle | Enough up to note 72; more was out of scope for phase 1. Replaced for saw and pulse in phase 3 (M13, next table) | minBLEP, oversampling |
| The ADSR re-aims its decay when the sustain level changes | Otherwise the level jumps when sustain begins | |
| RtMidi (`jp.keijiro.rtmidi` 2.2.0), polled once per frame | MIT, no dependencies, resolves on 6.7 | Minis 1.3.2, which depends on `com.unity.mathematics` and an older Burst |
| CC 7 cannot raise the master gain above -12 dB; disabling an input sends a note-off per note it started | The hearing-safety rule; notes from other inputs keep sounding | Full-scale CC 7; all notes off on disable |
| Live tests are Editor tests that enter Play Mode in an empty scene | They can use Editor-only helpers, and no open scene runs beside them | A Play Mode test assembly |
| UI Toolkit with the Panel Renderer component | The 6.7 manual marks UI Document as obsolete | UI Document. No comparison with uGUI is on record |
| A custom `EnvelopeGraph` element (owner) | `CurveField` is Editor-only | `CurveField`, `AnimationCurve` |
| Each control is a model and an element; a drag is followed by the model's pointer id | Testable without a panel; pointer capture can lag one event | `HasPointerCapture` |
| The UI receives tapers as functions | The UI assembly cannot see `ParamInfo` | A reference from UI to Engine |
| Theme variables on the class `sound-ui` | The same sheets work in a run-time panel and in an Inspector | `:root` |
| The keyboard is a UXML document of its own | It can be a separate world-space panel | One panel for everything |
| A patch is keyed by parameter id (the enum value's name) | The order of the enum may change; names may not | Storage by index |
| `SetParameter` writes `initialPatch` in Play Mode too | The Inspector shows live values, and a recreated instance starts from them | Writing only outside Play Mode (what the plan said) |
| The monitor always exists (about 17 KB), with a peak cursor per reader | The main thread never writes it | A monitor created on demand |
| Effect parameters are appended after `MasterGainDb` | The phase 1 indices, and the golden, stay as they were | Grouping them by section in the enum |
| An effect that is off is skipped and cleared after a 20 ms fade | Costs nothing when off; switching on starts from silence, not from an old tail | Processing every effect always at mix 0 |
| The reverb is fed the mid signal and gives two decorrelated outputs | The FDN of phase 1 had one input; its alternating-sign output taps decorrelate the channels | A reverb per channel |
| `Toggle` for the effect switches | The built-in control, styled by the theme; a 24 px box for touch | A two-button `ToggleButtonGroup` (Off, On) |
| Modulation parameters are appended after the effects; a note with no active slot skips the offsets | The golden renders and every earlier index stay as they were, and a synth without routes pays only the loop over the slots | Applying zero offsets always, which would have to be proven neutral for the golden at every clamp |
| A slot's source and destination are `DropdownField`s, its amount a `Slider` with a value label | Fourteen sources and eleven destinations do not fit as button groups in a row; a bipolar slider reads as a centre detent | Knobs for the amounts; button groups |
| The envelopes and effects row and the modulation table share one row as two pages of a `TabView` | The 1080p layout had no height left for a third row; a fixed page height keeps the keyboard's size | A third row (the keyboard would shrink), a separate modulation panel |
| The keyboard sends expressions from `Flush`, once per frame | A touch can raise several move events per frame; one send per note and expression keeps the event queue for notes | Sending on every move event |
| `Key` source is (pitch − 60) / 60 | The plan's definition: ±1 over five octaves either side of middle C | |
| Unison voices are parts of a note slot, with part 0's arithmetic unchanged | Polyphony, stealing, envelopes and modulation stay per note; one voice renders bit for bit as before | Unison voices as extra slots of the pool, which would steal notes and multiply the per-note work |
| The unison count is read when a note starts | A count that changes under a sounding note would start or cut parts mid-note | Live count changes with a fade per part |
| Part k's noise seed is the slot's seed mixed with k; part 0 keeps the slot's | Decorrelated noise per part; the golden render keeps its seed | One shared noise source |
| A stepped parameter with no unit shows a whole number | `UnisonVoices` reads "3", not "3.00" | A unit for counts |
| The unison section sits in the top row | The 1080p and 720p layouts had room there; the pages keep their height | A third page |
| The screen panel scales in `Expand` mode | The layout needs 1920 x 1080 units; `Expand` never gives less at any aspect, and is the same as before at 16:9 | Matching width and height halfway, which gave 2133 x 960 at 20:9 and 1646 x 1234 at 4:3, where the Modulation page overflowed |
| The Android player is landscape only and stays inside the safe area | The panel is laid out for landscape; a cut-out would hide controls | Portrait; drawing under cut-outs |
| The Android build is a menu item that restores the active target | The owner can rebuild; the Editor stays on the desktop target, where tests and the probe DLLs run | Leaving the project switched to Android; build profiles |
| The probe reads `MXCSR` only behind `IsSse2Supported` | Burst needs SSE2 for that read and refused the ARM64 build with the weaker `IsSseSupported` guard | Excluding the probe assembly from players |
| The phone layout is a second UXML document bound by the same binding (phase 3, M5) | Binding by element name needs no change; the desktop document and its layout checks stay as they were | Templates shared by both documents (the plan allowed it; nothing needed it); one document restyled by a class |
| Its own Panel Settings of constant physical size, USS in units of 1/96 inch | A target written as 34 units is 9 mm on any phone, which is what the targets are stated in | Scaling the 1920 x 1080 panel, where a knob is 3 mm on a phone |
| The chooser swaps the `PanelRenderer`'s document and settings before the panel binds, and `simulatedDpi` copies the settings with a scaled reference DPI | One scene for every device; the Editor can show and measure the phone layout at a phone's size | A separate phone scene; faking `Screen.dpi` |
| `PianoKeyboard` takes a lowest note and a white key count; the whole-octave attributes stay | The phone fits a count that is not whole octaves; the desktop panel and its tests are unchanged | Replacing `octaves` |
| The key count is worked out from the keys' own width on every geometry change | The band and padding take part of the screen; a rotation or resize recounts | A count from `Screen.width` |
| Android Back is read as Escape through the Input System's `Keyboard.current` | The project's active input handling is the Input System; Unity maps Back to Escape | The legacy `Input.GetKeyDown`, which is off in this project |
| Page scroll bars 34 units wide without arrow buttons | A target rule for every touch target; a finger scrolls by dragging the page | The default 13-unit bar |
| The direct path's clock is the upper envelope of (frame − timestamp × rate), falling by at most 1000 ppm (phase 3, M7) | Blocks come in bursts: the envelope sits on each burst's latest block, so a frame mapped from now has not been rendered, and a burst never makes it jump back. The decay follows an audio clock slower than the CPU's | The plan's mapping "smoothed over the last second" (a fit would sit inside the bursts and hand out frames already rendered); `dspTime` (it is the mix cycle's, read on the main thread through the report) |
| The clock starts again when the engine has stood still, and both input paths read it (phase 8, M7) | A pause stops the engine and not the CPU's timestamps, so an envelope that only falls slowly put every note off by the length of the pause; and `AudioSettings.dspTime` parts from the pipeline's time at each pause, which made the pipe's events late | A faster fall (it would sit inside the bursts); asking to be told of pauses (a source can stop for other reasons, and Unity tells no one); measuring the gap between the two times at each pause (the clock already had the answer) |
| The clock is published under a sequence lock; readers retry | The audio thread never waits; a reader on any thread gets a consistent pair | A lock; two separate atomic words |
| Two single-producer rings (main thread, one other thread), drained at every block, events tagged with the instance's generation | A ring per producer needs no compare-and-swap; the generation drops an event stamped for an instance that has ended instead of applying it, at a wrong frame, to the next | One multi-producer queue; clearing the ring when an instance starts, which loses the events written between its creation and its first block |
| The direct path's shared memory is reference counted and lives as long as the component | A MIDI thread can hold it across a disable and enable of the component and across instances; the last holder frees it, never the audio thread. Released before an assembly reload, which would lose the pointer | Owning it in the control half (freed with each instance, under a producer on another thread); freeing it in `OnDisable` (a producer made earlier would write to a dead link) |
| Arrival from the Input System device's `lastUpdateTime`, taken as now when older than two frames | The only input time available to a polling component and to a UI Toolkit callback; a stale device time would schedule an event early, and late | UI Toolkit's `EventBase.timestamp` (set when the event object is made, during the UI update) |
| MIDI is parsed and mapped on RtMidi's thread, with one spin lock over the callbacks; what needs the main thread goes through a preallocated queue (phase 3, M8) | A MIDI note keeps its time while the main thread stalls (a 300 ms sleep: margins 558 and 507 frames, none late); the lock is held for a few microseconds and never by the audio thread; the lock also lets the main thread release held notes as the ring's producer when the component is disabled | Polling once per frame (a stall delays every note); a queue to the main thread for the notes too (the stall again) |
| The port list is read every 2 s on the main thread | Its cost was measured at 0.025 ms (no device; the plan's rule: main thread under 1 ms) | A thread of its own for the scan |
| The direct path is the default; an event is scheduled 384 frames after its arrival and never less than 384 after now (phase 3, M9) | In a player, 384 left a smallest margin of 148 frames over 1000 live notes and 176 over 4082 sequence events, none late; at 512 the margins were 292 and 434. The floor plays a keyboard press handled a frame late at once instead of late | Keeping the pipe (22 to 39 ms); a latency counted from arrival with no floor (every keyboard press late); 512 frames (4 ms more for no event saved) |
| A peak limiter with instant attack, no look-ahead, stereo-linked, -1 dBFS, 100 ms release, always on in the generator, a `Dsp` primitive with an offline option (phase 3, M10, plan D7) | No added latency; exactly transparent under the ceiling, so golden renders and live-equals-offline hold; the worst case measured (+25.9 dBFS) stays at the ceiling | Look-ahead (adds latency); a patch parameter (a patch could turn the safety off) |
| The limiter keeps the reduction (1 − gain) as its state | Decaying the gain itself towards 1 stalls short of 1 in float | Snapping the gain to 1 at a larger threshold |
| Nine note slots for eight notes; at full polyphony the stolen note fades in its slot while the new one starts in the spare (phase 3, M11) | The new note sounds on its own frame instead of 5 ms late; the cost is bounded at nine slots (eight ladder notes with a steal every 5 ms: 33.6 times real time); output identical up to the first steal, so the golden renders were recorded again under rule 4 | Cutting the stolen note without a fade (a click); a larger pool (more cost for nothing a player hears) |
| The generator keeps the held notes on the main thread and sends them again, with their identifiers, to a new instance (phase 3, M12) | Every input already goes through the generator or tells it on the main thread (MIDI's queue), so one table covers them all, and the inputs keep their identifiers for the release; tagging each note with the instance it was sent to keeps a note started on the new instance from being sent twice | Each input restarting its own notes (three copies of the logic); carrying the voice state across (the new instance may have another sample rate) |
| Saw and pulse corrected by the four-sample PolyBLEP of the integrated cubic B-spline (phase 3, M13, the first option of the plan) | It met the target with room: -83.9 dB below 10 kHz at note 84 (the target -60), at no measurable cost (eight SVF voices at 159 times real time, against 154 to 164 before). It needs no state and no latency | 2x oversampling with a half-band IIR, the plan's second option, not needed; it would cost an oversampled oscillator per part and a crossfade across its threshold. The price of the B-spline is a duller top octave (§11) |
| The unison parts of a note in `float4` lanes, oscillators and filter; notes of one voice left scalar (phase 3, M14) | The parts of a note share the filter coefficients, shapes and pulse width and start and stop together, so lanes need no packing; the filter stage alone gave 1.78 times on eight ladder notes at unison 4, past the stop rule's 1.5, and the oscillators took it to 2.0. Keeping the scalar loop for one voice, in its own loop, leaves those notes as fast as before | Packing the parts of all sounding notes into groups of four, as the plan described (notes start and update on their own frames, so the voice loop would have to run sample by sample across notes); lanes for one voice (three lanes wasted) |
| The probe's delay-network kernel keeps its positions, line starts and lengths in locals for the block (phase 3, M15) | The listings showed LLVM loading the eight stored positions as one vector each sample, which stalls store forwarding; two changes gave 1.74 x with identical output | A power-of-two mask (the wrap was already a branch-free `cmov`); changing the C++ to match (the comparison keeps its starting point); the same change in `FdnReverb`, which has no such load |
| A second source per slot as a scale, `ModNScale`, appended after the unison parameters; `None` scales by 1 (phase 3, M16, plan D9) | Existing patches, the golden renders and the phase 2 modulation tests are unchanged; the mod wheel scaling LFO 1 is the vibrato of phase 1 | A second source added to the first; a depth parameter per slot for the wheel only |
| Pitch, pulse width and cutoff ramp per sample only while a slot routes to them, by interpolating the phase increments and the filter coefficients (plan D8) | A fast route no longer steps at the 32-frame edges (32 times smaller change per frame at 50 Hz) at 1.8 % (pitch) and 2.9 % (cutoff) on eight ladder notes, under the plan's 10 % rule for the cutoff; a note with no such route runs the code of before | An exponential or a tangent per sample (the exact curve, at several times the cost); ramping only the slot's offset, which would need the increment split into base and offset in every oscillator; ramping always (the golden renders and every note would pay for it) |
| The pipe stays, behind `inputPath` on the generator | Both paths can be compared in one session (plan D5), and the pipe remains a fallback | Replacing the pipe |
| The zipper targets are relative to the floor of linear ramps, a render of straight lines between the stream's points (phase 4, M1) | Per-voice streams every 800 frames land within 0.1 dB of that floor, so the engine's block steps cost nothing measurable, and the plan's "20 dB below the baseline's sidebands" lies below the floor of any linear ramp (−64 dB on a level) | Absolute targets that no linear ramp can meet; a curve through the points (a frame more delay; accepted as a limitation in phase 7) |
| Per-voice offsets are ten smoothers per note, advanced only while a flag says one moves, added to the modulation sums in real units (phase 4, M3) | A note nobody addresses runs the code of before (rule 3, golden renders unchanged); offsets and slots add, so a script and the matrix work together | Absolute per-voice values; a separate modulation source per offset |
| The memory of streams is a class of its own, `SynthStreams`, on the main thread: per note the latest offsets and each stream's last send, giving each send the ramp of the time since the last (phase 4, M4) | The offline tests use the generator's own ramp rule without a generator; after a reset the held notes' offsets are sent again at the note-on's frame | Keeping streams in the held-note table; a fixed ramp per send |
| The resonator's mode weights ramp per sample within the block a contact moves (phase 4, M12) | Stepped per block they differed from the ramped ones by −31.6 dB on Z6; one multiply-add per active input per sample, only while moving | The instrument interpolating its inputs; per-block weights |
| The resonator's drives were halved (a contact's 2 to 1, a strike's 0.5 to 0.25) before it was heard (phase 4, M12, rule 8) | The worst peak of the bound's cases was 1.59 (+4.0 dBFS) without the limiter; halved, 0.80; the engine is linear, so every peak halves | Relying on the limiter alone |
| Inputs send their events from `Update`; a scene object that would send later queues them and sends from its next `Update` (phase 4, M15) | An event sent later (phase 4 read: after the generator's send point) arrived about 400 ms late after a stall. Phase 5, M1 found no send point: events sent alone keep their margin from anywhere in the frame; the late one carried its frame's stream frame, worked out earlier (§2.3) | Sending from coroutines or `LateUpdate`; moving the generator's send later (no send point to move, phase 5, M1) |
| A scene's physics strikes are timed from their physics step: in the next `Update`, at `FrameAfter(fixedTime − previous frame's time)` (phase 4, M15) | In a collision callback `Time.time` equals `Time.fixedTime`, so the step's place in the frame comes from the previous frame's time; two landings 12 ms apart in one frame stay 576 samples apart | Sending at the frame's time (landings in one frame would sound together) |
| The scene menu is a component that adds its button to a named slot of whatever document the scene shows, and the builders write the same list in every scene (phase 4, M16) | Every band and header of the play scenes already had a `bandButtons` slot; one component serves the panel, the phone band and the demo bands, and loading a scene needs only its name in the Build Settings | A menu scene of its own (one more scene to load); a button written into each document |
| The second instrument's host shares an abstract `SynthGeneratorBase` and two core structs, `SynthControlCore` and `SynthRealtimeCore`, which each instrument's control and real-time structs hold (phase 4, M13) | Unity's `IControl<T>` and `IRealtime` are implemented by structs and generic over them, so the structs cannot share a base; holding a core struct keeps the shared code in one place, inlined by Burst, and leaves each instrument's struct as the engine's calls. Extracted first, with every test unchanged | One generic real-time struct over an engine interface (an interface call per block through a pointer Burst cannot see); copying the host for the resonator |
| A patch names its instrument in an optional field; empty for the synth; a generator refuses another instrument's patch with a warning; the resonator's user patches in their own folder (M13) | Every earlier file loads unchanged; one library and one bar serve both; a patch applied to the wrong instrument would set nothing and silently rename the current patch | A file extension or a folder per instrument only (a file moved by hand would load into the wrong one); a format version bump |
| The binding's by-name part extracted as `ParamControlBinder`, keyed by parameter index, reached through delegates (M13) | Both panels bind knobs, choices and sliders the same way; the synth's envelopes and slot text stay in its binding, on the binder's `TextShown`; every UI test passed unchanged | A generic binder over the parameter enum (C# enums do not convert to `int` in generic code without boxing or `Unsafe`); a copy for the resonator |
| The safety stage is tested by a hook that makes the body's state NaN when an instance starts (`PoisonNextInstance`, M13) | A NaN through a parameter is clamped into range by `ParamSpec.Clamp`, so it cannot reach the output that way; the hook exercises the real stage on the real audio thread | Feeding NaN through an event (clamped); testing the stage offline only |
| The note instruments share `NoteSynthGeneratorBase`, extracted from the subtractive generator first and checked with every test unchanged; inputs take the base and speak four performance controls each instrument maps (phase 5, M10) | Every input plays the new instrument with no copy of its logic; the subtractive synth's typed API and serialized references are unchanged; the inputs need no knowledge of either parameter table | An interface the inputs call per instrument (the held-note table and the streams would be copied); inputs that know both parameter tables |
| The wavetable instrument's table slot is the table's index in the generator's `WavetableSet`; a table is written into the instance's bank when first chosen and never rewritten while the bank lives; a new instance gets a new bank (phase 5, M10) | The engine reads the bank with no lock and no fence beyond the event that names the slot, which is sent after the write; a bank has sixteen slots and a set at most sixteen tables, so no slot needs reuse | Assigning slots in the order tables are chosen (a slot table to keep and send); rewriting a slot in place (the audio thread may be reading it) |
| The wavetable instrument's bend is its own `PitchBend`, an amount scaled by the patch's `BendRange`; an input's bend arrives as an amount (phase 5, M10) | The range belongs to the patch, as a hardware synth's does; MIDI's bend in semitones becomes semitones ÷ the input's range | Mapping the input's semitones to the wavetable instrument's range (a patch with a range of 12 would then follow the input's 2) |
| A bank still held when its generator goes is handed to the store, which releases it once the instance lets go, settled on every use of the store, every frame of a wavetable generator and every Editor update (phase 5, M10) | Unity disposes an instance after its component's `OnDestroy`, so the generator cannot always wait for it; the first form kept such tables until the domain reload, and the reset test counted the leak | Waiting in `OnDestroy` (it would block the main thread on the audio thread); freeing the tables in the control's `Dispose` (the store is main-thread state) |
| The safety stage's test poisons the wavetable instrument's limiter gain with minus infinity (phase 5, M10) | A NaN gain is never applied (every comparison with it is false), so the output stayed finite and the stage never ran; minus infinity multiplies every frame until `Reset` restores the gain | Poisoning a parameter (clamped) or a voice (only while it sounds) |
| A patch's energy band is the one the harness measures on its phrase; the name is kept (phase 5, M11, M14) | Rule 7 of the phase: patches are written from values and descriptors. Five of the first eight drafts were tagged by ear in another band | Tags by ear; moving the thresholds to fit the tags |
| A macro is measured on its category's phrase at 1 against 0 (phase 5, M11) | On a short sound the note had decayed before the plan's sweep phrase moved the macro, so four macros measured nothing | The sweep phrase P5 against P1 (it keeps the peak check) |
| The breakpoint editor sets the sustain and the loop in lanes beside the curve, and keeps the engine's rule that a loop ends at or before the sustain (phase 5, M12) | Markers dragged in the curve fought with the points for the pointer; a stored patch that breaks the rule is still shown as stored | Markers in the curve; an editor that allows what the engine refuses |
| The phone layout serves any note generator (phase 5, M13) | Both note instruments get one phone layout; its tests run for both | A copy for the wavetable instrument |
| The engine's event queue holds 1024 events, not 256 (phase 5, M16) | A wavetable patch sets 371 parameters at one frame: applied while notes played (a mood change, the preset walker), it lost its last 115. Every golden held | Spreading a patch over several frames (it would be heard changing); a queue per instrument |
| A resonator's strike is scaled by min(1, 1.2 s / decay) in the scenes (`ResonatorStrikeBound`, phase 5, M16) | A strike repeated at a mode's period builds up in proportion to the decay: 13.8 at 20 s ([§10.24](#1024-the-resonators-periodic-bound-phase-5-m16)); the factor holds at any striking rate. Its price is that a long body struck rarely is faint (`Storm`'s plates) | The looser 3.7 s / decay with a minimum spacing enforced by each scene; the limiter alone. The choice is the owner's ([Backlog](Backlog.md) §2) |
| Emitters are spatialised by Unity's 3D panning and play their voices centred (phase 5, M1, M16) | Spike 2 measured −20 log10 d within 0.1 dB and the balance by azimuth; under spatial blend 1 a generator's own pan and width are lost anyway | The plan's fallback of a gain and balance computed by the emitter (not needed) |
| `Orbits` holds its bodies to rings round a home attractor (a spring, a speed governor and a core) (phase 5, M18) | Free orbits under the attractors' pull collapsed onto them or came to rest in their cores: the physics step loses energy at close passes | Free orbits (Backlog §6, by the plan's stop rule) |
| `Storm`'s charge rate follows energy squared, and its throw is its own impulse away from the point under an arc (phase 5, M19) | The director's breath alone (±0.06) gave an arc every 3 to 4 s at energy 0; Unity's explosion force at the raised tips pushed balls on the floor down | A linear rate; `AddExplosionForce` |
| A scene is measured in the player by a component of the demos' assembly that restarts its generators with a block history and sums their times per audio block (`SceneSoundMeasurement`, phase 5, M20) | It must stop the scene's own scripts round the restart, which the package cannot know; Unity renders all generators on one thread, so their times add | A measure in `SynthMeasurement` (the package); measuring each generator alone |
| An environment's emitters play copies of their patches without the reverb, with the master gain lowered by what the reverb's mix had taken, and send the rest to one bus (phase 8, M17) | The factory patches stay as other scenes play them, the balance is kept to half a decibel, and the peaks the scenes draw and the limiter see what they saw | Turning the reverb off after the patch is applied (a moment with both); lowering the source's volume (the drawn peaks rise by up to 3.7 dB); new patches for the scenes |

### 13.5 Taken by the owner on 2026-12-14, for phase 3

Recorded in full in the
[phase 3 plan](Done/Phase3-LatencyRobustnessAndPhoneLayout.md), §2.1. Its
§2.2 lists the planner's defaults, which the owner has not yet
confirmed. Phase 3 was built from 2026-12-14 to 2026-12-16. In short:

| Question | Decision |
| --- | --- |
| Phase 3 scope | Every item of Backlog band P2 (latency, late events, aliasing, voice cost, measurements outside the headless Editor, a limiter, a spare voice slot, MIDI hot-plug, notes across a reset, the delay network against MSVC, a second source per slot), scene builders, scene tests, and a phone layout |
| Running unfocused | Unity is configured to run properly when not focused before anything is measured |
| Late events after stalls | At most three thirty-minute runs; find the cause without over-investing; record each run's state and late events |
| Phone layout | The keys take all the space; a small band on top shows the important information; a button opens every setting in tabs. As many keys as fit without being too small to touch conveniently, not necessarily whole octaves |
| Android | A development aid for testing multitouch without a multitouch screen. MIDI is not expected on it. Issues found only on Android may be worked around, after the owner confirms the shortcut |
| Burst against MSVC on the delay network | Look at why and optimise reasonably, without over-investing |
| Documents | Updated, the Backlog included, in each milestone of the phase |

### 13.6 Taken by the owner on 2026-12-15, for phase 4

Recorded in full in the
[phase 4 plan](Done/Phase4-FineGrainedControl.md), §2.1. Its §2.2 lists the
planner's defaults, which the owner has not yet confirmed. Phase 4 was
built on 2026-12-16, after phase 3 finished. In short:

| Question | Decision |
| --- | --- |
| Phase 3 | Not closed: it goes on from its M7, and phase 4 starts after it |
| How a script addresses one voice | Per-voice offsets on the ten modulation destinations of [§2.11](#211-modulation-and-note-expressions), in real units, added to the matrix's sums. Not more note expressions, and not an absolute per-voice value for every parameter ([§7.3](#73-parameters-and-modulation) as first written) |
| The instrument with no note model | A scraped modal resonator: tuned resonators excited by friction noise that follows hand speed and pressure. Not a bowed string waveguide |
| Sources for the demo scenes | A script, a touch surface where each pointer is a voice, and scene objects. No XR hand |
| State published to the scene | Voice state per frame, the measured level of each voice, timed voice events, band energies; through a C# API in the sound packages, with no Control Signals dependency ([§9.3](#93-control-signals-bridge) stays deferred) |
| The new scenes on the phone | One APK, with a menu to move between scenes |

### 13.7 Taken by the owner on 2026-12-15: one Unity project

| Question | Decision | Effect |
| --- | --- | --- |
| How many Unity projects | One, `Unity/`, on Unity 6.7 LTS, for every development area; all packages in its `Packages/` folder | `SoundSynthesis/` and `ReactiveGeometry/` merged into `Unity/` ([§4.8](#48-the-unity-project)). Sound settings kept; the other sections moved from 6000.6.9f1 to 6000.7.0f1 |
| Why | Resolve dependency problems ahead of time, in particular the future interaction of Sound and Control Signals | A bridge needs no change of project ([§13.2](#132-still-open), item 3) |
| Package versions | Every `com.sonosthesia.*` package at 2.0.0 | The sound packages went from 0.1.0 to 2.0.0, with their dependencies on one another |

Two consequences were drawn when the change was made, not decided by
the owner: the rule of 2026-12-11 to leave `ReactiveGeometry` alone
became "sound work edits and depends on none of the other sections'
packages or assets" ([§13.1](#131-taken-by-the-owner-on-2026-12-11));
and the product name and Android identifier stay those of the sound
project ([§4.8](#48-the-unity-project)).

### 13.8 Taken by the owner on 2026-12-17, for phase 5

Recorded in full in the
[phase 5 plan](Done/Phase5-WavetableInstrumentAndEnvironments.md), §2.1. Its
§2.2 lists the planner's defaults (D1 to D24), which the owner has not
confirmed. Phase 5 is planned and not started; nothing of it is built.
In short:

| Question | Decision |
| --- | --- |
| The direction | Work towards instruments in the manner of MASSIVE and ABSYNTH; demo scenes with more patches over wider ground, geared to real-time control, artistic physics sonification and immersive environments ranging from soothing to electrifying |
| How much instrument work phase 5 holds | The wavetable instrument, whole: three wavetable oscillators with warp modes, a modulation oscillator, noise, feedback, two filters with a serial-to-parallel blend, insert and master effects, looping breakpoint envelopes, step and pattern modulators, eight macros. The ABSYNTH-like instrument is the phase after and reuses what this one builds. Not the core only, not both at once, not a DSP graph first |
| Whether the demo scenes may depend on other sections | No: sound only, as in phases 1 to 4. No bridge to Control Signals ([§9.3](#93-control-signals-bridge) stays deferred) or Control Channels, and no Reactive Geometry visuals |
| How the environments place sound in space | Positioned sources: several instrument instances in one scene, each on its own 3D `AudioSource`, spatialised by Unity, with a camera that moves through them. No XR. What several instances cost, and what Unity does with a positioned generator, are measured first |
| The interface of the new instrument | A panel generated from the parameter metadata, which later instruments reuse, with three hand-made controls (a wavetable view, a breakpoint envelope editor, a step editor); on the phone, a band with the patches and the eight macros |

### 13.9 Taken by the owner on 2026-12-19, for phase 6

Recorded in the
[phase 6 plan](Done/Phase6-PerNoteShapeAndDirectControl.md), §2.1;
its defaults (§2.2, as M0 corrected D3 and D8) were confirmed at its
play checkpoint the same day. In short: the sound engine is changed
(not worked around) so that every note can carry the shape of its
envelopes, as stage factors (attack, decay and release time, attack
and release curve, peak; zero is the patch) on every envelope of the
wavetable instrument and the subtractive synth, addressed as
destinations; with absolute per-voice values and a predicted stream
mode in the same phase; for [Virtual Instrument](../VirtualInstrument/Overview.md),
whose Phase 1 depends on it. [§2.17](#217-per-note-shape-and-direct-control-phase-6)
describes what was built.

### 13.10 Taken with the owner's word on 2026-12-23: Sound's MIDI input on the MIDI section

The owner asked for the proposals of the [code health check](../General/CodeHealth.md)
to be implemented; its X4 makes `com.sonosthesia.sound.midi` depend on
`com.sonosthesia.midi` and `com.sonosthesia.midi.rtmidi`. The sound engine
itself (`com.sonosthesia.sound`) and its panels still depend on no other
section. MPE was not added: a channel's bend still bends every voice.

### 13.11 Taken by the owner on 2026-12-24, for phase 7

| Question | Decision | Effect |
| --- | --- | --- |
| The listening and feel checks of phases 1 to 5 | The synth is tested, on a phone and with a MIDI keyboard too, and its results are satisfying | The checks are closed and the defaults of the plans of phases 2 to 5 confirmed. What was never checked is in [§11](#11-known-limitations) |
| Known issues | Investigate and improve each within a reasonable effort, then record its status and correct its target | [Phase 7](Done/Phase7-Consolidation.md), with its defaults D1 to D13 confirmed. The sound stays as it is, but for corrections that may change each golden hash once |
| The factory patches and wavetables | They belong to the sound package | `Factory/` in `com.sonosthesia.sound` |
| Four names that were too alike | Renamed | `ComputerKeyboardInput`, `PianoKeyboardInput`, `SubtractiveTouchSurface`, `NoteSynthState` |
| Target platforms and their order | The Mac first, and Windows for XR, as the project is used today. Android stays a development aid | The Mac (Apple M3 Pro) is the machine the cost budgets are set on |
| The frame-rate policy | None: a scene runs at the display's rate | Streams and the keyboards follow the frame, as in [§4.6](#46-latency) |
| How hard the environments may strike a resonator in step with a mode | The strict bound stays: a strike times min(1, 1.2 s / decay) | [§10.24](#1024-the-resonators-periodic-bound-phase-5-m16) |
| `SampleScene.unity` | Unity's template scene, not Sound's | It stays last and disabled in the Build Settings |
| The sounds phase 7 changed beyond rounding: the shapers of the inserts at twice the rate, `Sync` capped | "All three sound good, keep Fold at twice the rate" | The wavetable instrument's golden hash recorded once. Fold runs at twice the rate though it costs more than the plan's rule allowed |

### 13.12 Taken by the owner on 2026-12-25, for phases 8 and 9

The owner asked for the next two phases to be planned, on four subjects:
semi-modular instruments, more effects and hosts, ABSYNTH-like instruments,
and a fully modular instrument based on Graph Toolkit. The order was left to
the planner, who put the first three in
[phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md) and the graph in
[phase 9](Done/Phase9-ModularGraphInstrument.md). The owner also decided that
`Drift`, `Orbits` and `Storm` are updated if they use obsolete components,
and may sound slightly different: phase 8 moves them from a reverb per
source to a shared one. The owner then confirmed the order and the samples
and grains of the semi-modular instrument, and asked for phase 8 to start.
The other defaults of the two plans' §2.2 are not confirmed. When asking for
phase 9 the same day, the owner added that all the complexity of a graph goes in
assemblies of its own and the static instruments stay untouched (§2.21).
During that phase the owner tried the graph window and passed it ("the graph looks
nice and behaves as expected"), and allowed public APIs in `com.sonosthesia.sound` for
it as long as they say nothing of graphs. At the second checkpoint the owner listened to
the graphs and asked for the phase to be closed. Whether graphs are now the way to make
new instruments was asked and is not answered ([Backlog](Backlog.md#2-decisions-to-take)).

### 13.13 Taken by the owner on 2026-12-25, for every synth: control by channels

Taken with the plan of
[Virtual Instrument Phase 4](../VirtualInstrument/Done/Phase4-SoundAsChannels.md)
(its §2.1), and made rules for all later synth work on 2026-12-26. The
rules as an instruction are in
[Unity/AGENTS.md](../../Unity/AGENTS.md#synth-control-rules).

| Question | Decision | Why |
| --- | --- | --- |
| How a scene plays a synth | Two channels: one that creates, controls and ends voices, one whose streams act together on what all voices share | A touch, a MIDI note and a sequencer then play every synth alike |
| Common ground | Fields that apply to every synth wherever possible; a synth's own names where they really make sense | One mapping can play every instrument |
| A simple synth (added on 2026-12-26) | It may offer only some of the common fields, where the others make no sense, but should at least try each | A field left out costs a scene one more special case, and a field forced onto something else costs it its meaning |
| Names of macros | Seven common words: `brightness`, `grit`, `motion`, `air`, `body`, `space`, `ring`. Evocative names give way wherever one fits | The 64 factory patches named 256 macros with 151 different names, so nothing outside a patch could count on any of them |
| Range of a macro | −1 to 1, the patch's own sound at 0 | 244 of those 256 rested at 0, the bottom of their range, so there was no room to pull one down |
| Several streams on one parameter | They add up, and cancel when they pull in opposite directions | The owner's description of how shared control should feel |
| With no stream | The parameter returns to its rest value, which is the patch's and not the synth's | Two patches of one synth rest at different values |
| Easier and more advanced control | Higher-level channels are mapped onto the detailed ones | The levels stay apart, and each can be used alone |

## 14. Sources

Unity documentation, version 6000.6 unless noted, read 2026-12-11:

- Scriptable audio pipeline:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/scriptable-processors>
- Concepts:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/scriptable-processors/concepts>
- Generators:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/scriptable-processors/generators>
- Root outputs:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/scriptable-processors/root-outputs>
- Example generator:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/scriptable-processors/example-creating-a-generator>
- Effects (6000.7):
  <https://docs.unity.com/en-us/engine/6000.7/manual/audio/scriptable-processors/effects>
- Enhanced audio foundation (6000.7):
  <https://docs.unity.com/en-us/engine/6000.7/manual/audio/foundations>
- Audio project settings (6000.7):
  <https://docs.unity.com/en-us/engine/6000.7/manual/unity-editor/editor-settings-reference/comp-manager-group/class-audio-manager>
- `GeneratorInstance`:
  <https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audio/generatorinstance>
- `ControlContext`:
  <https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audio/controlcontext>
- `EffectInstance` (7000.0):
  <https://docs.unity.com/en-us/engine/7000.0/script-reference/unityengine/audio/effectinstance>
- `OnAudioFilterRead`:
  <https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/monobehaviour/onaudiofilterread>
- `AudioSettings.Reset`:
  <https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audiosettings/reset>
- `AudioConfiguration.dspBufferSize`:
  <https://docs.unity.com/en-us/engine/6000.6/script-reference/unityengine/audioconfiguration/dspbuffersize>
- Native audio plugin SDK:
  <https://docs.unity.com/en-us/engine/6000.6/manual/audio/mixer-native-audio-plugin/native-dspplugin>,
  <https://github.com/Unity-Technologies/NativeAudioPlugins>
- Burst `[DllImport]`:
  <https://docs.unity3d.com/Packages/com.unity.burst@1.8/manual/csharp-burst-intrinsics-dllimport.html>

Unity announcements and discussion:

- What's new in 6.3:
  <https://docs.unity.com/en-us/engine/6000.3/manual/whats-new/unity63>
- Audio status updates: Q3 2025
  <https://discussions.unity.com/t/audio-status-update-q3-2025/1681867>,
  Q2 2026
  <https://discussions.unity.com/t/audio-status-update-q2-2026/1723396>,
  Q3 2026
  <https://discussions.unity.com/t/audio-status-update-q3-2026/1738186>
- Unity 6.7 LTS: <https://unity.com/blog/unity-6.7-lts-is-now-available>
- Examples: <https://github.com/Unity-Technologies/audio-examples>
- DSPGraph status:
  <https://discussions.unity.com/t/any-news-about-dspgraph-audio-framework/927157>
- Burst and C++: <https://unity.com/blog/engine-platform/on-dots-c-c>
- Garbage collection stalls in `OnAudioFilterRead` on Quest 3:
  <https://github.com/RenderHeads/UnityPlugin-AVProVideo/issues/2513>

Engines and MIDI in Unity:

- CsoundUnity: <https://github.com/rorywalsh/CsoundUnity>
- Chunity: <https://github.com/ccrma/chunity>
- LibPdIntegration: <https://github.com/LibPdIntegration/LibPdIntegration>
- hvcc: <https://github.com/Wasted-Audio/hvcc>
- RNBO adapter: <https://github.com/Cycling74/rnbo.unity.audioplugin>
- Minis: <https://github.com/keijiro/Minis>
- RtMidi for Unity: <https://github.com/keijiro/jp.keijiro.rtmidi>
- DryWetMIDI: <https://github.com/melanchall/drywetmidi>
- MetaSounds:
  <https://dev.epicgames.com/documentation/unreal-engine/metasounds-the-next-generation-sound-sources-in-unreal-engine>
- FMOD DSP plugins: <https://fmod.com/docs/2.03/api/dsp-plugin-api-guide.html>

Reference projects are named by repository in [§6](#6-open-source-references);
all are on GitHub under the path given unless a URL is shown.

Products:

- ABSYNTH 6 release:
  <https://www.soundonsound.com/news/native-instruments-launch-absynth-6>,
  <https://www.kvraudio.com/news/native-instruments-releases-absynth-6---returns-with-mpe-surround-and-ai-browsing-65628>
