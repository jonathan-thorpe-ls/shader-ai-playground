# Link - Phase 5: Ease of Use

The plan of the next phase of Link: take away the friction that the
first tutorial found between a new user and a working mapping, and
give Unity one window that shows the channels of the scene, the hub
it is connected to and the routes declared there, with the graphs and
the tools one click away.

**Status: finished on 2026-12-23** (summary in §9.0). The owner asked
for the plan that day, and the same day for its implementation, which
answers O1, passed its two checkpoints (§9.8, §9.14) and answered O2
with yes. O3 to O7 were not answered: their defaults were taken as
written and are not confirmed, nor are those of §2.2.

**The number.** The owner asked for this as Phase 5. Sound analysis, a
session in space and wider protocols, which the
[Overview](../Overview.md) listed as phases 5 to 7 until then, are now 6
to 8 and still have no plan. The documents in [Done](.) keep the
earlier numbers.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [The tutorial](../Tutorials/ChannelsAndMappings.md), all of it, and do
  it once as written: its §12 is the list this phase answers, and its
  §11 says what was never done by hand.
- [Overview.md](../Overview.md), and [Design.md](../Design.md) §24 (channels
  through the hub, the window in tabs, the hub seen from a scene) and
  §25 (mapping graphs, both engines, both editors).
- [Channels.md](../../../Link/Specs/Channels.md) §2.1 (ranges), §4 (the
  tree of `hub/state`), §6 and §7 (routes, hub sessions);
  [Graphs.md](../../../Link/Specs/Graphs.md) §2 to §4 and its errors;
  [the protocol](../../../Link/Specs/Protocol.md) §5 (versions), §11 and
  §12 (state and commands), §13 (discovery), §16.
- [Control Channels Design](../../ControlChannels/Design.md) §3 and §4
  (the channel hub, its rows, schemas and added fields).
- The root [AGENTS.md](../../../AGENTS.md), rule 9 (tutorials), and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md) for the Unity CLI and the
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
Unity's graph editor ([Backlog](../Backlog.md) §5); the hub's panel in a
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

