# Sound Synthesis - Phase 6: Per-Note Shape and Direct Control

A proposal for the sixth phase of Sound: a note that carries the shape
of its own envelopes, per-voice values that replace the patch's, and
streams that are heard without their interval of delay.

**Status: written on 2026-12-19, not started.** It waits for the owner
to confirm or change the defaults of §2.2 and to say that it may
start. It is a **prerequisite of
[Virtual Instrument Phase 1](../VirtualInstrument/Phase1-ContactsToNotes.md)**,
which plays the wavetable instrument from touches and collisions and
needs every note to have its own attack and release.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md), and in [Design.md](Design.md): §2.3 (from
  a key press to sound), §2.5 (the render loop), §2.6 (voices), §2.11
  (modulation, note expressions and per-voice offsets), §2.14 (the
  wavetable instrument), §9 (control beyond MIDI) and §10.11 (control
  at 60 Hz).
- [Backlog.md](Backlog.md) §5, "Control beyond phase 4": the questions
  this phase takes up.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md): the rules of the repository
  and of the Unity project, and how tests are run.
- [Virtual Instrument Overview](../VirtualInstrument/Overview.md) and
  [Design](../VirtualInstrument/Design.md) §7 and §8: what the first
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
fields; morphing between two drawn envelopes ([Backlog](Backlog.md)).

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
| D3 | Units | A time factor in octaves: the stage's times are multiplied by 2^x, with x clamped to ±6 (a sixty-fourth to sixty-four times). A curve bend is added to each segment's curve in its stage and the sum clamped to ±1. The peak level multiplies the envelope's output by max(0, 1 + v), with v in −1..1, as `Level` does |
| D4 | How they are addressed | As **new destinations** of the existing set: 24 on the wavetable instrument (38 become 62), and on the subtractive synth those its envelopes allow (D8). A per-voice offset reaches them through the present calls, and so does a route, so a patch can send velocity to an attack time as hardware synthesizers do |
| D5 | A note sent with its shape | One call on the host sends the note-on and a list of (destination, value) pairs stamped with the same frame. It adds no event type: an offset sent at the note-on's frame with a ramp of 0 is already in force from the first sample ([Design](Design.md) §2.11) |
| D6 | A change while the note sounds | The segment being played is re-aimed from the present value over its remaining share of the new time, with no jump, as the envelope already does when the point it approaches changes. A release factor sent during the release shortens or lengthens what is left |
| D7 | Other voices | A stage factor never bumps the shared version that makes every voice read its envelopes again. Only the addressed note changes |
| D8 | The subtractive synth | Attack, decay and release time and peak level for each of `Amp` and `Filter`. Curve bends only if its envelope has a curve to bend; M0 reads the code and says |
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
   ([Overview](Overview.md) §8). The first user of this phase is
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

**Not known, for M0 to find:**

- Whether Sound's test assemblies pass on the Mac. Some compare
  against C++ kernels built by `Native/build.bat` for Windows.
- The cost of a voice on this machine. Every budget so far is a
  Windows number.
- Whether the subtractive synth's envelope has a curve.

## 5. Design fixed for this phase

[Design](Design.md) describes the engine as it is. This chapter adds
only what the phase fixes beyond it. M0 details it against the code.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Do the three stages of D2 make sense on the 32 factory patches of the wavetable instrument: is the first segment what is heard as the attack, and does scaling it by ±3 octaves keep each patch itself? | Propose another cut of the stages to the owner before M2 (for example a point marked in the patch as the end of the attack) |
| S2 | Can a stage's time be changed in the middle of a segment with no step in the envelope's value larger than one control update would give anyway? | Fix the envelope first; D6 depends on it |
| S3 | What do 24 more destinations cost a voice that does not use them, and one that uses all of them? | If the unused cost is measurable, keep the factors out of the destination set and give them their own per-voice block, addressed by the same calls |
| S4 | With predicted streams at 60 Hz, what are the delay, the sidebands and the overshoot on a step and on a sine sweep, against the present ramp ([Design](Design.md) §10.11)? | Record the numbers; if prediction is worse on every measure, D10 is reported as not worth building and M6 stops there |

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

[Virtual Instrument Design](../VirtualInstrument/Design.md) §8 gives a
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
| M1 | A | The four spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | B | Stage factors in the breakpoint envelope, with its tests |
| M3 | B | The wavetable instrument: the new destinations, offsets and routes; the golden renders; the offline tests of §5.4 |
| M4 | C | The subtractive synth: the same for its two envelopes |
| M5 | D | Absolute per-voice values |
| M6 | E | Predicted streams, with the measurements of S4 in the engine's own tests |
| M7 | F | The host: a note sent with its shape, the new calls on both note instruments. **Hand-over note for Virtual Instrument** |
| M8 | F | `ShapePlay`, its builder, its test, [Demos](Demos.md). **Play checkpoint: stop** |
| M9 | F | The measurements: accuracy of the times, the cost against D13, the stream modes; in [Design](Design.md) §10 |
| M10 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given what changed |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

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

Nothing yet.
