# Sound Synthesis

A real-time sound synthesis engine for Unity, written from first
principles, in which every parameter is open to continuous control. It
lives in the repository's Unity project, `Unity/` (Unity 6000.7.0f1), in
the packages `com.sonosthesia.sound`, `com.sonosthesia.sound.midi` and
`com.sonosthesia.sound.ui`. Until 2026-12-15 it had a project of its
own, `SoundSynthesis/`; the owner merged it with the other sections'
project so that a later bridge to Control Signals needs no change of
project.

The section is exploratory. It began on 2026-12-11 with research and a
first engine; a playable interface followed the next day.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its parts, and where it is going |
| [Design](Design.md) | What is built, the research on Unity's audio pipeline and on other engines, the architecture, the measurements, the decisions |
| [Demos](Demos.md) | The scenes: what each shows and how to play it |
| [Backlog](Backlog.md) | Candidate work, by priority, and the checks still owed |
| [Phase 3 plan](Phase3-LatencyRobustnessAndPhoneLayout.md) | The phase in progress: its plan, log and hand-over notes |
| [Phase 4 plan](Phase4-FineGrainedControl.md) | The next phase, planned and not started: fine-grained control |
| [Done](Done/) | The plans and logs of phases 1 and 2. A log, not a description of the current state |

Neighbouring sections:
[Control Signals](../ControlSignals/Overview.md) owns signal
acquisition, graph processing and routing.
[XR Interaction](../XRInteraction/Overview.md) owns hands, controllers
and gestures. Sound owns audio-rate DSP, voices, patches and the hosts
that connect them to Unity audio. The intent is that it later takes
control signals through slots and publishes its own state back as a
source. For now, by the owner's decision, the engine has no dependency
on Control Signals, and sound work leaves the other sections' packages
and assets untouched.

## 1. Purpose

Sound that is made in the scene, not played back in it.

A scene in this repository already reacts to music. The aim here is the
other direction: a scene that produces its sound, shaped continuously
by whatever the scene offers: control signal graphs, audio analysis, a
Timeline, hands and controllers in VR, physics contacts, or a MIDI
keyboard.

MIDI is the first test harness, because it is the fastest way to judge
whether a synthesizer is playable. It is not the control model. The
engine's own model is finer: floating-point values, a separate identity
for every voice, timing to the sample, and continuous streams.

## 2. What the section explores

### 2.1 Unity's scriptable audio pipeline as the host

Since Unity 6.3 a Burst-compiled struct can generate audio for an
`AudioSource` on the audio thread, receive data from the main thread
without locks, and be rendered offline in a test. The section asks
whether that is a sound base for an instrument, and measures it: thread
behaviour, allocation, block sizes, latency, and how Burst compares with
C++ on the same kernels.

### 2.2 An engine in layers

- **Primitives**: oscillators, filters, envelopes, an LFO. Unmanaged
  structs that know nothing about Unity audio.
- **Engine**: timed events, a parameter table with smoothing, voices,
  and an instrument built from the primitives.
- **Host**: a thin adapter to Unity's generator API. The same engine
  renders offline in tests, sample for sample.
- **Inputs**: an on-screen keyboard, the computer keyboard, MIDI
  devices, a built-in sequence.
- **Interface**: UI Toolkit controls (knob, piano keyboard, wheel,
  envelope graph, scope, meter, voice lamps) and one panel shown three
  ways: on screen, in world space, and as the Inspector.

### 2.3 Control beyond MIDI

A note is addressed by an identifier, not by its key, so two voices on
the same key are separate. Values are floats. Events carry a time in
sample frames. Parameters are targets that the audio thread ramps
towards, so control at the frame rate is heard as continuous. Each note
carries two expressions of its own, X and Y, which an eight-slot
modulation matrix routes with the other sources; on the on-screen
keyboard they follow a finger dragged from the key it pressed.

### 2.4 A catalogue of primitives, towards instruments

