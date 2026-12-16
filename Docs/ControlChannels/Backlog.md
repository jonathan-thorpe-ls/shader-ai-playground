# Control Channels - Backlog

The work planned for Control Channels and the candidates after it,
highest priority first. When an item is taken up it moves into a phase
plan and leaves this file; when a phase finishes, what it left open is
added here.

Rewritten on 2026-12-16, the day the section started, after the owner
separated channels from Control Signals. Nothing is built. Sources:
"Study" is [Done/Preliminary.md](Done/Preliminary.md); "Design" is
[Design.md](Design.md); "P1" to "P3" are the phase plans; "the first
design" is the design and the three plans as committed at `05cffa0`,
which git keeps.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next, after the phases](#4-p1-next-after-the-phases)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

Nothing is built, so nothing waits to be seen or heard. Each phase
plan lists its checks in its §7, and the milestone that names one adds
it here.

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed.

| What | Where | Note |
| --- | --- | --- |
| The fifteen defaults of Phase 1 | [P1](Phase1-ChannelCore.md) §2.2 | Among them: 16 strands at start and 1024 at most, doubling (D3); the lowest free strand first (D4); the section's own field types (D6); the core ships no general handlers (D10) |
| The fifteen defaults of Phase 2 | [P2](Phase2-OperationsAndSignalsBridge.md) §2.2 | Among them: an operation is a component and a derived channel a row of the hub (D1); what *Map* can express (D5); the three forms of the bridge (D9); the bridge goes without what the public API of Control Signals does not offer (D12) |
| The nine defaults of Phase 3 | [P3](Phase3-InteractionAndR3.md) §2.2 | Among them: how R3 is installed (D1); XR code in a channels package (D5); which XR packages, and for the desktop only (D6) |
| The cut into five phases, and notes before the graph | [Design](Design.md) §20.7 | The owner said the core comes first, the graph later, and that parity may come after Phase 3. The rest is the planner's |
| The six packages | [Design](Design.md) §3 | The owner decided a core, a bridge, an R3 adapter and extension packages; the cut into six is the planner's |
| Three plans at the section root, two of them not started | This folder | The structure of `AGENTS.md` keeps "the plan of the phase being built" at the root. `Docs/ModelImporter` has the same unconfirmed case |
| The first three plans were replaced, not moved to `Done/` | This folder | They were never started, so they are no log of work. Git keeps them at `05cffa0`, and [Design](Design.md) §20.2 records what they showed. The plans have new file names; phase numbers 1 to 3 are kept |
| What a synthesizer voice consumer depends on | [Design](Design.md) §11.4, §20.12 | The owner said of the first design that Sound would depend on Signals by then. With the separation the consumer needs channels and the sound engine only |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: The channel core](Phase1-ChannelCore.md).** The table that grows, the life cycle, the hub, listeners, handlers and the stream pool, the sequencer, pointer and collision sources, five scenes. No other Sonosthesia package | Planned on 2026-12-16. The plan to build next; not started |
| 2 | **[Phase 2: Operations, and the bridge to Control Signals](Phase2-OperationsAndSignalsBridge.md).** *Map*, *Envelope*, *Smooth*, *Admit*, *Merge*, *Split* in the core; `com.sonosthesia.channels.signals` with *Channel Signals*, *Stream Signals* and their nodes; seven scenes | Planned. Starts after Phase 1 |
| 3 | **[Phase 3: Interaction, XR and the R3 adapter](Phase3-InteractionAndR3.md).** Endpoints, gates, groups, kill zones, touch volumes; hands and controllers; the R3 adapter; seven scenes | Planned. Starts after Phase 2 |
| 4 | **Phase 4: Notes.** No plan yet; it is written when Phase 3 ends. A package `com.sonosthesia.channels.midi` over `jp.keijiro.rtmidi` with scripted ports for tests; the `note` schema (pitch in MIDI note numbers with fractions, the 0 to 1 values, bend in semitones); MIDI and MPE note sources (the same key twice is two streams; a note-off ends the oldest); MIDI and MPE outputs as listeners (every note that starts, stops; the MPE output gives each stream a member channel and holds 15); the *Arpeggio* operation (a schedule of derived streams per held stream, at times that do not depend on the frame rate, parents kept); the 1.x instrument mappings as chains of *Map*; `Aftertoucher` and the spawn packages; and an account of every runtime type of the 1.x channel and interaction packages and of those built on them, `sculpt` and `visualflow` included, as ported, replaced or left out with the reason. No test opens a real MIDI port | To plan. The notes half of the first design's third plan (`Phase3-ChannelWiresAndNotes.md` §5.5 to §5.11 at `05cffa0`) is a text to start from; its graph nodes are not |
| 5 | **Phase 5: A graph for channels.** No plan yet. An editor graph of this section's own, in which a wire is a channel and a node an operation, a source or a consumer; drawing it declares what a hub and its operation components hold by hand, and the same operation code runs it. It starts with spikes on what Graph Toolkit allows | To plan, against the operations and consumers that exist by then. Direction in [Design](Design.md) §14 |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **The synthesizer's voices as a consumer.** A strand is a voice: a begin with its offset is a note start at a sample frame, a fixed field its pitch, changing fields its per-voice offsets, the end its release | A package that depends on channels and on the sound engine. That dependency between areas is the owner's decision (§2). It needs the per-voice offsets of Sound Phase 4 | Study §5 (S1), §12.2; Design §11.4 |
| **Notes from an XAS file as a channel.** A source that is a function of the time: the table follows the playhead, so it scrubs where a live channel does not | Needs a rule that gives a note the same strand whether it is reached by playing or by a seek (study spike K5), and a clock to follow. `com.sonosthesia.xas` (the readers) has no dependency on signals, so the package can depend on it and on channels alone | Study §5 (S3), §12.1 |
| **What Phase 4's account of 1.x leaves unported** | Filled by that phase | §3 item 4 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Operation parameters that vary: an arpeggio whose rate follows the music, a range set by another stream | Constants in Phase 2. A parameter read from a channel fits the core; one read from a signal would come through the bridge | P2 D4 |
| A library of general stream handlers in the core (transform, material property, light, particle burst) | Phase 1 ships the contract and the scenes' own handlers. Decide after Phase 2, when it is known how much the bridge's graph per stream covers | P1 D10; Design §11.1 |
| A signal graph that writes a channel | Not in the bridge of Phase 2. The public `TryGetOutput<T>(name)` of a target reads an output by name; whether that is enough without a lookup per frame is to be found out | Design §12.4 |
| *Delay*: every begin, end and value of a channel later by a fixed time | Needs a bounded history of values per stream. Not a 1.x feature | P2 D8 |
| A schema authored as an asset | Schemas are made in code; a hub row can add fields as text | P1 D9 |
| Quantising streams to a beat | Needs musical time, which an XAS 2 file provides | Study §10.1 |
| A burst per stream in Visual Effect Graph | A handler, or a slot through the bridge; Control Signals has no such slot yet. Particle systems are used meanwhile | Design §18 |
| Gestures written on the R3 adapter: sequences, two-hand shapes | The recognition belongs to XR Interaction; the adapter is what they would be written on | Design §13 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| A log of every update of a field, for a consumer that needs more than one value per frame | Nothing planned needs it | Design §20.11 |
| Giving memory back: a table or a pool that shrinks on request | The owner asked that allocated space stay for reuse; a scene change may want it back | Design §4.3 |
| MIDI output at the event's time within the frame | Needs a scheduler on a thread of its own | Design §19 |
| MIDI clock, MIDI files, control surfaces | Beyond what a note needs | §3 item 4 |
| Recording a performance from a channel onto a Timeline, where it becomes a file source | The owner decided that live channels do not scrub; a recording would | Study §12.2 |
| Channels over a network | Fields are plain data, so a stream can be sent | Study §3.1 |
| A hub that lasts across scenes | 1.x used `ScriptableChannel` for this | Study §3.2 |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- **Strands as lanes of the Control Signals graph**, with or without
  changes to that library. This was the first design. The owner
  rejected it on 2026-12-16 ([Design](Design.md) §20.2). The bridge's
  *Channel Strands* node keeps a small, optional form of it, with its
  limits stated.
