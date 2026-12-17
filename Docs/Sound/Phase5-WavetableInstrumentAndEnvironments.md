# Sound - Phase 5: A Wavetable Instrument and Environments

Implementation plan for the fifth phase of the sound synthesis engine: a
third instrument, a wavetable synthesizer with the architecture of a
modern one (three wavetable oscillators, a modulation oscillator, two
filters, feedback, inserts, looping envelopes, step modulators, eight
macros); many more patches, checked by machine and bounced to files for
the owner to hear; and three environments, from soothing to
electrifying, in which physics plays the instruments from positioned
sources.

**Status: planned, not started** (written on 2026-12-17, after
[phase 4](Done/Phase4-FineGrainedControl.md) finished). M0 changes this
line to "in progress". The owner's decisions are in §2.1; the defaults
of §2.2 are not confirmed.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md): §1 (principles), §2.2 to §2.6 (the host, the
  path of an event, the render loop, voices), §2.9 to §2.11 (parameters,
  patches, effects, modulation), §2.13 (the resonator, as the model of a
  second instrument on the shared host), §7 (architecture), §8 (the
  catalogue), §11 (known limitations), §13.4 (choices already made).
- [Done/Phase4-FineGrainedControl.md](Done/Phase4-FineGrainedControl.md):
  §3 (rules), §5.1 (the zipper measure), §5.6 (how the resonator was
  added), §9 (its log: the summary, then M12, M13 and M15).
- [Done/Phase3-LatencyRobustnessAndPhoneLayout.md](Done/Phase3-LatencyRobustnessAndPhoneLayout.md):
  §3 (rules), §9 (M5: the phone layout; M13: the aliasing measure).
