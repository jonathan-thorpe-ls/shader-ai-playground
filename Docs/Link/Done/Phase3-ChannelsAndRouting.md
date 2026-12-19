# Link - Phase 3: Channels and Routing

The plan of the next phase of Link: control channels shared between
the hub and its clients, the hub's window showing them and mapping
them from one client to another, the hub turning touches, collisions
and pointers into MIDI and MPE notes on a port of its machine, and a
scene that shows the hub and everything connected to it.

**Status: finished on 2026-12-19.** The owner asked for it to be
implemented the same day (O1), passed checkpoint 1, and asked for the
phase to be completed (§9.11): M10 to M15 were built without stopping
at checkpoint 2, whose checks are in the [Backlog](../Backlog.md) §1.
O2 was not answered, so the bridge's operation writes the pitch. The
log is §9, its summary at the top.

**The number.** The plan was first written as Phase 6. The owner
numbered it 3. Sound analysis, a session in space and wider protocols,
which the [Overview](../Overview.md) proposed as phases 3 to 5 until
then, are now 4 to 6 and still have no plan. The documents in
[Done]() keep the earlier numbers.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md) and [Design.md](../Design.md) §1 to §9 and
  §13: the hub, feeds, the wire format, clocks, state feeds, the Unity
  client.
- [The protocol](../../../Link/Specs/Protocol.md), version 0.1, which
  this phase extends.
- [Control Channels Design](../../ControlChannels/Design.md) §4 to §9:
  schemas and fields, the life cycle, the frame step, writers and
  listeners, the *Map* operation. Its §10.2 has endpoints, and its
  §10.4 the fields of `pointer`, `collision` and `touch` with their
  units.
- [MIDI Design](../../MIDI/Design.md) §5 and §6: notes, the encoder, the
  `note` schema.
- [Virtual Instrument Design](../../VirtualInstrument/Design.md) §5 and
  §6: the `gesture` schema, its mapping, and the pitch of the object
  hit. This phase resembles them and does not depend on them.
- [Sound Design](../../Sound/Design.md), where it describes its panels:
  the same UI Toolkit controls on the screen and in world space.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).

Words: "channel" on this page is always a channel of Control Channels,
written "control channel" where a MIDI channel is near. "Hub" is the
Link hub; the component of Control Channels is the "channel hub".
"Session" alone is a session of Live; what the hub saves is a "hub
session". The new words are in §5.1.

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

```mermaid
flowchart LR
    subgraph A["Client A: a scene"]
        AS["touch, collision,<br/>pointer sources"] --> AC[("pad<br/>readable")]
        AG[("guest<br/>writable")] --> AP["stream pool"]
    end
    subgraph H["Hub"]
        CF["channel feeds:<br/>one per shared channel"]
        RT["routes:<br/>mapping, admission, limits"]
        HC[("hub channel<br/>schema note")]
        NO["note output:<br/>plain or MPE"]
        HS["hub/state:<br/>hub, peers, channels, routes"]
        SE["hub session:<br/>a file"]
        CF --> RT --> CF
        RT --> HC --> NO
        SE -.- RT
    end
    subgraph B["Client B: another scene, or the same one"]
        BG[("lights<br/>writable")] --> BP["stream pool"]
    end
    AC -- "streams, as demanded" --> CF
    CF -- "mapped streams" --> BG
    CF -- "loopback" --> AG
    NO --> MP["MIDI port:<br/>a device, Link Hub,<br/>or a port made for it"]
    HS -. "state feed, read-only" .-> A
    HS -. "state feed, read-only" .-> B
```

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline, the spikes | M0, M1 |
| B | The specification: protocol 0.2 with channel feeds, demand, a peer's description and the hub's own state feed; a second document for the schemas that travel, the mapping and the hub session file, and the note output; fixtures | M2 |
| C | Channels through the hub: the hub's channel feeds, the Unity client, a bridge package to Control Channels, a probe that stands in for a client; the hub and its peers shown in a scene, as a panel and as objects | M3 to M5 |
| D | The window in tabs, and its *Channels* tab | M6 |
| E | Routes: the mapping engine with its kinds of mapping, routes between clients and back to the same one, hub sessions saved and loaded, the *Routes* tab | M7 to M9 |
| F | Notes: hub channels, the note output on a port the user chooses, contact schemas that carry the pitch of their target, the default mappings, the *Notes* tab | M10 to M12 |
| G | The measurements, the earlier scenes checked, the close | M13 to M15 |

**Done when:**

1. A scene shares control channels with the hub by naming them: each
   is declared readable, writable or both, with its schema, and the
   hub lists it under the client that owns it (M3, M4).
2. A peer tells the hub what it is: its kind, and a description of
   its engine, version, platform, and whether it is an editor or a
   build. A scene can add to it (M3, M4).
3. A client sends a channel's streams only while the hub wants them,
   only the fields the hub asks for, only what changed, and at most
   100 times a second; the hub can ask for less (M3, M4).
4. The protocol's version 0.2 specifies everything this phase sends,
   with fixtures that the Rust and the C# implementations both decode
   and encode (M2).
5. The hub's window has a *Channels* tab: for each connected peer, its
   channels with their access, schema, rate and switch, and the
   streams in flight of a channel the user watches (M6).
6. A scene shows the hub it is connected to and every peer of that
   hub with its description, from a state feed the hub publishes: in
   a UI Toolkit panel that also serves in world space, and as objects
   in the scene. A scene can read that feed and cannot change the hub
   (M5).
7. The window has a *Routes* tab where a route is made from a readable
   channel to a writable one, of the same client or of another, with
   a mapping between their schemas made of remaps, curves and
   modulations, edited while streams pass (M7, M8).
8. What the hub is set to do is a hub session: kept between runs,
   saved to a file and loaded from one. A session loaded when a
   client is missing or a channel has changed keeps everything it
   can, and shows each thing it cannot bind as an error that says why
   (M7, M8).
9. A touch, a collision or a pointer in a scene plays a note on a
   MIDI port of the hub's machine, plain or MPE, with no MIDI
   component in the scene. The port is chosen in the window's *Notes*
   tab, and the note's pitch is the one its target object carries
   (M10, M11).
10. Nothing on the path of a stream allocates in steady state in the
    Unity client, and a route adds no measurable delay to the hub's
    MIDI path (M4, M13).
11. The delays are on record: a stream from one client to another and
    back to itself, and a contact to its MIDI bytes at the port (M13).
12. Seven scenes are built by their builder and pass their tests; the
    eleven scenes of Phases 1 and 2 still pass theirs against a hub of
    version 0.2 (M14).
13. The owner has tried the window at the two checkpoints, and what
    the owner said is acted on or in the backlog (M9, M12).

