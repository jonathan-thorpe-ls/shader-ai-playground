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

Everything built before phase 6 was verified by machine only, and the
checks below are still open; phase 6's scene, `ShapePlay`, was played
by the owner at its checkpoint (2026-12-19). On 2026-12-13 the owner asked for phase 2 to go on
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
| 3′ | **Play `SynthPlay.unity` and `WavetablePlay.unity` with a MIDI keyboard**, once more | Since 2026-12-23 the synthesizers take MIDI from the packages of the MIDI section instead of a reader of their own. Tested with scripted ports only: that notes keep their timing by ear, that a keyboard plugged in while playing is heard within a frame or so, and that pulling its cable releases the held notes | [Code health](../General/CodeHealth.md) X4 |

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
| 3f | **The mod wheel**: it no longer adds vibrato by itself (phase 1 did) | Since phase 3 (M16) a slot can make wheel vibrato (LFO 1 to pitch, scaled by the mod wheel; [Demos](Demos.md) §3), but no factory patch has that slot: whether they should, and which | P2 §7.8; P3, M16 |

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

### MIDI on its own thread (phase 3, M8)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3j | **Plug a MIDI keyboard in while `SynthPlay.unity` plays**, then play it while the Editor is busy (for example while it compiles a script, or while a large asset imports); unplug it while holding a chord | That the keyboard is picked up within about 2 s with no action; that notes keep their timing while the Editor is busy (the keys and knobs on screen may lag; the sound should not); that unplugging releases the chord. Tried with a fake port only: no MIDI device was attached | P3, M8 |

### The limiter (phase 3, M10)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3k | **Listen to the limiter** in `SynthPlay.unity` on a loud patch: delay feedback and mix at their largest, reverb 10 s at mix 1, master gain 0 dB, a chord of saws; volume low first | That nothing gets louder than the limit; whether the limiting is heard as distortion or pumping (instant attack, 100 ms release, no look-ahead); that a normal patch sounds unchanged | P3, M10 |

### Modulation (phase 3, M16)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 3l | **Wheel vibrato and fast routes** in `SynthPlay.unity`: a slot from LFO 1 to Pitch scaled by Mod Wheel, then the wheel moved while a note sounds; LFO 2 at 20 to 50 Hz on Pitch, on Pulse Width (a pulse patch) and on Cutoff | That the vibrato's depth follows the wheel smoothly; that fast LFO routes sound smooth (before M16 they stepped 1500 times a second; whether that was audible was never checked); that the scale column is usable on the panel and on the phone | P3, M16 |

### VoiceSwarm (phase 4, M8)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4a | **Listen to and watch `VoiceSwarm.unity`** for a minute or two (volume low first; [Demos](Demos.md) §8) | That the six voices move smoothly in pan, pitch, level and brightness with their bodies, with no stepping, roughness or zipper noise at 60 Hz control (items 25 and 26 below wait on this); no clicks at the releases and restarts every 3 s; whether the ranges of the mapping (±5 semitones, level -0.7 at the back, 3 octaves of cutoff at 3 m/s, pan ±1) and the paths' speed suit the scene, or what to change; whether the followers read well (scale, stage colours, brightness, bars, the ring at a start) | P4, M8 |

### TouchSurface (phase 4, M10)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4b | Play `TouchSurface.unity` ([Demos](Demos.md) §9): with the mouse in the Editor (one touch), then with several fingers on a touch screen once M16 has built it for Android | Whether a touch starts its note with no click and lifts with none; whether sliding sounds as a smooth bend from the start note, with no step when the finger first moves; whether moving faster getting louder feels right (`stillLevel` -0.5, `fullSpeed` 1.5 widths a second); whether the marks follow the fingers and their size follows the sound. On a phone: whether 24 semitones across (6.2 mm each) are too narrow to aim at a note, and if so how many (`semitonesAcross`); whether a finger hides its mark | P4, M10 |

### The resonator's patches (phase 4, M13)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4c | On `TouchSurface.unity` (switch to **Resonator**; [Demos](Demos.md) §9), listen to its three factory patches, **Steel String**, **Wooden Bar** and **Bronze Plate** (volume low first: rule 8), scraping and striking each (Design §2.9 gives their values) | Whether each sounds like its body and is worth keeping, or what to change (tune, decay, damping, brightness, roughness); whether −12 dB is a good level beside the synth's patches | P4, M13 |

### The resonator on the touch surface (phase 4, M14)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4d | Play the resonator on `TouchSurface.unity` ([Demos](Demos.md) §9): with the mouse now, with fingers after M16 | Whether scraping sounds like scraping (speed to level and brightness, `fullSpeed` 2 widths a second), and a still finger being silent feels right or like a dead spot; whether height as pressure works when the screen gives no force; whether the tap rule (0.12 s, 2 % of the width) tells taps from drags without strikes being missed or drags striking; whether a contact's start, after the tap time, is late enough to be felt; whether the standing wave reads as the body ringing; whether the Parameters page is usable on a phone; whether switching instruments with notes or contacts held is clean | P4, M14 |

### ScrapeTable (phase 4, M15)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4e | Open `ScrapeTable.unity` ([Demos](Demos.md) §10), volume low; press **Drop** several times, then drag on the bar with the mouse (with fingers after M16), on each of the three patches | Whether landings sound like marbles on wood (strength from the impulse: 1 at 0.04 N·s), and whether several landings in one frame keep their rhythm; whether rolling marbles are heard scraping and whether that is convincing or noise (speed 1 at 0.15 m/s; the roll at the drop, 0.03 to 0.15 m/s, and the damped spin that stops them); whether a pointer's scrape (speed 1 at 0.8 m/s, pressure from the centre line) feels like the touch surface's; whether the flashes land with the sound; whether the wave and band bars read well; whether the desktop band is usable on a phone | P4, M15 |

