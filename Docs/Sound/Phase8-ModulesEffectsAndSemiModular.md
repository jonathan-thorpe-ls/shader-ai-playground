# Sound Synthesis - Phase 8: Modules, Effects and a Semi-Modular Instrument

The eighth phase of Sound turns the engine's primitives into
interchangeable **modules**, and uses them in three places: a chain of
effects that sits on any `AudioSource`, a reverb shared by the sources of
a scene, and a fourth instrument, semi-modular, in the manner of ABSYNTH.

**Status: in progress since 2026-12-25**, at the owner's request. The owner
confirmed D1 (the order) and D8 (samples and grains) and decided D10; the
other defaults of §2.2 are taken as written and unconfirmed. The log is in
§10.

It is the first of two plans written together. The second,
[Phase 9](Phase9-ModularGraphInstrument.md), builds a fully modular
instrument drawn in Graph Toolkit, from the modules made here.

This document is for the agent, or agents, who will do the work. Read
first:

- The [hand-over note of phase 7](Done/Phase7-Consolidation.md) (§11.9):
  what to reuse and what to avoid. Its seven questions are answered in §2.3.
- In [Design.md](Design.md): §2.2 (the shared host and engine parts), §2.5
  and §2.6 (render loop, voices), §2.9 and §2.10 (patches, effects), §2.14
  (the wavetable instrument), §2.17 (stage factors), §4.2 to §4.5 (Unity's
  pipeline), §7.7 (hosts), §8 (catalogue), §10.27 (costs), §11 (limits).
- The root [AGENTS.md](../../AGENTS.md) and
  [Unity/AGENTS.md](../../Unity/AGENTS.md).

## Contents

