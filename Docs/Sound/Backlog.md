# Sound Synthesis - Backlog

Candidate work for the Sound section, highest priority first. When an
item is taken up it moves into a phase plan and leaves this file; when a
phase finishes, what it left open is added here.

The order was proposed when the documents were restructured on
2026-12-13, from the phase 1 log, the phase 2 plan and the research. The
owner has not reviewed it: reorder freely.

Sources: "P1" is the [phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md),
"P2" the [phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md),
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

Everything built so far was verified by machine. Nobody has listened to
it or played it. On 2026-12-13 the owner asked for phase 2 to go on
through its stages without stopping at the play checkpoints, so these
checks no longer block the work; what they find may still change it.
There is no touch screen on the development PC: touch is checked on an
Android device (owner, 2026-12-13).

### Play checkpoint 1 (phase 2, stage A)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 1 | **Play `SynthPlay.unity`** with the mouse, a touch screen, the computer keyboard and a MIDI keyboard | Knob feel; the envelope handles; the wheels; whether the knobs follow MIDI controllers and the keys light for MIDI notes; whether the scope, the meter and the lamps are useful with real sound; readability at 720p. On a touch screen: several fingers, and the same key twice | P2 §11, hand-over |
| 2 | **Play `SynthWorldSpace.unity`** with the mouse | That the panels can be operated; whether the text can be read | P2 §11, hand-over |
| 3 | **Use the Inspector** in Edit Mode and while playing | That it follows live values; one undo step per knob drag (not measured) | P2 §11, M8 |

### Play checkpoint 2 (phase 2, stage B)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3a | **Presets in `SynthPlay.unity`**: walk them, save, save as, revert, while notes sound | That switching while playing is smooth; that saved patches come back. **Judge the five factory patches**: they were written from parameter values, not by ear | P2 §11, M9 |

### Play checkpoint 3 (phase 2, stage C)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3b | **Effects in `SynthPlay.unity`**: listen to each one; sweep its knobs while a chord sounds; tick and untick it while notes sound | That the chorus widens without obvious pitch wobble at the default depth; that delay time changes are acceptable while repeats sound (the time is smoothed over 50 ms, so a sweep bends the pitch of the repeats); that the reverb has no metallic ring at short decays and that damping darkens it; that switching on and off is click-free; whether the default mixes and ranges are musical. Turn the volume down first: delay feedback at 95 % with the reverb on is loud | P2 §11, M11 |
| 3c | **Stereo**: listen on headphones | That chorus and reverb are wide and that a dry patch sits in the centre | P2 §11, M10 |

### Play checkpoint 4 (phase 2, stage D)

The touch checks need the Android APK (check 3h); with a mouse, one
note's drag can be tried in the Editor.

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3d | **Touch Lead in `SynthPlay.unity`**: hold a key and drag it; on a touch screen, two fingers on two keys dragged apart, and two fingers on one key dragged apart | That a sideways drag bends the note smoothly and an upward one opens the filter; that each finger moves only its own note; whether an octave's width for 12 semitones and the keyboard's height for ±1 feel right; whether the 20 ms smoothing is heard as lag | P2 §8, M13 |
| 3e | **The Modulation page**: build routes in the table while a chord sounds (LFO 2 to pan, a macro to cutoff, velocity to level) | That the lists are usable (by touch too), that the amount readout in the destination's unit helps; that route changes while playing are smooth (source and destination change at once, the amount glides over 10 ms); the page tabs | P2 §8, M13 |
| 3f | **The mod wheel**: it no longer adds vibrato (phase 1) | Whether a mod wheel that does nothing until a slot routes it is acceptable, or whether the factory patches should route it | P2 §7.8 |

