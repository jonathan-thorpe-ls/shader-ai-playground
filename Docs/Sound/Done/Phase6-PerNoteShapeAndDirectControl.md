# Sound Synthesis - Phase 6: Per-Note Shape and Direct Control

A proposal for the sixth phase of Sound: a note that carries the shape
of its own envelopes, per-voice values that replace the patch's, and
streams that are heard without their interval of delay.

**Status: finished on 2026-12-19**, the day it was written, at the
owner's request. Its defaults (§2.2, as corrected in §9.1) were
confirmed at the play checkpoint of M8. Summary at the top of §9. It is a **prerequisite of
[Virtual Instrument Phase 1](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md)**,
which plays the wavetable instrument from touches and collisions and
needs every note to have its own attack and release.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md), and in [Design.md](../Design.md): §2.3 (from
  a key press to sound), §2.5 (the render loop), §2.6 (voices), §2.11
  (modulation, note expressions and per-voice offsets), §2.14 (the
  wavetable instrument), §9 (control beyond MIDI) and §10.11 (control
  at 60 Hz).
- [Backlog.md](../Backlog.md) §5, "Control beyond phase 4": the questions
  this phase takes up.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md): the rules of the repository
  and of the Unity project, and how tests are run.
- [Virtual Instrument Overview](../../VirtualInstrument/Overview.md) and
  [Design](../../VirtualInstrument/Design.md) §7 and §8: what the first
  user of this phase will ask of the engine.

## Contents

1. [What phase 6 delivers](#1-what-phase-6-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 6 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline on this machine, the spikes | M0, M1 |
| B | Stage factors on the breakpoint envelope and on the wavetable instrument's notes | M2, M3 |
| C | The same on the subtractive synth's two envelopes | M4 |
| D | Absolute per-voice values | M5 |
| E | Streams without their interval of delay | M6 |
| F | The host's calls, a scene, the play checkpoint, the measurements, the close | M7 to M10 |

**Why.** Today an envelope belongs to the patch. A note-on carries a
pitch and a velocity and nothing else; a change of an envelope
parameter makes every sounding voice read its envelopes again; no
envelope time or curve is a destination of a route or of a per-voice
offset; and velocity only scales the amplitude. So two notes of one
patch always rise and fall the same way. An instrument played by a
nail and by a palm needs them to differ.

**Done when:**

1. A note of the wavetable instrument can carry, for each of its four
   envelopes, six stage factors: attack time, decay time, release
   time, attack curve, release curve and peak level. Sent with the
   note, they are in force from its first sample (M3).
2. The factors can change while the note sounds, with no jump in the
   envelope's value, and a change reaches that note only (M2, M3).
3. The subtractive synth's amplitude and filter envelopes take the
   same factors (M4).
4. A note that nobody addresses renders as before, sample for sample:
   every golden render holds, and its cost is the baseline's (M3, M4,
   M9).
5. The attack and release times measured on rendered notes follow the
   factors asked for, within the tolerance M1 sets (M9).
6. A voice can hold its own value of a destination in place of the
   patch's (M5).
7. A stream can be sent in a form that is heard without its interval
   of delay, and its delay, sidebands and overshoot are measured beside
   the present ramp's (M6).
8. One scene plays and shows all of it, is built by code and opened by
   a test, and its live output equals its offline render (M8).
9. The owner has listened at the play checkpoint of M8, and what the
   owner said is acted on or in the backlog.

Not in phase 6, and not to be started: any dependency on, or change
to, a package of another section; the consumer that plays the synth
from a channel (Virtual Instrument); the semi-modular instrument; the
scraped resonator; MPE in `com.sonosthesia.sound.midi`; new patch
fields; morphing between two drawn envelopes ([Backlog](../Backlog.md)).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

