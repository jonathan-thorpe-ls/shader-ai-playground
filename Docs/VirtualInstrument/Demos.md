# Virtual Instrument - Demos

The section's demo scenes. Phase 1 is in progress: its first two
scenes exist; the other two are still to be built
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
3. [2 Hold And Twist](#3-2-hold-and-twist)
4. [Scenes of other sections](#4-scenes-of-other-sections)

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
| `2 Hold And Twist.unity` | Scene 2 |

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
same day, at the first checkpoint: fine. Built again on 2026-12-19
for M8, which moved its status lines into the overlay's
`IDemoStatus`; its tests passed again.

## 3. 2 Hold And Twist

`Unity/Assets/Scenes/VirtualInstrument/Phase1/2 Hold And Twist.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 1 > 2 Hold And
Twist* (or *Create All*). Open it and press Play: it plays by itself
until the mouse takes over.

**What it shows.** A puck (sharpness 0.5, hardness 0.5, 0.2 kg) is
pressed into a pad, a touch volume (note 62, sharpness 0.3, hardness
0.6), and held. Every 5.5 s, after a second's lead-in, the puck comes
down at a slant (about 0.7 m/s, at 44°), is held for 3.5 s and is
lifted off, each time faster than the time before:

1. **Press**: from 0.5 cm deep to 3 cm and back, with no other
   movement; lifted at 0.06 m/s.
2. **Slide**: held 1.5 cm deep, slid 50 cm along the pad and back;
   lifted at 0.3 m/s.
3. **Twist**: held 1.5 cm deep, turned a quarter turn one way and
   then the other; lifted at 0.8 m/s.
4. **Together**: the three at once; lifted at 2 m/s.

The four play on the **bowed glass**; then the bench rests 3.5 s, so
that the last release ends before the patch changes, and plays them on
the **breath**, and so on.

The path: the pad's touch source writes the `touch` channel; the
gesture map, with the default touch mapping, writes the `gestures`
channel; the gesture voices play it on the wavetable instrument,
streaming the changing fields (pressure, motion, twist, damping,
position) to the note while it is held. The puck flashes at each
gesture. The overlay shows the patch, the gesture and its phase, the
form of the streamed values, the touch's fields, the gesture's ten
fields and the level of each voice.

**With the mouse** (the Input System): press on the pad to put the
puck down where the pointer is, and drag to slide it; hold Shift to
press it deeper; Q and E (or the wheel) turn it; let go to lift it,
with Space held to lift it fast. 1 and 2 choose the glass or the
breath, P switches the streamed values between ramped and predicted
(spike S4), R gives the puck back to the script.

**What to listen for** (the second checkpoint, [Backlog](Backlog.md)
§1): on the glass and the breath, do pressure, movement and twist feel
like one continuous gesture; which way should `lift` act (as built, a
faster lift lengthens the release on both); is anything among the ten
fields not heard; and is the ramped or the predicted form better for a
held gesture.

**What the gestures are, and what the synth did**, as the test read
them (one pass on each patch, 2026-12-19;
`Unity/Temp/VirtualInstrument/2 Hold And Twist.txt`). The fixed
fields are the same in every gesture, as every descent is: energy
0.43, hardness 0.57, brightness 0.60.

| Gesture | Changing fields | Lift | Glass | Breath |
| --- | --- | --- | --- | --- |
| Press | pressure 0.17 to 1 and back; damping up to 0.63 | 0.03 | level 0.18 at the end of the hold, 0.40 at full pressure | 0.18, 0.32 |
| Slide | pressure 0.5; motion up to 0.45; position x from −0.63 to 0.62 | 0.15 | | |
| Twist | pressure 0.5; twist from −1 to 1 | 0.40 | pitch 61.04 to 62.96 | table position 0.44 to 0.71 |
| Together | all of them | 1.00 | level 0.19, 0.40; pitch 61.03 to 62.96 | 0.23, 0.62 |

The level is the peak of the note's own signal, before the effects.
The default touch mapping reads the depth for damping as well as for
pressure (as it reads the force of a collision), so a deeper press
also damps the note a little: the glass's level falls by 0.13 of its
factor at full depth, and its release shortens.

**Tests** (`HoldAndTwistTests`, `Sonosthesia.VirtualInstrument.SceneTests`):
the scene as the builder makes it; the bench's schedule (in the pad
only while held, clear of it while waiting and returning, no jump, the
depth, slide and turn of each gesture, the lifts faster each time);
and the scene played live in Play Mode (the test enters it) for one
pass on each patch, about 50 s: one gesture and one note a hold,
released as the puck lifts, the pad's pitch; the press reaches full
pressure and comes back, does not slide or turn, and is louder pressed
by more than 1.3 times; the slide moves across the pad; the twist
reaches both ends; the lifts rise to 1; the glass's pitch is bent by
more than 1.5 semitones. A capture and the readings go to
`Unity/Temp/VirtualInstrument`.

**Last checked** 2026-12-19, on the Mac in the shared windowed Editor:
the three tests passed; the capture was looked at (the overlay, the
whole pad right of it, the turned puck pressed into the pad). The
mouse was not tried: no test drives it. Passed by the owner the same
day, at the second checkpoint.

## 4. Scenes of other sections

Two scenes of other sections show the two ends of what this section
joins:

- [`ScrapeTable`](../Sound/Demos.md) (Sound): physics contacts that
  play the scraped resonator, each strike at the sample of its physics
  step, with no channel between them.
- `1 Strike Detail` and `2 Touch Detail`
  ([Control Channels Demos](../ControlChannels/Demos.md) §8): the
  contact detail this section's mapping reads, with no sound.
