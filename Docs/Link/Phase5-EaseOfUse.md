# Link - Phase 5: Ease of Use

The plan of the next phase of Link: take away the friction that the
first tutorial found between a new user and a working mapping, and
give Unity one window that shows the channels of the scene, the hub
it is connected to and the routes declared there, with the graphs and
the tools one click away.

**Status: written on 2026-12-23, not started.** The owner asked for
the plan that day. Nothing of it is built, and it waits for the
owner's word (O1). Its defaults (§2.2) are the planner's and are not
confirmed.

**The number.** The owner asked for this as Phase 5. Sound analysis, a
session in space and wider protocols, which the
[Overview](Overview.md) listed as phases 5 to 7 until then, are now 6
to 8 and still have no plan. The documents in [Done](Done/) keep the
earlier numbers.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [The tutorial](Tutorials/ChannelsAndMappings.md), all of it, and do
  it once as written: its §12 is the list this phase answers, and its
  §11 says what was never done by hand.
- [Overview.md](Overview.md), and [Design.md](Design.md) §24 (channels
  through the hub, the window in tabs, the hub seen from a scene) and
  §25 (mapping graphs, both engines, both editors).
- [Channels.md](../../Link/Specs/Channels.md) §2.1 (ranges), §4 (the
  tree of `hub/state`), §6 and §7 (routes, hub sessions);
  [Graphs.md](../../Link/Specs/Graphs.md) §2 to §4 and its errors;
  [the protocol](../../Link/Specs/Protocol.md) §5 (versions), §11 and
  §12 (state and commands), §13 (discovery), §16.
- [Control Channels Design](../ControlChannels/Design.md) §3 and §4
  (the channel hub, its rows, schemas and added fields).
- The root [AGENTS.md](../../AGENTS.md), rule 9 (tutorials), and
  [Unity/AGENTS.md](../../Unity/AGENTS.md) for the Unity CLI and the
  Link tests.

## Contents

