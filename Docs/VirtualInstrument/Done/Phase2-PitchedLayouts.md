# Virtual Instrument - Phase 2: Pitched Layouts

A proposal for the second phase of Virtual Instrument: tools in the
Unity Editor that make and arrange many objects which play one
instrument, each object with a pitch of its own. The pitch can be
written as a note number, a note name, a frequency, a ratio or a
degree of a scale, in Western and in other tunings. The objects can be
arranged as a keyboard, a harp, a drum kit, a dome and more.

**Status: finished on 2026-12-20.** Started the same day at the
owner's request ("Implement Docs/VirtualInstrument/Phase2-PitchedLayouts.md"),
its defaults (§2.2) taken as written and unconfirmed. [Control Channels
Phase 7](../../ControlChannels/Done/Phase7-PitchedContacts.md) was
finished the same day. The owner passed Checkpoint 2a ("Checked
scenes, all ok") and asked for the phase to be completed; Checkpoint
2b was not held, and is an owner's check in [Backlog](../Backlog.md)
§1 with the judgement of M14. The summary is at the top of §9.

**Another phase depends on this one** (owner, 2026-12-20):
[Reactive Geometry Phase 9](../../ReactiveGeometry/Done/Phase9-TouchesSeenAndHeard.md),
whose scenes play a note for each touch of a membrane. Its stage F
waits for M2 to M4 here, and it changes nothing in this package. It
needs two things of this phase, which M0 takes into §5:

1. **The gesture map copies `pitch` from any input channel whose
   schema has a float field of that name** (M4, §5.1), not only from
   the three pitched schemas of the channels core. That phase's
   channel is of a schema of its own bridge package, `surfaceTouch`,
   which has `pitch` and has no `source`.
2. **A pitch set can be made and read from a scene's assembly**: from
   a tuning and a scale of the library, a root and a range of steps,
   to the note number of each step (M2, M3, §5.4). That phase's scenes
   fill a list of notes from it. No package refers to this one for it.

**The number.** The owner chose hands and controllers in VR as Phase 2
on 2026-12-19, and no plan was written for it. The same day the owner
made Pitched Layouts Phase 2 and postponed hands in VR, which now has
no number. [Done/Phase1-ContactsToNotes.md](Phase1-ContactsToNotes.md)
keeps the earlier meaning of "Phase 2".

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md) and [Design.md](../Design.md), above all
  Design §2 (the package), §6 (pitch from the object hit) and §11 (the
  decisions).
- The hand-over note of Control Channels Phase 7 (§9 of its plan, at
  its M2), which gives the pitch component and the schemas as built.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).
- [Control Channels Design](../../ControlChannels/Design.md) §8 (names
  and the hub) and §10 (endpoints and the three sources).