The [Design](Design.md) lists the primitives the engine is meant to
offer, in tiers: generators, filters, modulators, dynamics, nonlinear
stages, delays and reverbs, and more unusual processors. They are a
means: the unit of delivery is an instrument. Later instruments are to
follow the architecture of well-known synthesizers (wavetable and
semi-modular designs) with original code, tables and patches.

### 2.5 A licence position

Most of the best open synthesizers are GPL. The engine core is MIT and
written from papers and permissive sources. GPL code may live only in
extension assemblies that the core never references.

## 3. How the parts fit

```mermaid
flowchart TB
    subgraph Inputs["Inputs (main thread)"]
        OK[On-screen keyboard]
        CK[Computer keyboard]
        MD[MIDI device]
        SQ[Sequence]
    end
    PN[Panel<br/>screen, world space, Inspector]
    GEN[Synth generator component<br/>on an AudioSource]
    subgraph Audio["Audio thread"]
        ENG[Engine: event queue, parameters, 8 voices]
        DSP[Primitives: oscillators, filters, envelopes, effects]
    end
    OUT[AudioSource output]

    OK --> GEN
    CK --> GEN
    MD --> GEN
    SQ --> GEN
    PN -- parameters --> GEN
    GEN -- "timed events, through Unity's pipe" --> ENG
    ENG --> DSP
    ENG --> OUT
    ENG -. "scope, levels, voice states" .-> PN
```

Everything that plays or shapes the synth calls one component. It
stamps each change with a time a little in the future and sends it to
the audio thread, where the engine applies it at that exact sample. What
the engine is doing comes back for the scope, the meter and the voice
lamps.

## 4. What has been found

1. **The pipeline is an adequate host.** A complete synthesizer runs in
   a generator with no allocation on the audio thread, and a live
   performance equals its offline render bit for bit.
2. **Burst C# is fast enough.** Against the same kernels in C++ it is
   level on oscillator and filter voices (1.01), a little behind on a
   nonlinear ladder (1.23), and behind on a delay network (2.13 against
   MSVC, 1.11 against clang). The owner kept Burst.
3. **Latency is the open problem.** Unity delivers messages to the audio
   thread 15 to 27 ms after they are sent, whatever the block size. The
   engine trades that jitter for a fixed 22 ms, so a key press reaches
   the engine 22 to 39 ms later. The target of 20 ms to sound is not
   met; meeting it means input that bypasses Unity's pipe.
4. **Eight voices are cheap.** Under 1 % of a core with the state
   variable filter, under 3 % with the ladder.
5. **The interface carries over.** One UI Toolkit document serves a
   screen panel, a world-space panel and an Inspector.

Nobody has yet listened to any of it critically or played it from a
device: every result above is by machine. The owner's checks are at the
top of the [Backlog](Backlog.md).

## 5. Where it stands

| Phase | Dates | What it added | State |
| --- | --- | --- | --- |
| [1: pipeline probe and subtractive synth](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) | 2026-12-11 to 12 | The measurements of Unity's pipeline, the Burst against C++ comparison, the primitives, the engine, the Unity host, MIDI input | Finished. One target missed (latency) |
| [2: playable interface, presets, effects and modulation](Done/Phase2-PlayableInterfaceAndModulation.md) | 2026-12-12 to 13 | Stage A: parameter metadata and patch storage, the controls, the panel, the Inspector, the play scenes. Stage B: presets. Stage C: stereo, chorus, delay and reverb. Stage D: note expressions and the modulation matrix. Stage E: unison. Stage F: an Android build for touch | Finished. Nothing of it has been played, heard or touched yet; the APK has not been run |
| [3: latency, robustness and a phone layout](Phase3-LatencyRobustnessAndPhoneLayout.md) | From 2026-12-14 | Planned: an Editor that keeps time unfocused, scene builders and tests, the cause of late events, a phone layout for testing multitouch, lower input latency, measurements outside the headless Editor, a limiter, faster steals, notes kept across a reset, aliasing, cheaper voices, a second modulation source | In progress: planned, nothing built |
| [4: fine-grained control](Phase4-FineGrainedControl.md) | Planned on 2026-12-15 | Planned: per-voice offsets and continuous streams in the engine's API, the synth's state published to the scene (voice state, measured levels, timed voice events, band energies), a scraped modal resonator with no note model, scenes driven by a script, a touch surface and scene objects, and a scene menu in the Android build | Planned, nothing built. It starts when phase 3 is finished |

