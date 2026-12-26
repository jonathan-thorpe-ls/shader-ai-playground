# Agent guide: shader-ai-playground

This repository is a work in progress: a full rewrite, as version 2.0,
of the set of packages in
[sonosthesia-unity-packages](https://github.com/jbat100/sonosthesia-unity-packages).
Every `com.sonosthesia.*` package here is at 2.0.0 for that reason. The
project does not depend on the 1.x packages of that repository.

Rules for the whole repository. A project folder may add its own guide,
which applies on top of this one: `Unity/AGENTS.md` covers building,
testing, the package layout and the Control Signals invariants for the
Unity project.

| Folder | Contents |
| --- | --- |
| `Unity/` | The one Unity project (Unity 6000.7.0f1, URP) for every development area. Each area is a set of embedded packages under `Unity/Packages/`: procedural geometry (`com.sonosthesia.procgeo`, `com.sonosthesia.procgeo.signals`, the bridge that makes Control Signals slots of its parameters, and since Reactive Geometry Phase 9 `com.sonosthesia.procgeo.channels`, the bridge that writes the touches of its contact surfaces to Control Channels), Control Signals (`com.sonosthesia.signals*`, `com.sonosthesia.xas`, which reads XAS version 2 only since 2026-12-23), the model importer (`com.sonosthesia.modelimporter`), the sound synthesis engine (`com.sonosthesia.sound*`; since Sound phase 9, finished on 2026-12-26, `com.sonosthesia.sound.graph`, instruments drawn as graphs, which the other three sound packages do not know of, by the owner's decision; since Virtual Instrument Phase 4 `com.sonosthesia.sound.channels`, the bridge that plays every synthesizer from Control Channels, which they do not know of either) and Control Channels (`com.sonosthesia.channels`, `com.sonosthesia.channels.interaction`, `com.sonosthesia.channels.xr`, the optional R3 adapter `com.sonosthesia.channels.r3`, and `com.sonosthesia.channels.signals`, the bridge that feeds a channel to Control Signals; phases 1 and 2 built on 2026-12-16, Phase 3 on 2026-12-17) and MIDI (`com.sonosthesia.midi`, the bridge to Control Channels `com.sonosthesia.midi.channels`, and local ports in `com.sonosthesia.midi.rtmidi`; Phase 1 built on 2026-12-17) and the Unity client of Link (`com.sonosthesia.link`, on the MIDI core package only, and its bridge to Control Channels `com.sonosthesia.link.channels`; Phase 1 built on 2026-12-18, phases 2 and 3 on 2026-12-19; since Link Phase 4 M7 `com.sonosthesia.link.graph`, which works mapping graphs), and two small packages with no dependency that the sections share, since 2026-12-23: `com.sonosthesia.json` (reading and writing JSON) and `com.sonosthesia.pitch` (note names, note numbers and frequencies) |
| `Blender/` | The Blender add-on and build script for imported models |
| `Link/` | The code of the Link section that is not Unity's: `Link/Hub` for the hub (Rust crates of one Cargo workspace, `Link/Cargo.toml`), `Link/Live` for what runs with Live (the mock in `Mock`, the Max for Live device in `Session`, the Remote Script in `Script`, the bench in `Bench`, the spikes of Phase 2 in `Spikes`), and `Link/Specs` for the specification of its protocol, of its channels and of a Live session, with their fixtures. `Link/Sessions` holds hub sessions (one per Link Phase 3 scene, written by its builder), and `Link/hub.sh` builds what is out of date and starts the hub, its window or the mock. Phase 1 built and finished on 2026-12-18, phases 2 and 3 on 2026-12-19 |
| `Docs/` | Documentation, one folder per section |

Until 2026-12-15 there were two Unity projects, `ReactiveGeometry/`
(6000.6.9f1: geometry, Control Signals, model importer) and
`SoundSynthesis/` (6000.7.0f1: sound). The owner merged them into
`Unity/` so that every package can depend on any other without crossing
projects (in particular a future bridge between Sound and Control
Signals), and set every `com.sonosthesia.*` package to version 2.0.0.
Documents in `Done/` still name the old folders: read
`ReactiveGeometry/...` and `SoundSynthesis/...` there as `Unity/...`.
They also name the scene folders as they were before the scenes were
sorted by section on the same day: read
`Assets/TestScenes/ControlSignalsPhaseN` as
`Assets/Scenes/ControlSignals/PhaseN`, `Assets/TestScenes/Phase1..6` as
`Assets/Scenes/ReactiveGeometry/Phase1..6`,
`Assets/TestScenes/ModelImporter` as `Assets/Scenes/ModelImporter`, and
the sound scenes `Assets/Scenes/<name>.unity` as
`Assets/Scenes/Sound/PhaseN/<name>.unity` (in phase folders since
2026-12-25; `Docs/Sound/Demos.md` §2 has the folder of each).

## Unity packages

- **One version for all.** Every `com.sonosthesia.*` package carries the
  same version (2.0.0 since 2026-12-15), and a package names the others
  it depends on at that version. Change it for all of them together.
- **One Editor at a time.** Unity opens a project in one Editor only. Two
  sessions that both need the Editor (for example sound work and Control
  Signals work) share it; never start a second one on `Unity/`.
- **Areas stay apart unless a plan says otherwise.** Work in one area
  does not edit another area's packages, assets or documents. A
  dependency between areas (such as Sound on Control Signals) is a
  decision for the owner, recorded in the plan that adds it.
- **Scenes by section.** Each section's demo scenes are under
  `Unity/Assets/Scenes/<Section>`, named as its folder in `Docs/`
  (`ControlChannels`, `ControlSignals`, `Link`, `MIDI`, `ModelImporter`,
  `ReactiveGeometry`, `Sound`, `VirtualInstrument`, `Visuals`,
  `XRInteraction`), in subfolders as the section needs (for example one
  per phase). The owner set this on 2026-12-15. Builders and tests name
  a section's folder in one constant; a new scene or builder follows the same rule.
- **Every synth is controlled the same way.** A voice channel, a shared
  channel, seven common words for macros, signed macros, and rest values
  that belong to the patch: the owner's rules of 2026-12-25 for all synth
  work, present and future. Read *Synth control rules* in
  `Unity/AGENTS.md` before making or changing an instrument, an effect
  host or a patch.
- **Music for every section.** `Unity/Assets/Music` holds three tracks
  with their stems and XAS version 2 analyses, committed through Git LFS
  at the owner's decision of 2026-12-24. Its `README.md` has their
  source and rights. Any section may play them; none changes them
  without the owner's word.

## Documentation structure

The owner set this structure on 2026-12-12 for `Docs/ReactiveGeometry`,
`Docs/ControlSignals` and `Docs/Sound`, and had `Docs/ModelImporter`
brought to it on 2026-12-15. Keep to it.

Each section holds four documents that describe **the section as it is
now**, one folder that is a **log**, while a phase is being built the
plan of that phase, and, once it has one, a folder of **tutorials**
(rule 9):

| File | Holds | Does not hold |
| --- | --- | --- |
| `Overview.md` | The purpose of the section, the elements and ideas it explores, how they fit together, the vision and the direction. Short enough to read in one sitting | Type names, file paths, step-by-step history |
| `Design.md` | The architecture in depth: concepts, a few useful UML diagrams (Mermaid class, sequence and state diagrams), technical discussion, and the reasons for technical decisions, including what earlier work showed (measurements, failed spikes, review findings) | Lists of tasks, milestones, schedules. A design that is not built yet may stay only where it explains what is built, and is marked **Not built** |
| `Demos.md` | Every demo scene: its path, how to build and run it, what it shows and what it needs. The scenes are meant to give a solid, practical understanding of the section | Scenes that do not exist |
| `Backlog.md` | Candidate future tasks, sorted by priority, each with enough context to start from | Finished work |
| `PhaseN-Name.md` (only while a phase is in progress) | The plan of the phase being built, its log and its hand-over notes (rule 6) | Finished phases |
| `Done/` | The plans and logs of finished phases, reviews and reworks, as they were written | Anything a reader needs in order to know the current state |
| `Tutorials/` (rule 9) | Instructions for using the section's tools from scratch, one task per file: starting a tool with its options, setting things up by hand in a Unity scene, setting the same things up in code. Its pictures are in `Tutorials/Images/` | The reasons for a design (`Design.md`), a tour of the built demo scenes (`Demos.md`), reference tables that a specification or a manual already holds |

Rules:

1. **The four documents are the current state.** A reader must not need
   `Done/` to know what exists, how it works or what is planned. When a
   fact in a phase document still matters, it is also in one of the four.
2. **`Done/` is a log and may be stale.** Do not rewrite it to match the
   code. Fix only its links when files move. Section numbers it cites
   (for example "Overview §7") refer to the documents as they were on its
   date. Never cite `Done/` as the description of how something works
   today; cite it as the source of a decision or a measurement.
3. **When a phase finishes**, in the same change:
   - move its plan into `Done/`, keeping the file name;
   - bring `Design.md` up to date with what was built and why;
   - add or update its scenes in `Demos.md`, and check the earlier scenes
     (rule 4);
   - remove the finished items from `Backlog.md` and add what the phase
     left open, deferred or unverified;
   - update `Overview.md` if the direction or the phase table changed.
4. **Demo scenes are kept working.** Each new phase updates the scenes
   that its changes touch and runs their tests. A scene that no longer
   works, or that a later scene replaces, is flagged **Obsolete** in
   `Demos.md` with the reason and what to open instead. It is not left
   in the list unmarked, and it is not deleted without the owner's word.
   `Demos.md` states for each scene how it was last checked.
5. **`Backlog.md` is sorted by priority**, highest first, in bands (P1
   next, P2 soon, P3 later, P4 ideas). Each item says where it came from.
   Checks and decisions that only the owner can make have their own
   list in the same file. An item that is taken up moves into a phase
   plan and leaves the backlog.
6. **A phase plan in progress stays at the section root** as
   `PhaseN-Name.md`, beside the four documents. The owner confirmed
   this on 2026-12-13; `Docs/Sound/Phase2-PlayableInterfaceAndModulation.md`
   was the example (finished, now in `Docs/Sound/Done/`).
   - It is the one place for the plan, its implementation log and its
     hand-over notes while the phase is being built. Do not start a
     second file for the same phase.
   - `Backlog.md` names it as its first item, and `Overview.md` shows
     the phase as in progress.
   - When a stage or milestone of it is built, update `Design.md` and
     `Demos.md` then, not at the end of the phase. The four documents
     describe what exists; the plan describes what is left and how it
     went.
   - It moves to `Done/` when the phase is finished, or when the owner
     closes it early. Whatever it planned and did not build goes to
     `Backlog.md` first (rule 3).
   - A new plan is written at the section root under the next number.
     Phase numbers are never reused.

   **No other documents in a section**, except:
   - **`Docs/ControlSignals/Manual.md`**, the user manual (node
     reference, slots, troubleshooting). `Unity/AGENTS.md`
     says when to update it. This exception was added during the
     restructure of 2026-12-13 and the owner has not confirmed it.
   - `Images/`, which holds the pictures the documents show.
   - `Tutorials/`, with its own `Images/` (rule 9).

   Ask the owner before adding another.
7. **Diagrams** use Mermaid, as the existing ones do.
8. **Links** between documents are relative. After moving or renaming a
   document, search the repository for its old path (documents, code
   comments, `AGENTS.md`, package READMEs) and fix every reference.
9. **Tutorials.** A section may hold a folder `Tutorials/`: Markdown
   files with instructions on how to use the tools of the section. The
   owner set this on 2026-12-23. A tutorial is there to **learn** the
   tools and to **evaluate how easy they are to use**; write it for
   both.
   - **From scratch.** The reader does every step and ends with
     something that works: starting a tool with its options, setting
     things up by hand in a Unity scene (the Hierarchy, the Inspector,
     the Scene view), setting the same things up in code. A tutorial
     does not open a scene that a builder made; `Demos.md` covers
     those. Give whole commands, whole scripts and the exact names of
     menus, fields and buttons.
   - **One task per file**, named after the task
     (`ChannelsAndMappings.md`). Pictures go in `Tutorials/Images/`,
     named after the tutorial, and are linked relatively. A section
     gets the folder with its first tutorial; `Overview.md` links to
     it.
   - **Do the steps before writing them**, with the real tools, and
     write the steps a user must take, the awkward ones included. Do
     not smooth a step over or work around it silently.
   - **Record the friction.** Each tutorial ends with a section on ease
     of use: what was slow, surprising, easy to get wrong or needed
     code that the tools could have spared. What deserves work also
     goes into the section's `Backlog.md`, naming the tutorial as its
     source (what belongs to another section goes where that backlog
     lists items for other sections).
   - **Current state, kept working**, as demo scenes are (rule 4). A
     tutorial states how it was last checked: the date, which steps
     were run and how, and which were not (for example a step an agent
     cannot click through). A phase that changes what a tutorial uses
     runs it again and updates it, or flags it **Obsolete** with the
     reason.
   - **What the reader makes is not committed.** A tutorial says where
     to put its scripts, scenes and files, and that they stay out of
     git.

`Docs/ModelImporter` was converted to this structure on 2026-12-15, at
the owner's request. Its two plans (phases 2 and 3) were left at the
section root as written and not started; the owner has not confirmed
that placement (`Docs/ModelImporter/Backlog.md` §2). Phase 2 (baked
fields, curves as paths, shape keys) was built and finished on
2026-12-16, at the owner's request; its plan and log are in
`Done/Phase2-AttributesThatMoveAndShade.md`. Phase 3 is written and not
started, and no model importer phase is in progress.

`Docs/ControlChannels` was started in this structure on 2026-12-16, at
the owner's request: the 2.0 form of the 1.x channel and interaction
packages. Its first design made each stream a
lane of the Control Signals graph; the owner replaced it the same day.
**Control Channels and Control Signals are separate libraries**: the
channels core (`com.sonosthesia.channels`) depends on no signals
package, no signals package is changed for channels, and the two meet
only in an optional bridge package
(`com.sonosthesia.channels.signals`, as
`com.sonosthesia.procgeo.signals` does for procedural geometry). Its
three plans (phases 1 to 3) were written at the section root. Phase 1
(the core, its hub, the stream pool, the sequencer, pointer and
collision sources, five scenes) was built and finished the same day;
its plan and log are in `Done/Phase1-ChannelCore.md`. Phase 2 (the
operations in the core, the bridge package
`com.sonosthesia.channels.signals`, seven scenes and their
measurements) was built and finished the same day, with no change to
any signals package; its plan and log are in
`Done/Phase2-OperationsAndSignalsBridge.md`. Phase 3 (touch volumes
and actors, endpoints, gates, groups and kill zones in the
interaction package; hands and controllers in
`com.sonosthesia.channels.xr`, with XR never started by itself; R3
as the optional adapter `com.sonosthesia.channels.r3`; seven scenes
and their measurements) was built and finished on 2026-12-17, again
with no change to any signals package; its plan and log are in
`Done/Phase3-InteractionAndR3.md`. Phase 6 (contact detail: the
`collision` and `touch` schemas and their sources describe a contact
in detail, `ContactProfile`, the hold of a parting collision, two
scenes) was built and finished on 2026-12-19 at the owner's request,
its defaults taken as written and unconfirmed; its plan and log are in
`Done/Phase6-ContactDetail.md` (summary at the top of §9, hand-over
notes for Virtual Instrument in §9.8 and §9.13). It found that PhysX
bounces nothing slower than the project's bounce threshold (2 m/s,
Unity's default) whatever the materials; whether to lower it for the
project is the owner's decision. Phase 7 (pitched contacts:
`ContactPitch` in the interaction package, the schemas
`pitchedPointer`, `pitchedCollision` and `pitchedTouch` in the core,
the pointer, collision and touch sources writing `pitch` at each
begin, one scene in `Unity/Assets/Scenes/ControlChannels/Phase7`),
written on 2026-12-19 for Virtual Instrument's Phase 2, was built and
finished on 2026-12-20 at the owner's request, its defaults taken as
written and unconfirmed; its plan and log are in
`Done/Phase7-PitchedContacts.md` (summary at the top of §9, the
hand-over note for Virtual Instrument in §9.4). Link's bridge had its
own pitch component and operation before it, retired on 2026-12-23.
No phase is in progress. Phase 4 (notes) and Phase 5 have no plan
yet. The study it came from is
`Docs/ControlChannels/Done/Preliminary.md`; its central proposal,
strands as lanes, is the one that was set aside.

`Docs/Link` was started in this structure on 2026-12-17, at the
owner's request: the tooling that connects workstations (Ableton Live
first) to game engines through a hub application. It was first named
Live Link and the owner renamed it the same day; "Link" there is never
Ableton Link. Its documents were written as stubs from the owner's
brief (`Docs/Link/Done/Ideas.md`) and the owner's answers of that day.
Sonosthesia 1.x explored some of its ideas and is not a
constraint on it. Its code that is not Unity's goes under `Link/` (the
hub in `Link/Hub`, a Rust core with a Tauri interface; the Max for Live
patches and the mock of Live in `Link/Live`). **Its protocol is
specified in `Link/Specs/Protocol.md`**, beside the code and not in
`Docs/`, as the owner decided; `Docs/Link/Design.md` keeps the
reasons. Its Unity client is `com.sonosthesia.link` (the owner
confirmed the name), built on the MIDI section's core package, with
scenes in `Unity/Assets/Scenes/Link`. Its Phase 1 (the hub, the mock
and the Unity client, with no need of Live) was built and finished on
2026-12-18, at the owner's request of 2026-12-17, when the owner
allowed the Rust toolchain and accepted the plan's defaults; its plan
and log are in `Docs/Link/Done/Phase1-HubAndUnityClient.md` (summary
at the top of §9). It built the specification and its fixtures, the
Rust workspace `Link/Cargo.toml` (protocol, hub core, headless hub,
the hub's Tauri application in `Link/Hub/app`, and the mock of Live in
`Link/Live/Mock`), `com.sonosthesia.link` with MIDI both ways, musical
time, state and commands, seven scenes, and the delays measured. No
package of another section changed. Phase 2 (Ableton Live) was built
and finished on 2026-12-18 and 19 at the owner's request; its plan and
log are in `Docs/Link/Done/Phase2-AbletonLive.md` (summary at the top
of §9, hand-over note in §9.22), and its defaults are unconfirmed. It began as an investigation: several forms of
source in Live were built small and measured, and on 2026-12-19 the
owner chose the source from
the comparison in `Docs/Link/Design.md` §19: one Max for Live device
(`Link/Live/Session`, built from M7: `link.js` and `make_device.py`,
tests with `node --test tests/link.test.js` there), reaching the hub
through a Live bridge in `link-hub-core` (`live.rs`). The tree it
publishes is specified in `Link/Specs/LiveSession.md`. Saving `link.js`
reloads it in Live and leaks its LiveAPI objects there: load a fresh
device before measuring (`Docs/Link/Design.md` §20.4). A device alone
cannot observe a large set, so on 2026-12-19 the owner had a Remote
Script built beside it (`Link/Live/Script/SonosthesiaLink`, tests with
`python3 -m unittest discover -s tests` there): the script tells the
tree, the device keeps commands and time (`Docs/Link/Design.md` §21).
On this Mac it is linked into the User Library's `Remote Scripts` and
chosen in control-surface slot 5; the OSC message `/link/reload` to
its port 47403 reloads its session from disk. The spikes and the bench of the
investigation are in `Link/Live/Spikes` and `Link/Live/Bench`
(`link-bench`, whose `beats`, `device` and `commands` give the delays
through Live). For Live the hub runs with `--inputs "Link Hub"
--outputs "Link Hub"`, its own virtual ports, which Live lists; the
offset to Live's MIDI output it publishes is the buffer plus a constant
measured at 512 samples (`MIDI_AFTER_BUFFER` in `live.rs`), 0.43 ms
short at 64 (`Docs/Link/Design.md` §23.2). The mock follows
`LiveSession.md`, and `link-mock --capture <file>` writes a session file from
Live. Unity's explicit tests against Live take the hub's address from
`LINK_LIVE_HUB`. Phase 3
(`Docs/Link/Done/Phase3-ChannelsAndRouting.md`, summary and hand-over
at the top of its §9) was written on 2026-12-19 at the owner's request
and built and finished the same day: control channels shared between
clients and the hub as a fourth kind of feed (protocol 0.2,
`Link/Specs/Channels.md`), each readable, writable or both, sent only
as the hub demands; a description each peer gives of itself; routes
and mappings in the hub, between clients or back to the same one, kept
in hub sessions that are saved and loaded; touches, collisions and
pointers that carry the pitch of their target, played as MIDI or MPE
notes on a port the user chooses; the hub's window in tabs on Preact
(tested with `npm test` and seen through `npm run capture` in
`Link/Hub/app`); `link-channels` and `link-probe` in `Link/Hub`; the
hub and its peers shown in a scene by the assembly
`Sonosthesia.Link.UI`; a bridge package of Link's,
`com.sonosthesia.link.channels`, on the Link client and the channels
core (the pitch is written by the contact sources since Control Channels
Phase 7; the operation Link had for it was retired on 2026-12-23); and
seven scenes in `Unity/Assets/Scenes/Link/Phase3`, each with its hub
session in `Link/Sessions` (`Docs/Link/Design.md` §24). It was first numbered
6; the owner numbered it 3, so sound analysis, a session in space and
wider protocols, proposed as phases 3 to 5 until then, became 4 to 6
and, since the plan of Phase 4 was written (below), 5 to 7, and
since the plan of Phase 5 was written (below) are 6 to 8, with
no plan; the documents in `Docs/Link/Done` keep the earlier numbers. The owner passed its checkpoint 1 (routes and mappings in the
window, "functional, we'll refine it later") and asked for the phase
to be completed without waiting at its checkpoint 2: whether its notes
sound right, and the loop through Live that failed at its close, are
the owner's checks in `Docs/Link/Backlog.md` §1. Its defaults (D32 to
D38) are unconfirmed. Phase 4, Mapping Graphs
(`Docs/Link/Done/Phase4-MappingGraphs.md`, summary at the top of its
§9), was written on 2026-12-22 at the owner's request and built and
finished on 2026-12-22 and 23: a route's mapping drawn as a graph of
nodes with typed ports, in the style of Graph Toolkit, with filters,
envelopes and the tracked envelope of 1.x, and schemas that declare
the ranges of their values (`Docs/Link/Design.md` §25). The owner
passed its two checkpoints and asked for no change. Its open
questions O2 to O5 were not answered and their defaults were taken,
unconfirmed:
- ranges in Unity come from a table of Link's, `LinkSchemaRanges`;
- the package `com.sonosthesia.link.graph` runs graphs in Unity and
  depends on the channels core;
