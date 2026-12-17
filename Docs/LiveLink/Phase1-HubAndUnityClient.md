# Live Link - Phase 1: Hub, Mock and Unity Client

A proposal for the first phase of Live Link: the hub with MIDI ports,
the wire format, discovery and a monitor; a mock of Ableton Live; the
Unity client with MPE notes, musical time and state; a bridge to
Control Channels; demo scenes, and the delay on record. Ableton Live
and Max for Live are not needed.

**Status: proposed on 2026-12-17. Not started, and nothing is built.**
The owner asked for documents only. This is a stub: the milestones are
outlined, not detailed. Before work starts, the owner confirms or
changes the defaults of §2.2, and M0 then corrects this plan against
the machine and details the milestones.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md) and [Design.md](Design.md). The design is
  what this phase builds; its chapters 3 to 13 are all **Not built**.
- [Done/Ideas.md](Done/Ideas.md): the owner's brief.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md): the rules of the
  repository and of the Unity project, and how tests are run.
- [Control Channels Design](../ControlChannels/Design.md), for the
  bridge: how a source writes a channel and how a schema is registered.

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
| A | The tools installed, the spikes, the wire format specified with its first fixtures | M0 to M2 |
| B | A first note across: a headless hub with one MIDI input, a minimal Unity client, and the first delay on record | M3 to M5 |
| C | The hub complete for MIDI: feeds and switches, MIDI output, sessions, discovery, the application with its monitor | M6 to M8 |
| D | Unity complete for MIDI: sending, MPE notes, the bridge to Control Channels | M9, M10 |
| E | Musical time and state: the MIDI clock follower, the state store, the mock of Live, the Unity clock and state mirror | M11 to M13 |
| F | Eight demo scenes, the measurements, the close | M14 to M16 |

The order puts one note across the whole path before anything is made
wide, so that the delay is known early and the format is tried by two
implementations before it grows.

**Done when:**

1. A message that arrives on a MIDI input of the hub reaches a Unity
   scene with its time, and a message sent by a scene leaves a MIDI
   output of the hub (M3 to M9).
2. A scene finds the hub by itself on the local network, connects, and
   connects again after the hub is stopped and started (M7).
3. The hub application shows ports, peers and feeds, what is passing
   and the delay of each client, and its switches stop and start each
   feed (M8).
4. MPE notes decode to notes with bend, pressure and slide, and encode
   back, under test with recorded sequences (M9).
5. Notes reach a channel of Control Channels as streams, and a channel
   plays notes out, with no change to any channels package (M10).
6. A scene follows the musical time of the mock, sees a tempo change
   before it happens, and mirrors the part of the mock's session that
   it asked for (M11 to M13).
7. Every implementation passes the fixtures (M2 onwards).
8. The delays of [Design](Design.md) §7 are measured and recorded, each
   with how it was measured (M5, M15).
9. Eight scenes are built by their builder and pass their tests (M14).

Not in phase 1, and not to be started: anything that needs Ableton
Live or Max; commands from a client to a source; OSC; MIDI 2.0
messages; a UDP transport; sound analysis; a bridge to Control Signals
or to Sound; clients for other engines; Ableton Link; approval of
peers; any change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-17