Earlier decisions that bind this phase ([Design](../Design.md) §15.1,
[Phase 3](Phase3-ChannelsAndRouting.md) §2.1,
[Phase 4](Phase4-MappingGraphs.md) §2.1): performance and low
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
| D15 | A route's graph into Unity | **Read from the hub**, protocol 0.4: a command on the route's node of `hub/state` answers with the graph as a graph file. The window makes or updates a `.linkgraph` asset and opens it. A route's `revision` in the state tells the window when the hub's graph differs from the one taken (corrected at M2: it is a hash and does not say which is newer) | §5.5 |
| D16 | A graph from Unity into the hub (**O2 answered yes on 2026-12-23**: *Send to the hub*, as O2 describes it, was built, §9.15; the file stays for a hub that does not accept graphs) | Until that answer: **not sent.** The owner decided that a scene changes nothing in the hub. Until the owner says otherwise the way stays a file, made one click on each side: *Export for the hub* in Unity writes `Link/Graphs/<route>.linkgraph.json`, and the hub's window offers **Import** on the route of that name when the file is newer than its graph | §5.5 |
| D17 | A route's graph run in the scene | One action, *Run in the scene*: it takes the route's graph, makes a *Link Graph Map* between the two channels when both ends are this scene's, and, because a map and a writable share cannot write one channel, offers to write a copy of the destination channel (`<name>-local`) | §5.5 |
| D18 | The same option, two labels | Unity's node options take the catalogue's names as the hub's window shows them (`in`, with a *declared* tick beside it), where Graph Toolkit allows; where it does not, the catalogue gains a `label` that both editors read | §5.5 |
| D19 | The tools | `Link/hub.sh build` builds `link-probe` and `link-graph` too; `Link/hub.sh probe ...` and `Link/hub.sh graph ...` run them. `link-graph new` writes a route or a graph file for two named schemas | §5.6 |
| D20 | Starting the hub from Unity | A menu of the window: the hub with its window, the headless hub, either with a session of `Link/Sessions`, always `--local-only` unless unticked. The window shows the output of what it started and stops only that. On a machine where the hub is not built it says what to run | §5.6 |
| D21 | A peer's version | `hub/state` gains `peers/<id>/version`. The hub's *Hub* tab and Unity's window show it, with a warning beside a peer older than the hub | §5.6 |
| D22 | The hub's window at start | A route whose client is not connected is **waiting**, not in error: it is not counted in the session bar's errors, and the *Routes* tab says once which clients the session waits for | §5.7 |
| D23 | The probe | Its scripted pointer stays within the range `pointer` declares | §5.6 |
| D24 | The tutorial | Rewritten on the window as its main path, with the Inspector path kept short beside it, and done again step by step (root `AGENTS.md`, rule 9). A test reads its JSON blocks and checks them | §5.8 |
| D25 | Scenes | None new. The scene of the tutorial is not committed. The window is shown in [Demos](../Demos.md) on `4 One Graph Two Places` of Phase 4 | §5.8 |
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
| O1 | May the phase start | **Answered on 2026-12-23**: "Implement Docs/Link/Phase5-EaseOfUse.md" |
| O2 | **Answered on 2026-12-23: yes** ("yes to O2"). **May the Unity Editor send a graph to a route of the hub (D16).** Phase 3's decision was about a scene. The window is a tool in the Editor, not a scene, and the hub's user could allow it: a switch in the hub's window, off by default, *Accept graphs from tools*, and only from a peer of kind `tool`. With it, an edit in Graph Toolkit could be heard through the hub at once | Not sent. M6 and M7 build the reading only, and the file both ways |
| O3 | **Control Channels' share of the friction.** Four items are that section's: the blank first row and the stale warning of the channel hub's Inspector, no ready component that writes or draws a stream, and no range on a row's field. May this phase make those named changes in `com.sonosthesia.channels`, with that section's tests and documents, or do they wait for a phase of Control Channels | They wait. The window works round the first three (it adds a filled row, and shows and makes streams); they stay in [Backlog](../Backlog.md) §8 |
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
   [Backlog](../Backlog.md) §8.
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
  [Backlog](../Backlog.md) §1 asks the owner; M0 does not wait for it.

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
│       [Get graph] [Run in the scene]            hub's graph differs  │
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
  `Channels.md` §4: `routes/<name>/revision`, a hash of what the
  route's graph does (corrected at M2; the plan had an integer that
  rises); and a **call** named `graph`
  on the node `routes/<name>`, whose result carries the route's graph
  as the text of a graph file (`Graphs.md` §2: format, version, name,
  the two schemas, nodes, wires). A hub of 0.4 answers any peer; it
  changes nothing. **Spike S3** settles how a text of some kilobytes
  travels in a command's result, and what a client of 0.3 sees.
- **In the window.** *Get graph* asks, makes
  `<route>.linkgraph` beside the scene (or in a folder the window
  remembers), or updates the asset it made before, and opens it. The
  asset remembers the hub, the route and the revision it came from;
  the window writes *hub's graph differs* when the state's revision
  is not that one, and *changed here* when the asset was saved since.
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
  [Design](../Design.md).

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
| M1 | A | The six spikes of §5.9, each with its result written in [Design](../Design.md) |
| M2 | B | The specification: the fallback and warnings in `Graphs.md`; a schema by name, `warnings`, `revision` and a peer's `version` in `Channels.md`; protocol 0.4 in `Protocol.md` (the call `graph`, `First Found` and this machine); the fixtures, written by hand |
| M3 | B | Both engines on the new fixtures; warnings carried to the hub's summary, `link-graph` and Unity; *Link Field Ranges*; the share's new row; `First Found`; the probe; `hub.sh` and `link-graph new`. Hand-over note |
| M4 | C | The window, reading only: the scene's channels and live streams, its own connection, the hub, peers, routes, maps, problems. Its tests and its cost |
| M5 | C | The window's actions: add and duplicate a channel with the field editor, share, ranges, map, test stream, the remedies of *Problems*, a session read with no hub, the tools menu. **Checkpoint 1: stop** |
| M6 | D | The hub of 0.4: the revision, the call `graph`, a peer's version; the window's *Import* beside a route; if O2 says yes, `set-graph` and its switch |
| M7 | D | Unity: *Get graph* into an asset and its state against the hub's, *Export for the hub*, *Run in the scene*, the labels. Hand-over note |
| M8 | E | The hub's window: waiting routes, warnings, versions |
| M9 | F | The tutorial rewritten and done again; its JSON blocks under test; the measure counted. [Demos](../Demos.md) shows the window on a scene of Phase 4. **Checkpoint 2: stop** |
| M10 | F | The measurements of D27; the twenty-two earlier scenes against the hub of 0.4; the close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents and the tutorial brought up to date, the two `AGENTS.md` files given the window, the assembly and the test counts, and what is left written in [Backlog](../Backlog.md) |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start (O1). Say whether the Editor may send a graph to the hub (O2), whether Control Channels' four items are made here (O3), who declares ranges in Unity (O4), and whether a range not declared may be taken as 0 to 1 (O5). Say whether `Unity/Assets/Scratch/` is ignored (O6). Confirm or change the other defaults (O7) |
| Before M0 | Follow the tutorial as it is by hand ([Backlog](../Backlog.md) §1, first row): what the agent could not click is the ground this phase is planned on |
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
- Each spike's result is written in [Design](../Design.md), whether it
  helped or not.
