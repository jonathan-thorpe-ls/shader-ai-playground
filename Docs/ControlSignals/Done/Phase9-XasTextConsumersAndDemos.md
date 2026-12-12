# Control Signals Phase 9 - Text, Consumers and XAS Demo Scenes

## Status

Plan for Control Signals Phase 9 in the
[Control Signals Framework](../Overview.md). Written 2026-12-11.
**Implemented** on 2026-12-11, uncommitted on `dev`: M0 to M7. Section 17
has the results, the deviations from this plan and what was not
verified. The plan text above §17 is left as written.

It follows [Phase 7](Phase7-XasV2ReaderAndTimeAwareSignals.md) (the XAS
version 2 reader, requests and nodes) and
[Phase 8](Phase8-XasSubsetFiles.md) (subsets). Read `Design.md` §9.4, §10,
§12.1 and §15, `Manual.md` §4, §5.2 and §7, and
`ReactiveGeometry/AGENTS.md` before starting: this plan names their types
and follows their rules without repeating them.

The decisions of §16 were not confirmed by the owner. The build took the
recommended answer to each. The owner left out the preset nodes (gap 2),
which stay in `FUTURE.md` §2.

## 1. Objective

An XAS version 2 file of a real track holds 46 streams, about 176 signals:
stem levels and bands, onsets, musical time, drum hits and patterns, bass
and melody notes, sections, roles, phrases, drops, builds, key, chords,
chroma, mood, timbre and accents (`docs/Signals.md` in
`sonosthesia-audio-pipeline`). Phase 7 made every one of them reachable
from a graph. Three gaps remain between that and a scene that uses them:

| Gap | What is missing |
| --- | --- |
| 1. Text | The graph carries numbers only. A section letter, a role, a chord name, a key or a drum pattern cannot reach the scene as text, and a number cannot be shown as a label |
| 2. Naming | Every XAS 2 node is generic and takes typed names (`structure.sections`, `cluster`). Nothing in the node menu is shaped like "chord" or "kick" |
| 3. Consumers | Slots exist for transforms, the URP Lit colour and ProcGeo. There is nothing for text, lights, material properties, rigid bodies, force fields, wind, particles, gravity or cloth |

This phase closes gaps 1 and 3 and leaves gap 2 alone:

1. **Text reaches the scene** (gap 1): labels of the playing file shown in
   a text component, and graph outputs formatted as text.
2. **Consumers for light, materials and physics** (gap 3): eight slot
   components.
3. **Three additions to the XAS 2 requests** that the demos need and that
   are not a matter of naming: a value that glides between records, a wide
   signal as several outputs, and stable numbers for labels.
4. **Demo scenes** that show what a file holds with labels, simple
   objects, scale and colour (nine scenes), and scenes where the file
   drives forces, pulses, wind, gravity and particles (seven scenes).

Not in this phase: preset nodes with dropdowns (gap 2, now in
[FUTURE.md](../Backlog.md) §2), a text type in the graph, word-by-word lyrics,
and anything in §12.

## 2. What exists and what this phase adds

Identifiers (N, S, D, P) are used throughout the plan.

| ID | Item | State |
| --- | --- | --- |
| N10 | **XAS Glide** node and `glide` request | new (§4.1) |
| N11 | **XAS Elements** node and the `span` key | new (§4.2) |
| N12 | **Label Map** option and the `map.*` keys | new (§4.3) |
| S1 | **XAS Label Text**, **XAS Metadata Text** components | new (§5) |
| S2 | **Text Value Control Slot** | new (§6.1) |
| S3 | **Light Control Slot**, **Material Property Control Slot** | new (§6.2) |
| S4 | **Rigidbody Control Slot** | new (§7.1) |
| S5 | **Control Force Field** | new (§7.2) |
| S6 | **Wind Zone Control Slot** | new (§7.3) |
| S7 | **Particle System Control Slot** | new (§7.4) |
| S8 | **Physics World Control Slot**, **Cloth Control Slot** | new (§7.5) |
| D0 to D8 | Display scenes | new (§9) |
| P1 to P7 | Physics scenes | new (§10) |
| | The ten XAS 2 nodes, the graph nodes of `Manual.md` §4, the slots of `Manual.md` §7 | exist; the demos use them as they are |

N1 to N9 of the proposal that led to this plan were the preset nodes.
They are gap 2 and are not built.

## 3. Decisions

| Topic | Decision | Reason |
| --- | --- | --- |
| Where text lives | Outside the graph. A component reads the label of a record from the file the track is playing; a slot formats a number | A text type in the graph changes the value types, the compiled format, every generic op and the executor. Labels are per file and change a few times a minute: a component is enough. `FUTURE.md` §3 already planned lyrics this way |
| How a text component finds the file | The XAS 2 track mixer publishes its playhead (the analysis and the source time of its leading clip). A component finds the mixer through the bindings of its `ControlSignalTarget` and the track's namespace | No second track, no duplicated clip, and the text follows clip-in, speed and clip changes as the graph does |
| Text and allocation | A text component allocates when the text it shows changes, and never otherwise | A new string is a new object. Invariant 2 covers `Evaluate`, aggregation and route writes of values; this is the one scoped exception and §13 tests its boundary |
| New requests | `glide`, `span` and `map.*` are Unity additions. They are not in the pipeline's specification and have no conformance cases | They are pure functions of the time over data the reader already gives, tested here against direct reader calls (§13). §15 lists the follow-up in the pipeline |
| Assemblies | New slots go in a new assembly `Sonosthesia.Signals.Slots.Runtime` (`com.sonosthesia.signals/Runtime/Slots`), which references `Unity.TextMeshPro`. XAS text components go in `Sonosthesia.Signals.Xas.Text.Runtime` (`com.sonosthesia.signals.xas/Runtime/V2/Text`) | `Sonosthesia.Signals.Runtime` keeps its empty reference list (invariant 7 in spirit): a project without TextMesh Pro or without the physics module loses the slots assembly, not the core |
| Physics timing | Slots store what the target writes in `LateUpdate` and apply forces in `FixedUpdate`. A continuous force that was not written in the current or the previous frame is not applied. Events apply once, at the next physics step, and their time offset within the frame is dropped | Physics steps at its own rate. A force must stop when the Timeline stops. A sub-frame offset means nothing to a fixed step |
| Edit Mode | Text, light and material slots work while scrubbing. Force, impulse, burst, gravity and cloth slots do nothing outside Play Mode | Physics does not simulate in Edit Mode, and `Physics.gravity` written in Edit Mode would change the project settings |
| The demo track | Demo scenes D1 to D8 and P1 to P7 play a real track with its audio, copied from `../../music` into a folder that git ignores. D0 plays the committed conformance fixture | The fixture is synthetic: no stems, no mood, no chroma, no key, an 8-band spectrum, other signal names (§8.1). Real tracks are never committed (`AGENTS.md`). §16 row 1 has the alternative |
| One Timeline | All Phase 9 scenes that play the demo track share one Timeline asset. Each scene's director binds it to that scene's target and Audio Source | Bindings live on the director, so one asset serves every scene, and one selection file covers them all |
| Rest values | `light.intensity`, `light.range` and the particle multipliers scale the value the component had when it was captured. Colours, wind, gravity and cloth accelerations are absolute | A 0 to 1 signal should dim an authored light without knowing its intensity. A colour or a wind strength has no useful rest value |

## 4. Requests and nodes

All three follow the recipe *New XAS 2 request or node* of `AGENTS.md`:
`Xas2Request` (`ToName` and `TryParse` round-trip, `CollectSignals`),
`Xas2Sampler`, a function of the time, the node in `Xas2Nodes.cs`, the
scrub-exactness and allocation tests of `Xas2SourceTests`, `Manual.md` §4.

### 4.1 N10: XAS Glide

**Why.** A segment's value steps at each boundary. A colour per section, a
hue per chord or a height per note needs to move from one value to the
next over a chosen time, ending on the boundary because the file knows
when it comes. The Phase 7 demo builds this from seven nodes
(`ControlSignalsPhase7DemoBuilder.CreateGraph`, "section colours that
blend early"). A wrapped value (a chord root 0 to 11, a place on the
circle of fifths 0 to 1) must also go the short way round.

**Definition.** Over the records of a filtered stream inside the clip's
range, in start order, with `v[i]` the attribute of record `i` and `b[i]`
its start:

- The value of record `i` holds from `b[i]` to `b[i+1]`. Before the first
  record it is `v[first]`; after the last it is `v[last]`. Ends of
  segments play no part, so a gap between two segments holds the earlier
  value.
- The glide into record `i` runs over `[g, e]`, with `L` the *Length*
  measured at `b[i]` (a musical length through the position signal, as
  `Xas2Envelope.Measure` does):

  | Placement | Window | Clamp |
  | --- | --- | --- |
  | `before` (default) | `[b[i] − L, b[i]]` | `g ≥ b[i−1]` |
  | `centre` | `[b[i] − L/2, b[i] + L/2]` | `g ≥ (b[i−1] + b[i]) / 2`, `e ≤ (b[i] + b[i+1]) / 2` |
  | `after` | `[b[i], b[i] + L]` | `e ≤ b[i+1]` |

  The clamps keep two glides from overlapping, so the result depends on
  the time alone.
