# Link - Demos

The demo scenes of Link: where each is, how to build and run it, what
it shows and what it needs.

The seven scenes of [Phase 1](Done/Phase1-HubAndUnityClient.md),
finished on 2026-12-18, and the four of
[Phase 2](Done/Phase2-AbletonLive.md), finished on 2026-12-19, which
show a set open in Live and run on the mock too, and the seven of
[Phase 3](Done/Phase3-ChannelsAndRouting.md), finished on 2026-12-19:
the hub seen from a scene, control channels shared with it, routes
between them, contacts played as notes, and their delays. And the four
of [Phase 4](Done/Phase4-MappingGraphs.md), finished on 2026-12-23: mapping graphs worked in a scene with no hub, and by
the hub from the same file. Each says below how it was last checked.
None is obsolete.

## 1. Where the scenes are and how they are made

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/Link/Phase1`, `Phase2`, `Phase3` and `Phase4`, each with its `Materials/` and `Prefabs/`; `Phase3` also holds the panel settings of its panels (`Link Panel World.asset`, `Link Panel Screen.asset`), which the Phase 4 scenes use too; `Phase4/Graphs` holds the `.linkgraph` assets the Phase 4 scenes work |
| Hub sessions | `Link/Sessions` at the root of the repository: one per Phase 3 and Phase 4 scene, `<scene>.hubsession.json`, written there by `LinkPhase3Builder` and `LinkPhase4Builder` (those of Phase 4 are of version 2: their routes hold graphs). The hub's window opens and saves sessions there, and `--hub-session` takes a session's name and finds it there |
| Graph files | `Link/Graphs` at the root of the repository (since Phase 4): graphs exported from the window or from Unity, and in `Templates` the templates the window offers, the six of notes among them (written by `link-graph templates`, Design §25.9). The five graphs of the Phase 4 scenes (`strike glow`, `touch level`, `pad glow`, `pad centred`, `pad echo`) are written there by `LinkPhase4Builder`, as Unity's editor exports their assets |
| Builders | `Unity/Assets/Editor/Link/LinkPhase1Builder.cs`, `LinkPhase2Builder.cs`, `LinkPhase3Builder.cs` and `LinkPhase4Builder.cs`, menus *Sonosthesia > Link > Phase 1 > Create All*, *Phase 2 > Create All*, *Phase 3 > Create All* and *Phase 4 > Create All* (one entry per scene too). Change the builder, not the scene. The folder constant is `LinkDemoUtility.SceneRoot`. Without an Editor open, a batch Editor runs a builder: `Unity -batchmode -quit -projectPath Unity -executeMethod Sonosthesia.Link.Demos.Editor.LinkPhase2Builder.CreateAll` |
| Scene scripts | `Unity/Assets/Scenes/Link/Demos` (`Sonosthesia.Link.Demos`): `LinkKeysDisplay`, `LinkSceneStatus`, `LinkDemoGlow`, `LinkNoteView` (a note's object), `LinkPointerDot` (a touch's dot), `LinkConnectionView` (scene 1), `LinkBeatDisplay` (scene 5), `LinkSessionGrid` (scene 6 and Phase 2 scene 1), `LinkLoopProbe` and `LinkLatencyView` (scene 7 and Phase 2 scene 4); for Phase 2, `LinkSourceView` (scene 2), `LinkClipNotes` (scene 3) and `LinkEffectProbe` (scene 4); for Phase 3, `LinkStreamDot` (a stream's dot, with its age when it came back), `LinkActorMover` (a touch actor on a Lissajous figure), `LinkShareStatus` (what the hub asks of each shared channel), `LinkGlowSchema` and `LinkGlowDot` (scene 3's own schema and its dots), `LinkBallDrop` (balls dropped in turn, scenes 3, 6 and 7), `LinkSoundingKeys` (targets lit while the hub sounds their key, scenes 5 to 7) and `LinkChannelLatencyView` (scene 7's rows); `LinkStrokesFollowView` (since Phase 4 M12: keeps a pad's scripted strokes on the pad whatever the Game view's shape, for the Phase 3 and Phase 4 pads); for Phase 4, `LinkGraphHandOver` (the scene's map switched off while a route of the hub reads its source), `LinkLevelTrace` (a level's last seconds drawn as a line), `LinkCentredPointerSchema` (scene 3's schema of other ranges, registered with Link's table of ranges too), `LinkEchoDot` and `LinkEchoDifference` (scene 4's echoes and their difference). The assembly refers to `Sonosthesia.Link.Graph` and `Sonosthesia.Link.Graph.Channels` since Phase 4, and to the interaction package (`Sonosthesia.Channels.Interaction.Runtime`, for the scripted provider) since its M12. The panel and the objects of the hub are in the package (`Sonosthesia.Link.UI`). Copies, not references, of the MIDI and Control Channels sections' demo scripts: sections stay apart. The assembly refers to the Input System for the grid's clicks |
| Scene tests | `Unity/Assets/Tests/Link/EditMode` (`Sonosthesia.Link.SceneTests`: `LinkSceneTests` for Phase 1, `LinkPhase2SceneTests` for Phase 2, `LinkPhase3SceneTests` and `LinkPhase3PlayTests` for Phase 3, `LinkPhase4SceneTests` and `LinkPhase4PlayTests` for Phase 4, and `LinkEarlierScenesTests` (explicit), the scenes of phases 1 to 4 against the release hub; the Play Mode ones enter Play Mode themselves, where UI Toolkit draws the panels, and leave the scene unsaved and an empty scene open). Each scene is driven against a hub in memory (`ScriptedHub`); a scene open in the Editor is skipped, so open an empty scene after running the builder. Explicit tests (category `LinkPerformance`) start the real hub |

## 2. Starting the hub

The scenes connect to a hub: the application, with its window, or the
headless hub. **`Link/hub.sh`** builds what is out of date, in
release, and starts one (it is not named `Link/hub`: on the Mac that
is the folder `Link/Hub`):

```bash
Link/hub.sh                                        # the window (npm install the first time)
Link/hub.sh --session "6 Strikes To Notes"         # ... with a session of Link/Sessions loaded
Link/hub.sh headless                               # no window; q and Enter stop it
Link/hub.sh headless --live --session "4 Two Clients"   # with the ports Live uses, "Link Hub" both ways
Link/hub.sh mock                                   # the mock of Live, beside a hub
Link/hub.sh build                                  # build them and the tools, start nothing
Link/hub.sh probe --name Probe --share pointer:pad # a small client that plays strokes
Link/hub.sh graph check Link/Sessions/<name>.hubsession.json   # check a session's graphs
Link/hub.sh --help
```

Other options go to the program as they are (`--local-only`,
`--test-pattern`, `--port`). A first build takes about half a minute;
after that, a start with nothing changed builds nothing. Hub sessions
are kept in `Link/Sessions`: the window's *Open…* and *Save as…* show
the system's dialog in that folder (`LINK_SESSIONS` names another),
and `--hub-session` takes a path or a session's name in it.

By hand, both are built in `Link/`:

```bash
# The application (window): in Link/Hub/app, once `npm install`, then
npx tauri build --no-bundle
Link/target/release/link-hub-app                 # on the network, as its settings say
Link/target/release/link-hub-app --local-only --test-pattern

