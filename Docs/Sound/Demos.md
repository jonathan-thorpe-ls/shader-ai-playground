# Sound Synthesis - Demos

The scenes of the Sound section: what each one shows, how to play it
and what it needs. They are in the repository's Unity project, in
`Unity/Assets/Scenes/Sound`, except `SampleScene`, which stays at
`Unity/Assets/Scenes`. Until 2026-12-15 they were in
`SoundSynthesis/Assets/Scenes`; that project was merged into `Unity/`
with the other sections' project, and the scenes were then sorted into
one folder per section. The checks below that predate the merge were
made there. For how the synth works, see [Design](Design.md) §2.

**Status of this page:** 9 scenes: 8 current, 1 that is not a demo.
Last checked on 2026-12-16, at the close of phase 4 (M17, headless
Editor, machine unlocked): every current scene passed its scene tests
([§12](#12-tests-that-keep-the-scenes-working)): `SceneTests` 7 of 7 for
the six scenes of the packages and `SynthPlay`'s phone layout,
`Demos.Tests` 17 for `VoiceSwarm`, `ScrapeTable` and the scene menu
across the four play scenes; no scene changed after M16. The APK of
the four play scenes (51.4 MB, M16) has not been run on a device. Nobody
has listened to or played any phase 4 scene ([Backlog](Backlog.md) §1,
checks 4a to 4f).
Earlier that day (phase 4, M16, headless Editor): the four play scenes
gained the Scenes button and the list of scenes
([§2](#moving-between-the-play-scenes)), were rebuilt by their builders
and passed `SceneMenuSwitches`, which goes round them through the menu;
`SynthPlay`'s phone layout was laid out again at the three phone sizes
and its full panel at 1920 × 1080 and 1280 × 720, with the button, and
captured; the Windows player and the APK now hold the four scenes
([§3](#3-synthplay)): the player measured 0 late events in 60 s, the APK
(51.4 MB) was not run (no device attached). With the machine unlocked,
`Demos.Tests` passed whole (17). Nobody has used the menu on a device
([Backlog](Backlog.md) §1, check 4f).
Earlier that day (phase 4, M15, headless Editor, machine locked):
`ScrapeTable` was added ([§10](#10-scrapetable)), built by its builder,
passed its three scene tests and was captured at 1920 × 1080. Nobody
has played or heard it ([Backlog](Backlog.md) §1, check 4e).
Earlier that day (phase 4, M14, headless Editor, machine locked):
`TouchSurface` gained the resonator ([§9](#9-touchsurface)), was rebuilt
by its builder, passed its extended scene test, was laid out on both
instruments at 1920 × 1080 and the three phone sizes, and was captured
twice. `SceneTests` passed on every scene again (7 of 7).
Earlier that day (phase 4, M10, windowed Editor, machine unlocked):
`TouchSurface` was added ([§9](#9-touchsurface)), built by its
builder, passed its scene test, laid out and captured at 1920 × 1080 and
at three phone sizes with three touches held. `SceneTests` passed on
every scene again (7 of 7), since the synth panel can now make a touch
surface. Nobody has played it with fingers ([Backlog](Backlog.md) §1,
check 4b).
Earlier that day (phase 4, M9, windowed Editor) `ControlGallery` gained
two touch pads, was rebuilt, captured and passed its scene test
([§5](#5-controlgallery)).
Earlier that day (phase 4, M8, windowed Editor, machine
unlocked): `VoiceSwarm` was added ([§8](#8-voiceswarm)), built by its
builder, passed its two scene tests in Play Mode
([§12](#12-tests-that-keep-the-scenes-working)) and was captured
twice at 1920 × 1080. The earlier scenes were not rebuilt (their
builders did not change); `SceneTests` passed on them again
(`Sonosthesia.Sound.PlayTests`), and the synth panel's new `title`
field leaves them as they were. Nobody has listened to `VoiceSwarm`
([Backlog](Backlog.md) §1, check 4a).
Before that, on 2026-12-16, at the close of phase 3 (M17, windowed
Editor, machine locked): all five current scenes and `SynthPlay`'s phone
layout passed `SceneTests` (6 of 6), which opens each in Play Mode;
the Windows player of `SynthPlay` was rebuilt and measured
([§3](#as-a-windows-player)); the APK was rebuilt (45.5 MB) and not run:
no device was attached ([§3](#on-an-android-device)).
No scene's picture changed in phase 3 except those of M16 and M5
below. The live audio tests were not run (they fail while the machine is
locked; [Backlog](Backlog.md) item 22).
On 2026-12-16 (phase 3, M16, windowed Editor, machine locked)
`SynthPlay`'s Modulation page, full and phone, was laid out, checked
and captured with the new scale column ([§3](#on-an-android-device));
the scenes were not rebuilt (no builder changed).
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
look as on 2026-12-13; all five pass `SceneTests` ([§12](#12-tests-that-keep-the-scenes-working))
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
8. [VoiceSwarm](#8-voiceswarm)
9. [TouchSurface](#9-touchsurface)
10. [ScrapeTable](#10-scrapetable)
11. [The Inspector](#11-the-inspector)
12. [Tests that keep the scenes working](#12-tests-that-keep-the-scenes-working)
13. [Keeping this page current](#13-keeping-this-page-current)

## 1. Before you open a scene

- **Unity 6000.7.0f1.** The scriptable audio API and the Panel Renderer
  need it.
- **Play Mode.** Nothing sounds in Edit Mode.
- **A windowed Editor.** A headless Editor drops most text glyphs.
- **Turn the volume down first.** The master gain starts at -12 dB and,
  since phase 3 (M10), a limiter holds the output under -1 dBFS (a clamp
  stays behind it). That still lets a loud patch (delay feedback near
  95 % with the reverb on) play steadily at -1 dBFS, which is loud in
  headphones, and nobody has listened yet.
- **A MIDI device is optional.** Every scene with the synth opens all
  MIDI input ports when it starts; having none is not an error. Since
  phase 3 (M8) the port list is read again every 2 s: a device plugged
  in after the scene starts is opened, and one unplugged is closed with
  its held notes released. MIDI is read on its own thread, so notes keep
  their time while the Editor is busy. Not yet tried with a real device
  (owner check, [Backlog](Backlog.md) §1).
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
| `VoiceSwarm.unity` | Six moving bodies, each holding a voice it shapes every frame from its place and speed, and drawn back from what the synth reports: scale from the voice's peak, colour from its envelope stage, bars from band energies (phase 4) | Nothing to do: watch and listen. The preset walker, the computer keyboard and MIDI also work | Phase 4, M8 | Current |
| `TouchSurface.unity` | A pad filling the screen where every touch is a voice: its start sets the note, sliding bends it, height opens the filter, speed raises the level; each mark is drawn from its voice's peak and envelope stage (phase 4). Since M14 a switch gives the pad to a scraped resonator instead: a drag scrapes the body, a tap strikes it, and the standing wave of its modes is drawn | Fingers on a touch screen (several at once), or the mouse (one touch) | Phase 4, M10, M14 | Current |
| `ScrapeTable.unity` | Objects in a scene play the scraped resonator: a pointer dragged on a wooden bar scrapes it, marbles dropped on it strike it where they land, timed from their physics step, and scrape it as they roll; the standing wave, the band energies and a flash at each strike are drawn back from the resonator (phase 4) | Mouse or touch on the bar, **Drop** and **Clear** | Phase 4, M15 | Current |
| `SampleScene.unity` | Nothing: the URP template scene | | Project creation | Not a demo. Since phase 4 (M16) it is the last of five scenes in the Build Settings, disabled, in no build; a candidate for removal, on the owner's word |

**Every scene except `SampleScene` is built by code** (phase 3, M2):
**Sonosthesia > Sound > Scenes**, then the scene's name, or **Build All**.
The builders are in `Assets/Editor/SoundSceneBuilders.cs`. Each makes
its scene from an empty one and saves it over the file, keeping the
file's GUID; running it twice gives the same scene. A change to a scene
is made in its builder and the scene rebuilt, not by editing the scene.
A rebuilt scene stores the full default patch in the generator (70
entries) where the scenes made in phases 1 and 2 stored 26; the values
are the same.

### Moving between the play scenes

Since phase 4 (M16) the four play scenes, `SynthPlay`, `TouchSurface`,
`VoiceSwarm` and `ScrapeTable`, each have a **Scenes** button: at the
left of the full panel's header in `SynthPlay`, after ☰ in its phone
layout's band, and at the left of the band in the other three. It
opens a list of the four, the current one outlined; choosing a row
loads that scene (its sound stops, the new scene's starts), and
**Close**, Escape or Android's Back key closes the list. In
`VoiceSwarm` and `ScrapeTable` Escape or Back also opens the list,
because their bands keep desktop sizes and the button is small on a
phone (a phone layout for them is in the [Backlog](Backlog.md)).

![SynthPlay's full panel at 1920 × 1080 (phase 4, M16): the Scenes button at the left of the header, before the synth's title](Images/phase4-synthplay-scenes.png)

![The phone layout at 1600 × 720 (simulated 270 DPI): the band with ☰, Scenes, the patch walker, the octave buttons, the lamps, the meter and the buffer size, above sixteen keys](Images/phase4-phone-scenes.png)

![The list of scenes on that phone: rows 50 to 65 units tall (34 units is 9 mm), the current scene outlined; it scrolls to the last two](Images/phase4-phone-scenemenu.png)

The list is written by the scene builders, the same in every scene
(`SoundSceneBuilders.MenuEntries`: title and one line for each). A
scene loads only if it is in the Build Settings: **Sonosthesia > Sound >
Scenes > Set Build Settings** writes them (the four play scenes, then
`SampleScene`, disabled). The Android and Windows builds hold the same
four scenes and start in `SynthPlay` ([§3](#3-synthplay)).

## 3. SynthPlay

![The SynthPlay scene in Play Mode on its first page: Pulse Lead with four unison voices, detune 22 cents and spread 90 %, two notes held](Images/phase2-synthplay.png)

The synth with its panel filling the screen. Open this one first.

**What is on the panel**

- A header: the Scenes button (phase 4, M16,
  [§2](#moving-between-the-play-scenes)), the preset bar, eight voice
  lamps, a scope and a level meter.
- Sections for the oscillators, the filter, the LFO, performance,
  output and unison (voices per note, detune, spread).
- Two pages, chosen by the tabs under those sections:
  - **Envelopes and effects:** two envelope graphs, amplitude and
    filter, with handles to drag and readouts; chorus, delay and
    reverb, each an on box over three knobs. Only Touch Lead among the
    factory patches turns an effect on (its reverb).
  - **Modulation** (picture below): the table of eight slots, each a
    source, a scale (a second source that multiplies the first; None
    scales by 1), a destination and an amount whose value is shown in
    the destination's unit; four macro knobs and the rate of LFO 2.
- A pitch wheel and a mod wheel.
- A keyboard of four octaves from C2, with octave buttons.

![The Modulation page: Touch Lead's routes (Note X to pitch, Note Y and the mod wheel to cutoff) plus slot 4, LFO 1 to pitch scaled by the mod wheel (wheel vibrato), the wheel at 60 %](Images/phase3-modulation.png)

**How to play**

| Input | How |
| --- | --- |
| On-screen keyboard | Click or touch a key. The height of the press on the key sets the velocity. Every press is its own note, so the same key can sound twice. Keep the pointer down and drag: sideways is the note's X, upwards its Y (a full octave's width or the keyboard's height is ±1). What X and Y do depends on the modulation table; in Touch Lead, X bends the note (an octave's width bends 12 semitones) and Y opens its filter. Two fingers on one key are two notes, each with its own drag |
| Computer keyboard | The Z row plays from note 48, the Q row an octave above |
| MIDI | Notes, pitch bend, CC 1 (the mod wheel, a modulation source), CC 7 (volume, capped at -12 dB), CC 74 (cutoff), CC 123 (all notes off). The on-screen keys light for MIDI notes and the knobs follow MIDI controllers (raised on the main thread, at most a frame after the note sounds). A device plugged in while the scene plays is picked up within 2 s; unplugging one releases its notes |
| Mod wheel | Sets the mod wheel source. It does nothing unless a slot routes it (Touch Lead sends it to cutoff). For vibrato on the wheel, as in phase 1, set a free slot to LFO 1, scale Mod Wheel, destination Pitch, and an amount (+1.0 st is a gentle vibrato); no factory patch has that slot yet |
| Knobs | Drag up and down. Shift for fine steps, double-click for the default, the mouse wheel and the arrow keys also work |
| Modulation table | Choose a source and a destination from the lists, then drag the amount: the middle is 0, left is negative. The value beside it is in the destination's unit (semitones, octaves, percent). A scale other than None multiplies the route by that source's value, so the amount shown is reached when the scale is at 1 |
| Presets | `<` and `>` walk the six factory patches (Init, Ladder Bass, Slow Pad, Pulse Lead, Noise Pluck, Touch Lead), then your own. A ` *` after the name means changed since loading. **Save as** asks for a name (OK or Enter); **Save** overwrites your own patch and is greyed on a factory one; **Revert** reloads; **Init** resets every parameter. Notes keep sounding across a change. Your patches are JSON files in `Application.persistentDataPath/Patches` (on Windows, `%USERPROFILE%\AppData\LocalLow\<company>\SoundSynthesis\Patches`) |

**Things to notice**

- The voice lamps show the nine note slots (eight notes and a spare,
  phase 3, M11): playing, released or being stolen. Play nine notes to
  see a steal: the oldest note's lamp flashes as it fades while the new
  note lights the spare, and the faded slot becomes the next spare.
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
- Route LFO 2 to Pitch or Pulse Width and raise LFO 2 Rate towards
  50 Hz: since phase 3 (M16) these destinations, and Cutoff, glide
  sample by sample between the 32-frame control updates, so a fast LFO
  gives a smooth wobble rather than a stepped one.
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

**Sonosthesia > Sound > Build the Demo Scenes for Windows
(development)** writes `Unity/Builds/Windows/SynthPlay.exe` (not in
git; 179.5 MB and under two minutes in `Unity/`; discard the settings
files the build reserialises, as for Android below). Since phase 4
(M16) the player holds the four play scenes and starts in `SynthPlay`;
the Scenes button moves between them. Run it as it is to play the
scenes outside the Editor, or from a terminal in `Unity/`:

```bash
Builds/Windows/SynthPlay.exe -soundMeasure 300 -screen-fullscreen 0 -screen-width 1920 -screen-height 1080
```

to measure for five minutes and quit ([Design](Design.md) §10.8). The
result is a line starting `M6` in the player log
(`%USERPROFILE%\AppData\LocalLow\DefaultCompany\SoundSynthesis\Player.log`)
and a JSON file in the `Measurements` folder beside it. Checked on
2026-12-14 (phase 3, M6): five minutes, 0 late events, longest frame
18.7 ms. Last checked on 2026-12-16 (phase 3, M17, rebuilt with every
phase 3 change, run with no other option, machine locked): the direct
path at 384 frames, 0 late events over 4082 sequence events and 1000
live notes (smallest margins 327 and 135 frames), longest frame 55 ms,
eight ladder notes 2.4 % of a block at one voice and 3.6 % at four.
Last checked on 2026-12-16 (phase 4, M16, the player of the four
scenes, `-soundMeasure 60` at 1920 × 1080 windowed, machine locked at
the start): the direct path at 384 frames, 0 late events over 302
sequence events and 1000 live notes (smallest margins 381 and 132
frames), 0 dropped, longest frame 19.8 ms, eight ladder notes 2.8 % of
a block at one voice and 3.7 % at four. The measurement plays in
`SynthPlay` only.

### On an Android device

The same scene as a development APK, the way to play it by touch (no
touch screen is on the development PC). Since phase 4 (M16) the APK
also holds `TouchSurface`, `VoiceSwarm` and `ScrapeTable`, reached by
the Scenes button ([§2](#moving-between-the-play-scenes)); it starts in
`SynthPlay`. **Not yet run on a device:**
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

- **The band** (9 mm): ☰ opens the settings; **Scenes** (phase 4,
  M16) opens the list of scenes; `<`, the patch name and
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

![The Modulation tab: the eight slots one below the other, each a source, a scale, a destination and an amount on one row; slot 4 is the mod wheel vibrato of the full panel's picture](Images/phase3-phone-modulation-scale.png)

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

**Build.** In the Editor, **Sonosthesia > Sound > Build the Demo Scenes
for Android (development)**. It switches the project to Android and
back, and writes `Unity/Builds/Android/SynthPlay.apk` (not in git; the
name was kept). Last built on 2026-12-16 (phase 4, M16), with the four
play scenes: succeeded, APK 51.4 MB, about ten and a half minutes with
both switches. Before that (phase 3, M17, `SynthPlay` alone): 45.5 MB,
785 s for the build itself. The build leaves changes to the URP
(mobile and PC), graphics, volume and TextMesh Pro fallback assets and
to three project settings files (`GraphicsSettings`,
`MultiplayerManager`, `ProjectSettings`), which are Unity's, not the
project's; discard them. It has not been run on a device (none was
attached at M16: `adb devices` listed nothing).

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
the Back key, and what the Status tab says about the buffer. Then the
Scenes button: move to each scene and back, and in each try several
fingers: on `TouchSurface`, three or four fingers on the pad, each its
own voice, then the resonator (a drag scrapes, a tap strikes); on
`VoiceSwarm`, nothing to play, but Back opens the list; on
`ScrapeTable`, a finger dragged on the bar while marbles roll, and
**Drop** pressed several times.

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
phone layout in Play Mode ([§12](#12-tests-that-keep-the-scenes-working)).
On 2026-12-16 (phase 3, M16, windowed Editor, machine locked), after
the scale column was added: the Modulation page at 1920 × 1080 and
1280 × 720 and the phone's Modulation tab at 2400 × 1080 (405 DPI):
nothing outside the panel or page, no overlap, the 24 slot parameters
and the 8 scales each bound once, and no slot list's text cut short
(the longest choice, Mod Wheel, has 6 units of room on the full panel
and 2.8 on the phone). Both pictures above were captured then.
On 2026-12-16 (phase 4, M16, headless Editor, machine locked), with
the Scenes button: the same three phone sizes, closed view: the band
34 units (9 mm) with its nine items, none outside the band or
overlapping; the smallest target 33.8 units; Scenes 53.3 × 34 units, its
text fitting; sixteen white keys of 34.9 to 35.1 units; the patch name
77 to 80 units wide, where "Ladder Bass" needs 73.2. The full panel at
1920 × 1080 and 1280 × 720: the header's five items inside it and apart,
Scenes 69 × 32 and 72 × 31.5. The list of scenes at each size: the
whole panel, rows 50 to 65 units, Close 72 × 40. The phone pictures of
[§2](#moving-between-the-play-scenes) were captured then.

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

![The ControlGallery scene, in Play Mode at 1920 × 1080 (phase 4, M9)](Images/phase4-gallery.png)

Every control of `Sonosthesia.Sound.UI` in its states, with no audio:
knobs in five states; the themed slider, toggle, choice and dropdown; a
keyboard at rest with its wheels; a keyboard holding four note instances
and two external notes; three envelope shapes; a scope, two meters (one
clipped) and eight voice lamps, fed a made-up signal; and since phase 4
(M9) two touch pads, each with a grid of 24 semitones (octaves
stronger, a line across the middle): one at rest, one holding three
touches made through its model (a tap, a slow drag and a fast one, each
with its trail, marks sized 0.6, 1 and 1.4 and coloured as a binding
would).

Last checked on 2026-12-16 (phase 4, M9, windowed Editor): rebuilt by
its builder (no builder change: the pads come from the UXML), captured
at 1920 × 1080 in Play Mode (above; everything fits, the pad section at
the bottom of the right column), and `SceneTests.ControlGalleryWorks`
passed. The pads respond to the mouse; with touches only on a device.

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
shape the sound in the Inspector ([§11](#11-the-inspector)).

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

## 8. VoiceSwarm

![The VoiceSwarm scene in Play Mode at 1920 × 1080: six bodies in front of the eight band bars, the band along the top](Images/phase4-voiceswarm.png)

Six spheres move on slow closed paths in a box in front of the camera
(6 m wide, 3 m high, 3 m deep). Each holds one note of an open chord
(C3, E♭3, G3, B♭3, C4, E♭4) on the Slow Pad patch, and every frame
streams four per-voice offsets from its transform:

| Body | Voice | Range |
| --- | --- | --- |
| Left to right | Pan | -1 to 1 |
| Height | Pitch | ±5 semitones |
| Depth | Level | 0 at the front, -0.7 at the back |
| Speed (smoothed over 50 ms) | Cutoff | 0 to 3 octaves; full at 3 m/s |

The paths are a function of the engine's clock, so motion and sound
share one time. Every 3 s (the first after 3 s) one body releases its
note, stays silent for 1.2 s and starts it again, so that envelope
stages and voice events show; the bodies take turns.

What comes back from the synth, through `SynthState`:

- **Scale** follows the voice's output peak, falling back over 50 ms.
- **Colour** is the envelope stage: orange attack, yellow decay, teal
  sustain, violet release, grey silent. A released body keeps showing
  its fading note until it starts again.
- **Brightness** follows the voice's cutoff, 1 kHz dark to 16 kHz bright.
- **The eight bars** behind the bodies follow the band energies (62.5 Hz
  to 8 kHz, an octave apart), -60 dB empty to 0 dB at 4 m.
- **A ring** flashes on a body when its voice starts (the
  `VoiceStarted` event), for 0.45 s.
- **The band** along the top (UI Toolkit, the theme of the synth
  panel): the scene's name, the preset walker, the voice lamps and the
  meter. Since phase 4 (M16) a **Scenes** button at its left opens the
  list of scenes ([§2](#moving-between-the-play-scenes)); Escape, or
  Back on Android, opens it too, because the band keeps desktop sizes
  on a phone (the button is about 2.5 mm there).

**How to play.** Nothing to do: open it, enter Play Mode, watch and
listen. `<` and `>` change the patch under the swarm (Slow Pad is the
one it was made for); the computer keyboard and MIDI play over it, and
their notes may steal swarm voices.

**What it needs.** Nothing beyond §1. The ranges of the mapping, the
paths' speed (`timeScale`, 0.6), the release cycle and the followers are
fields of `VoiceSwarm` on the `Synth` object; change them in the
builder to keep them.

**How it is made.** **Sonosthesia > Sound > Scenes > VoiceSwarm**
(`BuildVoiceSwarm` in `Assets/Editor/SoundSceneBuilders.cs`). The
scene's scripts, `VoiceSwarm`, `SwarmMapping` and
`VoiceSwarmTrajectory`, are in `Assets/Scenes/Sound/Demos`
(`Sonosthesia.Sound.Demos`); the builder writes the scene's three
materials into `Assets/Scenes/Sound/Materials` and uses the band
`SynthBand.uxml` of `Sonosthesia.Sound.UI.Synth`.

**How it was checked** (2026-12-16, phase 4, M8, windowed Editor,
machine unlocked). `VoiceSwarmWorks` and `VoiceSwarmLiveEqualsOffline`
passed ([§12](#12-tests-that-keep-the-scenes-working)): six active
voices, each with an output peak; the offsets at the engine those of
the bodies through the mapping; scale against peak correlated at 0.953
over 5 s; ten seconds captured live equal to the offline render of the
scene's events on both channels, nothing late. Two captures were taken
3 s apart at 1920 × 1080 and looked at: the one above, and
[a later one](Images/phase4-voiceswarm-later.png). They show the six
bodies in sustain, decay or attack colours, at sizes that differ by
voice, the bars rising from low to middle bands and falling towards the
top band, and the band with the name, Slow Pad and seven or six lamps
lit (six held notes, and one releasing in the first). A ring flash was
not caught. Nobody has listened ([Backlog](Backlog.md) §1, check 4a).
Running the builder twice was not compared.

**Limits.** The followers read the state of the last block a frame
late, at the frame rate, so a ring flashes up to a frame or two after
the note is heard. Peaks over 1 are possible (a voice before the master
gain), which gives bodies up to 2.6 times their size. The band
has no phone layout ([Backlog](Backlog.md)): use Back to reach the
list of scenes on a phone.

## 9. TouchSurface

![The TouchSurface scene in Play Mode at 1920 × 1080, three touches held](Images/phase4-touchsurface.png)

A pad fills the screen under the band of the demo scenes. Every touch
on it is a voice of its own, on the Touch Lead factory patch: putting a
finger down starts a note, moving it shapes that note, and lifting it
ends the note. Ten touches at once at most (the synth has 8 voices, so
a ninth steals the oldest).

| Touch | Voice | Range (the defaults of `SynthTouchMapping`) |
| --- | --- | --- |
| Where it starts, left to right | Note | C3 (48) at the left edge to C5 (72) at the right; rounded to the nearest semitone (`snap`) |
| Sliding left or right from there | Pitch offset | 24 semitones across the pad, continuous from the rounded start: no jump when the finger first moves |
| Height | Cutoff offset | -3 octaves at the bottom to +3 at the top; the patch's cutoff on the middle line |
| Speed | Level offset | -0.5 when still, 0 at 1.5 pad widths per second or faster |
| Left to right | Pan | -0.7 to 0.7 |

Notes start at velocity 0.8; a touch does not set velocity. The grid
shows a line per semitone, stronger at each C, and a line across the
middle. Each touch has a mark: its size follows its voice's output
peak, its colour the envelope stage (orange attack, yellow decay, blue
sustain, violet release, grey silent), and a short trail follows it.

**How to play.** Enter Play Mode and press on the pad. With a mouse
there is one touch: press, drag, release. Several fingers at once need
a touch screen, and the scene has not been built for Android yet (phase
4, M16 builds it). `<` and `>` change the patch; the computer keyboard
and MIDI also play the synth.

**The resonator** (since phase 4, M14). The band's switch, **Synth** or
**Resonator**, gives the pad to the synth or to a scraped resonator
([Design](Design.md) §2.13) on the Steel String factory patch (also
Wooden Bar and Bronze Plate, with `<` and `>`; master -12 dB). On the
resonator:

| Touch | Resonator | Range (the defaults of `ResonatorTouchMapping`) |
| --- | --- | --- |
| Press, hold and drag | A contact scraping the body: silent while still, louder and brighter the faster it moves | Speed 1 at 2 pad widths a second |
| Left to right | Where the contact is on the body | 0 to 1; the grid's lines are the quarters and the middle, where some modes have a node |
| Height | Pressure | 0.2 at the bottom to 1 at the top |
| A tap (shorter than 0.12 s, within 2 % of the width) | A strike at that x, and no contact | Strength 0.25 at the bottom to 1 at the top |

![TouchSurface on the resonator at 1920 × 1080: two touches scraping, the standing wave behind them](Images/phase4-touchsurface-resonator.png)

Four contacts at once (a fifth takes the oldest). Each touch's mark
is grey until it can no longer be a tap, then orange, sized by its
contact's excitation. Behind the marks a curve shows the standing wave
of the ringing modes (each mode's level times its shape across the
body), so a strike near an end and one in the middle draw different
shapes, and the curve dies away as the body rings out. The band shows
the resonator's presets, a **Parameters** button, four contact lamps
and its meter. **Parameters** opens its twelve controls (Body,
Excitation, Output) on one scrolling page over the pad; **Close** or
Escape (Back on Android) closes it. Switching lifts every touch on the
instrument left, which rings out.

**On a phone** (forced or chosen by size, as `SynthPlay`'s phone
layout is: [§3](#on-an-android-device)) the band is 9 mm high with
9 mm buttons, and the pad takes the rest. Since phase 4 (M16) the band starts with the
**Scenes** button ([§2](#moving-between-the-play-scenes)) and hides the
scene's title on the phone to keep the room:

![TouchSurface's phone layout at 2400 × 1080 (405 dpi simulated), three touches held](Images/phase4-touchsurface-phone.png)

On the resonator, the phone's band holds the switch, the preset walker,
**Parameters**, the four lamps and the meter, and the parameters page
scrolls under a 9 mm Close button:

![The resonator's parameters on the phone layout, 2400 × 1080 at 405 dpi](Images/phase4-touchsurface-resonator-phone.png)

**What it needs.** Nothing beyond §1. The mapping is the
`touchMapping` field of the `SubtractiveSynthPanel` on the `Touch
Surface` object; its fields are `lowestNote`, `semitonesAcross`,
`snap`, `cutoffOctaves`, `stillLevel`, `fullSpeed`, `panRange` and
`velocity`. The resonator is the `Resonator` object (a
`ResonatorGenerator` with its `SynthPresets`), named by the panel's
`resonator` field; its mapping is `resonatorMapping` (`fullSpeed`,
`pressureRange`, `tapSeconds`, `tapDistance`, `strikeRange`). Change
them in the builder to keep them.

**How it is made.** **Sonosthesia > Sound > Scenes > TouchSurface**
(`BuildTouchSurface` in `Assets/Editor/SoundSceneBuilders.cs`). Any
panel whose document has a `TouchPad` named `pad` makes a
`SynthTouchSurface` (in `Sonosthesia.Sound.UI.Synth`) for it; the
documents are `SynthTouchSurface.uxml` and, on a phone,
`SynthTouchSurfaceCompact.uxml`, chosen by a `SynthLayoutChooser`.
With a `resonator` set, the panel also makes a `TouchInstrumentSwitch`
and, on the resonator, a `ResonatorTouchSurface` ([Design](Design.md)
§2.8).

**How it was checked** (2026-12-16, phase 4, M10, windowed Editor,
machine unlocked before and after). `SceneTests.TouchSurfaceWorks`
passed ([§12](#12-tests-that-keep-the-scenes-working)), and the four
`SynthTouchSurfaceTests` of `PlayTests` with it (`Sonosthesia.Sound.PlayTests`:
the mapping, three touches read back from the voices, and five seconds
of three moving touches live equal to offline). The layout was read in
Play Mode at 1920 × 1080 (full) and, forced to Compact with a simulated
DPI, at 2400 × 1080 (405 dpi), 2340 × 1080 (396) and 1600 × 720 (270):
no element of the band outside the panel, none overlapping another; on
the phone sizes the band and its buttons 9.0 mm (8.9 mm high at
1600 × 720, from rounding to pixels); the pad 92.6 % of the height on
the desktop and 84.4 to 84.8 % on the phones. The captures above were
taken with three touches held through the pad's entry points (the
mouse and fingers were not used) and looked at: three blue sustain
marks of different sizes, a trail on the one that moved, three lamps
lit, the meter up, the C4 line at the centre. Nobody has played it or
listened ([Backlog](Backlog.md) §1, check 4b).

**The resonator, how it was checked** (2026-12-16, phase 4, M14,
headless Editor, machine locked; the scene rebuilt by its builder).
`SceneTests.TouchSurfaceWorks`, extended to the resonator, passed, and
the four `ResonatorTouchSurfaceTests` of `PlayTests` (the mapping, the
pad's tap rule put back, touches as contacts and a tap as a strike
live, and the switch ending the touches of the instrument left). The
layout was read in Play Mode by script on both instruments, the overlay
open: at 1920 × 1080 nothing outside or overlapping, buttons 40 units,
the knobs 76, the pad 92.6 %; forced to Compact at 2400 × 1080 (405
dpi), 2340 × 1080 (396) and 1600 × 720 (270), nothing outside or
overlapping, every button 33.8 to 34 units (8.9 to 9.0 mm), the knobs
76 units (20 mm), the page scrolling under a 34-unit scroll bar, the
pad 84.4 to 84.8 %. That check found the patch name squeezed to "…" on
the phone; the lamps' own minimum width was the cause, and the
resonator's name now has 76 units for the 67 "Steel String" needs. The
two captures above were taken then (two touches moved by script, one
strike) and looked at: on the desktop, the switch on Resonator, Steel
String, two of four lamps lit, two orange marks with their trails, and
the wave largest near the strike at the left; on the phone, the
overlay with Body and Excitation, Close and the scroll bar. Nobody has
played or heard it ([Backlog](Backlog.md) §1, checks 4c and 4d).

**Limits.** On a phone, 24 semitones across the pad are 6.2 mm each,
narrower than a fingertip: aiming at a note is hard, sliding is not
(owner check 4b). The marks are drawn at the frame rate from the state
of the last block. A touch that leaves the pad is held at its edge
until it lifts. On the resonator, a contact begins only when the touch
can no longer be a tap (0.12 s, or 2 % of the width moved), so the
first moment of a drag is not heard; the standing wave uses the
string's mode shapes for the bar and the plate too, as the excitation
does ([Design](Design.md) §2.13).

## 10. ScrapeTable

![The ScrapeTable scene in Play Mode at 1920 × 1080: marbles landing and rolling on the bar, one flashing at its strike, the standing wave above the bar and the band energies behind](Images/phase4-scrapetable.png)

Objects in a scene play the scraped resonator ([Design](Design.md)
§2.13), on the Wooden Bar factory patch (also Steel String and Bronze
Plate, with `<` and `>`; master -12 dB). A wooden bar lies on a table
in front of the camera. Two kinds of objects play it:

| What | Resonator | Range (the defaults of `ScrapeTableMapping`) |
| --- | --- | --- |
| A pointer pressed on the bar and dragged (the mouse, or a finger) | A contact, from the moment it touches the bar: its place along the bar is the position, the speed of its hit point the scraping speed | Speed 1 at 0.8 m/s; pressure 1 on the bar's centre line, 0.3 at its long edges |
| Lifting the pointer, or dragging it off the bar | The contact ends | |
| A marble landing on the bar (**Drop** drops three, from 0.2 to 0.5 m, each rolling along the bar at 0.03 to 0.15 m/s) | A strike at the place it lands, timed from the physics step it landed in | Strength from the impulse: 1 at 0.04 N·s, nothing below 0.002 N·s |
| A marble rolling or sliding on the bar, once it has stayed on it 0.12 s | A contact: its speed along the bar is the scraping speed, the force pressing it on the bar against its weight the pressure | Speed 1 at 0.15 m/s; pressure 0.3 unloaded to 1 at its weight. A marble slower than 0.01 m/s starts no contact, and one still for 0.3 s ends its own |

Four contacts touch at once. A pointer comes first: with all four
taken, the marble that has been still longest gives up its contact.
Twelve marbles at most (a drop beyond that removes the oldest);
**Clear** removes them all. Marbles that roll off the bar fall on the
table and are no longer heard.

Back from the resonator, through its `ResonatorState`: a blue line
above the bar draws the standing wave of the ringing modes (each mode's
level times its shape along the bar), so a strike near an end and one
in the middle draw different shapes; eight bars behind the bar follow
the eight band energies, lowest on the left; a marble flashes orange at
the `Struck` event of its own strike, when the engine plays it, not
when physics finds it; a mark at each pointer's hit point grows with its
contact's excitation. The band shows the presets, four contact lamps
(lit by each contact's excitation, so a slowly rolling marble's lamp is
dim), **Drop**, **Clear** and the meter.

**How to play.** Enter Play Mode, press **Drop** a few times and listen
to the landings, then press on the bar and drag along it: slowly, fast,
near an end, in the middle. Marbles keep rolling for a few seconds
after they land (PhysX has no rolling resistance; the marbles' spin is
damped instead) and scrape as they go.

**What it needs.** Nothing beyond §1. The fields are on the
`ScrapeTable` component of the `Resonator` object: `mapping`
(`fullSpeed`, `pressureRange`, `fullImpulse`, `minImpulse`,
`slideFullSpeed`), and under *Marbles* `dropCount`, `maxMarbles`,
`dropHeight`, `rollSpeed`, `settleSeconds`, `stillSpeed`,
`stillSeconds` and `seed`. Change them in the builder to keep them.

**How it is made.** **Sonosthesia > Sound > Scenes > ScrapeTable**
(`BuildScrapeTable` in `Assets/Editor/SoundSceneBuilders.cs`): the
camera, a light, the table and the bar (a box collider 1.2 m long with a
physics material of bounciness 0.4), an inactive marble template (a
sphere 24 mm across, 10 g, continuous collision detection), the wave
line, four pointer marks, the eight band bars, the `Resonator` object
(`ResonatorGenerator`, its `SynthPresets`, a `ResonatorState` with the
band energies on, and the `ScrapeTable`), and the band (`Scrape Band`,
a `ResonatorPanel` on `Demos/ScrapeTableBand.uxml`, whose `stage`
element fills the screen under the band and takes the pointers). The
scripts are in `Assets/Scenes/Sound/Demos` (`Sonosthesia.Sound.Demos`):
`ScrapeTable`, `ScrapeMarble`, `ScrapeTableMapping`. How the strikes
are timed is in [Design](Design.md) §9.4.

**How it was checked** (2026-12-16, phase 4, M15, headless Editor,
machine locked before and after). The scene was built by its builder.
The three `SceneTests` of `Sonosthesia.Sound.Demos.Tests` passed
([§12](#12-tests-that-keep-the-scenes-working)), and the four
`ScrapeTableOfflineTests` (the three mappings, and that physics steps
timed from the previous frame keep their spacing). In the last run: a
touch dragged along the bar through the band's stage was a contact from
its first frame whose position followed it in 60 of 60 frames, with
excitation 0.87 and output peak 0.21; a drop gave six strikes, each
heard as a `Struck` event and flashed; two marbles dropped 12 ms of
physics apart at a physics step of 4 ms and 15 frames a second were
struck 576 samples apart, at the frames they were sent for; ten seconds
of drops, rolling marbles and a pointer, live, equal the offline render
of the events sent, bit for bit, nothing late. (Before a fix, three of
nine runs of that test had one contact's end about 400 ms late: the
test lifted its pointer after the generator had sent the frame's
events, so the end went with the next frame, after a stall; the table
now sends every contact end from its own `Update`,
[Design](Design.md) §9.4.) The picture above was
captured with three marbles dropped every 1.2 s and a pointer moved by
script, and looked at: marbles landing, rolling and falling off the
end, one flashing, the pointer's mark, a wave with its largest swing
left of centre, the band energies. Nobody has played it or heard it
([Backlog](Backlog.md) §1, check 4e).

**Limits.** The band is a desktop band: the scene has no phone layout
and has not been laid out at phone sizes, though the Android build holds
it (M16). Its **Scenes** button is about 2.5 mm on a 6.5-inch phone;
Escape, or Back on Android, opens the list of scenes as well. A strike is heard up to one frame plus the latency after the
physics step it was found in: timing it from the step keeps the spacing
of landings, not their absolute delay. A rolling marble's scraping speed
is read from its physics step, not from its rolling contact's slip: a
marble rolling without slipping scrapes as one sliding does. The wave
uses the string's mode shapes for the bar and the plate too, as the
excitation does ([Design](Design.md) §2.13).

## 11. The Inspector

![The generator's Inspector in Play Mode](Images/phase2-inspector.png)

Not a scene, but a third way to see the same panel. Select the object
with the `SubtractiveSynthGenerator` in any scene: its Inspector is the
synth panel without the keyboard. In Edit Mode it edits the stored
patch, with undo. In Play Mode it shows and changes the live values, and
the lamps, scope and meter run. Since stage C it has the effects section
too, each effect on a row of its own, and since stage D the two pages,
the Modulation page with each slot's row wrapped (source, scale since
phase 3, M16, and destination, then the amount). The picture predates
all three, and none
has been seen on screen (an Inspector capture crashed the Editor in an
earlier phase); the Inspector tests pass with every parameter bound.

## 12. Tests that keep the scenes working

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

On 2026-12-16, at the close of phase 3 (windowed Editor, machine
locked): core 355, UI 68, MIDI 21 and Probe 15 passed; of
`PlayTests`, `SceneTests` (6) and the golden renders (3) passed, and
the live tests were not run (they need the machine unlocked;
[Backlog](Backlog.md) item 22).

At the close of phase 4 (M17, 2026-12-16, headless Editor, machine
unlocked, `LogonUI` absent before and after): core 491, `PlayTests` 81
(every live test, `SceneTests` 7 and `NotesAcrossResetTests` among them:
the first whole run since phase 3's M7), UI 83, MIDI 21, Probe 15 and
`Demos.Tests` 17 all passed, so every current scene opened, played and
passed its checks.

During phase 4 (2026-12-16, windowed Editor; the live tests with the
machine unlocked), at M16 (headless Editor, machine unlocked from 14:33 UTC):
`Sonosthesia.Sound.Demos.Tests` 17 passed, the first whole pass with
the machine unlocked (`SceneMenuSwitches` added, every live test of
`VoiceSwarm` and `ScrapeTable` passing); with the machine locked before
that, `SceneMenuSwitches` passed twice, the package's `SceneTests` 7 of
7 and UI 83; at M15 (headless Editor, machine locked):
`Sonosthesia.Sound.Demos.Tests` 16 passed (the three `ScrapeTable`
scene tests and the four `ScrapeTableOfflineTests` with the nine of
M8, `SixVoicesStreamedLiveEqualOffline` included this time); at M14
(headless Editor, machine locked): UI 83,
`ResonatorTouchSurfaceTests` 4 and `SceneTests` 7 of 7 (`TouchSurfaceWorks`
with the resonator); `PlayTests` 72 of 81 in one run, the nine failures
all live timing tests (events late, the locked Editor's stall of
[Design](Design.md) §10.8), three of which passed when run alone, and
`NotesAcrossResetTests.HeldNotesContinueAcrossAnAudioReset`, which fails
in the headless Editor on its computer-keyboard note only (the Input
System device), owed a windowed run; `Demos.Tests` 8 of 9, the ninth
(`SixVoicesStreamedLiveEqualOffline`) equal bit for bit with nothing
late but 184 to 200 rendered frames where it asks for more than 200
(about 30 frames a second, locked); at M13 (headless, locked):
`ResonatorHostTests` 5 (live, contacts and strikes equal offline on both
paths), `ResonatorPatchTests` 8, UI 83 (`ResonatorPanelTests` 5), MIDI
21, core 491, and, after the extraction of the shared host with no test
changed, `PlayTests` 62 of 64 (the other two live timing tests, locked),
UI 78, MIDI 21, `Demos.Tests` 9; at M12 (headless Editor): the 25 tests of the category `P4M12` (`ScrapedResonatorTests`: the resonator offline, with signals Z5 and Z6 of the zipper measure), `P4M11` again, and core 491; at M11: `P4M11` 12 and core 466; at M10: the five tests of the category `P4M10` (the four `SynthTouchSurfaceTests` and `SceneTests.TouchSurfaceWorks`), UI 78 and `SceneTests` 7 of 7; at M9: UI 78 (the touch pad's ten tests) and `SceneTests.ControlGalleryWorks`; at M8: `Sonosthesia.Sound.Demos.Tests` 9 passed (the
scene tests of `VoiceSwarm` among them), UI 68, and `PlayTests` 58 of 59 (`SceneTests` all passed; `DirectPathTests.ThreadProducerSurvivesInstanceChurn` failed twice after an Editor restart, though no runtime code had changed since it passed at M7: [Backlog](Backlog.md) §7);
at M7, core 452 (and the two timing tests that fail now and then,
[Backlog](Backlog.md) §7) and MIDI 21. The table gives the counts of the
close of phase 4.

| Assembly | Count on 2026-12-16 (end of phase 4) | What it covers |
| --- | --- | --- |
| `Sonosthesia.Sound.Tests` | 491 | Primitives, effects, modulation and expressions (with the scale sources and the smooth destinations of phase 3, M16), unison and its SIMD lanes, the limiter, the spare slot, aliasing, and the engine, offline; since phase 4, ramp events, per-voice offsets, the zipper measure (Z1 to Z6), voice state and events, band energies, the modal bank, the exciter and the scraped resonator |
| `Sonosthesia.Sound.PlayTests` | 81 | The live generator: live equal to offline (also with all effects on, and with modulation slots and expressions sent every frame, both channels), no allocation on the audio thread, the monitor; patches and presets; the golden renders (Edit Mode); the direct path and MIDI on its own thread (phase 3, M7, M8); notes across an audio reset (M12); since phase 4, streams and their capacity, `SynthState`, the resonator's host and patches, the touch surface; the scenes (`SceneTests`, below). The live ones enter Play Mode themselves, in an empty scene or the scene under test. They pass in a headless Editor and in a windowed one with or without focus (phase 3, M1, M3); with the machine locked, the Editor stalls and four of them fail on late events (phase 3, M6; [Design](Design.md) §10.8) |
| `Sonosthesia.Sound.UI.Tests` | 83 | The controls' models, the binding (knobs, choices, toggles, dropdowns, sliders, envelopes), the modulation table, expression from keyboard drags, the preset bar, the assembly boundaries; the phone layout (keyboard ranges that are not whole octaves, the key count, the layout chooser, the compact binding, the overlay over held notes); since phase 4, the touch pad, the touch surface's mappings, the resonator's panel and binding |
| `Sonosthesia.Sound.Midi.Tests` | 21 | The MIDI parser and mapper; since M8, that they allocate nothing per message, and the cost of reading RtMidi's port list |
| `Sonosthesia.Sound.Probe.Tests` | 15 | The probe and the comparison kernels (ignored when the native DLLs are absent) |
| `Sonosthesia.Sound.Demos.Tests` (`Assets/Scenes/Sound/Demos/Tests`, since phase 4) | 17 (phase 4, M16) | The demo scenes of phase 4 and their scripts: the swarm's streams offline and live (M4), the scrape table's mappings and strike timing offline (M15), `SceneTests` for `VoiceSwarm` and `ScrapeTable`, and the scene menu across the four play scenes (M16) (below). The live ones enter Play Mode themselves; run them with the machine unlocked |

**`SceneTests`** (in `Sonosthesia.Sound.PlayTests`, run with the suite)
has one test per current scene: `SynthPlayWorks`,
`SynthWorldSpaceWorks`, `SubtractiveSynthWorks`, `ProbeWorks`,
`ControlGalleryWorks`, `TouchSurfaceWorks` (phase 4, M10: its scripts
are in the packages, so it is here); and `SynthPlayCompactWorks`, which plays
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
| `TouchSurface` | The synth reports blocks; the panel made a touch surface and binds no unknown name; the pad is at least 80 % of the panel's height; three touches sent to the pad as touch pointer events (fingers 0 to 2) start three distinct voices that become active; lifting them forgets them, and 1.5 s later none of them sounds. Since M14, the resonator: chosen in the switch, a touch dragged across the pad for 60 frames (finger 5) is a contact whose excitation peak is above 1e-4, and the standing wave is drawn (97 points); lifting it ends the contact; a tap is one strike and no contact; the overlay binds each of the twelve parameters once, and Back closes it; choosing the synth gives it the pad again |

The scenes of phase 4 whose scripts are in `Assets/` have their own `SceneTests`, in
`Sonosthesia.Sound.Demos.Tests`, because their scripts are in
`Sonosthesia.Sound.Demos`, an assembly of `Assets/` that a package
cannot reference. They work the same way (no error logged, checks after
60 frames):

| Test | Checks |
| --- | --- |
| `VoiceSwarmWorks` | Six active voices, each the note of its body, each with a non-zero output peak; for each body, the four offsets it sent equal the mapping of its place and speed, the generator holds exactly those, and the voice's published pan and sounding pitch match them within 0.15 and 0.6 semitone; over 5 s, the bodies' scales against their voices' peaks correlate above 0.8 and vary by more than a fifth of a body; at least one release and one ring flash; band energies arrive; no voice event lost |
| `VoiceSwarmLiveEqualsOffline` | The scene's synth restarted to capture and record; ten seconds of the swarm, live, equal the offline render of the events it sent, both channels, bit for bit; no event late, dropped or refused; at least two releases |
| `ScrapeTableWorks` | A touch (finger 7) dragged along the bar for 60 frames through the band's `stage` is a contact from its first frame, whose position reads back within 0.01 of the bar under it in at least 55 frames, with excitation and output above 1e-4 and its mark shown; lifting it ends the contact; **Drop** gives at least three strikes, three `Struck` events and a flash; six more marbles rolling on the bar never hold more than four contacts, a pointer put down among them still gets one, and 2.5 s later no still marble holds one; no event late |
| `ScrapeTableStrikesKeepTheirPhysicsSteps` | With a physics step of 4 ms and 15 frames a second, two marbles dropped to land 12 ms apart are struck 576 samples apart (within one), at the frames they were sent for; in every collision callback `Time.time` equals `Time.fixedTime`; no event late |
| `ScrapeTableLiveEqualsOffline` | The resonator restarted to capture, record and write margins; ten seconds of three drops and a pointer scraping from 1 s to 4 s, live, equal the offline render of the events sent, both channels, bit for bit; nothing late or dropped (a late event is named with its neighbours and the place that sent it) |
| `SceneMenuSwitches` (M16) | From `SynthPlay`, through each scene's `SceneMenu`: the list has the four entries, the Scenes button is at least 32 units high, `backOpens` is set in `VoiceSwarm` and `ScrapeTable` only; the open list is as wide as the document, with four rows of at least 40 units, one marked current; Back closes it, and choosing the current scene only closes it; choosing the next scene loads it (`TouchSurface`, `VoiceSwarm`, `ScrapeTable`, then `SynthPlay` again), whose generators report blocks while the previous scene's are gone; no error logged |

The tests do not look at the picture or listen to the sound: whether a
scene draws and sounds right is still checked by opening it (§13).

## 13. Keeping this page current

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
