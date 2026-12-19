# Virtual Instrument - Demos

The section's demo scenes. Phase 1 is in progress: its first scene
exists; the other three are still to be built
([plan](Phase1-ContactsToNotes.md) §5.5).

The scenes are under `Unity/Assets/Scenes/VirtualInstrument`, one
subfolder per phase, made by a builder in
`Unity/Assets/Editor/VirtualInstrument` (change the builder, not the
scene) and opened by tests in `Unity/Assets/Tests/VirtualInstrument`.
Their scripts are in `Unity/Assets/Scenes/VirtualInstrument/Demos`
(`Sonosthesia.VirtualInstrument.Demos`).

## Contents

1. [Building the scenes](#1-building-the-scenes)
2. [1 Strike Bench](#2-1-strike-bench)
3. [Scenes of other sections](#3-scenes-of-other-sections)

## 1. Building the scenes

*Sonosthesia > Virtual Instrument > Phase 1 > Create All* writes, in
`Unity/Assets/Scenes/VirtualInstrument/Phase1`:

| Folder or file | Holds |
| --- | --- |
| `Patches` | The four patches (JSON), adapted copies of factory patches. Written by hand, not by the builder |
| `Responses` | The four responses, from `VirtualInstrumentPhase1Patches` |
| `Mappings` | `DefaultCollision` and `DefaultTouch`, from `GestureMappings` |
| `Materials` | The scenes' materials |
| `1 Strike Bench.unity` | Scene 1 |

*Write Responses And Mappings* writes the assets alone; a response or
a mapping asset keeps its GUID when written again, so an edit made in
its Inspector is lost on the next build: change the code instead.

Every scene plays the wavetable instrument of the sound engine, with
its hearing safety (it has no switch), at the level of the patch. It
needs an audio output and the factory wavetables
(`Unity/Assets/Wavetables/FactoryWavetables.asset`, written by the
sound section's `WavetablePlay` builder).

## 2. 1 Strike Bench

`Unity/Assets/Scenes/VirtualInstrument/Phase1/1 Strike Bench.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 1 > 1 Strike Bench*
(or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** One steel ball strikes one bar (note 64) every
0.7 s, after a second's lead-in. Each run of seven strikes sweeps one
quantity, the others at their middle:

1. **The incidence**: the ball's path from 15° to the bar's surface
   (grazing) to 90° (perpendicular), at 1.5 m/s.
2. **The striker**: from a palm (sharpness 0, hardness 0.1) to a nail
   (sharpness 1, hardness 1).
3. **The mass**: from 0.02 to 1 kg, at the same speed.

The 21 strikes are played on the **struck bar**, then again on the
**plucked string**, and so on. The ball moves with no gravity, straight
at the bar, so every strike is the same each time; it bounces off and
is put away under the floor. The scene lowers the bounce threshold to
0.2 m/s while it plays, so that grazing strikes bounce too.

The path: the bar's collision source writes the `collision` channel;
the gesture map, with the default mapping, writes the `gestures`
channel (at most eight streams, stealing the oldest); the gesture
voices play it on the wavetable instrument with the patch's response.
The bar flashes at each gesture, brighter for more energy. The
overlay shows the patch and the step of the sweep, the latest
contact's fields, the latest gesture's ten fields (fixed fields in
orange, changing in blue, `lift` in violet, set when the contact
ends), and the level of each voice over the last two seconds.

**What to listen for** (the first checkpoint, passed on 2026-12-19): on the struck bar and on the plucked string, is a nail different
from a palm; is a grazing strike different from a perpendicular one;
does a heavier striker sound heavier, and not only louder.

**What the gestures are**, as the test read them (one pass on the
struck bar, 2026-12-19; `Unity/Temp/VirtualInstrument/1 Strike Bench.txt`):

| Sweep | From | To |
| --- | --- | --- |
| Incidence, 15° to 90° | energy 0.26, hardness 0.48, brightness 0.79 | energy 0.51, hardness 0.67, brightness 0.50 |
| Palm to nail | hardness 0.00, brightness 0.10 | hardness 0.95, brightness 0.90 |
| Mass, 0.02 to 1 kg | energy 0.21 | energy 0.95 |

A grazing strike has less energy, as the default mapping reads the
momentum along the normal, and more brightness, as it slides. A palm's
hardness is 0 because the geometric mean of the four hardness terms is
0 when one of them is.

**Tests** (`StrikeBenchTests`, `Sonosthesia.VirtualInstrument.SceneTests`):
the scene as the builder makes it; the bench's schedule; and the scene
played for one pass in Play Mode (the test enters it), live, with each
strike's gesture read at its begin: every strike one gesture and one
note, none left unplayed, the bar's pitch, hardness up with the
incidence and from palm to nail, brightness down with the incidence
and up to the nail, energy up with the mass. A capture and the
readings go to `Unity/Temp/VirtualInstrument`.

**Last checked** 2026-12-19, on the Mac in the shared windowed Editor:
the three tests passed; the capture was looked at (the overlay, the
bar clear of it, the ball in flight). Listened to by the owner the
same day, at the first checkpoint: fine.

## 3. Scenes of other sections

Two scenes of other sections show the two ends of what this section
joins:

- [`ScrapeTable`](../Sound/Demos.md) (Sound): physics contacts that
  play the scraped resonator, each strike at the sample of its physics
  step, with no channel between them.
- `1 Strike Detail` and `2 Touch Detail`
  ([Control Channels Demos](../ControlChannels/Demos.md) §8): the
  contact detail this section's mapping reads, with no sound.
