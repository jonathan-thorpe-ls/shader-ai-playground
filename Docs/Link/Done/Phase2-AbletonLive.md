# Link - Phase 2: Ableton Live

A proposal for the second phase of Link. The phase is an
**investigation**: it brings the hub and the Unity client to the Mac,
finds out how an agent can write for Live and work with it, builds
several ways of publishing a Live session to the hub and of carrying
out commands in Live, measures them against each other, and then
builds the one the numbers choose. It ends with the mock corrected
against Live, demo scenes, and the delays on record.

**Status: written on 2026-12-18, at the owner's request, and rewritten
the same day after the owner's answers (§2.1). Started the same day at
the owner's word. M0 to M5 are done (§9.1 to §9.9). On 2026-12-19 the
owner chose the source: **one Max for Live device** (§2.1). §5.6 on
was rewritten for it, with a Live bridge in the hub (D24), and M6 to
M16 detailed. M6 (the specification) was done the same day. The owner
then asked for the rest without a stop at each milestone. M7 (the
bridge and the device, no Live) and M8 (the device in Live, first
delays) were done the same day (§9.11, §9.12). M9 (the whole tree) was
built and measured the same night. Its test was not met on the
64 × 32 set, for a reason in the Live API itself (§9.13). The owner
answered with a Remote Script beside the device. It was built the next
morning, and with it M9's test is met (§9.15). M10 (commands) passed at
64 and 512 samples (§9.14). M11 (the mock on LiveSession and the
capture) was done the same day (§9.16), and M12 (time from Live) at
512 samples (§9.17), M13 (a clip's notes) the same day (§9.18), and
M14 (the four scenes) the same day (§9.19). M15 (the measurements with Live, at 512
and 64 samples) the same day (§9.20, §9.21). **Finished on 2026-12-19**
with M16 (§9.22): the summary is §9.0.
Discovery's network check in M1 remains the owner's. The defaults
of §2.2 are not confirmed. The milestones are outlined, as those of
Phase 1 were: M0 details them, and M5 rewrites everything after it for
the source that was chosen.

This document is written for the agent, or agents, who will do the
work. Read these first:

- [Overview.md](../Overview.md) and [Design.md](../Design.md): what exists.
  Design §8 to §10 (musical time, state and commands, the mock) are
  what this phase meets with Live.
- [The protocol specification](../../../Link/Specs/Protocol.md),
  version 0.1.
- [Done/Phase1-HubAndUnityClient.md](Phase1-HubAndUnityClient.md):
  the plan and log of Phase 1, with its last hand-over note in §9.17.
- [Done/Ideas.md](Ideas.md): the owner's brief. Its chapter on the
  Max for Live patches is what this phase builds, sound analysis apart.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md): the rules of the
  repository and of the Unity project, and how tests are run.
- §4.2 below: what was checked on the Mac about Live and Max while
  this plan was written.

Two marks say that a fact is not checked. **[memory]**: written from
the planner's memory. **[search]**: found by a web search on
2026-12-18 and not checked against Live or the source. M0 and the
spikes check each.

## Contents

