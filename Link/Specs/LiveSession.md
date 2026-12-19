# The Live session

Version **0.4**, written on 2026-12-19 at Phase 2's M6 and corrected at
M7 and M8 the same day, when the bridge and the device were built and
first run in Live
([plan](../../Docs/Link/Done/Phase2-AbletonLive.md) §5.7, D13, D24, D25).
0.2, the same day: the Remote Script tells the tree beside the device,
at the owner's choice after M9 (§7.7). 0.3, at M12: the bridge's own
part in time, `source/buffer` and `source/output_offset` (§3.8, §6),
and its interest (§7.4); the messages are unchanged. 0.4, at M13: a
clip's `notes` (§3.3), with open points 1, 4 and 7 settled (§9).
It is the second document of the specification, beside
[the protocol](Protocol.md). It says:

- what a source of Ableton Live publishes, in two feeds of the
  protocol;
- the nodes of its tree, their values and the actions they take;
- how its time is published;
- the messages between the hub's Live bridge and the two programs in
  Live that, with it, are that source: the Max for Live device and the
  Remote Script.

The protocol's frames are not changed by this document: the tree is
carried by snapshots and changes (Protocol §11), commands by command
frames (§12), time by time frames (§10).

The reasons are in [Design](../../Docs/Link/Design.md) §18 to §21:
what Live gives, what it costs, why the source is a device with a
bridge in the hub, and why a Remote Script tells the tree beside it.

## Contents

