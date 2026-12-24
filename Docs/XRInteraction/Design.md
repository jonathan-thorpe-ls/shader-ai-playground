# XR Interaction - Design

How a tracked person reaches the objects, channels and instruments of a
scene, and why it is done this way.

**Status on 2026-12-24:** stages A to D of
[Phase 1](Phase1-HandlesAndLayouts.md) are built: the workspace, the rig,
the session, the scripted devices, movable objects, the rig as touch
actors, an instrument's handles, the panel with two pages, and three
scenes. Nothing of it has met a headset. What is not built is marked **Not
built** below.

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

XR Interaction Toolkit **3.7.0**, the latest release for Unity 6000 (the
7.0.0 previews need Unity 7000), was read in its source and then tried, on
2026-12-24, by the spikes of Phase 1 (`Unity/Assets/Tests/XRInteraction/Spikes`,
explicit tests).

**The simulator**

- It adds a simulated headset and two simulated controllers to the Input
  System. No XR runtime is involved, so nothing in it depends on the
  platform supporting XR. The project's scripts on the Mac are compiled
  with `ENABLE_VR`, which it needs.
- The simulated devices and their states are public types. A script can add
  them itself and write their state each frame, without the simulator's
  keys. The simulator's own inputs can also be set by a script.
- The simulated devices do **not** tell the Input System that they run in
  the background, as a headset's do. When Unity loses its focus they are
  stopped: 0 grabs of 40. §9 has what was done about it.
- Simulated **hands** play recordings of real hands, held at a pose. They
  reach `XRHandSubsystem`, and `XRHandsPoseProvider` of Control Channels
  reads them: tracked, with a pinch of 1.00 on the *Pinch* recording and a
  grip of 0.98 on *Grab*. So hand touch actors could be played by them. What
  makes that subsystem is internal, so hands need the simulator's own
  component, and an expression's key pressed twice: once to load it, once to
  close the hand. Its four recordings weigh 31 MB and are not in the
  repository. Whether a pinch holds an object was not tried: the rig has no
  hands yet.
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
- **The far hold is smoothed** by default (`motionStabilizationMode`). A box
  at the end of the ray was still 5 cm from its place when the hand had
  stopped. The rig turns this off; whether a real hand's shake then shows is
  a check for the headset.
- **One interactable can hold a layout of 128 objects.** It finds their
  colliders by itself. It goes on answering to the ray when the objects move,
  when some go, and when others come and are registered.

**Panels**

- UI Toolkit in the world is supported, by ray and by fingertip. Scrolling
  by dragging works in this version of Unity.
- **The Toolkit answers only to a panel with a `UIDocument`** on the object
  of its collider (`XRUIToolkitHandler.HasUIDocument`). A `PanelRenderer`, the
  newer component on which this project's Link and Sound panels are built,
  gets nothing, by ray or by fingertip.
- **UI Toolkit takes no input while Unity has no focus**, unless a headset is
  active. The simulator is not one. What was tried, with a button, a toggle
  and a list pressed and dragged:

  | Panel | By | Unity has the focus | It has not |
  | --- | --- | --- | --- |
  | `UIDocument` | ray | works, 3 of 3 | nothing, 0 of 3 |
  | `UIDocument` | fingertip | works, 3 of 3 | nothing, 0 of 3 |
  | `PanelRenderer` | ray | nothing | nothing |
  | `PanelRenderer` | fingertip | nothing | nothing |

  Saying to UI Toolkit that a headset is active, as the Toolkit does while one
  is, lets only the desktop's mouse through.
- A press needs an `EventSystem` with the Toolkit's `XRUIInputModule`, a
  `PanelInputConfiguration` that redirects nothing, and an
  `XRUIToolkitManager`. An interactor of the Toolkit that finds no
  `EventSystem` makes one, without the other two. A fingertip also needs an `XRSimpleInteractable` with
  an `XRPokeFilter`, and a collider with some depth, named in the
  interactable's list: one that looks for its colliders leaves triggers out.
  The collider UI Toolkit makes has no depth and comes late, so the panel has
  a box of its own (`ColliderUpdateMode` *Keep*, shown in the Inspector only).
- **The ray passes through trigger colliders**: the Toolkit's casters ignore
  them by default, and the rig leaves that as it is. A thing to be pointed at
  needs a solid collider. Those of a layout's objects are solid, whichever
  kind of contact they are made for.
