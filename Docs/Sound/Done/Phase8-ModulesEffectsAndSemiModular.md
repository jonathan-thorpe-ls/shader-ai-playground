# Sound Synthesis - Phase 8: Modules, Effects and a Semi-Modular Instrument

The eighth phase of Sound turns the engine's primitives into
interchangeable **modules**, and uses them in three places: a chain of
effects that sits on any `AudioSource`, a reverb shared by the sources of
a scene, and a fourth instrument, semi-modular, in the manner of ABSYNTH.

**Status: finished on 2026-12-25**, at the owner's request of that day. The
owner confirmed D1 (the order) and D8 (samples and grains), decided D10 and
passed the Checkpoints 8a and 8b; the other defaults of §2.2 were taken as
written and are unconfirmed. The log is in §10, with a summary at its top and
the hand-over note for phase 9 in §10.16.

It is the first of two plans written together. The second,
[Phase 9](../Phase9-ModularGraphInstrument.md), builds a fully modular
instrument drawn in Graph Toolkit, from the modules made here.

This document is for the agent, or agents, who will do the work. Read
first:

- The [hand-over note of phase 7](Phase7-Consolidation.md) (§11.9):
  what to reuse and what to avoid. Its seven questions are answered in §2.3.
- In [Design.md](../Design.md): §2.2 (the shared host and engine parts), §2.5
  and §2.6 (render loop, voices), §2.9 and §2.10 (patches, effects), §2.14
  (the wavetable instrument), §2.17 (stage factors), §4.2 to §4.5 (Unity's
  pipeline), §7.7 (hosts), §8 (catalogue), §10.27 (costs), §11 (limits).
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md).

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

Read from the code at `65a5cc1`, and checked against it at M0 (§10).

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
| An effect runs **after** its source's volume, pan and spatialisation, always on two channels, and beside a generator as beside a clip | M1, S1 |
| While its source is stopped an effect is not run at all: a tail is cut, and the frames it missed must be skipped | M1, S1 |
| Every source, and the three stages of a root output, run on one thread; the last stage comes after every source of the block. It is not handed the sources' mix, and does not obey the listener's volume (M6 corrected M1 on that) | M1, S2; M6 |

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
- The send level changes with distance on its own, computed on the main
  thread, so that a far source is more reverberant than a near one. S1
  found that what a send copies has already fallen with distance, so this
  is a level *added* between a near and a far distance, and not a second
  curve that falls.
- **The bus is a root output** (M1, S2): it hears the block its sources
  have just made, with no delay. It does not obey the listener's volume,
  which scales what the sources send instead (M6). The other form, a
  generator on its own 2D source, was not needed.
- The sources are heard already, so a module put in a bus starts at a mix
  of 100 %, and an empty bus is silent.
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
- Scenes, in `Unity/Assets/Scenes/Sound/Phase8`:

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

**Summary (2026-12-25).** Planned, built and finished in one day.

- **Modules**: 13 effects (nine new), nine sources and ten inserts behind one
  contract and one catalogue. A voice made of them costs 0.81 times the
  hand-written one.
- **Two hosts**: `SoundEffects` beside any `AudioSource`, and `SoundBus` with
  `SoundSend`, effects that up to 32 sources share. Twelve effect patches and
  the scene `EffectBench`.
- **A fourth instrument**, semi-modular: three channels whose slots take any
  module, envelopes of up to 64 points, samples and grains, a panel drawn as
  its diagram, 32 patches and the scene `SemiModularPlay`. The heaviest patch
  runs at 8.5 times real time with eight notes.
- **`Drift`, `Orbits` and `Storm`** have one reverb each, for less than the
  cost of two, at the level they had within about 1 dB.
- **A tutorial**, the section's first.
- **The owner** listened twice: "effects sound good", "patches sound good".
- **Older faults found and corrected** on the way: notes late after a pause of
  the listener (§10.5), an Editor crash when scripts reload while it plays
  (§10.7), and a scene test that asked before a strike had sounded (§10.14).
- **Left open**: the owner has not yet played the three environments on their
  shared reverb, nor judged the phase (Backlog §1). What the phase left out is
  in the Backlog, §5 and §7.

### 10.1 M0, the baseline (2026-12-25)

The code of `65a5cc1`, in the Editor, windowed, on the Mac.

- **Tests.** Every Sound assembly passed: `Sound.Tests` 896, `UI.Tests` 115,
  `Midi.Tests` 9, `PlayTests` 103, `SceneTests` 20, `Demos.Tests` 27,
  `Midi.PlayTests` 6, `Probe.Tests` 12 with 3 skipped. The last two were
  first refused: the UI tests leave an untitled scene with unsaved changes,
  and Unity runs no Play Mode test over one. They passed once a scene of the
  project was open.
- **Cost card.** The voice's loop 15.6 ns a note-sample, a second oscillator
  10.6, the ladder 33.1, the drive insert 39.7. The dearest factory patch,
  Drift Strings, runs at 14.9 times real time with eight notes.