- [Done/Phase2-PlayableInterfaceAndModulation.md](Done/Phase2-PlayableInterfaceAndModulation.md):
  §3 (rules), §5 (UI Toolkit facts), §11 ("Driving the windowed Editor:
  commands that worked").
- [Demos.md](Demos.md) and [Backlog.md](Backlog.md).
- The repository's `AGENTS.md`, "Documentation structure", and
  `Unity/AGENTS.md`. This phase follows them: §3, rule 10 below, says
  what to update and when.

Where this document and an earlier one disagree, this document wins for
phase 5, and the disagreement goes in the implementation log.

## Contents

1. [What phase 5 delivers](#1-what-phase-5-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 5 delivers

The question, from the [Backlog](Backlog.md) item "A wavetable
instrument": can the engine carry a modern wavetable architecture? And
the owner's direction of 2026-12-17: work towards instruments in the
manner of MASSIVE and ABSYNTH, with demo scenes that hold more patches
and explore wider ground, geared to real-time control, artistic physics
sonification and immersive environments ranging from soothing to
electrifying.

This phase builds the first of the two instruments, whole, and the
scenes. The second (semi-modular, in the manner of ABSYNTH) is the next
phase; it will reuse the envelopes, combs, shapers and generated panel
built here.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline. The measuring tools: sound descriptors, an aliasing measure by oversampled reference. Two spikes that the scenes depend on: the cost of many instances, and what Unity does with a positioned generator | M0, M1 |
| B | Primitives: wavetables with band-limited levels, built at import from recipes; the wavetable oscillator and its warps; a looping breakpoint envelope; a step modulator; a comb filter, a nonlinear filter, shapers, a three-band EQ | M2 to M5 |
| C | The instrument in the engine: the voice (three oscillators, noise, two filters in series or parallel), audio-rate modulation (the modulation oscillator, feedback, inserts), the modulation system (four envelopes, four modulators, eight macros, sixteen routes, per-voice offsets on every destination), effects, and its cost per voice | M6 to M9 |
| D | The host, with a base shared by both note instruments so that every input plays either; patches with table names, macro names and tags; three new controls; a panel generated from the parameter metadata; the `WavetablePlay` scene | M10 to M13 |
| E | Patches: 32 for the wavetable instrument in eight categories, 6 more for the resonator, 6 more for the subtractive synth, each checked by descriptors and bounced to a file | M14 |
| F | Real-time control and environments: the wavetable instrument on the touch surface; the environment kit (positioned emitters, a listener, moods, an energy control, a band with a phone form); three environments, `Drift`, `Orbits` and `Storm` | M15 to M19 |
| G | The scene menu and the builds with every play scene; the phase report | M20, M21 |

**Done when** (the Backlog item's criteria, made testable, and the
owner's direction):

1. **Sweeps are free of aliasing and stepping by machine.** The
   aliasing measure of §5.1 meets the targets of §5.3 for every factory
   table across pitch, position and each warp; the zipper measure of
   phase 4 sits within 1 dB of its floor for table position, filter
   cutoff, oscillator level and warp amount streamed at 60 Hz (M3, M8).
   The owner hears none (§7).
2. **The architecture is whole.** Each block of the MASSIVE table in
   [Backlog](Backlog.md) §6 is built, or named in the phase report as
   left out with its reason (M6 to M9).
3. **There is a CPU figure per voice**, for the three configurations of
   §5.6, and the budgets of D14 are met or the miss is recorded with
   its cause (M9).
4. **The patches cover the ground.** At least 32 factory patches for
   the wavetable instrument across the eight categories of §5.10, with
   three energy bands, each inside its category's descriptor window,
   level-matched, bounded under every macro, and no two near each other
   in descriptor space; every one routes both note expressions and at
   least four named macros (M14). The owner has their bounces to listen
   to (§7).
5. **Three environments run from positioned sources**, each with at
   least three moods and an energy control, inside the instance budget
   M1 sets, with every emitter's live output equal to the offline render
   of its recorded events (M17 to M19).
6. **Nothing earlier changed.** The subtractive synth's and the
   resonator's golden renders are bit-identical in every milestone, and
   every earlier test and scene test passes at the close (M21).

Not in phase 5, and not to be started: the ABSYNTH-like instrument; a
graph-defined instrument or any DSP graph; any bridge to Control Signals
or Control Channels, and any use of another section's package or asset
(owner, §2.1); XR; master effects beyond the existing chain and an EQ
(no phaser, flanger, compressor, plate reverb); a delay synced to tempo;
envelope loops synced to tempo; oversampling of the voice and SIMD lanes
for the new voice (each only under its stop rule, §5.6); drag-and-drop
modulation routing; a wavetable editor or drawing; importing a table on
a device at run time; sample playback and granular modes; MPE; any
change to the arithmetic of the subtractive synth or the resonator; an
Inspector for the resonator (Backlog item 27); a root output host, an
effect host or a reverb bus shared by instances; spatializer plug-ins,
HRTF and Doppler; any GPL extension; `SampleScene.unity`.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-17

Answered from option questions before this plan was written. They are
not open to reinterpretation.

| Question | Decision |
| --- | --- |
| How much instrument work the phase holds | **The wavetable instrument, whole**: three wavetable oscillators with warp modes, a modulation oscillator (ring, phase and position modulation, filter FM), noise, a feedback path, two filters with a serial-to-parallel blend (comb and nonlinear types among them), insert and master effects, looping breakpoint envelopes, step and pattern modulators, eight macros. The ABSYNTH-like instrument is the next phase and reuses what this one builds. Not the core only; not both instruments; not a DSP graph first |
| Whether the demo scenes may depend on other sections | **No: sound only**, as in phases 1 to 4. Scene scripts of Sound's own under `Assets/Scenes/Sound/Demos`, plain URP visuals, no package of Control Channels, Control Signals, Reactive Geometry or the model importer |
| How the environments place sound in space | **Positioned sources**: several instrument instances in one scene, each on its own 3D `AudioSource`, spatialised by Unity; a camera that moves through them on the desktop and by touch on the phone. The phase measures what several instances cost. No XR |
| The interface of the new instrument | **A generated panel**: built from the parameter metadata (groups of knobs, choices, toggles), which later instruments reuse, with three hand-made controls: a wavetable view, a breakpoint envelope editor and a step editor. On the phone: a band with the patches and the eight macros, the pages in the settings overlay |
| The direction of the scenes (the owner's request) | More patches; wider ground; real-time control; artistic physics sonification; immersive environments from soothing to electrifying |

Earlier decisions that bind this phase: MIT core, GPL only in extension
assemblies (2026-12-11); write only what a milestone uses (2026-12-11);
"modelled" means an architecture and its range with original code,
original tables and original patches, and product names stay out of
code, assets and interfaces ([Backlog](Backlog.md) §6,
[Overview](Overview.md) §7); Android is a development aid for
multitouch, with no MIDI, and a shortcut for an Android-only issue needs
the owner's word first (2026-12-14); documents are updated in each
milestone (2026-12-14); per-voice control is offsets on the modulation
destinations, in real units (2026-12-15); one Unity project, one Editor
(2026-12-15).

### 2.2 Proposed by the planner; to be confirmed by the owner

These are the defaults the plan is written with. If the owner changes
one, correct this table and the sections it points to, and note the
change in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | Names | The instrument is `WavetableSynth` in code, "Wavetable" in patches and on screen. No type, asset, parameter or label takes a name from a product (rule 2) | §5.6 |
| D2 | Polyphony | Eight notes in nine slots, stealing as the subtractive synth does; up to four unison voices a note; poly, mono and legato modes | §5.6 |
| D3 | The table format | Frames of 2048 samples, 64 frames at most (32 in the factory recipes), one band-limited level per octave, built when the asset is imported. A table is a recipe file, `.wavetable` (JSON): a named generator with its values, or the frames of a WAV file beside it | §5.2 |
| D4 | The factory tables | Sixteen, all from recipes written for this project (§5.2). No table is copied or resynthesised from a product |
| D5 | The warps | Six: none, bend, sync, mirror, squeeze, spectrum, each with one amount | §5.3 |
| D6 | The envelopes | Four, of up to eight breakpoints with a curve per segment, a sustain point and a loop; envelope 4 is the amplitude | §5.4 |
| D7 | The modulators | Four, each an LFO or a sequence of up to sixteen steps with glide, free or restarted by each note, in hertz or in divisions of a tempo the patch holds | §5.4 |
| D8 | The modulation system | Sixteen routes of source, destination, amount and a scaling source, as the subtractive synth's slots; about 36 destinations; a per-voice offset on every destination | §5.7 |
| D9 | Filters and inserts | Filter types: off, low-pass 12, low-pass 24 (the ladder), band-pass, high-pass, notch, comb, drive. Insert types: off, drive, fold, crush; an insert sits before the filters, after filter 1, after the filters or in the feedback path | §5.5, §5.6 |
| D10 | Master effects | The existing chorus, delay and reverb with their parameters, then a three-band EQ. No new master effect | §5.6 |
| D11 | Parameters and patches | Every value is a float parameter with a name, envelope points and steps included (about 370). A patch gains two optional fields: `texts` (table names, macro names) and `tags` (a category, an energy band) | §5.8, §5.10 |
| D12 | The patches | 32 + 6 + 6 as §1; eight categories of four; three energy bands (Calm, Flowing, Charged) of at least eight each; the descriptor windows and the level window of §5.10, fixed at M11 | §5.10 |
| D13 | Golden renders of the new instrument | Recorded at M6 and again at M7, M8 and M9 as the voice grows, each time with the reason; frozen from M9. From then a change that needs a new hash stops and asks the owner | §3 |
| D14 | Budgets | Offline on the development PC, eight notes held: plain at least 25 times real time, typical 15, worst 3 (§5.6). A scene's emitters together: at most 20 % of one core, and the p99 block under half the block's period, in the Windows player. M1 and M9 correct these from what they measure | §5.1, §5.6 |
| D15 | The generated panel | Pages and sections come from a layout list in code that names parameters; a parameter the list misses lands in a last section, and a test asserts that every stored parameter is bound once. The Inspector shows the same panel | §5.11 |
| D16 | The environments | Three scenes, `Drift` (soothing), `Orbits` (flowing) and `Storm` (electrifying), each with three moods and one energy control; their emitters, mappings and moods as §5.14. Every range is a field | §5.14 |
| D17 | Spatial settings | Unity's own 3D panning on each emitter's `AudioSource`: spatial blend 1, logarithmic roll-off, Doppler 0, no plug-in. If M1 finds that Unity does not spatialise a generator, the fallback of §5.1 | §5.1, §5.13 |
| D18 | The listener | The camera carries the listener along a slow closed path by itself; a drag looks around, keys or a second finger move; it rejoins the path after ten idle seconds | §5.13 |
| D19 | The builds | One APK and one Windows player with every play scene; the menu lists them from the instruments to the environments, calm to intense | §5.15 |
| D20 | Checkpoints | Hand-over notes at M13, M14, M19 and M20, and the work goes on, as in phases 2 to 4 | §8 |
| D21 | Phase 3's owed Editor runs | M0 makes them if the machine is unlocked (Backlog item 22); if not, they stay owed and nothing waits for them | §6 |
| D22 | The touch surface | The instrument switch gains a third choice. Wavetable: x is pitch as for the synth, y is the table position of the three oscillators, speed is level, pressure (where the device gives one) the first macro's route | §5.12 |
| D23 | Bounces | One WAV per factory patch and phrase, written by a menu item to `Unity/Builds/Audition/` (ignored by git), for the owner to hear without opening a scene | §5.10 |
| D24 | Long runs | No thirty-minute run. Runs of up to five minutes where a milestone asks | §3 |

## 3. Rules

The rules of phases 1 to 4 still apply (phase 1 §2, phase 2 §3, phase 3
§3, phase 4 §3): work only on the sound packages and assets of `Unity/`
and on `Docs/Sound/`; no dependency on Control Signals; write only what
a milestone needs; MIT with an SPDX line and an origin comment in every
source file, no GPL source followed; real-time code rules (no
allocation, lock, log or exception on the audio thread); `Dsp` and
`Engine` never use `UnityEngine.Audio`; hearing safety; do not accept
licences or install software; do not commit or push unless asked;
controls do not know the engine; model and element separate; an agent
cannot see or hear; the owner's Editor; numbers in text in the invariant
culture; new parameters and new event kinds are appended, never
inserted; scenes are made by their builders; threads other than the main
and audio threads call no `UnityEngine` API; a zipper result is a number
with its conditions; live measurements need a machine that is unlocked
(check `Get-Process LogonUI` before and after, and log it); the main
thread never writes the monitor; inputs send their events from `Update`.

Added for phase 5:

1. **Sound only** (owner, §2.1). No file of another section's package
   or asset folder is read as a dependency, edited or referenced:
   `com.sonosthesia.signals*`, `com.sonosthesia.xas`,
   `com.sonosthesia.channels*`, `com.sonosthesia.procgeo*`,
   `com.sonosthesia.modelimporter`. Unity's own modules are allowed as
   before (URP, Input System, UI Toolkit, physics, particles).
2. **Original work, and no product names.** The architecture follows a
   published instrument; the code, the tables and the patches are
   written here. No wavetable, preset or interface is copied, measured
   or resynthesised from a product, and no product's name, or the name
   of one of its features, appears in code, assets, parameter labels or
   scene text. The documents may name a product as a reference. A
   product's manual may be read to check a fact of architecture marked
   **[memory]**.
3. **The earlier instruments do not change.** The golden renders of the
   subtractive synth and of the resonator, block-size invariance and
   live-equals-offline hold in every milestone; a subtractive voice and
   a resonator cost what they did at M0, within run-to-run variation.
   Every extraction (M10) is made first, alone, with no test changed. If
   a change seems to need a new hash of an earlier instrument, stop and
   ask the owner.
4. **The new instrument is held to the same tests from its first
   milestone**: block-size invariance (host blocks of 37, 64, 256 and
   1024), no allocation on the audio thread, live equal to offline once
   it has a host, golden renders under D13.
5. **Everything the audio path reads moves without steps.** In the new
   voice every value used per sample (levels, table position, warp
   amount, filter coefficients, pan, the modulation oscillator's
   amounts, insert amounts) ramps across the control block from its
   last value. There is no "only while routed" path: the new instrument
   has no golden render to protect before M6.
6. **Loud by construction, so bounded by test.** The new voice has
   feedback, resonant and nonlinear filters, combs and drive. Before it
   is first heard live (M10), a test shows its output finite at every
   extreme of §5.6, the host's limiter holds it at -1 dBFS, and the
   default master gain is -12 dB. No factory patch engages the limiter
   on its standard phrases (§5.10). An energy control cannot raise a
   scene's level past what its mood's patches give at full macros.
7. **A sound is described by numbers.** The log never says a patch
   "sounds warm" or a scene "is soothing": it gives descriptors, with
   the phrase and the patch's values, and leaves the judgement to the
   owner. A category, an energy band and a mood are claims the
   descriptor windows test, not opinions.
8. **A cost is a number with its conditions**: the configuration, the
   notes held, offline or live, Editor or player, the machine's state,
   the commit. Budgets are compared in one session (phase 4's finding:
   10 to 20 % between runs).
9. **Sources for the DSP are papers and permissively licensed code.**
   Each new primitive's file names its source. References marked
   **[memory]** in §5 were not checked by the planner: read them, or
   derive the algorithm, before relying on them, and say which.
10. **Documents are part of each milestone**, as in phase 4 (its rule
    9). Each milestone has a **Docs** line. `Design.md` and `Demos.md`
    are brought up to date when a milestone is built; `Backlog.md` takes
    what a milestone leaves open, with source "P5" and the milestone;
    `Overview.md` changes at M0 and M21, or when a finding of its §4
    changes. This plan holds the plan, the log and the hand-over notes.
11. **One Editor, shared.** Other sections work in the same project
    (on 2026-12-17 the Control Channels plan of phase 3 had uncommitted
    changes). Before starting or closing an Editor, check whether one
    is open on `Unity/` and whose work it serves; never start a second.
    A full test run includes the other sections' assemblies only to
    report their state at M0 and M21, never to fix them.
12. **Android** as phase 3's rule 10. The environments' emitter counts
    on a phone are not known to fit: a reduced count for Android is a
    shortcut to propose to the owner, not to take.

## 4. Environment and starting point

### 4.1 Environment

As phase 4 §4.1. Unity 6000.7.0f1; 48 kHz stereo, a 256-frame buffer,
the Enhanced foundation; an i7-11800H on Windows 11; no `python`, `node`
is available; a headless Editor runs Play Mode and the live tests, a
windowed one is needed for captures and stays usable without focus. The
commands that drive the Editor are in the logs of phases 1 to 4, and the
pitfalls in phase 4's log (M8 to M16). No Android device has ever been
attached.

### 4.2 The code today

Read at commit `658e54d` (phase 4 is committed in `e446ece`). Paths are
under `Unity/Packages`.

- **Two instruments, one host.** `SubtractiveSynth` and
  `ScrapedResonator` (`com.sonosthesia.sound/Runtime/Engine`) each own
  native memory, an `EventQueue` and 32-frame control blocks, and
  render the same output whatever the host block. Their generators
  (`Runtime/Unity`) derive from `SynthGeneratorBase` and hold
  `SynthControlCore` and `SynthRealtimeCore` (`SynthHostCore.cs`):
  adding an instrument means one engine struct, one generator, one
  control and one real-time struct, and one section of `SynthMonitor`.
- **Events.** `SynthEventKind`: `NoteOn`, `NoteOff`, `AllNotesOff`,
  `SetParameter`, `NoteExpression`, `RampParameter`, `VoiceParameter`,
  `Strike`. A `VoiceParameter` carries a destination as an integer and
  a ramp. The new instrument needs no new kind.
- **Parameters.** An enum, a `ParamSpec` (range, default, smoothing
  time) and a `ParamInfo` (label, group, unit, taper, kind, choices,
  steps, whether stored) per parameter; `SubtractiveParameters` has 80,
  `ResonatorParameters` 12. `ParamGroup` is one enum for all
  instruments.
- **Patches.** `SynthPatch`: a name, a format version, entries of
  (parameter id, value) and an `instrument` field (empty, or
  `"Resonator"`). `SynthPresetLibrary` and `SynthPresets` serve any
  `SynthGeneratorBase`. Nine factory patches in `Assets/Patches`.
- **What is tied to the subtractive synth.** `KeyboardSynthInput`,
  `SequenceSynthInput`, `SynthState`, `SynthStreams`, the MIDI package
  and `SynthKeyboardInput` name `SubtractiveSynthGenerator` or
  `SubtractiveParam` (about fifty references). Notes, expressions, bend,
  the mod wheel, held notes across a reset and streams are that
  generator's own. M10 lifts them into a base for note instruments.
- **Primitives to reuse** (`Runtime/Dsp`): `Phasor`, `StateVariableFilter`
  and `LadderFilter` (each with `Coefficients` to ramp), `OnePoleLowPass`,
  `WhiteNoise`, `Lfo`, `LinearSmoother` (`SetTargetOver`), `DelayLine`
  (Hermite read), `StereoChorus`, `StereoDelay`, `FdnReverb`,
  `PeakLimiter`, `BandEnergyMeter`.
- **The interface.** `ParamControlBinder` binds knobs, choices, toggles,
  drop-downs and sliders to parameters by index through delegates; both
  panels use it. `SynthPresetBar`, `SynthLayoutChooser` (desktop or
  phone document), `SceneMenu` and the `bandButtons` slot are shared.
  The panels' documents are written by hand.
- **Scenes and builds.** `Assets/Editor/SoundSceneBuilders.cs` builds
  eight scenes; `PlayScenePaths()` and `MenuEntries()` give the four
  play scenes to the menu and the builds. Demo scripts are in
  `Assets/Scenes/Sound/Demos` (`Sonosthesia.Sound.Demos`), with their
  tests.
- **Tests** at the close of phase 4: core 491, PlayTests 81, UI 83,
  MIDI 21, Probe 15, Demos 17. `Tests/EditMode` holds `Spectrum`,
  `SignalAnalysis`, `ZipperMeasure`, `SynthAliasingTests` and
  `BlockCostTests`, which the new measures extend.
- **Never done:** two generators sounding in one scene on purpose (the
  touch surface has two and plays one at a time); a generator on an
  `AudioSource` with a spatial blend; more than eight sounding voices
  in a scene.

### 4.3 What this plan takes from the Backlog

| Backlog entry | Where it goes |
| --- | --- |
| §5 "A wavetable instrument" | The whole phase, stages B to E |
| §5 "The rest of the effects and hosts": a shaper with anti-aliasing; multi-stage breakpoint envelopes; mono and legato modes; more filters and a noise colour | M4, M5, M6 |
| §5 "Control beyond phase 4": more per-voice destinations | Answered for the new instrument: its offsets reach every destination (M8). The subtractive synth keeps its ten |
| §6 the MASSIVE table | Its blocks are the design of §5.6 and §5.7 |
| §4 item 28: a phone layout for the bands of `VoiceSwarm` and `ScrapeTable` | M16: one band with a compact form serves them and the environments; the `backOpens` decision then falls away |
| §7: `KeyboardSynthInput` plays notes while a text field has focus | M10 (macro names and Save as are typed in the new panel) |
| §7: where in the player loop the generator sends a frame's events | M1 (the environments send from physics) |
| §7: the resonator's bound under strikes repeated at a mode's period | M16 (chimes and plates are struck again and again) |
| §3 item 22: phase 3's Editor measurements | M0, if the machine is unlocked (D21) |

Everything else stays in the Backlog.

## 5. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices that later work
depends on. Type, parameter and file names are proposals: keep them
unless the code gives a reason, and record a change. Facts marked
**[memory]** were not checked by the planner and are to be confirmed
before relying on them. Numbers called "starting" are fixed by the
milestone named, from what it measures, with the reasoning in the log.

### 5.1 Measures and spikes (M1)

**Sound descriptors.** A test helper, `SoundDescriptors`, in
`Sonosthesia.Sound.Tests`, takes a stereo render and the frames of its
note events and returns:

| Descriptor | Definition |
| --- | --- |
| `peakDb`, `rmsDb` | The largest magnitude; the RMS of the mid signal while a note is held |
| `centroidHz` | The magnitude-weighted mean frequency, 20 Hz to 20 kHz, averaged over 50 ms frames while a note is held |
| `motion` | The standard deviation of the per-frame centroid, in octaves, while a note is held: how much the timbre moves |
| `roughness` | The share of the amplitude envelope's energy (10 ms RMS) that fluctuates at 20 to 150 Hz |
| `attackMs`, `releaseMs` | From the note's start to half the peak of the 10 ms RMS; from its end to 40 dB under the held level |
| `width` | The side signal's energy over the mid signal's, in dB |
| `lowShare` | The energy below 250 Hz over the whole |
| `dc`, `limitedFrames`, `nonFinite` | Health |

The helper is checked on signals whose descriptors are known by hand (a
sine, a decaying sine, white noise, a 4 Hz tremolo, a 60 Hz amplitude
modulation, a hard-panned tone) before anything depends on it.

**Standard phrases**, rendered offline at 48 kHz: P1 a held note (48,
velocity 0.8, four seconds, then its release); P2 a chord (48, 52, 55,
59, two seconds); P3 a line (eight short notes over two octaves at 120
beats a minute); P4 a low note (24, two seconds); P5 the macro sweep
(P1 once per macro, the macro moving from 0 to 1 over the four
seconds).

**The aliasing measure.** Phase 3's measure looks for components that
are not harmonics, which fails as soon as a sound is inharmonic on
purpose (phase modulation, ring modulation, a comb). The new measure
compares a render at 48 kHz with the same events rendered at 192 kHz
(nothing in the engine assumes a rate) and brought down through a
steep low-pass: what the 48 kHz render holds and the reference does not
is aliasing. It is compared on magnitude spectra, not waveforms (the
control blocks differ in time between the two rates), and reported as
the strongest component absent from the reference, relative to the
strongest component, below 10 kHz and up to 20 kHz. M1 builds it and
checks it against phase 3's figures on the subtractive synth (saw at
note 84: -83.9 dB below 10 kHz by the old measure).

**Spike 1: many instances.** One scene, N `SubtractiveSynthGenerator`s,
each on its own `AudioSource` holding two ladder notes, N = 1, 4, 8, 16
and 24, sixty seconds each, in a windowed Editor and in the Windows
player: the audio thread's time per block (median and p99, summed over
the instances if Unity reports them apart), the main thread's time per
frame spent in the generators and in one `SynthState` each, native
memory, late events, and whether instances render on one thread or
several. The same with `ResonatorGenerator`s under a strike a second.
The result fixes D14's scene budget and the emitter counts of §5.14.

**Spike 2: a positioned generator.** A generator playing a steady tone
on an `AudioSource` with spatial blend 1, moved around an
`AudioListener`. Find, in this order:

1. how to capture what the listener hears. Candidates, all
   **[memory]**: `AudioListener.GetOutputData`, `AudioRenderer`, a
   processor at the output of the 6.7 pipeline. If none works within
   the spike, capture the source's own output and read the gains Unity
   applies from the API, and say that the mix itself was not measured;
2. whether level follows distance under the roll-off curve, and the
   left and right balance follows azimuth; what a stereo generator
   becomes when spatialised (summed, or kept wide by `spread`);
3. whether the Doppler setting bends a generator's pitch (it is set to
   0 either way, D17);
4. the delay, if any, between a source moving and its panning moving.

**Stop rule and fallback.** If, after one working session, Unity does
not spatialise a generator's output or the result cannot be shown by
any measure, stop and tell the owner, then build the fallback: the
`AudioSource`s stay 2D and each emitter streams its own distance gain
and pan from its position relative to the listener (one gain and one
balance applied by the shared real-time core after the engine, ramped
across each block). The scenes of §5.14 are written against
`SoundEmitter` (§5.13), which hides which of the two is in use.

**The send point.** Find where in the player loop the generator's
control update runs and a frame's events leave for the audio thread
([Backlog](Backlog.md) §7), with a probe that sends from `FixedUpdate`,
`Update`, a coroutine, `LateUpdate` and a UI callback and reads each
event's margin. Write the answer into `Design.md` §2.3.

### 5.2 Wavetables (M2)

```mermaid
flowchart LR
    R["Recipe file (.wavetable, JSON)<br/>generator + values, or WAV frames"]
    I["Importer (Editor)<br/>frames, FFT, one level per octave"]
    A["WavetableAsset<br/>header + every level, one blob"]
    S["WavetableStore (main thread)<br/>native copy per asset, reference counted"]
    B["Instance's bank: 16 descriptors<br/>pointer, frames, levels"]
    O["Oscillator: reads through a descriptor"]
    R --> I --> A --> S --> B --> O
```

- **A table** is F frames (2 to 64) of 2048 samples, each one cycle. It
  is stored as levels: level 0 holds every harmonic up to 1024, and
  each next level half as many, down to the fundamental alone. The
  oscillator reads the level whose highest harmonic stays under half
  the sample rate at the note's pitch, and crossfades to the next as
  the pitch rises, so a sweep has neither aliasing nor a click.
  Starting form: every level at 2048 samples (about 2.9 MB for 32
  frames). M2 may store the upper levels shorter if the measure of
  §5.3 still holds, and records the memory either way.
- **Built at import**, never at note-on (Design §7.6). The builder
  (`WavetableBuilder`: managed code in the Engine assembly, beside
  `ModulationText`, so that tests and a later run-time import can call
  it) takes frames, removes DC, takes each frame's spectrum and writes
  the levels. The importer (a `ScriptedImporter` for `.wavetable`, in a
  new Editor assembly of `com.sonosthesia.sound`) calls it and writes a
  `WavetableAsset`. Importing the same recipe twice gives the same
  bytes.
- **A recipe** names a generator and its values, a frame count and a
  seed, or names a WAV file beside it and a frame length (the importer
  reads the PCM itself and declares the dependency). A recipe is small
  text; the imported table is in `Library`, not in git.
- **The factory tables**: sixteen recipes in `Assets/Wavetables`, each
  a morph along its frames, written for this project (rule 2):

  | Table | Along its frames |
  | --- | --- |
  | Basics | Sine, triangle, saw, square |
  | Harmonic Sweep | Partials enter one by one |
  | Pulse Width | A pulse from 50 % to 5 % |
  | Vowels | Formant peaks moving through five vowels over a harmonic series |
  | Sync Sweep | A windowed sine whose ratio rises from 1 to 8 |
  | Bell | Two-operator phase modulation at a whole ratio, the index rising |
  | Fold | A sine through a folder of rising gain |
  | Odd Even | From odd partials to even ones |
  | Spectral Noise | Seeded random partials under a band that climbs |
  | Drawbars | Registrations of nine partials |
  | Glass | Sparse high partials over a weak fundamental |
  | Growl | A formant over a sub-octave, phase distorted |
  | Bit Steps | A sine quantised from 8 bits to 1 |
  | Comb Spectrum | A saw under a moving comb |
  | Polynomials | Chebyshev polynomials of a sine, order 1 to 16 |
  | Hollow | A saw with a moving notch |

- **At run time** a static `WavetableStore` (`Sonosthesia.Sound.Unity`,
  main thread) keeps one native copy per asset, reference counted, so
  eight instances of an environment share their tables. A generator
  holds a `WavetableSet` asset (the tables its patches may name) and a
  **bank** of sixteen descriptors in native memory that its engine
  reads through a pointer. Choosing a table for an oscillator: the main
  thread makes sure the table is in the store and in a bank slot (the
  descriptor is written whole before any event names the slot), then
  sends the parameter that selects the slot. A slot is never rewritten
  while its instance lives, and a table's memory is released only after
  every instance that was given it has been disposed, as
  `SynthDirectLink` is. A seventeenth table in one instance's life is
  refused with a warning (the factory set has sixteen).

### 5.3 The wavetable oscillator (M3)

`WavetableOscillator` (`Dsp`): a phase, a pointer to a table
descriptor, and per control block a frequency, a position, a warp and
its amount, each ramped per sample (rule 5).

- **Reading.** Per sample: warp the phase, add the phase modulation,
  read the two frames either side of the position and the one or two
  levels in use, interpolating along the cycle with the four-point
  Hermite read `DelayLine` uses (M3 measures it against a linear read
  and keeps the cheaper one that meets the targets). The position is
  continuous: a sweep crosses frames with no step.
- **Warps** (D5), each a remapping of the phase before the read, with
  one amount:

  | Warp | What the amount does |
  | --- | --- |
  | `None` | Nothing |
  | `Bend` | -1 to 1: pushes the cycle towards its start or its end |
  | `Sync` | 0 to 1: the cycle is read up to eight times in its period under a window that closes at the reset |
  | `Mirror` | 0 to 1: the second half reads the first backwards, moving the point of reflection |
  | `Squeeze` | 0 to 1: the cycle is read in a shrinking part of its period and held for the rest |
  | `Spectrum` | 0 to 1: reads up to six levels higher, removing harmonics from the top |

  A warp steepens the phase, which raises harmonics: the level is
  chosen from the steepest slope of the warped phase, not from the
  pitch alone.
- **Unison** spreads pitch, pan and, new here, position: part k of n
  sits at the note's position plus `UnisonPositionSpread` × f, with f
  as in Design §2.6.
- **Targets** (starting; fixed at M3), by the measure of §5.1, for
  every factory table at positions 0, 0.5 and 1 and during a sweep of
  the position over one second, notes 24 to 108:
  - no warp: at most -80 dB below 10 kHz, -60 dB up to 20 kHz;
  - each warp at amounts 0.5 and 1, notes up to 84: at most -60 dB
    below 10 kHz; above note 84, reported;
  - `Bit Steps` and any table whose own frames hold steps: reported
    against the same table's level 0, since the steps are the table.
- **Stepping**: the zipper measure of phase 4 with the position
  streamed at 60 Hz (signal Z7: `Vowels`, position 0.2 to 0.8 at 2 Hz):
  within 1 dB of the floor of straight lines.
- **Cost**: one oscillator, nanoseconds per sample, with and without a
  warp, through Burst, as `ResonatorPrimitivesBurst` measures the
  resonator's primitives.

### 5.4 Envelopes and modulators (M4)

**`BreakpointEnvelope`** (`Dsp`), evaluated at the control rate like
`AdsrEnvelope`:

- up to eight points; point 1 is the level at the note's start; each
  later point has a time from the one before (0 to 20 s), a level
  (0 to 1) and a curve (-1 to 1, from logarithmic through straight to
  exponential);
- a **sustain** point: while the note is held the envelope waits
  there. With none, it runs to its last point (a one-shot);
- a **loop**: two points, start and end, at or before the sustain
  point. While the note is held, on reaching the end it returns to the
  start over the start's own segment time, and goes round until the
  note ends;
- on the note's end it leaves from where it is, with no jump, towards
  the first point after the sustain point (or after the loop's end),
  then on to the last. The amplitude envelope's last level is 0
  whatever is stored;
- a change to a point while the envelope runs re-aims the segment in
  progress without a jump, as `AdsrEnvelope` does for its sustain.

**`StepModulator`** (`Dsp`): one to sixteen steps of -1 to 1, a rate,
and a glide from 0 (each step held) to 1 (a straight line to the next).
With the existing `Lfo` it forms a **modulator**: kind (LFO or steps),
shape (the LFO's), rate in hertz or, when synced, a division of the
beat (4 bars to a 32nd, with dotted and triplet values) of the patch's
`Tempo` (20 to 300, default 120), and a trigger: free (one phase for
the instrument, so every note shares it) or note (restarted when the
note starts). Sample-and-hold and smooth random are LFO shapes; if
`Lfo` lacks one, it is added there with its present shapes unchanged.

Checks: segment times within one control block of their values; the
loop's period exact over a hundred turns; every release continuous in
value; a one-shot ends; steps land on their times and a synced rate
follows `Tempo` when it moves; determinism (the random shapes are
seeded per note).

### 5.5 Filters and shapers (M5)

New primitives in `Dsp`, each with its source in its file (rule 9) and
its own tests:

| Primitive | What it is | Source, to be checked |
| --- | --- | --- |
| `CombFilter` | A feedback comb tuned by frequency (a fractional `DelayLine` read, 2048 samples, so 24 Hz at the lowest), feedback up to 0.98 from the resonance, a one-pole in the loop; its delay ramps per sample | Smith, "Physical Audio Signal Processing" **[memory]** |
| `DriveFilter` | The state variable filter with a saturator in its loop and an input drive: resonance that compresses instead of ringing clean | Zavalishin, "The Art of VA Filter Design", nonlinear SVF **[memory]** |
| `Shaper` | `Drive` (tanh) and `Fold` (a sine folder), both with first-order antiderivative anti-aliasing; `Crush` (a sample hold and a bit depth), which aliases on purpose and is exempt from the targets | Parker, Zavalishin and Le Bivic, "Reducing the aliasing of nonlinear waveshaping using continuous-time convolution", 2016 **[memory]** |
| `Biquad` | Low shelf, peak and high shelf, for the EQ | The RBJ audio EQ cookbook |
| A noise colour | `WhiteNoise` through a tilt from dark to bright (two one-poles crossfaded); no new noise generator | |

Checks: each filter's magnitude against its analytic response where one
exists; the comb's peaks at multiples of its frequency within a cent at
440 Hz and stable at feedback 0.98 for sixty seconds of noise; the
drive filter bounded and finite at every corner of cutoff, resonance
and drive, with a full-scale input; the shapers' aliasing by §5.1
against their plain forms (reported, with a starting target of 20 dB
better than no anti-aliasing for a 1 kHz sine at drive 8); no denormal
slow-down on a decaying tail; cost per sample of each.

### 5.6 The voice (M6, M7, M9)

```mermaid
flowchart LR
    O1["Osc 1"] & O2["Osc 2"] & O3["Osc 3"] & N["Noise"] --> BAL["Balance per source:<br/>to filter 1 or filter 2"]
    MO["Modulation oscillator"] -. "ring, phase, position" .-> O1 & O2 & O3
    BAL --> F1["Filter 1"]
    BAL --> F2["Filter 2"]
    F1 -- "FilterSerial" --> F2
    MO -. "filter FM" .-> F1 & F2
    F1 & F2 --> MIX["FilterMix"]
    MIX --> AMP["Amplitude: envelope 4,<br/>velocity, level"] --> PAN["Pan"] --> SUM["Sum of notes"]
    MIX -- "one sample later,<br/>saturated" --> FB["Feedback"] --> BAL
    SUM --> FX["Chorus, delay, reverb, EQ"] --> MG["Master gain"] --> LIM["Limiter (host on)"]
    I["Two inserts, each placed:<br/>before the filters, after filter 1,<br/>after the filters, in the feedback"]
```

`WavetableSynth` (`Engine`) has the shape of `SubtractiveSynth`: native
memory (`Create`, `Destroy`), `Enqueue` and `Render` real-time safe,
the same `EventQueue`, 32-frame control blocks cut at event times, nine
slots for eight notes with the same stealing, the same voice-event
sink, `OfflineRenderer.RenderWavetable`. Whether the slot and steal
logic is shared with the subtractive synth or written again is the
implementer's choice under rule 3 (sharing must leave the subtractive
synth's output bit-identical); record it.

- **The voice is one per-sample loop** (M6): oscillators, balance,
  filters, feedback and inserts are computed sample by sample for a
  unison part, so the feedback path is one sample long (Design §7.2).
  Each part has its own three oscillators, filters, combs and insert
  states; the note owns the envelopes, the modulators restarted by
  note, glide, expressions and offsets.
- **Sources.** Each oscillator: a table, a position, a warp and its
  amount, a pitch in semitones from the note (±36, fractions allowed),
  a level, a balance between the two filters, and whether its phase
  restarts with the note. The noise: a level, a colour, a balance.
- **Filters.** Two, each of a type of D9 with a cutoff, a resonance, a
  key tracking and an output level. `FilterSerial` moves filter 1's
  output from the mix (0, parallel) into filter 2's input (1, serial);
  `FilterMix` crossfades the two outputs. A filter that is off passes
  its input. A change of type takes effect at a control boundary with
  the filter's state cleared.
- **Modes** (M6): poly; mono (a new note takes the voice and restarts
  its envelopes); legato (a new note while one is held glides the pitch
  and keeps the envelopes; releasing it returns to the note still
  held, from a stack of eight). `GlideSeconds` applies in all three.
- **Audio-rate modulation** (M7). The modulation oscillator is a sine
  at a pitch from the note (±48 semitones) or at a fixed frequency. It
  has four amounts, each with a target: ring modulation of one
  oscillator, phase modulation of one, position modulation of one (the
  table position moved every sample), and frequency modulation of one
  filter's cutoff (the coefficients are then computed per sample for
  that filter, with a cheap tangent; M7 measures its cost). This is
  the audio-rate modulation Design §2.14 lists as not built.
- **Feedback** (M7). The filters' mix, one sample late, times
  `FeedbackAmount`, through a tanh, into the balance at
  `FeedbackBalance`. The tanh bounds what the loop can add.
- **Inserts** (M7). Two, each a type of D9, a place, an amount and a
  mix. An insert in the feedback path shapes only what returns.
- **After the notes** (M9): the existing chorus, delay and reverb with
  the subtractive synth's parameters and gates, then the EQ (skipped
  when off), the master gain and the limiter.
- **The bound** (rule 6, M7): eight notes at unison 4, both filters at
  full resonance in each type, feedback 1, both inserts at full drive,
  every modulation amount at 1, each factory table: the output is
  finite for ten seconds and, with the limiter on, never above
  -1 dBFS; the test also reports the peak with the limiter off.
- **Cost** (D14; M6, M7, M9), offline, eight notes held:

  | Configuration | Holds | Starting budget |
  | --- | --- | --- |
  | Plain | Three oscillators, no warp, two 12 dB filters in parallel, unison 1, no effect | 25 times real time |
  | Typical | A warp on two oscillators, phase modulation of one, the ladder and a band-pass in series, one insert, chorus and reverb | 15 times |
  | Worst | Unison 4, warps on all, every modulation amount in use, two drive filters, feedback, both inserts, every effect | 3 times |

  **Stop rules.** If Plain misses its budget after one session of
  optimisation, record the profile and go on; SIMD lanes over unison
  parts (as phase 3's M14) and oversampling of the nonlinear stages are
  each a Backlog entry, not work of this phase, unless the owner asks.

### 5.7 Modulation (M8)

```mermaid
flowchart LR
    subgraph note["Per note, every 32 frames"]
        V["Velocity, Key, Random"] & E["Envelopes 1 to 4"] & M["Modulators 1 to 4"] & X["Note X, Note Y"]
    end
    subgraph global["Global"]
        W["Mod wheel"] & MA["Macros 1 to 8"]
    end
    R["16 routes:<br/>amount x source x scale"]
    VO["The note's own offsets, real units:<br/>VoiceParameter events, ramped"]
    D["About 36 destinations, clamped"]
    P["Per-sample ramps across the block"]
    note --> R
    global --> R
    R -- "sum, scaled to real units" --> D
    VO -- added --> D
    D --> P
```

- **Sources:** none, velocity, key, a random value fixed per note, the
  four envelopes, the four modulators, note X and Y, the mod wheel and
  the eight macros.
- **Routes:** sixteen, each `RouteNSource`, `RouteNDestination`,
  `RouteNAmount` (-1 to 1) and `RouteNScale` (a second source; none
  scales by 1), parameters like any other, as the subtractive synth's
  slots (Design §2.11). Envelope 4 always drives the amplitude; nothing
  else is hard-wired.
- **Destinations** (`WavetableDestination`), with the unit of one whole
  amount and of a per-voice offset:

  | Destinations | Unit |
  | --- | --- |
  | `Pitch` (all oscillators), `Osc1Pitch` to `Osc3Pitch`, `ModOscPitch` | 24 semitones a unit of amount; offsets in semitones |
  | `Position` (all), `Osc1Position` to `Osc3Position` | The whole table |
  | `Osc1Warp` to `Osc3Warp` | The whole amount |
  | `Osc1Level` to `Osc3Level`, `NoiseLevel`, `NoiseColour` | The parameter's own |
  | `RingAmount`, `PhaseAmount`, `PositionAmount`, `FilterFmAmount` | The parameter's own |
  | `Cutoff` (both filters), `Filter1Cutoff`, `Filter2Cutoff` | 8 octaves a unit of amount; offsets in octaves |
  | `Filter1Resonance`, `Filter2Resonance`, `FilterSerial`, `FilterMix` | The parameter's own |
  | `FeedbackAmount`, `Insert1Amount`, `Insert2Amount` | The parameter's own |
  | `Level` | Gain × (1 + m), not below 0 |
  | `Pan`, `UnisonDetune` | 1; cents |
  | `Modulator1Rate` to `Modulator4Rate` | 4 octaves a unit of amount |

- **Per-voice offsets** on every destination, by `VoiceParameter`
  events with the destination's index, under phase 4's rules (Design
  §2.11: zero at the note's start, in force from the first sample when
  sent with the note at ramp 0, kept through the release, kept for a
  waiting note, counted when unmatched). This is how a scene object
  shapes its own voice, and the answer to "more per-voice
  destinations".
- **Expressions** X and Y as the subtractive synth's (20 ms glide).
- **Published state.** The slot's `VoiceState` as phase 4 defined it
  (`cutoffHz` is filter 1's), with one field appended, `position`:
  oscillator 1's table position after modulation (0 for the
  subtractive synth). Voice events as before.
- **Smoothness** (rule 5): signals Z7 (position), Z8
  (`Filter1Cutoff`, ±2 octaves at 2 Hz on the ladder), Z9 (`Osc1Level`)
  and Z10 (`Osc1Warp`) streamed per voice every 800 frames, plain and
  jittered, within 1 dB of the floor (1.5 dB jittered).

### 5.8 Parameters

`WavetableParam`, numbered from 0, with `WavetableParameters` giving
`Spec`, `Info`, `TryParse` and `Count` as the other two instruments do.
About 370; the count is whatever these groups come to, and a test
checks it against the enum:

| Group | Parameters | Count |
| --- | --- | --- |
| Oscillators 1 to 3 | Table, position, warp, warp amount, pitch, level, filter balance, phase restart | 24 |
| Modulation oscillator | Pitch, fixed-frequency switch and value, four targets, four amounts | 11 |
| Noise, feedback | Level, colour, balance; amount, balance | 5 |
| Filters 1 and 2 | Type, cutoff, resonance, key tracking, level; then `FilterSerial`, `FilterMix` | 12 |
| Inserts 1 and 2 | Type, place, amount, mix | 8 |
| Amplitude | Level, pan, velocity sensitivity | 3 |
| Envelopes 1 to 4 | Point count, sustain point, loop start, loop end; then time, level and curve for eight points | 112 |
| Modulators 1 to 4 | Kind, shape, rate, sync, division, trigger, step count, glide; then sixteen steps | 96 |
| Macros | `Macro1` to `Macro8` | 8 |
| Routes 1 to 16 | Source, scale, destination, amount | 64 |
| Unison and voicing | Voices, detune, spread, position spread; mode, glide, bend range, tempo; bend and mod wheel (not stored) | 10 |
| Effects and output | The twelve of the subtractive synth's chain; EQ on, low gain, mid frequency, mid gain, high gain; master gain | 18 |

Only a smoothed parameter keeps a smoother: choices, toggles, counts,
envelope points and steps are read when they change. New `ParamGroup`
values are appended for the groups above. `SynthEvent` gains no kind;
`WavetableEvents` holds the factories (`Set`, `Ramp`, `Voice`), as
`ResonatorEvents` does.

### 5.9 The host (M10)

```mermaid
classDiagram
    class SynthGeneratorBase {
        <<abstract>>
        clock, rings, StreamFrame, report, monitor reads, patch interface
    }
    class NoteSynthGeneratorBase {
        <<abstract>>
        +NoteOn(At), NoteOff(At), AllNotesOff
        +SetNoteExpression
        +SetVoiceParameter(At), StreamVoiceParameter (destination index)
        +SetBend, SetModWheel, SetPerformanceGain
        +ReadVoices
        held notes across a reset, SynthStreams
        event NoteStarted, NoteEnded
    }
    class SubtractiveSynthGenerator
    class WavetableSynthGenerator {
        WavetableSet tables
        SynthPatch initialPatch
        +SetParameter, StreamParameter, SetParameterAt
        bank of 16 table descriptors
    }
    class ResonatorGenerator
    SynthGeneratorBase <|-- NoteSynthGeneratorBase
    SynthGeneratorBase <|-- ResonatorGenerator
    NoteSynthGeneratorBase <|-- SubtractiveSynthGenerator
    NoteSynthGeneratorBase <|-- WavetableSynthGenerator
```

- **First, alone: `NoteSynthGeneratorBase`.** Everything about notes
  that is not about one instrument's parameters moves from
  `SubtractiveSynthGenerator` into a base between it and
  `SynthGeneratorBase`: notes and their identifiers, expressions,
  per-voice parameters and streams by destination index
  (`SynthStreams` takes the destination count), bend, the mod wheel and
  the gain a MIDI controller may set, the table of held notes and their
  resend after a reset, `ReadVoices`, `NoteStarted` and `NoteEnded`.
  The subtractive generator keeps its public API (its typed methods
  call the base) and its serialized fields. `KeyboardSynthInput`,
  `SequenceSynthInput`, `SynthState`, `SynthKeyboardInput`,
  `SynthTouchSurface` and the MIDI package then take a
  `NoteSynthGeneratorBase`; a serialized reference to a subtractive
  generator still resolves, since the field's type is its base. **The
  check, before anything is added: every sound test and every scene
  test passes with no test changed** (rule 3), and the scenes are not
  rebuilt.
- **Then `WavetableSynthGenerator`**, with `WavetableControl` and
  `WavetableRealtime` on the shared cores, the monitor's note section
  shared with the subtractive synth (the slots are the same shape), the
  bank of §5.2, the patch interface, the limiter on.
- **The text-focus fix** ([Backlog](Backlog.md) §7):
  `KeyboardSynthInput` plays nothing while a text field of any panel
  has the keyboard focus.
- Checks as phase 4's M13: live equal to offline for a sequence of
  notes, expressions, streams and parameter moves on both input paths;
  no allocation on the audio thread; the safety stage (a poisoned
  instance resets); held notes continue across a reset; each input
  plays the new instrument; a table chosen while notes sound changes
  with no click larger than the tables' own difference (a crossfade
  over one control block between the old and the new read).

### 5.10 Patches, descriptors and bounces (M11, M14)

- **The patch.** `instrument` is `"Wavetable"`. Two optional fields are
  added to `SynthPatch`, absent from every earlier file, so those load
  as before: `texts`, a list of (id, text) holding `Osc1Table` to
  `Osc3Table` (a table's name, resolved against the generator's
  `WavetableSet`; an unknown name gives the first table and a warning)
  and `Macro1Name` to `Macro8Name`; and `tags`, a list of strings
  holding one category and one energy band. The format version does
  not change.
- **The library** lists a generator's patches as before and can filter
  by category; the preset bar gains a category chooser where a library
  has tags. Factory patches for the new instrument are in
  `Assets/Patches/Wavetable`; its user patches in
  `persistentDataPath/WavetablePatches`.
- **Every factory patch is playable in real time**: it routes note X
  and note Y, names at least four macros and routes each of them, and
  each named macro changes at least one descriptor of phrase P5 by more
  than a threshold M11 fixes (a macro that does nothing fails the
  test).
- **Categories and their windows** (D12; starting values, fixed at M11
  on the first eight patches), each measured on the phrase named:

  | Category | Window |
  | --- | --- |
  | Bass | P4: `lowShare` at least 0.5, `attackMs` at most 30; mono or legato |
  | Lead | P1: `attackMs` at most 30, `centroidHz` at least 1000; note X bends pitch |
  | Pad | P2: `attackMs` at least 150, `releaseMs` at least 500, `width` above -12 dB |
  | Pluck | P3: `attackMs` at most 15; each note 12 dB under its peak 500 ms after it, held or not |
  | Motion | P1: `motion` at least 0.4 octave, from a step modulator or a looping envelope |
  | Drone | P1 held for 20 s: the centroid still moving in the last five seconds, slower than 0.5 Hz |
  | Percussion | P3: every note 40 dB down within 600 ms |
  | Effect | Free; health and level only |

- **Energy bands**, on P1: **Calm** (`roughness` under a low threshold,
  `centroidHz` at most 1500), **Charged** (`roughness` over a high
  threshold, or `centroidHz` at least 3000), **Flowing** between. At
  least eight patches in each band among the 32.
- **Level.** At its stored master gain a patch's held RMS on its
  category's phrase is between -30 and -20 dBFS, its peak at most
  -6 dBFS, and on P5 at most -3 dBFS with the limiter never engaged.
- **Distinct.** On a vector of normalised descriptors (centroid in
  octaves, attack and release in log time, motion, width, roughness)
  no two of the 32 are nearer than a distance fixed at M11. It is a
  proxy: it finds two patches that measure alike, not two that sound
  alike.
- **Audition.** The preset bar gains an **Audition** button that plays
  the category's phrase on the current patch through
  `SequenceSynthInput`. A menu item, **Sonosthesia > Sound > Bounce
  Factory Patches**, renders every factory patch of the three
  instruments on its phrases offline and writes WAV files to
  `Unity/Builds/Audition/<instrument>/<patch>-<phrase>.wav` (D23),
  with one text file of every descriptor. The resonator's phrases are a
  strike, a two-second scrape at rising speed, and five strikes along
  the body.
- **The other instruments.** Six more resonator patches (among them
  small glass, a long metal tube, a dry wooden block, a low gong, a
  bright chime and a dull stone) and six more subtractive patches (a
  sub bass, a soft keys patch, a wide pad, a sync-like lead from
  oscillator 2's pitch, a resonant sweep, a noise wash), under the
  health and level windows and the audition; the wheel-vibrato route of
  owner check 3f on one lead.

### 5.11 Controls and the generated panel (M12, M13)

**Three controls** in `Sonosthesia.Sound.UI` (they know no engine), each
a model and an element with tests, each in `ControlGallery`:

- **`WavetableView`**: given a table's frames (floats, set from
  outside) and a position, draws the current cycle in front of a faded
  stack of frames, and a marker of the position. Dragging it sets the
  position.
- **`BreakpointEditor`**: draws up to eight points and their curved
  segments on a time axis that scales to the envelope; a point drags in
  time and level, a segment's middle drags its curve, a double tap adds
  or removes a point, and markers set the sustain point and the loop. A
  line shows where a held note is, when a level is supplied from
  outside.
- **`StepEditor`**: up to sixteen bars from -1 to 1; a drag paints
  across bars; a marker shows the step playing.

**The generated panel** (`Sonosthesia.Sound.UI.Synth`):

- `ParamPanelBuilder` builds the element tree of a page from a list of
  sections, each naming parameters: a knob for a continuous parameter, a
  choice or a drop-down by the number of choices, a toggle, a slider
  for a bipolar amount in a table row, with the label, unit and taper
  of `ParamInfo`, bound through `ParamControlBinder`. It knows no
  instrument.
- `WavetablePanelLayout` is the list for this instrument: pages
  **Oscillators** (three columns with a `WavetableView` each, the
  modulation oscillator, noise, feedback), **Filters** (two filters,
  routing, inserts), **Envelopes** (four `BreakpointEditor`s, one
  shown large), **Modulators** (four, each LFO controls or a
  `StepEditor`), **Routes** (sixteen rows, as the subtractive synth's
  slot table), **Effects**, **Voice**. A header holds the preset bar
  and the scene buttons; a strip of the eight macros, with their names
  from the patch, stays above the keyboard on every page.
- A stored parameter the layout does not name lands in a last section,
  **Other**, and a test asserts that every stored parameter is bound
  exactly once and that **Other** is empty.
- **Proof of reuse**: a test builds a panel for `ResonatorParameters`
  from a three-line layout and finds all twelve bound. The resonator's
  own panel is not replaced.
- **On the phone** (`SynthLayoutChooser`): a band (menu, Scenes, the
  preset walker, lamps, meter), the macro strip, as many 9 mm keys as
  fit, and the pages in the settings overlay, one section a row,
  scrolling.
- **The Inspector** of `WavetableSynthGenerator` shows the same pages,
  as the subtractive synth's does.

**`WavetablePlay.unity`**: the instrument with its panel, the on-screen
keys, the computer keyboard and MIDI, built by its builder, with a
scene test and the layout checks of phase 2 (1920 × 1080, 1280 × 720)
and phase 3 (three phone sizes, every target at least 9 mm).

### 5.12 The touch surface (M15)

`TouchInstrumentSwitch` gains **Wavetable** (D22).
`WavetableTouchSurface` maps a touch as `SynthTouchSurface` does, on
the new instrument's destinations: x to `Pitch` (snapped at the start,
then continuous) and to `Pan`; y to `Position`; speed to `Level`;
pressure, where the device reports one, to note Y. The pad draws a
`WavetableView`'s cycle behind each mark from the voice's published
`position`, so a finger sees the wave it is on. The band shows the
macro strip in place of the preset name when there is room.

