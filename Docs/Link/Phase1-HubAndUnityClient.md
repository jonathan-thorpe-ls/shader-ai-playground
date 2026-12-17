# Link - Phase 1: Hub, Mock and Unity Client

A proposal for the first phase of Link: the protocol specified; the hub
with MIDI ports, discovery and a monitor; a mock of Ableton Live that
takes commands; the Unity client with MIDI feeds, musical time, state
and commands; demo scenes, and the delay on record. Ableton Live and
Max for Live are not needed.

**Status: proposed on 2026-12-17. Not started, and nothing is built.**
The owner asked for documents only. This is a stub: the milestones are
outlined, not detailed. Before work starts, the owner confirms or
changes the defaults of §2.2 and says that the phase may start. M0
then corrects this plan against the machine and details the
milestones.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md) and [Design.md](Design.md). The design is
  what this phase builds; its chapters 3 to 14 are all **Not built**.
- [The protocol specification](../../Link/Specs/Protocol.md), an
  outline that this phase completes.
- [Done/Ideas.md](Done/Ideas.md): the owner's brief.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md): the rules of the
  repository and of the Unity project, and how tests are run.
- [MIDI Design](../MIDI/Design.md) and
  [MIDI Phase 1](../MIDI/Done/Phase1-NotesAndChannelsBridge.md): the section
  whose core package the Unity client is built on.

## Contents

