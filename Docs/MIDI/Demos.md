# MIDI - Demos

The demo scenes of MIDI: where each is, how to build and run it, what
it shows and what it needs.

Five scenes, built by Phase 1 on 2026-12-17
([Done/Phase1-NotesAndChannelsBridge.md](Done/Phase1-NotesAndChannelsBridge.md)).

## Contents

1. [Building and running](#1-building-and-running)
2. [1 Monitor](#2-1-monitor)
3. [2 MPE Notes](#3-2-mpe-notes)
4. [3 Notes As Streams](#4-3-notes-as-streams)
5. [4 Pad To Notes](#5-4-pad-to-notes)
6. [5 Through](#6-5-through)
7. [Tests and how the scenes were last checked](#7-tests-and-how-the-scenes-were-last-checked)

## 1. Building and running

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/MIDI/Phase1`, with the `Materials/` and `Prefabs/` the builder writes. Generated: change the builder, not the scene |
| Builder | `Unity/Assets/Editor/MIDI` (`MidiPhase1Builder`, `MidiDemoUtility`, whose `SceneRoot` is the folder constant). Menu *Sonosthesia > MIDI > Phase 1 > Create All*, or one item per scene. Building replaces the scene open in the Editor |
| Scripts of the scenes only | `Unity/Assets/Scenes/MIDI/Demos` (`Sonosthesia.Midi.Demos`): the keys display, the MPE note display, the note stream view, the pointer dot, the status caption |
| Tests | `Unity/Assets/Tests/MIDI` (§7) |

Open a scene and press Play. Every scene runs on any machine with no
device:

- **MIDI In.** A scene that reads MIDI has an object *MIDI In*: a
  `MidiInputSwitch` over a *Port* (`MidiPortInput`) and a *Pattern*
  (`MidiPatternInput`, an eight-second loop). The port names no port,
  so the pattern plays. To play from a keyboard, type its port name in
  *MIDI In/Port* (or `*` for the first port), in Play Mode or before.
  The switch takes the port as soon as it is open, ending the pattern's
  notes.
- **MIDI Out.** A scene that writes MIDI has an object *MIDI Out*: a
  `MidiOutputMonitor` that keeps the messages for the keys display and
  forwards them to a *Port* (`MidiPortOutput`) that names no port. Name
  a synth's port there to hear the scene.
- Ports open in Play Mode only. On Windows a port opens for one handle
  at a time ([Design](Design.md) §7): close the synthesizer's scenes,
  or any other program holding the port, first.
- A caption at the top left says what the scene shows; a status line
  under it, twice a second in Play Mode, gives the input in use, the
  port's state and the counts.

The scenes use the MIDI packages and Control Channels, and nothing of
another section. Scene 4 also uses Control Channels' pointer source
(`com.sonosthesia.channels.interaction`).

## 2. 1 Monitor

`Phase1/1 Monitor.unity`. **The raw messages of an input**, with no
note decoded.

- A keyboard of 61 keys (C2 to C7) lights each held key, brighter by
  its velocity and its polyphonic pressure.
- Above it, for each of the sixteen channels: a bar of its bend, a bar
  of its channel pressure, and lamps for controllers 1 and 74.
- The pattern plays plain MIDI: chords on channel 1 under a modulation
  wheel that rises and falls, a line on channel 2 that bends and is
  pressed, and a held note on channel 1 given polyphonic pressure.

Needs: nothing. Shows: `MidiInputComponent` read by a script once a
frame (`MidiKeysDisplay`).

## 3. 2 MPE Notes

`Phase1/2 MPE Notes.unity`. **Notes decoded in code**, with no control
channel.

- A sphere per note along a ruler of pitch (C2 to C7): its pitch and
  its bend move it, its pressure sizes it, its slide gives its hue, its
  velocity lifts it. It fades when the note ends.
- The pattern sends the MPE configuration (a lower zone of fifteen
  members), then six overlapping notes on members 2 to 7, each with
  its own glide (up to an octave), swell of pressure and slide.

Needs: nothing; an MPE instrument for the owner's check. Shows: a
`MidiNoteDecoder` in MPE mode and an `IMidiNoteListener`
(`MpeNoteDisplay`).

## 4. 3 Notes As Streams

`Phase1/3 Notes As Streams.unity`. **The bridge**: each note is a
stream of the control channel `notes` (schema `note`).

- A `MidiNoteSource` decodes the same MPE pattern and writes the
  streams; a `StreamPool` of Control Channels gives each stream an
  object placed by its pitch and bend, sized by its pressure, and faded
  over the stream's tail of 0.5 s after the note ends.

Needs: nothing. Shows: the `note` schema, `MidiNoteSource`, a stream
pool fed by notes.

## 5. 4 Pad To Notes

`Phase1/4 Pad To Notes.unity`. **A touch of Control Channels plays MPE
notes out.**

- Press on the grey pad with the mouse (or a touch). Each press is a
  stream of the channel `pad` (schema `pointer`), shown by a dot. A
  `ChannelMap` makes a stream of `notes` of it: the pitch from the
  position across the pad (two octaves, 48 to 72, gliding as the finger
  moves), the slide from the position up the pad, the pressure from
  the press, a velocity of 0.8.
- A `MidiNoteOutput` plays `notes` out as MPE. The keys display at the
  back shows the messages sent: keys, and the bend, pressure and slide
  of each member channel.
- With no one touching, three scripted fingers play for six seconds in
  a loop; a real touch takes over and the script returns two seconds
  after it.

Needs: nothing; a synth on a port (named in *MIDI Out/Port*) to hear
it, ideally an MPE one, as the owner's check.

## 6. 5 Through

`Phase1/5 Through.unity`. **Notes in, changed by an operation of
Control Channels, notes out.**

- The MPE pattern (or a port) is decoded into the channel `in` (blue,
  below). A `ChannelMap` writes `out` (orange, above): the pitch a fifth
  up, the pressure given a floor of 0.25, the other fields copied.
- A `MidiNoteOutput` plays `out` as MPE; the keys display under the
  notes shows what was sent.

Needs: nothing; a keyboard and a synth for the owner's check.

## 7. Tests and how the scenes were last checked

| Assembly | Covers |
| --- | --- |
| `Sonosthesia.Midi.SceneTests` (`Assets/Tests/MIDI/EditMode`) | For each scene: only MIDI and Channels components and no problem reported; its scripts allocate 0 bytes over 1,000 frames after 1,000 of warm-up. Then one test a scene, played from code on a manual clock: the keys and channel bars of scene 1 follow the pattern; each note of scene 2 has its sphere moved by its own bend; each note of scene 3 is a stream with its values; the scripted fingers of scene 4 send MPE notes (configuration, member channels, bends); the notes of scene 5 come out a fifth up. A scene open in the Editor is ignored: open a new scene after running the builder |
| `Sonosthesia.Midi.PlayModeTests` (`Assets/Tests/MIDI/PlayMode`, `--mode playmode --async-tests true`) | Each scene eight seconds in Play Mode: no warning or error, MIDI moved (messages gathered, notes decoded, streams begun, messages sent). Writes readings and a capture of each scene to `Unity/Temp/MidiScenes` |

**Last checked on 2026-12-17**, at the close of Phase 1 (Unity
6000.7.0f1, windowed Editor): scene tests 15 passed, Play Mode tests 5
passed, and the captures in `Unity/Temp/MidiScenes` looked at. The Play
Mode readings: scene 1 gathered 456 messages; scene 2 decoded 7 notes;
scene 3 began 7 streams; scene 4 sent 1,067 messages over 10 streams;
scene 5 sent 243 over 14 streams. **No scene has been played with a
device yet**: the owner's checks ([Backlog](Backlog.md) §1).
