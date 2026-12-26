# Virtual Instrument - Phase 4: Sound As Channels

The plan of the fourth phase of Virtual Instrument. Today a gesture
reaches one synthesizer, through rows written for one patch. This phase
gives every synthesizer two control channels: one whose streams are its
voices, and one whose streams pull together on what all voices share.
Both speak a small common vocabulary, so that one mapping plays every
instrument, and a touch, a MIDI note or a sequencer plays them alike.

**Status: written on 2026-12-25 at the owner's request, and not
started.** The defaults of §2.2 are the planner's and unconfirmed.

**It touches Sound.** Stages B and C change the sound engine's hosts,
its macros and its factory patches. The owner's rule of 2026-12-19 is
that what the engine lacks is built in a phase of Sound. They are kept
in this plan because nothing else asks for them and each is judged by
what the later stages do with it (D1). If the owner prefers, they move
as they stand into a phase of Sound that comes first.

**Sound Phase 9 is not taken into account**, as the owner asked. It was
in progress in the same working tree when this was written, edited some
of the same files, and finished on 2026-12-26:
§4 says what that means for the start.

This document is written for the agent, or agents, who will do the
implementation. Read these first:

- [Design.md](Design.md) §3 to §10: the path from a contact to a sound.
- Sound [Design](../Sound/Design.md) §2.9 (parameters and patches, and
  the checks of the factory patches), §2.11, §2.13, §2.14, §2.17, §2.19
  and §2.20.
- Control Channels [Design](../ControlChannels/Design.md) §4, §5, §8,
  §9 and §11.
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).

## Contents

