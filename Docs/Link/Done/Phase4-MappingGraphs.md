# Link - Phase 4: Mapping Graphs

The plan of the next phase of Link: the mapping of a route drawn as a
graph of nodes, in the style of Unity's Graph Toolkit, edited in the
hub's window and in the Unity Editor, with nodes that last in time
(filters, envelopes, the tracked envelope of Sonosthesia 1.x) and
schemas that say what range each value is expected in.

**Status: written on 2026-12-22, not started.** The owner asked for
the plan that day. Nothing of it is built, and it waits for the
owner's word (O1). Its defaults (§2.2) are the planner's and are not
confirmed.

**The number.** The owner asked for this as Phase 4. Sound analysis, a
session in space and wider protocols, which the
[Overview](../Overview.md) listed as phases 4 to 6 until then, are now 5
to 7 and still have no plan. The documents in [Done](.) keep the
earlier numbers.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md), and [Design.md](../Design.md) §24: control
  channels through the hub, the engine `link-channels`, routes, the
  window in tabs.
- [Channels.md](../../../Link/Specs/Channels.md), all of it: schemas,
  mappings, routes, hub sessions, fixtures. This phase extends each.
- [The protocol](../../../Link/Specs/Protocol.md) §5 and §16: versions,
  and a channel's description.
- [Control Channels Design](../../ControlChannels/Design.md) §4 (schemas
  and fields), §5.4 (tails), §9 (operations: *Map*, *Envelope*,
  *Smooth*) and §14 (the graph that section plans, which is not this
  one).
- [Control Signals Design](../../ControlSignals/Design.md) §18: how that
  section built a graph editor on Graph Toolkit, and what Graph
  Toolkit refused (§18.11). `Unity/AGENTS.md` has the *Graph Toolkit
  gotchas*.
- [Virtual Instrument Design](../../VirtualInstrument/Design.md) §5: the
  gesture mapping, which has the form of the hub's modulation.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).

Words: "graph" on this page is always a mapping graph (§5.1). The
graph of Control Signals is "the signals graph", and the graph that
Control Channels plans is "the channels graph". "Hub" is the Link hub.
"Session" alone is a session of Live; what the hub saves is a "hub
session". "1.x" is Sonosthesia 1.x, in the repository
`sonosthesia-unity-packages`.

## Contents