- [Link's Phase 3 plan](../../Link/Done/Phase3-ChannelsAndRouting.md) §5.6 and
  `Link/Specs/Channels.md` §2 and §8: what the hub does with a pitched
  channel. This phase changes nothing there.
- In the 1.x repository, `packages/com.sonosthesia.instrument/Runtime/Builder`
  and `Runtime/Scales`: the builders this phase replaces. They are a
  source of ideas, not a constraint.

## Contents

1. [What phase 2 delivers](#1-what-phase-2-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 2 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the spikes | M0, M1 |
| B | Pitch: the notations, tunings, scales, pitch sets, the library | M2, M3 |
| C | The layout: the gesture map on pitched channels, arrangements, the layout component, elements, overrides | M4 to M6 |
| D | Authoring: the Inspector and the pitch field, the Scene view tools, two scenes, the first checkpoint | M7 to M9 |
| E | The window and its presets, two more scenes, the second checkpoint | M10, M11 |
| F | A layout changed while a scene runs, the measurements, the close | M12 to M14 |

**The idea.** A layout is three independent parts:

- a **pitch set**: which pitches, from a tuning, a scale, a root and a
  range;
- an **arrangement**: where the objects are;
- an **element template**: what each object is.

Changing one leaves the other two alone. The same harp in another
raga is one edit; the same scale on a dome is another.

**Done when:**

1. A pitch can be written as a note number, a note name, a frequency,
   a ratio or cents above a root, a step or a named degree of a
   scale, or a drum name, and each form gives the note number that
   the pitched schemas carry (M2).
2. A tuning, a scale, a root and a range are four separate things, and
   the library of §5.5 ships as data files that say where each came
   from (M3).
3. A layout makes its objects in the scene in Edit Mode, as a line or
   an arc, a keyboard, a grid, a ring, a spiral, a dome, or placed by
   hand, and makes them again when a parameter changes (M5, M6).
4. An object moved, retuned or given another template by hand keeps
   that change when the layout is made again (M6).
5. Every object of a layout writes one pitched contact channel per
   kind of contact, and each stream carries the pitch of the object it
   began on (M6).
6. The Inspector, the Scene view (labels, colours, handles, an
   overlay) and a window with presets are enough to make each of the
   four scenes by hand, with no code (M7 to M10).
7. The same code makes a layout again while a scene runs: no part of
   the pitch or layout logic is in an Editor assembly, and a test
   changes a scale and an arrangement in Play Mode (M12).
8. Four scenes are built by their builder and pass their tests, and
   each is heard through the gesture path of Phase 1 (M9, M11).
9. The owner has tried the tools at the two checkpoints, and what the
   owner said is acted on or in the backlog (M9, M11).

Not in phase 2, and not to be started: what a contact means for a note
beyond its pitch (velocity, bend, chords, arpeggios: downstream, as
the owner said); editing a layout in VR, with hands or controllers; a
headset; hearing a pitch in Edit Mode; a pitch from a position on a
continuous surface; retuning a MIDI device (MIDI Tuning Standard); any
change to a channels, sound, MIDI or Link package; any part for
Control Signals.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

| Question | Decision |
| --- | --- |
| The phase | Tools and scaffolding in the Editor, with gizmos in the Scene view, to create many related objects that link to the same instrument (MIDI, a synth, or anything else), each with a pitch |
| The number | **Phase 2, the next phase.** Hands in VR is postponed |
| How a pitch is expressed | In a flexible way, with several options: MIDI pitch, note names such as A#3, raw fundamental frequencies, and tuning systems of the world, Indian scales among them |
| The arrangements | Keyboards, harps, drum kits, spherical distributions. Pitch ranges and scales can be specified |
| What the objects write | The pitched contact schemas of Control Channels. Musical interpretation is done downstream, so that this phase is about creating, shaping and arranging objects and giving them a pitch |
| How a layout is authored | Editor windows, Inspectors and Scene view gizmos for now. The architecture must allow editing at run time in VR, by several mechanisms |
| Where the pitch component and the pitched schemas live | In Control Channels, in a small phase of that section built first. `GesturePitch`, `LinkPitch` and `LinkPitchOperation` retire |
| Where pitch theory lives | In an assembly with no dependencies, inside `com.sonosthesia.instrument`. The layout is in an assembly that does not refer to the sound engine |
| The first library | Western modes and pentatonics, just and Pythagorean tunings, the 22 shruti, the ten thaats, the melakarta by rule, a few ragas, maqam in 24 equal steps, slendro and pelog, Thai 7 equal steps, Bohlen-Pierce |
| Hearing a pitch in Edit Mode | **Not in this phase** |
| When it starts | **Not yet: documents only** until the owner says |

These decisions add no dependency between areas to those that Phase 1
recorded: the package still refers to the channels core, the
interaction package and the sound engine, and the two new runtime
assemblies refer to less.

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | Assemblies | `Sonosthesia.Instrument.Pitch` (no reference at all, not even to the engine), `Sonosthesia.Instrument.Layout` (the pitch assembly, the channels core, the interaction package), `Sonosthesia.Instrument.Layout.Editor`, and an Edit Mode test assembly for each of the first two. `Sonosthesia.Instrument` (gestures) and the layout assembly do not refer to each other | §5.2 |
| D2 | What a pitch is, once resolved | A note number with a fraction, as the pitched schemas and the sound engine take it: 69 is 440 Hz, and one unit is a twelfth of an octave. Every notation resolves to it. From 0 to 127 | §5.3 |
| D3 | The notations | Those of §5.3. The text typed is kept, and shown again as typed | §5.3 |
| D4 | Octave numbers | C4 is note 60. A setting of the project makes it C3, as Ableton Live shows it | §5.3 |
| D5 | The reference | A layout has a reference frequency for A4, 440 Hz by default. It moves note names, the root and everything counted from the root. It does not move a pitch typed in hertz or as a note number | §5.3 |
| D6 | A tuning | The pitches of one period above a root: equal steps, or a list of ratios or of cents. The period is 2/1 by default and may be another ratio | §5.4 |
| D7 | A scale | A list of degrees of a tuning of a stated size (7 of 12, 7 of 22, 7 of 24), with a name for each degree and a default tuning. It plays on any tuning of that size | §5.4 |
| D8 | Files of the library | A tuning is a Scala `.scl` file. A scale is a small JSON file, `.scale`. Both are imported by importers of this package, and both state their source. The Scala archive is not shipped: its terms of use have not been read | §5.5 |
| D9 | The library's content | About 12 tunings and 50 scales, and the 72 melakarta made by rule, as §5.5 lists them | §5.5 |
| D10 | The intonation of a raga | Each raga ships on 12 equal steps, and a few also on the 22 shruti, from a source named in the file. Musicians disagree on these; the owner judges them by ear at the first checkpoint | §5.5 |
| D11 | Steps | A pitch set is a function from a whole number, the step, to a pitch. Step 0 is the root. An arrangement gives slots, each with a step. Pitch is thus given to places, or places to pitches, by the same means | §5.6 |
| D12 | The arrangements | Seven: line or arc, keyboard, grid, ring, spiral, dome, free. An arrangement along a spline needs Unity's Splines package, which is not installed, and is in the backlog | §5.7 |
| D13 | Generated objects | Real objects of the scene, saved in it, made again in Edit Mode when the layout changes. Nothing is made when a scene starts to play | §5.8 |
| D14 | Identity | Each slot has a stable identifier. An object keeps its identifier, so what refers to it still does after the layout is made again, and overrides are stored by identifier | §5.8 |
| D15 | Templates | A template is a prefab, or a description that the layout builds from a primitive (a shape, a kind of contact, a contact profile). Five descriptions ship: key, bar, string, pad, drum head | §5.9 |
| D16 | Channels | A layout names one channel per kind of contact it uses, of the pitched schema of that kind. A button adds the rows to the hub. The layout names no instrument: what reads the channel is the instrument | §5.9 |
| D17 | Colour and labels | An element is coloured by its degree through a property block, with the root marked. Labels are drawn in the Scene view only; a label in the Game view is in the backlog | §5.10 |
| D18 | The Editor's interface | UI Toolkit for the Inspector and the window. In the Scene view, an Editor tool, an overlay, handles and gizmos | §5.10 |
| D19 | Control points | An arrangement lists its control points as data, in the runtime assembly: a position, an axis, a kind, and what it changes. The Editor draws them as handles. A VR tool can later draw the same points as things to grab | §5.11 |
| D20 | Presets | A preset is an asset that holds a whole layout definition. Eight ship | §5.10 |
| D21 | What the scenes sound like | Each scene is heard through the gesture map and the voices of Phase 1, on that phase's four patches. A drum kit therefore sounds as struck bars at the pitches of its drum names; drum sounds are downstream | §5.12 |
| D22 | The earlier scenes | The four scenes of Phase 1 are built again with the pitch component of Control Channels, and keep their arrangement. None is rebuilt as a layout | §5.1 |
| D23 | Checkpoints | Two: at M9 (pitch, the Inspector and the Scene view) and at M11 (the window, presets, a layout made by hand) | §7 |
| D24 | Cost | Measured and reported, with no budget: making a layout of 128 elements again, and a frame with 128 elements at rest | M13 |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.instrument`, this
   section's folders under `Unity/Assets` (`Scenes/VirtualInstrument`,
   `Editor/VirtualInstrument`, `Tests/VirtualInstrument`),
   `Docs/VirtualInstrument`, and the lines about this section in the
   two `AGENTS.md` files.
2. **No package of another section is changed.** What the channels
   packages lack is written in [Backlog](../Backlog.md) §8. If the phase
   cannot go on without it, stop and tell the owner.
3. **The dependencies of D1 hold and are tested.** The pitch assembly
   refers to nothing. The layout assembly does not refer to the sound
   engine, to Link or to MIDI.
4. **No pitch or layout logic in an Editor assembly.** The Editor
   assembly holds the Inspector, the window, the tool, the overlay,
   the gizmos and the importers. Everything they call to resolve a
   pitch, solve an arrangement or make the objects is in a runtime
   assembly.
5. **A layout decides a pitch and a place, and nothing else about the
   music.** No velocity, bend, chord or mapping is added to it.
6. **The tools do not change a scene that the user did not change.**
   Selecting a layout, opening its scene or reloading scripts leaves
   the scene clean. Every change the tools make can be undone.
7. **Every file of the library states its source**, and no test
   asserts that a tuning is "right": tests assert the arithmetic.
8. **Tests need no person and no device.**
9. **Nothing allocates in a frame in which no layout changed.**
10. **Hearing safety first**: the sound section's clamp, guard and
    limiter stay in every scene.
11. **Look at every scene's capture, and at a capture of the Scene
    view with the tool active**, not only at test results. The tools
    are what this phase delivers.
12. **One Editor.** Never start a second one on `Unity/`. Keep the
    project compiling at every step.
13. **Git.** Work on `dev`. Commit or push only when asked.
14. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
15. **Stop at the checkpoints of M9 and M11** and wait for the owner.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15). Unity 6000.7.0f1, one project in `Unity/`; the CLI is `~/.unity/bin/unity` |
| This section | Phase 1 finished. `GesturePitch` holds a note number on an object; the gesture map finds it from a stream's `source`. Scene `3 Bars And Strikers` places five bars by code, at pitches 60, 62, 64, 67 and 69 |
| Control Channels | Phase 7 written and not started. Until it is finished the sources write no pitch, and the pitched schemas are registered by Link's bridge package, which this package may not refer to |
| Link | Phase 3 in progress. Its hub maps a pitched channel to notes and plays MIDI or MPE: the key is the pitch rounded at the begin, and the rest is sent as bend. A pitch between two keys therefore needs MPE, or the sound engine |
| The sound engine | A voice takes a note number with a fraction, and plays 440 Hz times 2 to the power of (pitch − 69) / 12 |
| Packages | The Input System and uGUI are installed. Unity's Splines package is not |
| 1.x | `PitchedInstrumentBuilder` and `KeyboardBuilder` made objects at run time from whole MIDI notes, with scale filters of 12 tones. Kept as ideas: spacing even or by interval, a material by note, ghost keys for notes outside the scale |

## 5. Design fixed for this phase

[Design](../Design.md) describes what exists. This chapter is the design
of what the phase builds; all of it is **Not built**. Each milestone
moves what it built into [Design](../Design.md). M0 corrects this chapter
against the code.

### 5.1 The spikes of M1, and the gesture map

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Can a component make, move and remove child objects in Edit Mode so that every change is one undo step, prefab templates stay linked to their prefab, a layout inside a prefab works, and selecting or loading the scene does not mark it changed? | Find which of the four fails. A layout inside a prefab may be given up and said so; the other three may not |
| S2 | Does a reference to an arrangement of any of seven classes, held in a component, survive a script reload, an undo, a duplicate and a prefab override? (Control Channels found a field lost across a reload: its [Backlog](../../ControlChannels/Backlog.md) §4) | Hold the arrangement as an enum and a plain block of parameters |
| S3 | What does a frame cost with 128 touch volumes, and with 128 collision sources, when nothing touches them? | Report it, write it for Control Channels in [Backlog](../Backlog.md) §8, and say what size of layout is practical |
| S4 | Does the Scene view stay responsive with labels, colours and handles for 128 elements, and can a label be read at the distances of the four scenes? | Draw labels for the selection and its neighbours only, and say so |
| S5 | Does a `.scl` file and a `.scale` file inside a package import to an asset that a scene can refer to, and that a player build contains? | Write the library's assets with a menu command from the same files, and commit the assets |

**The gesture map (M4).** With Control Channels Phase 7, the pitch is
in the stream. The gesture map takes a channel of a pitched schema as
its input and copies `pitch`; a mapping asset written for `collision`
or `touch` is valid for the pitched schema of the same contact. For a
channel of a plain schema it finds the pitch as before, through the
component of Control Channels. `GesturePitch` is removed, and the
four scenes of Phase 1 are built again by their builder (D22).

### 5.2 The package

```mermaid
flowchart TB
    subgraph PKG["com.sonosthesia.instrument"]
        P["Sonosthesia.Instrument.Pitch<br/>notations, tunings, scales,<br/>pitch sets, the Scala reader"]
        L["Sonosthesia.Instrument.Layout<br/>assets, arrangements, the solver,<br/>the layout, elements, control points"]
        E["Sonosthesia.Instrument.Layout.Editor<br/>Inspector, tool, overlay,<br/>window, importers"]
        G["Sonosthesia.Instrument<br/>gestures (Phase 1)"]
    end
    CC["Channels core and<br/>interaction package"]
    S["Sound engine"]
    L --> P
    L --> CC
    E --> L
    G --> CC
    G --> S
```

| Assembly | Folder | Holds |
| --- | --- | --- |
| `Sonosthesia.Instrument.Pitch` | `Runtime/Pitch` | Plain C#, no engine reference: the notations, `Tuning`, `Scale`, `PitchSet`, the reader of Scala text and of scale JSON, the rule of the melakarta |
| `Sonosthesia.Instrument.Layout` | `Runtime/Layout` | `TuningAsset`, `ScaleAsset`, `PitchLibrary`, the arrangements, the solver, `PitchedLayout`, `PitchedElement`, templates, presets, control points |
| `Sonosthesia.Instrument.Layout.Editor` | `Editor/Layout` | The Inspector and the pitch field, the Editor tool, the overlay, the gizmos, the window, the two importers |
| Tests | `Tests/Pitch`, `Tests/Layout` | Edit Mode, one assembly each. The layout's tests refer to the Editor assembly for the tests of undo |
| The library | `Library/Tunings`, `Library/Scales`, `Library/Presets` | Data files and preset assets |

The names of types here are proposals; M0 may change one and says so.

### 5.3 Writing a pitch

One text field takes every notation. A pitch keeps the text that was
typed and the note number it resolved to.

| Typed | Read as | Needs |
| --- | --- | --- |
| `61.5` | A note number | Nothing |
| `A#3`, `Bb3`, `C4 +14c` | A note name with its octave, and cents if given | The octave convention (D4) and the reference (D5) |
| `440Hz`, `261.63 hz` | A frequency: 69 + 12 × log2(f / 440) | Nothing |
| `3/2` | A ratio above the root | The root |
| `+702c`, `-50c` | Cents above or below the root | The root |
| `@5`, `@-2` | Step 5, or step −2, of the pitch set | The pitch set |
| `Sa`, `komal Re`, `Ga'`, `Ni,` | A named degree of the scale in use; `'` is one period up and `,` one period down | The scale |
| `Snare`, `Kick` | A name of a name table. One table ships: the percussion keys of General MIDI | The table |

- A text is tried against these forms in a fixed order, which M2
  writes down and tests. `D5` is a note name; `Re` is a degree name.
- A text that resolves to nothing is a **problem**: the pitch keeps
  its last number, and the Inspector shows the problem beside the
  field.
- A pitch is shown as typed. A second line shows the note number, the
  nearest note name with its cents, and the frequency.
- The resolver is a function of the text and a context (the
  convention, the reference, the root, the pitch set, the tables). It
  holds no state, so it is tested by a table of texts and answers.

### 5.4 Tuning, scale, root and range

```mermaid
classDiagram
    class Tuning {
        name
        source
        period in cents
        degrees in cents, the first 0
        Size()
    }
    class Scale {
        name
        family
        source
        tuningSize
        defaultTuning
        degrees: indexes into a tuning
        degreeNames
    }
    class PitchSet {
        tuning
        scale, or none
        root: a pitch
        reference for A4
        Pitch(step)
        Label(step)
    }
    class Range {
        first step, count
        or lowest and highest pitch
    }
    PitchSet --> Tuning
    PitchSet --> Scale
    Scale ..> Tuning : plays on any of its size
```

- **A tuning** says which pitches exist in one period: `n` equal
  steps of a period, or a list written as ratios or as cents. Each
  degree keeps the text it was written with, so that `3/2` is shown
  as `3/2`.
- **A scale** chooses degrees of a tuning. It states the size of the
  tuning it is written for. The ten thaats are written for 12, and
  play on 12 equal steps, on a Pythagorean 12 or on a just 12. A raga
  written for the 22 shruti plays on a tuning of 22.
- **A pitch set** with no scale uses every degree of its tuning.
- **The root** is a pitch in any notation that needs no root. Sa is
  wherever the root is.
- **A step** counts degrees of the scale from the root, across
  periods: with 7 degrees, step 7 is the root one period up and
  step −1 the last degree one period down.
- **A range** is a first step and a count, or a lowest and a highest
  pitch, which give the steps between them.
- A scale and a tuning of different sizes are a problem, shown in the
  Inspector; the pitch set then uses the scale's default tuning.

### 5.5 The library

Data files in the package. A tuning is a Scala file; its comment
lines give the description and the source. A scale is JSON: its name,
family, the size of its tuning, its default tuning, its degrees, their
names and its source. `PitchLibrary` is an asset that lists every
tuning and scale of the package, so that a scene can browse them
while it runs.

| Tunings | |
| --- | --- |
| Equal | 12, 24, 7 (Thai) and 5 steps of the octave; 13 steps of 3/1 (Bohlen-Pierce) |
| Ratios | Pythagorean 12; a just 12 of the 5-limit; the 22 shruti; harmonics 8 to 16; Bohlen-Pierce in ratios |
| Measured, in cents | Slendro and pelog, each from one or two named gamelans |

| Scales | Written for |
| --- | --- |
| Western: the seven modes, harmonic and melodic minor, major and minor pentatonic, blues, whole tone, the two octatonic scales, chromatic | 12 |
| Other pentatonics: hirajoshi, in, yo | 12 |
| Hindustani: the ten thaats | 12 |
| Carnatic: the 72 melakarta, made by rule, with their names | 12 |
| Ragas, about ten: Yaman, Bhairav, Bhairavi, Todi, Marwa, Darbari, Bhupali, Malkauns, Durga, Hamsadhwani | 12, and for a few also 22 |
| Maqam, about eight: Rast, Bayati, Hijaz, Saba, Kurd, Nahawand, Ajam, Sikah | 24 |
| Pelog: its usual subsets of five | The pelog tunings |
| Bohlen-Pierce: Lambda | 13 |

Starting text, to be checked against a named source at M3:

- **The 22 shruti**, as ratios: 1/1, 256/243, 16/15, 10/9, 9/8,
  32/27, 6/5, 5/4, 81/64, 4/3, 27/20, 45/32, 729/512, 3/2, 128/81,
  8/5, 5/3, 27/16, 16/9, 9/5, 15/8, 243/128.
- **The ten thaats**, as degrees of 12:

  | Thaat | Degrees |
  | --- | --- |
  | Bilawal | 0 2 4 5 7 9 11 |
  | Kalyan | 0 2 4 6 7 9 11 |
  | Khamaj | 0 2 4 5 7 9 10 |
  | Bhairav | 0 1 4 5 7 8 11 |
  | Poorvi | 0 1 4 6 7 8 11 |
  | Marwa | 0 1 4 6 7 9 11 |
  | Kafi | 0 2 3 5 7 9 10 |
  | Asavari | 0 2 3 5 7 8 10 |
  | Bhairavi | 0 1 3 5 7 8 10 |
  | Todi | 0 1 3 6 7 8 11 |

- **The melakarta rule.** For number `m` from 1 to 72: Sa is 0 and Pa
  is 7. Ma is 5 for `m` up to 36 and 6 above. With `k` the remainder
  of `m − 1` divided by 36, the pair Ri and Ga is the `k / 6`-th
  (whole division) of (1,2), (1,3), (1,4), (2,3), (2,4), (3,4), and
  the pair Dha and Ni is the `k mod 6`-th of (8,9), (8,10), (8,11),
  (9,10), (9,11), (10,11). Anchors for the tests: 29 is the major
  scale, 15 is 0 1 4 5 7 8 11, 65 is 0 2 4 6 7 9 11, 8 is
  0 1 3 5 7 8 10, 22 is 0 2 3 5 7 9 10.
- **Maqam on 24 equal steps** is an approximation, and the file of
  each says so. Anchors: Rast is 0 4 7 10 14 18 21; Bayati is
  0 3 6 10 14 16 20.

Not shipped, and why: the Scala archive (D8). A user's own `.scl`
file, dropped into the project, is imported like the library's.

### 5.6 Steps join pitches to places

An arrangement gives **slots**. Each slot has:

| Part | Meaning |
| --- | --- |
| `id` | A stable identifier (D14) |
| `step` | The step whose pitch the slot takes |
| A pose | A position and a rotation, in the layout's frame |
| A size | Three lengths, which the template applies |
| A class | A small whole number that the template and the colours may use: the row of a keyboard, the ring of a dome |

Three ways of giving steps follow from this one form:

- **From the range.** A line, a keyboard, a ring, a spiral and a dome
  take the steps of the range, in an order, and place each. The slot's
  `id` is its step, so widening the range at either end keeps every
  object that was there.
- **From the place.** A grid gives the slot at column `c` and row `r`
  the step `first + c × a + r × b`. The same step may appear more than
  once.
- **By hand.** A free arrangement holds a list of slots, each with a
  pose and a pitch of its own in any notation.

An override may replace the pitch of any slot with a pitch typed by
hand (§5.8).

### 5.7 The arrangements

Each arrangement is a pure function: its parameters and the pitch set
in, a list of slots out. It makes no object and reads no scene, so it
is tested without one, and it runs the same in the Editor and in a
player.

| Arrangement | Parameters | Gives |
| --- | --- | --- |
| Line | Two ends, a bend angle; spacing even, or by the interval between neighbours | Bars, a harp, a row of pads. With a bend, an arc around the player |
| Keyboard | A key size, a gap, the offset of the upper row | Two rows: the degrees of the scale below, the other degrees of the tuning above and between. On 12 equal steps with the major scale on C, this is the piano |
| Grid | Rows, columns, the two step intervals, a square or a hexagonal cell | Fourths as on a string instrument, the Wicki-Hayden layout, the harmonic table |
| Ring | A radius, a slot at the centre or not, the side on which it starts | A handpan: the root at the centre and the others around it |
| Spiral | A radius, the growth of radius and of height per period | The degree is the angle and the period the turn, so that the same degree lies on one spoke. With height, a helix |
| Dome | A radius, the angle of the cap, facing in or out | An even spread on a part of a sphere, by a Fibonacci lattice. Facing in, around a player at its centre; the radius is then a reach |
| Free | A list of slots | A drum kit, or anything placed by hand |

Three settings apply to the arrangements that take their steps from
the range:

- **Order.** Rising; alternating from the middle outwards, as on a
  kalimba; by a generator (each next slot is `g` degrees further, so
  that 7 of 12 gives the circle of fifths); or a list written by
  hand.
- **Size by pitch.** None; as a string, the length in proportion to
  1 / f; as a bar, in proportion to 1 / √f; or a curve. A length for
  the lowest pitch, a least and a greatest length, and the axis that
  takes it.
- **Ghosts.** For a keyboard, the degrees of the tuning that the
  scale leaves out are made as elements that write no channel, or are
  left out.

### 5.8 The layout, its objects and its overrides

`PitchedLayout` is a component on the root of a layout. It holds the
**definition**: the pitch set, the range, the arrangement and its
three settings, the templates, the channel names, the colours, and
the overrides. The definition is plain data and is also read and
written as JSON, so that a layout made while a scene runs can be kept.

```mermaid
sequenceDiagram
    participant U as Inspector, handle, or code
    participant L as PitchedLayout
    participant S as Solver
    participant F as Element factory
    participant O as Objects in the scene
    U->>L: change the definition
    L->>S: solve
    S-->>L: slots, each with id, step, pitch, label, pose, size, class
    L->>L: apply overrides by id
    L->>F: make the slots that have no object
    F-->>O: a prefab instance, or a built primitive
    L->>O: move, size, pitch, label, colour, channel
    L->>O: remove the objects whose slot is gone
```

- **Solving** is the pure part: the pitch set and the arrangement
  give the slots. It is the only part that the tests of arithmetic
  need.
- **Applying** makes the scene match the slots. An object is found
  again by its `id`, moved and retuned; it is not destroyed and made
  again. What refers to it still does.
- **The factory** is an interface. In a player it instantiates. In
  the Editor an implementation of the Editor assembly instantiates a
  prefab with its link kept and records every step for undo (rule 4).
- **An override** belongs to an `id`: a pose, a size, a pitch typed
  by hand, a template, or "muted". Moving an element with its handle
  writes a pose override; the element is then **pinned**, and is
  drawn so. Overrides stay in the definition when their slot goes, and
  act again if it returns. A command clears the overrides of the
  selection, or all.
- **Detach** removes the layout component and leaves the objects as
  they are.
- **When it runs.** In Edit Mode, when the definition changes. In a
  player, when `Rebuild` is called. Never by itself when a scene
  starts: the objects are already in the scene (D13).
- **A pitch changed while notes sound** is heard at the next contact:
  `pitch` is a fixed field, set when a stream begins.

### 5.9 Elements, templates and channels

`PitchedElement` is a component on each object of a layout. It holds
the element's `id`, step, pitch (as typed and as a number), label,
degree and class, and it raises an event when the layout sets them,
which a template's own scripts may follow. It writes the number into
the pitch component of Control Channels, which is what the sources
read.

A **template** is either of:

| Form | Is | For |
| --- | --- | --- |
| A description | A primitive shape, a kind of contact (a touch volume, a body that collides, a pointer pad), a contact profile, a material | A layout with no asset of its own; the five that ship |
| A prefab | Any prefab with an endpoint and a source | An element with its own look and scripts |

The layout has one default template, one per class if wanted, and one
per slot by override. A drum kit uses the last.

**Channels.** The layout names a channel for each kind of contact its
templates use, for example `keys.touch` of schema `pitchedTouch` and
`keys.strike` of schema `pitchedCollision`, and sets that name on each
element's source. A button of the Inspector adds the missing rows to
the nearest hub. A channel that is not declared, or is declared with a
plain schema, is a problem shown in the Inspector.

**The instrument.** The layout names none. What reads the channel
plays it: the gesture map and its voices in this section, a channel
shared with the Link hub and mapped there to MIDI or MPE, a note
output of the MIDI section's bridge. Where the hub's public interface
allows it, the Inspector lists what reads each channel (M0 finds out).

### 5.10 Authoring in the Editor

**The Inspector** of `PitchedLayout`, in UI Toolkit:

- three sections, *Pitches*, *Arrangement* and *Elements*, and a
  fourth for the channels;
- in *Pitches*: the tuning and the scale chosen from the library with
  a search, the root as a pitch field, the reference, the range;
- a **pitch table**, one row per slot: its label, the pitch as typed,
  the note number, the frequency, the cents away from 12 equal steps,
  and whether it is pinned. A row's pitch field writes an override;
- the list of problems, as the gesture mapping's Inspector has.

**The pitch field** is a property drawer, used wherever a pitch is
edited: the root, a row of the table, a slot of a free arrangement.

**The Scene view**, with a layout or an element selected:

- **Labels** on each element, in a mode chosen in the overlay: as
  typed, the note name, the number, the frequency, the degree name, or
  none.
- **Colours** by degree, the root marked, a pinned element marked.
- **A line** through the elements in rising pitch, to show the path
  an order gives.
- **Handles** at the arrangement's control points (§5.11): the ends
  of a line, the radius and the cap of a dome, the cell of a grid.
- **A move handle** on a selected element, which pins it.
- **An overlay** with the label mode, a quick choice of scale and
  root, and the commands *clear overrides* and *detach*.
- **An Editor tool**, active when a layout is selected, which owns the
  handles.

**The window**, *Sonosthesia > Virtual Instrument > Pitched Layouts*:

- **The library**: tunings and scales with a search and a filter by
  family, the source of each, and a **ruler** that draws the degrees
  of the chosen tuning and scale against 12 equal steps, with the
  cents of each.
- **Presets**: eight assets, each a whole definition, and a button
  that makes a layout from one in the open scene. The eight: a
  keyboard of two octaves, a marimba, a harp, a handpan, a grid in
  fourths, a spiral, a dome, a drum kit.
- A layout's definition can be saved as a preset.

### 5.11 Made for editing at run time

Nothing of this phase edits a layout in VR. Four things make it
possible later with no change to what this phase builds:

1. **The definition is data** (§5.8), read and written as JSON.
2. **The solver, the factory's interface and the library's index are
   in runtime assemblies** (rule 4).
3. **Control points are data.** Each arrangement lists them: a
   position, an axis or a plane, a kind (move, radius, angle, count),
   and a function that applies a new value to its parameters. The
   Editor tool draws each as a handle. A VR tool can draw the same
   list as objects to grab, and a panel can list them as sliders.
4. **One way in.** The Inspector, the handles and code all change the
   definition and call the same rebuild. M12 proves it in a player
   loop: a script changes the scale, the range and the arrangement of
   a layout while its scene plays.

### 5.12 Scenes

Under `Unity/Assets/Scenes/VirtualInstrument/Phase2`, made by one
builder (menu *Sonosthesia > Virtual Instrument > Phase 2 > Create
All*). None exists. Each plays by itself when opened, through a
gesture map and the voices of Phase 1 (D21). The builder makes each
layout through the same calls as the Inspector.

| Scene | Shows |
| --- | --- |
| `1 Keyboard` | Two octaves on 12 equal steps as a keyboard of touch volumes. Scripted fingers play the scale; the mouse plays too. Changing the scale in the Inspector turns keys into ghosts. The first checkpoint |
| `2 Raga Harp` | Two arcs of strings sized by pitch: a raga on the 22 shruti, and beside it the same raga on 12 equal steps. A scripted pluck runs up one and then the other, so that the difference is heard. The first checkpoint |
| `3 Kit And Bars` | A drum kit placed by hand, its pitches written as drum names, and a marimba of bars sized by pitch. Bodies fall on both: collisions |
| `4 Dome And Grid` | A dome around the camera in slendro. Keys change the arrangement to a spiral, a ring and a grid, and the scale, while the scene plays. The scene of M12 |

To send a scene's channels to the Link hub, add Link's channel shares
to it; [Demos](../Demos.md) will say how. The scenes hold no component
of Link.

### 5.13 Tests

| Where | What |
| --- | --- |
| Edit Mode, pitch | The notations against a table of texts and answers, with the problems; printing and reading back. Tunings: equal steps, ratios, cents, a period that is not 2/1; a ratio through the note number and back within 0.01 cent. Scales and steps across periods, both ways from the root. The Scala reader on good and bad files. Every file of the library: it loads, its degrees rise, its sizes agree, it names a source. The thaats, the melakarta anchors and the maqam anchors of §5.5 |
| Edit Mode, layout | Each arrangement: the number of slots, no two closer than a least distance, the identifiers stable when the range widens, the order a permutation. Size by pitch within its limits. The layout: objects made, moved and removed; an object kept by its identifier; every kind of override kept across a rebuild; detach. The definition written as JSON and read back |
| Edit Mode, Editor | One undo step per change. A scene left clean by selection, by opening and by a script reload (rule 6). A prefab template still linked after a rebuild |
| Edit Mode, dependencies | D1 and rule 3, in `InstrumentDependencyTests` |
| Edit Mode, gestures | The gesture map on a pitched channel and on a plain one. The tests of Phase 1 with `GesturePitch` gone |
| Edit Mode, scenes | Each scene stepped on a manual clock with its scripted contacts: each stream's `pitch` is its element's |
| Play Mode | Each scene ten seconds, with captures and readings. Scene 4 through its changes: no object leaked, nothing allocated in the frames between changes |
| Captures | The Scene view of each scene with the tool active, written to `Temp/VirtualInstrument` and looked at (rule 11) |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check that Control Channels Phase 7 is finished and read its hand-over note; if it is not, stop. Read the channels code this phase calls. Run this section's two test assemblies and record what passes. Correct this plan and detail the milestones |
| M1 | A | The five spikes of §5.1, each with its result written in [Design](../Design.md) |
| M2 | B | The pitch assembly: the notations, tunings, scales, pitch sets, the Scala reader, with their tests |
| M3 | B | The library: its files with their sources, the two importers, the assets, `PitchLibrary`, the melakarta by rule |
| M4 | C | The gesture map on pitched channels; `GesturePitch` removed; the four scenes of Phase 1 built again, their tests run and their captures looked at |
| M5 | C | The seven arrangements, the order, size by pitch, the solver, with their tests |
| M6 | C | `PitchedLayout`, `PitchedElement`, the templates, overrides, channels, with their tests. **Hand-over note** |
| M7 | D | The Inspector, the pitch field, the pitch table |
| M8 | D | The Scene view: labels, colours, the line, control points and handles, the overlay, the tool |
| M9 | D | `1 Keyboard` and `2 Raga Harp`, their tests, [Demos](../Demos.md). **Checkpoint 2a: stop** |
| M10 | E | The window: the library with its ruler, the eight presets |
| M11 | E | `3 Kit And Bars` and `4 Dome And Grid`, their tests, [Demos](../Demos.md). **Checkpoint 2b: stop** |
| M12 | F | A layout changed while a scene plays (§5.11), with its test on scene 4 |
| M13 | F | The measurements of D24, and allocation; in [Design](../Design.md) |
| M14 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the assemblies, the folders and the test counts, and what this phase found for other sections written in their backlogs |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D24. Say that the phase may start |
| M1 | Read what S3 found: how large a layout can be |
| M9 | **Checkpoint 2a.** In `1 Keyboard`: type pitches in every notation; change the tuning, the scale, the root and the range; move the handles; pin a key and change the scale again. In `2 Raga Harp`: listen to the raga on the shruti and on 12 equal steps. Say whether the pitch field is clear, which tunings and ragas sound wrong, and what the Scene view lacks |
| M11 | **Checkpoint 2b.** Starting from an empty scene and the window, make a harp and a drum kit by hand. Say where the tools were in the way, and which arrangement or preset is missing |
| M14 | Judge the phase: are these the tools to build an instrument with, and what should be edited in VR first |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M6 and at the close: what
  exists, how to use it, what differs from this plan and why.
- At a checkpoint, write in §9 what the owner is asked to open and
  try, with the scene's path, and what the tests and captures already
  say.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

**Summary.** Built on 2026-12-20, M0 to M14 in one day, on the Mac
in the shared windowed Editor:

- Three assemblies in `com.sonosthesia.instrument`: the pitch
  assembly (no references), the layout (no sound, Link or MIDI) and
  the layout's Editor; the library of 14 tunings and 54 scales (the 72
  melakarta by rule) in `PitchLibrary/`, with the eight presets in
  `PitchLibrary/Presets`.
- The Inspector with its pitch table, the pitch field, the Scene
  view's labels, line, handles, two tools and overlay, and the window
  *Pitched Layouts* (the library with its ruler, the presets).
- Four scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase2`, each
  heard through the gesture map and voices of Phase 1.
- A layout changed while a scene plays (M12): no object leaked, each
  element at its slot's pitch after every change.
- Measured: a touch layout's step (S3), the Scene view's drawing (S4),
  a rebuild of 128 elements (M13).

Tests at the close: `Sonosthesia.Instrument.Pitch.Tests` 90 passed,
`Sonosthesia.Instrument.Layout.Tests` 57 passed (plus the explicit
`LayoutSpikes` and `LayoutCostTests`), `Sonosthesia.Instrument.Tests.EditMode`
45 passed, `Sonosthesia.VirtualInstrument.SceneTests` 43 passed. Left
open (all in [Backlog](../Backlog.md)): Checkpoint 2b and the owner's
judgement; the scenes not heard by anyone but the tests since 2a; the
mouse in the scenes, which no test drives; allocation in a player; a
rebuild's 120 KB for editing in VR; what reads a channel, not listed
by the Inspector (§9.16). Found for Control Channels and copied to
its backlog: speculative contacts that begin collision streams with no
impulse (§9.13), and the touch broad phase measured (S3).

### 9.1 M0: the start (2026-12-20)

- Control Channels Phase 7 is finished; its hand-over note (its §9.4)
  was read. What this phase calls: `ContactPitch` (`Clamp`,
  `TryFind`, `DefaultPitch`, `Configure`), `ChannelSchemas.PitchedTouch`,
  `PitchedCollision`, `PitchedOf`, `PitchedFields.Pitch`, the hub's
  declarations, and the `Configure` methods of `TouchSource` and
  `CollisionChannelSource`.
- Baseline, in the running Editor: `Sonosthesia.Instrument.Tests.EditMode`
  38 passed; `Sonosthesia.VirtualInstrument.SceneTests` 28 passed.
- **Correction to §5.2: the library's folder is `PitchLibrary/`, not
  `Library/`.** `Unity/.gitignore` ignores `[Ll]ibrary/` at any depth,
  so a package folder named `Library` would never be committed. The
  data is in `Packages/com.sonosthesia.instrument/PitchLibrary/`
  (`Tunings`, `Scales`, later `Presets`).
- **Correction to D4: the octave of middle C is a field of each
  layout's pitch set**, default 4, not a project setting. A project
  setting would be one more asset or preference that a scene depends
  on without saying so; a field travels with the layout, its JSON and
  its preset. The pitch field and the labels read it from the layout.
- **S2 answered by design, not run.** The arrangement is an enum and
  one block of parameters per arrangement, all serialised (the fallback
  of S2). It keeps every arrangement's parameters when the kind is
  switched, writes plain JSON for presets, and lets a prefab override
  one parameter. `SerializeReference` would have given none of the
  three for free, and Control Channels' lost field (its Backlog §4) was
  reason enough not to try. The spike was not run; say so if asked.
- **Correction to §5.9: a template's contact is a touch volume or a
  collision source.** A pointer source comes only through a prefab
  template, which may carry any source; the layout then writes
  nothing to it but `ContactPitch`.
- Unity's analyzer (UAL0010, UAL0013) asks for
  `[NoAutoStaticsCleanup]` on a type with a static field that is not
  read-only. The pitch assembly has no engine reference and so cannot
  carry the attribute: it keeps no static state at all (the table of
  General MIDI names is made on each call).

### 9.2 M2 and M3: the pitch assembly and the library (2026-12-20)

- `Sonosthesia.Instrument.Pitch` (`Runtime/Pitch`, no references, no
  engine): `PitchMath`, `Tuning`, `Scale`, `PitchSet`, `PitchNotation`
  (with `PitchContext`, `ResolvedPitch`, `PitchForm`), `NameTable`
  (General MIDI percussion), `ScalaReader` and `ScaleReader`, a small
  JSON reader, and `Melakarta` (the rule and the 72 names).
- The forms are tried in the order step (`@n`), frequency, cents,
  ratio, note number, note name, degree name, table name. A degree name
  takes `'` for each period up and `,` for each down; case and spaces
  are ignored.
- The library: 14 tunings (`.scl`) and 54 scales (`.scale`, JSON) in
  `PitchLibrary/`, written from one script and each naming its source;
  two `ScriptedImporter`s; `PitchLibrary.asset` lists them all, and the
  72 melakarta are made by rule (`melakarta-NN`). Every file imports
  with no problem. The gamelan tunings are four measured sets of
  Surjodiningrat, Sudarjana and Susanto (1972) as the Database of
  Musical Scales gives them; that database does not say which is
  slendro and which pelog, so the files say the agent named them from
  their number of tones. The four ragas on the 22 shruti are the
  agent's placement (D10), unverified.
- Tests: `Sonosthesia.Instrument.Pitch.Tests` (`Tests/Pitch`, refers
  to the pitch assembly only): 89 passed. Two failures on the first
  run were the tests' own data, not the code (a comment line only is
  a Scala file with an empty description; `3` is the period 3/1).

