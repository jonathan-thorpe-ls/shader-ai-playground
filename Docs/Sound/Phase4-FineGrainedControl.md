# Sound - Phase 4: Fine-Grained Control

Implementation plan for the fourth phase of the sound synthesis engine:
control that MIDI cannot give. Per-voice parameters and continuous
streams in the engine's API, the synth's state published to the scene,
three scenes that use both directions, and one instrument with no note
model: a scraped modal resonator.

**Status: planned on 2026-12-15. Nothing is built. It starts when
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) is finished
(§2.1): phase 3 is in progress, with M0 to M6 done and M7 to M17 not
built.**

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md): §2.3 to §2.6 (events, the render loop,
  voices), §2.11 (modulation and note expressions), §7.3 and §7.4
  (parameters, events and timing), §9 (control beyond MIDI), §11 (known
  limitations).
- [Phase3-LatencyRobustnessAndPhoneLayout.md](Phase3-LatencyRobustnessAndPhoneLayout.md):
  §3 (rules), §5 (its design), §9 (its log). Phase 4 is written against
  the engine as phase 3 is expected to leave it; §4.2 below lists each
  expectation and what to do if it does not hold.
- [Done/Phase2-PlayableInterfaceAndModulation.md](Done/Phase2-PlayableInterfaceAndModulation.md):
  §3 (rules), §5 (UI Toolkit facts), §11 ("Driving the windowed Editor:
  commands that worked").
- [Demos.md](Demos.md) and [Backlog.md](Backlog.md).
- The repository's `AGENTS.md`, "Documentation structure". This phase
  follows it: §3, rule 9 below, says what to update and when.

Where this document and an earlier one disagree, this document wins for
phase 4, and the disagreement goes in the implementation log.

## Contents

1. [What phase 4 delivers](#1-what-phase-4-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 4 delivers

The question, from the [Backlog](Backlog.md) item "Fine-grained
control": does the engine deliver control that MIDI cannot? Phase 2,
stage D built two expressions per note and the modulation matrix. This
phase builds the rest of that item.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline after phase 3, and this plan corrected against the code. The measuring tools: a zipper measure, the event capacity of the path to the audio thread, the jitter of frame intervals. The numbers before any change | M0, M1 |
| B | Control in the engine: ramp events for global parameters; per-voice offsets on the ten modulation destinations; streams and time offsets in the generator's API | M2 to M4 |
| C | State published to the scene: voice state per frame, the measured level of each voice, timed voice events, band energies; one component that a scene reads | M5 to M7 |
| D | Two scenes on the subtractive synth. `VoiceSwarm`: a script moves six voices, objects in the scene carry them and follow the synth's state. `TouchSurface`: a pad on which every pointer is a voice | M8 to M10 |
| E | The resonator: a modal bank and a scraping exciter as primitives, the instrument, its host, patches and panel; the resonator on the touch surface; `ScrapeTable`, a scene of objects that scrape and strike it | M11 to M15 |
| F | One Android build holding every play scene, with a menu to move between them; the phase report | M16, M17 |

**Done when** (the Backlog item's own criteria, made testable):

1. At least three parameters are under continuous per-voice control on
   several voices at once: six voices, each with pitch, cutoff, level
   and pan streamed every frame, each voice independent of the others
   (M4, offline and live; `VoiceSwarm` and `TouchSurface` show it).
2. No zipper noise at 60 Hz control: the zipper measure of §5.1 meets
   its targets for streams sent every 800 frames, with and without
   jitter (M1 fixes the targets; M2, M3, M12 measure), and the owner
   hears none (§7).
3. Events with time offsets land on the intended sample offline: note
   starts, note ends and strikes at their exact frame; parameter and
   per-voice targets at the first control boundary at or after their
   frame, the same offline and live (D3; M3, M4, M12).

Not in phase 4, and not to be started: an XR hand or any XR package
(the owner did not choose it; no interface is prepared for it either);
a bowed string waveguide, or friction feedback (stick and slip) on the
modal bank; absolute per-voice values for every parameter; more note
expressions; offsets on global parameters that leave the patch
untouched; MPE; audio-rate modulation sources; wavetables;
graph-defined instruments; new effects; MIDI or computer-keyboard input
for the resonator; an Inspector panel for the resonator; any bridge to
Control Signals; any GPL extension; `SampleScene.unity` (its fate is
the owner's decision).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-15

Answered from option questions before this plan was written. They are
not open to reinterpretation.

| Question | Decision |
| --- | --- |
| Phase 3 | **Not closed.** Its plan stays at the section root and phase 3 goes on from its M7. Phase 4 is a plan that starts after phase 3 finishes |
| How a script addresses one voice | **Per-voice offsets** on the ten existing modulation destinations (pitch, oscillator 2 pitch, pulse width, three levels, cutoff, resonance, level, pan), in real units (semitones, octaves), added to the modulation matrix's sums. Not more note expressions, and not an absolute value per voice for every parameter |
| The instrument with no note model | **A scraped modal resonator**: a bank of tuned resonators excited by friction noise whose level and brightness follow hand speed and pressure; the position chooses which modes ring. Not a bowed string waveguide |
| What drives the voices in the demo scenes | **A script-driven source**, **a touch surface** (each pointer or finger is a voice) and **scene objects** (their position and speed drive voices; their size and colour follow the synth's published state). No XR hand |
| What state is published | **All four**: voice state per frame (identifier, envelope stage and level, pitch after modulation, pan, cutoff); the measured level of each voice's output; timed voice events (started, released, ended, stolen, each with its engine frame); band energies (about eight bands). Read through a small C# API in `SoundSynthesis`, with no Control Signals dependency |
| How the new scenes reach the phone | **One APK with a scene switcher**: the existing build gains the new scenes and a small menu to move between them. `SynthPlay` stays the first scene |

Earlier decisions that bind this phase: Android is a development aid
for multitouch, with no MIDI, and a shortcut for an Android-only issue
needs the owner's word first (2026-12-14); no latch mode for the mouse
(2026-12-12); documents are updated in each milestone (2026-12-14); the
rules of [Overview](Overview.md) §8.

### 2.2 Proposed by the planner; to be confirmed by the owner

These are the defaults the plan is written with. If the owner changes
one, correct this table and the sections it points to, and note the
change in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | When phase 4 starts | After phase 3's M17. If the owner starts it earlier, M0 lists which expectations of §4.2 fail and the plan is corrected before M1 | §4.2 |
| D2 | The ramp of a stream | A streamed target ramps linearly over the time since that stream's previous send (16.7 ms at 60 Hz), at least one control block and at most 50 ms. So a stream is heard one send interval late, on top of the scheduling margin. No extrapolation | §5.3 |
| D3 | What "lands on the intended sample" means | Note starts, note ends and strikes apply at their exact frame. A parameter target or a per-voice offset begins its ramp at the first control boundary at or after its frame (at most 31 frames, 0.65 ms, later), the same offline and live. Cutting a voice's control block at every event would move work into the per-sample path for a difference nobody can hear | §5.2 |
| D4 | Units and ranges of the per-voice offsets | The table of §5.2: semitones, octaves and the parameters' own units; an offset of 0 changes nothing | §5.2 |
| D5 | The life of a voice's offsets | Zero when the voice starts; they go on applying through its release; an event for a voice that is not there is ignored and counted. Offsets sent to a note that waits for a slot are kept, as expressions are | §5.2 |
| D6 | A global stream | `StreamParameter` is the parameter itself moving: the knob follows, the patch is written and the preset shows as modified, exactly as `SetParameter` does. Only the ramp differs | §5.3 |
| D7 | The zipper measure and its targets | Two numbers per test signal (the residual against a reference sent every control block, and the level of the 60 Hz sidebands), with starting targets that M1 fixes from the baseline. The machine reports the measure; "no zipper noise" is the owner's judgement by ear | §5.1 |
| D8 | The voice state | `VoiceState` gains the sounding pitch, the final cutoff, the pan, the velocity, the start frame and the measured peak (the note's own signal before pan and effects, per host block) | §5.4 |
| D9 | Timed voice events | Started, Released, Ended and Stolen, with their engine frame, in a ring of 256 that each reader follows with its own cursor; a reader that falls behind loses the oldest, and that is counted | §5.4 |
| D10 | Band energies | Eight octave bands, 63 Hz to 8 kHz, on what is heard (the mid signal after the safety stage), mean square per host block, computed only while a reader asks for them | §5.4 |
| D11 | The resonator | Up to 32 modes (default 24), four contacts, three body shapes that morph (string, bar, plate), twelve parameters, the existing reverb as its only effect, and strikes (a pulse at an exact frame) beside scraping | §5.6 |
| D12 | The resonator's host | A base class shared with the subtractive generator, and a second pair of concrete control and real-time structs that share static helpers. No generic instrument interface in the engine | §5.6 |
| D13 | The touch surface's mapping | Synth: x is pitch (the pad's width is two octaves, the start snapped to a semitone, then continuous), y is cutoff (±3 octaves), speed is level, x is also pan. Resonator: x is the position, speed the scraping speed, y the pressure, a short tap a strike. Every range is a field | §5.5, §5.7 |
| D14 | Where demo code lives | Scripts that only a scene uses go in `Unity/Assets/Scenes/Sound/Demos`, beside the sound scenes (the project is shared with the other sections since 2026-12-15, and its scenes are sorted by section under `Assets/Scenes`), in an assembly of their own (`Sonosthesia.Sound.Demos`) that tests can reference. What a scene of the owner's would reuse (the API, `SynthState`, the pad control, the pad's bindings, the scene menu) goes in the packages | §5.5 |
| D15 | The scene menu | A Scenes button in each play scene's band or header opens a full-screen list. Build Settings hold `SynthPlay` first, then `TouchSurface`, `VoiceSwarm`, `ScrapeTable`; `SampleScene` stays in the list, last, and in no build | §5.8 |
| D16 | Golden renders | Bit-identical in every milestone: a synth that receives no ramp event and no per-voice offset does the arithmetic it did before. No hash is recorded again in this phase | §3 |
| D17 | Checkpoints | Hand-over notes at M4, M10, M15 and M16, and the work goes on, as in phases 2 and 3 | §8 |
| D18 | Long runs | No thirty-minute run. Runs of up to five minutes where a milestone asks | §3 |

## 3. Rules

The rules of phases 1 to 3 still apply (phase 1 §2, phase 2 §3, phase 3
§3): work only on the sound packages and assets of `Unity/` and on
`Docs/Sound/`; leave the other sections' packages and assets alone
(the projects were merged on 2026-12-15, Design §13.7); no dependency on
Control Signals; write only what a milestone needs; MIT with an SPDX
line and an origin comment in every source file, no GPL source
followed; real-time code rules (no allocation, lock, log or exception
on the audio thread); `Dsp` and `Engine` never use `UnityEngine.Audio`;
hearing safety; do not accept licences or install software; do not
commit or push unless asked; controls do not know the engine; model and
element separate; an agent cannot see or hear; the owner's Editor;
numbers in text in the invariant culture; new parameters and new event
kinds are appended, never inserted; scenes are made by their builders;
threads other than the main and audio threads call no `UnityEngine`
API.

Added for phase 4:

1. **Phase 3 first** (owner, §2.1). Do not start M1 while phase 3 has a
   milestone open, unless the owner says so; then follow D1.
2. **Golden renders stay bit-identical** in every milestone (D16), and
   so do block-size invariance and live-equals-offline. Each engine
   milestone shows the golden test passing before and after its change.
   If a change seems to need a new hash, stop and ask the owner.
3. **A subtractive voice that nobody addresses costs nothing new.** With
   no ramp event, no per-voice offset and no reader of band energies,
   the block cost of eight ladder notes is within run-to-run variation
   of the figure M0 records. Each of M2, M3, M5, M6 and M7 measures it.
4. **A zipper result is a number with its conditions**: the test signal,
   the control rate, how the sends were timed (every 800 frames; a
   recorded jitter sequence; live), the reference, and the engine
   commit. The log never says "no zipper noise"; it gives the measure
   and leaves the word to the owner (D7).
5. **Live measurements need a machine that is unlocked and in use**
   until Backlog item 16 is settled: check `Get-Process LogonUI` before
   and after each live run and log it (phase 3 log, M6). A live result
   from a locked machine is not a result.
6. **The main thread never writes the monitor.** Readers keep their own
   cursors. Analysis that costs audio-thread time (band energies) is
   off until a reader asks, and is asked for through a message, not by
   writing shared memory.
7. **Sources for the DSP are papers and permissively licensed code.**
   Each new primitive's file names its source. References marked
   **[memory]** in §5.6 were not checked by the planner: read them, or
   derive the algorithm, before relying on them.
8. **The resonator is loud by nature.** High-Q modes sum; a test proves
   the output bounded at the extreme settings before the resonator is
   first heard live (M12), and its master gain defaults to -12 dB.
9. **Documents are part of each milestone**, as in phase 3 (its rule
   9). Each milestone has a **Docs** line. `Design.md` and `Demos.md`
   are brought up to date when a milestone is built; `Backlog.md` takes
   what a milestone leaves open, with source "P4" and the milestone;
   `Overview.md` changes at M0 and M17, or when a finding of its §4
   changes. This plan holds the plan, the log and the hand-over notes.
10. **Android** as phase 3's rule 10: a development aid; no MIDI; a
    shortcut for an Android-only issue is proposed to the owner and
    waits for their word.

## 4. Environment and starting point

### 4.1 Environment

As phase 3 §4. Unity 6000.7.0f1; 48 kHz stereo, a 256-frame buffer, the
Enhanced foundation; an i7-11800H on Windows 11; no `python`, `node` is
available; a headless Editor runs Play Mode and the live tests, a
windowed one is needed for captures and stays usable without focus
(phase 3, M1). The commands that drive the Editor are in the logs of
phases 1 to 3.

### 4.2 What phase 3 is expected to leave

This plan was written on 2026-12-15 against commit `ecd3063`, where
phase 3 had built M0 to M6. M0 checks each row against the code and
corrects §5 where phase 3 built something else.

| Phase 3 milestone | What phase 4 expects | Where phase 4 relies on it | If it was not built |
| --- | --- | --- | --- |
| M7: stamped arrival, the direct queue | Events may reach the audio thread through a ring beside the pipe; one clock maps time to engine frames | M1 measures capacity on the default path; M4's `StreamFrame` uses the clock | Measure the pipe only; `StreamFrame` is built on `EstimatedEngineFrame` |
| M9: the margin | `latencyFrames` may no longer be 1056 | Wherever this plan says "the margin" | 1056 frames, 22 ms |
| M10: the limiter | A limiter in front of the host's clamp | The resonator's host uses it too (M13) | The clamp only; rule 8's bounded-output test carries the safety |
| M11: a spare slot | Nine note slots for eight notes; a steal no longer delays the new note | Slot counts are read from the constant, never written as 8 (monitor, `SynthState`, lamps) | Eight slots; a note can wait for a steal fade, and offsets sent to it are kept (D5) |
| M12: notes across a reset | The generator keeps a table of the notes it started (identifier, pitch, velocity, X, Y) | M4 adds each note's offsets and stream times to that table, and resends the offsets after a reset | M4 builds the table for streams only; resending after a reset goes to the Backlog |
| M13: aliasing | Oscillators changed; new golden hashes | None directly: the golden hashes are the ones phase 3 last recorded | The hashes of `ebb8bdf` |
| M14: voices in SIMD groups | Per-sample work in `float4` lanes; per-note work scalar, writing the lanes' coefficients once per control block | M3 adds the offsets in the per-note update; M5 reads a note's own signal where the lanes are summed | Scalar voices, as in §4.3 |
| M16: the scale source, smooth destinations | `ModNScale` (80 parameters); `Pitch`, `Osc2Pitch` and `PulseWidth` interpolated per sample across the control block | M3 adds the voice's offsets into the quantities M16 interpolates; the pitch target of §5.1 assumes it | Pitch moves in 32-frame steps in the reference too: signal Z2 is measured and reported with no target claimed, and smooth destinations stay in the Backlog |

### 4.3 The code today

Read at `ecd3063`. Paths are under
`Unity/Packages/com.sonosthesia.sound/Runtime` (`SoundSynthesis/` at
that commit).

- **Events** (`Engine/SynthEvent.cs`): a time in frames, a kind
  (`NoteOn`, `NoteOff`, `AllNotesOff`, `SetParameter`,
  `NoteExpression`), a voice identifier, a parameter index and two
  floats. `EventQueue` holds 256, sorted by time; events with equal
  times keep their arrival order; an overflow is dropped and counted.
- **Global parameters** (`Engine/SubtractiveSynth.cs`): 72
  `LinearSmoother`s advanced every 32 frames; a `SetParameter` event
  sets a target, and the ramp lasts the parameter's `ParamSpec` time
  (10 ms for most). Sent every 16.7 ms, a parameter therefore ramps for
  10 ms and holds for 6.7 ms: the 60 Hz stepping this phase removes.
- **Voices** (`Engine/SubtractiveVoice.cs`): a voice updates every 32
  frames counted from its own start. `Update` sums the eight slots into
  `ModOffsets` (in units of amount) and applies them to pitch,
  oscillator 2 pitch, pulse width, three levels, cutoff, resonance,
  level and pan; with no active slot it skips the offsets, which is
  what keeps the golden renders. Amplitude and pan gains are
  interpolated per sample; oscillator levels, cutoff and resonance step
  per control block. Expressions X and Y are smoothed over 20 ms.
- **The generator** (`Unity/SubtractiveSynthGenerator.cs`): every call
  stamps its event at `EstimatedEngineFrame + latencyFrames`, and each
  `EstimatedEngineFrame` sends a query message. `SetParameter` writes
  `initialPatch` and raises `ParameterChanged`.
- **State** (`Unity/SynthMonitor.cs`): the audio thread writes, per
  block, a scope ring, the block's peaks and one `VoiceState` per slot
  (identifier, envelope stage, envelope × velocity, base pitch, flags).
  The main thread reads without a lock. `NoteStarted` and `NoteEnded`
  are raised by the generator when it *sends* a note, not when the
  engine starts or ends it; nothing reports a steal or the end of a
  release.
- **Tests**: 435 on 2026-12-14 (core 297, MIDI 19, Probe 15, PlayTests
  36, UI 68). `Tests/EditMode/Spectrum.cs` and `SignalAnalysis.cs` hold
  the FFT, magnitude, frequency and RMS helpers the new measures use.
- **Builds**: `Assets/Editor/SynthPlayAndroidBuild.cs` and
  `SynthPlayWindowsBuild.cs` build `Assets/Scenes/Sound/SynthPlay.unity`
  alone. The Build Settings list only `SampleScene`.

## 5. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices that later work
depends on. Type and method names are proposals: keep them unless the
code gives a reason, and record a change. Facts marked **[memory]**
were not checked by the planner and are to be confirmed before relying
on them.

### 5.1 Measuring zipper noise and stream capacity (M1)

**The zipper measure.** A test helper in `Sonosthesia.Sound.Tests`
renders one voice offline at 48 kHz while one quantity follows a smooth
trajectory, three ways:

| Render | How the trajectory is sent |
| --- | --- |
| Reference | A target every control block (32 frames), each ramping over 32 frames: the engine's own resolution |
| Stream | A target every 800 frames (60 Hz), each ramping over the interval (D2) |
| Jittered stream | Targets at intervals taken from a recorded sequence of frame times (M1 records one in a windowed Editor and one in the Windows player), each ramping over its own interval |

The stream is one interval late by design, so the reference is rendered
with the trajectory delayed by the same intervals: the comparison then
shows the error of the shape, not the delay.

| Signal | Voice | Trajectory |
| --- | --- | --- |
| Z1 level | A sine at 1 kHz, filter open | `Level` from -1 to 0 and back, a sine at 2 Hz |
| Z2 pitch | A sine at 440 Hz | `Pitch` ±12 semitones, a sine at 1 Hz |
| Z3 cutoff | A saw at note 48, state variable low-pass, resonance 0.5 | `Cutoff` ±2 octaves, a sine at 2 Hz |
| Z4 pan | A sine at 1 kHz | `Pan` ±1, a sine at 2 Hz |
| Z5, Z6 | The resonator (M12): one contact | Z5 `Speed` 0 to 1 and back at 2 Hz; Z6 `Position` 0.1 to 0.9 at 1 Hz at constant speed |

Two numbers per signal and per way of sending:

- **Residual**: the RMS of (stream − reference) over the RMS of the
  reference, in dB.
- **Sidebands** (Z1 and Z4, where the carrier is one sine): the
  strongest component at carrier ± k × 60 Hz, k from 1 to 8, relative
  to the carrier, in dB, from a Blackman-Harris spectrum
  (`Spectrum.Magnitudes`). The trajectory's own sidebands sit within a
  few hertz of the carrier; what appears at multiples of 60 Hz is the
  stepping.

M1 also measures the **baseline**: the same trajectories sent the way
the code allows today, through `SetParameter` on a global parameter
(`CutoffHz`, `MasterGainDb`) with its fixed 10 ms smoothing, and through
a note expression routed by a slot (20 ms).

Starting targets (D7), to be fixed at M1 once the baseline and the
reference are known, with the reasoning in the log:

- residual at most -40 dB for the stream, and at most -34 dB for the
  jittered stream;
- sidebands at most -60 dB, and at least 20 dB below the baseline's.

A linear ramp between points 16.7 ms apart on a 2 Hz sine is off by at
most 0.55 % of the swing (the square of 2π × 2 Hz × 16.7 ms, over 8),
about -45 dB; the targets leave margin for the control-block steps
under it. If the reference itself misses a target (the 32-frame steps
of oscillator levels and cutoff are in every render), M1 says so and
sets the target relative to the reference.

**Capacity.** A streamed scene sends many events per frame: six voices
with four destinations each are 24, the touch surface with five fingers
20. M1 measures, live, from a component's `Update`, with eight notes
held: 16, 32, 64, 128 and 256 per-voice events per frame for 10 s each,
on the default path to the audio thread, recording refusals by the pipe
or ring, events dropped by the `EventQueue`, late events, the smallest
arrival margin, the main-thread time of the sends and the audio block's
p99. **Required: 64 events per frame with no refusal, no drop and no
late event** (twice the largest scene, with room for notes). If the
path does not carry it, the remedy is chosen from the measurement and
built in M1: a batch message (one pipe element carrying a fixed array
of up to 16 events), a larger `EventQueue` (its storage is native, its
insertion is in place), or both. The cost of `EstimatedEngineFrame`
called 64 times a frame is part of the same measurement and is the
reason for `StreamFrame` (§5.3).

### 5.2 Ramp events and per-voice offsets (M2, M3)

```mermaid
flowchart LR
    subgraph main["Main thread, once per frame"]
        SRC["Source: script, touch pad, scene object"]
        GEN["Generator<br/>one StreamFrame per frame,<br/>ramp = time since the last send"]
    end
    subgraph audio["Audio thread"]
        Q["Event queue, by time"]
        G["Global smoothers<br/>RampParameter: the event's ramp"]
        V["Per voice: ten offset ramps<br/>VoiceParameter: the event's ramp"]
        S["Eight slots: source x amount"]
        D["Destinations, clamped:<br/>pitch, osc 2 pitch, pulse width, 3 levels,<br/>cutoff, resonance, level, pan"]
    end
    SRC --> GEN --> Q
    Q --> G
    Q --> V
    G -- "base values" --> D
    S -- "sum, scaled to real units" --> D
    V -- "added, in real units" --> D
```

Two event kinds are appended to `SynthEventKind`:

| Kind | Fields | Effect |
| --- | --- | --- |
| `RampParameter` | `parameter`: the index; `value0`: the target; `value1`: the ramp in frames | The parameter's smoother moves linearly from its current value to the target over that ramp instead of its `ParamSpec` time, for this move only. A later `SetParameter` uses the `ParamSpec` time again. A parameter whose `ParamSpec` time is 0 (shapes, toggles, envelope times, a slot's source and destination) ignores the ramp and changes at once |
| `VoiceParameter` | `voiceId`; `parameter`: a `ModDestination`; `value0`: the offset's target, in the unit below; `value1`: the ramp in frames | The offset of that destination, on the note with that identifier, moves linearly from its current value to the target over the ramp |

A ramp is rounded up to whole control blocks, with one block as the
least; a ramp of 0 means the value is in force at the next control
update. `LinearSmoother` gains what that needs (a target with its own
number of updates); its present behaviour is unchanged.

**Per-voice offsets** are addressed by `ModDestination`, so the set is
the matrix's by construction (D4):

| Destination | Unit of the offset | Clamped at the event to | How it applies |
| --- | --- | --- | --- |
| `Pitch` | Semitones | ±96 | Added to the note's pitch with the slots' sum; not clamped further |
| `Osc2Pitch` | Semitones | ±48 | Added; the result is clamped to the parameter's ±24 |
| `PulseWidth` | Fraction of the period | ±0.49 | Added; clamped to the parameter's range |
| `Osc1Level`, `Osc2Level`, `NoiseLevel`, `Resonance` | The parameter's own, 0..1 | ±1 | Added; clamped |
| `Cutoff` | Octaves | ±10 | The base cutoff times 2 to the power of (slots' sum + offset), clamped; the envelope, LFO and key tracking apply after, as today |
| `Level` | Gain offset | -1..1 | Gain × max(0, 1 + slots' sum + offset): -1 is silence, 0 no change, 1 twice the gain |
| `Pan` | -1..1 | ±2 | Pan is the slots' sum plus the offset, clamped to ±1 (±2 lets an offset cross a slot's full swing) |

Rules of the offsets (D5):

- **A voice starts with every offset at 0.** An event at the same time
  as the note's `NoteOn`, sent after it, with a ramp of 0, is in force
  from the note's first sample: the voice's first control update is at
  its start, and events with equal times keep their order. This is how
  a source starts a voice already quiet, dark or to one side.
- **They apply for as long as the voice sounds**, release included, and
  are forgotten when it ends.
- **A note waiting for a slot** keeps the offsets sent to it and starts
  with them, as it keeps X and Y today.
- **An event for an identifier that is not sounding or waiting** is
  ignored and counted (`voiceEventsUnmatched`, in the report). A stream
  that runs a frame past its voice's end is normal; the count is for
  diagnosis.
- **No offset, no change.** A voice keeps a flag that is set while any
  of its offsets is non-zero or moving. With no active slot and the
  flag clear, the voice skips the offsets as it does today (rule 2).
  Offsets ramp at the voice's control rate; the destinations that the
  engine interpolates per sample (amplitude and pan today; pitch and
  pulse width after phase 3's M16) take the offset inside the value
  they interpolate, so an offset is as smooth as a slot.
- **Timing** (D3). The event is applied to the voice's ramp at its
  frame; the ramp advances at the voice's control updates, so it begins
  at the first of them at or after the event's frame.

Factories `SynthEvent.Ramp(time, parameter, value, rampFrames)` and
`SynthEvent.VoiceParameter(time, voiceId, destination, value,
rampFrames)` are added, and `OfflineRenderer` needs no change.

### 5.3 Streams and time offsets in the generator's API (M4)

```csharp
// One change: the default smoothing (10 ms).
void SetVoiceParameter(int voiceId, ModDestination destination, float value);
void SetVoiceParameterAt(int voiceId, ModDestination destination, float value, long engineFrame, int rampFrames);

// A stream: call once per frame for each target. The ramp is the time since the last call.
void StreamVoiceParameter(int voiceId, ModDestination destination, float value);
void StreamParameter(SubtractiveParam parameter, float value);
void SetParameterAt(SubtractiveParam parameter, float value, long engineFrame, int rampFrames);

// Timing.
long StreamFrame { get; }          // the schedule frame of this rendered frame
long FrameAfter(double seconds);   // StreamFrame moved by a time offset, for the ...At methods
```

```mermaid
sequenceDiagram
    participant S as Source, frame k
    participant G as Generator
    participant E as Engine
    S->>G: StreamVoiceParameter(id, Cutoff, v[k])
    Note over G: T[k] = StreamFrame<br/>ramp = T[k] - T[k-1], 32 to 2400 frames
    G->>E: VoiceParameter(time T[k], target v[k], ramp)
    Note over E: at T[k] the offset has reached v[k-1]<br/>it reaches v[k] at T[k] + ramp, about T[k+1]
```

- **One schedule frame per rendered frame.** `StreamFrame` is worked
  out at its first use in a frame (the clock of phase 3's M7, or
  `EstimatedEngineFrame`, plus the margin) and reused until the next
  frame, so every stream of a frame shares one time, the ramps of
  successive frames join end to end, and a frame costs one clock read
  instead of one per event. It never goes backwards. `NoteOn` and
  `SetParameter` keep their present timing; a source that starts a
  voice and sets its first offsets in the same frame uses
  `NoteOnAt(pitch, velocity, StreamFrame)`.
- **The ramp of a stream** (D2). For each stream (a voice and a
  destination, or a global parameter) the generator remembers the
  schedule frame of its last send. The ramp is the difference, at least
  32 frames and at most 2400 (50 ms). The first send of a stream ramps
  over 0 if its voice's note-on carries the same frame, and over 10 ms
  otherwise. After a pause longer than 50 ms the next send ramps over
  50 ms.
- **Where the memory lives.** In the generator's table of the notes it
  has started (phase 3, M12; §4.2): beside each note, its ten latest
  offset targets and the frame of each stream's last send. The entry
  goes when the note's `NoteOff` is sent and its release has had time
  to end, or at once on `AllNotesOff`. After an audio configuration
  reset the notes are sent again with their offsets, ramp 0.
- **A global stream is the parameter** (D6): `StreamParameter` does what
  `SetParameter` does (clamp, write `initialPatch` if the parameter is
  stored, raise `ParameterChanged`) and sends a `RampParameter` event.
- **Time offsets.** `FrameAfter(seconds)` is `StreamFrame` plus the
  offset in frames, rounded; negative offsets are allowed down to the
  margin, below which the event would be late. A source that knows
  when within the frame something happened (a physics step, an
  analysed onset) passes that offset to an `...At` method.
- **Main-thread events.** Per-voice sends raise no C# event per call
  (64 a frame would only make garbage); the state of §5.4 is how a
  scene sees a voice.

### 5.4 Published state (M5 to M7)

```mermaid
flowchart LR
    subgraph audio["Audio thread"]
        ENG["Engine<br/>voice state, measured peaks,<br/>voice events with their frames"]
        BM["BandEnergyMeter<br/>eight bands, while asked for"]
        MON["SynthMonitor<br/>slots, event ring of 256, bands"]
    end
    subgraph main["Main thread"]
        ST["SynthState component<br/>a snapshot per frame, C# events"]
        F["Followers: scene objects,<br/>pad marks, voice lamps"]
    end
    ENG --> MON
    BM --> MON
    MON -- "read without a lock, own cursors" --> ST --> F
```

**Voice state** (D8). `VoiceState` gains:

| Field | Meaning |
| --- | --- |
| `soundingPitch` | MIDI note units after glide, bend, LFO, slots and offsets (before unison detune) |
| `cutoffHz` | The cutoff the filter was given at the last control update |
| `pan` | -1..1, after slots and offsets |
| `velocity` | 0..1 |
| `startFrame` | The engine frame at which the note started |
| `outputPeak` | The peak of the note's own signal (the sum of its unison voices, after the filter and the envelope, before pan and effects) over the host block just rendered |

`level` (envelope × velocity) and the other fields stay. The peak is
accumulated where the note's signal is summed (the `tap` path today)
and taken, which clears it, by the host at the end of each block.

**Timed voice events** (D9). The engine records what happens to notes
as it happens:

| Kind | Frame | Carries |
| --- | --- | --- |
| `Started` | The frame the note starts (its `NoteOn`'s time, or the end of a wait) | Pitch, velocity |
| `Released` | The frame of its `NoteOff` | |
| `Ended` | The frame of the control update that found its envelope finished, or the end of a steal's fade | |
| `Stolen` | The frame another note took it | The identifier of the note that took it |

`VoiceEvent` is a struct in the Engine assembly (frame, voice
identifier, kind, two floats). The engine holds a small fixed buffer
that a render fills; the host moves it into a ring of 256 in the
monitor after each block; `OfflineRenderer` can return the list, so a
test asserts frames exactly. Readers follow the ring with their own
cursors, as `ReadPeaks` does; a reader more than 256 events behind
loses the oldest and gets the number lost. The list is part of the
engine's determinism: the same for every host block size, and the same
live as offline.

`NoteStarted` and `NoteEnded` on the generator stay as they are (raised
when a note is sent, which is what lights a key at once). The new
events are the engine's account, about a margin later, and the only
report of steals and of the end of a release.

**Band energies** (D10). `BandEnergyMeter`, a `Dsp` primitive: eight
`StateVariableFilter`s in band-pass mode at 63, 125, 250, 500, 1000,
2000, 4000 and 8000 Hz (a band whose centre is above 0.45 of the sample
rate is left at 0), Q 1.41, and a mean square per band over each host
block. It runs in the host on the mid signal after the safety stage,
only while asked: the main thread sends a small request message
(rule 6) and the monitor then carries eight values and the number of
the block they belong to. Its test compares each band's reading for a
sine with the filter's analytic response, as `StateVariableFilterTests`
does.

**The component.** `SynthState`, in `Sonosthesia.Sound.Unity`, beside a
generator, early in the frame (execution order -100):

```csharp
IReadOnlyList<VoiceState> Voices { get; }             // one per slot, this frame's snapshot
bool TryGetVoice(int voiceId, out VoiceState voice);
bool bands;                                           // serialized: ask for band energies
IReadOnlyList<float> Bands { get; }                   // eight mean squares; empty when not asked
float BandDb(int band);
event Action<VoiceEvent> VoiceStarted, VoiceReleased, VoiceEnded, VoiceStolen;
double SecondsSince(long engineFrame);                // against the estimated engine frame
long EventsLost { get; }
```

It allocates nothing per frame. From M13 it serves either generator
through their base class, and for the resonator it also gives the
contacts and the mode levels (§5.6).

### 5.5 Scenes on the subtractive synth (M8 to M10)

Demo scripts live in `Assets/Scenes/Sound/Demos` in the assembly
`Sonosthesia.Sound.Demos` (D14); each scene has a builder under
**Sonosthesia > Sound > Scenes** and a test in `SceneTests`.

**`VoiceSwarm.unity`**: the script-driven source, on scene objects,
with both directions on screen.

- Six bodies (spheres) move on closed paths in a box in front of the
  camera. `VoiceSwarmTrajectory` is a pure function of the body's index
  and a time: two circular motions with periods that share no small
  multiple, so the figure never repeats exactly. The same function
  feeds the offline test of M4.
- Each body holds one voice for as long as the scene runs (pitches of
  an open chord; a field). Every frame it streams four offsets from
  its transform: x to `Pan`, y to `Pitch` (±5 semitones), depth to
  `Level` (far is quiet), speed to `Cutoff` (0 to 3 octaves). The
  ranges are fields; the owner tunes them by ear.
- Every few seconds the script releases one body's voice and starts it
  again a moment later, so that envelope stages and timed events show.
- Back from the synth, through `SynthState`: each body's scale follows
  its voice's `outputPeak` (with a 50 ms release so it does not
  flicker), its colour the envelope stage, its brightness the cutoff;
  eight bars behind the bodies follow the band energies; a ring flashes
  on a body at its `VoiceStarted`.
- A band along the top (UI Toolkit, the theme of the panel): the scene's
  name, the preset walker, the voice lamps, the meter, and from M16 the
  Scenes button. The synth's starting patch is set by the builder.

**The pad control.** `TouchPad`, in `Sonosthesia.Sound.UI` (it knows no
engine): a model and an element, as every control.

- The model tracks up to ten pointers: identifier, position in 0..1
  (x to the right, y upwards), speed in pad widths per second (smoothed
  over about 50 ms), pressure (the pointer's, where the device reports
  one **[memory]**; 1 otherwise), and whether the touch is a tap so
  far (short and nearly still). It raises started, moved and ended, and
  is flushed once per frame like the keyboard.
- The element draws a grid (a line per semitone or per mode, set from
  outside), and for each touch a mark with a short trail. A mark's size
  and colour are set from outside, so a binding can show the state of
  the voice under the finger.
- It joins `ControlGallery`: one pad at rest, one holding three touches.

**`TouchSurface.unity`**: the pad filling the screen under a band.

- `SynthTouchSurface`, in `Sonosthesia.Sound.UI.Synth`, binds a pad to
  a `SubtractiveSynthGenerator` (D13). A touch starts a voice at
  `StreamFrame` with its first offsets (ramp 0) and ends it when it
  lifts. While it lasts, every frame: x to `Pitch` (the pad's width is
  24 semitones; the start is snapped to the nearest semitone and the
  offset follows the finger from there), y to `Cutoff` (±3 octaves
  around the patch's), speed to `Level` (still is half gain, fast is
  full), x to `Pan` (±0.7). Four destinations per voice. The mapping's
  ranges and the snap are fields.
- The marks follow the state: size by the voice's `outputPeak`, colour
  by its envelope stage.
- The band: the Scenes button (M16), the instrument switch (M14), the
  preset walker, the voice lamps, the meter. On a phone it uses the
  phone layout's Panel Settings (9 mm band and targets, phase 3, M5);
  on the desktop the same document, scaled.
- With a mouse there is one pointer and so one voice. Several voices
  need several fingers: the Android phone (§7). The tests drive it with
  synthetic pointer events carrying several pointer identifiers, as
  `PianoKeyboardPointerTests` does.

### 5.6 The resonator (M11 to M13)

```mermaid
flowchart LR
    subgraph contact["Per contact, four at most"]
        N["White noise"] --> GR["Grain: sample and hold<br/>at a rate that follows speed"]
        GR --> LP["Low-pass that opens with speed"]
        LP --> GA["Gain: pressure x speed"]
    end
    SK["Strike: a short pulse<br/>at its exact frame"]
    W["Position weights, per mode"]
    MB["Modal bank: up to 32 resonators<br/>frequency, decay and gain per mode"]
    OUT["Stereo sum, reverb, master gain"]
    GA --> W
    SK --> W
    W --> MB --> OUT
```

An instrument with no notes: nothing has a pitch to press or an
envelope to trigger. A contact exists for as long as something touches
the body, and what is heard depends on how it moves.

**Primitives** (`Dsp`):

- **`ModalBank`**: up to 32 modes over memory the caller supplies, in
  `float4` groups. Each mode is a two-pole resonator in a form that
  stays stable and keeps its amplitude while its frequency moves (the
  coupled, or complex one-pole, form: Mathews and Smith, "Methods for
  synthesizing very high Q parametrically well behaved two pole
  filters", 2003 **[memory]**), not the direct form, whose state jumps
  when a coefficient changes. Per mode: frequency, decay time, gain; an
  impulse of 1 gives a peak of the mode's gain. A mode above 0.45 of
  the sample rate is silent. The bank also gives each mode's peak per
  block, for the published state. Background: modal synthesis (Adrien,
  1991; Cook, "Real Sound Synthesis for Interactive Applications",
  2002) **[memory]**.
- **`ScrapeExciter`**: one contact's excitation. White noise, sampled
  and held at a rate that rises with the speed (a rough surface read at
  the contact's speed: van den Doel, Kry and Pai, "FoleyAutomatic",
  2001 **[memory]**) and crossfaded with the raw noise by `Roughness`;
  a one-pole low-pass whose cutoff rises with the speed; a gain of
  pressure × speed. Speed, pressure and the gain are interpolated per
  sample across the control block: the excitation's gain is where a
  step would be heard first. At speed 0 the output is exactly 0.

**The instrument** (`Engine`): `ScrapedResonator`, with the shape of
`SubtractiveSynth`: native memory, `Create` and `Destroy`,
`Enqueue(SynthEvent)`, `Render(left, right, frames)`, the same
`EventQueue`, 32-frame control blocks cut at event times, the same
output whatever the host block.

| Parameter (`ResonatorParam`) | Range, default | Meaning |
| --- | --- | --- |
| `Tune` | Notes 24 to 96, 45 | The pitch of the lowest mode |
| `Shape` | 0 to 2, 0 | The body, morphing: 0 a string (modes at whole multiples), 1 a free bar (1, 2.76, 5.40, 8.93, 13.34, ... **[memory]**), 2 a plate (an inharmonic table in the code). Between whole values each mode's ratio is interpolated in log frequency |
| `Modes` | 4 to 32, 24 | How many modes sound; stepped |
| `DecaySeconds` | 0.1 to 20, 3 | The lowest mode's time to fall by 60 dB |
| `Damping` | 0 to 1, 0.4 | How much faster the high modes die |
| `Brightness` | -1 to 1, 0 | A tilt of the modes' gains, up to ±6 dB per octave |
| `Roughness` | 0 to 1, 0.5 | The grain of the scraping, from a smooth hiss to coarse |
| `Hardness` | 0 to 1, 0.6 | The length of a strike's pulse, from 5 ms to 0.2 ms |
| `Width` | 0 to 1, 0.5 | How far the modes are spread across the stereo field, alternately left and right |
| `ReverbMix`, `ReverbDecaySeconds` | 0 to 1, 0.2; 0.2 to 10 s, 2.5 | The existing `FdnReverb`; skipped at mix 0 |
| `MasterGainDb` | -60 to 0, -12 | |

Events reuse `SynthEvent` (named factories in a `ResonatorEvents` class
keep the reading clear):

| Kind | Reads as | Fields |
| --- | --- | --- |
| `NoteOn` | A contact begins | `voiceId`: the contact's identifier, chosen by the caller; `value0`: position 0..1; `value1`: pressure 0..1. Speed starts at 0 |
| `NoteOff` | The contact ends | Its excitation fades over 5 ms; the body rings on |
| `VoiceParameter` | A contact's `ContactParam` moves: `Speed` (0..1; the source maps metres or pad widths per second onto it), `Pressure` (0..1), `Position` (0..1) | Target and ramp, as §5.2 |
| `SetParameter`, `RampParameter` | A `ResonatorParam` | As the synth |
| `Strike` (appended) | A pulse at this exact frame | `value0`: position; `value1`: strength 0..1 |
| `AllNotesOff` | Every contact ends | |

- Four contacts. A fifth takes the oldest one's place, which fades over
  5 ms.
- **Position.** A contact or a strike at position x drives mode k with
  the weight sin(π k x), the mode shapes of a string; the bar and the
  plate use the same weights (stated as an approximation). At x = 0.5
  on the string the even modes are silent. Weights are recomputed per
  control block; if signal Z6 shows a step, they are interpolated per
  sample (M12).
- **Output.** The modes' sum, divided by the square root of the mode
  count, panned alternately by `Width`, then the reverb and the master
  gain. A test bounds it (rule 8): four contacts at full speed and
  pressure with strikes every 10 ms, at every extreme of `Shape`,
  `DecaySeconds` and `Brightness`, stay under full scale at the default
  master gain.
- **State.** Four `ContactState`s (identifier, speed, pressure,
  position, the peak of its excitation over the block); the peak of
  each mode over the block and each mode's frequency; and timed events
  in the same stream as §5.4 (a contact started or ended; `Struck`,
  with position and strength).

**The host** (`Unity`, D12):

- `SynthGeneratorBase`, extracted from `SubtractiveSynthGenerator`: the
  `AudioSource` handling, the instance checks and `Send`, the report
  and the query, the clock (`EstimatedEngineFrame`, `StreamFrame`,
  `FrameAfter`, the margin), the capture fields, the reads of the scope
  and the peaks, and whatever phase 3 added that is not about the
  subtractive synth (the direct queue's rings, the limiter). The
  subtractive generator keeps its public API and its serialized fields
  unchanged: the scenes and every existing test pass untouched, which
  is the check for the extraction, made before anything is added.
- `ResonatorGenerator : SynthGeneratorBase`, with `ResonatorControl`
  and `ResonatorRealtime`. The safety stage, the monitor's block
  writes, the capture and the report are static helpers that both
  real-time structs call. The monitor's part that is about subtractive
  voices is separated from the part every instrument writes.

  ```csharp
  int ContactOn(float position, float pressure);
  void ContactOff(int contactId);
  void StreamContact(int contactId, ContactParam parameter, float value);
  void SetContactAt(int contactId, ContactParam parameter, float value, long engineFrame, int rampFrames);
  void Strike(float position, float strength);
  void StrikeAt(float position, float strength, long engineFrame);
  void SetParameter(ResonatorParam parameter, float value);
  void StreamParameter(ResonatorParam parameter, float value);
  void ApplyPatch(SynthPatch patch);
  ```

- **Patches.** The same file shape as the synth's (a name, a version,
  entries of parameter name and value) with one optional field naming
  the instrument; a file without it is a subtractive patch, so every
  existing file loads as before. The preset library and bar are reused,
  with the resonator's user patches in their own folder. Three factory
  patches, written from values as the synth's were, one per shape: the
  owner judges them.
- **The panel.** A small document: the twelve parameters as knobs and
  one stepped control, the preset bar, four contact lamps, the scope
  and the meter. The part of `SubtractiveSynthBinding` that binds an
  element to a parameter by its name is extracted so both panels use
  it; the envelope graphs and the slot table stay the synth's. Every
  existing UI test passes unchanged.

### 5.7 The resonator's scenes (M14, M15)

**On the touch surface.** The band's switch chooses Synth or
Resonator; both generators are in the scene and the one not chosen
rings out. `ResonatorTouchSurface` (D13): a touch is a contact; x is
its position, its speed the scraping speed (two pad widths per second
is 1), y its pressure. A tap (down and up within 120 ms, having moved
little) is a strike at x with a strength from y. The pad draws the
standing wave of the modes behind the marks (the sum over the modes of
level × sin(π k x)), and a mark's size follows its contact's excitation
peak. The resonator's parameters open from the band as an overlay of
one scrolling page.

**`ScrapeTable.unity`**: objects in a scene play the resonator.

- A bar lies on a table under a camera that looks down at an angle.
  A pointer on the bar (a ray onto its collider) is a contact: where
  along the bar is the position, how fast the hit point moves (metres
  per second, mapped by a field) the speed, how near the bar's centre
  line across its width the pressure. Up to four fingers.
- **Drop** lets marbles (rigid bodies) fall on the bar. A collision is
  a strike: position from the contact point, strength from the impulse,
  and its time from the physics step it happened in:
  `StrikeAt(position, strength, FrameAfter(Time.fixedTime - Time.time))`
  **[memory]** (confirm what the two clocks read inside a collision
  callback). Two marbles that land in different physics steps of one
  rendered frame are then heard apart, as simulated, and not together.
- A marble that stays on the bar and rolls or slides is a contact, from
  the collision's tangential speed and its normal impulse. **Stop
  rule:** if this is not convincing after one working session, keep
  the strikes, remove the sliding, and put it in the Backlog.
- Back from the resonator: a line along the bar draws the standing wave
  from the mode levels; bars behind follow the band energies; a marble
  flashes at its `Struck` event.
- A band: Scenes, the preset walker, the contact lamps, the meter,
  **Drop**, **Clear**.

### 5.8 The scene menu and the builds (M16)

- `SceneMenu`, in `Sonosthesia.Sound.UI.Synth`: a component with a list
  of entries (scene name, title, one line of description) and a
  document with a full-screen list, rows 9 mm tall on a phone. A scene's
  band or header has a **Scenes** button that opens it; choosing a row
  loads that scene. The scene builders write the list, the same in
  every scene.
- **Build Settings** (D15), written by a menu item beside the scene
  builders: `SynthPlay`, `TouchSurface`, `VoiceSwarm`, `ScrapeTable`,
  then `SampleScene`, which is only kept in the list (loading a scene
  by name in Play Mode needs it in the list **[memory]**).
- **The builds.** The Android and Windows build scripts take the four
  play scenes, `SynthPlay` first. The output files and the application
  identifier keep their names; the menu items are renamed to say they
  build the demo scenes. `-soundMeasure` still measures in `SynthPlay`.
- **`SynthPlay`'s own layouts** gain the Scenes button: in the header
  of the full panel, and in the phone layout's band. The phone layout's
  checks of phase 3, M5 are run again at the three phone sizes: nothing
  overlaps, every target is at least 9 mm, and the key count is still
  sixteen. If the band has no room at the smallest size, the button
  goes in the settings' Status tab instead, and the log says so.
- Leaving a scene ends its sound: the generator's instance goes with
  the scene.

## 6. Milestones

Each lists what to build, the machine checks, and the documents to
update. A capture counts as a check only when the agent has opened the
image and states what it shows. A number counts only with its
conditions (rules 4 and 5). "Engine checks" means: the golden renders,
block-size invariance (host blocks of 37, 64, 256 and 1024) with the
new feature in use, live equal to offline, no allocation on the audio
thread, and rule 3's block cost.

### Stage A: ground

#### M0: start of phase

- Confirm phase 3 is finished (rule 1), or record the owner's word to
  start earlier.
- Run every test assembly in a headless Editor; record the counts, the
  golden hashes, the block cost of eight ladder notes at unison 1 and
  4 (the measurement component of phase 3, M6), the git commit, whether
  an Editor is open, whether an Android device is attached.
- Go through §4.2 row by row against the code, and §4.3 against what
  phase 3 changed. Correct §5 and the milestones where they no longer
  fit, and list every correction in the log.

**Docs:**
- `Backlog.md`: the first item names this plan as in progress; "Fine-grained
  control" is no longer among the later items (moved when this plan was
  written; check it still holds); the decision row asking the owner to
  confirm §2.2 is there.
- `Overview.md`: §5 shows phase 4 in progress; §6 item 3 points here.
- `Design.md`: the header links this plan; §13.6 holds the owner's
  decisions of 2026-12-15.

#### M1: the measures, and the numbers before any change

§5.1. Build the zipper helper and its signals Z1 to Z4; the capacity
run; the recording of frame intervals (`FrameRecorder` already records
every frame) in a windowed, unfocused Editor and in the Windows player,
five minutes each, saved as the two jitter sequences the tests use.

Checks:
- The baseline: Z1 to Z4 through what exists (`SetParameter` at 60 Hz
  on `MasterGainDb` and `CutoffHz`; a note expression through a slot to
  `Pitch`, `Cutoff`, `Level` and `Pan`), residual and sidebands, with
  the reference rendered at the control rate by the same route.
- The helper itself: a stream sent every 32 frames gives a residual
  under -100 dB against the reference (it is the reference); a staircase
  with no ramp gives sidebands the helper finds within 1 dB of a value
  worked out by hand for Z1.
- Capacity at 16 to 256 events per frame, as §5.1; the remedy built if
  64 per frame is not clean, and the run repeated.
- The targets of §5.1 fixed, with the reasoning.

**Docs:** `Design.md` §10: a new subsection for phase 4's measurements,
starting with the baseline and the capacity figures; §11: "a parameter
sent every frame ramps and then holds" as a known limitation, with its
numbers, until M2 and M3 lift it. `Backlog.md`: anything found.

### Stage B: control in the engine

#### M2: ramp events for global parameters

§5.2, `RampParameter`, and `LinearSmoother`'s target with its own
length.

Checks: a ramped parameter reaches its target at the event's frame plus
the ramp, within one control block, moving linearly between (read with
`Value` every 32 frames); a ramp of 0 jumps; a parameter with no
smoothing ignores the ramp; a `SetParameter` after a ramp uses the
`ParamSpec` time; a new ramp sent before the last has ended starts from
the current value with no jump; Z1 on `MasterGainDb` and Z3 on
`CutoffHz` streamed with ramps, against M1's baseline and the targets;
the smoother's existing tests unchanged; engine checks.

**Docs:** `Design.md` §2.5 and §7.4 (the kind, built), §2.9 (the
smoothing time is a default, a ramp event overrides it), §10 (the
numbers).

#### M3: per-voice offsets

§5.2, `VoiceParameter`, the ten ramps per voice, their place in the
voice's update.

Checks, in a new `VoiceParameterTests`:
- one test named after each destination, showing its unit: `Pitch` +12
  doubles the measured frequency; `Cutoff` +1 equals the render with
  the base cutoff doubled; `Level` -1 is silence and +1 is 6.02 dB;
  `Pan` +1 leaves the left channel at 0; and so on for the ten;
- two notes of the same pitch with different offsets are independent
  (each slot's tap equals that note rendered alone);
- an offset sent with the note-on, ramp 0, is in force from the first
  sample (equal to a render whose global parameter had that value from
  the start, where the two are the same arithmetic; within a stated
  tolerance where they are not);
- a ramp is linear over its length at the control rate and begins at
  the first control update at or after its frame (D3), for frames that
  are not multiples of 32;
- offsets apply during release, are 0 for the next note in the slot,
  are kept for a waiting note, and an unknown identifier is ignored and
  counted;
- an offset and a slot on the same destination add; the clamps of §5.2
  hold at both ends;
- Z1 to Z4 with per-voice streams, plain and jittered, against the
  targets; if phase 3's M16 is absent, Z2 is reported with no target
  (§4.2);
- engine checks; rule 3's cost, and the cost of eight notes with all
  ten offsets moving.

**Docs:** `Design.md` §2.6 or §2.11 (per-voice offsets: the table, the
rules, the diagram updated), §2.13 and §7.3 (no longer "not built"),
§9.2 ("Built so far"), §10, §11 (the limitation of M1 lifted, with
numbers). `Backlog.md`: what the measure left short of a target.

#### M4: streams and time offsets in the generator

§5.3: the methods, `StreamFrame`, the note table's offsets and stream
times, the resend after a reset.

Checks:
- EditMode, the first **Done when** criterion offline: six voices, each
  with `Pitch`, `Cutoff`, `Level` and `Pan` streamed every 800 frames
  for four seconds from `VoiceSwarmTrajectory` (written here, used by
  M8); each voice's tap equals that voice rendered alone with its own
  streams, and each meets the zipper targets;
- the third criterion offline: a note-on stamped through `FrameAfter`
  with offsets of 0, 1 ms, -3 ms and 7.3 ms starts on the expected
  sample, at host blocks of 37 and 256;
- live (PlayTests): the same six voices streamed from `Update` for five
  seconds; the recorded events rendered offline equal the live capture
  bit for bit, both channels; no late event, no drop, no refusal;
  `StreamFrame` is constant within a frame and never goes backwards;
  the ramps sent equal the differences of successive `StreamFrame`s;
- a stream's first send ramps over 0 with its note-on and over 10 ms
  without; a pause caps the ramp at 50 ms;
- `StreamParameter` writes the patch and raises `ParameterChanged` as
  `SetParameter` does (D6);
- the main thread: the managed allocation of 64 stream calls per frame
  is 0 bytes over 100 frames, and their time is recorded;
- after a forced audio configuration reset, held notes come back with
  their offsets (if phase 3's M12 is there; §4.2).

**Hand-over note** (checkpoint): how to call the API from a script, in
ten lines, and what M1 to M4 measured.

**Docs:** `Design.md` §2.2 (the generator's methods in the class
diagram), §2.3 (the stream's sequence beside the key press), §9.2 and
§9.4 (what is built of each), §10; `Demos.md`: nothing yet.

### Stage C: state published

#### M5: voice state, measured level, and `SynthState`

§5.4: the new fields of `VoiceState`, the peak taken per block, the
monitor's slots, the `SynthState` component with its snapshot and
`TryGetVoice`.

Checks: offline, each field against a setting that fixes it (a `Pitch`
offset of +7 reads as the base pitch plus 7; the cutoff with the
envelope at its peak; the pan from a slot plus an offset; the start
frame); the measured peak equals the peak of the slot's tap over the
same frames, exactly; live, `SynthState` shows a note's fields within
two frames of its start and its peak falls to 0 after its release;
`Update` allocates 0 bytes over 100 frames; the voice lamps and
`MonitorShowsALiveNote` unchanged; engine checks; rule 3's cost.

**Docs:** `Design.md` §2.4 (the monitor's content, `SynthState`), §2.2
(the diagram), §10.

#### M6: timed voice events

§5.4: `VoiceEvent`, the engine's buffer, the monitor's ring, the
cursors, the C# events of `SynthState`, the list from
`OfflineRenderer`.

Checks: offline, `Started` at the note-on's frame and `Released` at the
note-off's, for frames that are not multiples of 32; `Ended` at a frame
that is the same for host blocks of 37, 64, 256 and 1024 (the whole
list is equal across them); nine and more notes give `Stolen` with the
right identifiers; a note cancelled while waiting gives no `Started`;
live, the list `SynthState` raises over the five-second sequence equals
the offline list of the recorded events, in order, with none lost; a
reader held back past 256 events gets the number lost; the ring is
written with no lock and no allocation; engine checks; rule 3's cost.

**Docs:** `Design.md` §2.4, §2.6 (the state diagram's transitions now
report events), §7.5.

#### M7: band energies

§5.4: `BandEnergyMeter`, the request message, the monitor's values,
`SynthState.Bands`.

Checks: the primitive against the analytic band-pass response for sines
at each centre and half an octave off, within 1 dB; white noise gives
readings that rise by 3 dB per octave within 1.5 dB (equal Q, so the
bandwidth doubles); silence gives 0; a centre above 0.45 of the sample
rate reads 0 (at 16 kHz); live, with `bands` off the values' block
number does not advance and the block cost is M0's; with it on, the
cost of the meter in microseconds per block and as a share of a block
(target: under 1 %); a live 1 kHz sine patch puts the fifth band on
top.

**Docs:** `Design.md` §2.1 (the primitive), §2.4, §10 (the cost).
`Backlog.md`: what the bands leave open (a finer or different split).

### Stage D: scenes on the subtractive synth

#### M8: `VoiceSwarm`

§5.5: the `Sonosthesia.Sound.Demos` assembly, `VoiceSwarm`, its
followers, the band, the builder, the scene test.

Checks: `SceneTests.VoiceSwarmWorks` (no error in 60 frames; six active
voices; each body's voice has a non-zero `outputPeak`; the offsets
arriving at the engine match the bodies' positions through the mapping,
read back from `VoiceState`; a body's scale changes when its voice's
level does); the live capture of ten seconds of the scene equals the
offline render of its recorded events; no late event; captures at
1920 × 1080 in a windowed Editor, two taken a few seconds apart, opened
and described (bodies of different sizes and colours, the bars moving).

**Docs:** `Demos.md`: the scene's row in §2, its own section (what it
shows, what to notice, its limits, how it was checked), the status line
and §9; `Design.md` §2.1 (the Demos assembly); `Backlog.md` §1: the
owner's listening check for this scene.

#### M9: the pad control

§5.5: `TouchPadModel`, `TouchPad`, its place in `ControlGallery`.

Checks (UI tests): positions in 0..1 at the corners and the centre;
speed from a sequence of moves with known times; ten pointers tracked
and an eleventh ignored; a pointer that leaves the pad keeps its touch
until it lifts (followed by its identifier, as the keyboard does); a
tap told from a drag; marks set from outside; no engine reference
(`AssemblyBoundaryTests`); `ControlGallery` rebuilt and captured, the
pad at rest and with three touches visible.

**Docs:** `Design.md` §2.1 and §2.7 (the control); `Demos.md` §5 (the
gallery's new content and its picture).

#### M10: `TouchSurface` with the synth

§5.5: `SynthTouchSurface`, the scene, its band, the builder, the scene
test.

Checks: UI tests with synthetic pointers: three touches give three
voices with the pitches, cutoffs, levels and pans the mapping says,
read back from `VoiceState`; moving one touch changes only its voice;
lifting ends only its voice; the start is snapped and the bend is
continuous from it; two touches at one place are two voices;
`SceneTests.TouchSurfaceWorks`; a live run of five seconds with three
synthetic touches moving, equal to its offline render, no late event;
the layout at 1920 × 1080 and at the three phone sizes (nothing outside
or overlapping, band and targets at least 9 mm on a phone, the pad at
least 80 % of the height); captures at 1920 × 1080 and 2400 × 1080 with
three touches, opened and described.

**Hand-over note** (checkpoint): what to open, what to try with a mouse
and what needs the phone, the mapping's fields, what is not known.

**Docs:** `Demos.md`: the scene's row and section; `Design.md` §2.8
(the pad as an input); `Backlog.md` §1: the owner's check with several
fingers.

### Stage E: the resonator

#### M11: the modal bank and the exciter

§5.6, the two primitives, with their sources read first (rule 7).

Checks: each mode rings at its frequency within 0.1 % and falls by
60 dB in its decay time within 5 %; an impulse gives the mode's gain as
its peak; 32 modes summed equal the sum of 32 single-mode renders
within rounding; the lowest frequency swept over two octaves in 100 ms
while ringing stays finite and within twice the unswept peak; a mode
above 0.45 of the sample rate is silent; a tail falling to silence does
not slow down (the last block's time within 1.5 times a busy block's);
the exciter is exactly 0 at speed 0, its level follows pressure within
0.5 dB, its spectral centroid rises with speed over five speeds, its
gain has no step at a control boundary (the largest change between
samples, against a bound from the ramp), and it is the same for the
same seed; the cost of 32 modes with four contacts, offline, against
eight state variable notes.

**Docs:** `Design.md` §2.1 (the primitives), §8.7 (resonator banks:
this much is built), §10 (the cost).

#### M12: the resonator as an instrument

§5.6: `ScrapedResonator`, its parameters with their specs and labels,
contacts, strikes, events, state, the offline render.

Checks: one test named after each of the twelve parameters; `Shape` 0
puts spectral peaks at whole multiples of the tuned frequency within
0.2 %, and `Shape` 1 at the bar's ratios; a contact at 0.5 on the
string leaves the even modes at least 30 dB down; a strike starts on
its exact frame, for frames that are not multiples of 32, at host
blocks of 37 and 256; a contact's stream of `Speed`, `Pressure` and
`Position` at 60 Hz: Z5 and Z6 against the targets, plain and
jittered, and the weights interpolated per sample if Z6 needs it;
four contacts independent (a contact alone equals its part of the
sum, within rounding); a fifth takes the oldest; **the bounded output
of rule 8, before any live run**; the state against settings that fix
it; block-size invariance with contacts streaming and strikes; no
allocation; the cost against real time.

**Docs:** `Design.md`: a new subsection of §2 for the resonator (its
signal path, parameters, events, state), §7.5 (a voice with no note),
§9.1 and §9.2 (the fourth point of §9.1 is now answered), §10.

#### M13: the resonator's host, patches and panel

§5.6: `SynthGeneratorBase`, extracted first with every existing test
passing; then `ResonatorGenerator`, the patch's instrument field, three
factory patches, the panel and the shared part of the binding;
`SynthState` for the resonator.

Checks: after the extraction and before anything else, the whole suite
passes with no test changed, and the five scenes' `SceneTests` pass;
live equals offline for a sequence of contacts, streams and strikes;
no allocation on the audio thread; the safety stage and the limiter
act on the resonator (a forced non-finite sample resets it); a patch
round trip; an old subtractive patch file loads as before, and a
resonator patch is refused by the synth with a message; every
resonator parameter is bound once in the panel; `SynthState` gives the
contacts, the mode levels and `Struck` events with the frames of the
offline list; the block cost live.

**Docs:** `Design.md` §2.1 and §2.2 (the base class, the second
generator, in the diagrams), §2.7 (the shared binding, the resonator's
panel), §2.9 (the patch's instrument field), §13.4 (the choices made).
`Backlog.md`: an Inspector for the resonator; anything left.

#### M14: the resonator on the touch surface

§5.7: `ResonatorTouchSurface`, the switch in the band, the standing
wave on the pad, the parameter overlay.

Checks: UI tests with synthetic pointers: a touch is a contact with
the position, speed and pressure the mapping gives; a still touch is
silent; a tap is one strike and no contact; switching the instrument
ends the touches of the one left; `SceneTests.TouchSurfaceWorks`
extended to both instruments; the layout checks of M10 again, and the
overlay's targets on a phone; captures of the resonator mode with two
touches and the standing wave, opened and described.

**Docs:** `Demos.md`: the scene's section (the switch, how to scrape
and strike, what the wave shows); `Backlog.md` §1: the owner's check.

#### M15: `ScrapeTable`

§5.7: the scene, the pointer on the bar, the marbles, the visuals, the
band, the builder, the scene test.

Checks: `SceneTests.ScrapeTableWorks` (no error; a synthetic pointer
dragged along the bar makes a contact whose position follows it and
whose excitation peak is non-zero; **Drop** gives `Struck` events);
two marbles made to land in different physics steps of one frame give
strikes whose frames differ by the steps' spacing in samples, within
one sample (the time offset of §5.7, confirmed or corrected); the
sliding contact, or the stop rule's outcome; ten seconds of the scene
with drops equal to the offline render of its recorded events; no late
event; captures while marbles land, opened and described.

**Hand-over note** (checkpoint): the three new scenes and the
resonator: what to open, what to try, the patches, what the machine
could not judge.

**Docs:** `Demos.md`: the scene's row and section; `Design.md` §9.4
(time offsets from physics: built, with the measured spacing);
`Backlog.md`: the sliding contact if it was dropped; the owner's check.

### Stage F: the build and the close

#### M16: the scene menu and the builds

§5.8.

Checks: `SceneTests.SceneMenuSwitches`: from `SynthPlay`, each scene is
loaded through the menu's model, reports audio blocks and logs no
error, and the way back works; the phone layout's checks of phase 3,
M5 at the three sizes, with the Scenes button (or its fallback);
`SynthPlay`'s full panel at 1920 × 1080 and 1280 × 720 as before, with
the button; the Windows player built, started with `-soundMeasure 60`,
its line read (no late event); the APK built, its size and build time
recorded; `adb devices`: if a device is attached, install, start, and
read `adb logcat` for errors, and say so; if not, say it was not run.
The build's reserialised settings files are discarded, as before.

**Hand-over note** (checkpoint): how to install, the menu, what to try
with several fingers in each scene.

**Docs:** `Demos.md` §2 (the menu, the build list), §3 (the build
sections: what the APK and the player now hold, the new menu item
names), §9 and §10; `Design.md` §2.12; `Backlog.md` §1: the phone
checks for the new scenes, §2: `SampleScene` is now one of five in the
Build Settings.

#### M17: phase report and close-out

Write the phase summary at the top of §9: what was built, each **Done
when** criterion with its numbers, each owner check and its state,
deviations, and what phase 5 should reconsider (among them: whether
the offsets should reach more than ten destinations, whether streams
want extrapolation to lose their interval of delay, friction feedback
on the modal bank, the XR hand).

**Docs** (the repository's `AGENTS.md`, rule 3, in the same change):
- move this plan to `Done/`, keeping its name; fix every link to it
  (search the repository for `Phase4-FineGrainedControl`);
- `Design.md`: read it through against the code; the status line, the
  test counts (§2.1), §13.4;
- `Demos.md`: every scene checked and the status line dated; the APK
  rebuilt, and whether it was run on a device;
- `Backlog.md`: the first item (this plan) removed; what the phase left
  open, deferred or unverified added in its band with source "P4"; the
  owner checks of §7 still open;
- `Overview.md`: the phase table, §2.3 (control beyond MIDI: what now
  exists), §4 (a finding on streams and zipper noise) and §6 (item 3
  done; what comes next).

## 7. Checks only the owner can make

List these in the log as open until the owner reports. Do not mark one
as passed on the owner's behalf. At each milestone that names one, add
it to `Backlog.md` §1.

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D18 (§2.2) |
| M4 | Optional: drive a voice from a script of your own with the ten-line example of the hand-over note |
| M8 | Listen to `VoiceSwarm` for a minute: **is there any zipper noise or stepping** as the bodies move, on pitch, cutoff, level or pan? Do the bodies' sizes and colours follow what is heard? Tune the mapping's ranges |
| M10 | `TouchSurface` with a mouse: one voice follows the pointer smoothly. On the phone (after M16): several fingers, each its own voice; whether two octaves across the pad, ±3 octaves of cutoff and level from speed feel right; whether the delay of a stream (one frame on top of the margin) is felt |
| M13 | Judge the three resonator patches and the ranges of its parameters. Turn the volume down first: it has not been heard |
| M14 | Scrape and tap the resonator on the pad: does the sound follow the hand's speed without steps; is a still finger silent; do taps land when they are made |
| M15 | `ScrapeTable`: scrape the bar with the pointer; drop marbles: do strikes match what is seen; is the sliding contact worth keeping |
| M16 | Install the APK; move between the scenes from the menu; the Scenes button's place in `SynthPlay`'s band |
| M16 onwards | Confirm or refuse each Android-only shortcut the agent proposes (rule 10) |

The checks of phases 2 and 3 in `Backlog.md` §1 stay open alongside
these.

## 8. Working method and hand-over

As phase 3 §8, with these changes.

- **Starting.** Read §9 for the first milestone not marked done. If an
  Editor is open on `Unity/`, follow the owner's Editor rule
  (phase 2 §3, rule 6). The project is shared with the other sections:
  an open Editor may be another session's; never start a second one.
- **Order.** Milestones run in order, except: M9 (the pad control) may
  be built at any point after M0; M7 (band energies) at any point
  after M5; M11 (the primitives) at any point after M1. M13's
  extraction of the base class is done, tested and recorded before the
  resonator's host is written.
- **Checkpoints** (D17). At M4, M10, M15 and M16, write the hand-over
  note and go on, unless the owner has asked to stop.
- **Commits.** Only when the owner asks. If asked to commit per stage,
  commit the sound files of `Unity/` and `Docs/Sound/` only.
- **Log entry format** (phase 2's):

  ```text
  ### Mn: title (date)  Done | Partly done | Stopped
  Built: files and what they hold.
  Verified by machine: each check, with its numbers and conditions.
  Captures: each image looked at, and what it shows.
  Docs: each document and section changed.
  Owner checks open: ...
  Deviations: ...
  Notes for the next milestone: ...
  ```

- **When the plan is wrong.** Do the smallest thing that keeps the
  milestone's purpose, record it under Deviations and correct this
  document. If the change touches a decision of §2.1 or a rule of §3,
  stop and ask the owner. A default of §2.2 may be changed by the owner
  at any time; the agent changes one only with the owner's word.

## 9. Implementation log

State at hand-over (2026-12-15): phase 3 is in progress. Its M0 to M6
are built and committed (`ecd3063`, the latest commit on `dev`); M7 to
M17 are not built. This plan was written against that commit. The
owner answered the questions of §2.1 on 2026-12-15; the defaults of
§2.2 are not confirmed. No Editor was checked for being open on
`SoundSynthesis`, and no Android device was checked for.

Later on 2026-12-15, after this plan was written: the owner merged
`SoundSynthesis/` and `ReactiveGeometry/` into one project, `Unity/`,
and set every `com.sonosthesia.*` package to 2.0.0 (Design §4.8,
§13.7; phase 3's log, "Between M6 and M7"). The paths of this plan were
changed to `Unity/`; nothing else in it changed.

On the same day, when this plan was written: `Backlog.md` (the
"Fine-grained control" item moved here, this plan named after phase 3
in §3, a decision row for §2.2), `Overview.md` (the documents table,
§5 and §6) and `Design.md` (the header, §13.6) were updated to show
phase 4 as planned. M0 changes "planned" to "in progress".
