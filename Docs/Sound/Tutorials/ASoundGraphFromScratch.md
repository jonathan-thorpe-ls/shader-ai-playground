# Tutorial: an instrument drawn as a graph

You draw an instrument node by node while it plays, give it three knobs, save a
patch of it, and play it in a scene of your own. Then you make the same
instrument from one script.

You need no knowledge of synthesis: each step says what to listen for. Last checked
on 2026-12-25 ([§9](#9-how-this-was-last-checked) says which steps were run and
which were not).

![The finished graph](Images/ASoundGraphFromScratch-Graph.png)

*Where §5 leads: fifteen nodes, from the notes on the left to the output on the
right.*

## Contents

1. [What you build](#1-what-you-build)
2. [Before you start](#2-before-you-start)
3. [The first sound](#3-the-first-sound)
4. [A tone that opens](#4-a-tone-that-opens)
5. [Knobs, touch and a room](#5-knobs-touch-and-a-room)
6. [A patch, and a scene of your own](#6-a-patch-and-a-scene-of-your-own)
7. [The same from one script](#7-the-same-from-one-script)
8. [When it does not work](#8-when-it-does-not-work)
9. [How this was last checked](#9-how-this-was-last-checked)
10. [Ease of use: what this tutorial found](#10-ease-of-use-what-this-tutorial-found)

## 1. What you build

A soft key instrument: a bright wave through a filter that opens when a note
starts and closes again, louder when it is struck harder, in a room.

| Word | Meaning |
| --- | --- |
| **Sound** (orange wire) | What you hear, or will |
| **Value** (blue wire) | A number that changes: an envelope, a knob, how hard a note was struck |
| **Gate** (green port) | On or off, such as a key held down |
| **Voice Mix** | Everything before it exists once **for each note**. Everything after it is shared |

## 2. Before you start

- Open the project `Unity/` in Unity 6000.7.0f1, and turn off **Mute Audio** in the
  Game view.
- Make a folder `Assets/Tutorial` for what you make here. It is yours: do not
  commit it, and delete it with its `.meta` file when you are done.
- Have the graph window and the Game view both in sight, side by side.

## 3. The first sound

1. Right-click `Assets/Tutorial` and choose **Create > Sonosthesia > Sound > Sound
   Graph: Instrument**. Type `SoftKeys` and press Enter. The graph opens: an
   *Oscillator* and an *ADSR* into an *Amp*, then *Voice Mix* and *Output*.
2. Press **Listen** in the window's toolbar. The scene `GraphPlay` opens and plays
   your graph. (If a scene of yours has unsaved changes, Unity asks about it
   first.)
3. Click a key on the screen and hold it. The computer keyboard plays too, once you
   have clicked in the Game view: **Z** to **M** is one octave, **Q** to **U** the next. So
   does any MIDI keyboard.
4. Hold a note and look at the graph: a small box beside each output shows what it
   gives now.
5. On the *ADSR*, set **Attack** 0.01, **Decay** 0.8, **Sustain** 0.4 and **Release**
   0.6. Each change is heard at once: the note now starts loud, sinks, and rings a
   little when you let go.

Leave it playing for all of §4 and §5.

## 4. A tone that opens

1. Right-click an empty place and choose **Add Node** (or press Space). Type `plain
   filter` and take **Plain Filter**. A warning says that it reaches no *Output*:
   it is not wired yet.
2. Drag from the *Oscillator*'s **Out** to the filter's **In**, and from the
   filter's **Out** to the *Amp*'s **In**. The new wire takes the place of the old one.
3. Set the filter's **Cutoff** to 600. The sound becomes dull.
4. On the *Voice Mix*, set **Level** to 1: a filter takes loudness away.
5. Add three nodes: a second **ADSR**, a **Multiply** (not *Multiply Audio*) and an **Octaves**.
   Set the new *ADSR* to **Decay** 0.5 and **Sustain** 0, and leave the rest.
6. Wire them:

   | From | To |
   | --- | --- |
   | second *ADSR*, **Out** | *Multiply*, **A** |
   | *Multiply*, **Out** | *Octaves*, **Shift** |
   | *Octaves*, **Out** | *Plain Filter*, **Cutoff** |

7. Set *Multiply* **B** to 3 and *Octaves* **In** to 400. Each note now opens three
   octaves above 400 Hz and closes in half a second. That is the pluck you hear.
8. Press **Tidy** in the toolbar. The nodes are placed from left to right.

**Break it on purpose.** Hold a note and delete the wire into the *Amp*'s **In**. An
error, *Nothing feeds it*, stands beside the port, and the note goes on as it was. Undo
(Ctrl+Z, or ⌘Z on a Mac) and you are back.

## 5. Knobs, touch and a room

1. Add three **Parameter** nodes and fill them in. What the table leaves out keeps
   its value.

   | Name | Group | Default | Minimum | Maximum | Unit | Taper | Per Note |
   | --- | --- | --- | --- | --- | --- | --- | --- |
   | `Brightness` | `Tone` | 400 | 80 | 6000 | Hz | Exponential | on |
   | `Sweep` | `Tone` | 3 | 0 | 6 | Octaves | Linear | off |
   | `Space` | `Output` | 0.25 | 0 | 1 | Percent | Linear | off |

2. Wire *Brightness* to *Octaves* **In**, and *Sweep* to *Multiply* **B**. As each one is
   wired, its knob appears in the panel. Turn them while you hold a note.
3. Add a **Note** and another **Multiply**. Wire the first *ADSR*'s **Out** to its **A**, the
   *Note*'s **Velocity** to its **B**, and its **Out** to the *Amp*'s **Gain**. A note struck
   harder is louder now. On the screen's keys, near the bottom of a key is hard and
   near its top is soft. The computer keyboard always strikes alike.
4. Add a **Plate**. It goes between the voices and the output, on both sides:

   | From | To |
   | --- | --- |
   | *Voice Mix*, **Left** and **Right** | *Plate*, **Left** and **Right** |
   | *Plate*, **Left** and **Right** | *Output*, **Left** and **Right** |
   | *Space*, **Out** | *Plate*, **Mix** |

5. Press **Tidy**, then save the graph with the disk in the toolbar. **What is not
   saved is heard only until the scene stops.**

The graph should look like the picture at the top, and the panel like this:

![The panel made from the graph, with a note held](Images/ASoundGraphFromScratch-Panel.png)

Beside *Tidy* stands what the instrument costs: eight notes take about 0.6 % of a
processor core. That is an estimate, measured on an Apple M3 Pro.

## 6. A patch, and a scene of your own

**A patch** is one setting of the knobs.

1. In the panel, turn **Brightness** to about 1.5 kHz and **Space** to 50 %.
2. Press **Save as**, type `Bright Hall`, press **OK**.
3. Press **Init** for the graph's own values, then **>** to come back to your patch.
4. Stop Play Mode. The patch is kept in the folder `GraphPatches` of Unity's
   persistent data. On a Mac that is
   `~/Library/Application Support/DefaultCompany/SoundSynthesis/GraphPatches`.
   Copy `Bright Hall.json` from there to `Assets/Tutorial`: §7 uses it.

**In your own scene** the instrument is a component:

1. **File > New Scene**, **Basic (URP)**, **Create**. Save it as
   `Assets/Tutorial/SoftKeys.unity`.
2. **GameObject > Audio > Audio Source**. Name the object `Soft Keys`.
3. **Add Component > Sonosthesia > Sound > Graph Synth Generator**, and drag `SoftKeys` to
   its **Graph**. Your three knobs appear in the Inspector, and what you set there
   is saved with the scene.
4. Add **Computer Keyboard Input** and **Sequence Synth Input** from the same menu, and
   drag the *Graph Synth Generator* to the **Synth** field of each.
5. Enter Play Mode. The sequence plays a short loop, and you can play over it.
   Remove *Sequence Synth Input* when you have heard enough.

A graph that names a wavetable or a sample (a *Wave* node, for example) also needs the
fields **Tables** and **Samples**: give them `FactoryWavetables` and `FactorySamples`.

## 7. The same from one script

1. Make the script `Assets/Tutorial/SoftKeysInCode.cs`:

```csharp
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using UnityEngine;

/// <summary>An instrument drawn as a graph in code, played by the same script.</summary>
public class SoftKeysInCode : MonoBehaviour
{
    [Tooltip("A patch saved from the panel, or none.")] public TextAsset patch;
    [Range(80f, 6000f)] public float brightness = 400f;
    [Tooltip("How far each note opens and closes by itself, in octaves.")] [Range(0f, 3f)] public float sway = 1f;

    static readonly float[] Pitches = { 48f, 55f, 60f, 64f, 67f, 64f, 60f, 55f };

    GraphSynthGenerator _synth;
    int _brightness, _ofNote;
    int _voice = -1, _step;
    float _brightnessSet, _started = -1f;

    static SoundGraphModel Draw()
    {
        var g = new SoundGraphModel { name = "SoftKeys" };

        // The controls. One with a name is a knob in the Inspector, a value in patches, and open to scripts.
        SoundGraphNode bright = g.Add("Parameter").Set("Name", "Brightness").Set("Group", "Tone").Set("Minimum", 80f).Set("Maximum", 6000f).Set("Default", 400f)
            .Set("Unit", (float)ParamUnit.Hz).Set("Taper", (float)ParamTaper.Exponential).Set("PerNote", 1f);
        SoundGraphNode sweep = g.Add("Parameter").Set("Name", "Sweep").Set("Group", "Tone").Set("Maximum", 6f).Set("Default", 3f).Set("Unit", (float)ParamUnit.Octaves);
        SoundGraphNode space = g.Add("Parameter").Set("Name", "Space").Set("Group", "Output").Set("Default", 0.25f).Set("Unit", (float)ParamUnit.Percent);

        // The tone: a saw through a filter that an envelope opens by octaves.
        SoundGraphNode osc = g.Add("Oscillator");
        SoundGraphNode opening = g.Add("Adsr").Set("Decay", 0.5f).Set("Sustain", 0f);
        SoundGraphNode amount = g.Add("Times"), cutoff = g.Add("Octaves"), filter = g.Add("PlainFilter");
        g.Connect(opening["Out"], amount["A"]).Connect(sweep["Out"], amount["B"]);
        g.Connect(bright["Out"], cutoff["In"]).Connect(amount["Out"], cutoff["Shift"]);
        g.Connect(osc["Out"], filter["In"]).Connect(cutoff["Out"], filter["Cutoff"]);

        // The level: another envelope, by how hard the note is struck.
        SoundGraphNode note = g.Add("Note");
        SoundGraphNode level = g.Add("Adsr").Set("Attack", 0.01f).Set("Decay", 0.8f).Set("Sustain", 0.4f).Set("Release", 0.6f);
        SoundGraphNode loudness = g.Add("Times"), amp = g.Add("Amp");
        g.Connect(level["Out"], loudness["A"]).Connect(note["Velocity"], loudness["B"]);
        g.Connect(filter["Out"], amp["In"]).Connect(loudness["Out"], amp["Gain"]);

        // All the notes together, in one room.
        SoundGraphNode voices = g.Add("VoiceMix"), plate = g.Add("Plate"), output = g.Add("Output");
        g.Connect(amp["Out"], voices["Left"]);
        g.Connect(voices["Left"], plate["Left"]).Connect(voices["Right"], plate["Right"]).Connect(space["Out"], plate["Mix"]);
        return g.Connect(plate["Left"], output["Left"]).Connect(plate["Right"], output["Right"]);
    }

    void Start()
    {
        SoundGraphAsset graph = SoundGraphAsset.Create(Draw());
        if (graph.Messages.Length > 0) Debug.LogWarning(graph.Messages, this);
        _synth = gameObject.AddComponent<GraphSynthGenerator>(); // brings its AudioSource
        _synth.SetGraph(graph);
        if (patch != null && !_synth.ApplyPatch(SynthPatch.FromJson(patch.text))) Debug.LogWarning("This patch is of another graph.", this);
        _brightness = _synth.Find("Brightness");
        _ofNote = _synth.FindDestination("Brightness");
        if (patch != null) brightness = _synth.GetParameterTarget(_brightness);
        _brightnessSet = brightness;
        if (patch == null) _synth.SetParameterIndex(_brightness, brightness);
    }

    void Update()
    {
        if (brightness != _brightnessSet) _synth.SetParameterIndex(_brightness, _brightnessSet = brightness);

        if (_started < 0f || Time.time - _started > 0.5f)
        {
            if (_voice >= 0) _synth.NoteOff(_voice);
            _voice = _synth.NoteOn(Pitches[_step % Pitches.Length], _step % 4 == 0 ? 0.9f : 0.5f);
            _step++;
            _started = Time.time;
        }
        // This note alone, in octaves from the knob.
        _synth.StreamVoiceParameter(_voice, _ofNote, sway * Mathf.Sin((Time.time - _started) * 4f * Mathf.PI));
    }
}
```

2. In a new scene (**Basic (URP)**), add the script to an empty object and enter Play
   Mode. It plays a line, and each note opens and closes by itself.
3. Move **Brightness** and **Sway** while it plays.
4. Stop, drag `Bright Hall` from `Assets/Tutorial` to **Patch**, and play again. The
   patch you saved from the panel fits, because the graph has the same name.

What to know when you write your own:

- **`Add` takes the id of a node, not its title.** Most are the title without spaces.
  Three to watch: *Multiply* is `Times`, *Multiply Audio* is `Multiply`, *ADSR* is `Adsr`. All
  are in `Packages/com.sonosthesia.sound.graph/Runtime/Core/SoundNodeCatalogue.cs`.
- **`Set` does not check names.** The check is `Create`: what it finds wrong is in
  `Messages`, a line each. Always look at it.
- **To change a graph while it plays**, change a copy (`graph.Model.Clone()`) and give it to
  `graph.Take(copy)`. Held notes go on.
- **One knob for every note** is `SetParameterIndex`, or `StreamParameter` for a value you
  set each frame. **One note alone** is `StreamVoiceParameter`, for a parameter that has
  *Per Note* on. For one with an exponential taper it is counted in octaves.
- **You can mix the two ways**: draw the graph, and give the script a public
  `SoundGraphAsset` field instead of `Draw()`.
- **The assembly**: a script directly under `Assets` sees these types. In an assembly
  definition of your own, refer to `Sonosthesia.Sound.Graph`,
  `Sonosthesia.Sound.Graph.Unity`, `Sonosthesia.Sound.Unity` and `Sonosthesia.Sound.Engine`.

**Where to go next:** the twelve graphs of the package, in
`Packages/com.sonosthesia.sound.graph/Factory/Graphs`. The list in `GraphPlay` plays them
([Demos](../Demos.md) §14.2). To change one, copy its `.soundgraph` file, without its
`.meta`, to `Assets/Tutorial` in the Finder or the Explorer, open the copy and press **Listen**.

## 8. When it does not work

| What you see or hear | Why |
| --- | --- |
| The window has no toolbar, so no **Listen** | Close every graph window, then open the graph again |
| A knob does not appear | The *Parameter* has no name, or its wire does not reach the *Output* |
| You made a variable in the *Blackboard*, and *Listen* says that this is a part | Inputs and outputs in the *Blackboard* make a graph a node for other graphs. A knob is a *Parameter* node. Delete the variable |
| The computer keyboard is silent | Click in the Game view first |
| A new **Default** of a *Parameter* does not move its knob | A knob you have turned keeps its value. Press **Init** |
| Your patch is not in the panel's list | The graph's file has another name than when you saved it |
| **Listen** did nothing but show a message | The message says why: the graph has an error, or was never saved |
| No sound in the Editor at all | **Mute Audio** in the Game view |

## 9. How this was last checked

On 2026-12-25, Unity 6000.7.0f1 on a Mac (Apple silicon), at M14 of
[phase 9](../Done/Phase9-ModularGraphInstrument.md).

- **Done with the real Editor**, by an agent through its command line: the menu item and the
  typed name; the buttons *Listen*, *Tidy*, *Save*, *Save as*, *OK*, *Init* and *>*;
  every node, wire and value of §3 to §5 in the open window, while a note was held;
  the broken wire and the undo; the scene of §6 by its menu items; the script of §7,
  its *Brightness* moved, and the patch given to it. The level was read
  while it played, and the windows were looked at in pictures. The graph of the script
  was compared with the drawn one: they are the same.
- **Not done**: the mouse. Nodes were added and wired by calls to the window's graph, not
  by the *Add Node* list and by dragging. The scene was made without the *New Scene*
  dialog, and assets were not dragged to fields.
- **Not heard** by the one who wrote it. An agent cannot listen, so "dull", "pluck" and "a room" are the
  reader's to judge.

## 10. Ease of use: what this tutorial found

| Found | What became of it |
| --- | --- |
| **The window opened with no toolbar**, so with no *Listen*. Unity hides the toolbars of an empty graph window, and a window opened while one is there copies that | Corrected: a sound graph that opens with none gets them back |
| **A patch cannot be brought from the panel into a project** except by finding a folder in the system's library | [Backlog](../Backlog.md) §7 |
| **Patches belong to a graph by its file's name.** Rename the graph and they are gone from the list | [Backlog](../Backlog.md) §7 |
| Filling in a *Parameter* is eight fields, for each knob | As it is. Copying one that is filled in is faster |
| Two nodes are called *Multiply* and *Multiply Audio*, and in code `Times` and `Multiply` | [Backlog](../Backlog.md) §7 |
| In code a wrong name of a value is told only when the graph is built, and values are all numbers (`(float)ParamUnit.Hz`) | [Backlog](../Backlog.md) §7 |
| The *Synth* field of each input has to be filled by hand, though the synthesizer is on the same object | [Backlog](../Backlog.md) §7 |
| After an edit and its undo the window still says that it has unsaved changes | Unity's. [Backlog](../Backlog.md) §7 |
| A filter makes the sound so much softer that the first thing it needs is more level | §4 says so |
