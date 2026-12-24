# XR Interaction

XR Interaction is where a person stands inside a scene and works on it:
plays it by touch, takes hold of things and arranges them, points at one
and sees what it is, how it is set and what it is connected to.

The section was started again on 2026-12-24 from the owner's brief
([Done/Ideas.md](Done/Ideas.md)). It had one page before that, written
before Control Channels existed, which planned hands as a source of
Control Signals ([Done/Preliminary.md](Done/Preliminary.md)). Its
first phase, [Handles and Layouts](Phase1-HandlesAndLayouts.md), is in
progress: objects and instruments can be held, moved, reshaped and tuned
(§4).

The brief says that the specifications are vague and will be refined over
several iterations. These documents therefore separate what the owner
asked for (§7) from what the planner proposes, which is listed for
confirmation in the [Backlog](Backlog.md) §2.

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | What exists to build on, the intended architecture, and the reasons for it |
| [Demos](Demos.md) | The demo scenes, and three ways to play them |
| [Backlog](Backlog.md) | What comes next, and what the owner has to decide |
| [Phase 1](Phase1-HandlesAndLayouts.md) | The plan of the first phase |
| [Done](Done/) | The brief and the earlier page. A log, not the current state |

## 1. Purpose

Today everything in this repository is set up at a desk, with a mouse, in
Unity's Editor or in the hub's window, and then looked at. An instrument
that is to be played with the hands has to be fitted to the hands: how far
the keys are, how the arc bends round the player, which scale lies under
the fingers. That is judged from inside, and it should be changed from
inside.

The section gives three abilities, and one place to see from.

## 2. What the section explores

### 2.1 Touching what makes the sound and the picture

A fingertip or a controller touches an object, and a touch channel carries
the contact: where, how fast, how deep, for how long. Notes, effects and
surfaces already answer to such channels. Control Channels owns them and
the sources that fill them; this section puts a tracked person at the
other end.

### 2.2 Taking hold of things

Objects are grabbed, moved, turned and set down, near or at a distance,
with one hand or two. An instrument is one such object. It also has
**handles**: the end of its line, the bend of its arc, the radius of its
ring. Pulling one reshapes the whole instrument, and the notes stay in
order.

### 2.3 The selected object

One object at a time is **selected**: the last one taken hold of or
pointed at. It is marked in the scene, its handles show, and the panel is
about it. Selection is what makes a small interface enough for a large
scene: the panel does not list everything, it shows what matters for this
one thing.

### 2.4 A panel in the space

A panel made with UI Toolkit stands in the world, worked with a ray or a
fingertip. It shows the properties of the selected object and lets some be
changed. In time it also shows what cannot be seen by looking: the
channels of the scene and what they carry now, the routes between them,
the connection to the Link hub and who else is on it.

### 2.5 Performing and editing

The same hand on the same key means two things: play it, or move it. The
section keeps them apart with two modes.

| Mode | A hand on an instrument | Handles | Panel |
| --- | --- | --- | --- |
| **Perform** | Plays it | Hidden | Works |
| **Edit** | Moves and reshapes it, in silence | Shown | Works |

*Edit*, in italics in these documents, is this mode. It has nothing to do
with Unity's Edit Mode, which is always written with Unity's name.

### 2.6 Working without a headset

Most of the work is done by agents and on a Mac, where no headset can be
connected. The headset for now is a Quest 2 or 3, joined to a Windows PC by
Meta's Quest Link (which is not this repository's Link), and nothing is
made for it alone. Unity's XR Interaction Toolkit can simulate a headset and its
controllers. How much of the section can be built and tested that way was
the first question of Phase 1. The answer: nearly all of it. A script moves
simulated controllers that hold, point and touch as real ones do, on any
machine and with nobody there; a person can do the same with a mouse and
keys. What needs more is a press on the panel, which Unity takes only while
it has the focus, and everything about comfort, which needs a headset.

## 3. How the parts fit

