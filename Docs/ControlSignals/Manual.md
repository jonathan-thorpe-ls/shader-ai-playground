# Control Signals - Manual

How to drive scene objects from audio analysis, Timeline curves and code
with Control Signals. This manual is for Unity users authoring scenes; for
internals and extension, see [Design](Design.md).

## Contents

1. [What it does](#1-what-it-does)
2. [Quick start](#2-quick-start)
3. [Signal graphs](#3-signal-graphs)
4. [Node reference](#4-node-reference)
5. [Sources](#5-sources)
6. [Control Signal Target](#6-control-signal-target)
7. [Slots](#7-slots)
8. [Playback, scrubbing and time](#8-playback-scrubbing-and-time)
9. [Using Control Signals from code](#9-using-control-signals-from-code)
10. [Demo scenes](#10-demo-scenes)
11. [Troubleshooting](#11-troubleshooting)
12. [Limits](#12-limits)

---

## 1. What it does

```mermaid
flowchart LR
    S1[Audio analysis<br/>XAS track] --> T
    S2[Timeline curves<br/>Control Curve track] --> T
    S3[Inspector / code<br/>Control Inputs] --> T
    T[Control Signal Target<br/>runs a Signal Graph] --> R1[Transform]
    T --> R2[Material colour]
    T --> R3[Procedural mesh]
```

- **Sources** provide named signals, such as `xas.rms` or `cube.a`.
- A **signal graph** (`.controlgraph`) processes them: remapping, smoothing,
  envelopes, vectors, colours, rotations and events.
- A **Control Signal Target** component runs the graph and sends each named
  output through a **route** to a **slot** on a component, such as
  `transform.position` or `material.color`.

Every signal has a **kind**:

- **Continuous:** a value at every moment, for example a loudness or a
  position.
- **Event:** something that happens at an instant, for example an audio
  peak or a clock tick. It carries a payload value.

Every signal also has a **type**: Float, Vector2, Vector3, Quaternion
(rotation) or Color. Wires only connect matching kinds and types; use
conversion nodes to change them.

## 2. Quick start

This example makes a cube grow with the loudness of an audio analysis.

1. **Create a graph.** *Assets > Create > Sonosthesia > Control Signal
   Graph*, name it `Loudness`.
2. **Edit the graph.** Double-click it, then add:
   - *XAS > Continuous > RMS*;
   - *Signals > Math > Remap*: connect RMS to `In`, set `In Min` −45,
     `In Max` −15, `Out Min` 0.2, `Out Max` 3 on the unconnected ports;
   - *Signals > Outputs > Output*: set *Name* `cube.height`, connect Remap
     to `Value`.
3. **Save.** The graph compiles when saved. Errors are shown on the nodes
   and in the Console.
4. **Add a target.** Create an empty GameObject, add **Control Signal
   Target**, and assign the graph.
5. **Add a slot.** On a cube, add **Transform Height Control Slot**.
6. **Add a route.** In the target's *Routes*, add an entry: *Output*
   `cube.height`, *Target* the cube, *Slot* `height`.
7. **Add a Timeline.** Create a Timeline on a GameObject with a **Playable
   Director**. Add an **XAS Track**, bind it to the target, and add a clip
   that uses your XAS analysis asset (see §5.1).
8. **Play or scrub.** The cube follows the audio in Play Mode and while
   scrubbing in Edit Mode.

The demo builders in §10 generate complete scenes like this one.

## 3. Signal graphs

### 3.1 Inputs and outputs

- **Input** (*Signals > Sources > Input*): set *Name*, *Kind*, *Type* and
  *Combine*.
  - The name must match what a source provides, such as `cube.a` or
    `xas.rms`.
  - *Combine* decides what happens when several sources provide the same
    name (§6.2).
  - Several Input nodes with the same name are the same input; they must
    agree on kind, type and combine.
- **XAS** nodes (*XAS > Continuous*, *XAS > Peaks*) are ready-made inputs
  with the right names and types.
- **Output** (*Signals > Outputs > Output*): set *Name*, *Kind* and *Type*.
  Routes refer to outputs by name. Output names must be unique.
- **Graph variables** (the Blackboard) also work as continuous inputs, named
  after the variable.

### 3.2 Types and counts

Most math nodes have a **Type** option (Float, Vector2, Vector3,
Quaternion, Color). Changing it changes the port types. Nodes with a
variable number of ports (*Switch N*, *Select N*, *Merge*, *Dispatch*) have
a **Count** option from 1 to 16.

### 3.3 Unconnected ports

An unconnected continuous input uses the value typed into the port; it
costs nothing at runtime. Event inputs such as `Trigger` must be connected
when they are required (the node shows an error otherwise).

### 3.4 Graph settings

Add *Signals > Graph Settings* to change **Event Capacity**: the maximum
number of events one port can hold per frame (default 8, maximum 32). If
more events arrive, the earliest are kept and the rest are counted as
dropped (§6.3).

### 3.5 Errors

The graph is checked while you edit and again on import. Common errors:

| Message | Fix |
| --- | --- |
| *expects Continuous float but is connected to Continuous Vector3* | insert a conversion (Split, Length, ...) or change the node Type |
| *Output 'x' is not connected* | connect it or delete it |
| *Output name 'x' is used more than once* | rename one |
| *Input 'x' is declared with ...* | make all Input nodes named `x` agree |
| *... cycle* | graphs cannot loop; use *Delay* outside the graph or restructure |
| *Custom curve mode needs a Pulse Envelope Shape* | assign a shape asset on the Envelope node |
| *The graph contains a node whose type no longer exists* | the graph was made with an older version; delete the broken node or recreate the graph |

A graph with errors produces no compiled graph. Fix the errors and save
again; targets pick up the new graph automatically.

## 4. Node reference

Defaults are shown in brackets. *Arithmetic types* means Float, Vector2,
Vector3 and Color.

### Math (*Signals > Math*)

| Node | Ports | Notes |
| --- | --- | --- |
| Add, Subtract, Multiply, Minimum, Maximum | A, B → Out | component-wise, arithmetic types |
| Divide | A, B → Out | *Fallback* when dividing by zero |
| Scale | In, Scale (float) → Out | multiply any arithmetic type by a float |
| Clamp | In, Min, Max → Out | |
| Remap | In, In Min, In Max, Out Min, Out Max → Out | linear, not clamped |
| Lerp | A, B, T → Out | also blends rotations |
| Select | A, B, Selector → Out | B when Selector ≥ *Threshold* |
| Split / Compose | vector or colour ↔ floats | |

### Routing (*Signals > Routing*)

| Node | Notes |
| --- | --- |
| Switch N | sends In to output `Out <Index>`; other outputs hold (or reset, per *Rest*) |
| Select N | picks input `In <Index>` |

### Filters (*Signals > Filters*)

| Node | Notes |
| --- | --- |
| Smooth | eases toward the input; *Time* (0.1 s) |
| Attack Release | separate rise and fall times |
| Slew | maximum change per second |
| Delay | output from *Delay* seconds ago; history size = *Delay × Maximum Rate* |
| Threshold | 0/1 with optional hysteresis |

### Float (*Signals > Float*)

Smoothstep, Invert (1 − x), Abs, Power, Sin, Cos.

### Vector (*Signals > Vector*)

| Node | Notes |
| --- | --- |
| Polar | Angle, Radius → Vector2 (*Degrees* on by default) |
| Cylindrical | Angle, Radius, Height → Vector3 |
| Spherical | Azimuth, Elevation, Radius → Vector3 |
| Direction With Length, Normalize, Length, Dot, Cross | |
| Oscillator | Frequency, Amplitude, Excitation, Phase → periodic motion |
| Brownian | Amplitude, Frequency, Excitation → smooth noise; *Seed*, *Octaves* |

### Rotation (*Signals > Rotation*)

From Euler, To Euler, Axis Angle, Look Rotation, Rotation Multiply, Inverse,
Slerp, Rotate Vector.

### Colour (*Signals > Color*)

| Node | Notes |
| --- | --- |
| From HSV / To HSV | hue 0..1 |
| Gradient | *Start* → *End* over Time, with a *Wrap* mode |
| Palette | four colours; Time 0..1 moves across them and repeats |
| Tint, Multiply Scalar | |

### Constants (*Signals > Constants*)

Float, Vector2, Vector3, Rotation (Euler), Color.

### Conversion: continuous ↔ event (*Signals > Conversion*)

| Node | From → to | Notes |
| --- | --- | --- |
| Threshold Crossing | continuous → event | *Edge* Rising, Falling or Both; *Hysteresis*; payload = value or *Fixed Value*; fires on the frame the crossing is seen |
| Peak Pick | continuous → event | local maxima above *Threshold*, at least *Minimum Interval* apart |
| Change | continuous → event | fires when the value changes by more than *Tolerance* |
| Clock | → event | ticks every *Interval* seconds of playback time; the payload is the tick number |
| Envelope | event → continuous | one shape per event: ADSR or a custom curve (*Shape*: a Pulse Envelope Shape asset, from *Assets > Create > Sonosthesia > Control Signals > Pulse Envelope Shape*; *Duration*); *Overlap* Max or Add; *Scale* by payload; *Voices* |
| Decay | event → continuous | jumps to the payload, then decays (*Rate*, Linear or Exponential) |
| Counter | event → continuous | counts events, wrapping at *Modulo* (0 = never) |
| Toggle | event → continuous | flips 0 ↔ 1 |
| Gate | event → continuous | 1 for *Duration* after each event |
| Rate | event → continuous | events per second over *Window* |
| Sample And Hold | continuous + event → continuous | captures Value at each Trigger |
| Hold Payload | event → continuous | keeps the last payload |

### Events (*Signals > Events*)

| Node | Notes |
| --- | --- |
| Merge | combines N event streams in time order |
| Filter | keeps float events with payload between *Minimum* and *Maximum* |
| Every Nth | keeps one event in *N* |
| Probability | keeps each event with *Probability* (repeatable per *Seed*) |
| Delay Events | re-emits events *Delay* seconds later |
| Map Payload | payload × Gain + Offset |
| Dispatch | spreads events over N outputs: round robin, random, or by payload |

### XAS (*XAS > Continuous*, *XAS > Peaks*)

| Node | Signal | Kind |
| --- | --- | --- |
| RMS, Lows, Mids, Highs, Centroid | `xas.rms` ... `xas.centroid` | continuous (dB for levels) |
| Main / Lows / Mids / Highs Peak | `xas.peak.<band>` | event, payload = strength × clip gain |
| ... Peak Magnitude | `xas.peak.<band>.magnitude` | event, payload = magnitude |
| ... Peak Active | `xas.peak.<band>.active` | continuous, strength of peaks in progress |

## 5. Sources

### 5.1 XAS track (audio analysis)

1. Put the `.xas` file under `Assets/StreamingAssets/`.
2. Create an **XAS Analysis Asset**. Select the `.xas` file and use
   *Assets > Create > Sonosthesia > XAS Analysis Asset From File*, or use
   *Assets > Create > Sonosthesia > XAS Analysis Asset* and drag the file
   onto its *XAS File* field. The path is stored relative to
   `StreamingAssets`, and you can type a path to a file outside the
   project.
3. In a Timeline, add an **XAS Track** and bind it to the Control Signal
   Target.
4. Add a clip and assign the analysis asset. Clip settings:
   - *Gain* multiplies values and peak strengths; the Timeline blend weight
     only crossfades.
   - *Source Trim* skips into the analysis.
   - *Playback Speed* changes the rate.
   - *Include Events* turns peaks on or off.

**The analysis asset Inspector** reads the file for you:

- *Duration* comes from the file and is read-only. The status line says
  whether the file was found, and **Rescan** reads it again. The asset
  rescans by itself when the file's size or date changes.
- *Summary* lists the file details (format, sample rate, hop, frame count,
  timeline origin, size). It also gives the min, mean and max of each
  continuous stream (`rms`, `lows`, `mids`, `highs` in dB, `centroid`),
  and per peak channel the count, peaks per second, strength range, largest
  magnitude, first and last peak, and longest duration.
- *Timeline Preview* sets what XAS clips draw on the Timeline:

  | Setting | Values |
  | --- | --- |
  | *Mode* | `Off`, `Rms`, `Peaks`, `RmsAndPeaks` (default), `Bands` (lows, mids and highs in three lanes) |
  | *Peak Channels* | any of main (default), lows, mids, highs |
  | *Minimum Peak Strength* | hides weaker peak markers (0-1) |

  A strip under the settings shows the whole file as it will be drawn. Use
  `Off` for long files when you don't need the preview: nothing is loaded
  or drawn.

On the Timeline, each XAS clip draws its RMS (or bands) as a filled curve,
and each peak as a tick whose height follows its strength. Dense passages
show the strongest peak per pixel. The drawing follows the clip's trim and
speed. Values are scaled to the file's own range and ignore the clip's
gain. Peaks are dimmed when *Include Events* is off. Hover a clip for a
summary; a missing or unreadable file shows as a clip error.

Peaks fire once when playback passes their start, including at the start
of a clip and right after a seek or loop. They never fire while playing
backwards.

### 5.2 Control Curve track (authored curves)

A **Control Curve Track** holds clips of named curves, such as `cube.a` or
`light.colour`. Clips that overlap blend their channels.

1. Add a **Control Curve Track** to the Timeline and bind it to the target.
2. Add a **Control Curve Clip** and select it. In its Inspector:
   - **Add Channel** adds a Float channel with a free name, or **Add From
     Graph ▾** adds the bound graph's inputs that the clip lacks (or all of
     them at once).
   - Each channel row has an *enabled* toggle, a *name* (the ▾ menu
     suggests graph inputs and names used on the track), and a *type*.
     Changing the type asks first, because it replaces the curves.
   - Each component has a **curve field** labelled with its slot, for
     example `X (Slot 03)`. Click it to edit the curve. A component without
     a curve shows its rest value and an **Add Curve** button.
   - ↑ / ↓ reorder channels, **Duplicate** copies a channel with its curves,
     and **Remove** deletes it and its curves.
   - Warnings show a name with no graph input, a type that differs from the
     graph input, and a name used with another type elsewhere on the track.
3. In the graph, add Input nodes with the channel names and matching types,
   or start from the graph and use **Add From Graph**.

Slots are assigned for you: each clip has 64; a Float uses one, a Vector3
three, a Color four, and a rotation three (Euler degrees). Every operation
can be undone. A new channel starts with a flat curve at its rest value, so
it plays at once.

**Timeline's Curves view** can also edit the curves, with keys and
tangents. It lists properties by slot (`Slot 00` … `Slot 63`), not by
channel name, and shows all 64 slots. The clip Inspector and the clip
tooltip (`cube.a → Slot 00`) tell you which slot is which.

**The track Inspector** (select the track) lists every channel used by its
clips, with its type (or *mixed types*), how many clips have it, and
whether the bound graph has a matching input. From there you can:

- rename a channel in every clip at once (channels match by name across
  clips, so renaming one clip alone splits the signal);
- **Add To All** clips that lack it, or **Remove** it from every clip;
- **Add Channel To All Clips** or **Add From Graph ▾** for the whole track.

Tips:

- **Keep names consistent across clips.** The same channel name in several
  clips is one signal; it blends across overlaps. A clip that does not have
  a channel leaves it to the other clips.
- **Renaming keeps curves.** Rename the graph Input to match.
- **Muting releases the inputs.** Muting the track makes its inputs
  unavailable: they fall back to defaults or to other sources.
- **Scripts can author curves.** The Inspector's operations are public in
  `ControlCurveClipUtility` (`AddChannel`, `RemoveChannel`,
  `RenameChannel`, `ChangeChannelType`, `AddChannelToAllClips`, ...), with
  undo. `ControlCurveClipUtility.SetCurve(clip, name, component, curve)`
  writes a curve.

### 5.3 Control Inputs (Inspector and code)

Add **Control Inputs** to any GameObject and assign the target. Each
*entry* has a name, kind, type and value:

- **Continuous entries** keep their value until changed, in Play Mode and
  in Edit Mode. Edit them in the Inspector or from code.
- **Event entries** show a **Trigger** button in the Inspector; the
  entry's value is the payload. From code, call `Trigger`.

### 5.4 Several sources on one input

Any number of sources can provide the same input name; the input's
*Combine* rule merges them (§6.2).

## 6. Control Signal Target

### 6.1 Fields

| Field | Meaning |
| --- | --- |
| Graph | the compiled `.controlgraph` asset |
| Clock | *Auto* (Timeline when a Timeline drives it, otherwise game time), *Timeline*, *Game*, or *Unscaled* |
| Routes | list of *Output* → *Target* object → *Slot* name, each with *Enabled* |

The *Target* of a route can be the slot component itself or its GameObject;
the first component on it that provides the slot is used.

### 6.2 Combine rules

| Combine | Several continuous sources give |
| --- | --- |
| Blend (default) | the weighted average. A single source is used as-is, whatever its weight |
| Max | the largest value (weights ignored) |
| Sum | the sum of value × weight |
| Last | the most recently bound source |

Events from all sources are always merged.

### 6.3 Inspector diagnostics

The target Inspector shows, live:

- **Summary:** evaluations, effective clock, frame time and direction,
  last reset reason, source count, resolved routes, dropped events.
- **Problems:** routes whose output or slot is missing, type mismatches,
  and sources providing a name with the wrong type.
- **Inputs:** each input's current value, or *unavailable* when no source
  provided it this frame.
- **Operations:** activity and counters for Envelope (active and stolen
  voices) and Delay Events nodes.
- **Rebuild and Reset:** reloads the graph and routes, and clears state.

## 7. Slots

| Component | Slot | Kind / type |
| --- | --- | --- |
| Transform Control Slot | `transform.position` | Vector3, added to the rest position |
| | `transform.rotation` | Quaternion, applied after the rest rotation |
| | `transform.scale` | Float, uniform scale × rest scale |
| | `transform.scale3` | Vector3, per-axis scale |
| Transform Height Control Slot | `height` | Float, clamped to min..max; the bottom stays on the ground |
| URP Lit Color Control Slot | `material.color` | Color |
| Hybrid Control Consumer | `hybrid.position2`, `hybrid.position3` | Vector2, Vector3 |
| Procedural Mesh Control Slots | `procgeo.field.pulseAmplitude`, `procgeo.field.directionalStrength`, `procgeo.simulation.stiffness`, `procgeo.simulation.damping` | Float |
| | `procgeo.impulse.trigger` | Float **event**; a payload > 0 fires an impulse |
| Path Offset Deformer | `procgeo.pathOffset.offset` | Vector3, host local space |
| Path Bend Deformer | `procgeo.pathBend.angle` (degrees), `.falloffStart`, `.falloffEnd` | Float |
| Path Twist Deformer | `procgeo.pathTwist.angle` (degrees), `.falloffStart`, `.falloffEnd` | Float |
| Path Wave Deformer | `procgeo.pathWave.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.pathWave.direction` | Vector3 |
| Dynamic Path Wave Deformer | `procgeo.dynamicPathWave.forceAmplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.dynamicPathWave.direction` | Vector3 |
| Path Noise Deformer | `procgeo.pathNoise.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| Path Turbulence Deformer | `procgeo.pathTurbulence.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| | `procgeo.pathTurbulence.windDirection` | Vector3 |
| Path Attractor Deformer | `procgeo.pathAttractor.strength`, `.power` | Float |
| | `procgeo.pathAttractor.target` | Vector3, host local space; replaces the attractor transform |
| Vertex Normal Offset Deformer | `procgeo.vertexNormalOffset.amplitude`, `.frequency`, `.speed`, `.phase` | Float |
| Region Motion Deformer | `procgeo.regionMotion.amount`, `.position`, `.width`, `.speed`, `.lift`, `.spin` (degrees), `.tumble` (degrees), `.scale` | Float. As with the band effect, the band or front is at position + speed × time, so drive `.position` to place it |
| | `procgeo.regionMotion.drift` | Vector3, the deformer's local space |
| Attribute Band Channel Effect | `procgeo.channelBand.amplitude`, `.position`, `.width`, `.speed` | Float. The band's centre is position + speed × time, so drive `.position` to place the band and leave `.speed` for a steady drift |
| Displacement Channel Effect | `procgeo.channelDisplacement.gain` | Float |
| Path Sample Channel Effect | `procgeo.channelPathSample.gain` | Float |
| Region Activity Channel Effect | `procgeo.channelRegion.gain` | Float |
| Path Clip Player | `procgeo.clip.time`, `.weight`, `.speed` | Float. A value routed to `.time` replaces the player's clock (seconds into the clip), so a curve can scrub the clip; `.weight` 0 is the rest shape |

Deformer and channel effect slots override the component's serialized field
while the component is enabled; disabling it, or `ClearControlOverrides()`,
returns to the serialized value. Routed values never change the scene.
Non-finite values are ignored. Route to the component itself when a GameObject
has two of the same type, as the glow demo does with its two band effects.

Channel effects write per-vertex values for a material to read (glow, masks),
where deformers move the surface. They are described in
[the model importer log](../ModelImporter/Overview.md#m3-channels-2026-12-08).

A *Path Clip Player* plays an animation that came with the geometry (an imported
model's Blender actions) as the shape the deformers add to. Its slots override
its fields in the same way. It is described in
[the same log](../ModelImporter/Overview.md#m4-clip-playback-2026-12-08).

A *Region Motion Deformer* moves the pieces of a model that was authored in
regions (the plates of a shell), each as a rigid piece about its own centre,
and a *Region Activity Channel Effect* gives a material how far each piece has
been moved. Both need geometry hosted with its regions on, and are described
in [the same log](../ModelImporter/Overview.md#m5-regions-2026-12-08).

*Transform Control Slot* writes relative to a **rest pose**. After adding
the component or moving the object by hand, use its context menu *Capture
Rest Pose*; otherwise positions are offsets from the origin.

The route's output kind and type must match the slot exactly. For example,
to drive `transform.scale` from a Vector3, use `transform.scale3`; to fire
`procgeo.impulse.trigger`, route an **event** output.

## 8. Playback, scrubbing and time

| Situation | Smoothing, filters, envelopes, counters |
| --- | --- |
| Playing forward | run normally |
| Paused | hold |
| Playing backwards | hold |
| Seek, loop, scrub jump, reversing direction, graph or clock change | reset to the current input |

Consequences:

- **Seeking is safe.** Scrubbing gives repeatable results and never
  replays a burst of old events.
- **Results don't depend on frame rate.** Envelopes, clocks and filters
  give the same result at 30 or 144 fps.
- **A reset snaps filters.** Right after a seek, Smooth and Attack Release
  start from the current value rather than easing into it.
- **Overlapping clips don't reset.** Clips starting, ending or overlapping
  blend smoothly.

In Edit Mode the target updates whenever Timeline is scrubbed or an
Inspector value changes.

## 9. Using Control Signals from code

### Set values and fire events with Control Inputs

```csharp
ControlInputs inputs = GetComponent<ControlInputs>();
inputs.Define("player.speed", ControlSignalKind.Continuous, ControlValueTypeOption.Float);
inputs.Define("player.jump", ControlSignalKind.Event, ControlValueTypeOption.Vector3);

ControlInputHandle speed = inputs.Resolve("player.speed");   // resolve once
ControlInputHandle jump = inputs.Resolve("player.jump");

inputs.Set(speed, 3.5f);                    // each frame or when it changes
inputs.Trigger(jump, new Vector3(0, 2, 0)); // when it happens
```

### Write your own source

```csharp
public sealed class MySensor : MonoBehaviour, IControlSource
{
    [SerializeField] ControlSignalTarget target;
    static readonly ControlInputDescriptor[] schema =
        { ControlInputDescriptor.Continuous<float>("sensor.level") };
    public ReadOnlySpan<ControlInputDescriptor> Schema => schema;

    ControlSourceBinding binding;
    ControlInputHandle level;

    void OnEnable()  { binding = target.Bind(this); level = binding.GetHandle("sensor.level"); }
    void OnDisable() { binding?.Dispose(); binding = null; }

    void Update()
    {
        binding.BeginFrame();
        binding.SetContinuous(level, ReadSensor());
        target.RequestEvaluation();
    }

    float ReadSensor() => 0f;
}
```

### Read outputs and inputs

```csharp
if (target.TryGetOutput("cube.height", out float height)) { /* ... */ }
if (target.TryGetInputValue("xas.rms", out float rms)) { /* ... */ }
```

### Configure a target

```csharp
target.SetGraph(graph);
target.SetRoutes(new ControlRoute("cube.height", cube, "height"));
target.SetClock(ControlClock.Game);
```

## 10. Demo scenes

Each builder creates its assets and scene under
`Assets/TestScenes/ControlSignalsPhaseN/`. Run it from the menu
*Sonosthesia > Control Signals > Phase N*:

| Menu item | Scene | Shows |
| --- | --- | --- |
| Phase 1 / Create XAS Procedural Mesh Demo | `XasProceduralMesh` | RMS and Lows drive a procedural mesh; each audio peak fires an impulse |
| Phase 2 / Create Hybrid Typed Controls Demo | `HybridTypedControls` | XAS plus two overlapping curve clips drive Vector2, Vector3 and Color outputs |
| Phase 3 / Create Curve Cube Heights Demo | `CurveCubeHeights` | four named curves (one overlapping accent clip) drive cube heights; *Control Inputs* drives a fifth cube from the Inspector |
| Phase 4 / Create Pulse Envelope Demo | `PulseEnvelopeCube` | peaks → envelopes with Max vs Add overlap, a magnitude payload, and an RMS threshold crossing |
| Phase 5 / Create Typed Events Showcase | `TypedEventsShowcase` | blended rotation curves, Vector3 events (use the *Trigger 'showcase.nudge'* button on Control Inputs), RMS crossings through a palette, a blinking clock, and peaks dispatched round-robin across four cubes |

Running a builder again regenerates the scene and its assets, overwriting
any edits. The builders lay out their graphs automatically, so nodes never
overlap and wires never run behind nodes.

## 11. Troubleshooting

| Symptom | Check |
| --- | --- |
| Nothing moves | Target Inspector *Problems*; the route output name matches the graph Output; the Timeline track is bound to the target |
| An input shows *unavailable* | no source provides that name with that type: check spelling, the XAS clip covers the time, the curve track is not muted, the Control Inputs target is set |
| *slot 'x' is unavailable on ...* | the route *Target* lacks a component providing slot `x`, or the slot name is misspelt |
| *output is Event float, slot is Continuous float* | kind mismatch: convert in the graph (Envelope, Hold Payload, Threshold Crossing, ...) |
| Events seem to be missing | Inspector *dropped events*: raise *Event Capacity* in Graph Settings, or thin events with Every Nth / Filter |
| Envelopes cut off | raise *Voices*; stolen voices are counted in the Inspector |
| Values jump after scrubbing | expected: filters reset on seeks (§8) |
| A graph change has no effect | the graph failed to compile; check the Console and the node errors |
| A new curve channel does nothing | the Curve clip Inspector warns if no graph input has that name or type; add the Input node, or use **Add From Graph** |
| The Curves view shows `Slot NN`, not channel names | expected (§5.2); the clip Inspector shows which slot belongs to which channel |
| An XAS clip draws nothing | the analysis asset's *Mode* is `Off`, or its status shows the file is missing |

## 12. Limits

| Limit | Value |
| --- | --- |
| Ports on N-port nodes | 16 |
| Events per port per frame | 8 by default, up to 32 |
| Queued events per source between evaluations | 64 (Control Inputs: 32) |
| Envelope voices per node | 64 |
| Curve slots per Control Curve clip | 64 (free count shown in the clip Inspector) |
| XAS preview cache (editor) | 32 MB, least recently used dropped first |
| Operations per graph | 4096 |
