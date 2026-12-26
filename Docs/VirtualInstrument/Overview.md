# Virtual Instrument

Virtual Instrument brings fine, expressive control to the sound
synthesis engine from touches and collisions: how one thing meets
another decides how a note begins, lives and ends. It is aimed at VR,
with hands and controllers, and starts without a headset.

The section was started on 2026-12-19 from the owner's brief
([Done/Ideas.md](Done/Ideas.md)) and the owner's answers of that day.
Its first phase, Contacts to Notes, was built and finished the same
day ([plan and log](Done/Phase1-ContactsToNotes.md)): the package, the
gesture channel, the mapping and its Inspector, the takes that measure
them, four patches made for gestures and four scenes. The owner passed
its two listening checkpoints; its defaults are unconfirmed.
Its second phase, [Pitched Layouts](Done/Phase2-PitchedLayouts.md),
written the same day, was built and finished on 2026-12-20: tools in
the Editor that make and arrange many objects playing one instrument,
each with a pitch of its own, with a library of tunings and scales,
presets and four scenes. The owner passed its first checkpoint;
its second, and its defaults, are the owner's to check. Its third,
[Shaping Layouts](Done/Phase3-ShapingLayouts.md), written on 2026-12-23,
was finished on 2026-12-26: a layout now follows every change of its
properties, its objects are sized and shaped with handles, their faces
do not flicker, and they can be laid out along a Bézier curve or fitted
between two, the layout's own or splines drawn with Unity's tool. The
owner passed both its checkpoints. Its fourth, [Sound As Channels](Done/Phase4-SoundAsChannels.md),
was written on 2026-12-25 and finished on 2026-12-26: every synthesizer of the
sound engine can be played, and its shared sound moved, from control channels,
with one mapping for all of them. The owner passed both its checkpoints and
confirmed its defaults. No
phase is in progress.
Phase 1 is built on two phases of other sections finished
the same day:
[Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md)
(a note with envelopes of its own) and
[Control Channels Phase 6](../ControlChannels/Done/Phase6-ContactDetail.md)
(a contact described in detail).

| Document | Read it for |
| --- | --- |
| Overview (this page) | What the section is for, its ideas, and where it is going |
| [Design](Design.md) | The architecture, the vocabulary of a gesture, what was measured, the reasons for the decisions |
| [Demos](Demos.md) | The demo scenes: four of Phase 1, four of Phase 2, three of Phase 3, four of Phase 4 |
| [Backlog](Backlog.md) | The next phase, candidate work after it, and what the owner has still to check and confirm |
| [Tutorials](Tutorials/) | Doing it yourself from an empty scene: [play a synth from a channel](Tutorials/PlayASynthFromAChannel.md) |
| [Done](Done/) | The owner's brief and the plans and logs of phases 1 to 4. A log, not a description of the current state |

Neighbouring sections:
[Sound](../Sound/Overview.md) owns synthesis: the instruments, their
voices and patches. [Control Channels](../ControlChannels/Overview.md)
owns streams with an identity and the sources that measure touches and
collisions. This section sits on both and owns what lies between: what
a contact means for a note. [MIDI](../MIDI/Overview.md) is one more
source of notes, later. [Control Signals](../ControlSignals/Overview.md)
has no part in the first phase.
[XR Interaction](../XRInteraction/Overview.md) owns gestures and
constraints; hands and controllers reach this section as touch actors
of Control Channels.

## 1. Purpose

An instrument that answers to how it is touched.

A keyboard tells a synthesizer two things about the start of a note:
which key, and how fast. Many synthesizers let that speed change the
envelopes, and offer aftertouch while the key is held. A hand in VR,
or one object meeting another, says far more: whether it came straight
down or grazed, whether it was a nail or a palm, how heavy it was, how
it moved and turned while it stayed, and how it left. The section's
aim is that all of this is heard.

The sound engine can already be shaped beyond MIDI: every voice has an
identity, values are floats, events land on their sample, and a script
can move each voice every frame. Control Channels already carries a
touch or a collision as a stream with an identity. What is missing is
between them, and at both ends: a contact described in enough detail,
a note that can have envelopes of its own, and a place where the first
is turned into the second.

## 2. What the section explores

### 2.1 Two channels: what happened, and what it means

The path from a contact to a sound has a step in the middle.

- The **contact** channel says what was measured, in the units of
  physics: an angle, speeds, a mass, a momentum, how sharp and hard
  the bodies are, a depth, a slide, a turn. It is a `collision` or a
  `touch` channel of Control Channels.
- The **gesture** channel says what that means for a note, in terms a
  musician would use, each from 0 to 1 or −1 to 1: how much energy
  went in, how hard and how bright the onset was, how much pressure,
  motion and twist there is while the note is held, how much it is
  damped, how it was let go.

One mapping turns contacts into gestures, and it is the same for every
patch. A second mapping turns a gesture into the values of a voice: one that
fits every instrument, or one made for a patch that reaches its details. So a new patch needs no new mapping, a new way of touching
needs no new patch, and what a strike "means" can be changed in one
place.