1. [What phase 4 delivers](#1-what-phase-4-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 4 delivers

```mermaid
flowchart LR
    subgraph SPEC["Link/Specs"]
        G["Graphs.md:<br/>the graph, its nodes,<br/>how it is worked out"]
        C["GraphNodes.json:<br/>each node type's ports<br/>and options"]
        F["Fixtures/graph:<br/>records in, records out"]
    end
    subgraph HUB["Hub"]
        E["link-channels:<br/>the graph engine (Rust)"]
        R["a route:<br/>graph, tick, tail"]
        W["the window:<br/>the graph view"]
        E --- R
        W -- "set_route" --> R
        R -- "probe: live values" --> W
    end
    subgraph UNITY["Unity"]
        GT["Graph Toolkit editor:<br/>.linkgraph"]
        CS["the graph engine (C#)"]
        OP["LinkGraphMap:<br/>a graph between two<br/>channels of a scene"]
        GT -- "import" --> CS --> OP
    end
    FILE[("name.linkgraph.json")]
    C --> E
    C --> W
    C --> GT
    F --> E
    F --> CS
    W <-- "import, export" --> FILE
    GT <-- "import, export" --> FILE
```

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the spikes | M0, M1 |
| B | The specification: the graph, the catalogue of nodes, how a graph is worked out, ranges on fields, protocol 0.3, the hub session with graphs; fixtures | M2 |
| C | The engine in the hub: graphs without time, then ticks, filters, envelopes and tails; mappings of Phase 3 converted; ranges; live values for the window | M3, M4 |
| D | The window's graph view: the canvas, nodes, wires and options, then curves, envelopes, live values, ranges and templates | M5, M6 |
| E | Unity: ranges, the engine in C#, the operation that runs a graph in a scene, the Graph Toolkit editor, files both ways | M7 to M9 |
| F | Scenes, the measurements, the earlier scenes checked, the close | M10 to M13 |

**Done when:**

1. A route's mapping is a graph: input nodes with only output ports,
   output nodes with only input ports, processing nodes between them,
   joined by wires between ports of one type (M2, M3).
2. Each node type declares its role, its ports with their names and
   types, and its options, in one catalogue that the hub, the window
   and Unity all read (M2).
3. A graph made for a mapping starts with its input and output nodes
   in place, each with a port for every field of its channel's
   schema, and with the fields of one name and type already joined
   (M5, M9).
4. The nodes of §5.4 exist in both places: arithmetic, remap, a curve
   that is edited by its keys, filters, an envelope, constants, and
   those that split and join vectors and colours (M3, M4, M8).
5. A **tracked envelope** rises when a stream begins, holds while it
   lives and falls when it ends, scaled in amplitude and in time by
   inputs the author wires, and changed while it runs by another
   input. A stream that an envelope still shapes outlives its source
   (M4, M8).
6. A field of a schema declares the range its values are expected
   in. The range travels in a channel's declaration, shows on the
   ports and bars of both editors, and a remap can take it as its
   range (M2, M4, M7).
7. The hub's window edits a graph while streams pass: nodes are
   added from a menu, wired, moved and removed; a curve is drawn and
   dragged; each port shows its present value, from the hub (M5, M6).
8. Unity edits the same graph in a Graph Toolkit window, and a
   component runs it between two channels of a scene with no hub
   (M8, M9).
9. One file passes between the two: a graph written by the window
   opens in Unity and one written by Unity loads in the hub, and each
   gives the same values, held by the fixtures (M6, M9).
10. Every hub session of Phase 3 still loads and does what it did:
    its mappings are read as graphs (M3, M12).
11. Nothing on the path of a stream allocates in steady state, in
    the hub or in Unity; a route with a graph adds no measurable
    delay to the hub's MIDI path, ticking included (M4, M8, M11).
12. Four scenes are built by their builder and pass their tests; the
    eighteen scenes of Phases 1 to 3 still pass theirs (M10, M12).
13. The owner has tried the two editors at the two checkpoints, and
    what the owner said is acted on or in the backlog (M6, M10).

Not in phase 4, and not to be started: a graph with several source
channels or several destinations; a graph that begins or ends streams
of its own (an arpeggio, one stream split into many); a wire that
carries a channel (the channels graph of
[Control Channels](../../ControlChannels/Design.md) §14); loops and
delays in a graph; subgraphs; musical time, a state value or a MIDI
controller as an input of a graph; oscillators and random values; a
formula written as text; a graph sent from a scene to the hub, or
edited in both places at once; units on fields; the accumulation of
1.x, which reduces many voices to one value; any change to *Map*,
*Envelope* or *Smooth* of Control Channels or to the gesture map of
Virtual Instrument; a headset on the owner's head.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-22

From the request for this plan:

| Question | Decision |
| --- | --- |
| The number | Phase 4 |
| What is built | A graph view, in the hub and in Unity, that maps channels of different schemas, in the style of Unity's Graph Toolkit |
| Nodes | Graph input, graph output and processing nodes. Each node type declares the names and types of its input and output ports: float, Vector2, Vector3, colour, and others as needed |
| Roles | Input nodes have only output ports. Output nodes have only input ports. Processing nodes have both |
| A new graph | A graph is made for a mapping, with its input and output nodes made beforehand, each with ports that reflect its channel's schema |
| The first nodes | Basic arithmetic, remap, an editable float curve, filters, an envelope, constants |
| Tracked envelopes | The concept of 1.x is ported: an attack and a release phase, scaled in amplitude and in time from input fields the author chooses, and modulated by other fields |
| Ranges | Schemas declare the ranges expected of their values |
| Unity | Built with Graph Toolkit |
| The hub | Built with the most fitting web front end. The planner may look at the frameworks that exist or write one |

Earlier decisions that bind this phase ([Design](../Design.md) §15.1,
[Phase 3](Phase3-ChannelsAndRouting.md) §2.1): performance and
low delay first; the protocol and what is a contract are specified in
`Link/Specs`; the hub is a Rust core with a Tauri window; a scene
cannot change the hub; 1.x is a source of ideas and not a constraint;
documents only until the owner says otherwise.

### 2.2 The defaults

All are the planner's, written on 2026-12-22, and **not confirmed**,
except the rows marked **owner**.

| # | Question | Decision | Where |
| --- | --- | --- | --- |
| D1 | The phase's number | **Owner:** 4. The three phases with no plan become 5 to 7 | Above |
| D2 | What a graph is | The inside of one route's mapping: it works on the values of **one stream** of one source channel and writes one stream of one destination channel. A wire carries one value. It is not the channels graph of Control Channels, in which a wire is a channel; that graph's mapping node could later open one of these | §5.2 |
| D3 | Port types | The six types of a field: float, vector2, vector3, colour, quaternion and id. A wire joins two ports of the same type only; a node converts. A gate is a float, 0 or 1 | §5.2 |
| D4 | Roles | **Owner:** input, output, processing. Inputs: *Source*, *Stream*, *Constant*. Output: *Destination*. A constant is an input node: a value the author brings into the graph | §5.2 |
| D5 | Where a node type is declared | In one file, the **catalogue** (`Link/Specs/GraphNodes.json`): role, ports, options, and what the engine must know of it. The engine in Rust, the window and the Unity editor read it or are tested against it | §5.2 |
| D6 | A new graph | **Owner:** made with its input and output nodes. *Source*, *Stream* and *Destination* are there from the start; fields of one name and type are joined by a wire | §5.2 |
| D7 | A destination field with no wire | It is not written. The hidden copy by name of Phase 3 becomes wires that are drawn | §5.2 |
| D8 | The nodes | **Owner:** arithmetic, remap, curve, filters, envelope, constant, tracked envelope. The planner adds what vectors, colours and the mappings of Phase 3 need: split, combine, length, modulate, quantise, gradient, latch, change. About thirty types | §5.4 |
| D9 | When a value is worked out | Never written by the author. It follows from the modes of the fields: fixed at the begin, changing all through, final at the end. *Latch* holds a value from the begin | §5.3 |
| D10 | Time | A route has a **tick**: the most times a second its graph is worked out when no record arrives. 100 by default; it costs nothing for a graph that has no node of time | §5.3 |
| D11 | A stream that outlives its source | A node may **hold** its stream: the destination stream ends when its source has ended and no node holds it. A route's **tail** bounds it, 10 s by default | §5.3 |
| D12 | The tracked envelope | Attack, decay and sustain while the stream lives; a release from the level reached when it ends. Amplitude read at the begin or followed; a time scale read at the begin; a release time scale read at the end; a modulation read all through | §5.5 |
| D13 | The accumulation of 1.x | Not ported. A graph is worked out for each stream; many streams reduced to one value is the business of the bridge to Control Signals | §5.5 |
| D14 | Ranges | A field may carry `range`: two numbers, the least and the most expected, for each of its components. Expected, never enforced. No range for ids, quaternions and positions in the world | §5.6 |
| D15 | How a range travels | Protocol 0.3: a block after the fields of a channel's description, which a reader of 0.2 ignores. `Channels.md` gives the ranges of the schemas it lists | §5.6 |
| D16 | Who declares a range in Unity (**open, O2**) | Preferred: the schemas of Control Channels declare them, in a phase of that section. Until it exists, a table in Link's packages gives them by schema and field name | §5.6 |
| D17 | Where the graph is specified | A new document, `Link/Specs/Graphs.md`, beside `Channels.md`, with the catalogue file and fixtures in `Fixtures/graph` | §5.7 |
| D18 | Where a graph is kept | Inside its route, in the hub session, whose version becomes 2. A graph alone is a file, `<name>.linkgraph.json`, in a folder of graphs (`Link/Graphs`), where both editors import and export | §5.7 |
| D19 | Templates | A template is a graph file in `Link/Graphs/Templates`. It fits a route when the fields it wires exist at both ends. The six default mappings of contacts to notes become templates | §5.7 |
| D20 | The mappings of Phase 3 | Still read. An `assignments` mapping is turned into a graph when it is loaded, value for value; the mapping fixtures of Phase 3 stay and must pass through the conversion. The engine runs graphs only | §5.7 |
| D21 | The assignment editor of the *Routes* tab (**open, O4**) | Leaves the window: the graph view takes its place, and its curve view serves in the curve node | §5.9 |
| D22 | How many engines | Two, Rust in the hub and C# in Unity, held together by the fixtures. The window has none: it shows the values the hub works out, and draws shapes | §5.8, §5.9 |
| D23 | The window's graph view | The window's own, in Preact and SVG, unless spike S1 shows that a library does better on the points of §5.9. The owner left the choice to the planner | §5.9 |
| D24 | Live values in the window | A **probe**: for the route being edited, the hub sends the value at every port for one stream, a few times a second, only while the window asks | §5.8 |
| D25 | The Unity package (**open, O3**) | A new package of this section, `com.sonosthesia.link.graph`, which refers to the channels core only: a scene runs a graph with no Link client. **This is a dependency between areas**, as `com.sonosthesia.link.channels` is | §5.10 |
| D26 | Does Unity run graphs, or only draw them (**open, O3**) | It runs them: a component, `LinkGraphMap`, works a graph between two channels of a scene, with the same values as the hub | §5.10 |
| D27 | The editor in Unity | **Owner:** Graph Toolkit. A graph type of its own, asset `.linkgraph`, with an importer that makes the asset a scene runs. A menu exports it as `.linkgraph.json` and imports one | §5.10 |
| D28 | How a graph made in Unity reaches the hub | As a file. A scene cannot change the hub (Phase 3, D9) | §5.7 |
| D29 | A tail in a scene | Control Channels' own: the output stream ends with its input, and the operation writes on through the tail until the graph lets go. Over the network a tail does not travel (Phase 3, D8), so the hub keeps the destination stream alive instead | §5.10 |
| D30 | Scenes | Four, under `Unity/Assets/Scenes/Link/Phase4`, each with its hub session | §5.12 |
| D31 | Checkpoints | Two: after the window's graph view (M6) and after the Unity editor and the scenes (M10). The agent stops at each | §7 |
| D32 | Cost | Measured, with budgets from what exists: no allocation on a stream's path; a record through a graph that does what the six assignments of Phase 3's spike S3 did costs at most twice what it cost then; the hub delay of a MIDI message unchanged while a hundred streams tick | §6, M11 |

### 2.3 Choices considered and not taken

Kept here so that they are not proposed again as new.

| Subject | Taken | Not taken, and why |
| --- | --- | --- |
| What a wire carries | A value of one stream | A channel: that is the channels graph of Control Channels (its Phase 5, no plan), which joins operations. The two fit one inside the other and neither replaces the other |
| Graphs and the assignments of Phase 3 | One engine, for graphs; assignments converted | Two engines side by side: every rule (when, tails, rates, errors) would be written and tested twice |
| The hidden copy by name | Wires drawn at creation | A copy that no wire shows: a graph that writes a field with nothing leading to it cannot be read |
| "When" on each node | Derived from field modes, with *Latch* | A choice on every node, as each assignment of Phase 3 has: thirty node types would each need the rule |
| An engine in the window | None: the hub's probe | A third engine in TypeScript, as `curve.ts` is for assignments: filters and envelopes have state, which a second engine beside the hub's could not share |
| Ranges | A pair on a field, expected | Enforced ranges (a clamp at the source): a hard strike would be cut. A range for each component: no schema of today needs it |
| The window's library | Its own view (D23), subject to S1 | Taken as given without a spike: see §5.9 for the candidates |
| The Unity side | Runs graphs too | An editor only, whose graphs run in the hub alone: a scene with no hub would still need *Map*, and the question of Phase 3's close (the hub or the scene for a mapping) would stay open |

### 2.4 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | May the phase start | It does not |
| O2 | **Who declares ranges in Unity (D16).** The schemas are made in code in `com.sonosthesia.channels` (`pointer`, `collision`, `touch` and the pitched three), in the MIDI bridge (`note`), in Virtual Instrument (`gesture`, which already has `GestureSchema.RangeOf`) and in procgeo's bridge (`surfaceTouch`). None of those packages is this section's. Preferred: a small phase of Control Channels (its number 8: 4 and 5 are kept for notes and the channels graph) gives a field definition a range and declares the ranges of that section's schemas; the other sections follow in their own time. The alternative keeps every other section untouched: a table of ranges by schema and field name in Link's packages, which a scene may add to | Stages A to D need neither: the hub knows the ranges of the schemas of `Channels.md` by name. At M7, if Control Channels has not built it, the table is built, and the plan says which was used |
| O3 | **Whose is the Unity side, and does it run graphs (D25, D26).** A graph that runs in a scene needs the channels core and nothing of Link. Default: a package of this section on the channels core alone. Alternatives: the same assemblies inside `com.sonosthesia.link.channels` (no new package, and the Link client comes with it); or a package of Control Channels, planned there with its Phase 5 | Stages A to D need no answer. At M7 the default is built |
| O4 | **Does the assignment editor leave the window (D21).** The owner found the *Routes* tab functional and said it would be refined later. The graph view is offered as that refinement | It leaves. Checkpoint 1 asks whether a simple route is still quick to make |
| O5 | The other defaults of §2.2, among them the file's name and folder, the new document `Graphs.md`, the package's name and the tick of 100 | They are taken as written |

## 3. Rules

1. **Work only on** `Link/`, `Unity/Packages/com.sonosthesia.link`,
   `Unity/Packages/com.sonosthesia.link.channels`, the new
   `Unity/Packages/com.sonosthesia.link.graph`, this section's folders
   under `Unity/Assets` (`Scenes/Link`, `Editor/Link`, `Tests/Link`),
   `Docs/Link`, and the lines about this section in the two
   `AGENTS.md` files. `Unity/Packages/manifest.json` is edited only to
   list the new package's tests.
2. **No package of another section is changed.** If the owner answers
   O2 with a phase of Control Channels, that phase has its own plan
   and its own rules. What this phase finds for other sections is
   written in [Backlog](../Backlog.md) §8.
3. **The dependencies hold and are tested.**
   `com.sonosthesia.link.graph` refers to `com.sonosthesia.channels`
   only, and its engine assembly to nothing. `com.sonosthesia.link`
   still refers to the MIDI core alone. No channels, MIDI or
   instrument package refers to a package of Link.
4. **The specification comes first.** A node type is in `Graphs.md`
   and in the catalogue, with a fixture, before either engine works
   it out. A change that changes values changes the fixtures in the
   same commit.
5. **The first fixture of each node type is written by hand** from
   the specification, not produced by an engine.
6. **The fixture is the judge.** The engine in Rust and the engine in
   C# are each tested against the fixtures, never only against each
   other.
7. **The catalogue is the one list of nodes.** A test in each of the
   three programs fails when a node type, a port or an option it
   knows differs from the catalogue.
8. **A value is a function of the records and their times.** No node
   reads a clock of its own. A filter or an envelope worked out at
   other moments gives the same curve, sampled elsewhere.
9. **Old sessions load.** Every hub session of Phase 3, in
   `Link/Sessions` and in the fixtures, loads in the new hub and
   gives the records it gave.
10. **A route is never on another message's path**
    (Phase 3, rule 6). The tick is worked out under the channels'
    lock, which no MIDI message takes. M1 measures it and M11 again.
11. **No stuck stream.** A tail is bounded by the route's `tail`. A
    source lost, a route changed or removed and a session loaded end
    their streams at once, tails included.
12. **Nothing is lost silently.** A stream ended by the tail's bound,
    and a stream stolen in its tail, are counted and shown.
13. **Nothing on a stream's path allocates in steady state**, in the
    hub once a route is bound, and in Unity once a graph is enabled.
14. **A probe costs nothing unless asked for.** With no window
    watching a graph, the hub works out and sends nothing more.
15. **A scene cannot change the hub** (Phase 3, rule 11). A graph
    goes from Unity to the hub as a file.
16. **Graph Toolkit.** Spikes use a graph type of their own, never
    the one scenes use. A node class that a saved graph uses is not
    renamed or removed (a graph that names a class that is gone loads
    a node that cannot be removed: `Unity/AGENTS.md`).
17. **Tests need no person, no device and no second Editor.** The
    window is seen through its capture harness, the scenes through
    `ScriptedHub` and their captures.
18. **Look at every capture**: each scene's, each state of the graph
    view, and each graph in the Graph Toolkit window where a capture
    can be made.
19. **One Editor.** Never start a second one on `Unity/`.
20. **Git.** Work on `dev`. Commit or push only when asked.
21. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
22. **Stop at the checkpoints of M6 and M10** and wait for the owner.

## 4. Environment and starting point

On 2026-12-22:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15). Rust through rustup, Node for the window, Unity 6000.7.0f1 (`~/.unity/bin/unity`), Ableton Live 11 Suite |
| Protocol | Version 0.2. A channel's description is a schema's name and its fields, each a name, a type and a mode ([Protocol](../../../Link/Specs/Protocol.md) §16.1). A receiver ignores bytes after the fields it knows (§5), so a block may be added after the fields |
| A mapping today | A list of assignments, one for each destination field: constant, copy, remap, curve, modulation, with a step and a `when` ([Channels.md](../../../Link/Specs/Channels.md) §5). A destination field with no assignment is a copy of the source field of its name. Four mapping fixtures |
| The engine | `link-channels`: `CompiledMapping` (each assignment resolved to offsets in a row of floats), `RouteRun` (admission, limits, rates, sets sent only when a value changed). No allocation per record. A record through six assignments costs 0.26 to 0.62 µs ([Design](../Design.md) §24.3) |
| Time in the hub | None of its own. A mapping is worked out when a record arrives. `age` is read at a record, so a value that follows it moves only while sets arrive. The thread `link-routes` wakes every millisecond while a route holds sets back for its rate. Phase 3 left out "envelopes, smoothing or arpeggios in the hub" |
| The end of a stream | A destination stream ends when its source ends. Values written in a tail do not travel (Phase 3, D8) |
| The window | Preact with `htm`, no JSX step; views are functions of a summary; the *Routes* tab has an `AssignmentEditor` and a `CurveView`, and works values out itself (`curve.ts`). 49 tests, and captures through Playwright (`npm run capture`). On the Mac the window is WebKit |
| Ranges | None anywhere. A schema's units and usual values are in documents and comments. The default mappings hold the only numbers (`approachSpeed` 0 to 2, `momentum` 0 to 1.5, `force` 0 to 20: Channels.md §8.4). The window scales a bar by the largest value it has seen |
| Unity, Link | `com.sonosthesia.link` and `com.sonosthesia.link.channels`. No Unity code reads a mapping: the builder of Phase 3 writes sessions as text. `ScriptedHub` takes a route as a function |
| Unity, Control Channels | *Map* (ranges, a curve, a gradient, a step, no modulation), *Envelope* (hold or pulse, straight stages, a scale read at the begin, the tail lengthened), *Smooth* (One Euro or a time constant), all on `FollowOperation`, which keeps one output stream for each input stream and can lengthen a tail. Link's `LinkPitchOperation` is a `FollowOperation` outside that section, so the base serves from another package. A field definition has a name, a type and a mode, and no range |
| Graph Toolkit | A module of the Editor in 6000.7 (`Unity.GraphToolkit.Editor`), not a package. Control Signals uses it: a graph class, node classes whose ports come from a table of signatures, an importer that compiles to a flat program, errors shown through `OnGraphChanged`. `ChannelSchemaNode` of the channels-signals bridge already makes a port for each field of a schema named in a text option. No node of that editor has an interface of its own. What it found refused: an `AnimationCurve` option that did not persist, a dropdown filled from data, the size of a node ([Control Signals Design](../../ControlSignals/Design.md) §18.11) |
| Graph Toolkit's documents | Read on 2026-12-22 for 6000.7: a script can make a graph (`GraphDatabase.CreateGraph`), add nodes and join ports (`Graph.AddNode`, `Graph.Connect`); a node's interface can be drawn by a `NodeView<T>`; `Graph.IsConnectionAllowed` decides which ports join. Setting an option from a script is not documented, though the builders of Control Signals do it (`TrySetValue`, with the option's exact type). Spikes S2 and S3 check each |
| 1.x | Tracked envelopes are in `com.sonosthesia.trigger` (`TriggerImplementation`), on `com.sonosthesia.envelope`, and driven from touches, collisions and notes by `com.sonosthesia.interaction` (read on 2026-12-22; §5.5 says what they do) |
| Open checks of the owner | The notes of Phase 3 are not yet heard, and the loop through Live is to be run again ([Backlog](../Backlog.md) §1). Neither blocks this phase. The *Routes* tab was passed as "functional, we'll refine it later" |

## 5. Design fixed for this phase

This chapter is the design the phase builds. All of it is **Not
built**. When a milestone builds a part, that part moves to
[Design](../Design.md) with what was measured, and what is a contract
moves to the specification (rule 4). Names of members and of files
here are a draft: M2 fixes them.

### 5.1 Words

| Word | Meaning |
| --- | --- |
| **Mapping graph**, **graph** | What a route does to each stream, drawn as nodes and wires. It replaces the list of assignments |
| **Node** | One step of a graph. It has a type, ports and options |
| **Port** | Where a value enters or leaves a node. It has a name and a type |
| **Wire** | From one output port to one input port of the same type. An output may feed many inputs; an input takes one wire |
| **Option** | A setting of a node that is written and not wired: a range, a curve, a choice |
| **Role** | Input, output or processing |
| **Catalogue** | The file that declares every node type |
| **Evaluation** | One working-out of a graph for one stream, at one time |
| **Tick** | An evaluation made because time passed, not because a record came |
| **Hold** | What a node does when it keeps its stream alive after the source has ended |
| **Tail** | The time between the end of a source stream and the end of its destination stream |
| **Probe** | The values at the ports of a graph for one stream, sent to the window |
| **Template** | A graph file kept to start other graphs from |
| **Declared range** | The range a schema says a field's values are expected in |

### 5.2 The graph

```mermaid
flowchart LR
    subgraph SRC["Source: touch"]
        s1(["approachSpeed"])
        s2(["depth"])
        s3(["position"])
        s4(["partSpeed"])
    end
    R1["Remap<br/>in: declared"]
    SP["Split"]
    TE["Tracked Envelope"]
    SM["Smooth"]
    subgraph DST["Destination: glow"]
        d1(["level"])
        d2(["size"])
    end
    s1 --> R1 -- "amplitude" --> TE
    s2 -- "modulation" --> TE
    s4 -- "releaseTime" --> TE
    s3 --> SP -- "x" --> SM --> d2
    TE -- "value" --> d1
```

**A graph belongs to a route**: one source channel and one destination
channel, each with its schema. It is worked out for each stream of the
source by itself; nothing in it sees another stream.

**Roles** (the owner's rule, checked when a graph is read):

| Role | Ports | Nodes |
| --- | --- | --- |
| Input | Outputs only | *Source*: a port for each field of the source schema. *Stream*: `gate` (1 while the source stream lives, 0 after), `age` (seconds since the begin), `release` (seconds since the source ended), the names Control Channels gives the same values. *Constant*: a value of a chosen type |
| Output | Inputs only | *Destination*: a port for each field of the destination schema |
| Processing | Both | Every other node (§5.4) |

- A graph has exactly one *Source* and one *Destination*. Neither can
  be removed in the window; where Graph Toolkit lets one be removed,
  the graph shows an error and a menu puts it back.
- **A new graph** has *Source*, *Stream* and *Destination*, and a wire
  from each source field to the destination field of the same name
  and type.
- **A destination port with no wire** is not written, unless a value
  is written on the port itself. Any input port with no wire has such
  a value, shown beside it, as Graph Toolkit shows one.

**Types.** The six types of a field: `float`, `vector2`, `vector3`,
`colour`, `quaternion`, `id`. A wire joins two ports of the same type.
Nothing converts by itself: *Split*, *Combine*, *Length*, *Gradient*
and *To Float* convert. A node of arithmetic has a **type option**
(float by default) that gives its ports their type, as the operation
nodes of Control Signals have. Each type has its colour, the same in
both editors.

**The catalogue**, `Link/Specs/GraphNodes.json`, is how "each node
type declares its ports" is kept true in three programs:

```json
{ "type": "remap", "role": "process", "category": "Shape", "title": "Remap",
  "inputs": [ { "name": "value", "type": "float", "default": 0 } ],
  "outputs": [ { "name": "value", "type": "float" } ],
  "options": [ { "name": "in", "type": "range", "default": "declared" },
               { "name": "out", "type": "range", "default": [0, 1] },
               { "name": "clamp", "type": "bool", "default": true } ],
  "time": false, "holds": false }
```

- The engine in Rust checks a graph against it and is tested to
  implement every type in it.
- The window draws every node, and fills its menu of nodes, from it.
  A node type needs code in the window only when it has an editor of
  its own (a curve, an envelope, a gradient).
- Unity has one node class for each type, because Graph Toolkit lists
  classes in its menu; each takes its ports and options from the
  package's copy of the catalogue, and a test fails when that copy
  differs from the file in `Link/Specs`.

**Errors** are shown on the node or the port they belong to, with a
code, in both editors, and in the route's errors
(Channels.md §7 gains the codes):

| Code | When |
| --- | --- |
| `unknown-node` | A node type the reader does not know. It is kept as it is, and what depends on it is not written |
| `type-mismatch` | A wire between ports of two types |
| `cycle` | A wire that closes a loop |
| `missing-port` | A wire to a port its node no longer has: a field gone from a schema, or retyped. The wire is kept and shown |
| `invalid` | An option that cannot be read; a second wire into one input; no *Source* or no *Destination* |
| `no-range` | A remap set to the declared range of a port that has none |

A destination field whose way back to the inputs passes an error is
not written. The others work, as the assignments that still fit do
today.

### 5.3 How a graph is worked out

A graph is compiled once, when its route binds or the graph changes:
its nodes are put in order, each output is given a place in a row of
floats, and each node that remembers is given a place in a row of
state. Each stream in flight has one of each row. An evaluation runs
the nodes in order for one stream. It allocates nothing.

**When.** A graph is worked out at these moments, each with a time on
the hub clock:

| Moment | What is read | What is written |
| --- | --- | --- |
| The source begins | Fixed and changing source fields | The destination's begin: its fixed fields, and its changing fields |
| A set arrives | The fields it carries | A set, of the changing fields whose value differs from the one last sent |
| A tick | Nothing new: time has passed | The same |
| The source ends | Its final fields. `gate` becomes 0 | If no node holds the stream: the destination's end, with its final fields. Otherwise a set, and the tail begins |
| The tail ends | | The destination's end, with its final fields and the source's reason |

- **A fixed destination field** takes the value its wire gives at the
  begin, and keeps it. **A final one** is worked out at the
  destination's end.
- **A final source field** holds its default until the source ends.
  It is of use at the end and in the tail: `partSpeed` as the time
  scale of a release is the example. A fixed destination field that
  depends on one is a warning.
- **The author never says when** (D9). *Latch* holds what its input
  was at the begin, for a changing value that must not move.
- **Time.** A node of time (a filter, an envelope, `age`) is worked
  out from the times of the evaluations, never from a clock of its
  own (rule 8). An envelope is a function of the begin, the end and
  now; a filter moves by the time since the last evaluation. So the
  hub at 100 ticks a second and a scene at 72 frames a second draw
  the same curve.
- **The tick** is the route's: `tick`, evaluations a second, 100 by
  default, 0 for none. A graph is ticked only when it holds a node of
  time, which the catalogue marks. The thread `link-routes`, which
  already wakes for rates, ticks the streams of such routes. A
  route's `rate` still limits the frames of sets it writes.
- **Holding.** A *Tracked Envelope* in its release holds its stream,
  and an *Envelope* that has not finished. The tail ends when no node
  holds, or at the route's `tail` (seconds, 10 by default), which is
  counted. A graph that holds needs a tick: `tick` 0 with a node that
  holds is an error of the route.
- **A stream in its tail is in flight.** It counts against the
  route's limit; *steal oldest* takes the oldest stream in its tail
  before any that lives.
- **Ends that do not wait.** A source lost, a route changed, removed
  or switched off, and a session loaded end the destination stream at
  once, tail or not (rule 11).
- **A graph changed while streams pass** applies at the next
  evaluation. A node keeps its state when its id and type are the
  same, so an envelope being edited does not start again; fixed
  fields keep what they had.
- **Demand.** The hub asks a source's owner for the fields that the
  *Source* ports with a wire leading to the *Destination* name, as it
  asks today for the fields the assignments read.

```mermaid
sequenceDiagram
    participant A as Source's owner
    participant R as Route and its graph
    participant B as Destination's owner
    A->>R: begin (fixed and changing fields)
    R->>B: begin
    A->>R: set
    R->>B: set, of what changed
    Note over R: ticks: envelopes and filters move
    R->>B: sets
    A->>R: end (final fields)
    Note over R: gate 0. A tracked envelope releases and holds the stream
    R->>B: sets, through the tail
    Note over R: nothing holds, or the tail's bound
    R->>B: end (final fields, the source's reason)
```

### 5.4 The nodes

Every type is in the catalogue. Ports are float unless said; *typed*
means the node has the type option.

| Category | Node | In | Out | Options, and what it does |
| --- | --- | --- | --- | --- |
| Input | **Source** | | Each source field | Made with the graph |
| | **Stream** | | `gate`, `age`, `release` | Makes its graph one of time when `age` or `release` is wired |
| | **Constant** | | `value`, typed | Its value |
| Output | **Destination** | Each destination field | | Made with the graph |
| Math | **Add**, **Subtract**, **Multiply**, **Divide** | `a`, `b`, typed | `value` | Component by component. A division by 0 gives 0 |
| | **Min**, **Max** | `a`, `b`, typed | `value` | |
| | **Negate**, **Abs** | `value`, typed | `value` | |
| | **Power** | `value`, `exponent` | `value` | A negative base gives 0 |
| | **Clamp** | `value`, `min`, `max` | `value` | |
| | **Mix** | `a`, `b` typed; `t` | `value` | `a + (b − a) × t` |
| | **Select** | `value`, `threshold`; `a`, `b` typed | `value` | `a` when `value` is at least `threshold`, else `b` |
| | **Scale** | `value` vector; `by` | `value` | A vector or colour by a float |
| Shape | **Remap** | `value` | `value` | `in`, `out`: two numbers, or *declared* (§5.6); `clamp`. The remap of Channels.md §5 |
| | **Curve** | `value` | `value` | As *Remap*, through a shape: a power, a smooth step, steps, or **keys** that are edited (up to sixteen, each a time, a value and its two slopes; straight, smooth or stepped between two keys) |
| | **Quantise** | `value` | `value` | To a size, or to a scale (a root and its degrees): the step of Channels.md §5 |
| | **Modulate** | `base`, `modulator` | `value` | `op` (multiply, add, max, min) and `amount`, with the formulas of Channels.md §5 |
| | **Gradient** | `value` | `colour` | Up to eight stops, over 0 to 1 |
| Vectors | **Split** | `value`, typed | `x`, `y`, `z`, `w`, or `r`, `g`, `b`, `a` | |
| | **Combine** | The components | `value`, typed | |
| | **Length** | `value` vector | `value` | |
| | **HSV** | `h`, `s`, `v`, `a` | `colour` | |
| | **Euler** | `value` quaternion | `value` vector3 | Degrees |
| | **To Float** | `value` id | `value` | |
| Time | **Latch** | `value`, typed | `value` | `at`: the begin (default) or the source's end. Holds what its input was then |
| | **Change** | `value`, typed | `value` | The input less what it was at the begin; or, for a float, divided by it. The *Relative* and *Normalized* of a 1.x extractor |
| | **Smooth** | `value`, typed | `value` | A time to rise and a time to fall, in seconds. It starts at its input's first value |
| | **One Euro** | `value`, typed | `value` | The least cutoff, `beta`, the cutoff of the derivative: the filter Control Channels' *Smooth* and 1.x both have |
| | **Slew** | `value` | `value` | The most it may rise and fall each second |
| | **Speed** | `value` | `value` | Its change each second, smoothed over a time |
| Envelopes | **Envelope** | `amplitude`, `time`, `modulation` | `value`, `weight` | §5.5: one shape from the begin, whatever the stream does after |
| | **Tracked Envelope** | `amplitude`, `time`, `releaseTime`, `modulation` | `value`, `weight` | §5.5 |

- The four kinds of Phase 3 are here as nodes, so that an old mapping
  becomes a graph with nothing lost (§5.7): *Remap*, *Curve*,
  *Modulate* with *Clamp*, *Quantise*, *Latch* for `when: begin`,
  *Split* and *Combine* for components.
- M0 may drop *Slew*, *Speed*, *Euler* or *HSV* if time is short, and
  says so; the others are the phase.

### 5.5 Envelopes, and what is ported from 1.x

**What 1.x does** (read on 2026-12-22 in `com.sonosthesia.trigger`,
`com.sonosthesia.envelope` and `com.sonosthesia.interaction`; the
classes named *Tracked* were merged into `Trigger` in November 2025,
and the model is the same):

- A trigger holds **voices**, each known by an id, so that the one
  that started can be updated and ended: that is what "tracked" means.
  A voice has a **value** (an amplitude, which may follow its input)
  and a **weight** (the output of an envelope); it gives their
  product.
- **Start**: an envelope (attack, decay, sustain by default) scaled
  in time by an *attack* factor read once from the event.
- **Update**: the value is set again from the event, when its
  extractor follows.
- **End**: a release envelope of a duration read from the event,
  scaled in amplitude so that it starts from the weight reached: no
  jump.
- **Pulse** is the other mode: the start envelope plays whole,
  whatever the event does, and no end is needed.
- The value comes from an **extractor**: a field of the event
  (velocity, distance, twist, a note's velocity or pressure), which
  is latched at the start, followed, taken relative to its first
  value or divided by it; then **modulated** by another value (a
  hand's curl, tension or pinch: add, multiply, max or min, with a
  scale and an offset); then shaped (a curve, a remap, a clamp).
- Voices are then **accumulated** into one signal: sum, max, min or a
  weighted mean.

**What the graph makes of it.** The extractor's parts are nodes that
exist for every use (*Source* ports, *Latch*, *Change*, *Modulate*,
*Curve*, *Remap*), so the envelope node keeps only what is its own.

```mermaid
stateDiagram-v2
    [*] --> Attack: the source begins
    Attack --> Decay: attack time × time
    Decay --> Sustain: decay time × time
    Attack --> Release: the source ends
    Decay --> Release: the source ends
    Sustain --> Release: the source ends
    Release --> [*]: release time × releaseTime. The stream is let go
```

**Tracked Envelope.**

| Port | Read | Does |
| --- | --- | --- |
| `amplitude` (in, 1) | At the begin and held; or, with the option *track*, at every evaluation while the stream lives, and kept at its end | Scales the output: 1.x's value |
| `time` (in, 1) | At the begin | Multiplies the attack and decay times: 1.x's attack factor |
| `releaseTime` (in, 1) | At the source's end | Multiplies the release time. A final field of the source may feed it |
| `modulation` (in, 1) | At every evaluation, the tail included | Changes the output as *Modulate* does, with the node's `op` and `amount` |
| `weight` (out) | | The shape alone, 0 to 1 |
| `value` (out) | | `weight × amplitude`, then the modulation |

- **Options**: the attack (seconds, and its ease), the decay, the
  sustain level, the release (seconds, and its ease), *track*, the
  modulation's `op` and `amount`, and *holds* (on by default).
- **An ease** is a name from a short list given by formula in
  `Graphs.md` (straight, and the usual in, out and in-out of two or
  three powers), or keys, as a curve has.
- **The release starts from the weight reached**, also when the
  source ends during the attack. A time of less than a millisecond is
  no time at all, as in 1.x.
- **It holds its stream** until its release is done (§5.3).

**Envelope** is 1.x's pulse: a shape played from the begin (attack,
hold and release; or attack, decay, sustain, a hold in seconds and
release; or keys over a duration), with `amplitude` and `time` read at
the begin and `modulation` all through. It takes no notice of the
source's end, and holds its stream until it is done. A collision,
whose stream may end within a frame, is its use.

**What differs from 1.x, and why:**

| 1.x | Here | Why |
| --- | --- | --- |
| The start envelope may be any shape, one that falls to zero included | Attack, decay and sustain only | A shape that ends by itself is the *Envelope* node |
| Time is the frame's | Time is the record's (rule 8) | The same curve at any rate, and fixtures that two engines agree on |
| Modulation acts on the value before the envelope | It acts on the output | The same for a product; simpler to read on a node |
| Accumulation of voices | Not ported (D13) | A graph is one stream's. In a scene, the bridge to Control Signals reduces streams |
| Twenty-six eases | A short list, and keys | Each ease is a formula in a specification that two engines must match |

### 5.6 Ranges

**A field of a schema may declare a range**: the least and the most
that its values are expected to take.

```json
{ "name": "approachSpeed", "type": "float", "mode": "fixed", "range": [0, 2] }
```

- **Expected, never enforced.** A value may leave its range; nothing
  clamps it. Where it does, both editors mark it.
- One pair serves every component of a vector or a colour. Ids,
  quaternions and positions in the world declare none.
- **In `Channels.md` §2**, each schema's table gains a column. The
  numbers start from the ranges of the default mappings (§8.4 there)
  and from what the scenes of Phase 3 gave ([Design](../Design.md)
  §24.8); M2 sets them and the owner reads them.
- **On the wire** (protocol 0.3): after the fields of a channel's
  description, a count, then for each range the field's index and two
  floats. A reader of 0.2 ignores it (Protocol §5); spike S7 checks.
  A declaration's ranges are the channel's own, so one drum may say
  its strikes reach 40 where the schema says 20.
- **In the hub**: a schema keeps its ranges; a hub channel's schema
  written in a session may have them.
- **In a graph**: *Source* and *Destination* ports carry the ranges of
  their fields, and a node's ports those the catalogue gives (a
  `weight` is 0 to 1). A range passes through *Split* and *Latch*.
  *Remap* and *Curve* may set `in` to **declared**, the range of what
  is wired to their input, and `out` to **declared** when they feed a
  *Destination* port. Declared ranges are resolved when the route
  binds, against the channels then shared, so one template serves
  channels whose ranges differ.
- **In the window**: a bar is scaled by its declared range; beside it
  the least and the most seen while the channel is watched, so that a
  range that does not fit what a scene gives is seen at once.
- **In Unity**: who declares is O2. Either way the bridge sends the
  ranges in its declarations and the editor shows them on ports.

### 5.7 Files, sessions and what Phase 3 made

**The specification** is a new document, `Link/Specs/Graphs.md`: the
file, the roles, the types, how a graph is worked out (§5.3 made
exact), every node with its formulas, the errors. `GraphNodes.json` is
beside it. `Channels.md` gains ranges, the route's `graph`, `tick` and
`tail`, and the new errors, and says that `assignments` is the earlier
form.

**A graph in JSON:**

```json
{ "format": "sonosthesia-link-graph", "version": 1, "name": "strike to glow",
  "from": { "name": "collision", "fields": [ ] },
  "to": { "name": "glow", "fields": [ ] },
  "nodes": [
    { "id": "source", "type": "source", "at": [0, 0] },
    { "id": "n1", "type": "remap", "at": [240, 40], "options": { "in": "declared", "out": [0.1, 1] } },
    { "id": "n2", "type": "envelope", "at": [480, 40], "inputs": { "time": 1.5 }, "options": { } },
    { "id": "destination", "type": "destination", "at": [760, 0] } ],
  "wires": [ { "from": "source.impulse", "to": "n1.value" },
             { "from": "n1.value", "to": "n2.amplitude" },
             { "from": "n2.value", "to": "destination.level" } ] }
```

- `inputs` holds the value of each input port that has no wire.
- `at` is a node's place; a reader that cannot place nodes lays them
  out by depth.
- A reader keeps a node of a type it does not know, and an option it
  does not know, and writes them back.

**In a route** the graph is a member, `graph`, beside `tick` and
`tail`; its `from` and `to` are the route's own schemas and are not
written twice. A hub session with a graph has `version` 2. Every
change in the window is still one `set_route` of the whole route.

**As a file**, `<name>.linkgraph.json`, a graph stands alone with the
schemas it was made for. The folder of graphs is `Link/Graphs` in the
repository (found as the folder of sessions is). The window's graph
view has *Import…* and *Export…*; Unity writes there too. A file
imported into a route whose schemas differ is bound as a session is:
the wires whose ports exist work, and the others show `missing-port`.

**Templates** are graph files in `Link/Graphs/Templates`. The window
lists those that fit a route (every port they wire exists, with its
type) when a route is made and in the graph view. The six default
mappings of contacts to notes (`defaults.rs`, Channels.md §8.4) become
six templates, and `make_note_route` applies one.

**The mappings of Phase 3** are read as before and turned into graphs
when a session loads, in the engine:

| Assignment | Becomes |
| --- | --- |
| `copy`, and the hidden copy by name | A wire |
| `constant` | A value on the destination port, or a *Constant* |
| `remap`, `curve` | *Remap*, *Curve* |
| `modulation` | The base's node, a node and a *Modulate* for each modulator, then a *Clamp* to the base's range |
| `step` | *Quantise*, before the clamp |
| `when: begin` | *Latch* |
| A component (`position.x`, `tint.r`) | *Split*, *Combine* |
| `age` | *Stream* |

- A converted route has `tick` 0, so that it is worked out when
  records come, as it was.
- The four mapping fixtures of Phase 3 stay as they are and are run
  through the conversion (rule 9). The sessions of the scenes of
  Phase 3 are left in the earlier form on purpose: they are the test
  that it still loads.
- A session is saved in the new form. The window says so once, when a
  session of version 1 is first changed.

### 5.8 The engine in the hub

In `link-channels`, a module for graphs beside `mapping.rs`:

- **`GraphJson`**: nodes and wires, kept as JSON where a type is not
  known.
- **`CompiledGraph`**: the catalogue applied; the nodes in order; a
  row of values and a row of state with their sizes; the fields the
  graph reads (the demand) and writes; whether it is one of time and
  whether it may hold; its errors, each with its node or port.
- **`GraphRun`** takes the place of `CompiledMapping` in `RouteRun`:
  the rows of each stream in flight, made once for the route's limit;
  `on_begin`, `on_set`, `on_end` as today, and `on_tick(now)`.
- **The conversion** of `MappingJson` to `GraphJson` (§5.7).
  `mapping.rs` then holds only what the conversion and the nodes
  share (curves, the step).
- **In the core**, `link-routes` ticks the routes whose graph is one
  of time and that have streams in flight, at each route's `tick`,
  under the channels' lock, and sends what changed.
- **The probe.** `watch_graph` names a route (and a stream, or the
  newest). While it is watched, the summary carries the value at each
  output port of that stream's row, and each node's state where it
  has a phase to show, some ten times a second. Nothing is worked out
  for it: the row is there already.
- **The summary** no longer carries every route whole ten times a
  second: a route carries a revision, and the window asks for a graph
  when its revision is new.
- **A tool**, `link-graph`: `check <file>` reads a graph against the
  catalogue and prints its errors; `run <fixture>` prints the records
  a fixture gives; `convert <session>` writes a session of Phase 3 in
  the new form. A test of `link-channels` runs `check` on every graph
  file the Unity builder wrote, as `scene_sessions` reads the
  sessions.

**Fixtures** (`Fixtures/graph/<name>.json`): two schemas, a graph, a
route's `tick` and `tail`, the records in with their times and the
ticks with theirs, the records that must come out, the errors by node
and code, and, where a node's inside matters, the value expected at a
port at a time.

```json
{ "from": { }, "to": { }, "graph": { }, "route": { "tick": 100, "tail": 10 },
  "in": [ { "record": "begin", "stream": 1, "time": 0, "fields": { "impulse": [1] } },
          { "record": "tick", "time": 10000 },
          { "record": "end", "stream": 1, "time": 20000 } ],
  "out": [ ], "errors": [ ],
  "ports": [ { "time": 10000, "stream": 1, "port": "n2.weight", "value": [0.2] } ] }
```

### 5.9 The window's graph view

Selecting a route in the *Routes* tab opens its graph, in the style of
Graph Toolkit: a canvas that is dragged and zoomed; nodes with a title
bar, their options below it, input ports on the left and output ports
on the right, each a dot in its type's colour; wires as curves in that
colour; a menu of nodes, by category, with a search, opened by a
right click or the space bar; a panel at the right for the selected
node and for the route's own settings (admission, limits, rate, tick,
tail).

