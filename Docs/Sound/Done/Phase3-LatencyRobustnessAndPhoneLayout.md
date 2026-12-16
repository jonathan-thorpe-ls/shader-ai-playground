# Sound - Phase 3: Latency, Robustness and a Phone Layout

Implementation plan for the third phase of the sound synthesis engine:
an Editor that keeps time when it is not focused, scene builders and
scene tests, the cause of late events after main-thread stalls, a phone
layout with full settings behind a button, the input latency rework,
measurements outside the headless Editor, and the engine fixes that
phase 1 measured and missed.

**Status: planned on 2026-12-14, built from 2026-12-14 to 2026-12-16,
finished on 2026-12-16 (M9 partly done: its Editor measurements are in
the Backlog). The phase summary is at the top of §9.** Kept in `Done/`
as it was written; the current state is in [Design](../Design.md),
[Demos](../Demos.md) and the [Backlog](../Backlog.md).

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](../Design.md): §2 (what is built), §4.5 and §4.6 (gaps and
  latency), §7.4 (events and timing), §10 (measurements), §11 (known
  limitations).
- [Done/Phase2-PlayableInterfaceAndModulation.md](Phase2-PlayableInterfaceAndModulation.md):
  §3 (rules), §5 (UI Toolkit facts), §11 (the log, and "Driving the
  windowed Editor: commands that worked").
- [Done/Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md):
  §2 (rules), §10 M6, M7 and M12 (the C++ comparison and the
  thirty-minute runs), "Driving the Editor: commands that worked".
- [Demos.md](../Demos.md) and [Backlog.md](../Backlog.md).
- The repository's `AGENTS.md`, "Documentation structure". This phase
  follows it: §3, rule 9 below, says what to update and when.

Where this document and an earlier one disagree, this document wins for
phase 3, and the disagreement goes in the implementation log.

## Contents

1. [What phase 3 delivers](#1-what-phase-3-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment](#4-environment)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 3 delivers

The scope is band P2 of the [Backlog](../Backlog.md) (items 4 to 14), items
2 and 3 of band P1 (scene builders and scene tests), and the phone
layout of P1 item 1, with the owner's additions of 2026-12-14 (§2.1).

| Stage | Deliverable | Milestones | Backlog items |
| --- | --- | --- | --- |
| A | Documents and baseline; an Editor that keeps time when it is not focused; builders for every scene; tests that open every scene; the cause of late events after stalls, looked for in at most three thirty-minute runs | M0 to M4 | P1 2, 3; P2 5 |
| B | A phone layout, to test multitouch on the owner's Android phone: the keyboard fills the screen under a thin band of key information, and a button opens every setting in tabs. A measurement harness run in a windowed Editor and a Windows player (and on the phone if it is attached) | M5, M6 | P1 1 (the phone layout); P2 8 |
| C | Input latency: events stamped when they arrive, a direct queue to the audio thread, MIDI read on its own thread with hot-plug, the scheduling margin set again from measurements | M7 to M9 | P2 4, 11 |
| D | Robustness: an output limiter, a spare voice slot for steals, notes kept across an audio configuration reset | M10 to M12 | P2 9, 10, 12 |
| E | DSP quality and cost: aliasing in the top octaves, voices in SIMD groups of four, the delay network against MSVC (bounded effort) | M13 to M15 | P2 6, 7, 13 |
| F | A second source per modulation slot, and smooth (per-sample) modulation of pitch and pulse width | M16 | P2 14 |
| | Phase report and close-out | M17 | |

Not in phase 3, and not to be started: wavetables, graph-defined
instruments, new effects (shaper, compressor, plate), an effect host or
a root output host, mono and legato modes, audio-rate modulation
*sources* (oscillator FM), XR input, a Quest build, any bridge to
Control Signals, any GPL extension, `SampleScene.unity` (its fate is the
owner's decision).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-14

They are not open to reinterpretation.

| Question | Decision |
| --- | --- |
| Scope | Backlog band P2 (items 4 to 14), plus P1 items 2 (scene builders) and 3 (scene tests) |
| Running unfocused | Unity must be configured to run properly when it is not focused, before anything else is measured, to avoid false results |
| Late events after stalls (P2 5) | **At most three thirty-minute runs** in the whole phase. Try to find the cause, but do not over-invest. Record the state of each run and its late events |
| Phone layout | The owner's Android screen is small. The keys take up all the space, with a small band at the top showing the important information and a button that opens the full settings in a tabbed interface |
| Keys on the phone | Not necessarily a whole number of octaves: as many keys as fit without them becoming too small to touch conveniently |
| Android | Mostly a development aid, for testing multitouch without a multitouch screen. MIDI is not expected on it. Where an issue appears only on Android, a shortcut may be taken (a feature left out, a test skipped there), **after confirming it with the owner** (§3, rule 10) |
| Burst against MSVC on the delay network (P2 13) | Do not over-invest: look at why, and optimise reasonably |
| Documents | Updating the documents, the Backlog included, is part of each milestone's work, not left to the end (§3, rule 9) |

### 2.2 Proposed by the planner; to be confirmed by the owner

These are the defaults the plan is written with. On 2026-12-14 the
owner changed D3's key count (now in §2.1) and limited D6 to the
desktop; the rest are not confirmed. If the owner changes one, correct this table and the sections it
points to, and note the change in the log.

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | How the phone layout is chosen | Automatically, by the screen's physical size: the compact layout when the shorter side is under 9 cm; a field on the scene's component forces Full or Compact. One scene, `SynthPlay`, for every device | §5.3 |
| D2 | What the band shows | Settings button; previous, patch name (with ` *` when modified), next; octave down, the range shown (for example `C3-B4`), octave up; the eight voice lamps; a level meter; a status mark that turns amber when events have been late since the last look and shows the buffer size | §5.3 |
| D3 | Keyboard on the phone | The smallest convenient key: white keys at least 9 mm wide (the key count follows from it, §2.1). The range starts at C3 and the octave buttons in the band move it by 12 semitones. No pitch or modulation wheel on the play view: a sideways drag already bends a note (Touch Lead), and the mod wheel is in the Modulation tab | §5.3 |
| D4 | The settings tabs | Oscillators; Filter; Envelopes; LFO and voice (LFO, glide, master gain, unison); Effects; Modulation (slots, macros, LFO 2, the mod wheel); Patches (save, save as, revert, init); Status (audio configuration, late events, block cost, a button that runs the measurement of M6) | §5.3 |
| D5 | The direct queue | Built beside the pipe, with a switch on the generator for comparison. The default path is chosen by measurement at M9; the pipe stays for this phase as a fallback | §5.4 |
| D6 | MIDI input | Read on RtMidi's own callback thread, written straight to the direct queue; hot-plug checked every 2 s. Desktop only: MIDI is not expected on Android (§2.1) | §5.4 |
| D7 | The limiter | A peak limiter with instant attack and no look-ahead (no added latency), stereo-linked, ceiling -1 dBFS, release 100 ms, always on in the generator, not a patch parameter. The host's clamp stays behind it | §5.5 |
| D8 | "Audio-rate destinations" (P2 14) | Read as: the modulation of `Pitch`, `Osc2Pitch` and `PulseWidth` is interpolated per sample across the 32-frame control block, so fast routes no longer step. `Cutoff` too if its cost is acceptable (M16). Audio-rate *sources* wait for the wavetable instrument | §5.7 |
| D9 | The second source per slot | A scaling source per slot (`ModNScale`, default `None`, which scales by 1). No factory patch is changed: whether the patches route the mod wheel is the owner's check 3f | §5.7 |
| D10 | Golden renders | They stay bit-identical except in the milestones that are meant to change the output (M11, M13, and M14 if SIMD cannot be exact). There they are recorded again, by the procedure of §3, rule 4 | §3 |
| D11 | Play checkpoints | Hand-over notes at M5, M9 and M16, and the work goes on, as the owner asked for phase 2 on 2026-12-13 | §8 |
| D12 | Where the measurement harness lives | In the runtime host, started from the Status tab or by a command-line argument in a player; no new scene | §5.2 |

## 3. Rules

The rules of phases 1 and 2 still apply (phase 1 §2, phase 2 §3): work
only on the sound packages and assets of `Unity/` (`Packages/com.sonosthesia.sound*`,
the sound folders of `Assets/`, `Native/`) and `Docs/Sound/`; leave the
other sections' packages and assets alone; no dependency on Control Signals;
write only what a milestone needs; MIT with an SPDX line and an origin
comment in every source file, no GPL source followed; real-time code
rules (no allocation, lock, log or exception on the audio thread); `Dsp`
and `Engine` never use `UnityEngine.Audio`; hearing safety; do not
accept licences or install software; do not commit or push unless
asked; controls do not know the engine; model and element separate;
an agent cannot see or hear; the owner's Editor; numbers in text in the
invariant culture.

Added for phase 3:

1. **No live measurement before M1 is done.** Every live test, run and
   capture after M1 states the Editor's configuration and whether its
   window had focus. A result from an Editor that was throttled is not a
   result.
2. **Thirty-minute runs: three in the whole phase**, all spent in M4.
   Shorter runs (up to five minutes) are not limited. Do not start a
   thirty-minute run without a question it is meant to answer, written
   in the log first.
3. **Bounded effort where the owner asked for it.** M4 (late events)
   and M15 (MSVC) each have a stop rule in their milestone. When it is
   reached, record what was found and stop, whether or not the question
   is answered.
4. **Golden renders.** `GoldenRenderTests` stays bit-identical in every
   milestone except M11, M13 and, if it must, M14. In those: first
   show, with the old code, that the golden passes; then show what the
   change does to the output and nothing else (for M11, identical up to
   the first steal; for M13 and M14, the largest difference and where
   it is); then record the new hashes, with the old and new values and
   the reason in the log. Block-size invariance and live-equals-offline
   stay mandatory for every engine milestone.
5. **New parameters are appended** after the last one (`UnisonSpread`
   at the end of phase 2), never inserted. `EveryParameterHasATest`
   needs a test method named after each new one.
6. **Threads other than the main thread and the audio thread** (M7,
   M8) may not call any `UnityEngine` API, may not allocate per event,
   and never take a lock that the audio thread takes. The audio thread
   takes no lock at all.
7. **Scenes are made by the builders of M2** from M2 on. A milestone
   that changes a scene changes its builder and rebuilds the scene; it
   does not edit the scene by hand or with a throwaway script.
8. **Performance is measured in this phase** (unlike phase 2), but only
   where a milestone says so, and always with the conditions written
   beside the number: machine, Editor or player, windowed or headless,
   focus, Burst on, buffer size.
9. **Documents are part of each milestone.** Each milestone has a
   **Docs** line. The rules of the repository's `AGENTS.md` apply:
   - `Design.md` and `Demos.md` are brought up to date when a milestone
     is built, not at the end of the phase. Something built is
     described in `Design.md` as it is; a design not built yet is not
     added there.
   - `Backlog.md`: the items of §1 leave it at M0 and are replaced by a
     first item that names this plan. What a milestone finds and leaves
     open (a small fix, an unverified point, a new owner check) is added
     to the Backlog in that milestone, in its band, with its source
     ("P3" for this plan's log, with the milestone).
   - `Demos.md` says for each scene how it was last checked. A scene
     that stops working, or that a later one replaces, is marked
     **Obsolete**, not deleted.
   - `Overview.md` changes only when the direction or the phase table
     changes (M0, M17), or a finding in its §4 changes (M9, M13, M15).
   - Diagrams in Mermaid; links relative; after moving a file, search
     for its old path and fix every reference.
   - This plan holds the plan, the log and the hand-over notes. Do not
     start a second file for the phase.
10. **Android is a development aid** (owner, 2026-12-14): it is there to
    test multitouch without a multitouch screen. Do no MIDI work and
    run no MIDI checks on it. When an issue shows only on Android, a
    shortcut is allowed (leave a feature out of the Android build, skip
    a check there, a platform condition in code), but **propose it to
    the owner and wait for their confirmation** before taking it. Record
    each shortcut in the log and in `Backlog.md`.

## 4. Environment

As phase 2 §4, with these facts, checked on 2026-12-14 unless marked:

| Item | Value |
| --- | --- |
| Unity | 6000.7.0f1, terms accepted. `SoundSynthesis/` at the repository root until 2026-12-15; since then the one project `Unity/`, shared with the other sections (§9, "Between M6 and M7") |
| Player settings | Run In Background on, Visible In Background on (`ProjectSettings.asset`); VSync off in both quality levels (`QualitySettings.asset`) |
| Audio settings | 48 kHz stereo, DSP buffer 256, Enhanced foundation, output suspension off (`AudioManager.asset`) |
| RtMidi | `jp.keijiro.rtmidi` 2.2.0. `MidiIn.MessageReceived` sets a callback that RtMidi calls on its own thread, through a static bridge marked `[MonoPInvokeCallback]`, so it works under IL2CPP (read from the package source). `MidiSynthInput` does not use it: it polls once per frame |
| Native kernels | `Unity/Native/build.bat` (MSVC and clang-cl from Visual Studio 2026 Community; the path is hard-coded). The DLLs are ignored by git; rebuild them before M15 |
| Tests at the end of phase 2 | Core 297, MIDI 19, Probe 15, PlayTests 29, UI 50 (410) |
| Android | A development aid for testing multitouch; no MIDI on it (owner, 2026-12-14). Module installed with its SDK and `adb`. The owner's phone (small screen) is not yet named; whether it is attached is checked with `adb devices` at M5 and M6 |
| Machine | Intel i7-11800H, Windows 11. No `python`; `node` is available. Debug output lands in `Unity/Logs/Editor.log` (or the `-logFile` of a headless Editor) with decimal commas |

Known from phases 1 and 2:

- A headless Editor (`Unity.exe -batchmode -projectPath P -logFile F`,
  in the background, no `-quit`) keeps time and runs Play Mode; it drops
  most text glyphs, so captures need a windowed Editor.
- An unfocused windowed Editor gave 17, 2 and 15 late events in three
  short live runs (phase 2, M2). That is what M1 is for.
- A windowed `unity open` with a compile error stops at the Safe Mode
  prompt; the errors are in `Logs/Editor.log`.
- The Android build (menu **Sonosthesia > Sound > Build SynthPlay for
  Android (development)**) blocks the main thread for about ten
  minutes: start it from a script eval with `EditorApplication.delayCall`
  and poll a result file. It reserialises the URP, graphics, volume and
  multiplayer settings, puts the input actions asset among the preloaded
  assets and writes `ProjectSettings/Packages/com.unity.dedicated-server`:
  discard all of those.
- UI Toolkit has no `:last-child`. A refresh of UXML or USS in Play Mode
  reloads runtime panels and releases held notes.
- Live stereo tests read the capture with `LiveSynth.ReadStereo`.
  Parameters set at frame 0 glide from their defaults.

## 5. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices that later work
depends on. Facts marked **[memory]** were not checked by the planner
and are to be confirmed before relying on them.

### 5.1 Running unfocused (M1)

The project already asks the player to run in the background. What
still throttles an unfocused windowed Editor is not known. Candidates,
to be checked one at a time, with a measurement before and after each:

| Candidate | Where it is set | Who may change it |
| --- | --- | --- |
| The Editor's update throttling ("Interaction Mode" in Preferences, General: Default, No Throttling, Monitor Refresh Rate, Custom) **[memory]** | Editor preferences, per user, not in the project | The agent, recording the old value |
| Asset auto-refresh when the Editor regains focus or files change, and the compilation it starts ("Auto Refresh", with an option to refresh only outside Play Mode) **[memory]** | Editor preferences | The agent |
| Background work started by file changes: script compilation, Burst compilation, search indexing | Editor and package settings; also: no agent writes project files while a live run is going on | The agent |
| Windows power throttling ("efficiency mode", EcoQoS) of background processes, and the power mode | Windows settings; `powercfg /powerthrottling disable /path <Unity.exe>` needs an administrator **[memory]** | **The owner.** The agent writes down the exact steps and asks |
| Windows 11 timer resolution for windows that are hidden or covered **[memory]** | Not a setting; affects sleep-based frame pacing at `targetFrameRate` | Record only |

Settings in the project (Player, Quality, Audio) change only if the
measurement shows a need; Editor preferences may change; system settings
are the owner's. The final configuration is written into `Design.md`
§4.8 and `Demos.md` §1 so that the owner and later agents can repeat it.

### 5.2 Measurement harness (M6, used again at M9)

One runtime component, `SynthMeasurement`, in the host assembly (it
uses `SynthCapture`, which is there already). It runs, for a set time,
on the synth it is given:

- the default sequence of `SequenceSynthInput`, with arrival margins,
  late events (and their clusters), main-thread frame times and frames
  over 50 ms and 100 ms;
- 1000 live notes sent at one note-on and one note-off per frame (the
  phase 1 `LiveNoteMargin` method);
- the delay from a send to the block that applies it (phase 1,
  `MessageToAudioDelay`);
- block durations at eight ladder notes, unison 1 and unison 4;
- the audio configuration granted: sample rate, buffer size, number of
  buffers, and the measured frames per second.

It writes one line starting `M6` (or `M9`) to the log, and a JSON file
to `Application.persistentDataPath/Measurements/`. It is started by the
command-line argument `-soundMeasure <seconds>` in a player (which quits
when done), by the Status tab of the phone layout (D4), or by a test in
the Editor. The Editor tests that measure the same things keep their
code; where they and the component would duplicate a calculation, the
tests call the component's.

The live-margin and delay figures are only valid in configurations M1
has made trustworthy.

### 5.3 The phone layout (M5)

```mermaid
flowchart TB
    subgraph Play["Play view (always shown)"]
        B["Band, about 9 mm:<br/>settings, previous patch, name, next patch,<br/>octave down, range, octave up,<br/>voice lamps, meter, status"]
        K["Keyboard: as many keys as fit,<br/>every remaining pixel"]
    end
    subgraph Settings["Settings (overlay, opened by the band's button)"]
        T["Tabs: Oscillators, Filter, Envelopes, LFO and voice,<br/>Effects, Modulation, Patches, Status"]
        C["Close (and Android Back)"]
    end
    B -- opens --> Settings
    C -- closes --> Play
```

- **One document, one binding.** The compact layout is a new UXML
  document in `com.sonosthesia.sound.ui` holding the band, the keyboard
  and the settings overlay (hidden until opened). `SubtractiveSynthBinding`
  binds by element name across the whole root, so every stored parameter
  appears exactly once, in the overlay, and the binding is unchanged.
  The section markup of the desktop panel may be split into templates
  shared by both documents, provided the desktop layout stays as it is
  (its layout checks must pass unchanged).
- **Physical size.** The compact layout has its own Panel Settings,
  scaled by physical size (`PanelSettings` has a constant physical size
  mode with a reference DPI and a fallback DPI **[memory]**; confirm on
  6000.7). Targets: band about 9 mm tall; every touch target in the
  overlay at least 9 mm; the keyboard at least 80 % of the screen's
  height.
- **As many keys as fit** (§2.1, D3). The number of white keys is the
  keyboard's physical width divided by the minimum white key width
  (9 mm), rounded down; the range need not be whole octaves and may end
  on any white key. On a 6.5-inch phone in landscape (about 145 mm of
  width) that is about 16 white keys, two octaves and a bit. The count
  is worked out again when the screen size changes. This needs
  `PianoKeyboard` to take a range that is not a whole number of
  octaves (today it has `lowest-note` and `octaves`): a lowest note and
  a number of white keys, with black keys drawn correctly at both ends.
  The desktop panel keeps its four octaves.
- **Choosing the layout** (D1). A component in `SynthPlay`, with a field
  Auto, Full or Compact. Auto uses `Screen.dpi` and the screen size: the
  shorter side under 9 cm gives Compact; an unknown DPI (0) gives Full.
  The Editor uses the field to test both. The Android APK is the same
  scene.
- **The band** shows only what is needed while playing (D2), including
  the range (for example `C3-D5`). The status
  mark reads the generator's report: buffer size, and late events since
  the band last showed them.
- **The overlay's tabs** (D4) use the built-in `TabView`, as the desktop
  panel does. The Modulation tab shows the eight slots one below the
  other (source, destination, amount and its value on one row, or two
  rows if a row does not fit at the phone's width), with the macros,
  LFO 2's rate and the mod wheel. The Patches tab holds the preset
  actions; the name field of Save as uses the Android on-screen
  keyboard. The Status tab shows the M6 figures and the button that
  starts a measurement (it is empty until M6).
- **Notes and the overlay.** Opening the overlay releases nothing: held
  notes keep sounding; the keyboard is covered, so no new note starts
  under the overlay.

### 5.4 Input latency (M7 to M9)

Today an input on the main thread is stamped with the estimated engine
frame plus 1056 frames, sent through Unity's pipe, and reaches the audio
thread at the next mix cycle, 10 to 28 ms later (Design §2.3, §4.6).
Three changes, each measured on its own:

1. **Stamp at arrival.** An event is stamped with the time its input
   happened, not the time it is handled: the Input System event time
   for pointer and keyboard input (whether UI Toolkit's pointer events
   carry a usable timestamp is to be checked **[memory]**), RtMidi's
   arrival for MIDI. The time is mapped to the engine's frames by one
   clock that every thread can read: the audio thread publishes, with
   each block, its engine frame and its start in Profiler timestamp
   ticks (the clock `Process` already reads); a producer converts its
   own tick reading through a mapping smoothed over the last second, so
   that the bursts of blocks (Design §4.5, gap 10) do not make the
   estimate jump. The mapping must never go backwards; its jitter is
   measured.
2. **A direct queue.** A single-producer, single-consumer ring of
   `SynthEvent` in native memory per producer thread (one for the main
   thread, one for MIDI), which `Process` drains at the start of every
   block into the engine's `EventQueue`. It skips the wait for the next
   mix cycle. Writes and reads use `Interlocked` or `Volatile` only.
   Ownership: the generator owns the rings; they outlive every instance
   that reads them and are freed only after the instance is disposed;
   the MIDI callback is cancelled before its ring is freed (rule 6). The
   pipe path stays, behind a field on the generator (D5).
3. **MIDI on its own thread** (D6). `MidiSynthInput` uses
   `MidiIn.MessageReceived`: the parser and the mapper run on RtMidi's
   thread and write to the MIDI ring, so MIDI notes keep their time
   while the main thread stalls. What needs the main thread (the
   `NoteStarted` and `ParameterChanged` events that light keys and move
   knobs, and the patch write-back of `SetParameter`) is handed to it
   through a preallocated queue and applied in `Update`. Voice
   identifiers come from one counter shared by all threads
   (`Interlocked.Increment`). Hot-plug: every 2 s the port list is read
   again; new ports are opened, vanished ones closed, and their held
   notes released. Where the enumeration runs is decided by its
   measured cost (main thread if under 1 ms).

Then (M9) `latencyFrames` is set again from the arrival margins
measured with each path, so that no event is late in the live suite and
in five-minute runs, with the margin used stated in frames and
milliseconds. A margin that adapts at run time is built only if the
measurements show a fixed one cannot serve both the Editor and the
phone.

Unity advises against crossing threads outside the pipe **[doc]**
(Design §7.4). The safety tests of M7 and M8 are the answer this phase
gives to that advice: they are part of the result, not an extra.

### 5.5 Limiter (M10)

The last stage of the engine, after the master gain; the host's
non-finite guard and clamp stay behind it (D7). Per sample: the gain
needed is `min(1, ceiling / max(|L|, |R|))`; if it is below the current
gain, the gain drops to it at once; otherwise it rises towards 1 with a
100 ms release. When the signal stays under the ceiling the gain is
exactly 1.0, so the output is bit-identical to having no limiter and the
golden renders hold. No look-ahead, so no latency is added; the price is
some distortion on a hard transient, which only an over-loud patch
reaches. It is a `Dsp` primitive; the generator turns it on; the
offline renderer has the same option so that live equals offline.

### 5.6 Voices (M11, M12, M14)

- **Spare slot.** Nine note slots for eight notes of polyphony
  (`MaxVoices` still means sounding notes). A steal at full polyphony
  fades the stolen note in its slot while the new note starts at its own
  time in the free one; the faded slot becomes the spare. The monitor
  and the voice lamps show nine slots.
- **Across a reset.** The generator keeps, on the main thread, the notes
  it has started and not ended (identifier, pitch, velocity, X, Y); after
  a new instance starts it sends them again with the same identifiers.
  The notes start again from their attack. Notes from the MIDI thread
  are included (it records its notes through the main-thread queue).
- **SIMD.** The per-sample work of a note's unison parts (oscillators,
  noise, filter) runs four parts at a time in `float4` lanes, the parts
  of all sounding notes packed into groups of four. Per-note work
  (envelopes, modulation, smoothing) stays scalar and writes the lanes'
  coefficients once per control block. The filters come first, because
  the ladder is the cost (five times the state variable filter); the
  oscillators follow only if the filter stage gained enough (M14 stop
  rule).

### 5.7 Modulation (M16)

- **Scale source.** Each slot gains `ModNScale`, a `ModSource` whose
  value multiplies the slot's contribution: amount × source × scale.
  `None` scales by 1, so existing patches and the golden renders are
  unchanged. The mod wheel scaling LFO 1 on `Pitch` is wheel-controlled
  vibrato, as in phase 1.
- **Smooth destinations** (D8). For `Pitch`, `Osc2Pitch` and
  `PulseWidth`, the voice keeps the offset of the previous control block
  and ramps to the new one across the 32 frames: for pitch by
  interpolating the phase increment (no exponential per sample), for
  pulse width linearly. `Cutoff` is added only if interpolating the
  filter coefficients costs under 10 % on eight ladder notes with a
  cutoff route. A note with no active slot still skips all of it.
  (As built at M16: the whole increment, width or coefficient set ramps,
  not only the slot's offset; see the M16 log, Deviations.)
- The slot table gains the scale column, on the desktop Modulation page
  (its layout checks at 1920 x 1080 and 1280 x 720 must pass) and in the
  phone's Modulation tab.

## 6. Milestones

Each lists what to build, the machine checks, and the documents to
update. A capture counts as a check only when the agent has opened the
image and states what it shows. A number counts only with its
conditions (rule 8).

### Stage A: ground

#### M0: start of phase

- Run every test assembly in a headless Editor and record the counts
  (expected 410, all passing) and the golden hashes.
- Record the starting state in §9: git commit, Editor state, whether an
  Android device is attached.

**Docs:** the start-of-phase updates were made when this plan was
written (2026-12-14); M0 checks that they still hold and fixes what has
drifted:
- `Backlog.md`: P1 items 1 to 3 and P2 items 4 to 14 removed (their
  context is in this plan); the first item of §3 names this plan; the
  P2 band says its items moved into phase 3; the decision on target
  platforms records Android as a development aid; a decision row asks
  the owner to confirm §2.2.
- `Overview.md` §5: a row for phase 3, in progress; §6 items 1 and 2
  point to this plan.
- `Design.md`: the header links this plan; §2.12 and §13.2 record the
  owner's Android decision; §13.5 lists the owner's decisions for
  phase 3.
- `Demos.md` §3: MIDI is not expected on Android.

#### M1: an Editor that runs properly unfocused

§5.1. Method:

1. Build a five-minute probe: a windowed Editor, unfocused (the normal
   case while an agent drives it), plays the default sequence through
   `SequenceRun` with no Profiler, and logs frame times (median, p99,
   longest, count over 50 ms and over 100 ms) and late events. Run it
   once headless and once windowed unfocused, before any change.
2. Change one candidate of §5.1 at a time, rerunning the probe after
   each. Keep a change only if it helps or is needed for repeatability.
3. If what remains is a Windows setting, write the exact steps for the
   owner, ask, and go on with what can be done.

**Done when:** the PlayTests assembly passes three times in a row in a
windowed, unfocused Editor and the five-minute probe has no late events
there; or, if not, what still throttles the Editor is named with the
evidence and the owner has been asked for what only they can change.

**Docs:**
- `Design.md` §4.8: the Editor preferences and system settings the
  project now relies on, with the measurements before and after; §10.4
  amended (live tests no longer need a headless Editor, if true).
- `Demos.md` §1: replace "Keep the Editor focused" with what is now
  true, and how to configure an Editor to get it.
- `Backlog.md`: any setting only the owner can change goes to §1
  (owner checks) or §2 (decisions).

#### M2: scene builders

A menu item per scene, under **Sonosthesia > Sound > Scenes**, in an
Editor assembly under `SoundSynthesis/Assets/Editor/`: `SynthPlay`,
`SynthWorldSpace`, `ControlGallery`, `SubtractiveSynth`, `Probe`. Each
creates its scene from nothing through Editor APIs (no YAML written by
hand) and is idempotent. `SampleScene` is not touched.

Checks: for each scene, a structural dump (objects, components,
serialised fields that matter: references, the panel's UXML and Panel
Settings, the synth's patch) of the committed scene and of the rebuilt
one are equal, or every difference is listed and explained. Then the
committed scenes are replaced by the rebuilt ones, opened in Play Mode
in a windowed Editor and captured at 1920 x 1080; the captures are
compared with `Docs/Sound/Images`.

**Docs:**
- `Demos.md` §2: drop "None of these scenes can be rebuilt"; say how
  to rebuild each scene; §10 gains "rebuild with its builder" as a step.
- `Design.md` §11: remove the limitation "The scenes cannot be rebuilt".
- `Backlog.md`: nothing to remove (moved at M0).

#### M3: scene tests

A test class in `Sonosthesia.Sound.PlayTests`, one test per current
scene, run with the suite: open the scene, enter Play Mode, wait 60
frames, and check that no error was logged; for scenes with a synth,
that it reports blocks (`blockCounter` rising) and a note started
through its keyboard model makes an active voice; for scenes with a
panel, that the panel's root has a non-zero size and that every stored
parameter is bound once; for `Probe`, that it produces blocks;
`ControlGallery` has no synth. The tests must pass headless and
windowed unfocused.

**Docs:**
- `Demos.md` §9: the new tests and what they cover; drop "No test opens
  any of these scenes"; the status line at the top records the run.
- `Design.md` §2.1: the test counts.

#### M4: late events after main-thread stalls

The owner's rule: at most three thirty-minute runs, find the cause if
it can be found, do not over-invest, and record the state of each run
and its late events.

Before the runs:

- Add a stall record to `SequenceRun`: for every main-thread frame over
  50 ms, its start time, its length, the change in
  `GC.CollectionCount(0)`, `(1)` and `(2)` across it, whether the
  Profiler collection ran in it, whether the Editor was compiling or
  updating, whether the application had focus, and the late events that
  followed within one second. Log a summary and the twenty longest.
- Make the Profiler allocation counting in `SequenceRun` optional, off
  for these runs (allocation on the audio thread is asserted by other
  tests).
- Write in §9 the question each run is to answer.

The runs, in this order, each changed by what the previous one showed:

| Run | Configuration | Question |
| --- | --- | --- |
| 1 | Headless Editor, Profiler off, M1 configuration | Were the phase 1 stalls (up to 737 ms) the Profiler's? |
| 2 | Windowed unfocused Editor, Profiler off, M1 configuration | Does the windowed Editor stall where the headless one does not? |
| 3 | A Windows development player running the sequence through `SynthMeasurement` (§5.2; build the minimum of M6 needed for it), or a mitigation found by runs 1 and 2 | Are the stalls the Editor's at all? |

For each run record: date and time; commit; Editor or player, windowed
or headless, focus; Editor preferences and power settings; what else
was running on the machine (the agent's own processes included); frames,
longest frame, frames over 50 ms and 100 ms; late events, clusters,
latest lateness; GC collections; the stall attributions; and a verdict.

**Stop rule:** stop after the third run, or earlier as soon as the
cause is shown (a stall source that, removed, removes the late events).
Do not run a fourth. If the cause is a stall that the sequence cannot
avoid, do not hide it: the sequence's lookahead (0.1 s) stays as it is.
Propose to the owner, do not make, any change to what
`ThirtyMinuteSequenceRun` asserts.

If the related flakes recur during these runs (`LiveSequenceEqualsOfflineRender`
with late events; `MonitoredSequenceAllocatesNothingOnTheAudioThread`
not asserting late events), record them; fix the second if it is a
one-line assertion.

**Docs:**
- `Design.md` §10.3 (the "No drop-outs" row), §11 (late events) and §12
  (the drop-out risk): the finding, with the three runs summarised.
- `Backlog.md`: whatever is left (a mitigation not built, a decision on
  the test's assertion, a player measurement not taken) as items with
  source "P3, M4"; small fixes found.

### Stage B: the phone

#### M5: phone layout and tabbed settings

§5.3, D1 to D4. The compact document, its Panel Settings, the layout
chooser in `SynthPlay` (through its builder), the overlay with its
tabs, the band, Android Back closing the overlay.

Checks:
- the compact layout binds every stored parameter exactly once, and the
  desktop panel's binding tests still pass;
- opening and closing the overlay keeps held notes sounding; no new note
  starts under the open overlay;
- the octave buttons move the range; notes held across an octave change
  keep their pitch;
- `PianoKeyboard`'s model with a range that is not whole octaves (for
  example 16 white keys from C, and 11 from F): the key under a point
  for white and black keys at both ends, velocity, two pointers on one
  key; the existing keyboard tests unchanged;
- the key count: at each phone shape below, every white key is at least
  9 mm wide and one more would be narrower;
- the chooser picks Compact and Full at simulated DPIs and sizes on
  both sides of 9 cm;
- layouts in the Editor, forced Compact, at 2400 x 1080, 2340 x 1080 and
  1600 x 720 with the DPI of a 6.5-inch phone: nothing outside the
  screen or overlapping, the band near 9 mm, the keyboard at least 80 %
  of the height, every overlay tab fitting with targets of at least
  9 mm; captures of the play view, three tabs and the overlay over held
  notes;
- the desktop layouts (1920 x 1080, 1280 x 720) unchanged;
- the APK builds. If a device is attached (`adb devices`), install it,
  start it, and read the log for the audio configuration and errors.
  The agent does not judge feel or sound. An issue seen only on Android
  follows rule 10: propose a shortcut and wait for the owner.

**Hand-over note** (checkpoint, §8): how to install, what to try.

**Docs:**
- `Demos.md` §3, "On an Android device": the phone layout, how the
  layout is chosen, a capture, the band and the tabs; how it was last
  checked.
- `Design.md` §2.7 (the compact document, its binding, the chooser) and
  §2.12 (the phone); §11 (the 3 mm knob limitation replaced by what is
  now true); a row in §13.4 for each choice made.
- `Backlog.md` §1: a new owner check, "Play the phone layout", replacing
  the parts of check 3h it covers; name the device when the owner does.

#### M6: measurements outside the headless Editor

§5.2, D12. Build `SynthMeasurement` and the Status tab's use of it.
Run it, each for five minutes, in:

1. a headless Editor (the reference, comparable with phases 1 and 2);
2. a windowed unfocused Editor with the M1 configuration;
3. a windowed Editor under load: the same, with the `SynthPlay` panel
   drawn at 1920 x 1080;
4. a Windows development player of `SynthPlay` with `-soundMeasure 300`
   (if the Windows build support needed is missing, say so and ask the
   owner);
5. optionally, the Android phone, if attached (it is a development aid,
   so skip this without asking when no device is there): install, start the measurement from
   the command line through `adb shell am start` with the argument
   passed as an intent extra if Unity's player reads it **[memory]**,
   otherwise ask the owner to press the Status tab's button; read the
   result with `adb logcat` or `adb pull`.

Check that the component's figures in configuration 1 agree with the
existing Editor tests' (`MessageToAudioDelay`, `LiveNoteMargin`,
`LiveBlockDuration`) within their run-to-run variation.

**Docs:**
- `Design.md` §10: a new subsection with one table, a column per
  configuration; §4.4 (the Android row) and §2.12 (what is now known on
  the device); §11 updated where a limit was measured.
- `Demos.md` §3: the Status tab.
- `Backlog.md`: configurations not measured (for example the phone, if
  not attached) stay as owner checks or items.

### Stage C: latency

#### M7: stamped arrival and the direct queue

§5.4 points 1 and 2, for the inputs on the main thread (on-screen
keyboard, computer keyboard, the sequence, parameter changes).

Checks:
- the clock mapping is monotonic; its jitter against the audio thread's
  own block clock, measured over five minutes;
- with the ring: every event lands on its frame; live equals offline
  (with effects, slots, expressions and unison, as phase 2); block-size
  invariance unchanged;
- arrival margins and send-to-apply delay with the pipe and with the
  ring, same session, same configuration;
- safety: a producer writing at 1 kHz while instances are created and
  disposed (component disabled and enabled, `AudioSettings.Reset`, Play
  Mode exit) for two minutes: no crash, no event lost except those
  written while no instance existed (counted), 0 `GC.Alloc` on the audio
  thread;
- the pipe path still passes every existing test.

**Docs:**
- `Design.md` §2.3 (the sequence diagram gains the ring path), §2.8,
  §7.4 (the direct queue moves from "to be tested" to built, with the
  measurements), §10.2; §13.4 rows for the choices.
- `Backlog.md`: anything about thread safety that was not proven.

#### M8: MIDI on its own thread, and hot-plug

§5.4 point 3, D6. Desktop only: MIDI is not expected on Android
(rule 10); if the MIDI component causes trouble in the Android build,
propose leaving it out of that build. Checks, with a fake port source
standing in for RtMidi where a device would be needed:
- a MIDI note sent while the main thread sleeps 300 ms is on time;
- keys light and knobs move for MIDI input, as before;
- voice identifiers stay unique under notes from the MIDI thread and the
  on-screen keyboard at once;
- disabling the component releases its notes and no callback runs after
  it; the parser and mapper allocate nothing per message;
- hot-plug: a port added to the fake source is opened within 2 s; one
  removed is closed and its held notes released; the enumeration's cost
  on the real RtMidi, measured;
- every MIDI test still passes.

**Docs:**
- `Design.md` §2.8 (the MIDI row), §7.8, §11 (remove "MIDI ports are
  opened when the component is enabled").
- `Demos.md` §1 (a device plugged in after the scene starts is now
  seen) and §3.
- `Backlog.md` §1: an owner check, "plug a MIDI keyboard in while
  playing, and play it while the Editor is busy".

#### M9: the margin, and the latency again

§5.4, last paragraph. Choose the default path (D5) and `latencyFrames`
from the margins of M7 and M8 in configurations 1 to 3 of M6 (and 4, 5
if available). Then rerun `SynthMeasurement` in each configuration and
the live suite three times windowed unfocused.

**Done when:** no event is late in those runs, and the input-to-engine
latency and its jitter are stated per configuration against the target
(20 ms to sound, under 3 ms of jitter, Design §4.6). The output path is
still the owner's loopback check.

**Hand-over note** (checkpoint): play from the on-screen keyboard and
from MIDI; the loopback measurement.

**Docs:**
- `Design.md` §2.3 (the new margin), §3 finding 6, §4.6, §10.3 (the
  latency row), §11 (the latency limitation), §13.4.
- `Overview.md` §4 finding 3, if the numbers changed.
- `Backlog.md`: P2 4 gone (moved at M0); what remains (an adaptive
  margin, the output path) added with source "P3, M9"; owner check 6
  ("latency by feel") reworded for the new figures.

### Stage D: robustness

#### M10: output limiter

§5.5, D7. First, offline: how loud the worst case gets with no limiter
(eight saw notes, delay feedback 95 % mix 1, reverb 10 s mix 1, master
gain 0 dB): peak and how long it stays over 0 dBFS. Then the limiter.

Checks: no output sample above the ceiling for that case and for a
full-scale square; transparent under the ceiling (golden bit-identical);
release time measured; block-size invariance and live equals offline
with the limiter working; no allocation; the speed test's figure.

**Docs:**
- `Design.md` §1 principle 9, §2.10 (the signal path line), §2.13 and
  §11 (remove "a clamp, not a limiter"), §12 (the hearing-safety risk),
  §10 (the worst-case figure).
- `Demos.md` §1 (the volume warning updated, not removed).
- `Backlog.md` §1: an owner check, "listen to the limiter on a loud
  patch".

#### M11: a spare slot for steals

§5.6. Checks: at full polyphony a new note sounds from its own frame
(not 5 ms later) while the stolen one fades; nine slots never run more
than eight notes plus one fading; the voice lamps show nine; the golden
procedure of rule 4 (identical up to the first steal of each golden
sequence); block-size invariance; live equals offline; the speed test's
worst case (nine slots during a steal).

**Docs:**
- `Design.md` §2.6 (the state diagram and text), §7.5, §11 (remove the
  5 ms delay); `Demos.md` §3 ("play nine notes to see a steal").

#### M12: notes across an audio configuration reset

§5.6. Checks: three notes held (one from the on-screen keyboard, one
from the computer keyboard, one from the fake MIDI source), then
`AudioSettings.Reset`: after it, three voices sound with the same
identifiers and their releases end them; a note released during the
reset is not restarted; expressions are restored.

**Docs:** `Design.md` §4.5 gap 9 (what the generator now does), §11
(remove the limitation); `Backlog.md` §1, check 10 (change the output
device while playing) gains "held notes should continue".

### Stage E: DSP quality and cost

#### M13: aliasing in the top octaves

Target: no non-harmonic component above -60 dB below 10 kHz up to note
84 (the phase 1 target), and the figures above it reported. In order,
stopping at the first that meets it:

1. a higher-order polynomial BLEP (for example the integrated
   polynomial correction of Välimäki, Pekonen and Nam, 2012), written
   from the paper;
2. 2x oversampling of the oscillators with a polyphase half-band IIR
   (de Soras, HIIR, WTFPL: may be ported with its notice), for notes
   above a threshold, crossfaded so a glide across it does not click.

Checks: `SynthAliasingTests` table before and after; cost per voice
(the speed tests), eight SVF voices still under 5 % of a core; the
golden procedure of rule 4; block-size invariance; live equals offline.

**Docs:** `Design.md` §2.6 (the oscillator), §8.1 and §8.2 (built),
§10.3 (the aliasing row), §11, §13.4 (the rejected option and why);
`Overview.md` §6 item 2 if the aliasing is fixed; `Backlog.md` §1 check
7 reworded ("listen to high notes").

#### M14: voices in SIMD groups

§5.6. The filter stage first (state variable filter and ladder over
four parts), then the oscillators and noise if the stop rule allows.

Speed cases, before and after, same session: eight ladder notes at
unison 1 and at unison 4; eight SVF notes at unison 1; the effects case.

**Stop rule:** if the filter stage gives less than 1.5 x on eight
ladder notes at unison 4, stop there, keep it only if no case got
slower, and record. Otherwise go on to the oscillators. Target: 2 x or
better at unison 4 with the ladder; no case slower than 0.95 x.

Checks: output bit-identical to the scalar code if Burst allows it;
otherwise the golden procedure of rule 4, with the largest difference
under 1e-6; block-size invariance; live equals offline; unison and
modulation tests unchanged.

**Docs:** `Design.md` §2.6 (the unison text), §7.2 ("voices in SIMD
lanes" moves to built, or what was built), §10 (the speed figures),
§11 (the cost limitations), §13.4.

#### M15: the delay network against MSVC

The owner's rule: do not over-invest; look at why, optimise reasonably.
Rebuild the native kernels (`Native/build.bat`).

1. Compare the inner loop of K3: MSVC's listing (`/FAs`) of the scalar
   kernel against Burst's assembly of the C# kernel (Burst Inspector, or
   the Burst disassembly in the Editor log). Write down where the
   instruction counts differ: loads and stores of the delay positions,
   index wrapping, spills, the Hadamard mix.
2. Try at most three changes to the C# kernel, guided by step 1 (for
   example positions in locals rather than fields, `[NoAlias]` pointers
   per line, a power-of-two mask instead of a modulo), each measured
   with the `M6Perf` throughput test.
3. If one is at least 1.2 x faster and its output is identical, or
   within 1e-7 with the reverb's tests passing, apply the same change to
   `FdnReverb` and record the effects speed figure.

**Stop rule:** after step 3, or after one working session, whichever
comes first. The C++ kernels are changed only to keep the comparison
like for like.

**Docs:** `Design.md` §4.4 (the throughput row), §10.1 (the
explanation, or what was tried), §13.4; `Overview.md` §4 finding 2 if
the ratio changed.

### Stage F: modulation

#### M16: a second source per slot, and smooth destinations

§5.7, D8 and D9. The eight `ModNScale` parameters (appended), the
evaluation, the interpolated destinations, the scale column on both
panels.

Checks: golden equality with no slot active; with every scale at `None`
the phase 2 modulation tests pass unchanged; mod wheel × LFO 1 on
`Pitch` gives vibrato whose depth follows the wheel (measured at 0, 0.5,
1); with LFO 2 at 50 Hz on `Pitch`, the instantaneous frequency has no
step at the 32-frame boundaries (the largest frame-to-frame change of
the phase increment against before); `Cutoff` interpolation's cost,
measured, and the decision taken by §5.7's rule; block-size invariance;
live equals offline; the 24 + 8 slot parameters bound once in each
layout; desktop Modulation page at 1920 x 1080 and 1280 x 720, phone tab
at 2400 x 1080: nothing outside, no overlap; captures.

**Hand-over note** (checkpoint): wheel vibrato, fast LFO routes.

**Docs:** `Design.md` §2.9 (the parameter count), §2.11 (the slot text,
the diagram, "the mod wheel is now only a source"), §2.13, §7.3, §11
(the mod wheel and control-rate limitations); `Demos.md` §3 (the table,
the mod wheel row and its picture); `Backlog.md` §1 check 3f reworded
(the route now exists; the patches still do not use it).

#### M17: phase report and close-out

Write the phase summary at the top of §9: what was built, each owner
check and its state, deviations, the measurements against the targets,
and what phase 4 should reconsider.

**Docs** (the repository's `AGENTS.md`, rule 3, in the same change):
- move this plan to `Done/`, keeping its name; fix every link to it
  (search the repository for `Phase3-LatencyRobustnessAndPhoneLayout`);
- `Design.md`: read it through against the code; the status line at the
  top, the test counts (§2.1), §13.4;
- `Demos.md`: every scene checked (open, Play Mode, capture where the
  picture changed) and the status line dated; the APK rebuilt and
  whether it was run on a device;
- `Backlog.md`: the first item (this plan) removed; what the phase left
  open, deferred or unverified added in its band, with source "P3"; the
  owner checks of §7 that are still open;
- `Overview.md`: the phase table (phase 3 finished, with its dates), §4
  and §6 where the direction changed.

## 7. Checks only the owner can make

List these in the log as open until the owner reports. Do not mark one
as passed on the owner's behalf. At each milestone that names one, add
it to `Backlog.md` §1 (rule 9).

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D12 (§2.2); D3 was rewritten from the owner's word on key count, its 9 mm minimum is still a default |
| M1 | Any Windows setting the agent could not change (power throttling, power mode) |
| M5 | Name the phone; install the APK; play the phone layout: the band's size and content, the keys (how many fit, whether 9 mm is comfortable, velocity by height, several fingers, two on one key), the overlay and its tabs by touch, Save as with the on-screen keyboard. This covers most of the old check 3h |
| M5 onwards | Confirm or refuse each Android-only shortcut the agent proposes (rule 10) |
| M6 | Optional: on the phone, if it was not attached, run the measurement from the Status tab and send the result |
| M8 | Plug a MIDI keyboard in while a scene plays; play it while the Editor is busy (for example while it compiles) |
| M9 | Play from the on-screen keyboard and from MIDI: is the latency acceptable by feel? The loopback measurement (Backlog check 9), now with the new margin |
| M10 | Listen to the limiter on a loud patch (delay and reverb at their largest) |
| M13 | Listen to high saw notes with the filter open (Backlog check 7) |
| M16 | Mod wheel vibrato; fast LFO 2 on pitch and pulse width. Whether the factory patches should route the mod wheel (Backlog check 3f) |

The phase 2 checks in `Backlog.md` §1 stay open alongside these.

## 8. Working method and hand-over

As phase 2 §10, with these changes.

- **Starting.** Read §9 for the first milestone not marked done. If an
  Editor is open on `Unity/`, follow the owner's Editor rule
  (phase 2 §3, rule 6). Since 2026-12-15 the project is shared with the
  other sections, so an open Editor may be another session's: use it,
  never start a second one, and do not run a live measurement while
  another session is driving it.
- **Order.** Milestones run in order. M2 and M3 may swap. M15 does not
  depend on the others and may be done at any point after M1. M10 to
  M12 may be done in any order.
- **Checkpoints** (D11). At M5, M9 and M16, write the hand-over note
  (which scene or build to open, what to try, what is known not to
  work, the open owner checks) and go on, unless the owner has asked to
  stop.
- **Commits.** Only when the owner asks. If asked to commit per stage
  (as in phase 2), commit the sound files of `Unity/` and `Docs/Sound/`
  only.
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
  stop and ask the owner. A default of §2.2 may be changed by the
  owner at any time; the agent changes one only with the owner's word.

## 9. Implementation log

### Phase summary (2026-12-16)

Phase 3 was built from 2026-12-14 to 2026-12-16: M0 to M8 and M10 to
M17 done, M9 partly done. Nothing of it is committed; the owner has not
asked. What M9 left (its Editor measurements and the live suite three
times) needs the machine unlocked and is in `Backlog.md` §3.

**What was built**, by stage:

| Stage | Built |
| --- | --- |
| A | The Editor keeps time unfocused (Interaction Mode No Throttling; phase 2's late events were the 1056-frame margin, not focus). Builders for the five scenes (**Sonosthesia > Sound > Scenes**). `SceneTests`, which opens each scene in Play Mode. The stalls of up to 845 ms come with Windows' display-off state on an unattended machine (three 30-minute runs; none had a late event) |
| B | The phone layout of `SynthPlay`: a 9 mm band, as many 9 mm keys as fit (sixteen on a 6.5-inch phone), every setting in eight tabs behind a button, chosen by the screen's physical size. `SynthMeasurement` in the host, run from the Status tab or a player's command line. Finding: in a locked session the Editor stalls every few seconds and live tests fail; a player does not |
| C | The direct path: events stamped at arrival, a clock under a sequence lock, two single-producer rings tagged by instance; the default since M9, 384 frames (8 ms) after arrival, never less than 384 after now. MIDI parsed on RtMidi's thread, ports rescanned every 2 s |
| D | A peak limiter at -1 dBFS, always on. Nine note slots for eight notes, so a steal no longer delays the new note. Held notes sent again to a new instance after an audio reset |
| E | A four-sample PolyBLEP for saw and pulse. The unison parts of a note in `float4` lanes. The probe's delay network rewritten so Burst no longer stalls on its stored positions |
| F | A scale source per modulation slot (`ModNScale`, 80 parameters); pitch, pulse width and cutoff ramped per sample while a slot routes to them |

**Against the targets** (machine-measured; the conditions are in each
milestone's entry):

| Target | Result |
| --- | --- |
| PlayTests three times in a row, windowed and unfocused (M1) | Met: 29, 29, 29 after one test's margin was doubled |
| Late events after stalls: find the cause in at most three runs (M4) | The stalls follow the display-off state; no late event in any run. Three runs, no fourth |
| Phone: band about 9 mm, targets at least 9 mm, keyboard at least 80 % of the height (M5) | Band 9.0 mm, keys 9.2 to 9.3 mm, keyboard 84 %, every target at least 9 mm, at three simulated phone sizes in the Editor. Not on a phone |
| Input to engine: 20 ms to sound, under 3 ms of jitter (M9) | MIDI reaches the engine 8 ms after arrival, constant; the keyboards 8 to 25 ms after a press (read once per frame: a frame of jitter, over the 3 ms). The output path is not measured (the owner's loopback check), so "to sound" is not known. In a player, 0 late events at 384 frames ahead (smallest margin 148 frames). The Editor configurations were not measured (machine locked) |
| The limiter holds the ceiling (M10) | +25.9 dBFS in, 0.891251 (−1 dBFS) out; transparent below the ceiling |
| A steal does not delay the new note (M11) | The new note starts on its own frame; nine slots cost 33.6 times real time with a steal every 5 ms |
| Aliasing under −60 dB below 10 kHz up to note 84 (M13) | −83.9 dB at note 84 (before −58.0), −81.8 at 96; the top octave loses 5.7 dB near 15 kHz |
| 2 × at unison 4 with the ladder, no case under 0.95 × (M14) | 1.96 to 2.03 ×; no case slower (unison 1 at 0.99 ×) |
| Delay network against MSVC, bounded effort (M15) | 2.19 × slower → 1.14 to 1.23 × (two changes to the C#; output unchanged) |
| No step at the control blocks for a 50 Hz LFO on pitch; cutoff ramp under 10 % (M16) | The largest change per frame 32 times smaller; cutoff ramp 2.9 %, pitch 1.8 % |

**Tests at the close:** core 355, UI 68, MIDI 21, Probe 15, and of
PlayTests `SceneTests` 6 and the golden renders 3, passed (windowed
Editor, machine locked). The Windows player and the APK were rebuilt;
the player, run with its defaults, had no late event; the APK was not
run (no device). PlayTests (49) last passed whole at
M7 (42 then), on an unlocked machine; the tests added since (M8, M10,
M12) and the golden renders (recorded again at M11 and M13) passed on
their own, and the live tests fail while the machine is locked, as they
did at M8.

**Owner checks** (§7): none has been reported. All are open and in
`Backlog.md` §1: the defaults D1 to D12 (§2.2); the phone (3i, with the
APK, 3h); MIDI hot-plug and a busy Editor (3j); latency by feel and the
loopback (6, 9); the limiter (3k); high notes (7); wheel vibrato and
fast routes (3l); whether the patches route the wheel (3f). No
Android-only shortcut was proposed (rule 10), so none awaits the owner.

**Main deviations** (each in its milestone's entry): M4's run 2 was
focused and run 3 was a display-on headless run instead of a player;
M9 added a floor (`directMarginFrames`) the plan did not have, and
measured only the player; M14 put the parts of each note in lanes, not
the parts of all notes; M15 changed the C++ K1 kernel to keep the
comparison like for like and left `FdnReverb` alone; M16 ramps the
whole increment or coefficient set, not only the slot's offset.

**What phase 4 should reconsider** (its §4.2 was written at M6):
- "The margin" is now the direct path's: 384 frames (8 ms) from
  arrival, with a floor of 384 after now; the pipe keeps 1056 frames
  and is no longer the default.
- The held-note table of M12 holds identifier, pitch, velocity, X, Y
  and the instance it was sent to, as phase 4 expects.
- M14's lanes are the unison parts of one note; notes stay scalar.
  Since M16 the voice writes the oscillators' increments, the pulse
  width and the filter's coefficients **per sample** while a slot routes
  to them, not once per block. Phase 4's per-voice offsets on `Pitch`,
  `Osc2Pitch`, `PulseWidth` or `Cutoff` must switch these ramps on too
  (`pitchRouted`, `widthRouted`, `cutoffRouted` in
  `SubtractiveVoice.Update`), or they will step at the block edges.
- M16 ramps `Cutoff` as well as the three destinations phase 4 lists.
- Live measurements in the Editor need the machine unlocked (no
  `LogonUI`); a Windows player does not stall when it is locked, and
  Game view captures work either way.
- The golden hashes are those recorded at M13.

State at hand-over (2026-12-14): phase 2 is finished and committed
(`6e1c8ed`), and the XAS change `cc0e4f1` is the latest commit on `dev`.
No Editor was checked for being open on `SoundSynthesis`. No Android
device was checked for.

2026-12-14, after the first draft: the owner set the phone keyboard to
as many keys as fit at a convenient touch size (D3 rewritten), and
Android to a development aid for multitouch with no MIDI, shortcuts for
Android-only issues allowed after confirming with them (§2.1, rule 10).
The start-of-phase document updates of M0 were made the same day. The
other defaults of §2.2 are not yet confirmed.

### M0: start of phase (2026-12-14)  Done
Built: nothing.
Verified by machine: a headless Editor (6000.7.0f1, `-batchmode`, no
window, so no focus question) on commit `48c975e` (`dev`, clean tree):
Core 297, MIDI 19, Probe 15 (the native DLLs are present), UI 50,
PlayTests 29: 410, all passing, as expected. The golden hashes are
those recorded from `ebb8bdf`: `0x706442A4928C0968` (block-invariance
sequence, at host blocks 256 and 37) and `0xED8137506AA64ACC` (the
default loop of `SequenceSynthInput`), both channels.
Starting state: no Editor was open on `SoundSynthesis` before this
session started one; `adb devices` lists no device (none attached).
Docs: the start-of-phase updates were checked and still hold
(`Backlog.md` §2 and §3, `Overview.md` §5 and §6, `Design.md` header,
§2.12, §13.2, §13.5, `Demos.md` §3). Nothing changed.
Owner checks open: D1 to D12 (§2.2).
Deviations: none.
Notes for the next milestone: the scratch helper that drives the Editor
lives outside the repository; its commands are those of the phase 1 and
phase 2 logs.

### M1: an Editor that runs properly unfocused (2026-12-14)  Done
Built: `Runtime/Unity/FrameRecorder.cs` (every main-thread frame into a
preallocated array: length, Editor flags, GC collections, the synth's
late count; stalls over a threshold with the late events of the next
second; summaries in the invariant culture). `SynthHostTests.SequenceRun`
takes `profile` (the Profiler counting is now optional) and records
every frame through it, logging the stalls over 50 ms with their
attributions (GC, Profiler collection, compiling or refreshing, focus)
and the twenty longest; `FiveMinuteProbe` (explicit, category
`M1Probe`), the probe of this milestone; `EditorDescription` (the
Editor's configuration for a log line); `EditorProcessQoS` (reads, and
can set, the process's Windows power-throttling state);
`SynthHostTests.Inv` formats log text invariantly.
Verified by machine (2026-12-14, machine on mains, power plan "High
performance", nothing else running but this agent's shell):
- Probe, headless: 18 001 frames over 300.2 s, median 16.63 ms, p99
  17.65, longest 23.8, 0 over 50 ms; 0 late; GC 4/4/4; 48 002 frames/s.
- Probe, windowed, unfocused for all 18 008 frames, Interaction Mode
  No Throttling (`InteractionMode` 1, `ApplicationIdleTime` 0, already
  set in this user's preferences before the phase): median 16.62, p99
  18.58, longest 38.2 ms, 0 over 50 ms, 0 late.
- Probe, windowed, unfocused, Interaction Mode Default (set for this
  run, then restored to No Throttling): longest 129.8 ms, 2 frames over
  100 ms (back to back at 259 s, no GC, no compile), 0 late.
- Power throttling: `GetProcessInformation` gives control 0x0, state
  0x0 (Windows decides). No frame suggested throttling, so the opt-out
  of `EditorProcessQoS.SetOptOut` was not tried; no Windows setting is
  needed from the owner.
- PlayTests, windowed, unfocused, three runs: 29, 28 (one failure), 29.
  The failure: `LiveSequenceWithModulationAndExpressionsEqualsOfflineRenderOnBothChannels`
  with 7 late events. Its expressions are sent "now" from the main
  thread. In the same Editor, `MessageToAudioDelay` gave 4.00 to 23.98
  ms, median 17.22, p99 23.26; `LiveNoteMargin` gave a smallest margin
  of 32 frames over 1000 notes (median 544), 0 late. The margin of 1056
  frames is on the edge, focused or not; that is M9's subject. The test
  now uses twice the generator's latency (it tests equality, not the
  margin). After that, three runs in a row: 29, 29, 29.
- `MonitoredSequenceAllocatesNothingOnTheAudioThread` logged 1 late
  event (margins -224 and -480) in two runs; it runs the Profiler and
  does not assert late events (Backlog small fix, left for M4).
Captures: none.
Docs: `Design.md` §4.8 (running unfocused: the table, what the project
relies on, the cause of phase 2's late events), §10.4 (the headless
rule replaced); `Demos.md` §1 (focus no longer needed; the preference
to set), §9 (the live tests pass windowed).
Owner checks open: none new.
Deviations: the done-when's "three runs in a row" needed a change to
one test (twice the margin), because the cause was the margin, not the
Editor. Auto Refresh was not changed (`kAutoRefreshMode` 1): Editor
preferences are shared by every project of this user, a ReactiveGeometry
session may rely on them, and the probe showed no need; the rule "no
file written during a live run" covers it.
Notes for the next milestone: open the windowed Editor with
`unity open`; it was unfocused for every run above without any action
(the agent's terminal keeps focus).

### M2: scene builders (2026-12-14)  Done
Built: `Assets/Editor/SoundSceneBuilders.cs` (Assembly-CSharp-Editor):
menu items **Sonosthesia > Sound > Scenes > SynthPlay, SynthWorldSpace,
ControlGallery, SubtractiveSynth, Probe** and **Build All**. Each opens an
empty scene, creates the objects and components through Editor and
component APIs (no YAML), loads its assets after the scene exists, and
saves over `Assets/Scenes/<name>.unity` (the `.meta` and GUID kept). The
five scenes were rebuilt with them and replace the committed ones.
`SampleScene` is not touched.
Verified by machine (windowed Editor, unfocused):
- A structural dump (every object, its tag, layer and activity, every
  component and every visible serialised field, references as asset
  paths or scene paths, the render settings, and the generator's patch
  resolved to its 72 values) of the five committed scenes and of the
  rebuilt ones. Equal, except one difference, in the three scenes with a
  synth: the generator's `initialPatch.entries` has 70 entries (a new
  component's `SynthPatch.CreateDefault()`: every persisted parameter)
  where the committed scenes had 26 (the default of phase 1). The
  resolved values are identical, so the synth starts the same.
- Idempotence: built twice, the two dumps are identical byte for byte.
  The scene files differ between builds only in Unity's local file
  identifiers.
Captures: `SynthPlay`, `SynthWorldSpace` and `ControlGallery` in Play
Mode at 1920 × 1080. `SynthPlay`: the panel as in
`Images/phase2-synthplay.png` (same sections, tabs and keyboard
geometry), with Init's values and a silent scope. `ControlGallery`: the
same controls and states as `Images/phase2-gallery.png`.
`SynthWorldSpace`: both panels where `Images/phase2-worldspace.png` has
them; that picture predates the preset bar, the effects and the unison
section, which the capture shows, so it was replaced by
`Images/phase3-worldspace.png`. `SubtractiveSynth` and `Probe` draw
nothing; they are covered by the dump and by M3.
Docs: `Demos.md` §2 (how to rebuild each scene; the patch difference),
§4 (the new picture), §10 (rebuild as a step); `Design.md` §2.1 (the
builders), §11 (the limitation removed).
Owner checks open: none new.
Deviations: none.
Notes for the next milestone: a builder that a later milestone changes
(M5: `SynthPlay`'s layout chooser) is run with
`SoundSceneBuilders.BuildSynthPlay()` from a script eval; check its dump
against the previous one.

### M3: scene tests (2026-12-14)  Done
Built: `SceneTests` in `Sonosthesia.Sound.PlayTests`
(`Packages/com.sonosthesia.sound/Tests/PlayMode/SceneTests.cs`), one
test per current scene: `SynthPlayWorks`, `SynthWorldSpaceWorks`,
`SubtractiveSynthWorks`, `ProbeWorks`, `ControlGalleryWorks`. Each opens
the scene, enters Play Mode, waits 60 frames, runs its checks (as
`Demos.md` §9 lists), leaves Play Mode, and then fails on a failed check
or on an error, exception or assertion logged meanwhile. The test
assembly now references `Sonosthesia.Sound.UI`, `.UI.Synth` and
`.Probe`.
Verified by machine:
- Windowed Editor, unfocused (opened with `unity open`, Interaction Mode
  No Throttling): `SceneTests` 5 of 5; then the whole of `PlayTests`
  34 of 34.
- Headless Editor: `PlayTests` 34 of 34; core 297, MIDI 19, Probe 15,
  UI 50: 415 of 415.
- A check made to fail on purpose (`ProbeWorks` expecting no probe)
  failed the test, and the Editor was out of Play Mode afterwards.
Captures: none (the tests replace none of M2's captures).
Docs: `Demos.md` status line and §9 (the scene tests; "No test opens any
of these scenes" removed); `Design.md` §2.1 (the counts and the new
references of `PlayTests`).
Owner checks open: none new.
Deviations:
- `SubtractiveSynth` has no on-screen keyboard and its computer-keyboard
  input reads the Input System: its note is started through the
  generator's `NoteOn`, as that input would. Simulating a key press would
  need the Input System's test fixture; not worth it for this check.
- `ControlGallery`'s root is read through `PanelRenderer`'s internal
  `rootVisualElement` (reflection, Unity 6000.7): the public route is a
  reload callback, which has run before the test can register one.
  Toggling the renderer off and on did not call the callback again. The
  test says so if a Unity upgrade removes the property.
Notes for the next milestone: `EnterPlayMode` and `ExitPlayMode` act only
when the test's own enumerator yields them, not a nested one (a first
draft had them in a helper and never entered Play Mode). The audio
output starts some frames after Play Mode: the block checks wait up to
5 s for the first block.

### M4: late events after main-thread stalls (2026-12-14)  Done
Before the runs: the stall record and the optional Profiler were built
at M1 (`FrameRecorder`, `SequenceRun(..., profile)`). The runs use a new
explicit test, `SynthHostTests.ThirtyMinuteStallRun` (category
`M4Long`): `SequenceRun` for 1 800 s with the Profiler off, logging the
Editor's configuration first and asserting only that the run completed.
`ThirtyMinuteSequenceRun` is unchanged.

Questions, written before each run:
- Run 1 (headless Editor, Profiler off, M1 configuration): were the
  phase 1 stalls (up to 737 ms) the Profiler's? If the run has no frame
  over 100 ms and no late event, yes; if it still stalls, the stall
  record says whether the stalls come with a GC collection, compilation
  or asset refresh, and whether late events follow them.

Run 1 (2026-12-14, 20:17 to 20:48 local; commit 48c975e plus the
uncommitted work of M1 to M4):
- Configuration: headless Editor (`-batchmode`), Profiler off;
  Interaction Mode 1 (No Throttling), ApplicationIdleTime 0, Auto Refresh
  on (`kAutoRefreshMode` 1), runInBackground on, targetFrameRate 60,
  vSync 0; power plan High performance, on AC; process power throttling
  control 0x0, state 0x0. Windows turns the display off after 900 s
  without input on AC.
- Also running: Spotify, VS Code (several processes), Edge WebView,
  vendor tools (DCv2, LEDKeeper2), and the agent (`claude`), which read
  files and wrote drafts to its scratch folder during the run, nothing
  under `SoundSynthesis/`.
- Frames: 106 175 over 1 801.7 s, median 16.66 ms, p99 17.51 ms, longest
  845 ms; 47 frames over 50 ms, all 47 also over 100 ms.
- Late events: 0, in 0 clusters; dropped, clamped and resets 0.
- GC: 24 collections of each generation over the run, none during a
  stall.
- Stall attributions: none with a GC collection, the Profiler (off),
  compilation or asset refresh; all with the application flagged
  focused (headless). The twenty longest are 696 to 845 ms, between
  1 181 s and 1 780 s into the run, 20 to 40 s apart. There was no frame
  over 50 ms in the first 1 181 s.
- Windows' System log: Kernel-Power event 566 (power session 940 to 941)
  at 20:37:18, that is 1 188 s after the run's start was stamped and
  within a few seconds of the first stall; the next transition, back
  from it, at 21:10:13, when the owner was at the machine again. Session
  941 is the display-off state that follows 15 minutes without input
  (the agent's last command before it was at about 20:27; the owner's
  input is not known).
- One `WasapiPlugin::IsOutputDataNeeded: AudioClient::GetCurrentPadding
  failed` line in the Editor log during the run, time unknown.
- Verdict: the stalls are not the Profiler's. Up to 845 ms with the
  Profiler off, the same size as phase 1's (737 ms). They began when the
  display went off and did not happen before; that is a coincidence in
  time, not yet a cause shown. No late event followed any of them.
- The filter `M4Long` also matched two explicit phase 1 probe tests
  (same category, `ProbeMeasurementTests`), which started after the run.
  The agent stopped the Editor at 21:12. Later runs filter by test name.

Run 2, question written before it: in a windowed unfocused Editor with
the display kept on for the whole run (the owner's choice on
2026-12-14, in place of reproducing run 1's display-off: the test asks
Windows to keep the display and the system on through
`SetThreadExecutionState`, a request of the Editor process that ends
with the run; no power setting is changed), are there stalls over
100 ms, and do late events follow them? If there are none, run 1's
stalls point at the display-off state; if there are, their attributions
say what else causes them. The owner may use the machine during the
run; that is part of its conditions.

Run 2 (2026-12-14, 21:15 to 21:45 local; same commit and work as run 1,
plus the display request):
- Configuration: windowed Editor opened by `unity open` (through the
  Hub), with focus for the whole run (107 948 of 107 948 frames): it
  came to the front when it opened, so this run is windowed *focused*,
  not unfocused as planned. Profiler off; Interaction Mode 1,
  ApplicationIdleTime 0, Auto Refresh on, runInBackground on,
  targetFrameRate -1 at the log line (the run sets 60), vSync 0; power
  as run 1; the display kept on by `SetThreadExecutionState` (accepted).
  No Kernel-Power session transition during the run.
- Also running: as run 1; the owner was free to use the machine; the
  agent ran no command between the start and the end.
- Frames: 107 948 over 1 800.3 s, median 16.65 ms, p99 17.97 ms, longest
  33.8 ms; none over 50 ms.
- Late events: 0; margin min 800, median 5 408 frames over 28 356 events;
  dropped, clamped, resets and dspTime gaps 0; 337 595 blocks, 48 001
  frames/s; block duration median 24.4 us, p99.9 205.9 us, max 746.9 us.
- GC: 116 collections of each generation, none in a frame over 50 ms.
- Verdict: no stall at all with the display kept on. Two things differ
  from run 1 (windowed and focused; display on), so the run does not
  yet separate them.
- The windowed Editor launched through the Hub does not write its log
  to `Editor.log`; the lines were read with `unity command console get`.

Run 3, question written before it: in a headless Editor as in run 1
(the only change: the display kept on, as in run 2), do the stalls
disappear? If they do, the display-off state is their cause (the
display going off, or what Windows does to background processes then);
if they stay, they are the headless Editor's. This replaces the plan's
Windows player run: runs 1 and 2 point at a mitigation to test, which
the plan allows for run 3; the player measurement stays with M6.

Run 3 (2026-12-14, 21:47 to 22:17 local; same code as run 2):
- Configuration: headless Editor as run 1; the display kept on (request
  accepted). No Kernel-Power session transition during the run.
- Also running: as run 1; the owner was free to use the machine; the
  agent ran no command during the run.
- Frames: 108 002 over 1 801.5 s, median 16.67 ms, p99 17.44 ms, longest
  26.5 ms; none over 50 ms.
- Late events: 0; margin min 544, median 5 472 frames over 28 375
  events; dropped, clamped, resets and dspTime gaps 0; 337 794 blocks,
  48 001 frames/s; block duration median 22.8 us, p99.9 178.7 us, max
  442.2 us.
- GC: 42 collections of each generation, none in a long frame.
- Verdict: no stall. Against run 1, the only change is the display kept
  on: **the stalls of run 1 come with Windows' display-off state.** By
  the stop rule the cause is shown (removed, the stalls go); there were
  no late events to remove.

M4 result, after three runs (no fourth):
- The stalls of up to 845 ms (phase 1: 737 ms) are not the Profiler's,
  not GC, not compilation or refresh. They happen in an unattended
  Editor once Windows turns the display off, 20 to 40 s apart, and not
  while it is on, headless or windowed.
- None of the three runs had a late event. In run 1 a main-thread stall
  of 845 ms with a lookahead of 0.1 s should have sent about a dozen
  events after their frames, unless the engine's clock stopped too: so
  the audio thread most likely stopped with the main thread (the whole
  process paused, or the output device), which would be a drop-out
  rather than late events. Not measured: run 1's last summary line
  (dropped, dspTime gaps, block durations) is missing from its log, and
  its test result was lost when the Editor was stopped; the cause of the
  missing line is not known. Phase 1's late events after its stalls were
  not reproduced.
- What `ThirtyMinuteSequenceRun` asserts is unchanged. Proposed to the
  owner (Backlog): run the long tests with the display kept on, as runs 2
  and 3 did, since an unattended machine otherwise measures Windows'
  display-off state.
- The related flakes did not recur: neither
  `LiveSequenceEqualsOfflineRender` nor
  `MonitoredSequenceAllocatesNothingOnTheAudioThread` was run during the
  three runs. The second's missing assertion is not one line that would
  hold: M1 saw it log one late event with the Profiler on, so it stays a
  small fix.
Built: `ThirtyMinuteStallRun` and `ThirtyMinuteStallRunDisplayOn`
(explicit, category `M4Long`); `EditorProcessQoS.KeepDisplayOn`.
Verified by machine: the three runs above.
Docs: `Design.md` §10.3 (the "No drop-outs" row), §11 (late events and
the display), §12 (the drop-out risk); `Backlog.md` (the items below).
Owner checks open: none new; one proposal (the display during long
tests).
Deviations: run 2 was windowed focused, not unfocused (the Editor came
to the front when the Hub opened it); run 3 was the display-on headless
run instead of the Windows player (the plan allows a mitigation found by
runs 1 and 2; the player is measured at M6). Run 2's display request was
the owner's choice.
Notes for the next milestone: the windowed Editor launched by
`unity open` keeps focus until something else takes it; its log is read
with `unity command console get`. Filter long runs by test name: the
category `M4Long` is shared with two phase 1 probe tests.

### M5: phone layout and tabbed settings (2026-12-14)  Done
Built:
- `PianoKeyboardModel` and `PianoKeyboard` take a range of white keys
  as well as whole octaves (`SetRange`, `white-keys`, `RangeText`; any
  lowest note moves down to a white key; clamped to MIDI). `octaves`
  and its behaviour are unchanged, so the desktop panel keeps its four
  octaves.
- `EnvelopeGraph` has `handle-hit-radius`.
- `SubtractiveSynthCompact.uxml` and `.uss`: the band, the keyboard,
  and the overlay with eight tabs in D4's order, each page a vertical
  `ScrollView`.
- `SynthCompactLayout`: the key count, octave buttons, range, status
  mark, overlay, `Back()`.
- `SynthLayoutChooser`: `Auto`/`Full`/`Compact`, `simulatedDpi`.
- `SubtractiveSynthPanel` drives the compact layout and reads Escape
  (Android Back) through the Input System. The UI package now depends
  on `com.unity.inputsystem`, which the project already had.
- `CompactPanelSettings.asset`, created by the builder.
- `SynthPlay`, rebuilt by its builder with the chooser: its dump equals
  M2's plus the chooser, and the other four scenes are unchanged.

Origin lines were added to the files new in M2 and M5.

Verified by machine:
- A headless Editor: core 297, MIDI 19, Probe 15, PlayTests 35
  (`SceneTests` adds `SynthPlayCompactWorks`), UI 67 (17 new:
  `PianoKeyboardRangeTests`, `SynthCompactLayoutTests`). All 433 pass.
- Layouts in a windowed Editor (focused, launched by the Hub), checked
  by a script on the live panel. `SynthPlay` was in Play Mode, forced to
  Compact at three sizes:

  | Size | Simulated DPI | Panel (units) | Panel (mm) |
  | --- | --- | --- | --- |
  | 2400 x 1080 | 405 | 569 x 256 | 150.5 x 67.7 |
  | 2340 x 1080 | 396 | 567 x 262 | 150.1 x 69.3 |
  | 1600 x 720 | 270 | 569 x 256 | 150.5 x 67.7 |

  At each size, for the closed view and all eight tabs:
  - nothing is outside the screen (inside a page, nothing is outside
    horizontally);
  - nothing overlaps;
  - the band is 9.0 mm and the keyboard 83.5 to 84.0 % of the height;
  - there are 16 white keys of 9.24 to 9.28 mm, where 17 would be
    8.70 to 8.73 mm, so the range is C3-D5;
  - every target is at least 9 mm.

  The first pass found three faults, all fixed in the USS:
  - The choice buttons were 5 mm tall and the effect switches 7.5 mm,
    because the overrides were written `.sound-ui .synth-compact X`,
    which matches nothing: both classes are on the same element. They
    are now compound selectors.
  - The pages' scroll bars were 6.3 mm wide. They are now 34 units,
    without arrow buttons.
  - The envelope graphs wrapped into one column. They are now 250 units
    wide, side by side.
- The full panel at 1920 x 1080 and 1280 x 720 (chooser on `Auto`,
  Editor DPI 120, so Full): the same as the phase 2 capture, element
  for element.
- The APK builds through `SynthPlayAndroidBuild.Build()` in the
  windowed Editor: succeeded, 553 s, 0 errors, 1 warning ("uncompiled
  code changes": the origin comment lines, see the notes). The APK is
  46.5 MB. The build reserialised the same six settings files as phase
  2 (the input actions asset among the preloaded assets, URP assets,
  graphics and multiplayer settings); they were discarded. `adb devices`
  lists no device, so nothing was installed.
- `SynthPlayAndroidBuild.Describe` printed its figures in the current
  culture ("755,0 MB", Unity's size before compression). It now uses
  the invariant culture and gives the APK file's size as well.

Captures (2400 x 1080):
- `Images/phase3-phone-play.png` (a C major chord held);
- `phase3-phone-oscillators.png` (the overlay over those held notes);
- `phase3-phone-envelopes.png`;
- `phase3-phone-modulation.png`.

Docs:
- `Design.md`: §2.1 (counts, assemblies), §2.7 (the phone layout and
  its diagram), §2.12, §11 (the knob limitation replaced), and seven
  rows in §13.4.
- `Demos.md`: §2 row, §3 "On an Android device" (the layout, how to see
  it in the Editor, captures, how it was checked), §9.
- `Backlog.md`: new owner check 3i, with 3h narrowed to what 3i does not
  cover.

Owner checks open: 3i (play the phone layout; name the phone), and D1
to D4 among the §2.2 defaults.

Deviations:
- The band's patch name and the presets reuse `SynthPresetBar`, as on
  the desktop panel.
- The Status tab has no block cost and no measurement button yet: M6
  adds them.
- No templates are shared between the two documents: the compact
  document is written out, and the desktop document is untouched.

**Hand-over note (checkpoint, §8).**
- To install: build the APK (**Sonosthesia > Sound > Build SynthPlay
  for Android (development)**), then `adb install -r
  Builds/Android/SynthPlay.apk` ([Demos](../Demos.md) §3).
- To try:
  - on a phone, check 3i;
  - on a tablet, check 3h;
  - in the Editor, set `SynthLayoutChooser` to Compact with Simulated
    Dpi 405 at 2400 x 1080 to see the phone layout.
- Known not to work, or unknown:
  - nothing has run on a device;
  - Back is mapped to Escape by the Input System on Android, but this
    was not tried;
  - the choice depends on the phone reporting its DPI (with 0 the full
    panel is shown).

Notes for the next milestone: the layout script (scratch, `layoutcheck.cs`)
measured the panel; a script evaluated by `unity command script eval`
needs `using UnityEngine.UIElements;` at the top for `Q` and `Query`.
The origin lines were added while the APK was building (comments only,
so the APK is not affected). Whether the Editor refreshes during a
build was not checked: to be safe, draft code outside the project
while a build runs.

### M6: measurements outside the headless Editor (2026-12-14)  Done
Built:
- `Runtime/Unity/SynthMeasurement.cs`, the component of §5.2. It runs
  four parts, each on a newly created instance, since the capture is
  sized at creation:
  - the default sequence for what the run leaves (259 s of 300), with
    frames, margins, late events and their clusters, and stalls with
    their late events;
  - 1000 live events;
  - 500 stamps while the sequence plays;
  - eight ladder notes at unison 1 and 4, for 5 s each.

  It records the audio configuration and the measured frames per
  second. The default patch plays during the run, and the patch, frame
  rate and capture sizes are put back at the end. The output is one
  line starting with the label (`M6`) and a JSON file in
  `persistentDataPath/Measurements`. It is started by
  `StartMeasurement`, by `-soundMeasure <seconds>` in a player (which
  quits when done), or by the phone layout's Status tab.
- In the Editor its frame flags read the application's focus, and
  whether the Editor is compiling or refreshing. `Application.isFocused`
  there is the Game view's: the first runs reported "focused" while the
  Editor was not.
- `SynthMeasurementResult` holds the results.
- The capture readers, percentile, tick conversion, dspTime gaps and
  late clusters are now the component's; `LiveSynth` and `SequenceRun`
  call them.
- The Status tab has **Measure for 5 minutes**, its progress and the
  last result (`SynthCompactLayout.StartMeasurement`,
  `MeasurementText`).
- `Assets/Editor/SynthPlayWindowsBuild.cs`, a menu item for a Windows
  development player.
- Tests:
  - `SynthMeasurementComponentTests.EveryPartCompletesAndThePatchComesBack`
    (a 30 s run: every part, the JSON, the patch, the frame rate and
    the freed capture);
  - `FiveMinutesInAnEmptyScene` and `FiveMinutesInSynthPlay` (explicit,
    category `M6Long`, display kept on);
  - the UI test `TheStatusTabOffersTheMeasurement`.

Verified by machine:
- The five-minute runs. Their results are in `Design.md` §10.8, one
  column per configuration:
  - headless Editor, 1 run;
  - windowed unfocused Editor, 3 runs: two in an Editor open for over
    an hour that had built the APK, one freshly opened;
  - the same Editor with `SynthPlay`'s panel, 2 runs: at 1280 x 720 in
    the old Editor, and at 1920 x 1080 freshly opened;
  - a Windows development player of `SynthPlay`, `-soundMeasure 300`,
    1920 x 1080 windowed, 1 run.

  In each run the display was kept on by the measuring process. The
  Android phone (configuration 5) was skipped: `adb devices` lists none.
- **Every Editor run stalled; the player did not.** Every Editor run
  had periodic stalls (450 ms windowed, 700 to 800 ms headless, 20 to
  74 per run, no GC, compile, refresh or focus change), and the
  sequence's events were late after them (165 to 297 per run). The
  player had a longest frame of 18.7 ms and 0 late events.
- **The machine was locked** (the lock screen process running) from
  at least 23:15 to 23:38, which covers the player run and the
  fresh-Editor runs. The earlier runs (21:51 to 22:13) were not checked.
  M1 and M4 measured the same Editor configurations unlocked without
  such stalls. The lock is the likeliest cause; not confirmed (Backlog
  item 16).
- **The agreement check** with the phase 1 tests, in the same headless
  Editor that evening:
  - `LiveBlockDuration`, eight ladder notes: 122.8 µs, against 124.3 µs
    from the component. They agree.
  - `MessageToAudioDelay`: median 21.28 ms, against 5.41 ms.
  - `LiveNoteMargin`: median 288 frames, against 1056; smallest 32,
    against 800.

  The second and third differ by one frame. The tests send from the
  test runner's enumerator, the component from a coroutine: consistent
  with messages being handed to the audio side once per frame, before
  the test runner's enumerator runs. So these do not agree "within
  run-to-run variation"; the difference is explained, not proven.
- The Status tab at 2400 x 1080 (simulated 405 DPI): no problem, and
  the button is 9 mm tall.
- The whole suite, run in the windowed unfocused Editor with the
  machine locked: core 297, MIDI 19, Probe 15, UI 68, all passing.
  PlayTests passed 32 of 36. The failures:
  - `LiveSequenceEqualsOfflineRender` (20 late);
  - `...WithEffects...` (8 late);
  - `...WithModulationAndExpressions...` (42 late);
  - `MonitorShowsALiveNote` (the released voice not found 0.1 s after
    its note-off).

  All four are what a stall of 0.45 s does. They passed headless at M5
  with the machine in use. Not rerun unlocked: the owner was away.
- The Windows build took about two minutes. It reserialised the same
  settings files as the Android one, and they were discarded.

Captures: `Images/phase3-phone-status.png`.

Docs:
- `Design.md`: §2.1 (counts, the host's measuring types), §2.12 (the
  Status tab on a device, the Windows player), §4.4 (the platform row),
  §10 (conditions) and the new §10.8, §11 (two new limits: stalls in
  the locked Editor, and a send made late in the frame).
- `Demos.md`: §3 "As a Windows player" and the Status tab with its
  capture; §9 (counts, the locked-machine failures).
- `Backlog.md`: P2 items 16 (confirm the lock) and 17 (measure on the
  phone); small fixes (settings files after the Windows build, the JSON
  file's UTC name).

Owner checks open:
- 3i;
- item 16 needs the machine unlocked and in use, for five minutes. The
  agent can run it then.

Deviations:
- Configuration 2 was run three times, and 3 twice, to separate the
  Editor's age from the machine's state.
- The first configuration 3 run was at 1280 x 720, because the test
  filter `FiveMinuteMeasurement` matched both tests by prefix. The
  tests are now named `FiveMinutesInAnEmptyScene` and
  `FiveMinutesInSynthPlay`.
- The comparison check did not agree for two of three figures
  (explained above).
- The display request during the runs follows the owner's choice for
  M4's run 2. It is not a change to `ThirtyMinuteSequenceRun`.

Notes for the next milestone (M7, the stamped arrival and the direct
queue; then M9):
- Settle Backlog item 16 before any live measurement M7 or M9 relies on.
  Check `Get-Process LogonUI` before and after each run and log it.
- The point in the frame where a send is made changes the margin by a
  whole frame. M7's stamped arrival should record it, and M9's figures
  must come from the component (sending from `Update`), not from the
  test runner.

### Between M6 and M7: one Unity project (2026-12-15)  Not a milestone

At the owner's request, outside this plan: `SoundSynthesis/` and
`ReactiveGeometry/` were merged into one project, `Unity/` (Unity
6000.7.0f1), and every `com.sonosthesia.*` package was set to 2.0.0
(Design §4.8, §13.7). The sound project was the base: its project
settings, scenes, `Native/` and `Library/` are those of `Unity/`
unchanged; the geometry, Control Signals and model importer packages,
scenes and tests were moved in beside them. Every path of this plan
under `SoundSynthesis/` is now under `Unity/`; the log above keeps the
old paths.

Verified by machine: see the result of the merge's test run in the
Sound [Demos](../Demos.md) §9.

Later the same day, also at the owner's request, the scenes of the
project were sorted into one folder per section under `Assets/Scenes`.
The five sound scenes are now in `Assets/Scenes/Sound` (`SampleScene`
stays at `Assets/Scenes`). `SoundSceneBuilders.SceneFolder`, the two
`SynthPlay` build scripts and the scene paths of `SceneTests`,
`SynthMeasurementComponentTests` and `SynthPatchTests` follow. **Build
All** wrote the five scenes into the new folder (same scenes, new object
IDs; not kept) and `Sonosthesia.Sound.PlayTests` passed (36).

Notes for the next milestone:
- The project is larger: more assemblies reload on each domain reload,
  and the other sections' Editor code (Graph Toolkit importers, the
  scripted importers of `.xas`, `.controlgraph` and `.rglb` files) now
  loads in the same Editor. The live runs of M1 to M6 were made in the
  smaller project. Before M7 or M9 compares a figure with one from M4
  or M6, repeat the five-minute run of M6 configuration 2 in `Unity/`
  and record both.
- One Editor at a time: if another session has the project open, wait
  or share it; never measure while it is driven by someone else.

### Before M7: Backlog item 16 settled (2026-12-16)  Not a milestone

`FiveMinutesInAnEmptyScene` in the windowed, unfocused Editor of
`Unity/`, machine unlocked (no `LogonUI` before or after), display on,
01:51 to 01:56: longest frame 26.8 ms, none over 50 ms, 0 late in 4082
sequence events (smallest margin 544, median 5408 frames), live notes 0
late (smallest margin 544), message to audio median 5.05 ms, p99 10.91,
largest 11.63; ladder unison 1 126.6 µs (2.37 % of a block), unison 4
320.2 µs (6.00 %). The stalls of M6 were the locked session. This is
also the repeat of configuration 2 in `Unity/` asked for after the
merge: the merged project measures as the smaller one did.

### M7: stamped arrival and the direct queue (2026-12-16)  Done
Built:
- `Runtime/Unity/SynthDirectLink.cs`: `SynthInputPath` (`Pipe`,
  `Direct`); `SynthRingEntry` (event, send time, instance generation,
  flags); `SynthDirectLink`, a native, reference-counted block shared by
  the generator and each instance. It holds:
  - the clock: each block publishes its engine frame and its start in
    Profiler ticks under a sequence lock; producers read
    `TryFrameAt(ticks)`. The offset (frame − ticks × rate) is the upper
    envelope of the observed offsets, decaying by at most 1000 ppm, and
    resets when a new instance starts. Histograms of the offset's change
    per block and of the block's residual against the clock;
  - two single-producer rings of 1024 entries (main thread, one other
    thread), with counters (written, full, no instance, applied, stale,
    stamps). An entry carries the generation of the instance it was
    written for; `Process` drains both rings at the start of each block
    and drops entries of another generation as stale;
  - the voice-identifier counter shared by every thread;
  - the live generation, set by `BeginInstance` in `CreateInstance` and
    cleared by `EndInstance` in the control part's `Dispose`.
- `Runtime/Unity/SynthThreadInput.cs`: the producer of the second ring,
  for a thread that is neither main nor audio (MIDI at M8). Note on and
  off, all notes off, parameters, expressions; frames from the clock,
  monotonic per generation; no allocation, no lock, no UnityEngine call.
- `Runtime/Unity/SynthArrival.cs`: arrival times in Profiler ticks from
  Input System times (`FromInputSystemTimeThisFrame`, which falls back to
  now for a time older than two frames), from realtime, and as "now".
- `SubtractiveSynthGenerator`: `inputPath` (default `Pipe`) and
  `directLatencyFrames` (512); every send goes through `Send`, to the
  main ring when the direct path is active, otherwise the pipe;
  `NoteOn`, `NoteOff` and `SetNoteExpression` take an optional arrival
  time; `NextScheduleFrame`, `CreateThreadInput`, `ReadRingCounters`,
  `TryReadClock`, `ClearClockHistograms`. The link lives as long as the
  component (created at enable, released at destroy and before an
  assembly reload), so a thread producer survives disable and enable.
- `KeyboardSynthInput` stamps with the keyboard's `lastUpdateTime`, the
  on-screen keyboard with the pointer's; `SequenceSynthInput` schedules
  from `NextScheduleFrame`.
- Tests: the three live-equals-offline tests of `SynthHostTests` run on
  both paths (`[Values] SynthInputPath`); `DirectPathTests`:
  `ClockIsMonotonic` (20 s), `MarginsAndDelayOnBothPaths`,
  `ThreadProducerSurvivesInstanceChurn` (12 s), and, explicit with
  category `M7Long`, `ClockOverFiveMinutes` and
  `ThreadProducerSurvivesTwoMinutesOfChurn`.

Verified by machine (windowed, unfocused Editor of `Unity/`, machine
unlocked, no `LogonUI` before or after each run):
- **Clock, five minutes**: 56 441 blocks; 17 977 readings from the main
  thread (every frame) and 221 938 from a second thread (every
  millisecond); none went back. Offset change per block: median 0, p99
  10 frames (0.21 ms), p99.9 34, largest 62 (1.3 ms), besides one rise
  of 254 as the first burst arrived. Residual of the block's start
  against the clock: median −246 frames, p1 −505, smallest −689: the
  blocks come in bursts below the envelope, as designed. The 20 s test
  gave the same figures (largest change 40 to 48).
- **Pipe against ring**, two runs, notes and stamps sent from `Update`:
  pipe (1056 ahead): smallest margin 544, median 1056, 0 late; stamp to
  block median 4.6 to 5.5 ms, p99 11.1. Ring (512 ahead): smallest
  margin 264 to 267, p1 286 to 313, median 629 to 634, 0 late; stamp to
  block median 4.6 to 4.9 ms, p99 10.7 to 10.8, smallest 0.01 ms.
- **Safety**, two minutes at 1 kHz from a second thread: 31 disables,
  31 `AudioSettings.Reset`, 30 stops, then Play Mode exit: 121 226
  attempts, 120 295 written, 0 full, 931 refused with no instance,
  118 865 applied, 1104 stale, 326 unread at the end; no crash;
  `GC.Alloc` on the audio thread 0 over 6625 Profiler frames. The 12 s
  version: same shape (4 disables, 3 resets, 3 stops; 0 full; 0 alloc).
- **Live equals offline on the ring**, with effects, and with slots,
  expressions and unison: passed. Block-size invariance is offline and
  unchanged.
- `Sonosthesia.Sound.PlayTests`: 42 passed, 0 failed (the pipe path
  included); both `M7Long` tests passed.

Captures: none (no visible change).

Docs:
- `Design.md`: §2.1 (types, counts), §2.3 (the sequence diagram with
  both paths, "The direct path"), §2.8 (arrival stamping), §7.4 (the
  direct queue built), §10.2 (three rows), §10.8 (item 16 confirmed),
  §11 (the latency limitation; the locked-machine one confirmed), §13.4
  (six rows).
- `Backlog.md`: item 16 removed (settled); item 20 (what the direct
  path assumes and did not prove).

Owner checks open: none new.

Deviations:
- The clock is an upper envelope with a slow decay, not "a mapping
  smoothed over the last second": a smoothed mean of a bursty clock
  sits inside the bursts and has to be clamped to stay monotonic; the
  envelope is monotonic by construction and its jitter was measured.
- UI Toolkit's `EventBase.timestamp` is the event's creation time (a
  pooled event read 0), not the input's: the on-screen keyboard takes
  the pointer device's `lastUpdateTime` instead.
- The pipe stays the default (`inputPath = Pipe`) until M9 chooses.
- The conversion from ticks to frames is computed on the main thread
  when the instance is configured: the Profiler's ratio is not read
  under Burst.

Notes for the next milestone (M8, MIDI on its own thread):
- `SynthThreadInput` is the MIDI producer; one per generator (the
  second ring has one producer). The generator's events
  (`NoteStarted`, `ParameterChanged`) must be raised from `Update`.
- The direct path's smallest margin was about 265 of 512 frames: M9
  could schedule about 250 frames closer; check it in each
  configuration before choosing.

### M8: MIDI on its own thread, and hot-plug (2026-12-16)  Done
Built:
- `com.sonosthesia.sound.midi/Runtime/MidiPorts.cs`: `IMidiPortSource`
  (list the ports, open one with a byte handler), `IMidiPort`,
  `MidiBytesHandler`; `RtMidiPortSource`, which sets
  `MidiIn.MessageReceived` before opening a port and closes the port
  before disposing it.
- `MidiSynthInput` rewritten: each port's callback, on RtMidi's thread,
  stamps the arrival, parses and maps under one spin lock and writes to
  the generator's thread ring (`SynthThreadInput`, M7). What needs the
  main thread goes through a preallocated single-producer queue of 2048
  notices applied in `Update`. The port list is read again every
  `rescanSeconds` (2): new ports are opened, vanished ones closed after
  their held notes are released. Disabling marks every port closed
  under the lock, releases the held notes, closes the ports outside the
  lock, applies the last notices and gives the thread ring back.
  `PortSource` (for tests), `MessagesAfterClose`,
  `LastScanMilliseconds`, `ThreadInput`.
- `SubtractiveSynthGenerator`: `NotifyNoteStarted`, `NotifyNoteEnded`,
  `NotifyAllNotesEnded`, `NotifyParameterSet` (main thread; raise the
  events and, for a parameter, set the target and the patch).
- `SynthMeasurement` records the input path and its frames ahead, and a
  player takes `-soundPath`, `-soundLatency` and `-soundLabel` (for M9).
- Tests: `MidiThreadTests` in `Sonosthesia.Sound.PlayTests` (which now
  references `Sonosthesia.Sound.Midi`), with `FakeMidiPortSource`;
  `MidiThreadPathTests` in `Sonosthesia.Sound.Midi.Tests`.

Verified by machine (windowed, unfocused Editor):
- **A MIDI note while the main thread sleeps 300 ms**: note-on and
  note-off reached the engine with margins of 558 and 507 frames, none
  late; `NoteStarted` was raised once, after the sleep.
- **Keys and knobs**: note-on, CC 74 and note-off from a MIDI thread
  raised `on 64 1.000; CutoffHz 20.0; off` in order, all on the main
  thread; the target and the patch took 20 Hz.
- **Voice identifiers**: 400 notes from the main thread and 400 from
  the MIDI thread at once: 800 identifiers, 800 distinct.
- **Disable**: three held notes, then the component disabled: 0 held,
  0 voices, the port closed, a later delivery refused, 0 messages
  handled after the close.
- **Hot-plug** (fake source): a port added was opened after 1.92 s; one
  removed was closed after 1.82 s, its two held notes released, 0
  voices.
- **No allocation per message**: 100 rounds of a stream of notes,
  running status, bend, CC 1, 7, 74, 123, a real-time byte and a SysEx
  through `MidiParser` and `MidiSynthMapper`: no GC allocation (Unity's
  `AllocatingGCMemory` constraint).
- **RtMidi's port list** on this machine (no MIDI device): median 0.025
  to 0.036 ms, largest 0.051 to 0.249 ms over 50 reads. Under 1 ms, so
  the rescan stays on the main thread (§5.4).
- `Sonosthesia.Sound.Midi.Tests`: 21 passed.
- `Sonosthesia.Sound.PlayTests` (47), run 02:38 to 02:43 **with the
  machine locked** (`LogonUI` running before and after; the owner was
  away): 39 passed, 8 failed. The failures are the six
  live-equals-offline cases (8 to 61 late events: the pipe and the ring
  alike, since the sequence schedules from the main thread),
  `ClockIsMonotonic` (no reading went back; it failed on its sequence's
  72 late events) and `ThreadProducerSurvivesInstanceChurn` (18 events
  refused because the ring was full: the audio thread stopped long
  enough for the 1 kHz producer to fill 1024 entries). All are what the
  locked session does (Design §10.8, §11); the same 42 passed unlocked
  at M7. Not rerun unlocked.

Captures: none.

Docs:
- `Design.md`: §2.1 (the MIDI assembly's types, counts), §2.8 (the MIDI
  row), §7.8 (built on RtMidi's thread), §11 ("MIDI ports are opened
  when the component is enabled" removed), §13.4 (two rows).
- `Demos.md`: §1 (hot-plug, MIDI on its own thread), §3 (the MIDI row),
  §9 (MIDI count).
- `Backlog.md`: owner check 3j (plug a keyboard in while playing; play
  while the Editor is busy); item 20 gains RtMidi's close-before-dispose
  assumption.

Owner checks open: 3j.

Deviations:
- No MIDI device was attached, so everything was checked with the fake
  port source, and the enumeration cost is for an empty list.
- The full suite ran with the machine locked; the eight failures above
  were not rerun unlocked before going on.

Notes for the next milestone (M9):
- M9's Editor figures need the machine unlocked (check `LogonUI`); a
  Windows player is not affected by the lock (M6).
- A ring holds 1024 events: about one second of a 1 kHz producer. When
  the audio thread stops for longer the producer's events are refused
  and counted (`full`); MIDI at a player's pace is far below that.

### M9: the margin, and the latency again (2026-12-16)  Partly done
Built:
- The default path is now the direct one (`inputPath = Direct`), with
  `directLatencyFrames = 384` (8 ms) counted from an input's arrival,
  and a new floor, `directMarginFrames = 384`: an event is never
  scheduled less than that after now (`SynthDirectLink.Lead`, used by
  the generator and by `SynthThreadInput`, whose `MarginFrames` the
  MIDI component keeps in step). The pipe keeps `latencyFrames = 1056`.
- `SynthMeasurement` records the path and its frames ahead; a player
  takes `-soundPath`, `-soundLatency`, `-soundLabel`.

Verified by machine, with the machine **locked** (`LogonUI` before and
after each run; the owner away), so only the Windows player, which the
lock does not stall (M6), could be measured:
- A Windows development player of `SynthPlay` built in `Unity/` (Backlog
  item 19): succeeded, 178.1 MB, 95 s; the reserialised settings files
  were discarded again.
- Player, 1920 x 1080 windowed, `-soundMeasure 300`, direct path:

  | Frames ahead | Sequence (4082 events) | Live notes (1000) | Send to block |
  | --- | --- | --- | --- |
  | 512 | smallest margin 434, 0 late | smallest 292, p1 314, median 635, 0 late | median 5.12 ms, p99 11.04, max 11.65 |
  | 384 | smallest 176, 0 late | smallest 148, p1 179, median 516, 0 late | median 5.09, p99 10.69, max 11.23 |

  Both runs: longest frame 23.9 and 21.7 ms, 0 dropped, 0 clamped, 0
  dspTime gaps; eight ladder notes 2.5 % (unison 1) and 6.7 % (unison 4)
  of a block. JSON `M9-20261216-015224.json` and `-015739.json`.
- So about 240 of the frames ahead are used between the send and the
  block that applies it, the same in the player as in the Editor at M7
  (smallest margin 264 at 512 there). 384 leaves 148 frames (3.1 ms).
- Latency to the engine, against the target (Design §4.6): MIDI 8 ms
  after arrival, constant (from the fake source at M8: margins 507 and
  558 frames at 512 ahead, i.e. at once); keyboards 8 ms after the frame
  that reads them, 8 to 25 ms from the press at 60 frames per second.
  The output path is the owner's loopback check.

Not done (needs the machine unlocked; the agent can run it):
- configurations 1 to 3 of M6 (headless Editor, windowed Editor in an
  empty scene and with `SynthPlay`) with the new defaults;
- the live suite (`Sonosthesia.Sound.PlayTests`) three times, windowed,
  unfocused;
- a player run with no command-line overrides, to check the built
  defaults (the player above was built before the floor and the new
  defaults; they were given on its command line).

**Hand-over note** (checkpoint, D11). Open `SynthPlay.unity` in the
Editor (or `Builds/Windows/SynthPlay.exe` after building it from
**Sonosthesia > Sound > Build SynthPlay for Windows**). Play from the
on-screen keyboard, the computer keyboard and a MIDI keyboard: notes now
go through the direct path, 8 ms after they arrive. To compare with the
old path, set the generator's **Input Path** to **Pipe** in the
Inspector. Known not to work: keyboard notes have a frame of jitter
(they are read once per frame); with the machine locked the Editor
stalls and live tests fail. Owner checks open: M9 (latency by feel, and
the loopback measurement with the new margin; Backlog checks 6 and 9),
3i, 3j and the earlier ones.

Docs:
- `Design.md`: §2.3 (the direct path is the default, the floor), §3
  finding 6, §4.6 (the new figures and a table per input), §10.3 (the
  latency row), §11 (the latency limitation rewritten), §13.4 (one row).
- `Overview.md`: §4 finding 3.
- `Backlog.md`: item 1; checks 6 and 9 still stand (below).

Owner checks open: M9 (Backlog §1 checks 6 and 9).

Deviations:
- The floor (`directMarginFrames`) was not in the plan. Without it,
  every keyboard press is late: it is stamped when it happened, up to a
  frame before it is handled, and 384 frames is less than a frame.
- Only the player configuration was measured; the rest waits for an
  unlocked machine.

### M10: output limiter (2026-12-16)  Done
Built:
- `Runtime/Dsp/PeakLimiter.cs`: stereo-linked, instant attack, no
  look-ahead, exponential release (100 ms), ceiling -1 dBFS; the gain is
  exactly 1 while the signal stays under the ceiling. It keeps the
  reduction (1 − gain) as its state, counts the frames it turned down
  and its lowest gain.
- `SubtractiveSynth`: the limiter after the master gain, on when
  `limiterOn`; `Reset` resets it; `LimitedFrames`,
  `LowestLimiterGain`. `OfflineRenderer`: a `limiter` option (off by
  default, so the golden renders are the engine's own signal).
- `SubtractiveSynthGenerator`: turns it on for every instance (D7);
  `SynthReport.limitedFrames`. The host's guard and clamp stay behind.
- Tests: `LimiterTests` (seven, category `M10`);
  `SynthHostTests.LiveLoudSequenceEqualsOfflineRenderWithTheLimiterWorking`;
  the offline renders of the live-equals-offline tests turn the
  limiter on, as the generator does.

Verified by machine (windowed Editor, machine locked):
- The worst case without the limiter (eight saw notes, both
  oscillators, filter open, delay feedback 95 % mix 1, reverb 10 s mix
  1, master 0 dB): peak 19.8 (+25.9 dBFS), 8.65 s of 10 over 0 dBFS,
  the longest run over it 13 ms.
- With it: peak 0.891251, the ceiling, no sample over; a full-scale
  square, 2.39 without, 0.891251 with.
- Transparent: the phase 1 sequence 30 dB down (peak 0.152) is
  bit-identical with and without; the golden renders pass (3).
- Release: 63 % of the way back in 100.0 ms, exactly 1 after 1.31 s.
  The first version decayed the gain itself and stalled 1.4e-4 short
  of 1, found by this test.
- Block-size invariance with the limiter working: 64, 37 and 1024
  against 256, bit-identical.
- No allocation: the limiter is a struct inside the Burst-compiled
  engine and allocates nothing; the allocation tests of the live
  generator were not rerun unlocked (below).
- The speed figure on the worst case with the ladder: 3.7, 13.4 and
  9.5 % more time in three runs (54 to 68 times real time; noisy).
  `EightVoicesWithEffectsRenderFasterThanRealTime`: 29.4 times real
  time, passed (Backlog item 18 updated).
- Suites: core 304, UI 68, MIDI 21, Probe 15, all passed.
- Live equals offline with the limiter working: **not verified**. The
  run with the machine locked had 20 late events (a stall), so live and
  offline differed from frame 18012; the limiter worked in it (269 991
  frames turned down, 0 clamped, captured peak 0.8913). To rerun
  unlocked.

Captures: none.

Docs:
- `Design.md`: §1 principle 9, §2.3 (the sequence diagram's note),
  §2.10 (the signal path line), §2.13 and §11 ("a clamp, not a limiter"
  removed), §8.4 (the peak limiter built), §10.9 (new), §12 (the
  hearing-safety risk), §13.4 (two rows), §2.1 (counts).
- `Demos.md`: §1 (the volume warning updated, not removed).
- `Backlog.md`: owner check 3k (listen to the limiter); item 18.

Owner checks open: 3k.

Deviations: none in what was built; the live equality check waits for
an unlocked machine, with M9's runs.

### M11: a spare slot for steals (2026-12-16)  Done
Built:
- `SubtractiveSynth`: nine note slots (`SlotCount = MaxVoices + 1`;
  `MaxVoices` still eight notes). `NoteOn` counts notes (sounding or
  waiting); below eight it takes a free slot; at eight it steals the
  oldest released note, else the oldest, which fades 5 ms in its slot
  (`SubtractiveVoice.Fade`) while the new note starts in the free one.
  With no slot free (a burst within one fade) the new note waits as
  before. `Steals` and `FirstStealFrame` count steals.
- `SynthMonitor`, `SubtractiveSynthBinding` (the voice lamps) and the
  slot loops use `SlotCount`: nine lamps.
- `GoldenRenderTests.SaveRenders` and `CompareWithSavedRenders`
  (explicit, category `Golden`): rule 4's procedure as tests, files in
  `Unity/Temp/SoundGolden`.
- Tests: `NinthNoteStartsAtOnceInTheSpareSlotWhileTheOldestFades`
  (replaces `NinthNoteStealsTheOldestVoiceWithAShortFade`),
  `NineSlotsHoldAtMostEightNotes`,
  `NineSlotsDuringStealsRenderFasterThanRealTime`; the steal tests of
  `ModulationTests` and `UnisonTests` and `StealingPrefersTheOldestReleasedVoice`
  rewritten for the spare slot; `SceneTests` checks that every panel
  shows nine lamps.

Verified by machine (windowed Editor, machine locked):
- Rule 4: with the old code (plus the steal counter) the golden renders
  passed and were saved. With the new code, `CompareWithSavedRenders`:
  the engine sequence first differs at frame 150195, its first steal
  (largest difference 1.81 at frame 208208, where the old engine was
  still holding a note back); the input sequence first differs at frame
  144001, one after its first steal at 144000 (largest 0.180 at 187373).
  New hashes recorded: engine `0x706442A4928C0968` → `0x94A2450217381DF0`,
  input `0xED8137506AA64ACC` → `0x9C1D4C12C2DCF246`; probes at 150500 and
  200001 changed, the four earlier ones did not. The golden tests pass
  (3), both block sizes.
- A ninth note sounds from frame 24011, the frame asked for, in slot 8,
  while the note in slot 0 fades in 240 frames (largest step in the fade
  0.0417) and is then silent.
- Occupancy, checked every 32 frames: notes 10 ms apart, 32 steals: at
  most 8 notes and 1 slot fading; twenty notes 7 frames apart: at most
  8 notes, 9 slots active (all fading at one moment, with notes waiting).
- Cost, the worst case (eight ladder notes and a steal every 240
  frames, so nine slots render): 33.6 times real time, 2.98 % of a core.
- Block-size invariance: the unison and engine tests at 37, 64 and 1024
  pass with the new allocation.
- Suites: core 306, UI 68, MIDI 21, golden 3, all passed.
- Live equals offline and the voice lamps on screen: **not verified**
  (machine locked; `SceneTests` and the live tests to be run unlocked).

Captures: none.

Docs: `Design.md` §2.6 (the state diagram and text), §7.5, §11 (the
5 ms delay removed), §13.4 (one row), §2.1 (counts); `Demos.md` §3
(nine lamps, "play nine notes to see a steal").

Owner checks open: none new.

Deviations:
- "Nine slots never run more than eight notes plus one fading" holds
  for notes at least a fade apart; in a burst within one fade several
  slots fade at once (all nine at most), still with at most eight
  notes. The bound that matters for cost, nine slots, always holds.

### M12: notes across an audio configuration reset (2026-12-16)  Done
Built:
- `SubtractiveSynthGenerator` keeps, on the main thread, the notes
  started and not ended (identifier, pitch, velocity, latest X and Y,
  and the instance they were last sent to). `NoteOnAt` and
  `NotifyNoteStarted` add a note; `NoteOff`, `NoteOffAt`,
  `NotifyNoteEnded`, `AllNotesOff` and `NotifyAllNotesEnded` remove it,
  with or without an instance; `SetNoteExpression(At)` keep the latest
  values. A new instance (`CreateInstance`) marks the table; the
  component's `Update` sends the notes of earlier instances to it, oldest
  first, at one frame, once `NextScheduleFrame` is known, without raising
  `NoteStarted`. `HeldNoteCount` and `RestartedNotes` for tests.
- A note released with no instance now raises `NoteEnded` when it was
  held, so keys go dark.
- MIDI: `SynthThreadInput.LastGeneration` gives the instance a thread
  event went to; `MidiSynthInput`'s note-started notice carries it, so a
  note started on the new instance is not sent twice. A thread note-off
  for a note the generator restarted is sent again from the main thread
  (`NotifyNoteEnded`), since the thread's may be scheduled before the
  restart.
- Test: `NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset`
  (category `M12`, live). `MidiThreadTests`' helpers became internal for
  it; `Sonosthesia.Sound.PlayTests` references `Unity.InputSystem` to add
  a keyboard device.

Verified by machine (windowed Editor, machine locked):
- Four notes held: on-screen C4 (dragged: X 0.018, Y 0.188), on-screen
  C5, computer keyboard Z (note 48, through an added keyboard device and
  `KeyboardSynthInput`), MIDI E4 from the fake port. Sounding before:
  ids 1 to 4. `AudioSettings.Reset`, then C5 released at once. After:
  ids 1, 3, 4 sound, three notes played again with their pitches and
  velocities (60 0.600, 48 0.800, 64 0.787), X 0.018 and Y 0.188 sent
  again for id 1, id 2 not restarted and its `NoteEnded` raised. After
  the three releases: no voice, no held note.
- M8 tests (7, with the phase 1 category's) and MIDI (21) passed.

Captures: none.

Docs: `Design.md` §4.5 gap 9 (what the generator now does), §10.2 (a
row), §11 (the limitation reworded: notes restart from their attack; a
domain reload still loses them), §13.4 (one row), §2.1 (counts);
`Backlog.md` §1 check 10 (held notes should continue).

Owner checks open: check 10 now includes held notes.

Deviations: none.

Notes:
- The category `M12` also selects phase 1's M12 tests (aliasing, live
  block cost, margins, delay); they ran and passed with it. Their
  aliasing table is the "before" of M13: below 10 kHz, saw 72 −61.6 dB,
  84 −58.0, 96 −53.7, 108 −53.3; pulse 84 −58.0.
- Not tested: a MIDI note-off scheduled by the port's thread before the
  restart (the race the main-thread resend covers); it depends on
  thread timing and was reasoned, not provoked.

### M13: aliasing in the top octaves (2026-12-16)  Done
Built:
- `PolyBlepOscillator.PolyBlep4`: twice the residual of a unit step
  band-limited by the integrated cubic B-spline, over two samples either
  side of the step, derived from Välimäki, Pekonen and Nam (JASA 2012):
  (x + 2)^4 / 12, 1 + 4x/3 - 2x^3/3 - x^4/4, -1 + 4x/3 - 2x^3/3 + x^4/4,
  -(2 - x)^4 / 12 on the four sample intervals. Above 12 kHz (phase
  increment 0.25 or more) it falls back to the two-sample `PolyBlep`.
  Saw and pulse use it; the triangle keeps the two-sample PolyBLAMP.
- Test: `PolyBlepOscillatorTests.FourPointBlepMeetsTheAliasingTarget`
  (category `M13`): two-sample against four-sample saw, aliasing at
  notes 60 to 96 and the harmonic loss near 5, 10, 15 and 20 kHz;
  asserts the target up to note 84 and a loss under 6 dB up to 10 kHz.
- `GoldenRenderTests`: `CompareWithSavedRenders` now only logs;
  `CompareWithSavedRendersFromTheFirstSteal` keeps M11's assertion.

Verified by machine (windowed Editor, machine locked, offline):
- Step 1 of the plan met the target; step 2 (oversampling) was not
  started. `SynthAliasingTests` (the voice, filter open), below 10 kHz,
  before → after: saw 60 -68.1 → -93.0 dB, 72 -61.6 → -86.5, 84
  -58.0 → -83.9, 96 -53.7 → -81.8, 108 -53.3 → -86.9; pulse the same
  within 0.2 dB except 108 (-59.5 → -94.3). Anywhere in the band: saw 84
  -42.4 → -53.9, 108 -29.9 → -42.1 (the worst components are near
  19 to 20 kHz).
- The price, a 261.6 Hz saw against the ideal saw, two-sample →
  four-sample: harmonic 19 (4971 Hz) -0.18 → -0.49 dB, 38 (9942 Hz)
  -1.17 → -2.41, 57 (14913 Hz) -2.86 → -5.71, 76 (19884 Hz) -5.34 →
  -10.55.
- Rule 4: before the change the golden tests passed (3) and
  `SaveRenders` saved both sequences. After it, `CompareWithSavedRenders`:
  engine sequence first differs at frame 56 (its first saw step), largest
  difference 3.097e-2 at frame 28744; input sequence from frame 1,
  largest 3.636e-3 at frame 104074. New hashes recorded: engine
  `0x94A2450217381DF0` → `0x9A0782B2ECF69C2A`, input
  `0x9C1D4C12C2DCF246` → `0xD8C41194C7063C93`; all six probes of each
  changed slightly. Golden tests pass (3), block sizes 256 and 37.
- Cost: eight SVF voices 159.1 times real time (0.63 % of a core),
  against 154.3 and 163.7 in two earlier runs of the same session
  before the change: no measurable change. Ladder cases unchanged
  (38.6 times, 34.8 times with a steal every 240 frames).
- Block-size invariance (37, 64, 1024): core suite 307, all passed.
- Live equals offline: **not verified** (machine locked; to be run with
  the other live tests).

Captures: none.

Docs: `Design.md` §2.5 (the voice's per-sample line), §8 (built so far,
§8.1 row), §10.3 (the aliasing row: met), §11 (the aliasing limitation
replaced by "the top octave is a little duller"), §13.4 (one row, and
the phase 1 row updated), §2.1 (counts); `Overview.md` §6 item 2, and
the phase table and §5 text, which still said "nothing built";
`Backlog.md` §1 check 7 reworded, two small fixes (the `M12` category,
the triangle's aliasing).

Owner checks open: 7 (listen to high notes: aliasing, and whether the
top octave is duller).

Deviations: none. The plan named §8.2 as well; it holds filters, so
only §8 and §8.1 changed.

### M14: voices in SIMD groups (2026-12-16)  Done
Built:
- `Dsp`: `LadderFilter4`, `StateVariableFilter4` (four lanes sharing
  coefficients and mode) and `PolyBlepOscillator4` (four lanes sharing
  shape and pulse width, each with its own phase and increment; the
  BLEP and BLAMP branches as selects, with an early exit when no lane is
  within two samples of a step). Each lane does the scalar code's
  arithmetic.
- `SubtractiveVoice`: a note of unison 2 to 4 runs its parts' two
  oscillators and filter in lanes (`_lanes`, fixed when it starts);
  unused lanes held at 0; the noise, amplitude and pan stay per part.
  Unison 1 keeps the scalar code. The render loop is split in two
  (`RenderParts`, `RenderLanes`, with `BeginSample` and `EndSample`
  shared) and the voice switches loops when a waiting note starts.
- `SubtractiveSynth.SetScalarParts(bool)`: the parts one by one, for
  comparison.
- Tests: `SimdTests` (category `M14`, 19): lanes against parts for
  every filter at unison 2, 3, 4 and every shape at unison 4;
  block-size invariance with lanes; the speed cases.

Verified by machine (windowed Editor, machine locked, offline, Burst):
- Filter stage first, same session: eight ladder notes at unison 4,
  parts 14.8 → lanes 26.3 times real time (1.78 x), past the stop
  rule's 1.5 x, so the oscillators followed.
- With the oscillators, three runs: 1.96, 2.00 and 2.03 x on eight
  ladder notes at unison 4 (15.0 → 29.5 to 30.5 times real time; the
  existing `EightNotesAtUnisonFourSpeed` went from 14.9 to 29.9 times,
  3.35 % of a core). Eight SVF notes at unison 4: 1.27 to 1.41 x. The
  target (2 x at unison 4 with the ladder) is met.
- No case slower: unison 1 and the effects case run the same code with
  and without lanes; against the speed tests run earlier in the session
  (before M14): SVF 156.8 times (154.3 to 163.7 before), ladder 39.8
  (38.6), ladder with effects 34.6 (34.3 to 34.6), nine slots 34.8
  (34.4). A first version with the lanes as a branch inside the scalar
  loop made eight ladder notes at unison 1 0.93 x; splitting the loops
  brought it back to 0.99 x.
- Output: not bit-identical. Unison 3 with the SVF is; otherwise up to
  475 of 160 000 samples differ, by at most 3.0e-8, and with sine
  oscillators 31 417 samples by up to 7.15e-7 (Burst's vector sine;
  calling the scalar sine per lane gave the same). Under the plan's
  1e-6. The differences do not grow (the filters' feedback would spread
  a difference in their state), so they are in the output arithmetic,
  where Burst compiles the two loops differently.
- Golden renders: unchanged (they play notes of one voice), 3 passed;
  rule 4's procedure not needed.
- Block-size invariance with lanes (37, 1024 against 256): passed.
  Unison and modulation tests unchanged and passing: core 326, UI 68.
- Live equals offline: **not verified** (machine locked).

Captures: none.

Docs: `Design.md` §2.1 (the `Dsp` row, counts), §2.6 (unison parts in
lanes; the "not built" line), §7.2 (built), §10.3 (unison speed rows),
§11 (the ladder and unison cost items), §13.4 (one row); `Overview.md`
§5 and §6 item 2; `Backlog.md` P2 item 21 (lanes across notes).

Owner checks open: none new.

Deviations:
- The plan (§5.6) packs "the parts of all sounding notes into groups of
  four". Built: the parts of each note in its own group, which is
  exact for unison 4 and needs no packing (a note's parts share
  coefficients and timing). Packing across notes would change the voice
  loop into a sample-by-sample loop across notes, because each note
  updates on its own 32-frame grid; it is Backlog P2 item 21. The
  plan's targets are about unison 4 and were met.
- The noise is not in lanes: `Unity.Mathematics.Random` per part keeps
  each part's sequence, and its cost is small.

### M15: the delay network against MSVC (2026-12-16)  Done
Built:
- `Native/build.bat` run (the DLLs dated from 2026-12-11, before
  `kernels.cpp` last changed); the MSVC listing of `spn_k3_scalar`
  (`cl /FAs`, the build's flags) and Burst's code of `K3Scalar`
  (`dumpbin /disasm` of the Burst JIT cache's DLL for `StrictKernels`;
  `BurstCompilerService.GetDisassembly` answered "Unable to compile
  method" to every option string tried).
- Step 1, where the code differs. MSVC: the eight lines unrolled, the
  mix in scalar registers, the wrap a `cmove`, each position loaded and
  stored as a 4-byte value (reloaded around every store, since the
  buffer may alias the state). Burst (and clang-cl, which measures the
  same): the same unrolled mix, but the eight read addresses formed as
  a vector, from one 32-byte load of the eight positions and one of the
  eight offsets each sample, right after the previous sample's eight
  4-byte position stores. A load spanning several smaller stores cannot
  be forwarded from them, so every sample waits for the stores to
  retire; then the addresses go to general registers one by one
  (`vpextrq`, `vmovq`). Spills: none of note on either side. The
  Hadamard mix: Burst vectorises it (`vaddsubps`, blends), MSVC keeps
  it scalar; both are short.
- Step 2, two changes to `KernelCode.K3Scalar` (`Assets/Probe`), kept:
  1. the positions copied to a local array for the block and written
     back at its end;
  2. the line starts (`buffer + offset`) and lengths in locals, and one
     pointer per line and sample, read and then written.
  No third change was tried: the gap was inside the rule after two.
- Step 3: `FdnReverb` not changed. Its Burst code (same JIT cache) has
  no vector load over stored positions: each line is a separate
  `DelayLine` (pointer, mask, write index) read and written as scalars,
  which is MSVC's pattern already. The same change would need a block
  interface (it is called once per frame) for a stall it does not have.
- `Native/kernels.cpp`: `spn_k1_scalar` now uses a four-sample BLEP
  (`poly_blep4`, a copy of `PolyBlepOscillator.PolyBlep4`), because the
  C# K1 scalar kernel runs the engine's oscillator, which M13 changed.
  `spn_k1_sse` and the C# `K1Vector` keep the two-sample BLEP. The K3
  C++ was not changed.

Verified by machine (windowed Editor, unfocused, machine locked from
before 03:32 to after 04:08 local time; `M6Perf` throughput, 256-frame
blocks, 20 measurements after 3 warm-ups, ns per sample):
- Before the changes, same session, rebuilt DLLs: Burst Strict 23.15,
  Burst Fast 25.07, MSVC `/fp:precise` 10.55, MSVC `/fp:fast` 11.63,
  clang-cl 20.87 and 20.69: 2.19 x MSVC (phase 1: 2.13).
- Change 1: Burst Strict 16.32 (1.42 x), Fast 14.68; MSVC 10.63.
- Change 1 and 2: Burst Strict 13.28, Fast 7.61, MSVC 11.66 (1.14 x);
  again: 15.00, 8.09, MSVC 12.17 and `/fp:fast` 10.88 (1.23 x). Total
  1.74 x (best run) against the session's start. Burst Fast is now
  faster than every C++ build.
- Output: `NativeAndBurstOutputsAgree` after each change: K3 scalar
  0.00 difference from MSVC `/fp:precise` (as before the changes), so
  the C# output did not change. Burst Fast and the other C++ builds
  1.19e-7, as before.
- `NativeAndBurstOutputsAgree` failed before the K1 fix: K1 scalar
  2.60e-2 against every C++ build (M13's BLEP in the C# only). After:
  0.00 against MSVC `/fp:precise`. `Sonosthesia.Sound.Probe.Tests`: 15
  passed.
- `K3Vector` unchanged: Burst Strict 24.9, MSVC SSE 10.0.

Captures: none.

Docs: `Design.md` §5.2 (the cause and the new ratio), §8 requirements
row "Compiled, vectorisable DSP code", §10.1 (why MSVC did better, the
two changes, `FdnReverb` unchanged, the K1 kernel's BLEP), §13.4 (one
row); `Overview.md` §4 finding 2, §5; `Backlog.md` item 1 and two small
fixes (the probe tests hide `Dsp` changes without the DLLs; K3's
`float4` form).

Owner checks open: none new.

Deviations:
- Step 3 applied nothing to `FdnReverb`: the plan's condition (a change
  at least 1.2 x faster) was met on the kernel, but the reverb's code
  does not have the pattern the changes remove; the effects speed
  figure is M14's (34.6 times real time).
- `kernels.cpp` changed for K1, outside the plan's K3 scope, under the
  rule "the C++ kernels are changed only to keep the comparison like
  for like". The failure was M13's and went unseen because the probe
  tests were not run at M13.
- The Burst Inspector was not used (it is a window; the machine was
  locked): Burst's code was read from its JIT cache with `dumpbin`.

### M16: a second source per slot, and smooth destinations (2026-12-16)  Done
Built:
- `SubtractiveParameters`: `Mod1Scale` to `Mod8Scale` appended after
  `UnisonSpread` (80 parameters), choices of `ModSource`, default
  `None`, no smoothing; `SlotScale(slot)`; `SlotOf` knows them.
- `SubtractiveVoice.Update`: amount × source × scale per slot, the
  scale skipped at `None`. While a slot routes to `Pitch` or
  `Osc2Pitch`, the phase increments of every part (or lane) ramp
  linearly across the block from the last block's targets; to
  `PulseWidth`, the width; to `Cutoff`, the filter's four coefficients
  (`Coefficients`, added to `LadderFilter`, `StateVariableFilter` and
  their lane forms). A note's first block, and a block where the filter
  type changed, take their values at once. `ApplyRamps` runs per sample
  only while one of the three ramps is on.
  `SubtractiveSynth.SetSteppedDestinations(bool)` turns them off, for
  comparison.
- Both panels: a `ModNScale` list after each source (the desktop table's
  headings gain "Scale"); widths rebalanced (desktop lists 120 px,
  amount 150; phone lists 104 units), and the lists' text given room
  (Unity's popup keeps its text 40 px clear of the arrow, which cut
  "Mod Wheel" to "Mod W" at these widths).
- Tests: `SmoothModulationTests` (category `M16`, 29); `SimdTests`
  compares lanes and parts with the ramps on and stepped;
  `SynthPanelTests` checks the scale lists (bound, choices, default,
  both directions).

Verified by machine (windowed Editor, machine locked from before 04:08
to after 04:29 local time; offline, Burst):
- Scale on every slot: velocity to pitch (two semitones) gives 2.000 st
  with no scale, 1.000 scaled by Macro 2 at 0.5, 0.000 at 0.
- Wheel vibrato (LFO 1 to pitch, ±1 st, scaled by the wheel): 0.000,
  1.000, 2.000 st peak to peak at wheel 0, 0.5, 1.
- LFO 2 at 50 Hz on pitch, largest frame-to-frame change of the phase
  increment: stepped 1.108e-4, ramped 3.462e-6 at unison 1; 1.100e-4
  and 3.438e-6 at unison 3 (lanes): 32 times smaller.
- Cost, eight ladder notes at unison 1 with one LFO 2 route, best of
  four 10 s renders: `Cutoff` 2.9 % (38.6 against 37.5 times real
  time), `Pitch` 1.8 %. Under §5.7's 10 %, so the cutoff ramp is kept.
- Each destination routed, stepped against ramped: `Pitch`,
  `Osc2Pitch`, `PulseWidth` and `Cutoff` differ from the second block
  on; every other destination renders bit-identically.
- Block-size invariance (37, 64, 1024 against 256) with four scaled and
  ramped routes under note expressions, at unison 1 and 3: identical.
- Golden renders (no slot active): unchanged, 3 passed. The phase 2
  modulation tests pass unchanged with every scale at `None`.
- Assemblies: core 355 passed, UI 68, MIDI 21, Probe 15.
- Layout, `SynthPlay` in Play Mode: the full panel's Modulation page at
  1920 × 1080 and 1280 × 720, and the phone's Modulation tab at
  2400 × 1080 (forced Compact, 405 DPI): 78 parameters bound, none
  unknown, the 24 slot parameters and the 8 scales each bound once,
  nothing outside the panel or page, no overlap, no list's text cut
  short (least room 6 px on the full panel, 2.8 units on the phone).
- Live equals offline: **not verified** (machine locked).

Captures (windowed Editor, Game view, machine locked):
`Images/phase3-modulation.png` (1920 × 1080, Touch Lead plus slot 4,
LFO 1 to pitch scaled by the wheel at 60 %: the scale column, "Mod
Wheel" whole in source and scale) and
`Images/phase3-phone-modulation-scale.png` (2400 × 1080, the same patch
on the phone's Modulation tab, four lists and a slider per row at touch
size). The first capture showed "Mod W", which the layout check had not
caught; the check now measures each list's text against its longest
choice.

Docs: `Design.md` §2.1 (counts), §2.7 (both slot tables), §2.9 (80
parameters), §2.11 (the slot text, the diagram, the ramps, the mod
wheel), §2.13, §7.3, §10.10 (new), §11 (the mod wheel, control rate),
§13.4 (two rows); `Demos.md` status line, §3 (the table, the mod wheel
row, a new thing to notice, both pictures, the layout check), §8;
`Backlog.md` check 3f reworded, check 3l (new), item 1;
`Overview.md` §5.

Owner checks open: 3l (wheel vibrato; fast LFO 2 on pitch, pulse width
and cutoff), 3f (whether the factory patches should route the wheel).

Deviations:
- §5.7 says the voice keeps "the offset of the previous control block
  and ramps to the new one". Built: the whole phase increment, width or
  coefficient set ramps, so while such a slot is active, glide, bend,
  LFO 1's hard-wired routes and the filter envelope are smoothed the
  same way. Ramping only the offset would split every oscillator's
  increment into base and offset; the result differs only in shape
  within one 0.67 ms block.
- `SimdTests.LanesEqualThePartsForEveryShape`: the sine case now allows
  2e-6 when ramped (1.43e-6 measured; 7.15e-7 stepped, as at M14). The
  plan's 1e-6 still holds for every other shape and for the stepped
  run.
- The desktop lists went from 150 to 120 px and the amount slider from
  170 to 150 px so that the scale column fits beside the macros; the
  phone's from 118 to 104 units.

**Hand-over note** (checkpoint, D11). Open `Assets/Scenes/Sound/SynthPlay.unity`
and enter Play Mode. On the Modulation page, put slot 5 on LFO 1, scale
Mod Wheel, destination Pitch, amount about +1.0 st, then hold a note and
move the mod wheel (on screen or CC 1): the vibrato should follow it.
Then route LFO 2 to Pitch, then Pulse Width (Pulse shape), then Cutoff,
and raise LFO 2 Rate to 50 Hz. Known not to work or not checked: no
factory patch has a wheel vibrato slot (check 3f); live equals offline
after M10 to M16 and M9's Editor runs need the machine unlocked; the
Inspector's Modulation page has not been seen on screen. Open owner
checks: Backlog §1, of which 3l and 3f are this milestone's.

### M17: phase report and close-out (2026-12-16)  Done
Built: no code. The phase summary at the top of this section.

Verified by machine (machine locked from before 04:40 to after 05:05
local time; the Editor windowed and unfocused):
- Windows player of `SynthPlay` rebuilt with every phase 3 change:
  succeeded, 178.3 MB, 62 s. Run with `-soundMeasure 300` and no other
  option (its built defaults: direct path, 384 frames ahead; this is the
  player run M9 left): 0 late over 4082 sequence events (smallest
  margin 327 frames) and 1000 live notes (smallest 135, p1 173, median
  510); send to block median 5.06 ms, p99 10.39, max 11.20; longest
  frame 55.3 ms (two of 55 ms at 78 s, no GC); 0 dropped, clamped or
  dspTime gaps; eight ladder notes 2.42 % of a block (unison 1) and
  3.62 % (unison 4). JSON `M17-defaults-20261216-034720.json` (UTC).
  The player came up focused.
- `SceneTests`: 6 of 6 passed (the five scenes and `SynthPlay` forced
  Compact). Not rebuilt: no builder changed since M5.
- APK rebuilt, the first in `Unity/`: succeeded, 45.5 MB (content
  826.7 MB before compression), 785 s, 0 errors, 51 warnings (CS9084 in
  `FdnReverb` among them); about 14 minutes with both target switches.
  The Editor is back on `StandaloneWindows64`. `adb devices`: none
  attached, so it was not run.
- The settings files both builds reserialised (URP, graphics, volume,
  TextMesh Pro fallback, project, graphics and multiplayer settings)
  were discarded; the working tree is as before the builds.
- Not run: the live tests of `PlayTests`, M6's Editor configurations
  (machine locked; Backlog item 22).

Captures: none new (M16's are the phase's last; no other picture
changed).

Docs (rule 3 of the repository's `AGENTS.md`):
- This plan moved to `Docs/Sound/Done/` (its name kept; its relative
  links rewritten); every link to it fixed (`Design.md`, `Overview.md`,
  `Backlog.md`, `Phase4-FineGrainedControl.md`); `Unity/AGENTS.md`'s
  sound rows and test counts.
- `Design.md`: the status line (after phase 3), §2.12 (the APK and the
  Windows player in `Unity/`), §4.6 (the M17 player run), §11's
  introduction, §12 (the live-input risk), §13.4 and §13.5 (links).
- `Demos.md`: the status line dated, §3 (the Windows player run, the
  APK), §9 (the counts at the close).
- `Backlog.md`: item 1 (this plan) removed; item 22 (M9's Editor
  measurements) added in P1; item 23 (the other destinations) in P2;
  item 19 (the players after the merge) removed, done; item 18 and a
  small fix updated; phase 4's item names what to reconsider.
- `Overview.md`: the documents table, the phase table (phase 3
  finished, 2026-12-14 to 16), §3 (the direct path in the diagram and
  text), §5, §6 items 1 to 3.
- `Phase4-FineGrainedControl.md`: its status line (phase 3 finished)
  and its link to this plan.

Owner checks open: all of §7 (see the summary).

Deviations:
- M9 stays Partly done: its Editor measurements need the machine
  unlocked, which it was not from M9 to M17. They are Backlog item 22
  (P1). The plan is moved to `Done/` anyway, as M17 says: everything
  it planned is built, and what is left is verification.