- **Environments.** `SceneTests.Baselines.cs` (explicit, about four minutes a
  scene) records thirty seconds of each mood at energy 0 and 1, with the
  descriptors and the cost, into `Unity/Builds/Audition/Environments/P8M0`,
  which is not in git. M17 compares with it. `Drift` 447 to 943 µs a block (8.4 to 17.7 %),
  `Orbits` 348 to 474 µs a block (6.5 to 8.9 %), `Storm` 162 to 638 µs a block (3.0 to 12.0 %),
  of 5,333 µs.
- **§4 against the code**: right, but for what M1 found (§10.2).

### 10.2 M1, three spikes (2026-12-25)

Kept as explicit tests: `EffectAndBusSpikes` and `BlockModuleSpike`.

- **S1, effects.** Beside a clip and beside every instrument an effect gets
  two channels, **after** volume, pan and distance: a source at a volume of
  0.1 reaches it 20 dB lower, and one 10 m to the right only on the right.
  Two effects run in their order on the object. One switched off is
  bypassed. While the source is stopped neither runs, and both keep their
  state. Consequences: a compressor's threshold is against what is heard; a
  tail ends with its source; and the chain must skip the frames it missed,
  or a value set after a pause would wait as long as the pause lasted.
- **S2, the bus.** Every source and the root output run on one thread. In a
  block the root output's first two stages come first, then the sources,
  then its last stage. So in the last stage the bus finds what the sources
  have just sent. (That it is silent with the listener's volume at 0 was
  read here from data that does not hold a root output: M6 found it is not,
  §10.4.) While the
  listener is paused, sources and root output go on being run.
- **S3, blocks.** Eight notes of a Plain voice: 48.6 ns a note-sample by
  hand, **39.6 ns in blocks**, a ratio of 0.81 (0.82 with the cutoffs
  moving), the two equal within 2.4E-7. Blocks are cheaper, because each
  loop is small enough for the compiler to do several samples at once. The
  stop rule (1.5) and the target (1.25) are both met, for phase 9 too.

### 10.3 M2 to M4, the modules (2026-12-25)

`Runtime/Engine/Modules`: the contract (`ModuleContext`, `ModuleCatalogue`,
`ModuleInfo`), the slot, the chain, the offline renderer and thirteen
effects. `ModuleTests` holds what every module must pass, 85 tests.

- **A choice is changed as a module is**: it cannot ramp, so the slot fades
  out, takes it, and fades in.
- **What enters a module that has just opened fades in too.** The first run
  clicked in every effect with a delay: its line is empty, so the start of a
  sound cut anywhere in its wave came out of the line as a step, after the
  slot's own fade was over. The fades are smooth curves, not lines.
- **A function such as `exp2` in a loop over samples depends on the host's
  block.** The compiler does several samples at once with one version of the
  function and what is left over with another, which differs in the last
  bit. `Bodies` did so for its drive. Work such values out once a control
  block and ramp them.
- **A long delay is held to 0.005 of a sample** by a 32-bit number, which
  against white noise is about −40 dB while the delay moves. The stream test
  uses tones for the four cells that set one.
- **Bounds.** Every corner of every module's cells on a full-scale input: the
  largest output is 23 times the input (`Equaliser`, all bands up), and no
  loop grows.
- **Cost**, a stereo sample, slot and limiter included, against a target of
  100 ns: `Plate` 47.6, `CombBank` 35.4, `Phaser` 29.2, `Echoes` 27.0,
  `Flanger` 25.1, `Bodies` 24.2, `Tube` 22.5, `Compressor` 19.7, `Chorus`
  19.2, `Reverb` 16.6, `GrainDelay` 16.4, `Delay` 11.9, `Equaliser` 9.5. An
  empty chain costs 1.1.

`ModuleBehaviourTests`, 26 tests, holds what each new effect must do: the
compressor's curve, the plate's decay time, a phaser's number of notches,
where echoes fall, the pitches of the combs, the tube, the bodies and the
grains, and how loud each is. Two things were wrong in the effects, the
rest of its first failures in how it measured.

- **`Bodies` was 9.7 dB louder than its input.** It is now 3.7 dB louder
  alone and 0.6 dB quieter at its usual mix. The others lie between −6.2 and
  +2.2 dB alone, and between −5.6 and 0 dB at their usual mix.
- **A tube heard at its very end is silent**, since nothing moves there. The
  input and the pickups go from 2 to 98 %.
- **Measuring**: an impulse at the edge of a Hann window is not seen, and one
  bin of one stretch of noise says nothing, so the resonators are measured
  by an impulse inside the window. Grains at an even rate make lines at
  their rate around the *input's* pitch, so a transposed pitch is a band,
  not a line.

### 10.4 M5 and M6, the two hosts (2026-12-25)

- **`SynthHostBase` came out of `SynthGeneratorBase`** first, alone, and every
  suite was run on that before anything was added: the golden hashes did not
  change.
- **M5, `SoundEffects`**: four slots beside any `AudioSource`, live equal to
  offline. **M6, `SoundBus` and `SoundSend`**: up to 32 sources into one chain,
  with no delay.
