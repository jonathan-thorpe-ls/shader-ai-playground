# Sound Synthesis Engine

Preliminary research, technology assessment and proof-of-concept plans for
a real-time sound synthesis engine in Unity.

This area is exploratory. Phase 1 (POC 0 and POC 1, built on 2026-12-11
and 2026-12-12) produced a first engine and its measurements; the facts
below cite it where they come from it. The research was
done on 2026-12-11 against the `ReactiveGeometry` project (Unity
6000.6.9f1). On the same day the owner took the decisions recorded in
[§13](#13-decisions), and a dedicated Unity project, `SoundSynthesis`
(Unity 6000.7.0f1), was created and configured for low-latency audio
([§4.8](#48-the-soundsynthesis-project)). The implementation plan for the
first two proofs of concept is
[Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md);
where it and this document disagree, the plan wins for phase 1. Phase 1 is
built; its results are in that document. The plan for phase 2 (UI Toolkit
keyboard and patch panel, presets, effects, per-note expression with a
modulation matrix, unison) is
[Phase2-PlayableInterfaceAndModulation.md](Phase2-PlayableInterfaceAndModulation.md).
Facts are marked by how they were established:

- **[doc]** read in the Unity 6000.6 manual or scripting reference;
- **[api]** read by reflection from a running Editor (6000.6.9f1, or
  6000.7.0f1 where the text says so);
- **[web]** found in a public source listed in [§14](#14-sources);
- **[memory]** recalled, not re-checked; verify before relying on it;
- **[measure]** unknown until a proof of concept measures it.

Sound sits beside the other areas without owning their contracts.
[Control Signals](../ControlSignals/Overview.md) owns signal acquisition,
graph processing and routing. [XR Interaction](../XRInteraction/Overview.md)
owns hands, controllers and gestures. Sound owns audio-rate DSP, voices,
patches and the hosts that connect them to Unity audio. The intent is that
it later consumes control signals through the slot contract and publishes
its own state back as a control source. For now the engine has no
dependency on Control Signals and the `ReactiveGeometry` project is left
untouched ([§13.1](#131-taken-by-the-owner-on-2026-12-11)).

## Contents

1. [Vision](#1-vision)
2. [Scope](#2-scope)
3. [Findings and recommendation](#3-findings-and-recommendation)
4. [Unity audio pipeline assessment](#4-unity-audio-pipeline-assessment)
5. [Alternatives](#5-alternatives)
6. [Open source references](#6-open-source-references)
7. [Proposed architecture](#7-proposed-architecture)
8. [Primitive catalogue](#8-primitive-catalogue)
9. [Control beyond MIDI](#9-control-beyond-midi)
10. [Proofs of concept](#10-proofs-of-concept)
11. [Later stages](#11-later-stages)
12. [Risks](#12-risks)
13. [Decisions](#13-decisions)
14. [Sources](#14-sources)

## 1. Vision

Build a synthesis engine that produces sound inside Unity in real time,
from first principles, with every parameter open to continuous control.

Sounds are driven by whatever the scene offers: control signal graphs,
audio analysis, Timeline, VR hands and controllers, physics contacts, or a
MIDI keyboard. MIDI is the first test harness because it is the fastest
way to judge whether a synth is playable. It is not the control model. The
engine's own event and parameter model is finer than MIDI: floating-point
values, per-voice addressing, sample-accurate timing and continuous
streams ([§9](#9-control-beyond-midi)).

The engine offers a broad set of primitives (oscillators, noise, filters,
envelopes, dynamics, delay-based and nonlinear effects, reverbs, and more
unusual processors) that compose into instruments. Later stages build
instruments whose architecture follows well-known synthesizers such as
MASSIVE and ABSYNTH.

## 2. Scope

### In scope

- A DSP primitive library that runs on the audio thread without
  allocation, written so that it does not depend on any one audio host.
- Voice management, polyphony, parameter smoothing and a modulation
  matrix.
- A timestamped event and parameter model richer than MIDI.
- Hosts: Unity's scriptable audio pipeline first; offline rendering for
  tests.
- MIDI input for proofs of concept.
- A bridge to Control Signals slots and sources, deferred: nothing in the
  first phases depends on Control Signals
  ([§9.3](#93-control-signals-bridge)).
- Proofs of concept, each with measurable exit criteria.

### Out of scope for the exploratory stage

- A patch editor UI beyond Inspectors.
- Plugin formats (VST3, CLAP, AU) and DAW integration.
- Sample library playback at sampler scale (streaming, multi-gigabyte
  sets).
- Spatialisation. Unity's `AudioSource` and spatializer plugins keep that
  job.
- Web builds. The scriptable audio pipeline does not run there
  ([§4.5](#45-gaps)).
- Copying any commercial product's wavetables, presets, interface or name.

## 3. Findings and recommendation

1. **Unity's scriptable audio pipeline is adequate for the first proofs
   of concept and is the recommended host.** In 6000.6 a Burst-compiled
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
   48 kHz) is too coarse for playing an instrument. The `SoundSynthesis`
   project is on 6.7 with a 256-frame buffer for these reasons.
3. **Write the engine in Burst-compatible C#, not as a native C++
   library.** The deciding factors are iteration speed, a single build for
   every platform, direct use of Unity's job, asset and test tooling, and
   freedom from the licences of the C++ engines worth reusing
   ([§5](#5-alternatives)). The risk is performance and the youth of the
   API. POC 0 measures both, including a like-for-like C++ kernel, before
   more is built.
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

The owner's decisions of 2026-12-11 on licence, Unity version, project
and settings, and the C++ comparison are recorded in
[§13](#13-decisions).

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
| Effects on arbitrary existing audio sources | Met in `SoundSynthesis` (6.7); not in 6000.6 | `EffectInstance`, `IAudioEffect` and `AudioSource.GetEffectInstance` present in 6000.7.0f1 **[doc][api]** |
| Custom effects on Audio Mixer groups | Not met | Only the native audio plugin SDK does this |
| Continuous parameter control from the main thread | Met, block-quantised | Pipe, once per mix cycle **[doc]** |
| Sample-accurate event timing | Met | A sequence rendered live with fixed-latency scheduling is bit-identical to its offline render (phase 1, M10) |
| Low-jitter live MIDI | Partly met | Fixed latency removes the pipe's jitter: live notes sent from the main thread at 1056 frames (22 ms) all arrived on time, the closest 32 frames early (phase 1, M12). MIDI polled once per frame still adds up to one frame of jitter, and the total is above the 20 ms target ([§4.6](#46-latency)) |
| Metering and analysis back to the scene | Met | Pipe from real-time to control **[doc]** |
| Deterministic offline rendering for tests | Met | Manual control context **[doc]**; "can currently only be used for offline usage" |
| Multi-core voice rendering | Only as a root output | Root outputs schedule jobs; generators run inline **[doc]** |
| Layering clips with synthesis | Met | `AudioClip` implements `IAudioGenerator` and nests **[doc]** |
| Desktop, Android, iOS | Not stated per platform | Only Web is excluded on the pages read **[doc]**; Quest build **[measure]** |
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

`ReactiveGeometry` reports 48 000 Hz, stereo, DSP buffer 1024 frames,
4 buffers **[api]** (`ProjectSettings/AudioManager.asset` has
`m_DSPBufferSize: 1024`, Unity's default). `SoundSynthesis` is set to 256.

| DSP buffer | Block duration at 48 kHz | Use |
| --- | --- | --- |
| 1024 (Unity default, "Best performance") | 21.3 ms | Unplayable as an instrument; acceptable for ambient generative sound |
| 512 ("Good latency") | 10.7 ms | Marginal |
| 256 ("Best latency", `SoundSynthesis` setting) | 5.3 ms | Baseline for the POCs |
| 128 | 2.7 ms | Accepted at run time **[api]**; no missed blocks in five minutes under Enhanced, but no lower message delay than 256 (phase 1, M4) |
| 64 | 1.3 ms | As 128 (phase 1, M4) |

Block duration is only one term. The path from a key press to sound is:
input device and driver, the hop to the thread that reads it, the wait for
the next mix cycle, the block itself, the output ring buffer and the
operating system mixer. POC 0 measures the total with a loopback
recording (an owner check, still open). The part up to the audio thread
was measured: 15 to 27 ms from a main-thread send to the block that
applies it (phase 1, M4), and 9.6 to 27.8 ms (median 21.1) with the
POC 1 synthesizer playing (M12). To remove that jitter, POC 1 schedules
live events 1056 frames (22 ms) after the estimated engine frame; all
arrived in time. With MIDI polled once per frame, a key press therefore
reaches the engine 22 to 39 ms before output-path latency, which is not
measured. A provisional target for a playable instrument on desktop is
under 20 ms total with under 3 ms of jitter; POC 1 does not meet it
(phase 1, M12). Standalone VR headsets have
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

### 4.8 The SoundSynthesis project

Created on 2026-12-11 at `SoundSynthesis/` in the repository root, beside
`ReactiveGeometry/`.

| Item | Value |
| --- | --- |
| Unity | 6000.7.0f1 (6.7 LTS, released 2026-12-09), installed through the Hub |
| Template | Universal 3D (`com.unity.template.urp-blank`); not linked to Unity Cloud |
| Packages added | Burst 2.0.0, Collections 6.7.0, Test Framework 1.9.0, Performance Testing 6.7.0, Pipeline 1.1.0 (drives the Editor from the command line). Input System 6.7.0 and URP 17.7.0 come with the template |
| Packages removed | Cinemachine, which the project creation command adds to every 3D project |
| Source control | `SoundSynthesis/.gitignore` added; nothing committed |

6.7 was chosen over the 7000.0 alpha because both list the same audio
types **[doc]** and 6.7 is a supported release. Presence of
`EffectInstance`, `IAudioEffect`, `RealtimeMessageContext`, `SeekMessage`,
`ControlContext.AllocateEffect` and `AudioSource.GetEffectInstance` was
confirmed in the installed Editor **[api]**.

Audio settings, in `ProjectSettings/AudioManager.asset`:

| Setting | Value | Reason |
| --- | --- | --- |
| DSP Buffer Size | Best latency (256 frames) | 5.3 ms blocks. Smaller sizes are requested at run time once POC 0 shows they are stable |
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

Deliberately not set yet:

- **Buffers below 256 as the project default.** POC 0 measures drop-outs
  at 128 and 64 under load first.
- **VSync and target frame rate.** The control part runs once per rendered
  frame, so the frame period adds to control latency (16.7 ms at 60 Hz).
  Raising the frame rate shortens it but loads the machine that also
  renders audio. POC 0 measures both sides before a value is fixed.
- **Classic against Enhanced foundation latency.** Unity makes no latency
  claim for either. POC 0 measures both. Enhanced is in its first release;
  Classic remains one setting away if it misbehaves.

The project has only been opened headless so far. Unity will show its
Editor Software Terms dialog the first time 6000.7.0f1 opens a window.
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
| C. Own C++ engine as a native library | Engine in C++; a Burst generator calls it once per block through `[DllImport]` | Reserve; decided by POC 0 |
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

Decision rule after POC 0: stay with A unless the Burst kernel is slower
than the C++ kernel by more than a factor of 1.5, or the pipeline shows
glitches or defects that a native route would avoid. The factor is
provisional.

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
one could be built, and POC 5 is the first step in that direction.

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
   in the extension assembly. When graph-defined instruments exist
   (POC 5), an extension registers extra operations with the graph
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
| Cmajor | GPL-3.0-or-later or commercial; generated C++ from one's own code is one's own | Active | Language design for DSP graphs; a model for POC 5 |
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
   POC 4.
6. Dattorro and the Signalsmith write-up before the first reverb; CloudSeed
   in C# as a worked example.

## 7. Proposed architecture

Provisional. POC 0 and POC 1 exist to test it.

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

| Assembly (proposed) | Depends on | Holds |
| --- | --- | --- |
| `Sonosthesia.Sound.Dsp` | Burst, Mathematics, Collections | Primitives as unmanaged structs with `Init`, `Reset`, `Process(block)`. No `UnityEngine.Audio`. |
| `Sonosthesia.Sound.Engine` | Dsp | Events, voices, parameter tables, modulation matrix, instruments. |
| `Sonosthesia.Sound.Unity` | Engine, `UnityEngine.Audio` | `IAudioGenerator` components and assets, control and real-time adapters, Inspectors. |
| `Sonosthesia.Sound.Midi` | Unity host, a MIDI package | Device input mapped to engine events. In its own package, `com.sonosthesia.sound.midi`. |
| `Sonosthesia.Sound.Signals` (deferred, not created) | Unity host, `com.sonosthesia.signals` | Slot target and control source. |

The first two layers are the engine. They can be compiled and tested
without an audio device, and they are what would move to another host.

The first three assemblies are the MIT core, in the package
`com.sonosthesia.sound`; the MIDI adapter is MIT too, in a package of its
own so that the core depends on nothing outside Unity. GPL-derived
primitives and instruments live in `Sonosthesia.Sound.Gpl.*` assemblies in
a further package that depends on the core and is never referenced by it
([§6.1](#61-licence-position)). All are embedded packages under
`SoundSynthesis/Packages/` ([§4.8](#48-the-soundsynthesis-project)), and
each is created only when a phase needs it. The Control Signals bridge is
not built for now: the engine takes no dependency on Control Signals, and
how the two projects would share that package stays open
([§13.2](#132-still-open)).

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
  graph-defined instrument ([§11](#11-later-stages)) declares them in
  data.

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
  phase 1 plan did not build it; POC 1 polled MIDI on the main thread.
  Its numbers (phase 1, M12) put most of the measured delay in the
  frame wait and the pipe, which a direct queue would skip. Whether it is
  safe and how much it saves are questions for the next phase.

The event model follows the CLAP plugin standard's process call: a
time-sorted event list per block, note identifiers, and per-note
expression and modulation **[memory]**. CLAP is a specification to learn
from here, not a dependency.

### 7.5 Voices

- A fixed-capacity pool per instrument; no allocation on note-on.
- Allocation policies: oldest, quietest, same-note retrigger; mono modes
  with legato and glide.
- `NoteOn` returns a **voice handle** to the caller. Later events address
  the voice by handle, not by pitch or channel. This is the main departure
  from MIDI ([§9](#9-control-beyond-midi)).
- Stolen voices fade over a few milliseconds to avoid clicks.
- Unison is a voice-level multiplier with detune, pan and phase spread.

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
- **Effect host (POC 2 onwards).** Wraps any Dsp-layer effect as an
  `IAudioEffect` component beside an `AudioSource`. Available because
  `SoundSynthesis` is on 6.7.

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

Recommendation: `jp.keijiro.rtmidi` for POC 1, polled once per frame, with
a small parser of raw messages in the `Sound.Midi` adapter. It has no
dependencies to resolve and gives raw bytes, which is all the adapter
needs. Minis is the fallback if the RtMidi wrapper proves unusable on 6.7.
POC 1 (phase 1, M11) installed `jp.keijiro.rtmidi` 2.2.0 from the npm
scoped registry; it resolved on 6000.7.0f1 with no other package, and
`com.sonosthesia.sound.midi` polls it once per frame. Minis was not
needed. MIDI on a standalone
Quest is unverified and is not needed for the POCs; VR scenes use the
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

Tiers: **P1** needed by POC 1, **P2** by POC 2 to 4, **P3** later. The
reference column names where the algorithm is described. Entries are from
memory of the literature and are checked when each primitive is
implemented.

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
| Supersaw and unison stacks | P2 | Detuned stack with high-pass (Szabo, "How to Emulate the Super Saw") |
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
| Macro controls | P2 | One source fanned out to several destinations |
| Key, velocity, per-voice expression sources | P1 | |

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
| Delay: stereo, ping-pong, tempo-synced, filtered feedback | P2 | |
| Chorus, flanger, ensemble, vibrato | P2 | Modulated fractional delays |
| Phaser | P2 | All-pass cascade with feedback |
| Tremolo, auto-pan, rotary | P3 | |
| Algorithmic reverb, plate | P2 | Dattorro, "Effect Design, Part 1" |
| Algorithmic reverb, feedback delay network | P2 | Jot; Signalsmith's reverb design write-up |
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

### 9.3 Control Signals bridge

**Deferred (owner, 2026-12-11).** The engine has no dependency on Control
Signals for now, and nothing below is built or scheduled. The engine's
event and parameter API ([§9.2](#92-what-the-engine-offers-instead)) is
the only control surface until the owner reopens this. The design is kept
here because it shows that API is enough to carry the bridge later.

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

## 10. Proofs of concept

Each POC ends with a short results section appended to its own phase
document in this folder, in the style of the other areas. POC 0 and POC 1
are planned in detail, as milestones with machine-checkable acceptance,
in [Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md).
That plan narrows a few points below (a hard output clamp where this
document says limiter, the default Inspector, MIDI through the RtMidi
package); it is the reference for implementation.

Phase 2 does not follow the POC boundaries below. Its plan,
[Phase2-PlayableInterfaceAndModulation.md](Phase2-PlayableInterfaceAndModulation.md),
puts a playable UI first, then takes presets, effects, the modulation
matrix and unison from POC 2 and per-note continuous control from POC 3.
It leaves out POC 2's shaper, compressor, limiter and vectorised voices,
and POC 3's instrument without a note model.

### POC 0: pipeline probe

**Question:** is the scriptable audio pipeline a sound base, and how does
Burst C# compare with C++ for this work?

**Build:**

- a sine generator component on an `AudioSource`, following Unity's own
  example, with a frequency message;
- the same real-time struct rendered under a manual control context in an
  EditMode test;
- the C++ comparison described below.

**C++ comparison (owner decision, 2026-12-11: included).** The same
kernels are written twice, in Burst C# and in C++, and timed the same way.

| Aspect | Protocol |
| --- | --- |
| Kernels | K1: 64 voices of PolyBLEP saw into a trapezoidal SVF (branch-light, vectorisable). K2: 16 voices of a nonlinear four-pole ladder with `tanh` per stage (transcendental-heavy). K3: an eight-line feedback delay network reverb (memory-bound). |
| Variants | Each kernel scalar and four-wide (`float4` in C#, SSE intrinsics in C++), so the comparison separates code generation from vectorisation. |
| C++ build | MSVC from the Visual Studio 2026 installation already on the development machine (toolset 14.52; Build Tools 2022 also present). `/O2 /arch:AVX2`, once with `/fp:precise` and once with `/fp:fast`. A second build with clang-cl if it is installed, because Burst is LLVM-based and MSVC is not. |
| Burst build | `FloatMode.Default` and `FloatMode.Fast`, safety checks off, same instruction set (AVX2). |
| Call path | Both are called once per block: the C# kernel inline, the C++ kernel through a Burst `[DllImport]`. Timed in three places: an offline loop (pure throughput), a manual control context, and the live generator on the audio thread. |
| Metric | Nanoseconds per voice per sample, median and 99th percentile over at least ten seconds of audio; the call overhead of the native boundary per block, measured with an empty kernel. |
| Correctness | Outputs compared sample by sample under precise float modes, within a stated tolerance under fast ones. A kernel that is fast and wrong does not count. |
| Where the code lives | `Native/` beside the Unity project for the C++ sources and build script; the built DLL under `Assets/Plugins/x86_64`. Both are POC material and are not part of the core package. |

The result is a table in the POC 0 phase document and one of three
outcomes: stay with Burst throughout; Burst with named kernels moved to
native code; or reopen the choice.

**Measure and record:**

| Item | Method |
| --- | --- |
| Is `Process` Burst-compiled in Editor and player | Burst Inspector; stack in the profiler |
| Thread and block size seen by `Process` | Counters sent back through the pipe |
| Unit of `RealtimeContext.dspTime` | Compare successive values with frame counts |
| Pipe capacity and behaviour when full | Send increasing event counts per frame |
| Managed allocation on the audio path | Profiler, ten-minute run |
| Control-to-sound latency and jitter at 1024, 512, 256, 128 and 64 frames | Loopback recording of a click and the resulting tone |
| The same under the Classic and the Enhanced audio foundation | Switch the project setting; repeat the loopback recording |
| Effect of frame rate on control latency | VSync on at 60 Hz against an uncapped or 240 Hz target |
| Drop-outs at 256, 128 and 64 under load | Ten-minute runs with a synthetic main-thread and GPU load in the scene; count underruns |
| Denormal behaviour | Decaying recursive filter; watch block time |
| `ChannelBuffer` indexer cost | Indexer loop against scratch buffer plus copy |
| Behaviour on device change, domain reload, Edit Mode, pause | Manual checks |
| Burst against C++ kernel throughput | Voices per millisecond of block time, both builds |
| Android (Quest) build runs | One device build, if a headset is at hand |

**Exit criteria:** no managed allocation; no drop-out in ten minutes at 256
frames on the development machine; Burst kernel within a factor of 1.5 of
the C++ kernel; offline render matches the real-time render sample for
sample. A failure on any of these reopens [§5](#5-alternatives).

### POC 1: subtractive synth played from MIDI

**Question:** can the proposed layers produce a playable, clean
instrument?

**Build:** two virtual-analogue oscillators and noise, a mixer, one SVF
and one ladder filter, two ADSRs, one LFO, glide, eight voices with
stealing, parameter smoothing, the event queue with block splitting, MIDI
input from a hardware or virtual keyboard, and an Inspector.

**Exit criteria:**

- playable from a keyboard with total latency and jitter inside the
  targets of [§4.6](#46-latency);
- no clicks on note-on, note-off, voice steal or parameter sweeps;
- aliasing measured and recorded for saw and pulse across the keyboard;
  provisional target: no non-harmonic component above -60 dB relative to
  the fundamental for notes up to 1 kHz;
- envelope and event timing correct to the sample in offline tests;
- eight voices cost under 5 % of one core at 48 kHz on the development
  machine (provisional).

**Result (phase 1, 2026-12-12), by machine; the listening and playing
checks are the owner's and still open:**

- latency: not met. A key press reaches the engine 22 to 39 ms later
  (fixed latency 22 ms plus up to one frame of polling), before the output
  path; jitter from the pipe is removed, polling jitter is not;
- clicks: steals fade over 5 ms (largest step 0.042 against 0.340 before
  the steal), parameters are smoothed; whether anything is audible is an
  owner check;
- aliasing: measured for saw and pulse at notes 36 to 108. No
  non-harmonic component above -60 dB below 10 kHz up to note 72
  (523 Hz); -58 dB at note 84 (1047 Hz). Over the whole band, components
  near 19 kHz reach -48 dB at note 72;
- timing: sample-accurate offline, and a live render equals the offline
  one bit for bit;
- cost: eight voices at a live median of 0.57 % (SVF) and 2.82 % (ladder)
  of one core; the longest ladder block 4.4 %.

The phase 1 log lists what POC 2 should reconsider first.

### POC 2: modulation, unison and effects

**Question:** does the parameter and modulation design scale, and can the
effect primitives reach usable quality?

**Build:** the modulation matrix, macros, unison, SIMD voice groups, an
insert and master effect chain (shaper with anti-aliasing, chorus, delay,
one plate and one FDN reverb, compressor, limiter), and patch
serialisation as a `ScriptableObject`.

**Exit criteria:** thirty-two voices with unison of four inside a stated
CPU budget; reverb tails free of metallic ringing by ear and free of
denormal slow-down; patches round-trip through serialisation with
identical offline renders.

### POC 3: fine-grained control

**Question:** does the engine deliver control that MIDI cannot, from the
sources this repository cares about?

**Build:** per-voice parameters and continuous streams in the engine API;
a scene where a script-driven source and a pointer or XR hand shape
several voices continuously; one instrument with no note model, for
example a bowed or scraped resonator whose excitation follows hand speed;
the synth's internal state (voice levels, envelope stages) read back on
the control side. The Control Signals bridge of
[§9.3](#93-control-signals-bridge) is added here only if the owner has
reopened it by then; the POC does not depend on it.

**Exit criteria:** per-voice continuous control of at least three
parameters on several simultaneous voices; no zipper noise at 60 Hz
control; events with time offsets land on the intended sample in offline
tests. If the bridge is in scope: the same scene runs from an XAS Timeline
with no code change in the synth.

### POC 4: wavetable instrument

**Question:** can the engine carry a modern wavetable architecture?

**Build:** wavetable import with mip levels, morph position and warp
modes, three wavetable oscillators and a modulation oscillator (ring,
phase and position modulation), two filters with serial-to-parallel
blend, a feedback path, and breakpoint envelopes with loop points.

**Exit criteria:** wavetable sweeps free of audible aliasing and stepping;
a set of self-made patches covering bass, lead, pad and motion sounds; a
CPU figure per voice.

### POC 5: graph-defined instrument

**Question:** can instruments be described as data without losing the
performance of hand-written ones?

**Build:** a compiled DSP graph format (operation list over block
buffers, in the manner of the Control Signals executor), a small
operation set drawn from the Dsp layer, and Graph Toolkit authoring.

**Exit criteria:** a graph-defined copy of the POC 1 synth within a factor
of 1.5 of the hand-written version's CPU cost and identical in offline
render within tolerance.

### Order and dependencies

```mermaid
flowchart LR
    P0["POC 0<br/>pipeline probe"] --> P1["POC 1<br/>subtractive + MIDI"]
    P1 --> P2["POC 2<br/>modulation + effects"]
    P1 --> P3["POC 3<br/>fine-grained control"]
    P2 --> P4["POC 4<br/>wavetable"]
    P2 --> P5["POC 5<br/>graph-defined"]
    P4 --> M["MASSIVE-style study"]
    P5 --> A["ABSYNTH-style study"]
```

POC 0 is a gate. POC 3 depends only on POC 1 and can run alongside POC 2.

## 11. Later stages

### 11.1 Instruments modelled on known synthesizers

"Emulation" here means reproducing an architecture and its sonic range
with original code, original wavetables and original presets. Product
names stay out of shipped code, assets and interfaces. The summaries below
are from memory of the products' manuals and are to be checked against the
manuals when each study is planned.

**MASSIVE (Native Instruments, 2007) [memory]**

| Block | What the engine needs |
| --- | --- |
| Three wavetable oscillators with position and an intensity control whose meaning depends on a mode (spectrum, bend, formant) | Wavetable oscillator with warp modes (POC 4) |
| Modulation oscillator: ring, phase, position modulation and filter FM | Audio-rate modulation destinations |
| Noise source and a feedback path from after the filters | Noise primitives; per-sample or one-block feedback |
| Two multi-mode filters with a serial-to-parallel blend, including comb and aggressive nonlinear types | Dual filter routing; ladder, comb and nonlinear filters |
| Two insert effects whose position in the signal path is selectable | Flexible routing points |
| Two master effects and an EQ | Effect chain (POC 2) |
| Four envelopes; four slots that are LFO, pattern or step modulators | Breakpoint envelopes, step sequencers |
| Eight macro controls; drag-and-drop routing with a sidechain modulator | Modulation matrix with a scaling source |

**ABSYNTH (Native Instruments, from 2000; version 6 released December
2025 [web]) [memory]**

| Block | What the engine needs |
| --- | --- |
| Semi-modular patch: three channels, each an oscillator followed by two module slots, then a master channel with three slots | Graph-defined instrument (POC 5) |
| Oscillator modes: single, double, FM, ring modulation, fractalize, sync granular, sample, granular, audio input | Several generator primitives behind one slot |
| Slot modules: filters, modulators (ring modulation, frequency shift), waveshapers | Dsp-layer primitives as graph operations |
| Drawable waves and spectra, wave morphing | Wavetable tooling |
| Envelopes with up to 68 breakpoints, looping, tempo sync and per-breakpoint modulation | The breakpoint envelope, fully featured |
| Effects: Pipe, Multicomb, Multitap, Echoes, Resonators, Aetherizer | Waveguide, comb-bank, resonator and granular processors ([§8.7](#87-exotic-processors-to-be-planned)) |
| Microtuning; surround output | Tuning tables; multichannel generators |

### 11.2 Other directions

- Scriptable Audio Mixer effects, when Unity ships them ("coming later"
  **[web]**).
- A root output host for a global bus and multi-core rendering.
- Timeline integration: clips that carry events and parameter curves, with
  deterministic scrubbing.
- A patch editor.
- Offline bounce of a performance to a file.
- Physical models driven by Reactive Geometry simulation state.

## 12. Risks

| Risk | Effect | Mitigation |
| --- | --- | --- |
| The scriptable pipeline changes between Unity versions | Rework of the host on upgrade | Host is a thin adapter; engine has no Unity audio types |
| Burst throughput falls short of C++ | Lower polyphony, most of all on standalone VR | Measured in POC 0; kernels can move behind a native call |
| Audio drop-outs under frame load at small buffers | Unusable as an instrument | Measured in POC 0; buffer size per platform |
| 6000.7.0f1 is the first 6.7 release and the Enhanced audio foundation is new | Defects in the output layer or the effect API | Classic foundation is one setting away; the POCs need only generators |
| GPL code leaks from an extension into the core | Core can no longer be distributed permissively | One-way assembly references checked by a test; origin recorded per file ([§6.1](#61-licence-position)) |
| Main-thread jitter on live input | Loose timing | Fixed-latency scheduling; direct queue test |
| Core code written too close to a GPL reference | Core forced to GPL | Core primitives are written from papers and permissive sources; record the source of every algorithm |
| DSP quality takes longer than expected (aliasing, filter stability, reverb colour) | Slow progress per primitive | Tiers; measured targets; start from published designs |
| Scope growth across the catalogue | No instrument finished | POC gates; an instrument is the unit of delivery, not a primitive |
| Hearing safety during development (feedback paths, unstable filters) | Loud output in headphones or a headset | Hard output clamp and non-finite guard in every host from POC 0, default master gain -12 dB; a limiter follows with the effects of POC 2 |

## 13. Decisions

### 13.1 Taken by the owner on 2026-12-11

| Question | Decision | Effect |
| --- | --- | --- |
| Licence of the engine | A permissive core; GPL code only in separate extension assemblies | [§6.1](#61-licence-position): one-way references, a core that is complete alone, SPDX and origin in every file |
| Unity version | Install the latest Unity as needed; beta acceptable | 6000.7.0f1 (6.7 LTS) installed; scriptable effects, real-time messages and the Enhanced audio foundation are available ([§4.8](#48-the-soundsynthesis-project)) |
| Where the code lives | A new Unity project in this repository, for this work only | `SoundSynthesis/` created; engine packages will be embedded under `SoundSynthesis/Packages/` |
| Audio settings | Set whatever gives the most responsive and smooth real-time interaction | 256-frame buffer, Enhanced foundation, explicit 48 kHz stereo, output suspension off; smaller buffers and frame-rate settings wait for POC 0 measurements ([§4.8](#48-the-soundsynthesis-project)) |
| C++ comparison | Include it in the POC | Protocol in [POC 0](#poc-0-pipeline-probe); MSVC is already installed |
| Which permissive licence | MIT | Every core source file starts with `// SPDX-License-Identifier: MIT`; `LICENSE.md` in each package ([§6.1](#61-licence-position)) |
| Control Signals | No dependency for now | The bridge of [§9.3](#93-control-signals-bridge) is deferred; `Sonosthesia.Sound.Signals` is not created; POC 3 is reworded to stand without it |
| `ReactiveGeometry` | Leave the project alone | No file under `ReactiveGeometry/` is edited, moved or depended on, and its Editor is not driven by sound work |
| How much to build | Write only what is needed | An assembly, type or parameter exists only when a milestone uses it; no scaffolding for later phases |
| Implementation | By other agents, from a written plan | [Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md) |

### 13.2 Still open

1. **Target platforms and their order.** Windows desktop first is assumed;
   standalone VR second. The Android module is not installed for
   6000.7.0f1.
2. **MIDI package.** `jp.keijiro.rtmidi` is in use since phase 1, M11
   ([§7.8](#78-midi-input)); it works with no device attached. Playing
   from a real device is still an owner check, and the owner may prefer
   another package.
3. **Whether and how a Control Signals bridge is added.** Deferred by the
   owner. If reopened: `com.sonosthesia.signals` lives in
   `ReactiveGeometry/Packages/` and targets Unity 6000.6, so the bridge
   would either reference it from `SoundSynthesis` by relative file path
   or be its own small package that `ReactiveGeometry` consumes together
   with the core. Either touches the rule to leave `ReactiveGeometry`
   alone, so it needs the owner's word first.
4. **Project default below 256 frames, the frame-rate policy, and Classic
   against Enhanced foundation.** After POC 0; the phase 1 plan ends POC 0
   with a recommendation and leaves the choice to the owner.
5. **Accepting the Editor Software Terms for 6000.7.0f1.** Only the owner
   can. Until then the Editor runs headless, which is enough for the
   machine checks but not for listening.

### 13.3 Taken by the owner on 2026-12-12, for phase 2

Recorded in full in the phase 2 plan, §2. In short:

| Question | Decision |
| --- | --- |
| Burst against C++ after POC 0 | Keep Burst C#, accepting the gap on the reverb kernel (phase 1 plan, §10) |
| Phase 2 scope | A UI Toolkit keyboard and patch panel first; then presets, basic effects, modulation matrix and unison. The input latency rework and serious performance testing wait |
| Envelope editing | A custom ADSR graph element; Unity's curve editor is Editor-only |
| UI contexts | Screen panel, world-space panel and Editor Inspector from the same controls; XR with a headset later |
| Note model | Note instances are independent, including the same key twice; per-note X and Y are modulation sources routed by the patch |
| Modulation routing | A slot table |
| UI checking by agents | A windowed Editor with screenshots |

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