- `VisualElement.worldBound` on a panel in the world is in the units of the
  panel's object, with y **up**.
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
  Reality, HP Reverb G2 and a simple controller. All of them are turned on in
  the project for the desktop, with hand tracking, and none for Android.
- **The Toolkit's `XROrigin` asks for the floor only when the scene starts.**
  With no headset running then, it does not ask again. Since a headset is
  started by a key here, `XRSession` asks when it has started. Not yet seen on
  a headset.
- They differ in their buttons. Grip and trigger are the two to count on.

## 4. Packages and assemblies

Two packages, both at the version of the others.

| Assembly | Refers to | Holds |
| --- | --- | --- |
| **`com.sonosthesia.xr`** | | |
| `Sonosthesia.XR` | Unity only | The workspace (mode, selected object, history), the contracts of a handle and of a movable, and their mathematics |
| `Sonosthesia.XR.Toolkit` | the core, XR Interaction Toolkit | The rig, and the components that turn a hold into a change |
| `Sonosthesia.XR.UI` | the core, the Toolkit assembly | The panel in the world and the contract of a page |
| `Sonosthesia.XR.Channels` | the core, the Toolkit assembly, the interaction and XR packages of Control Channels | The rig as touch actors, silent in *Edit* |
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

An `XRWorkspace`, one per scene, holds three things.

- **The mode.** *Perform*: the rig's touch actors are on, handles are
  hidden, movables cannot be held. *Edit*: the reverse. Going to *Edit*
  switches the touch actors off, which ends their streams the way a lost
  hand does, so no note is left sounding. A mode does not change while a
  handle is held.
- **The selected object.** A component, `Selectable`, says that an object
  can be selected and what it is called. Holding an object selects it, and
  so does pointing at it and pressing the trigger. A press on the panel never changes
  the selection; the Toolkit's own *focus* is lost by such a press, which
  is why this is kept apart from it.
- **The history.** One hold, from grab to release, is one step, and so is
  one press on the panel. It keeps 50 steps, each with the object's state
  before and after; a step whose object is gone is passed over. Undo and redo
  are on the panel, and on two keys of a desk, `U` and `Shift U`.

The mode is on the panel too, and on the upper button of either controller.

## 6. Handles and movable objects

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

What is built of it: `XRHold` turns the Toolkit's grab into a press, a pull
and a release, for one hand or two; `Movable` moves an object by them, by its
rules (free, upright or not turning; anywhere, on a plane or on a line; a snap
for distance and angle); `HoldMarks` draws brackets at its corners, grey for
what can be moved, white where a hand points, orange for what is held or
selected. A body that physics moves is held still for the time of the hold. A
hand no longer seen lets go after a quarter of a second, and the object stays
where it last was.

**An instrument** gets all of this from one component, `LayoutEditing`, put
beside its `PitchedLayout`. It says where the handles are and does what a pull
asks, and knows no hand (`IHandleTarget`). `HandleSet` draws the handles of
any such target as balls, `LayoutHold` makes the instrument's objects one
thing to hold, and `LayoutGrip` is the bar that moves the whole.

```mermaid
classDiagram
    class IHandleTarget {
        <<core>>
        CollectHandles
        PressHandle / PullHandle / ReleaseHandle
        DescribeHandle
    }
    class XRHold { <<Toolkit>> }
    IHandleTarget <|.. LayoutEditing
    XRHold <|-- HandleHold
    XRHold <|-- LayoutHold
    XRHold <|-- Movable
    HandleSet o-- HandleHold : one for each point
    HandleSet --> IHandleTarget
    HandleHold --> IHandleTarget : pulls
    LayoutHold --> LayoutEditing : pulls by an object
    LayoutGrip o-- Movable : moves the whole
    LayoutEditing --> PitchedLayout : Change
```

- **A pull is taken from the press.** The arrangement as it was then is kept,
  and each pull is applied to it, not to the last result, so nothing drifts,
  however long the pull. The instrument is made again when the hand has moved
  0.5 mm, at most 30 times a second, and once more at the release.
- **One pull at a time.** A second hand cannot take another handle meanwhile.
  It can take the grip: an instrument is moved with one hand while the other
  shapes it.
- **What cannot be pulled says why.** A key of a keyboard, the middle of a
  ring, an object placed by hand, a shape on Unity's splines: the hand holds
  it, nothing changes, and the reason stands beside the hand.
- **A ball stands beside an object, not in it.** Many points of an arrangement
  are at the middle of a bar, where a ball would be hidden. It is then drawn
  just outside, with a line to its point.
