# Control Channels - Phase 3: Channel Wires and Notes

Implementation plan for the third phase of Control Channels: a channel
as one wire in the graph, a graph that writes a channel, the
operations that make and move streams (limit, admit, merge, split,
delay, arpeggio), and notes: MIDI and MPE in and out. It ends with an
account of every 1.x type.

**Status: planned on 2026-12-16. Nothing is built. It starts when
[Phase 2](Phase2-StrandsAndInteraction.md) is finished.** It was
written before Phases 1 and 2 were built. It rests on more that is
unproven than they do, so its first stage is spikes with a gate, and
M0 corrects it against the code.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md), as Phase 2 left it. Sections 9.3, 10.5, 11.4
  and 18.9 are what this phase builds.
- The plans and logs of Phases 1 and 2 (in `Done/` once finished):
  their rules, costs and deviations.
- Control Signals [Design](../ControlSignals/Design.md): §5 (authoring
  and compilation), §6 (the compiled format), §10 (the target and
  routes), §17 and §18.11 (what Graph Toolkit could not do).
- [`Unity/AGENTS.md`](../../Unity/AGENTS.md): the Control Signals
  invariants, recipes and Graph Toolkit notes.
- [Done/Preliminary.md](Done/Preliminary.md) §2.2 (the 1.x parts),
  §3.5 (defects 6, 7, 13) and §5 (the five scenarios). A log, not the
  design.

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

After Phase 2 a graph can read a channel and shape each strand. It
cannot produce a channel, and nothing can change which streams exist:
no touch becomes a note, no two channels become one, no held note
becomes an arpeggio. In 1.x these were `ChannelAffordance`,
`ChannelLink`, `ChannelMerger`, `ChannelDispatcher` and the
arpeggiator. This phase builds them, and the note sources and outputs
they were made for.

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Baseline after Phase 2. The spikes this phase depends on, with a gate | M0, M1 |
| B | Channel wires: in Control Signals, output claims and extension data; in the editor, a channel port and the *Channel*, *Channel Fields* and *Channel Out* nodes; operations on tables as derived channels; the arpeggio | M2 to M6 |
| C | Notes: the MIDI package, note and MPE sources, MIDI and MPE outputs, the instrument mappings of 1.x as graphs | M7 to M10 |
| D | Eight demo scenes, the measurements, the account of every 1.x type, the close | M11 to M14 |

**Done when:**

1. A channel travels on one wire in the editor, and a graph writes a
   channel whose streams keep the identity, the times and the parent
   of the streams they follow (M3).
2. *Limit*, *Admit*, *Merge*, *Split*, *Delay* and *Arpeggio* produce
   derived channels whose event times are the same at 30 and at 120
   frames per second (M4 to M6).
3. Through scripted ports: every note-on is followed by its note-off,
   also when a component is disabled or a strand is stolen; MPE uses
   15 member channels; a note's release velocity arrives as a final
   field (M8, M9).
4. Scenarios S1, S2 and S4 of the study are scenes with tests (M11).
   S5 was Phase 1's. S3, notes from an XAS file, is in the backlog.
5. Every runtime type of the 1.x channel and interaction packages,
   and of the packages built on them, is listed as ported, replaced
   by the graph, or not ported with the reason (M13).

Not in phase 3, and not to be started: a third signal kind in the
executor; operation parameters driven by signals; quantising to a
beat (it needs musical time from a file); notes from an XAS file; a
consumer for the sound engine; MIDI clock, files or control surfaces
beyond what a note needs; a change to `com.sonosthesia.sound.midi`;
sending to a real MIDI port from a test.

1.x features this phase ports ([Design](Design.md) §16):
`ChannelAffordance` and its configurations (`MIDINoteAffordance`,
`MPENoteAffordance`, the touch and trigger variants), `ChannelLink`
and its mappers, `ChannelMerger`, `ChannelDispatcher`,
`ScheduledArpeggiator` with its modulators, followers and terminators,
`Aftertoucher`, `MIDINote`, `MPENote`, the note sources and sinks, the
MIDI sequencer, `SpawnPayload` and the spawn sequencer.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-16

As Phase 1 §2.1. Those that shape this phase:

| Question | Decision |
| --- | --- |
| How far into the graph | **One phase per level.** This phase is Level 3: a channel as a kind of wire. It changes `com.sonosthesia.signals`; this is the plan that says so |
| Sources inside the first three phases | **MIDI and MPE, in and out**, are this phase's |
| Sound | Channels do not touch the sound packages. A consumer for the engine's voices is planned when Sound depends on Control Signals |
| Must live channels scrub | **No** |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | What a channel wire is | In the editor, a port type of its own that carries a channel's name, schema and strand count. At compile it becomes the lanes of Level 1. The executor still sees floats | §5.2, §5.3 |
| D2 | Where operations on streams run | On tables, beside the executor, each producing a derived channel in the hub ([Design](Design.md) §18.9) | §5.4 |
| D3 | How a graph writes a channel | Output claims: a component bound to the target claims outputs by namespace and reads them after each evaluation. No route and no object per strand | §5.2 |
| D4 | What *Channel Out* follows | Another channel: strand `k` of the output is strand `k` of the channel it follows, with the same begin and end times and the followed stream as parent. The graph supplies the fields | §5.3 |
| D5 | Operation parameters | Constants in this phase | §5.4 |
| D6 | Order within a frame | A reader makes what it depends on step first, including a target that writes a channel (a target evaluates at most once per frame). A cycle is reported and broken with one frame of delay | §5.4 |
| D7 | MIDI code | `com.sonosthesia.channels.midi` has its own port and parser code over `jp.keijiro.rtmidi`. It does not depend on `com.sonosthesia.sound.midi` and does not change it. One shared MIDI package is a question for the owner ([Backlog](Backlog.md)) | §5.6 |
| D8 | The same key twice | Two streams. A note-off ends the oldest stream of that key and MIDI channel (the sound section's rule) | §5.7 |
| D9 | Units of the `note` schema | `pitch` in MIDI note numbers, fractions allowed; `velocity`, `pressure`, `slide` and `releaseVelocity` 0 to 1; `bend` in semitones; `midiChannel` 1 to 16 | §5.6 |
| D10 | MPE | The lower zone by default: master MIDI channel 1, members 2 to 16, 15 notes, a bend range of 48 semitones | §5.7, §5.8 |
| D11 | Real MIDI ports | Never opened by a test. A scene opens a port only when its name is set, and none is set by a builder | §3 |
| D12 | MIDI output timing | Sent at the frame, not at the event's time within it | §5.8 |
| D13 | Checkpoints | Hand-over notes at M6, M10 and M11, and the work goes on | §8 |

## 3. Rules

The rules of Phase 1 §3 and Phase 2 §3 apply, with these changes and
additions.

1. **Work only on** the channels packages, this section's folders
   under `Unity/Assets`, `Docs/ControlChannels`, and, for M1 and M2
   only, `Unity/Packages/com.sonosthesia.signals` with the Control
   Signals documents that describe what changed and the Control
   Signals lines of [`Unity/AGENTS.md`](../../Unity/AGENTS.md).
2. **A change to Control Signals is a general feature** (Phase 2,
   rule 2). Output claims and extension data name no channel type. A
   target with no claim and a graph with no extension behave and cost
   as before.
3. **Graphs that existed before give the same outputs** (Phase 2,
   rule 3).
4. **The spikes come first.** No milestone of stage B after M1 starts
   while a gate of §5.1 is closed.
5. **An operation on streams has a frame-rate test**: the same input
   commands stepped at 30 and at 120 frames per second give the same
   output event times.
6. **No test opens a real MIDI port, and no builder names one**
   (D11). A port sends to whatever is connected to the owner's
   machine. Tests use scripted ports that record what was sent.
7. **Every note that starts, stops.** Each output has a test that
   disables it with notes live and counts the note-offs.
8. **The sound packages are not touched**, `com.sonosthesia.sound.midi`
   included.

## 4. Environment and starting point

### 4.1 Environment

As Phase 1 §4.1. `jp.keijiro.rtmidi` 2.2.0 is in the manifest, from
the Keijiro scoped registry.

### 4.2 What Phases 1 and 2 are expected to leave

M0 checks each row against the code and corrects §5.

| Earlier phase | What this phase expects | If it is not so |
| --- | --- | --- |
| P1 M3: the table | A stream has a `Parent`; `IChannelListener` gives begins and ends with their offsets | Add what is missing to the core, with tests |
| P1 M4: the hub | Channels are declared as rows; a version number tells components to resolve again | Derived channels need a way to be added to a hub at run time: M4 builds it either way |
| P1 M5: *Channel Signals* | It claims inputs in the namespace `channel` and writes one lane per strand | §5.3 lowers to whatever it reads |
| P1 M8: the strand pool | N children, a presence slot | Used as built |
| P2 M2: strand reset | A source node names a reset event per lane | The *Channel Fields* node names it too |
| P2 M3: *Gate Envelope* | Exists | Scenes 4 to 6 use the Phase 1 envelope and say so |
| P2 M7: the R3 adapter | May not exist | Nothing here needs it |
| P2 M9: touch | The `touch` schema and a touch source | Scene 6 uses the pointer pad of Phase 1 |

### 4.3 The code this phase stands on and changes

Read on 2026-12-16 at `31c6246`.

- **Port types.** The Phase 5 spike S3c
  (`com.sonosthesia.signals/Tests/Spikes/GraphToolkitTypingSpikeTests.cs`,
  `S3c_GenericMarkerPortTypesConnectOnlyToMatchingType`) uses closed
  generic marker types as port data types and asserts that such ports
  connect only to the same type, and that a connection survives save
  and reload. Event ports are made this way (`ControlEvent<T>`,
  `ControlPortTypes` in `Editor/Graph/ControlSignalNodes.cs`). A
  marker type for a channel is therefore likely to work; it was not
  tried, and the spike was read, not run, for this plan.
- **The importer** (`Editor/Graph/ControlSignalGraphImporter.cs`)
  turns Graph Toolkit nodes into builder calls. It knows operation
  nodes, Input and Output nodes, lane nodes and `ControlSourceNode`.
  It has no way for a node of another package to add anything else.
- **The compiled graph** (`Runtime/Core/CompiledControlGraph.cs`)
  holds flat arrays and no data of other packages. Version 5 today, 6
  after Phase 2.
- **The target** (`Runtime/Core/ControlSignalTarget.cs`) evaluates in
  `LateUpdate` at most once per frame in Play Mode; `Evaluate()` is
  public and marks the frame as evaluated. After the executor runs it
  calls the route writers and nothing else. `TryGetOutput<T>(name)`
  reads an output by name.
- **MIDI in the project.** `com.sonosthesia.sound.midi` holds
  `MidiParser`, `MidiMessage`, `MidiSynthInput` and `MidiSynthMapper`:
  input only, bound to the synthesizer. Read it for how RtMidi ports
  are opened and polled on this machine; do not depend on it (D7).

## 5. Design fixed for this phase

As Phase 1 §5: names are proposals, and anything not stated is the
implementer's choice, recorded when later work depends on it.

### 5.1 The spikes (M1)

Each is small, in a spike test assembly, and answers one question.

| # | Question | Gate |
| --- | --- | --- |
| K1 | Does a Graph Toolkit port with a marker type for a channel connect only to its like, survive save and reload, and read well in the window? | If not: channel wires are not drawn. *Channel Out* and the operation nodes take channel **names** as text options, and §5.3 is rewritten on that basis before M3 |
| K2 | Can the importer be given an extension point through which a node of another package lowers itself to builder calls and adds data to the compiled graph? | If not without a rewrite of the importer: stop and report |
| K3 | Can a component bound to a target read claimed outputs after each evaluation with no allocation, and can a second reader make a target evaluate early without a second evaluation in `LateUpdate`? | If the early evaluation cannot be made safe: a channel written by a graph is read one frame late by an earlier reader, and that is documented as a limit |

Record each answer in this plan's §5 and in `Design.md` §9.3 before M2.

### 5.2 Changes in Control Signals (M2)

- **Output claims.** The mirror of a request source.

  ```csharp
  public interface IControlOutputClaim
  {
      void Resolve(in ControlOutputContext context);        // setup: read the graph's outputs, claim by namespace
      void Consume(ControlGraphExecutor executor);          // after each evaluation: read the claimed outputs
  }
  ```

  A target holds its claims as it holds its bindings
  (`BindClaim`, disposed to unbind), calls `Resolve` on bind and on
  rebuild, and `Consume` after the route writers. An output that is
  claimed needs no route, and is not reported as unrouted.
- **Extension data.** A compiled graph may carry sub-assets of other
  packages, found by type. The format gains the list and its version
  rises.
- **An editor extension point** for nodes that are neither operations
  nor sources: such a node is asked to lower itself (add inputs,
  outputs and extension data) with the same error reporting, by node
  and port, as the built-in nodes.
- Tooltips, layout and the node tests of Control Signals apply to
  every node that uses the extension point.

### 5.3 Channel wires (M3)

```mermaid
flowchart LR
    CI["Channel<br/>pad, touch, 8"] -- channel --> CF[Channel Fields]
    CF -- "position ×8" --> M[Remap, Quantise, ...]
    CF -- "distance ×8" --> P[Remap]
    CI -- channel --> CO["Channel Out<br/>notes, note"]
    M -- "pitch ×8" --> CO
    P -- "pressure ×8" --> CO
    CO -.-> HUB[(notes, in the hub)]
```

- **The port.** A channel port carries, at compile time, a channel's
  name, schema and strand count. A wire is legal between a channel
  output and a channel input; a schema or a count that does not fit
  is a node error.
- **Channel**: options as *Channel Strands*; one output, the channel.
- **Channel Fields**: one channel input; the ports of *Channel
  Strands* as outputs (a port per field, `Gate`, `Active`, `Age`,
  `Release`, `Begin`, `End`), each with one lane per strand. It lowers
  to the requests of Level 1 on the channel's name, and names `Begin`
  as the strand reset (Phase 2).
- **Channel Out**: options *Channel* (the name of a channel declared
  on a hub) and *Schema*; one channel input, *Follows* (D4); one input
  port per field of the output schema, each with one lane per strand.
  A field whose port is not connected takes the field of the same
  name from the followed channel, or its default. It lowers to outputs
  named `channel:<name>.<field>;strand={i}` and one record in the
  graph's extension data: this output channel follows that one.
- **At run time** *Channel Signals* also implements the output claim.
  After each evaluation, for each strand of a followed channel: a
  begin in this frame becomes a begin on the output channel with the
  same offset and the followed stream as parent; an end becomes an end
  with the same reason; the claimed outputs become the fields. The
  output channel then steps. A fixed field of the output takes the
  graph's value in the frame of the begin, which is how a pitch stays
  where the touch started.
- *Channel Strands* stays, for graphs that only read.

What the tests pin down: the lowered graph equals the Level 1 graph
written by hand; the output stream has the parent, the offsets and the
end reason of the one it follows; a fixed output field holds; a strand
stolen on the followed channel ends and begins on the output in one
frame; an output channel with another capacity is a problem, not an
exception; the claim allocates 0 bytes per frame.

### 5.4 Operations on tables (M4, M5)

A `ChannelOperation` reads one or more channels and writes one or
more channels of its own, in the step of those channels. The channels
it writes are **derived channels**: they are in a hub, have a name,
strands and counters, and appear in its Inspector.

| Operation | Does | 1.x |
| --- | --- | --- |
| *Limit* | At most M streams of the input at once, by a policy (`Refuse`, `Steal Oldest`, `Steal Lowest`) | `TouchNode` limits |
| *Admit* | Lets a begin through when a field is within a range, with a probability (seeded), or every n-th | Affordance gates |
| *Merge* | The streams of several inputs with one schema on one channel | `ChannelMerger` |
| *Split* | The streams of one input shared among several outputs: in turn, at random (seeded), or by ranges of a field (a keyboard split) | `ChannelDispatcher` |
| *Delay* | Every begin, end and value later by a fixed time | |

- Each operation keeps the times of what it passes on and sets
  `Parent` to the input stream.
- **Where they are declared.** By nodes in a graph: a node with
  channel inputs and channel outputs and constant options (D5). The
  node writes one record into the graph's extension data, and gives
  its outputs names (an option, or a name made from the graph and the
  node). *Channel Signals* creates the operation and its derived
  channels in the hub scope when the target resolves, and removes
  them when it unbinds. Downstream nodes are Level 1 requests on those
  names.
- **Order** (D6). A derived channel steps after its inputs: asked to
  step, it asks them first. A channel written by *Channel Out* is
  complete when its target has evaluated; a reader that comes first
  makes that target evaluate. A cycle is found when the target
  resolves, reported, and broken at one edge with a frame of delay.
- An operation allocates nothing per frame.

### 5.5 Arpeggio (M6)

An operation that derives streams from held streams.

- For each live input stream it begins output streams on a schedule:
  a step interval in seconds, a gate length as a fraction of the
  interval, a list of offsets added to one field (semitones on
  `pitch`), an order (up, down, up and down, random with a seed), and
  what happens when the input ends (stop at once, or finish the
  step).
- Each output stream has the input as parent and copies its fixed
  fields, apart from the offset one. Changing fields follow the parent
  while it lives.
- Begins and ends fall at `t0 + k × interval` with their offsets
  within the frame, so the pattern does not depend on the frame rate
  (rule 5).
- Disabling the operation ends every stream it began (1.x defect 13).
- `Aftertoucher` needs no code: it is an oscillator on a field of each
  lane between *Channel Fields* and *Channel Out*.

### 5.6 The MIDI package (M7)

`com.sonosthesia.channels.midi`, depending on the core and on
`jp.keijiro.rtmidi` (D7).

- `IMidiInput` and `IMidiOutput`: a list of messages with arrival
  times per frame, and a send. `RtMidiInput` and `RtMidiOutput` over
  the library **[memory]**: confirm that the 2.2.0 package exposes
  output ports, and how its input is read (a callback on its thread,
  or a queue polled on the main thread; the sound package's
  `MidiSynthInput` shows what works here). If messages arrive on
  another thread, they are handed to the main thread through a fixed
  ring, with their times. `ScriptedMidiInput` and `RecordingMidiOutput`
  for tests and for scenes with no device.
- A parser from bytes to messages and back, with tests for running
  status and for the messages a note needs: note on and off, poly and
  channel pressure, pitch bend, control change 74, and the MPE
  configuration message.
- The `note` schema (D9, [Design](Design.md) §4.1).
- A port named in a component is opened in Play Mode only. A name that
  matches no port is a problem on the component, with the names found.

### 5.7 Note sources (M8)

- **MIDI Note Source**: a channel name, an input, a MIDI channel
  filter, a bend range. Note-on begins a stream; poly pressure sets
  `pressure` of its note; channel pressure, bend and control change 74
  set `pressure`, `bend` and `slide` of every note on that MIDI
  channel; note-off, or a note-on with velocity 0, sets
  `releaseVelocity` and ends the oldest stream of that key (D8).
  All-notes-off and a closed port end every stream.
- **MPE Note Source**: a zone (D10). It keeps the latest bend,
  pressure and slide of each member channel, and a note that begins on
  a member channel starts with them. Messages on the master channel
  apply to every note of the zone.
- Tests named after 1.x: a release velocity that differs from the
  attack velocity is a final field and no error (defect 6); a stream
  ends exactly once.

### 5.8 Note outputs (M9)

- **MIDI Note Output**: a listener on a channel with the `note`
  schema (or a schema with the fields it needs; a missing field is a
  problem). Note-on at the begin; poly pressure when `pressure` has
  changed by more than a step; note-off with `releaseVelocity` at the
  end, whatever the reason; a note-off for every live strand when the
  component is disabled or its port closes (rule 7). The MIDI channel
  is the field's, or one fixed channel.
- **MPE Note Output**: strand `k` is member channel `k + 2` of the
  lower zone, so the channel it listens to has at most 15 strands,
  and more is a problem. It sends the MPE configuration at start;
  the key is the pitch at the begin rounded to a semitone, and the
  rest of the pitch, with `bend`, is pitch bend on the member channel;
  `pressure` is channel pressure and `slide` control change 74.
- Tests named after 1.x: 15 member channels are used (defect 7); a
  strand that is stolen sends its note-off before the new note-on
  (defect 7); disabling the output with eight notes live sends eight
  note-offs (defect 7).
- Sent at the frame (D12); the limit is in `Design.md` §17.

### 5.9 The 1.x instrument mappings, as graphs (M10)

No code: graphs made by builders, each with a test.

| 1.x | Graph |
| --- | --- |
| `TouchMPENoteAffordance` and its configuration asset | *Channel* (a pad) → *Channel Fields* → position to pitch, distance to pressure, a second axis to slide → *Channel Out* (`note`, following the pad) |
| `MIDINoteAffordance`, trigger variants | The same shape with one field mapped |
| `MIDISpawnChannelLink`, `SpawnPayload` | *Channel* (`note`) → pitch to position and colour, velocity to scale → *Channel Out* (a `spawn` schema made by the scene) → a strand pool |
| MIDI sequencer | The Channel Sequencer of Phase 1 on a `note` channel → a note output |

### 5.10 The scenes (M11)

Under `Unity/Assets/Scenes/ControlChannels/Phase3`, as Phase 1 §5.10.
Scenes with MIDI use scripted ports unless the owner names a real one.

| Scene | Shows | Checked by |
| --- | --- | --- |
| `1 Channel Wires` | The lamps of Phase 1 drawn with one channel wire, and a second channel written by *Channel Out*, both in the hub's Inspector | Scene test: outputs equal Phase 1's scene; the written channel has the parents and times of the first |
| `2 Merge And Split` | Two sequencers merged, then split by pitch into two rows of lamps; a *Limit* on one row | Scene test against streams worked out by hand |
| `3 Arpeggio` | Held notes and the streams derived from them, each joined to its parent by a line (study S4) | Scene test: derived event times at two frame rates |
| `4 MIDI Keyboard` | A pooled key per note, lit by a held envelope and faded over the tail, and one "any key held" light (study S2) | Scene test with a scripted input |
| `5 MPE` | Notes that slide, swell and bend, each on its own object | Scene test with a scripted input |
| `6 Touch To MPE` | A pad whose touches become MPE notes: pitch fixed at the touch, bend and pressure following the finger (study S1) | Scene test: the recorded output against messages worked out by hand |
| `7 Notes Out` | A sequence and its arpeggio sent as MIDI | Scene test on the recorded output |
| `8 Spawn` | Notes become objects with a place, a size and a burst | Scene test |

### 5.11 The account of 1.x (M13)

A table of every runtime type of the 1.x packages `channel`,
`interaction`, `touch`, `pointer`, `collide`, `trigger`, `midi`,
`instrument`, `link`, `sequencer`, `arpeggiator`, `spawn`, `vfx`,
`fmodinteraction` and `deforminteraction` (in the clone beside this
repository, `../sonosthesia-unity-packages`, read-only): ported to
which type, replaced by which graph, or not ported and why. The empty
classes that only close a generic type are counted, not listed. Then
read `sculpt` and `visualflow`, which depend on channels and which the
study did not read, and add them. What is not ported and should be
goes to the backlog with a priority.

## 6. Milestones

"Signals checks" and "core checks" as Phase 2 §6.

### Stage A: ground

#### M0: start of phase

- Confirm Phase 2 is finished, or record the owner's word to start
  earlier.
- `unity status`, the commit, the tree; the counts of every assembly
  this phase can affect.
- Go through §4.2 and §4.3 against the code. Correct §5 and the
  milestones, and list every correction in the log.

**Docs:** `Backlog.md` and `Overview.md` show Phase 3 in progress.

#### M1: the spikes

§5.1. Checks: each question answered with a test that is kept; the
gates.

**Docs:** this plan's §5, corrected; `Design.md` §9.3 and §18.9 (what
the spikes showed).