- Inside a glide: `from = v[i−1]`, `to = v[i]`,
  `mix = Xas2Ops.Rise((t − g) / (e − g), curve)`. Outside any glide:
  `from = to =` the held value, `mix = 0`.
- `value = from + (to − from) × mix`. With `wrap = w > 0`: the difference
  is taken the short way, `d = mod(to − from + w/2, w) − w/2`, and
  `value = mod(from + d × mix, w)`.
- An empty view gives 0 for every part.

**Request.** `op=glide`. Keys, in canonical order after the filter keys:

| Key | Values | Default (left out of the name) |
| --- | --- | --- |
| `attr` | attribute, `@label`, `@channel` | none: required |
| `length` | duration | `0.25 s` |
| `curve` | the `Xas2Curve` names | `easeinout` |
| `place` | `before`, `centre`, `after` | `before` |
| `wrap` | number above 0 | absent: no wrap |
| `part` | `value`, `from`, `to`, `mix` | `value` |
| `map.*`, `mapelse` | §4.3, only with `attr=@label` | absent |

Float only. `CollectSignals` adds the position signal of a musical
`length`. Seconds are Timeline seconds: scale by the clip speed at bind,
as `Xas2Sampler.Scaled` does.

**Code.**

- `Xas2Glide` in `com.sonosthesia.xas/Runtime/V2/Xas2Glide.cs`, beside
  `Xas2Window` and `Xas2Envelope` and on their pattern: built once per
  sampler (it allocates two `double[]` of window starts and ends and takes
  a `float[]` of values per position, so that label maps and attribute
  kinds stay in the sampler), evaluated with a cursor and no allocation.
  A header comment says it is not in the pipeline's specification.
- `Xas2RequestOp.Glide = 18` (append: `OpNames` is indexed by the enum),
  the fields `Placement`, `Wrap`, `Part` on `Xas2Request`; `Length` and
  `Curve` are reused from approach, with their own defaults for this op.
- `Xas2Sampler`: bind (attribute, musical unit check with `MissingUnit`),
  evaluate.
- `Xas2GlideNode : Xas2EventNode`, title **XAS Glide**, default stream
  `structure.sections`. Options: the filter, *Value* [`intensity`],
  *Label Map*, *Length* [`1 beat`], *Curve* [Ease In Out], *Placement*
  [Before], *Wrap* [0]. Outputs `Value`, `From`, `To`, `Mix`, all
  `ControlCombine.Last`.

**Use.** `Value` for a quantity (intensity, pitch, velocity, a hue with
*Wrap*). `From`, `To` and `Mix` for a category: `From` and `To` into two
*Select N* of colours, `Mix` into *Lerp*, so that going from section A to
section C does not pass through the colour of B.

### 4.2 N11: XAS Elements

**Why.** `harmony.chroma` has 12 values per frame and `mix.spectrum` 24.
Today each element takes its own XAS Value node with a typed *Element*.

**Node.** `Xas2ElementsNode : Xas2Node`, title **XAS Elements**. Options:
*Signal* [`harmony.chroma`], *First* [0], *Count* [12] (1 to 16, as the
N-port nodes), *Group* [1], *Mode* (Raw or Normalised), *Offset*,
*Combine*. Outputs `Out 0` to `Out <Count − 1>` (the names do not change
with *First*, so wires survive). Output `k` is a plain value request with
`element = First + k × Group`, and with `span = Group` when *Group* is
above 1. `Ports` is built from the options; the base class already asks
for it on every use.

**Request.** One new key on the value operation: `span=<n>`, `n ≥ 2`: the
mean of `n` consecutive elements from `element`. Float only, not with
`mode=circle`. The sampler fails with *'x' has N elements; elements a to
b do not exist* when the span runs past the dimension.

With *Group* 1 the node needs no new request at all: two nodes with
*First* 0 and 12 give the 24 spectrum bands, and one with *Count* 8,
*Group* 3 gives them as 8.

### 4.3 N12: Label Map

**Why.** `@label` gives a label's index in one file's label table. The
tables differ per file (the roles of a real track are `intro, main, peak,
break, build, outro`; the fixture has `intro, peak, break, outro`), and
`structure.roles`, `beat.feel` and `drums.patterns` carry no attribute
that means the same in every file.

**Request.** Keys `map.<label>=<number>`, written in ordinal order of the
label, and `mapelse=<number>` (default −1, left out). They apply to every
operation that reads `attr=@label`: trigger, previous, next, current,
active, glide. The value of a record is the number mapped to its label,
or `mapelse`. A label in the map that the stream does not have is not an
error: a map is a vocabulary, wider than one file. `map.*` without
`attr=@label` is a parse error. `ControlRequestName` already escapes
`% ; = |`, so labels such as `C# minor` and `7/8 2+2+3` are safe in a key.

**Sampler.** At bind, a `float[]` indexed by label index, filled with
`mapelse` and then with the mapped numbers. `AttributeOf` reads it when
the attribute is `@label` and a map is present.

**Nodes.** An option *Label Map* on XAS Events, XAS Segment and XAS
Glide: `intro=0, main=1, peak=2, *=-1`. Empty keeps today's behaviour.
The option needs *Value* to be `@label`; otherwise the node shows an
error.

**To check while here.** The tooltip of *Previous Value* on XAS Segment
says "the segment before the current one". `Xas2Sampler.Previous(t)` is
the last record that starts at or before `t` (Phase 7 §8), which inside
a segment is the current one. Confirm with a test, then correct the
tooltip and `Manual.md`, or the behaviour, whichever the owner means.

## 5. Text from the file (S1)

### 5.1 The playhead

`Xas2TrackMixerBehaviour` gains, set in `ProcessFrame` without
allocation and cleared in `OnGraphStop`:

```csharp
public readonly struct Xas2Playhead
{
    public readonly Xas2Analysis Analysis;
    public readonly Xas2File File;
    public readonly double SourceTime;    // seconds into the file
    public readonly Xas2ClipRange Range;
}

public bool TryGetPlayhead(out Xas2Playhead playhead);
public static Xas2TrackMixerBehaviour Find(ControlSignalTarget target, string signalNamespace);
```

The playhead is that of the **leading clip**: the last input with a
weight above 0, the clip `ControlCombine.Last` takes. `Find` walks
`target.BindingCount` and `GetBinding(i).Source` and compares
`Namespace`; it allocates nothing and is cheap enough to call every
frame, which matters because Timeline rebuilds its graph, and with it
the mixer, often in Edit Mode.

### 5.2 `Xas2TextQuery`

A plain class in `com.sonosthesia.signals.xas/Runtime/V2`, with no
TextMesh Pro and no `MonoBehaviour`, so tests and later consumers (UI
Toolkit, lyrics) share it.

```csharp
public enum Xas2TextWhich { Current, Latest, Next, Previous }

public sealed class Xas2TextQuery
{
    public static Xas2TextQuery Create(Xas2File file, Xas2ClipRange range, string stream,
        string[] channels, string[] labels, KeyValuePair<string, float>[] minimums,
        Xas2TextWhich which, Xas2Duration lead, string format, out string problem);
    public int PositionAt(double sourceTime);   // in the view, or -1; no allocation
    public string TextAt(int position);         // allocates: call when the position changes
}
```

| Which | Record |
| --- | --- |
| `Current` | the last record started at or before the time that has not ended: the segment the playhead is in, or a note still sounding |
| `Latest` | the last record started at or before the time, ended or not: the hit that just happened |
| `Next` | the first record that starts after the time |
| `Previous` | the record before `Latest` |

The range limits records as it does for requests (points that start
inside it; for segments also the one running at its start). *Lead* reads
the stream that much ahead of the playhead, so a line can appear a
little before it is sung.

**Format.** Parsed once into literal and token parts. Tokens:

| Token | Gives |
| --- | --- |
| `{label}`, `{channel}` | the record's label or channel name |
| `{number}`, `{count}` | its place among the records the filter and the range keep, from 1, and how many there are |
| `{start}`, `{duration}` | seconds |
| `{<attribute>}` | an attribute of the stream |

A numeric token takes a .NET format after a colon: `{bars:0}`,
`{duration:0.0}`. An unknown token is a problem (*'structure.sections'
has no attribute 'x' (it has: ...)*), worded like the sampler's. Numbers
are formatted with the invariant culture.

Move the filter text parsing (`List`, `TryMinimums`) from `Xas2Node`
(Editor) to a runtime static class, `Xas2FilterText`, and call it from
both.

### 5.3 Components

In `com.sonosthesia.signals.xas/Runtime/V2/Text`, assembly
`Sonosthesia.Signals.Xas.Text.Runtime`, one `MonoBehaviour` per file,
`[ExecuteAlways]`, `[DefaultExecutionOrder(1100)]` (after the target at
1000), updated in `LateUpdate`.

**`Xas2TextBehaviour`** (abstract base). Fields: *Target*
(`ControlSignalTarget`), *Source* [`xas`], *Text* (`TMP_Text`, default
the one on the GameObject), *Empty Text* [empty]. Each update: find the
mixer, take the playhead; when the file, the range or the fields changed,
build the query again (setup, allocates); ask the subclass for a key
(an `int`); when the key differs from the last one, set the text. With no
mixer or no playing clip the text is *Empty Text*. A problem is kept in a
`Problem` property and sent once to `target.ReportProblem`.