Not in phase 3, and not to be started: channels published by Live (a
track's notes as a `note` channel); MIDI inputs of the hub decoded
into `note` channels; a client reading another client's channel
without a route; routes or any other change to the hub made from a
client; notes played at their time and not at their arrival;
envelopes, smoothing or arpeggios in the hub; a formula as a kind of
mapping; OSC; MIDI 2.0; approval of peers; a headset on the owner's
head (the scene's elements are made to serve there, and are checked in
the Editor).

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-19

From the request for this plan:

| Question | Decision |
| --- | --- |
| What is shared | Control channels, between clients and the hub. The protocol's specification is updated for it |
| Access | A channel is declared readable, writable or both |
| The hub's window | A tab that shows the channels each connected client publishes |
| In a scene | Elements that show the hub's information and the connected clients: game engines, workstations or anything else |
| Mapping and routing | A general system in the hub, with its interface: streams are mapped between channels of different schemas and routed between clients. A loop back to the same client after mapping is possible |
| Notes | A mapping system in the hub, with its interface: `touch` and `collision` channels become a `note` channel, which becomes MIDI or MPE messages on a port of the hub's machine that the user chooses |
| For now | Documents only |

From the owner's answers to the first form of this plan: "as
recommended", except the rows below. The recommendations that were
taken are in §2.2 and §2.3.

| Subject | The owner's answer | Where it went |
| --- | --- | --- |
| The number | Phase 3 | Above; the three proposed phases are 4 to 6 |
| Kinds of mapping | "Allow different types of mapping: simple remap, curve, modulation with multiple source parameters" | D17, §5.4. The owner wrote this beside D5; D5 is what a channel shared as both sends, and the form of a mapping was D17 and Q5, so it is read as an answer to those, and D5 stays as proposed |
| Rate | "Max 100 Hz, possible rate limit on hub, send only what is needed" | D6, D7, §5.2 |
| What a peer says of itself | "Peers can describe themselves in more detail: environment, version, editor or build" | D10, §5.2 |
| The pitch of a contact | "Create an expanded schema for touch, collision, pointer control channels which carry a pitch specified by the target object" | D24, §5.6. Where the pitch is written is open (§2.4) |
| The window's technology | The planner's choice, given the specification as it now is | D26: Preact |
| The scene's elements | "Keep in mind we want to be usable in XR: world-space game objects, and UI Toolkit where it makes sense" | D28, §5.5 |
| What a scene may change | Nothing: `hub/state` is read-only. "Scenes can only declare themselves, their channels, read/write status" | D9 |
| Notes at their time | Not built | D23 |
| Where routes live | In the hub's settings folder, and "save and load to files as a session; when loaded do best effort and show missing clients or incompatible channels as errors" | D19, §5.4 |
| The bridge package | Link's: `com.sonosthesia.link.channels` | D13 |

Earlier decisions that bind this phase ([Design](../Design.md) §15.1):
workstations and clients meet only through the hub; performance and
low delay first; the protocol is specified in `Link/Specs`; the hub is
a Rust core with a Tauri window; MIDI inside Unity is the MIDI
section's; anything on the local network may connect.

### 2.2 The defaults

D1 to D31 were proposed by the planner. The owner accepted them as
recommended on 2026-12-19, with the changes of §2.1, which are written
into the rows marked **owner**. D32 to D38 are new: the answers called
for them, and they are the planner's, **not confirmed**.

| # | Question | Decision | Where |
| --- | --- | --- | --- |
| D1 | The phase's number | **Owner:** 3 | Above |
| D2 | How a channel travels | As a feed of a fourth kind, *channel*. A shared channel is one feed, declared by its owner with its access and its schema | §5.2 |
| D3 | A feed's name | `channel/<owner>/<name>`. The owner is the peer's name, so a route still finds its ends after a client connects again. Two peers of one name cannot both share a channel of one name: the second is refused and says so | §5.2 |
| D4 | Who reads and writes a client's channel | The hub only, through routes. A client does not subscribe to another client's channel | §5.4 |
| D5 | What "both" means | The owner sends the streams its own sources and operations wrote, and takes the streams the hub writes. It does not send back what the hub wrote | §5.3 |
| D6 | When and how often a client sends | **Owner:** only what is needed, at most 100 times a second. Only while the hub wants the channel (a route reads it, or the window watches it), only the fields the hub asks for, and sets no more often than the hub asks | §5.2 |
| D7 | What a stream's records hold | A begin, sets and an end, each with the fields it carries named by their index: a begin the fields asked for, a set those of them that changed, an end its reason and the final ones. Values are `f32`, as the tables hold them | §5.2 |
| D8 | Values written in a tail | They do not travel: the end is a stream's last record | §5.2 |
| D9 | How a client learns of the hub and its peers | From a state feed the hub publishes itself, `hub/state`: the hub, its ports, its peers with their kind and description, their channels, the routes and the note outputs. **Owner:** read-only. A scene declares itself and its channels, and changes nothing else | §5.5 |
| D10 | What a peer is | Hello gains a kind: game engine, workstation, tool or other. **Owner:** a peer also describes itself in more detail, in a frame of its own: named values such as its engine, version, platform, editor or build | §5.2 |
| D11 | The protocol's version | 0.2. Everything is added, by the rules of the protocol's §5, so the fixtures of 0.1 stay as they are. M2 checks what a reader of 0.1 does with a feed list that holds a kind it does not know | §5.2 |
| D12 | The specification's layout | `Protocol.md` gains the frames. A new `Link/Specs/Channels.md` holds what is a contract but not a frame: the schemas that travel, the mapping and the hub session file, the note output | §5.2, §5.6 |
| D13 | The Unity side | Frames and the channel feed in `com.sonosthesia.link`, which still depends on the MIDI core only. **Owner:** a new bridge package of this section, `com.sonosthesia.link.channels`, is the only one that knows both Link and Control Channels. **This is a dependency between areas**, recorded here as the root `AGENTS.md` asks | §5.3 |
| D14 | How a scene shares channels | One component, `LinkChannelShares`, with a row per channel: the channel's name, the name it is shared under, its access. It finds its channel hub and its connection in its parents | §5.3 |
| D15 | What stands in for a client in the hub's tests and demos | A probe, `link-probe`: a peer that plays scripted `touch` and `collision` streams and prints what it is sent. The hub's test pattern also plays a touch on a channel of the hub's own | §5.8 |
| D16 | Where a route runs | In the hub's core, on the thread that read the frame, at once. The hub has no step of its own; only a rate limit holds a value back | §5.4 |
| D17 | The mapping | **Owner:** several kinds of mapping. Each destination field has an assignment of one kind: a constant, a copy, a remap, a curve, or a modulation, in which one source is changed by up to three others. The file names the kind, so that a kind can be added later | §5.4 |
| D18 | What else a route does | Admission by a field's range at the begin; a limit on its streams in flight with *refuse* or *steal oldest*; a limit on the sets it writes each second. No envelope and no smoothing | §5.4 |
| D19 | Where routes are kept | **Owner:** in a hub session. The present one is kept in the hub's settings folder at each change; a session is saved to a file and loaded from one. Loading does what it can, and shows a missing client or a channel that no longer fits as an error | §5.4 |
| D20 | Hub channels | A channel the hub owns, declared in the hub session: the place between a route and a note output. Any route may write it and read it | §5.6 |
| D21 | The note output | A port of the MIDI section's note encoder to Rust, held to it by shared fixtures: plain or MPE, zone, members, bend range, slide controller. It plays a hub channel that has the fields of `note` | §5.6 |
| D22 | The port | Any MIDI output the hub can open. On macOS an output may name a new virtual port, which the hub makes. On Windows only existing ports | §5.6 |
| D23 | When the notes play | **Owner:** when they arrive. Playing them at their time is not built | §5.6 |
| D24 | The pitch of a contact | **Owner:** expanded schemas for `touch`, `collision` and `pointer` channels carry a pitch that the target object specifies. A mapping can still work a pitch out from a position, for a channel of a plain schema | §5.6 |
| D25 | The default mappings | From each of the three contact schemas, plain and pitched, to `note`, shipped with the hub and editable; `gesture` to `note` if that schema is built when M10 is reached | §5.6 |
| D26 | The window | Tabs: *Hub* (what the window shows today), *Channels*, *Routes*, *Notes*. **The planner's choice, at the owner's word:** Preact with TypeScript. The views stay functions of a summary, tested without a window | §5.7 |
| D27 | How an agent looks at the window | The window's page served to a headless browser with recorded summaries in place of the hub, and its captures read. Playwright is added as a development dependency | §5.7 |
| D28 | The scene's elements | **Owner:** made to serve in XR. A model with no visuals; a UI Toolkit panel for what is a table, which shows on the screen or in world space; world-space objects for what belongs in the scene | §5.5 |
| D29 | Scenes | Seven, under `Unity/Assets/Scenes/Link/Phase3` | §5.9 |
| D30 | Checkpoints | Two: after the *Routes* tab (M9) and after the *Notes* tab (M12). The agent stops at each | §7 |
| D31 | Cost | Measured and reported, with two budgets taken from what exists: no allocation on a stream's path in the client, and the hub delay of a MIDI message unchanged while routes run | §6, M13 |
| D32 | The pitched schemas | `pitchedTouch`, `pitchedCollision` and `pitchedPointer`: each is its plain schema with one more fixed field at the end, `pitch`, a note number that may have a fraction. Every earlier field keeps its place | §5.6 |
| D33 | Where the pitch is written (**open, §2.4**) | A component on the target object carries the pitch. Preferred: the three sources of Control Channels write it when their channel's schema has the field, as they write the fields of that section's Phase 6. That is a change to a channels package and needs a phase there. Until it exists, an operation of the bridge package follows a contact channel and writes the pitched one | §5.6 |
| D34 | The words of a description | Known keys are specified and anything else is shown as it is: `engine`, `engine.version`, `mode` (editor, play mode, build), `build` (development, release), `platform`, `os`, `device`, `xr`, `product`, `product.version`, `scene`, `host`, `client` | §5.2 |
| D35 | The rates | A client's own cap is 100 sets a second for each channel. The hub may ask an owner for less for a channel, and a route may write a destination less often. Neither limit is set by default. Begins and ends are never held back | §5.2, §5.4 |
| D36 | What the hub asks for | A demand: wanted or not, the fields that something reads, and the rate. It replaces a plain "wanted" flag, so that a `touch` channel of 38 floats mapped to a note sends the six or so that the mapping reads | §5.2 |
| D37 | The hub session | The word, so that it is not taken for a session of Live. One JSON file, `*.hubsession.json`, specified in `Channels.md`: hub channels, routes with their mappings, note outputs, and the switch and rate of each channel by its owner's and its own name. Each end of a route is saved with the schema it was made for | §5.4 |
| D38 | Where the scene's elements live | The model in `Sonosthesia.Link.Unity`. The panel and the objects in a new assembly of the same package, `Sonosthesia.Link.UI`, which adds no Sonosthesia dependency. Demo scripts stay with the scenes | §5.5 |

### 2.3 The questions and their answers

The first form of this plan asked fourteen questions with choices.
Kept here so that what was not chosen is not proposed again as new.

| # | Question | Answer | Not chosen |
| --- | --- | --- | --- |
| Q1 | The number | 3 (owner) | 6, with the proposed phases keeping 3 to 5 |
| Q2 | May a client read another's channel without a route | No: everything passes through a route | A subscription to a readable channel, as to a MIDI feed |
| Q3 | What a channel shared as both sends | Its own streams, not those the hub wrote | Everything, with cycles refused by the hub; or no "both" |
| Q4 | When a route acts | At once, as each frame arrives | A step of the hub's own |
| Q5 | The form of a mapping | Kinds: remap, curve, modulation (owner) | Only one source per field; a formula in text, which could come later as one more kind |
| Q6 | Values in a tail | Do not travel | A record for the freeing of a strand, with sets until then |
| Q7 | The pitch of a collision's note | Schemas that carry the pitch of the target (owner) | Only from a position; a directory of endpoints sent to the hub, with a table there |
| Q8 | Notes from the hub's MIDI inputs as a channel | Not in this phase | A decoder in the hub |
| Q9 | The window | Preact (the planner's choice, at the owner's word) | No framework; Svelte |
| Q10 | The scene's elements | World-space objects, and UI Toolkit where it makes sense, usable in XR (owner) | A canvas of `com.unity.ugui` |
| Q11 | May a scene change the hub | No (owner) | Commands on `hub/state` |
| Q12 | Notes at their time | Not built (owner) | An option of a note output |
| Q13 | Where routes live | The settings folder, and files saved and loaded as sessions (owner) | Routes sent by the scene |
| Q14 | Whose is the bridge package | Link's (owner) | Control Channels' |

### 2.4 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | May the phase start | It does not |
| O2 | **Who writes the pitch of a pitched channel (D33).** The schemas describe contacts, which are Control Channels', and the natural writer is the source that begins the stream: it alone can set a fixed field. That is a small phase of that section (a pitch component beside an endpoint, the three sources writing `pitch` when the schema has it, the three schemas registered there), to be planned and built first, as Sound and Control Channels each built a phase for Virtual Instrument. The alternative keeps Control Channels untouched: an operation in Link's bridge package follows a contact channel and writes a second, pitched one | Stages A to E need neither. At M10, if Control Channels has not built it, the bridge's operation is built, and the plan says which was used |
| O3 | D32 to D38, among them the names of the three schemas, the keys of a description and the word "hub session" | They are taken as written |

Virtual Instrument's Phase 1 is building a pitch component of its own
(`GesturePitch`, found from a stream's `source`). Whichever way O2
goes, one component should serve both sections in the end;
[Backlog](../Backlog.md) §8 has the note.

## 3. Rules

1. **Work only on** `Link/`, `Unity/Packages/com.sonosthesia.link`,
   the new `Unity/Packages/com.sonosthesia.link.channels`, this
   section's folders under `Unity/Assets` (`Scenes/Link`,
   `Editor/Link`, `Tests/Link`), `Docs/Link`, and the lines about this
   section in the two `AGENTS.md` files. `Unity/Packages/manifest.json`
   is edited only to list the new package's tests.
2. **No package of another section is changed.** The bridge uses the
   public interface of the channels core and of the interaction
   package. What is missing is written in [Backlog](../Backlog.md) §8; if
   the phase cannot go on without it, stop and tell the owner. If the
   owner answers O2 with a phase of Control Channels, that phase has
   its own plan and its own rules.
3. **The dependencies hold and are tested.** `com.sonosthesia.link`
   refers to `com.sonosthesia.midi` only, its new assembly included.
   `com.sonosthesia.link.channels` refers to `com.sonosthesia.link`,
   to `com.sonosthesia.channels` and, in an assembly of its own if
   the operation of O2 is built, to
   `com.sonosthesia.channels.interaction`. No channels or MIDI
   package refers to either.
4. **The specification comes first.** A frame is in `Protocol.md`
   with its fixture before either implementation sends it. A change
   that changes bytes changes the fixtures in the same commit.
5. **The first fixture of each kind is written by hand** from the
   specification, not produced by an implementation.
6. **A route is never on another message's path.** No lock that a
   MIDI message waits for is held while a mapping is worked out or a
   frame is written. Spike S3 measures it and M13 measures it again.
7. **Nothing is lost silently.** A stream refused, stolen, not
   admitted or dropped, and a set held back by a rate, are counted
   and shown, in the hub and in the client.
8. **No stuck stream and no stuck note.** A peer that leaves, a feed
   switched off, a gap in the sequence numbers, a route changed or
   removed, a session loaded, a port closed: each ends the streams it
   carried, and a note output sends the note-offs.
9. **The last value always arrives.** A rate limit holds a set back;
   it never drops the latest value of a field, and never a begin or
   an end.
10. **Nothing on a stream's path allocates in steady state** in the
    Unity client. In the hub, nothing on that path allocates per
    record once a route is bound.
11. **A scene cannot change the hub.** The client sends its hello,
    its description, its declarations and its streams, and what
    Phases 1 and 2 already send. Nothing in this phase adds a command
    to the hub.
12. **Tests need no person, no device and no second Editor.** The
    hub's tests use the Rust peer and scripted ports. The scenes'
    tests use `ScriptedHub`; two clients are two connections in one
    scene. Tests against the real hub are explicit, as in Phase 1.
13. **Look at every capture**: each scene's, and each tab's from the
    harness of D27, not only the test results.
14. **One Editor.** Never start a second one on `Unity/`. Virtual
    Instrument's Phase 1 may be using it: share it, and keep the
    project compiling at every step.
15. **Live.** An agent may open and close Live for the scenes of
    stage F. Set its buffer back afterwards.
16. **Git.** Work on `dev`. Commit or push only when asked.
17. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
18. **Stop at the checkpoints of M9 and M12** and wait for the owner.

## 4. Environment and starting point

On 2026-12-19:

| What | State |
| --- | --- |
| Machine | A Mac (Apple silicon, macOS 15). Rust through rustup, Node for the window, Unity 6000.7.0f1 (`~/.unity/bin/unity`), Ableton Live 11 Suite |
| Protocol | Version 0.1: three kinds of feed (events, time, state), 22 fixtures and the session fixtures. A receiver skips a kind of frame it does not know and ignores bytes after the fields it knows, so this phase can add without breaking |
| Hub | `link-protocol`, `link-hub-core` (ports, feeds, the router, the state store, the Live bridge as a peer inside the hub), `link-hub`, `link-hub-app`. On macOS it makes one pair of virtual ports, `Link Hub`. It plays a message sent to an output at once. Its settings are `hub.json` |
| The window | One page: peers, feeds, ports, monitor, commands, settings. TypeScript and Vite with no framework; `view.ts` is functions of a summary, tested with Vitest. It gets a summary ten times a second and never speaks the protocol |
| What a peer says of itself | A name, the name of its application, and whether it subscribes or publishes |
| What a peer knows of the others | Nothing but the publisher's number in the feed list. No frame tells a client who else is connected |
| Unity client | `com.sonosthesia.link`: events, time and state feeds, commands, `ScriptedHub` for tests. It refers to the MIDI core only. The scenes' views are world-space text and markers, in demo scripts |
| Control Channels | Phases 1 to 3 and 6 built. `pointer` has 14 floats, `collision` 32 and `touch` 38. None carries a pitch. A channel is written through a `ChannelWriter` with a time offset and read through `IChannelListener`; its schema's fields can be listed; a source writes a field only when its channel's schema has it. "Channels over a network" is an idea in its backlog with no design |
| MIDI | `MidiNoteEncoder` (plain and MPE) and the `note` schema are built, in C#. Scene `4 Pad To Synth` of Phase 1 maps a pad to notes **inside Unity** and sends MIDI through the hub; this phase moves that mapping into the hub |
| Sound | Its panels are UI Toolkit documents shown on the screen and in world space from the same controls (`com.sonosthesia.sound.ui`). This phase uses the same means and none of that package |
| Virtual Instrument | Phase 1 in progress: its `gesture` channel, its mapping asset and `GesturePitch` are being built in `com.sonosthesia.instrument`. Nothing here depends on it |
| Open checks of the owner | The window has not been judged by a person ([Backlog](../Backlog.md) §1, P1 M8), and the delays across a network are not measured (P1 M14). Both weigh on this phase: it adds three tabs to that window, and its second client may be on another machine |

## 5. Design fixed for this phase

This chapter is the design the phase builds. All of it is **Not
built**. When a milestone builds a part, that part moves to
[Design](../Design.md) with what was measured, and what the wire carries
moves to the specification (rule 4). Byte layouts here are a draft:
M2 fixes them.

### 5.1 Words

| Word | Meaning here |
| --- | --- |
| **Channel feed** | A feed of the new kind, which carries the streams of one control channel |
| **Owner** | The peer that declared a channel feed, or the hub |
| **Readable** | Said from outside the owner: the owner sends the channel's streams, and a route may read them |
| **Writable** | The owner takes streams that the hub sends, and writes them into its channel |
| **Demand** | What the hub asks of the owner of a readable channel: whether to send, which fields, how often |
| **Description** | What a peer says of itself beyond its name and kind: named values |
| **Route** | A rule of the hub: the streams of one channel feed, through a mapping, into another |
| **Mapping** | How each field of the destination is worked out from a source stream: one assignment for each |
| **Hub channel** | A channel feed the hub owns. It exists only in the hub |
| **Note output** | What plays the streams of a hub channel as MIDI or MPE on a port |
| **Hub session** | Everything the hub is set to do with channels: its hub channels, routes, note outputs, switches and rates. A file |
| **Target** | The object a contact is with: the pad, the touch volume, the body that carries the collision source. The `source` field of the three contact schemas names it |

### 5.2 The protocol, version 0.2

Added to [the protocol](../../../Link/Specs/Protocol.md):

- **Hello** gains a last field, the peer's kind: 0 other, 1 game
  engine, 2 workstation, 3 tool. A hello without it is of kind 0.
- **Describe** (`0x05`), from a peer, after its welcome and again
  whole whenever a value changes: a list of pairs, a key (`str8`) and
  a value (`str16`), 64 at most. The hub keeps the latest, shows it,
  and publishes it in `hub/state`. The specification lists the keys
  of D34 and what each holds; a key it does not list is carried and
  shown as it is. The Unity client fills its own: `engine` Unity,
  `engine.version`, `mode` (editor, play mode in the Editor, or
  build), `build` (development or release), `platform`, `os`,
  `device`, `xr` (the device XR runs on, or none), `product` and its
  version, the active `scene`, the `host`, and the `client` package's
  version. A scene adds pairs of its own on its connection. The Live
  bridge describes the Live it speaks for and which of the device and
  the Remote Script tells the tree; the mock and the probe say they
  are tools.
- **A fourth kind of feed, channel** (4). Its name is
  `channel/<owner>/<name>`; the owner's segment is the peer's name,
  or `hub`.
- **Declare** of a channel feed carries, after the name: the access
  (readable, writable or both), the most streams it holds, the
  schema's name, and each field with its name, its type (the six of
  Control Channels) and its mode (fixed, changing, final). The hub
  keeps it. A channel whose schema changes is removed and declared
  again.