### Stage B: channel wires

#### M2: output claims and extension data

§5.2. Regenerate the demo scenes of Control Signals and of Phases 1
and 2 if the format changed.

Checks: a claim reads its outputs each frame with 0 bytes; a claimed
output needs no route; a target with no claim costs what it did
(measured before and after); a graph with no extension compiles to the
same data apart from the version; signals checks.

**Docs:** `Docs/ControlSignals/Design.md` §6, §9 or §10, §15 (a
recipe for a claim and for an extension node) and a decision in §18;
`Manual.md` where a user sees a change.

#### M3: the channel port and its three nodes

§5.3. Checks: those of §5.3; tooltips and layout; signals checks.

**Docs:** `Design.md` §9.3.

#### M4: operations on tables

§5.4, without nodes: *Limit*, *Admit*, *Merge*, *Split*, *Delay*,
derived channels in a hub, the order of a frame.

Checks: each operation against streams worked out by hand; rule 5 for
each; parents kept; counters of the derived channels; an operation
removed leaves no channel and no live stream; a cycle is reported and
runs with one frame of delay; 0 bytes per frame; core checks.

**Docs:** `Design.md` §9.3, §13 (derived channels in the Inspector).

#### M5: the operation nodes

Checks: a graph with each node compiles to the records M4 expects; two
targets that use the same graph in two hub scopes get operations of
their own; signals checks.