### 5.13 The environment kit (M16)

Scene scripts in `Assets/Scenes/Sound/Demos` (`Sonosthesia.Sound.Demos`),
used by the three environments:

```mermaid
flowchart LR
    PH["Bodies, joints, forces,<br/>charges (FixedUpdate)"] --> DR["Drivers (Update):<br/>per-voice streams, timed strikes"]
    DIR["EnvironmentDirector:<br/>mood, energy"] --> PH
    DIR -- "macros, patches" --> EM
    DR --> EM["SoundEmitter x N:<br/>a generator on a positioned AudioSource"]
    EM --> SP["Unity: distance, panning"] --> L["Listener on the camera rig"]
    EM -- "voice state, peaks, bands, events" --> VIS["Visuals: scale, glow, flashes"]
```

- **`SoundEmitter`**: a generator (any `SynthGeneratorBase`) on a
  positioned source. It sets the `AudioSource` (D17) or, under the
  fallback of §5.1, streams its own gain and balance; the rest of a
  scene does not know which. It exposes the generator's peak for the
  visuals.
- **`ListenerRig`** (D18): the camera and the `AudioListener` on a slow
  closed path; a drag (mouse or one finger) looks; W, A, S, D or a
  second finger moves; after ten idle seconds it eases back to the
  path.
