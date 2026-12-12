# Control Signals Phase 10 - Signal Lanes and the Showcase Scene

## Status

Plan for Control Signals Phase 10 in the
[Control Signals Framework](../Overview.md). Written 2026-12-12.
**Implemented** on 2026-12-12: section 16 holds the results, the
deviations from this plan and what was not verified. Nothing is
committed.

It improves what [Phase 9](Phase9-XasTextConsumersAndDemos.md) built.
Read `Design.md` §5, §7.4, §9.4, §10 and §15, `Manual.md` §3, §4, §6 and
§10, Phase 9 §8 and §17, and `ReactiveGeometry/AGENTS.md` before
starting: this plan names their types and follows their rules without
repeating them.

The owner chose the four decisions of §3.1 on 2026-12-12. The decisions
of §15 are this plan's own defaults and were not confirmed.

Nothing in this plan was compiled or run while writing it. §2.3 lists
what was read in the code and what is assumed.

## 1. Objective

Phase 9 left two problems.

**The graphs repeat themselves.** A graph has no way to say "do this
for each of these signals". The Spectrum scene draws 39 bars, and its
graph holds 39 copies of *Clamp → Remap → Compose → Output*, each
with its own route on the target. The same holds for the chroma
spheres, the stems, the drum classes, the accent levels and the keys.

**The demo scenes are hard to use.** Each of the sixteen scenes is
opened and played on its own, and every GameObject sits at the root of
its scene.

This phase:

1. **Signal lanes.** A wire can carry several signals of one type. A
   node fed several lanes runs once per lane. Inputs, outputs and XAS 2
   requests are named for all lanes at once, by a range or a list.
2. **Route groups.** One row on a Control Signal Target routes all
   lanes of an output to a row of objects.
3. **Readable scenes.** Every generated Phase 9 scene gets one root
   and a hierarchy, and its graph is rebuilt with lanes.
4. **A master scene.** One scene with a dropdown that shows any of the
   real-track scenes, while the music plays on without a break.

Not in this phase: wide values as textures or buffers, a runtime loop
over lanes, nested lanes, a player build, and anything in §12.

## 2. What exists and what this phase adds

### 2.1 Items

Identifiers (L, R, H, V) are used throughout the plan.

| ID | Item | State |
| --- | --- | --- |
| L1 | Lanes in `ControlGraphBuilder`: lane sets, inference, lowering to single operations | new (§4) |
| L2 | Lanes on the **Input** and **Output** nodes; the lane nodes (*Signals > Lanes*) | new (§5) |
| L3 | Lanes on the XAS 2 nodes: the *Lanes* option, `{i}` in text options, **XAS Elements** as one wire | new (§6) |
| R1 | **Route groups** on `ControlSignalTarget` and in its Inspector | new (§7) |
| H1 | One root and a hierarchy in every generated Phase 9 scene | new (§8.1) |
| H2 | The Phase 9 graphs rebuilt with lanes and route groups | new (§8.2) |
| V1 | `ShowcaseView`, on the root of each scene | new (§9.2) |
| V2 | `ShowcaseHost`, `ShowcaseCatalogue`, the master scene and its builder | new (§9.3 to §9.6) |
| | The executor, the compiled format, `ControlOpSignatures`, every existing node and slot | exist; unchanged |

### 2.2 Terms

| Term | Meaning |
| --- | --- |
| Lane | One signal among several that travel on the same wire. All lanes of a wire have the same kind and value type |
| Lane count | How many lanes a wire carries. A wire with one lane is what every wire is today |
| Key | The text that names a lane: `0`, `1`, ... for a range; `kick`, `snare`, ... for a list. Keys travel along the wire with the lanes |
| Lane set | The text that defines keys: a range (`0..23`) or a list (`kick, snare, hat`) |
| Placeholder | `{i}` in a name. It is replaced by each lane's key |
| Lowering | The compile step that replaces every node that runs on N lanes by N single nodes |
| View | One showcase scene, as the master scene shows it |

### 2.3 What was checked while writing

Read in the code on 2026-12-12 (commit `2abdae5` on `dev`):

- `ControlSignalGraphCompiler` maps Graph Toolkit nodes to
  `ControlGraphBuilder` calls, one builder node per editor node, and
  one graph input per connected port of a `ControlSourceNode`.
- `ControlGraphBuilder.Build` runs `ResolveNodes`,
  `ResolveConnections`, `ResolveGraphInputs`, `ResolveOutputs`,
  `Schedule`, then `Lower`. Its budgets include 4096 operations.
- `ControlOpSignatures.MaximumPortCount` is 16. *Seed* is a parameter
  of Brownian, Probability and Dispatch.
- Every Phase 9 scene uses the kit's default camera (position
  `(0, 3.3, −16)`, looking at `(0, 2.6, 0)`, field of view 40) and the
  same background colour.
- `ControlSignalsSceneDriver.Find<T>(name)` searches the children of
  every root, so the scene tests do not depend on objects being roots.
- The Play Mode test `Scene_PlaysWithoutProblems` takes every
  `*.unity` under `ControlSignalsPhase9/Display` and `/Physics`.
- No builder adds an `AudioListener` (spike A1, §10).
- `ProjectSettings` has `runInBackground: 0`.

Assumed, and covered by a spike in §10:

- The Graph Toolkit module's DLL contains the names `WithDisplayName`
  and `ShowInInspectorOnly`. This was a text search of the DLL. Neither
  was called.

## 3. Decisions

### 3.1 Chosen by the owner (2026-12-12)

| Topic | Decision | What was not chosen |
| --- | --- | --- |
| How arrays appear in a graph | Lanes on wires. The existing nodes run per lane; the compiler expands them | A second, multi-dimensional variant of every node; a sub-graph repeated N times |
| Arrays and wide values (spectrograms) | Separate. Lanes are for a few dozen signals that each end in a slot. Textures and buffers stay in `FUTURE.md` §1, and §12 names where the two will join | A buffer slot in this phase; one array type for both |
| Routes | Route groups are in this phase | Graph side only |
| The master scene | It owns the music and the clock. A short fade covers each change, and the music never stops. One view is alive at a time | A cross-dissolve between two live views; a prefab per view |

### 3.2 Why lanes need no second set of nodes

The brief proposed a multi-dimensional variant of each node, with the
one-dimensional nodes kept apart for speed. Lanes give the same result
without the second set:

- Lowering happens in the builder, at import. The executor receives
  exactly the operations a hand-made graph of N copies would contain.
- A graph with no lanes compiles to the same data as today. Its cost
  does not change.
- The signals packages have about 120 node types today. A variant of
  each would double that. With lanes the count grows by nine (§5.3),
  and the signatures, tooltips, layout estimates and tests of the
  existing nodes are reused as they are.

A graph with N lanes costs N operations per node, as the hand-made
graphs of Phase 9 do. Phase 9 §17.4 measured the largest of them at
0.12 ms per evaluation. A runtime loop over lanes could lower that
later without any change to authored graphs (§12).

### 3.3 Other decisions

| Topic | Decision | Reason |
| --- | --- | --- |
| Where lowering lives | In `ControlGraphBuilder`, as the first step of `Build` | The builder is engine-free, so tests and code that drive it directly get lanes too. `Design.md` §5.1 puts all validation there |
| Port types | A port's Graph Toolkit data type does not change with its lane count | Graph Toolkit refuses wires between different types. A `float` port must accept one lane or many, so the count is inferred and checked at compile |
| The placeholder | `{i}`, and `{i:00}` for a number format | The brief said "an XX placeholder". `{i}` matches the `{0}` and `{label}` tokens of the text components, cannot be part of a signal name, and can carry a format |
| One syntax for names | Range and list are two forms of one text, the lane set. Nodes, XAS 2 nodes and route groups all read it | One thing to learn. §5.2 adds list editing where Graph Toolkit allows it |
| Keys travel | A wire carries its keys. An Output node with `{i}` in its name needs no lane set of its own | The list of names is typed once, at the source |
| Limits | At most 64 lanes on a wire. Lanes do not nest | Each lane is a full copy of the chain and usually a route. Beyond a few dozen, a buffer is the right tool (§12) |
| Route groups resolve at rebuild | A group becomes ordinary route writers in `ResolveRoutes` | No new work per frame; invariants 2 and 5 hold |
| Who follows whom in the master scene | Each view keeps its own director and target. The host gives it the time | No track is rebound and no playable graph is rebuilt on a change of view, so the music cannot glitch |
| Where the showcase code lives | A runtime assembly in `Assets/Showcase` | It is demo code for this project, not part of a package |

## 4. Lanes in the builder (L1)