| Question | Decision |
| --- | --- |
| How notes get envelopes of their own | **The sound engine is changed**, in a phase of Sound written as a prerequisite to the first phase of Virtual Instrument. Not worked around from outside, and not a separate voice |
| How wide the phase is | **The wavetable instrument and the subtractive synth, and the two open control items**: absolute per-voice values, and streams without their interval of delay |
| What a note can change about an envelope | **Stage factors on every envelope**: attack, decay and release time, the bend of the attack and release curves, and a peak level, for each of the wavetable instrument's four envelopes and the subtractive synth's two. Zero is "as the patch". Set with the note and changeable while it sounds |
| The owner's checks | **The agent stops at named checkpoints** and the owner listens before the phase goes on |
| When it starts | **Not yet: documents only** until the owner says |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default |
| --- | --- | --- |
| D1 | The phase's number | 6. The semi-modular instrument, which the owner named on 2026-12-17 as the phase after phase 5, follows this one and has no number until its plan is written |
| D2 | What the three stages are on an envelope of up to eight points | **Attack**: the first segment. **Decay**: every segment after it up to the sustain point (to the last point when there is no sustain), a loop's segments included. **Release**: every segment after the sustain point, or after the loop's end. S1 checks that this is musical on the factory patches |
| D3 | Units | A time factor in octaves: the stage's times are multiplied by 2^x, with x clamped to ±6 (a sixty-fourth to sixty-four times). A curve bend is added to each segment's curve in its stage and the sum clamped to ±1. The peak level multiplies the envelope's output by max(0, 1 + v), with v in −1..1, as `Level` does. **Corrected at M3**: on the amplitude envelopes (wavetable envelope 4, the subtractive amp) the peak is *added to `Level`* instead, so that a peak factor and `Level` together never exceed what `Level` alone allows (rule 5); a bend's offset is clamped to ±2 so that it can cross the whole range of a curve |
| D4 | How they are addressed | As **new destinations** of the existing set: 24 on the wavetable instrument (38 become 62), and on the subtractive synth those its envelopes allow (D8). A per-voice offset reaches them through the present calls, and so does a route, so a patch can send velocity to an attack time as hardware synthesizers do |
| D5 | A note sent with its shape | One call on the host sends the note-on and a list of (destination, value) pairs stamped with the same frame. It adds no event type: an offset sent at the note-on's frame with a ramp of 0 is already in force from the first sample ([Design](../Design.md) §2.11) |
| D6 | A change while the note sounds | The segment being played is re-aimed from the present value over its remaining share of the new time, with no jump, as the envelope already does when the point it approaches changes. A release factor sent during the release shortens or lengthens what is left |
| D7 | Other voices | A stage factor never bumps the shared version that makes every voice read its envelopes again. Only the addressed note changes |
| D8 | The subtractive synth | Attack, decay and release time and peak level for each of `Amp` and `Filter`. Curve bends only if its envelope has a curve to bend; M0 reads the code and says. **M0: it has none** (`AdsrEnvelope` approaches each target exponentially, with no curve parameter), so 8 factors, no bend |
| D9 | Absolute per-voice values | `SetVoiceValue` (and its `At` form) gives a voice its own base value of a **destination**, in the parameter's own unit, in place of the patch's; routes and offsets still add to it; `ClearVoiceValue` returns the voice to the patch. Destinations only, not every parameter |
| D10 | Streams without the delay | A second stream mode, **predict**: each point aims at the value expected one interval ahead, by a straight line through the last two points, clamped to the destination's range. The present mode stays the default. The curve with a frame of look-ahead (Backlog item 26) is not built |
| D11 | The scene | `ShapePlay` in `Unity/Assets/Scenes/Sound`, by the sound scene builder: a wavetable patch on the on-screen keyboard where the height of the touch on a key sets the attack factor and the speed of the release sets the release factor; a scripted sweep that plays one note eleven times with one factor moving; a graph of the last note's effective envelope beside the patch's. Not added to the scene menu or the builds in this phase |
| D12 | Factory patches | None is changed, so their descriptor windows and bounces hold. The scene uses copies with routes from velocity to stage factors |
| D13 | Cost budgets | A note that nobody addresses: the baseline's cost, within the noise of the measurement. A note with every factor set and moving: at most 5 % more per voice. Both measured against a baseline taken at M0 on this machine |
| D14 | The checkpoint | One, at M8. The agent stops and waits for the owner |
| D15 | The published state | `SynthState` gains nothing unless the scene's graph needs it; if it does, the effective times of the amplitude envelope of each voice, and no more |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.sound`,
   `com.sonosthesia.sound.ui` (the envelope graph of the scene only),
   the sound section's folders under `Unity/Assets`, `Docs/Sound`, and
   the lines about this section in the two `AGENTS.md` files.
2. **No package of another section is changed or depended on**
   ([Overview](../Overview.md) §8). The first user of this phase is
   another section's package; it is not written here.
