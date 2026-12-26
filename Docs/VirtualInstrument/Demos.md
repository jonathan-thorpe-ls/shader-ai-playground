# Virtual Instrument - Demos

The section's demo scenes: the four of Phase 1, finished on
2026-12-19 ([plan and log](Done/Phase1-ContactsToNotes.md)), the four
of Phase 2, finished on 2026-12-20
([plan and log](Done/Phase2-PitchedLayouts.md)), the three of
Phase 3, and the four of Phase 4, both finished on 2026-12-26
([plan and log](Done/Phase4-SoundAsChannels.md) of Phase 4).

The scenes are under `Unity/Assets/Scenes/VirtualInstrument`, one
subfolder per phase, made by a builder in
`Unity/Assets/Editor/VirtualInstrument` (change the builder, not the
scene) and opened by tests in `Unity/Assets/Tests/VirtualInstrument`.
Their scripts are in `Unity/Assets/Scenes/VirtualInstrument/Demos`
(`Sonosthesia.VirtualInstrument.Demos`).

[Phase 3](Done/Phase3-ShapingLayouts.md), finished on 2026-12-26, has
three scenes, of layouts on curves (§10 to §12). Its other tools are
tried on the four scenes of Phase 2, which were built again for it on
2026-12-23: what to try is in its §9.6. The handles show only while the
Scene view's *Gizmos* button is on, as Unity's own do.

All fifteen scenes passed their tests at the close of Phase 4, on
2026-12-26, on the Mac in the shared windowed Editor. The eleven of phases 1 to 3
were built again after it, the same day, to play through a sound map and a voice
player ([Design](Design.md) §7), and all fifteen passed again. They sound as they
did, by measurement ([Design](Design.md) §15.5); nobody has listened to them since. The owner played the
four of Phase 4 that day and passed them as they are. To set up such a scene
yourself, follow the [tutorial](Tutorials/PlayASynthFromAChannel.md).

## Contents