- **`EnvironmentDirector`**: the scene's **moods** and its **energy**.
  A mood is a name, a patch per emitter role, the physics values and
  the mapping ranges, a scale (a root and a set of pitches) and a
  palette. Moods are data the builder writes from a table in code.
  Changing mood applies the patches (`ApplyPatch`, so sounding notes
  carry on) and eases the physics values over two seconds. **Energy**
  is one value from 0 to 1 that the director maps onto each mood's
  physics ranges and onto the first macros of its patches, streamed
  every frame; left alone it breathes slowly around its setting.
- **The band** (`EnvironmentBand.uxml`, desktop and compact, chosen by
  `SynthLayoutChooser`): Scenes, the mood walker, the energy slider, a
  meter of the loudest emitter and a lamp per emitter. `VoiceSwarm` and
  `ScrapeTable` take the same band's frame with their own content
  (Backlog item 28), and `backOpens` is cleared in their builders.
- **Timing.** Physics events are stamped from their physics step and
  sent from `Update`, as `ScrapeTable` does (Design §9.4). Streams are
  sent once a frame from `Update`.
- **The resonator's periodic bound** ([Backlog](Backlog.md) §7): before
  any environment strikes a resonator, measure its worst peak under
  strikes repeated at each of its first eight modes' periods for ten
  seconds, at the extremes of rule 8 of phase 4. If the peak passes
  full scale without the limiter, lower the strike drive as the decay
  time rises, in the scene's mapping (not in the engine: rule 3), and
  record the factor.