| Part | Does |
| --- | --- |
| Canvas | Drag, zoom, frame all; select one or many; move, duplicate, remove; copy and paste; undo and redo of the draft |
| Wires | Dragged from a port; only ports of the same type light up; a wire dropped on an input that has one replaces it |
| Nodes | Drawn from the catalogue. A value beside each input port with no wire. *Source* and *Destination* show each field's mode and range |
| Curve | The keys dragged in the node's panel, with their slopes; the `CurveView` of Phase 3 grown |
| Envelopes | The shape drawn from its options, with a mark where the watched stream is in it |
| Gradient | Its stops, dragged |
| Live values | From the probe: at each port its present value, as a number and a bar scaled by its range; the selected port's last seconds as a trace |
| Errors | On the node or the port, with the code and its words; the route's count as today |
| Files | *Import…*, *Export…*, *Templates* |

- **Views stay functions of a summary**, and the graph view holds its
  own draft, as the editors of Phase 3 do: a summary that arrives ten
  times a second re-renders it and loses nothing that is being
  dragged or typed. A change is sent when it is finished (a node let
  go, a wire dropped, a field left), as one `set_route`.
- **The assignment editor leaves** (D21). `curve.ts` keeps the
  shapes, for drawing; it no longer works a mapping out.

**The front end (D23).** The owner left the choice open. The
candidates, as read on 2026-12-22 (spike S1 tries them; none was run
for this plan):