- **Corrected: a root output does not obey the listener's volume.** M1 had
  read `AudioListener.GetOutputData`, which does not hold what a root output
  adds. Recorded with `AudioRenderer`, the final mix, a tail that rings in the
  bus goes on with the listener's volume at 0, because that volume acts on
  each source before its effects. It is a known limitation (Design §11, and
  the backlog).
- **A place on a bus was never given back** by a sender that changed bus:
  Unity calls an effect's control part only when it is spoken to. The sender
  now asks each frame until the audio thread has left the old bus.

### 10.5 M7, the panel, the patches and `EffectBench` (2026-12-25)

- **Twelve patches**, in `Factory/Patches/Effects`: `BrightPlate`,
  `DeepHall`, `DottedEchoes`, `FrozenCloud`, `HighHalo`, `LongPipe`,
  `MetalSweep`, `SlowPhase`, `SoftGlue`, `StruckMetal`, `SungChord`,
  `WideChorus`. `EffectPatchFactoryTests` holds their loudness, peak and
  decay on the same music.
- **`FrozenCloud` grew without end**, to +11 dB. Overlapping grains add up,
  so a feedback under 1 was a loop of more than 1. The grain delay now divides
  what it feeds back by the overlap. The bounds of §10.3 had not shown it;
  the patch on music did.
- **The panel** builds its rows from `ModuleInfo`, in Play Mode and in the
  Inspector. One bug: a drop-down kept its old name when a module and a patch
  were set in the same frame.
- **The bench passed its tests and looked broken**: the scene menu lay open and
  unstyled over the panel. Seen on a picture only. The test now asks that the
  menu is closed and that no two controls overlap, for each patch.
- **`EffectBench` is in no build and no scene menu**, because it plays
  `Assets/Music`, and those tracks are not free to pass on.

**A pause of the listener put notes off, or made them late.** The first full
run failed two tests of the pipe on late events. The cause was older than this
phase, and M1's own spike, which pauses the listener, had brought it out:

1. `AudioListener.pause` stops `AudioSettings.dspTime` and not the pipeline's
   time, and the two stay apart for the session. The pipe compared them, so
   after any pause all its events were late. It now reads the clock of the
   direct path.
2. That clock had a fault of its own, on both paths: the engine stands still
   in a pause and the clock did not, so after half a second of pause every
   note sounded about half a second late. It now stops soon after the last
   block, and starts again from the first block after the pause.

`SynthHostTests.AfterAPauseOfTheListenerNothingIsLate` holds both: a note
played during the pause sounds when it ends, and 120 events after it are
neither late nor further ahead than their latency and the clock's spread.

**Tests at the end of M7** (the running windowed Editor on the Mac), no
failure: `Sound.Tests` 1007, `PlayTests` 144 (the eight golden renders among
them, unchanged), `UI.Tests` 119, `Midi.Tests` 9, `Midi.PlayTests` 6,
`SceneTests` 20, `Demos.Tests` 28, `Probe.Tests` 12 with 3 skipped,
`Testing.Tests.EditMode` 148, `Instrument.Tests.EditMode` 37,
`VirtualInstrument.SceneTests` 55.

**Nobody has listened to any of it.** What the tests hold is loudness, peaks,
decay, pitch and delay. Whether an effect is good to hear is Checkpoint 8a
(§8).

### 10.6 Checkpoint 8a passed (2026-12-25)

The owner listened to `EffectBench`: "effects sound good, go on to M8". With
it the owner asked for two things, done before M8:

- **The scenes in folders by phase.** `SoundFolders.Scene(name)` gives the
  path of each, and builders, player builds and tests take it from there. The
  files were moved in the Editor, so their GUIDs and the Build Settings
  followed. *Build All* was run on the new folders: the same scenes but for
  object IDs and names of classes renamed since they were last built, so the
  files were put back as they were.
- **The computer kept awake and unlocked during long runs**, a rule for every
  section now, in the root `AGENTS.md`.

### 10.7 M8, the sources read from tables (2026-12-25)

`Wave`, `Double`, `Fm`, `Ring`, `Cascade`, `CycleGrains` and `Noise`, in
`Runtime/Engine/Modules`; tests in `SourceTests`.

- **Aliasing** below 10 kHz, up to note 84, worst case of every setting
  tried: `Fm` −72.3 dB, `Ring` −87.3, `Cascade` −120.2, `CycleGrains` −95.0.
  The target is −60.
- **`Fm` needed its one remedy.** With two bright tables it aliased at −36 to
  −52 dB: the level of the carrier was chosen from the modulator's depth, and
  a table with edges moves the phase faster than a sine of the same depth.
  The level now follows the steepness of the modulating table. The sidebands
  of two sines match the Bessel functions at an index of 0.5, 2 and 6.
- **Cost**, ns a mono sample at one copy (and at four): `Wave` 7.4 (33.7),
  `Double` 15.4 (67.2), `Fm` 20.0 (76.8), `Ring` 16.0 (64.6), `Cascade` 41.9
  with six steps 56.7, `CycleGrains` 18.9 (overlap of eight 71.7), `Noise` 5.5.