- A friction met while building, which the tutorial did not name, is
  added to the tutorial's §12 and answered or sent to the backlog.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

### 9.0 Summary

Built on 2026-12-23 (M0 to M10), at the owner's word, through its two
checkpoints. The owner's try of the window at Checkpoint 1 asked for
two changes, made at once (§9.8); at Checkpoint 2 the owner followed
the tutorial ("Tutorial works") and answered O2 with yes. O3 to O7 were
not answered; their defaults were taken and stay unconfirmed
([Backlog](../Backlog.md) §2).

- **Done when** (§1):
  1. Met at M5: a channel, a share and a test stream from the window
     with no script and no error; the owner did it at Checkpoint 1.
  2. Met at M3: a *declared* range with none declared is taken as 0 to
     1, with a warning in both editors and in `link-graph check`.
  3. Met at M4 and M5: the window, in Edit Mode and in Play Mode.
  4. Met at M7.
  5. Met at M3 and M5. An agent has not opened the menus; the owner
     started the hub from them in the tutorial.
  6. Met at M4 and again at M10 (§9.16).
  7. Met at M9 and M10: the tutorial was followed by the owner, and the
     twenty-two scenes pass against the hub of 0.4.
- **Beyond the plan**: the warning outside Play Mode and the lists of a
  new route's ends (§9.8); `set-graph` and *Send to the hub* (§9.15),
  which the plan described and left to the owner.
- **Missed**: 16 steps in place of 13 (§1). What is left is the route,
  made in the hub's window.
- **What differs from the plan**: a route's revision is a hash and says
  only that two graphs differ (§9.3); ranges are edited on the field's
  line and not in a dialog.

**Hand-over.** `Link/hub.sh build`, then *Window > Sonosthesia > Link*
in Unity on any scene with channels. [Design](../Design.md) §26 is how
it works, [the tutorial](../Tutorials/ChannelsAndMappings.md) how to use
it. What is left is in [Backlog](../Backlog.md): the owner's checks in
§1, the defaults in §2, a route made from the Link window first in §5,
and what is Control Channels' in §8.

### 9.1 M0: the baseline (2026-12-23)

Tests before any change: `cargo test --workspace` 147 passed; `npm
test` 56; in Unity `Link.Tests` 150 and 1 skipped, `Link.Channels` 25,
`Link.Graph` 43 with `ARunOfManyStreamsAllocatesNothingOnceWarm`
failing on 3,192 bytes (seven times the 456 bytes the Editor allocates
by itself now and then), `Link.Graph.Editor` 28, `Link.SceneTests` 63,
`Testing` 126.

The tutorial was done once, its clicks replaced by the serialized
fields and the functions behind the buttons. The measure of §1 holds:

| Measure | Counted |
| --- | --- |
| Lines of script | 107 (66 and 41) |
| Errors met doing nothing wrong | 4, and a fifth with `First Found` against a `--local-only` hub, which browsed for ever and said nothing |
| Times the graph is made | 2 |
| Steps | About 26 |
| Places to look | 5 |

