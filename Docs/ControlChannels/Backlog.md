# Control Channels - Backlog

The work planned for Control Channels and the candidates after it,
highest priority first. When an item is taken up it moves into a phase
plan and leaves this file; when a phase finishes, what it left open is
added here.

Written on 2026-12-16, when the section started. Nothing is built.
Sources: "Study" is [Done/Preliminary.md](Done/Preliminary.md);
"Design" is [Design.md](Design.md); "P1" to "P3" are the phase plans.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [The phases planned](#3-the-phases-planned)
4. [P1: next, after the three phases](#4-p1-next-after-the-three-phases)
5. [P2: soon](#5-p2-soon)
6. [P3: later](#6-p3-later)
7. [P4: ideas](#7-p4-ideas)
8. [For other sections](#8-for-other-sections)

## 1. Checks only the owner can make

Nothing is built, so nothing waits to be seen or heard. Each phase
plan lists its checks in its §7, and the milestone that names one adds
it here.

## 2. Decisions to confirm

The plans were written with these defaults. None is confirmed.

| What | Where | Note |
| --- | --- | --- |
| The sixteen defaults of Phase 1 | [P1](Phase1-StreamsAsLanes.md) §2.2 | Among them: updates of a field collapse to one value per frame (D2); schemas are made in code (D8); the two packages of the phase (D1) |
| The twelve defaults of Phase 2 | [P2](Phase2-StrandsAndInteraction.md) §2.2 | Among them: how a strand's state is reset, which changes the compiled graph format (D1); how R3 is installed (D5); XR code in a channels package (D9); which XR packages, and for the desktop only (D10) |
| The thirteen defaults of Phase 3 | [P3](Phase3-ChannelWiresAndNotes.md) §2.2 | Among them: operations on streams run on tables beside the executor (D2); a MIDI package that does not use the sound section's (D7); no real MIDI port in tests (D11) |
| Three plans at the section root, two of them not started | This folder | The structure of `AGENTS.md` keeps "the plan of the phase being built" at the root. `Docs/ModelImporter` has the same unconfirmed case |
| The five packages | [Design](Design.md) §3 | The owner decided a core package and extension packages; the cut into five is the planner's |
| One MIDI package for the repository | P3 D7 | `com.sonosthesia.sound.midi` has a parser and input code bound to the synthesizer. Phase 3 writes its own. Sharing one would change the sound section |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: Streams as lanes](Phase1-StreamsAsLanes.md).** The channel, the hub, channels in the graph as lanes with no change to Control Signals, the sequencer, pointer and collision sources, one object per stream, five scenes | Planned on 2026-12-16. The plan to build next; not started |
| 2 | **[Phase 2: Strands in the builder, and interaction](Phase2-StrandsAndInteraction.md).** Strand reset, *Gate Envelope* and *One Euro* in Control Signals; the R3 adapter; endpoints, gates, groups, touch volumes; hands and controllers; nine scenes | Planned. Starts after Phase 1 |
| 3 | **[Phase 3: Channel wires and notes](Phase3-ChannelWiresAndNotes.md).** A channel as one wire, a graph that writes a channel, limit, admit, merge, split, delay, arpeggio; MIDI and MPE in and out; the account of every 1.x type; eight scenes | Planned. Starts after Phase 2 |

## 4. P1: next, after the three phases

| Item | Note | From |
| --- | --- | --- |
| **The synthesizer's voices as a consumer.** A strand is a voice: a begin with its offset is a note start at a sample frame, a fixed field its pitch, changing fields its per-voice offsets, the end its release | Waits for Sound to depend on Control Signals (owner, 2026-12-16) and for the per-voice offsets of Sound Phase 4. Its touch surface and its voice swarm are then graphs on a channel | Study §5 (S1), §12.2; Design §11.5 |
| **Notes from an XAS file as a channel.** A source that is a function of the time: the table follows the playhead, so it scrubs where a live channel does not | Needs a rule that gives a note the same strand whether it is reached by playing or by a seek (study spike K5). A package that depends on `com.sonosthesia.signals.xas` | Study §5 (S3), §12.1 |
| **What Phase 3's account of 1.x leaves unported** | Filled by P3 M13 | P3 §5.11 |
| **`sculpt` and `visualflow`.** Both depend on channels in 1.x and neither was read by the study | P3 M13 reads them | Design §16 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Operation parameters driven by signals: an arpeggio whose rate follows the music | Constants in Phase 3 | P3 D5 |
| Quantising streams to a beat | Needs musical time, which an XAS 2 file provides | Study §10.1 |
| A schema authored as an asset, with a node that reads its fields | Schemas are made in code in Phase 1; Graph Toolkit cannot fill a dropdown from an asset | P1 D8 |
| Skipping the copies of free strands, or a run-time loop over lanes | Phase 2 M5 measures and proposes. The loop is already in the Control Signals backlog | Design §9.2, §17 |
| A burst per stream in Visual Effect Graph | No slot for it yet; in the Control Signals backlog. Particle systems are used meanwhile | Design §16 |
| Gestures written on the R3 adapter: sequences, two-hand shapes | The recognition belongs to XR Interaction; the adapter is what they would be written on | Design §12 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| A log of every update of a field, for a consumer that needs more than one value per frame | Nothing planned needs it | Design §18.8 |
| More than 64 strands | Beyond the limit of lanes; a buffer, as for wide signals | Design §17 |
| MIDI output at the event's time within the frame | Needs a scheduler on a thread of its own | P3 D12 |
| MIDI clock, MIDI files, control surfaces | Beyond what a note needs | P3 §1 |
| Recording a performance from a channel onto a Timeline, where it becomes a file source | The owner decided that live channels do not scrub; a recording would | Study §12.2 |
| Channels over a network | Fields are plain data, so a stream can be sent | Study §3.1 |
| A hub that lasts across scenes | 1.x used `ScriptableChannel` for this | Study §3.2 |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- A third signal kind in the executor, in place of operations on
  tables. Rejected for now ([Design](Design.md) §18.9); Phase 3's
  spikes may reopen it.
- A channel whose strands are found by a key (one strand per piano
  key) in place of the first free one.
- Haptics as a consumer of touch streams.
- A channel view in the Game view, for demos and for debugging on a
  device.
- Merging the core package into `com.sonosthesia.signals`, if the split
  becomes cumbersome (owner, 2026-12-16).

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change.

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
- **XR Interaction** has an overview and no plan. Phase 2 of this
  section builds hands and controllers as touch actors in a channels
  package; that overview is not edited by it. The owner may want a
  line there.