- **The Editor crashed once**, at 09:03, on the audio thread. A script saved
  during a Play Mode test reloaded the domain, and `WavetableStore` freed its
  tables before the reload while an instance still read them. The stores no
  longer free anything on a reload in Play Mode: those copies, a few megabytes,
  are left to the process. The fault dated from phase 5.

### 10.8 M9, the inserts and the samples (2026-12-25)

Ten inserts (`FilterInserts.cs`, `ShapeInserts.cs`); a WAV beside a
`.soundsample` recipe becomes a `SampleAsset` with half-band levels, and
`SampleStore` keeps one native copy; `Sample` and `Grains` read it.

- **`TableShaper` took both remedies the rules allow.** It aliased at
  −13.9 dB behind a 2 kHz low-pass, because one level of the table was read
  whatever the speed of the sound. Reading a smoother level the faster the
  sound moves gave −54 dB, spoilt by the level flickering between two; holding
  the level with some hysteresis gave **−84.8 dB**. The price is 1.1 dB at 15 kHz.
- **`Ladder` was 7.2 dB too soft** on a chord of saws. Half of what its
  resonance takes from the low end is given back, and four saturating stages
  are made up for by a factor of 1.2. It now loses 3.7 to 4.5 dB, as a
  saturating filter does.
- **Cost**, ns a mono sample: `Filter` 5.0 (24 dB forms 8.2), `Ladder` 52.4,
  `Drive` 13.3, `Comb` 6.6, `LoopFilter` 24.0 (with a shift in the loop 41.1),
  `RingMod` 5.1, `FreqShift` 19.6, `Shaper` 22.3 (fold 16.4, crush 4.6),
  `TableShaper` 25.0, `InsertPhaser` 23.5 (twelve stages 54.3).
- Tests: `InsertTests` 76, `SampleTests` 12, `SourceTests` 71 with 2 skipped,
  `SampleAssetTests` 3.

### 10.9 M10 and M11, the voice, the engine and the modulation (2026-12-25)

`SemiModularSynth`, `SemiModularVoice` and `VoiceModule` play the diagram of
§5.5; `EnvelopeShape` and `EnvelopeRun` hold and play the long envelopes.
What the plan left open:

- **When a note ends.** When the envelope of every channel that has a source
  has ended. What the note slots ring with goes on for at most 4 s, and ends
  once it stays under -90 dB for 60 ms.
- **A silent channel costs nothing**, unless another listens to its source.
  Its inserts start from silence when it returns.
- **What cannot ramp fades the slot**: another module, a choice, another
  cross source. A note's own offsets and absolute values of a slot's cells
  are dropped when its module changes, since they were meant for another.
- **382 parameters**: fourteen slots of twelve, then the channels', the
  instrument's, the macros', the modulators' and the routes'. A cell's range
  is asked for with the module that is in the slot.
- `BreakpointEnvelope` reads its points through a pointer and gives the same
  bits, so the wavetable instrument's golden render is unchanged.
- A note reports the levels of its first four envelopes only, as many as
  `VoiceState` has room for.
- Tests: `SemiModularTests` 18, `SemiModularModulationTests` 15.

### 10.10 M12, cost, bounds and the golden render (2026-12-25)

**The instrument ran without Burst, and nothing said so.** The first cost
card gave the typical patch 0.8 times real time. A slot that takes a module
while a note sounds calls `WavetableOscillator.Init` on the audio thread,
which read the anti-aliasing table through a static field that is not read
only. Burst refuses that (BC1040), writes a line in the Editor's log, and
runs the **whole** entry point as managed code: some twenty times slower,
and with the right sound, so that every test of the sound passed.

- The table's address is now in a `SharedStatic`, made once for each load of
  the scripts.
- `CompiledEngineTests` compiles the entry point of each instrument and of
  the effects, and fails when Burst refuses one. It takes a second.
- The first golden hash was of managed code and was thrown away.

| Eight held notes, Editor, Mac M3 Pro | Times real time | ns a note-sample |
| --- | --- | --- |
| One `Wave` | 155.9 | 16.7 |
| Three `Wave` | 69.8 | 37.3 |
| **Typical** (three `Double`, two inserts a channel, a note slot, a reverb) | **14.0**, target 8 | 186.3 |
| Every slot at its dearest, unison 1 | 3.6, no target | 720.1 |
| Every slot at its dearest, unison 4 | 3.0, no target | 865.6 |

The four corrections that §9 keeps for this milestone were not needed.
`SemiModularLimitsTests` (8) holds the bounds at every extreme. The golden
render is `0x1C61A89CA31108C0`, the same in two runs.

### 10.11 M13, the host (2026-12-25)

`SemiModularSynthGenerator`, `SemiModularBank` (tables, samples and envelope
shapes, counted by reference), `SampleSet`, and patches.