**`Xas2LabelText`**, menu *Sonosthesia > XAS Label Text*. Fields:
*Stream* [`structure.sections`], *Channel*, *Label*, *Minimums* (as on
the nodes), *Which* [Current], *Lead*, *Format* [`{label}`]. The key is
`PositionAt`.

**`Xas2MetadataText`**, menu *Sonosthesia > XAS Metadata Text*. Fields:
*Key* [`harmony.key`], *Format* [`{0}`]. Reads `Catalogue.Metadata.Path`:
a string, a number or flag, or a list joined with `, `. An object or a
missing path is a problem. The key is constant per file.

`vocals.lines` is a segment stream whose label is the text, so XAS Label
Text on it shows lyrics line by line. No track in `../../music` has
lyrics, so this is tested by the query's unit tests on a stream of the
fixture and not shown in a demo.

### 5.4 Inspectors

`Editor/V2/Xas2TextEditors.cs`: a custom editor for each component, built
with UI Toolkit like the other Phase 7 Inspectors. It shows the fields,
the text now shown, the problem as a help box, and beside *Stream* a
menu of the event streams of the playing file (through the playhead)
with their labels and attributes in the tooltip, as `Xas2CatalogueView`
lists them. Check them by building them from code: capturing an
Inspector has crashed the Editor (`AGENTS.md`).

## 6. Text, light and material slots

All in `com.sonosthesia.signals/Runtime/Slots`, assembly
`Sonosthesia.Signals.Slots.Runtime`, one `MonoBehaviour` per file, on the
recipe *New slot component* (`Design.md` §15.4): a static
`ControlSlotDefinition[]`, handles as indices, non-finite values
ignored, a row per slot in `Manual.md` §7.

### 6.1 S2: Text Value Control Slot

`TextValueControlSlot`, `[ExecuteAlways]`, order 1100.

| Slot | Type | Meaning |
| --- | --- | --- |
| `text.value`, `text.value1`, `text.value2`, `text.value3` | Float | arguments 0 to 3 of *Format* |
| `text.color` | Color | the text colour |
| `text.alpha` | Float | the text's alpha, 0 to 1 |

Fields: *Text*, *Format* [`{0}`] (a .NET composite format:
`bar {0} · beat {1} · {2:0} BPM`), and per argument *Mode*, *Step* and
*Add*:

| Mode | Shows |
| --- | --- |
| Number | the value rounded to a multiple of *Step* [0.1], through the format item |
| Integer | `floor(value + Add)`: *Add* 1 turns an index from 0 into a count from 1 |
| Note Name | a MIDI note as `F#3` (60 is C4), rounded to the semitone |
| Pitch Class | 0 to 11 as `C` to `B`; below 0 as `–` |
| Time | seconds as `m:ss` |

`Write` reduces the value to what would be displayed (an `int` or a
`long` per argument) and sets a dirty flag when that differs from the
last frame. `LateUpdate` formats once when dirty. A value that changes
below *Step* therefore formats nothing and allocates nothing.

### 6.2 S3: Light and Material Property

**`LightControlSlot`**, `[ExecuteAlways]`.

| Slot | Type | Meaning |
| --- | --- | --- |
| `light.intensity` | Float | × the rest intensity |
| `light.range` | Float | × the rest range |
| `light.color` | Color | the colour |

Rest values are serialized fields with a *Capture Rest* context menu and
a `Configure(Light)` for builders, as `TransformControlSlot` has, so a
scene saved while a value was routed does not drift.

**`MaterialPropertyControlSlot`**, `[ExecuteAlways]`. Fields: *Renderer*,
*Material Index*, and a list of entries: *Name*, *Property*
(`_EmissionColor`), *Type* (Float, Color or Vector), *Gain* [1]. Each
entry is a slot `material.<Name>` of its type (Vector is a Vector3).
The slot table is built from the entries in `OnEnable` and `OnValidate`
(setup: names hashed once), and on the first write in Edit Mode, as
`UrpLitColorControlSlot` does. Values go through a
`MaterialPropertyBlock`. A property the material lacks is a warning at
rebuild, as there. *Gain* multiplies a colour for HDR emission; the
material needs its emission keyword on, which the demo builders set.

`UrpLitColorControlSlot` stays as it is.

## 7. Physics slots

Same assembly and recipe as §6. Every component here follows the timing
and Edit Mode decisions of §3. API names below are those of Unity
6000.0; spike K1 (§11) confirms each against 6000.6 before M4 starts.

A shared helper, `ControlFreshness`, holds the frame of the last write
and answers `IsFresh` (written in `Time.frameCount` or the frame
before).

### 7.1 S4: Rigidbody Control Slot

Fields: *Body*, *Space* (World or Local), *Direction* [up], *Axis* [up],
*Impulse Scale* [1], *Scale By Payload* [on].

| Slot | Kind, type | Effect |
| --- | --- | --- |
| `rigidbody.force` | continuous Vector3 | `AddForce`, `ForceMode.Force`, each fixed step while fresh |
| `rigidbody.torque` | continuous Vector3 | `AddTorque` likewise |
| `rigidbody.thrust` | continuous Float | a force of that size along *Direction*: most XAS values are floats |
| `rigidbody.impulse` | event Vector3 | `AddForce`, `ForceMode.Impulse` |
| `rigidbody.kick` | event Float | an impulse along *Direction* of *Impulse Scale*, × the payload when *Scale By Payload* is on |
| `rigidbody.spin` | event Float | a torque impulse about *Axis*, likewise |

### 7.2 S5: Control Force Field

A component with slots, not a slot on an existing component:
`ControlForceField`. It acts on every `Rigidbody` with a collider inside
a sphere around its transform.

Fields: *Shape* (Radial: away from the centre, negative strengths
attract; Directional: along the transform's forward; Vortex: around its
up), *Radius*, *Falloff* (None, Linear, Inverse Square), *Force Mode*
[Acceleration, so bodies of different mass move alike], *Layers*,
*Maximum Bodies* [64], *Pulse Scale* [1], *Upwards* [0] (the
`upwardsModifier` of a radial pulse).

| Slot | Kind, type | Effect |
| --- | --- | --- |
| `field.strength` | continuous Float | the force at the centre, each fixed step while fresh |
| `field.radius` | continuous Float | × *Radius* |
| `field.direction` | continuous Vector3 | replaces the forward of a Directional field (world space; zero is ignored) |
| `field.pulse` | event Float | one impulse to every body in range, `ForceMode.VelocityChange`, payload × *Pulse Scale*; Radial uses `AddExplosionForce` |

Bodies are found with `Physics.OverlapSphereNonAlloc` into a
`Collider[]` allocated once; a body with several colliders is acted on
once (a preallocated array of instance ids, searched linearly). More
bodies than *Maximum Bodies* is reported once as a warning. A gizmo
draws the radius.

### 7.3 S6: Wind Zone Control Slot

| Slot | Type | Sets |
| --- | --- | --- |
| `wind.main`, `wind.turbulence`, `wind.pulseMagnitude`, `wind.pulseFrequency` | Float | the `WindZone` property of that name |
| `wind.direction` | Vector3 | the zone's forward (world; zero ignored) |
| `wind.yaw` | Float | degrees about Y from the rest rotation |

A Wind Zone moves particle systems that have *External Forces* on, and
terrain trees. It does not move rigid bodies or cloth: the wind scene
routes the same wind to a Control Force Field and to Cloth Control Slots
(§10).

### 7.4 S7: Particle System Control Slot

| Slot | Kind, type | Sets |
| --- | --- | --- |
| `particles.rate` | continuous Float | × the rest emission rate over time |
| `particles.speed`, `particles.size`, `particles.lifetime` | continuous Float | × the rest start speed, size, lifetime |
| `particles.color` | continuous Color | the start colour |
| `particles.burst` | event Float | `Emit(round(payload × Burst Count))`; Play Mode only |

Module structs are written through their multiplier properties, which
allocates nothing.

### 7.5 S8: Physics World and Cloth

**`PhysicsWorldControlSlot`.** `physics.gravity` (Vector3, absolute) and
`physics.gravityScale` (Float, × the gravity found on enable). Play Mode
only. `OnDisable` restores the gravity it found. A second enabled
instance logs a warning and does nothing.

**`ClothControlSlot`.** `cloth.externalAcceleration` and
`cloth.randomAcceleration` (Vector3). Play Mode only; restores on
disable.

## 8. Demo infrastructure

### 8.1 Files

| File | Use | Committed |
| --- | --- | --- |
| Conformance fixture, `Assets/TestScenes/ControlSignalsPhase7/Conformance.xas` (imported there by the Phase 7 builder) | D0, and every unit test | yes |
| Demo track, `Assets/TestScenes/ControlSignalsPhase9/Track/DemoTrack.xas` and `DemoTrack.<ext>` (audio) | D1 to D8, P1 to P7 | no: `Track/` and `Track.meta` go in `ReactiveGeometry/.gitignore` |

What the fixture holds, which decides what D0 and the unit tests can
use (41.5 s, profile `conformance`, no stems):

