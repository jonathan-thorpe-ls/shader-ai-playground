# Sound Synthesis

A real-time sound synthesis engine for Unity, written from first
principles, in which every parameter is open to continuous control. It
lives in the repository's Unity project, `Unity/` (Unity 6000.7.0f1), in
the packages `com.sonosthesia.sound`, `com.sonosthesia.sound.midi` and
`com.sonosthesia.sound.ui`. Until 2026-12-15 it had a project of its
own, `SoundSynthesis/`; the owner merged it with the other sections'
project so that a later bridge to Control Signals needs no change of
project.

The section is exploratory. It began on 2026-12-11 with research and a
first engine; a playable interface followed the next day, and a third
phase (2026-12-14 to 16) lowered the input latency, made the engine
sturdier and cleaner, and gave the synth a phone layout. A fourth
(2026-12-16) opened the engine to control that MIDI cannot give: every
voice shaped continuously by a script, a finger or an object, the
synth's state read back by the scene, and a second instrument with no
notes, a scraped modal resonator. A fifth (2026-12-18) built a third
instrument with the architecture of a modern wavetable synthesizer, 44
new factory patches, and three environments, from soothing to
electrifying, played by physics from positioned sources.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its parts, and where it is going |
| [Design](Design.md) | What is built, the research on Unity's audio pipeline and on other engines, the architecture, the measurements, the decisions |
| [Demos](Demos.md) | The scenes: what each shows and how to play it |
| [Backlog](Backlog.md) | Candidate work, by priority, and the checks still owed |
| [Tutorials](Tutorials/) | Doing it yourself from an empty scene: [an effect on a sound, and one reverb for several](Tutorials/EffectsAndSharedReverb.md); [an instrument drawn as a graph](Tutorials/ASoundGraphFromScratch.md) |
| [Done](Done/) | The plans and logs of phases 1 to 9. A log, not a description of the current state |

Neighbouring sections:
[Control Signals](../ControlSignals/Overview.md) owns signal
acquisition, graph processing and routing.
[XR Interaction](../XRInteraction/Overview.md) owns hands, controllers
and gestures. Sound owns audio-rate DSP, voices, patches and the hosts
that connect them to Unity audio. The intent is that it later takes
control signals through slots and publishes its own state back as a
source. For now, by the owner's decision, the engine has no dependency
on Control Signals, and sound work leaves the other sections' packages
and assets untouched.

## 1. Purpose

Sound that is made in the scene, not played back in it.

A scene in this repository already reacts to music. The aim here is the
other direction: a scene that produces its sound, shaped continuously
by whatever the scene offers: control signal graphs, audio analysis, a
Timeline, hands and controllers in VR, physics contacts, or a MIDI
keyboard.

MIDI is the first test harness, because it is the fastest way to judge
whether a synthesizer is playable. It is not the control model. The
engine's own model is finer: floating-point values, a separate identity
for every voice, timing to the sample, and continuous streams.

## 2. What the section explores

### 2.1 Unity's scriptable audio pipeline as the host

Since Unity 6.3 a Burst-compiled struct can generate audio for an
`AudioSource` on the audio thread, receive data from the main thread
without locks, and be rendered offline in a test. The section asks
whether that is a sound base for an instrument, and measures it: thread
behaviour, allocation, block sizes, latency, and how Burst compares with
C++ on the same kernels.

### 2.2 An engine in layers

- **Primitives**: oscillators, filters, envelopes, an LFO. Unmanaged
  structs that know nothing about Unity audio.
- **Engine**: timed events, a parameter table with smoothing, voices,
  and an instrument built from the primitives.
- **Host**: a thin adapter to Unity's generator API. The same engine
  renders offline in tests, sample for sample.
- **Inputs**: an on-screen keyboard, the computer keyboard, MIDI
  devices, a built-in sequence.
- **Interface**: UI Toolkit controls (knob, piano keyboard, wheel,
  envelope graph, scope, meter, voice lamps, and since phase 5 a
  wavetable view, a breakpoint editor and a step editor) and one panel
  shown three ways: on screen, in world space, and as the Inspector.
  Since phase 5 a panel can be generated from an instrument's parameter
  metadata and a short layout list, as the wavetable instrument's is.

