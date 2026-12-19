# Control Channels - Phase 7: Pitched Contacts

A proposal for a small phase of Control Channels: one component that
gives an object a pitch, three contact schemas that carry it, and the
three sources writing it when a stream begins.

**Status: written on 2026-12-19, not started.** It is a **prerequisite
of [Virtual Instrument Phase 2](../VirtualInstrument/Phase2-PitchedLayouts.md)**,
whose tools make many objects that each have a pitch. It is numbered 7
so that Phase 4 (notes) and Phase 5 (a graph) keep their numbers;
neither has a plan, and this phase does not wait for them. It waits
for the owner, to confirm or change the defaults of §2.2 and to say
that it may start.

It is also the answer to a question that Link's Phase 3 left open
([its plan](../Link/Done/Phase3-ChannelsAndRouting.md) §2.4, O2: who writes
the pitch of a pitched channel). That plan preferred the sources of
this section; with no answer it built an operation in its bridge
package.

This document is written for the agent who will do the
implementation. Read these first:

- [Overview.md](Overview.md), and in [Design.md](Design.md): §4 (the
  data model and the schemas), §10 (sources and the interaction
  layer), §16 (invariants) and §17 (testing).
- [Done/Phase6-ContactDetail.md](Done/Phase6-ContactDetail.md) §9.8:
  how that phase added fields to the same sources.
- `Link/Specs/Channels.md` §2: the pitched schemas as specified. This
  phase must match it.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).

## Contents

1. [What phase 7 delivers](#1-what-phase-7-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 7 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline | M0 |
| B | The pitch component, the three schemas, the three sources | M1, M2 |
| C | One scene, the earlier scenes checked, the close | M3, M4 |

**Why.** Three packages each need the pitch of the object a contact
met. Virtual Instrument has `GesturePitch`, Link's bridge has
`LinkPitch`, and both find it the same way, from a stream's `source`
through the registry of endpoints. The pitched schemas are registered
by Link's bridge, and their `pitch` is written by an operation that
copies a whole channel to add one field. A fixed field can be set
only when a stream begins, and the source is what begins it.

**Done when:**

1. One component gives an object a pitch, in the interaction package
   (M1).
2. The schemas `pitchedPointer`, `pitchedCollision` and
   `pitchedTouch` are schemas of the core, with the fields and the
   order that `Link/Specs/Channels.md` §2 gives (M1).
3. A pointer, collision or touch source on a channel of a pitched
   schema writes the pitch of its target at the begin of each stream;
   on a channel of a plain schema it writes what it wrote before (M2).
4. Nothing in a source allocates per step, as before (M2).
5. Link's bridge package still passes its tests, with the one change
   of rule 2 (M2).
6. One scene shows it, built by code and opened by tests, and the
   twenty-one earlier scenes pass their tests (M3).

Not in phase 7, and not to be started: anything of Phase 4 or
Phase 5; tunings, scales and note names (Virtual Instrument Phase 2);
a pitch worked out from a position; any change to a signals package or
any dependency on the sound engine; the removal of `LinkPitch`,
`LinkPitchOperation` or `GesturePitch` (§5.4).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

| Question | Decision |
| --- | --- |
| Where the pitch component and the pitched schemas live | **In the channels packages**, built in a small phase of this section before Virtual Instrument Phase 2. The sources write `pitch` |
| What becomes of the three parts that did this before | `GesturePitch`, `LinkPitch` and `LinkPitchOperation` **retire**. §5.4 says which section removes each, and when |
| When it starts | **Not yet: documents only** until the owner says |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default |
| --- | --- | --- |
| D1 | The number and the name | Phase 7, "Pitched Contacts" |
| D2 | The component | `ContactPitch`, in `com.sonosthesia.channels.interaction` beside `ContactProfile`: one float, a note number with fractions allowed, from 0 to 127 (60 is middle C). It holds no note name, scale or tuning: those are Virtual Instrument's, which writes the number |
| D3 | Which component a stream takes | The nearest enabled `ContactPitch` on the source's object or above it, read at each begin, so that a pitch changed while a scene runs is heard at the next contact. This is how the two earlier components are found |
| D4 | A target with no pitch | The source's own `defaultPitch`, a new setting of each of the three sources, 60 by default |
| D5 | The schemas | Built from the plain schema each time: every field in its order, then `pitch`, fixed, a float, last. A field added to a plain schema later is therefore in its pitched schema too |
| D6 | A reader of a plain schema | `ContactPitch.TryFind(endpoint identifier)` gives a consumer the pitch of a stream's `source`, as `GesturePitch.TryFind` does today |
| D7 | The scene | One, `1 Pitched Targets`, under `Unity/Assets/Scenes/ControlChannels/Phase7` |
| D8 | Checkpoints | None. The owner's check is at the close |

## 3. Rules

1. **Work only on** `Unity/Packages/com.sonosthesia.channels` and
   `com.sonosthesia.channels.interaction`, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, and the lines about
   this section in the two `AGENTS.md` files.
2. **One exception, from the owner's decision of §2.1.**
   `LinkPitchedSchemas` in `com.sonosthesia.link.channels` registers
   schemas of the same three names, and the core refuses a second
   schema of a name. In the change that adds the schemas to the core,
   that class is made to return the core's schemas and to register
   nothing. Nothing else of Link's is touched. **Ask the owner before
   making this change**: Link's Phase 3 was in progress on 2026-12-19,
   with its notes work not yet committed.
3. **Fields are added. None is renamed, removed or given another
   meaning.** A channel of a plain schema has the row it had.
4. **Channels and Control Signals stay separate**, and no channels
   package depends on the sound engine. `ChannelsDependencyTests`
   passes.
5. **No allocation per step** in a source, in steady state.
6. **Tests need no person and no device.**
7. **Look at every scene's capture**, not only its test result.
8. **One Editor.** Never start a second one on `Unity/`. Keep the
   project compiling at every step.
9. **Git.** Work on `dev`. Commit or push only when asked.
10. **Documents with the work.** `Design.md` and `Demos.md` are
    updated when a milestone is built, and the log of §9.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15). Unity 6000.7.0f1, one project in `Unity/`; the CLI is `~/.unity/bin/unity` |