### The scene menu and the APK of four scenes (phase 4, M16)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4f | Install the APK ([Demos](Demos.md) §3, "On an Android device"; it held `SynthPlay`, `TouchSurface`, `VoiceSwarm` and `ScrapeTable`, and since phase 5 (M20) the eight play scenes: check 5h), volume low; move between the scenes with the **Scenes** button and back; in each, play with several fingers (the keys of `SynthPlay`, three or four fingers on `TouchSurface` on both instruments, a finger on `ScrapeTable`'s bar while marbles roll) | That every scene loads from the menu, sounds, and stops sounding when left; where the Scenes button sits in `SynthPlay`'s phone band (after ☰; the patch name keeps 77 units, enough for "Ladder Bass") and whether it should go elsewhere; whether the list's rows (9 mm and more) are easy to hit; whether the touch surface's band, which hides the scene's title on a phone to make room for the button, is still clear; the phone bands of `VoiceSwarm` and `ScrapeTable` (since phase 5, M16: 9 mm, Back no longer opens the list there; [Demos](Demos.md) §8, §10); and checks 3h, 4b, 4d and 4e on the device | P4, M16 |

### The first eight wavetable patches (phase 5, M11)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5a | Run *Sonosthesia > Sound > Bounce Factory Patches* ([Demos](Demos.md) §1) and listen, volume low, to `Unity/Builds/Audition/Wavetable`: each patch's own phrase, then its P5 files (one per named macro) | Whether each of the eight sounds like its category and name (Deep Growl, Glass Lead, Vowel Pad, Bell Pluck, Step Sweep, Slow Drift, Metal Hit, Comb Wash); whether the energy bands, which were set to what the harness measured and not by ear (Design §10.22), match what you hear; whether each macro's sweep is clearly audible: the weakest by the numbers are Comb Wash's Tune and Vowel Pad's Sweep; whether the harness's windows and thresholds should change before M14 writes the other 24 | P5, M11 |

### WavetablePlay (phase 5, M13)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5b | Open `WavetablePlay.unity` ([Demos](Demos.md) §11), volume low, in Play Mode; walk the eight patches and play each from the keys, the computer keyboard or MIDI; on each page change something while a chord sounds; sweep an oscillator's position (drag its view) and its warp amount from end to end on a held high note (note 72 and up); drag envelope points and paint steps while notes play; turn the eight macros; on a phone-sized Game view (or a device after M20) open ☰ and use the pages | Whether the pages are easy to find your way in, and whether anything should move between pages or sections; whether the table view, the breakpoint editor and the step editor feel right with a mouse (and by touch); whether a position or warp sweep is heard stepping (zipper) or aliasing (by machine: Design §10.14 for the oscillator and its warps, §10.18 for audio-rate modulation); whether the macro names say what each macro does; whether a change heard matches the control moved; whether the category chooser and Audition are useful; whether the phone layout's targets are easy to hit | P5, M13 |

### The factory sets (phase 5, M14)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5c | Run *Sonosthesia > Sound > Bounce Factory Patches* ([Demos](Demos.md) §1) and listen, volume low, to `Unity/Builds/Audition` (each patch's own phrase, then its P5 files), or walk the patches in `WavetablePlay.unity` ([Demos](Demos.md) §11) with the category chooser and **Audition**; the resonator's six new bodies in `TouchSurface.unity` or `ScrapeTable.unity`, the subtractive synth's six in `SynthPlay.unity`. Mark each patch **keep**, **change** (say what) or **drop** | Whether each of the 32 wavetable patches sounds like its category and name, and its energy band (set to what the harness measured, Design §10.23) like what you hear; whether the weakest macros by the numbers (Metal Swarm's Chaos, Ring Bass's Growl, Drawbar Pluck's Odd, Vowel Pad's Sweep, Soft Pluck's Decay) are heard; whether the pads, which crowd together by the numbers (Vowel Pad, Glass Choir, Drift Strings, Feedback Choir), sound too alike; the level between patches and between instruments (each wavetable and new subtractive patch was set near -25 dB RMS on its phrase, each new resonator to an R2 scrape peak of -18 to -6 dBFS); whether Sweep Lead's wheel vibrato answers check 3f; what ground is missing | P5, M14 |
| 5d | Open `TouchSurface.unity` ([Demos](Demos.md) §9), volume low, in Play Mode; choose **Wavetable** in the band; play the pad with the mouse (one touch) on Sync Lead and a few other patches (`<`, `>`), moving up and down as well as across; turn the four macros in the band while a touch is held; after M20, on a phone, several fingers, and on a device that measures pressure (a pen, or a screen that reports force) press harder and softer | Whether height as table position reads well, by ear and by eye (the cycle at each touch should change as the finger rises); whether ±0.5 of position across the height is too much or too little (`wavetableMapping.positionRange`); whether the cycle drawn at each touch helps or hides the mark; whether Sync Lead is the right first patch; whether the four macros in the band are the ones to show; on the phone, whether the switch's "Wave" reads, and whether pressure to note Y is felt (every factory wavetable patch routes note Y on its second route, so a device that measures pressure plays it; the mouse and most phone screens do not, and leave it at 0) | P5, M15 |

### Drift (phase 5, M17)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5e | Open `Drift.unity` ([Demos](Demos.md) §12.1), volume low, in Play Mode, for a few minutes in each mood (the band's arrows), with the energy slider at 0, 0.5 and 1; tap the water and the rods; let the view drift, then turn and move it | Whether it soothes, from energy 0 to 1 (by machine its mix is brighter and rougher than the Calm patches it plays: item 35); whether the lanterns' notes are heard where the lanterns are as the view moves; whether the lanterns' changes are heard as they ride the swell, speed up and meet (table position ±0.35 at ±0.35 m, up to 1.5 octaves of cutoff at 0.5 m/s, beating within 1.5 m, half the level in a trough), or too much or too little; whether the chime is struck often enough at 0.5 (by machine a few times a minute) and still enough at 0, and whether a rod's strike sounds like that rod; the three moods (Dusk, Glass, Deep: their patches, chimes, scales and colours); whether the water, which barely shows, needs light; whether a ring and a struck rod answer the tap well | P5, M17 |

### Orbits (phase 5, M18)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5f | Open `Orbits.unity` ([Demos](Demos.md) §12.2), volume low, in Play Mode, for a few minutes in each mood (the band's arrows), with the energy slider at 0, 0.5 and 1; drag an attractor across the plane and let it go; let the view drift, then turn and move it | Whether it flows, from wide slow orbits at 0 to tight fast ones at 1; whether a body's glissando follows its distance to its attractor (±7 semitones), and in Clockwork whether the stepped notes and the 96 BPM steps tick together; whether the collisions (a few a minute at 0, about forty at 1) are too few or too many, and whether a struck plate is heard where the bodies met; whether the orbits, held by a spring and a governor rather than free (Design §2.16), look natural enough, and whether a dragged attractor carries its bodies well; the three moods (Tidal, Clockwork, Ember: their patches, plates, scales and colours) | P5, M18 |