### 2.3 Control beyond MIDI

A note is addressed by an identifier, not by its key, so two voices on
the same key are separate. Values are floats. Events carry a time in
sample frames. Parameters are targets that the audio thread ramps
towards, so control at the frame rate is heard as continuous. Each note
carries two expressions of its own, X and Y, which an eight-slot
modulation matrix routes with the other sources; on the on-screen
keyboard they follow a finger dragged from the key it pressed.

Since phase 4 a script, a finger or an object in the scene can shape
any voice on its own: per-voice offsets of pitch, cutoff, level, pan and
the other modulation destinations, streamed every frame and joined by
ramps on the audio thread, so six voices moved at 60 Hz stay
independent and smooth. Events can be stamped within the frame (a
physics step, a touch) and land on their sample. The engine reports back
what it does: each voice's state and measured level, timed voice
events and eight band energies, which a scene reads to draw what is
heard. A second instrument has no notes at all: a modal resonator
scraped by up to four contacts, whose speed, pressure and position
shape the sound, and struck at an exact frame. Three scenes show it: a
swarm of moving voices, a touch surface, and marbles on a wooden bar.

### 2.4 A catalogue of primitives, towards instruments

The [Design](Design.md) lists the primitives the engine is meant to
offer, in tiers: generators, filters, modulators, dynamics, nonlinear
stages, delays and reverbs, and more unusual processors. They are a
means: the unit of delivery is an instrument. Later instruments follow
the architecture of well-known synthesizers with original code, tables
and patches. The first, built in phase 5, is a wavetable instrument:
three oscillators reading band-limited tables built at import from
sixteen original recipes, with five warps, a modulation oscillator
(ring, phase, position and filter modulation), noise, feedback, two
filters in series or parallel (with comb and drive types), two inserts,
four looping breakpoint envelopes, four step or LFO modulators, eight
macros, sixteen routes, effects and an EQ, and 32 factory patches in
eight categories, each checked by sound descriptors and bounced to a
file. The second, built in phase 8, is semi-modular: three channels of
sources and effects whose places are fixed and whose contents are chosen,
envelopes of up to 64 points, samples and grains, and 32 patches, fifteen
of which go on changing after ten seconds of one note. An instrument drawn
as a graph is planned (§5).

### 2.5 A licence position

Most of the best open synthesizers are GPL. The engine core is MIT and
written from papers and permissive sources. GPL code may live only in
extension assemblies that the core never references.

### 2.6 Sound worlds played by physics