| Question | Decision |
| --- | --- |
| What phase 1 holds | **The hub and the Unity side only.** Live and Max for Live are not available yet |
| 1.x | **Not a constraint.** Some ideas were explored there |
| Where the code goes | **`Link/` at the root**: the hub in `Link/Hub`, the Max for Live patches and the mock in `Link/Live`. Unity packages in the Unity project |
| The hub's technology | **A Rust core with a Tauri user interface** |
| Transport | **WebSocket first, behind a transport interface, and measured.** Another transport later if the numbers call for it |
| Beyond the MIDI baseline | **Musical time, state feeds with a mock of Live, and MPE note decoding.** OSC was offered and not chosen |
| Bridges in Unity | **The client package and a bridge to Control Channels.** This is a dependency between areas and is recorded here as the root `AGENTS.md` asks |
| Package names | **`com.sonosthesia.livelink`** and `com.sonosthesia.livelink.channels` |
| Discovery | **DNS-SD, and a typed address** |
| Wire format | **The section's own binary specification, with MIDI as UMP**, written as a chapter of `Design.md` |
| The brief | **`Ideas.md` moved to `Done/`** |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The words | Hub, port, feed, source, client, peer. "Feed" replaces the brief's "communication channel", because "channel" already means a MIDI channel and a channel of Control Channels | [Design](Design.md) §1 |
| D2 | Where the fixtures live | `Link/Fixtures`: frames as bytes, each with a description of what it decodes to. The Unity tests read them from outside the Unity project by a relative path | §5.2 |
| D3 | The hub's crates | A workspace of four: protocol, core, headless binary, application. `midir`, `tokio` with `tokio-tungstenite`, `mdns-sd`, Tauri 2, each confirmed or replaced by a spike | [Design](Design.md) §3.2 |
| D4 | The hub's interface | TypeScript with Vite and Vitest, no framework unless one is needed. It talks to the core through Tauri, not through the wire format, and gets summaries at a fixed rate | [Design](Design.md) §3.2 |
| D5 | The mock's language | TypeScript on Node, in `Link/Live/Mock`, so that its protocol code can serve the Max for Live patches later. The other choice is Rust | [Design](Design.md) §10 |
| D6 | The frame | An 8-byte header (kind, flags, feed id, sequence number), little-endian throughout, times in microseconds of the hub clock | [Design](Design.md) §5 |
| D7 | Feed names | Paths such as `midi/in/<port>`, `midi/out/<port>`, `time/midi-clock/<port>`, `live/time`, `live/state`. A subscription is a name or a pattern and holds before the feed exists | [Design](Design.md) §4 |
| D8 | A peer that is too slow | Its frames are dropped and counted, the gap shows in the sequence numbers, and the client resets what it holds for the feed | [Design](Design.md) §3.5 |
| D9 | Musical time | Segments, not ticks. The hub follows MIDI clock on a chosen port; it has no transport of its own. The mock is the source that looks ahead | [Design](Design.md) §8 |
| D10 | The state model | A tree of numbered nodes; three records (declare, set, remove); a snapshot and changes with revisions; subscription by path patterns; the hub holds the tree | [Design](Design.md) §9 |
| D11 | The mock's session | A tree shaped after the names of the Live Object Model, as a guess that Phase 2 corrects | [Design](Design.md) §10 |
| D12 | Commands | None in this phase. Only MIDI travels from a scene to the hub | [Design](Design.md) §9 |
| D13 | Who may connect | Anything on the local network, with no approval. The hub has a switch to listen on its own machine only | [Design](Design.md) §16 |
| D14 | The service | Type `_sonosthesia._tcp`, on a fixed default port chosen at M2, with a free port taken if it is in use | [Design](Design.md) §11 |
| D15 | Unity's WebSocket | The client that .NET provides, if spike S1 shows that it sends at once and does not allocate per message. Otherwise a small client of the package's own over a socket. No third-party package either way | §5.4 |
| D16 | Unity's discovery | A small DNS-SD browser of the package's own | [Design](Design.md) §11 |
| D17 | The `note` schema | Registered by the bridge, following what the Control Channels backlog says of it, until that section builds its own | [Design](Design.md) §13 |
| D18 | Where MPE decoding lives | In the client package, as plain C#. Control Channels plans note sources of its own for a local MIDI port in its Phase 4; whether the two share one decoder is for the owner | [Design](Design.md) §12.4 |
| D19 | Platforms | The hub is built and tested on Windows. Nothing is chosen that prevents macOS, and macOS is not tested | [Design](Design.md) §16 |
| D20 | A loopback MIDI port on Windows | Chosen by spike S3. Installing a driver is the owner's act, and no test needs one | [Design](Design.md) §3.4 |
| D21 | The scenes | The eight of §5.9. Their tests use a scripted hub written in C#, not the hub application | §5.8, §5.9 |
| D22 | Checkpoints | Hand-over notes at the end of stages B and D, and the work goes on | §8 |
| D23 | The size of the phase | One phase. If it proves too large, the cut is after stage D (MIDI end to end), and stages E and F become the next phase | §1 |

## 3. Rules

1. **Work only on** `Link/`, the packages
   `Unity/Packages/com.sonosthesia.livelink` and
   `com.sonosthesia.livelink.channels`, this section's folders under
   `Unity/Assets` (`Scenes/LiveLink`, `Editor/LiveLink`,
   `Tests/LiveLink`), `Docs/LiveLink`, and the lines about this section
   in the two `AGENTS.md` files. `Unity/Packages/manifest.json` is
   edited only to list the two packages' tests.
2. **No package of another section is changed.** The bridge uses the
   public interface of `com.sonosthesia.channels`. What it lacks is
   written in [Backlog](Backlog.md) §8 and the bridge goes without.
3. **One Editor.** Control Channels Phase 3 is being built in the same
   Editor. Never start a second one on `Unity/`. Keep the project
   compiling at every step: a compile error in this section's code
   stops the other session's tests.
4. **Installing is recorded**: the name, the version, the licence, and
   what was added outside `Link/` and `Unity/Packages`. The Rust
   toolchain is not installed (§4); ask the owner before installing
   it. A MIDI driver is installed by the owner only. If an install
   asks for an account or the acceptance of a licence, stop and ask.
