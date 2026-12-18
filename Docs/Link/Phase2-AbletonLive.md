# Link - Phase 2: Ableton Live

A proposal for the second phase of Link: the hub and the Unity client
brought to the Mac; a Max for Live device that publishes a Live
session's state and musical time to the hub and carries out commands
in Live; the mock corrected against Live; demo scenes, and the delays
on record. It starts by finding out how an agent can write a Max for
Live device and work with Live at all.

**Status: written on 2026-12-18, at the owner's request. Not started.**
The owner has not yet said that it may be built
([Overview](Overview.md) §7), and the defaults of §2.2 are not
confirmed. The milestones are outlined, as those of Phase 1 were: M0
details them.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Overview.md](Overview.md) and [Design.md](Design.md): what exists.
  Design §8 to §10 (musical time, state and commands, the mock) are
  what this phase meets with Live.
- [The protocol specification](../../Link/Specs/Protocol.md),
  version 0.1.
- [Done/Phase1-HubAndUnityClient.md](Done/Phase1-HubAndUnityClient.md):
  the plan and log of Phase 1, with its last hand-over note in §9.17.
- [Done/Ideas.md](Done/Ideas.md): the owner's brief. Its chapter on the
  Max for Live patches is what this phase builds, sound analysis apart.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md): the rules of the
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
| A | The Mac: the Rust toolchain installed, the hub, the mock and the Unity client built and tested there, the hub seen by Live as a MIDI port. The spikes: how an agent writes a device and works with Live, and how a source in Live reaches the hub | M0 to M3 |
| B | A first value from Live: the session's tree specified, the protocol in JavaScript, a device that connects and publishes the song's own values, the first delay on record | M4 to M6 |
| C | The session and commands: the whole tree with the part to publish chosen in the device, commands carried out in Live, the mock corrected against Live | M7 to M9 |
| D | Musical time from Live with what Live knows in advance, and the musical data that helps a generative scene | M10, M11 |
| E | The scenes, the measurements, the close | M12 to M14 |

The order is that of Phase 1: one value crosses the whole path, from
Live to a scene, before anything is made wide. Stage A comes first
because everything after it depends on its answers: whether a device
can be written as text, how it is reloaded and observed, and which
path to the hub is fast enough.

**Done when:**

1. On the Mac, the workspace builds, its tests pass, the hub's
   application runs, Live lists the hub as a MIDI port with no driver
   installed, the Unity tests of the section pass in Unity 6000.7.0f1,
   and the delays of [Design](Design.md) §7.1 are measured again on
   this machine (M1).
2. An agent can change the device and see the effect in Live without
   the owner's hands, or the acts that need the owner are listed and
   few (M2).
3. A device in a Live set publishes the session as `live/state`, as
   the specification says, with the part to publish chosen in the
   device; a scene mirrors the part it asked for (M6, M7).
4. A scene launches a clip, stops a track, sets a parameter and starts
   and stops the transport of Live, and sees the effect in its mirror;
   the hub's switch stops commands (M8).
5. A scene follows the bar and beat of Live from `live/time`, with the
   error measured, and sees a change before it happens wherever Live
   knows of it in advance and says so (M10).
6. The musical data chosen by spike S7 is published (M11).
7. The mock publishes the same tree as the device for the same
   session, and behaves as Live was measured to; scenes 5 and 6 of
   Phase 1 work with the mock and with Live (M9, M12).
8. The specification covers everything the three implementations send,
   and all three pass its fixtures (M4, M5).
9. The delays, and what the device costs Live, are measured and
   recorded, each with how it was measured (M3, M6, M13).
10. The scenes of this phase are built by their builder and pass their
    tests, and the seven scenes of Phase 1 are checked again (M12).

Not in phase 2, and not to be started: sound analysis (Phase 3); an
immersive view of the session (Phase 4); MIDI 2.0, OSC and a UDP lane
(Phase 5); a device that carries a track's MIDI to and from the hub
(a candidate, [Backlog](Backlog.md) §5); Ableton Link; anything that
needs Live 12 or Max 9; a frozen device made to be given to others; a
Max external written in C or Rust; a bridge to Control Signals;
clients for other engines; any change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner

Those of 2026-12-17 that bind this phase
([Design](Design.md) §15.1 has all of them):

| Question | Decision |
| --- | --- |
| The path | **Live never talks to a client directly, only through the hub** |
| What comes first | **Performance and low delay, everywhere** |
| Where the code goes | **The Max for Live patches in `Link/Live`**, beside the mock |
| The protocol | **Specified in `Link/Specs`**, its own binary format |
| What the patches do | From the brief: **the session's state from the Live Object Model, as compact as possible, in changes, with a part the user selects; tempo, bar and signature with a look ahead to future changes; any musical data that informs a generative client; commands, with a look at the ways Live takes them from specialist hardware.** Sound analysis is in the brief too and is Phase 3 |
| The mock | **A development tool.** It stays for tests |
| When a phase starts | **At the owner's word** |

