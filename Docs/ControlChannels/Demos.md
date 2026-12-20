# Control Channels - Demos

The demo scenes of Control Channels: where each one is, how to build
and run it, what it shows, what it needs and how it was last checked.

**Status on 2026-12-20: the five scenes of Phase 1 (§5), the seven of
Phase 2 (§6), the seven of Phase 3 (§7), the two of Phase 6 (§8,
finished on 2026-12-19) and the one of Phase 7 (§9, finished on
2026-12-20) exist and pass their tests**, but for Phase 3's `5 Deform`,
whose Play Mode test fails on the Mac on procgeo's Metal shader
warnings, as before Phase 6 ([Backlog](Backlog.md) §8). §3 says how to set up an operation, and §4 how to read a
channel in a signal graph through the bridge. The Phase 1 scenes,
Phase 2's scenes 1 to 4 and Phase 3's scenes 1 to 3, 6 and 7 use the
channels packages alone, and a test checks it; Phase 2's scenes 5 to 7
and Phase 3's scenes 4 and 5 need the bridge to Control Signals.

## Contents

1. [Where the scenes are](#1-where-the-scenes-are)
2. [How to write and read a channel](#2-how-to-write-and-read-a-channel)
3. [How to set up an operation](#3-how-to-set-up-an-operation)
4. [How to read a channel in a signal graph](#4-how-to-read-a-channel-in-a-signal-graph)
5. [The scenes of Phase 1](#5-the-scenes-of-phase-1)
6. [The scenes of Phase 2](#6-the-scenes-of-phase-2)
7. [The scenes of Phase 3](#7-the-scenes-of-phase-3)
8. [The scenes of Phase 6](#8-the-scenes-of-phase-6)
9. [The scene of Phase 7](#9-the-scene-of-phase-7)
10. [The tests](#10-the-tests)

## 1. Where the scenes are

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/ControlChannels/PhaseN`, generated, with the materials and prefabs their builder writes (`Materials/`, `Prefabs/`) |
| Builders | `Unity/Assets/Editor/ControlChannels` (`Sonosthesia.ControlChannels.Editor`: `ControlChannelsDemoUtility`, whose `SceneRoot` names the folder, `ControlChannelsPhase1Builder`, `ControlChannelsPhase2Builder`, `ControlChannelsPhase3Builder`, `ControlChannelsPhase6Builder` and `ControlChannelsPhase7Builder`), and `Unity/Assets/Editor/ControlChannelsBridge` (`ControlChannelsBridgeBuilder` and `ControlChannelsPhase3BridgeBuilder`, the scenes that use the bridge; no assembly definition, see §6), under the menu **Sonosthesia > Control Channels > Phase N** |
| Scripts that only a scene uses | `Unity/Assets/Scenes/ControlChannels/Demos` (`Sonosthesia.ControlChannels.Demos`), and `Demos/R3` (`Sonosthesia.ControlChannels.Demos.R3`, compiled only with R3: the rule of Phase 3's scene 7) |
| Scene tests | `Unity/Assets/Tests/ControlChannels/EditMode` (`Sonosthesia.ControlChannels.SceneTests`) and `PlayMode` (`Sonosthesia.ControlChannels.PlayModeTests`) |

Change a builder, not a scene: each phase's **Create All** writes its scenes
again, with their materials and prefabs (the assets keep their GUIDs).
A builder leaves its last scene open; open another before running the
Edit Mode scene tests, which ignore a scene that is open in the Editor.

Each phase plan describes the scenes it adds:
[Phase 1](Done/Phase1-ChannelCore.md) §5.9 (five, with channels alone),
[Phase 2](Done/Phase2-OperationsAndSignalsBridge.md) §5.10 (seven: four
with channels alone, three through the bridge to Control Signals) and
[Phase 3](Done/Phase3-InteractionAndR3.md) §5.6 (seven: five with channels
alone, two through the bridge) and
[Phase 6](Done/Phase6-ContactDetail.md) §5.5 (two, with channels alone) and
[Phase 7](Done/Phase7-PitchedContacts.md) §5.6 (one, with channels alone).
The milestone that builds a scene adds it here, and says for each
whether it needs the bridge.

## 2. How to write and read a channel

A channel is declared on a hub (`ControlChannelHub`): a row with a
name, a schema and, if needed, fields added as text. A source writes it
through a `ChannelWriter`; a consumer reads it through a `StreamView`,
either on a pooled object (`StreamPool` and `IStreamHandler`) or in
code (`IChannelListener`). [Design](Design.md) §7, §8 and §11 say
more. The two examples below are in the Demos assembly
(`ExamplePulseWriter.cs`, `ExampleLevelHandler.cs`) and a scene test
runs them together (`TheTenLineExamplesWork`).

**A source.** The hub declares the channel: name `pulses`, schema
`empty`, added fields `level`. The script begins a stream every
second, ends it half a second later, and raises its `level` meanwhile:

```csharp
public sealed class ExamplePulseWriter : MonoBehaviour
{
    [SerializeField] private string channelName = "pulses";
    private readonly ChannelBinding _binding = new();
    private ChannelWriter _writer;
    private ChannelFieldHandle _level;
    private StreamId _pulse;
    private double _begin = double.NegativeInfinity;

    private void Update()
    {
        if (_binding.Refresh(this, channelName) && _binding.Channel != null)
        {
            _writer = _binding.Channel.CreateWriter(this);
            _level = _binding.Channel.Schema.GetHandle("level");
        }
        if (!_writer.IsValid) return;
        double now = _writer.Channel.Now;
        if (now - _begin >= 1.0) { _pulse = _writer.Begin(); _begin = now; }
        if (now - _begin >= 0.5) _writer.End(_pulse);
        else _writer.Set(_pulse, _level, (float)(now - _begin) * 2f);
    }

    private void OnDisable() => _writer.EndAll();
}
```

The file itself calls the body `Tick` from `Update`, so that the test
can call it. An `End` on a stream that already ended does nothing.

**A consumer.** On the prefab of a `StreamPool` that names `pulses`:
it stands its object on its strand's place in a row, raised by the
stream's `level`, and lowers it over the tail:

```csharp
public sealed class ExampleLevelHandler : MonoBehaviour, IStreamHandler
{
    private ChannelFieldHandle _level;

    public void OnStreamBegin(in StreamView stream)
    {
        _level = stream.Channel.Schema.GetHandle("level");
        OnStreamUpdate(stream);
    }

    public void OnStreamUpdate(in StreamView stream) =>
        transform.localPosition = new Vector3(stream.Strand, stream.GetFloat(_level) * (1f - stream.TailProgress), 0f);

    public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }
    public void OnStreamFree() { }
}
```

The handlers of the scenes (`StreamPlacement`, `StreamGlow`,
`StreamScale`, `StreamLine`, `StreamBurst`) are the same shape, a page
each, with their settings in the Inspector.

## 3. How to set up an operation

An operation (Phase 2; [Design](Design.md) §9) derives a channel from
others: it reads its input channels, writes its output channels, and
keeps one output stream per input stream, with the input's times and
identity. It is a component; no code is needed. The steps, for a pad
whose touches light a row of lamps with a held envelope:

1. **Declare the channels on the hub.** Besides the input (`pad`,
   schema `pointer`), add a row per channel the operations write, each
   with the fields it needs as *Added Fields*: `keys` (schema `empty`,
   fields `pitch:fixed, bright`), and `lit` (schema `empty`, fields
   `pitch:fixed, bright, level`, a tail of 0 s: the envelope lengthens
   it). A derived channel is an ordinary row: its own maximum and *When
   Full* make a limit (a maximum of 4 and *Steal Oldest* is the 1.x
   *Max Concurrent* with *Switch*).
2. **Add a *Channel Map*** (*Add Component > Sonosthesia > Channels*)
   on an object under the hub. *Input* `pad`, *Output* `keys`, and two
   assignments: `pitch` from the field `position.x`, *From* 0 to 1, *To*
   48 to 72, *Step* 1 (a semitone per step; `pitch` is fixed, so a
   touch keeps its note while the finger moves); `bright` from
   `position.y`, *When* *Always*. A field with no assignment copies the
   input field of the same name and type.
3. **Add a *Channel Envelope***: *Input* `keys`, *Output* `lit`, *Mode*
   *Hold*, attack 0.02, decay 0.2, sustain 0.6, release 0.8, *Field*
   `level`. `pitch` and `bright` are copied. The envelope keeps each
   stream of `lit` alive until its release is over.
4. **Add a *Stream Pool*** that names `lit`, with a lamp prefab whose
   handlers read `pitch` (its place) and `level` (its light), as the
   scenes of §5 do.
5. **Press Play** and touch the pad. The hub's Inspector shows the
   order of the step (`pad, Map 'Map', keys, Envelope 'Envelope', lit`, each
   operation by its type and its object's name),
   who writes each channel, and every channel's live table; each
   operation's Inspector shows its problems, the hub it runs on and the
   streams it follows.

Scene `1 Map` (§6.1) is this set-up made by its builder, with a step
across twelve sockets in place of a pitch and a colour from a gradient.

What goes wrong is reported, not thrown, on the operation and on the
hub: a channel name that does not resolve, a field that the output row
lacks (add it with *Added Fields*), a field of the wrong type or mode,
two operations writing one channel (the second does not run), a source
writing a channel that an operation writes, a cycle (broken at one
operation, which reads the last frame).

The operations: *Map* (fields from fields, built-in values or
constants, through a range, curve, step or gradient), *Envelope*
(*Hold* or *Pulse*), *Smooth* (One Euro or a time constant), *Admit*
(a range, every n-th, a seeded probability), *Merge* (several inputs on
one output, with the origin as an id) and *Split* (in turn, at random,
or by ranges of a field). [Design](Design.md) §9.2 says what each does.

## 4. How to read a channel in a signal graph

The bridge (`com.sonosthesia.channels.signals`, Phase 2;
[Design](Design.md) §12) gives a channel to a Control Signals graph.
Nothing in either library changes: the graph asks for inputs by name,
and a component beside the target answers them from the channel. The
steps, for a pad whose touches brighten one light:

1. **Declare the channel on a hub** as usual: `pads`, schema `empty`,
   added fields `level`. The hub must be on the target's object or
   above it (or be the scene's default hub).
2. **On the object of the light**, add a *Control Signal Target* with
   a graph, and *Channel Signals* (*Add Component > Sonosthesia >
   Channels > Channel Signals*). It has no setting: it reads the
   channels the graph asks for.
3. **In the graph**, add *Channels > Channel Summary*:
   - set *Channel* to `pads`, *Fields* to `level` (the row's added
     fields, written the same way) and *Reduce* to *Max*;
   - wire `level` through the operations you need to an output, and
     route the output to the light's intensity slot;
   - `Count` is the number of live streams, and `Begun` and `Ended`
     are events at each begin and end (wire `Begun` to a *Decay* for a
     flash).

   Only connected ports are read.
4. **Press Play.** The target's Inspector lists what does not resolve:
   - a channel that is not found, with the names within reach;
   - a field the row lacks, with its fields;
   - a rule that does not fit a type, such as the maximum of a
     rotation (use *Latest*).

For a small fixed set, such as eight pads each with its own lamp, use
*Channel Strands* instead. With *Strands* 8, each wire carries eight
lanes, and lane k is what is on strand k. Its outputs are named with
`{i}` and routed with a route group, as in the Control Signals lane
scenes. Give the channel at least eight strands (*Initial* 8). It has
three limits, stated on the node:
- a stream on a strand beyond K is not seen, and that is reported;
- state carries from one stream to the next on a strand;
- every lane runs.

For one graph per stream, use *Stream Signals*:
- on the prefab of a *Stream Pool*, put a *Control Signal Target*
  with the shared graph and *Stream Signals*, with its *Schema* and
  *Fields* set as the channel's row;
- in the graph, add *Channels > Stream* with the same *Schema* and
  *Fields*.

Each pooled object then runs the graph for the stream it holds, from
a fresh state at each begin. A pool with *Deactivate When Free*
(the default) makes free objects cost nothing, and each begin costs a
target rebuild: 1.4 KB for a small target, about 2 KB for the orbs of
§6.6 (three routes, two slots). Untick it to allocate nothing, at the
cost of every object evaluating every frame ([Design](Design.md)
§12.3).

In a graph made in code, name the inputs with `ChannelRequestNames`:

```csharp
ControlGraphBuilder builder = new();
int level = builder.AddInput(ChannelRequestNames.Reduced("pads", "level", ChannelReduce.Max),
    ControlSignalKind.Continuous, ControlValueType.Float, ControlCombine.Last);
int begun = builder.AddInput(ChannelRequestNames.Begun("pads"), ControlSignalKind.Event, ControlValueType.Float);
```

In Edit Mode no hub steps, so the inputs are unavailable. The names
still resolve and the problems show. Values come in Play Mode, or from
a hub on a *Manual* clock that a test steps.

## 5. The scenes of Phase 1

All five are in `Unity/Assets/Scenes/ControlChannels/Phase1` and are
written by **Sonosthesia > Control Channels > Phase 1 > Create All**,
or one at a time by the menu item of the same name. Open one and press
Play. Each has a hub marked *Scene default* (`Channels`), whose
Inspector shows the live table, and a text in the corner of the Game
view (`ChannelStatusOverlay`) with the channel's numbers.

**Last checked: 2026-12-16**, Unity 6000.7.0f1, windowed Editor, at
the working tree of Phase 1 (on `e446ece`, uncommitted): every scene
passes its Edit Mode scene test, plays ten seconds in Play Mode with
no warning or error and no problem on any component, and its
scripts allocate 0 bytes over 1000 frames. A capture of each was
opened and looked at (described below). The owner has not yet seen
them (§5.6).

**Checked again on 2026-12-16** in Phase 2 (M10), after the scenes
were written again by their builder: the same tests pass. The
rebuild changed one thing that is seen: the lamps', markers' and
flashes' materials now keep their emission. URP checks a material
each time it loads it and keeps its emission keyword only when the
material's lighting flags include *Realtime Direct Emission*; the
builder set the indirect flag alone, so the keyword went at the next
load and `StreamGlow` lit them through their base colour only. The
builder now sets both flags, and the emission the builders give
`StreamGlow` came down from 4 to 1 (5 to 1.5 for the flash) so that a
lit lamp keeps its colour instead of turning white. The scenes were
played and captured again after that change; the captures still show
what is described below, with brighter lamps.

**Checked again on 2026-12-17** in Phase 3 (M9), after Phase 3
changed the pointer and collision sources (their `source` and `actor`
fields are endpoint identifiers now) and wrote scene 3 again: every
scene passes its Edit Mode scene test and plays ten seconds in Play
Mode with no warning or error.

### 5.1 `1 Sequencer Lamps`

- **Shows.** A sequencer (`ChannelSequencer`) plays a loop of 4 s of
  ten overlapping streams on the channel `notes` (schema `empty`,
  fields `pitch:fixed, level`, tail 0.5 s). A stream pool gives each a
  lamp, placed along a rail by its `pitch` (48 to 72, labelled), lit
  by its `level` while it lives and faded over its tail.
- **Needs.** Nothing but the channels core.
- **Checked by.** `SequencerLamps_ALampPerStreamAtItsPitch_ExactTimes_NoneLitAfterTheLastTail`:
  a lamp per strand in use at the place its pitch says, lit while
  live; every begin and end at its authored time (to 10⁻⁶ s, not the
  frame's); no lamp left after the last tail. Capture: the rail and
  its labels, one lamp lit orange at 55 and one fading dark at 67.

### 5.2 `2 Pointer Pad`

- **Shows.** A pad seen from above at an angle. Each pointer on it is a
  stream of the channel `pointer` (schema `pointer`, tail 0.3 s): a
  pooled marker at `world`, larger when it moves fast (`speed`),
  brighter with more `pressure`, and a line from where it touched
  (`startWorld`) to where it is. When no one has touched for 2 s,
  three scripted fingers play (a circle, a line and a zig-zag, a loop
  of 4.4 s); a press takes over at once.
- **Try.** With a mouse, press and drag on the pad: a marker follows,
  its line starting where you pressed; leaving the pad ends the stream.
  On a touch screen, several fingers at once, each with its own marker.
- **Needs.** The Input System (`com.unity.inputsystem`, in the
  project) for the live provider; the scripted fingers need nothing.
- **Checked by.** `PointerPad_ThreeScriptedFingers_ThreeMarkers_LinesStartAtTheFixedField`:
  three streams and three markers at 1.5 s, each marker at its
  finger, each line starting at `startWorld`, which is where the finger
  first touched. Capture: three cyan markers with their lines, each of
  its own brightness.

### 5.3 `3 Collisions`

- **Shows.** Twelve balls fall one by one on a floor, bounce and come
  to rest, then are dropped again after a pause. Each contact of a
  ball with the floor is a stream of the channel `collision` (schema
  `collision`, tail 0.4 s, minimum impulse 1 N·s, at most 2 s): a
  burst of sparks at `point`, and a flash scaled by `impulse` that
  shrinks over the tail.
- **Needs.** Unity's physics.
- **Checked by.** The Play Mode test
  `Collisions_BurstsEqualCollisions_AndNoStreamLiveAfterTheBallsRest`
  (the balls dropped once): 41 collisions, 41 bursts, every ball hit
  the floor, no stream live once every body sleeps and the maximum
  length and the tail have run out. The Edit Mode test checks the
  scene's set-up. Capture: the balls on the floor, one in the air, a
  small flash fading near a group of balls.

### 5.4 `4 Limits And Growth`

- **Shows.** One sequence, played by four sequencers on four channels
  (fields `lane:fixed, level`, tail 0.2 s): wave A, 6 streams within
  50 ms at 0.5 s, each 1 s long; wave B, 40 streams within 400 ms at
  3 s, each 1.5 s long; a loop of 6 s. Three channels have a maximum of
  4 strands, one per policy: *Refuse*, *Steal Oldest*, *Steal Lowest*
  by `level`. The fourth starts at 4 strands and may grow to 64. Each
  channel has a row of lamps, one per strand, and its capacity and
  counters are in the text.
- **Needs.** Nothing but the channels core.
- **Checked by.** `LimitsAndGrowth_CountersMatchTheValuesWorkedOutByHand`
  over one loop at 60 frames per second: after wave A, *Refuse* holds
  lanes 0 to 3, *Steal Oldest* lanes 2 to 5, *Steal Lowest* lanes 0,
  2, 4 and 5 (the four highest levels), and the fourth has grown to 8;
  at the end, *Refuse* begun 8 and refused 38, each *Steal* begun 46
  and stolen 38, the fourth begun 46, refused nothing and grew to 64
  with a peak of 40; nothing dropped, no tail cut. Ten seconds of Play
  Mode gave twice these numbers (two loops), nothing dropped. The
  bursts are spread over several frames on purpose: more begins in one
  frame than a channel's maximum are dropped before the policy sees
  them ([Design](Design.md) §5.5). Capture: four labelled rows, the
  three limited rows with four lamps at their levels, the grown row
  with forty small lamps.

### 5.5 `5 Listener`

- **Shows.** A consumer written in code against `IChannelListener`
  (`StreamTrails`): a sequencer plays eight streams in a loop of 3 s
  on the channel `sparks` (fields `angle:fixed, radius:fixed,
  hue:fixed`, tail 1 s). Each stream draws a trail that turns around
  the centre and widens with its age, in its hue, and fades over the
  tail.
- **Needs.** Nothing but the channels core.
- **Checked by.** `Listener_OneTrailPerBegin_NoneLeftAfterTheTails`: a
  trail per strand in use, one per begin, trails that grow, none left
  after the tails, lines reused. Capture: five coloured arcs around the
  centre, the older ones fading.

### 5.6 What the owner checks

Listed in [Backlog](Backlog.md) §1: `2 Pointer Pad` with a mouse, then
on a touch screen with several fingers (does each finger keep its
marker; do the lines start where the finger did); `3 Collisions` (do
the bursts match what is seen); `4 Limits And Growth` (are the three
policies and their names the ones wanted; is growth the behaviour
wanted).

## 6. The scenes of Phase 2

All seven are in `Unity/Assets/Scenes/ControlChannels/Phase2`, with
the graphs of scenes 5 to 7 in `Graphs/`. **Sonosthesia > Control
Channels > Phase 2 > Create All** writes them all, or one at a time
by the menu item of the same name. Two builders write them:
- `ControlChannelsPhase2Builder` (`Unity/Assets/Editor/ControlChannels`)
  writes scenes 1 to 4 and holds every scene's names and numbers, which
  the tests read;
- `ControlChannelsBridgeBuilder` (`Unity/Assets/Editor/ControlChannelsBridge`)
  writes scenes 5 to 7. It builds their signal graphs from code with
  the Control Signals builders' helpers, which it calls and does not
  change. It has no assembly definition so that it can call them.

**Scenes 1 to 4 use the channels packages alone**, and a test checks
that they hold no Control Signals component. **Scenes 5 to 7 need the
bridge** (`com.sonosthesia.channels.signals`) and the Control Signals
packages. Each has a hub marked *Scene default* (`Channels`), with the
operations on objects under it, and the status text in the corner of
the Game view.

**Last checked: 2026-12-16**, Unity 6000.7.0f1, windowed Editor, at
the working tree of Phase 2 (on `d4b75c3`, uncommitted). Every scene:
- passes its Edit Mode scene test;
- has no problem on its hub, operations, pools, sources or targets
  after a second, other than the one scene 7 shows on purpose;
- plays ten seconds in Play Mode with no warning or error;
- allocates 0 bytes over 1000 frames of its scripts, except scene 6
  (each begin rebuilds a target, below).

The bridge scenes' graphs pass the layout check of the Control
Signals graphs. A capture of each scene was opened and looked at
(described below). The owner has not yet seen them (§6.8).

**Checked again on 2026-12-17** in Phase 3 (M9), with the Phase 3
packages installed (R3, the XR packages): every scene passes its Edit
Mode scene tests and plays ten seconds in Play Mode with no warning or
error other than scene 7's.

### 6.1 `1 Map`

- **Shows.** A pad (schema `pointer`, channel `pad`) and a *Channel
  Map* that turns each touch into a stream of `keys` (fields
  `pointer:id:fixed, step:fixed, bright, color:color`, tail 0.6 s):
  - `step`: where the touch began across the pad, as one of twelve
    steps (`position.x` from 0..1 to 0..11, rounded to 1). It is fixed,
    so it holds while the finger moves;
  - `bright`: the finger's height on the pad (`position.y` from
    0.1..0.9 to 0.15..1), every frame;
  - `color`: a gradient from red to blue across the pad, taken at the
    begin;
  - `pointer`: no assignment, so it is copied from the pad by name.

  A *Channel Envelope* (*Hold*: attack 0.02 s, decay 0.2 s to 0.6,
  release 0.8 s) derives `lit` from `keys`: the key held for as long
  as the finger stays, released after it lifts; the other fields are
  copied by name. A lamp per `lit` stream stands at its step in a row
  of twelve sockets behind the pad, lit by the envelope times
  `bright`, in its colour (`StreamGlow` with a second, scaling
  field). A small white ball shows the finger itself. Two scripted
  fingers play when no one touches (a loop of 4.5 s). It is made with
  hub rows and two operation components, and no code of its own: §3
  gives the same steps by hand.
- **Try.** With a mouse, press and drag up and down: the lamp stays at
  the step where you pressed and brightens as you go up. Drag across:
  it still stays. Let go: it fades over 0.8 s.
- **Needs.** The channels core and the interaction package (the Input
  System for the live provider).
- **Checked by.** `Map_TheFixedStepHoldsWhileTheFingerMoves_BrightnessFollowsIt_TheEnvelopeHolds`
  (4 s at 60 frames per second):
  - every key's step and colour are those of its finger at the begin,
    and hold every frame;
  - its brightness follows the finger every frame;
  - every `lit` level equals the *Hold* envelope worked out from the
    touch's own begin and end, while held and while released;
  - each lamp stays at its step, and shows the envelope times the
    brightness;
  - a finger moved further than one step while its key held.

  Capture at 2.2 s, two keys lit in the row of twelve sockets, held at the envelope’s sustain: an orange one at step 2 and a teal one at step 9, each in the colour of where its finger began, and the two white finger balls on the pad; the second has moved well to the left of step 9 while its key stays there.

### 6.2 `2 Envelopes`

- **Shows.** A sequencer plays five notes (`pitch:fixed,
  velocity:fixed`) in a loop of 4 s, one of them shorter than the
  attack and decay. Two *Channel Envelope* operations derive two
  channels from it:
  - `hold`: *Hold*, attack 0.08 s, decay 0.25 s to 0.55, release
    0.9 s after the end;
  - `pulse`: *Pulse*, attack 0.02 s and decay 0.7 s, whatever the
    note's length.

  Both are scaled by `velocity`. Two rows of lamps, one per channel,
  placed by pitch and lit by `level`. The level itself falls over the
  tail, so the lamps do not fade a second time (`StreamGlow` with its
  fade off).
- **Needs.** Nothing but the channels core.
- **Checked by.** `Envelopes_LevelsMatchTheEnvelopeWorkedOutByHand`, at
  60 and at 24 frames per second:
  - every stream's level, at every frame, equals the envelope worked
    out by hand from the note's exact begin and end, to 10⁻⁴;
  - each lamp shows its level;
  - every stream is freed after its release.

  Capture at 1.6 s, the hold row with three lamps: 67 lit orange (held), 60 dim in its release and 64 nearly dark at the end of its own; the pulse row with one blue lamp at 67, the other pulses already over.

### 6.3 `3 Smooth`

- **Shows.** A shaking finger on a pad (`raw`, schema `pointer`), and
  the same streams through *Channel Smooth* (`smooth`, One Euro,
  minimum cutoff 0.8 Hz, β 0.4, on `world` and `position`): a small
  red ball at the raw place, a larger blue one at the smoothed place.
  Two strokes in turn, the second 0.2 s after the first ends, on the
  same strand and far from where the first ended.
- **Needs.** The channels core and the interaction package.
- **Checked by.** `Smooth_TheFirstFrameOfAStreamIsItsOwnValue_AndTheJitterIsLess`:
  - the first frame of each smoothed stream is its own raw value, so
    the second stroke starts at its own place, not from where the
    first ended;
  - both strokes are on one strand;
  - the jitter (the mean second difference of the place) is less than
    half the raw jitter.

  Capture at 1.2 s, the larger cyan ball over the small red one in the middle of the first stroke: the smoothed place close behind the raw one, the jitter not visible at this size (the test measures it).

### 6.4 `4 Merge Split Limit`

- **Shows.** Two sequencers (`left`, `right`), merged into `all` with
  an `origin` id, split by pitch at 59.5 into `low` and `high-all`;
  `low` has two strands at most (*Steal Oldest*), and *Channel Admit*
  lets every second stream of `high-all` into `high`. Three rows of
  lamps: `all` (small), `low` and `high`. The hub's Inspector shows
  the order (`left`, `right`, Merge, `all`, Split, `low`, `high-all`,
  Admit, `high`) and every channel's counters.
- **Needs.** Nothing but the channels core.
- **Checked by.** `MergeSplitLimit_StreamsAndCountersMatchTheValuesWorkedOutByHand`
  over one loop of 4 s:
  - `all` has the nine notes, from two origins;
  - `low` has 48, 52, 55, 50, and the third (55) takes the strand of
    the oldest (48): begun 4, stolen 1;
  - `high-all` has 62, 71, 64, 74, 67 in order of begin, and `high`
    has 71 and 74;
  - nothing dropped, every stream freed.

  Capture at 0.9 s, three small lamps in the `all` row (48, 52 and 55; 62 has ended), two orange lamps in `low` (52 and 55: 55 took the strand of 48), and none in `high` (62, the first stream of `high-all`, was not admitted).

### 6.5 `5 Summary Graph`

- **Shows.** The bridge's first form (*Channel Signals* with *Channel
  Summary*). A pad with three scripted fingers (a slow one for 4 s, a
  fast zigzag from 1 s to 3 s, a third from 2 s to 3.5 s; a loop of
  5 s). One signal graph reads the channel as a whole:
  - `Count` sets the room light's intensity (0 to 3 fingers to 0.2 to
    3 times its rest);
  - the fastest finger's `speed` (*Reduce* *Max*) sets its hue, from
    blue at rest to red at 4 pad widths a second;
  - a text shows both;
  - `Begun` fires a burst of sparks at each touch, its size the
    touch's `pressure`.
- **Needs.** The bridge, Control Signals and its slots package (light,
  text, particles), TextMesh Pro, the interaction package.
- **Checked by.** `SummaryGraph_OutputsMatchTheValuesWorkedOutByHand`
  at 2.5 s:
  - three fingers, three begins;
  - `count` 3 and the intensity output 3, the top of its range;
  - the speed output is the fastest finger's speed;
  - the colour is the hue worked out from it;
  - the light's intensity is its rest times the output.

  Capture at 2.5 s, the text "3 touching    fastest 0.94 pad widths/s", the pad lit teal by the room light at the top of its intensity, and sparks from the three bursts.

### 6.6 `6 Stream Graphs`

- **Shows.** The bridge's third form (*Stream Signals* with the node
  *Stream*): each pooled orb has a *Control Signal Target* and *Stream
  Signals*, and all share one graph:
  - *Begin* (payload `level`) triggers an envelope (attack 0.04 s,
    decay 0.35 s to 0.4, held 0.8 s, release 0.9 s);
  - `hue` makes a colour;
  - the colour times the envelope goes to the orb's emission (a
    material slot), the envelope to its light's intensity, the colour
    to its light's colour.

  A sequencer plays 4 streams for 4 s, then 40 within 0.8 s on a grid
  of 8 by 5 (a loop of 8 s).
- **Needs.** The bridge, Control Signals and its slots package
  (material, light).
- **Checked by.**
  - `StreamGraphs_FortyObjects_EachWithItsOwnStreamsValues`: 4 streams
    at 2 s; 40 at 5 s, with 40 orbs active, each at its stream's
    place; each target's colour is its own stream's hue (40 hues); its
    envelope is running; no problem.
  - The Play Mode test `StreamGraphs_NoTargetEvaluatesOnAFreeObject`:
    over 9 s, no target on a free object evaluated (thousands of
    free-object frames), and each one in use evaluated at most once a
    frame. This answers the question that the spike K3 left open: the
    pool deactivates free objects, and an inactive target does not
    evaluate.
- **Allocation.** Each begin costs the target's rebuild in Control
  Signals when the pool activates the orb: 1928 and 2304 bytes per
  begin in two runs of 1000 frames (88 begins each); nothing else.
  Untick *Deactivate When Free* on the pool to allocate nothing, at
  the cost of 40 targets evaluating every frame
  ([Design](Design.md) §12.3).

  Capture at 4.9 s, the forty orbs of wave B on the grid, each glowing in its own hue with its light's coloured pool on the wall behind it.

### 6.7 `7 Strand Lanes`

- **Shows.** The bridge's second form (*Channel Signals* with *Channel
  Strands*): the first eight strands of `notes` (16 at most, tail
  0.3 s) as eight lanes of one graph. Each lane's glow is the strand's
  `gate` times `level`, in a hue from its `pitch`, routed by a route
  group to the emission of one of eight fixed lamps. A sequencer
  begins nine streams 0.25 s apart, each 3 s long, so from 2 s to 3 s
  nine are live. The ninth is on strand 8, which the graph does not
  read: it is not shown, and the target says so (a warning in the
  Console, once, and the target's problem list).
- **Needs.** The bridge, Control Signals and its slots package
  (material).
- **Checked by.** `StrandLanes_LampKFollowsStrandK_AndTheNinthIsReported`:
  - at 1.5 s, six streams and no problem;
  - at 2.5 s, nine streams in order of begin on strands 0 to 8;
  - for each lane k, the output equals the hue from strand k's pitch
    times its level, and lamp k's emission is that output times the
    slot's gain;
  - the target's problem list names the channel.

  Capture at 2.6 s, all eight lamps lit, red at strand 0 through yellow, green and cyan to violet at strand 7 (hue from pitch 48 to 69); the ninth stream is not shown, and the text above says why.

### 6.8 What the owner checks

Listed in [Backlog](Backlog.md) §1:
- `1 Map` and `2 Envelopes` with a mouse or a touch screen: does the
  held envelope feel right; is the fixed step what was wanted;
- `6 Stream Graphs` against `7 Strand Lanes`: is a graph per stream
  the right main road, and is the lanes form worth keeping.

## 7. The scenes of Phase 3

All seven are in `Unity/Assets/Scenes/ControlChannels/Phase3`, with
the graphs of scenes 4 and 5 in `Graphs/`. **Sonosthesia > Control
Channels > Phase 3 > Create All** writes them all, or one at a time by
the menu item of the same name. Two builders write them:
- `ControlChannelsPhase3Builder` (`Unity/Assets/Editor/ControlChannels`)
  writes scenes 1 to 3, 6 and 7 and holds every scene's names and
  numbers, which the tests read;
- `ControlChannelsPhase3BridgeBuilder`
  (`Unity/Assets/Editor/ControlChannelsBridge`) writes scenes 4 and 5,
  whose signal graphs it builds with the Control Signals builders'
  helpers, as `ControlChannelsBridgeBuilder` does.

**Scenes 1 to 3, 6 and 7 use the channels packages alone** (scene 6
the XR package, scene 7 the R3 adapter), and a test checks that they
hold no component of another Sonosthesia package. **Scenes 4 and 5
need the bridge**, and scene 5 procedural geometry and its bridge
(`com.sonosthesia.procgeo.signals`) too. **Scene 7 needs R3**: its
rule is in `Unity/Assets/Scenes/ControlChannels/Demos/R3`
(`Sonosthesia.ControlChannels.Demos.R3`, compiled only when
`com.cysharp.r3` is present), and without R3 the builder skips it.

The scenes are at the scale of a hand: pads of 50 to 60 cm, actors of
8 cm, the camera 1.5 m away. A touch source is a box with *Touch
Source* (its endpoint added with it); an actor is a sphere with *Touch
Actor*, moved by `TouchMover` (a Lissajous figure about a centre,
turning about its up axis if asked) or `TapPattern` (taps at given
times in a loop). Both are functions of the time, so a test puts them
where they are at any time. A marker per stream (`TouchMarker`, in
`Demos`) stands at the stream's `position` in its pad's frame, found
through the endpoint registry from `source`, lifted by `distance` on a
stem; `StreamScale` sizes it by `speed`.

**Last checked: 2026-12-17**, Unity 6000.7.0f1, windowed Editor, at
the working tree of Phase 3 (on `15b074a`, uncommitted). Every scene:
- passes its Edit Mode scene tests;
- has no problem on its hub, sources, pools, operations or targets
  after ten seconds;
- plays ten seconds in Play Mode with no warning or error;
- allocates nothing in its scripts over 1000 frames, except scenes 5
  and 7, which allocate at each begin and nothing per frame (below).
  The test counts the frames that allocate. The Editor allocates
  about 3.5 KB/s on its own threads, so 2 or 3 frames of 1000 show
  some bytes; a cost per begin would show in every frame that begins.
  [Design](Design.md) §20.18 has the figures.

The graphs of scenes 4 and 5 pass the layout check. A capture of each
scene was opened and looked at (described below). The owner has not
yet seen them (§7.8).

### 7.1 `1 Touch Pads`

- **Shows.** Three pads (channel `touch`, schema `touch`, tail 0.3 s)
  and four scripted actors crossing them, one of them turning (90° a
  second). A fifth actor follows the mouse while a button is pressed
  (`PointerTouchFollower`, through the Input System's pointer
  provider), and is parked below the floor otherwise. A marker per
  stream: its ball at the touch point, lifted by `distance` from the
  pad's centre (half a metre per metre), sized by `speed`.
- **Try.** Press the mouse on a pad and drag: a stream begins, its
  marker follows; drag off the pad: it ends.
- **Needs.** The channels core and the interaction package (the Input
  System for the mouse).
- **Checked by.** `TouchPads_EveryPadIsTouched_AndEachMarkerIsAtItsStreamsTouchPoint`
  (20 s at 60 frames per second): every live stream's `position` is
  inside its pad, in the pad's frame; each marker's touch point is the
  pad's position plus `position`; each pad is touched; the mouse actor
  is parked.

  The capture (after ten seconds): the three pads on the floor, three
  actors on or at the edge of them, each with its cyan marker on a
  stem, the one furthest from its pad's centre lifted highest.

### 7.2 `2 Gates`

- **Shows.** On the left, a pad with an *Approach Gate* (from above,
  within 45°): one actor comes down onto it and begins streams; one
  slides in from the side, at the height of the pad, and is refused
  every time. On the right, two pads on two layers (red, layer 1;
  blue, layer 2) and an actor of each colour crossing both: each
  touches only the pad of its colour.
- **Needs.** The channels core and the interaction package.
- **Checked by.** `Gates_ApproachFromAboveOnly_AndLayersIgnoreEachOther`
  (20 s): the actor from above has streams on the approach pad; the
  side actor goes into it (more than a second in all) and never has
  one; each layer's actor has streams on its own pad and never on the
  other.

  The capture: the side actor beside the approach pad with no marker,
  the one from above at the pad's back edge; on the red and blue pads,
  one marker each, over the actor of the pad's colour. The two labels
  stand on the pads' back edges.

### 7.3 `3 Groups And Kill Zone`

- **Shows.** Six pads in a row under two nested *Interaction Groups*:
  pads 1 to 3 (violet) under an inner group of 2 that steals the
  oldest, all six under an outer group of 3 that refuses. A red *Kill
  Zone* above pad 5 ends what enters it. Six actors sweep the row,
  bobbing. The status text counts begins, refusals, steals and kills.
- **Needs.** The channels core and the interaction package.
- **Checked by.** `GroupsAndKillZone_LimitsHoldEveryFrame_AndEachRuleActs`
  (30 s): at every frame at most 2 live streams on pads 1 to 3 and at
  most 3 in all; both limits are reached; the outer group refuses, the
  inner group steals (`Stolen`), the zone kills (`Killed`).

  The capture: the three violet inner pads and the three grey outer
  ones, two markers on pads 1 and 2, the red zone over pad 5, and the
  three labels (inner group, outer group, kill zone) apart from each
  other.

### 7.4 `4 Drag And Torque`

- **Shows.** A pad and two turning actors, each with an orange mark
  that shows its turn. A line per stream joins the pad and the actor
  (`TouchLine`, in `Demos`: the `source` and `actor` fields are
  endpoint identifiers, and the registry gives their objects), faded
  over the tail. On the right a wheel (a rigidbody free to turn about
  its up axis, given a disc's inertia because it has no collider) is
  turned by the `twist` of the latest touch: *Channel
  Signals* reads `touch`, a *Channel Summary* node (reduce *Latest*)
  gives `twist`, *Remap* turns ±360° into ±0.6 N·m, *Compose* makes it
  a torque about y, to `rigidbody.torque` of a *Rigidbody Control
  Slot*.
- **Needs.** The bridge and the Control Signals packages.
- **Checked by.** `DragAndTorque_ALinePerStream_AndTheTorqueFollowsTheLatestTwist`
  (20 s): every live stream's line has found both endpoints and ends
  at the actor; the graph's torque is the remapped twist of the live
  stream that began last (ties broken by the larger stream identifier,
  as *Channel Signals* does), with no x or z. In Play Mode, the wheel
  turns (`Scene_PlaysTenSeconds_WithoutWarnings` reads its angular
  velocity).

  The capture: the two actors on the pad with their orange marks and a
  cyan line from one of them, and the wheel on the right, its spoke
  turned from where it started.

### 7.5 `5 Deform`

- **Shows.** A procedural tube lying on the floor (procgeo, a
  parametric *Line Tube* 1.6 m long, radius 14 cm) inside a touch
  volume, and three actors running along it, over its skin and out
  past its ends. A deformer per stream (a *Vertex Normal Offset
  Deformer* with a spatial source of 4 to 30 cm) swells and ripples
  the tube around the touch. It comes from a *Stream Pool* whose
  objects are children of the tube's host, so each registers with it;
  `TouchMarker` puts it at the touch point. A tube, not a plane:
  vertex deformers run only on geometry bound to a path (procgeo's
  tubes and trees) or on an imported model's surface stage, and a
  deformer on a parametric plane does nothing. The first build used a
  plane, and only its capture showed it; the test now checks the host.
  Its amplitude comes from
  the stream's `speed` (0 to 1.5 m/s to 2 to 12 cm) through a stream
  graph (*Stream Signals*, a *Stream* node, *Remap*) and the deformer's
  slots (`GeometryControlSlots`). This is the first form of plan §5.6:
  a pooled deformer per stream.
- **Needs.** The bridge, the Control Signals packages, procgeo and its
  bridge; compute shaders.
- **Checked by.** `Deform_EachStreamsDeformerIsAtItsTouch_AndItsSlotReceivesTheStreamsValue`
  (20 s): the host runs vertex deformers (its geometry is bound to a
  path); every live stream's object is under the host, its deformer
  is registered with the host and stands at the touch point, and its
  amplitude slot holds the remapped speed of that frame. The pool
  deactivates free objects, so a target rebuilds when its object comes
  back (Design §19): the allocation test allows that cost at each
  begin and nothing per frame.

  The capture: the blue tube along the floor, bulging up near its
  middle where a touch has passed and pinched in at its left end
  around an actor; the third actor is outside the volume.

### 7.6 `6 Hands`

- **Shows.** Two scripted hands over the pads of scene 1: each wrist
  moves on a Lissajous figure, tilted 30° down, and `HandPuppet`
  closes its pinch for 40 % of a cycle (2.4 s and 3.1 s).
  `HandTouchActors` puts touch actors on the wrist, the palm and the
  five fingertips of each; they are invisible triggers, so
  `HandJointDots` (in `Demos`) draws a dot on each joint. The middle pad (violet) has a *Hand Shape Gate*
  (pinch at least 0.7, continuous): open fingers are refused, and a
  pinch that lets go ends its streams. A *Channel Smooth* (One Euro,
  minimum cutoff 1 Hz, β 2) smooths `position` from `touch` into
  `touch-smooth`, and the markers follow the smoothed streams. The
  `Hands` object also holds an *XR Hands Pose Provider*, disabled: to
  play with a headset, start XR, enable it and give it to the two
  *Hand Touch Actors* in place of the scripted provider.
- **Needs.** The channels core, the interaction and XR packages. The
  tracked hand needs XR Hands, OpenXR and a headset, and XR started by
  hand (it does not start by itself).
- **Checked by.** `Hands_FingertipsTouchThePads_ThePinchPadNeedsAPinch_AndTheMarkersFollowTheSmoothedStreams`
  (30 s): an actor per joint on each hand; every pad touched; every
  live stream on the middle pad has a pinch of at least 0.7, and the
  gate ended some; each marker stands at its smoothed stream's touch
  point; a smoothed stream per raw stream.

  The capture: both hands, as dots, over the violet pad at a moment
  when neither pinches, so the gate holds no stream and no marker
  shows; the side pads take streams when a hand crosses them.

### 7.7 `7 Double Tap`

- **Shows.** Two pads and a tapper above each (`TapPattern`, a loop of
  2.4 s, each tap 80 ms down). The left one taps at 0, 0.2, 1.0, 1.6
  and 1.85 s: two double taps a loop. The right one taps every 0.6 s:
  never a double tap. `DoubleTapRule`, written with R3, reads `touch`
  with `ObserveStreams`, keeps the last begin per pad, and for a
  second begin within 300 ms makes an inner observable that lasts as
  long as that touch; `WriteStreams` writes one stream on `double`
  (field `level`) for each, and a lamp lights per stream. The window
  is measured on the channel's clock (the streams' begin times), so
  the hub's manual clock is the rule's fake time.
- **Needs.** The channels core, the interaction package, the R3
  adapter and R3.
- **Checked by.** `DoubleTap_TwoDoubleTapsALoop_OnlyOnTheFastPad_AtAnyFrameRate`
  at 30, 60 and 120 frames per second (three loops): 6 double taps, 6
  streams on `double`, every single tap a touch. R3 allocates per
  stream and per operator (Design §20.16): the allocation test allows
  a cost at each begin and nothing per frame.

  The capture: the two tappers up between taps, the labels on the
  pads' back edges; no lamp at that moment (a lamp lights for each
  double tap and fades over half a second).

### 7.8 What the owner checks

Listed in [Backlog](Backlog.md) §1:
- `6 Hands` with a headset: do fingertips touch the pads where they
  are seen; do `pinch` and `curl` follow the hand; is *Smooth* tuned;
- `7 Double Tap`: is the reactive style worth keeping as a package;
- all seven: are they what the plan meant.

## 8. The scenes of Phase 6

Both are in `Unity/Assets/Scenes/ControlChannels/Phase6`, written by
`ControlChannelsPhase6Builder` (`Unity/Assets/Editor/ControlChannels`),
which holds their names and the numbers the tests read: **Sonosthesia
> Control Channels > Phase 6 > Create All**, or one at a time by the
menu item of the same name. **Both use the channels packages alone**
(the core and the interaction package) with scripts of `Demos`. They
show the fields Phase 6 added ([Design](Design.md) §10.4, *Contact
detail*): bars and lines of the numbers a contact now carries, so
that one can judge whether they are believable.

**Last checked: 2026-12-19**, Unity 6000.7.0f1, windowed Editor on the
Mac, the working tree of Phase 6 at its close (on `f4b85f4`,
uncommitted). Both pass their Edit Mode and Play Mode tests, play ten
seconds with no warning and no problem, and their captures were looked
at (described below). At the checkpoint the owner asked for bouncier
strikes, which led to the threshold of scene 1; whether the readings
are believable is still the owner's check (§8.3). Not tested for them, unlike the earlier scenes: that they hold
no component of another Sonosthesia package (they do not), and the
allocation of their scripts (`StreamText` writes its text when a value
it shows changes, which allocates a string).

### 8.1 `1 Strike Detail`

- **Shows.** A striker, a sphere with no gravity, is thrown at a plate
  once a second so that it meets the plate 0.2 s later, while the angle
  sweeps (8 strikes from 10° to 90° above the plate at 2 m/s and 1 kg),
  then the speed (0.5 to 4 m/s at 45°), then the mass (0.2 to 5 kg,
  the sphere growing with the cube root of the mass), and again
  (`StrikeLauncher`; the caption names the strike). The plate is a
  static box with a *Collision Channel Source* (channel `collision`,
  tail 6 s) and a *Contact Profile* (sharpness 0.3, hardness 0.9); the
  striker has its own (0.8, 0.6). Both have a bounciness of 0.7,
  combined by their maximum, and *Physics Bounce Threshold*
  (`PhysicsBounceThreshold`, a demo script) lowers PhysX's bounce
  threshold from the project's 2 m/s to 0.2 m/s while the scene plays,
  and puts it back when it stops: without it no strike slower than
  2 m/s along the normal would bounce, whatever the materials
  ([Design](Design.md) §20.20, S5). At each contact, two lines
  (`ContactArrows`) fading over 1.5 s after the end: the normal (blue)
  as long as `approachSpeed`, the tangent (orange) as long as
  `grazeSpeed`. Behind the plate, a row of eight columns
  (`ColumnRow`, `StreamColumn`), one per strike, oldest on the left:
  three bars (`StreamBars`) for `incidence`, `momentum` and
  `partSpeed` (it grows at the end), and the incidence, the approach
  speed and the mass as text (`StreamText`).
- **Needs.** The channels core and the interaction package. Physics:
  it plays in Play Mode only. It changes a global physics setting
  while it plays; another scene loaded beside it shares the value.
- **Checked by.** Edit Mode `StrikeDetail_HasItsParts` (the channel,
  the source and its profile, the sweep's ranges, the pool's prefab,
  the gentlest strike above the scene's threshold). Play Mode, ten
  seconds: each strike's stream carries the incidence (sin of the
  angle, within 0.03), the approach speed (within 5 %) and the mass
  (the striker's: the plate is static) the launcher threw it with, and
  parts at 0.5 to 0.75 of its approach; the scene's threshold holds
  while it plays. On the Mac all ten strikes matched to the second
  decimal and parted at 0.55 to 0.70 of their approach (PhysX returns
  a little less than the materials below about 1 m/s). Each strike's
  numbers go to `playmode.txt`.

  The capture (6.3 s): the 79° strike rising from the plate, its blue
  normal line and short orange tangent at the contact; behind, seven
  columns whose incidence, momentum and part-speed bars all rise from
  left to right.

### 8.2 `2 Touch Detail`

- **Shows.** A pad (1 m by 0.6 m, a *Touch Source* on channel `touch`,
  tail 1.5 s, profile 0.2 and 0.8) and three cubes of 6 cm in three
  lanes, alike but for their profiles: sharp, hard and light (0.9, 0.9,
  0.05 kg), middle (0.5, 0.5, 0.2 kg), blunt, soft and heavy (0.1, 0.1,
  0.8 kg). Each runs the same cycle of 4 s (`PressScript`, from the
  moment it is enabled): it comes down at a slant into the pad
  (0.5 to 1 s), is pressed 2 cm deep, slides 30 cm (1.3 to 1.9 s),
  turns half a turn (1.9 to 2.4 s) and is lifted (2.6 to 3 s). Beside
  each lane, a readout placed at the touch's start (`StreamPlacement`)
  with four bars, `depth`, `slide`, `twist` (its size) and `partSpeed`
  (at the lift), and the actor's sharpness, hardness and mass and the
  incidence as text, read off the stream.
- **Needs.** The channels core and the interaction package.
- **Checked by.** Edit Mode, driven at 60 frames per second on a manual
  clock: `TouchDetail_EveryPressShowsItsDepthSlideTwistAndPartSpeed`
  (two periods: each actor touches once a period and is released; its
  incidence is the sine of its slant, its approach speed the descent's
  along the normal, its mass and profiles those authored, the pad's
  profile; depth 2 cm, slide 30 cm plus the 1.6 cm its slanted entry
  slides, twist 180°, part speed the lift's speed); and
  `TouchDetail_TheReadoutsFollowTheirTouchesAndShowTheirBars`
  (mid-turn: a readout per touch, its bars at the depth and slide).
  Play Mode, ten seconds.

  The capture (2.2 s, mid-turn): the three cubes pressed into the pad;
  beside each lane its readout, depth, slide and twist bars up and the
  part-speed bar flat, and the profile text of each actor
  (sharp 0.9 hard 0.9, 0.05 kg; 0.5, 0.5, 0.20 kg; 0.1, 0.1, 0.80 kg;
  incidence 0.78 for all three).

### 8.3 What the owner checks

Listed in [Backlog](Backlog.md) §1: open `1 Strike Detail` and
`2 Touch Detail` in Play Mode. Are the readings believable, and are
these the right things to know about a contact? And should the
project's bounce threshold come down, rather than a scene lowering it
while it plays?

## 9. The scene of Phase 7

`1 Pitched Targets` is in `Unity/Assets/Scenes/ControlChannels/Phase7`,
written by `ControlChannelsPhase7Builder`
(`Unity/Assets/Editor/ControlChannels`), which holds its name and the
numbers the tests read: **Sonosthesia > Control Channels > Phase 7 >
Create All**. **It uses the channels packages alone** (the core and
the interaction package) with scripts of `Demos`. It shows what Phase
7 added ([Design](Design.md) §10.4, *Pitched contacts*): a *Contact Pitch* on a target, and
the sources writing it in `pitch` on channels of the pitched schemas.

**Last checked: 2026-12-20**, Unity 6000.7.0f1, windowed Editor on the
Mac, the working tree of Phase 7 at its close (on `49ac252`,
uncommitted). It passes its Edit Mode and Play Mode tests, plays ten
seconds with no warning and no problem, and its capture was looked at
(described below). Whether each contact shows the pitch of what it met
is the owner's check (§9.1). Not tested for it, unlike the earlier
scenes: that it holds no component of another Sonosthesia package (it
does not), and the allocation of its scripts (`PitchFlash` and
`PitchLabel` write their text when the pitch changes, which allocates
a string).

- **Shows.** Three rows of five targets, each with a *Contact Pitch*
  and, in front of it, the pitch as a number in the colour of its pitch
  class (`PitchLabel`, which follows the component: a pitch edited in
  the Inspector while the scene plays shows at once). The rows are the
  same pentatonic scale an octave apart, so a column is one colour:
  - **pads** (back, pitches 60, 62, 64, 67, 69): flat boxes, each with
    an endpoint and a *Pointer Channel Source* on channel `pads`
    (`pitchedPointer`), tapped by a scripted pointer
    (`TargetTapper`: every 0.5 s for 0.3 s, in the order 1, 3, 5, 2, 4,
    at the point of the screen where the camera sees the pad's
    centre);
  - **keys** (middle, 48, 50, 52, 55, 57): boxes of 30 by 20 by 30 cm,
    each a *Touch Source* on channel `keys` (`pitchedTouch`), which a
    sphere of 8 cm with a *Touch Actor* dips into in turn
    (`TargetHopper`: one key every 0.6 s, up the row and back);
  - **bars** (front, 72, 74, 76, 79, 81): bars leaning 20° towards the
    camera, each with an endpoint and a *Collision Channel Source* on
    channel `bars` (`pitchedCollision`), struck by a ball of 10 cm
    dropped 60 cm above it every 2.5 s, a column 0.5 s after the one
    on its left (`BallDropper`); the ball rolls off the front and
    falls away.

  Each channel has a tail of 0.6 s and a pool of *Flash*es
  (`PitchFlash`): over the endpoint the stream's `source` names, a lamp
  and a number, the `pitch` read from the stream (never from the
  target), in the colour of its pitch class, fading over the tail.
  The overlay gives the three channels' counters.
- **Needs.** The channels core and the interaction package. Physics,
  for the bars: they are struck in Play Mode only.
- **Checked by.** Edit Mode (`ControlChannelsPhase7SceneTests`):
  `PitchedTargets_HasItsParts` (the three channels and their schemas,
  five sources of each kind, the pitches as built, a ball per bar, a
  label per target showing its pitch, the pools and their prefab), and
  `PitchedTargets_EachTapAndTouchCarriesThePitchOfWhatItMet` (9.6 s at
  60 frames per second on a manual clock, the pads and keys only: a
  stream per tap and per dip, every target met, each stream's `pitch`
  the *Contact Pitch* of the endpoint its `source` names, every flash
  showing the pitch of the target it is over, no default taken; the
  first pad's pitch changed halfway, after which its taps carry the new
  one). Play Mode (`ControlChannelsPhase7PlayModeTests`), ten seconds:
  no warning, no problem, no default taken; on each of the three
  channels at least five streams, all five targets met, and every
  stream's `pitch` its target's. On the Mac: 21 taps, 17 dips and 19
  strikes, the pitches 60 to 69, 48 to 57 and 72 to 81
  (`playmode.txt`).

  The capture (3.15 s): flashes over pads 60 and 64 (red and green,
  fading), over keys 55 and 57 (the actor inside key 55, its flash the
  brightest), over bar 81 (a ball on it) and a ball falling onto bar
  72; each flash's number is the one in front of its target, in the
  same colour.

### 9.1 What the owner checks

Listed in [Backlog](Backlog.md) §1: open `1 Pitched Targets` in Play
Mode. Does each contact show the pitch of what it met? Change a
target's pitch in the Inspector while it plays: does the next contact
show the new one? And may Virtual Instrument Phase 2 start on it?

## 10. The tests

| Assembly | Mode | What |
| --- | --- | --- |
| `Sonosthesia.ControlChannels.SceneTests` | Edit Mode | One test per scene as above, for the five phases (Phase 6's in `ControlChannelsPhase6SceneTests`, Phase 7's in `ControlChannelsPhase7SceneTests`). For every scene, no problem on the hub, operations, pools, sequencers, sources or targets. For the Phase 1 scenes, Phase 2's scenes 1 to 4 and Phase 3's scenes 1 to 3, 6 and 7, no component of another Sonosthesia package (scene and pooled prefabs). The bridge scenes' graphs pass `ControlGraphLayout.Check`. The scripts of every scene but the collisions allocate 0 bytes over 1000 frames, except Phase 2's scene 6 and Phase 3's scenes 5 and 7 (their begins only); Phase 3's scenes are measured frame by frame, a few frames allowed for the Editor's own threads (§7). The two examples of §2. Explicit, category `ChannelsPerformance`: Phase 2's scene 6 at 8, 64 and 256 objects; one frame of Phase 3's scenes 1 and 6 (`ControlChannelsPhase3Measurements`) |
| `Sonosthesia.ControlChannels.PlayModeTests` | Play Mode (`--mode playmode --async-tests true`) | Each scene of the three phases ten seconds with no warning or error (Phase 2 scene 7's warning excepted), numbers and a capture in `Unity/Temp/ControlChannelsScenes`; Phase 1's scene 3: its bursts and collisions, and 0 bytes over 1000 physics steps; Phase 2's scene 6: no target evaluates on a free object; Phase 3's scene 4: the wheel turns; Phase 6's scene 1: each strike's incidence, approach and mass (`ControlChannelsPhase6PlayModeTests`, which also holds the explicit M4 measurement on Phase 1's scene 3); Phase 7's scene: every stream's pitch (`ControlChannelsPhase7PlayModeTests`) |

The counts of the last run are in [`Unity/AGENTS.md`](../../Unity/AGENTS.md).
