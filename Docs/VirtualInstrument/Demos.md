# Virtual Instrument - Demos

The section's demo scenes: the four of Phase 1, finished on
2026-12-19 ([plan and log](Done/Phase1-ContactsToNotes.md)).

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
4. [3 Bars And Strikers](#4-3-bars-and-strikers)
5. [4 Mapping Comparison](#5-4-mapping-comparison)
6. [Scenes of other sections](#6-scenes-of-other-sections)

## 1. Building the scenes

*Sonosthesia > Virtual Instrument > Phase 1 > Create All* writes, in
`Unity/Assets/Scenes/VirtualInstrument/Phase1`:

| Folder or file | Holds |
| --- | --- |
| `Patches` | The four patches (JSON), adapted copies of factory patches. Written by hand, not by the builder |
| `Responses` | The four responses, from `VirtualInstrumentPhase1Patches` |
| `Mappings` | `DefaultCollision` and `DefaultTouch`, from `GestureMappings`; `HeavyIsDark`, scene 4's second mapping, from the builder |
| `Materials` | The scenes' materials |
| `Takes` | `StrikeBench.json`, the take scene 4 plays: written by the live test of scene 1 (to `Unity/Temp/VirtualInstrument/StrikeBench.take.json`) and copied here by hand, so the builder does not write it |
| `1 Strike Bench.unity` to `4 Mapping Comparison.unity` | The four scenes |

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

## 4. 3 Bars And Strikers

`Unity/Assets/Scenes/VirtualInstrument/Phase1/3 Bars And Strikers.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 1 > 3 Bars And
Strikers* (or *Create All*). Open it and press Play: it plays by
itself until the mouse takes over.

**What it shows.** Everything together: five bars on two rails, each
a collision source with its own pitch (60, 62, 64, 67 and 69, the
longest lowest; sharpness 0.5, hardness 0.8), and four strikers under
gravity, each a body with its own contact profile:

| Striker | Size | Sharpness, hardness | Mass |
| --- | --- | --- | --- |
| Nail | 3 cm | 1, 1 | 0.03 kg |
| Palm | 9 cm | 0, 0.1 | 0.4 kg |
| Heavy | 7 cm | 0.5, 0.8 | 1 kg |
| Light | 4.5 cm | 0.5, 0.5 | 0.02 kg |

Every 0.6 s, after a second's lead-in, the dropper lets the next
striker fall 30 cm onto a bar, along a melody of twelve drops over
the five bars, at the centre of the bar or 6 cm either side. The
first strike of a drop is the same each time it comes round; what
follows (rebounds, a roll onto the next bar, a striker resting on a
bar when another lands) is physics, and each contact is a note. The
scene lowers the bounce threshold to 0.2 m/s while it plays.

The path is scene 1's, with the default collision mapping: each bar's
collision source writes the `collision` channel; the gesture map
gives each gesture the pitch of the bar hit; the gesture voices play
it on the **struck bar**. The bar flashes at each gesture. The
overlay shows the patch, the drop, the latest contact's fields, the
latest gesture's ten fields and the level of each voice.

**With the mouse** (the Input System): press on a striker to pick it
up; it follows the pointer 15 cm above the bars, through a spring,
with no gravity, and the dropper passes over it; let go to throw it.
1 and 2 choose the struck bar or the plucked string; R puts every
striker back on the dropper.

**What to listen for** ([Backlog](Backlog.md) §1): is it an
instrument.

**What the first strikes are**, as the test read them (21 drops,
2026-12-19; `Unity/Temp/VirtualInstrument/3 Bars And Strikers.txt`).
Every striker's first contact came 0.20 to 0.24 s after its drop, on
the bar it was dropped on, at that bar's pitch:

| Striker | Energy | Hardness | Brightness |
| --- | --- | --- | --- |
| Nail | 0.35 | 0.95 | 0.90 |
| Palm | 0.82 | 0.00 | 0.10 |
| Heavy | 1.00 | 0.75 | 0.50 |
| Light | 0.28 | 0.67 | 0.50 |

The 21 drops made 96 contacts, so 96 gestures and 96 notes, none
unplayed: rebounds and rolls are notes too.

**Tests** (`BarsAndComparisonTests`, `Sonosthesia.VirtualInstrument.SceneTests`):
the scene as the builder makes it (the bars' pitches, endpoints and
profiles, the strikers' masses and profiles, the mapping and the
response); the dropper's schedule (the strikers in turn, every bar,
each striker on more than one bar); and the scene played live in Play
Mode (the test enters it) for 21 drops, about 15 s. The test finds
each drop's first contact by the striker's endpoint in the contact's
`actor` field, and pairs each contact with the gesture that began in
the same step: every contact a gesture and a note, none unplayed; at
least 9 drops in 10 first hit the bar they fell on and are heard at
its pitch; the nail harder and brighter than the palm; the heavy
striker stronger than the light. A capture and the readings go to
`Unity/Temp/VirtualInstrument`.

**Last checked** 2026-12-19, on the Mac in the shared windowed Editor:
the three tests passed; the capture was looked at (the overlay, the
five bars right of it, the four strikers on and above them). The mouse
was not tried: no test drives it.

## 5. 4 Mapping Comparison

`Unity/Assets/Scenes/VirtualInstrument/Phase1/4 Mapping Comparison.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 1 > 4 Mapping
Comparison* (or *Create All*). Open it and press Play: it plays by
itself.

**What it shows.** The same contacts heard three ways. A take of 14
strikes recorded from scene 1 (`Takes/StrikeBench.json`: the sweep
from a palm to a nail, then the mass from 0.02 to 1 kg, 0.7 s apart)
is played into the `collision` channel again and again, with a gap of
2 s, and each pass goes through the next lane, a mapping and a
response, set in the gap:

1. **Default, struck bar**: the default collision mapping, the struck
   bar's response.
2. **Heavy is dark, struck bar**: the default mapping with brightness
   the mean of the striker's sharpness and the inverse of its mass, so
   a heavier striker is darker; the same response.
3. **Default, plucked string**: the default mapping, the plucked
   string's response.

There is one synth; the lanes are heard one after the other. The bar
is only a picture (no collider) and flashes at each gesture. A table
at the top right keeps, for each lane, each strike's energy, hardness
and brightness and its voice's loudest moment in dB, the strikes in
rows and the lanes side by side, the present lane in orange. The
overlay shows the pass, the lane, the latest contact's and gesture's
fields and the voices.

**What to listen for**: with the same contacts, what does each change
do: the mass heard as darkness (lane 2) against as level alone (lane
1); the same gestures on another patch (lane 3).

**What the lanes give**, offline through the harness (2026-12-19;
`Unity/Temp/VirtualInstrument/4 Mapping Comparison.offline.txt`):

| | Lane 1 | Lane 2 | Lane 3 |
| --- | --- | --- | --- |
| Palm to nail: brightness | 0.10 to 0.90 | 0.00 to 0.71 | 0.10 to 0.90 |
| Palm to nail: centroid | 395 to 834 Hz | 377 to 662 Hz | 369 to 950 Hz |
| 0.02 to 1 kg: brightness | 0.50 | 0.65 to 0.00 | 0.50 |
| 0.02 to 1 kg: centroid | 578 to 562 Hz | 657 to 380 Hz | 564 to 581 Hz |
| 0.02 to 1 kg: level | −23.2 to −13.9 dB | −23.0 to −17.9 dB | −24.0 to −16.0 dB |

The energies are the same in every lane, and lane 3's gestures are
lane 1's.

**Tests** (`BarsAndComparisonTests`): the scene as the builder makes it
(the take, the lanes' mappings and responses, the second mapping free
of problems in its Inspector); the take through each lane offline,
through the harness: every strike a gesture and a note; lane 1's
brightness untouched by the mass; lane 2's falling with the mass, at
the same energy, and its centroid with it; lane 3's gestures lane 1's,
its centroid spanning more from a palm to a nail; and the scene played
live in Play Mode for a pass through each lane, about 40 s: every
strike of every lane a gesture and heard, none unplayed, lane 2's
heaviest strike darker than its lightest. A capture and the readings
go to `Unity/Temp/VirtualInstrument`.

**Last checked** 2026-12-19, on the Mac in the shared windowed Editor:
the three tests passed; the capture was looked at (the overlay, the
bar, the table with two lanes full and the third filling).

## 6. Scenes of other sections

Two scenes of other sections show the two ends of what this section
joins:

- [`ScrapeTable`](../Sound/Demos.md) (Sound): physics contacts that
  play the scraped resonator, each strike at the sample of its physics
  step, with no channel between them.
- `1 Strike Detail` and `2 Touch Detail`
  ([Control Channels Demos](../ControlChannels/Demos.md) §8): the
  contact detail this section's mapping reads, with no sound.