Said on 2026-12-18, with the request for this plan:

| Question | Decision |
| --- | --- |
| The machine | **A Mac now.** The work of Phase 1 was done on Windows |
| Live | **Ableton Live is available** on it |
| Rust | **The toolchain needs to be installed.** M0 installs it once the phase is started; D3 says how |
| First question of the phase | **Check how an agent can write Max for Live patches and interact with Live** |
| Unity | **The owner installs Unity 6000.7 on the Mac and says when it is there.** No agent installs it |

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | The size of the phase | One phase. If it proves too large, the cut is after stage C (state and commands), and stages D and E become the next phase | §1 |
| D2 | The platform | The phase is built and measured on the Mac. Nothing may break Windows: the workspace is checked for the Windows target from the Mac, and a run on Windows is the owner's check | §3 rule 11 |
| D3 | Installing Rust | `rustup` through its own installer (rustup.rs), the stable toolchain, the default profile. It adds `~/.cargo` and `~/.rustup` and a line to the shell's profile. Homebrew is on the machine and could install `rustup` instead | §4.1 |
| D4 | The hub as a MIDI port | On macOS the hub makes one virtual input and one virtual output of its own through CoreMIDI, so that Live and any other program see it with no driver. A setting turns them off | §5.1 |
| D5 | The form of the source in Live | A Max for Live device, as the brief says: an audio effect, one in a set, on any track. Inside it a `js` object reads and changes Live through the Live API and does nothing else; a `node.script` object holds the tree, the protocol and the connection. Spike S5 measures this path against a MIDI Remote Script in Python; if the script is clearly better the choice goes to the owner | §5.3 |
| D6 | How the device finds the hub | It connects to `127.0.0.1:47400`, with a box for another address. No discovery in the device: the hub runs beside the workstation | §5.3 |
| D7 | The JavaScript | Plain JavaScript with no build step and no npm package. The WebSocket client is the device's own over a socket, as in the other two implementations. The protocol is written a third time and held by the fixtures. The Node side runs on the Node that Max brings (16.6.0); the `js` file keeps to what that object's engine reads | §5.3 |
| D8 | The device file | Generated: a description in text and a script give the `.amxd`. The generated file is committed, and a test fails when it differs from what the script gives. It is not edited in the Max editor | §5.2 |
| D9 | The folders | `Link/Live/Session` for the device, its scripts, its generator and their tests; `Link/Live/Sets` for the Live project of the test set; `Link/Live/Mock` as it is; `Link/Live/Rig` only if D17 comes to it | §5.2 |
| D10 | Where the tree is specified | A second document of the specification, `Link/Specs/LiveSession.md`: the feeds a Live source publishes, the nodes of its tree with their types, and the actions they take. With it, session fixtures in `Link/Specs/Fixtures/session`: a session described in JSON and the tree it gives. The device and the mock are both tested on them | §5.4 |
| D11 | How tracks, scenes and slots are named | By their index, as Live addresses them and as the mock does (`tracks/2/clips/0`). Each carries Live's own id as a value. When a track or a scene is added, moved or deleted, the source declares again what moved. Spike S8 confirms this or replaces it | §5.4 |
| D12 | The part that is published | Chosen in the device with a few switches (mixer, clips, devices and parameters, notes), saved with the Live set. The hub already sends each client only its part. The hub telling the source what clients asked for, so that the source observes nothing else, is added only if S8 shows the need | §5.4 |
| D13 | The protocol's version | 0.1 stays unless bytes change. A change makes it 0.2, in the specification first, with fixtures | §3 rule 8 |
| D14 | The musical data | Locators, the song's root note and scale, and the notes of playing MIDI clips with their loop. Spike S7 confirms what Live gives and what it costs | §5.6 |
| D15 | Tests and Live | The default suites need no Live. Tests that need it are explicit: Live is open on the test set, and a Rust peer checks and drives the device through the hub | §5.8 |
| D16 | The test set | One Live set kept in the repository. An agent makes it if spike S2 shows how; otherwise the owner makes it once from a written list | §5.2 |
| D17 | A development rig inside Live | None beyond the device, unless spike S4 shows that tests cannot set Live up through it. Then a small MIDI Remote Script of our own in `Link/Live/Rig`, a development tool as the mock is. No third-party script or server is installed in Live without the owner's word | §5.2 |
| D18 | The mock | It stays in Rust, follows `LiveSession.md`, and gains a way to take its session from a capture of a real one | §5.7 |
| D19 | The scenes | Four new scenes in `Unity/Assets/Scenes/Link/Phase2`, by a builder of their own. Their tests use the scripted hub with a session captured from Live | §5.9 |
| D20 | The version of Live | Live 11.3.22 with the Max it brings, 8.5.6. Nothing that needs Live 12 is used; what Live 12 would change is noted for the backlog | §4.1 |
| D21 | Checkpoints | Hand-over notes at M3, M6 and M9 and at the close. The work stops at M3 if S5 puts the choice of D5 to the owner; otherwise it goes on | §8 |