### 9.3 M4: the gesture map on pitched channels (2026-12-20)

- `GestureMap` copies `pitch` from **any** input schema with a float
  field of that name (what Reactive Geometry Phase 9 needs), else
  finds `ContactPitch` on the object hit, else the default. A mapping
  written for `collision` fits `collision`, its extensions, and
  `pitchedCollision` and its extensions (`GestureMap.Fits`).
- `GesturePitch` is removed; the Phase 1 builder, its scene tests and
  the package's tests use `ContactPitch`. A comment in Link's
  `LinkPitch.cs` still names `GesturePitch`; it is another section's
  package and was left as it is.
- The four scenes of Phase 1 were built again; none refers to the old
  script. Tests: `Sonosthesia.Instrument.Tests.EditMode` 45 passed
  (38, three new tests of M4, four of the dependency rules of D1);
  `Sonosthesia.VirtualInstrument.SceneTests` 28 passed. The four
  captures were looked at: as [Demos](../Demos.md) describes them, the
  bars still giving 60, 62, 64, 67 and 69.

### 9.4 M1: the spikes (2026-12-20)

Results in [Design](../Design.md) §11.4 and §13.

- **S1** (undo, prefab link, a layout in a prefab, a clean scene):
  answered yes by tests of `Sonosthesia.Instrument.Layout.Tests`.
  A change and its rebuild are one undo step, also when a field is
  changed as the Inspector does (the rebuild comes in the next Editor
  update and joins the field's undo group). A prefab template stays
  linked. A scene with a layout, saved, opened and selected, stays
  clean. A layout inside a prefab is made in the prefab's contents; on
  an instance, a slot that goes away cannot remove a child that
  belongs to the prefab, so the Editor's factory deactivates it and
  the layout turns it on again when its slot comes back (added
  children are removed as usual). A script reload is checked on the
  scenes of M9.
- **S2**: answered by design (§9.1); not run.
- **S3** (cost at rest): 128 touch volumes cost 28 µs a physics step
  with no actor, 193 µs with 2 and 831 µs with 10; 128 collision
  sources 5 µs; nothing allocates. A touch volume tests every actor
  with no broad phase: written for Control Channels in
  [Backlog](../Backlog.md) §8, and the practical size (about 100 touch
  elements for two hands) in [Backlog](../Backlog.md) §1. **S3 also found
  that the layout's default channel names, `layout.touch` and
  `layout.strike`, were refused by every hub** (no dot in a channel
  name). They are now `layout-touch` and `layout-strike`, and the
  layout reports a name a hub would refuse.
- **S4** (the Scene view with 128 elements) waits for the Scene view
  tools of M8.
- **S5** (importer assets in a scene and a build): a saved scene with a
  layout depends on `PitchLibrary.asset` and, through it, on every
  `.scl` and `.scale` file, so a build takes them. The build itself
  was not run.

### 9.5 M5 and M6: arrangements, solver, layout (2026-12-20)

- The seven arrangements, the four orders, size by pitch, the control
  points of each arrangement, and the solver with its fallbacks, in
  `Sonosthesia.Instrument.Layout` (`Arrangements`, `LayoutSolver`).
- `PitchedLayout`, `PitchedElement`, `ElementBuilder` and the two
  factories; templates by class, overrides by slot (pose, size, pitch,
  template, muted), the check of channels and the rows to add.
- **An addition to §5.8**: an element is made again when its template
  keeps its name and changes its prefab, shape or kind of contact
  (`PitchedElement.MadeFrom`). Without it, a touch key turned into a
  collision bar kept its touch volume.
- Tests: `Sonosthesia.Instrument.Layout.Tests` (`Tests/Layout`, refers
  to the layout, its Editor assembly, the pitch assembly and the
  channels): 40 passed. Among them: counts, places and stable
  identifiers of every arrangement; no two of 128 slots in one place;
  every order a permutation; the string and bar laws; the fallbacks;
  a raga on the shruti within a quarter tone of the same raga on 12
  steps; JSON round trip; a layout made, moved, narrowed, widened,
  retuned, pinned and overridden, keeping its objects; a rebuild with
  nothing changed writing nothing; undo; a prefab template; a layout
  in a prefab; a clean scene. Two first failures were the tests' own
  (a position compared with itself; a coincidence of positions).
- `LayoutSpikes` (S3, S5) is Explicit.

### 9.6 Hand-over note (M6)

What exists, for whoever builds on it (Reactive Geometry Phase 9, the
scenes of M9, a later phase in VR):

- **A pitch set from a scene's assembly**, with no layout:
  `PitchLibrary library = AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath)`
  in the Editor, or a serialised reference to the asset in a scene;
  then `library.TryGetTuning("shruti-22", out Tuning t, out _)`,
  `library.TryGetScale("raga-yaman-22", out Scale s, out _)`,
  `new PitchSet(t, s, root: 60)`, and `set.Pitch(step)` for each step
  (steps count both ways across periods), or
  `set.StepsBetween(lowest, highest, list)`. A scene's assembly that
  does this refers to `Sonosthesia.Instrument.Pitch` and, for the
  library, `Sonosthesia.Instrument.Layout`; neither refers to sound.
- **Typed pitches**: `PitchNotation.Resolve(text, PitchContext.Of(set))`
  gives a note number or a problem; `PitchNotation.NoteName(note)`
  writes one back.
- **The gesture map** copies `pitch` from any input channel with a
  float field of that name, else finds `ContactPitch` on the object
  hit. `GesturePitch` is gone.
- **A layout** is a `PitchedLayout` with a `LayoutDefinition` and the
  library; in code, `Configure(definition, library)` then
  `Rebuild()`. In the Editor, change it through
  `LayoutEditorHooks.Change(layout, "what", d => ...)` for one undo
  step. Its elements carry `ContactPitch` and a touch volume or a
  collision source on `layout-touch` or `layout-strike`; declare those
  on the hub with the pitched schemas (`WithMissingChannels` gives the
  rows).
- **What differs from this plan**: the data folder is `PitchLibrary/`;
  the octave of middle C is per layout; a template's contact is touch
  or collision (pointer through a prefab); the channel names have no
  dot; a prefab instance's children are deactivated, not removed.

### 9.7 M7 and M8: the Inspector and the Scene view (2026-12-20)

Built in `Sonosthesia.Instrument.Layout.Editor`, as §5.10 says, and
described in [Design](../Design.md) §13.4:

- `PitchedLayoutEditor`, the Inspector in UI Toolkit, with the
  sections *Pitches* (with the pitch table), *Arrangement*,
  *Elements*, *Channels* and *Problems*; `LibraryDropdown`, the search
  of the library grouped by family; `TypedPitchDrawer`, the pitch
  field.
- `PitchedLayoutSceneView`: labels in six modes, the line through the
  elements that play, the roots, the pinned; the tools *Pitched
  Layout* (control points) and *Pin Pitched Element*; the overlay
  *Pitched Layout*.
- Tests in `LayoutEditorTests`: a field changed as the Inspector does
  is made again in one undo step; a scene stays clean when opened and
  selected; a layout in a prefab.

Differences from §5.10, and why:

- **Colours by degree are the layout's**, set on the elements'
  renderers from its colours, not drawn by the Scene view: so they show
  in Play Mode and in a player too.
- **Pin is a toggle in the pitch table** as well as the element's
  tool: on, it fixes the slot's pose where it is now; off, it frees
  it.
- **Labels sit at each element's top front edge**: at the centres, a
  keyboard's ghost keys and their neighbours overlapped. In the degree
  mode a ghost has no label (it has no degree). Decimal cents in a
  tuning's text are shown without trailing zeros (`100.00000` as
  `100`): on a layout with no scale every label was that long (seen in
  S4's capture). A test was added for it (`TuningAndScaleTests`).
- **The undo test waits for the rebuild**, up to 2 s, instead of five
  Editor frames: the rebuild is a delayed call, which a test frame
  did not always reach in five (it failed twice in a row after M9's
  play tests, and passed on waiting).

**Spike S4** (the cost of drawing, `PitchedLayoutSceneTests`): a dome
of 128 elements costs 0.38 ms a repaint with no labels, 2.83 ms with
degree names and 3.01 ms with frequencies; the labels are most of it.
No culling is needed at this size. Table in [Design](../Design.md) §13.4.

**The capture of the Scene view** (rule 11) could not be read from
the screen: `InternalEditorUtility.ReadScreenPixel` reads the main
display, and the Editor's window was on another. The capture renders
the Scene view's camera into a texture and lays over it the Editor's
layer, read from the view's target during its repaint (labels, line,
rings, handles). The tool's handles are drawn into it by the same
method the tool uses. The floating overlay is not in it.

