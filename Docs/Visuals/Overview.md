# Visuals

Visuals makes music and touch visible: particles, surfaces and light
that follow a track and answer to a hand. Its aim is aesthetic. An
effect belongs here because it is beautiful, strange or striking, and
because what drives it can be felt in it.

The section was started on 2026-12-24 from the owner's request and
answers of that day (§7). Its first phase,
[Driven Samples](Done/Phase1-DrivenSamples.md), was built that day and
waits for the owner's judgement ([Backlog](Backlog.md) §1). It takes
fifteen effects that Unity ships as examples, eight made with Visual
Effect Graph and seven with Shader Graph, and puts each under the control
of music, touch, pointer and collisions, in a scene of its own.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | How a signal or a touch reaches an effect, and the reasons for the decisions |
| [Demos](Demos.md) | The fifteen demo scenes: what drives what, and what to try |
| [Backlog](Backlog.md) | What comes next, and what the owner has to check or confirm |

Neighbouring sections:

- [Control Signals](../ControlSignals/Overview.md) owns values and
  pulses: the analysis of a track, curves, the graph that maps them.
- [Control Channels](../ControlChannels/Overview.md) owns things that
  begin, live and end: a touch, a pointer that is down, a collision.
- [Reactive Geometry](../ReactiveGeometry/Overview.md) owns surfaces
  that are generated and simulated, with their own materials.
- [Virtual Instrument](../VirtualInstrument/Overview.md) turns the same
  touches into notes.

This section uses the first two and owns what lies between them and a
picture made with Unity's two graph tools.

## 1. Purpose

The repository can already read a track in detail and follow a finger
or a falling ball exactly. What it shows with them is mostly
functional: lamps, columns and bars that prove a value arrived. The
exceptions, the membranes and trees of Reactive Geometry, are built
from the ground up.

Unity has two tools made for spectacle. Visual Effect Graph simulates
particles by the thousand on the graphics card. Shader Graph draws
surfaces that move and glow. Neither can be reached from a signal graph
or a channel today, apart from a material's properties one at a time.

The section closes that gap, and then uses it to make things worth
looking at.

## 2. What the section explores

### 2.1 Three ways to act on an effect

Everything that drives a picture here takes one of three forms.

- A **control** is a value that is always there: how strongly a swarm
  is held together, how high the waves are. Loudness, tension or the
  progress of a section drive it.
- An **event** happens at a moment: a burst of ribbons, a dart thrown.
  A kick, a drop, a finger that lands or a ball that strikes sends it,
  with a place, a direction, a strength and a colour.
- A **point** is something that is in the scene for a while: a finger
  resting on a surface, the ring that spreads from where a ball hit. An
  effect sees every point at once, with its position, strength and age,
  and may be pulled, parted, bent or lit by each.

A signal can give all three. A channel gives events and points, because
its streams come and go.

### 2.2 Touch and music in one picture

Music is the same for everyone in the room. A touch belongs to one
person and one place. The section asks what happens when both act on
one effect: the track sets the state of the whole, the touch disturbs
it locally. Each scene has a switch for either, so that they can be
judged apart and together.

### 2.3 Knowing what comes next

A track that has been analysed is known to its end. An effect can
gather before a drop and break on it, where one driven by a microphone
can only follow. A touch cannot be foreseen, so it has to be answered
in the frame it happens. The two call for different reactions.

### 2.4 What makes a reaction feel right

Which quality of the music should move which quality of the picture?
How much is too much? When does a pulse read as a hit, and when as
noise? There is no formula. The section tries mappings, keeps what the
owner finds strong, and writes down why.

The first answer is the owner's: **silence has to be lit as silence**.
A hit is seen by its contrast with the moment before it. So a drum opens
the light and the light falls before the next one, and an effect that
is always bright says nothing about the music ([Design](Design.md) §13).

### 2.5 Borrowed first, then our own