1. [What phase 8 delivers](#1-what-phase-8-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Starting point](#4-starting-point)
5. [Design](#5-design)
6. [Milestones](#6-milestones)
7. [Targets](#7-targets)
8. [Checks only the owner can make](#8-checks-only-the-owner-can-make)
9. [Risks, and what to cut first](#9-risks-and-what-to-cut-first)
10. [Implementation log](#10-implementation-log)

## 1. What phase 8 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | A baseline, and three spikes that decide how the hosts and the modules are built | M0, M1 |
| B | The module contract and its catalogue; nine new effects | M2 to M4 |
| C | Two hosts: a chain of effects beside any `AudioSource`, and a bus that several sources share. **Checkpoint 8a** | M5 to M7 |
| D | The semi-modular instrument in the engine: nine kinds of source, ten kinds of insert, long envelopes, routes | M8 to M12 |
| E | Its host, its panel, 32 patches, its scene. **Checkpoint 8b** | M13 to M16 |
| F | `Drift`, `Orbits` and `Storm` moved to the shared reverb, a tutorial, the close | M17 to M19 |

**Done when:**

1. Every new effect runs on an audio clip and on each of the three
   existing instruments with no change to the instrument, and its live
   output equals its offline render.
2. `Drift`, `Orbits` and `Storm` each run one shared reverb in place of one
   per source, for less than the cost of two, and use nothing that this
   phase has superseded.
3. A patch of the new instrument chooses the module of every slot, and a
   module can be changed while a note sounds with no click.
4. Each block of the table in §4.3 is built, or named in the log as left
   out, with the reason.
5. 32 factory patches meet their descriptor windows, and the heaviest
   plays eight notes at 4 times real time or better on the Mac.
6. The golden renders of the three existing instruments have not changed.
7. All Sound test assemblies pass three times in a row in the windowed
   Editor on the Mac.

**Not in phase 8**, and not to be started: any graph or Graph Toolkit work
(phase 9); microphone or other live input; surround output; drawing waves
or spectra in the Editor; rendering voices on several cores; mono, legato
or breakpoint envelopes for the subtractive synth; new effects inside the
wavetable instrument (the effect host gives it them); a bridge to Control
Signals or Control Channels; XR; a phone layout for the new instrument; any
change to another section's package.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-25

The owner asked for the next two phases of Sound to be planned. They are to
address four subjects: semi-modular instruments, more effects and hosts,
ABSYNTH-like instruments, and a fully modular instrument based on Graph
Toolkit. The order was left to the planner.

Asked whether `Drift`, `Orbits` and `Storm` should keep their own reverbs,
the owner answered the same day: update them if they use obsolete
components, and it does not matter if their sound changes slightly. This
replaces the planner's default (D10).

The owner then confirmed the order of the two phases (D1) and the short
samples and grains (D8), and asked for phase 8 to start.

### 2.2 Proposed by the planner; to be confirmed by the owner

| # | Question | Default |
| --- | --- | --- |
| D1 | The order | Effects, hosts and the semi-modular instrument in this phase; the graph in the next. All of them need the same thing, a module that knows nothing of where it runs. Effects are the simplest place to prove it, fixed slots come next, and a graph is then a third user of modules already tested. Graph first would mean debugging the compiler and the sounds together |
| D2 | One semi-modular instrument or two | One. ABSYNTH *is* the semi-modular architecture wanted: fixed channels whose slots take any module. Another fixed layout would add little that the graph of phase 9 does not give |
| D3 | Fixed slots or a graph for it | Fixed slots with selectable modules (question 1 of the hand-over) |
| D4 | Its name | `SemiModularSynth`, "Semi-modular" on screen. No type, label or asset takes the name of a product or of one of its features. §4.3 has our names |
| D5 | How modules are dispatched | A `switch` over the module's type, once per block of up to 32 frames, in one Burst-compiled place. Not function pointers: Burst cannot inline them, and state and memory would still need a table |
| D6 | A slot's parameters | Eight generic **cells**, whose meaning, range and label come from the module in the slot. Not the parameters of every module in every slot: that is over a thousand, and a patch must stay under half of the event queue (1,024) |
| D7 | Envelopes | Eight, of up to 64 points, in seconds or beats. They travel as whole shapes and not as parameters (§5.5). The wavetable instrument keeps its own |
| D8 | Samples and grains | Yes: two of the nine sources read a short mono sample of at most ten seconds. The eight factory samples are recorded from this project's own instruments, so they raise no question of rights. Large sample libraries stay out of scope |
| D9 | The shared reverb | Sources send to a **bus** through an effect component, so clips and instruments use it alike. M1 decides whether the bus sounds through a root output or a generator of its own (§5.4). Only one is kept |
| D10 | `Drift`, `Orbits` and `Storm` | **Decided by the owner** (§2.1): they are updated, and may sound slightly different. They move to the bus (§5.8). They then show it better than a new scene would, so the bus gets none of its own |
| D11 | Unison | In the source, up to four copies, summed before the inserts. A unison note then costs further oscillators and not further inserts, at the price of the inserts hearing the sum |
| D12 | Patch cables | One audio-rate cross connection per channel: B can be modulated by A, and C by A or B. Any other connection is phase 9's |
| D13 | The panel | On the desktop and in the Inspector. The phone gets the presets and macros band that exists |
| D14 | Virtual Instrument | The new instrument is a `NoteSynthGeneratorBase`, so notes and per-voice streams reach it. Playing it from gestures is that section's decision |

### 2.3 The seven questions of phase 7's hand-over note

| # | Question | Answer |
| --- | --- | --- |
| 1 | A graph, or fixed slots | Both, in that order: slots here, the graph in phase 9, on the same modules |
| 2 | What overhead a graph may add | A factor of 1.5, tested in phase 9. M1 here measures most of it early: what modules run in blocks cost against the hand-written loop |
| 3 | Control or audio rate between modules | Cells follow the control rate (32 frames) and ramp between updates. Audio reaches a module at its input, and in a source at one modulation input |
| 4 | A module that delays its signal | A module declares its delay. Here its dry part is delayed by as much inside the module. Phase 9 lines up parallel paths |
| 5 | A reverb shared by emitters | Yes: §5.4 |
| 6 | Control Signals and Control Channels | Not in these two phases. Whatever plays or streams to a note instrument plays these. A bridge stays a separate package and the owner's decision |
| 7 | The damping of the comb | A cell of the comb module. The wavetable instrument's comb is unchanged |

## 3. Rules

The rules of phases 1 to 7 hold: the real-time rules, MIT with an SPDX line
and an origin comment in each file, no GPL source followed, `Dsp` and
`Engine` free of `UnityEngine.Audio`, controls that do not know the engine,
scenes made by their builders, one Editor, documents updated with each
milestone, no commit unless asked. In particular:

1. **Work only on** the three sound packages, the sound folders under
   `Unity/Assets`, `Docs/Sound`, and Sound's lines in the two `AGENTS.md`
   files.
2. **The existing instruments do not change.** Their golden hashes hold in
   every milestone. An extraction from the shared host (M5) is made first
   and alone, with every test unchanged.
3. **Every module passes the same tests** (§5.1), from a list in the
   catalogue. A module that is not in the list fails the suite.
4. **Nothing steps.** Every cell used per sample ramps across the block. A
   change of module fades the slot out, swaps and fades in (5 ms each way).
5. **Every loop is bounded.** A module with feedback shows by test that its
   output stays finite and under a stated peak at the extremes of its cells,
   before it is heard live.
6. **Every host ends in the limiter and the safety stage**, the new ones
   too. A root output bypasses Unity's mixer, so nothing after it protects
   the listener.
7. **A sound is described by numbers** in the log, and judged by the owner.
8. **At most two remedies per missed target** (phase 7, D2). Then the better
   one is kept and the figure recorded.

## 4. Starting point

### 4.1 What there is

Read from the code at `65a5cc1`. Nothing was run for this plan.

- Three instruments on one host. A new note instrument needs an engine, a
  voice, a generator, its control and real-time structs, and a section of
  the monitor.
- Chorus, delay and reverb are in `EffectRack`, which reads twelve
  parameters in a fixed order. Both note instruments own one, and their
  golden renders pass through it. It stays as it is.
- An engine renders per sample across its whole voice. There is no notion
  of a module.
- `ParamTable` describes an instrument's parameters once, from an enum.
- `BreakpointEnvelope` holds eight points inside the struct.
- `AbsoluteValues` holds 64 destinations per note, one of them "none".
- An emitter whose patch has a reverb runs one of its own, all on one
  thread. In `Drift`'s moods Dusk and Glass that is every emitter. The
  environments use no type marked obsolete today: it is the bus of this
  phase that supersedes those reverbs.

### 4.2 What Unity offers

Read on 2026-12-25 in the 6000.7 manual
([effects](https://docs.unity.com/en-us/engine/6000.7/manual/audio/scriptable-processors/effects),
[root outputs](https://docs.unity.com/en-us/engine/6000.7/manual/audio/scriptable-processors/root-outputs)).

| Fact | Source |
| --- | --- |
| An `IAudioEffect` component runs beside an `AudioSource`, in component order with Unity's own filters. Disabling it bypasses it | Manual 6000.7 |
| Its input and output may be the same memory, and the output starts undefined: read a sample before writing it, and write every sample | Manual 6000.7 |
| Stopping the source deactivates the effect and keeps its state for the next play; a domain reload destroys it | Manual 6000.7 |
| A `ScriptableObject` can define an effect that other processors nest | Manual 6000.7 |
| A root output bypasses Unity's mixer, and mixes its result into the main output in its last stage | Manual 6000.7 |
| `Setup` and `Sidechain` are placeholders, so a compressor cannot listen to another source | Manual, and the API reference of the installed Editor |
| **Not stated**: whether an effect runs before or after volume and spatialisation; whether it works beside a generator; whether sources run on one thread, and in what order; whether a root output hears this block's sources, or obeys the listener's volume | M1 finds out |

### 4.3 The reference architecture

From the public
[user guide of version 6](https://docs.native-instruments.com/online-guides/absynth-6-user-guide/en/patch-page)
of the product (its pages on the patch, envelopes, effects and LFOs), read
on 2026-12-25. Version 5 was not checked. The Backlog's earlier table was
from memory. The guide says what the three slots of the main channel are,
two inserts and one effect; its envelope page states no limit on
breakpoints, so the figure of 68 is unconfirmed.

| Block of the reference | Here | Ours is called |
| --- | --- | --- |
| Three channels, each a source and two inserts | M10 | Channel A, B, C |
| A main channel of two inserts, per voice or for all voices, and one effect | M10: two slots per note, then three slots after the notes, which take inserts and effects | Note slots, output slots |
| Single, double, FM and ring oscillators | M8 | `Wave`, `Double`, `Fm`, `Ring` |
| An oscillator that sums warped copies of its wave | M8 | `Cascade` |
| Grains cut from one cycle of the wave | M8 | `CycleGrains` |
| Sample and granular engines | M9 | `Sample`, `Grains` |
| Unison of up to eight | M8, up to four | Unison |
| Filters, with a feedback loop that can hold a shaper, a shift or a ring modulation | M9 | `Filter`, `Ladder`, `Drive`, `LoopFilter` |
| Comb filters | M9 | `Comb` |
| Ring modulation and frequency shift | M9 | `RingMod`, `FreqShift` |
| A shaper whose curve is a waveform | M9 | `TableShaper` |
| Envelopes on many parameters: sustain, loop, retrigger, tempo; breakpoints moved by macros | M11 | Envelopes 1 to 8 |
| Three LFOs, 16 macros | M11: four modulators and eight macros, as the wavetable instrument | Modulators, macros |
| String effect with movable pickups | M4 | `Tube` |
| Six parallel combs | M3 | `CombBank` |
| Taps and echoes | M3 | `Echoes` |
| Three resonant bodies | M4 | `Bodies` |
| Granular delay | M4 | `GrainDelay` |
| Audio input, wave and spectrum drawing, surround | Left out (§1) | |

## 5. Design

### 5.1 A module

A module is an unmanaged struct that processes a block of at most 32
frames. It does not know which instrument, slot or host it is in.

```mermaid
classDiagram
    class ModuleType {
        <<enum>>
        sources, inserts, effects
    }
    class ModuleCatalogue {
        <<static, Burst>>
        +Cell(type, i) ParamSpec
        +Places(type) source, insert, output
        +StateBytes(type), LineFloats(type, rate)
        +DelayFrames(type)
    }
    class ModuleInfo {
        <<managed>>
        label, cells: label, unit, taper, choices
    }
    class ModuleSlot {
        type, state, lines, fade
        +SetType(type)
        +Update(cells)
        +Process(in, mod, out, frames)
    }
    class ModuleContext {
        sampleRate, pitch, gate, tempo
        cells and their ramps
        tables, samples
    }
    ModuleSlot --> ModuleCatalogue : sizes and ranges
    ModuleSlot --> ModuleContext : reads
    ModuleInfo --> ModuleType : describes
    ModuleCatalogue --> ModuleType
```

- **State and lines.** A slot owns enough state for the largest module
  allowed in its place, and a slice of native memory for the longest line.
  Both are allocated with the engine, so changing a module allocates
  nothing.
- **Eight cells**, each with a range, default, unit and smoothing. Cells 0
  to 3 of a source and 0 to 2 of an insert are those a route or a script can
  move. A module puts its most expressive cells first.
- **Every insert has a mix and a level** outside its cells. A module that
  delays its signal mixes its own dry part, delayed as much.
- **Mono and stereo.** Sources and inserts are mono. An output slot runs a
  mono insert twice, once per side. Effects are stereo.
- **The common tests**, run for every module and each choice of its cells:
  the same output for host blocks of 37, 64, 256 and 1,024; silence in gives
  silence out within its tail; bounded at the extremes; no allocation;
  `Reset` equals a new instance; a cell streamed at 60 Hz sits within 1 dB
  of the floor of linear ramps; its cost, for the card.

### 5.2 The effects

The existing chorus, delay, reverb and equaliser become modules by wrapping
their primitives. Nine are new:

| Module | Method and source | Cells |
| --- | --- | --- |
| `Compressor` | Log-domain, feed-forward (Giannoulis, Massberg and Reiss, 2012) | Threshold, ratio, make-up, attack, release, knee |
| `Plate` | Dattorro, "Effect Design, Part 1" (1997) | Decay, damping, size, pre-delay, diffusion, bandwidth, modulation |
| `Phaser` | Trapezoidal all-pass stages with feedback (Zavalishin) | Centre, feedback, depth, rate, stages, spread |
| `Flanger` | Modulated short delay with feedback of either sign | Delay, feedback, depth, rate, spread |
| `Echoes` | Three taps that share a line, in seconds or beats | Time, feedback, spacing, low cut, high cut, width, wobble |
| `CombBank` | Six parallel `CombFilter` lines | Tune, feedback, spread, damping, chord, width |
| `Bodies` | Three groups of modes on `ModalBank`, with the resonator's shapes | Size, decay, brightness, shape, spread, drive |
| `Tube` | Two delay lines, a waveguide, with an input point and two pickups (Smith, *Physical Audio Signal Processing*) | Length, feedback, damping, input, left pickup, right pickup, inversion |
| `GrainDelay` | Up to 16 windowed grains read from a two-second line, with jitter, transposition and a feedback path through a tanh | Rate, length, transpose, feedback, delay, jitter, tone, spread |

References here are from memory, except those the Design already cites. Read
each before relying on it, and say in the file what was used.

### 5.3 The effect host

`SoundEffects` is a component beside an `AudioSource`, implementing
`IAudioEffect`: a chain of four effect slots, then the limiter and the
safety stage.

- It has patches, presets, a panel and an Inspector as an instrument has.
  Its patches name the instrument `Effects`.
- The part of `SynthGeneratorBase` that is not about generating (the direct
  path, streams, reports, monitor, patch interface) moves to a base that
  both share. `SynthControlCore` and `SynthRealtimeCore` are used as they
  are.
- A slot that is off, or a component whose slots are all off, returns its
  input sample for sample.
- Offline, an `EffectRenderer` runs the same chain over an array, for tests
  and bounces.

### 5.4 The bus

```mermaid
flowchart LR
    subgraph S1["AudioSource 1"]
        G1[Instrument] --> E1[SoundSend]
    end
    subgraph S2["AudioSource 2"]
        G2[Clip] --> E2[SoundSend]
    end
    E1 --> OUT[Unity's mix]
    E2 --> OUT
    E1 -. "level" .-> B1[(buffer 1)]
    E2 -. "level" .-> B2[(buffer 2)]
    B1 --> BUS["SoundBus<br/>sum, effect chain, limiter"]
    B2 --> BUS
    BUS --> OUT
```

- `SoundSend` is an effect component. It passes its input on unchanged and
  copies it, times a level, into a buffer of its own. Each sender has its
  own buffer, stamped with its block, so no two write the same memory
  whatever threads Unity uses.
- `SoundBus` sums the buffers and runs a chain of four effects.
- The send level can fall with distance along a curve of its own, computed
  on the main thread, so that a far source is more reverberant than a near
  one.
- **How the bus sounds is decided by M1.** A *root output*, if it hears the
  current block and obeys the listener's volume. Otherwise a *generator* on
  its own 2D `AudioSource`, which reuses the whole host and may hear a
  source one block late (5.3 ms), which is less than most reverbs'
  pre-delay.
- A source that goes away, or a buffer whose stamp is old, counts as
  silence.

### 5.5 The semi-modular instrument

```mermaid
flowchart LR
    subgraph note["Per note (8 notes, 9 slots)"]
        direction LR
        A[Source A] --> A1[Insert] --> A2[Insert] --> PA["Amp, pan"]
        B[Source B] --> B1[Insert] --> B2[Insert] --> PB["Amp, pan"]
        C[Source C] --> C1[Insert] --> C2[Insert] --> PC["Amp, pan"]
        A -. "cross" .-> B
        A -. "cross" .-> C
        B -. "cross" .-> C
        PA & PB & PC --> N1["Note slot 1<br/>stereo"] --> N2["Note slot 2<br/>stereo"]
    end
    N2 --> SUM[Sum of notes] --> O1[Output slot 1] --> O2[Output slot 2] --> O3[Output slot 3] --> M["Master gain, limiter"]
```

**Sources** (mono, up to four unison copies where marked *):

| Source | How it works |
| --- | --- |
| `Wave`* | The wavetable oscillator with its position and warps |
| `Double`* | Two of them, with a balance and an interval |
| `Fm`* | One table oscillator whose phase a second modulates. The table level is raised for the sidebands, as phase 5's M7 does |
| `Ring`* | Two multiplied, with the level raised for the sum |
| `Cascade` | Two to six copies of the wave at whole multiples of its frequency, each quieter by an amount. Each copy reads its own band-limited level, so it adds no aliasing |
| `CycleGrains` | Two to eight overlapping windowed grains of the wave, restarted at the note's period and read at a frequency of their own: a formant that stays put while the pitch moves |
| `Noise` | `NoiseColour`, and velvet noise (sparse impulses) |
| `Sample` | A short sample, looped or not, tuned to the note |
| `Grains` | Up to 16 grains of a sample. Time can stand still, so that a moment is held for as long as the note |

**Inserts:** `Filter` (the state variable filter's six responses),
`Ladder`, `Drive`, `Comb` (with damping), `LoopFilter` (low-pass or all-pass
with a feedback loop that holds nothing, a shaper, a shift or a ring
modulation), `RingMod`, `FreqShift` (a Hilbert pair of all-pass chains),
`Shaper` (drive and fold at twice the rate, crush), `TableShaper` (a table's
frame as the curve, at twice the rate) and `Phaser` (one side of the
effect's).

**Samples** follow the wavetables: a scripted importer reads a WAV beside a
small recipe (root note, loop), builds half-band levels so that a sample
played high does not alias, and a store keeps one native copy per asset.

**Envelopes.** Eight, of up to 64 points. The first three are the
amplitudes of A, B and C, so a note can move from one channel to another
over a minute.

- The points are a *shape* in native memory, not parameters. The main thread
  writes a shape into a free cell of a small bank, then sends one event that
  names the cell. A cell is reused only when the audio thread has said that
  it reads another. This is the rule of the wavetable bank.
- A shape is in seconds or beats, with a sustain, a loop, or a retrigger at
  a tempo division.
- The time or the level of a point can follow one macro.
- `BreakpointEnvelope`'s arithmetic is shared by reading points through a
  pointer. The eight-point form keeps its output, bit for bit.
- A patch file gains an optional list `envelopes`. Earlier files load as
  before.

**Modulation.** Twenty-four routes of source, scaling source, destination
and amount. Four modulators (LFO or steps) and eight macros. The
destinations, all with per-voice offsets and absolute values:

| Destinations | Count |
| --- | --- |
| Four cells of three sources | 12 |
| Three cells of six inserts and two note slots | 24 |
| Level and pan of each channel | 6 |
| Rate of each modulator | 4 |
| Pitch and level of the note | 2 |
| Six stage factors, on every envelope of the note at once | 6 |
| **Total**, of 63 possible | **54** |

Output slots are shared by the notes, so only macros, the mod wheel and
free modulators reach their cells.

**Parameters**, about 370, under the 512 that half of the event queue holds.
A stored cell is named by its slot and its meaning (`A1.Cutoff`), not its
number, so a module can gain cells. A patch sets the module types first. The
generator's `ParamTable` is made again when a type changes, and says so,
which the panel listens to. Phase 9 needs the same.

### 5.6 The panel

Generated, as the wavetable instrument's, with one new part. The first page
shows the instrument as the diagram above: channels as columns, slots as
boxes with the module's name. Pressing a box opens its cells beside the
diagram, and a drop-down changes its module. The other pages are the
envelopes, modulators, routes, and output.

`BreakpointEditor` learns to show up to 64 points: a horizontal zoom and
scroll, a grid in seconds or beats, and the macro of a point.

### 5.7 Patches and scenes

- **32 factory patches**, in eight categories of four, each with four named
  macros and both note expressions routed. At least ten evolve for longer
  than ten seconds, which is what this architecture is for. The windows,
  phrases and bounces of phase 5 serve again, with one new measure: how far
  the spectrum moves over a held note.
- **12 effect patches**, from a gentle compressor to a frozen grain cloud.
- Scenes, in `Unity/Assets/Scenes/Sound`:

| Scene | Shows |
| --- | --- |
| `EffectBench` | A chain of effects on a music track, a drum stem or one of the instruments, with bypass and presets. The tracks are the shared ones of `Assets/Music` |
| `SemiModularPlay` | The instrument, its panel, a keyboard and the preset walker |

### 5.8 The environments on the bus

`Drift`, `Orbits` and `Storm` are updated by their builders and stay the
same scenes: the same patches, moods, physics and mappings.

- Each gets one `SoundBus`, and each `SoundEmitter` a `SoundSend`.
- **Factory patches are not edited**, since other scenes play them. After a
  mood's patch is applied, the `EnvironmentDirector` turns that emitter's
  own reverb off (`ReverbOn`; `ReverbMix` at 0 on the resonator, which has
  no switch) and sends at the mix the patch asked for. A patch with no
  reverb sends nothing, as today.
- The bus's decay and damping belong to the mood, and ease with its other
  values.
- Turning a reverb off also restores the dry sound that its mix had lowered,
  by up to 3.7 dB at a mix of 0.35. The emitter's level is lowered by as
  much, so the balance of the scene stays.
- The reverb is then stereo and around the listener, where today each is
  summed to mono at its source. This is the main change to expect by ear.
- Choruses and delays stay in the patches: they are part of a voice's
  sound, not of the room.
- Anything else in the three scenes that this phase supersedes is updated in
  the same milestone, and listed in the log.

## 6. Milestones

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | **Baseline.** All Sound assemblies once, windowed and unlocked; the cost card; the cost, level and mood descriptors of the three environments, with a recording of each mood; a check of §4 against the code. Correct this plan where it is wrong |
| M1 | A | **Three spikes**, kept as explicit tests. **S1, effects**: beside a clip and each generator, is the effect before or after volume and spatialisation, how many channels does it get, what happens when the source stops. **S2, the bus**: on which thread and in what order sources run; what a root output hears and obeys. **S3, blocks**: the wavetable instrument's Plain voice made of block modules against the hand-written one. *Stop rule: over 1.5 times the cost, stop and tell the owner, since phase 9 rests on it* |
| M2 | B | **The contract**: slot, catalogue, context, the common tests. The four existing effects as modules, equal to the primitives sample for sample |
| M3 | B | `Compressor`, `Plate`, `Phaser`, `Flanger`, `Echoes`, `CombBank` |
| M4 | B | `Tube`, `Bodies`, `GrainDelay` |
| M5 | C | **The effect host.** The extraction first, alone. Then `SoundEffects`, its patches, its offline renderer |
| M6 | C | **The bus**, in the form M1 chose. `SoundSend`, `SoundBus`, the distance curve |
| M7 | C | The panel and Inspector of the effects, 12 patches, `EffectBench`. **Checkpoint 8a: stop and wait** |
| M8 | D | Sources read from tables: `Wave`, `Double`, `Fm`, `Ring`, `Cascade`, `CycleGrains`, `Noise`. Aliasing measured as phase 5's M3 did |
| M9 | D | The inserts. Samples: importer, store, `Sample` and `Grains` |
| M10 | D | **The voice and the engine**: channels, cross connections, note and output slots, stealing, mono and legato, changes of module while sounding. First golden render |
| M11 | D | Envelopes with their shapes and bank; modulators; routes; offsets, absolute values, stage factors |
| M12 | D | Cost, bounds at every extreme, the golden render frozen |
| M13 | E | **The host**: generator, monitor, held notes across a reset, presets with envelopes, the `ParamTable` that changes |
| M14 | E | The panel, the patch diagram, the longer envelope editor, the Inspector |
| M15 | E | `SemiModularPlay`; the first eight patches; the eight samples |
| M16 | E | All 32 patches, checked and bounced. **Checkpoint 8b: stop and wait** |
| M17 | F | **The environments on the bus** (§5.8): cost, level and descriptors against M0, with old and new recordings side by side. A band that moves only because of the reverb is corrected to its measured value, and the log says so. Then the scene menu and builds with the two new scenes |
| M18 | F | A tutorial, `Tutorials/EffectsAndSharedReverb.md`: an effect on a clip and a reverb shared by three sources, by hand and in code |
| M19 | F | **The close**: three whole runs in a row; the four documents; what is left to the Backlog; a hand-over note for phase 9 with the module costs, S3's figure and every surprise. This plan to `Done/` |

Stages B and C do not depend on D. If the owner wants only the effects
first, the phase can stop after M7 with something whole.

## 7. Targets

On the Mac, compared within one session (Design §10.27).

| Target | Value |
| --- | --- |
| A voice of block modules against the hand-written loop | At most 1.25 times (S3); stop at 1.5 |
| An effect module | At most 100 ns per stereo sample, 0.5 % of a core |
| A chain with everything off | Its input, bit for bit |
| The bus with ten senders | Less than two reverbs |
| Each environment on the bus | Costs no more than at M0 in any mood; its level within 1 dB of M0's; no late event |
| The heaviest factory patch, eight notes | At least 4 times real time (never relaxed; phase 7, D5) |
| A typical patch: three `Double`, two inserts a channel, one note slot, a reverb | At least 8 times. A first guess, corrected at M12 |
| Every slot at its dearest, unison 4 | Recorded, no budget |
| Aliasing of `Fm`, `Ring`, `Cascade`, `CycleGrains` | −60 dB below 10 kHz up to note 84, as the warps |
| `TableShaper` | −60 dB behind a filter, as the drive insert |
| Native memory of an instance | At most 32 MB |
| A change of module while a note sounds | No step above the −60 dB of a 5 ms fade |

## 8. Checks only the owner can make

| When | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D14. **D1** (the order), **D8** (samples) and **D9** (the shared reverb) change the most work |
| Checkpoint 8a (M7) | Play `EffectBench` with each preset. Does each effect sound like what it is called? Is any harsh, dull or useless? |
| Checkpoint 8b (M16) | Play `SemiModularPlay`, and listen to the bounces. Do the long patches stay interesting? Is it clear from the diagram what a patch does? Can you change a module and hear what you expected? |
| M19 | Play `Drift`, `Orbits` and `Storm`. Do their sources now share one space, and is the change slight enough? Judge the phase |

## 9. Risks, and what to cut first

| Risk | Answer |
| --- | --- |
| Effects do not run beside a generator, or run after spatialisation | S1 finds out before anything rests on it. If they do not run, the chain is nested in the generator's host, and the component stays for clips |
| Block modules cost too much | S3 and its stop rule. The usual remedies are a combined module for a common pair and lanes within a module |
| The phase is large: about 30 modules, an instrument, two hosts | Cut in this order: `Bodies`, `CombBank`, `TableShaper`, `CycleGrains`, patches beyond 24. Do not cut the common tests, the bus, the environments' update or the checkpoints |
| Unity changes the effect API | One adapter struct each, as for the generator |
| Feedback in many modules at once | Rule 5, the limiter, and a run of every patch with all macros at full |

## 10. Implementation log

Not started.
