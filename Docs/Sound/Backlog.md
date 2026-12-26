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
"P9" the [phase 9 plan](Done/Phase9-ModularGraphInstrument.md) and its log,
"Design" the [Design](Design.md),
"NI" the survey of Native Instruments' synthesizers of 2026-12-25 ([§4](#4-p2-soon)).

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to take](#2-decisions-to-take)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [Small fixes](#7-small-fixes)

## 1. Checks only the owner can make

| Check | From |
| --- | --- |
| Play `Drift`, `Orbits` and `Storm` (`Unity/Assets/Scenes/Sound/Phase5`): do their sources now share one space, and is the change slight enough? Then judge phase 8. Recordings from before and after are in `Unity/Builds/Audition/Environments`, `P8M0` and `P8M17` (not in git) | P8, M19 |
| Follow the [tutorial on graphs](Tutorials/ASoundGraphFromScratch.md) with the mouse. An agent added nodes and wires by script, so the *Add Node* list and dragging wires were never tried by the one who wrote it | P9, M14 |
| Which of the twelve graphs would you use in a scene? (`Unity/Assets/Scenes/Sound/Phase9/GraphPlay.unity`.) You listened to them on 2026-12-25; the answer would say which to make more of, and which to drop | P9, M14 |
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
| **Is a graph now the way to make new instruments**, with hand-written ones for speed only? | The answer sets the direction of the section, and how the candidates of [§4](#4-p2-soon) are built. For: a graph costs 1.01 to 1.36 times the code, needs no compile, is heard while it is drawn, and its panel comes with it. Against: the subtractive synth is 44 nodes, eight notes are the most, and no loop shorter than 34 samples | P9, M15 |
| The defaults of phase 9, D2 to D11 | [Phase 9](Done/Phase9-ModularGraphInstrument.md) §2.2, taken as written. D1 (a package of its own) is confirmed. D6 (loops) and D8 (edits restart held notes) shape the most | Planner, 2026-12-25 |
| The licence of every package (a question for all sections) | The three sound packages ship `LICENSE.md` and say MIT in `package.json`; no other `com.sonosthesia.*` package names a licence, nor does the repository's root. One choice for all | [Code health](../General/CodeHealth.md) X9, 2026-12-23 |

## 3. P1: next

[Virtual Instrument Phase 4](../VirtualInstrument/Done/Phase4-SoundAsChannels.md),
finished on 2026-12-26, changed this section's hosts, macros and factory patches
(its stages B and C, [Design §2.22](Design.md#222-rest-contributions-and-words-virtual-instrument-phase-4)):
a rest value under every shared parameter, signed macros, macros per voice, and seven
common words, which the owner passed at its Checkpoint 4a. What it found
missing here is in [§7](#7-small-fixes).

No phase of Sound itself is in progress, and the next is not decided. It depends on
whether new instruments are drawn as graphs ([§2](#2-decisions-to-take)).

What waits for the owner is in [§1](#1-checks-only-the-owner-can-make) and
[§2](#2-decisions-to-take).

Phase 9 (instruments, drones and effects drawn as graphs) was finished on 2026-12-26;
its plan and log are in [Done](Done/Phase9-ModularGraphInstrument.md). What it left out is
in [§5](#what-phases-8-and-9-leave-out) and [§7](#7-small-fixes).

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

Phases 3 to 9 built or settled what was here before; their plans and logs
are in [Done](Done/). What follows is new.

### Candidates from Native Instruments' synthesizers

A survey of 2026-12-25, asked for by the owner: what these products do that
our instruments do not, for **leads, pads, percussion and anything a hand or
an object can play continuously**. The order is the planner's and is not
confirmed. C1 to C6 are for soon; C7 to C10 are in [§5](#c7-to-c10-later-candidates).

| # | Candidate | Modelled on | For | New code | Size |
| --- | --- | --- | --- | --- | --- |
| C1 | [Struck and sounded bodies](#c1-struck-and-sounded-bodies) | Prism | Percussion, plucks, pads | One module, two engine changes | M |
| C2 | [Drum voices](#c2-drum-voices) | Maschine's Drum Synths, the kick of TRK-01 | Percussion | None at first, then two modules and a choke | S, then M |
| C3 | [Morphing between four states](#c3-morphing-between-four-states) | Massive X and XL, FM8, Super\*Saw | All, pads most | A component; no DSP | S, then S |
| C4 | [A swarm of saws](#c4-a-swarm-of-saws) | Super\*Saw | Leads, pads | One module | S to M |
| C5 | [A voice with a loop in it](#c5-a-voice-with-a-loop-in-it) | Kontour | Expressive leads, bowed and blown tones | One module | M |
| C6 | [Mono leads](#c6-mono-leads) | Monark | Leads | None: patches | S |
| C7 | [A moving place in a sample](#c7-a-moving-place-in-a-sample) | FORM, Skanner XT | Pads, effects | Little | S to M |
| C8a | [Additive voice: the cost test](#c8a-the-cost-test) | Razor | Decides C8, and the later steps of C10 | A bank of sines, not an instrument | S |
| C8 | [Additive voice](#c8-additive-voice) | Razor | Pads, leads | A new kind of source, after C8a | L |
| C9 | [FM with more operators](#c9-fm-with-more-operators) | FM8 | Plucks, bells, keys | None for a first trial, as a graph | M or L |
| C10 | [A voice with a mouth](#c10-a-voice-with-a-mouth) | FM8's *Talk Wah*, Massive X and XL, Razor, FORM | Sung pads and leads, later a face | None at first, then one module | S, then S to M |

**Sizes** are of an agent's elapsed time, tests and patches included, the
owner's listening not. They are guesses, scaled from this repository's
commits: phase 6 took 1 h 20 min from its plan to its close, phase 8 (some
thirty modules, two hosts, an instrument, 32 patches) 11 h 20 min with two
listening stops.

| Size | Means |
| --- | --- |
| S | Up to about 2 hours. Smaller than phase 6, or like it |
| M | About 3 to 6 hours |
| L | A phase of its own, like phase 8 |

**If they become phases**: C1 and C2 make one of percussion (M to L); C3, C4
and C6 one of leads and pads (M). C5 can join either. The cheapest things to
hear first are C6, the first step of C2 and C3, which need no new DSP. C8a can be
done at any time, as nothing else waits for it but C8 and the `Vowel` insert of C10.

**What we start from.** Of the 64 patches of the wavetable and semi-modular
instruments, eight are leads, eight pads, eight percussion and eight plucks.
The resonator has nine more bodies. Voices take offsets, absolute
values and streams, and every envelope can be shaped per note.

**What holds for all of them:**

- *A module is also a node.* One added to the catalogue passes the common tests and
  becomes a node of the [graphs](Design.md#221-sound-graphs-phase-9) with no code of its own, once *Write Node
  Classes* is run. An idea can be tried as a graph before a module is written.
- *New modules go in the semi-modular instrument.* Of a module's eight cells
  a route or a hand can move four in a source and three in an insert, so the
  expressive ones come first. More movable cells would be costly: 60 of the
  64 destinations a note can have are taken, and patches store them by number.
- *A gesture reaches every instrument* since Virtual Instrument's Phase 4: a sound
  mapping names a common field, or a destination of any instrument, the
  semi-modular one's cells among them ([Design](../VirtualInstrument/Design.md)
  §15). C1, C2, C4 or C5 can be played from a contact with no code there.
- *The synth control rules hold for each of them*
  ([Unity/AGENTS.md](../../Unity/AGENTS.md#synth-control-rules), [Design §13.13](Design.md#1313-taken-by-the-owner-on-2026-12-25-for-every-synth-control-by-channels)):
  a voice channel and a shared one, signed macros named with the seven common words wherever one
  fits, rest values that are the patch's. A candidate that adds an instrument or patches is
  not finished until they are met. C3's morph moves the rest values, and contributions ride on them.
- *Patches are ours.* They aim at a family of sounds, made by ear and checked
  by descriptors as the factory sets are ([Design §10.23](Design.md#1023-the-factory-sets-phase-5-m14)).
  No preset, table or sample is copied, and no product is named in code,
  patches or scenes.

#### C1: Struck and sounded bodies

**The model.** Prism's exciter mixes impulses and noise, filters them and
feeds a bank of up to 100 partials (200 at most). Controls bend the partials'
ratios and damp the high ones faster. The sound can return to the exciter
through a delay.

**Why.** It is the closest match to touch: how hard, how sharp, where, and for
how long all have a physical meaning. One voice goes from a mallet to a bowed
pad by holding the exciter. It would also give the *Pitched Layouts* of Virtual
Instrument real bars, bells and bowls.

**Today.** `ModalBank` does the hard part: 32 modes, measured in tune, inputs
whose place can move. But it serves the scraped resonator, which has one body
and no notes, and the `Bodies` effect, which does not follow a note.

**Work (M).**
- An insert, `Modes`, on `ModalBank`. Movable: strike place, stretch of the
  ratios, damping. Fixed: shape, number of modes, decay, brightness, key follow.
- It belongs in a **note slot**, after the channels' envelopes, so the three
  channels become exciters: a click, a noise burst, a held breath or bow. In a
  channel it would come before the envelope, which would cut its ring.
- A note's tail lasts at most 4 seconds (`TailSeconds`); a bell needs a limit
  that the module sets.
- A second strike on a sounding note should add to its ring and not take
  another of the eight voices. This is the riskiest part, as every note
  instrument shares the allocator.
- The return to the exciter can wait. `Comb` in the other note slot gives part of it.
- **Cost**: 32 modes with four scraping contacts take 0.52 % of a block
  ([Design §10.12](Design.md#1012-the-resonators-primitives-phase-4-m11)). A note slot
  runs twice, for left and right, so eight notes come to 8 % at the very most.

**Patches (about 12).** Marimba, glass bowl, steel tongue, tubular bell, log
drum, gong, plucked wire; bowed plate, breathed glass, humming bowl as pads.
Energy drives level, hardness the click, position the strike place, pressure
the bow, damping the damping.

#### C2: Drum voices

**The model.** Maschine's Drum Synths have some thirty engines for kick,
snare, hi-hat, tom and percussion. Most have few controls: tune, decay, bend, impact,
and one or two of their own. Its manual says that the acoustic ones let
velocity change many things and the electronic ones mostly the level. TRK-01
builds a kick from two layers, each with a drive and a filter.

**Why.** Percussion is what collisions make most of, and electronic drums are
missing: there is no kick, snare, clap or hi-hat patch. Few controls with a
large effect suit a hand better than a full panel.

**Today.** Most of it can be a patch of the semi-modular instrument. Three
channels are three layers, envelopes have up to 64 points (enough for a clap's
bursts), `Fm` and `Drive` exist. One route bends pitch by 24 semitones, so a deep
kick needs two.

**Work, first step (S): patches only.** Two kicks, FM tom, snare, clap,
shaker, timpani, zap. This shows what is really missing.

**Work, second step (M).**
- A source, `MetalBank`: several square waves at fixed inharmonic ratios, for
  hi-hats and cymbals.
- A source, `CrossedTones`: three oscillators that modulate one another in
  frequency and level, as in the product's *Fractal* engine, from pure tone to
  bell to noise. The most playable of the set: its movable cells are the two
  amounts and two ratios.
- A cell in `Shaper` for bias (an asymmetric curve), for a warmer kick.
- A choke: one sound cuts another, as a closed hi-hat does an open one. Across
  generators this is a small component.
- **A kit is one generator per drum**, each placed where the drum is. 24
  subtractive synths took 15 % of a block; semi-modular ones are to be measured.

**Patches (about 16)** in two sets, one electronic and one organic, and a kit
scene of Sound's own. Virtual Instrument has a `drum-kit` layout; a kit on it
would be that section's scene.

#### C3: Morphing between four states

**The model.** Four corners hold four states and a point moves between them.
Massive X keeps four snapshots of its eight macros. Massive XL can also hold
the point where it was when a note began, so each note differs. FM8 blends
frequencies, matrix amounts and filter settings of four sounds, and leaves
envelopes and modulation alone. Super\*Saw has the same square.

**Why.** The best return for the work. A hand in a volume, or an object's
place in a room, becomes one control over the whole sound, on every patch that
has macros. At least four of the products surveyed have it.

**Today.** Nothing morphs, but both large instruments have eight smoothed
macros that can be streamed every frame.

**Work, first step (S).** A component beside a generator with four snapshots of
the macros (eight for a cube, which suits a hand in space better than a square),
a point, and a choice of the macros that follow. Snapshots are saved with the
patch. A page in the panel with the existing `TouchPad`. No engine change.

**Work, second step (S).** A morph per note: the component works out what the
macros' routes would add and sends it as that note's offsets. Exact for plain
routes; a route scaled by a second source follows it only roughly, and what the
notes share (the effects) cannot differ per note.

**Not proposed**: blending two whole patches. Modules, tables and envelopes are
choices and do not blend.

**Patches.** Four corners for about twelve existing pads, leads and drones.

#### C4: A swarm of saws

**The model.** Super\*Saw (July 2026): two banks of detuned saws (up to 16 each
in the press; the maker's own article says 8), with width, retrigger, movement of
the detune, a glide and an offset for each saw, chords and scales.

**Why.** The wide lead and pad that we lack: unison stops at four. Saws that
glide apart and gather again are a clear effect to give to two hands or to a
flock of objects.

**Today.** `PolyBlepOscillator4` runs four clean saws at once. `TableVoices`
gives four copies of a table.

**Work (S to M).**
- A source, `Swarm`, of 4 to 16 saws in lanes. Movable: detune, scatter (how far each
  is from its place), gather time (each saw's own glide), drift. Fixed: number,
  chord, retrigger. It has its own count, so `MaxUnison` stays at 4.
- Sources are mono. Stereo comes from two channels with different seeds, panned
  apart, which is also the two banks of the model. A stereo source would change
  the contract of every slot and is not proposed.
- **Measure first**: eight notes of two banks of 16 are 256 oscillators. Stop
  rule: 4 times real time. The fallback is 8 a bank.
- Chords as intervals in the patch. Scales stay with Virtual Instrument.

**Patches (about 8).** Wide lead, soft wall, gathering chord, slow choir,
falling swarm, thin glass lead.

#### C5: A voice with a loop in it

**The model.** Kontour: two sine oscillators that modulate their own and each
other's phase, a shaper each, a comb filter tuned as a resonator, a state variable
filter, and a feedback mixer back to the start. Its author wanted an instrument
that answers to playing dynamics, and says it can drift into chaos.

**Why.** Small movements change the tone a lot, which is what a streamed hand
needs and a filter sweep does not give. It makes reeds, bowed strings and
growling leads from a few numbers.

**Today.** The wavetable instrument comes near: phase modulation, a tuned comb
and a feedback one sample long. It has no oscillator that modulates itself, and its
comb's damping is fixed ([§5](#what-phases-8-and-9-leave-out)). In the
semi-modular instrument channels modulate one way only. A graph's feedback waits
32 frames, too slow for this.

**Work (M).**
- First, three patches on the wavetable instrument, to learn what is missing.
- A source, `Loop`, that holds the two oscillators, the shaper and a tuned comb
  in one loop of a sample. Movable: phase modulation, feedback, comb feedback,
  damping. Fixed: ratio, shaper drive, comb tuning, sign of the feedback.
- The comb needs memory per voice, as `CycleGrains` and `Grains` have.
- **Risks**: pitch that drifts as feedback grows, aliasing, and a loop that must stay
  bounded at every setting. Reserve half the time for these.

**Patches (about 10).** Reed, bowed wire, overblown pipe, growl, singing
feedback, soft mallet, breath pad.

#### C6: Mono leads

**The model.** Monark: three oscillators, a ladder filter with a choice of
slopes, a drive into the filter (*Load*) and feedback from the output to the mixer.

**Why.** A solid bass or lead to play with one hand, and nearly free.

**Today.** The wavetable instrument has all the blocks: three oscillators, the
24 dB ladder, drive inserts, feedback, mono and legato, glide.

**Work (S): patches only**, about 8 (round, hollow, biting, whistling, driven,
slow glide, sub, unstable), each with bend, glide and cutoff open to a hand. The
ladder gets quieter as resonance rises ([Design §11](Design.md#11-known-limitations));
these patches will show whether it needs correcting. A closer filter model is
not proposed until it is missed.

#### Looked at and not proposed

| Product | Why |
| --- | --- |
| MASSIVE, ABSYNTH | Built, in phases 5 and 8 ([§6](#instruments-modelled-on-known-synthesizers)) |
| Massive X and XL, beyond their morph | Much of the gain is more table modes and routing, which graphs cover (phase 9). The mode *Gorilla* and one-shot noise transients could be small additions to `Wave` and `Sample`. Making a patch from a recording is a research subject |
| Reaktor Blocks | Phase 9's graphs are our answer |
| Rounds, Super 8, the sequencer of TRK-01 | Their point is sequencing sounds. In a scene, objects do that |
| Flesh, Polyplex, Kontakt libraries | They need recordings to start from, and large sample libraries are out of scope |

#### What the survey read

On 2026-12-25. No product was played or heard, so what they sound like is from
their makers and reviewers.

- Manuals: [Massive X](https://www.native-instruments.com/fileadmin/ni_media/downloads/manuals/massive_x/Massive_X_manual-en.pdf),
  [Massive XL](https://docs.native-instruments.com/pdf-guides/Massive_XL_user_guide_English.pdf),
  [Maschine](https://www.native-instruments.com/fileadmin/ni_media/downloads/manuals/maschine/Maschine_Software_Manual_English_06_12_23.pdf),
  [FM8](https://www.deepsonic.ch/deep/docs_manuals/native_instruments_fm8_v.1.0_manual.pdf) (version 1.0),
  [Prism](https://www.manualslib.com/manual/540820/Native-Instruments-Reaktor-Prism.html?page=35) (four pages only).
- Product pages: [Razor](https://www.native-instruments.com/en/products/komplete/synths/razor/),
  [Kontour](https://www.native-instruments.com/en/products/komplete/synths/kontour/),
  [FORM](https://www.native-instruments.com/en/products/komplete/synths/form/)
  (and its [manual](https://www.native-instruments.com/fileadmin/ni_media/downloads/manuals/FORM_Manual_English.pdf)),
  [Skanner XT](https://www.native-instruments.com/en/products/komplete/synths/skanner-xt/),
  [Rounds](https://www.native-instruments.com/en/products/komplete/synths/rounds/),
  [TRK-01](https://www.native-instruments.com/en/products/komplete/synths/trk-01/),
  [Super\*Saw](https://www.native-instruments.com/blogs/blog/super-star-saw).
- Reviews: [Kontour](https://ra.co/reviews/16907),
  [Monark](https://www.soundonsound.com/reviews/native-instruments-monark),
  [FORM](https://www.musicradar.com/reviews/tech/native-instruments-form-644224),
  Super\*Saw ([1](https://www.synthtopia.com/content/2026/07/16/native-instruments-releases-supersaw-software-synth/),
  [2](https://synthanatomy.com/2026/07/native-instruments-superstarsaw-a-playground-for-supersaw-synth-sounds.html)).
- **To check when a plan is written**: the manuals of Kontour, Monark and Razor,
  which could not be read, and the rest of Prism's.

## 5. P3: later

Proof of concept 5 of the original research, the graph-defined instrument,
was built in [phase 9](Done/Phase9-ModularGraphInstrument.md), finished on 2026-12-26.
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

### The depth of a moving source on a knob

From the owner's request at Checkpoint 4a of Virtual Instrument phase 4,
2026-12-26: a knob shows where the macros take it
([Design §2.22](Design.md#222-rest-contributions-and-words-virtual-instrument-phase-4)),
except in 56 of the 480 macro routes of the factory patches, where the macro is
the *scale* of an envelope, an LFO or a source of the note (most of the `motion`
ones). Such a macro has no place to point at: it widens a movement.

- **To show**: a band around the knob's value, as wide as the movement is now
  (amount × the scale's value), in another colour than the ring. An LFO goes
  both ways, an envelope one way.
- **Better, and more work**: a dot that moves with the newest note. A voice
  reports the levels of its first four envelopes and its steps (`VoiceState`),
  not its LFOs or its sums: the engine would have to report those.
- **Not drawn either**: pitch and stage times, which have no knob, and points of
  an envelope that follow a macro (the editor could draw the moved shape faintly).
- **The subtractive panel** has none of this: its patches name no macro, its
  four knobs say *Macro 1* to *Macro 4*, and none is dimmed.

### C7 to C10: later candidates

From the same survey as [§4](#candidates-from-native-instruments-synthesizers),
where the sizes and what holds for all are explained.

#### C7: A moving place in a sample

**The model.** FORM draws the path that the playhead takes through a sample.
Skanner XT reads a sample back and forth with oscillators: a scratch when they
are slow, a tone when they are fast.

**Why.** A hand that moves through a recording is easy to understand, and
frozen moments make rich pads.

**Today.** Much of it works. `Grains` can stand still, and its place is a cell
that an envelope of 64 points, a route or a stream can move. One channel can
already shake the place read in another's `Sample`.

**Work (S to M).** About eight patches with the place under a hand (S). Then, if they show the
need, a source `Scan` that reads a stretch of a sample at a place with no playback
of its own, moved at audio rate (S to M). It comes later because the eight factory
samples are synthetic: it needs better recordings, whose rights are the owner's
decision. An additive engine ([C8](#c8-additive-voice)) is not needed for any of this.

#### C8: Additive voice

**The model.** Razor builds everything from up to 320 partials: filters,
panning of single partials, partials pulled out of tune or towards one
frequency, reverb and echoes that follow the pitch.

**Why.** Pads and leads that stay clear however far they are moved, with
controls no filter has: dissonance, ripples, a spectrum spread in space. Each
partial's level is known, so a scene could draw exactly what is heard.

**Today.** Nothing. *Additive* is in the catalogue ([Design §8.1](Design.md#81-generators))
and not built. The rotation in `ModalBank` is a good model for a bank of sines.

**Work (L).** A bank of sines with smooth levels, four to a lane; a spectrum
shaped at the control rate (tilt, comb, formants, ripple, stretch, gather); and a
stereo output, which sources do not have, so it is an instrument of its own
rather than a module. It starts only if the cost test says so.

**Who else would use it.** It is a prerequisite of no other candidate. The bodies
of C1 are resonators that something strikes, which `ModalBank` has. C7 would gain
a cleaner way to separate a recording's pitch, speed and formants, but the analysis
of the recording is the hard part and is not in C8. C10 could gain the most: with
sines a formant is a curve over their levels, so jaw and lips could move apart,
for each note.

##### C8a: The cost test

**Work (S).** A bare bank of sines in the engine's tests, with no instrument, module
or scene:
- eight notes of 64, 128 and 320 partials, their levels and pitches moving, measured
  as a share of a block beside `ModalBank`;
- one curve of formants over the levels, moved by two values (openness and spread),
  rendered to a file for the owner to hear.

**What we expect.** Going by the 32 modes of C1, 64 partials would cost eight notes
about 8 % of a core and 320 about 40 %, so 64 to 128 is realistic. This is a guess
from another kind of bank, which is why the test comes first.

**What it decides.** If it is cheap enough and the vowels sound good, C8 moves up,
and what follows the first step of C10 is built on it and not on the `Vowel` insert.
If not, C8 stays here and C10 goes on with the insert.

#### C9: FM with more operators

**The model.** FM8: six operators, one more for noise and saturation, one for
filters, any of them modulating any other or itself, each with its own envelope
and one of 32 waveforms.

**Why.** Bells, electric pianos, mallets and basses that change with the force of
a strike. Less urgent: `Fm`, three channels in a chain, and C1 cover part of it.

**Today.** `Fm` is two operators with tables. No operator modulates itself.

**Work.** Try a graph first: it can draw a network of operators, each with
its envelope, but not feedback within one. If that is enough, about ten patches
and one small operator with feedback (M). If not, a compact source of four
operators with a choice of eight layouts (M), or the whole matrix as an instrument
with its own panel (L).

#### C10: A voice with a mouth

Added when the owner asked which synthesizers have vocal controls that facial
expressions could drive later.

**The model.** A vowel is a buzz with a few loud bands, its formants, which stay in
place while the pitch moves. The lowest follows mostly the jaw, the second the
tongue and lips. Four of the products surveyed have controls for them:

- **FM8**: an effect, *Talk Wah*, on the finished sound. *Mouth* goes from "oooo"
  through "aah" to "eee", *Size* from a small mouth to a giant's, *Bright* adds
  treble. All notes share one mouth, so a chord sings one vowel. Its manual also sets the
  two filters of the filter operator to band-pass, a little apart, for two formants.
- **Massive X and XL**: the fullest set, inside each note.
  - *Formant* tables that imitate the voice, some made from recordings. The place in
    the table is the vowel.
  - A formant mode that keeps a table's formants still as the pitch moves, by one
    window a cycle, and a knob that shifts them.
  - Filters: one with a nasal mode (*Nosy*) and a vocal one (*Euer*), and a pair whose
    two peaks add formants and leave the rest of the sound.
- **Razor**: formants are louder groups among its 320 sines. *Formant* is a setting of
  the oscillators and of filter 1, with 32 shapes that slide across the spectrum. Its
  "pseudo pitchbend" leaves partials out, so that a melody is heard in a held note, as in
  overtone singing. It has a vocoder of 34 bands.
- **FORM**: analyses a sample and makes it again, with pitch and formants apart from
  the speed. *Formant* shifts them, *Formant Track* ties them to the note, *Flatten
  Pitch* holds a sung sample on the key. The vowels are those of the recording.

None clearly gives the jaw and the lips a control each, which is what a face or two
fingers would need.

**Why.** Everybody knows what a mouth does to a sound, so few controls say a lot.
It suits a hand now and a face later.

**Today.** The `Vowels` table moves through a, e, i, o and u on one line, so an
open mouth and wide lips cannot move apart. `CycleGrains` keeps one formant in
place while the pitch moves, and that formant is a cell a hand can move.

**Work.**
- First (S), two or three patches on **one `CycleGrains` that reads the `Vowels` table**,
  its formant at 110 Hz, the pitch that the table's vowels were made for, and not
  following the note. The vowels should then stay still across the keyboard, and the
  place in the table is the vowel, a cell that a hand can move for each note. This is
  close to Massive's formant mode. Not tried: below 110 Hz the table's own pitch may
  be heard. The owner listens before anything else is built.
- If one line of vowels is too little: a `CycleGrains` in each of the three channels,
  a formant each. Still no code.
- Then, before any module, the [cost test of C8](#c8a-the-cost-test) (S): it says whether
  the vowels are better made of sines.
- If they are not (S to M), an insert, `Vowel`: a few band-passes side by side. Movable:
  openness, spread (from "oo" to "ee"), size of the mouth. Fixed: voice type,
  sharpness of the peaks, how much passes unfiltered.
- A vocoder is a separate idea ([§6](#other-directions)). It needs speech to work from: a
  recording, as there is no microphone input.

**How near we can come.** The planner's judgement, not measured. "Near" is that it
answers in the same way and is good to play, not that it passes for the original.

| Capability | Confidence | Why |
| --- | --- | --- |
| FM8's mouth | About 90 % | A few moving band-passes, which we have |
| Massive's formant mode and vowels | About 80 % | `CycleGrains` does the main part. The vocal filters would be of our own design |
| Razor's vocoder | About 75 % | A standard design, but see above |
| Razor's formants | About 70 % | Simple in an additive engine ([C8](#c8-additive-voice)), less exact as a filter |
| FORM's shifts of a recording | About 55 % | The sample's pitch must be found and the grains locked to it. Steady singing is likely, speech is hard |

The risk is a sound that is clear and lifeless. Breath, small movements of the pitch,
a good buzz and natural glides between vowels matter as much as the formants. Expect a
synthesizer that sings, not a singer or words, and two or three rounds of listening.

**Patches (about 6).** Sung pad, choir that opens, talking lead, breath with vowels,
throat drone, robot voice.

**For a face**: jaw opening to openness, lips wide or round to spread. The source is
[Virtual Instrument's](../VirtualInstrument/Backlog.md), which lists facial expressions
with no design. A Quest 2 or 3 estimates the face from the microphone, and only a
Quest Pro from sensors ([Meta](https://developers.meta.com/horizon/documentation/unity/move-face-tracking/)),
so a silent face would probably need a camera. This is why C10 comes late; nothing in
the sound waits for it.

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
- **C# generated from a finished sound graph** (P9, D5). Interpreting one is fast
  enough today: 1.36 times the hand-written code at worst. Wait for a scene that needs
  more.
- **What graphs leave out** (P9, §1): editing one in a player or in XR, more than eight
  notes, a loop of a single sample between nodes, and a bridge to the graphs of Control
  Signals or Link. A loop of one sample stays inside a module, as in
  [C5](#c5-a-voice-with-a-loop-in-it).

### Graph instruments on the control channels

The owner left them out of [Virtual Instrument Phase 4](../VirtualInstrument/Done/Phase4-SoundAsChannels.md)
on 2026-12-26: a graph is a completely custom instrument, so no common table can
say what it offers. To be worked out before anything is built:

- **How a graph declares the fields of its channels.** A *Parameter* node has a name, a
  range and a *Per Note* switch already. Whether that is enough, or a field is
  declared apart from a knob; and whether a parameter named with a common word takes
  part by its name, as a macro does.
- **How the fields of one voice are told from those all voices share.** What stands
  before *Voice Mix* exists for each note and what stands after it does not, so the
  graph's shape could say it, or its author.
- **What rest and range mean there** (rules 5 to 8 of *Synth control rules* in
  [Unity/AGENTS.md](../../Unity/AGENTS.md#synth-control-rules)): a graph's knob is not
  signed around the patch.

The bridge asks a host what each field moves (`ISoundTarget`), so on its side it is one
more answer.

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
stay out of shipped code, assets and interfaces. The summary of MASSIVE is from
memory of its manual. The candidates that follow from other products are
C1 to C10, in [§4](#candidates-from-native-instruments-synthesizers) and
[§5](#c7-to-c10-later-candidates).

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
  banks and a waveguide; feedback networks can be drawn as graphs since phase 9.)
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

Found by Virtual Instrument's Phase 4 and its
[tutorial](../VirtualInstrument/Tutorials/PlayASynthFromAChannel.md) (2026-12-26):

- **A factory patch cannot be loaded in the Inspector** of a synthesizer, and a macro
  cannot be named there. A synth set up by hand stays on *Init*, whose macros have no
  name, so the seven common words move nothing on it. A list of the factory patches at
  the top of each Inspector would do. The same is asked for effects below.
- **`space` on a bus moves the reverb's mix.** The dry sound reaches the output beside
  the bus, so a mix below 1 doubles it. A send level that can be pulled would be the
  right thing for `space` to move there.
- **A semi-modular instrument with no tables or samples is silent and says nothing.** A
  patch that needs them should name what is missing.

Found by the twelve factory graphs (phase 9, M12;
[log](Done/Phase9-ModularGraphInstrument.md) §10.10):

- **A note whose rhythm never lets it end.** Envelopes that steps start again, on the
  level of a note, hold it for ever when they overlap. Either the envelope nearest the
  output should be enough to end a note, or the builder should warn.
- **A name on a node.** The window shows a node's type only, so a graph of fifty nodes
  has a dozen called *Multiply*. The names the code gives them are in an option that
  only the Inspector shows.
- **A question that nobody asked for.** With `FirstInstrument` open in a window, Graph
  Toolkit twice asked, in a run of `UI.Tests`, whether to save changes that were not
  there, and the Editor stood still. An edit that is undone leaves a window with unsaved
  changes (found in M14), which is likely the cause and not proved.
- **From the tutorial on graphs** (`Tutorials/ASoundGraphFromScratch.md` §10):
  - a patch saved in a panel gets into a project only by way of a folder in the system's library:
    a button that shows the folder, or saves into `Assets` from the Editor;
  - patches belong to a graph by its file's name, so a graph renamed loses them;
  - *Multiply* and *Multiply Audio* are `Times` and `Multiply` in code;
  - `SoundGraphNode.Set` takes any name, and choices as numbers: a check at once, and an overload
    for enums;
  - *Computer Keyboard Input*, *Sequence Synth Input* and *MIDI Synth Input* could take the
    synthesizer beside them when they are added.
- **The Android and Windows builds** may leave the two changes in the project that the
  Mac build of `GraphPlay` now puts back (preloaded XR assets, a flag of
  `PC_RPAsset`). Look after the next one (phase 9, M13).
- **The plucked string above C6** is about 12 cents sharp with some settings: few samples in a
  round, and a filter near the top of its range.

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