1. [What phase 5 delivers](#1-what-phase-5-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 5 delivers

```mermaid
flowchart LR
    subgraph UNITY["Unity Editor"]
        W["the Link window:<br/>scene channels, live streams,<br/>hub, peers, routes, maps,<br/>problems, tools"]
        SC["scene: channel hubs,<br/>shares, Link Graph Maps"]
        GT[".linkgraph in<br/>Graph Toolkit"]
        W -- "add, share, map,<br/>test stream" --> SC
        W -- "open, new" --> GT
    end
    subgraph HUB["Link hub"]
        ST["hub/state:<br/>peers, channels, routes,<br/>versions, revisions"]
        R["a route's graph"]
        HW["the hub's window"]
    end
    T["Link/hub.sh:<br/>hub, tools, probe, graph"]
    ST -- "read, Edit Mode too" --> W
    R -- "get a route's graph (0.4)" --> W
    W -. "send a graph (only if O2 says yes)" .-> R
    W -- "start, stop, check" --> T
    SPEC["Graphs.md: declared with<br/>nothing declared is 0 to 1,<br/>with a warning"] --> R
    SPEC --> GT
```

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the tutorial done once as a measure, the spikes | M0, M1 |
| B | **Mappings that work the first time**: a *declared* range with nothing declared; ranges declared for added fields; a route's end named by a schema's name; the small defaults (a share's access, a local hub found, the tools built) | M2, M3 |
| C | **The Link window in Unity**: what the scene holds, what the hub holds, what is wrong, and the actions that make a channel, a share, a map and a test stream | M4, M5 |
| D | **One graph, two places, made once**: a route's graph taken from the hub into a `.linkgraph`, and sent back if the owner allows it (O2) | M6, M7 |
| E | The hub's window: its last session, peers' versions, warnings | M8 |
| F | The tutorial run again and rewritten on the window, the measure taken again, the earlier scenes checked, the close | M9, M10 |

**The measure.** The tutorial as it stands on 2026-12-23 is the
baseline. M0 counts it again by hand; M9 counts the rewritten one.

| Measure | Today | Aim |
| --- | --- | --- |
| Lines of script before a stream is seen moving | 107 (two scripts) | 0: a row, a test stream, the window's live table |
| Errors and warnings met on the path, doing nothing wrong | 4 (blank row, stale warning, no access, `no-range`), 5 with `First Found` against a local hub | 0 from Link's parts; those of the channel hub's Inspector as O3 is answered |
| Times the mapping's graph is made | 2 (the hub's window, Unity), or 1 with an export and an import by hand | 1, and one click to have it in the other place |
| Numbered steps from an empty scene to both mappings running | About 26 | Half |
| Places to look to learn why nothing moves | 5 (two Inspectors, the map's, the hub's three tabs, the terminal) | 1 in Unity: the window's *Problems* |

**Done when:**

1. A person with the project open and no script makes a channel, sees
   a stream of it move in the Link window, shares it, and sees it in
   the hub, meeting no error.
2. The first Remap wired to a field with no declared range works, and
   both editors and `link-graph check` say what range was assumed.
3. The window lists, in Edit Mode and in Play Mode, every channel of
   the open scenes, the hub the scene would connect to, its peers and
   their channels, and every route with its state and errors; a route
   that names this scene is marked.
4. From a route in the window, one click gives its graph as a
   `.linkgraph` open in Graph Toolkit; from a *Link Graph Map*, one
   click opens its graph, and one makes a new one.
5. The hub, the headless hub and the tools start from the window and
   from `Link/hub.sh`, and the window stops only what it started.
6. The window costs the scene nothing measurable when closed, and no
   allocation on a stream's path when open.
7. The tutorial is rewritten, done again step by step, and its §11
   and §12 say what is left. The eighteen scenes of phases 1 to 3 and
   the four of Phase 4 still pass against the new hub.

**Not in this phase:** new node types; ranges shown on the ports of
Unity's graph editor ([Backlog](Backlog.md) §5); the hub's panel in a
scene (`LinkHubPanel`), which stays as it is; a second writer for a
channel (§2.3); anything of Live.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-23

From the request for this plan:

| Question | Decision |
| --- | --- |
| The number | Phase 5 |
| The aim | Reduce the most important friction points the tutorial identified |
| An Editor window | Included. It shows the channels in the scene, a connected hub and the declared routes, and gives quick access to the relevant graphs and tools where possible |

Earlier decisions that bind this phase ([Design](Design.md) §15.1,
[Phase 3](Done/Phase3-ChannelsAndRouting.md) §2.1,
[Phase 4](Done/Phase4-MappingGraphs.md) §2.1): performance and low
delay first; what is a contract is specified in `Link/Specs`; **a
scene declares itself and its channels and changes nothing else in
the hub** (Phase 3, D9); a graph made in Unity reaches the hub as a
file (Phase 4, D28); Control Channels and its packages are a separate
library; areas stay apart unless a plan says otherwise.

### 2.2 The defaults

All are the planner's, written on 2026-12-23, and **not confirmed**,
except the rows marked **owner**.

| # | Question | Decision | Where |
| --- | --- | --- | --- |
| D1 | The phase's number | **Owner:** 5. The three phases with no plan become 6 to 8 | Above |
| D2 | Which frictions are taken | All fifteen of the tutorial's §12 are answered in §5.1: twelve by work of this phase, two that are Control Channels' by the window working round them (O3), one left as it is by design (one writer for a channel) | §5.1 |
| D3 | A *declared* range with nothing declared (**open, O5**) | It is **0 to 1**, and the node reports a **warning** `no-range`, not an error: the route works. One rule in `Graphs.md`, the same in both engines, held by a fixture. Both editors show `declared: none, taken as 0 … 1` | §5.2 |
| D4 | Where the range of an added field is declared (**open, O4**) | In Link's packages, as Phase 4 left it: a component, *Link Field Ranges*, beside the channel hub, with a row for a channel, a field, a least and a most, which registers them in `LinkSchemaRanges` in Edit Mode and Play Mode. A share and a *Link Graph Map* then find them as they find the ranges of `pointer` | §5.2 |
| D5 | A route's end in a file | Its `schema` may be a **name**: a schema the hub knows (`"pointer"`), or `empty` with added fields in the form of a channel hub's row (`"empty: x:fixed, level"`). `link-graph check` then checks a session written by hand without its schemas spelled field by field | §5.2 |
| D6 | A new share | A new row of *Link Channel Shares* is `Readable`, with the name of the first channel of the hub above it that is not yet shared | §5.3 |
| D7 | A hub on this machine only | `First Found` also tries `127.0.0.1:47400` at once, and takes it if a hub answers before one is found on the network. Written in Protocol §13 | §5.3 |
| D8 | The window's name and place | *Window > Sonosthesia > Link*, titled **Link**. One window; it docks as any other | §5.4 |
| D9 | Where its code lives | A new Editor assembly of the bridge package, `Sonosthesia.Link.Channels.Editor` in `com.sonosthesia.link.channels/Editor`, which refers to the client, the channels core, the bridge and the graph package's editor. No new package and no new dependency between packages | §5.4 |
| D10 | How the window sees the hub | Through **a connection of its own**, of kind `tool`, named `Unity Editor (<project>)`, which reads `hub/state` and shares nothing. It works in Edit Mode and does not touch the scene's *Link Connection*. It takes its address from the scene's connection, or from a field of the window | §5.4 |
| D11 | What the window may change in a scene | Only on a click, each through `Undo`: it adds a row to a channel hub, a share, a map, a ranges row, and sets a connection's address. It never writes a scene by itself | §5.4 |
| D12 | Live streams in the window | In Play Mode, each channel's streams in flight with their values as bars within their range, read ten times a second from the channel's public table. Nothing is added to a channel while the window is closed | §5.4 |
| D13 | A test stream | A button on a channel, in Play Mode: one stream of a second, its changing floats swelling within their range, its fixed fields at a value typed in the row. Refused, with the reason, on a channel that an operation writes | §5.4 |
| D14 | Routes with no hub | The window can read a hub session file of `Link/Sessions` and tell its routes against the open scene before the hub runs: a client name that is not the connection's, a channel not shared, a wrong access, and the graph's errors by Unity's engine | §5.4 |
| D15 | A route's graph into Unity | **Read from the hub**, protocol 0.4: a command on the route's node of `hub/state` answers with the graph as a graph file. The window makes or updates a `.linkgraph` asset and opens it. A route's `revision` in the state tells the window when the hub's graph has changed since | §5.5 |
| D16 | A graph from Unity into the hub (**open, O2**) | **Not sent.** The owner decided that a scene changes nothing in the hub. Until the owner says otherwise the way stays a file, made one click on each side: *Export for the hub* in Unity writes `Link/Graphs/<route>.linkgraph.json`, and the hub's window offers **Import** on the route of that name when the file is newer than its graph | §5.5 |
| D17 | A route's graph run in the scene | One action, *Run in the scene*: it takes the route's graph, makes a *Link Graph Map* between the two channels when both ends are this scene's, and, because a map and a writable share cannot write one channel, offers to write a copy of the destination channel (`<name>-local`) | §5.5 |
| D18 | The same option, two labels | Unity's node options take the catalogue's names as the hub's window shows them (`in`, with a *declared* tick beside it), where Graph Toolkit allows; where it does not, the catalogue gains a `label` that both editors read | §5.5 |
| D19 | The tools | `Link/hub.sh build` builds `link-probe` and `link-graph` too; `Link/hub.sh probe ...` and `Link/hub.sh graph ...` run them. `link-graph new` writes a route or a graph file for two named schemas | §5.6 |
| D20 | Starting the hub from Unity | A menu of the window: the hub with its window, the headless hub, either with a session of `Link/Sessions`, always `--local-only` unless unticked. The window shows the output of what it started and stops only that. On a machine where the hub is not built it says what to run | §5.6 |
| D21 | A peer's version | `hub/state` gains `peers/<id>/version`. The hub's *Hub* tab and Unity's window show it, with a warning beside a peer older than the hub | §5.6 |
| D22 | The hub's window at start | A route whose client is not connected is **waiting**, not in error: it is not counted in the session bar's errors, and the *Routes* tab says once which clients the session waits for | §5.7 |
| D23 | The probe | Its scripted pointer stays within the range `pointer` declares | §5.6 |
| D24 | The tutorial | Rewritten on the window as its main path, with the Inspector path kept short beside it, and done again step by step (root `AGENTS.md`, rule 9). A test reads its JSON blocks and checks them | §5.8 |
| D25 | Scenes | None new. The scene of the tutorial is not committed. The window is shown in [Demos](Demos.md) on `4 One Graph Two Places` of Phase 4 | §5.8 |
| D26 | Checkpoints | Two: after the window (M5) and after the rewritten tutorial (M9). The agent stops at each | §7 |
| D27 | Cost | Measured: no allocation on a stream's path with the window open; a frame of the scene of the tutorial no slower with the window closed; the hub's delay of a MIDI message unchanged while a graph is asked for | §5.8 |

### 2.3 Choices considered and not taken

Kept here so that they are not proposed again as new.

| Subject | Taken | Not taken, and why |
| --- | --- | --- |
| A *declared* range with nothing declared | 0 to 1 with a warning, in the engines (D3) | The editors alone switching a new node to a typed range: a file written by hand, and a graph taken from one channel to another, would still fail, and two editors would hold a rule the specification does not. Keeping the error with a better text: it still stops the first mapping |
| Where ranges of added fields go | A component of Link's (D4) | A range in the text of a channel hub's row (`level:0..1`): the right place in the end, and Control Channels' to build (O4). A range on the share's row: a *Link Graph Map* with no share would not see it |
| How the window sees the hub | A connection of its own (D10) | The scene's *Link Connection* with *Connect In Edit Mode*: it would change what the scene declares to the hub while the user only looks, and shows nothing when the scene has no connection yet |
| A route's graph into Unity | A command of the protocol (D15) | Reading the hub's session file from disk: it fails when the hub is on another machine, and the file is behind the hub until *Save*. The graph inside `hub/state`: every scene that mirrors the state would be sent every edit of every graph |
| A graph into the hub | A file (D16), unless O2 | A command by default: it undoes a decision of the owner's. A route that names a graph file the hub watches: a second place where a route's graph lives, and a hub session that no longer holds its routes whole |
| One writer for a channel | Left as it is, with *Run in the scene* writing a copy (D17) | A map and a writable share writing one channel in turn: whose stream is whose is the channels core's rule, and the comparison is a tutorial's need more than a user's |
| A second window in the hub for Unity's scene | None | The hub's window already shows a peer's channels; what was missing was the scene's side |
| Ready components that write and draw a stream | Not in Link's packages (O3) | A drawer in the bridge package: it would be the first component of Link's that a scene with no hub needs. The window's live table and test stream cover the first look |

### 2.4 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | May the phase start | It does not |
| O2 | **May the Unity Editor send a graph to a route of the hub (D16).** Phase 3's decision was about a scene. The window is a tool in the Editor, not a scene, and the hub's user could allow it: a switch in the hub's window, off by default, *Accept graphs from tools*, and only from a peer of kind `tool`. With it, an edit in Graph Toolkit could be heard through the hub at once | Not sent. M6 and M7 build the reading only, and the file both ways |
| O3 | **Control Channels' share of the friction.** Four items are that section's: the blank first row and the stale warning of the channel hub's Inspector, no ready component that writes or draws a stream, and no range on a row's field. May this phase make those named changes in `com.sonosthesia.channels`, with that section's tests and documents, or do they wait for a phase of Control Channels | They wait. The window works round the first three (it adds a filled row, and shows and makes streams); they stay in [Backlog](Backlog.md) §8 |
| O4 | **Who declares ranges in Unity**, Phase 4's O2, still not answered: Link's table and now a component of Link's (D4), or the schemas and rows of Control Channels | Link's component. If the owner answers Control Channels, D4 is not built and the fallback of D3 carries the phase |
| O5 | **The fallback to 0 to 1 (D3).** It changes what a graph of Phase 4 means where it was an error, and nowhere else. A field that runs 0 to 127 with no range declared will be mapped wrongly, with a warning, where today it does not run | Taken as written |
| O6 | **A place for what a tutorial's reader makes**: `Unity/Assets/Scratch/` in `.gitignore`. A rule for every section | Not added. The tutorial goes on asking the reader to delete the files |
| O7 | The other defaults of §2.2, among them the window's name and menu, the assembly, `First Found` trying this machine, and protocol 0.4 | They are taken as written |

## 3. Rules

1. **Work only on** `Link/`, `Unity/Packages/com.sonosthesia.link`,
   `com.sonosthesia.link.channels`, `com.sonosthesia.link.graph`, this
   section's folders under `Unity/Assets` (`Scenes/Link`,
   `Editor/Link`, `Tests/Link`), `Docs/Link`, and the lines about this
   section in the two `AGENTS.md` files.
