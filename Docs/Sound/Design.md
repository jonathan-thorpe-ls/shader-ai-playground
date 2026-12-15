# Sound Synthesis - Design

The architecture of the sound synthesis engine in the repository's Unity
project, `Unity/` (Unity 6000.7.0f1): what is built, the research it rests
on, and the reasons for its decisions. It describes the code after
phase 2 (finished 2026-12-13).

For the purpose and direction of the section, see the
[Overview](Overview.md); for the scenes, [Demos](Demos.md); for what is
planned, the [Backlog](Backlog.md). Phase 3 is in progress (planned on
2026-12-14, nothing built yet):
[Phase3-LatencyRobustnessAndPhoneLayout.md](Phase3-LatencyRobustnessAndPhoneLayout.md).
Phase 4 is planned to follow it (2026-12-15, nothing built):
[Phase4-FineGrainedControl.md](Phase4-FineGrainedControl.md).
The plans and logs of phases 1 and 2 are in [Done](Done/).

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
9. **Protect the listener.** Every host clamps its output, replaces
   non-finite samples with silence and resets the engine, and the
   default master gain is -12 dB ([§12](#12-risks)).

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
```

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.Sound.Dsp` | `Packages/com.sonosthesia.sound/Runtime/Dsp` | Unmanaged primitives: `Phasor`, `SineOscillator`, `PolyBlepOscillator`, `StateVariableFilter`, `LadderFilter`, `OnePoleLowPass`, `WhiteNoise`, `AdsrEnvelope`, `Lfo`, `LinearSmoother`; for the effects `DelayLine`, `StereoChorus`, `StereoDelay`, `FdnReverb`. References nothing |
| `Sonosthesia.Sound.Engine` | `.../Runtime/Engine` | `SynthEvent`, `EventQueue`, the parameter table (`SubtractiveParam`, `ParamSpec`, `ParamInfo`, the modulation enums `ModSource`, `ModDestination`, `NoteExpression`), `ModulationText` (managed labels and amount text for a UI), `SubtractiveVoice`, `SubtractiveSynth`, `OfflineRenderer` |
| `Sonosthesia.Sound.Unity` | `.../Runtime/Unity` | The host: `SubtractiveSynthGenerator` with its control and real-time halves; `SynthReport`, `SynthMonitor`, `SynthCapture`; `SynthPatch`; `SynthPresetLibrary` and the `SynthPresets` component; `KeyboardSynthInput`, `SequenceSynthInput`; for measuring, `FrameRecorder` and `SynthMeasurement` (phase 3) |
| `Sonosthesia.Sound.Midi` | `Packages/com.sonosthesia.sound.midi/Runtime` | `MidiParser`, `MidiSynthMapper`, `MidiSynthInput`. In its own package so that the core depends on nothing outside Unity |
| `Sonosthesia.Sound.UI` | `Packages/com.sonosthesia.sound.ui/Runtime/Controls` | UI Toolkit controls, each an element and a model: `Knob`, `PianoKeyboard`, `Wheel`, `EnvelopeGraph`, `Meter`; `Scope`, `VoiceLamps`; the theme. References nothing |
| `Sonosthesia.Sound.UI.Synth` | `.../Runtime/Synth` | `SubtractiveSynthBinding`, `SubtractiveSynthPanel`, `SynthKeyboardInput`, `SynthPresetBar`, the panel's UXML and USS; the phone layout: `SynthCompactLayout`, `SynthLayoutChooser`, the compact UXML and USS |
| `Sonosthesia.Sound.UI.Editor` | `.../Editor` | `SubtractiveSynthGeneratorEditor`: the same panel as an Inspector |
| `Sonosthesia.Sound.Probe` | `Assets/Probe` | Phase 1 measurement code: `ProbeGenerator` and the comparison kernels. Not part of the engine |

Tests are Editor-only assemblies: `Sonosthesia.Sound.Tests` (primitives
and engine), `.PlayTests` (live audio; they enter Play Mode themselves),
`.Midi.Tests`, `.UI.Tests`, `.Probe.Tests`. On 2026-12-14 (phase 3,
M6): core 297, MIDI 19, Probe 15, PlayTests 36, UI 68: 435. At M5 all
of them but the two M6 tests passed in a headless Editor. At M6, in a
windowed, unfocused Editor with the machine locked, 431 passed. Three
live tests that compare with an offline render reported late events
(8, 20, 42), and `MonitorShowsALiveNote` missed a note-off within
0.1 s: what the stalls of
[§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6) do. `.PlayTests` includes `SceneTests`, which opens each
demo scene in Play Mode (and `SynthPlay` a second time with its layout
forced to Compact), so it references the UI assemblies and
`Sonosthesia.Sound.Probe`; no runtime assembly does.
`Sonosthesia.Sound.UI.Synth` references `Unity.InputSystem`, for
Android's Back key (phase 3, M5).

The demo scenes are made by `Assets/Editor/SoundSceneBuilders.cs`
(Assembly-CSharp-Editor), one menu item per scene under **Sonosthesia >
Sound > Scenes** (phase 3, M2; [Demos](Demos.md) §2).

`Native/kernels.cpp` and `Native/build.bat` build the C++ kernels that
phase 1 compared with Burst ([§10.1](#101-burst-against-c)). The engine
does not use them.

### 2.2 Main types

```mermaid
classDiagram
    class SubtractiveSynthGenerator {
        <<MonoBehaviour, IAudioGenerator>>
        SynthPatch initialPatch
        int latencyFrames
        +NoteOn(pitch, velocity) int
        +NoteOff(voiceId)
        +SetNoteExpression(voiceId, X or Y, value)
        +SetParameter(param, value)
        +ApplyPatch(patch)
        +LatestReport SynthReport
        +ReadScope(), ReadPeaks(), ReadVoices()
        event NoteStarted, NoteEnded, ParameterChanged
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
    class SynthMonitor {
        <<native, read without a lock>>
        scope ring 4096
        block peaks 64
        8 VoiceState
    }
    class OfflineRenderer {
        +Render(events, frames) float[]
    }

    SubtractiveSynthGenerator ..> SubtractiveSynthControl : creates
    SubtractiveSynthGenerator ..> SubtractiveSynthRealtime : creates
    SubtractiveSynthControl --> SubtractiveSynth : owns (allocates, frees)
    SubtractiveSynthControl --> SynthMonitor : owns
    SubtractiveSynthRealtime --> SubtractiveSynth : renders through a pointer
    SubtractiveSynthRealtime --> SynthMonitor : writes
    SubtractiveSynthGenerator --> SynthMonitor : reads
    SubtractiveSynth *-- "8" SubtractiveVoice
    SubtractiveSynth *-- EventQueue
    SubtractiveSynth *-- "72" LinearSmoother
    SubtractiveSynth *-- Lfo
    SubtractiveSynth *-- Effects
    OfflineRenderer ..> SubtractiveSynth : drives the same code
```

- `SubtractiveSynthGenerator` is the only type a scene or a script
  talks to. It requires an `AudioSource`, assigns itself as the source's
  generator and starts it.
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

    In->>Gen: NoteOn(pitch, velocity)
    Note over Gen: time = estimated engine frame + latencyFrames (1056)<br/>voice id = next counter value
    Gen-->>In: voice id, at once
    Gen->>Ctl: ControlContext.SendMessage(SynthEvent)
    Ctl->>Rt: pipe.SendData (arrives at the next mix cycle)
    Rt->>Syn: Update: Enqueue(event), counted late if its time has passed
    loop each block
        Rt->>Syn: Process: Render(left, right, n)
        Note over Syn: pop due events, run control every 32 frames,<br/>render up to the next event or control boundary,<br/>then the effects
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

### 2.4 From the audio thread back

- **Report.** Each block ends with a `SynthReport` through the pipe. The
  control half keeps the latest; the main thread reads it by sending a
  `SynthQuery` message that is filled in place (`TryQuery`).
- **Monitor.** The audio thread writes `SynthMonitor` every block: a
  ring of the last 4096 samples, the peak of each of the last 64 blocks,
  a count of clamped samples and the state of the 8 voices. The main
  thread reads it without a lock (`ReadScope`, `ReadPeaks`,
  `ReadVoices`); a torn read is accepted, because it is drawn once and
  replaced a frame later.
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

A voice updates its glide, both envelopes, LFO 2, its two expressions,
the modulation slots ([§2.11](#211-modulation-and-note-expressions)),
pitch (bend and LFO), oscillator shapes, levels, pan and its filter
coefficients every 32 frames counted from its own start. Per sample it computes oscillator 1 plus
oscillator 2 plus noise, through the state variable filter or the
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
    Free --> Playing : NoteOn (a slot is free)
    Playing --> Released : NoteOff
    Released --> Free : amplitude envelope ends
    Playing --> Fading : stolen
    Released --> Fading : stolen
    Fading --> Playing : 5 ms fade done, the pending note starts
```

`NoteOn` takes a free slot when there is one. Otherwise it steals the
oldest released voice, or failing that the oldest voice: the stolen
voice fades over 5 ms and the new note starts in that slot after the
fade. If every voice is already fading, the new note replaces the oldest
pending one. `NoteOff` releases by voice identifier, or cancels a note
that is still pending.

**Unison.** A note slot holds up to four unison voices (`UnisonPart`):
each has its own two oscillators, noise and filter, and its own pan
gains; the note owns the envelopes, glide, expressions, LFO 2 and the
modulation offsets. Polyphony stays at eight notes, and stealing works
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

Not built: mono and legato modes, voices in SIMD groups.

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
    SubtractiveSynthBinding --> Knob : by element name = parameter id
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
  destination, amount, value; then the four macros and LFO 2's rate). A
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
  Modulation (the eight slots one below the other, macros, LFO 2's
  rate, the mod wheel), Patches, Status (audio configuration and late
  events; M6 adds its measurement). Each page scrolls vertically.
  Opening it releases nothing: held notes keep sounding, and no new
  note can start under it. The close button and Android's Back key
  (read as Escape through the Input System) close it.
- **A USS pitfall.** The compact root carries both `sound-ui` and
  `synth-compact`, so an override of the shared styles must use the
  compound selector `.sound-ui.synth-compact X`. The descendant form
  `.sound-ui .synth-compact X` matches nothing, and the M5 layout check
  found the choice buttons at 5 mm because of it.

### 2.8 Inputs

All inputs run on the main thread and call the generator's public
methods.

| Input | Reads | Notes |
| --- | --- | --- |
| `SynthKeyboardInput` | The on-screen `PianoKeyboard` and the two `Wheel`s | Velocity from the height of the press; a drag is the note's X and Y expression. The pitch wheel bends ±2 semitones, the modulation wheel sets `ModWheel` |
| `KeyboardSynthInput` | The computer keyboard (Input System), 26 keys | Z row from note 48, Q row an octave up |
| `MidiSynthInput` | Every RtMidi input port, polled once per frame | CC 1 to `ModWheel`, CC 7 to master gain (capped at -12 dB), CC 74 to cutoff, CC 123 all notes off. Ports are opened at enable only |
| `SequenceSynthInput` | A built-in looped sequence of 4 seconds | Scheduled 0.1 s ahead in absolute frames |

### 2.9 Parameters and patches

`SubtractiveParam` lists the 72 parameters: the 27 of phase 1, then 12
for the effects, then 30 for modulation (`ModWheel`, `Macro1` to
`Macro4`, `Lfo2RateHz` and the 24 slot parameters), then 3 for unison,
each group appended
so that earlier indices are unchanged. For each, `ParamSpec` gives
the range, the default and the smoothing time (10 ms for most, 5 ms for
bend, 20 ms for master gain, 50 ms for delay time and reverb decay,
none for shapes, filter type, envelope times, glide, the effect
toggles and a slot's source and destination), and `ParamInfo` gives
what a UI needs: group, unit, taper, `ToNormalised`, `FromNormalised`
and `Format`.

A `SynthPatch` is a name, a format version and a list of (parameter id,
value). The id is the name of the enum value, so the order of the enum
can change without breaking a stored patch. The generator holds one
(`initialPatch`), applies it when an instance is created, and writes
every change back to it, in Play Mode too, so the Inspector shows live
values.

**Presets.** A patch file is the JSON of a `SynthPatch`, one file per
patch, named after the patch. `SynthPresetLibrary` lists factory
patches (text the caller supplies, in its order) and then the user
folder's files by name; previous and next walk that list and wrap. A
`SynthPresets` component beside the generator takes the factory patches
as `TextAsset`s (the six in `Assets/Patches`) and keeps user patches in
`Application.persistentDataPath/Patches`. Decisions:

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
voices (each panned) -> L/R sum -> chorus -> delay -> reverb -> master gain -> host: guard, clamp -> output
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
    S[8 slots:<br/>source x amount]
    O[offset per destination]
    D[pitch, osc 2 pitch, pulse width,<br/>3 levels, cutoff, resonance,<br/>level, pan; clamped]
    note --> S
    global --> S
    S -- sum --> O --> D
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

**Slots.** Eight, each three parameters, `ModNSource`, `ModNDestination`
and `ModNAmount` (−1..1). Being parameters, they travel by the existing
events, are stored in patches by name, and bind to the panel like any
other. Every 32 frames each note reads its sources, adds amount × source
for each slot whose source and destination are both set, and applies the
sums to the base values:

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

- **No active slot, no change.** A note with no slot whose source and
  destination are both set skips the offsets altogether, so the
  arithmetic is phase 1's and the golden renders still hold. Slots at
  `None` and expressions on such a synth leave the output bit-identical.
- **Control rate only.** Every route is evaluated per 32-frame block;
  none is at audio rate (§7.3's audio-rate destinations are not built).
- **The mod wheel is now only a source.** In phase 1 CC 1 set the LFO's
  pitch depth. It now sets `ModWheel`, which does nothing until a slot
  routes it; vibrato from the wheel needs a slot from `Lfo1` with the
  wheel as its amount, which the table cannot express (no second source
  per slot; planned in [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md)).
- **Touch Lead**, the sixth factory patch, routes `NoteX` to `Pitch`
  (0.5, so an octave's width of travel bends 12 semitones), `NoteY` to
  `Cutoff` (0.25, two octaves) and `ModWheel` to `Cutoff` (0.2).

`ModulationText` gives the labels of sources and destinations and
formats an amount in its destination's unit; it is managed code in the
Engine assembly, kept out of the Burst-compiled `SubtractiveParameters`.
What was measured is in [§10.6](#106-modulation-phase-2-stage-d).

### 2.12 The Android build

`SynthPlay` builds as an Android development APK (ARM64, IL2CPP,
minimum API 26) from **Sonosthesia > Sound > Build SynthPlay for
Android (development)**, written by `Assets/Editor/SynthPlayAndroidBuild.cs`
to `Unity/Builds/Android/SynthPlay.apk` (47 MB on 2026-12-14, about ten
minutes, both measured before the merge of [§4.8](#48-the-unity-project)). The menu item switches the active target to Android and back.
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

**A Windows player** of `SynthPlay` is built by **Sonosthesia > Sound >
Build SynthPlay for Windows (development)** (`Assets/Editor/SynthPlayWindowsBuild.cs`,
`Unity/Builds/Windows/SynthPlay.exe`, about two minutes before the merge). Run
with `-soundMeasure 300` it measures for five minutes and quits. The
build, like the Android one, leaves Unity's reserialised settings to
discard.

### 2.13 Not built

So that nobody looks for them: audio-rate modulation, a second
source per slot that scales the first, a limiter (the safety stage is a
clamp), an `IAudioEffect` host, a root output host, wavetables, and any
bridge to Control Signals. The second source, smoother modulation of
pitch and pulse width, and a limiter are planned in
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md); the rest are in
the [Backlog](Backlog.md).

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
   it means bypassing the pipe for input ([§7.4](#74-events-and-timing)),
   which is not built.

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
| Compiled, vectorisable DSP code | Met | `Process` runs under Burst. Against the best C++ build, Burst was at 1.01 on oscillator and SVF voices, 1.23 on the `tanh` ladder and 2.13 on an eight-line FDN (MSVC; 1.11 against clang-cl). The owner accepted that result (phase 1, M6 and M7) |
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
| Desktop, Android, iOS | Not stated per platform | Only Web is excluded on the pages read **[doc]**; no Quest build has been tried. A Windows development player of `SynthPlay` runs the pipeline as the Editor does: 48 kHz, 256-frame buffer, no gap, no late event in five minutes (phase 3, M6, [§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6)). An Android APK of the synth builds (phase 2, M15; rebuilt in phase 3, M5); it has not been run, as no device was attached at M6 |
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
   again (phase 1, M4).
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
([§10.1](#101-burst-against-c)).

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
paths against denormals. **Not built:** voices in SIMD lanes (voices are
scalar), oversampling, flush-to-zero set by the host.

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
four macros as sources ([§2.11](#211-modulation-and-note-expressions)).
**Not built:** per-voice parameters other than the expressions, a second
source per route, and audio-rate destinations.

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
- **Direct queue (to be tested).** A MIDI driver callback could write into
  a native single-producer, single-consumer ring buffer that the real-time
  struct reads through a pointer, skipping the main thread. Unity advises
  against cross-thread communication outside the pipe **[doc]**. The
  phase 1 plan did not build it; the synth polls MIDI on the main thread.
  Its numbers (phase 1, M12) put most of the measured delay in the
  frame wait and the pipe, which a direct queue would skip. Whether it is
  safe and how much it saves are questions for the next phase.

The event model follows the CLAP plugin standard's process call: a
time-sorted event list per block, note identifiers, and per-note
expression and modulation **[memory]**. CLAP is a specification to learn
from here, not a dependency.

**Built:** the event type and queue, block splitting, fixed-latency
scheduling (1056 frames), offline equal to live. Kinds in use: note on,
note off, parameter, all off. **Not built:** ramp events, per-voice
parameter events, the direct queue.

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

**Built:** a pool of eight, stealing with a 5 ms fade (oldest released,
then oldest), identifiers, glide, unison of up to four voices per note
with detune, pan spread and phase offsets ([§2.6](#26-voices)). **Not
built:** quietest-voice and same-note policies, mono and legato modes.
[§2.6](#26-voices) has the states.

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
`com.sonosthesia.sound.midi` polls it once per frame. Minis was not
needed. MIDI on a standalone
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

**Built so far** (all P1): the sine and phase accumulator; saw, pulse
and triangle with PolyBLEP and PolyBLAMP; white noise; the one-pole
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
| Saw, pulse, triangle (virtual analogue) | P1 | PolyBLEP and PolyBLAMP (Välimäki and Huovilainen) |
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
| Limiter with look-ahead | P2 | Needed on the master bus to protect ears and headsets |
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

Built so far: the voice handle, sample-frame timing, float targets with
ramps, and two per-note expressions (X and Y) that any slot can route
([§2.11](#211-modulation-and-note-expressions)); the on-screen keyboard
drives them from drags. The MIDI input does not read MPE.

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
more than a factor of 1.5. K3 fails it against MSVC. The owner accepted
the result on 2026-12-12 and kept Burst: the kernel costs 0.12 % of a
core, and against the compiler built on the same back end as Burst the
gap is 1.11. Why MSVC does so much better on K3 was not investigated;
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) (M15) is to look,
with bounded effort.

The C++ kernels are loaded with `LoadLibraryW` and called through Burst
function pointers, because `[DllImport]` locks the DLL until the Editor
quits.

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

### 10.3 The synthesizer

| Target | Result | Met |
| --- | --- | --- |
| Total latency under 20 ms, jitter under 3 ms | A key press reaches the engine 22 to 39 ms later (22 ms fixed, plus up to one frame of polling), before the output path, which is not measured | No |
| Timing correct to the sample | Offline: yes. A live sequence equals its offline render bit for bit; live notes arrived with a margin of at least 32 frames | Yes |
| No clicks | A stolen voice fades over 5 ms (largest step 0.042, against 0.340 before the fade was added); parameters are smoothed. Whether anything is audible is an owner check | By machine |
| Aliasing: no non-harmonic component above -60 dB below 10 kHz, up to note 84 | Met up to note 72 (-61.6 dB); -58.0 dB at note 84; about -53 dB above | Partly |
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
| Speed, eight ladder notes at unison 4, effects off | 10 s rendered in 1086 ms: 9.2 × real time, 10.9 % of one core, offline. Four parts cost about three times one, as the envelopes, modulation and smoothing are per note |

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
  session, like M4's display-off state, but no run was made unlocked
  that evening to confirm it ([Backlog](Backlog.md)).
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

## 11. Known limitations

What the code does today. Work that would lift most of these is planned
in [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md); the rest is in
the [Backlog](Backlog.md).

- **Latency is above the target.** 22 to 39 ms from a key press to the
  engine, before the output path. The cause is the pipe: messages wait
  for a frame and for the next burst of blocks. The fixed delay of 1056
  frames hides the jitter at the cost of that floor.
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
  Windows player in the same state did not stall. Whether the lock is
  the cause was not confirmed by an unlocked run on the same evening
  ([§10.8](#108-measurements-outside-the-headless-editor-phase-3-m6)).
  Until it is, run live measurements with the machine unlocked and in
  use, or in a player.
- **Late events when the main thread stalls.** A stall longer than the
  scheduling margin (22 ms) makes events sent "now" late; a sequence
  scheduled ahead (0.1 s) absorbs shorter stalls. Phase 2's late events
  in the Editor were the margin, not focus ([§4.8](#48-the-unity-project)).
- **A send made late in the frame waits a frame.** Messages appear to
  reach the audio side once per frame. A send from a coroutine or
  `Update` arrived about 5 ms before its block (median). One from the
  test runner's enumerator, later in the frame, arrived about 21 ms
  before it, with 768 frames less margin (phase 3, M6, §10.8).
- **Aliasing in the top octaves.** Two-point PolyBLEP is not enough
  above note 72.
- **A voice is centred unless a slot pans it.** There is no pan
  parameter; only a slot whose destination is `Pan`, the chorus and the
  reverb make the channels differ.
- **Parameters set at frame 0 glide from their defaults.** An event at
  the first frame is smoothed like any other, so a patch applied when an
  instance starts ramps over its smoothing time (10 ms for most). Tests
  that need a value from the first sample wait for the glide.
- **The safety stage is a clamp, not a limiter.**
- **The ladder gets quieter as resonance rises.** There is no gain
  compensation; whether to add it is a listening decision.
- **The ladder costs five times the state variable filter**, and voices
  are not vectorised.
- **A steal at full polyphony delays the new note by 5 ms.**
- **MIDI ports are opened when the component is enabled.** A device
  plugged in later is not seen.
- **Notes held across an audio configuration reset are lost.** The
  instance is disposed and a new one starts silent.
- **The mod wheel does nothing until a slot routes it.** CC 1 and the
  on-screen wheel set `ModWheel`; only Touch Lead among the factory
  patches uses it. Wheel-controlled vibrato needs a route scaled by a
  second source, which the slots do not have.
- **A note's unison count is fixed when it starts.** Moving
  `UnisonVoices` changes the next notes, not the sounding ones. Detune
  and spread apply live.
- **Unison multiplies the oscillator and filter cost.** Eight ladder
  notes at four voices run at 9.2 × real time offline; the 32 parts are
  not vectorised.
- **Modulation is at the control rate.** Every route updates every 32
  frames (0.67 ms); fast LFO 2 rates on pitch step at that rate.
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

## 12. Risks

| Risk | Effect | Mitigation |
| --- | --- | --- |
| The scriptable pipeline changes between Unity versions | Rework of the host on upgrade | Host is a thin adapter; engine has no Unity audio types |
| Burst throughput falls short of C++ | Lower polyphony, most of all on standalone VR | Measured in phase 1 ([§10.1](#101-burst-against-c)): level on two kernels, behind on one, accepted. Kernels can move behind a native call |
| Audio drop-outs under frame load at small buffers | Unusable as an instrument | Measured in phase 1 at 256, 128 and 64: no missed blocks. Phase 3 (M4): thirty minutes headless and windowed with no frame over 34 ms and no late event while the display is on; the long stalls come with the display-off state of an unattended machine, where a drop-out is possible and not measured ([§11](#11-known-limitations)) |
| 6000.7.0f1 is the first 6.7 release and the Enhanced audio foundation is new | Defects in the output layer or the effect API | Classic foundation is one setting away; the POCs need only generators |
| GPL code leaks from an extension into the core | Core can no longer be distributed permissively | One-way assembly references checked by a test; origin recorded per file ([§6.1](#61-licence-position)) |
| Main-thread jitter on live input | Loose timing | Fixed-latency scheduling, built; it costs 22 ms. A direct queue is planned in [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) |
| Core code written too close to a GPL reference | Core forced to GPL | Core primitives are written from papers and permissive sources; record the source of every algorithm |
| DSP quality takes longer than expected (aliasing, filter stability, reverb colour) | Slow progress per primitive | Tiers; measured targets; start from published designs |
| Scope growth across the catalogue | No instrument finished | POC gates; an instrument is the unit of delivery, not a primitive |
| Hearing safety during development (feedback paths, unstable filters) | Loud output in headphones or a headset | Hard output clamp and non-finite guard in every host from the first milestone, default master gain -12 dB; a limiter is planned in [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) |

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
and the [phase 3 log](Phase3-LatencyRobustnessAndPhoneLayout.md) §9 while
that phase is built.

| Decision | Reason | Rejected |
| --- | --- | --- |
| Live events are scheduled 1056 frames ahead | Exact timing: live equals offline bit for bit. The smallest margin seen was 32 frames | Time zero, meaning the next block start: jitter of a whole burst |
| The caller chooses voice identifiers | `NoteOn` answers at once, with no round trip to the audio thread | Identifiers assigned by the engine |
| A 32-frame control block, with invariance to the host's block size as the central test | Host blocks of 37, 64, 256 and 1024 give identical output | |
| An approximation of `tanh` in the ladder (error 3.9e-8) | With `math.tanh` the ladder ran at 16 times real time | `math.tanh` |
| Two-point PolyBLEP, and PolyBLAMP for the triangle | Enough up to note 72; more was out of scope for phase 1 | minBLEP, oversampling (now planned in [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md)) |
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

### 13.5 Taken by the owner on 2026-12-14, for phase 3

Recorded in full in the
[phase 3 plan](Phase3-LatencyRobustnessAndPhoneLayout.md), §2.1. Its
§2.2 lists the planner's defaults, which the owner has not yet
confirmed. In short:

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
[phase 4 plan](Phase4-FineGrainedControl.md), §2.1. Its §2.2 lists the
planner's defaults, which the owner has not yet confirmed. Nothing of
phase 4 is built. In short:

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