The first effects are Unity's. They are well made, they are explained
from the inside, and they cover a wide range of techniques. Driving
them teaches where an effect should be open to the outside before any
effort goes into designing new ones.

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph Sources
        X[Track analysis<br/>.xas] --> SG[Signal graph]
        C[Curves, code] --> SG
        T[Touch] --> CH[(Channels)]
        P[Pointer] --> CH
        K[Collisions] --> CH
    end
    subgraph V["Visuals"]
        SG --> CO[Controls]
        SG --> EV[Events]
        SG --> PT[Points]
        CH --> EV
        CH --> PT
    end
    CO --> VFX[Visual Effect Graph]
    EV --> VFX
    PT --> VFX
    CO --> SH[Shader Graph material]
    PT --> SH
```

A material has no events. What an event does for particles, a point
does for a surface: it starts at a moment and its age carries the ring
or the flash.

## 4. Where it stands

| Phase | Builds | State |
| --- | --- | --- |
| [1: Driven samples](Done/Phase1-DrivenSamples.md) | The package `com.sonosthesia.visuals`; fifteen of Unity's effects given controls, events and points, and otherwise as shipped; a scene for each, driven by music and by touch, pointer or collisions | **Finished** on 2026-12-24; the owner's judgement is open |
| Original effects | Effects of our own design, from what Phase 1 shows about where an effect should be open and which mappings are strong | No plan |
| Composed pieces | Whole scenes that follow a track from start to end: several effects, cameras and full-screen looks that change with its sections and drops | No plan |
| Touch in VR | The effects under hands and controllers on a headset, within the frame time that allows | No plan |

The owner chose the three directions on 2026-12-24. Their order is the
planner's and not confirmed.

The music is in place: three tracks with their stems and analyses, in
`Unity/Assets/Music`, for any section to use.

## 5. Vision and direction

- **An effect as an instrument for the eye.** Someone who picks one up
  finds a few named controls that each do something visible, and can
  play it.
- **Pieces, not demonstrations.** A track played from start to end with
  a picture that has a beginning, a tension and a release of its own.
- **Something to put a hand into.** In a headset, a swarm that parts
  around the fingers and closes behind them.
- **Any source, any effect.** A signal graph made for one track works
  with the next, and an effect does not know whether a kick drum or a
  child's hand set it off.

## 6. Scope

In scope: effects made with Visual Effect Graph and Shader Graph; the
controls, events and points through which they are driven; the mappings
from music and touch to them; full-screen looks; the scenes and pieces
made with them.

Out of scope: the analysis of a track (the audio pipeline); the signal
graph and its nodes (Control Signals); touch, pointer and collision
sources (Control Channels); generated and simulated geometry (Reactive
Geometry); sound synthesis (Sound, Virtual Instrument). Visuals on
Reactive Geometry's surfaces, and one touch both seen here and heard
through Virtual Instrument, were offered as a direction and not chosen
for now ([Backlog](Backlog.md) §6).

## 7. Rules the owner has set

Decided on 2026-12-24 ([Design](Design.md) §10 has the reasons):

- The objective is aesthetic and artistic: effects that impress.
- Effects are driven by signals (floats and pulses above all, from XAS
  files or elsewhere) and by channels (touch, pointer and collision
  above all).
- Phase 1 takes selected examples from Unity's VFX Graph learning
  templates and Shader Graph feature examples, and drives them in real
  time before anything is customized. It works on copies, which gain
  controls and events and otherwise look as shipped.
- One package, `com.sonosthesia.visuals`, in which the assembly for
  signals and the assembly for channels do not refer to each other.
- Channels reach an effect directly, as events and as a shared list of
  live streams, with no signal graph between.
- Only the chosen effects and what they need are committed, with their
  sources and licences. Nothing with a non-commercial licence.
- One scene per effect, with both kinds of input and a switch for each.
- The tracks Anubis, Kepler and Wrenched, with their stems and their
  XAS version 2 analyses, are committed through Git LFS in a folder all
  sections share.