Three frictions the tutorial had not named: the hub silently takes
another port when 47400 is in use; `link-hub-app --help` opened the
window; `link-graph check` said *not checked* for a session without
schemas and exited with 0.

### 9.2 M1: the spikes (2026-12-23)

All six gave a way to build what was planned
([Design](../Design.md) §26.1). S6 fixes how M7 rewrites an asset: in
place.

### 9.3 M2: the specification (2026-12-23)

`Graphs.md`, `Channels.md` and `Protocol.md` (0.4) with their
fixtures, written before the engines. Corrected in this plan:
`revision` is a hash, so Unity can say that the hub's graph differs
and not that it is newer (D15, §5.5).

### 9.4 M3: the engines and the small defaults (2026-12-23)

Built as planned, with these differences:

- The call `graph`, `revision` and a peer's `version` were built in
  the hub here and not at M6, since the fixtures of M2 needed them.
  M6 keeps *Import* beside a route.
- `link-graph new -o <session>` adds the route to a hub session.
- `link-hub-app` has `--help` and `--no-session` and prints the
  address it listens on, which the Unity window needs.
- One change outside this section's folders: its rows in the shared
  table of dependencies that the tests of `com.sonosthesia.testing`
  check.

**Hand-over note.** Rebuild with `Link/hub.sh build`: a hub of 0.3
has no warnings and no call `graph`. `LinkSchemaRanges.TryGet` is
unchanged; `LinkGraphMap.GraphErrors` now holds warnings after the
errors, so test `IsWarning` before treating one as a failure.

### 9.5 M4: the window, reading (2026-12-23)

[Design](../Design.md) §26.5 describes it and §26.6 its cost. Found by
looking at it on real scenes:

- After each script reload it listed two pools of `4 One Graph Two
  Places` as having no channel hub. The pools had woken before the
  hub and kept that answer. The window now asks again; the cause is
  Control Channels' ([Backlog](../Backlog.md) §8).
- The lines of streams broke in the middle of a field, and long
  numbers were cut. A field now stays whole.

### 9.6 M5: the window's actions (2026-12-23)

Add, duplicate, share, map, ranges, test stream, remedies, a session
read with no hub, the hub started and stopped. Differences:

- A range is edited on the field's line; there is no *Ranges…*
  dialog.
- *Get graph*, *Run in the scene* and *Export for the hub* are M7's
  and have no button yet.
- *Map to* writes the graph beside the scene, and in `Assets/` when
  the scene was never saved.

Tests at the end of M5: `cargo test --workspace` 151 passed; `npm
test` 57; `Link` 158 and 1 skipped; `Link.Channels` 26;
`Link.Channels.Editor` 23; `Link.Graph` 54, of which two allocation
tests failed in the full run: the one of M0, and
`NothingIsAllocatedWhileStreamsPass` on 456 bytes, which then passed
alone three times of three; `Link.Graph.Editor` 29;
`Link.SceneTests` 63; `Testing` 126. Explicit, against the release
hub: `TheReleaseHubIsStartedReadAndStopped` and `TheCostOfTheWindow`
passed. **Not run**: `LinkEarlierScenesTests` against the hub of 0.4
(M10).

`the_test_pattern_sends_clock_that_the_follower_turns_into_time` is
flaky with or without this phase: 2 of 10 runs alone failed, and 2 of
10 on the code as committed before it.

### 9.7 Checkpoint 1: what the owner is asked to try

Rehearsed by the agent through the window's own buttons, with a
headless hub, except the menus, the dialogs and the hub with its
window, which an agent cannot click.

0. In a terminal, once: `Link/hub.sh build`.
1. *File > New Scene*, save it (for example
   `Unity/Assets/Scratch/Checkpoint1.unity`; git does not ignore that
   folder), then *Window > Sonosthesia > Link*.
2. *Add channel…*: name `pulses`, **Add field**, `level`, **Add
   channel**. Again: `lamps`, with a field `size`.
3. **Share** on `pulses`, and accept what it adds. On `lamps`,
   **Share**, unfold it, and choose *Writable*.
4. *Start hub ▾ > With its window > No session*.
5. Play. Unfold `pulses` and press **Test**: a bar rises and falls.
6. In the hub's window, *Routes*: make a route from `pulses` to
   `lamps`, and wire `level` to a *Remap* and to `size`, leaving
   *declared* ticked. It works, with a warning. Back in Unity the
   route is listed as this scene's; press **Test** again and `lamps`
   moves too.
