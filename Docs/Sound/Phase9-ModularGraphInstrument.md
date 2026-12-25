# Sound Synthesis - Phase 9: A Modular Graph Instrument

The ninth phase of Sound asks whether an instrument can be described as
data without losing the speed of hand-written code. A sound graph is drawn
in Unity's Graph Toolkit, compiled to a flat program, and run on the audio
thread by one Burst-compiled executor, on the modules of
[phase 8](Done/Phase8-ModulesEffectsAndSemiModular.md). The same graph can be an
instrument, a drone with no notes, or an effect.

**Status: written on 2026-12-25 at the owner's request, not started.** It
needs phase 8, which finished the same day. The defaults of §2.2 are not confirmed. The log goes in §10.

**M0 of this phase corrects this plan** from phase 8's
[hand-over note](Done/Phase8-ModulesEffectsAndSemiModular.md) (§10.16).
What it says of modules, slots and costs was written before they were built.

This document is for the agent, or agents, who will do the work. Read
first:

- [Phase 8's plan](Done/Phase8-ModulesEffectsAndSemiModular.md), its log and its
  hand-over note, and phase 7's [hand-over note](Done/Phase7-Consolidation.md)
  (§11.9).
- [Design.md](Design.md): §2.5, §2.6, §2.9, §2.17, §7.2 to §7.6, §10.27.
- How two other sections did the same thing. Control Signals compiles a
  Graph Toolkit graph to a flat list of operations
  ([Design](../ControlSignals/Design.md) §5 to §7, §15.5, §18.1, §18.11).
  Link generates its node classes from a catalogue and draws curves in nodes
  ([Design](../Link/Design.md) §25.12).
- [Unity/AGENTS.md](../../Unity/AGENTS.md), "Graph Toolkit gotchas".

## Contents

1. [What phase 9 delivers](#1-what-phase-9-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Starting point](#4-starting-point)
5. [Design](#5-design)
6. [Milestones](#6-milestones)
7. [Targets](#7-targets)
8. [Checks only the owner can make](#8-checks-only-the-owner-can-make)
9. [Risks, and what to cut first](#9-risks-and-what-to-cut-first)
10. [Implementation log](#10-implementation-log)

## 1. What phase 9 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | Phase 8's results read into this plan; a spike on speed and one on swapping a program while it sounds | M0, M1 |
| B | The program, its builder and its executor, with graphs written in code | M2 to M5 |
| C | The host: an instrument and an effect that run a graph, with patches and a panel made from it | M6, M7 |
| D | The editor in Graph Toolkit: nodes, errors, edits heard while playing, live values. **Checkpoint 9a** | M8 to M11 |
| E | Twelve graphs, their patches, a scene, a tutorial. **Checkpoint 9b**, the close | M12 to M15 |

**Done when:**

1. A graph copy of the subtractive synth costs at most 1.5 times the
   hand-written one, and renders the same offline within −80 dBFS.
2. The semi-modular instrument of phase 8, drawn as a graph, renders one of
   its factory patches within −80 dBFS.
3. Someone who has not seen the code makes an instrument from an empty graph
   with the tutorial, and hears each connection as it is made.
4. Everything that plays a note instrument today (keyboards, MIDI, touch
   surfaces, scripts, streams) plays a graph with no change.
5. One graph asset runs as an effect on an audio clip.
6. A wrong graph never reaches the audio thread: its errors are on its
   nodes, and the last good program goes on sounding.
7. The golden renders of the four earlier instruments have not changed, and
   all Sound test assemblies pass three times in a row.

**Not in phase 9**, and not to be started: editing a graph in a player or in
XR; generating C# from a graph (D5); feedback of a single sample between
nodes; polyphony above eight notes; a graph shared with Control Signals or
Link, or any bridge to them; converting existing instruments to graphs;
import from other modular formats; any change to another section's package.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-25

As [phase 8, §2.1](Done/Phase8-ModulesEffectsAndSemiModular.md#21-taken-by-the-owner-on-2026-12-25):
a fully modular instrument based on Graph Toolkit, in the order the planner
judges best.

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default |
| --- | --- | --- |
| D1 | Where it lives | A package of its own, `com.sonosthesia.sound.graph`, on `com.sonosthesia.sound` and `com.sonosthesia.sound.ui` only. Neither refers to it, so it can be removed |
| D2 | The asset | A `.soundgraph` file, drawn in Graph Toolkit and compiled by its importer. A player holds the compiled program only: Graph Toolkit does not exist there |
| D3 | How a graph runs | A program of operations over buffers of 32 frames, interpreted. One `switch` per operation and block, as phase 8's slots |
| D4 | The overhead allowed | 1.5 times the hand-written instrument (the Backlog's figure), after two remedies at most |
| D5 | Generating C# from a graph | Not now. It could be faster, but each edit would wait for a compile and a domain reload, which stops the sound. It stays possible later, as a way to "freeze" a finished graph, because the program is a complete description |
| D6 | Loops | Allowed through a `Feedback` node only, which delays by 32 frames or more. A loop without one is an error on its nodes. Tighter loops live inside modules (combs, the loop filter, `Tube`) |
| D7 | What is per note and what is shared | One node, `Voice Mix`, is the border. All that depends on a note is before it, all that follows runs once |
| D8 | Edits while playing | A moved value is an event, heard at once. A changed connection is a new program: the old one fades over 20 ms and held notes start again on the new one, as after an audio reset. No state is carried across |
| D9 | What a patch of a graph holds | The values of its exposed parameters. Everything else belongs to the graph. A graph names itself in the patch, and refuses another's |
| D10 | Subgraphs | The last thing built (M11), and the first to be cut. Graph Toolkit has them, but no section here has used them |
| D11 | Its name | "Sound graph" on screen, `SoundGraph` in code |

## 3. Rules

Phase 8's rules hold, with these:

1. **One compiler.** Graph Toolkit, tests and scripts all make a plain
   `SoundGraphModel`, and one builder checks and compiles it. The editor
   shows the builder's messages and has no checks of its own.
2. **A node is a module.** A node that makes or changes sound is a module of
   phase 8's catalogue. A module added there is a node here with no code
   written by hand.
3. **Errors, never repairs.** The builder refuses a graph that is wrong. It
   does not clamp or guess.
4. **The audio thread sees whole programs only**, made and freed on the main
   thread, never edited in place.
5. **The program is versioned.** An asset of another version fails loudly and
   is imported again.
6. **Graph Toolkit stays in the Editor assembly.** No type of it reaches the
   runtime.
7. **Generated graphs are readable**: flow left to right, no overlap, the
   layout rules of [Control Signals §15.5](../ControlSignals/Design.md).

## 4. Starting point

Phase 8 leaves: modules with a common contract, sizes known without running
them, and a cost for each; cells whose meaning belongs to the module; a
`ParamTable` that belongs to a generator and can change; envelope shapes that
are handed over by a bank; an effect host. It also leaves the figure of its
spike S3, what modules in blocks cost against hand-written code.

What two earlier graphs in this repository found about Graph Toolkit:

| Finding | Consequence here |
| --- | --- |
| A node needs a class with a `[Node]` attribute to be in the menu | Classes are generated from the catalogue, and a test fails when one is missing or stale |
| Ports refuse wires between different types | Audio, control and gate are three port types, so most mistakes cannot be drawn |
| Curves, gradients and lists do not persist as options | Envelope points are text in an option, drawn by the node's own view |
| Port previews can show live values | Used for live values in Play Mode |
| Node sizes cannot be read | Generated graphs use estimated sizes |
| Graphs saved with a node type that is gone load with holes | A node class is never renamed. A module that goes leaves an obsolete node that names what replaces it |

## 5. Design

### 5.1 From the drawing to the sound

```mermaid
flowchart LR
    GT["Graph Toolkit graph<br/>.soundgraph"] --> MO[SoundGraphModel]
    CO["Script or test"] --> MO
    MO --> BU["SoundGraphBuilder<br/>check, order, place"]
    BU -- "messages on nodes" --> GT
    BU --> PR["SoundProgram<br/>flat, versioned"]
    PR --> AS["SoundGraphAsset"]
    AS --> GI["GraphSynthGenerator<br/>an instrument"]
    AS --> GE["SoundEffects slot<br/>an effect"]
    GI --> EX["GraphEngine<br/>audio thread"]
    GE --> EX
```

| Assembly | Refers to | Holds |
| --- | --- | --- |
| `Sonosthesia.Sound.Graph` | Dsp, Engine | Model, builder, program, executor. No Unity audio |
| `Sonosthesia.Sound.Graph.Unity` | The above, the Unity host | Asset, generator, effect |
| `Sonosthesia.Sound.Graph.UI` | The above, the sound UI | The generated panel |
| `Sonosthesia.Sound.Graph.Editor` | All of the above, Graph Toolkit | Importer, nodes, views, Inspectors |

### 5.2 Wires

| Wire | Carries | Rate |
| --- | --- | --- |
| **Audio** | Mono samples. A stereo signal is two wires | Every sample |
| **Control** | A number in the unit of what it feeds | Every 32 frames, ramped by the module that reads it |
| **Gate** | On or off, with its exact frame | At events |

A cell of a module is a control input. Its value on the node is used when
nothing is connected. To modulate at audio rate, a source has an audio input
for it, as in phase 8. Two nodes cross between rates: `To Audio` and
`Follower`.

### 5.3 Nodes

| Group | Nodes |
| --- | --- |
| Modules | Every source, insert and effect of phase 8 |
| Notes | `Note` (pitch, velocity, gate, X, Y), `Voice Mix`, `Mode` (poly, mono, legato, glide) |
| Shape | `Envelope`, `ADSR`, `Modulator` (LFO or steps), `Slew`, `Sample And Hold`, `Follower` |
| Audio | `Mix`, `Amp`, `Pan`, `Crossfade`, `Delay Line`, `Feedback`, `DC Block`, `To Audio` |
| Control | `Constant`, `Parameter`, `Add`, `Multiply`, `Scale`, `Clamp`, `Curve`, `Quantise`, `Compare` |
| Ends | `Audio In` (for an effect), `Output` |

- `Parameter` exposes a value under a name, with a range, a unit, a default
  and a taper. It becomes a parameter of the instrument: in the patch, in
  the panel, and open to streams. Marked *per note*, it is also a per-voice
  destination, so a finger or an object can move it for one note. The engine
  allows 63 destinations; pitch, level and the six stage factors take eight,
  which leaves 55.
- A graph with no `Note` has no voices and sounds all the time: a drone. A
  graph with `Audio In` is an effect. A graph with both is an error.

### 5.4 The program

```mermaid
classDiagram
    direction LR
    class SoundProgram {
        int version
        SoundOp[] voiceOps
        SoundOp[] sharedOps
        SoundWireInit[] cells
        SoundParameter[] parameters
        EnvelopeShape[] shapes
        int buffers
        int voiceStateBytes, voiceLineFloats
        int sharedStateBytes, sharedLineFloats
    }
    class SoundOp {
        ushort module
        inputs, outputs : buffer or control index
        cellOffset, stateOffset, lineOffset
        ushort node
    }
    class GraphEngine {
        9 slots of voice memory
        shared memory
        +Enqueue(event)
        +Render(left, right, frames)
    }
    SoundProgram *-- SoundOp
    GraphEngine --> SoundProgram : reads
```

The builder:

1. checks ports, names, units and the two sides of `Voice Mix`;
2. orders the nodes, `Feedback` nodes cut, and reports any loop that is left
   with the nodes in it;
3. drops what reaches no output, with a warning on the node;
4. **lines up delays**: where paths of different delay meet in a `Mix`, a
   `Crossfade` or an output, it delays the shorter by whole samples. Two
   samples left alone would cut a notch at 12 kHz;
5. gives each operation its place in the voice's memory, and reuses audio
   buffers once their last reader has run;
6. estimates the cost from the module costs, and warns over the budget of
   651 ns per note-sample.

`Feedback` writes to a ring and reads it 32 frames or more behind. The engine
cuts blocks at events, never longer than 32 frames, so what it reads has
always been written, and the output does not depend on the host's block. It
has a tanh in its path, so a loop cannot run away.

The engine follows the wavetable synth's: the same queue, nine slots for
eight notes, the same stealing, the same voice events, then the limiter.

### 5.5 Swapping a program

```mermaid
sequenceDiagram
    participant E as Graph window
    participant M as Main thread
    participant A as Audio thread
    E->>M: a wire changes
    M->>M: build the program, allocate its engine
    alt errors
        M-->>E: messages on nodes
        Note over A: the old program goes on
    else good
        M->>A: pointer to the new engine, held notes
        A->>A: fade the old out, start the new (20 ms)
        A-->>M: the old engine is released
        M->>M: free the old one
    end
```

- Two engines at most are alive. Edits made during a swap wait, and only the
  last of them is taken.
- Exposed parameters keep their values by name.
- A change of a value on a node, unconnected, is an event to its cell and
  not a swap. It is written into the asset when it is saved.
- The asset is imported when the graph is saved. While the graph is open, the
  window builds from the unsaved graph, so sound does not wait for a save.

### 5.6 The host and the panel

`GraphSynthGenerator` is a `NoteSynthGeneratorBase`, so keyboards, MIDI,
touch surfaces, sequences, scripts, presets and captures work as they are.
The four performance controls map to exposed parameters by name (`Bend`,
`ModWheel`, `Gain`, `Brightness`). A control with no such parameter does
nothing, and `Bend` falls back to the pitch of the note.

The panel is generated: exposed parameters in the groups the graph names,
shown with the units and tapers it gives. An `Envelope` marked as exposed is
shown with the editor of phase 8.

### 5.7 The editor

- **Node classes** are written by a menu item from the module catalogue: a
  few lines each, whose ports and options are read from the catalogue.
- **A new graph** is not empty. It asks for an instrument, a drone or an
  effect, and starts from the smallest one that sounds.
- **Errors** are the builder's, on the node or port they concern.
- **Hearing it.** In Play Mode the open graph drives the selected generator
  that uses it, or the first found. Outside it, *Play* opens `GraphPlay` with
  the graph loaded.
- **Seeing it.** Ten times a second, output ports show the values of the
  newest note: a number for a control, a level for audio.
- **The cost** per note is in the graph's Inspector, and the dearest nodes
  are named.

### 5.8 Graphs, scene and tutorial

Twelve graphs, each with two or more patches, chosen so that each shows
something a fixed instrument cannot do:

| Kind | Graphs |
| --- | --- |
| Checks | The subtractive synth; the semi-modular instrument (both also starting points) |
| Notes | Two-operator FM whose index follows the note's Y; a plucked string from `Feedback` and a filter; a struck body with a shaper between strike and body; three detuned chains that cross at audio rate; a rhythm made of steps and gates |
| Drones | A slow network of feedback paths; wind and voices from filtered noise |
| Effects | A ducking delay; a frequency shifter in a feedback loop; a reverb whose size follows its input |

The scene `GraphPlay` holds the generator, the generated panel, a keyboard,
an XY pad for drones and a list of the graphs. `EffectBench` gains the effect
graphs. The tutorial, `Tutorials/ASoundGraphFromScratch.md`, goes from an
empty graph to a played instrument with a patch, by hand and then in code.

## 6. Milestones

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | **Read phase 8.** Correct §4, §5 and §7 from its hand-over note. All Sound assemblies once |
| M1 | A | **Two spikes.** **S1, speed**: the subtractive voice as a program written by hand, on a minimal executor, against the real one. *Stop rule: over twice the cost after two remedies, stop and tell the owner.* **S2, swap**: an engine replaced while eight notes sound, 1,000 times, with no allocation on the audio thread, no leak and no step in the output |
| M2 | B | The package; the model; the builder with its checks, order and memory. Every error has a test |
| M3 | B | The executor: voices, stealing, events, envelopes, control and gate nodes |
| M4 | B | `Voice Mix`, the shared side, `Feedback`, `Delay Line`, delays lined up |
| M5 | B | **The proof**: the subtractive synth and the semi-modular instrument as graphs, compared in sound and cost. The remedies here if they are needed: joined operations for common pairs, buffers kept in order of use |
| M6 | C | `SoundGraphAsset`, `GraphSynthGenerator`, patches by name, held notes across a reset, the swap in the real host |
| M7 | C | The generated panel and Inspector. A graph as an effect in `SoundEffects` |
| M8 | D | The Graph Toolkit graph, generated nodes, importer, errors on nodes, conversion both ways |
| M9 | D | Views for envelopes and steps; new graphs from templates; layout |
| M10 | D | Edits heard while playing; live values; cost in the Inspector. **Checkpoint 9a: stop and wait** |
| M11 | D | What the checkpoint asks for. Then subgraphs, if D10 stands |
| M12 | E | Twelve graphs and their patches, checked by descriptors, bounds and bounces |
| M13 | E | `GraphPlay`, `EffectBench` extended, the scene menu, the builds. A Mac player runs a graph |
| M14 | E | The tutorial, done step by step with the real tools. **Checkpoint 9b: stop and wait** |
| M15 | E | **The close**: three whole runs in a row, the four documents, the Backlog, this plan to `Done/` |

M5 comes before any editor work on purpose. If the engine is too slow, or its
sound is not right, no drawing tool helps.

## 7. Targets

| Target | Value |
| --- | --- |
| Graph copy of the subtractive synth, cost | At most 1.5 times |
| The same, difference offline | Under −80 dBFS peak, the same phases and seed |
| Heaviest factory graph patch, eight notes | At least 4 times real time on the Mac |
| Output with host blocks of 37, 64, 256, 1,024 | Identical |
| Audio thread | No allocation, no wait, also during a swap |
| From an edit to its sound | Under 100 ms for a graph of 50 nodes |
| Building a graph of 200 nodes | Under 50 ms |
| Native memory of one instance | At most 32 MB. The builder refuses more, and says which nodes take it |

## 8. Checks only the owner can make

| When | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D11, after reading phase 8's close. **D1** (a package of its own), **D6** (loops) and **D8** (edits restart held notes) shape the most |
| Checkpoint 9a (M10) | Make an instrument from nothing in the graph window. Is it clear what connects to what? Does the sound follow your edits as you expect? What do you look for and not find? |
| Checkpoint 9b (M14) | Follow the tutorial. Play the twelve graphs. Which would you use in a scene? |
| M15 | Is the graph now the way to make new instruments, with hand-written ones for speed only? The answer sets the direction of the section |

## 9. Risks, and what to cut first

| Risk | Answer |
| --- | --- |
| Interpreting costs more than 1.5 times | Phase 8's S3 warns a phase early, S1 here before anything is built. If it stays above, the figure is recorded, the graph serves lighter instruments, and D5 comes back to the owner |
| Graph Toolkit does not allow what the editor needs | The model and builder do not depend on it. Two sections here have found its limits (§4) |
| Loops and drones that grow without bound | The tanh in `Feedback`, the limiter, and a bound test on every factory graph |
| A graph's sound changes when a module does | Factory graphs have golden renders from M12 |
| Phase 8 ends with other contracts than this plan assumes | M0 |
| Too much for one phase | Cut in this order: subgraphs, the semi-modular copy as a finished patch (keep the test), live values for audio, graphs beyond eight. Do not cut S1, M5 or the errors on nodes |

## 10. Implementation log

Not started.