1. [What phase 4 delivers](#1-what-phase-4-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Environment and starting point](#4-environment-and-starting-point)
5. [Design fixed for this phase](#5-design-fixed-for-this-phase)
6. [Milestones](#6-milestones)
7. [Checks only the owner can make](#7-checks-only-the-owner-can-make)
8. [Risks, and what to cut first](#8-risks-and-what-to-cut-first)
9. [Working method and hand-over](#9-working-method-and-hand-over)
10. [Implementation log](#10-implementation-log)

## 1. What phase 4 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | The baseline and the spikes | M0, M1 |
| B | In Sound: a rest value under every shared parameter, signed macros, macros per voice | M2 to M4 |
| C | In Sound: the common words, in the factory patches and for the synths without macros. **Checkpoint 4a** | M5, M6 |
| D | The bridge: the two schemas, their players for every instrument and for the effects, and the mapping that feeds them | M7 to M9 |
| E | Four scenes. **Checkpoint 4b** | M10, M11 |
| F | The Inspector's help, a tutorial, the measurements, the close | M12 to M14 |

**Done when:**

1. One mapping asset, unchanged, plays the subtractive synth, the
   wavetable instrument, the semi-modular instrument and, as far as it
   has the fields, the scraped resonator (M9, M10).
2. Several streams move one shared parameter together. Equal and
   opposite pulls leave it at its rest value (M8).
3. With no stream left, every shared parameter is back at its rest
   value exactly. A patch saved in the middle of a gesture holds the
   rest values, not the gesture's (M2, M8).
4. Two voices sounding at once hold different values of the same word
   (M4, M7).
5. Every wavetable and semi-modular factory patch names its macros with
   the common words wherever one fits, and a test checks that each word
   does what it says (M6).
6. A word or a field that an instrument or a patch does not have is
   reported by name, and the rest still plays (M7, M8).
7. With no contribution and no voice macro, every golden render is bit
   for bit what it was (M2 to M4).
8. The scenes of phases 1 to 3, and those of other sections that use
   `GestureVoices`, still pass their tests (M9, M14).
9. The owner has listened at both checkpoints, and what the owner said
   is acted on or in the backlog.

**Not in phase 4**, and not to be started: the graph instrument of
Sound Phase 9; the hand's pose, hand modes and hands in VR; changes to
Link's packages, hub or specifications; morphing between macro
snapshots (Sound backlog, C3); a panel for the channels; removing
`GestureVoices` and `GestureResponse`.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-25

From the request for this phase and the discussion before the plan:

| Question | Decision |
| --- | --- |
| Two channels | Each synthesizer has a channel that creates, controls and ends individual voices, and a channel whose streams act together on what all voices share: reverb, compressor, equaliser and the like |
| Common ground | As much as possible between synths, with fields that apply to all where possible. Names that belong to one synth are used where they really make sense |
| The vocabulary | Macro names align as much as possible. The common words are `brightness`, `grit`, `motion`, `air`, `body`, `space`, and `ring` as a seventh |
| How shared streams collaborate | Many streams combine on one parameter, and can neutralise each other when they pull in different directions |
| Rest | A target parameter has a rest value and returns to it when no contributor is present. **The rest values are the patch's, not the synth's**: two patches of one synth rest at different values |
| Signed macros | −1 to 1 around the patch's own sound, which stays at 0 |
| Renaming | Evocative macro names (*Dawn*, *Moon*, *Rust*) give way wherever a common word fits |
| Levels of control | Higher-level channels map onto the detailed ones, to give easier or more advanced ways to play |

The owner was told that, unless they objected, the plan would assume
that one touch can feed both channels, that one schema covers a synth's
effects and the scene's bus, and that the code is a new package,
`com.sonosthesia.sound.channels`. They did not object.

### 2.2 The planner's defaults, to be confirmed

| # | Question | Default | Where |
| --- | --- | --- | --- |
| D1 | Where the engine work is planned | In this plan, as stages B and C. They change Sound's code by Sound's rules and update Sound's documents | §5.1 |
| D2 | How a word finds its macro | By the macro's **name** in the patch, in any slot. In the discussion the slots were to be fixed. They cannot move in existing patches: nine macros in the moods of `Drift`, `Orbits` and `Storm` are chosen by slot number | §5.3 |
| D3 | How contributions add up | Plain sum, then one clamp to the parameter's range. No weights, no averaging, no soft limit. How strong one contributor is belongs to the mapping | §5.2 |
| D4 | The unit of a contribution | A word adds in the macro's own unit, −1 to 1. Any other shared parameter adds in fractions of its control's travel, so that a frequency moves in octaves. `level` is in decibels and `bend` in semitones | §5.2, §5.5 |
| D5 | Arrival and departure | A contribution fades in over 0.05 s and out over 0.5 s, both set on the player. The stream's tail lasts as long as the fade | §5.7 |
| D6 | Switches, choices and tables | Not contributable. A row that names one is reported | §5.2 |
| D7 | A macro that scales a route | Floored at 0 when it is the route's *scale*, so that it cannot invert what it scales | §5.2 |
| D8 | Macros per voice | An amount per note added to the shared macro, stored apart from the note's destinations | §5.2 |
| D9 | `space` | In the shared channel only. It is reached through effects that all voices share | §5.3 |
| D10 | Synths without named macros | A table per instrument says which parameter stands for a word: the subtractive synth, the resonator and the effect hosts | §5.4 |
| D11 | How complete a factory patch must be | Every patch has `brightness` and at least two more words. Gaps beyond that are not filled for the sake of the list | §5.3 |
| D12 | Names of synth-specific fields | The destination's or parameter's own identifier, with a dot written as `_`. A scene adds the ones it uses to its hub row | §5.5 |
| D13 | Voice values | Offsets from the patch, 0 meaning "as the patch". Absolute values are not offered in the schema | §5.5 |
| D14 | One shared player per host | A second one on the same host does not run, and says so. Several channels are brought together with *Merge* | §5.7 |
| D15 | The old path | `GestureVoices` and `GestureResponse` stay as they are and their scenes are not converted. Retiring them is a later decision | §5.8 |
| D16 | Scenes, tutorial, checkpoints | Four scenes, one tutorial, two checkpoints | §5.9, §7 |

### 2.3 Considered and not taken

| Subject | Taken | Not taken, and why |
| --- | --- | --- |
| Where a patch says what a word means | In its macros, by their names | **A profile asset per patch**: a second file to keep in step with the patch, holding what a macro and its routes already say |
| Room for a downward pull | Signed macros | **Patches that rest mid-range**: 244 of the 256 named macros rest at 0, and each would have to be tuned again |
| Combining | A sum around a rest value | **A weight per stream** pulling to an absolute value: more to set, and the owner's description needs none. **The latest or the strongest wins**: streams would not combine |
| The detailed level | Extra fields on the same stream | **A second, detailed channel per synth**: two streams for one voice, to be kept together |
| Every destination in the schema | Only those a scene uses | **All of them**: up to 62 more floats a voice, most of them never written |
| Per-voice macros | In the engine | **Working out the macro's routes on the main thread and sending offsets**: wrong for routes scaled by another source, and one stream of values per destination |

### 2.4 Still open

| # | Question | Until answered |
| --- | --- | --- |
| O1 | **When the phase may start.** When this was written, Sound Phase 9 was in progress and Phase 3 of this section open; both finished on 2026-12-26 | Not before the owner says so |
| O2 | Whether stages B and C stay here or become a phase of Sound (D1) | They stay here |
| O3 | Whether the scenes of phases 1 to 3 move to the new path once it is judged (D15) | They do not |

## 3. Rules

1. **Work only on** the new package `com.sonosthesia.sound.channels`;
   `com.sonosthesia.sound` and `com.sonosthesia.sound.ui`, for stages B
   and C and nothing else; `com.sonosthesia.instrument`; this section's
   folders under `Unity/Assets`; the table of dependencies; and the
   documents these touch.
2. **Do not edit** the channels packages, `com.sonosthesia.sound.graph`,
   `com.sonosthesia.sound.midi`, the MIDI packages or Link. What they
   lack goes to [Backlog](Backlog.md) §8.
3. **The bridge knows both; neither side knows the bridge.** No sound
   package refers to channels, and no channels package to sound.
4. **No new abstract member on a shared host class.** Hosts exist that
   this plan does not change. What is added to `SynthHostBase`,
   `NoteSynthGeneratorBase` and `EffectHostBase` is virtual, with a
   default that means "not offered".
5. **Silence of the feature is exact.** With no contribution and no
   voice macro, an engine renders bit for bit as before, at the cost it
   had.
6. **The rest value is the patch's, never the synth's.** No table of
   rest values exists per instrument, in the engine or in the bridge.
   Nothing a channel does is stored in a patch, shown as the patch's
   value, or kept after its stream.
7. **A neutral gesture plays the patch as it is**, as in Phase 1.
8. **New values of an enum go at its end.** Patches and responses store
   some of them by number.
9. **Report, do not throw.** Names are resolved at setup, and every
   problem says which field, which patch and why.
10. **No allocation in steady state** in the players and the mapping.
11. **The ear decides.** A test can say that `brightness` raises the
    centroid. Only the owner can say that it sounds brighter.
12. **One Editor.** Share the one that is open. Work on `dev`; commit
    only when asked.
13. **Stop at the two checkpoints** and wait for the owner.

## 4. Environment and starting point

What the code does today, read on 2026-12-25. M0 checks each row.

| Subject | State |
| --- | --- |
| The gesture path | `GestureVoices` plays a gesture channel on the wavetable instrument only: a row of `GestureResponse` names a `WavetableDestination`. The target it plays through, `SynthVoiceTarget`, already takes any `NoteSynthGeneratorBase` |
| Voices | Per note: 18 destinations on the subtractive synth, 62 on the wavetable instrument, 60 on the semi-modular one. All three take a shape at the note-on, streams, and a shape at the note-off |
| Neutral names | `VoiceDestination(ModDestination)` maps pitch, level, pan, cutoff and the amplitude's stage factors to each instrument's own. On the semi-modular instrument `Pan` gives channel A's only, and `Cutoff` gives the first filter's, or nothing without one |
| **Shared parameters have no rest value** | `StreamParameter` and `SetParameter` write the value as the parameter's target **and into the patch**. There is nothing to return to, and a patch saved in the middle of a gesture holds the gesture |
| Macros | Eight on the wavetable and semi-modular instruments, four on the subtractive synth, none on the resonator. 0 to 1, shared by all notes, reached through routes |
| Their names | All 64 wavetable and semi-modular factory patches name at least four; 256 names, 151 different. 244 rest at 0, the bottom of the range. No subtractive factory patch names or routes one |
| Their routes | In the 32 wavetable patches, 107 routes have a macro as source and 24 as scale. The semi-modular patches were not counted |
| Envelope points that follow a macro | Possible on the semi-modular instrument, worked out once for all notes. No factory patch uses it |
| Room for more destinations | A note's absolute values have a capacity of 64, *None* included, and the semi-modular instrument has 60 destinations |
| Effects | Subtractive and wavetable: a fixed chorus, delay and reverb, and the wavetable's equaliser. Semi-modular: three slots, each with any module. `SoundEffects` and `SoundBus`: four slots. The compressor exists only as a module |
| The resonator | Four contacts with speed, pressure and position, and strikes. No notes: `Tune` is the whole body's |
| Reserved field names | A schema may not have a field named `release`, `age`, `gate`, `begin` or `end`, among others. A field name holds letters, digits and `_`, so no dot |
| **Followers copy fields by name** | `FollowOperation` copies a field to one of the same name and type. A gesture's `brightness` (0 to 1, neutral 0.5) would be copied into a voice's (−1 to 1, neutral 0) unless it is excluded |
| Users of the old path | Scenes of this section, XR Interaction Phase 1 and Reactive Geometry Phase 9 |

**Sound Phase 9.** On the day this was written it was uncommitted, and
had changed the engine's `AssemblyInfo.cs`, the table of dependencies
and Sound's documents. Before stage B starts, its work must be committed
or its author must agree on the shared files. Its host derives from the
same bases, which is the reason for rule 4.

## 5. Design fixed for this phase

```mermaid
flowchart LR
    C[contact<br/>channel] --> GM[Gesture Map] --> G[(gesture)]
    N[(note<br/>from MIDI)]
    G --> M1[Sound Map]
    G --> M2[Sound Map]
    N --> M1b[Sound Map]
    M1 --> V[(voice)]
    M1b --> V2[(voice)]
    M2 --> S[(shared)]
    V --> VP[Voice Player] --> SYN[Any synth]
    V2 --> VP2[Voice Player] --> SYN
    S --> SP[Shared Player] --> HOST[A synth's shared part,<br/>its effects, or a bus]
```

### 5.1 Three levels

| Level | Channel | Says |
| --- | --- | --- |
| What happened | `gesture`, `note`, or a contact | Energy, hardness, pressure; or a key and a velocity |
| What the sound should be | The common fields of `voice` and `shared` | Louder, brighter, rougher, a slower attack |
| How one synth does it | The extra fields on the same streams | `Osc1Position`, `B1Cell2`, `DelayFeedback` |

Easy control writes the common fields, advanced control the extras, and
one stream can do both. The gesture map and the gesture schema do not
change.

### 5.2 What Sound gains (stage B)

**A rest value under every shared parameter.** The rest value is the
loaded patch's value for that parameter. A host keeps, beside it, a
contribution of 0 by default. What the engine is sent is

`sent = clamp(rest + contribution)`

- Loading a patch sets every stored parameter's rest. `SetParameter`,
  `StreamParameter` and a panel edit the loaded patch, as today, and so
  move its rest. The rest is the only thing a patch stores, and what
  `GetParameterTarget` and `CapturePatch` return.
- A patch with no entry for a parameter rests at the parameter's
  default, as it already plays there today. This is the one place where
  a synth's own value is used, and saving the patch writes it in.
- What no patch stores has no rest in the patch: pitch bend and the
  modulation wheel, and the tempo of the effect hosts. Their rest is
  what the player last set, 0 for the bend unless a wheel is held. The
  shared channel's `bend` adds to that.
- `StreamContribution(parameter, amount)` sets the contribution and
  sends the result, ramped as a stream is. It raises no
  `ParameterChanged`, so that a panel does not write it back.
- Turning a knob under a contribution moves the rest, and the
  contribution rides on it. A new patch does the same: contributions
  still held move to the new patch's rest values, and when they end the
  parameters settle there, not at the old patch's. Where a slot of
  effects takes another module, the contributions to its cells are
  dropped, as they meant something else.
- The amount is in the macro's unit for a macro, in decibels for a
  gain, and otherwise in fractions of the control's travel, through
  `ParamInfo.ToNormalised` and `FromNormalised`. `ClearContributions`
  returns everything to rest.
- After an audio reset, the contributions are sent again.
- This is all on the main thread. No engine changes for it.

**Signed macros.** The range of a macro becomes −1 to 1, its default 0,
on the three instruments that have macros.

- Existing patches hold values from 0 to 1 and sound as they did.
- A route with a macro as its **source** mirrors below 0. A route with
  a macro as its **scale** reads `max(0, macro)` (D7).
- The panel's macro knobs draw from the centre, as any parameter whose
  range spans 0 does. Every place that turns 0 to 1 into a macro value
  is found and checked: the panels, the mood macros (which are raw
  values and do not change), the touch surfaces, the bounce and the
  tests.

**Macros per voice.** A note has an amount for each macro, 0 by
default, and its routes read `clamp(shared + its own)`.

- They are stored beside the note's destinations and not among them,
  because the semi-modular instrument has almost none left.
- They follow the rules of per-voice offsets: sent with the note-on they
  are in force from its first sample; streamed, they ramp; a note that
  waits for a stolen slot keeps them; they last through the release.
- A host takes them wherever it takes a `VoiceOffset`, so a shape at the
  note-on, a stream and a shape at the note-off need no second form.
- They do not reach what is worked out once for all notes: the free
  modulators, the output slots, and envelope points that follow a macro.
- The subtractive synth has four macros, and gets the same.

### 5.3 The words (stage C)

| Word | More of it is | Measured by |
| --- | --- | --- |
| `brightness` | More high frequencies | The centroid rises |
| `grit` | Rougher, more distorted | Roughness rises, or the centroid through added harmonics |
| `motion` | More movement within the held sound | The motion descriptor rises |
| `air` | More noise and breath | To be found (spike S4) |
| `body` | More weight in the low end | The share of low frequencies rises |
| `ring` | Longer and more resonant | The ring after the onset lasts longer, or a resonance stands out more |
| `space` | A larger or wetter room, more echo | The tail after the note-off is longer or wider |

- `SoundWords`, in the sound engine's assembly, holds the seven names in
  this order. A patch has a word when one of its macros has that name,
  whatever its case. A name given twice is an error of the patch.
- **Existing patches keep their slots** (D2). A patch written from now on
  puts its words in the order above, then its own names.
- **A name is replaced by what its macro does**, read from its routes and
  its descriptors, and not by what it is called. *Ring* in one patch is a
  resonance and in another ring modulation, which is `grit`. *Depth* is
  sometimes movement and sometimes a room.
- **A name stays** when no word says what the macro does: *Vowel*,
  *Sync*, *Drawbars*, *Hollow*, *Glide*. Two macros that both fit a word
  are told apart by strength: the stronger takes the word, the other
  keeps a name of its own.
- **Below 0** a word must do the opposite of what it does above, or
  nothing. *Nothing* is allowed where the patch is already at the end (a
  dry patch has no less `space`), and is listed in the patch's report.
- The checks of the factory patches (Sound Design §2.9) are extended:
  each word is measured at −1, 0 and 1 in the direction of the table;
  the level checks cover the lower half; and the render with every word
  at 1 together is recorded, with no window on it.

### 5.4 Synths without named macros

A table per host says which parameter stands for a word, used when the
patch has no macro of that name. It is code in the bridge. It says which
parameter and how far a word moves it, and no rest value: that is still
the patch's.

| Host | Words | On a voice |
| --- | --- | --- |
| Subtractive | `brightness` the cutoff, `air` the noise's level, `ring` the resonance, `space` the reverb's mix | The first three, as per-voice offsets |
| Resonator | `brightness` its `Brightness`, `grit` its `Roughness`, `ring` its `DecaySeconds`, `space` its `ReverbMix` | None: the body is shared |
| `SoundEffects`, `SoundBus` | `space` the level of the first slot that holds a reverb, a plate or echoes, `brightness` the high gain of the first equaliser | There are no voices |

A word that rests on an effect that is switched off in the patch is
reported and does nothing: a switch is not a contribution (D6). M5
settles the amount that each word moves at 1.

### 5.5 The voice schema

Named `soundVoice`. A stream is a voice.

| Field | Mode | Unit, neutral | Meaning |
| --- | --- | --- | --- |
| `pitch` | Fixed | Note number, 60 | As in the other schemas |
| `velocity` | Fixed | 0..1, 0.7 | |
| `attackTime` | Fixed | Octaves of time, 0 | The amplitude's attack |
| `bend` | Changing | Semitones, 0 | |
| `level` | Changing | −1..1, 0 | As the synth's own `Level` offset: −1 is silence, 1 twice the gain |
| `pan` | Changing | −1..1, 0 | |
| `decayTime` | Changing | Octaves of time, 0 | |
| `brightness`, `grit`, `motion`, `air`, `body`, `ring` | Changing | −1..1, 0 | The words, for this voice only |
| `releaseTime` | Final | Octaves of time, 0 | Applied just before the note-off |

- A field nobody writes reads 0, which is neutral for every field but
  `pitch` and `velocity`. The mapping always writes those two.
- A core field may reach several destinations: `pan` moves the pan of
  all three channels of the semi-modular instrument.
- **Extras** are added in the hub row: `soundVoice` with
  `Osc1Position, Env2Attack:fixed`. A name is a destination of the
  instrument, in its real unit. The semi-modular instrument's cells keep
  their neutral names (`B1Cell2`), as what a cell means changes with the
  module.
- The resonator reads `velocity` as a strike, and `Pressure`, `Speed`
  and `Position` as the contact's. It reports `pitch`, `attackTime` and
  the words as not offered on a voice.

### 5.6 The shared schema

Named `soundShared`. A stream is one contributor.

| Field | Mode | Unit, neutral |
| --- | --- | --- |
| `level` | Changing | Decibels on the master or output gain, 0 |
| `bend` | Changing | Semitones on every voice, 0 |
| The seven words, `space` included | Changing | −1..1, 0 |

Extras name shared parameters by their identifiers: `DelayFeedback`,
`EqHighGainDb`, or `O2_Decay` for the decay of the module in the
semi-modular instrument's second output slot. An extra for a module
that is no longer there is reported when the patch changes.

A word means the same in both channels, for one voice or for all:

`a voice's brightness = clamp(clamp(rest + shared contributions) + its own)`

### 5.7 The bridge package (stage D)

`com.sonosthesia.sound.channels`, on the channels core and the sound
package. Its row in the table of dependencies is a bridge, like
`com.sonosthesia.midi.channels`.

| Type | Role |
| --- | --- |
| `SoundVoiceSchema`, `SoundSharedSchema` | §5.5 and §5.6, registered as the `note` schema is |
| `VoicePlayer` | A listener on a voice channel: a stream is a voice, with the life cycle of `GestureVoices` ([Design](Design.md) §8), including what it does when a voice is stolen or lost |
| `SharedPlayer` | A listener on a shared channel that sums its streams and streams the sums to one host |
| `ISoundTarget` and one implementation per instrument | What a host offers: which core fields, words and extras it has and what each reaches. The players know no instrument by name |
| `SoundMap`, `SoundMapping` | §5.8 |

`IGestureVoiceTarget` and `SynthVoiceTarget` move here from
`com.sonosthesia.instrument`, which then refers to this package, so that
the timing of notes is written once.

**The shared player**, each step: for every stream live or in its tail,
the stream's values times its fade; summed per target; sent only when a
sum has changed. When a stream ends, its last values fade to 0 and the
player lengthens the stream's tail to the fade (D5). When the player is
disabled or its channel goes away, the host returns to rest.

**When a patch changes**, both players resolve their names again, and
report what the new patch lacks.

### 5.8 The mapping

**Sound Map** (`SoundMap`) is a follower operation of the bridge. It
reads any channel and writes a voice or a shared channel, one stream for
each, with the input stream as parent. Two of them on one gesture
channel make one touch feed both.

- A **sound mapping** (`SoundMapping`) is an asset: the input schema it
  is written for, the schema it writes, and rows. A row has an input
  field, its `from`, `neutral` and `to`, an output field, the amounts at
  `from` and at `to`, and an optional curve. At `neutral` it adds 0. Rows
  on one output field add up. This is `GestureResponse`'s row with names
  in place of the wavetable instrument's destinations.
- **Only `pitch` is copied by name.** Every other field is excluded from
  the follower's copy (§4). Where the input's `pitch` changes, as a
  `note`'s does, its movement since the begin is added to `bend`.
- A row on a changing input may not write a fixed field: that is
  reported. Final output fields are written at the end.

Default mappings, as assets:

| Asset | Package | Rows |
| --- | --- | --- |
| Gesture to voice | `com.sonosthesia.instrument` | `energy` to velocity; `hardness` to a shorter attack and some grit; `brightness` to brightness; `pressure` to level and body; `motion` to motion and air; `twist` to bend; `damping` to a shorter decay and less ring; `position.x` to pan; `lift` to a longer release |
| Gesture to shared | `com.sonosthesia.instrument` | `pressure` to space; `position.y` to brightness; `twist` to motion |
| Note to voice | The bridge | Velocity; bend; pressure to level and brightness; slide to motion; release velocity to the release |

**The old path** (D15). A test turns the response of each of Phase 1's
four patches into a sound mapping whose rows name extras, plays the same
take through both paths, and compares the events the synth would
receive. They must be the same but for rounding. This proves that
nothing is lost before anyone decides to retire it.

### 5.9 Scenes and tutorial

In `Unity/Assets/Scenes/VirtualInstrument/Phase4`, built by code, with
sources that are a function of the time:

| Scene | Shows |
| --- | --- |
| `1 One Mapping, Many Synths` | One take of strikes and holds, one mapping, on four instruments in turn. A list shows what each lacks |
| `2 Tug Of War` | A drone, and four pads that pull its words up or down. For each word a bar shows the rest, each contribution and the sum. Two opposite pads cancel; letting go returns it to rest; a knob moves the rest under a held pad |
| `3 Voice And Room` | One press shapes its own note and swells the bus's reverb. Two pressed notes have different brightness |
| `4 Keys And Strikes` | Scripted MIDI notes and strikes on one synth, each through its mapping |

The tutorial, `Tutorials/PlayASynthFromAChannel.md`, is the section's
first: from an empty scene to a pad that plays a synth and moves its
reverb, set up by hand and then in code (root `AGENTS.md`,
documentation rule 9).

### 5.10 Tests

| Subject | Tests |
| --- | --- |
| Rest | A contribution, then none: the engine is sent exactly the rest. A patch captured under a contribution equals one captured without. The knob, a patch change, a module change and an audio reset under a contribution. Every persisted continuous parameter of every host in turn, found by walking the tables. Two patches of one synth with different values: the same contribution on each returns to each one's own, and a change of patch in the middle of it returns to the second's. A patch with a missing entry, and the bend over a held wheel |
| Signed macros | Golden renders unchanged. Each factory patch at −1 on each macro: health and level. A scale macro below 0 equals one at 0 |
| Voice macros | Two notes with opposite amounts equal two renders of one note each with the shared macro there. At the note-on, streamed, through a steal and in the release. No amount: bit for bit as before |
| Words | §5.3's directions, on all 64 patches. No name twice |
| Players | Begin, stream, end, every end reason, a stolen voice, a mono and a legato patch, a patch changed while voices sound, no audio instance |
| Sums | Two opposite streams: no change. Three against one. A hundred. Order does not matter. A sum outside the range comes back into it as soon as the pulls allow, with no wind-up |
| The mapping | Neutral in, neutral out. A gesture's `brightness` is never copied. Every problem of validation |
| Allocation, dependencies | As for the other operations; the table of dependencies |

### 5.11 The spikes of M1

| # | Question | If the answer is no |
| --- | --- | --- |
| S1 | What do per-voice macros cost a note that has none, and one that has eight, on the three instruments? Are the golden renders unchanged? | Resolve at patch time which macros have routes, and store only those |
| S2 | Rendered at −1, do the factory patches stay healthy and in level? How many macros do nothing below 0, or something other than the opposite? | List them. Those are tuned in M6, or their word is one-way |
| S3 | Can a contribution be sent every frame on forty parameters at once without the event queue dropping any, beside eight streamed voices? | Send only what changed, and spread the rest over frames |
| S4 | Can the descriptors tell the seven words apart, `air` and `ring` above all? | Add a descriptor to the analysis, or check that word by ear and say so |
| S5 | Does a frame's step end with the gesture, both maps and both players run, so that no frame of delay is added to a strike? | Change the order of the listeners, or accept and record the delay |

## 6. Milestones

M0 details each one.

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | Check that the phase may start (O1) and that the tree is clean of Sound Phase 9. Run the test assemblies of this section, Sound and Control Channels, and record what passes. Check §4. Count the macro routes of the semi-modular patches. Point Sound's backlog here. Correct this plan |
| M1 | A | The five spikes, their results in [Design](Design.md) |
| M2 | B | Rest and contribution on the four instruments and the two effect hosts |
| M3 | B | Signed macros, with the panels and every user of the old range |
| M4 | B | Macros per voice on the three note instruments |
| M5 | C | `SoundWords`, the extended checks, the tables of §5.4 |
| M6 | C | The 64 patches: names, the gaps of D11, the lower halves. A report with every old name, its new one and why. Moods, scenes, panels and documents that show a name. **Hand-over note. Checkpoint 4a: stop** |
| M7 | D | The package, the voice schema, the voice player and the targets of the four instruments. The move of the two target types |
| M8 | D | The shared schema and player, on the four instruments, `SoundEffects` and `SoundBus` |
| M9 | D | The mapping, its three default assets, and the comparison with the old path |
| M10 | E | Scenes 1 and 2, their builder and tests, [Demos](Demos.md) |
| M11 | E | Scenes 3 and 4. **Hand-over note. Checkpoint 4b: stop** |
| M12 | F | The Inspectors: for each player, what every field reaches on the present patch, live values, and a button that adds an extra to the hub row. The tutorial |
| M13 | F | Measured, with no budget: the map and the players per stream; the delay of a strike against Phase 1's; a note with voice macros; allocation |
| M14 | F | The close, by the root `AGENTS.md`, documentation rule 3, for this section and for Sound's documents. The hand-over names what the owner may now decide: O3, and Link |

Each of stages B, C and D stands on its own. After B, any script can
push a shared parameter and let it return. After C, a player finds the
same words on every patch. After D, every synth can be played from a
channel, with no scene to show it.

## 7. Checks only the owner can make

Added to [Backlog](Backlog.md) §1 by the milestone that names each.

| From | Check |
| --- | --- |
| Before M0 | Say when the phase may start (O1), and whether stages B and C stay in it (O2). Confirm or change D1 to D16 |
| M6 | **Checkpoint 4a.** In the wavetable and semi-modular play scenes, take ten patches and turn each word both ways. Does it do what its name says, and is the way down as useful as the way up? Read the report of names: which old name should come back? |
| M11 | **Checkpoint 4b.** Play the four scenes. Does one mapping suit four instruments, or does it flatten them? Do opposite pulls cancel in a way that can be heard and understood? Is the return to rest too fast or too slow? |
| M14 | Judge the phase: is this the ground for the hand in VR, for the graph instrument and for Link, and do the older scenes move onto it (O3)? |

## 8. Risks, and what to cut first

| Risk | Answer |
| --- | --- |
| Tuning 64 patches grows without end | D11 sets the floor. What fails after one attempt keeps its own name and is listed |
| One mapping makes every synth sound alike | Checkpoint 4b asks. The answer is a mapping per patch where it is wanted, which the asset already allows |
| Many contributors hold a parameter at its limit | Expected with a plain sum (D3). A soft limit is one function in the player, if the owner asks for it |
| Words at 1 together on a loud patch reach the limiter | Recorded at M6. The hosts' limiter is on |
| Sound Phase 9 and this phase meet in the same files | O1, rule 4 |

**Cut in this order:** scene 4 and the note mapping; the tutorial
(to the backlog); the words of the effect hosts; the resonator's voice
target. Not to be cut: the rest value, the sum, the voice macros, and
the comparison with the old path.

## 9. Working method and hand-over

- Work the milestones in order. Apart from the two checkpoints, the work
  goes on after a hand-over note.
- A hand-over note is written in §10 at M6, at M11 and at the close:
  what exists, how to use it, what differs from this plan and why.
- At a checkpoint, write what the owner is asked to open and try, with
  the scene's path.
- Update `Design.md` and `Demos.md`, here and in Sound, when a stage is
  built.
- Each spike's result is written down whether it helped or not.
- When this plan is wrong, correct it, and say so in the log.

## 10. Implementation log

Nothing is built yet.