- **Demand** (`0x71`), from the hub to the owner of a readable
  channel, with the feed's id in the header:

| Type | Field |
| --- | --- |
| `u8` | 0 not wanted, 1 wanted |
| `u8` | The most frames of sets a second, 1 to 100 |
| `u8` | Number of bytes of the mask that follows |
| bytes | One bit per field of the schema, by its index: the fields to send |

- **Streams** (`0x70`), in either direction, with the feed's id in
  the header:

| Type | Field |
| --- | --- |
| `i64` | Base time, on the hub clock |
| then, per record: `u8` | 1 begin, 2 set, 3 end |
| `u32` | The stream's number, chosen by the sender, from 1, not reused on that feed while the connection lasts |
| `u32` | Offset from the base time, in microseconds |
| for an end: `u8` | The reason, one of the seven of Control Channels |
| `u8` | Number of fields |
| per field | A `u8` index, then the field's floats, each an `f32` |

- **What an owner sends.** Nothing until a demand says wanted. Then,
  of the fields the demand names: at a begin the fixed and the
  changing ones; in a set those whose value changed since it last
  sent them; at an end the final ones. Every record names its fields,
  so a record written under one demand is read rightly after the
  next.
- **How often.** A begin or an end goes in the frame of the step it
  happened in, each step of the owner's channel hub being at most one
  frame for a channel. Sets go at most 100 times a second for a
  channel, and no more often than the demand says: between two
  sendings the latest value of each field is kept, and goes when the
  interval has passed. Sets that wait for a stream go before its end.
- **When a demand changes.** Newly wanted, with streams in flight:
  the owner begins each at the present time. A field newly asked for:
  the owner sends it for each stream in flight with the next sets,
  fixed fields included.
- **From the hub to an owner** the records are what its routes wrote,
  with the fields their mappings write. The owner numbers nothing: it
  maps the hub's numbers to streams of its own.
- A gap in a channel feed's sequence numbers, the feed switched off,
  or the owner leaving ends every stream of that feed at the
  receiver, with the reason *source lost*.
- A subscribe to a channel feed binds nothing in version 0.2 (D4).
- **`hub/state`**, a state feed the hub publishes (§5.5). It adds no
  frame, and it takes no command.

Fixtures: hello with a kind; a description; a declare of a channel; a
feed list with a channel; a demand; streams with a begin, with sets,
with an end, and with all three; and the files of §5.4 and §5.6.

Spike S2 measures what this costs at the cap, for 10 and for 100
streams of `touch`: the comparing that "only what changed" needs, the
bytes, and the hub's time.

### 5.3 The Unity side

```mermaid
flowchart TB
    subgraph LK["com.sonosthesia.link (refers to the MIDI core only)"]
        FR["LinkFrames:<br/>describe, declare,<br/>demand, streams"]
        CFD["LinkChannelFeed:<br/>description as plain data,<br/>records out, a ring of records in"]
        DIR["LinkHubDirectory:<br/>hub, peers, channels, routes<br/>from hub/state"]
        UI["Sonosthesia.Link.UI:<br/>the panel, the objects"]
        DIR --> UI
    end
    subgraph LC["com.sonosthesia.link.channels (the bridge)"]
        SH["LinkChannelShares:<br/>a row per shared channel"]
        PUB["out: a listener of the channel"]
        REC["in: a writer of the channel"]
        SH --> PUB
        SH --> REC
    end
    CH["com.sonosthesia.channels<br/>(not changed)"]
    LC --> LK
    LC --> CH
```

- **In the client's core**, a channel feed knows nothing of Control
  Channels: a description is names, types and modes; a record is a
  number, a time and spans of floats. Streams frames are decoded on
  the receiving thread into a ring made at set-up, as events are. A
  demand is kept and read by whoever sends.
- **Out.** The bridge listens to the channel (`IChannelListener`). At
  each begin and end it writes a record with the event's time on the
  hub clock. At `OnStepped` it compares the demanded fields of each
  stream with what it last sent, writes the sets that are due, and
  sends the step's frame. Admission has then been decided by the
  channel, so a stream that was refused never travels. A channel
  that is not wanted costs one test a step.