| Kind | Signals |
| --- | --- |
| Continuous | `mix.loudness`, `mix.peak`, `mix.centroid`, `mix.flatness`, `director.tension`, `bar.phase`, `harmony.key` (a number here, not segments), `mix.spectrum` (8 elements), `timbre.position` (3), `test.colour` (4), `test.vector` (2), `test.angle`, the positions and tempos, 28 `baked.*` |
| Events | `drums.hits` (kick, snare, hat; `velocity`, `weight`), `mix.onsets` (four channels), `bass.notes` (`pitch`, `velocity`), `director.accents` (`level`, `strength`), `bar.bars` (labels `4/4`, `3/4`), `beat.beats`, `pulse.pulses`, `structure.drops`, `layers.active` (channels `drums`, `bass`) |
| Segments with labels | `structure.sections` (A, B, C; `cluster`, `occurrence`, `intensity`, `bars`, `bar`), `structure.roles` (intro, peak, break, outro), `structure.phrases`, `harmony.chords` (C, Am, F, G; `root`, `major`) |

It has no stem signals, mood, chroma, `harmony.fifths`, key segments,
builds, drum patterns or melody. That is why the other scenes need a
real track.

**`Phase9DemoTrack`** (`Assets/Editor/Phase9`):

- *Sonosthesia > Control Signals > Phase 9 > Import Demo Track (Anubis)*
  copies `../../music/Anubis/Anubis.xas` and `Anubis.mp3`;
  *Import Demo Track...* asks for a `.xas` and takes the audio file of
  the same name beside it (mp3, wav or ogg). The folder is
  `XAS2_MEASUREMENT_FOLDER` when set, else `../../music`, as
  `Xas2CostMeasurements` finds it.
- Both files are copied under fixed names, and their `.meta` files are
  written first with **fixed GUIDs** (`fileFormatVersion: 2` and `guid:`;
  Unity fills in the rest on import). The Timeline and scenes then refer
  to the same GUIDs on every machine, whatever track was imported, and a
  rebuild does not rewrite references. Spike K5 confirms this.
- `Load()` returns the analysis and the audio clip, or throws *Import a
  demo track first (menu ...)*.
- `Has(signal)`, `Stems`, `Labels(stream)` read the catalogue. Builders
  ask before adding a chain, so a generated graph never asks the track
  it was built for something it lacks, and `target.Problems` is empty.
  What a builder leaves out is logged once.

**The shared Timeline**, `ControlSignalsPhase9/DemoTimeline.playable`:
an XAS 2 track with one clip of the whole analysis, and an Audio track
with the audio clip. Each scene's director binds the first to the
scene's target and the second to its Audio Source. Spike K3 decides the
director's update mode.

### 8.2 The kit

`Phase9DemoKit` (`Assets/Editor/Phase9`), on top of
`ControlSignalsDemoUtility`. Builders are data: they call the kit and
never place a graph node by hand (`ControlGraphLayout.Apply` through
`Compile`, as now).

| Helper | Makes |
| --- | --- |
| `Stage(title, caption)` | camera, light, floor, a title and a caption that says what drives what, the target, the director, the Audio Source |
| `Label(text, position, size)` | a world-space `TextMeshPro` |
| `StreamLabel(...)`, `MetadataLabel(...)` | a label with XAS Label Text or XAS Metadata Text |
| `ValueLabel(format, outputs...)` | a label with a Text Value slot and its routes |
| `Bar(name, position)`, `Meter(...)` | a cube with `TransformHeightControlSlot`; a horizontal bar on `transform.scale3` |
| `Lamp(name, position, colour)` | a sphere with a Material Property slot on its emission |
| `Body(...)`, `Pile(count, ...)` | rigid bodies with colliders, laid out without overlap from a fixed seed |
| `Route(output, component, slot)` | collected and given to the target at the end |
| `Normalised(signal)`, `Windowed(signal, width)`, `Punch(stream, label, decay, scaleBy)`, `ToOutput(node, port, name)`, `Height(node, port, name)` | the usual chains: XAS Value or XAS Window normalised, XAS Envelope, an Output, a Remap into a height |

Move `ImportFixture` from the Phase 7 builder to
`ControlSignalsDemoUtility` so that D0 uses the same asset.

**Layout of what is generated:**

```text
Assets/Editor/Phase9/                    Phase9DemoTrack, Phase9DemoKit, one builder per scene
Assets/TestScenes/ControlSignalsPhase9/
    Track/                               git-ignored
    DemoTimeline.playable
    Display/00_FixtureShowcase.unity ... 08_Notes.unity, each with its .controlgraph and materials
    Physics/01_KickShockwave.unity ... 07_ProcGeoMembrane.unity, likewise
```

Menus: *Phase 9 > Display > 0 Fixture Showcase* ... *8 Notes*,
*Phase 9 > Physics > 1 Kick Shockwave* ... *7 ProcGeo Membrane*,
*Phase 9 > Create All*.

## 9. Display scenes

Every scene scrubs in Edit Mode and shows the same picture as when
playing, except where a node with memory is named. Each element has a
static label beside it that names its signal. Signal names are those of
a real track (`docs/Signals.md`); "per stem" and "per class" mean one
element for each name the track's catalogue lists.

### D0 Fixture Showcase (committed, on the conformance fixture)

The scene the tests assert exactly (§13). One of each new thing:

| Element | Reads | Drives |
| --- | --- | --- |
| Section label | XAS Label Text, `structure.sections`, `Section {label} · {bars:0} bars` | text |
| Next section label | the same, *Which* Next, `next: {label}` | text |
| Chord label | XAS Label Text, `harmony.chords` | text |
| Title label | XAS Metadata Text, `title` | text |
| Bar and beat label | XAS Segment `bar.bars` *Value* `number`; XAS Events `beat.beats` *Value* `index`, Previous Value | Text Value, `bar {0} · beat {1}`, Integer, *Add* 1 on the beat |
| Bass note label | XAS Events `bass.notes` *Value* `pitch`, Previous Value | Text Value, Note Name |
| Section block | XAS Glide `structure.sections`, `cluster`, 2 bars: From and To into two Select N of colours, Mix into Lerp | `material.color` |
| Chord sphere | XAS Glide `harmony.chords`, `root`, 1 beat, *Wrap* 12 → ÷ 12 → From HSV | Material Property `material.emission` |
| Role block | XAS Segment `structure.roles`, `@label`, *Label Map* `intro=0, peak=1, break=2, outro=3` → Select N | `material.color` |
| 8 spectrum bars | XAS Elements `mix.spectrum`, Count 8, Normalised | heights |
| Timbre point | XAS Value `timbre.position`, Vector3 | `transform.position` |
| Kick lamp | XAS Envelope `drums.hits` kick | Light slot `light.intensity` |

### D1 Structure

| Element | Reads | Drives |
| --- | --- | --- |
| Labels | XAS Label Text: `structure.sections` (`Section {label} · time {occurrence:0} · {bars:0} bars`), the same with Next, `structure.roles`; XAS Metadata Text `structure.form` | text |
| Phrase and bar label | XAS Segment `structure.phrases` `index`; `bar.bars` `number` | Text Value `phrase {0} · bar {1}` |
| Section block | XAS Glide, `cluster`, 2 bars, From, To, Mix as in D0 | colour |
| Intensity column | XAS Glide, `intensity`, 1 bar, Value | height |
| Progress meter | XAS Segment Progress | `transform.scale3` |
| Bars-left label | XAS Segment Remaining, *Unit* Bar → Quantise, Ceiling | Text Value `{0} bars left` |
| Role block | XAS Segment `structure.roles`, `@label`, *Label Map* of the six roles → Select N | colour |
| Drop column and label | XAS Approach `structure.drops`, 4 bars; XAS Events Until, *Unit* Bar | height; `drop in {0:0.0} bars` |
| Build lamp and meter | XAS Segment `structure.builds`: Active, Progress | emission; meter |
| Novelty bar | XAS Value `structure.novelty` | height |

### D2 Musical Time

| Element | Reads | Drives |
| --- | --- | --- |
| Label | `bar.bars` `number`; `beat.beats` `index` (Previous Value); XAS Musical Time Beat Tempo | Text Value `bar {0} · beat {1} · {2:0} BPM` |
| Metre and feel labels | XAS Label Text `bar.bars`, `beat.feel` | text |
| Metronome arm | Beat Position → Phase, Rate 0.5 → Sin → From Euler | `transform.rotation` |
| Four beat lamps | XAS Envelope `beat.beats` into Switch N (Count 4, Rest reset), Index from the beat's `index` | emission |
| Downbeat flash | XAS Envelope `beat.beats`, *Minimums* `weight=3` | Light slot |
| Bar hand | Bar Position → Fract → × 360 → From Euler | rotation |
| Phrase and section meters | Phrase Position, Section Position → Fract | meters |
| Confidence bars | XAS Value `pulse.confidence`, `beat.confidence`, `bar.confidence` | heights |
| Sixteenth ticker | Beat Position → Grid Trigger 0.25 → Envelope (memory: not exact when scrubbed) | height |

### D3 Harmony

