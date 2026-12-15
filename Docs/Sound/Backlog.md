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
"P3" the [phase 3 plan](Phase3-LatencyRobustnessAndPhoneLayout.md)
and its log, "P4" the [phase 4 plan](Phase4-FineGrainedControl.md),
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
Android device (owner, 2026-12-13). Android is a development aid for
that, not a target: MIDI is not expected on it (owner, 2026-12-14).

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
| 3h | **Install and play the APK** on an Android device ([Demos](Demos.md) §3, "On an Android device"); name the device | That it installs, starts and makes sound at all (the scriptable audio pipeline on Android is untried); clicks or drop-outs; how many fingers give notes at once and whether two on one key give two; the checks 1 and 3d to 3e by touch. On a tablet: whether the full panel and its text are usable at the device's size. On a phone the layout is check 3i | P2 §11, M15 |

### The phone (phase 3, stage B)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3i | **Play the phone layout** on an Android phone in landscape ([Demos](Demos.md) §3, "On an Android device"); name the phone | That the phone layout is chosen, not the full panel (it relies on the phone reporting its DPI); whether 9 mm keys and targets are convenient, and whether sixteen keys (two octaves and a bit) are enough; the band: patch walking, the octave buttons and the range, the status mark and what the Status tab says about the buffer; opening and closing the settings while a chord is held (notes keep sounding); each tab by touch, including the envelope handles, the Modulation lists and Save as with the on-screen keyboard; that the Back key closes the settings (Back is read as Escape and was not tried on a device) | P3, M5 |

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
| Confirm the defaults of the phase 3 plan | D1 to D12 in its §2.2: how the phone layout is chosen, the band, the 9 mm minimum key, the settings tabs, the direct queue, MIDI on its own thread, the limiter, smooth modulation, the scale source, golden renders, checkpoints, the measurement harness. D3 and D6 were already adjusted by the owner on 2026-12-14 | [Phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) §2.2 |
| Confirm the defaults of the phase 4 plan | D1 to D18 in its §2.2: when it starts, the ramp of a stream, what "on the intended sample" means for a parameter, the units of the per-voice offsets, the zipper measure, the state published, the resonator's shape and host, the touch surface's mapping, the scene menu. The owner's own decisions of 2026-12-15 are in its §2.1 | [Phase 4](Phase4-FineGrainedControl.md) §2.2 |
| Target platforms and their order | Windows desktop first is assumed, standalone VR second. Android is settled (owner, 2026-12-14): a development aid for testing multitouch without a multitouch screen, with no MIDI; Android-only issues may be worked around after the owner confirms. Still open: desktop against VR, and which phone | Design §13.2 |
| The frame-rate policy | The control part runs once per rendered frame, so the frame period adds to control latency. Nothing is fixed | Design §4.8 |
| Whether to reopen the Control Signals bridge | Deferred on 2026-12-11. Reopening touches the rule that sound work leaves the other sections' packages alone. Since 2026-12-15 both are in the one Unity project, so the bridge no longer needs a change of project | Design §9.3, §13.2 |
| What to do with `SampleScene.unity` | The unused template scene, and the only scene in the Build Settings | [Demos](Demos.md) |
| Keep the display on during long unattended tests | Proposal. On an unattended machine Windows turns the display off after 15 minutes, and the Editor then stalls for up to 0.85 s every 20 to 40 s; with the display kept on (`EditorProcessQoS.KeepDisplayOn`, a request of the process only) there were no stalls. `ThirtyMinuteSequenceRun` and the five-minute runs could make that request, so they measure the synth rather than Windows' display-off state. Not done: the plan leaves any change to that test to the owner | P3, M4 |

## 3. P1: in progress and next

| # | Item | Note | From |
| --- | --- | --- | --- |
| 1 | **Phase 3 is in progress**: [Phase3-LatencyRobustnessAndPhoneLayout.md](Phase3-LatencyRobustnessAndPhoneLayout.md). It took up the former P1 items 1 to 3 (Android, of which the phone layout; scene builders; scene tests) and every P2 item (4 to 14). Their context is in the plan | Started 2026-12-14: M0 to M6 done (see its log, §9). Its defaults (§2.2) await the owner | Owner, 2026-12-14 |
| 2 | **Phase 4 is planned**: [Phase4-FineGrainedControl.md](Phase4-FineGrainedControl.md). It took up "Fine-grained control" from band P3: per-voice offsets and streams in the engine's API, the synth's state published to the scene, a scraped modal resonator, three scenes and a scene menu in the Android build | Written 2026-12-15, nothing built. It starts when phase 3 is finished. Its defaults (§2.2) await the owner | Owner, 2026-12-15 |

