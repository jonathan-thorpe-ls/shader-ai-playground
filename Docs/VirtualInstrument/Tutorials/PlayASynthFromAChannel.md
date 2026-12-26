# Tutorial: play a synth from a channel

You make a pad that plays a synthesizer. Pressing it starts a note; sliding
sideways bends the note, and sliding up opens its tone and its reverb. You set it
up by hand, with no script, and then make the same thing from one script with
another instrument.

You need no knowledge of synthesis or of channels. The part by hand takes about
fifteen minutes. Last checked on 2026-12-26
([§7](#7-how-this-was-last-checked) says which steps were run and which were not).

![The Inspectors of the two players while the pad is held](Images/PlayASynthFromAChannel-Players.png)

*Where §3 and §4 lead: what each field moves on this synth, and its value now, while
the pad is held near its top right corner. Dimmed fields move nothing on this patch.*

## Contents

1. [What you build](#1-what-you-build)
2. [Before you start](#2-before-you-start)
3. [A pad that plays](#3-a-pad-that-plays)
4. [The pad moves the reverb](#4-the-pad-moves-the-reverb)
5. [The same from one script](#5-the-same-from-one-script)
6. [When it does not work](#6-when-it-does-not-work)
7. [How this was last checked](#7-how-this-was-last-checked)
8. [Ease of use: what this tutorial found](#8-ease-of-use-what-this-tutorial-found)

## 1. What you build

```mermaid
flowchart LR
    M[mouse on the Pad] --> P([pad])
    P --> A[Sound Map<br/>Pad To Voice] --> V([voices]) --> VP[Voice Player] --> S[Synth]
    P --> B[Sound Map<br/>Pad To Shared] --> H([shared]) --> SP[Shared Player] --> S
```

| Word | Meaning |
| --- | --- |
| Channel | A named place that carries streams. The *Control Channel Hub* lists a scene's channels |
| Stream | One thing with a beginning and an end: here, one press of the pad |
| Voice channel | Each of its streams is one note of the synth, from its start to its end |
| Shared channel | Its streams pull on what all notes share, such as the reverb. When they end, the synth goes back to its own sound |
| Sound Mapping | An asset with rows: this field of one channel moves that field of the other |

The reasons for all of this are in [Design](../Design.md#15-sound-channels) §15.

## 2. Before you start

- Open the project `Unity/` in Unity 6000.7.0f1, and turn off **Mute Audio** in the
  Game view.
- Make a folder `Assets/Tutorial` for what you make here. It is yours: do not
  commit it, and delete it with its `.meta` file when you are done.

## 3. A pad that plays

**The scene and the synth**

1. **File > New Scene**, **Basic (URP)**, **Create**. Save it as
   `Assets/Tutorial/Pad.unity`.
2. **GameObject > Audio > Audio Source**. Name the object `Synth`.
3. **Add Component > Sonosthesia > Sound > Wavetable Synth Generator**. Set its
   **Tables** to `FactoryWavetables` (in the picker, show packages with the eye icon
   if the list is empty).

**The channels**

4. **GameObject > Create Empty**, named `Channels`. **Add Component > Sonosthesia >
   Channels > Control Channel Hub**.
5. Tick **Scene Default**. Without it only the objects under *Channels* find its
   channels.
6. Under **Channels** press **+** three times and fill in the name and the schema.
   Leave the rest: a number that shows 0 takes its default.

   | Name | Schema |
   | --- | --- |
   | `pad` | `pointer` |
   | `voices` | `soundVoice` |
   | `shared` | `soundShared` |

**The pad**

7. **GameObject > 3D Object > Cube**, named `Pad`. **Position** (0, 1, 0), **Scale**
   (12, 6, 0.2).
8. Add **Sonosthesia > Channels > Input System Pointer Provider**, which reads the
   mouse, a pen and touches.
9. Add **Sonosthesia > Channels > Pointer Channel Source**. Set **Channel Name** to
   `pad`, and drag *Pad* itself to **Pad Collider**.

**From the pad to a note**

10. In `Assets/Tutorial`: **Create > Sonosthesia > Sound > Sound Mapping**, named
    `Pad To Voice`. Set **Input Schema** to `pointer`; **Output Schema** is
    `soundVoice` already.
11. Under **Rows** press **+** and fill in the row. The first row starts with zeros
    everywhere.

    | Input | From | Neutral | To | Output | At From | At To |
    | --- | --- | --- | --- | --- | --- | --- |
    | `position.x` | 0 | 0.5 | 1 | `bend` | −12 | 12 |

    In words: in the middle of the pad nothing happens, at its left edge the note is
    an octave lower and at its right edge an octave higher. Below the rows the
    Inspector names a row that cannot work, and lists the fields you can use.
12. On *Channels*, add **Sonosthesia > Sound > Sound Map**. Set **Input** to `pad` and
    **Mapping** to `Pad To Voice`. **Output** is `voices` already.
13. On *Synth*, add **Sonosthesia > Sound > Voice Player** and drag *Synth* to its
    **Synth**. The list below shows what each field moves on this synth.
14. Enter Play Mode, and press and hold the pad in the Game view. A note sounds for
    as long as you hold it. Slide sideways to bend it. Leave Play Mode.

**The tone.** The seven common words (`brightness`, `grit` and so on) are dimmed:
they need a patch that has them, and this synth is still on its plain starting
patch, *Init*. §5 uses a patch that has them. Here you reach for a part of this
instrument by its own name instead.

15. On the *Voice Player*, press **Add a Field of This Instrument…** and choose
    **Changing > Cutoff**. The field appears at the end of the list, and in the
    hub's row `voices` under **Added Fields**.
16. Add a second row to `Pad To Voice`:

    | Input | From | Neutral | To | Output | At From | At To |
    | --- | --- | --- | --- | --- | --- | --- |
    | `position.y` | 0 | 1 | 1 | `Cutoff` | −5 | 0 |

    At the top the tone is the patch's own; at the bottom its filter closes by five
    octaves.
17. Play again, and slide up and down.

## 4. The pad moves the reverb

1. Make a second *Sound Mapping*, `Pad To Shared`. Set **Input Schema** to `pointer` and
   **Output Schema** to `soundShared`. Add a row:

   | Input | From | Neutral | To | Output | At From | At To |
   | --- | --- | --- | --- | --- | --- | --- |
   | `position.y` | 0 | 0 | 1 | `ReverbMix` | 0 | 0.7 |

2. On *Channels*, add a second **Sound Map**: **Input** `pad`, **Output** `shared`,
   **Mapping** `Pad To Shared`. It warns that `ReverbMix` is no field yet. That is
   right.
3. On *Synth*, add **Sonosthesia > Sound > Shared Player** and drag *Synth* to its
   **Host**.
4. Press its **Add a Field of This Instrument…** and choose **Effects > ReverbMix**. The
   warning goes.
5. Play, select *Synth*, and hold the pad. Its two lists now look like the picture
   at the top: `ReverbMix` shows the patch's 25 % and what sounds now.
6. Let go. The note ends, and in half a second the reverb is back at 25 %. Nothing
   you did with the pad has changed the patch.

You can edit a mapping while it plays, and it is heard at once. It is an asset, so
the change stays.

## 5. The same from one script

This one plays the semi-modular instrument with a factory patch, *Paper Reed*, and
uses the common words. **Its two mappings would play any instrument whose patch has
those words**, because they name nothing that belongs to one synth.

1. Create `Assets/Tutorial/PadFromCode.cs`:

   ```csharp
   using Sonosthesia.Channels;
   using Sonosthesia.Channels.Interaction;
   using Sonosthesia.Sound.Channels;
   using Sonosthesia.Sound.Unity;
   using UnityEngine;

   /// <summary>A pad that plays a synthesizer and moves its reverb, made when the scene starts.</summary>
   public class PadFromCode : MonoBehaviour
   {
       public WavetableSet tables;
       public SampleSet samples;
       public TextAsset patch;

       void Awake()
       {
           // Everything is made under one object that is switched off, and starts when it is whole.
           GameObject root = new("Instrument");
           root.SetActive(false);

           // The channels: what the pointer does, one voice per press, and what all voices share.
           ControlChannelHub hub = root.AddComponent<ControlChannelHub>();
           hub.Configure(ChannelClockMode.Game, false,
               new ChannelDeclaration("pad", ChannelSchemas.PointerName),
               new ChannelDeclaration("voices", SoundVoiceSchema.Name),
               new ChannelDeclaration("shared", SoundSharedSchema.Name));

           // The pad and the mouse, the pen or a finger on it.
           GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
           pad.name = "Pad";
           pad.transform.SetParent(root.transform);
           pad.transform.position = new Vector3(0f, 1f, 0f);
           pad.transform.localScale = new Vector3(12f, 6f, 0.2f);
           InputSystemPointerProvider pointers = pad.AddComponent<InputSystemPointerProvider>();
           pad.AddComponent<PointerChannelSource>().ConfigureCollider("pad", pad.GetComponent<Collider>(), Camera.main, pointers);

           // The synthesizer, with a factory patch.
           GameObject synthObject = new("Synth");
           synthObject.transform.SetParent(root.transform);
           synthObject.AddComponent<AudioSource>();
           SemiModularSynthGenerator synth = synthObject.AddComponent<SemiModularSynthGenerator>();
           synth.tables = tables;
           synth.samples = samples;
           synth.initialPatch = SynthPatch.FromJson(patch.text);

           // Input, its value at From, at rest and at To; output, what it adds at From and at To.
           SoundMapping toVoice = ScriptableObject.CreateInstance<SoundMapping>();
           toVoice.Configure(ChannelSchemas.PointerName, SoundVoiceSchema.Name, "",
               new SoundMappingRow("position.x", 0f, 0.5f, 1f, "bend", -12f, 12f),
               new SoundMappingRow("position.y", 0f, 0.5f, 1f, "brightness", -1f, 1f));
           SoundMapping toShared = ScriptableObject.CreateInstance<SoundMapping>();
           toShared.Configure(ChannelSchemas.PointerName, SoundSharedSchema.Name, "",
               new SoundMappingRow("position.y", 0f, 0.5f, 1f, "space", -1f, 1f));

           root.AddComponent<SoundMap>().Configure("pad", "voices", toVoice);
           root.AddComponent<SoundMap>().Configure("pad", "shared", toShared);
           synthObject.AddComponent<VoicePlayer>().Configure("voices", synth);
           synthObject.AddComponent<SharedPlayer>().Configure("shared", synth);

           root.SetActive(true);
       }
   }
   ```

2. Make a new scene as in §3 step 1, named `PadFromCode`, with one empty object that
   has this script. Fill in its fields:

   | Field | Asset |
   | --- | --- |
   | **Tables** | `FactoryWavetables` |
   | **Samples** | `FactorySamples` |
   | **Patch** | `PaperReed`, in `Packages/com.sonosthesia.sound/Factory/Patches/SemiModular` |

3. Play. The middle of the pad is the patch as it is. Up is brighter and in a larger
   room, down is darker and drier.
4. Stop, give **Patch** another file of that folder, such as `FarHarbour`, and play
   again. The mappings stay the same.

To play a synth from your own code, with no pad and no mapping, write the voice
channel yourself: a component that derives from `ChannelSource` has a `Writer`, with
`Begin`, `Set` and `End`. `Drone` in `Unity/Assets/Scenes/VirtualInstrument/Demos` does so
for a voice channel, and `PullPad` there for a shared one.

## 6. When it does not work

| What you see | What it is |
| --- | --- |
| *no hub on this object or above it, and no scene default hub* | **Scene Default** is not ticked on the hub |
| *No pad collider* in the Console, only in Play Mode | **Pad Collider** is empty (§3 step 9) |
| The pad does nothing, with no message | The click must be in the Game view. See whether `pad` shows a stream in the hub's **Live table** |
| *'…' is not a float field of 'soundShared'* | The hub's row does not have the field: add it with the button of the player |
| A field is dimmed in the player's list | The reason stands beside it. Usually the patch has no macro of that name |
| A row does nothing, with no message | **At To** and **At From** are both 0, as in a new row |
| Notes begin and nothing is heard | **Mute Audio** is on; or, on the semi-modular instrument, **Tables** or **Samples** is empty, which it does not say |

## 7. How this was last checked

On 2026-12-26, on a Mac (Apple silicon), Unity 6000.7.0f1, by the agent who wrote it.

**Run as written**, in an empty scene in `Assets/Tutorial`:

- §3 and §4, with the menus of *GameObject* named here, the components, their fields and
  the players' button. The mouse was moved by a script. One press held at three places
  gave one note: in the middle no bend; near the top right +9.6 semitones, `Cutoff`
  −0.25 and `ReverbMix` +0.67; near the bottom left −9.6, −4.75 and +0.04. The sound was
  darker there (its spectrum centred on 150 Hz and not on 456). After the release no
  stream was left.
- §5 with its script as printed and *Paper Reed*: `brightness` and `space` went from −0.9
  to 0.9, and the sound was brighter at the top (1,850 Hz and not 680).
- The first four messages of §6 are the ones met on the way or read in the Inspector.

**Not run as written:** the fields were filled in by a script and not with the
keyboard, the scene was the default one and not made from the *Basic (URP)* template
in the dialog, and nobody listened. §5 step 4 was not run.

## 8. Ease of use: what this tutorial found

| Found | Where | Note |
| --- | --- | --- |
| **A factory patch cannot be loaded in the Inspector.** | §3, §5 | It takes a script or a synth panel. So the part by hand stays on *Init*, whose common words are all dimmed, and those words are what the channels are for. This is the largest gap |
| **A macro cannot be named in the Inspector** | §3 | So a patch made by hand cannot get the words there either |
| No wavetable patch has `space` | §4 | That instrument's macros do not reach its effects. `ReverbMix` does it, for that instrument alone |
| Nine components and assets for one pad, and six rows to fill in | §3, §4 | Each does one thing, but nothing makes the usual set. A menu that adds the hub's rows, a map and both players to a synth would leave the mapping as the only work |
| The synth has to be dragged to the player beside it | §3 step 13, §4 step 3 | The player could take the synth on its own object when it is added. The pad's collider is the same |
| **Scene Default** is off on a new hub | §3 step 5 | The message says what is missing, but the first hub of a scene could be the default |
| The missing collider is reported only in Play Mode | §3 step 9 | In Edit Mode the source shows no problem |
| A first row of zeros | §3 steps 6 and 11 | The hub takes 0 as its default. In a mapping it is a row that does nothing, and nothing says so |
| Field names are typed | All | The mapping lists them below its rows, but a choice from a list would spare the typing |

What was easy: every missing part was named by a message where it was missing; the
players show what each field moves before anything plays; the button adds a field to
the right row; and nothing has to be put back by hand after a press.
