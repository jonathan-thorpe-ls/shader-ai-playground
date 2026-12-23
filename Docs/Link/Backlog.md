# Link - Backlog

No phase is in progress. [Phase 4](Done/Phase4-MappingGraphs.md)
(mapping graphs) was built and finished on 2026-12-22 and 23, through
its two checkpoints, which the owner passed; its plan and log are in
`Done/`, its summary at the top of its §9. Phases 5 to 7 have no plan.

The work proposed for Link and the candidates after it, highest
priority first. When an item is taken up it moves into a phase plan and
leaves this file; when a phase finishes, what it left open is added
here.

Written on 2026-12-17, the day the section started. Updated on
2026-12-18, when [Phase 1](Done/Phase1-HubAndUnityClient.md) finished,
and on 2026-12-19, when [Phase 2](Done/Phase2-AbletonLive.md)
finished, and again the same day, when
[Phase 3](Done/Phase3-ChannelsAndRouting.md) finished (control
channels shared with the hub, routes and mappings, notes from
contacts), and on 2026-12-22, when the plan of
[Phase 4](Done/Phase4-MappingGraphs.md) (mapping graphs) was written at the
owner's request, and started the same day at the owner's word, and
on 2026-12-23, when Phase 4 finished (mapping graphs in the hub, its
window and Unity), and the same day with what the first
[tutorial](Tutorials/ChannelsAndMappings.md) found (§1, §2, §5, §8). The owner passed Phase 3's
checkpoint 1 and asked for the phase to be completed without waiting
at its checkpoint 2, whose checks are the first row of §1. The owner
numbered that phase 3, so the phases this file called 3 to 5 until
then became 4 to 6, and since the owner asked for mapping graphs as
Phase 4 they are 5 to 7; [Done](Done/) keeps the earlier numbers.
Sources: "Brief" is [Done/Ideas.md](Done/Ideas.md); "Design" is
[Design.md](Design.md); "Protocol" is
[the specification](../../Link/Specs/Protocol.md); "P1" is the plan
and log of [Phase 1](Done/Phase1-HubAndUnityClient.md); "P2" is the
plan and log of [Phase 2](Done/Phase2-AbletonLive.md); "P3" is the
plan and log of [Phase 3](Done/Phase3-ChannelsAndRouting.md); "P4" is
the plan of [Phase 4](Done/Phase4-MappingGraphs.md).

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

The plan of Phase 1 listed its checks in its §7, and the milestone that
named one added it here; all are still open. The three asked before
M0 (may the phase start, the defaults D1 to D21, the Rust toolchain)
were answered on 2026-12-17: yes, accepted as proposed, and rustup
through `winget`.

