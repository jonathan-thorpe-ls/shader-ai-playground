# XR Interaction - Backlog

The candidates for the section's work, highest priority first. When an
item is taken up it moves into a phase plan and leaves this file; when a
phase finishes, what it left open is added here.

Written on 2026-12-24, when the section was started again. **First item:
[Phase 1: Handles and Layouts](Phase1-HandlesAndLayouts.md)**, ready to
start. Sources: "Brief" is the owner's
([Done/Ideas.md](Done/Ideas.md)); "Phase 1" is its plan; "Design" is
[Design.md](Design.md); "Earlier page" is
[Done/Preliminary.md](Done/Preliminary.md); "VI" is Virtual Instrument's
[Backlog](../VirtualInstrument/Backlog.md).

## Contents

1. [Checks and decisions only the owner can make](#1-checks-and-decisions-only-the-owner-can-make)
2. [Defaults to confirm](#2-defaults-to-confirm)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [For other sections](#7-for-other-sections)

## 1. Checks and decisions only the owner can make

| From | Question |
| --- | --- |
| Phase 1, O1 | Does Phase 1's third stage wait for Virtual Instrument's Checkpoint 3b? It uses the handles that checkpoint is about. Until answered it does not wait |
| Design §11 | **May a scene ever change a route of the hub?** By the owner's rule for Link it changes nothing there. The brief asks for routings on the panel: to see them needs no decision, to change them does |
| Overview §4 | After Phase 1, the explorer or hands that play? And which section takes *hands and controllers in VR*, which Virtual Instrument postponed: that one, or this? The proposal: the rig, haptics and gestures here; mappings and responses there; the hand's pose and profiles in Control Channels |

## 2. Defaults to confirm

| What | Where |
| --- | --- |
| The eighteen defaults of Phase 1 | [Phase 1](Phase1-HandlesAndLayouts.md) §2.2. Those that shape later work most: two packages (D2), the buttons (D5), pulling one object reshapes the instrument (D10), one panel in the world and not on the hand (D12) |
| The architecture | [Design](Design.md) §4 to §10: two modes, a selection of the section's own, movable objects without the Toolkit's grab component, pages that each section can add |
| The earlier page set aside | [Done/Preliminary.md](Done/Preliminary.md). It planned hands as a source of Control Signals. Touch channels replace that; what else it held is in §4 to §6 |

## 3. P1: next

| Item | Note | From |
| --- | --- | --- |
| **Phase 1: Handles and Layouts** | [The plan](Phase1-HandlesAndLayouts.md) | Brief |
| **The explorer** (proposed as Phase 2) | Pages about the scene: its channels, their schemas, streams alive and values now; the operations between them; the hub, its peers and routes, delays and problems. And a page for any object: its components that take part, what it writes and where that goes. What exists: each channel's table and counters, `LinkHubDirectory` for the hub, and, in the Editor only, the channel hub's Inspector and the *Link* window, whose logic a page may need in a runtime assembly. A hub lists its channels and not who reads them, which *who listens to this* would need | Brief |

## 4. P2: soon

| Item | Note | From |
| --- | --- | --- |
| **Hands that play** (proposed as Phase 3) | The rig on a headset: contact profiles for fingertips and palms, thresholds of pinch and curl, the delay from a hand to its sound, haptics that answer a strike. The hand's pose (spread, tension, grasp) comes first, in Control Channels, as the owner asked on 2026-12-19 | Brief; VI §3, §4 |
| **The rest of an instrument's editing** | The size and shape of its objects (`ElementSizes` gives the handles as data), one object set apart from the others, a pitch changed on one object, the knots of Unity's splines, the choice of arrangement, presets | Phase 1 §1 |
| **Environments: creating, editing and saving them** | The owner, 2026-12-24: this "will come later". Objects made, copied and removed, an instrument from a preset among them, which needs a way to say what a scene offers; and what was changed kept in a file and read at the next start. An instrument's definition refers to materials and prefabs, which a file outside Unity cannot | Owner, 2026-12-24 |
| Writing text | Names, a pitch as typed. The headset's keyboard, or the Toolkit's sample of one | Design §3 |
| Hand modes and tools | A mallet or a bow in the hand; a hand that strikes, holds or plays a surface. To define with the owner: "the specs are unclear" | VI §4 |
| A first tutorial, `Tutorials/ArrangeAScene.md` | From an empty scene: a rig, a movable object, an instrument that can be edited, the panel | Root `AGENTS.md`, rule 9 |

## 5. P3: later

| Item | Note | From |
| --- | --- | --- |
| Gestures | A shape or a movement of the hand that acts: a pinch in the air, two hands that part. The R3 adapter of Control Channels is one way to write them | Earlier page §4 |
| Handles for other sections' objects | A surface pressed or pulled, an effect's emitter moved. Each through its own section's controls | Earlier page §5 |
| Moving through the scene | Teleporting or grabbing the world, for scenes larger than a room | Design §4 |
| A standalone headset | Android has no loader by rule, and sound there is unmeasured | [Control Channels](../ControlChannels/Design.md) §20.17 |
| Mixed reality: instruments on a real table | Needs a headset that sees the room | |

## 6. P4: ideas

| Item | Note | From |
| --- | --- | --- |
| Drawing a route in the air, from a channel to an instrument | It needs the decision about routes in §1 | Brief |
| A session of Live around the player | Link's own Phase 7 | [Link](../Link/Backlog.md) |
| Two people in one scene | | |
| Grab and push weights as attributes of geometry | | Earlier page §3; [Reactive Geometry](../ReactiveGeometry/Backlog.md) §6 |

## 7. For other sections

What this section finds that another lacks. It does not change their
packages. None of these is needed for Phase 1 to start.

| Section | Item | From |
| --- | --- | --- |
| Virtual Instrument | **A change of a layout allocates at least 120 KB**, already in its backlog (*Editing a layout in VR*). Phase 1 works round it by making a layout again at most 30 times a second, and measures what is left | Design §2 |
| Virtual Instrument | Whether a scale fits a tuning, and the families it is listed under, are worked out in an Editor assembly (`LibraryDropdown`). A panel at run time needs the same | Phase 1 §4 |
| Control Channels | `XRControllerPoseProvider` reads Unity's older XR devices, where controllers simulated by the Toolkit do not appear. Phase 1 writes a provider of its own; it could replace that one | Design §3 |
| Link, Sound | Their panels use `PanelRenderer`, which the Toolkit's source never mentions; it looks for a `UIDocument`. Phase 1's spike S4 finds out whether they answer to a ray | Design §3 |
| Control Signals, Sound | Their documents still say that hands arrive as a source of Control Signals ([Control Signals](../ControlSignals/Overview.md) §6, [Sound](../Sound/Design.md) §7.1 and §9.3). They now arrive through touch channels | Design §8 |