- **A ball comes before an object while the hand is within 4 cm of it.**
  Beyond that the nearest thing counts. When balls always came first, a hand
  on a pad took the ball 8 cm away.
- **The trigger lifts a point out of its plane**, and letting go of it leaves
  the point at the height it was brought to. Otherwise a trigger let go a
  moment before the grip would drop it.
- **While something is pulled only its value is said.** The names of the other
  handles go away, or they lie over it.
- **Handles are solid and touch nothing.** The ray passes through triggers
  (§3), so their colliders are solid, and exclude every layer from physics.
- **The parts must not look for each other as they are switched on.** Unity
  adds the components another one requires before that one exists. In a scene
  they find each other; added in code they found nothing, and kept it.

## 7. The panel and its pages

A UI Toolkit panel of 44 by 52 cm stands in the world. A header gives the
mode, undo and redo, what an undo would take back, and the name of the
selected object. Below it is a **page** about that object.

```mermaid
classDiagram
    class XRPanel {
        <<component>>
        makes its face, its bar and what a press needs
        Bring
    }
    class XRPanelView {
        header, choice of the page
    }
    class XRPage {
        <<abstract component>>
        Priority
        AppliesTo(selected)
        Fill(element, selected, workspace)
        Leave
    }
    XRPanel --> XRPanelView : fills with
    XRPanelView o-- XRPage : beside the panel
    XRPage <|-- PlainPage : name, place and turn
    XRPage <|-- InstrumentPage : tuning, scale, root, range
    InstrumentPage --> PitchEditing : what a press does
    InstrumentPage --> PitchChoices : what a list holds
    InstrumentPage --> PitchStep : one press, one step
```

**A page is a component beside the panel.** It says whether it applies to an
object and fills an element with controls. Of those that apply, the one with
the highest priority is shown. So the instrument's page is in the instrument's
package, and the panel does not know it. Channels, routes and Link are pages of
the next phase (**Not built**), and are about the scene more than about one
object.

**A page is filled into an element given to it.** Tests fill one with no panel
and press its buttons by a call, on any machine and without the focus. The
choice of `UIDocument`, the only component the Toolkit answers to (§3), stays
in `XRPanel`.

**Where the panel is.** The scene places it. The bar below it moves it, in both
modes, and the lower button of a controller brings it 60 cm before the head, on
the side of that hand. It stays upright, with its face leaning back 15°. Where
it stands is no step of the history: an undo should take back what was done to
the scene. It is not brought while it is held.

**What stands behind it is safe.** A press on the panel, on a button or between
two, selects nothing behind it. The panel's box takes the ray first. A test
presses with a large object behind, then takes the panel away and presses again
to see that the object would have been reached.

**Rules for controls**: nothing smaller than 22 mm to press, text of 14 mm
or more at arm's length and beyond, no text fields, and no control that
opens a window of its own. One pixel of the style sheet is one millimetre. A
value is changed by the two buttons beside it. A long list takes the place of
the page, with a way back; it is dragged, or turned by two buttons, and a drag
chooses nothing. The face is opaque: a sign behind it was read through it.

**The instrument's page** writes the same data as the Inspector, through
`PitchedLayout.Change`, and only the pitches: an undo of a press leaves alone a
shape that was pulled meanwhile.

- A tuning or a scale is heard at the next touch, and the list stays open to
  try another.
- **Scales are those written for the size of the tuning in use**, by family,
  with *every degree* first. A test goes through each tuning with each scale
  listed for it: all of them solve without a complaint, and every scale of the
  library can be reached. A scale that does not fit a new tuning gives way to
  every degree.
- **The tuning in use may not be the one that is named.** A scale of another
  size, set in the Editor, brings its own. The lists are about the one that is
  heard, and choosing a scale there also puts the name right.
- The root goes by semitones and octaves and is written as a note name. From
  between two names it goes to the next; by an octave it keeps its cents.
- A range that two pitches give says so, and becomes the same one by steps at
  the first press on *First* or *Count*. A grid has no count of its own, and
  objects placed by hand have no range: those buttons are off, and say why.
- The last line is the layout's own problems, in its own words.

## 8. Perform: the rig as touch actors

The rig carries a `ControllerTouchActor` per controller, unchanged. What this
section adds is a provider that reads the controllers from the rig (§3),
`RigControllers`, and the switch by mode, `PerformOnly`. What a touch then
means for a note is Virtual Instrument's. **Not built:** `HandTouchActors`,
for when the rig has hands.