2. **No package of another section is changed**, unless the owner
   answers O3 with yes, and then only the changes it names, with that
   section's tests run and its documents updated in the same change.
   What this phase finds for other sections goes to
   [Backlog](Backlog.md) §8.
3. **A scene still cannot change the hub.** No runtime component of
   Link's sends the hub a command. Only the window's own connection
   does: to read a graph (D15), and to send one only if O2 is
   answered with yes.
4. **The window changes a scene only on a click**, through `Undo`,
   and never saves a scene. It reads through public members of the
   packages; where one is missing in a package of this section, add
   it; where one is missing in the channels core, do without and
   write it in Backlog §8.
5. **Nothing for the window runs in a player.** Its assembly is
   Editor only, and no runtime type gains a field for it.
6. **Performance first.** No allocation on a stream's path because
   the window is open; nothing at all when it is closed. Measure with
   `AllocationProbe` (*GC Allocated In Frame*).
7. **The specification first.** A change of meaning (D3, D5, D7, D15,
   D21) is written in `Link/Specs` with its fixture before either
   engine or either editor is changed. Protocol 0.4 is read by a
   client of 0.3 and a hub of 0.4 reads a client of 0.3: Protocol §5.
8. **Both engines, one result.** A change to how a graph is worked
   out is made in `link-channels` and in `Sonosthesia.Link.Graph` in
   the same milestone, against the same fixtures.
