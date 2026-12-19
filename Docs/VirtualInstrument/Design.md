# Virtual Instrument - Design

The architecture proposed for the section. **All of it is Not built.**
It is what [Phase 1](Phase1-ContactsToNotes.md) builds, on top of what
[Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md) built
(finished on 2026-12-19; its hand-over note for this section is its
§9.4) and what
[Control Channels Phase 6](../ControlChannels/Done/Phase6-ContactDetail.md)
is to build (not started). Each milestone that builds a part brings its chapter up
to date and removes its mark.

Written on 2026-12-19 from the owner's brief
([Done/Ideas.md](Done/Ideas.md)), the owner's answers of that day
(§11.1) and a reading of the sound and channels packages as they stood
(§11.2).

## Contents

1. [Purpose and principles](#1-purpose-and-principles)
2. [Packages and dependencies](#2-packages-and-dependencies)
3. [From a contact to a sound](#3-from-a-contact-to-a-sound)
4. [The contact channels](#4-the-contact-channels)
5. [The gesture schema](#5-the-gesture-schema)
6. [The mapping](#6-the-mapping)
7. [The response of a patch](#7-the-response-of-a-patch)
8. [The voice consumer](#8-the-voice-consumer)
9. [Time](#9-time)
10. [Testing and measuring](#10-testing-and-measuring)
11. [Decisions and their reasons](#11-decisions-and-their-reasons)
12. [Risks and open questions](#12-risks-and-open-questions)

## 1. Purpose and principles

The section turns the way two things meet into the character of a
note ([Overview](Overview.md) §1). Its principles:

1. **Measure in one place, mean in another.** A source reports
   physics. A mapping decides what it means. A patch decides what it
   does with the meaning. No step reaches past its neighbour.
2. **A gesture is not a synthesizer parameter.** The gesture channel
   speaks of energy, hardness and pressure, never of an attack time
   or a cutoff, so that it outlives any one instrument.
3. **A note has a shape of its own.** Two notes of one patch may rise
   and fall differently, on every envelope.
4. **Repeatable first.** Every mapping is exercised by contacts that
   can be made again exactly, and a relation that can be measured is
   tested.
5. **The ear decides.** Measurements say that a harder strike has a
   shorter attack. Only the owner can say that it sounds like a nail.
   The plans stop for that.
6. **Flat data, no allocation in steady state, names resolved at
   setup, problems reported**: the discipline of Control Channels and
   of the sound engine, kept.

## 2. Packages and dependencies

**Not built.**

One package in Phase 1, `com.sonosthesia.instrument`, with a runtime
assembly, an Editor assembly and tests. It depends on the channels
core and on the sound engine. Nothing depends on it.

```mermaid
flowchart TB
    I[com.sonosthesia.instrument]
    C[com.sonosthesia.channels]
    CI[com.sonosthesia.channels.interaction]
    S[com.sonosthesia.sound]
    I --> C
    I --> S
    CI --> C
    SC[Scenes of the section] --> I
    SC --> CI
```

The interaction package holds the collision and touch sources and the
contact profile. The instrument package reads their channels by name
and needs only their schemas, which are in the core. The scenes use
both.

| Folder | Holds |
| --- | --- |
| `Unity/Packages/com.sonosthesia.instrument` | The package |
| `Unity/Assets/Scenes/VirtualInstrument` | The scenes, one subfolder per phase, with their mappings, responses, patches, materials and prefabs |
| `Unity/Assets/Editor/VirtualInstrument` | The scene builders |
| `Unity/Assets/Tests/VirtualInstrument` | The scene tests |

This is a dependency between areas. The owner decided it on
2026-12-19 (§11.1); Control Channels had recorded it as a decision to
take ("What a synthesizer voice consumer depends on").

## 3. From a contact to a sound

**Not built.**

```mermaid
sequenceDiagram
    participant Ph as Physics step
    participant Src as Collision or touch source
    participant Hub as Channel hub
    participant Map as Gesture map
    participant GV as Gesture voices
    participant Syn as Wavetable instrument

    Ph->>Src: two bodies meet
    Src->>Hub: begin a contact stream, with the step's time<br/>and the fixed fields (incidence, momentum, profiles)
    Hub->>Map: the stream began
    Map->>Hub: begin a gesture stream, same time<br/>(pitch, energy, hardness, brightness)
    Hub->>GV: the gesture began
    GV->>Syn: note with its shape, at that sample frame
    loop while the contact lasts
        Src->>Hub: force or depth, slide, twist
        Map->>Hub: pressure, motion, twist, damping, position
        GV->>Syn: per-voice values, streamed
    end
    Ph->>Src: the bodies part
    Src->>Hub: end, with the parting speed
    Map->>Hub: end, with lift
    GV->>Syn: release factors, then note off
```

A contact stream is one gesture stream is one note. The gesture stream
remembers the contact it came from, as every derived stream of Control
Channels does.

## 4. The contact channels

**Not built** (Control Channels Phase 6).

The section reads two kinds of channel and writes neither:

- **`collision`**, from bodies that meet in the physics simulation.
  They bounce, roll and rest. The stream lasts while they touch.
- **`touch`**, from an actor that overlaps a volume. Nothing bounces:
  the actor goes where a script or a hand puts it, and how far in it
  is stands for how hard it presses.

Each can strike and each can hold. What the mapping uses, and where
it comes from:

| Quality | `collision` | `touch` |
| --- | --- | --- |
| Incidence | `incidence` | `incidence` |
| Momentum | `momentum`, `mass`, `approachSpeed` | The same, from the actor |
| Sharpness and hardness | The four profile fields | The four profile fields |
| How hard it is held | `force` | `depth` |
| Movement along the surface | `slideSpeed`, `slide`, `grazeSpeed` | `slideSpeed`, `slide`, `grazeSpeed` |
| Turn | `twist`, `twistRate` | `twist`, `twistRate`, `rotation` |
| Where | `point` | `position` |
| How it leaves | `partSpeed` | `partSpeed` |

The fields, their units and their ranges are specified in
[Control Channels Phase 6](../ControlChannels/Done/Phase6-ContactDetail.md)
§5.2 and §5.3, and will be in that section's design when built.
Sharpness and hardness are authored on each object, in a contact
profile of the interaction package; a source writes both bodies'
values into the stream, so the mapping reads everything from one
stream.

## 5. The gesture schema

**Not built.**

A schema named `gesture`, registered by this section's package. Ten
fields, chosen by the owner on 2026-12-19.

| Field | Mode | Range | Meaning |
| --- | --- | --- | --- |
| `pitch` | Fixed | A note number, fractions allowed | From the object that is hit |
| `energy` | Fixed | 0..1 | How much went in |
| `hardness` | Fixed | 0..1 | How abrupt the onset: sharp and perpendicular is hard |
| `brightness` | Fixed | 0..1 | How much edge the onset has |
| `pressure` | Changing | 0..1 | How hard the bodies are held together |
| `motion` | Changing | 0..1 | How fast one slides along the other |
| `twist` | Changing | −1..1 | Their relative turn about the normal |
| `damping` | Changing | 0..1 | How much the striker mutes the note: a blunt, heavy body that stays |
| `position` | Changing | Two values, −1..1 | Where on the object, from its centre |
| `lift` | Final | 0..1 | How fast the bodies part |

The fixed fields are known when the note begins and never change: they
shape the attack. The changing fields are the aftertouch. The final
field is set as the stream ends: it shapes the release.

Every field has a neutral value (0.5 for the fixed ones, 0 for the
rest) at which a patch sounds as it does from a keyboard at a medium
velocity.

## 6. The mapping

**Not built.**

**Gesture Map** is an operation of this section: it follows a contact
channel and writes a gesture channel, one stream for each. It is
needed because the *Map* operation of Control Channels takes one input
for each output, and a gesture field is a combination: energy is
momentum weighed by incidence.

A **gesture mapping** is an asset. For each gesture field it holds a
few terms and how they combine:

- a **term** is one input field (or one component of a vector), the
  range of it that matters, and a curve from that range to 0..1;
- the terms of a field are **combined** by product, by sum or by the
  largest, and the result is clamped to the field's range.

The asset is edited in the Inspector while a scene plays, swapped per
scene, and tested by feeding it contacts whose answer is known.

The default mappings, as tendencies. The numbers are set at the first
checkpoint.

| Gesture field | From a collision | From a touch |
| --- | --- | --- |
| `pitch` | The pitch of the object hit (below) | The same |
| `energy` | `momentum`, on a logarithmic curve | The same |
| `hardness` | Both bodies' hardness, the actor's sharpness and `incidence`, multiplied | The same |
| `brightness` | The actor's sharpness, raised by `grazeSpeed` | The same |
| `pressure` | `force` | `depth` |
| `motion` | `slideSpeed` | `slideSpeed` |
| `twist` | `twist`, a quarter turn to full scale | The same |
| `damping` | The actor's bluntness and softness, times `pressure` | The same |
| `position` | `point`, across the object's two longest axes | `position` |
| `lift` | `partSpeed` | `partSpeed` |

**Pitch.** In Phase 1 a note's pitch is that of the object that is
hit: a component on the object carries a note number, and the gesture
map finds it from the stream's `source` when the stream begins.
Position on an object does not change the pitch.

Two gesture maps, one on a `collision` channel and one on a `touch`
channel, may write the same gesture channel, so that a scene's
consumer does not know which way a note was touched.

## 7. The response of a patch

**Not built.**

A **gesture response** is an asset that names a patch of the sound
engine and says what each gesture field does to it. A row has a
gesture field, a destination of the instrument, a range and a curve.
The destinations are those of the wavetable instrument, with the
stage factors that
[Sound Phase 6](../Sound/Done/Phase6-PerNoteShapeAndDirectControl.md) added:
for each of the four envelopes, the attack, decay and release time,
the bend of the attack and release curves, and the peak level.

When a row acts depends on its field's mode: a fixed field's rows are
applied with the note-on, a changing field's rows are streamed while
the note lasts, and the final field's rows are applied just before the
note-off.

The default response, as tendencies. Each patch has its own numbers,
set at the checkpoints.

| Gesture field | Shapes |
| --- | --- |
| `energy` | The note's velocity and level; the peak of the filter and position envelopes; a longer decay |
| `hardness` | A shorter attack and a sharper attack curve, on the amplitude envelope and on those that move the filter and the wavetable |
| `brightness` | The cutoff, the wavetable position and the noise at the onset |
| `pressure` | The level and the cutoff while the note is held |
| `motion` | Movement of the wavetable position and the warp; noise |
| `twist` | A bend of the pitch, or of a warp |
| `damping` | A shorter decay and release; a lower level |
| `position` | The pan, and one timbre destination |
| `lift` | The release time and the release curve |

The response belongs to this section, not to the patch: the sound
engine does not know what a gesture is, and its patch format does not
change.

## 8. The voice consumer

**Not built.**

**Gesture Voices** is a listener on a gesture channel that plays one
note instrument of the sound engine. In Phase 1 that is the wavetable
instrument.

```mermaid
stateDiagram-v2
    [*] --> Sounding: stream begins<br/>note on at its sample frame, with its shape
    Sounding --> Sounding: each frame<br/>changing fields streamed as per-voice values
    Sounding --> Releasing: stream ends (Released, TimedOut, Gated)<br/>release factors from lift, then note off
    Sounding --> Cut: stream ends (Stolen, Killed, SourceLost, Reset)<br/>note off, shortest release
    Sounding --> Forgotten: the synth stole the voice
    Releasing --> [*]: the strand's tail is over
    Cut --> [*]
    Forgotten --> [*]
```

- **A strand is a voice.** The consumer keeps, for each live stream,
  the identifier of the voice the note-on returned.
- **The begin.** The stream's time within the frame becomes a sample
  frame. The note-on's velocity is `energy`, so that a patch's own
  routes from velocity still act. The rows of the fixed fields are
  sent with the note, and are in force from its first sample.
- **While it lasts.** The rows of the changing fields are sent every
  frame as per-voice values.
- **The end.** `lift` is read, its rows are sent, and the note-off
  follows in the same frame. A stream that was stolen, killed or lost
  is cut with the shortest release.
- **Limits agree.** The wavetable instrument plays eight notes. The
  gesture channel is declared with at most eight streams and steals
  the oldest, so the channel and the synth give up the same note. If
  the synth steals a voice all the same, the consumer learns it from
  the synth's published voice events and forgets the stream's voice.
- **The tail.** A strand stays addressable after its end for the
  channel's tail, which is set to the longest release the response can
  give, so that whatever else follows the stream (a light, later) can
  fade with the sound.

## 9. Time

**Not built.**

A contact happens in a physics step. Control Channels keeps the time
of a begin and an end within the frame, and the sound engine places an
event on a sample frame, so a strike can be heard at the sample of its
physics step, as the sound section's environments already do without
channels.

Two things stand between the two and are measured before anything is
built on them (Phase 1, spike S1):

- the channel hub applies what the sources wrote once per frame, late
  in the frame, and the sound generator sends its events at a point of
  the frame after which an event waits for the next frame;
- a stream of per-voice values is heard one interval late unless it is
  sent in the predicted form that Sound Phase 6 added (no delay, at
  the cost of an overshoot on a sudden change: Sound
  [Design](../Sound/Design.md) §10.25).

What is to be known: the delay from a physics step to the note's first
sample, its spread, and whether two strikes in one physics step keep
their order.

## 10. Testing and measuring

**Not built.**

- **Takes.** A contact channel can be recorded to a file and played
  again as a source: a take. Takes make a mapping testable (the same
  contacts through two mappings) and are what the scene that compares
  mappings plays.
- **Mappings** are tested by contacts whose answer is known: a
  perpendicular strike is harder than a grazing one of the same
  momentum; twice the momentum is more energy.
- **The whole path** is tested offline: a take, through the mapping
  and the consumer, into an offline render of the instrument, whose
  notes are measured with the sound section's descriptors. The
  relations asserted are monotonic: more `hardness`, a shorter rise;
  more `energy`, a higher level; more `brightness`, a higher centroid;
  a slower `lift`, a different fall. No test asserts that a note
  sounds good.
- **Scenes** are built by code and opened by tests, with sources that
  are a function of the time, as in the other sections.
- **Checkpoints.** The plan names the moments where the agent stops
  and the owner listens.

## 11. Decisions and their reasons

### 11.1 Taken by the owner on 2026-12-19

| Question | Decision | Reason, or what it replaced |
| --- | --- | --- |
| The name | Virtual Instrument, with packages `com.sonosthesia.instrument*` | The brief's folder was `Docs/VirtualIntrument`. The longer `com.sonosthesia.virtualinstrument` was offered, to avoid any confusion with the sound engine's "instruments", and not taken |
| What moves the primitives in Phase 1 | Physics and scripts, in the Editor only | Every contact can be repeated, so every mapping can be measured. Hands and controllers are Phase 2 |
| Pitch in Phase 1 | From the object that is hit | It keeps every contact measurement free for dynamics |
| The kinds of contact | Strike and hold, using both the collision and the overlap (touch) interfaces | The brief asks for aftertouch as well as attack |
| How notes get their own envelopes | The sound engine is changed, in a Sound phase written as a prerequisite | Streaming a level from outside cannot shape an attack shorter than a frame or two, which is where a nail and a palm differ; a voice of the section's own would not play the wavetable patches |
| How wide that Sound phase is | Both note instruments, absolute per-voice values, and streams without their interval of delay | So that this section starts on a finished control surface |
| The envelope model | Stage factors on every envelope | Morphing between two drawn envelopes was offered and is in the Sound backlog |
| Where the contact description is built | In the channels packages, in a Control Channels phase of its own (Phase 6) | The brief says to extend and improve the existing representations. A new source in this section was offered and not taken |
| The vocabulary of the note channel | Gesture terms, ten fields | Envelope terms would tie every mapping to one envelope model; starting from the MIDI `note` schema would start from MIDI's vocabulary |
| Where sharpness comes from | Authored per object | Geometry of the primitive and the measured contact patch were offered; both are in the backlog |
| Where the authored values live | In `com.sonosthesia.channels.interaction`, written into the stream | The mapping stays a function of one stream, and a take holds everything |
| How the mapping is expressed | An operation of this section with a mapping asset | Extending *Map* in the channels core, and a class per mapping, were offered |
| The scenes of Phase 1 | Four: a strike bench, hold and twist, bars and strikers, a comparison of mappings | |
| Which instruments Phase 1 plays | The wavetable instrument only | As the brief says |
| Control Signals in Phase 1 | No part | Contacts and gestures are streams. Signals are for what lasts a scene's whole life, later |
| The owner's checks | The agent stops at named checkpoints | Nothing in Sound or Control Channels has been listened to yet, and this section's aim is perceptual |
| What follows Phase 1 | Hands and controllers in VR, on a PC VR headset run from a Windows machine | The development machine is a Mac, which cannot drive such a headset |

### 11.2 What the reading of 2026-12-19 showed

Read in the code and the documents of the two sections, before any
decision was put to the owner:

- **Envelopes are per patch.** The wavetable instrument's note-on
  takes a pitch and a velocity. A change of an envelope parameter
  makes every sounding voice read its envelopes again. No envelope
  time or curve is a destination of a route or of a per-voice offset.
  Velocity scales the amplitude and is a route source.
- **Per-voice offsets exist** on all 38 destinations of the wavetable
  instrument, and an offset sent at the note-on's frame is in force
  from the first sample. Absolute per-voice values were not built.
- **A stream is heard one interval late** by design, and inputs must
  send from `Update`.
- **The contact schemas are thin**: no incidence, no split of the
  velocity along and across the normal, no mass or momentum, no
  sharpness, no depth, one contact point, and a twist about one axis
  in the touch schema only.
- **The *Map* operation takes one input per output**, with a range, a
  curve, a step or a gradient, and no arithmetic between fields.
- **No component joins a channel to the sound engine.** Control
  Channels lists "the synthesizer's voices as a consumer" as its first
  item after its phases, in a package that depends on channels and the
  sound engine.
- **Operations can be written outside the channels package**: the
  base classes are public. Whether everything a follower needs is
  public is spike S2 of Phase 1.

## 12. Risks and open questions

| Risk or question | Where it is answered |
| --- | --- |
| The hub's step and the generator's send point may put a frame between a strike and its sound | Phase 1, spike S1 (§9) |
| The three stages may not be what is heard as attack, decay and release on every patch | Sound Phase 6, spike S1: answered. Every measurable release follows its factor; 10 of the 13 attacks over 20 ms do (Sound [Design](../Sound/Design.md) §10.25) |
| Physics may not say how two bodies part | Control Channels Phase 6, spike S1 |
| A body at rest may begin many notes | Control Channels Phase 6, M4 |
| Which way `lift` should act: a striker that leaves fast lets a bar ring, yet a key let go fast stops a note | The second checkpoint of Phase 1; it may differ per patch |
| One object touched through both interfaces would make two notes | Phase 1 gives each object one kind. One note across both is in the [Backlog](Backlog.md) |
| Ten fields may be too many to tune by ear | The checkpoints of Phase 1. A field no patch uses is reported |
| Sound and Control Channels were built and measured on Windows; the machine is now a Mac | M0 of each of the three phases |
