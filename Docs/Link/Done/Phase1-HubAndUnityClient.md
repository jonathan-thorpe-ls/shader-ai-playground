# Link - Phase 1: Hub, Mock and Unity Client

A proposal for the first phase of Link: the protocol specified; the hub
with MIDI ports, discovery and a monitor; a mock of Ableton Live that
takes commands; the Unity client with MIDI feeds, musical time, state
and commands; demo scenes, and the delay on record. Ableton Live and
Max for Live are not needed.

**Status: built and finished on 2026-12-18 (M0 to M15); the summary is
at the top of §9.** The owner asked for it to be built on 2026-12-17,
allowed the Rust toolchain, and accepted the defaults of §2.2. The
hand-over notes are in §9.7 (M5), §9.11 (M9) and §9.17 (the close).
The run of the browser against the real hub (M7) waits for the owner's
answer to the firewall prompt (§9.9). The milestones were not detailed
in advance: each is described in §9 as it was built.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](../Overview.md) and [Design.md](../Design.md). The design is
  what this phase builds; its chapters 3 to 14 are all **Not built**.
- [The protocol specification](../../../Link/Specs/Protocol.md), an
  outline that this phase completes.
- [Done/Ideas.md](Ideas.md): the owner's brief.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md): the rules of the
  repository and of the Unity project, and how tests are run.
- [MIDI Design](../../MIDI/Design.md) and
  [MIDI Phase 1](../../MIDI/Done/Phase1-NotesAndChannelsBridge.md): the section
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
| M4, the Unity client | The message type and the input and output interfaces | [MIDI Phase 1](../../MIDI/Done/Phase1-NotesAndChannelsBridge.md) M2 |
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
8. The delays of [Design](../Design.md) §7 are measured and recorded, each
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
| D1 | The words | Hub, port, feed, source, client, peer. "Feed" replaces the brief's "communication channel", because "channel" already means a MIDI channel and a channel of Control Channels | [Design](../Design.md) §1 |
| D2 | The specification's files | One document, `Link/Specs/Protocol.md`, with the protocol's version at its head, and the fixtures in `Link/Specs/Fixtures`. The Unity tests read the fixtures from outside the Unity project by a relative path | [Protocol](../../../Link/Specs/Protocol.md) §14 |
| D3 | The Rust code | One Cargo workspace at `Link/` with five crates: protocol, core, headless binary and application in `Link/Hub`, the mock in `Link/Live/Mock`. `midir`, `tokio` with `tokio-tungstenite`, `mdns-sd`, Tauri 2, each confirmed or replaced by a spike | [Design](../Design.md) §3.2 |
| D4 | The hub's interface | TypeScript with Vite and Vitest, no framework unless one is needed. It talks to the core through Tauri, not through the protocol, and gets summaries at a fixed rate | [Design](../Design.md) §3.2 |
| D5 | The mock's language | Rust, as the easiest: it shares the hub's protocol crate, so the protocol is written twice and not three times. It does not show how a Max for Live patch will reach the hub; Phase 2 finds that out | [Design](../Design.md) §10 |
| D6 | The frame | An 8-byte header (kind, flags, feed id, sequence number), little-endian throughout, times in microseconds of the hub clock | [Protocol](../../../Link/Specs/Protocol.md) §1, §3 |
| D7 | Feed names | Paths such as `midi/in/<port>`, `midi/out/<port>`, `time/midi-clock/<port>`, `live/time`, `live/state`. A subscription is a name or a pattern and holds before the feed exists | [Protocol](../../../Link/Specs/Protocol.md) §8 |
| D8 | A peer that is too slow | Its frames are dropped and counted, the gap shows in the sequence numbers, and the client resets what it holds for the feed | [Design](../Design.md) §3.5 |
| D9 | Musical time | Segments, not ticks. The hub follows MIDI clock on a chosen port; it has no transport of its own. The mock is the source that looks ahead | [Design](../Design.md) §8 |
| D10 | The state model | A tree of numbered nodes; three records (declare, set, remove); a snapshot and changes with revisions; subscription by path patterns; the hub holds the tree | [Protocol](../../../Link/Specs/Protocol.md) §11 |
| D11 | The mock's session | A tree and a set of actions shaped after the names of the Live Object Model, as a guess that Phase 2 corrects | [Design](../Design.md) §10 |
| D12 | Commands | Two: set a node's value, call a named action on a node. The source answers done or refused. The effect is seen as state, never assumed by the client. The hub has a switch for commands per state feed and keeps only the latest waiting set for a node | [Design](../Design.md) §9.2 |
| D13 | The service | Type `_sonosthesia._tcp`, on a fixed default port chosen at M2, with a free port taken if it is in use | [Protocol](../../../Link/Specs/Protocol.md) §13 |
| D14 | Unity's WebSocket | The client that .NET provides, if spike S1 shows that it sends at once and does not allocate per message. Otherwise a small client of the package's own over a socket. No third-party package either way | §5.1 |
| D15 | Unity's discovery | A small DNS-SD browser of the package's own | [Design](../Design.md) §11 |
| D16 | What the client takes from MIDI | The message type and the two interfaces of `com.sonosthesia.midi`, and nothing more. No package of Link refers to Control Channels | [Design](../Design.md) §12 |
| D17 | The order of the two phases | This phase's Rust work can start first. Its Unity client starts when MIDI Phase 1 has reached its M2 | §1 |
| D18 | A loopback MIDI port on Windows | Chosen by spike S3. Installing a driver is the owner's act, and no test needs one | [Design](../Design.md) §3.4 |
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
   in [Backlog](../Backlog.md) §8 and asked of that section.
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
   [Design](../Design.md).
8. **Every delay is recorded with how it was measured**: the build
   (debug or release, Editor or player), the connection (same machine,
   wired, Wi-Fi), the number of samples, and the median, the 99th
   percentile and the worst.
9. **Nothing on the path of a message** allocates, logs or waits for
   the user interface, in the hub or in Unity
   ([Design](../Design.md) §3.3, §13.3).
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
  ([Control Channels Backlog](../../ControlChannels/Backlog.md) §5).
- A Play Mode test assembly lists no platform. Tests that format or
  parse numbers use the invariant culture.
