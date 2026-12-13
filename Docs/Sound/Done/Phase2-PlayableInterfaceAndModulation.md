# Sound - Phase 2: Playable Interface, Presets, Effects and Modulation

Implementation plan for the second phase of the sound synthesis engine: a
UI Toolkit keyboard and patch panel for the phase 1 synthesizer, then
presets, effects, per-note expression with a modulation matrix, and
unison.

**Status: planned on 2026-12-12. Stage A (M1 to M8) built on 2026-12-12,
committed in `6f0a5dc`. On 2026-12-13 the owner asked to go on without
stopping at the play checkpoints, committing each stage, with Android as
the track for touch (§11). Stage B (M9) built on 2026-12-13, committed in
`ebb8bdf`. Stage C (M10, M11) built on 2026-12-13, committed in
`ad4294f`. Stage D (M12, M13) built on 2026-12-13, committed in
`61038f4`. Stage E (M14) built on 2026-12-13, committed in `6dddfa6`.
Stage F (M15) and the phase report (M16) done on 2026-12-13. Phase 2
is finished; every owner check is still open.**

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Done/Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md):
  its §2 (rules), §6 (engine design) and §10 (results, and the commands
  that worked). Phase 2 builds on that code and keeps its rules.
- [Design.md](../Design.md) §6.1 (licence) and §7 (architecture). (Until 2026-12-13 this
  was `Overview.md`; references to "the Overview" below mean `Design.md`,
  whose section numbers are the same.)

Where this document and an earlier one disagree, this document wins for
phase 2, and the disagreement goes in the implementation log.

## Contents