1. [Conventions](#1-conventions)
2. [The feeds](#2-the-feeds)
3. [The tree](#3-the-tree)
4. [Changes of structure](#4-changes-of-structure)
5. [Commands](#5-commands)
6. [Time](#6-time)
7. [The device, the script and the bridge](#7-the-device-the-script-and-the-bridge)
8. [Session fixtures](#8-session-fixtures)
9. [Open points](#9-open-points)

## 1. Conventions

- **Must**, **may** and **should** are used as in the protocol.
- `<i>`, `<j>` and so on are indexes counted from 0, written in
  decimal: `tracks/2/clips/0`.
- **Beats** are quarter notes, as in the protocol. Live's own beats
  are quarter notes too.
- **The source** is the bridge with the device, the Remote Script
  (the script), or both. "Publishes" means that the bridge sends it to
  the hub's clients; what the device and the script must do for it is
  said in §7.
- **The teller** is whichever of them walks and observes the tree: the
  script when it is there, else the device (§7.7).
- A name in `code` after a node is the name of what it reads in
  Live's Object Model (LOM), as the device uses it. The script reads
  the same names in Live's Python interface.

## 2. The feeds

| Name | Kind | Holds |
| --- | --- | --- |
| `live/state` | State | The tree of §3 |
| `live/time` | Time | The segments of §6 |

- The bridge declares both feeds when the device or the script first
  says hello (§7.2), and removes them when both have gone (§7.6), as
  the hub does for a source that leaves (Protocol §8). `live/time` has
  segments only while the device is there.
- One source at a time. A second device, or the mock while a device is
  connected, finds the names taken (Protocol §8) and the bridge tells
  the device it is refused (§7.2).
- The mock publishes the same feeds with the same tree, from its
  session files. It is never run beside a device.

## 3. The tree

Every node of the tree, with its value type (Protocol §11), what may
be set, and its actions (§5). A node with no type in the table holds
nothing (the type `nothing`) and groups its children.

A node exists only where Live has what it reads. A track that cannot
be armed has no `arm`, and an empty slot has no `name`. A scene with
no tempo of its own has a `tempo` that holds nothing, as `start_beat`
does while its slot is not triggered.

A grouping node exists even when it is empty: `tracks`, `scenes`,
`returns`, `song/locators`, a track's `sends`, `clips` and `devices`,
and a device's `parameters`.

The order of the root's children is `song`, `tracks`, `scenes`,
`returns`, `master`, `names`, `source`. The order of a node's
children is the order of the tables below.

### 3.1 The song

| Path | Type | Set | Actions | From Live |
| --- | --- | --- | --- | --- |
| `song` | | | `start`, `stop`, `continue`, `stop_clips` | `start_playing`, `stop_playing`, `continue_playing`, `stop_all_clips` |
| `song/name` | text | | | Live 11's API gives no name of the set: the name given to the device (its `name` message), else `Live` |
| `song/tempo` | float | 20 to 999 | | `tempo` |
| `song/numerator` | int | | | `signature_numerator` |
| `song/denominator` | int | | | `signature_denominator` |
| `song/playing` | bool | yes: true continues, false stops | | `is_playing` |
| `song/quantisation` | int, a name of `names/quantisation` | 0 to 13 | | `clip_trigger_quantization` |
| `song/loop` | bool | yes | | `loop`: the Arrangement's loop |
| `song/loop_start` | float, beats | 0 or more | | `loop_start` |
| `song/loop_length` | float, beats | more than 0 | | `loop_length` |
| `song/root` | int, 0 (C) to 11 (B) | | | `root_note` |
| `song/scale` | text | | | `scale_name` |
| `song/intervals` | floats, semitones above the root | | | `scale_intervals` |
| `song/locators/<n>` | | | `jump` | `cue_points` in Live's order, which is by time; `jump` |
| `song/locators/<n>/name` | text | | | `name` |
| `song/locators/<n>/beat` | float | | | `time` |

### 3.2 Tracks

`tracks/<i>` are the set's tracks in Live's order (`tracks`),
group tracks included, returns and the master not.

| Path | Type | Set | Actions | From Live |
| --- | --- | --- | --- | --- |
| `tracks/<i>` | | | `stop` | `stop_all_clips` of the track |
| `tracks/<i>/id` | int | | | The LOM's id of the track (D14); from the script, Live's own identity of the object (`_live_ptr`), another number. Either is the same for the track as long as the teller runs |
| `tracks/<i>/name` | text | | | `name` |
| `tracks/<i>/colour` | colour | | | `color` |
| `tracks/<i>/type` | text: `midi`, `audio` or `group` | | | `has_midi_input`, `is_foldable` |
| `tracks/<i>/group` | int: the index of the group track it is in, or −1 | | | `group_track` |
| `tracks/<i>/mute` | bool | yes | | `mute` |
| `tracks/<i>/solo` | bool | yes | | `solo` |
| `tracks/<i>/arm` | bool, only where `can_be_armed` | yes | | `arm` |
| `tracks/<i>/volume` | float, 0 to 1 (0.85 is 0 dB) | 0 to 1 | | `mixer_device volume value` |
| `tracks/<i>/pan` | float, −1 to 1 | −1 to 1 | | `mixer_device panning value` |
| `tracks/<i>/sends/<s>` | float, 0 to 1, one per return | 0 to 1 | | `mixer_device sends <s> value` |
| `tracks/<i>/playing_slot` | int, or −1 for none | | | `playing_slot_index`; Live's −2 (stopped) is published as −1 |
| `tracks/<i>/fired_slot` | int, or −1 for none | | | `fired_slot_index`; −2 (a stop is triggered) is published as −2 |

### 3.3 Clip slots and clips

`tracks/<i>/clips/<j>`: one per scene, for every track but a group
track's slots, which Live keeps too and which are published the same
way.

| Path | Type | Set | Actions | From Live |
| --- | --- | --- | --- | --- |
| `tracks/<i>/clips/<j>` | | | `launch` where there is a clip | `clip_slots <j> fire` |
| `.../has_clip` | bool | | | `has_clip` |
| `.../name` | text, only with a clip | | | `clip name` |
| `.../colour` | colour, only with a clip | | | `clip color` |
| `.../length` | float, beats, only with a clip | | | `clip length` |
| `.../looping` | bool, only with a clip | | | `clip looping` |
| `.../loop_start`, `.../loop_end` | float, beats, only with a clip | | | `clip loop_start`, `loop_end` |
| `.../playing` | bool | | | `playing_slot_index` of the track is `<j>` |
| `.../triggered` | bool | | | `fired_slot_index` of the track is `<j>` |
| `.../start_beat` | float while `triggered`, nothing otherwise; on every slot | | | Computed by the device: the next boundary of the launch quantisation (the clip's own, else the song's) after the song's position when it was triggered (S7) |
| `.../notes` | floats while the clip plays or is triggered, nothing otherwise; only on a slot with a clip of a MIDI track | | | `get_notes_extended` over every pitch and time; told again when `notes` changes. Five numbers a note: pitch, start and duration in beats of the clip (from its start, not its loop), velocity, muted (0 or 1). Sorted by start, then pitch. At most 256 notes from the script, 128 from the device, the first by start (below) |

`...` stands for `tracks/<i>/clips/<j>`.

A clip's notes are told only while they can sound: a set of 64 × 32
clips would otherwise send every note of every clip in its snapshot
and observe them all. A client that wants a clip's notes before it
plays launches it, or reads them when it is triggered, a quantum
ahead. A value of 256 notes is about 5.3 KB, which fits in one
datagram of the script; Max's `udpsend` cut messages of about 5 KB
(M8), so the device gives at most 128 (about 2.7 KB). A clip with
more gives its first notes by start, and nothing says that it was cut:
a client that sees exactly the most notes may assume it was. Both
tellers start a new slice before a record that would take a slice
past its limit (§7.3).

### 3.4 Devices and parameters

| Path | Type | Set | Actions | From Live |
| --- | --- | --- | --- | --- |
| `tracks/<i>/devices/<k>` | | | | `devices <k>`, the track's chain only; devices inside racks are not published in 0.1 |
| `.../name` | text | | | `name` |
| `.../class` | text | | | `class_name` |
| `.../on` | bool | | | `is_active` |
| `.../parameters/<p>/name` | text | | | `name` |
| `.../parameters/<p>/value` | float | `min` to `max` | | `value` |
| `.../parameters/<p>/min`, `max` | float | | | `min`, `max` |
| `.../parameters/<p>/display` | text | | | `str_for_value` of the value, as Live shows it |
| `.../parameters/<p>/quantized` | bool | | | `is_quantized` |

`...` stands for `tracks/<i>/devices/<k>`. Returns and the master have
their devices the same way.

### 3.5 Scenes

| Path | Type | Set | Actions | From Live |
| --- | --- | --- | --- | --- |
| `scenes/<j>` | | | `launch` | `scenes <j> fire` |
| `scenes/<j>/id` | int | | | The LOM's id; from the script, as a track's |
| `scenes/<j>/name` | text | | | `name` |
| `scenes/<j>/colour` | colour | | | `color` |
| `scenes/<j>/triggered` | bool | | | `is_triggered` |
| `scenes/<j>/tempo` | float where the scene has a tempo of its own, nothing otherwise | | | `tempo`, `tempo_enabled` |
| `scenes/<j>/numerator`, `denominator` | int where the scene has a signature of its own, nothing otherwise | | | `time_signature_numerator`, `_denominator`, `_enabled` |

### 3.6 Returns and the master

`returns/<r>` holds `id`, `name`, `colour`, `mute`, `solo`, `volume`,
`pan`, `sends/<s>` and `devices`, as a track does, with the same sets.
`master` holds `volume`, `pan` and `devices`; it has no name in Live's
interface and none here.

### 3.7 Names of integers

`names/quantisation/<n>` is a text for each value of
`song/quantisation`: `None`, `8 Bars`, `4 Bars`, `2 Bars`, `1 Bar`,
`1/2`, `1/2T`, `1/4`, `1/4T`, `1/8`, `1/8T`, `1/16`, `1/16T`, `1/32`
(0 to 13, as Live counts them). A client reads them once.

### 3.8 The source

| Path | Type | Holds |
| --- | --- | --- |
| `source/form` | text | Who tells the tree: `device`, `script` (or `mock`) |
| `source/version` | text | The teller's version |
| `source/live` | text | Live's version, `11.3.22` |
| `source/part` | text | What the user has chosen to publish in the device: `all`, or a list of `mixer`, `clips`, `devices`, `notes` joined by commas. The script publishes `all` |
| `source/buffer` | int | The audio buffer in samples. Where the teller says nothing (the script always; the device, whose `adstatus` answers nothing in Live), the bridge gives what it reads from the time pairs (§6.4), else nothing |
| `source/output_offset` | float, ms | From the beat of `live/time` to Live's MIDI output at the hub (§6.3); given by the bridge as `source/buffer` is |
| `source/errors` | int | Errors the device met since it started |

## 4. Changes of structure

Names are indexes (D14). When a track, a slot, a device or a locator is
added, moved or deleted, the indexes after it change:

- **Tracks.** The source removes every track from the first index that
  changed to the end of the list, and declares them again with their
  new contents, in **one** changes step. A client sees the list as it
  is now after that step, with no state in between. A track added or
  deleted at the end costs only that track.
- **Locators** are removed and declared again, all of them, in one
  step.
- **A track's devices** are removed and declared again, all of them, in
  one step.
- **Scenes and returns** change every track's slots or sends: the
  source walks the whole tree again, as a new snapshot (a new
  generation, §7.3).
- `id` lets a client follow a track or a scene across such a step.

The cost of a track added at the start of a large set is in Design
§20.4 (open point 3).

## 5. Commands

Commands are those of Protocol §12, on the nodes that §3 lists with a
set or an action.

| Node | Command | What happens in Live |
| --- | --- | --- |
| `song` | call `start` | Plays from the start of the Arrangement (`start_playing` after the position is set to 0) |
| `song` | call `stop`, `continue` | `stop_playing`, `continue_playing` |
| `song` | call `stop_clips` | `stop_all_clips`: quantised as a launch |
| `song/tempo`, `song/quantisation`, `song/loop`, `song/loop_start`, `song/loop_length` | set | The value is given to Live |
| `song/playing` | set | As `continue` or `stop` |
| `song/locators/<n>` | call `jump` | `jump`: waits for the launch quantisation while playing. **No node shows it pending** (S7); the jump is seen in `live/time` |
| `tracks/<i>`, `returns/<r>` | call `stop` | The track's clips stop, quantised |
| `.../mute`, `solo`, `arm`, `volume`, `pan`, `sends/<s>` | set | The value is given to Live |
| `tracks/<i>/clips/<j>` | call `launch` | `fire`: the slot is `triggered` until the boundary, with its `start_beat`, then `playing`. While the transport is stopped the clip starts at once and Live starts the transport |
| `scenes/<j>` | call `launch` | `fire`, with its tempo and signature where it has them |
| `.../parameters/<p>/value` | set | The value is given to Live |

- The device answers every command (§7.4). Done means Live took it;
  the effect is told by the state.
- A value outside the range of §3 is refused with reason 6; a node
  with no set in §3, with reason 7; an action a node does not list,
  with reason 5. A command on a node that Live removed between the
  client's view and the device's, with reason 3.
- **Undo** (Design §18.5). Launches, stops, jumps and the transport
  leave no step in Live's undo history. A set joins the step Live is
  building at that moment, which may hold a change of the user's. A
  device cannot mark a step of its own.

## 6. Time

### 6.1 Segments

`live/time` carries segments (Protocol §10).

- **When.** A frame is sent:
  - when the transport starts, stops or jumps;
  - when the tempo or the signature changes;
  - when a launch that brings a tempo or a signature is triggered or
    cancelled;
  - when the position drifts from what the last segment gives by more
    than 0.1 ms (§6.4).
- **Jumps.** A start, a stop, a locator's jump and a loop's return are
  segments with the jump flag. A drift is a correction, without it.
- **The bar origin** is such that bars go on being counted from the
  start across a change of signature, which Live makes at a bar line:
  after a change to 3/4 at beat 8 (bar 2 of 4/4), the origin is 2 and
  beat 14 starts bar 4, as in Live.

### 6.2 What is known in advance (S7)

A frame carries, after the current segment:

- for a triggered scene with a tempo or a signature of its own, the
  segment that starts at its `start_beat` with them;
- while the Arrangement's loop is on and the position is inside it,
  the jump at the loop's end back to `loop_start`.

The following are not known before they happen and are never
announced:
- a jump to a locator;
- the Arrangement's tempo automation;
- signature changes in the Arrangement;
- a change made in Live's interface;
- a clip's notes before it is triggered (§3.3), and their changes
  while it plays;
- where in its loop a clip is that was launched before a client
  joined: `start_beat` holds only while it is triggered, and the
  clip's playing position is not published (§9).

### 6.3 Which "now"

The beat of `live/time` is the beat that Live computes for the start
of an audio buffer. A note Live plays reaches the hub one audio buffer
plus 1.14 ms later (Design §20.7, measured at 512 samples).

- `source/output_offset` gives that delay in milliseconds, so that a
  client may add it: the buffer over the sample rate, plus 1.14 ms.
- The offset to the audio heard, which adds the interface's output
  latency, is not published in 0.1.

### 6.4 How the bridge makes the segments

From the device's time messages (§7.5):

- **The first message of each of Live's bursts** is the pair taken at
  the start of a buffer (Design §18.4, §20.2). Live computes a
  buffer's signal vectors together, and the messages of the later
  vectors arrive with the first, up to a buffer ahead. A pair is
  therefore the first new sample count after a gap of more than
  0.25 ms, at the sample count where most bursts start. Arrivals that
  lie later than the line of the earlier pairs by more than 0.5 ms are
  late packets and are dropped.
- **The buffer and the sample rate** come from the same messages: the
  buffer is the most common step of the sample count from one burst
  to the next; the rate, the sample count over two seconds, taken as
  the nearest usual rate.
- **The line** of those pairs, beat against the hub's time, gives the
  tempo and the position. A change of tempo or signature in the
  messages, or a break in the beat of more than 50 ms, starts a
  segment. An earlier pair by more than 0.1 ms moves the line to it; a
  second of pairs all later by more than 0.1 ms moves it later.
- **What it announces** (§6.2) the bridge reckons from the tree: the
  loop's start and length, and a triggered scene's tempo and
  signature at the next boundary of the song's launch quantisation
  after the beat at which `triggered` was told. A frame is sent again
  with them whenever they change.
- **Stamped by the hub.** The pairs are stamped on arrival with the
  hub's clock: the device and the hub are on one machine, and Design
  §18.4 measured that path at 0.05 ms (p99) at 64 samples and 0.17 ms
  at 512.

## 7. The device, the script and the bridge

### 7.1 Transport

- OSC 1.0 messages over UDP on the machine's own address: one message
  per datagram, no bundles.
- **Size.** Max's `udpsend` cut messages of about 5 KB in Live 11.3.22
  (M8). The device keeps a message under about 3 KB. A step of
  changes that would be larger is sent as a new snapshot instead.
- The bridge listens on `127.0.0.1:47401` (D6). The device listens on
  `47402` (its patcher's `udpreceive`), the script on `47403`, and each
  gives its port in its hello. One device and one script per machine.
  The script sends from the port it listens on; the bridge knows the
  device's messages by its address alone, since `udpsend` sends from a
  port of its own.
- The script's messages may be up to 8,000 bytes: macOS's largest
  datagram on the loopback is 9,216 (`net.inet.udp.maxdgram`).
- Max's `udpsend` writes integers as `i` (32 bits), floats as `f`
  (32 bits) and symbols as `s`. The bridge must also accept `d`
  (64-bit floats) and `h` (64-bit integers) wherever `f` and `i` are
  written here.

### 7.2 Hello, welcome, refuse

| Address | From | Arguments |
| --- | --- | --- |
| `/link/hello` | device, script | `i` version of this document's messages (1), `s` its version, `s` Live's version, `i` the port it listens on; then `s` `script` from the script, nothing from the device |
| `/link/welcome` | bridge | `i` 1, `s` the hub's name |
| `/link/refuse` | bridge | `s` a text for a person: the version is not one it speaks, or the feeds are taken |
| `/link/bye` | device, script | none: it is being removed or Live is closing |
| `/link/tree` | bridge, to the device | `i` 1: the device walks and tells the tree; 0: the script tells it, and the device walks and observes nothing (§7.7) |

A device says hello when `live.thisdevice` tells it it is ready, and
again every second until it is welcomed; the script, when Live starts
it, likewise. A hello from the teller that is already welcomed starts
it again: the bridge forgets its tree, and the teller sends a
snapshot. A hello from the device while the script tells the tree
leaves the tree alone.

### 7.3 The tree: records as triples

A record is three arguments: `s` path, `s` tag, and a value.

| Tag | Value | Record |
| --- | --- | --- |
| `n` | `i` 0 | Set the node to nothing |
| `b` | `i` 0 or 1 | Set a boolean |
| `i` | `i` | Set an integer |
| `f` | `f` | Set a float |
| `s` | `s`: `:` then the text | Set a text |
| `c` | `i` 0xRRGGBB | Set a colour, alpha 255 |
| `v` | `s`: `:` then numbers separated by spaces | Set floats |
| `a` | `s` action names separated by commas, or `i` 0 for none | The node's actions |
| `x` | `i` 0 | Remove the node and everything under it |

- **The guard `:`.** Max reads a symbol that looks like a number as
  that number (a locator named `1` left the device as the integer 1,
  M8) and may drop an empty one. A text, and a list of floats, are
  therefore sent after one `:`, which the receiver removes. This holds
  both ways, in records and in commands. The bridge also takes a
  number where a text is meant, as its decimal text.
- A path's ancestors are declared by the bridge when the path is first
  named. The device never declares a node by itself.
- The bridge gives ids and keeps them while the device is welcomed.

| Address | Arguments | Meaning |
| --- | --- | --- |
| `/link/snapshot` | `i` generation, `i` slice number from 0, `i` 1 on the last slice else 0, then records | The whole tree, in slices. The bridge publishes it as one snapshot after the last slice |
| `/link/changes` | `i` generation, `i` step from 1 in each generation, `i` slice number from 0, `i` 1 on the last slice else 0, then records | One step, in slices, published as one changes frame once whole |
| `/link/again` | none, from the bridge | A slice was lost or a record could not be read: the device walks again, as a new generation. At most once a second |

- **Generation** counts the device's snapshots from 1. Changes of an
  older generation than the bridge's last complete snapshot are
  dropped; changes of a generation whose snapshot is incomplete wait
  for it.
- **Steps** are numbered from 1 in each generation. The bridge applies
  them in order, holding a later step until the ones before it are
  whole. A step that walks part of the tree again (§4) takes as long as
  that walk, and the device tells the changes it observes meanwhile as
  later steps.
- **A step lost.** The bridge asks `/link/again` when the step it awaits
  has had no slice for 1 s, when it is missing while a later one has
  been held for 1 s, or when more than 4,096 steps are held.
- **Slices** keep Live's interface responsive (Design §18.7): the
  device walks a little, sends a slice, and lets Live run. A message is
  kept under about 3 KB (§7.1).

### 7.4 Commands and interest

| Address | From | Arguments |
| --- | --- | --- |
| `/link/command` | bridge, to the device when it is there, else to the script | `i` number, `s` path, then for a set: `s` `set`, `s` tag and its value as in §7.3; for a call: `s` `call`, `s` action, then each argument as a tag and a value |
| `/link/result` | device, script | `i` number, `i` status, `i` reason, `s` `:` then the text (Protocol §12) |
| `/link/interest` | bridge, to the teller | `s` patterns, as the paths of subscriptions (Protocol §11), all clients' joined, and the bridge's own unless a client asks for all (`scenes/*/triggered`, `scenes/*/tempo`, `scenes/*/numerator`, `scenes/*/denominator`, for §6.2). None means nothing beyond the song |

- The bridge sends a command's result back to the hub as the source's
  result.
- The bridge sends `/link/interest` right after `/link/welcome`; the
  device starts its first walk when it arrives (or half a second after
  the welcome without it). A device's answer text is `done` when it is
  done.
- **Interest** (D15). The device observes the song (§3.1), `names` and
  `source` always. It observes the rest only where a pattern of
  `/link/interest` matches, narrowed by the user's part. The device
  publishes in its snapshot only what it observes. The bridge sends
  `/link/interest` again whenever the subscriptions to `live/state`
  change.

### 7.5 Time

| Address | From | Arguments |
| --- | --- | --- |
| `/link/time` | device | `i` playing (0 or 1), `f` beats, `f` tempo, `i` numerator, `i` denominator, `i` sample count |

- The device sends one per poll of `plugsync~`, several per signal
  vector, from Max's scheduler.
- The sample count is the host's (`plugsync~`'s eighth outlet). The
  bridge unwraps it when it overflows 32 bits.
- A beat sent as `f` has 24 bits of precision: 0.03 ms at 120 a minute
  at beat 1,000. The bridge accepts `d` for longer sessions.

### 7.6 Liveness

| Address | From | Arguments |
| --- | --- | --- |
| `/link/ping` | bridge | `i` number, twice a second |
| `/link/pong` | device | `i` the same number |

The bridge pings the device and the script each. One that has sent
nothing for 2 s is gone; the device's time pairs (§7.5) count, so a
device whose `js` is busy walking is not taken for gone. When both are
gone the feeds are removed (§2), and the bridge waits for a hello.
When the script goes and the device stays, the device tells the tree
(§7.7). A
device that has heard nothing from the bridge for 2 s says hello again,
every second, until one welcomes it. When the device's own timer comes
more than a second late, Live held its thread, and the bridge's pings
wait in the same queue: the device counts the silence again from then
(M9).

### 7.7 The device and the script together

A Remote Script reads and observes the tree at a small part of what
the Live API costs a device (Design §20.4, §21), but Live hands it
messages only at its display tick, about every 100 ms, and it has no
audio clock. The two share the work:

| | Device alone | Script alone | Both |
| --- | --- | --- | --- |
| The tree (§3, §4) | The device | The script | The script |
| Commands (§5) | The device | The script, at its tick | The device |
| `live/time` (§6) | The device | No segments | The device |
| `source/form` | `device` | `script` | `script` |

- **The bridge chooses.** When the script says hello while the device
  tells the tree, the bridge sends the device `/link/tree 0`, forgets
  the tree, and sends the script the interest. When the script goes,
  it sends the device `/link/tree 1` and the interest, and forgets the
  tree. Either way the new teller's snapshot replaces the tree in
  clients: they keep the old one until it comes.
- After the welcome the bridge sends the device `/link/tree` before
  any interest: 1 when the device tells the tree, 0 when the script
  does. A device told 0 walks nothing and observes nothing, and still
  answers commands. Its LiveAPI objects of an earlier walk stay until
  it is removed.
- What the end that does not tell sends of the tree is dropped.
- The script observes through Live's listeners, which are removed
  with what they observe: a part walked again leaves none behind.
- The script publishes a change from inside Live's notification, so a
  change reaches the hub without waiting for its tick. A track added
  or deleted is walked again in that notification, as one step (§4).
- **Installing the script**: its folder (`Link/Live/Script/
  SonosthesiaLink`) in the User Library's `Remote Scripts`, chosen as
  a control surface with no input and no output, in Live's
  preferences. Live reads it at its start.

## 8. Session fixtures

In [`Fixtures/session`](Fixtures/session). Each fixture is two files:

- **`<name>.session.json`**: a Live set as the device sees it, in
  Live's own terms. The keys follow §3, nested: `song`, `tracks`,
  `returns`, `master`, `scenes`, with each track's `clips` and
  `devices`.
- **`<name>.tree.json`**: the tree the source must publish for it.
  `nodes` is an array of `[path, type, value]` or
  `[path, type, value, actions]`, parents before children. `type` is
  one of the protocol's value types as the fixtures of the protocol
  name them (`nothing`, `bool`, `int`, `float`, `text`, `colour`,
  `floats`), with `value` `null` for nothing. A clip's `notes` in a
  session file are `[pitch, start, duration, velocity, muted]`
  arrays, in any order.

The mock, the bridge fed the device's messages, and the device's own
code run on a fake Live, all given the same session, must publish
that tree (plan §5.11). The fixtures are written by hand.

- Floats are compared to within 1e-6: Live's values pass through
  32-bit floats.
- A clip's `notes`: `small`'s clip is stopped (the node holds
  nothing); `group`'s triggered chord is written out of order, so the
  sorting is checked, and its playing pad holds one note.
- `playing` and `triggered` are on every slot, as the mock has them.
  `playing_slot` and `fired_slot` in the session give them.

| Fixture | Holds |
| --- | --- |
| `empty` | Live's default set emptied: no tracks, one scene, the master, no returns |
| `small` | Two tracks (MIDI with a clip and Operator, audio with none), two scenes (the second with a tempo and a signature of its own), one return, a locator |
| `group` | A group track holding two tracks, one triggered clip, the Arrangement's loop on |

## 9. Open points

1. **The form of a clip's notes** (`notes`). Settled at M13
   (2026-12-19): five numbers a note, while the clip plays or is
   triggered (§3.3).
2. **Devices inside racks**, and a rack's macros, are not published in
   0.1.
3. **The cost of D14** for a track added at the start of a large set
   (§4): measured at M9 (Design §20.4). The step is cheap to describe
   but walks every later track again; on 64 × 32 that is a minute for
   the device. The script was the owner's answer (§7.7; Design §21).
4. **The threshold of corrections** in `live/time` (§6.1). Settled at
   M12 (2026-12-19): 0.1 ms, with the first pair of each burst (§6.4).
5. **The offset to the audio heard** (§6.3), once a loopback is at
   hand.
6. **Meters** are not published: in Live 11.3 their values were seen
   constant while playing (Design §18.7).
7. **The audio buffer.** The device asks Max's `adstatus` for it and
   for the sample rate; in Live 11.3.22 neither answered (M8), and
   `source/buffer` and `source/output_offset` hold nothing. Settled at
   M12 (2026-12-19): the bridge reads the buffer and the rate from the
   time pairs and fills both nodes (§3.8, §6.4).
8. **Scenes and returns** changed are sent as a new snapshot (§4);
   built as steps if the cost of a whole walk is found too high.
9. **Where a playing clip started.** The plan (§5.9) named it with the
   notes. A client that sees the trigger has the beat in `start_beat`;
   one that joins later does not. Keeping `start_beat` while the clip
   plays would give it, but what Live does to a playing clip's place
   when the song's position jumps is not measured. Left for a later
   version.