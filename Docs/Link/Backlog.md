# Link - Backlog

The work proposed for Link and the candidates after it, highest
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
names one adds it here. These are open before anything is built.

| From | Check |
| --- | --- |
| P1, before M0 | Say that Phase 1 may start. Until then the section has documents only |
| P1, before M0 | Confirm or change the defaults D1 to D23 of [Phase 1](Phase1-HubAndUnityClient.md) §2.2 (also §2 below) |
| P1, before M0 | Say whether the Rust toolchain may be installed on the development machine. It is not there ([Phase 1](Phase1-HubAndUnityClient.md) §4) |

## 2. Decisions to confirm

The documents were written with these defaults. None is confirmed. The
decisions the owner did take on 2026-12-17 are in
[Design](Design.md) §15.1 and are not listed here.

| What | Where | Note |
| --- | --- | --- |
| The twenty-three defaults of Phase 1 | [P1](Phase1-HubAndUnityClient.md) §2.2 | Among them: the word "feed" (D1); one Cargo workspace at `Link/` (D3); the mock in Rust (D5); the two commands and how their effect is seen (D12); the new MIDI package (D16); the bridge and what it replaces (D17) |
| How the planner read "use, enhance existing packages or create new packages for MIDI, then bridge to channels" | [Design](Design.md) §12, §14 | A new package `com.sonosthesia.midi` that depends on nothing, since no 2.0 package handles MIDI in general; the Link client on top of it; and a bridge `com.sonosthesia.midi.channels` that knows MIDI and Control Channels and not Link. The synthesizer's `com.sonosthesia.sound.midi` is left as it is |
| The bridge takes the place of part of Control Channels Phase 4 | [Design](Design.md) §14 | That phase planned the `note` schema and the note and MPE sources and outputs in `com.sonosthesia.channels.midi`. They would now be built here first, under another package name. Say whether the name should be the one Control Channels planned |
| Where the MIDI package is documented | [Design](Design.md) §12.3 | In this section for now. MIDI could be a section of its own in `Docs/` |
| `com.sonosthesia.link` as the client's name | [Design](Design.md) §15.1 | It follows the rename of the section. The owner first chose `com.sonosthesia.livelink`, having been told that 1.x published a `com.sonosthesia.link` with another purpose and that "Link" alone means Ableton Link to musicians. Say if the package should keep the first name |
| The cut into phases after the first | [Overview](Overview.md) §4 | The owner fixed what Phase 1 holds. Phases 2 to 5 and their order are the planner's |
| "Hub" has two meanings in the repository | [Design](Design.md) §1 | The application here, and the component of Control Channels that declares channels. The documents say "channel hub" for the second where both appear |
| The mock's session and commands are a guess at what Live will offer | [Design](Design.md) §10 | Scenes built on it may change in Phase 2 |

## 3. The phases planned

| # | Item | State |
| --- | --- | --- |
| 1 | **[Phase 1: Hub, mock and Unity client](Phase1-HubAndUnityClient.md).** The hub with MIDI ports, the wire format, discovery and its monitor; the mock of Live with commands; the MIDI package; the Unity client with musical time, state and commands; the bridge from MIDI to Control Channels; eight scenes; the delays measured | **Proposed on 2026-12-17, not started.** The owner asked for documents only. It waits for the defaults of its §2.2 and for the owner's word to start |
| 2 | **Phase 2: Ableton Live.** No plan. The Max for Live patches in `Link/Live`: the session's state from the Live Object Model, as compact as possible, with the part to publish chosen by the user; tempo, bar and signature with the changes that Live knows of in advance; any musical data that helps a generative scene; the commands of Phase 1 carried out in Live, with a look at how Live takes commands from its hardware controllers. The mock is corrected against Live and kept for tests | To plan when Live and Max for Live are available. It starts with spikes: how a patch reaches the hub with the least delay ([Design](Design.md) §17), and what the Live Object Model can observe without cost to Live |
| 3 | **Phase 3: Sound analysis.** No plan. Analysis of any track in real time inside Live (energy by band, peaks, measures in time and in spectrum) published as feeds; a bridge to Control Signals so that the values drive graphs and slots | After Phase 2. The feed kind for a stream of values at a fixed rate is not designed |
| 4 | **Phase 4: A session in space.** No plan. An immersive view of the session built on the state mirror, with elements that send commands as a Push would | After Phase 2. It meets XR Interaction and Control Channels |
| 5 | **Phase 5: Wider protocols.** No plan. MIDI 2.0 messages end to end, in the hub and in the MIDI package; OSC ports in the hub; a UDP lane beside WebSocket if the measurements of Phase 1 call for one | After Phase 1; each part can be taken alone |