- **Visuals** are plain URP: primitives, emissive materials, fog, bloom
  from a volume, trails, line renderers, particles. No mesh is
  generated and no other section's shader is used. A shader of Sound's
  own is written only if no built-in one can do the job, within half a
  session.
- **Tests** share a helper: a scene opens with no error; every emitter
  reports audio blocks; one emitter of each instrument has its live
  capture equal to the offline render of its recorded events over ten
  seconds; no event is late; the scene's audio cost is inside D14's
  budget in the Windows player.

### 5.14 The environments (M17 to M19)

Each is a scene of `Assets/Scenes/Sound`, built by its builder, with
three moods, an energy control and something to touch. The counts are
starting values, bounded by spike 1. Mappings are fields; what they are
set to is the owner's to tune (§7).

**`Drift`: soothing.** A still pool at night.

- **Lanterns.** Five buoyant bodies on a water plane that swells
  slowly (a height from three slow sines; buoyancy and a weak current
  as forces on rigid bodies with heavy drag). Each lantern is a
  wavetable emitter holding one long note of the mood's scale, which
  it releases and replaces every twenty to forty seconds. Every frame
  it streams offsets on its own voice: height on the swell to
  `Position`; horizontal speed to `Cutoff` (up to 1.5 octaves); the
  nearness of another lantern to `PhaseAmount` (two lanterns that
  drift together begin to beat); depth in a trough to `Level`.
