# Link - Backlog

The work proposed for Link and the candidates after it, highest
priority first. When an item is taken up it moves into a phase plan and
leaves this file; when a phase finishes, what it left open is added
here.

Written on 2026-12-17, the day the section started. Updated on
2026-12-18, when [Phase 1](Done/Phase1-HubAndUnityClient.md) finished,
and again that day, when the plan of
[Phase 2](Phase2-AbletonLive.md) was written. **That plan is the first
item (§3). It is not started**, and no phase is in progress.
Sources: "Brief" is [Done/Ideas.md](Done/Ideas.md); "Design" is
[Design.md](Design.md); "Protocol" is
[the specification](../../Link/Specs/Protocol.md); "P1" is the plan
and log of [Phase 1](Done/Phase1-HubAndUnityClient.md); "P2" is the
plan of [Phase 2](Phase2-AbletonLive.md).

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
plan of Phase 2 says so (its §7). The checks that plan asks before it
starts are the first rows.

| From | Check |
| --- | --- |
| P2, before M0 | Say that Phase 2 may start, and confirm or change its defaults D1 to D23 ([P2](Phase2-AbletonLive.md) §2.2). The owner has already given, on 2026-12-18: Live to open and close, Unity 6000.7 installed, AbletonOSC and ableton-mcp, compiled Max externals to investigate, CMake and uv, and that the phase is an investigation whose measurements inform the choice |
| P2, after M9 | **Install the Remote Script on your machine and say whether that is acceptable for users**: it is a folder in the User Library's `Remote Scripts` and a choice in a control-surface slot of Live's preferences, beside the device on the master track ([Design](Design.md) §21.4). An agent installed it on this Mac in slot 5 by writing `Preferences.cfg`; look at Live's preferences once to see it there |
| P2, after M9 | Set Live's buffer back to what you use when the measurements at 512 samples are no longer needed (M15 measures at 64 and 512) |
| P2, M9 | **Answered on 2026-12-19: "implement both remote script and device"**, and the buffer set to 512 for M10. Asked: how a large set's tree is observed, since a device alone cannot (Design §20.4). Built the same day: Design §21, [P2](Phase2-AbletonLive.md) §9.15 |
| P2, M5 | **Answered on 2026-12-19: the device alone, as recommended.** Asked: choose the form of the source in Live from the comparison in [Design](Design.md) §19. Recommended: one Max for Live device, `js` with Max's `udpsend` for commands and state (A2), and `plugsync~` polled on the scheduler for time (B2), with no compiled external and no Node; a companion Remote Script left for later. The alternatives are listed in §19.1 |
| P1, M1 | Decide the loopback port on Windows (D18): loopMIDI, or the tools of Windows MIDI Services, whose service is installed without them. Install it if it is a driver: drivers are the owner's to install. Only the loop delay of scene 7 needs it ([P1](Done/Phase1-HubAndUnityClient.md) §9.3, S3) |
| P1, M2 | Read the specification (`Link/Specs/Protocol.md`). Is it what was meant by a compact binary format, and is `Link/Specs` laid out as wanted |
| P1, M5 | Play a MIDI keyboard into the hub and watch `2 MIDI Monitor` ([Demos](Demos.md)). Is the delay acceptable for the first cut. Measured with the hub's test pattern: [P1](Done/Phase1-HubAndUnityClient.md) §9.7 |
| P1, M8 | Use the hub's application ([Demos](Demos.md) §2): is the state of everything readable; are the switches where they should be; what is missing |
| P1, M7 and M8 | Run the hub on the network once (`Link/target/release/link-hub-app` or `link-hub`, with no `--local-only`; each executable is asked about separately) and answer the firewall prompt: which networks it may use. Then run the explicit test `Sonosthesia.Link.Tests.LinkHubEndToEndTests.M7_TheBrowserFindsTheRealHub` (`--include-explicit true`), or ask an agent to: the Unity browser has not yet found the real hub ([P1](Done/Phase1-HubAndUnityClient.md) §9.9) |
| P1, M9 | Play `4 Pad To Synth` into a synthesizer that understands MPE, on the hub's first MIDI output ([Demos](Demos.md)): do the pitch, slide and pressure of each touch sound as meant. Play a keyboard into `3 Notes From The Hub`: does each note's object follow it |
| P1, M3 | The headless hub writes `%APPDATA%\Sonosthesia\Link\hub.json` (its name and id) at its first run, the spikes' runs included. Say whether that place is right |
| P1, M13 | Open the seven scenes in Play Mode with the hub and the mock running ([Demos](Demos.md)): are they readable, and does each show what it says. In `6 Mock Session`, click clips and drag bars. The tests drive them from code; no person has looked at them yet |
| P1, M13 | With a loopback port installed (above), open `7 Latency` with the hub opening that port both ways: does the loop row fill, and what does it read |
| P1, M14 | Run a build on another machine, and on a headset over Wi-Fi if one is at hand: is the hub found, and what are the delays. Phase 1 measured on one machine only ([Design](Design.md) §7.1) |
| P1, M15 | Judge the phase: is the hub the right heart for what comes next; is the cut of the later phases right ([Overview](Overview.md) §4) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §15.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The defaults of Phase 2, D1 to D25 (D24, the device's way to the hub through a Live bridge in the hub, and D25, the device on the master track, were added at M5) | [P2](Phase2-AbletonLive.md) §2.2 | The planner's, written on 2026-12-18. The owner fixed only what its §2.1 lists |
| A second document of the specification, `Link/Specs/LiveSession.md`, for the tree a Live source publishes | [P2](Phase2-AbletonLive.md) D13 | The owner said the protocol goes in `Link/Specs`. The tree is a contract between the device, the mock and the scenes, so the planner put it there too. Not written yet |
| Two defaults of Phase 1 changed while building | [P1](Done/Phase1-HubAndUnityClient.md) §9.3, §9.5; [Design](Design.md) §15.3 | The owner accepted D1 to D21 on 2026-12-17. Two took their fallbacks: D3, the hub on plain threads with a WebSocket layer of its own rather than tokio; D14, the Unity client's own WebSocket client over a socket, because Mono's cannot turn Nagle off and allocates on each message |
| How `Link/Specs` is laid out | [Protocol](../../Link/Specs/Protocol.md) | The owner said the protocol goes in `Link/Specs`. One file `Protocol.md` and a `Fixtures` folder are the planner's |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner fixed what Phase 1 holds. Phases 2 to 5 and their order are the planner's |
| "Hub" has two meanings in the repository | [Design](Design.md) §1 | The application here, and the component of Control Channels that declares channels. The documents say "channel hub" for the second where both appear |
| The mock's session and commands are a guess at what Live will offer | [Design](Design.md) §10 | Scenes built on it may change in Phase 2 |

## 3. The phases planned

Phase 1 (the hub, the mock and the Unity client) was built and
finished on 2026-12-18; its plan and log are in
[Done](Done/Phase1-HubAndUnityClient.md). Its measurements did not call
for a UDP lane on one machine (Phase 5); across a network they are not
taken yet (§5). Phase 2 has a plan and is the next thing to build.

| # | Item | State |
| --- | --- | --- |
| 2 | **[Phase 2: Ableton Live](Phase2-AbletonLive.md). Plan written on 2026-12-18; in progress since that day.** An investigation, as the owner asked. The hub, the mock and the Unity client on the Mac, with the hub as a virtual MIDI port. How an agent writes for Live and works with it. Several sources built small and measured by one bench: a Max for Live device with `js` and Node, one with a compiled external, a MIDI Remote Script, and AbletonOSC and ableton-mcp as they are. Then the chosen one built: the session's state with the part to publish chosen by the user; tempo, bar and signature with the changes that Live knows of in advance; musical data that helps a generative scene; the commands of Phase 1 carried out in Live. The tree specified beside the protocol. The mock corrected against Live and kept for tests. Four scenes | Started on 2026-12-18 (its §9). M2 to M5 done. On 2026-12-19 the owner chose one Max for Live device as the source ([Design](Design.md) §19); the plan was rewritten from its §5.6. M6 to M10 were done by 2026-12-19. M9's test was not met by the device alone on the large set; the owner added a Remote Script for the tree, built the same day, and with it the test is met ([Design](Design.md) §21). M11 is next. Its §4.2 holds what was already checked on the machine |
| 3 | **Phase 3: Sound analysis.** No plan. Analysis of any track in real time inside Live (energy by band, peaks, measures in time and in spectrum) published as feeds; a bridge to Control Signals so that the values drive graphs and slots | After Phase 2. The feed kind for a stream of values at a fixed rate is not designed |
| 4 | **Phase 4: A session in space.** No plan. An immersive view of the session built on the state mirror, with elements that send commands as a Push would | After Phase 2. It meets XR Interaction and Control Channels |
| 5 | **Phase 5: Wider protocols.** No plan. MIDI 2.0 messages through the hub, with the MIDI section reading them; OSC ports in the hub; a UDP lane beside WebSocket if the measurements of Phase 1 call for one | After Phase 1; each part can be taken alone |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **A bridge to Control Signals**: musical time as a clock for graphs, a state value as a signal | Phase 3 needs it for analysis; musical time could come sooner | Brief |
| **Hub MIDI to the synthesizer** on the audio thread's own path, not once per frame | The client offers events on its receive thread for this ([Design](Design.md) §7). The consumer is the MIDI section's candidate, and the dependency is for the owner to decide. It gives the section a delay that can be heard | Brief; offered for Phase 1 and not chosen |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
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
| The device alone at the three sizes again, at 512 samples and in a fresh Live | The device's M9 figures were taken at 64 samples in a Live open three hours, the script's at 512 in a fresh one (Design §21.3). Times differ by far more than that, but the CPU figures are not comparable as they stand. M15 can take it | P2 §9.15 |
| Approval of peers | A new peer waits until the user allows it in the hub; remembered per peer. The owner accepted no approval for now | Design §3.6 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| The hub speaks RTP-MIDI or Network MIDI 2.0 as a kind of port | An instrument or a workstation on another machine reaches the hub with no software of ours | Design §15.2 |
| State changes decoded without allocating | The client decodes state frames through objects: about 300 B for each value changed (Design §7.1, M14). Not on a message's path, so rule 9 allows it; a session whose values change many times a second (a mixer's meters published as state) would make garbage. Decode changes into the mirror's nodes directly | P1 M14 |
| A hub that keeps up with more than 65,000 frames a second to one client | At 100,000 messages a second, one a frame, the hub dropped for a client reading on the same machine (Design §7.1). A MIDI port gives about 11,000; analysis feeds in Phase 3 may give more. Batching several messages in a frame when a queue grows would raise it | P1 M14 |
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