- the assignment editor left the window.

It built:
- `Link/Specs/Graphs.md` and its catalogue `GraphNodes.json`;
- protocol 0.3 with ranges;
- the engine in `link-channels`, with the tool `link-graph`;
- the window's graph view, graph files in `Link/Graphs` and templates
  in `Link/Graphs/Templates`;
- in Unity, `com.sonosthesia.link.graph`: the core assembly
  `Sonosthesia.Link.Graph` refers to nothing but
  `Sonosthesia.Json` and ports the hub's
  engine, judged by the same fixtures; `LinkGraphMap` runs a graph in
  a scene with no hub; the editor is on Graph Toolkit (`.linkgraph`
  assets; node classes written from the catalogue by
  `Tools~/write_catalogue.py`);
- `LinkGraphRoute` in the bridge (since 2026-12-23 in its tests);
- four scenes in `Unity/Assets/Scenes/Link/Phase4`.

Its first tutorial (rule 9), written on 2026-12-23, is
`Docs/Link/Tutorials/ChannelsAndMappings.md`: channels in a scene,
shared with the hub, mapped by a route there and by a graph in the
scene. Phase 5, Ease of Use (`Docs/Link/Done/Phase5-EaseOfUse.md`,
summary at the top of its §9), was written the same day at the owner's request from the friction that
tutorial found, and built and finished the same day. The owner passed
its two checkpoints and answered its O2 with yes: a tool, such as the
Unity Editor, may send a graph to a route of the hub, where a scene
still changes nothing there. O3 to O7 were not answered and their
defaults were taken, unconfirmed. No Link phase is in progress.
It built (`Docs/Link/Design.md` §26):
- protocol 0.4, and a *declared* range with none declared taken as 0
  to 1 with a warning, in both engines;
