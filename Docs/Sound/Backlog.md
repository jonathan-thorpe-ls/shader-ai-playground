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
| The licence of every package (a question for all sections) | The three sound packages ship `LICENSE.md` and say MIT in `package.json`; no other `com.sonosthesia.*` package names a licence, nor does the repository's root. One choice for all | [Code health](../General/CodeHealth.md) X9, 2026-12-23 |

## 3. P1: in progress and next

No phase is in progress. What comes next is item 33, a semi-modular
instrument, which has no plan yet.

Phase 7, a consolidation, was built and finished on 2026-12-24; its plan
and log are in [Done](Done/Phase7-Consolidation.md). It settled every
known issue of this page: items 18 to 37 but 33, and the small fixes of
§7. Its §11 says how each ended, its §11.9 is the hand-over note for item
33, and what was accepted is in
[Design §11](Design.md#11-known-limitations). An accepted limitation
comes back here only when a patch needs it, it is heard, or the platform
changes.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 33 | **A semi-modular instrument**, in the manner of ABSYNTH (owner, 2026-12-17: the phase after phase 5; Phase 6 came before it, by its plan's default D1, confirmed on 2026-12-19, and phase 7, a consolidation, by the owner's request of 2026-12-24, which names modular instruments, graphs and an ABSYNTH-like synth as what follows). No plan yet. **Start from the [hand-over note](Done/Phase7-Consolidation.md) of phase 7 (§11.9)** and the cost card ([Design §10.27](Design.md#1027-what-each-block-costs-phase-7-m8)) | Its blocks are in [§6](#6-p4-ideas). What phase 5's summary asks its plan to reconsider: what it can take from the wavetable instrument as it is (the breakpoint envelopes, step modulators, combs, shapers, drive filters, inserts, routes with a scaling source and per-voice offsets, the generated panel, the descriptors and the bounce); whether its semi-modular patch needs a DSP graph (the graph-defined instrument of §5) or fixed slots with selectable modules; a reverb shared by an environment's emitters (each emitter has its own effects today; a root output host or an effect bus, §5); the bridges to Control Channels and Control Signals, left out of phase 5 by the owner (§2) | Owner, 2026-12-17; P5, M21 |

## 4. P2: soon

Nothing is in this band. Phases 3 to 7 built or settled what was here;
their plans and logs are in [Done](Done/).

## 5. P3: later

Each is a phase of its own. The graph-defined instrument was proof of
concept 5 in the original research. Proof of concept 3, "Fine-grained control"
(per-voice parameters and streams, an instrument with no note model,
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

### A graph-defined instrument

Can instruments be described as data without losing the speed of
hand-written ones? A compiled DSP graph format (an operation list over
block buffers, in the manner of the Control Signals executor), a small
operation set drawn from the primitives, and Graph Toolkit authoring.

Done when: a graph-defined copy of the subtractive synth costs within a
factor of 1.5 of the hand-written one and renders the same offline
within tolerance.

### The rest of the effects and hosts

- From the original second proof of concept, left out of phase 2: a
  compressor, a plate reverb beside the FDN. (The shaper with
  anti-aliasing was built in phase 5, M5.)
- **The wavetable comb's damping is fixed** (P5, M6). The voice's comb
  filter is damped at 12 kHz whatever the patch: the filter has only a
  cutoff (the comb's pitch), a resonance (its feedback) and a key
  tracking. A parameter for it would be appended; wait for a patch that
  needs a darker comb.
- An effect host: any effect primitive as an `IAudioEffect` component
  beside an `AudioSource` (possible since Unity 6.7).
- A root output host, for a global effect bus and for rendering voices
  on several cores. Since phase 5 (P5, M21) it is also how an
  environment's emitters could share one reverb: each emitter now runs
  its own effects, so a scene of ten emitters runs up to ten reverbs,
  and their tails do not meet in one space.
- More filters, noise colours and interpolators from the catalogue
  (Design §8), beyond the comb, the drive filter and the noise tilt
  that phase 5 built; mono and legato modes, and breakpoint envelopes,
  for the subtractive synth (phase 5 built them for the wavetable
  instrument only).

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
| Two master effects chosen from many (the original has dozens) | More effect primitives: the compressor and plate reverb of §5, a phaser, a flanger; the wavetable instrument has a chorus, a delay, a reverb and a three-band EQ |
| Envelope loops and delays synced to tempo | A tempo source for envelopes and the delay (the step modulators already follow `Tempo`) |

**ABSYNTH (Native Instruments, from 2000)**, the phase after phase 5
(owner, 2026-12-17). It was placed after the graph-defined instrument;
whether its semi-modular patch needs a DSP graph or fixed slots with
selectable modules is a question for that phase's plan. It is to reuse
the breakpoint envelopes, combs, shapers and generated panel of
phase 5:

| Block | What the engine needs |
| --- | --- |
| A semi-modular patch: three channels, each an oscillator followed by two module slots, then a master channel with three slots | A graph-defined instrument |
| Oscillator modes: single, double, FM, ring modulation, fractalize, sync granular, sample, granular, audio input | Several generator primitives behind one slot |
| Slot modules: filters, modulators (ring modulation, frequency shift), waveshapers | Primitives as graph operations |
| Drawable waves and spectra, wave morphing | Wavetable tooling |
| Envelopes with up to 68 breakpoints, looping, tempo sync and modulation per breakpoint | The breakpoint envelope, fully featured |
| Effects: Pipe, Multicomb, Multitap, Echoes, Resonators, Aetherizer | Waveguide, comb-bank, resonator and granular processors |
| Microtuning; surround output | Tuning tables; multichannel generators |

### Other directions

- The unusual processors of Design §8.7: spectral processing, granular
  clouds, resonator banks, waveguide effects, a vocoder, physical
  models, feedback networks. Each needs a design note first.
- Scriptable Audio Mixer effects, when Unity ships them.
- Timeline clips that carry events and parameter curves, with
  deterministic scrubbing.
- A patch editor beyond the panel.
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

None. Phase 7 fixed, accepted or found gone every one that was here (its
§11).