- A live run that needs focus or a display fails when the machine is
  locked. Check before a timed run.

## 5. Design fixed for this phase

[Design](../Design.md) and [the protocol](../../../Link/Specs/Protocol.md)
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

As [Design](../Design.md) §3. To be detailed at M0: the threads and
queues, the command line of the headless binary, where settings are
stored.

### 5.4 The Unity client

As [Design](../Design.md) §13. To be detailed at M0: assembly names, the
public interface of each feed, the order in which the buffers are
drained in a frame, and how a MIDI feed meets the interfaces of the
MIDI section as they are by then.

### 5.5 Musical time, state and commands

As [Design](../Design.md) §8 and §9. The MIDI clock follower's smoothing
and how it behaves at start, stop and a jump of position are set at
M10. The mock's session file and script are set at M11. How a source
declares its actions, and the reasons a result may give, are set at
M12.

### 5.6 The mock

As [Design](../Design.md) §10.

### 5.7 Tests

| Where | What |
| --- | --- |
| Rust (`cargo test`) | The fixtures; the router and sessions with scripted ports and scripted peers; the state store; the clock follower with recorded clock; the mock: the same session and script give the same frames, and each command has its effect |
| Unity, Edit Mode | The fixtures; the client against a scripted hub over a transport in memory; the dependency of rule 3; allocation |
| Unity, Play Mode | Each scene against the scripted hub |
| End to end, run by hand at M5, M12 and M14 | The headless hub, the mock and the Editor together on the machine |

### 5.8 Scenes

Under `Unity/Assets/Scenes/Link/Phase1`, made by one builder
(`Unity/Assets/Editor/Link/LinkPhase1Builder.cs`). Scene 2 was built
at M5, scenes 3 and 4 at M9, and scenes 1 and 5 to 7 at M13;
[Demos](../Demos.md) describes them.

| Scene | Shows | Needs beyond the hub |
| --- | --- | --- |
| `1 Connection` | The hubs found, the connection, the feeds, the round trip and the clock offset | |
| `2 MIDI Monitor` | Keys that light as messages arrive from a feed, and how old each was when applied | A MIDI input, or the hub's test pattern |
| `3 Notes From The Hub` | Notes of a feed as streams of a channel of Control Channels, each with its object, through the MIDI section's bridge | The same |
| `4 Pad To Synth` | A pointer pad of Control Channels plays MPE notes out through the hub | A MIDI output with something that sounds |
| `5 Musical Time` | Bar and beat from the mock, and a tempo change seen before it happens | The mock |
| `6 Mock Session` | Tracks and clips as a grid from the state mirror, lit as the mock plays them; parameters as bars. A click on a clip launches it, and dragging a bar sets its parameter | The mock |
| `7 Latency` | The delays of [Design](../Design.md) §7 as they are measured, with their spread | A loopback port for the loop delay |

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
| M1 | A | The five spikes of §5.1, each with its result written in [Design](../Design.md) |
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
| M13 | F | The builder, the seven scenes, their tests, [Demos](../Demos.md) |
| M14 | F | The measurements of rule 8 on one machine, and across a network if the owner provides a second machine or a headset. Allocation. The limits: messages per second before the first drop |
| M15 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the package, folders and test counts |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.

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

### 9.0 Summary

Built on 2026-12-17 and 2026-12-18 (M0 to M15). Nothing is committed.

- **Done when** (§1): 3 to 9 are met under test. 1 is met through the
  hub's own ports (the test pattern, the load port, scripted ports in
  the Rust tests): this machine has no MIDI device, so a keyboard in
  and a synthesizer out are the owner's checks. 2 is met for
  reconnection; discovery of the real hub waits for the owner's answer
  to the firewall prompt (`M7_TheBrowserFindsTheRealHub`, not run).
- **Code**: the specification `Link/Specs/Protocol.md` with 22
  fixtures; the Rust workspace `Link/Cargo.toml` (`link-protocol`,
  `link-hub-core`, the headless `link-hub`, the application
  `link-hub-app` in Tauri, `link-mock`); the Unity package
  `com.sonosthesia.link` (two assemblies, the first with no engine
  references, referring to `com.sonosthesia.midi` only); seven scenes
  with their builder and tests. No package of another section changed.
- **Tests**: `cargo test --workspace` (protocol 12, hub core 27 and 1
  ignored, mock 10), the interface's Vitest suite (10);
  `Sonosthesia.Link.Tests.EditMode` 93 and `Sonosthesia.Link.SceneTests`
  16, plus explicit tests against the release hub and mock (category
  `LinkPerformance`).
- **Changed from the plan**: D3 and D14 took their fallbacks (§9.3,
  §9.5); the switch of a writable feed goes to every peer (M9); the
  output names its feed by a pattern (M9); the hub has a load port for
  the measurements (M14).
- **Measured**: [Design](../Design.md) §7.1. On one machine the network
  path is a fifth of a millisecond and a command's answer 0.13 ms; the
  frame dominates. Nothing across a network.
- **Owner's checks**: [Backlog](../Backlog.md) §1, from M1 to M15.

### 9.1 Start (2026-12-17)

The owner asked for this plan to be built on 2026-12-17, after MIDI
Phase 1 finished. Asked the same day, the owner allowed the Rust
toolchain to be installed through `winget` (rustup), and accepted the
defaults D1 to D21 as proposed. Where a spike or the work showed a
default to be wrong, the change is logged below and in
[Design](../Design.md).

### 9.2 M0: environment checked again

| What | State on 2026-12-17 |
| --- | --- |
| Rust | Installed at M0 with the owner's word: `winget install Rustlang.Rustup` (rustup 1.29.3), then `rustup default stable`, which the installer had not set: stable-x86_64-pc-windows-msvc, rustc and cargo 1.100.1. MIT or Apache-2.0. Outside the repository it added `%USERPROFILE%\.cargo` and `%USERPROFILE%\.rustup`, and the crates' sources under `%USERPROFILE%\.cargo\registry` |
| Rust for macOS (rule 10) | `rustup target add aarch64-apple-darwin`: the standard library of that target, under `.rustup`. Nothing else |
| MSVC build tools | Already there: Build Tools 2022, Visual Studio 18 Community, Windows SDKs 10.0.22621, 26100 and 28000 |
| Python | Not installed. Nothing in this phase needs it |
| `com.sonosthesia.midi` | Exists: MIDI Phase 1 finished on 2026-12-17. D17 holds |
| Unity | 6000.7.0f1, the one Editor running on port 7800, shared. The project's Mono is "Mono 6.13.0 (Visual Studio built mono)" |
| The hub's settings | The headless hub writes `%APPDATA%\Sonosthesia\Link\hub.json` at its first run (its name and its id). The tests of the Rust core do not; the spikes that start the hub do |