| Element | Reads | Drives |
| --- | --- | --- |
| 12 chroma spheres, placed in fifths order (pitch class `p` at turn `7p mod 12 / 12`) | XAS Elements `harmony.chroma`, Count 12 | `transform.scale` |
| Labels | XAS Label Text `harmony.chords`, the same with Next (`→ {label}`), `harmony.key`; XAS Metadata Text `harmony.key` | text |
| Bass label | XAS Segment `harmony.chords` `bass` | Text Value, Pitch Class |
| Pointer on the circle | XAS Value `harmony.fifths`, Circle → Split → Compose (X, 0, Y) → Scale | `transform.position` |
| Centre sphere | XAS Glide `harmony.chords`, `fifths`, 1 beat, *Wrap* 1, *Minimums* `root=0` → hue; `harmony.majorness` → saturation; From HSV | emission |
| Chord flash | XAS Envelope `harmony.chords` | Light slot |
| Bars | XAS Value `harmony.majorness`, `harmony.tension`, `harmony.clarity` | heights |
| Rate label | XAS Value `harmony.rate` | Text Value `{0:0} changes per bar` |

### D4 Mood and Direction

| Element | Reads | Drives |
| --- | --- | --- |
| Plane with four static axis labels; marker | XAS Value `mood.valence` (X), `mood.arousal` (Y) → Compose | `transform.position` |
| Ghost marker: where the mood will be | the same with *Offset* `4 bars` | position |
| Labels | the two values | Text Value `arousal {0:+0.00;-0.00}` |
| Wire cube with a point | XAS Value `timbre.position`, Vector3 → position; the same as Color | position; colour |
| Tension bars | `director.tension`, `harmony.tension`, `mix.roughness` | heights |
| Five accent lamps | lamp L: XAS Envelope `director.accents`, *Minimums* `level=L` | emission |
| Strong-accent count | XAS Events `director.accents`, `level=4`, Count | Text Value |
| Climax ring and label | XAS Approach `director.climaxes`, 8 bars; XAS Events Until, *Unit* Bar | scale; `climax in {0:0} bars` |

### D5 Stems and Layers

One column per stem of the track (Anubis: bass, drums, instruments,
melody).

| Element | Reads | Drives |
| --- | --- | --- |
| Column | XAS Window `<stem>.loudness`, 100 ms, Centred, Normalised | height |
| Column colour | XAS Value `<stem>.active` → Lerp grey to the stem's colour | colour |
| Brightness marker | XAS Value `<stem>.brightness`, Normalised | position above the column |
| Onset flash | XAS Envelope `<stem>.onsets`, *Scale By* `strength` | emission |
| In and out rings | XAS Envelope `layers.changes`, *Channel* the stem, *Label* `in`; the same with `out` | two ring scales |
| Layer count | XAS Value `layers.count` | Text Value `{0} layers` |

### D6 Drums

| Element | Reads | Drives |
| --- | --- | --- |
| One pad per class of `drums.hits` | XAS Envelope, *Label* the class, *Scale By* `velocity` | scale and emission |
| Count per pad | XAS Events, *Label* the class, Count | Text Value |
| Pattern and feel labels | XAS Label Text `drums.patterns` (`pattern {label}`), `beat.feel` | text |
| Fill lamp and label | XAS Segment `drums.fills` Active; XAS Label Text, `fill, bar {bar:0}` | emission; text |
| Bars | XAS Value `drums.density`, `drums.syncopation`; XAS Rate `drums.hits`, 1 bar | heights |
| Kick rate | XAS Value `drums.kick.rate` | height; Text Value `{0:0.0} kicks/s` |
| Blast lamp | XAS Segment `drums.blast` Active | emission |

### D7 Spectrum

| Element | Reads | Drives |
| --- | --- | --- |
| 24 bars | two XAS Elements on `mix.spectrum`: *First* 0 and 12, Count 12, Normalised | heights |
| 8 wide bars behind them | XAS Elements, Count 8, *Group* 3 | heights |
| Seven band bars | XAS Value `mix.band.sub` ... `mix.band.air`, Normalised | heights |
| Four onset lamps | XAS Envelope `mix.onsets`, *Channel* `full`, `low`, `mid`, `high` | emission |
| Readouts | `mix.loudness`, `mix.brightness`, `mix.noisiness`, `mix.percussiveness`, `mix.width`, `mix.roughness`, `mix.flux` | Text Value (`{0:0.0} LUFS`, `{0:0} Hz`, ...) and bars |
| Balance pointer | `mix.balance` | position, left to right |
| Past and coming | XAS Window `mix.loudness`, 1 bar, Trailing; the same, Leading | two bars |

### D8 Notes

One lane for the bass stem and one for the lead stem (the stem whose
name contains `voc`, `vox`, `melod`, `lead` or `sing`; Anubis: melody).

| Element | Reads | Drives |
| --- | --- | --- |
| Note sphere | XAS Value `<stem>.pitch` → Remap over the signal's range | height |
| Its size | XAS Events `<stem>.notes`, *Value* `velocity`, Active → Attack Release (memory) | scale |
| Its colour | `<stem>.pitch` → Modulo 12 → ÷ 12 → From HSV | colour |
| Note labels | XAS Events `<stem>.notes`, *Value* `pitch`: Previous Value; Next Value | Text Value, Note Name; `→ {0}` |
| Twelve keys | the note's pitch → Modulo 12 into the Index of Switch N (Count 12), In from Active | emission |
| Voicing bar | XAS Value `<stem>.voicing` | height |
| Notes per bar | XAS Rate `<stem>.notes`, 1 bar | Text Value |

## 10. Physics scenes

Play Mode only for the forces; the labels still scrub. Each scene has a
caption that says so. Starting values are given where they matter; tune
by eye in M6 and write the final ones in the builder.

| Scene | Set | Driven by |
| --- | --- | --- |
| **P1 Kick Shockwave** | A walled floor, a pile of 60 bodies, a radial Control Force Field under the pile, a directional field pointing up, a light | `field.pulse` of the radial field from XAS Events `drums.hits` kick, Trigger with *Value* `velocity`. The upward field's pulse from snare. A larger radial pulse from `director.accents`, `level=5`, through Map Payload. The light from the kick envelope. Labels: kick and snare counts |
| **P2 Wind** | A Wind Zone, three particle systems with *External Forces*, three cloth flags, a row of hanging bodies inside a directional field, a wind arrow | `wind.main` from XAS Window `mix.loudness` (400 ms, Normalised). `wind.turbulence` from `mix.noisiness`. `wind.pulseMagnitude` from XAS Envelope `director.accents`, `level=4`, decay 1 beat. `wind.yaw` from XAS Glide `harmony.chords`, `fifths`, *Wrap* 1, × 360. The same direction and strength as a Vector3 (Polar → Compose → Scale) to `cloth.externalAcceleration` and `field.direction`, with `field.strength`; turbulence to `cloth.randomAcceleration`. Label `wind {0:0.0}` |
| **P3 Gravity and Structure** | A tall glass box of 40 bodies, a downward directional field | `physics.gravityScale` from 1 − XAS Approach `structure.drops` (4 bars, Ease In, release 1 beat), Minimum with a break factor: XAS Segment `structure.roles` *Label* `break` Active → Attack Release → Remap 1 to 0.3. `field.pulse` on the drop (XAS Events `structure.drops`, Trigger). Labels: `gravity ×{0:0.00}`, the role |
| **P4 Attractor** | 80 small bodies without gravity, a radial field and a vortex field on one object | Radial `field.strength` from XAS Window `bass.loudness`, negative (it attracts). Vortex `field.strength` from `mood.arousal`. A repelling `field.pulse` on each chord (XAS Segment `harmony.chords`, Start). The object's `transform.position` from `timbre.position`. A light's colour from the chord hue of D3 |
| **P5 Particle Fountains** | One emitter per drum class, an ambient emitter, a Wind Zone | `particles.burst` of each emitter from its class's Trigger with `velocity`. Ambient `particles.rate` from XAS Rate `mix.onsets`, 1 bar. `particles.speed` from loudness. `particles.color` from the chord hue. `wind.main` from `mix.balance` |
| **P6 Springs** | One body per stem on a Spring Joint; a rope of 16 jointed bodies between two posts | Each body's `rigidbody.thrust` (down) from its stem's loudness and `rigidbody.kick` from `<stem>.onsets` with `strength`. The rope: XAS Events lead `notes`, Trigger with `pitch` → Map Payload onto 0 to 8 → Dispatch by payload, Count 8 → `rigidbody.kick` of eight rope bodies with *Scale By Payload* off: high notes pluck one end, low notes the other |
| **P7 ProcGeo Membrane** | The mesh, impulse source and slots of `ControlSignalsPhase1DemoBuilder.CreateScene` | Existing slots only: `procgeo.impulse.trigger` from the kick Trigger, `procgeo.field.pulseAmplitude` from the snare envelope, `procgeo.simulation.stiffness` from `mood.arousal`, `procgeo.simulation.damping` from XAS Glide of the section `intensity` |

## 11. Spikes (M0)

Each is a small test or scratch script with a yes or no answer, written
into §17 before the milestone that depends on it starts.