7. Stop playing. Undo a few steps. Press **Stop** in the window.
8. Open `Unity/Assets/Scenes/Link/Phase4/4 One Graph Two
   Places.unity` and look at the window there, then *Session ▾* with
   one of the sessions while no hub runs.

Questions: is this the window that was meant; what does it lack; is
anything in it in the way; and O2 to O7 (§2.4), O2 before M6.

**Next: M6**, when the owner says so.

### 9.8 After the owner's first try (2026-12-23)

The owner got stuck at step 5: with the scene not playing, the
channels were not in the hub and **Test** was off, and the window gave
the reason only in a tooltip and in a dim line at its end. Once
playing: "works nicely". Two suggestions, both built the same day:

- **A warning outside Play Mode**, under the hub's line: the scene's
  shared channels are not declared to the hub and no stream passes,
  with a **Play** button. It is a state and not one of *Problems*. It
  is not shown when the connection has *Connect In Edit Mode*, since
  the channels are then declared.
- **The ends of a new route chosen from a list** in the hub's window:
  the channels shared now, by client, those that can be read for
  *from* and written for *to*, already filled in (a channel that no
  route reads yet, and a channel of the same client to write).
  *another, typed…* takes `owner/channel` for a client that is not
  connected. The fields had suggestions before (`datalist`), but in
  the window on the Mac nothing showed that they were there. This is
  work on the hub's window that M8 did not list.

Checked: `npm test` 59 passed, `npm run capture` passed, the warning
seen on the owner's scene, and the Unity tests once that scene was
saved: `Sonosthesia.Link.Channels.Editor.Tests` 24 passed (with the
new `OutsidePlayModeItWarnsThatTheHubSeesNoChannel`),
`Sonosthesia.Link.Channels.Tests.EditMode` 26,
`Sonosthesia.Testing.Tests.EditMode` 126. The hub's own window was not
looked at, only its page in a browser.

**Checkpoint 1 is passed**: the owner asked for M6 the same day. O2 to
O7 were not answered; for O2 the default is built (nothing is sent to
the hub).

### 9.9 M6: Import beside a route (2026-12-23)

The rest of M6 was built at M3 (§9.4). *Import* beside a route:

- The rule is in [Graphs.md](../../../Link/Specs/Graphs.md) §2. The plan
  said "newer than its graph" and not since when: it is since the
  graph was last changed in the hub, or, for a route loaded with a
  session, since the session was saved. A route just made is offered
  any file of its name. A node moved is not a change.
- The hub never takes a file by itself. The window asks once a second
  while *Routes* is open, and the file goes in through the graph view,
  so *Undo* takes it back.
