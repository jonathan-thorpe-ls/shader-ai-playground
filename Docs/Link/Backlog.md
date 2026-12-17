# Link - Backlog

The work proposed for Link and the candidates after it, highest
priority first. When an item is taken up it moves into a phase plan and
leaves this file; when a phase finishes, what it left open is added
here.

Written on 2026-12-17, the day the section started. Nothing is built.
Sources: "Brief" is [Done/Ideas.md](Done/Ideas.md); "Design" is
[Design.md](Design.md); "Protocol" is
[the specification](../../Link/Specs/Protocol.md); "P1" is the plan
proposed for [Phase 1](Phase1-HubAndUnityClient.md).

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
names one adds it here. These are open before anything is built.

| From | Check |
| --- | --- |
| P1, before M0 | Say that Phase 1 may start. Until then the section has documents only |
| P1, before M0 | Confirm or change the defaults D1 to D21 of [Phase 1](Phase1-HubAndUnityClient.md) §2.2 (also §2 below) |
| P1, before M0 | Say whether the Rust toolchain may be installed on the development machine. It is not there ([Phase 1](Phase1-HubAndUnityClient.md) §4) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §15.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The twenty-one defaults of Phase 1 | [P1](Phase1-HubAndUnityClient.md) §2.2 | Among them: the word "feed" (D1); one specification document with its fixtures beside it (D2); one Cargo workspace at `Link/` (D3); the mock in Rust (D5); the two commands and how their effect is seen (D12); what the client takes from the MIDI section (D16) |
| The order of this phase and the MIDI section's | [P1](Phase1-HubAndUnityClient.md) §1, D17 | The Unity client waits for the core package of [MIDI Phase 1](../MIDI/Done/Phase1-NotesAndChannelsBridge.md). The Rust work does not. Say which starts first |
| How `Link/Specs` is laid out | [Protocol](../../Link/Specs/Protocol.md) | The owner said the protocol goes in `Link/Specs`. One file `Protocol.md` and a `Fixtures` folder are the planner's |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner fixed what Phase 1 holds. Phases 2 to 5 and their order are the planner's |
| "Hub" has two meanings in the repository | [Design](Design.md) §1 | The application here, and the component of Control Channels that declares channels. The documents say "channel hub" for the second where both appear |
| The mock's session and commands are a guess at what Live will offer | [Design](Design.md) §10 | Scenes built on it may change in Phase 2 |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: Hub, mock and Unity client](Phase1-HubAndUnityClient.md).** The protocol specified; the hub with MIDI ports, discovery and its monitor; the mock of Live with commands; the Unity client with MIDI feeds, musical time, state and commands; seven scenes; the delays measured | **Proposed on 2026-12-17, not started.** The owner asked for documents only. It waits for the defaults of its §2.2 and for the owner's word to start |
| 2 | **Phase 2: Ableton Live.** No plan. The Max for Live patches in `Link/Live`: the session's state from the Live Object Model, as compact as possible, with the part to publish chosen by the user; tempo, bar and signature with the changes that Live knows of in advance; any musical data that helps a generative scene; the commands of Phase 1 carried out in Live, with a look at how Live takes commands from its hardware controllers. The mock is corrected against Live and kept for tests | To plan when Live and Max for Live are available. It starts with spikes: how a patch reaches the hub with the least delay ([Design](Design.md) §17), and what the Live Object Model can observe without cost to Live |
| 3 | **Phase 3: Sound analysis.** No plan. Analysis of any track in real time inside Live (energy by band, peaks, measures in time and in spectrum) published as feeds; a bridge to Control Signals so that the values drive graphs and slots | After Phase 2. The feed kind for a stream of values at a fixed rate is not designed |
| 4 | **Phase 4: A session in space.** No plan. An immersive view of the session built on the state mirror, with elements that send commands as a Push would | After Phase 2. It meets XR Interaction and Control Channels |
| 5 | **Phase 5: Wider protocols.** No plan. MIDI 2.0 messages through the hub, with the MIDI section reading them; OSC ports in the hub; a UDP lane beside WebSocket if the measurements of Phase 1 call for one | After Phase 1; each part can be taken alone |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **The hub on macOS** | The owner will test on a Mac soon. Phase 1 keeps the code free of anything that prevents it; what the Mac shows is added here | Owner, 2026-12-17 |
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
| Approval of peers | A new peer waits until the user allows it in the hub; remembered per peer. The owner accepted no approval for now | Design §3.6 |

## 6. P3: later

| Item | Note | From |
| --- | --- | --- |
| The hub speaks RTP-MIDI or Network MIDI 2.0 as a kind of port | An instrument or a workstation on another machine reaches the hub with no software of ours | Design §15.2 |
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