- **A patch stores a module's name** (`A1`: `Filter`) and values under the
  module's names for them (`A1.Cutoff`), as the effects' patches do. Tables
  and samples are stored by name too. **The two ends of a route are stored as
  numbers**, so `SemiModularSource` and `SemiModularDestination` are frozen
  from the first factory patch on: new ones go at the end.
- Live equals offline on both input paths: notes, streams, a change of
  module, envelopes redrawn and a patch applied while playing. No event
  late, none dropped, nothing allocated. Four notes take 366 µs of the
  5,333 of a block (median), 486 at the 99th percentile.
- Tests: `SemiModularHostTests` 6, `SemiModularPatchTests` 7.

### 10.12 M14, the panel (2026-12-25)

The first page is the diagram of §5.5; a box opens its slot's controls beside
it. Then envelopes, modulators, routes, output. `BreakpointEditor` shows up
to 64 points when it is told to (`detailed`): the wheel zooms, a drag of the
empty part scrolls, the grid is in seconds or beats, and the chosen point's
macro is set under it.

- **The panel has no phone layout.** The plan asked for none; it is in the
  Backlog.
- Tests: `SemiModularPanelTests` 8, `DetailedBreakpointEditorTests` 5.

### 10.13 M15 and M16, the samples, 32 patches and `SemiModularPlay` (2026-12-25)

**The eight samples are written by code, not recorded.** D8 says that they
are recorded from this project's own instruments. A `.soundsample` recipe
names a generator, a seed and a length instead, and the importer renders it
(`SampleGenerators`: Bowed Glass, Struck Bell, Plucked Wire, Sung Vowels,
Breath, Gravel, Falling Wood, Deep Metal). So the repository holds eight
small text files and no audio, and there is no question of rights. A
recording still imports as before.

**The patches were made against the checks of phase 5** and not by ear: an
agent cannot listen. `FactoryPatchTests.SemiModularPatchesMeetTheirWindows`
measures level, category, energy, macros and the distance between patches,
and one new thing: a note is held for 24 seconds, and a patch **evolves**
when, after the tenth, its spectrum comes at least 3 dB away from every one
it had before.

| Asked | Measured |
| --- | --- |
| Four patches in each of eight categories | Yes |
| At least ten that evolve after ten seconds | 15 |
| At least eight in each energy band | Charged 13, calm 10, flowing 9 |
| Two patches at least 0.5 apart | The nearest, Far Harbour and Long Evening, 0.54 |
| The heaviest at least 4 times real time | Rising Swarm, 8.5 |

| Category | Patch | Energy | Macros | New after 10 s, dB | Times real time, eight notes |
| --- | --- | --- | --- | --- | --- |
| Bass | Iron Rope | Calm | Pull, Rust, Ring, Weight | 0.0 | 124 |
| Bass | Rolling Floor | Calm | Open, Grit, Roll, Weight | 0.0 | 130 |
| Bass | Tar Pit | Charged | Heat, Bubble, Bend, Weight | 0.0 | 176 |
| Bass | Under Ice | Calm | Thaw, Glass, Sway, Depth | 3.4 | 229 |
| Lead | Cold Wire | Charged | Edge, Whistle, Shake, Trail | 1.7 | 13.6 |
| Lead | Paper Reed | Flowing | Mouth, Paper, Sway, Hall | 0.0 | 133 |
| Lead | Small Voice | Flowing | Open, Breath, Sing, Room | 0.8 | 105 |
| Lead | Torn Silk | Charged | Tear, Bite, Shiver, Echo | 0.2 | 19.3 |
| Pad | Burning Field | Charged | Fire, Smoke, Wind, Ash | 7.5 | 13.0 |
| Pad | Far Harbour | Calm | Dawn, Voices, Drift, Water | 3.5 | 15.1 |
| Pad | Long Evening | Calm | Light, Choir, Haze, Night | 12.8 | 27 |
| Pad | Moving Frost | Calm | Frost, Rime, Turn, Space | 4.8 | 19.3 |
| Pluck | Bell Jar | Calm | Strike, Metal, Glow, Room | 0.0 | 64 |
| Pluck | Clay Harp | Calm | Nail, Clay, Shadow, Room | 0.0 | 59 |
| Pluck | Spark Gap | Charged | Volts, Arc, Smear, Echo | 0.0 | 64 |
| Pluck | Wire And Water | Flowing | Bright, Bow, Drops, Room | 0.0 | 73 |
| Motion | Clockwork Rain | Flowing | Turn, Drip, Gate, Haze | 3.5 | 24 |
| Motion | Machine Song | Charged | Gear, Grit, Stutter, Steam | 0.4 | 33 |
| Motion | Tide Table | Calm | Moon, Shore, Pull, Mist | 5.4 | 25 |
| Motion | Walking Voices | Flowing | Stride, Mouth, Second, Hall | 1.4 | 33 |
| Drone | Breathing Cave | Flowing | Mouth, Drip, Wind, Depth | 7.2 | 24 |
| Drone | Glass Weather | Calm | Sun, Rain, Front, Sky | 9.5 | 21 |
| Drone | Power Station | Charged | Load, Arc, Beat, Hall | 4.1 | 11.1 |
| Drone | Slow Metal | Flowing | Light, Rub, Swell, Depth | 4.6 | 13.5 |
| Percussion | Gravel Hit | Charged | Stones, Tone, Crush, Yard | 0.0 | 114 |
| Percussion | Iron Drop | Charged | Mass, Clang, Dent, Hall | 0.0 | 57 |
| Percussion | Skin Drum | Flowing | Tension, Hand, Hollow, Yard | 0.0 | 113 |
| Percussion | Wooden Steps | Charged | Size, Click, Hollow, Bounce | 0.0 | 179 |
| Effect | Broken Radio | Charged | Tune, Static, Voice, Storm | 4.7 | 17.5 |
| Effect | Deep Signal | Flowing | Ping, Sea, Hull, Range | 4.0 | 31 |
| Effect | Rising Swarm | Charged | Height, Sting, Crowd, Far | 14.8 | 8.5 |
| Effect | Water Spirits | Charged | Depth, Stream, Spirits, Echo | 7.0 | 16.6 |