- the component `LinkFieldRanges`;
- *Window > Sonosthesia > Link*, a window for the scene's channels,
  the hub and its routes, in `Sonosthesia.Link.Channels.Editor`, the
  new Editor assembly of the bridge package; since M7 it takes a
  route's graph into a `.linkgraph`, runs it in the scene and exports
  it back;
- the call `set-graph` (`Link/Specs/Channels.md` §4.1), by which that
  window sends a graph back to its route: refused to a peer that is no
  tool, until the hub's user presses *Accept graphs from tools* in the
  hub's window (`--accept-graphs` for a headless hub), and when the
  graph has an error or was changed in the hub meanwhile;
- in the hub's window, *Import* beside a route whose graph file is
  newer, routes that wait told apart from errors, warnings, and the
  versions of the peers;
- the tutorial rewritten on the window, its files read by the test
  `Link/Hub/channels/tests/tutorial.rs`.

What Phase 4 measured is in §25.14, what Phase 5 did in §26.6 and
§26.9, with the twenty-two scenes of phases 1 to 4 checked against the
release hub of 0.4. What they left, and the judgement of each, are in `Docs/Link/Backlog.md`. Rust is built
with `cargo` from `Link/`. `Link/hub.sh` builds and starts the hub (`--help`); on the Mac `Link/hub` would be the folder `Link/Hub`. Phase 1 was built on Windows (rustup,
installed through `winget` on 2026-12-17; in Git Bash put
`~/.cargo/bin` on the `PATH`). Since 2026-12-18 the development
machine is a Mac (Apple silicon, macOS 15) with Ableton Live 11 Suite
on it, which an agent may open and close. Unity 6000.7.0f1, CMake and
uv are installed there, and Rust since the plan's M0 (rustup, with
`~/.cargo/env` sourced by `~/.zshenv`); the Unity CLI there is
`~/.unity/bin/unity`, and the
instructions of `Unity/AGENTS.md` for running the Editor are still
those of Windows.