### Storm (phase 5, M19)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5g | Open `Storm.unity` ([Demos](Demos.md) §12.3), **volume low**, in Play Mode, for a few minutes in each mood (the band's arrows), with the energy slider at 0, 0.5 and 1; hold an electrode's tip and let it go; let the view drift, then turn and move it | Whether it electrifies (by machine every mood is Charged at energy 1, M21), from a hum with a rare spark at 0 (about one in 18 s by machine) to arcs without pause at 1, and **whether `Storm` at full energy is too much** (the plan's question); whether an arc's pitch follows its length and its sound its jitter and dying current; whether the hum is heard opening before a discharge; whether the debris is heard: the floor takes most strikes (about ten a second at 1), the hanging plates 10 to 20 in 40 s; whether the throw, the dished floor and the fixed plates look right; in Coil whether the arcs' steps at 120 BPM make a figure; the three moods (Static, Coil, Overload: their patches, plates, scales and colours), and whether Small Glass suits Static's plates; whether holding and letting go of an electrode answers well | P5, M19 |

### The scene menu of eight scenes and the builds (phase 5, M20)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 5h | Run the Windows player (`Unity/Builds/Windows/SynthPlay.exe`, [Demos](Demos.md) §3) or install the APK, volume low; move round the eight scenes with the **Scenes** button and back; in each environment slide the energy from 0 to 1 | That every scene loads from the menu, sounds and stops sounding when left; whether eight rows are easy to read and hit on a phone (the list scrolls); whether the environments run smoothly in the player and on a phone (by machine in the Windows player they take 16 to 19 % of a core at energy 1, within the budget); on a device, checks 5d to 5g there | P5, M20 |

### Listening (phase 1)

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 4 | Listen to `Probe.unity` for a minute | A steady tone with no clicks or drop-outs | P1 §8, M2 |
| 5 | Listen to `SubtractiveSynth.unity` and play over it | No clicks on note starts, ends and steals; cutoff and resonance sweeps with no zipper noise and no blow-up | P1 §8, M10 |
| 6 | Play from a MIDI keyboard, the computer keyboard and the on-screen keys: notes, bend, mod wheel | Whether the latency is acceptable by feel: since phase 3 (M9) MIDI reaches the engine 8 ms after it arrives, the keyboards 8 to 25 ms after a press (before the output path); before, 22 to 39 ms. The generator's **Input Path** set to **Pipe** gives the old figures, for comparison | P1 §8, M11; P3, M9 |
| 7 | Listen to high notes: saw and pulse with the filter open, from note 72 up, and a glide across the top octaves | Whether any aliasing is heard (by machine it is now under -80 dB below 10 kHz up to note 108, phase 3, M13), and whether the top octave sounds duller than before (the new correction lowers harmonics near 15 kHz by 5.7 dB, near 20 kHz by 10.6) | P1 §8, M12; P3, M13 |
| 8 | Judge the ladder's level as resonance rises | Whether it needs gain compensation | P1 §10, M9 |
| 9 | Measure total latency with a loopback recording at 256, 128 and 64 frames, with the direct path (the default since phase 3, M9) | The output path has never been measured; the engine side is now 8 ms for MIDI | P1 §8, M4 |
| 10 | Change the default output device during playback, with notes held (on-screen keys, computer keyboard, MIDI) | That sound continues on the new device, and that held notes continue (since phase 3, M12, they start again from their attack) and end when released | P1 §8, M4; P3, M12 |

## 2. Decisions to take

| Decision | Context | From |
| --- | --- | --- |
| Confirm the defaults of the phase 2 plan | The interface before engine work, presets as JSON, a flat dark theme, knobs moved by a vertical drag: proposed by the planner and not objected to | P2 §2 |
| Confirm the defaults of the phase 3 plan | D1 to D12 in its §2.2: how the phone layout is chosen, the band, the 9 mm minimum key, the settings tabs, the direct queue, MIDI on its own thread, the limiter, smooth modulation, the scale source, golden renders, checkpoints, the measurement harness. D3 and D6 were already adjusted by the owner on 2026-12-14. The phase is built on them | [Phase 3](Done/Phase3-LatencyRobustnessAndPhoneLayout.md) §2.2 |
| Confirm the defaults of the phase 4 plan | D1 to D18 in its §2.2: when it starts, the ramp of a stream, what "on the intended sample" means for a parameter, the units of the per-voice offsets, the zipper measure, the state published, the resonator's shape and host, the touch surface's mapping, the scene menu. The owner's own decisions of 2026-12-15 are in its §2.1 | [Phase 4](Done/Phase4-FineGrainedControl.md) §2.2 |
| Confirm the defaults of the phase 5 plan | D1 to D24 in its §2.2: the names, the table format and the sixteen factory tables, the warps, the envelopes and modulators, the routes and destinations, the filter and insert types, the patch's new fields, the 44 new patches with their categories, energy bands and descriptor windows, the cost budgets, the generated panel, the three environments, the spatial settings, the listener, the builds. The owner's own decisions of 2026-12-17 are in its §2.1 | [Phase 5](Done/Phase5-WavetableInstrumentAndEnvironments.md) §2.2 |
| Target platforms and their order | Windows desktop first is assumed, standalone VR second. Android is settled (owner, 2026-12-14): a development aid for testing multitouch without a multitouch screen, with no MIDI; Android-only issues may be worked around after the owner confirms. Still open: desktop against VR, and which phone | Design §13.2 |
| The frame-rate policy | The control part runs once per rendered frame, so the frame period adds to control latency. Nothing is fixed | Design §4.8 |
| Whether to reopen the Control Signals bridge | Deferred on 2026-12-11. Reopening touches the rule that sound work leaves the other sections' packages alone. Since 2026-12-15 both are in the one Unity project, so the bridge no longer needs a change of project. On 2026-12-17 the owner kept phase 5 sound only: no bridge to Control Signals or Control Channels in it | Design §9.3, §13.2, §13.8 |
| What to do with `SampleScene.unity` | The unused template scene. Since phase 4 (M16) it is the last of five scenes in the Build Settings, disabled, and in no build (plan D15); before, it was the only one | [Demos](Demos.md) |
| Whether the factory wavetables and patches move into the sound package | The sixteen recipes and their set are in `Unity/Assets/Wavetables`, the factory patches in `Unity/Assets/Patches`. Package code and tests name both folders (`SoundFolders`, the wavetable tests, two test files of Virtual Instrument), as do the scene builders of Virtual Instrument and Reactive Geometry, so the packages cannot be used or tested without this project. Moving them keeps their GUIDs, and changes those paths | [Code health](../General/CodeHealth.md) X8, 2026-12-23 |
| Clearer names for four types | `KeyboardSynthInput` is the computer's keys and `SynthKeyboardInput` the on-screen piano: too alike. "Synth" means the subtractive synth in `SynthTouchSurface` and `SynthState`, and any instrument in `SynthGeneratorBase` and `SynthPatch`. A rename keeps the `.meta` files, so scenes hold | [Code health](../General/CodeHealth.md) S7, 2026-12-23 |
| The licence of every package (a question for all sections) | The three sound packages ship `LICENSE.md` and say MIT in `package.json`; no other `com.sonosthesia.*` package names a licence, nor does the repository's root. One choice for all | [Code health](../General/CodeHealth.md) X9, 2026-12-23 |
| How hard the environments may strike a resonator in step with a mode | A resonator struck at one of its modes' periods builds up in proportion to its decay time: 13.8 (+22.8 dBFS) at 20 s with no limiter ([Design](Design.md) §10.24). Phase 5 (M16) took the strict bound, a strike's strength times min(1, 1.2 s / decay), which holds at any striking rate; a scene that never strikes faster than 20 ms apart could use about 3.7 s / decay (the second row of §10.24), so long bodies would ring three times louder. Keep the strict factor, take the looser one with a minimum spacing enforced by the scene, or leave it to the limiter. **`Storm` (M19) shows the price**: its hanging plates, struck a few times a minute each, peak at 0.002 to 0.006 at energy 1 against the arcs' 0.2 to 0.3 (one full strike on Bronze Plate, 8 s: 0.045 before the factor, about 0.007 after), so the "plates crashing" of the plan are barely heard ([Demos](Demos.md) §12.3) | P5, M16; M19 |
| Keep the display on during long unattended tests | Proposal. On an unattended machine Windows turns the display off after 15 minutes, and the Editor then stalls for up to 0.85 s every 20 to 40 s; with the display kept on (`EditorProcessQoS.KeepDisplayOn`, a request of the process only) there were no stalls. `ThirtyMinuteSequenceRun` and the five-minute runs could make that request, so they measure the synth rather than Windows' display-off state. Not done: the plan leaves any change to that test to the owner | P3, M4 |