### 2.2 The four qualities of a contact

The owner's brief names them:

- **Incidence**: grazing or perpendicular.
- **Sharpness**: a nail or a palm. Authored on each object.
- **Momentum**: mass and velocity.
- **Aftertouch**: relative movement and twist while the contact lasts.

To these the design adds how the bodies part, which shapes the
release.

### 2.3 A note with a shape of its own

The gesture shapes the dynamic character of a note: above all the
length and the curve of its attack and its release, on every envelope
of the patch (the amplitude, and those that move the filter and the
wavetable), and continuous modulation while it is held. This is why
the sound engine is changed first: today an envelope belongs to the
patch, and two notes of one patch rise and fall the same way.

### 2.4 Both ways of touching

Unity offers two: physics collisions between bodies that bounce and
rest, and overlap between a volume and something moved through it by
a script or a hand. Each can strike and each can hold. The section
uses both from the first phase, since a thrown ball is the first kind
and a fingertip the second.

### 2.5 Repeatable before wearable

The first scenes are scaled primitives meeting each other, moved by
physics and by scripts. A contact that can be repeated exactly can be
measured: the same strike, only sharper, must give a shorter attack,
and a test can say so. The headset comes once the mappings are worth
wearing one for.

### 2.6 Beyond touch

Voice through a microphone and facial expressions are sources of
gestures too: the same gesture channel, fed by something else. They
are a direction and have no design yet.

## 3. How the parts fit

```mermaid
flowchart LR
    subgraph CC["Control Channels (Phase 6)"]
        COL[Collision source] --> K[contact channels:<br/>collision, touch]
        TCH[Touch source] --> K
        PRO[Contact profile:<br/>sharpness, hardness, mass] -.-> COL & TCH
    end
    subgraph VI["Virtual Instrument"]
        K --> MAP[Gesture map<br/>with a mapping asset]
        PIT[Pitch of the object hit] -.-> MAP
        MAP --> G[gesture channel]
        G --> SM[Sound map<br/>with a mapping asset]
        SM --> V[voice channel]
        V --> VP[Voice player]
    end
    subgraph SND["Sound"]
        VP -- "note with its shape,<br/>per-voice streams,<br/>release with its shape" --> SYN[any instrument]
    end
```

That is the one way from a contact to a sound. Its second half knows neither
contacts nor any instrument by name, so anything that writes a channel can play
every synthesizer of the sound engine, and move the sound that all voices share:

```mermaid
flowchart LR
    G[gesture, MIDI note<br/>or any channel] --> M1[Sound mapping] --> V[voice channel:<br/>one stream, one voice]
    G --> M2[Sound mapping] --> S[shared channel:<br/>all streams pull together]
    V --> I[any instrument]
    S --> I
    S --> E[an effect chain or a room]
```

A voice and all voices together are moved by the same few words
(brightness, grit, motion, air, body, ring; space for the room). What is
pulled returns to the patch's own sound when it is let go. Phase 1 had a way of its
own from a gesture to the wavetable instrument; the owner had it removed on
2026-12-26, so that there is one way to learn and to write.

## 4. Where it stands

| Phase | Builds | State |
| --- | --- | --- |
| [1: Contacts to notes](Done/Phase1-ContactsToNotes.md) | The package `com.sonosthesia.instrument`: the gesture channel, the mapping from contacts, a response per patch, the consumer that plays the wavetable instrument, four scenes of primitives moved by physics and scripts in the Editor | **Finished** on 2026-12-19, its defaults unconfirmed. The owner passed both checkpoints, and after playing with the scenes judged the phase "a good first step, not quite ready for VR hand": before a hand, the touch channel must describe the hand's pose: spread, tension, grasp ([Backlog](Backlog.md) §4) |
| [2: Pitched layouts](Done/Phase2-PitchedLayouts.md) | Tools in the Editor that make and arrange many objects playing one instrument, each with a pitch: a pitch written as a note number, a note name, a frequency, a ratio or a degree of a scale; tunings and scales of several traditions as data; arrangements as a keyboard, a harp, a grid, a ring, a spiral, a dome or by hand; an Inspector, Scene view tools and a window; built so that a layout can later be edited in VR | **Finished** on 2026-12-20, at the owner's request, its defaults unconfirmed. Built on [Control Channels Phase 7](../ControlChannels/Done/Phase7-PitchedContacts.md) (the pitch component and the pitched schemas, finished 2026-12-20). The owner passed its first checkpoint ("all ok"); the second (a harp and a drum kit made by hand from the window) and the judgement of the phase are in [Backlog](Backlog.md) §1 |
| [3: Shaping layouts](Done/Phase3-ShapingLayouts.md) | A layout that follows every change of its properties, in Edit Mode and Play Mode; handles for the size and shape of its objects; no z-fighting; objects along a Bézier curve, or fitted between two, the layout's own or Unity's splines | **Finished** on 2026-12-26, its defaults unconfirmed. The owner passed both checkpoints; the judgement of the phase is in [Backlog](Backlog.md) §1 |
| [4: Sound as channels](Done/Phase4-SoundAsChannels.md) | Two control channels for every synthesizer: one whose streams are its voices, one whose streams pull together on what all voices share, around a rest value they return to. A common vocabulary of seven words (brightness, grit, motion, air, body, ring, space), so that one mapping plays every instrument | **Finished** on 2026-12-26, its defaults confirmed. It has its half in the sound engine, a bridge package, four scenes, Inspectors and a [tutorial](Tutorials/PlayASynthFromAChannel.md). The owner passed both checkpoints, the words and the scenes, and judged it a good basis for the mappings between synths and touches and collisions, to be used in VR next. The scenes of the earlier phases were moved to it the same day, and the older way was removed |
| Hands and controllers in VR | The same contacts under hands and controllers on a headset: a fingertip as a nail, a palm as a palm | No plan and no number. The owner chose it as the second phase on 2026-12-19, on a PC VR headset run from a Windows machine, and postponed it the same day for Pitched Layouts |
| Later | More gestures and instruments (bowing and rubbing, continuous surfaces, the subtractive synth and the scraped resonator); voice from a microphone; facial expressions; Control Signals for what lasts a scene's whole life | No plan. The order is the planner's and not confirmed |

