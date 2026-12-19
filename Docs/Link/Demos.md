# Link - Demos

The demo scenes of Link: where each is, how to build and run it, what
it shows and what it needs.

The seven scenes of [Phase 1](Done/Phase1-HubAndUnityClient.md),
finished on 2026-12-18, and the four of
[Phase 2](Done/Phase2-AbletonLive.md), finished on 2026-12-19, which
show a set open in Live and run on the mock too. Each says below how it
was last checked. None is obsolete.

## 1. Where the scenes are and how they are made

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/Link/Phase1` and `Phase2`, each with its `Materials/` and `Prefabs/` |
| Builders | `Unity/Assets/Editor/Link/LinkPhase1Builder.cs` and `LinkPhase2Builder.cs`, menus *Sonosthesia > Link > Phase 1 > Create All* and *Phase 2 > Create All* (one entry per scene too). Change the builder, not the scene. The folder constant is `LinkDemoUtility.SceneRoot`. Without an Editor open, a batch Editor runs a builder: `Unity -batchmode -quit -projectPath Unity -executeMethod Sonosthesia.Link.Demos.Editor.LinkPhase2Builder.CreateAll` |
| Scene scripts | `Unity/Assets/Scenes/Link/Demos` (`Sonosthesia.Link.Demos`): `LinkKeysDisplay`, `LinkSceneStatus`, `LinkDemoGlow`, `LinkNoteView` (a note's object), `LinkPointerDot` (a touch's dot), `LinkConnectionView` (scene 1), `LinkBeatDisplay` (scene 5), `LinkSessionGrid` (scene 6 and Phase 2 scene 1), `LinkLoopProbe` and `LinkLatencyView` (scene 7 and Phase 2 scene 4); for Phase 2, `LinkSourceView` (scene 2), `LinkClipNotes` (scene 3) and `LinkEffectProbe` (scene 4). Copies, not references, of the MIDI and Control Channels sections' demo scripts: sections stay apart. The assembly refers to the Input System for the grid's clicks |
| Scene tests | `Unity/Assets/Tests/Link/EditMode` (`Sonosthesia.Link.SceneTests`: `LinkSceneTests` for Phase 1, `LinkPhase2SceneTests` for Phase 2). Each scene is driven against a hub in memory (`ScriptedHub`); a scene open in the Editor is skipped, so open an empty scene after running the builder. Explicit tests (category `LinkPerformance`) start the real hub |

## 2. Starting the hub

The scenes connect to a hub: the application, with its window, or the
headless hub. Both are built in `Link/`:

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

The application's window shows the peers with their delays, the feeds
with their switches, the ports, a monitor of the last messages, and the
commands; its settings (name, port, this machine only, announced or
not) apply at the next start. [Design](Design.md) §3.2 describes it.

A scene's `Link` object holds its `LinkConnection`: by default it
connects to the first hub found by discovery. With `--local-only` there
is no discovery: set *Hub* to *Address* (`127.0.0.1:47400` by default).
In Edit Mode a scene connects only when *Connect In Edit Mode* is on.

## 3. The scenes

Every scene has a caption on its camera: what it shows, then, twice a
second, the hub, the feeds (`*` marks those subscribed), the clock
offset and the delays of [Design](Design.md) §7 that the client
measured over its last second.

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

