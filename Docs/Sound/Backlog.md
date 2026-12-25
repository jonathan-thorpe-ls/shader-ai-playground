# Sound Synthesis - Backlog

Candidate work for the Sound section, highest priority first. When an
item is taken up it moves into a phase plan and leaves this file; when a
phase finishes, what it left open is added here.

The order was proposed when the documents were restructured on
2026-12-13, from the phase 1 log, the phase 2 plan and the research. On
2026-12-14 the owner took bands P1 and P2 into phase 3; the order of
the rest is not reviewed: reorder freely.

Sources: "P1" is the [phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md),
"P2" the [phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md),
"P3" the [phase 3 plan](Done/Phase3-LatencyRobustnessAndPhoneLayout.md)
and its log, "P4" the [phase 4 plan](Done/Phase4-FineGrainedControl.md)
and its log, "P5" the
[phase 5 plan](Done/Phase5-WavetableInstrumentAndEnvironments.md) and its log,
"P6" the [phase 6 plan](Done/Phase6-PerNoteShapeAndDirectControl.md) and its log,
"P7" the [phase 7 plan](Done/Phase7-Consolidation.md) and its log,
"P8" the [phase 8 plan](Done/Phase8-ModulesEffectsAndSemiModular.md) and its log,
"Design" the [Design](Design.md).

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to take](#2-decisions-to-take)
3. [P1: in progress and next](#3-p1-in-progress-and-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [Small fixes](#7-small-fixes)

## 1. Checks only the owner can make

| Check | From |
| --- | --- |
| Play `Drift`, `Orbits` and `Storm` (`Unity/Assets/Scenes/Sound/Phase5`): do their sources now share one space, and is the change slight enough? Then judge phase 8. Recordings from before and after are in `Unity/Builds/Audition/Environments`, `P8M0` and `P8M17` (not in git) | P8, M19 |
| Read what phase 7 accepted ([Design §11](Design.md#11-known-limitations), the last entry): is there one you do not accept | P7, M9 |

The listening and feel checks of phases 1 to 5 were closed on 2026-12-24,
when the owner said that the synth is tested, on a phone and with a MIDI
keyboard too, and that its results are satisfying
([Design](Design.md#1311-taken-by-the-owner-on-2026-12-24-for-phase-7)).
Three things were never checked and are recorded in Design §11 as not
verified: a change of the audio device while notes are held, the total
latency to the ear, and the pressure of a pen or a screen.

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| The defaults of phase 8, D2 to D14 but D8 and D10 | [Phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md) §2.2, taken as written. The owner confirmed D1 (the order) and D8 (samples and grains) and decided D10 (the environments) on 2026-12-25. Of the rest, D9 (the shared reverb) changes the most work | Planner, 2026-12-25 |
| The defaults of phase 9, D1 to D11 | [Phase 9](Phase9-ModularGraphInstrument.md) §2.2. Its M0 corrects the plan first, from the hand-over note of [phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md) (§10.16) | Planner, 2026-12-25 |
| The licence of every package (a question for all sections) | The three sound packages ship `LICENSE.md` and say MIT in `package.json`; no other `com.sonosthesia.*` package names a licence, nor does the repository's root. One choice for all | [Code health](../General/CodeHealth.md) X9, 2026-12-23 |

## 3. P1: in progress and next

No phase is in progress. The next is planned and waits for the owner's word:

| Order | Plan | What it takes from this page |
| --- | --- | --- |
| 1 | [Phase 9: a modular graph instrument](Phase9-ModularGraphInstrument.md) | The graph-defined instrument, on the modules of phase 8 |

What waits for the owner is in [§1](#1-checks-only-the-owner-can-make) and
[§2](#2-decisions-to-take).

Phase 8 (modules, effects, a shared reverb, a semi-modular instrument) was
finished on 2026-12-25; its plan and log are in
[Done](Done/Phase8-ModulesEffectsAndSemiModular.md). What it left out is in
[§5](#what-phases-8-and-9-leave-out) and [§7](#7-small-fixes).

Phase 7, a consolidation, was finished on 2026-12-25; its plan and log are
in [Done](Done/Phase7-Consolidation.md). What it accepted is in
[Design §11](Design.md#11-known-limitations). An accepted limitation
comes back here only when a patch needs it, it is heard, or the platform
changes.

## 4. P2: soon

Nothing is in this band. Phases 3 to 8 built or settled what was here;
their plans and logs are in [Done](Done/).

## 5. P3: later

Proof of concept 5 of the original research, the graph-defined instrument,
is now the plan of [phase 9](Phase9-ModularGraphInstrument.md).
Proof of concept 3, "Fine-grained control" (per-voice parameters and streams, an instrument with no note model,
the synth's state published to the scene), moved into
[phase 4](Done/Phase4-FineGrainedControl.md) on 2026-12-15 and was built
there on 2026-12-16. The owner did
not choose an XR hand as a source for it: that stays under "XR
interaction with a headset" in [§6](#6-p4-ideas).

"A wavetable instrument", proof of concept 4, moved into
[phase 5](Done/Phase5-WavetableInstrumentAndEnvironments.md) on 2026-12-17
and was built there on 2026-12-18; its three criteria are that plan's
**Done when** 1, 3 and 4: sweeps free of aliasing and stepping by
machine, a cost per voice (its budgets corrected in phase 7) and 32 patches
over eight categories.

### What phases 8 and 9 leave out

- **The wavetable comb's damping is fixed** (P5, M6). The voice's comb
  filter is damped at 12 kHz whatever the patch. A parameter for it would be
  appended; wait for a patch that needs a darker comb. The comb of the
  semi-modular instrument has one by plan.
- **The listener's volume on a bus's tail** (P3, phase 8 M6). It scales what
  sources send, not what already rings (Design §4.9, §11). A bus could follow
  it, dividing what is sent by the volume and multiplying what comes out; the
  two reach the audio thread at different moments, so a volume that jumps up
  must not make a burst. Wait for a scene that fades the listener.
- **A phone layout for the semi-modular instrument's panel** (P4, phase 8
  M14). It is laid out for 1920 x 1080 only. The wavetable instrument's
  compact layout is the model; the diagram would need a page of its own.
- **All eight envelopes in a voice's published state** (P4, phase 8 M10).
  `VoiceState` has room for four, so a panel cannot show where a note is in
  envelopes 5 to 8.
- **Voices rendered on several cores**, through a root output. The heaviest
  factory patch takes a thirteenth of a core, so nothing needs it yet.
- **Mono and legato modes, and breakpoint envelopes, for the subtractive
  synth.** The wavetable instrument has them.
- More filters, noise colours and interpolators from the catalogue
  (Design §8), when a patch wants one.
- **Drawing a wave or its spectrum** in the Editor, as a recipe of a
  wavetable. ABSYNTH's wave page is the model.
- **Live audio as a source** (a microphone or an interface), and
  multichannel output.
- **C# generated from a finished sound graph**, if interpreting one proves
  too slow ([phase 9](Phase9-ModularGraphInstrument.md), D5).

### Control beyond phase 4

What phase 4's summary asks a later phase to reconsider (source: P4,
M17). Each is a question before it is a task.
- **More per-voice destinations.** Answered for the wavetable
  instrument: since phase 5 (M8) its offsets reach every one of its 38
  destinations (Design §2.14). Per-voice envelope times, for both note
  instruments, and absolute per-voice values were built in
  [phase 6](Done/Phase6-PerNoteShapeAndDirectControl.md) (Design
  §2.17). What is still open, for the subtractive synth: its
  offsets reach the ten modulation destinations, and unison spread or
  effect sends would need more.
- **Streams without their interval of delay.** Built in
  [phase 6](Done/Phase6-PerNoteShapeAndDirectControl.md) as a
  predicted stream mode (Design §2.17, measured in §10.25: no delay,
  an overshoot on a sudden change); the ramp stays the default.
- **Morphing between two drawn envelopes** (owner's answers of
  2026-12-19, for [Virtual Instrument](../VirtualInstrument/Overview.md)).
  A patch holds two versions of each envelope, say soft and hard, and a
  note carries a morph position between them. Offered as the model of
  per-note envelopes and not taken: the owner chose stage factors
  (Phase 6). The patch format and the envelope editor would both grow.
- **Friction feedback on the modal bank.** The exciter is noise shaped
  by speed and pressure; the body does not act back on it. Stick and
  slip would make a slow, pressed contact sing rather than hiss. A
  nonlinear loop on the audio thread: it needs its own bound (phase 4's
  rule 8) and the papers of §7.
- **The hand in XR** as a source: per-finger contacts on the resonator
  and per-finger voices on the synth, through the same API. Under "XR
  interaction with a headset" in §6.

### The Control Signals bridge

Deferred by the owner. The design is in Design §9.3: a slot target that
sets parameters and fires timed events, and a source that publishes the
synth's state. Since 2026-12-15 both sections are in one Unity project,
so the bridge needs no sharing between projects; since phase 4 the
synth's state has one component to read (`NoteSynthState`) and the engine
takes per-voice streams, which are what such a bridge would carry.

## 6. P4: ideas

### Instruments modelled on known synthesizers

"Modelled" means reproducing an architecture and its sonic range with
original code, original wavetables and original presets. Product names
stay out of shipped code, assets and interfaces. The summaries are from
memory of the products' manuals and are to be checked against them when
a study is planned.

**MASSIVE (Native Instruments, 2007)**. Built as the wavetable
instrument in [phase 5](Done/Phase5-WavetableInstrumentAndEnvironments.md)
(finished 2026-12-18; [Design](Design.md) §2.14): three wavetable
oscillators with five warps (`Bend`, `Sync`, `Mirror`, `Squeeze`, which
acts as a formant shift, and `Spectrum`), a modulation oscillator (ring,
phase and position modulation, filter FM), noise and feedback, two
filters with a serial-to-parallel blend (low-pass 12 and 24 dB,
band-pass, high-pass, notch, comb and drive types), two inserts with a choice of place, the effects and
an EQ, four looping breakpoint envelopes, four modulators (LFO or
steps), eight macros, and sixteen routes each scaled by a second
source. What is left of the table:

| Block | What the engine needs |
| --- | --- |
| Drag-and-drop routing (a source dragged onto a knob) | A gesture in the generated panel that adds a route; today routes are set in the Routes page |
| Two master effects chosen from many (the original has dozens) | [Phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md) puts a chain of effects after any instrument. Inside the wavetable instrument's own patch there would still be a chorus, a delay, a reverb and a three-band EQ |
| Envelope loops and delays synced to tempo | A tempo source for envelopes and the delay (the step modulators already follow `Tempo`) |

**ABSYNTH (Native Instruments, from 2000)** is the model of the
semi-modular instrument of [phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md),
whose §4.3 lists its blocks, checked against the public user guide, and what
is left out.

### Other directions

- The unusual processors of Design §8.7 that phase 8 does not plan:
  spectral processing, a vocoder, further physical models. Each needs a
  design note first. (Phase 8 plans a granular delay, comb and mode
  banks and a waveguide; phase 9 plans feedback networks.)
- Scriptable Audio Mixer effects, when Unity ships them.
- Timeline clips that carry events and parameter curves, with
  deterministic scrubbing.
- An offline bounce of a performance to a file.
- Physical models driven by Reactive Geometry's simulation state;
  scanned and wave-terrain synthesis driven by its geometry.
- XR interaction with a headset: the world-space panel exists, the
  input does not.
- MPE and MIDI 2.0 per-note controllers mapped onto per-voice
  parameters.
- A GPL extension package (`com.sonosthesia.sound.gpl`), created when
  the first port of GPL code is wanted.

## 7. Small fixes

Found by the tutorial
[An effect on a sound, and one reverb for several](Tutorials/EffectsAndSharedReverb.md)
(phase 8, M18). Phase 7 fixed, accepted or found gone every one that was here
before.

- **Load and save an effect patch in the Inspector** of *Sound Effects* and
  *Sound Bus*, in Play Mode too. The twelve factory patches are reached by code
  or through a panel only, and what is found while playing is lost when it
  stops: a patch saved then would keep it.
- **Names for cells in code.** `SetCell(0, 0, 3f)` is the decay of a plate, and
  only the Inspector's order says so. `ModuleInfo` has the names, so
  `SetCell(0, "Decay", 3f)`, looked up once, would do.
- **What a send copies, shown in its Inspector**: the effects above it on the
  object, which are in the copy, and those below, which are not.