### Play checkpoint 5 (phase 2, stage E)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3g | **Unison in `SynthPlay.unity`**: Pulse Lead or a saw patch at 2, 3 and 4 voices; sweep Detune and Spread while a chord sounds | That the stack is thicker and wider without a level jump against one voice (the 1 / √n rule is measured on sines, not judged on saws); whether 0 to 50 cents is a useful detune range and 12 cents a good default; that detune and spread sweeps are smooth; that a count fixed at note start (a change applies from the next note) is acceptable | P2 §8, M14 |

### Android (phase 2, stage F)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3h | **Install and play the APK** on an Android device ([Demos](Demos.md) §3, "On an Android device"); name the device | That it installs, starts and makes sound at all (the scriptable audio pipeline on Android is untried); clicks or drop-outs; how many fingers give notes at once and whether two on one key give two; the checks 1 and 3d to 3e by touch; whether the layout and text are usable at the device's size (on a phone a knob is about 3 mm) | P2 §11, M15 |

### Listening (phase 1)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4 | Listen to `Probe.unity` for a minute | A steady tone with no clicks or drop-outs | P1 §8, M2 |
| 5 | Listen to `SubtractiveSynth.unity` and play over it | No clicks on note starts, ends and steals; cutoff and resonance sweeps with no zipper noise and no blow-up | P1 §8, M10 |
| 6 | Play from a MIDI keyboard: notes, bend, mod wheel | Whether the latency (22 to 39 ms before the output path) is acceptable by feel | P1 §8, M11 |
| 7 | Listen to high saw notes with the filter open | Audible aliasing above note 72 | P1 §8, M12 |
| 8 | Judge the ladder's level as resonance rises | Whether it needs gain compensation | P1 §10, M9 |
| 9 | Measure total latency with a loopback recording at 256, 128 and 64 frames | The output path has never been measured | P1 §8, M4 |
| 10 | Change the default output device during playback | That sound continues on the new device | P1 §8, M4 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| Confirm the defaults of the phase 2 plan | The interface before engine work, presets as JSON, a flat dark theme, knobs moved by a vertical drag: proposed by the planner and not objected to | P2 §2 |
| Target platforms and their order | Windows desktop first is assumed, standalone VR second. On 2026-12-13 the owner installed the Android module and named Android the main track for testing multitouch; an APK builds (phase 2, M15); which device is not yet named | Design §13.2 |
| The frame-rate policy | The control part runs once per rendered frame, so the frame period adds to control latency. Nothing is fixed | Design §4.8 |
| Whether to reopen the Control Signals bridge | Deferred on 2026-12-11. Reopening touches the rule to leave `ReactiveGeometry` alone | Design §9.3, §13.2 |
| What to do with `SampleScene.unity` | The unused template scene, and the only scene in the Build Settings | [Demos](Demos.md) |

## 3. P1: in progress and next

| # | Item | Note | From |
| --- | --- | --- | --- |
| 1 | **Android as a platform**, after the owner's first run (check 3h): whether the scriptable pipeline and the Enhanced foundation run, the buffer size and output latency Android grants, voice cost on the device's CPU, and what touch shows. Then a layout for phones if the owner wants one | Android is the owner's track for touch. Nothing about it is measured: the APK builds and has not been run | P2 §11, M15; Design §2.12 |
| 2 | **Builders for the demo scenes.** The five scenes were made by scripts run from a scratch folder that was not kept. Commit builders as menu items, as the other sections do, so a scene can be regenerated after a change | Without them the scenes rot quietly: no test opens them either | [Demos](Demos.md) |
| 3 | **Scene tests**: open each scene, enter Play Mode, check that it draws and that the synth reports blocks | The 410 existing tests cover the code, not the scenes | [Demos](Demos.md) §9 |

## 4. P2: soon