## 3. Rules

1. **Work only on** `Link/`, the package
   `Unity/Packages/com.sonosthesia.link`, this section's folders under
   `Unity/Assets` (`Scenes/Link`, `Editor/Link`, `Tests/Link`),
   `Docs/Link`, and the lines about this section in the two `AGENTS.md`
   files. Outside the repository, only what this plan names: the Rust
   toolchain (D3), the hub's settings file, and what rule 6 allows.
2. **No package of another section is changed**, the MIDI section's
   included. What is missing there is written in
   [Backlog](Backlog.md) §8.
3. **The client's one dependency holds and is tested**:
   `com.sonosthesia.link` refers to `com.sonosthesia.midi` only.
4. **One Editor.** Never start a second one on `Unity/`. Keep the
   project compiling at every step.
5. **One Live, and it is the owner's instrument.** Live was running on
   the machine when this plan was written. An agent does not quit
   Live, start it, or open a set in it before the owner has said that
   Live is the agent's for the session. It opens only the test set
   (D16), and never closes a set that has unsaved changes. The device
   changes a set only through commands that a client sent; tests send
   commands only to the test set.
6. **Installing is recorded, and prompts are the owner's.** Record the
   name, the version, the licence and what was added outside `Link/`
   and `Unity/Packages`. Nothing is installed into Live or Max (a Max
   package, an external, a Remote Script, a third-party server)
   without the owner's word. A prompt of macOS (the firewall, Local
   Network, Accessibility, Screen Recording, Automation) is the
   owner's to answer: a step that would raise one says so first. If an
   install asks for an account or the acceptance of a licence, stop
   and ask.
7. **No default test needs** Live, Max, a MIDI device, the hub's
   window, or a network beyond the machine itself. Tests that need
   Live are explicit (D15).
8. **The specification first.** A change to what is sent is made in
   `Link/Specs/Protocol.md`, a change to the tree in
   `Link/Specs/LiveSession.md`, then in the fixtures, then in every
   implementation, in one change. The reasons go in
   [Design](Design.md).
9. **Every delay is recorded with how it was measured**: the build,
   the connection, the number of samples, the median, the 99th
   percentile and the worst; and for anything that passes through
   Live, its audio device, buffer size and sample rate, whether the
   transport was playing, and the size of the set.
10. **Nothing on the path of a message** allocates, logs or waits for
    a user interface, in the hub or in Unity, as in Phase 1. JavaScript
    has a garbage collector, so the rule in the device is another:
    nothing is done on the `js` object's thread that Node can do, and
    a time is stamped where the value is taken, before any queue.
11. **Nothing prevents Windows.** The hub and the mock keep building
    for it (`cargo check --workspace --target x86_64-pc-windows-msvc`
    from the Mac, as far as it goes with no Windows linker); what is
    written for macOS only has the same thing for Windows beside it,
    or a note in the log. The device's scripts use no path or call of
    macOS only.
12. **The device must not cost Live its audio or its interface.** What
    it observes is measured (S8), a budget is written in
    [Design](Design.md), and the device stays within it.
13. **Facts marked [memory] or [search]** are not checked. M0 and the
    spikes check each and correct the page.
14. **Git.** Work on `dev`. Commit or push only when asked. What Live
    writes beside a set (`Backup/`, analysis files) is ignored by the
    `.gitignore` of `Link/`.
15. **Documents with the work.** When a milestone is built,
    `Design.md` and `Demos.md` are updated then, and the log of §9.

## 4. Environment and starting point

### 4.1 The machine

Checked on 2026-12-18:

| What | State |
| --- | --- |
| Machine | Apple M3 Pro, 11 cores, 18 GB, macOS 15.7.3 (24G419), arm64 |
| Rust (`cargo`, `rustc`, `rustup`) | **Not found.** To be installed at M0 (D3). `Link/target` does not exist: nothing of Phase 1 is built on this machine |
| Compiler tools | The Xcode command line tools are present (`/Library/Developer/CommandLineTools`, Apple clang 15.0.0). Full Xcode was not looked for |
| Homebrew | Present (`/opt/homebrew`) |
| Node and npm | Node 23.1.0, npm 10.9.0. Phase 1 built the hub's window with Node 26.15.0 on Windows: M0 checks that TypeScript 7.1, Vite 8.4 and Vitest 5.1 run on 23.1, and asks before changing the machine's Node |
| Python | 3.12.6. Nothing in this plan needs it |
| .NET SDK | Present (`/usr/local/share/dotnet`) |
| Ableton Live | **Live 11 Suite 11.3.22**, universal (x86_64 and arm64), in `/Applications`. It was running. Max for Live is part of Suite |
| Max | **8.5.6**, inside Live's bundle (`Contents/App-Resources/Max/Max.app`). No other Max on the machine |
| Live's preferences and log | `~/Library/Preferences/Ableton/Live 11.3.22/`, with `Log.txt`. The User Library is `~/Music/Ableton/User Library`; it has no `Remote Scripts` folder yet |
| Unity | Unity Hub with 2022.3.62f3 and 6000.3.4f1. **6000.7.0f1, which the project needs, is not installed: the owner installs it** (§2.1) |
| The Unity command line tool of `Unity/AGENTS.md` | Not found: that guide gives its Windows path. M1 finds what the Mac has |
| A second Editor, a MIDI device, a second machine | Not looked for |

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
| `node.script` runs a script in a Node process of its own. It can start by itself (`@autostart`), start again when its file changes (`@watch`) and after a crash (`@restart`). Messages from Node arrive on Max's scheduler thread unless `@defer` is set | The reference page of the Node for Max package in the bundle |
| That Node is **16.6.0**, and it runs from a shell | Run with `--version` from `C74/packages/Node for Max/source/bin/osx/node` |
| Node 16.6 has no WebSocket client and no test runner of its own **[memory]**; the Live API is not reachable from Node **[search]**; Max and Node talk through a local socket **[search]** | Not checked |
| Max 8.5.6 has `js`, `console` (Max's console as messages in a patch), `cpuclock`, `udpsend`, `udpreceive`, `live.object`, `live.observer`. It has no `v8` object | The externals in the bundle. `v8` comes with Max 9 **[memory]** |
| The reference of the Live Object Model for this Live is on the machine: 38 classes, 309 properties, 146 functions | `C74/docs/vignettes/core/live_object_model.maxvig.xml` |
| It names: `is_triggered`, `fired_slot_index`, `playing_slot_index`, `clip_trigger_quantization`, `launch_quantization`, a scene's `tempo`, `tempo_enabled` and time signature, `cue_points`, `root_note`, `scale_name`, `get_notes_extended`, `playing_position`, `get_current_beats_song_time`, `create_midi_track`, `create_clip`, `create_scene`, `control_surfaces` with `grab_control` | Counted in that file |
| It does not name: an automation envelope, a way to load a device from the browser, the session highlight of a controller | The same. The Python interface of Remote Scripts has all three **[memory]** |
| Live's own Python is **3.7** and has `socket`, `threading`, `selectors`, `asyncio`, `struct`, `hashlib`, `base64`, `json` and `ssl` | The magic number of the compiled files in `Contents/App-Resources/Python/lib` (`42 0D`), and their names |
| 137 control surface scripts ship with Live, compiled, with no source | `Contents/App-Resources/MIDI Remote Scripts` |
| A Remote Script's log lines are in `Log.txt` | Lines of `_Framework.ControlSurface` in it. Whether Max's console is there too: not seen, S3 |
| midir, the hub's MIDI crate, makes virtual ports on every system but Windows (`os::unix::VirtualInput`, `VirtualOutput`), through CoreMIDI on macOS | **[search]**: the crate's source on docs.rs for 0.11.0, the version the workspace uses |
| A Remote Script is called about every 100 ms, may not touch Live from another thread, and is read by Live at its start only | **[search]**, from one unofficial reference |
| Tools exist that drive Live from outside through a Remote Script: AbletonOSC (OSC over UDP), ableton-js, and servers of the Model Context Protocol such as ableton-mcp and livemcp | **[search]**. None was read or installed. D17 |

What this gives, before any spike: a device can very likely be
written wholly as text (a generated patcher, a `js` file, a Node
script), and its two scripts reload by themselves when an agent saves
them. What is not known is whether Live loads a patcher that Max never
saved, how a device gets into a set and is loaded again without the
interface, where its errors can be read, and how fast its path to the
hub is. Those are the spikes of §5.

## 5. Design fixed for this phase

[Design](Design.md) and [the protocol](../../Link/Specs/Protocol.md)
are the description of what exists. This chapter adds what the phase
fixes beyond them. It is an outline and M0 fills it; the spikes may
change it, and the log says so when they do.

### 5.1 The Mac (M1)

- The workspace builds and its tests pass on macOS, in debug and in
  release; the application is built with `npx tauri build`, whose
  window is the system's web view on macOS **[memory]**.
- **Virtual ports** (D4): a port backend of the hub's core makes one
  virtual input and one virtual output named after the hub. Their
  feeds are `midi/in/<name>` and `midi/out/<name>` like any port's.
  Live then sends to the hub and receives from it with no loopback
  driver, which also gives scene 7 its loop delay. On Windows the hub
  is unchanged ([Design](Design.md) §3.4).
- Discovery: the hub announces itself, and the Unity browser finds it,
  on macOS, where the system's own responder holds the multicast DNS
  port as on Windows. `M7_TheBrowserFindsTheRealHub` is run once the
  owner has answered the prompts.
- The Unity side, when Unity 6000.7.0f1 is installed: the project's
  first import, how tests are run against the Editor on the Mac, the
  section's two assemblies, the builder and its scenes, and the
  explicit tests with the executables' names made right for both
  systems. What the Mac changes for every section is written in
  `Unity/AGENTS.md` in a short paragraph of its own; this phase does
  not rewrite that guide.
- The measurements of [Design](Design.md) §7.1 are taken again on this
  machine. The numbers of record so far are from another machine and
  another system, so they cannot be compared with what Live adds.

### 5.2 Working with Live as an agent (M2)

The first question of the phase (§2.1). Four spikes, each with its
result written in [Design](Design.md) and in the log.

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | **Writing a device.** Does Live load an `.amxd` made by a script from a description in text, never opened in the Max editor: the header of §4.2, a patcher with a `js` object, a `node.script` object, `live.thisdevice`, and a few controls shown in the device's own view? Are the two script files found beside the device, and does `node.script` start by itself? | The owner saves one small shell of a device from the Max editor, once. It is never generated again, and everything else stays in the script files |
| S2 | **Putting it in a set, and loading it again.** Can an agent make the test set without the interface (a set is XML compressed with gzip **[memory]**; start from a template of Live and add the device), and open it (`open -a "Ableton Live 11 Suite" <set>`)? What is loaded again, and when: the `js` file and the Node script when saved (§4.2), the patcher when the set is opened again? Can Live be quit and started with no dialog to answer? | The owner makes the test set once from a written list (D16). The log lists every act that needs the owner, and the work is arranged so that they are rare |
| S3 | **Seeing what happened.** Where do the device's errors go: is Max's console in Live's `Log.txt`? Can the device send its own console (the `console` object) through Node to a log file under `Link/Live/Session` and to the hub's monitor? Can an agent take a picture of Live's window (`screencapture`)? That needs the Screen Recording permission, which is the owner's | Logs only, and the device reports its state to the hub as values of its tree |
| S4 | **Driving Live in a test.** What can a test set up through the device alone, by commands through the hub: the transport, launches, sets, and making tracks, scenes and clips with notes (the Live Object Model has functions for these, §4.2)? What needs more: loading a device, the browser, selection? Would a Remote Script of our own do it, or scripting of the interface (Accessibility permission)? | D17: a small rig of our own if the owner agrees. The servers of §4.2 are the owner's choice, with their licence and what they run inside Live |

**The device's folder** (D8, D9), as planned before S1:

| Where | Holds |
| --- | --- |
| `Link/Live/Session/Link Session.amxd` | The device, generated and committed |
| `Link/Live/Session/patcher/` | The description of the patcher in text and the script that writes the `.amxd` |
| `Link/Live/Session/link-live.js` | The file of the `js` object: the Live API and nothing else |
| `Link/Live/Session/link-source.js`, `lib/` | The Node side: the protocol, the WebSocket client, the tree, the clock |
| `Link/Live/Session/tests/` | Tests of the Node side, run from a shell |
| `Link/Live/Sets/` | The Live project that holds the test set |

### 5.3 The source in Live (M3, M5, M6)

```mermaid
flowchart LR
    subgraph live["Ableton Live"]
        LOM["Live Object Model"]
        subgraph dev["Device: Link Session"]
            JS["js object:<br/>reads, observes and<br/>changes Live.<br/>Low priority thread"]
            PT["Patcher objects:<br/>transport and clock<br/>on the scheduler thread"]
            ND["node.script,<br/>a Node process:<br/>tree, changes, protocol,<br/>clock offset, WebSocket"]
        end
        LOM <--> JS
        JS <--> ND
        PT --> ND
    end
    H["Hub"]
    ND <-- "WebSocket,<br/>127.0.0.1" --> H
```

- **Two halves** (D5). The `js` object is the only thing that can
  speak to Live, and it is slow and on a low priority thread. It does
  as little as possible: it walks what it is told to, observes, and
  hands each value to Node as a short message with an id; it carries
  out the changes Node asks for. Node holds the tree, decides what
  changed, encodes frames, and keeps the connection.
- **The connection** is that of any source
  ([the protocol](../../Link/Specs/Protocol.md) §6 to §8): hello with
  the role source, declare `live/state` and `live/time`, pings for
  the clock offset, and a new try after the hub goes. A second device
  in a set finds the names taken and says so in its view.
- **The device's view** is small: the hub's name and whether it is
  connected, the address box (D6), the switches of the part to
  publish (D12), and counts. Its settings are saved with the Live set.
- **Times.** A value's time is stamped where it is taken (rule 10).
  For musical time that is the scheduler thread, in the patcher, with
  Max's clock; Node turns Max's clock into its own and its own into
  the hub's. S6 says how well that chain holds.

**The spikes of M3**:

| # | Question | If the answer is no |
| --- | --- | --- |
| S5 | **The path.** A prototype of D5 that observes one track's mute and carries out a set of it. Measured, 200 times each: a ping between Node and the hub; a message from Max to Node and back; one read and one write through the Live API; and, from a Rust peer through the hub, a command to its result and to its value back as state. The mock gives 0.13 ms and 0.15 ms for the last two ([Design](Design.md) §7.1). The same command against a prototype Remote Script in Python that holds the socket itself. Each with Live stopped and playing, at audio buffers of 64 and 512 samples | If the device's path is many times slower than the script's, the choice of D5 goes to the owner with the numbers. Later candidates if both are too slow: Max's UDP objects, or an external that holds the Rust protocol crate |
| S6 | **Musical time.** Where is a pair of a time and a beat best taken: the patcher's transport objects on the scheduler thread with `cpuclock`, the Live API's song time in `js`, or a script's listener? For each, the spread of the pairs around a straight line at a steady tempo. Then end to end: a clip with a note on every beat plays into the hub's virtual port (D4), and the beat computed from `live/time` at each note's time is compared with the note's beat, as M10 of Phase 1 did for MIDI clock (0.51 ms at worst). Which "now" does Live report: what it computes, or what is heard after the output delay? | The best of the three is used and its error recorded. A fixed offset that the user sets in the device, if the output delay cannot be read |
| S7 | **What Live knows in advance, and says.** From the reference on the machine and by trying: a clip or scene that is triggered and waits for its quantisation; a scene with a tempo or a time signature of its own; the loop of the Arrangement; a jump to a locator; tempo automation and signature changes in the Arrangement, which the reference does not seem to give. And the musical data of D14: locators, root and scale, the notes of a playing clip. For each: can it be observed, and how long before it happens is it known | What cannot be known is listed in [Design](Design.md) as such, so that it is not looked for again |
| S8 | **The cost of observing.** Sets of 8 tracks by 8 scenes, 32 by 16 and 64 by 32, with devices: how long the first walk takes, how many observers it makes, and what Live's processing load and its interface do while 10, 100 and 1000 values change a second. What a track added in the middle costs with index names (D11). Whether meters can be published at all (the reference warns of their cost) | A budget in [Design](Design.md); less observed by default; D11 or D12 changed; the interest of clients sent to the source (a protocol change) |
| S9 | **The ways of controllers.** A reading, with no code: what a control surface script can do that the Live Object Model in Max cannot (§4.2 names three), and what the model's `control_surfaces` lets a device take from a controller. The result is a list for Phase 4 | Nothing: it is a list |
| S10 | **Undo and the saved state.** Does a command through the Live API add a step to Live's undo history, or mark the set as changed: a launch, a mute, a parameter, the tempo? A performer who launches clips from a scene should not find a hundred undo steps | Recorded in the specification of each action, so that a client knows |

### 5.4 The session's tree (M4, M7)

The tree of `live/state` is specified in `Link/Specs/LiveSession.md`
(D10), written at M4 from the mock's tree
([Design](Design.md) §10) corrected by S7 and S8. Expected content,
to be settled there:

| Part | Nodes |
| --- | --- |
| Song | Name, tempo, signature, playing, the launch quantisation, the loop, root and scale, locators |
| Tracks, returns and the master | Name, colour, mute, solo, arm, volume, pan, sends, the playing and the fired slot, whether it is a group or in one |
| Scenes | Name, colour, tempo and signature where set |
| Clip slots and clips | Whether there is a clip, name, colour, length, loop, playing, triggered, and the beat at which a triggered clip starts if S7 finds it |
| Devices and parameters | Name, class, on or off; each parameter's name, value, minimum, maximum, and its value as Live shows it |
| The source | The device's version, Live's version, what is published, counts and errors (S3) |

- **Names by index, ids as values** (D11).
- **Types**: a value of Live that is one of a list (a quantisation, a
  monitoring state) is an integer with its names given once.
- **Size**: a snapshot of a large set is one frame. S8 measures it; a
  snapshot in several frames would be a protocol change.
- **Session fixtures** (D10): each is a session in JSON and the tree
  it gives, as paths with values. The mock in Rust and the Node side
  of the device, fed the same session, must both give that tree.

### 5.5 Commands (M8)

The two commands of the protocol, set and call, on the nodes that
`LiveSession.md` lists with the actions they take. First set: the
commands of the mock (transport start, stop and continue; tempo; a
track's stop, mute and volume; a clip's launch; a parameter's value),
then a scene's launch, solo, arm, pan and sends, stop all clips, and a
jump to a locator.

- The source answers every command, with the reasons of
  [the protocol](../../Link/Specs/Protocol.md) §12. The effect is told
  by the state, never assumed.
- A launch waits for Live's quantisation, and the tree says so
  (`triggered`), as the mock does at one bar.
- A parameter being dragged sends many sets; the hub already keeps
  only the latest waiting. S5 says how many a second Live takes.

### 5.6 Musical time and musical data (M10, M11)

- `live/time` carries segments as the mock's does
  ([the protocol](../../Link/Specs/Protocol.md) §10): a segment when
  the transport starts, stops or jumps, when the tempo or the
  signature changes, and a correction when the position drifts from
  what the last segment gives by more than a threshold set at M10.
- **Lookahead** is whatever S7 found: at least a scene launch that
  carries a tempo or a signature, announced when it is triggered, and
  the jump at the end of the Arrangement's loop.
- **Musical data** (D14) are nodes of the tree, not a new kind of
  feed: locators with their beats, root and scale, and for a playing
  MIDI clip its notes, its loop and where it started, so that a scene
  can know the next notes before they sound. The form of the notes (a
  list of floats, or a new value type) is settled at M11.

### 5.7 The mock (M9)

- Its tree becomes that of `LiveSession.md`, held by the session
  fixtures (§5.4).
- Its behaviour is corrected to what was measured in Live: when a
  launch takes effect at each quantisation, what `triggered` and the
  playing slot do, what stop does.
- **A capture**: a small tool, a peer that subscribes to `live/state`
  and `live/time` and writes a session file the mock reads, so that
  the mock can stand in for a real set.

### 5.8 Tests

| Where | What |
| --- | --- |
| Rust (`cargo test`) | As Phase 1, on macOS; the virtual ports; the mock on the session fixtures; the capture |
| Node, from a shell (`Link/Live/Session/tests`) | The protocol against the fixtures of `Link/Specs/Fixtures`, both ways; the WebSocket client against a hub started for the test; the tree and its changes against a scripted Live written in JavaScript, on the session fixtures; the generated device against the committed one. Run under the machine's Node and under Max's (16.6.0), with plain assertions |
| Unity, Edit Mode | The package's tests; the scenes against the scripted hub with a captured session |
| With Live (explicit, rule 7) | Rust tests, ignored by default, that connect to the hub as a client while Live is open on the test set: the tree, each command and its effect, the time feed against notes (S6). The measurements of M13 |

### 5.9 Scenes

Under `Unity/Assets/Scenes/Link/Phase2`, made by
`Unity/Assets/Editor/Link/LinkPhase2Builder.cs`.

| Scene | Shows | Needs beyond the hub |
| --- | --- | --- |
| `1 Live Session` | The tracks, scenes and clips of the open set as a grid from the mirror, lit as Live plays them, with a triggered clip counting down to its start. A click launches or stops; bars set parameters | Live with the device, or the mock |
| `2 Live Time` | Bar and beat from Live, the tempo and signature, and what is announced | The same |
| `3 Clip Notes` | The notes of the playing clips ahead of the play position, each lit as it sounds | The same |
| `4 Live Latency` | The delays through Live: a command to its effect, and a pad played through the hub's port into a track of Live and back | Live with the device and a track that sends its MIDI back |

Scenes 5 and 6 of Phase 1 are kept and updated to the corrected tree
(rule 4 of the documentation structure). They show the mock; the new
scenes show Live, and run on the mock too where the mock holds what
they need.

## 6. Milestones

Outlined. Each is detailed at M0: what to build, its tests, what must
pass.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check §4 again. Install the Rust toolchain (D3). Read the references of Max and of Node for Max on the machine. Check every **[memory]** and **[search]** fact that needs no Live. Correct this plan and detail the milestones |
| M1 | A | The Mac (§5.1): the workspace built and tested, the application, virtual ports, discovery, the measurements again. The Unity side as soon as Unity 6000.7.0f1 is installed; it does not hold up M2 and M3 |
| M2 | A | Spikes S1 to S4 (§5.2), with the owner's word that Live is the agent's for the session (rule 5). The test set |
| M3 | A | Spikes S5 to S10 (§5.3). **Hand-over note**, with the choice of D5 put to the owner if S5 calls for it |
| M4 | B | `Link/Specs/LiveSession.md` and the session fixtures. The protocol as 0.2 if the spikes changed bytes, with its fixtures, in all implementations |
| M5 | B | The Node side with no Live: the protocol against the fixtures, the WebSocket client, the connection and its clock, the tree against a scripted Live |
| M6 | B | The device: generated, in the test set, connected, publishing the song's own values from Live. A scene of Phase 1 shows them. The first delay from Live to a scene. **Hand-over note** |
| M7 | C | The whole tree: tracks, scenes, slots, clips, devices, parameters; changes of structure; the part to publish chosen in the device and saved with the set; the cost measured against the budget of S8 |
| M8 | C | Commands carried out in Live (§5.5), with their results, refusals and the hub's switch |
| M9 | C | The mock corrected and the capture (§5.7). Scenes 5 and 6 of Phase 1 on the corrected tree. **Hand-over note** |
| M10 | D | `live/time` from Live, with its lookahead (§5.6). The error against notes on record |
| M11 | D | The musical data (§5.6) |
| M12 | E | The builder, the four scenes, their tests, [Demos](Demos.md). The seven scenes of Phase 1 checked |
| M13 | E | The measurements of rule 9 with Live: every delay of [Design](Design.md) §7, the loop through a track of Live, the time error, the device's cost to Live at the three sizes of S8, allocation in Unity with a real session |
| M14 | E | The close, as rule 3 of the documentation structure: this plan to `Done/`, the four documents brought up to date, the two `AGENTS.md` files given what changed |

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.
The checks of Phase 1 still open there are not repeated; several are
easier on the Mac (a loopback port is no longer needed once D4 is
built).

| From | Check |
| --- | --- |
| Before M0 | Say that the phase may start. Confirm or change D1 to D21 |
| Before M1's Unity part | Install Unity 6000.7.0f1 on the Mac and say so |
| M1 | Answer the prompts of macOS at the hub's first run on the network, and at the Unity browser's if it raises one. Say whether `~/Library/Application Support/Sonosthesia/Link` is the right place for the hub's settings |
| M1 | In Live's MIDI preferences, enable the hub's ports. Play `4 Pad To Synth` into an instrument of Live: does it play as an instrument should |
| M2 | Say when Live is the agent's for a session (rule 5). Read what the spikes found: is the way of working with Live acceptable, and are the acts left to the owner few enough. Grant or refuse Screen Recording and Accessibility if a spike asks |
| M2 | If S1 or S2 took their fallback: save the shell of the device from the Max editor, or make the test set, from the written list |
| M3 | If S5 calls for it: a Max for Live device or a Remote Script as the source (D5). Whether a rig or a third-party server may be installed in Live (D17) |
| M4 | Read `LiveSession.md`: is this the part of a session that matters, and are the commands the ones wanted first |
| M6 | Drop the device into a set of your own, from the browser: does it connect, and is its view readable |
| M8 | Launch clips and move parameters of a real set from scene `1 Live Session` while playing: is the delay acceptable; does Live stay as it should (undo, the set's saved state) |
| M10 | Watch `2 Live Time` against Live's own metronome: does the beat fall where it is heard |
| M13 | The device on a large set of your own: does Live keep its audio and its interface |
| M13 | The hub, the device and the Unity client on Windows, when a Windows machine with Live is at hand (rule 11) |
| M14 | Judge the phase: is the device the right source for Phases 3 and 4; is their cut still right |

## 8. Working method and hand-over

- Work the milestones in order. M1's Unity part waits for the owner's
  install and does not hold up the rest of stage A.
- A hand-over note is written in §9 at M3, M6 and M9 and at the close:
  what exists, how to run it, what was measured, what differs from
  this plan and why, what the next agent must know.
- The work goes on after a hand-over note. It stops at M3 only if S5
  puts the choice of D5 to the owner (D21), and wherever a rule says
  to ask.
- When this plan is wrong, correct it, and say so in the log.
- When a spike fails and its fallback fails too, stop that line,
  record the evidence, and go on with what does not depend on it. The
  Mac (M1), the specification (M4), the Node side with no Live (M5)
  and the mock (M9) depend on no spike of M2.

## 9. Implementation log

Not started. The checks made while planning are in §4.