3. **The golden renders hold.** A note with no factor, no absolute
   value and no predicted stream is rendered by the arithmetic of
   phase 5, bit for bit.
4. **Nothing allocates on the audio thread**, and nothing there waits.
5. **Hearing safety first**: the clamp, the guard and the limiter stay
   in every host; no factor can raise a voice above what `Level`
   already allows.
6. **Write only what a milestone uses.**
7. **One Editor.** Other sections are built in the same Editor. Never
   start a second one on `Unity/`. Keep the project compiling at every
   step.
8. **Live equals offline** for the new scene, as for the others.
9. **Git.** Work on `dev`. Commit or push only when asked.
10. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
11. **Stop at the checkpoint of M8** and wait for the owner.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15) since 2026-12-18. Phases 1 to 5 were built and measured on Windows |
| Unity | 6000.7.0f1, one project in `Unity/`, shared with the other sections. The CLI is `~/.unity/bin/unity`; `Unity/AGENTS.md` still gives the Windows instructions |
| The engine | Three instruments. The wavetable instrument has four breakpoint envelopes per note (up to eight points, a sustain point, a loop; envelope 4 is the amplitude), sixteen routes and 38 destinations, each reachable by a per-voice offset. The subtractive synth has two envelopes, eight slots and ten destinations |
| A note-on | `NoteOn(pitch, velocity)` and `NoteOnAt` on the host, which return the voice's identifier at once |
| Streams | `StreamVoiceParameter`, once per frame; each value ramps over the time since the last, so a stream is heard one interval late |

**Not known, for M0 to find** (answered in §9.1):

- Whether Sound's test assemblies pass on the Mac. Some compare
  against C++ kernels built by `Native/build.bat` for Windows.
- The cost of a voice on this machine. Every budget so far is a
  Windows number.
- Whether the subtractive synth's envelope has a curve.

## 5. Design fixed for this phase

[Design](../Design.md) describes the engine as it is. This chapter adds
only what the phase fixes beyond it. M0 details it against the code.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Do the three stages of D2 make sense on the 32 factory patches of the wavetable instrument: is the first segment what is heard as the attack, and does scaling it by ±3 octaves keep each patch itself? | Propose another cut of the stages to the owner before M2 (for example a point marked in the patch as the end of the attack) |
| S2 | Can a stage's time be changed in the middle of a segment with no step in the envelope's value larger than one control update would give anyway? | Fix the envelope first; D6 depends on it |
| S3 | What do 24 more destinations cost a voice that does not use them, and one that uses all of them? | If the unused cost is measurable, keep the factors out of the destination set and give them their own per-voice block, addressed by the same calls |
| S4 | With predicted streams at 60 Hz, what are the delay, the sidebands and the overshoot on a step and on a sine sweep, against the present ramp ([Design](../Design.md) §10.11)? | Record the numbers; if prediction is worse on every measure, D10 is reported as not worth building and M6 stops there |

### 5.2 Stage factors on an envelope

```mermaid
flowchart LR
    P[Patch: points of the envelope<br/>time, level, curve] --> E
    F[Per-note stage factors:<br/>attack, decay, release time;<br/>attack and release curve; peak level] --> E
    R[Routes of the patch<br/>for example velocity to attack time] --> F
    O[Per-voice offsets<br/>sent with the note or while it sounds] --> F
    E[The note's envelope:<br/>each segment's time times 2^x,<br/>curve plus bend, output times level] --> V[The voice]
```

The patch's points are never copied or changed. A note reads them
through its factors at each control update. With every factor at zero
the envelope takes the path it takes today.

### 5.3 What the first user needs

[Virtual Instrument Design](../../VirtualInstrument/Design.md) §8 gives a
stream's begin as a note start at a sample frame with its shape, the
stream's changing fields as per-voice values streamed every frame, and
its end as a release whose shape is set just before the note-off. So:

- the shape sent with the note is in force from the first sample;
- the release factors sent in the same frame as the note-off, before
  it, shape that release;
- streamed values are heard as early as the engine allows (D10).

M7's hand-over note says how each is done, with the calls as built.

### 5.4 Tests