### 9.8 M9: the two scenes (2026-12-20)

- `VirtualInstrumentPhase2Builder` (menu *Sonosthesia > Virtual
  Instrument > Phase 2*) writes `1 Keyboard` and `2 Raga Harp` in
  `Unity/Assets/Scenes/VirtualInstrument/Phase2`, each layout made
  through the same calls as the Inspector (`Configure`, `Rebuild` in
  the Editor's factory, `LayoutEditorHooks.AddMissingChannels`). The
  hub declares only the gesture channel; the layouts add theirs.
- `LayoutPlayer` (in `Demos/`) plays one or more layouts with a
  scripted fingertip: *Press* (each element that plays, in rising
  pitch, up then down) for the keyboard, *Sweep* (a path through the
  elements) for the harp; the mouse presses an element; 1 and 2 choose
  the response, R gives the finger back to the script.
- `PitchedLayoutSceneTests`, eight tests: each scene as built, each
  stepped on the manual clock (the touch's and the gesture's pitches
  are the scale's, in order), each played ten seconds in Play Mode,
  the Scene view of each captured with its tool active, and S4.
- **S1's script reload** (rule 6): with `1 Keyboard` open and its
  layout selected, a clean recompile left the scene clean. The reload
  also showed again Control Channels' fault in `FollowOperation`
  (already in [Backlog](../Backlog.md) §8 from Phase 1): the gesture
  map throws in `OnEnable` and stays unbound, so the scene is silent
  until it is opened again.

Tests on 2026-12-20, the shared windowed Editor on the Mac, through
the Unity CLI: `Sonosthesia.Instrument.Pitch.Tests` 90 passed;
`Sonosthesia.Instrument.Layout.Tests` 40 passed (twice), plus the
explicit `LayoutSpikes` (S3, S5, run at M1); `Sonosthesia.Instrument.Tests.EditMode`
45 passed; `Sonosthesia.VirtualInstrument.SceneTests` 36 passed
(Phase 1's 28, Phase 2's 8). The console holds no new warning from
this section's assemblies; the analyzer's two warnings in Phase 1's
`VirtualInstrumentPhase1Builder.cs` and `PatchResponseTests.cs` are as
before.

Captures, in `Unity/Temp/VirtualInstrument`, all looked at:
`1 Keyboard.png` and `2 Raga Harp.png` (the game view in Play Mode),
`1 Keyboard - Scene view.png`, `2 Raga Harp - Scene view.png` and
`S4 - Scene view.png`; the readings in `1 Keyboard.txt`,
`2 Raga Harp.txt` and `P2-S4.txt`. The keyboard pressed 18 keys in ten
seconds and began 18 notes; the harp reached 40 strings and began 39
notes (the last was reached as the test stopped); none unplayed, no
problem in either.

Not done at M9: the mouse was not tried (no test drives it), and no
one has listened to the scenes but the tests.

### 9.9 Still to do after Checkpoint 2a

M10 (the window: the library with its ruler, the eight presets), M11
(`3 Kit And Bars`, `4 Dome And Grid`; Checkpoint 2b), M12 to M14.
Done: §9.11 to §9.16.

### 9.10 Checkpoint 2a: for the owner

The phase stops here until the owner has tried the two scenes. In the
Editor (one is open on this machine), run *Sonosthesia > Virtual
Instrument > Phase 2 > Create All* first only if the scenes are
missing.

**1. `Unity/Assets/Scenes/VirtualInstrument/Phase2/1 Keyboard.unity`.**
Press Play to hear the finger play C major up and down on the bowed
glass (2 for the breath; the mouse presses a key). Then stop, and
select *Keyboard* (under *Channel Hub* in the hierarchy):

- In the pitch table's *Pitch* column, type a pitch in each notation:
  `3/2`, `+702c`, `440Hz`, `61.5`, `Bb4 -14c`, `@3`, `Mi'`, `Snare`.
  The line under the field says what it resolved to, or why not. An
  empty field clears the override.
- Change the tuning and the scale (the buttons open the library's
  search), the root (`D4`, `293.66Hz`), the range.
- In the Scene view, with the *Pitched Layout* tool, drag the handle
  (the width of a key). Change the labels in the overlay.
- Select one key, move it with its tool (it is pinned), then change
  the scale again: the pinned key stays where it was put.
- Undo each change: one step each.

**2. `Unity/Assets/Scenes/VirtualInstrument/Phase2/2 Raga Harp.unity`.**
Press Play: a plectrum runs up raga Yaman on the 22 shruti (left),
then on 12 equal steps (right), on the plucked string (2 for the
struck bar). Listen for the difference, mostly on Ga, tivra Ma, Dha
and Ni.

**What the tests and captures already say**: §9.8. Both scenes play
every element their script reaches, at the element's pitch; the Scene
view draws the labels, line and handles (captures looked at); the
scenes stay clean when opened, selected and across a script reload.

**If a scene is silent after a script reload**, open it again: the
gesture map's fault in Control Channels (§9.8).

**The questions** (§7): Is the pitch field clear? Which tunings and
ragas sound wrong? What does the Scene view lack?

### 9.11 Checkpoint 2a passed (2026-12-20)

The owner: "Checked scenes, all ok. Screen recording rights have been
granted for VS Code and Unity Hub. Resume and complete Phase." Read as
the checkpoint passed with nothing to change, and as the word to build
M10 to M14 without stopping at Checkpoint 2b, as Link's Phase 3 did
at its second checkpoint: Checkpoint 2b is in [Backlog](../Backlog.md)
§1 as an owner's check, with the judgement of M14. With screen
recording allowed, `screencapture` of the Editor's windows was used
from here for the window and the Inspector.

### 9.12 M10: the window, the presets, the templates (2026-12-20)

- **The window** *Sonosthesia > Virtual Instrument > Pitched Layouts >
  Window* (`PitchedLayoutWindow`, UI Toolkit), two pages:
  - *Library*: a search (name, id, family, source) and a family
    filter; the tunings above the scales; the chosen one's title,
    size, family, description and source; a **ruler** of one period
    that draws every 100 cents in grey (the 12 equal steps of an
    octave), the tuning's degrees in blue and the scale's in orange
    with their name and cents and the cents from the nearest equal
    step; *Use On The Selected Layout* (one undo step). A scale of
    another size than the tuning is set aside with a reason; choosing
    a scale whose size the tuning lacks takes the scale's tuning.
  - *Presets*: the presets of the project (the package's eight first),
    each with its arrangement, number of elements, tuning, scale and
    templates read from its solve; *Make In The Open Scene* (under the
    selection, at the Scene view's pivot, its channels added to the
    hub above it; one undo step) and *Save The Selected Layout As A
    Preset…*.
- **Presets** are `LayoutPreset` assets (a title, a description, a
  whole definition, no overrides). The eight are made by code
  (`LayoutPresets`, in the runtime, so a run-time tool can make them
  too) and written to `PitchLibrary/Presets` by *Write Presets*, which
  keeps their GUIDs; a test fails when an asset differs from its code.
  The keyboard (two octaves of C major), the marimba (15 bars, the
  bar's law), the harp (15 strings bent 70°, the string's law), the
  handpan (D minor, nine pads in a ring around one), the grid in
  fourths (8 × 4, chromatic), the spiral (three octaves), the dome
  (slendro, 15 pads facing in) and the drum kit (eight pieces placed
  by hand, each named by its General MIDI drum).
- **The five templates** (`ElementTemplates`): key, bar, string, pad,
  drum head; the Inspector's *Elements* section adds one in a click.
- **A cylinder's collider is its mesh**, convex, no longer Unity's
  capsule: on a flat cylinder (a drum head, a cymbal) the capsule is a
  ball, which struck or touched nowhere near the drawn shape. An
  element made before is made again (its `MadeFrom` changed), so
  `2 Raga Harp` was built again; its tests pass.
- **`PitchedLayout.Change` and `Replace`**: the one way in for code
  and a run-time tool (§5.11). In Play Mode the Editor's hooks make the
  layout again with the run-time factory (no undo).

Captured with `screencapture` and looked at: the window's library
(pelog bem on the Udan Arum pelog: the five degrees at 0, 140, 264,
678 and 787 cents, each with its distance from 12 equal steps) and its
presets page (the drum kit). The eight presets made side by side in a
scratch scene, captured in the Scene view and looked at.

### 9.13 M11: the two last scenes (2026-12-20)

- **`3 Kit And Bars`**: the drum-kit and marimba presets as they ship,
  both struck (`layout-strike`, of the pitched collision schema), the
  default collision mapping of Phase 1 and the struck bar (2: the
  plucked string). `LayoutDropper` (in `Demos/`) lets four mallets
  fall 25 cm onto the elements, one every 0.4 s: a groove on the kit
  by the pieces' names, then the marimba up and down. A click drops a
  mallet on an element.
- **`4 Dome And Grid`**: the dome preset (slendro, 15 touch pads
  facing its centre), played by `LayoutPlayer`, which now presses each
  element along its own up (a key's is the world's, a pad of a dome
  faces the centre). `LayoutSwitcher` changes the layout at the end of
  each run: dome, spiral, ring, grid, then another pitch set (slendro,
  pelog bem, pelog barang, the major pentatonic on 12 equal steps) and
  another range (15, 20, 10 steps). Space, S, W change them by hand, A
  stops the changes. `LayoutPlayer` starts its run again when its
  layout is made again.
- **Found**: a mallet with *Continuous Speculative* detection began a
  collision stream on the bars beside the one it struck (bars 1 cm
  apart; the speculative contacts reach the collision callback, and
  the source's minimum impulse is 0): 26 strikes for 10 mallets on the
  marimba, none extra on the kit, whose pieces are far apart. The
  mallets are *Continuous* (swept); then each drop makes one strike.
  Written to Control Channels' backlog (§4). The mallets are also put
  away 0.3 s after they are let go, before their bounce can fall back:
  the bars have no physics material, so the bounce is the mallet's 0.6
  averaged with 0, and the second strike came at about 0.36 s.
- Tests, `KitAndDomeSceneTests` (seven): each scene as built; the dome
  stepped on the manual clock (every pad pressed along its up, the
  touch's and the gesture's pitch the pad's, up and down); scene 3
  played 12 s (the kit struck in the groove's order, once a drop; each
  strike at the pitch of the element the mallet fell on; a note for
  each); M12 (§9.14); no `Update` in the layout or its elements; the
  Scene view of both captured with the tool active.

Captures looked at: `3 Kit And Bars.png` (the overlay with the kick's
strike; the kit and the marimba), its Scene view (the names, the move
handle of each piece; the name beside each piece's handle was drawn
twice and is now drawn once), `4 Dome And Grid.png` (the dome from
outside, the finger on a pad) and `4 Dome And Grid - grid.png` (the
same pads as a grid), its Scene view (degree names, the line, the
dome's radius and cap). The game view of this Editor is about 4:3; the
cameras are set for it.

**Checkpoint 2b was not held** (§9.11): the owner's check is in
[Backlog](../Backlog.md) §1.

### 9.14 M12: a layout changed while a scene plays (2026-12-20)

`M12_TheDomeIsChangedWhileItPlaysAndNothingLeaks`, in Play Mode on
`4 Dome And Grid`: ten changes through `LayoutSwitcher` (so through
`PitchedLayout.Change`), each followed by 100 frames in which the
finger plays on. After each change: as many elements as slots, no
other child, each `ContactPitch` its slot's pitch, and the scene's
objects the others plus the elements (no object leaked). Every touch
carried the pitch of an element as the layout then was. 41 pads
pressed, 41 touches, 42 notes, none unplayed, no problem.

**Found and fixed**: a pad made while the scene played (a wider range)
was switched on before the layout gave its touch source its channel,
so the source bound in `OnEnable` to its default channel, `touch`,
which the hub does not declare, and the hub warned. `Apply` switched
an inactive element on at its start; it now does so last, after the
sources are set, and in Play Mode a new element is made inactive. The
test now fails on a channel warning or error logged during the
changes; it passes with none.

Allocation in the 900 frames between changes, the overlay off
(*GC Allocated In Frame*, every thread): every frame allocates,
median 8.6 KB. The same frames with the whole scene switched off
allocate a median of 10 KB: the Editor in Play Mode allocates that
much by itself, so this measure cannot show the scene's zero. What
shows it: the layout and its elements have no `Update`, `LateUpdate`,
`FixedUpdate` or `OnGUI` (a test), and the touch step allocates
nothing (S3, measured again below). Allocation in a player is in the
backlog.

### 9.15 M13: the cost of making a layout again (2026-12-20)

`LayoutCostTests` (explicit, category `InstrumentPerformance`): a dome
of 128 touch pads, Edit Mode, median of 7 runs; allocation the least
of the runs:

| Change | Editor factory, ms | KB | Run-time factory, ms | KB |
| --- | --- | --- | --- | --- |
| Made the first time | 122.8 | 1271 | 9.4 | 439 |
| Nothing changed | 0.87 | 123 | 0.85 | 123 |
| Another scale (retuned, ghosts) | 1.00 | 135 | 0.95 | 135 |
| Another tuning (every pitch) | 0.94 | 126 | 0.88 | 126 |
| Another arrangement (dome to grid) | 181.9 | 867 | 5.4 | 263 |
| A narrower range (128 to 100) | 23.7 | 343 | 0.78 | 111 |
| A wider range (100 to 128) | 146.4 | 592 | 2.7 | 189 |
| Solved only | 0.27 | 77 | 0.26 | 77 |

The Editor's factory is slow where objects are made or moved: it
records each for undo. In a player, a change of arrangement is a few
milliseconds. Every rebuild allocates at least 120 KB, most of it in
the solver: nothing for a change made by hand, too much for a handle
dragged in VR, which would rebuild at every frame (backlog).

**S3 measured again.** Its first report said 0 bytes a step, read
from `GC.GetAllocatedBytesForCurrentThread`, which returns 0 in this
Editor whatever is allocated (checked: 0 after allocating 100 KB).
The spike now reads *GC Allocated In Frame* through `LayoutProbe`, as
the channels and procgeo tests do: 30, 201 and 889 µs a step for 128
touch volumes with 0, 2 and 10 actors near, 5.3 µs for 128 collision
sources, and 0 bytes a step (10 actors: 1.8 bytes a step over 500
steps, likely the Editor's other threads).

### 9.16 M14: the close (2026-12-20)

- This plan moved to `Done/`; [Design](../Design.md) §2, §11.4 and
  §13, [Demos](../Demos.md) §1, §6 to §9, [Backlog](../Backlog.md)
  and [Overview](../Overview.md) brought up to date; the root
  `AGENTS.md` and `Unity/AGENTS.md` given the assemblies, the
  folders and the test counts.
- For Control Channels, in its backlog: the speculative contact
  (§9.13, a new item in its §4), the touch broad phase as S3 measured
  it (added to its item in §5), and `FollowOperation` met again (its
  item in §4).
- **Not built**: the Inspector does not list what reads each channel
  (§5.9: "where the hub's public interface allows it"). The hub lists
  its channels, not their listeners; the layout shows the channel's
  row and its problems. In the backlog.
- Last runs, after the fix of §9.14: the four test assemblies of
  §9's summary, with no warning in the console; the Phase 1
  materials that the test runs rewrite (URP's `_Color`) put back with
  git, as at M9.