A touch needs a mass. Its momentum is what the touch mapping of Virtual
Instrument plays loudly or softly, and without a `ContactProfile` it is 0:
every note is nearly silent. `RigTouch` gives each controller the profile of
the fingers in Virtual Instrument's scenes (0.2 kg).

## 9. Working without a headset

**The answer of Phase 1: yes, an agent can build and test this section
without a headset**, except the presses on a panel, which need Unity to have
the focus. Four ways of working, each able to show less or more:

| | Way | Needs | Can show | Cannot show |
| --- | --- | --- | --- | --- |
| 1 | Tests of the core, no rig | Nothing | The mathematics, modes, history, what a page writes | That a hand reaches it |
| 2 | Simulated devices moved by a script | The Toolkit | Holding, pulling, pointing, touching, end to end; captures from the head's camera | Comfort, reach, hands |
| 3 | The Toolkit's simulator, with mouse and keys | A person | The same, tried freely | The same |
| 4 | A Quest 2 or 3, over Quest Link, on the Windows machine | The owner | Everything, that XR starts among it | Other makers' headsets |

Agents work by 1 and 2, on any platform. The owner judges mostly by 3, and
by 4 when a headset is at hand. The simulator draws one view, not one for
each eye, and no test asks for more.

**What was shown** (2026-12-24, on the Mac):

- A cube taken near and far by a script, carried, turned and let go: 40 times
  of 40 with Unity's focus and 40 of 40 without it, at worst 0.000 mm and
  0.000° from its place.
- The Toolkit's simulator, its inputs set by code, carried a cube too, with
  the focus. Without it the simulator does nothing, as nobody is at its keys.
- The keys that the demo scene's sign names, pressed one after the other: a
  controller chosen and moved, the mode, a hold, undo and redo, two hands.
- The hands, the panel and the layout: §3.

**`ScriptedDevices`** is way 2: a headset and two controllers, with calls to
move, point, grip, press, and lose a hand. Two things make them go on without
the focus, and both are needed:

- the layouts of the simulated devices are marked as running in the
  background, as a headset's are;
- their state is written for the *player's* update. Left to itself, the Input
  System takes the Editor's own state for the one to change when the focus is
  gone, which nothing in the scene reads.

`AThingIsHeldAndMovedWithoutTheFocus` sends the Input System the message of a
lost focus, so it needs to move no window.

**A click on the desktop must not cost a hand.** In the Editor, when a key or
a click comes right before the focus is lost, or when Play Mode starts behind
another window, the Input System resets every action. A grip is pressed again
sooner or later. But *Is Tracked* and *Tracking State* say the same thing for
hours, and so do the position and the rotation of a hand that is still. An
action that waits for a change then stays reset: the hand was taken for lost,
the pose of a hand or of the head stopped where it was, or a still hand was
found at the rig's origin. It would be so with a headset too, since
nothing in it is about simulation. `XRTrackingGuard`, on the rig, starts such
an action again when its device still speaks.

**A press on a panel** needs the focus, and a script cannot give it while the
Mac's screen is locked. Tests that press bring the Editor to the front, and
are inconclusive when it does not come (`EditorFocus`). What a page does with a
press is tested by way 1. A demo scene that plays by itself says on its sign
that the panel has no focus, does the rest, and ends as it began.

**The simulator aims with the mouse.** Once a controller is taken, its ray goes
where the mouse points, and a click is the grip on anything but UI. With two
mice, the one further from the corner of the screen counts, even one that is
switched off, so a test that brings a mouse puts the machine's own at zero for
its time.

**The simulator's head looks straight ahead**, from the origin of the rig's
camera offset. So that offset stands at eye height, and a demo scene moves its
rig 0.9 m back while it is simulated, or the table would be out of view. With
a headset the person stands where the scene means them to.

**Two traps.** `Application.isFocused` follows the Game view, and may stay
true behind another application. And a script's `activate` may bring one of
Unity's import workers, which share its name; `open -a` brings the Editor.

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

- **The panel under simulation** is the weakest point: a press is lost
  without the focus (§9).
- **Judgement without a headset.** Sizes, distances and the steadiness of
  a hand cannot be judged on a screen. Every such number is a first guess
  until the owner has worn it.
- **Virtual Instrument is moving.** Its Phase 3 is open, on the same
  handles this section uses.
- **The hub from inside a scene.** By the owner's rule for Link, a scene
  changes nothing in the hub; only a peer that is a *tool* may, and only
  when the hub accepts it. A panel can show routes. Whether it may ever
  change one is the owner's decision.