9. **Programs.** The window, and the agent, stop only the programs
   they started. One Unity Editor: share the one that is open.
10. **The tutorial is the test of the phase.** Do not change a step
    of it to hide friction: change the tools, then write what the
    step has become. What is still awkward at M9 is written in its
    §12 and in the backlog.
11. **Documents.** `Design.md` and `Demos.md` are brought up to date
    when a stage is built, not at the close. This plan holds the log.

## 4. Environment and starting point

- The Mac of 2026-12-18 (Apple silicon, macOS 15), Unity 6000.7.0f1
  open on `Unity/`, Rust and Node installed, the release hub of
  protocol 0.3 built. `Link/hub.sh --help` lists how the hub starts.
- A Unity started from the Dock does not have the shell's `PATH`:
  `cargo` and `npm` may not be found by a process the Editor starts
  (spike S4).
- Tests at the close of Phase 4 (2026-12-23): in `Unity/`,
  `Sonosthesia.Link.Tests.EditMode` 135 passed and 1 skipped,
  `Sonosthesia.Link.Channels.Tests.EditMode` 30,
  `Sonosthesia.Link.Graph.Tests.EditMode` 46,
  `Sonosthesia.Link.Graph.Editor.Tests` 29,
  `Sonosthesia.Link.SceneTests` 63; in `Link/`, `cargo test
  --workspace --no-fail-fast` 144 passed with the clock test failing
  under load; in `Link/Hub/app`, `npm test` 56 passed.