## 5. Vision and direction

- **An instrument in the hand.** In VR, a note that is as different
  under a fingertip and under a palm as a real bar is, with nothing
  between the hand and the sound that has to be thought about.
- **More degrees of freedom than MIDI has.** A gesture has ten values
  where a MIDI note has two at its start and one or three while held.
  The section does not start from MIDI's vocabulary; a MIDI or MPE
  note may later be mapped into the gesture channel like any other
  source.
- **One vocabulary for many sources.** Touch first; then voice and
  face, which are also gestures with an energy, a brightness and a
  pressure.
- **Every instrument of the sound engine.** The wavetable instrument
  first. The subtractive synth got envelopes per note in Sound
  Phase 6 and can follow; the scraped resonator has no notes, and a
  strike and a contact map onto it directly.
- **Mappings that can be judged.** By machine where a relation can be
  measured, and by the owner's ear at checkpoints, where it cannot.
- **Instruments that are built, not coded.** Many objects that share
  an instrument, each with its pitch, made and arranged with tools:
  in the Editor first, and later by hand in VR. A pitch in any
  tradition's terms, not only the twelve notes of a keyboard.

## 6. Scope

In scope: the gesture vocabulary; the mapping from contacts to
gestures; the mapping from gestures to a synthesizer; the players that
play the sound engine's instruments from channels; sources of
gestures other than touch (voice, face) when their time comes;
layouts of pitched objects, the tunings and scales that give them
their pitches, and the tools that author them; the demo scenes.

Out of scope: synthesis and patches' own parameters (Sound); the
channel itself, its sources and the measurement of a contact (Control
Channels); gesture recognition, grab constraints and haptics (XR
Interaction); visuals that react to the sound (Control Signals and
Reactive Geometry, through their own bridges).

## 7. Rules the owner has set

Decided on 2026-12-19 ([Design](Design.md) §11 has the reasons):

- The section is named Virtual Instrument; its packages are
  `com.sonosthesia.instrument` and `com.sonosthesia.instrument.*`.
- It lives in assemblies of its own, which depend on the sound and
  the channels packages. Neither of those depends on it.
- What the sound engine lacks is built in the sound engine, in a phase
  of Sound; what the channels lack is built in the channels packages,
  in a phase of Control Channels. Both come before this section's
  first phase.
- A contact is a `collision` or a `touch` stream; a note is a stream
  of a gesture channel, in gesture terms.
- Sharpness and hardness are authored on each object.
- The mapping from a contact to a gesture is an operation of this
  section with a mapping asset.
- The first phase plays the wavetable instrument only, in the Editor,
  from primitives moved by physics and scripts, using both collisions
  and overlap, with pitch from the object that is hit, and with no
  part for Control Signals.
- Each plan names checkpoints where the agent stops and the owner
  listens.

Decided on 2026-12-19 for Phase 2
([its plan](Done/Phase2-PitchedLayouts.md) §2.1):

- Pitched Layouts is Phase 2. Hands in VR is postponed.
- The objects of a layout write the pitched contact schemas of
  Control Channels. What a contact means for the music is decided
  downstream.
- The pitch component and the pitched schemas are Control Channels',
  built in a phase of that section first.
- Pitch theory is in an assembly with no dependencies, inside this
  package. The layout is in an assembly that does not refer to the
  sound engine.
- Layouts are authored in the Editor for now, and built so that they
  can be edited in VR.

Decided on 2026-12-23 and 24 for Phase 3
([its plan](Done/Phase3-ShapingLayouts.md) §2.1, §5.10):

- A layout updates by itself when its properties change, in Edit Mode as
  well.
- Its objects are sized and shaped with handles in the Scene view, and
  never flicker against each other.
- Objects can be laid out along a Bézier curve, or scaled to fit between
  two. The curves can be drawn with Unity's own spline tool; the layout's
  own curves are kept.