- **In.** The bridge drains the ring in `Update`, before the channel
  hub steps, and writes through a `ChannelWriter`: a begin with the
  offset of its time within the frame (0 when the time is more than
  a second old, as the MIDI section's note source does), sets, and an
  end with its reason. The channel admits these begins by its own
  rules; one it refuses is counted, and the records that follow for
  it are dropped.
- **Both.** The bridge knows which streams its own writer began and
  leaves them out of what it sends (D5).
- **Itself.** `LinkConnection` sends the client's description after
  each welcome and when the scene, the mode or a pair of the scene's
  own changes.
- **Problems, not exceptions.** A channel name that does not resolve,
  a name already shared by another peer, a hub of version 0.1: each
  is a problem on the component, as in Control Channels.
- **When the connection is lost**, the streams the hub wrote end with
  *source lost*. After the next welcome the description is sent and
  the channels are declared again, and the streams in flight begin
  again when demanded.

### 5.4 Routes, mappings and hub sessions

```mermaid
sequenceDiagram
    participant A as Owner of the source
    participant R as Hub: the source's reading thread
    participant M as Route
    participant B as Owner of the destination
    A->>R: streams frame (the fields demanded)
    R->>M: each record, with its time
    Note over M: begin: admit, take a place, number a new stream,<br/>work out the fixed and changing fields<br/>set: work out the fields whose sources changed<br/>end: the final fields, the same reason
    M->>B: one streams frame for the destination, queued at once,<br/>or its sets held to the route's rate
```

A **route** has a name, a switch, a source and a destination, each an
owner and a channel name, a mapping, an admission rule, a limit on its
streams and a limit on its sets each second.

- An end's owner may be `*`: every peer that shares a channel of that
  name. With `*` at both ends each stream goes back to its own
  client.
- A route is **bound** while both ends exist, the source is readable,
  the destination writable, and the mapping fits both schemas.
  Otherwise it shows an error that says why. An assignment whose
  source does not resolve is an error on that assignment; the others
  work.
- The fields a route's mapping reads are what the hub demands of the
  source's owner, with those of the other routes that read the
  channel, and every field while the window watches it.
- Several routes may write one channel. Each destination stream gets
  a number of the hub's.
- A mapping changed while streams pass applies to the next sets.
  Fixed fields keep what they had. A route whose ends change ends its
  streams with *reset*.
- Loops: a client's channel never sends back what the hub wrote (D5).
  A cycle through hub channels is found when a route is made, and
  refused.
- **Rates.** A route with a limit keeps the latest value of each
  field it has not yet written and writes it when the interval has
  passed, from a timer of the hub's. Begins and ends pass at once,
  the waiting sets of their stream before them.

A **mapping** is one assignment for each destination field or
component it writes. An assignment is of one kind:

| Kind | Sources | Does |
| --- | --- | --- |
| **Constant** | None | Gives a value |
| **Copy** | One | The source as it is. A destination field with no assignment is a copy of the source field of the same name and type, when there is one, as an operation of Control Channels does; otherwise it keeps its default |
| **Remap** | One | A range of the source onto a range of the destination, in a straight line, clamped or not |
| **Curve** | One | The same through a curve over the source's range: a power, a smooth step, steps, or up to eight points joined by lines |
| **Modulation** | Two to four | A base, itself a remap or a curve of one source, changed by up to three modulators. Each modulator is a remap or a curve of another source, with an amount, and multiplies the base, adds to it, or takes the larger or the smaller of the two. The result is clamped to the destination's range |

- A **source** is an input field, one component of it (`position.x`),
  or `age`, the seconds since the stream began.
- Every kind may end with a **step**: 1 for a semitone, or a scale (a
  root and the degrees allowed) for a pitch.
- Every kind says **when**: at the begin and held, or all through the
  stream. A fixed destination field is always worked out at the
  begin, a final one at the end.
- Examples: a velocity as a curve of `momentum` multiplied by
  `incidence` is a modulation; a bend as `position.x` less
  `startPosition.x` is a modulation that adds; a pressure from
  `depth` is a remap.
- The file names each assignment's kind. A reader that meets a kind
  it does not know reports the assignment as an error and works the
  others, so a kind can be added later.

A **hub session** is one JSON file (D37): the hub channels, the
routes with their mappings, the note outputs, and the switch and rate
of each channel, by names and never by numbers of a connection.

- **The present session** is kept in the hub's settings folder, beside
  `hub.json`, at each change, and read at the next start.
- **Save and load.** The window saves the present session to a file
  the user names, and loads one in its place; the headless hub takes
  one with `--hub-session <file>`. Loading ends the streams and the
  notes of what it replaces (rule 8).
- **Loading does what it can.** Nothing a file holds is dropped
  because it cannot be bound now. Each route and each output is then
  bound, or carries one or more errors, and each error says what and
  why:

| Error | Shown as |
| --- | --- |
| No peer of the name is connected | Missing client, with the name |
| The peer is there and shares no such channel | Missing channel |
| The channel is not readable, or not writable | Wrong access |
| A field the mapping reads or writes is gone, or of another type or mode | Incompatible channel, with the fields. The assignments that still fit work |
| A hub channel a route or an output names is not in the session | Missing hub channel |
| An output's port does not exist and cannot be made | Missing port |
| A kind of assignment the hub does not know | Unknown kind |

- Each end of a route is saved with the schema it was made for, so
  that an incompatible channel is told field by field, and a route
  whose client is absent can still be read and edited.
- An error clears by itself when its cause does: a client that
  connects later binds its routes.
- After a load the window lists what was bound and what was not.

The mapping, the route and the session are specified in
`Link/Specs/Channels.md` with fixtures: a mapping, the records in and
the records out; a session, the peers present, and the errors it must
show. The engine is a crate of its own with no input or output
(`link-channels`, in `Link/Hub/channels`): descriptions, the streams
in flight of a feed, mappings, sessions and their binding, the note
encoder. It is tested on the fixtures alone, as `link-protocol` is.

### 5.5 The hub seen from a scene

The hub publishes `hub/state`, an ordinary state feed, so the client's
mirror reads it with no new code on the wire. It takes no command: a
scene reads it and changes nothing (D9).

| Path | Holds |
| --- | --- |
| `hub/name`, `hub/id`, `hub/version`, `hub/address`, `hub/session` | The hub, and the name of its hub session |
| `ports/in/<port>/open`, `ports/out/<port>/open` | Its MIDI ports |
| `peers/<id>/name`, `application`, `kind`, `address`, `since` | Each peer, the Live bridge included |
| `peers/<id>/about/<key>` | Its description, a node for each pair |
| `peers/<id>/channels/<name>/access`, `schema`, `on`, `wanted`, `rate`, `streams` | Each peer's channels |
| `channels/<name>/…` | The hub's own channels |
| `routes/<name>/on`, `from`, `to`, `bound`, `errors`, `streams` | Each route |
| `notes/<name>/port`, `mode`, `bound`, `sounding` | Each note output |

Counts that move with every stream (`streams`, `sounding`) are told at
most four times a second. A client knows its own number from the
welcome, so a scene marks itself in the list.

In Unity, three layers, so that the same facts serve a desktop scene
and a headset:

- **The model, `LinkHubDirectory`** (`Sonosthesia.Link.Unity`): it
  subscribes to `hub/state` and gives the hub, the peers with their
  descriptions, their channels, the routes and the note outputs as
  lists that are kept, with an event when one changes. No visuals;
  tested against `ScriptedHub`.
- **The panel, `LinkHubPanel`** (`Sonosthesia.Link.UI`): a UI Toolkit
  document for what is a table. The hub and the delays the client
  measures; a row for each peer with its kind, what it runs on and
  whether it is an editor or a build; its channels with their access;
  the routes with their ends and their errors. One document and one
  style sheet shown on the screen or on a panel in world space, as
  the Sound section's panels are. It is read-only, so it needs no
  pointer; text sizes are chosen for a panel at arm's length. It is
  refreshed when the directory changes, not every frame.
- **The objects, `LinkPeerObjects`** (`Sonosthesia.Link.UI`): for what
  belongs in the scene. One pooled object for each peer, from a
  prefab the scene gives: a marker coloured by kind with a label,
  this client marked, smaller markers for its channels, and a line
  for each bound route between the peers it joins. They are plain
  game objects in world space, laid out by a small component (a row
  or an arc), and a scene may give its own prefab.

### 5.6 Notes, and contacts that carry a pitch

```mermaid
flowchart LR
    T[("pitchedTouch<br/>of a client")] -- "route: default mapping" --> N[("hub channel<br/>schema note")]
    C[("pitchedCollision<br/>of a client")] -- "route: default mapping" --> N
    P2[("pitchedPointer<br/>of a client")] -- "route: default mapping" --> N
    N --> E["note output:<br/>encoder, plain or MPE"]
    E --> P["MIDI output port"]
    P --> S["a synth, or a track of Live"]
```

**The schemas that travel** are listed in `Link/Specs/Channels.md`
with their fields, types, modes and units, so that a client for
another engine can share the same channels: `pointer`, `collision`,
`touch` and `note` as they are built, and three more.

| Schema | Is | Adds |
| --- | --- | --- |
| `pitchedPointer` | `pointer` | `pitch`, fixed, last |
| `pitchedCollision` | `collision` | `pitch`, fixed, last |
| `pitchedTouch` | `touch` | `pitch`, fixed, last |

- `pitch` is a note number and may have a fraction. It is the pitch
  of the **target**: the pad, the touch volume, or the body that
  carries the collision source, which the stream's `source` names. A
  keyboard is then a row of targets, each with its pitch, and a
  contact anywhere plays the note of what it met.
- A component on the target carries the pitch. A stream whose target
  has none takes a default set on what writes the field.
- **Who writes it is O2.** Preferred: the sources of Control
  Channels, which already write a field only when the channel's
  schema has it. Otherwise, in the bridge package, an operation that
  follows a `pointer`, `collision` or `touch` channel and writes a
  channel of the pitched schema: every field copied, and `pitch`
  found at the begin from the stream's `source` through the endpoint
  registry. Either way the scene declares a channel of the pitched
  schema and shares it.
- A channel of a plain schema is still mapped: its pitch is then an
  assignment, a remap of a position onto a range of keys with a
  scale.

**A hub channel** is declared in the hub session with a name and a
schema. The hub knows the schemas of `Channels.md` by name; another is
written out field by field.

**A note output** names a hub channel and a port, and holds: plain or
MPE; for MPE the zone, the number of members and the bend range (48
by default, sent to the members when it is not); for plain the MIDI
channel and whether pressure is polyphonic; the controller for slide
(74); the velocity and the release velocity used when the channel has
none; a least length for a note, 0 by default, for strikes that part
within a step.

- **The encoder** does what the MIDI section's does, and is held to
  it by fixtures of note streams and the bytes they give: the key is
  the pitch at the begin, rounded, and what is left is bend; each
  note takes the member channel with the fewest notes; bend, slide
  and pressure go before the note-on in MPE; only changes are sent;
  more notes than members share a channel, and it is counted.
- **The port** is any output the hub can open. A name that is no
  port of the machine makes a virtual port of that name on macOS
  (spike S4 checks that Live lists it without a restart); elsewhere
  the output shows a missing port until one of that name appears.
- **Panic and test.** Each output has a switch, a button that ends
  every note, and a button that plays a test note.
- **Time.** A message goes to the port when its record arrives (D23).
  M13 measures how the note-ons of strikes that reach the hub in one
  frame fall against the spacing of their physics steps, for the
  record.

The default mappings, as tendencies; the numbers are set at
checkpoint 2:

| `note` field | From `touch` | From `collision` | From `pointer` |
| --- | --- | --- | --- |
| `pitch` | Pitched: a copy. Plain: `startPosition.x` across the volume, over a range of keys, on a scale | Pitched: a copy. Plain: `point.x` over a range, on a scale | Pitched: a copy. Plain: `startPosition.x` across the pad |
| `velocity` | A curve of `approachSpeed`, multiplied by `incidence` | A curve of `momentum`, multiplied by `incidence` | A constant, or a curve of `pressure` at the begin |
| `pressure` | `depth` | `force` | `pressure` |
| `slide` | `position.z` across the volume | `slideSpeed` | `position.y` |
| `bend` | `position.x` less `startPosition.x`, in semitones | `twist`, a quarter turn to the bend range | `position.x` less `startPosition.x` |
| `releaseVelocity` | `partSpeed` | `partSpeed` | A constant |

### 5.7 The window

Preact with TypeScript, built by Vite as today (D26). The tabs of this
phase are editors: a form whose shape follows the kind of an
assignment, a curve that is drawn and dragged, a session with its
list of errors, tables that keep their selection while values move
ten times a second. Today's window writes its tables again at each
summary, which no text field survives. With Preact a live view is
still a function of a summary that a test renders to text, an editor
keeps its own state and sends a command when a value is set, and the
present page becomes the first tab.

| Tab | Shows | Does |
| --- | --- | --- |
| **Hub** | What the window shows today: peers and their delays, feeds, ports, monitor, commands, settings. A peer gains its kind and, opened, its description | As today |
| **Channels** | A group for each peer, and one for the hub: each channel with its access (R, W, RW), its schema and fields, the demand on it (wanted, the fields, the rate), its streams in flight, begun, ended, refused, dropped and held back. A channel that is selected is watched: its live streams with their values, as bars | Switch a channel on or off; set its rate; watch one; make a hub channel |
| **Routes** | The routes as rows: source, destination, bound or its errors, streams, the delay. A route that is selected opens its editor: the two schemas side by side, an assignment for each destination field with its kind and that kind's form, a curve that is drawn and dragged, and beside each field its present value from the latest stream. A route whose client is absent is edited against the schemas it was saved with | Make, copy, rename, switch and remove a route; edit its mapping, admission and limits |
| **Notes** | A card for each note output: its port and mode, the notes sounding on a keyboard strip with their bend and pressure, the routes that feed it, the delay from a contact to its bytes | Make an output; choose its port (those that exist, or a new name); set its mode; start a route from a contact channel with the default mapping for its schema; panic; test note |

Above the tabs, on every one: the hub session's name, *New*, *Open*,
*Save* and *Save as*, and a count of errors that opens their list,
each with the route or output it belongs to.

The core gains commands for each act, and its summary gains the
peers' descriptions, the channels with their demand, the routes and
outputs with their errors, and the rows of the one channel that is
watched. Watching a channel demands every field of it.

**How an agent sees it (D27).** The page is served by Vite to a
headless browser with a stand-in for Tauri that plays summaries
recorded from the real hub and records the commands sent. Each tab is
captured in a few states, the captures are read, and the component
tests assert the same states as text.

### 5.8 Tests and tools

| Where | What |
| --- | --- |
| `link-protocol` | The new fixtures, decoded and encoded |
| `link-channels` | Each kind of mapping against fixtures of records in and out; admission and limits; a rate that holds sets and always gives the last value; a session bound against peers that are there, absent or changed, with the errors it must show; the encoder against the note fixtures, plain and MPE; no allocation per record once bound |
| `link-hub-core` | Two Rust peers and a route between them; a loop back to one; a demand told when a route binds, narrowed to the mapping's fields, widened by a watch, and untold; a peer that sends above its rate; a peer that leaves with streams in flight; a route changed while streams pass; a cycle refused; a note output on a scripted port, its note-offs at every end of rule 8; descriptions and `hub/state` as peers come and go; `hub/state` refusing a command; a session saved, loaded, and loaded with a client missing that then connects |
| The window | Each tab's components rendered from recorded summaries; the form of each kind of assignment; the errors of a loaded session; the commands each control sends |
| Unity, Edit Mode | The fixtures; a channel feed against `ScriptedHub`; the bridge out and in on a manual clock; the demand's fields and rate obeyed at 60, 90 and 144 steps a second; both, with no echo; the description; allocation; the dependencies of rule 3; the directory; the panel's text and the objects' count from a directory |
| Unity, scenes | Each scene stepped with `ScriptedHub` and scripted contacts |
| Unity, explicit | Each scene's path against the real hub, started by the test on this machine only |

**`link-probe`** (`Link/Hub/probe`): a peer for demos and
measurements. It describes itself, shares channels from a script
(strokes on a `touch` channel, strikes on a `collision` channel, with
or without a pitch), prints or records what it is sent and the
demands it gets, and measures the delay of a loop. `ScriptedHub`
gains channel feeds, demands and routes given as functions, enough
for the scenes' tests; it does not hold the mapping engine.

### 5.9 Scenes

Under `Unity/Assets/Scenes/Link/Phase3`, made by one builder (menu
*Sonosthesia > Link > Phase 3 > Create All*). None exists. Each plays
by itself when opened, with scripted contacts, and says on its
caption which hub session to load; the sessions are files beside the
scenes.

| Scene | Shows |
| --- | --- |
| `1 Hub Directory` | The hub and everything connected to it, both ways: the panel in world space, and an object for each peer with its channels and the routes between them. Start the mock, Live or the probe beside it to see a workstation or a tool appear |
| `2 Shared Channels` | A pointer pad and a touch volume shared as readable, and a channel shared as writable that a stream pool draws. With a route of the same schema from the pad back to it, each stroke comes back beside itself, with its age. Its overlay shows the demand: nothing is sent until the route is on |
| `3 Loopback Mapping` | Balls fall on a floor: a `collision` channel goes to the hub, a route maps it to a channel of another schema (a colour, a level, a size) of the same scene, and a pool draws it. Its session has a remap, a curve and a modulation; editing them in the window changes the picture |
| `4 Two Clients` | Two connections in one scene, `Left` and `Right`, each with its own channel hub: each one's pad is routed to the other's guests. A build of the scene can join as a third. Loading its session with only one of them shows the other as a missing client |
| `5 Touch To MPE` | A keyboard of touch volumes, each with its pitch, played by scripted fingers and the mouse; beside it a row of pads read by the pointer. The scene has no MIDI component: the hub maps to notes and plays MPE on its port, and the scene shows what the hub says is sounding |
| `6 Strikes To Notes` | Strikers on a row of bars, each bar with its pitch: collisions become notes of the bar that was hit, with the momentum as velocity |
| `7 Channel Latency` | The delays: a stream's age when it returns through a route, at arrival and at application, and the hub's own figures for a contact to its bytes |

### 5.10 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Can a package outside Control Channels send and write a channel through the public interface alone: every begin and end with its time, the values of a step, the schema's fields, a writer with offsets, with no allocation? And can an operation outside it follow a contact channel and write a pitched one, with the pitch from the target's endpoint? | Write what is missing in [Backlog](../Backlog.md) §8 and tell the owner before stage C |
| S2 | What does a step cost for 10 and for 100 streams of `touch` at the cap of 100 a second, with every field demanded and with six: comparing against what was sent, the bytes, the client's time, the hub's? | Say what it costs; lower the default rate if the numbers call for it |
| S3 | Does a route worked out on a reading thread, and the timer of a rate limit, move the hub delay of a MIDI message, as spike S4 of Phase 1 asked of summaries? What does one record cost through a mapping of six fields? | Give routes a lock and a thread of their own |
| S4 | On macOS, can the hub make a further virtual port by name while it runs, and does Live list it without a restart? | A note output uses existing ports and the one pair `Link Hub` |
| S5 | Does one UI Toolkit document, made by the builder, show the directory on the screen and on a panel in world space, readable in a capture from a metre, and refreshed without allocating while nothing changes? | Keep the panel on the screen and give the world-space objects the rest; say what a headset would need |
| S6 | Does the capture harness of D27 show a tab as the Tauri window does, and does one editor in Preact (an assignment that changes kind, with its curve) hold its state while summaries arrive? | Keep to component tests; say what cannot be seen without a person |

## 6. Milestones

Outlined. Each is detailed at M0.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Read the documents and the code this phase calls. Take the baseline: the Rust tests, the window's, the Unity tests of Link, the delays of [Design](../Design.md) §7.1 on this machine. See what the owner said of O2 and O3, correct this plan and detail the milestones |
| M1 | A | The six spikes of §5.10, each with its result written in [Design](../Design.md) |
| M2 | B | The specification: `Protocol.md` at version 0.2 and `Link/Specs/Channels.md`, with their fixtures written by hand |
| M3 | C | `link-protocol` on the fixtures. In the hub: a peer's kind and description; channel feeds, declare, demand with its fields and rate, streams in and out; `hub/state`, read-only; the summary. `link-probe`, and the test pattern's touch |
| M4 | C | The Unity client: the frames, the description, `LinkChannelFeed`, `ScriptedHub`. The bridge package with `LinkChannelShares`, its tests and its allocation tests. Hand-over note |
| M5 | C | `LinkHubDirectory`, the panel and the objects. Scenes `1 Hub Directory` and `2 Shared Channels`, their tests, [Demos](../Demos.md) |
| M6 | D | The window in tabs, on Preact, the *Hub* tab as it was with descriptions. The *Channels* tab. The capture harness |
| M7 | E | `link-channels`: the kinds of mapping on their fixtures. Routes in the core: binding and its errors, admission, limits, rates, loops refused. The hub session: kept, saved, loaded as far as it can be |
| M8 | E | The *Routes* tab and its editor; the session's controls and its list of errors |
| M9 | E | Scenes `3 Loopback Mapping` and `4 Two Clients` with their sessions, their tests, [Demos](../Demos.md). **Checkpoint 1: stop** |
| M10 | F | Hub channels, the encoder on its fixtures, the note output, virtual ports by name. The pitched schemas in `Channels.md`, and their pitch as O2 was answered, or by the bridge's operation. The default mappings |
| M11 | F | The *Notes* tab |
| M12 | F | Scenes `5 Touch To MPE` and `6 Strikes To Notes` with their sessions, their tests, [Demos](../Demos.md); played into an instrument of Live through the hub's port. **Checkpoint 2: stop** |
| M13 | G | The measurements, with scene `7 Channel Latency` and `link-probe`: a route's delay, a loop's, a contact to its bytes, the spread of note-ons within a frame, the hub delay of MIDI while routes run, the bytes a second with and without a narrowed demand, the rate before the first drop, allocation. In [Design](../Design.md) |
| M14 | G | The eleven scenes of Phases 1 and 2 against a hub of version 0.2, with the mock and with Live. The mock and the Live bridge say their kind and describe themselves |
| M15 | G | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, the two `AGENTS.md` files given the package, the folders and the test counts, and what this phase found for Control Channels, MIDI and Virtual Instrument written in [Backlog](../Backlog.md) §8 |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start (O1). Say who writes the pitch of a pitched channel (O2): a phase of Control Channels first, or an operation in Link's bridge. Confirm or change D32 to D38 (O3) |
| M2 | Read the new chapters of `Protocol.md`, and `Channels.md`: is this what was meant by sharing a channel; are the keys of a description the ones wanted; is the hub session file one you would edit by hand |
| M5 | Open `1 Hub Directory` with the hub, Live and a second client running: is everything that is connected there, with enough said of each; do the panel and the objects read as they should for a headset |
| M9 | **Checkpoint 1.** Make a route in the window between two channels of `3 Loopback Mapping`, and change its mapping while balls fall: are a remap, a curve and a modulation enough and clear; save the session, close a client, load it: are the errors the right ones; is the delay acceptable. Say what to change before the notes are built on it |
| M12 | **Checkpoint 2.** Play `5 Touch To MPE` and `6 Strikes To Notes` into a synth that understands MPE, and into an instrument of Live: does a touch feel like a key, does each target play its pitch, are the default mappings a good start, is choosing the port simple |
| M13 | Read the delays and the spread of note-ons: is a contact to its note fast and even enough to play |
| M15 | Judge the phase: is the hub the right place for mappings, against the scene (Control Channels' operations, Virtual Instrument's gesture map) |

## 8. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the
  work goes on after a hand-over note; it does not wait for an answer
  unless a rule says to ask.
- A hand-over note is written in §9 at M4, at each checkpoint and at
  the close: what exists, how to use it, what differs from this plan
  and why.
- At a checkpoint, write in §9 what the owner is asked to open and
  try, with the commands that start the hub, the hub session to
  load and the scene's path, and what the measurements already say.
- Each spike's result is written in [Design](../Design.md), whether it
  helped or not.
- When this plan is wrong, correct it, and say so in the log.

## 9. Implementation log

### 9.0 Summary

Built on 2026-12-19 (M0 to M15). M0 to M9 were committed at the
owner's request (`4dc1898`), with checkpoint 1 passed; the rest is not
committed.

- **Done when** (§1):
  1. Met at M3 and M4: `LinkChannelShares` shares a channel by name,
     readable, writable or both, and the hub lists it under its owner.
  2. Met at M3 and M4: kinds and descriptions; a scene adds to its own.
  3. Met at M3 and M4: demand, fields, changes only, at most 100 a
     second (Protocol §16).
  4. Met at M2, with M10's note fixtures: protocol 0.2 and
     `Channels.md`, their fixtures passed by Rust and C#.
  5. Met at M6: the *Channels* tab.
  6. Met at M5: `hub/state`, the panel and the objects
     (`Sonosthesia.Link.UI`), read only.
  7. Met at M7 and M8: routes and their mappings in the *Routes* tab,
     edited while streams pass. The owner found the editor functional
     and will refine it later (Backlog).
  8. Met at M7 and M8: hub sessions kept, saved and loaded, each thing
     that cannot bind shown with its reason.
  9. Met at M10 to M12, **not heard**: notes, plain or MPE, on a port
     the hub opens or makes, chosen in the *Notes* tab, each with the
     pitch of its target. The bytes were checked on a scripted port
     and a virtual one; no instrument has played them (checkpoint 2,
     Backlog §1).
  10. Met: the client and the bridge allocate nothing on a stream's
      path (M4); routes do not move the hub delay of MIDI (S3, M7 and
      M13); the note encoder allocates nothing (M13).
  11. Met at M13: a loop 0.19 ms in the hub, a contact to its bytes
      0.10 ms, a stroke back to a scene 0.33 ms at arrival and one
      frame later applied (Design §24.10).
  12. Met: seven scenes built and tested. The eleven earlier scenes
      pass against the 0.2 hub with the scripted hub and the mock.
      Against Live, scene 1 passed; scene 4's commands passed and its
      loop did not, for a setting of Live's (§9.16, Backlog §1).
  13. Half met: the owner tried the window at checkpoint 1 (routes and
      mappings: functional; the discovery fix of §9.10 came from it).
      Checkpoint 2 was not held, at the owner's request.
- **Code**: protocol 0.2 (`Link/Specs/Protocol.md` §16, `Channels.md`)
  and its fixtures; `link-channels` (schemas, the stream table,
  mappings, routes, sessions, the note encoder and the default
  mappings); channels, routes, hub channels and note outputs in
  `link-hub-core`; `link-probe`; the window in tabs on Preact (*Hub*,
  *Channels*, *Routes*, *Notes*); in Unity, channel feeds in
  `com.sonosthesia.link`, `Sonosthesia.Link.UI`, and the bridge package
  `com.sonosthesia.link.channels` with its assembly
  `Sonosthesia.Link.Channels.Interaction` (the pitched schemas,
  `LinkPitch`, `LinkPitchOperation`); seven scenes in
  `Unity/Assets/Scenes/Link/Phase3`, each with its hub session.
- **Tests at the close**: `cargo test --workspace` 131 passed and 9
  ignored in the last run; two earlier full runs each failed one
  timing test, never the same, that passed alone (§9.15, Backlog); the window's `npm test` 49 passed and its
  capture's checks passed at M11; `Sonosthesia.Link.Tests.EditMode`
  133 passed and 1 skipped, `Sonosthesia.Link.Channels.Tests.EditMode`
  26 passed, `Sonosthesia.Link.SceneTests` 48 passed, in the running
  Editor.
- **Defaults taken and not confirmed**: D32 to D38 as written (O3); the
  bridge's operation writes the pitch (O2 unanswered); the default
  mappings of contacts to notes (`defaults.rs`); scene 6's least
  length of 80 ms.

**Hand-over note.** The state of the machine at the close: no hub,
mock or Live left running by this phase's agent; the Editor that was
shared (not started by the agent) open on an empty scene. Live's
buffer was not changed (64 samples). Next (Backlog §3): the checks of
checkpoint 2, then Phase 4, sound analysis, which has no plan.

### 9.1 M0: the baseline (2026-12-19)

- **O1** answered: the owner asked for the plan to be implemented.
  **O2** is open; nothing before M10 needs it. **O3**: D32 to D38 are
  taken as written.
- **Baseline**, before any change, on the Mac, with the Editor open
  (shared, rule 14): `cargo test --workspace` 83 passed and 1 ignored
  (`s4_summaries`); on the first run
  `time_pairs_become_segments_on_the_hub_clock` (`live_bridge.rs`)
  failed with 2 late pairs while the workspace was still compiling,
  and passed on the rerun: a timing flake of Phase 2, not of this
  phase. The window's Vitest 10 passed. Unity, through the running
  Editor: `Sonosthesia.Link.Tests.EditMode` 93 passed,
  `Sonosthesia.Link.SceneTests` 24 passed. The delays of Design §7.1
  were not measured again here: M13 measures them with and without
  routes on the same build.
- **The spikes are moved to where their code exists** (plan corrected,
  §8): S1 is answered by reading the public interface of the channels
  core and checked by the bridge's tests at M4; S2 is measured on the
  bridge at M4; S3 on the hub's routes at M7; S4 at M10, where note
  outputs need it; S5 at M5; S6 at M6. Writing spike code that the
  milestones would write again cost more than it bought.
- **Order of the Rust work**: the pure engine of §5.4 (`link-channels`:
  schemas, the stream table, mappings, routes, session binding) was
  written with M3 rather than at M7, so that the hub core is built once
  around it. M7 still integrates and measures routes.

### 9.2 M2: the specification (2026-12-19)

- `Link/Specs/Protocol.md` is at **0.2**: hello's kind, describe
  (`0x05`), withdraw (`0x25`, **added**: a scene that stops sharing a
  channel needs to take its feed away, and 0.1 had no frame for it),
  the channel feed (kind 4) with its description in declare, demand
  (`0x71`) and streams (`0x70`), in a new chapter §16 (chapters 1 to 15
  keep their numbers, which code cites). A declaration refused for a
  reason other than a taken name is answered with an entry of id 0 and
  the flag Removed.
- **Changed from the draft of §5.2**: each field of a streams record
  carries the number of its floats after its index (one byte), so a
  record is read and skipped without the schema (Protocol §15 point 7
  keeps the question). A demand's sequence number is 0 and not
  counted, as feed switched.
- `Link/Specs/Channels.md`: the schemas that travel, the keys of a
  description, the tree of `hub/state`, mappings, routes, hub sessions
  and their errors (one code added: `invalid`, an assignment that
  cannot be read). The note output and the pitched schemas (§8 there)
  are written at M10.
- Fixtures written by hand: `hello-kind`, `describe`,
  `declare-channel`, `feed-list-channel`, `withdraw`, `demand` and
  four `streams-*` (32 frames in all, 0.1's unchanged); three mapping
  fixtures and one hub session fixture.
- **A reader of 0.1** given a feed list with a channel feed: the Rust
  reader takes kind 4 as a number it does not match; the C# client of
  0.1 keeps the entry and binds no sink to it, since a sink binds a
  feed of its own kind only. Checked by test at M3 and M4.

### 9.3 M3: the protocol and the hub (2026-12-19)

- `link-protocol` reads and writes the 32 fixtures; streams records
  have a reader and a writer that work in place (`StreamsReader`,
  `StreamsWriter`).
- `link-channels` (`Link/Hub/channels`) passes its fixtures: the three
  mappings, the partial session, curves, and a rate that holds sets
  and always gives the last value (4 tests).
- The hub (`link-hub-core`, new modules `channels.rs` and
  `hub_state.rs`): a peer's kind and description; channel feeds
  declared, refused, withdrawn; demand; streams in; routes, their
  binding and errors, admission, limits, rates; loss ending streams;
  hub sessions kept, saved, loaded; `hub/state`; the summary; the
  test pattern's touch channel. Design §24 says how, and why channels
  have a lock of their own. `tests/channels.rs`, 10 tests, with two
  Rust peers. Routes and sessions are there for M7, which tests and
  measures them further.
- **Two tests of Phase 1 changed**, as the hub now publishes
  `hub/state` from its start: `a_peer_declares_an_events_feed...`
  ignores it when it counts the feeds, and
  `the_test_pattern_sends_clock...` waits for its two feeds in either
  order (it relied on its subscriptions arriving after the pattern
  started).
- `link-hub` takes `--hub-session <file>` and `--no-session`; the
  window's Rust side has the commands of channels, routes and
  sessions (its pages come at M6 and M8).
- `link-probe` (`Link/Hub/probe`). A loop from its `touch` channel
  back to its own `lights` channel through a session given to the
  headless hub worked first time.
- The mock and the Live bridge describe themselves (M14 asked for it;
  it was a few lines here).
- `cargo test --workspace`: 100 passed and 1 ignored. In one full run
  `virtual_ports` failed (the virtual output outlived the hub by 2 s),
  and passed twice alone: CoreMIDI's timing under load, as its own
  comment says.
- Not done here and left to its milestone: `hub/state`'s `notes/`
  (M10), the window's pages (M6, M8).

### 9.4 M4: the Unity client and the bridge (2026-12-19)

- **The client** (`com.sonosthesia.link`, still on the MIDI core
  alone): the frames of 0.2 (`LinkChannelFrames.cs`; hello's kind,
  describe, withdraw, demand, streams), read and written on the 32
  fixtures both ways; `LinkChannelFeed` (Design §24.5);
  `LinkClient.ShareChannel` and `SetDescription`; the channels declared
  again after each welcome; a gap, a switch off or a lost connection
  ending what the hub wrote. `ScriptedHub` takes channel feeds,
  descriptions and withdrawals, sends demands and streams, refuses as
  the hub does, tells a channel's owner when it is switched, and has
  routes as functions (`AddRoute`). `LinkConnection` describes the
  scene (D34) and gained `ClientName` and `LocalClock` for tests and
  the scenes of M9. 9 new tests (`LinkChannelTests`), allocation
  included.
- **A name changed**: the stream record's kinds are `LinkStreamKind`,
  as `LinkRecordKind` was taken by the state feed's records.
- **The bridge**, `com.sonosthesia.link.channels` (assembly
  `Sonosthesia.Link.Channels`, listed in the manifest's testables):
  `LinkChannelShares` and `LinkChannelShare`, as plan §5.3 says.
  `Sonosthesia.Link.Channels.Tests.EditMode`, 20 tests: the
  description, out with times and fields, nothing before a demand and
  the streams in flight when it comes, only the demanded fields, the
  rate at 60, 90 and 144 steps a second with the last value arriving,
  the held value sent before an end, in with fields and ends, a gap
  and a loss, refusals, both ways with no echo, problems, disabling,
  reconnecting, allocation, and the dependencies of rule 3. The
  allocation test sends through a tap transport (`TapTransport.cs` in
  the client's tests), since the scripted hub's loopback copies each
  frame.
- **The rate's rule** was chosen by simulation before it was written
  (Design §24.5): never more than the rate in any second, all of it
  used, no burst after a pause.
- **S1**: nothing was missing in the channels core's public interface
  (Design §24.5); its second question waits for M10. **S2** measured
  on both sides (Design §24.5): 284 µs a step for 100 `touch` streams
  with every field in a debug build of Unity's scripts, 51 µs for the
  hub through a route; no allocation; the default cap of 100 stays.
  The hub's half is the ignored test `s2_streams` in
  `link-hub-core`'s library, as `ChannelHub` is not public.
- **An allocation that was not one.** S2 first counted 128 bytes
  over 500 frames, in proportion to the window's real time and zero in
  short windows with the same work: the Editor's own threads, which
  the recorder counts too (Unity/AGENTS.md). It now measures in short
  windows and takes the smallest, as the other allocation tests do.
- **Tests**: `Sonosthesia.Link.Tests.EditMode` 122 passed (93 before),
  `Sonosthesia.Link.Channels.Tests.EditMode` 20 passed, plus 4
  explicit (S2), `Sonosthesia.Link.SceneTests` 24 passed,
  `Sonosthesia.Channels.Tests.EditMode` 170 passed and
  `Sonosthesia.Midi.Tests.EditMode` 74 passed (their dependency tests
  among them). `cargo test --workspace` 100 passed, 2 ignored.
- **Hand-over to M5.** A scene shares a channel with one
  `LinkChannelShares` beside (or below) its `LinkConnection` and its
  `ControlChannelHub`. In Edit Mode it runs only when the connection
  connects there; tests call `LinkConnection.Tick`, then
  `LinkChannelShares.Tick`, then step the channel hub, then pump the
  scripted hub (`ShareRig` in the bridge's tests does this). The client
  has no reader of `hub/state` yet: M5's `LinkHubDirectory` subscribes
  to it as a state feed like any other, with `LinkStateMirror`'s
  machinery. Nothing of another section was changed.

### 9.5 M5: the hub seen from a scene (2026-12-19)

- **The model**: `LinkHubView` in the client's core reads `hub/state`
  and makes its lists again once a frame of the feed changed
  something; `LinkHubDirectory` holds one on its connection's client
  (Design §24.6). `ScriptedHub` publishes `hub/state` as the hub does
  (`PublishesHubState`, the session's name, peers listed without a
  connection for tests and scenes). 5 tests (`LinkHubViewTests`).
- **The panel and the objects**, in a new assembly of the package,
  `Sonosthesia.Link.UI` (on the core and the Unity assembly only):
  `LinkHubPanel` with one uxml, a style sheet and a theme, on the
  screen as a column or in the world at one pixel a millimetre;
  `LinkPeerObjects` and `LinkPeerMarker`. 3 tests
  (`LinkHubUITests`): the rows, nothing made again and nothing
  allocated while nothing changes, the objects following peers and
  routes. `LinkDependencyTests` checks the new assembly too.
- **The scenes**, by `LinkPhase3Builder`: `1 Hub Directory` (the
  world panel and the objects) and `2 Shared Channels` (a pointer pad
  and a touch volume shared readable, `guest` writable and drawn, the
  demand shown under the pads, the panel on the screen, and the hub
  session `2 Shared Channels.hubsession.json` beside it with the route
  `pad back`). Demos §5. New scripts in `Sonosthesia.Link.Demos`:
  `LinkStreamDot`, `LinkActorMover`, `LinkShareStatus`.
  `LinkPhase3SceneTests` (7, Edit Mode) and `LinkPhase3PlayTests` (2,
  which enter Play Mode).
- **The session file in the real hub**: loaded with `link-hub
  --hub-session`, with `link-probe` standing in for the scene under
  its name, the route bound, the probe was asked for the eight fields
  of `pad` at 100 a second and received the strokes on `guest`.
- **S5** (Design §24.6): yes. The panel's document is given by the
  renderer in UI Toolkit's own update, which does not run in Edit Mode
  with the Editor behind; the first captures, made in Edit Mode, showed
  no panel, so the captures are made in Play Mode. Seen there: the
  world panel readable from a metre at 90 degrees; no allocation in
  200 refreshes with nothing changed; a rebuild of the rows 0.48 ms
  and 38.9 KB with four peers, up to four times a second while streams
  flow, which went to the Backlog (§5) as counts to update in place.
- **What the captures changed** (rule 13): markers had been turned
  outwards on the arc, their labels skewed and the hub's marker hid a
  peer; the labels were too small; a route back to its own channel was
  a stick. Markers now face the way their parent does, the hub's sits
  below the arc, labels are larger, routes are curves and a loop a
  ring. In scene 2 the screen column hid the echo pad and the demand
  text ran off the screen: the camera moved right and the text was
  shortened (more than eight fields are counted, not named). The
  caption of every Link scene was cut on the left in a Game view not
  16:9: `LinkSceneStatus` now places it from the camera's aspect.
- **A change to the connection**: `LinkConnection` describes the scene
  it is in, not the active one, so that a scene opened beside others
  is named right (Design §24.5).
- **A side effect undone.** The builder's first run replaced a
  Virtual Instrument scene open in the Editor, and its save wrote five
  of that section's materials that URP had marked changed in memory
  (only their legacy `_Color`, synced from `_BaseColor`). They were
  restored from Git; run the builder with an empty scene open.
- **Found for another section** (Backlog §8): with a Virtual
  Instrument scene open, a recompile made `GestureMap.OnEnable` throw
  in `FollowOperation.EnsureSlots`. Not investigated.
- **Tests**: `Sonosthesia.Link.Tests.EditMode` 130 passed,
  `Sonosthesia.Link.Channels.Tests.EditMode` 20 passed,
  `Sonosthesia.Link.SceneTests` 33 passed (Phase 1's and 2's 24
  among them, after the caption's change).
- **Hand-over to M6.** The hub's window is the next part: its tabs and
  the Channels tab read the same state the panel reads (`hub/state`,
  Channels.md §4), through the window's own commands. The scenes of
  M5 are what the window's captures can be checked against: start
  the hub, load `2 Shared Channels.hubsession.json`, open the scene in
  Play Mode, or put `link-probe` in its place as above. Nothing of
  another section was changed.

### 9.6 M6: the window in tabs (2026-12-19)

- **Built**: the hub's window on Preact 11.3 with `htm` 3.1 (D26), in
  `Link/Hub/app/src`: `app.ts` (the window, the *Hub* tab, a probe of
  one assignment editor for the harness), `session.ts` (the bar above
  the tabs), `peers.ts` (the peers with their kind and description),
  `channels.ts` (the *Channels* tab), `assignment.ts` and `curve.ts`
  (the assignment editor of M8, built now for S6), `backend.ts` (Tauri
  or a stand-in), `html.ts`. `view.ts` is unchanged and still makes
  the *Hub* tab's other sections. Design §24.7, Demos §2.
- **Ahead of M8**: the session's controls and its list of errors,
  which M8 named, are in the bar above the tabs now, since §5.7 puts
  that bar on every tab.
- **Recorded summaries**: `Link/Hub/core/tests/window_fixtures.rs`
  (ignored; `cargo test -p link-hub-core --test window_fixtures --
  --ignored`) runs a hub with three Rust peers of three kinds, five
  channels and two routes, watches `pad`, and writes
  `tests/fixtures/channels-1.json` and `channels-2.json` for the
  window's tests and harness.
- **The harness (D27)**: `npm run capture` (`tests/capture.mjs`)
  serves the page with Vite, opens it in Playwright's headless
  Chromium with `?harness=channels-1,channels-2`, drives the controls
  and checks the commands recorded in `window.__linkCommands`: 26
  checks passed. Component tests: `tests/app.test.ts`, 14, with the
  10 of `view.test.ts`, 24 passed. `npm run build` passes;
  `cargo build -p link-hub-app` passes.
- **S6** (Design §24.7): yes, the editor holds, and so do an opened
  description and a path being typed. The harness shows the page
  Tauri loads, in Chromium rather than WebKit.
- **What the captures changed** (rule 13): the *Channels* tab was one
  table an owner, whose columns did not line up from one to the next:
  it is one table with a header row an owner. A curve's handles at
  its ends were cut by the edge of the drawing: it has a margin. In
  the dark scheme the count of errors, red on a grey button, could
  hardly be read: it has a border and no fill.
- **Not seen**: the real window. `link-hub-app` was started on the Mac
  against Vite and ran with no error, and was stopped; this machine
  does not let an agent capture another application's window, so the
  window itself is the owner's check (Backlog §1).
- **Found for M7 and M8**: a route made by command (`set_route`)
  keeps the empty schemas it was sent with in its two ends
  (`{"name": "", "fields": []}`), even once bound; the summary shows
  them so. §5.4 wants a route to be edited against the schemas it was
  saved with when its client is absent, so binding must fill them.
- **Hand-over to M7.** The mapping engine and routes are in the core
  since M3; M7 tests them as §5.8 lists, fills a route's end schemas
  when it binds, and answers S3. The window's *Routes* tab (M8) uses
  `AssignmentEditor` and sends `set_route`, `remove_route` and
  `rename_route`, which the core already takes. A modulation is shown
  as text in the editor so far. Nothing of another section was
  changed.

### 9.7 M7: routes tested and measured (2026-12-19)

The engine and the routes in the core were written with M3 (§9.1);
M7 tested them as §5.8 lists, fixed what the tests found and
answered S3.

- **Fixtures** (written by hand from Channels.md, then run):
  `mapping/components-ops-when.json` (components read and written, a
  constant array, the ops add, max and min, clamped and not,
  smoothstep, steps and points, a size step, `when: begin`, a vector
  sent whole when one component changes, a set that changes nothing)
  and `hubsession/changed.json` (a client whose channel lost a field
  and retyped another since the session was saved; an assignment that
  cannot be read, a curve type not known, points out of order; a
  route that is off). The engine gave both as written. Breaking one
  expected value in each made its test fail.
- **No allocation per record once bound**:
  `Link/Hub/channels/tests/allocation.rs`, with a counting allocator
  (checked to count), over 20 cycles of 32 streams through six
  fields, with no rate and with one.
- **In the hub** (`Link/Hub/core/tests/routes.rs`, 6): the demand as
  the union of two routes, widened by a watch, narrowed when one goes
  and untold with the last, a rate that changes the rate only; a
  destination that leaves; a source sending sets a thousand times a
  second through a route at 10 a second, its last value arriving
  (rule 9) and the sets held back counted; a route renamed while
  streams pass; the schemas a route keeps; the present session read
  again at the next start. A cycle of hub channels waits for hub
  channels (M10).
- **Found and fixed**:
  - A route lost the counts of a run it dropped (a destination that
    left): its counters went back to zero, against rule 7. A route
    now keeps the counts of its retired runs.
  - A route made by command kept empty schemas at both ends (§9.6):
    each end now takes the schema of the channel it finds, by itself;
    a schema it was saved with is never replaced, since a changed
    channel's errors are told against it.
  - The present session's note of its file (`file`) stayed in the
    session after a restart and would have been written into any file
    saved later: taken out when read.
- **S3** (Design §24.3): no. With 1,600 and 10,000 records a second
  through a route of six fields, with and without a rate, the hub
  delay of a note stays at a median of 11 to 14 µs and a 99th
  percentile of 17 to 20 µs; the worst of 3000 rises to between 24
  and 328 µs, from run to run. Routes stay on their source's reading
  thread under their own lock. A record through the mapping costs
  0.26 to 0.62 µs in the engine.
- **The window's summaries** were recorded again
  (`window_fixtures.rs`), now with the routes' schemas; its 24 tests
  and 26 checks of the harness pass on them.
- **Tests**: `cargo test --workspace --no-fail-fast` 107 passed, 5
  ignored (the measurements, the window's recorder). Once in a full
  run, `virtual_ports` found the hub's virtual output still listed
  2 s after the hub stopped; alone it passed three times. It is the
  CoreMIDI delay that test already allows for, and does not touch
  routes.
- **Hand-over to M8.** The *Routes* tab: rows from
  `channels.routes` of the summary, which now carry both schemas when
  their channels were ever seen; the editor `AssignmentEditor`
  (§9.6) for each destination field, sending `set_route`; make, copy,
  rename (`rename_route`), switch (`set_route` with `on`) and remove
  (`remove_route`). A modulation is edited as text so far. Nothing of
  another section was changed.

### 9.8 M8: the Routes tab (2026-12-19)

- **Built** (`Link/Hub/app/src/routes.ts`, Design §24.7): the routes
  as rows with a switch each; a route made from two ends typed as
  `owner/channel`, named after its channels unless named; the editor
  of the route selected: rename, copy, remove (asked twice),
  admission, the most streams, *when full*, the rate, the source's
  fields with their present values, and each destination field with
  its assignments, the default copy or nothing. The editor watches
  the route's source while it is open. A route whose destination
  schema has never been seen takes assignments to fields named by
  hand.
- **The assignment editor** gained the modulation's form (a base and
  up to three modulators), steps (a size, or a scale from a root),
  `when`, components as sources, removal, and the value it gives for
  every kind (`evaluate` in `curve.ts`). A kind the window does not
  know is kept as it is.
- **The session's controls and errors** were built at M6 (§9.6).
- **Not built**: a route's own delay, which the core does not measure
  per route (Backlog §5).
- **Tests**: `tests/routes.test.ts` (14): the tab from the recorded
  summaries, the editor, an absent client, what writes each field,
  and the window's `evaluate` against the begin of each mapping
  fixture of Channels.md (loaded with `import.meta.glob`, so that the
  build needs no Node types). With the others, 38 passed. The
  harness: 47 checks passed, among them every control of the tab and
  the commands each sends, and the edits holding over ten summaries
  that do not have them.
- **What the captures changed** (rule 13): labels ran into their
  inputs in the ranged forms; a constant's values were cut to 60
  pixels; a route to an absent client offered no way to assign,
  then put a field assigned by hand under "fields the destination
  does not have". Each was fixed and captured again.
- **Hand-over to M9.** The scenes `3 Loopback Mapping` and `4 Two
  Clients`, each with its hub session beside it; the window can now
  make and edit their routes, and save the session (`Save as…`).
  Nothing of another section was changed.

### 9.9 M9: routes in scenes, and checkpoint 1 (2026-12-19)

- **Built** (Design §24.8, Demos §5): the scenes `3 Loopback Mapping`
  and `4 Two Clients` in `Unity/Assets/Scenes/Link/Phase3`, by
  `LinkPhase3Builder` (*Create All* writes the four), each with its
  hub session beside it, written by the builder with the schemas of
  both ends. Scene 3: five balls fall on a floor in turn
  (`LinkBallDrop`); each contact is a stream of `strike` (`collision`,
  readable); the scene also shares `glow` (writable), of a schema of
  its own registered through the channels core's public call
  (`LinkGlowSchema`), drawn as discs (`LinkGlowDot`); its session's
  route `strike to glow` has a copy, remaps, a power curve and a
  modulation by `age`. Scene 4: `Left` and `Right`, each a root with
  its channel hub (neither the scene's default), pad and guest, each
  pad routed to the other's guest. The builder's strokes and session
  writer were made general for them.
- **Differs from the plan.** The plan's scene 3 maps to "a colour, a
  level, a size": `glow` has those and `where`, since a disc needs a
  place and `collision`'s point has no field of the same name to copy
  by default. "A build of the scene can join as a third" (scene 4)
  holds only if its connections are given other names: the hub
  refuses a second peer's channel of a name already shared under the
  same owner name (Protocol §8). Demos says so.
- **What the captures changed** (rule 13): scene 3's labels were far
  too large and ran together, and its camera cut the floor beside the
  panel; scene 4's two demand texts ran into each other and into the
  guest labels, it shared a `touch` channel it has no volume for (it
  now declares only pad and guest), and the panel hid the right echo
  pad's edge. The first Play Mode run gave speeds to 13.7 m/s: a ball
  waiting above the scene fell before its turn; the balls now wait
  kinematic. Each was fixed and captured again.
- **Found and fixed.** Loaded in the real hub with `link-probe`
  sharing only `strike`, the route said `'Loopback Mapping' shares a
  channel 'glow'`: the text of `missing-channel` for a named owner had
  lost its negation at M7. It says `shares no channel` now, under a
  test. With routed streams live when Play Mode ends, the scene's
  channel hub ends them after the pools' instances are destroyed, and
  the pool calls their handlers anyway (Control Channels' `StreamPool`,
  Backlog §8); `LinkStreamDot` and `LinkGlowDot` return when
  destroyed.
- **The panel's letters.** Four Play Mode captures of eight in this
  Editor (open since the morning) showed the panel of every Phase 3
  scene with most letters missing, though the same Editor had drawn
  them whole an hour before; clearing the in-memory dynamic font
  assets UI Toolkit makes at run time and a domain reload gave them
  back each time. Not Link's code; Backlog §6 keeps it to watch. The
  captures kept are whole.
- **Tests.** Rust: `link-channels`' `scene_sessions` (4) read the
  three scene sessions from disk, bind every route with its clients
  there, run the loopback's mapping against values worked out by hand
  (the size shrinking with `age` at two sets), and check scene 4 with
  `Right` gone (`missing-client`) and scene 3 without its glows
  (`missing-channel`, the corrected text). `cargo test --workspace`:
  112 passed, 5 ignored; in one full run `live_bridge`'s
  `each_session_fixture_comes_out_as_its_tree` failed once (the
  device's interest before the client's, under the run's load) and
  passed three times alone. Unity, in the running Editor:
  `Sonosthesia.Link.SceneTests` 39 passed (6 new: the two new scenes
  whole and connected, each scene's routes against the scripted hub,
  scene 3 with its physics in Play Mode, scene 4 in Play Mode),
  `Sonosthesia.Link.Tests.EditMode` 130, `Sonosthesia.Link.Channels.Tests.EditMode`
  20. Explicit: `M9_TheDelayOfARouteThroughTheReleaseHub` passed.
- **Measured.** Scene 3 over 9 s in Play Mode: 12 balls, 35 strikes,
  up to 5 discs; speeds 1.1 to 5.9 m/s and impulses 0.14 to 1.95 N·s,
  inside the mapping's 0 to 6 and 0 to 2. A route's delay scene to
  scene through the release hub (scene 2, its session loaded): median
  16.5 ms over 14 strokes, a frame at 60 a second; the worst, 113 ms,
  one stroke, fits one live before the demand came. The hub's own part
  is S3's microseconds (§9.7).
- Nothing of another section was changed.

**Hand-over: checkpoint 1.** The work stops here for the owner
(rule 18). What to open and try:

1. Start the hub's application ([Demos](../Demos.md) §2: in
   `Link/Hub/app`, `npm install` once, then `npx tauri build
   --no-bundle`, then `Link/target/release/link-hub-app --local-only`).
   In the bar above the tabs,
   *Open…* `Unity/Assets/Scenes/Link/Phase3/3 Loopback Mapping.hubsession.json`.
   The headless hub does the same with
   `link-hub --hub-session "Unity/Assets/Scenes/Link/Phase3/3 Loopback Mapping.hubsession.json"`.
2. In Unity, open `Unity/Assets/Scenes/Link/Phase3/3 Loopback Mapping.unity`
   and enter Play Mode. Balls fall; a white dot marks each strike and a
   disc its glow. The route `strike to glow` is bound in the window's
   *Routes* tab and in the scene's panel.
3. In *Routes*, select `strike to glow`: change the remap of `tint.r`,
   the curve of `level` (its type, its exponent, its points), the
   modulation of `size` (its base, the `age` modulator, the op), and
   watch the next discs. Make a route of your own between the scene's
   channels (the form *A new route* under the list, from
   `Loopback Mapping/strike` to `Loopback Mapping/glow`, then *Make*).
4. *Save as…* a file of your own; stop Play Mode (the client leaves);
   *Open…* it again: the routes say `missing-client` until the scene
   plays again. For two clients, open `4 Two Clients` with its
   session and disable `Link Right` (under `Right`): its routes say
   `no peer named 'Right' is connected`.
5. The delay: the scene's `2 Shared Channels` with its session shows
   each stroke's age when it came back (16 to 17 ms here, one frame).

Asked (§7): are a remap, a curve and a modulation enough and clear;
are the errors the right ones; is the delay acceptable; what to
change before the notes (M10 to M12) are built on routes. O2, who
writes the pitch of a pitched schema, is needed at M10. Also still
open from earlier milestones: M5's and M6's checks (Backlog §1).


### 9.10 During checkpoint 1: scenes that did not find the hub (2026-12-19)

- **Reported.** The owner started `link-hub-app` from VS Code's
  terminal, and the scenes did not connect to it. One did connect
  once. The window also showed a hub-session error.
- **The session error.** It was not related. The stored session was
  scene 3's, whose route waits for the client `Loopback Mapping`.
  *New* above the tabs replaces it with an empty session.
- **The cause.**
  - The hub ran with VS Code's Local Network permission, which was off.
    Its mDNS was therefore on `lo0` alone.
  - Unity's browser queried on the network, and by unicast to
    `127.0.0.1:5353`, which mDNSResponder mostly received.
- **The fix.** The browser now also sends its query to the group on
  the loopback interface, and sends each way in its own `try`
  (`LinkDiscovery.cs`; Design §11).
- **Checks.**
  - The browser found the owner's hub in about 20 ms, three times out
    of three.
  - The method of `M7_TheBrowserFindsTheRealHub`, called in the Editor,
    passed every check up to its report, which needs the test runner.
  - That run was blocked, because the open scene `1 Hub Directory` had
    unsaved changes from a Play Mode run of the diagnosis. The scene
    was left as it was.
- **Not part of M0 to M9.** It is a fix of Phase 1's browser. The
  checkpoint is unchanged.

### 9.11 Checkpoint 1 passed (2026-12-19)

- **The owner's answer.** "The mapping interface is functional, we'll
  refine it later, commit and complete phase."
- **What was done with it.**
  - M0 to M9 were committed on `dev` (`4dc1898`).
  - The refinements of the mapping interface go to
    [Backlog](../Backlog.md) §3, for later.
  - O2 was not answered. As §2.4 says, M10 builds the bridge's
    operation.
  - "Complete" is read as building M10 to M15. Checkpoint 2 (§7, M12)
    is not waited for: its checks go to [Backlog](../Backlog.md) §1 for
    the owner to make on the built phase.

### 9.12 M10: notes (2026-12-19)

- **Specification.** `Channels.md` gains the pitched schemas (§2),
  hub channels, note outputs, the encoder and the default mappings
  (§8), and the note fixtures (§9). Three fixtures were written by hand
  in `Specs/Fixtures/notes`.
- **Hub.**
  - In `link-channels`: `notes.rs` (the session's hub channels and
    note outputs, typed, keeping members they do not know; the
    encoder) and `defaults.rs`. The pitched schemas are known by name.
  - In `link-hub-core`: hub channels made from the session,
    frames into them read in the same call, note outputs on the ports'
    writers, ports made by name. The window's commands are on `Hub`:
    `set_hub_channel`, `set_note_output`, `note_panic`, `note_test`,
    `make_note_route`, `note_ports`.
  - Tests: `link-channels` `tests/notes.rs`, 7; `link-hub-core`
    `tests/notes.rs`, 7. `cargo test --workspace`: 126 passed,
    5 ignored.
- **Unity.**
  - `com.sonosthesia.link.channels` gains the assembly
    `Sonosthesia.Link.Channels.Interaction`: `LinkPitchedSchemas`,
    `LinkPitch` and `LinkPitchOperation`. The package now also lists
    the interaction package.
  - Tests: `LinkPitchOperationTests` (5) and a dependency test; the
    bridge's assembly has 26 passed.
  - `LinkNoteFixtureTests` in the client's tests: 3 passed, 1 skipped
    (least length).
- **Differs from the plan.**
  - O2 was not answered, so the bridge's operation was built (§2.4).
  - Spike S4 was not run as a spike. A port made by name is tested
    through the scripted backend. Whether Live lists a port made while
    the hub runs is checked at M12.
  - A route between hub channels that closes a cycle is not refused
    when made. It is cut at a depth of eight and counted; this is in
    the Backlog.
  - The test note plays on a member channel chosen as for any note,
    not always the first.

### 9.13 M11: the Notes tab (2026-12-19)

- `Link/Hub/app/src/notes.ts`, described in [Design](../Design.md) §24.7.
  It is fed by `hubChannels` and `noteOutputs` in the summary. The
  Tauri application gains the commands of the core: `set_hub_channel`,
  `remove_hub_channel`, `set_note_output`, `remove_note_output`,
  `note_panic`, `note_test`, `make_note_route` and `note_ports`.
- Two summaries recorded from the real hub
  (`record_the_notes_summaries`, ignored, in `window_fixtures.rs`):
  `tests/fixtures/notes-1.json` and `notes-2.json`.
- `tests/notes.test.ts`, 9 tests. `npm test`: 48 passed.
  `npm run capture`: two new steps, `notes tab` (light and dark) and
  `notes act` (17 checks), and all checks of the earlier steps
  passed.
- **The captures, looked at (rule 13).** The first strip was drawn
  with flexible keys: its white keys were uneven, and in the dark
  scheme its labels were lost. It is now laid out as a keyboard, with
  the same colours in both schemes. The counts lacked a space. The
  switch wrote into the draft, so a card that had not been edited
  offered *Apply*. Each was corrected and captured again; a check now
  holds the last.
- **Not yet seen in the real window.** The owner looks at the Tauri
  window at checkpoint 2 (Backlog §1).

### 9.14 M12: scenes of notes (2026-12-19)

- **The hub.** `hub/state` now tells the note outputs under `notes/`.
  Channels.md §4 named this at M10, but the hub did not yet write it.
  It adds the errors and the keys sounding (Channels.md §4,
  [Design](../Design.md) §24.9). Test: `link-hub-core` `tests/notes.rs`,
  `hub_state_tells_each_output_and_the_keys_it_sounds`.
- **The client.** `LinkNoteOutputInfo` gains `Errors`, `Keys`,
  `Sounds` and `KeyName`, and the panel shows the keys and the
  errors. `ScriptedHub.AddNoteOutput` lists outputs for the tests.
- **The scenes.** `5 Touch To MPE` and `6 Strikes To Notes`, by
  `LinkPhase3Builder`, with `LinkSoundingKeys` in `Demos/`. The
  builder's assembly and the scene tests now refer to
  `Sonosthesia.Link.Channels.Interaction`. Their sessions are checked
  by `scene_sessions.rs` (the default mappings) and played by the hub
  in `tests/notes.rs`
  (`the_note_scenes_sessions_play_the_targets_they_strike`).
- **Tests.**
  - Rust: `cargo test --workspace`, 129 passed, 6 ignored. Once, the
    real-port test `the_hubs_virtual_ports_are_seen_by_other_programs_both_ways`
    failed its 2 s wait for CoreMIDI to remove a port while the other
    tests ran; it passed alone, and in the next full run.
  - Unity, in the running Editor: `Sonosthesia.Link.Tests.EditMode`
    133 passed and 1 skipped (the least-length fixture);
    `Sonosthesia.Link.Channels.Tests.EditMode` 26 passed;
    `Sonosthesia.Link.SceneTests` 46 passed, six of which enter Play
    Mode.
  - The window: `npm test` 48 passed.
- **Found and fixed.**
  - `Shape()` takes a primitive's collider away. The first build of
    scene 6 threw for its bars, and scene 5's pads had no collider.
    Pads, bars and the floor are now made with their colliders, and a
    test checks them.
  - Scenes 2 and 4 failed their stroke tests after a rebuild with the
    Game view at another shape. The strokes are now laid out at 16:9
    ([Design](../Design.md) §24.9).
  - The first captures had texts far too large for scenes this small,
    key names grey on white keys, and C5 out of the frame in Play
    Mode's 4:3 view. Each was corrected and captured again (rule 13).
- **Differs from the plan.**
  - The scenes were not played into Live or a synth, and S4 (whether
    Live lists a port made while the hub runs) was not run. The owner
    asked for the phase to be completed without stopping at
    checkpoint 2, whose checks are in [Backlog](../Backlog.md) §1.
  - A port made by name was checked through the scripted backend, and
    a hub virtual port through CoreMIDI by `virtual_ports.rs`.

### 9.15 M13: the measurements (2026-12-19)

- **Measured.** A loop through a route, a contact to its bytes, the
  spread of eight note-ons of one frame, and the rate before the first
  drop, in `link-hub-core`'s `tests/m13.rs` (ignored, run in release).
  S3 (the hub delay of MIDI while routes run) and S2 (the bytes with
  and without a narrowed demand) were run again and have not moved.
  The note encoder's allocation is now tested
  (`channels/tests/allocation.rs`,
  `the_note_encoder_allocates_nothing_once_warm`). The figures are in
  [Design](../Design.md) §24.10: the hub's part of a contact to its note
  is about 0.1 ms, eight note-ons of a frame fall within 0.2 ms, and
  nothing dropped up to 409,600 records a second.
- **Built for it.**
  - The scripted MIDI backend stamps each message a port's writer
    takes (`ScriptedBackend::sent_times`).
  - A note output keeps the delay of each note-on, from the time its
    writer stamped to its bytes given to the port's writer (its last
    512). The delay is in the window's summary, in `hub/state` as
    `notes/<name>/delay/count`, `median`, `p99` and `worst`
    (Channels.md §4), on each output card of the Notes tab, and in
    `LinkNoteOutputInfo`.
  - The client keeps a channel stream's age when its frame arrives
    (`LinkChannelFeed.ArrivalAges`), and the bridge keeps its age
    when the share begins it (`LinkChannelShare.ApplicationAges`).
  - Scene `7 Channel Latency`, with `LinkChannelLatencyView` in
    `Demos/`, its session, its scene test, and the explicit
    `M13_TheChannelLatencySceneThroughTheReleaseHub`.
- **Tests.**
  - Rust: `cargo test --workspace --no-fail-fast`, 129 passed and 9
    ignored in each of two runs, with one failure in each, never the
    same: first `the_hubs_virtual_ports_are_seen_by_other_programs_both_ways`
    again, on its 2 s wait for CoreMIDI to tell of a removed port; then
    Phase 1's `the_test_pattern_sends_clock_that_the_follower_turns_into_time`,
    a tempo of 116.5 read instead of 120 ± 1. Each passed alone, three
    times. The wait of the first is now 5 s. The second is left as it
    was and noted in [Backlog](../Backlog.md).
  - Unity, in the running Editor: `Sonosthesia.Link.Tests.EditMode`
    133 passed and 1 skipped; `Sonosthesia.Link.Channels.Tests.EditMode`
    26 passed; `Sonosthesia.Link.SceneTests` 48 passed. The explicit
    M13 test passed twice.
  - The window: `npm test` 49 passed.
- **Found and fixed.**
  - Scene 7's first build had no hub panel, and the scene test that
    checks every scene failed. The panel was added, with the camera
    moved left of it as in scene 2.
  - Rule 13: the first captures showed ages too large on the echo pad,
    over its title, the bars' floor behind the rows, and the first
    digit of each value under the scale's first line. Each was fixed
    and captured again.
- **Differs from the plan.** `link-probe` was not used for the
  figures: the measurements need the times of both ends in one
  process, which the tests have and the probe does not. It stays the
  tool for watching demands and records by hand (§24.4).

### 9.16 M14: the earlier scenes against a hub of version 0.2 (2026-12-19)

- **With the scripted hub.** The tests of the eleven scenes of Phases
  1 and 2 pass in `Sonosthesia.Link.SceneTests` (48 passed with
  Phase 3's). The scripted hub speaks 0.2.
- **With the release hub and the mock.** `M5_TheTestPatternLightsTheMonitor`,
  `M13_TheSessionSceneDrivesTheMock` and
  `M14_ClipNotesLightTheChordTheMockStarts` passed.
- **With Live** (11.3.22, opened by the agent; the 8 × 8 test set
  built by `link-bench testset`, the device loaded on the master track
  through LinkSpike, track 8 the loop, buffer 64 samples as found; the
  release hub with `--inputs "Link Hub" --outputs "Link Hub"
  --no-session`):
  - `link-bench device -n 20`: the tree of 2,824 nodes in 145 ms; a
    change in Live to a client 1.10 ms median; a command to its change
    told 2.33 ms.
  - `M16_TheSessionSceneDrivesLive` passed.
  - `M15_TheDelaysThroughLive` passed its commands (30 of 30 told,
    17.8 ms median, as at Phase 2's 17.5 ms) and failed its loop: no
    note of 120 came back. A listener on the system's port `Link Hub`
    got all 240 messages the hub sent. Track 8 passed notes from the
    IAC bus (its meter rose to 0.79, and 0.008 at velocity 1), and
    none from `LinkSpike Input (Link Hub)`, armed or not. Live's
    preferences file holds the same switches for that port as for the
    IAC bus, as far as it can be read. The check is in
    [Backlog](../Backlog.md) §1 for the owner.
  - Live was quit as Design §18.1 says (the save dialog answered "No"
    through LinkSpike), and the hub stopped. The buffer was not
    changed.
- **The mock and the Live bridge describe themselves.** Done at M3
  (§9.3): the mock as a tool with `product`, `product.version` and
  `os`, the Live bridge as a workstation with Live's version and the
  device and script it has.

### 9.17 M15: the close (2026-12-19)

- **A gap closed.** `Channels.md` §6 said a route between hub channels
  that would close a cycle of them is refused; the hub did not refuse
  it (Design §24.3 said so). Now `set_route` refuses it with the cycle
  named (`cycle: … c → a → b → c`), and a session file that holds one
  leaves that route unbound with the error `cycle` while the routes
  before it work. A route that is off closes nothing. Tested by
  `a_route_that_closes_a_cycle_of_hub_channels_is_refused`
  (`link-hub-core`, `tests/notes.rs`).
- **The documents.** This plan moved to `Done/`, with every reference
  to its path in the repository (the specifications, the probe, the
  tests, both `AGENTS.md`, the plans of Control Channels Phase 7 and
  Virtual Instrument Phase 2). Overview, Design (§24, the cycle above),
  Demos (seven scenes, the earlier ones checked against 0.2) and the
  Backlog: checkpoint 2's checks, the loop through Live and the
  question of who writes the pitch in §1; the mapping editor refined,
  notes heard, the flaky timings and the hub's own delay of a note in
  §4 and §5; what Control Channels Phase 7 should take over from
  Link's bridge in §8.
- **The last runs.** `cargo test --workspace` 131 passed, 9 ignored,
  none failed; `npm test` 49 passed. The Unity counts are those of
  §9.0, unchanged since M14: nothing in Unity changed at M15.
