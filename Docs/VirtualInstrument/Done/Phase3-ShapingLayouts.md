# Virtual Instrument - Phase 3: Shaping Layouts

The plan of the third phase of Virtual Instrument. Phase 2 made the
tools that create a pitched layout; this phase makes a layout pleasant
to shape. A layout follows every change of its properties at once, in
Edit Mode and in Play Mode. Its objects are sized and shaped with
handles in the Scene view. Its surfaces never flicker against each
other. And its objects can be laid out along a Bézier curve, or fitted
between two.

**Status: finished on 2026-12-26.** Started on 2026-12-23 at the owner's
request (O1). The owner passed Checkpoint 3a the same day and Checkpoint
3b on 2026-12-26 ("The splines work as expected, finish the phase"). O2
and O4 were not answered: their defaults, and those of §2.2, were taken
as written and are not confirmed ([Backlog](../Backlog.md) §2). The
summary is at the top of §9.

**The number.** Phase 3 is the next free number. Hands and controllers
in VR, postponed by the owner on 2026-12-19, still has none.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](../Design.md) §13 (pitched layouts as built, with their
  measurements) and §11.4 (the decisions taken while building them).
- [Backlog.md](../Backlog.md) §1 and §2: Checkpoint 2b and the defaults of
  Phase 2 are still the owner's to check.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md) (one Editor, the Unity CLI).
- The code this phase changes, all in
  `Unity/Packages/com.sonosthesia.instrument`: `Runtime/Layout`
  (`LayoutDefinition`, `Arrangements`, `LayoutSolver`, `PitchedLayout`,
  `ElementBuilder`) and `Editor/Layout` (`PitchedLayoutSceneView`,
  `EditorElementFactory`, `PitchedLayoutEditor`).

## Contents

