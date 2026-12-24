# Visuals - Demos

The demo scenes of the section: where each one is, how to build and run
it, what it shows, what it needs and how it was last checked.

The fifteen scenes were built on 2026-12-24 by
[Phase 1](Done/Phase1-DrivenSamples.md).

## 1. Where the scenes are

In `Unity/Assets/Scenes/Visuals/Phase1`. They are generated: *Sonosthesia
> Visuals > Phase 1 > Create All* copies Unity's samples, opens them and
builds every scene; an entry with a scene's name builds that one. Change
the builder (`Assets/Editor/Visuals/VisualsPhase1Builder*.cs`), not the
scene.

| Folder | Holds |
| --- | --- |
| `Samples` | Unity's samples, copied and opened, with `LICENCES.md` |
| `Shaders` | What the opened copies add, in HLSL |
| `Graphs` | A signal graph per scene |
| `Timelines` | A Timeline per track, shared by all scenes |

## 2. What every scene has

Press Play. The panel at the top left has:

- **the track**: Anubis, Kepler or Wrenched, and buttons that move 15 s
  back or on;
- ***Music***: off, the track stops and the controls go back to rest;
- ***Touch***: off, neither the mouse nor the script reaches the effect;
- what drives what, the particles alive, and the points in use.

With both off, the scene shows the effect as Unity ships it. When nobody
has pressed for ten seconds, and when a scene starts, a script presses in
a loop.

## 3. The scenes

Every scene is **dark until something is struck**: a kick, a snare and a
hat each start an envelope that lights the effect and fades before the
next ([Design](Design.md) §13). Strong accents stand in for kicks where a
track has none. The kind of section sets the hue, except in scenes 3 to
6, 8 and 15, whose colours stay Unity's.

### 01 Periodic Ribbons

Unity's *Multi-Strip Periodic Burst*. Starts on Anubis.

| Driven by | What happens |
| --- | --- |
| Kick, and accents of level 2 or more | Four ribbons are launched, each at a place of its own; all swell and light up |
| Snare, hat | The tips light, the snare lights the ribbons too |
| Loudness of the bass | How strongly they are stirred |
| Loudness of the mix | Their width between kicks |
| **Pointer** | A press launches an orange ribbon from that place; a held press goes on, five or six a second |

*Try*: Kepler from 0:30, where kicks and bass are both strong. Hold and drag with *Music* off.

### 02 Flowing Ribbons

Unity's *Multi-Strip Spawn Rate*. Starts on Kepler.

| Driven by | What happens |
| --- | --- |
| Kick | The thin, nearly dark ribbons swell with light |
| Snare | Shakes and lights them |
| Notes of the melody | A glimmer along them |
| Loudness of the melody, of the mix | How far they are carried; how fast they flow |
| **Pointer** | The ribbons lean towards the finger and wind around it |

*Try*: Kepler at 1:00.

### 03 Swarm

Unity's *Orient Advanced*. Starts on Wrenched.

| Driven by | What happens |
| --- | --- |
| Kick | The shards light up and are thrown outward; the sphere takes them back |
| Snare, hat, notes | Light, and the size of the shards |
| Loudness of the mix | Quiet holds them on the sphere, loud lets them go |
| The four bars before a drop | They gather into a smaller, tighter ball |
| Loudness of the melody | How fast the turbulence flows |
| **Touch** | A press puts a finger on the sphere: the shards part around it and close behind it |

*Try*: Anubis at 1:20, for the gathering and the drop at 1:29.

### 04 Dissolving Lion

Unity's *Sample Mesh*. Starts on Anubis.

| Driven by | What happens |
| --- | --- |
| Kick | Lights the statue and knocks grains loose |
| Beats | Put grains back |
| Snare | Stirs the dust |
| The four bars before a drop | It dissolves from one end; the drop blows away what is left |
| Loudness of the mix | The wind |
| **Collision** | A press throws a ball; where it strikes, a piece breaks off |

*Try*: Anubis at 1:15, through the drop. Then *Music* off, and throw balls.

### 05 Mushrooms

Unity's *Strip GPU Event*. Starts on Anubis.

| Driven by | What happens |
| --- | --- |
| Kick, and accents of level 2 or more | Plants two mushrooms; lights and swells every cap |
| Snare | They give off spores |
| Loudness of the bass, of the mix | The size of the caps; how fast they rise |
| **Pointer** | A press plants mushrooms there; a drag plants a row |

*Try*: Kepler at 1:00. The scene holds 60 frames a second, which this effect needs ([Design](Design.md) §12).

### 06 Roses

Unity's *Pivot Advanced*. Starts on Anubis.

| Driven by | What happens |
| --- | --- |
| Beats | Open petals on the three stems |
| Kick | Lights them and shakes some loose |
| Snare | Stirs those that fall |
| A drop | Strips the flowers bare |
| Loudness of the mix | How fast petals open |
| **Touch** | Drag through the flowers: the petals touched are torn off and thrown the way of the finger |

*Try*: Kepler at 0:20, through a drop.

### 07 Darts

Unity's *Trigger Event on Collide*. Starts on Kepler.

| Driven by | What happens |
| --- | --- |
| Kick, snare, tom | A dart leaves 0.3 s early and strikes **on** the hit: the analysis knows it in advance. The harder the hit, the nearer the centre |
| The same | Light the board, the score and the darts |
| Loudness of the bass | How long a dart shakes |
| **Pointer** | A press throws an orange dart at that place |

*Try*: Kepler at 1:00, with the sound on: do the darts land on the drums?

### 08 Hologram

Unity's *TexIndex Advanced*. Starts on Wrenched.