5. **No test needs** a MIDI device, a workstation, the hub's window, or
   a network beyond the machine itself. Ports, hubs and peers are
   scripted in tests. Devices and other machines are for the owner's
   checks.
6. **The specification first.** A change to the wire format is made in
   [Design](Design.md) §5, then in the fixtures, then in the code of
   every implementation, in one change.
7. **Every delay is recorded with how it was measured**: the build
   (debug or release, Editor or player), the connection (same machine,
   wired, Wi-Fi), the number of samples, and the median, the 99th
   percentile and the worst.
8. **Nothing on the path of a message** allocates, logs or waits for
   the user interface, in the hub or in Unity
   ([Design](Design.md) §3.3, §12.3).
9. **The hub listens on the local network only.** The first run of a
   program that listens may raise a prompt from the Windows firewall,
   which is the owner's to answer. Tests use the machine's own address.
10. **Facts marked [memory]** in the design were not checked. M0 and
    the spikes check each and correct the page.
11. **Git.** Work on `dev`. Commit or push only when asked. Build
    output under `Link/` (`target`, `node_modules`, `dist`) is ignored
    by a `.gitignore` in `Link/`.
12. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.

## 4. Environment and starting point

Checked on the development machine on 2026-12-17:

| What | State |
| --- | --- |
| Operating system | Windows 11 Pro 10.0.26200 |
| Rust (`cargo`, `rustc`, `rustup`) | **Not found** on the path. To be installed at M0, with the owner's word |
| Node and npm | Node 26.15.0, npm 11.21.3 |
| .NET SDK | 10.0.303 |
| WebView2 runtime (Tauri needs it) | Present, 159.0.4402.55 |
| loopMIDI | Not found in its usual folders |
| Unity | 6000.7.0f1, one project in `Unity/`, shared with the other sections |
| `Link/Hub`, `Link/Live` | Exist and are empty |
| Live Link packages, scenes, tests | None |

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

[Design](Design.md) is the description. This chapter adds only what the
phase fixes beyond it. It is a stub and M0 fills it.

### 5.1 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | Does .NET's WebSocket client in Unity send at once (Nagle off), receive on a thread of ours, and work without allocating per message? | A client of the package's own over a socket (D15) |
| S2 | Can a Unity client browse DNS-SD on Windows while the system's own resolver holds the multicast DNS port? | Ask for unicast answers from another port; failing that, record it and rely on a typed address until solved |
| S3 | Does `midir` list and open the ports of this machine, with time stamps from the driver? What gives a loopback port here: Windows MIDI Services, or a driver? | Another crate; a driver the owner installs (D20) |
| S4 | Does a Tauri application build and run here, and how many summaries per second can the core give the interface without cost to the router? | Lower the rate; record the limit |
| S5 | What is the round trip of an empty frame between a Rust WebSocket server and Unity on one machine, in the Editor: median, 99th percentile, worst? | Nothing: this is the floor that later numbers are read against |
| S6 | How precise are Node's timers on Windows for the mock's script? | The mock stamps each change with its intended time, so precision matters little; record what was found |

### 5.2 Fixtures

Each fixture is a file of frames as bytes and a description of the
content they decode to. Every implementation has two tests per
fixture: decode the bytes and compare, encode the content and compare
the bytes. Fixtures are written by hand from the specification for the
first of each kind, not produced by an implementation and then trusted.

### 5.3 The hub

As [Design](Design.md) §3. To be detailed at M0: the threads and
queues, the command line of the headless binary, where settings are
stored.

### 5.4 The Unity client

As [Design](Design.md) §12. To be detailed at M0: assembly names, the
public interface of each feed, the order in which the buffers are
drained in a frame.

### 5.5 The bridge

As [Design](Design.md) §13. To be detailed at M0 against the channels
code as it stands then, since Control Channels Phase 3 is changing it.

### 5.6 Musical time

As [Design](Design.md) §8. The MIDI clock follower's smoothing and how
it behaves at start, stop and a jump of position are set at M11.

### 5.7 State and the mock

As [Design](Design.md) §9 and §10. The session file's format and the
script's are set at M12.

### 5.8 Tests

| Where | What |
| --- | --- |
| Hub (`cargo test`) | The fixtures; the router and sessions with scripted ports and scripted peers; the state store; the clock follower with recorded clock |
| Mock | The fixtures; the same session and script give the same frames |
| Unity, Edit Mode | The fixtures; the note decoder and encoder with recorded sequences; the client against a scripted hub over a transport in memory; allocation |
| Unity, Play Mode | Each scene against the scripted hub |
| End to end, run by hand at M5 and M15 | The headless hub, the mock and the Editor together on the machine |

### 5.9 Scenes

