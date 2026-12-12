# Sound - Phase 1: Pipeline Probe and Subtractive Synth

Implementation plan for the first two proofs of concept of the sound
synthesis engine: POC 0 (is Unity's scriptable audio pipeline a sound
base, and how does Burst C# compare with C++) and POC 1 (a subtractive
synthesizer playable from MIDI).

**Status: planned on 2026-12-11. POC 0 (M1 to M7) built and measured on
2026-12-11; the owner accepted the M7 result on 2026-12-12. POC 1 (M8 to
M12) built and measured on 2026-12-12. Owner checks open. See the phase
summary at the top of §10.**

This document is written for the agent, or agents, who will do the
implementation. It is meant to be enough on its own to start work. The
reasons behind the choices are in [Overview.md](../Design.md); read its
§4 (Unity audio pipeline), §6.1 (licence) and §7 (architecture) before
writing code. Where this document and the Overview disagree, this
document wins for phase 1, and the disagreement should be reported in the
implementation log.

## Contents

1. [What phase 1 delivers](#1-what-phase-1-delivers)
2. [Rules](#2-rules)
3. [Environment](#3-environment)
4. [Unity 6.7 audio API facts](#4-unity-67-audio-api-facts)
5. [Layout](#5-layout)
6. [Design fixed for this phase](#6-design-fixed-for-this-phase)
7. [Milestones](#7-milestones)
8. [Checks only the owner can make](#8-checks-only-the-owner-can-make)
9. [Working method and hand-over](#9-working-method-and-hand-over)
10. [Implementation log](#10-implementation-log)

## 1. What phase 1 delivers

| Deliverable | Milestones |
| --- | --- |
| A measured answer to "is the scriptable audio pipeline adequate", with the numbers | M2 to M4 |
| A measured comparison of Burst C# and C++ on three DSP kernels | M5, M6 |
| A go or no-go decision on the technology choice | M7 |
| The first DSP primitives, each with tests | M5, M8 |
| An engine with events, voices and parameters, rendered offline in tests | M9 |
| A synthesizer component on an `AudioSource`, playable from a scripted sequence, the computer keyboard and a MIDI device | M10, M11 |
| Measurements of aliasing, timing and CPU cost for that synthesizer | M12 |

Not in phase 1, and not to be started: effects other than the output
safety stage, the modulation matrix, unison, wavetables, scriptable
effects (`IAudioEffect`), a root output host, per-voice parameters, patch
assets, a custom Inspector, any bridge to Control Signals, any GPL
extension, any platform other than Windows desktop.

## 2. Rules

These come from the owner's decisions (Overview §13) and are not open to
reinterpretation by an implementing agent. If one of them blocks the work,
stop and report.

1. **Work only in `SoundSynthesis/` and `Docs/Sound/`.** Leave the
   `ReactiveGeometry` project alone: no file under `ReactiveGeometry/` is
   read as a dependency, edited or moved, and its Editor (usually running,
   Pipeline port 7800, often driven by another session) is never sent a
   command. Every `unity command` carries `--project-path` for
   `SoundSynthesis`.
2. **No dependency on Control Signals** or on any other `com.sonosthesia.*`
   package from `ReactiveGeometry`. The engine's own event and parameter
   API is the only control surface in this phase.
3. **Write only what is needed.** An assembly, folder, type or parameter
   exists only when a milestone in this document uses it. No empty
   assemblies, no interfaces with one implementation "for later", no
   primitives beyond those listed in §7, no configuration options nobody
   asked for. When in doubt, leave it out and note it in the log.
4. **Licence.** All code in `com.sonosthesia.sound` and
   `com.sonosthesia.sound.midi` is MIT. Every C# and C++ source file
   starts with `// SPDX-License-Identifier: MIT` and, for any algorithm
   that is not trivial, a comment naming the paper or the permissively
   licensed file it was written from, with that file's copyright notice
   when code was ported. Do not translate, paraphrase or closely follow
   GPL source (Surge XT and its `sst-*` libraries, Vital, Helm, Dexed
   outside `msfa`, Odin 2, ZynAddSubFX, VCV, the GPL modules of
   `chowdsp_utils`). Overview §6.1 lists what may be ported and §6.4 the
   papers. No GPL extension package is created in this phase.
5. **Real-time code.** Inside `Process` and the real-time `Update`: no
   managed allocation, no native allocation, no locks, no logging, no
   exceptions, no `UnityEngine` API. Real-time structs are unmanaged and
   carry `[BurstCompile]`.
6. **Host independence.** `Sonosthesia.Sound.Dsp` and
   `Sonosthesia.Sound.Engine` never use a type from `UnityEngine.Audio`.
   A test enforces this (M1).
7. **Hearing safety.** Every path to the audio output ends in the safety
   stage of §6.6. No scene is left with a generator that can play at full
   scale on load; default master gain is -12 dB.
8. **Do not accept licences or install software for the owner.** Do not
   run `unity terms accept`, do not install Editors or modules (the Unity
   installer needs an elevation prompt an agent cannot answer; the owner
   installs through the Hub), do not install system software. If a
   missing tool blocks a milestone, report it.
9. **Do not commit or push unless the owner asks.** If asked, commit per
   milestone.
10. **Report what was measured, not what is hoped.** An agent cannot hear.
    Never write that something "sounds" a certain way. Machine-verified
    results and owner checks (§8) are logged separately. A milestone whose
    acceptance check was not run is not done.

## 3. Environment

Verified on 2026-12-11 on the development machine (Windows 11).

| Item | Value |
| --- | --- |
| Repository root | `C:\Users\jonathan.thorpe\Dev\sonosthesia\shader-ai-playground` |
| Unity project | `SoundSynthesis/` (Universal 3D template, not linked to Unity Cloud) |
| Unity Editor | 6000.7.0f1 at `C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe` |
| Unity CLI | `~/AppData/Local/Unity/bin/unity`, version 1.0.1; not on the default PATH in Git Bash |
| Packages in the manifest | Burst 2.0.0, Collections 6.7.0, Input System 6.7.0, Test Framework 1.9.0, Performance Testing 6.7.0, Pipeline 1.1.0, URP 17.7.0 |
| `Unity.Mathematics` | Built into the Editor (`UnityEngine.MathematicsModule`); there is no package to add |
| Audio settings | 48 000 Hz, stereo, DSP buffer 256 frames, Enhanced audio foundation, output suspension off (Overview §4.8) |
| C++ compilers | MSVC 14.52 and `clang-cl` in Visual Studio 2026 Community; MSVC 14.44 in Build Tools 2022 |
| `vcvars64.bat` | `C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat` |
| CMake | Only inside Visual Studio (`...\18\Community\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe`); a plain batch file calling `cl` is enough |
| Scripting tools | `node` is on PATH; `python`, `cmake` and `cl` are not |

### 3.1 Driving the Editor

The Editor Software Terms for 6000.7.0f1 had not been accepted when this
plan was written, so an Editor opened with a window stops at a dialog.
Check with `unity terms status`. Until the owner has accepted them, use a
headless Editor, which was verified to work for everything in this phase:

```bash
export PATH="$PATH:$HOME/AppData/Local/Unity/bin"
P="C:/Users/jonathan.thorpe/Dev/sonosthesia/shader-ai-playground/SoundSynthesis"

# Start (as a background process; without -quit it stays resident)
"/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe" \
    -batchmode -projectPath "$P" -logFile "<a log path outside the repo>"

# Wait until it answers (a cold start took two to four minutes)
unity status --until-ready --project-path "$P" --timeout 400

# Evaluate C# (first call after a start can take over 30 s)
unity command script eval --code 'return UnityEngine.Application.unityVersion;' \
    --timeout 120 --project-path "$P"

# Play Mode (these print nothing; confirm with an eval of Application.isPlaying)
unity command editor.playmode start --project-path "$P"
unity command editor.playmode stop  --project-path "$P"

# Close when finished (refuses if a scene is unsaved)
unity close "$P" --if-saved
```

Verified facts about the headless Editor:

- Play Mode runs and `AudioSettings.dspTime` advances in real time, so
  live generator tests work without a window.
- The frame rate is uncapped (about 1500 frames per second in an empty
  scene). Any measurement that depends on the control rate must set
  `Application.targetFrameRate` explicitly (60 unless stated).
- `AudioSettings.Reset` with 128 and with 64 frames is accepted and
  reported back as granted.
- A `script eval` whose code declared structs and a class did not return
  (twice). Keep evals to statements and expressions; put types in project
  files.

Commands that work on the other project with Pipeline 1.0.0 and are
expected, but not yet confirmed, to work here with 1.1.0: `unity command
script recompile` followed by polling `unity command script
recompile_status --json`; `unity command test run --mode editor --filter
<name> --filter-type Assembly --json` (also `--mode play`). The `test`
group (`run`, `list`, `status`, `cancel`) was seen in this project. Find
a command with `unity command --query <word> --project-path "$P"`. After
editing files outside the Editor, evaluate
`UnityEditor.AssetDatabase.Refresh(); return 1;` before recompiling, and
after a new folder appears under `Packages/`, evaluate
`UnityEditor.PackageManager.Client.Resolve(); return 1;`.

Only one Editor can have the project open. Agents working at the same
time must not share it: a recompile by one reloads the domain under the
other. Run milestones one after another; the C++ sources of M6 are the
only work that can proceed without the Editor.

A native DLL stays locked once the Editor has loaded it. Close the Editor
before rebuilding the DLL of M6.

## 4. Unity 6.7 audio API facts

Read by reflection from 6000.7.0f1. The Overview's code listing (§4.2) is
from 6000.6; these are the differences that matter.

- `IAudioGenerator.CreateInstance` takes
  `GeneratorInstance.CreationParameters` in the 6.7 manual example. The
  interface also still lists the older overload taking
  `ProcessorInstance.CreationParameters`. Implement what compiles without
  an obsolescence warning and record which.
- `ProcessorInstance.IRealtime` has a second member, `Response
  OnMessage(RealtimeMessageContext context, Pipe pipe, Message message)`,
  paired with `RealtimeContext.SendMessage<T>`. The 6.7 manual example
  does not implement it on its real-time struct, so it appears to have a
  default implementation. Record what the compiler requires.
- `ControlContext` gains `AllocateEffect`, `IsEffect`,
  `Destroy(EffectInstance)` and `Update(EffectInstance)`. Not used in this
  phase.

The shape to start from (a sketch assembled from the manual and the
reflected signatures; it has not been compiled):

```csharp
[BurstCompile(CompileSynchronously = true)]
struct Realtime : GeneratorInstance.IRealtime
{
    public bool isFinite => false;
    public bool isRealtime => true;            // must match the IAudioGenerator
    public DiscreteTime? length => null;       // Unity.IntegerTime

    public void Update(ProcessorInstance.UpdatedDataContext context, ProcessorInstance.Pipe pipe)
    {
        foreach (var element in pipe.GetAvailableData(context))
            if (element.TryGetData(out MyEvent e)) { /* copy into own queue */ }
    }

    public GeneratorInstance.Result Process(in RealtimeContext context, ProcessorInstance.Pipe pipe,
        ChannelBuffer buffer, GeneratorInstance.Arguments args)
    {
        // buffer[channel, frame]; context.dspTime is a ulong
        return buffer.frameCount;
    }
}

struct Control : GeneratorInstance.IControl<Realtime>
{
    public void Configure(ControlContext context, ref Realtime realtime, in AudioFormat format,
        out GeneratorInstance.Setup setup, ref GeneratorInstance.Properties properties)
    {
        setup = new GeneratorInstance.Setup(AudioSpeakerMode.Mono, format.sampleRate);
    }
    public void Update(ControlContext context, ProcessorInstance.Pipe pipe) { }
    public ProcessorInstance.Response OnMessage(ControlContext context, ProcessorInstance.Pipe pipe,
        ProcessorInstance.Message message)
    {
        if (message.Is<MyEvent>()) { pipe.SendData(context, message.Get<MyEvent>());
                                     return ProcessorInstance.Response.Handled; }
        return ProcessorInstance.Response.Unhandled;
    }
    public void Dispose(ControlContext context, ref Realtime realtime) { }
}

class Driver : MonoBehaviour, IAudioGenerator      // assigned to AudioSource.generator
{
    public bool isFinite => false;
    public bool isRealtime => true;
    public DiscreteTime? length => null;
    public GeneratorInstance CreateInstance(ControlContext context, AudioFormat? nestedFormat,
        GeneratorInstance.CreationParameters creationParameters)
        => context.AllocateGenerator(new Realtime(), new Control(), nestedFormat, creationParameters);
}

// From a script: guard the handle, then send.
var instance = audioSource.generatorInstance;
if (ControlContext.builtIn.Exists(instance))
    ControlContext.builtIn.SendMessage(instance, ref myEvent);
```

Offline rendering uses `ControlContext.CreateManualControlContext(in
AudioFormat)`, which returns a disposable `ControlContext.Manual` with
`context`, `Update()`, `BeginMix(ulong dspTick)` returning a nullable
`RealtimeContext`, and `EndMix(ChannelBuffer)`. A generator allocated on
`manual.context` is rendered with `realtimeContext.Process(generator,
buffer, default)`. `ChannelBuffer` is a `ref struct` built from a
`Span<float>` and a channel count. Unity documents the manual context as
single-threaded, offline use only.

Facts stated by Unity that the design relies on: data sent through the
pipe from control arrives in the real-time `Update` of one mix cycle and
is available for that cycle only; `Pipe.SendData` returns `bool`;
`Configure` runs at creation and again when the audio configuration
changes; the default update setting calls `Update` only when data is
waiting.

Reference pages (all under `https://docs.unity.com/en-us/engine/6000.7/`):
`manual/audio/scriptable-processors/concepts`, `.../generators`,
`.../example-creating-a-generator`, and
`script-reference/unityengine/audio/generatorinstance`. From a shell,
`unity docs --content UnityEngine.Audio.GeneratorInstance
--editor-version 6000.7` prints a page as Markdown.

## 5. Layout

Create each item at the milestone shown, not before.

```text
SoundSynthesis/
  Packages/
    com.sonosthesia.sound/                      M1   MIT core, embedded package
      package.json  LICENSE.md
      Runtime/Dsp/      Sonosthesia.Sound.Dsp.asmdef       M1
      Runtime/Engine/   Sonosthesia.Sound.Engine.asmdef    M9
      Runtime/Unity/    Sonosthesia.Sound.Unity.asmdef     M10
      Tests/EditMode/   Sonosthesia.Sound.Tests.asmdef     M1
      Tests/PlayMode/   Sonosthesia.Sound.PlayTests.asmdef M10
    com.sonosthesia.sound.midi/                 M11  MIT, depends on the core and a MIDI package
      Runtime/          Sonosthesia.Sound.Midi.asmdef
      Tests/EditMode/   Sonosthesia.Sound.Midi.Tests.asmdef
  Assets/
    Probe/              Sonosthesia.Sound.Probe.asmdef     M2   POC 0 material, not part of the engine
    Probe/Tests/        Sonosthesia.Sound.Probe.Tests.asmdef
    Plugins/x86_64/     SoundProbeNative*.dll              M6   built, not tracked by git
    Scenes/             Probe.unity (M2), SubtractiveSynth.unity (M10)
  Native/               kernels.cpp, kernels.h, build.bat  M6   C++ comparison sources
Docs/Sound/
  Phase1-PipelineProbeAndSubtractiveSynth.md    this file; the log in §10 is filled in as work proceeds
```

- `package.json` of the core: name `com.sonosthesia.sound`, version
  `0.1.0`, `"unity": "6000.7"`, `"license": "MIT"`, dependencies on
  `com.unity.burst` and `com.unity.collections` at the manifest's
  versions. `LICENSE.md` is the MIT text with `Copyright (c) 2026
  Jonathan Thorpe`.
- Assembly definitions set `allowUnsafeCode` only where pointers are
  used. Do not set `noEngineReferences`: `Unity.Mathematics` is an engine
  module in 6.7 and would disappear with it.
- Add the two test assemblies to `"testables"` in
  `SoundSynthesis/Packages/manifest.json`.
- Add `/Assets/Plugins/x86_64/SoundProbeNative*.dll` to
  `SoundSynthesis/.gitignore` at M6. Native tests call `Assert.Ignore`
  when the DLL is absent.
- Scenes are created through the Editor (commands or a builder script
  under an `Editor` folder), never by writing scene YAML by hand. The
  template's `SampleScene`, `Readme` and `TutorialInfo` may stay.

## 6. Design fixed for this phase

Fixed so that agents working at different times produce code that fits
together. Anything not stated here is the implementer's choice; record
choices that later work will depend on.

### 6.1 Processing model

- Sample format `float`, sample rate taken from `Configure`, never
  assumed.
- The synthesizer renders **mono**. The generator declares
  `AudioSpeakerMode.Mono`; the `AudioSource` pans and spatialises.
- **Control block: 32 frames.** Envelopes, the LFO, parameter smoothing
  and filter coefficients advance once per control block; oscillators and
  filters run per sample.
- The engine renders into its own contiguous scratch buffer and copies to
  the `ChannelBuffer` once per host block.
- A host block is cut at control-block boundaries and at event times.
  **Rendering must not depend on the host block size**: the same events
  rendered with host blocks of 37, 64, 256 and 1024 frames give
  bit-identical output. This is the central test of the engine (M9).

### 6.2 Primitives (`Sonosthesia.Sound.Dsp`)

Each primitive is an unmanaged struct holding its own state, with an
initialiser that takes the sample rate, a `Reset`, and a processing
method over a block (`float*` plus a count, or `Span<float>`), plus a
per-sample method where an instrument needs to fuse loops. No interfaces,
no inheritance, no managed fields. Coefficient calculation is separate
from the per-sample path.

### 6.3 Events

```csharp
public enum SynthEventKind : byte { NoteOn, NoteOff, AllNotesOff, SetParameter }

public struct SynthEvent
{
    public long time;            // absolute engine frame at which the event applies; 0 = as soon as possible
    public SynthEventKind kind;
    public int voiceId;          // NoteOn, NoteOff: chosen by the caller
    public int parameter;        // SetParameter: index into the instrument's parameter table
    public float value0;         // NoteOn: pitch in MIDI note units, fractional allowed. SetParameter: target value
    public float value1;         // NoteOn: velocity 0..1
}
```

- **Engine frame clock.** The engine counts frames rendered since
  creation. Event times are in that clock.
- **The caller chooses voice identifiers.** The control side holds a
  counter and returns the identifier from `NoteOn` at once, with no round
  trip to the audio thread. The engine maps an identifier to a voice slot.
  A `NoteOff` for an identifier that has been stolen or has finished is
  ignored.
- The real-time `Update` copies events from the pipe into a fixed-capacity
  queue ordered by time (capacity 256; on overflow, drop the event and
  count it). `Process` consumes due events while rendering.
- Each block the real-time part sends back one small report: engine frame
  clock at block start, `RealtimeContext.dspTime`, voices active, events
  dropped, and the peak level of the block. The control side keeps the
  latest and uses it to estimate the current engine frame.
- **Scheduling policy** for live input is fixed-latency: event time =
  estimated current engine frame + a latency in frames (a field on the
  component, default one host block plus one 60 Hz frame). Events sent
  with time 0 are applied at the next block start.

### 6.4 Parameters

A flat table of `float` targets indexed by an enum, global only in this
phase. Each parameter has a range, a default and a smoothing time; the
audio thread moves the current value toward the target once per control
block (linear over the smoothing time). Values are clamped to their range
on the audio thread.

`SubtractiveParam`: `Osc1Shape`, `Osc1Level`, `Osc2Shape`, `Osc2Level`,
`Osc2Semitones`, `Osc2DetuneCents`, `PulseWidth`, `NoiseLevel`,
`FilterType` (SVF low-pass, band-pass, high-pass; ladder low-pass),
`CutoffHz`, `Resonance`, `FilterEnvOctaves`, `FilterKeyTrack`, `AmpAttack`,
`AmpDecay`, `AmpSustain`, `AmpRelease`, `FilterAttack`, `FilterDecay`,
`FilterSustain`, `FilterRelease`, `LfoRateHz`, `LfoToPitchSemitones`,
`LfoToCutoffOctaves`, `GlideSeconds`, `PitchBendSemitones`,
`MasterGainDb`. Shape and type parameters are not smoothed. Add no others
without a milestone that needs them.

### 6.5 Subtractive synthesizer

```text
per voice:  osc1 + osc2 + noise  ->  filter  ->  amp envelope x velocity
all voices: sum  ->  master gain  ->  safety stage  ->  output
modulation: filter envelope and LFO to cutoff; LFO and pitch bend to pitch; key tracking to cutoff
```

- Eight voices. Voice stealing takes the oldest voice in release, else
  the oldest voice; a stolen voice fades out over 5 ms while the new note
  starts in another slot if one is free, otherwise in the same slot after
  the fade.
- Oscillator shapes: saw, pulse, triangle, sine. Saw and pulse are
  band-limited with PolyBLEP, triangle with PolyBLAMP or an integrated
  band-limited pulse.
- Envelopes: ADSR with exponential-approach segments; state the exact
  definition of each time in the code and test that definition.
- Voice state lives in native memory allocated on the control side
  (`Configure` or creation) and freed in the control `Dispose`. Nothing is
  allocated on the audio thread.

### 6.6 Safety stage

Last step of every host: replace any non-finite sample with 0 and reset
the engine if one is seen; hard clamp to [-1, 1]. It is a guard, not a
limiter; a limiter is a later phase. Count clamped samples and non-finite
resets and include them in the block report.

### 6.7 Component API (`Sonosthesia.Sound.Unity`)

```csharp
public sealed class SubtractiveSynthGenerator : MonoBehaviour, IAudioGenerator
{
    public int NoteOn(float pitch, float velocity);              // returns the voice identifier
    public int NoteOnAt(float pitch, float velocity, long engineFrame);
    public void NoteOff(int voiceId);
    public void NoteOffAt(int voiceId, long engineFrame);
    public void AllNotesOff();
    public void SetParameter(SubtractiveParam parameter, float value);
    public float GetParameterTarget(SubtractiveParam parameter);
    public long EstimatedEngineFrame { get; }
    public SynthReport LatestReport { get; }                     // clock, voices, drops, peak, clamps
}
```

Serialized fields hold the initial parameter values, shown with the
default Inspector; `OnValidate` sends changed values while playing. All
methods are safe to call when the generator instance does not exist yet
or has been destroyed (they do nothing and return -1 where a value is
expected).

## 7. Milestones

Each milestone lists what to build, how to check it by machine, and what
to record in §10. "Record" means numbers in the log, with the machine
state they were taken in (Editor or player, Burst on or off, buffer
size).

### POC 0

#### M1: workspace

- Create the core package with `package.json`, `LICENSE.md`, the Dsp
  assembly and the EditMode test assembly.
- First primitive: a phase accumulator and sine oscillator.
- Tests: frequency of the rendered sine within 0.05 % of the request at
  55 Hz, 440 Hz and 7040 Hz (zero-crossing count or Goertzel over one
  second); mean below 1e-3; phase continues correctly across calls of
  uneven length.
- A test that fails if the Dsp assembly (and later the Engine assembly)
  references `UnityEngine.AudioModule`, using
  `Assembly.GetReferencedAssemblies()`.
- Confirm the compile and test loop from the command line and write the
  exact commands that worked into the log. They replace the unconfirmed
  ones in §3.1.

**Done when:** tests pass from the command line; zero console errors.

#### M2: live sine generator

- In `Assets/Probe`, a generator component following §4, using the M1
  sine, with a frequency message and a gain message.
- Scene `Assets/Scenes/Probe.unity`: an `AudioListener`, an `AudioSource`
  with the generator, gain at -12 dB, `Application.targetFrameRate = 60`.
- The real-time part sends back per block: frames in the block, a block
  counter, `dspTime`, and whether it is running under Burst (the
  `[BurstDiscard]` method pattern).
- An optional capture ring in native memory that `Process` writes its
  output into, readable from a test after playback stops.
- PlayMode test: enter Play Mode, play two seconds, then assert that
  blocks were rendered, that the block size equals the configured DSP
  buffer size or record what it is instead, and that the captured signal
  has the requested frequency and gain.

**Record:** block size seen; `dspTime` difference between consecutive
blocks and therefore its unit; Burst on or off in the Editor; which
`CreateInstance` overload and which `OnMessage` members the compiler
required.

#### M3: offline rendering and equivalence

- EditMode test rendering the same real-time struct under a manual
  control context for one second in 256-frame blocks.
- Assert it equals, sample for sample, the output of calling the M1
  oscillator directly.
- Assert the M2 live capture equals the offline render for a constant
  frequency, after aligning the start.

**Done when:** both equalities hold exactly, or the difference and its
cause are recorded.

#### M4: pipeline measurements

Extend the probe; one test or one Play Mode run per row. Record every
number.

| Question | How |
| --- | --- |
| Pipe capacity | Send 1, 10, 100, 1000, 10 000 small events in one frame; count arrivals and `SendData` refusals |
| Managed allocation | `GC.GetAllocatedBytesForCurrentThread` cannot see the audio thread; use the Profiler recorder for GC allocations over a 60 s run, with and without events flowing |
| Message-to-audio delay | Stamp a message with `Stopwatch.GetTimestamp()` when sent; in `Process`, read a high-resolution clock (a `QueryPerformanceCounter` export from the M6 DLL if no Burst-compatible clock is found) at the block that first applies it. Report median, 95th percentile and maximum over 500 events at 60 Hz, for buffers of 1024, 256, 128 and 64 |
| Block timing regularity | Same clock: interval between successive `Process` calls and duration of each; report maximum and 99.9th percentile over five minutes at 256, 128 and 64, idle and with a synthetic main-thread load (a 10 ms busy loop per frame) |
| Missed blocks | Gaps in `dspTime` between successive blocks over the same runs |
| Denormals | A one-pole feedback path fed one impulse; compare block duration while the state is denormal with normal operation; then with a 1e-20 offset added |
| `ChannelBuffer` indexer cost | Time filling the buffer through the indexer against filling a scratch array and copying |
| Reconfiguration | Call `AudioSettings.Reset` during playback; record whether `Configure` runs again, whether the instance survives, and what the generator must do to keep playing |
| Domain reload and Play Mode exit | Record that native memory is freed (count allocations and frees) |
| Classic against Enhanced foundation | Repeat the message-to-audio and block-timing rows with `m_AudioFoundation` set to Classic, then restore Enhanced |

**Done when:** every row has numbers or a stated reason it could not be
measured. Restore the project's audio settings afterwards and say so in
the log.

#### M5: primitives for the kernels

In the Dsp assembly, with tests:

| Primitive | Source | Tests |
| --- | --- | --- |
| PolyBLEP saw and pulse oscillator | Välimäki and Huovilainen 2007; any permissively licensed PolyBLEP as a cross-check | Frequency as in M1; DC below 1e-3; pulse width honoured within 1 %; aliasing figure recorded (M12 method) |
| Trapezoidal state variable filter (low-pass, band-pass, high-pass) | Simper, "SvfLinearTrapOptimised2"; Zavalishin ch. 3 and 4 | Magnitude at five frequencies within 0.5 dB of the analytic response of the discretised filter, for cutoff 200 Hz, 1 kHz, 5 kHz and Q 0.707 and 5; output finite and bounded when cutoff sweeps 20 Hz to 20 kHz at maximum resonance, at audio rate |
| Four-pole transistor ladder low-pass with `tanh` stages | Huovilainen 2004, or Zavalishin's zero-delay ladder | -3 dB point within 5 % of cutoff at low resonance; self-oscillation frequency within 3 % of cutoff at maximum resonance; stays bounded for a full-scale input |

#### M6: C++ comparison

Follow the protocol in Overview §10, POC 0 ("C++ comparison"). In short:

- Kernels: K1, 64 voices of PolyBLEP saw into the SVF; K2, 16 voices of
  the ladder; K3, an eight-line feedback delay network reverb (written in
  the probe assembly from Signalsmith's "Let's Write A Reverb" or Jot's
  FDN; it is benchmark code, not an engine primitive); K0, an empty
  kernel, for call overhead.
- C#: static Burst-compiled methods over `float*` buffers, using the M5
  primitives for K1 and K2, in scalar and `float4` forms.
- C++: the same algorithms in `Native/kernels.cpp`, scalar and SSE forms,
  exported with C linkage. `Native/build.bat` calls `vcvars64.bat` and
  builds `SoundProbeNative.dll` (`/O2 /arch:AVX2 /fp:precise`),
  `SoundProbeNativeFast.dll` (`/fp:fast`), and the same two with
  `clang-cl`, into `Assets/Plugins/x86_64/`. Also export a
  `QueryPerformanceCounter` wrapper for M4.
- Bindings: `[DllImport]` externs callable from Burst (primitive and
  pointer parameters only).
- Correctness test first: C# and C++ outputs agree within 1e-5 for K1 and
  K3 and 1e-3 for K2 under precise float modes; record the actual maximum
  difference.
- Timing with the Performance Testing package: each variant renders ten
  seconds of audio in 256-frame blocks, at least 20 measurements, after
  warm-up. Report nanoseconds per voice per sample, median and 99th
  percentile. Burst variants with `FloatMode.Strict` and `FloatMode.Fast`,
  safety checks off.
- One live run: K1 inside the probe generator, C# then C++ through
  `[DllImport]`, block duration from the M4 clock.

**Record:** the full table; compiler versions; CPU model.

#### M7: POC 0 report and gate

Write the POC 0 results in §10 as one table against these criteria:

| Criterion | Pass condition |
| --- | --- |
| Managed allocation on the audio path | None |
| Missed blocks at 256 frames, idle and under load | None in five minutes |
| Offline against live | Equal (M3) |
| Burst against C++ | Best Burst variant within a factor of 1.5 of the best C++ variant on each of K1, K2, K3 |
| Blocking defects in the pipeline | None found |

- All pass: update Overview §4.4 and §4.5 with the measured facts
  (replacing **[measure]** marks), and continue with M8.
- Any fail: stop. Write what failed, the numbers, and the options
  (Overview §5), and leave the decision to the owner.

Also recommend, from the M4 numbers, a default DSP buffer size and
whether Enhanced or Classic foundation should stay. Do not change the
project default; the owner decides.

### POC 1

#### M8: remaining primitives

In the Dsp assembly, with tests:

| Primitive | Tests |
| --- | --- |
| Triangle shape for the oscillator | Frequency, DC, peak amplitude within 1 % |
| White noise (one generator per voice, seeded) | Mean below 0.01 and RMS within 2 % of the uniform or Gaussian expectation over ten seconds; two seeds differ; same seed repeats |
| One-pole low-pass (also the DC blocker if one is needed) | -3 dB point within 1 % |
| ADSR envelope | Each stage reaches its target at the documented time to within one control block; release from any stage is continuous; retrigger from non-zero is continuous |
| LFO (sine, triangle) | Rate within 0.1 %; output range |
| Linear parameter smoother | Reaches the target in the stated time, exactly, with no overshoot |

Nothing else. Pink noise, sample-and-hold, further filters and
interpolators belong to later phases.

#### M9: engine

In the Engine assembly: `SynthEvent`, the event queue, the parameter
table, the voice pool, `SubtractiveSynth` (state, `Init`, `Render`), and
an offline renderer that takes an event list and a frame count and
returns samples. All tests offline, in EditMode:

- **Block-size invariance:** a 5 s sequence with chords, parameter
  changes and voice stealing, rendered with host blocks of 37, 64, 256
  and 1024 frames: bit-identical.
- **Event timing:** a `NoteOn` at frame N gives silence before N and
  signal from N; a `SetParameter` at frame N starts its ramp at N.
- **Voice identity:** `NoteOff` releases the voice with that identifier
  and no other, with two voices on the same pitch.
- **Stealing:** a ninth note steals as specified; the stolen voice's own
  contribution falls to zero within 5 ms without a step larger than its
  previous sample-to-sample change.
- **Stuck notes:** after `AllNotesOff` and the longest release, output is
  exactly zero and no voice is active.
- **Parameters:** each parameter moves the measurable it names (cutoff
  moves the -3 dB point, detune moves the second oscillator's frequency,
  and so on), one assertion per parameter.
- **Determinism:** the same events give the same samples on two runs.
- **Speed:** eight sustained voices render at least 20 times faster than
  real time in a Burst-compiled offline render (under 5 % of one core);
  record the figure.

#### M10: Unity host

In the Unity assembly: `SubtractiveSynthGenerator` (§6.7) with its control
and real-time structs, the safety stage, and two small input components:

- `SequenceSynthInput`: plays a fixed list of timed notes and parameter
  changes, looped, with event times computed against the engine frame
  clock. It is what unattended tests and drop-out runs use.
- `KeyboardSynthInput`: two rows of the computer keyboard as notes,
  through the Input System, so the owner can play without a MIDI device.

Scene `Assets/Scenes/SubtractiveSynth.unity` with the synthesizer, the
sequence input (enabled) and the keyboard input.

PlayMode tests, using a capture ring as in M2:

- the sequence rendered live equals the offline render of the same events
  when events are scheduled ahead by the fixed latency (this proves
  sample-accurate scheduling through the pipe); if it cannot be made
  equal, record the difference and why;
- no events dropped, no clamped samples and no non-finite resets in a
  five-minute sequence run;
- no managed allocation on the audio path over the same run;
- calling the API before `Play` and after `Stop` does nothing and throws
  nothing.

#### M11: MIDI

- Package: `jp.keijiro.rtmidi` 2.2.0 (MIT, no dependencies) from the npm
  scoped registry (`https://registry.npmjs.com`, scope `jp.keijiro`),
  polled once per frame. Minis 1.3.2 is the alternative, but it declares
  dependencies on `com.unity.mathematics` and an older Burst, which may
  not resolve on 6.7; try it only if the RtMidi wrapper proves unusable,
  and record why.
- `com.sonosthesia.sound.midi`: a parser from raw MIDI bytes to a small
  message struct (note on, note off, including note-on with velocity 0;
  pitch bend; control change), and a `MidiSynthInput` component that
  opens every input port, maps notes to `NoteOn` and `NoteOff` with voice
  identifiers kept per channel and key, pitch bend to
  `PitchBendSemitones` (range field, default 2), CC 1 to
  `LfoToPitchSemitones`, CC 74 to `CutoffHz` (exponential map), CC 7 to
  `MasterGainDb`, CC 123 to `AllNotesOff`.
- Events use the fixed-latency policy of §6.3.
- Tests (EditMode, no device): the parser on a table of byte sequences,
  including running status and interleaved channels; the mapping from
  parsed messages to engine events through a fake synthesizer target.
- Port enumeration is logged once at start. No device connected is not an
  error.

**Done when:** tests pass and the scene runs with no device attached
without errors. Playing from a real device is an owner check.

#### M12: POC 1 measurements and report

| Measurement | Method |
| --- | --- |
| Aliasing | Offline, one voice, filter fully open, saw then pulse, at MIDI notes 36, 48, 60, 72, 84, 96, 108. Windowed FFT of one second. Report the strongest component that is not within 3 bins of a harmonic, relative to the fundamental, (a) anywhere and (b) below 10 kHz |
| Timing | From M10: live against offline equality, and the fixed latency in frames that achieved it |
| Message-to-audio delay for the synth | M4 method, at 256 frames and at the size M7 recommended |
| CPU | Offline figure from M9; live block duration for 1, 4 and 8 voices, median and maximum |
| Drop-outs | Thirty-minute sequence run at 256 frames: missed blocks, clamps, resets, dropped events |

Provisional targets, to report against and not to chase: aliasing (b) at
or below -60 dB for notes up to 84; live equals offline; eight voices
under 5 % of one core; no drop-outs. A missed target is recorded with its
number. It is not a reason to add a technique (minBLEP, oversampling)
that this phase does not list.

Finish by writing the phase summary at the top of §10, updating the
Overview where a **[measure]** fact is now known, and listing what phase
2 should reconsider.

## 8. Checks only the owner can make

List these in the log as open until the owner reports back. Do not mark a
milestone's owner check as passed on the owner's behalf.

| After | Check |
| --- | --- |
| M2 | Accept the Editor terms once so a windowed Editor can open. Open `Probe.unity`, press Play: a steady quiet tone, no crackle, for a minute |
| M4 | Loopback latency: a cable from the audio output to an input, or a microphone at the speaker, recording a key click and the resulting tone; with 256, 128 and 64 frames. The figures an agent can measure stop at the audio callback |
| M4 | Change the default output device during playback (plug in headphones): does the tone continue |
| M10 | Open `SubtractiveSynth.unity`: the sequence plays without clicks on note starts, ends and steals; sweep cutoff and resonance in the Inspector without zipper noise or blow-ups; play from the computer keyboard |
| M11 | Play from a MIDI keyboard: notes, pitch bend, modulation wheel; judge the latency by feel at the recommended buffer size |
| M12 | Listen for aliasing on high saw notes with the filter open |

## 9. Working method and hand-over

- **Starting.** Read this file's log (§10) to find the first milestone
  not marked done. Run the existing tests before changing anything; if
  they fail, fixing that comes first.
- **Order.** Milestones run in order. M5 may be done before M2 to M4 if
  that suits; M6's C++ sources may be written at any time. Nothing in
  POC 1 starts before the M7 gate passes.
- **One Editor.** One agent drives the `SoundSynthesis` Editor at a time
  (§3.1).
- **Finishing a milestone.** Tests pass from the command line; the
  console has zero errors; the log entry is written. Then close the
  Editor if no further work follows.
- **Log entry format**, appended under §10:

  ```text
  ### M<n>: <title> (<date>)  <Done | Partial | Blocked>
  Built: files and types added or changed.
  Verified by machine: each acceptance check, with its result and numbers.
  Owner checks open: from §8.
  Deviations: anything done differently from this plan, and why.
  Notes for the next milestone: facts the next agent needs.
  ```

- **When the plan is wrong.** If an API does not behave as §4 says, a
  design choice in §6 cannot work, or an acceptance number is
  unreachable for a reason found by measurement: do the smallest thing
  that keeps the milestone's purpose, record it under Deviations, and
  correct the affected section of this document. If the change touches a
  rule in §2 or the gate in M7, stop and ask the owner.
- **Tests are part of the work.** Test-only helpers (FFT, Goertzel,
  response measurement, capture comparison) live in the test assemblies.
- **Temporary files** (logs, renders, FFT dumps) go outside the
  repository.

## 10. Implementation log

### Phase summary (2026-12-12)

All twelve milestones are built. Nothing is committed. Owner checks from
§8 are all still open.

**POC 0 answered yes, with one accepted exception.** Unity 6.7's
scriptable audio pipeline runs a Burst generator on the audio thread with
no missed blocks at 256, 128 and 64 frames (Enhanced foundation), no
managed allocation, and an offline render that equals the live one. Burst
was within the 1.5 criterion of the best C++ build on oscillator and
filter voices (1.01 and 1.23) but not on the FDN reverb kernel (2.13
against MSVC). The owner accepted
that result and kept Burst C#.

**POC 1 is a working instrument with measured limits.** The engine
(Dsp and Engine assemblies, no Unity audio types) plays eight voices of
two PolyBLEP oscillators and noise through an SVF or a ladder, with two
ADSRs, an LFO, glide, smoothing and stealing. Its output is identical at
any host block size, and a live render equals the offline one bit for
bit. It plays from a sequence, the computer keyboard and MIDI (RtMidi).
Against the targets:

| Target | Result |
| --- | --- |
| Aliasing at or below -60 dB below 10 kHz to note 84 | Met to note 72 (-61.6 dB); -58.0 dB at note 84 |
| Live equals offline | Met, bit-identical |
| Eight voices under 5 % of one core | Met: live median 0.57 % (SVF), 2.82 % (ladder); longest ladder block 4.4 % |
| No drop-outs in thirty minutes | Met for the audio path; late events follow main-thread stalls |
| Total latency under 20 ms, jitter under 3 ms (Overview) | Not met: a key press reaches the engine 22 to 39 ms later, before the output path, which is not measured |

**What phase 2 should reconsider:**

1. **Latency path.** The pipe delays messages by 10 to 28 ms (median
   21 ms), the same at 256, 128 and 64 frames; blocks are rendered in
   bursts about 10 ms apart at every size (M4). Fixed-latency scheduling at 1056 frames removes the
   jitter but sets a 22 ms floor, and main-thread polling adds up to a
   frame. Test the direct queue (Overview §7.4): an RtMidi callback
   writing to a native ring that the real-time `Update` reads. Measure the
   output path by loopback (§8, M4) before setting a new target.
2. **Fixed latency margin.** Live notes arrived as little as 32 frames
   before their time. Reconsider the 1056-frame default, or adapt it to
   the measured arrival margins.
3. **Main-thread stalls.** Over thirty minutes the headless Editor
   stalled for up to 737 ms (163 frames over 100 ms), and scheduled
   events came late. Repeat the run without the Profiler and in a player
   to find whether the stalls are the Editor's, the Profiler's or the
   test's. Consider timestamping input when it arrives, not when it is
   polled.
4. **Aliasing at the top of the keyboard.** Two-point PolyBLEP leaves
   -58 dB at note 84 and -53 dB above. The candidates (higher-order BLEP
   or minBLEP, oversampling the top octaves) were out of scope here
   (§7 M12).
5. **Voice cost.** The ladder voice costs five times the SVF voice. The
   voices are not vectorised four at a time (Overview §7.2); the FDN
   kernel's Burst gap (M6) was accepted, not explained.
6. **Ladder level.** The ladder's pass band falls with resonance (no gain
   compensation): a choice for the owner's listening check.
7. **Voice stealing with full polyphony** delays the new note by the
   5 ms fade. A spare voice slot would remove it.
8. **MIDI ports** are opened at enable only; hot-plugging is not
   handled.
9. **Test environment.** Every number is from a headless Editor. A
   windowed Editor, a player build and a Quest build were not measured.

Project state at hand-over (2026-12-11): `SoundSynthesis/` holds the
template content, the package manifest and the audio settings of Overview
§4.8. `Docs/Sound/` and `SoundSynthesis/` are untracked in git.

All machine results below were taken in the headless Editor (6000.7.0f1,
`-batchmode`, no window) on the development machine (Intel Core
i7-11800H, 8 cores, Windows 11), Burst on, unless stated. Measurement
tests print one line starting `M<n>` to the Editor log; the numbers here
are copied from those lines.

### Driving the Editor: commands that worked

These replace the unconfirmed commands of §3.1. `P` is the project path.

```bash
export PATH="$PATH:$HOME/AppData/Local/Unity/bin"
"/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe" -batchmode -projectPath "$P" -logFile <log>   # background
unity status --until-ready --project-path "$P" --timeout 500
unity command script eval --code 'UnityEditor.AssetDatabase.Refresh(); return 1;' --timeout 120 --project-path "$P"
unity command script recompile --project-path "$P"
unity command script recompile_status --json --project-path "$P"      # poll until status is completed (or failed, with errors)
unity command script eval --code 'return 1;' --project-path "$P"      # wait for the domain reload before running tests
unity command test run --mode editor --filter Sonosthesia.Sound.Tests --filter-type Assembly --json --project-path "$P"
unity command test run --mode editor --filter M4Long --filter-type Category --include-explicit true --json --timeout 3600 --project-path "$P"
```

- The test JSON carries status and message only. `Debug.Log` output goes
  to the Editor log (`-logFile`); `unity command console get` returns
  the last 100 entries unless `--tail` is raised.
- **Do not write new script files while the Editor is starting.** Files
  written during the start-up import got `.meta` files and a search-index
  import but were never registered as scripts: they were missing from the
  compiler's response file, and neither `Refresh`, `ImportAsset` with
  `ForceUpdate` nor a clean-cache recompile fixed it. Moving the files
  out, refreshing, moving them back and refreshing again did.
- Unity 6.7 adds analyzer warnings UAL0010 and UAL0013 for any type with
  static fields or auto-properties (Enter Play Mode runs without domain
  reload in this project). The code avoids static fields; where one is
  needed it takes `NoAutoStaticsCleanup` or `AutoStaticsCleanup`.
- Live tests are EditMode tests that `yield return new EnterPlayMode()`
  after opening an empty scene, so they can use the editor-only helpers of
  `Sonosthesia.Sound.Tests`, and so a scene left open in the Editor (such
  as `Probe.unity`, which has its own listener and generator) does not run
  beside them.

### M1: workspace (2026-12-11)  Done
Built: `Packages/com.sonosthesia.sound/` (`package.json` 0.1.0,
`LICENSE.md`), `Runtime/Dsp/Sonosthesia.Sound.Dsp.asmdef` with `Phasor`
and `SineOscillator`; `Tests/EditMode/Sonosthesia.Sound.Tests.asmdef`
with `SignalAnalysis` (interpolated zero-crossing frequency, mean, RMS,
peak), `SineOscillatorTests` and `HostIndependenceTests`; `"testables":
["com.sonosthesia.sound"]` in the manifest.
Verified by machine: 8 tests pass from the command line, zero console
errors. Frequency within 0.05 % at 55, 440 and 7040 Hz; mean below 1e-3;
a render in uneven pieces (1, 7, 37, 256, 1000, 3, 64 frames) equals the
render in one call bit for bit. The Dsp assembly references only
`netstandard` and `UnityEngine.MathematicsModule`.
Owner checks open: none.
Deviations: `"testables"` takes package names, not assembly names, so it
lists `com.sonosthesia.sound` (§5 says "the two test assemblies").
`HostIndependenceTests` also fails on a reference to the `UnityEngine`
facade, which forwards to the audio module.
Notes for the next milestone: phase is kept in cycles in [0, 1); `Phasor.Next()`
returns the current phase, then advances.

### M2: live sine generator (2026-12-11)  Done
Built: `Assets/Probe/` (`Sonosthesia.Sound.Probe.asmdef`): `ProbeGenerator`
(component, `IAudioGenerator`), `ProbeRealtime`, `ProbeControl`, messages,
`ProbeCapture` (native output, block, delay and scratch buffers, written
until full, freed in the control `Dispose`).
`Assets/Probe/Tests/` (`Sonosthesia.Sound.Probe.Tests.asmdef`, editor
only). Scene `Assets/Scenes/Probe.unity` (camera with the listener, the
probe at -12 dB, `targetFrameRate` 60 set by the component), built with
`EditorSceneManager` calls through `script eval`.
Verified by machine (live test, 2 s): 376 blocks, all 256 frames, matching
the configured 256 x 4; 1 channel (mono setup); 48 000 Hz; one `Configure`;
`Process` runs under Burst (`[BurstDiscard]` test true); frequency
439.9997 Hz; RMS 0.177613 against 0.177617 expected for -12 dB.
`dspTime` advances by 256 per 256-frame block, so **its unit is sample
frames**. The first two blocks after `Play` carry the same `dspTime`
and run 12 us apart (a pre-roll); every later step is 256. The scene
plays in the headless Editor (985 blocks seen after 4 s of Play Mode,
Burst true).
Compiler requirements (6000.7.0f1): `IAudioGenerator.CreateInstance` has
both overloads with default implementations; the one taking
`ProcessorInstance.CreationParameters` is `[Obsolete]`, so the probe
implements the one taking `GeneratorInstance.CreationParameters`, with no
warning. `ProcessorInstance.IRealtime.OnMessage` has a default
implementation and need not be written. `Message.Get<T>()` returns a
reference, so the control part answers a query message in place (used by
`ProbeGenerator.TryQuery`).
Owner checks open: accept the Editor terms; open `Probe.unity`, press Play,
listen for a minute (§8).
Deviations: the capture is a linear record that stops when full, not a
ring; no test needed overwriting.
Notes for the next milestone: data sent from the real-time part reaches
the control part for one frame only, so the control part keeps the latest
report itself. The component reads it with a message.

### M3: offline rendering and equivalence (2026-12-11)  Done
Built: `OfflineProbe` (test helper: the probe's own `CreateInstance` on
`ControlContext.CreateManualControlContext`, `BeginMix`, `Process`,
`EndMix`, `Update` per block), `DirectSine` (the M1 oscillator called from
a Burst-compiled static method, and the same loop under Mono),
`ProbeOfflineTests`.
Verified by machine: one second in 256-frame blocks under the manual
context equals the Burst-compiled direct oscillator, 0 samples differing.
The live capture (2 s) equals the offline render with alignment offset 0,
0 samples differing. The same loop under Mono differs from Burst in 10 361
of 48 000 samples, by at most 2.98e-8: `math.sin` is a different
implementation under Burst. Offline and live comparisons must therefore
both run Burst-compiled code.
Owner checks open: none.
Deviations: none.

### M4: pipeline measurements (2026-12-11)  Done
Built: `ProbeMeasurementTests` (one test per row; the five-minute and
one-minute runs are `[Explicit]`, category `M4Long`, with a 30-minute
`Timeout` because the Test Framework stops a `[UnityTest]` after 180 s
by default), `Stats` (nearest-rank percentiles), and in the probe: send
stamps, the per-block record (start and end clock, `dspTime`, frames,
MXCSR), a one-pole bank for denormals, and write modes for the indexer
row. `DescribeBlocks` summarises intervals, durations, `dspTime` gaps
and repeats, and (added after the Classic runs, checked with a 10 s run
at 64 frames: 48 036) frames per second of wall clock. The clock is `ProfilerUnsafeUtility.Timestamp`, callable from Burst;
M6 showed it is `QueryPerformanceCounter` (10 MHz).

All rows: headless Editor, Enhanced foundation, 48 kHz, Burst on, target
frame rate 60 (57 measured), unless stated.

| Row | Result |
| --- | --- |
| Pipe capacity | 1, 10, 100, 1000 and 10 000 `ProbeTick` messages sent in one frame: 0 refused, all arrived in the real-time `Update`. Sending 10 000 took 21.9 ms of main-thread time (about 2 us each). |
| Managed allocation | None on the audio thread. A Profiler capture of 1094 frames with the probe playing found the probe's `Process` (`ProbeRealtime ... NativeProcessorFunction (Burst)`) on `Audio/PlatformAudioDeviceThread`, and 0 `GC.Alloc` samples on that thread and on every other audio and job thread. The 60 s `ProfilerRecorder` runs (with and without one event per frame) counted about 5 800 `GC.Alloc` calls on threads other than the main thread, the same with and without events; the per-thread capture puts them on the thread pool and timer threads of the Editor. `GC.GetAllocatedBytesForCurrentThread` returned 0 over 60 s on a main thread that the Profiler shows allocating, so it is not usable in this Editor. |
| Message-to-audio delay | See the table below. 500 events at 60 fps per size. |
| Block timing regularity | See the table below. Five minutes per run. |
| Missed blocks | None: 0 `dspTime` gaps, 0 repeats and 0 size changes in all six five-minute runs (256, 128, 64; idle and with a 10 ms busy loop per frame), 56 345 to 225 385 blocks per run. The first two blocks after `Play` share a `dspTime` (M2). |
| Denormals | The audio thread runs with MXCSR 0x1FB2: flush-to-zero and denormals-are-zero both off. With a bank of 64 one-poles (coefficient 0.9) in `Process`, median block duration was 4.1 us with the bank off, 5.0 us with the bank fed 1e-3, **83.4 us (max 122.3) with the states decayed into denormals**, and 4.8 us with a 1e-20 offset added. The engine must guard its feedback paths. |
| `ChannelBuffer` indexer cost | Offline, manual context, mono, 1024-frame blocks, median ns per frame: sine through the indexer 12.50; sine into scratch then copied through the indexer 13.28; a constant through the indexer only 1.95; sine into scratch only 12.21. Writing through the indexer costs about 2 ns per sample; the sine dominates. |
| Reconfiguration | `AudioSettings.Reset` from 256 to 512 during playback returned true and granted 512. The reset disposes the generator instance: its native memory (2 allocations) was freed, the instance no longer exists, and the `AudioSource` stops. `Configure` does not run again on the old instance. Calling `AudioSource.Play()` creates a new instance (one `Configure`, 512-frame blocks). A generator that must keep playing has to call `Play()` again after a reset. |
| Domain reload | `EditorUtility.RequestScriptReload()` in Play Mode, with a probe holding 5 native allocations: the domain reloaded without leaving Play Mode (Editor preference "Script Changes While Playing" was 2). All 5 allocations were freed, by `Dispose` on the main thread. After the reload the `AudioSource` was stopped and no instance existed; `Play()` created a new one, which allocated 5 and played (256-frame blocks), and which was freed on exit. |
| Play Mode exit | 5 native allocations, 5 freed about 3 ms (6 editor updates) after exit, by `Dispose` on the main thread. The counters over every run in that Editor process balance (89 allocated, 89 freed). |
| Classic against Enhanced | Message-to-audio and block timing repeated with Classic: `m_AudioFoundation` set to 0 in `ProjectSettings/AudioManager.asset` with the Editor closed, then the Editor restarted. The Profiler confirmed the switch: the probe ran on `Audio/Audio Mixer Thread`, beside an `Audio (WASAPI) Feeder Thread`, instead of `PlatformAudioDeviceThread`. At 256 frames Classic matches Enhanced. **At 128 and 64 frames Classic does not keep real time**: the generator received about 9 600 frames per second instead of 48 000, and `AudioSettings.dspTime` advanced 1.06 s in 5.34 s of wall clock (checked again through `script eval` at 256, 128 and 64 after a `Reset`: 5.33 s, 1.06 s, 1.06 s). `dspTime` itself has no gaps, so the missed-block count did not show this; the block summary now also prints frames per second of wall clock. Enhanced rendered about 48 000 frames per second at every size. Afterwards `m_AudioFoundation` was set back to 1 with the Editor closed and the Editor restarted. Both test assemblies then passed (58 and 15 tests). |

Message-to-audio delay, from the main-thread send to the start of the
block that applies the message, ms:

| Foundation | Buffer | Min | Median | p95 | p99 | Max |
| --- | --- | --- | --- | --- | --- | --- |
| Enhanced | 1024 | 15.70 | 26.56 | 37.84 | 44.52 | 45.89 |
| Enhanced | 256 | 15.54 | 20.52 | 25.00 | 25.75 | 26.17 |
| Enhanced | 128 | 15.37 | 20.52 | 25.24 | 26.14 | 26.93 |
| Enhanced | 64 | 15.03 | 20.57 | 25.32 | 26.10 | 27.37 |
| Classic | 1024 | 16.09 | 26.96 | 40.74 | 53.98 | 55.59 |
| Classic | 256 | 16.03 | 21.06 | 25.71 | 28.48 | 30.89 |
| Classic | 128 (clock at 1/5) | 15.97 | 36.56 | 54.01 | 56.47 | 57.86 |
| Classic | 64 (clock at 1/5) | 4.45 | 26.00 | 35.08 | 36.17 | 36.38 |

Under Enhanced the delay is at least 15 ms at every size and its median
does not fall below 256 frames. It is set by the frame (the control part forwards
messages in its `Update`, once per rendered frame) and by the period at
which blocks are rendered (below), not by the block size.

Block timing, five minutes per run; interval between successive
`Process` starts and duration of each `Process`, us. "Frames/s" is
blocks times block size over the 300 s run (the capture also holds the
0.5 s before the run, so it reads slightly high):

| Foundation | Buffer | Load | Blocks | Frames/s | Interval median | Interval p99.9 | Interval max | Duration median | Duration p99.9 | Duration max | dspTime gaps |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Enhanced | 256 | idle | 56 345 | 48 081 | 8971 | 11 946 | 14 343 | 5.2 | 23.3 | 138.3 | 0 |
| Enhanced | 256 | 10 ms/frame | 56 347 | 48 083 | 9093 | 11 928 | 14 141 | 5.7 | 23.2 | 134.2 | 0 |
| Enhanced | 128 | idle | 112 690 | 48 081 | 16 | 11 886 | 17 338 | 2.5 | 18.1 | 129.6 | 0 |
| Enhanced | 128 | 10 ms/frame | 112 693 | 48 082 | 19 | 11 854 | 12 719 | 2.3 | 18.0 | 81.0 | 0 |
| Enhanced | 64 | idle | 225 378 | 48 081 | 9 | 11 814 | 13 804 | 0.8 | 9.5 | 101.4 | 0 |
| Enhanced | 64 | 10 ms/frame | 225 385 | 48 082 | 10 | 11 753 | 13 538 | 0.8 | 10.1 | 64.5 | 0 |
| Classic | 256 | idle | 56 345 | 48 081 | 9182 | 14 811 | 15 067 | 3.1 | 22.2 | 130.9 | 0 |
| Classic | 256 | 10 ms/frame | 56 347 | 48 083 | 9181 | 14 813 | 15 254 | 3.2 | 21.9 | 78.0 | 0 |
| Classic | 128 | idle | 22 537 | **9 616** | 24 | 41 878 | 42 206 | 1.4 | 18.5 | 57.3 | 0 |
| Classic | 128 | 10 ms/frame | 22 537 | **9 616** | 24 | 41 895 | 42 130 | 1.5 | 19.7 | 41.1 | 0 |
| Classic | 64 | idle | 45 079 | **9 617** | 18 | 21 082 | 21 339 | 0.8 | 15.8 | 84.6 | 0 |
| Classic | 64 | 10 ms/frame | 45 076 | **9 616** | 20 | 21 040 | 21 472 | 0.9 | 17.4 | 74.3 | 0 |

Blocks are not rendered one per block period. They come in bursts:
several blocks back to back (intervals of 3 to 20 us), then a pause of
about 10 to 12 ms. The number of blocks per second is exact (187.8 at
256 frames). This fits an output device that asks for about 10 ms of
audio at a time, with the mixer rendering as many blocks as that needs;
the device period itself was not read. Under Classic at 128 and 64
frames the pause grows to about 41 ms and 21 ms, with too few blocks per
burst to keep up. A 10 ms busy loop per frame on the main thread changed
none of the figures.

Owner checks open (§8): loopback latency at 256, 128 and 64 frames;
changing the default output device during playback.
Deviations: the managed-allocation row adds a per-thread Profiler capture
(run once through `script eval`, not a test) because the
`ProfilerRecorder` sums cannot name the thread. The domain-reload row was
run through `script eval`, not a test, because a test cannot survive the
reload it causes. Project audio settings restored afterwards: see the
Classic row.
Notes for the next milestone: a generator must handle being disposed by
`AudioSettings.Reset` and by a domain reload, and the component must call
`Play()` again if it is to keep sounding.

### M5: primitives for the kernels (2026-12-11)  Done
Built (Dsp assembly): `PolyBlepOscillator` (saw and pulse; Välimäki and
Huovilainen 2007, the two-sample polynomial residual), `StateVariableFilter`
(low-pass, band-pass, high-pass; Simper, "SvfLinearTrapOptimised2"),
`LadderFilter` (Zavalishin's zero-delay ladder, four TPT one-poles with the
linear feedback solved in closed form and `tanh` at each stage input after
Huovilainen 2004). Tests: `PolyBlepOscillatorTests`,
`StateVariableFilterTests`, `LadderFilterTests`, and `Spectrum` (radix-2
FFT, Blackman-Harris window, DTFT at one frequency) for the response and
aliasing figures.
Verified by machine: the core test assembly passes, 58 tests.
- PolyBLEP: frequency within 0.05 % at 55, 440 and 7040 Hz for both
  shapes; DC below 1e-3; pulse width 0.1, 0.25, 0.5 and 0.75 within 1 %.
  Aliasing (strongest component not at a harmonic, relative to the
  fundamental, 65 536-point FFT; M12 method):

  | Note | Saw, anywhere | Saw, below 10 kHz | Pulse, anywhere | Pulse, below 10 kHz |
  | --- | --- | --- | --- | --- |
  | 60 (261.6 Hz) | -47.0 dB | -68.1 dB | -47.5 dB | -69.1 dB |
  | 84 (1046.5 Hz) | -35.0 dB | -58.0 dB | -35.0 dB | -58.0 dB |
  | 96 (2093.0 Hz) | -30.0 dB | -53.7 dB | -32.8 dB | -53.7 dB |

  In every case the strongest component lies between 20.7 and 23.9 kHz.
- SVF: magnitude at fc/4, fc/2, fc, 2fc and 4fc within 0.5 dB of the
  bilinear-transformed analog response, for each mode, cutoff 200 Hz,
  1 kHz, 5 kHz and Q 0.707 and 5. With cutoff swept exponentially
  20 Hz to 20 kHz and back every half second, coefficients set every
  sample, on full-scale noise for 4 s, the output stays finite; peak |y|
  10.6 to 11.6 at Q 50 and 32.2 to 32.5 at Q 500.
- Ladder: at feedback 0 the -3 dB point equals the discretised value
  (87.00, 435.48, 2239.83 Hz for cutoff 200 Hz, 1 kHz, 5 kHz).
  At feedback 4.2 it self-oscillates at 200.01, 1000.16 and 5004.61 Hz
  (within 0.09 %), peak about 0.079. A full-scale 110 Hz square for 1 s,
  then full-scale noise for 1 s, at feedback 4.2 gives peak |y| 0.27 to
  0.35 (cutoff 100 Hz, 1 kHz, 10 kHz).
Owner checks open: none.
Deviations: the ladder's -3 dB criterion. Four cascaded one-poles at zero
feedback are -12 dB at the cutoff and -3 dB at 0.435 times it
(`fc * sqrt(2^(1/4) - 1)`), so "-3 dB within 5 % of cutoff" cannot hold
for a correct ladder. The test instead compares the measured -3 dB point
with that of the discretised cascade, `atan(0.4349 tan(pi fc/fs)) fs/pi`,
within 5 %; the match is exact to two decimals. The aliasing figure uses
±6 guard bins around each harmonic and DC instead of 3: the
Blackman-Harris main lobe spans 4 bins either side, so 3 counted the
harmonic's own lobe as aliasing.
Notes for the next milestone: the ladder's feedback is `k` in [0, 4.2]
with self-oscillation from 4; its output level drops as `k` rises
(no gain compensation), which the engine will need to decide on in M9.

### M6: C++ comparison (2026-12-11)  Done (K3 fails the M7 criterion)
Built:
- `SoundSynthesis/Native/`: `kernels.h`, `kernels.cpp` (K0, and K1, K2,
  K3 in scalar and SSE forms, C linkage; `spn_qpc`, `spn_qpc_frequency`,
  `spn_compiler`), `build.bat` (calls `vcvars64.bat`; builds
  `SoundProbeNative.dll` MSVC `/fp:precise`, `SoundProbeNativeFast.dll`
  MSVC `/fp:fast`, `SoundProbeNativeClang.dll` and
  `SoundProbeNativeClangFast.dll` with `clang-cl`, all `/O2 /arch:AVX2
  /MT`, into `Assets/Plugins/x86_64/`). The DLLs and `Native/build/` are
  in `.gitignore`; rebuild with `Native\build.bat`.
- `Assets/Probe/Kernels/`: `KernelStates.cs` (SoA states matching
  `kernels.h`, and states built from the Dsp primitives), `KernelCode.cs`
  (C# kernels: scalar forms run the M5 primitives, `float4` forms repeat
  their expressions), `KernelRunners.cs` (Burst `FloatMode.Strict` and
  `FloatMode.Fast` render loops with safety checks off; native kernels
  called through `FunctionPointer` from Burst; `NativeKernelLibrary`).
  K3 is an eight-line FDN with a Hadamard feedback matrix (Jot and
  Chaigne 1991; Signalsmith, "Let's Write A Reverb"), delay lengths 3203
  to 6217 samples, feedback 0.85/sqrt(8).
- `ProbeKernelMessage`: the probe runs a C# or native kernel into its
  scratch buffer inside `Process`.
- `Assets/Probe/Tests/KernelTests.cs`: correctness, clock, live run, and
  `Throughput` (Explicit, category `M6Perf`, Performance Testing
  package).

Machine: Intel Core i7-11800H (Tiger Lake, 8 cores, AVX2 and AVX-512),
Windows 11; MSVC 19.51.36244 and clang-cl 20.1.8 from Visual Studio
2026; Burst 2.0.0 in the Editor.

Verified by machine:
- Correctness, 1 s of output (188 blocks of 256 frames), maximum
  |difference| from Burst Strict. The precise builds agree within the
  plan's tolerances; most are exact:

  | Kernel (peak) | Burst Fast | MSVC precise | MSVC fast | clang-cl precise | clang-cl fast |
  | --- | --- | --- | --- | --- | --- |
  | K1 scalar (0.913) | 1.5e-7 | 0 | 1.8e-7 | 1.2e-7 | 1.5e-7 |
  | K1 vector (0.913) | 1.2e-7 | 0 | 1.5e-7 | 0 | 1.2e-7 |
  | K2 scalar (0.238) | 6.0e-8 | 5.2e-8 | 6.0e-8 | 4.5e-8 | 6.0e-8 |
  | K2 vector (0.238) | 4.5e-8 | 4.5e-8 | 6.0e-8 | 4.5e-8 | 4.5e-8 |
  | K3 scalar (0.728) | 1.2e-7 | 0 | 1.2e-7 | 1.2e-7 | 1.2e-7 |
  | K3 vector (0.728) | 1.2e-7 | 0 | 1.2e-7 | 0 | 1.2e-7 |

- Throughput: ten seconds of audio in 256-frame blocks per measurement,
  20 measurements after 3 warm-ups, median / 99th percentile in
  nanoseconds per voice per sample (K1 64 voices, K2 16 voices; K3 is one
  network of eight lines, so per sample; K0 per call):

  | Kernel | Burst Strict | Burst Fast | MSVC precise | MSVC fast | clang-cl precise | clang-cl fast |
  | --- | --- | --- | --- | --- | --- | --- |
  | K0 (ns/call) | 0.05 / 0.69 | 0.11 / 0.16 | 1.87 / 1.97 | 1.87 / 1.92 | 1.87 / 2.19 | 1.87 / 1.92 |
  | K1 scalar | 8.42 / 8.94 | 7.81 / 8.43 | 7.45 / 8.15 | 9.15 / 9.73 | 7.81 / 8.45 | 7.60 / 8.14 |
  | K1 vector | 2.81 / 3.10 | 2.36 / 2.54 | 2.41 / 2.69 | 2.34 / 2.74 | 2.70 / 3.08 | **2.33** / 2.74 |
  | K2 scalar | 123.28 / 131.39 | 96.64 / 115.34 | 84.44 / 88.74 | 82.42 / 90.91 | 81.26 / 87.00 | 82.47 / 87.28 |
  | K2 vector | 27.24 / 30.03 | 25.51 / 26.37 | 22.60 / 24.78 | **20.76** / 22.06 | 32.87 / 48.07 | 31.62 / 35.46 |
  | K3 scalar | 25.78 / 26.78 | 24.77 / 25.23 | **11.47** / 13.37 | 11.91 / 12.65 | 22.11 / 22.90 | 22.59 / 23.45 |
  | K3 vector | 27.11 / 29.28 | 24.47 / 25.74 | 13.06 / 14.56 | 13.33 / 14.21 | 26.52 / 27.46 | 24.38 / 29.44 |

  Best Burst against best C++ (bold): K1 2.36 against 2.33, ratio
  1.01; K2 25.51 against 20.76, ratio 1.23; **K3 24.47 against 11.47,
  ratio 2.13**. Against clang-cl alone, K3 is 24.47 against 22.11, ratio
  1.11: both LLVM back ends (Burst, clang) are about twice as slow as MSVC
  on this loop. The Burst K0 figure is a loop the compiler emptied; the
  native K0 figure is the cost of a call through a function pointer from
  Burst.
- Clock: `ProfilerUnsafeUtility.Timestamp` is `QueryPerformanceCounter`
  (10 MHz on this machine): a QPC read from the DLL, between two timestamp
  reads, fell between them. The M4 figures therefore use the same clock
  the plan asked for.
- Live: K1 (64 voices) inside the probe's `Process`, 375 blocks each,
  Enhanced, buffer 256, block duration in microseconds (the 256-frame
  block lasts 5333 us):

  | Mode | Median | p99 | Max |
  | --- | --- | --- | --- |
  | No kernel | 5.2 | 12.5 | 20.7 |
  | C# K1 scalar (probe's Burst settings) | 133.0 | 164.4 | 171.6 |
  | C# K1 `float4` (probe's Burst settings) | 46.3 | 65.8 | 69.5 |
  | C++ K1 scalar (MSVC precise) | 115.6 | 153.1 | 176.2 |
  | C++ K1 SSE (MSVC precise) | 44.0 | 73.9 | 157.0 |

Owner checks open: none for this milestone.
Deviations:
- Bindings: the native kernels are loaded with `LoadLibraryW` and
  `GetProcAddress` and called through Burst `FunctionPointer`, not
  `[DllImport]`. An Editor that loads a plugin through `DllImport` keeps
  the DLL locked until it quits, which blocks rebuilding it; the call from
  Burst is still a direct native call (the K0 row measures it).
- The live run uses the MSVC precise build only.
- The `float4` C# kernels are hand ports of the primitives (the plan says
  "using the M5 primitives ... in scalar and `float4` forms"); the scalar
  C# kernels call the primitives themselves.
Notes for the next milestone: the K3 result fails the M7 criterion; see
M7. The C# and C++ K3 compute the same samples (difference 0 for MSVC
precise), so the gap is code generation, not work done.

### M7: POC 0 report and gate (2026-12-11)  Gate failed on one criterion; stopped for the owner
All figures: development machine, headless Editor 6000.7.0f1, Enhanced
foundation (the project setting), 48 kHz, Burst on.

| Criterion | Pass condition | Measured | Result |
| --- | --- | --- | --- |
| Managed allocation on the audio path | None | 0 `GC.Alloc` samples on `Audio/PlatformAudioDeviceThread`, the thread that runs the probe's Burst-compiled `Process`, over 1094 Profiler frames (M4) | Pass |
| Missed blocks at 256 frames, idle and under load | None in five minutes | 0 `dspTime` gaps, 48 081 frames per second, idle and with a 10 ms busy loop per frame; the same at 128 and 64 (M4) | Pass |
| Offline against live | Equal (M3) | 0 samples differing, alignment offset 0 (M3) | Pass |
| Burst against C++ | Best Burst variant within a factor of 1.5 of the best C++ variant on each of K1, K2, K3 | K1 2.36 against 2.33 ns/voice/sample, ratio 1.01; K2 25.51 against 20.76, ratio 1.23; **K3 24.47 against 11.47 ns/sample, ratio 2.13** (M6) | **Fail (K3)** |
| Blocking defects in the pipeline | None found | None under Enhanced. Found, not blocking: the Classic foundation runs the audio clock at one fifth of real time at 128 and 64 frames on this machine; `AudioSettings.Reset` and a domain reload in Play Mode dispose the generator instance and stop the source (the generator must be played again) (M4) | Pass |

What failed: K3, the eight-line feedback delay network. The best Burst
variant (Fast, `float4`) took 24.47 ns per sample; the best C++ variant
(MSVC `/fp:precise`, scalar) took 11.47 ns. Every variant computes the
same samples (MSVC precise differs from Burst Strict by 0), so the gap
is in code generation. It is specific to MSVC: the clang-cl builds took
22.11 ns (scalar) and 24.38 ns (SSE), within 1.11 of Burst, which also
compiles through LLVM. In absolute terms, Burst's K3 costs about 1.2 ms
of CPU per second of audio (0.12 % of one core) for one eight-line
network. K1 (the subtractive voice: oscillator and SVF) is at parity, and
K2 (the `tanh` ladder) within 1.23.

Options (Overview §5), for the owner to decide:

1. **Keep option A (Burst C#) and accept the K3 result.** The gap is one
   kernel shape, costs little in absolute terms, and the Dsp layer keeps
   each primitive behind a block call, so a delay-network reverb can be
   replaced by a native kernel later without changing its callers
   (Overview §5.2, "not exclusive").
2. **Look into K3 code generation first, then decide.** Try forms that
   may let LLVM keep the delay positions in registers (positions in
   locals instead of fixed-buffer fields, `[NoAlias]` pointers, one
   buffer per line), make the same change in the C++, and rerun M6. This
   changes the benchmark after its result is known, so it needs the
   owner's agreement.
3. **A and C together now.** Write feedback-delay effects as native
   kernels called from the Burst generator, as M6 does through
   `FunctionPointer`, and accept the per-platform builds and slower
   iteration of Overview §5.2 for those kernels only.
4. **Option C, a C++ engine.** Nothing else in POC 0 argues for it: K1 is
   at parity and the pipeline showed no defect under Enhanced.
5. **Restate the criterion.** For example, compare against the same
   compiler family (clang-cl: K3 passes at 1.11), or against a CPU budget
   per voice and per effect.

Recommendation: option 2, then option 1 if the gap remains. Neither is
started; POC 1 (M8 onwards) is not started.

Buffer size and foundation, from the M4 numbers (the project defaults
are unchanged; the owner decides):

- **DSP buffer: keep 256.** Under Enhanced, 128 and 64 kept real time
  with no gaps. But blocks are rendered in bursts about 10 ms apart
  whatever the size, and the message-to-audio delay median was the same
  at 256, 128 and 64 (20.5 ms). The smaller sizes cost more `Process`
  calls for no measured gain. Output latency (the §8 loopback check) may
  still differ between sizes and was not measured.
- **Foundation: keep Enhanced.** At 256 frames the two are equivalent.
  At 128 and 64, Classic does not keep real time on this machine.

Not done because the gate failed: the updates to Overview §4.4 and §4.5
(the plan makes them on a pass). The measured facts that would replace
their **[measure]** marks are in the M4 and M6 entries above.

Owner checks open (§8): M2 (accept the Editor terms; listen to
`Probe.unity` for a minute); M4 (loopback latency at 256, 128 and 64;
changing the output device during playback). All measurements here were
taken in a headless Editor; a windowed Editor or a player was not
measured.
Deviations: none in this milestone.
Notes for the next milestone: wait for the owner's decision on the K3
result before starting M8.

**Owner decision (2026-12-12): option 1.** The owner accepted the K3
result and kept Burst C# (option A), and asked for POC 1 to continue.
The gate is passed by that decision; the K3 row stays recorded as a
failure of the 1.5 criterion. The Overview's **[measure]** marks in
§4.2 to §4.6 were then replaced with the M2 to M6 facts. The buffer size
(256) and foundation (Enhanced) defaults stay as they are.

### M8: remaining primitives (2026-12-12)  Done
Built (Dsp assembly): triangle and sine shapes on the oscillator (the
shape enum is now `OscillatorShape`: saw, pulse, triangle, sine; the
triangle's corners are corrected with PolyBLAMP, the integral of the
PolyBLEP residual); `WhiteNoise` (uniform in [-1, 1), xorshift from
`Unity.Mathematics.Random`, seeded with `Random.CreateFromIndex`, so seed
0 is valid); `OnePoleLowPass` (TPT one-pole); `AdsrEnvelope`; `Lfo` (sine,
triangle, both starting at 0 rising); `LinearSmoother`. Tests:
`NoiseAndOnePoleTests.cs`, `ModulatorTests.cs`, and triangle and sine
cases added to `PolyBlepOscillatorTests`.
Envelope definition (also in the code): a segment from v0 to target T
lasting t seconds takes n = max(1, round(t x update rate)) updates and
follows v = A + (v0 - A) c^k with aim A = T + r (T - v0) and
c = (r / (1 + r))^(1/n), so it ends at T after exactly n updates from any
starting value; attack r = 0.3, decay and release r = 0.001. Release and
retrigger start from the current value. A sustain change during the decay
re-aims the decay, keeping its end update (added in M9, see there).
Verified by machine (core assembly, 134 tests after M8):
- Triangle and sine: frequency within 0.05 % and DC below 1e-3 at 55,
  440 and 7040 Hz. Triangle peak within 1 % of 1 at 55 Hz (0.9985) and
  110 Hz (0.9969); at 440 Hz 0.9878, 1760 Hz 0.9511, 7040 Hz 0.8044.
- Noise: over ten seconds, for seeds 0, 1 and 12345, mean below 0.01 and
  RMS within 2 % of 1/sqrt(3); the same seed repeats; seeds differ.
- One-pole: -3 dB point within 1 % of cutoff at 100 Hz, 1 kHz, 10 kHz;
  DC gain 0 dB.
- ADSR at 1500 updates per second (48 kHz, 32-frame blocks), for times 0,
  1 ms, 0.1 s, 1.234 s and sustain 0, 0.3, 1: each stage ends on its
  target exactly after its computed number of updates; release from
  attack, decay and sustain is monotonic, its first step no larger than
  the first step of a full-scale release, and lasts the release time;
  retrigger from attack, decay, sustain and release never drops and
  reaches 1 at the attack time.
- LFO: rate within 0.1 % at 0.5, 2, 7 and 20 Hz for both shapes; output
  in [-1, 1]; starts at 0 rising.
- Smoother: reaches the target exactly after round(time x rate) updates,
  never earlier, never beyond, in both directions; time 0 jumps; a new
  target ramps from the current value.
Owner checks open: none.
Deviations:
- The triangle's peak is checked at 55 and 110 Hz only. PolyBLAMP lowers
  the corner sample by 8 dt / 6, which passes 1 % above about 360 Hz, and
  a band-limited triangle's peak falls as its harmonics are cut; the
  higher figures are recorded above.
- No DC blocker: nothing in the synthesizer needs one (the pulse's DC
  follows from the width and passes the low-pass, as on analog synths).
Notes for the next milestone: control-rate primitives take an update rate
in `Init`, not the sample rate.

### M9: engine (2026-12-12)  Done
Built: `Runtime/Engine/Sonosthesia.Sound.Engine.asmdef` (references Dsp
and Burst). `SynthEvent` (§6.3, with factory methods), `EventQueue`
(capacity 256, ordered by time, equal times keep arrival order, overflow
dropped and counted), `SubtractiveParam` and `SubtractiveParameters.Spec`
(range, default, smoothing), `SynthFilterType`, `SubtractiveVoice`,
`SubtractiveSynth` (native memory; `Create`, `Destroy`, `Enqueue`,
`Render`, `Reset`), `SubtractiveSynthBurst.Render` (Burst entry point),
`OfflineRenderer`. Test: `SubtractiveSynthTests.cs`.
Design choices later work depends on:
- Global parameters and the LFO advance at engine frames that are
  multiples of 32, after the events due at that frame. Each voice
  updates every 32 frames from its own note start and interpolates its
  amplitude linearly within the block (the first sample gets 1/32 of the
  step), so a note starts on its exact frame.
- A `SetParameter` at frame N sets the target at N; the value starts
  moving at the first global update at or after N, and a voice reads it
  at its next update: measured 0 to 17 frames after N.
- Stealing: with no free slot, the oldest released voice, else the
  oldest voice, fades out linearly over 240 frames (5 ms); the new note
  starts in that slot on the next frame. With eight voices a free slot
  never exists at a steal, so the new note is 5 ms late. With every voice
  fading, the new note replaces the oldest waiting note.
- Resonance 0 to 1 maps to SVF Q 0.707 to 25 (exponential) and to ladder
  feedback 0 to 4.2 (self-oscillation from 0.952). No gain compensation
  on the ladder (its pass band falls by 1 / (1 + k)): a choice for the
  owner's listening check.
- A constant 1e-18 is added to each voice's filter input so filter states
  cannot decay into denormals (M4).
- Default master gain -12 dB, range -96 to 0 dB.
Verified by machine (core assembly, 179 tests):
- Block-size invariance: a 5 s sequence (eight chords, ten overlapping
  notes that force stealing, releases during fades, `AllNotesOff`, filter
  type changes, cutoff, resonance, pulse width, bend, glide, master gain,
  LFO) rendered with host blocks 37, 64 and 1024 is bit-identical to 256.
- Determinism: two renders equal.
- Event timing: a note at frames 1000, 1024 and 4321 gives exact zeros
  before and a non-zero sample at its frame.
- Voice identity: two voices on note 60; `NoteOff` of one puts it in
  release and leaves the other sustaining.
- Stealing: the ninth note takes slot 0 (the oldest); the stolen voice's
  own output (read through a test tap) is exactly 0 at the 240th frame
  and the new note starts the frame after; the largest step during the
  fade was 0.042, against 0.340 in the 960 frames before the steal. With
  notes 5 and 3 released, note 3's voice is taken.
- Stuck notes: eleven notes, `AllNotesOff`, release 0.5 s: the last
  non-zero sample is 500.54 ms after the event; every voice is free.
- Parameters, one test each (`EveryParameterHasATest` checks the list):
  shapes by the second harmonic of saw against square; levels by RMS
  ratio (0.5 within 1 %); semitones and detune by frequency (within
  0.1 % and 0.05 %); pulse width by the mean (2w - 1 within 0.01); noise
  by RMS; filter type by a high-pass cutting a sine a decade below
  cutoff; cutoff, envelope amount, key tracking and filter sustain by a
  sine at the expected cutoff giving -3 dB within 0.1 dB; resonance by
  the gain at cutoff equal to Q within 2 %; attack, decay, release and
  the filter envelope times by when levels are reached; LFO rate within
  1 % by the period of the level it modulates; vibrato depth within 0.05
  semitone; glide by the pitch just after a new note; bend by frequency;
  master gain within 0.01 dB.
- Speed, eight sustained voices (two oscillators, noise, envelopes, LFO),
  ten seconds rendered by the Burst-compiled engine, best of three:
  SVF 72.4 ms (138 x real time, 0.72 % of one core); ladder 335.0 ms
  (29.9 x, 3.35 %).
- Host independence: the Engine assembly does not reference
  `UnityEngine.AudioModule` or the `UnityEngine` facade.
Owner checks open: none.
Deviations:
- The ladder now computes tanh with `LadderFilter.Tanh` (Lambert's
  continued fraction below 1, the exponential form above; largest error
  3.9e-8 over [-12, 12]). With `math.tanh` the ladder voices rendered at
  16 x real time and failed the speed test. This changes the M5 ladder
  primitive after its M5 and M6 measurements; the M5 tests still pass.
- The ADSR re-aims its decay when the sustain level changes during it.
  Without this, a sustain change during the decay (such as a smoothed
  parameter ramping at a note start) jumped at the start of the sustain.
- "A SetParameter at frame N starts its ramp at N": the ramp starts at
  the next 32-frame boundary (§6.1 puts smoothing at the control rate).
Notes for the next milestone: `SubtractiveSynth` lives in native memory;
the host keeps a pointer. `Reset` silences all voices (for the safety
stage). `OfflineRenderer.Render(synth, events, ...)` renders with a
synthesizer the caller set up, for the live-against-offline comparison.

### M10: Unity host (2026-12-12)  Done
Built: `Runtime/Unity/Sonosthesia.Sound.Unity.asmdef` (references Dsp,
Engine, Burst, Input System; the package now depends on
`com.unity.inputsystem` 6.7.0). `SubtractiveSynthGenerator` (§6.7) with
`SubtractiveSynthControl` (creates the engine, initial values, scratch
buffer, answers queries) and `SubtractiveSynthRealtime` (Burst: applies
events in `Update`, renders in `Process` in chunks of at most 1024
frames, then the safety stage, capture and a report per block).
`SynthCapture` (optional native rings: samples, block records, message
delays, arrival margins). `SequenceSynthInput`, `KeyboardSynthInput`.
Scene `Assets/Scenes/SubtractiveSynth.unity` (camera with listener; one
object with the source, generator, sequence input enabled and keyboard
input). Tests: `Tests/PlayMode/` (`Sonosthesia.Sound.PlayTests`:
`LiveSynth.cs` helpers, `SynthHostTests.cs`).
Design choices later work depends on:
- Scheduling: `NoteOn`, `NoteOff`, `AllNotesOff` and `SetParameter` with
  no frame are sent for `EstimatedEngineFrame + latencyFrames` (default
  1056 frames, 22 ms at 48 kHz). The estimate is the engine frame of the
  latest report plus the frames `AudioSettings.dspTime` has advanced
  since that report's `dspTime`. The `...At` methods take an engine
  frame.
- Inspector edits during Play are sent as `SetParameter` (`OnValidate`).
  Initial values go to the engine at creation through
  `SubtractiveSynth.Initialise` (value and target at once, no ramp).
- An audio configuration reset disposes the instance and stops the
  source (M4): the component plays again from
  `AudioSettings.OnAudioConfigurationChanged`. Notes held at the reset
  are lost.
- The safety stage clamps to [-1, 1] and counts clamped samples; a
  non-finite sample zeroes the block, resets the engine and is counted.
Verified by machine:
- Live equals offline: the default sequence (one loop of 4 s plus
  margin, 288 768 frames, 101 events recorded as sent) rendered live with
  host blocks of 256 is bit-identical to the offline render of the same
  events with the same initial values: first difference none, largest
  difference 0. Latency 1056 frames; arrival margin (event frame minus
  engine frame when the event arrived) min 1056, median 5616, max 5792
  frames; no late events; peak 0.117; 0 clamps.
- Five-minute sequence run (`FiveMinuteSequenceRun`, explicit, category
  `M10Long`): 300 s, 56 528 blocks, 48 001 frames per second, dspTime
  gaps 0, audio configuration changes 0; events dropped 0, late 0,
  clamped samples 0, non-finite resets 0; arrival margin min 800, median
  5408 frames over 4744 events; block duration median 18.2 us, p99.9
  179.1 us, max 204.8 us (of 5333 us). `GC.Alloc` samples on the
  synth's audio thread (`Audio/PlatformAudioDeviceThread`, found by its
  `SubtractiveSynthRealtime` marker): 0 over 17 542 Profiler frames, of
  which 17 422 contain the synth; other audio threads 0; elsewhere
  (main thread, test code) 28 265.
- Calling every API method before `Play` and after `Stop` returns -1,
  false or the field value and throws nothing.
Owner checks open: listening to the scene, and playing it from the
computer keyboard (§8).
Deviations:
- The PlayMode tests are Editor tests that enter Play Mode
  (`EnterPlayMode`/`ExitPlayMode`), in an Editor-only assembly, as in M2.
- Default sequence velocities lowered (bass 0.6 to 0.4, chords 0.4 to
  0.25, arpeggio 0.45 to 0.3, cluster 0.35 to 0.2): with the first values
  the live run clamped 19 samples. A tap on the engine showed a true sum
  (eight voices at -4.6 together before the master gain), not a glitch.
- "No managed allocation on the audio path" is measured per thread with
  the Profiler (`GC.Alloc` samples on the thread that runs the synth's
  `Process`), not with the GC counter, which counts every thread.
Notes for the next milestone:
- `EnterPlayMode` and `ExitPlayMode` act only when yielded by the test
  method's own enumerator. Yielded from a nested enumerator they do
  nothing and the test runs in Edit Mode (the first two five-minute runs
  failed this way). `SynthHostTests.SequenceRun` therefore expects Play
  Mode and reports into a `SequenceRunResult` that the test asserts after
  leaving Play Mode.
- `List.Sort` is unstable: events with equal frames must be ordered by an
  explicit key (`SequenceSynthInput` sorts by frame, then off, parameter,
  on).

### M11: MIDI (2026-12-12)  Done
Built: `Packages/manifest.json` gains the scoped registry
`https://registry.npmjs.com` (scope `jp.keijiro`), `jp.keijiro.rtmidi`
2.2.0 (resolved; MIT; Windows, macOS, Linux, Android, iOS plug-ins) and
`com.sonosthesia.sound.midi` in `testables`. New embedded package
`Packages/com.sonosthesia.sound.midi` (MIT, depends on the core and on
RtMidi): `Runtime/Sonosthesia.Sound.Midi.asmdef` with `MidiParser`
(bytes to `MidiMessage`: note on, note off, note on with velocity 0 as
note off, control change, pitch bend; running status; real-time bytes
ignored; system common and SysEx bytes cancel running status),
`MidiSynthMapper` (the mapping of §7 M11 through an `ISynthTarget`) and
the `MidiSynthInput` component. Tests:
`Tests/EditMode/Sonosthesia.Sound.Midi.Tests` (`MidiTests.cs`). The scene
has a `MidiSynthInput` on the synthesizer object.
Design choices later work depends on:
- `MidiSynthInput` opens every input port present at `OnEnable`, one
  `MidiIn` and one parser per port, and polls each with
  `MidiIn.GetMessage` once per frame in `Update`. A message therefore
  waits up to one frame before it is scheduled with the fixed latency of
  §6.3. Ports plugged in later are not seen until the component is
  enabled again.
- CC 7 maps to `maxGainDb + 40 log10(v / 127)` with `maxGainDb` -12 dB,
  0 to -96 dB: a controller that sends full volume on connection cannot
  raise the output above the safe default (§2, rule 7).
- CC 74 maps to `20 * 1000^(v / 127)` Hz; pitch bend to
  `bendRangeSemitones` (default 2) times the bend over 8191 (positive) or
  8192 (negative); CC 1 to `LfoToPitchSemitones` up to
  `modWheelSemitones` (default 1).
- On disable the component sends a note-off for each note it holds (not
  `AllNotesOff`, which would also end keyboard and sequence notes).
Verified by machine:
- `Sonosthesia.Sound.Midi.Tests`: 19 passed. Parser (12 byte
  sequences): note on and off, velocity 0, running status across notes,
  interleaved channels, control change, pitch bend (centre, extremes),
  real-time bytes inside a message, program change and channel pressure
  skipped, SysEx cancelling running status, data bytes without status
  ignored, an incomplete message dropped by a new status. Mapper (fake target): voice identifiers per channel and key,
  repeated note-on releasing the previous voice, bend range, CC 1, 7 and
  74 with an unmapped controller ignored, CC 123 forgetting held notes,
  releasing held notes on disable, the exponential cutoff curve.
- Scene with no device: Play Mode for 10 s; the log has one line,
  "MidiSynthInput: no MIDI input port.", and no errors or exceptions;
  ports opened 0; synthesizer report: 2345 blocks, 4 voices active,
  dropped 0, late 0, clamped 0, resets 0.
Owner checks open: playing from a real MIDI device (§8).
Deviations: none.

### M12: POC 1 measurements and report (2026-12-12)  Done (one target missed, drop-out run shows late events)
Built: `Tests/EditMode/SynthAliasingTests.cs` (aliasing table);
`Tests/PlayMode/SynthMeasurementTests.cs` (`MessageToAudioDelay`,
`LiveNoteMargin`, `LiveBlockDuration`, and `ThirtyMinuteSequenceRun`,
explicit, category `M12Long`). `SynthHostTests.SequenceRun` now also
records main-thread frame times and groups late events. Fixes:
`SubtractiveSynthGenerator.SendStamp` stamps with
`ProfilerUnsafeUtility.Timestamp`, the clock `Process` reads (it used
`Stopwatch.GetTimestamp()`, which ticks at the same rate from another
origin, so the first delay run printed 3.4e9 ms);
`LiveSynth.TicksToMicroseconds` converts with the Profiler's ratio.

| Measurement | Result | Target | Verdict |
| --- | --- | --- | --- |
| Aliasing (b), below 10 kHz | Saw: -79.5, -73.6, -68.1, -61.6, -58.0, -53.7, -53.3 dB at notes 36, 48, 60, 72, 84, 96, 108. Pulse: -79.5, -73.7, -69.1, -61.6, -58.0, -53.7, -59.5 dB | At or below -60 dB up to note 84 | Met to note 72; missed at 84 by 2 dB |
| Aliasing (a), anywhere | Saw: -66.1, -59.9, -54.3, -48.0, -42.4, -36.0, -29.9 dB; pulse: -66.2, -59.9, -54.3, -48.0, -42.6, -38.2, -29.9 dB; the worst component lies between 16.6 and 19.7 kHz at every note | None set | Recorded |
| Timing | Live equals offline, bit-identical, at a fixed latency of 1056 frames (M10) | Live equals offline | Met |
| Message-to-audio delay, 256 frames (also the M7 recommendation) | 500 stamps at 60 fps with the sequence playing: min 9.63, median 21.07, p95 25.76, p99 26.69, max 27.75 ms | Recorded | Recorded |
| Live note margin | 1000 note events sent from the main thread with no frame, one note-on and one note-off per frame: margin min 32, median 288, max 1056 frames; late 0 | None set | The 1056-frame latency holds, with 32 frames to spare |
| CPU, offline (M9) | Eight voices: SVF 0.72 %, ladder 3.35 % of one core | Under 5 % | Met |
| CPU, live block duration (5 s each, 256-frame blocks of 5333 us) | SVF: 0 voices median 3.1 us, max 25.6; 1 voice 7.3, max 23.3; 4 voices 18.4, max 42.4; 8 voices 30.4 (0.57 %), p99 57.2, max 61.4. Ladder: 0 voices 2.7, max 22.2; 1 voice 22.2, max 49.7; 4 voices 78.0, max 107.8; 8 voices 150.4 (2.82 %), p99 194.1, max 233.2 (4.4 %) | Under 5 % | Met |
| Drop-outs, thirty minutes at 256 frames | Two runs. Each: 1800 s, about 337 700 blocks, 48 000 frames per second, dspTime gaps 0, clamped 0, resets 0, events dropped 0, `GC.Alloc` on the synth's thread 0; longest block 546 and 754 us. Late events 108 (first run) and 1276 (second) | No missed blocks, clamps, resets or dropped events | Met for the audio path; late events recorded below |

Late events in the thirty-minute runs. The sequence is scheduled from
the main thread 0.1 s ahead. In the second run the main thread had
99 890 frames, the longest 737 ms, and 163 frames over 100 ms; the late
events came in 156 clusters, and the latest was 28 704 frames (598 ms)
after its time. The longest Profiler collection by the test was 129 ms.
So the late events follow main-thread stalls longer than the sequence's
lookahead, not the audio thread, which kept time throughout. The
five-minute run of M10 had none. The cause of the stalls was not
isolated: the runs were in a headless Editor with the Profiler recording
for 30 minutes. `ThirtyMinuteSequenceRun` still asserts no late events
and so fails; it is explicit and does not run with the suite.

Aliasing method: one voice, filter SVF low-pass at 20 kHz with Q 0.707
(the type's open setting, so the top octave is slightly attenuated),
amplitude envelope at sustain 1, master gain 0 dB, offline; the first
4800 frames are skipped, then `Spectrum.Aliasing` over 65 536 points
(1.37 s, Blackman-Harris) with a guard of 6 bins (M5 explains why not 3).
Verified by machine: all of the above, from the `M12` lines in the
Editor log. At the end of the phase, every non-explicit test passed in
one run (219: core 180, MIDI 19, Probe 15, PlayMode 5) with no errors or
exceptions in the Editor log. Every C# and C++ file written in this phase
starts with `// SPDX-License-Identifier: MIT`; the two Unity template
scripts under `Assets/TutorialInfo/` do not and were left as they came.
Owner checks open: M12, listen for aliasing on high saw notes with the
filter open; plus the M2, M4, M10 and M11 checks (§8).
Deviations:
- The plan asks for the delay at 256 frames and at the size M7
  recommended; M7 recommended 256, so there is one measurement.
- `LiveNoteMargin` is added: the M10 margins came from the sequence,
  which schedules 0.1 s ahead and so says nothing about live input.
- The drop-out run was made twice to measure the main thread after the
  first showed late events.
Notes for the next phase: see the phase summary at the top of §10.