**Docs:** `Design.md` §9.3; `Demos.md` (how to use a channel wire).

#### M6: the arpeggio

§5.5. Checks: the pattern at 30 and 120 frames per second; each order;
both rules at the input's end; disabling ends every derived stream;
core checks.

**Hand-over note** (checkpoint): what a graph can now do with
channels, with one example.

**Docs:** `Design.md` §9.3.

### Stage C: notes

#### M7: the MIDI package

§5.6. Checks: the parser both ways; the scripted and recording ports;
a port name that is not found is a problem; the facts marked
**[memory]** confirmed or corrected.

**Docs:** `Design.md` §3, §4.1, §10.5.

#### M8: note sources

§5.7. Checks: each message kind to its field; D8; the MPE cache at
the begin; the tests named after defect 6; all-notes-off; 0 bytes per
frame with 16 notes and continuous bend.

**Docs:** `Design.md` §10.4, §10.5.

#### M9: note outputs

§5.8. Checks: the recorded messages for a scripted set of streams; the
tests named after defect 7; rule 7.

**Docs:** `Design.md` §11.4, §17.

#### M10: the instrument mappings

§5.9. Checks: each graph's test.

**Hand-over note** (checkpoint): how to play a pad into a MIDI
instrument, and what to set on the instrument for MPE.