```mermaid
flowchart LR
    P["Headset, or a<br/>simulated one"] --> R["Rig: head,<br/>hands, controllers"]
    R -- "Perform" --> T["Touch channels"]
    R -- "Edit" --> H["Handles"]
    R -- "ray or fingertip" --> UI["Panel"]
    H --> S["Selected object"]
    S --> UI
    H --> O["Objects and<br/>instrument layouts"]
    UI --> O
    T --> N["Notes, effects,<br/>surfaces"]
    O -. "are touched" .-> T
```

## 4. Where it stands

| Phase | Builds | State |
| --- | --- | --- |
| [1: Handles and layouts](Phase1-HandlesAndLayouts.md) | The Toolkit installed, and an answer to whether an agent can work without a headset. Objects grabbed and arranged. The two modes, selection, an instrument reshaped by its handles, and a first panel for its scale and tuning | **In progress**: the answer is yes, by a script that moves simulated controllers; objects are grabbed and arranged in a first scene, in a second three instruments are played, moved and reshaped by their handles; and in a third a harp and a keyboard are tuned from the panel. The owner passed its Checkpoints 1a and 1b on 2026-12-24. The headset and the measurements are to come |
| 2: The explorer | The panel shows the properties of any selected object, the channels and what they carry, the routes, and the Link connection | No plan |
| 3: Hands that play | The rig on a headset, tuned for playing: contact profiles for fingertips and palms, the hand's pose, haptics | No plan. Virtual Instrument has a postponed phase, *hands and controllers in VR*, that covers part of it: which section does what is to be decided |
| Later: environments | Creating, editing and saving a whole environment from inside | No plan. The owner placed it after Phase 1 |
| Later | Hand modes and tools held in the hand; gestures | No plan |

The order after Phase 1 is the planner's and not confirmed.

## 5. Vision and direction

- **The instrument is fitted while it is worn.** Stand in it, pull the arc
  closer, choose another raga, play, pull again, and never take the
  headset off.
- **Nothing hidden.** Whoever touches an object can ask it what it writes,
  who listens, and why nothing is heard.
- **One set of tools for all sections.** An instrument comes first. A
  membrane, an effect or a Link peer can offer handles and a page of its
  own in the same way.
- **The same scene at a desk.** Whatever is changed in the headset is
  changed through the same data as in the Editor, so work moves from one
  to the other.

## 6. Scope

In scope: the rig and its simulation; grabbing, handles and selection; the
two modes; the panel in the world and its pages; gestures, constraints and
haptics when their time comes; the demo scenes.

Out of scope:

- the touch channels, their sources, and hands and controllers as touch
  actors ([Control Channels](../ControlChannels/Overview.md));
- how an instrument is laid out, pitched and played
  ([Virtual Instrument](../VirtualInstrument/Overview.md));
- the hub, its routes and its protocol ([Link](../Link/Overview.md));
- how a surface answers to a touch
  ([Reactive Geometry](../ReactiveGeometry/Overview.md)) or an effect does
  ([Visuals](../Visuals/Overview.md));
- synthesis ([Sound](../Sound/Overview.md)).

The other sections do not depend on this one, and nothing of XR enters
their packages. What this section needs and they lack is written in the
[Backlog](Backlog.md) §7.

## 7. What the owner has set

On 2026-12-19: the XR setup is built on Unity's XR Interaction Toolkit.
XR never starts by itself (a rule of the project since Control Channels
Phase 3).

On 2026-12-24, in the brief:

- touch control channels are how a user interacts with processes;
- the environment is configured by grabbing and moving objects, and by
  adjusting the layout of virtual instruments;
- there is a selected object, which focuses information and editing;
- the interface is in the world, made with UI Toolkit;
- Phase 1 installs the Toolkit, finds out whether agents can work with its
  simulator, makes basic handles, and has an edit mode for layouts with a
  basic interface for scales and tunings.

Later the same day, in answer to the plan's questions:

- the simulator is the main way of working, and a Quest 2 or 3 over Quest
  Link the headset for now; the system stays compatible with any headset
  as far as OpenXR and the Toolkit allow;
- only the Toolkit's simulator is used, and drawing for both eyes needs no
  test;
- creating, editing and saving environments comes later, not in Phase 1.
