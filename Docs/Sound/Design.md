# Sound Synthesis - Design

The architecture of the sound synthesis engine in the repository's Unity
project, `Unity/` (Unity 6000.7.0f1): what is built, the research it rests
on, and the reasons for its decisions. It describes the code after
phase 4 (finished 2026-12-16).

For the purpose and direction of the section, see the
[Overview](Overview.md); for the scenes, [Demos](Demos.md); for what is
planned, the [Backlog](Backlog.md). No phase is in progress. Phase 5
(a wavetable instrument and environments) is planned and not started:
its [plan](Phase5-WavetableInstrumentAndEnvironments.md) was written on
2026-12-17, and nothing of it is described below except the owner's
decisions in [§13.8](#138-taken-by-the-owner-on-2026-12-17-for-phase-5). What
phase 4 built is marked "phase 4" with its milestone.
The plans and logs of phases 1 to 4 are in [Done](Done/).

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

One instrument, a subtractive synthesizer of eight voices, with three
ways to play it and a panel to shape it. Code paths are under `Unity/`,
the repository's Unity project ([§4.8](#48-the-unity-project)).

### 2.1 Packages and assemblies

```mermaid
flowchart TB
    subgraph sound[com.sonosthesia.sound]
        DSP[Sonosthesia.Sound.Dsp]
        ENG[Sonosthesia.Sound.Engine]
        UNI[Sonosthesia.Sound.Unity]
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
    RT[RtMidi.Runtime<br/>jp.keijiro.rtmidi]
    AUD[UnityEngine.Audio]

    ENG --> DSP
    UNI --> ENG
    UNI --> AUD
    MID --> UNI
    MID --> RT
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
| `Sonosthesia.Sound.Dsp` | `Packages/com.sonosthesia.sound/Runtime/Dsp` | Unmanaged primitives: `Phasor`, `SineOscillator`, `PolyBlepOscillator`, `StateVariableFilter`, `LadderFilter`, `OnePoleLowPass`, `WhiteNoise`, `AdsrEnvelope`, `Lfo`, `LinearSmoother`; for the effects `DelayLine`, `StereoChorus`, `StereoDelay`, `FdnReverb`; `PeakLimiter` (phase 3, M10); the four-lane forms `PolyBlepOscillator4`, `LadderFilter4`, `StateVariableFilter4` (phase 3, M14); `BandEnergyMeter` (phase 4, M7: eight band-pass SVFs, 62.5 Hz to 8 kHz an octave apart, Q 1.41 scaled to unity gain at the centre, a mean square per band between two `Take` calls; a band centred above 0.45 of the sample rate is not computed); `ModalBank` and `ScrapeExciter` (phase 4, M11: the resonator's modes and a contact's excitation, [§8.7](#87-exotic-processors-to-be-planned)); since M12 the bank's weights can ramp across a control block. References nothing |
| `Sonosthesia.Sound.Engine` | `.../Runtime/Engine` | `SynthEvent`, `EventQueue`, the parameter table (`SubtractiveParam`, `ParamSpec`, `ParamInfo`, the modulation enums `ModSource`, `ModDestination`, `NoteExpression`), `ModulationText` (managed labels and amount text for a UI), `SubtractiveVoice`, `SubtractiveSynth`, `OfflineRenderer`; the Burst entry points of the primitives that are measured alone (`BandEnergyMeterBurst`, and `ResonatorPrimitivesBurst` since phase 4, M11); the scraped resonator (phase 4, M12, [§2.13](#213-the-scraped-resonator): `ScrapedResonator`, `ScrapedResonatorBurst`, `ResonatorParam`, `ContactParam`, `ResonatorParameters`, `ResonatorEvents`, `ContactState`) |
| `Sonosthesia.Sound.Unity` | `.../Runtime/Unity` | The host. Since phase 4 (M13) an instrument's generator derives from `SynthGeneratorBase` (the audio source, the direct path's link and clock, the schedule and stream frames, captures, the report and the monitor's reads) and keeps its control and real-time structs on the shared halves of `SynthHostCore.cs` (`SynthControlCore`, `SynthRealtimeCore`: allocation, arrival and stamps, the ring drain, the safety stage, the monitor's common part); the two generators are `SubtractiveSynthGenerator` and `ResonatorGenerator` (with `ResonatorState`, [§2.13](#213-the-scraped-resonator)); `SynthReport`, `SynthMonitor`, `SynthState` (phase 4, M5), `SynthCapture`; `SynthPatch`; `SynthPresetLibrary` and the `SynthPresets` component; `KeyboardSynthInput`, `SequenceSynthInput`; the direct path: `SynthDirectLink` (clock, rings, voice-id counter), `SynthThreadInput`, `SynthArrival` (phase 3, M7); for measuring, `FrameRecorder` and `SynthMeasurement` (phase 3) |
| `Sonosthesia.Sound.Midi` | `Packages/com.sonosthesia.sound.midi/Runtime` | `MidiParser`, `MidiSynthMapper`, `MidiSynthInput`; `IMidiPortSource` and `RtMidiPortSource`, the port list and the ports (a fake stands in for RtMidi in tests). In its own package so that the core depends on nothing outside Unity |
| `Sonosthesia.Sound.UI` | `Packages/com.sonosthesia.sound.ui/Runtime/Controls` | UI Toolkit controls, each an element and a model: `Knob`, `PianoKeyboard`, `Wheel`, `EnvelopeGraph`, `Meter`, `TouchPad` (phase 4, M9, [§2.7](#27-the-panel)); `Scope`, `VoiceLamps`; the theme. References nothing |
| `Sonosthesia.Sound.UI.Synth` | `.../Runtime/Synth` | `ParamControlBinder` (phase 4, M13: binds knobs, choices, toggles, drop-downs and sliders to parameters by index, for both panels), `SubtractiveSynthBinding`, `SubtractiveSynthPanel`, the resonator's `ResonatorBinding`, `ResonatorPanel` and `ResonatorPanel.uxml` (M13), `SynthKeyboardInput`, `SynthPresetBar`, the panel's UXML and USS; the phone layout: `SynthCompactLayout`, `SynthLayoutChooser`, the compact UXML and USS; `SynthBand.uxml` and `.uss`, the band of the phase 4 demo scenes (M8: the scene's name from the panel's `title`, the preset walker, the voice lamps, the meter; pointers pass through below it); the touch surface (M10): `SynthTouchSurface`, `SynthTouchMapping`, `SynthTouchSurface.uxml`, its compact form and `.uss` ([§2.8](#28-inputs)); on the resonator (M14): `ResonatorTouchSurface`, `ResonatorTouchMapping` and `TouchInstrumentSwitch`, the documents gaining the switch, the resonator's band group and its parameter overlay; the scene menu (M16): `SceneMenu`, `SceneMenuEntry` and `SceneMenu.uss`, the Scenes button and the list of scenes ([§2.12](#212-the-android-build)) |
| `Sonosthesia.Sound.UI.Editor` | `.../Editor` | `SubtractiveSynthGeneratorEditor`: the same panel as an Inspector |
| `Sonosthesia.Sound.Probe` | `Assets/Probe` | Phase 1 measurement code: `ProbeGenerator` and the comparison kernels. Not part of the engine |
| `Sonosthesia.Sound.Demos` | `Assets/Scenes/Sound/Demos` | The scripts only the demo scenes use (phase 4, D14): `VoiceSwarmTrajectory` (M4), `SwarmMapping` and `VoiceSwarm` (M8), `ScrapeTable`, `ScrapeMarble` and `ScrapeTableMapping` (M15), with the scrape table's band (`ScrapeTableBand.uxml`, `.uss`). References the core, Unity.Mathematics and, since M15, `Sonosthesia.Sound.UI.Synth` (the scrape table binds its band's `stage` and buttons, a `ResonatorPanel`'s document); the swarm's band is a `SubtractiveSynthPanel` the builder adds. Not part of any package; its tests are `Sonosthesia.Sound.Demos.Tests` (`Demos/Tests`), whose `SceneTests` play the phase 4 scenes, since the package's `SceneTests` cannot reference an assembly of `Assets/` |

Tests are Editor-only assemblies: `Sonosthesia.Sound.Tests` (primitives
and engine), `.PlayTests` (live audio; they enter Play Mode themselves),
`.Midi.Tests`, `.UI.Tests`, `.Probe.Tests`. On 2026-12-14 (phase 3,
M6): core 297, MIDI 19, Probe 15, PlayTests 36, UI 68: 435. At M7
(2026-12-16) PlayTests has 42 (the three live-equals-offline tests run
on both paths, plus `DirectPathTests`), and two explicit long runs
(`M7Long`), all passed in a windowed Editor on an unlocked machine. At M8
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
run of the live tests since phase 3's M7. `.PlayTests` includes `SceneTests`, which opens each
demo scene in Play Mode (and `SynthPlay` a second time with its layout
forced to Compact), so it references the UI assemblies and
`Sonosthesia.Sound.Probe`; no runtime assembly does.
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
    class SynthState {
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
        256 slots, sorted by time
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
    }

    SynthGeneratorBase <|-- SubtractiveSynthGenerator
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
    SynthState --> SubtractiveSynthGenerator : reads once a frame
    SubtractiveSynth *-- VoiceEventSink : 512 VoiceEvent
    SubtractiveSynthGenerator *-- SynthStreams
    SubtractiveSynth *-- "9 (SlotCount)" SubtractiveVoice
    SubtractiveSynth *-- EventQueue
    SubtractiveSynth *-- "72" LinearSmoother
    SubtractiveSynth *-- Lfo
    SubtractiveSynth *-- Effects
    OfflineRenderer ..> SubtractiveSynth : drives the same code
```

- `SubtractiveSynthGenerator` is the only type a scene or a script
  talks to for the synth (`ResonatorGenerator` for the resonator). It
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
  (an Input System device; the code it runs did not change) and is owed
  a windowed run ([Backlog](Backlog.md) §7). `SynthMonitor` has a part every instrument writes
  (scope, peaks, events, bands, the block's end) and one section per
  instrument (the synth's slots; the resonator's contacts and modes).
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
  frames join end to end, and a frame costs one clock read and one query
  for the sample rate however many streams it sends. It never goes back
  within an instance and starts again with a new one. A send made later
  in the frame than the first use shares the earlier time, so it has
  less margin: send streams from one place, early in the frame
  (`Update`).
- **No garbage.** A stream call allocates nothing once its note is
  known; `StreamParameter` writes the patch through the parameter's
  cached name (`SynthPatch.SetEntry`), since `SubtractiveParameters.Info`
  allocates.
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
  its last send. A note is forgotten when its release has had time to
  end (the patch's release plus 0.1 s after its note-off), at once on
  `AllNotesOff`, or after 5 s idle if it is not held. After an audio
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
  back.
- **Two rings.** Each is a single-producer, single-consumer ring of 1024
  events in native memory: one for the main thread, one for one other
  thread (`CreateThreadInput`, for MIDI at M8). `Process` drains both
  into the engine's queue at the start of every block, so an event waits
  for the next block, not for the next mix cycle. Only `Interlocked`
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
- **`SynthState`** (phase 4, M5), in `Sonosthesia.Sound.Unity`: a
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
  move. `SynthState.bands` (serialized) asks for them; `Bands` gives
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
  `SynthState` reads them each frame and raises `VoiceStarted`,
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

Not built: mono and legato modes; packing the parts of several notes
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
    class SynthKeyboardInput
    class Knob
    class EnvelopeGraph
    class PianoKeyboard
    class Scope
    class Meter
    class VoiceLamps

    SubtractiveSynthPanel --> SubtractiveSynthBinding : creates on UI reload
    SubtractiveSynthPanel --> SynthKeyboardInput : creates if showKeyboard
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
    SynthKeyboardInput --> PianoKeyboard : notePressed, noteMoved, noteReleased
    SynthKeyboardInput --> SubtractiveSynthGenerator : NoteOn, NoteOff, SetNoteExpression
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
  clamped to ±1. `SynthKeyboardInput.Flush`, which the panel calls once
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
(M15) play the resonator. It has no Inspector yet ([Backlog](Backlog.md)).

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
| `SynthKeyboardInput` | The on-screen `PianoKeyboard` and the two `Wheel`s | Velocity from the height of the press; a drag is the note's X and Y expression. The pitch wheel bends ±2 semitones, the modulation wheel sets `ModWheel` |
| `KeyboardSynthInput` | The computer keyboard (Input System), 26 keys | Z row from note 48, Q row an octave up |
| `MidiSynthInput` | Every RtMidi input port, read on RtMidi's own thread (phase 3, M8) | CC 1 to `ModWheel`, CC 7 to master gain (capped at -12 dB), CC 74 to cutoff, CC 123 all notes off. Each message is parsed, mapped and written to the generator's thread ring on the port's thread, stamped at its arrival, so MIDI keeps its time while the main thread stalls. The generator's events (keys light, knobs move) and the patch write-back are handed to the main thread through a preallocated queue and raised in `Update`. The port list is read again every 2 s: a port plugged in later is opened, a vanished one closed and its held notes released |
| `SequenceSynthInput` | A built-in looped sequence of 4 seconds | Scheduled 0.1 s ahead in absolute frames |
| `SynthTouchSurface` (phase 4, M10) | A `TouchPad` ([§2.7](#27-the-panel)) | Every touch is a voice, shaped by per-voice offsets ([§2.6](#26-voices)); below |
| `ResonatorTouchSurface` (phase 4, M14) | A `TouchPad` | Plays the resonator ([§2.13](#213-the-scraped-resonator)): a touch is a contact, a tap a strike; below |
| `ScrapeTable` (phase 4, M15; `Sonosthesia.Sound.Demos`, a script of its scene) | Pointers on a bar in a 3D scene (rays from the camera onto its collider) and the collisions of physics marbles with the bar | Plays the resonator: a pointer or a rolling marble is a contact, a landing a strike timed from its physics step; below |

**The pad as an input** (phase 4, M10). `SynthTouchSurface`, in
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
- **Checked** by `SynthTouchSurfaceTests` (`PlayTests`): the mapping;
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
  button or by a drop beyond twelve, a coroutine. The generator sends a
  frame's events to the audio thread at a point of the frame after
  `Update`, and an event sent after that point goes with the next
  frame's. Measured at M15: a pointer lifted by a test coroutine after
  `Update` sent its contact's end at that frame's stream frame, which
  arrived with the next frame's events, 19 616 frames (409 ms) late
  after a stall of the locked machine, and live no longer equalled
  offline; three of nine runs. So the table queues every end and sends
  the queue from its own `Update`, at its stream frame (and at once in
  `OnDisable`, which no `Update` follows). The same holds for any
  caller of the generator: send from `Update` (or earlier in the
  frame), not from a coroutine resumed after it or from `LateUpdate`.
- **What it draws** from `ResonatorState`: the standing wave on a line
  above the bar (as the touch surface does, 97 points), eight bars from
  the band energies, a flash on the marble whose strike's `Struck` event
  came back (matched by the frame it was sent for), and a mark at each
  pointer's hit point sized by its contact's excitation.
- **Checked** by `ScrapeTableOfflineTests` (the mappings, and the offsets
  of steps against the frame's start) and three `SceneTests` of
  `Sonosthesia.Sound.Demos.Tests` ([Demos](Demos.md) §12): a contact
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
and `Format`.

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
as `TextAsset`s (the six in `Assets/Patches`) and keeps user patches in
`Application.persistentDataPath/Patches`. Since phase 4 (M13) it works
with either instrument's generator (any `SynthGeneratorBase`): its
library takes the generator's instrument, leaves out factory patches
for another instrument and refuses to load a user file for another; the
resonator's user patches are in `persistentDataPath/ResonatorPatches`.
The resonator's three factory patches are in `Assets/Patches` too, one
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
Typing a name also plays notes through `KeyboardSynthInput`, which
reads the keyboard whatever has focus (known, not fixed).

### 2.10 Stereo and effects

```text
voices (each panned) -> L/R sum -> chorus -> delay -> reverb -> master gain -> limiter -> host: guard, clamp -> output
```

**Stereo.** Every voice adds into a left and a right mix through
`SubtractiveVoice.PanGains`, a balance law: at pan 0 both gains are 1,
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

What was measured is in [§10.5](#105-effects-phase-2-stage-c). Whether
the effects sound right is an owner check.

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
| `Macro1` to `Macro4` | Global parameters, 0..1 |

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
  `Pitch` scaled by `ModWheel`. No factory patch has one (whether they
  should is the owner's check 3f in the [Backlog](Backlog.md)).
- **Touch Lead**, the sixth factory patch, routes `NoteX` to `Pitch`
  (0.5, so an octave's width of travel bends 12 semitones), `NoteY` to
  `Cutoff` (0.25, two octaves) and `ModWheel` to `Cutoff` (0.2).

`ModulationText` gives the labels of sources and destinations and
formats an amount in its destination's unit; it is managed code in the
Engine assembly, kept out of the Burst-compiled `SubtractiveParameters`.
What was measured is in [§10.6](#106-modulation-phase-2-stage-d).

### 2.12 The Android build

The four play scenes build as one Android development APK (ARM64,
IL2CPP, minimum API 26) from **Sonosthesia > Sound > Build the Demo
Scenes for Android (development)**, written by
`Assets/Editor/SynthPlayAndroidBuild.cs` to
`Unity/Builds/Android/SynthPlay.apk` (the file kept its name). Since
phase 4 (M16) the APK holds `SynthPlay` (the first scene, where it
starts), `TouchSurface`, `VoiceSwarm` and `ScrapeTable`, the list
`SoundSceneBuilders.PlayScenePaths()` gives: 51.4 MB, about ten and a
half minutes with both switches, on 2026-12-16. Before, it held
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
round the four scenes). Escape, which is the Back key on Android,
closes the list; in `VoiceSwarm` and `ScrapeTable` (`backOpens`) it
also opens it, because their bands have desktop sizes and their
Scenes button is small on a phone. A phone layout for those two bands is
in the [Backlog](Backlog.md). On the phone, the touch surface's band
hides its title when the Scenes button is present, to keep the room for
the instrument switch and the name.

**Build Settings** are written by **Sonosthesia > Sound > Scenes >
Set Build Settings** (`SoundSceneBuilders.SetBuildSettings`): the four
play scenes, enabled, then `SampleScene`, disabled. Loading a scene by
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
MIDI if it fails. With no hardware keyboard, `KeyboardSynthInput` does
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

**A Windows player** of the same four scenes is built by **Sonosthesia >
Sound > Build the Demo Scenes for Windows (development)**
(`Assets/Editor/SynthPlayWindowsBuild.cs`,
`Unity/Builds/Windows/SynthPlay.exe`, 179.5 MB on 2026-12-16, under two
minutes in `Unity/`). It starts in `SynthPlay`. Run with
`-soundMeasure 300` it measures in `SynthPlay` for five minutes and
quits. The build, like the Android one, leaves Unity's reserialised
settings to discard.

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
The report's `voicesActive` counts active contacts. Unlike the synth's
held notes, contacts are not sent again to a new instance after an
audio reset: a contact touching then is gone. The monitor's resonator
section holds the contact slots and each mode's peak over the block and
frequency, written at the end of every block under a version counter;
`ResonatorState` (order −100) reads them once a frame with the band
energies, and raises `ContactStarted`, `ContactReleased`,
`ContactTaken` (a fifth contact took its place), `ContactEnded` and
`Struck` with their engine frames, as `SynthState` does for notes.

### 2.14 Not built

So that nobody looks for them: audio-rate modulation (sources computed
per sample; phase 3 ramps the destinations between control blocks, it
does not evaluate sources faster), an `IAudioEffect` host, a root output
host, wavetables, and any bridge to Control Signals. They are in the
[Backlog](Backlog.md).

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
  by the block size each block (phase 1, M2).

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
recording (an owner check, still open). The part up to the audio thread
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
are owed: the machine was locked when it was chosen (phase 3 log, M9;
[Backlog](Backlog.md) item 22). At the close of phase 3 (M17) a player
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
one could be built; a graph-defined instrument ([Backlog](Backlog.md)) would be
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
| `Sonosthesia.Sound.Midi` | Unity host, RtMidi | Device input mapped to engine events. In its own package, `com.sonosthesia.sound.midi`. |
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
  graph-defined instrument ([Backlog](Backlog.md)) declares them in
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
and freed in `Dispose`. **Not built:** wavetables, importers, run-time
swapping.

### 7.7 Hosts

- **Generator host (first).** A `MonoBehaviour` implementing
  `IAudioGenerator`, assigned to `AudioSource.generator`. One component is
  one instrument instance at one position in space. The generator reports
  `isRealtime` true and `isFinite` false.
- **Offline host.** Renders an instrument and an event list to a float
  array. Used by EditMode tests and to bounce reference files. It has two
  forms: the engine called directly (no Unity audio types), and the same
  generator under a manual control context to test the adapter.
- **Root output host (later).** For a global effect bus or multi-core
  voice rendering. It bypasses the mixer and spatialisation, so it suits a
  master effect or non-diegetic music, not positioned sources.
- **Effect host (later).** Wraps any Dsp-layer effect as an
  `IAudioEffect` component beside an `AudioSource`. Available because
  the project is on 6.7.

**Built:** the generator host and both forms of the offline host.
**Not built:** the root output host and the effect host. Phase 2 puts
its effects inside the synth, not in an effect host.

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
also takes to release notes and close ports (never the audio thread).
A port is closed before RtMidi's callback bridge is freed. Reading the
port list costs 0.025 ms (median, no device attached), so the rescan
every 2 s stays on the main thread. MIDI on a standalone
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
(phase 3, M13), triangle with the two-sample PolyBLAMP; white noise; the one-pole
low-pass; the trapezoidal state variable filter; a four-pole nonlinear
ladder (a P2 entry, brought forward); the ADSR; an LFO; a linear
smoother. Phase 2 added a fractional delay line, a stereo chorus, a
feedback delay and the reverb (a feedback delay network), and a second
LFO per note ([§2.10](#210-stereo-and-effects)). Everything else in the
tables below is not built.

### 8.1 Generators

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Sine, phase accumulator | P1 | Polynomial or table lookup |
| Saw, pulse, triangle (virtual analogue) | P1 | PolyBLEP and PolyBLAMP (Välimäki and Huovilainen 2007); for saw and pulse the four-sample integrated B-spline PolyBLEP (Välimäki, Pekonen and Nam, JASA 2012). Built. 2x oversampling with a polyphase half-band IIR (de Soras, HIIR) was the next option and was not needed |
| Hard sync, pulse-width modulation | P2 | minBLEP (Brandt, "Hard sync without aliasing") |
| White noise | P1 | Xorshift or PCG per voice |
| Pink, brown, velvet, sample-and-hold, crackle | P2 | Filtered white (Kellet); Voss-McCartney; sparse impulses |
| Wavetable with morph position | P2 | Mip-mapped frames, cubic interpolation across frames and samples |
| Wavetable warps (bend, sync, formant, mirror, phase distortion) | P2 | Phase remapping before lookup |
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
| Biquad set: shelves, peaking, notch | P2 | RBJ audio EQ cookbook |
| Transistor ladder, 12 and 24 dB | P2 | Huovilainen nonlinear model; zero-delay form (Zavalishin) |
| Diode ladder, Sallen-Key (MS-20 style), OTA | P3 | Zavalishin; Pirkle application notes |
| Comb, feed-forward and feedback, tuned | P2 | Fractional delay with damping |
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
| Multi-stage breakpoint envelope | P2 | Loop and sustain points, per-point curve; ABSYNTH-style envelopes need this |
| Step sequencer and pattern modulator | P2 | As MASSIVE's Stepper and Performer |
| Envelope follower | P2 | Peak and RMS, attack and release |
| Random: sample-and-hold, smooth noise | P2 | |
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
| Soft and hard clip, tanh, asymmetric shapers | P2 | Antiderivative anti-aliasing (Parker, Zavalishin and Le Bivic) |
| Wavefolder | P2 | Folding functions with anti-aliasing |
| Bit and sample-rate reduction | P2 | |
| Chebyshev and table shapers | P3 | |
| Tube and diode stage models | P3 | Wave digital or Newton-solved stages |
| Ring modulation, frequency shifter | P2 | Hilbert pair for the shifter |

### 8.6 Delay, modulation and space

| Primitive | Tier | Method and reference |
| --- | --- | --- |
| Delay: stereo, ping-pong, tempo-synced, filtered feedback | P2 | Stereo with filtered feedback built: `StereoDelay` ([§2.10](#210-stereo-and-effects)) |
| Chorus, flanger, ensemble, vibrato | P2 | Modulated fractional delays. Chorus built: `StereoChorus` |
| Phaser | P2 | All-pass cascade with feedback |
| Tremolo, auto-pan, rotary | P3 | |
| Algorithmic reverb, plate | P2 | Dattorro, "Effect Design, Part 1" |
| Algorithmic reverb, feedback delay network | P2 | Jot; Signalsmith's reverb design write-up. Built: `FdnReverb` |
| Simple reverb | P1 optional | Freeverb (Schroeder-Moorer) |
| Shimmer and pitch-shifting feedback | P3 | |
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
    derived here; the coupled-form paper the plan names (Mathews and
    Smith, 2003) was not read.
  - `ScrapeExciter`: one contact's excitation. White noise, held for
    1/rate seconds with a rate from 60 Hz at speed 0 to 15.4 kHz at
    speed 1 (eight octaves), crossfaded with the raw noise by the
    roughness; the one-pole low-pass with a cutoff from 200 Hz to
    18 kHz (6.5 octaves); a gain of pressure × speed. Speed and pressure
    move linearly across each block from their last values, so the gain
    has no step at a block boundary; the cutoff and roughness are set
    per block. At speed 0 the output is exactly 0. The reading of a
    rough profile at the contact's speed is the idea of van den Doel,
    Kry and Pai, "FoleyAutomatic" (2001); the profile here is not
    theirs, and the paper was not read.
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
independent. The MIDI input does not read MPE.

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
| No clicks | A stolen voice fades over 5 ms (largest step 0.042, against 0.340 before the fade was added); parameters are smoothed. Whether anything is audible is an owner check | By machine |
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

`SynthMeasurement` (in `Sonosthesia.Sound.Unity`) runs the same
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
`SynthState` one frame after it was sent (the estimated engine frame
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

`ResonatorPrimitiveTests` (category `P4M11`), offline, through Burst
(`ResonatorPrimitivesBurst`) except where a gain trace is read; 48 kHz,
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

`ScrapedResonatorTests` (category `P4M12`, 25 tests), offline through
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

## 11. Known limitations

What the code does today, after phase 4. Work that would lift these is
in the [Backlog](Backlog.md).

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
- **The top octave is a little duller.** The four-sample PolyBLEP that
  removed the aliasing (phase 3, M13) also lowers the harmonics near
  15 kHz by 5.7 dB and near 20 kHz by 10.6 dB (twice the two-sample
  version's loss). Whether that is heard is the owner's check 7. The
  triangle still uses the two-sample PolyBLAMP, and its aliasing was not
  measured.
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
  Whether any of it is heard is the owner's check of phase 4, M8.
- **Parameters set at frame 0 glide from their defaults.** An event at
  the first frame is smoothed like any other, so a patch applied when an
  instance starts ramps over its smoothing time (10 ms for most). Tests
  that need a value from the first sample wait for the glide.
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
- **The Android build has not been run.** It builds; sound, touch and
  performance on a device are unknown. On a phone the phone layout
  replaces the desktop panel (phase 3, M5): band 9 mm, keys and touch
  targets at least 9 mm. That was measured in the Editor at three
  simulated phone sizes, not on a phone, so `Screen.dpi` on a real
  device, the Back key and the feel of the targets are unchecked. On a
  tablet the desktop panel is shown, with knobs of about 52 units.
- **The phone shows about two octaves.** Sixteen 9 mm white keys fit
  on a 6.5-inch phone; the octave buttons reach the rest. The pitch
  wheel is not on the phone layout.
- **The scraped resonator is approximate, and nobody has heard it**
  (phase 4, M12 to M15). It has a host, a panel, three patches and two
  scenes, and live equals offline, but no one has listened to it. The bar and the plate are driven with the string's
  mode shapes sin(π k x), which is not where their modes are silent.
  The bound of rule 8 holds for strikes every 10 ms at random positions;
  strikes repeated at a mode's own period would build up further, and
  only the limiter (on in a host) catches that. Signal Z6 sits at its
  floor, −38.9 dB, above the −40 dB the other streams reach
  ([§10.13](#1013-the-scraped-resonator-phase-4-m12)).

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

1. **Target platforms and their order.** Windows desktop first is assumed;
   standalone VR second. On 2026-12-13 the owner installed the Android
   module and made Android the main track for testing multitouch, as no
   touch-screen computer is available. An APK builds (phase 2, M15). On
   2026-12-14 the owner settled Android's place: a development aid for
   multitouch, not a target, with no MIDI
   ([§13.5](#135-taken-by-the-owner-on-2026-12-14-for-phase-3)). Still
   open: desktop against VR, and which phone.
2. **MIDI package.** `jp.keijiro.rtmidi` is in use since phase 1, M11
   ([§7.8](#78-midi-input)); it works with no device attached. Playing
   from a real device is still an owner check, and the owner may prefer
   another package.
3. **Whether and how a Control Signals bridge is added.** Deferred by the
   owner. Since 2026-12-15, `com.sonosthesia.signals` and the sound
   packages are embedded in the same project, `Unity/`, on the same Unity
   version, so a bridge can be a small package of its own that depends on
   both, and nothing else has to move. It still touches the rule that
   sound work leaves the other sections' packages alone, so it needs the
   owner's word first.
4. **The frame-rate policy.** Phase 1 settled the buffer (256) and the
   foundation (Enhanced) by measurement ([§4.8](#48-the-unity-project));
   VSync and the target frame rate are not fixed.
5. **The defaults of the phase 2 plan** that the planner proposed and the
   owner did not object to: the interface before the engine work, presets
   as JSON, a flat dark theme, knobs moved by a vertical drag.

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
and the [phase 4 log](Done/Phase4-FineGrainedControl.md) §9.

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
| The zipper targets are relative to the floor of linear ramps, a render of straight lines between the stream's points (phase 4, M1) | Per-voice streams every 800 frames land within 0.1 dB of that floor, so the engine's block steps cost nothing measurable, and the plan's "20 dB below the baseline's sidebands" lies below the floor of any linear ramp (−64 dB on a level) | Absolute targets that no linear ramp can meet; a curve through the points (a frame more delay; Backlog item 26) |
| Per-voice offsets are ten smoothers per note, advanced only while a flag says one moves, added to the modulation sums in real units (phase 4, M3) | A note nobody addresses runs the code of before (rule 3, golden renders unchanged); offsets and slots add, so a script and the matrix work together | Absolute per-voice values; a separate modulation source per offset |
| The memory of streams is a class of its own, `SynthStreams`, on the main thread: per note the latest offsets and each stream's last send, giving each send the ramp of the time since the last (phase 4, M4) | The offline tests use the generator's own ramp rule without a generator; after a reset the held notes' offsets are sent again at the note-on's frame | Keeping streams in the held-note table; a fixed ramp per send |
| The resonator's mode weights ramp per sample within the block a contact moves (phase 4, M12) | Stepped per block they differed from the ramped ones by −31.6 dB on Z6; one multiply-add per active input per sample, only while moving | The instrument interpolating its inputs; per-block weights |
| The resonator's drives were halved (a contact's 2 to 1, a strike's 0.5 to 0.25) before it was heard (phase 4, M12, rule 8) | The worst peak of the bound's cases was 1.59 (+4.0 dBFS) without the limiter; halved, 0.80; the engine is linear, so every peak halves | Relying on the limiter alone |
| Inputs send their events from `Update`; a scene object that would send later queues them and sends from its next `Update` (phase 4, M15) | The generator sends a frame's events at a point after `Update`; an event sent later goes with the next frame's batch and arrived about 400 ms late after a stall | Sending from coroutines or `LateUpdate`; moving the generator's send later (not tried; Backlog §7) |
| A scene's physics strikes are timed from their physics step: in the next `Update`, at `FrameAfter(fixedTime − previous frame's time)` (phase 4, M15) | In a collision callback `Time.time` equals `Time.fixedTime`, so the step's place in the frame comes from the previous frame's time; two landings 12 ms apart in one frame stay 576 samples apart | Sending at the frame's time (landings in one frame would sound together) |
| The scene menu is a component that adds its button to a named slot of whatever document the scene shows, and the builders write the same list in every scene (phase 4, M16) | Every band and header of the play scenes already had a `bandButtons` slot; one component serves the panel, the phone band and the demo bands, and loading a scene needs only its name in the Build Settings | A menu scene of its own (one more scene to load); a button written into each document |
| The second instrument's host shares an abstract `SynthGeneratorBase` and two core structs, `SynthControlCore` and `SynthRealtimeCore`, which each instrument's control and real-time structs hold (phase 4, M13) | Unity's `IControl<T>` and `IRealtime` are implemented by structs and generic over them, so the structs cannot share a base; holding a core struct keeps the shared code in one place, inlined by Burst, and leaves each instrument's struct as the engine's calls. Extracted first, with every test unchanged | One generic real-time struct over an engine interface (an interface call per block through a pointer Burst cannot see); copying the host for the resonator |
| A patch names its instrument in an optional field; empty for the synth; a generator refuses another instrument's patch with a warning; the resonator's user patches in their own folder (M13) | Every earlier file loads unchanged; one library and one bar serve both; a patch applied to the wrong instrument would set nothing and silently rename the current patch | A file extension or a folder per instrument only (a file moved by hand would load into the wrong one); a format version bump |
| The binding's by-name part extracted as `ParamControlBinder`, keyed by parameter index, reached through delegates (M13) | Both panels bind knobs, choices and sliders the same way; the synth's envelopes and slot text stay in its binding, on the binder's `TextShown`; every UI test passed unchanged | A generic binder over the parameter enum (C# enums do not convert to `int` in generic code without boxing or `Unsafe`); a copy for the resonator |
| The safety stage is tested by a hook that makes the body's state NaN when an instance starts (`PoisonNextInstance`, M13) | A NaN through a parameter is clamped into range by `ParamSpec.Clamp`, so it cannot reach the output that way; the hook exercises the real stage on the real audio thread | Feeding NaN through an event (clamped); testing the stage offline only |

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
[phase 5 plan](Phase5-WavetableInstrumentAndEnvironments.md), §2.1. Its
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
