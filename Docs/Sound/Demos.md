# Sound Synthesis - Demos

The scenes of the `SoundSynthesis` project: what each one shows, how to
play it and what it needs. Scenes are in `SoundSynthesis/Assets/Scenes`.
For how the synth works, see [Design](Design.md) §2.

**Status of this page:** 6 scenes: 5 current, 1 that is not a demo.
Last checked on 2026-12-13 (end of phase 2): `SynthPlay` was opened
in Play Mode in a windowed Editor, laid out at 1920 × 1080 and
1280 × 720 on both pages of the panel with no element outside the panel
or its page, no overlap, the keyboard the same size on both pages and
all 70 stored parameters bound, and captured on its first page with
Pulse Lead at four unison voices and two notes held, and on the
Modulation page. `SynthWorldSpace` passed the same layout check at
1920 × 1080 and was not captured again. `SynthPlay` was also laid out
at three device shapes (2400 × 1080, 2560 × 1600, 2048 × 1536) and
captured at the last, and built as an Android APK, which has not been
run on a device ([§3](#on-an-android-device)). At stage D both scenes, and
`SubtractiveSynth`, were resaved through the Editor to drop a field
that no longer exists. `SubtractiveSynth` was not played: its
sequence, rendered offline, still equals phase 1 bit for bit
(`GoldenRenderTests`). The other scenes were last captured on
2026-12-12. Live audio tests passed on 2026-12-13.
Nobody has yet listened to or played these scenes: those checks are the
owner's ([Backlog](Backlog.md) §1).

## Contents

1. [Before you open a scene](#1-before-you-open-a-scene)
2. [All scenes](#2-all-scenes)
3. [SynthPlay](#3-synthplay)
4. [SynthWorldSpace](#4-synthworldspace)
5. [ControlGallery](#5-controlgallery)
6. [SubtractiveSynth](#6-subtractivesynth)
7. [Probe](#7-probe)
8. [The Inspector](#8-the-inspector)
9. [Tests that keep the scenes working](#9-tests-that-keep-the-scenes-working)
10. [Keeping this page current](#10-keeping-this-page-current)

## 1. Before you open a scene

- **Unity 6000.7.0f1.** The scriptable audio API and the Panel Renderer
  need it.
- **Play Mode.** Nothing sounds in Edit Mode.
- **A windowed Editor.** A headless Editor drops most text glyphs.
- **Turn the volume down first.** The master gain starts at -12 dB and
  the output is clamped, but nobody has listened yet.
- **A MIDI device is optional.** Every scene with the synth opens all
  MIDI input ports when it starts; having none is not an error. A device
  plugged in after the scene starts is not seen.
- **Keep the Editor focused** while playing. Unfocused, the main thread
  stalls and notes arrive late.
- The project's audio settings (48 kHz, 256-frame buffer, Enhanced
  foundation) are already set; do not change them for a demo.

## 2. All scenes

Status values: **Current** (works and shows the present state),
**Obsolete** (broken or replaced: the row says what to open instead),
**Not a demo**.

| Scene | Shows | Play it with | Made in | Status |
| --- | --- | --- | --- | --- |
| `SynthPlay.unity` | The synth with its full panel on screen | Mouse or touch, computer keyboard, MIDI | Phase 2, M7 | Current. **The main demo** |
| `SynthWorldSpace.unity` | The same synth with two panels in a 3D scene | Mouse on the panels, computer keyboard, MIDI | Phase 2, M8 | Current |
| `ControlGallery.unity` | Every UI control in each of its states; no sound | Mouse | Phase 2, M3 to M6 | Current |
| `SubtractiveSynth.unity` | The synth with no panel, playing a built-in sequence | Computer keyboard and MIDI, over the sequence | Phase 1, M10 | Current. For playing, open `SynthPlay` instead; this scene is kept for its sequence |
| `Probe.unity` | The smallest possible generator: a 440 Hz sine | Two fields in the Inspector | Phase 1, M2 | Current. A measurement rig, not the synth |
| `SampleScene.unity` | Nothing: the URP template scene | | Project creation | Not a demo. It is the only scene in the Build Settings; a candidate for removal, on the owner's word |

**None of these scenes can be rebuilt from the repository.** They were
made by scripts run from a scratch folder, which was not kept; there is
no builder or menu item. A change that breaks a scene has to be repaired
by hand. Builders are planned in
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) (M2).

## 3. SynthPlay

![The SynthPlay scene in Play Mode on its first page: Pulse Lead with four unison voices, detune 22 cents and spread 90 %, two notes held](Images/phase2-synthplay.png)

The synth with its panel filling the screen. Open this one first.

**What is on the panel**

- A header: the preset bar, eight voice lamps, a scope and a level
  meter.
- Sections for the oscillators, the filter, the LFO, performance,
  output and unison (voices per note, detune, spread).
- Two pages, chosen by the tabs under those sections:
  - **Envelopes and effects:** two envelope graphs, amplitude and
    filter, with handles to drag and readouts; chorus, delay and
    reverb, each an on box over three knobs. Only Touch Lead among the
    factory patches turns an effect on (its reverb).
  - **Modulation** (picture below): the table of eight slots, each a
    source, a destination and an amount whose value is shown in the
    destination's unit; four macro knobs and the rate of LFO 2.
- A pitch wheel and a mod wheel.
- A keyboard of four octaves from C2, with octave buttons.

![The Modulation page: Touch Lead's routes (Note X to pitch, Note Y and the mod wheel to cutoff) plus LFO 2 to pan](Images/phase2-modulation.png)

**How to play**

| Input | How |
| --- | --- |
| On-screen keyboard | Click or touch a key. The height of the press on the key sets the velocity. Every press is its own note, so the same key can sound twice. Keep the pointer down and drag: sideways is the note's X, upwards its Y (a full octave's width or the keyboard's height is ±1). What X and Y do depends on the modulation table; in Touch Lead, X bends the note (an octave's width bends 12 semitones) and Y opens its filter. Two fingers on one key are two notes, each with its own drag |
| Computer keyboard | The Z row plays from note 48, the Q row an octave above |
| MIDI | Notes, pitch bend, CC 1 (the mod wheel, a modulation source), CC 7 (volume, capped at -12 dB), CC 74 (cutoff), CC 123 (all notes off). The on-screen keys light for MIDI notes and the knobs follow MIDI controllers |
| Mod wheel | Sets the mod wheel source. It does nothing unless a slot routes it (Touch Lead sends it to cutoff); in phase 1 it added vibrato |
| Knobs | Drag up and down. Shift for fine steps, double-click for the default, the mouse wheel and the arrow keys also work |
| Modulation table | Choose a source and a destination from the lists, then drag the amount: the middle is 0, left is negative. The value beside it is in the destination's unit (semitones, octaves, percent) |
| Presets | `<` and `>` walk the six factory patches (Init, Ladder Bass, Slow Pad, Pulse Lead, Noise Pluck, Touch Lead), then your own. A ` *` after the name means changed since loading. **Save as** asks for a name (OK or Enter); **Save** overwrites your own patch and is greyed on a factory one; **Revert** reloads; **Init** resets every parameter. Notes keep sounding across a change. Your patches are JSON files in `Application.persistentDataPath/Patches` (on Windows, `%USERPROFILE%\AppData\LocalLow\<company>\SoundSynthesis\Patches`) |

**Things to notice**

- The voice lamps show which of the eight voices are playing, released
  or being stolen. Play nine notes to see a steal.
- Switch the filter between the state variable filter and the ladder,
  and raise the resonance: the ladder gets quieter (a known limit).
- Tick an effect while a chord sounds, and untick it: it fades in and
  out over 20 ms. Unticked, its tail is cleared, so ticking it again
  starts clean. The chorus and reverb make the two channels differ; the
  meter's two bars show it. Delay feedback stops at 95 %, so repeats
  always die away.
- Load Touch Lead, hold two keys and drag them in opposite directions:
  each note bends and brightens on its own. The marker line on the key
  shows the drag.
- On the Modulation page, route LFO 2 to Pan and hold a chord: each
  note's LFO 2 restarts when it starts, so notes struck at different
  times sway out of step.
- Set Unison Voices to 2, 3 or 4 and play: each note becomes that many
  detuned copies, spread across the stereo field by Spread, at about the
  same loudness as one. Detune and Spread change sounding notes; Voices
  applies from the next note. With four voices, eight notes cost about
  three times as much as without.

**Limits.** Laid out for 1920 × 1080; text is small at 720p. On other
shapes the panel keeps 1920 × 1080 units and gives the extra width or
height to the keyboard. The factory
patches were written from parameter values, not by ear: the owner tunes
or replaces them. Typing a patch name in Save as also plays notes from
the computer keyboard. Dragging with a mouse gives one note's expression
at a time; several at once need a touch screen, which has not been
tried ([below](#on-an-android-device)). The dropdown lists of the table
were not captured open.

Objects: `Synth` (the `AudioSource`, `SubtractiveSynthGenerator`,
`SynthPresets`, `KeyboardSynthInput`, `MidiSynthInput`) and `Synth Panel` (a
`PanelRenderer` with the package's UXML, and `SubtractiveSynthPanel`).

### On an Android device

![SynthPlay in the Editor at a 4:3 tablet's shape (2048 × 1536): the panel above, the keyboard taking the extra height, three notes lit](Images/phase2-android-tablet-layout.png)

The same scene as a development APK, the way to play it by touch (no
touch screen is on the development PC). **Not yet run on a device:**
whether it installs, sounds and tracks several fingers is the owner's
check ([Backlog](Backlog.md) §1). The picture is the Editor at a
tablet's shape, not a device.

**Build.** In the Editor, **Sonosthesia > Sound > Build SynthPlay for
Android (development)**. It takes about ten minutes, switches the
project to Android and back, and writes
`SoundSynthesis/Builds/Android/SynthPlay.apk` (43 MB, not in git). The
build may leave changes to the URP, graphics and input settings assets
and a `ProjectSettings/Packages` folder that are Unity's, not the
project's; discard them.

**Install and run.** Turn on developer options and USB debugging on the
device, connect it, then from `SoundSynthesis/`:

```bash
"<Unity 6000.7.0f1>/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb" install -r Builds/Android/SynthPlay.apk
```

and open **SoundSynthesis** on the device. Turn the volume down first.

**What to try.** Several fingers on several keys; two fingers on one
key; Touch Lead with two held keys dragged apart; the knobs, the
lists of the Modulation page and the Save as text field by touch.

**Needs.** An ARM64 device with Android 8.0 (API 26) or later, held in
landscape. A tablet suits the layout: on a phone a knob is about 3 mm
across (a phone layout is planned in
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md)). MIDI is not
expected on Android: the build is a development aid for testing
multitouch (owner, 2026-12-14).

## 4. SynthWorldSpace

![The SynthWorldSpace scene, with three keys lit](Images/phase2-worldspace.png)

The same synth, with its interface as two panels standing in a 3D
scene: an upright parameter panel (1.92 m × 0.70 m) and a keyboard panel
tilted at 55 degrees.

It shows that the panel is not tied to the screen: both panels are the
same UXML and the same binding as in `SynthPlay`, with the keyboard
split into a document of its own.

**How to play.** Use the mouse on the panels, or the computer keyboard
or MIDI as in `SynthPlay`. The preset bar works here too.

**Limits.** This is not an XR scene: there is no headset rig and no hand
or controller input. Text is small at the camera's distance. The world
panels are not drawn in the Game view in Edit Mode. Only one synthetic
click was tested on them.

## 5. ControlGallery

![The ControlGallery scene](Images/phase2-gallery.png)

Every control of `Sonosthesia.Sound.UI` in its states, with no audio:
knobs in five states; the themed slider, toggle, choice and dropdown; a
keyboard at rest with its wheels; a keyboard holding four note instances
and two external notes; three envelope shapes; a scope, two meters (one
clipped) and eight voice lamps, fed a made-up signal.

Open it when changing a control or the theme: it is where a visual
regression shows first. The controls respond to the mouse.

It is driven by `Assets/UI/Gallery/ControlGallery.cs` with
`ControlGallery.uxml` and `.uss`.

## 6. SubtractiveSynth

The synth as phase 1 left it, with no panel in the scene. One object
carries the generator and three inputs. A looped sequence of four
seconds plays by itself: a bass line, two chords, an arpeggio, a cluster
of five notes that forces a voice steal, changes of cutoff and
resonance, and a brief switch to the ladder filter.

Play over it with the computer keyboard or MIDI. Select the object to
shape the sound in the Inspector ([§8](#8-the-inspector)).

It is kept because the sequence exercises everything phase 1 built in
four seconds, and because the phase 1 listening checks name this scene:
no clicks on note starts, ends and steals, and sweeps without zipper
noise.

## 7. Probe

`ProbeGenerator` on an `AudioSource` plays a steady 440 Hz sine at
-12 dB. Nothing is drawn. `frequency` and `gainDb` can be changed in the
Inspector while it plays.

It is the minimal example of Unity's scriptable generator API, and the
rig that phase 1 used to measure the pipeline (block sizes, message
delay, allocation). The measurements themselves are run by tests, not by
opening the scene. The code is in `Assets/Probe` and is not part of the
engine.

## 8. The Inspector

![The generator's Inspector in Play Mode](Images/phase2-inspector.png)

Not a scene, but a third way to see the same panel. Select the object
with the `SubtractiveSynthGenerator` in any scene: its Inspector is the
synth panel without the keyboard. In Edit Mode it edits the stored
patch, with undo. In Play Mode it shows and changes the live values, and
the lamps, scope and meter run. Since stage C it has the effects section
too, each effect on a row of its own, and since stage D the two pages,
the Modulation page with each slot's row wrapped (source and
destination, then the amount). The picture predates both, and neither
has been seen on screen (an Inspector capture crashed the Editor in an
earlier phase); the Inspector tests pass with every parameter bound.

## 9. Tests that keep the scenes working

Run from `SoundSynthesis/` with the Unity command line, as the
[phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) §10 and
the [phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md) §11
describe ("commands that worked").

| Assembly | Count at the end of phase 2 | What it covers |
| --- | --- | --- |
| `Sonosthesia.Sound.Tests` | 297 | Primitives, effects, modulation and expressions, unison, and the engine, offline |
| `Sonosthesia.Sound.PlayTests` | 29 | The live generator: live equal to offline (also with all effects on, and with modulation slots and expressions sent every frame, both channels), no allocation on the audio thread, the monitor; patches and presets; the golden renders of the phase 1 engine (Edit Mode). The live ones enter Play Mode themselves, in an empty scene. Run them in a headless or focused Editor |
| `Sonosthesia.Sound.UI.Tests` | 50 | The controls' models, the binding (knobs, choices, toggles, dropdowns, sliders, envelopes), the modulation table, expression from keyboard drags, the preset bar, the assembly boundaries |
| `Sonosthesia.Sound.Midi.Tests` | 19 | The MIDI parser and mapper |
| `Sonosthesia.Sound.Probe.Tests` | 15 | The probe and the comparison kernels (ignored when the native DLLs are absent) |

**No test opens any of these scenes.** The tests cover the code the
scenes use; whether a scene still loads, lays out and plays is checked
by opening it. Scene tests are planned in
[phase 3](Phase3-LatencyRobustnessAndPhoneLayout.md) (M3).

## 10. Keeping this page current

When a phase or a stage changes the synth, the controls or the panel:

1. open each current scene in a windowed Editor, enter Play Mode, and
   check that it draws, sounds and responds;
2. take new captures into `Images/` when the picture has changed;
3. add new scenes here, and update the sections of the scenes that
   changed; rebuild the Android APK when `SynthPlay` or its panel
   changed, and say whether it was run on a device;
4. if a scene no longer works or a new scene replaces it, set its status
   to **Obsolete** in §2 with the reason and what to open instead. Do
   not delete it without the owner's word;
5. update the date at the top of this page.