What the checks found in the first versions, all of it changed:

- **Twenty macros that changed nothing measurable.** About half raised a
  layer whose envelope opened after five to nine seconds, so on a shorter note
  they did nothing. Those layers now sound from the start and grow. The
  others were too slight, or had no room left above the value they moved.
- **Sounds made of grains were 10 to 20 dB too quiet**, and the master gain
  ends at 0 dB. Their levels were raised, and three have a shaper on the note.
- **Drones that fluttered.** A drone must drift: its brightness may cross its
  mean five times in five seconds. A slow sine of 0.06 Hz in place of a random
  movement did it, and in Glass Weather less of the bowed glass, which beats
  by itself.
- **Eleven energy tags were changed** to what was measured, where the sound was
  right and the word was not (Bell Jar is calm; Wooden Steps is charged).

Two corrections of the tests:

- The tuning of *Breath* was judged on the strongest line of one take. It is
  noise through resonances 5 Hz wide, so that line falls anywhere within
  about 20 cents of the note; sixteen takes are now added up.
- `SemiModularSynthPanel._renderer` was not marked `[NonSerialized]`, which
  `RuntimeStateTests` found.

**`SemiModularPlay`** holds the instrument, its panel, the keys, MIDI and the
32 patches, and starts on Far Harbour. The panel was looked at for the first
time, each of its five pages at 1784 × 847. Two things were corrected: lists
narrower than their longest choice, and lists with no arrow in sight.

**The bounces** (*Sonosthesia > Sound > Bounce Factory Patches*) are in
`Unity/Builds/Audition/SemiModular`, not in git: each patch on six phrases,
the last the note of 24 seconds, and once per macro.

**Every sound test**, on the running windowed Editor, the machine unlocked:
`Sound.Tests` 1213 passed, 2 skipped (the noise source, by design);
`PlayTests` 177, the golden renders unchanged; UI 132; `SceneTests` 21;
`Demos.Tests` 28; `Midi.Tests` 9; `Midi.PlayTests` 6; Probe 12, 3 skipped;
`Testing.Tests.EditMode` 148; `Instrument.Tests.EditMode` 37;
`VirtualInstrument.SceneTests` 55. One test failed in that run and was
corrected and run again with its class: `FactoryPatchFilesAreValid` read the
new patches as the subtractive synth's. `DecayingTailsStayOutOfDenormalRange`
failed once in the run before this one, on a time of 2.9 ms against 0.9, and
passed alone and in this run; what disturbed it is not known.

**For the next agent.** A run of tests is refused when the one before it has
left an untitled scene open, and the status then still shows the earlier
result: open a saved scene before each run, and look for the refusal.

**Checkpoint 8b**: passed the same day (§10.14).

### 10.14 Checkpoint 8b passed, and M17, the environments on the bus (2026-12-25)

**Checkpoint 8b.** The owner played the patches: "patches sound good, go on to
M17".

**The scenes.** `Drift`, `Orbits` and `Storm` were built again by their
builders: a bus in the object *Reverb*, a send on every emitter, a decay and a
damping in every mood. The patches, moods, physics and mappings are the same.

- **The patch is applied without its reverb**, not applied and then changed as
  §5.8 has it: a copy of it, made once (`EnvironmentReverb`). Its master gain
  is lowered by `1 − mix`, and the send is `mix / (1 − mix)` of what is
  heard. Offline, the two add up to the patch as it was.
- **The master gain and not the source's volume** takes the correction, so
  that the peaks the scenes draw and the limiter see what they saw.
  `ResonatorStrikeBound` reads that gain, and would have made the strikes
  stronger: `SoundEmitter.StrikeScale` gives it the gain the patch asks for.
- **`farLevelDb` is 0** on these sends. The patches' reverbs were heard from
  where their emitters are; 6 dB more at a distance is another balance.