**Docs:** `Design.md` §16.

### Stage D: scenes, numbers, close

#### M11: the scenes

§5.10. Checks: the tests of its table; a Game view capture of each,
opened and described; no problem on any target, hub or MIDI component.

**Hand-over note** (checkpoint): what to open, and what needs a
keyboard or an instrument.

**Docs:** `Demos.md`: each scene; the scenes of Phases 1 and 2 checked
again and their lines dated.

#### M12: the numbers

The cost of the claim and of each operation at 8 and 16 strands; the
evaluate cost of scenes 3 and 6; 0 bytes over 1000 frames of each
scene's script.

**Docs:** `Design.md`: the measured costs.

#### M13: the account of 1.x

§5.11.

**Docs:** `Design.md` §16, complete; `Backlog.md`: what is left.

#### M14: phase report and close-out

As Phase 1 M13, for this plan (search the repository for
`Phase3-ChannelWiresAndNotes`), with Control Signals `Design.md` and
`Manual.md` read through for what M2 changed. `Overview.md` says how
far the port of 1.x has come and what the next phase would be.

## 7. Checks only the owner can make

| When | Check |
| --- | --- |
| M0 | Confirm or change the defaults D1 to D13 (§2.2) |
| M1 | If K1's gate closed: accept channel names as text in place of wires, or stop |
| M5 | Open a graph with channel wires in the Graph Toolkit window: can the flow from a pad to notes be read at a glance |
| M9 | Name a real output port and play: do notes start and stop on the instrument; with MPE, does each finger bend its own note |
| M11 | `4 MIDI Keyboard` and `5 MPE` with a keyboard: does each key keep its object; do release and fade feel right |
| M11 | `6 Touch To MPE` into an instrument: is the delay of one frame felt; are the ranges right |
| M11 | `3 Arpeggio`: is the timing steady by ear, through a MIDI instrument |
| M13 | Read the account of 1.x: is anything listed as not ported that should be |

## 8. Working method and hand-over

As Phase 1 §8, with these changes.

- **Order.** M1 before anything else of stage B. Stage C may be built
  at any point after M0, except M10, which needs M3. M6 needs M4.
- **Checkpoints** (D13): M6, M10 and M11.
- **Commits.** Only when the owner asks. M2's changes to Control
  Signals are a commit of their own if commits are per stage.

## 9. Implementation log

State at hand-over (2026-12-16): nothing is built, and Phases 1 and 2
have not started. This plan was written from the design and from
reading the Control Signals code at `31c6246`. The owner's decisions
of §2.1 were given on that day; the defaults of §2.2 are not
confirmed. The spike S3c that §4.3 cites was read, not run. What
`jp.keijiro.rtmidi` exposes is from memory (§5.6).