- A file that is newer and cannot be read says so instead.
- `/`, `\` and `:` of a route's name are written `-` in the file's
  name, for *Export…* too. Two routes whose names differ only there
  share a file.

Checked: `cargo test --workspace` 152 passed, `npm test` 60, `npm run
capture` passed with a new step, the release hub built. **Not done**:
the button pressed in the hub's own window with a real file. The
owner's hub was running and was left alone.

### 9.10 M7: one graph, two places, in Unity (2026-12-23)

Under each route of the Link window: **Get graph**, **Run in the
scene**, and once the route has an asset, *Open graph*, its state
against the hub's, and **Export for the hub** when it was changed here.
Each map of the scene has *Export for the hub* too.
[Design](../Design.md) §26.7 says how the state is told.

What differs from the plan, and what was found:

- **Undo of a rewritten graph works only while a window shows it.**
  With none, Graph Toolkit gives back the nodes of the new graph
  without its wires. So *Get graph* records a step of Undo only when
  the graph is open, and asks first when the asset was changed here.
- The asset is looked for among the scene's maps and beside the scene,
  and nowhere else: a route of another scene may have the same name.
- *Run in the scene* asks before it adds the channel `<name>-local`,
  and is one step of Undo with it. The new map is pointed at and not
  selected, since a selection is a step of Undo of its own.
- A graph that a hub gives says its `revision`. Both readers kept it as
  an unknown member and would have written it back into the graph; they
  now leave it out (Channels.md §4.1).
- **Labels (D18)**: Unity's options and ports carry the catalogue's
  names (`in`, `in declared`, `attackEase`) and no longer *In
  Declared*, *Attack Ease*. The catalogue gained no `label`. A test
  reads the catalogue.

Checked: `Sonosthesia.Link.Channels.Editor.Tests` 26 passed,
`Sonosthesia.Link.Graph.Editor.Tests` 32. A graph was taken from the
release hub (the session `4 One Graph Two Places`, a headless hub),
found the same, exported, and passed `link-graph check`. **Not done**:
the whole way by hand, with *Import* pressed in the hub's window; it is
in [Backlog](../Backlog.md) §1.

**Hand-over note.** A route's graph is changed in one of two places.
In the hub's window: *Get graph* in Unity takes it. In Unity: save the
graph, *Export for the hub*, then *Import* beside the route in the
hub's window. When both changed, the one that is taken replaces the
other; nothing merges two graphs. The state in the Link window is of
the graph as it was last **saved**.

### 9.11 M8: the hub's window (2026-12-23)

- **Waiting (D22).** A route kept from being bound only by clients that
  are not connected says *waiting for Tutorial*, dim, and is counted as
  waiting and not as an error. When every route of the session waits,
  *Routes* says so once, with **New**, which asks first when the
  session has no file.
- **Warnings** in the route's row, above its graph, on their node and
  in the session bar's list, apart from the errors.
- **Versions (D21)**: the hub's own, and each peer's, marked when it is
  older than the hub.

The plan had the message only when no peer is connected at all; the
Link window is itself a peer, so it would never have been seen.

Checked: `npm test` 63 passed; `npm run capture` passed with two new
steps, their captures looked at.

### 9.12 M9: the tutorial (2026-12-23)

The new path was done step by step on the Link window, with a headless
hub and no script, then the [tutorial](../Tutorials/ChannelsAndMappings.md)
was rewritten on it: the window first, the scripts that draw streams as
an optional part, the Inspector as one table, code and files last. Its
§12 says what was run and what was not.

**The measure of §1:**

| Measure | Before (§9.1) | Aim | Now |
| --- | --- | --- | --- |
| Lines of script before a stream is seen moving | 107 | 0 | 0 |
| Errors and warnings met doing nothing wrong | 4, or 5 | 0 | 0 on the tutorial's path; one warning, `no-range`, for who does not tick *range* |
| Times the graph is made | 2 | 1, and one click | 1, and one click (*Run in the scene*) |
| Numbered steps to both mappings running | About 26 | Half | **16: the aim is not met** |
| Places to look to learn why nothing moves | 5 | 1 | 1 for the scene and its routes (*Problems*); the graph itself is still in the hub's window |

Of the 16 steps, 5 make the two channels and show a stream, 4 share
them and start the hub, 5 make and save the route, and 2 run it in the
scene. The route's 5 are the largest part left, and the window cannot
shorten them while it sends the hub nothing (O2).

**Found and fixed.** A graph deleted with no graph window open stays in
Graph Toolkit's memory, and could be given for a graph made later under
the same name, and saved over it ([Design](../Design.md) §26.7;
`AGraphMadeWhereOneWasDeletedHasAnIdentityOfItsOwn`). The labels *Keys*
and *Stops* are now the catalogue's `keys` and `stops`, which M7 had
missed.

**A test reads the tutorial** (`Link/Hub/channels/tests/tutorial.rs`):
its session, its second route and the graph in its script, each with no
error and no warning.

Checked: `cargo test --workspace` 154 passed;
`Sonosthesia.Link.Channels.Editor.Tests` 26,
`Sonosthesia.Link.Graph.Editor.Tests` 33,
`Sonosthesia.Link.Graph.Tests.EditMode` 54,
`Sonosthesia.Link.Channels.Tests.EditMode` 26,
`Sonosthesia.Link.Tests.EditMode` 158 and 1 skipped,
`Sonosthesia.Testing.Tests.EditMode` 126; explicit,
`TheReleaseHubIsStartedReadAndStopped`. `LinkEarlierScenesTests`
against the hub of 0.4 is M10's.

### 9.13 Checkpoint 2: what the owner is asked to try

Follow §2 to §7 of the
[tutorial](../Tutorials/ChannelsAndMappings.md) by hand, start to end, and
**count what stopped you**. It takes about twenty minutes. No agent has
clicked these, so look at them most:

1. *Start hub ▾ > With its window > No session* (§4, step 3).
2. The route and its graph in the hub's window (§5).
3. **Import** beside the route, after **Export for the hub** in Unity
   (§7).

Then, if you like, §8 to see the streams drawn in the scene.

Questions: what stopped you; are 16 steps few enough; and O2 to O7
(§2.4). O2 matters most now: with it, the change made in Unity could
reach the hub in one press and not two, and the window could make the
route.

**Next: M10**, when the owner says so: the earlier scenes against the
hub of 0.4, the last measurements and the close.

### 9.14 Checkpoint 2, passed (2026-12-23)

The owner: "Tutorial works, yes to O2, start M10". So the steps that no
agent had clicked (the menus, the route in the hub's window, *Import*)
were followed by a person and work. No change was asked for.

### 9.15 A tool may send a graph: O2 answered (2026-12-23)

Built before M10's measurements, so that they are of the final hub.
[Design](../Design.md) §26.7 has the reasons.

- **Specification**: the call `set-graph` and the leaf
  `hub/accepts-graphs` (Channels.md §4, §4.1; Protocol.md §16.6). It
  stays protocol 0.4, which was made in this phase.
- **The hub**: `Channels::set_route_graph`; the switch in its settings,
  `--accept-graphs` for the hub and the headless hub, and *Accept graphs
  from tools* in the tab *Hub*. A route open in the window shows the
  graph sent, says who sent it, and Undo takes it back.
- **Unity**: *Send to the hub* under a route whose asset was changed
  here; dim, with the reason, for a hub that does not accept graphs.
  *Export for the hub* stays.
- **Not in the plan**: the sender gives the revision it replaces, so an
  edit made in the hub meanwhile is not lost; and a graph with an error
  is refused.
- **Checked**: three tests of the hub (`route_graph.rs`); the window in
  a browser (`npm run capture`, *graph sent by a tool*); in Unity
  against `ScriptedHub`, and against the release hub
  (`AGraphIsSentToTheReleaseHub`, explicit); and §7 of the tutorial with
  the scene playing: `out` changed from 0.2 to 0.5 in Unity was sent,
  and the next stream of `lamps` had it.

Found beside it: the tutorial still said that the probe leaves
`pointer`'s range, which M3 had put right; the line is gone.

### 9.16 M10: the measurements and the earlier scenes (2026-12-23)

**D27 holds in its three parts**; the figures are in
[Design](../Design.md) §26.6 and §26.9:

- the window closed, hidden or open costs a frame nothing that can be
  measured, now also with the frame not held to 60 a second;
- a stream's path allocates nothing with the window open;
- the hub's delay of a MIDI message is the same while a graph is asked
  for, or sent, a hundred times a second.

**The twenty-two earlier scenes** played for 4 s each against the
release hub of 0.4 (`LinkEarlierScenesTests`, Phase 4's four added), all
passed.

### 9.17 The close (2026-12-23)

As rule 3 of the documentation structure: this plan moved to `Done/`,
the four documents, the tutorial and the two `AGENTS.md` files brought
up to date, what is left written in [Backlog](../Backlog.md).

**Tests at the close.** `cargo test --workspace` 157 passed, 0 failed,
14 ignored; `npm test` 63; `npm run capture` all passed. Unity:
`Link.Channels.Editor.Tests` 26, `Link.Graph.Editor.Tests` 33,
`Link.Graph.Tests.EditMode` 54, `Link.Channels.Tests.EditMode` 26,
`Link.Tests.EditMode` 158 and 1 skipped, `Testing.Tests.EditMode` 126,
`Link.SceneTests` 63; explicit, `LinkEarlierScenesTests` 22,
`AGraphIsSentToTheReleaseHub`, `TheReleaseHubIsStartedReadAndStopped`
and `TheCostOfTheWindow`.

**Not checked**: *Send to the hub* against the hub with its window open,
which only a person can do ([Backlog](../Backlog.md) §1).