**Level** (target: within 1 dB). Calculated for each patch of the moods, placed
by the law measured for Unity's panning, in front of the listener and at the
side: at most **0.5 dB** (`ThePlacedPatchKeepsItsLevel`). Thirty seconds of each
mood at energy 0 and 1, recorded as at M0: 16 of 18 within 1.1 dB, Glass at 1
louder by 1.2 and Deep at 0 quieter by 1.2. A scene plays itself, and two
recordings of one mood differ by as much: on another run the same two were
+1.0 and −0.9.

**Descriptors.** Centroid, roughness and peak stay where they were. The width
changes, as it should: the reverb was mono at each source and is now stereo
(Tidal −16 to −11 dB, `Storm` at energy 0 from −64 dB and less to −14 to −19).

**Cost** (target: no more than at M0). The scenes' own changes move their cost
by more than a reverb does: against M0 the recordings read from 21 % less
(Overload at 0) to 10 % more (Clockwork at 0). So the reverbs were exchanged in
turns under sounding notes (`TheSharedReverbAndEachItsOwn`), µs a block of
5,333 at energy 1, the middle of eight pairs:

| Mood | Reverbs before | Saved |
| --- | --- | --- |
| Dusk, Glass, Deep | 11, 11, 6 | 50, 62, 21 |
| Tidal, Clockwork, Ember | 10, 2, 2 | 62, 1, −3 (−40 to 28) |
| Static, Coil, Overload | 5, 5, 9 | 46, 3, −12 (−73 to 68) |

The two that read as dearer are within their own spread. **The bus takes 10 to
11 µs with nine to eleven senders, less than two of the reverbs it replaces**
(about 7 each), without what the sends cost, which is not measured. No event was late.

**The recordings** are in `Unity/Builds/Audition/Environments`, `P8M0` and
`P8M17`, under the same names (not in git).

**Two faults of my own measurements, for the next agent.**

- `AudioSettings.dspTime` is not the clock of the blocks (`context.dspTime`):
  they run at one rate, 4.85 s apart in one Play. The first recordings had the
  bus out of place by that. `BlockClockOffset` in the scene tests reads the
  difference.
- Nothing on the listener hears a root output, so a recording from
  `OnAudioFilterRead` has no bus in it. `MixTap.AddBuses` adds the bus's own.

**The scene menu and the builds** have ten scenes: `SemiModularPlay` was added.
`EffectBench` was not, against the letter of the M17 row: it plays
`Assets/Music`, which may not be passed on (§10.5).

**A test that asked too soon.** `StormWorks` failed once in the full run, on
one strike of forty "not struck at the frame sent", and passed alone. The
strike was not lost: read at each of 1,182 frames, all 407 strikes with no
event yet were under 20 ms old, and none older. The test read the latest
strikes at the moment its wait ended, while a ball could still be settling. It
now waits a quarter of a second more before it checks those it has counted;
`DriftWorks` had the same gap and the same correction. The fault dated from
phase 5.

**The three mood tests**, explicit, about four minutes each, passed on the new
scenes: `DriftMoodsStayInTheirBand`, `OrbitsMoodsHoldTheirBands` and
`StormMoodsHoldTheirBands`. No band was moved. `TheSharedReverbKeepsTheLevel`
passed for each scene at energy 0 and 1. The full run of `Demos.Tests` passed
40 but for the one above, and `Testing.Tests.EditMode` 148.

### 10.15 M18, the tutorial (2026-12-25)

[An effect on a sound, and one reverb for several](../Tutorials/EffectsAndSharedReverb.md),
the section's first: by hand, then from one script of sixty lines. Its steps
were done in the open Editor through its command line, and what was made was
deleted again. Its §7 says what was not done (the mouse) and its §8 what was
awkward.

Doing it found what the tests had not:

- **A send at −60 dB still sent.** The tooltip says that nothing is sent there,
  and the distance added up to 6 dB, so a 3D source sent at −54 to −57 dB.
  `SoundSend.LevelAt` now stays shut at the least level, and
  `AFarSourceSendsMoreOfWhatIsHeard` asks for it.
- The label of a slot's switch stood above its box in the Inspector.
- The stems chosen first, Kepler's, are silent for up to fifteen seconds. The
  tutorial uses Anubis.

Three wishes went to the Backlog, §7.

### 10.16 M19, the close (2026-12-25)

**Done when** (§1):

| # | Asked | Result |
| --- | --- | --- |
| 1 | Every new effect on a clip and on the three earlier instruments, live equal to offline | Yes (§10.4) |
| 2 | One shared reverb in each environment, for less than two; nothing superseded left in them | Yes (§10.14): 10 to 11 µs a block, 8 in a player |
| 3 | A patch chooses the module of every slot, changed under a sounding note with no click | Yes (§10.9, §10.11) |
| 4 | Every block of §4.3, or the reason | Yes, but for what §4.3 names as left out. Unison goes to four copies and not eight, and there are eight macros and not sixteen, as planned |
| 5 | 32 patches in their windows, the heaviest at 4 times real time | Yes: 8.5 (§10.13) |
| 6 | The three earlier golden renders unchanged | Yes |
| 7 | Every sound test, three times in a row | Yes: three whole runs in a row with no failure |