All in `Packages/com.sonosthesia.signals/Runtime/Compilation`. The
executor, `CompiledControlGraph` and `ControlOpSignatures` are not
edited. The compiled format stays at version 5.

### 4.1 `ControlLaneSet`

A static class, engine-free, with no allocation rules (it runs at
setup only).

```csharp
public static class ControlLaneSet
{
    public const int MaximumLanes = 64;
    public const string Placeholder = "{i}";

    public static bool TryParse(string text, out string[] keys, out string error);
    public static bool HasPlaceholder(string pattern);
    public static bool TryFormat(string pattern, string key, out string name, out string error);
    public static bool TryMatch(string pattern, string name, out string key);
}
```

| Form | Text | Keys |
| --- | --- | --- |
| Range | `0..23` | the integers from the first to the last, both included |
| Range with a step | `0..22:2` | every second integer |
| List | `kick, snare, hat` | the items, trimmed |

Rules:

- A range needs first ≤ last and step ≥ 1.
- A list item cannot be empty, and no key may appear twice.
- More than 64 keys is an error.
- An empty text is not a lane set: `TryParse` returns false with a
  null error, and callers treat it as "no lanes".
- `{i}` is replaced by the key. `{i:<format>}` applies a .NET number
  format with the invariant culture, and is an error when the key is
  not an integer. Every `{i}` in a pattern is replaced.
- `TryMatch` is the reverse of `TryFormat` for a pattern with one
  plain `{i}`: it returns the key when a name fits the pattern.
- Errors are worded for a node: *Lanes '0..': write a range (0..23) or
  a list (kick, snare, hat).*

### 4.2 Builder additions

```csharp
// One node, names.Length lanes. keys[k] names lane k.
public int AddInputLanes(string[] names, string[] keys, ControlSignalKind kind, int valueType,
    ControlCombine combine = ControlCombine.Blend, string label = null, object context = null);

// name may hold {i}. keys null: the keys of the wire.
public int AddOutputLanes(string name, string[] keys, ControlSignalKind kind, int valueType,
    string label = null, object context = null);

public int AddLaneNode(ControlLaneOp op, ControlSignalKind kind, int valueType, int count,
    string[] keys, float[] values, string label = null, object context = null);
```

`AddInput`, `AddOutput`, `AddOperation` and `Connect` keep their
signatures and their meaning. An output added with `AddOutput` whose
name holds `{i}` is treated as `AddOutputLanes(name, null, ...)`.

`ControlLaneOp` values are not opcodes. Each one disappears in
lowering or becomes existing operations:

| `ControlLaneOp` | Ports | Lowers to |
| --- | --- | --- |
| `Pack` | `In 0` .. `In N−1` (single) → `Out` (N lanes) | wiring only |
| `Unpack` | `In` (lanes) → `Out 0` .. `Out N−1` (single) | wiring only |
| `Pick` | `In` (lanes) → `Out` (the lane at `values[0]`) | wiring only |
| `Numbers` | → `Out` (N float lanes) | `values[k]` as the default of each input it feeds, with no operation. Where it feeds an Output or a lane node directly, one `Constant` per lane |
| `Reduce` | `In` (lanes) → `Out` (single); `values[0]` is Sum, Mean, Min or Max | a chain of `Add`, `Min` or `Max`, and a `Scale` by 1/N for Mean |
| `Switch` | `In`, `Index` (single) → `Out` (N lanes) | one `SwitchN` with Count N |
| `Select` | `In` (lanes), `Index` (single) → `Out` (single) | one `SelectN` with Count N |
| `Merge` | `In` (event lanes) → `Out` (single events) | one `Merge` with Count N |
| `Dispatch` | `In` (single events) → `Out` (N event lanes) | one `Dispatch` with Count N |

The last four carry the parameters of their opcode (`Rest`, `Mode`,
`Seed`, ...) in `values`. They are limited to 16 lanes by
`MaximumPortCount`. Do not raise that constant in this phase.

### 4.3 Inference

Every output port of every builder node has a lane count and keys.
They are worked out before lowering, in dependency order:

| Node | Lane count of its outputs | Keys |
| --- | --- | --- |
| Input with N names | N | as given |
| `Pack`, `Numbers`, `Switch`, `Dispatch` | their count | as given, or `0` .. `N−1` |
| `Unpack`, `Pick`, `Reduce`, `Select`, `Merge` | 1 | none |
| Operation | the largest lane count among its connected inputs | those of the first connected input, in port order, that has that count |
| Output | none (it has no output port) | |

Checks, each reported as a `ControlGraphError` on the port:

- Every connected input of an operation carries one lane or the
  node's lane count. *Remap: input 'Out Max' carries 12 lanes, but the
  node runs 24 (from 'In').*
- `Unpack` with Count N needs exactly N lanes. `Pick` needs its index
  below the count.
- `Reduce`, `Select` and `Merge` need at least one lane. With one, they
  pass it through.
- An Output whose name holds `{i}` needs more than one lane, or keys of
  its own. An Output with no `{i}` fed several lanes is an error:
  *Output 'height' receives 24 lanes. Put {i} in its name, or reduce
  the lanes to one.*
- An Output with keys of its own needs a wire with that many lanes or
  with one lane. One lane is published under every name.
- Lowered output names are unique, as output names are today.

A cycle stops inference. It is then reported once on its nodes by the
existing check, as today.

### 4.4 Lowering

For a node that runs N lanes (N > 1):

- N copies of the node are made. Copy `k` keeps the node's `Context`,
  and its label gains ` [<key>]`.
- A connected input with N lanes connects copy `k` to lane `k` of its
  source. A connected input with one lane connects every copy to the
  same source.
- Defaults of unconnected ports and parameters are the same in every
  copy, with one exception: a parameter named `Seed` becomes
  `Seed + k`, so that random lanes do not move together.
- State is per copy, because each copy is an ordinary operation.
- An Input with N names becomes N inputs. An Output becomes N outputs,
  named by `TryFormat`. Both are emitted in lane order, so the
  compiled graph lists them in lane order.

After lowering, the builder holds only what it can hold today, and the
rest of `Build` runs unchanged. Budgets are checked on the lowered
graph. An error of a lowered copy is reported once per original node
and port, with the first lane's message.

`ControlGraphBuildResult` gains what the editor and the tests need:

```csharp
public int LaneCount(int node, int outputPort);          // of the node as added, before lowering
public IReadOnlyList<string> LaneKeys(int node, int outputPort);
public int OperationCount { get; }                       // after lowering
```

### 4.5 What stays true

- A graph with no lane node, no input of several names and no `{i}`
  produces the same `ControlGraphData` as before, field for field. A
  test asserts it on every graph the existing tests build.
- A graph built with lanes produces the same `ControlGraphData` as the
  same graph built with N copies by hand, apart from operation labels.
  A test asserts it.

## 5. Lanes in the editor (L2)

In `Packages/com.sonosthesia.signals/Editor/Graph`. New nodes go in a
new file, `ControlLaneNodes.cs`. Every node, option and port needs a
tooltip (`Design.md` §15.6); `ControlNodeTooltipTests` checks them.

### 5.1 Input and Output nodes

Both gain one text option, *Lanes*, empty by default.

| Node | *Name* | *Lanes* | Result |
| --- | --- | --- | --- |
| Input | `cube.a` | empty | one input, as today |
| Input | `band.{i}` | `0..7` | eight inputs, `band.0` to `band.7`, on one wire with keys 0 to 7 |
| Input | `{i}.level` | `bass, drums, melody` | three inputs on one wire, keyed by name |
| Output | `spectrum.{i}.height` | empty | one output per lane of the wire, named from the wire's keys |
| Output | `pad.{i}.glow` | `a, b, c` | three outputs named from this list, whatever the wire's keys are |

Errors on the node: *Lanes* filled and no `{i}` in *Name*; `{i}` in an
Input's *Name* and *Lanes* empty; a lane set that does not parse.

The XAS version 1 preset nodes (`XasInputNode`) get no *Lanes* option.

### 5.2 Lists that can be edited as lists

The brief asked for two ways to define names: a placeholder with a
range, and a list where items are added and removed. This plan offers
the list in three places:

1. **As text**, in *Lanes*: `kick, snare, hat`. Always available. It
   is the form the XAS 2 nodes already use for filters.
2. **As ports**, with the *Lanes* (pack) and *Split Lanes* nodes of
   §5.3. Changing *Count* adds or removes a port, and each port is
   wired to its own Input or Output node. This is the list for signals
   whose names follow no pattern.
