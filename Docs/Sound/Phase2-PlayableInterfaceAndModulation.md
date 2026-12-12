# Sound - Phase 2: Playable Interface, Presets, Effects and Modulation

Implementation plan for the second phase of the sound synthesis engine: a
UI Toolkit keyboard and patch panel for the phase 1 synthesizer, then
presets, effects, per-note expression with a modulation matrix, and
unison.

**Status: planned on 2026-12-12. Nothing in this document is built.**

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Phase1-PipelineProbeAndSubtractiveSynth.md](Phase1-PipelineProbeAndSubtractiveSynth.md):
  its §2 (rules), §6 (engine design) and §10 (results, and the commands
  that worked). Phase 2 builds on that code and keeps its rules.
- [Overview.md](Overview.md) §6.1 (licence) and §7 (architecture).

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
| Android module | Not installed for 6000.7.0f1 (needed only for M15; the owner installs through the Hub) |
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
  mouse is **[measure]**.
- `Painter2D`, `UxmlElementAttribute`, `ToggleButtonGroup`,
  `DropdownField` and `TabView` are in `UnityEngine.UIElementsModule`
  **[api]**. There is no built-in rotary control.
- `PanelSettings.targetTexture` exists **[api]**: a panel can render to a
  texture if a capture route needs it.
- Not yet known **[measure]**: whether a dropdown's pop-up works in a
  world-space panel; whether several simultaneous touches reach a runtime
  panel as pointer events with distinct `pointerId` in the Editor Game
  view on this PC's touch screen; whether `capture game_view` shows the
  panel headless.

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

Nothing built yet.

State at hand-over (2026-12-12): phase 1 is complete and its results are
in its own document. `SoundSynthesis/` has uncommitted phase 1 work. The
Editor terms for 6000.7.0f1 are not accepted. No Editor is open on the
project.