The work moved to a Mac on 2026-12-18. The checks of Phase 1 below
were written for the Windows machine; where the Mac changes one, the
plan of Phase 2 says so (its §7). The first rows are Phase 4's, from
its M11 and M13 (its two checkpoints were passed). Then come Phase 3's rows: checks
of what it built (its checkpoint 1 was passed on 2026-12-19; its
checkpoint 2 was not held, at the owner's request). The checks of
Phase 2 follow, the most useful first; its milestones added them at
its close.

| From | Check |
| --- | --- |
| Tutorial, 2026-12-23 | **Follow the first tutorial by hand** ([Channels, the hub and mappings](Tutorials/ChannelsAndMappings.md)): an agent cannot click the hub's window or Unity's Inspectors, so its §5 to §7 (the window: *New*, *Watch*, making a route, a Remap and a Gradient, *Save as…*, *Export…*) were written from the window's source and checked through a session file, and its Inspector steps through serialized fields (its §11). Correct what differs, and say whether its §12 names the frictions that matter |
| P4, M13 | **Judge the phase**: is the graph the right place for mappings, in the hub and in a scene; should the gesture map of Virtual Instrument and *Map* of Control Channels become graphs; should the channels graph of Control Channels (its Design §14) be planned on this ([P4](Done/Phase4-MappingGraphs.md) §7, §9.0) |
| P4, M11 | **Read the measurements** ([Design](Design.md) §25.14): is a graph cheap enough in a scene to replace a chain of operations. A step of `LinkGraphMap` costs 6 to 15 % more than *Map* doing the same four things; Unity's engine was measured in the Editor's Mono (Debug and Release code), not in a player's IL2CPP |
| P3, M12 | **Checkpoint 2, not waited for** (the owner asked on 2026-12-19 for the phase to be completed). Load the session of `5 Touch To MPE` in the hub and play the scene into a synth that understands MPE on `Link Notes`, and into an instrument of Live (*MIDI From*: `Link Notes`, MPE on for that input): does a touch feel like a key; do the bend, slide and pressure of a finger sound as meant. Then `6 Strikes To Notes`: does each bar play its pitch, and does the momentum sound right as velocity. Are the default mappings a good start (Channels.md §8.4), and is choosing the port simple. See whether Live lists `Link Notes` when the hub makes it while Live runs (spike S4, not run). Look at the *Notes* tab of the real window (Design §24.7) ([P3](Done/Phase3-ChannelsAndRouting.md) §7, §9.14) |
| P3, M14 | **The loop through Live, again.** `M15_TheDelaysThroughLive` failed its loop on 2026-12-19: Live passed none of the hub's notes on `Link Hub`. The cause was found on 2026-12-20: the hub's MIDI was stamped 0, which Live drops, with everything after it on that port ([Design](Design.md) §24.9); the hub now stamps with the host time. Run the test again through Live with `LINK_LIVE_HUB` set, or ask an agent to, and play `5 Touch To MPE` into an instrument of Live (*Track* on for `Link Notes`, *MPE* on for an MPE output, off for a plain one) ([P3](Done/Phase3-ChannelsAndRouting.md) §9.16; [Demos](Demos.md) §4) |
| P3, D32 to D38, O2 | **Say who writes the pitch** of the pitched schemas: Link's bridge does it (`LinkPitchOperation`, a second channel written from a contact one), as the plan said it would while O2 was unanswered; Control Channels Phase 7, built on 2026-12-20, moved it into the sources of that section (§4, *Retire `LinkPitch`*). And confirm or change the defaults D32 to D38 (§2) and the default mappings of contacts to notes (`defaults.rs`, Channels.md §8.4) |
| P3, M2 | Read the new chapter of `Protocol.md` (§16) and `Link/Specs/Channels.md`: is this what was meant by sharing a channel; are the keys of a description the ones wanted; is the hub session file one you would edit by hand ([P3](Done/Phase3-ChannelsAndRouting.md) §7) |
| P3, M5 | Open `1 Hub Directory` ([Demos](Demos.md) §5) in Play Mode with the hub, Live and a second client running (the mock, `link-probe` or a build of the scene): is everything that is connected there, with enough said of each; do the panel and the objects read as they should for a headset. Then `2 Shared Channels` with its session loaded (`link-hub --hub-session`): does each stroke come back beside itself |
| P3, M6 | Start the application (`link-hub-app`, Demos §2) with a peer or two connected: does the window look as the captures of `npm run capture` do (Design §24.7), and do its *Hub* and *Channels* tabs say what you want to know of each channel. The agent could start it here but not capture its window |
| P2, M16 | **Judge the phase**: is the source (the device with the Remote Script) the right one for Phases 5 and 6 (sound analysis and a session in space, numbered 3 and 4 when this was asked), and is their cut still right ([P2](Done/Phase2-AbletonLive.md) §9.0) |
| P2, M15 | Put the device and the Remote Script in a large set of your own, as a user would: does it connect, does Live keep its audio and its interface, and is what the scenes show readable |
| P2, M10 | Launch clips and move parameters of a real set from scene `1 Live Session` while it plays: is the delay acceptable; does Live stay as it should (undo, the set's saved state) |
| P2, M12 | Watch `2 Live Time` against Live's own metronome, at your buffer: does the beat fall where it is heard |
| P2, M6 | Read `Link/Specs/LiveSession.md`: is this the part of a session that matters, and are the commands the ones wanted first |
| P2, M2 | Read the hand-over note of M2 ([P2](Done/Phase2-AbletonLive.md) §9.5): is the way an agent works with Live acceptable, and are the acts left to you few enough. AbletonOSC, AbletonMCP and LinkSpike are still chosen in control-surface slots 2 to 4; they can be removed when no agent needs them |
| P2, M1 | Play `4 Pad To Synth` into an instrument of Live through the hub's port: does it play as an instrument should. Say whether `~/Library/Application Support/Sonosthesia/Link` is the right place for the hub's settings on the Mac |
| P2, M15 | The hub, the source and the Unity client on Windows, when a Windows machine with Live is at hand |
| P2, after M9 | **Install the Remote Script on your machine and say whether that is acceptable for users**: it is a folder in the User Library's `Remote Scripts` and a choice in a control-surface slot of Live's preferences, beside the device on the master track ([Design](Design.md) §21.4). An agent installed it on this Mac in slot 5 by writing `Preferences.cfg`; look at Live's preferences once to see it there |
| P2, M15 | Set Live's buffer back to what you use: the phase ended with it at 64 samples |
| P2, M9 | **Answered on 2026-12-19: "implement both remote script and device"**, and the buffer set to 512 for M10. Asked: how a large set's tree is observed, since a device alone cannot (Design §20.4). Built the same day: Design §21, [P2](Done/Phase2-AbletonLive.md) §9.15 |
| P2, M5 | **Answered on 2026-12-19: the device alone, as recommended.** Asked: choose the form of the source in Live from the comparison in [Design](Design.md) §19. Recommended: one Max for Live device, `js` with Max's `udpsend` for commands and state (A2), and `plugsync~` polled on the scheduler for time (B2), with no compiled external and no Node; a companion Remote Script left for later. The alternatives are listed in §19.1 |
| P1, M1 | Decide the loopback port on Windows (D18): loopMIDI, or the tools of Windows MIDI Services, whose service is installed without them. Install it if it is a driver: drivers are the owner's to install. Only the loop delay of scene 7 needs it ([P1](Done/Phase1-HubAndUnityClient.md) §9.3, S3) |
| P1, M2 | Read the specification (`Link/Specs/Protocol.md`). Is it what was meant by a compact binary format, and is `Link/Specs` laid out as wanted |
| P1, M5 | Play a MIDI keyboard into the hub and watch `2 MIDI Monitor` ([Demos](Demos.md)). Is the delay acceptable for the first cut. Measured with the hub's test pattern: [P1](Done/Phase1-HubAndUnityClient.md) §9.7 |
| P1, M8 | Use the hub's application ([Demos](Demos.md) §2): is the state of everything readable; are the switches where they should be; what is missing |
| P1, M7 and M8 | Let the hub on the network: answer the firewall prompt the first time a hub runs without `--local-only`, and on macOS 15 give Local Network permission to whatever starts it (System Settings, Privacy & Security, Local Network). A hub started from VS Code's terminal had none: only this machine could find it (Design §11). Then run the explicit test `Sonosthesia.Link.Tests.LinkHubEndToEndTests.M7_TheBrowserFindsTheRealHub` through the test runner (`--include-explicit true`), or ask an agent to. On 2026-12-19 its method, called in the Editor, passed every check; its report was not written |
| P1, M9 | Play `4 Pad To Synth` into a synthesizer that understands MPE, on the hub's first MIDI output ([Demos](Demos.md)): do the pitch, slide and pressure of each touch sound as meant. Play a keyboard into `3 Notes From The Hub`: does each note's object follow it |
| P1, M3 | The headless hub writes `%APPDATA%\Sonosthesia\Link\hub.json` (its name and id) at its first run, the spikes' runs included. Say whether that place is right |
| P1, M13 | Open the seven scenes of Phase 1, and the four of Phase 2 with Live and with the mock, in Play Mode with the hub running ([Demos](Demos.md)): are they readable, and does each show what it says. In `6 Mock Session`, click clips and drag bars. The tests drive them from code; no person has looked at them yet |
| P1, M13 | With a loopback port installed (above), open `7 Latency` with the hub opening that port both ways: does the loop row fill, and what does it read |
| P1, M14 | Run a build on another machine, and on a headset over Wi-Fi if one is at hand: is the hub found, and what are the delays. Phase 1 measured on one machine only ([Design](Design.md) §7.1) |
| P1, M15 | Judge the phase: is the hub the right heart for what comes next; is the cut of the later phases right ([Overview](Overview.md) §4) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §15.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| Where a reader of a tutorial puts what it makes | [Tutorial](Tutorials/ChannelsAndMappings.md) §2 | The first tutorial uses `Unity/Assets/Scratch/LinkTutorial`, `Link/Sessions` and `Link/Graphs`, and asks the reader to delete the files afterwards: nothing there is ignored by git. A folder such as `Unity/Assets/Scratch/` in `.gitignore` would spare that; it is a rule for every section, so the owner's |
| The defaults of the plan of Phase 4, D2 to D32, and its open questions O2 to O5: what a graph is and what a wire carries, the node types, the tick and the tail, the form of a range, a new document `Link/Specs/Graphs.md` with a catalogue file, the file `*.linkgraph.json` and the folder `Link/Graphs`, the assignment editor leaving the window, the window's own graph view, **a new package `com.sonosthesia.link.graph` on the channels core** (a dependency between areas), and who declares ranges in Unity | [P4](Done/Phase4-MappingGraphs.md) §2.2, §2.4 | The planner's, written on 2026-12-22. The owner fixed what its §2.1 lists, and answered O1 by starting the phase ("Implement Docs/Link/Phase4-MappingGraphs.md"). O2 to O5 were not answered, so their defaults were taken as written: ranges in Unity from a table of Link's (M7), the package `com.sonosthesia.link.graph` with Unity running graphs, the assignment editor gone from the window (done at M5), the other defaults standing. The phase was built on them ([P4](Done/Phase4-MappingGraphs.md) §9.0) |
| The defaults of Phase 3 that its answers called for, D32 to D38: the names of the pitched schemas (`pitchedTouch`, `pitchedCollision`, `pitchedPointer`), where their pitch is written, the keys of a peer's description, the rates, what a demand holds, the word "hub session" and its file, where the scene's elements live. D1 to D31 were accepted "as recommended" on 2026-12-19, with the owner's changes | [P3](Done/Phase3-ChannelsAndRouting.md) §2.2, §2.4 | The planner's, written on 2026-12-19 after the owner's answers. Among what the owner accepted: a new package `com.sonosthesia.link.channels`, **a dependency between areas** (Link and Control Channels); a second new document of the specification, `Link/Specs/Channels.md`; Preact in the hub's window, left to the planner |
| The defaults of Phase 2, D1 to D25 (D24, the device's way to the hub through a Live bridge in the hub, and D25, the device on the master track, were added at M5). The phase was started and finished at the owner's word, which the planner took as acceptance, as for Phase 1 | [P2](Done/Phase2-AbletonLive.md) §2.2 | The planner's, written on 2026-12-18. The owner fixed only what its §2.1 lists |
| A second document of the specification, `Link/Specs/LiveSession.md`, for the tree a Live source publishes | [P2](Done/Phase2-AbletonLive.md) D13 | The owner said the protocol goes in `Link/Specs`. The tree is a contract between the device, the mock and the scenes, so the planner put it there too. Written at M6, version 0.4 since M13 (a clip's notes) |
| Two defaults of Phase 1 changed while building | [P1](Done/Phase1-HubAndUnityClient.md) §9.3, §9.5; [Design](Design.md) §15.3 | The owner accepted D1 to D21 on 2026-12-17. Two took their fallbacks: D3, the hub on plain threads with a WebSocket layer of its own rather than tokio; D14, the Unity client's own WebSocket client over a socket, because Mono's cannot turn Nagle off and allocates on each message |
| How `Link/Specs` is laid out | [Protocol](../../Link/Specs/Protocol.md) | The owner said the protocol goes in `Link/Specs`. One file `Protocol.md` and a `Fixtures` folder are the planner's |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner fixed what Phase 1 holds. Phases 2 and 4 to 6 and their order are the planner's; the owner asked for Phase 3 and numbered it |
| "Hub" has two meanings in the repository | [Design](Design.md) §1 | The application here, and the component of Control Channels that declares channels. The documents say "channel hub" for the second where both appear |
| The mock's choices where Live was not measured | [Design](Design.md) §10 | Since Phase 2 M11 the mock follows LiveSession and what was measured in Live. Its own: a scene over an empty slot stops the track; a scene's tempo replaces the file's map until a start or the loop; a parameter's display after a change is `0.00`; a captured set that was playing plays on from where it was |

## 3. The phases planned

Phase 1 (the hub, the mock and the Unity client) was built and
finished on 2026-12-18; its plan and log are in
[Done](Done/Phase1-HubAndUnityClient.md). Its measurements did not call
for a UDP lane on one machine (Phase 7); across a network they are not
taken yet (§5). Phase 2 (Ableton Live) was built and finished on
2026-12-19; its plan and log are in [Done](Done/Phase2-AbletonLive.md),
its summary at the top of its §9. Its source is a Max for Live device
with a Remote Script beside it. Phase 3 (channels, routes and notes) was
built and finished on 2026-12-19; its plan and log are in
[Done](Done/Phase3-ChannelsAndRouting.md), its summary at the top of
its §9. The plan of Phase 4 (mapping graphs) was written on
2026-12-22 and started the same day; it was built and finished on
2026-12-23, its plan and log in [Done](Done/Phase4-MappingGraphs.md),
its summary at the top of its §9. Phases 5 to 7 have no plan.

| # | Item | State |
| --- | --- | --- |
| 5 | **Phase 5: Sound analysis.** No plan. Analysis of any track in real time inside Live (energy by band, peaks, measures in time and in spectrum) published as feeds; a bridge to Control Signals so that the values drive graphs and slots | After Phase 2. The feed kind for a stream of values at a fixed rate is not designed |
| 6 | **Phase 6: A session in space.** No plan. An immersive view of the session built on the state mirror, with elements that send commands as a Push would | After Phase 2. It meets XR Interaction and Control Channels |
| 7 | **Phase 7: Wider protocols.** No plan. MIDI 2.0 messages through the hub, with the MIDI section reading them; OSC ports in the hub; a UDP lane beside WebSocket if the measurements of Phase 1 call for one | After Phase 1; each part can be taken alone |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **Retire `LinkPitch` and `LinkPitchOperation`** (written by Control Channels Phase 7 at its close, 2026-12-20) | Control Channels Phase 7 made the pitched schemas the channels core's (`ChannelSchemas.PitchedPointer`, `PitchedCollision`, `PitchedTouch`, the same names and fields as `Link/Specs/Channels.md` §2), gave a target its pitch with `ContactPitch` (interaction package), and has the pointer, collision and touch sources write `pitch` at each begin on a channel of a pitched schema. In the same change `LinkPitchedSchemas` was made to hand back the core's schemas and register nothing; nothing else of Link's was touched, and `LinkPitch` and `LinkPitchOperation` work as before (the bridge's tests and Link's scene tests pass). To retire them: in scenes 5 to 7 of Phase 3, declare the sources' channels of the pitched schemas, put a `ContactPitch` where each `LinkPitch` is, drop the operation and the plain channel (one channel and a frame less per contact), build the scenes and their hub sessions again, then remove the two classes, and `LinkPitchedSchemas` if nothing needs its names. [Design](Design.md) §24.9 still says the bridge registers the schemas and writes the pitch | [Control Channels Phase 7](../ControlChannels/Done/Phase7-PitchedContacts.md) §5.4 |
| **Notes heard** | Phase 3's notes were checked as bytes on a scripted port and on a virtual one, never played by an instrument (§1, first row). If the defaults sound wrong, the default mappings (`defaults.rs`) and scene 6's least length (80 ms) are where to start | P3 §9.0 |
| **A bridge to Control Signals**: musical time as a clock for graphs, a state value as a signal | Phase 5 needs it for analysis; musical time could come sooner. Musical time as an input of a mapping graph is left out of Phase 4 (P4 §1) | Brief |
| **Hub MIDI to the synthesizer** on the audio thread's own path, not once per frame | The client offers events on its receive thread for this ([Design](Design.md) §7). The consumer is the MIDI section's candidate, and the dependency is for the owner to decide. It gives the section a delay that can be heard | Brief; offered for Phase 1 and not chosen |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| Declared ranges on the ports of Unity's graph editor | The window shows a field's declared range on its port and draws the live value as a bar within it. Graph Toolkit's editor shows ranges only in the text of the Source's and Destination's fields, and a port's tooltip says nothing of them. Done-when 6 of Phase 4 is half met there. The range of an output port is the graph's to work out (the hub's `GraphPortSummary` does it), so Unity's editor could read it from `LinkCompiledGraph.Ports` and show it in the port's name or as a preview's bar | P4 §9.0 |
| The cost of a graph in a player | Unity's engine was measured in the Editor's Mono, Debug and Release code (Design §25.14), not in a player's IL2CPP or on a headset. Measure `LinkGraphCostTests`' two cases in a development build before a scene leans on many graphs | P4 M11 |
| The mouse in `2 Tracked Touch` | The plan's scene had touch volumes held by scripted fingers and the mouse; only the scripted fingers touch the volume. A touch actor that follows the mouse over the volume, at a depth the wheel sets, would let a person play the tracked envelope | P4 M10 |
| Phase 4's sessions share Phase 3's numbers | `Link/Sessions` holds `2 Tracked Touch` beside `2 Shared Channels`, and so on. A prefix of the phase (or a folder a phase) would tell them apart in the window's *Open…* | P4 M10 |
| `glow` declares no ranges | Phase 3's scene schema `glow` (`LinkGlowSchema`) registers no ranges in `LinkSchemaRanges`, so a remap into it takes its output range in the graph. Phase 4's `centredPointer` shows how | P4 M7 |
| **A graph's schemas told against the registered ones** | A `.linkgraph` holds its Source's and Destination's schemas as text and is checked against them; a schema registered later with other fields is not told field by field in the editor (a `LinkGraphMap` tells it against its channels, in `GraphErrors`). A check against the registered schema of the same name, with the fields that differ, was planned (§5.10 of the plan) and not built | Phase 4 M9 |
| **Options shown by `when`** | The editor shows every option of a node; the catalogue's `when` names the option that makes one matter (a curve's exponent with the shape `power`). Graph Toolkit redefines a node's options when one changes, so hiding them is possible | Phase 4 M9 |
| **A first Remap that works on a simple channel** | A Remap or a Curve takes its input range as *declared* by default, and a channel made of `empty` and added fields declares none: the first node a newcomer adds reports `no-range` until *declared* is unticked. Fall back to 0 to 1 (with a warning, not an error) when the field declares nothing, or make a new node's `in` typed when what feeds it has no range; and consider ranges on a channel hub's row, which is Control Channels' (§8) | [Tutorial](Tutorials/ChannelsAndMappings.md) §12 |
| A route's graph sent to a scene, and back | The same graph is made twice, in the window and in Unity, or carried through *Export…* and *Import Mapping Graph…* by hand. The two editors also label the same option differently (`in` with *declared*; *In Declared* and *In*) | [Tutorial](Tutorials/ChannelsAndMappings.md) §12 |
| Routes without the window | A headless hub takes no command that adds or changes a route: it comes from the window or from a session file written by hand, whose ends must spell their schemas field by field before `link-graph check` will check it. A `link-graph` command that writes a route for two named schemas (as `LinkGraph.NewFor` does), or a check that takes known schemas by name, would do | [Tutorial](Tutorials/ChannelsAndMappings.md) §12 |
| The small frictions of a first share | A new row of *Link Channel Shares* has no access chosen (an error until it is); a hub started with `--local-only` is not advertised, so the connection's default *First Found* never finds it; the window opens its last session, whose routes show errors against another scene | [Tutorial](Tutorials/ChannelsAndMappings.md) §12 |
| `hub.sh build` and the tools | It builds the window, the headless hub and the mock, not `link-probe` or `link-graph`. A `link-probe` built before protocol 0.3 connected and shared a `pointer` channel with no ranges, and nothing said it was old. Build the tools too, and have a peer's protocol version shown in the *Hub* tab. The probe's scripted `position.x` also runs from -0.5 to 0.5, outside the 0 to 1 that `pointer` declares | [Tutorial](Tutorials/ChannelsAndMappings.md) §12 |
| A UDP lane for events | If the measurements show WebSocket stalling on Wi-Fi. Notes must not be lost: it needs its own repeat or acknowledgement for note-offs | Owner's decision on transport |
| Ableton Link as a source of musical time | The hub joins an Ableton Link session and publishes its tempo and beat. The library is C++ under the GPL or a paid licence **[memory]**, so the licence is the owner's question before any code | Design §8 |
| OSC ports | Offered for Phase 1 and not chosen. Needed for workstations and tools that speak OSC and not Max for Live | Brief |
| The hub sends MIDI clock from a time feed | So that hardware follows Live's tempo through the hub | Design §8 |
| A headset on Wi-Fi | Discovery on Android (the multicast lock) and the delays there, if Phase 1 could not test it | P1 S2, M14 |
| The delays from a player build, and across a network | Phase 1 measured in the Editor (Debug code) on one machine ([Design](Design.md) §7.1). A Windows player in release and a second machine on the same network would give the numbers a user meets; the frame still dominates | P1 M14 |
| The loop delay of record | Scene 7 measures it once a loopback port is installed (§1); then add it to [Design](Design.md) §7.1. On the Mac, Phase 2 takes this up at its M1: the hub makes virtual ports there, so no driver is needed | P1 M13, M14; P2 D4 |
| A device that carries a track's MIDI to and from the hub | A Max for Live MIDI effect on a track: the track's notes become an events feed, and a scene plays the track's instrument through a feed, with no MIDI port between Live and the hub. 1.x sent notes with their track's name. Found while planning Phase 2 and left out of it; it needs that phase's device and its spike on the path | P2 §1; Design §16 |
| The device's part for the Remote Script | The user's choice of a part in the device (`source/part`) does not reach the script, which publishes `all`; clients' interest still narrows what is walked. Pass the part from the device through the bridge to the script | P2 §9.15; Design §21.4 |
| Commands through the Remote Script alone, measured | Built and tested on the fake Live; not driven in Live. They wait for the script's tick (about 100 ms), so `link-bench commands` with the device removed would give the number | P2 §9.15 |
| The device alone at the three sizes again, at 512 samples and in a fresh Live | The device's M9 figures were taken at 64 samples in a Live open three hours, the script's at 512 in a fresh one (Design §21.3). Times differ by far more than that, but the CPU figures are not comparable as they stand. M15 did not take it: a large set uses the script | P2 §9.15, §9.20 |
| Live's own segments half a millisecond late | A fresh segment (a jump, a tempo or signature change) starts at one pair's arrival, not on the line of the earliest arrivals: Live's segment came 0.43–0.68 ms after the announced time, and the line's corrections bring it back within a second. Start a fresh segment at the arrival less the pairs' usual lateness | P2 §9.17; Design §20.7 |
| Where a playing clip started, for a client that joins later | `start_beat` holds only while a clip is triggered, so a client that joins while it plays cannot place its notes in time. Keeping `start_beat` while the clip plays would answer it: first measure what a jump of the song's position does to a playing clip in Live (LiveSession §9, point 9) | P2 §9.18 |
| The device's notes in Live | Tested on the device's fake only: with the Remote Script present the device tells no tree. Check them with the script taken out of its slot, at the same time as the device alone is measured again | P2 §9.18 |
| **The offset to Live's output at every buffer size** | The bridge publishes the buffer plus 1.14 ms, measured at 512 samples. At 64 samples notes reach the hub the buffer plus 1.57 ms after their beat, steadily (spread 0.1 ms), so they land 0.43 ms late and M12's test (0.5 ms) was met in one run of two. Measure at 128, 256 and 1024 with `link-bench beats` to find how the constant goes with the buffer, or let the bridge learn it from a loop through Live | P2 §9.21; Design §23.2 |
| The hub's panel: counts updated in place | The panel makes its rows again whole when `hub/state` changes: 0.48 ms and 38.9 KB with four peers in the Editor. The hub writes its counts (streams of a channel or a route) up to four times a second, so while streams flow that is about 2 ms and 156 KB of garbage a second. Set the counts' labels in place and make rows only when peers, channels or routes change, before a headset runs it | P3 M5, S5; Design §24.6 |
| Flaky timings in a full `cargo test --workspace` | Each full run at Phase 3's close failed one timing test, never the same: the virtual ports seen by another program (its wait raised from 2 s to 5 s) and the clock test of Phase 1 (§6). Each passed alone, three times. At Phase 4 M10 (2026-12-22, the Unity Editor open beside them) a full run failed the clock test, and an earlier one `time_pairs_become_segments_on_the_hub_clock`; alone, the clock test failed once in three, and at the close of Phase 4 once in six (a note 0.021 beats from its eighth note, against 0.02). Run the timing tests in a group of their own, one at a time, or give their waits the load they meet | P3 §9.15 |
| The hub's own delay of a note | `notes/<name>/delay` measures from a note-on's record time to its bytes given to the port's writer: it holds the client's clock offset and, in a scene, the wait of a contact in the frame, so the hub showed 7.6 to 8.9 ms where the hub's own part was 0.10 ms in process (Design §24.10). Show the hub's part apart, from the frame's arrival, beside the whole | P3 M13 |
| The hub reads the ports its note outputs make | A note output that makes a port (`Link Notes`) makes a source that the hub, which opens every input by default, then opens as an input: what it plays comes back as the feed `midi/in/Link Notes`, sent to any client reading `midi/in/*`. Leave out of the inputs the ports the hub made, as it does for its own `Link Hub` | Seen on 2026-12-19 |
| A route's delay in the window | The plan (§5.7) shows each route's delay in the *Routes* tab; the core measures delays per peer, not per route, so the tab shows none. Measure from a source record's stamp to the destination's frame queued, per route, as the hub delay is measured for MIDI | P3 M8 |
| Approval of peers | A new peer waits until the user allows it in the hub; remembered per peer. The owner accepted no approval for now | Design §3.6 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| The panel's letters lost in a long Editor session | During M9 of Phase 3 the panel of every Phase 3 scene was captured in Play Mode with most of its letters missing (four runs of eight, scenes 1 to 4 alike), in the Editor open since the morning that had drawn it whole an hour before; the `TextMesh` captions were whole. Clearing the in-memory dynamic font assets that UI Toolkit makes at run time (`FontAsset.ClearFontAssetData`, those with no asset path) and a domain reload gave the letters back each time ([P3](Done/Phase3-ChannelsAndRouting.md) §9.9). Not seen in a fresh Editor. Watch whether a player build or a fresh Editor ever does it; if so, give the theme a font asset of its own | P3 M9 |
| Analyzer warnings of the graph core | Unity 6.7 warns (UAL0010, UAL0013) that the static fields of `LinkGraphCatalogue`, `LinkGraphMath` and `LinkSchemaRanges` need an `AutoStaticsCleanup` or `NoAutoStaticsCleanup` attribute. The assembly `Sonosthesia.Link.Graph` has no engine references, so it cannot take the attribute. Warnings, not errors. Either let the core refer to the one assembly that holds the attribute, or keep the statics behind an instance the channels assembly owns ([P4](Done/Phase4-MappingGraphs.md) §9.13) | P4 M12 |
| The hub speaks RTP-MIDI or Network MIDI 2.0 as a kind of port | An instrument or a workstation on another machine reaches the hub with no software of ours | Design §15.2 |
| State changes decoded without allocating | The client decodes state frames through objects: about 300 B for each value changed (Design §7.1, M14). Not on a message's path, so rule 9 allows it; a session whose values change many times a second (a mixer's meters published as state) would make garbage. Decode changes into the mirror's nodes directly | P1 M14 |
| A hub that keeps up with more than 65,000 frames a second to one client | At 100,000 messages a second, one a frame, the hub dropped for a client reading on the same machine (Design §7.1). A MIDI port gives about 11,000; analysis feeds in Phase 5 may give more. Batching several messages in a frame when a queue grows would raise it | P1 M14 |
| The hub's MIDI clock test under load | `the_test_pattern_sends_clock_that_the_follower_turns_into_time` read a tempo of 117.9 once while Live played a large set beside it, and failed again at M13 while the headless hub spun a core (since fixed); it passed alone each time. Make its tolerance follow the load, or mark the run | P2 §9.17 |
| `adstatus` in the device | It answers nothing inside Live, so the device publishes no buffer of its own; the bridge reads it from the time pairs instead (Design §20.7). Remove it, or find what Max for Live needs | P2 §9.17 |
| Live 12 and Max 9 | Phase 2 is built on Live 11.3.22 with Max 8.5.6. Max 9 brings a newer JavaScript engine for the Live API **[memory]**, and Live 12 more of the Live Object Model; the source is checked there and may be made simpler | P2 D22 |
| A source made to be given to others | Phase 2's source lives in the repository and is installed from it. Packaged for others it would be a frozen device with everything inside, an installer for a Remote Script, or an external built and signed for each system, as the choice of Phase 2 has it | P2 §1 |
| Recording and replaying what passed through the hub | A recorded session replaces a performer for tests and demos; the fixtures are the same idea in small | |
| The hub's interface in a browser on another machine | A tablet beside the performer | Design §17 |
| A client for Unreal, then Godot | Written from the specification and the fixtures, with the features of the Unity packages | Brief |
| Other workstations with their own extensions | Bitwig, Reaper: what Max for Live does for Live | Brief |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- **MessagePack on the wire, as 1.x did**, or a schema with generated
  code. Both were offered on 2026-12-17; the owner chose a
  specification of the section's own ([Design](Design.md) §15.1).
- **UDP only, or raw TCP**, as the first transport. Offered and not
  chosen.
- **The hub in C# sharing code with Unity, in C++ with JUCE, or in
  Electron.** Offered and not chosen.
- **A beacon of our own for discovery**, in place of DNS-SD or beside
  it. Offered and not chosen.
- **The mock in TypeScript on Node**, so that its protocol code could
  serve the Max for Live patches. The owner said the mock is a
  development tool in whatever is easiest; the planner chose Rust.
- **MIDI, MPE and a bridge to Control Channels inside this section.**
  The first two stubs had them here; the owner made MIDI a section of
  its own ([MIDI](../MIDI/Overview.md)).
- **The specification as a chapter of `Design.md`, or as a document of
  this folder.** The owner first chose the chapter, then put the
  protocol in `Link/Specs`.
- **`com.sonosthesia.livelink`** as the client's name, and Live Link as
  the section's. Chosen, then renamed the same day.
- Connections across the internet.
- **Mapping graphs beyond Phase 4.** Left out of that phase on
  purpose ([P4](Done/Phase4-MappingGraphs.md) §1). None has a design:
  - a graph with several sources or destinations;
  - a graph that begins or ends streams of its own (an arpeggio, one
    stream split into many);
  - loops and delays in a graph, subgraphs, a formula written as
    text;
  - musical time, a state value or a MIDI controller as an input;
  - oscillators and random values;
  - a graph sent from a scene to the hub, or edited in both places
    at once;
  - units on fields;
  - the accumulation of 1.x, which reduces many voices to one value.

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change.

- **MIDI.** The Link client is built on `com.sonosthesia.midi` and
  needs from it the message type and the input and output interfaces
  ([MIDI Phase 1](../MIDI/Done/Phase1-NotesAndChannelsBridge.md) M2), and
  for its scenes the notes and the bridge (M4, M5). What this section
  asks of those interfaces: a time on a clock the input states, so
  that hub time passes through; a way to say an input was interrupted,
  for a lost connection; and messages on the receiving thread for a
  consumer that cannot wait for a frame. All three are in the
  [MIDI Design](../MIDI/Design.md) §4 as written.
- **Control Channels and Sound**: what this section first noted for
  them is now in the [MIDI Backlog](../MIDI/Backlog.md) §8, since it
  concerns notes and local ports.

Found while writing the first tutorial on 2026-12-23
([Tutorial](Tutorials/ChannelsAndMappings.md) §12), for **Control
Channels**; nothing was written in that section's documents:

- A first channel needs two scripts before anything is seen: the
  packages hold no ready component that draws a stream, and the demo
  scenes' handlers are in `Assets`.
- The first row added to a *Control Channel Hub* is blank (no name, no
  schema, 0 strands) and shows an error until filled; a row's defaults
  apply only from code.
- A *Stream Pool*'s default channel name leaves a warning on the hub
  in Edit Mode after the name is corrected, until a row changes or
  Play Mode starts.
- A hub's row cannot declare the range of an added field, and the
  same added fields are typed again for each channel of one shape.

Found while planning Phase 3 on 2026-12-19
([P3](Done/Phase3-ChannelsAndRouting.md)). Nothing was written in the other
sections' documents, except one number: the MIDI backlog named Link's
phase of wider protocols as 5, and it is now 6.

- **Control Channels.** "Channels over a network" is an idea of its
  [backlog](../ControlChannels/Backlog.md) with no design; Phase 3
  designs it here, in a bridge package of Link's that uses the
  channels core as it is (D13). Its spike S1 asks whether the public
  interface is enough to send and to write a channel from outside: at
  M4 (2026-12-19) it was, and nothing was asked of that section
  (Design §24.5). The
  values an operation writes in a stream's tail do not travel (D8).
  **The owner asked for expanded schemas of `touch`, `collision` and
  `pointer` that carry the pitch of the target object** (D24, D32).
  The source that begins a stream is the natural writer of that
  field, since only it can set a fixed field: a pitch component
  beside an endpoint, read as `ContactProfile` is, and the three
  sources writing `pitch` when their channel's schema has it. That is
  a phase of Control Channels, not planned; the alternative is
  an operation in Link's bridge (P3 §2.4, O2). A mapping in the hub
  does what *Map* does in a scene, with a kind that combines several
  sources (D17): which of the two a scene should use is a question for
  both sections once the hub's is built.
- **MIDI.** The hub's note output is a second implementation of
  `MidiNoteEncoder`, in Rust (D21). Fixtures of note streams and the
  bytes they give would hold the two together if a test of the MIDI
  section read them too. The `note` schema then travels, so its
  fields, which the MIDI and Control Channels sections have not
  agreed ([MIDI Design](../MIDI/Design.md) §6.1), become part of a
  specification.
Found while building Phase 3, M10 to M15 (2026-12-19). Nothing was
written in the other sections' documents:

- **Control Channels.** O2 was not answered by M10, so Link's bridge
  writes the pitch: `LinkPitchOperation`
  (`Sonosthesia.Link.Channels.Interaction`) follows a `touch`,
  `collision` or `pointer` channel and writes a pitched one, with the
  pitch of the target's `LinkPitch` set at the begin (Design §24.9). It
  adds a channel and a frame per contact. The plan of Control
  Channels Phase 7 ([Phase7-PitchedContacts](../ControlChannels/Done/Phase7-PitchedContacts.md))
  puts the pitch component and the pitched schemas in that section and
  has the sources write `pitch`; when it is built, Link's schemas
  should be the same as that section's (names and fields) and
  `LinkPitch` give way to its component. That plan names the one
  change it makes in Link's bridge.
- **Virtual Instrument.** `GesturePitch` and `LinkPitch` are two
  components that say the same thing; Control Channels Phase 7 is
  where one replaces both.

- **Virtual Instrument.** Its gesture mapping and the hub's
  modulation have the same form on purpose. Its Phase 1 builds a pitch
  component of its own, `GesturePitch`, found from a stream's
  `source`; the pitched schemas need the same thing, and one component
  should serve both in the end. A default mapping from `gesture` to
  `note` is planned if the schema is built in time (D25).

Found while planning Phase 4 on 2026-12-22
([P4](Done/Phase4-MappingGraphs.md)). Nothing was written in the other
sections' documents, except one number: the MIDI backlog named Link's
phase of wider protocols as 6, and it is now 7.

- **Control Channels.** The owner asked that schemas declare the
  ranges expected of their values. A field definition of the channels
  core has a name, a type and a mode, and no range; the plan prefers
  a small phase of that section (a range on a field definition, the
  ranges of its own schemas) and has a table of Link's as its
  fallback (P4 O2). That section's Design §14 plans a graph in which
  a wire is a channel (its Phase 5, no plan). Link's mapping graph is
  the inside of one mapping, a wire being a value of one stream, so
  the two fit one inside the other: a mapping node of the channels
  graph could open a mapping graph. Once it is built, a graph does
  what *Map*, *Envelope* and *Smooth* do in a chain; whether they
  should become graphs is a question for that section (P4 §5.10).
- **Virtual Instrument.** `GestureSchema.RangeOf` gives the ranges of
  the `gesture` fields in code beside the schema; a range on the
  field would say the same once. A gesture mapping has the form of
  nodes the plan lists (*Remap*, *Curve*, *Modulate*), so it could be
  a template of a mapping graph.
- **Control Signals.** The plan's spike S3 tries what that section's
  editor has not used or found refused: a node's own interface
  (`NodeView<T>`), an `AnimationCurve` option in 6000.7, a value
  shown live on a node. Its result is of use there (its backlog has
  live values on wires as an open question).

Found while building Phase 4, M1 (2026-12-22). Not this section's to
change; nothing was written in the other sections' documents:

- **Control Channels.** Spike S6 met the error of `EnsureSlots` below
  (found in Phase 3) with a subclass of `FollowOperation` of its own: an
  `IndexOutOfRangeException` at `FollowOperation.cs:305` at a domain
  reload. It is the operation's to fix, for every subclass. S6 also
  found no way to shorten a stream's tail and no callback when a slot
  drops ([Design](Design.md) §25.1).
- **Control Signals.** Spike S3, in Graph Toolkit of 6000.7:
  `AnimationCurve` and `Gradient` options still do not persist
  (`TrySetValue` gives false); a `NodeView<T>` with a curve field
  works, with undo through `Undo.undoRedoPerformed` and
  `SetValueWithoutNotify`; a value shown live on a node works by
  polling and by port previews ([Design](Design.md) §25.1). Of use to
  that section's editor, whose backlog has live values on wires as an
  open question.

Found while building Phase 4, M7 to M13 (2026-12-22 and 23). Not this
section's to change; nothing was written in the other sections'
documents:

- **Control Channels.**
  - *Ranges.* O2 was not answered, so a table of Link's
    (`LinkSchemaRanges`) holds the ranges of the schemas Link knows,
    and a scene registers its own there (`centredPointer`). A range on
    a field definition of the channels core would say it once, for
    every section ([Design](Design.md) §25.10).
  - *Map as a graph.* `LinkGraphMap` costs 6 to 15 % more than *Map*
    for the same four assignments (Design §25.14), and does curves,
    filters and envelopes in one operation. Whether *Map*, *Envelope*
    and *Smooth* should become graphs is that section's question, and
    the owner's (§1).
  - *Holding a stream.* An operation holds a destination stream past
    its source only by ending it and lengthening its tail
    (`ExtendTail`), so a held stream reads as released to every
    handler. A fading dot of Phase 3 dimmed it twice (Design §25.13).
    A way to hold a stream live, or to shorten a tail, would serve
    every operation that holds.
  - *Strokes in viewport coordinates.* `ScriptedPointerProvider` takes
    strokes in viewport coordinates or pixels only. A stroke written
    for one shape of view misses its target in another, and Link's
    scenes needed `LinkStrokesFollowView` (Design §25.15). A mode in
    world coordinates, through the reference camera, would serve that
    section's scenes too.
  - *A reload.* The `FollowOperation` error at a domain reload (above)
    came again at Phase 4's M12, with `LinkGraphMap`s in the open
    scene.
- **Virtual Instrument.** A gesture mapping could be a template of a
  mapping graph: its remaps, curves and modulations are nodes of the
  catalogue. Whether the gesture map should become a graph is the
  owner's question (§1).

Found while building Phase 3, M5 (2026-12-19). Not investigated, and
not this section's to change:

- **Virtual Instrument and Control Channels.** With a Virtual
  Instrument scene open in the Editor, a domain reload (a recompile)
  made `GestureMap.OnEnable` throw `IndexOutOfRangeException` in
  `FollowOperation.EnsureSlots`
  (`com.sonosthesia.channels/Runtime/Operations/FollowOperation.cs`,
  line 305, through `ChannelOperation.Bind`), twice that day, before
  Link's builder replaced the open scene. The same exception came again on
  2026-12-19 at a recompile with Link's `6 Strikes To Notes` open:
  its `LinkPitchOperation`, a `FollowOperation`, enabled after the
  domain reload. So it is the operation's, not Virtual Instrument's.

Found while building Phase 3, M9 (2026-12-19). Not this section's to
change:

- **Control Channels.** When a scene leaves Play Mode with streams
  live, `ControlChannelHub.OnDisable` ends them (`ClearChannels`) after
  the scene has destroyed a `StreamPool`'s instances, and the pool
  calls `OnStreamEnd` on their handlers all the same
  (`com.sonosthesia.channels/Runtime/Unity/StreamPool.cs`, `End`): a
  handler that touches its transform throws `MissingReferenceException`,
  which the pool logs. Seen with `2 Shared Channels` against the real
  hub, whose routed streams were live at the exit. Link's Phase 3
  handlers (`LinkStreamDot`, `LinkGlowDot`) now return when destroyed;
  the pool could skip instances that are gone, for every handler.
