# XR Interaction - Design

How a tracked person reaches the objects, channels and instruments of a
scene, and why it is done this way.

**Status on 2026-12-24:** nothing of this section is built. §2 and §3
describe what exists and what was found by reading it. §4 to §9 are the
architecture that [Phase 1](Phase1-HandlesAndLayouts.md) sets out to build,
and are **Not built**; the plan holds the detail, and each milestone moves
what it built here.

## Contents

1. [Principles](#1-principles)
2. [What exists to build on](#2-what-exists-to-build-on)
3. [What the Toolkit was found to do](#3-what-the-toolkit-was-found-to-do)
4. [Packages and assemblies](#4-packages-and-assemblies)
5. [Modes, selection and history](#5-modes-selection-and-history)
6. [Handles and movable objects](#6-handles-and-movable-objects)
7. [The panel and its pages](#7-the-panel-and-its-pages)
8. [Perform: the rig as touch actors](#8-perform-the-rig-as-touch-actors)
9. [Working without a headset](#9-working-without-a-headset)
10. [Decisions and their reasons](#10-decisions-and-their-reasons)
11. [Risks and open questions](#11-risks-and-open-questions)

## 1. Principles

1. **The other sections do not know that XR exists.** No package of
   another section refers to this one or to the Toolkit.
2. **The Toolkit is at the edge.** Modes, selection, history and the
   mathematics of a handle are plain code that a test runs with no rig.
   Toolkit components turn a hand into calls to it.
3. **One way to change a thing.** A handle, the panel, a script and the
   Editor change an instrument through the same data and the same call.
4. **XR never starts by itself.** A person starts it, in a scene made for
   it.
5. **No headset is special.** Devices are reached through OpenXR and the
   Toolkit, and only grip and trigger are taken for granted.
6. **Everything can be done without a headset**, by a script and by a
   person with a mouse and keys, or it is written down as unchecked.
7. **At rest it costs nothing.** No allocation in a frame in which nobody
   grabs, points or changes a page.

### Words

The Toolkit and the brief use *select* for two things, so these documents
use:

| Word | Means |
| --- | --- |
| **Hold** | An object is in the hand while a button or a pinch lasts. The Toolkit calls this *select* |
| **Selected object** | The one object that the handles and the panel are about, after the hand has let go. The Toolkit's nearest idea is *focus* |
| **Handle** | A point that changes one parameter of an object when it is pulled |
| **Movable** | An object that can be held and put elsewhere |
| ***Perform*, *Edit*** | The two modes (§5). Unity's own mode is always "Unity's Edit Mode" |

## 2. What exists to build on

| Need | What there is | Where |
| --- | --- | --- |
| XR in the project | XR Hands 1.10.0, XR Management 6.0.0 and OpenXR 1.19.0, for the desktop only, never started on their own. No Interaction Toolkit | [Control Channels](../ControlChannels/Design.md) §20.17 |
| Hands and controllers that touch | `HandTouchActors` and `ControllerTouchActor`, fed by providers of poses, scripted or tracked. Not yet tried on a headset | [Control Channels](../ControlChannels/Design.md) §10.4 |
| An instrument's handles as data | `Arrangements.ControlPoints` lists the points of an arrangement, each with its kind, axis and label; `ApplyControlPoint` writes one moved; `DescribeControlPoint` gives its value as text; `MoveSlot` reshapes the arrangement from one object pulled. All in the runtime, written with a VR tool in mind | [Virtual Instrument](../VirtualInstrument/Design.md) §13.9 |
| An instrument changed while it plays | `PitchedLayout.Change`, tested on a scene that plays | The same, §13.6 |
| Scales and tunings | 14 tunings and 54 scales as data, plus the 72 melakarta, listed at run time by `PitchLibrary` | The same, §13.2 |
| Panels in the world | A Link panel readable from a metre, with text of 14 to 20 mm | [Link](../Link/Design.md) §24.6 |
| What a panel could tell of Link | `LinkHubDirectory`: peers, channels, routes and delays, already in Unity | The same |

Three limits come with them:

- **Making a layout again allocates at least 120 KB** and takes 0.9 ms for
  128 objects. A handle pulled at a headset's 90 frames a second would
  allocate some 11 MB/s.
- **A practical touch layout is about 100 objects for two hands**, since
  each touch volume tests every actor at each physics step.
- **A layout on Unity's splines has no handles of its own**: its knots are
  the handles.

## 3. What the Toolkit was found to do

Read on 2026-12-24 in the source of XR Interaction Toolkit **3.7.0**, the
latest release for Unity 6000. The 7.0.0 previews need Unity 7000.
Nothing was installed or run: Phase 1's spikes check these.

**The simulator**

- It adds a simulated headset and two simulated controllers to the Input
  System. No XR runtime is involved, so nothing in it depends on the
  platform supporting XR. The project's scripts on the Mac are compiled
  with `ENABLE_VR`, which it needs.
- The simulated devices and their states are public types. A script can add
  them itself and write their state each frame, without the simulator's
  keys. The simulator's own inputs can also be set by a script.
- The simulated devices tell the Input System that they run in the
  background, so an Editor behind other windows should not stop them.
- Simulated **hands** play recordings of real hands, held at a pose. They
  reach `XRHandSubsystem`, so `XRHandsPoseProvider` should see them. What
  makes that subsystem is internal, so hands need the simulator's own
  component. Its four recordings weigh 31 MB.
- `XRControllerPoseProvider` reads Unity's older XR devices, where the
  simulated controllers do **not** appear. The rig needs a provider of its
  own.
- A project setting can add the simulator to every scene that plays. It
  must stay off: this project has a hundred scenes that are not XR.

**Grabbing**

- The Toolkit's `XRGrabInteractable` requires a rigidbody, and takes the
  object out of its parent while it is held. Both are wrong for an
  instrument. Its objects find their channel hub above them in the
  hierarchy; and a rigidbody on the root would receive the collisions that
  each struck bar listens for.
- The base class, `XRBaseInteractable`, has neither.

**Panels**

- UI Toolkit in the world is supported, by ray and by fingertip. Scrolling
  by dragging works in this version of Unity.
- The Toolkit recognises a panel by its **`UIDocument`**. It never mentions
  `PanelRenderer`, the newer component on which this project's Link and
  Sound panels are built. Those would probably not answer to a ray.
- **UI Toolkit ignores input while Unity is not the active application**,
  unless an XR device is active. The simulator is not one. An agent works
  with the Editor behind, so a simulated press on a panel may be lost.
- Text fields need the headset's own keyboard, or the Toolkit's sample of
  one.

**Other simulators**

- OpenXR's *Mock Runtime* is for tests of native code. Its manual says it
  does not replace a device for trying things in Play Mode.
- Other makers' simulators stand in for a headset under OpenXR. The owner
  decided on 2026-12-24 to use the Toolkit's alone (§10).

**Headsets**

- Under OpenXR a controller is reached through a *profile*. The installed
  OpenXR package has profiles for the Touch controllers of the Quest 2,
  Quest 3 and Quest Pro, and for Valve Index, HTC Vive, Windows Mixed
  Reality, HP Reverb G2 and a simple controller. Only *Oculus Touch* is
  turned on in the project, with hand tracking, for the desktop.
- They differ in their buttons. Grip and trigger are the two to count on.

## 4. Packages and assemblies

**Not built.** Two packages, both at the version of the others:

| Assembly | Refers to | Holds |
| --- | --- | --- |
| **`com.sonosthesia.xr`** | | |
| `Sonosthesia.XR` | Unity only | The workspace (mode, selected object, history), the contracts of a handle and of a movable, and their mathematics |
| `Sonosthesia.XR.Toolkit` | the core, XR Interaction Toolkit | The rig, and the components that turn a hold into a change |
| `Sonosthesia.XR.UI` | the core, the Toolkit assembly | The panel in the world and the contract of a page |
| `Sonosthesia.XR.Channels` | the core, the Toolkit assembly, the channels core, the interaction and XR packages of Control Channels | The rig as touch actors, silent in *Edit* |
| `Sonosthesia.XR.Simulation` | the Toolkit assembly | Simulated devices moved by a script |
| **`com.sonosthesia.xr.instrument`** | | |
| `Sonosthesia.XR.Instrument` | the core, the Toolkit and UI assemblies, the layout and pitch assemblies of Virtual Instrument | A layout's handles, and its page |

```mermaid
flowchart BT
    CORE[Sonosthesia.XR]
    TK[.Toolkit] --> CORE
    UI[.UI] --> TK
    CH[.Channels] --> TK
    SIM[.Simulation] --> TK
    INS[Sonosthesia.XR.Instrument] --> UI
    INS --> VI[Virtual Instrument:<br/>layout and pitch]
    CH --> CC[Control Channels:<br/>core, interaction, xr]
    TK --> XRI[XR Interaction Toolkit]
```

The instrument is a package of its own because it brings the sound engine
with it. A later page about Link, or about a surface, follows the same
pattern.

## 5. Modes, selection and history

**Not built.** An `XRWorkspace`, one per scene, holds three things.

- **The mode.** *Perform*: the rig's touch actors are on, handles are
  hidden, movables cannot be held. *Edit*: the reverse. Going to *Edit*
  switches the touch actors off, which ends their streams the way a lost
  hand does, so no note is left sounding. A mode does not change while a
  handle is held.
- **The selected object.** A component, `Selectable`, says that an object
  can be selected and what it is called. Holding an object selects it, and
  so does pointing at it and pressing. A press on the panel never changes
  the selection; the Toolkit's own *focus* is lost by such a press, which
  is why this is kept apart from it.
- **The history.** One hold, from grab to release, is one step, and so is
  one press on the panel. Undo and redo are on the panel. A step keeps the
  object's state before and after.

## 6. Handles and movable objects

**Not built.**

```mermaid
sequenceDiagram
    participant H as Hand
    participant X as Handle (Toolkit)
    participant M as Handle mathematics (core)
    participant L as PitchedLayout
    H->>X: hold
    X->>M: press: where the hand is, where the handle is
    loop each frame while held
        H->>X: the hand's pose
        X->>M: drag
        M-->>X: the handle's place, on its axis or plane
        X->>L: Change (when it moved enough, at a bounded rate)
    end
    H->>X: let go
    X->>L: Change, once more
    X->>X: one step in the history
```

- **No jump.** What is held keeps its distance from the hand at the grab.
- **Constraints are the handle's.** One tied to an axis takes the nearest
  place on it. A free one stays in its plane unless it is asked to leave
  it, because a hand in the air wavers and an instrument should stay flat.
- **An object is moved by the section's own component**, on the Toolkit's
  base class, for the reasons of §3. With one hand it follows the hand, and
  can be kept upright. With two hands it turns with the line between them.
  Size does not change: an instrument's sizes are in metres, and scaling
  its transform would make them false.
- **An instrument offers three things to hold**: the points of its
  arrangement; any of its objects, which reshapes the arrangement as
  Unity's Move tool does in the Editor; and a grip at its front edge, which
  moves the whole.
- **Handles are few.** Only those of the selected object show.

## 7. The panel and its pages

**Not built.** A world-space UI Toolkit panel of about 40 by 50 cm that
can itself be held and placed. A header gives the mode, undo and redo, and
the name of the selected object; below it is a **page**.

A page is a component beside the panel that says whether it applies to an
object and fills an element with controls. The panel asks each page in
turn. So the instrument's page is in the instrument's package, and the
panel does not know it. Phase 1 has two pages: the instrument's, and a
plain one with a name and a pose for anything else. Channels, routes and
Link are pages of the next phase, and are about the scene more than about
one object.

A page is filled into a root element given to it, whichever component
draws that element, so that tests can fill one with no panel, and so that
the choice between `UIDocument` and `PanelRenderer` (§3) stays in one
place.

**Rules for controls**: nothing smaller than 22 mm to press, text of 14 mm
or more at arm's length and beyond, no text fields, and no control that
opens a window of its own.

## 8. Perform: the rig as touch actors

**Not built.** The rig carries `HandTouchActors` for hands and a
`ControllerTouchActor` per controller, unchanged. What this section adds is
a provider that reads the controllers from the rig (§3), and the switch by
mode. What a touch then means for a note is Virtual Instrument's.

## 9. Working without a headset

**Not built**; this is what Phase 1 finds out first. Four ways of working,
each able to show less or more:

| | Way | Needs | Can show | Cannot show |
| --- | --- | --- | --- | --- |
| 1 | Tests of the core, no rig | Nothing | The mathematics, modes, history, what a page writes | That a hand reaches it |
| 2 | Simulated devices moved by a script | The Toolkit | Holding, pulling, pointing, end to end; captures from the head's camera | Comfort, reach, hands |
| 3 | The Toolkit's simulator, with mouse and keys | A person | The same, tried freely | The same |
| 4 | A Quest 2 or 3, over Quest Link, on the Windows machine | The owner | Everything, that XR starts among it | Other makers' headsets |

Agents work by 1 and 2, on any platform. The owner judges mostly by 3, and
by 4 when a headset is at hand. The simulator draws one view, not one for
each eye, and no test asks for more.

## 10. Decisions and their reasons

Those of the owner are in [Overview](Overview.md) §7. These are the
planner's, unconfirmed ([Backlog](Backlog.md) §2), except the last two,
which are the owner's of 2026-12-24:

| Decision | Reason | Not taken |
| --- | --- | --- |
| Two modes, chosen by the user | The same hand on the same key plays or moves it. Guessing which would be wrong at the worst moment | A button held to edit: it takes a hand, and has no equivalent for tracked hands |
| Own components for moving, on the Toolkit's base class | A rigidbody and a lost parent break an instrument (§3) | `XRGrabInteractable`, which is right for things that are thrown |
| Own selection, beside the Toolkit's *focus* | It must survive a press on the panel | *Focus* alone |
| Two packages | One would bring the sound engine to any scene that wants a rig | One package with an assembly per section, as Visuals has |
| Touch stays Control Channels' | It works, and other sections depend on it | Touch rebuilt on the Toolkit's poke |
| The Toolkit's 3.7.0 | The latest for this Unity | 7.0.0-pre.2, which needs Unity 7000 |
| Only the Toolkit's simulator | It is enough: drawing for both eyes need not be tested | Meta's XR Simulator, an application of its own that asks for Meta's SDK |
| Any headset that OpenXR and the Toolkit support, a Quest 2 or 3 first | The section should not be tied to one maker | Meta's SDK, or code for a named device |

## 11. Risks and open questions

- **The panel under simulation** is the weakest point (§3): two of the
  findings could each stop an agent from pressing a button.
- **Judgement without a headset.** Sizes, distances and the steadiness of
  a hand cannot be judged on a screen. Every such number is a first guess
  until the owner has worn it.
- **Virtual Instrument is moving.** Its Phase 3 is open, on the same
  handles this section uses.
- **The hub from inside a scene.** By the owner's rule for Link, a scene
  changes nothing in the hub; only a peer that is a *tool* may, and only
  when the hub accepts it. A panel can show routes. Whether it may ever
  change one is the owner's decision.