## 3. P1: in progress and next

No phase is in progress. Phase 6 (per-note shape and direct control)
was built and finished on 2026-12-19; its plan and log are in
[Done](Done/Phase6-PerNoteShapeAndDirectControl.md), with its summary
at the top of §9, and what it left open is below and in §7 (source
"P6"). Phase 5 (a wavetable instrument and
environments) finished on 2026-12-18; its plan and log are in
[Done](Done/Phase5-WavetableInstrumentAndEnvironments.md), with its
summary at the top of §9, and what it left open is in §1 to §7
(source "P5"). Phase 4 finished on 2026-12-16 (its plan and log in
[Done](Done/Phase4-FineGrainedControl.md)); what it left open is in §1,
§2, §4 and §7 (source "P4").

| # | Item | Note | From |
| --- | --- | --- | --- |
| 37 | **A released note's streams are forgotten by the patch's release, not the note's.** The host forgets a released note's streams `ReleaseSeconds` (plus 0.1 s) after its note-off, and `ReleaseSeconds` reads the patch: a note released with a long release factor keeps sounding after that, and a stream sent to it then starts from zero instead of from its last value | Make the host's memory follow the release factor it sent (it knows it: the release shape goes through `NoteOff(id, release)` or an offset), or keep a released note's streams until the voice reports `Ended`. Virtual Instrument's releases with long tails will meet it first | P6, §9.4 |
| 33 | **A semi-modular instrument**, in the manner of ABSYNTH (owner, 2026-12-17: the phase after phase 5; Phase 6 came before it, by its plan's default D1, confirmed on 2026-12-19). No plan yet | Its blocks are in [§6](#6-p4-ideas). What phase 5's summary asks its plan to reconsider: what it can take from the wavetable instrument as it is (the breakpoint envelopes, step modulators, combs, shapers, drive filters, inserts, routes with a scaling source and per-voice offsets, the generated panel, the descriptors and the bounce); whether its semi-modular patch needs a DSP graph (the graph-defined instrument of §5) or fixed slots with selectable modules; oversampling and lanes for the wavetable voice (item 30, §5); a reverb shared by an environment's emitters (each emitter has its own effects today; a root output host or an effect bus, §5); the bridges to Control Channels and Control Signals, left out of phase 5 by the owner (§2) | Owner, 2026-12-17; P5, M21 |
| 34 | **`SixVoicesStreamedLiveEqualOffline` short of frames at the close of phase 5.** It asks for more than 200 rendered frames in its run and got 190 (machine locked) and 188 (unlocked at the start of the run, locked again by its end); phase 4 saw 184 to 200 with the machine locked, and it passed unlocked at phase 4's close | Run `Sonosthesia.Sound.Demos.Tests` whole with no `LogonUI` before and after. If it still fails unlocked, find what lowered the frame rate (the scene was rebuilt at M20 with the phone band of M16) or lower the count with the reason. The rest of phase 5's live tests passed unlocked at the close (`PlayTests` 112 of 113, the churn test of §7 the one failure) | P5, M21 |
| 35 | **`Drift` is outside the Calm band by machine.** `SceneTests.DriftMoodsAreCalm` (explicit) failed twice at the close of phase 5: Dusk and Glass too bright (centroid 2.4 to 3.3 kHz against at most 1.5), Deep too rough (0.04 to 0.08 against under 0.01), Dusk and Glass a little rough too (0.012 to 0.017) ([Demos](Demos.md) §12.1) | From the measurements, in order, each measured with the test (about four minutes): put the lanterns in the register their patches were measured in (the pad chord C3 to B3: Dusk's degrees 0 to 4 from D3, Glass's 0 to 4 from E3, instead of A3 to A4 and E4 to E5); for Deep, a patch with a slow attack (only Vowel Pad and Glass Choir among the Calm patches) or Deep Growl's notes held longer and spread by fifths and octaves; then the beating of lanterns that drift together (detune within 1.5 m) and the cutoff by speed, which raise roughness at energy 1: halve their ranges, or the owner accepts Flowing at energy 1. The scene's values are in `SoundSceneBuilders.DriftMoods`. Check 5e may decide first whether it soothes | P5, M17, M21 |
| 22 | **Phase 3's Editor measurements.** M9 chose the direct path and 384 frames from a player run only: the machine was locked for the rest of the phase, and a locked Editor stalls (M6) | With the machine unlocked (no `LogonUI`): `SynthMeasurement` in M6's configurations 1 to 3 (headless Editor; windowed in an empty scene; windowed with `SynthPlay`) on the new defaults; `Sonosthesia.Sound.PlayTests` three times, windowed, unfocused (it includes live equals offline and `SceneTests`). If an Editor configuration has late events at 384 frames, raise `directLatencyFrames` or the floor and record why. The commands are in the M6 and M9 entries of the phase 3 log. Done so far: configuration 2 (windowed, unfocused, empty scene, display kept on) during phase 4's M1, five minutes, 0 late; `PlayTests` once whole in a headless Editor, unlocked, at the close of phase 4 (81 passed, every live test included). Phase 5's M0 made the first of the three windowed, unfocused `PlayTests` runs (unlocked: 78 passed; two timing failures passed alone, and `HeldNotesContinueAcrossAnAudioReset` needs focus, §7). Still owed: configurations 1 and 3 (configuration 1 cannot run while the owner's Editor holds the project), and two more windowed `PlayTests` runs | P3, M9; P4, M1, M17; P5, M0 |

## 4. P2: soon

The former items 4 to 14 (input latency, late events after stalls,
aliasing, voice cost, measurements outside the headless Editor, a
limiter, a spare voice slot, MIDI hot-plug, notes across a reset, the
delay network against MSVC, a second source per slot) moved into
[phase 3](Done/Phase3-LatencyRobustnessAndPhoneLayout.md) on 2026-12-14,
which built them all by 2026-12-16. What it left open is here and in
§1, §3 and §7 (source "P3"). Item 28 (a phone layout for the bands of
`VoiceSwarm` and `ScrapeTable`) moved into
[phase 5](Done/Phase5-WavetableInstrumentAndEnvironments.md) (its M16) on
2026-12-17, which built it on 2026-12-18.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 15 | **Does the audio stop while the display is off?** | M4's run 1 stalled the main thread for up to 0.85 s with the display off, with no late event, which suggests the audio thread stopped too; the run's gap count was lost. A short run with the display turned off (the owner away, or with the owner's leave to turn it off) reading dspTime gaps and the output would settle it, and whether a player built with the display request avoids it. Matters only for an unattended machine | P3, M4 |
| 17 | **Measure on the Android phone** | M6's optional fifth configuration: no device was attached. Install the APK, open the Status tab, press **Measure for 5 minutes**, read the `M6` line with `adb logcat`. Whether `-soundMeasure` can be passed as an intent extra (`adb shell am start ... -e unity "-soundMeasure 300"`) was not tried | P3, M6 |
| 18 | **The two speed budgets fail on 2026-12-15.** `EightVoicesWithEffectsRenderFasterThanRealTime` and `EightVoicesWithEightSlotsRenderFasterThanRealTime` ask for 20 times real time; they gave 24 and 24.7 at the end of phase 2 | On 2026-12-15 they measured 16 to 20 times in the merged `Unity/` project (windowed and headless) and 15 to 20 in a copy of the project before the merge, the same day and machine: the merge is not the cause. Nothing in the engine changed between phase 2's figures and then except phase 3's M0 to M6. Find out whether the machine or phase 3 slowed it (rerun at `6e1c8ed`), then fix the cost or the budget. On 2026-12-16 (phase 3, M10, windowed Editor, machine locked) both passed: 29.4 and 34.8 times real time, with nothing in the engine changed to explain it: the figure moves with the machine's state, so the budget may be too tight for a test run on a shared machine. At M16 (same state) they gave 34.2 and 33.2 (effects) and 36.1 and 36.7 (eight slots), after M14's lanes and M16's ramps | Merge into `Unity/`, 2026-12-15; P3, M10, M16 |
| 20 | **What the direct path assumes and did not prove.** It relies on Unity never running `Process` during or after the control part's `Dispose` of the same instance (the shared link is released there), and on x64's memory order: the rings use `Interlocked` and `Volatile`, which C# defines for every platform, but they were tried only on the development PC. MIDI (M8): RtMidi's wrapper frees its callback bridge when a port is disposed; `RtMidiPortSource` closes the port first, assuming the driver delivers no callback after the close returns. Tried with a fake port only | The churn tests (two minutes, 31 disables, resets and stops; Play Mode exit under a 1 kHz producer) found no crash and no stray write. Run `DirectPathTests` on the Android build (ARM) once a device is attached, with the direct path chosen; ask Unity, or read the pipeline's documentation again when it changes, about the `Dispose` ordering | P3, M7, M8 |
| 23 | **Smooth the other destinations if they are heard to step.** Since M16 pitch, pulse width and cutoff ramp per sample under a slot; the three levels, resonance, level (beyond the amplitude ramp) and pan offsets still change once per 32-frame block | Wait for the owner's check 3l. If a fast route to resonance or a level zips, ramp it as M16 ramps the cutoff (only while routed, so the golden renders hold) and measure the cost the same way | P3, M16 |
| 25 | **Ramp a decibel parameter in gain.** A `RampParameter` on `MasterGainDb` ramps in decibels: a level streamed at 60 Hz that dips towards silence keeps sidebands of −59.3 dB at multiples of 60 Hz, as with `SetParameter`, where the note's `Level` offset (a gain) reaches the floor of linear ramps, −64.2 dB (Design §10.11). `CutoffHz` ramps in hertz: residual 3.1 dB above the floor | Only if the owner hears it (phase 4, M8). Ramping `RampParameter` events of decibel parameters in gain, and of `CutoffHz` in octaves, would touch only ramp events, so the golden renders would hold; the smoother would need a mapped value | P4, M1, M2 |
| 26 | **The floor of linear ramps.** Streams joined by straight lines (phase 4, D2) leave −64 dB sidebands on a level and a −33.8 dB residual on a resonant cutoff moving two octaves at 2 Hz, above the plan's −40 dB (Design §10.11). Only a curve through the points (a Catmull-Rom segment, which needs the next point, so one more frame of delay, or extrapolation, which D2 excludes) would go lower | Only if the owner hears stepping or roughness at 60 Hz control. The measure (`ZipperMeasure`) and its floor are there to compare | P4, M1 |
| 21 | **Lanes across notes.** Since M14 the unison parts of a note run in `float4` lanes (twice as fast at unison 4); notes of one voice are still scalar, so eight ladder notes at unison 1 cost what they did (about 40 times real time, the ladder four times the SVF) | Pack the parts of several notes into groups of four, as the phase 3 plan first described. The obstacle: each note updates its control values on its own 32-frame grid and starts on its own frame, so the voice loop would run sample by sample across notes. Worth it only if a scene needs many single-voice ladder notes; the cost is under 3 % of a core today | P3, M14 |
| 30 | **The wavetable voice's costs miss their budgets.** M9's session (Design §10.20, machine locked, render calls alone, Editor): Plain 22.4 times real time against 25, Typical 9.5 against 15, Worst 1.7 against 3. Plain missed after one session of optimisation at M6 (Design §10.17). The effects and the EQ add about 17 ns per note-sample and are not the cause. Worst's profile (`WorstProfile`): unison 4 costs 3.85 times unison 1; without the inserts −28 %, without the warps −19 %, 12 dB filters instead of the drive filters −10 %. A drive insert costs about 55 ns per note-sample, filter FM 34 to 79 (Design §10.18) | By the plan's stop rule (its §5.6) this work is not part of phase 5 unless the owner asks. In order: lanes over the unison parts (four parts in `float4`, as phase 3's M14 did for the subtractive voice), which is where Worst's cost is; a cheaper shaper for the inserts (the antiderivative takes a log and an exp per sample; a table or a cheaper log-cosh); lanes over a part's three oscillators; one table read for two oscillators on the same table and position; finding the 23 to 28 ns per note-sample spent with no oscillator and no filter (envelope, pan, the copy of the part); for filter FM, one division fewer with the ladder's G computed from g by a reciprocal shared with a1. Oversampling the nonlinear stages would raise the cost and is an aliasing question, not this one. Measure with `WavetableSynthTests.PlainProfile` and `WavetableEffectTests.ThreeBudgets` and `WorstProfile` (explicit, category P5Cost), with the machine unlocked | P5, M6, M9 |
| 27 | **An Inspector for the resonator.** `ResonatorGenerator` has the default Inspector: its `initialPatch` shows as a list of entries. The synth has its panel as an Inspector (`SubtractiveSynthGeneratorEditor`). Since phase 5 (M13) the wavetable instrument has one made by `ParamPanelBuilder` from a layout list (Design §2.7, "The generated panel") | The generated panel is now the way to do it: a list of three lines (Body, Excitation, Output) gives the twelve knobs, as `WavetablePanelTests.TheResonatorsTwelveParametersFromAThreeLineLayout` shows, bound through `ParamControlBinder` with the two hooks for undo and dirty marking, as `WavetableSynthGeneratorEditor` does. Or, as before, do as the synth's does: `ResonatorPanel.uxml` with an Inspector class that hides the scope, meter and lamps, and `ResonatorBinding`'s two hooks for undo and dirty marking. Its test as `SynthInspectorTests` | P4, M13 |
| 32 | **Two earlier subtractive patches are outside the level windows.** Phase 5's M14 measured the earlier patches against the new patches' windows (Design §2.9, §10.23) and exempts them (`FactoryPatchTests.EarlierPatches`), as their sound is the owner's to change: on P3, Noise Pluck's RMS is -38.2 dB (window -30 to -20) and Pulse Lead's DC -0.027 (limit 0.01); a first draft of the test, on P2, had Pulse Lead reach the limiter (DC -0.11) and Ladder Bass at DC 0.012. Bronze Plate's R2 scrape peak, -22.3 dBFS, is under the new resonators' -18 | After the owner's check 5c, or with the owner's word: raise Noise Pluck's master gain by about 13 dB; find where Pulse Lead's DC comes from (not measured; its pulse width is a candidate) and lower its gain; raise Bronze Plate's gain by about 4 dB; then take them out of `EarlierPatches` so the windows hold for every patch | P5, M14 |
| 31 | **Live envelope level and playing step on the wavetable panel.** `BreakpointEditor.liveLevel` and `StepEditor.playingStep` can draw where a held note's envelope is and which step plays (phase 5, M12), but `WavetableSynthGenerator` publishes neither, so the generated panel (M13) shows neither | Publish, per voice, each envelope's level and each sequence's step through the voice state (`SynthState`, phase 4), and have `WavetableBinding.Poll` show the newest voice's; measure the cost on the audio thread | P5, M13 |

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
machine, a cost per voice (its budgets missed: item 30) and 32 patches
over eight categories (the owner's listening is check 5c).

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
- **The shapers' anti-aliasing, short of its starting target** (P5,
  M5). First-order antiderivative anti-aliasing gains about 12 dB below
  10 kHz and 6 dB up to 20 kHz on a 1 kHz sine through `Drive` at drives
  8 to 32 (Design §10.15), against the plan's starting target of 20 dB.
  The aliases left are those that fold to near the top of the band,
  which a first-order average hardly touches. Next steps: second-order
  antiderivatives (Bilbao, Esqueda, Parker and Välimäki, 2017), or the
  shaper run at twice the rate through a half-band pair (de Soras,
  HIIR), measured the same way and costed against M5's 24 to 29 ns a
  sample.
- **Sync at the top of the keyboard** (P5, M3). Above note 84 the
  warps are reported, not held. At note 108 `Sync` at amount 1 aliases
  at full level: eight cycles of a 4186 Hz note put the fundamental at
  33 kHz, beyond any level of the table (Design §10.14). Capping the
  ratio so that it never puts the fundamental above the limit (as
  `Squeeze` keeps 8 samples) would remove it, at the cost of a sync that
  stops opening at the top. Wait until a patch plays sync that high.
- **The comb's higher peaks** (P5, M5). Only the first peak is
  compensated for the phase delay of the loop's low-pass: with damping
  at 1.5 kHz the fourth peak of a 440 Hz comb is 18 cents sharp (0.6
  cent at 5 kHz). An all-pass in the loop, tuned to straighten the
  low-pass's phase delay, would keep the harmonics in tune; worth it
  only if a resonator patch is heard to be out of tune.
- **Oversample the wavetable instrument's inserts** (P5, M7). A drive
  insert on an unfiltered bright mix aliases at −32 to −54 dB by the
  oversampled measure (Design §10.18, §11); behind the filters, as
  patches usually place it, −67 to −84 dB. Running the shaper at twice
  the rate through a half-band pair (de Soras, HIIR), or second-order
  antiderivatives, as for the shapers above; measure with
  `WavetableAudioRateTests.TypicalAliasing` and cost against M7's 55 ns.
  Wait for the patches of M11: if none puts a drive on an open mix, it
  may not matter.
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
M17). Each is a question before it is a task; the owner's listening
(checks 4a to 4f) may answer some.
- **More per-voice destinations.** Answered for the wavetable
  instrument: since phase 5 (M8) its offsets reach every one of its 38
  destinations (Design §2.14). Per-voice envelope times, for both note
  instruments, and absolute per-voice values were built in
  [phase 6](Done/Phase6-PerNoteShapeAndDirectControl.md) (Design
  §2.17). What is still open, for the subtractive synth: its
  offsets reach the ten modulation destinations, and unison spread or
  effect sends would need more. Item 23 is the smaller part: smoothing
  the destinations that still step per block.
- **Streams without their interval of delay.** Built in
  [phase 6](Done/Phase6-PerNoteShapeAndDirectControl.md) as a
  predicted stream mode (Design §2.17, measured in §10.25: no delay,
  an overshoot on a sudden change); the ramp stays the default. The
  other way, a curve with a frame of look-ahead (item 26), stays here.
- **Stage factors beyond phase 6** (P6). The scraped resonator takes
  none (its strike and contact have no envelope of the same kind).
  `SynthState` publishes no factor (D15: nothing needed it). A route
  from an envelope to a factor of another envelope reads the previous
  update's value, one update (0.67 ms) late. A note with every
  subtractive factor moving costs 4.9 % more, near the 5 % budget of
  D13 (Design §10.25). Each waits for a use.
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
synth's state has one component to read (`SynthState`) and the engine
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
| A cost per voice that leaves room for many voices | Item 30: lanes over the unison parts, a cheaper insert shaper |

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
- **Free orbits in `Orbits`** (from phase 5, M18, by the plan's stop
  rule, §5.14). The scene's bodies are held to rings round their home
  attractors by a spring and a speed governor; free motion under the
  attractors' pull collapsed onto them or came to rest in their cores
  (Design §2.16). A free version would need an integrator that keeps
  energy (the physics engine's step loses it at close passes), a way
  to keep the bodies apart without the rings, and energy as the
  bodies' total energy rather than a radius. Wanted only if the owner
  finds the held orbits unnatural (check 5f).
- **Swinging plates in `Storm`** (from phase 5, M19). Its three hanging
  plates are fixed colliders; hung on joints, they would swing when
  struck, and a swinging plate could scrape or strike again. Wanted if
  the owner finds the fixed plates dead (check 5g).
- **Fewer floor strikes in `Storm`** (from phase 5, M19). The floor takes
  about ten strikes a second at energy 1, many of them a ball's later
  bounces (Design §9.4). A strike per landing only (a ball strikes
  again only after it has risen past a height), or a floor that absorbs
  more, would leave the hanging plates more room. Wanted if check 5g
  finds the floor too busy.

## 7. Small fixes

| Item | From |
| --- | --- |
| `WavetablePlayWorks` fails when the Game view is nearly square: at 1486 × 1273 the rows 5 and 6, and 13 and 14, of the routes page overlap by 1.3 px. The test takes the Game view as it is; give it a size, or the rows a little less height | `PlayTests`, 2026-12-23 |
| The comment on `SynthStamp` says Stopwatch ticks; the code uses `ProfilerUnsafeUtility.Timestamp` | Code |
| No test measures that `NoteOn(pitch, velocity, shape)`, `NoteOff(id, release)` and `SetVoiceValue` allocate nothing on the main thread beyond what `NoteOn` does (read from the code only) | P6, §9.4 |
| In a headless Editor on the Mac four `PlayTests` fail whatever the code: `HeldNotesContinueAcrossAnAudioReset` (no computer-keyboard note in batch mode), `TouchSurfaceWorks` (the pad's height), `WavetablePlayWorks` and `WavetablePlayCompactWorks` (the windowed layout); `OrbitsWorks` and `StormWorks` fail on late events now and then. Make them skip or adapt there, or record which to expect | P6, §9.1, §9.5 |
| `ShapePlay` is in neither the scene menu nor the builds (phase 6 plan D11): add it if it should be played on a phone or in the player | P6, M8 |
| `Unity/AGENTS.md` still gives the Windows commands for the Editor; on the Mac the CLI is `~/.unity/bin/unity` and a headless Editor runs with `Unity -batchmode -projectPath . -logFile <log>` without `-quit` | P6, §9.1 |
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
| The Windows player's log shows OpenXR starting to look for a headset (`xrGetSystem: XR_ERROR_FORM_FACTOR_UNAVAILABLE`, "Error setting active audio output driver. Falling back to default") although *Initialize XR on Startup* is off (Unity/AGENTS.md, Control Channels Phase 3). The sound is not affected. The XR settings are Control Channels'; say so to that section rather than change them here. The build also writes `Assets/XR/Settings/OpenXR Editor Settings.asset`, discarded with the other reserialised settings | P5, M20 |
| The phase 2 plan, §7.2, says `SetParameter` writes the patch only outside Play Mode; it writes in both | P2 §11, M2 |
| A slot whose destination is `None` shows its amount as a bare number (`0.00`); it could show a dash | P2 §11, M13 |
| The live tests read a stereo capture that is still recording; `LiveSynth.ReadStereo` now reads both channels at one length (a race made the M13 test fail once) | P2 §11, M13 |
| The player build reports CS9084 for `FdnReverb.cs` lines 69 to 87 (a struct member returns `this` by reference) | P2 §11, M15 |
| An Android build leaves Unity's reserialised URP, graphics, volume and multiplayer settings and the input actions asset among the preloaded assets, and writes `ProjectSettings/Packages/com.unity.dedicated-server`; discarded by hand after M15. The Windows build (phase 3, M6) does the same, and both were discarded again in phase 3 (M5, M6). Committing the reserialised files once, if the owner agrees, would end it | P2 §11, M15; P3, M6 |
| `SynthMeasurement` names its JSON file with the UTC time while the log and the owner work in local time | P3, M6 |
| The Inspector's Modulation page (with the scale column since phase 3, M16) and Unison section, and an open dropdown list, have not been seen on screen | P2 §11, M13, M14; P3, M16 |
| In M4's run 1, `SequenceRun`'s last summary line (dropped, dspTime gaps, block durations) was not logged, and the test's result was lost when the Editor was stopped; the cause is unknown (the two other runs logged it). Log each figure as soon as it is computed | P3, M4 |
| The triangle's aliasing has never been measured; it still uses the two-sample PolyBLAMP. A four-sample BLAMP (the integral of M13's residual) would match the saw and pulse | P3, M13 |
| The probe tests report themselves as ignored without the DLLs of `Native/build.bat`, which git does not keep, so a change to a `Dsp` primitive used by the probe kernels goes unseen: M13's BLEP broke `NativeAndBurstOutputsAgree` (K1 scalar 2.6e-2) until M15 rebuilt the DLLs and changed the C++ K1 to match. Rebuild the DLLs and run the probe tests after changing `PolyBlepOscillator`, `StateVariableFilter` or `LadderFilter` | P3, M15 |
| The `float4` form of the probe's delay network (K3 vector) was not changed in M15: Burst 24.9 against MSVC SSE 10.0 ns per sample. The engine has no such code; the same two changes would likely apply | P3, M15 |
| Two timing tests fail now and then in a full `Sonosthesia.Sound.Tests` run on this machine: `ReverbTailDoesNotSlowDownAsItDecays` (managed, not Burst: counts 0.25 s chunks slower than three times the median, allows 2; on 2026-12-16 it gave 3 in a full run, then passed, then gave 8, with `FdnReverb` unchanged by phase 4) and `SmoothModulationTests.RampCost(Cutoff)` (0.17 against the limit 0.10 once, then passed twice), and 0.109 in a run of every Edit Mode assembly of the project on 2026-12-18 (phase 5, M0, the machine locked for part of it), and 0.122 in a full `Sonosthesia.Sound.Tests` run the same day (phase 5, M5, machine unlocked; it passed alone just after), and 0.125 in the full run after phase 5's M10 extraction (machine locked; it passed alone, unlocked). Each passed in the other full runs of phase 4 (M0 to M6). Time them through Burst with the best of several runs, as `BlockCostTests` does, or make them explicit | P4, M7 |
| `DirectPathTests.ThreadProducerSurvivesInstanceChurn` (phase 3, M7) failed twice on 2026-12-16 (phase 4, M8), just after an Editor restart, with Spotify running (whether it played was not checked): the thread ring was full 28 and 27 times where 0 is expected, so the instance did not drain the 1024-event ring for over a second at one of its audio resets or stops. It passed in M7's run that morning and no runtime file had changed since. Find out whether a reset stalls that long (log the longest gap between drains), and whether the test should allow a full ring across a reset or the ring should be larger. On 2026-12-18 (phase 5, M10, after the note base was extracted, no audio-thread code changed) it failed in a full `PlayTests` run with the machine locked, and again alone with it unlocked (ring full 5 times; no allocation on the audio thread); it passed in the full run at the end of M10. On 2026-12-18 (M13, windowed Editor, machine unlocked, Spotify running) it failed in a full `PlayTests` run (ring full 8 times) and twice alone (4 and 6); its log line gave 12 s, about 14 500 attempts, 3 200 to 4 000 with no instance, about 50 stale, about 500 left, and no allocation on the audio thread. It now fails more often than it passes. At M14 (16:33 to 16:57, unlocked) it failed in a full `PlayTests` run (ring full 3 times) and alone (12) | P4, M8; P5, M10, M13, M14 |
| Read the two papers the resonator's primitives were derived without (rule 7): Mathews and Smith, "Methods for synthesizing very high Q parametrically well behaved two pole filters" (2003), against `ModalBank`'s complex one-pole; van den Doel, Kry and Pai, "FoleyAutomatic" (2001), for a better surface profile than held noise in `ScrapeExciter` | P4, M11 |
| The scraped resonator drives the free bar and the plate with the string's mode shapes sin(π k x), so a contact at the middle silences the even modes of all three bodies, though only the string's are silent there. The bar's shapes (cosh and cos terms of the free-free beam) and the plate's (products of sines along its two sides, with a second coordinate for the contact) would make position mean the same on each body | P4, M12 |
| In Edit Mode `SynthPresets` subscribes to its generator only when its library is first read (`OnEnable` runs only in Play Mode), so a change made before that is not marked as modified; seen in M13's panel test, as it was before the extraction | P4, M13 |
| The resonator's contacts are not sent again to a new instance after an audio reset (the synth's held notes are): a scraping finger falls silent until it lifts and touches again. M14's touch surface could start them again, as the synth's generator does for notes | P4, M13 |
| `NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset` failed in the headless Editor with the machine locked (M13, M14): its computer-keyboard note (an Input System keyboard device added by the test, read by `KeyboardSynthInput`) never started, while the on-screen and MIDI notes continued across the reset. At the close of phase 4 it passed in the same headless Editor with the machine unlocked, so the Game view was not the cause; the Input System apparently gives no keyboard input while the session is locked. If locked runs matter, make the test drive `KeyboardSynthInput` without the device. On 2026-12-18 (phase 5, M0) it failed the same way in the owner's windowed Editor with the machine unlocked but the Editor not focused, twice (in the full run and alone): the device gets no input while the Editor is not the active application either | P4, M13, M14, M17; P5, M0 |
| `VoiceSwarmLiveTests.SixVoicesStreamedLiveEqualOffline` asks for more than 200 rendered frames in its run; the locked headless Editor rendered 184 and 200 (about 30 a second), and 182 at M15, with the audio still equal to offline bit for bit and nothing late. The bound should follow the run's length and frame rate, or the test should run for a number of frames. In the same M15 run `SceneTests.VoiceSwarmWorks` failed once ("body 0's voice 0 is not published") and passed in the next full run, with no swarm code changed. Both passed with the machine unlocked (M16, M17) | P4, M14, M15 |
