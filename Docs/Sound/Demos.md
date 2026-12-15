# Sound Synthesis - Demos

The scenes of the Sound section: what each one shows, how to play it
and what it needs. They are in the repository's Unity project, in
`Unity/Assets/Scenes/Sound`, except `SampleScene`, which stays at
`Unity/Assets/Scenes`. Until 2026-12-15 they were in
`SoundSynthesis/Assets/Scenes`; that project was merged into `Unity/`
with the other sections' project, and the scenes were then sorted into
one folder per section. The checks below that predate the merge were
made there. For how the synth works, see [Design](Design.md) §2.

**Status of this page:** 6 scenes: 5 current, 1 that is not a demo.
On 2026-12-15 the five current scenes moved to `Assets/Scenes/Sound`
(GUIDs kept). **Build All** then wrote all five there, giving the same
scenes apart from new object IDs (that rebuild was not kept), and
`Sonosthesia.Sound.PlayTests`, which opens them, passed (36).
Last checked on 2026-12-14 (phase 3, M5): `SynthPlay` was rebuilt
with its layout chooser; its phone layout was measured in a windowed
Editor at three phone sizes and captured
([§3](#on-an-android-device)), and its full panel at 1920 × 1080 and
1280 × 720 looks as before. The APK was rebuilt and not run (no device).
All five current scenes and `SynthPlay`'s phone layout pass
`SceneTests` in a headless Editor.
Before that, on 2026-12-14 (phase 3, M2 and M3): the five current
scenes were rebuilt by their builders and compared with the phase 2
scenes ([§2](#2-all-scenes)); `SynthPlay`, `SynthWorldSpace` and
`ControlGallery` were captured at 1920 × 1080 in a windowed Editor and
look as on 2026-12-13; all five pass `SceneTests` ([§9](#9-tests-that-keep-the-scenes-working))
in a headless Editor and in a windowed one without focus.
Before that, on 2026-12-13 (end of phase 2): `SynthPlay` was opened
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
- **The Editor need not have focus.** An unfocused windowed Editor
  keeps time (measured in phase 3, M1). Set **Preferences > General >
  Interaction Mode** to **No Throttling** (recommended; Default was
  measured too and did no harm), and do not save scripts into the
  project while a scene plays: Auto Refresh would recompile.
- The project's audio settings (48 kHz, 256-frame buffer, Enhanced
  foundation) are already set; do not change them for a demo.

## 2. All scenes

Status values: **Current** (works and shows the present state),
**Obsolete** (broken or replaced: the row says what to open instead),
**Not a demo**.

| Scene | Shows | Play it with | Made in | Status |
| --- | --- | --- | --- | --- |
| `SynthPlay.unity` | The synth with its full panel on screen, or the phone layout on a phone (phase 3, M5) | Mouse or touch, computer keyboard, MIDI | Phase 2, M7 | Current. **The main demo** |
| `SynthWorldSpace.unity` | The same synth with two panels in a 3D scene | Mouse on the panels, computer keyboard, MIDI | Phase 2, M8 | Current |
| `ControlGallery.unity` | Every UI control in each of its states; no sound | Mouse | Phase 2, M3 to M6 | Current |
| `SubtractiveSynth.unity` | The synth with no panel, playing a built-in sequence | Computer keyboard and MIDI, over the sequence | Phase 1, M10 | Current. For playing, open `SynthPlay` instead; this scene is kept for its sequence |
| `Probe.unity` | The smallest possible generator: a 440 Hz sine | Two fields in the Inspector | Phase 1, M2 | Current. A measurement rig, not the synth |
| `SampleScene.unity` | Nothing: the URP template scene | | Project creation | Not a demo. It is the only scene in the Build Settings; a candidate for removal, on the owner's word |

**Every scene except `SampleScene` is built by code** (phase 3, M2):
**Sonosthesia > Sound > Scenes**, then the scene's name, or **Build All**.
The builders are in `Assets/Editor/SoundSceneBuilders.cs`. Each makes
its scene from an empty one and saves it over the file, keeping the
file's GUID; running it twice gives the same scene. A change to a scene
is made in its builder and the scene rebuilt, not by editing the scene.
A rebuilt scene stores the full default patch in the generator (70
entries) where the scenes made in phases 1 and 2 stored 26; the values
are the same.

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
`PanelRenderer` with the package's UXML, `SubtractiveSynthPanel`, and
`SynthLayoutChooser`, which picks the full panel or the phone layout,
[below](#on-an-android-device)).

### As a Windows player

**Sonosthesia > Sound > Build SynthPlay for Windows (development)**
writes `Unity/Builds/Windows/SynthPlay.exe` (not in git; about
two minutes before the merge; discard the settings files the build reserialises, as for
Android below). Run it as it is to play the scene outside the Editor,
or from a terminal in `Unity/`:

```bash
Builds/Windows/SynthPlay.exe -soundMeasure 300 -screen-fullscreen 0 -screen-width 1920 -screen-height 1080
```

to measure for five minutes and quit ([Design](Design.md) §10.8). The
result is a line starting `M6` in the player log
(`%USERPROFILE%\AppData\LocalLow\DefaultCompany\SoundSynthesis\Player.log`)
and a JSON file in the `Measurements` folder beside it. Checked on
2026-12-14 (phase 3, M6): five minutes, 0 late events, longest frame
18.7 ms.

### On an Android device

The same scene as a development APK, the way to play it by touch (no
touch screen is on the development PC). **Not yet run on a device:**
whether it installs, sounds and tracks several fingers is the owner's
check ([Backlog](Backlog.md) §1). The pictures are the Editor at a
phone's or a tablet's shape, not a device.

**The phone layout** (phase 3, M5). On a screen whose shorter side is
under 9 cm (a phone in landscape) `SynthPlay` shows a phone layout
instead of the full panel; on a tablet it shows the full panel. The
choice is made by the `SynthLayoutChooser` on `Synth Panel`, from the
screen's DPI and size; its **Layout** field forces **Full** or
**Compact**, and **Simulated Dpi** makes the Editor's Game view act as a
phone of that DPI (405 for a 6.5-inch 2400 × 1080 phone). To see the
phone layout in the Editor: set the Game view to 2400 × 1080, Layout to
Compact and Simulated Dpi to 405, then enter Play Mode.

![The phone layout at 2400 × 1080 (a 6.5-inch phone, simulated in the Editor): the band above sixteen keys from C3 to D5, a C major chord held](Images/phase3-phone-play.png)

- **The band** (9 mm): ☰ opens the settings; `<`, the patch name and
  `>` walk the patches; `−`, the range (`C3-D5`) and `+` move the
  keyboard by an octave; the eight voice lamps; the meter; the buffer
  size, which turns amber when events have been late since the Status
  tab was last shown (press it to open that tab).
- **The keyboard** has as many white keys as fit at 9 mm or more:
  sixteen on a 6.5-inch phone, from C3. It plays as on the full panel:
  height is velocity, a drag is the note's X and Y, every finger is its
  own note. There is no pitch wheel: in Touch Lead a sideways drag bends
  the note.
- **The settings** cover the whole screen, in eight tabs: Oscillators,
  Filter, Envelopes, LFO and voice, Effects, Modulation (slots, macros,
  LFO 2, the mod wheel), Patches (Save, Save as, Revert, Init) and
  Status (sample rate, buffer, late events). Pages that are taller than
  the screen scroll. **×** or the device's Back key closes them. Held
  notes keep sounding while they are open; the keys cannot be pressed
  under them.

![The settings over three held notes, on the Oscillators tab](Images/phase3-phone-oscillators.png)

![The Envelopes tab: both envelope graphs side by side, handles 9 mm across for a finger](Images/phase3-phone-envelopes.png)

![The Modulation tab: the eight slots one below the other, each a source, a destination and an amount on one row](Images/phase3-phone-modulation.png)

**The Status tab** (phase 3, M6) shows the sample rate and buffer the
device granted and the late events since the start. **Measure for 5
minutes** runs the measurement described in [Design](Design.md) §10.8:
it stops held notes, plays the default sequence and other test notes,
then puts the patch back. Do not play while it runs. Its summary
appears under the button, with the JSON file's path; the full line goes
to the log (on Android, `adb logcat`, a line starting `M6`).

![The Status tab before a measurement: the audio configuration, the late event count and the button](Images/phase3-phone-status.png)

On a tablet the full panel is used, scaled as above:

![SynthPlay in the Editor at a 4:3 tablet's shape (2048 × 1536): the panel above, the keyboard taking the extra height, three notes lit](Images/phase2-android-tablet-layout.png)

**Build.** In the Editor, **Sonosthesia > Sound > Build SynthPlay for
Android (development)**. It takes about ten minutes, switches the
project to Android and back, and writes
`Unity/Builds/Android/SynthPlay.apk` (47 MB before the merge, not in
git). The build may leave changes to the URP, graphics and input
settings assets and a `ProjectSettings/Packages` folder that are
Unity's, not the project's; discard them. Neither player has been built
since the merge of 2026-12-15: the project now also holds the other
sections' packages, whose `Resources` folders (the geometry compute
shaders, TextMesh Pro) go into every build, so expect a longer switch
to Android and a larger APK ([Backlog](Backlog.md)).

**Install and run.** Turn on developer options and USB debugging on the
device, connect it, then from `Unity/`:

```bash
"<Unity 6000.7.0f1>/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb" install -r Builds/Android/SynthPlay.apk
```

and open **SoundSynthesis** on the device (the product name was kept
through the merge). Turn the volume down first.

**What to try.** Several fingers on several keys; two fingers on one
key; Touch Lead with two held keys dragged apart. On a phone: that the
phone layout is chosen (not the full panel), the octave buttons, a
chord held while the settings are opened and closed, each tab's
controls by touch (the knobs, the envelope handles, the lists of the
Modulation tab, the Save as text field with the on-screen keyboard),
the Back key, and what the Status tab says about the buffer.

**Needs.** An ARM64 device with Android 8.0 (API 26) or later, held in
landscape. MIDI is not expected on Android: the build is a development
aid for testing multitouch (owner, 2026-12-14).

**How the phone layout was checked** (2026-12-14, phase 3, M5, in a
windowed Editor, not on a device): `SynthPlay` in Play Mode, forced to
Compact, at 2400 × 1080 (simulated 405 DPI), 2340 × 1080 (396) and
1600 × 720 (270), the closed view and all eight tabs: nothing outside
the screen or overlapping, the band 9.0 mm tall, the keyboard 84 % of
the height, sixteen white keys of 9.2 to 9.3 mm (seventeen would be
8.7 mm), every touch target at least 9 mm. The full panel at
1920 × 1080 and 1280 × 720 looks as before. `SceneTests` plays the
phone layout in Play Mode ([§9](#9-tests-that-keep-the-scenes-working)).

## 4. SynthWorldSpace

![The SynthWorldSpace scene as its builder makes it, in Play Mode at 1920 × 1080](Images/phase3-worldspace.png)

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

Run from `Unity/` with the Unity command line (`Unity/AGENTS.md`), as the
[phase 1 log](Done/Phase1-PipelineProbeAndSubtractiveSynth.md) §10 and
the [phase 2 log](Done/Phase2-PlayableInterfaceAndModulation.md) §11
describe ("commands that worked").

On 2026-12-15, after the merge into `Unity/` (windowed Editor, machine
unlocked): `Sonosthesia.Sound.PlayTests` 36 passed, so every scene of
`SceneTests` still opens, plays and binds; UI 68, MIDI 19 and Probe 15
passed; `Sonosthesia.Sound.Tests` 295 of 297, the two failures being
the speed budgets (16 to 20 times real time against 20; a copy of the
project from before the merge gave the same figures that day, see the
[Backlog](Backlog.md)). The scenes were not rebuilt, opened by hand or
listened to.

| Assembly | Count on 2026-12-14 (phase 3, M6) | What it covers |
| --- | --- | --- |
| `Sonosthesia.Sound.Tests` | 297 | Primitives, effects, modulation and expressions, unison, and the engine, offline |
| `Sonosthesia.Sound.PlayTests` | 36 | The live generator: live equal to offline (also with all effects on, and with modulation slots and expressions sent every frame, both channels), no allocation on the audio thread, the monitor; patches and presets; the golden renders of the phase 1 engine (Edit Mode); the scenes (`SceneTests`, below). The live ones enter Play Mode themselves, in an empty scene or the scene under test. They pass in a headless Editor and in a windowed one with or without focus (phase 3, M1, M3); with the machine locked, the Editor stalls and four of them fail on late events (phase 3, M6; [Design](Design.md) §10.8) |
| `Sonosthesia.Sound.UI.Tests` | 68 | The controls' models, the binding (knobs, choices, toggles, dropdowns, sliders, envelopes), the modulation table, expression from keyboard drags, the preset bar, the assembly boundaries; the phone layout (keyboard ranges that are not whole octaves, the key count, the layout chooser, the compact binding, the overlay over held notes) |
| `Sonosthesia.Sound.Midi.Tests` | 19 | The MIDI parser and mapper |
| `Sonosthesia.Sound.Probe.Tests` | 15 | The probe and the comparison kernels (ignored when the native DLLs are absent) |

**`SceneTests`** (in `Sonosthesia.Sound.PlayTests`, run with the suite)
has one test per current scene: `SynthPlayWorks`,
`SynthWorldSpaceWorks`, `SubtractiveSynthWorks`, `ProbeWorks`,
`ControlGalleryWorks`; and `SynthPlayCompactWorks`, which plays
`SynthPlay` with its layout forced to Compact in Play Mode (the scene
file is not changed). Each opens the scene, enters Play Mode, waits 60
frames and fails if an error, exception or assertion was logged before
it left Play Mode. Besides:

| Scene | Also checked |
| --- | --- |
| `SynthPlay` (both layouts), `SynthWorldSpace` | The synth reports blocks and their count rises; every synth panel has a root of non-zero size, names no unknown parameter, and the panels of the scene bind each stored parameter exactly once between them; a press at the lowest key of the on-screen keyboard, through `PianoKeyboard.Press`, starts a note whose voice becomes active |
| `SubtractiveSynth` | The synth reports blocks; a note started through the generator becomes an active voice (the scene has no on-screen keyboard, and the computer keyboard would need a simulated key press) |
| `Probe` | The probe reports blocks and their count rises |
| `ControlGallery` | No synth; the panel's root and a knob have a non-zero size. The test reads `PanelRenderer`'s internal `rootVisualElement`, because the public route to the root is a reload callback that has run before the test can register one: a Unity upgrade may break this test, not the scene |

The tests do not look at the picture or listen to the sound: whether a
scene draws and sounds right is still checked by opening it (§10).

## 10. Keeping this page current

When a phase or a stage changes the synth, the controls or the panel:

1. rebuild each scene whose builder or content changed
   (**Sonosthesia > Sound > Scenes**); open each current scene in a
   windowed Editor, enter Play Mode, and check that it draws, sounds and
   responds;
2. take new captures into `Images/` when the picture has changed;
3. add new scenes here, and update the sections of the scenes that
   changed; rebuild the Android APK when `SynthPlay` or its panel
   changed, and say whether it was run on a device;
4. if a scene no longer works or a new scene replaces it, set its status
   to **Obsolete** in §2 with the reason and what to open instead. Do
   not delete it without the owner's word;
5. update the date at the top of this page.