## 4. P2: soon

The former items 4 to 14 (input latency, late events after stalls,
aliasing, voice cost, measurements outside the headless Editor, a
limiter, a spare voice slot, MIDI hot-plug, notes across a reset, the
delay network against MSVC, a second source per slot) moved into
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) on 2026-12-14.
What it leaves open comes here.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 15 | **Does the audio stop while the display is off?** | M4's run 1 stalled the main thread for up to 0.85 s with the display off, with no late event, which suggests the audio thread stopped too; the run's gap count was lost. A short run with the display turned off (the owner away, or with the owner's leave to turn it off) reading dspTime gaps and the output would settle it, and whether a player built with the display request avoids it. Matters only for an unattended machine | P3, M4 |
| 16 | **Do the Editor's stalls come from the locked session?** | At M6 every Editor run, headless and windowed, fresh or not, stalled about every 3.5 to 13 s (0.45 to 0.8 s, no GC, compile or refresh, display kept on) while the machine was locked, and a Windows player in the same state did not ([Design](Design.md) §10.8). M1 and M4 measured the same Editor configurations unlocked, with nothing over 38 ms. One five-minute `FiveMinutesInAnEmptyScene` run headless with the machine unlocked and in use would confirm it. If it holds, M4's display-off stalls are probably the same thing, and unattended Editor runs need the session unlocked or a player. M9 reuses these measurements, so it should be settled before M9's runs | P3, M6 |
| 17 | **Measure on the Android phone** | M6's optional fifth configuration: no device was attached. Install the APK, open the Status tab, press **Measure for 5 minutes**, read the `M6` line with `adb logcat`. Whether `-soundMeasure` can be passed as an intent extra (`adb shell am start ... -e unity "-soundMeasure 300"`) was not tried | P3, M6 |
| 18 | **The two speed budgets fail on 2026-12-15.** `EightVoicesWithEffectsRenderFasterThanRealTime` and `EightVoicesWithEightSlotsRenderFasterThanRealTime` ask for 20 times real time; they gave 24 and 24.7 at the end of phase 2 | On 2026-12-15 they measured 16 to 20 times in the merged `Unity/` project (windowed and headless) and 15 to 20 in a copy of the project before the merge, the same day and machine: the merge is not the cause. Nothing in the engine changed between phase 2's figures and then except phase 3's M0 to M6. Find out whether the machine or phase 3 slowed it (rerun at `6e1c8ed`), then fix the cost or the budget | Merge into `Unity/`, 2026-12-15 |
| 19 | **Build the players again after the merge.** Neither the APK nor the Windows player has been built in `Unity/`. The other sections' `Resources` folders (the geometry compute shaders, TextMesh Pro) now go into every player | Check that the Android build still succeeds (compute shaders compiled for Vulkan and GLES), and record its size and build time; exclude the other sections from the sound builds if they cost too much | Merge into `Unity/`, 2026-12-15 |

## 5. P3: later

Each is a phase of its own. The first two were proofs of concept 4 and
5 in the original research. Proof of concept 3, "Fine-grained control"
(per-voice parameters and streams, an instrument with no note model,
the synth's state published to the scene), moved into
[phase 4](Phase4-FineGrainedControl.md) on 2026-12-15. The owner did
not choose an XR hand as a source for it: that stays under "XR
interaction with a headset" in [§6](#6-p4-ideas).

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
| An Android build leaves Unity's reserialised URP, graphics, volume and multiplayer settings and the input actions asset among the preloaded assets, and writes `ProjectSettings/Packages/com.unity.dedicated-server`; discarded by hand after M15. The Windows build (phase 3, M6) does the same, and both were discarded again in phase 3 (M5, M6). Committing the reserialised files once, if the owner agrees, would end it | P2 §11, M15; P3, M6 |
| `SynthMeasurement` names its JSON file with the UTC time while the log and the owner work in local time | P3, M6 |
| The Inspector's Modulation page and Unison section, and an open dropdown list, have not been seen on screen | P2 §11, M13, M14 |
| In M4's run 1, `SequenceRun`'s last summary line (dropped, dspTime gaps, block durations) was not logged, and the test's result was lost when the Editor was stopped; the cause is unknown (the two other runs logged it). Log each figure as soon as it is computed | P3, M4 |
| The explicit category `M4Long` is used by both the phase 1 probe tests and the phase 3 stall runs; filtering by it runs all of them | P3, M4 |