Phase 5 asked whether physics can play the instruments as a scene's
sound world. An environment kit places generators in the scene as
positioned emitters (Unity's 3D panning, one listener), switches moods
(patches, scales and colours together) and turns one energy control
that every mapping reads, bounded so that energy never raises the level
past full macros. Three environments use it: `Drift` (lanterns on a
swell and a wind chime, soothing), `Orbits` (bodies circling two
attractors that strike plates where they meet, flowing) and `Storm`
(electrodes whose discharges are arcs, and debris thrown onto struck
plates, electrifying). Every emitter's live output equals the offline
render of its recorded events, and every contact is struck at the
sample of its physics step.

## 3. How the parts fit

```mermaid
flowchart TB
    subgraph Inputs["Inputs (main thread)"]
        OK[On-screen keyboard]
        CK[Computer keyboard]
        MD[MIDI device]
        SQ[Sequence]
    end
    PN[Panel<br/>screen, world space, Inspector]
    GEN[Synth generator component<br/>on an AudioSource]
    subgraph Audio["Audio thread"]
        ENG[Engine: event queue, parameters, 8 voices]
        DSP[Primitives: oscillators, filters, envelopes, effects]
    end
    OUT[AudioSource output]

    OK --> GEN
    CK --> GEN
    MD --> GEN
    SQ --> GEN
    PN -- parameters --> GEN
    GEN -- "timed events, through a direct ring (or Unity's pipe)" --> ENG
    MD -. "MIDI thread, direct ring" .-> ENG
    ENG --> DSP
    ENG --> OUT
    ENG -. "scope, levels, voice states" .-> PN
```

Everything that plays or shapes the synth calls one component; MIDI is
read on a thread of its own and writes its notes straight to the audio
thread's ring. Each change is stamped with the time it arrived plus
8 ms and reaches the audio thread at its next block, where the engine
applies it at that exact sample. What
the engine is doing comes back for the scope, the meter and the voice
lamps.

## 4. What has been found

1. **The pipeline is an adequate host.** A complete synthesizer runs in
   a generator with no allocation on the audio thread, and a live
   performance equals its offline render bit for bit.
2. **Burst C# is fast enough.** Against the same kernels in C++ it is
   level on oscillator and filter voices (1.01), a little behind on a
   nonlinear ladder (1.23), and was behind on a delay network (2.13
   against MSVC, 1.11 against clang). The owner kept Burst. Phase 3
   found why (the compiler's vectorised address computation stalled on
   the positions stored the sample before) and, by changing only the
   C#, brought the delay network to 1.14 to 1.23 against MSVC.
3. **Latency needed a way around Unity's pipe.** Unity delivers
   messages to the audio thread 15 to 27 ms after they are sent,
   whatever the block size, so a key press reached the engine 22 to
   39 ms later. Phase 3 added a direct path that the audio thread reads
   at every block: MIDI now reaches the engine 8 ms after it arrives,
   and the keyboards 8 to 25 ms after a press (they are read once per
   frame). Whether the total to sound meets 20 ms depends on the output
   path, which is not measured yet.
4. **Eight voices are cheap.** Under 1 % of a core with the state
   variable filter, under 3 % with the ladder. The wavetable instrument is
   heavier: eight plain notes take about 4.5 % of a core, a typical
   patch with effects about 11 %, and the heaviest settings (four unison
   parts and every feature) about 60 %, all above their budgets.
5. **The interface carries over.** One UI Toolkit document serves a
   screen panel, a world-space panel and an Inspector.
6. **Control at the frame rate is smooth, up to the floor of straight
   lines.** Streams sent every frame and joined by linear ramps on the
   audio thread measure at that floor (sidebands about -64 dB on a
   level), well below plain parameter steps; the block steps of the
   engine add nothing measurable. Going lower needs a curve through the
   points, which costs a frame of delay. A stream is heard one send
   interval late on top of the scheduling margin. Events sent late in
   the frame (after the generator's send point) wait for the next
   frame's batch: inputs must send from `Update`.
7. **Physics gives the events, not the design.** In the three
   environments of phase 5 every contact was struck at the sample of
   its physics step. But free motion made poor music: orbits under
   gravity alone collapsed and had to be held to rings, and thrown
   debris reached its targets only once the floor and the plates were
   placed for it. A bouncing body strikes many times, so the number of
   strikes needs limiting too. And a scene is not its patches: `Drift`'s
   lanterns play Calm patches, yet the mix they make is brighter and
   rougher than the Calm band, played higher than the patches were
   measured and re-struck all the time.
8. **Positioned instances are affordable, and their costs add.** Unity
   spatialises a generator like any source (level and balance as
   measured, though it sums a stereo generator to mono and applies no
   Doppler), and renders every generator on one thread, so a scene's
   costs add: 24 subtractive synths take about 15 % of the audio
   block. The three environments, nine to eleven generators each, take
   16 to 19 % of a core at full energy in a Windows player, inside their
   budget, with no late event.
9. **One reverb serves a scene.** A bus that nine to eleven sources send to
   costs less than two of the reverbs it replaces, and its tail outlasts its
   sources. The level of each environment stayed within about 1 dB.
10. **An instrument can be drawn, at nearly the cost of code.** The subtractive
    voice as a graph takes 1.05 to 1.36 times the hand-written one, the
    semi-modular one 1.01 to 1.07 times, and both sound the same within −100 dB. An edit is heard
    after some 30 to 45 ms, while notes are held. What is hard is not the speed: loops that
    must stay in tune, rhythms that must let a note end, and a drawing of fifty nodes
    that must stay readable.

Every result above is by machine. On 2026-12-24 the owner said that the
current synth is tested and that its results are satisfying. That
testing included a phone and a MIDI keyboard. The total latency to the
speaker has not been measured.

## 5. Where it stands

| Phase | Dates | What it added | State |
| --- | --- | --- | --- |
| [1: pipeline probe and subtractive synth](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) | 2026-12-11 to 12 | The measurements of Unity's pipeline, the Burst against C++ comparison, the primitives, the engine, the Unity host, MIDI input | Finished. One target missed (latency) |
| [2: playable interface, presets, effects and modulation](Done/Phase2-PlayableInterfaceAndModulation.md) | 2026-12-12 to 13 | Stage A: parameter metadata and patch storage, the controls, the panel, the Inspector, the play scenes. Stage B: presets. Stage C: stereo, chorus, delay and reverb. Stage D: note expressions and the modulation matrix. Stage E: unison. Stage F: an Android build for touch | Finished. Nothing of it has been played, heard or touched yet; the APK has not been run |
| [3: latency, robustness and a phone layout](Done/Phase3-LatencyRobustnessAndPhoneLayout.md) | 2026-12-14 to 16 | An Editor that keeps time unfocused; scene builders and scene tests; the cause of the long stalls (Windows' display-off state); a phone layout; a direct path to the audio thread (8 ms) and MIDI on its own thread with hot-plug; measurements in a player; a limiter; a spare voice slot; notes kept across a reset; aliasing under -80 dB; unison in SIMD lanes; the delay network near MSVC; a scale source per slot and smooth pitch, pulse width and cutoff | Finished. The Editor latency runs are owed (they need the machine unlocked); nothing has been played, heard or run on a phone |
| [4: fine-grained control](Done/Phase4-FineGrainedControl.md) | 2026-12-16 | Per-voice offsets and continuous streams in the engine's API, the synth's state published to the scene (voice state, measured levels, timed voice events, band energies), a scraped modal resonator with no note model, scenes driven by a script, a touch surface and scene objects, and a scene menu in the Android build | Finished. All three of its criteria met by machine; nobody has listened to it or played it, and the APK of four scenes has not been run |
| [5: a wavetable instrument and environments](Done/Phase5-WavetableInstrumentAndEnvironments.md) | 2026-12-18 | A third instrument with the architecture of a modern wavetable synthesizer (three wavetable oscillators with warps, a modulation oscillator, two filters, feedback, inserts, looping breakpoint envelopes, step modulators, eight macros), a panel generated from the parameter metadata, 44 new factory patches checked by descriptors and bounced to files, and three environments, from soothing to electrifying, played by physics from positioned sources | Finished. By machine: sweeps free of aliasing up to note 84, the architecture whole, 32 patches in their windows, three environments within their cost and live equal to offline; the voice's cost budgets missed, and `Drift` outside the Calm band. Nobody has listened to it or played it, the APK of eight scenes has not been run, and the plan's defaults are not confirmed |
| [6: per-note shape and direct control](Done/Phase6-PerNoteShapeAndDirectControl.md) | Finished 2026-12-19 | A note that carries the shape of its own envelopes (stage factors on every envelope of the wavetable instrument and the subtractive synth), absolute per-voice values, streams without their interval of delay, one scene | Built and finished on 2026-12-19 at the owner's request, its defaults confirmed at its play checkpoint; the scene is `ShapePlay`. A prerequisite of [Virtual Instrument](../VirtualInstrument/Overview.md) Phase 1 |
| [7: consolidation](Done/Phase7-Consolidation.md) | 2026-12-25 | No instrument and no scene: every known issue investigated, improved within a reasonable effort and settled, the targets that were wrong corrected, and a hand-over note for the modular phase | Finished. The owner confirmed its defaults and passed its play checkpoint ("all three sound good, keep Fold at twice the rate") |
| [8: modules, effects and a semi-modular instrument](Done/Phase8-ModulesEffectsAndSemiModular.md) | 2026-12-25 | Interchangeable modules; nine new effects; a chain of effects beside any `AudioSource` and a reverb that sources share; a semi-modular instrument in the manner of ABSYNTH, with long envelopes, samples and grains, and 32 patches; a tutorial | Finished. The owner passed its two listening checkpoints ("effects sound good", "patches sound good"); the three environments on their shared reverb are still to be played, and most of its defaults are not confirmed |
| [9: a modular graph instrument](Done/Phase9-ModularGraphInstrument.md) | 2026-12-25 to 26 | Instruments, drones and effects drawn in Graph Toolkit, compiled to a program and run on the modules of phase 8, with edits heard while playing; graphs used as nodes of others; twelve example graphs, a scene that plays them, a Mac player, a [tutorial](Tutorials/ASoundGraphFromScratch.md). All in a package that the other instruments know nothing of | Finished. The owner passed the first checkpoint ("the graph looks nice and behaves as expected") and listened to the graphs at the second. Whether graphs are the way to make new instruments is open, and most of its defaults are not confirmed |

What exists today is four instruments. The first is a subtractive synthesizer with two
oscillators and noise, a state variable or ladder filter, two envelopes,
a global LFO and one per note, glide, eight voices of up to four
detuned unison voices each, stereo output
through chorus, delay and reverb, an eight-slot modulation matrix whose
routes can be scaled by a second source, with two expressions per note,
and 80 parameters, playable from four inputs
and editable from a panel, with twelve factory patches and user patches
saved as files; a script can shape each of its voices every frame. The
second is a scraped modal resonator of up to 32 modes, with three
bodies, four contacts, strikes and nine factory patches. The third is a
wavetable instrument of eight voices (§2.4) with 32 factory patches,
played by the same inputs from a generated panel. The fourth is
semi-modular, eight voices whose slots take any of nineteen sources and
inserts, with 32 factory patches. Beside them an instrument, a drone or an
effect can be drawn as a graph, and twelve are there to start from. Thirteen
effects run beside any `AudioSource`, or on a bus that sources share. Ten play scenes
play them through the keys, a script, a touch surface and physics
objects, three of them environments with moods and an energy control;
one Android build and one Windows player hold the ten play scenes,
with a menu to move between them; a phone gets layouts of its own. Live input reaches the
engine 8 ms after it arrives, a limiter holds the output under -1 dBFS,
and every scene is built by code and opened by a test.

## 6. Vision and direction

The destination is a set of instruments that a scene can play with more
nuance than a keyboard allows, and whose inner state the scene can see.

In order:

1. **Phases 2 to 5 played by the owner**, on the desktop, on an Android
   phone and from a MIDI keyboard, with satisfaction (2026-12-24). Android
   is a development aid for testing multitouch, not a target platform:
   the Mac comes first, and Windows for XR.
2. **What phase 1 measured and missed is fixed by machine**
   ([phase 3](Done/Phase3-LatencyRobustnessAndPhoneLayout.md),
   finished 2026-12-16): the long stalls are Windows' display-off state;
   input reaches the engine 8 ms after it arrives on a direct path; the
   aliasing is down to -84 dB at note 84; unison costs half what it did.
   The output side of the latency is still unmeasured.
3. **Control that MIDI cannot give**: several voices shaped continuously
   by a script, a pointer or a hand; an instrument with no notes at all,
   such as a resonator scraped at the speed of a hand; the engine's
   state read back by the scene. Built in
   [phase 4](Done/Phase4-FineGrainedControl.md) (finished 2026-12-16),
   with a script, a touch surface and scene objects as its sources. What
   comes next is open: its summary asks whether offsets should reach
   more destinations, whether streams should extrapolate, friction
   feedback on the resonator, and the hand in XR, which it left out.
4. **A wavetable instrument**: imported tables, morphing and warping,
   several oscillators, two filters, breakpoint envelopes. Built whole in
   [phase 5](Done/Phase5-WavetableInstrumentAndEnvironments.md)
   (finished 2026-12-18), in the manner of MASSIVE, with original code,
   tables and patches, and with it the scenes the owner asked for: more
   patches over wider ground, real-time control, and environments from
   soothing to electrifying in which physics plays the instruments from
   positioned sources. Its cost per voice was above its first budgets, which
   phase 7 corrected to what the voice does.
5. **A note with a shape of its own**: phase 6, planned, built and
   finished on 2026-12-19. Before it, envelopes belonged to the patch,
   so two notes of one patch rose and fell the same way. The phase
   gives each note factors on the stages of every envelope, and
   finishes two open questions of phase 4 (absolute per-voice values,
   streams without their delay), with a scene, `ShapePlay`, that lets
   them be heard. The owner asked for it as the prerequisite of
   [Virtual Instrument](../VirtualInstrument/Overview.md), a new
   section that plays the engine from touches and collisions.
6. **Consolidation**: [phase 7](Done/Phase7-Consolidation.md),
   finished on 2026-12-25. It settled the known issues, so that what
   follows starts from an engine whose limits are known numbers.
7. **Modules, effects and a semi-modular instrument**:
   [phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md),
   finished on 2026-12-25. The primitives became modules that do not know
   where they run. They serve a chain of effects beside any source, a reverb shared
   by a scene, and an instrument in the manner of ABSYNTH: three channels
   whose slots take any module, and envelopes that last minutes. Fixed
   slots are enough for it, so it does not wait for a graph. A voice made of
   modules turned out cheaper than the hand-written one (0.81 times), which is
   what the next phase rests on.
8. **Instruments described as data**:
   [phase 9](Done/Phase9-ModularGraphInstrument.md), finished on
   2026-12-26. A graph drawn in Graph Toolkit is compiled to a program, in the manner
   of the Control Signals executor, and run on the same modules, in a package
   that the other instruments know nothing of. It was to stay within 1.5 times
   the cost of hand-written code, and takes 1.01 to 1.36 times. The program
   can be exchanged while notes are held, so an instrument is drawn while it is
   heard.
9. **What comes next is not decided.** It turns on one question to the owner: are
   new instruments drawn as graphs from now on, and written by hand only where speed
   counts? The candidates are in the [Backlog](Backlog.md#4-p2-soon).

Beside that path: the bridge to Control Signals (deferred by the owner,
and kept out of phase 5, whose scenes are sound only),
XR input with a headset, and a first run on a standalone headset, where
Burst's performance and the output latency are both unknown.

## 7. Scope

In scope: the DSP primitives, voices, parameters and modulation, the
event model, the hosts (Unity's scriptable pipeline, offline rendering),
MIDI input as a harness, the interface needed to play and shape an
instrument.

Out of scope for now:

- plugin formats (VST3, CLAP, AU) and DAW integration;
- playback of large sample libraries;
- spatialisation, which stays with `AudioSource` and spatializer
  plugins;
- web builds: the scriptable pipeline does not run there;
- effects on Audio Mixer groups, which Unity does not yet allow from
  script;
- copying any commercial product's wavetables, presets, interface or
  name.

## 8. Rules the owner has set

These hold for every phase. The full list, with dates, is in the
[Design](Design.md) §13.

- The core is MIT; GPL code only in separate extension assemblies.
- The engine takes no dependency on Control Signals, and sound work
  edits and depends on none of the other sections' packages
  (`com.sonosthesia.signals*`, `com.sonosthesia.xas`,
  `com.sonosthesia.procgeo`, `com.sonosthesia.modelimporter`) or their
  assets. Until 2026-12-15 this rule read "leave the `ReactiveGeometry`
  project alone"; the projects are now one (Design §13).
- Write only what a milestone uses.
- Hearing safety comes first: a clamp and a guard in every host, a
  default master gain of -12 dB.
- Phases are implemented by agents from a written plan, and stop for
  the owner at the play checkpoints the plan names.
- **Every synth is controlled the same way**: a channel whose streams are
  its voices, and one whose streams pull together on what all voices
  share, around the rest values of the loaded patch. Macros run from −1
  to 1 around the patch's own sound, and are named with seven common
  words (`brightness`, `grit`, `motion`, `air`, `body`, `ring`, `space`)
  wherever one fits. The rules in full, for whoever makes or changes an
  instrument or a patch, are in
  [Unity/AGENTS.md](../../Unity/AGENTS.md#synth-control-rules), and the
  decisions in [Design](Design.md) §13.13. The engine and the 64 factory
  patches of the wavetable and semi-modular instruments follow them since
  2026-12-26 (§2.22 there). The channels are in a bridge package of
  [Virtual Instrument](../VirtualInstrument/Design.md#15-sound-channels), built the
  same day.