| Spike | Question | If no |
| --- | --- | --- |
| T1 | Does a `TMP_Text` set from `LateUpdate` at order 1100 update in the Scene and Game views while the Timeline is scrubbed in Edit Mode? | Update from the mixer instead: a listener list on `Xas2TrackMixerBehaviour`, called at the end of `ProcessFrame` |
| T2 | Does `Xas2TrackMixerBehaviour.Find` reach the live mixer through the target's bindings in Edit Mode preview and in Play Mode, including with a target that has no graph? | A static registry of mixers by target and namespace, filled in `Bind` and emptied in `OnPlayableDestroy` |
| K1 | Do these compile and behave in Unity 6000.6: `Physics.OverlapSphereNonAlloc`, `Rigidbody.AddExplosionForce`, `Physics.gravity`, `Physics.simulationMode` with `Physics.Simulate` in an Edit Mode test, `Cloth.externalAcceleration`, the `WindZone` properties, `ParticleSystem.Emit(int)` and the module multipliers? | Use the 6000.6 names; where `Physics.Simulate` does not run in Edit Mode, the slot tests of M4 move to the Play Mode assembly |
| K2 | Can a `ControlSourceNode` change its number of output ports with an option (XAS Elements), keeping wires on the ports that remain, through `ControlSignalGraphCompiler`, `ControlGraphLayout` and `ControlNodeTooltipTests`? | Fixed sizes: two node types, 8 and 16 outputs |
| K3 | With an Audio track and an XAS 2 track on one director, are the sound and the signals in step in Play Mode, and does `DirectorUpdateMode.DSPClock` keep `ControlPlaybackTracker` continuous (no resets while playing)? | Game Time mode, and the measured offset in §17 |
| K4 | Does a nested assembly definition under `Runtime/Slots` and under `Runtime/V2/Text` compile as planned, with `Unity.TextMeshPro` referenced and the package dependencies added? | Reference `Unity.TextMeshPro` from the parent assemblies and drop the nesting |
| K5 | Does a `.meta` written by hand with only a GUID import a `.xas` (scripted importer) and an audio file correctly and keep the GUID? | Copy the files, then set references by path in the builders, and accept that references change per machine |

## 12. Out of scope

- Preset nodes with dropdowns (gap 2): [FUTURE.md](../Backlog.md) §2.
- A text type in the graph; text as a route.
- Word-by-word lyrics (`vocals.words` highlighting inside a line).
- Wide values as a texture or buffer (`FUTURE.md` §1).
- Lookahead across clips, chunked decoding, pre-roll (`FUTURE.md` §1).
- Force and impulse slots in Edit Mode; sub-step timing of impulses.
- Visual Effect Graph, 2D physics, joints as slots (a motor or a spring
  target): add when a scene needs one.
- A player build.
- XAS version 1.

## 13. Testing

Baseline counts are those of `AGENTS.md` (2026-12-11). Every existing
assembly must pass with its count unchanged or raised only by the tests
listed here.

| Area | Assembly | Tests |
| --- | --- | --- |
| Request names | `Sonosthesia.Signals.Xas.Tests.EditMode` | `glide` with every key, `span`, `map.*` with labels that need escaping (`C# minor`, `7/8 2+2+3`), `mapelse`: `ToName` then `TryParse` gives the same request, any key order parses, defaults are left out. Errors: `glide` without `attr`, `map.*` without `attr=@label`, `span` with `mode=circle`, `span=1` |
| Glide | same | Against a reference computed in the test from `Xas2Events` directly: every placement, a length longer than the gap (clamps), a musical length across the fixture's 4/4 to 3/4 change, wrap the short way (root 11 to 0), the four parts, before the first and after the last record, an empty view, a clip that plays part of the file. Continuity: no jump larger than the step implies, sampled at 1 ms |
| Elements and span | same | Each output equals `Xas2Component.Sample` of its element; `span` equals the mean; a span past the dimension fails with the reason; Normalised |
| Label map | same | Sections of the fixture mapped to chosen numbers for current, next, previous, trigger payload and glide; an unmapped label gives `mapelse`; a mapped label the file lacks is accepted |
| Scrub exactness and allocation | same, in `Xas2SourceTests` | The new requests join the existing play, scrub and seek comparison and the zero-allocation run |
| Nodes | same, `Xas2NodeTests` | XAS Glide and XAS Elements compile to the expected request names; Count changes the ports; *Label Map* without `@label` is a node error; reference-file warnings |
| Tooltips and layout | `Sonosthesia.ControlSignals.SceneTests` | `ControlNodeTooltipTests` and `ControlGraphLayoutTests` pass with the new nodes and every generated graph |
| Playhead | `Sonosthesia.Signals.Xas.Tests.EditMode` | With `Xas2Rig`: the playhead's time is the clip's source time with clip-in and speed; two overlapping clips give the later one; nothing after the graph stops; `Find` by namespace with two tracks |
| Text query | same | Each *Which* at times chosen from the fixture's sections and hits; the filter; *Lead*; every token and numeric format; an unknown token; a clip range; `PositionAt` does not allocate |
| Text components | new `Sonosthesia.Signals.Xas.Text.Tests.EditMode` | In a rig with a `TextMeshPro`: the text at known times, the empty text with no clip, a stream the file lacks is in `target.Problems` once, the text is set only when the record changes, zero bytes allocated over frames inside one section. The Inspectors built from code |
| Slots | new `Sonosthesia.Signals.Slots.Tests.EditMode` | Text Value: each mode, *Step* (no reformat and zero bytes below it), four arguments, colour. Light: multipliers of the rest values, capture. Material Property: each type, the block read back, a missing property. Rigidbody, Force Field: with `Physics.simulationMode = Script` and `Physics.Simulate`: a force moves a body by the expected amount, a stale force does not, each shape and falloff, a pulse, a body with two colliders acted on once, more bodies than the maximum. Wind, Particles, Physics World (restores on disable), Cloth: the properties after a write. Every slot: nothing happens in Edit Mode where §3 says so, and zero bytes per write |
| D0 scene | `Sonosthesia.ControlSignals.SceneTests` | Exact, against the reader: every label of D0 at a time inside each section and chord; the section block's colour before, during and after a glide; the chord hue across a wrap; the role number; the 8 bar heights; played, scrubbed and sought give the same text and values |
| Real-track scenes | same | Ignored when a scene or the demo track is missing, as existing scene tests ignore a missing scene. Otherwise per scene: `target.Problems` is empty, every route resolves, every output is finite at 20 times across the track, every text label is not empty inside the first section, and played equals scrubbed for the outputs that have no memory |
| Play Mode | new `Sonosthesia.ControlSignals.PlayModeTests` (`Assets/Tests/PlayMode`) | One built in code on the fixture, always run: the kick trigger routed to a Control Force Field's `field.pulse` moves a body after the first kick and not before. One on P1, ignored without the demo track: after 10 s no problems, and bodies have moved. These are the first XAS 2 tests in Play Mode (`FUTURE.md` §6) |

Run Play Mode tests with `--mode playmode --async-tests` (`AGENTS.md`).

## 14. Milestones

M1, M2, M3 and M4 touch different files and can be built by different
agents at once after M0. M5 needs M1, M2 and M3. M6 needs M4 and the kit
of M5.

| Milestone | Owns (no other milestone edits these) |
| --- | --- |
| M1 | `Xas2Request.cs`, `Xas2Sampler.cs`, `Xas2Nodes.cs`, `Xas2Glide.cs`, `Xas2FilterText.cs` |
| M2 | `Xas2Track.cs`, `Xas2TextQuery.cs`, `Runtime/V2/Text/*`, `Editor/V2/Xas2TextEditors.cs` |
| M3 | `Runtime/Slots/` text, light and material files and their asmdef |
| M4 | `Runtime/Slots/` physics files |
| M5, M6 | `Assets/Editor/Phase9/*`, `Assets/TestScenes/ControlSignalsPhase9/*`, `Assets/Tests/*` |

Each milestone updates `Manual.md` and `Design.md` for what it adds, in
the same change (`AGENTS.md`, *Docs*): M1 the node table and the request
keys, M2 `Manual.md` §5.2 and a new text section, M3 and M4 the slot
table of §7. M7 reads them through as a whole.

### M0 - Spikes

The seven spikes of §11. The package changes K4 proves (two asmdefs,
`com.unity.ugui` and the modules `physics`, `particlesystem`, `wind`,
`cloth` in the package dependencies) stay in.

**Gate:** each spike has its answer in §17, and the plan is amended
where an answer is no.

### M1 - Requests and nodes (N10, N11, N12)

§4, with the request, glide, elements, label map, exactness and node
tests of §13. The *Previous Value* check of §4.3.

**Gate:** `Sonosthesia.Signals.Xas.Tests.EditMode`,
`Sonosthesia.Xas.Tests.EditMode` and the scene tests pass.
`SteadyStateEvaluation_DoesNotAllocate` is still 0 bytes.

### M2 - Text from the file (S1)

§5, with the playhead, text query and text component tests.

**Gate:** the tests pass. In a scratch scene on the fixture, a section
label follows the Timeline while it is scrubbed in Edit Mode: capture the
Game view at two times (`unity command capture`) and put both in §17.

### M3 - Text, light and material slots (S2, S3)

§6 and their tests.

**Gate:** the slot tests pass, including zero bytes for a value that
changes below *Step*.

### M4 - Physics slots (S4 to S8)

§7 and their tests, and the Play Mode test built in code.

**Gate:** the slot tests and the Play Mode test pass. Entering and
leaving Play Mode with a Physics World slot leaves `Physics.gravity` as
it was.

### M5 - Kit, track and display scenes (D0 to D8)

§8 and §9. Build D0 first: it needs no demo track and its tests are
exact. Then the track import, the shared Timeline, D1 to D8.

