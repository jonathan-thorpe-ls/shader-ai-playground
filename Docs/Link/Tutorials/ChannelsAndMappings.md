# Tutorial: channels, the hub and mappings

You make a control channel in a Unity scene, share it with the Link
hub, map it to a second channel with a route in the hub, and work the
same mapping inside the scene with no hub. Every step is done twice:
by hand in the Editor and the hub's window, then from code and files.

It takes about an hour. Last checked on 2026-12-23
([§11](#11-how-this-was-last-checked) says which steps were run and
which were not).

![The finished scene playing](Images/ChannelsAndMappings-Scene.png)

*The finished scene. Top row: the streams of `pulses` as the scene
writes them. Middle row: `lamps`, written by a route in the hub.
Bottom row: `lamps-local`, written by a graph in the scene. The two
lower rows show the same mapping worked in two places.*

## Contents

1. [What you build](#1-what-you-build)
2. [Before you start](#2-before-you-start)
3. [Two scripts](#3-two-scripts)
4. [A channel in a scene](#4-a-channel-in-a-scene)
5. [Start the hub](#5-start-the-hub)
6. [Share the channel with the hub](#6-share-the-channel-with-the-hub)
7. [A mapping in the hub](#7-a-mapping-in-the-hub)
8. [The same mapping in the scene](#8-the-same-mapping-in-the-scene)
9. [All of it from code and files](#9-all-of-it-from-code-and-files)
10. [When it does not work](#10-when-it-does-not-work)
11. [How this was last checked](#11-how-this-was-last-checked)
12. [Ease of use: what this tutorial found](#12-ease-of-use-what-this-tutorial-found)

## 1. What you build

```mermaid
flowchart LR
    subgraph Scene["Unity scene, client 'Tutorial'"]
        W[Tutorial Pulses] --> P([pulses])
        P --> PL[Stream Pool: top row]
        P --> M[Link Graph Map]
        M --> LL([lamps-local])
        LL --> BL[Stream Pool: bottom row]
        L([lamps]) --> ML[Stream Pool: middle row]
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
| Channel | A table of **streams** that share a **schema**. A scene's channels are the rows of its *Control Channel Hub* |
| Stream | One thing with a beginning and an end (a pulse, a touch, a note). It holds a value for each field of the schema |
| Field | A named value of a stream: `fixed` (set at the begin), `changing` (the default) or `final` (set at the end) |
| Share | A scene's channel told to the Link hub: **readable** (the scene's streams go to the hub), **writable** (the hub's streams come into the channel) or both |
| Route | In the hub: reads one shared channel and writes another, through a **mapping graph** |
| Mapping graph | Nodes and wires from a *Source* (the fields read) to a *Destination* (the fields written). The hub and Unity work the same graph and give the same values |

Two hubs appear here and are different things. The **channel hub**
(the component *Control Channel Hub*) holds a scene's channels. **The
hub**, with no other word, is the Link hub: the program that clients
connect to.

Reference: [Control Channels Design](../../ControlChannels/Design.md),
[Link Design](../Design.md) §24 and §25,
[Channels.md](../../../Link/Specs/Channels.md) and
[Graphs.md](../../../Link/Specs/Graphs.md).

## 2. Before you start

- The `Unity/` project open in Unity 6000.7.0f1.
- Rust and Node, for the hub (`cargo` and `npm` on the `PATH`). The
  first start builds the hub and takes a few minutes.
- A terminal at the root of the repository.

What you make is **not committed**. Put it here:

| What | Where |
| --- | --- |
| Scripts, the prefab, scenes, graph assets | `Unity/Assets/Scratch/LinkTutorial/` (make the folder in the Project window) |
| The hub session | `Link/Sessions/Tutorial.hubsession.json` |
| The exported graph file | `Link/Graphs/pulses to lamps.linkgraph.json` |

None of these is ignored by git: delete them when you have finished,
the `.meta` files with them.

## 3. Two scripts

The packages hold the channels and move streams between them. What
writes a stream and what draws one are yours. Make these two files in
`Unity/Assets/Scratch/LinkTutorial/`. They need no assembly
definition: the packages are referenced automatically.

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
the channel hub above the component, `CreateWriter` gives a `ChannelWriter`,
names become handles once, and each stream is `Begin`, any number of
`Set`, then `End`.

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
same prefab draws all three channels of this tutorial.

## 4. A channel in a scene

1. **A new scene.** *File > New Scene*, the basic template. Set the
   *Main Camera* to position `(0, 1.5, -6)`. Save it as
   `Assets/Scratch/LinkTutorial/Tutorial.unity`.
2. **The channel hub.** *GameObject > Create Empty*, name it
   `Tutorial`. *Add Component > Sonosthesia > Channels > Control
   Channel Hub*. Leave *Clock* on `Game`.
3. **A row for the channel.** Press **+** under *Channels* and fill
   the row:

   | Field | Value |
   | --- | --- |
   | Name | `pulses` |
   | Schema | `empty` |
   | Added Fields | `x:fixed, level` |

   The first row of a list comes out blank, and the Inspector says
   `Row 1: '' is not a valid channel name` until it has a name and a
   schema. Leave the strand counts: 0 means the defaults (16 at start,
   1,024 at most).

   *Added Fields* is a list of `name[:type][:mode]`. A field is a
   changing float unless it says otherwise, so `level` is a changing
   float and `x:fixed` a float set once. The channel's schema is then
   named `empty+x+level`.
4. **The writer.** Right-click `Tutorial`, *Create Empty*, name the
   child `Pulses`, and add *Tutorial Pulses*. A component finds its
   channel in the channel hub on its own object or above it, which is why
   everything here is a child of `Tutorial`.
5. **The prefab.** *GameObject > 3D Object > Sphere*, name it `Lamp`,
   add *Tutorial Lamp*, drag it into
   `Assets/Scratch/LinkTutorial` to make a prefab, and delete it from
   the scene.
6. **The pool.** Under `Tutorial`, an empty child `Pulse Lamps` at
   position `(0, 3, 0)`. *Add Component > Sonosthesia > Channels >
   Stream Pool*. Set *Channel Name* to `pulses` and *Prefab* to
   `Lamp`.

   Until you type the name, the pool asks for a channel called
   `channel`, and the channel hub's Inspector may keep the warning
   `Channel 'channel' asked for by ... is not declared here` after you
   have corrected it. It goes when a row of the channel hub changes
   or Play Mode starts.
7. **Play.** White spheres swell and shrink along the top row, three
   at a time. Select `Tutorial`: the channel hub's Inspector lists `pulses`
   with its live streams and its counts (begun, ended, refused).

Nothing of Link is in the scene yet. This is all a channel needs.

## 5. Start the hub

From the root of the repository:

```bash
Link/hub.sh --local-only
```

It builds what is out of date, then opens the hub's window. The hub
listens on `127.0.0.1:47400`.

| Form | What it does |
| --- | --- |
| `Link/hub.sh` | The hub with its window, reachable from the network and advertised, so a scene's *First Found* finds it |
| `Link/hub.sh --local-only` | Listens on this machine only. It is **not advertised**, so a scene must be given its address |
| `Link/hub.sh --session Tutorial` | Loads `Link/Sessions/Tutorial.hubsession.json` (a name in `Link/Sessions`, or a path) |
| `Link/hub.sh headless` | No window; `q` and Enter stop it. `Link/hub.sh headless --help` lists its options |
| `... --port 47401` | Another port, when 47400 is taken |
| `... headless --summary 2 --json` | Prints a line of JSON every two seconds: peers, channels and their demand, routes and their errors |
| `... headless --no-session` | Neither reads nor keeps the present session (see below) |
| `Link/hub.sh --help` | The forms above |

**The window opens with the session it had last.** In the bar at the
top (*Hub session*), press **New** so that no route of an earlier
session is in the way.

## 6. Share the channel with the hub

1. **The connection.** Select `Tutorial` and *Add Component >
   Sonosthesia > Link > Link Connection*:

   | Field | Value |
   | --- | --- |
   | Hub | `Address` |
   | Address | `127.0.0.1:47400` |
   | Client Name | `Tutorial` |

   The client name is how routes name this scene (`Tutorial/pulses`).
2. **The share.** Under `Tutorial`, an empty child `Shares` with
   *Add Component > Sonosthesia > Link > Link Channel Shares*. Add a
   row:

   | Field | Value |
   | --- | --- |
   | Channel | `pulses` |
   | Shared As | (empty: the channel's own name) |
   | Access | `Readable` |

   A new row has no access chosen and reports `No access: readable,
   writable or both.` until you choose one.
3. **Play**, with the hub running.
4. **In the window**, the *Hub* tab lists the peer `Tutorial`, an
   engine. The *Channels* tab lists under it:

   | Channel | Access | Schema | Demand |
   | --- | --- | --- | --- |
   | `pulses` | `R` | `empty+x+level` · 2 fields | not wanted |

   **Not wanted** is the point of the design: a shared channel sends
   nothing until something in the hub asks for it. Press **Watch** on
   its row. The demand becomes *wanted at 100/s, every field*, and the
   *Watched* table at the bottom shows each stream with its `x` and
   its `level` moving. Press it again to stop.

Stopping and starting the hub while the scene plays is fine: the
client connects again by itself.

## 7. A mapping in the hub

The hub will read `pulses` and write a second channel, `lamps`, whose
streams have a size and a colour.

### 7.1 A channel for the hub to write

1. On `Tutorial`'s channel hub, add a row: `lamps`, `empty`,
   `x:fixed, size, tint:color`. (A row added after another
   copies it: change all three fields.)
2. On `Shares`, add a row: `lamps`, *Access* `Writable`.
3. Under `Tutorial`, an empty child `Hub Lamps` at `(0, 1.5, 0)` with
   a *Stream Pool*: *Channel Name* `lamps`, *Prefab* `Lamp`.
4. Play. The *Channels* tab now lists `lamps` with access `W`.
   Nothing writes it yet, so the middle row is empty.

### 7.2 The route

In the window's *Routes* tab, the form *A new route*:

| Field | Value |
| --- | --- |
| its name | `pulses to lamps` |
| from | `Tutorial/pulses` |
| to | `Tutorial/lamps` |
| (the list) | `a new graph` |

Press **Make**. The route appears in the table with the state
**bound**. Click its row to open its graph.

![The window's graph view](Images/ChannelsAndMappings-HubGraphView.png)

*Where things are in the graph view. This is the window's recorded
capture of another route (`pad to lights`); yours has fewer nodes.*

A new graph has a *Source* (the fields of `pulses`), a *Stream* (the
stream's age and gate) and a *Destination* (the fields of `lamps`),
and **fields of the same name and type are already wired**: here
`x` to `x`. Each pulse already has a stream in `lamps`, at the right
place (the *Routes* table counts them), but with no size yet it is
too small to see.

1. **A size.** Right-click the canvas (or press Space, or **Add a
   node**) and choose *Shape > Remap*. On the node:

   | Option | Value |
   | --- | --- |
   | in | untick **declared**, then `0 … 1` |
   | out | `0.2 … 1` |

   Drag from the Source's `level` to the Remap's `value` input, and
   from the Remap's `value` output to the Destination's `size`.

   **Why untick *declared*.** A Remap takes its input range from the
   range the field declares. The schemas the hub knows (`pointer`,
   `touch`, `collision`, `note`) declare ranges; a channel made of
   `empty` and added fields declares none. Left ticked, the option
   shows `none` and the route reports
   `no-range: 'in' is declared and there is no range to take`.
2. **A colour.** Add *Shape > Gradient*. Select it, and in the panel
   at the right set its two stops: the first blue (`#1A4DFF`), the
   second orange (`#FF991A`). Wire the Source's `level` to its `value`
   input and its `value` output to the Destination's `tint`.
3. **Look at the scene.** The middle row now swells from a fifth of
   full size and goes from blue to orange with each pulse. The ports
   in the window show the live values. Every edit takes effect at
   once.
4. **Keep it.** In the session bar, name the session `Tutorial` and
   press **Save as…**; save it as
   `Link/Sessions/Tutorial.hubsession.json`. Next time,
   `Link/hub.sh --local-only --session Tutorial` brings the route
   back.
5. **Export the graph** for the next section: **Export…** in the
   graph's toolbar, to `Link/Graphs/pulses to lamps.linkgraph.json`.

In the *Channels* tab, `pulses` is now *wanted at 100/s* for the
fields `x` and `level` only (what the graph reads), and `lamps` is
*written by the hub*.

## 8. The same mapping in the scene

*Link Graph Map* works a graph between two channels of one scene. It
needs no hub and no connection, and gives the values the hub gives.

A channel has one writer of a kind: a channel that a map writes
cannot also be the writable share. So the map writes a third channel,
and you compare the two rows by eye.

1. On the channel hub, add a row: `lamps-local`, `empty`,
   `x:fixed, size, tint:color`.
2. Under `Tutorial`, an empty child `Local Lamps` at `(0, 0, 0)` with
   a *Stream Pool*: `lamps-local`, `Lamp`.
3. Under `Tutorial`, an empty child `Map` with *Add Component >
   Sonosthesia > Link > Link Graph Map*: *Input* `pulses`, *Output*
   `lamps-local`.
4. Give it a graph, in one of two ways.

   **From the hub's file.** Select `Assets/Scratch/LinkTutorial` in
   the Project window, then *Assets > Sonosthesia > Link > Import
   Mapping Graph…* and choose
   `Link/Graphs/pulses to lamps.linkgraph.json`. It makes the asset
   `pulses to lamps.linkgraph`. Drag it to the map's *Graph* field.
   The graph was made for `lamps`; it fits `lamps-local` because the
   fields are the same.

   **From scratch.** Press **New Graph For These Channels** in the
   map's Inspector and save the asset in the scratch folder. As in the
   window, it has a Source, a Stream and a Destination with `x` wired.
   Press **Open Graph**, then in the Graph Toolkit window right-click
   the canvas to add *Shape > Remap* and *Shape > Gradient*, and set
   and wire them as in §7.2: on the Remap, untick **In Declared**,
   *In* `0` and `1`, *Out* `0.2` and `1`; on the Gradient, the two
   stops. Save the graph (the disk icon of its toolbar).

   ![The graph in Unity's editor](Images/ChannelsAndMappings-UnityGraph.png)

   *The finished graph in Unity, with live values at the ports while
   the scene plays.*
5. **Play.** The bottom row moves with the middle row. The map's
   Inspector lists *Graph errors* (none) and what it counted.

To take a graph the other way, select the `.linkgraph` asset and use
*Assets > Sonosthesia > Link > Export Mapping Graph…*, then
**Import…** in the window's graph toolbar.

## 9. All of it from code and files

### 9.1 The scene from one script

`TutorialFromCode.cs` builds everything of §4 to §8. Make a new scene
with a camera at `(0, 1.5, -6)`, add an empty object with this
component, and play. It uses the two scripts of §3.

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
  of a graph file. `LinkGraph.NewFor` makes the new graph of §7.2
  (same-name fields wired) from two schemas.

### 9.2 The route from a file

A hub session is a JSON file. This one holds the route of §7; write
it by hand as `Link/Sessions/Tutorial.hubsession.json` (in place of
the one the window saved):

```json
{ "format": "sonosthesia-link-hub-session", "version": 2, "name": "Tutorial",
  "routes": [
    { "name": "pulses to lamps",
      "from": { "owner": "Tutorial", "channel": "pulses",
        "schema": { "name": "empty+x+level", "fields": [
          { "name": "x", "type": "float", "mode": "fixed" },
          { "name": "level", "type": "float", "mode": "changing" } ] } },
      "to": { "owner": "Tutorial", "channel": "lamps",
        "schema": { "name": "empty+x+size+tint", "fields": [
          { "name": "x", "type": "float", "mode": "fixed" },
          { "name": "size", "type": "float", "mode": "changing" },
          { "name": "tint", "type": "colour", "mode": "changing" } ] } },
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
name) and a `channel`. The `schema` of an end may be left out, and
the hub then takes it from the client when it connects; with it, the
file can be checked with no hub and no scene:

```bash
cd Link
cargo run --release -p link-channels --bin link-graph -- check "Sessions/Tutorial.hubsession.json"
```

```text
route 'pulses to lamps': 2 nodes worked out, 3 fields written
```

It exits with 1 and names the node when a graph is wrong, for example
`no-range size: 'in' is declared and there is no range to take` if the
Remap's `in` is left out. A route whose ends have no schema is not
checked (`its schemas are not saved, not checked`).

Start the hub with the session, with no window:

```bash
Link/hub.sh headless --local-only --no-session --session Tutorial --summary 2 --json
```

`--no-session` leaves the window's present session as it was. Play
the scene: in the JSON, the route's state is bound with no errors,
`pulses` is wanted at 100 a second for `x` and `level`, and `lamps`
is written by the route.

A graph file (`.linkgraph.json`, [Graphs.md](../../../Link/Specs/Graphs.md)
§2) holds the same `nodes` and `wires` with `"format":
"sonosthesia-link-graph"`, `"version": 1`, a `name` and the two
schemas as `from` and `to`.

### 9.3 A second client, with no second scene

`link-probe` is a small client in the terminal. It shares a channel
of a schema the hub knows and plays scripted strokes on it:

```bash
cd Link
cargo build --release -p link-probe
target/release/link-probe --name Probe --share pointer:pad --every 1 --for 30
```

```text
link-probe: Probe connected to Link Hub on link-hub as peer 2
shares pad (pointer) as feed 4
demand on pad: wanted at 100 a second, fields [position, pressure]
```

The last line comes once a route reads it. Add this route to the
session file, after the first (or make it in the window, from
`Probe/pad` to `Tutorial/lamps`), and start the hub again:

```json
{ "name": "pad to lamps",
  "from": { "owner": "Probe", "channel": "pad" },
  "to": { "owner": "Tutorial", "channel": "lamps" },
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
same channel. Here the Remap's `in` is left at *declared*, and it
works, because `pointer` declares the range of `pressure`. The
Destination's `tint` has no wire and takes the constant in `inputs`.

## 10. When it does not work

| What you see | Where | Cause and remedy |
| --- | --- | --- |
| `Row 1: '' is not a valid channel name` | Control Channel Hub's Inspector | A new, blank row. Give it a name and the schema `empty` |
| `Channel 'channel' asked for by ... is not declared here` | Control Channel Hub's Inspector | A pool or a map still has its default channel name, or the warning is stale (§4, step 6) |
| No sphere appears | Scene | The pool's *Prefab* is empty, the pool is not under the object with the channel hub, or the channel names differ |
| `No access: readable, writable or both.` | Link Channel Shares | A new row: choose its *Access* |
| The peer is not in the *Hub* tab | Hub's window | The scene is not playing; the hub runs with `--local-only` and the connection's *Hub* is `First Found` (set `Address`); or another port |
| The hub does not start: the port is taken | Terminal | Another hub is running. Stop it, or use `--port` and the same port in *Address* |
| Route state `missing-client` | *Routes* tab | No client of that name is connected: the scene is stopped, or its *Client Name* is not the route's owner |
| Route state `missing-channel` | *Routes* tab | The client shares no channel of that name. Check the *Shares* rows and *Shared As* |
| Route state `wrong-access` | *Routes* tab | The *from* channel must be readable and the *to* channel writable |
| `no-range` on a Remap or a Curve | Graph view, session bar (*N errors*), `link-graph check` | Its range is *declared* and the field declares none (§7.2, step 1) |
| `type-mismatch` on a wire | Graph view | A float wired to a colour, and so on. Put a node between them (*Gradient*, *Split*, *Join*) |
| Old routes with errors at start | Session bar | The window opened its last session. Press **New** |
| The map reports a problem and the bottom row is empty | Link Graph Map's Inspector | Its output is also a writable share or written by another operation; or its graph was made for other fields (*Graph errors*) |

## 11. How this was last checked

On 2026-12-23, on the Mac (macOS 15, Unity 6000.7.0f1, the release
hub of protocol 0.3), by an agent, at the close of Link Phase 4.

**Run as written:**

- The three scripts, compiled in `Assets/Scratch/LinkTutorial` with no
  assembly definition.
- §4 in Play Mode: 3 live streams, begun and ended counts advancing,
  no problem on the channel hub.
- §6 against a headless hub: the peer `Tutorial`, `pulses` readable
  with the schema `empty+x+level`, not wanted.
- §7's route, loaded from the session file of §9.2: bound, no errors;
  `pulses` wanted at 100/s for `x` and `level`; `lamps` written with
  `size = 0.2 + 0.8 × level` and the gradient's colours.
- §8 both ways: the new graph for the two channels has only `x` wired;
  the imported file gives an asset with no errors; `lamps` and
  `lamps-local` agree within a frame (for example 0.673 and 0.671).
- §9.1 in a scene holding only the script: connected, both shares
  made, all three channels live.
- §9.2: `link-graph check` with both results quoted; the hub loading
  a session by name (checked with a session already in
  `Link/Sessions`) and by path.
- §9.3: both peers listed, both routes bound with no errors, green
  lamps arriving.
- The hub stopped and started while the scene played: the client
  connected again.
- The pictures of the scene and of Unity's graph editor are captures
  of these runs.

**Not run as written:**

- **The clicks.** An agent cannot click the hub's window or Unity's
  Inspectors. The Inspector steps were done by setting the same
  serialized fields and calling the functions the buttons call; the
  blank first row, the unset access and the stale warning were seen
  that way. The window's steps (§5 to §7) were written from its
  source (`Link/Hub/app/src`) and its recorded captures, and their
  effect was checked through the session file. The owner passed the
  window's graph view by hand at Phase 4's checkpoint 1, on another
  route.
- `Link/hub.sh` with the window was not started; every hub here was
  `Link/hub.sh headless`.
- `First Found` against a hub without `--local-only` was not tried.

A person who follows §5 to §7 by hand should correct what differs.

## 12. Ease of use: what this tutorial found

What was slow, surprising or easy to get wrong, in the order met.
Those of Link's that deserve work were taken up by the plan of
[Phase 5](../Phase5-EaseOfUse.md) (its §5.1 answers each row); what
belongs to Control Channels is in the [Backlog](../Backlog.md) §8.

| Found | Where | Note |
| --- | --- | --- |
| Two scripts before anything is seen | §3 | The packages have no ready component that draws a stream, and the demo scenes' handlers are in `Assets`, not in a package. A first channel costs about a hundred lines |
| A blank first row | §4, step 3 | The first row of the channel hub's list has no name, no schema and 0 strands, and shows an error until filled. A row's defaults (`channel`, `empty`, 16 and 1,024) apply only from code |
| A stale warning | §4, step 6 | A pool's default channel name leaves a warning on the channel hub after the name is corrected |
| *Added Fields* is typed text | §4, §7.1 | `x:fixed, size, tint:color` must be typed again for each channel of the same shape; nothing names a schema once for several rows without code |
| A new share has no access | §6 | An error until chosen; `Readable` would be a harmless default |
| `--local-only` and *First Found* do not meet | §5, §6 | The safest way to start the hub is the one a default connection cannot find |
| The window opens its last session | §5 | Its routes show errors against a new scene until **New** is pressed |
| ***declared* is the default and fails on simple channels** | §7.2 | The first Remap on a channel of `empty` and added fields gives `no-range`. This is the step most likely to stop a newcomer. A row cannot declare a range; only a schema registered in code can (`LinkSchemaRanges.Register`) |
| One writer for a channel | §8 | A map and a writable share cannot write the same channel, so comparing the hub's work with the scene's needs a second channel and a second pool |
| The same graph is made twice | §7.2, §8 | By hand in two editors with different labels (`in` and *In Declared*), or through export and import. No step sends a route's graph to a scene, or back |
| A headless hub takes no routes | §9.2 | A route comes from the window or from a session file written by hand; no command adds one |
| `link-graph check` wants schemas | §9.2 | A session file written by hand must spell each end's schema field by field to be checked |
| `hub.sh build` leaves the tools | §9.3 | It builds the window, the headless hub and the mock, not `link-probe` or `link-graph`. A `link-probe` built before protocol 0.3 connected, shared its channel and declared no ranges, with nothing to say it was old: the route reported `no-range` |
| The probe's strokes leave `pointer`'s range | §9.3 | Its `position.x` runs from -0.5 to 0.5 where `pointer` declares 0 to 1, so the tutorial reads `y` |
| Nowhere to put a tutorial's files | §2 | No folder under `Unity/Assets` is ignored by git; what a reader makes shows as untracked |

What was easy: a channel is one row and needs nothing of Link; a
share is one row; a new route wires same-name fields by itself and
shows live values; the client reconnects by itself; the scene and the hub agree within a
frame.