1. [What phase 3 delivers](#1-what-phase-3-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 3 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline and the spikes | M0, M1 |
| B | A layout that follows its properties, in Edit Mode and Play Mode | M2 |
| C | Handles: the arrangement's in plain sight, and the size and shape of the objects | M3, M4 |
| D | No z-fighting. The first checkpoint | M5 |
| E | The two Bézier arrangements, their handles, presets and scenes. The second checkpoint | M6 to M9 |
| F | The measurements and the close | M10, M11 |

**Done when:**

1. Changing any property of a layout, by the Inspector, a handle, undo
   or a paste, makes its objects follow without another click, in Edit
   Mode and in Play Mode. A test changes every property in turn (M2).
2. Opening a scene saved before this phase leaves it clean (M2).
3. With a layout selected, the handles that shape its arrangement are
   visible without choosing a tool (M3).
4. The size of the objects is set by dragging their faces, and their
   shape chosen in the Scene view, for all the objects of a template
   or for one (M4).
5. No layout the tools can make has two faces that fight, or the
   layout says which and why. The shipped keyboard, which has 20
   fighting pairs today, has none (M5).
6. Objects are laid out along one Bézier curve, evenly along its
   length or by interval (M6).
7. Objects are laid out between two Bézier curves, each with one end
   attached to each curve and its length scaled to fit (M7).
8. Both are shaped by handles, ship as presets, and have a scene that
   passes its tests (M8, M9).
9. The owner has tried the tools at the two checkpoints, and what the
   owner said is acted on or in the backlog.

**Not in phase 3**, and not to be started: editing in VR and the
allocation of a rebuild that it needs first; objects that bend along a
curve or taper between two; fighting between a layout and the rest of the
scene; new contact fields; any change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-23

From the request for this plan, and the notes in
[Docs/General/Next.md](../../General/Next.md) ("need gizmo handles to set
arc curve, size", "Add auto update in inspector at runtime", "Watch for
z fight in layout"):

| Question | Decision |
| --- | --- |
| Updating | The layout updates by itself when properties change, in Edit Mode as well |
| Handles | Scene view handles change the shape and size of the objects |
| Z-fighting | None in an automatic layout. The case to watch: objects of the same scale, offset along their flat surface |
| One curve | An arrangement that lays the objects out along a single Bézier curve |
| Two curves | An arrangement that lays out and scales the objects to fit between two Bézier curves, each object with an attach point for one of its extremities on each curve |

### 2.2 The planner's defaults, to be confirmed

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | When a layout updates | Always, with no switch: in the next Editor update after a change, in Edit Mode and Play Mode. A switch is added only if spike S1 finds a drag too slow to follow | §5.1 |
| D2 | What counts as a change | The part of the definition in use, and the assets it names (prefabs, materials, the library), compared by reference | §5.1 |
| D3 | Layouts saved before this phase | They open clean and unchanged. They take the new rules at their next change, or by a *Rebuild* button | §5.1 |
| D4 | A change made by a script | Through `PitchedLayout.Change`, as now. The layout gets no `Update` that watches for others | §5.1 |
| D5 | Changes made in Play Mode | Not kept when it stops, as in the rest of Unity. The window's *Save The Selected Layout As A Preset…* keeps one | §5.1 |
| D6 | Where the arrangement's handles show | Whenever a layout is selected, whichever tool is active. A switch in the overlay hides them | §5.2 |
| D7 | What "shape and size of the objects" means | Size: width, height and length, by dragging faces. Shape: the template's primitive (cube, cylinder, sphere, capsule), chosen in the overlay (O2) | §5.3 |
| D8 | What a size handle changes | All the objects of the template. The overlay's *This One Only* writes an override on the selected object instead | §5.3 |
| D9 | How fighting is removed | Each object that fights is made smaller by a fraction of a millimetre on every side, about its own centre. Nothing is moved | §5.4 |
| D10 | Overlapping objects | Allowed. The Inspector says how many pairs overlap, since one finger would then play two notes. A keyboard's rows, which overlap by design, are not counted | §5.4 |
| D11 | What a curve is | One cubic Bézier: two ends and two tangent handles. Evaluated by this package's own code, with no new dependency (O3). **Extended by the owner on 2026-12-24**: this is kept, and a curve can also be a spline of Unity's Splines package | §5.5, §5.10 |
| D12 | Spacing on a curve | By distance along the curve, not by its parameter. Even, or by interval, as the line has | §5.5 |
| D13 | How objects turn on one curve | They follow the curve's direction and stay as upright as it allows. A setting keeps them level | §5.5 |
| D14 | The two curves' attach points | The centres of the object's two end faces. A margin, 0 by default, holds them back from the curves | §5.6 |
| D15 | What is scaled between two curves | The length only. The width stays the template's; a setting, *Fill*, takes it from the room between neighbours (O4) | §5.6 |
| D16 | The names | *Curve* and *Two Curves*, added after *Free* in the list of arrangements | §5.5 |
| D17 | Presets and scenes | Two presets and two scenes | §5.7 |
| D18 | Checkpoints | Two: at M5 (updating, handles, no fighting) and at M9 (the curves) | §7 |

### 2.3 Considered and not taken

| Subject | Taken | Not taken, and why |
| --- | --- | --- |
| Removing fighting | A small inset (D9) | **Lifting** neighbours by a small step: it parts tops and bottoms only. Bars of one length in a row also share the planes of their ends, which a lift leaves fighting (§5.4). **A depth offset in the material**: it would need a material per layer, and does nothing for a prefab's own materials. **Forbidding overlaps**: a fan of long bars overlaps at its narrow end, and the owner may want it |
| Seeing changes in Play Mode | `OnValidate`, as in Edit Mode | An `Update` that compares the definition: a cost in every frame, against rule 5 |
| The curve's code | The package's own (D11) | Unity's Splines package: not installed, a dependency for a few lines of mathematics, and the layout's data would be a scene object instead of plain JSON |
| One curve and two | Two arrangements | One arrangement with an optional second curve: turning it on would change what width, length and turn mean |

### 2.4 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | May the phase start | Answered on 2026-12-23: the owner asked for it to be implemented |
| O2 | **What "shape" means (D7).** The primitive and its proportions, or also something finer: rounded edges, a taper, a mesh of the owner's | The primitive and its proportions. A mesh is already possible through a prefab template |
| O3 | **Is one cubic segment enough (D11)?** It draws an arc, an S or a loop, and not a longer wave | Answered by §5.10: the layout's own curves stay at one segment, and a longer one is a Unity spline |
| O4 | **Width between two curves (D15).** Keep the template's, or fill the space by default | The template's. *Fill* is one choice away |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.instrument`, this
   section's folders under `Unity/Assets` (`Scenes/VirtualInstrument`,
   `Editor/VirtualInstrument`, `Tests/VirtualInstrument`),
   `Docs/VirtualInstrument`, and the lines about this section in the
   two `AGENTS.md` files. What another section lacks goes to
   [Backlog](../Backlog.md) §8.
2. **The tools do not change a scene the user did not change.**
   Opening a scene, selecting a layout and reloading scripts leave it
   clean, also for a scene saved by Phase 2.
3. **One gesture, one undo step.** A whole drag is one step.
4. **No layout logic in an Editor assembly.** Curves, the inset and
   what each handle changes are in `Sonosthesia.Instrument.Layout`, as
   data a VR tool can use later. The Editor only draws and drags.
5. **A layout that does not change costs nothing in a frame.** No
   `Update` on the layout or its elements.
6. **The solver stays pure and deterministic.** One definition gives
   the same slots, in Edit Mode, Play Mode and a player.
7. **Identifiers stay stable** (Design §13.3). On both curves a slot's
   identifier is its step.
8. **Saved values keep their meaning.** New values of an enum go at its
   end. A definition or preset without the new fields reads as it did.
9. **Look at the captures** of the Scene view and of the scenes, and
   not only at test results.
10. **One Editor.** Share the one that is open. Work on `dev`; commit
    only when asked.
11. **Documents with the work**: `Design.md` and `Demos.md` are updated
    when a stage is built.
12. **Stop at the two checkpoints** and wait for the owner.

## 4. Environment and starting point

What the code does today. Rows marked *read* come from reading it on
2026-12-23, and M0 checks them. Rows marked *run* were also checked
that day, in memory and with no scene changed.

| Subject | State | How known |
| --- | --- | --- |
| Edit Mode | A field changed in the Inspector makes the layout again in the next Editor update, in the field's undo step. A Phase 2 test covers one field, the range's count | read |
| Play Mode | A field changed in the Inspector does nothing: `PitchedLayout.OnValidate` returns at once while playing. The Editor's hook already knows how to rebuild in Play Mode, and is never asked | read |
| A template's material or prefab | Swapping one for another is not seen, in either mode. The hash that detects changes leaves out asset identifiers, because they change between sessions. Two definitions with different materials gave the same hash | run |
| The library, or a tuning or scale file imported again | Not seen: the hash holds their names only | read |
| Adding a field to the definition | Changes the hash of every saved layout, so each scene with a layout would be rebuilt, and marked changed, when it is opened. This phase adds fields: see §5.1 | read |
| Handles | The arc's bend, the ends of a line and the other control points have handles, but only while the *Pitched Layout* tool is chosen in the toolbar. No handle changes an object's size, except the keyboard's key width | read |
| Size | Comes from the template, except on a keyboard (`keySize`) and on the axis that *Size By Pitch* sets | read |
| Cost | Moving a layout of 128 objects to another arrangement took 182 ms with the Editor's undo and 5 ms without; a change of pitches only, 1 ms (Design §13.7). *Corrected at M1*: those objects were made and destroyed, since a dome and a grid have other identifiers; moving 128 takes about 1 ms (§9.2) | Phase 2 M13 |
| `LayoutPlayer` (the demo scenes) | Starts its run again at every rebuild. With updates in Play Mode, a drag would keep it at its first note | read |
| Tests | `Instrument.Pitch` 90, `Instrument.Layout` 57, `Instrument` 37, `VirtualInstrument.SceneTests` 43 (`Unity/AGENTS.md`, 2026-12-23) | not run again |

**Fighting pairs today.** The eight presets but the drum kit, and some
tighter layouts, were tested as boxes for faces that lie in one plane,
face the same way and overlap (*run*, outside Unity; nothing was
rendered):

| Layout | Fighting pairs | Which faces |
| --- | --- | --- |
| Keyboard preset (25 keys) | 20 | The far ends: each upper key ends flush with the two lower keys it overlaps |
| Marimba, harp, handpan, grid, spiral, dome presets | 0 | |
| 15 equal bars 50 mm wide, 40 mm apart | 14 | Tops, bottoms and both ends |
| 15 equal bars 0.32 m long on an arc of 120° | 14 | Tops and bottoms |
| A ring of 9 pads 80 mm wide, radius 80 mm | 18 | Tops and bottoms |
| 15 bars fanned between a short and a long curve | 33 | Tops and bottoms |

## 5. Design fixed for this phase

All of this chapter is **not built**. M0 corrects it against the code,
and each milestone moves what it built into [Design](../Design.md) §13.

### 5.1 A layout that follows its properties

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

- **Play Mode.** `OnValidate` asks for a rebuild in both modes. An
  object that is being touched is moved or resized, never made again,
  unless its template's shape or contact changed. Its new pitch is heard
  at the next contact.
- **What is compared (D2).** The hash covers the shared settings and
  the block of the arrangement in use. Beside it the layout keeps
  references to the prefabs, materials and library it was last made
  from, and compares them by reference. An element also remembers its
  prefab by reference, where today it remembers the prefab's name.
- **Old scenes (D3).** The layout saves the version of the rule its hash
  was made with. A layout with an older version takes the new hash in
  memory, records nothing, and stays as it was made. This lands
  **before** any field is added to the definition.
- **An imported tuning, scale or library** asks for a rebuild of the
  layouts that use it in the open scenes. A closed scene is not
  touched: when it is opened, the Inspector says that its objects are
  behind the library, with a *Rebuild* button.
- **Many changes, one rebuild.** Requests are gathered per layout, so a
  slider dragged across ten values between two Editor updates rebuilds
  once.
- **A slow drag.** If S1 finds that undo makes a drag stutter, the
  objects follow the drag through the factory that records nothing. On
  release the definition is put back to its state at the press and the
  whole change is applied once through `Change`, as one undo step.
- **`LayoutPlayer`** starts its run again only when the objects or
  their order changed, and otherwise follows the moved ones.

### 5.2 The arrangement's handles in plain sight

The control points are drawn whenever a layout is selected (D6). Today
each point that moves freely carries a full three-axis gizmo, which
would crowd the view:

- A free point is a dot that drags in the plane of the layout. The one
  last clicked shows the three axes.
- A point tied to an axis stays a sphere that slides, with its line
  drawn: the bend of an arc, a radius, a cap.
- A tangent handle is joined to its end of the curve by a line.
- Unity's own Move gizmo still moves the whole layout. Where a control
  point falls on the layout's origin, it is drawn beside it.
- While dragging, the value is shown beside the handle (`bend 70°`,
  `width 24 mm`).

The *Pitched Layout* tool stays, for those who want the handles without
Unity's gizmo.

### 5.3 The size and shape of the objects

**Handles.** With a layout selected, one object shows a handle at the
centre of each face of its box: the object last clicked, or the one in
the middle of the range. With an element selected, it is that element.
A face dragged changes the size on both sides, because the arrangement
decides the centre.

What a drag writes:

| Case | Written |
| --- | --- |
| Most arrangements | The template's `size` |
| Keyboard, lower key | `keySize` |
| Keyboard, upper key | Width and length: `upperScale`. Height: `keySize` |
| The axis set by *Size By Pitch* | `lengthAtLowest`, so that the dragged object gets the dragged length and the others keep their law. At its least or greatest, the handle stops and says so |
| Between two curves, the length | No handle: the curves decide it |
| *This One Only* (D8) | The size override of that slot |

**The handles are data (rule 4).** Beside `Arrangements.ControlPoints`,
the runtime gives the size points of a slot, and applies one moved. The
Editor draws them; a VR tool can draw the same.

**Shape.** The overlay gains a row: *Cube*, *Cylinder*, *Sphere*,
*Capsule*, and *All / This One Only*. A change of shape makes the
objects again. *This One Only* gives the slot a template of its own,
copied from the one it had, through the template override that exists.
A prefab template has no shape row.

**Sizes that the contact can follow.** Unity scales a sphere collider
by its largest side, and a capsule's radius by the larger of its two.
A flattened sphere would then be touched far from what is drawn, as a
flat cylinder was in Phase 2 (Design §11.4). So a sphere has one handle
size, its diameter, and a capsule two, its diameter and its length. A
template typed with other values in the Inspector gets a problem line.
Cylinders already have a collider of their mesh.

### 5.4 No fighting

**What fights.** Two faces that lie in one plane, face the same way and
overlap. Faces that touch back to back do not: each is hidden by the
other object. The owner's case, equal objects offset along their flat
surface, is the commonest: their tops share a plane, and in a straight
row so do their ends.

**The remedy.** After sizes and overrides, a last pass of the solver:

1. Find the pairs that fight, among objects whose bounds meet.
2. Give each object a **layer**, a small whole number: the lowest that
   none of its fighting neighbours has. Slots are taken in the order of
   their identifiers, so the result is always the same.
3. An object of layer *k* is made smaller by *k* insets on every side,
   about its centre. Every pair of its faces that fought is now one
   inset apart, tops and ends alike.
4. Check again, for faces that the change itself brought together, a
   bounded number of rounds.

Tried on the layouts of §4 with an inset of 0.25 mm, this left no
fighting pair. It took one layer on the keyboard, the spaced bars and
the arc, three on the fan, and four on 15 bars 50 mm wide only 10 mm
apart. That was arithmetic on boxes; S2 looks at rendered images and
sets the inset.

- The slot keeps its true size beside its inset. The handles, the
  Inspector and the overrides show the true size.
- An object is never inset by more than a tenth of its thinnest side. A
  layout so dense that this is not enough keeps the pairs left over, and
  a problem names them.
- An object pinned or sized by hand takes part like any other: its
  place does not change, and a fraction of a millimetre is not seen.
- Cylinders are treated as boxes, which may inset one needlessly and
  never misses one. A prefab is judged by its slot's box, which may
  miss faces inside it.
- Overlaps found on the way give the Inspector's note (D10).

The keyboard needs nothing of its own: the pass finds its far ends.

### 5.5 One curve

`ArrangementKind.Curve`, with its block of parameters:

| Parameter | Meaning |
| --- | --- |
| `start`, `end` | The ends, in the layout's frame |
| `startHandle`, `endHandle` | The tangent handles, kept as offsets from their ends, so that moving an end takes its handle along |
| `spacing` | Even, or by interval |
| `turn` | *Follow* or *Level* |
| `roll` | Degrees about the curve's direction, for all the objects |

- **Places.** The first object is centred on the start and the last on
  the end, as on a line. Places are distances along the curve, read
  from a table of its length, so objects do not bunch where the curve's
  parameter runs slowly. *Order* and *Size By Pitch* apply.
- **Frames.** An element's x follows the curve and its y is up. *Follow*
  carries the up direction along the curve with the least turning, so
  it does not flip where the curve climbs steeply or bends back.
  *Level* turns about the vertical only, as the line does.
- **When it degenerates.** A handle of no length, ends that coincide, or
  a cusp never gives an invalid pose: the direction is taken from the
  nearest place that has one. A curve of no length is a problem.
- **Handles.** Four points: two ends, two tangent handles.

### 5.6 Two curves

`ArrangementKind.TwoCurves`: two curves, *a* and *b*, each as in §5.5.

```mermaid
flowchart LR
    T["Place t, from 0 to 1"] --> A["Point on curve a,<br/>t of its length"]
    T --> B["Point on curve b,<br/>t of its length"]
    A --> S["Span from a to b"]
    B --> S
    S --> P["Centre: the middle of the span"]
    S --> L["Length: the span less<br/>the two margins"]
    S --> R["Turn: long axis on the span,<br/>up from the curves' direction"]
```

| Parameter | Meaning |
| --- | --- |
| `a`, `b` | The two curves |
| `spacing` | Even or by interval, the same places on both |
| `longAxis` | The element's axis that runs from *a* to *b*: Z for a bar, Y for a string |
| `marginA`, `marginB` | How far each end stays back from its curve. Below 0, the object reaches past it |
| `width` | *Template*, or *Fill* |
| `fillGap` | With *Fill*, the part of the room between neighbours left empty, 0.1 by default |
| `roll` | Degrees about the span |

- **Attach points.** With no margin, the centre of one end face is on
  curve *a* and that of the other is on curve *b*. This is tested to a
  tenth of a millimetre.
- **Up** is at right angles to the span and as near as possible to the
  normal of the surface between the curves. It is carried from one
  object to the next, so that neighbours never face opposite ways.
- ***Fill*** takes the room at the narrower end, since a primitive does
  not taper. With curves of unequal length, gaps then open at the wide
  end.
- ***Size By Pitch*** on the long axis is set aside, with a problem: the
  curves decide the length. On another axis it applies.
- **Problems, with a repair.** Curves drawn in opposite directions give
  spans that cross: a problem offers *Reverse Curve B*. A span shorter
  than 5 mm is held at 5 mm and named.
- **Handles.** The four points of each curve, and one at each curve's
  middle that moves the whole curve, which sets the distance between
  the two in one drag. The curves are drawn in two colours.
- **Overlap.** Objects between curves that converge can overlap at the
  narrow end. §5.4 keeps them from fighting, and the Inspector says how
  many overlap.

### 5.7 Presets and scenes

| Preset | Is |
| --- | --- |
| `curved-bars`, *Bars on a curve* | Fifteen struck bars of C major along an S, sized by pitch |
| `curved-harp`, *Harp between two curves* | Fifteen touched strings, upright, between a level curve and a rising one. The curves decide the lengths; the pitch is the scale's as always |

Scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase3`, made by a
builder (*Sonosthesia > Virtual Instrument > Phase 3 > Create All*),
played through the gesture map and voices of Phase 1:

| Scene | Shows |
| --- | --- |
| `1 Bars On A Curve` | The first preset under falling mallets. Keys change the curve, the size and the shape of the bars while the scene plays |
| `2 Between Two Curves` | The second preset, swept by a plectrum, and a fan of flat bars that overlap at their narrow end: where fighting would show |

The four scenes of Phase 2 are built again by their builder once the
pass of §5.4 is in, and their tests run and captures looked at.

### 5.8 Tests

| Subject | Tests |
| --- | --- |
| Following | **Every serialised property of the definition is changed in turn**, found by walking them and not from a list, in Edit Mode: the objects match the solver after it, and one undo puts them back. A property that is not in use is named as such. A sample in Play Mode, with no object leaked. A material, a prefab and a tuning file swapped |
| Clean scenes | A scene saved by Phase 2, kept as a fixture, opened, selected and reloaded: clean |
| Handles | Each control point and size point applied, for every arrangement: the value it stands for is what it gives back. A drag is one undo step. *This One Only* leaves the others alone |
| Fighting | A checker of its own, written apart from the pass, over every preset, the layouts of §4, and a sweep of spacings, bends and counts: none left, or a problem that says so. Two solves give the same layers. No inset where nothing fights |
| Curves | A straight curve gives the line's places. Equal distances along a bent one. No invalid pose for the degenerate cases. Attach points on both curves. Up never flips between neighbours. A wider range keeps its identifiers |
| Scenes | As in Phase 2: stepped on a manual clock, ten seconds in Play Mode, and captures of the game view and the Scene view |

### 5.9 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Does a drag that moves every object of a layout of 32, and of 128, follow the mouse with undo recorded (under 33 ms a step)? | The slow drag of §5.1. If that is still too slow at 128, a switch on the layout (D1) |
| S2 | What is the smallest inset that shows no flicker in the Scene view and Game view, from 0.3 m to 5 m, at the near planes the scenes use? Start at 0.25 mm | Make it a setting of the layout, and say from how far it holds |
| S3 | Can the control points be drawn and dragged with Unity's Move tool active, neither stealing the other's click? | The handles come with the *Pitched Layout* tool, which a layout then activates when it is selected |
| S4 | Does a Phase 2 scene stay clean through the change of hash (D3)? | Stop and find another way before any field is added |

### 5.10 On Unity's splines (added on 2026-12-24)

At Checkpoint 3b the owner asked for two curves drawn with Unity's own
tool, the layout's own curves kept: "That's nice, keep it. But I was
thinking two bezier curves using unity's bezier curves tool". Taken as
the Splines package (`com.unity.splines`), whose splines are chains of
cubic Bézier segments.

- A component beside the layout, *Layout Splines*, names a spline for
  curve *a* and one for curve *b*. It is in an assembly of its own,
  compiled only with the package.
- The definition keeps a copy of the segments, so the solver, the
  presets and a player need no spline.
- The layout follows its splines in Edit Mode and Play Mode. Undoing a
  change of a spline is one step.
- An object pulled with Unity's Move tool pulls its splines.
- Splines already drawn and selected become a layout from a menu, and a
  layout's own curves become splines by a button.

## 6. Milestones

M0 details each one.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Run this section's test assemblies and record what passes. Check §4's *read* rows in the Editor, and ask the owner for any property that did not update for them in Edit Mode. Correct this plan |
| M1 | A | The four spikes, each result written in [Design](../Design.md) §13 |
| M2 | B | §5.1: old scenes first, then what is compared, Play Mode, imports, one rebuild for many changes, `LayoutPlayer`. The test of every property |
| M3 | C | §5.2: the arrangement's handles in plain sight, for the seven arrangements |
| M4 | C | §5.3: the size handles, the shape row, *This One Only*, the sphere and the capsule |
| M5 | D | §5.4: the pass, its checker, the overlap note; the Phase 2 scenes built again. **Hand-over note. Checkpoint 3a: stop** |
| M6 | E | §5.5: the curve's mathematics and *Curve*, with its handles and Inspector block |
| M7 | E | §5.6: *Two Curves*, with its handles, problems and repair |
| M8 | E | The two presets, written as assets and listed by the window |
| M9 | E | The two scenes, their builder and tests, [Demos](../Demos.md). **Checkpoint 3b: stop** |
| M10 | F | Measured, with no budget: a solve and a rebuild of 128 objects with the pass and without, on both curves; a drag at 32 and 128; compared with Design §13.7 |
| M11 | F | The close, by the root `AGENTS.md`, documentation rule 3: this plan to `Done/`, the four documents and the two `AGENTS.md` brought up to date |

Stages B, C and D stand on their own: if the phase is closed early,
what they built is complete without the curves.

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start (O1). Say what "shape" means (O2), whether one cubic is enough (O3), and which width is the default between two curves (O4). Confirm or change D1 to D18 |
| M5 | **Checkpoint 3a.** In `1 Keyboard` and `2 Raga Harp`: change any property, in Edit Mode and while playing, and see it followed. Drag the harp's bend, a string's thickness, a key's length; change a shape. Pack a row of bars until they overlap, and move the view around them. Say which handle is missing or in the way, and whether anything flickers |
| M9 | **Checkpoint 3b.** From an empty scene, make a harp between two curves by hand, then bars along one. Play the two scenes and listen. Say whether the attach points are where they were meant to be, and whether *Fill* should be the default |
| M11 | Judge the phase: can an instrument now be shaped by eye, and is the next step the hand in VR |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note.
- A hand-over note is written in §9 at M5 and at the close: what
  exists, how to use it, what differs from this plan and why.
- At a checkpoint, write in §9 what the owner is asked to open and try,
  with the scene's path.
- Each spike's result is written down whether it helped or not.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

**Summary.** Built from 2026-12-23 to 26, on the Mac in the shared
windowed Editor, through both checkpoints:

- A layout follows every change of its properties, in Edit Mode and Play
  Mode, in one undo step. A scene saved before stays as it was.
- The handles of an arrangement show whenever a layout is selected. Its
  objects are sized by dragging a face and shaped from the overlay, all
  or one. Unity's Move tool on an object moves the arrangement.
- No two faces flicker, or a problem names the objects.
- Two arrangements, *Curve* and *Two Curves*, on the layout's own Bézier
  curves or, at the owner's request, on splines drawn with Unity's tool.
  Two presets and three scenes.
- Measured (M10): 128 objects on curves are solved in 0.6 ms and moved
  in 1.3 ms with the run-time factory; packed so that each overlaps a
  dozen others, either takes about 10 ms at most. The Inspector no longer solves
  a dragged layout again.

Left open, all in [Backlog](../Backlog.md): the owner's judgement of the
phase, O2, O4 and the defaults (§1, §2); the keys, the mouse and the
overlay's buttons, which no test presses; the cost of a packed layout,
and what a change allocates, for editing in VR; the costs in a player
build (§5). Nothing was found for another section.

What was built is described in [Design](../Design.md) §13.8 to §13.15.
Here: what was run, what differed from the plan, and why.

### 9.1 M0 (2026-12-23)

Before any change, on the Mac in the shared windowed Editor:
`Instrument.Layout` 57, `Instrument.Pitch` 90, `Instrument` 37,
`Testing` 126 and `VirtualInstrument.SceneTests` 43 passed. The *read*
rows of §4 agree with the code; they were read again, not tried in the
Editor. The owner has not been asked yet which property did not update
in Edit Mode: it is part of the checkpoint.

Three layouts (a keyboard, a marimba with a material, a ring of
prefabs with a pitch typed) were saved by Phase 2's code before it
changed, as the fixture of S4.

### 9.2 M1: the spikes (2026-12-23)

| # | Result |
| --- | --- |
| S1 | Yes: 0.6 ms a step for 32 objects and 1.2 ms for 128, the worst 1.4; with the pass of M5, 0.9 and 6.3 ms, the worst 6.7. The slow drag of §5.1 and the switch of D1 are not built |
| S2 | No flicker from 0.01 mm up. 0.25 mm is kept, for a coarser depth buffer |
| S3 | Yes, when dot and arm are apart. Where they cross, see §9.4 |
| S4 | Yes (tested with M2, on the fixture, and on the four Phase 2 scenes before they were built again) |

### 9.3 M2: following (2026-12-23)

As §5.1, less the slow drag. Three things were found on the way:

- A material taken away from a template left its objects with it. They
  now get their primitive's own.
- An object made from a prefab and no longer wanted was switched off
  and kept, because the factory took it for a part of a prefab. It is
  removed.
- The test of every property walks the definition, alters each in
  turn, and compares the objects with a layout made afresh, for each
  of the seven arrangements.

### 9.4 M3 and M4: the handles (2026-12-23)

As §5.2 and §5.3, tested by dragging every point of every arrangement
with a mouse's events in the Scene view, beside Unity's Move gizmo.
Those drags found what reading had not:

- a dot crossed by an arm of the gizmo lost the press to it, and the
  whole layout moved;
- the second point dragged lost its drag, because the axes moved to it
  at the press;
- the spiral's *rise* and *growth* were in one place at no rise.

Differences from the plan:

- Beside the gizmo, only the faces away from its arms show a handle.
- When a point of the arrangement lies on the middle object, the next
  one shows the size handles.
- A slot with a template of its own is always sized by its override,
  since that template gives it its shape and not its size.
- The panels over the Scene view take the presses on what is under
  them, as they do for Unity's own gizmos.

### 9.5 M5: no flicker (2026-12-23)

As §5.4, with one difference: there are no rounds. The pass compares
faces that are up to a few layers apart as well as those in one plane,
so the layer it chooses already takes account of the faces it would
bring together. The counts of fighting pairs differ from §4's for the
ring (12, not 18) and the fan (27, not 33, and not the same fan); the
keyboard's 20 and the two rows of bars' 14 are as written.

The four Phase 2 scenes were built again by their builder.

Tests after M5, in the same Editor: `Instrument.Layout` 154 passed (138 before
the change of §9.6), with the three explicit spikes; `Instrument.Pitch` 90; `Instrument` 37;
`Testing` 126; `VirtualInstrument.SceneTests` 46. The captures of the
handles in the Scene view were looked at. They do not show Unity's own
gizmo, which is drawn after them, nor the overlay's panel: how the two
sit together was checked by drags, not by eye. The overlay's buttons
call the code that is tested, and were not themselves pressed.

### 9.6 Hand-over, and Checkpoint 3a

**The owner's first answer** (2026-12-23): "the scaling is good", but
moving an end or the middle of the arc moved one object alone and broke
the arc. The handles did move the whole arc; the owner had clicked a
string and pulled it with Unity's Move tool, and had pinned the two
ends with *Pin Pitched Element*. The handles were hidden while a string
was selected, so nothing showed the other way. Changed the same day:
Unity's Move tool on an object moves the arrangement, for each kind
where a parameter follows from it, and the arrangement's points stay in
sight ([Design](../Design.md) §13.9). This was not in §5.2, whose "Unity's
own Move gizmo still moves the whole layout" speaks of the layout
selected.

**Passed** the same day: "The arc moves as expected now, go on to the
curves". O2 to O4 were not answered with it.

**What exists.** A layout follows any change, in Edit Mode and while
playing. Its handles show whenever it is selected. Its objects are
sized by dragging a face and shaped from the overlay. Faces do not
flicker, and the Inspector counts the objects that overlap. The curves
(M6 to M11) were not begun then.

**To open and try**, in `Unity/Assets/Scenes/VirtualInstrument/Phase2`:

1. `2 Raga Harp`: select a harp. Drag the ball named *bend*, then the
   dots *start* and *end*. Click a string and move it with Unity's Move
   tool: an end string takes its end of the arc along, another bends
   it. Drag an orange dot beside a string to make
   the strings thicker, and the one at a string's end to make them
   longer.
2. In the overlay *Pitched Layout*, choose another shape. Turn on
   *This One Only*, select one string, and give it a size and a shape
   of its own. Undo each.
3. `1 Keyboard`: drag the front face of a white key, then of a black
   one. Change any field in the Inspector: the scale, the gap, a
   colour, the material of the template.
4. Press Play in either scene and change the same things while it
   plays. They are lost when it stops.
5. `3 Kit And Bars`: select the marimba and bring its two ends together
   until the bars overlap. Move the view around them and look for
   flicker. The Inspector says how many overlap.

**To say.** Which handle is missing or in the way. Whether anything
flickers. Whether a property still does not update in Edit Mode (which
one?). And the answers to O2 to O4 (§2.4), since O3 and O4 shape the
curves that come next.

### 9.7 M6: one curve (2026-12-24)

As §5.5. What the plan left open, and was decided:

- *Follow* carries the up along the curve, which leaves one angle free
  for the whole curve. It is the one that brings all the ups together
  nearest to upright, and not that of the first object: a curve that
  starts straight up would have had no good first.
- What §9.6 taught is applied to the curves: Unity's Move tool on an
  object bends the curve. The first version, tried on every object,
  folded the curve to follow a pull along it; only the part of a pull
  across the curve counts now.
- The dots of a curve that stands are dragged in its upright plane.

### 9.8 M7: two curves (2026-12-24)

As §5.6. Differences and additions:

- Two curves count as opposed by the lengths of the spans, not by their
  directions alone: two arcs bent round a player passed that first test
  when drawn in opposite directions.
- With *Fill*, the width handle writes the gap; the plan gave it nothing
  to write. *Size By Pitch* on the width takes the place of *Fill*, and
  a problem says so.
- An object with a size of its own keeps the curves' length.
- The labels of the notes are at the middle of the objects, since the
  front ends of a fan come together.

### 9.9 M8 and M9: presets and scenes (2026-12-24)

As §5.7. *Write Presets* also wrote the eight older presets again, which
gained the two new blocks at their defaults and changed in nothing else.
The bars of the preset are narrower and shorter than a marimba's
(40 mm, and 240 mm at the lowest), or they would meet in the bends of
the S. The harp's upper curve rises towards the low strings, which are
then the long ones. `LayoutDropper` finds its bars again when a change of
shape makes them anew.

The builder left the scene marked as changed just after it was saved,
because undo records were closed after the save. The Phase 3 builder
closes them first. The Phase 2 builder was not looked at for it.

**Tests**, in the running Editor on the Mac: `Instrument.Layout` 402
passed (`CurveTests` 222 of them), `Instrument.Pitch` 90, `Instrument`
37, `Testing` 126, `VirtualInstrument.SceneTests` 52. The captures of the
two scenes, in the Game view and the Scene view, were looked at.

**Not checked**: the overlay's buttons and the scenes' keys are not
pressed by a test; the sound of the two scenes is for the owner to
judge; the costs are M10's.

### 9.10 Hand-over, and Checkpoint 3b

**What exists.** Two arrangements at the end of the list, *Curve* and
*Two Curves*, with their handles, problems and presets, and two scenes.

**To open and try:**

1. In an empty scene: *Sonosthesia > Virtual Instrument > Pitched
   Layouts > Window*, *Presets*, *Harp between two curves*, *Make In The
   Open Scene*. Drag the dot *curve b*, then the ends and the handles.
   Click a string and pull it with Unity's Move tool.
2. The same by hand: an empty object with the component *Pitched
   Layout*. Its *Library* is empty, which leaves the 12 equal steps:
   choose the asset `PitchLibrary` for the scales. Under *Elements*,
   press *string*, and write `string` in *Default Template*. Under
   *Arrangement*, choose *Two Curves*, and Y for *Long Axis*. The two
   curves lie flat at first, and so do the strings: click the dot
   *curve b* and pull it up by its green axis. These changes were made
   from code in an empty scene, not clicked.
3. Bars along one curve: the preset *Bars on a curve*, or *Curve* as the
   kind of a new layout.
4. Play `1 Bars On A Curve` and `2 Between Two Curves` in
   `Unity/Assets/Scenes/VirtualInstrument/Phase3`, and listen. In the
   second, press F to fill the fan, and look closely at its narrow end.

**To say.** Whether the attach points are where they were meant to be.
Whether *Fill* should be the default (O4). Whether anything flickers at the fan's narrow end.

### 9.11 On Unity's splines, and what to try (2026-12-24)

**The owner's first answer at Checkpoint 3b** is quoted in §5.10. Built
the same day, as described in [Design](../Design.md) §13.14. `com.unity.splines`
2.9.2 was added to `Unity/Packages/manifest.json`. What was found on the
way:

- Following a spline is not recorded for undo. Recorded, it could come
  after the change of the spline as a step of its own, and undoing it
  would do nothing, since the layout would follow again at once.
- Unity offers its spline tool only once the Inspector has made an
  editor for the spline. *Edit Spline A* waits for that, up to 60
  updates; with a locked Inspector the spline is only selected.

**Tests**, in the running Editor on the Mac: `Instrument.Layout.Splines` 69
passed, `Instrument.Layout` 402, `Instrument.Pitch` 90, `Instrument` 37,
`Testing` 127, `VirtualInstrument.SceneTests` 55. One of the first drags a knot with the mouse and Unity's own tool. The
captures of the third scene in the Game view were looked at; those of
the Scene view do not show what Unity's tool draws.

**To open and try:**

1. In a scene, *GameObject > Spline > Draw Splines Tool*: draw two
   splines. Select both, then *Sonosthesia > Virtual Instrument >
   Pitched Layouts > Make On The Selected Splines*: strings reach from
   one to the other. Move and add knots.
2. A layout made before: select it, and under *Arrangement* press *Use
   Unity Splines*. *Edit Spline A* and *Edit Spline B*, on the component
   *Layout Splines*, take up Unity's tool.
3. `3 Between Two Unity Splines` in
   `Unity/Assets/Scenes/VirtualInstrument/Phase3`, and shape a spline
   while it plays.

**To say.** Whether this is the tool that was meant. Whether a layout
between two curves should begin on splines rather than on its own.

**Passed** on 2026-12-26: "The splines work as expected, finish the
phase". The other two questions were not answered with it: a layout
between two curves still begins on its own, and *Fill* is still a choice.

### 9.12 M10: the measurements (2026-12-26)

`ShapingCostTests`, explicit, in the tests of the splines, since it
measures all three kinds of curve. The results are in
[Design](../Design.md) §13.15; Phase 2's `LayoutCostTests` was run again
beside it, and its figures hold.

- *With the pass and without*: the solver has no switch for it, and none
  was added for a measurement. The pass was timed alone on the same slots
  and taken from the solve.
- The drag was measured by the call a handle makes, once a frame, and
  not by a mouse.

**The handle tests failed at first**: 26 in `Instrument.Layout` and one
in `Instrument.Layout.Splines`, every one a drag with the mouse. The
Scene view's *Gizmos* button was off, which it was not when they passed on
2026-12-24, and Unity then draws no handles, its own included. The tests now switch it
on, and put it back as it was. The first two runs of the drag were taken
with it off too, and were thrown away.

**One thing was changed for what was measured.** The runs that replaced
them showed a drag of 128 packed objects at 26 to 36 ms a step, over the
33 of spike S1: the Inspector solved the layout four more times a step.
It now shows what the rebuild solved, and the step takes 12 to 16 ms.
A test holds that it still follows a change, an undo and a redo.

### 9.13 M11: the close (2026-12-26)

Tests at the close, in the shared windowed Editor on the Mac:
`Instrument.Layout` 403 passed, `Instrument.Layout.Splines` 69,
`Instrument.Pitch` 90, `Instrument` 37, `Testing` 153,
`VirtualInstrument.SceneTests` 55 (all eleven scenes), and
`XR.Instrument` 80, which uses these layouts. The explicit
`ShapingSpikes`, `ShapingCostTests` and `LayoutCostTests` passed too.
Captures of nine of the eleven scenes were looked at.

The documents were brought up to date. After §9.11 nothing changed in the
runtime; in the Editor, only the Inspector (§9.12).
