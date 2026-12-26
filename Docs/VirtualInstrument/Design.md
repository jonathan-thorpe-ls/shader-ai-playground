# Virtual Instrument - Design

The architecture of the section. [Phase 1](Done/Phase1-ContactsToNotes.md)
built it on 2026-12-19, on what
[Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md)
(its hand-over note for this section is its §9.4) and
[Control Channels Phase 6](../ControlChannels/Done/Phase6-ContactDetail.md)
(§9.8 and §9.13) built, both finished on 2026-12-19. **Built**, all
of it, when Phase 1 finished on 2026-12-19: the package, the gesture
schema, the mapping, its Inspector and the gesture map, takes and the
measuring harness, the four patches, the four scenes, and the
measurements of delay, cost and allocation (§2 to §10). The first way it
had from a gesture to the synth was removed on 2026-12-26: what plays a
gesture is now what Phase 4 built (§7, §8, §15).

Written on 2026-12-19 from the owner's brief
([Done/Ideas.md](Done/Ideas.md)), the owner's answers of that day
(§11.1) and a reading of the sound and channels packages as they stood
(§11.2); brought up to date with what Phase 1 built and measured
(§11.3). [Phase 2: Pitched Layouts](Done/Phase2-PitchedLayouts.md)
was built and finished on 2026-12-20: what it built is in §2, §6 and
§13, its decisions in §11.4. [Phase 3: Shaping Layouts](Done/Phase3-ShapingLayouts.md)
was finished on 2026-12-26: §13.8 to §13.15, its decisions in §11.5.
[Phase 4: Sound As Channels](Done/Phase4-SoundAsChannels.md) was finished
the same day: §14 has its half in the sound engine, §15 the channels, the
players, the mapping and what they cost, §11.6 its decisions.

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Packages and dependencies](#2-packages-and-dependencies)
3. [From a contact to a sound](#3-from-a-contact-to-a-sound)
4. [The contact channels](#4-the-contact-channels)
5. [The gesture schema](#5-the-gesture-schema)
6. [The mapping](#6-the-mapping)
7. [The mapping of a patch](#7-the-mapping-of-a-patch)
8. [The life of a voice](#8-the-life-of-a-voice)
9. [Time](#9-time)
10. [Testing and measuring](#10-testing-and-measuring)
11. [Decisions and their reasons](#11-decisions-and-their-reasons)
12. [Risks and open questions](#12-risks-and-open-questions)
13. [Pitched layouts](#13-pitched-layouts)
14. [Sound as channels](#14-sound-as-channels)
15. [Sound channels](#15-sound-channels)

## 1. Purpose and principles

The section turns the way two things meet into the character of a
note ([Overview](Overview.md) §1). Its principles:

1. **Measure in one place, mean in another.** A source reports
   physics. A mapping decides what it means. A patch decides what it
   does with the meaning. No step reaches past its neighbour.
2. **A gesture is not a synthesizer parameter.** The gesture channel
   speaks of energy, hardness and pressure, never of an attack time
   or a cutoff, so that it outlives any one instrument.
3. **A note has a shape of its own.** Two notes of one patch may rise
   and fall differently, on every envelope.
4. **Repeatable first.** Every mapping is exercised by contacts that
   can be made again exactly, and a relation that can be measured is
   tested.
5. **The ear decides.** Measurements say that a harder strike has a
   shorter attack. Only the owner can say that it sounds like a nail.
   The plans stop for that.
6. **Flat data, no allocation in steady state, names resolved at
   setup, problems reported**: the discipline of Control Channels and
   of the sound engine, kept.

## 2. Packages and dependencies

One package, `com.sonosthesia.instrument` (2.0.0). Its assemblies:

| Assembly | Folder | Holds | Refers to |
| --- | --- | --- | --- |
| `Sonosthesia.Instrument` | `Runtime` | Gestures (Phase 1): the schema, the mapping, the gesture map, takes, the harness; since Phase 4 the two default sound mappings of a gesture (§15.4). It plays nothing itself: that is the bridge's (§15) | The channels core, the interaction package, the sound engine, the bridge `com.sonosthesia.sound.channels` |
| `Sonosthesia.Instrument.Editor` | `Editor` | The Inspector of a mapping (§6) | The above |
| `Sonosthesia.Instrument.Pitch` | `Runtime/Pitch` | Plain C#, no engine: notations, tunings, scales, pitch sets, the readers, the melakarta (§13) | Nothing |
| `Sonosthesia.Instrument.Layout` | `Runtime/Layout` | The library's assets, the arrangements, the solver, the layout and its elements, the five templates, the ten presets and the preset asset (§13) | The pitch assembly, the channels core, the interaction package |
| `Sonosthesia.Instrument.Layout.Editor` | `Editor/Layout` | The importers of `.scl` and `.scale`, the Editor's factory and undo, the Inspector, the pitch field, the Scene view, its tools and overlay, the window *Pitched Layouts*, the writers of the library and the presets (§13) | The layout and pitch assemblies, the channels core and interaction package |
| `Sonosthesia.Instrument.Layout.Splines` | `Runtime/Splines` | `LayoutSplines`: a layout on Unity's splines (§13.14). Compiled only with `com.unity.splines` | The layout assembly, Unity's splines |
| `Sonosthesia.Instrument.Layout.Splines.Editor` | `Editor/Splines` | Its Inspector, the button that makes splines of a layout's curves, the menu that makes a layout on splines | The layout's two assemblies, the above, Unity's splines |
| Tests | `Tests/EditMode`, `Tests/Pitch`, `Tests/Layout`, `Tests/Splines` | Edit Mode tests, one assembly each | |

The gestures and the layout do not refer to each other, and no layout
or pitch assembly refers to the sound engine, Link or MIDI: a layout
writes contacts with a pitch, and what plays them is the scene's
choice. Nothing outside the package depends on it.

```mermaid
flowchart TB
    I[com.sonosthesia.instrument]
    C[com.sonosthesia.channels]
    CI[com.sonosthesia.channels.interaction]
    S[com.sonosthesia.sound]
    I --> C
    I --> CI
    I --> S
    I --> B[com.sonosthesia.sound.channels]
    B --> C
    B --> S
    CI --> C
    SC[Scenes of the section] --> I
    SC --> CI
```

`com.sonosthesia.sound.channels` (2.0.0) is this section's second package,
since Phase 4: the bridge between the channels core and the sound engine,
which refer to nothing of it (§15). Its assemblies are
`Sonosthesia.Sound.Channels`, `Sonosthesia.Sound.Channels.Editor` (the
Inspectors, §15.6) and its tests; in `Mappings` it has a default mapping.
It knows nothing of gestures, MIDI or layouts.

The interaction package holds the collision and touch sources, the
contact profile and the registry of endpoints. The gesture map needs
the registry to find the object a stream's `source` names (§6), which
is why the runtime refers to it; the planned design had the runtime on
the core alone, and Phase 1 corrected that at M0 (§11.3). The schemas
it reads are in the core.

The project's table of dependencies (`DependencyTable` in
`com.sonosthesia.testing`, checked by its `DependencyTests`) holds what
each assembly refers to, and why some may not: the gestures refer to the
channels core, the interaction runtime and the sound engine
(`Sonosthesia.Sound.Engine`, `.Unity`); the measuring assembly adds the
sound engine's `Dsp`; the pitch assembly refers to `Sonosthesia.Pitch` (note
names, note numbers and frequencies) and `Sonosthesia.Json` only, not
even to the engine; the layout to the pitch assembly, the channels core and the
interaction package; gestures and layouts not to each other; and nothing
refers to this package.

| Folder | Holds |
| --- | --- |
| `Unity/Packages/com.sonosthesia.instrument/Runtime` | The schema, the mapping and the gesture map, and the default sound mappings of a gesture |
| `.../Runtime/Takes` | Takes, their recorder, their player and their builder (§10) |
| `.../Runtime/Measure` | The offline render and its measures, the harness (§10) and the target that records, in an assembly of their own, `Sonosthesia.Instrument.Measure`, which only tests refer to: a player does not carry them |
| `.../PitchLibrary` | The library's data (§13): `Tunings/*.scl`, `Scales/*.scale`, `PitchLibrary.asset` and, in `Presets`, the ten presets. Not `Library`, which `Unity/.gitignore` ignores at any depth |
| `Unity/Assets/Scenes/VirtualInstrument` | The scenes, one subfolder per phase, with their patches, mappings, materials and, in `Phase1/Takes`, the take scene 4 plays (recorded from scene 1 by its test); `Demos` holds the scenes' scripts (`Sonosthesia.VirtualInstrument.Demos`: the strike bench, the hold bench, the striker dropper, the mapping comparison, the flash, the overlay and `IDemoStatus`, through which a scene's script gives the overlay its lines, the scene's bounce threshold; for Phase 2, `LayoutPlayer`, `LayoutDropper` and `LayoutSwitcher`; for Phase 3, `LayoutShaper`; for Phase 4, the pads and `PadPlayer`, `Drone`, `TugOfWar`, `InstrumentRound`, `ChannelKeys` and `SoundOverlay`). It refers to the Input System, for the mouse and keys of the scenes |
| `Unity/Assets/Editor/VirtualInstrument` | `Sonosthesia.VirtualInstrument.Demos.Editor`: the folder constants and helpers (`VirtualInstrumentDemoUtility`), the sound mappings of the four patches (`VirtualInstrumentPhase1Patches`) and the builders (`VirtualInstrumentPhase1Builder`, `VirtualInstrumentPhase2Builder`, `VirtualInstrumentPhase3Builder`, `VirtualInstrumentPhase4Builder`) and the writer of the default sound mappings (`VirtualInstrumentSoundMappings`), which hold the names and numbers the tests read |
| `Unity/Assets/Tests/VirtualInstrument` | `Sonosthesia.VirtualInstrument.SceneTests`: the patches' tests and the scenes' |

This is a dependency between areas. The owner decided it on
2026-12-19 (§11.1); Control Channels had recorded it as a decision to
take ("What a synthesizer voice consumer depends on").

## 3. From a contact to a sound

```mermaid
sequenceDiagram
    participant Ph as Physics step
    participant Src as Collision or touch source
    participant Hub as Channel hub
    participant Map as Gesture map
    participant SM as Sound map
    participant VP as Voice player
    participant Syn as Synthesizer

    Ph->>Src: two bodies meet
    Src->>Hub: begin a contact stream, with the step's time<br/>and the fixed fields (incidence, momentum, profiles)
    Hub->>Map: the stream began
    Map->>Hub: begin a gesture stream, same time<br/>(pitch, energy, hardness, brightness)
    Hub->>SM: the gesture began
    SM->>Hub: begin a voice stream, same time<br/>(pitch, velocity, attack time, words, added fields)
    Hub->>VP: the voice began
    VP->>Syn: note with its shape, at that sample frame
    loop while the contact lasts
        Src->>Hub: force or depth, slide, twist
        Map->>Hub: pressure, motion, twist, damping, position
        SM->>Hub: level, bend, words, added fields
        VP->>Syn: per-voice values, streamed
    end
    Ph->>Src: the bodies part
    Src->>Hub: end, with the parting speed
    Map->>Hub: end, with lift
    SM->>Hub: end, with the release time
    VP->>Syn: release factors, then note off
```

A contact stream is one gesture stream is one voice stream is one note.
Each is a child of the one before, as every derived stream of Control
Channels is. All of it happens in the hub's one step, late in the
frame: the two maps are operations the hub runs one after the other, and
the player a listener on the voice channel.

| Part | Type |
| --- | --- |
| The gesture schema | `GestureSchema`, `GestureField` |
| The pitch of an object | `ContactPitch`, Control Channels' component (Phase 2 removed `GesturePitch`), or the `pitch` field of the contact |
| The mapping | `GestureMapping` (an asset), `GestureFieldMapping`, `GestureTerm`; `GestureMappings` makes the two defaults |
| The gesture map | `GestureMap`, a follower operation; `SurfaceFrame` places a point on an object |
| What a patch makes of a gesture | `SoundMapping` (an asset), `SoundMappingRow`, run by `SoundMap` (§7, §15.4); `GestureSoundMappings` makes the two defaults and the rows |
| The player | `VoicePlayer` (§8, §15.3), playing through an `IVoiceTarget`: `SynthVoiceTarget` for a live instrument, `RecordingVoiceTarget` for tests and the harness |
| Changing a patch with its mapping | `SoundSwitch` (§15.4) |
| Takes | `ChannelTake`, `ChannelTakeRecorder`, `TakePlayer`, `TakeBuilder` |
| Measuring | `GestureRender`, `GestureHarness` |

## 4. The contact channels

The section reads two kinds of channel and writes neither:

- **`collision`**, from bodies that meet in the physics simulation.
  They bounce, roll and rest. The stream lasts while they touch.
- **`touch`**, from an actor that overlaps a volume. Nothing bounces:
  the actor goes where a script or a hand puts it, and how far in it
  is stands for how hard it presses.

Each can strike and each can hold. What the mapping uses, and where
it comes from:

| Quality | `collision` | `touch` |
| --- | --- | --- |
| Incidence | `incidence` | `incidence` |
| Momentum | `momentum`, `mass`, `approachSpeed` | The same, from the actor |
| Sharpness and hardness | The four profile fields | The four profile fields |
| How hard it is held | `force` | `depth` |
| Movement along the surface | `slideSpeed`, `slide`, `grazeSpeed` | `slideSpeed`, `slide`, `grazeSpeed` |
| Turn | `twist`, `twistRate` | `twist`, `twistRate` |
| Where | `point`, in the world | `position`, in the volume's unscaled frame |
| How it leaves | `partSpeed` | `partSpeed` |

The fields, their units and their ranges are in Control Channels
[Design](../ControlChannels/Design.md); the hand-over notes of that
phase (§9.8 and §9.13 of its log) say what a mapping should know of
them. Sharpness and hardness are authored on each object, in a
`ContactProfile` of the interaction package; a source writes both
bodies' values into the stream (0.5 where an object has none), so the
mapping reads everything from one stream. PhysX bounces nothing slower
than the project's bounce threshold (2 m/s); a scene that wants soft
strikes to bounce lowers it while it plays.

## 5. The gesture schema

A schema named `gesture`, registered by this section's package when
the runtime starts (and again on first use in the Editor; a hub built
before it was registered is rebuilt, as for the MIDI `note` schema).
Ten fields, chosen by the owner on 2026-12-19; eleven floats, as
`position` has two.

| Field | Mode | Range | Neutral | Meaning |
| --- | --- | --- | --- | --- |
| `pitch` | Fixed | 0..127, a note number, fractions allowed | 60 | From the object that is hit |
| `energy` | Fixed | 0..1 | 0.5 | How much went in |
| `hardness` | Fixed | 0..1 | 0.5 | How abrupt the onset: sharp and perpendicular is hard |
| `brightness` | Fixed | 0..1 | 0.5 | How much edge the onset has |
| `pressure` | Changing | 0..1 | 0 | How hard the bodies are held together |
| `motion` | Changing | 0..1 | 0 | How fast one slides along the other |
| `twist` | Changing | −1..1 | 0 | Their relative turn about the normal |
| `damping` | Changing | 0..1 | 0 | How much the striker mutes the note: a blunt, soft body that stays |
| `position` | Changing | Two values, −1..1 | 0, 0 | Where on the object, from its centre |
| `lift` | Final | 0..1 | 0 | How fast the bodies part |

The fixed fields are known when the note begins and never change: they
shape the attack. The changing fields are the aftertouch. The final
field is set as the stream ends: it shapes the release. At its
neutral value a field changes nothing in a patch (§7), so a patch
sounds as it does from a keyboard.

## 6. The mapping

**Gesture Map** (`GestureMap`) is an operation of this section, a
follower of Control Channels written outside that package through its
public interface (spike S2, §11.3): it follows a contact channel and
writes a gesture channel, one stream for each. It is needed because the
*Map* operation of Control Channels takes one input for each output,
and a gesture field is a combination: energy is momentum weighed by
incidence.

A **gesture mapping** (`GestureMapping`) is an asset. It names the
schema it is written for, and for each gesture field holds up to four
terms and how they combine:

- a **term** is one input field (a component of a vector by
  `name.x`), the range of it that matters (`from` to `to`, linear or
  logarithmic, `from` above `to` allowed), an optional inversion and
  an optional curve from 0..1 to 0..1;
- two **derived inputs**, `surface.x` and `surface.y`, give where the
  contact is on the object hit, from −1 to 1 across its two longest
  axes (`SurfaceFrame`: from a box, sphere, capsule or mesh collider,
  or the object's bounds);
- the terms of a field are **combined** by product, by sum, by the
  largest or by their geometric mean, and the result is put on the
  field's output range (its own range unless set) and clamped.

The geometric mean was added in Phase 1: with four terms that sit
near the middle, a product falls far below any of them, so that
neutral inputs would not give a neutral field (§11.3).

The fixed fields are evaluated at the begin; the changing fields at
the begin and at every step while the contact is live; the changing
and final fields at the end. A field with no entry, or none of whose
terms resolves, stays at its neutral value.

**Validation.** When the operation binds, the mapping is checked
against the input channel's schema. Every problem is reported on the
operation, and nothing is thrown: a mapping written for another schema
(`is written for 'collision' and reads 'touch'`), a term that names no
field of the schema, a vector named without a component, an entry for
`pitch` (pitch is not mapped, below), a field given twice, a field none
of whose terms resolves. A term that does not resolve is left out; the
other terms of its field still act.

**Edited while it plays.** The asset carries a version that its
`OnValidate` raises; the operation compiles the mapping again when the
version changes, from the next stream on. The asset holds, for the
Inspector, the present value of each field and of each term of the
latest stream that began. The Inspector (`GestureMappingEditor`)
draws the asset's fields as Unity does, then lists the problems of the
mapping against the schema of the input channel it names (the same
checks as the operation's, through `GestureMap.CheckInput`, without a
hub), then, while a scene plays, each field's present value and each
term's as bars, repainted every frame.

The two default mappings (`GestureMappings.DefaultCollision` and
`DefaultTouch`), as the first checkpoint found them and kept them:

| Gesture field | Combine | Terms (collision; touch where it differs) |
| --- | --- | --- |
| `pitch` | | The pitch of the object hit (below) |
| `energy` | Largest | `momentum` from 0.01 to 2 kg m/s, logarithmic |
| `hardness` | Mean | `sourceHardness`, `actorHardness`, `actorSharpness`, `incidence`, each 0..1 |
| `brightness` | Sum | `actorSharpness` on a line from 0.1 to 0.9; `grazeSpeed` 0..2 m/s on a line from 0 to 0.4 |
| `pressure` | Largest | `force` 0..10 N; touch: `depth` 0..0.03 m |
| `motion` | Largest | `slideSpeed` 0..1 m/s |
| `twist` | Largest | `twist` −90..90° |
| `damping` | Mean | `actorSharpness` inverted, `actorHardness` inverted, `force` 0..10 N (touch: `depth`) |
| `position` | Largest | `surface.x` and `surface.y`, −1..1 |
| `lift` | Largest | `partSpeed` 0..2 m/s |

**Pitch.** A note's pitch is that of the contact. When a stream
begins, the gesture map copies its `pitch` field if the input schema
has a float field of that name: the pitched schemas of Control
Channels Phase 7 (`pitchedTouch`, `pitchedCollision`,
`pitchedPointer`), or any other, such as Reactive Geometry's
`surfaceTouch`, which has no `source`. Otherwise it looks the stream's
`source` up in the interaction package's registry of endpoints, and
takes the nearest enabled `ContactPitch` on that object or above it;
with none, the operation's default pitch (60). Position on an object
does not change the pitch. A mapping written for `collision` fits
`collision`, its extensions, and `pitchedCollision` and its
extensions (`GestureMap.Fits`); the same for `touch`. Phase 2 built
this and removed `GesturePitch` for `ContactPitch`.

Two gesture maps, one on a `collision` channel and one on a `touch`
channel, may write the same gesture channel, so that a scene's
consumer does not know which way a note was touched.

## 7. The mapping of a patch

What a patch makes of a gesture is a **sound mapping** (`SoundMapping`,
§15.4), between the gesture channel and a voice channel. It is the only
way from a gesture to a synthesizer. A row takes a field of the gesture,
and an output: a common field of a voice, or a destination of the
instrument added to the voice channel's row in the hub. It gives the
amount at the field's minimum and at its maximum, and nothing at its
neutral value; so a mapping does nothing to a note whose gesture is
neutral. Rows on one output add up.

There are two kinds, and a scene chooses:

- **One for every instrument.** *Gesture To Voice* uses the common fields
  only, the words among them. A new scene starts with it.
- **One for a patch**, which reaches the patch's own details: the attack of
  the envelope that opens the filter, the place in the wavetable. It takes a
  common field wherever one says the same (`attackTime`, `decayTime`,
  `releaseTime`, `level`, `pan`, `bend`) and names the instrument's
  destinations for the rest. `SoundMapping.AddedFields` gives the text for
  the hub's row, for one mapping or for several that a scene changes between.

Amounts are in the output's own units: an octave of time for a time (a
release of 2 is four times longer), a level for a peak, the instrument's
units for the rest; the engine clamps them to its limits. `velocity` comes
from `energy`: for the mappings of a patch, a straight line from 0.15 to 1
(`GestureSoundMappings.Velocity`), so that a patch's own routes from
velocity still act.

The destinations of the wavetable instrument include the stage factors that
[Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md) added:
for each of the four envelopes, the attack, decay and release time, the bend
of the attack and release curves, and the peak level. Those of a begin are
added as fixed fields (`Env1Attack:fixed`).

The tendencies every mapping follows. Each patch has its own rows (below).

| Gesture field | Shapes |
| --- | --- |
| `energy` | The note's velocity and level; the peak of the filter and position envelopes; a longer decay |
| `hardness` | A shorter attack and a sharper attack curve, on the amplitude envelope and on those that move the filter and the wavetable |
| `brightness` | The cutoff, the wavetable position and the noise at the onset |
| `pressure` | The level and the cutoff while the note is held |
| `motion` | Movement of the wavetable position and the warp; noise |
| `twist` | A bend of the pitch, or of a warp |
| `damping` | A shorter decay and release; a lower level |
| `position` | The pan, and one timbre destination |
| `lift` | The release time and the release curve |

**The four patches of Phase 1** are adapted copies of factory
patches, stored with the scenes (`Phase1/Patches`); no factory patch is
changed. Their mappings are defined in code
(`VirtualInstrumentPhase1Patches`), so that the scene builder writes
them as assets and the tests measure the same rows.

| Patch | From | Changed | The note | Its rows, by field |
| --- | --- | --- | --- | --- |
| Struck bar | `WoodKnock` | Attack 6 ms, ring 0.9 s, cutoff 1.6 kHz | No sustain: rings out, the decay is the ring | hardness: attack (+2.5 to −2 octaves) and the click envelope's attack; energy: decay (±1) and the click's peak; brightness: cutoff (±1.5 octaves) and wavetable position; damping: decay (to −3) and level; position: pan and wavetable position; lift: decay (+0.5) |
| Plucked string | `SoftPluck` | Attack 6 ms, ring 1.4 s | No sustain | hardness: attack and the filter envelope's attack; brightness: cutoff (−1.5 to +2) and the filter envelope's peak; energy: decay; position: wavetable position and pan; damping: decay (to −3) and cutoff; twist: pitch (±0.5 semitone); lift: decay (+1) |
| Bowed glass | `GlassChoir` | Attack 0.25 s, release 1.5 s, level 0.34, less reverb | Held | pressure: level (+1) and the amplitude peak (+1); motion: level, wavetable position, noise; twist: pitch (±1 semitone); hardness: attack (+1 to −2); energy: peak; brightness: cutoff; position: pan; damping: release and level; lift: release (+1.5) |
| Breath | `HollowWind` | Attack 0.15 s, release 0.8 s, noise 0.25, level 0.34 | Held | energy: cutoff; pressure: level (+1), the amplitude peak (+1), cutoff and noise; brightness: cutoff and noise colour; motion: wavetable position and noise; hardness: attack; twist: wavetable position; position: pan; damping: level; lift: release (+1.5) |

The held patches sit at a third of their level, so that a note that
is not pressed is quiet and pressure brings the rest; a mapping
cannot lower a level at a neutral gesture, as its offsets are 0
there. The instrument multiplies a note's level by 1 plus its `Level`
offset (clamped to −1..1) plus the amplitude envelope's peak factor
(clamped to −1..1): an offset is a factor on the patch's level, not
an amount added to it. So pressure drives both, by up to +1 each, and
full pressure triples the level, about 9.5 dB. M6 first gave pressure
`Level` +0.6 alone on a level of 0.4, which reaches 0.64 and not 1;
scene 2 measured it (§11.3).
`lift` lengthens the ring or the release in all four, which is one
answer to the question of the second checkpoint (§12).

The mapping belongs to this section, not to the patch: the sound
engine does not know what a gesture is, and its patch format does not
change. The mapping's Inspector and the player report a row or a field that
names nothing (§15.1, §15.6).

## 8. The life of a voice

The **voice player** (`VoicePlayer`, §15.3) is a listener on a voice channel
that plays one instrument of the sound engine. It plays through a target
(`IVoiceTarget`): by default `SynthVoiceTarget`, on the instrument it names;
tests and the harness give it a `RecordingVoiceTarget`, which writes the
events the instrument would have received.

```mermaid
stateDiagram-v2
    [*] --> Sounding: stream begins<br/>note on at its sample frame, with its shape
    [*] --> Waiting: no audio yet, or held before the player listened
    [*] --> NotPlayed: the synth refused
    Waiting --> Sounding: as soon as it can
    Waiting --> NotPlayed: the stream ends first
    Sounding --> Sounding: each step<br/>changing fields streamed as per-voice values
    Sounding --> Releasing: stream ends (Released, TimedOut, Gated)<br/>final fields, then note off
    Sounding --> Cut: stream ends (Stolen, Killed, SourceLost, Reset)<br/>shortest release, note off
    Sounding --> Forgotten: the synth stole or ended the voice
    Releasing --> [*]: the strand's tail is over
    Cut --> [*]
    Forgotten --> [*]
    NotPlayed --> [*]
```

- **A strand is a voice.** The player keeps, for each strand, the
  identifier of the voice the note-on returned, and its state
  (`StateOf`, `VoiceOf`). `VoiceOfParent` finds the voice of a gesture: a
  scene that shows both asks with the gesture's stream.
- **The begin.** The fixed fields, and the first values of the changing
  ones, are sent with the note as its shape, and are in force from its first
  sample (spike S3, §10). Nothing is streamed in the step of the begin.
- **While it lasts.** From the next step, the changing fields are streamed
  every step as per-voice values (each destination the sum of what is fixed
  and what changes), ramped by default or predicted (§9). A common field that
  is still at 0 is not sent; the first step of one that leaves 0 is ramped
  over 10 ms and not over the frame.
- **The end.** A released, timed-out or gated stream sends its final fields,
  the release time among them, then the note-off, at the end's time. A stream
  that was stolen, killed, lost or reset is cut: the amplitude envelope's
  release is set 6 octaves shorter, then the note-off.
- **Limits agree.** The wavetable instrument plays eight notes. A
  scene declares the gesture and the voice channel with at most eight streams
  that steal the oldest, so the channels and the synth give up the same note.
  If the synth steals or ends a voice all the same, the player reads
  it from the synth's published voice events and streams nothing more to it
  (`VoicesForgotten`); its note-off is still sent when the stream ends.
- **The tail.** At the end, the player extends the voice strand's tail to
  the patch's amplitude release, lengthened by the release offset it
  sent, plus 0.1 s, so that whatever else follows the voice channel can fade
  with the sound. The gesture's strand keeps the tail of its hub row.

The maps and the player allocate nothing in steady state, over frames with
streams beginning, changing and ending.

## 9. Time

A contact happens in a physics step, and its stream carries the step's
time. The hub applies what the sources wrote once per frame, late in
the frame, and the player plays the voice then. It sends a begin
or an end at `FrameAfter(its time − the previous step's time)`: the
generator's schedule frame for this rendered frame, moved by the
event's place within the frame. So a strike is heard a frame and the
engine's lead after its physics step, and strikes keep their order and
their spacing in samples, as the sound section's physics scenes do
without channels.

**Spike S1** measured it live, in Play Mode on the Mac (Unity
6000.7.0f1, 48 kHz, the direct path, 60 frames a second, a physics step
of 20 ms): a striker launched onto a bar every 0.5 s of physics time,
through the collision source and the gesture map to the wavetable
instrument, 18 strikes in 9 s. It was measured with the consumer of Phase 1;
the voice player sends at the same frame, and §15.7 has its measurement.

| Measure | Value |
| --- | --- |
| Notes for strikes | 18 for 18, in order, each in the frame of its collision callback |
| Spacing of the notes against the spacing of the strikes in physics time | Within 61 samples (1.3 ms) across strikes 2 to 18 |
| From the collision callback to the note (engine frames) | 10 to 25 ms, 16 ms on average; 60 ms for the first, as the engine started |
| Of which the strike's place in its frame | 1 to 15 ms |
| Of which the lead (the schedule frame against the engine's frame) | 3 to 13 ms |

So the note is heard at the sample of its physics step plus a delay
that is the same for every strike to 1.3 ms.

Phase 1's M10 ran S1 again, after the four scenes were built and
nothing on its path had changed, twice. The first run's first note
came as the engine started, with a lead of 40 ms against 4 to 13 for
the others, and every later note's spacing, then measured from the
first, was off by the same 400 samples; the spike now measures the
spacing from the second strike. The second run: 19 strikes, 19 notes;
from the callback to the note 8 to 26 ms, 17 ms on average (standard
deviation 5 ms); the spacing within −12 to 114 samples (2.6 ms) of
the strikes'. The first run's notes 2 to 18 spread over 52 samples.
So the delay after the physics step is the same for every strike to
between 1 and 2.6 ms, from run to run. The delay from the
physics callback varies with where the strike fell in its frame,
because the place is kept on purpose. Nothing was changed for it;
the owner heard the delay at the first checkpoint and accepted it. The audio device's own output latency is
not in these numbers.

**Spike S4** measured the streamed fields offline: pressure driving
the level of a plain patch (no modulation, sustain at full) along a
2 Hz sine, on frames of uneven length (0.7 to 1.3 of 1/60 s) with one
hitch of 50 ms, then a jump from 0.2 to 0.9. In percent of the sine's
swing, and of the jump for the overshoot:

| Form | Lag | Error after the lag | Roughness | Error at the hitch | Overshoot on the jump |
| --- | --- | --- | --- | --- | --- |
| Ramped | 18 ms | 1.0 % | 0.42 % | 19.5 % | 0 % |
| Predicted | 2 ms | 1.3 % | 0.34 % | 18.3 % | 32 % |

Both forms are smooth at the frame rate. The predicted one takes the
frame of delay away and overshoots a sudden change by a third, as
Sound [Design](../Sound/Design.md) §10.25 says. The player streams
ramped by default (a strike's `force` jumps), and a scene may choose
the predicted form; which one a held gesture wants is a question for
the second checkpoint.

## 10. Testing and measuring

- **Takes** (`ChannelTake`). A take holds a channel's streams as they
  were: the schema's name and fields, then each stream's begin, end,
  reason and its row of values at each step, times in seconds from
  the take's start, as JSON. `ChannelTakeRecorder` records a channel
  as a listener; `TakePlayer` is a source that writes a take into a
  channel on the hub's clock, once or in a loop with a gap, the fixed
  fields at the begin and the final ones at the end; `TakeBuilder`
  writes a take in code by field name, for tests that need the same
  contacts with one quantity changed. A take played back and recorded
  again gives the same streams, times and values. A player whose
  channel's schema does not have the take's fields at the same places
  says so and plays nothing.
- **Mappings** are tested by contacts whose answer is known: a
  perpendicular strike is harder than a grazing one of the same
  momentum; more momentum is more energy; the pitch and the place of
  the object hit; every problem of validation.
- **The player**, behind both maps, is tested against the recording
  stand-in (`GestureToVoiceTests`): every
  begin a note-on at its frame with its shape, streams from the next
  step, every end a note-off with its release at its time, the
  reasons, the steal, a voice the synth lost, the tail.
- **The whole path** is tested offline. `GestureHarness` plays a take
  through a gesture mapping and a sound mapping, on a hidden hub stepped at
  60 Hz, into the recording stand-in; `GestureRender` renders the events with
  the patch it is given and the factory tables, with the limiter, and
  measures each note: its rise (10 to 90 % of its peak), its level, its
  spectral centroid over its first 200 ms, its fall (from the note-off
  to 30 dB down) and its ring. The same take gives the same samples
  every time. The relations to assert for each patch are monotonic:
  more `hardness`, a shorter rise; more `energy`, a higher level; more
  `brightness`, a higher centroid; a different `lift`, a different
  fall. No test asserts that a note sounds good. A take of the
  `gesture` schema goes straight to the sound map, with no gesture map, so
  the mapping of a patch can be measured one field at a time.
- **The four patches** (`PatchResponseTests`, 16 cases): for each
  patch, one note at 0, 0.5 and 1 of a field, the others neutral. All
  relations hold. More hardness: onsets of 17, 3 and 0.3 ms on the
  struck bar, 12, 3 and 0.3 ms on the string, 287, 164 and 35 ms on the
  glass, 263, 102 and 25 ms on the breath. More energy: −30.6, −18.9
  and −14.3 dB on the bar, and a ring of 310, 690 and 1438 ms. More
  brightness: centroids of 314, 478 and 881 Hz on the bar, 1561, 1880
  and 3167 Hz on the glass. More lift: falls of 690, 825 and 986 ms on
  the bar, 1460, 2333 and 3970 ms on the glass.
- **The onset.** The rise from 10 % to 90 % of the peak is read on the
  sound section's 10 ms envelope, so it cannot be shorter than about
  5 ms, and a level that goes on rising after the attack (the breath's
  slow filter modulation) moves its end. The hardness relation is
  therefore asserted on the onset, from the note-on to half of the
  peak, which neither changes.
- **Spike S3** (offline, `ReedLead`): a note's shape is heard from its
  first sample and a release factor sent with the note-off shapes the
  release. A soft onset (hardness 0, attack offset +2) rose in 64 ms, a
  hard one (−2) in 7 ms, a neutral one in 17 ms (onsets of 40, 2 and
  10 ms); a lift of 1 (release offset +2) fell in 772 ms against
  192 ms, four times as long.
- **Reports.** Measuring tests write their numbers to
  `Unity/Temp/VirtualInstrument/<name>.txt`.
- **Scenes** are built by code and opened by tests, with sources that
  are a function of the time, as in the other sections
  ([Demos](Demos.md)). The first, `1 Strike Bench`, is played live by
  its test for one pass: every strike a gesture and a note, and the
  relations of the mapping seen in what physics gave. The second,
  `2 Hold And Twist`, is played live by its test for one pass on each
  held patch, and the test reads what the synth did with each changing
  field: the level against pressure, the pitch against twist, from the
  synth's published voice state. The third, `3 Bars And Strikers`, is
  played live for 21 drops: each drop's striker is found by the
  `actor` of the contacts that begin, and its first contact must be
  with the bar it was dropped on and be heard at that bar's pitch; the
  nail must be harder and brighter than the palm, the heavy striker
  stronger than the light one. The fourth, `4 Mapping Comparison`,
  plays a take recorded from scene 1 (`Phase1/Takes/StrikeBench.json`:
  the sharpness and the mass sweeps, 14 strikes) through each of its
  three lanes, offline through the harness and live in turn; the
  tests assert what each lane changes (§11.3).
- **Checkpoints.** The plan names the moments where the agent stops
  and the owner listens.
- **Cost** (`GestureCostTests`, explicit, category
  `InstrumentPerformance`; report `Cost.txt`). The hub stepped on a
  manual clock with live collision contacts whose fields change every
  frame, two ways: the two channels alone, and with the gesture map
  (the default collision mapping). Best of five runs of 600 frames, in the Editor on the Mac
  (Apple silicon), Edit Mode:

  | Live streams | Channels alone (µs a frame) | The map | The map per stream |
  | --- | --- | --- | --- |
  | 1 | 0.7 | 1.8 | 1.8 |
  | 8 | 3.2 | 13.8 | 1.7 |
  | 32 | 12.5 | 54.5 | 1.7 |
  | 64 | 24.7 | 108.4 | 1.7 |

  It grows with the streams and with nothing else (ten fields of up to
  four terms each, every frame). What follows it, the sound map and the
  player, is in §15.7. There is no budget (plan D18).
- **Allocation.** The gesture map with six live streams, and the sound map
  and the player with six live gestures, allocate 0 bytes over 200 frames
  (measured with `AllocationProbe`). What the synth target does with the events is the
  sound engine's, and not measured here.

## 11. Decisions and their reasons

### 11.1 Taken by the owner on 2026-12-19

| Question | Decision | Reason, or what it replaced |
| --- | --- | --- |
| The name | Virtual Instrument, with packages `com.sonosthesia.instrument*` | The brief's folder was `Docs/VirtualIntrument`. The longer `com.sonosthesia.virtualinstrument` was offered, to avoid any confusion with the sound engine's "instruments", and not taken |
| What moves the primitives in Phase 1 | Physics and scripts, in the Editor only | Every contact can be repeated, so every mapping can be measured. Hands and controllers are a later phase |
| Pitch in Phase 1 | From the object that is hit | It keeps every contact measurement free for dynamics |
| The kinds of contact | Strike and hold, using both the collision and the overlap (touch) interfaces | The brief asks for aftertouch as well as attack |
| How notes get their own envelopes | The sound engine is changed, in a Sound phase written as a prerequisite | Streaming a level from outside cannot shape an attack shorter than a frame or two, which is where a nail and a palm differ; a voice of the section's own would not play the wavetable patches |
| How wide that Sound phase is | Both note instruments, absolute per-voice values, and streams without their interval of delay | So that this section starts on a finished control surface |
| The envelope model | Stage factors on every envelope | Morphing between two drawn envelopes was offered and is in the Sound backlog |
| Where the contact description is built | In the channels packages, in a Control Channels phase of its own (Phase 6) | The brief says to extend and improve the existing representations. A new source in this section was offered and not taken |
| The vocabulary of the note channel | Gesture terms, ten fields | Envelope terms would tie every mapping to one envelope model; starting from the MIDI `note` schema would start from MIDI's vocabulary |
| Where sharpness comes from | Authored per object | Geometry of the primitive and the measured contact patch were offered; both are in the backlog |
| Where the authored values live | In `com.sonosthesia.channels.interaction`, written into the stream | The mapping stays a function of one stream, and a take holds everything |
| How the mapping is expressed | An operation of this section with a mapping asset | Extending *Map* in the channels core, and a class per mapping, were offered |
| The scenes of Phase 1 | Four: a strike bench, hold and twist, bars and strikers, a comparison of mappings | |
| Which instruments Phase 1 plays | The wavetable instrument only | As the brief says |
| Control Signals in Phase 1 | No part | Contacts and gestures are streams. Signals are for what lasts a scene's whole life, later |
| The owner's checks | The agent stops at named checkpoints | Nothing in Sound or Control Channels has been listened to yet, and this section's aim is perceptual |
| What follows Phase 1 | Hands and controllers in VR, on a PC VR headset run from a Windows machine | The development machine is a Mac, which cannot drive such a headset |

### 11.2 What the reading of 2026-12-19 showed

Read in the code and the documents of the two sections, before any
decision was put to the owner:

- **Envelopes are per patch.** The wavetable instrument's note-on
  takes a pitch and a velocity. A change of an envelope parameter
  makes every sounding voice read its envelopes again. No envelope
  time or curve is a destination of a route or of a per-voice offset.
  Velocity scales the amplitude and is a route source.
- **Per-voice offsets exist** on all 38 destinations of the wavetable
  instrument, and an offset sent at the note-on's frame is in force
  from the first sample. Absolute per-voice values were not built.
- **A stream is heard one interval late** by design, and inputs must
  send from `Update`.
- **The contact schemas are thin**: no incidence, no split of the
  velocity along and across the normal, no mass or momentum, no
  sharpness, no depth, one contact point, and a twist about one axis
  in the touch schema only.
- **The *Map* operation takes one input per output**, with a range, a
  curve, a step or a gradient, and no arithmetic between fields.
- **No component joins a channel to the sound engine.** Control
  Channels lists "the synthesizer's voices as a consumer" as its first
  item after its phases, in a package that depends on channels and the
  sound engine.
- **Operations can be written outside the channels package**: the
  base classes are public. Whether everything a follower needs is
  public is spike S2 of Phase 1.

### 11.3 Taken while building Phase 1

Taken by the agent, logged in the plan's §9, and not confirmed by the
owner ([Backlog](Backlog.md) §1).

| Question | Decision | Reason |
| --- | --- | --- |
| What the runtime refers to | The channels core, the interaction package and the sound engine (plan D3, corrected at M0) | The pitch of the object hit is found through the interaction package's registry of endpoints, which D3 had left out |
| Whether a follower can be written outside Control Channels (spike S2) | Yes: `GestureMap` derives from `FollowOperation` and registers the `gesture` schema through the public interface alone; nothing was missing | |
| How four terms combine to a neutral field | A fourth way, the geometric mean, beside the product, the sum and the largest (plan D5 named three) | Four terms at 0.5 multiply to 0.06; their geometric mean is 0.5 |
| Where on the object | Two derived inputs, `surface.x` and `surface.y`, from the object's collider | `point` is in the world and means nothing to a mapping until it is put on the object |
| Pitch in a mapping | Refused, with a problem | The pitch is the object's (§6), so a row for it would be ignored |
| When a begin is heard (spike S1) | At `FrameAfter(its time − the previous step's time)`, unchanged | Measured: the same delay after the physics step for every strike, to 1.3 ms |
| The form of a stream (spike S4) | Ramped by default; predicted chosen per player | Both smooth; the predicted form overshoots a jump by a third, and a strike's force jumps |
| A note cut by a steal or a kill | The amplitude release 6 octaves shorter, then the note-off | The shortest release the instrument has, without a click |
| How scene 4 compares mappings (M9) | One take, one synth: the take loops with a gap of 2 s, and each pass goes through the next lane's gesture mapping and sound, set in the gap; the readings of every lane are shown side by side in a table | Two or three synths heard at once would hide each other; one after the other, the ear compares and the table keeps the numbers |
| Which mapping scene 4 sets against the default (M9) | *Heavy is dark*: the default collision mapping with `brightness` the mean of the striker's sharpness and the inverse of its mass (on a log scale, 0.01 to 1 kg) | It makes one field of the gesture differ while the take stays the same, which is what the scene is for. The third lane is the default mapping into the plucked string: one gesture, another patch |
| How pressure brings a held note's level (M8) | The held patches at 0.34 of their level, and pressure on `Level` and on the amplitude peak, +1 each | A level offset is a factor on the patch's level (§7). Built first as `Level` +0.6 on 0.4, pressure raised the glass by 1.4 times, where the row meant 2.5 |

### 11.4 Taken while building Phase 2

Taken by the agent, logged in the plan's §9, and not confirmed by the
owner ([Backlog](Backlog.md) §1).

| Question | Decision | Reason |
| --- | --- | --- |
| Where the library's data lives | `PitchLibrary/` in the package, not `Library/` (plan §5.2) | `Unity/.gitignore` ignores `[Ll]ibrary/` at any depth |
| The octave of middle C (D4) | A field of each layout's pitch set, default 4 | It travels with the layout, its JSON and its preset; a project setting would be a dependency the scene does not show |
| How an arrangement is held (spike S2) | An enum and one serialised block of parameters per arrangement; the spike was not run | It keeps every arrangement's settings when the kind changes, writes plain JSON, and lets a prefab override one parameter, with no `SerializeReference` (Control Channels lost such a field across a reload) |
| A template's contact | A touch volume or a collision source; a pointer only through a prefab template | A prefab may carry any source; the layout then writes only `ContactPitch` |
| When the layout is made again | Only when a hash of its definition differs from the one it was last made from | Opening a scene, selecting the layout or reloading scripts must not change the scene (plan rule 6) |
| Static state in the pitch assembly | None | It has no engine reference, so cannot carry `[NoAutoStaticsCleanup]`, which Unity's analyzer asks of a mutable static |
| The default channel names | `layout-touch` and `layout-strike` | A hub refuses a dot in a channel name (Control Channels Design §4.1); spike S3 found the first names, `layout.touch` and `layout.strike`, refused. The layout now reports a name a hub would refuse |
| Where a label is drawn | At the top front edge of the element, not its centre | On a keyboard a ghost key stands between two keys of the scale, and labels at the centres overlapped |
| A tuning's text as a degree name | Decimal cents shown without trailing zeros; the full text still names the degree | Scala files write cents as `100.00000`; on a layout with no scale every label was that long |
| A cylinder element's collider | A convex mesh collider of the cylinder, in place of Unity's capsule | On a flat cylinder (a drum head, a cymbal) the capsule is a ball: a mallet struck it, and a finger touched it, far from the drawn shape |
| How the presets are kept | Made by code in the runtime (`LayoutPresets`), written as assets by a menu that keeps their GUIDs; a test fails when an asset differs from its code | A run-time tool can make a preset with no asset; the assets are what the window lists and what a user saves beside them |
| A change in Play Mode | The Editor's hooks make the layout again with the run-time factory | Undo has no meaning for a change made while the scene plays, and the run-time factory is the one a player uses |
| The mallets of `3 Kit And Bars` | Swept (*Continuous*) collision, put away 0.3 s after they are let go | A speculative contact began a collision stream on the bars beside the one struck; a bounce fell back on the bar 0.36 s after the drop (§13.6) |
| How the finger of a scene presses an element | Along the element's own up, to its top face | A pad of a dome faces its centre; pressing down the world's up crossed it edgewise |

### 11.5 Taken while building Phase 3

What a layout on curves is, and that its curves can be Unity's splines,
the owner decided (2026-12-23 and 24). The rest was taken by the agent,
logged in the plan's §9, and is not confirmed ([Backlog](Backlog.md) §2).

| Question | Decision | Reason |
| --- | --- | --- |
| When a layout follows its properties | Always, with no switch | A step of a drag with undo takes 1 to 2 ms for 32 objects and 16 for 128 at the most measured (§13.8, §13.15) |
| Layouts saved before | Left as they are until their next change; the rule that made them has a number (`PitchedLayout.HashRule`) | Opening a scene must not change it |
| How two faces are kept from flickering | Each object that shares a plane is made smaller by a fraction of a millimetre, in layers | Lifting neighbours leaves the ends of equal bars in one plane; a depth offset needs a material per layer (§13.11) |
| What Unity's Move tool does to an object | It moves the arrangement, where a parameter follows from it | The owner pulled one string and expected the arc to move (Checkpoint 3a) |
| How a layout keeps a spline | As a copy of its segments | The solver, the presets and a player then need no Splines package (§13.14) |
| Following a spline, and undo | Not recorded | The spline's own undo brings the layout back; a step of its own would be undone and at once made again |

### 11.6 Taken in Phase 4

The owner decided on 2026-12-25 that every synth has a voice channel and a shared
one, with common words and signed macros (*Synth control rules* in
[Unity/AGENTS.md](../../Unity/AGENTS.md)). The owner confirmed the plan's
sixteen defaults on 2026-12-26, after the close, among them a word found by its
macro's name and the plain sum. The one that kept the older path the owner then
reversed the same day (the last row).

| Question | Decision | Reason |
| --- | --- | --- |
| The instruments drawn as graphs | Not on the channels (the owner, 2026-12-26) | Each graph is an instrument of its own. How it would declare the fields of its channels, and tell those of one voice from those all voices share, needs work first |
| Where the bridge is | A package of its own, `com.sonosthesia.sound.channels` | Neither the channels nor the sound engine knows the other, and gestures are only one of the things that can play a synth |
| How a word finds what it moves | By the macro's name in the patch, in any slot | The slots of old patches could not move: the moods of three scenes choose macros by number |
| How pulls combine | A sum around the rest, clamped once in the engine | Equal and opposite pulls cancel, and the sum is back at 0 to the bit when all have let go |
| A field a synth has nothing for | A *lack*: listed with the reason, and no problem | One mapping plays every instrument, so most of them lack something |
| Two mappings for one voice channel | A channel each and a *Channel Merge* | One operation writes a channel, by Control Channels' rule |
| A voice begun before the synth has audio | It waits | A drone that begins in a scene's first frame was lost |
| The older path | Removed (the owner, 2026-12-26): `GestureVoices` and `GestureResponse` are gone, and the scenes made with them play through a sound map and a voice player | So that there is one API and one expected way to write such code. The sounds of the older scenes were kept: their rows became sound mappings, compared first (§15.5). The price is a dearer contact (§15.7) |

## 12. Risks and open questions

| Risk or question | Where it is answered |
| --- | --- |
| The hub's step and the generator's send point may put a frame between a strike and its sound | Phase 1, spike S1: answered. The note is sent in the frame of its physics callback, at a delay after the physics step that is the same for every strike to 1.3 ms (§9). The owner heard it at the first checkpoint and accepted it |
| The three stages may not be what is heard as attack, decay and release on every patch | Sound Phase 6, spike S1: answered. Every measurable release follows its factor; 10 of the 13 attacks over 20 ms do (Sound [Design](../Sound/Design.md) §10.25) |
| Physics may not say how two bodies part | Control Channels Phase 6, spike S1 |
| A body at rest may begin many notes | Control Channels Phase 6, M4 |
| Which way `lift` should act: a striker that leaves fast lets a bar ring, yet a key let go fast stops a note | The second checkpoint of Phase 1 kept the mappings as built: a faster lift lengthens the ring or the release. The owner has not chosen ([Backlog](Backlog.md) §2); it may differ per patch |
| One object touched through both interfaces would make two notes | Phase 1 gives each object one kind. One note across both is in the [Backlog](Backlog.md) |
| Ten fields may be too many to tune by ear | The checkpoints of Phase 1. A field no patch uses is reported |
| Sound and Control Channels were built and measured on Windows; the machine is now a Mac | M0 of each of the three phases: both finished on the Mac. This section's measurements are the Mac's |

## 13. Pitched layouts

**Built** by [Phase 2](Done/Phase2-PitchedLayouts.md), finished on
2026-12-20: the pitch assembly, the library, the layout's runtime and
the Editor's factory, the Inspector, the Scene view's labels, line,
handles, tools and overlay, the window with the library and its
ruler, five templates and eight presets, a layout changed while a
scene plays, and four scenes ([Demos](Demos.md) §6 to §9), with their
tests and measurements. **Not built**: the Inspector does not list
what reads a layout's channels (the hub lists channels, not their
readers; [Backlog](Backlog.md) §5).

[Phase 3](Done/Phase3-ShapingLayouts.md), finished on 2026-12-26,
added a layout that follows every change of its properties
(§13.8), its handles in plain sight (§13.9), the size and shape of its
objects by hand (§13.10), no faces that flicker (§13.11), and
arrangements along one Bézier curve and between two (§13.12, §13.13),
on the layout's own curves or on Unity's splines (§13.14), with two
presets and three scenes ([Demos](Demos.md) §10 to §12). What the
curves cost is in §13.15.

### 13.1 Pitch

A pitch is typed as text and kept as text with the note number it
resolved to (`TypedPitch`). `PitchNotation.Resolve` tries, in order:

| Form | Typed | Note number |
| --- | --- | --- |
| Step | `@5`, `@-1` | The step of the pitch set |
| Frequency | `440Hz`, `261.63 hz` | 69 + 12 log2(f / 440) |
| Cents | `+702c`, `-50c` | The root + cents / 100 |
| Ratio | `3/2`, `5 / 4` | The root + 12 log2(ratio) |
| Note number | `61.5` | Itself |
| Note name | `A#3`, `Bb3`, `C4 +14c` | 60 + 12 (octave − the octave of middle C) + the pitch class, shifted by 12 log2(A4 / 440) |
| Degree name | `komal Re`, `Ga'`, `Ni,` | The degree of the scale in use; `'` a period up, `,` a period down |
| Table name | `Snare`, `Ride` | General MIDI percussion |

A text that resolves to nothing, or outside 0 to 127, gives a problem
that says why. A note number is written back as its nearest note name
with cents (sharps only), which reads back to the same number.

A `Tuning` is the cents of each degree in one period, and the period
(2/1 or any other: Bohlen-Pierce's is 3/1). A `Scale` is a rising
list of indices into a tuning of a given size, with optional degree
names. A `PitchSet` is a tuning, an optional scale and a root note:
step *s* is degree *s* mod *n* of the scale, *s* div *n* periods up,
so steps count both ways. A scale written for another size of tuning
is set aside, with a problem.

### 13.2 The library

14 tunings as Scala files (`.scl`, with `! Name:` and `! Source:`
comments) and 54 scales as small JSON files (`.scale`), each naming
its source; the 72 melakarta are made by rule. Two `ScriptedImporter`s
read them into `TuningAsset` and `ScaleAsset`; `PitchLibrary.asset`
lists them all, and a scene refers to it. *Write Pitch Library*
(menu *Sonosthesia > Virtual Instrument > Pitched Layouts*) writes the
list again from the folder.

Spike S5: a saved scene with a layout depends on `PitchLibrary.asset`
and through it on every `.scl` and `.scale` file, so a player build
takes them with it. The build itself was not run.

### 13.3 The layout

```mermaid
flowchart LR
    D["LayoutDefinition<br/>(serialised in the layout)"] --> S["LayoutSolver.Solve"]
    L["PitchLibrary"] --> S
    S --> SL["slots: id, step, pitch, label,<br/>pose, size, class, ghost, overrides"]
    SL --> R["PitchedLayout.Rebuild"]
    R --> E["child objects with PitchedElement,<br/>ContactPitch, ContactProfile and<br/>a TouchSource or CollisionChannelSource"]
```

A `PitchedLayout` holds a `LayoutDefinition`: a pitch set (tuning,
scale, root, reference, octave of middle C, and a range as steps or
between two pitches), one of nine arrangements with a block of
parameters each (line or arc, keyboard, grid, ring, spiral, dome,
free, along a curve, between two curves), an order (rising, alternating from the middle, by a generator,
by hand), size by pitch (a string's 1/f, a bar's 1/√f, or a curve),
templates (a primitive with its contact and profile, or a prefab),
templates by class, the two channel names, colours, and the overrides
of single slots (pose, size, pitch, template, muted).

The solver is pure: from the definition and the library to a list of
slots and problems. **A slot's identifier is stable**: the step for
a line, ring, spiral, dome and the curves, the index in the tuning for a keyboard,
the place for a grid, the slot's own for the free arrangement; so a
wider range keeps the objects it had, and an override stays with its
slot when the scale changes. A keyboard has a key for every index of
the tuning in the range, lower or upper by a scale of rows (the major
scale by default); a key the pitch set leaves out is a ghost, drawn
grey and writing nothing (or left out).

`Rebuild` matches children to slots by identifier, makes what is
missing, writes only what differs, and removes what has no slot (and
a second object of one slot). It makes an object again when its
template's prefab, shape or kind of contact changed. An object is made
smaller than its slot by a fraction of a millimetre where its faces
would flicker (§13.11). A rebuild with
nothing changed writes nothing (tested by counting). Every write goes
through an `IElementFactory`: plain calls in a player; in the Editor,
`EditorElementFactory`, which keeps a prefab linked and records each
step for undo, and `LayoutEditorHooks.Change`, which makes a change and
its rebuild one undo step (tested: undo removes the objects made and
moves the others back). A change made outside that call (a field of
the Inspector, a paste) is seen by `OnValidate`, and the layout is made
again in the next Editor update, folded into the change's undo group
(§13.8).

The layout checks that its channels are declared on its hub (the one
above it, or the scene's default) with a schema that has a float
`pitch`, and gives the rows to add, of the pitched schemas.

### 13.4 Authoring in the Editor

All of it is in `Sonosthesia.Instrument.Layout.Editor`; no pitch or
layout logic is there. Every change goes through
`LayoutEditorHooks.Change`, so a change and the rebuild it causes are
one undo step.

**The Inspector** of a `PitchedLayout` (UI Toolkit) has five
sections:

- *Pitches*: the tuning and the scale, each chosen from the library
  with a searchable dropdown grouped by family; a scale written for
  another size of tuning is offered apart, and choosing it takes its
  tuning too. Then the root, the reference, the octave of middle C and
  the range, a line that sums up the pitch set, and the **pitch
  table**, one row per slot: the slot, its label, its pitch as typed
  (editable: a text there writes the slot's pitch override, an empty
  one clears it), the note number, the frequency, the cents away from
  12 equal steps, and *Pin*, which fixes the slot's pose where it is,
  or frees it.
- *Arrangement*: the kind and the parameters of that kind only, the
  order, size by pitch.
- *Elements*: the templates, the templates by class, the colours, the
  number of overrides with *Clear Overrides* and *Detach* (which
  leaves the objects and removes the layout, in one undo step).
- *Channels*: the two names, what is wrong with them, and *Add The
  Missing Channels To The Hub*.
- *Problems*: the solver's and the layout's.

**The pitch field** is a property drawer for `TypedPitch`, used
wherever a pitch is written (the root, an override): a text field
beside a line that says what the text resolved to, or why it did not.
It resolves against the layout's pitch set, so degree names and steps
work.

**The Scene view**, with a layout or one of its elements selected,
draws, on each repaint: a label at the top front edge of each element,
in a mode chosen in the overlay (degree name, as typed, note name,
number, frequency, or none; a ghost has no degree, so no label in that
mode); a line through the elements that play, in rising pitch; a ring
on each root; a dot on each pinned element. Decimal cents in a
tuning's text are shown without their trailing zeros (`100.00000` as
`100`).

**The handles** of the arrangement and of the objects' size show
whenever a layout is selected (§13.9, §13.10). **Two Editor tools**:
*Pitched Layout*, for a selected layout, shows the same handles
without Unity's own gizmo. *Pin Pitched Element*, for a selected
element, is a move and turn handle that sets the slot's pose. **The
overlay** *Pitched Layout* shows while a layout or element is selected:
the label mode, *Handles* (on or off), the shape of the objects and
*This One Only*, a quick choice of scale among those of the tuning's
size, the root, *Clear Overrides* and *Detach*.

**The window** *Pitched Layouts* (menu *Sonosthesia > Virtual
Instrument > Pitched Layouts > Window*) has two pages. *Library*: the
tunings and the scales, with a search (name, id, family, source) and
a filter by family; the chosen one's size, family, description and
source; and a **ruler** of one period, which draws every 100 cents in
grey (the 12 equal steps of an octave), the tuning's degrees in blue
and the scale's in orange, each with its name, its cents and its
distance from the nearest equal step; *Use On The Selected Layout*
gives the tuning and scale to the layout selected, in one undo step.
*Presets*: the presets of the project, the package's ten first, each
with what its solve gives (arrangement, number of elements, tuning,
scale, templates); *Make In The Open Scene* (under the selection, at
the Scene view's pivot, its channels added to the hub above it, one
undo step) and *Save The Selected Layout As A Preset…*.

**Presets** are `LayoutPreset` assets: a title, a description and a
whole definition, without overrides. The eight that ship are made by
code in the runtime (`LayoutPresets`: keyboard, marimba, harp,
handpan, grid in fourths, spiral, dome, drum kit), so that a run-time
tool can make them, and written to `PitchLibrary/Presets` by *Write
Presets*; a test fails when an asset differs from its code. The drum
kit is a free arrangement of eight pieces placed by hand, each pitch
its General MIDI drum name (Kick is 36), the cymbals of a class and a
template of their own. **Five templates** ship (`ElementTemplates`):
key, bar, string, pad, drum head; the *Elements* section adds one in a
click. A cylinder's collider is a convex mesh of it, not Unity's
capsule, which on a flat cylinder is a ball (§11.4).

**At run time** a script or a tool changes a layout through
`PitchedLayout.Change` (or `Replace` for a whole definition), which
makes it again with the run-time factory (§13.6). In Play Mode the
Editor's hooks do the same, with no undo.

**Spike S1** (a scene left clean, rule 6 of the plan): a saved scene
with a layout stays clean when opened, when the layout and an element
are selected (`LayoutEditorTests`), and, checked by hand on
`1 Keyboard` with the layout selected, across a clean script reload.
That reload also showed a fault of Control Channels: a
`FollowOperation` (the gesture map is one) throws in `OnEnable` after
a script reload, and stays unbound until the scene is opened again
([Backlog](Backlog.md) §8).

**Spike S4** (the cost of drawing): a dome of 128 elements, selected,
in a Scene view of 1481 × 1115 pixels, mean of 30 repaints
(`S4_TheSceneViewDrawsALayoutOf128ElementsQuickly`):

| Labels | ms drawing the layout per repaint | ms per Editor frame |
| --- | --- | --- |
| None | 0.38 | 3.1 |
| Degree | 2.83 | 5.6 |
| Frequency | 3.01 | 5.8 |

The labels are most of it, about 20 µs each; the line, rings and dots
cost under 0.4 ms. No culling of labels is needed at this size.

### 13.5 Cost at rest (spike S3)

One physics step of a layout of 128 elements with nothing touching,
measured in Edit Mode on the Mac by ticking the sources by hand (mean
of 500 steps), `LayoutSpikes.S3_TheCostOfAStepOfALayoutAtRest`, as
measured again at M13 (allocation read from *GC Allocated In Frame*
through `AllocationProbe`; the first report read
`GC.GetAllocatedBytesForCurrentThread`, which returns 0 in this
Editor whatever is allocated):

| Case | µs per step | Bytes per step |
| --- | --- | --- |
| 128 touch volumes, no actor | 30 | 0 |
| 128 touch volumes, 2 actors near | 201 | 0 |
| 128 touch volumes, 10 actors near | 889 | 1.8 (likely the Editor's other threads) |
| 128 collision sources | 5 | 0 |

A touch volume samples and tests every enabled actor at every step,
with no broad phase: about 0.7 µs per volume and actor. Ten
fingertips over 128 keys cost 0.9 ms of each physics step; a
practical touch layout is about 100 elements for two hands, or more
with fewer actors. Collision sources cost nothing at rest. A broad
phase in the touch source is for Control Channels, in its backlog.
The layout and its elements have no `Update`, `LateUpdate`,
`FixedUpdate` or `OnGUI` (tested): a layout that does not change
costs nothing in a frame but its sources' step.

### 13.6 A layout changed while a scene plays (M12)

`4 Dome And Grid` changes its layout through `PitchedLayout.Change`
while its finger plays: ten changes of arrangement, pitch set and
range, each followed by 100 frames of play
(`M12_TheDomeIsChangedWhileItPlaysAndNothingLeaks`). After every
change the layout's objects are its slots, no more and no fewer, each
`ContactPitch` its slot's pitch, and no object is left over in the
scene; every touch carries the pitch of an element as the layout then
was. In Play Mode an element removed leaves the layout at once (it is
switched off and unparented) and is destroyed at the end of the frame,
so a script reading the layout in the same frame does not find it.
`LayoutPlayer` starts its run again when the layout's objects or their
order changed, and otherwise follows them to their new places.
An element made in Play Mode is made inactive and switched on last,
once its source has the layout's channel: a source binds when it is
enabled, and an element switched on first bound to its source's
default channel (found by M12; the test fails on any channel warning).

Allocation in the frames between changes cannot be shown to be zero
in the Editor: with the overlay off, every frame allocated (median
8.6 KB), and with the whole scene switched off, every frame allocated
as much (median 10 KB, *GC Allocated In Frame* counts every thread).
What shows the layout's part is structural (no frame callback, above)
and S3. Allocation in a player is in the [Backlog](Backlog.md).

In `3 Kit And Bars`, a mallet with *Continuous Speculative* detection
began a collision stream on the bars beside the one it struck, 1 cm
away: speculative contacts reach `OnCollisionEnter`, and the collision
source's minimum impulse is 0. With swept detection each drop makes
one strike. Written to Control Channels' backlog.

### 13.7 Making a layout again (M13)

A dome of 128 touch pads made again, Edit Mode on the Mac, median of
7 runs (`LayoutCostTests`, explicit, category
`InstrumentPerformance`); allocation the least of the runs:

| Change | Editor factory, ms | KB | Run-time factory, ms | KB |
| --- | --- | --- | --- | --- |
| Made the first time | 122.8 | 1271 | 9.4 | 439 |
| Nothing changed | 0.87 | 123 | 0.85 | 123 |
| Another scale (retuned, ghosts) | 1.00 | 135 | 0.95 | 135 |
| Another tuning (every pitch) | 0.94 | 126 | 0.88 | 126 |
| Another arrangement (dome to grid) | 181.9 | 867 | 5.4 | 263 |
| A narrower range (128 to 100) | 23.7 | 343 | 0.78 | 111 |
| A wider range (100 to 128) | 146.4 | 592 | 2.7 | 189 |
| Solved only | 0.27 | 77 | 0.26 | 77 |

The Editor's factory is slow where it makes or moves objects, because
it records each for undo; in a player a new arrangement takes a few
milliseconds. A retuning touches no transform and costs under 1 ms
either way. Every rebuild allocates at least 120 KB, 77 KB of it in
the solver: nothing for a change made by hand, but a handle dragged in
VR would rebuild every frame ([Backlog](Backlog.md) §5).

These figures are Phase 2's. Its 182 ms are for a dome and a grid,
whose slots have other identifiers: the objects were made and
destroyed, not moved. Moving them is cheap (spike S1, §13.8).

### 13.8 A layout that follows its properties (Phase 3)

```mermaid
flowchart LR
    I["Inspector, paste, undo"] --> V["OnValidate"]
    H["Handle, overlay, pitch table"] --> C["LayoutEditorHooks.Change"]
    A["Library or tuning file<br/>imported again"] --> Q
    V --> N{"Changed since<br/>last made?"}
    N -- yes --> Q["One pending rebuild<br/>per layout"]
    Q --> E["Edit Mode: Editor factory,<br/>in the change's undo step"]
    Q --> P["Play Mode: run-time factory,<br/>no undo"]
    C --> E
    C --> P
```

- **What is compared.** A hash of the definition's shared settings and
  of the block of the arrangement in use, and beside it the library,
  prefabs and materials the layout was last made from, by reference: a
  hash cannot hold them, because Unity's identifiers for assets change
  between sessions. A change in the block of another arrangement
  makes nothing again. An element also remembers its prefab by
  reference, so that another prefab of the same name is seen.
- **Play Mode.** A field changed in the Inspector is followed in the
  next update, with the run-time factory and no undo. An object is
  moved, resized and retuned in place, and made again only for another
  shape, contact or prefab. The change is lost when Play Mode stops, as
  everywhere in Unity; the window's *Save The Selected Layout As A
  Preset…* keeps one.
- **Many changes, one rebuild.** Requests are gathered per layout until
  the next Editor update (`LayoutEditorHooks.Request`, `Flush`).
- **Imports.** A `.scl`, a `.scale` or a library imported again makes
  the layouts of the open scenes again, only those whose pitches are
  no longer what the library gives. A closed scene is not touched:
  when it is opened and its layout selected, the Inspector says how
  many objects are not as the layout would make them now, with a
  *Rebuild* button.
- **A material taken away.** An element whose template no longer has a
  material takes its primitive's own, when the one it has was the
  layout's; one given by hand stays.
- **Older layouts stay as they were saved.** A layout saves the version
  of the rule its hash was made with (`PitchedLayout.HashRule`). One
  of an older version takes its present state as its own, in memory
  only, and changes at its next change or by *Rebuild*. So a field
  added to the definition does not mark every scene changed. A test
  holds the list of the fields the hash covers, and fails when one is
  added without raising the version. **Spike S4**: a scene saved by
  Phase 2, kept as a fixture (`Tests/Layout/Fixtures`), stays clean
  when opened, selected and after an import; then follows a change, and
  is as it was found after one undo.

**Spike S1**: with undo recorded, a step of a drag that moves every
object, and the whole Editor frame with the Scene view and the
Inspector drawn (median of 40 steps, the Mac; the objects overlap their
neighbours, so the pass of §13.11 is at its dearest; before that pass
the steps took 0.6 and 1.2 ms):

| Objects | Step, ms | Whole frame, ms |
| --- | --- | --- |
| 32 | 0.9 | 13.2 |
| 128 | 6.3 | 10.5 |

Measured again at the close, with the handles drawn and the Inspector
open, which those frames may have been without: 1.5 and 8.6 ms a step,
12 and 25 ms a frame (§13.15).

So no second path without undo was built for slow drags, and there is
no switch to turn the following off.

### 13.9 The arrangement's handles

`Arrangements.ControlPoints` lists the points, each with its kind, its
axis and the start of its line; `ApplyControlPoint` writes one moved,
and `DescribeControlPoint` gives its value as text. All three are in
the runtime, for a VR tool to use as well. `PitchedLayoutHandles`, in
the Editor, draws and drags them:

- A point moved anywhere is a square dot, dragged in the plane of the
  layout; the one last clicked also shows its three axes. A point tied
  to an axis is a ball that slides along it, with a line from the
  centre it is measured from.
- The value shows beside a handle while it is dragged (`bend 70°`).
- The whole drag is one undo step.

**Unity's own Move tool on an object of the layout** moves the
arrangement, and every object goes with it (`Arrangements.MoveSlot`,
`LayoutEditorHooks.MoveElement`). The owner asked for it at Checkpoint
3a: clicking a string and pulling it is the first thing tried, and it
moved that string alone, off its arc.

| Object moved | What follows |
| --- | --- |
| The first or last of a line | That end of the line |
| Any between them | The bend, so that the arc passes as near as it can; a move along the arc or upwards does nothing |
| The first or last along a curve | That end of the curve, with its handle |
| Any between them | The curve's two handles, so that it passes where the object is taken; a move along the curve does nothing |
| One between two curves | Both curves, by the same distance: their ends, or their handles |
| One of a ring, a spiral or a dome | The radius |
| One of a grid | The size of the cells |
| One of a free arrangement | Its own place, alone |
| A key of a keyboard, the centre of a ring | It is pinned where it is put: no parameter follows from it |

It moves alone, pinned, with *This One Only* on, with the *Pin Pitched
Element* tool, or when it is pinned already; *Clear Overrides* gives it
back to the arrangement. Only one object selected counts, moved in the
Scene view; a place typed in its Transform moves it alone, until the
layout is next made again. Unity's Rotate and Scale tools do the same.

The arrangement's points also show while one of its objects is
selected, except one under the gizmo.

Drawn beside Unity's Move gizmo, three things needed care:

- **Spike S3**: a press on a dot is the dot's and a press on an arm is
  the gizmo's, when they are apart. Where an arm passed behind a dot,
  the gizmo won, and the drag moved the whole layout; a handle under
  the mouse now always wins.
- A point on the middle of the gizmo is drawn beside it, joined by a
  dotted line. With *Center* chosen in Unity's toolbar, that middle is
  the middle of the objects, not the layout's origin.
- The controls of every handle are reserved before any is drawn.
  Otherwise the axes, which move to the point just clicked, change the
  others' numbers in the middle of a press, and the drag is lost.

The spiral's *rise* is at its middle: over the *growth*, where it was,
each hid the other at no rise.

### 13.10 The size and shape of the objects

`ElementSizes`, in the runtime, gives the faces of a slot that can be
dragged and applies one dragged. The object that shows them is the
element selected; with the layout selected, the element selected last,
or the middle one of the range (the next, when a point of the
arrangement lies on it). A face changes the size on both sides, because
the arrangement decides the centre. It writes:

| Case | Written |
| --- | --- |
| Most arrangements | The template's `size` |
| Keyboard, lower key | `keySize` |
| Keyboard, upper key | Width and length: `upperScale`; its far end stays. Height: `keySize` |
| The axis of *Size By Pitch* | `lengthAtLowest`, so that the others keep their law. The handle stops at the least and the greatest, and says so |
| *This One Only*, or a slot with a size or a template of its own | The size override of that slot |

A drag is counted from the slot as it was at the press. On a keyboard a
wider key moves every key after it, and a width counted from the key's
new place would run away.

**Shape.** The overlay's row *Cube*, *Cylinder*, *Sphere*, *Capsule*
changes the shape of the shown object's template; with *This One Only*
the slot gets a template of its own, copied from the one it had. A
prefab has no such row.

**What contact can follow.** Unity scales a sphere's collider by its
largest side and a capsule's radius by the larger of its two. So a
sphere has one size and a capsule two, whichever face is dragged, and a
template typed with others in the Inspector gets a problem.

Beside Unity's gizmo, only the faces away from its arms are shown; the
two faces of an axis do the same. A small object has its dots around
it, joined by lines.

### 13.11 No faces that flicker

Two faces fight when they lie in one plane, face the same way and
overlap. `FaceFighting`, the solver's last pass, finds such pairs among
the objects that meet, as boxes, and gives each object a **layer**: the
lowest that leaves it clear of the objects before it, in the order of
their identifiers. An object of layer *k* is made smaller by *k* times
0.25 mm on every side, about its centre. Nothing is moved, and the slot
keeps its true size (`Size`, with `Inset` and `MadeSize` beside it),
which the handles, the Inspector and the overrides show.

**Spike S2** (a box and the same box moved sideways by 20 mm, 16 views,
3 to 80 degrees up, at 0.3 to 5 m, near planes of 3, 20 and 300 mm):
with no inset, 40,000 to 97,000 pixels were drawn in the wrong colour;
with 0.01 mm and more, none. 0.25 mm leaves room for a coarser depth
buffer than the Editor's.

| Layout | Pairs that fought | Layers |
| --- | --- | --- |
| Keyboard preset (the far ends of its keys) | 20 | 1 |
| The other nine presets | 0 | 0 |
| 15 bars 50 mm wide, 40 mm apart | 14 | 1 |
| The same on an arc of 120°, 55 mm apart | 14 | 1 |
| A ring of 9 pads 80 mm wide, radius 80 mm | 12 | 1 |
| 15 bars fanned by 4° each | 27 | 2 |
| 15 bars 50 mm wide, 10 mm apart | 50 | 4 |

None fights after the pass, by a checker written apart from it. An
object is never made smaller by more than a tenth of its thinnest side
on a side. Where more objects lie over one place than that leaves
layers for, a problem names the slots: in a sweep of 120 layouts, 41
said so, each packed closer than its thickness allows. An object 2 mm
thin has no layer to give.

A sphere or a capsule has no flat face and is left alone. A cylinder is
judged by its box, which may inset one for nothing and never misses
one; a prefab by its slot's box, which misses faces inside it.

**Overlaps.** Objects may overlap. The Inspector says how many pairs of
those that play do, since one finger there plays two notes. The two
rows of a keyboard are not counted.

Solving 128 bars that each overlap their nine nearest took 7 ms (median
of 20); the pass is most of it.

### 13.12 Along a curve

`ArrangementKind.Curve` lays the objects out along one cubic Bézier
curve (`CurveShape`: two ends, and a tangent handle at each, kept as an
offset from its end, so that an end moved takes its handle along).
`CurvePath` is its mathematics, in the runtime: a solve makes one and
drops it.

- **Places are parts of the curve's length**, even or by interval, as
  on a line, read from a table of 128 straight steps. The curve's own
  parameter runs slowly near a short handle, and objects spread by it
  would bunch there. A straight curve gives the line's places to a
  tenth of a millimetre, whatever its handles.
- ***Follow*** (the default): an object's x is the curve's direction,
  and its up is carried along the curve with the least turning, so it
  never flips where the curve climbs steeply or bends back. That
  leaves one angle free for the whole curve, and it is chosen so that
  the ups, taken together, are nearest to upright. A curve on a table
  has every up exactly up; one that only climbs has them towards the
  player.
- ***Level***: the objects stay level and turn with the curve as seen
  from above, as the line's do.
- ***Roll*** turns every object about the curve's direction.
- **A place with no direction** (a handle of no length, a cusp) takes
  that of the nearest place that has one. A curve of no length is a
  problem, and its objects are all in one place.

*Order* and *Size By Pitch* work as on a line.

### 13.13 Between two curves

`ArrangementKind.TwoCurves` fits each object between two curves, *a*
and *b*: from its place on *a* to the same place on *b*, both as parts
of the curve's length. The curves decide the length and the turn.

- **The attach points** are the centres of the object's two end faces,
  across its *Long Axis* (Z for a bar, Y for a string). They lie on the
  curves to a tenth of a millimetre. An object made smaller against
  flicker (§13.11) stops short by its inset, a fraction of a
  millimetre. *Margin A* and *Margin B* hold an end back from its curve,
  or below 0 let it reach past.
- **Up** is the normal of the surface between the curves, on the same
  side of it for every object. Objects that lie have the upper side up;
  strings have their x along the curves.
- ***Fill*** gives each object the room to its nearer neighbour, at the
  narrower end, less a gap. Neighbours never overlap then, and gaps
  open at the wide end, because a primitive does not taper. The width
  handle writes the gap. The default is the template's width.
- **Set aside, with a problem**: *Size By Pitch* on the long axis. On
  the width it takes the place of *Fill*.
- **Spans shorter than 5 mm** are held at 5 mm, and named.
- **Curves that run in opposite directions** give objects that cross.
  They are found by the lengths of the spans, which would be shorter
  with one curve reversed, and not by the curves' directions alone,
  which do not tell for curves that bend round. The Inspector then
  offers *Reverse Curve B*.
- **A size of its own** (*This One Only*) keeps the curves' length,
  unless the object is pinned: it would stay behind when a curve moves.

**The handles.** Each curve is drawn, *a* in blue and *b* in pink, with
its two ends and its two handles as dots, each handle joined to its
end. Between two curves each also has a dot at its middle, *curve a*
and *curve b*, which moves the whole curve; the distance between the
two shows while it is dragged. Curves that stand (a harp) have their
dots dragged in the upright plane they stand in, the others in the
layout's. A click on a dot shows its three axes, as elsewhere. The
length has no size handle.

An object pulled across its curve by Unity's Move tool bends it there:
the two handles change, each by its share at that place, and the ends
stay. A handle grows to one and a half times the distance between the
ends at most. The first version followed a pull *along* the curve too,
which its ends and its spacing do not allow, and folded the curve to
do it.

### 13.14 On Unity's splines

A curve of a layout can be a spline of the scene, drawn and shaped with
the spline tool of Unity's Splines package, with as many knots as
wanted, open or closed. The owner asked for it on 2026-12-24, the
layout's own curves kept.

```mermaid
flowchart LR
    T[Unity's spline tool] --> S[SplineContainer]
    S -- "read, when it moved" --> L["LayoutSplines<br/>(a LayoutCurveSource)"]
    L -- "segments, in the layout's frame" --> D[LayoutDefinition]
    D --> R[solve and rebuild]
    M[Unity's Move tool on an object] --> D
    D -- "written back" --> L --> S
```

- **The definition keeps a copy**, a list of cubic segments in each
  `CurveShape`. A spline is a chain of such segments, so the copy is
  exact. The solver reads only that: it stays pure, a preset saved from
  such a layout has the curves, and so has a project without the
  package. `CurvePath` measures the chain as it does one segment.
- **The assemblies.** `LayoutCurveSource`, in the layout's assembly,
  knows no spline. `LayoutSplines` is in
  `Sonosthesia.Instrument.Layout.Splines`, with an Editor assembly
  beside it; both are compiled only when `com.unity.splines` is
  installed (`SONOSTHESIA_SPLINES`), and the package does not require it.
- **Following.** In the Editor, `LayoutCurveFollower` compares each
  layout's copy with its splines in every update and makes the layout
  again when a point moved by more than 0.01 mm. It looks, and does not
  wait for an event, so that an undo, a move of either object and any
  tool are followed alike. When all move together, nothing is made
  again. In a player there is no such look: a script that moves a
  spline calls `Follow`.
- **Undo.** Following is not recorded. The spline's own undo brings the
  layout back, in one step.
- **An object pulled** changes the segments, and they are written to the
  splines: an end moves the end knot, another place moves the two knots
  beside it, each by its share. Knots keep their tangent mode. A spline
  of two knots is bent by its handles, and those then become free
  (*Broken*).
- **The dots of the layout** are not shown for such a curve: its knots
  are the handles.
- **A closed spline** leaves one step between the last object and the
  first.
- **Not read**: a knot's rotation. How the objects turn is the
  arrangement's (§13.12, §13.13).
- ***Reversed*** takes a spline from its end; the spline is not changed.
  *Reverse Curve B* sets it, and the menu does when two selected splines
  run in opposite directions.
- **A spline taken away** (the field emptied, the object deleted) leaves
  a curve of the layout's own, of one segment, with the same ends. When
  the component is removed the curves stay as they were, and *Take The
  Curves Back* gives them handles again.

The spline's own curves are drawn by Unity, whichever object is
selected; the layout draws its copy over them when it is selected.

### 13.15 What a layout on curves costs (M10)

128 bars on curves about 1 m long, Edit Mode on the Mac, median of 21
(`ShapingCostTests`, explicit, category `InstrumentPerformance`; the
runs of the day agreed to about a tenth). Each arrangement is measured twice: with
bars 4 mm wide that do not touch, and with bars 50 mm wide that each
overlap about a dozen others, the dearest case for the pass against
flicker (§13.11).

| 128 bars | Pairs that overlap | Solve, ms | Of it the pass, ms | Moved, with undo, ms | Moved, run time, ms | Moved, run time, KB |
| --- | --- | --- | --- | --- | --- | --- |
| One curve, apart | 0 | 0.7 | 0.2 | 2.8 | 1.3 | 137 |
| One curve, packed | 757 | 7.0 | 6.5 | 9.2 | 7.6 | 291 |
| Two curves, apart | 0 | 0.6 | 0.05 | 2.7 | 1.2 | 140 |
| Two curves, packed | 868 | 9.7 | 9.2 | 13 | 10.4 | 428 |
| Two Unity splines, apart | 0 | 0.6 | 0.05 | 1.3 | 1.3 | 145 |
| Two Unity splines, packed | 747 | 8.1 | 7.6 | 8.8 | 8.9 | 314 |

- **Without the pass a solve takes 0.5 ms on any of the three**, against
  0.27 for Phase 2's dome (§13.7). Splines of three and four segments
  cost no more than one segment.
- **The pass costs only where objects meet**: next to nothing when they
  are apart, and nearly the whole solve when they are packed.
- **On splines the Editor saves the undo**, since following is not
  recorded (§13.14).

A drag of a handle or of a spline's knot, one step a frame, with the
layout selected, its handles drawn and its Inspector open (median of 40
steps; the range is over the three kinds of curve and two runs):

| Objects | Step, apart, ms | Step, packed, ms | Whole frame, apart, ms | Whole frame, packed, ms |
| --- | --- | --- | --- | --- |
| 32 | 1.4 to 2.4 | 1.7 to 2.0 | 12 to 13 | 11 to 13 |
| 128 | 2.5 to 3.5 | 12 to 16 | 18 to 20 | 26 to 32 |

Now and then a single step took about 35 ms more; why was not looked
into.

**The Inspector was the dearest part, and was changed.** It showed the
layout twice a step, once when it was made again and once when its
serialised values were seen to change, and solved it twice each time. A
packed 128 then took 26 to 36 ms a step and 54 to 72 ms a frame, past
what spike S1 had asked for. It now shows what the rebuild solved, and
solves again only when the definition is another than the one it shows,
as after an undo.

**The look at the splines** that the Editor takes in every update costs
9.4 µs for a layout on two splines that do not move, and allocates
nothing. A layout on its own curves is not looked at.

**Phase 2's figures (§13.7) hold**: the same test gave 0.98 ms with
nothing changed (0.87 then), 0.35 ms for a solve (0.27), 5.4 ms and
194 ms for another arrangement in a player and in the Editor (5.4 and
182). A change allocates 129 KB at least (123). Packed on curves it
allocates up to 428 KB, most of it in the pass: it matters to a layout
reshaped in every frame in VR ([Backlog](Backlog.md) §5).

## 14. Sound as channels

[Phase 4](Done/Phase4-SoundAsChannels.md) gave every synthesizer a voice
channel and a shared channel. Its first half is in the sound engine: a
rest value under every shared parameter with contributions that
are added to it, macros from −1 to 1, an amount of each macro for one note,
and seven words that mean the same on 64 factory patches. How it works is in
Sound's [Design](../Sound/Design.md#222-rest-contributions-and-words-virtual-instrument-phase-4)
§2.22. The channels, the bridge package and the mapping are in §15. This
section's four patches have words too, since the owner asked for it on
2026-12-26; at rest they render as before, to the bit. Breath has four of them
(brightness, motion, air and ring, and keeps Howl, Hollow and Depth beside
them): `body` and `grit` were tried and left out, because its band-pass filter
lets no low end through and nothing in it distorts.

What the spikes said:

| # | Question | Answer (2026-12-26) |
| --- | --- | --- |
| S1 | What do macros per voice cost? | A note with none costs what it did, and the golden renders are the same. All eight moving on every note: 2 to 10 % on a patch that plays chords, up to 27 % of a small cost on one of a single voice, what the macros open included |
| S2 | Do the patches stay healthy at −1? | 255 of 256 macros as they were; one was too loud and was changed. 72 of the words do nothing that counts below 0 |
| S3 | Forty contributions a frame, beside eight notes that stream everything? | Yes: 216 events a frame, none refused, dropped or late |
| S4 | Can measures tell the seven words apart? | With six new descriptors, yes, with the exceptions listed in Sound's Design §2.22 |
| S5 | Does a frame's step end with every map and player run? | Yes: a touch, two maps, a merge and both players run in the hub's one step, in whatever order the components are made (§15.5) |

## 15. Sound channels

Two control channels stand in front of every synthesizer: one whose streams
are its voices, one whose streams pull together on what all voices share.
Built on 2026-12-26 (Phase 4, stages D to F). How to set them up is in the
[tutorial](Tutorials/PlayASynthFromAChannel.md).

```mermaid
flowchart LR
    T[gesture, note<br/>or any channel] --> M1[Sound map] --> V[voice channel<br/>soundVoice]
    T --> M2[Sound map] --> S[shared channel<br/>soundShared]
    V --> VP[Voice player] -- "notes, values of one voice" --> H[any instrument]
    S --> SP[Shared player] -- "contributions around the rest" --> H
    S --> SP2[Shared player] --> E[effect chain or bus]
```

### 15.1 The two schemas

`soundVoice` (`SoundVoiceSchema`), one stream for a voice:

| Field | When | Unit; neutral |
| --- | --- | --- |
| `pitch` | At the begin | Note number; 60 |
| `velocity` | At the begin | 0 to 1; 0.7 |
| `attackTime` | At the begin | Octaves of time; 0 |
| `bend` | Changes | Semitones; 0 |
| `level`, `pan` | Change | −1 to 1; 0 |
| `decayTime` | Changes | Octaves of time; 0 |
| `brightness`, `grit`, `motion`, `air`, `body`, `ring` | Change | −1 to 1; 0 |
| `releaseTime` | At the end | Octaves of time; 0 |

`soundShared` (`SoundSharedSchema`), one stream for a contributor, every field
changing and 0 at rest: `level` in decibels, `bend` in semitones, and the seven
words, `space` among them, from −1 to 1.

A hub row may **add fields**. On a voice channel the name of an added field is
a destination of the instrument (`Osc1Position`, `Env2Attack:fixed`,
`B1Cell2`), in its own unit; on a shared channel it is a parameter's
identifier, with the dot after a slot written `_` (`O2_Decay`). A name that
the instrument does not have is a *problem*; so is a parameter that is a
switch or a choice, which nothing can pull. A common field that the
instrument, or its patch of now, has nothing for is a *lack*: it is listed
with the reason and does nothing.

### 15.2 What a host offers

`ISoundTarget`, one per kind of host, answers one question for each channel:
what does this field move here, and by how much. The players know no
instrument by name.

| Host | Its words on one voice | Its words for all voices |
| --- | --- | --- |
| Wavetable, semi-modular | The patch's macros of those names, for that voice | The same macros, for all |
| Subtractive | `brightness` (cutoff), `air` (noise), `ring` (release and resonance) | The same, and `motion`, and `space` when the patch has its reverb, delay or chorus on |
| Resonator | None: a strike has a velocity. `Pressure`, `Speed` and `Position` as added fields make it a contact | `brightness`, `grit`, `body`, `ring`, `space` |
| `SoundEffects`, `SoundBus` | No voices | What the modules in the chain do: `brightness` and `body` of an equaliser, `motion`, `ring`, `space` |

A pan moves the three channels of the semi-modular instrument together.
Names are looked up again when the patch, a module or an effect's switch
changes, and only then.

### 15.3 The players

**Voice player** (`VoicePlayer`): a stream is a voice, with the life of §8.
Three things to know:

- A common field that is at 0 and never moved sends nothing, so that a voice
  that asks for nothing costs what a plain note does. An added field is sent
  from the start.
- When the patch changes under a voice that sounds, the voice lets go of what
  its fields moved on the old one and takes it up on the new one.
- A stream that is held already when the player starts to listen, or before the
  synth has its audio, begins its voice as soon as it can. One that has ended by
  then is not played. A drone that begins in a scene's first frame needs this.

**Shared player** (`SharedPlayer`): each step it adds up its streams, each
times its fade (in over 0.05 s, out over 0.5 s, straight lines), and streams
the sums to one host as contributions ([Sound's Design](../Sound/Design.md)
§2.22). It holds no sum back: twenty hands may pull a parameter far past its
range, the engine clamps what sounds, and it is back in the range in the step in
which they let go. With no stream left the host is at rest to the bit. One
player drives a host; a second says so and waits, because two would each write
a sum and the last would win. Several channels for one host go through a
*Channel Merge* first.

### 15.4 The mapping

A **sound mapping** (`SoundMapping`) is an asset of rows between two schemas:
an input field, its range and its neutral value, an output field, the amount at
each end, and a curve if one is wanted. At neutral a row adds nothing. Rows
on one output add up, around the output's neutral value. **Sound map**
(`SoundMap`) runs one between two channels; two of them on one channel make a
touch play a voice and move the room.

- **Nothing is copied by name but the pitch.** A gesture's `brightness` goes
  from 0 to 1 around 0.5 and a voice's from −1 to 1 around 0, so a copy by
  name would be wrong without a word said.
- Where the input's pitch changes, as a `note`'s may, its movement since the
  begin is added to `bend`. A shared channel takes no pitch: one note's
  glide does not bend them all.
- A row from a field that changes to one that is fixed at the begin is reported,
  as is one from a field known at the end to anything but the end.

A scene that changes between sounds holds them in a **sound switch**
(`SoundSwitch`): each a patch and the mapping made for it, exchanged together by
`Use`. The channel's row in the hub then has the added fields of all of them.

Three mappings ship. Each is written by code and saved as an asset beside it, and
a test holds the two together:

| Asset | From, to |
| --- | --- |
| `com.sonosthesia.sound.channels/Mappings/Note To Voice` | `note` to `soundVoice`: velocity and bend as they are, pressure to level and brightness, slide to motion, a fast release to a shorter one |
| `com.sonosthesia.instrument/Mappings/Gesture To Voice` | `gesture` to `soundVoice`: energy to velocity, hardness to attack and grit, brightness, pressure to level and body, motion to motion and air, twist to bend, damping to decay and ring, x to pan, lift to release |
| `com.sonosthesia.instrument/Mappings/Gesture To Shared` | `gesture` to `soundShared`: pressure to space, y to brightness, twist to motion |

The owner heard them in the four scenes of Phase 4 and passed them as they
are (Checkpoint 4b, 2026-12-26), with the fades of §15.3.

**One operation writes a channel** (a rule of Control Channels). Two maps cannot
write one voice channel: each writes its own, and a *Channel Merge* joins them.
The scene `4 Keys And Strikes` is made so.

### 15.5 What was checked

- **The older scenes sound as they did.** Before the first way from a gesture to
  the synth was removed, one take of 24 random gestures was played through it and
  through the sound mappings that replace it, on the seven patches made for it
  (four of this section, three of Reactive Geometry), and the audio compared
  (2026-12-26). When every changing field had moved from the start, the two were the
  same to 0.0000014 of full scale. When fields start at rest, the loudness in
  windows of 50 ms differs by 0.01 to 0.21 dB on average, by patch, and by
  1.32 dB at the most: a common field's first step away from 0 takes 10 ms and
  not a frame (§8). The comparison went with the old path; nobody has compared
  the two by ear.
- **No frame is added.** A touch is a note, and has moved the bus's reverb, in the
  step it is written in, with the players made before the maps.
- Every field, on every host, each way: something moves, no patch holds it,
  and the host is at rest again to the bit. A hundred streams, in any order.
- Nothing is allocated per step, by either player or by the map.

### 15.6 The Inspectors

In `Sonosthesia.Sound.Channels.Editor`, all built in UI Toolkit.

- **The two players** list every field of their channel with what it moves on the
  patch of now and its present value: of the newest stream on a voice channel; on
  a shared one, the patch's value and what sounds (`25 % → 81 %`). A field that
  moves nothing is dimmed and gives the reason. The list is made from the same
  `ISoundTarget` as the player itself, so it cannot say anything else than what
  happens.
- **Add a Field of This Instrument…** adds a destination or a parameter to the
  channel's row in the hub, with undo. On a voice channel the menu asks when the
  value is known: while the voice sounds, at its begin or at its end.
- **A sound mapping** lists the rows that cannot run and the fields that a row can
  name. It checks a row as the map does. A field that no common schema has is not
  an error there, since the hub's row may add it.

A common field is matched letter by letter: `Brightness` is a parameter of the
resonator, `brightness` the word.

### 15.7 What was measured

On the Mac (Apple M3 Pro), in the Editor, without a budget (M13). Voices went to a
target that only counts, so the engine's own cost is not in these figures.
Microseconds a frame, and in brackets a stream (`SoundChannelCostTests`):

| Gestures | The channels | Voice map, 13 rows | Voice player | Shared map, 3 rows | Shared player |
| --- | --- | --- | --- | --- | --- |
| 1 | 0.8 | 1.6 (1.61) | 0.4 (0.44) | 0.6 (0.60) | 0.4 (0.41) |
| 8 | 3.9 | 11.8 (1.48) | 3.3 (0.41) | 4.3 (0.53) | 2.1 (0.26) |
| 32 | 14.4 | 46.8 (1.46) | 12.4 (0.39) | 16.5 (0.51) | 9.9 (0.31) |
| 64 | 29.3 | 92.7 (1.45) | 23.9 (0.37) | 32.8 (0.51) | 14.7 (0.23) |

A gesture that plays a voice and moves the room costs 2.7 µs a frame beside its
channels; 32 of them 0.09 ms. A contact has the gesture map before it (1.7 µs, §10):
4.4 µs in all, or 3.6 when it moves no room. The way that was removed cost 2.0, for
the wavetable instrument alone. The whole path allocates nothing.

**The delay** (spike S1 again, a strike every 0.5 s, live): 9 to 25 ms from the
collision to its note, 16.8 on average, against 10 to 24 and 17.4 for the way since
removed, in the same run. The first strike is left out: it came while the
audio engine was starting, and took 42 ms. Every note is sent in the frame of its
strike, with the player made before the map. The spacing of the notes follows the
strikes within 80 samples (1.7 ms).

**A note with macros of its own** (S1 of §14, measured again): all eight moving on
every note costs 2 to 10 % more on most patches, and about a quarter more on the two
cheapest.