Proposed, under `Unity/Assets/Scenes/LiveLink/Phase1`, made by one
builder. None exists.

| Scene | Shows | Needs beyond the hub |
| --- | --- | --- |
| `1 Connection` | The hubs found, the connection, the feeds, the round trip and the clock offset | |
| `2 MIDI Monitor` | Keys that light as messages arrive, and how old each was when applied | A MIDI input, or the hub's test pattern |
| `3 MPE Notes` | An object per note, in code: bend moves it, pressure sizes it, slide colours it | The same |
| `4 Notes As Streams` | The bridge: notes become streams of a channel, and a stream pool gives each an object | The same |
| `5 Pad To Synth` | A pointer pad of Control Channels plays MPE notes out through the hub | A MIDI output with something that sounds |
| `6 Musical Time` | Bar and beat from the mock, and a tempo change seen before it happens | The mock |
| `7 Mock Session` | Tracks and clips as a grid from the state mirror, lit as the mock's script launches them; parameters as bars | The mock |
| `8 Latency` | The delays of [Design](Design.md) §7 as they are measured, with their spread | A loopback port for the loop delay |

Scenes 4 and 5 use Control Channels packages. A scene may use any
package; no package of this phase but the bridge depends on them.

## 6. Milestones

Outlined. Each is detailed at M0: what to build, its tests, what must
pass.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check §4 again. Install the Rust toolchain with the owner's word. Check every **[memory]** fact of the design. Correct this plan and detail the milestones |
| M1 | A | The six spikes of §5.1, each with its result written in [Design](Design.md) |
| M2 | A | The wire format in full in [Design](Design.md) §5 and §6, for the connection, clock, feed and events kinds. The first fixtures |
| M3 | B | The protocol crate against the fixtures. A headless hub: the WebSocket server, sessions, one MIDI input as an events feed, scripted ports |
| M4 | B | The Unity package: the protocol in C# against the fixtures, the transport, a connection to a typed address, one feed read into a buffer and drained per frame |
| M5 | B | A note from a port lights an object. The first measurements: hub delay, round trip, age at arrival and at application. **Hand-over note** |
| M6 | C | The hub's feeds in full: names, patterns, declaration by peers, switches, MIDI output, the overflow rule, the clock's ping and pong, client statistics |
| M7 | C | Discovery on both sides. Reconnection in the client |
| M8 | C | The Tauri application: ports, peers, feeds with their switches, the monitor, the delays per client, a test pattern on a scripted port |
| M9 | D | Unity sends MIDI. The note decoder and encoder, plain and MPE. The feed components |
| M10 | D | The bridge package: the `note` schema, the note source, the note output. **Hand-over note** |
| M11 | E | Time frames in the specification and the fixtures. The MIDI clock follower in the hub. The clock in Unity |
| M12 | E | State frames in the specification and the fixtures. The state store in the hub, with snapshots and patterns. The mock: session file, script, its two feeds |
| M13 | E | The state mirror in Unity. The mock's musical time through the Unity clock, with segments announced ahead |
| M14 | F | The builder, the eight scenes, their tests, [Demos](Demos.md) |
| M15 | F | The measurements of rule 7 on one machine, and across a network if the owner provides a second machine or a headset. Allocation. The limits: messages per second before the first drop |
| M16 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, `Unity/AGENTS.md` given the packages, folders and test counts |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D23. Say whether the Rust toolchain may be installed |
| M1 | Read what the spikes found. Decide the loopback port on Windows (D20) and install it if it is a driver |
| M2 | Read the wire format. Is it what was meant by a compact binary format |
| M5 | Play a MIDI keyboard into the hub and watch the scene. Is the delay acceptable for the first cut |
| M8 | Use the hub application: is the state of everything readable; are the switches where they should be; what is missing |
| M8 | Answer the firewall prompt of the hub's first run, and say which networks it may use |
| M10 | `5 Pad To Synth` into a synth: does bend, pressure and slide feel right; are the ranges right |
| M13 | Does the mock's session look like the part of a Live session that matters. What should it also hold |
| M15 | Run a build on another machine, and on a headset over Wi-Fi if one is at hand: is it found, and what are the delays |
| M16 | Judge the phase: is the hub the right heart for what comes next; is the cut of the later phases right |

## 8. Working method and hand-over

- Work the milestones in order. The work goes on after a hand-over
  note; it does not wait for an answer unless a rule says to ask.
- A hand-over note is written in §9 at M5 and M10 and at the close:
  what exists, how to run it, what was measured, what differs from
  this plan and why, what the next agent must know.
- When this plan is wrong, correct it, and say so in the log.
- When a spike fails and its fallback fails too, stop that line, record
  the evidence, and go on with what does not depend on it.

## 9. Implementation log

Nothing yet. The phase is not started.