1. [Building the scenes](#1-building-the-scenes)
2. [1 Strike Bench](#2-1-strike-bench)
3. [2 Hold And Twist](#3-2-hold-and-twist)
4. [3 Bars And Strikers](#4-3-bars-and-strikers)
5. [4 Mapping Comparison](#5-4-mapping-comparison)
6. [Phase 2: 1 Keyboard](#6-phase-2-1-keyboard)
7. [Phase 2: 2 Raga Harp](#7-phase-2-2-raga-harp)
8. [Phase 2: 3 Kit And Bars](#8-phase-2-3-kit-and-bars)
9. [Phase 2: 4 Dome And Grid](#9-phase-2-4-dome-and-grid)
10. [Phase 3: 1 Bars On A Curve](#10-phase-3-1-bars-on-a-curve)
11. [Phase 3: 2 Between Two Curves](#11-phase-3-2-between-two-curves)
12. [Phase 3: 3 Between Two Unity Splines](#12-phase-3-3-between-two-unity-splines)
13. [Phase 4: 1 One Mapping, Many Synths](#13-phase-4-1-one-mapping-many-synths)
14. [Phase 4: 2 Tug Of War](#14-phase-4-2-tug-of-war)
15. [Phase 4: 3 Voice And Room](#15-phase-4-3-voice-and-room)
16. [Phase 4: 4 Keys And Strikes](#16-phase-4-4-keys-and-strikes)
17. [Scenes of other sections](#17-scenes-of-other-sections)

## 1. Building the scenes

*Sonosthesia > Virtual Instrument > Phase 1 > Create All* writes, in
`Unity/Assets/Scenes/VirtualInstrument/Phase1`:

| Folder or file | Holds |
| --- | --- |
| `Patches` | The four patches (JSON), adapted copies of factory patches. Written by hand, not by the builder |
| `SoundMappings` | A sound mapping for each of the four patches, from `VirtualInstrumentPhase1Patches` |
| `Mappings` | `DefaultCollision` and `DefaultTouch`, from `GestureMappings`; `HeavyIsDark`, scene 4's second mapping, from the builder |
| `Materials` | The scenes' materials |
| `Takes` | `StrikeBench.json`, the take scene 4 plays: written by the live test of scene 1 (to `Unity/Temp/VirtualInstrument/StrikeBench.take.json`) and copied here by hand, so the builder does not write it |
| `1 Strike Bench.unity` to `4 Mapping Comparison.unity` | The four scenes |

*Write Mappings* writes the assets alone; a mapping asset keeps its GUID when written again, so an edit made in
its Inspector is lost on the next build: change the code instead.

*Sonosthesia > Virtual Instrument > Phase 2 > Create All* writes
`1 Keyboard.unity`, `2 Raga Harp.unity`, `3 Kit And Bars.unity` and
`4 Dome And Grid.unity`, and their `Materials`, in
`Unity/Assets/Scenes/VirtualInstrument/Phase2`. They use Phase 1's
mappings (built first if missing), and the pitch
library and presets of the package
(`Unity/Packages/com.sonosthesia.instrument/PitchLibrary`). Each
layout in them is made as the Inspector makes one: the component, its
definition, one rebuild, and its channels added to the hub; scenes 3
and 4 start from the presets as they ship. *Sonosthesia > Virtual
Instrument > Pitched Layouts > Window* opens the window (the library,
the presets) with which a layout is made by hand in any scene.

*Sonosthesia > Virtual Instrument > Phase 3 > Create All* writes
`1 Bars On A Curve.unity`, `2 Between Two Curves.unity` and
`3 Between Two Unity Splines.unity` in
`Unity/Assets/Scenes/VirtualInstrument/Phase3`. They use the mappings of Phase 1 and the materials, mallets and fingers of
Phase 2, and start from the package's two presets on curves.

Every scene of phases 1 to 3 goes the same way from a contact to its sound:
a gesture map writes the `gestures` channel; a **sound map**, with the mapping of
the patch, writes the `voices` channel; a **voice player** plays that on the synth.
A **sound switch** beside the player changes the patch and its mapping
together (the keys 1 and 2). Below, "the voice player" stands for the last three.

Every such scene plays the wavetable instrument of the sound engine, with
its hearing safety (it has no switch), at the level of the patch. It
needs an audio output and the factory wavetables
(`Unity/Packages/com.sonosthesia.sound/Factory/Wavetables/FactoryWavetables.asset`, written by the
sound section's `WavetablePlay` builder).

*Sonosthesia > Virtual Instrument > Phase 4 > Create All* writes the four
scenes of Phase 4, their `Materials` and `Takes/StrikesAndHolds.json` in
`Unity/Assets/Scenes/VirtualInstrument/Phase4`. They play factory patches of
the sound engine and the three mappings that ship with the packages
([Design](Design.md) §15.4), which *Write Default Sound Mappings* in the same
menu writes again from code; scene 4 also plays Phase 1's take. The scenes play
by themselves, and all of them show an overlay with what sounds and what the
instrument has nothing for.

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
channel; the voice player plays it on the wavetable instrument,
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
gives each gesture the pitch of the bar hit; the voice player plays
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
2 s, and each pass goes through the next lane, a gesture mapping and a
sound, set in the gap:

1. **Default, struck bar**: the default collision mapping, the struck
   bar.
2. **Heavy is dark, struck bar**: the default mapping with brightness
   the mean of the striker's sharpness and the inverse of its mass, so
   a heavier striker is darker; the same sound.
3. **Default, plucked string**: the default mapping, the plucked
   string with its own sound mapping.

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
(the take, the lanes' mappings and sounds, the second mapping free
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

## 6. Phase 2: 1 Keyboard

`Unity/Assets/Scenes/VirtualInstrument/Phase2/1 Keyboard.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 2 > 1 Keyboard*
(or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** A pitched layout of the *Keyboard* kind: two
octaves of C major (15 steps, C4 to C6) on 12 equal steps, as 25 keys
that are touch volumes on the channel `layout-touch`. The 10 keys the
scale leaves out are ghosts: grey, raised, and silent. The keys are
coloured by degree, the two Cs marked as roots. A fingertip (a touch
actor, sharpness 0.5, hardness 0.4) presses each key that plays in
rising pitch, held 0.3 s, then comes down again. Each key's
`ContactPitch` gives the touch its pitch; the gesture map with
Phase 1's default touch mapping writes the `gestures` channel, and
the voice player plays it on the **bowed glass**. The overlay shows
the key being played (its label, its note number, note name and
frequency), the touch's fields and the gesture's.

**With the mouse** (the Input System): press on a key to play it.
1 and 2 choose the bowed glass or the breath; R gives the finger back
to the script.

**In the Editor** (the first checkpoint, [Backlog](Backlog.md) §1):
select *Keyboard* (under the hub). The Inspector shows its pitch set,
its arrangement, its elements, its channels and the pitch table;
the Scene view shows the labels, the line through the keys, the
roots, the handle that sets the width of a key, the orange dots that
size a key, and the overlay *Pitched Layout* (label mode, handles,
shape, *This One Only*, scale, root, *Clear Overrides*, *Detach*). Try: a pitch in every notation in a row of the table
(`3/2`, `+702c`, `440Hz`, `61.5`, `Bb4 -14c`, `@3`, `Mi'`); another
tuning, scale (a mode, a raga), root or range; drag the handle; select
a key and move it, which pins it; then change the scale again. Every
change is one undo step.

**Tests** (`PitchedLayoutSceneTests`,
`Sonosthesia.VirtualInstrument.SceneTests`): the scene as the builder
makes it (25 keys at the 25 note numbers from C4, 10 of them ghosts
whose touch source is off, the touch channel declared with the pitched
schema by the layout, the touch mapping on it, no problem, the scene
clean); the scene stepped on the hub's manual clock with the script
pressing every key, up and down: the touch's `pitch` and the
gesture's are the major scale's, in order; the scene played live in
Play Mode for ten seconds (the test enters it): every key pressed
begins a note, none unplayed, no problem; and a capture of the Scene
view with the layout selected and its tool active. Captures and
readings go to `Unity/Temp/VirtualInstrument`.

**Last checked** 2026-12-20, on the Mac in the shared windowed
Editor: the tests passed (in ten seconds, 18 keys pressed and 18 notes
begun), again at the close of Phase 2. The game view capture was
looked at (the overlay, the keys coloured by degree, the ghosts grey)
and the Scene view capture (the labels at each key's front edge, the
roots ringed, the width handle). The scene stayed clean when opened,
with the layout selected, and through a script reload. Tried by the
owner at Checkpoint 2a on 2026-12-20: "all ok". The mouse is not
driven by any test. Built again on 2026-12-23 for Phase 3, its black
keys 0.25 mm smaller on each side so that their far ends do not
flicker: the tests passed, and the Scene view captures were looked at.

## 7. Phase 2: 2 Raga Harp

`Unity/Assets/Scenes/VirtualInstrument/Phase2/2 Raga Harp.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 2 > 2 Raga Harp*
(or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** Two harps of 15 strings (two octaves of raga
Yaman from Sa, C4): on the left on the 22 shruti (`shruti-22`, scale
`raga-yaman-22`: Re 62.04, Ga 63.86, tivra Ma 65.90, Pa 67.02, Dha
68.84, Ni 70.88), on the right on 12 equal steps (`12-edo`,
`raga-yaman`). Each is a layout of the *Line* kind, bent by 70°, its
strings cylinders that are touch volumes, their length set by pitch
as a string's (1/f, 0.5 m at the lowest). A plectrum (the same actor
as the keyboard's finger) runs up the shruti harp at 0.3 m/s, then up
the other, so that the two tunings are heard one after the other, on
the **plucked string**. The overlay shows the string played (the
harp's name, its degree, note number, note name with cents, and
frequency), the touch's fields and the gesture's.

**With the mouse**: press on a string to pluck it. 1 and 2 choose the
plucked string or the struck bar; R gives the plectrum back to the
script.

**What to listen for** (the first checkpoint): does the raga on the
shruti sound right, against the same raga on 12 equal steps; which
degree sounds wrong.

**Tests** (`PitchedLayoutSceneTests`): the scene as the builder makes
it (two layouts of 15 strings, the lowest 0.5 m long and its octave
half that, no problem, each step of one harp within a quarter of a
semitone of the other's); the scene stepped on the manual clock with the plectrum
sweeping both harps: the pitches written are the shruti's, then the
equal steps'; ten seconds in Play Mode: every string reached is
plucked, none unplayed; and a capture of the Scene view with a harp
selected and its tool active.

**Last checked** 2026-12-20, on the Mac in the shared windowed
Editor: the tests passed (in ten seconds, 40 strings reached and 39
notes begun; the last was reached as the test stopped). The game view
capture was looked at (the two harps, the plectrum on the shruti
harp, the overlay naming the string played: Ni, 70.88, B4 −11.7
cents, 490.5 Hz), and the Scene view
capture (the degree names, the line, the ends and bend of the line as
handles). Built again at Phase 2's M10, when a cylinder's collider
became its mesh (§8); the tests passed again at the close. Heard by
the owner at Checkpoint 2a on 2026-12-20: "all ok". Built again on
2026-12-23 for Phase 3: the tests passed, and the Scene view capture
with its handles was looked at.

## 8. Phase 2: 3 Kit And Bars

`Unity/Assets/Scenes/VirtualInstrument/Phase2/3 Kit And Bars.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 2 > 3 Kit And
Bars* (or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** Two struck layouts made from the presets as they
ship, both on the channel `layout-strike` (pitched collision): a
**drum kit**, a free arrangement of eight pieces placed by hand, each
pitch written as its General MIDI drum name (Kick 36, Snare 38,
Hi-Hat 42, High Tom 50, Mid Tom, Floor Tom, Crash 49, Ride 51; the
cymbals thin and of a template of their own), and a **marimba** of 15
bars whose length follows the bar's law (1/√f). Their drum heads are
cylinders whose collider is their mesh. Four mallets (3 cm, 60 g,
bouncy) fall 25 cm onto the elements, one every 0.4 s: a groove of
16 strikes on the kit by the pieces' names, then the marimba up and
down. The default collision mapping of Phase 1 makes the gestures;
the voices play the **struck bar** (2: the plucked string). The
overlay names the element the last mallet fell on, the strike's fields
and the gesture's. The scene lowers the bounce threshold while it
plays, as Phase 1's scene 3 does.

**With the mouse**: click an element to drop a mallet on it. 1 and 2
choose the patch; R starts the runs again.

**In the Editor**: select *Drum Kit* (under the hub); the Scene view
names each piece and gives it a move handle; type another drum name
in a piece's row of the pitch table, or add a piece. The window's
*Presets* page makes another kit or marimba in the open scene.

**Tests** (`KitAndDomeSceneTests`): the scene as the builder makes it
(the strike channel declared by the layouts, each piece at its General
MIDI pitch and with a mesh collider, the marimba's bars shorter as
they rise, four mallets with a contact profile, the collision mapping,
the scene clean); twelve seconds in Play Mode: the kit struck in the
groove's order, one strike a drop, each strike and each gesture at the
pitch of the element the mallet fell on, a note for each, none
unplayed; a capture of the Scene view with the kit selected and its
tool active.

**Last checked** 2026-12-20, on the Mac in the shared windowed
Editor: the tests passed (in twelve seconds, 26 mallets dropped, 25
strikes, the last still falling, 25 notes). The game view capture and
the Scene view capture were looked at. The mallets' collision is
swept: with speculative detection, a mallet began strikes on the bars
beside the one it hit ([Design](Design.md) §13.6). Not yet heard by
the owner. Built again on 2026-12-23 for Phase 3: the tests passed.

## 9. Phase 2: 4 Dome And Grid

`Unity/Assets/Scenes/VirtualInstrument/Phase2/4 Dome And Grid.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 2 > 4 Dome And
Grid* (or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** The dome preset: 15 touch pads of slendro (Kanyut
Mesem), facing the centre of a dome 0.6 m across. A fingertip presses
each pad along its own up, in rising pitch, up and down, on the
**bowed glass** (2: the breath). At the end of each run the layout is
changed while the scene plays, through the same call a run-time tool
would make (`PitchedLayout.Change`): a spiral, a ring, a grid, the
dome again; then another pitch set (pelog bem, pelog barang, the major
pentatonic on 12 equal steps) and another range (15, 20, 10 steps).
The finger starts again on the layout as it is. The overlay says the
arrangement, the pitch set and the range.

**Keys**: Space changes the arrangement, S the pitch set, W the
range; A stops or restarts the changes. The mouse presses a pad; 1 and
2 choose the patch; R gives the finger back to the script.

**Tests** (`KitAndDomeSceneTests`): the scene as the builder makes it
(15 pads on the dome's radius, each facing its centre, slendro, the
touch channel declared, the switcher on the layout); the scene stepped
on the manual clock: every pad pressed along its up, the touch's and
the gesture's pitch the pad's, up and down; **M12**, in Play Mode: ten
changes of arrangement, pitch set and range while the finger plays,
after each as many objects as slots, each at its slot's pitch, no
object left over, every touch at the pitch of an element as the
layout then was; allocation in the frames between changes measured
against the Editor alone ([Design](Design.md) §13.6); two captures
(the dome, then the grid) and the Scene view with its tool active.

**Last checked** 2026-12-20, on the Mac in the shared windowed
Editor: the tests passed (41 pads pressed through the ten changes, 41
touches, 42 notes, none unplayed). The captures were looked at. Not
yet heard by the owner; the changes by themselves (A) are not driven
by a test, only the switcher's calls. Built again on 2026-12-23 for
Phase 3: the tests passed, and the Scene view capture was looked at.

## 10. Phase 3: 1 Bars On A Curve

`Unity/Assets/Scenes/VirtualInstrument/Phase3/1 Bars On A Curve.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 3 > 1 Bars On A
Curve* (or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** The preset *Bars on a curve*: fifteen bars of C
major from C4 along an S, their lengths by a bar's law. Mallets fall on
them in rising pitch and back, on the **struck bar** (2: the plucked
string). When a run ends, the curve bends into the next: a stair that
climbs, an arc around the player, the S again. It glides there in 0.7 s,
the layout made again at every step, through the call a run-time tool
would make (`PitchedLayout.Change`).

**Keys**: Space bends the curve into the next, C changes the bars' shape
(cube, cylinder), W their width; A stops or restarts the changes by
themselves. A click drops a mallet on a bar; 1 and 2 choose the patch; R
starts the run again. A cylinder's round faces are its top and bottom,
so the bars become flat oval plates and not rods.

**In the Scene view**, select *Bars*: the curve is drawn with its two
ends and its two handles.

**Tests** (`CurveSceneTests`): the scene as the builder makes it, with
no two bars overlapping on any of the three curves at any of the three
widths; and played, the curve, the width and the shape changed in the
middle of a run and the curve by itself at its end: the run goes on, and
every mallet dropped is heard.

**Last checked** 2026-12-24, on the Mac in the shared windowed Editor:
the tests passed (30 drops, 30 notes), and the captures of the three
curves and of the Scene view were looked at. The keys were not pressed
by a test, only the calls they make. Not yet heard by the owner.

## 11. Phase 3: 2 Between Two Curves

`Unity/Assets/Scenes/VirtualInstrument/Phase3/2 Between Two Curves.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 3 > 2 Between Two
Curves* (or *Create All*). Open it and press Play: it plays by itself.

**What it shows.** Two layouts between two curves, swept in turn by a
plectrum on the **plucked string** (2: the struck bar):

- *Harp*, the preset *Harp between two curves*: fifteen upright strings
  of C major from C3, from a level curve to one that rises towards the
  low strings. The curves alone decide the lengths.
- *Fan*: thirteen flat bars of the major pentatonic from C4, from a
  short arc to a wide one. They lie over each other at the narrow end,
  all at one height: this is where faces would flicker (§13.11 of
  [Design](Design.md)). Move the view close to look.

**Keys**, for the fan: F fills the room between the bars, or gives them
the template's width again; W changes that width and C the shape. The
mouse plays a string or a bar; 1 and 2 choose the patch; R gives the
plectrum back to the script.

**Tests** (`CurveSceneTests`): the scene as the builder makes it, the end
faces of every string and bar on the two curves, read from the objects;
stepped on the manual clock, every string and then every bar once, in
rising pitch; played for twelve seconds, the fan filled on the way: no
bar overlaps another then, and every note is heard.

**Last checked** 2026-12-24, as the scene before it: the tests passed
(45 swept, 45 notes), and the captures of the Game view, before and
after filling, and of both layouts in the Scene view were looked at. Not
yet heard by the owner.

## 12. Phase 3: 3 Between Two Unity Splines

`Unity/Assets/Scenes/VirtualInstrument/Phase3/3 Between Two Unity Splines.unity`;
built by *Sonosthesia > Virtual Instrument > Phase 3 > 3 Between Two
Unity Splines* (or *Create All*). It needs the package
`com.unity.splines`. Open it and press Play: it plays by itself.

**What it shows.** *Wave Harp*: twenty-two strings of C major from C3,
from one spline of the scene (*Low Spline*, four knots) to another
(*High Spline*, five), swept by a plectrum on the **plucked string** (2:
the struck bar). The splines wave more than one Bézier segment can.

**In the Scene view**, select *Low Spline* or *High Spline* under the
harp, or press *Edit Spline A* or *B* on the harp's *Layout Splines*.
Move, add and remove knots with Unity's spline tool, in Edit Mode or
while it plays: the strings follow. Click a string and pull it with the
Move tool: the splines follow. What is changed in Play Mode is lost when
it stops.

**Keys**: the mouse plays a string; 1 and 2 choose the patch; R gives the
plectrum back to the script.

**Tests** (`CurveSceneTests`): the scene as the builder makes it, still
clean once followed, every string swept once in rising pitch on the
manual clock; and played, a knot moved for 60 frames while the plectrum
runs. The splines themselves are tested in the package
(`LayoutSplinesTests`).

**Last checked** 2026-12-24, on the Mac in the shared windowed Editor:
the tests passed (27 strings swept, 27 notes; made again 60 times in
those 60 frames), and the captures of the Game view were looked at. Not
yet heard by the owner.

## 13. Phase 4: 1 One Mapping, Many Synths

`Unity/Assets/Scenes/VirtualInstrument/Phase4/1 One Mapping, Many Synths.unity`.
Open it and press Play.

**What it shows.** One take of fourteen strikes and holds, through one mapping
(*Gesture To Voice*), on four instruments in turn: the subtractive synth
(*Touch Lead*), the wavetable instrument (*Hollow Lead*), the semi-modular
instrument (*Wire And Water*) and the resonator (*Bronze Plate*). The block of
the instrument that plays rises. The overlay lists what each has nothing for:
most of all the resonator, where a strike has only a velocity.
The patches' levels are trimmed so that none drowns the others.

**Keys**: 1 to 4 keep one instrument; 0 goes back to all in turn.

**Last checked** 2026-12-26, on the Mac: each instrument played the fourteen
notes, none lost, their loudest peaks within 1 dB. Heard by the owner at Checkpoint 4b.

## 14. Phase 4: 2 Tug Of War

`Unity/Assets/Scenes/VirtualInstrument/Phase4/2 Tug Of War.unity`.

**What it shows.** A held chord (*Drift Strings*), and four pads that pull two of
its words: brightness down and up, motion down and up. For each word a bar
shows the patch's rest value, each pull and the sum. The script, 34 seconds long:

1. brightness up, then down as well: the two cancel;
2. motion the same way;
3. brightness held up while its knob is turned down: the pull rides on the
   knob's new value, and letting go returns to that.

**By hand**: hold a pad with the mouse, or keys 1 to 4, several at once. The
script waits.

**Last checked** 2026-12-26: two opposite pads left the sum at 0, and the host
came back to the patch's value to the bit. Heard by the owner at Checkpoint 4b.

## 15. Phase 4: 3 Voice And Room

`Unity/Assets/Scenes/VirtualInstrument/Phase4/3 Voice And Room.unity`.

**What it shows.** Two maps on one gesture. Each press shapes its own note
(*Hollow Lead*), dark on the violet pads and bright on the yellow ones, and all of
them together open the room: the reverb of a *Sound Bus* that the synth is sent
to. The script presses a pad lightly, then fully, then a dark and a bright one
together, then all four.

**By hand**: the mouse, or keys 1 to 4. With the mouse, the height along a pad
makes everything brighter or darker, for all notes.

**Last checked** 2026-12-26: two notes held together had different brightness,
and the reverb's mix rose with the presses and returned to its rest. Heard by the owner at Checkpoint 4b.

## 16. Phase 4: 4 Keys And Strikes

`Unity/Assets/Scenes/VirtualInstrument/Phase4/4 Keys And Strikes.unity`.

**What it shows.** MIDI notes and struck contacts on one synth (*Sync Lead*),
each through its own mapping: *Note To Voice* and *Gesture To Voice*. The notes are
a scripted MPE pattern, each with a bend, a pressure or a slide of its own; the
strikes are the take of Phase 1's strike bench, two octaves lower than it was
recorded. Two maps cannot write one channel, so each has its own and a
*Channel Merge* joins them.

**To play the keys**, name a MIDI port on *MIDI In/Port*: the pattern stops when
the port opens. No test opens a port.

**Last checked** 2026-12-26: twelve keys and twenty-one strikes began and none was
lost. Heard by the owner at Checkpoint 4b.

## 17. Scenes of other sections

Two scenes of other sections show the two ends of what this section
joins:

- [`ScrapeTable`](../Sound/Demos.md) (Sound): physics contacts that
  play the scraped resonator, each strike at the sample of its physics
  step, with no channel between them.
- `1 Strike Detail` and `2 Touch Detail`
  ([Control Channels Demos](../ControlChannels/Demos.md) §8): the
  contact detail this section's mapping reads, with no sound.
