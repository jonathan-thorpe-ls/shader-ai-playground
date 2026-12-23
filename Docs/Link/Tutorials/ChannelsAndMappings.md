# Tutorial: channels, the hub and mappings

You make two control channels in a Unity scene, share them with the
Link hub, map one to the other with a route in the hub, and work the
same mapping inside the scene with no hub. You need **no script** for
any of it: the Link window in Unity makes the channels, plays a test
stream and shows what moves. Two optional parts follow: drawing the
streams in the scene, and making all of it from code and files.

The main part (§3 to §7) takes about twenty minutes. Last checked on
2026-12-23 ([§12](#12-how-this-was-last-checked) says which steps were
run and which were not).

![The Link window while the scene plays](Images/ChannelsAndMappings-LinkWindow.png)

*Where the main part leads: a test stream in `pulses`, and the stream
that a route in the hub makes from it in `lamps`. The scene's own map
(§6) writes `lamps-local` at the same time.*

## Contents

1. [What you build](#1-what-you-build)
2. [Before you start](#2-before-you-start)
3. [Two channels in a scene](#3-two-channels-in-a-scene)
4. [Share them with the hub](#4-share-them-with-the-hub)
5. [A mapping in the hub](#5-a-mapping-in-the-hub)
6. [The same mapping in the scene](#6-the-same-mapping-in-the-scene)
7. [Change it in one place, take it to the other](#7-change-it-in-one-place-take-it-to-the-other)
8. [Optional: draw the streams](#8-optional-draw-the-streams)
9. [The same by hand in the Inspector](#9-the-same-by-hand-in-the-inspector)
10. [Optional: all of it from code and files](#10-optional-all-of-it-from-code-and-files)
11. [When it does not work](#11-when-it-does-not-work)
12. [How this was last checked](#12-how-this-was-last-checked)
13. [Ease of use: what this tutorial found](#13-ease-of-use-what-this-tutorial-found)

## 1. What you build

```mermaid
flowchart LR
    subgraph Scene["Unity scene, client 'Tutorial'"]
        T["a test stream<br/>(or your script, §8)"] --> P([pulses])
        P --> M[Link Graph Map]
        M --> LL([lamps-local])
        L([lamps])
    end
    subgraph Hub["Link hub"]
        R["route 'pulses to lamps'"]
    end
    P -- shared readable --> R
    R -- shared writable --> L
```

The words used below, each in one line:

| Word | Meaning |
| --- | --- |
| Channel | A named place in a scene that carries streams, declared in a *Control Channel Hub* |
| Schema | The fields that every stream of a channel has |
| Stream | One thing with a beginning and an end (a pulse, a touch, a note). It holds a value for each field of the schema |
| Field | A named value of a stream: `fixed` (set at the begin), `changing` (the default) or `final` (set at the end) |
| Share | A scene's channel told to the Link hub: **readable** (the scene's streams go to the hub), **writable** (the hub's streams come into the channel) or both |
| Route | In the hub: reads one shared channel and writes another, through a **mapping graph** |
| Mapping graph | Nodes and wires from a *Source* (the fields read) to a *Destination* (the fields written). The hub and Unity work the same graph and give the same values |

Two hubs appear here and are different things. The **channel hub**
(the component *Control Channel Hub*) holds a scene's channels. **The
hub**, with no other word, is the Link hub: the program that clients
connect to.

Two windows appear too. **The Link window** is in Unity (*Window >
Sonosthesia > Link*). **The hub's window** is the hub's own.

Reference: [Control Channels Design](../../ControlChannels/Design.md),
[Link Design](../Design.md) §24 to §26,
[Channels.md](../../../Link/Specs/Channels.md) and
[Graphs.md](../../../Link/Specs/Graphs.md).

## 2. Before you start

- The `Unity/` project open in Unity 6000.7.0f1.
- Rust and Node, for the hub (`cargo` and `npm` on the `PATH`).
- The hub built, once, from the root of the repository. The first
  build takes a few minutes:

  ```bash
  Link/hub.sh build
  ```

What you make is **not committed**. Put it here:

| What | Where |
| --- | --- |
| The scene, its graph, and the scripts and prefab of §8 | `Unity/Assets/Scratch/LinkTutorial/` (make the folder in the Project window) |
| The hub session | `Link/Sessions/Tutorial.hubsession.json` |
| The exported graph | `Link/Graphs/pulses to lamps.linkgraph.json` |

None of these is ignored by git: delete them when you have finished,
the `.meta` files with them.

## 3. Two channels in a scene

1. **A new scene.** *File > New Scene*, the basic template. Save it as
   `Assets/Scratch/LinkTutorial/Tutorial.unity`. The scene's name
   matters: the hub will know the scene as the client `Tutorial`.
2. **The Link window.** *Window > Sonosthesia > Link*. It says that
   there is no hub, which is fine for now, and that the scene has no
   channel.
3. **The channel `pulses`.** Unfold **Add channel…** and set *Name* to
   `pulses`, with *Schema* left at `empty`. Press **Add field** twice
   and fill the two rows:

   | Name | Type | Mode | range |
   | --- | --- | --- | --- |
   | `x` | `float` | `fixed` | |
   | `level` | `float` | `changing` | ticked, `0` to `1` |

   Press **Add channel**. The window adds an object *Control Channels*
   to the scene, with the channel in it.

   The range says which values `level` is expected to take. It is not
   needed, but a graph can then ask for "the declared range"; without
   it, 0 to 1 is taken, with a warning.
4. **The channel `lamps`**, in the same way:

   | Name | Type | Mode |
   | --- | --- | --- |
   | `x` | `float` | `fixed` |
   | `size` | `float` | `changing` |
   | `tint` | `color` | `changing` |

5. **See a stream.** Save the scene and press **Play**. In the Link
   window, unfold `pulses` with its arrow and press **Test**. A stream
   appears under the channel, `level` rises and falls for a second,
   and the stream ends. Stop playing.

This is all a channel needs, and nothing of Link is in the scene yet.

## 4. Share them with the hub

1. **Share `pulses`.** Press **Share** on its row. The window asks to
   add a *Link Connection* and a *Link Channel Shares*: accept. The
   row says `R`: **readable**, the hub may read it.
2. **Share `lamps`.** Press **Share** on its row, unfold it, and
   beside *shared with the hub* choose **Writable**. The row says `W`:
   the hub may write it.
3. **Start the hub.** *Start hub ▾ > With its window > No session*.
   The hub's window opens, and after a few seconds the first line of
   the Link window names the hub and its address, `127.0.0.1:47400`.

   The same from a terminal: `Link/hub.sh --local-only`. That form
   opens the hub with the session it had last; press **New** in its
   bar to begin with none.
4. **Play.** Outside Play Mode a scene's channels are not declared to
   the hub, and the Link window says so (*Not in Play Mode*). In the hub's window, the
   *Hub* tab now lists the client `Tutorial`, and the *Channels* tab
   its two channels: `pulses` with access `R` and `lamps` with `W`.

   `pulses` is *not wanted*. This is the point of the design: a shared
   channel sends nothing until something in the hub asks for it.

Keep playing for the next section.

## 5. A mapping in the hub

In the hub's window, open the *Routes* tab.

1. **Make the route.** In *A new route*, name it `pulses to lamps`.
   *from* and *to* are lists of the channels shared now; they already
   say `Tutorial/pulses` and `Tutorial/lamps`. Leave `a new graph` and
   press **Make**. The route's state is **bound**. Click its row to
   open its graph.

   ![The graph view of the hub's window](Images/ChannelsAndMappings-HubGraphView.png)

   *Where things are in the graph view. This is a recorded capture of
   another route (`pad to lights`); yours has fewer nodes.*

   A new graph has a *Source* (the fields of `pulses`), a *Stream*
   (the stream's age and gate) and a *Destination* (the fields of
   `lamps`). Fields of the same name and type are wired already: here
   `x` to `x`.
2. **A size.** Press **Add a node** (or right-click the canvas) and
   choose *Shape > Remap*. Leave `in` on **declared**, which is the
   range you gave `level`, and set `out` to `0.2 … 1`. Drag from the
   Source's `level` to the Remap's `value` input, and from the Remap's
   `value` output to the Destination's `size`.
3. **A colour.** Add *Shape > Gradient*. Select it, and in the panel at
   the right set its two stops: the first blue (`#1A4DFF`), the second
   orange (`#FF991A`). Wire the Source's `level` to its `value` input
   and its `value` output to the Destination's `tint`.
4. **See it work.** In Unity, unfold `lamps` in the Link window and
   press **Test** on `pulses`. A stream appears in both channels. While
   `level` rises to 1, `size` goes from 0.2 to 1 and `tint` from blue
   to orange. The ports in the hub's window show the same values.
   Every edit of the graph takes effect at once.
5. **Keep it.** In the bar at the top of the hub's window, name the
   session `Tutorial` and press **Save as…**, to
   `Link/Sessions/Tutorial.hubsession.json`. From now on *Start hub ▾ >
   With its window > Tutorial* brings the route back.

In the *Channels* tab, `pulses` is now *wanted at 100/s* for the
fields `x` and `level`, which are what the graph reads.

## 6. The same mapping in the scene

A *Link Graph Map* works a graph between two channels of one scene. It
needs no hub, and gives the values that the hub gives.

1. Stop playing, with the hub still running. In the Link window, under
   *Routes*, press **Run in the scene** below `pulses to lamps`, and
   accept what it says it will add:

   - a channel `lamps-local`, a copy of `lamps` (a channel has one
     writer of a kind, and the hub writes `lamps`);
   - the route's graph, as the asset `pulses to lamps.linkgraph`
     beside the scene;
   - an object with a *Link Graph Map* that works that graph from
     `pulses` to `lamps-local`.

   It is one step of *Edit > Undo*.
2. Save the scene and press **Play**, unfold `lamps-local`, and press
   **Test** on `pulses`. `lamps` and `lamps-local` move together: one
   is worked in the hub, the other in the scene.

Now stop the hub (**Stop** in the Link window) and press **Test**
again. `lamps-local` still moves and `lamps` does not.

## 7. Change it in one place, take it to the other

The graph is now in two places. Under the route, the Link window says
how the two compare, starting with *graph as in the hub*. Start the hub
again with the session `Tutorial`.

- **Changed in the hub's window.** Change the Remap's `out` there. The
  Link window says *hub's graph differs*. Press **Get graph**:
  the asset in Unity is now the hub's graph.
- **Changed in Unity.** Once, in the hub's window, tab *Hub*, press
  **Accept graphs from tools: off**, which turns it on. The hub
  remembers it. Then in Unity press **Open graph**, change the Remap's
  `out`, and save the graph (the disk icon of its toolbar). The Link
  window says *changed here*. Press **Send to the hub**: the route works
  the new graph at once. If the route is open in the hub's window it
  shows the new graph there, and **Undo** brings the earlier one back.

A graph with an error is refused, and the route goes on with the one it
has. The Link window says which error.

**With a hub that does not accept graphs**, *Send to the hub* is dim.
Press **Export for the hub** in its place: it writes
`Link/Graphs/pulses to lamps.linkgraph.json`, and the hub's window,
*Routes*, then shows **Import** beside the route.

![The graph in Unity's editor](Images/ChannelsAndMappings-UnityGraph.png)

*The same graph in Unity, with live values at the ports while the scene
plays. The nodes, options and ports have the same names in both
editors.*

Nothing merges two graphs. When both were changed, the one you take
replaces the other. **Get graph** asks first when the asset was changed
in Unity, and **Send to the hub** when the hub's graph changed too.

## 8. Optional: draw the streams

The packages hold the channels and move streams between them. What
writes a stream and what draws one in the scene are yours to write.
With two scripts and a prefab, the three channels become three rows of
spheres.

![The finished scene playing](Images/ChannelsAndMappings-Scene.png)

*Top row: the streams of `pulses` as the script writes them. Middle
row: `lamps`, written by the route in the hub. Bottom row:
`lamps-local`, written by the graph in the scene.*

Make the two files in `Unity/Assets/Scratch/LinkTutorial/`. They need
no assembly definition: the packages are referenced automatically.

`TutorialPulses.cs` writes a channel. A stream begins every half
second at a place across the row (`x`, a fixed field); its `level`
rises and falls for a second and a half; then it ends.

```csharp
using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEngine;

/// <summary>
/// Writes a channel of pulses: a stream begins every half second at a place across the row
/// (x, fixed), its level rises and falls for a second and a half, then it ends.
/// </summary>
public sealed class TutorialPulses : MonoBehaviour
{
    [SerializeField] private string channelName = "pulses";
    [SerializeField] private float every = 0.5f;
    [SerializeField] private float length = 1.5f;

    private readonly ChannelBinding _binding = new();
    private readonly List<(StreamId id, double begin)> _streams = new();
    private ChannelWriter _writer;
    private ChannelFieldHandle _x, _level;
    private double _next;
    private int _count;

    private void Update()
    {
        // Costs one comparison a frame; true when the name resolves to another channel than before.
        if (_binding.Refresh(this, channelName))
        {
            _writer.Release();
            _streams.Clear();
            ControlChannel channel = _binding.Channel;
            _writer = channel != null ? channel.CreateWriter(this) : default;
            if (channel != null)
            {
                _x = channel.Schema.GetHandle("x");
                _level = channel.Schema.GetHandle("level");
            }
        }
        if (!_writer.IsValid) return;

        double now = _writer.Channel.Now;
        if (now >= _next)
        {
            StreamId id = _writer.Begin();
            _writer.Set(id, _x, (_count++ * 3 % 8) / 7f); // a fixed field: set once, at the begin
            _streams.Add((id, now));
            _next = now + every;
        }
        for (int i = _streams.Count - 1; i >= 0; i--)
        {
            float t = (float)((now - _streams[i].begin) / length);
            if (t < 1f) _writer.Set(_streams[i].id, _level, Mathf.Sin(t * Mathf.PI));
            else
            {
                _writer.End(_streams[i].id);
                _streams.RemoveAt(i);
            }
        }
    }

    private void OnDisable()
    {
        _writer.Release(); // ends its streams and tells the channel this source no longer writes it
        _writer = default;
        _streams.Clear();
        _binding.Clear();
    }
}
```

The pattern to keep: a `ChannelBinding` finds the channel by name in
the channel hub above the component, `CreateWriter` gives a
`ChannelWriter`, names become handles once, and each stream is `Begin`,
any number of `Set`, then `End`.

`TutorialLamp.cs` draws one stream as a sphere. It goes on the prefab
of a *Stream Pool*, which makes one copy per live stream.

```csharp
using Sonosthesia.Channels;
using UnityEngine;

/// <summary>
/// On the prefab of a Stream Pool: draws one stream as a sphere. Its x (0 to 1) places it along
/// the row; its size, or its level when the channel has no size, scales it; its tint, when the
/// channel has one, colours it.
/// </summary>
public sealed class TutorialLamp : MonoBehaviour, IStreamHandler
{
    [SerializeField] private float width = 4f;

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private ChannelFieldHandle _x, _size, _tint;
    private MaterialPropertyBlock _block;
    private Renderer _renderer;

    public void OnStreamBegin(in StreamView stream)
    {
        // Names become handles once, at the begin; an absent field gives an invalid handle, which reads 0.
        ChannelSchema schema = stream.Channel.Schema;
        schema.TryGetHandle("x", out _x);
        if (!schema.TryGetHandle("size", out _size)) schema.TryGetHandle("level", out _size);
        schema.TryGetHandle("tint", out _tint);
        OnStreamUpdate(stream);
    }

    public void OnStreamUpdate(in StreamView stream)
    {
        transform.localPosition = new Vector3((stream.GetFloat(_x) - 0.5f) * width, 0f, 0f);
        transform.localScale = Vector3.one * Mathf.Max(0.02f, stream.GetFloat(_size) * 0.9f);
        if (_renderer == null) _renderer = GetComponentInChildren<Renderer>();
        _block ??= new MaterialPropertyBlock();
        _block.SetColor(BaseColor, _tint.IsValid ? stream.GetColor(_tint) : Color.white);
        _renderer.SetPropertyBlock(_block);
    }

    public void OnStreamEnd(in StreamView stream, StreamEndReason reason) { }

    public void OnStreamFree() { }
}
```

It reads `size` when the channel has one and `level` otherwise, so the
same prefab draws all three channels.

1. **The writer.** Stop playing. Right-click *Control Channels* in the
   Hierarchy, *Create Empty*, name the child `Pulses` and add *Tutorial
   Pulses*. A component finds its channel in the channel hub on its own
   object or above it, so everything here is a child of *Control
   Channels*.
2. **The prefab.** *GameObject > 3D Object > Sphere*, name it `Lamp`,
   add *Tutorial Lamp*, drag it into `Assets/Scratch/LinkTutorial` to
   make a prefab, and delete it from the scene.
3. **Three pools.** Make three empty children of *Control Channels*,
   each with *Add Component > Sonosthesia > Channels > Stream Pool*
   and *Prefab* set to `Lamp`:

   | Object | Position | Channel Name |
   | --- | --- | --- |
   | `Pulse Lamps` | `(0, 3, 0)` | `pulses` |
   | `Hub Lamps` | `(0, 1.5, 0)` | `lamps` |
   | `Local Lamps` | `(0, 0, 0)` | `lamps-local` |

4. **The camera.** Set the *Main Camera* to position `(0, 1.5, -6)`.
5. **Play**, with the hub running. Three streams live at a time in
   each row, and the two lower rows move together.

## 9. The same by hand in the Inspector

What the Link window's buttons do, for when you prefer to do it
yourself or need an option that the window does not show. All of it is
on one object with a *Control Channel Hub*, or on its children.

| Button | By hand |
| --- | --- |
| **Add channel** | *Add Component > Sonosthesia > Channels > Control Channel Hub*; press **+** under *Channels*; *Name* `pulses`, *Schema* `empty`, *Added Fields* `x:fixed, level`. *Added Fields* is a list of `name[:type][:mode]`: a field is a changing float unless it says otherwise. For `lamps` it is `x:fixed, size, tint:color` |
| The *range* of a field, or **Declare** | *Add Component > Sonosthesia > Link > Link Field Ranges*, with a row for the channel and the field |
| **Share** | *Link Connection* and *Link Channel Shares*, both under *Sonosthesia > Link*; a row in the shares with *Channel* and *Access*. On the connection, *Client Name* is how routes name this scene (**Share** writes the scene's name there; left empty it is the project's name), and *Hub* says how the hub is found: `First Found`, or `Address` with `127.0.0.1:47400` |
| **Run in the scene** | A row for `lamps-local` in the channel hub; *Assets > Sonosthesia > Link > Import Mapping Graph…* with a file that the hub's window exported (**Export…** above the graph); a child with *Link Graph Map*: *Input* `pulses`, *Output* `lamps-local`, *Graph* the asset |
| **Map to ▾**, which starts from no route | *Link Graph Map* with its *Input* and *Output*, then **New Graph For These Channels** in its Inspector |
| **Export for the hub** | Select the `.linkgraph` asset, *Assets > Sonosthesia > Link > Export Mapping Graph…*; then **Import…** above the route's graph in the hub's window |

The first row added to a channel hub comes out blank, and its
Inspector says `Row 1: '' is not a valid channel name` until the row is
filled.

## 10. Optional: all of it from code and files

### 10.1 The scene from one script

`TutorialFromCode.cs` builds everything of §3 to §8. Make a new scene
with a camera at `(0, 1.5, -6)`, add an empty object with this
component, and play. It uses the two scripts of §8.

```csharp
using Sonosthesia.Channels;
using Sonosthesia.Link;
using Sonosthesia.Link.Channels;
using Sonosthesia.Link.Graph;
using UnityEngine;

/// <summary>
/// The scene of the tutorial made by one script on an empty object: three channels, a source,
/// a pool of lamps for each, the connection to the hub, the channels shared with it, and the
/// mapping graph worked in the scene.
/// </summary>
public sealed class TutorialFromCode : MonoBehaviour
{
    [SerializeField] private string hubAddress = "127.0.0.1:47400";
    [SerializeField] private string clientName = "Tutorial";

    private const string LampFields = "x:fixed, size, tint:color";

    // The graph of a route or of a graph file (Link/Specs/Graphs.md §2): nodes and wires.
    private const string Graph = @"{
      ""nodes"": [
        { ""id"": ""source"", ""type"": ""source"" },
        { ""id"": ""size"", ""type"": ""remap"", ""options"": { ""in"": [0, 1], ""out"": [0.2, 1] } },
        { ""id"": ""tint"", ""type"": ""gradient"", ""options"": { ""stops"": [[0, 0.1, 0.3, 1, 1], [1, 1, 0.6, 0.1, 1]] } },
        { ""id"": ""destination"", ""type"": ""destination"" } ],
      ""wires"": [
        { ""from"": ""source.x"", ""to"": ""destination.x"" },
        { ""from"": ""source.level"", ""to"": ""size.value"" },
        { ""from"": ""size.value"", ""to"": ""destination.size"" },
        { ""from"": ""source.level"", ""to"": ""tint.value"" },
        { ""from"": ""tint.value"", ""to"": ""destination.tint"" } ] }";

    private void Awake()
    {
        // Built inactive: each component is then enabled with its settings already in place.
        GameObject root = new("Tutorial");
        root.SetActive(false);

        // 1. The channels: a channel hub and a row for each.
        ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
        hub.Configure(ChannelClockMode.Game, false,
            new ChannelDeclaration("pulses", ChannelSchemas.EmptyName, "x:fixed, level"),
            new ChannelDeclaration("lamps", ChannelSchemas.EmptyName, LampFields),
            new ChannelDeclaration("lamps-local", ChannelSchemas.EmptyName, LampFields));

        // 2. What writes the first channel, and what draws all three.
        Child(root, "Pulses").AddComponent<TutorialPulses>();
        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lamp.name = "Lamp";
        lamp.transform.SetParent(root.transform, false);
        lamp.AddComponent<TutorialLamp>();
        lamp.SetActive(false); // a template: a pool copies it and activates the copy at a begin
        Pool(root, "Pulse Lamps", "pulses", lamp, 3f);
        Pool(root, "Hub Lamps", "lamps", lamp, 1.5f);
        Pool(root, "Local Lamps", "lamps-local", lamp, 0f);

        // 3. The connection to the hub, and the channels shared with it.
        LinkConnection connection = root.AddComponent<LinkConnection>();
        connection.ClientName = clientName;
        connection.Hub = LinkConnection.HubChoice.Address;
        connection.Address = hubAddress;
        Child(root, "Shares").AddComponent<LinkChannelShares>().Configure(connection,
            new LinkChannelShares.Row("pulses", LinkShareAccess.Readable),
            new LinkChannelShares.Row("lamps", LinkShareAccess.Writable));

        // 4. The mapping worked in the scene, with no hub.
        LinkGraphMap map = Child(root, "Map").AddComponent<LinkGraphMap>();
        map.Configure("pulses", "lamps-local", null);
        map.SetGraph(LinkGraph.Parse(Graph));

        root.SetActive(true);
    }

    private static GameObject Child(GameObject parent, string name)
    {
        GameObject child = new(name);
        child.transform.SetParent(parent.transform, false);
        return child;
    }

    private static void Pool(GameObject parent, string name, string channel, GameObject lamp, float height)
    {
        GameObject pool = Child(parent, name);
        pool.transform.localPosition = new Vector3(0f, height, 0f);
        pool.AddComponent<StreamPool>().Configure(channel, lamp);
    }
}
```

Three things to notice:

- **Build inactive, then activate.** A component starts work when it
  is enabled. `Link Connection` connects on enable with whatever its
  fields hold then, so the root is inactive until every setting is in
  place. (On a live connection, set the fields and call `Restart()`.)
- **`Configure` is the code form of the Inspector's fields** on the
  hub, the pool, the shares and the map.
- **A graph is JSON**: `LinkGraph.Parse` takes the `nodes` and `wires`
  of a graph file. `LinkGraph.NewFor` makes the new graph of §5
  (same-name fields wired) from two schemas. Here the Remap's `in` is
  typed, so no range has to be declared.

### 10.2 The route from a file

A hub session is a JSON file. This one holds the route of §5; write it
as `Link/Sessions/Tutorial.hubsession.json`, in place of the one the
window saved:

```json
{ "format": "sonosthesia-link-hub-session", "version": 2, "name": "Tutorial",
  "routes": [
    { "name": "pulses to lamps",
      "from": { "owner": "Tutorial", "channel": "pulses", "schema": "empty: x:fixed, level" },
      "to": { "owner": "Tutorial", "channel": "lamps", "schema": "empty: x:fixed, size, tint:colour" },
      "graph": {
        "nodes": [
          { "id": "source", "type": "source", "at": [0, 0] },
          { "id": "size", "type": "remap", "at": [260, 70], "options": { "in": [0, 1], "out": [0.2, 1] } },
          { "id": "tint", "type": "gradient", "at": [260, 230], "options": { "stops": [[0, 0.1, 0.3, 1, 1], [1, 1, 0.6, 0.1, 1]] } },
          { "id": "destination", "type": "destination", "at": [540, 0] } ],
        "wires": [
          { "from": "source.x", "to": "destination.x" },
          { "from": "source.level", "to": "size.value" },
          { "from": "size.value", "to": "destination.size" },
          { "from": "source.level", "to": "tint.value" },
          { "from": "tint.value", "to": "destination.tint" } ] } } ] }
```

The `graph` is the same nodes and wires as in the script (`at` only
places a node on the canvas). Each end names an `owner` (a client's
name) and a `channel`. Its `schema` is a name the hub knows, or `empty`
with its fields. It may be left out, and the hub then takes it from the
client when it connects; with it, the file can be checked with no hub
and no scene:

```bash
Link/hub.sh graph check Link/Sessions/Tutorial.hubsession.json
```

```text
Link/Sessions/Tutorial.hubsession.json: route 'pulses to lamps': 2 nodes worked out, 3 fields written
```

It exits with 1 and names the node when a graph is wrong. If the
Remap's `in` is left out it prints the warning `no-range` and exits
with 0, because a schema written as text declares no range.

A command writes the start of such a file, with same-name fields wired,
for you to go on from:

```bash
Link/hub.sh graph new --name "pulses to lamps" \
  --from "empty: x:fixed, level" --to "empty: x:fixed, size, tint:colour" \
  --owner Tutorial --channels pulses,lamps -o Link/Sessions/Tutorial.hubsession.json
```

Start the hub with the session, with no window:

```bash
Link/hub.sh headless --local-only --no-session --session Tutorial --summary 2 --json
```

`--no-session` leaves the window's last session as it was. Play the
scene: in the JSON, the route is bound with no errors, `pulses` is
wanted at 100 a second for `x` and `level`, and `lamps` is written by
the route. `q` and Enter stop the hub.

A graph file (`.linkgraph.json`, [Graphs.md](../../../Link/Specs/Graphs.md)
§2) holds the same `nodes` and `wires` with `"format":
"sonosthesia-link-graph"`, `"version": 1`, a `name` and the two schemas
as `from` and `to`.

### 10.3 A second client, with no second scene

`link-probe` is a small client in the terminal. It shares a channel of
a schema that the hub knows and plays scripted strokes on it:

```bash
Link/hub.sh probe --name Probe --share pointer:pad --every 1 --for 30
```

```text
link-probe: Probe connected to Link Hub on link-hub as peer 2
shares pad (pointer) as feed 4
demand on pad: wanted at 100 a second, fields [position, pressure]
```

The last line comes once a route reads it. Add this route to the
session file, after the first (or make it in the hub's window, from
`Probe/pad` to `Tutorial/lamps`), and start the hub again:

```json
{ "name": "pad to lamps",
  "from": { "owner": "Probe", "channel": "pad", "schema": "pointer" },
  "to": { "owner": "Tutorial", "channel": "lamps", "schema": "empty: x:fixed, size, tint:colour" },
  "graph": {
    "nodes": [
      { "id": "source", "type": "source", "at": [0, 0] },
      { "id": "place", "type": "split", "at": [260, 0], "options": { "type": "vector2" } },
      { "id": "size", "type": "remap", "at": [260, 160], "options": { "out": [0.2, 1] } },
      { "id": "destination", "type": "destination", "at": [540, 0], "inputs": { "tint": [0.2, 1, 0.4, 1] } } ],
    "wires": [
      { "from": "source.position", "to": "place.value" },
      { "from": "place.y", "to": "destination.x" },
      { "from": "source.pressure", "to": "size.value" },
      { "from": "size.value", "to": "destination.size" } ] } }
```

Green lamps join the middle row, one a second: two routes write the
same channel. The Remap's `in` is left at *declared*, with no warning,
because `pointer` declares the range of `pressure`. The Destination's
`tint` has no wire and takes the constant in `inputs`.

## 11. When it does not work

Look first at **Problems** in the Link window. It gathers what the
components, the hub and its routes say, with a button where there is a
remedy.

| What you see | Where | Cause and remedy |
| --- | --- | --- |
| *Not in Play Mode: this scene's shared channels … are not declared to the hub* | Link window | Press **Play** |
| *No hub at …* | Link window | No hub runs there. Start one, or type its address in the field beside *Folders ▾* |
| *this hub is at 127.0.0.1:…* | *Problems* | Port 47400 was in use and the hub took another. Press **Use …** beside it, or stop the other hub |
| … *is not built*, or *is older than its sources* | Link window | Run `Link/hub.sh build` |
| **Test** is dim | Link window | Its tooltip says why: most often the scene is not playing |
| *waiting for 'Tutorial'* | Routes, both windows | The client is not connected: the scene is stopped, or its name is not the route's owner |
| `missing-channel` | Routes, both windows | The client shares no channel of that name |
| `wrong-access` | Routes, both windows | The *from* channel must be readable and the *to* channel writable |
| The warning `no-range` | Routes, *Problems*, `link-graph check` | A Remap or a Curve takes the *declared* range of a field that declares none: 0 to 1 was taken. Unfold the channel and press **Declare**, or type the range on the node |
| `type-mismatch` on a wire | Graph view | A float wired to a colour, and so on. Put a node between them (*Gradient*, *Split*, *Join*) |
| **Send to the hub** is dim | Link window | The hub does not accept graphs from tools: press **Accept graphs from tools** in its window, tab *Hub* |
| No **Import** beside a route | Hub's window | The file is not newer than the route's graph, or the route was renamed since. **Import…** above the graph takes any file |
| A map reports a problem | *Problems* | Its output is also written by the hub or by another operation, or its graph was made for other fields |
| No sphere appears (§8) | Scene | The pool's *Prefab* is empty, the pool is not under *Control Channels*, or the channel names differ |

## 12. How this was last checked

On 2026-12-23, on the Mac (macOS 15, Unity 6000.7.0f1, the release hub
of protocol 0.4), by an agent, at M9 and M10 of Link
[Phase 5](../Done/Phase5-EaseOfUse.md).

**Run as written:**

- §3 through the Link window's own fields and buttons: both channels
  added with no error, `level` with its range, and a test stream seen
  moving.
- §4, sharing: one question, both rows shared, the client `Tutorial`
  and its two channels in the hub.
- §5, step 4, with the Remap's `in` left at *declared*: the route bound
  with no warning, and *Problems* empty; at `level` 0.996 `size` was
  0.996 and `tint` orange.
- §6: **Run in the scene** asked once, was one step of Undo, and
  `lamps` and `lamps-local` agreed within a frame (0.555 and 0.580
  while both moved). With the hub stopped, only `lamps-local` moved.
- §7: **Get graph** replaced a changed asset after asking. With the
  scene playing, `out` was changed from 0.2 to 0.5 in Unity, **Send to
  the hub** was pressed, and the next stream of `lamps` followed it. An
  edit was also exported to a file that passed `graph check`.
- §8 with its two scripts and three pools: three streams in each row.
- The Link window and the graph in Unity are captures of these runs.
  The picture of §8 is of the same day, before Phase 5.
- The JSON of §10 and the graph in its script are read and checked by a
  test (`Link/Hub/channels/tests/tutorial.rs`).
- §10.1 to §10.3 together: a scene holding only `TutorialFromCode`,
  the hub with the session file and its second route, and the probe,
  whose six strokes were written to `lamps` with no warning.
- The commands of §10, `graph check`, `graph new` and `probe`, as
  printed.

**Not run as written:**

- **The hub's window**, by the agent, who cannot click it. The route of §5 was
  given to a headless hub in a session file; its steps are written from
  the window's source and its recorded captures. **Import** and
  the switch *Accept graphs from tools* (§7) were pressed only on the
  window's page in a browser with a made-up hub; the hub that took the
  graph was a headless one started with `--accept-graphs`.
- **Menus**: *Start hub ▾* was not opened. What it calls was run by a
  test (`TheReleaseHubIsStartedReadAndStopped`), with the hub without a
  window; the hub of the other steps was started from a terminal.
- In §7, the graph in Unity was changed by a script and not with the
  mouse.

**Followed by a person**: the owner did the tutorial by hand on
2026-12-23, the hub's window and the menus included, and it worked. That
was before *Send to the hub*; §7 went by **Export for the hub** and
**Import** then.

## 13. Ease of use: what this tutorial found

The first form of this tutorial (2026-12-23, before Phase 5) needed 107
lines of script before anything moved, met four errors with nothing done
wrong, and made the graph twice. [Phase 5](../Done/Phase5-EaseOfUse.md)
answered most of that; the counts are in [Design](../Design.md) §26.8.
What is left, in the order met:

| Found | Where | Note |
| --- | --- | --- |
| Two windows and two graph editors | §5, §7 | The route is made in the hub's window and the scene in Unity. The Link window cannot make a route |
| A colour is `color` in Unity and `colour` in the hub | §3, §10.2 | Each side reads both spellings but shows its own |
| Finding the hub takes some seconds | §4, step 3 | The Link window tries again at intervals, so a hub just started is not seen at once |
| `no-range` is shown twice | §5 | Under the route and in *Problems* |
| The hub must be told once to accept graphs | §7 | **Send to the hub** is dim until **Accept graphs from tools** is on in the hub's window. On purpose: the session is the hub's user's |
| Undo of **Get graph** needs the graph open | §7 | Graph Toolkit gives back only a part of a graph that no window shows |
| Nothing ready draws a stream | §8 | The packages have no component for it, so seeing streams *in the scene* still takes a script. The Link window's bars do without |
| A blank first row, and typed fields | §9 | Only in the Inspector: the Link window avoids both. They are Control Channels' ([Backlog](../Backlog.md) §8) |
| Nowhere to put a tutorial's files | §2 | No folder under `Unity/Assets` is ignored by git; what a reader makes shows as untracked |

What was easy: a channel, a share and a map are one press each; a new
route wires same-name fields by itself and shows live values; the client
connects again by itself; the scene and the hub agree within a frame.