3. **As a list field**, if spike G1 (§10) shows that Graph Toolkit
   draws a `string[]` or `List<string>` option with add and remove
   buttons. Then every node with a *Lanes* option gains an option
   *Items*. A node with both *Lanes* and *Items* filled is an error.
   If G1 fails, this third form is not built and §16 says so.

Route groups have a real list in the Inspector in any case (§7).

### 5.3 Lane nodes

Menu *Signals > Lanes*. Each compiles to one `AddLaneNode`.

| Node | Options | Use |
| --- | --- | --- |
| **Lanes** | *Kind*, *Type*, *Count* [4] (1 to 16), *Keys* (a lane set; empty gives 0 to Count−1) | Several single wires into one wire of lanes |
| **Split Lanes** | *Kind*, *Type*, *Count* [4] (1 to 16) | One wire of lanes into single wires |
| **Lane** | *Kind*, *Type*, *Index* [0] | One lane of a wire, chosen in the node |
| **Lane Numbers** | *Lanes* [`0..7`], *Value* (Key, Index, Fraction) | A number per lane: the key as a number, the position from 0, or the position divided by N−1. `Fraction` into a *Gradient* gives a colour per lane; a list such as `0.2, 0.5, 1` with *Value* Key gives chosen constants |
| **Reduce Lanes** | *Type*, *Mode* (Sum, Mean, Min, Max) | All lanes into one value |
| **Lane Switch** | *Type*, *Lanes* [`0..3`], *Rest* | *Switch N* with its outputs on one wire: `In` goes to the lane at `Index`, the others rest |
| **Lane Select** | *Type* | *Select N* with its inputs on one wire: the lane at `Index` |
| **Lane Merge** | *Type* | The events of every lane on one event wire |
| **Lane Dispatch** | *Type*, *Lanes* [`0..3`], and the options of *Dispatch* | Events dealt out to lanes |

The last four read their parameter list and port names from the
signature of their opcode (invariant 1). *Lane Numbers* with Key on a
key that is not a number is a node error.

### 5.4 The adapter

`ControlSignalGraphCompiler`:

- Input and Output nodes call `AddInputLanes` and `AddOutputLanes`
  when *Lanes* or `{i}` is present.
- Lane nodes call `AddLaneNode`.
- `ControlSourceNode` gains lanes (§6.1): each connected port becomes
  one `AddInputLanes`.
- Operation nodes are passed as today. The builder infers their lanes.

### 5.5 Showing lanes in the graph window

A wire with 24 lanes looks like a wire with one. Spike G2 (§10)
decides what can be shown:

- If a port's display name can be set from the last compile without
  renaming the port, an output port that carries N > 1 lanes shows
  `×N` after its name.
- If not, nothing is drawn. Lane counts then appear in three places
  only: error messages, the tooltip of an Output node's *Name* option
  (which says where the keys come from), and the target's Inspector
  (§7.3).

### 5.6 Layout and tooltips

`ControlGraphLayout` estimates node sizes from port and option counts.
Add the new nodes and the new *Lanes* option to its estimates, and
check the estimates against the rendered width as
`ControlNodeTooltipTests` does. Nodes with a *Lanes* or *Keys* text
option are wide nodes (`ControlNode.WideStylesheet`).

## 6. Lanes in the XAS 2 nodes (L3)

In `Packages/com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs` and
`ControlSignalNodes.cs` (`ControlSourceNode`). The request grammar,
`Xas2Request`, `Xas2Sampler` and the mixer are not edited: a node with
N lanes writes N ordinary request names.

### 6.1 `ControlSourceNode`

```csharp
/// The keys of the node's lanes, or null for a node with one lane.
public virtual IReadOnlyList<string> LaneKeys => null;

/// Describes the input behind an output port for one lane.
public virtual bool TryDescribeOutput(int port, int lane, out ControlSourceOutput output, out string error);
```

The existing `TryDescribeOutput(port, ...)` stays and describes a node
with one lane. The default lane overload calls it.

### 6.2 The *Lanes* option

Every XAS 2 node gains a text option *Lanes*, placed just above
*Source*, empty by default. When it holds a lane set:

- `{i}` in **any text option** of the node is replaced by the lane's
  key before the request is built: *Signal*, *Stream*, *Label*,
  *Channel*, *Minimums*, *Value*, *Label Map*, *Offset* and the
  duration options.
- Every connected output port carries one lane per key.
- A lane set with no `{i}` in any text option is a node error: every
  lane would be the same request.
- `{i}` with *Lanes* empty is a node error.

| Wanted | Node | Options |
| --- | --- | --- |
| The loudness of every stem | XAS Window | *Signal* `{i}.loudness`, *Lanes* `bass, drums, instruments, melody` |
| A punch per drum class | XAS Envelope | *Stream* `drums.hits`, *Label* `{i}`, *Lanes* `kick, snare, hat` |
| A punch per accent level | XAS Envelope | *Stream* `director.accents`, *Minimums* `level={i}`, *Lanes* `1..5` |
| Onsets per band | XAS Envelope | *Stream* `mix.onsets`, *Channel* `{i}`, *Lanes* `full, low, mid, high` |
| The seven bands | XAS Value | *Signal* `mix.band.{i}`, *Lanes* `sub, bass, lowmid, mid, highmid, presence, air` |
| Three unrelated signals | XAS Value | *Signal* `{i}`, *Lanes* `harmony.majorness, harmony.tension, harmony.clarity` |

Number options (*Element* of XAS Value, *First* of XAS Elements) take
no placeholder. XAS Elements covers elements.

`CollectWarnings` checks every lane's request against the reference
file, and names the key in its warning. `Xas2SelectionWriter` and
`Xas2ClipReport` read the compiled graph's inputs, so they see lanes
as the separate requests they are; confirm each with a test.

### 6.3 XAS Elements as one wire

XAS Elements gains an option *Outputs*: **Ports** (default, as today)
or **Lanes**. With Lanes:

- The node has one output port, `Out`, with *Count* lanes and keys
  `0` .. `Count−1`. The keys do not change with *First*, as the port
  names do not today.
- *Count* may go up to 64.
- Lane `k` is the request the port `Out k` makes today. The 24 bands
  of `mix.spectrum` are one node, where Phase 9 needs two.

## 7. Route groups (R1)

In `Packages/com.sonosthesia.signals/Runtime/Core` and
`Editor/ControlSignalTargetEditor.cs`.

### 7.1 Data

```csharp
public enum ControlRouteGroupTargets { Children, List }

[Serializable]
public sealed class ControlRouteGroup
{
    [SerializeField] private bool enabled = true;
    [SerializeField] private string output;        // "spectrum.{i}.height"
    [SerializeField] private string lanes;         // a lane set, or empty
    [SerializeField] private ControlRouteGroupTargets targets;
    [SerializeField] private Transform parent;     // Children
    [SerializeField] private UnityEngine.Object[] list;   // List
    [SerializeField] private string slot;          // "transform.scale3"
}
```

`ControlSignalTarget` gains a serialized `ControlRouteGroup[]`,
`RouteGroups` and `SetRouteGroups`, beside `routes`. Scenes saved
before this phase load with an empty array.

### 7.2 Resolution

In `ResolveRoutes`, after the routes, for each enabled group:

1. **Names.** With *Lanes* filled: `TryFormat` of *Output* for each
   key. With *Lanes* empty: every output of the graph that
   `TryMatch`es *Output*, in the graph's order, which is lane order
   (§4.4).
2. **Objects.** *Children*: the direct children of *Parent*, in
   sibling order, that have the slot. *List*: the entries in order.
3. **Pairs.** Name `k` goes to object `k`, through the code path a
   route uses (`TryFindSlot`, the kind and type check,
   `CreateRouteWriter`).

Problems go to `target.Problems`, and a bad group never stops the
others (invariant 8):

- No output matches: *Route group 'spectrum.{i}.height': the graph has
  no output that fits.*
- The counts differ: *Route group 'spectrum.{i}.height': 24 outputs
  and 23 objects under 'Bars'.* The pairs that exist are still made.
- A pair that fails is worded as a route's failure is. A group reports
  at most three of them, then *and N more*.

This is setup work: strings and lists are allowed in it. The route
writers it adds are the existing ones, so writing allocates nothing.

Reordering children in the Hierarchy does not rebuild a target in
Edit Mode. The Inspector gets a *Rebuild* button, and `Manual.md`
says so.

### 7.3 Inspector

`ControlSignalTargetEditor` is UI Toolkit. Add, under the routes:

- The list of groups, with add, remove and reorder. *Parent* shows for
  Children; the object list, with add and remove, shows for List.
- Under each group, a line with what it resolved to: *24 of 24
  routes, spectrum.0.height … spectrum.23.height*.