What exists today is one instrument: a subtractive synthesizer with two
oscillators and noise, a state variable or ladder filter, two envelopes,
a global LFO and one per note, glide, eight voices of up to four
detuned unison voices each, stereo output
through chorus, delay and reverb, an eight-slot modulation matrix with
two expressions per note, and 72 parameters, playable from four inputs
and editable from a panel, with six factory patches and user patches
saved as files. It builds for Android as well as running in the Editor.
Phase 3 is planned and not yet started.

## 6. Vision and direction

The destination is a set of instruments that a scene can play with more
nuance than a keyboard allows, and whose inner state the scene can see.

In order:

1. **Play phase 2.** The owner's checks, on the desktop and on an
   Android phone, may still change what follows. Android is a
   development aid for testing multitouch, not a target platform, and
   MIDI is not expected there.
2. **Fix what phase 1 measured and missed**: the input latency, late
   events when the main thread stalls, aliasing in the top octaves, the
   cost of the ladder. This is [phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md),
   with a phone layout and scene builders and tests.
3. **Control that MIDI cannot give**: several voices shaped continuously
   by a script, a pointer or a hand; an instrument with no notes at all,
   such as a resonator scraped at the speed of a hand; the engine's
   state read back by the scene. This is
   [phase 4](Phase4-FineGrainedControl.md), planned to follow phase 3,
   with a script, a touch surface and scene objects as its sources; a
   hand in XR is not part of it.
4. **A wavetable instrument**: imported tables, morphing and warping,
   several oscillators, two filters, breakpoint envelopes.
5. **Instruments described as data**: a compiled DSP graph in the manner
   of the Control Signals executor, authored in Graph Toolkit, without
   losing the speed of hand-written code.
6. **Studies of known architectures**, built on 4 and 5.

Beside that path: the bridge to Control Signals (deferred by the owner),
XR input with a headset, and a first run on a standalone headset, where
Burst's performance and the output latency are both unknown.

## 7. Scope

In scope: the DSP primitives, voices, parameters and modulation, the
event model, the hosts (Unity's scriptable pipeline, offline rendering),
MIDI input as a harness, the interface needed to play and shape an
instrument.

Out of scope for now:

- plugin formats (VST3, CLAP, AU) and DAW integration;
- playback of large sample libraries;
- spatialisation, which stays with `AudioSource` and spatializer
  plugins;
- web builds: the scriptable pipeline does not run there;
- effects on Audio Mixer groups, which Unity does not yet allow from
  script;
- copying any commercial product's wavetables, presets, interface or
  name.

## 8. Rules the owner has set

These hold for every phase. The full list, with dates, is in the
[Design](Design.md) §13.

- The core is MIT; GPL code only in separate extension assemblies.
- The engine takes no dependency on Control Signals, and sound work
  edits and depends on none of the other sections' packages
  (`com.sonosthesia.signals*`, `com.sonosthesia.xas`,
  `com.sonosthesia.procgeo`, `com.sonosthesia.modelimporter`) or their
  assets. Until 2026-12-15 this rule read "leave the `ReactiveGeometry`
  project alone"; the projects are now one (Design §13).
- Write only what a milestone uses.
- Hearing safety comes first: a clamp and a guard in every host, a
  default master gain of -12 dB.
- Phases are implemented by agents from a written plan, and stop for
  the owner at the play checkpoints the plan names.