**Gate:** the D0 tests and, with the track imported, the real-track
scene tests pass. Every scene is opened and its Game view captured at
two times that differ visibly; the captures are looked at, and what is
wrong is fixed or listed in §17. *Write XAS Selection...* on the shared
Timeline with the scenes open writes a selection; its count of names
goes in §17.

### M6 - Physics scenes (P1 to P7)

§10.

**Gate:** each scene enters Play Mode with no problems on its target and
no errors in the Console for 30 s. The P1 Play Mode test passes. A
capture of each scene at one time in Play Mode goes in §17.

### M7 - Documentation and results

`Manual.md`: §4 (nodes), §5.2 (the playhead and text), a section on text
components, §7 (slots), §8 (what scrubs and what does not), §10 (the
scenes and how to import a track), §11 (new symptoms), §12 (new limits).
`Design.md`: §2, §10.2, §12.1, §14 (the text exception), §15.4, §16,
§17. `AGENTS.md`: layout, test table, the demo track rule. `FUTURE.md`:
remove what was taken up. The package READMEs. Section 17 of this
document, in the shape of Phase 8 §11: what was built and where,
deviations, measurements (the target's frame time in each scene, from
its Inspector summary), tests before and after, what was not verified.

**Gate:** every assembly of `AGENTS.md` passes; the counts in its table
are updated.

## 15. Risks and follow-ups

| Risk | Mitigation |
| --- | --- |
| Unity 6000.6 names differ from the ones in §7 | Spike K1 before M4 |
| Text does not update while scrubbing | Spike T1, with a fallback that needs no player loop |
| A generated scene looks wrong and no test says so: Phases 7 and 8 never looked at theirs | The gates of M5 and M6 ask for captures that are looked at |
| The demo track is absent on another machine, so most scenes cannot be built or tested there | D0 and every unit test use the committed fixture. §16 row 1 offers a committed subset |
| Sixteen builders drift apart | The kit: a builder is a list of elements, and a change of look is made once |
| Physics is not repeatable, so scene tests cannot compare values | Play Mode tests assert that something moved and that nothing reported a problem. Exact tests are on the slots, with `Physics.Simulate` |
| Graphs with many nodes (D7 is the largest) break the layout rules or pass the 4096 operation limit | `ControlGraphLayoutTests` runs on every generated graph; a scene may use two targets and two graphs |
| A slot that writes a serialized field in Edit Mode leaves a scene changed | Rest values are serialized and captured; forces, gravity and bursts do nothing in Edit Mode |

In the audio pipeline, nothing blocks this phase. Two things to raise
there:

- `sonosthesia-audio inspect -v` raised `KeyError: 'main'` on the
  conformance fixture on 2026-12-11.
- `glide` could become a recipe and a specification operation, with
  conformance cases, if a second reader needs it.

## 16. Decisions to confirm

Each has a recommended answer; the plan assumes it.

| # | Question | Recommendation |
| --- | --- | --- |
| 1 | The demo scenes play a real track that stays out of git? | Yes. The alternative is to commit a subset of one track's analysis (no audio, about 0.5 MB) so that the scenes build and test anywhere, silently; that changes the rule in `AGENTS.md` and is the owner's call |
| 2 | Which track is the default? | Anubis: four stems, two drops, two builds, and Phase 8 measured it. Wrenched is busier (five drops, 174 per minute) |
| 3 | Text stays outside the graph? | Yes (§3) |
| 4 | `com.sonosthesia.signals` may depend on `com.unity.ugui` and on the physics, particle, wind and cloth modules, in a separate assembly? | Yes. The alternative is a new package, `com.sonosthesia.signals.slots` |
| 5 | `glide`, `span` and `map.*` are Unity-only requests for now? | Yes |
| 6 | Text may allocate when it changes? | Yes |
| 7 | Light and particle slots scale rest values; the others are absolute? | Yes |
| 8 | One Timeline shared by the Phase 9 scenes? | Yes |
| 9 | *Previous Value* on XAS Segment: fix the tooltip to match the behaviour? | Yes, unless "the segment before the current one" is what was meant, in which case the request changes and Phase 7's tests with it |

## 17. Results

Built on 2026-12-11 in one session, M0 to M7 in order. Nothing is
committed.

### 17.1 Spikes

| Spike | Answer | Notes |
| --- | --- | --- |
| T1 | **Not verified** | The text components refresh in `LateUpdate` at order 1100, after the target, as planned. Driven from the command line with the Editor in the background, Edit Mode does not run its player loop (`QueuePlayerLoopUpdate` and repainting all views did nothing while the Editor was not the active application), so after a seek **neither the target nor the text** updated. The limit is the environment's, not the text's. The captures of §17.4 call `Refresh` by hand after evaluating. The fallback (a listener on the mixer) was not built. Scrub a display scene by hand to settle it |
| T2 | Yes | `Xas2TrackMixerBehaviour.Find` reaches the live mixer through the target's bindings in Edit Mode, and in Play Mode the Phase 9 scenes ran with their labels set (§17.4). In Edit Mode tests, `PlayableDirector.Stop` and destroying the graph never reach the mixer's callbacks, so the playhead test calls `OnGraphStop` directly to check that nothing is reported after the graph stops |
| K1 | Yes | Every API listed compiles in 6000.6 and `Physics.Simulate` runs in Edit Mode tests with `Physics.simulationMode = Script`, so the slot tests stayed in Edit Mode. The physics slots read `ControlPhysics.Active`, which tests turn on with `ControlPhysics.RunInEditMode`. `Object.GetInstanceID` is obsolete in 6000.6. The gravity and cloth slots need `[ExecuteAlways]` so that `OnDisable` restores their values in Edit Mode too |
| K2 | Yes | XAS Elements changes its number of outputs with *Count*; wires on the ports that remain survive, and the compiler, layout and tooltip tests pass |
| K3 | **Partly** | The directors use `DirectorUpdateMode.DSPClock`, and every scene played in Play Mode with no problems (§17.4). The offset between the sound and the signals and the number of resets while playing were not measured |
| K4 | Yes | `Runtime/Slots` and `Runtime/V2/Text` compile as their own assemblies with `Unity.TextMeshPro`, `com.unity.ugui` and the physics, particle system, wind and cloth modules in the package dependencies |
| K5 | Yes | A `.meta` written with only `fileFormatVersion` and `guid` (60 bytes) imports the `.xas` through the scripted importer and the mp3 as an audio clip, and the GUID is kept |

### 17.2 What was built

| Part | Where |
| --- | --- |
| N10 XAS Glide, N11 XAS Elements with `span`, N12 label maps (`map.*`, `mapelse`) on XAS Events, Segment and Glide; the *Previous Value* tooltip fixed (§16 row 9) | `com.sonosthesia.xas/Runtime/V2/Xas2Glide.cs`; `com.sonosthesia.signals.xas/Runtime/V2/Xas2Request.cs`, `Xas2Sampler.cs`, `Xas2FilterText.cs`; `Editor/V2/Xas2Nodes.cs` |
| The playhead: `Xas2Playhead`, `TryGetPlayhead`, `IsLive`, `Find` by target and namespace on the mixer | `Runtime/V2/Xas2Track.cs` |
| `Xas2TextQuery`: *Which*, the filter, *Lead*, tokens and formats | `Runtime/V2/Xas2TextQuery.cs` |
| XAS Label Text, XAS Metadata Text (`Xas2TextBehaviour` base) and their Inspectors | `Runtime/V2/Text/` (assembly `Sonosthesia.Signals.Xas.Text.Runtime`), `Editor/V2/Xas2TextEditors.cs` |
| Text Value, Light, Material Property, Rigidbody, Control Force Field, Wind Zone, Particle System, Physics World and Cloth slots; `ControlFreshness` and `ControlPhysics` | `com.sonosthesia.signals/Runtime/Slots/` (assembly `Sonosthesia.Signals.Slots.Runtime`) |
| The demo track import, with fixed GUIDs | `Assets/Editor/Phase9/Phase9DemoTrack.cs`; `ReactiveGeometry/.gitignore` |
| The kit; `ImportFixture` moved to `ControlSignalsDemoUtility` | `Assets/Editor/Phase9/Phase9DemoKit.cs`, `Assets/Editor/ControlSignalsDemoUtility.cs` |
| D0 to D8, *Create All* | `Assets/Editor/Phase9/Phase9DisplayScenes.cs` → `Assets/TestScenes/ControlSignalsPhase9/Display` |
| P1 to P7 | `Assets/Editor/Phase9/Phase9PhysicsScenes.cs` → `Assets/TestScenes/ControlSignalsPhase9/Physics` |
| The shared Timeline | `Assets/TestScenes/ControlSignalsPhase9/DemoTimeline.playable` (D0 has its own, on the fixture) |
| Tests | §17.5 |

### 17.3 Deviations from the plan

