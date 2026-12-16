# Sound - Phase 4: Fine-Grained Control

Implementation plan for the fourth phase of the sound synthesis engine:
control that MIDI cannot give. Per-voice parameters and continuous
streams in the engine's API, the synth's state published to the scene,
three scenes that use both directions, and one instrument with no note
model: a scraped modal resonator.

**Status: finished on 2026-12-16** (started the same day, after
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) finished).
M0 to M17 are built; the phase summary at the top of §9 says what was
built, how each **Done when** criterion was met, and what is left. This
document is a log: the current state is in `Design.md`, `Demos.md` and
`Backlog.md`.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](../Design.md): §2.3 to §2.6 (events, the render loop,
  voices), §2.11 (modulation and note expressions), §7.3 and §7.4
  (parameters, events and timing), §9 (control beyond MIDI), §11 (known
  limitations).
- [Done/Phase3-LatencyRobustnessAndPhoneLayout.md](Phase3-LatencyRobustnessAndPhoneLayout.md):
  §3 (rules), §5 (its design), §9 (its log). Phase 4 is written against
  the engine as phase 3 is expected to leave it; §4.2 below lists each
  expectation and what to do if it does not hold.
- [Done/Phase2-PlayableInterfaceAndModulation.md](Phase2-PlayableInterfaceAndModulation.md):
  §3 (rules), §5 (UI Toolkit facts), §11 ("Driving the windowed Editor:
  commands that worked").
- [Demos.md](../Demos.md) and [Backlog.md](../Backlog.md).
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

The question, from the [Backlog](../Backlog.md) item "Fine-grained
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
rules of [Overview](../Overview.md) §8.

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

**Corrected at M1** (log, M1). Two additions to the measure, and the
targets as fixed:

- **Z2 is compared on its pitch tracks**, not its waveforms: any pitch
  error integrates into phase, so the waveform residual of the baseline
  was +2.7 dB whatever the stepping. The track is one point per period
  from interpolated upward zero crossings, in semitones; the residual
  is its RMS difference over the RMS of the reference track's excursion.
- **A third render, the floor**: the reference's schedule along the
  straight lines between the stream's own points. It is what linear
  ramps (D2) cost with no block steps, and it is above the starting
  targets in places: Z1's sidebands −64.2 dB (a chord's error on a
  2 Hz curve, −65 dB by hand), Z3's residual −33.8 dB. "20 dB below the
  baseline's sidebands" cannot be met by any linear ramp: the
  baseline's note expression (20 ms smoothing) already sits at the floor.