- **A chime.** Six rods hung in a ring round a clapper, on joints,
  moved by a wind force with gusts. Each rod is a resonator emitter
  (bar shape, twelve modes) tuned to the scale; a rod struck by the
  clapper or a neighbour is a `StrikeAt` at the contact's place along
  the rod, with a strength from the impulse, timed from its physics
  step.
- **Energy** raises the swell and the wind: more movement, more
  strikes, brighter tables. At 0 the chime is nearly still.
- **Touch**: a tap on the water sends a ring that lifts the lanterns it
  passes; a tap on a rod strikes it.
- **Moods**: *Dusk* (warm tables, a wooden chime), *Glass* (airy
  tables, a bright metal chime, long reverb), *Deep* (low drones, a
  sparse dull chime). All three use Calm patches.
- **Back from the sound**: a lantern's glow follows its voice's peak
  and its colour the published `position`; a rod flashes at its
  `Struck` event and its glow follows its modes' levels.

**`Orbits`: flowing.** Bodies round two suns.

- **Bodies.** Eight rigid bodies with no Unity gravity, pulled towards
  two slowly moving attractors by a force computed each physics step.
  Each is a wavetable emitter with one voice. Every frame: the distance
  to the nearer attractor to `Pitch` (nearer is higher; a mood value
  blends between a free glissando and the scale's steps); speed to
  `Position` and `Cutoff`; acceleration at a close pass to `Level` and
  to `Osc1Warp`; the nearness of another body to `PhaseAmount`, with
  the modulation oscillator tuned to the other body's pitch.
- **Impacts.** Two resonator emitters (plate shape) wait; when two
  bodies collide, the next of the two moves to the contact and is
  struck, with a strength from the impulse.
- **Energy** scales the attraction and the bodies' speed: at 0 wide
  slow orbits, at 1 tight ones with frequent close passes.
- **Touch**: a drag moves an attractor across the orbital plane.
- **Moods**: *Tidal* (free glissando, vowel tables, long releases;
  Flowing patches), *Clockwork* (pitches on the scale, plucked tables,
  step modulators synced to one tempo, so the orbits tick; Flowing),
  *Ember* (low growls through the drive filter; Charged).
- **Back from the sound**: a body's trail takes its width from its
  voice's peak and its colour from the published `position`; an impact
  flashes at its `Struck` event.

**`Storm`: electrifying.** A ring of electrodes.

- **Charge and arcs.** Six electrodes gather charge at a rate the
  energy sets. When the difference between two passes a threshold, an
  arc joins them for 0.2 to 2 seconds: a line redrawn every frame with
  a jagged path. A pool of four wavetable emitters plays the arcs, one
  each, placed at the arc's middle: the arc's length to `Pitch`; its
  frame-to-frame jitter to `Position` and `Osc1Warp`; its decaying
  current to `Level`, `Insert1Amount` and `FeedbackAmount`. The note
  starts on the frame of the discharge and ends with the arc.
- **A hum.** One emitter at the centre holds a low drone whose filter
  opens with the total charge, so a discharge is heard coming.
- **Debris.** Twelve steel balls on a floor plate are thrown by each
  discharge (a force at the arc's ends). They strike three hanging
  plates and the floor (four resonator emitters, plate shape) and
  scrape the floor as they roll, as the marbles of `ScrapeTable` do.
- **Energy**: at 0 the hum and a rare small spark; at 1 arcs without
  pause and the plates crashing. Rule 6 holds at 1 by test.
- **Touch**: holding an electrode charges it; letting go discharges it
  to the nearest.
- **Moods**: *Static* (sparse crackle, glassy ticks; Flowing patches),
  *Coil* (arcs tuned to the scale and gated by a step modulator at the
  tempo, so the storm plays a figure; Charged), *Overload* (dense, low
  and driven; Charged).
- **Back from the sound**: an arc's brightness and width follow its
  voice's peak; the electrodes' glow follows the hum's band energies;
  a plate flashes at its `Struck` event.

**Stop rule for each environment.** If a physics element is not
working after one session (a chime that never strikes or never rests,
orbits that fly apart, debris that tunnels), replace it with a scripted
motion that gives the same events and streams, record it, and put the
physical version in the Backlog.

### 5.15 The scene menu and the builds (M20)

`MenuEntries` and `PlayScenePaths` list, in order: `SynthPlay`,
`WavetablePlay`, `TouchSurface`, `VoiceSwarm`, `ScrapeTable`, `Drift`,
`Orbits`, `Storm`. `SynthPlay` stays the first scene of the builds. The
Android and Windows build scripts take the list; `-soundMeasure` still
measures in `SynthPlay`, and gains `-soundScene <name>` to measure in
another, which is how the environments' budgets are read in the player.

## 6. Milestones

Each lists what to build, the machine checks, and the documents to
update. A capture counts as a check only when the agent has opened the
image and states what it shows. A number counts only with its
conditions (rules 7 and 8). "Engine checks" means, for the new
instrument: block-size invariance (host blocks of 37, 64, 256 and 1024)
with the new feature in use, no allocation on the audio thread, live
equal to offline once M10 has built the host, its golden renders under
D13; and for the earlier instruments, rule 3.

### Stage A: ground

#### M0: start of phase

- Check whether an Editor is open on `Unity/` and whose (rule 11).
- Run every sound test assembly; record the counts, the golden hashes,
  the block cost of eight ladder notes at unison 1 and 4 and of the
  resonator, the git commit, whether an Android device is attached, and
  whether the machine is unlocked. Record the other sections' test
  state as found, without acting on it.
- If the machine is unlocked, make phase 3's owed runs (D21, Backlog
  item 22).
- Go through §4.2 against the code and correct §5 and the milestones
  where they no longer fit; list every correction in the log.

**Docs:**
- `Backlog.md`: the first item names this plan as in progress; the
  decision row for §2.2 is there; the entries of §4.3 are gone from
  their bands (moved when this plan was written; check it still holds).
- `Overview.md`: §5 shows phase 5 in progress; §6 points here.
- `Design.md`: the header links this plan; §13.8 holds the owner's
  decisions of 2026-12-17.
- `Unity/AGENTS.md`: the sound row names the phase in progress.

#### M1: the measures and the two spikes

§5.1: `SoundDescriptors` and its checks on known signals; the standard
phrases; the aliasing measure, checked against phase 3's figures; spike
1 (instances); spike 2 (a positioned generator), with its stop rule;
the send point.

Checks: each descriptor within a stated tolerance of its hand value on
each known signal; the aliasing measure within 3 dB of phase 3's on the
subtractive saw at notes 60, 84 and 96; the tables of both spikes, with
their conditions; D14's scene budget and the emitter counts of §5.14
confirmed or corrected; D17 kept, or the fallback chosen and the owner
told.

**Docs:** `Design.md` §10: a subsection for phase 5's measurements,
starting with the spikes; §2.3: the send point; §4 or §7.7: what Unity
does with a positioned generator. `Backlog.md`: the send-point entry of
§7 removed; anything found.

### Stage B: primitives

#### M2: wavetables

§5.2: the builder, the importer and its Editor assembly, the asset, the
store, the sixteen recipes.

Checks: each level of each factory table holds no harmonic above its
limit (under -100 dB) and equals level 0 below it; a WAV recipe
round-trips a known table; the same recipe imports to the same bytes;
`Spectral Noise` is the same for the same seed; the store shares one
copy between two holders and frees it after the last; memory per table
recorded; `HostIndependenceTests` still passes (the builder is in
Engine and uses no audio type).

**Docs:** `Design.md` §2.1 (the Editor assembly, the asset), a new
subsection of §2 for the wavetable instrument, starting with the
tables; §7.6 (built).

#### M3: the wavetable oscillator

§5.3.

Checks: frequency within 0.01 cent at notes 24, 60 and 108; at position
0 of `Basics` the output is a sine with every other component under
-100 dB; the targets of §5.3, table by table, fixed with their
reasoning; Hermite against linear; Z7 within 1 dB of its floor; each
warp at amount 0 equals no warp; cost per sample.

**Docs:** `Design.md`: the oscillator and its warps in the new
subsection; §8.1 (wavetable and warps built); §10 (aliasing table,
cost). `Backlog.md`: any table or warp short of a target.

#### M4: envelopes and modulators

§5.4, with its checks.

**Docs:** `Design.md` §8.3 (built), the new subsection.

#### M5: filters and shapers

§5.5, with its checks.

**Docs:** `Design.md` §8.2, §8.5 (built, with sources read or derived),
§10 (figures).

### Stage C: the instrument

#### M6: the voice

§5.6 and §5.8: `WavetableParam` and its tables (every group declared;
the parameters of later milestones exist and do nothing until their
milestone, since indices are fixed once, by rule), `WavetableSynth`,
the voice's loop with oscillators, noise, balance, two filters, the
amplitude on envelope 4 (the other envelopes' points are stored and
unused until M8), pan, unison, the three modes and glide,
`OfflineRenderer.RenderWavetable`.

Checks: engine checks; a note of `Basics` at position 0 through open
filters equals the oscillator alone times the envelope; `FilterSerial`
at 0 and 1 equal renders made by hand from the primitives;
`FilterMix`; a filter type change clears its state with no non-finite
sample; stealing and the spare slot as the subtractive synth's tests;
mono and legato (envelope restarts or not, the return to a held note);
unison's level rule and position spread; the first golden hashes; the
Plain cost.

**Docs:** `Design.md`: the voice, its diagram and parameters in the new
subsection; §2.2's class diagram.

#### M7: audio-rate modulation, feedback and inserts

§5.6.

Checks: ring modulation of a sine by a sine gives the two sidebands at
the hand value; phase modulation's sidebands against Bessel values at
index 1; position modulation at 0 equals none; filter FM at 0 equals
none, and its cost; feedback at 0 equals none; each insert at each
place, amount 0 equal to none; **the bound** of §5.6, before anything
else of this milestone is called done; aliasing of the Typical
configuration by §5.1, reported; new golden hashes with the reason;
the Typical cost.

**Docs:** `Design.md`: the new subsection; §2.14 (audio-rate
modulation: built, for this instrument); §11 (what aliases, with
numbers). `Backlog.md`: oversampling, if the figures ask for it.

#### M8: the modulation system

§5.7: the four envelopes and modulators per note, the macros, the
sixteen routes with scales, the destinations, per-voice offsets,
expressions, the published `position`.

Checks: one test per destination showing its unit (as phase 4's
`VoiceParameterTests`); a route and an offset on one destination add;
clamps at both ends; a route scaled by a macro; offsets through the
release, zero for the next note, kept for a waiting note; a free
modulator is shared by two notes and a note-triggered one is not; a
synced modulator follows `Tempo`; Z7 to Z10 per voice, plain and
jittered; the cost of sixteen active routes on eight notes; engine
checks; new golden hashes.

**Docs:** `Design.md`: the modulation section of the new subsection,
with the tables; §7.3; §9.2. `Backlog.md`: "more per-voice
destinations" answered for this instrument.

#### M9: effects, cost and the frozen golden

§5.6: the effect chain and the EQ; the three cost figures, in one
session, with a profile of the Plain configuration; the stop rules.

Checks: each effect off equals bypass; the EQ's bands against their
analytic responses; block-size invariance with every effect on; the
three budgets, met or missed with the cause; the earlier instruments'
costs unchanged (rule 3); the golden hashes recorded for the last time
(D13).

**Docs:** `Design.md` §10 (the cost table, **Done when** 3), §3 or the
Overview's §4 if the finding changes ("a wavetable voice costs ...").
`Backlog.md`: lanes or oversampling, if a budget was missed.

### Stage D: host, patches, panel

#### M10: the host

§5.9: the note base, extracted alone and checked; then the generator,
the bank, the inputs on the base, the text-focus fix.

Checks: after the extraction and before anything else, every sound
test and scene test with no test changed; then the checks of §5.9;
`SceneTests` on every earlier scene; the block cost live.

**Docs:** `Design.md` §2.1, §2.2 (the base, the third generator, in
the diagrams), §2.8 (inputs play either note instrument), §13.4.
`Backlog.md` §7: the text-focus entry removed.

#### M11: patches, descriptors and bounces

§5.10: `texts` and `tags`, the library's filter, the Audition button,
the bounce menu item, the descriptor tests as a harness that runs over
every factory patch, and **the first eight patches**, one per category,
written to exercise the harness and to fix the windows, the macro
threshold and the distance.

Checks: every earlier patch file loads as before; a patch with an
unknown table name loads with a warning; a round trip keeps texts and
tags; the eight patches inside their windows as fixed; the bounce
writes its files and the descriptor text; an old subtractive or
resonator patch is still refused by the wrong instrument.

**Docs:** `Design.md` §2.9 (the two fields, the library's filter, the
windows as fixed); `Demos.md` §1 (how to bounce and where the files
are).

#### M12: three controls

§5.11: `WavetableView`, `BreakpointEditor`, `StepEditor`, with model
tests, pointer tests and their place in `ControlGallery`.

Checks: model tests for every gesture; `AssemblyBoundaryTests` still
passes; `SceneTests.ControlGalleryWorks`; captures of the gallery,
opened and described.

**Docs:** `Design.md` §2.7; `Demos.md` §5.

#### M13: the generated panel and `WavetablePlay`

§5.11: `ParamPanelBuilder`, the layout, the binding and panel
components, the macro strip, the phone form, the Inspector, the scene
and its builder.

Checks: every stored parameter bound once and **Other** empty; the
reuse test on the resonator's parameters; a `BreakpointEditor` drag
writes the three parameters of its point, and a patch load moves the
editor; the table chooser lists the set and a choice reaches the
engine; macro names follow the patch; the layout checks at 1920 × 1080,
1280 × 720 and the three phone sizes; `SceneTests.WavetablePlayWorks`,
desktop and compact; the Inspector opens with no error; captures of
each page, opened and described.

**Hand-over note** (checkpoint 1): the instrument can be played. What
to open, the pages, the eight patches, how to bounce, what the machine
could not judge.

**Docs:** `Demos.md`: the scene's row and section, with pictures;
`Design.md` §2.7 (the generated panel, the layout list);
`Backlog.md` §1: the owner's check; item 27 gains a note that the
generated panel is the way to do it.

### Stage E: patches

#### M14: the factory sets

§5.10: the remaining 24 wavetable patches, the six resonator patches
and the six subtractive patches, written from values and from what the
descriptors report, never by ear (rule 7).

Checks: the harness over all 53 factory patches (32, 9 and 12): health,
level, windows, energy bands (eight at least in each), macros, the
distance; the table of every patch with its category, band, macros and
descriptors; the bounces written; every scene whose builder names
factory patches rebuilt and its scene test passed.

**Hand-over note** (checkpoint 2): where the bounces are; the table of
patches; which patches sit nearest a window's edge or nearest each
other; how to mark a patch to keep, change or drop.

**Docs:** `Design.md` §2.9 (the table of patches), §10 (descriptors);
`Demos.md` §3 and the `WavetablePlay` section (the patches, the
categories); `Backlog.md` §1: the audition as an owner check.

### Stage F: real-time control and environments

#### M15: the wavetable instrument on the touch surface

§5.12.

Checks: UI tests with synthetic pointers, as phase 4's M10 and M14: a
touch is a note with the offsets the mapping gives; two touches are
independent; the switch ends the touches of the instrument left;
`SceneTests.TouchSurfaceWorks` on three instruments; the layout at the
desktop and three phone sizes; captures, opened and described.

**Docs:** `Demos.md` §9; `Backlog.md` §1: the owner's check.

#### M16: the environment kit

§5.13: `SoundEmitter`, `ListenerRig`, `EnvironmentDirector`, the band
in both forms and on `VoiceSwarm` and `ScrapeTable`, the test helper,
the resonator's periodic bound.

Checks: an emitter moved round the listener gives the level and balance
spike 2 measured (or the fallback's, by its own arithmetic); a mood
change applies its patches with notes sounding and no non-finite
sample; energy at 0 and 1 gives the mood's range ends on a macro; the
rig returns to its path; the periodic bound, with the factor if one was
needed; the band at the desktop and three phone sizes with every target
at least 9 mm; `VoiceSwarm` and `ScrapeTable` rebuilt, their scene
tests passed, `backOpens` cleared.

**Docs:** `Design.md` §2.8 or a new subsection (the kit), §11 (the
periodic bound, measured); `Demos.md` §8 and §10 (the new band);
`Backlog.md`: item 28 and its decision row removed; the periodic-bound
entry of §7 removed.

#### M17: `Drift`

§5.14, with the kit's tests and: the chime strikes at least once a
minute at energy 0.5 and each strike's frame matches its physics step;
a lantern's `Position` offset follows its height; the scene's cost in
the player; captures at energy 0 and 1 in each mood, opened and
described; the descriptors of thirty seconds of the scene's mix (or of
its emitters' sum, if spike 2 could not capture the mix) per mood, at
energy 0 and 1, against the Calm band.

**Docs:** `Demos.md`: the scene's row and section; `Backlog.md` §1.

#### M18: `Orbits`

§5.14, with the kit's tests and: orbits stay bounded for five minutes
at energy 0 and 1; a body's pitch offset follows its distance, on and
off the scale; an impact moves an emitter and strikes it on the right
frame; a dragged attractor moves the orbits; cost; captures;
descriptors per mood.

**Docs:** as M17.

#### M19: `Storm`

§5.14, with the kit's tests and: an arc's note starts on the frame of
its discharge and ends with it; four arcs at once use the four
emitters and a fifth waits; debris strikes are timed from their steps;
**rule 6 at energy 1 in every mood**: five minutes with no non-finite
sample, the limiter's reduction and the time it acted reported; cost;
captures; descriptors per mood against the Charged band.

**Hand-over note** (checkpoint 3): the three environments: what to
open, what to touch, the moods, the energy control, what the machine
could not judge.

**Docs:** as M17; `Design.md` §9 (physics as a source: what the three
scenes showed); `Overview.md` §2.3 if the finding changes.

### Stage G: the builds and the close

#### M20: the scene menu and the builds

§5.15.

Checks: `SceneMenuSwitches` round all eight scenes; the Windows player
built, measured in `SynthPlay` and in each environment
(`-soundScene`), sixty seconds each, no late event, the budgets of
D14; the APK built, its size and build time recorded; `adb devices`:
if a device is attached, install, start, read `adb logcat` for errors,
and say so; if not, say it was not run. The builds' reserialised
settings files are discarded, as before.

**Hand-over note** (checkpoint 4): how to install, the menu, what to
try in each scene with several fingers.

**Docs:** `Demos.md` §2 (the list, the menu's order), §3 (what the
builds hold, `-soundScene`); `Design.md` §2.12; `Backlog.md` §1: the
phone checks.

#### M21: phase report and close-out

Write the phase summary at the top of §9: what was built, each **Done
when** criterion with its numbers, each owner check and its state,
deviations, and what phase 6 should reconsider (among them: what the
ABSYNTH-like instrument can take as it is; whether its semi-modular
patch needs a DSP graph or fixed slots; oversampling and lanes for the
new voice; a reverb shared by an environment's emitters; the bridges
to Control Channels and Control Signals, which the owner left out of
this phase).

**Docs** (the repository's `AGENTS.md`, rule 3, in the same change):
- move this plan to `Done/`, keeping its name; fix every link to it
  (search the repository for `Phase5-WavetableInstrumentAndEnvironments`);
- `Design.md`: read it through against the code; the status line, the
  opening of §2 (three instruments), the test counts, §13.4;
- `Demos.md`: every scene checked and the status line dated; whether
  the APK was run on a device;
- `Backlog.md`: the first item (this plan) removed; what the phase left
  open, deferred or unverified added in its band with source "P5"; the
  MASSIVE table of §6 replaced by what is left of it; the owner checks
  of §7 still open;
- `Overview.md`: the phase table, §2 (the third instrument, the
  environments), §4 (findings on the wavetable voice's cost and on
  positioned instances), §6;
- `Unity/AGENTS.md`: the sound row.

## 7. Checks only the owner can make

List these in the log as open until the owner reports. Do not mark one
as passed on the owner's behalf. At each milestone that names one, add
it to `Backlog.md` §1.

Nobody has listened to anything of phases 1 to 4. This phase writes 44
patches and three sound worlds on the same footing: descriptors can
say a patch is level, bounded, bright or slow, not that it is good.
The checks of phases 2 to 4 in `Backlog.md` §1 stay open alongside
these; checks 3a (the factory patches), 4a (`VoiceSwarm`) and 4c (the
resonator's patches) would tell the most before M14 writes more.

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D24 (§2.2) |
| M1 | If the fallback of §5.1 was chosen: accept it, or say how Unity's spatialisation should be reached |
| M13 | Play `WavetablePlay`: the pages, the three new controls, the macro strip; whether the generated layout is usable; sweep a table's position and each warp by hand and **listen for aliasing and stepping**; the phone form after M20 |
| M14 | **Listen to the bounces** (`Unity/Builds/Audition`), or walk the patches with **Audition**: for each, keep, change or drop; whether each category and energy band is what its name says; the level between patches; what ground is missing |
| M15 | The wavetable instrument on the touch surface: whether height as table position reads well; fingers on the phone after M20 |
| M17 to M19 | Each environment, volume low first: whether it is what its name says, from energy 0 to 1; whether the sources are heard where they are seen as the camera moves; the mappings' ranges; the moods; what to touch; whether `Storm` at full energy is too much |
| M20 | Install the APK; the menu of eight scenes; whether the environments hold their frame rate and their sound on the phone |
| Any | Confirm or refuse each Android-only shortcut the agent proposes (rule 12) |

## 8. Working method and hand-over

As phase 4 §8, with these changes.

- **Starting.** Read §9 for the first milestone not marked done. Follow
  rule 11 before touching an Editor.
- **Order.** Milestones run in order, except: M12 (the controls) may be
  built at any point after M0; M4 and M5 in either order; M15 at any
  point after M13; the three environments in any order after M16, with
  `Drift` first if nothing decides otherwise (it is the simplest). M10's
  extraction is done, tested and recorded before the new generator is
  written.
- **Checkpoints** (D20). At M13, M14, M19 and M20, write the hand-over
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

State at hand-over (2026-12-17): nothing of phase 5 is built. Phase 4
is finished and committed (`e446ece`); `dev` is at `658e54d`. This plan
was written against that commit from the four documents and the code;
no test was run and no Editor was checked. The owner answered the
questions of §2.1 on 2026-12-17; the defaults of §2.2 are not
confirmed. The facts about the architecture of MASSIVE in
[Backlog](Backlog.md) §6, on which §5.6 and §5.7 rest, are from memory
and may be checked against its manual (rule 2). What Unity does with a
generator on a positioned `AudioSource`, and what many instances cost,
are not known: M1 finds out before any scene depends on them.

On the same day, when this plan was written: `Backlog.md` (this plan
named first in §3, a decision row for §2.2, the entries of §4.3 moved
out of their bands), `Overview.md` (the documents table, §5 and §6),
`Design.md` (the header, §13.8) and `Unity/AGENTS.md` (the sound row)
were updated to show phase 5 as planned. M0 changes "planned" to "in
progress".