1. [What phase 2 delivers](#1-what-phase-2-delivers)
2. [Decisions taken by the owner](#2-decisions-taken-by-the-owner)
3. [Rules](#3-rules)
4. [Environment](#4-environment)
5. [UI Toolkit facts for Unity 6.7](#5-ui-toolkit-facts-for-unity-67)
6. [Layout](#6-layout)
7. [Design fixed for this phase](#7-design-fixed-for-this-phase)
8. [Milestones](#8-milestones)
9. [Checks only the owner can make](#9-checks-only-the-owner-can-make)
10. [Working method and hand-over](#10-working-method-and-hand-over)
11. [Implementation log](#11-implementation-log)

## 1. What phase 2 delivers

The aim is an instrument the owner can sit down and play with, early, and
that grows in stages. Each stage ends at a play checkpoint.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Reusable UI Toolkit controls (knob, piano keyboard, wheels, envelope graph, scope, meter, voice lamps); a patch panel for the phase 1 synth; a screen-space scene, a world-space scene and a custom Inspector that all use the same controls | M1 to M8 |
| B | Presets: save, load, factory patches | M9 |
| C | A stereo signal path and three effects (chorus, delay, reverb) with their panel section | M10, M11 |
| D | Per-note expression (each note instance carries its own X and Y) and an eight-slot modulation matrix, with the keyboard sending expression from drags | M12, M13 |
| E | Unison | M14 |
| F | A build for a touch tablet or phone | M15 |
| | Phase report | M16 |

Not in phase 2, and not to be started: serious performance work
(measurements without the Profiler, in player builds, on a headset), the
input latency rework, the aliasing fix for the top octaves, vectorised
voices, multi-breakpoint envelopes, wavetables, XR interaction, any
bridge to Control Signals, any GPL extension. The phase 1 list of things
to reconsider (its §10, items 1 to 9) stays open for a later phase, apart
from what unison and the note model touch here.

## 2. Decisions taken by the owner

Taken on 2026-12-12, from proposals with options. They are not open to
reinterpretation.

| Question | Decision |
| --- | --- |
| Engine additions beside the UI | Presets, basic effects, modulation matrix and unison. The input latency rework was offered and not chosen |
| Envelope editing | A custom ADSR graph element. Unity's `CurveField` is Editor-only (§5) and `AnimationCurve` is not used |
| Where the controls must be shown working | A screen panel in the Game view, a world-space panel, and an Editor Inspector. Not XR with a headset |
| Extras | Oscilloscope and level meter; pitch-bend and modulation wheels with octave shift; external input mirrored on the on-screen keyboard and knobs; a voice activity display |
| Note model | Not limited to MIDI's one instance of a note at a time: the same key pressed twice (two fingers) gives two notes with independent life cycles. Per-note vertical and horizontal drag maps to synthesis parameters such as bend, timbre or pulse width |
| Per-note control model | Note expressions through the modulation matrix: each note instance carries continuous values that are modulation sources; the patch decides what they do |
| Testing several note instances | A touch screen on the development PC, and a tablet or phone build. No latch mode for the mouse |
| Modulation routing on the panel | A slot table: rows of source, destination and amount |
| How agents check the UI | A windowed Editor with screenshots |
| Performance | Serious performance testing (without the Profiler, in builds) is postponed; the owner wants to play first |

Defaults proposed by the planner and not objected to: the UI comes first,
on the current synth, then the engine stages; presets are JSON files; a
flat dark theme; knobs driven by vertical drag.

## 3. Rules

Phase 1's rules (its §2) all still apply: work only in `SoundSynthesis/`
and `Docs/Sound/`; leave `ReactiveGeometry` alone and never command its
Editor; no dependency on Control Signals; write only what a milestone
needs; MIT with an SPDX line and an origin comment in every source file,
no GPL source followed; real-time code rules; `Dsp` and `Engine` never
use `UnityEngine.Audio`; hearing safety; do not accept licences or
install software; do not commit or push unless asked; report what was
measured.

Added for phase 2:

1. **Existing behaviour is kept.** With every new feature at its neutral
   setting (effects off, no modulation slots, unison 1, expressions at 0)
   the engine's output is bit-identical to phase 1's. A golden test
   (M10) holds this for every later milestone. Block-size invariance and
   live-equals-offline stay mandatory for every engine milestone.
2. **Controls do not know the engine.** The control assembly
   (`Sonosthesia.Sound.UI`) references neither `Sonosthesia.Sound.Engine`
   nor `Sonosthesia.Sound.Unity`. A test enforces it, as phase 1 does for
   host independence.
3. **Model and element are separate.** Every control keeps its behaviour
   (value mapping, pointer tracking, note instances) in a plain C# class
   with no `VisualElement` in it, tested in EditMode without a panel. The
   element draws and forwards events.
4. **UI Toolkit practice.** Before writing UXML, USS or a custom
   element, load the `unity:using-unity` skill and read its `ui-uitk`
   guide with the references it names (`custom-elements`, `painter2d`,
   `pointermanipulator-guide`, `uss-guide`, `common-issues`), and its
   `unity-pipeline` guide for captures. Structure in UXML, styling in
   USS, no inline `style` attributes in UXML. Use the Panel Renderer
   component, not UI Document (§5).
5. **An agent cannot see or hear.** A screenshot the agent has opened and
   looked at is evidence of layout only. Never write that a control
   "feels" a certain way or that something sounds right. Feel, sound and
   touch are owner checks (§9).
6. **The owner's Editor.** If an Editor is already open on
   `SoundSynthesis`, use it and leave it open. Do not enter or leave Play
   Mode, recompile or run tests in it without having been asked in this
   session, because the owner may be playing. Otherwise open one, and
   close it when the work is done.
7. **Performance.** Do not run Profiler-free, player or long soak
   measurements. Keep the existing speed test passing and record its
   figure when an engine milestone changes it; that is all.
8. **Numbers in text are formatted with the invariant culture.** The
   machine's culture prints decimal commas.

## 4. Environment

As phase 1 §3, with these changes. Checked on 2026-12-12.

| Item | Value |
| --- | --- |
| Editor Software Terms for 6000.7.0f1 | Still not accepted (`unity terms status`). Only the owner can accept them, by opening the project once in a windowed Editor |
| Headless capture | `unity command capture game_view --output-path <png>` returned a 1280 x 720 image from the headless Editor on an empty scene. Whether it shows a UI Toolkit panel there is not yet known (M1) |
| Capture commands in this project | `capture game_view`, `capture runtime_element` (one element of a live runtime panel, by `--selector`, optional `--panel`), `capture editor_window` and `capture editor_element` (not in batch mode), `capture scene_view` |
| Packages | As phase 1, plus `jp.keijiro.rtmidi` 2.2.0 and the embedded `com.sonosthesia.sound.midi`. `com.unity.ugui` 2.7.0 is present (the world-space raycaster lives in it) |
| Android module | Installed for 6000.7.0f1 by the owner (2026-12-13), with its SDK and `adb`. No device was attached on 2026-12-13. There is no touch screen on the development PC: touch is checked on Android |
| Commands that work | Phase 1 §10, "Driving the Editor: commands that worked" |

Windowed Editor, once the terms are accepted: find the open command with
`unity open --help` and record the exact line in the log at M1. Until
then, work headless as in phase 1; everything except the Inspector
capture can be tried that way.

Screenshots go outside the repository while working. A small number of
final captures per stage may be kept in `Docs/Sound/Images/` and linked
from the log.

## 5. UI Toolkit facts for Unity 6.7

Marked as in the Overview: **[api]** read by reflection from the
6000.7.0f1 Editor on 2026-12-12, **[doc]** read in the 6000.7 manual,
**[measure]** unknown until M1.

- `UnityEditor.UIElements.CurveField` is in `UnityEditor.CoreModule`;
  there is no `UnityEngine.UIElements.CurveField` **[api]**. The manual
  calls it an Editor-only control **[doc]**. It cannot appear in a
  runtime panel.
- `UnityEngine.UIElements.PanelRenderer` exists **[api]**. The manual
  states that the UI Document component is obsolete, superseded by Panel
  Renderer, and can no longer be added to new GameObjects in the Editor
  **[doc]**. The `UIDocument` type still exists and carries no
  `[Obsolete]` attribute **[api]**.
- A Panel Renderer's visual tree is not ready in `Awake` or `OnEnable`
  and may not be ready in `Start`. Code that queries elements registers
  `RegisterUIReloadCallback` in `Awake` and removes it in `OnDestroy`;
  the callback runs again after a live reload of the UXML **[doc]**.
- `PanelRenderMode` has `ScreenSpaceOverlay` and `WorldSpace` **[api]**.
  A world-space panel is sized through the Panel Renderer
  (`worldSpaceSizeMode`, `worldSpaceSize`, `pivot`) and the Panel
  Settings pixels-per-unit **[api]** **[doc]**.
- World-space input goes through a Panel Input Configuration component:
  physics layers to raycast against, a maximum distance, and event
  cameras **[doc]**. `WorldDocumentRaycaster` is in the `UnityEngine.UI`
  assembly **[api]**. What a panel needs in the scene to be hit by the
  mouse: see the M1 findings at the end of this section.
- `Painter2D`, `UxmlElementAttribute`, `ToggleButtonGroup`,
  `DropdownField` and `TabView` are in `UnityEngine.UIElementsModule`
  **[api]**. There is no built-in rotary control.
- `PanelSettings.targetTexture` exists **[api]**: a panel can render to a
  texture if a capture route needs it.
- Measured at M1 (2026-12-12), details in the M1 log entry:
  - A world-space Panel Renderer adds a `BoxCollider` to its object in
    Play Mode. With that and a camera tagged `MainCamera`, mouse events
    reach the panel with no EventSystem and no Panel Input Configuration.
  - A `DropdownField`'s pop-up opens inside a world-space panel, clipped
    to the panel, and a choice can be picked in it.
  - Two touches on a virtual `Touchscreen` (Input System) reach one
    element of a screen panel as pointer ids 1 and 2. Whether the PC's
    real touch screen does the same is still an owner check.
  - Headless, `capture game_view` shows both panels in Edit and Play
    Mode, but most text glyphs are missing. Windowed, text renders; in
    Edit Mode only the screen-space panel renders in the Game view.
  - `capture runtime_element` works on screen panels only ("draws
    directly into cameras" for world-space ones).

Manual pages, all under
`https://docs.unity.com/en-us/engine/6000.7/manual/uitoolkits/uielements/`
(append `.md` to fetch Markdown):
`uie-support-for-runtime-ui/uie-render-runtime-ui/panel-renderer-component`,
`uie-support-for-runtime-ui/world-space-ui/create`,
`uie-support-for-runtime-ui/world-space-ui/panel-input-configuration`,
`uie-structure-ui/uie-custom-controls/uie-create-custom-controls`,
`uie-element-ref/uie-uxml-element-curve-field`.

## 6. Layout

Create each item at the milestone shown, not before.

```text
SoundSynthesis/
  Packages/
    com.sonosthesia.sound/                         existing; engine and host changes
    com.sonosthesia.sound.midi/                    existing; mapping change at M12
    com.sonosthesia.sound.ui/                      M1   MIT
      package.json  LICENSE.md
      Runtime/Controls/  Sonosthesia.Sound.UI.asmdef          M1   controls; no engine reference
      Runtime/Synth/     Sonosthesia.Sound.UI.Synth.asmdef    M7   panel and bindings for the subtractive synth
      Editor/            Sonosthesia.Sound.UI.Editor.asmdef   M8   custom Inspector
      Tests/EditMode/    Sonosthesia.Sound.UI.Tests.asmdef    M1
  Assets/
    UI/                  PanelSettings assets and the theme    M1
    Patches/             factory patches (.json text assets)   M9
    Scenes/
      ControlGallery.unity     M3   every control on its own, no audio
      SynthPlay.unity          M7   screen-space panel and keyboard
      SynthWorldSpace.unity    M8   the same panel placed in a 3D scene
Docs/Sound/
  Phase2-PlayableInterfaceAndModulation.md   this file; the log in §11 is filled in as work proceeds
  Images/                                    optional kept captures
```

- UXML and USS for a control or the panel live beside its C# in the
  package. Add `com.sonosthesia.sound.ui` to `"testables"`.
- `Sonosthesia.Sound.UI.Synth` references `Sonosthesia.Sound.UI`,
  `.Engine` and `.Unity`. It does not reference the MIDI package.
- Inside `namespace Sonosthesia.Sound...` a bare `Unity.` resolves to
  `Sonosthesia.Sound.Unity` (phase 1 finding); write `global::Unity.` or
  a using directive. The same care applies to `UI.`.
- Scenes and assets are created through the Editor, never by writing
  YAML by hand.

## 7. Design fixed for this phase

Fixed so that work done at different times fits together. Anything not
stated is the implementer's choice; record choices later work depends on.

### 7.1 Parameter metadata

`SubtractiveParameters.Info(SubtractiveParam)` in the Engine assembly
returns, beside the existing `ParamSpec`:

| Field | Meaning |
| --- | --- |
| `id` | The enum name. It is the stable name used in patches; enum order may change, names may not |
| `label` | Short display text |
| `group` | Oscillators, Filter, AmpEnvelope, FilterEnvelope, Lfo, Performance, Output; later Effects, Modulation, Unison |
| `unit` | None, Hz, Seconds, Semitones, Cents, Octaves, Decibels, Percent |
| `taper` | Linear; Exponential (for ranges whose minimum is above zero, such as Hz); Power (a cubic curve for times that start at zero) |
| `kind` | Continuous, Choice (with its labels), Toggle |
| `persist` | False for performance values that a patch must not store (`PitchBendSemitones`; later `ModWheel`) |

With it: `ToNormalised(value)`, `FromNormalised(t)` and
`Format(value)`. Every control works in normalised 0 to 1 and shows the
formatted value.

New parameters are appended to `SubtractiveParam`;
`SubtractiveParameters.Count` must stop depending on `MasterGainDb`
being last.

### 7.2 Patch storage on the component

`SynthPatch` (in `Sonosthesia.Sound.Unity`, serialisable by Unity and by
`JsonUtility`): a name, a format version, and a list of `{ id, value }`
entries keyed by parameter `id`. Missing entries take the parameter
default; unknown entries are ignored and counted.

`SubtractiveSynthGenerator` replaces its per-parameter serialised fields
with one `SynthPatch initialPatch`. Migrate the existing scene so it
plays as before. The component gains:

```csharp
public event Action<int, float, float> NoteStarted;      // voiceId, pitch, velocity
public event Action<int> NoteEnded;                       // voiceId
public event Action AllNotesEnded;
public event Action<SubtractiveParam, float> ParameterChanged;
public void ApplyPatch(SynthPatch patch);                 // sets every persisted parameter
public SynthPatch CapturePatch(string name);              // current targets
```

The events are raised on the main thread whenever any input calls the
component. They are what lets the on-screen keyboard show notes played
from elsewhere and the knobs follow a MIDI controller. A caller
recognises its own notes by the voice identifiers it was given.

Outside Play Mode, `SetParameter` and `ApplyPatch` write `initialPatch`;
in Play Mode they also send events to the engine, as now.

### 7.3 Controls (`Sonosthesia.Sound.UI`)

Each is a `[UxmlElement]` custom control whose colours and sizes come
from USS (custom style properties for what `Painter2D` draws). All
pointer handling uses pointer events and pointer capture, so mouse, touch
and a world-space ray behave alike.

| Control | Fixed behaviour |
| --- | --- |
| `Knob` | Value 0 to 1, `INotifyValueChanged<float>`. Vertical drag, 200 px for the full range; Shift divides by ten; double-click returns to the default; mouse wheel steps; arrow keys when focused. A 270-degree arc; bipolar option (arc from the centre); optional step count for stepped values. Shows a label and a value string supplied by the binding |
| Slider, toggle, choice | The built-in `Slider`, `Toggle` and `ToggleButtonGroup`, styled by the theme. `DropdownField` only where a list is long (modulation sources and destinations); if its pop-up fails in a world-space panel (M1), use a stepper (previous, next) there |
| `PianoKeyboard` | Lowest note and octave count; drawn with `Painter2D`, hit-tested by arithmetic. **Every pointer press starts a note instance**, whatever is already sounding: the same key pressed by two pointers gives two instances. An instance holds its pointer id, note, press point, velocity and current X and Y. Dragging does not retrigger or change the note: drag is expression (below). Events: `notePressed`, `noteMoved`, `noteReleased`. Each live instance is drawn as a marker at its pointer with a line from its press point. `SetExternalNote(note, on)` lights keys played from elsewhere. Octave down and up buttons shift the range by 12 |
| Velocity | From where the key is pressed: 0.2 at the top of the key to 1.0 at the bottom, linear |
| Expression | X = horizontal travel since the press divided by the width of one octave, clamped to -1..1. Y = upward travel since the press divided by the key height, clamped to -1..1. Both start at 0 |
| `Wheel` | A vertical strip, value -1..1 or 0..1. The pitch wheel springs back to 0 on release; the modulation wheel stays |
| `EnvelopeGraph` | Attack, decay, sustain, release as properties, plus a changed event. Three draggable handles (attack peak, decay end at the sustain level, release end). Each time segment has a fixed share of the width and maps its time with the parameter's taper, so the graph does not rescale under the pointer. Curves are drawn from the `AdsrEnvelope` definition (its file header states it). Internally the drawing iterates a list of segments, so a later envelope with more segments can reuse it; no other provision is made for that |
| `Scope` | Draws the latest samples it is given, starting at a rising zero crossing when there is one |
| `Meter` | Peak with hold, and a clip lamp |
| `VoiceLamps` | One cell per note slot: free, sounding (brightness from level), released, stolen |

### 7.4 Feedback from the audio thread

`SynthMonitor`: a native block created by the control part and freed in
its `Dispose`. The real-time part writes it every block; the main thread
reads it without a lock. It is for display, and a torn read is accepted.

- a ring of the last 4096 output samples (mono sum) with a write counter;
- per note slot: voice identifier, envelope stage, level, pitch, flags;
- peak per channel since the last read, and the clamp count.

The UI reads only through methods on the generator that check the
instance exists in the same main-thread call (the block is freed on the
main thread, so this is safe). No pointer to it is kept by UI code.

### 7.5 Panel and inputs (`Sonosthesia.Sound.UI.Synth`)

- `SubtractiveSynthPanel`: one UXML layout with sections by parameter
  group, bound to a `SubtractiveSynthGenerator` by parameter `id` (an
  attribute on each control in the UXML). One binding class serves the
  runtime panel and the Inspector; the Inspector supplies a hook that
  records undo and marks the object dirty before a change.
- `SynthKeyboardInput`: connects a `PianoKeyboard` and the wheels to the
  generator (note on and off with voice identifiers per instance; later,
  expressions), and lights keys for notes started by other inputs.
- Controls refresh from `ParameterChanged` and from a per-frame poll of
  the monitor.
- Theme: one USS file of variables (flat, dark), reference resolution
  1920 x 1080, scale with screen size.

### 7.6 Presets (stage B)

- A patch file is the JSON of a `SynthPatch`, one file per patch.
- User patches: `Application.persistentDataPath/Patches/`. Factory
  patches: text assets under `Assets/Patches/`, listed on the preset
  component; they cannot be overwritten.
- Preset bar: name, previous, next, save, save as, revert, initialise.
- Loading a patch sets parameters through the normal events (smoothed
  ones ramp); it does not stop notes.
- Factory patches are written by an agent from parameter knowledge, not
  by ear. Say so in the log; the owner tunes or replaces them.

### 7.7 Stereo and effects (stage C)

```text
notes -> sum (stereo) -> chorus -> delay -> reverb -> master gain -> safety stage -> output
```

- The engine renders two channels. A note has a pan in -1..1 with a
  balance law: both channel gains are 1 at the centre, one falls linearly
  to 0 at the far side. At centre pan the two channels equal the phase 1
  mono signal exactly. The generator declares stereo.
- Effects run inside the engine's own block cutting, so block-size
  invariance holds with effects on. Anything that modulates (the chorus
  LFO) advances with engine frames.
- Each effect has an on toggle and a mix. Off means not processed: wet
  fades over 20 ms, then the effect is skipped and its state cleared.

| Effect | Source to write from | Parameters |
| --- | --- | --- |
| Interpolated delay line (primitive) | Standard fractional delay; Dattorro, "Effect Design" part 2 (1997) | |
| Chorus | Dattorro part 2: two modulated taps, one per channel, quadrature LFO | `ChorusOn`, `ChorusRateHz`, `ChorusDepth`, `ChorusMix` |
| Delay | Stereo feedback delay with a one-pole low-pass in the loop | `DelayOn`, `DelayTimeSeconds` (to 2 s), `DelayFeedback` (to 0.95), `DelayMix` |
| Reverb | Feedback delay network with input diffusion: promote the phase 1 probe kernel (written from Signalsmith, "Let's Write A Reverb", and Jot's FDN) to a Dsp primitive | `ReverbOn`, `ReverbDecaySeconds`, `ReverbDamping`, `ReverbMix` |

Feedback paths get the same anti-denormal constant phase 1 uses.

### 7.8 Note expressions and modulation (stage D)

**Expressions.** A new event kind `NoteExpression` carries a voice
identifier, an expression index (`X` = 0, `Y` = 1) and a value in -1..1.
Each note holds its expressions, starting at 0 and smoothed linearly over
20 ms at the control rate. The generator gains
`SetNoteExpression(int voiceId, NoteExpression expression, float value)`
and its `...At` form. The keyboard input sends a change at most once per
frame per note and expression.

**Sources.** `None`, `Velocity`, `Key` ((pitch - 60) / 60), `AmpEnvelope`,
`FilterEnvelope`, `Lfo1` (the existing global LFO), `Lfo2` (new, per
note, restarted at note start), `NoteX`, `NoteY`, `ModWheel`, `Macro1` to
`Macro4`.

**Destinations**, with the range one unit of amount covers: `None`,
`Pitch` (24 semitones), `Osc2Pitch` (24 semitones), `PulseWidth` (0.49),
`Osc1Level`, `Osc2Level`, `NoiseLevel` (1), `Cutoff` (8 octaves),
`Resonance` (1), `Level` (gain times 1 + m, not below 0), `Pan` (1).

**Slots.** Eight, each three parameters: `Mod1Source`, `Mod1Destination`,
`Mod1Amount` (-1..1) to `Mod8...`. Being parameters, they travel by the
existing events, are stored in patches by name, and bind to the panel
like any other. The panel shows the amount in the destination's unit.

New parameters: `ModWheel` (0..1, not persisted), `Macro1` to `Macro4`
(0..1), `Lfo2RateHz`, and the 24 slot parameters.

**Evaluation.** Per note, at the control rate, in the note's update: read
the sources, add each active slot's contribution to its destination's
offset, apply the offsets to the base values, clamp to the parameter
ranges. The hard-wired routes of phase 1 (`FilterEnvOctaves`,
`LfoToPitchSemitones`, `LfoToCutoffOctaves`, `FilterKeyTrack`) stay as
they are.

**MIDI.** CC 1 now sets `ModWheel` (it set `LfoToPitchSemitones` in
phase 1). The on-screen modulation wheel sets the same parameter.

### 7.9 Unison (stage E)

- Polyphony stays at eight notes. Each note owns up to four unison
  voices: `MaxNotes = 8`, `MaxUnison = 4`. Stealing works on notes, as
  now.
- The note owns the envelopes, glide, expressions and modulation. Each
  unison voice owns its oscillators, noise and filter.
- `UnisonVoices` (1 to 4), `UnisonDetuneCents` (0 to 50), `UnisonSpread`
  (0 to 1). For n voices, voice k is detuned by
  detune x (2k / (n - 1) - 1) cents and panned by spread times the same
  factor; one voice is centred and not detuned. Gain is divided by the
  square root of n. Voice k starts its oscillator phases at k / n of a
  cycle, so the result is deterministic.

## 8. Milestones

Each lists what to build, the machine checks, and what to record in §11.
A capture counts as a check only when the agent has opened the image and
states what it shows.

### Stage A: interface on the current synth

#### M1: UI workspace and probes

Build the package skeleton, the theme, one Panel Settings asset and a
throwaway probe scene. Answer, with evidence, and record:

- the command that opens a windowed Editor, or that the terms are still
  not accepted and the work is headless;
- a Panel Renderer showing a UXML document with a label, a `Slider`, a
  `Toggle`, a `ToggleButtonGroup` and a `DropdownField` appears in
  `capture game_view`, in Play Mode and in Edit Mode, windowed and
  headless;
- `capture runtime_element` returns one element by selector;
- a custom `[UxmlElement]` control that draws an arc with `Painter2D`
  compiles and appears;
- how a test delivers pointer events to an element of a runtime panel,
  including two simultaneous touches with different pointer ids;
- a world-space panel appears in a capture, and what the scene needs for
  mouse input to reach it;
- whether the dropdown pop-up appears in the world-space panel;
- the same custom control inside `CreateInspectorGUI`, captured with
  `capture editor_window` (windowed only), and whether a scheduled
  update runs there in Edit Mode.

Also add the test that the control assembly references neither engine
assembly. Correct §5 with what was found. Delete the probe scene.

**Done when:** every question has an answer or a stated reason it could
not be answered.

#### M2: parameter metadata and patch storage

§7.1 and §7.2. Tests: every parameter has metadata; normalised mapping
round-trips within 1e-5 and is monotonic; `Format` uses a point as the
decimal separator; `SynthPatch` survives JSON and Unity serialisation;
missing and unknown entries behave as stated; the events fire once per
call; the migrated scene's offline render equals the render from before
the migration; every phase 1 test still passes (adapted where it read
the old fields, without weakening an assertion).

#### M3: knob, built-in controls and the gallery

`Knob` with its model; theme styles for slider, toggle and choice group;
`ControlGallery.unity` showing each state (default, bipolar, stepped,
disabled, focused). Tests on the model: drag distance to value, fine
drag, double-click reset, stepping, clamping, wheel and keys; the
element raises one change event per change. Captures of the gallery.

#### M4: piano keyboard and wheels

`PianoKeyboard` and `Wheel` with their models. Tests on the model: key
under a point for white and black keys across the range; velocity from
the press position; two pointers on the same key give two instances with
independent releases; ten simultaneous pointers; a pointer dragged off
the keyboard keeps its instance until release; X and Y values for known
drags; pointer cancel releases the instance; octave shift keeps held
instances sounding at their original notes; the pitch wheel returns to
0. One test through real pointer events by the route M1 found. Captures:
idle, several instances with markers, external notes lit.

#### M5: envelope graph

`EnvelopeGraph` with its model. Tests: handle positions for known
values; dragging each handle changes only the values it stands for and
clamps at the parameter ranges; the drawn curve passes through the
points `AdsrEnvelope` gives at the segment ends and midpoints (compare
against the primitive). Captures for three envelope shapes.

#### M6: monitors

`SynthMonitor` (§7.4) in the host; `Scope`, `Meter`, `VoiceLamps`.
Tests: after a live note the ring holds a signal of the note's frequency
and the note slot shows its identifier and stage; the peak matches the
report's; no managed allocation on the audio path (the phase 1 method);
live still equals offline; reading with no instance is safe. Captures in
the gallery with fed data.

#### M7: synth panel and the play scene

`SubtractiveSynthPanel`, `SynthKeyboardInput`, `SynthPlay.unity` with
the panel, monitors, wheels and keyboard, and the computer-keyboard and
MIDI inputs on the synth. Tests: every persisted parameter has exactly
one bound control and every bound control names a real parameter; moving
a control sends the expected `SetParameter`; a `ParameterChanged` from
elsewhere moves the control without echoing a second event; pressing and
releasing keys through the model produces the expected note events with
distinct voice identifiers for two instances of one key; a note started
by another input lights its key and one started by the keyboard itself
does not double. Capture of the whole scene in Play Mode at 1920 x 1080
and at 1280 x 720; check that nothing overlaps or is cut off.

#### M8: Inspector and world-space scene

Custom Inspector for `SubtractiveSynthGenerator` built from the same
panel (Edit Mode edits the initial patch, with undo, dirty marking and
prefab overrides; Play Mode also drives the engine). `SynthWorldSpace.unity`
with the panel and keyboard as world-space panels in a simple 3D scene.
Tests: an Inspector edit changes the serialised patch and can be undone.
Captures: the Inspector (windowed only), the world-space scene.

**Play checkpoint 1.** Stop here and hand over to the owner (§9). Stage
B starts when the owner says so; what the owner reports about feel may
change the later stages.

### Stage B

#### M9: presets

§7.6. Tests: save then load gives equal parameter targets and an
identical offline render; a patch written by an older parameter list
loads with defaults for the missing entries; factory patches cannot be
overwritten; names that are not valid file names are refused or
sanitised; next and previous walk factory then user patches. Five
factory patches: Init, and four that each exercise a different part of
the synth. Capture of the preset bar.

**Play checkpoint 2.** Report and continue unless told otherwise (this
applies to checkpoints 2 to 5).

### Stage C

#### M10: stereo path and effect primitives

First, before any engine change: record the golden reference. Render the
phase 1 block-invariance sequence and the default sequence of
`SequenceSynthInput` offline, and store a 64-bit hash of the sample bits
together with a few sample values in a test. Note in the log that the
hash is tied to this machine and Burst version.

Then: two-channel rendering with pan (§7.7); the delay line, chorus,
delay and reverb as Dsp primitives. Tests: golden equality on both
channels at centre pan; pan law at -1, 0 and 1; delay time by impulse to
the sample for whole delays and within 0.01 sample by phase for
fractional ones; feedback decay ratio; chorus delay modulation depth and
rate; reverb decay time within 15 % of the setting at two settings,
bounded output at the largest settings with a full-scale input, no
slow-down as the tail decays (the phase 1 denormal method); each effect
at mix 0 leaves the signal bit-identical.

#### M11: effects in the synth and on the panel

Effect parameters (§7.7), the on and off behaviour, the panel's effects
section. Tests: golden equality with all effects off; block-size
invariance and live-equals-offline with all effects on; switching an
effect off while sounding gives no step larger than the signal's own
previous sample-to-sample change; one assertion per new parameter that
it moves the measurable it names; the speed test's figure with effects
on, recorded. Capture of the section.

**Play checkpoint 3.**

### Stage D

#### M12: note expressions and the modulation matrix

§7.8 in the engine and host, and the MIDI change. Tests: golden equality
with no slots active; an expression event reaches only the note with
that identifier, with two notes on the same pitch; expression smoothing
reaches its value in 20 ms; for each source one slot to `Pitch` or
`Cutoff` moves the measurable by the expected amount; for each
destination one slot from a constant source (`Velocity`) moves it;
eight slots on one destination add; values clamp at parameter ranges;
block-size invariance and live-equals-offline with slots and expression
events in the sequence; MIDI CC 1 sets `ModWheel`.

#### M13: matrix on the panel, expression from the keyboard

The slot table (eight rows: source, destination, amount shown in the
destination's unit), macro knobs, the `Lfo2` rate, and
`SynthKeyboardInput` sending `NoteX` and `NoteY`. Tests: a drag on a
held key sends the expected expression values for that instance only,
at most one per frame; two instances of one key dragged apart send
different values; the table binds all 24 slot parameters. Add a factory
patch with `NoteX` to `Pitch` and `NoteY` to `Cutoff`. Captures.

**Play checkpoint 4.** This is the one the touch screen matters for.

### Stage E

#### M14: unison

§7.9, and its three controls on the panel. Tests: golden equality at
unison 1; at n voices the spectrum shows n components at the stated
detunings; spread 1 puts the outer voices hard left and right and
spread 0 leaves both channels equal; total level follows the square-root
rule within 0.5 dB for uncorrelated voices; stealing a note frees all
its voices within the 5 ms fade; block-size invariance; the speed test's
figure at unison 4, recorded (not judged).

**Play checkpoint 5.**

### Stage F

#### M15: touch device build

Starts only when the owner has installed the platform module and named
the device (Android is assumed; an iOS device needs a Mac). Build a
development player of `SynthPlay.unity`, laid out for the device's
screen. Record what an agent can establish: that it builds, and what the
build log says. Whether it makes sound, how touch behaves and how many
instances it tracks are owner checks. No performance measurements.

#### M16: phase report

Write the phase summary at the top of §11: what was built, each owner
check and its state, deviations, and what phase 3 should reconsider
(carrying forward phase 1's open list). Update the Overview where a
fact marked [measure] is now known.

## 9. Checks only the owner can make

List these in the log as open until the owner reports. Do not mark one
as passed on the owner's behalf.

| When | Check |
| --- | --- |
| Before M1, ideally | Accept the Editor terms for 6000.7.0f1 by opening `SoundSynthesis` once in a windowed Editor. Phase 1's listening checks (its §8) are also still open |
| Checkpoint 1 | `SynthPlay.unity`: play with the mouse, the computer keyboard and a MIDI keyboard. Knob feel (drag distance, fine mode), envelope handles, wheels, readability, whether the scope, meter and lamps are useful. On the touch screen: do several fingers give several notes, and does the same key twice give two |
| Checkpoint 1 | `SynthWorldSpace.unity`: can the panel be operated with the mouse in the 3D scene. The Inspector: is it usable in Edit Mode and while playing |
| Checkpoint 2 | Save, reload and switch patches while playing. Judge the factory patches |
| Checkpoint 3 | Listen to each effect; sweep its controls; switch it on and off while notes sound |
| Checkpoint 4 | On the touch screen: drag notes for bend and timbre; two fingers on one key dragged apart; set up routes in the table |
| Checkpoint 5 | Listen to unison at 2, 3 and 4 voices, detune and spread |
| M15 | Install the Android module through the Hub and name the device; then run the build on it |

## 10. Working method and hand-over

As phase 1 §9, with these additions.

- **Starting.** Read §11 for the first milestone not marked done. Run
  the existing tests first.
- **Order.** Milestones run in order. M2 does not need the UI and may be
  done before M1 if the Editor is not available windowed.
- **Checkpoints.** At checkpoint 1, stop and hand over. At the others,
  write the hand-over note and go on, unless the owner has asked to
  stop.
- **Hand-over note** at a checkpoint, in the log: which scene to open,
  what to try, what is known not to work, and the open owner checks.
- **Log entry format**: phase 1's, with one more line, `Captures:`
  listing each image looked at and what it showed.
- **When the plan is wrong.** As phase 1: do the smallest thing that
  keeps the milestone's purpose, record it under Deviations and correct
  this document. If the change touches a decision in §2 or a rule in §3,
  stop and ask the owner.

## 11. Implementation log

### Phase summary (2026-12-13)

All sixteen milestones are done and committed stage by stage: A
`6f0a5dc`, B `ebb8bdf`, C `ad4294f`, D `61038f4`, E `6dddfa6`, F and
the report in the commit that moved this plan to `Done/`. From
checkpoint 2 on, the owner asked for the work to go on without stopping
at the play checkpoints (2026-12-13), so **every owner check is still
open**: nobody has played, heard or touched anything phase 2 built.

**What was built.**

| Stage | Built |
| --- | --- |
| A | Parameter metadata (group, unit, taper, format) and patch storage keyed by parameter name; UI Toolkit controls, each a model and an element (knob, piano keyboard with independent note instances, wheels, ADSR graph, scope, meter, voice lamps) and a theme; one panel shown on screen (`SynthPlay`), in world space (`SynthWorldSpace`) and as the generator's Inspector; `ControlGallery` |
| B | Presets: a preset bar, JSON patches, factory patches read-only, user patches in `persistentDataPath` |
| C | A stereo engine path with pan; chorus, delay and reverb, each skipped when off and faded over 20 ms; golden renders that hold phase 1's output bit for bit |
| D | Two expressions per note (X, Y) sent by dragging a held key; an eight-slot modulation matrix with fourteen sources and eleven destinations, four macros, a per-note LFO 2, the mod wheel as a source; a Modulation page; the Touch Lead factory patch |
| E | Unison of up to four voices per note with detune, spread and 1 / √n gain |
| F | An Android development APK of `SynthPlay` from a menu item; landscape, safe area respected, a panel that keeps its reference size at any aspect |

**Against the plan's checks.** Every machine check the milestones list
passed, except where a log entry says otherwise. At the end: core 297,
MIDI 19, Probe 15, PlayTests 29, UI 50 (410); the golden renders
bit-identical with every feature neutral; block-size invariance and
live-equals-offline with effects, slots, expressions and unison; layouts
at 1920 x 1080, 1280 x 720, three device shapes and in world space with
nothing outside and no overlap. Speed figures (offline, recorded, not
judged): eight ladder voices 29 × real time; with the three effects on,
24 × (21 × in a later session); with eight slots and expressions,
24.7 ×; at unison 4, 9.2 ×.

**Owner checks, all open.** Checkpoints 1 to 5 and the Android run are
in the [Backlog](../Backlog.md) §1 (checks 1 to 3h),
with phase 1's listening checks.

**Deviations from the plan,** each in its milestone's entry:
- Live audio tests run in a headless Editor: an unfocused windowed
  Editor stalls and makes notes late (M2).
- The keyboard is a UXML document of its own so that it can be a
  separate world-space panel (M8).
- `SetParameter` writes the stored patch in Play Mode too, so the
  Inspector shows live values (M2).
- The modulation table shares one row with the envelopes and effects as
  two pages of a `TabView`; there was no height for a third row (M13).
- `MaxVoices` keeps its name and counts notes; the plan's `MaxNotes`
  was not introduced (M14).
- The plan's checkpoint 4 assumed a touch screen on the PC; there is
  none, and the Android build of M15 is the route for touch (owner,
  2026-12-13). M15 started with no device named.
- The screen panel's match mode changed to `Expand` for the Android
  layout; desktop layouts are unchanged (M15).

**Findings worth keeping.** Parameters set at frame 0 glide from their
defaults (M11). A refresh of UXML or USS in Play Mode reloads runtime
panels and releases held notes (M8). After many recompiles, run-time
text can vanish until the Editor restarts (M8). UI Toolkit has no
`:last-child`; three rules relied on it (M15). Burst refuses an x86
intrinsic behind a guard weaker than the instruction needs, but only
when it compiles for another CPU (M15).

**What phase 3 should reconsider,** with phase 1's list carried
forward:
1. **Play it first.** The phase built five stages on no feedback. The
   owner's checks may reorder everything below, most of all the knob
   feel, the factory patches, the effect ranges and the touch model.
2. **Input latency** (phase 1, items 1 to 3): 22 to 39 ms before the
   output path, the pipe, the 1056-frame margin, main-thread stalls.
   Unchanged by phase 2.
3. **Android as a platform.** Whether the scriptable audio pipeline runs
   there at all, its buffer size and latency, and voice cost on a phone
   CPU: nothing is measured. Touch targets on a phone are small (a
   knob is about 52 units, some 3 mm on a 6.5-inch phone); a tablet
   suits the current layout.
4. **Voice cost** (phase 1, item 5): unison multiplies it (9.2 × at
   unison 4 with eight ladder notes); voices are still scalar.
5. **Aliasing** (phase 1, item 4), **the ladder's level** (item 6),
   **steals** (item 7), **MIDI hot-plug** (item 8): unchanged.
6. **Measurements outside the headless Editor** (phase 1, item 9):
   still none, now including Android.
7. **A second source per slot** (vibrato on the mod wheel) and
   audio-rate modulation: the matrix has neither.
8. **Scene builders and scene tests**: the six scenes were made by
   scratch scripts that were not kept, and no test opens a scene.

State at hand-over (2026-12-12): phase 1 is complete and its results are
in its own document. `SoundSynthesis/` has uncommitted phase 1 work. The
Editor terms for 6000.7.0f1 are not accepted. No Editor is open on the
project.

Starting state (2026-12-12, implementing agent): the terms for
6000.7.0f1 are now accepted (`unity terms status`). No Editor was open on
`SoundSynthesis`; one was opened windowed. Every non-explicit test
passed before any change: core 180, MIDI 19, Probe 15, PlayMode 5.

### Driving the windowed Editor: commands that worked

`P` is the project path, `S` a scratch folder outside the repository.

```bash
export PATH="$PATH:$HOME/AppData/Local/Unity/bin"
unity open "$P" --until-ready --timeout 600              # windowed; about 1 minute warm
unity command editor set_auto_tick --enabled true --project-path "$P"
unity command script run --file "$S/Build.cs" --entry Build.Method --project-path "$P"   # builder scripts for scenes and assets; an absolute path outside the project works
unity command script eval --file "$S/probe.cs" --project-path "$P"   # await, Wait.Until(() => ...) available
unity command script eval --code 'UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Sound 1080p"); return 1;' --project-path "$P"
unity command capture game_view --width 1920 --height 1080 --output-path "$S/x.png" --project-path "$P"
unity command capture runtime_element --panel ScreenPanelSettings --selector "#name" --output-path "$S/x.png" --project-path "$P"
unity command capture editor_window --window Inspector --output-path "$S/x.png" --project-path "$P"
unity close "$P" --if-saved
```

- Test results come back as one JSON object per line (not one array).
- The Game view renders at its window size unless a fixed resolution is
  set (`PlayModeWindow.SetCustomRenderingResolution`); a capture of a
  small window is upscaled and blurred.
- In Edit Mode the Game view shows a new panel only after it repaints
  (`InternalEditorUtility.RepaintAllViews()`).
- After changing the selection from a script, the Inspector kept its old
  content until `ActiveEditorTracker.sharedTracker.ForceRebuild()`.
- Synthetic input in Play Mode through the Input System:
  `InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = p }.WithButton(MouseButton.Left))`
  (screen pixels, origin bottom left); touches with
  `InputSystem.AddDevice<Touchscreen>()` and `TouchState { touchId, phase, position }`.

### M1: UI workspace and probes (2026-12-12)  Done
Built: `Packages/com.sonosthesia.sound.ui/` (`package.json` 0.1.0,
`LICENSE.md`, in `"testables"`); `Runtime/Controls/Sonosthesia.Sound.UI.asmdef`
(no references) with `Knob` (value and its arc only; M3 adds the rest),
`Theme.uss` (variables on the class `sound-ui`), `Knob.uss`,
`SoundControls.uss` (imports the others); `Tests/EditMode/Sonosthesia.Sound.UI.Tests.asmdef`
with `AssemblyBoundaryTests`. `Assets/UI/SoundTheme.tss`,
`ScreenPanelSettings.asset` (screen space overlay, scale with screen
size, 1920 x 1080, match 0.5) and `WorldPanelSettings.asset` (world
space, 100 pixels per unit). A probe scene, UXML and scripts under
`Assets/UIProbe/` were made and deleted.
Design choices later work depends on:
- Theme variables are set on the class `sound-ui`, not on `:root`, so the
  same sheets work in a runtime panel and inside an Inspector (whose root
  is the Editor's). Every panel root and Inspector root carries
  `sound-ui`. A control's Painter2D colours are custom properties that
  refer to the variables (`--knob-value-color: var(--sound-accent)`);
  the reference resolves (the Inspector capture shows the theme colours).
- The theme lives in the package (`SoundControls.uss`); `Assets/UI/SoundTheme.tss`
  imports `unity-theme://default` and then that sheet, so built-in
  controls keep their default runtime structure and the theme overrides
  colours. An Inspector adds `SoundControls.uss` by its package path.
- No static fields in the UI assemblies (Enter Play Mode runs without a
  domain reload); custom style properties are instance fields.
Verified by machine:
- Windowed Editor: `unity open "$P" --until-ready` (terms now accepted).
- A Panel Renderer with a UXML of a label, `Slider`, `Toggle`,
  `ToggleButtonGroup` (three buttons), `DropdownField` and the `Knob`, in
  a screen-space panel and a world-space panel (560 x 520 px, 20 degrees
  of yaw): `capture game_view` at 1920 x 1080.
  - Windowed, Play Mode: both panels with all controls and text; the knob
    arc at 0.6 in the accent colour over a dark track.
  - Windowed, Edit Mode: the screen panel only (after a repaint); the
    world-space panel is not drawn in the Edit Mode Game view.
  - Headless (`-batchmode`), Edit and Play Mode: both panels and every
    control drawn, but most glyphs missing ("UI probe" shows as "U o e").
    Layout can be checked headless; text needs the windowed Editor.
- `capture runtime_element --panel ScreenPanelSettings --selector "#probeRoot"`
  returned that element alone at its pixel size. For the world-space
  panel it fails: "The element's panel cannot be captured because it draws
  directly into cameras."
- Custom `[UxmlElement]` control drawing an arc with `Painter2D`:
  compiles, appears in both panels and in the Inspector.
- Pointer events into a runtime panel from a test, two routes, both in
  Play Mode:
  - Input System: a virtual `Touchscreen` with two `TouchState` events
    (touch ids 1 and 2) on the knob gave `PointerDownEvent`s with pointer
    ids 1 and 2, type `touch`, on that element, and two ups. The up of
    touch 1 was reported at touch 2's position (not investigated; the
    keyboard tracks by pointer id, not by release position).
  - Direct: `PointerDownEvent.GetPooled(Touch, EventModifiers)` with
    `fingerId` 0 and 1 gives pointer ids 1 and 2. `GetPooled` keeps
    `touch.position` as is, so it must be given in panel coordinates;
    sent to `panel.visualTree`, the event is hit-tested and reaches the
    element under that point. This is the route for M4's test.
- World-space panel and the mouse: in Play Mode the Panel Renderer had
  added a `BoxCollider` to its object. Mouse clicks queued through the
  Input System on the world panel's knob reached it (down and up, pointer
  id 0). The scene had only a camera tagged `MainCamera`, a light and the
  two panels: no EventSystem, no Panel Input Configuration.
- Dropdown in the world-space panel: a click opened the pop-up (three
  items, inside the panel's bounds); a click on "Two" set the value to
  "Two". The stepper fallback of §7.3 is not needed.
- Inspector: a `CustomEditor` whose `CreateInspectorGUI` adds
  `SoundControls.uss`, a `Knob` and a label updated by
  `schedule.Execute(...).Every(100)`. `capture editor_window --window Inspector`
  showed the knob with the theme colours and the label. The scheduled
  update runs in Edit Mode: its counter read 14, 62 and 93 over about
  ten seconds.
- `AssemblyBoundaryTests.ControlAssemblyReferencesNeitherEngineNorHost`
  passes (compiled references and the asmdef text).
Captures: `m1_play_windowed_1080.png` (both panels, Play Mode, all text);
`m1_edit_windowed2.png` (screen panel only, Edit Mode);
`m1_play_headless.png` and `m1_edit_headless.png` (both panels, glyphs
missing); `m1_world_dropdown.png` (pop-up open in the world panel);
`m1_element_root.png` (one element); `m1_inspector2.png` (knob in the
Inspector). Not kept.
Owner checks open: whether the PC's real touch screen gives distinct
pointer ids (checkpoint 1).
Deviations: the probe's custom control is the start of `Knob` rather
than a throwaway, so the control assembly has a type for the boundary
test from M1.
Notes for the next milestone: set the Game view to 1920 x 1080 before
captures; real input can be simulated with the Input System in Play
Mode.

### M2: parameter metadata and patch storage (2026-12-12)  Done
Built: Engine: `ParamInfo.cs` (`ParamGroup`, `ParamUnit`, `ParamTaper`,
`ParamKind`, `ParamInfo` with `ToNormalised`, `FromNormalised`, `Format`,
`Bipolar`); `SubtractiveParameters.Info`, `TryParse`, and `Count` as a
constant checked by a test. Unity host: `SynthPatch.cs` (`PatchEntry`,
`SynthPatch` with `CreateDefault`, `Clone`, `TryGet`, `Set`, `Resolve`,
`ToJson`, `FromJson`). `SubtractiveSynthGenerator`: the 27 serialised
parameter fields and `FieldValue` are replaced by `SynthPatch initialPatch`;
added `NoteStarted`, `NoteEnded`, `AllNotesEnded`, `ParameterChanged`,
`ApplyPatch`, `CapturePatch`. `Assets/Scenes/SubtractiveSynth.unity`
resaved (the diff replaces the 27 fields with `initialPatch`). Tests:
`Tests/EditMode/ParameterInfoTests.cs` (core),
`Tests/PlayMode/SynthPatchTests.cs`.
Design choices later work depends on:
- `ParamInfo` also carries `steps` (whole steps for a stepped
  continuous control: `Osc2Semitones` has 48) and `choices`. A range
  spanning zero is `Bipolar`; the knob draws it from the centre. Choices
  and toggles round in `FromNormalised`. Format examples: `4.00 kHz`,
  `440 Hz`, `200 ms`, `1.50 s`, `-12.0 dB`, `+5 ct`, `-7 st`,
  `+2.3 oct`, `50 %`, `Ladder`.
- Units: levels, width, resonance, sustains and key tracking are
  `Percent`; envelope times and glide use the `Power` taper; cutoff and
  LFO rate `Exponential`.
- `SetParameter` writes `initialPatch` in Play Mode too, not only outside
  it, and sends when an instance exists. So the Inspector shows current
  values while playing (Unity reverts them on leaving Play Mode), and an
  instance recreated after an audio configuration reset starts from the
  current values. `PitchBendSemitones` (not persisted) is never written
  to a patch.
- `ParameterChanged` is raised once per `SetParameter` call, with the
  clamped value, with or without an instance. `OnValidate` (Inspector
  edit, undo) calls `SetParameter` for each persisted value that differs
  from its target. `NoteStarted`, `NoteEnded`, `AllNotesEnded` are raised
  only when the event was sent to an instance.
- `CreateInstance` and `GetParameterTarget` (without an instance) read
  `initialPatch` again, so a script may write the patch directly.
- `SetParameter` now sends the clamped value (the engine clamps too, so
  the output is unchanged).
Verified by machine (headless Editor):
- Core: 185 passed (180 of phase 1 and 5 new): `Count` equals the enum
  size and the values run 0 to 26; every parameter has an id equal to its
  name, a label, a group, a valid range and default, choices sized to the
  range; only `PitchBendSemitones` is not persisted; for every continuous
  parameter `ToNormalised(FromNormalised(t))` is within 1e-5 of t at 1001
  points and `FromNormalised` is strictly increasing; choices round-trip
  exactly; `Format` under the `fr-FR` culture gives the strings above and
  no comma for any parameter at 21 points.
- MIDI 19, Probe 15, UI 1 passed.
- PlayMode 14 passed: `SynthPatch` survives `JsonUtility` and Unity
  serialisation (`Object.Instantiate`); a patch with one entry, one
  unknown id, one performance entry and one out-of-range value resolves
  to defaults, counts 2 unknown and clamps; `SetParameter` without an
  instance writes the patch, raises one event per call and does not store
  the bend; `ApplyPatch` raises one event for each of the 26 persisted
  parameters and `CapturePatch` gives the applied patch back; a patch
  written directly is what `GetParameterTarget` reports; in Play Mode two
  notes, a note-off, a parameter and an all-notes-off give exactly five
  events in order; the migrated scene resolves to the 27 values read from
  its phase 1 fields before the change (all defaults) and the offline
  render of one loop of its sequence (4.5 s) is bit-identical with the
  recorded and the migrated values. The phase 1 tests: live equals
  offline bit-identical (margin min 544 frames, no late events), and the
  rest pass.
- Adapted phase 1 tests: `ApiDoesNothingWithoutAnInstance` compared the
  target with the old `cutoffHz` field; it now asserts that the target
  equals the patch's value and that this is the 500 Hz just set.
  `SynthMeasurementTests` set fields before enabling; they now set the
  same values in `initialPatch`.
Captures: none (no UI in this milestone).
Owner checks open: none new.
Deviations:
- Live tests fail in the windowed Editor when it is not the focused
  application: `LiveSequenceEqualsOfflineRender` gave 17, 2 and 15 late
  events (latest 13 696 frames late). An empty scene in Play Mode there
  had frames of up to 451 ms (7 over 50 ms in 8 s, median 16.7 ms). The
  same tests pass headless. Live audio tests are therefore run in a
  headless Editor in this phase; the windowed Editor is used for
  captures.
- The console's 2 errors after a recompile were the Pipeline server's
  (`ObjectDisposedException` on `/api/exec` while the domain reloaded
  under a polling command), not the project's.
Notes for the next milestone: switch Editors with a close, then
`unity open` (windowed) or the batch-mode command line (headless); a
switch takes one to two minutes.

### M3: knob, built-in controls and the gallery (2026-12-12)  Done
Built: `KnobModel.cs` (drag 200 px for the full range, Shift divides by
ten, double-click to the default, wheel and arrow steps, optional step
count, one drag pointer at a time) and `Knob.cs` completed (label, value
text, bipolar arc, tick marks for 24 steps or fewer, focus and dragging
states); `BuiltInControls.uss` (slider, toggle, button, toggle button
group, dropdown under `.sound-ui`); `Assets/UI/Gallery/ControlGallery.uxml`,
`.uss`, `ControlGallery.cs` and `Assets/Scenes/ControlGallery.unity`
(made by a builder script through the Editor). Tests:
`KnobModelTests.cs` (10), `KnobElementTests.cs` (2), `TestPanel.cs`
(an Editor window giving elements a real panel).
Design choices later work depends on:
- Every control keeps its behaviour in a plain model class (`KnobModel`,
  `PianoKeyboardModel`, `WheelModel`, `EnvelopeGraphModel`, `MeterModel`)
  that the tests drive without a panel; the element only translates
  pointer events and draws.
- A control follows its drag by the model's pointer id, not by
  `HasPointerCapture`: a capture requested in a handler may not be in
  effect until the next event.
- The knob's value text comes from the binding (`valueText`); the
  gallery shows a percentage.
Verified by machine: UI tests 13 passed (headless): 200 px of upward
drag covers the range, downward reverses, clamps at both ends; Shift
gives a tenth; double-click returns to the default; with steps, slow
drags still advance (the unquantised position accumulates); wheel and
arrow keys step; a second pointer is ignored during a drag; setting the
value during a drag does not jump; the element raises one change event
per change, both from the setter and from a drag of touch events.
Captures: see M6 (one gallery capture shows M3 to M6).
Owner checks open: knob feel (drag distance, fine drag) at checkpoint 1.
Deviations: none.

### M4: piano keyboard and wheels (2026-12-12)  Done
Built: `PianoKeyboardModel.cs` (`NoteInstance`, range from a C,
1 to 10 octaves plus the top C, hit test by arithmetic, black keys 0.6
of a white key wide and 0.62 high, velocity, expressions, external
notes counted), `PianoKeyboard.cs` (octave buttons and range label, a
keys element drawn with `Painter2D`, held keys in the accent colour,
external keys in the alternate accent, a marker per instance with a
line from its press point, events `notePressed`, `noteMoved`,
`noteReleased`, `rangeChanged`), `WheelModel.cs`, `Wheel.cs`,
`PianoKeyboard.uss`, `Wheel.uss`; gallery: two keyboards (idle; four
instances made through the model and two external notes) and four
wheels. Tests: `PianoKeyboardModelTests.cs` (13 including the wheels),
`PianoKeyboardPointerTests.cs` (2).
Design choices later work depends on:
- Pointer cancel and lost capture end an instance exactly as a release
  does; a keyboard leaving its panel releases every instance and raises
  `noteReleased` for each.
- A new press from a pointer that still holds an instance (a lost
  release) ends the old instance first.
- Expression Y uses the keyboard height (the white key height); velocity
  on a black key uses that key's own height.
- Instances made through the model directly may carry pointer ids above
  the panel's range (the gallery uses 101 to 104); the element checks the
  range before asking about capture.
Verified by machine (headless):
- Model: every white and black key centre, both edges of each black key,
  below a black key, the E-F and B-C gaps and outside the keyboard map
  as expected, also after an octave shift; velocity 0.2, 0.6 and 1.0 at
  top, middle and bottom; two pointers on C4 give two instances released
  independently; ten pointers give ten instances; a pointer dragged to
  (900, -400) keeps its instance and note; X 0.25 and Y 0.25 for a drag
  of 70 px right and 30 px up on a 280 px octave and 120 px keys, clamped
  at 1 and -1; octave shift keeps a held instance at C4 while a new press
  at that point gives C5; the shift stops at the top of the MIDI range;
  external notes nest; the pitch wheel returns to 0 and the modulation
  wheel stays.
- Real pointer events, Play Mode, a runtime panel made in code: three
  touches (two on C4 near the bottom of the key, one on C#4) sent to
  `panel.visualTree` in panel coordinates gave `press 1 60`,
  `press 2 60`, `press 3 61` (velocity above 0.9); finger 1 moved 400 px
  below and 900 px left of the keyboard kept its instance (two `move`
  events); the up of finger 2, the cancel of finger 3 and the up of
  finger 1 released them in that order.
- Removing a keyboard holding instances with pointer ids 3 and 101 from
  its panel released both without an exception (this was an
  `IndexOutOfRangeException` in `HasPointerCapture` before the range
  check, seen when the gallery left Play Mode).
Captures: see M6.
Owner checks open: playing the keyboard with the mouse and with the
touch screen, several fingers at once (checkpoint 1).
Deviations: none.

### M5: envelope graph (2026-12-12)  Done
Built: `EnvelopeGraphModel.cs` (`EnvelopeField`, `EnvelopeHandle`,
`EnvelopeSegment`), `EnvelopeGraph.cs`, `EnvelopeGraph.uss`; gallery:
three graphs (pluck, pad, organ) and a readout of drag changes. Tests:
`EnvelopeGraphModelTests.cs` (4). The UI test assembly now references
`Sonosthesia.Sound.Dsp` to compare with `AdsrEnvelope`; the control
assembly still references nothing.
Design choices later work depends on:
- Shares of the width: attack, decay and release 0.27 each, sustain
  0.19. Within its share a time maps to x through the time taper.
- The UI assembly cannot see `ParamInfo`, so the time taper is passed in:
  `SetTimeScale(min, max, toNormalised, fromNormalised)`. Without
  functions it is the cubic taper over 0 to 10 s, which equals the
  core's envelope-time metadata; the M7 binding passes the parameter's
  own functions.
- `changed(EnvelopeField, float)` is raised once for each value a drag
  changes; property setters and `SetWithoutNotify` do not raise it. A
  handle keeps the offset at which it was grabbed. A value changes only
  when its normalised position moves by 1e-5 or more, so a vertical drag
  of the decay handle never alters the decay through a round trip of
  the taper.
- The segment shape is restated from the definition in the header of
  `AdsrEnvelope.cs`: level(u) = T + (v0 - T)((1 + r) q^u - r) with
  q = r / (1 + r), r 0.3 for the attack and 0.001 for decay and release.
Verified by machine (headless): handle positions for known values (an
attack of 1.25 s sits half way across its share; a decay of 0.08 s a
fifth); dragging each handle changes only its own values and clamps at
0 and 10 s, and sustain at 0 and 1; one drag at a time; against
`AdsrEnvelope` at 1000 updates per second (attack 0.1 s, decay 0.2 s,
sustain 0.4, release 0.3 s), the drawn levels at the midpoint and end of
the attack, decay and release and in the sustain equal the primitive's
within 1e-4.
Captures: see M6.
Owner checks open: dragging the handles (checkpoint 1).
Deviations: none.

### M6: monitors (2026-12-12)  Done
Built: Engine: `VoiceFlags`, `VoiceState`, `SubtractiveVoice.State`,
`SubtractiveSynth.VoiceStateAt` (reads only). Unity host:
`SynthMonitor.cs` (ring of 4096 samples with a write counter, peaks per
channel for the last 64 blocks, clamp count, the 8 slots' states);
created in the control part's `Configure`, written at the end of each
`Process`, freed in `Dispose`, handed out by `SynthQuery.monitor`;
generator methods `ReadScope`, `ReadPeaks`, `ReadVoices`,
`TryMonitorBlockPeak`, each querying the instance in the same call. UI:
`Scope.cs`, `MeterModel.cs`, `Meter.cs`, `VoiceLamps.cs` (with
`VoiceLampState`), `Monitors.uss`; gallery: scope, two meters, lamps fed
with a made-up signal. Tests: core `Tests/PlayMode/SynthMonitorTests.cs`
(3); UI `MonitorControlTests.cs` (5).
Design choices later work depends on:
- The monitor is always present (about 17 KB); the main thread never
  writes it. "Peak since the last read" is per reader: `ReadPeaks` takes
  the reader's own block cursor.
- Channels: the output is mono, so both peaks are the same until stage C.
- Scope: starts at the latest rising zero crossing that leaves a whole
  window; with none, shows the latest samples.
- Meter: -60 dB to 0 dB, falls 24 dB/s, hold 1.5 s, the part above
  -6 dB in the alternate accent; the clip lamp lights when the clamp
  count rises or a peak reaches 1 and stays lit until the meter is
  clicked.
- Lamps: sounding and released cells show at 0.3 to 1 of their colour
  according to the slot's level (envelope times velocity); stolen is
  full alert colour.
Verified by machine (headless):
- A sine note at MIDI 57: the ring's 4096 samples cross zero at
  220.00 Hz; the note's slot shows its identifier, stage Sustain, level
  0.800 (sustain 0.8 at velocity 1), pitch 57.00, flags Active; 0.1 s
  after its note-off, stage Release and flags Active and Released; only
  one slot in use; the monitor's peak of the latest report's block is
  that report's peak (0.2009 both); `ReadPeaks` from 0 gives 0.2010 on
  both channels and 0 clamps.
- Without an instance, before Play and after Stop, every read returns
  nothing (0 samples, written -1, false, cursor untouched, 0 slots) and
  throws nothing; with a null array, 0.
- A 12 s sequence with the monitor (the phase 1 Profiler method): 0
  `GC.Alloc` on the synth's audio thread over 720 Profiler frames, no
  drops, clamps, resets or dspTime gaps; block median 32 us.
- `LiveSequenceEqualsOfflineRender` with the monitor: bit-identical,
  margin min 544 frames, 0 late.
- Scope trigger, meter rise, fall and hold, clip latch and lamp
  brightness by the UI tests.
- Totals at the end of M6: core 185, UI 37, PlayMode 17 passed.
Captures: `m3_6_gallery_play.png` (windowed, Play Mode, 1920 x 1080):
the five knob states, themed built-in controls, the idle keyboard and
wheels, the keyboard with four markers (two on C4, a dragged E4 with
its line, G#4) and G3 and E5 lit as external notes, three envelope
shapes, the scope holding a six-harmonic tone still, two meters (the
second with its clip lamp lit) and eight lamps in every state.
Owner checks open: whether the meter's ballistics and the scope read
well with real sound (checkpoint 1).
Deviations:
- `MonitoredSequenceAllocatesNothingOnTheAudioThread` does not assert
  late events: the Profiler collection the phase 1 method runs on the
  main thread every 2 s took up to 257 ms headless, and the sequence
  sends from that thread (1 and 3 late events in two runs, 0 in a
  third). Timing is asserted by `LiveSequenceEqualsOfflineRender`, which
  runs no Profiler.
- In one full PlayMode run `LiveSequenceEqualsOfflineRender` had 6 late
  events (min margin -480 frames) and so differed from offline; it
  passed alone right after and in the next full run. Main-thread stalls
  in the headless Editor, as in M2; not caused by the monitor, which
  runs on the audio thread.

### M7: synth panel and the play scene (2026-12-12)  Done
Built: `Runtime/Synth/Sonosthesia.Sound.UI.Synth.asmdef`;
`SubtractiveSynthBinding.cs`, `SynthKeyboardInput.cs`,
`SubtractiveSynthPanel.cs` (MonoBehaviour beside a Panel Renderer),
`SubtractiveSynthPanel.uxml` and `.uss`; `package.json` now depends on
`com.sonosthesia.sound` 0.1.0. Controls: `PianoKeyboard.Press`, `Move`,
`Release` (what the pointer handlers do, callable by code) and
`EnvelopeGraph.SetValue` (sets and raises `changed`).
`Assets/Scenes/SynthPlay.unity` (builder script): a camera with the
audio listener; `Synth` with `SubtractiveSynthGenerator`,
`KeyboardSynthInput` and `MidiSynthInput`; `Synth Panel` with the Panel
Renderer (`ScreenPanelSettings`, the package UXML) and
`SubtractiveSynthPanel`. Tests: `SynthPanelTests.cs` (6) in the UI test
assembly, which now also references Engine, Unity and UI.Synth.
Design choices later work depends on:
- A bound control carries the class `sound-param` and its `name` is the
  parameter id: a `Knob`, or a `ToggleButtonGroup` for a choice (its
  buttons are made from the metadata when the UXML gives none). An
  `EnvelopeGraph` named `AmpEnvelope` or `FilterEnvelope` stands for its
  group's four parameters and takes their time taper. Labels, bipolar,
  steps and the default come from `ParamInfo`; value text from
  `ParamInfo.Format`.
- No echo: while the binding sends a parameter it ignores
  `ParameterChanged` for that parameter, so the control keeps its own
  value (a stepped knob's drag position survives each step); changes from
  elsewhere move controls with `SetValueWithoutNotify`.
- A stepped continuous parameter (`Osc2Semitones`) is snapped to its
  step before sending: `FromNormalised(29/48)` gives 4.9999995, a float
  rounding error of no audible size, snapped so patches store 5 and exact
  comparisons (`OnValidate`) hold.
- `SynthKeyboardInput` gives each note instance its own voice
  identifier; it ignores `NoteStarted` raised by its own `NoteOn` (the
  event fires before `NoteOn` returns the identifier) and lights keys for
  every other started note. The pitch wheel maps to ±2 semitones of bend
  and the mod wheel to 0..1 semitone of LFO to pitch, as the MIDI input
  maps them; both wheels follow those parameters when another input
  changes them.
- The monitors are polled every frame from the panel component
  (`Binding.Poll`); the scope reads the latest 2048 samples.
- The panel component adds `synth-panel--screen` (fill the screen); the
  Inspector will add `synth-panel--inspector` (hides keyboard, scope,
  meter).
Verified by machine:
- UI tests 43 passed (windowed Editor): every persisted parameter has
  exactly one bound control, the bend none, and no bound element names an
  unknown parameter; moving the cutoff knob, the shape choice and two
  envelope values each gives the hook call then one `ParameterChanged`,
  the patch value and the value text; `SetParameter` from elsewhere on
  cutoff, filter type and amp sustain gives three events in all, moves
  the controls (`1.00 kHz`, Ladder selected, graph sustain 0.25) and
  raises no control change event; a drag of 21 px, 1 px at a time, on
  the 48-step semitone knob sets +5 semitones; lamp states from slot
  flags; in Play Mode with a live instance, two presses on C4 give two
  notes with distinct identifiers, released one by one, C4 not lit as
  external; a note from `NoteOn` elsewhere lights E4 and its note-off
  unlights it; the pitch wheel at 0.5 sends 1 semitone, a bend of -2 from
  elsewhere shows the wheel at -1 without a change event.
- `SynthPlay.unity` in Play Mode, two notes held through the keyboard
  (C4, and G4 dragged), at 1920 x 1080 and at 1280 x 720: no element
  outside the panel and no overlap between the sections of any row
  (checked on every element's world bounds); 26 parameters bound.
Captures (windowed, Play Mode): `m7_synthplay_1080b.png` and
`m7_synthplay_720.png`: header with voices (two sounding), scope and
meter; oscillator, filter, LFO and output sections with every value
text; both envelopes with their readouts; wheels and a four-octave
keyboard from C2 with the two notes lit and their markers. At 720p the
panel scales down as a whole (text is small but drawn).
Owner checks open: playing `SynthPlay.unity` with mouse, touch screen,
computer keyboard and MIDI; whether knobs follow MIDI CC and keys light
for MIDI notes; whether 720p text is large enough (checkpoint 1).
Deviations: the Synth assembly also references `Sonosthesia.Sound.Dsp`
(the voice state's stage type is there). The keyboard row has no
maximum height and takes what the screen leaves (392 px at 1080p).

### M8: Inspector and world-space scene (2026-12-12)  Done
Built: `Editor/Sonosthesia.Sound.UI.Editor.asmdef` (Editor only;
references UI, UI.Synth, Engine, Unity) with
`SubtractiveSynthGeneratorEditor` (`CreateInspectorGUI`): a root with
`sound-ui` and `SoundControls.uss`, a property field for the patch name,
the panel UXML cloned with `synth-panel--inspector`, then property fields
for the other serialised fields. `Runtime/Synth/SynthKeyboard.uxml` (wheels
and keyboard, root class `synth-keyboard-panel`), which the panel UXML now
includes as a template. `SubtractiveSynthPanel.showKeyboard` (off: the
keyboard area is hidden and no keyboard input is made) and the class
constants `synth-panel--inspector`, `synth-panel--no-keyboard`,
`synth-keyboard-panel`. `SubtractiveSynthBinding` takes a second hook,
`afterChange`. `Assets/Scenes/SynthWorldSpace.unity` (builder script): a
camera with the audio listener, a directional light, a floor plane;
`Synth` as in `SynthPlay`; `Synth Parameter Panel` (world space, 1920 x
700 px, scale 0.1 at 100 pixels per unit, so 1.92 x 0.70 m, upright, with
`showKeyboard` off); `Synth Keyboard Panel` (`SynthKeyboard.uxml`, 1920 x
420 px, same scale, tilted 55 degrees like a keyboard on a stand). The UI
test assembly references the Editor assembly; `SynthInspectorTests.cs`
(2).
Design choices later work depends on:
- The Inspector edits through the same binding as the runtime panel: a
  control's change records undo (`Undo.RecordObject`) in the hook before
  `SetParameter`, which writes the initial patch (and in Play Mode also
  sends to the engine); the hook after it marks the object dirty, records
  prefab instance modifications and updates the `SerializedObject`. An
  undo restores the patch and the generator's `OnValidate` raises
  `ParameterChanged`, which moves the control; nothing else is needed.
- In Play Mode the Inspector polls the binding every 50 ms (lamps); the
  scope and meter are hidden there. The patch name label is hidden too
  (the name has a field of its own).
- Inspector layout at the default docked width (259 px): choices take a
  line of their own with smaller buttons (11 px, 3 px padding; the
  Inspector aligns a field's label itself, so buttons cannot wrap under
  it), knob grids are no wider than their section and wrap, envelopes
  have a 200 px basis and stack when two do not fit. All of these rules
  are under `synth-panel--inspector`; the runtime panel is unchanged.
- A keyboard on a panel of its own is a `SubtractiveSynthPanel` with
  `SynthKeyboard.uxml`; its binding finds no parameters and no monitors,
  which is allowed.
Verified by machine:
- UI tests 45 passed (windowed): an edit of the cutoff knob in the
  Inspector writes the patch value and marks the generator dirty;
  `Undo.PerformUndo` restores the target and the patch, and the knob
  returns to its earlier value; 26 parameters bound, none unknown. On an
  instance of a temporary prefab asset (deleted after), a resonance edit
  gives a property modification under `initialPatch.entries` (there was
  none before).
- All suites, windowed, after M8: core 185, MIDI 19, Probe 15, PlayTests
  17 (these run with `--mode editor`; they enter Play Mode themselves),
  UI 45.
- `SynthWorldSpace.unity` in Play Mode at 1920 x 1080: the keyboard
  panel's object has a `BoxCollider` (added by the Panel Renderer). A
  mouse button down queued through the Input System at the screen point
  of the collider's centre started one note and held one instance on the
  keyboard; the button up released it. The parameter panel bound 26
  parameters, none unknown, and made no keyboard input; the keyboard
  panel made one.
- Inspector at 259 px, Edit Mode and Play Mode: no element of the panel
  outside its bounds (checked on world bounds); content 2045 px tall.
- `SynthPlay.unity` after the template split: at 1920 x 1080 and 1280 x
  720, no element outside the panel, no overlap, 26 bound; the capture is
  the same as M7's.
- `SynthKeyboardInput` called `NoteOff` on a destroyed generator when
  Play Mode ended (the console had two `MissingReferenceException`s from
  M7's runs: the generator can be destroyed before the panel). It now
  checks the generator first; no such error since.
Captures (windowed; scratch, not kept unless named):
- `m8_world_1080.png` (kept as `Images/phase2-worldspace.png`): the
  parameter panel upright behind the tilted keyboard panel, every label,
  value and readout drawn, the scope showing a saw, three keys lit with
  markers, wheels and octave buttons on the keyboard panel. Text is small
  at this camera distance (knob labels a few pixels high).
- `m8_inspector_play_0.png`, `_640.png`, `_1280.png` (the first kept as
  `Images/phase2-inspector.png`): the whole Inspector in three scrolled
  parts in Play Mode with a chord held: patch name field, three lamps lit,
  oscillator choices and knobs, filter with all four types visible, LFO
  knobs two then one, output, both envelopes with readouts, then the
  timing and measurement fields. `m8_inspector_edit_0.png`: the same in
  Edit Mode with the lamps dark.
- `m8_synthplay_1080.png` (kept as `Images/phase2-synthplay.png`) and
  `m8_synthplay_720.png`: as M7.
- `m3_6_gallery_play.png` kept as `Images/phase2-gallery.png`.
Owner checks open: operating the world-space panels with the mouse
(only one synthetic click was tried) and whether their text is readable
from the camera; the Inspector in Edit Mode and in Play Mode: feel, and
whether one knob drag undoes in one step (not measured: each change
event records undo, and how Unity groups them during a drag was not
checked).
Deviations:
- The plan says the panel and keyboard are world-space panels; the
  keyboard is split into `SynthKeyboard.uxml` so it can be a panel of its
  own (the full panel includes it as a template, so `SynthPlay` is
  unchanged).
- Halfway through, after many recompiles and test runs in one session,
  every runtime panel stopped drawing text (screen and world space, even
  a new label; layout was unchanged, 35 px label height). Restarting the
  Editor brought text back. Not investigated further; if captures show
  no text, restart the Editor first.
- A refresh of a UXML or USS while playing reloads the runtime panels,
  which releases the keyboard's held notes (the binding is made again).
  This is as designed, noted because it can look like lost notes.

### Play checkpoint 1: hand-over (2026-12-12)
Stage A (M1 to M8) is built and uncommitted; work stops here until the
owner says to start stage B.

What to open and try (windowed Editor; the theme needs no setup):
- `Assets/Scenes/SynthPlay.unity`, Play Mode: the full panel on screen.
  Play with the mouse, the touch screen (several fingers; the same key
  twice), the computer keyboard (`KeyboardSynthInput`) and a MIDI
  keyboard (`MidiSynthInput`). Drag knobs (Shift for fine), envelope
  handles, the wheels; switch shapes and filter types; watch scope,
  meter (click the clip lamp to reset it) and voice lamps.
- `Assets/Scenes/SynthWorldSpace.unity`, Play Mode: the same panel and
  a separate keyboard in a 3D scene, operated with the mouse.
- Select `Synth` in either scene: the Inspector shows the same panel.
  Edit in Edit Mode (undo with Ctrl+Z; the scene becomes dirty), then
  in Play Mode (changes are heard and, as for any component, lost when
  Play Mode ends).
- `Assets/Scenes/ControlGallery.unity`: every control in its states.

Known not to work or not done:
- Phase 1's latency target is still missed (phase 1 log).
- Live tests can report late events when the Editor is not the focused
  application (M2 entry).
- Text is small in the world-space scene at its camera distance, and at
  1280 x 720 in `SynthPlay`.
- Runtime text can disappear after a long Editor session (M8 entry);
  restart the Editor.

Open owner checks (§9, and from the entries above):
- Phase 1 listening checks (phase 1 §8).
- `SynthPlay.unity`: mouse, touch screen (distinct pointer ids, several
  fingers, the same key twice), computer keyboard, MIDI; knob feel (drag
  distance, fine drag); envelope handles; wheels; whether knobs follow
  MIDI CC and keys light for MIDI notes; whether the scope, meter
  ballistics and lamps are useful with real sound; readability at 720p.
- `SynthWorldSpace.unity`: operating the panels with the mouse; text
  readability.
- The Inspector in Edit Mode and while playing; one undo step per drag.

### Resuming after checkpoint 1 (2026-12-13)
The owner asked to continue the plan without stopping at the play
checkpoints and to commit the work at each stage. There is no touch
screen on the development PC; the Android module and tools are
installed, and Android is the main track for testing multitouch. So:
checkpoints 2 to 5 get their hand-over note and the work goes on (as
§10 already said for them); checkpoint 1's checks stay open in the
Backlog; M15 builds for Android without waiting for a device name.
Commits: stage A `6f0a5dc`; each later stage is committed when its
documents are updated.

Starting state: no Editor open on `SoundSynthesis`. A windowed open
stopped at the Safe Mode prompt because a file written during the
launch did not compile; the stuck Editor was killed (it had opened
nothing). Work then went on in a headless Editor (`Unity.exe -batchmode
-projectPath ... -logFile ...`, closed with `EditorApplication.Exit(0)`
from `script eval`, since `unity close --if-saved` cannot check a batch
Editor), and in a windowed one for captures. All suites passed before
any engine change: core 185, MIDI 19, UI 45, PlayTests 17.

Compile errors after a launch are in `SoundSynthesis/Logs/Editor.log`
(the user-level `Editor.log` now only points there).

### M9: presets (2026-12-13)  Done
Built: Unity host: `SynthPresetLibrary.cs` (`PresetEntry`; factory
patches from JSON text, then the user folder's `*.json` by name;
`Load`, `Step`, `Save`, `SanitiseName`, `IsFactoryName`) and
`SynthPresets.cs` (component beside the generator: `factoryPatches` as
`TextAsset`s, `userFolderOverride`, `Select`, `Next`, `Previous`,
`Revert`, `Initialise`, `Save`, `SaveAs`, `Modified`, `Changed`). UI:
`SynthPresetBar.cs`; the panel header now has the preset bar (previous,
name, next; save, save as, revert, init; a name field with OK and Cancel
for save as; a message line) and the voice lamps in a column of their
own; `SubtractiveSynthPanel` binds the bar when the synth has
`SynthPresets` and otherwise hides its buttons; a text-field style in
`BuiltInControls.uss`. `Assets/Patches/`: `Init.json`, `LadderBass.json`,
`SlowPad.json`, `PulseLead.json`, `NoisePluck.json`. `SynthPresets`
added to `Synth` in `SynthPlay.unity` and `SynthWorldSpace.unity` (by a
script through the Editor) with the five patches in that order. Tests:
`Tests/PlayMode/SynthPresetTests.cs` (7, Edit Mode tests in the
PlayTests assembly), `SynthPresetBarTests.cs` (1, UI).
Design choices later work depends on:
- A factory patch file stores only the entries that differ from the
  defaults; a missing entry takes the default, so parameters added by
  later stages load at their neutral settings.
- A user patch may not take a factory patch's name, case ignored; a
  user file named like one is not listed. Save over a factory patch is
  refused with a message; Save is greyed out there.
- Names: letters, digits, space, `.`, `-`, `_`, parentheses kept, other
  characters become `_`, spaces and dots trimmed at the ends, 64
  characters at most; empty results and Windows device names refused.
- Loading is `ApplyPatch`: one `ParameterChanged` per stored parameter,
  no note event, smoothed parameters ramp.
- `Modified` is set by a stored parameter's change after a load or a
  save, and shown as ` *` after the name. It needs the component
  enabled (it subscribes in `OnEnable`).
- `Initialise` applies `SynthPatch.CreateDefault()` ("Init") and
  selects the factory Init entry when there is one.
Verified by machine:
- PlayTests 24 passed (headless): a patch saved by `SaveAs` and selected
  on a second generator gives equal targets for all 27 parameters and a
  bit-identical one-second offline render of four notes; a file with one
  known and one unknown entry loads with defaults elsewhere (a resonance
  set before the load returns to its default); save and save as over
  `Bright` and `init` refused with "factory" in the message and no file
  written, a user `Init.json` not listed; sanitising (`Bass: low/dark?`
  to `Bass_ low_dark_`, `..\..\x` to `_.._x`, 100 characters cut to 64,
  `É` kept, empty, `...`, `///`, `CON`, `lpt1` refused); `../escape`
  saved as `_escape.json` inside the folder; next walks Init, Bright,
  Alpha, zeta, Init (user files sorted without case, a `.txt` ignored)
  and previous walks back; a load raises 26 `ParameterChanged` and no
  note event, a bend does not mark the patch modified, a cutoff change
  does, revert clears it; every file in `Assets/Patches` parses, names
  no unknown parameter, has a sanitised name, and the names are unique.
- UI 46 passed (windowed): through the bar's buttons (navigation submit
  events), next loads Bright and the cutoff knob shows `9.00 kHz`, a knob
  change shows `Bright *`, save as `Bright` is refused and the field
  stays, save as `Mine` writes `Mine.json` and enables Save, init resets
  the cutoff to 4 kHz, previous walks Mine then Bright.
- Core 185, MIDI 19 passed (no engine change).
- `SynthPlay.unity` in Play Mode at 1920 x 1080 and 1280 x 720
  (headless): no element outside the panel, no overlap in the header or
  the rows, 26 bound, preset bar bound, name `Init`.
Captures (windowed, Play Mode, 1920 x 1080): `m9_synthplay.png` (kept as
`Images/phase2-synthplay.png`, replacing the M8 one): after selecting
Ladder Bass and changing the resonance, the bar shows `<`,
`Ladder Bass *`, `>`, Save greyed, Save as, Revert, Init; the panel
shows the patch (Ladder selected, oscillator 2 pulse at -12 st, cutoff
180 Hz, resonance 70 %, glide 40 ms, master -10 dB, both envelopes'
readouts); two voice lamps and C2 and G2 lit. `m9_header.png`: the
header alone (runtime element capture), the same bar.
Owner checks open: checkpoint 2 (§9): presets while playing, and the
five factory patches, which were written from parameter values and not
by ear.
Deviations:
- The header was rearranged (identity 340 px wide; voice lamps in a
  200 px column of their own) to fit the bar. The Inspector hides the
  bar: presets are a play-time feature there is no Inspector need for.
- `KeyboardSynthInput` reads the keyboard whatever has focus, so typing
  a name in Save as plays notes. Left as is; in the Backlog.

### Play checkpoint 2: hand-over (2026-12-13)
Open `Assets/Scenes/SynthPlay.unity` (or `SynthWorldSpace.unity`), enter
Play Mode and walk the patches with `<` and `>` while holding notes;
change a knob (the name gets ` *`), Revert, Save as a new name, then
Save again after another change; Init. User patches are in
`Application.persistentDataPath/Patches`. Known not to work: typing a
name also plays notes. Open owner checks: everything from checkpoint 1,
plus presets while playing and the factory patches by ear. Work goes on
to stage C.

### M10: stereo path and effect primitives (2026-12-13)  Done
Golden reference first: `Tests/PlayMode/GoldenRenderTests.cs` hashes
(FNV-1a over the sample bits) the phase 1 block-invariance sequence (5 s,
host blocks 256 and 37) and 4.5 s of the default loop of
`SequenceSynthInput`, and stores six sample values of each. The constants
were recorded on the engine of `ebb8bdf`, before any engine change, and
the three tests passed there. **The hashes are tied to this machine
(i7-11800H) and Burst 2.0.0**; after a Burst or CPU change, re-record
them from `ebb8bdf` before suspecting the engine.
Built: Dsp: `DelayLine.cs` (power-of-two ring over caller memory,
`Tap`, Catmull-Rom `Read`), `StereoChorus.cs`, `StereoDelay.cs`,
`FdnReverb.cs` (the probe's K3 promoted: eight lines, Hadamard,
per-line gains from T60, a damping one-pole per line, four Dattorro
input diffusers, mid in, two decorrelated outs). Engine:
`SubtractiveVoice.Render` writes left and right through `PanGains`
(balance law, ramped per control block; the pan is 0 until stage D);
`SubtractiveSynth.Render(left, right, frames)`, and the mono `Render`
returns (L + R) / 2 in 256-frame chunks; `OfflineRenderer.RenderStereo`.
Host: two scratch buffers, the safety stage per channel, stereo
declared, a mono output gets the mid; `SynthCapture` stores both
channels (`WriteFrame`); the monitor's scope gets the mid and the meter
a peak per channel. Tests: `EffectPrimitiveTests.cs` (14).
Verified by machine:
- Golden: both channels bit-identical to `ebb8bdf` after the stereo
  change (3 tests).
- Pan law at -1, 0, 1: (1, 0), (1, 1), (0, 1).
- Whole delays 2, 480, 12 000, 96 000: the impulse on its sample.
  Fractional 333.91, 1000.37, 2400.5: within 0.01 sample by the phase of
  a 300 Hz sine and by the signed centroid of an impulse.
- Feedback 0.3, 0.7, 0.95: echo sums fall by the feedback within 0.001.
- Chorus at depth 0.25 and 1, rate 0.5 and 2 Hz: tap delay within 0.009
  sample of the LFO's; extremes 144.0 to 623.8 samples at depth 1
  (expected 144 to 624).
- Reverb T60 0.806 s for 0.8 s and 3.998 s for 4 s; at decay 10 s, 10 s
  of full-scale 1 kHz square peak at 1.37; tail chunks median 6.3 ms,
  slowest 12.3 ms, none over 3 × the median.
Problems met:
- The chorus first failed its sweep test by 1.56 samples at 0.5 Hz: its
  LFO was a float `Phasor`, which loses about 0.3 % of its rate to
  rounding at that increment. The chorus keeps its phase in double now;
  `Phasor` itself is unchanged, for the golden.
- An absolute-value centroid is biased by the Catmull-Rom side lobes
  (about 0.05 sample); the signed first moment is exact, because the
  interpolator reproduces straight lines.

### M11: effects in the synth and on the panel (2026-12-13)  Done
Built: 12 parameters appended after `MasterGainDb` (39 in all; group
`Effects`; `ParamKind.Toggle` for the three switches): `ChorusOn`,
`ChorusRateHz`, `ChorusDepth`, `ChorusMix`, `DelayOn`,
`DelayTimeSeconds`, `DelayFeedback`, `DelayMix`, `ReverbOn`,
`ReverbDecaySeconds`, `ReverbDamping`, `ReverbMix` (ranges in Design
§2.10). The synth runs chorus, delay, reverb after the voices and
before the master gain, each behind a gate that fades the wet part over
20 ms and then skips the effect and clears it (`EffectActive`). Panel:
an Effects section beside the envelopes, three columns of a `Toggle`
over three knobs; the binding binds a `Toggle` to an on and off
parameter; the Inspector stacks the three. Tests: `EffectTests.cs` (21,
one or more per new parameter, named after it), a live test
`LiveSequenceWithEffectsEqualsOfflineRenderOnBothChannels`, a UI test
for the toggle. `MigratedSceneRendersAsBefore` now expects the phase 1
values plus the new defaults.
Verified by machine:
- Each effect at mix 0 is bit-identical to the effect off (both
  channels, the block-invariance sequence).
- All three on, switched off and on and retimed mid-sequence: host
  blocks 37, 64, 1024 equal 256 bit for bit, both channels; the channels
  differ from each other.
- Live against offline with all three on: 288 256 frames, 101 events,
  0 late, both channels bit-identical (headless, focused).
- Switching each effect off at 1 s under a 440 Hz sine: largest step
  during the fade 0.0288, after it 0.0288, before it 0.0273 to 0.0290.
  `AnEffectSwitchedOffIsSkippedAfterItsFade`: active 19 ms after the
  switch, skipped after 22 ms plus one control block.
- Per parameter: chorus on gives a pitch swing of 6.3 % at 2 Hz depth 1
  (2π × 2 × 5 ms) against under 0.1 % off; the measured sweep rate is the
  set rate within 3 % at 1 and 3 Hz; depth 1 against 0.25 gives 4 times
  the swing within 0.3; each mix doubles the distance from the dry
  signal from 0.25 to 0.5 within 1 %; delay on adds an echo where there
  was silence; delay time sets the echo onset within 1 ms at 0.25 and
  0.8 s; feedback sets the ratio of successive repeats within 2 % at 0.3
  and 0.6; reverb on adds a tail; decay 1 s and 2.5 s measured 1.039 s
  and 2.417 s through the synth; damping 0.8 halves (at least) the
  high-frequency share of the tail.
- Speed: eight ladder voices with all three effects on, 10 s in 406 to
  422 ms, 24 × real time, 4.1 % of one core (offline). Without effects
  the existing speed test gives 29 × for eight ladder voices.
- Core 220, MIDI 19, PlayTests 28, UI 47 passed (headless and windowed).
  Probe not re-run (unchanged).
- `SynthPlay.unity` in Play Mode at 1920 x 1080 and 1280 x 720: nothing
  outside the panel, no overlap in the header, the rows or the effects
  body, 38 bound, 0 unknown; the effects section 780 × 247 at the
  reference size, the keyboard 1888 × 392. `SynthWorldSpace.unity` at
  1920 x 1080: the same counts.
Captures (windowed, Play Mode, 1920 x 1080): `m11_synthplay.png` (kept as
`Images/phase2-synthplay.png`): Slow Pad with chorus and reverb ticked,
delay unticked, decay 3.50 s, delay time 420 ms; the Effects section
shows the three labelled boxes and nine knobs with their values (Rate
0.80 Hz, Depth 50 %, Mix 50 %; Time 420 ms, Feedback 35 %, Mix 30 %;
Decay 3.50 s, Damping 30 %, Mix 25 %); three voice lamps lit and A3, C4,
E4 lit on the keyboard; the scope shows a waveform.
Owner checks open: checkpoint 3 (§9).
Deviations and findings:
- Parameters set at frame 0 glide from their defaults over their
  smoothing time (engine behaviour since phase 1). Two tests first
  failed on it (a mix set to 0 at frame 0 was not yet 0 at frame 55);
  the tests now wait for the glide. In the Backlog.
- The step test uses 1.05 × the larger of the steps before and after
  the fade: the mix of a sine and its delayed copy can step 0.07 % more
  than either during the crossfade.
- The Inspector with the effects section was not seen on screen
  (Inspector captures crashed the Editor in phase 1); its test checks the
  38 bindings.

### Play checkpoint 3: hand-over (2026-12-13)
Open `Assets/Scenes/SynthPlay.unity`, turn the volume down, enter Play
Mode, hold a chord and tick each effect in turn; sweep its three knobs;
untick it while the chord sounds (it should fade, not click). Listen on
headphones for the width of chorus and reverb. Every factory patch has
the effects off. Open owner checks: everything from checkpoints 1 and 2,
plus checkpoint 3. Work goes on to stage D.

### M12: note expressions and the modulation matrix (2026-12-13)  Done
Built: 30 parameters appended after `ReverbMix` (69 in all): `ModWheel`
(group Performance, not persisted), `Macro1` to `Macro4` and
`Lfo2RateHz` (group `Modulation`), and `Mod1Source`,
`Mod1Destination`, `Mod1Amount` to `Mod8...` (sources and destinations
are choices with labels; amounts −1..1, smoothed over 10 ms; sources and
destinations not smoothed). Enums `ModSource` (14), `ModDestination`
(11), `NoteExpression`; helpers `SlotSource`, `SlotDestination`,
`SlotAmount`, `SlotOf`, `DestinationScale`. `ModulationText` (managed,
in the Engine assembly) holds the labels and formats an amount in its
destination's unit; the labels were first put in `SubtractiveParameters`
and moved out because Burst compiles that class. Event kind
`NoteExpression` (the parameter field carries X or Y);
`SubtractiveVoice` gained LFO 2 (sine, reset at note start), two 20 ms
expression smoothers at the control rate, pending expressions for a
note waiting for a stolen slot, and the slot evaluation in `Update`
(§7.8; Design §2.11). The generator gained `SetNoteExpression` and
`SetNoteExpressionAt`. MIDI: CC 1 sets `ModWheel`;
`MidiSynthMapper.modWheelSemitones` and the input's field of the same
name were removed. Tests: `ModulationTests.cs` (60), the renamed
`OnlyPerformanceWheelsAreNotPersisted`, the MIDI expectation, the patch
tests that list the persisted parameters, and
`LiveSequenceWithModulationAndExpressionsEqualsOfflineRenderOnBothChannels`.
Verified by machine (results in Design §10.6):
- Golden renders still bit-identical with no slot active; slots at
  `None`, a moved macro and an expression leave a render bit-identical.
- Two notes on key 60, X = 1 to the second, X to pitch at 0.5: 261.63
  and 523.25 Hz. An expression sent while its note waits for a stolen
  slot applies when the note starts.
- Smoothing 0 to −0.8: −0.427 at 10 ms, −0.773 one control block before
  20 ms, −0.800 at 20 ms.
- Each source to pitch moves it by value × 24 × amount semitones;
  LFO 1 and LFO 2 sweep at their rates; LFO 2 restarts at each note;
  each macro and the mod wheel move pitch; the mod wheel is not stored
  in a patch.
- Each destination against the direct change: difference 0 for the
  eight parameter destinations, 8.3e-7 for `Level`; `Pan` 0.25 leaves the
  right channel and puts the left at 0.75. Eight slots add; results
  clamp; `Level` stops at silence.
- Block-size invariance (37, 64, 1024 against 256) with slots,
  expressions and parameter changes mid-sequence, both channels.
- Live against offline with four slots and expressions sent every frame
  for every held note: 288 768 frames, 3127 events (2836 expressions),
  0 late, both channels bit-identical.
- Speed with eight ladder voices, eight active slots and expressions,
  effects off: 24.7 × real time, 4.05 % of one core.
- Core 280, MIDI 19, PlayTests 29, UI 49, Probe 15 passed (windowed
  Editor, focused).
Deviations and findings:
- The effects speed test ran at 21.0 × in the same session (24 × at
  stage C). Not separated from run-to-run variation; each note now runs
  the slot loop every control block.
- The PlayMode live tests read the stereo capture twice while it was
  still recording, so the two channels could differ in length; the new
  test failed once on it. `LiveSynth.ReadStereo` reads both at one
  length, and both stereo live tests use it.
- Expressions are smoothed per note at the control rate, so the plan's
  "within 20 ms" is met at a control-block boundary: a send between
  boundaries starts at the next one.

### M13: matrix on the panel, expression from the keyboard (2026-12-13)  Done
Built: the binding binds a `DropdownField` (a choice; no label added)
and a `Slider` (normalised, with its text in a label of class
`sound-param__readout` beside it); a slot's amount text is in its
destination's unit and follows a change of destination. The panel's
envelopes and effects row is now the first page of a `TabView`
(`pages`); the second page, Modulation, holds the slot table (two
columns of four rows, column headings) and the macros and LFO 2 rate
knobs. Both pages are 236 px high, so the keyboard keeps its size. Tab
styles are in `BuiltInControls.uss`. `SynthKeyboardInput` keeps per
held instance the last values sent and sends changed X and Y from
`Flush`, which `SubtractiveSynthPanel.Update` calls once per frame; the
mod wheel sets `ModWheel` and follows it. Factory patch `TouchLead.json`
(Touch Lead: X to pitch 0.5, Y to cutoff 0.25, mod wheel to cutoff 0.2,
reverb on), added to the presets of `SynthPlay` and `SynthWorldSpace`
through the Editor, which also resaved both scenes and
`SubtractiveSynth.unity` without the removed `modWheelSemitones`.
Tests: `TheMatrixSendsSlotsAndShowsAmountsInTheDestinationsUnit`,
`ADragOnAHeldKeyIsThatNotesExpressionSentOncePerFlush` (Play Mode);
`EveryPersistedParameterHasExactlyOneBoundControl` now covers the 24
slot parameters, the macros and LFO 2's rate.
Verified by machine:
- The table binds all 24 slot parameters; source and destination lists
  are the labels; choosing Note X and Pitch and moving the amount to
  0.75 sends `Mod3Source 7`, `Mod3Destination 1`, `Mod3Amount 0.5`; the
  readout shows `+12.0 st`, then `+4.0 oct` when the destination becomes
  Cutoff; changes from elsewhere move the controls without echo.
- Three drags of one held note between two flushes send one X and one
  Y, the latest; the second instance of the same key, dragged the other
  way, sends its own values to its own voice; a flush with no movement
  sends nothing; a horizontal-only drag sends only X; a released note's
  unsent drag is discarded; the mod wheel at 0.5 sends `ModWheel 0.5`.
- Layout in Play Mode, windowed, on both pages: `SynthPlay` at
  1920 x 1080 and 1280 x 720 and `SynthWorldSpace` at 1920 x 1080:
  nothing outside the panel or its page, no overlap in the rows, the
  header, the effects body, the matrix or any slot row; 67 bound,
  0 unknown; keyboard 1888 × 369 on both pages at the reference size.
Captures (windowed, Play Mode, 1920 x 1080), opened and read:
- `m13_modulation.png` (kept as `Images/phase2-modulation.png`): Touch
  Lead *, the Modulation tab underlined; rows 1 Note X → Pitch
  `+12.0 st`, 2 Note Y → Cutoff `+2.0 oct`, 3 Mod Wheel → Cutoff
  `+1.6 oct`, 4 LFO 2 → Pan `-0.60`, rows 5 to 8 None with `0.00` and
  centred sliders; macros 35 %, 0 %, 0 %, 0 % and LFO 2 Rate 2.00 Hz;
  C4 and E4 held with red drag markers (one up and right, one down and
  left); two voice lamps lit; the scope shows a waveform.
- `m13_envelopes.png` (kept as `Images/phase2-synthplay.png`): the same
  state on the first page: both envelopes with readouts, reverb ticked,
  chorus and delay unticked.
- A first capture showed "Mod Whe" cut off in a 136 px list and the
  slider tracks above the rows' centres (the slider's input has no
  height); the lists are now 150 px and the slider centres its input.
  A fixed list height of 28 px clipped the text and was dropped.
Not checked: a dropdown list opened (needs a click), the Inspector's
Modulation page on screen, touch.
Owner checks open: checkpoint 4 (§9).

### Play checkpoint 4: hand-over (2026-12-13)
Open `Assets/Scenes/SynthPlay.unity`, turn the volume down, enter Play
Mode and load Touch Lead with `>`. Hold a key with the mouse and drag:
sideways bends the note (an octave's width is 12 semitones), upwards
brightens it. Open the Modulation tab and build a route while a chord
sounds (LFO 2 to Pan, Macro 1 to Cutoff then turn Macro 1). The mod
wheel no longer adds vibrato; in Touch Lead it opens the filter. Touch
(two fingers dragged apart, on two keys and on one key) waits for the
Android build of stage F. Open owner checks: checkpoints 1 to 3, plus
checkpoint 4. Work goes on to stage E.

### M14: unison (2026-12-13)  Done
Built: `SubtractiveVoice` is now one note slot holding four
`UnisonPart`s (two oscillators, noise, both filters, pan gains each);
the envelopes, glide, expressions, LFO 2 and modulation offsets stay per
note. `SubtractiveSynth.MaxUnison = 4`; `MaxVoices` keeps its name and
now counts notes (the plan's `MaxNotes` was not introduced, to leave
every caller as it was). Three parameters appended after the slots:
`UnisonVoices` (1 to 4, stepped), `UnisonDetuneCents` (0 to 50, default
12), `UnisonSpread` (0 to 1, default 0.5), in a new `ParamGroup.Unison`.
The count is read when a note starts; detune and spread apply at every
control block. Part k's factor is `UnisonFactor(k, n)` = 2k / (n − 1) − 1
(0 for one part); its pitch is the note's plus detune × factor cents;
its pan is the note's pan plus spread × factor; the amplitude is
multiplied by 1 / √n (exactly 1 at one part); its oscillators start at
k / n of a cycle; part 0 keeps the slot's noise seed, part k uses
seed ^ (0x9E3779B9 × k). The panel's top row has a Unison section
(Voices, Detune, Spread). `ParamInfo.Format` shows a stepped parameter
with no unit as a whole number. Tests: `UnisonTests` (17 cases),
`TheUnisonKnobsSendWholeVoicesDetuneAndSpread`.
Verified by machine:
- Golden renders: both channels bit-identical to `ebb8bdf` after the
  voice was split into parts (unison 1). One voice with detune 50 and
  spread 1 equals the default render bit for bit.
- Components (sine at A4, detune 40 cents, spread 0, Hann window,
  Goertzel): n = 2, 3, 4 give 0.3535, 0.2887, 0.2500 at each stated
  detuning, that is 0.5 / √n; nothing halfway between components or
  beyond the outer ones.
- Two voices, spread 1: left 437.465 Hz and right 442.549 Hz at
  10 cents, 427.474 and 452.894 Hz at 50 cents. Spread 1 at four voices
  puts the outer voices hard left and right and the inner ones at 2 / 3
  on the far side; spread 0 leaves the channels bit-identical.
- Level against one voice (sines detuned up to 50 cents, RMS over 4 s):
  −0.01, −0.02, +0.03 dB for n = 2, 3, 4.
- A stolen note at unison 4 is silent within the 5 ms fade on every
  part; block sizes 37, 64 and 1024 equal 256 bit for bit at unison 4
  with detune and spread changed mid-note; a change of `UnisonVoices`
  while a note sounds leaves it as it was and applies to the next note.
- Speed, eight ladder notes at unison 4, effects off: 10 s rendered in
  1085.8 ms, 9.2 × real time, 10.86 % of one core (recorded, not
  judged).
- Full suites: core 297, UI 50, MIDI 19, PlayTests 29 (Probe 15 not
  rerun: untouched).
- Layout in Play Mode, windowed, both pages: `SynthPlay` at 1920 x 1080
  and 1280 x 720 and `SynthWorldSpace` at 1920 x 1080: nothing outside
  the panel or its page, no overlap; 70 bound, 0 unknown; the unison
  section 264 × 239 at (1414, 166) at the reference size.
Captures (windowed, Play Mode, 1920 x 1080), opened and read:
- `m14_unison.png` (kept as `Images/phase2-synthplay.png`): Pulse
  Lead *, the Unison section reading Voices 4, Detune 22 ct, Spread
  90 %; A3 and E4 lit orange as external notes; two voice lamps lit; the
  envelopes page with all three effects unticked.
- `m14_modulation.png` (kept as `Images/phase2-modulation.png`): the
  M13 modulation state (Touch Lead's routes and LFO 2 to Pan), with the
  Unison section in the top row at Voices 1, 12 ct, 50 %.
Not checked: the Inspector with the new section on screen, sound.
Owner checks open: checkpoint 5 (§9 and the Backlog's 3g).

### Play checkpoint 5: hand-over (2026-12-13)
Open `Assets/Scenes/SynthPlay.unity`, turn the volume down, enter Play
Mode and load Pulse Lead. Set Unison Voices to 2, 3, then 4, playing a
chord after each change (a sounding note keeps its count); sweep Detune
and Spread while the chord sounds, on headphones. Compare the loudness
with one voice. Open owner checks: checkpoints 1 to 5. Work goes on to
stage F.

### M15: touch device build (2026-12-13)  Done (built; not run on a device)
Starting state: the owner installed the Android module on 2026-12-13
and named Android the track for touch, but named no device. The module
brings its own SDK (build tools 36.0.0), NDK and OpenJDK, which the
Editor uses; `adb devices` lists nothing attached.
Built: `Assets/Editor/SynthPlayAndroidBuild.cs`, a menu item
**Sonosthesia > Sound > Build SynthPlay for Android (development)** and
a static `Build()` usable with `-executeMethod`: it builds only
`SynthPlay.unity`, development, to `SoundSynthesis/Builds/Android/SynthPlay.apk`
(ignored by git), and switches the active target back to the one it
found. Player settings, set through the Editor: Android identifier
`com.sonosthesia.soundsynthesis`; landscape left and right only;
`renderOutsideSafeArea` off, so the panel avoids camera cut-outs.
Already set: IL2CPP, ARM64, minimum API 26, Input System only. The
screen panel's match mode is now `Expand` (was match width or height at
0.5). `.utmp/`, a CMake folder the build writes at the project root, is
ignored.
Verified by machine:
- Layout at device shapes before the change: at 2400 x 1080 (20:9) the
  panel had 2133 x 960 units and the keyboard shrank to 250; at
  2048 x 1536 (4:3) the panel had 1646 units of width and the
  Modulation page's macros fell outside it (7 elements). With `Expand`
  the panel always has at least 1920 x 1080 units: 2400 x 1080,
  1920 x 1200 at 2560 x 1600, 1920 x 1440 at 2048 x 1536, the extra
  height going to the keyboard (369, 494, 731 units). At 1920 x 1080,
  1280 x 720 and in `SynthWorldSpace` nothing changed. All six: nothing
  outside the panel or its page, no overlaps, 70 bound, both pages.
- The first build failed in Burst: `ProbeGenerator.Process` read
  `X86.MXCSR` behind `IsSseSupported`, and Burst needs SSE2 for that
  read (BC1200 for the ARM64 target). The guard is now
  `X86.Sse2.IsSse2Supported`. The probe is phase 1's measurement code;
  it is compiled into every player because it is under `Assets/`.
- The second build succeeded: 0 errors, an APK of 43.2 MB, 594 s of
  build time (631 s with the target switches). Warnings: Unity reported
  `Unknown pseudo class "last-child"` three times for
  `SubtractiveSynthPanel.uss`: UI Toolkit has no `:last-child`, so
  those three rules never applied on any platform. They are removed;
  the layouts above were checked after the removal. The first build
  also reported CS9084 warnings for `FdnReverb.cs` lines 69 to 87
  (a struct member returning `this` by reference); left as they are
  (Backlog).
- The target switch made Unity reserialise the URP, graphics, volume
  and multiplayer settings and leave the Input System's actions asset
  in the preloaded assets, and wrote
  `ProjectSettings/Packages/com.unity.dedicated-server`. Those changes
  were undone; the preloaded asset was removed through
  `PlayerSettings.SetPreloadedAssets`. A
  later build will make them again.
- The APK was built before the `:last-child` removal; it was not
  rebuilt after it, as those rules had no effect.
- Tests after the changes: core 297, MIDI 19, Probe 15 (the guard),
  UI 50, PlayTests 29 (headless). Run in the windowed Editor first,
  three live PlayTests had late events (6 and 26 in the two reported),
  as M2 recorded for an unfocused windowed Editor; all 29 passed in a
  headless Editor.
Captures (windowed, Play Mode): `m15_tablet.png` at 2048 x 1536 (kept
as `Images/phase2-android-tablet-layout.png`), opened and read: the
whole panel at 1920 units wide, Init loaded, three voice lamps, a saw on
the scope; the Unison section at the end of the top row; the envelopes
page; the keyboard taking the lower half, with A3, E4 and A4 lit orange
as external notes. This is the Editor at a tablet's shape, not a
device.
Not checked, as the plan says: whether the APK installs, starts and
makes sound, how touch behaves, how many touches are tracked. Also not
known: whether the scriptable audio pipeline and the Enhanced audio
foundation work on Android, and what buffer size Android gives.
Owner checks open: install and play the APK (§9 and the Backlog).

### M16: phase report (2026-12-13)  Done
The summary is at the top of this section. The four documents were
brought up to date and this plan moved to `Done/`.
