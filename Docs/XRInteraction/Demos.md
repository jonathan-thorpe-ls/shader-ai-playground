# XR Interaction - Demos

The demo scenes of the section: where each one is, how to build and run it,
what it shows, what it needs and how it was last checked. There are three, of
[Phase 1](Phase1-HandlesAndLayouts.md).

## 1. Where the scenes are

In `Unity/Assets/Scenes/XRInteraction/Phase1`. They are generated:
*Sonosthesia > XR Interaction > Phase 1 > Create All* makes the rig's prefab
and every scene; an entry with a scene's name makes that one. Change the
builder (`Assets/Editor/XRInteraction`), not the scene. The rig and the
materials that the scenes share are in `Assets/Scenes/XRInteraction/Shared`.

## 2. Three ways to play a scene

**With mouse and keys.** Press Play and click in the Game view. The scene
never starts a headset by itself. A sign in the scene lists the keys:

| Key | Does |
| --- | --- |
| `[` or `]` | Takes the left or the right controller. The same one twice changes the controllers for hands, which the rig has not: press it once more to have them back |
| `Tab`, `H` | Walks; turns the head |
| `W A S D`, `Q E` | Moves what was taken: across, and down or up |
| The mouse | Aims the ray of the controller that was taken at what it points at |
| Right mouse button held, or the arrows | Turns it, as long as they are held: a controller's ray then goes back to the mouse |
| `G`, or a click | Grip: holds, as long as it is down. A click on the panel presses it |
| `T` | Trigger: selects what the ray points at |
| `Shift` with `G` or `T` | The same, for the left hand |
| `2` | The upper button: *Perform* or *Edit* |
| `1` | The lower button: brings the panel, in the scene that has one |
| `U`, `Shift U` | Undo, redo |

*Two hands*: take the right controller to a thing and hold `G`; press `[` and
let go of both keys, and the right hand goes on holding; bring the left
controller to the other side, hold `Shift G`, and move. `]` takes the right
one again, which lets go. Taking both controllers at once (`[` and `]`
together) moves them together.

**By itself.** After ten seconds without a key or a mouse, a script moves the
controllers through what the scene shows, and the sign says what it does. Any
key, click or movement of the mouse gives them back.

**With a headset**, on a machine that has one: press `F8` to start it, and
again to stop it. When none answers, the sign and the Console say why. Not yet
tried with one.

## 3. The scenes

### 1 Arrange Objects

A table with things on it and two large ones behind it. In *Perform* nothing
moves. In *Edit* each thing that can be moved has brackets at its corners:
grey at rest, white when pointed at, orange when held or selected.

| Thing | Shows |
| --- | --- |
| Cube, ball, capsule, board | Move and turn freely, with one hand or two |
| Pillar | Stays upright, however the hand turns |
| Slider | Stays on its rail |
| Crate, globe | Out of reach: held at the end of the ray |

The sign gives the mode, what is selected and what an undo would take back.
One hold is one step. There is no sound.

**Last checked** on 2026-12-24, on the Mac, in the Editor:
`Sonosthesia.XRInteraction.SceneTests` plays the scene by its own script (five
holds, each of the thing it names, one with two hands, all undone); presses
the keys of the table above one after the other; and finds that at rest the
scene allocates nothing in either mode. The captures from the head's camera
were looked at. The owner tried it on that day and passed it (Checkpoint 1a).
No headset has.

### 2 Shape An Instrument

Three instruments round the place where a person stands: an arc of bars in
front, a ring of nine pads on the left, a grid of semitones on the right. Each
has a sound of its own, from Virtual Instrument's patches.

In *Perform* a fingertip plays them and nothing can be moved. In *Edit*
nothing sounds, and each can be held:

| Hold | And |
| --- | --- |
| A bar or a pad | The whole takes another shape: the arc bends, the ring widens, the cells of the grid grow |
| A ball | It is one point of the shape: an end of the arc, the radius of the ring, the number of columns. The balls of the selected instrument are there and no others: point at an instrument and press the trigger, or hold it, to select it |
| The bar in front of it | The instrument moves as a whole, and stays upright |

Beside the hand stands the value that changes. With the trigger held too, a
ball leaves its plane: one end of the arc can be lifted. One hold is one step.

**Needs** Virtual Instrument's sound mappings and touch mapping
(`Assets/Scenes/VirtualInstrument/Phase1`), which the builder reads.

**Last checked** on 2026-12-24, on the Mac, in the Editor:
`Sonosthesia.XRInteraction.SceneTests` plays the scene by its own script. The
three are played, changed in five holds, played again as they are then with a
note for each touch, and put back exactly by five undos; no note begins in
*Edit*. It also changes the mode while a pad is held down and finds no note
left; finds the three in view when the simulator starts; and finds that at
rest, with an instrument selected, the scene allocates nothing. The captures
were looked at. The tests know that notes begin and end, and not how they
sound. A person has not tried it yet, and nor has a headset.

### 3 Tune An Instrument

A harp on the left, in raga Yaman on the 22 shruti, a keyboard on the right,
and the panel between them. Point at an instrument and press the trigger: the
panel is then about it.

| On the panel | Does |
| --- | --- |
| *Perform*, *Edit*, *Undo*, *Redo* | What the buttons and keys do, and it says what an undo would take back |
| *Tuning*, *Scale* | Open a list. A choice is heard at the next touch, and the list stays open for another |
| *Root*, *Octave*, *First*, *Count*, *A4* | One step down or up |
| The last lines | The arrangement, and the layout's own problems |
| The bar below it | Moves the panel, in both modes |

Press it with the trigger on the ray, with a fingertip, or with a click of the
mouse. The lower button of
either controller brings it. In *Edit* the harp and the keyboard are reshaped
as in scene 2, and the page follows.

**The panel takes a press only while Unity has the focus** (Design §3): click
in the Game view first. When the scene plays by itself behind another window,
its sign says so and it leaves out the presses.

**Needs** Virtual Instrument's sound mappings and touch mapping, as scene 2 does.

**Last checked** on 2026-12-24, on the Mac, in the Editor:
`Sonosthesia.XRInteraction.SceneTests` plays the scene by its own script, with
the Editor in front. The harp is played, given raga Todi, bent and played
again; the keyboard is given just intonation and a root two semitones up and
played. The pitch of every note is the one the layout then has. Everything is
undone by presses on the panel, and both instruments are exactly as they were.
It also works the panel with a mouse and the keys of the sign; finds all three in view when
the simulator starts; and finds that at rest, with the harp's page open, the
scene allocates nothing. Once, by an explicit test, it went round behind the
Finder. The captures were looked at. A person has not tried it yet, and nor has
a headset.

## 4. Scenes of other sections that bear on this one

| Scene | What it shows |
| --- | --- |
| `6 Hands` ([Control Channels](../ControlChannels/Demos.md) §7.6) | Two scripted hands as touch actors over three pads. It can be played with a headset, with XR started by hand; nobody has done so yet |
| `4 Dome And Grid` ([Virtual Instrument](../VirtualInstrument/Demos.md) §9) | A layout changed by a script while it is played, the way a handle will change it |
| `1 Hub Directory` and the others of Link Phase 3 ([Link](../Link/Demos.md)) | The hub, its peers and its routes on a UI Toolkit panel in the world. It can be read and not touched |
