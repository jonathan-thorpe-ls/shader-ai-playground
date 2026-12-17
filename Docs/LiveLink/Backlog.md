# Live Link - Backlog

The work proposed for Live Link and the candidates after it, highest
priority first. When an item is taken up it moves into a phase plan and
leaves this file; when a phase finishes, what it left open is added
here.

Written on 2026-12-17, the day the section started. Nothing is built.
Sources: "Brief" is [Done/Ideas.md](Done/Ideas.md); "Design" is
[Design.md](Design.md); "P1" is the plan proposed for
[Phase 1](Phase1-HubAndUnityClient.md).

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

The plan of Phase 1 lists its checks in its §7, and the milestone that
names one adds it here. Two are open before anything is built.

| From | Check |
| --- | --- |
| P1, before M0 | Confirm or change the defaults D1 to D23 of [Phase 1](Phase1-HubAndUnityClient.md) §2.2 (also §2 below) |
| P1, before M0 | Say whether the Rust toolchain may be installed on the development machine. It is not there ([Phase 1](Phase1-HubAndUnityClient.md) §4) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §14.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The twenty-three defaults of Phase 1 | [P1](Phase1-HubAndUnityClient.md) §2.2 | Among them: the word "feed" (D1); the mock in TypeScript on Node (D5); no commands in Phase 1 (D12); anything on the local network may connect (D13); the bridge registers the `note` schema itself (D17); MPE decoding in this section's client (D18); Windows first (D19) |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner fixed what Phase 1 holds. Phases 2 to 5 and their order are the planner's |
| The names do not match | `Docs/LiveLink`, `Link/`, `com.sonosthesia.livelink` | The documents and the packages say "Live Link", the code folder says "Link". "Live" suggests Ableton Live, while the hub is meant for any workstation; "Link" alone means Ableton Link to musicians. The owner chose the package name knowing this. Say if the section or the folder should be renamed before code exists |
| "Hub" has two meanings in the repository | [Design](Design.md) §1 | The application here, and the component of Control Channels that declares channels. The documents say "channel hub" for the second where both appear |
| The mock's session is a guess at what Live will publish | [Design](Design.md) §10 | Scenes built on it may change in Phase 2 |
| Three implementations of the wire format, none generated | [Design](Design.md) §2 | Rust, C# and TypeScript, held together by the specification and the fixtures. The owner chose a specification of the section's own over a schema with generated code; the third implementation follows from the mock's language (D5) |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: Hub, mock and Unity client](Phase1-HubAndUnityClient.md).** The hub with MIDI ports, the wire format, discovery and its monitor; the mock of Live; the Unity client with MPE notes, musical time and state; the bridge to Control Channels; eight scenes; the delays measured | **Proposed on 2026-12-17, not started.** The owner asked for documents only. It waits for the defaults of its §2.2 and for the owner's word to start |
| 2 | **Phase 2: Ableton Live.** No plan. The Max for Live patches in `Link/Live`: the session's state from the Live Object Model, as compact as possible, with the part to publish chosen by the user; tempo, bar and signature with the changes that Live knows of in advance; any musical data that helps a generative scene; commands from scenes and from the hub (transport, launching, parameters), with a look at how Live takes commands from its hardware controllers. The mock is corrected against Live and kept for tests | To plan when Live and Max for Live are available. It starts with spikes: how a patch reaches the hub with the least delay ([Design](Design.md) §16), and what the Live Object Model can observe without cost to Live |
| 3 | **Phase 3: Sound analysis.** No plan. Analysis of any track in real time inside Live (energy by band, peaks, measures in time and in spectrum) published as feeds; a bridge to Control Signals so that the values drive graphs and slots | After Phase 2. The feed kind for a stream of values at a fixed rate is not designed |
| 4 | **Phase 4: A session in space.** No plan. An immersive view of the session built on the state mirror, with elements that send commands as a Push would | After Phase 2. It meets XR Interaction and Control Channels |
| 5 | **Phase 5: Wider protocols.** No plan. MIDI 2.0 messages end to end; OSC ports in the hub; a UDP lane beside WebSocket if the measurements of Phase 1 call for one | After Phase 1; each part can be taken alone |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **A bridge to Sound**: hub MIDI plays the synthesizer, on the audio thread's own path and not once per frame | The client offers events on its receive thread for this ([Design](Design.md) §7). A dependency between areas, for the owner to decide. It gives the section a delay that can be heard | Brief; offered for Phase 1 and not chosen |
| **A bridge to Control Signals**: musical time as a clock for graphs, a state value as a signal | Phase 3 needs it for analysis; musical time could come sooner | Brief |
| **Commands to a source** | Launch, stop, set a parameter, and how the client learns the outcome. The mock could take them before Live does | P1 D12 |
| **The hub on macOS** | Most Live users are there. Nothing in Phase 1 should prevent it; it needs a Mac to build and test | P1 D19 |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| A UDP lane for events | If the measurements show WebSocket stalling on Wi-Fi. Notes must not be lost: it needs its own repeat or acknowledgement for note-offs | Owner's decision on transport |
| Ableton Link as a source of musical time | The hub joins a Link session and publishes its tempo and beat. The Link library is C++ under the GPL or a paid licence **[memory]**, so the licence is the owner's question before any code | Design §8 |
| OSC ports | Offered for Phase 1 and not chosen. Needed for workstations and tools that speak OSC and not Max for Live | Brief |
| The hub sends MIDI clock from a time feed | So that hardware follows Live's tempo through the hub | Design §8 |
| A headset on Wi-Fi | Discovery on Android (the multicast lock) and the delays there, if Phase 1 could not test it | P1 S2, M15 |
| Approval of peers | A new peer waits until the user allows it in the hub; remembered per peer | P1 D13 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| The hub speaks RTP-MIDI or Network MIDI 2.0 as a kind of port | An instrument or a workstation on another machine reaches the hub with no software of ours | Design §14.2 |
| Recording and replaying what passed through the hub | A recorded session replaces a performer for tests and demos; the fixtures are the same idea in small | |
| The hub's interface in a browser on another machine | A tablet beside the performer | Design §16 |
| A client for Unreal, then Godot | Written from the specification and the fixtures, with the features of the Unity packages | Brief |
| Other workstations with their own extensions | Bitwig, Reaper: what Max for Live does for Live | Brief |