The **[memory]** facts checked so far: the DNS-SD crate answers legacy
unicast queries (S2); Mono's WebSocket client has no way to turn
Nagle off (S1); midir lists the Windows multimedia ports (S3).

### 9.3 M1: the spikes

| # | Result |
| --- | --- |
| S1 | **No.** Mono 6.13's `ClientWebSocket` has only `ConnectAsync(Uri, CancellationToken)` and no option for Nagle, and its continuations come on pool threads. Measured against the hub (below), it allocates about 2 KB per round trip. **D14 takes its fallback**: the package's own WebSocket client over a `Socket` (`WebSocketTransport`), Nagle off, a receiving thread of its own, buffers made once |
| S2 | Hub side: **yes.** `mdns-sd` 0.23 answers a query from a port other than 5353 by unicast to that port (RFC 6762 §6.7; its `is_legacy_querier` is `port != 5353`), does not delay those answers and caps their TTLs. The Unity browser (`DnsSdBrowser`) therefore queries from an ephemeral port and never binds 5353, which the system's resolver holds. Its parsing is tested on a built answer; **its run against the real hub is still to do** (M7) |
| S3 | `link-hub --list-ports`: backend "midir (Windows multimedia)", no input, one output "Microsoft GS Wavetable Synth". midir's own time stamps are not used: the hub stamps a message with its clock on the driver's thread. Windows MIDI Services: the service `MidiSrv` is installed (manual start), its SDK and tools are not; loopMIDI is not installed. **D18 is the owner's**: install a loopback port (loopMIDI, or the Windows MIDI Services tools) for the loop delay of scene 7. No test needs one |
| S4 | Done at M8: **yes**, and the window's summaries cost the router nothing measurable up to 1000 a second (§9.10, [Design](../Design.md) §3.3) |
| S5 | Measured; the table below |

**S1 and S5, one machine** (i7-11800H, Unity 6000.7.0f1 Editor, Debug
code, the hub in release, both on 127.0.0.1; 2000 empty pings one after
the other after 200 to warm up; `LinkHubSpikes`, explicit, reports in
`Unity/Temp/LinkPerformance`):

| Client | Round trip median | 99th percentile | Worst | Allocated over 2000 round trips (all threads) |
| --- | --- | --- | --- | --- |
| The package's own client over a socket | 0.070 ms | 0.117 ms | 0.158 ms | 0 bytes |
| Mono's `ClientWebSocket` | 0.261 ms | 0.400 ms | 0.529 ms | 4.0 MB |

The macOS check of rule 10: `cargo check --workspace --target
aarch64-apple-darwin` passes (no link step: there is no Apple linker
here). Nothing in the Rust code is for Windows only.

### 9.4 M2: the specification and its fixtures

`Link/Specs/Protocol.md` is written in full for version 0.1, all
chapters at once rather than in the three steps of §5.2: connection,
clock, feeds, events, time, state and commands. 22 fixtures in
`Link/Specs/Fixtures`, each written by hand from the specification
before any code read it (the README there lists them). Both
implementations decode and encode all 22; neither needed a fixture
changed.

Decisions made while writing it, each in [Design](../Design.md):

- Sequence numbers are counted by the sender per feed; a receiver takes
  the first number it receives as the start (after subscribing or after
  a switch on). The hub counts events and time once for all
  subscribers and state per client.
- A hub of version 0.1 plays messages sent to a MIDI output at once,
  whatever their time.
- MIDI clock (`F8`) and active sensing (`FE`) are taken out of
  `midi/in` feeds unless the hub is told to pass them: clock becomes
  time (§10), and the two together are most of what a port sends.
- No discovery when the hub listens on this machine only.
- The default port is 47400 (D13).

### 9.5 M3: the workspace and the headless hub

`Link/Cargo.toml` is a workspace of four crates so far:
`Hub/protocol` (`link-protocol`), `Hub/core` (`link-hub-core`),
`Hub/headless` (`link-hub`, the binary) and `Live/Mock` (a stub until
M11). The application's crate comes at M8.

**D3 changed: no tokio.** The core uses plain threads and a WebSocket
layer of its own (the handshake with `sha1_smol` and `base64`, frames
read and written by hand). A frame for many subscribers is encoded
once, WebSocket header included, and the same bytes are queued to each
(`Arc<[u8]>`). Each peer has a bounded queue (1024 by default) and a
writing thread; a full queue drops and counts (D8). One registry lock is
never held across I/O. For rule 9 in Rust: the hub allocates one
buffer per frame and has no collector to pause it; its cost is in the
hub delay, which is measured.

Tests (`cargo test --workspace`, debug): protocol 8 unit and 4 fixture
tests (every fixture both ways); core 7 unit tests (state store, delay
summaries, clock follower) and 14 integration tests over real sockets
with scripted ports and peers. All pass.

Found on the way: a hub in debug serving two peers unpaced at 60,000
messages a second dropped frames for the reading peer; at about 10,000
a second (what a MIDI port can give: the MIDI section measured 11,265)
it drops none. The slow-peer test paces at that rate.

### 9.6 M4: the Unity client

`Unity/Packages/com.sonosthesia.link`, listed in the manifest's
`testables`:

| Assembly | Holds |
| --- | --- |
| `Sonosthesia.Link` (`Runtime/Core`, no engine references, refers to `Sonosthesia.Midi` only) | The protocol (`LinkFrames`, `LinkWriter`, `LinkReader`, values, records, segments, patterns), `LinkClient`, `WebSocketTransport`, the feeds (`LinkEventsFeed` as an `IMidiInput` and `IMidiThreadInput`, `LinkTimeFeed`, `LinkStateFeed`, `LinkEventsOutput` as an `IMidiOutput`), `DnsSdBrowser`, and `ScriptedHub` with `LoopbackTransport` for tests and scenes with no hub |
| `Sonosthesia.Link.Unity` (`Runtime/Unity`) | `LinkConnection`, `LinkMidiInput` (a `MidiInputComponent`), `LinkMidiOutput` (a `MidiOutputComponent`), `LinkClock`, `LinkStateMirror` |
| `Sonosthesia.Link.Tests.EditMode` | 91 tests: the fixtures both ways, patterns, segments and timelines, delay summaries, addresses, a DNS-SD answer, the client against the scripted hub (connection, feeds, notes, skipped message types, gaps, switches, removal, loss and reconnection with a growing delay, offset, sending, time, state, commands, statistics, browsing), the dependency of rule 3, and allocation. Explicit: `LinkHubSpikes` |

The plan's M4 asked for one MIDI feed; the client was written with
every kind of feed at once, because the scripted hub tests them
together and the protocol was already complete. The Unity components of
time and state are written and compiled, not yet used by a scene.

**Allocation (rule 9).** Receiving 256 messages and a time frame,
draining and reading them: 0 bytes, measured with *GC Allocated In
Frame* (`LinkAllocationTests`). Against the real hub, 2000 round trips
of the package's own transport allocated 0 bytes on all threads.

**First run against the real hub** (`S5_TestPatternThroughTheClient`,
the hub's test pattern, one machine, Debug code, the client read in a
loop of about 1 ms for 4 s): 38 messages, no gap. Medians of the last
second: hub delay 0.109 ms (20 samples), age at arrival 0.154 ms (11),
round trip 0.184 ms (4). The age at reading, 3.6 ms, is the loop's
sleep, not the path. The client's statistics reached the hub and show
in its summary. These are first numbers; M5 and M14 measure properly.

### 9.7 M5: a note lights an object, and the hand-over note

**Built.** The scene `2 MIDI Monitor`, the first of §5.8, and what makes
it:

| Where | What |
| --- | --- |
| `Unity/Assets/Scenes/Link/Demos` (`Sonosthesia.Link.Demos`) | `LinkKeysDisplay`: keys that light with velocity and flash on note on, and the age of each message when the frame applied it (median and worst of the last 256). `LinkSceneStatus`: the caption, the hub, the feeds, the offset and the client's delays of the last second. `LinkDemoGlow`. The section's own copies: the MIDI section's demo scripts are not referenced (rule 2, areas apart) |
| `Unity/Assets/Editor/Link` (`Sonosthesia.Link.Demos.Editor`) | `LinkDemoUtility` (the folder constant `SceneRoot = "Assets/Scenes/Link"`, stage, materials, labels, keyboard) and `LinkPhase1Builder` (menu *Sonosthesia > Link > Phase 1 > Create All*, the scene names and constants the tests read) |
| `Unity/Assets/Scenes/Link/Phase1` | `2 MIDI Monitor.unity` and its `Materials/` |
| `Unity/Assets/Tests/Link/EditMode` (`Sonosthesia.Link.SceneTests`) | 3 tests against the scripted hub (the scene as built; a note lights a key in the frame it comes; a loss lets every key go), and the explicit `M5_TheTestPatternLightsTheMonitor` against the real hub |

**A note from a port lights an object.** This machine has no MIDI input
(S3), so the port is the hub's test pattern, a scripted port inside the
hub that goes through the same path as a driver's port from the stamp
on. Playing a real keyboard into the hub is the owner's check of §7.

**Measured** (`M5_TheTestPatternLightsTheMonitor`, 2026-12-18; i7-11800H,
Unity 6000.7.0f1 Editor, Debug code; the hub in release; one machine,
127.0.0.1; the scene stepped in Edit Mode every 16.7 ms for 12 s, the
first 2 s left out; report in `Unity/Temp/LinkPerformance`):