- What exists and is built on: `LinkHubView` (peers, their channels,
  routes and note outputs from `hub/state`) in the client's core;
  `LinkChannelShares`; `LinkGraphMap`, `LinkMappingGraphs.Create`,
  `Import` and `Export`, and the map's Inspector in the graph
  package; the channel hub's `Problems` and its Inspector's live
  table; the hub's window and its `get_graph` and `set_route`, which
  are commands of the application and not of the protocol.
- The tutorial's files are not in the repository. Its three scripts,
  its session and its graph are in the tutorial's text; M0 makes them
  again from there.
- Never done by hand: the window's steps of the tutorial (its §11).
  [Backlog](Backlog.md) §1 asks the owner; M0 does not wait for it.

## 5. Design fixed for this phase

Fixed in outline. M0 corrects it against the code, and each spike may
change the part it tests.

### 5.1 The frictions and their answers

In the order of the tutorial's §12.

| # | Friction | Whose | Answer | Where |
| --- | --- | --- | --- | --- |
| 1 | Two scripts before anything is seen | Control Channels | The window's live table shows a channel's streams, and *Test stream* makes one, with no script. Ready components wait for O3 | §5.4 |
| 2 | A blank first row in the channel hub | Control Channels | *Add channel* in the window adds a filled row. The Inspector's own row waits for O3 | §5.4 |
| 3 | A stale warning on the channel hub | Control Channels | Waits for O3. The window's *Problems* asks the hub again each time it draws, so it does not show a problem that is gone | §5.4 |
| 4 | *Added Fields* typed, and typed again | Control Channels' text, Link's editor | A field editor in the window (name, type, mode, range) writes the row's text; *Duplicate* copies a channel under a new name | §5.4 |
| 5 | A new share has no access | Link | D6 | §5.3 |
| 6 | `--local-only` and `First Found` do not meet | Link | D7 | §5.3 |
| 7 | The hub's window opens its last session | Link | D22 | §5.7 |
| 8 | ***declared* fails on simple channels** | Link | D3, D4 | §5.2 |
| 9 | One writer for a channel | The channels core, by design | Not changed. The window names each channel's writer, and *Run in the scene* writes a copy | §5.5 |
| 10 | The same graph made twice | Link | D15 to D18 | §5.5 |
| 11 | A headless hub takes no routes | Link | `link-graph new` and D5: a session is written and checked from the terminal | §5.6 |
| 12 | `link-graph check` wants schemas | Link | D5 | §5.2 |
| 13 | `hub.sh build` leaves the tools; an old probe says nothing | Link | D19, D21 | §5.6 |
| 14 | The probe leaves `pointer`'s range | Link | D23 | §5.6 |
| 15 | Nowhere to put a tutorial's files | The repository | O6 | §2.4 |

### 5.2 Ranges

- **The rule (D3).** In `Graphs.md`: an option whose value is
  `declared` takes the range of what feeds it, or of the field it
  writes; **when none is declared it takes 0 to 1 and the node
  carries the warning `no-range`**. A warning does not stop a route:
  the route is bound, `routes/<name>/errors` stays empty, and the
  warnings travel beside the errors (`routes/<name>/warnings` in
  `hub/state`, the hub's summary, `link-graph check`, which exits
  with 0, and `GraphErrors` in Unity, which gains a severity).
- **Shown.** Both editors write on the node what was taken:
  `declared 0 … 1` when a range is declared, `declared: none, taken
  as 0 … 1` in the warning's colour when not. The text of the warning
  names the field and its schema and says the two remedies: type the
  range, or declare one.
- **A range for an added field (D4).** *Link Field Ranges*, in the
  graph package's `Runtime/Channels` (it needs the channels core and
  the table, and no client): rows of channel, field, least, most. It
  registers each for the channel's schema name on enable, in Edit
  Mode too, and unregisters on disable. Two channels of one schema
  name with different ranges for a field are a problem it reports;
  the first registered holds. The share's description and the map's
  schemas already read the table.