| Where | What |
| --- | --- |
| Edit Mode, the envelope | Each stage's time and curve against its factor; the sustain and the loop under a decay factor; a change in the middle of a segment (S2); a release factor sent during the release |
| Edit Mode, offline renders | The golden renders; a note with its shape against a render of a patch edited to the same shape; two notes of one patch with different shapes; a route from velocity to an attack time; an absolute value against the same value in the patch |
| Edit Mode, measurements | Rise and fall times measured on rendered notes against the factors; the stream modes of S4 |
| Play Mode | The scene: it opens, plays its sweep, and its live output equals its offline render |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the engine as it stands (the breakpoint envelope, the wavetable voice and synth, the subtractive voice, the host's note and stream calls). Run Sound's test assemblies on this machine and record what passes, what cannot run here and why. Take the cost baseline. Correct this plan and detail the milestones |
| M1 | A | The four spikes of §5.1, each with its result written in [Design](../Design.md) |
| M2 | B | Stage factors in the breakpoint envelope, with its tests |
| M3 | B | The wavetable instrument: the new destinations, offsets and routes; the golden renders; the offline tests of §5.4 |
| M4 | C | The subtractive synth: the same for its two envelopes |
| M5 | D | Absolute per-voice values |
| M6 | E | Predicted streams, with the measurements of S4 in the engine's own tests |
| M7 | F | The host: a note sent with its shape, the new calls on both note instruments. **Hand-over note for Virtual Instrument** |
| M8 | F | `ShapePlay`, its builder, its test, [Demos](../Demos.md). **Play checkpoint: stop** |
| M9 | F | The measurements: accuracy of the times, the cost against D13, the stream modes; in [Design](../Design.md) §10 |
| M10 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given what changed |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D15. Say that the phase may start |
| M1 | Read what S1 found: are the three stages the right cut of an envelope |
| M8 | **Play checkpoint.** In `ShapePlay`: is the range of the attack factor musical, and is its short end short enough for a nail against a palm; does a release reshaped while the note sounds stay continuous; does velocity to attack time feel like an instrument |
| M8 | Predicted streams against ramped ones on a dragged finger: is the delay felt in the first, and the overshoot heard in the second (this is also check 4b of phase 4) |
| M10 | Judge the phase: may Virtual Instrument Phase 1 start on it |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the checkpoint of M8, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M7 and at the close: what
  exists, how to use it, what differs from this plan and why. The note
  of M7 is written for the agent building Virtual Instrument Phase 1.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

**Summary.** Built M0 to M10 on 2026-12-19, on the Mac, in a headless
Editor and then the owner's. Every note of the wavetable instrument
and the subtractive synth can carry stage factors for its envelopes
(24 and 8 new destinations), sent with the note, changed while it
sounds, routed from velocity; a voice can hold absolute values in place
of the patch's; streams have a predicted mode with no delay. The host
has `NoteOn(pitch, velocity, shape)`, `NoteOff(id, release)` and
`SetVoiceValue` (hand-over note for Virtual Instrument in §9.4). The
scene is `ShapePlay`. Unaddressed notes render bit for bit as before
(the golden renders hold) at the cost they had; every factor moving
costs at most 4.9 % more; the times follow their factors within 1.3 ms
from −3 to +3 octaves. The owner played the scene and confirmed the
defaults. What it left open is in the [Backlog](../Backlog.md) under
"P6" (item 37: a released note's streams are forgotten by the patch's
release time).

### 9.1 M0: the baseline on the Mac (2026-12-19)

Started at the owner's request ("Implement" the plan), on the day it
was written, with the defaults of §2.2 as written. One headless Editor
(`~/.unity/bin/unity`, batch mode without `-quit`), shared with no
other session.

**Tests on the Mac, the code before phase 6:**

| Assembly | Result |
| --- | --- |
| `Sonosthesia.Sound.Tests` | 778 passed |
| `Sonosthesia.Sound.PlayTests` | 108 passed, 5 failed; the 8 golden renders passed. The 5 are of a headless Editor on this Mac, not of the engine: `NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset` (no computer-keyboard note in batch mode), `SceneTests.TouchSurfaceWorks` (a pad 140.8 px, under 144.56), `WavetablePlayCompactWorks` (controls outside the panel at 640 x 480), `WavetablePlayWorks` (the category chooser not built headless), `SynthMeasurementComponentTests.EveryPartCompletesAndThePatchComesBack` (unison 4 cost 468 not over 656, a Windows ratio) |
| `Sonosthesia.Sound.UI.Tests` | 114 passed |
| `Sonosthesia.Sound.Midi.Tests` | 21 passed |
| `Sonosthesia.Sound.Probe.Tests` | 12 passed, 3 skipped: the C++ kernels of `Native/build.bat` are Windows DLLs |
| `Sonosthesia.Sound.Demos.Tests` | 24 passed, 1 failed: `SceneTests.OrbitsWorks` ("Body 2 had events late", 67), a live timing test |

**The cost baseline** (`Phase6CostTests`, written for it, explicit,
category `P6Cost`): eight notes, best of five interleaved rounds, two
runs: the wavetable instrument's Plain configuration 65.93 and 65.90
ns per note-sample (medians about 66.0 to 66.3), the subtractive
ladder at unison 1 54.11 and 54.16. Spread under 1 %.

**The engine read.** The subtractive synth's `AdsrEnvelope` has no
curve (D8: no bends). The wavetable instrument had 38 destinations (39
with `None`); this plan's "38 become 62" holds. The ADSR's times are
read from the patch at every update, so a factor is applied where a
stage is entered (`Enter`) and a change re-enters the stage from the
present value.

**Plan corrections**, made in §2.2: D3 (the peak of an amplitude
envelope is added to `Level`; a bend's offset clamped to ±2), D8 (no
bends on the subtractive synth).

### 9.2 M1: the spikes (2026-12-19)

All four in [Design](../Design.md) §10.25. S1: the cut of D2 is the one
every factory patch was written with (25 attack-decay-release, 7
one-shots); releases follow the factor on all 19 that could be
measured, attacks over 20 ms on 10 of 13 (the 3 others are long pads
whose 2 s note ends before the slowed attack peaks). S2: a time change
keeps the value's place on its curve, and its step is the new speed's;
a bend change re-aims with no jump in the value. S3 (taken after M7,
when the code it measures existed): unaddressed notes at the baseline,
every factor moving at most +4.9 %; the factors stay in the
destination set. S4 (taken at M6): prediction removes the interval of
delay (16.7 ms at 60 Hz) and brings the stream 15 dB closer to the
trajectory as it happens, but overshoots a step by the whole step for
25 ms and follows the shape worse than a delayed ramp; the ramp stays
the default, as D10 had it. The owner's check of S1 is 6b in the
[Backlog](../Backlog.md) §1.

### 9.3 M2 to M6: the engine (2026-12-19)

As [Design](../Design.md) §2.17 describes. What differs from §5 or needed
deciding:

- **When factors are worked out.** §5.2 had "at each control update".
  A factor sent with the note must be in force from the first sample,
  so they are worked out in a pass before the envelopes advance, and
  the per-voice offsets now advance at the top of the update (before,
  in the middle). Routes read this update's velocity, key, random
  value, shared sources and LFO 1, and the previous update's
  envelopes, note-triggered modulators, note X and Y and LFO 2. The
  golden renders hold: nothing else moved.
- **Stages** follow D2, with two precisions: the release is only what
  follows a gate off *and has somewhere to go*, so a one-shot has none;
  a loop's segments are decay, and its return too.
- **A time change in mid-segment** rescales the segment's elapsed time
  and length together (it keeps its place on the curve) instead of
  re-aiming as D6 says; re-aiming from the present value would have
  restarted the curve's shape. A bend or a patch change re-aims as D6
  says.
- **Absolute values** are a new event kind, `SynthEvent.VoiceValue`
  (D5 added no event type; D9 needs one, since an absolute value is not
  an offset). A voice with one keeps its own copy of the patch's values
  (371 floats on the wavetable voice, 80 on the subtractive) and writes
  them only while it has one.
- **Tests changed**: `ModulationTests.EachDestinationMovesWhatItNames`
  skips the new subtractive factors except `AmpPeak`, which it checks
  against `Level`; `WavetableModulationTests.EveryDestinationAtItsExtremesIsBounded`
  counts `Env4Peak` among the destinations that may silence a note.
- **Cost.** The first measure after M7 found the subtractive synth's
  unaddressed notes 1.1 % over the baseline: each voice scanned its
  eight slots at each update for one that reaches a factor. The synth
  now does that once per control block (`SubtractiveParameters.AnySlotReachesAFactor`)
  and tells its voices; then +0.5 %, within the spread.

New tests: `StageFactorTests` (63, Edit Mode: the envelope, the ADSR,
the wavetable and subtractive renders against edited patches, two notes
with their own shapes, absolute values), `PredictedStreamTests` (5, in
`PlayTests` because they need the host's `SynthStreams`),
`Phase6Spikes` (S1, explicit), `Phase6CostTests` (explicit). After
M7: `Sonosthesia.Sound.Tests` 880 passed and 1 failed, the failure a
test of mine (it compared the left channel only, and the pan is a
balance), since fixed, and the 63 of `StageFactorTests` pass; the 8
golden renders pass.

### 9.4 M7: the host, and the hand-over note for Virtual Instrument (2026-12-19)

**For the agent building
[Virtual Instrument Phase 1](../../VirtualInstrument/Done/Phase1-ContactsToNotes.md).**
Everything below is on `NoteSynthGeneratorBase`, so on
`WavetableSynthGenerator` and `SubtractiveSynthGenerator`, in
`com.sonosthesia.sound` (assembly `Sonosthesia.Sound.Unity`, namespace
`Sonosthesia.Sound.Unity`). Call them from the main thread, as the
other note calls. They add no allocation to what `NoteOn` already does
(by reading of the code; no test measures it yet).

1. **A stream's begin: a note with its shape.**
   `int id = synth.NoteOnAt(pitch, velocity, engineFrame, shape)` (or
   `NoteOn(pitch, velocity, shape)` for "as soon as possible"), where
   `shape` is a `ReadOnlySpan<VoiceOffset>`. Build its pairs with
   `WavetableSynthGenerator.Offset(envelope, StageFactor.Attack, x)`
   (envelope 0 to 3; 3 is the amplitude) or
   `WavetableSynthGenerator.Offset(WavetableDestination.Filter1Cutoff, v)`
   for any other destination. Each pair is sent at the note-on's frame
   with a ramp of 0: in force from the first sample. A `stackalloc`
   span is fine; the host copies the values.
2. **The changing fields: per-voice values every frame.**
   `synth.StreamVoiceParameter(id, destination, value)` ramps each value
   over the time since the last, so the note hears it one interval
   late; `StreamVoiceParameter(id, destination, value, StreamMode.Predict)`
   (or the `VoiceStreamMode` property for all of them) aims one ramp
   ahead instead: no delay, but an overshoot on a sudden change
   ([Design](../Design.md) §10.25). Which to use is the owner's check at
   M8; start with the ramp. These are **offsets**, added to the patch.
   For a value that replaces the patch's, use
   `SetVoiceValue(id, destination, value)` / `SetVoiceValueAt(...,
   engineFrame, rampFrames)` and `ClearVoiceValue`; they are clamped to
   the destination's range.
3. **A stream's end: a release with its shape.**
   `synth.NoteOffAt(id, engineFrame, release)` sends the pairs, then the
   note-off, at one frame: the release they shape is that note-off's
   (`StageFactor.Release` and `StageFactor.ReleaseCurve` of envelope
   3 for the amplitude).
4. **Units.** Times in octaves (−6..6: +1 doubles the stage), bends
   −2..2 (added to the patch's curve, then clamped to ±1), peaks −1..1
   (on envelope 4, added to `Level`). A patch's route from velocity to a
   time needs amount 1/6 for one octave per unit of velocity.
5. **What a stage is** on the factory patches: envelope 4's first
   segment is the attack, the segment to the sustain the decay, the last
   the release. The plucks and percussion have no sustain: their release
   factor does nothing, and the decay factor shortens or lengthens the
   hit.
6. **What is not there.** No factor reaches the scraped resonator. The
   published state (`SynthState`) carries no factor (D15: nothing has
   needed it yet). `ReleaseSeconds`, which the host uses to forget a
   released note's streams, reads the patch and ignores a release
   factor: a note released with +6 octaves keeps sounding after the
   host has forgotten its streams, and a stream sent to it then starts
   from zero.

### 9.5 M8: ShapePlay, and the play checkpoint (2026-12-19)

`Unity/Assets/Scenes/Sound/ShapePlay.unity`, built by
`SoundSceneBuilders.BuildShapePlay` (**Sonosthesia > Sound > Scenes >
ShapePlay**, and in **Build All**), described in
[Demos](../Demos.md) §13. Its script is `ShapePlay` with `ShapePlayMapping`
in `Assets/Scenes/Sound/Demos`. Not in the scene menu or the builds
(D11). What differs from D11 and D12:

- **The patch** is a copy of **Sync Lead**, not of the scene menu's
  Glass Lead: Glass Lead is legato, so two keys would share a voice.
  The copy lives in the scene (D12: no factory patch changes) and adds
  one route, velocity to envelope 4's attack at −1/3 (a whole velocity
  shortens it by two octaves).
- **The keys are the scene's own** (thirteen, C4 to C5), not the
  on-screen keyboard of `com.sonosthesia.sound.ui`, which sends a plain
  `NoteOn`: the scene needs the height of a press and the speed of a
  lift. The sound.ui change is limited to the envelope graph, as rule 1
  allows: `BreakpointEditor.fixedSpan`, so the two graphs share an
  axis.
- **A sideways drag bends a held note**, streamed each frame in the
  mode a **Predict streams** toggle chooses: §7's check of predicted
  streams on a dragged finger needed something to drag. D11 had no
  such control.
- The sweep plays E4 every 1.2 s, held 0.5 s, the factor from −3 to +3
  octaves for a time, −1 to +1 for a bend and −0.8 to +0.8 for the
  peak (−1 would silence the first note). A release factor is sent
  with each note-off (exercising M7's `NoteOffAt(id, frame, release)`),
  the others with each note-on.

**Tests** (`Sonosthesia.Sound.Demos.Tests`): `SceneTests.ShapePlayMappings`
(Edit Mode) and `SceneTests.ShapePlayWorks` (the panel, the route, a
sweep of the release whose live output equals its offline render:
731 904 frames, 15.25 s, 33 events, nothing late, dropped or refused,
first difference none on either channel; the last note's graph has a
release eight times the patch's). Both passed. `Sonosthesia.Sound.UI.Tests`
114 passed after the graph change.

**The regression at M8**, headless on the Mac, against M0's (§9.1):
`Sonosthesia.Sound.Tests` 881 passed (M0's 778, the 63
`StageFactorTests`, and the cases that tests enumerating every
destination gained with the new ones); `PlayTests` 114 passed and 4 failed,
the four of M0's five headless failures (the fifth,
`SynthMeasurementComponentTests`, passed this time), with the 5
`PredictedStreamTests` and the 8 golden renders passed; UI 114 passed;
`Demos.Tests` 25 passed and 2 failed, `OrbitsWorks` and `StormWorks`,
both on late events in live play (`OrbitsWorks` failed so at M0;
`StormWorks` passed when run again alone). MIDI and Probe were not run
again: nothing they test changed.

**Stopped here** for the owner's play checkpoint (rule 11): checks 6c to
6g in the [Backlog](../Backlog.md) §1, with 6a (the defaults) and 6b (the
stages). M9 (the measurements of accuracy and cost, of which M1's are
already in [Design](../Design.md) §10.25) and M10 (the close) wait for it.

**The checkpoint passed** (2026-12-19): the owner reported "Checks done
on my side, all good", taken as checks 6a to 6g, so the defaults of
§2.2, as corrected in §9.1, are confirmed. The work went on to M9.

### 9.6 M9: the measurements (2026-12-19)

In [Design](../Design.md) §10.25 (the spikes, the cost after M7) and
§10.26 (the accuracy). `StageFactorTests.MeasuredTimesFollowTheFactors`
(category `P6M9`) reads attack, decay and release on rendered notes of
a straight-line envelope, one factor at a time from −3 to +3 octaves:
every time within 1.3 ms of the factor's (the measure's window is
1.33 ms), against a tolerance of 1.5 ms plus 1 %. Its first run failed
on the attack at +3 octaves: the test's note-off came at 500 ms,
before the 640 ms attack had ended; the note is now held 1.5 s. The
cost was not taken again: nothing in the engine changed after the
third run of §10.25. Done-when 5 holds, and with it the plan's
done-when 1 to 9.

### 9.7 M10: the close (2026-12-19)

This plan moved to `Done/`, its links one folder deeper; every
reference to it fixed (the Sound documents, the two `AGENTS.md` and
the links in the Virtual Instrument documents, which were not
otherwise changed). [Design](../Design.md) §2.17 describes what was
built and §13.9 the owner's decisions; [Demos](../Demos.md) §13 the scene,
checked at M8; the [Backlog](../Backlog.md) lost item 36 and the
phase's checks, and gained item 37 and the "P6" rows of §5 and §7; the
[Overview](../Overview.md) shows the phase finished. `Unity/AGENTS.md`
gives the test counts of the close.