1. [What phase 1 delivers](#1-what-phase-1-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 1 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The tools installed, the spikes, the first chapters of the protocol specified with their fixtures | M0 to M2 |
| B | A first note across: a headless hub with one MIDI input, a minimal Unity client, and the first delay on record | M3 to M5 |
| C | The hub complete for MIDI: feeds and switches, MIDI output, sessions, discovery, the application with its monitor | M6 to M8 |
| D | Unity complete for MIDI: sending, the feed components, notes from the hub as streams | M9 |
| E | Musical time, state and commands: the MIDI clock follower, the state store, the mock of Live, the Unity clock and state mirror, commands to the mock | M10 to M12 |
| F | Seven demo scenes, the measurements, the close | M13 to M15 |

The order puts one note across the whole path before anything is made
wide, so that the delay is known early and the protocol is tried by two
implementations before it grows.

**What this phase needs from the MIDI section.** The Unity client is
built on `com.sonosthesia.midi`:

| This phase's | Needs | Which is |
| --- | --- | --- |
| M4, the Unity client | The message type and the input and output interfaces | [MIDI Phase 1](../MIDI/Done/Phase1-NotesAndChannelsBridge.md) M2 |
| M9 and the scenes that show notes | Notes with MPE, and the bridge to Control Channels | MIDI Phase 1 M4 and M5 |

Stage A, M3 and stage C are Rust and need nothing from it.

**Done when:**

1. A message that arrives on a MIDI input of the hub reaches a Unity
   scene with its time, and a message sent by a scene leaves a MIDI
   output of the hub (M3 to M9).
2. A scene finds the hub by itself on the local network, connects, and
   connects again after the hub is stopped and started (M7).
3. The hub application shows ports, peers and feeds, what is passing
   and the delay of each client, and its switches stop and start each
   feed (M8).
4. A MIDI feed of the hub is an input or an output of the MIDI
   section, so that its notes and its bridge work on it with no code
   of Link's; the Link client refers to no package but
   `com.sonosthesia.midi` (M4, M9).
5. A scene follows the musical time of the mock, sees a tempo change
   before it happens, and mirrors the part of the mock's session that
   it asked for (M10, M11).
6. A scene launches a clip and sets a parameter of the mock, and sees
   the effect in its mirror; the hub's switch stops commands (M12).
7. The specification covers everything the implementations send, and
   both implementations pass its fixtures (M2, M10 to M12).
8. The delays of [Design](Design.md) §7 are measured and recorded, each
   with how it was measured (M5, M14).
9. Seven scenes are built by their builder and pass their tests (M13).

Not in phase 1, and not to be started: anything that needs Ableton
Live or Max; OSC; MIDI 2.0 messages; a UDP transport; sound analysis; a
bridge to Control Signals or to Sound; notes, MPE and the bridge to
Control Channels, which are the MIDI section's; clients for other
engines; Ableton Link; approval of peers; any change to a package of
another section.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-17

| Question | Decision |
| --- | --- |
| What phase 1 holds | **The hub and the Unity side only.** Live and Max for Live are not available yet |
| When it starts | **Not yet: documents only** until the owner says |
| 1.x | **Not a constraint.** Some ideas were explored there |
| The section's name | **Link** (first Live Link, renamed the same day) |
| Where the code goes | **`Link/` at the root**: the hub in `Link/Hub`, the Max for Live patches and the mock in `Link/Live`. Unity packages in the Unity project |
| Where the protocol is specified | **`Link/Specs`** |
| The hub's technology | **A Rust core with a Tauri user interface** |
| Platforms | **Windows for now.** A Mac will be tested soon, so nothing may prevent macOS |
| Transport | **WebSocket first, behind a transport interface, and measured.** Another transport later if the numbers call for it |
| Beyond the MIDI baseline | **Musical time, state feeds with a mock of Live, and MPE note decoding.** OSC was offered and not chosen |
| The mock | **A development tool, in whatever is easiest** |
| Commands | **In phase 1**: launching a clip or setting a parameter on the mock |
| Who may connect | **Anything on the local network, with no approval**, for now |
| MIDI in Unity | **In packages made for MIDI, MPE and MIDI 2.0, bridged to Control Channels, in a section of its own.** The Link client depends on that section's core package; this is a dependency between areas and is recorded here as the root `AGENTS.md` asks |
| The Unity client's name | **`com.sonosthesia.link`** |
| Discovery | **DNS-SD, and a typed address** |
| Wire format | **The section's own binary specification, with MIDI as UMP** |
| The brief | **`Ideas.md` moved to `Done/`** |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The words | Hub, port, feed, source, client, peer. "Feed" replaces the brief's "communication channel", because "channel" already means a MIDI channel and a channel of Control Channels | [Design](Design.md) §1 |
| D2 | The specification's files | One document, `Link/Specs/Protocol.md`, with the protocol's version at its head, and the fixtures in `Link/Specs/Fixtures`. The Unity tests read the fixtures from outside the Unity project by a relative path | [Protocol](../../Link/Specs/Protocol.md) §14 |
| D3 | The Rust code | One Cargo workspace at `Link/` with five crates: protocol, core, headless binary and application in `Link/Hub`, the mock in `Link/Live/Mock`. `midir`, `tokio` with `tokio-tungstenite`, `mdns-sd`, Tauri 2, each confirmed or replaced by a spike | [Design](Design.md) §3.2 |
| D4 | The hub's interface | TypeScript with Vite and Vitest, no framework unless one is needed. It talks to the core through Tauri, not through the protocol, and gets summaries at a fixed rate | [Design](Design.md) §3.2 |
| D5 | The mock's language | Rust, as the easiest: it shares the hub's protocol crate, so the protocol is written twice and not three times. It does not show how a Max for Live patch will reach the hub; Phase 2 finds that out | [Design](Design.md) §10 |
| D6 | The frame | An 8-byte header (kind, flags, feed id, sequence number), little-endian throughout, times in microseconds of the hub clock | [Protocol](../../Link/Specs/Protocol.md) §1, §3 |
| D7 | Feed names | Paths such as `midi/in/<port>`, `midi/out/<port>`, `time/midi-clock/<port>`, `live/time`, `live/state`. A subscription is a name or a pattern and holds before the feed exists | [Protocol](../../Link/Specs/Protocol.md) §8 |
| D8 | A peer that is too slow | Its frames are dropped and counted, the gap shows in the sequence numbers, and the client resets what it holds for the feed | [Design](Design.md) §3.5 |
| D9 | Musical time | Segments, not ticks. The hub follows MIDI clock on a chosen port; it has no transport of its own. The mock is the source that looks ahead | [Design](Design.md) §8 |
| D10 | The state model | A tree of numbered nodes; three records (declare, set, remove); a snapshot and changes with revisions; subscription by path patterns; the hub holds the tree | [Protocol](../../Link/Specs/Protocol.md) §11 |
| D11 | The mock's session | A tree and a set of actions shaped after the names of the Live Object Model, as a guess that Phase 2 corrects | [Design](Design.md) §10 |
| D12 | Commands | Two: set a node's value, call a named action on a node. The source answers done or refused. The effect is seen as state, never assumed by the client. The hub has a switch for commands per state feed and keeps only the latest waiting set for a node | [Design](Design.md) §9.2 |
| D13 | The service | Type `_sonosthesia._tcp`, on a fixed default port chosen at M2, with a free port taken if it is in use | [Protocol](../../Link/Specs/Protocol.md) §13 |
| D14 | Unity's WebSocket | The client that .NET provides, if spike S1 shows that it sends at once and does not allocate per message. Otherwise a small client of the package's own over a socket. No third-party package either way | §5.1 |
| D15 | Unity's discovery | A small DNS-SD browser of the package's own | [Design](Design.md) §11 |
| D16 | What the client takes from MIDI | The message type and the two interfaces of `com.sonosthesia.midi`, and nothing more. No package of Link refers to Control Channels | [Design](Design.md) §12 |
| D17 | The order of the two phases | This phase's Rust work can start first. Its Unity client starts when MIDI Phase 1 has reached its M2 | §1 |
| D18 | A loopback MIDI port on Windows | Chosen by spike S3. Installing a driver is the owner's act, and no test needs one | [Design](Design.md) §3.4 |
| D19 | The scenes | The seven of §5.8. Their tests use a scripted hub written in C#, not the hub application | §5.7, §5.8 |
| D20 | Checkpoints | Hand-over notes at the end of stages B and D, and the work goes on | §8 |
| D21 | The size of the phase | One phase. If it proves too large, the cut is after stage D (MIDI end to end), and stages E and F become the next phase | §1 |

## 3. Rules

1. **Work only on** `Link/`, the package
   `Unity/Packages/com.sonosthesia.link`, this section's folders under
   `Unity/Assets` (`Scenes/Link`, `Editor/Link`, `Tests/Link`),
   `Docs/Link`, and the lines about this section in the two `AGENTS.md`
   files. `Unity/Packages/manifest.json` is edited only to list the
   package's tests.
2. **No package of another section is changed**, the MIDI section's
   included. What the client lacks in `com.sonosthesia.midi` is written
   in [Backlog](Backlog.md) §8 and asked of that section.
3. **The client's one dependency holds and is tested**:
   `com.sonosthesia.link` refers to `com.sonosthesia.midi` and to no
   other Sonosthesia package.
4. **One Editor.** Other sections are built in the same Editor. Never
   start a second one on `Unity/`. Keep the project compiling at every
   step: a compile error in this section's code stops the other
   sessions' tests.
5. **Installing is recorded**: the name, the version, the licence, and
   what was added outside `Link/` and `Unity/Packages`. The Rust
   toolchain is not installed (§4); ask the owner before installing
   it. A MIDI driver is installed by the owner only. If an install
   asks for an account or the acceptance of a licence, stop and ask.
6. **No test needs** a MIDI device, a workstation, the hub's window, or
   a network beyond the machine itself. Ports, hubs and peers are
   scripted in tests. Devices and other machines are for the owner's
   checks.
7. **The specification first.** A change to the protocol is made in
   `Link/Specs/Protocol.md`, then in the fixtures, then in the code of
   both implementations, in one change. Its reasons go in
   [Design](Design.md).
8. **Every delay is recorded with how it was measured**: the build
   (debug or release, Editor or player), the connection (same machine,
   wired, Wi-Fi), the number of samples, and the median, the 99th
   percentile and the worst.
9. **Nothing on the path of a message** allocates, logs or waits for
   the user interface, in the hub or in Unity
   ([Design](Design.md) §3.3, §13.3).
10. **Nothing prevents macOS.** No crate, call or path that exists on
    Windows only is used without the same thing for macOS beside it,
    or a note in the log of what the Mac will need.
11. **The hub listens on the local network only.** The first run of a
    program that listens may raise a prompt from the Windows firewall,
    which is the owner's to answer. Tests use the machine's own address.
12. **Facts marked [memory]** in the design were not checked. M0 and
    the spikes check each and correct the page.
13. **Git.** Work on `dev`. Commit or push only when asked. Build
    output under `Link/` (`target`, `node_modules`, `dist`) is ignored
    by a `.gitignore` in `Link/`.
14. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.

## 4. Environment and starting point

Checked on the development machine on 2026-12-17:

| What | State |
| --- | --- |
| Operating system | Windows 11 Pro 10.0.26200 |
| Rust (`cargo`, `rustc`, `rustup`) | **Not found** on the path. To be installed at M0, with the owner's word |
| Node and npm (for the hub's interface) | Node 26.15.0, npm 11.21.3 |
| .NET SDK | 10.0.303 |
| WebView2 runtime (Tauri needs it) | Present, 159.0.4402.55 |
| loopMIDI | Not found in its usual folders |
| Unity | 6000.7.0f1, one project in `Unity/`, shared with the other sections |
| `Link/Hub`, `Link/Live` | Exist and are empty |
| `Link/Specs` | Holds the outline of the protocol |
| `com.sonosthesia.midi` | Does not exist. The MIDI section is not started either |
| Packages, scenes and tests of this section | None |

Reported by the other sections, and to be checked again at M0:

- Tests are run through the Unity command line tools against the one
  open Editor (`Unity/AGENTS.md` says how).
- `GC.GetAllocatedBytesForCurrentThread` returns 0 in this Editor.
  Allocation is measured with the profiler counter *GC Allocated In
  Frame*, and since the Editor allocates on other threads, tests count
  the frames that allocate
  ([Control Channels Backlog](../ControlChannels/Backlog.md) §5).
- A Play Mode test assembly lists no platform. Tests that format or
  parse numbers use the invariant culture.
- A live run that needs focus or a display fails when the machine is
  locked. Check before a timed run.

## 5. Design fixed for this phase

[Design](Design.md) and [the protocol](../../Link/Specs/Protocol.md)
are the description. This chapter adds only what the phase fixes
beyond them. It is a stub and M0 fills it.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Does .NET's WebSocket client in Unity send at once (Nagle off), receive on a thread of ours, and work without allocating per message? | A client of the package's own over a socket (D14) |
| S2 | Can a Unity client browse DNS-SD on Windows while the system's own resolver holds the multicast DNS port? | Ask for unicast answers from another port; failing that, record it and rely on a typed address until solved |
| S3 | Does `midir` list and open the ports of this machine, with time stamps from the driver? What gives a loopback port here: Windows MIDI Services, or a driver? Does the same code build for macOS? | Another crate; a driver the owner installs (D18) |
| S4 | Does a Tauri application build and run here, and how many summaries per second can the core give the interface without cost to the router? | Lower the rate; record the limit |
| S5 | What is the round trip of an empty frame between a Rust WebSocket server and Unity on one machine, in the Editor: median, 99th percentile, worst? | Nothing: this is the floor that later numbers are read against |

### 5.2 The specification and its fixtures

The outline in `Link/Specs/Protocol.md` is completed in three steps:
connection, clock, feeds and events at M2; time at M10; state at M11;
commands at M12. Each step gives every field its offset and size and
every kind its number, and adds fixtures.

Each implementation has two tests per fixture: decode the bytes and
compare, encode the content and compare the bytes. The first fixture of
each kind is written by hand from the specification, not produced by an
implementation and then trusted.

### 5.3 The hub

As [Design](Design.md) §3. To be detailed at M0: the threads and
queues, the command line of the headless binary, where settings are
stored.

### 5.4 The Unity client

As [Design](Design.md) §13. To be detailed at M0: assembly names, the
public interface of each feed, the order in which the buffers are
drained in a frame, and how a MIDI feed meets the interfaces of the
MIDI section as they are by then.

### 5.5 Musical time, state and commands

As [Design](Design.md) §8 and §9. The MIDI clock follower's smoothing
and how it behaves at start, stop and a jump of position are set at
M10. The mock's session file and script are set at M11. How a source
declares its actions, and the reasons a result may give, are set at
M12.

### 5.6 The mock

As [Design](Design.md) §10.

### 5.7 Tests

| Where | What |
| --- | --- |
| Rust (`cargo test`) | The fixtures; the router and sessions with scripted ports and scripted peers; the state store; the clock follower with recorded clock; the mock: the same session and script give the same frames, and each command has its effect |
| Unity, Edit Mode | The fixtures; the client against a scripted hub over a transport in memory; the dependency of rule 3; allocation |
| Unity, Play Mode | Each scene against the scripted hub |
| End to end, run by hand at M5, M12 and M14 | The headless hub, the mock and the Editor together on the machine |

### 5.8 Scenes

Proposed, under `Unity/Assets/Scenes/Link/Phase1`, made by one builder.
None exists.

| Scene | Shows | Needs beyond the hub |
| --- | --- | --- |
| `1 Connection` | The hubs found, the connection, the feeds, the round trip and the clock offset | |
| `2 MIDI Monitor` | Keys that light as messages arrive from a feed, and how old each was when applied | A MIDI input, or the hub's test pattern |
| `3 Notes From The Hub` | Notes of a feed as streams of a channel of Control Channels, each with its object, through the MIDI section's bridge | The same |
| `4 Pad To Synth` | A pointer pad of Control Channels plays MPE notes out through the hub | A MIDI output with something that sounds |
| `5 Musical Time` | Bar and beat from the mock, and a tempo change seen before it happens | The mock |
| `6 Mock Session` | Tracks and clips as a grid from the state mirror, lit as the mock plays them; parameters as bars. A click on a clip launches it, and dragging a bar sets its parameter | The mock |
| `7 Latency` | The delays of [Design](Design.md) §7 as they are measured, with their spread | A loopback port for the loop delay |

Scenes 3 and 4 use packages of the MIDI section and of Control
Channels. A scene may use any package; the Link client depends on
neither the bridge nor Control Channels. The scenes of the MIDI section
itself show notes and MPE with no hub.

## 6. Milestones

Outlined. Each is detailed at M0: what to build, its tests, what must
pass.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check §4 again. Install the Rust toolchain with the owner's word. Check every **[memory]** fact of the design. Correct this plan and detail the milestones |
| M1 | A | The five spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | A | The specification in full for the connection, clock, feed and events kinds. The first fixtures |
| M3 | B | The workspace and the protocol crate against the fixtures. A headless hub: the WebSocket server, sessions, one MIDI input as an events feed, scripted ports |
| M4 | B | `com.sonosthesia.link`, on the MIDI section's core package: the protocol in C# against the fixtures, the transport, a connection to a typed address, one MIDI feed read into a buffer and drained per frame |
| M5 | B | A note from a port lights an object. The first measurements: hub delay, round trip, age at arrival and at application. **Hand-over note** |
| M6 | C | The hub's feeds in full: names, patterns, declaration by peers, switches, MIDI output, the overflow rule, the clock's ping and pong, client statistics |
| M7 | C | Discovery on both sides. Reconnection in the client |
| M8 | C | The Tauri application: ports, peers, feeds with their switches, the monitor, the delays per client, a test pattern on a scripted port |
| M9 | D | The client sends MIDI. The feed components, as inputs and outputs of the MIDI section. With that section's notes and bridge: notes from the hub as streams, and a pad that plays out. **Hand-over note** |
| M10 | E | Time in the specification and the fixtures. The MIDI clock follower in the hub. The clock in Unity |
| M11 | E | State in the specification and the fixtures. The state store in the hub, with snapshots and patterns. The mock: session file, script, its two feeds. The state mirror in Unity, and the mock's musical time through the Unity clock |
| M12 | E | Commands in the specification and the fixtures. The hub carries commands and results, with its switch. The mock carries them out. The mirror sends them |
| M13 | F | The builder, the seven scenes, their tests, [Demos](Demos.md) |
| M14 | F | The measurements of rule 8 on one machine, and across a network if the owner provides a second machine or a headset. Allocation. The limits: messages per second before the first drop |
| M15 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the package, folders and test counts |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D21. Say that the phase may start, and whether the Rust toolchain may be installed |
| M1 | Read what the spikes found. Decide the loopback port on Windows (D18) and install it if it is a driver |
| M2 | Read the specification. Is it what was meant by a compact binary format, and is `Link/Specs` laid out as wanted |
| M5 | Play a MIDI keyboard into the hub and watch the scene. Is the delay acceptable for the first cut |
| M8 | Use the hub application: is the state of everything readable; are the switches where they should be; what is missing |
| M8 | Answer the firewall prompt of the hub's first run, and say which networks it may use |
| M8 | Build and run the hub on a Mac when one is at hand: does it build, do the ports and discovery work, what did rule 10 miss |
| M9 | `4 Pad To Synth` into a synth in a workstation: does it play as an instrument should through the hub |
| M12 | Does the mock's session look like the part of a Live session that matters, and are its commands the ones wanted first. What should it also hold |
| M14 | Run a build on another machine, and on a headset over Wi-Fi if one is at hand: is it found, and what are the delays |
| M15 | Judge the phase: is the hub the right heart for what comes next; is the cut of the later phases right |

## 8. Working method and hand-over

- Work the milestones in order, within what the MIDI section has built
  (§1). The work goes on after a hand-over note; it does not wait for
  an answer unless a rule says to ask.
- A hand-over note is written in §9 at M5 and M9 and at the close:
  what exists, how to run it, what was measured, what differs from
  this plan and why, what the next agent must know.
- When this plan is wrong, correct it, and say so in the log.
- When a spike fails and its fallback fails too, stop that line, record
  the evidence, and go on with what does not depend on it.

## 9. Implementation log

Nothing yet. The phase is not started.