- **A schema by name (D5).** In `Channels.md` §6: an end's `schema`
  is an object as today, or a string. The hub, `link-graph` and
  Unity's reader of sessions accept both; the hub's window writes the
  object, as today.
- **Spike S5** counts, in the fixtures and the sessions of phases 3
  and 4, the graphs that the rule changes: none is expected, since
  each of them is bound today.

### 5.3 Small defaults

- **A share (D6).** The Inspector of *Link Channel Shares* adds a row
  through a function that fills it; a row that arrives with no access
  from an older scene is still reported, as today.
- **`First Found` (D7).** The client opens a connection to
  `127.0.0.1:47400` at the same time as it browses. A hub found on
  the network within the time the local one takes to answer wins, so
  that a scene made for a hub on another machine is not captured by
  a hub left running here; the rule and the time are written in
  Protocol §13 and tested against `ScriptedHub`. The window shows
  which hub was taken and why.

### 5.4 The Link window

*Window > Sonosthesia > Link*. UI Toolkit, built from code so that
tests can read it, in `Sonosthesia.Link.Channels.Editor`.

```text
┌ Link ───────────────────────────────────────────────────────────────┐
│ Hub: Link Hub on link-hub · 127.0.0.1:47400 · 0.4 · session Tutorial │
│ [Start hub ▾] [Stop] [Sessions ▾] [Check session] [Graphs folder]    │
├ Problems (2) ────────────────────────────────────────────────────────┤
│ ! Shares: 'lamps' has no access                           [Readable] │
│ ! Route 'pad to lamps': no client named 'Probe'                      │
├ Scene: Tutorial (client 'Tutorial') ─────────────────────────────────┤
│ Channel      Schema            Written by     Shared  Streams        │
│ ▸ pulses     empty+x+level     Pulses         R       3   [Test]     │
│ ▾ lamps      empty+x+size+tint the hub        W       3              │
│     #12  x 0.57 ▮▮▮▮▮▯▯▯  size 0.84 ▮▮▮▮▮▮▯▯  tint ■                 │
│ ▸ lamps-local  …               Map            –       3   [Share]    │
│ [Add channel…] [Duplicate] [Ranges…]                                 │
├ Maps in the scene ───────────────────────────────────────────────────┤
│ Map   pulses → lamps-local   pulses to lamps.linkgraph   0 errors    │
│       [Open graph] [New graph] [Export for the hub]                  │
├ Hub: peers and channels ─────────────────────────────────────────────┤
│ Tutorial  engine  0.4   pulses R wanted 100/s · lamps W written      │
│ Probe     tool    0.3 ! pad R not wanted                             │
├ Routes ──────────────────────────────────────────────────────────────┤
│ ● pulses to lamps   Tutorial/pulses → Tutorial/lamps   bound   3     │
│       [Get graph] [Run in the scene]            hub's graph is newer │
│ ○ pad to lamps      Probe/pad → Tutorial/lamps         waiting       │
└──────────────────────────────────────────────────────────────────────┘
```

- **The scene.** Every *Control Channel Hub* of the open scenes, and
  under each its channels: name, schema, fields with their ranges,
  who writes it and who reads it in the scene (from the hub's order
  and its requests), its share and access, and in Play Mode its
  counts and its streams in flight (D12). A click on a name selects
  the object. In Edit Mode the rows are what the scene declares.
- **The actions (D11).** *Add channel…* (a name, a schema from the
  registered ones, the field editor of friction 4, ranges);
  *Duplicate*; *Share* (adds the row of D6, and a *Link Connection*
  and *Link Channel Shares* if the scene has none, after asking);
  *Map to…* (a *Link Graph Map* and a new graph between two
  channels); *Ranges…* (rows of *Link Field Ranges*); *Test stream*
  (D13).
- **The hub (D10).** The window's connection is made when the window
  opens and after each domain reload, and closed with the window. It
  subscribes to `hub/state` alone. With no hub it says so, says what
  address it tried, and offers *Start hub*. The hub's name, address,
  version and session, its peers with kind and version, each peer's
  channels with access, schema and demand. The peer that is this
  scene, by the connection's client name, is marked; in Edit Mode,
  when it is not connected, its channels are shown as what Play Mode
  will share.
- **Routes.** From `hub/state`: name, ends, bound or waiting or in
  error, errors and warnings, streams. A route with an end in this
  scene is marked and listed first. *Get graph* (D15) and *Run in the
  scene* (D17). With no hub, *Sessions ▾* reads a session file and
  the same table shows its routes told against the scene (D14).
- **Maps.** Every *Link Graph Map* of the scene: its channels, its
  graph asset, its errors and warnings; *Open graph*, *New graph*,
  *Export for the hub* (D16).
- **Problems.** One list of what is wrong, gathered each time the
  window draws: each channel hub's problems, each share's and each
  map's, the connection's, and the hub's routes that name this scene.
  A problem with a known remedy has a button that applies it (choose
  an access, set the address of the hub that is running, fill a blank
  row, add a missing share). A click on a problem selects its object.
