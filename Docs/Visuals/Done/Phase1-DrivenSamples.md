# Visuals - Phase 1: Driven Samples

The plan of the first phase: fifteen effects that Unity ships as
examples, driven in real time by music and by touch, pointer and
collisions. The effects themselves are not redesigned. The phase builds
the way in, and finds out what makes a reaction strong.

**Status: finished on 2026-12-24**, begun the same day at the owner's
request. The owner answered Checkpoint 1 (§9.5) and asked for the rest.
The defaults of §2.2 and §2.3 were taken as written and are unconfirmed.
The summary is at the top of §9.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview](../Overview.md) and [Design](../Design.md). The design is what
  this phase builds.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).
- [Control Signals Manual](../../ControlSignals/Manual.md) §4 (nodes), §5.1
  (the XAS track), §7 (slots), and its [Design](../../ControlSignals/Design.md)
  §15.4 (adding a slot component).
- [Control Channels Design](../../ControlChannels/Design.md) §4.1
  (schemas), §7 (listeners), §10.4 (the sources).

## Contents

1. [What phase 1 delivers](#1-what-phase-1-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Starting point](#4-starting-point)
5. [The fifteen scenes](#5-the-fifteen-scenes)
6. [Spikes and tests](#6-spikes-and-tests)
7. [Milestones](#7-milestones)
8. [The checkpoint, and checks only the owner can make](#8-the-checkpoint-and-checks-only-the-owner-can-make)
9. [Implementation log](#9-implementation-log)

## 1. What phase 1 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the new Unity package, the spikes | M0, M1 |
| B | The tool that copies samples; the package `com.sonosthesia.visuals` | M2 to M5 |
| C | The stage all scenes share, and the first three effects. **The checkpoint** | M6 to M9 |
| D | The other six VFX scenes | M10 to M12 |
| E | The other six shader scenes | M13, M14 |
| F | Measurements, the close | M15, M16 |

**Done when:**

1. Values and pulses from a track, through a signal graph, drive the
   named controls, events and points of an effect made with Visual
   Effect Graph and of a material made with Shader Graph.
2. A touch, a pointer and a collision reach both kinds of effect from
   their channels, with no signal graph between, as events and as
   points.
3. Fifteen scenes exist, one per effect, each driven by both, each with
   a switch for music and one for touch.
4. With both switches off, each effect looks as Unity ships it, compared
   side by side and by a test where one is possible.
5. Each scene plays all three tracks through one signal graph.
6. Nothing on the path allocates in steady state, and the cost of each
   scene is measured.
7. The owner has judged the first three scenes, and what the owner said
   is applied to the other twelve.
8. For each effect, the log says which reactions were strong, which were
   weak, and what the sample's own structure held back.

**Not in phase 1**, and not to be started: effects of our own design;
changes of colour, capacity, mesh or structure beyond
[Design](../Design.md) §7; full-screen effects; camera moves; a scene that
follows a track as a composed piece; a headset; notes and sound
synthesis; any change to a signals or a channels package.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-24

| Question | Decision |
| --- | --- |
| How far the samples may be changed | Expose controls only, on copies, with defaults that keep Unity's look |
| The package | One, `com.sonosthesia.visuals`, with separate assemblies for signals and channels |
| How a channel reaches an effect | Two forms of target: events per stream, and a shared list of live streams |
| Sample files | Only the chosen effects and what they need are committed, with a file of sources and licences, and nothing non-commercial |
| VFX examples | Ribbons, swarms on a form, growth, impact and glitch: eight effects |
| Shader examples | Moving surfaces, patterns that light up, flow and depth: seven examples |
| Music | Anubis, Kepler and Wrenched with their stems, analysed with the pipeline's `dev` branch, in `Unity/Assets/Music`, through Git LFS |
| Scenes | One per effect, both inputs, a switch for each |
| Pace | One stop, after the first three effects. The other twelve follow without waiting |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The first three | Multi-Strip Periodic Burst, Orient Advanced, Hex Grid: as offered with the pace. Between them they use every form of target and all three kinds of input | §5 |
| D2 | What "expose controls only" permits | The four changes of [Design](../Design.md) §7. The fourth adds a term that is exactly zero at rest: without it a touch could not pull a swarm or light a tile | [Design](../Design.md) §7 |
| D3 | Points | One list, 64 long, that signals and channels both write | [Design](../Design.md) §5 |
| D4 | Speeds | Driven as a phase that adds up, never as a speed that multiplies the time | [Design](../Design.md) §3 |
| D5 | Who writes what | Controls are written by signals only. Touch acts through events and points. So the two never compete for one value | [Design](../Design.md) §4, §5 |
| D6 | Where the copies go | `Unity/Assets/Scenes/Visuals/Phase1/Samples/<Effect>`, with new GUIDs, and one `LICENCES.md` | [Design](../Design.md) §7 |
| D7 | The look around an effect | One dark stage for all scenes, with the bloom of Unity's sample scene. The turntable, backdrop and logo of the samples are left out | §5.1 |
| D8 | Which track a scene starts on | The one named in §5. A panel changes track while the scene plays | §5.1 |
| D9 | Touch without a hand | The mouse, and a script that plays by itself when the mouse has been still for ten seconds, so a scene shows its touch without anyone there | §5.1 |
| D10 | Grass and arrangement | A shader example that Unity shows as one small object may be repeated to fill the stage (a field of blades). The material is the same | §5.3 |
| D11 | Cost | Measured and reported, with 60 frames a second at 1920 × 1080 on the Mac as the aim | M15 |
| D12 | Tests on images | Only for "at rest equals Unity's" and "something changed here". No test judges a look | §6.2 |

### 2.3 Open questions

| # | Question | Default taken if not answered |
| --- | --- | --- |
| O1 | Is the owner content for the scenes to have no mapping editor beyond the signal graph and the rows of a component? | Yes. What tuning by hand costs is written in the log |
| O2 | *TexIndex Advanced* shows Unity's name and logo. Keep it as a study? | Yes, and it is not used beyond this phase as it is |
| O3 | Should the scenes be recorded as short films for the documents? | No. Still pictures at the close |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.visuals`, this
   section's folders under `Unity/Assets` (`Scenes/Visuals`,
   `Editor/Visuals`, `Tests/Visuals`), `Docs/Visuals`, the lines about
   this section in the two `AGENTS.md` files, and
   `Unity/Packages/manifest.json` for Visual Effect Graph and the
   package's tests.
2. **No package of another section is changed.** What one lacks goes to
   [Backlog](../Backlog.md) §7. If the phase cannot go on without it, stop
   and tell the owner.
3. **`Unity/Assets/Music` is shared.** Play it; do not rename, convert
   or re-analyse it without the owner's word.
4. **The dependencies of [Design](../Design.md) §2 hold and are tested.**
5. **At rest, an effect is Unity's.** Every opened copy passes the
   comparison of spike S4 before anything drives it.
6. **Nothing allocates in steady state.**
7. **Look at every scene**, in motion and on all three tracks. A passing
   test says a value arrived, not that it is worth seeing.
8. **Write down weak reactions too.** They are half of what the phase is
   for.
9. **One Editor**, shared with the owner. Before a restart or a change
   of scene, check for unsaved work, and ask if there is any.
10. **Documents with the work**: `Design.md` and `Demos.md` at each
    milestone, and the log of §9.
11. **Stop at the checkpoint of M9.**
12. **Git.** Work on `dev`. Commit or push only when asked.

## 4. Starting point

Checked on 2026-12-24:

| What | State |
| --- | --- |
| Machine | A Mac with an M3 Pro, macOS 15. Unity 6000.7.0f1, on Metal, in linear colour |
| Visual Effect Graph | Not in the project. 17.7.0 ships with the Editor |
| Shader Graph | 17.7.0, in the project through URP |
| Render pipeline | The PC renderer is Forward+ with depth and opaque textures and HDR on, and one feature, ambient occlusion. The Mobile renderer has neither texture |
| The samples | Inside the two packages (`Samples~`). The chosen effects and what they need come to a few megabytes |
| Music | Imported, with analyses, in `Unity/Assets/Music`: 130 MB. All three analyses open in the project's reader, with the same 135 signals |
| The package, scenes and tests of this section | None |
| Material properties from signals | `MaterialPropertyControlSlot` exists |
| Visual effects from signals or channels | Nothing. Both sections had it in their backlog |

## 5. The fifteen scenes

### 5.1 What they share

`Unity/Assets/Scenes/Visuals/Phase1`, made by one builder (*Sonosthesia
> Visuals > Phase 1 > Create All*, and an entry per scene). Each scene
has:

- **the stage**: a dark ground, a camera that does not move, bloom;
- **the music**: a Timeline per track with its audio and its XAS clip,
  shared by all fifteen scenes, and one signal graph per scene that all
  three tracks play;
- **the touch**: a hub with the scene's channel, its source, the mouse
  and the script of D9;
- **a panel**: the track, the switches *Music* and *Touch*, and a line
  that says what drives what;
- **the analysis it needs named in the graph**, through streams that
  every track has.

The effects read the music through the nodes of Control Signals. Hits
use an envelope that *peaks on* the hit, and gathering before a drop
uses *XAS Approach*, since the file knows what comes next.

### 5.2 Visual Effect Graph

| # | Scene and sample | Music | Touch | Opened |
| --- | --- | --- | --- | --- |
| 1 | `01 Periodic Ribbons`<br/>*Multi-Strip Periodic Burst*<br/>Anubis | Each kick launches a ribbon. Bass loudness stirs them. The section sets their hue | **Pointer**: a press launches a ribbon from that place; a held press goes on launching | Event `Launch` (place, colour, strength); turbulence, width, glow at the tip, own spawning on or off |
| 2 | `02 Flowing Ribbons`<br/>*Multi-Strip Spawn Rate*<br/>Anubis | Melody loudness widens the curl, its pitch moves the hue, tension speeds the flow | **Touch**: ribbons bend towards a finger and wrap around it | Curl strength and phase, colour, width; points attract |
| 3 | `03 Swarm`<br/>*Orient Advanced*<br/>Wrenched | Quiet holds the shards tight on the sphere, loudness loosens them. A kick throws them outward and the sphere takes them back. Four bars before a drop they gather | **Touch**: shards part around a finger on the sphere and close behind it | Attraction, stick force, turbulence and its phase, sphere radius, size; event `Kick`; points repel |
| 4 | `04 Dissolving Lion`<br/>*Sample Mesh*<br/>Anubis | The dissolving plane follows a build; the drop blows the statue apart; the next section brings it back. Noisiness is the wind | **Collision**: a ball that strikes the statue knocks particles loose around the place | Plane height, wind, turbulence, turn; event `Restore`; points release |
| 5 | `05 Mushrooms`<br/>*Strip GPU Event*<br/>Kepler | A cluster grows at each phrase. Snares puff spores. Bass swells the caps | **Pointer**: a press grows a cluster there; a longer press, a taller one | Event `Grow` (place, strength); rise, cap size, spores |
| 6 | `06 Roses`<br/>*Pivot Advanced*<br/>Anubis | Roses bloom again at each chord change of weight; petals fall on accents; mood sets the wind | **Touch**: brushing a flower drops its petals, thrown the way the finger moves | Bloom, release of petals, turbulence; event `Bloom`; points release |
| 7 | `07 Darts`<br/>*Trigger Event on Collide*<br/>Wrenched | Snares throw a dart; velocity sets how near the centre it lands | **Pointer**: a click throws a dart at that place | Event `Throw` (place, velocity, colour); shake |
| 8 | `08 Hologram`<br/>*TexIndex Advanced*<br/>Wrenched | The flicker steps on sixteenths. Kicks tear the picture, fills scramble it, drops flash the lightning | **Collision**: a ball through the hologram tears it where it passes | Step position in place of time, tear, colour, lightning; points displace |

### 5.3 Shader Graph

| # | Scene and sample | Music | Touch | Opened |
| --- | --- | --- | --- | --- |
| 9 | `09 Hex Tiles`<br/>*Hex Grid*<br/>Wrenched | Each tile belongs to a band of the spectrum and glows with it. A kick sends a ring of light from the centre | **Collision**: balls bounce on the tiles; each lights its tile and sends a ring | Scale, line width; light per tile from 24 bands (zero at rest); points light and ring |
| 10 | `10 Ocean`<br/>*Gerstner Wave*<br/>Anubis | The low band raises the longest wave, tension sharpens the crests, a build steepens all three | **Collision**: a ball that falls in sends ripples | Height, length, sharpness and direction of each wave, one phase; points ripple |
| 11 | `11 Flag`<br/>*Animated Flag*<br/>Kepler | Loudness is the wind, the snare cracks the cloth, the wave runs in time with the bar | **Pointer**: a press holds the cloth, and letting go sets it free | Phase, length, scale; points still the cloth |
| 12 | `12 Grass`<br/>*Bend Deformer*<br/>Anubis | Gusts cross the field on each bar; quiet passages lie still | **Touch**: a hand flattens the grass, which rises again behind it | Bend and its direction per blade; points flatten |
| 13 | `13 Shapes`<br/>*SDF Shapes*<br/>Kepler | One shape per stem and one for the mix: loudness is the size, brightness the roundness, onsets add a side | **Pointer**: a press swells the shape under it | Size, sides and roundness of each; points swell |
| 14 | `14 Flow`<br/>*Flow Mapping*<br/>Kepler | The flow runs with the pulses; tension strengthens it; a drop reverses it | **Touch**: a finger pushes the flow aside, like a hand in a stream | Phase, strength, direction; points add to the direction |
| 15 | `15 Windows`<br/>*Interior Cube Mapping*<br/>Kepler | Rooms light on the beat, more of them as more stems play; all go dark in the bar before a drop | **Pointer**: a click turns a room's light on or off | Number of rooms, light per window (as shipped at rest); points switch |

Capacities stay Unity's. A faster track will ask for more ribbons or
darts than an effect can hold, and then a hit shows nothing. Say so on
the scene's panel, and put it in the log (rule 8).

The mappings are a first proposal. They change at the checkpoint and
whenever a scene shows a better one.

## 6. Spikes and tests

### 6.1 Spikes (M1)

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Can a `.vfx` graph be opened from code: a constant made an exposed property, an event with a payload added, a block that reads points added? Try reflection, and an assembly reference file that puts our editor code inside Unity's assembly. The classes are internal and may move with the Editor | The owner or an agent with a screen edits the eight graphs by hand, following a written list. Tell the owner before stage C, since it changes who does what |
| S2 | Do several events in one frame each keep their payload, through a Spawn context and directly into Initialize? | Hold the extra ones for the next frames, and state the delay |
| S3 | On Metal: a structured buffer in a VFX graph; an array of vectors in a property block, read by a Shader Graph through an include file, in the vertex stage too, in the graph's preview, and with nothing assigned | Swap the forms: arrays or a small texture for the effect, a buffer for the material |
| S4 | Is an opened copy equal to the original at rest? For a shader, the same picture on the same mesh at the same phase. For an effect, a fixed seed, a fixed number of steps and the two compared | Compare what can be: the exposed defaults against the constants they replaced, the particle counts, and the pictures by eye |
| S5 | Where do the extra 50 to 70 ms of each clip sit? Compare the first strong hit in the decoded audio with its time in the analysis | If they are at the start, shift the XAS clip on the Timeline by the measured amount, per track. Report it to Control Signals, whose backlog has an item on sound against signals |

### 6.2 Tests

| Where | What |
| --- | --- |
| `Sonosthesia.Visuals.Tests.EditMode` | Controls: each type and mode, rest, a missing property reported; Rate gives the same total at 30 and 120 frames a second. Points: begin, move, end, fade, the order of replacement, the layout of the struct. Slots against a compiled graph. Both channel targets against scripted streams, with the plain schemas and one of a test's own. 0 bytes over 100 frames. The dependencies |
| `Sonosthesia.Visuals.SceneTests` | Each opened copy has the properties and events its scene names, and passes the comparison at rest. Each scene: no problems on its target; every control moves on each track |
| Play Mode, in the scene tests | Each scene for a few seconds: particles are born after an event; the picture changes where a point is and not far from it; no Console errors; captures in `Temp/VisualsScenes` |

Keep each test short and independent, so that scenes can be run one at
a time: a full run of fifteen in Play Mode should be the exception.

## 7. Milestones

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the code this phase calls and correct the plan. Add `com.unity.visualeffectgraph` 17.7.0. Restart the Editor, with the owner's agreement if anything is unsaved: allocation tests cannot be trusted before a restart after an install (`Unity/AGENTS.md`). Run the Control Signals and Control Channels assemblies to see that the install changed nothing |
| M1 | A | The five spikes, with their results in [Design](../Design.md) |
| M2 | B | The copying tool: from the packages' samples to the section's folder, only what is listed, with new GUIDs and every reference rewritten. `LICENCES.md`, with each file's source. The first three samples copied, and seen to work unopened |
| M3 | B | The core: controls, events, points, their tests |
| M4 | B | The slots for Control Signals, their Inspector and tests |
| M5 | B | The two channel targets, their Inspectors and tests |
| M6 | C | The stage: builder, Timelines for the three tracks, panel and switches, mouse and script. S5's correction applied |
| M7 | C | `01 Periodic Ribbons`: events from a signal and from a pointer |
| M8 | C | `03 Swarm`: controls, and points in an effect, from touch |
| M9 | C | `09 Hex Tiles`: a material, a spectrum, and points in a shader, from collisions. [Demos](../Demos.md) for the three. **Checkpoint 1: stop** |
| M10 | D | What the owner said, applied. `02 Flowing Ribbons` and `04 Dissolving Lion` |
| M11 | D | `05 Mushrooms` and `06 Roses` |
| M12 | D | `07 Darts` and `08 Hologram` |
| M13 | E | `10 Ocean`, `11 Flag` and `12 Grass` |
| M14 | E | `13 Shapes`, `14 Flow` and `15 Windows` |
| M15 | F | Measurements: time per frame on the processor and the graphics card for each scene; the cost of the targets per control, event and point; allocation; the frames from a pulse and from a touch to the picture. In [Design](../Design.md) |
| M16 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the package, folders and test counts. The summary of rule 8: for each effect, what was strong, what was weak, what the sample held back |

M4 and M5 do not depend on each other, nor do the scenes within stages
D and E.

## 8. The checkpoint, and checks only the owner can make

**Checkpoint 1, at M9.** Open the three scenes and play each on all
three tracks. The agent writes in §9 what to open and what to try.

- With *Music* alone: does the picture belong to the track? Which
  reaction is strongest, and which would not be missed?
- With *Touch* alone: does the effect answer at once and in the right
  place?
- With both: does the touch still show, or does the music drown it?
- Is anything too much, too fast, or tiring after a minute?
- Are the named controls the ones you would want to reach for?

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D12, answer O1 to O3, and say that the phase may start |
| M1 | If S1 fails: who edits the graphs |
| M9 | Checkpoint 1 |
| M16 | Judge the phase: which of the fifteen are worth taking further, and what the first original effect should be |

## 9. Implementation log

**Summary.** All seventeen milestones are built: the package
`com.sonosthesia.visuals`, the tool that copies and opens Unity's
samples, and fifteen scenes driven by music and by touch, pointer or
collisions. At rest every opened copy is Unity's, by test. No reaction
adds a frame of delay, and every scene takes 1.5 to 4.5 ms of the
graphics card at 1920 × 1080. The owner's answer at the checkpoint changed
how all of them use light (§9.5). What each effect gave and what held it
back is in [Design](../Design.md) §13, the costs in its §14.

**Not done:** nobody has watched the final scenes with the sound on.
That, and the judgement of the phase, are in [Backlog](../Backlog.md) §1.

### 9.1 Before the start (2026-12-24)

What was done while the plan was written:

- **The samples were read**, not run: their properties, events,
  capacities and blocks, from the files of the installed packages. No
  effect was opened in the Editor. What §5 says an effect can do when
  opened is a reading of its graph, to be proved.
- **The music was imported.** Fifteen MP3 files were copied unchanged
  from the owner's `sonosthesia-unity-demo-deform` project, analysed
  with `sonosthesia-audio-pipeline` 3.0.0.dev0 (branch `dev`, commit
  46e8b53, `standard` profile, supplied stems), and brought in to
  `Unity/Assets/Music`. A rule in `.gitattributes` sends that folder's
  `.xas` files to Git LFS; the small fixtures elsewhere are untouched.
- **To analyse again on the Mac**: the pipeline needs Python 3.11 or
  later, and its beat model is downloaded at first use. The python.org
  build of Python has no certificates of its own, and the download then
  fails with *Could not load the checkpoint*. Setting `SSL_CERT_FILE` to
  the path that `python -m certifi` prints cures it. Each track takes
  about ten seconds.

### 9.2 M0 to M9 (2026-12-24)

**M0.** Visual Effect Graph 17.7.0 was added and the Editor restarted.
The Edit Mode assemblies of Control Signals and Control Channels passed
as before. Their Play Mode assemblies were not run.

**M1, the spikes.** Details in [Design](../Design.md):

| # | Result |
| --- | --- |
| S1 | Yes, for both editors, through assemblies with a name Unity's own let in (§7 there) |
| S2 | Straight into Initialize, each event keeps its payload. Through a Spawn context all take the last one's (§4) |
| S3 | Both forms work, in the vertex stage too, and with nothing assigned (§5). The preview in the graph editor was not looked at |
| S4 | The opened copies are the originals, within what two originals differ by (§7) |
| S5 | 47.02 ms, at the start, the same in all three tracks (§11) |

**M2 to M5.** The copying tool, and the package with its three parts and
their Inspectors: 28 tests, among them the dependencies and 0 bytes
allocated in steady state.

**M6.** The stage. D9 needed no new code: `ScriptedPointerProvider` of
the interaction package already gives way to a live pointer. Its ten
seconds count from the last *press*, not from the last movement of the
mouse, and the script also plays when a scene starts.

**M7 to M9.** The three scenes: 18 scene tests and 8 Play Mode tests.

**Where the build differs from the plan:**

- Swarm's *Kick* is a control and not an event (Design §4).
- In all three scenes strong accents stand in for kicks, more weakly:
  Wrenched has no kick in its first 56 seconds.
- A kick launches four ribbons. One was hardly seen.

**Reactions** (rule 8), as judged from still pictures:

| Scene | Strong | Weak, or held back |
| --- | --- | --- |
| 1 | Launches on kicks; the colour of a section; the stirring by the bass, straight in quiet passages and curled in loud ones | The width, and the glow at the tips, are lost beside the launches. Twenty strips limit how many ribbons can be launched. Passages without drums are almost empty |
| 3 | The gathering before a drop, by far; the kicks after it | The speed of the turbulence hardly shows. In long loud passages shards leave the sphere and few come back between kicks. The parting around a finger is clear in quiet passages only |
| 9 | The spectrum; a bounce and its ring | The width of the lines. In loud passages the kick's ring competes with tiles that already glow |

### 9.3 Checkpoint 1: what to open and try

In `Unity/Assets/Scenes/Visuals/Phase1`, press Play and use the panel.
Each scene is described in [Demos](../Demos.md) §3. The questions are those
of §8 above.

1. **`01 Periodic Ribbons`** on Anubis, then Kepler from 0:30. Then turn
   *Music* off, and hold and drag the mouse over the dark.
2. **`03 Swarm`** on Anubis from 1:20, through the drop at 1:29. Then
   *Music* off, and press on the sphere.
3. **`09 Hex Tiles`** on Kepler from 1:00. Then *Music* off, and drop
   balls. Then both on: do the balls still show?

The agent saw still pictures and measured values. **It has not heard the
sound with the picture**, so whether a hit is seen when it is heard is
the first thing to judge.

### 9.4 What needs the owner's word

- **What the checkpoint shows**, before M10.
- **Two entries in `com.sonosthesia.testing`**, outside what rule 1
  allows. Without them four tests of `Sonosthesia.Testing.Tests.EditMode`
  fail: three of `DependencyTests` and one of `ComponentMenuTests`.
  - `DependencyTable.cs`: a row for `visuals`, whose `Visuals.Signals`
    refers to `Signals.Runtime` and `Visuals.Channels` to
    `Channels.Runtime`, and no other assembly of it to either.
  - `ComponentMenuTests.cs`: `["visuals"] = "Visuals"`.
- **The defaults** D1 to D12 and O1 to O3.

Not done, and planned for later: the measurements of cost and delay
(M15).

### 9.5 The owner's answer at Checkpoint 1 (2026-12-24)

> Yes, add the two visuals entries to the testing package. Note you can
> can translate from the domain of events (kick, snares, hi hats) to
> control signals using triggered envelopes. The hex map scene seems to
> light up too much and lacks contrast between beat and non beat
> sections, make better use of lighting "silence" to create a clearer
> link to the music. Then carry on with the other scenes.

- **Testing.** The two entries were added; its 132 tests pass.
- **Hex Tiles.** The bands no longer glow with their loudness. A kick
  lights the low bands, a snare the middle, a hat the high ones, each
  through an envelope over a floor that is nearly dark.
- **The rule for all scenes** came of it ([Design](../Design.md) §13).
  Scenes 1 and 3 were given a control for their light and brought to it.

The owner said nothing of scenes 1 and 3, nor of the defaults.

### 9.6 M10 to M16 (2026-12-24)

**M10 to M14.** The twelve scenes. Where they differ from §5:

- Scene 7 throws its darts 0.3 s before the hit, so that they land on it.
- Scene 13 gives each shape its own controls and slots.
- The slots gained *Aim*: a strong event lands nearer the place.
- The stage holds 60 frames a second, for the mushrooms
  ([Design](../Design.md) §12).

**Faults the tests found**, all mended:

| Fault | Found by |
| --- | --- |
| The roses' wind rested at 0, where Unity's is 0.5: the control did nothing, and at rest the effect was not Unity's | A mode that multiplies a rest of 0 is a problem; now also a test of every rest value |
| A touch that ended after its effect was switched off threw an exception | The measurements |
| Five scenes asked a pointer for a direction it does not have | The scenes in Play Mode |
| The thrown balls did not glow: this version of URP takes the keyword away unless the material has the flag `RealtimeDirectEmission` | The pictures |

Two tests were themselves wrong. One drew a new material in the frame it
was assigned in. The other took two runs of the mushrooms for the measure
of how far runs differ; it now takes four.

**M15.** [Design](../Design.md) §6 and §14.

**M16.** Tests at the close: `Sonosthesia.Visuals.Tests.EditMode` 30,
`Sonosthesia.Visuals.SceneTests` 105, `Sonosthesia.Visuals.PlayModeTests`
37 and the 17 measurements, `Sonosthesia.Testing.Tests.EditMode` 132, all
passed. The suites of other sections were not run again: none of their
code changed.