## 7. P4: ideas

Recorded so that they are not proposed again as new. None has a
design.

- **MessagePack on the wire, as 1.x did**, or a schema with generated
  code. Both were offered on 2026-12-17; the owner chose a
  specification of the section's own ([Design](Design.md) §14.1).
- **UDP only, or raw TCP**, as the first transport. Offered and not
  chosen.
- **The hub in C# sharing code with Unity, in C++ with JUCE, or in
  Electron.** Offered and not chosen.
- **A beacon of our own for discovery**, in place of DNS-SD or beside
  it. Offered and not chosen.
- Connections across the internet.

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change.

- **Control Channels: the `note` schema.** That section plans the
  schema for its Phase 4 (its [Backlog](../ControlChannels/Backlog.md)
  §3). The owner put a bridge to Control Channels in Phase 1 here,
  which needs the schema first. The plan has the bridge register it
  through the public call of the channels core, following that
  backlog's words, and give it up when Control Channels builds its own
  (P1 D17). The two sections must agree on the fields before either is
  built.
- **Control Channels: two MPE decoders.** Its Phase 4 plans note and
  MPE sources and outputs for a local MIDI port, in a package
  `com.sonosthesia.channels.midi`. This section plans a decoder and an
  encoder in its client, for MIDI that comes from the hub (P1 D18). One
  could serve both. Whose it is, is the owner's decision.
- **Sound** has MIDI input from a local port
  (`com.sonosthesia.sound.midi`). A bridge from this section would be a
  second way in, from the network (§4).