- The summary line counts group routes with the others.

Check it by building it from code and reading its fields: capturing
the Inspector has crashed the Editor (`AGENTS.md`).

## 8. The Phase 9 scenes, reorganised (H1, H2)

In `ReactiveGeometry/Assets/Editor/Phase9`. The scenes keep their
paths, names, Timelines and output names. Only the builders change;
the scenes are regenerated.

### 8.1 Hierarchy

Every generated scene has exactly one root.

```text
07_Spectrum                        the root, named after the scene file
├── Stage
│   ├── Main Camera                with an AudioListener (spike A1)
│   ├── Directional Light
│   ├── Floor
│   ├── Title
│   └── Caption
├── Playback
│   ├── Control Target
│   └── Timeline                   the director and the Audio Source
└── Content
    ├── Spectrum                   one group per family of elements
    │   ├── Bars                   a lane group: only the lane objects, in lane order
    │   │   ├── band 0
    │   │   └── ...
    │   ├── Groups                 a lane group
    │   └── Labels                 the static labels of the family
    ├── Bands
    ├── Onsets
    └── Readouts
```

Rules:

- Every group has an identity transform at the origin, so that no
  object moves in the world. The D0 scene tests and the captures of
  Phase 9 §17.4 must still hold.
- A **lane group** holds exactly the objects one route group writes
  to, in lane order, and nothing else. Its static labels go in the
  family's *Labels* group.
- Families follow the comment blocks and the `kit.Has(...)` blocks of
  the builders: one family per block. The physics scenes group what
  they have: *Arena* (floor and walls), *Bodies*, *Fields*,
  *Emitters*, *Flags*, *Rope*.
- No object is more than four levels below the root.

Kit changes (`Phase9DemoKit`):

- `Stage` creates the root and the three groups, and parents what it
  makes.
- `Group(name)` returns a scope (`IDisposable`). Everything the kit
  creates inside it becomes a child of the group. Scopes nest.
  Objects that builders create themselves (`new GameObject`,
  `Primitive`) go through a kit method that parents them.
- `Finish` asserts that the scene has one root.

### 8.2 Graphs with lanes

Convert every element that repeats. The output names in the last
column are the ones Phase 9 produces today. They must not change:
the D0 tests read them, and §11 compares every scene before and after.

| Scene | Element | Lanes from | Outputs today |
| --- | --- | --- | --- |
| D0 | 8 spectrum bars | XAS Elements, *Outputs* Lanes | `spectrum.0.height` .. `spectrum.7.height` |
| D2 | 4 beat lamps | Lane Switch, `1..4` | `beat.1.glow` .. `beat.4.glow` |
| D2 | 3 confidence bars | XAS Value, a list of signals | `pulse.confidence.height`, ... |
| D3 | 12 chroma spheres | XAS Elements, Lanes | `chroma.0.scale` .. `chroma.11.scale` |
| D3, D4 | bars of three signals | XAS Value, a list | `harmony.majorness.height`, ... |
| D4 | 5 accent lamps | XAS Envelope, *Minimums* `level={i}`, `1..5` | `accent.level.1.glow` .. |
| D5 | per stem: column, colour, brightness, onsets, rings | XAS Window, Value and Envelope with the stems as a list | `<stem>.loudness.height`, `<stem>.colour`, ... |
| D6 | per drum class: pad scale, glow, count | XAS Envelope and XAS Events, *Label* `{i}` | `<class>.pad.scale`, `<class>.pad.glow`, `<class>.count.0` |
| D7 | 24 bars, 8 groups | XAS Elements, Lanes (one node for the 24) | `band.0.height` .. `band.23.height`, `group.0.height` .. |
| D7 | 7 bands, 4 onset lamps | XAS Value and XAS Envelope with lists | `mix.band.sub.height`, ..., `onsets.full.glow`, ... |
| D8 | 12 keys per lane | Lane Switch, `0..11` | `<stem>.c.glow`, `<stem>.c.sharp.glow`, ... |
| P5 | an emitter per drum class | XAS Events, *Label* `{i}` | as built today |
| P6 | a body per stem; 8 rope plucks | lists; Lane Dispatch | as built today |

Notes:

- Read the exact names from the current graphs before converting
  (`Kit.Slug` builds them). Where a key cannot produce today's name
  (D8's `c.sharp` from `C#`), give the Output node its own *Lanes*
  list.
- D8 has two stems and twelve keys each. Lanes do not nest, so the
  builder still loops over the stems, and the keys are lanes.
- A lamp's colour per lane comes from *Lane Numbers* (Fraction) into a
  *Gradient*, or from a *Lanes* node of colour constants where the
  colours follow no gradient (D2: the first lamp differs).
- Each converted element uses one route group on its lane group
  (Children). Elements that do not repeat keep their routes.

Kit changes: helpers that take a wire of lanes and make the row of
objects, their lane group and its route group (`Bars`, `Lamps`,
`Scales`), beside the single-element helpers that stay.

## 9. The master scene (V1, V2)

### 9.1 Layout of what is added

```text
Assets/Showcase/Runtime/           assembly Sonosthesia.ControlSignals.Showcase
    ShowcaseView.cs                one MonoBehaviour per file
    ShowcaseHost.cs
    ShowcaseCatalogue.cs           ScriptableObject
    ShowcaseFade.cs, Showcase.uxml, Showcase.uss
Assets/Editor/Phase10/Phase10Showcase.cs      the builder and its menus
Assets/TestScenes/ControlSignalsPhase10/
    Showcase.unity
    ShowcaseCatalogue.asset
    ShowcaseMusic.playable         the audio track of the demo track, alone
    ShowcasePanel.asset            UI Toolkit panel settings
```

The master scene is kept out of `ControlSignalsPhase9/Display` and
`/Physics` because `Scene_PlaysWithoutProblems` plays every scene it
finds there.

Menus: *Sonosthesia > Control Signals > Phase 10 > Create Showcase
Scene*, and *Add Showcase Scenes To Build Settings* (§9.6).

### 9.2 `ShowcaseView` (on the root of each scene)

Added by `Phase9DemoKit.Stage`. Serialized references, set by the
kit: the director, the target, the Audio Source, the camera, the
*Stage* group.

| Situation | What it does |
| --- | --- |
| The scene is opened and played on its own | `Start` plays the director. The scene behaves as in Phase 9 |
| The scene is loaded by a host (`ShowcaseHost.Current` is set when the view wakes) | It registers with the host and does not play. The host calls `Enter` |

The kit sets `playOnAwake` to false on the director, so that a hosted
view never starts at time 0 with sound for a frame. The view is what
starts a director in both situations. Edit Mode scrubbing does not
depend on it.

`Enter(host)`:

1. Disables the view's camera and its AudioListener. The host's camera
   takes the view camera's position, rotation and field of view.
2. Silences the view's sound (spike V2 decides how).
3. Sets the director to the host's time and makes it follow the host
   (spike V1 decides how).

The view keeps its own light, floor, title and caption: they belong
to its look, and only one view is alive at a time.

### 9.3 `ShowcaseCatalogue`

A `ScriptableObject` written by the builder: an ordered list of
entries, each with a group (*Display* or *Physics*), a title (the
scene's title, as its builder gives it), and the scene's path.

It lists the fifteen scenes that play the demo track. D0 is left out:
it plays the conformance fixture, which has no sound and another
length (§15 row 3).

### 9.4 `ShowcaseHost` and the master scene

```text
Showcase                           root
├── Host                           ShowcaseHost, PlayableDirector, Audio Source
├── Camera                         Camera, AudioListener; the kit's default pose and background
└── Interface                      UIDocument: the panel and the fade
```

- **Music.** The host's director plays `ShowcaseMusic.playable` (one
  Audio track with the demo track's audio, the same length as
  `DemoTimeline.playable`) on the DSP clock, looping. It starts once
  and is never stopped, rebound or rebuilt while views change.
- **Clock.** `host.Time` is that director's time. Views follow it.
- **Panel** (UI Toolkit, a runtime panel): a dropdown of the
  catalogue's entries (*Display · Structure*, ...), *Previous* and
  *Next* buttons, the left and right arrow keys, and the track time
  (`1:23 / 4:10`). Spike V3 confirms the dropdown works in Play Mode
  with the Input System package.
- **Fade.** A full-screen element under the panel, in the scenes'
  background colour, whose opacity the host animates. The panel stays
  visible and usable during a fade.

### 9.5 Changing view

`host.Show(index)`:

| Step | What happens | Default length |
| --- | --- | --- |
| 1 | The fade goes to opaque | 0.25 s |
| 2 | The old view's scene is unloaded, and the host waits for it | |
| 3 | The new scene is loaded additively and made the active scene, so that its lighting settings apply | |
| 4 | The view's `Enter` runs. The host waits two frames, so the first evaluation, the first text and the first physics step happen unseen | 2 frames |
| 5 | The fade goes to clear | 0.35 s |

Rules:

- The music plays through every step.
- One view is loaded at a time. The physics scenes change gravity and
  wind for the whole world, and step 2 lets `PhysicsWorldControlSlot`
  restore gravity before the next view exists.
- A `Show` during a change is remembered, and only the latest one is
  run when the current change ends.
- Fades run on unscaled time.
- The first view is shown at start, from a serialized start index.
- The dropdown always shows the view that is loaded or loading.

In the Editor the host loads scenes by path with
`EditorSceneManager.LoadSceneAsyncInPlayMode`, so nothing needs to be
in the Build Settings. In a player it uses `SceneManager` with the
same paths.

### 9.6 Build Settings

*Add Showcase Scenes To Build Settings* adds the master scene and the
catalogue's scenes to `EditorBuildSettings`. It is run by hand, never
by *Create Showcase Scene*, and its change is not committed in this
phase. A player build is not a gate (§12, §15 row 4).

## 10. Spikes (M0)

Each is a small test or scratch script with a yes or no answer,
written into §16 before the milestone that depends on it starts.

| Spike | Question | If no |
| --- | --- | --- |
| G1 | Does a node option of type `string[]` or `List<string>` draw with add and remove (in the node, or in the Inspector with `ShowInInspectorOnly`), keep its items across save and reload, and raise `OnGraphChanged` when edited? | Lists are text and ports only (§5.2, forms 1 and 2) |
| G2 | Can an output port show `×N` after its name without its name changing (wires must survive), set from the last compile, and does the node redraw when the count changes? | Nothing is drawn (§5.5) |
| G3 | Do `{` and `}` typed into a delayed text option reach the node unchanged, and does a request name built from a substituted option still round-trip through `Xas2Request.TryParse`? | Choose another placeholder (`<i>`), and say so in §16 |
| V1 | How does a view's director follow the host with no resets? Try (a) both on the DSP clock, the view's time set once at `Enter`; (b) the view in Manual mode, time set and evaluated by the host each frame. Measure over 60 s with three changes of view: the difference between the two times each frame, and the number of discontinuities the view's target reports after its first frame | Take the mode with zero discontinuities and the smaller difference. If neither has zero, the host moves the XAS 2 clock itself: record what was tried |
| V2 | Does muting the view's Audio Source silence its Timeline audio track? | Unbind the audio track on the view's director before it plays, or set its audio output's weight to 0 |
| V3 | Does a UI Toolkit `DropdownField` in a runtime panel open, select and call back in Play Mode, with the Input System package as the only input handler? Capture the Game view with it open | uGUI with `TMP_Dropdown` (`com.unity.ugui` is installed) |
| V4 | Unload, then load additively, then `SetActiveScene`: does the old view's target unbind cleanly (no problems, no errors), is `Physics.gravity` restored after P3, and how long does each scene take to load (ms)? | Deactivate the old root before unloading; lengthen the fade to cover the slowest load |
| A1 | Do the Phase 9 scenes make sound in Play Mode today, with no AudioListener in them? Check the Console for *There are no audio listeners in the scene* | The kit adds an AudioListener to the stage camera (already planned in §8.1); record that Phase 9 scenes were silent |

Play Mode ticks only while the Editor is the active application when
`runInBackground` is 0. Phase 9 ran its Play Mode tests from the
command line, so this may not matter; if a spike stalls, check that
first.

## 11. Testing

Baseline counts are those of `AGENTS.md` (2026-12-11, after Phase 9).
Every existing assembly must pass with its count unchanged or raised
only by the tests listed here.

| Area | Assembly | Tests |
| --- | --- | --- |
| Lane sets | `Sonosthesia.Signals.Tests.EditMode` | Ranges, steps, lists; every error of §4.1; `TryFormat` with `{i}`, `{i:00}`, several placeholders and a format on a text key; `TryMatch` is the reverse of `TryFormat` |
| Lowering | same | A chain on 8 lanes equals 8 hand-made chains (`ControlGraphData`, apart from labels). A single input shared by all lanes. Port defaults in every lane. State per lane (two Smooth lanes with different inputs). `Seed + k` (two Brownian lanes differ; one lane equals the unlaned node). Event lanes. Every graph of the existing tests gives the same data as before |
| Inference errors | same | Each check of §4.3, with the node and port it is reported on; a cycle reported once; an error in a lowered copy reported once; the 64 lane limit; the operation budget on the lowered graph |
| Lane nodes | same | Each `ControlLaneOp` against the graph it stands for: Pack and Unpack round trip, Pick, Numbers (Key, Index, Fraction, and no operation when it feeds a port), Reduce in each mode against a direct sum, the four gathered nodes against `SwitchN`, `SelectN`, `Merge` and `Dispatch` |
| Allocation | same | `SteadyStateEvaluation_DoesNotAllocate` stays at 0 bytes, and a second run of it on a graph with lanes and a route group |
| Route groups | same | Children and List; *Lanes* filled and empty; order follows siblings; the count mismatch still makes the pairs that exist; no match; a bad pair among good ones; at most three reported; a disabled group; a group and a route to the same slot |
| Editor nodes | `Sonosthesia.Signals.Tests.EditMode` (it references the Editor assembly; it has no node tests yet, so model them on `Xas2NodeTests`) | Input and Output with *Lanes* compile to the expected names; each error of §5.1; each lane node compiles; a graph saved before this phase compiles to the same asset |
| XAS lanes | `Sonosthesia.Signals.Xas.Tests.EditMode`, `Xas2NodeTests` | Each row of §6.2 compiles to the request names written by hand; the two errors; XAS Elements with Lanes gives the names its ports give, and 24 in one node; the reference-file warning names the key; the selection writer and the clip report list every lane's request. Lane requests join the scrub-exactness and allocation runs of `Xas2SourceTests` |
| Tooltips and layout | `Sonosthesia.ControlSignals.SceneTests` | `ControlNodeTooltipTests` and `ControlGraphLayoutTests` pass with the new nodes and every regenerated graph |
| Scenes before and after | same | The baseline of M5 (§13): for each of the sixteen scenes, the set of output names is the same, and every output without memory has the same value (to 1e-5) at the 20 times. The D0 tests of Phase 9 pass unchanged |
| Hierarchy | same | Each generated scene has one root with *Stage*, *Playback* and *Content*; every route group's object count equals its output count; `target.Problems` is empty; no object deeper than four levels |
| Target Inspector | `Sonosthesia.Signals.Tests.EditMode` (the target's Inspector has no tests yet) | Built from code: group rows, the resolved line, the *Rebuild* button |
| Views on their own | `Sonosthesia.ControlSignals.PlayModeTests` | The existing `Scene_PlaysWithoutProblems` cases and the P1 test pass on the regenerated scenes: a view with no host plays as before |
| The master scene | same, new `ShowcasePlayModeTests`, ignored without the demo track | After start: one view loaded, no problems. `Show` of four views in turn (a display scene, P1, P3, P7): after each, exactly one view scene is loaded, its director is within 50 ms of the host's time, its target has no problems, and the Console has no errors. The host director's time never goes back except at the loop, and its Audio Source plays throughout. `Physics.gravity` is the project's value after leaving P3. Three `Show` calls in consecutive frames end on the last with one view loaded. Captures to `Temp/Phase10Showcase`: mid-fade, and each view after its fade |

Run Play Mode tests with `--mode playmode --async-tests true`
(`AGENTS.md`).

## 12. Out of scope

- **Wide values as textures or buffers** (`FUTURE.md` §1). The joining
  point is on the consumer side: a slot that takes every lane of an
  output as one buffer (a shader array or a one-row texture), and
  later an XAS request that fills a buffer directly for signals wider
  than 64. Nothing in this phase stores lanes anywhere but in the
  registers, so neither is blocked.
- **A runtime loop over lanes** (one operation run over N adjacent
  registers). The builder knows the lanes, so it can be added without
  changing a graph. Measure first.
- **Nested lanes** (stems × pitch classes on one wire).
- **More than 16 lanes on the gathered nodes** (raising
  `MaximumPortCount`).
- **Lanes on the XAS version 1 preset nodes and on Control Curve
  channels.** A Control Curve channel can already be read with an
  Input node and a lane set.
- **A player build of the showcase.** The code path exists (§9.5) and
  is not verified.
- **D0 in the master scene**, a cross-dissolve, thumbnails, and a
  transport (pause, seek) in the panel.
- **The preset nodes** of `FUTURE.md` §2.

## 13. Milestones

Stages A and C touch different files and can be built by different
agents at once after M0. Stage B needs stage A. M7 edits one method
of the kit and comes after M6.

| Milestone | Owns (no other milestone edits these) |
| --- | --- |
| M1 | `Runtime/Compilation/ControlLaneSet.cs`, `ControlGraphBuilder.cs` and any new file beside it for lowering |
| M2 | `Editor/Graph/ControlSignalNodes.cs`, `ControlLaneNodes.cs`, `ControlSignalGraphImporter.cs`, `ControlGraphLayout.cs`, `ControlNodeDocs.cs` |
| M3 | `com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs` |
| M4 | `Runtime/Core/ControlSlots.cs`, `ControlSignalTarget.cs`, `Editor/ControlSignalTargetEditor.cs` |
| M5, M6 | `Assets/Editor/Phase9/*`, `Assets/TestScenes/ControlSignalsPhase9/*`, `Assets/Tests/EditMode/*` |
| M7 | `Assets/Showcase/*`, `Assets/Editor/Phase10/*`, `Assets/TestScenes/ControlSignalsPhase10/*`, `Assets/Tests/PlayMode/ShowcasePlayModeTests.cs`, and `Phase9DemoKit.Stage` |

M2 adds the lane members of `ControlSourceNode` (§6.1) because that
class is in a file it owns; M3 uses them.

Each milestone updates `Manual.md` and `Design.md` for what it adds,
in the same change (`AGENTS.md`, *Docs*). M8 reads them through as a
whole.

### M0 - Spikes

The eight spikes of §10. G1 to G3 come before M2, V1 to V4 before M7,
A1 before M5.

**Gate:** each spike has its answer in §16, and the plan is amended
where an answer is no.

### Stage A: arrays in graphs

#### M1 - Lanes in the builder (L1)

§4, with the lane set, lowering, inference, lane node and allocation
tests of §11.

**Gate:** `Sonosthesia.Signals.Tests.EditMode` passes. Every graph the
existing tests build gives the same data as before.
`SteadyStateEvaluation_DoesNotAllocate` is still 0 bytes.

#### M2 - Lanes in the editor (L2)

§5, with the editor node, tooltip and layout tests.

**Gate:** the tests pass. In a scratch graph made by hand in the
Graph Toolkit window: an Input with `band.{i}` and `0..7`, a Remap and
an Output with `bar.{i}` import as 8 inputs, 8 operations and 8
outputs. Capture the graph window (`unity command capture
editor_window` works for it) and look at it; say in §16 what the
lanes look like.

#### M3 - Lanes in the XAS 2 nodes (L3)

§6, with the XAS lane tests.

**Gate:** `Sonosthesia.Signals.Xas.Tests.EditMode` passes, with the
lane requests in the scrub-exactness and allocation runs.

#### M4 - Route groups (R1)

§7 and their tests. Needs only `ControlLaneSet` from M1.

**Gate:** the route group tests pass. A scene saved before this phase
opens with its routes intact and an empty group list.

### Stage B: the scenes

#### M5 - Baseline and hierarchy (H1)

1. **Baseline first, before any builder changes.** With the demo
   track imported, an explicit test writes
   `Temp/Phase10Baseline/<scene>.json` for each of the sixteen scenes:
   the output names, and every output's value at 20 times across the
   track. It also records each graph's node count and each compiled
   graph's operation count, for §16.
2. §8.1: the kit's root, groups and scopes; the builders' families.
3. Regenerate every scene (*Phase 9 > Create All*).

**Gate:** the comparison with the baseline passes (the graphs did not
change in this milestone, so every value must match). The hierarchy
test passes. The Phase 9 scene tests pass. Two scenes are opened and
their Hierarchy window captured and looked at.

#### M6 - Graphs with lanes (H2)

§8.2: the kit's lane helpers, each builder converted, the scenes
regenerated.

**Gate:** the comparison with the baseline passes: same output names,
same values. The compiled operation counts equal the baseline's, or
§16 explains each difference. The graph of D7 has at most a quarter of
the nodes it had, and every converted graph has fewer. The layout and
tooltip tests pass. Each display scene is captured at one time and
compared by eye with its Phase 9 capture. The graphs of D3 and D7 are
opened in the Graph Toolkit window, captured and looked at.

### Stage C: the master scene

#### M7 - Showcase (V1, V2)

§9: the runtime assembly, the view component added by the kit, the
catalogue, the builder, the master scene. Regenerate the Phase 9
scenes after the kit change.

**Gate:** the master scene tests and the views-on-their-own tests
pass. The captures in `Temp/Phase10Showcase` are looked at: the panel
is readable, the mid-fade capture is the background colour with the
panel on it, and each view looks as its own scene does. The longest
change of view (from the `Show` call to the end of the fade) is
measured and written into §16; the target is under one second.

**Owner check (cannot be done by an agent):** play the master scene
with sound and change views. The music should carry through with no
gap, click or restart. §16 lists this as not verified until the owner
has done it.

### M8 - Documentation and results

- `Manual.md`: a section on lanes in §3 (lane sets, `{i}`, keys, what
  runs per lane, the limits), the lane nodes and the *Lanes* options
  in §4, route groups in §6, the hierarchy and the master scene in
  §10, new symptoms in §11, new limits in §12.
- `Design.md`: lowering in §5 (a new §5.4), the budgets of §5.3, the
  source node lanes in §5.2 and §9.4, route groups in §10.1, XAS
  lanes in §12.1, a recipe in §15 (*an operation needs nothing to
  work with lanes; name a random parameter `Seed`*), §16 and §17.
- `AGENTS.md`: the layout table, the test counts, a line on lanes
  under *Recipes*, the showcase under *Demo scenes*.
- `FUTURE.md`: add the items of §12 that are not there; keep *Wide
  values as graph types* and point it at §12.
- Section 16 of this document, in the shape of Phase 9 §17: spikes,
  what was built and where, deviations, measurements (node and
  operation counts before and after, evaluation cost per scene, scene
  load times, the length of a change of view), tests before and
  after, what was not verified.

**Gate:** every assembly of `AGENTS.md` passes; the counts in its
table are updated.

## 14. Risks

| Risk | Mitigation |
| --- | --- |
| Lanes are invisible on a wire, so a graph is hard to read | Spike G2 for a marker; errors always name both lane counts and the port that set them; the lane nodes and `{i}` names are visible |
| A conversion changes a value and no test notices | The baseline of M5, compared after M5 and again after M6, on all sixteen scenes |
| Lowering reports one mistake 24 times | One report per original node and port (§4.4), with a test |
| Lanes with the same seed move together | `Seed + k` (§4.4), with a test |
| A typed range makes hundreds of outputs | The 64 lane limit, checked when the lane set is parsed |
| Old graphs and scenes change on reimport | A graph with no lanes must give the same data (§4.5); routes are untouched and groups start empty (§7.1) |
| The view drifts from the music, or resets its stateful nodes | Spike V1 measures both; the master scene test holds the view within 50 ms |
| A view makes sound, or starts at 0 for a frame | `playOnAwake` off and the view starts the director (§9.2); spike V2 |
| Two physics scenes alive at once fight over gravity and wind | One view at a time; unload before load (§9.5) |
| A load hitch is visible | The fade covers it, plus two frames before fading in; spike V4 sets the fade from the slowest load |
| The music cannot be judged by a test | The tests check that the Audio Source plays and that the clock never jumps; the owner check of M7 covers the ear |
| The demo track is absent on another machine | As in Phase 9: D0 and every unit test use the committed fixture; the master scene tests are ignored without the track |

## 15. Decisions to confirm

Each has a recommended answer; the plan assumes it.

| # | Question | Recommendation |
| --- | --- | --- |
| 1 | The placeholder is `{i}` and not `XX`? | Yes (§3.3) |
| 2 | At most 64 lanes, and no nesting? | Yes. Raise the limit later if a scene needs it |
| 3 | D0 stays out of the master scene? | Yes: it plays another file with no sound. The alternative is to list it and pause the music while it shows |
| 4 | A player build of the showcase is not a gate? | Yes. It joins the player build check of `FUTURE.md` §6 |
| 5 | A route group with *Lanes* empty takes every output that fits its pattern? | Yes: the lane count is then typed in one place, the graph |
| 6 | Seeds differ per lane? | Yes. The alternative is identical lanes, which no demo wants |
| 7 | Directors no longer play on awake; the view starts them? | Yes. A scene without a `ShowcaseView` would not play, and every generated scene has one |
| 8 | The showcase code lives in `Assets/Showcase`, not in a package? | Yes |
| 9 | If spike G1 fails, lists on nodes are text and ports only? | Yes |

## 16. Results

Built on 2026-12-12, M0 to M8 in order, by one agent across two
sessions. The §15 defaults were taken as recommended. Nothing is
committed.

### 16.1 Spikes

| Spike | Answer | Notes |
| --- | --- | --- |
| G1 | **Not verified** | A `string[]` option compiles, but whether the window draws it with add and remove, and whether edits raise `OnGraphChanged`, can only be seen and clicked in the window, which the command line cannot do. Per §15 row 9, lane sets are text and ports only; §5.2 form 3 was not built |
| G2 | Yes | `Phase10LaneSpikeTests.G2`: a port's display name set from outside changes after `DefineNode` while its name and wires stay. Built as `Name ×N` from the last compile (`ControlSignalGraph.ShowLanes`). In the window (capture `Temp/Phase10/M2_scratch.png`, the M2 scratch graph): *Value ×8* on the Input, *Out ×8* on Lane Numbers and Remap, nothing on Reduce Lanes' output; wires look like any other |
| G3 | Yes | `G3`: `{` and `}` typed into a delayed text option reach the node and survive save and reload. The request names built from substituted options round-trip through `Xas2Request.TryParse` (`Xas2NodeTests`, M3) |
| V1 | **Clock** | `ShowcaseSpikePlayModeTests.V1`, 60 s per mode with three changes of view, and one 120 ms frame 5 s into each view. *Clock* (both directors on the DSP clock, the view's time set once at `Enter`): no discontinuity after the first frame, the view a constant 10 to 20 ms behind the music. *Manual* (the host sets the view's time and evaluates it in `LateUpdate`): no offset, but every 120 ms frame was a *Seek* (five in four views), because `director.Evaluate()` passes no frame delta and the tracker's tolerance falls to its 50 ms minimum. Without the long frame both had zero discontinuities (Clock 2 to 4 ms behind at about 800 frames per second). Clock was taken; `ShowcaseHost.Follow` keeps Manual as an option |
| V2 | **No**: the fallback | `Phase10SpikePlayModeTests.V2`, the RMS of `AudioListener.GetOutputData` with D1 playing on its own: 0.757 playing; 0.601 and, in a second run, 0.126 with its Audio Source muted; 0.758 with the director's audio output at weight 0; **0.000 with the source's volume at 0**. The view silences itself by volume |
| V3 | Yes, with the Editor focused | `ShowcaseSpikePlayModeTests.V3`: with a mouse and a keyboard added to the Input System (the project's only input handler; no Event System), a click on the dropdown opened its menu (15 entries, capture `Temp/Phase10Spikes/V3_open.png`), a click on the third entry changed the view, and the right arrow key changed it again. The first run, before the diagnostics were added, failed at the first click (the menu did not open); the next two passed with `Application.isFocused` true. The test sets the Input System to take input whatever the focus, and restores it |
| V4 | Yes | `Phase10SpikePlayModeTests.V4`: each of the fifteen views loaded additively, made active, played 1.5 s and unloaded, in turn. No problems, no Console errors, gravity back to (0, −9.81, 0) after each. Load times in §16.4; the slowest is 83 ms to the second frame, well inside the 0.25 s fade |
| A1 | **The scenes were silent** | No Phase 9 scene had an Audio Listener (§2.3), so none could be heard. The kit now adds one to the stage camera (M5); V2 then measured the sound |

### 16.2 What was built

| Part | Where |
| --- | --- |
| L1 lane sets, inference, lowering; `LaneCount`, `LaneKeys`, `OperationCount` on the result | `com.sonosthesia.signals/Runtime/Compilation/ControlLaneSet.cs`, `ControlGraphBuilder.Lanes.cs`, `ControlGraphBuilder.cs` |
| L2 *Lanes* on Input and Output, the nine lane nodes, `×N` on ports, the lane members of `ControlSourceNode` | `Editor/Graph/ControlSignalNodes.cs`, `ControlLaneNodes.cs`, `ControlSignalGraph.cs`, `ControlSignalGraphImporter.cs` |
| L3 *Lanes* and `{i}` on every XAS 2 node; XAS Elements *Outputs* Lanes | `com.sonosthesia.signals.xas/Editor/V2/Xas2Nodes.cs` |
| R1 route groups, their resolution and Inspector | `Runtime/Core/ControlSlots.cs` (`ControlRouteGroup`), `ControlSignalTarget.cs`, `Editor/ControlSignalTargetEditor.cs`, `Editor/ControlRouteGroupDrawer.cs` |
| H1 the hierarchy; H2 the lane helpers and the converted builders | `Assets/Editor/Phase9/Phase9DemoKit.cs`, `Phase9DisplayScenes.cs`, `Phase9PhysicsScenes.cs`; all sixteen scenes regenerated |
| V1 `ShowcaseView`; V2 `ShowcaseHost`, `ShowcaseCatalogue`, `ShowcaseFade`, the panel | `Assets/Showcase/Runtime` (assembly `Sonosthesia.ControlSignals.Showcase`) |
| The builder and its two menus | `Assets/Editor/Phase10/Phase10Showcase.cs` → `Assets/TestScenes/ControlSignalsPhase10` (`Showcase.unity`, `ShowcaseCatalogue.asset`, `ShowcaseMusic.playable`, `ShowcasePanel.asset`) |
| Tests | §16.5 |
| Documents | `Manual.md` §3.1, §3.7, §4 (*Lanes*, XAS 2 *Lanes*), §6.1, §6.3, §6.4, §10, §11, §12; `Design.md` §5.1 to §5.4, §9.4, §10.1, §12.1, §15.7, §16, §17; `AGENTS.md`; `FUTURE.md` |

### 16.3 Deviations from the plan

| Plan | Built | Why |
| --- | --- | --- |
| §5.2 form 3: lists as list fields | Not built | G1 could not be checked (§15 row 9) |
| §4.3: an Input's keys are "as given" | An `AddInputLanes` of one name is keyed `0`, whatever key it was given | Every other single lane is keyed `0`, so an Output with `{i}` fed one lane of any origin names it the same way |
| §7.3: a *Rebuild* button | The existing *Rebuild and Reset* button, which the Manual now points to | It already rebuilds the routes and groups |
| §8.1, §11: no object deeper than four levels | Five, for the parts of one element (a column under its pivot inside a lane group: Content / family / lane group / bar / column) | The bars and lamps of Phase 9 are a pivot with a child; flattening them would change what the slots scale |
| §8.1: helpers' objects go in their family | The physics helpers gather walls, piles, hooks, fields, emitters and flags in groups of their own under Content (*Arena*, *Bodies*, *Fields*, *Emitters*, *Flags*), or in their family where it is one row (the P6 hooks) | The helpers are shared by several families of a scene |
| §8.2: one Output per row | The kit's `LaneOut` gives an Output its own *Lanes* when there is one lane or when the output names differ from the wire's keys (D8 names pitch classes, its keys are 0..11) | What §4.3 allows; the names stay those of the baseline |
| §8.2: one lane wire per row | Lanes whose elements differ in a parameter that is not a port (*Scale By* in D5's onsets, the strength of P6's kicks) are split into one row per value | A node option is the same in every lane |
| §8.2: route groups with *Children* | P6's plucks use a *List* group | The links they drive (11 down to 4) are not their parent's children in order |
| §8.2 D7: two XAS Elements as lanes | One, with *Count* 24 and *Outputs* Lanes | §6.3 raised the count to 64 |
| §8.2: the operation counts equal the baseline | D5 +4, D8 +24 (§16.4) | D5's grey-to-colour Lerp takes its colours from a Lanes wire of Color Constants; D8 computes each key's hue (Lane Numbers → Scale → From HSV) instead of 12 constant colours. Every output value still matches the baseline |
| §8.2: every output keeps its object | D5's four `{stem}.colour` slots moved from the column to its pivot | The pivot is the object of the lane group; it colours the same renderer through `GetComponentInChildren` |
| §9.2: `Enter` disables the camera, listener and sound | A view that wakes while a host is alive does it in `Awake`, then again in `Enter` | Otherwise two cameras render and two listeners hear (Unity logs it) for the frames between the load and `Enter` |
| §9.2 step 2: "spike V2 decides" | The view sets its Audio Source's volume to 0 | V2 |
| §9.5: "only the latest one is run when the current change ends" | A request superseded while the fade goes out is never loaded: the host goes straight to the latest | Three requests in a row then cost one load, not two (0.71 s from the last request) |
| §9.1 layout | Also `ShowcaseTheme.tss` beside the uxml (the panel settings need a theme) | |
| §9.3: the title "as its builder gives it" | Read from the scene's *Stage/Title* text when the catalogue is built | The builders give titles in code, inside each scene method |
| §11: the hierarchy test | Also checks the root's Showcase View and that the director does not play on awake | §9.2 |
| §11: spikes | V1 to V4 are explicit Play Mode tests (`Phase10SpikePlayModeTests`, `ShowcaseSpikePlayModeTests`); G2 and G3 are in `Sonosthesia.Signals.Tests.Spikes` | Repeatable; explicit so the regular run stays short |
| §11: the showcase test leaves its scenes | It, and the spikes, end on one empty scene | The fixture physics test that runs after it built its cube among the colliders of the last view and failed |

### 16.4 Measurements and captures

**Nodes and operations**, before (the baseline of M5, written by
`Phase10BaselineTests.Write`) and after M6:

| Scene | Nodes | Operations |
| --- | --- | --- |
| D0 Fixture Showcase | 78 → 50 | 51 = 51 |
| D1 Structure | 66 = 66 | unchanged (nothing repeats) |
| D2 Musical Time | 66 → 51 | 40 = 40 |
| D3 Harmony | 58 → 26 | 27 = 27 |
| D4 Mood and Direction | 65 → 40 | 29 = 29 |
| D5 Stems and Layers | 91 → 34 | 40 → 44 |
| D6 Drums | 71 → 44 | 31 = 31 |
| D7 Spectrum | 211 → 49 (a quarter is 53) | 133 = 133 |
| D8 Notes | 125 → 63 | 74 → 98 |
| P5 Particle Fountains | 23 → 15 | 4 = 4 |
| P6 Springs | 34 → 12 | 6 = 6 |
| P1 to P4, P7 | unchanged | unchanged |

Every output name, and every value without memory at the 20 times of
the baseline (to 1e-5), is the same (`Phase10BaselineTests`, sixteen
cases). The 280 output-to-object pairs of the committed scenes were
compared by name and world position: all match, apart from D5's
colour slots (§16.3).

**The target's cost per evaluation** (`Scene_PlaysWithoutProblems`, as in
Phase 9 §17.4, final run):

In ms, Phase 9 §17.4 → now. Lanes lower to the same operations, so the
differences are the run-to-run spread Phase 9 noted (up to about 2×),
apart from D8, whose hues are now computed (§16.3).

| Scene | ms | Scene | ms |
| --- | --- | --- | --- |
| D0 Fixture Showcase | 0.091 → 0.035 | P1 Kick Shockwave | 0.005 → 0.005 |
| D1 Structure | 0.031 → 0.027 | P2 Wind | 0.011 → 0.013 |
| D2 Musical Time | 0.051 → 0.033 | P3 Gravity and Structure | 0.005 → 0.005 |
| D3 Harmony | 0.033 → 0.029 | P4 Attractor | 0.008 → 0.007 |
| D4 Mood and Direction | 0.027 → 0.028 | P5 Particle Fountains | 0.008 → 0.009 |
| D5 Stems and Layers | 0.040 → 0.046 | P6 Springs | 0.009 → 0.008 |
| D6 Drums | 0.028 → 0.040 | P7 ProcGeo Membrane | 0.008 → 0.004 |
| D7 Spectrum | 0.081 → 0.100 | | |
| D8 Notes | 0.121 → 0.080 | | |

**Loading a view** (V4, Editor): load to `isDone` 13 to 50 ms, to the
second frame 28 to 83 ms (P7 and D7 the slowest), unload 6 to 10 ms.

**A change of view** (`ShowcasePlayModeTests`, from `Show` to the end
of the fade in): 0.68 to 0.84 s in one run and 0.70 to 1.07 s in the next, for D7, P1,
P3 and P7 in turn; three requests in consecutive frames ended 0.71 and
0.98 s after the last. **The longest, 1.07 s (into D7, the heaviest
scene), misses the one-second target by 0.07 s**; every other change
met it. The Editor ran the tests with its frame rate varying. The two fades take 0.6 s of it (0.25 s and 0.35 s, the plan's
defaults), and loading 30 to 80 ms (V4); the rest is frames.

**The view against the music** after each change, over one second: at
most 14 to 39 ms behind, no discontinuity, the music heard at every
view (RMS 0.19 to 0.23).

**Captures** in `ReactiveGeometry/Temp` (not committed):

- `Phase10/M6_<scene>.png`, each display scene at a third of the track
  plus 5 s, looked at: bars, lamps and labels where Phase 9 had them;
  D3's D# label still half below the floor, as Phase 9 noted. The
  Phase 9 captures had been cleared from `Temp`, so the comparison was
  with Phase 9 §17.4's descriptions, not images.
- `Phase10/M6_D3_graph_top.png`, `M6_D7_graph_top.png`,
  `M6_D7_graph_mid.png`: the graphs in the window, readable, with
  `×24`, `×8`, `×7` and `×4` on the ports and `{i}` in the Output names.
  The title *Reduce Lanes* is cut short on its node (*Reduce La...*);
  hovering it shows the full title (§3.6 of the Manual).
- `Phase10/M5_hierarchy_D7.png`, `M5_hierarchy_P6.png`: the trees of
  §8.1.
- `Phase10Showcase/`: `start.png`, `mid-fade.png` (the background
  colour with the panel on it), and each view after its fade: each looks
  as its scene does on its own, with the panel at the bottom
  (*Previous*, the list, *Next*, `0:07 / 3:01`).

### 16.5 Tests

Run on 2026-12-12 in the running Editor, with the demo track imported.
"Before" is the table of `ReactiveGeometry/AGENTS.md` (2026-12-11,
after Phase 9).

| Assembly | Before | After | What Phase 10 added |
| --- | --- | --- | --- |
| `Sonosthesia.Signals.Tests.EditMode` | 58 | 141, all pass | lane sets and lowering (M1, 44), lane nodes and ×N (M2, 26), route groups (M4, 13) |
| `Sonosthesia.Signals.Tests.Spikes` | 4 | 6, all pass | G2 and G3 |
| `Sonosthesia.Signals.Timeline.Tests.EditMode` | 11 | 11, all pass | |
| `Sonosthesia.Signals.Timeline.Tests.Spikes` | 4 | 4, all pass | |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 119, plus 2 explicit | 131, all pass, plus 2 explicit | the XAS 2 Lanes option and Elements as lanes (M3, 12) |
| `Sonosthesia.Signals.Xas.Text.Tests.EditMode` | 6 | 6, all pass | |
| `Sonosthesia.Signals.Slots.Tests.EditMode` | 38 | 38, all pass | |
| `Sonosthesia.Xas.Tests.EditMode` | 59 | 59, all pass | |
| `Sonosthesia.ControlSignals.SceneTests` | 35, plus 1 explicit | 67, all pass, plus 2 explicit | `Phase10HierarchyTests` (16) and `Phase10BaselineTests` (16, and its explicit `Write`) |
| `Sonosthesia.ControlSignals.PlayModeTests` | 18 | 19, all pass, plus 4 explicit | `ShowcasePlayModeTests`; the spikes V1 to V4 (explicit) |
| `Sonosthesia.ModelImporter.Tests.EditMode` | 87 | 87, all pass | |
| `Sonosthesia.ProcGeo.Tests.EditMode` (regression) | 193, 14 known failures | 179 pass, 14 fail | none: the known branch-meshing failures and the `BranchPerformanceTests.Medium` wall-clock budget. Phase 10 changed nothing in ProcGeo |

### 16.6 Not verified

- **The owner check of M7**: playing the showcase with sound and
  changing views, to hear that the music carries through with no gap,
  click or restart. The tests show that the music's director plays
  throughout, that its time never goes back except at the loop, and that
  the listener hears it at every view; not how it sounds.
- **G1** (§16.1).
- **The dropdown with a real mouse.** V3 used devices added to the
  Input System, with the Editor focused; one of three runs failed
  before diagnostics were added. Whether the arrow keys also move the
  dropdown's own selection when it has focus was not checked.
- **The Inspectors on screen.** The target's route groups and their
  drawer were built from code and read (`ControlRouteGroupTests`), never
  looked at: capturing the Inspector crashes the Editor (`AGENTS.md`).
- **A player build** (§12, §15 row 4).
- **Scrubbing by hand.** The regenerated scenes were sought from code,
  with the text refreshed by hand, as in Phase 9 (its spike T1).
- **Phase 9 captures to compare with**: see §16.4.
