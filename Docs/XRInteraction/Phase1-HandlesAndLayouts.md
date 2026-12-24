# XR Interaction - Phase 1: Handles and Layouts

The plan of the section's first phase. It installs Unity's XR Interaction
Toolkit and finds out whether an agent can work on XR with no headset. It
then builds the basic tools: objects that are grabbed and arranged, a mode
for editing, an instrument reshaped by its handles, and a first panel for
its scale and tuning.

**Status: ready to start.** Planned on 2026-12-24. The owner answered its
open questions the same day (§2.1) and gives it to an agent. The first
milestone is M0.

This document is written for the agent, or agents, who will do the work.
Read these first:

- [Overview](Overview.md) and [Design](Design.md): the words *hold*,
  *selected object*, *Perform* and *Edit*, and what was read of the Toolkit
  (Design §3).
- Virtual Instrument's [Design](../VirtualInstrument/Design.md) §13.3,
  §13.6, §13.7 and §13.9 (layouts, their changes and their handles).
- Control Channels' [Design](../ControlChannels/Design.md) §10.4 (hands and
  controllers) and §20.17 (how XR is kept off).
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).

## Contents

1. [What phase 1 delivers](#1-what-phase-1-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Starting point](#4-starting-point)
5. [Stage A: can an agent work without a headset](#5-stage-a-can-an-agent-work-without-a-headset)
6. [Design fixed for this phase](#6-design-fixed-for-this-phase)
7. [Milestones](#7-milestones)
8. [Checks only the owner can make](#8-checks-only-the-owner-can-make)
9. [Working method](#9-working-method)
10. [Implementation log](#10-implementation-log)

## 1. What phase 1 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The Toolkit installed, and a written answer about working without a headset | M0 to M2 |
| B | The rig, the two modes, selection, history, objects grabbed and arranged. The first checkpoint | M3 to M5 |
| C | An instrument moved and reshaped by its handles | M6 |
| D | The panel, with a page for scale and tuning. The second checkpoint | M7, M8 |
| E | A headset, the measurements and the close | M9 to M11 |

**Done when:**

1. The Toolkit is in the project, XR still never starts by itself, and
   every test assembly passes as it did before (M1).
2. [Design](Design.md) §9 says, from tests that were run, which ways of
   working without a headset hold and where each stops (M2).
3. An object is grabbed, moved, turned and released, near and far, with
   one hand and with two, by a test with no headset and no keyboard, and
   ends within 1 mm and 0.5° of where it was taken (M5).
4. In *Edit*, touching an instrument sounds nothing; in *Perform*, nothing
   on it can be moved. No note is left sounding by the change (M5, M6).
5. Each of the nine arrangements can be reshaped by every handle it has,
   and one undo brings it back (M6).
6. On the panel, a tuning, a scale, a root and a range are chosen for the
   selected instrument, and the next touch plays the new pitch (M8).
7. The three scenes pass their tests and can be played with mouse and keys
   (M5, M6, M8).
8. The owner has tried them at both checkpoints, and what the owner said is
   acted on or in the backlog.

**Not in phase 1**: channels, routes or Link on the panel; objects made,
copied or removed; anything kept when the scene stops; the size and shape of an instrument's objects, their
overrides and its curves on Unity's splines; gestures, haptics, movement
through the scene; tuning the rig for playing on a headset; Android; any
change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner

On 2026-12-24, from the brief ([Done/Ideas.md](Done/Ideas.md)): the three
subjects of this phase (the Toolkit and its simulator; basic handles; an
edit mode for layouts with a basic interface for scales and tuning), and a
panel made with UI Toolkit in the world. Before that: the setup is built on
the Toolkit (2026-12-19), and XR never starts by itself (2026-12-16).

Later on 2026-12-24, in answer to this plan's questions:

| Question | Answer | What it means here |
| --- | --- | --- |
| Which headset | "Mostly" the simulator, and a Quest 2 or 3 over Quest Link "for now". The system "should be compatible with others as much as OpenXR and XR interaction toolkit allow" | The simulator is the main way of working. The headset is a check on the Windows machine (M9). Nothing is written for one maker's device (§6.1) |
| Are edits kept | Not in this phase: "creating, editing and saving environments will come later" | What is changed while a scene plays is lost when it stops. The *Pitched Layouts* window can still save the selected layout as a preset while playing |
| Another simulator, to test both eyes | No: there is no need to draw for both eyes, and the Toolkit's simulator is to be used | No other simulator is installed, and no test asks for stereo |

*Quest Link* is Meta's connection between a Quest and a Windows PC. It has
nothing to do with this repository's Link section.

### 2.2 The planner's defaults, to be confirmed

| # | Question | Default |
| --- | --- | --- |
| D1 | Version of the Toolkit | 3.7.0, the latest for this Unity |
| D2 | Packages | `com.sonosthesia.xr`, and `com.sonosthesia.xr.instrument` for what knows an instrument ([Design](Design.md) §4) |
| D3 | The Toolkit's samples | Only what is used is committed, in the folder where Unity puts it, `Unity/Assets/Samples`: the input actions of *Starter Assets* with what they need, and the simulator without its 31 MB of hand recordings unless S3 shows they are worth it |
| D4 | Controllers or hands | Controllers first, in every test and scene. Hands in the simulator are one spike (S3) |
| D5 | The buttons | Grip holds. Trigger presses, and selects what it points at. The upper button changes the mode. The lower button brings the panel in front of the user. These two are shortcuts: some controllers lack them, so the panel changes the mode too, and it can be fetched from afar with the ray |
| D6 | The mode at the start | *Perform* |
| D7 | What moves in *Edit* | Objects with the section's *Movable* component only. Nothing is movable because it has a collider |
| D8 | An instrument while it is moved | Kept upright: it turns about the vertical only. A switch on the component frees it |
| D9 | Two hands | Move and turn. No scaling |
| D10 | Pulling one object of an instrument | Reshapes the whole arrangement, as it does in the Editor since Checkpoint 3a of Virtual Instrument. A key of a keyboard, which has nothing to reshape, does not move |
| D11 | A free point of an arrangement | Stays in its plane. With the trigger held too, it moves freely |
| D12 | The panel | One, in the world, placed by the scene, movable in both modes. Not attached to a hand |
| D13 | The panel in *Perform* | It works there too, so that a scale can be tried while playing |
| D14 | How scales are listed | Those written for the size of the tuning in use, by family. Choosing a tuning for which the scale does not fit takes the tuning's every degree |
| D15 | Scenes | Three (§6.6) |
| D16 | Starting XR for a headset | A component in the scenes of this section starts it when the user presses a key, and stops it when the scene ends. Without that, the scene is simulated |
| D17 | Checkpoints | Two: after M5 and after M8 |
| D18 | Controller profiles | Every controller profile that the OpenXR package offers for the desktop is turned on for Standalone, beside *Oculus Touch*, which is on: among them *Meta Quest Touch Plus* (Quest 3), Valve Index, HTC Vive and the simple controller. Nothing for Android |

### 2.3 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | **Does stage C wait for Virtual Instrument's Checkpoint 3b?** Its Phase 3 is still open on the handles that stage C uses | It does not wait. Stage C uses the handles as they are then, and follows them if the checkpoint changes them |

## 3. Rules

1. **Work only on** the two new packages, `Unity/Assets/Samples` (D3), this
   section's folders under `Unity/Assets` (`Scenes/XRInteraction`,
   `Editor/XRInteraction`, `Tests/XRInteraction`), the package manifest,
   the dependency table of `com.sonosthesia.testing`, the Standalone
   controller profiles in `Unity/Assets/XR` (D18), `Docs/XRInteraction`,
   and the lines about this section in the two `AGENTS.md`. What another
   section lacks goes to [Backlog](Backlog.md) §7.
2. **XR never starts by itself.** `XRNotStartedTests` stays green. The
   project setting that adds the simulator to every scene stays off, and so
   does *Initialize XR on Startup*. Android gets no loader.
3. **No logic in a Toolkit component that a test without a rig could
   cover.**
4. **An instrument is changed only through `PitchedLayout.Change`.**
5. **One hold is one step** in the history.
6. **Nothing allocates in a frame** in which nobody holds, points or
   presses.
7. **A test names what it stands for.** One that moves simulated devices
   says so, and is never reported as a check on a headset.
8. **Look at the captures**, from the head's camera, and not only at test
   results.
9. One Editor, shared. Work on `dev`; commit only when asked. Documents
   change with the work.
10. **No maker's own package or code.** Devices are reached through OpenXR
    and the Toolkit only: no SDK of Meta or another maker, no test of a
    device's name, and nothing that needs more than grip and trigger.
11. **Stop at the two checkpoints**, and at the end of stage A if its stop
    rule says so (§5.3).

## 4. Starting point

Rows marked *read* were read in the source on 2026-12-24 and not run. M0
checks those about this project, and stage A those about the Toolkit.

| Subject | State | Known by |
| --- | --- | --- |
| The Mac | Apple silicon. No headset can be connected. Unity's scripts there are compiled with `ENABLE_VR` | the compiler's arguments |
| The Toolkit | Not installed. It needs XR Core Utilities 2.4, the Input System 1.8 and uGUI 2.0, all present in later versions | the registry |
| Simulated controllers | Public types a script can add and write to, with no XR runtime | read |
| `XRControllerPoseProvider` | Reads devices among which the simulated controllers do not appear | read |
| `XRHandsPoseProvider` | Reads the first running hand subsystem, which the simulator's hands are | read |
| A layout's points | `ControlPoints`, `ApplyControlPoint` and `MoveSlot` are in the runtime. A point given is where it should be, in the layout's frame | read |
| Pulling an object in the Editor | `MoveSlot` is called with the slot as last solved, so a pull is followed step by step and not from the press. Whether that drifts over a long pull in the air is to be tested | read |
| Making a layout again | 0.9 ms and at least 120 KB for 128 objects | [Virtual Instrument](../VirtualInstrument/Design.md) §13.7 |
| World panels | Drawn in Play Mode only, while Unity runs its own update | [Link](../Link/Design.md) §24.6 |
| Grouping scales by family and size | Done by `LibraryDropdown`, in an Editor assembly. The entries themselves are listed at run time | read |

## 5. Stage A: can an agent work without a headset

### 5.1 The question

The answer decides how this section is worked from now on. It has to be a
result, not an impression: an agent, on this Mac, with the Editor open
behind other windows and nobody at the keyboard, does the thing and shows
that it was done.

### 5.2 The spikes

| # | Question | Passes when |
| --- | --- | --- |
| S1 | **Installing.** What does it write, and does anything change for the rest of the project? | Every file written is listed. The test assemblies give the counts of M0. XR does not start. The Editor is restarted before any allocation test |
| S2 | **Controllers moved by a script.** A simulated headset and two controllers are added by code. One grabs a cube, near and then far, carries it and lets go | 20 runs of 20, the cube within 1 mm and 0.5°, with the Editor in front and behind. Then the same through the simulator itself, its inputs set by code |
| S3 | **Hands.** The simulator's hands, with a pinch and a grab from its recordings | It is known whether a pinch grabs the cube, whether `XRHandsPoseProvider` sees the hand, and whether `6 Hands` could be played by it. Worth its 31 MB, or not |
| S4 | **A panel.** One button, one toggle and one long list on a world panel, by ray and by fingertip | Eight cases tried and written in a table: `UIDocument` and `PanelRenderer`, ray and fingertip, the Editor in front and behind |
| S5 | **An instrument in the hand.** One interactable on a layout of 128 objects, its colliders those of the objects | It is known whether a changed layout keeps answering to the ray, whether triggers are hit, and what a pull costs per frame when the layout is made again at each frame, and at most 30 times a second |

If S4 finds that a press is lost while the Editor is behind, look for a way
round it in this order: bringing the Editor to the front for those tests
only; sending the event to the element directly, with the ray's hit tested
apart; a report to Unity. The way taken is written in Design §9.

If S4 finds that a `PanelRenderer` does not answer to a ray, this section's
panels use `UIDocument`, and the backlog says what that means for Link's
and Sound's.

### 5.3 The answer, and the stop rule

M2 writes in [Design](Design.md) §9 each way of working, what was shown and
what was not. Then:

| Result | What follows |
| --- | --- |
| S2 passes | The phase goes on, with every later milestone tested by a script that moves simulated devices |
| S2 passes only with the Editor in front | It goes on; the tests bring it to the front, and `Unity/AGENTS.md` says so |
| S2 does not pass | **Stop**, and tell the owner what was found. The choice left is to build with tests of the core only, and the owner's hands as the check |
| S3 or S4 does not pass | It goes on. Hands, or presses on the panel, become checks of the owner's |

The answer is also tried once on the Windows machine when the owner next
uses it (M9), so that it holds for both.

## 6. Design fixed for this phase

[Design](Design.md) §4 to §8 has the architecture. This chapter adds what
is needed to build it, and stage A corrects it.

### 6.1 The rig and the devices

- **Any OpenXR headset.** The rig's actions are bound to the Input
  System's general XR controller and to its left and right hand, never to
  one model. What a controller lacks is left unused.
- **One prefab**, `XR Rig`: head, two controllers, each with the Toolkit's
  near-and-far interactor and its poke interactor, in one interaction
  group. It uses the input actions of *Starter Assets*.
- **`XRSession`** (D16) says which of *Simulated* and *Headset* is running
  and starts and stops the second. It never starts one on its own.
- **`ScriptedDevices`**, in the simulation assembly: a headset and two
  controllers, with calls such as *move to this pose over this time*, *grip*,
  *trigger*, *point at*. Time advances by a fixed step per frame during a
  test, so that a run is the same each time.

### 6.2 Workspace

```mermaid
stateDiagram-v2
    [*] --> Perform
    Perform --> Edit: mode button, or the panel
    Edit --> Perform: mode button, or the panel
    state Edit {
        [*] --> Idle
        Idle --> Holding: grip on a handle or a movable
        Holding --> Idle: released, one step recorded
        Holding --> Idle: hand lost, one step recorded
    }
```

- The mode cannot change while something is held.
- A hand that is lost while holding leaves the object where it last was.
  That is a step like any other, so it can be undone.
- History: 50 steps, in memory, for the life of the scene. A step whose
  object is gone is passed over.

### 6.3 Movable objects

`Movable`, for one hand or two, keeps the grab's offset. Options: upright
(D8), an axis or a plane it stays on, and a distance or angle it snaps to
(off by default). It writes the transform and nothing else: it needs no
rigidbody, and where there is one that physics moves, the body is held
still for the time of the hold.

### 6.4 An instrument

- **`LayoutEditing`**, beside a `PitchedLayout`, makes it selectable and
  gives it its handles while it is selected in *Edit*.
- **Points.** One ball of 2 cm for each control point, answering within
  4 cm, with its line and its label. While it is held, its value is shown
  beside it, as in the Editor (`bend 70°`).
- **Objects.** Holding one calls `MoveSlot` (D10). The objects take the
  hold from a single interactable on the layout. Where a point and an
  object are both in reach, the point wins.
- **The grip**, a bar 12 cm long below the front edge, moves the whole.
- **How often.** The handle follows the hand in every frame. The layout is
  made again only when the point has moved by 0.5 mm, at most 30 times a
  second, and once at the release. S5 may change these two numbers.
- **On Unity's splines**, an instrument has the grip only, and its page
  says why.

### 6.5 The panel

An example, with a harp selected:

```text
┌──────────────────────────────────────────┐
│  [ Perform | Edit ]          Undo   Redo │
│  Raga Harp                    15 strings │
├──────────────────────────────────────────┤
│  Tuning    22 shruti                   > │
│  Scale     Raga Yaman (22)             > │
│  Root      ‹  C4  ›      Octave  ‹   ›   │
│  First step ‹ 0 ›        Count   ‹ 15 ›  │
│  A4        ‹ 440 Hz ›                    │
├──────────────────────────────────────────┤
│  Arrangement   Line, bend 70°            │
│  No problems                             │
└──────────────────────────────────────────┘
```

- *Tuning* and *Scale* open a list in place of the page, with families as
  headings and a way back. The list shows the size of each and marks the
  one in use. A choice is heard at the next touch, and the list stays
  open, so that several can be tried.
- A range given by two pitches in the Editor shows them, and *First step*
  and *Count* change it to a range by steps, saying so first.
- The last line gives the layout's own problems, in its own words.
- The grouping and the fit of a scale to a tuning are written in the
  instrument assembly, where a test covers them.

### 6.6 The scenes

In `Unity/Assets/Scenes/XRInteraction/Phase1`, made by a builder (menu
*Sonosthesia > XR Interaction > Phase 1 > Create All*):

| Scene | Shows |
| --- | --- |
| `1 Arrange Objects` | A table with primitives of several sizes, some free, one kept upright, one on a rail; two modes; undo. No sound |
| `2 Shape An Instrument` | Three instruments that can be played: an arc of bars, a ring and a grid. In *Edit* each is moved and reshaped |
| `3 Tune An Instrument` | A harp and a keyboard, and the panel. Selecting one or the other changes what the panel is about |

Each can be played with a headset, with the simulator's mouse and keys, or
by itself: a script moves the simulated controllers when nobody has done
anything for ten seconds. A sign in the scene lists the keys.

### 6.7 Tests

| Assembly | Covers |
| --- | --- |
| `Sonosthesia.XR.Tests.EditMode` | The mathematics of handles and movables, modes, selection, history. No Toolkit |
| `Sonosthesia.XR.Tests.PlayMode` | Holding, near and far, one hand and two; a hand lost; a press on the panel; all by simulated devices |
| `Sonosthesia.XR.Instrument.Tests` | Every point of the nine arrangements pulled and undone; the page against the library |
| `Sonosthesia.XRInteraction.SceneTests` | The three scenes, with captures from the head's camera |

## 7. Milestones

M0 details each one.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Run the tests of Control Channels, Virtual Instrument and `Testing`, and record what passes. Check the rows of §4 about this project. Correct this plan |
| M1 | A | Install the Toolkit and the samples of D3 (S1). The two packages, empty, with their rows in the dependency table |
| M2 | A | S2 to S5, and **the answer** (§5.3) |
| M3 | B | The core: workspace, history, the mathematics of handles and movables |
| M4 | B | The rig, the session, the scripted devices. The rig as touch actors, with its provider, on in *Perform* and off in *Edit* |
| M5 | B | Movable objects and selection, and scene 1. **Checkpoint 1a: stop** |
| M6 | C | An instrument's grip, points and objects, and scene 2 |
| M7 | D | The panel, its header, the contract of a page, the plain page |
| M8 | D | The instrument's page, and scene 3. **Checkpoint 1b: stop** |
| M9 | E | On the Windows machine: the tests of stage A, then the scenes on a Quest 2 or 3 over Quest Link, with the owner. The log says which headset was used. If the owner cannot do it then, this moves to the backlog and the phase closes without it |
| M10 | E | Measured: a pull on layouts of 32 and 128 objects; the panel at rest and while a list scrolls; a frame at rest, with its allocation |
| M11 | E | The close, by the root `AGENTS.md`, documentation rule 3 |

Stages A and B are of use without the others, if the phase is closed early.

## 8. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Nothing holds the start. O1 can be answered, and D1 to D18 confirmed or changed, at any time |
| M5 | **Checkpoint 1a.** Play `1 Arrange Objects` with mouse and keys. Grab, turn, use two hands, undo, change the mode. Is it clear what is selected, and what can be moved? |
| M8 | **Checkpoint 1b.** From `3 Tune An Instrument`: reshape the harp, choose another raga, play it, undo. Then `2 Shape An Instrument`. Which handle or control is missing, and what should the panel show next? |
| M9 | On the Quest, over Quest Link: are the handles within reach and large enough, does the hand's shake show, can the panel be read, does anything make you uneasy? |
| M11 | Judge the phase, and choose what comes next: the explorer, or hands that play |

## 9. Working method

- Work the milestones in order. Apart from the stops of rule 11, go on
  after a hand-over note.
- A hand-over note is written in §10 at the end of each stage: what exists,
  how to use it, what differs from this plan and why. At a checkpoint it
  says what to open and what to try.
- A spike's result is written down whether it helped or not.
- When this plan is wrong, correct it, and say so in the log.

## 10. Implementation log

Empty until the phase starts.
