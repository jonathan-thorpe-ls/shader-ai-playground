# Control Channels - Demos

The demo scenes of Control Channels: where each one is, how to build
and run it, what it shows, what it needs and how it was last checked.

**Status on 2026-12-16: the five scenes of Phase 1 exist and pass
their tests** (§3). None needs the bridge to Control Signals: every
scene uses the channels packages alone, and a test checks it. Phases 2
and 3 add their scenes here when they build them.

## Contents

1. [Where the scenes are](#1-where-the-scenes-are)
2. [How to write and read a channel](#2-how-to-write-and-read-a-channel)
3. [The scenes of Phase 1](#3-the-scenes-of-phase-1)
4. [The tests](#4-the-tests)

## 1. Where the scenes are

| What | Where |
| --- | --- |
| Scenes | `Unity/Assets/Scenes/ControlChannels/PhaseN`, generated, with the materials and prefabs their builder writes (`Materials/`, `Prefabs/`) |
| Builders | `Unity/Assets/Editor/ControlChannels` (`Sonosthesia.ControlChannels.Editor`: `ControlChannelsDemoUtility`, whose `SceneRoot` names the folder, and `ControlChannelsPhase1Builder`), under the menu **Sonosthesia > Control Channels > Phase N** |
| Scripts that only a scene uses | `Unity/Assets/Scenes/ControlChannels/Demos` (`Sonosthesia.ControlChannels.Demos`) |
| Scene tests | `Unity/Assets/Tests/ControlChannels/EditMode` (`Sonosthesia.ControlChannels.SceneTests`) and `PlayMode` (`Sonosthesia.ControlChannels.PlayModeTests`) |

Change a builder, not a scene: **Create All** writes the five scenes
again, with their materials and prefabs (the assets keep their GUIDs).
A builder leaves its last scene open; open another before running the
Edit Mode scene tests, which ignore a scene that is open in the Editor.

Each phase plan describes the scenes it adds:
[Phase 1](Done/Phase1-ChannelCore.md) §5.9 (five, with channels alone),
[Phase 2](Phase2-OperationsAndSignalsBridge.md) §5.10 (seven: four
with channels alone, three through the bridge to Control Signals) and
[Phase 3](Phase3-InteractionAndR3.md) §5.6 (seven). The milestone that
builds a scene adds it here, and says for each whether it needs the
bridge.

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

## 3. The scenes of Phase 1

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
them (§3.6).

### 3.1 `1 Sequencer Lamps`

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

### 3.2 `2 Pointer Pad`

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

### 3.3 `3 Collisions`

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

### 3.4 `4 Limits And Growth`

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

### 3.5 `5 Listener`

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

### 3.6 What the owner checks

Listed in [Backlog](Backlog.md) §1: `2 Pointer Pad` with a mouse, then
on a touch screen with several fingers (does each finger keep its
marker; do the lines start where the finger did); `3 Collisions` (do
the bursts match what is seen); `4 Limits And Growth` (are the three
policies and their names the ones wanted; is growth the behaviour
wanted).

## 4. The tests

| Assembly | Mode | What |
| --- | --- | --- |
| `Sonosthesia.ControlChannels.SceneTests` | Edit Mode | One test per scene as above; for every scene, no component of another Sonosthesia package (scene and pooled prefabs) and no problem on the hub, pools, sequencers or sources; the scripts of scenes 1, 2, 4 and 5 allocate 0 bytes over 1000 frames; the two examples of §2 |
| `Sonosthesia.ControlChannels.PlayModeTests` | Play Mode (`--mode playmode --async-tests true`) | Each scene ten seconds with no warning or error, numbers and a capture in `Unity/Temp/ControlChannelsScenes`; scene 3's bursts and collisions; scene 3's scripts allocate 0 bytes over 1000 physics steps |

The counts of the last run are in [`Unity/AGENTS.md`](../../Unity/AGENTS.md).