| Candidate | For | Against |
| --- | --- | --- |
| **The window's own view**, Preact and SVG | No dependency. The window's way of working holds: `htm`, views rendered to text in tests, the capture harness. Nodes are drawn from the catalogue, live values and the curve view sit in them as plain components, and the look is ours to match to Graph Toolkit. A mapping is some tens of nodes | Dragging, zooming at the pointer, a selection box and undo are written here, and each has its corners |
| **React Flow** (`@xyflow/react`) through Preact's `compat` | The most used library of its kind; nodes are components, so the catalogue and the curve view would serve | Made for React. Nothing found says it runs on Preact's layer; it brings a state library and its own measuring of nodes, which rendering to text may not survive |
| **Rete.js** | Not tied to one framework; has typed sockets and an engine of its own | Its drawing comes through a plug-in for a framework, and Preact has none; its engine is not wanted (D22) |
| **LiteGraph.js** | Looks like a node editor at once | Draws on a canvas: nothing to render to text, and every editor inside a node would be drawn by hand; little activity of late, by one comparison |

The planner's choice is the first, because the graphs are small and
the tests, the captures and the editors already written weigh more
here than a library's reach. S1 builds one small graph (a *Source*, a
*Remap*, a *Curve* with its keys, a *Destination*, live values) in
the first two at least, and judges: does a test render it to text;
does the capture harness drive it; does a drag hold while summaries
arrive; what it adds to the built page; how near Graph Toolkit's look
it comes; what it costs to draw a node from the catalogue. The result
and the reason go in [Design](../Design.md), whichever wins.

### 5.10 Unity

```mermaid
classDiagram
    class LinkGraphModel {
        nodes, wires
        Read(json)
        Write() json
    }
    class LinkGraphProgram {
        Compile(model, from, to)
        errors
    }
    class LinkGraphRun {
        Begin, Set, Tick, End
    }
    class LinkGraphAsset {
        json
    }
    class LinkGraphMap {
        input, output channels
        graph
    }
    class LinkMappingGraph {
        Graph Toolkit graph, .linkgraph
    }
    class LinkGraphImporter
    LinkGraphProgram --> LinkGraphModel
    LinkGraphRun --> LinkGraphProgram
    LinkGraphMap --> LinkGraphRun : one row a stream
    LinkGraphMap --> LinkGraphAsset
    LinkGraphImporter --> LinkMappingGraph : reads
    LinkGraphImporter --> LinkGraphAsset : makes
    FollowOperation <|-- LinkGraphMap
```

A new package, `com.sonosthesia.link.graph` (D25), at version 2.0.0:

| Assembly | Refers to | Holds |
| --- | --- | --- |
| `Sonosthesia.Link.Graph` | Nothing; no engine | The model and its JSON, the catalogue's copy, the compiler, the engine. It takes records and gives records, as the engine in Rust does, and is tested on the same fixtures |
| `Sonosthesia.Link.Graph.Channels` | The first, and the channels core | `LinkGraphAsset`, the graph a scene refers to; `LinkGraphMap`, a `FollowOperation` that works a graph between two channels of a channel hub |
| `Sonosthesia.Link.Graph.Editor` | The two, and Graph Toolkit | The graph type, the node classes, the importer, the files both ways, the Inspector of `LinkGraphMap` |

**`LinkGraphMap`** is evaluated at each step of the channel hub: the
step is its tick. The input's begin, its values at a step and its end
are the engine's records. **A tail** is Control Channels' own (D29):
the output stream ends when the input does, and the operation keeps
writing its changing fields through the tail, which it lengthens
until the graph lets go, as that section's *Envelope* does. It takes
its graph from a `LinkGraphAsset`, or from the text of a
`.linkgraph.json` file, so a graph made in the hub's window runs in a
scene as it is. It shows its errors in its Inspector and counts what
it refused.

**The editor.** A graph type, `LinkMappingGraph`, with the asset
extension `linkgraph`:

- **A new graph**: *Assets > Create > Sonosthesia > Link > Mapping
  Graph* asks for the two schemas, from those registered, in a small
  window of its own (Graph Toolkit cannot fill a dropdown inside a
  graph). It makes the asset with *Source*, *Stream* and
  *Destination* and the wires of §5.2, by script. The Inspector of a
  `LinkGraphMap` offers the same for its two channels.
- **Ports from a schema**: *Source* and *Destination* keep their
  schema as text options (its name, and its fields written out, as
  `ChannelSchemaNode` does), so a graph opens and is read when its
  schema is not registered, and a schema that changed is told field
  by field.
- **A node class for each type**, each a few lines: its ports and
  options come from the catalogue. Types are the CLR types that
  Graph Toolkit already colours (float, `Vector2`, `Vector3`,
  `Color`, `Quaternion`), and a small type of this package for an id.
- **Options.** Numbers, choices and ranges are options of Graph
  Toolkit. A curve's keys, an envelope's stages and a gradient's
  stops are kept as text in an option and edited in the node's own
  interface (`NodeView<T>`, with the Editor's curve and gradient
  fields), if spike S3 allows; if not, in the Inspector of a small
  asset, as Control Signals' `PulseEnvelopeShape` is.
- **Errors**: `OnGraphChanged` runs the same compiler and puts each
  error on its node or port.
- **The importer** makes a `LinkGraphAsset` from the graph; an asset
  with errors is still made, and says so.
- **Files**: *Export* writes `<name>.linkgraph.json` (to
  `Link/Graphs` by default); *Import* makes a `.linkgraph` asset from
  such a file, placing its nodes where the file says.
- **Live values** in Play Mode, beside each port, from the
  `LinkGraphMap` that is selected: if S3 allows. If not, they are in
  that component's Inspector.

**Ranges** (O2): from the schemas if Control Channels declares them;
otherwise from a table in `Sonosthesia.Link.Graph`, by schema and
field name, filled for the schemas of `Channels.md` and added to by a
scene for its own. `LinkChannelShare` reads whichever exists when it
declares a channel; in the second case the bridge package refers to
the graph package for it.

**What this is not.** *Map*, *Envelope* and *Smooth* of Control
Channels stay as they are, and so does the gesture map. Which of them
a scene should use, now that a graph does what each does, is a
question for those sections once this is built
([Backlog](../Backlog.md) §8).

### 5.11 Tests and tools