- A third signal kind in the executor of Control Signals. Rejected
  with the above.
- Merging the channels core into `com.sonosthesia.signals`. The owner
  mentioned it for the first design; the separation rules it out.
- A channel whose strands are found by a key (one strand per piano
  key) in place of the first free one.
- Haptics as a consumer of touch streams.
- A channel view in the Game view, for demos and for debugging on a
  device.

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change. What the bridge's spikes find missing in the
public API of Control Signals (P2 M6) is added here.

- **Control Signals: the allocation tests may prove nothing.** They
  measure with `GC.GetAllocatedBytesForCurrentThread`
  (`ControlSourceTests`, `ControlLaneTests`, `ControlShapingTests`,
  `ControlRouteGroupTests`, the slot tests, `Xas2EditorTests`).
  Reactive Geometry found that this counter returns 0 in this Editor
  whatever is allocated, and measures with the profiler counter *GC
  Allocated In Frame* instead (its [Design](../ReactiveGeometry/Design.md)
  §13.1). Not verified for the Control Signals tests: one deliberate
  allocation inside one of them would settle it. Invariant 2 of
  Control Signals rests on these tests.
- **Control Signals: two operations this section no longer brings.**
  The first design would have added a *Gate Envelope* (sustain held by
  an open gate, which the Control Signals backlog already lists as an
  idea) and a *One Euro* filter to that library. Channels now has both
  as operations of its own. Whether the signal graph should have them
  too is that section's question.
- **XR Interaction** has an overview and no plan. Phase 3 of this
  section builds hands and controllers as touch actors in a channels
  package; that overview is not edited by it. The owner may want a
  line there.
- **Sound.** A voice consumer no longer needs the sound engine to
  depend on Control Signals (§2, §4).