| Driven by | What happens |
| --- | --- |
| Kick | Lights it and tears it into slices |
| Snare | Lightning, and a spin of the cube |
| Quarters of a beat | One step of the flicker each |
| The two bars before a drop | It begins to come apart |
| **Touch** | It tears around the finger and closes when let go |

*Try*: Wrenched at 1:05. It shows Unity's name and logo: a study, not for use beyond this phase.

### 09 Hex Tiles

Unity's *Hex Grid, a shader*. Starts on Wrenched.

| Driven by | What happens |
| --- | --- |
| Kick, snare, hat | Light the tiles of the low, middle and high bands of the spectrum, as strongly as each of the 24 bands sounds |
| Kick | A ring runs out from the centre |
| Notes of the melody | A glimmer on the tiles of that pitch |
| Loudness of the bass | The width of the lines |
| **Collision** | A press drops a ball, a held press more. Each bounce lights its tile and sends a ring |

*Try*: Kepler at 1:00. Drop a few balls with *Music* off.

### 10 Ocean

Unity's *Gerstner Wave, a shader*. Starts on Kepler.

| Driven by | What happens |
| --- | --- |
| Kick | Heaves the waves, lights their crests, sends a ring from the middle |
| Snare | Sharpens them |
| Loudness of the bass, of the mix | How high they stay; how fast they run |
| **Collision** | A press drops a ball: rings of waves and light |

*Try*: Kepler at 1:00. Balls with *Music* off.

### 11 Flag

Unity's *Animated Flag, a shader*. Starts on Kepler.

| Driven by | What happens |
| --- | --- |
| Beats | One wave runs along the cloth on each |
| Kick | Throws it out and lights it |
| Snare | Cracks it into shorter waves |
| Loudness of the mix | The wind |
| **Pointer** | The cloth lies still under the finger and glows there |

*Try*: any track with drums.

### 12 Grass

Unity's *Bend Deformer, a shader, repeated over 4,420 blades*. Starts on Wrenched.

| Driven by | What happens |
| --- | --- |
| Kick, and accents of level 2 or more | A gust from the middle: a ring that lies the blades down and lights their tips |
| Snare | Shakes and lights the whole field |
| Loudness of the mix | How far the blades bend |
| **Pointer** | The blades part around the finger and rise again |

*Try*: Wrenched at 1:05, then drag with *Music* off.

### 13 Shapes

Unity's *SDF Shapes, a shader*. Starts on Kepler.

| Driven by | What happens |
| --- | --- |
| Kick, snare, hat, bass, melody | One shape each: small and dark until its voice sounds |
| Beats | The polygons take another number of sides |
| Pitch of the melody | The corners of its rectangle |
| **Pointer** | A shape swells and lights under the finger |

*Try*: Kepler at 1:00. Drag along the row to play them all.

### 14 Flow

Unity's *Flow Mapping, a shader*. Starts on Anubis.

| Driven by | What happens |
| --- | --- |
| Kick | The flow surges, with light |
| Snare | Stretches it |
| The two bars before a drop | Hold it still |
| **Pointer** | The flow runs away from the finger and glows there |

*Try*: Anubis at 0:30.

### 15 Windows

Unity's *Interior Cube Mapping, a shader*. Starts on Wrenched.

| Driven by | What happens |
| --- | --- |
| Kick, snare, hats and melody | A third of the rooms each: their lights go on and fade |
| Beats | Choose other rooms |
| Loudness of the mix | How many rooms light |
| The bar before a drop | Dark |
| **Pointer** | A press lights a room; a drag lights a row |

*Try*: Wrenched at 1:05.

### How they were last checked

On 2026-12-24, on the Mac:

- `Sonosthesia.Visuals.SceneTests` (105 tests): the samples compile, the
  scenes have no problems, every control rests at the value of Unity's
  sample, the Timelines play the audio and its analysis, and every output
  moves on every track.
- `Sonosthesia.Visuals.PlayModeTests` (37 tests, about four minutes; run
  them in parts by name): each scene follows music and script for three
  seconds and rests without them; the opened copies look like Unity's (8
  effects, 6 shaders and the dart board); a launch makes particles; a
  point changes the picture where it is and not far from it. Pictures go
  to `Temp/VisualsScenes`.
- `VisualsMeasurements`, explicit, category `VisualsPerformance`: cost
  and delay ([Design](Design.md) §14).
- Looked at by an agent, in still pictures of the brightest and darkest
  moments of three passages of each track, and of the script alone. **The
  owner has seen scene 9 only in the form it had before its light was
  reworked, and nobody has yet watched the final scenes with the sound
  on.**

## 4. What the scenes play

Three tracks in `Unity/Assets/Music`, in the repository through Git LFS:
Anubis, Kepler and Wrenched, each with its stems and its analysis. A
clone made without Git LFS holds pointers in their place, and the
analyses do not import; `git lfs pull` fetches them. The folder's README
says where the tracks come from and what their rights are.

## 5. To see the originals

With *Music* and *Touch* off, a scene shows the opened copy at rest. To
see Unity's own scenes, use a **separate project**: the samples bring
over 100 MB of shared assets that this repository leaves out.

| Effects | In the Package Manager | Scene |
| --- | --- | --- |
| The eight VFX | *Visual Effect Graph > Samples > Learning Templates* | `URP_VFX_Learning_Templates` |
| The seven shaders | *Shader Graph > Samples > Feature Examples* | `URPFeatureExamplesScene` |

## 6. Keeping this page current

When a scene is added or changed, give its path, its menu, what drives
what, what to try, and how and when it was last checked. A scene that no
longer works, or that another replaces, is marked **Obsolete** with the
reason and what to open instead.