## 4. P1: next, after the phases

| Item | Note | From |
| --- | --- | --- |
| **The hub on macOS** | The owner will test on a Mac soon. Phase 1 keeps the code free of anything that prevents it; what the Mac shows is added here | Owner, 2026-12-17 |
| **Local MIDI ports through the MIDI package** | A package that opens the ports of the scene's own machine and gives them as inputs and outputs of `com.sonosthesia.midi`, so that the same note source and note output work with no hub. RtMidi is already in the project for the synthesizer. Control Channels Phase 4 planned this | P1 D19 |
| **A bridge to Sound**: hub MIDI plays the synthesizer, on the audio thread's own path and not once per frame | The client offers events on its receive thread for this ([Design](Design.md) §7). A dependency between areas, for the owner to decide. It gives the section a delay that can be heard | Brief; offered for Phase 1 and not chosen |
| **A bridge to Control Signals**: musical time as a clock for graphs, a state value as a signal | Phase 3 needs it for analysis; musical time could come sooner | Brief |

## 5. P2: soon

| Item | Note | From |
| --- | --- | --- |
| A UDP lane for events | If the measurements show WebSocket stalling on Wi-Fi. Notes must not be lost: it needs its own repeat or acknowledgement for note-offs | Owner's decision on transport |
| Ableton Link as a source of musical time | The hub joins an Ableton Link session and publishes its tempo and beat. The library is C++ under the GPL or a paid licence **[memory]**, so the licence is the owner's question before any code | Design §8 |
| OSC ports | Offered for Phase 1 and not chosen. Needed for workstations and tools that speak OSC and not Max for Live | Brief |
| The hub sends MIDI clock from a time feed | So that hardware follows Live's tempo through the hub | Design §8 |
| A headset on Wi-Fi | Discovery on Android (the multicast lock) and the delays there, if Phase 1 could not test it | P1 S2, M17 |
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
- **MPE decoding inside the Link client**, with a bridge from Link to
  Control Channels. The first stub; the owner asked for MIDI packages
  and a bridge from those.
- Connections across the internet.

## 8. For other sections

Found while planning. They belong to other sections and are not this
section's to change.

- **Control Channels: its Phase 4 and this section's bridge.** That
  section plans, in its [Backlog](../ControlChannels/Backlog.md) §3, a
  package `com.sonosthesia.channels.midi` over RtMidi with the `note`
  schema and note and MPE sources and outputs. The owner decided on
  2026-12-17 that MIDI is handled in packages of its own, bridged to
  channels, and that this section's Phase 1 builds the bridge. As
  planned here, `com.sonosthesia.midi.channels` would hold the schema,
  the note source and the note output, on any MIDI input and output.
  Phase 4 of Control Channels would then build on it: the arpeggio, the
  instrument mappings, the account of 1.x, and local ports through the
  MIDI package (§4). Its documents still describe the earlier plan and
  were not edited from here.
- **Control Channels: the `note` schema's fields** are taken from that
  backlog's words (pitch as a note number with a fraction, values from
  0 to 1, bend in semitones; the same key twice is two streams; a
  note-off ends the oldest; an MPE output holds 15 streams). The two
  sections must agree on them before the bridge is built.
- **Sound** has MIDI input from a local port in
  `com.sonosthesia.sound.midi`, with its own reading of messages. The
  owner's decision allows existing packages to be enhanced: that
  package could read its port through `com.sonosthesia.midi` once it
  exists, and a bridge from this section would be a second way in, from
  the network (§4). Both are for the owner of Sound to decide.