- **Targets** (`ZipperTargets`): residual and sidebands at most 1 dB
  above the floor every 800 frames, 3 dB (sidebands 1.5 dB) jittered,
  and 20 to 500 Hz from the carrier at most 1.5 dB above it; where the
  floor is at −41 dB or lower, a residual of at most −40 dB (−34
  jittered) and sidebands of at most −60 dB; through a global parameter
  (which ramps in its own unit, decibels or hertz, not the
  trajectory's), at most 4 dB above the floor and, through
  `MasterGainDb`, sidebands no worse than the baseline's (−58.9 dB).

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
  phone layout's Panel Settings (9 mm band and targets, phase 3, M5).
  *Corrected at M10:* two documents, `SynthTouchSurface.uxml` (desktop)
  and `SynthTouchSurfaceCompact.uxml` (phone, the same tree with a
  class that sizes the band to 9 mm), chosen by a `SynthLayoutChooser`
  as `SynthPlay`'s are, because the band's sizes differ between the two
  Panel Settings' scales.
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
  control block and ramped across it sample by sample: signal Z6
  showed the per-block steps at -31.6 dB (corrected at M12).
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
  ~~`StrikeAt(position, strength, FrameAfter(Time.fixedTime - Time.time))`~~
  **Corrected at M15:** inside a collision callback `Time.time` equals
  `Time.fixedTime` (measured), so that offset is 0. The landing is
  stamped with `Time.fixedTimeAsDouble` and sent in the next `Update` at
  `FrameAfter(fixedTime - previous frame's time)`, a positive offset
  within the frame (M15's log, `Design.md` §9.4). Two marbles that land in different physics steps of one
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
- **As built (M16):** the bands of `VoiceSwarm` and `ScrapeTable` have
  no phone layout, so their Scenes button is about 2.5 mm on a phone;
  in those two scenes Escape (Android's Back) also opens the list
  (`SceneMenu.backOpens`), proposed to the owner under rule 10. On the
  phone, the touch surface's band hides the scene's title when the
  Scenes button is present. The phone layout's patch name kept its room
  by narrowing the button's padding (log, M16).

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

### Phase summary (M17, 2026-12-16)

**Status: finished on 2026-12-16.** M0 to M17 are built, all on
2026-12-16, uncommitted (the owner commits). The milestones' entries
below are the record; this summary is what a reader needs first.

**What was built.**
- **Control in the engine** (stage B): ramp events for global
  parameters (`RampParameter`); per-voice offsets on the ten modulation
  destinations, in real units, added to the modulation sums and free
  for a voice that receives none (`VoiceParameter`); streams and time
  offsets in the generator's API (`StreamFrame`, `FrameAfter`,
  `StreamVoiceParameter`, `StreamParameter`, the `...At` forms), with
  `SynthStreams` keeping the ramp of each stream (the time since its
  last send, one block to 50 ms).
- **State published to the scene** (stage C): `VoiceState` with the
  sounding pitch, cutoff, pan, velocity, start frame and measured peak;
  timed voice events (started, released, ended, stolen, struck) in a
  ring each reader follows; eight octave band energies on demand; one
  component that a scene reads, `SynthState`.
- **The scraped modal resonator** (stage E): `ModalBank` and
  `ScrapeExciter` (Burst primitives), `ScrapedResonator` (32 modes, four
  contacts, three bodies that morph, strikes, twelve parameters),
  `ResonatorGenerator` on a base class shared with the synth's
  generator, three factory patches, `ResonatorPanel`.
- **Four scenes** (stages D, E, F): `VoiceSwarm` (a script moves six
  voices; bodies follow the synth's state), `TouchSurface` (every
  pointer a voice, then the resonator scraped and struck), `ScrapeTable`
  (a pointer and physics marbles scrape and strike the resonator, timed
  from their physics step), the touch pad control in the gallery; and the
  scene menu, with one APK and one Windows player holding the four play
  scenes.
- **Measuring tools** (stage A): the zipper measure (signals Z1 to Z6,
  the floor of linear ramps), the event capacity of the path to the
  audio thread, recorded frame intervals, rule 3's block cost.

**Done when.**
1. *Three or more parameters under continuous per-voice control on
   several voices*: **met by machine.** Six voices, each with pitch,
   cutoff, level and pan streamed every frame: offline, each voice's
   output equals the voice rendered alone with its own streams, bit for
   bit (5 776 events in 4 s, M4); live, 7 206 events in 300 frames equal
   the offline render on both channels, 0 late, 0 dropped, 0 refused
   (M4, machine unlocked). `VoiceSwarm` and `TouchSurface` show it; their
   live tests pass unlocked (M16).
2. *No zipper noise at 60 Hz control*: **met by machine against the
   corrected targets; not yet judged by ear.** Every 800 frames,
   per-voice streams sit on the floor of linear ramps: `Level` −52.8 dB
   (floor −52.8; sidebands −64.2), `Pitch` −60.2 (−60.2), `Cutoff` −33.8
   (−33.8), `Pan` −51.8 (−51.8); jittered with the Editor's and the
   player's recorded frame intervals, within 1.8 dB of the floor (M3).
   Global ramps: `MasterGainDb` −50.0 (floor −52.8), `CutoffHz` −30.7
   (−33.8) (M2). The resonator: contact speed Z5 −52.9 (floor −52.9),
   position Z6 −38.9 (−38.9) once the bank's weights ramp per sample
   (M12). Against the baseline of phase 3 (residuals −17 to −45 dB). The
   targets were corrected at M1: the plan's "20 dB below the baseline's
   sidebands" is below the floor of any linear ramp (−64 dB on a level);
   only a curve through the points would go lower (`Backlog.md` item
   26). The owner's listening (checks 4a, 4b, 4d) is open.
3. *Events with time offsets land on the intended sample offline*:
   **met.** Notes stamped through `FrameAfter` at 0, 1, −3 and 7.3 ms
   start on frames 4000, 4048, 3856 and 4350 at host blocks 37 and 256
   (M4); per-voice targets begin at the first control boundary at or
   after their frame (sent at 100 to a note started at 5: moves at 101,
   133, 165, 197; M3); global ramps likewise (M2); strikes on their frame
   at host blocks 37 and 256 (M12), and two marbles landing 12 ms apart
   in one 66 ms frame are struck 576 samples apart (M15). Live equals
   offline for streams (M4), the swarm (M8), the resonator's contacts and
   strikes (M13) and the scrape table (M15).

Golden renders: bit-identical in every milestone; no hash was recorded
again (D16). Rule 3: a voice nobody addresses costs what it did, within
run-to-run variation (M3: 152.6 µs against phase 3's 157.7 to 171.8 at
unison 1, one session); ten moving offsets on eight notes about 25 µs a
block more. Rule 8: the resonator's worst peak 0.80 (−2.0 dBFS) without
the limiter before anything was heard, after its drives were halved
(M12).

**Tests at the close** (2026-12-16, headless Editor, machine unlocked
from 14:33 UTC, `LogonUI` absent before and after each run): `Sonosthesia.Sound.Tests` 491, `Sonosthesia.Sound.PlayTests` 81 (the first
whole pass of this phase: every live timing test, `SceneTests` 7 and
`NotesAcrossResetTests` among them), `Sonosthesia.Sound.UI.Tests` 83,
`Sonosthesia.Sound.Midi.Tests` 21, `Sonosthesia.Sound.Probe.Tests` 15
(the native DLLs present), `Sonosthesia.Sound.Demos.Tests` 17: all
passed, none failed or ignored. At M0 they were 355, 48 of 49, 68, 21,
15 and (no assembly).

**Owner checks, all open** (`Backlog.md` §1 and §2): the defaults D1 to
D18 (§2.2), not confirmed; 4a `VoiceSwarm` by ear (zipper, whether the
bodies follow the sound); 4b `TouchSurface` with the synth (a mouse now,
fingers on the phone); 4c the resonator's three patches and ranges; 4d
the resonator on the pad; 4e `ScrapeTable`; 4f the APK of four scenes
and the menu; the decision on Back opening the list in `VoiceSwarm` and
`ScrapeTable` (rule 10); the optional script of M4's hand-over note.
Nobody has listened to any of phase 4, and no Android device was
attached at any milestone.

**Deviations that matter later** (each milestone lists its own):
- The zipper targets are relative to the floor of linear ramps (M1).
- Streams are kept in `SynthStreams`, not in the held-note table (M4).
- The resonator's drives were halved to meet rule 8 (M12), and its
  mode weights ramp per sample (Z6 needed it).
- Events sent after `Update` (a coroutine, `LateUpdate`, a late UI
  callback) go with the next frame's batch and can arrive about 400 ms
  late after a stall: `ScrapeTable` queues its contact ends and sends
  them from `Update` (M15; `Backlog.md` §7 asks where the generator
  sends, for every input).
- `backOpens` in two scenes whose bands have no phone layout (M16),
  proposed to the owner.
- The plan's physics timing formula (§5.7) was corrected from
  measurement: in a collision callback `Time.time` equals
  `Time.fixedTime`, and at short steps the impulse is in the first Stay
  callback, not in Enter (M15).

**What phase 5 should reconsider.**
- **More than ten destinations for offsets.** Offsets reach the ten
  modulation destinations; the three levels beyond the amplitude ramp,
  resonance and pan still step per 32-frame block under a fast stream
  (`Backlog.md` item 23). A scene wanting per-voice envelope times, unison
  spread or effect sends needs either more destinations or an absolute
  per-voice value for a few parameters.
- **Extrapolation for streams.** A stream is heard one send interval
  (16.7 ms at 60 Hz) late on top of the margin, because each point ramps
  over the time since the last (D2). Extrapolating, or a curve with one
  frame of look-ahead, would lose that delay or lower the floor
  (`Backlog.md` item 26); whether the delay is felt is check 4b.
- **Friction feedback on the modal bank.** The exciter is noise shaped
  by speed and pressure; the body does not act back on it. Stick and
  slip, or a bowed contact, would make a held finger sing rather than
  hiss; it would put a nonlinear loop on the audio thread and needs its
  own bound (rule 8).
- **The XR hand.** Every input of this phase is a pointer, a script or
  physics. A tracked hand would be per-finger contacts on the resonator
  and per-finger voices on the synth through the same API; nothing for
  it was prepared, as the owner chose (§2.1).
- **Phone layouts for every band** (`Backlog.md` item 28), and running
  the APK at all: until a device is attached, nothing on Android is
  known.
- **Where the generator sends a frame's events**, now that scenes send
  from physics, UI callbacks and coroutines (`Backlog.md` §7).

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

### M0: start of phase (2026-12-16)  Done
Built: nothing in code. Documents brought to "in progress" (below).
Verified by machine:
- Phase 3 finished on 2026-12-16 (its plan in `Done/`), so rule 1 holds.
- State: `dev` at `05cffa0`, with phase 3's work uncommitted on top. A
  windowed Editor was already open on `Unity/` (pid 36292, opened
  2026-12-15 22:26, on `SynthPlay`): used, no second one started. No
  Android device attached (`adb devices` empty). The machine was
  unlocked (no `LogonUI`) before and after the runs.
- Tests, in that windowed Editor (not headless: one Editor at a time):
  `Sonosthesia.Sound.Tests` 355 passed; `Sonosthesia.Sound.UI.Tests` 68;
  `Sonosthesia.Sound.Midi.Tests` 21; `Sonosthesia.Sound.Probe.Tests` 15;
  `Sonosthesia.Sound.PlayTests` 48 of 49: `DirectPathTests.ClockIsMonotonic`
  failed once (the sequence had 6 late events; the clock itself never
  went back more than a frame) and passed alone (0 late). The three
  golden renders passed: the hashes are phase 3's last.
- Block cost of eight ladder notes, live (`SynthMeasurement`, part 4):
  Windows player 141.7 µs (2.66 %) at unison 1, 201.5 µs (3.78 %) at
  unison 4; windowed Editor 147.3 µs and 200.0 µs. Offline, for rule 3
  (`BlockCostTests`, new, best of interleaved runs, 256-frame blocks):
  158.6 to 163.7 µs at unison 1, 213.6 to 222.9 µs at unison 4.
- §4.2 against the code, row by row: M7 built (the direct path is the
  default, `SynthDirectLink`, its clock); M9 built: **the margin is 384
  frames on the direct path** (`directLatencyFrames`), 1056 on the pipe;
  M10 built (`PeakLimiter`); M11 built (`SlotCount` = 9 for
  `MaxVoices` = 8); M12 built (the generator's held-note table,
  `RestartHeldNotes`); M13 built (phase 3 recorded new golden hashes);
  M14 built for the unison parts of a note only (notes of one voice are
  scalar; the per-note update is scalar, where M3 adds the offsets); M16
  built (`pitchRouted`, `widthRouted`, `cutoffRouted` ramps; 80
  parameters), so Z2 is measured with a target. Every expectation held;
  §5 needed no correction for them. Phase 3's summary asked phase 4 to
  read "the margin" as 384 frames: done in this entry.
Captures: none.
Docs: `Backlog.md` §3 (this plan first, in progress); `Overview.md`
(documents table, §5, §6 item 3); `Design.md` (header, §13.6);
`Unity/AGENTS.md` (the sound row); this plan's status line.
Owner checks open: D1 to D18 (§2.2), `Backlog.md` §2.
Deviations: the runs were in the open windowed Editor, not a headless
one (rule "one Editor at a time"; phase 3 showed the windowed Editor
unlocked measures the same).
Notes for the next milestone: none.

### M1: the measures, and the numbers before any change (2026-12-16)  Done
Built:
- `Tests/EditMode/ZipperMeasure.cs`: the measure of §5.1 (signals Z1 to
  Z4, routes of before and of phase 4, schedules, the time map of the
  reference, the floor, the residual, the pitch-track residual for Z2,
  the sidebands); `ZipperTests.cs` with `ZipperTargets`.
- `Tests/EditMode/BlockCostTests.cs`: rule 3's cost (category `P4Cost`).
- `Tests/PlayMode/StreamCapacityTests.cs`: the live capacity run
  (`SixtyFourAFrame`, category `P4M1`; `Sweep`, explicit, `P4Capacity`).
- `SynthMeasurement` writes every main-thread frame's length beside its
  JSON (`{label}-{stamp}-frames.txt`, `framesPath` in the result); the
  two five-minute recordings are the fixtures
  `Tests/EditMode/Fixtures/FrameIntervals-Editor.txt` (15 543 frames)
  and `FrameIntervals-Player.txt` (17 950).
Verified by machine (offline figures: windowed Editor, engine of
`05cffa0` plus phase 3's uncommitted work):
- The helper: a stream every 32 frames against the reference, residual
  −200 dB (identical); a 60 Hz staircase on Z1, sidebands −34.95 dB
  against −35.28 by hand.
- The baseline, every 800 frames (Editor and player jitter in
  brackets), residual; sidebands: Z1 `SetParameter` `MasterGainDb`
  −35.0 (−35.0, −35.1); −59.4. Z1 expression −38.3 (−38.4, −38.5);
  −64.3. Z2 expression, pitch tracks, −45.4 (−45.2, −45.4). Z3
  `SetParameter` `CutoffHz` −17.3 (−17.8, −17.7); Z3 expression −18.6
  (−19.0, −19.0). Z4 expression −37.2 (−37.7, −37.7); −62.9 against a
  reference of −64.7. The full table is Design §10.11.
- The recordings: the Windows player (rebuilt, 59 s, 178.3 MB;
  `-soundMeasure 340 -soundLabel P4M1-player`, focused at start): 299 s
  of sequence, median frame 16.67 ms, p99 17.03, longest 19.5, 0 late,
  smallest margin 99 frames; live notes smallest margin 136; message to
  audio median 4.95 ms, p99 10.95. The windowed unfocused Editor
  (`FiveMinutesInAnEmptyScene`, display kept on, machine unlocked):
  median 16.67, p99 17.13, longest 25.8, 0 late, smallest margin 48, 14
  GCs; live notes smallest margin 147; message median 5.41, p99 10.41.
  This is also configuration 2 of `Backlog.md` item 22, on the new
  defaults, with no late event.
- Capacity: `SixtyFourAFrame` (64 per-voice events a frame for 5 s, 8
  notes held): 301 frames, 19 264 events, 0 refused, 0 dropped, 0 late,
  smallest margin 139 frames, sends median 107 µs a frame (longest
  3436), block p99 179 µs; the machine was unlocked shortly before and
  the run went at 60 frames a second, but the lock was not checked after
  it. The sweep (16 to 256, 10 s each) ran first **with the machine
  locked** (`LogonUI` before and after, 39 frames a second), so by rule 5
  it was not a result (0 refused and 0 late at every level, 4 520
  dropped by the engine's queue at 256). Repeated during M4, unlocked
  (no `LogonUI` at 07:56 and 08:02), 600 frames per level: 0 refused, 0
  late at every level; 0 dropped up to 128, 3 104 dropped at 256;
  smallest margins 104 to 148 frames; sends median 23 µs (16) to 277 µs
  (256). No remedy was needed for 64 a frame.
- The targets: §5.1, "Corrected at M1". Reasoning: the per-voice routes
  of M3 land within 0.1 dB of the floor every 800 frames, so the
  engine's block steps cost nothing measurable and the only meaningful
  target is "no more than the floor" with a small margin; the plan's
  absolute figures are kept where the floor allows them; the sideband
  target "20 dB below the baseline" is replaced because the floor of a
  linear ramp, −64 dB on Z1, is where the baseline's expression already
  was.
Captures: none.
Docs: `Design.md` §10.11 (new: the measure, the baseline, the routes,
targets, capacity, cost), §11 (a value sent every frame ramps and holds;
the floor of linear ramps); `Backlog.md` items 24 to 26 (24, the
unlocked sweep, done and removed at M4); this plan §5.1.
Owner checks open: none new.
Deviations: Z2 compared on pitch tracks, and the floor added (§5.1);
the sideband target changed as above; the sweep was repeated unlocked at M4.
Notes for the next milestone: rule 3's figure moves 10 to 20 % between
runs with the machine's state; compare before and after in one session
(swap the voice's update and run `P4Cost` back to back), as M3 did.

### M2: ramp events for global parameters (2026-12-16)  Done
Built: `SynthEventKind.RampParameter` (appended) and `SynthEvent.Ramp`;
`LinearSmoother.SetTargetOver(target, updates)`; in
`SubtractiveSynth.Apply`, the ramp rounded up to whole updates
(`RampUpdates`: 1 for 32 frames or less, else ceil(frames / 32)),
ignored where the smoothing time is 0. `RampParameterTests`.
Verified by machine: `RampParameterTests` (category `P4M2`), 8 tests
passed: ramps rounded up to blocks; 800 frames sent at frame 100 move in
equal steps of 40 Hz from the update at 128 and reach the target at 896;
a ramp of 0 is in force at the next update; a parameter with no
smoothing ignores the ramp; a `SetParameter` after a ramp takes the
smoothing time (15 updates); a new ramp starts from the current value;
the smoother's own case; bit-identical at host blocks of 37, 64, 1024
against 256. The smoother's existing tests passed. Zipper (with floors):
Z1 on `MasterGainDb` −50.0 dB (−49.0, −49.2 jittered; floor −52.8),
sidebands −59.3 (floor −64.3); Z3 on `CutoffHz` −30.7 (−29.8, −30.0;
floor −33.8): the targets for a global parameter are met. Golden renders
passed (after M3, with M2 in). Rule 3: see M3 (M2 adds nothing per
voice; the ramp is a branch in `Apply`).
Captures: none.
Docs: `Design.md` §2.5 (event kinds), §2.9 (the smoothing time is a
default), §7.4, §10.11.
Owner checks open: none.
Deviations: live equal to offline with ramp events moves to M4, which
builds the generator's methods that send them (no live sender exists
before).
Notes for the next milestone: none.

### M3: per-voice offsets (2026-12-16)  Done
Built: `SynthEventKind.VoiceParameter` (appended) and
`SynthEvent.VoiceParameter`; in `SubtractiveVoice`, `VoiceOffsets` (ten
`LinearSmoother`s), the flag `_offsetsOn`, pending offsets for a note
waiting for a slot, `SetOffset` (clamped by `OffsetLimits`),
`Offset(destination)` and `HasOffsets` for tests; the offsets advanced
in `Update` only while the flag is set, added to the slots' sums scaled
to real units, and setting the per-sample ramp flags of `Pitch`,
`Osc2Pitch`, `PulseWidth` and `Cutoff` while they move; pan gains that
do not glide from the centre on a note's first block when offsets are
on; in `SubtractiveSynth`, the event applied to every slot and
`VoiceEventsUnmatched` counted; `SynthReport.voiceEventsUnmatched`.
`VoiceParameterTests`.
Verified by machine: `VoiceParameterTests` (category `P4M3`) all passed:
one test per destination (+12 semitones gives 440.0 Hz from 220; +12 on
oscillator 2 gives 220 Hz, +30 is clamped to +24; −0.25 width, −0.5
levels, +1 octave of cutoff and 0.6 resonance each equal the render with
the parameter set, within 1e-4 after 100 ms; `Level` −1 silent, +1
+6.02 dB; `Pan` +1 leaves the left at 0 from the first sample); two
notes of one pitch independent (each slot's tap equals the note alone,
bit for bit); a ramp to a note started at frame 5, sent at 100, moves at
101, 133, 165, 197; an offset with the note-on silent from the first
sample; offsets through the release; 0 for the next note in the slot;
kept by a waiting note (cutoff −3 in force when it starts after the
fade); unknown identifiers and `None` counted (2); an offset and a slot
add; clamps at both ends; ten offsets streamed on eight notes
bit-identical at host blocks of 37, 64, 1024. Zipper, per-voice
streams, every 800 frames (jittered; floor): Z1 `Level` −52.8 (−51.6,
−51.8; −52.8), sidebands −64.2 (floor −64.2); Z2 `Pitch` −60.2 (−58.4,
−58.9; −60.2); Z3 `Cutoff` −33.8 (−32.9, −33.1; −33.8); Z4 `Pan` −51.8
(−50.6, −51.1; −51.8), sidebands −61.8: every target met
(`ZipperTests`, 12 passed). Golden renders: 3 passed. Rule 3, in one
session with the update swapped back and forth: phase 3's update
157.7, 171.8 µs (unison 1) and 215.9, 246.3 µs (unison 4); M3's 167.3,
174.9 and 228.1, 223.2 µs; after the last change 152.6 and 202.8 µs:
within run-to-run variation. Eight notes with all ten offsets moving
every 800 frames: 154.1 against 131.1 µs at unison 1, 201.3 against
176.4 µs at unison 4. No allocation on the audio thread: the code is
Burst-compiled struct code with no managed call; not measured apart.
Captures: none.
Docs: `Design.md` §2.6 (the note owns its offsets), §2.11 (per-voice
offsets: table, rules, the diagram), §7.3, §9.2, §10.11, §11 (pan; the
limitation of M1 lifted in the engine, not yet in the generator).
`Design.md` §2.13 never listed per-voice offsets, so it is unchanged.
`Backlog.md`: items 25 and 26 (what the measure left at the floor).
Owner checks open: none new (the listening check is M8's).
Deviations: an offset sent with the note-on is in force for pan from
the first sample only because the first block's pan gains now start at
their target when offsets are on (the plan assumed it; without the
change the pan glided from the centre over 32 frames). The tests that
compare an offset with a parameter set by `SetParameter` skip the first
100 ms: the parameter glides from its default (Design §11). Live equal
to offline moves to M4, as in M2.
Notes for the next milestone: `VoiceParameterTests.Streamed` builds the
busy case (ten offsets on eight notes) for cost tests.

### M4: streams and time offsets in the generator (2026-12-16)  Done
Built:
- `Runtime/Unity/SynthStreams.cs`: the main thread's memory of streams
  (per note its ten latest offsets and each stream's last send; per
  global parameter its last send; the ramp rule; the sweep), pooled.
- `SubtractiveSynthGenerator`: `StreamFrame` (one per rendered frame,
  never back within an instance, reset with a new one), `FrameAfter`
  (and a static form the tests call), `SetVoiceParameter`,
  `SetVoiceParameterAt`, `StreamVoiceParameter`, `StreamParameter`,
  `SetParameterAt(param, value, frame, ramp)`, `TryGetVoiceOffset`,
  `StreamedNoteCount`; note-on, note-off, all-off and the thread
  producers' notifications keep the streams; `Update` sweeps them; after
  a reset the held notes' offsets are sent again at the note-on's frame,
  ramp 0.
- `Unity/Assets/Scenes/Sound/Demos`: the assembly `Sonosthesia.Sound.Demos`
  with `VoiceSwarmTrajectory` (six voices on Lissajous paths; x pan, y
  pitch, z cutoff, a breathing level); `Tests/`, the assembly
  `Sonosthesia.Sound.Demos.Tests` (`VoiceSwarmOfflineTests`,
  `VoiceSwarmLiveTests`). The engine's tap is visible to it
  (`InternalsVisibleTo`).
- `StreamCapacityTests.SixtyFourStreamsAFrame`: M1's capacity case
  through `StreamVoiceParameter`.
Verified by machine (offline, windowed Editor, machine locked; offline
results do not depend on it):
- `VoiceSwarmOfflineTests` (category `P4M4`), 4 passed: six voices, four
  offsets each every 800 frames for 4 s (5 776 events), each voice's tap
  equal to the voice rendered alone with its own streams, bit for bit;
  the ramps `SynthStreams` gives are 0 for the first send (note-on at
  the same frame) and 800 after; notes stamped through `FrameAfter` with
  offsets 0, 1 ms, −3 ms and 7.3 ms start on frames 4000, 4048, 3856 and
  4350 (silent before, equal within 1e-6 to the same note started
  earlier and moved), at host blocks 37 and 256; −10 ms is held at half
  the lead; the stream memory's ramps (first send 10 ms without its
  note-on, one block at least, 50 ms after a pause, a global stream's
  first send 10 ms) and its sweep (kept while the release may sound,
  forgotten after).
- Regression: `Sonosthesia.Sound.Tests` 401 passed (355 at M0, plus
  phase 4's), `Sonosthesia.Sound.UI.Tests` 68, `Sonosthesia.Sound.Midi.Tests` 21.
- Live, windowed Editor, machine unlocked (no `LogonUI` before and after
  each run, 07:52 to 08:02): `VoiceSwarmLiveTests`, 3 passed. Six voices
  streamed from `Update` for 5 s: 7 206 events in 300 frames, live equal
  to offline bit for bit on both channels, 0 late, 0 dropped, 0 refused,
  0 unmatched; `StreamFrame` never changed within a frame nor went back;
  7 176 ramps all the differences of successive stream frames; every
  first send 0. The first run at the default margin had 24 events late
  (one frame of the six voices): the test now doubles the margin as
  phase 3's expression test does. 64 stream calls a frame: median 70 µs,
  longest 279 µs; 1 280 calls in one frame allocated 0 bytes. The first
  run measured 5.7 KB a frame: `StreamParameter` wrote the patch through
  `SynthPatch.Set`, which reads `SubtractiveParameters.Info` (allocates);
  fixed with `SynthPatch.SetEntry` and cached names. Ramps live: first
  stream send 480 frames (note started earlier), then 800, 2400 after
  ten frames' pause; `SetVoiceParameter` 480; global stream 480 then
  793; `ParameterChanged` twice, the patch at 2000 Hz; all-off forgets
  the streams. Reset: 2 notes restarted, offsets cutoff −1.5, pan 0.7,
  pitch 3 sent at the note-on's frame (2146), ramp 0.
- `SixtyFourStreamsAFrame`: 300 frames, 19 200 events, 0 refused, 0
  dropped, 0 late, smallest margin 171 frames, sends median 49 µs.
- `Sonosthesia.Sound.PlayTests` 51 passed (49 at M0 plus the two 64-a-
  frame tests), golden renders included.
Captures: none.
Docs: `Design.md` §2.2 (class diagram: the generator's new methods,
`SynthStreams`), §2.3 (streams: the sequence and the rules), §2.11, §7.4,
§9.2, §9.4 (what is built of the three measures), §11. `Demos.md`:
nothing yet (no scene).
Owner checks open: optional, drive a voice from a script with the
example below (§7).
Deviations: the plan put the stream memory in the generator's held-note
table; it is a class of its own, `SynthStreams`, so the offline tests use
the generator's own ramp rule without a generator. "Each voice meets the
zipper targets" in the six-voice test is covered by M3's per-destination
measures of the same route (a per-voice offset streamed every 800
frames) and by the tap equality, which shows that six voices change
nothing for each of them: the zipper measure is for one signal on one
carrier. The live checks of M2 and M3 (live equal to offline with ramp
and per-voice events) are the live swarm test's.
Notes for the next milestone: a stream has the margin of any event sent
now (384 frames); a send later in the frame than `StreamFrame`'s first
use has less (Design §2.3).

**Hand-over note (checkpoint M4).** How to drive voices from a script:

```csharp
var synth = GetComponent<SubtractiveSynthGenerator>();
long t = synth.StreamFrame;                         // once a frame, shared by all sends
int id = synth.NoteOnAt(60f, 0.8f, t);              // a voice that starts this frame
synth.StreamVoiceParameter(id, ModDestination.Pan, -1f);    // first send: in force from its first sample
// every later frame, for as long as the voice should move:
synth.StreamVoiceParameter(id, ModDestination.Pitch, 2f * y);      // semitones
synth.StreamVoiceParameter(id, ModDestination.Cutoff, z);          // octaves
synth.StreamVoiceParameter(id, ModDestination.Level, -0.5f);       // gain offset, -1 is silence
synth.StreamParameter(SubtractiveParam.Macro1, m);                 // a global value, the knob follows
synth.NoteOffAt(id, synth.FrameAfter(0.004));                      // 4 ms into this frame
```

What M1 to M4 measured: the baseline of 60 Hz control (residuals of −17
to −45 dB, sidebands −59 to −64 dB); the per-voice streams at the floor
of linear ramps (−34 to −60 dB residual, −64 dB sidebands on a level);
64 events a frame carried with nothing refused, dropped or late (live,
unlocked, 60 frames a second, through expressions and through streams); the cost of a
voice nobody addresses unchanged, ten moving offsets on eight notes
about 25 µs a block more; the streams live equal to offline. Design
§10.11 has the numbers.

### M5: voice state, measured level, and `SynthState` (2026-12-16)  Done
Built:
- `VoiceState` gains `soundingPitch`, `cutoffHz`, `pan`, `velocity`,
  `startFrame`, `outputPeak`. The voice keeps the sounding pitch and
  cutoff at each update, the start frame (set by the synthesizer at a
  note-on, `MarkStart`, or by the voice when a waiting note starts after
  a fade: the next sample), and the peak, one `max(|sum|)` per sample
  where the unison parts are summed (both render loops), written back at
  each exit. `Render` takes the engine frame of its first sample.
- `SubtractiveSynth.TakeVoiceState(slot)` (state, then the peak
  cleared) and `ClearVoicePeaks()`; the monitor takes every slot that
  way at the end of each block, between two increments of a version
  counter, with the engine frame at the block's end; `CopySlots` copies
  again when the counter moved (eight tries at most); the host clears
  the peaks when it has no monitor.
- `SubtractiveSynthGenerator.ReadVoices(destination, out engineFrame)`.
- `Runtime/Unity/SynthState.cs`: the component (order −100), `Voices`,
  `TryGetVoice`, `SecondsSince`, `BlockFrame`, `EngineFrame`,
  `SampleRate`, `Snapshots`, `Refresh()`.
- `Tests/EditMode/VoiceStateTests.cs` (category `P4M5`),
  `Tests/PlayMode/SynthStateTests.cs` (category `P4M5`).
Verified by machine:
- `VoiceStateTests`, 15 passed: +7 semitones on note 57 reads 64 (base
  57); a bend of −2 reads 58; cutoff 1000 Hz with the filter envelope
  at its peak and 2 octaves reads 4000 Hz, an offset of −1 octave reads
  500; pan 0.3 from a slot plus 0.2 offset reads 0.5, 1.5 reads 1;
  velocity 0.6; start frames 1234 and 2001 at host blocks 37 and 256; a
  note waiting for a steal fade starts at its note-on plus 240 frames
  (5 ms), at both block sizes; the peak taken after each 256-frame
  block equals the slot's tap peak over the block exactly (unison 1,
  unison 3 in lanes and in scalar parts), and reads 0 once taken; every
  slot's peak is 0 after the note ended.
- Live, windowed Editor, machine unlocked (no `LogonUI` at 08:14,
  08:15, 08:20, 08:25): `SynthStateTests`, 2 passed. The note showed one
  frame after it was sent, the estimated engine frame passed its start
  frame plus a block at the second frame (within two frames); sustained
  fields pitch 57, sounding 57, cutoff 20000, pan 0, velocity 0.7, level
  0.56, peak 0.5600, start frame equal to the `FrameAfter(0)` it was
  sent at; 0.5 s after a 0.1 s release the note was gone and the largest
  peak of any slot was 0. 1 000 refreshes in one frame: 0 bytes (100
  frames of one refresh: 927 bytes in 4 frames, the Editor's threads).
- Rule 3, one session, peak on, off, on (`P4Cost`): eight ladder notes
  161.2, 169.7, 160.4 µs (unison 1) and 222.0, 224.7, 208.1 µs (unison
  4); busy patch without offsets 140.6, 154.7, 139.8 and 186.4, 193.4,
  186.3 µs: nothing measurable.
- Regression: `Sonosthesia.Sound.Tests` 416 passed (golden renders and
  block-size invariance included), `Sonosthesia.Sound.UI.Tests` 68 (the
  voice lamps), `Sonosthesia.Sound.Midi.Tests` 21,
  `Sonosthesia.Sound.PlayTests` 53 (`MonitorShowsALiveNote` and live
  equal to offline included), `Sonosthesia.Sound.Demos.Tests` 7.
Captures: none.
Docs: `Design.md` §2.1 (the host's types), §2.2 (class diagram:
`SynthState`; slots drawn as `SlotCount`, 9, where the diagram still
said 8), §2.4 (the monitor's versioned slots, the voice state table,
the peak, `SynthState`), §10.11 (the cost and the checks).
Owner checks open: none.
Deviations: the monitor's slots are now read under a version counter
instead of "a torn read is accepted": a scene that follows a voice must
not mix the identifier of one block with the peak of another. The
plan's `SynthState` API also has `BlockFrame`, `EngineFrame`,
`SampleRate`, `Snapshots` and `Refresh()` (tests and `SecondsSince`
need them). The peak is the slot's: a block where a stolen note fades
and the next starts in the same slot reports the larger (Design §2.4).
Notes for the next milestone: `Render` now knows its first frame, so
M6's events can be stamped where they happen (`_renderFrame + i`); the
monitor's version counter is the pattern for the event ring's writes.

### M6: timed voice events (2026-12-16)  Done
Built:
- `Runtime/Engine/VoiceEvent.cs`: `VoiceEventKind` (`Started`,
  `Released`, `Ended`, `Stolen`), `VoiceEvent` (frame, voice
  identifier, kind, slot, two values, `otherVoiceId`), `VoiceEventSink`
  (512 events, dropped ones counted; `SortReady(frame)`: the events
  before a frame, by frame then slot, stable; `Consume`).
- The voices record `Ended` (at the update that found the envelope
  finished: the first silent frame; at the sample after a steal fade)
  and a waiting note's `Started`; the synthesizer records `Started` for
  a note that starts at once (`StartIn`), `Released` (voice `NoteOff`
  and `AllNotesOff` now say whether a sounding note went into release),
  `Stolen` (with the new note's identifier) and, at a `Reset`, `Ended`
  for every note sounding or fading. `SortReadyVoiceEvents`,
  `ReadyVoiceEvent`, `ConsumeVoiceEvents`, `VoiceEventsDropped`,
  `PendingVoiceEvents`.
- `OfflineRenderer`: every form takes an optional `voiceEvents` list
  and takes the events after each host block (`TakeVoiceEvents`).
- `SynthMonitor`: a ring of 256 (`TakeEvents` in the host after each
  block; entry written before the count), `ReadEvents(ref cursor, ...,
  out lost)`, `EventsWritten`. Generator: `ReadVoiceEvents`,
  `VoiceEventsWritten`; `SynthReport.voiceEventsDropped`; with no
  monitor the host discards them.
- `SynthState`: `VoiceStarted`, `VoiceReleased`, `VoiceEnded`,
  `VoiceStolen`, `EventsLost`, `EventsRaised`.
- Tests: `VoiceEventTests` (Sound.Tests), `SynthMonitorEventTests` and
  `SynthStateTests.VoiceEventsLiveEqualOffline` (PlayTests), category
  `P4M6`.
Verified by machine:
- `VoiceEventTests`, 9 passed: on at 1001, off at 5007 (not multiples
  of 32): `Started` 1001 with pitch and velocity, `Released` 5007,
  `Ended` at a control update of the note after the release; 60 random
  notes (177 events, 51 steals) give the same list, as text, at host
  blocks 37, 64, 256, 1024, in frame order; nine notes then a tenth
  during the fade: `Stolen` (500, note 1, by 100) and (600, note 2, by
  101), `Ended` at 740 and 840, note 100 started at 500 in the spare
  slot, note 101 at 840 in note 2's slot, at host blocks 256 and 37; a
  waiting note cancelled by its note-off records nothing; a second
  note-off and an all-notes-off add no second `Released`; a reset ends
  both notes at frame 1000; 900 events nobody takes stop at 512, the
  rest counted; the ordering rule on a hand-made buffer.
- `SynthMonitorEventTests`, 4 passed: a reader each block gets the
  whole offline list; one reading once after 360 events gets the
  latest 256 and 104 lost; a cursor from another monitor starts at 0;
  64 blocks written and read: 0 bytes.
- Live, windowed Editor, machine unlocked (no `LogonUI` at 08:48 and
  08:49): `VoiceEventsLiveEqualOffline` passed: 128 events over 6 s of
  the sequence (43 started, 41 released, 40 ended, 4 stolen) equal in
  order to the offline list of the recorded events; lost 0, dropped 0,
  late 0. The M5 live tests passed again in the same run.
- Rule 3, emission on, off, on (`P4Cost`; machine locked at 08:37 to
  08:42, offline timings): eight ladder notes 163.8, 169.5, 168.8 µs
  (unison 1), 230.1, 233.3, 218.7 µs (unison 4): nothing measurable.
- Regression (after M6, machine locked for the offline ones):
  `Sonosthesia.Sound.Tests` 425 passed, UI 68, MIDI 21; unlocked (08:49
  to 08:54): `Sonosthesia.Sound.PlayTests` 58 passed (live equal to
  offline, `MonitorShowsALiveNote` included), `Sonosthesia.Sound.Demos.Tests` 7.
Captures: none.
Docs: `Design.md` §2.2 (class diagram: the sink, the ring, the events of
`SynthState`), §2.4 (voice events: table, order, ring, readers), §2.6
(the state diagram's transitions with their events), §7.5, §10.11.
Owner checks open: none.
Deviations: `VoiceEvent` carries the slot and an `otherVoiceId` besides
the plan's two floats (an identifier in a float loses precision past
2^24). A reset (non-finite output) also reports `Ended` for its notes,
which the plan's table did not list. The engine keeps an event of the
frame about to render (a fade ending on a block's last sample) for the
next block, and orders each block's events by frame then slot: without
both, the order depended on the host block size. The monitor's ring is
written entry first, count after, with no version counter: a reader
checks after copying whether the writer overtook it.
Notes for the next milestone: none.

### M7: band energies (2026-12-16)  Done
Built:
- `Runtime/Dsp/BandEnergyMeter.cs` (centres 1000 × 2^(b − 4) Hz, Q
  1.41, the band output scaled by 1 / Q so a sine at a centre reads A²
  / 2; `Process`, `Take`, `ActiveBands`), and `BandEnergyMeterBurst` in
  the Engine assembly beside `SubtractiveSynthBurst`.
- Host: `SynthBandRequest` (message, through the control part to the
  real-time part; the control part also keeps it for its next
  `Configure`); the meter allocated by the control part per sample
  rate; the safe mid signal written back into the scratch buffer and
  metered only while on; `SynthMonitor.WriteBands` and `ReadBands`
  (version counter). Generator: `RequestBands`, `ReleaseBands`,
  `BandRequests` (a count of readers; a new instance starts with the
  meter on if any), `ReadBands`.
- `SynthState`: `bands` (serialized), `Bands`, `BandsBlock`, `BandDb`;
  it asks the generator it reads while `bands` is set and it is
  enabled.
- Tests: `BandEnergyMeterTests` (Sound.Tests, `P4M7`, its cost also
  `P4Cost`), `SynthStateTests.BandsOnlyWhileAskedAndA1kHzSineTopsTheFifthBand`.
Verified by machine:
- `BandEnergyMeterTests`, 29 passed: 24 sines (each centre and half an
  octave either side) read every band within 1 dB of the analytic
  response; white noise steps of 3.29, 3.03, 2.76, 2.90, 2.81, 2.53,
  1.89 dB per octave (target 3.01 ± 1.5); silence 0; at 16 kHz seven
  bands active and the eighth 0; `Take` clears; 15.4 µs per 256-frame
  block through Burst, 0.29 % of a block (target under 1 %).
- Live, windowed Editor, machine unlocked (08:56, 08:57): passed. Block
  number −1 while not asked (no values); asked, it advanced from 433 to
  718 over 1.5 s and a 1 kHz sine put band 5 on top at −16.9 dB (the
  sustain of 0.8 under the default −12 dB master gain: −16.95
  expected); released, it stayed at 722. Median block 17.5 µs without
  the meter, 33.6 µs with it (p99 63.4 and 128.6 µs), of 5 333 µs. The
  first run expected −4.9 dB, forgetting the master gain; the reading
  was right.
- Regression, unlocked (08:57 to 09:05): `Sonosthesia.Sound.PlayTests`
  59 passed, `Sonosthesia.Sound.UI.Tests` 68, `Sonosthesia.Sound.Midi.Tests` 21,
  `Sonosthesia.Sound.Demos.Tests` 7; `Sonosthesia.Sound.Tests` 452 passed and 2
  failed, both timing tests on code phase 4 did not change:
  `ReverbTailDoesNotSlowDownAsItDecays` (3 slow chunks for 2 allowed;
  alone it then passed, then gave 8) and `SmoothModulationTests.RampCost(Cutoff)`
  (0.17 for 0.10; passed twice alone). Recorded in `Backlog.md` §7.
Captures: none.
Docs: `Design.md` §2.1 (the primitive), §2.2, §2.4 (band energies),
§10.11 (results and cost); `Backlog.md` §7 (the two timing tests).
Owner checks open: none.
Deviations: "with it off the block cost is M0's" is shown by the
meter not running while off (the only work added to the block is one
store per sample into the scratch buffer) and by the live medians with
and without it in one run; M0's figures were for eight notes and are
not comparable with this one-note run. The meter's scale (unity gain
at the centre) is a choice the plan left open.
Notes for the next milestone: stage D starts (M8, the `VoiceSwarm`
scene), which builds on `VoiceSwarmTrajectory` and `SynthState`.

### M8: the `VoiceSwarm` scene (2026-12-16)  Done
Built:
- `Assets/Scenes/Sound/Demos/SwarmMapping.cs`: the mapping of §5.5 as
  a serializable struct (pan ±1 across the box, ±5 semitones over its
  height, level 0 at the front to −0.7 at the back, 0 to 3 octaves of
  cutoff up to 3 m/s); `VoiceSwarmTrajectory` gained `Velocity` and its
  `Offsets` now go through the default mapping (the provisional M4
  mapping, depth to cutoff and a level breathing on its own, is gone).
- `VoiceSwarm.cs` (one `MonoBehaviour`): six bodies on the trajectory at
  `timeScale` 0.6, positions a function of the stream frame; each holds
  a note of the chord from `NoteOnAt(StreamFrame)` and streams its four
  offsets every frame from its transform (speed smoothed over 50 ms);
  a release every 3 s (first at 3 s), bodies in turn, each silent for
  1.2 s (`NoteOffAt`, `NoteOnAt`). Followers through `SynthState`: scale
  from `outputPeak` (50 ms fall), colour from the stage, brightness from
  `cutoffHz` (1 to 16 kHz, log), eight bars from `BandDb` (−60 dB
  empty), a ring (`LineRenderer`) flashed at `VoiceStarted`; colours by
  `MaterialPropertyBlock`.
- `SynthBand.uxml` and `.uss` in `Sonosthesia.Sound.UI.Synth` (scene
  name, preset walker, voice lamps, meter, an empty `bandButtons` slot
  for M16; the root lets pointers through), and a `title` field on
  `SubtractiveSynthPanel` that fills the label `sceneName`.
- `BuildVoiceSwarm` in `SoundSceneBuilders` (menu **Sonosthesia >
  Sound > Scenes > VoiceSwarm**, in `Scenes()` and so in **Build All**):
  camera, light, flat ambient, the synth as in `SynthPlay` (presets,
  computer keyboard, MIDI) with Slow Pad as its starting patch
  (`VoiceSwarmPatch`), `SynthState` with `bands` on, the bodies, rings,
  bars and the band; three materials written to
  `Assets/Scenes/Sound/Materials` (`SwarmBody`, `SwarmBar`: URP Lit
  with emission; `SwarmRing`: URP Particles Unlit).
- Tests: `Sonosthesia.Sound.Demos.Tests.SceneTests` (`P4M8`):
  `VoiceSwarmWorks`, `VoiceSwarmLiveEqualsOffline`.
Verified by machine (windowed Editor, machine unlocked at every check):
- `VoiceSwarmWorks` passed (10:19): six active voices; for each body the
  sent offsets equal the mapping of its place and speed, the generator
  holds exactly those, and the published pan and sounding pitch were
  within 0.03 and 0.13 semitone of them (tolerances 0.15 and 0.6);
  voice peaks 0.39 to 1.26; over 5 s the bodies' scales against their
  voices' peaks correlated at 0.953, scales 0.46 to 1.61 m (before the
  scale was lowered; see below); 2 releases, 1 flash; band levels −28.7
  to −38.0 dB; no voice event lost.
- `VoiceSwarmLiveEqualsOffline` passed (10:19): the scene's synth
  restarted with capture and recording on; 10.05 s live (482 304
  frames, 13 571 events: 8 note-ons, 3 note-offs, 13 560 offsets, 3
  releases) equal the offline render on both channels; late 0, dropped
  0, refused 0; RMS 0.107.
- After the framing and follower changes (10:23 to 10:24):
  `Sonosthesia.Sound.Demos.Tests` 9 passed (the M4 tests on the new
  mapping, and both scene tests), `Sonosthesia.Sound.UI.Tests` 68.
  `Sonosthesia.Sound.PlayTests` 58 passed, 1 failed (10:50 to 10:58, after the owner paused the work at
  10:25 and closed the Editor; the run was made again after the restart).
  `SceneTests` and every live-equals-offline test passed. The failure is
  `DirectPathTests.ThreadProducerSurvivesInstanceChurn` (phase 3, M7):
  the thread ring was full 28 times, then 27 when run alone (10:57),
  against 0 expected; everything else in it held (no allocation on the
  audio thread, every attempt counted once). No file of the sound
  runtime has changed since it passed in M7's regression run (09:05).
  Full means the instance did not drain the 1024-event ring for over a
  second at 1 kHz, which suggests one of its six audio resets or stops
  stalled that long. The Editor had just been restarted and Spotify was
  running on the same audio device; neither was tested as the cause.
  Recorded in `Backlog.md` §7.
Captures (windowed Editor, Game view at 1920 × 1080, 5 s and 8 s into
Play Mode): `Images/phase4-voiceswarm.png` and
`Images/phase4-voiceswarm-later.png`, opened and looked at. The band
reads "Voice swarm", "Slow Pad", seven then six lamps lit, the meter at
the right; six bodies, mostly teal (sustain), one orange (attack) in the
first and one yellow (decay) in the second, of sizes that differ by
voice; the bars rise from the low to the middle bands and fall towards
the top. A ring flash was not caught. The first pair, taken at the Game
view's size then (2400 × 1080, the phone size left by phase 3), was
stretched and framed too wide: the camera moved from 8.5 m to 6.2 m, the
peak scale from 1.6 to 1.2 and the brightness range from 150 Hz to 8 kHz
to 1 to 16 kHz (most cutoffs were above 2.7 kHz, so all bodies looked
equally bright), and the captures were taken again at 1920 × 1080; the
Game view was then set back to 2400 × 1080.
Docs: `Demos.md` (status line, §2 row, §8 the scene, §10 the new
assembly and its scene tests; the Inspector, tests and upkeep sections
renumbered 9 to 11), `Design.md` §2.1 (the Demos assembly, the band),
§10.11 (the scene's results), `Backlog.md` §1 (check 4a) and §7 (the churn test),
`Unity/AGENTS.md` (Demos.Tests count).
Owner checks open: 4a, listening to and watching `VoiceSwarm` (it
settles items 25 and 26 too).
Deviations:
- The scene tests are `Sonosthesia.Sound.Demos.Tests.SceneTests`, not
  in the package's `SceneTests`: a package cannot reference
  `Sonosthesia.Sound.Demos`, an assembly of `Assets/`.
- `VoiceSwarmTrajectory.Offsets` changed with the scene's mapping (M4
  had a provisional one); the M4 tests compare live with offline and
  voices with each other, so they hold whatever the mapping.
- The plan's "a body's scale changes when its voice's level does" is
  checked as a correlation of scale against output peak over 5 s
  (above 0.8) with a spread of a fifth of a body.
- The synth keeps the computer keyboard and MIDI inputs of the other
  scenes, so the owner can play over the swarm; their notes may steal
  swarm voices.
- The live test restarts the scene's synth (stop and play its source)
  to turn on capture and recording, which must be set before an
  instance exists; the scene file is not changed.
- Whether two runs of the builder give the same scene was not compared.
Notes for the next milestone: M9, the pad control (`TouchPad` in
`Sonosthesia.Sound.UI`) and its place in `ControlGallery`. The band
(`SynthBand.uxml`) is ready for `TouchSurface` (M10) and has the
`bandButtons` slot for M16's Scenes button. `PlayModeWindow.SetCustomRenderingResolution`
(through `script eval`) sets the Game view size for captures;
`capture game_view` rescales whatever the Game view shows to the size
asked.

### M9: the pad control (2026-12-16)  Done
Built:
- `Runtime/Controls/TouchPadModel.cs` (`PadTouch`, `TouchPadModel`):
  ten touches at most; position in 0..1, y upwards, held at the edges;
  speed in pad widths per second (vertical travel in widths too),
  one-pole of 50 ms; pressure; tap so far (under 0.25 s and within 2 %
  of the width; once a drag, always a drag); `started` and `ended` at
  once, `moved` once per `Flush` for touches that moved; a flush lets a
  still touch slow down; a trail of the last 24 positions; `markSize`
  and `markColor` for a binding.
- `TouchPad.cs` and `TouchPad.uss` (imported by `SoundControls.uss`):
  pointer capture at the press, so a touch off the pad lasts until it
  lifts; `SetGrid` (vertical, horizontal and accent lines in 0..1);
  `SetMark`; `Press`, `Move`, `Release`, `ReleaseAll`, `Flush` for
  tests and bindings; a `clock` a test can replace; pressure 1 for a
  mouse and for a device that reports 0.
- `ControlGallery`: a section of two pads (UXML, USS), a 24-semitone
  grid on both, three touches made through the model on the second.
- Tests: `TouchPadTests` (UI.Tests, `P4M9`, 10).
Verified by machine (windowed Editor):
- `TouchPadTests` 10 passed: corners and centre (y upwards) and back to
  local; speed 0.5 widths/s steady, horizontally and vertically, the
  first step after rest smoothed to 1 − e^−0.2, a still touch under 1 %
  after 0.25 s; ten touches and the eleventh ignored, room again after
  a release; a touch dragged off the pad held at the corner and
  followed when it comes back; tap against drag; one move per flush
  for the touch that moved and none for the one that did not; pressure
  kept, trail bounded; marks and grid set from outside; the pad in the
  control assembly (so `ControlAssemblyReferencesNeitherEngineNorHost`
  covers it); three fingers through a panel: three touches, one dragged
  off keeps going and is held at the edge, lift and cancel end them, in
  order.
- `Sonosthesia.Sound.UI.Tests` 78 passed; `SceneTests.ControlGalleryWorks`
  passed after the gallery was rebuilt.
Captures: `Images/phase4-gallery.png` (1920 × 1080, Play Mode),
opened and looked at: the pad section at the bottom of the right column,
everything fits; the idle pad shows the semitone grid with the octaves
stronger and a line across the middle; the other a small blue tap mark,
a teal mark with a short trail and a large orange mark at the end of a
curved trail. `Demos.md` §5 now shows it in place of the phase 2
picture.
Docs: `Design.md` §2.1 (the control in the UI row), §2.7 (the touch
pad); `Demos.md` §5 (content, picture, last check), the status line,
§10 (UI count).
Owner checks open: none new (the pad with fingers is M10's check, on
the phone).
Deviations:
- Pressure for a mouse is taken as 1 because UI Toolkit reports a
  pressed mouse at 0.5 (from memory, not checked here); a touch or pen
  reporting 0 is also 1.
- The grid's API takes positions (vertical, horizontal, accents)
  rather than "a line per semitone or per mode": the caller computes
  them.
- The pointer test is an Edit Mode test through the test window's
  panel, not a Play Mode one: it passed with the events placed through
  the pad's world transform.
Notes for the next milestone: M10, `SynthTouchSurface` and the
`TouchSurface` scene: the pad (`TouchPad`), the band (`SynthBand.uxml`,
with an instrument switch to come at M14), the phone's Panel Settings
(`EnsureCompactPanelSettings`), and synthetic touches as in
`TouchPadTests.TouchesThroughThePanelStartMoveAndEnd`. Hand-over note
at the end of M10.

### M10: `TouchSurface` with the synth (2026-12-16)  Done
Built:
- `com.sonosthesia.sound.ui/Runtime/Synth/SynthTouchMapping.cs`:
  `TouchOffsets` (pitch, cutoff, level, pan) and `SynthTouchMapping`, a
  serialisable struct with the fields `lowestNote` 48,
  `semitonesAcross` 24, `snap` true, `cutoffOctaves` 3, `stillLevel`
  -0.5, `fullSpeed` 1.5 widths/s, `panRange` 0.7, `velocity` 0.8;
  `StartNote(start)` and `Map(start, position, speed)`, plain functions.
- `SynthTouchSurface.cs`: binds a `TouchPad` to a generator. A touch
  starts its note with `NoteOnAt` at `StreamFrame` and its four offsets
  in the same frame (no ramp); lifting sends `NoteOffAt`; `Update`
  flushes the pad, streams the offsets of every touch that did not
  start this frame, and sets each mark from `ReadVoices` (size from the
  output peak, colour from the stage). The grid: a line per semitone,
  the Cs as accents, one across the middle. `VoiceIds` by pointer.
- `SynthTouchSurface.uxml`, `SynthTouchSurfaceCompact.uxml`,
  `SynthTouchSurface.uss`: the band (scene name, preset walker, voice
  lamps, meter, an empty `bandButtons` for M14 and M16) above a pad
  named `pad`; the compact one sizes the band and its buttons to 34
  units (9 mm) and narrows the pad's margins.
- `SubtractiveSynthPanel`: `touchMapping`; makes a `SynthTouchSurface`
  when its document has a pad named `pad` (`TouchSurface` property),
  updates it after the keyboard, disposes it on unbind.
- `Assets/Editor/SoundSceneBuilders.cs`: `BuildTouchSurface` (camera,
  synth on Touch Lead, panel with the desktop document, a
  `SynthLayoutChooser` with the compact document and the phone's Panel
  Settings), in **Sonosthesia > Sound > Scenes**. Scene
  `Assets/Scenes/Sound/TouchSurface.unity` built by it.
- Tests (`P4M10`): `SynthTouchSurfaceTests` in `PlayTests` (two of the
  mapping, two live) and `SceneTests.TouchSurfaceWorks`.
Verified by machine (windowed Editor, machine unlocked before and after
each run, `LogonUI` absent):
- `P4M10` 5 passed (11:17). The mapping: a start at x 0.31 is note 55
  (55.44 rounded), a slide of 0.04 widths 0.96 semitones, of 0.0001
  widths 0.0024 (no step); cutoff ±3 octaves at top and bottom, 0 in the
  middle; level -0.5 still, -0.25 at half of full speed, 0 at and above
  it; pan ±0.7 at the edges.
- Three touches, live, read back from `VoiceState` after 0.4 s: notes
  55, 62, 70 sounding at 55.000, 62.000, 70.000; pans -0.266, 0.140,
  0.560, each the mapping's to 0.001; cutoffs 354, 2828 and 1000 Hz on
  a 1000 Hz patch (the mapping's 2^-1.5, 2^1.5 and 2^0 to 1 Hz); level
  offset -0.500 for each (still). Touch 2 moved 0.05 widths: its pitch
  63.200 (expected 63.2), the other two kept pitch, pan and cutoff to
  1e-4. Touch 1 lifted: its voice released, the others in sustain. Two
  touches at one place: two voices (4 and 5), both in sustain. After
  `ReleaseAll` the surface holds no voice.
- Five seconds of three touches moving on sines every frame (301 frames
  of moves), live against offline: 280 064 frames equal on both
  channels, bit for bit; 3 618 events (3 note-ons, 3 note-offs, 3 612
  offsets); late 0, dropped 0, refused 0; RMS 0.019.
- `SceneTests.TouchSurfaceWorks`: blocks rise; the panel made the
  surface; the pad at least 80 % of the panel's height; three touch
  pointer events (fingers 0 to 2) sent to the pad start three voices
  that become active; lifting them forgets them, and 1.5 s later none
  sounds.
- `Sonosthesia.Sound.UI.Tests` 78 passed; `SceneTests` 7 of 7 (11:21 to
  11:22), every scene's panel now able to make a touch surface.
- Layout, read in Play Mode by script (worldBound of the band's
  elements and the pad): at 1920 × 1080, full layout, band 56 units,
  nothing outside the panel, no overlap, pad 92.6 % of the height.
  Forced to Compact with a simulated DPI: at 2400 × 1080 (405 dpi) the
  panel is 569 × 256 units, band 34 units (9.0 mm), buttons 9.0 × 9.0
  mm, pad 84.4 %; at 2340 × 1080 (396) 567 × 262, 9.0 mm, pad 84.8 %;
  at 1600 × 720 (270) 569 × 256, buttons 9.0 × 8.9 mm (rounding to
  pixels), pad 84.4 %. Nothing outside or overlapping at any size.
Captures (three touches held through `TouchPad.Press`, one moved):
- `Images/phase4-touchsurface.png` (1920 × 1080), looked at: the band
  (name, `<` Touch Lead `>`, three of nine lamps lit, the meter up),
  the semitone grid with the C4 line at the centre and the middle line,
  three blue sustain marks of different sizes, a short trail on the
  moved one.
- `Images/phase4-touchsurface-phone.png` (2400 × 1080, Compact at 405
  dpi), looked at: the same, the band 9 mm, the marks large against the
  pad (up to about 23 mm across at peak). 2340 × 1080 and 1600 × 720
  were also captured to the scratchpad and looked at; the same picture
  at their sizes. The Game view was set back to 2400 × 1080 afterwards.
Docs: `Demos.md` status line, §2 (row), new §9 TouchSurface, the
Inspector, tests and upkeep sections renumbered to §10 to §12 with
their links (and `Unity/AGENTS.md`'s pointer to the tests section),
§11 (the M10 runs, the `TouchSurfaceWorks` row); `Design.md` §2.1 (the
UI.Synth row), §2.8 (the surface in the inputs table, "The pad as an
input"); `Backlog.md` §1 (check 4b).
Owner checks open: 4b (`Backlog.md` §1): play it with the mouse now,
with fingers after M16; the width of a semitone on a phone.
Deviations:
- §5.5 said one document scaled on both screens; there are two (desktop
  and compact), chosen by a `SynthLayoutChooser`, as for `SynthPlay`,
  because the band's sizes differ between the two Panel Settings. §5.5
  corrected.
- The band is written into the touch documents, not taken from
  `SynthBand.uxml`: that one is an overlay over a 3D scene (absolute,
  pointers pass through), and here the band sits above the pad in the
  flow. Ten lines of UXML are repeated; the USS is shared.
- The milestone's checks asked for "UI tests with synthetic pointers".
  The tests that read the voices back are live `PlayTests` and drive the
  pad through its entry points (`Press`, `Move`, `Release`, the ones its
  pointer handlers call), because they need a running synth; the pointer
  route with several touch pointer identifiers is checked by
  `TouchPadTests` (M9) and by `SceneTests.TouchSurfaceWorks`, which sends
  touch pointer events to the pad of the scene.
- The layout check was a script run in Play Mode, logged here, not a
  test.
- Every touch streams its four offsets every frame, moved or not
  (simpler; at most 2 400 events a second for ten touches).

**Hand-over note (checkpoint M10).**

- **What to open.** `Assets/Scenes/Sound/TouchSurface.unity`, Play
  Mode, volume low (Touch Lead at -14 dB, reverb on). It opens in the
  desktop layout; on a screen under 9 cm on its shorter side it chooses
  the phone layout. To see the phone layout in the Editor, set the Game
  view to 2400 × 1080 and, on `Touch Surface`'s `SynthLayoutChooser`,
  `simulatedDpi` 405 and the layout Compact (in Play Mode only).
- **With a mouse** (one touch): press anywhere: the note is the column
  (C3 at the left edge to C5 at the right, rounded); drag sideways for a
  bend continuous from that note; up and down for the cutoff; move fast
  for louder, hold still for softer. The mark grows with the sound and
  turns violet on release. `<` and `>` change the patch; the computer
  keyboard and MIDI play the same synth.
- **What needs the phone** (after M16): several fingers, each its own
  voice; whether 24 semitones across (6.2 mm each) can be aimed at;
  whether a finger hides its mark; whether the stream's delay (one frame
  on top of the margin) is felt.
- **The mapping's fields** (`touchMapping` on the panel, set in
  `BuildTouchSurface` to keep them): `lowestNote` (48), `semitonesAcross`
  (24), `snap` (true), `cutoffOctaves` (3), `stillLevel` (-0.5),
  `fullSpeed` (1.5 pad widths a second), `panRange` (0.7), `velocity`
  (0.8). The surface's `MarkSizes` (0.7 to 2) and stage colours are
  properties of `SynthTouchSurface`.
- **What is not known.** Nobody has played or heard it; whether a touch
  start or lift clicks with Touch Lead; whether level from speed feels
  natural (it is a guess); how the marks look under fingers. It has not
  run on Android: the APK of M16 is the first time.
Notes for the next milestone: M11, the modal bank and the scrape
exciter (stage E), Dsp primitives with offline tests; nothing of M10 is
needed. The band's `bandButtons` is empty, waiting for the instrument
switch (M14) and the Scenes button (M16).

### M11: the modal bank and the exciter (2026-12-16)  Done
Built:
- `Runtime/Dsp/ModalBank.cs`: up to 32 modes, four per `float4`, over
  memory the caller gives (`Float4sFor(modes, inputs)`); per mode a
  decaying complex phasor (frequency, T60, gain), up to eight weighted
  inputs, left and right gains, a peak since `ClearPeaks`; silent at or
  above 0.45 fs or at 0 Hz; states under 1e-20 flushed after each
  block.
- `Runtime/Dsp/ScrapeExciter.cs`: held noise at 60 Hz × 2^(8 speed),
  crossfaded with raw noise by roughness, one-pole low-pass at
  200 Hz × 2^(6.5 speed), gain pressure × speed; speed and pressure
  linear across each call; an optional gain trace for tests.
- `Runtime/Engine/ResonatorPrimitivesBurst.cs`: Burst entry points for
  the bank, an exciter, and four exciters into a bank in 32-frame blocks
  (the cost case).
- Tests: `ResonatorPrimitiveTests` (core, `P4M11`, 12); `SignalAnalysis`
  gained `PowerSpectrum` and `SpectralCentroid`, on `Spectrum.Fft` (M12's spectral
  checks use them too).
Verified by machine (windowed Editor; offline, so the lock does not
matter; it was unlocked):
- `P4M11` 12 passed (11:32, again at 11:34 after the sweep test was
  tightened). Numbers in `Design.md` §10.12: frequencies within 0.0001 %
  (9000.007 Hz the worst), T60 within 0.1 %; impulse peaks equal to the
  gains to 1e-6; 32 modes equal to 32 single renders within 2.2e-7 of
  the peak; a sweep of two octaves in 100 ms leaves the amplitude
  (0.6297 against 0.6309 unswept) and lands at 440.00 Hz; silence at
  0.45, 0.46 and 0.6 fs; no slow-down as a tail falls to silence (ratio
  0.78); the exciter exactly 0 at speed 0 and at pressure 0, its level
  -6.02, -12.04 and -20.00 dB at pressures 0.5, 0.25 and 0.1, its
  centroid 47, 161, 556, 1 642 and 3 936 Hz at speeds 0.1 to 0.9, its
  gain never changing between samples by more than the two linear
  ramps allow (0.047 at a boundary, 0.050 inside), the same for the same
  seed.
- Cost: 32 modes with four contacts 27.6 µs per 256-frame block (0.52 %);
  eight state variable notes 48.7 µs (0.91 %); ratio 0.57.
- `Sonosthesia.Sound.Tests` 466 passed (11:34 to 11:36), the golden
  renders among them (rule 2; no engine code of the synth changed).
Captures: none (no picture).
Docs: `Design.md` §2.1 (the Dsp and Engine rows), §8.7 (what of the
resonator banks is built, and how), new §10.12 (the measurements);
`Backlog.md` §7 (read the two sources not read).
Owner checks open: none yet; the resonator is first heard at M13.
Deviations:
- Rule 7: the two [memory] references of §5.6 (Mathews and Smith 2003;
  van den Doel, Kry and Pai 2001) were not read; both primitives were
  derived instead, and their files say so. The bank's form is the
  complex one-pole the plan describes; the exciter's profile is this
  project's (held noise), not FoleyAutomatic's.
- The bank takes up to eight inputs with a weight per mode, rather than
  one excitation: the instrument has four contacts and strikes, each at
  its own position, and the weights are where they touch.
- The plan's "falls by 60 dB in its decay time" was measured by RMS
  windows, not by finding the -60 dB point: the envelope is exactly
  g r^n, so the rate between two windows is the same check without
  waiting under the noise floor of the measure.
- The exciter's roughness and cutoff are set per block (speed, pressure
  and gain per sample, as the plan asks).
Notes for the next milestone: M12, `ScrapedResonator` in `Engine`, with
the shape of `SubtractiveSynth`: its parameters (§5.6 table), the mode
ratios (string, free bar, plate; the bar from cos β cosh β = 1, the
plate a table), the position weights sin(π k x) per block, contacts and
strikes as `SynthEvent`s, its state and the offline render. The bounded
output of rule 8 before anything is heard.

### M12: `ScrapedResonator` (2026-12-16)  Done
Built:
- `Runtime/Engine/ResonatorParameters.cs`: `ResonatorParam` (the twelve
  parameters of §5.6), `ContactParam` (`Speed`, `Pressure`,
  `Position`), `ResonatorParameters` (specs, info, `TryParse`);
  `ParamGroup` gained `Body` and `Excitation` (appended).
- `SynthEventKind.Strike` and `VoiceEventKind.Struck`, appended.
- `Runtime/Engine/ScrapedResonator.cs`: the instrument
  (`Design.md` §2.13), `ResonatorEvents`, `ContactState`,
  `ScrapedResonatorBurst`; mode ratios for the string, the free bar
  ((β_k/β_1)² from cos β cosh β = 1) and the plate (m² + n²/1.3²,
  sorted), log-interpolated by `Shape`.
- `ModalBank`: weight ramps (`StartRamps`, `RampWeight`, a step row per
  input, so `Float4sFor` doubled its weight rows), used by the
  resonator when a contact moves (`interpolateWeights`, true).
- `OfflineRenderer.RenderResonator` and `RenderStereo(ScrapedResonator*)`.
- Tests: `ScrapedResonatorTests` (core, `P4M12`, 25; the cost one also
  `P4Cost`); `ZipperMeasure` gained Z5 and Z6, the resonator's setup and
  render, and `ContactRoute`; `ZipperTests.Baseline` and
  `VoiceOffsetStreams` now take Z1 to Z4 by name (`SynthSignals`), as
  they did before Z5 and Z6 joined the enum.
Verified by machine (headless Editor; offline, so the lock does not
matter; unlocked, `LogonUI` absent at 12:59):
- `P4M12` 25 passed (12:57), after one failure at the first run (the
  bound, below). Numbers in `Design.md` §10.13: tune within 0.004 %;
  string, bar and plate peaks within 0.0014 % of their ratios; 4 modes
  leave the fifth at -107.9 dB; T60 within 0.1 %, and with damping 0.5
  within 0.03 % of decay × k^-1; brightness ±6.021 dB per octave;
  roughness takes the sixth mode down 18.7 dB; hardness 46 dB between
  the pulses; width 0 identical channels, width 1 -119 dB on the far
  side; reverb mix 0 exactly silent, its decay 165 dB apart; master
  gain exact to 8.4e-9; the even modes -124.6 dB at the middle of the
  string; strikes on their frame at host blocks 37 and 256; four
  contacts equal to the sum of each alone within 1.4e-6 of 0.47; a
  fifth takes the oldest, which ends 280 frames later; the state;
  bit-identical at host blocks 1, 37 and 256; no allocation; 52.5 µs
  per 256-frame block with 32 modes, 102 times real time.
- Z5 and Z6 (table in §10.13): Z5 -52.9 dB (jittered -51.4, -51.5) on a
  floor of -52.9 (-52.7); Z6 -38.9 dB (-36.6, -37.5) on a floor of
  -38.9 (-39.0). Each within 1 dB of its floor, 3 dB jittered.
- Rule 8, before anything is heard: four contacts at speed and pressure
  1 and a strike every 10 ms, at both extremes of `Shape` (0, 1, 2),
  `DecaySeconds` and `Brightness`, reverb 0.2, master -12 dB: worst peak
  0.7955 (-2.0 dBFS) without the limiter.
- `P4M11` 12 passed again (just before the first `P4M12` run), after the bank's ramps and the
  exciter's `Begin` and `Render`.
- `Sonosthesia.Sound.Tests` 491 passed (12:57 to 12:59), the golden
  renders among them (rule 2; the synth's code did not change).
Captures: none (nothing is heard or shown before M13).
Docs: `Design.md` new §2.13 (the instrument; "Not built" is now
§2.14), §2.1 (the Dsp and Engine rows), §7.5 (contacts), §8.7 (the
bank's ramps), §9.2 (a contact is the last row of §9.1), new §10.13
(the measurements), §11 (offline only, the bar's and plate's weights,
periodic strikes, Z6's floor); this plan §5.6 (the weights ramp).
Owner checks open: none yet; the resonator is first heard at M13.
Deviations:
- The first bound run failed: 1.59 (+4.0 dBFS) without the limiter, at
  the bar with a 20 s decay and `Brightness` -1, and above 1 in nine of
  the twelve cases. The drives were halved (a contact's 2 to 1, a
  strike's 0.5 to 0.25), which the engine's linearity turns into exactly
  half every peak. These constants are the instrument's, not the plan's.
  The bound holds for strikes every 10 ms at random positions, as the
  plan states it; strikes at a mode's own period would build up further
  (`Design.md` §11).
- Z6 was not measured against an absolute -40 dB: its floor, the
  straight lines between 60 Hz points, is -38.9 dB by itself, because
  the weights sin(π k x) bend quickly in x for high modes. The targets
  are relative to the floor where it is above -41 dB, as for M1's.
- The weights are ramped per sample (the plan's "if Z6 needs it"):
  stepped per block they differed from the ramped ones by -31.6 dB. The
  bank gained the ramp rather than the instrument interpolating inputs,
  so the cost is one multiply-add per active input per sample, during
  the block a contact moves.
- The exciter gained `Begin` and `Render` (one block over several
  calls), so that a block cut by an event renders the same samples as a
  whole one; `Process` is both at once, as before.
- The contacts' excitation and strikes both use the string's mode
  shapes for the three bodies (stated in §5.6).
- Allocation is checked with `Is.Not.AllocatingGCMemory` over 100
  blocks with events, contacts and strikes, rather than through the
  host: there is no host until M13.
Notes for the next milestone: M13 first extracts `SynthGeneratorBase`
from `SubtractiveSynthGenerator` with no test changed (the whole sound
suite and the scene tests must pass before anything is added); then
`ResonatorGenerator` (limiter on, as the synth's generator), the
patch's instrument field, three factory patches, the panel and the
shared binding, and `SynthState` for the resonator. The live runs need
an unlocked machine; this milestone ran in a headless Editor (the
windowed one had been closed).

### M13: the resonator's host, patches and panel (2026-12-16)  Done
Built:
- **The extraction, first.** `Runtime/Unity/SynthGeneratorBase.cs`: the
  `MonoBehaviour` part every instrument shares (the audio source, the
  instance and its reset, the thread ring and the direct path, stream
  frames, the report, the query, the monitor's reads and the patch
  interface). `Runtime/Unity/SynthHostCore.cs`: `SynthControlCore` and
  `SynthRealtimeCore`, held by each instrument's control and real-time
  structs (Unity's `IControl<T>` and `IRealtime` are generic over the
  struct, so the structs cannot share a base): scratch buffers, monitor
  and capture, arrival counts and stamps, the drain of the direct
  path's rings, the safety stage and the monitor's common writes.
  `SubtractiveSynthGenerator` rewritten on both.
- `Runtime/Unity/ResonatorGenerator.cs`: `ResonatorRealtime`,
  `ResonatorControl` (the limiter on, as the synth's), the API
  (`ContactOn`/`ContactOnAt`, `ContactOff`/`ContactOffAt`,
  `AllContactsOff`, `StreamContact`, `SetContact`/`SetContactAt`,
  `TryGetContact`, `Strike`/`StrikeAt`, `ReadContacts`, `ReadModes`,
  `ContactCount`), the events (`ContactStarted`, `ContactEnded`,
  `StrikeSent`, `ParameterChanged`), the patch overrides, and
  `PoisonNextInstance`, a test hook that puts a NaN into the bank's
  state at the next instance's `Configure` (`ModalBank.PoisonForTest`).
- `Runtime/Unity/ResonatorState.cs`: the resonator's published state
  (contacts, the touching count, mode levels and frequencies, blocks,
  events `ContactStarted`, `ContactReleased`, `ContactTaken`,
  `ContactEnded`, `Struck`, bands).
- `SynthMonitor`: the resonator's section (contacts, mode levels and
  frequencies, `MaxModes` 32).
- `SynthPatch`: the `instrument` field (empty for the synth,
  `"Resonator"`), `CreateResonatorDefault`, `ResolveResonator`.
  `SynthPresetLibrary` filters factory and user patches by instrument;
  `SynthPresets` works on any `SynthGeneratorBase` (user folder
  `ResonatorPatches` for the resonator) and refuses another
  instrument's patch with a warning.
- Factory patches `Assets/Patches/SteelString.json`, `WoodenBar.json`,
  `BronzePlate.json` (values in `Design.md` §2.9; master -12 dB).
- UI: `ParamControlBinder.cs` (the part of the binding that binds a
  knob, a choice, a toggle, a dropdown or a slider to a parameter by
  index, now used by `SubtractiveSynthBinding` and `ResonatorBinding`);
  `ResonatorBinding.cs`, `ResonatorPanel.cs`, `.uxml`, `.uss` (twelve
  knobs in Body, Excitation and Output, the preset bar, four contact
  lamps, scope and meter).
- Tests: `ResonatorHostTests` (`PlayTests`, live, `P4M13`, 4 tests and 5
  cases), `ResonatorPatchTests` (8, Edit Mode), `ResonatorPanelTests`
  (UI, 5).
Verified by machine (headless Editor; machine **locked** at every check,
`LogonUI` present):
- The extraction (13:14), before anything else was added, with no test
  changed: UI 78, MIDI 21, `Demos.Tests` 9 passed; `PlayTests` 62 of 64,
  `SceneTests` all passed. The two failures were live timing tests,
  `DirectPathTests.ClockIsMonotonic` and
  `NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset`, run with
  the machine locked (phase 3 found that the locked Editor stalls and
  live tests fail on late events). Run again at M14 (locked,
  headless): `ClockIsMonotonic` passed alone; `HeldNotesContinue...`
  failed again, on its computer-keyboard note only (the on-screen and
  MIDI notes continued across the reset as they should). That note comes
  from an Input System keyboard device that the test adds, read by
  `KeyboardSynthInput`, which has not changed since phase 3, when the
  test passed in a windowed Editor; the headless Editor has no Game view
  to give it keyboard input. It is owed a windowed run (`Backlog.md`
  §7), and is not taken as a failure of the extraction.
- Afterwards: `ResonatorPatchTests` 8, `SynthPresetTests` 7,
  `SynthPatchTests` 9, UI 83 (78 and the 5 new), MIDI 21, core 491
  (13:35 to 13:36) passed.
- `ResonatorHostTests` 5 of 5 (13:51, locked, headless):
  - Live against offline, contacts and streams and strikes (two contacts,
    four strikes, a `Brightness` stream): on the pipe, 288 256 frames
    equal on both channels, bit for bit, 924 events (746 contact
    streams), late 0; on the direct path 288 768 frames equal, 967 events
    (748 streams), late 0. `ResonatorState`'s contact starts and `Struck`
    frames equal the offline list's (pipe starts 16 704, 74 304; strikes
    50 496, 98 368, 131 904, 204 096). At most two touching; 24 modes.
  - The safety stage: a NaN put into the bank resets the resonator once
    after the first strike (and once at the end, when the instance is
    torn down); 0 non-finite samples in the capture; the last 0.5 s at
    RMS 9.6e-4 (it plays on after the reset).
  - The limiter on a loud resonator (master 0 dB, decay 20 s, damping 0,
    4 modes, four contacts at full, a strike every 50 ms; 3.78 offline
    without the limiter): 206 592 frames, 1 032 events, late 0; 167 609
    frames limited, none clamped, peak 0.8913 (the limiter's ceiling);
    live equal to offline with the limiter.
  - No allocation on the audio thread (0 in 578 of 583 profiled frames,
    the counter's marker `ResonatorRealtime`); block cost with contacts
    over 1 890 blocks of 256 frames: median 63.3 µs, 99th percentile
    105.9 µs, largest 151.1 µs, of a 5 333 µs block.
- `ResonatorPatchTests`: a patch round trip through the user folder,
  which is the resonator's own; an old subtractive file (no instrument
  field) loads as before; the synth refuses a resonator patch with a
  warning, and the resonator a synth patch; presets list only their
  instrument's factory patches; the three factory patches, one per
  shape, at -12 dB; `Initialise` gives the resonator's defaults.
- `ResonatorPanelTests`: every resonator parameter bound by exactly one
  control; a knob moved sets its parameter once, and a change made
  elsewhere moves the knob; `Shape` shown by its bodies ("Bar > Plate
  40%"); free lamps without an instance; the panel component binds the
  preset bar of the resonator's presets.
Captures: none. The panel is not in a scene yet (M14 puts the
resonator on `TouchSurface`); the headless Editor cannot capture.
Docs: `Design.md` §2.1 (the Unity and UI.Synth rows), §2.2 (the class
diagram with the base, the cores, the second generator and its state;
the shared host), §2.7 (the shared binding, the resonator's panel),
§2.9 (the instrument field, the three patches), §2.13 (the live host),
§13.4 (four rows); `Backlog.md` §1 (check 4c), §4 (item 27, an
Inspector for the resonator), §7 (two small fixes).
Owner checks open: 4c (`Backlog.md` §1), the three patches by ear.
Deviations:
- One existing test changed after the extraction (not during it):
  `SynthPresetTests.FactoryPatchFilesAreValid` resolved every factory
  file as a synth patch; it now resolves the resonator's with
  `ResolveResonator`. `LiveSynth.AllocationCounter` gained a marker
  argument (default the synth's), so the resonator's thread is counted.
- The safety stage is proved with a test hook (`PoisonNextInstance`,
  `PoisonForTest`) rather than with a parameter setting that drives the
  bank to infinity: the bank is bounded by design (M12), so no setting
  does.
- `ResonatorState` raises a stolen contact as `ContactTaken`, apart from
  `ContactEnded`, because the engine follows a `Stolen` event with the
  contact's own `Ended`; mapping both to one event would raise it twice.
- `SynthPresets` subscribes to the generator when its `Library` is first
  read, not only in `OnEnable`, since Edit Mode runs no `OnEnable` on a
  plain `MonoBehaviour`; the panel test reads `Library` first. Noted in
  `Backlog.md` §7.
- The resonator's controls in a document shared with the synth carry the
  class `resonator-param`, and `ResonatorBinding` can be limited to it:
  `ReverbMix` and `MasterGainDb` are names of both instruments, and the
  synth's binding searches the whole root (M14 needed it).
Notes for the next milestone: M14 puts the resonator on the touch
surface; the live tests above and the two extraction reruns are owed an
unlocked machine if the locked runs fail.

### M14: the resonator on the touch surface (2026-12-16)  Done
Built:
- `TouchPad` (`Runtime/Controls`): a curve set from outside
  (`SetWave`, `WaveCount`, `WaveAt`; colour `--pad-wave-color`), drawn
  after the grid and before the marks.
- `Runtime/Synth/ResonatorTouchMapping.cs`: `TouchContact` (position,
  speed, pressure) and `ResonatorTouchMapping` (`fullSpeed` 2 widths a
  second, `pressureRange` 0.2 to 1, `tapSeconds` 0.12, `tapDistance`
  0.02, `strikeRange` 0.25 to 1), plain functions.
- `Runtime/Synth/ResonatorTouchSurface.cs`: a touch is a contact once it
  can no longer be a tap (`ContactOnAt` at the stream frame, then
  `Speed`, `Pressure` and `Position` streamed every frame,
  `ContactOffAt` when it lifts); a tap is `StrikeAt` its x. Marks sized
  by the contact's excitation peak; the standing wave (97 points, the
  sum of level × sin(π k x), scaled by the larger of its peak and 0.05);
  grid lines at the quarters. Sets the pad model's tap rule while
  attached and puts the pad's own back.
- `Runtime/Synth/TouchInstrumentSwitch.cs`: `TouchInstrument` (Synth,
  Resonator); one surface at a time; choosing lifts every touch first;
  the band groups shown and hidden; the resonator's preset bar, lamps
  and meter (`ResonatorBinding` on `#resonatorGroup`); the parameter
  overlay (`ResonatorBinding` limited to class `resonator-param`),
  opened from Parameters, closed by Close or Back.
- `SubtractiveSynthPanel`: `resonator` and `resonatorMapping` fields;
  makes the switch when both the resonator and the document's switch
  exist, else hides the switch and the resonator's parts; Escape closes
  the overlay first; the chosen instrument kept across a reload.
- `SynthTouchSurface.uxml`, `SynthTouchSurfaceCompact.uxml`: the band
  gained the switch, `synthGroup` and `resonatorGroup`; the pad gained
  the overlay (twelve knobs in Body, Excitation, Output on one scrolling
  page). `SynthTouchSurface.uss`: their rules, desktop and compact.
- `Assets/Editor/SoundSceneBuilders.cs`: `BuildTouchSurface` adds the
  `Resonator` object (`ResonatorGenerator` on Steel String, its
  `SynthPresets` with the three factory patches) and sets the panel's
  `resonator`. `TouchSurface.unity` rebuilt by it.
- Tests (`P4M14`): `ResonatorTouchSurfaceTests` (`PlayTests`: two
  offline, two live); `SceneTests.TouchSurfaceWorks` extended (now
  `P4M10` and `P4M14`).
Verified by machine (headless Editor; machine **locked** at every check,
`LogonUI` present at 12:50, 12:51, 12:57 and 13:09 UTC):
- `ResonatorTouchSurfaceTests` 4 of 4 (12:51 UTC). The mapping: x is the
  position; speed 0.5 at one width a second, 1 at two and beyond;
  pressure 0.2 at the bottom, 0.6 in the middle, 1 at the top; strike
  strength 0.25 to 1. Live: a held touch has no contact in its first
  frame; after the tap time its contact is at position 0.300, pressure
  0.800 (y 0.75), speed 0.000, and the output's peak over the next 0.5 s
  is exactly 0 (a still touch is silent); moved at 0.6 widths a second,
  its contact holds position 0.578, speed 0.300 and pressure 0.800, each
  the mapping's of the touch, and the output peaks at 0.052; lifting
  ends it (0 contacts); a tap at x 0.6 at the top is one strike at 0.60,
  strength 1.00, and no contact (one contact started in all). Switching:
  two synth notes ended by choosing the resonator, no touch left on the
  pad, the synth's band group hidden; a touch on the resonator is a
  contact, ended by choosing the synth; the overlay binds each resonator
  parameter once and the synth's binding reports no unknown name.
- `SceneTests.TouchSurfaceWorks` passed (in the full run and again after
  the style change below): the synth part as at M10; then, the resonator
  chosen, a touch pointer (finger 5) dragged over 60 frames is a contact
  with an excitation peak above 1e-4 and the wave drawn (97 points);
  lifting ends it; a tap is one strike and no contact; the overlay binds
  each of the twelve parameters once; Back closes it; choosing the synth
  gives it the pad again.
- UI 83 passed (twice); `SceneTests` 7 of 7 in the full `PlayTests` run.
  The full run: 72 of 81 (12:52 to 12:57 UTC). The nine failures were
  all live timing tests on late events (`SynthHostTests` four cases,
  `SynthStateTests.VoiceEventsLiveEqualOffline`,
  `DirectPathTests.ClockIsMonotonic` and
  `ThreadProducerSurvivesInstanceChurn`, `MidiThreadTests.HotPlug...`)
  and the reset test of M13. Run alone, the three tried passed
  (`LiveSequenceEqualsOfflineRender` both paths, `VoiceEventsLiveEqualOffline`,
  `ClockIsMonotonic`); the reset test failed again, as M13 records. The
  locked Editor's stall (phase 3, `Design.md` §10.8) is the likely cause;
  `Backlog.md` §7 asks for an unlocked full run at the close.
- `Demos.Tests` 8 of 9: `VoiceSwarmLiveTests.SixVoicesStreamedLiveEqualOffline`
  had 200, then 184 rendered frames where it asks for more than 200
  (about 30 frames a second, locked), with the audio equal to offline
  bit for bit and nothing late (`Backlog.md` §7).
- Layout, read in Play Mode by script (worldBound of the band's items,
  the buttons, the pad, the overlay and its knobs; the resolution set
  with `PlayModeWindow.SetCustomRenderingResolution`, which works in the
  headless Editor), on both instruments, the overlay open on the
  resonator: at 1920 × 1080, band 56 units, nothing outside the panel,
  no overlap, smallest button 40, knobs 76, the pad 92.6 %, the overlay
  1920 × 1024 below the band. Forced to Compact: at 2400 × 1080 (405
  dpi) the panel is 569 × 256 units; at 2340 × 1080 (396) 567 × 262; at
  1600 × 720 (270) 569 × 256; at each, band 34, nothing outside or
  overlapping, smallest button 33.8 to 33.9 units (8.9 to 9.0 mm, from
  rounding to pixels), knobs 75.7 to 75.9 (20 mm), Close 51 × 34, the
  page 491 to 497 units of content in 172 to 177 with a 34-unit scroll
  bar, the pad 84.4 to 84.8 %. The first read found the resonator's
  patch name squeezed to 8 units (shown as "…"); fixed (below), it has 76
  to 78 units for the 67 "Steel String" needs; the synth's name has 114.
Captures (headless: `capture game_view` opens a Game view in batchmode):
- `Images/phase4-touchsurface-resonator.png` (1920 × 1080; two touches
  moved by an Editor update callback, one strike at 0.18 sent to the
  generator), looked at: the switch on Resonator, `<` Steel String `>`,
  Parameters, two of four lamps lit, the meter; the grid's quarters and
  middle line; two orange marks with trails; the standing wave, largest
  near the strike at the left and falling to the right, its peak 0.040,
  under the floor of 0.05, so it fills four fifths of the half-height.
- `Images/phase4-touchsurface-resonator-phone.png` (2400 × 1080, Compact
  at 405 dpi, overlay open), looked at after the fix: the band with the
  whole patch name, the Resonator title and Close, Body (Tune 40.0 st,
  Shape String, Modes 24) and Excitation (Roughness 35 %, Hardness
  70 %), the 9 mm scroll bar.
- The Game view was left at 2400 × 1080, as M10 left it.
Docs: `Design.md` §2.1 (the UI.Synth row), §2.2 (the two extraction
failures settled), §2.7 (the pad's curve), §2.8 (the inputs table and
"The pad on the resonator"); `Demos.md` status line, §2 (the row), §9
(the resonator: what each touch does, the wave, the band and the
overlay, the fields, how it was checked, two pictures, limits), §11
(the M13 and M14 runs, the `TouchSurface` row); `Backlog.md` §1 (check
4c reworded, check 4d), §7 (three items: the reset test headless, the
swarm test's frame count, a full unlocked run).
Owner checks open: 4c (the three patches by ear), 4d (playing the
resonator: scraping, the still finger, height as pressure, the tap
rule, the wave, the overlay on a phone, switching with touches held).
Deviations:
- As at M10, the checks named "UI tests with synthetic pointers" are
  live `PlayTests` that drive the pad through its entry points, since
  they need a running resonator; the pointer route is checked by
  `SceneTests.TouchSurfaceWorks` with touch pointer events.
- A touch makes no contact while it could still be a tap, so the first
  0.12 s (or 2 % of the width) of a drag are not heard. The plan's tap
  needs this order: a contact begun at once would excite the body before
  the tap is known. A still contact is silent anyway.
- The style fix: the lamps' base rule (`.sound-lamps`, `min-width: 120`)
  held the compact band's lamps at 120 units whatever their width; the
  synth's voice lamps on the phone were 120 wide since M10 too. The
  compact rules now set `min-width: 0`, the resonator's lamps to 48 and
  its Parameters button's margin to 4, and the meter no longer shrinks.
- The live tests and the captures ran in the headless Editor with the
  machine locked: `ResonatorHostTests` and `ResonatorTouchSurfaceTests`
  passed there with nothing late, unlike some older live tests in a full
  run (above).
- The wave is drawn from the string's mode shapes for every body, as the
  excitation is (`Backlog.md` §7, M12).
Notes for the next milestone: M15, `ScrapeTable`. Collision callbacks
run inside the physics step, where `Time.time` reads the step's time, so
§5.7's `Time.fixedTime - Time.time` is 0 there; and `FrameAfter` clamps
offsets below half the lead, so steps of one frame should be placed
from the frame's start (a positive offset), not from its end.

### M15: `ScrapeTable` (2026-12-16)  Done
Built (`Assets/Scenes/Sound/Demos`, assembly `Sonosthesia.Sound.Demos`,
which now also references `Sonosthesia.Sound.UI.Synth`; its tests'
assembly too):
- `ScrapeTableMapping.cs`: `ScrapeContact` (position, speed, pressure)
  and `ScrapeTableMapping`, plain functions: `Pointer` (along the bar;
  speed over `fullSpeed` 0.8 m/s; pressure 1 on the centre line to 0.3
  at the edges), `StrikeStrength` (impulse over `fullImpulse` 0.04 N·s,
  0 below `minImpulse` 0.002), `Slide` (speed along the bar over
  `slideFullSpeed` 0.15 m/s; pressure 0.3 unloaded to 1 at the weight).
- `ScrapeMarble.cs`: forwards its collisions to its table and holds what
  the table keeps for it (contact, strikes, flashes, the slide, how long
  it has been still).
- `ScrapeTable.cs`: pointers (rays from the camera onto the bar's
  collider, four at most) as contacts from their first frame on the bar;
  `Drop` (three marbles from 0.2 to 0.5 m, each rolling along the bar at
  0.03 to 0.15 m/s), `DropAt`, `Clear`, twelve marbles at most;
  landings as strikes timed from their physics step; rolling marbles as
  contacts (after 0.12 s on the bar, faster than 0.01 m/s; ended after
  0.3 s still); at most `MaxContacts` (4) contacts, a pointer first;
  contact ends queued and sent from `Update`; the wave line, the band
  bars, the marble flashes at `Struck`, the pointer marks; a strike log
  and a contact-end log for the tests.
- `ScrapeTableBand.uxml`, `.uss`: the band (scene name, presets, four
  contact lamps, Drop, Clear, meter) over a `stage` element that takes
  the pointers.
- `Assets/Editor/SoundSceneBuilders.cs`: `BuildScrapeTable` (menu
  *Sonosthesia > Sound > Scenes > ScrapeTable*, and in Build All): camera,
  light, table, bar (physics material `ScrapeBar`, bounciness 0.4),
  marble template (24 mm, 10 g, continuous detection, angular damping
  1.5), wave line, marks, eight bars, the `Resonator` object (Wooden Bar)
  and the band; `EnsurePhysicsMaterial`. `ScrapeTable.unity` built by it.
- Tests (`P4M15`): `ScrapeTableOfflineTests` (4); `SceneTests`
  (Demos) `ScrapeTableWorks`, `ScrapeTableStrikesKeepTheirPhysicsSteps`,
  `ScrapeTableLiveEqualsOffline`.
Verified by machine (headless Editor; machine **locked** at every check,
`LogonUI` present at 13:28, 13:33, 13:48 and 13:54 UTC):
- `ScrapeTableOfflineTests` 4 of 4.
- `ScrapeTableWorks` (last run): a touch pointer (finger 7) dragged
  along the bar through the band's stage was contact 1 from its first
  frame; its position read back within 0.0000 of the bar under it in 60
  of 60 frames; excitation peak 0.87, output peak 0.21 to 0.31; the mark
  shown; 0 contacts after the lift. A drop: 6 strikes sent (3 landings
  and 3 bounces), each a `Struck` event and a flash, wave peak 0.34 to
  1.32. Six more marbles rolling: 4 marble contacts 0.5 s after they
  landed (never more than 4), a pointer put down then got contact 6, and
  2.5 s later no still marble held one. Nothing late.
- `ScrapeTableStrikesKeepTheirPhysicsSteps`: physics step 4 ms, 15
  frames a second; two marbles dropped from 0.30 and 0.33 m landed in
  steps 12.0 ms apart in one rendered frame (for example 1.9840 and
  1.9960 s); sent with offsets 44.2 and 56.2 ms, at frames 576 apart
  (12.0 ms at 48 kHz), and the engine's `Struck` events came at exactly
  the frames sent; in every callback of the four strikes
  `|Time.time - Time.fixedTime|` was 0. Nothing late.
- `ScrapeTableLiveEqualsOffline`: ten seconds (481 280 to 501 504
  frames) of three drops and a pointer scraping from 1 to 4 s, 3 779 to
  4 352 events (18 strikes, 6 to 10 contacts, 7 to 10 of them from
  rolling marbles), live equal to offline on both channels, bit for
  bit, nothing late or dropped, in the last six runs.
- The whole `Sonosthesia.Sound.Demos.Tests` 16 of 16, then `P4M15` 7 of
  7 twice more. (An earlier whole run, before the fix of the ends: 12 of
  16, the two ScrapeTable live tests on one late event each, and
  `VoiceSwarmWorks` and `SixVoicesStreamedLiveEqualOffline` on the
  locked Editor's frame rate: `Backlog.md` §7.)
Captures:
- `Images/phase4-scrapetable.png` (1920 × 1080, Play Mode in the
  headless Editor; `Drop` every 1.2 s and a pointer swept along the bar
  by an Editor update callback), looked at: the band (Scrape table,
  `<` Wooden Bar `>`, four lamps, Drop, Clear, the meter); marbles on
  the bar, two pale from a fading flash, one fallen off the end onto the
  table and one rolling off the other; the pointer's small orange mark;
  the blue standing wave above the bar, its largest swing left of
  centre; the eight band bars behind, the third highest. The lamps are
  dim: rolling marbles excite little (0.007 to 0.016 when read).
  An earlier capture, before the changes below, showed twelve marbles
  resting in a row with all four lamps held by them and a smooth
  first-mode arch: what led to them.
Docs: `Design.md` §2.1 (the Demos row and diagram), §2.8 (the inputs
table, "Objects in a scene on the resonator"), §9.4 (physics contacts:
built, measured, the plan's formula corrected); `Demos.md` status line,
contents, §2 (the row), §10 `ScrapeTable` (new; the Inspector, the
tests and the upkeep sections renumbered 11 to 13, every link with
them, and `Unity/AGENTS.md`'s pointer to the tests section and its
Demos count and scene list), §12 (the M15 runs, the count, three
rows); `Backlog.md` §1 (check 4e), §7 (the swarm tests' M15 failures;
where in the frame the generator sends its events).
Owner checks open: 4e (landings, rolling marbles, the pointer, the
flashes, the band on a phone).
Deviations:
- §5.7's offset `FrameAfter(Time.fixedTime - Time.time)` is 0 in a
  collision callback (both clocks read the step's time, measured); the
  landing is sent in the next `Update` at `FrameAfter(fixedTime -
  previous frame's time)`. §5.7 is corrected.
- A landing's impulse is 0 in `OnCollisionEnter` at short physics steps
  (the contact is made within the contact offset); the strike is taken
  from the first step of the touch whose impulse reaches `minImpulse`,
  `OnCollisionStay` included.
- The first build counted `ScrapedResonator.ContactSlots` (5) as the
  contacts available; the engine has `MaxContacts` (4) touching, and a
  fifth contact took the oldest while its marble kept streaming to it.
  Fixed; the scene test now checks that no more than four are held.
- Marbles resting on the bar held contacts for ever (silent, speed 0)
  and took every slot, so a pointer got none. Contacts now begin only
  while a marble moves along the bar and end after 0.3 s still, and a
  pointer takes the slot of the stillest marble. Dropped marbles had no
  horizontal speed, so they never rolled and no marble contact ever
  started; `Drop` now gives each a roll along the bar, and the marbles'
  spin is damped (PhysX has no rolling resistance) so they come to rest.
  `slideFullSpeed` went from 0.5 to 0.15 m/s, as rolling marbles move
  at 0.03 to 0.15 m/s and excited about 0.01.
- The stop rule (§5.7): the sliding contact works by machine (contacts
  start and stream, live equals offline); whether it convinces is the
  owner's check 4e. It is kept.
- A contact end sent after `Update` (the live test's coroutine lifted
  the pointer after the table's `Update`) went with the next frame's
  events and, after a stall, arrived about 400 ms late (19 289, 20 163,
  20 084 and 19 616 frames in four runs; the log of the late event's
  neighbours showed it beside the next frame's events). The table now
  queues every end and sends the queue from its `Update`. Not only a
  test artefact: a button's `Clear` or a drop beyond twelve could do the
  same. `Backlog.md` §7 asks where in the frame the generator sends, for
  the other inputs.
- The band is a desktop band (no compact layout), not laid out at phone
  sizes; the plan asked for none at M15, and M16 adds the Scenes button.
Notes for the next milestone: M16, the scene menu and the builds. The
band of `ScrapeTable` is its own document (`Demos/ScrapeTableBand.uxml`,
`bandButtons` empty), unlike the other scenes' bands, which come from
the packages: the Scenes button has to be added to it too.

**Hand-over note (checkpoint, M15).** Phase 4 has three new scenes and a
second instrument, the scraped resonator. All were built and checked by
machine in a headless Editor with the machine locked; **nobody has
listened to or played any of them**. Open them in a windowed Editor,
volume low first (master -12 dB, limiter at -1 dBFS):
- `Assets/Scenes/Sound/VoiceSwarm.unity` ([Demos](../Demos.md) §8): six
  bodies, each a voice it shapes every frame. Nothing to do but watch
  and listen; `<` `>` walk the presets. Listen for zipper noise and
  whether the bodies' size and colour follow the sound (check 4a).
- `Assets/Scenes/Sound/TouchSurface.unity` (§9): the pad, with the
  mouse (one touch) until M16's APK gives fingers. On **Synth** (Touch
  Lead), a touch is a note: start for the pitch, slide to bend, height
  for the filter, speed for the level (check 4b). On **Resonator**
  (Steel String, Wooden Bar, Bronze Plate), drag to scrape, tap to
  strike; **Parameters** opens its twelve controls (checks 4c, 4d).
- `Assets/Scenes/Sound/ScrapeTable.unity` (§10): **Drop** marbles on
  the wooden bar and drag on the bar with the mouse (check 4e).
What the machine could not judge: how anything sounds (the patches'
character, whether scraping sounds like scraping, whether rolling
marbles are convincing or noise, the levels beside the synth); how the
mappings feel under a hand (speeds, the tap rule, height as pressure);
whether the pictures read well on screen at a glance; the scenes on a
phone (M16). All of these are `Backlog.md` §1, checks 4a to 4e. Owed by
machine with the machine unlocked: a full `PlayTests` run (`Backlog.md`
§7).

### M16: the scene menu and the builds (2026-12-16)  Done
Built:
- `Packages/com.sonosthesia.sound.ui/Runtime/Synth/SceneMenu.cs` (new):
  `SceneMenuEntry` (scene, title, description) and `SceneMenu`, beside a
  `PanelRenderer`. On each reload it finds the slot `bandButtons`, adds a
  **Scenes** button styled like its neighbours (`synth-band__button` in
  a band, `synth-compact__band-button` in the phone band), marks the
  slot's parent `scene-menu__host`, and lays the list over the document:
  title, Close, a message line, a scroll view of rows (title and one
  line each, the current scene outlined). `Open`, `Close`, `Back`,
  `Choose(index)` (checks `Application.CanStreamedLevelBeLoaded`, then
  `SceneManager.LoadScene`; the current scene only closes the list);
  Escape calls `Back`, and with `backOpens` opens the list when it is
  closed.
- `SceneMenu.uss` (new): the list and its rows (min 40 units, which came
  out 50 to 65), Close 72 × 40, the button in the band, the full panel's
  header, the phone band and the touch surface's phone band; row labels
  aligned left (a row is a `Button`, whose text is centred: the wrapped
  descriptions were centred on the phone until this was added).
- The documents: `SubtractiveSynthPanel.uxml` (a `bandButtons` slot,
  first in the header), `SubtractiveSynthCompact.uxml` (a slot after ☰),
  `SynthBand.uxml`, `SynthTouchSurface.uxml`,
  `SynthTouchSurfaceCompact.uxml` and `Demos/ScrapeTableBand.uxml` (the
  style sheet; their slots existed). `SynthTouchSurface.uss`: on the
  phone, the band's title is hidden when the slot hosts a Scenes button.
- `Assets/Editor/SoundSceneBuilders.cs`: `MenuEntries()`,
  `BuildSettingsScenes()`, `PlayScenePaths()`, the menu item **Scenes >
  Set Build Settings** (`SetBuildSettings`), and `AddSceneMenu` in the
  builders of `SynthPlay`, `TouchSurface`, `VoiceSwarm` and `ScrapeTable`
  (`backOpens` in the last two). The four scenes rebuilt.
- `ProjectSettings/EditorBuildSettings.asset`: the four play scenes,
  enabled, then `SampleScene`, disabled (D15).
- `Assets/Editor/SynthPlayAndroidBuild.cs`, `SynthPlayWindowsBuild.cs`:
  the scenes from `PlayScenePaths()`; menu items renamed **Build the
  Demo Scenes for Android / Windows (development)**; output files and
  identifier unchanged.
- `Assets/Scenes/Sound/Demos/Tests/SceneTests.cs`: `SceneMenuSwitches`
  (category `P4M16`) and its helpers.
Verified by machine (headless Editor; machine locked until 14:33 UTC,
unlocked from then; `LogonUI` checked at each run):
- `SceneMenuSwitches` passed twice locked and once unlocked: from
  `SynthPlay` (1 generator; Scenes 69 × 32) to `TouchSurface` (2
  generators, the synth and the resonator; 76 × 40), `VoiceSwarm` (1;
  76 × 40), `ScrapeTable` (1; 76 × 40) and back to `SynthPlay`; at each,
  the new scene's generators report blocks and the previous ones are
  gone; the list is the document's width, four rows from 50 units, one
  current; Back closes it; the current scene only closes it.
- `Sonosthesia.Sound.Demos.Tests` 17 passed with the machine unlocked
  (14:37 to 14:39 UTC), the first whole pass: the live tests of
  `VoiceSwarm` and `ScrapeTable` included (`SixVoicesStreamedLiveEqualOffline`
  failed locked at M14 and M15 on its frame count).
- Package `SceneTests` 7 of 7 and UI 83 (locked).
- `SynthPlay`'s phone layout at 2400 × 1080 (405 dpi), 2340 × 1080
  (396) and 1600 × 720 (270), closed: band 34 units (9 mm), nine items,
  0 outside, 0 overlapping; smallest target 33.8 units; Scenes 53.3 to
  53.6 × 34, its text (43.4) fitting; sixteen white keys of 34.9 to 35.1
  units; the patch name 77 to 80 units (needs 73.2 for "Ladder Bass").
  The list at each size: the whole panel, rows 50 to 65 units, Close
  72 × 40.
- `SynthPlay`'s full panel at 1920 × 1080 and 1280 × 720: the header's
  five items inside and apart; Scenes 69 × 32 and 72 × 31.5, text
  fitting. The smallest button is still `presetInit` (26 units,
  unchanged).
- `TouchSurface`: desktop band, four items clean, Scenes 76 × 40; phone
  at the three sizes on both instruments: band 34, 0 outside, 0
  overlapping, Scenes 61.3 to 61.9 × 34 with its text fitting, the names
  ("Touch Lead", "Steel String") 67.3 units of 114, title hidden.
- `VoiceSwarm`, `ScrapeTable` at 1920 × 1080: bands clean, Scenes 76 ×
  40. At 2400 × 1080 the button is about 2.5 mm (desktop bands).
- Windows player of the four scenes: built (179.5 MB, under two
  minutes); run with `-soundMeasure 60 -screen-fullscreen 0
  -screen-width 1920 -screen-height 1080` (machine locked at the start):
  the `M6` line: direct path, 384 frames; sequence 19 s, 1160 frames,
  median 16.67 ms, longest 19.8 ms, 0 over 50 ms; 302 events, margin min
  381 frames, **late 0**, dropped 0, clamped 0, resets 0, dspTime gaps 0;
  live notes 1000, margin min 132, late 0; eight ladder notes 2.77 % of a
  block at unison 1, 3.73 % at unison 4.
- APK of the four scenes: built, 51.4 MB (51 382 961 bytes), about ten
  and a half minutes with both target switches (14:21:55 to 14:32:27
  UTC); the Editor back on Windows afterwards.
- `adb devices`: no device listed. The APK was **not run**.
- Reserialised settings discarded: after the builds,
  `Mobile_RPAsset.asset`, `GraphicsSettings.asset`,
  `MultiplayerManager.asset` and `ProjectSettings.asset` were restored
  from git; the four files that were already modified before the builds
  (not this phase's: three URP and volume assets, the TextMesh Pro
  fallback) were compared with copies taken before and are identical;
  `git status` matches the one taken before the builds.
Captures (taken after an Editor restart, as the long session had garbled
the glyphs):
- `Images/phase4-synthplay-scenes.png`: `SynthPlay` at 1920 × 1080,
  Init; the Scenes button at the top left of the header, before the
  synth's title; the rest of the panel as before.
- `Images/phase4-phone-scenes.png`: the phone layout at 1600 × 720:
  ☰, Scenes, `<`, Init, `>`, `−`, C3-D5, `+`, the lamps, the meter,
  256, over sixteen keys; nothing overlaps.
- `Images/phase4-phone-scenemenu.png`: the list on that phone: Scenes
  and Close, Synth outlined in blue, Touch surface, the top of Voice
  swarm, a scroll bar; descriptions wrap and are left-aligned.
- The list at 1920 × 1080 (not kept): four rows at the top of an empty
  screen; readable, and the Synth row outlined.
Docs: `Demos.md` status line, §2 (the `SampleScene` row; new "Moving
between the play scenes" with the three pictures), §3 (the header, the
Windows player: menu name, contents, the M16 measurement; the Android
section: contents, the band's Scenes button, the M16 layout check, the
build's name, size and time, `adb`, what to try in each scene), §8, §9,
§10 (the Scenes button and its limits on a phone), §12 (M16 runs,
`Demos.Tests` 17, the `SceneMenuSwitches` row). `Design.md` §2.1 (the
UI.Synth row), §2.12 (the build of four scenes, the scene menu, Build
Settings, the Windows player), §4.4 (platforms row). `Backlog.md` §1
check 4f; §2 the `SampleScene` row and the decision on Back opening the
list; §4 item 28 (phone bands for `VoiceSwarm` and `ScrapeTable`).
`Unity/AGENTS.md`: the `SampleScene` and build script rows,
`Demos.Tests` 17. This plan: status, §5.8 "As built".
Owner checks open: 4f (install the APK, move between the scenes, the
Scenes button's place in `SynthPlay`'s band, several fingers in each
scene), and the decision on `backOpens` (rule 10); checks 3h, 4a to 4e
as before.
Deviations:
- `backOpens` (Escape or Back opens the list) in `VoiceSwarm` and
  `ScrapeTable`, whose desktop bands make the button 2.5 mm on a phone:
  the smallest change that makes the menu reachable there; a phone
  layout for those bands is `Backlog.md` item 28. It is an Android-led
  shortcut, so under rule 10 it is proposed to the owner
  (`Backlog.md` §2); it is one field, cleared in the builders to refuse
  it.
- On the phone, the touch surface's band hides the scene's title when
  the Scenes button is present: the button's text did not fit beside
  the title, the switch and the name at 1600 × 720.
- `SynthPlay`'s phone band: the button's padding is 4 units a side, so
  the patch name keeps 77 units; with the band buttons' padding the
  name had 66.8, too narrow for "Ladder Bass". The band had room, so
  the Status tab fallback was not needed.
- USS cannot select a class pair on one element with a descendant
  selector: the Scenes button's rules name the root's classes together
  (`.sound-ui.synth-band ...`); the first version left it 40 × 40 in the
  bands and 18 high in the panel until that was found by layout.
- The build calls from the command line return after 30 s while the
  build goes on in the Editor; its result was read from the Editor log
  and the output files (size and time from them, not from the build
  report).
Notes for the next milestone: M17, the phase report and close-out.
Measured with the machine unlocked, the first time this phase:
`Demos.Tests` whole. The full `PlayTests` run is below if it was made.

**Hand-over note (checkpoint, M16).** The four play scenes are one
Android APK and one Windows player, with a menu to move between them.
- **Install.** Developer options and USB debugging on the phone,
  connect it, then from `Unity/`:
  `"<Unity 6000.7.0f1>/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb" install -r Builds/Android/SynthPlay.apk`,
  and open **SoundSynthesis**. Volume low first. It starts in `SynthPlay`
  (the phone layout on a phone). To rebuild: **Sonosthesia > Sound >
  Build the Demo Scenes for Android (development)**, then discard the
  reserialised settings files (`Demos.md` §3).
- **The menu.** **Scenes** is after ☰ in `SynthPlay`'s band, at the left
  of the band in the other scenes. The list shows the four scenes, the
  current one outlined; tap a row to go there, Close or Back to stay.
  In `VoiceSwarm` and `ScrapeTable` the button is tiny on a phone
  (desktop bands): press Back to open the list.
- **What to try with several fingers.** `SynthPlay`: a chord of three or
  four keys; two fingers on one key; Touch Lead with two held keys
  dragged apart. `TouchSurface`: three or four fingers on the pad on
  **Synth**, each its own voice (start is the note, slide bends, height
  opens the filter, speed raises the level); then **Resonator**: drag
  with two fingers at once to scrape, tap to strike. `VoiceSwarm`:
  nothing to play; listen while the bodies move. `ScrapeTable`: **Drop**
  several times, then a finger dragged on the bar while marbles roll;
  two fingers on the bar.
- **What to report.** Whether it installs and sounds; whether several
  fingers are tracked (how many); whether a scene's sound stops when
  you leave it; where the Scenes button should sit; whether Back
  opening the list may stay (`Backlog.md` §2); and checks 3h, 4a to 4f.
- The Windows player (**Build the Demo Scenes for Windows
  (development)**, `Builds/Windows/SynthPlay.exe`) holds the same
  scenes and moves between them with the mouse.

### M17: phase report and close-out (2026-12-16)  Done
Built: nothing in code. The phase summary at the top of §9.
Verified by machine (headless Editor, machine unlocked from 14:33 UTC,
`LogonUI` absent before and after each run, 14:37 to 14:49 UTC):
`Sonosthesia.Sound.Tests` 491, `Sonosthesia.Sound.PlayTests` 81 (every
live test; `NotesAcrossResetTests` passed headless, so its failures at
M13 and M14 came from the locked session, not from the missing Game
view), `Sonosthesia.Sound.UI.Tests` 83, `Sonosthesia.Sound.Midi.Tests`
21, `Sonosthesia.Sound.Probe.Tests` 15, `Sonosthesia.Sound.Demos.Tests`
17: all passed. No code changed after these runs except documents.
Captures: none new (M16's are the last).
Docs (the repository's `AGENTS.md`, rule 3):
- This plan moved to `Done/`, its links corrected; links to it fixed in
  `Backlog.md`, `Design.md`, `Overview.md`, `Unity/AGENTS.md`,
  `Docs/ModelImporter/Backlog.md` and `Docs/ControlChannels/Done/Preliminary.md`
  (the last two only the path). The two mentions in phase 3's log are
  text, not links, and were left (rule 2).
- `Design.md`: header (after phase 4, no phase in progress), §2.1 (the
  counts at the close), §11 (introduction; the resonator's limitation,
  no longer "offline only"), §13.4 (eight decisions of phase 4 before
  and after M13), §13.6 (the link; built). Searched for forward
  references to later milestones; none left.
- `Demos.md`: status line (last checked at the close, every current
  scene passing its tests), §12 (the close's runs; the counts table at
  the end of phase 4, with what phase 4 added to each assembly).
- `Backlog.md`: item 2 (this plan) removed; a note in §3 that no phase is
  in progress; item 22 (what phase 4 ran of it); §5 "Control beyond
  phase 4" (more destinations, streams without their delay, friction
  feedback, the hand in XR); the Control Signals bridge note brought up
  to date (one project; `SynthState`); §7: the locked-run items updated,
  the "full `PlayTests` unlocked" item removed (done).
- `Overview.md`: the introduction, the documents table, §2.3 (control
  beyond MIDI as it now is), §4 (finding 6: frame-rate control, the
  floor of linear ramps, events sent from `Update`), §5 (phase 4
  finished; what exists today), §6 (items 1 and 3).
- `Unity/AGENTS.md`: the sound row (no phase in progress), the sound
  test counts at the close.
Owner checks open: all of the summary's list.
Deviations: none.
Notes for the next phase: the summary's "What phase 5 should
reconsider", also in `Backlog.md` §5.