# The headless hub
cargo build --release -p link-hub
Link/target/release/link-hub --test-pattern               # on the network, discoverable
Link/target/release/link-hub --test-pattern --local-only  # this machine only, no discovery, no firewall prompt
```

The test pattern adds a port, `Link Test Pattern`, that plays a phrase
of notes with bend and pressure every two seconds: its feed is
`midi/in/Link Test Pattern`. It also sends MIDI clock at 120: with
`--clock-port "Link Test Pattern"` the hub follows it and publishes
the time feed `time/midi-clock/Link Test Pattern`. In the application it is the switch under
the hub's name. In the headless hub, typing `t` and Enter turns it on
and off, `s` prints a summary, `q` quits; `--list-ports` lists the MIDI
ports. The first run on the network shows the system's firewall
prompt; the answer is the owner's.

`--load <rate>` adds a second port of the hub's own, `Link Load`
(feed `midi/in/Link Load`), which sends note on and note off at that
many messages a second, each as its own frame: it is for measuring the
limits ([Design](Design.md) §7.1), and a scene that reads `midi/in/*`
reads it too.

**The mock of Live** stands in for Live in the scenes that need a
session or its musical time. Start it after the hub:

```bash
cargo build --release -p link-mock
Link/target/release/link-mock                      # the demo session and script, to 127.0.0.1:47400
Link/target/release/link-mock --hub 127.0.0.1:47401 --stopped --verbose
Link/target/release/link-mock --session my.session.json --script my.script.json
Link/target/release/link-mock --session Link/Specs/Fixtures/session/small.session.json
Link/target/release/link-mock --capture live.session.json   # the set the hub tells (from Live), as a file
```

It publishes `live/state` (the tree of `Link/Specs/LiveSession.md`,
taking commands) and `live/time` (its musical time, with tempo and
signature changes and its loop announced in advance), as the source in
Live does, so it is never run on the same hub as Live. A session file
may be the demo, a session fixture, or a capture of a set open in Live:
with `--capture` the mock plays nothing and writes the set the hub's
feeds tell. A captured set that was playing plays on from where it was,
unless `--stopped`. A capture holds the notes only of the clips that
were playing or triggered, since the tree holds no others (Design §22). [Design](Design.md) §10 describes the files, the
tree and what each command does. `q` and Enter stop it; it connects
again by itself when the hub comes back.

The application's window is in tabs, under a bar that holds the hub
session (its name, *New*, *Open…*, *Save*, *Save as…*, its errors).
*Hub* shows the peers with their kind, description and delays, the
feeds with their switches, the ports, a monitor of the last messages,
and the commands; its settings (name, port, this machine only,
announced or not) apply at the next start. *Channels* shows every
channel shared, by owner, with its demand, streams and counters; it
switches one, sets its rate, and watches one to see its streams as
bars. *Routes* shows the routes and opens one as its graph: nodes
and wires drawn and edited, the value at each port from the hub, the
route's settings, templates that fit it, a new route's ends from
lists of the channels shared, *Import…* and *Export…* of
graph files in `Link/Graphs`, and **Import** beside a route whose file
there is newer and differs. A route whose client is absent *waits* and
is no error; warnings are told apart from errors. A route saved by Phase 3 as assignments
opens as the graph the hub turned it into. [Design](Design.md) §3.2,
§24.7 and §25.8 describe it.

Without a hub, the window can be seen in a browser on summaries the
real hub recorded: in `Link/Hub/app`, `npm run dev`, then open
`http://127.0.0.1:1420/?harness=channels-1,channels-2&tab=channels`
(`tab=hub`, `tab=routes`; `&watch=none` plays them with no channel
watched). For the graph view, open
`?harness=graph-1,graph-2&graphs=graph-routes&templates=graph-templates&tab=routes&route=pad%20to%20lights`:
a route with a curve, an envelope through a gradient and a smoother,
probed on two strokes, beside one of the earlier form whose client is
missing. `npm run capture` does the same in a headless browser,
checks the commands each control sends and writes captures to
`captures/`; last run on 2026-12-23 at M10 of Phase 5, all passed, the
new captures looked at.

A scene's `Link` object holds its `LinkConnection`: by default it
connects to the first hub found by discovery, or to one on this machine
at `127.0.0.1:47400` when none is found before it answers (since
Phase 5), so a hub started with `--local-only` is found too. For a hub
on another port, set *Hub* to *Address*.
In Edit Mode a scene connects only when *Connect In Edit Mode* is on.

## 3. The scenes

Every scene has a caption on its camera: what it shows, then, twice a
second, the hub, the feeds (`*` marks those subscribed), the clock
offset and the delays of [Design](Design.md) §7 that the client
measured over its last second.

**Checked again against a hub of version 0.2** (Phase 3 M14,
2026-12-19), for every scene of this section and of §4: their tests
pass against the scripted hub, which speaks 0.2, and the explicit
`M5_TheTestPatternLightsTheMonitor`, `M13_TheSessionSceneDrivesTheMock`
and (Phase 2) `M14_ClipNotesLightTheChordTheMockStarts` pass against
the release hub and mock of Phase 3. Each scene's own line below gives
how it was checked before.

**Checked again against a hub of version 0.3** (Phase 4 M12,
2026-12-23), for every scene of phases 1 to 3 (this section, §4 and
§5):
- Their scene tests pass against the scripted hub.
- The explicit `LinkEarlierScenesTests` played each in Play Mode for
  4 s against the release hub of 0.3: Phase 1's with the test pattern
  (and the mock for `6 Mock Session`), Phase 2's with the mock, and
  Phase 3's with their hub sessions as Phase 3 wrote them (version 1,
  routes of assignments, which the hub reads as graphs).
- Every connection connected with no problem, and every mirror was
  current against the mock. The six Phase 3 sessions loaded with no
  error, and their nine routes, all of the earlier form, were bound.
- The explicit `M5_TheTestPatternLightsTheMonitor`,
  `M13_TheSessionSceneDrivesTheMock`,
  `M14_ClipNotesLightTheChordTheMockStarts`,
  `M9_TheDelayOfARouteThroughTheReleaseHub` and
  `M13_TheChannelLatencySceneThroughTheReleaseHub` passed against that
  hub and mock.
- Every scene of Phase 3 whose pad a script strokes was built again
  the same day, with `LinkStrokesFollowView`: `2 Shared Channels`,
  `4 Two Clients`, `5 Touch To MPE` and `7 Channel Latency`, and of
  Phase 4 `3 Curves And Ranges` and `4 One Graph Two Places`. Their
  strokes now stay on their pad whatever the Game view's shape
  (Design §25.15); their sessions and graph files came out the same.

**And against the hub of version 0.4** (Phase 5 M10, 2026-12-23), for
every scene of phases 1 to 4, this section to §6:
- `LinkEarlierScenesTests` played the twenty-two scenes in Play Mode
  for 4 s each against the release hub, with the same test pattern,
  mock and sessions, and Phase 4's with their own sessions, whose
  routes hold graphs. All passed: every connection with no problem,
  every session with no error, every route between a scene's own
  clients bound.
- Their scene tests pass against the scripted hub
  (`Sonosthesia.Link.SceneTests`, 63).

### 1 Connection

`Unity/Assets/Scenes/Link/Phase1/1 Connection.unity`

The connection itself. An orb for the hub lights when the client is
connected, and is dim while it waits or reconnects. Below it, a marker
for each feed of the hub (up to twelve), coloured by kind (blue for
events, green for time, orange for state) and labelled with its name,
its kind and its flags: bright when this client subscribes to it, half
lit when it is on, nearly dark when it is off. Under them, the hubs
that discovery found, with their addresses and protocol version, and
how many times the client connected.

A client is told when a feed is switched only if it subscribes to it,
or if the feed is writable (Protocol §8): a marker of a feed the scene
does not use shows the switch of a hub's MIDI output, not that of an
input or of the mock's feeds.

Needs: a hub. With `--local-only` there is no discovery: set *Hub* to
*Address*. Start and stop the hub, or the mock, to see the client wait,
come back, and the feeds come and go.

Last checked 2026-12-18 (M13): built by the builder; its scene test
passes against the scripted hub (a marker per feed with its label; a
writable feed switched off dims; a removed feed loses its marker; the
orb dims when the hub goes). Not yet looked at in Play Mode by a person.

### 2 MIDI Monitor

`Unity/Assets/Scenes/Link/Phase1/2 MIDI Monitor.unity`

A keyboard of 61 keys from C2 lights as the messages of every
`midi/in/*` feed arrive: a key lights with its velocity while it is
held and flashes when it starts. The text above it shows the hub, the
feeds (`*` marks those subscribed), the clock offset and the delays of
[Design](Design.md) §7 that the client measured over its last second,
and how old each message was when the frame applied it.

Needs: a hub with a MIDI input, or its test pattern.

Last checked 2026-12-18: rebuilt by the builder at M9 (the text is now
a caption on the camera); its scene tests pass against the scripted
hub. At M5 the explicit `M5_TheTestPatternLightsTheMonitor` passed
against the hub in release with its test pattern (114 messages, keys
lit, no gap; the delays are in the plan's §9.7). Not yet looked at in
Play Mode by a person, nor played from a real keyboard (the owner's
check, Backlog §1).

### 3 Notes From The Hub

`Unity/Assets/Scenes/Link/Phase1/3 Notes From The Hub.unity`

The notes of every `midi/in/*` feed become streams of the channel
`notes` of Control Channels, through the MIDI section's bridge (its
note source, plain MIDI): each note is an object, a bar placed by its
pitch along a ruler from C2 to C7, that lights with its velocity, bends
with the channel's pitch bend and fades for half a second after it
ends. The caption shows the hub, the feeds and the delays as in scene 2.

What it holds: `LinkConnection` > `LinkMidiInput` (`midi/in/*`), the
bridge's `MidiNoteSource` on that input, a `ControlChannelHub` with the
channel, and a `StreamPool` of note objects.

Needs: a hub with a MIDI input, or its test pattern (whose phrase bends
and presses).

Last checked 2026-12-18: built by the builder; its scene tests pass
against the scripted hub (two notes give two streams with their pitch
and velocity and an object each; a bend moves both; their ends end the
streams; an interrupted input ends its notes). Not yet looked at in
Play Mode by a person.

### 4 Pad To Synth

`Unity/Assets/Scenes/Link/Phase1/4 Pad To Synth.unity`

A pad of Control Channels' pointer source plays MPE notes out through
the hub: each touch is a stream of the channel `pad`, mapped to the
channel `notes` (left to right is pitch from C3 to C5, bottom to top is
the slide, the pointer's pressure is the pressure). The MIDI section's
note output turns the notes into MPE messages, one member channel per
note, and sends them to a `LinkMidiOutput` on `midi/out/*`: the hub's
first MIDI output, whatever it is called. A keyboard under the pad
shows what was sent. While nobody touches the pad, a scripted gesture
of three strokes plays in a loop; a mouse or touch takes over for two
seconds after it moves.

The caption says which output feed the notes go to, how many messages
were sent and how many were not (no output feed, the feed switched off
in the hub, or no hub).

Needs: a hub with a MIDI output, and something on that output that
sounds and understands MPE. With no output the scene runs and counts
what it could not send.

Last checked 2026-12-18: built by the builder; its scene tests pass
against the scripted hub (two scripted fingers reach the hub's first
output: the MPE configuration first, then a member channel per note
and their bends, everything sent received, the keys showing it;
switched off in the hub, the output sends nothing and counts it; when
the fingers lift, every note ends). Not yet played into a synthesizer
(the owner's check, Backlog §1).

### 5 Musical Time

`Unity/Assets/Scenes/Link/Phase1/5 Musical Time.unity`

The musical time of `live/time`, evaluated every frame from its
segments by a `LinkClock`: a lamp per beat of the bar (as many as the
signature's numerator, up to eight; the first is the downbeat), lit and
flashing as each beat starts; a hand that goes round once a bar; the bar
and beat; the tempo and signature; and the next change the source has
announced, with the seconds left before it (a tempo or signature
change, or the jump back at the end of the mock's loop). Stopped, no
lamp is lit.

Needs: the mock, which plays 120 in 4/4, 96 from bar 9, 3/4 from bar
13, and loops after 16 bars. Or the hub's test pattern as a MIDI clock
(`--test-pattern --clock-port "Link Test Pattern"`) with the clock's
feed set to `time/midi-clock/*`: MIDI clock gives the tempo and the
beat, not the signature or the bar.

Last checked 2026-12-18 (M13): built by the builder; its scene test
passes against the scripted hub (segments of 120 in 4/4 then 90 in
3/4: lamps, lit lamp, bar and beat, hand angle, tempo, the change
announced before it comes; then the second segment; stopped, no lamp).
Checked again 2026-12-19 (Phase 2 M11, the mock on LiveSession's tree):
the scene test and `M11_M12_...` pass, the latter against the release
hub and mock on the Mac (the launch's result and `triggered` 2.3 ms
after it was sent, played at the next bar). Not yet looked at in Play
Mode by a person.

### 6 Mock Session

`Unity/Assets/Scenes/Link/Phase1/6 Mock Session.unity`

The session of `live/state` as a grid, made from a `LinkStateMirror`
(paths `song/**`, the tracks' names, colours and mutes, their clips and
their devices' parameters). A column per track with its name; a cell
per clip slot, in the clip's colour, with its name: dim when it does
not play, blinking when it is triggered, lit while it plays and
pulsing on the beat of `live/time`; an empty slot is grey. Under the
clips, a bar per parameter (up to four a track) filled to its value.

A click on a clip launches it (the mock starts it at the boundary of
the launch quantisation, a bar in the demo; while stopped, at once,
and the transport starts, as Live does). A
press on a bar sets its parameter there, and dragging sets it as it
moves. The grid shows a command's effect only when the state comes back
from the mock, never before. When the tree changes (the mock restarts
with another session), the grid is made again.

Needs: the mock. Mouse or touch, through the Input System.

Last checked 2026-12-18 (M13): built by the builder; its scene test
passes against the scripted hub (a cell per slot and a bar per
parameter; a click sends `launch`, and nothing changes until the hub
sends `triggered` then `playing`; a click on an empty slot sends
nothing; a press and a drag send two sets, none after release; a
slot added to the tree remakes the grid). The explicit
`M13_TheSessionSceneDrivesTheMock` passed against the release hub and
mock, stepped at 60 Hz in Edit Mode: 16 cells and 8 bars made from the
mock's session, a click's clip played 1921 ms later (the next bar), a
drag's value came back as state. Checked again 2026-12-19 (Phase 2
M11, the mock on LiveSession's tree, `unity test` in batch mode on the
Mac): the scene test and `M13_...` pass (16 cells, 8 bars, the click's
clip played 1951 ms later, the drag's value back as state). The grid
reads only paths that LiveSession keeps, so it needed no change. Not
yet clicked in Play Mode by a person, nor run against Live.

Changed 2026-12-19 (Phase 2 M14), for Phase 2 scene 1, which shares
the grid: a triggered clip shows the beats left to its `start_beat`
under its name when the clock has time, and a click on the clip that
plays stops its track (`stop` on `tracks/<i>`). The mock does both.
Rebuilt; the scene test and `M13_...` pass again (the click's clip
played 1972 ms later).

### 7 Latency

`Unity/Assets/Scenes/Link/Phase1/7 Latency.unity`

The delays of [Design](Design.md) §7 as the client measures them, one
row each, on a scale of logarithms from 10 µs to 100 ms: a bar to the
median, a mark at the 99th percentile and one at the worst, with the
numbers and how many samples. The rows are the round trip, the age of
a message at arrival and when the frame reads it, a command's answer
(each over the client's last second), and the **loop**: every quarter
second a `LinkLoopProbe` sends a short note on channel 16, a different
key each time, to `midi/out/loopMIDI Port`, and reads it back on
`midi/in/loopMIDI Port`; the loop is its time at the hub's input minus
the time it was sent. That covers the way to the hub, the output port,
the loopback driver and the input port. Each row says why it is empty
(no loop feed, nothing back yet, no command in the last second, not
connected).

Needs: a loopback MIDI port named `loopMIDI Port` (loopMIDI's default
name, D18; a driver, the owner's to install), opened by the hub as
both an input and an output. Rename the feeds on *Loop Out* and *Loop
In* for another port. The arrival and read rows need messages coming
in: the loop gives them.

Last checked 2026-12-18 (M13): built by the builder; its scene test
passes against the scripted hub, which carries each note back 3 ms
later (no loop feed: said so; with it, a probe every quarter second,
each one back, the loop's median 3 ms plus the few microseconds
between the probe's reading of the clock and the client's stamp). Not
run through a real loopback port: none is installed (Backlog §1).

Changed 2026-12-19 (Phase 2 M14): the view has a sixth row, *Command
to effect*, which Phase 2 scene 4 fills; here it says that the scene
has none. Rebuilt; its scene test passes.

## 4. The scenes of Phase 2

Under `Unity/Assets/Scenes/Link/Phase2`, made by `LinkPhase2Builder`.
Each reads the tree of [LiveSession](../../Link/Specs/LiveSession.md)
from `live/state`, and `live/time`. They need Live with the Link
device on its master track (and the Remote Script chosen as a control
surface, for a large set; [Phase 2 plan](Done/Phase2-AbletonLive.md) §4.2
says how both are installed), or the mock, which publishes the same
tree: `link-mock --session Link/Specs/Fixtures/session/group.session.json`,
for example. The hub is the headless one or the application; for
Live, on the Mac, with `--inputs "Link Hub"` (and `--outputs "Link
Hub"` for scene 4).

**Against Live with a hub of version 0.2** (Phase 3 M14, 2026-12-19,
Live 11.3.22, the 8 × 8 test set, the device on the master track, a
buffer of 64 samples): `M16_TheSessionSceneDrivesLive` passed (scene
1: a click launched a clip in 12.6 ms, and another stopped its track
at the next bar). `M15_TheDelaysThroughLive` (scene 4) passed its
commands, 30 of 30 told, a command to its effect 17.8 ms median, and
failed its loop: none of 120 notes came back. The hub sent them on
`Link Hub`, as a listener on that port saw, but Live passed nothing
from that port to the track, while notes from the IAC bus went through
the same track. The cause is in Live's settings for that port, which
only the owner can open ([Backlog](Backlog.md) §1).

### 1 Live Session

`Unity/Assets/Scenes/Link/Phase2/1 Live Session.unity`

Phase 1's grid (scene 6) on the set open in Live: its first eight
tracks and slots, each clip in its colour and with its name, dim when
it does not play, blinking with the beats left to its `start_beat`
while triggered, lit and pulsing on the beat while it plays; under
them, the first four parameters of each track's devices. A click on a
clip launches it; a click on the clip that plays stops its track; a
press or a drag on a bar sets its parameter. Nothing changes until
Live tells it. The mirror asks only for what the grid shows (the
song, the tracks, their clips' names, colours and states, and their
devices' parameters), so on a large set the client holds a part of the
tree.

Needs: Live with the device, or the mock. Mouse or touch, through the
Input System.

Last checked 2026-12-19 (M14): built by the builder; its scene test
passes against the scripted hub (a triggered clip with `start_beat` 8
reads "in 2.0" at beat 6; a click on the clip that plays sends `stop`
to its track). The explicit `M16_TheSessionSceneDrivesLive` passed
against Live (2026-12-19, M16; Live 11.3.22, 64 samples, the 64 × 32
test set, the device and the script; the hub's address in
`LINK_LIVE_HUB`): the grid showed the first 8 of 64 tracks; a click on
clip 0 of track 0, with the transport stopped, played it 37 ms later
and Live started its transport; a click on it while it played stopped
its track 974 ms later, at the next bar (beat 12.0). Not yet opened in
Play Mode by a person.

### 2 Live Time

`Unity/Assets/Scenes/Link/Phase2/2 Live Time.unity`

Live's time from `live/time`, shown as Phase 1's scene 5 shows the
mock's: a lamp per beat, a hand round once a bar, bar and beat, tempo
and signature, and the next change already announced (a triggered
scene's tempo or signature, the Arrangement's loop jump) with the
seconds before it. Below, from `live/state`
(`LinkSourceView`): who tells the tree (`device`, `script` or `mock`)
and in which Live; the audio buffer and how long after the beat Live's
MIDI output reaches the hub (`source/output_offset`, Design §20.7);
the launch quantisation, the loop, the root and scale, and the
locators with their beats.

Needs: Live with the device, or the mock.

Last checked 2026-12-19 (M14): built by the builder; its scene test
passes against the scripted hub (a tree of a script in Live 11.3.22
at 512 samples and 11.81 ms; quantisation, loop, D Dorian and two
locators shown; the loop turned off and the buffer gone, shown so).
The beat display is Phase 1's, tested there. Not yet opened in Play
Mode by a person, nor run against Live.

### 3 Clip Notes

`Unity/Assets/Scenes/Link/Phase2/3 Clip Notes.unity`

A lane per MIDI track (the first six), with the notes of the clip that
plays coming towards the line of now, from eight beats ahead, and lit
while they sound; a triggered clip's notes come in, dimmer, from its
`start_beat` (`LinkClipNotes`). The notes are a clip's `notes` node,
which Live tells only while the clip plays or is triggered
([Design](Design.md) §22). The time is the clock's, moved back by
`source/output_offset`, so that a note is lit when Live's MIDI output
reaches the hub. Where a clip is in its loop is counted from the
`start_beat` it was triggered with; a clip that was already playing
when the scene connected is counted from the moment it was seen, and
may be placed wrongly (LiveSession §9, point 9). A clip is taken to
start at its loop's start.

Needs: Live with the device (its `notes` part, or the script), or the
mock with a session file that has notes: the session fixtures do (the
demo session does not).

Last checked 2026-12-19 (M14): built by the builder; its scene test
passes against the scripted hub (no notes while nothing plays; a clip
triggered at beat 1 for beat 4 shows three notes ahead, the first 3.5
beats ahead at its middle; playing, its first note sounds half a beat
in, and again a loop later; an offset of 250 ms at 120 moves the
sounding beat back half a beat). The explicit
`M14_ClipNotesLightTheChordTheMockStarts` passed against the release
hub and the mock on `group.session.json` (played from beat 0, a copy
in `Temp/`): two lanes, the pad's long note sounding, and the chord,
triggered for beat 8, lit at beat 8.006 and 8.016 in two runs. Not
yet opened in Play Mode by a person, nor run against Live.

### 4 Live Latency

`Unity/Assets/Scenes/Link/Phase2/4 Live Latency.unity`

Phase 1's latency view (scene 7) with two delays through Live. The
**loop**: a note every quarter second to `midi/out/Link Hub`, the
hub's own virtual output, which a MIDI track of Live takes as its
input (monitor *In*) and sends to its output `Link Hub`, back to
`midi/in/Link Hub`. **Command to effect** (`LinkEffectProbe`): every
second it sets `tracks/0/mute` to the opposite of its value and times
it until the state tells the change, as the client applies it (so up
to a frame late, as the command row is).

Needs: Live with the device, its first track one that may be muted
and unmuted, and a MIDI track set up for the loop (input `Link Hub`
as Live names the hub's output, monitor *In*, output `Link Hub` on
channel 16: on the channel *Any* Live sent the notes on channel 1, and
the loop counted none back); the hub with
`--inputs "Link Hub" --outputs "Link Hub"`. On the mock, the command
row fills and the loop says nothing comes back.

Last checked 2026-12-19 (M14): built by the builder; its scene test
passes against the scripted hub (one set sent, the opposite of the
value; nothing until the state tells it; then a sample of at least
the 5 ms waited, shown in the sixth row). The explicit
`M15_TheDelaysThroughLive` passed against Live (2026-12-19, M15; the
hub's address in `LINK_LIVE_HUB`; track 64 of the test set as the
loop), at 512 samples and at 64: the loop 6.32 and 2.47 ms at the
median, every note back; a command to its effect 17.5 and 17.3 ms,
which is the frame and not Live ([Design](Design.md) §23). Not yet
opened in Play Mode by a person.

## 5. The scenes of Phase 3

Under `Unity/Assets/Scenes/Link/Phase3`, made by `LinkPhase3Builder`.
Each connects to the first hub found and says on its caption which
hub session to load, a file of `Link/Sessions` of the scene's name.
The window loads one with *Open…* in the bar above its tabs, whose
dialog starts in that folder; on the command line,
`Link/hub.sh --session "<scene>"` (§2). The sessions moved there
from beside the scenes on 2026-12-19, after the phase; the scenes
were built again (their captions name the folder) and their 48 scene
tests passed. Captures of the scene tests are in
`Unity/Temp/LinkScenes`.

### 1 Hub Directory

`Unity/Assets/Scenes/Link/Phase3/1 Hub Directory.unity`

The hub and everything connected to it, read from `hub/state`
([Design](Design.md) §24.6). Left, the panel in the world, 1 m by
1.1 m as a headset would see it at arm's length: the hub, its address,
protocol, session and number of peers, the delays this client
measures, then a row for each peer (its kind, what it runs on, each
channel with its access, schema, whether the hub wants it and at what
rate, and its streams), the routes with their ends, state and errors,
and the note outputs once there are some. Right, an object for each
peer in an arc around the hub's: blue an engine, orange a workstation,
green a tool, this scene on a blue disc, a cube for each channel
(green readable, blue writable, violet both; lit while wanted or
carrying streams) and a curve for each bound route. The scene shares
no channel of its own: start the mock, Live or `link-probe` beside it
to see a workstation or a tool appear. No hub session needed.

Needs: a hub (any).

Last checked 2026-12-19 (M5): built by the builder; its scene tests
pass against the scripted hub with a workstation and a tool listed (the
three peers on the panel and as objects, this scene marked, nothing
made again while nothing changes, a peer that leaves removed), and in
Play Mode (`LinkPhase3PlayTests`), where the capture shows the world
panel drawn and readable from a metre at a headset's field of view,
and the objects with a channel routed back to itself as a ring (S5,
[Design](Design.md) §24.6). At M9 its tests passed again, Play Mode
included, with the scene as M5 built it. Not yet opened by a person
with the real hub, Live and a second client (Backlog §1).

### 2 Shared Channels

`Unity/Assets/Scenes/Link/Phase3/2 Shared Channels.unity`, with its
hub session `Link/Sessions/2 Shared Channels.hubsession.json`

A pointer pad (left) and a touch volume (front) shared with the hub
as readable, and `guest` (right), a pointer channel shared as writable
and drawn where the hub writes it, through `LinkChannelShares`. Three
scripted fingers play the pad when no one presses it; two balls cross
the volume. The text under the pads shows, for each channel, what the
hub asks: nothing is sent until a route reads a channel. The session has one route, `pad back`, from the scene's `pad` to
its own `guest` with an empty mapping (each field copied by name):
loaded, each stroke comes back on the right pad beside itself, with
its age when it arrived. The hub's panel is on the screen, as a
column at the right. The client says hello as `Shared Channels`, the
owner the session names.

Needs: a hub with the session loaded:
`Link/hub.sh --session "2 Shared Channels"`.

Last checked 2026-12-19 (M5): built by the builder; its scene tests
pass against the scripted hub (nothing sent without a route; with the
route, both scripted strokes come back within 15 cm of the strokes
they copy and end with them; the touch volume sent when wanted), and
in Play Mode, where the strokes came back with an age of 17 to 18 ms
(a frame, through the scripted hub). The session file was loaded by
the real hub (`link-hub --hub-session`, debug build) with `link-probe`
in the scene's place (`--name "Shared Channels" --share pointer:pad
--take pointer:guest`): the route bound, the hub asked the probe for
the eight fields of `pad` at 100 a second, and the strokes came back
on `guest`. At M9 its tests passed again, Play Mode included, with
the scene as M5 built it (the builder's strokes and session writer were
made general for scenes 3 and 4, with the same output for this one).
The explicit `M9_TheDelayOfARouteThroughTheReleaseHub` plays it in
Play Mode against the release hub with its session loaded: the route
bound, and the strokes came back with a median age of 16.5 ms, a
frame ([Design](Design.md) §24.8). Not yet opened by a person with the
real hub.

### 3 Loopback Mapping

`Unity/Assets/Scenes/Link/Phase3/3 Loopback Mapping.unity`, with its
hub session `Link/Sessions/3 Loopback Mapping.hubsession.json`

Five balls fall on a floor in turn, one every 0.8 s, from heights of
0.35 to 2 m that go round a fixed list (`LinkBallDrop`). Each contact
with the floor is a stream of `strike`, a `collision` channel shared
as readable, drawn as a small white dot where it struck. The scene
also shares `glow` as writable: a channel of a schema of its own,
`glow` (`where`, `tint`, `level`, `size`; `LinkGlowSchema`, registered
by the scene's scripts through the channels core's public call), drawn
as a disc on the floor by `LinkGlowDot`. Nothing in the scene turns a
strike into a glow: the hub does. The session has one
route, `strike to glow`, from the scene's `strike` to its own `glow`,
whose mapping has a copy, two remaps, a curve and a modulation:

| Field of `glow` | Kind | From |
| --- | --- | --- |
| `where` | copy | `point` |
| `size` | modulation | `approachSpeed` 0 to 6 m/s gives 0.08 to 0.8 m, multiplied by `age` 0 to 1.5 s giving 1 to 0.25: a disc shrinks while its ball rests |
| `level` | curve, power 0.5 | `impulse` 0 to 2 N·s gives 0.15 to 1 |
| `tint.r`, `tint.b` | remap | `approachSpeed`: warm when fast, cool when slow |
| `tint.g`, `tint.a` | constant | 0.55 and 1 |

Edit the route in the window's *Routes* tab while the balls fall, and
the discs change at the next strike. Since Phase 4 the route opens as
a graph, the mapping turned (Design §25.4), and the first change saves
it as a graph; *Save* then writes the session as version 2 over the
one the builder wrote, so use *Save as…* to keep both. The balls' speeds and impulses
fall inside the mapping's ranges (1.1 to 5.9 m/s and 0.14 to 1.95 N·s
over 9 s in the Play Mode test). The hub's panel is on the screen, at
the right. The client says hello as `Loopback Mapping`.

Needs: a hub with the session loaded:
`Link/hub.sh --session "3 Loopback Mapping"`,
or the application with *Open…*.

Last checked 2026-12-19 (M9): built by the builder; its scene test
passes against the scripted hub, with strikes written by hand (Edit
Mode runs no physics) and the route given as a function that maps a
begin as the session does: nothing sent before the route, a disc for
each live strike (the one live before the route too), where it struck
and as wide and bright as worked out by hand, its end coming back. In
Play Mode the balls fall and their strikes glow (35 strikes from 12
balls in 9 s, up to 5 discs at once; the capture shows the floor, the
discs and the panel with the route bound). The session itself is run
by the hub's engine in `link-channels`' `scene_sessions` tests (the
size shrinking with the age included), and was loaded by the real hub
with `link-probe` in the scene's place sharing only `strike`: the
route said `'Loopback Mapping' shares no channel 'glow'`. Not yet
opened by a person with the real hub (Backlog §1, checkpoint 1).
On 2026-12-22 (Phase 4, M6) the session was loaded by the hub of
graphs: its route gives a graph with no error, as every route of every
scene session does (`every_scene_session_route_has_a_graph_to_draw`),
and the real window started with it and ran with no error. Not yet
edited as a graph by a person (Phase 4, Checkpoint 1).

### 4 Two Clients

`Unity/Assets/Scenes/Link/Phase3/4 Two Clients.unity`, with its hub
session `Link/Sessions/4 Two Clients.hubsession.json`

Two connections in one scene, `Left` and `Right`, each under its own
root with its own channel hub (neither is the scene's default), a pad
shared as readable and `guest` shared as writable. Three scripted
fingers play each pad, mirrored on the right. The session routes the left pad to the right's `guest` (`left to right`) and
the right pad to the left's (`right to left`), each with an empty
mapping: the strokes of one side are drawn on the echo pad in front of
the other, with their age when they arrived. Under the scene, each
side's demand. The hub's panel follows `Left`. Disable one side's
connection and the routes that name it show a missing client, in the
panel and the window. A build of the scene joins the hub as two more
peers, but with the same names: the hub refuses their channels, since
two peers of one name cannot both share a channel of one name, and
says why (Protocol §8). To have a build join as a third client, give
its connections other client names before building, and add routes to
them in the window.

Needs: a hub with the session loaded:
`Link/hub.sh --session "4 Two Clients"`.

Last checked 2026-12-19 (M9): built by the builder; its scene test
passes against the scripted hub (both connected, each side's strokes
on the other's echo pad within 15 cm of where they were drawn; with
`Right` disabled, the strokes it sent end and the panel lists `Left`
alone), and in Play Mode, where the capture shows both peers and both
routes bound on the panel and the strokes back with an age of 16 to
18 ms. The session was loaded by the real hub with `link-probe` as
`Left` only: both routes said `no peer named 'Right' is connected`.
Not yet opened by a person.

### 5 Touch To MPE

`Unity/Assets/Scenes/Link/Phase3/5 Touch To MPE.unity`, with its hub
session `Link/Sessions/5 Touch To MPE.hubsession.json`

A keyboard of eight touch volumes, C major from C4, each with a
*Contact Pitch*, played by three scripted fingers that go down into C4, E4 and
G4 and back, a little sideways (a bend) and along (a slide). In front
of it, a row of five pads, C minor pentatonic from C3, each with its
pitch and its own pointer source, played by the mouse, or by two
scripted strokes when the mouse is idle (one slides across D♯3 and
back, one holds G3). The sources write `keys` (`pitchedTouch`) and
`pads` (`pitchedPointer`), each stream with the pitch of the target it
touches; both are shared readable. The scene has no MIDI component. The session holds the hub channel `notes`, the note output `touch mpe`
(MPE, lower zone, 15 members, on the port `Link Notes`) and two
routes, `keys to notes` and `pads to notes`, with the default
mappings of `Link/Specs/Channels.md` §8.4. A key or a pad lights while
the hub says, in `hub/state`, that it sounds its note, and the line
under the pads says what the output plays; the panel lists the output
with its keys.

To hear it, choose `Link Notes` as the MIDI input of an MPE synth, or
of a track of Live with an MPE instrument (*MIDI From*: `Link Notes`,
and MPE turned on for that input in Live's preferences). On macOS the
hub makes that port when the session is loaded; on Windows, make a
port of that name with a loopback driver first.

Needs: a hub with the session loaded:
`Link/hub.sh --session "5 Touch To MPE"`.

**In Live** (11): in *Preferences → Link, Tempo & MIDI*, turn *Track*
and *MPE* on for the input `Link Notes`; give a MIDI track *MIDI
From* `Link Notes`, *All Channels*, monitoring *In*, and an
instrument that plays MPE (Wavetable or Sampler, or a plug-in with
*Enable MPE Mode* and a bend range of 48). A hub built before
2026-12-20 stamped its MIDI 0, which Live drops ([Design](Design.md)
§24.9): rebuild it (`Link/hub.sh build`). If the hub's port appeared
while Live was stuck on such MIDI, Live recovers when its MIDI devices
change (the hub quits, or a port comes or goes).
The scripted strokes are laid out for a 16:9 view; in a Game view of
another shape they may fall on a neighbouring pad.

Last checked 2026-12-19 (M12): built by the builder; its scene tests
pass against the scripted hub (in 10 s the keys carry only 60, 64 and
67, the pads only 51 and 55, no stream without its pitch; with an
output listed as sounding 51, 60 and 67, D♯3, C4 and G4 light and
nothing else; with a missing port, nothing lights and the line says
why), and in Play Mode, where the capture shows the keys and pads lit
as they play and the output on the panel. The session was loaded by
the hub in `link-hub-core`'s test with a scripted port: both routes
bound and the port open. Not yet heard, nor opened by a person
(checkpoint 2, [Backlog](Backlog.md) §1).

### 6 Strikes To Notes

`Unity/Assets/Scenes/Link/Phase3/6 Strikes To Notes.unity`, with its
hub session `Link/Sessions/6 Strikes To Notes.hubsession.json`

Four balls fall in turn on a row of eight bars, C major from C5,
tilted towards the camera so that a ball bounces off and falls to the
floor below; each bar carries an endpoint, a *Contact Pitch* and a
collision source. The heights the balls fall from go round a fixed
list, so that their momentum differs. The sources write `strikes`
(`pitchedCollision`), each strike with the pitch of the bar it struck,
shared readable. The session holds the hub
channel `notes`, the note output `bars` (plain MIDI on channel 1, a
least length of 80 ms, on the port `Link Notes`) and the route
`strikes to notes` with the default mapping: the momentum, through a
square root and times the incidence, is the velocity. A bar lights
while the hub says it sounds its note.

Needs: a hub with the session loaded:
`Link/hub.sh --session "6 Strikes To Notes"`,
and an instrument on the port `Link Notes`. Its output plays plain
MIDI on channel 1: in Live, turn *MPE* off for `Link Notes`, or Live
takes channel 1 for the MPE master channel and plays none of its
notes; or set `bars` to MPE in the hub's *Notes* tab.

Checked through Live on 2026-12-20, after the hub's MIDI was stamped
with the time: a probe's strikes routed through the hub to a note
output played in a track of Live over the IAC bus.

Last checked 2026-12-19 (M12): built by the builder; its scene test
passes against the scripted hub (a strike written on the bar of E5
carries 76; the hub's output listed as sounding 76 lights that bar),
and in Play Mode with physics, where in 10 s 14 balls fell and 17
strikes were sent, on all eight bars, each with its bar's pitch and
none without, the momentum from 0.32 to 1.32 kg·m/s (median 0.98).
The session, opened by the hub in `link-hub-core`'s test, played a
strike of pitch 76 as `90 4C 7F` on the port it made. Not yet heard,
nor opened by a person (checkpoint 2, [Backlog](Backlog.md) §1).

### 7 Channel Latency

`Unity/Assets/Scenes/Link/Phase3/7 Channel Latency.unity`, with its
hub session `Link/Sessions/7 Channel Latency.hubsession.json`

The delays of channels through the hub, drawn as Phase 1's
`7 Latency` draws those of MIDI: one row each, a bar to the median, a
mark at the 99th percentile and one at the worst, on a scale of
logarithms from 10 µs to 100 ms, with the numbers. On the left, a
pointer pad shared readable as `pad`, played by three scripted
fingers until someone presses it. Beside it, `echo`, shared writable,
where the session's route `pad back` writes each stroke back, with its
age when it came. On the right, three bars (C5, E5, G5) that two balls
strike in turn every 1.5 s, shared readable as `strikes`
(`pitchedCollision`); the session's route `strikes to notes` plays
them through the hub channel `notes` and the note output
`latency notes` (plain MIDI, 80 ms least length) on `Link Notes`. A
bar lights while the hub sounds its note. The rows:

- **Round trip**: the client's to the hub, over its last second.
- **Route back, at arrival**: a stroke's age when the frame that
  brings it back is read, from the time the pad gave it, on the hub
  clock (the share's last 1024).
- **Route back, applied**: its age when the share begins it in
  `echo`, which adds the wait for the scene's next frame.
- **Contact to bytes (hub)**: the hub's own figure, from
  `hub/state`: from each note-on's time, the time the contact was
  stamped in the scene, to its bytes given to the port's writer (the
  output's last 512).

Needs: a hub with the session loaded:
`Link/hub.sh --session "7 Channel Latency"`.
An instrument on `Link Notes` is not needed for the figures.

Last checked 2026-12-19 (M13): built by the builder; its scene test
passes against the scripted hub (two strokes back, an age at arrival
and when applied for each, the hub's figure read from `hub/state`),
and the explicit `M13_TheChannelLatencySceneThroughTheReleaseHub`
played it 20 s in Play Mode against the release hub with its session
(figures in [Design](Design.md) §24.10); the panel listed both routes
bound and the note output. Captures looked at, at 16:9 and in Play
Mode's 4:3 view, where the panel covers the right of the bars and the
pad on the left is cut at its edge. Not opened by a person.

## 6. The scenes of Phase 4

Under `Unity/Assets/Scenes/Link/Phase4`, made by `LinkPhase4Builder`
(*Sonosthesia > Link > Phase 4 > Create All*), with their graphs in
`Phase4/Graphs` and their hub sessions in `Link/Sessions`. The builder
writes each graph as a graph file, imports it into a `.linkgraph`
asset with the editor of M9 (which lays it out), and writes what the
asset holds, as the editor exports it, to `Link/Graphs`: the scene and
the hub work the same file. Run the builder again after changing a
graph there; it replaces the assets and the files.

Each scene **plays by itself when opened**: its `LinkGraphMap`s work
its graphs in the scene, with no hub. Each also shares its channels
with the hub, and its caption names the session to load
(`Link/hub.sh --session "<scene>"`, or *Open…* in the window): the
session's route holds the same graph. In scenes 1 to 3, once a route
of the hub reads a map's source, `LinkGraphHandOver` switches the map
off and the hub writes the destination, shared writable; a line on the
floor says which of the two works the graph. Scene 4 works its graph
in both places at once.

In a scene, a stream that a graph holds (an envelope releasing) is
ended when its source is and kept in its tail, lengthened step by step
while the graph holds it (Design §25.11): the glows of these scenes
are drawn at their level through the tail and not dimmed by it
(`LinkGlowDot`'s *Fade In Tail* off). Captures of the tests are in
`Unity/Temp/LinkScenes`, named `Phase4 …`.

### 1 Strike Envelopes

`Unity/Assets/Scenes/Link/Phase4/1 Strike Envelopes.unity`, with its
graph `strike glow` and its hub session
`Link/Sessions/1 Strike Envelopes.hubsession.json`

Five balls of 0.2, 0.6, 1, 1.5 and 2 kg fall in turn on a floor whose
contacts are streams of `strike` (`collision`), each lasting a step or
two. The graph draws each as a disc of `glow`: where it struck; an
*Envelope* of stages whose amplitude is the impulse (0 to 8) and whose
time is the mass by its declared range (0 to 2 kg, times 0.5 to 2.5),
so a light ball's glow lasts about 1.1 s and a heavy one's about
4.1 s; tinted by the impulse through a gradient (cool to warm); as
wide as the mass. The glow outlives its strike: the destination
stream is held while the envelope releases.

Needs: nothing. With the hub: its session, `strike glow` reading
`strike` into `glow`.

Last checked 2026-12-22 (M10): built by the builder; its scene tests
pass with no hub (three strikes written by hand, each a step long:
the glows of 0.2 kg last 1.14 s and that of 2 kg 4.08 s, as the
envelope's stages say; a soft strike dimmer) and with the scripted
hub working the session's route (the map off, the hub's glow sized by
the declared range of mass). Its Play Mode test let the balls fall 7 s
with no hub: 20 strikes (the balls bounce), up to 10 glows at once
while one strike at most was live. Captures looked at. Not opened by
a person.

### 2 Tracked Touch

`Unity/Assets/Scenes/Link/Phase4/2 Tracked Touch.unity`, with its
graph `touch level` and its hub session
`Link/Sessions/2 Tracked Touch.hubsession.json`

Two scripted fingers (touch actors moved by `LinkActorMover`) dip into
a touch volume, one quick and deep, one slow. The graph turns each
touch into a level with a *Tracked Envelope*, the tracked envelope of
1.x: it rises at the touch to a height set by the approach speed;
while the finger stays, its sustain is modulated by the depth; when it
parts, it falls over a release long for a slow parting and short for
a quick one (the final field `partSpeed` feeds `releaseTime`). The
level lights a disc on the volume's floor under the finger (vectors
multiplied and added: the position flattened, the floor's place added),
tinted through a gradient and sized by the level; the loudest touch's
level of the last four seconds is drawn on the board behind
(`LinkLevelTrace`). The mouse does not touch the volume: only the
scripted fingers do.

Needs: nothing. With the hub: its session, `touch level` reading
`touch` into `glow`.

Last checked 2026-12-22 (M10): its scene tests pass: two touches
written by hand reach the level the graph gives (sustain 0.65 x the
amplitude of the approach x the modulation of the depth, to 10⁻³),
follow a change of depth at the next step, and part in 0.46 s and
2.29 s, as the release over the parting speed says; the scripted
fingers touch and the trace rises. Its Play Mode test played it 10 s.
Captures looked at. Not opened by a person.

### 3 Curves And Ranges

`Unity/Assets/Scenes/Link/Phase4/3 Curves And Ranges.unity`, with its
graphs `pad glow` and `pad centred` and its hub session
`Link/Sessions/3 Curves And Ranges.hubsession.json`

Two pointer pads, played by the same three scripted fingers (or the
mouse). The graph `pad glow` draws each finger as a glow: its position
split; across through a *Curve* of keys (a bump at the middle) into a
size; along through a *Gradient* into a tint; its speed through a
*One Euro* filter into a level; its world split and joined again a
little above the pad. Each remap takes its range from the schema
(`in` is `declared`). The left pad is `pad` (`pointer`: positions 0 to
1, speed 0 to 4). The right pad goes first through `pad centred` into
`centred`, of the schema `centredPointer` that the scene registers,
which declares positions from -1 to 1 and speeds to 8 (in Link's table
of ranges too, so that the hub reads them in the description); the
same graph `pad glow` reads it and draws the same picture.

Needs: nothing. With the hub: its session, `pad glow` reading `pad`
into `glow` and `centred glow` reading `centred` into `glow-b`, both
with the graph `pad glow`; `pad centred` stays in the scene.

Last checked 2026-12-22 (M10): its scene tests pass: the same stroke
written into both pads gives both glows the same size (0.265, the
curve's keys at 0.25), tint and level to 10⁻⁴, and to 5·10⁻³ for the
level after a change (the right pad's stream passes one map more and
may be a step behind, its filter with it); the scripted strokes begin
as many streams on both. Captures looked at. Not opened by a person.

### 4 One Graph Two Places

`Unity/Assets/Scenes/Link/Phase4/4 One Graph Two Places.unity`, with
its graph `pad echo` and its hub session
`Link/Sessions/4 One Graph Two Places.hubsession.json`

One graph file, `pad echo`, worked twice. A pointer pad on the left,
played by the scripted fingers or the mouse; in the middle,
`scene-echo`, which the scene's map writes; on the right, `hub-echo`,
shared writable, which the hub writes through the session's route. The
graph copies the pointer's fields, smooths its speed, and gives its
pressure a *Tracked Envelope* (tracking the pressure, modulated by the
smoothed speed), so that each echo outlives its stroke by its release.
The boards below draw the pressure of each echo and their difference,
the streams paired by their `pointer` (the newest of each, since the
scripted fingers come back while their last echo releases), with the
difference now and at most in the label.

Needs: the hub with its session to see the right side:
`Link/hub.sh --session "4 One Graph Two Places"`. Without, the label
says the hub writes nothing.

Last checked 2026-12-22 (M10): its scene test passes against the
scripted hub working the session's graph with the hub's engine ported
(`LinkGraphRoute`): every stroke in both places, two at once; the
difference of pressure has a median of 0.0001 and a peak of 0.08, one
frame of the attack, since the hub's echo comes a frame later (series
in `Unity/Temp/LinkScenes/phase4_difference.tsv`). Its Play Mode test,
on the system's clock: a median of 0.0005 and a peak of 0.39 over
6.5 s, the frames of the Editor being uneven. Captures looked at. Not
run against the real hub; not opened by a person.

## 7. The Link window on a scene

*Window > Sonosthesia > Link* (Phase 5) is not a scene. It shows any
open scene that uses channels, so it is the quickest way to see how
one of the scenes above is made and whether it is well connected.

![The Link window on 4 One Graph Two Places, in Play Mode](Images/link-window.png)

Open `4 One Graph Two Places` and the window, start the hub with
*Start hub ▾ > Headless > 4 One Graph Two Places* (once built:
`Link/hub.sh build`), and play:

- **Scene**: `pad` is written by the pointer source and shared
  readable; `scene-echo` is written by the scene's graph; `hub-echo`
  by the hub. Unfold one to see its fields, their ranges and its
  streams as bars.
- **Maps** opens the scene's graph. **Routes** has `pad echo`, bound.
- **Get graph** under the route takes its graph into Unity. Once the
  asset is changed there, **Send to the hub** puts it back, if *Accept
  graphs from tools* is on in the hub's window (or the headless hub was
  started with `--accept-graphs`).
- **Problems** gathers what is wrong in the scene and in the routes
  that name it, with a button where the remedy is known.
- *Session ▾*, with no hub running, tells a session's routes against
  the open scene.

[Design](Design.md) §26.5 describes it. *Add channel…*, *Share* and
the others change the open scene: undo, or do not save.

Last checked 2026-12-23 (Phase 5, M5), on this scene and on a new one,
against the release hub of 0.4: its captures looked at, its buttons
pressed by script; `Sonosthesia.Link.Channels.Editor.Tests` 23 passed.
On 2026-12-23 at M9 it was used again on the scene of the
[tutorial](Tutorials/ChannelsAndMappings.md), 26 of its tests passed,
and the owner had tried it (Phase 5, §9.8) and followed the tutorial
with it. At M10 *Send to the hub* was pressed, by script, on that scene
while it played, against the release hub: the next stream had the
change. Its menus and dialogs were not clicked by an agent.
