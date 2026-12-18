# Link - Demos

The demo scenes of Link: where each is, how to build and run it, what
it shows and what it needs.

The seven scenes of [Phase 1](Done/Phase1-HubAndUnityClient.md),
finished on 2026-12-18. Each says below how it was last checked. None
is obsolete.

## 1. Where the scenes are and how they are made

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/Link/Phase1`, with their `Materials/` and `Prefabs/` |
| Builder | `Unity/Assets/Editor/Link/LinkPhase1Builder.cs`, menu *Sonosthesia > Link > Phase 1 > Create All* (one entry per scene too). Change the builder, not the scene. The folder constant is `LinkDemoUtility.SceneRoot` |
| Scene scripts | `Unity/Assets/Scenes/Link/Demos` (`Sonosthesia.Link.Demos`): `LinkKeysDisplay`, `LinkSceneStatus`, `LinkDemoGlow`, `LinkNoteView` (a note's object), `LinkPointerDot` (a touch's dot), `LinkConnectionView` (scene 1), `LinkBeatDisplay` (scene 5), `LinkSessionGrid` (scene 6), `LinkLoopProbe` and `LinkLatencyView` (scene 7). Copies, not references, of the MIDI and Control Channels sections' demo scripts: sections stay apart. The assembly refers to the Input System for the grid's clicks |
| Scene tests | `Unity/Assets/Tests/Link/EditMode` (`Sonosthesia.Link.SceneTests`). Each scene is driven against a hub in memory (`ScriptedHub`); a scene open in the Editor is skipped, so open an empty scene after running the builder. Explicit tests (category `LinkPerformance`) start the real hub |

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
```

It publishes `live/state` (the session, taking commands) and
`live/time` (its musical time, with tempo and signature changes and its
loop announced in advance); [Design](Design.md) §10 describes both and
its files. `q` and Enter stop it; it connects again by itself when the
hub comes back.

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
Not yet looked at in Play Mode by a person.

### 6 Mock Session

`Unity/Assets/Scenes/Link/Phase1/6 Mock Session.unity`

The session of `live/state` as a grid, made from a `LinkStateMirror`
(paths `song/**`, the tracks' names, colours and mutes, their clips and
their devices' parameters). A column per track with its name; a cell
per clip slot, in the clip's colour, with its name: dim when it does
not play, blinking when it is triggered, lit while it plays and
pulsing on the beat of `live/time`; an empty slot is grey. Under the
clips, a bar per parameter (up to four a track) filled to its value.

A click on a clip launches it (the mock starts it at the next bar). A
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
drag's value came back as state. Not yet clicked in Play Mode by a
person.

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
