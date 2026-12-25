# Tutorial: an effect on a sound, and one reverb for several

You put an effect beside an audio clip, then give three sources at three
places one reverb, so that they sound as if they were in one room. It is done
twice: by hand in the Editor, with no script, and from one script.

It takes about fifteen minutes. Last checked on 2026-12-25
([§7](#7-how-this-was-last-checked) says which steps were run and which were
not).

![The Hierarchy of §4, the send of one source and the bus](Images/EffectsAndSharedReverb-Bus.png)

*Where §4 leads: three stems of a track, each with a send, and a bus with one
plate reverb.*

## Contents

1. [What you build](#1-what-you-build)
2. [Before you start](#2-before-you-start)
3. [An effect on a clip](#3-an-effect-on-a-clip)
4. [A reverb that three sources share](#4-a-reverb-that-three-sources-share)
5. [The same from one script](#5-the-same-from-one-script)
6. [When it does not work](#6-when-it-does-not-work)
7. [How this was last checked](#7-how-this-was-last-checked)
8. [Ease of use: what this tutorial found](#8-ease-of-use-what-this-tutorial-found)

## 1. What you build

```mermaid
flowchart LR
    M["Melody<br/>Audio Source"] --> ME["Sound Effects<br/>echoes, on the melody alone"] --> MS[Sound Send]
    B["Bass<br/>Audio Source"] --> BS[Sound Send]
    D["Drums<br/>Audio Source"] --> DS[Sound Send]
    MS --> OUT["What you hear"]
    BS --> OUT
    DS --> OUT
    MS -. a copy .-> BUS["Sound Bus<br/>one reverb"]
    BS -. a copy .-> BUS
    DS -. a copy .-> BUS
    BUS --> OUT
```

| Component | What it does |
| --- | --- |
| **Sound Effects** | Up to four effects in a row on the sound of the Audio Source beside it, whatever that plays |
| **Sound Bus** | Up to four effects on what other sources send to it. It has no Audio Source and no place in the scene |
| **Sound Send** | Lets the sound of its Audio Source pass and gives a copy of it to a bus |

Which to use: *Sound Effects* for what belongs to one sound, such as a
distortion or an echo. A *Sound Bus* for what belongs to the room, such as a
reverb. One reverb for ten sources costs less than two reverbs, and its tail
goes on after a source has stopped.

## 2. Before you start

- Open the project `Unity/` in Unity 6000.7.0f1.
- The clips are stems of a track in `Assets/Music`, which come through Git
  LFS. If they are a few hundred bytes long, run `git lfs pull`. Any other
  clips will do. In these, the melody and the bass play from the first second;
  the drums are faint at first and come in at about 25 s.
- Make a folder `Assets/Tutorial` for what you make here. It is yours: do not
  commit it, and delete it with its `.meta` file when you are done.
- **File > New Scene**, choose **Basic (URP)**, press **Create**, and save it
  as `Assets/Tutorial/SharedReverb.unity`. Its camera carries the Audio
  Listener.

## 3. An effect on a clip

1. **GameObject > Audio > Audio Source**. Name the object `Melody`.
2. In its Audio Source, set **Audio Generator** to
   `Assets/Music/Anubis/Anubis STEMS MELODY`, and turn **Loop** on. (The field
   takes a clip as well as a generator.) Leave **Play On Awake** on.
3. **Add Component > Sonosthesia > Sound > Sound Effects**. It shows four
   slots, numbered, all **Off**: the sound passes untouched.
4. In slot 1, open the list and choose **Echoes**. Its knobs appear, with a
   **Mix** of 35 %.
5. Enter Play Mode. The melody repeats as a pattern. Select *Melody* if the
   Inspector is empty, and turn these knobs while it plays (drag up or down):
   - **Mix**, from the clip as it is (0 %) to the echoes alone (100 %);
   - **Feedback**, how long the pattern goes on;
   - **Time**, in seconds, or in beats when **Count In** is *Beats*. The beats
     are those of **Tempo**, below the fourth slot.
6. The switch beside the name of the effect turns the slot off and on without
   a click. In slot 2, choose **Plate**: the echoes go into a reverb. The
   slots run from 1 to 4.
7. Leave Play Mode. **What you changed while it played is lost**, as with any
   component. Set slot 1 to **Echoes** with a **Mix** of 30 %, and slot 2 to
   **Off**, again, now that nothing plays.

## 4. A reverb that three sources share

1. Duplicate *Melody* twice (Ctrl+D, or ⌘D on a Mac). Name the copies `Bass`
   and `Drums`, give them `Anubis STEMS BASS` and `Anubis STEMS DRUMS`, and
   **remove their Sound Effects** (the ⋮ of the component, **Remove
   Component**).
2. Select the three sources and, in their Audio Source, set **Spatial Blend**
   to 1 (*3D*), and under **3D Sound Settings** the **Min Distance** to 5. Place
   them at (−5, 1, 0), (0, 1, 0) and (5, 1, 0). The camera of the new scene is
   at (0, 1, −10) and looks at them.
3. **GameObject > Create Empty**, named `Shared Reverb`. **Add Component >
   Sonosthesia > Sound > Sound Bus**. It shows the same four slots.
4. In slot 1 of the bus choose **Plate**. Its **Mix** is 100 % here, and that is
   right: the sources are heard already, and the bus adds the reverb alone. Its
   **Decay** starts at 3 s.
5. Select the three sources again and **Add Component > Sonosthesia > Sound >
   Sound Send**. Drag *Shared Reverb* from the Hierarchy to its **Bus**, and
   set **Level Db** to −8. On *Melody* the send must be **below** Sound Effects:
   it copies what the components above it have done.
6. Enter Play Mode. The three stems play from three places in one room.
7. Try these while it plays:
   - Move *Drums* away, to (5, 1, 20). They get quieter, and the reverb
     becomes more of what is left of them: **Far Level Db** adds up to 6 dB to
     the send between **Near Distance** and **Far Distance**.
   - Turn **Level Db** of one source to −60: it sends nothing, and stands
     outside the room.
   - Switch off the Audio Source of all three. What they played last rings on
     in the bus. With a reverb in *Sound Effects* it would have been cut.
     Switched on again, they start from the beginning.
   - Turn **Decay** of the bus from 1 to 8 s: one knob for the whole room.

## 5. The same from one script

1. Make the script `Assets/Tutorial/SharedReverb.cs`:

```csharp
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;

/// <summary>Three clips at three places, one with an effect of its own, in one reverb.</summary>
public class SharedReverb : MonoBehaviour
{
    public AudioClip[] clips;
    [Range(-60f, 12f)] public float sendDb = -8f;
    [Range(0.2f, 10f)] public float decay = 3f;

    SoundBus _bus;
    SoundSend[] _sends;
    float _decaySet;

    void Start()
    {
        // The bus: one object with no AudioSource. In a bus an effect starts at a mix of 100 %.
        _bus = new GameObject("Shared Reverb").AddComponent<SoundBus>();
        _bus.SetModule(0, ModuleType.Plate);
        _bus.SetCell(0, 0, decay); // cell 0 of a Plate is its decay, in seconds
        _decaySet = decay;

        _sends = new SoundSend[clips.Length];
        double start = AudioSettings.dspTime + 0.2;
        for (int i = 0; i < clips.Length; i++)
        {
            var go = new GameObject(clips[i].name);
            go.transform.position = new Vector3(5f * (i - 0.5f * (clips.Length - 1)), 1f, 0f);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clips[i];
            source.loop = true;
            source.spatialBlend = 1f;
            source.minDistance = 5f;

            // An effect on the first one alone. It is added before the send, so the send copies its sound too.
            if (i == 0)
            {
                var effects = go.AddComponent<SoundEffects>();
                effects.SetModule(0, ModuleType.Echoes);
                effects.SetMix(0, 0.3f);
            }

            _sends[i] = go.AddComponent<SoundSend>();
            _sends[i].bus = _bus;
            _sends[i].levelDb = sendDb;
            source.PlayScheduled(start);
        }
    }

    void Update()
    {
        foreach (SoundSend send in _sends) send.levelDb = sendDb;
        if (decay == _decaySet) return;
        _decaySet = decay;
        _bus.SetCell(0, 0, decay);
    }
}
```

2. In a new scene (**Basic (URP)**), add the script to an empty object. Set
   **Clips** to the three stems, the melody first, and enter Play Mode.
3. **Send Db** and **Decay** can be moved while it plays.

What to know when you write your own:

- **An effect is a number for a slot (0 to 3), and its values are cells** (0 to
  7), in the order the Inspector shows them. `SetModule` gives a slot its
  effect with good starting values; call it before `SetCell` and `SetMix`.
- **`SetCell` moves a value smoothly** and can be called when something
  changes. For a value set every frame use
  `StreamParameter(EffectChainParameters.Cell(slot, cell), value)`, which joins
  one frame to the next.
- **The order of `AddComponent` is the order of the sound.** Effects come before the
  send.
- **The assembly**: a script directly under `Assets` sees these types. In an
  assembly definition of your own, refer to `Sonosthesia.Sound.Unity` and
  `Sonosthesia.Sound.Engine`.
- `SoundEffects` and `SoundBus` also take a patch from a file:
  `effects.ApplyPatch(SynthPatch.FromJson(asset.text))`, with one of the twelve
  in `Packages/com.sonosthesia.sound/Factory/Patches/Effects`.

## 6. When it does not work

| What you see or hear | Why |
| --- | --- |
| No reverb | The bus has no effect in it (an empty bus is silent), its slot is switched off, the send has no **Bus**, or its **Level Db** is −60 |
| The sound itself is louder with the bus | A **Mix** below 100 % in the bus gives the dry sound a second time |
| The reverb does not have the echoes in it | **Sound Send** is above **Sound Effects** on the object |
| The reverb goes on with the volume of the Audio Listener at 0 | That volume does not reach a bus's output. Turn down the sources, or the bus's output gain |
| No sound in the Editor at all | **Mute Audio** in the Game view |
| A warning that a bus takes 32 sources | It is full. Sources that have been destroyed give their places back |

## 7. How this was last checked

On 2026-12-25, Unity 6000.7.0f1 on a Mac (Apple silicon), at the end of
[phase 8](../Done/Phase8-ModulesEffectsAndSemiModular.md) (its §10.15).

- **Done with the real Editor**, by an agent through its command line: the
  scene from its template; the objects and components by the menu items named
  here; every value of §3 and §4; Play Mode; the four things to try in §4; the
  loss of what was changed while playing; the script of §5 in a scene of its
  own, its two values moved while it played; a factory patch applied from its
  file. The levels in the bus were read while it played, and the Inspector was
  looked at in pictures.
- **Not done**: the mouse. Values were set through the components and not by
  turning a knob, dragging an object to **Bus** or choosing from a list.
- **Not heard.** An agent cannot listen, so "sounds as if in one room" is the
  reader's to judge.

## 8. Ease of use: what this tutorial found

| Found | What became of it |
| --- | --- |
| **Level Db at −60 still sent something** from a 3D source: the distance added up to 6 dB to it | Corrected: a send at −60 is shut at any distance |
| The switch of an effect had its label above it in the Inspector | Corrected |
| **An effect patch cannot be loaded or saved from the Inspector.** The twelve that come with the package can be reached by code, or through *Synth Presets* and a panel | [Backlog](../Backlog.md) §7 |
| **Changes made in Play Mode are lost**, and Play Mode is when an effect is heard. Every value has to be noted and set again | [Backlog](../Backlog.md) §7, with the patches: saving one while it plays would solve it |
| Each send has to be told its bus. With ten sources, a selection of all of them does it in one go | As it is: a send that found a bus by itself could find the wrong one |
| In code, a value is a cell by number (`SetCell(0, 0, decay)`) | [Backlog](../Backlog.md) §7 |
| The order of components decides what the bus hears, and nothing shows it | §4 and §6 say so. The Inspector of a send could |
| Four slots are a long Inspector, most of it below the window's edge | As it is |
| The first choice of music was silent for its first ten seconds | Other stems |