| The sources | `PointerChannelSource`, `CollisionChannelSource` and `TouchSource` each ask their channel's schema for a handle to every field they know, and write a field only when its handle is valid. A new field is therefore one handle and one write |
| The schemas | `pointer`, `collision` and `touch` are in `ChannelSchemas`, in the core. `ChannelSchemas.Register` refuses a second, different schema of a name already registered |
| Link's bridge | `LinkPitchedSchemas` builds the three pitched schemas from the plain ones and registers them when the Editor loads and at `SubsystemRegistration`. `LinkPitchOperation` follows a plain channel and writes a pitched one, with the pitch of a `LinkPitch` |
| Virtual Instrument | `GesturePitch` in `com.sonosthesia.instrument`; its gesture map calls `GesturePitch.TryFind` at each begin |

## 5. Design fixed for this phase

### 5.1 The component

`ContactPitch`, as D2 to D4 and D6. It has a `Configure(float)` for
builders and tests, as `ContactProfile` has.

### 5.2 The schemas

| Schema | Is | Adds |
| --- | --- | --- |
| `pitchedPointer` | `pointer` | `pitch`, fixed, a float, last |
| `pitchedCollision` | `collision` | `pitch`, fixed, a float, last |
| `pitchedTouch` | `touch` | `pitch`, fixed, a float, last |

`pitch` is a note number and may have a fraction. It is the pitch of
the target: the pad, the touch volume, or the body that carries the
collision source.

### 5.3 The sources

Each of the three takes a handle to `pitch` with its other handles.
At a begin, when the handle is valid, it writes the pitch of D3, or
its `defaultPitch`. It counts the streams that took the default, for
its Inspector.

### 5.4 What retires, and who removes it

| Part | Section | When |
| --- | --- | --- |
| The registration in `LinkPitchedSchemas` | Link | In this phase, by the exception of rule 2 |
| `GesturePitch` | Virtual Instrument | In that section's Phase 2: its gesture map reads `pitch` from a pitched channel, and calls `ContactPitch.TryFind` for a plain one |
| `LinkPitch` and `LinkPitchOperation` | Link | By Link, in its Phase 3 or after it. Until then they work as before: the operation's output channel is now of the core's schema, which has the same fields. This phase writes the item for Link's backlog at its close |

### 5.5 Tests

| Where | What |
| --- | --- |
| Edit Mode, core | The three schemas: each field of the plain schema at its place, `pitch` last, fixed, a float |
| Edit Mode and Play Mode, interaction | Each source on a pitched channel: the pitch of a target that has one, of a target whose parent has one, the default for a target with none, and a pitch changed between two contacts. Each source on a plain channel: the tests of phases 1 to 6, unchanged |
| Edit Mode, allocation | The three sources over 120 steps on pitched channels, counted in frames that allocate |
| Link's bridge | `Sonosthesia.Link.Channels.Tests.EditMode`, run and not changed |
| Play Mode | The scene, ten seconds, with its capture and readings |

### 5.6 The scene

`1 Pitched Targets`, under `Unity/Assets/Scenes/ControlChannels/Phase7`,
by `ControlChannelsPhase7Builder`. Three rows of five targets, each
target with a `ContactPitch`: pads read by a scripted pointer, touch
volumes entered by a scripted actor, bars struck by falling bodies.
Each row writes a channel of its pitched schema. Each target shows its
pitch, and flashes with the pitch read from the stream. Channels
packages alone.

## 6. Milestones

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the three sources, `ChannelSchemas` and Link's `Runtime/Interaction` as they stand. Run the section's test assemblies and Link's bridge tests, and record what passes. Ask the owner about rule 2. Correct this plan |
| M1 | B | `ContactPitch`. The three schemas in the core, and the change to `LinkPitchedSchemas` in the same step |
| M2 | B | The three sources write `pitch`, with their tests. **Hand-over note for Virtual Instrument Phase 2** |
| M3 | C | The builder, the scene, its tests, [Demos](Demos.md). The twenty-one earlier scenes: their tests run and their captures looked at |
| M4 | C | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given what changed, and the item of §5.4 written for Link |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D8. Say that the phase may start, and that Link's bridge may be changed as rule 2 says |
| M4 | Open `1 Pitched Targets`: does each contact show the pitch of what it met. Say whether Virtual Instrument Phase 2 may start on it |

## 8. Working method and hand-over

- Work the milestones in order. The work does not wait for an answer
  after M0 unless a rule says to ask.
- The hand-over note of M2 is written in §9 for the agent building
  Virtual Instrument Phase 2: the component and its calls, the
  schemas' names, the sources' new setting, and what differs from this
  plan.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

Nothing yet.