| Where | What |
| --- | --- |
| `link-channels` | Each node type on its fixtures; the catalogue against the engine; the errors, each on its node; the moments of §5.3: a tick, a tail that ends by itself and one cut by its bound, a stream stolen in its tail, a graph changed while streams pass; the four mapping fixtures of Phase 3 through the conversion; every session of Phase 3; declared ranges resolved at binding; no allocation per record or tick |
| `link-protocol` | A description with ranges, both ways; a reader of 0.2 given one |
| `link-hub-core` | Two peers and a route with a graph of time: its ticks reach the destination with no record coming; the destination ends after the source; a source lost in a tail; the probe asked for and let go; the hub delay of MIDI while routes tick |
| The window | Each node drawn from the catalogue; a graph rendered to text from a recorded summary; the commands each act sends; the shapes of curves and envelopes against the fixtures; the captures: a new graph, a wire being dragged, a curve's keys, an envelope with a stream in it, an error |
| Unity, Edit Mode | The graph fixtures through the C# engine; the catalogue's copy against the file; the dependencies of rule 3; `LinkGraphMap` on a manual clock, its tail and its allocation; a graph made by script, exported, read by `link-graph check`, imported again and found equal; protocol 0.3 against its fixtures |
| Unity, scenes | Each scene stepped with `ScriptedHub`, which takes a graph's engine as the function of a route |
| Unity, explicit | Each scene against the real hub; the cost of a step |

### 5.12 Scenes

Under `Unity/Assets/Scenes/Link/Phase4`, made by one builder (menu
*Sonosthesia > Link > Phase 4 > Create All*), which also writes each
scene's hub session to `Link/Sessions` and its graphs to
`Link/Graphs`. None exists. Each plays by itself when opened.

| Scene | Shows |
| --- | --- |
| `1 Strike Envelopes` | Balls fall on a floor, as in Phase 3's loopback. Each strike, whose stream may last one frame, draws a glow that swells and fades long after the ball has left: an *Envelope* scaled in amplitude by the impulse and in time by the mass, the destination stream outliving its source |
| `2 Tracked Touch` | Touch volumes held by scripted fingers and the mouse. A level rises at the touch, faster for a fast approach; follows the depth while the finger stays; falls when it parts, slower for a slow parting. Its trace is drawn in the scene |
| `3 Curves And Ranges` | A pointer pad through a curve with keys, a filter and a gradient into a colour and a size: vectors split and joined, a remap that takes its range from the schema, and the same picture when the pad declares another range |
| `4 One Graph Two Places` | One graph file: worked in the scene by `LinkGraphMap`, and by the hub through a route, side by side, with the difference between the two drawn |

### 5.13 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Which front end for the graph view: the window's own, or a library through Preact's `compat` (§5.9)? | Whichever does best is used, and the comparison is in [Design](../Design.md) |
| S2 | In Graph Toolkit of 6000.7, can a script make a graph asset, add a node whose ports come from a schema written in its options, set options, join ports, place nodes and save? Can the places of nodes be read back for the export? | Make new graphs by hand from a template asset that is copied; lay nodes out by depth on import |
| S3 | Can a `NodeView<T>` show a curve that is edited, keep it through a save and an undo, and show a value that changes in Play Mode? Does an `AnimationCurve` option persist in 6000.7 (it did not for Control Signals)? | Keys as text, edited in the Inspector of a small asset; live values in the component's Inspector |
| S4 | Does the tick move the hub delay of a MIDI message: a hundred streams of a graph of twenty nodes ticked a hundred times a second on `link-routes`? What does one evaluation cost? | A thread and a lock of the ticks' own |
| S5 | Do Rust and C# agree on a filter and an envelope over a thousand evaluations, within the 10⁻⁵ of the fixtures of Phase 3, where powers and exponentials are used? | Give those nodes formulas that need neither, or widen the tolerance for them and say by how much |
| S6 | Can an operation outside Control Channels, on `FollowOperation`, keep a row of state for each stream, write through a tail and lengthen it, with no allocation, through the public interface alone? Does the error of `FollowOperation.EnsureSlots` at a domain reload ([Backlog](../Backlog.md) §8) meet it? | Write what is missing in [Backlog](../Backlog.md) §8 and tell the owner before stage E |
| S7 | Do the hub of 0.2 and the Unity client of 0.2 read a description that carries ranges after its fields, and ignore them? | Ranges travel in a frame of their own |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the documents and the code this phase calls, and the 1.x envelopes. Take the baseline: the Rust tests, the window's, the Unity tests of Link. See what the owner said of O2 to O5, correct this plan and detail the milestones |
| M1 | A | The seven spikes of §5.13, each with its result written in [Design](../Design.md) |
| M2 | B | The specification: `Graphs.md`, `GraphNodes.json`, ranges and the route's new members in `Channels.md`, protocol 0.3 in `Protocol.md`; the fixtures, written by hand |
| M3 | C | The engine without time: the catalogue, the compiler and its errors, the nodes of Math, Shape and Vectors, *Latch*; the conversion of assignments, with the fixtures and sessions of Phase 3 passing; `link-graph` |
| M4 | C | Time: the tick, *Stream*, the filters, the two envelopes, holding and tails, stealing in a tail. Ranges in the schemas, the protocol and the probe tool. The probe and the summary's revisions. Hand-over note |
| M5 | D | The graph view: canvas, nodes from the catalogue, wires, the menu, options, errors, undo; a new graph for a route; the assignment editor removed |
| M6 | D | Curves, envelopes and gradients edited; live values and traces; ranges on ports and bars; import, export and templates, with the six of notes. **Checkpoint 1: stop** |
| M7 | E | Protocol 0.3 in the Unity client. Ranges in Unity as O2 was answered, or by the table. The package, its engine on the fixtures, its dependency tests |
| M8 | E | `LinkGraphAsset` and `LinkGraphMap`, with tails, on a manual clock; allocation; `ScriptedHub` taking a graph. Hand-over note |
| M9 | E | The Graph Toolkit editor: the graph type, the node classes, a new graph made with its nodes, node interfaces as S3 allowed, the importer, files both ways |
| M10 | F | The four scenes with their sessions and graphs, their tests, [Demos](../Demos.md). **Checkpoint 2: stop** |
| M11 | F | The measurements: an evaluation's cost by graph size in both engines; a record through a converted mapping against Phase 3's figure; the hub delay of MIDI while routes tick; a step of `LinkGraphMap` beside *Map*; the difference between the two places in scene 4; allocation. In [Design](../Design.md) |
| M12 | F | The eighteen scenes of Phases 1 to 3 against a hub of 0.3, with their sessions in the earlier form |
| M13 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, the two `AGENTS.md` files given the package, the folders and the test counts, and what this phase found for Control Channels, Control Signals and Virtual Instrument written in [Backlog](../Backlog.md) §8 |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start (O1). Say who declares ranges in Unity (O2), whose the Unity side is and whether it runs graphs (O3), and whether the assignment editor may go (O4). Confirm or change the other defaults (O5) |
| M1 | Read the comparison of front ends: is the choice the right one |
| M2 | Read `Graphs.md` and the catalogue: are these the nodes wanted first, and are their ports named as you would name them. Read the ranges in `Channels.md`: are they what your scenes give |
| M6 | **Checkpoint 1.** With `3 Loopback Mapping` of Phase 3 and the test pattern: make a route and its graph; add a curve and drag its keys while balls fall; put an envelope on the level and watch a glow outlast its strike; put a tracked envelope on a touch. Is it Graph Toolkit's manner; is a simple route still quick to make; are the live values enough to tune by; what is missing before Unity is built on it |
| M10 | **Checkpoint 2.** Open a graph in Unity: does it read as the window's does. Make one for two channels of a scene, run it with no hub, export it, load it in the hub. Play the four scenes: does a tracked envelope feel as 1.x's did, and what of 1.x is missed |
| M11 | Read the measurements: is a graph cheap enough in a scene to replace a chain of operations |
| M13 | Judge the phase: is the graph the right place for mappings, in the hub and in a scene; should the gesture map and *Map* become graphs; should the channels graph of Control Channels be planned on this |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M4, at M8, at each checkpoint
  and at the close: what exists, how to use it, what differs from
  this plan and why.
- At a checkpoint, write in §9 what the owner is asked to open and
  try, with the commands that start the hub, the hub session to load
  and the scene's path, and what the measurements already say.
- Each spike's result is written in [Design](../Design.md), whether it
  helped or not.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

Started on 2026-12-22 at the owner's word ("Implement
Docs/Link/Phase4-MappingGraphs.md"), which answers O1. O2 to O5 were
not answered, so their defaults are taken as written: ranges in Unity
from a table in Link's packages (M7); a new package
`com.sonosthesia.link.graph` on the channels core, and Unity runs
graphs; the assignment editor leaves the window; the other defaults
stand. They stay unconfirmed in [Backlog](../Backlog.md) §1.

### 9.0 Summary