`Docs/MIDI` was started in this structure the same day, when the owner
decided that MIDI, MPE and MIDI 2.0 are handled in packages made for
that, bridged to Control Channels, and that MIDI is a section of its
own. Its Phase 1 was built and finished the same day, at the owner's
request; its plan and log are in
`Docs/MIDI/Done/Phase1-NotesAndChannelsBridge.md`. It built
`com.sonosthesia.midi` (messages as UMP words, inputs and outputs,
notes with MPE; it depends on nothing), `com.sonosthesia.midi.channels`
(the bridge: the `note` schema, the note source and the note output
that Control Channels had planned for its Phase 4 as
`com.sonosthesia.channels.midi`; that section's documents still
describe the earlier plan) and `com.sonosthesia.midi.rtmidi` (local
ports over RtMidi), with five scenes in `Unity/Assets/Scenes/MIDI`. No
channels or sound package was changed for it. The package names and
the plan's defaults are unconfirmed (`Docs/MIDI/Backlog.md` §2). No
phase is in progress; Phase 2 (MIDI 2.0) has no plan. Link's Unity
client can now be built on the core package.

`Docs/VirtualInstrument` was started in this structure on 2026-12-19,
at the owner's request, from the owner's brief
(`Docs/VirtualInstrument/Done/Ideas.md`; the folder was first spelled
`VirtualIntrument`) and the owner's answers of that day: fine,
expressive control of the sound engine from touches and collisions,
aimed at VR with hands and controllers. Its package is
`com.sonosthesia.instrument` (the owner confirmed the name), in
assemblies of its own that depend on the channels core, the
interaction package and the sound engine; none of them depends on it. The owner decided that
what it needs of the other two sections is built in them first, so
three plans were written that day:
`Docs/Sound/Phase6-PerNoteShapeAndDirectControl.md` (a note that
carries stage factors for every envelope, on the wavetable instrument
and the subtractive synth; absolute per-voice values; streams without
their interval of delay; built and finished the same day at the
owner's request, its defaults confirmed at its play checkpoint, the
scene `ShapePlay`; its plan and log, with a hand-over note for Virtual
Instrument in §9.4, are now `Docs/Sound/Done/Phase6-PerNoteShapeAndDirectControl.md`),
`Docs/ControlChannels/Done/Phase6-ContactDetail.md`
(incidence, speeds, mass, momentum, authored sharpness and hardness,
depth, slide, twist and the parting speed in the `collision` and
`touch` schemas; numbered 6 so that that section's phases 4 and 5 keep
their numbers) and `Docs/VirtualInstrument/Phase1-ContactsToNotes.md`,
now `Docs/VirtualInstrument/Done/Phase1-ContactsToNotes.md`
(a `gesture` channel of ten fields between a contact and a note, a
mapping asset, a response per patch, the consumer that plays the
wavetable instrument, four scenes of primitives moved by physics and
scripts in the Editor, with no headset and no part for Control
Signals). The first two are prerequisites of the third. The Control
Channels plan was built and finished on 2026-12-19 at the owner's
word. The Virtual Instrument plan was built and finished the same
day, at the owner's request, its defaults taken as written and
unconfirmed (summary and hand-over at the top of its §9): the
package, the gesture schema and map, the mapping's Inspector, the
response, the consumer, takes and the measuring harness, four
patches, the four scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase1`,
and the delay, cost and allocation measured; tests in
`Sonosthesia.Instrument.Tests.EditMode` and
`Sonosthesia.VirtualInstrument.SceneTests`. The owner passed its
checkpoints 1a and 1b (its §9.8, §9.9); the owner's judgement of the
phase is in `Docs/VirtualInstrument/Backlog.md` §1. Each of
the three names
checkpoints where the agent stops for the owner to listen
or look. Its Phase 2, Pitched Layouts (tools in the Editor that make
and arrange many objects playing one instrument, each with a pitch
written as a note number, a note name, a frequency, a ratio or a
degree of a scale; tunings and scales as data; arrangements as a
keyboard, a harp, a grid, a ring, a spiral, a dome or by hand; built
so that a layout can later be edited in VR), written on 2026-12-19,
was built and finished on 2026-12-20 at the owner's request, its
defaults taken as written and unconfirmed; its plan and log are in
`Docs/VirtualInstrument/Done/Phase2-PitchedLayouts.md` (summary at the
top of §9). The owner passed its Checkpoint 2a ("Checked scenes, all
ok") and asked for the phase to be completed, so Checkpoint 2b and the
judgement of the phase are owner's checks in
`Docs/VirtualInstrument/Backlog.md` §1. It built the assemblies
`Sonosthesia.Instrument.Pitch` (no engine; `com.sonosthesia.pitch`
and `com.sonosthesia.json` only),
`Sonosthesia.Instrument.Layout` (no sound, Link or MIDI) and
`Sonosthesia.Instrument.Layout.Editor`; the library and the eight
presets in the package's `PitchLibrary/`; the Inspector, the Scene
view's tools and the window *Pitched Layouts*; and four scenes in
`Unity/Assets/Scenes/VirtualInstrument/Phase2`. The owner decided on
2026-12-19 that the pitch component and the pitched schemas are
Control Channels', that pitch theory is in an assembly with no
dependencies inside `com.sonosthesia.instrument`, and that the
layout's assembly does not refer to the sound engine. What it found
for Control Channels (a speculative contact that begins a collision
stream with no impulse, the touch step measured) is in that section's
backlog. Its Phase 3, Shaping Layouts
(`Docs/VirtualInstrument/Done/Phase3-ShapingLayouts.md`, summary at the
top of its §9: a layout that follows its properties in Edit Mode and
Play Mode, handles for the size and shape of its objects, no z-fighting,
and arrangements along one Bézier curve or between two), written on
2026-12-23, was built and finished on 2026-12-26 at the owner's request,
its defaults taken as written and unconfirmed. The owner passed its two
checkpoints; the judgement of the phase is in
`Docs/VirtualInstrument/Backlog.md` §1. Since 2026-12-24, at the owner's
request, a layout's curves can be splines of Unity's Splines package,
`com.unity.splines` (`Docs/VirtualInstrument/Design.md` §13.8 to
§13.15). It has three scenes in
`Unity/Assets/Scenes/VirtualInstrument/Phase3`. A field added to
`LayoutDefinition` raises `PitchedLayout.HashRule`, unless it is the
block of a new arrangement. Its Phase 4, Sound As Channels
(`Docs/VirtualInstrument/Done/Phase4-SoundAsChannels.md`, summary and
hand-over at the top of its §10: a voice channel and
a shared channel for every synthesizer, with a common vocabulary), was
written on 2026-12-25 and built and finished on 2026-12-26, at the
owner's request. The owner passed its two checkpoints, confirmed its
defaults and judged it a good basis for mapping touches and collisions to
synths, to be used in VR next; instruments drawn as graphs stay out of it.
The same day the owner had the older way from a gesture to a synth
removed (`GestureVoices` and `GestureResponse`, which documents in `Done/`
still name), and every scene that used it was moved: **a channel plays a
synth through a `SoundMap` and a `VoicePlayer`, and in no other way**
(`Docs/VirtualInstrument/Design.md` §7, §8). Phase 4
changed the sound engine. It built rest values and contributions, signed macros and macros per
voice in the sound engine, the seven words in the factory patches, the package
`com.sonosthesia.sound.channels`, its Inspectors, one mapping for every instrument, four
scenes in `Unity/Assets/Scenes/VirtualInstrument/Phase4` and the section's
first tutorial, `Docs/VirtualInstrument/Tutorials/PlayASynthFromAChannel.md`
(`Docs/VirtualInstrument/Design.md` §14, §15). No Virtual Instrument phase is
in progress. Hands and
controllers on a PC VR headset run from a Windows machine, first
chosen as Phase 2, is postponed and has no number or plan.

`Docs/ReactiveGeometry` Phase 9, Touches Seen and Heard, was planned
on 2026-12-20 at the owner's request, its decisions confirmed by the
owner the same day, and built and finished the same day; its plan and
log are in `Docs/ReactiveGeometry/Done/Phase9-TouchesSeenAndHeard.md`
(summary at the top of its §9). It fixed the jagged ripples of touched
membranes (two settings of the surface wave, the contact scenes'
shading), measured a capacity frontier of membrane size and sphere
count (the sphere cap raised to 1,024), reads touches back to the CPU
in procgeo (asynchronously, only while a script listens: the one
exception to "nothing is read back per frame"), and added the bridge
`com.sonosthesia.procgeo.channels` (the `surfaceTouch` schema, a source
and a pitch source; on procgeo and the channels core only) and four
scenes in `Unity/Assets/Scenes/ReactiveGeometry/Phase9` that play a
note per touch through Virtual Instrument's gesture map. It changed
nothing in the channels, interaction, instrument, sound or signals
packages; the scale adapter from a Virtual Instrument pitch set is in
its scenes' assembly, and whether it belongs in a package is the
owner's decision (`Docs/ReactiveGeometry/Backlog.md` §2). No Reactive
Geometry phase is in progress.

`Docs/Visuals` was started in this structure on 2026-12-24, at the
owner's request: effects made with Unity's Visual Effect Graph and
Shader Graph, driven by signals and by touch, pointer and collision
channels, with an aesthetic aim. Its package is
`com.sonosthesia.visuals`, one package with an assembly for signals and
one for channels that do not refer to each other; this dependency on two
other areas is the owner's decision. Its Phase 1, Driven Samples
(fifteen of Unity's examples given controls, events and points and
otherwise as shipped, a scene each), was built and finished the same day
at the owner's request, its defaults taken as written and unconfirmed;
its plan and log are in `Docs/Visuals/Done/Phase1-DrivenSamples.md`
(summary at the top of §9). The owner answered its checkpoint: drums
reach the light of an effect through triggered envelopes over a dark
floor, so that silence is seen (`Docs/Visuals/Design.md` §13). It built
the package, the tool that copies and opens Unity's samples, and fifteen
scenes in `Unity/Assets/Scenes/Visuals/Phase1`; at rest each opened
sample is Unity's, by test. The owner's judgement of the phase, with the
sound on, is in `Docs/Visuals/Backlog.md` §1. No Visuals phase is in
progress.

`Docs/XRInteraction` was started again in this structure on 2026-12-24,
at the owner's request (the brief is in its `Done/Ideas.md`; its earlier
single page, which planned hands as a source of Control Signals, is
`Done/Preliminary.md`): interacting through touch channels, grabbing and
arranging objects and instrument layouts, a selected object, and a UI
Toolkit panel in the world. Its Phase 1, Handles and Layouts
(`Docs/XRInteraction/Phase1-HandlesAndLayouts.md`: the XR Interaction
Toolkit installed, whether an agent can work without a headset, basic
handles, an edit mode for layouts, a panel for scale and tuning), is
**in progress** since that day, at the owner's request; its defaults D1
to D18 are unconfirmed. Its stages A to D are built (M0 to M8: the
Toolkit 3.7.0, the rig, two modes, selection, undo, movable objects,
instruments moved and reshaped by their handles, a panel in the world
with an instrument's tuning, scale, root and range, and three scenes in
`Unity/Assets/Scenes/XRInteraction/Phase1`). The owner passed its
Checkpoints 1a and 1b. **M9, a headset on the Windows machine, is made
ready and not run** (the plan's §10.6); M10 and M11 (the measurements,
the close) follow. An agent can work on it without a headset, by a script that moves simulated controllers
(`Docs/XRInteraction/Design.md` §9); a press on a panel needs Unity to
have the focus. The owner decided the same day that the Toolkit's
simulator is the main way of working and the only simulator used, with a
Quest 2 or 3 over Quest Link (Meta's, not this repository's Link) as the
headset for now; that the system stays compatible with any headset as
far as OpenXR and the Toolkit allow, so no maker's SDK; and that
creating, editing and saving environments comes later. It has two
packages, `com.sonosthesia.xr` and `com.sonosthesia.xr.instrument`; no
other package refers to them, and XR still never starts by itself.

`Docs/Stubs` holds the original briefs and is not maintained.

Every section's code is in the one Unity project, `Unity/`, except the
parts of Link that are not Unity's, which are under `Link/`. Say which
packages and asset folders a section owns where it describes the code;
`Unity/AGENTS.md` has the whole layout.

## Housekeeping

- **Git.** Work happens on `dev`. Commit or push only when asked.
- **Unity `.meta` files.** Commit them with their files and delete them
  with their files. Documents under `Docs/` have none.
- **Keep the computer awake and unlocked during long runs** (test suites,
  measurements, builds, a phase built in one go). On a sleeping or locked
  machine the Editor stalls, and live tests fail on late events or measure
  the wrong thing. The owner asked for this on 2026-12-25.
  - On the Mac, run the command under `caffeinate -dims <command>`, or for
    a whole session start `caffeinate -dimsu -t <seconds>` in the
    background and stop it at the end. `-d` keeps the display on, which is
    what keeps the screen from locking by itself; `-t` makes sure it ends.
  - Check before a long run and again when live tests fail: on the Mac the
    screen is locked when `ioreg -n Root -d1 | grep CGSSessionScreenIsLocked`
    prints a line ending in `Yes`; on Windows, when a `LogonUI` process
    runs.
  - An agent cannot unlock a machine. If it is locked, say so, do the work
    that needs no live audio, and mark the results of live tests as
    locked. Do not change the system's energy or lock settings.