- **Tools.** §5.6.
- **Cost.** The window draws at ten frames a second while it is
  visible and not at all when hidden. It reads a channel's table and
  copies what it shows into its own buffers. **Spike S2** measures a
  scene's frame and its allocation with the window open, closed and
  hidden.
- **Spike S1**: the window's own client in Edit Mode, driven from
  `EditorApplication.update`, kept or made again across a domain
  reload and across entering and leaving Play Mode, with no thread
  or socket left behind.

### 5.5 One graph, two places

- **Reading (D15).** Protocol 0.4, in `Protocol.md` §16 and
  `Channels.md` §4: `routes/<name>/revision`, an integer that rises
  with each change of the route's graph; and a **call** named `graph`
  on the node `routes/<name>`, whose result carries the route's graph
  as the text of a graph file (`Graphs.md` §2: format, version, name,
  the two schemas, nodes, wires). A hub of 0.4 answers any peer; it
  changes nothing. **Spike S3** settles how a text of some kilobytes
  travels in a command's result, and what a client of 0.3 sees.
- **In the window.** *Get graph* asks, makes
  `<route>.linkgraph` beside the scene (or in a folder the window
  remembers), or updates the asset it made before, and opens it. The
  asset remembers the hub, the route and the revision it came from;
  the window writes *hub's graph is newer* when the state's revision
  has passed it, and *changed here* when the asset was saved since.
  Nothing is taken or overwritten without a click. **Spike S6**: an
  asset rewritten while its Graph Toolkit window is open.
- **Writing (D16).** *Export for the hub* writes
  `Link/Graphs/<route>.linkgraph.json` (the folder of `LINK_GRAPHS`).
  In the hub's window a route whose file of that name is newer than
  its graph shows **Import `<file>`** beside its name. If O2 is
  answered with yes, M6 adds the call `set-graph` and the hub's
  switch, M7 a *Send to the hub* button, and the file stays for a
  hub on a machine that refuses.
- **In the scene (D17).** *Run in the scene*, for a route whose two
  ends are this scene's: the graph as an asset, a *Link Graph Map*,
  and, when the destination is the writable share, a channel
  `<name>-local` with the same fields for the map to write.
- **Labels (D18).** One name for one option in both editors, checked
  by a test that reads the catalogue.

### 5.6 Tools

- **`Link/hub.sh`.** `build` builds `link-probe` and `link-graph`
  with the rest. `probe` and `graph` run them with the arguments that
  follow. `--help` lists them.
- **`link-graph new`.** `link-graph new --from "empty: x:fixed,
  level" --to "empty: x:fixed, size, tint:color" --name "pulses to
  lamps" [--owner Tutorial --channels pulses,lamps] [-o file]` writes
  the new graph of `Graphs.md` §4 as a graph file, or, with owners
  and channels, as a route to paste into a session.
  `link-graph check` reads the names of D5 and prints warnings.
- **A peer's version (D21).** In the hello since 0.1; told in
  `hub/state` and shown in both windows. A tool built before the
  hub's minor version is marked.
- **The probe (D23).**
- **From Unity (D20).** *Start hub ▾*: the window, or headless; a
  session or none; local only. The window runs the built programs of
  `Link/target/release` directly and reads their output into a
  foldout; when they are missing or older than their sources it
  shows the command to run in a terminal and does not build by
  itself. *Stop* ends what the window started. *Check session* runs
  `link-graph check` on the hub's session file when it is on this
  machine. *Graphs folder* and *Sessions folder* open in the Finder.
  **Spike S4** settles what a process started by the Editor can find
  and run on the Mac, and what of it can hold on Windows.

### 5.7 The hub's window

- **Waiting (D22).** `missing-client` is shown as *waiting for
  Tutorial*, in the dim colour, and is not counted in *N errors*.
  When every route of the present session waits and no peer is
  connected, the *Routes* tab says so once and offers **New**.
- **Warnings.** A route's warnings beside its errors, in the table
  and on the node.
- **Versions (D21)** in the *Hub* tab.
- **Import beside a route (D16).**
- Tested with `npm test` and seen through `npm run capture`.

### 5.8 Tests, the tutorial and the measure

- **Rust:** the fixture of D3 in `Fixtures/graph`; names of D5; the
  call `graph` and the revision; the state's new nodes;
  `link-graph new`; a test that reads the JSON blocks of
  `Docs/Link/Tutorials/ChannelsAndMappings.md` and checks each
  session and graph in them, so that the tutorial cannot rot unseen.
- **Unity:** the same graph fixtures; the ranges component; the
  share's new row; `First Found` against `ScriptedHub`; the window
  built from code on a scene made by the test, each section read and
  each action applied and undone; the window against `ScriptedHub`
  taking a graph; allocation with the window open.