| Delay | Samples | Median | 99th percentile | Worst |
| --- | --- | --- | --- | --- |
| Hub delay (stamp to sent, hub side) | 48 | 0.108 ms | 0.172 ms | 0.172 ms |
| Round trip (ping, the client's last second) | 4 | 0.22 ms | 0.25 ms | 0.25 ms |
| Age at arrival (the client's last second) | 8 | 0.13 ms | 0.16 ms | 0.16 ms |
| Age when read by the input (the client's last second) | 8 | 11.5 ms | 30.5 ms | 30.5 ms |
| Age when the frame applied it (the display, one sample per frame with messages) | 40 | 8.1 ms | 30.5 ms | 30.5 ms |

114 messages applied, no gap, no drop. What a message waits is the
frame: the median of 8 ms is about half of 16.7 ms, as expected when
messages arrive at random within a frame. The worst, 30 ms, is a frame
late: the test's loop steps with `Thread.Sleep(1)` in Edit Mode and
catches up after a long sleep; the same measure in Play Mode is for
M14. The network path itself (hub delay plus arrival) is under 0.3 ms
on one machine.

**Hand-over note (M5).**

- *What exists.* The specification and 22 fixtures; the Rust workspace
  (`link-protocol`, `link-hub-core`, `link-hub`, the mock as a stub);
  the Unity package with every kind of feed; scene 2 with its tests.
  Rust: `cargo test --workspace` in `Link/` (all pass). Unity:
  `Sonosthesia.Link.Tests.EditMode` (91 passed) and
  `Sonosthesia.Link.SceneTests` (3 passed); explicit, category
  `LinkPerformance` (`--include-explicit true`), the spikes and M5,
  which start `Link/target/release/link-hub.exe` themselves (build it
  first with `cargo build --release -p link-hub`) and are ignored
  without it.
- *How to run the scene by hand.* `link-hub --test-pattern` (add
  `--local-only` to avoid the firewall prompt; the prompt of a hub on
  the network is the owner's, rule 11); open the scene and press Play.
  The connection finds the first hub by discovery; to skip discovery,
  set *Hub* to *Address* on the `Link` object. Typing `t` in the hub
  turns the pattern on or off.
- *What differs from the plan.* D3 (no tokio) and D14 (own WebSocket
  client) took their fallbacks (§9.3, §9.5). The Unity client was
  written with all its feeds at M4. The scenes use their own small
  display scripts rather than the MIDI section's.
- *What the next agent must know.* A scene built by the builder stays
  open in the Editor and its tests are then skipped: open an empty
  scene after running the builder. In Edit Mode the scene connects only
  when `LinkConnection.ConnectInEditMode` is set; the tests set it.
  `LinkConnection.ScriptedHub` puts a hub in memory in place of the
  network, pumped by `Tick()`. Reports are written in the invariant
  culture since M5 (this machine's culture writes a decimal comma).
  The next milestones: M6 (the hub's feeds, mostly built at M3: to be
  checked and logged), M7 (the browser against the real hub, and
  reconnection to a hub stopped and started), then the Tauri
  application at M8.

### 9.8 M6: the hub's feeds in full

Most of M6 was written with the hub at M3: names (a port's `/` becomes
`-` in its feed's name), patterns, subscriptions that wait for their
feed, declaration by peers, switches, MIDI output, the overflow rule,
the clock's ping and pong, client statistics. M6 added the tests that
were missing, and needed no change to the hub:

| Test (`Link/Hub/core/tests/hub.rs`) | Checks |
| --- | --- |
| `a_peer_declares_an_events_feed_and_its_subscribers_get_what_it_sends` | A peer's events feed reaches a subscriber by pattern with its time and records unchanged and the hub's own sequence; a name with an empty segment or a wildcard is not a feed; another peer cannot publish on it; it goes when its publisher leaves |
| `unsubscribing_stops_the_events` | The feed list says the feed is no longer subscribed, and nothing more comes |
| `a_ping_gives_the_hub_clock_and_client_statistics_reach_the_summary` | The pong carries the ping's time back and a time of the hub's clock; the client's statistics appear in the summary as sent |
| `a_state_feed_switched_back_on_sends_each_subscriber_a_snapshot` | Subscriber and publisher are told of the switch; changes made while off reach the store and no subscriber; switched on, each subscriber gets a snapshot with them |

`cargo test -p link-hub-core --test hub`: 18 passed.

### 9.9 M7: discovery and reconnection

**Reconnection** was written in the client at M4 and tested against the
scripted hub. M7 ran it against the real hub
(`LinkHubEndToEndTests.M7_TheClientComesBackWhenTheHubStopsAndStartsAgain`,
explicit): the hub, playing its test pattern, stopped with `q`; the
client saw "goodbye 1: the hub is stopping", interrupted its feed and
waited; a new hub on the same port a second later; the client was back
466 ms after it listened (1.5 s after the stop, as the backoff of 0.5 s
then 1 s gives), with two connections counted, events read again with
no new subscription, and no gap.

**Discovery against the real hub is not run.** A hub that announces
itself must listen on the network, and `link-hub.exe` has never run so
on this machine (the firewall has no rule for it): its first such run
shows the system's firewall prompt, which rule 11 leaves to the owner.
The test is written (`M7_TheBrowserFindsTheRealHub`, explicit: a hub on
the network under a name of its own, the browser finds it within 10 s,
the client connects to it by name) and is to be run after the owner has
answered the prompt; Backlog §1 says so. The hub's side was checked at
S2 in the crate's code, and the browser's parsing on a built answer.

### 9.10 M8: the hub's application, and spike S4

`Link/Hub/app`: the crate `link-hub-app` (`src-tauri`, a member of the
workspace) and the window (`src`, TypeScript, no framework, D4). What
it shows and how is in [Design](../Design.md) §3.2.

**Installs** (rule 5), all on 2026-12-18:

| What | Version | Licence | Where |
| --- | --- | --- | --- |
| `typescript` | 7.1.2 | Apache-2.0 | `Link/Hub/app/node_modules` (npm, development only) |
| `vite` | 8.4.4 | MIT | the same |
| `vitest` | 5.1.2 | MIT | the same |
| `@tauri-apps/cli` | 2.13.1 | Apache-2.0 or MIT | the same |
| `@tauri-apps/api` | 2.13.0 | Apache-2.0 or MIT | the same (the window's one dependency) |
| `tauri` and its crates (`tauri-build` 2.8.1, `wry` 0.58.2, `tao` 0.38.0, `tokio` inside Tauri, and others: 428 crates in `Link/Cargo.lock` in all) | 2.13.1 | Apache-2.0 or MIT | sources under `%USERPROFILE%\.cargo\registry` |

Node.js 26.15 and npm 11.21 were already installed; WebView2 (159) is
part of Windows 11. Outside `Link/`, npm keeps its cache under
`%LOCALAPPDATA%\npm-cache`. No account, no licence to accept. The
icons in `src-tauri/icons` were drawn for this (two rings and a dot)
and made into the set by `tauri icon`; Android, iOS and Store icons
were deleted.

**How to build and run it.** In `Link/Hub/app`: `npm install` once,
then `npx tauri build --no-bundle` (the pages, then the release binary
`Link/target/release/link-hub-app.exe`; `bundle.active` is off, so no
installer is made and nothing is downloaded for one), or `npx tauri
dev` to work on the window. `npm test` runs the view's tests.

**Tests.** Vitest, 10 tests of the view (`tests/view.test.ts`) against a
summary that the real hub wrote (`tests/fixtures/summary.json`, taken
from the M5 run: the test pattern's feed, the output port, one Unity
client with its statistics), with a state feed, a source and a command
added: numbers, escaping, every section, and the actions read from the
controls. `tsc --noEmit` passes. No test opens the window (rule 6).

**Run once by hand** (`--local-only --test-pattern`, 2026-12-18): it
listened on 127.0.0.1 only, and the window showed the hub, the test
pattern's feed counting, the output port and its feed, and the monitor
(captured with `PrintWindow`: the session was locked, so the screen
itself could not be captured). Closing the window stopped the hub; the
port was free at once.

**Spike S4.** The application builds and runs here. A summary as JSON
(5.5 KB with one peer) takes about 50 µs to make, and taking it up to
1000 times a second did not move the hub delay's median or 99th
percentile; the table is in [Design](../Design.md) §3.3
(`Link/Hub/core/tests/s4_summaries.rs`, ignored by default, run in
release). The window's rate is 10 a second by default, 30 at most.

Not done at M8: the monitor shows what the summary carries (the last
64 messages of all feeds), not a feed chosen in the hub; the window
does not yet show time and state feeds beyond their tempo, node count
and revision. Both are enough for this phase's checks; what the owner
finds missing at the M8 check goes to the Backlog.

### 9.11 M9: MIDI out, notes as streams and the pad, and the hand-over note

**Built** (2026-12-18).

| Where | What |
| --- | --- |
| `LinkClient`, `LinkEventsOutput` | An output names its feed exactly or by a pattern; a pattern takes the matching feed of lowest id that may be sent on (Writable or Yours, not removed). While that feed is off, the output keeps it, sends nothing and counts it as unsent; `IsOpen` says whether what is sent now is sent. On again, or on a new feed, its sequence starts at 0 |
| `LinkMidiOutput` | Its feed is `midi/out/*` by default: the hub's first MIDI output |
| The specification, §8, then the hub and `ScriptedHub` (rule 7) | *Feed switched* for a Writable feed goes to every peer. Found while writing scene 4's test: nobody subscribes to an output, so a client writing to an output switched off in the hub was never told, and the hub dropped its messages silently. The frame is unchanged, so no fixture changed. [Design](../Design.md) §15.3 rows 8 and 9 |
| `Unity/Assets/Scenes/Link/Demos` | `LinkNoteView` and `LinkPointerDot` (the section's copies of the MIDI and Control Channels demo handlers); `LinkKeysDisplay` can show a `MidiOutputMonitor` (what was sent) as well as an input; `LinkSceneStatus` shows an output's feed and its sent and unsent counts. `LinkDemoUtility` puts the text in a caption on the camera |
| `Unity/Assets/Scenes/Link/Phase1` | `3 Notes From The Hub`, `4 Pad To Synth`, their `Prefabs/`; scene 2 rebuilt |

Scene 3 is the MIDI section's `MidiNoteSource` (plain MIDI) on a
`LinkMidiInput`, into a channel `notes` of Control Channels with a
`StreamPool` of objects. Scene 4 is a pointer pad (`PointerChannelSource`,
a scripted gesture that gives way to the mouse) into a channel `pad`,
mapped by a `ChannelMap` to the `note` schema in `notes`, and played by
the MIDI section's `MidiNoteOutput` with MPE into a `MidiOutputMonitor`
whose next output is the `LinkMidiOutput`. No package changed for
them: what was needed (the bridge, the monitor, the pointer and map)
was there. [Demos](../Demos.md) describes both.

**Tests.** `Sonosthesia.Link.Tests.EditMode`: 93 passed (two new:
`AnOutputNamedByAPatternSendsOnTheFirstWritableMatch` and
`AnOutputSwitchedOffSendsNothingUntilItIsOnAgain`).
`Sonosthesia.Link.SceneTests`: 8 passed (the whole-scene case for each
of the three scenes, the monitor's three, and one each for scenes 3
and 4). Rust: `cargo test --workspace` passes (protocol 8 + 4, core
7 + 18, one ignored); the output test of the hub now also checks that
a peer that is not subscribed is told of the output's switch. A
warning in `LinkValue.Colour` (CS0675, a sign-extended `|`) was fixed
on the way.

Not done at M9: nothing was played into a synthesizer or from a
keyboard (no MIDI device here, S3); it is the owner's check
(Backlog §1). No delay was measured at M9: the path out is the path in
reversed through the same code, and M14 measures both.

**Hand-over note (M9).**

- *What exists.* Everything of M5 (§9.7), plus the hub's application
  (M8), the reconnection (M7) and, now, MIDI both ways with scenes 2 to
  4. Test counts above. Explicit tests (category `LinkPerformance`)
  start `Link/target/release/link-hub.exe`, so rebuild it in release
  after changing the hub; `M7_TheBrowserFindsTheRealHub` waits for the
  owner's firewall answer (Backlog §1).
- *How the scenes are made and tested.* *Sonosthesia > Link > Phase 1 >
  Create All*, then open an empty scene: a scene left open is skipped by
  its tests. The scene tests put the channel hub on a manual clock and
  step everything themselves (`LinkSceneTests.Step`): the connection,
  the note sources, the pointer sources, the note outputs, the pools
  and the keys, in the order a frame runs them. A scene of Control
  Channels needs that order, or a stream is a frame late.
- *What differs from the plan.* The specification changed on a switch
  of a writable feed (above). The output's default is a pattern, not a
  port's name. The scenes use their own copies of the other sections'
  demo handlers.
- *What the next agent must know.* `MidiMessage` has `PitchBend` as a
  property of a message, and `PitchBendMessage(...)` to make one. The
  MIDI section's `MidiOutputMonitor` sits between a note output and the
  Link output so that a scene can show what it sent; it counts and
  passes everything on. The next milestones are E. Much of them was
  written early, as M6 was: time, state and commands are in the
  specification and the fixtures (M2), in the hub with their tests
  (M3: the MIDI clock follower, `clock_follower.rs`; the state store,
  `state.rs`; commands and results, `hub.rs` tests
  `midi_clock_on_a_port_becomes_a_time_feed`,
  `a_state_feed_gives_each_client_its_part`,
  `commands_go_to_the_source_and_results_come_back`), and in the client
  against the scripted hub (M4). What remains: M10, the Unity clock
  against the hub's follower end to end; M11, the mock
  (`Link/Live/Mock`, still a stub that warns of its unused
  dependencies: session file, script, `live/state` and `live/time`)
  and the mirror against it; M12, commands carried out by the mock;
  then the four remaining scenes (M13).

### 9.12 M10: musical time from MIDI clock, end to end

The time kind, its fixtures, the follower and the client's time feed
and clock were built at M2 to M4 (§9.11). What M10 lacked was a clock
to follow on a machine with no MIDI device. **The test pattern now
sends MIDI clock**: 24 a beat at 120 from a start, on the same thread
and at the same time as its notes, which fall on every twelfth clock
(the eighth notes, as before; the phrase still lasts two seconds).
With the clock port set to `Link Test Pattern` (`--clock-port` in
both hubs; the application's option was added for it) the follower
takes it as it would a driver's port. Like a port's, the clock is not
in the events feed unless clock is passed. Writing it, the first try
put a note every sixth clock (sixteenths): the new hub test caught it.

| Test | Checks |
| --- | --- |
| `the_test_pattern_sends_clock_that_the_follower_turns_into_time` (`hub.rs`) | Three seconds of the pattern: segments a beat, tempo within 1 of 120, every note on within 0.02 beats of an eighth note on the published time, no clock in the events feed, the time feed removed with the pattern |
| `M10_TheClientFollowsTheHubsMidiClock` (Unity, explicit, against the release hub) | The same seen by the client: its time feed and its MIDI input on the hub clock as it knows it |

**Measured** (2026-12-18; i7-11800H, the hub in release, the client in
the Editor, Debug code, 127.0.0.1; 8 s after 2 s to settle): tempo
120.02; the distance of each note from its eighth note on the client's
beat, median 0.000 ms, p99 0.512 ms, worst 0.512 ms over 32 notes. The
notes on the beat fall where a segment was published; the off-beats
show the extrapolation over half a beat. [Design](../Design.md) §8.

Rust: 19 hub tests pass. Not done at M10: a scene showing the clock
(scene 5 shows the mock's time at M13); a real workstation's clock
(no MIDI device here; the owner's check could add it, it is not
listed).

### 9.13 M11: the mock of Live, and the mirror against it

`Link/Live/Mock` (`link-mock`): a library (`session`, `mock`, `runner`)
and the binary. The session and script files are set here, as §5.5
asked; [Design](../Design.md) §10 describes them, the tree and the time.
Settled while writing it:

- **An engine with no clock.** `Mock` is given hub times and commands
  and returns frames. Determinism (Design §10) is then a test: the same
  files give the same frames whether advanced in steps of 1 ms or of
  7.3 ms, across the loop's jump.
- **Bars from 1 in the files**, as Live shows them, from 0 on the wire.
- **A loop in the session** (`loop_bars`) rather than a script that
  stops: the transport jumps back to bar 1, and the jump is announced
  in advance like a tempo change, which gives scene 5 and the clock a
  jump to show.
- **The bar origin** of each segment is chosen so that bars stay counted
  from the start of the session across a change of signature: in the
  demo, bar 13 in 3/4 starts at beat 48 with an origin of 12.
- **The tree** uses the names of the Live Object Model as far as they
  are remembered (`clips` for clip slots, `playing_slot`, `triggered`)
  and the protocol's own example path, `tracks/0/clips/2/playing`.
- The runner prints one line when it is connected, so a test can wait
  for it.

| Test | Checks |
| --- | --- |
| `Live/Mock/tests/engine.rs` (9) | The demo's tree, parents first, with its actions; the same frames whatever the steps; the time announced to the loop's end, with the right times, tempos, signatures and bar origins, and the jump; the script's launches, ramps, mutes and the map's tempo in the state; and each command (M12) |
| `Live/Mock/tests/with_hub.rs` (1) | The mock as a source of a hub in the same process, with a client: the part only, the time with the loop's end, a launch from the next bar, a tempo set moving the time with no jump, a refusal, the feeds gone with the mock |
| `M11_M12_TheMirrorAndTheClockFollowTheMockAndItsCommandsTakeEffect` (Unity, explicit) | The release hub and the release mock as processes: the client's mirror holds its part (110 nodes) and only it; its clock has the mock's time with bar 9's tempo announced |

`cargo test --workspace`: all pass, no warning (the stub's two warnings
of unused dependencies are gone).

### 9.14 M12: commands carried out by the mock

The specification, the fixtures, the hub's forwarding, its switch and
the client's `Set` and `Call` were built at M2 to M4. M12 is the mock's
side: sets of the tempo, the transport, a track's mute and volume, a
parameter's value; calls of `start`, `stop` and `continue` on `song`,
`stop` on a track, `launch` on a slot with a clip (Design §10 has the
table). A launch and a track's stop wait for the next bar, the slot
`triggered` until then. Refusals carry the protocol's reasons: a
read-only node (7), a wrong value (6), an unknown action (5), an
unknown node (3).

**End to end** (the explicit Unity test above, 2026-12-18): a launch's
result came back 4.7 ms after it was sent, its `triggered` state
5.2 ms after, and it played 1935 ms after, at the next bar; a tempo set
moved the client's clock and the node together; a name set was refused
as read-only. The test loop sleeps 2 ms between reads, so the first two
are upper bounds; M14 measures properly. The run by hand of §5.7 (hub,
mock and Editor together) is the same set-up as this test.

### 9.15 M13: the seven scenes

**Built** (2026-12-18). The builder makes the seven scenes of §5.8
(*Create All*), and `Sonosthesia.Link.SceneTests` drives each against
the scripted hub. [Demos](../Demos.md) describes each scene and how it was
checked. The new scenes and their scripts:

| Scene | Script | What it does |
| --- | --- | --- |
| `1 Connection` | `LinkConnectionView` | The hub's orb, a marker per feed (kind, flags, subscribed, on or off), the hubs discovery found (`LinkConnection.CopyHubs`, added for it) |
| `5 Musical Time` | `LinkBeatDisplay` | A `LinkClock` on `live/time`: beat lamps, a hand once a bar, bar and beat, tempo and signature, the next change announced |
| `6 Mock Session` | `LinkSessionGrid` | A `LinkStateMirror` on `live/state` made into a grid of instantiated prefabs (clip cells, parameter bars, track headers); clicks launch, drags set; the grid is made again on a tree change |
| `7 Latency` | `LinkLoopProbe`, `LinkLatencyView` | The loop delay through a loopback port, and the client's delays, on a scale of logarithms |

Tests: `Sonosthesia.Link.SceneTests` 16 passed (the seven scenes'
wholeness, and a test each for scenes 1, 5, 6 and 7 added to the
earlier ones); `Sonosthesia.Link.Tests.EditMode` 93 passed. The
explicit `M13_TheSessionSceneDrivesTheMock` passed against the release
hub and mock: 16 cells and 8 bars, a click's clip played 1921 ms later
(the next bar), a drag's value came back as state.

What the work found:

- **An output found its feed only when it sent.** `LinkEventsOutput`
  looked for its feed when a message was sent, so `IsOpen` stayed false
  until then; the loop probe, which waits for an open output before
  sending, never sent. The output now looks again, whenever the feeds
  changed, when `IsOpen` or `FeedId` is read too (`LinkClient.ResolveOutput`).
  The client test `AnOutputSwitchedOffSendsNothingUntilItIsOnAgain`
  asserts it.
- **A collider's bounds can be stale in Edit Mode.** The first run of
  the end-to-end test clicked the wrong clip: the test aimed at
  `Collider.bounds.center` of a cell just made, which was not yet
  where its transform was. The test aims at the transform; the grid's
  `Press` already calls `Physics.SyncTransforms` before casting.
- **A client learns a feed's switch only if it subscribes, or if the
  feed is writable** (Protocol §8, since M9). Scene 1 therefore shows
  the switch of a hub's MIDI output but not of a feed it does not use;
  [Demos](../Demos.md) says so.
- The loop measured by the scripted test is 3 ms plus a few
  microseconds: the probe reads the hub clock, then the client stamps
  the message when it sends it.
- The status text of scenes 4 and 7 counts as unsent the messages for
  which there was no feed, the feed was off, or there was no hub.

Not done at M13: no scene was looked at or clicked in Play Mode by a
person, and scene 7's loop waits for a loopback port (Backlog §1).

### 9.16 M14: the measurements

**Measured** (2026-12-18). The figures of record, each with its build,
connection and samples, are in [Design](../Design.md) §7.1; the explicit
tests are `LinkMeasurements` in the package's Edit Mode tests (two of
them enter Play Mode themselves: the project does not reload the
domain on entering Play Mode, so the test keeps its hub process), with
their reports in `Unity/Temp/LinkPerformance`. In short, on one
machine, the hub and mock in release, the Editor in Debug code:

| Test | Result |
| --- | --- |
| `M14_DelaysInPlayMode` (30 s, 60 frames a second, test pattern) | Hub delay 0.092 ms median; round trip 0.21 ms; age at arrival 0.10 ms (p99 0.19); age when the frame read it 8.5 ms median, 16.7 ms worst: one frame at most. 285 messages, no gap. The machine was locked during the run; the frames held 60 a second |
| `M14_TheCommandDelay` (200 sets to the mock, one at a time) | Call to result 0.133 ms median, 0.229 ms p99, 2.6 ms worst; to the value back as state 0.145 ms median. M12's 4.7 ms was its loop's sleep |
| `M14_TheRateBeforeTheFirstDrop` (the hub's new load port) | No loss up to 20,000 messages a second with the default ring of 1024; at 50,000 the ring overflows (a ring of 16,384 carries it); at 100,000 the hub drops for the client whatever the ring |
| `M14_AllocationInPlayMode` (20 s a phase) | The Editor's own 18,323 B a frame is the least and the median of every phase. Events and time add nothing; a mirror adds about 300 B per changed value |

What was added for it:

- **The hub's load port** (`--load <rate>`, `HubConfig.load`, port
  `Link Load`): note on and off at a rate, each its own frame, paced
  every millisecond with catch-up. The hub test
  `the_load_port_sends_its_rate_one_message_a_frame` checks it (2000 a
  second, one message a frame, no gap). The hub's application does not
  offer it.
- `LinkFrameRecorder`, a component of the test assembly that records
  each frame's message ages, length and allocation into arrays made
  once.

Not measured: the loop (no loopback port, Backlog §1), a player build,
and anything across a network or on a headset (Backlog §5; the plan's
§7 check of M14 is the owner's). Two items went to the Backlog: state
changes that allocate, and the hub's rate to one client above about
65,000 frames a second.

### 9.17 M15: the close, and the hand-over note

Closed on 2026-12-18. This plan moved to `Done/`; [Design](../Design.md),
[Demos](../Demos.md), [Backlog](../Backlog.md) and [Overview](../Overview.md)
describe what exists; `Unity/AGENTS.md` lists the package, its folders
and its test assemblies with their counts; the repository's
`AGENTS.md` says that the phase is finished.

**Hand-over note (the close).**

- *What exists.* §9.0. To run everything by hand: build the hub and
  the mock in release (`cargo build --release -p link-hub -p link-mock`
  in `Link/`), start `link-hub --local-only --test-pattern`, then
  `link-mock`, and open a scene of `Unity/Assets/Scenes/Link/Phase1`
  in Play Mode with its *Hub* set to *Address* (with `--local-only`
  there is no discovery). [Demos](../Demos.md) §2 has the options.
- *How it is tested.* `cargo test --workspace` in `Link/`; in Unity,
  `Sonosthesia.Link.Tests.EditMode` and, after *Sonosthesia > Link >
  Phase 1 > Create All* and an empty scene, `Sonosthesia.Link.SceneTests`.
  The explicit tests (category `LinkPerformance`) start
  `Link/target/release/link-hub.exe` and `link-mock.exe`: rebuild both
  in release after changing them. `M7_TheBrowserFindsTheRealHub` is the
  only one not run (the firewall, Backlog §1).
- *What differs from the plan.* §9.0, and each milestone's section.
- *What the next agent must know.*
  - The specification comes first (rule 7): a change to what is sent
    goes into `Link/Specs/Protocol.md`, then the fixtures, then both
    implementations, which read the same fixtures.
  - The client is not tied to Unity: `Sonosthesia.Link` has no engine
    references, and the scripted hub (`ScriptedHub`, in it) is how
    scenes and tests run with no hub. It drops events received on a
    feed already switched off: pump it before switching.
  - What a message waits is the frame (Design §7.1). Code that cannot
    wait for one (a synthesizer) takes events on the receiving thread
    (`IMidiThreadInput`); nothing uses that yet (Backlog §4).
  - State changes allocate in the client, events and time do not
    (Design §7.1, Backlog §6).
  - Phase 2 (Live through Max for Live) has no plan. The mock's
    session and commands were a guess at what Live will offer
    (Backlog §2); the scenes built on it may change then.