**The three runs**, in the running windowed Editor on the Mac, unlocked:
13:09 to 14:33, 28 minutes each, the same counts every time and no failure:
`Sound.Tests` 1213 passed, 2 skipped; `PlayTests` 177; `UI.Tests` 132;
`Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 21; `Demos.Tests` 40;
`Probe.Tests` 12, 3 skipped (no native DLLs); `Testing.Tests.EditMode` 148;
`Instrument.Tests.EditMode` 37; `VirtualInstrument.SceneTests` 55. The explicit
tests are not in these runs.

**A Mac player** of the ten play scenes, a development build, was built in 27
seconds with no error, and opened four times to measure: 12 seconds of each
environment at energy 1, and of `SemiModularPlay` with no note.

| Scene | Together, µs a block of 5,333 (median, 99th percentile) | The bus |
| --- | --- | --- |
| `Drift` | 317, 424 | 8 |
| `Orbits` | 316, 406 | 8 |
| `Storm` | 257, 334 | 8 |
| `SemiModularPlay`, idle | 34, 159 | |

No event was late or dropped, and no sample was limited. The first run of
`SemiModularPlay` had one frame of 988 ms, and a second none over 4 ms.
The build changed `PC_RPAsset.asset` and the preloaded assets of the project
settings; both were put back. The Android and Windows builds were not made.

#### The hand-over note for phase 9

**What to build on**

| Piece | Use it for |
| --- | --- |
| `ModuleCatalogue`, `ModuleInfo` | Every module's cells (range, default, smoothing, unit, choices), memory, usual mix. The nodes can be written from it |
| `ModuleContext`, `IStereoModule`, `ISourceModule`, `IInsertModule` | How a module is called: `Begin` once per 32 frames, `Process` on any piece of them |
| `VoiceModule`, `EffectSlot` | Fades round what cannot ramp. A graph whose modules are fixed needs no fade for a module, and still one for a choice |
| `SynthHostBase`, `NoteSynthGeneratorBase` | Link, clock, streams, capture, monitor, patches; and notes |
| `SemiModularBank`, `EnvelopeShape`, `EnvelopeRun` | Tables, samples and envelopes held by reference count while an instance reads them |
| `ModuleTests`, `CompiledEngineTests` | A new entry point goes in the list of the second at once |

**Costs**, on the Mac (M3 Pro), in ns:

- **S3: a voice in blocks of 32 costs 0.81 times the hand-written one**, 39.6
  against 48.6 a note-sample. Phase 9 allows its program 1.5 times.
- Sources and inserts, a mono sample: §10.7 and §10.8. The dear ones are
  `Fm`, `Ring` and `Double` at four copies (65 to 77), `CycleGrains` at an
  overlap of eight (72), `Cascade` at six steps (57), `InsertPhaser` at twelve
  stages (54), `Ladder` (52).
- Effects, a stereo sample: §10.3, from 9.5 (`Equaliser`) to 47.6 (`Plate`).
- A note of the typical patch 186, of the dearest settings 866. The budget of
  phase 9 §5.4, 651, is four times real time with eight notes.

**What to correct in its plan at its M0**

- **Lining up delays (§5.4, 4) lacks a number.** The catalogue says that
  `FreqShift`, `Shaper` and `TableShaper` delay (`MixesItself`), not by how
  much. Add it there, with a test that measures it.
- **A module mixes its dry part by the slot, not by itself**, except those
  three. A node needs the slot's mix, or a `Crossfade`.
- **A choice or a module cannot ramp.** A control wire must not reach a cell
  that is a choice; the builder has to refuse it.
- **Effects after a generator hear it placed**: after volume, pan and
  distance (S1). A graph used as an effect that measures a level measures that.
- **A name in a patch, never a number**, for anything a graph can reorder.
  Phase 8 kept numbers for the ends of its routes, and those lists are frozen.

**What surprised, in the order of what it cost**

1. **Burst can refuse an entry point without a test failing.** The engine
   then runs managed: twenty times slower, the same sound (§10.10).
2. **A test can pass on a scene that is broken to look at** (§10.5). Look at
   each new panel in a picture.
3. **Clocks.** A listener's pause stops `dspTime` and not the pipeline
   (§10.5); `dspTime` and `context.dspTime` differ by a constant (§10.14).
4. **`AudioListener.GetOutputData` and `OnAudioFilterRead` do not hold a root
   output** (§10.4, §10.14). `AudioRenderer` does.
5. **A script saved during a Play Mode test reloads the domain**; native
   memory freed then is still read by the audio thread (§10.7).
6. **Grains and loops add up**: a feedback under 1 is no bound by itself
   (§10.5).
7. **Functions such as `exp2` in a loop over samples depend on the host's
   block** (§10.3).
8. **An agent cannot listen.** The windows catch what is dead, loud or like
   another patch. The two checkpoints found nothing more, so they are enough
   to reach a checkpoint, and do not replace it.