- **Explicit, against the release hub:** the scene of the tutorial
  made from its script, the window reading the real hub, a graph
  taken from it; and `LinkEarlierScenesTests` with Phase 4's four
  scenes added, against a hub of 0.4.
- **The tutorial (D24).** Rewritten at M9 with the window first. The
  agent does every step it can; what it cannot click it says, as
  today.
- **The measure** of §1, counted at M0 and at M9, in
  [Design](Design.md).

### 5.9 The spikes of M1

| # | Question | Decides |
| --- | --- | --- |
| S1 | A client of the Editor's own, in Edit Mode, across reloads and Play Mode | D10 |
| S2 | The cost and allocation of reading live streams from a window | D12, rule 6 |
| S3 | A graph of some kilobytes as the result of a command; a client of 0.3 beside it | D15 |
| S4 | Starting and stopping the hub's programs from the Editor on the Mac | D20 |
| S5 | Which graphs of the fixtures and sessions the fallback changes | D3 |
| S6 | A `.linkgraph` rewritten while it is open in Graph Toolkit; option labels changed under saved assets | D15, D18 |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the documents and the code this phase calls. Take the baseline: the Rust tests, the window's, the Unity tests of Link. Make the tutorial's scene again and do the tutorial once, counting the measure of §1. See what the owner said of O2 to O7, correct this plan and detail the milestones |
| M1 | A | The six spikes of §5.9, each with its result written in [Design](Design.md) |
| M2 | B | The specification: the fallback and warnings in `Graphs.md`; a schema by name, `warnings`, `revision` and a peer's `version` in `Channels.md`; protocol 0.4 in `Protocol.md` (the call `graph`, `First Found` and this machine); the fixtures, written by hand |
| M3 | B | Both engines on the new fixtures; warnings carried to the hub's summary, `link-graph` and Unity; *Link Field Ranges*; the share's new row; `First Found`; the probe; `hub.sh` and `link-graph new`. Hand-over note |
| M4 | C | The window, reading only: the scene's channels and live streams, its own connection, the hub, peers, routes, maps, problems. Its tests and its cost |
| M5 | C | The window's actions: add and duplicate a channel with the field editor, share, ranges, map, test stream, the remedies of *Problems*, a session read with no hub, the tools menu. **Checkpoint 1: stop** |
| M6 | D | The hub of 0.4: the revision, the call `graph`, a peer's version; the window's *Import* beside a route; if O2 says yes, `set-graph` and its switch |
| M7 | D | Unity: *Get graph* into an asset and its state against the hub's, *Export for the hub*, *Run in the scene*, the labels. Hand-over note |
| M8 | E | The hub's window: waiting routes, warnings, versions |
| M9 | F | The tutorial rewritten and done again; its JSON blocks under test; the measure counted. [Demos](Demos.md) shows the window on a scene of Phase 4. **Checkpoint 2: stop** |
| M10 | F | The measurements of D27; the twenty-two earlier scenes against the hub of 0.4; the close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents and the tutorial brought up to date, the two `AGENTS.md` files given the window, the assembly and the test counts, and what is left written in [Backlog](Backlog.md) |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start (O1). Say whether the Editor may send a graph to the hub (O2), whether Control Channels' four items are made here (O3), who declares ranges in Unity (O4), and whether a range not declared may be taken as 0 to 1 (O5). Say whether `Unity/Assets/Scratch/` is ignored (O6). Confirm or change the other defaults (O7) |
| Before M0 | Follow the tutorial as it is by hand ([Backlog](Backlog.md) §1, first row): what the agent could not click is the ground this phase is planned on |
| M2 | Read the changes to `Graphs.md`, `Channels.md` and `Protocol.md`: is a warning the right weight for a range that was assumed |
| M5 | **Checkpoint 1.** In an empty scene, with the window alone and no script: make a channel, see a test stream, share it, start the hub from the window, see the peer and a route. Is this the window that was meant; what does it lack; is anything in it in the way |
| M7 | Take a route's graph into Unity, change it, bring it back to the hub: is one click on each side enough, or should the Editor send it (O2 again) |
| M9 | **Checkpoint 2.** Follow the rewritten tutorial by hand, start to end. Count what stopped you |
| M10 | Judge the phase: is a first mapping now easy enough to show someone else; which of what is left matters |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M3, at M7, at each checkpoint
  and at the close: what exists, how to use it, what differs from
  this plan and why.
- At a checkpoint, write in §9 what the owner is asked to open and
  try, with the commands that start the hub and the scene's path.
- Each spike's result is written in [Design](Design.md), whether it
  helped or not.
- A friction met while building, which the tutorial did not name, is
  added to the tutorial's §12 and answered or sent to the backlog.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

Nothing yet.