What phase 1 measured and missed. Phase 2 deliberately left these, by
the owner's choice to play first.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 4 | **Input latency.** Test the direct queue: a MIDI driver callback writing into a native single-producer, single-consumer ring that the real-time struct reads, skipping the main thread and the pipe. Stamp input when it arrives, not when it is polled. Revisit the margin of 1056 frames: live notes arrived as little as 32 frames early | The target is 20 ms to sound with under 3 ms of jitter; today 22 to 39 ms before the output path. Unity advises against crossing threads outside the pipe, so safety is part of the question | P1 §10; Design §7.4 |
| 5 | **Late events after main-thread stalls.** A thirty-minute run had 108 and 1276 late events after stalls of up to 737 ms; an unfocused windowed Editor gives late events within seconds. Find the cause of the stalls | `ThirtyMinuteSequenceRun` asserts no late events and fails; it is explicit | P1 §10, M12; P2 §11, M2 |
| 6 | **Aliasing in the top octaves.** -58 dB at note 84 and about -53 dB above, against a target of -60 dB. Options: a higher-order BLEP, minBLEP, oversampling | | P1 §10, M12 |
| 7 | **Voice cost.** The ladder costs five times the state variable filter, and voices are scalar. Lay voices out in SIMD groups of four | Matters most on a standalone headset. Unison multiplies it: eight ladder notes at four unison voices run at 9.2 × real time offline (stage E) | P1 §10; Design §7.2 |
| 8 | **Measure outside the headless Editor**: a windowed Editor under load, a player build, a Quest | Every number on record is from one configuration | P1 §10 |
| 9 | **A limiter on the output.** The safety stage is a clamp | Effects with feedback now exist (stage C). The reverb alone peaked at 1.37 with a full-scale input; how loud a 95 % delay into a 10 s reverb gets with several notes was not measured | Design §12 |
| 10 | **A spare voice slot for steals**, so a note at full polyphony does not wait 5 ms for the fade | | P1 §10 |
| 11 | **MIDI hot-plug.** Ports are opened at enable only | | P1 §10 |
| 12 | **Notes held across an audio configuration reset** are lost | | P1 §10, M10 |
| 13 | **Why MSVC beats Burst by 2.13 on the delay network**, when clang is at 1.11 | Accepted, not explained. The reverb of stage C is that network; with all three effects on, eight ladder voices ran at 24 × real time at stage C and 21 × at stage D (not separated from run-to-run variation) | P1 §10, M7 |
| 14 | **A second source per slot** that scales the first (the mod wheel scaling LFO 1 on pitch is classic vibrato), and audio-rate destinations | The research's matrix (Design §7.3) had both; stage D built neither. Without the first, the mod wheel cannot bring in vibrato as it did in phase 1 | Design §2.11, §7.3 |

## 5. P3: later

Each is a phase of its own. The first three were proofs of concept 3 to
5 in the original research.

### Fine-grained control

Does the engine deliver control that MIDI cannot? Phase 2, stage D
built two per-note expressions and the matrix. What remains:

- per-voice parameters and continuous streams in the engine's API, used
  from a script-driven source and a pointer or an XR hand shaping
  several voices at once;
- one instrument with no note model, for example a bowed or scraped
  resonator whose excitation follows hand speed;
- the synth's state (voice levels, envelope stages) published to the
  scene.

Done when: at least three parameters under continuous per-voice control
on several voices at once; no zipper noise at 60 Hz control; events with
time offsets land on the intended sample offline.

### A wavetable instrument

Can the engine carry a modern wavetable architecture? Wavetable import
with mip levels, a morph position and warp modes; three wavetable
oscillators and a modulation oscillator (ring, phase and position
modulation); two filters with a serial-to-parallel blend; a feedback
path; breakpoint envelopes with loop points.

Done when: sweeps are free of audible aliasing and stepping; a set of
self-made patches covers bass, lead, pad and motion sounds; there is a
CPU figure per voice.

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
  shaper with anti-aliasing, a compressor, a plate reverb beside the
  FDN.
- An effect host: any effect primitive as an `IAudioEffect` component
  beside an `AudioSource` (possible since Unity 6.7).
- A root output host, for a global effect bus and for rendering voices
  on several cores.
- Multi-stage breakpoint envelopes; mono and legato modes; more
  filters, noise colours and interpolators from the catalogue
  (Design §8).