| Plan | Built | Why |
| --- | --- | --- |
| §8.1: one builder file per scene | One file for the display scenes and one for the physics scenes, each scene a method | The scenes share helpers that are not the kit's (palettes, piles, emitters); sixteen files would repeat them |
| §8.2: `Bar` on `TransformHeightControlSlot`; helpers `Normalised`, `Windowed`, `Height`, `ToOutput` | `Bar` is a pivot at the foot whose child is the cube, scaled by Transform Control Slot's `transform.scale3` from Compose(1, height, 1); the helpers are `Value`, `Window`, `Remap`, `Out` and the element helpers (`Bar`, `Meter`, `Lamp`, `Flash`, `DriveColour`, ...) | `TransformHeightControlSlot` is in the Timeline package's runtime. The pivot keeps the foot on the floor with the core slot only |
| §9: one label beside each element | Where labels crowded (spectrum bars, bands, onsets by channel, accent levels), one label names the group | Legibility in the captures |
| §9 D8: *Active* of the notes' XAS Events drives the sphere's size | A second XAS Events node on the stream, without *Value*, gives *Active* | With *Value* set, *Active* is the largest value of the records sounding (the pitch), which made the spheres huge. The tooltip says so; Manual §11 now does too |
| §10: values tuned by eye | P1: the kick field has radius 10, pulse scale 16 and *Upwards* 2; the accent blast is 9; invisible walls and a lid (colliders only) rise to 6 m above the 1.2 m walls. P3: the box is 4.5 m high with no visible front wall, and has a lid. P4: the pull reaches 20 m with no falloff, its strength runs from −2 to −10 so it never stops, and bodies have damping 1.2. P5: the ambient fountain's start speed is 2.5. Every field acts on up to 128 bodies | The first Play Mode captures showed the P1 pile thrown out of its walls, P3's box hiding its bodies and covering the caption, P4's swarm gone out of view once pushed past the pull's radius, and P5's ambient fountain through the caption. A weaker P1 then failed its test: the *Upwards* modifier lowers the explosion point, so each body is further from it and the falloff weakens the push |
| §10 P6: a rope of jointed bodies | Each joint holds the midpoint between the two attachment points (a post's top, a link's centre) | As first built, each joint tied a link's centre to its neighbour's centre with a limit of 5% of their spacing: the links collapsed onto the left post. Seen in the first Play Mode capture |
| §13: the P1 Play Mode test plays the first 10 s | It seeks to the second section, lets the pile settle for 1 s, then plays 10 s | The first 11 s of Anubis have one kick (6.16 s, velocity 0.53) |
| §13: the P1 test asserts that "bodies have moved" | At least 6 of the 60 bodies (a tenth) rise half a unit within the 10 s | The count depends on how many physics steps fit in 10 s of real time: 9 to more than 20 were seen as the Editor's load varied |
| §8.1: each scene's materials beside it | One material per colour, shared by all Phase 9 scenes, in `ControlSignalsPhase9/Materials` (121 files) | One material per element gave 184 near-duplicate materials. Sharing is safe because the slots colour objects through property blocks |
| M6: "a capture of each scene at one time in Play Mode goes in §17" | The Play Mode test writes them to `ReactiveGeometry/Temp/Phase9PlayMode` (not committed), and §17.4 says what each shows | To keep images out of the repository, where `*.png` goes to Git LFS |
| §13: Play Mode, P1 only | Also `Scene_PlaysWithoutProblems`, one case per Phase 9 scene: the M6 gate (30 s per physics scene, 5 s per display scene), writing each scene's cost and a capture to `Temp/Phase9PlayMode` | The gate asks for each scene in Play Mode; a test makes it repeatable |
| §14 M7: the target's frame time "from its Inspector summary" | Measured in the Play Mode test: the mean of 200 calls of `ControlSignalTarget.Evaluate` after playing | The Inspector has no frame time |
### 17.4 Measurements and captures

**The target's cost per evaluation**, from `Scene_PlaysWithoutProblems`
(final run, after the last rebuild): the mean of 200 calls of
`ControlSignalTarget.Evaluate` at a held time after playing, in the
Editor (Debug-optimised code), on Anubis. It covers the sources, the
graph and the route writes, not text formatting or physics. Run to run,
the values moved by up to about 2×.

| Scene | ms | Scene | ms |
| --- | --- | --- | --- |
| D0 Fixture Showcase | 0.091 | P1 Kick Shockwave | 0.005 |
| D1 Structure | 0.031 | P2 Wind | 0.011 |
| D2 Musical Time | 0.051 | P3 Gravity and Structure | 0.005 |
| D3 Harmony | 0.033 | P4 Attractor | 0.008 |
| D4 Mood and Direction | 0.027 | P5 Particle Fountains | 0.008 |
| D5 Stems and Layers | 0.040 | P6 Springs | 0.009 |
| D6 Drums | 0.028 | P7 ProcGeo Membrane | 0.008 |
| D7 Spectrum | 0.081 | | |
| D8 Notes | 0.121 | | |

**The selection.** With the 15 real-track scenes open, *Write XAS
Selection* on `DemoTimeline.playable` read one track and wrote **76
names** of Anubis's 135 signals, with nothing skipped and no problems.
It leaves out the streams that only text components read
(`drums.patterns`, `beat.feel`, `harmony.key`), because the selection is
taken from the graphs: a subset made from it would leave those labels
empty (`FUTURE.md` §5).

**Captures (M5).** Each display scene was captured from its camera at
two times (seek, evaluate, refresh the text) and looked at. Found and
fixed:
- labels cut off at the right edge (D4, D6, D8);
- a label that wrapped (D5);
- labels that overlapped (D1);
- labels hidden by the floor or the bars;
- a title that wrapped;
- the D8 spheres sized by pitch.

Left as they are:
- D3's lowest note name (D#) sits half below the floor's edge.
- D1 shows "phrase 0" where the phrase index starts at 0.
- The fixture title's ♪ (§17.6).

**Captures (M6).** Each Play Mode case writes one capture, at a third of
the track plus 30 s (physics) or 5 s (display). In the final captures:
- P1's pile is thrown and held by its invisible walls.
- P2's particles, flags and hanging bodies lean in the wind.
- P3's bodies sit in the open-fronted box.
- P4's swarm circles its core.
- P5's fountains burst, and their particles land on the floor.
- P6's rope hangs between its posts.
- P7's membrane is dented.

The fixes this needed are in §17.3.

### 17.5 Tests

All run on 2026-12-11 in the open Editor, after the last rebuild of the
scenes.

| Assembly | Before | After | New |
| --- | --- | --- | --- |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 74 + 2 explicit | 119 + 2 explicit | `Xas2Phase9RequestTests` (names and round trips, glide against a reference from `Xas2Events`, elements and span, label maps), `Xas2TextQueryTests`, the playhead, new cases in `Xas2NodeTests` and in the scrub-exactness and allocation runs of `Xas2SourceTests` |
| `Sonosthesia.Signals.Xas.Text.Tests.EditMode` | new | 6 | `Xas2TextComponentTests` |
| `Sonosthesia.Signals.Slots.Tests.EditMode` | new | 38 | `DisplaySlotTests`, `PhysicsSlotTests` |
| `Sonosthesia.ControlSignals.SceneTests` | 15 + 1 explicit | 35 + 1 explicit | `ControlSignalsPhase9SceneTests`: five D0 tests, exact against the reader (labels in every section and chord, the section glide, the chord hue across the wrap, roles, bars, timbre and kick, played equal to scrubbed and sought), and `Track_SceneResolvesAndPlaysTheSameAsScrubbed` for each of the 15 real-track scenes |
| `Sonosthesia.ControlSignals.PlayModeTests` | new | 18 | `Xas2PhysicsPlayModeTests` (on the fixture), `KickShockwave_ThrowsThePileWithinTenSeconds`, `Scene_PlaysWithoutProblems` for each of the 16 scenes |

Unchanged and passing: `Sonosthesia.Signals.Tests.EditMode` (58,
`SteadyStateEvaluation_DoesNotAllocate` at 0 bytes),
`Sonosthesia.Signals.Tests.Spikes` (4),
`Sonosthesia.Signals.Timeline.Tests.EditMode` (11) and `.Spikes` (4),
`Sonosthesia.Xas.Tests.EditMode` (59),
`Sonosthesia.ModelImporter.Tests.EditMode` (87).
`Sonosthesia.ProcGeo.Tests.EditMode`: 177 of 193. The 14 branch-meshing
failures are those `AGENTS.md` records, and `BranchPerformanceTests`
Small, Medium and Large are wall-clock budgets the slow Editor missed;
this phase changed no ProcGeo code. `Sonosthesia.ProcGeo.Tests.PlayMode`
was not run (no host or pipeline change). The explicit tests were not
run.

### 17.6 Not verified

- **T1, text while scrubbing by hand** (§17.1). The scene tests show the
  text is right at every time when the target and the text are refreshed;
  whether the Scene and Game views follow a hand scrub was not seen.
- **K3, sound and signals in step**: not measured.
- **The Inspectors** of the text components and slots were built from
  code in tests, not looked at on screen (capturing the Inspector crashed
  the Editor in earlier phases).
- **The graphs** of the generated scenes were checked by the layout tests,
  not looked at in the Graph Toolkit window.
- **Values on the real track.** The real-track scene tests check that
  outputs are finite, that nothing is reported and that played equals
  sought, not that a value is musically right. That was judged from the
  captures only.
- **Other tracks.** Only Anubis was imported. A builder leaves out what a
  track lacks and logs it, but no other track was built.
- **The fixture title's ♪.** It rendered as a missing glyph in one
  capture and correctly in another: it depends on what TextMesh Pro's
  dynamic font atlas holds. Building the scenes changed
  `LiberationSans SDF.asset` and its fallback (dynamic atlas data).
- **No player build.**
