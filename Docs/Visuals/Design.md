# Visuals - Design

How a signal or a touch reaches an effect made with Visual Effect Graph
or Shader Graph, and why it is done this way.

**Status on 2026-12-24:** everything here is built, with the fifteen
effects of [Phase 1](Done/Phase1-DrivenSamples.md).
§9 (what Unity's samples hold) was read from the files of the installed
Editor, and §11 (the music) was measured on the tracks.

## Contents

1. [Principles](#1-principles)
2. [Package and assemblies](#2-package-and-assemblies)
3. [Controls](#3-controls)
4. [Events](#4-events)
5. [Points](#5-points)
6. [One frame](#6-one-frame)
7. [How a sample is opened](#7-how-a-sample-is-opened)
8. [Edit Mode, scrubbing and rest](#8-edit-mode-scrubbing-and-rest)
9. [What Unity's samples offer](#9-what-unitys-samples-offer)
10. [Decisions and their reasons](#10-decisions-and-their-reasons)
11. [The music](#11-the-music)
12. [Known limits](#12-known-limits)
13. [What makes a reaction read](#13-what-makes-a-reaction-read)
14. [What it costs](#14-what-it-costs)

## 1. Principles

1. **An effect knows nothing of what drives it.** It has controls,
   events and points. No graph names a kick, a stem or a finger.
2. **The mapping lives outside the effect.** For signals it is the
   signal graph. For channels it is the rows of a target component.
3. **At rest, an effect is itself.** With nothing driving it, it looks
   as its author left it. This is what makes a reaction measurable, and
   what keeps Phase 1 from redesigning by accident.
4. **Signals and channels stay apart.** Neither library is changed, and
   the two assemblies that use them do not refer to each other.
5. **Names resolve at setup, never per frame**, and nothing allocates in
   steady state: the rules of both libraries hold here.
6. **Problems are reported, not thrown.** A control whose property the
   effect lacks shows in the Inspector and leaves the others working.

## 2. Package and assemblies

One package, `com.sonosthesia.visuals`, version 2.0.0.

| Assembly | Refers to | Holds |
| --- | --- | --- |
| `Sonosthesia.Visuals` | Visual Effect Graph's runtime | `VisualControls`, `VisualEvents`, `VisualPoints`, and the Shader Graph include file that reads points |
| `Sonosthesia.Visuals.Signals` | the core, `Sonosthesia.Signals.Runtime` | `VisualControlSlots`: controls, events and points as slots of a signal target |
| `Sonosthesia.Visuals.Channels` | the core, `Sonosthesia.Channels.Runtime` | `ChannelVisualEvents` and `ChannelVisualPoints` |
| `Sonosthesia.Visuals.Editor` | the three above | Inspectors |
| `Sonosthesia.Visuals.Tests.EditMode` | all | Tests, among them one that asserts this table |

```mermaid
flowchart BT
    CORE[Sonosthesia.Visuals]
    SIG[Sonosthesia.Visuals.Signals] --> CORE
    CHA[Sonosthesia.Visuals.Channels] --> CORE
    SIG --> S[Sonosthesia.Signals.Runtime]
    CHA --> C[Sonosthesia.Channels.Runtime]
    CORE --> V[Unity.VisualEffectGraph.Runtime]
```

The package depends on `com.unity.visualeffectgraph` 17.7.0, in the
project since 2026-12-24. It ships with the Editor, as do URP and Shader
Graph at the same version.

What makes the scenes is not in the package. `Assets/Editor/Visuals`
holds the tool that copies samples (`VisualsSamples`), the changes made
to each (`VisualsOpeners`), the two graph editors of §7, the kit that
writes signal graphs (`SignalGraphKit`) and the builder
(`VisualsPhase1Builder`); `Assets/Scenes/Visuals/Demos` holds the stage
the scenes share.

The interaction package is not referred to. A `touch` or a `collision`
channel is read by the names of its fields, so the target works with any
schema that has them.

### The classes

```mermaid
classDiagram
    class VisualControls {
        +VisualEffect effect
        +Renderer renderer
        +Control[] controls
        +TryFind(name, out handle)
        +Write(handle, value)
        +ReturnToRest()
        +Problems
    }
    class Control {
        name
        property
        type
        mode
        rest
    }
    class VisualEvents {
        +VisualEffect effect
        +VisualEvent[] events
        +Send(handle, in VisualPayload)
    }
    class VisualPoints {
        +int capacity
        +float fade
        +Begin(...) id
        +Move(id, ...)
        +End(id)
        +Pulse(...)
        +Count
    }
    class VisualControlSlots {
        <<IControlSlotTarget>>
    }
    class ChannelVisualEvents {
        <<IChannelListener>>
    }
    class ChannelVisualPoints {
        <<IChannelListener>>
    }
    VisualControls *-- Control
    VisualControlSlots --> VisualControls
    VisualControlSlots --> VisualEvents
    VisualControlSlots --> VisualPoints
    ChannelVisualEvents --> VisualEvents
    ChannelVisualPoints --> VisualPoints
```

The slots component gives a core component's parts to Control Signals,
as `GeometryControlSlots` does for procedural geometry. The core
components work from code with neither library present.

## 3. Controls

A control is a named value of an effect: a property
exposed by a `.vfx` graph, or a property of a material.

| Mode | What is written | For |
| --- | --- | --- |
| Absolute | the value | colours, positions, amounts from 0 to 1 |
| Times rest | value × the rest value | strengths and sizes: 1 is the effect as shipped |
| Rate | the running total of value × time | anything that moves |

**Why a Rate mode.** Unity's examples animate with `sine(time × speed)`.
When `speed` changes at 100 s into a scene, the product jumps by a
hundred times the change, and the flag or the wave leaps instead of
speeding up. `Animated Flag` is built this way and exposes that speed.
What has to be driven is the product. So the opened copy takes a *phase*
in place of time × speed, and the control adds up the speed. A signal
graph can also write a phase directly from the bar position (its *Phase*
node), which locks the motion to the beat.

**Types** are Float, Color and Vector3, those a signal target can write.

**Materials** are written through a property block, so the asset does
not change. `MaterialPropertyControlSlot` of Control Signals already
does that for one property; it has no rest value and no rate, and it
belongs to a package that this section does not change.

Slots: `visual.<name>`. For an effect also `visual.playRate`. A control
may also be one element of an array of a material, which is how a tile
floor takes 24 bands of a spectrum.

`VisualControlSlots` is evaluated after the signal target and before the
core (order 1050). When nothing has written to it for a frame, it lets
its controls go back to rest. It tracks this itself: the helpers that do
it for other slot components are in the Slots assembly of Control
Signals, which §2 does not allow.

## 4. Events

An event is sent to a Visual Effect with a payload.

| Attribute | Type | From a channel | From a signal |
| --- | --- | --- | --- |
| `position` | Vector3 | `world`, `point` or `position` of the stream | the place set on the component |
| `velocity` | Vector3 | a field, such as `relativeVelocity` | the direction set on the component |
| `color` | Vector3 | a row's gradient, read by a field | the last colour written to the slot |
| `strength` | float | a field through a range, such as `impulse` | the payload |
| `spawnCount` | float | count × strength | count × strength |

- **From channels**, `ChannelVisualEvents` names a channel, an event at
  the begin, one at the end, and a row per attribute: a field, an input
  range, an output range.
- **From signals**, an event slot `visual.<event>` takes a float.
  *Spread* scatters the places of events around the component's; *Aim*
  (0 to 1) brings strong ones nearer to it, which is how a hard snare
  lands in the middle of the dart board.
- Positions are given in world space and turned into the effect's space
  when it simulates locally.
- One payload object is made at setup and reused. Unity copies it when
  the event is sent.
- An event may name further attributes with a constant, a random value or
  a value that counts round. The ribbons need two: a lifetime, and which
  of the twenty strips to use.

**Several in one frame.** Two fingers may land in one frame. Three events
sent in one frame straight to an Initialize context each keep their own
place and colour. Sent through a Spawn context, all three take the
payload of the last (spike S2). The opened copies therefore connect
events to Initialize, beside the effect's own spawner.

**An event cannot touch what is alive.** Events only reach contexts that
spawn. The kick that throws the shards of the swarm outward is therefore
a control: an acceleration, zero at rest, that an envelope drives. The
plan had it as an event.

## 5. Points

A list of what is present in the scene, which an effect
or a material reads whole. Points are what lets a swarm follow a finger
that stays down, and a surface carry rings from ten places.

| Field | Type | Meaning |
| --- | --- | --- |
| `position` | float3 | world space |
| `strength` | float | 0 to 1: pressure, impulse, or a pulse's payload |
| `direction` | float3 | the surface's normal, or how it moves |
| `age` | float | seconds since it began |
| `release` | float | seconds since it ended; −1 while it lives |
| `value` | float | free: a pitch, a hue, an index |
| `seed` | float | 0 to 1, constant for the point's life |
| `radius` | float | metres |

Twelve floats, 48 bytes, 64 points by default.

- **From channels**, `ChannelVisualPoints` holds a point for each live
  stream and keeps it for *Fade* seconds after the end. The fade is the
  point's own and not the channel's tail: a ring may run for three
  seconds after a tap of 50 ms.
- **From signals**, an event slot `points.pulse` adds a point that has
  already ended, at a place set on the component. A kick then sends the
  same ring across the tiles as a ball does.
- **When full**, the oldest ended point is replaced, then the oldest
  live one. The count of replaced points shows in the Inspector.

**How each graph reads them.**

| Reader | Form | Reason |
| --- | --- | --- |
| Visual Effect Graph | a structured `GraphicsBuffer`, exposed as `Points`, with `PointCount` | The graph has a node that samples one, and takes a C# struct as its type |
| Shader Graph | arrays of vectors in the property block, read by an include file | A material that has not been given its buffer must still draw, in the graph's own preview and in Edit Mode. An array that was never set reads as zero |

Both forms work on Metal, in the vertex stage as well as the fragment
stage, and with nothing assigned the picture is the original's (spike
S3). The preview inside the graph editor's window was not looked at.

**In the tile floor, the lit tile is the one the point is in**, found
through the grid and not by distance, so it does not depend on a radius.

## 6. One frame

Both libraries already fix their order in `LateUpdate`.
The core uploads after them, and Unity updates effects after
`LateUpdate`, so what happens in a frame is seen in that frame.

```mermaid
sequenceDiagram
    participant Src as Sources (physics, input, Timeline)
    participant Hub as Channel hub (order 900)
    participant Tgt as Signal target (order 1000)
    participant Pts as Visual Points (order 1100)
    participant VFX as Visual Effect update
    Src->>Hub: begin, set, end
    Src->>Tgt: values, events
    Hub->>VFX: SendEvent (queued)
    Hub->>Pts: begin, move, end
    Tgt->>VFX: controls, SendEvent (queued)
    Tgt->>Pts: pulse
    Pts->>VFX: buffer and count
    Note over VFX: applies the queue, spawns, simulates
```

An event carries its place within the frame in both libraries. An
effect cannot use it: the event takes hold at the next update. That is
an error of at most one frame, the same as for particle bursts today.

Measured in Play Mode: a stream begun in a frame lights the tiles in the
picture of that frame, and an event sent in a frame shows its ribbon in
that frame. The section adds no frame of delay.

**A reaction that takes time can start early.** A dart needs 0.3 s to
reach the board. The analysis knows the hit in advance, so the graph
sends the event that much before it. A touch cannot be known, and its
dart lands late.

## 7. How a sample is opened

An opened copy of a sample may differ from Unity's in
these ways only:

1. A constant becomes an exposed property with the same default.
2. `time × speed` becomes a phase whose rate has the shipped speed as
   its rest value.
3. An event with a payload is added. The effect's own spawning stays
   and can be turned off by a control.
4. A term that reads points or a control is added, and is exactly zero
   with no points and the control at rest.

Capacities, colours, meshes, textures and the structure of a graph stay
as shipped. Where that holds a reaction back, it is written down for
the phase of original effects.

**How a graph is edited without a hand on the mouse.** Both graph
editors keep their classes internal, but each names assemblies that may
see them. An assembly of ours with one of those names gets typed access,
and nothing is compiled into Unity's own (spike S1):

| Editor | Our assembly | Class |
| --- | --- | --- |
| Visual Effect Graph | `Unity.Testing.VisualEffectGraph.Editor` | `VfxGraphEdit` |
| Shader Graph | `Unity.ShaderGraph.Editor.GraphicsTests` | `ShaderGraphEdit` |

The cost: the names are those of Unity's test assemblies, so the project
cannot hold both, and the classes may move with an Editor version. An
edit names the node it wants and fails with that name when it is not
there. Reflection was set aside because it fails later and says less;
edits by hand, because a sample could not be opened again from scratch.

**Is it still Unity's?** Two kinds of test say so, for all fifteen:

- Play Mode tests draw each opened copy beside its original with the same
  seed, at one place and one moment. An effect may differ from it as much
  as the original's own runs differ from each other (0.006 % of the pixels
  for the swarm, 1.5 to 3.5 % for the mushrooms); a surface by 0.1 %.
- A scene test compares the rest of every control with the default of the
  property it writes. It exists because the roses' wind once rested at 0
  where Unity's is 0.5: the control multiplied nothing, and no picture
  showed it.

**What writing HLSL for the two graphs showed:**

- A file used by a Visual Effect block is compiled whole into every
  context that uses any function of it. A function for Update that reads
  an attribute Output lacks breaks the Output. So there is a file for
  each kind of context.
- A compute kernel is compiled when first used, and its error shows only
  then. The check of the opened effects asks for every kernel.
- An output of a Visual Effect that is drawn by a Shader Graph cannot
  read points.
- A new material's values reach the renderer with the next frame, not in
  the one it is assigned in.

**New identities.** A copy gets new GUIDs. Unity's own sample keeps its
GUIDs, so copying them would clash with the official sample as soon as
someone imports it into the project.

## 8. Edit Mode, scrubbing and rest

- **Controls** are written in Edit Mode, so dragging the Timeline moves
  them. **Events and points** act in Play Mode only, like particle
  bursts in Control Signals.
- **Particles have a past.** Their state is not a function of the time,
  so scrubbing to a bar does not show what playing to it would. This is
  the one place where Control Signals' rule that seeking equals playing
  cannot hold. Shader effects driven by controls alone keep it.
- **Rest.** Turning a source off returns its controls to rest, over a
  short time, and lets its points fade. A scene with both switches off
  shows the effect as shipped.

## 9. What Unity's samples offer

Read on 2026-12-24 from the packages of Unity 6000.7.0f1 (Visual Effect
Graph and Shader Graph 17.7.0). The owner's links are to the 17.0
manual, whose pages differ a little: the VFX page names no individual
effect, and the feature examples it lists include a *Particles* example
that is not in this version's sample.

**Closed by design.** The learning templates explain techniques to a
person who opens them. They were not made to be driven:

- of the 32 effects, 25 expose no property;
- in the seven that do, what is exposed is a shape, a curve or a mesh
  to bind, and in two cases a vector;
- none has a custom event. All start by themselves.

Among the feature examples chosen, `Animated Flag` exposes three values
that move it and `Bend Deformer` one. `Flow Mapping` exposes its
texture. `Gerstner Wave`, `Hex Grid`, `SDF Shapes` and `Interior Cube
Mapping` expose nothing. This is why Phase 1 opens copies.

**The eight effects chosen**, with the particles each may hold:

| Effect | What it is made of | Capacity |
| --- | --- | --- |
| Multi-Strip Periodic Burst | 20 ribbons of 50 points, launched in turn; turbulence; a glow at each tip | 1,000 |
| Multi-Strip Spawn Rate | ribbons that flow without end through curl noise | 600 |
| Orient Advanced | triangles held on a sphere by a *Conform to Sphere* force, stirred by turbulence | 1,000 |
| Sample Mesh | points on a lion statue, which a rising plane releases into the wind | 50,500 |
| Strip GPU Event | mushroom caps that rise, leave a stem behind them, and rot | 64 caps, 6,400 stem points, 15,048 others |
| Pivot Advanced | roses that bloom and drop their petals, which fall, turn and collide | 417 |
| Trigger Event on Collide | darts that strike a board, stick, shake and show a score | 5 in flight, 64 others |
| TexIndex Advanced | a flickering hologram of brush strokes, letters and lightning, in seven systems | 10,000 in the largest |

**The seven shaders chosen:**

| Example | What it is made of | Opens by |
| --- | --- | --- |
| Gerstner Wave | three waves added in the vertex shader | height, length, sharpness and direction of each; the phase |
| Animated Flag | one sine along the cloth | length and scale (exposed); the phase |
| Bend Deformer | a blade bent into an arc | the bend (exposed); its direction |
| Hex Grid | a grid that gives each tile a number and a distance to its edge | scale, line width; light per tile |
| SDF Shapes | an ellipse, a rectangle, a polygon and two rounded forms | size, sides, roundness of each |
| Flow Mapping | noise carried along a map of directions | the phase; the strength and direction of the flow |
| Interior Cube Mapping | rooms painted behind a flat wall | number of rooms; light per window |

**Licences.** The samples are under the Unity Companion License, which
covers use in projects that depend on Unity. The models inside have
their own. The hand after Rodin (*Sample SDF*, *Collision Advanced*) is
CC BY-NC-SA, so both effects are left out. The lion is CC0. None of the
chosen effects refers to the hand, the hoodie or its animation.
*TexIndex Advanced* shows Unity's name and logo: fine as a study, to be
replaced before the effect is used in a piece.

## 10. Decisions and their reasons

Taken by the owner on 2026-12-24:

| Question | Decision | Reason, and what was set aside |
| --- | --- | --- |
| How far may Phase 1 change Unity's effects | Expose controls only | Left untouched, most can only be played and stopped (§9). Adapting them freely would start the design work before knowing what makes a reaction strong |
| Where the code lives | One package, assemblies apart | Two bridge packages would follow `procgeo.signals` and `procgeo.channels` to the letter at the cost of a third package for what both share. Putting it in the existing packages would make both depend on Visual Effect Graph. **This is a dependency of one area on two others**, recorded here as the root `AGENTS.md` asks |
| How a channel reaches an effect | Events and points | Events alone cannot follow a finger that stays down and give a material nothing. Through the signals bridge a stream is a summary or a graph of its own, not a thing the effect sees |
| Sample files in git | Only the chosen ones | The samples whole, with what they share, are well over 100 MB. Importing them on each machine would leave a clean clone with scenes that do not open |
| Scenes | One per effect, both inputs | The point is the two together. Separate scenes would be twice as many to keep working |
| Music | Three tracks in the repository | The scenes are judged on real music, on any machine. It reverses the rule that real tracks stay out of git, for `Unity/Assets/Music` only |

Taken in the design, to be confirmed with the phase's defaults: the
Rate mode (§3), points as one list that signals and channels share
(§5), and the four permitted changes (§7).

## 11. The music

In `Unity/Assets/Music` since 2026-12-24, with a README on their
source and rights: Anubis, Kepler and Wrenched, each as a mix, four
stems and an analysis made that day with the audio pipeline's `dev`
branch.

| Track | Length | Tempo found | Sections | Drops, builds | Drum onsets | Arousal | Analysis |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Anubis | 181.5 s | 78 | 6 | 2, 2 | 609 | +0.07 | 4.7 MB |
| Kepler | 186.5 s | 140 | 7 | 2, 1 | 758 | +0.39 | 4.9 MB |
| Wrenched | 234.4 s | 174 | 10 | 5, 4 | 1,089 | +0.49 | 6.2 MB |

All three open in the project's reader with the same 135 signals, and
their stems have the same four names (`bass`, `drums`, `instruments`,
`melody`), so one signal graph can serve all of them. They range from
slow and heavy to fast and dense, which is a fair test of a mapping.

Two things to know:

- **The estimates are unchecked.** Tempo, sections and drops are the
  pipeline's. Kepler is tagged drum and bass, a style usually near 170,
  and was given 140 with a change of tempo. If its beats look wrong in
  a scene, suspect the analysis first.
- **In Unity the sound starts 47 ms late.** Unity's import keeps the
  silence that an MP3 encoder puts at the start, and the pipeline's
  decoder removes it. It is 2,257 samples at 48 kHz, 47.02 ms, in all
  three tracks (spike S5: Unity's clips against the same files decoded
  without it, correlation 0.9994 or more). The rest of the extra length
  is at the end. The section's Timelines start the analysis at 0.04702 s;
  one that starts both at 0 shows every hit 47 ms early.
- **Wrenched has no kick before 56.7 s** and little bass there. Scenes
  that wait for kicks also take the stronger accents (`director.accents`)
  at a lower strength, so they do not stand still for a minute.
- **The spectrum falls** by some 2 dB from one of 24 bands to the next.
  A floor and a ceiling common to all would light the low tiles only;
  each band has its own.

## 12. Known limits

- **Visual Effect Graph on URP** supports only some platforms, by its
  own manual, and needs compute shaders and storage buffers in the
  vertex stage. The Mac in use has both (Metal, 31 buffers). A headset
  that runs by itself has to be tested before Touch in VR is planned.
- **Particles cannot tell the project anything.** A dart that strikes
  does so on the graphics card. No channel hears of it.
- **Capacities are Unity's.** Five darts can be in flight; a sixth is
  not thrown. The ribbons have twenty strips: launched faster than they
  die, a new one takes a strip that still lives, and a thin line joins
  the two. With the music off, the effect's own ribbons and a held press
  count their strips separately and can still meet.
- **Some samples depend on the frame rate.** Unity's mushrooms change
  their speed by a share per frame, not per second: at 200 frames a
  second they stay on the ground. The demo stage therefore holds 60
  frames a second. An effect of our own should use time.
- **The hologram's two cubes stay lit.** A Shader Graph with a fixed
  colour draws them, so neither the light between hits nor a point
  reaches them.
- **A thing a script draws in `LateUpdate`**, such as the field of grass,
  is missing from a picture taken by code in the middle of a frame. Take
  it at the end of the frame.

## 13. What makes a reaction read

The owner's judgement of the first three scenes, on 2026-12-24: the tiles
lit up too much, beats and the passages between them looked alike, and
the light should make better use of silence. All fifteen scenes follow
what came of it.

**Dark is the rest of a driven effect, light is the event.** A reaction
is seen by its contrast with the moment before it, not by its strength.
So:

- **Each class of drum starts an envelope**: a short attack, and a decay
  of 90 to 280 ms, shorter for a hat than for a kick. It has fallen
  before the next hit at most tempos.
- **Light is a low floor plus those envelopes**, `Lit(floor, (kick,
  gain), (snare, gain) ...)` in the builders' `SignalGraphKit`. Most
  floors lie between 0.01 and 0.3 of the light as shipped.
- **Loudness adds no light of its own.** It sets slow things: size, speed,
  wind. In the first tile floor each band glowed with its loudness, and
  a dense passage was a floor lit without end. Now a band says *which*
  tiles light and a drum says *when*.
- **A passage with no drums is quiet, not black.** Accents of any level
  stand in for kicks at half strength, and notes of the melody glimmer.

The light in the whole picture between its brightest and darkest moments
(95th against 10th percentile, in three passages of each track): 2 to 4
times for the tiles where there are drums, 2 to 5 for the flag, 7 to 18
for the shapes. For a small object on a dark stage the figure says little
(1.1 to 2 for the lion and the roses), and the pictures were compared
instead. The opening of Wrenched, which has no drums, stays weak in every
scene (1.0 to 2.2).

**What each effect gave**, judged by an agent from still pictures:

| Effect | Strong | Weak, or held back by the sample |
| --- | --- | --- |
| 01 Periodic Ribbons | Launches on kicks, with their light | Twenty strips limit the launches |
| 02 Flowing Ribbons | Light and width together on the kick; among the best | |
| 03 Swarm | The gathering before a drop, by far; light on the kick | Shards that leave come back slowly in loud passages. The parting around a finger is clear in quiet ones only |
| 04 Dissolving Lion | Dissolving before a drop; a ball that breaks a piece off | The grains are sparse, so its light is |
| 05 Mushrooms | Planting on the kick; caps that swell | Depends on the frame rate |
| 06 Roses | Petals lit and shed on the kick | The vase and the stems are shaders of their own and stay dimly lit |
| 07 Darts | The dart that lands on the hit | Five darts in flight at most |
| 08 Hologram | Tearing into slices, lightning | The two cubes stay lit. With *Music* off Unity's effect dies and starts again every six seconds or so |
| 09 Hex Tiles | A drum lights its part of the spectrum; a bounce and its ring | |
| 10 Ocean | Rings of light from kick and ball | Sharper than Unity's setting, the crests fold over: the snare can only go up to it |
| 11 Flag | Light along the folds on the kick; the clearest of the surfaces | |
| 12 Grass | The ring that lies the field down; very strong | |
| 13 Shapes | One voice, one shape: the easiest to read | The hats' rectangle is the weakest |
| 14 Flow | The flash on the kick | The surge of the flow itself is hardly seen: its pattern is too fine |
| 15 Windows | Rooms that light with a drum, and a dark bar before a drop | |

## 14. What it costs

Measured on 2026-12-24 in the Editor on the Mac (M3 Pro, Metal), drawing
1920 × 1080 as fast as it goes, in a passage with all drums; medians. The
last column is the 95th percentile on the graphics card. The same scenes
with nothing to show take 0.5 to 0.7 ms and 1.1 ms.

| Scene | Main thread, ms | Graphics card, ms | 95 % |
| --- | --- | --- | --- |
| 01 Periodic Ribbons | 0.74 | 2.5 | 4.6 |
| 02 Flowing Ribbons | 0.73 | 1.9 | 3.2 |
| 03 Swarm | 0.73 | 2.2 | 3.4 |
| 04 Dissolving Lion | 0.86 | 2.6 | 3.3 |
| 05 Mushrooms | 0.79 | 4.4 | 4.5 |
| 06 Roses | 0.78 | 2.9 | 4.8 |
| 07 Darts | 0.84 | 1.9 | 3.1 |
| 08 Hologram | 0.94 | 2.1 | 3.0 |
| 09 Hex Tiles | 0.90 | 4.3 | 7.5 |
| 10 Ocean | 1.04 | 2.1 | 3.8 |
| 11 Flag | 0.91 | 2.2 | 3.4 |
| 12 Grass | 1.27 | 2.9 | 3.7 |
| 13 Shapes | 0.89 | 1.5 | 1.6 |
| 14 Flow | 0.90 | 2.4 | 3.5 |
| 15 Windows | 0.93 | 2.1 | 3.5 |

- The aim was 60 frames a second, 16.7 ms: every scene is far inside it.
- **The times of the graphics card are rough.** It changes its clock with
  its load: a second run gave the tiles 2.3 and the mushrooms 2.1 ms.
- All scripts of a scene, channels, signal graph and this package, take
  0.01 to 0.19 ms of `LateUpdate`. The most is the tile floor's, with 24
  bands.
- A control written and applied takes 0.14 µs, an event 0.4 µs, a frame
  of 64 points for an effect and a material 6 µs.
- **Allocation**: a running scene allocates as much per frame as the same
  scene with nothing to show, which is the Editor's and the test's own
  (11 KB). The package's tests show 0 bytes for its parts.

`VisualsMeasurements` (explicit, category `VisualsPerformance`) measures
all of this again and writes `Temp/VisualsScenes/measurements.txt`.