### The Control Signals bridge

Deferred by the owner. The design is in Design §9.3: a slot target that
sets parameters and fires timed events, and a source that publishes the
synth's state. It needs a decision on how two Unity projects on
different Unity versions share the signals package.

## 6. P4: ideas

### Instruments modelled on known synthesizers

"Modelled" means reproducing an architecture and its sonic range with
original code, original wavetables and original presets. Product names
stay out of shipped code, assets and interfaces. The summaries are from
memory of the products' manuals and are to be checked against them when
a study is planned.

**MASSIVE (Native Instruments, 2007)**, after the wavetable instrument:

| Block | What the engine needs |
| --- | --- |
| Three wavetable oscillators with position and an intensity control whose meaning depends on a mode (spectrum, bend, formant) | A wavetable oscillator with warp modes |
| A modulation oscillator: ring, phase and position modulation, filter FM | Audio-rate modulation destinations |
| A noise source and a feedback path from after the filters | Noise primitives; feedback per sample or per block |
| Two multi-mode filters with a serial-to-parallel blend, including comb and aggressive nonlinear types | Dual filter routing; ladder, comb and nonlinear filters |
| Two insert effects whose place in the signal path can be chosen | Flexible routing points |
| Two master effects and an EQ | An effect chain |
| Four envelopes; four slots that are LFO, pattern or step modulators | Breakpoint envelopes, step sequencers |
| Eight macro controls; drag-and-drop routing with a sidechain modulator | A modulation matrix with a scaling source |

**ABSYNTH (Native Instruments, from 2000)**, after the graph-defined
instrument:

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

| Item | From |
| --- | --- |
| The comment on `SynthStamp` says Stopwatch ticks; the code uses `ProfilerUnsafeUtility.Timestamp` | Code |
| `KeyboardSynthInput` plays notes while a text field has focus (typing a patch name in Save as) | P2 §11, M9 |
| `MonitoredSequenceAllocatesNothingOnTheAudioThread` does not assert that no event was late | P2 §11, M6 |
| `LiveSequenceEqualsOfflineRender` failed once in a full run, with 6 late events | P2 §11, M6 |
| The keyboard row of the panel has no maximum height | P2 §11, M7 |
| Run-time text stopped drawing after a long Editor session; a restart fixed it | P2 §11, M8 |
| The up event of the second touch was reported at the first touch's position, in the touch probe | P2 §11, M1 |
| `Native/build.bat` hard-codes the path of Visual Studio 2026 Community | Code |
| The golden hashes are tied to this machine and Burst 2.0.0; on a mismatch after an upgrade, re-record them from commit `ebb8bdf` before suspecting the engine | P2 §11, M10 |
| Measurement logs in tests print numbers in the machine's culture (decimal commas); the UI formats invariantly | P2 §11, M10 |
| A patch applied at an instance's first frame glides from the defaults over the smoothing time instead of starting at its values | P2 §11, M11 |
| The output device's period was never read | P1 §10, M4 |
| The phase 2 plan, §7.2, says `SetParameter` writes the patch only outside Play Mode; it writes in both | P2 §11, M2 |
| A slot whose destination is `None` shows its amount as a bare number (`0.00`); it could show a dash | P2 §11, M13 |
| The live tests read a stereo capture that is still recording; `LiveSynth.ReadStereo` now reads both channels at one length (a race made the M13 test fail once) | P2 §11, M13 |
| The player build reports CS9084 for `FdnReverb.cs` lines 69 to 87 (a struct member returns `this` by reference) | P2 §11, M15 |
| An Android build leaves Unity's reserialised URP, graphics, volume and multiplayer settings and the input actions asset among the preloaded assets, and writes `ProjectSettings/Packages/com.unity.dedicated-server`; discarded by hand after M15 | P2 §11, M15 |
| The Inspector's Modulation page and Unison section, and an open dropdown list, have not been seen on screen | P2 §11, M13, M14 |