Built on 2026-12-22 and 23 (M0 to M13), at the owner's word, through
its two checkpoints: the owner passed Checkpoint 1 ("continue with
M7") and Checkpoint 2 ("continue with M11"), asking for no change.
O2 to O5 were not answered; their defaults were taken and stay
unconfirmed ([Backlog](../Backlog.md) §2). Nothing is committed.

- **Done when** (§1):
  1. Met at M2 and M3: a mapping is a graph of input, processing and
     output nodes, wires between ports of one type (`Graphs.md`).
  2. Met at M2: one catalogue, `Link/Specs/GraphNodes.json`, read by
     the hub, the window and Unity (whose node classes are written
     from it).
  3. Met at M5 and M9: a new graph has its Source, Stream and
     Destination, the fields of one name and type joined.
  4. Met at M3, M4, M7 and M8: the 36 node types of the catalogue in
     both engines, judged by the same fixtures.
  5. Met at M4 and M8: the tracked envelope, holding a stream past its
     source, in the hub and in a scene. The owner tried it at
     Checkpoint 2.
  6. **Half met in Unity**: ranges are declared, travel (protocol 0.3),
     show on the window's ports and bars, and a remap or a curve takes
     them as `declared`. In Unity they show only in the text of the
     Source's and Destination's fields, not on ports or bars
     ([Backlog](../Backlog.md) §5).
  7. Met at M5 and M6: the window edits a graph while streams pass,
     with live values; Checkpoint 1.
  8. Met at M8 and M9: Graph Toolkit's editor, and `LinkGraphMap`
     running a graph in a scene with no hub; Checkpoint 2.
  9. Met at M6 and M9: one file both ways, the templates and the
     graph fixtures through the editor and back.
  10. Met at M3 and M12: Phase 3's sessions load in the hub of 0.3,
      their mappings converted to graphs, every route bound in its
      scene.
  11. Met at M4, M8 and M11: nothing allocates on a stream's path in
      either engine; the hub delay of MIDI is the same with routes
      ticking.
  12. Met at M10 and M12: four scenes built and tested; the eighteen
      of phases 1 to 3 pass against the scripted hub and the release
      hub of 0.3.
  13. Met: the owner tried both editors at the two checkpoints and
      asked for nothing to change.
- **Code**:
  - the specification `Link/Specs/Graphs.md` and its catalogue;
    protocol 0.3 with ranges (`Protocol.md`, `Channels.md`); the graph
    fixtures;
  - the engine in `link-channels` (`graph.rs`, `catalogue.rs`,
    `convert.rs`) and the tool `link-graph`;
  - ticks and tails in the hub; the probe of a graph's live values;
  - the window's graph view (`graph.ts`, `graphview.ts`), with
    templates and files;
  - `com.sonosthesia.link.graph`: the C# engine, `LinkGraphMap` and the
    Graph Toolkit editor;
  - `LinkGraphRoute` in the bridge; `LinkSchemaRanges`;
  - four scenes, five graphs and four sessions.
- **Measured** (Design §25.14, §25.15):
  - a node of arithmetic costs 1.7 ns in the hub and 4.3 in Unity's
    Release code;
  - a converted Phase 3 route costs what it did;
  - a step of `LinkGraphMap` costs 6 to 15 % more than *Map*;
  - scene 4's two places differ by a median of 0.0005 through the
    real hub;
  - the hub's delays are Phase 3's.
- **Left open** ([Backlog](../Backlog.md)):
  - ranges on Unity's ports;
  - the mouse in `2 Tracked Touch`;
  - the session names that share Phase 3's numbers;
  - `glow` with no ranges;
  - a player's cost;
  - the checks of M9 (§9.10);
  - the graph core's analyzer warnings;
  - what was not in the phase (§1).

  For other sections (§8 there): Control Channels' tail and slot
  callbacks, `FollowOperation`'s error at a reload, ranges on field
  definitions, the viewport strokes of the scripted provider, and
  whether *Map* should become a graph.
- **Hand-over**: §9.14.

### 9.1 M0: the baseline (2026-12-22)

- Rust (`cargo test --workspace` in `Link/`): 132 passed, 9 ignored.
- The window (`npx vitest run` in `Link/Hub/app`): 51 passed. The plan
  said 49; Phase 3's close had added two.
- Unity, Edit Mode: `Sonosthesia.Link.Tests.EditMode` 133 passed, 1
  skipped; `Sonosthesia.Link.Channels.Tests.EditMode` 26 passed;
  `Sonosthesia.Link.SceneTests` 48 passed. These are Phase 3's counts.
- **Corrections to this plan.** The first catalogue drops *Euler*, as
  §5.4 allows, and adds *To Id*, the way from a float to an id field
  that the conversion of `copy` needs (Graphs.md §9). The catalogue has
  36 node types.

### 9.2 M1: the spikes (2026-12-22)

Each result is in [Design](../Design.md) §25.1. In short:

| # | Answer |
| --- | --- |
| S1 | React Flow 13.1 through `preact/compat` rendered to a string but drew no nodes and no wires (it measures nodes in the DOM first), and adds 277 KB minified (97 KB gzipped) to a window of 71 KB (24 KB). The window's own view in Preact and SVG (D23 stands) |
| S2 | Yes: a graph made, nodes added with ports from options, options set, ports joined, nodes placed and saved by script, and the places read back. `OnGraphChanged` is not called for edits made by script |
| S3 | `AnimationCurve` and `Gradient` options still do not persist (`TrySetValue` gives false): keys stay a text option. A `NodeView<T>` with a curve field works; undo needs `Undo.undoRedoPerformed` and `SetValueWithoutNotify`. Live values work by polling and by port previews |
| S4 | No. A stand-in of twenty nodes for a hundred streams at 100 Hz left a note's median hub delay at 8 to 9 µs. Repeated with the engine at M4 (§9.5) |
| S5 | Yes: with `MathF`, 998 of 1,000 rows identical, the worst 5·10⁻⁹; with `Math` and casts, 938, the worst 3·10⁻⁷. Both within 10⁻⁵ |
| S6 | Yes for state, writing through a tail and lengthening it, with no allocation, through the public interface. There is no way to shorten a tail and no callback when a slot drops. The error of `EnsureSlots` at a domain reload does meet subclasses (an `IndexOutOfRange` at `FollowOperation.cs:305`): Control Channels' to fix, in [Backlog](../Backlog.md) §8 |
| S7 | Yes, both: a 0.2 decoder in Rust and the Unity client of 0.2 read a description with ranges after its fields and ignore them. Ranges travel in the description |

The spikes in Unity are kept, as a record, in
`Unity/Assets/Tests/Link/Phase4Spikes` (assemblies
`Sonosthesia.Link.Phase4.Spikes` and its `Runtime`; 15 tests). S4 and
S7 are kept in Rust as `Link/Hub/core/tests/s4_ticks.rs` (ignored by
default) and `Link/Hub/protocol/tests/s7_ranges.rs`.

### 9.3 M2: the specification and the fixtures (2026-12-22)

- `Link/Specs/Graphs.md`, new: the file, types, values of ports with
  no wire, ranges, roles, the checking and where each error sits, the
  moments, ticks, holding and tails, graphs changed while streams
  pass, every node's formula, keys and eases, the conversion of the
  earlier form, the fixtures.
- `Link/Specs/GraphNodes.json`, new: the catalogue, read by the engine
  (`include_str!`) and to be read by the window and Unity.
- `Channels.md` version 2: ranges (§2.1, with a table for each known
  schema), a route's `graph`, `tick` and `tail`, hub sessions of
  version 2, new error codes. `Protocol.md` 0.3: the ranges block
  (§16.1); 0.2 bytes are unchanged when there are no ranges.
- Fixtures, written by hand: `feeds/declare-channel-ranges` and
  `graph/` (11: new-graph, math, shape, vectors, latch-change, filters,
  envelope, tracked-envelope, tails, errors, holds-no-tick). The
  filters' and envelopes' numbers were worked out by a small
  calculator kept outside the repository; the records were written by
  hand.
- **Known failure until M7.** `LinkProtocolTests.EncodesTheFixture
  ("feeds/declare-channel-ranges")` in Unity fails (134 of 136 pass, 1
  skipped): the C# client of 0.2 does not write ranges. M7 brings 0.3
  to it.

### 9.4 M3: the engine without time, the conversion, `link-graph` (2026-12-22)

Built in `Link/Hub/channels`. `catalogue.rs` reads the catalogue.
`graph.rs` holds `GraphJson`, `GraphFile`, the check (`CompiledGraph::compile`)
and the evaluation. `convert.rs` turns mappings into graphs, and
`route.rs`'s `RouteRun` now runs graphs. `fixture.rs` drives a fixture
for the tests and the tool. The binary `link-graph` (`check`, `run`,
`convert`) is a binary of `link-channels`. The design is in
[Design](../Design.md) §25.2 to §25.4.

- **Corrections to this plan.** There is no `GraphRun` beside
  `RouteRun`: `RouteRun` holds a `CompiledGraph` and the rows of each
  stream itself. `mapping.rs` keeps `CompiledMapping`, since the
  conversion compiles a mapping as Phase 3 did and turns what it
  resolved into nodes, so that the two forms cannot differ.
- Every Phase 3 test passes with every route run as a graph: the four
  mapping fixtures, the two hub session fixtures, the scene sessions,
  allocation. Three of the four mapping fixtures, written in the later
  form at tick 0, give the same records; the fourth holds an unknown
  kind and stays in the earlier form, as Graphs.md §9 says.

### 9.5 M4: time, the hub, the probe, revisions (2026-12-22)

- **Ticks and tails** in `RouteRun` (`on_tick`, `tick_due`, `ticking`,
  tails cut and counted as `tailCut`, a stream in its tail stolen
  first, a stream number used again). In the core, `link-routes`
  (`flush_due`) ticks each route whose graph is of time or holds and
  has streams in flight, at the route's tick, under the channels'
  lock, and wakes every millisecond while one ticks.
- **No allocation**: a route of a tracked envelope, filters, keys and
  a gradient, ticked, with tails, allocates nothing once warm
  (`allocation.rs`).
- **The summary** carries a route without its graph or mapping, with a
  `revision`, its `form` and `inTail`. `route_graph(name)` gives the
  graph worked (its own, or its mapping turned), the schemas it was
  checked against, its errors on nodes and ports, its ports with
  types and ranges, and what it reads and writes.
  `watch_graph(route, stream)` puts the values at every port of one
  stream (the newest by default) in the summary's `graphProbe`. Both
  are Tauri commands.
- **Ranges** are in the hub's summary of each field, and `link-probe`
  declares its known schemas with their ranges.
- **Sessions** are written in the later form, version 2. A route whose
  schemas were never saved, or that holds an assignment that cannot be
  turned, is kept in the earlier form.
- **Behaviour changed for Phase 3's tests**: `hub/version` is 0.3; a
  session saved and loaded again is now a graph, so a field retyped
  since gives `type-mismatch` on the wire (Graphs.md §5), not
  `incompatible`. `Hub/core/tests/channels.rs` says so.
- **S4 with the engine** (`s4_real_ticks_and_the_midi_path`, release,
  this Mac): a tick of 100 streams through 20 nodes costs 46 µs,
  encoding included (0.46 µs a stream). With the hub ticking them at
  100 Hz and sending 9,400 sets a second, a note's hub delay was a
  median of 14 µs and a p99 of 19 to 21 µs, against 14 to 15 and 16
  with no route. The ticks share `link-routes` and the channels' lock;
  no thread of their own is needed.
- Rust: `cargo test --workspace` passes; `virtual_ports` fails now and
  then when every test runs at once (CoreMIDI), and passes alone, as
  before this phase.

#### Hand-over note (M4)

- **What exists.** The hub works mapping graphs: a route has a `graph`
  (Graphs.md) or a `mapping` of the earlier form, turned into a graph
  when it binds. Graphs of time are ticked; envelopes hold their
  streams through their release, bounded by the route's `tail`.
- **How to use it.** Write a route's `graph` in a hub session, or set
  it through `set_route`. `link-graph check <file>` checks a graph
  file, a fixture or a session; `link-graph run <fixture>` prints what
  a fixture gives; `link-graph convert <session> -o <file>` writes a
  session of Phase 3 in the later form. The window does not edit
  graphs yet (M5): until then a route of the later form shows in its
  *Routes* tab without its assignments.
- **For M7 and M8 (Unity).** The engine to match is `graph.rs`'s
  evaluation and `route.rs`'s moments; the fixtures are the judge, and
  `fixture.rs` shows how a fixture is driven (ticks as records, ports
  read right after the record at their time). The C# client must
  write and read the ranges block of Protocol §16.1 to pass
  `feeds/declare-channel-ranges`.
- **What differs from this plan**: §9.1 and §9.4.

### 9.6 M5: the graph view (2026-12-22)

The *Routes* tab opens a route as its graph ([Design](../Design.md)
§25.8). In `Link/Hub/app/src`: `graph.ts` (the model: the catalogue
read from `Link/Specs/GraphNodes.json`, ports worked out from a node's
type option and the schemas, geometry, the edits, the menu, undo),
`curve.ts` (rewritten to draw keys, eases, envelopes and gradients
with Graphs.md's formulas; it no longer works a mapping out) and
`graphview.ts` (the canvas, nodes, wires, the panel, the probe).
`routes.ts` keeps the table and the form that makes a route; its
editor is now a head (name, Copy, Remove, Close, errors) over the
graph view, with the route's settings in the panel. `assignment.ts`
and the editor's probe are gone (D21; O4 by default).

- **The window's tests** were rewritten: the tests of the assignment
  editor and of the window's mapping formulas went with them, and
  tests of the model against the catalogue, of the edits, of the menu,
  of undo, of the shapes against the engine's fixtures and of the tab
  rendered from recorded graphs came. The hub records the summaries
  and graphs they read (`window_fixtures.rs`: `graph-1.json`,
  `graph-2.json`, `graph-routes.json`). The capture harness drives
  the view in Chromium: dragging, wires, the menu, keys, the
  envelope, removing, the tick.
- **Found by the captures and fixed**: a graph fetched back after a
  change could be taken for a change made elsewhere while a later one
  was in flight (the view now keeps the graphs it sent lately); the
  type note pushed the canvas down; the menu ran off the canvas's
  edge; an idle node let the one behind show through; a mapping
  turned into a graph had its nodes overlap (the layout now spaces
  them by the height the window draws).
- **Corrections to this plan.** `set_route` of an existing route sent
  with neither a graph nor a mapping keeps the route's own (§25.5 of
  Design), so a change of settings alone need not carry the graph.
  A filter, a speed or an envelope put in a route at tick 0 sets its
  tick to 100: a route of the earlier form that reads the stream's age
  (scene 3's does) keeps tick 0 when it is first changed, and an
  envelope that holds at tick 0 would be `invalid`.

### 9.7 M6: shapes, live values, files and templates; Checkpoint 1 (2026-12-22)

- **Shapes and values**: a curve's keys dragged in the panel, with
  their slopes and interpolation; a gradient's stops; an envelope's
  shape with the probed stream's place in it; at each port a number
  and a bar scaled by its range, a swatch for a colour; a selected
  port's last seconds as a trace.
- **Files** ([Design](../Design.md) §25.9): `<name>.linkgraph.json` in
  `Link/Graphs` (`HubSettings::graphs_dir`, `LINK_GRAPHS`);
  *Import…* and *Export…* through the system's dialogs (Tauri
  commands `import_graph_dialog`, `export_graph_dialog`).
- **Templates**: the six default mappings of notes, as graph files in
  `Link/Graphs/Templates`, written by `link-graph templates` and
  compiled into `link-channels` (`templates.rs`); files in that folder
  are added, or replace one of the same name (`graph_templates`). The
  view offers those that fit the route, and the form that makes a
  route offers them for its two channels. `make_note_route` applies
  the template of its source's schema, so its route is a graph.
- **Tests added**: in `link-channels`, the templates are the default
  mappings turned (save where nodes sit) and a strike through each
  gives the records its mapping gave; in the hub, templates from a
  folder, a note route made as a graph, and every route of every scene
  session in `Link/Sessions` giving a graph with no error.
- **Checks run at the checkpoint**: `cargo test --workspace` in `Link/`
  passes (with `window_fixtures` run by hand to record the window's
  fixtures); in `Link/Hub/app`, `npx vitest run` 56 passed (51 at M0,
  every one of the assignment editor's replaced), `npm run capture`
  89 checks passed (its captures looked at, light and dark), `npm run
  build` builds. `Link/hub.sh build` was run, and the release window
  started with `3 Loopback Mapping` and the test pattern ran eight
  seconds with no error before it was stopped. Unity was not opened
  in M5 and M6: its counts are M0's, with the one known failure of
  §9.3.
- **Not done**: nothing of M5 or M6 was left. Not tried by a person:
  everything above.

#### Checkpoint 1: what to open and try

The agent stops here (rule 22) until the owner has tried the graph
view. Unity's side (M7 to M10) is built on what the owner says.

1. **Start the hub** with Phase 3's loopback session and the test
   pattern (it plays strokes on the hub's own `touch` channel,
   `hub/testPattern`):

   ```bash
   Link/hub.sh --session "3 Loopback Mapping" --test-pattern
   ```

2. **Open the scene** `Unity/Assets/Scenes/Link/Phase3/3 Loopback Mapping.unity`
   and enter Play Mode: balls fall, and each strike is a disc on the
   floor, drawn from what the hub sends back on `glow`. The Unity
   client still speaks 0.2, which this hub accepts.
3. **The route of Phase 3 as a graph.** In the window's *Routes* tab,
   click `strike to glow`: it opens as the graph the hub turned its
   mapping into. Watch the values at the ports move as balls strike.
   The first change saves it as a graph; use *Save as…* to keep the
   session the builder wrote.
4. **A curve.** Select the *Curve* that feeds `level`, set its shape to
   `keys`, and drag its keys in the panel while balls fall: the discs'
   brightness changes at the next strike.
5. **An envelope on the level.** Right-click the canvas (or drag a wire
   from the curve's output onto nothing) and add an *Envelope*; wire
   the curve into its `amplitude` and its `value` into the
   destination's `level`, and give it a release of a second or two. The
   route's tick becomes 100 (the view says so), and a disc now glows on
   after its strike ends, then fades; the *Routes* table counts the
   streams in their tail.
6. **A tracked envelope on a touch.** Make a route from `hub/testPattern`
   to `Loopback Mapping/glow` (the form above the table; "a new graph"),
   wire `position` to `where`, put a *Tracked Envelope* between a
   constant or the touch's `distance` and `level`, and watch each
   stroke of the test pattern swell, hold and release.
7. **A simple route.** Make another route with "a new graph": fields of
   the same name and type are wired at once. Is that still quick?
8. **Files.** *Export…* a graph to `Link/Graphs`, *Import…* it into
   another route, and try *Templates…*.

The questions of §7 for this checkpoint: is it Graph Toolkit's manner;
is a simple route still quick to make; are the live values enough to
tune by; what is missing before Unity is built on it. Without a hub,
the view can be seen in a browser: in `Link/Hub/app`, `npm run dev`,
then
`http://127.0.0.1:1420/?harness=graph-1,graph-2&graphs=graph-routes&templates=graph-templates&tab=routes&route=pad%20to%20lights`.

**Checkpoint 1 passed** on 2026-12-22: the owner wrote "Checkpoint 1
passed, continue with M7". Nothing was asked to change.

### 9.8 M7: protocol 0.3 in Unity, ranges, the package and its engine (2026-12-22)

- **Protocol 0.3 in the client** (`com.sonosthesia.link`):
  `LinkChannelDescription` carries `Ranges` (`LinkFieldRange`: the
  field's index, the least, the most), written after the fields only
  when there is one, so a description with none is the bytes of 0.2,
  and read as `link-protocol` reads them (a block cut short is read as
  far as it goes, a second range of one field ignored);
  `TryGetRange`, `SetRange`; `SameAs` compares the ranges.
  `LinkProtocol.Minor` is 3, so `hub/version` of the scripted hub is
  `0.3`. `feeds/declare-channel-ranges` passes both ways, the one
  failure of §9.3 gone.
- **Ranges by the table** (O2's default): `LinkSchemaRanges`, in the
  new package's core assembly, is the hub's `known_ranges` by schema
  and field name, the pitched three with their plain schema's and
  `pitch` 0..127; a scene adds its own schema's with `Register`.
  `LinkChannelShare.DescriptionOf` declares them, so the bridge
  `com.sonosthesia.link.channels` now refers to
  `com.sonosthesia.link.graph` (package and assembly
  `Sonosthesia.Link.Graph`), and its dependency tests say so.
- **The package** `com.sonosthesia.link.graph` 2.0.0, with no
  dependency yet (M8 adds the channels core, for the assembly that
  runs a graph in a scene). Its core assembly
  `Sonosthesia.Link.Graph` refers to nothing and to no Unity type: a
  JSON reader and writer that keep the order of members and what they
  do not know (`LinkJson`), the model (`LinkGraph`, `LinkGraphNode`,
  `LinkGraphWire`, `LinkGraphFile`), the schema as a graph sees it
  (`LinkGraphSchema`), the catalogue (`LinkGraphCatalogue`, its text
  in `LinkGraphCatalogueText`, written from `GraphNodes.json` by the
  package's `Tools~/write_catalogue.py`), the check and the program
  (`LinkCompiledGraph`, a port of `CompiledGraph::compile` and
  `evaluate`), and the run of a route (`LinkGraphRun`, a port of
  `RouteRun`: begin, set, end and tick, admission, the limit and its
  stealing, holds and tails, the rate) that writes records into a
  `LinkGraphRecords`, kept from one frame to the next.
- **Single precision.** The Editor's Mono works out float sums in
  double: an envelope of stages 0.1, 0.1, 0.1 and 0.2 then ended at
  0.50000001 s where `link-channels` ends it at 0.5, and the
  `envelope` fixture failed on whether its release was over. Every
  sum compared with a time, and the sums of steps and scales, are cast
  to `float` (`conv.r4`, which the CLI keeps). S5's `MathF` was not
  enough where a value meets a threshold.
- **Tests** (`Sonosthesia.Link.Graph.Tests.EditMode`, 38): each of the
  11 graph fixtures through the C# run, judged as `tests/graphs.rs`
  judges them (records, errors, values at ports, counters), and
  written and read again as the same JSON; the copy of the catalogue
  is the file; the engine works out every node of the catalogue,
  every type; the ranges are the hub's (read from `schema.rs`); a
  scene's own; the six templates of `Link/Graphs/Templates` read,
  check with no error and write back the same; the dependencies; a
  graph changed while a stream passes keeps the state of the node it
  keeps; a run of streams begun, set, ended and held in their tail
  allocates nothing once warm (it found a `foreach` over an
  `IReadOnlyList`, whose enumerator is boxed, at every begin).
- **Spike S7 is explicit now**: it asserted that the client of 0.2
  ignores ranges, which the client of 0.3 does not.
- **Checks run** (the running windowed Editor on the Mac, through the
  Unity CLI): `Sonosthesia.Link.Graph.Tests.EditMode` 38 passed;
  `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped;
  `Sonosthesia.Link.Channels.Tests.EditMode` 27 passed (the new
  `AChannelOfAKnownSchemaIsDeclaredWithItsRanges`);
  `Sonosthesia.Link.SceneTests` 48 passed;
  `Sonosthesia.Link.Phase4.Spikes` 11 passed (S7 explicit). Nothing in
  `Link/` changed, so `cargo test` was not run again.
- **Not done**: the scene's glow schema (Phase 3 scene 3) registers no
  range yet; M10's scenes will register theirs.

### 9.9 M8: a graph run in a scene, and the scripted hub taking a graph (2026-12-22)

- **`Sonosthesia.Link.Graph.Channels`**, the package's second
  assembly, on the core and the channels core (so the package now
  depends on `com.sonosthesia.channels` 2.0.0, and its dependency
  tests say so: no Link client). It holds `LinkGraphChannelSchemas`
  (a channel's schema as a graph sees it, with the table's ranges),
  `LinkGraphAsset` (a `ScriptableObject` holding the text of a graph
  or of a graph file; *Create > Sonosthesia > Link > Mapping Graph
  (JSON)* until M9's importer makes them) and `LinkGraphMap`, the
  `FollowOperation` that works a graph between two channels of a
  channel hub (Design §25.11): a row of values and of state for each
  slot, evaluated at the input's begin, at each step and at its end;
  the output's tail lengthened while the graph holds, one margin past
  each step, bounded by `tail`; errors in `GraphErrors` and one line in
  `Problems`; a graph changed while streams pass keeps the state of
  the nodes it keeps; a probe of the newest stream for M9.
- **`ScriptedHub` takes a graph.** A route's work may be an
  `ILinkRouteWork` (in the client's core, which still refers to the
  MIDI core alone): it gets the source's frames, is ticked at the start
  of each `Pump`, and ends what it wrote when the route is removed or
  its source goes (`Reset`, `SourceLost`). `LinkGraphRoute`, in the
  bridge `com.sonosthesia.link.channels`, is that work for a graph,
  wrapping `LinkGraphRun`; `LinkGraphRoute.Add(hub, from, to, graph)`
  makes the route.
- **Tests.** `LinkGraphMapTests` (7, in
  `Sonosthesia.Link.Graph.Tests.EditMode`): the map against the hub's
  engine on the same values at the same times (64 steps a second; a
  smoothed value into a tracked envelope, a fixed field and a final
  one), equal within 10⁻⁵ at each step through the release, the output
  freed within a margin and two steps of the hub's end; the final
  field at the end; an error said and the rest run; no graph; a graph
  file as a text asset and in a `LinkGraphAsset`; a graph changed
  while a stream passes; no allocation over 100 frames of 64 streams
  once warm. `LinkGraphRouteTests` (3, in the bridge's tests): a route
  by a graph between two shared channels; an envelope's stream
  outliving its source by its release on the hub's ticks; a removed
  route ending what it wrote.
- **What differs from this plan.** The final fields: a route writes
  them when the stream's tail is over, the map at the input's end (a
  channel's final field is written before its end, and the stream's
  end cannot wait for the tail). The value is the same unless a node
  changes it in the release. The map's Inspector, which shows its
  errors and counts (§5.10), is M9's, in the Editor assembly; until
  then they are the component's properties.
- **Checks run** (the running windowed Editor on the Mac, through the
  Unity CLI): `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed;
  `Sonosthesia.Link.Channels.Tests.EditMode` 30 passed;
  `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped;
  `Sonosthesia.Link.SceneTests` 48 passed;
  `Sonosthesia.Link.Phase4.Spikes` 11 passed. Nothing in `Link/`
  changed.

**Hand-over note (M8).**

- **What exists.** A graph runs in Unity three ways: the engine alone
  (`LinkGraphRun`, records in and out, judged by the fixtures); between
  two channels of a scene, with no hub (`LinkGraphMap`); and as a route
  of the scripted hub between two shared channels (`LinkGraphRoute`).
- **How to use it.** Put a `LinkGraphMap` on a child of a
  `ControlChannelHub`, name its input and output channels, and give it
  a `LinkGraphAsset` or a `.linkgraph.json` file (as written by the
  hub's window, or one of `Link/Graphs/Templates`); by script,
  `Configure` and `SetGraph`. A scene's own schema adds its ranges
  with `LinkSchemaRanges.Register`.
- **For M9 (the editor).** The importer makes a `LinkGraphAsset`
  (`SetText` with the graph file's text); the errors on nodes come from
  `LinkCompiledGraph.Compile` against `LinkGraphChannelSchemas.Of` of
  the two schemas; live values from `LinkGraphMap.TryGetPort`.
- **What differs from this plan**: above.

### 9.10 M9: the editor in Graph Toolkit (2026-12-22)

- **`Sonosthesia.Link.Graph.Editor`** (`Editor/` of the graph package,
  on the package's two assemblies and the channels core; Graph Toolkit
  is a module of the Editor): the graph type `LinkMappingGraph`
  (`.linkgraph`); `LinkCatalogueNode`, whose ports and options are
  built from the catalogue, and `LinkSchemaNode` for Source and
  Destination, which hold their schema as text; `LinkUnknownNode`;
  `LinkGraphConvert`, the graph to a graph file and back;
  `LinkGraphCheck`, the errors with their nodes and ports;
  `LinkMappingGraphImporter`, which makes a `LinkGraphAsset` (now with
  `Errors`); `LinkMappingGraphs` (create, export, import, and their
  menus) and `LinkNewGraphWindow`; the views of the curve's and the
  envelope's keys and the gradient's stops; `LinkGraphLiveValues`; the
  Inspector of `LinkGraphMap` (Design §25.12).
- **The node classes are written from the catalogue** by
  `Tools~/write_catalogue.py`, which now also writes
  `Editor/LinkGraphNodes.Generated.cs`: a class for each of the 36
  types and the enums of its choices. The catalogue stays the one list.
- **Spike S3 applied**: keys and stops are text options edited by a
  `NodeView<T>`, and live values are port previews. The plan's
  fallback (an asset's Inspector for shapes, live values in the map's
  Inspector) was not needed; the map's Inspector shows them as well.
- **Found on the way**:
  - Graph Toolkit's `Connect` throws on ports of two types rather
    than return false.
  - It keeps a graph loaded by its path after its asset is deleted, so
    a test that reuses a path reads the old graph.
  - A gradient keeps its key times in 16 bits.
  - Graph Toolkit's nodes stand about twice as tall as the window's,
    so a template's nodes overlapped until places were scaled:
    heights doubled on import, halved on export. Seen in captures of
    the template *touch to note*, before and after (in
    `Unity/Temp/LinkGraphEditor`, not kept).
  - The package's namespace `Sonosthesia.Link.Graph` hides Graph
    Toolkit's `Graph` type; the editor's files call it `GtGraph`.
- **Tests** (`Sonosthesia.Link.Graph.Editor.Tests`, 29, in the
  package's `Tests/Editor`; they write their assets in
  `Assets/Tests/Link/GraphEditorTemp` and delete them):
  - every catalogue node, for every type a typed node may take, has
    its class, ports (names, types, defaults) and options (enums of
    the catalogue's values);
  - a new graph for two schemas, and for two registered ones, with the
    ranges Link knows;
  - each of the six templates and the eleven graph fixtures go
    through the editor and back as the same graph with the same
    errors, again after the asset is reopened from its file;
  - places are kept;
  - an unknown node, a wire between two types, a wire to a missing
    port and the graph's own members are kept;
  - errors sit on their nodes and ports;
  - the importer makes an asset that runs, and one from a graph with
    errors that says so;
  - export and import both ways;
  - keys and stops through the views' fields;
  - live values of a running map, shown in the opened graph's window;
  - the editor assembly's dependencies.
- **Checks run** (the running windowed Editor on the Mac, through the
  Unity CLI): `Sonosthesia.Link.Graph.Editor.Tests` 29 passed;
  `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed.
- **Not done**:
  - A schema that changed is not told field by field against the
    registered schema of the same name. The graph is checked against
    the schemas it holds, and a map against its channels
    (`GraphErrors`).
  - A node's options are all shown, whatever their `when` says
    (Graphs.md §4: an option is read whatever `when` says).
  - Both are in [Backlog](../Backlog.md) §5.

### 9.11 M10: the four scenes; Checkpoint 2 (2026-12-22)

- **Four scenes** in `Unity/Assets/Scenes/Link/Phase4`, by
  `Assets/Editor/Link/LinkPhase4Builder.cs` (*Sonosthesia > Link >
  Phase 4 > Create All*): `1 Strike Envelopes`, `2 Tracked Touch`,
  `3 Curves And Ranges`, `4 One Graph Two Places` ([Demos](../Demos.md)
  §6). Each plays by itself, its `LinkGraphMap`s working its graphs
  with no hub.
- **Five graphs**: `strike glow`, `touch level`, `pad glow`,
  `pad centred`, `pad echo`. The builder writes each as a file,
  imports it with the editor of M9 into `Phase4/Graphs/<name>.linkgraph`,
  and writes the asset's export to `Link/Graphs/<name>.linkgraph.json`.
  `link-graph check` finds all five valid.
- **Four hub sessions** in `Link/Sessions`, named as the scenes, of
  version 2: their routes hold the graphs as exported, with their
  ticks and tails. The real hub loads each.
- **Scene scripts** in `Assets/Scenes/Link/Demos`:
  - `LinkGraphHandOver`: the map off while a route of the hub reads
    its source;
  - `LinkLevelTrace`: a level's last seconds as a line, with no
    allocation after the first frame;
  - `LinkCentredPointerSchema`: scene 3's schema of other ranges;
  - `LinkEchoDot` and `LinkEchoDifference`: scene 4.
  
  `LinkGlowDot` of Phase 3 has *Fade In Tail*, off in these scenes
  (Design §25.13).
- **In the packages**:
  - `LinkClient.UseLocalClock` and `LinkConnection.LocalClock` as a
    property. A test's manual clock now reaches a client made before
    it, and the client stays the same object (Design §25.13).
  - The importer of `.linkgraph` is quiet about a graph with no nodes,
    as Graph Toolkit saves one while it is being made.
- **Tests**:
  - `LinkPhase4SceneTests` (12, `Sonosthesia.Link.SceneTests`):
    - each scene whole, working its graphs with no hub;
    - the files equal to the assets, and the sessions holding them;
    - each glow outliving its strike by the envelope's stages, longer
      for a heavier ball;
    - the hub taking the graph when its route reads the strikes;
    - the tracked level: its sustain exact, following the depth,
      released over the parting speed;
    - the scripted fingers;
    - both pads of scene 3 giving the same picture;
    - the scripted strokes on both pads;
    - scene 4's two places within a median of 0.0001 and a peak of
      0.08, against the scripted hub working the session's route.
  - `LinkPhase4PlayTests` (3): scenes 1, 2 and 4 in Play Mode, scene 4
    with a scripted hub on the system's clock (median 0.0005, peak
    0.39 over 6.5 s).
  - In `../../Link`, `scene_sessions` checks the four sessions against
    their files and binds them.
- **Found on the way** (Design §25.13):
  - A held glow is a released stream in a scene, so Phase 3's dot
    dimmed it twice.
  - A connection made its client before a test could give it a clock.
    Making a new client broke Phase 3's scenes, which keep the first
    one.
  - Scene 4's pairing must take each side's newest stream of a
    pointer.
  - A remap is float only, so the centring graph uses vector multiply
    and add.
  - Channel names take no spaces.
- **Different from the plan**:
  - In scene 2 only the scripted fingers touch; the mouse is not wired
    to the touch volume (§5 said "and the mouse").
  - Scenes 1 to 3 hand the graph to the hub rather than run it in both
    places; only scene 4 runs both, as §5 asks.
  - The sessions' names share their numbers with Phase 3's in
    `Link/Sessions` (`2 Tracked Touch` beside `2 Shared Channels`).
  - The `glow` schema of Phase 3 still declares no ranges.
  - The scenes have not been run against the real hub from Unity. The
    real hub loads their sessions; the scripted hub, working the same
    graphs with the ported engine, stands in for it in the tests.
- **Checks run** (the running windowed Editor on the Mac, through the
  Unity CLI):
  - `Sonosthesia.Link.SceneTests` 63 passed (Phase 4's 15 among them);
  - `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped;
  - `Sonosthesia.Link.Channels.Tests.EditMode` 30 passed;
  - `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed;
  - `Sonosthesia.Link.Graph.Editor.Tests` 29 passed;
  - `Sonosthesia.Link.Phase4.Spikes` 11 passed.
  
  `cargo test --workspace --no-fail-fast` in `Link/`: 144 passed and 1
  failed, `the_test_pattern_sends_clock_that_the_follower_turns_into_time`,
  the clock test known to fail under load ([Backlog](../Backlog.md) §5, §6).
  Alone it failed once in three, with the Editor open. On the first
  run `time_pairs_become_segments_on_the_hub_clock` failed instead,
  as at Phase 3's baseline, and passed after. Neither file changed in
  this phase's M10. Captures of every scene, in Edit and in Play
  Mode, are in `Unity/Temp/LinkScenes` (`Phase4 …`); they were looked
  at.
- **The hub's present session was overwritten.** Starting the
  headless hub with each session to see that it loads replaced
  `~/Library/Application Support/Sonosthesia/Link/hub-session.json`,
  which now holds `4 One Graph Two Places`. Load another with *Open…*
  if the earlier one mattered.

#### Checkpoint 2: what to open and try

The agent stops here (rule 22). M11 to M13 (the measurements, the
earlier scenes checked, the close) are built on what the owner says.
Open an empty scene in Unity before running the scene tests again:
a scene open in the Editor is skipped.

1. **A graph in Unity beside the window's.** In Unity, double-click
   `Assets/Scenes/Link/Phase4/Graphs/pad glow.linkgraph`: it opens in
   Graph Toolkit's window. Start the hub with the session that holds
   the same graph:

   ```bash
   Link/hub.sh --session "3 Curves And Ranges"
   ```

   In the window's *Routes* tab, click `pad glow`. Do the two read
   alike: the same nodes, the same places, the same keys and stops?
2. **The scenes with no hub.** Quit the hub and open each scene in
   `Unity/Assets/Scenes/Link/Phase4` in Play Mode. The line on the
   floor says "the scene works the graph". Each plays by itself:
   - `1 Strike Envelopes`: balls fall, and each strike leaves a glow
     that outlives it, longer for a heavy ball.
   - `2 Tracked Touch`: two fingers dip into a touch volume, and the
     level's trace is drawn behind.
   - `3 Curves And Ranges`: two pads give the same picture; drag on
     either with the mouse.
   - `4 One Graph Two Places`: the middle pad echoes the left one.
3. **The same scenes with the hub.** Start the hub with a scene's
   session (`Link/hub.sh --session "<scene>"`, or *Open…* in the
   window) and play the scene. The line on the floor says that the
   hub works the graph, and the glows come from the hub. In
   `4 One Graph Two Places` the right pad echoes too, and the boards
   below draw the difference. In the window, change a node of the
   route (a release, a key of the curve) and watch the scene follow.
4. **A graph of your own.** In a scene of Phase 4 (or any scene with
   two channels), add a *Link Graph Map* between two channels. In its
   Inspector, make a new graph for them (or use *Assets > Create >
   Sonosthesia > Link > Mapping Graph*), wire it, and play the scene
   with no hub. Then *Assets > Sonosthesia > Link > Export Mapping
   Graph* to `Link/Graphs`, and in the window *Import…* it into a
   route between the same channels.
5. **A tracked envelope as 1.x had it.** In `2 Tracked Touch`, open
   `touch level.linkgraph` and change the *Tracked Envelope*'s attack,
   sustain and release, or the remaps of approach speed and parting
   speed, and play again.

The questions of §7 for this checkpoint:
- Does a graph read in Unity as in the window?
- Is making one for two channels of a scene, running it with no hub,
  and taking it to the hub simple enough?
- Does a tracked envelope feel as 1.x's did, and what of 1.x is
  missed?

**Checkpoint 2 passed** on 2026-12-23: the owner wrote "Checkpoint 2
passed, continue with M11". Nothing was asked to change.

### 9.12 M11: the measurements (2026-12-23)

All in [Design](../Design.md) §25.14. The three budgets of D32 hold.

- **An evaluation by graph size, in both engines.** The same graphs,
  made by the same rule: chains of 1 to 256 nodes of arithmetic and of
  *Smooth*, and the five graphs of the scenes.
  - The hub's: `Link/Hub/channels/tests/m11_cost.rs` (new, ignored,
    run in release).
  - Unity's: `LinkGraphCostTests.M11_TheCostOfAnEvaluationByGraphSize`
    (new, in `Sonosthesia.Link.Graph.Tests.EditMode`, explicit,
    category `LinkPerformance`).
  - A node of arithmetic costs 1.7 ns in the hub, 4.3 in the Editor's
    Release code and 12 in its Debug code. A *Smooth* node costs 16 to
    18 ns in the first two and 36 in Debug.
- **A record through Phase 3's six-field mapping, now converted to a
  graph** (`s3_the_cost_of_a_record_through_six_fields`, run again):
  0.27, 0.41 and 0.40 µs at 100, 16 and 1 streams, against Phase 3's
  0.26, 0.45 and 0.62. The budget was twice.
- **The hub delay of MIDI while routes tick** (`s4_ticks.rs` and
  `s3_routes.rs`, run again twice): a median of 11 to 12 µs and a p99
  of 16 to 17 with routes, against 13 to 15 µs and 17 to 21 with
  none.
- **A step of `LinkGraphMap` beside *Map***
  (`LinkGraphCostTests.M11_AStepOfAGraphMapBesideAMap`, new): 393
  against 343 ns a stream in Release code, 805 against 759 in Debug,
  for the same four things, whose outputs agree. Neither allocates.
- **Scene 4 against the release hub**
  (`LinkPhase4PlayTests.M11_OneGraphTwoPlacesThroughTheReleaseHub`,
  new, explicit), the hub with the scene's session, 20 s, four runs:
  - the echoes' pressure differs by a median of 0.0004 to 0.0006 and a
    p99 of 0.034 to 0.056;
  - the hub's echo comes back in 0.22 to 0.26 ms and is begun at the
    next frame.

  M10 had stood in for the real hub with the scripted one.
- **Allocation**:
  - none in either engine, nor in `LinkGraphMap`;
  - scene 4 in Play Mode with the hub, 12,371 B a frame (median, every
    thread), against 13,287 B for the Editor alone with the scene's
    objects inactive.
- **How Unity's Release figures were taken.** The Editor was switched
  to Release code
  (`CompilationPipeline.codeOptimization`), the two cost tests run,
  and the Editor switched back to Debug, as it was. A player's IL2CPP
  was not measured.
- **Found on the way:**
  - `Stopwatch.StartNew` allocates 40 B. The first run counted it
    against every rig; the stopwatch is now made before the measured
    window.
  - The explicit tests need `--include-explicit true` with a filter
    by test name; without it, the runner selects nothing.
- **Checks run**: the three new measurements passed, as did
  `s3_routes`, `s4_ticks` and the `allocation` test.
  `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed. `Sonosthesia.Link.SceneTests`:
  62 passed and 1 failed, Phase 3's
  `SharedChannels_TheStrokesComeBackOnTheScreen`. That failure is not
  this milestone's:
  - The scene's scripted strokes are stored in viewport coordinates,
    worked out through the camera when the scene was built, so where
    they land depends on the Game view's shape.
  - The test last passed with the view at 1482×767, about 16:9, and
    fails at the present 1482×1179: the second stroke misses the pad,
    so only one comes back.
  - With the view set to 1920×1080 it passed. The view was then put
    back to *Free Aspect* and the added size removed.

  The test's message now says how many strokes the pad and the echo
  held at most, and whether the provider followed a live pointer. M12,
  which checks the earlier scenes, is to make the strokes follow the
  view's shape.

### 9.13 M12: the earlier scenes against a hub of 0.3 (2026-12-23)

All in [Design](../Design.md) §25.15 and [Demos](../Demos.md) §3.

- **The eighteen scenes against the release hub of 0.3**:
  `LinkEarlierScenesTests` (new, `Sonosthesia.Link.SceneTests`,
  explicit, category `LinkPerformance`), one case a scene, each played
  4 s in Play Mode:
  - Phase 1's with the test pattern, and the mock for `6 Mock Session`;
  - Phase 2's with the mock;
  - Phase 3's with their sessions as Phase 3 wrote them (version 1).

  18 passed:
  - every connection connected with no problem, and every mirror was
    current;
  - the six sessions loaded with no error, their nine routes all of
    the earlier form and all bound.
- **The explicit tests of phases 1 to 3 against the release hub and
  mock** passed: `M5_TheTestPatternLightsTheMonitor`,
  `M13_TheSessionSceneDrivesTheMock`,
  `M14_ClipNotesLightTheChordTheMockStarts`,
  `M9_TheDelayOfARouteThroughTheReleaseHub` and
  `M13_TheChannelLatencySceneThroughTheReleaseHub`.
- **Delays as Phase 3's.** Phase 3's `m13.rs` ran slower than Phase 3's
  table says (a loop of 229 to 238 µs against 192). So the hub
  committed at Phase 3's end was built in a scratch worktree, since
  removed, and the two run in turn. They agree: strikes 124–141 against
  128–145 µs, loops 207–234 against 229–236 µs. It was the day.
- **The strokes follow the view.** M11's failure of
  `SharedChannels_TheStrokesComeBackOnTheScreen` is fixed in Link's
  demo scripts, with no change to the interaction package:
  - `LinkStrokesFollowView` projects a pad's strokes again when the
    camera's pixel size changes;
  - the builders add it to every pad they script
    (`LinkPhase3Builder.ScriptOnPad`);
  - the demo assembly now refers to the interaction package.

  The Phase 3 and Phase 4 scenes were built again. Their sessions and
  graph files came out the same.
- **Found on the way**:
  - The rebuild's domain reload logged the known `FollowOperation`
    error (spike S6; [Backlog](../Backlog.md) §8) for the maps of the
    open scene.
  - Unity warns of the static fields of the graph core, which cannot
    take the attribute it asks for ([Backlog](../Backlog.md) §6).
- **Checks run**:
  - `Sonosthesia.Link.SceneTests` 63 passed, with the Game view still
    nearly square, where M11's run failed one;
  - the explicit tests above;
  - `m13.rs` three times against Phase 3's.

### 9.14 M13: the close (2026-12-23)

- **What exists and how to use it** is in the four documents:
  - [Design](../Design.md) §25 explains graphs, the engines, the
    editors, the scenes and the costs;
  - [Demos](../Demos.md) §6 lists the scenes, and §3 says how the
    earlier ones were checked;
  - [Backlog](../Backlog.md) lists what is left;
  - [Overview](../Overview.md) gives the phase table.

  The specification is `Link/Specs/Graphs.md`, with the catalogue
  `GraphNodes.json`.
- **Moved to the backlog** (rule 3):
  - §5: what M9 and M10 left; ranges on Unity's ports; a player's
    cost;
  - §6: the graph core's warnings;
  - §7: the exclusions of §1, as ideas;
  - §8: what this phase found for Control Channels, Virtual Instrument
    and Control Signals;
  - §1: the judgement of the phase.
- **Checks run at the close** (also in the counts of
  [Unity's guide](../../../Unity/AGENTS.md)):
  - `cargo test --workspace --no-fail-fast` in `Link/`: 144 passed,
    13 ignored, 1 failed: the clock test that fails under load
    ([Backlog](../Backlog.md) §5; a note 0.021 beats from its eighth
    note, against 0.02);
  - `npm test` in `Link/Hub/app`: 56 passed;
  - in the running Editor:
    - `Sonosthesia.Link.Tests.EditMode` 135 passed, 1 skipped;
    - `Sonosthesia.Link.Channels.Tests.EditMode` 30 passed;
    - `Sonosthesia.Link.Graph.Tests.EditMode` 46 passed;
    - `Sonosthesia.Link.Graph.Editor.Tests` 29 passed;
    - `Sonosthesia.Link.Phase4.Spikes` 11 passed;
    - `Sonosthesia.Link.SceneTests` 63 passed.

    The explicit tests were last run at M11 and M12 (§9.12, §9.13).
- **Not committed.** Nothing of the phase is committed; the owner
  commits.
- **Outside the section:** `Docs/MIDI/Backlog.md` (one number, at the
  planning) and `Unity/Packages/packages-lock.json` (the new package)
  changed. No other section's package changed.