1. [What phase 2 delivers](#1-what-phase-2-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Working method and hand-over](#8-working-method-and-hand-over)
9. [Implementation log](#9-implementation-log)

## 1. What phase 2 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The Mac: the tools installed, the hub, the mock and the Unity client built and tested there, the hub seen by Live as a MIDI port | M0, M1 |
| B | **The investigations.** How an agent writes for Live and works with it. The candidate sources, each built small and measured by one bench. Musical time, what Live knows in advance, what observing costs. The comparison, and the choice | M2 to M5 |
| C | A first value from Live with the chosen source: the session's tree specified, the source's protocol side, the song's own values in a scene, the first delay on record | M6 to M8 |
| D | The session and commands: the whole tree with the part to publish chosen by the user, commands carried out in Live, the mock corrected against Live | M9 to M11 |
| E | Musical time from Live with what Live knows in advance, and the musical data that helps a generative scene | M12, M13 |
| F | The scenes, the measurements, the close | M14 to M16 |

Stage B is the heart of the phase. The owner asked for it to be so:
trying and comparing different approaches is encouraged, and spikes
and performance tests inform the choice (§2.1). Nothing in stages C
to F is fixed to one form of source. They are written for "the
source", and M5 rewrites them for what was chosen.

**Done when:**

1. On the Mac, the workspace builds, its tests pass, the hub's
   application runs, Live lists the hub as a MIDI port with no driver
   installed, the Unity tests of the section pass in Unity 6000.7.0f1,
   and the delays of [Design](../Design.md) §7.1 are measured again on
   this machine (M1).
2. An agent can change a source and see the effect in Live without the
   owner's hands, or the acts that need the owner are listed and few
   (M2).
3. Every candidate of §5.3 has been built as a prototype, or set aside
   with the evidence, and measured by the same bench; the comparison
   is in [Design](../Design.md) with its numbers, and the choice is made
   and recorded with its reasons (M3 to M5).
4. A source in a Live set publishes the session as `live/state`, as
   the specification says, with the part to publish chosen by the
   user; a scene mirrors the part it asked for (M8, M9).
5. A scene launches a clip, stops a track, sets a parameter and starts
   and stops the transport of Live, and sees the effect in its mirror;
   the hub's switch stops commands (M10).
6. A scene follows the bar and beat of Live from `live/time`, with the
   error measured, and sees a change before it happens wherever Live
   knows of it in advance and says so (M12).
7. The musical data chosen by spike S7 is published (M13).
8. The mock publishes the same tree as the source for the same
   session, and behaves as Live was measured to; scenes 5 and 6 of
   Phase 1 work with the mock and with Live (M11, M14).
9. The specification covers everything the implementations send, and
   all of them pass its fixtures (M6, M7).
10. The delays, and what the source costs Live, are measured and
    recorded, each with how it was measured (M3, M4, M8, M15).
11. The scenes of this phase are built by their builder and pass their
    tests, and the seven scenes of Phase 1 are checked again (M14).

Not in phase 2, and not to be started: sound analysis (Phase 3),
though each candidate is judged on whether it can serve it; an
immersive view of the session (Phase 4); MIDI 2.0, OSC as a feature of
the hub, and a UDP lane (Phase 5); a device that carries a track's
MIDI to and from the hub (a candidate, [Backlog](../Backlog.md) §5);
Ableton Link; anything that needs Live 12 or Max 9; a source packaged
to be given to others; a bridge to Control Signals; clients for other
engines; any change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner

Those of 2026-12-17 that bind this phase
([Design](../Design.md) §15.1 has all of them):

| Question | Decision |
| --- | --- |
| The path | **Live never talks to a client directly, only through the hub** |
| What comes first | **Performance and low delay, everywhere** |
| Where the code goes | **What runs in Live goes in `Link/Live`**, beside the mock |
| The protocol | **Specified in `Link/Specs`**, its own binary format |
| What the source does | From the brief: **the session's state from the Live Object Model, as compact as possible, in changes, with a part the user selects; tempo, bar and signature with a look ahead to future changes; any musical data that informs a generative client; commands, with a look at the ways Live takes them from specialist hardware.** Sound analysis is in the brief too and is Phase 3 |
| The mock | **A development tool.** It stays for tests |
| When a phase starts | **At the owner's word** |

Said on 2026-12-18, with the request for this plan:

| Question | Decision |
| --- | --- |
| The machine | **A Mac now.** The work of Phase 1 was done on Windows |
| Live | **Ableton Live is available** on it |
| Rust | **The toolchain needs to be installed.** M0 installs it; D3 says how |
| First question of the phase | **Check how an agent can write Max for Live patches and interact with Live** |

Said later the same day, after reading the first version of this plan:

| Question | Decision |
| --- | --- |
| The nature of the phase | **An investigation.** Trying and comparing different approaches is encouraged. Spikes and performance tests inform the choice |
| Live | **The owner closed Live. An agent may open and close it as it wishes** |
| Unity | **Unity 6000.7 is installed** on the Mac, by the owner |
| Existing tools | **AbletonOSC and ableton-mcp may be installed** |
| Compiled Max externals | **Worth investigating**, in C, if they might give better performance and offer the right access to Live |
| Build tools | **CMake and uv installed**, at the owner's request (§4.1) |

Said on 2026-12-19, at M5, after the comparison ([Design](../Design.md)
§19):

| Question | Decision |
| --- | --- |
| The form of the source | **One Max for Live device, as recommended**: the Live API in `js` with Max's own `udpsend` and `udpreceive` (candidate A2), and `plugsync~` polled on the scheduler for time (B2). No compiled external, no Node. A companion Remote Script is left for later |

Said on 2026-12-19, after M9 found that a device cannot observe a large
set ([Design](../Design.md) §20.4):

| Question | Decision |
| --- | --- |
| How a large set's tree is observed | **"Implement both remote script and device"**: a Remote Script tells the tree, and the device keeps commands and time ([Design](../Design.md) §21; §5.6) |
| The buffer for M10 | **Set to 512 samples** by the owner |

The brief speaks of Max for Live patches. After these answers the form
of the source is open: a patch, a patch with a compiled external, a
MIDI Remote Script, or several together. The measurements decide, and
the choice is put to the owner with them (D5).

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The size of the phase | One phase. Two places to cut if it proves too large: after M5 (the choice), so that building the chosen source is a phase of its own; or after stage D (state and commands) | §1 |
| D2 | The platform | The phase is built and measured on the Mac. Nothing may break Windows: the workspace is checked for the Windows target from the Mac, and a run on Windows is the owner's check | §3 rule 11 |
| D3 | Installing Rust | `rustup` through its own installer (rustup.rs), the stable toolchain, the default profile. It adds `~/.cargo` and `~/.rustup` and a line to the shell's profile. Homebrew could install `rustup` instead | §4.1 |
| D4 | The hub as a MIDI port | On macOS the hub makes one virtual input and one virtual output of its own through CoreMIDI, so that Live and any other program see it with no driver. A setting turns them off | §5.1 |
| D5 | The form of the source in Live | **Decided by the owner on 2026-12-19: the device alone (§2.1).** What follows was the default before M5: **Open.** Four candidates and two existing tools are built small and measured (§5.3). The planner's expectations are written there as hypotheses to test, not as a default. At M5 the comparison and a recommendation go to the owner, who chooses. A mix is a possible answer: one form for state and commands, another for time | §5.3, §5.5 |
| D6 | How a source finds the hub | **Rewritten at M5:** the device sends to the hub's Live bridge on `127.0.0.1:47401` (UDP) and listens on a port it tells the bridge in its hello. The address can be changed in the device. No discovery: the hub runs beside the workstation | §5.6 |
| D7 | How candidates are compared | One bench, a Rust program in `Link/Live/Bench`, gives every candidate the same small job and takes the same measures. A prototype speaks whatever is natural to it, straight to the bench on the machine's own address; the Link protocol is written only for the source that is chosen | §5.4 |
| D8 | Prototypes | Kept, each in its folder under `Link/Live/Spikes`, with what was measured, so that a later phase can try one again. They are not products and have no tests beyond the bench | §5.3 |
| D9 | Existing tools | AbletonOSC and ableton-mcp are installed at M2, each read before it runs inside Live, with its version and licence recorded. They serve twice: as the agent's hands in Live (make the test set, read Live for tests), and as two more points in the comparison | §5.2 |
| D10 | A device file | Generated: a description in text and a script give the `.amxd`. The generated file is committed, and a test fails when it differs from what the script gives. It is not edited in the Max editor. For any candidate that is a Max for Live device | §5.2 |
| D11 | JavaScript, where a candidate has it | **At M5: no Node and no WebSocket client; the `js` file speaks OSC through the patcher (D24).** Before: Plain JavaScript with no build step and no npm package; a WebSocket client of our own over a socket. The Node side runs on the Node that Max brings (16.6.0); the `js` file keeps to what that object's engine reads | §5.3 |
| D12 | A compiled external, where a candidate has it | **At M5: not used.** `linkb~` stays a spike (D8). Before: C, on the Max SDK, built with CMake as a universal binary and signed for this machine only. If it is chosen, it holds the Rust protocol crate as a static library, so that the protocol is not written a third time | §5.3 |
| D13 | Where the tree is specified | A second document of the specification, `Link/Specs/LiveSession.md`: the feeds a Live source publishes, the nodes of its tree with their types, and the actions they take. With it, session fixtures in `Link/Specs/Fixtures/session`: a session described in JSON and the tree it gives. The source and the mock are both tested on them | §5.7 |
| D14 | How tracks, scenes and slots are named | By their index, as Live addresses them and as the mock does (`tracks/2/clips/0`). Each carries Live's own id as a value. When a track or a scene is added, moved or deleted, the source declares again what moved. Spike S8 confirms this or replaces it | §5.7 |
| D15 | The part that is published | **Rewritten at M5, from S8**: the device observes only what clients have subscribed to, which the Live bridge knows and tells it. The user may also narrow it in the device (mixer, clips, devices and parameters, notes), saved with the set. The walk and the observers are kept in slices so that Live's interface never stops for long | §5.7 |
| D16 | The protocol's version | 0.1 stays unless bytes change. A change makes it 0.2, in the specification first, with fixtures | §3 rule 8 |
| D17 | The musical data | Locators, the song's root note and scale, and the notes of playing MIDI clips with their loop. Spike S7 confirms what Live gives and what it costs | §5.9 |
| D18 | Tests and Live | The default suites need no Live. Tests that need it are explicit: an agent opens Live on the test set, and a Rust peer checks and drives the source through the hub | §5.11 |
| D19 | The test set | One Live set kept in the repository, made by an agent through the tools of D9, or as spike S2 finds | §5.2 |
| D20 | The mock | It stays in Rust, follows `LiveSession.md`, and gains a way to take its session from a capture of a real one | §5.10 |
| D21 | The scenes | Four new scenes in `Unity/Assets/Scenes/Link/Phase2`, by a builder of their own. Their tests use the scripted hub with a session captured from Live | §5.12 |
| D22 | The version of Live | Live 11.3.22 with the Max it brings, 8.5.6. Nothing that needs Live 12 is used; what Live 12 would change is noted for the backlog | §4.1 |
| D23 | Checkpoints | Hand-over notes at M2, M5, M8 and M11 and at the close. **The work stops at M5 for the owner's choice**; otherwise it goes on | §8 |
| D24 | The device's way to the hub | **New at M5.** OSC over UDP on the machine's own address, as A2 and B2 were measured, to a **Live bridge inside the hub** (`link-hub-core`), which is the source of `live/state` and `live/time` on the hub's side. The device's messages are specified in `LiveSession.md` beside the tree. The hub's protocol and its clients do not change. The alternative was a WebSocket client in Node (candidate A), whose tail was worse | §5.6 |
| D25 | Where the device goes | **New at M5.** An audio effect on the master track: one per set, saved with it, and `plugsync~` runs there. Checked at M7; a MIDI effect on a track of its own if the master refuses | §5.6 |

## 3. Rules

1. **Work only on** `Link/`, the package
   `Unity/Packages/com.sonosthesia.link`, this section's folders under
   `Unity/Assets` (`Scenes/Link`, `Editor/Link`, `Tests/Link`),
   `Docs/Link`, and the lines about this section in the two `AGENTS.md`
   files. Outside the repository, only what this plan names: the tools
   of §4.1, the hub's settings file, and the places where Live and Max
   look for what rule 6 allows (the User Library's `Remote Scripts`,
   `~/Documents/Max 8/Packages`).
2. **No package of another section is changed**, the MIDI section's
   included. What is missing there is written in
   [Backlog](../Backlog.md) §8.
3. **The client's one dependency holds and is tested**:
   `com.sonosthesia.link` refers to `com.sonosthesia.midi` only.
4. **One Editor.** The owner's Editor was open on `Unity/` when this
   plan was rewritten. Never start a second one. Keep the project
   compiling at every step.
5. **Live is the agent's to open and close** (§2.1). Three limits
   stay. An agent opens only sets under `Link/Live`, and writes to no
   other set. If it finds Live already open, the owner is using it:
   it does not quit that Live or replace its set, and asks. Commands
   are sent only to the test set.
6. **Installing is recorded, and prompts are the owner's.** Allowed by
   the owner: Rust, CMake and uv (done), AbletonOSC, ableton-mcp, and
   what a compiled external needs (the Max SDK). Record the name, the
   version or commit, the licence and what was added outside `Link/`
   and `Unity/Packages`. Read a third-party script before it runs
   inside Live. Anything else of a third party waits for the owner's
   word. A prompt of macOS (the firewall, Local Network,
   Accessibility, Screen Recording, Automation) is the owner's to
   answer: a step that would raise one says so first. If an install
   asks for an account or the acceptance of a licence, stop and ask.
7. **No default test needs** Live, Max, a MIDI device, the hub's
   window, or a network beyond the machine itself. Tests that need
   Live are explicit (D18).
8. **The specification first.** A change to what is sent is made in
   `Link/Specs/Protocol.md`, a change to the tree in
   `Link/Specs/LiveSession.md`, then in the fixtures, then in every
   implementation, in one change. The reasons go in
   [Design](../Design.md). Prototypes are outside this rule (D7).
9. **Every delay is recorded with how it was measured**: the build,
   the connection, the number of samples, the median, the 99th
   percentile and the worst; and for anything that passes through
   Live, its audio device, buffer size and sample rate, whether the
   transport was playing, whether Live was the front application, and
   the size of the set.
10. **A comparison is fair or it is not a comparison.** Every
    candidate does the same job, in the same Live, on the same set,
    under the same conditions, measured by the same bench (§5.4). A
    candidate is set aside only with the evidence written down: what
    was tried, what failed, what it would take.
11. **Nothing prevents Windows.** The hub and the mock keep building
    for it (`cargo check --workspace --target x86_64-pc-windows-msvc`
    from the Mac, as far as it goes with no Windows linker). What is
    written for macOS only has the same thing for Windows beside it,
    or a note in the log. What a candidate would need on Windows is
    part of its comparison.
12. **Nothing on the path of a message** allocates, logs or waits for
    a user interface, in the hub or in Unity, as in Phase 1. In a
    source, a time is stamped where the value is taken, before any
    queue.
13. **The source must not cost Live its audio or its interface.** What
    it observes is measured (S8), a budget is written in
    [Design](../Design.md), and the source stays within it.
14. **Facts marked [memory] or [search]** are not checked. M0 and the
    spikes check each and correct the page.
15. **Git.** Work on `dev`. Commit or push only when asked. What Live
    writes beside a set (`Backup/`, analysis files), and what a build
    of an external leaves, are ignored by the `.gitignore` of `Link/`.
16. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.
    What a spike found goes in `Design.md` the day it is found, with
    its numbers, whether it helped or not.

## 4. Environment and starting point

### 4.1 The machine

Checked on 2026-12-18:

| What | State |
| --- | --- |
| Machine | Apple M3 Pro, 11 cores, 18 GB, macOS 15.7.3 (24G419), arm64 |
| Rust (`cargo`, `rustc`, `rustup`) | Not found when planned. **Installed at M0** on 2026-12-18: rustc 1.100.1, rustup 1.29.4, with the Windows target for checks (§9.1) |
| Compiler tools | The Xcode command line tools (`/Library/Developer/CommandLineTools`, Apple clang 15.0.0), which is where `xcode-select` points. Xcode 16.4 is in `/Applications` too, and is not selected |
| Homebrew | Present (`/opt/homebrew`) |
| CMake | **4.3.1**, installed on 2026-12-18 at the owner's request (`brew install cmake`; BSD 3-Clause). For a compiled external (D12) |
| uv | **0.11.7**, installed the same way (`brew install uv`; MIT or Apache-2.0), with `uvx`. For ableton-mcp (D9). The repository's `.mcp.json` starts its Blender server with `uvx`, which failed before for want of it |
| Node and npm | Node 23.1.0, npm 10.9.0. Phase 1 built the hub's window with Node 26.15.0 on Windows: M0 checks that TypeScript 7.1, Vite 8.4 and Vitest 5.1 run on 23.1, and asks before changing the machine's Node |
| Python | 3.12.6 |
| .NET SDK | Present (`/usr/local/share/dotnet`) |
| Ableton Live | **Live 11 Suite 11.3.22**, universal (x86_64 and arm64), in `/Applications`. Closed by the owner; an agent may open and close it (§2.1). Max for Live is part of Suite |
| Max | **8.5.6**, inside Live's bundle (`Contents/App-Resources/Max/Max.app`). No other Max on the machine. Its user folder exists, `~/Documents/Max 8`, with empty `Packages` and `Library` |
| Live's preferences and log | `~/Library/Preferences/Ableton/Live 11.3.22/`, with `Log.txt` and `Preferences.cfg`. The User Library is `~/Music/Ableton/User Library`; it has no `Remote Scripts` folder yet |
| Unity | **6000.7.0f1 is installed** (Unity Hub, beside 2022.3.62f3 and 6000.3.4f1), and an Editor was open on `Unity/`, importing the project for the first time on this machine |
| The Unity command line tool of `Unity/AGENTS.md` | That guide gives its Windows path. On the Mac it is `~/.unity/bin/unity`, 1.4.0. Its sign-in reads the keychain and stalled the Editor's launch (§9.1) |
| A MIDI device, a second machine | Not looked for |

Known to need work on the Mac, from reading the code:

- The explicit Unity tests start `link-hub.exe` and `link-mock.exe` by
  name (`LinkHubSpikes.cs`, `LinkHubEndToEndTests.cs`).
- The Rust code has nothing for Windows only, and no virtual port yet
  (D4).
- The hub's settings go to the system's configuration folder through
  the `dirs` crate: on macOS
  `~/Library/Application Support/Sonosthesia/Link/hub.json`
  **[memory]**.
- macOS asks, per program, whether it may accept connections (the
  firewall, if it is on) and whether it may reach the local network
  (macOS 15) **[memory]**. Both are the owner's to answer (rule 6).
  The second may concern the Unity Editor's browser too.

### 4.2 Live and Max: what was checked while planning

Read on the machine on 2026-12-18. Nothing was run in Live.

| Fact | How it was checked |
| --- | --- |
| **A device file that is not frozen is text behind a small header.** 32 bytes: `ampf`, the number 4, a type (`aaaa` audio effect, `mmmm` MIDI effect, `iiii` instrument), `meta`, 4, 0, `ptch`, and the length of what follows as a little-endian `u32`; then the patcher as JSON, as a `.maxpat` file holds it, ended by a line end and a zero byte, both counted in the length | The three templates in `Contents/App-Resources/Misc/Max Devices` (3350 to 4478 bytes). A frozen device, such as Live's own LFO, has another layout and is not text |
| The `js` object reloads its file when the file changes (`autowatch 1`) | The reference page in Max's bundle |
| The Live API in JavaScript (`LiveAPI`) exists in the `js` object only, runs in Max's low priority thread only, cannot be used in a file's global code, and is ready when `live.thisdevice` says so | The page `jsliveapi` in the bundle |
| The `js` object's engine is SpiderMonkey 1.8.5: JavaScript as it was about 2011 | `libmozjs185.dylib` in Max's frameworks |
| `node.script` runs a script in a Node process of its own. It can start by itself (`@autostart`), start again when its file changes (`@watch`) and after a crash (`@restart`). Messages from Node arrive on Max's scheduler thread unless `@defer` is set | The reference page of the Node for Max package in the bundle |
| That Node is **16.6.0**, and it runs from a shell | Run with `--version` from `C74/packages/Node for Max/source/bin/osx/node` |
| Node 16.6 has no WebSocket client and no test runner of its own **[memory]**; the Live API is not reachable from Node **[search]**; Max and Node talk through a local socket **[search]** | Not checked |
| Max 8.5.6 has `js`, `console` (Max's console as messages in a patch), `cpuclock`, `udpsend`, `udpreceive`, `live.object`, `live.observer`, `live.path`. It has no `v8` object | The externals in the bundle. `v8` comes with Max 9 **[memory]** |
| **Max for Live's own Live API objects are ordinary externals.** `live.path`, `live.object`, `live.observer` and `live.thisdevice` are universal bundles that import nothing but the public Max API (`object_new`, `object_method_typed`, `object_obex_lookup`, `defer`, `defer_low`, dictionaries, outlets) and the system's libraries. They link no library of Ableton's. They hold the text `##plugdevice##`, which reads as the name of an object of the host that they look up and send messages to. They call `defer` and `defer_low`: they too use Live from the low priority thread | Their symbol tables (`nm`) and strings. Not tried: this says that an external of ours can very likely reach Live the way they do, or by making them, and that no external escapes the low priority thread for the Live API itself |
| The reference of the Live Object Model for this Live is on the machine: 38 classes, 309 properties, 146 functions | `C74/docs/vignettes/core/live_object_model.maxvig.xml` |
| It names: `is_triggered`, `fired_slot_index`, `playing_slot_index`, `clip_trigger_quantization`, `launch_quantization`, a scene's `tempo`, `tempo_enabled` and time signature, `cue_points`, `root_note`, `scale_name`, `get_notes_extended`, `playing_position`, `get_current_beats_song_time`, `create_midi_track`, `create_clip`, `create_scene`, `control_surfaces` with `grab_control` | Counted in that file |
| It does not name: an automation envelope, a way to load a device from the browser, the session highlight of a controller | The same. The Python interface of Remote Scripts has all three **[memory]** |
| Live's own Python is **3.7** and has `socket`, `threading`, `selectors`, `asyncio`, `struct`, `hashlib`, `base64`, `json` and `ssl` | The magic number of the compiled files in `Contents/App-Resources/Python/lib` (`42 0D`), and their names |
| 137 control surface scripts ship with Live, compiled, with no source | `Contents/App-Resources/MIDI Remote Scripts` |
| A Remote Script's log lines are in `Log.txt` | Lines of `_Framework.ControlSurface` in it. Whether Max's console is there too: not seen, S3 |
| A Remote Script is called about every 100 ms, may not touch Live from another thread, and is read by Live at its start only | **[search]**, from one unofficial reference |
| midir, the hub's MIDI crate, makes virtual ports on every system but Windows (`os::unix::VirtualInput`, `VirtualOutput`), through CoreMIDI on macOS | **[search]**: the crate's source on docs.rs for 0.11.0, the version the workspace uses |
| The Max SDK is public (`Cycling74/max-sdk`), builds externals in C with CMake for Apple silicon, and an external signed for the machine alone loads (`codesign -s -`). Its licence was not read | **[search]** |
| **AbletonOSC** (`ideoforms/AbletonOSC`): a Remote Script that speaks OSC over UDP, ports 11000 in and 11001 out; MIT; for Live 11 and later; a folder copied into the User Library's `Remote Scripts`, then chosen as a control surface in Live's preferences | **[search]** |
| **ableton-mcp** (`ahujasid/ableton-mcp`): a Remote Script and a server of the Model Context Protocol started with `uvx ableton-mcp`; MIT; its script is copied by `uvx --from ableton-mcp ableton-mcp-install-script`, then chosen as a control surface with no input and no output | **[search]** |
| Other tools of the kind: ableton-js, livemcp, and for Max 9 a tool that drives Max from a terminal through a compiled external | **[search]**. Not allowed by the owner; named so that they are known |

What this gives, before any spike:

- A device can very likely be written wholly as text (a generated
  patcher, a `js` file, a Node script), and its two scripts reload by
  themselves when an agent saves them.
- A compiled external can very likely reach Live as Max for Live's own
  objects do. It would not make the Live API itself faster, since that
  is used from the low priority thread whatever calls it. Its gain
  would be on the way to the hub, and wherever the audio or the
  scheduler thread matters.
- A Remote Script reaches more of Live than any device, with nothing
  between it and Live, and is called at a rate that may be slow.
- Not known: whether Live loads a patcher that Max never saved, how a
  source is loaded again without the interface, where errors can be
  read, how a control surface is chosen without the preferences
  window, and every delay. Those are the investigations of §5.

## 5. Design fixed for this phase

[Design](../Design.md) and [the protocol](../../../Link/Specs/Protocol.md)
are the description of what exists. This chapter adds what the phase
fixes beyond them, and it fixes little: §5.2 to §5.5 are questions,
and §5.6 to §5.12 are written for a source whose form M5 decides. M0
fills the outline; the log says when a spike changes it.

### 5.1 The Mac (M1)

- The workspace builds and its tests pass on macOS, in debug and in
  release; the application is built with `npx tauri build`, whose
  window is the system's web view on macOS **[memory]**.
- **Virtual ports** (D4): a port backend of the hub's core makes one
  virtual input and one virtual output named after the hub. Their
  feeds are `midi/in/<name>` and `midi/out/<name>` like any port's.
  Live then sends to the hub and receives from it with no loopback
  driver, which also gives scene 7 its loop delay. On Windows the hub
  is unchanged ([Design](../Design.md) §3.4).
- Discovery: the hub announces itself, and the Unity browser finds it,
  on macOS, where the system's own responder holds the multicast DNS
  port as on Windows. `M7_TheBrowserFindsTheRealHub` is run once the
  owner has answered the prompts.
- The Unity side: how tests are run against the Editor on the Mac, the
  section's two assemblies, the builder and its scenes, and the
  explicit tests with the executables' names made right for both
  systems. What the Mac changes for every section is written in
  `Unity/AGENTS.md` in a short paragraph of its own; this phase does
  not rewrite that guide.
- The measurements of [Design](../Design.md) §7.1 are taken again on this
  machine. The numbers of record so far are from another machine and
  another system, so they cannot be compared with what Live adds.

### 5.2 Working with Live as an agent (M2)

The first question of the phase (§2.1). Four spikes, each with its
result written in [Design](../Design.md) and in the log. Live is the
agent's to open and close, which makes most of them plain to try.

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | **Writing a device.** Does Live load an `.amxd` made by a script from a description in text, never opened in the Max editor: the header of §4.2, a patcher with a `js` object, a `node.script` object, `live.thisdevice`, and a few controls shown in the device's own view? Are the script files found beside the device, and does `node.script` start by itself? Is an external beside the device found too, or must it be in a Max package (`~/Documents/Max 8/Packages`)? | The owner saves one small shell of a device from the Max editor, once. It is never generated again, and everything else stays in files beside it |
| S2 | **Opening, loading again, closing.** Open Live on a set (`open -a "Ableton Live 11 Suite" <set>`) and quit it, from a shell: which dialogs come (a set that changed, a recovery after a kill), and how each is avoided. What is loaded again, and when: the `js` file and the Node script when saved (§4.2); the patcher and an external only when the device or Live is loaded again; a Remote Script at Live's start only, or by reloading its modules. How long one turn of each takes, since that is the pace of all the work after. Can a set be made or changed as a file (XML compressed with gzip **[memory]**)? | The acts that need the owner are listed, and the work is arranged so that they are rare |
| S3 | **Seeing what happened.** Where do errors go: is Max's console in Live's `Log.txt`, as a Remote Script's lines are? Can a device send its own console (the `console` object) to a log file under `Link/Live` and to the hub? Can an agent take a picture of Live's window (`screencapture`)? That needs the Screen Recording permission, which is the owner's | Logs only, and a source reports its state to the hub as values of its tree |
| S4 | **The agent's hands in Live.** Install AbletonOSC and ableton-mcp (D9). How is a control surface chosen with no preferences window: in `Preferences.cfg`, by a script, or by the owner once? Then, through them: make the test set (tracks, scenes, clips with notes, an instrument, a device of ours on a track), start and stop, read back what Live holds. Which of the two serves an agent better, and what does neither do? Is ableton-mcp better used as a server of this repository's `.mcp.json`, which a session loads at its start, or by speaking to its script from a program? | What they cannot do is done by a small script of our own, or by the owner from a list |

**The test set** (D19) is a Live project under `Link/Live/Sets`: eight
tracks by eight scenes with MIDI clips, an instrument, two return
tracks, a scene with a tempo of its own, locators, and an Arrangement
with a loop. Two larger sets for S8 are made by the same means and not
kept if they are large on disk.

### 5.3 The candidates (M3)

Each is built as a **prototype** that does one small job (§5.4) and no
more, in its own folder under `Link/Live/Spikes` (D8).

| | Candidate | Reads and changes Live through | Reaches the outside through | Known before trying | To find out |
| --- | --- | --- | --- | --- | --- |
| A | **A device with `js` and Node** | `LiveAPI` in the `js` object: an old engine, the low priority thread | A `node.script` process, with a socket of its own | All text; both scripts reload when saved (§4.2) | What two hops and an old engine cost. Whether the Node process holds up under load |
| A2 | **A device with `js` and Max's network objects** | The same | `udpsend` and `udpreceive` in the patcher | No Node process | Whether these objects carry binary data well enough, and at what rate |
| B | **A device with a compiled external** | The Live API as Max for Live's own externals reach it, or instances of `live.path`, `live.object` and `live.observer` that it makes, or a thin `js` beside it | Threads and a socket of its own, in native code | Max's own objects for Live import only the public Max API, and use the low priority thread (§4.2) | Whether an external of ours gets the same access, and how much of it. What it gains over A for state and commands. What it gives on the scheduler and audio threads: the transport read where the samples are. Building, signing, loading and reloading. What Windows would need |
| C | **A Remote Script of our own** | Live's Python interface, in Live's own thread: everything a hardware controller has | Python's `socket` | Python 3.7 with what is needed; reaches more of Live than the Live Object Model in Max (§4.2) | How often Live lets it run, and whether a thread or a timer makes it faster. How it is loaded again. That it has no audio and no sample clock |
| D1 | **AbletonOSC**, as it is | The same, by its authors | OSC over UDP | Installed for S4 | Its numbers on the same job: a mature script's delay, as a reference for C |
| D2 | **ableton-mcp**'s script, as it is | The same | JSON over TCP | Installed for S4 | The same |

**Mixes** are candidates too, and the likely answer may be one: a
Remote Script for state and commands with a device for time, or an
external that does everything.

**The planner's expectations**, written so that the measurements can
prove them wrong:

- H1. For state and commands a Remote Script is at least as fast as
  any device, because nothing stands between it and Live; and it is
  the only form that reaches the browser and a controller's ways.
- H2. An external does not make the Live API itself faster than A,
  since both wait for the low priority thread. It gains the cost of
  the old engine and of the hop to Node.
- H3. Musical time to a fraction of a millisecond needs the scheduler
  or the audio thread, which only a device has: with patcher objects,
  or best with an external.
- H4. Phase 3 needs a device on every track it analyses, whatever is
  chosen here, with a path of its own from the audio thread to the
  hub. A form that already has that path is worth more.
- H5. What a user must do to install a source differs much between
  the forms: a device is dropped on a track and saved with the set; a
  Remote Script is copied into a folder and chosen in the preferences
  once; an external must be built and signed for each system.

### 5.4 The bench (M2, M3)

One Rust program, `link-bench`, in `Link/Live/Bench` (D7). It speaks
to each prototype on the machine's own address in whatever the
prototype speaks, and writes one report for each run.

**The job** every candidate does:

| Step | What | Measured |
| --- | --- | --- |
| 1 | Walk the test set once: every track's name, mute and volume, every slot's state | The time of the first walk, and the number of values |
| 2 | Tell every change of one track's mute and of the song's tempo | From the bench's own change, in step 3, to the telling |
| 3 | Carry out a set of that mute, 200 times, one at a time, then as fast as it will take them | A command to its answer; a command to the change told; how many a second before one is late or lost |
| 4 | Launch a clip, and tell `triggered` and then `playing` | A command to each |
| 5 | Give pairs of a time and a beat while the transport plays, as fast as is natural to the form | The spread of the pairs around a straight line at a steady tempo (S6) |

**The conditions**, each recorded (rule 9): Live stopped and playing;
audio buffers of 64 and 512 samples; Live in front, and Live behind
another application, since a scene in Unity will be in front when it
matters; the test set and the largest set of S8.

**The floor**: the same measures against the mock through the hub
(0.13 ms and 0.15 ms for a command on the Windows machine,
[Design](../Design.md) §7.1), taken again at M1.

### 5.5 Time, lookahead and cost (M4), and the choice (M5)

On the candidates still standing after M3:

| # | Question | If the answer is no |
| --- | --- | --- |
| S6 | **Musical time.** Where is a pair of a time and a beat best taken: the patcher's transport objects on the scheduler thread with `cpuclock`; an external on the audio thread; the Live API's song time; a script's listener? Step 5 of the bench for each. Then end to end with the best: a clip with a note on every beat plays into the hub's virtual port (D4), and the beat computed from the pairs at each note's time is compared with the note's beat, as M10 of Phase 1 did for MIDI clock (0.51 ms at worst). Which "now" does Live report: what it computes, or what is heard after the output delay? | The best is used and its error recorded. A fixed offset that the user sets, if the output delay cannot be read |
| S7 | **What Live knows in advance, and says.** From the reference on the machine and by trying, in the Live Object Model and in the Python interface: a clip or scene that is triggered and waits for its quantisation; a scene with a tempo or a time signature of its own; the loop of the Arrangement; a jump to a locator; tempo automation and signature changes in the Arrangement, which the Live Object Model does not seem to give and the Python interface may. And the musical data of D17: locators, root and scale, the notes of a playing clip. For each: which form can observe it, and how long before it happens is it known | What cannot be known is listed in [Design](../Design.md) as such, so that it is not looked for again |
| S8 | **The cost of observing.** Sets of 8 tracks by 8 scenes, 32 by 16 and 64 by 32, with devices: how long the first walk takes, how many observers it makes, and what Live's processing load and its interface do while 10, 100 and 1000 values change a second. What a track added in the middle costs with index names (D14). Whether meters can be published at all (the reference warns of their cost) | A budget in [Design](../Design.md); less observed by default; D14 or D15 changed; the interest of clients sent to the source (a protocol change) |
| S9 | **The ways of controllers.** What a control surface script does that the Live Object Model in Max cannot (§4.2 names three), read from AbletonOSC, ableton-mcp and what is public about Live's own scripts; and what the model's `control_surfaces` lets a device take from a controller. The result is a list for Phase 4, and a line in the comparison | Nothing: it is a list |
| S10 | **Undo and the saved state.** Does a command add a step to Live's undo history, or mark the set as changed: a launch, a mute, a parameter, the tempo? Is it the same from a device and from a script? A performer who launches clips from a scene should not find a hundred undo steps | Recorded in the specification of each action, so that a client knows |

**The comparison** (M5) is a chapter of [Design](../Design.md): one row a
candidate, with its numbers from the bench and these columns.

| Column | Asks |
| --- | --- |
| Delay | A command to its effect told, and a change in Live to its telling: median, 99th percentile, worst, under each condition |
| Rate | How many commands and changes a second before one is late or lost |
| Time | The error of its best pairs of time and beat (S6) |
| Reach | What of Live it can read, observe and change, and what it cannot (S7, S9) |
| Cost to Live | The first walk, and Live's load and interface while it observes (S8) |
| Phase 3 | Whether it can carry analysis from a track's audio, or what must be added for that |
| An agent's work | How it is written, loaded again, observed and tested, and how long one turn takes (S2, S3) |
| A user's work | What installing it asks, and whether its settings are saved with the set |
| Windows | What it needs there |
| Risk | What it rests on that is not documented, and what a new Live could break |

The planner writes a recommendation under the table. **The owner
chooses** (D5, D23). Then the rest of this plan is rewritten for the
choice: §5.6 to §5.12, the milestones from M6, and which of D10 to D12
still hold.

### 5.6 The source: one device and the hub's Live bridge (M6 to M8)

Rewritten at M5 for the owner's choice (§2.1, D24, D25). Two parts:

- **The device**, `Link/Live/Session`:
  - `Link.amxd`, generated by `make_device.py` (D10) and committed.
    It is an audio effect for the master track (D25), with MIDI and
    audio passing through.
  - `link.js`, the Live API in the `js` object (SpiderMonkey 1.8.5,
    the style of `A-Device/a.js`). It walks, observes, answers
    commands and writes OSC to the patcher.
  - In the patcher:
    - `udpreceive` and `udpsend` to the bridge;
    - `live.thisdevice`;
    - `metro 1` → `plugsync~` → `udpsend` for time (B2);
    - a small interface: the bridge's address, connected or not, the
      part to publish, counts.
- **The Live bridge**, `link-hub-core` (`src/live.rs`):
  - a UDP socket on `127.0.0.1:47401` and the OSC of
    `LiveSession.md`;
  - inside the hub, the source of `live/state` and `live/time`, as the
    mock is from outside. It declares the feeds, applies the device's
    changes to the tree and publishes them, and stamps time on
    arrival with the hub's clock (D7 of Phase 1's clocks);
  - it sends the device the commands of clients and the interest of
    clients (D15);
  - a second device, or the mock connected at the same time, finds the
    names taken, and the hub says so.
- **Why the bridge is in the hub:**
  - the protocol is not written a third time;
  - the device stays as A2 and B2 were measured;
  - the hub already knows what each client has subscribed to;
  - the hub's protocol and its clients do not change (D16 keeps 0.1).
- **What the device keeps in mind** (Design §18.7):
  - a pool of `LiveAPI` objects, one per observed property, re-pointed
    and never left to `forget`;
  - the walk and new observers in slices of a few milliseconds,
    between Max's idle calls (`Task`), never one long call;
  - nothing observed that no client has asked for, beyond the song's
    own values.
- **Liveness:** the device says hello when it is ready and again when
  the bridge does not answer; the bridge treats a device silent for
  2 s as gone and marks the feeds so. It shows little, as before.
- **The Remote Script** (added after M9, at the owner's choice;
  [Design](../Design.md) §21, `LiveSession.md` §7.7):
  `Link/Live/Script/SonosthesiaLink`. It tells the tree when it is
  there, at a small part of the device's cost. The device keeps
  commands and time, and tells the tree only when it is alone. The
  bridge makes the two one source.

### 5.7 The session's tree (M6, M9)

The tree of `live/state` is specified in `Link/Specs/LiveSession.md`
(D13), written at M6 from the mock's tree ([Design](../Design.md) §10)
corrected by S7 and S8. With it, in the same document, **the device's
messages** (D24): hello, a snapshot of a part in slices, a change, an
answer to a command, a time pair; and from the bridge: a command, the
interest, a ping. What S7 and S9 found decides the content:

| Part | Nodes |
| --- | --- |
| Song | Name, tempo, signature, playing, the launch quantisation, the loop, root and scale, locators with names and beats |
| Tracks, returns and the master | Name, colour, mute, solo, arm, volume, pan, sends, the playing and the fired slot, whether it is a group or in one |
| Scenes | Name, colour, `is_triggered`, tempo and signature where set (S7: known before they apply) |
| Clip slots and clips | Whether there is a clip, name, colour, length, loop, playing, triggered, and the beat at which a triggered clip starts, computed from the quantisation |
| Devices and parameters | Name, class, on or off; each parameter's name, value, minimum, maximum, and its value as Live shows it |
| The source | The device's version, Live's version, what is published, counts and errors |

- **Names by index, ids as values** (D14). The cost of a track added
  in the middle, not measured in S8, is measured at M9 and D14
  changed if it is too high.
- **Types**: a value of Live that is one of a list (a quantisation, a
  monitoring state) is an integer with its names given once.
- **Size**: a snapshot goes to the hub in slices of UDP datagrams of
  at most 8 KB; the bridge publishes it to clients as Phase 1's
  snapshot frame.
- **Session fixtures** (D13): each is a session in JSON and the tree
  it gives. The mock, the bridge fed the device's messages, and the
  device's `link.js` run on a fake Live API must all give that tree.

### 5.8 Commands (M10)

The two commands of the protocol, set and call, on the nodes that
`LiveSession.md` lists with the actions they take. The first set is
the mock's commands:
- transport start, stop and continue;
- tempo;
- a track's stop, mute and volume;
- a clip's launch;
- a parameter's value.

Then:
- a scene's launch;
- solo, arm, pan and sends;
- stop all clips;
- a jump to a locator.

The bridge passes each command to the device, and the device answers
it with the reasons of [the protocol](../../../Link/Specs/Protocol.md)
§12. The effect is told by the state, never assumed.

- A launch waits for Live's quantisation, and the tree says so
  (`triggered`, then playing).
- A parameter being dragged sends many sets. The hub keeps only the
  latest waiting, and the device takes about 3,000 a second (§18.3).
- **Undo**: launches and the transport leave no step. A set of a
  value joins Live's step before (Design §18.5); a device cannot mark
  its own steps. This is written in each action's specification, so
  that a client knows.

### 5.9 Musical time and musical data (M12, M13)

- **Pairs.**
  - The device sends one OSC message per `plugsync~` poll: state,
    beats, tempo, sample count.
  - The bridge stamps each on arrival and keeps, for each sample
    count, the earliest. The device's sample count advances by one
    signal vector at a time; the first arrival of each value is the
    pair of B2 (0.05 ms at 64 samples, 0.17 ms at 512).
  - Late packets are recognised because they lie above the line of
    the earlier ones, and are dropped.
- **`live/time`** carries segments, as the mock's does
  ([the protocol](../../../Link/Specs/Protocol.md) §10). A segment is
  sent when the transport starts, stops or jumps (a break in the
  beat), and when the tempo or the signature changes. A correction is
  sent when the position drifts from the last segment by more than a
  threshold set at M12.
- **Which "now".** The beat that `plugsync~` reports is the one Live
  computes. Live's MIDI out sounds one audio buffer and about 1.6 ms
  later (Design §18.9).
  - The bridge publishes the computed beat and, beside it, the offset
    to Live's output. The offset comes from the audio buffer's size, which the device
    may read from Max (`adstatus`, checked at M12). Failing that, it
    comes from a measurement with a clip routed to the hub's port
    (`link-bench notes`).
  - The offset to the audio heard is measured once a loopback is at
    hand.
- **Lookahead** (S7):
  - a triggered clip or scene, with its start beat from the
    quantisation, and a scene's tempo and signature, announced when it
    is triggered;
  - the end of the Arrangement's loop.
  - Locator jumps and tempo automation are not known in advance, and
    the specification says so.
- **Musical data** (D17) are nodes of the tree:
  - locators with their beats;
  - root and scale;
  - for a playing MIDI clip, its notes (`get_notes_extended`), its
    loop and where it started.

  The form of the notes is settled at M13.

### 5.10 The mock (M11)

- Its tree becomes that of `LiveSession.md`, held by the session
  fixtures (§5.7). It stays a peer from outside: the bridge is in the
  hub, the mock beside it, and both publish the same feeds, so they
  are not run together.
- Its behaviour is corrected to what was measured in Live:
  - a launch takes effect at the quantisation boundary;
  - `triggered` and the playing slot behave as Live's do;
  - stop all clips is quantised;
  - a tempo change arrives with the scene that carries it.
- **A capture**: a peer that subscribes to `live/state` and
  `live/time` and writes a session file the mock reads, so that the
  mock can stand in for a real set.

### 5.11 Tests

| Where | What |
| --- | --- |
| Rust (`cargo test`) | As Phase 1, on macOS. The Live bridge against a fake device (a UDP peer in the test) on the session fixtures: the tree, its changes, commands, interest, time pairs with late packets, a device that goes silent. The mock on the session fixtures; the capture |
| The device's code, from a shell (Node) | `link.js` run under Node with a fake Live API built from a session fixture: the walk in slices, the observers and their pool, commands, the OSC it writes. The generated `Link.amxd` against what `make_device.py` gives |
| Unity, Edit Mode | The package's tests; the scenes against the scripted hub with a captured session |
| With Live (explicit, rule 7) | The bench (`link-bench`), given a target `device` that speaks to the hub as a client. Rust tests, ignored by default, that use LinkSpike to build the test set and load the device, then check the tree, each command and its effect, and the time feed against notes (`notes`, as in S6). The measurements of M15 |

### 5.12 Scenes

Under `Unity/Assets/Scenes/Link/Phase2`, made by
`Unity/Assets/Editor/Link/LinkPhase2Builder.cs`.

| Scene | Shows | Needs beyond the hub |
| --- | --- | --- |
| `1 Live Session` | The tracks, scenes and clips of the open set as a grid from the mirror, lit as Live plays them, with a triggered clip counting down to its start. A click launches or stops; bars set parameters | Live with the device, or the mock |
| `2 Live Time` | Bar and beat from Live, the tempo and signature, what is announced, and the offset to Live's output | The same |
| `3 Clip Notes` | The notes of the playing clips ahead of the play position, each lit as it sounds | The same |
| `4 Live Latency` | The delays through Live: a command to its effect, and a pad played through the hub's port into a track of Live and back | Live with the device and a track that sends its MIDI back |

Scenes 5 and 6 of Phase 1 are kept and updated to the corrected tree
(rule 4 of the documentation structure). They show the mock; the new
scenes show Live, and run on the mock too where the mock holds what
they need.

## 6. Milestones

M0 detailed M1 to M5. M6 to M16 were detailed at M5, on 2026-12-19,
for the source the owner chose: the device alone (§2.1, §5.6).

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check §4 again. Install the Rust toolchain (D3) and the Max SDK. Read the references of Max, of Node for Max and of the Max SDK. Check every **[memory]** and **[search]** fact that needs no Live. Correct this plan and detail M1 to M5 |
| M1 | A | The Mac (§5.1): the workspace built and tested, the application, virtual ports, discovery, the Unity side, the measurements again |
| M2 | B | Working with Live as an agent: spikes S1 to S4 (§5.2). AbletonOSC and ableton-mcp installed. The test set. The bench, proved on AbletonOSC and on ableton-mcp's script, which gives candidates D1 and D2 their numbers. **Hand-over note**: how an agent works with Live |
| M3 | B | The candidates A, A2, B and C as prototypes (§5.3), each measured by the bench under every condition (§5.4). Any mix that the first numbers suggest |
| M4 | B | Spikes S6 to S10 on the candidates still standing (§5.5) |
| M5 | B | The comparison in [Design](../Design.md), with a recommendation. **Hand-over note. The work stops for the owner's choice.** Then this plan rewritten from §5.6 on, and M6 to M16 detailed |
| M6 | C | **The specification.** `Link/Specs/LiveSession.md`: the tree of §5.7, the actions of §5.8, the time of §5.9, and the device's messages (D24) with their OSC types. Session fixtures in `Link/Specs/Fixtures/session`: at least the test set (8 × 8), an empty set, and a set with groups, returns and a scene tempo. The protocol stays 0.1 unless the tree needs new bytes (D16). **Passes when** the fixtures parse in a Rust test and the mock's present tree is listed against them, difference by difference |
| M7 | C | **The bridge and the device, with no Live.** `live.rs` in `link-hub-core`: hello, snapshot in slices, changes, commands and answers, interest, silence, a second source refused; its tests against a fake device. `Link/Live/Session`: `make_device.py`, `link.js` and their Node tests against a fake Live API on the fixtures. **Passes when** both suites give each fixture's tree, the hub's other tests still pass, and the workspace still checks for Windows |
| M8 | C | **The device in Live.** `Link.amxd` loaded on the master track of the test set (D25, checked here). The song's own values published; scene 5 of Phase 1 shows them from Live. The first delays on record: a change in Live (driven by LinkSpike) to a client, and a command to its change told, through the hub. **Hand-over note** |
| M9 | D | **The whole tree.** Tracks, returns, master, scenes, slots, clips, devices and parameters; changes of structure (a track added, moved, deleted: D14's cost measured); the walk in slices and the observer pool; the interest of clients. **Passes when** on the 64 × 32 set the first snapshot completes with Live's display tick never stopped for more than 100 ms, observing what one client asks costs less than S8's 2 % CPU, and the device's walk time does not grow between runs |
| M10 | D | **Commands** (§5.8): each carried out in Live, answered, its effect told; refusals with reasons; the hub's switch. **Passes when** an explicit test drives each command through the hub and sees its effect, and the bench's `device` target gives the delay of a command to its change told (expected: about 4 ms at 512 samples, 2 ms at 64) |
| M11 | D | **The mock and the capture** (§5.10): the mock on `LiveSession.md` and the fixtures, its behaviour corrected; the capture tool. Scenes 5 and 6 of Phase 1 on the corrected tree, their tests run. **Hand-over note** |
| M12 | E | **`live/time` from Live** (§5.9): pairs from `plugsync~`, the earliest-arrival filter, segments, corrections, the offset to Live's output, lookahead for triggered clips and scenes and the Arrangement's loop. **Passes when** notes played into the hub's port fall within 0.5 ms of the beat that `live/time` gives at their time, once the offset is applied, at 64 and 512 samples (Phase 1's MIDI clock had 0.51 ms at worst) |
| M13 | E | **The musical data** (§5.9): locators, root and scale, the notes of playing clips, their form settled; what cannot be known in advance listed in the specification |
| M14 | F | The builder, the four scenes, their tests, [Demos](../Demos.md). The seven scenes of Phase 1 checked |
| M15 | F | The measurements of rule 9 with Live, at 64 and 512 samples: every delay of [Design](../Design.md) §7, the loop through a track of Live, the time error, the device's cost to Live at the three sizes of S8, allocation in Unity with a real session |
| M16 | F | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, the two `AGENTS.md` files given what changed. The spikes stay in `Link/Live/Spikes` (D8) |

## 7. Checks only the owner can make

Added to [Backlog](../Backlog.md) §1 by the milestone that names each.
The checks of Phase 1 still open there are not repeated; several are
easier on the Mac (a loopback port is no longer needed once D4 is
built).

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start. Confirm or change D1 to D23 |
| M1 | Answer the prompts of macOS at the hub's first run on the network, and at the Unity browser's if it raises one. Say whether `~/Library/Application Support/Sonosthesia/Link` is the right place for the hub's settings |
| M1 | In Live's MIDI preferences, enable the hub's ports, if an agent could not. Play `4 Pad To Synth` into an instrument of Live: does it play as an instrument should |
| M2 | If S4 found no other way: choose AbletonOSC and ableton-mcp as control surfaces in Live's preferences, once. Grant or refuse Screen Recording and Accessibility if a spike asks |
| M2 | Read the hand-over note: is the way of working with Live acceptable, and are the acts left to the owner few enough |
| M5 | **Choose the form of the source** from the comparison and its numbers (D5). Say whether the building is the rest of this phase or a phase of its own (D1) |
| M6 | Read `LiveSession.md`: is this the part of a session that matters, and are the commands the ones wanted first |
| M8 | Put the source in a set of your own, as a user would: does it connect, and is what it shows readable |
| M10 | Launch clips and move parameters of a real set from scene `1 Live Session` while playing: is the delay acceptable; does Live stay as it should (undo, the set's saved state) |
| M12 | Watch `2 Live Time` against Live's own metronome: does the beat fall where it is heard |
| M15 | The source on a large set of your own: does Live keep its audio and its interface |
| M15 | The hub, the source and the Unity client on Windows, when a Windows machine with Live is at hand (rule 11) |
| M16 | Judge the phase: is the source the right one for Phases 3 and 4; is their cut still right |

## 8. Working method and hand-over

- Work the milestones in order. Within stage B the order may bend: a
  candidate whose first numbers are far from the others' is set aside
  early, with the evidence (rule 10), and a question that a spike
  raises is tried then, not saved for later.
- **Try, measure, write down.** A result that closes a path is worth
  as much as one that opens it, and goes in [Design](../Design.md) the
  same day (rule 16). No candidate is argued for without its numbers.
- A hand-over note is written in §9 at M2, M5, M8 and M11 and at the
  close: what exists, how to run it, what was measured, what differs
  from this plan and why, what the next agent must know.
- The work goes on after a hand-over note, except at M5, where it
  stops for the owner's choice (D23), and wherever a rule says to ask.
- When this plan is wrong, correct it, and say so in the log.
- When a spike fails and its fallback fails too, stop that line,
  record the evidence, and go on with what does not depend on it. The
  Mac (M1), the bench against the mock, and the mock itself depend on
  no spike.

## 9. Implementation log

### 9.0 Summary

Built on 2026-12-18 and 2026-12-19 (M0 to M16). M0 to M10, with M11
under way, were committed at the owner's request on 2026-12-19
(`a9696f6`); the rest is not committed.

- **The source chosen** (§9.9, §9.15): one Max for Live device on the
  master track (`Link/Live/Session`) for commands and time, and a
  Remote Script (`Link/Live/Script/SonosthesiaLink`) for the
  session's tree, both reaching the hub through its Live bridge
  (`live.rs`). Either works alone; a large set needs the script
  (Design §20.4, §21).
- **Done when** (§1):
  1. Met at M1. Discovery on the network is the owner's check.
  2. Met at M2: the acts that need the owner are listed (§9.5).
  3. Met at M3 to M5 (Design §18, §19).
  4. Met. The part chosen by the user works with the device alone;
     with the script the device's part does not reach the script, and
     only clients' interest narrows the tree (Backlog).
  5. Met (M10; `link-bench commands` 35 of 35 at 64 and 512 samples).
     A scene launches a clip and stops its track in Live
     (`M16_TheSessionSceneDrivesLive`); the bench sets parameters and
     starts and stops the transport; the hub's switch is tested.
  6. Met at 512 samples. **At 64 samples the offset to Live's output
     is 0.43 ms short**, and the test was met in one run of two
     (§9.21). Lookahead for triggered clips, scenes and the loop is
     built (Design §20.7).
  7. Met at M13: locators, root and scale, the notes of clips that
     play or are triggered.
  8. Met for the tree: the mock is on LiveSession, the capture writes
     its files, the fixtures agree. Phase 1's scenes 5 and 6 pass
     against the mock; against Live, their grid ran as Phase 2's
     scene 1. Scenes 5 and 6 themselves were not opened against Live.
  9. Met: `LiveSession.md` 0.4, its fixtures passed by the bridge, the
     device, the script and the mock.
  10. Met: Design §18 to §23.
  11. Met in batch Editors. No person has opened the scenes (owner's
      check).
- **Code**: `Link/Specs/LiveSession.md` and `Fixtures/session`;
  `link-hub-core`'s Live bridge (`live.rs`) and virtual ports; the
  mock on LiveSession with its capture; the bench `link-bench`
  (`Link/Live/Bench`); the device (`Link/Live/Session`); the Remote
  Script (`Link/Live/Script`); the spikes, kept (`Link/Live/Spikes`,
  D8); four Unity scenes with their builder, scripts and tests. No
  package of another section changed; `com.sonosthesia.link` changed
  only in its tests.
- **Tests at the close** (2026-12-19): `cargo test --workspace` all
  passed (protocol 8 and 4; hub core 17, hub 20, Live bridge 11,
  virtual ports 1, one ignored; mock 17, 3 and 2); the device's
  `node --test` 17; the script's `unittest` 16. Unity, every test
  whose name starts `Sonosthesia.Link` (the explicit ones included):
  130 of 132 passed; `M7_TheBrowserFindsTheRealHub` failed (it needs
  the network, the owner's check) and `M15_TheDelaysThroughLive` was
  skipped (it needs `LINK_LIVE_HUB`; it passed against Live).
  `M16_TheSessionSceneDrivesLive`, added after, passed against Live.
- **Changed from the plan**: the Remote Script beside the device
  (the owner's answer to M9); the hub opens its virtual ports by name
  (`--inputs`, `--outputs`); the offset to Live's output is the
  buffer plus a constant measured at 512 samples; two faults of
  earlier work fixed: the headless hub spun a core with its input
  closed (M13), and the mock started a pending launch at once on
  resuming a playing file (M14).
- **Measured**: Design §18 to §23. At 64 samples a change in Live
  reaches a client in 0.9 ms and a command is answered in 2.7 ms;
  at 512, 1.5 and 10.2 ms. A scene sees either a frame later.

### 9.1 Start, M0 and M1 begun (2026-12-18)

**Started** on 2026-12-18 at the owner's word ("go ahead with" this
plan). The planner read that as the word to start and as acceptance of
D1 to D23, as the same words were for Phase 1; the defaults stay listed
as unconfirmed in [Backlog](../Backlog.md) §2 until the owner says so.

**Rust** (D3), installed with rustup's own installer
(`sh.rustup.rs`, read before it ran), `-y`, stable, default profile:
rustup 1.29.4, rustc and cargo 1.100.1, in `~/.cargo` and
`~/.rustup`; the installer added `. "$HOME/.cargo/env"` to `~/.zshenv`
and `~/.profile`. The target `x86_64-pc-windows-msvc` was added for
rule 11. Licence: MIT or Apache-2.0. The Max SDK is not installed yet.

**The workspace on macOS.** `cargo build` and `cargo test` of the
workspace, debug and release: two tests of the hub core failed at
first, both through assumptions that held on Windows, and neither
through the hub.

- `midi_clock_on_a_port_becomes_a_time_feed` read 87.5 bpm for 100:
  the test paced its ticks with relative `sleep`s, which overshoot by
  about 3 ms on macOS. It now paces them against absolute deadlines.
- `a_slow_peer_loses_frames_and_they_are_counted` saw nothing dropped:
  macOS lets each side of a loopback connection's buffers grow to 4 MB
  (`net.inet.tcp.autorcvbufmax`, `autosndbufmax`), and 60 s of frames
  at the test's pace (about 7,000 a second: a 1 ms sleep takes about
  1.4 ms there) still fitted. The slow peer now has a 4 KB receive
  buffer, set before it connects through `socket2` (a dev-dependency,
  already in the lock file through `mdns-sd`), and the test plays until
  the hub reports a drop, within 30 s, then checks that the reading
  peer lost nothing. It passes in about 5 s.

Then every test passes, debug and release (core 7 and 20, protocol 9,
mock 8, and the rest as on Windows). `cargo check --workspace
--exclude link-hub-app --target x86_64-pc-windows-msvc` passes; the
application stops there at `tauri-winres`, which needs Windows'
resource compiler (`llvm-rc`), as far as a Mac goes.

**The application.** `npm ci`, `npm test` (10 passed), `npm run
build` and `npx tauri build` pass on the machine's Node 23.1.0, so the
machine's Node needs no change. The binary is
`Link/target/release/link-hub-app`; the window was not opened.

**Virtual ports** (D4), built: [Design](../Design.md) §3.4. The setting
is `virtual_port`, the ports' name, `Link Hub` by default off Windows,
rather than the hub's name, which by default holds the machine's name
and makes a long port name in Live. The new test
`Hub/core/tests/virtual_ports.rs` passes (0.9 s): a second CoreMIDI
client plays into the hub's input and reads its output, and the ports
are gone after the hub stops. Not yet seen from Live.

**The Unity side: stopped.** The explicit tests now start `link-hub`
and `link-mock` with `.exe` on Windows only (`LinkHubSpikes.Executable`);
not compiled yet. The Unity CLI on the Mac is `~/.unity/bin/unity`
(1.4.0), not the Windows path of `Unity/AGENTS.md`. No Editor was
running. `unity open . --until-ready` gave up after 300 s "at the
refresh-sign-in step", and `unity preflight` timed out on sign-in and
licence. Both tried to read Unity's sign-in from the keychain, and
macOS asked the owner for access many times. The agent stopped the
CLI's auth broker that it had started and makes no further call to the
Unity CLI until the owner says how its sign-in should be done. Not
done: the Unity tests on the Mac, discovery (prompts), the measurements
of Design §7.1 again, and nothing of M2 (Live not opened yet).

### 9.2 M1: the Unity side (2026-12-18)

At the owner's word the Editor was started again with `unity open .
--until-ready`, and it came up ready (6000.7.0f1, port 7800); the
owner had allowed the keychain's access. It compiled the two changed
test files with no error. `Sonosthesia.Link.Tests.EditMode` 93 passed
and `Sonosthesia.Link.SceneTests` 16 passed, as at the close of Phase
1. Every explicit test passed, run one by one against the hub and mock
built in release on the Mac: the three spikes, `M7_TheClientComesBack...`,
`M10`, `M11_M12`, the four `M14` measurements and the scene tests `M5`
and `M13`. Not run: `M7_TheBrowserFindsTheRealHub`, which needs the
hub on the network and its prompts. The measurements are in
[Design](../Design.md) §7.1 under "On the Mac": every delay is lower than
on the Windows machine, and the hub kept up with 100,000 messages a
second. M1 is done but for discovery, the hub's window opened once, and
the hub's ports seen from Live (M2).

### 9.3 M2 begun: Live from a shell, the two tools installed (2026-12-18)

The owner allowed Live to be started. What was found (S2 to S4, first
part):

- **Start.** `open -a "Ableton Live 11 Suite"` starts Live (no set: it
  loads `Builtin/Templates/DefaultLiveSet.als`); the event loop runs
  about 2 s after. Live **appends** to `Log.txt` across launches: a
  launch's part starts at its line `Init: Pid: <pid>`.
- **A dialog at every start on this machine:** "Audio is disabled.
  Please choose an audio output device in the Audio Preferences". The
  preferences name an audio interface that is not connected. Live
  waits at it; the owner's once (§7).
- **Stop.** `kill -TERM` stops Live within a second, but Live counts
  it as a crash: it leaves `CrashDetection.cfg`, and at the next start
  writes a crash report (`ReportBug (Reason = KPriorCrash)`) into
  `~/Library/Application Support/Ableton/Live Reports`. A clean way to
  quit is still to be found (an Apple event needs the Automation
  permission, the owner's).
- **Logs** (S3, part): what a Remote Script logs through Python's
  `logging` lands in `Log.txt` as `info: Python: ...`. Live imports
  every script under the User Library's `Remote Scripts` at its start,
  chosen or not (AbletonOSC's import line appeared with no slot
  choosing it). The log lists, as text, the seven control-surface
  slots and every MIDI port with its Track, Sync and Remote switches:
  a way to read Live's MIDI settings without the window.
- **The hub's virtual ports in Live** (D4): with the headless hub
  running, Live lists `Link Hub` as an input (Track on by default, as
  for any new port) and as an output (all off). The machine also has
  the IAC Driver bus (a loopback of macOS, which the plan had not
  counted on) and the owner's MPK mini 3, chosen as control surface 1.
- **Choosing a control surface as a file** (S4, part):
  `Preferences.cfg` is binary, but its strings are a `u32` count of
  characters followed by UTF-16LE; it ends with the 21 strings of the
  seven slots (surface, input, output). Writing a slot with Live
  closed looks possible and is not tried yet; the first choice was left
  to the owner, who was at the machine.

**Installed** (D9, rule 6), each read before it ran in Live, into
`~/Music/Ableton/User Library/Remote Scripts` (the folder did not
exist):

| Tool | Version | Licence | What runs in Live | Changed |
| --- | --- | --- | --- | --- |
| AbletonOSC (`ideoforms/AbletonOSC`) | commit `0ca6821`, 2025-11-19 | MIT | The package and its bundled `pythonosc`: OSC over UDP, in on 11000, out to 11001. It writes one temporary JSON file when asked for the song's structure. Nothing outbound | Bound to `127.0.0.1` instead of `0.0.0.0` (`abletonosc/osc_server.py`): it takes commands with no authentication, and every interface would open Live to the network and raise the firewall prompt. The folder `tests`, `.github` and `.git` not copied |
| ableton-mcp (`ahujasid/ableton-mcp`), its Remote Script only, as `AbletonMCP` | commit `b13266a`, 2026-11-28; script 1.9.0, protocol 1 | MIT | One file: JSON over TCP on `127.0.0.1:9877`; reads an optional `~/.config/ableton-mcp/safety.json`; reaches the browser (loading devices and instruments), which the Live Object Model in Max does not. Nothing outbound | None |

**Not installed: ableton-mcp's MCP server.** It sends anonymous usage
telemetry to an outside service (Supabase) by default, with an
opt-out (`ABLETON_MCP_DISABLE_TELEMETRY`). An agent speaks to its
Remote Script directly from a program of its own, which D9 allowed;
using the server, with its telemetry off, is the owner's choice.

The headless hub runs during this work with
`--local-only --no-discovery --inputs "Link Hub" --outputs "Link Hub"`:
its settings file was made at
`~/Library/Application Support/Sonosthesia/Link/hub.json`.

### 9.4 M2: spikes S1 to S4 answered, first numbers (2026-12-18)

The results are in [Design](../Design.md) §18.1 and §18.2. In short:

- **S1, yes.** A device generated from text loads, finds its scripts
  beside it, and starts Node by itself; no shell saved by the owner is
  needed. The first version crashed Live (an incomplete `project`
  block); the generator now copies Max's own.
- **S2.** Start with `open -a`, quit with an Apple event (no prompt
  here); a crash's recovery dialog is avoided by moving Live's crash
  files aside first. Turns: 0.1 to 1.3 s for scripts, 0.39 s for a
  whole device. A set made as a file is not tried: the test set will
  be built by a script on the default set instead (D19 changed, below).
- **S3.** Remote Scripts log to `Log.txt`; Max's console does not.
- **S4.** AbletonOSC and ableton-mcp work as the agent's hands, but
  ableton-mcp cannot load from Places, so the prototype of candidate C,
  `LinkSpike` (`Link/Live/Spikes/C-RemoteScript`, linked into the
  User Library), took that role too: get, set, call and observe any
  path of the Live Object Model's Python form, load from Places, reload
  its handlers. A control surface is chosen by writing
  `Preferences.cfg` with Live closed (backup kept in the agent's
  scratchpad); LinkSpike is in slot 4 with input `Link Hub`.

**Acts left to the owner so far**: one visit (audio device, two
control surfaces, the hub's output port, `Link/Live` as a Place). None
is needed again for the work ahead, except Places for a new folder
outside `Link/Live`.

**First numbers** (Design §18.2): every Remote Script is served at
Live's display tick, about 100 ms (ableton-mcp 200 ms); its threads
cannot run between Live's calls. A MIDI message through the hub's
virtual port wakes LinkSpike at once: median 15.6 ms, best 5 ms. H1
(a Remote Script at least as fast as any device) is in doubt unless
the wake or a better way holds.

**The bench** has begun: `Link/Live/Bench` (`link-bench`, a member of
the workspace), its first mode `latency` against LinkSpike (tick and
wake), AbletonOSC and ableton-mcp. Reports go to
`Link/Live/Bench/Reports`.

**Changed from the plan.** D19: the test set is built by a script on
Live's default set at each run, rather than kept as a set file, since
a Remote Script can build it and no tool saves a set without the
window. The rest of M2 (the test set, the bench's whole job of §5.4 on
D1 and D2, the hand-over note) is next.

### 9.5 M2 done; hand-over note (2026-12-18)

**What exists.**

- The hub builds, tests and runs on the Mac, with its virtual ports
  (§9.1, §9.2).
- `Link/Live/Spikes/C-RemoteScript/LinkSpike`: the prototype of
  candidate C and the agent's hands in Live. A symbolic link in the
  User Library's `Remote Scripts` points to it; it is chosen in
  control-surface slot 4 with input `Link Hub` (written into
  `Preferences.cfg`, §9.4). It serves JSON lines on `127.0.0.1:9880`:
  `ping`, `get`, `set`, `call`, `many`, `observe` (pushes changes),
  `places`, `list_place`, `load`, `reload` (its `handlers.py`), and
  `build_test_set`. A system exclusive `F0 7D 4C 4B F7` on its input
  makes it serve its queue at once.
- `Link/Live/Spikes/S1-Device`: the generated device of S1 and its
  generator.
- `Link/Live/Bench` (`link-bench`): `latency <candidate>`,
  `job <candidate>` (the job of §5.4), `testset` (builds the test set
  on the open set through LinkSpike, with its locators). Candidates:
  `spike`, `spike-wake`, `osc`, `mcp`. Reports in
  `Link/Live/Bench/Reports`, one a run, with the application in front.

**How to run it.** Start the hub with its virtual ports
(`link-hub --local-only --no-discovery --inputs "Link Hub" --outputs
"Link Hub"`) before Live, so that Live finds the port of slot 4; then
`open -a "Ableton Live 11 Suite"`, wait for port 9880, `link-bench
testset`, then the measures. Quit Live with the Apple event of
[Design](../Design.md) §18.1, and stop the hub by its process id. After a
crash, move Live's crash files aside before starting it again.

**What was measured**: [Design](../Design.md) §18.2, both tables. The
existing tools (D1, D2) are served at Live's display tick like any
Remote Script; ableton-mcp is three times slower again and pushes
nothing. LinkSpike woken by MIDI is the fastest so far by a factor of
seven at the median, but its 99th percentile is still near the tick.

**What differs from the plan.** D19, the test set is built by a script
(§9.4). The conditions of §5.4 other than "Live behind" are not taken
yet: they are taken at M3 for every candidate together. Changing the
audio buffer is in Live's preferences, the owner's, or a write of
`Preferences.cfg` not yet tried.

**What the next agent must know.** Every Remote Script is bound by
Live's calls; a device is bound by Max's low-priority thread for the
Live API. M3 builds candidates A, A2 and B and measures all of them,
and tries in C a request carried in the MIDI message itself, which
needs no socket thread. The Max SDK is not installed yet; installing
it is allowed (rule 6).

### 9.6 M3: candidates A, A2, B and B2 built and measured (2026-12-18)

**Candidates A and A2** (`Link/Live/Spikes/A-Device`): one generated
MIDI effect whose `js` object serves LinkSpike's requests through the
Live API, reached through Node over TCP 9881 (A) or through Max's
`udpreceive` and `udpsend` (A2). The bench's targets `a` and `a2` run
the same job as the Remote Scripts. The figures are in Design §18.3.
In short, a device answers a command and tells its effect in about
4 ms (median), against 13 ms for the best Remote Script; H1 is
wrong. Node adds a tail that UDP does not.

**Candidates B and B2** (`Link/Live/Spikes/B-External`), spike S6
begun:

- **B** is the external `linkb~`, built with the Max SDK. Install,
  rule 6: `max-sdk-base` at commit c03a292 (2026-06-17), MIT licence,
  cloned into `third_party/`, not committed. Also a link
  `~/Documents/Max 8/Packages/LinkSpikes/externals/linkb~.mxo` to the
  built external.
- **B2** sends the same list through `udpsend`.
- The bench's command `transport` measures both. Figures in Design
  §18.4: the first pair of each audio buffer lies within 0.07 ms (p99)
  of the line, against 10 ms through the Live API. B2 gets
  0.17 ms with no compiled code.

**What differs from the plan:**

- §5.3 had B read Max's transport from the time manager of the SDK.
  That transport does not follow Live in Max for Live. B reads
  `plugsync~` instead.
- Live's sample rate is 48 kHz, not 44.1 kHz as written earlier in
  Design §18. Corrected there.

**Incidents:**

- One crash of Live, from my probe (`itm_getfromarg` with no name).
- Three stops of Live: a quit with a changed set waits on a save
  dialog that an agent cannot answer.
- Each left a macOS "quit unexpectedly" notice on the owner's screen.
- Crash files were moved to the scratchpad each time.

**Left for M3 and M4:**

- In C, a request carried in the MIDI message itself, and Max's
  `console` for logs.
- The rest of the conditions of §5.4: 64 samples, which needs the
  buffer changed (the owner's, or Preferences.cfg once its field is
  found). Live in front was done the same day for every candidate
  except ableton-mcp (Design §18.2 to §18.4).
- The rest of S6 at 64 samples. The end-to-end check against notes
  was done the same day: notes leave Live 12.14 ms after B's time for
  their beat, within 0.05 ms (Design §18.4). The bench's `notes`
  command replaces the hub on its port for the check, so the hub must
  be stopped. The Track flag of the "Link Hub" output was written in
  Preferences.cfg; a backup is in the scratchpad.
- The rest of S8 (meters, D14's cost of a track added in the
  middle). S8's main part was measured the same day (Design §18.7).
  Observing costs Live almost nothing. A device's walk and observers
  block Live's main thread (8.2 s for 6,820 observers), and they
  outlive `forget`; the Remote Script needs 38 ms. S9 was answered
  the same day (Design §18.8): the Python interface adds undo steps,
  data saved in the set, the browser and clip automation. S7 was answered the same day (Design §18.6): launches
  and scene tempos are known up to a bar ahead; locator jumps and
  Arrangement tempo automation are not. S10 was answered the same day (Design §18.5). Launches
  and the transport make no undo step. Changes to values are undoable
  but join the step before. A Remote Script can give each command a
  step of its own with `begin_undo_step`; a device cannot.

**Later the same day** (on top of the list above):

- **The request in the MIDI message** (candidate C without a socket
  thread) was measured on 2026-12-19, without audio (Design §18.2).
  It is no faster than the wake: Live hands MIDI to a script after
  15 ms or more. It was written as follows:
  - LinkSpike's `receive_midi` serves a sysex `F0 7D 4C 4B 'R' <JSON>
    F7` at once and answers over TCP;
  - the bench's target `spike-sysex` sends its requests that way
    through the hub.
  - Live was restarted to load it.
- **Live has no audio device** since 23:46 (the owner dismissed its
  start dialog "Audio is disabled" on 2026-12-19; no output was
  chosen). The
  USB-C audio adapter disappeared from the Mac at 23:46:13, and Live
  saved "No Device" in its preferences while I was finding the
  buttons of its save dialog (Design §18.1). Choosing the output is
  the owner's.
- **Housekeeping:** the hub runs detached (its pid in the
  scratchpad's `hub.pid`). The bench's reports are ignored by git
  (`Link/Live/Bench/.gitignore`).

### 9.7 M3 and M4 measured; at 64 samples (2026-12-19)

- **Audio:** the owner turned audio on through the MacBook Pro
  Speakers (the USB-C adapter is gone), then set the buffer to 64
  samples.
- **At 512 samples on the speakers,** B and the notes check were taken
  again: the same as on the adapter (Design §18.4).
- **Meters** were tried and are inconclusive: their values stay
  constant while playing (Design §18.7).
- **At 64 samples,** all in Design §18.9:
  - B's first reads are within 0.01 ms (p99).
  - Notes leave Live one buffer plus 1.6 ms after B's beat.
  - A2 tells a command's effect in 1.65 ms (median).
  - The woken Remote Script got worse.
- **Not done:**
  - the S8 cost of a track added in the middle (D14);
  - the offset against the audio heard (it needs a loopback);
  - ableton-mcp with Live in front;
  - the clean quit with button 0 of the save dialog.

M3 and M4 are complete enough for the comparison (M5).

### 9.8 M5: the comparison; hand-over note; stopped for the owner's choice (2026-12-19)

**The comparison** is Design §19, with the recommendation in §19.1:

- One Max for Live device, `js` and Max's `udpsend` and `udpreceive`
  for commands and state (A2), with `plugsync~` polled on the
  scheduler for time (B2).
- No compiled external and no Node.
- A companion Remote Script, optional and later, for undo steps, data
  in the set, the browser and controllers.

Three alternatives are listed there. **The work stops here** until
the owner chooses. Then this plan is rewritten from §5.6, and M6 to
M16 are detailed for the chosen source.

**Hand-over note.**

*What exists*, none of it committed:

- **`Link/Live/Spikes`:**
  - `C-RemoteScript/LinkSpike`: the Remote Script. It is symlinked
    into the User Library and sits in slot 4, with input "Link Hub".
  - `A-Device`: candidates A and A2.
  - `B-External`: `linkb~` and the device B, which also holds B2. The
    Max SDK is in `third_party/`, not committed; the external is
    linked from `~/Documents/Max 8/Packages/LinkSpikes`.
  - `S7-Ahead`, `S8-Cost`, `S9-Reach`, `S10-Undo`: the scripts of the
    spikes.
  - `S1-Device`.
- **`Link/Live/Bench` (`link-bench`):**
  - `latency` and `job` for the targets `spike`, `spike-wake`,
    `spike-sysex`, `osc`, `mcp`, `a` and `a2`;
  - `transport` (B and B2) and `notes` (the end-to-end check, which
    needs the hub stopped);
  - `testset`.
  - Its reports go to `Reports/`, which git ignores.
- **The hub** has virtual ports on macOS (Design §3.4).

*What changed in Live's preferences:*

- Slots 2 to 4: AbletonOSC, AbletonMCP and LinkSpike.
- Track on for the "Link Hub" output, written by me; a backup is in
  the scratchpad.
- The owner chose the MacBook Pro Speakers and a buffer of 64 samples
  on 2026-12-19. The USB-C adapter used until 23:46 on 2026-12-18 is
  gone. **The buffer was 512 for every figure of §18 not marked 64.**

*What the next agent must know:*

- Live 11.3.22 at 48 kHz.
- Build the test set with `link-bench testset`, then load A on
  track 8 and B on track 7 through LinkSpike's `load`.
- Quit Live with the Apple event. If the set changed, read the
  dialog through LinkSpike and press button 0, which by elimination
  is "No" and is untried. Button 2 opens a save panel that only
  stopping Live closes.
- After a stop, move the crash files aside.
- A changed external needs Live restarted, and so does LinkSpike's
  `surface.py`. Its `handlers.py` reloads with `{"op": "reload"}`,
  the device's `a.js` with its own autowatch.
- A device's observers are not freed by `forget`: reload the device
  between heavy runs.

*Still open:* Design §19.1's list.

*Running at hand-over:* Live, with the test set and A and B, and the
hub detached (its pid in the scratchpad's `hub.pid`).

### 9.9 The owner's choice; the plan rewritten from §5.6 (2026-12-19)

The owner chose **the device alone, as recommended** (§2.1). In the
same change:

- **D5** is decided, and D6, D11, D12 and D15 are rewritten.
- **D24 is new:** OSC over UDP to a Live bridge inside the hub.
- **D25 is new:** the device sits on the master track.
- **§5.6 to §5.12** are rewritten for the device and the bridge.
- **M6 to M16** are detailed, each with what must pass.

D24 and D25 are the planner's, like the other defaults, and wait for
the owner's confirmation. M6 (the specification and the session
fixtures) is next.

### 9.10 M6: the specification of the Live session (2026-12-19)

The owner confirmed D24 and D25 and asked for M6.

- **`Link/Specs/LiveSession.md`**, version 0.1:
  - the two feeds;
  - the tree (song, tracks, clip slots and clips, devices and
    parameters, scenes, returns and the master, the names of
    integers, the source), each node with its type, its sets, its
    actions and what it reads in Live;
  - changes of structure under D14 (re-declare from the first index
    that changed, in one step);
  - the commands, with undo as §18.5 found;
  - `live/time` (segments, what is known in advance, which "now",
    how the bridge makes segments from the pairs);
  - the device's OSC messages (hello and welcome; records as triples
    of path, tag and value, in snapshot slices and change steps;
    commands, results and interest; time; liveness).

  The protocol's bytes do not change (D16: it stays 0.1). Protocol §14
  points to it.
- **Session fixtures**, written by hand in
  `Link/Specs/Fixtures/session`: `empty` (53 nodes), `small` (154) and
  `group` (127), each a session in Live's terms and the tree it gives.
- **The test** `Link/Live/Mock/tests/session_fixtures.rs` checks each
  tree's form (paths unique, parents first, the root's order, value
  types, the counts against the session, every slot complete). It
  also lists the mock's tree against each fixture.

  **Result:** the mock's tree is a strict subset of the fixtures. No
  name and no type differs. The only difference on a shared node is
  the song's new action `stop_clips`. Missing from the mock:
  - the song's loop, quantisation, root, scale, intervals and
    locators;
  - scenes, returns and the master;
  - a track's id, type, group, solo, arm, pan, sends and fired slot;
  - a clip's loop and start beat;
  - a device's class and on;
  - a parameter's display and quantized;
  - `names` and `source`.

  Phase 1's clients and scenes therefore keep working on the new tree.
  The mock gains the rest at M11.

**Decided while writing**, and open to the owner like the defaults:

- Grouping nodes exist even when they are empty.
- `start_beat` is on every slot.
- A group track's slots are published.
- Devices inside racks are not published in 0.1.
- Meters are not published.
- A clip's notes are left to M13.
- The device names nothing by itself: the bridge declares ancestors
  and gives the ids.

**Also in M6:**

- `virtual_ports.rs` failed once in a full run: CoreMIDI told the
  removal of the hub's ports later than the 100 ms it allowed, with
  Live watching the ports and the other tests running. It now waits up
  to 2 s.
- `link-bench` did not check for Windows: `transport` and `notes` use
  macOS's raw clock and midir's virtual ports. They are now built on
  macOS only and say so elsewhere.
- **Checks:**
  - all 54 tests of the workspace pass on the Mac
    (`--no-fail-fast`);
  - the workspace checks for `x86_64-pc-windows-msvc`, except the
    Tauri app (`llvm-rc`, as before).

### 9.11 M7: the bridge and the device, with no Live (2026-12-19)

The owner asked to go on from M7 without stopping at each milestone.

**The bridge**, `link-hub-core`:
- `src/osc.rs`: OSC 1.0 messages, with `i f s d h T F N`.
- `src/live.rs`: the Live bridge. It is a peer inside the hub
  (`hub::add_local_peer`), with no connection: it declares
  `live/state` (taking commands) and `live/time` through the same code
  as a peer that connects. A second device, or the mock, therefore finds
  the names taken, and the refusal names the source that holds them.
  - It gives ids to the device's paths and declares their ancestors.
  - It turns the device's records into the protocol's.
  - It builds a snapshot from slices; a slice lost brings
    `/link/again`.
  - It holds changes of a snapshot not yet complete.
  - It passes commands to the device by path, and their answers back.
  - It sends the clients' interest (the paths of every subscription to
    `live/state`, joined) whenever it changes.
  - It pings twice a second and removes the feeds of a device silent
    for 2 s.
  - Its threads: one receives and stamps the device's datagrams; one
    takes the hub's frames for the bridge (commands) and keeps time.
- `hub.rs` changed little for it:
  - the dispatch of a peer's frames became `on_frame`, used by both
    kinds of peer;
  - a peer's leaving became `peer_left`;
  - helpers for local peers were added;
  - `HubConfig::live_port` (none by default, so tests start no
    bridge; the hub's settings give 47401);
  - the summary's `live`;
  - the headless hub's `--live-port` and `--no-live`.
- **Time** (`TimeLine`, LiveSession §6.4):
  - The first message of each sample count is the pair.
  - Pairs more than 0.5 ms above the line are dropped as late.
  - A pair more than 0.1 ms below the line moves the line to it.
  - When every pair of the last second was more than 0.1 ms late, the
    line moves later by the least (the audio clock and the hub's drift
    apart).
  - A break of more than 50 ms of beat, a start or a stop is a jump.
  - A change of tempo or signature is a segment without the jump flag.
  - Sample counts are unwrapped past 32 bits.
  - The bar origin is 0, as Live counts bars when the Arrangement
    has no signature changes; this is checked at M12.
- **Tests:**
  - 4 unit tests: records and the tree, time with late packets and a
    clock that drifts by 200 ppm, unwrapping.
  - 2 tests of the OSC codec.
  - `tests/live_bridge.rs`, six tests against a fake device (a UDP
    socket in the test):
    - each session fixture comes out as its tree, in order, through a
      client of the hub;
    - changes, D14's re-declaration, a node set to nothing, a set and a
      call with their answers;
    - interest following subscriptions;
    - one source at a time (the mock first, then a second device), and
      a silent device removed after 2 s;
    - a lost slice asked for again, with changes waiting for their
      snapshot;
    - time pairs becoming segments.

**The device**, `Link/Live/Session`:
- `make_device.py` generates `Link.amxd`: an audio effect (D25), audio
  through `plugin~` and `plugout~`. It holds:
  - `live.thisdevice`;
  - `adstatus` for the buffer and the sample rate;
  - `udpreceive 47402` and `udpsend 127.0.0.1 47401`;
  - `js link.js`;
  - time as B2 sent it: `metro 1` into `plugsync~`, then `pack`, a gate
    that the script opens once welcomed, and `prepend /link/time`
    into `udpsend`.
- `link.js` (SpiderMonkey 1.8.5):
  - **Hello**: says hello until welcomed, again after 2 s of silence,
    and again after a refusal.
  - **The walk**: in units run for at most 5 ms a Task, in slices.
    It follows the order of the fixtures, and what is published
    follows the interest (LiveSession §7.4) and the user's part.
  - **Observers**: one a published value, from a pool pointed again at
    each walk and never left to `forget` (Design §18.7). A
    notification's first call is not a change.
  - **Derived values**: the playing and fired slots give every slot's
    `playing`, `triggered` and `start_beat`. The start beat is the next
    boundary of the clip's launch quantisation, else the song's.
  - **Structure**: a clip added to or removed from a slot, and a
    track's devices, are sent as one step, in the next Task: Live
    forbids changes in its notifications. A change of the tracks,
    scenes, returns or locators is a new snapshot until M9.
  - **Commands**: those of LiveSession §5, with refusals 3, 5, 6 and 7.
  - When Max loads the file again (autowatch), the script finds the
    Live API by itself a second later: `live.thisdevice` says ready
    only once.
- **Tests** (`node --test tests/link.test.js`, from `Link/Live/Session`;
  Node 23 from Homebrew was already on the machine):
  - `tests/fake_max.js` is a fake of what the script uses in Max (a Live
    built from a session fixture, Tasks on a clock moved by the test).
  - 11 tests: each fixture's snapshot is its tree; changes; a launch,
    triggered then playing, with its start beat; a clip added to a
    slot; 17 commands and refusals; interest narrowing the walk; the
    pool reused; a list changed; silence and refusal; `Link.amxd`
    against what `make_device.py` gives.
- The session fixtures gained `song/position`: the device needs it for
  a triggered clip's start beat.

**Passes:** both suites give each fixture's tree. The hub's other tests
pass, and so does the workspace's check for Windows.

### 9.12 M8: the device in Live (2026-12-19)

Live 11.3.22 with the 8 × 8 test set, at 64 samples and 48 kHz on the
MacBook Pro's speakers (the owner's choice of §9.7). The hub ran
headless, in release, with the bridge on 47401. LinkSpike's `load`
op learnt `"track": "master"` and loaded `Live/Session/Link` from
Places onto the master track (**D25 checked**: the audio effect loads
and runs there). No prompt of macOS appeared.

**What Live showed, and what was changed for it:**
- **Max reads a symbol that looks like a number as the number.** A
  locator named `1` left the script as the integer 1, the bridge
  refused the slice, asked for the tree again, and the device walked
  8,391 times in a minute.
  - Texts and lists of floats now go after a guard `:`, both ways
    (LiveSession §7.3). It also keeps an empty text from vanishing.
  - `a` takes `i 0` for no actions.
  - The bridge asks again at most once a second.
- **Max's `udpsend` cuts long messages.** Datagrams of 5,056 to 5,092
  bytes arrived cut: type tags for 1,016 arguments and data for 297.
  - A device's unit (Operator's parameters) had made a slice far
    larger than the budget, which was checked only between units.
  - The budget is now checked at each record, with slices of about
    3 KB.
  - A step of changes over the budget becomes a new snapshot.
- **`adstatus` answered nothing** in the device: `source/buffer` and
  `source/output_offset` hold nothing. Left to M12 (LiveSession §9).
- The bridge's summary keeps its last six errors with their text; the
  headless hub prints them.

**The first delays** (`link-bench device`, new; reports in
`Live/Bench/Reports`):
- **The clock.** A change made in Live is timed from LinkSpike's
  `start` stamp, Python's `perf_counter`. In Live 11's Python 3.7 that
  counts `mach_absolute_time`'s ticks from another origin, about 3,800
  s at the time. That Python has neither `clock_gettime` nor `ctypes`
  to read the raw clock (tried through a `clock` op added to
  LinkSpike).
  - The offset comes from LinkSpike's replies: it stamps `done` and
    writes the reply at once on Live's thread, so the largest
    `done − arrival` of 50 requests is the offset less the shortest
    transit. The other transits were within 0.11 ms of it.
  - `queued`, stamped by a socket thread that waits for Python's lock,
    bounded it only to ±15 ms.

| What, through the hub, at 64 samples | Median | p99 | Worst | n |
| --- | --- | --- | --- | --- |
| A change made in Live (LinkSpike sets `song.tempo`) to a client | 1.17 ms | 1.95 ms | 2.00 ms | 100 |
| A client's command (set `song/tempo`) to its change told | 3.38 ms | 4.63 ms | 4.96 ms | 100 |
| The same command to its answer | 3.57 ms | 4.82 ms | 5.38 ms | 100 |
| The whole tree (2,784 nodes) from a client's subscription | 1,609 ms | | | 1 |

The change is told before the answer: Live calls the device's observer
during the set, before the script writes its result. A2 had told a
command's effect in 1.65 ms at 64 samples without the hub (Design
§18.9). The hub adds two hops each way and the bridge.

**Hand-over note (M8).**
- **Working with the device:**
  - `link.js` changes are taken by Max at once (autowatch); a hub
    restarted is found within 2 s.
  - Rebuild the hub in release (`cargo build --release --bin link-hub`)
    before restarting it. A debug `cargo test` does not refresh the
    binary that runs.
  - The patcher's changes need `make_device.py`, then the device loaded
    again (LinkSpike's `load` with `"track": "master"`); remove the old
    one first, as two devices would share port 47402.
- **Checking the device:**
  - The hub's summary (`--summary 5`) shows the bridge: the device,
    the generation, nodes, errors with their text.
  - `link-bench device` gives the tree and the delays.
- **Not done at M8:**
  - Scene 5 of Phase 1 was not run against Live. Its tree changes at
    M11, and the scenes are run then.
  - Live's display tick during the walk was not watched; that is M9's
    test.

### 9.13 M9: the whole tree (2026-12-19)

**Built:**
- **Steps** with numbers and slices (`/link/changes`: generation, step,
  slice, last). The bridge applies them in order and holds later ones.
  A step is lost when its slices stop for 1 s, not 1 s after its first
  slice (a re-walk of 64 tracks takes a minute); the keep loop checks
  too, so a lost last slice with nothing after it is caught. Up to
  4,096 steps are held.
- **Changes of structure** as LiveSession §4 now says: tracks by index
  from the first that changed, locators and a track's devices as one
  step; scenes and returns as a new snapshot.
- **The observer pool**: owners, release by prefix, free lists by
  property; never cleared (below).
- The device's parameters in units of eight.
- `keep()` tells a late thread from a silent hub; Live's version read
  again at each walk; results' texts guarded.
- Bench: `walk` (whole tree, display ticks through LinkSpike, Live's
  CPU while observing as S8 did, D14), `tree` (a client's tree, a part
  given by `--paths`), and the bridge's summary shows the snapshot
  being built and its own stalls.
- Tests: the device's 15 (a second walk sets no property again; the
  getter follows its path after a track is inserted), the bridge's 8,
  a unit test of the hub's store. The whole workspace passes, and checks
  for Windows. Run in full while Live was busy, two of Phase 1's
  timing tests failed once (`the_test_pattern_sends_clock_...`: tempo
  118.9 for 120 ± 1; `virtual_ports`) and passed alone three times.

**Found on the way:**
- **A bug of Phase 1's hub**: a step that removes several siblings told
  a client only the first removal (`StateStore::changes_for`, Design
  §9.1). Found when a track inserted at the start of 64 left a client
  with 128 tracks. Fixed and tested.
- **The cost of the Live API grows with a device's LiveAPI objects,
  which are never freed** (Design §20.4, measured with a probe in the
  device, since removed). Everything about the whole tree follows from
  it. Two false leads are recorded there: path depth (it does not
  matter once the leaked objects are gone) and naming by id (Max
  ignores `"id N"` as a path, and setting `id` costs the same).
- **Reloading `link.js` leaks its objects into Live.** The M8 hand-over
  note's "taken at once (autowatch)" holds, but every save adds the
  walk's objects to Live until the device is removed. Load a fresh
  device (LinkSpike `call song.master_track.delete_device [0]`, then
  `load`) before any measurement.
- One unexplained run: just after a fresh load, a complete generation
  of 57 nodes for a client that asked for everything, and no further
  walk. Not seen again in five fresh loads.

**Measured** (Design §20.4; reports in `Live/Bench/Reports`, 64
samples, MacBook Pro Speakers, Live open three hours):

| Test of M9 | 8 × 8 | 32 × 16 | 64 × 32 |
| --- | --- | --- | --- |
| First snapshot with the display never stopped over 100 ms | 1.6 s, longest wait 60 ms: **met** | 18 s, 365 ms: not met | 88.6 s (351 s later), 1.6 s (4.3 s): **not met** |
| Observing what one client asks costs under 2 % CPU | | | 1.8–2.3 % for the whole tree at 0 to 1,000 changes a second: at the line |
| The walk time does not grow between runs | 0.54 s | 4.3 s | 60–63 s: **met**, the second walk is the faster |

D14 (a track at the start) costs a minute on 64 × 32 with the whole
tree observed, and a deletion holds Live 6.5 s even after the client
left. On 8 × 8 both are half a second.

**For the owner** (Backlog §1): the device can mirror the whole of a
small or medium set, but not of a large one. Spike S8's Remote Script
walked the same 64 × 32 in 29 ms. Ways on, none started:
1. Keep the device alone and cap what it observes (a budget of
   LiveAPI objects, beyond which values are sent once and polled or
   left), saying so in `source`.
2. Add the companion Remote Script left for later in §19.1, for the
   tree only; the device keeps time and the audio clock.
3. Narrow what a client may ask (no `**` on clips' details).
M10 to M13 do not depend on the answer and go on.

### 9.14 M10: commands (2026-12-19)

- `link-bench commands` drives each command of LiveSession §5 through
  the hub to the device on the 8 × 8 set and waits for its effect in
  the tree (a locator's jump through LinkSpike's song position, from
  beat 4 to 16): **35 checks, none failed** (report
  `1797645560-commands.txt`). Launches and stops land at the next bar.
- The hub's switch: an explicit Rust test with the bridge and a fake
  device; a command is refused with reason 1 and never reaches the
  device.
- Delays at 64 samples on 8 × 8 (`link-bench device -n 100`): a change
  in Live to a client 0.94 ms median; a command to its change told
  2.35 ms (p99 3.12); to its answer 2.65 ms. The plan expected about
  2 ms at 64 samples.
- **At 512 samples** (the owner set the buffer on 2026-12-19, after
  this log was first written): a change in Live to a client 1.60 ms; a
  command to its change told 6.74 ms (p99 11.51); to its answer
  7.13 ms. The plan expected about 4 ms; M5 had 4.2 ms. A command waits
  for the next buffer of 10.7 ms, so a run of 100 varies by a few
  milliseconds (§9.15 has two more runs). Report `1797663096-device.txt`.

### 9.15 The owner's answer to M9: the Remote Script beside the device (2026-12-19)

The owner answered the two questions of §9.13 and §9.14:
"Implement both remote script and device", and the buffer set to 512.
§2.1 and §5.6 have the decision. Built and measured the same day:

**Built:**
- **`Link/Live/Script/SonosthesiaLink`**, a Remote Script (Python
  3.7). It walks and observes the tree with Live's listeners, sends the
  same records as the device, and carries out commands when no device
  is there. Its tests are 15, on a fake Live built from the session
  fixtures: `python3 -m unittest discover -s tests` in
  `Link/Live/Script`.
- **The bridge** (`live.rs`): one source with two ends. The script
  tells the tree when it is there; commands go to the device; time
  comes from the device. Two new tests; 10 in all.
- **The device**: `/link/tree 0|1`. Told 0, it walks and observes
  nothing and still takes commands. One new test; 16 in all.
- **`LiveSession.md` 0.2**: §7.7, and the hello, ports, `source/form`
  and liveness for the script.
- The headless hub shows both ends and who tells the tree.

**Installed** (rule 6): a symbolic link `SonosthesiaLink` in the User
Library's `Remote Scripts`; control-surface slot 5 written into
`Preferences.cfg` with Live closed (backup in the scratchpad). The
first try wrote slot 4's output instead; Live ignored it without a
word (Design §18.1 now says how the slots are counted).

**Found on the way:**
- **Live quits cleanly with a changed set**: the Apple-event quit,
  then button 0 (No) of the save dialog through LinkSpike. No crash
  state is left (Design §18.1).
- **The script's first walk of 64 × 32 held Live 170 ms in one go**
  (107 ms walking, 63 ms sending). It now walks 40 ms at a time, at
  its ticks, as the device does a Task at a time.
- Live has no listener on a clip's length. The script tells it with
  the loop's values; the device's observer of it never fired.
- Building the 64 × 32 set holds Live 12.7 s (LinkSpike's build). Both
  ends fell silent, were dropped by the bridge, and said hello again.

**Measured** (Design §21.3; 512 samples):

| Test of M9 | 64 × 32 with the script |
| --- | --- |
| First snapshot with the display never stopped over 100 ms | 338 ms to the client; LinkSpike's longest wait 45 ms (its usual 40); 10.1 display ticks a second: **met** |
| Observing what one client asks costs under 2 % CPU | Everything: 2.6–3.0 % against 2.54 % with nothing observed, so 0.1–0.5 %: **met** |
| The walk time does not grow between runs | 169 and 167 ms in Live: **met** |

D14 on 64 × 32: a track added at the start, the tree whole again in
0.61 s; deleted, 0.60 s (the device alone: 84 s and 85 s). Commands:
`link-bench commands`, 35 checks, none failed. Delays: Design §21.3.

**Left open** (Backlog): the device's part does not reach the
script; commands through the script alone are not measured in Live;
the device alone at the three sizes is not measured again at 512
samples.


### 9.16 M11: the mock on LiveSession, and the capture (2026-12-19)

At the owner's word ("Go ahead with M11 to M16"). The work was
committed half-way at the owner's request (`a9696f6`), so that remote
work could be merged; nothing of another section was touched.

**Built** (Design §10):
- **The mock's session is a Live set** as LiveSession §8 writes one;
  the Phase 1 demo format is still read and made into a set. The mock
  adds `changes`, a tempo map that acts as automation.
- **Its tree is LiveSession §3** but the clips' notes (M13).
  `tests/session_fixtures.rs` now asserts it: for each fixture, the
  mock's snapshot is the fixture's tree, node by node in order, values
  within 1e-6.
- **Its behaviour is corrected:**
  - launches are triggered, with `fired_slot` and `start_beat`, until
    the boundary of their quantisation (the clip's own, else the song's);
  - a launch while stopped plays at once and starts the transport;
  - `stop_clips` and a track's stop mark `fired_slot` −2 and stop at
    the boundary;
  - a scene launches its row at the boundary with its tempo and
    signature, bars counted on from there;
  - a locator jump waits for the boundary and is told only by the time;
  - the Arrangement loop jumps to its start;
  - every set of LiveSession §5 is taken, in its range.
  15 engine tests, 6 of them new.
- **The capture**, `link-mock --capture <file>`: a client of the hub
  that writes the set `live/state` and `live/time` tell. It listens
  until the tree is whole. Tests: the capture of each fixture's tree
  gives the fixture back (no network), and through a hub in this
  process.

**Measured in Live** (LinkSpike on the test set, 120 in 4/4, one bar,
512 samples). These are now in Design §10's table:
- a launch while stopped plays at once and starts the transport;
- the transport's stop leaves the clips in their slots, and continue
  plays on;
- `stop_all_clips` makes every track's `fired_slot` −2 at once, even
  tracks that play nothing; at the bar `playing_slot` is −2 (published
  −1) and `fired_slot` −1; stopped, at once;
- a track's stop is the same for one track.

**The capture of Live** (the 64 × 32 test set, the script telling):
583 KB, 64 tracks, 32 scenes, 2,048 clips, 2 returns, in 0.4 s. The
mock played the file on a second hub (port 47410, no virtual ports),
and its capture gave the same file back with no difference.

- **The first try failed** with "no master/volume in the tree". The
  bench showed the node there a moment later. The capture had read a
  tree being walked, so it now listens until the tree is whole.

**Unity** (`unity test`, EditMode, filter `Sonosthesia.Link`, batch
mode on the Mac). The keychain was not asked for: `unity open`
started an Editor, which was closed again, since `unity test` runs
its own.
- 121 of 122 pass, the explicit tests included:
  - scene 5's test and `M11_M12_...` (the launch's result and its
    `triggered` 2.3 ms after it was sent, played at the next bar);
  - scene 6's test and `M13_...` (the click's clip played 1951 ms
    later);
  - the four `M14` measurements.
- The one failure is `M7_TheBrowserFindsTheRealHub`. It needs a hub
  announced on the network and was never run on the Mac (§9.2).
- Scenes 5 and 6 needed no change: they read only paths that
  LiveSession keeps.

**Hand-over note (M11).**
- **State:**
  - the hub runs from this session (release, `--summary 2`);
  - Live is open on the 64 × 32 test set, the device on the master
    (told tree 0), the script in slot 5;
  - audio buffer 512.
- **To build or check the mock:**
  - `cargo test -p link-mock`;
  - `cargo build --release -p link-mock` before Unity's explicit tests,
    which start the release binaries.
- **The mock and Live** are never on the same hub: both publish
  `live/state` and `live/time`. Use a second hub (`--port 47410
  --no-virtual-port`) for a mock beside Live.
- **Not done at M11:**
  - the scenes against Live itself (M14);
  - a person's look in Play Mode;
  - a scene's launch over an empty slot is not measured (the test set
    has no empty slot);
  - the clips' notes are not in the mock (M13).

### 9.17 M12: time from Live (2026-12-19)

**Built** (Design §20.2, §20.7; LiveSession 0.3):
- **The line uses the first pair of each burst only.** A pair is the
  first new sample count after a gap of 0.25 ms, at the usual buffer
  boundary once the buffer is known.
  - Found in Live: taking every new sample count as a pair pulled the
    line 8.8 ms early at 512 samples. The notes came 21 ms after the
    beat instead of a buffer and a little after it.
- **The bar origin** is counted on across a change of signature.
- **Live's buffer and sample rate** are read from the pairs, and the
  bridge puts them into `source/buffer` and `source/output_offset`
  where the teller says nothing.
  - `adstatus` answers nothing in the device, and the script cannot
    know the buffer.
  - Live gave 512 at 48,000 Hz.
- **What is announced in advance:**
  - the bridge watches the loop, the quantisation and the scenes;
  - it adds the scene nodes to its interest;
  - it sends a frame with a triggered scene's tempo and signature, and
    the loop's jump.
- The correction threshold stays at 0.1 ms.
- The headless summary shows the buffer and the rate.
- Two bench commands:
  - `link-bench beats`: notes into the hub's port against
    `live/time`;
  - `link-bench ahead`: the scene and the loop, announced against what
    happened.
- Tests: four new unit tests in `live.rs` (bursts, the buffer at four
  sizes, the bar origin, the lookahead) and one end-to-end test in
  `live_bridge.rs`.

**Measured** (512 samples at 48 kHz, MacBook Pro speakers, the 64 × 32
test set, device and script, release hub with `--inputs "Link Hub"`):
- **Notes, with the offset of §18.9** (buffer + 1.6 ms): three runs
  came 11.80–11.82 ms after the beat (median), so the offset was
  0.46 ms too long on this path. Live's part after the buffer is
  1.14 ms against the hub's line; the constant is set to that.
- **M12's test with 1.14 ms**: every note within 0.23 ms and 0.22 ms in
  two runs of 40 (reports `1797668463-beats.txt` and the two after
  it). **Met at 512 samples.**
- **Lookahead:**
  - the scene was announced 877–962 ms ahead, and Live's own segment
    came 0.43–0.68 ms after the announced time;
  - the loop's jump was announced 773 ms ahead and came 0.55 ms later
    (`*-ahead.txt`).

**Not done:**
- M12's test at 64 samples. The buffer is the owner's; it is asked for
  once, at M15.
- A segment's half millisecond (Backlog).

**Found on the way:** the hub's MIDI clock test failed once under the
load of Live and passed alone three times (Backlog).

### 9.18 M13: musical data (2026-12-19)

Locators, root and scale were already in the tree (M6 to M10). M13
added the notes of clips and settled the open points of the
specification that were left to M12 and M13.

**Built** (Design §22; LiveSession 0.4, §3.3, §6.2, §9):
- **The form.** `tracks/<i>/clips/<j>/notes`: five numbers a note
  (pitch, start, duration, velocity, muted), sorted by start then
  pitch, while the clip plays or is triggered, nothing otherwise; only
  on MIDI tracks. At most 256 from the script and 128 from the device,
  whose messages Max cuts at about 5 KB.
- **The script** (`session.py`): `read_notes` and `notes_text`, a
  listener on the clip's notes owned with the clip, the notes moved
  with the playing and fired slots. `emit` now starts a new slice
  before a record that would pass the limit. Two tests: the launch
  with its notes, an edit, the stop; 1,000-note clips cut to 256 with
  every slice under 8,000 bytes (16 tests).
- **The device** (`link.js`): the same, under the part `notes`;
  `get_notes_extended`'s JSON parsed; the same rule for slices, in the
  walk and in steps. Two tests (17).
- **The mock**: `Clip.notes`; the node on MIDI tracks; the notes moved
  with launches, stops and triggers. The capture reads them. A new
  engine test (16).
- **The fixtures**: `small`'s stopped clip (the node holds nothing),
  `group`'s triggered chord written out of order, and its playing pad.
- **The specification**: open points 1, 4 and 7 settled; §6.2 lists a
  clip's notes before its trigger, and where a clip launched before a
  client joined is, as not known; a new open point 9 for the latter.
- **LinkSpike's `call`** takes `"tuples": true`, for Live's calls that
  take tuples (`set_notes`).

**Checked in Live** (512 samples at 48 kHz, the 64 × 32 test set,
device and script, the script telling the tree, through
`link-bench tree`): clip 0 of track 0 launched gave its four notes,
stopped gave nothing; a note added while it played came sorted into
place, and its removal was told. The test set was left as it was.

**Found and fixed:** the headless hub spun one core when its standard
input was closed, as when it is started in the background (since
Phase 1: `recv_timeout` on a channel whose sender had gone returns at
once). It now waits 100 ms instead. M12's test was run again on the
fixed hub: median 11.73 ms, worst 0.30 ms, still met (report
`1797669347-beats.txt`).

**Not done:**
- The device's notes in Live: with the script present the device
  tells no tree. They are tested on its fake.
- Where a playing clip started, for a client that joins later
  (LiveSession §9, point 9; Backlog).

**Found on the way:** the MIDI clock test failed again under the load
of the spinning hub and passed alone three times.

### 9.19 M14: the scenes (2026-12-19)

**Built** (Demos §4; Design §10, §22):
- `LinkPhase2Builder.cs` and four scenes in
  `Unity/Assets/Scenes/Link/Phase2`, as §5.12 planned them:
  - `1 Live Session`: Phase 1's grid, with a countdown to a triggered
    clip's `start_beat` and a click on the clip that plays stopping its
    track;
  - `2 Live Time`: Phase 1's beat display, and `LinkSourceView` (the
    teller, the buffer, the offset to Live's output, the quantisation,
    loop, scale, locators);
  - `3 Clip Notes`: `LinkClipNotes`, a lane per MIDI track with the
    notes coming to the line of now, lit as they sound at the hub;
  - `4 Live Latency`: Phase 1's latency view with a sixth row, a
    command to its effect (`LinkEffectProbe`, setting `tracks/0/mute`),
    and its loop through the hub's own ports and a track of Live.
- Phase 1's builder shares its parts (`internal`), and its scene 7 was
  rebuilt with the sixth row. Scene 6 gained the grid's countdown and
  stop.
- `LinkPhase2SceneTests`: each scene whole and connected, one test per
  scene against the scripted hub, and the explicit
  `M14_ClipNotesLightTheChordTheMockStarts` against the release hub
  and the mock on the `group` fixture.
- The scenes were built and the tests run in batch-mode Editors
  (`-executeMethod`, then `unity test`), with no Editor open.

**Found and fixed:** the mock started every pending launch at once when
it played, so a session file that was playing with a triggered slot
started the slot at once rather than at its `start_beat`. It now keeps
a later beat (a new engine test).

**Checked:** `Sonosthesia.Link` in batch mode: 130 of 131 passed. The
one failure is `M7_TheBrowserFindsTheRealHub`, which needs the network
(Backlog). Phase 1's seven scenes pass their tests, `M13_...`
included (the click's clip 1972 ms later). The chord of `M14_...` lit
at beat 8.006 and 8.016 in two runs.

**Not done:**
- No scene was opened in Play Mode by a person, and none run against
  Live: scene 4's loop needs a track of the test set set up and the
  hub with `--outputs "Link Hub"`, which M15 does.

### 9.20 M15: the measurements with Live, at 512 samples (2026-12-19)

**Measured** (Design §23.1; Live 11.3.22, 512 samples at 48 kHz, the
64 × 32 test set, the device and the script, the release hub with
`--inputs "Link Hub" --outputs "Link Hub"`):
- `link-bench device -n 200`: a change in Live to a client 1.54 ms
  median; a command to its answer 10.19 ms, to its change told 9.59 ms;
  the whole tree (27,826 nodes) in 657 ms.
- `link-bench commands`: 35 of 35.
- `M15_TheDelaysThroughLive` (new, explicit, in
  `LinkPhase2SceneTests`; the scene `4 Live Latency` in Play Mode
  against the hub given by `LINK_LIVE_HUB`): the loop through track 64
  of the set 6.32 ms median (122 of 122 back); a command to its effect
  17.51 ms; the round trip 0.35 ms.
- `M14_AllocationInPlayMode` with `LINK_LIVE_HUB` (the test now takes
  a running hub when that is set): events, time and the mirror of the
  whole tree allocate nothing beyond the Editor's own.
- The offset to Live's output was measured at M12 and again at M13
  (§9.17, Design §20.7).

**Set up on the test set:** track 64 takes "LinkSpike Input (Link
Hub)" with monitoring In and sends to "Link Hub" on channel 16 (Live
sent on channel 1 until the channel was set, and the loop came back
empty); track 2 sends to "Link Hub" (from M12).

**Left:** the same runs at 64 samples (`beats`, `device`, `commands`,
`M15_TheDelaysThroughLive`), which also settle M12's test at 64. The
buffer is the owner's to change. The device alone at the three sizes at
512 samples was not run: the script is what a large set uses (§9.15),
and the device alone was measured at 64 samples (Design §20.4).

### 9.21 M15 at 64 samples (2026-12-19)

The owner set the buffer to 64 samples. The same runs (Design §23.2):
- `link-bench beats`, twice: notes 2.92 and 2.88 ms after their beat,
  spread about 0.1 ms. The published offset is 2.47 ms (the buffer plus
  1.14 ms), so notes land about 0.43 ms late: M12's test (0.5 ms) met
  in one run (0.45 ms) and not in the other (0.52 ms). The constant
  after the buffer is 1.57 ms here against 1.06 to 1.15 ms at 512. It
  was left unchanged: two sizes do not give its law (Backlog).
- `link-bench device -n 200`: a change in Live to a client 0.90 ms; a
  command to its answer 2.67 ms, to its change told 2.40 ms; the whole
  tree in 570 ms.
- `link-bench commands`: 35 of 35.
- `M15_TheDelaysThroughLive`: the loop 2.47 ms median (124 of 124); a
  command to its effect 17.26 ms, as at 512. That row counts the
  scene's frames, not Live (Design §23.1).
- Allocation was not run again: the buffer changes nothing the client
  does.

**Fixed:** `M14_AllocationInPlayMode` read `LINK_LIVE_HUB` as a port,
where `M15_TheDelaysThroughLive` reads it as an address; both now take
the address.

**M15 is done**, with M12's test at 64 samples not reliably met.

### 9.22 M16: the close (2026-12-19)

**Done:**
- `M16_TheSessionSceneDrivesLive` (explicit, `LinkPhase2SceneTests`):
  scene 1 against Live, at 64 samples. A click launched clip 0 of
  track 0 with the transport stopped (37 ms) and Live started its
  transport; a second click stopped the track at the next bar
  (974 ms, beat 12.0).
- Every suite run again (§9.0).
- The four documents brought up to date: Design §23 (M15) and its
  opening lines; Demos (scenes 1 and 4 against Live); the Backlog (the
  phase's open work and the owner's checks); the Overview (the phase
  finished). This plan moved to `Done/`, its references fixed in
  documents and code comments. The two `AGENTS.md` files say what
  changed.

**Hand-over note.** The state of the machine at the close:
- Live 11.3.22 is open on the 64 × 32 test set, which is not saved
  (`link-bench testset` builds it on an open set; for M15 track 64 was
  routed for the loop and track 2 to `Link Hub` by LinkSpike), stopped
  at 120, buffer 64 samples. The device is on its master track;
  AbletonOSC, AbletonMCP and LinkSpike are in control-surface slots 2
  to 4 and `SonosthesiaLink` in slot 5. Set the buffer back to
  what you use.
- The hub the measurements used was stopped at the close. Start it as
  `Link/target/release/link-hub --local-only --no-discovery --inputs
  "Link Hub" --outputs "Link Hub"`.
- The explicit tests against Live take the hub's address from
  `LINK_LIVE_HUB` (`127.0.0.1:47400`), and a note of the conditions
  from `LINK_LIVE_NOTE`.
- `unity test` hides compile errors ("exited with code 1"): run the
  Editor with `-runTests ... -logFile` to read them. With no Editor
  open, scenes are built by `-executeMethod` in a batch Editor.

**Next** (Backlog §3): Phase 3, sound analysis, has no plan; the
Backlog's P2 items from this phase come first where Phase 3 needs
them (the offset at every buffer, the device's part for the script).

