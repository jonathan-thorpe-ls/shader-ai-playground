# Sound Synthesis - Phase 7: Consolidation

The seventh phase of Sound: every known issue is looked
into, improved where a reasonable effort improves it, and then
**settled**. Its status is written down, its target is corrected if the
work shows that the target was wrong, and it leaves the
[Backlog](../Backlog.md). The phase adds no instrument and no scene.

**Status: finished on 2026-12-25.** Written on 2026-12-24 at the owner's
request. The owner answered the questions of §2.3 and confirmed the
defaults of §2.2 (D1 to D13) the same day, asked for the phase to
start, and passed its play checkpoint (§11.8). The log is in §11, with a
summary at its top.

It prepares the phase after it, which explores modular instruments,
graphs and an instrument in the manner of ABSYNTH. That phase should
start from an engine whose limits are known numbers and from a backlog
that holds only things worth building.

This document is written for the agent, or agents, who will do the work.
Read these first:

- [Backlog.md](../Backlog.md), whole: this plan settles most of it and does
  not repeat the detail of each item.
- In [Design.md](../Design.md): §2.6 (voices), §2.11 (modulation and
  offsets), §2.13 (the resonator), §2.14 (the wavetable instrument),
  §2.17 (per-note shape), §10.17 to §10.20 (its costs and aliasing),
  §10.25 (the costs on the Mac) and §11 (known limitations).
- [Demos.md](../Demos.md) §15: the tests and what each covers.
- The root [AGENTS.md](../../../AGENTS.md) and
  [Unity/AGENTS.md](../../../Unity/AGENTS.md): the rules of the repository
  and of the Unity project, and how tests are run.

## Contents

1. [What phase 7 delivers](#1-what-phase-7-delivers)
2. [Decisions](#2-decisions)
3. [Rules](#3-rules)
4. [Starting point](#4-starting-point)
5. [How an item is settled](#5-how-an-item-is-settled)
6. [Targets to correct](#6-targets-to-correct)
7. [The ledger](#7-the-ledger)
8. [Milestones](#8-milestones)
9. [Checks only the owner can make](#9-checks-only-the-owner-can-make)
10. [Working method and hand-over](#10-working-method-and-hand-over)
11. [Implementation log](#11-implementation-log)

## 1. What phase 7 delivers

| Stage | Deliverable | Milestones |
| --- | --- | --- |
| A | A baseline on the Mac; the owner's checks, the old decisions and the stale items closed; the factory assets in the sound package and four types renamed | M0, M1 |
| B | The host's known faults fixed; tests whose failures mean something | M2, M3 |
| C | The unfinished parts of the panels; the small fixes | M4 |
| D | The cost of the wavetable voice reduced where it can be, and its budgets corrected | M5 |
| E | The sound quality items tried, and their targets corrected | M6 |
| F | A play checkpoint if anything sounds different; a hand-over note for the next phase; the close | M7 to M9 |

**Done when:**

1. Every item of the ledger (§7) has an outcome of §5 in the log, with
   the measurement or the reason behind it.
2. The Backlog holds no issue that was known when the phase began. What
   is left is the next phase, features and ideas, and the few rows that
   only the owner can answer.
3. Every limitation that was accepted is in [Design](../Design.md) §11,
   with its number, what was tried, and what would reopen it.
4. Every target in §6 has a final value that the engine meets, held by a
   test where a test can hold it.
5. Sound's test assemblies pass three times in a row, whole, in the
   windowed Editor on the Mac. A test that cannot run in some condition
   (a headless Editor, no focus) says so and is skipped there.
6. The factory patches and scenes sound as they did when the owner
   approved them, or the owner has heard the difference and accepted it.
7. A hand-over note gives the next phase the cost of each building
   block, what can be reused, and what to avoid.

**Not in phase 7**, and not to be started: the semi-modular instrument
or any part of a graph; new effects, filters, patches or scenes; the
bridge to Control Signals; XR; an Android or standalone headset
campaign; any change to a package of another section.

## 2. Decisions

### 2.1 Taken by the owner on 2026-12-24

| Question | Decision |
| --- | --- |
| What the next phase is | A consolidation phase: treat the known issues of the Backlog, investigate them and try to improve them |
| How long to work on an issue | A reasonable effort. Then its status is logged and it leaves the Backlog |
| What happens to a target that is not met | It is relaxed to take the limitation into account |
| The state of the synth | The owner has tested the current synth and is satisfied with the results |
| What follows | A phase that explores modular instruments, graphs and an ABSYNTH-like synth |

### 2.2 Proposed by the planner; confirmed by the owner on 2026-12-24

| # | Question | Default |
| --- | --- | --- |
| D1 | The phase's number | 7. The modular phase takes the next number when its plan is written |
| D2 | A "reasonable effort" | At most **two different remedies** per item, each measured before and after. If neither meets the target, the better one is kept (or none), and the item is settled. A third remedy needs the owner's word |
| D3 | What "satisfied" closes | Every listening and feel check of Backlog §1, and the confirmation of the defaults of phases 2 to 5. That includes those on a phone and with a MIDI keyboard (O4). Three are closed as **not verified**, in Design §11: a change of audio device while playing, the total latency by loopback, and pressure from a pen or a screen that measures force |
| D4 | The sound of what exists | It stays. The golden renders hold, except for **one** change of hash per instrument, taken only for changes this plan names (M5, M6). A change at the level of rounding (at most −110 dBFS of difference) needs no listening. Anything larger is heard by the owner at M7 before it is kept |
| D5 | What is never relaxed | No allocation and no wait on the audio thread; the limiter's ceiling; live output equal to the offline render; no late event in an unlocked, idle Editor; and the heaviest **factory** patch at eight notes at least 4 times real time on the Mac, a quarter of a core. If one of these cannot be met, the agent stops and tells the owner |
| D6 | The reference machine | The Mac. The Windows figures stay in Design §10 as history. They are taken again only if the owner is on the Windows machine for XR |
| D7 | The Worst configuration | It becomes a recorded ceiling, not a budget. No factory patch comes near it (§4). The budget that replaces it is that of the heaviest factory patch |
| D8 | `Drift` and its Calm band | The scene keeps its sound. The band was made for single patches, so `Drift` gets a band of its own from its measured mix |
| D9 | The three earlier patches outside the level windows (Noise Pluck, Pulse Lead, Bronze Plate) | They keep their sound. Each gets a window of its own in the test in place of the present exemption |
| D10 | Strikes in step with a resonator's mode | The strict bound stays, and `Storm`'s plates stay quiet |
| D11 | Android | No device campaign. The owner has tried the synth on a phone (O4), but its cost and latency there have no figures: that becomes a limitation in Design §11, and the related items leave the Backlog |
| D12 | The C++ comparison kernels | Closed. They use x86 instructions and Windows builds, and the question they answered (Burst or C++) was settled in phase 2. They stay in the repository as they are, and their tests say why they are skipped |
| D13 | When items leave the Backlog | When each is settled, in the milestone that settles it, not when this plan is written. Until then the Backlog keeps the detail this plan refers to |

### 2.3 Answered by the owner on 2026-12-24

The four questions of the first draft, each answered yes:

| # | Question | Answer | What it means here |
| --- | --- | --- | --- |
| O1 | May the golden hashes change once, for the speed and quality work? | Yes | One new hash per instrument, for the changes of M5 and M6 only. A difference beyond rounding is still heard at M7 before it is kept (D4) |
| O2 | Do the factory wavetables and patches move into the sound package? | Yes | Done in M1 (§7.8) |
| O3 | May four types be renamed? | Yes | Done in M1 (§7.8). The new names are the planner's |
| O4 | Did the owner's testing include a phone or a MIDI keyboard? | Yes | Read as both. Those checks are recorded as passed. If only one was tried, the owner says which |

## 3. Rules

1. **Work only on** the three packages `com.sonosthesia.sound`,
   `com.sonosthesia.sound.midi` and `com.sonosthesia.sound.ui`, the
   sound section's folders under `Unity/Assets`, `Docs/Sound`, and the
   lines about this section in the two `AGENTS.md` files. The move and
   the renames (§7.8) alone go beyond this: they change paths and type
   names in other sections' files, and nothing else there.
2. **Look before fixing.** Reproduce an issue on the Mac first. Many
   items were written on another machine, some of them eleven days ago
   and several phases back. One that no longer happens is settled as
   *gone*, with the run that shows it.
3. **Measure, then decide.** No target moves without a figure taken
   after the effort of D2. Never relax a target first and measure after.
4. **A relaxed target is written where it is used**: the test, the
   Design section that stated it, and §6 of this plan.
5. **One Editor.** Virtual Instrument Phase 3 and XR Interaction Phase 1
   are in progress in the same project. Never start a second Editor.
   Take cost and timing figures only while nobody else uses it.
6. **Other sections play this engine.** After M1, M2, M5 and M6 run the
   tests of `com.sonosthesia.instrument`, Virtual Instrument's and
   Reactive Geometry's scenes, and XR Interaction's, beside Sound's own.
7. **Nothing allocates on the audio thread**, nothing there waits, and
   the clamp, the guard and the limiter stay in every host.
8. **Write only what an item needs.** A block that only the modular
   instrument would use belongs to its phase.
9. **Git.** Work on `dev`. Commit or push only when asked.
10. **Documents with the work.** An item is settled when Backlog,
    Design and the log say the same thing.

## 4. Starting point

On 2026-12-24. This was read from the code and the documents. No test or
measurement was run for this plan.

| What | State |
| --- | --- |
| The Backlog | 37 checks for the owner, 13 decisions, 17 items in bands P1 and P2, 36 small fixes, and features and ideas |
| Tests, 2026-12-23, on the Mac | `Sound.Tests` 890 passed; `PlayTests` 92 of 93 (`ClockIsMonotonic`, 3 late events); `SceneTests` 19 of 20 (`WavetablePlayWorks`, Game view nearly square); `Demos.Tests` 26 of 27 (`OrbitsWorks`, late events, passes alone); UI 113; MIDI 9 and 6; Probe 12, 3 skipped |
| The engine's structure | The code health work of 2026-12-23 drew the shared parts out of the instruments (`EffectRack`, `ParameterBlock`, `NoteSlot`, `EngineLimits`, `ParamTable`). A fourth instrument starts from them |

Four facts change how old items read:

- **The wavetable budgets were missed on Windows, not on the Mac.** All
  of Backlog item 30 is Windows figures, taken with the machine locked.
  Phase 6 measured the Plain configuration on the Mac at 65.9 ns per
  note-sample. That is 39.5 times real time against a budget of 25, so
  Plain is already met. Typical and Worst have never been measured
  there. If they gain as Plain did (116.5 ns to 65.9), they would give
  about 17 and 3 times against budgets of 15 and 3. That is an estimate;
  M0 measures it.
- **No patch in the project uses what costs or aliases most.** Of the 32
  factory wavetable patches and the 7 of other sections, none uses a
  drive filter, filter FM or a second insert. Three have a drive insert
  (Deep Growl, Gate Storm, Sub Pulse), each after its filters, where
  aliasing measured −67 to −84 dB. Two use four unison parts (Drift
  Strings, Metal Swarm).
- **The golden hashes are not tied to one machine.** They were recorded
  on x64 Windows and pass on the Mac's ARM processor.
- **Some items look done or decided.** For example, instances now start
  with their patch's values set directly (`Initialise`), which may have
  removed the glide from the defaults. M0 checks each.

## 5. How an item is settled

```mermaid
flowchart TD
    A[Item of the ledger] --> B{Still happens<br/>on the Mac?}
    B -- no --> G[Gone]
    B -- yes --> C{Worth an attempt?<br/>the ledger says}
    C -- no --> L[Accepted]
    C -- yes --> D[Remedy 1, measured]
    D --> E{Target met?}
    E -- yes --> F[Fixed]
    E -- no --> H[Remedy 2, measured]
    H --> I{Target met?}
    I -- yes --> F
    I -- no --> J[Improved or Accepted,<br/>target corrected]
```

| Outcome | Meaning | Where it goes |
| --- | --- | --- |
| **Fixed** | The issue no longer happens and a test holds it, where one can | The log; Design where the behaviour is described |
| **Improved** | Better, short of the old target. The target is corrected | The log; the figure in Design §10; the limitation in §11 |
| **Accepted** | Not improved, or not worth an attempt. The target is corrected or dropped | The log; Design §11, with what would reopen it |
| **Gone** | Not reproduced, already fixed, or out of date | The log, with the run or the line of code |
| **Moved** | It is a feature, a part of the next phase, or another section's | The Backlog's features, the hand-over note, or that section's backlog |

Every outcome removes the item from the Backlog as an issue. Its row in
the log has five parts: the item, what was tried, the figures before and
after, the outcome, and the new target if there is one.

An accepted limitation is not proposed again as work unless its
condition is met: a patch that needs it, a complaint by ear, or a new
platform.

## 6. Targets to correct

The last column is where the work starts, not its result. The final
value is set after the effort of D2, by one rule: **the worst of three
runs after the work, with a quarter of margin**, unless the row says
otherwise. A target that is already met is not relaxed.

| Target | Today | Last measured | Starting proposal |
| --- | --- | --- | --- |
| Wavetable, Plain | 25 × real time | 22.4 × Windows, 39.5 × Mac | Keep 25 |
| Wavetable, Typical | 15 × | 9.5 × Windows; Mac not measured | Keep 15 if M0 meets it on the Mac, else the rule |
| Wavetable, Worst | 3 × | 1.7 × Windows; Mac not measured | No budget; recorded ceiling, above real time (D7) |
| Heaviest factory patch, eight notes | None | Not measured | New: at least 4 × (D5) |
| Speed tests of the subtractive synth | 20 ×, wall clock, in the normal run | 15 to 37 × on one Windows machine from day to day | A guard against a regression, not a budget: against a reference render timed in the same run, best of interleaved rounds |
| Cost of the cutoff ramp | Under 10 % | Passes, or 11 to 17 % in a full run | Timed as `NoteCostTests` does; then the rule |
| Reverb tail | At most 2 slow chunks of 120, managed code | 3 to 8 now and then | The same limit, timed through Burst |
| Anti-aliasing of the shapers | 20 dB gained | 12 dB below 10 kHz, 6 dB up to 20 kHz | 12 and 6 dB, unless M6 does better |
| Drive insert on an open mix | None stated | −32 to −54 dB | −60 dB behind the filters; none on an open mix, unless M6 does better |
| Warps | −60 dB up to note 84 | Met; `Sync` aliases at full level at note 108 | Keep. No target above note 84 |
| Comb tuning | Within a cent, first peak | Met; fourth peak 18 cents sharp at heavy damping | Keep for the first peak; the others are recorded |
| Smoothness of streams at 60 Hz | −40 dB residual | −33.8 dB on a resonant cutoff over two octaves at 2 Hz | −33 dB for that signal, −40 dB for the others |
| `Drift`'s mix | Calm: centroid at most 1,500 Hz, roughness under 0.01 | 176 to 3,270 Hz, 0.012 to 0.085 | A band of the scene: at most 3,600 Hz and 0.10 (D8) |
| Level windows of three earlier patches | Exempt | Noise Pluck −38.2 dB RMS; Pulse Lead DC −0.027; Bronze Plate peak −22.3 dBFS | −40 dB; 0.035; −24 dBFS (D9) |
| Rendered frames in `SixVoicesStreamedLiveEqualOffline` | Over 200 | 182 to 200 when it failed | Half of what the run's length allows at 60 frames a second: 150 |
| Full ring in the churn test | 0 | 3 to 28 | 0 outside a reset. During one, no more than the longest gap between drains explains |
| Input to engine | 8 ms MIDI, 8 to 25 ms keyboards | Met | Keep. The keyboards' frame of jitter is a limitation |

## 7. The ledger

Every issue of the Backlog, with the first step and the outcome
expected. An expected outcome is a guess: the work decides. Numbers are
the Backlog's own. The small fixes of its §7, which have none, are F1 to
F36 in the order they stand there.

### 7.1 Host and engine faults (M2)

| Item | First step, then the remedies | Expected |
| --- | --- | --- |
| 37: a released note's streams are forgotten too early | A test that releases a note with a long release factor and streams to it afterwards. Remedy 1: remember a released note until no published voice slot carries its identifier, which also covers a release changed by a route or an absolute value. Remedy 2: multiply the time by the release factor sent. **First to do: Virtual Instrument's long tails meet it** | Fixed |
| F34: resonator contacts are lost on an audio reset | Send held contacts again to the new instance, as `RestartHeldNotes` does for notes | Fixed |
| F30: the thread ring fills during churn | Log the longest gap between drains across a disable, a reset and a stop. If a reset simply lasts over a second, 1,024 events at 1 kHz must overflow and the test's demand is wrong | Accepted, test corrected |
| 20: what the direct path assumes | The Mac is ARM with a weak memory order, so `DirectPathTests` passing there answers half of the item. Run the two-minute churn on it. Read again what Unity documents about `Dispose` | Gone for the memory order; the `Dispose` order accepted |
| F15: a patch glides from the defaults at the first frame | Render the first 20 ms of a new instance. If only events sent at frame 0 still glide, that is how smoothing works | Gone, or accepted |
| F33: `SynthPresets` misses changes in Edit Mode before its library is read | Subscribe when the panel or the Inspector binds | Fixed |
| F3: no test that the phase 6 calls allocate nothing | Write it, with `AllocationMeter` | Fixed |
| Stage factors read envelopes one update late; the resonator and `SynthState` have none | No attempt: 0.67 ms, and nothing needs the others | Accepted |

### 7.2 Tests and measuring (M3)

| Item | First step, then the remedies | Expected |
| --- | --- | --- |
| Late events in `ClockIsMonotonic`, `OrbitsWorks`, `StormWorks`; F8 | One cause or several: log the main thread's longest frame beside each late event. Then double the margin in tests that are not about the margin, as `SixVoicesStreamedLiveEqualOffline` already does | Fixed |
| 34, F36: `SixVoicesStreamedLiveEqualOffline` short of frames | The bound follows the run's length (§6) | Fixed |
| 18, F29: speed and timing tests that fail by the machine's state | §6. Budgets become explicit `SoundPerformance` tests, and the normal run keeps a relative guard | Fixed |
| 35: `Drift` outside the Calm band | A band of the scene (D8), held by its explicit test | Accepted |
| 32: earlier patches outside the windows | Windows of their own (D9). Find where Pulse Lead's DC comes from: its pulse width of 0.28 is the likely cause, and DC matters to a shaper or a feedback path in a modular patch | Accepted; the cause goes in the hand-over |
| F1: `WavetablePlayWorks` in a square Game view | Give the test a size | Fixed |
| F4, F35: tests that cannot pass in a headless or unfocused Editor | Skip there, with the reason. Drive `KeyboardSynthInput` without an Input System device where that is enough | Fixed |
| F7: late events not asserted in the monitored run | Its comment already explains why: the Profiler delays the sends | Gone |
| F20: stereo capture read while recording | Fixed in phase 2 | Gone |
| 22: measurements owed by phase 3 | The three whole `PlayTests` runs of M0 replace them, with one five-minute `SynthMeasurement` on `SynthPlay` | Fixed |
| F13: golden hashes tied to a machine | Correct the comment (§4) | Gone |
| F14, F23, F25: culture, UTC file names, a summary line lost | Invariant numbers, local time, each figure logged as it is computed | Fixed |
| F12, F27, F28: the C++ kernels | D12 | Accepted |
| 15, and the decision on keeping the display on | Windows' display-off state. Not a question on the Mac | Accepted |

### 7.3 Panels and small things (M4)

| Item | First step, then the remedies | Expected |
| --- | --- | --- |
| 27: an Inspector for the resonator | The generated panel, from the three-line layout that a test already has | Fixed |
| 31: live envelope level and playing step | Publish both for the newest voice, and measure the audio thread's cost. The modular instrument's envelope editor will want the same | Fixed, or moved to the next phase if it costs more than 1 % |
| F19: a slot to `None` shows a number | A dash | Fixed |
| F9: the keyboard row has no maximum height | A maximum in the style sheet | Fixed |
| F24: parts of the Inspector never seen | Open them, take a capture | Fixed |
| F10, F11: text that vanished after a long session; a touch lifted at the wrong place | Seen once each on Windows. Look once on the Mac | Gone, or accepted |
| F2, F21: a wrong comment; warning CS9084 | Correct the comment; restructure the two `ref` accessors if the warning is still there | Fixed |
| F5: `ShapePlay` is not in the scene menu or the builds | Add it: nine scenes | Fixed |
| F6: `Unity/AGENTS.md` has the Windows commands | Add the Mac's beside them, for every section | Fixed |
| F17: the player starts looking for a headset | It is about XR settings. Tell XR Interaction, which now owns starting XR | Moved |
| F22: builds leave reserialised settings | See whether a Mac build does it. Committing them once touches the whole project, so it is the owner's word | Accepted |
| F18: a line of the phase 2 plan is wrong | `Done/` is a log and is not corrected | Gone |
| `Docs/Sound/Design.new`, an empty file in git | Delete it | Fixed |

### 7.4 Cost (M5)

| Item | First step, then the remedies | Expected |
| --- | --- | --- |
| 30: the wavetable voice misses its budgets | M0's figures first. Then a profile of the **heaviest factory patches**, not of Worst alone. Remedy 1: lanes over the unison parts, in which the filters, inserts and mix run in `float4` and the table reads stay scalar, since NEON has no gather. Remedy 2: a cheaper integral in the drive shaper (a log and an exp per sample today) | Improved, budgets corrected |
| 21: lanes across notes | No attempt. Eight single-voice ladder notes cost about 2 % of a core on the Mac, and notes update on grids of their own | Accepted |

A spike decides whether remedy 1 is worth building: one configuration at
unison 4, against the parts one by one. If it saves less than a quarter,
it is dropped.

### 7.5 Sound quality (M6)

The owner is satisfied with the sound, so this milestone does not re-tune
anything. It answers one question per item: is there a cheap improvement
that also matters to a modular instrument, whose patches will not be as
polite as the factory's?

| Item | First step, then the remedies | Expected |
| --- | --- | --- |
| The shapers' and the inserts' aliasing (two items of Backlog §5) | Remedy 1: the shaper at twice the rate through a half-band pair. Remedy 2: second-order antiderivatives. Measure both with `TypicalAliasing` and the table of Design §10.15. Kept if it gains 20 dB below 10 kHz for at most the shaper's present cost again. **The one that matters most to the next phase** | Improved, or accepted |
| F26: the triangle's aliasing was never measured | Measure it. If it is over −80 dB below 10 kHz up to note 108, the four-sample correction the saw has | Fixed |
| `Sync` above note 84 | Cap the ratio so that the fundamental stays under the limit. It changes only notes above 84 | Fixed, or accepted |
| The comb's higher peaks | No attempt unless Comb Wash or Feedback Choir is measured out of tune on its own phrase | Accepted |
| The wavetable comb's fixed damping | A parameter nobody has needed | Moved to the next phase |
| 23, 25, 26: levels and resonance that step per block; ramps in decibels; the floor of linear ramps | Each waited for the owner to hear it. The owner did not | Accepted |
| The ladder's level against resonance; the duller top octave | The same | Accepted |
| F32: the bar and the plate use the string's mode shapes | No attempt: it would change nine approved patches | Accepted |
| F31: two papers not read | Read them for the modal bank and the scrape exciter. Record what differs; change nothing | Accepted |

### 7.6 The owner's checks and the decisions (M1)

| Item | Settled as |
| --- | --- |
| The listening and feel checks of Backlog §1 | Passed on the owner's word of 2026-12-24 (D3), recorded in one paragraph of Design §13 |
| Those on a phone or with a MIDI keyboard: 3′, 3h, 3i, 3j, 4f, 6, and the touch parts of others | Passed (O4). Design §11 still says that the Android build has not been run: correct it |
| 10 (a change of audio device), and pen or screen pressure in 5d | Not verified, in Design §11 (D3) |
| 9 and F16: total latency, and the device's period | One attempt with no cable: read the output device's latency, safety offset and buffer from CoreAudio, and add them to the engine's 8 ms. An estimate, marked as one. Then accepted |
| 17: measuring on the phone | Accepted (D11) |
| Confirm the defaults of phases 2, 3, 4 and 5 | Confirmed (D3) |
| Target platforms; the frame-rate policy | The Mac first and Windows for XR, as the project is used today. No policy: scenes run at the display's rate |
| `SampleScene.unity` | Moved to the project's housekeeping: it is Unity's template scene, not Sound's |
| How hard the environments may strike | D10 |
| The factory assets' folder; clearer names | Fixed, by §7.8 (O2, O3) |
| The licence of every package | Stays with the owner: it is a question for all sections, and the one decision this phase leaves open |
| The bridge to Control Signals | A feature, not an issue. Moved to the hand-over, as a question for the next plan |
| Free orbits, swinging plates, fewer floor strikes (Backlog §6) | Each was "wanted if the owner finds…". Dropped |

### 7.7 What stays in the Backlog

These are features, and this phase does not judge them: the
graph-defined instrument, the ABSYNTH and MASSIVE tables, the compressor
and plate reverb, the effect and root output hosts, more filters, mono
and legato for the subtractive synth, more destinations for its offsets,
morphing envelopes, friction feedback, the hand in XR, and the other
directions of its §6. M9 sorts them again around the next phase.

### 7.8 The move and the renames (M1)

Both are done right after the baseline, so that all later work uses the
final places and names. Neither may change a sound or a scene's
behaviour: the golden hashes and the patch tests must pass unchanged.

**The move.** Files move with their `.meta` files, so scenes and assets
keep their references.

| From | To |
| --- | --- |
| `Assets/Patches` | `Packages/com.sonosthesia.sound/Factory/Patches` |
| `Assets/Wavetables` | `Packages/com.sonosthesia.sound/Factory/Wavetables` |

- `SoundFolders` holds the new paths. Its scene folder stays under
  `Assets`.
- Some files write the old paths out instead of using `SoundFolders`.
  Four belong to other sections: `GestureVoicesTests` and
  `LiveDelaySpike` (`com.sonosthesia.instrument`),
  `VirtualInstrumentDemoUtility`, and Reactive Geometry's `TouchScenes`.
  Three are in the sound package: `FactoryWavetables`,
  `WavetableGenerators` and `WavetableBuilderTests`. Search again before
  starting, since the other sections are being worked on.
- Patches that belong to a scene of another section stay with that scene.
- Check that saving a user patch, the importer of `.wavetable` files and
  *Bounce Factory Patches* do not depend on the old place.
- Correct the paths in `Unity/AGENTS.md` and in the documents of Sound,
  Virtual Instrument and Reactive Geometry, but not in `Done/`.

**The renames.** The script files are renamed with their `.meta` files.

| Now | Becomes | Why |
| --- | --- | --- |
| `KeyboardSynthInput` | `ComputerKeyboardInput` | It reads the computer's keys |
| `SynthKeyboardInput` | `PianoKeyboardInput` | It is the piano on the screen |
| `SynthTouchSurface` | `SubtractiveTouchSurface` | It plays the subtractive synth only, beside `WavetableTouchSurface` |
| `SynthState` | `NoteSynthState` | It reads either note instrument, beside `ResonatorState` |

`SynthState` is also used by six files of Virtual Instrument: two demo
scripts, a test and three scene builders. `SynthTouchSurface` also names
two UXML files and a test class. Scenes find scripts by GUID, so they
are not rebuilt for this. Open one scene of each section afterwards and
look for a missing script.

Virtual Instrument Phase 3 and XR Interaction Phase 1 are in progress.
Do this step when neither has uncommitted work, and in one change.

## 8. Milestones

| # | Stage | Milestone |
| --- | --- | --- |
| M0 | A | **The baseline.** Sound's test assemblies whole, three times, windowed and unlocked. `ThreeBudgets`, `PlainProfile`, `WorstProfile`, `NoteCostTests`, and the cost of each of the 32 factory patches at eight notes, on the Mac. Save the golden renders and bounce the factory patches, as the reference for D4. Check every ledger item for "still happens" (rule 2). Correct §4, §6 and §7 |
| M1 | A | **Paper, the move and the renames.** Settle §7.6 and everything M0 found gone. The Backlog's §1 and §2 shrink to what is left. Then §7.8, checked by the tests of every section that plays the engine (rule 6) |
| M2 | B | **Faults.** §7.1, item 37 first. A short note for Virtual Instrument on what changed |
| M3 | B | **Tests.** §7.2. Ends with three whole runs in a row (Done when 5) |
| M4 | C | **Panels and small things.** §7.3. Demos updated where a scene changed |
| M5 | D | **Cost.** §7.4: the spike, the remedies, the corrected budgets |
| M6 | E | **Quality.** §7.5, the shapers first |
| M7 | F | **Play checkpoint, only if M5 or M6 changed a sound beyond rounding.** Old and new bounces side by side. Stop and wait for the owner. Otherwise the log says that nothing changed, and the work goes on |
| M8 | F | **The hand-over note for the modular phase** (§10), with every target of §6 at its final value |
| M9 | F | **The close**, by rule 3 of the documentation structure: this plan to `Done/`, the four documents up to date, the Backlog sorted again, `Unity/AGENTS.md` given the new counts |

M2 to M4 do not depend on each other. If time is short, M0 to M3 and M8
serve the next phase best.

## 9. Checks only the owner can make

| From | Check |
| --- | --- |
| Before M0 | Confirm or change D1 to D13. Say that the phase may start |
| M7, if it is needed | Listen to each pair of bounces: is the new one as good as the old |
| M9 | Read the accepted limitations in Design §11: is there one you do not accept |

## 10. Working method and hand-over

- Work the milestones in order, and settle items one at a time. A
  half-settled item is worth less than one settled as accepted.
- When M0 shows that this plan is wrong, correct it and say so in the
  log.
- The hand-over note of M8 is written for whoever plans the modular
  phase. It holds:
  1. **A cost card.** What each building block costs on the Mac in ns
     per note-sample: oscillators, warps, each filter, comb, shapers,
     envelope, modulator, route, each effect. This tells that plan how
     many modules a voice can afford.
  2. **What to reuse**: the shared engine parts of §4, the breakpoint
     envelopes, the generated panel, patches with texts and tags, the
     descriptors, phrases and bounces.
  3. **What to avoid**: the limits found here (aliasing of a shaper on
     an open signal, DC into a feedback path, table reads that do not
     vectorise, streams heard one interval late).
  4. **The questions that plan must answer**: a compiled graph or fixed
     slots with selectable modules; what overhead a graph may add
     (Backlog §5 proposes a factor of 1.5); control rate or audio rate
     between modules; one reverb shared by several emitters; whether it
     meets Control Signals and Control Channels.

## 11. Implementation log

**Summary (2026-12-25).** The phase was planned and built on 2026-12-24
and finished that night. It adds no instrument and no scene.

- **Every item is settled**: fixed, improved, accepted with its target
  corrected, gone, or moved to the section it belongs to. The Backlog
  holds no known issue of the engine. What was accepted is listed in
  Design §11.
- **Late events had two causes, both in the host, and both are fixed.** A
  block took fewer events than a patch holds (§11.4, M3), and an event
  sent after a pause in its frame kept the time of the frame's start
  (§11.10). They were behind the live tests that failed now and then.
- **Sounds changed, on the owner's word**: the shapers of the inserts run
  at twice the rate, `Sync` is capped and the triangle is cleaner. The
  wavetable's golden hash was recorded once.
- **Costs are known.** The heaviest factory patch plays eight notes at
  13.7 times real time on the Mac; Design §10.27 has the cost of each block.
- **Three whole runs in a row** passed at the close.

Not verified: `Storm`'s failure of the close was put down to the second
cause without being caught in the act (§11.10); a player on Windows or
Android with this phase's code; the Mac player was built and not opened.

For the next phase, read §11.9.

### 11.1 M0, the baseline (2026-12-24)

On the Mac of D6 (Apple M3 Pro, macOS 15), in the running windowed
Editor, on the code of `d100d5d`.

**The test assemblies, three times**

| Assembly | Rounds 1 and 2 | Round 3 |
| --- | --- | --- |
| `Sound.Tests` | 890 passed | 890 passed |
| `Sound.UI.Tests` | 113 passed | 113 passed |
| `Sound.Midi.Tests` | 9 passed | 9 passed |
| `Sound.Probe.Tests` | 12 passed, 3 skipped (no native DLLs) | The same |
| `Sound.PlayTests` | 92 passed, 1 failed | 93 passed |
| `Sound.Midi.PlayTests` | 6 passed | 6 passed |
| `Sound.SceneTests` | 19 passed, 1 failed | 19 passed, 1 failed |
| `Sound.Demos.Tests` | 26 passed, 1 failed | 27 passed |

One failure is steady and two come and go:

- Rounds 1 and 2: `EveryPartCompletesAndThePatchComesBack` expects unison 4 to cost more
  than unison 1 live. It measured 316.9 µs against 333.8. macOS lowers
  the clock of a lightly loaded audio thread, so a live time does not
  tell two light loads apart.
- Every round: `WavetablePlayWorks` finds no category chooser, because the Game view
  is nearly square (F1).
- Rounds 1 and 2: `OrbitsWorks` has 113 late events in one burst: one long frame.

**Cost**, eight notes held, offline, the render calls alone:

| Configuration | Budget | ns per note-sample | × real time |
| --- | --- | --- | --- |
| Plain | 25 × | 65.9 | 39.5, met |
| Typical | 15 × | 185.6 | 14.0, missed |
| Worst | 3 × | 944.7 | 2.8, missed |
| Heaviest factory patch, Drift Strings | 4 × (new, D5) | 176.0 | 14.8, met |
| Metal Swarm, the second | 4 × | 163.1 | 16.0, met |
| Lightest factory patch, Reed Lead | 4 × | 7.2 | 363 |

A patch that plays one note at a time sounds one of the eight, which is
why the lightest are so light. The table of all 39 patches is
written by `PatchCostTests` to `Temp/SoundPerformance/patch_costs.tsv`.

In Worst, unison 1 would leave 245.6 ns, no inserts 609.6, 12 dB filters
in place of the drive filters 731.4, and no warps 801.9. The routes,
feedback, filter FM and the other modulations cost under 1 % each.

**Output latency** (item 9, F16), read from CoreAudio for the built-in
speakers at 48 kHz: device 70 frames, stream 690, safety offset 74,
buffer 512. That is 28.0 ms after the engine's 8 ms, so about 36 ms from
a MIDI note to the speaker. It is the system's own estimate, not a
measurement.

**Reference sounds.** The two golden renders of the subtractive synth
(`Temp/SoundGolden`) and every factory patch on its phrases, 331 files in
`Unity/Builds/AuditionPhase7/Old` (not in git), made before any change.

**What the baseline settled**

| Item | Outcome |
| --- | --- |
| 9, F16: total latency, the device's period | **Accepted**: about 36 ms by CoreAudio's own figures, above |
| F15: a patch glides from the defaults | **Gone** for a component: its instance starts with the patch's values in place (`Initialise`). Events sent at frame 0 are smoothed like any other |
| F13: golden hashes tied to a machine | **Gone**: recorded on Windows, they pass on the Mac |
| F20: a stereo capture read while recording | **Gone**, fixed in phase 2 |
| F18: a wrong line in the phase 2 plan | **Gone**: `Done/` is a log |
| 22: measurements owed by phase 3 | **Fixed** by the three whole runs above |

### 11.2 M1, the move and the renames (2026-12-24)

Done as §7.8 says. 41 files of code changed, nine of them Virtual
Instrument's and one Reactive Geometry's; the documents of the three
sections and `Unity/AGENTS.md` follow. The script files kept their
GUIDs, so no scene was rebuilt for it.

Run afterwards, with no change to a golden hash:

| Assembly | Result |
| --- | --- |
| `Testing` 148, `Sound.Tests` 890, `Sound.UI.Tests` 113, `Sound.Midi.Tests` 9 | All passed |
| `Instrument.Tests.EditMode` 37, `VirtualInstrument.SceneTests` 55, `XR.Instrument.Tests` 80 | All passed |
| `Sound.PlayTests` | 92 passed; the unison cost test of the baseline failed |
| `ReactiveGeometry.SceneTests` | 41 passed, 2 skipped; `Phase6/01_BranchGraphs` failing on Metal as before |
| `Instrument.Layout.Tests` | 401 passed; `EveryPointOfAnArrangementIsDraggedInOneUndoStep(Dome)` failed, alone too |

The last one drags a handle with the mouse in the open Scene view, and
the handle did not move. Its assembly does not refer to the sound
packages, so this change cannot reach it, but it was not run on the code
from before to prove it. It is Virtual Instrument's to look at.

The checks and decisions of §7.6 were settled as its table says, in the
Backlog's §1 and §2 and in Design §11 and §13.11. The two papers (F31)
were read. What they do differently is in Design §8.7's `ModalBank`
and `ScrapeExciter`; nothing was changed. **Accepted.**

### 11.3 M2, host and engine faults (2026-12-24)

`HostFaultTests` (`PlayTests`, 6) holds the repairs.

| Item | What was done | Outcome |
| --- | --- | --- |
| 37: a released note's streams are forgotten too early | Remedy 1: a released note is remembered until the patch's release has passed **and** no published voice slot carries its identifier. The voices are read only when a note's time is up | **Fixed** |
| F34: contacts lost on an audio reset | Contacts that touch begin again on the new instance with their latest values, at one frame | **Fixed** |
| F33: `SynthPresets` misses changes in Edit Mode | Listening to `Changed` starts following the generator | **Fixed** |
| 20: what the direct path assumes | Memory order: `DirectPathTests` pass on ARM, the churn of two minutes among them. `Dispose`: Unity's own reference says that it is called "after having left the processing thread", which is what was assumed | **Gone** |
| F30: the thread ring fills during churn | The test measures the gap between drains, and allows a full ring only after half a second without one, which a reset takes | **Accepted**, test corrected |
| F3: the phase 6 calls allocate nothing | A test with `AllocationMeter`: they do not | **Fixed** |
| Stage factors one update late; none for the resonator and `NoteSynthState` | None: 0.67 ms, and nothing needs the others. Reopened by an instrument that does | **Accepted** |

### 11.4 M3, tests and measuring (2026-12-24)

| Item | What was done | Outcome |
| --- | --- | --- |
| Late events in `OrbitsWorks`, `StormWorks`, `ClockIsMonotonic`; F8 | **A fault of the engine, not of the tests.** The audio thread took at most 256 events a block from the ring, and a wavetable patch is 370, so the last 113 waited for the next block and were late whenever there was less than a block to spare. A block now takes the whole ring, up to the free room of the engine's queue (Design §2.3, §2.16). `OrbitsWorks` alone: 3 failures in 4 before, 0 in 5 after. `APatchAppliedLiveIsNotLate`: 122 late events before, none after. `ClockIsMonotonic`, which is not about the margin, has a wider one, and the live tests name their longest frame | **Fixed** |
| Late events once more, in the runs of the close | A second fault, found in the whole runs of M9: the time a frame's streams share was kept for the whole frame, so an event sent after a pause of some 3 ms in its frame could be late. It now follows a pause on the direct path (§11.10, Design §2.3) | **Fixed** |
| 34, F36: `SixVoicesStreamedLiveEqualOffline` short of frames | 150 frames, half of what its length allows | **Fixed** |
| 18, F29: speed tests that fail by the machine's state | `TimeGuard`: the render against a fixed piece of arithmetic, best of interleaved rounds. The ratio is 19.0 and 18.8; the guard fails at 28. The cutoff ramp costs 1.7 % and 1.2 %, so its limit of 10 % stays | **Fixed** |
| The reverb tail's slow chunks | The same limit, timed through Burst | **Fixed** |
| 35: `Drift` outside the Calm band | A band of the scene, at most 3,600 Hz and 0.10 (D8), held by its explicit test | **Accepted** |
| 32: earlier patches outside the windows | Windows of their own (D9). **One more than D9 names**: Pulse Lead is also 2.4 dB over the highest level, −17.6 dB RMS against −20, so its own is −17. Its DC (−0.027) comes from its pulse width of 0.28 | **Accepted** |
| F1: `WavetablePlayWorks` in a square Game view | The test gives the Game view a size, 1920 × 1080, and puts its own back | **Fixed** |
| F4, F35: tests a headless or unfocused Editor cannot pass | Skipped there, with the reason | **Fixed** |
| The unison test of `SynthMeasurement` | It compared two light loads live, which macOS clocks down. It no longer does; the cost of unison is `PlainProfile`'s | **Fixed** |
| F14, F23, F25 | Invariant numbers in the tests' figures, local time in file names, each figure logged as it is computed | **Fixed** |
| F7, F20; F12, F27, F28; 15 | As §7.2 says | **Gone**; **Accepted**; **Accepted** |

`FiveMinutesInSynthPlay` and the three whole runs in a row wait for the
final code: see §11.10.

### 11.5 M4, panels and small things (2026-12-24)

| Item | What was done | Outcome |
| --- | --- | --- |
| 27: an Inspector for the resonator | `ResonatorGeneratorEditor`, the generated panel | **Fixed** |
| 31: live envelope level and playing step | Published for the newest voice and drawn by the wavetable panel. Plain costs 65.8 ns with it against 66.0: nothing measurable | **Fixed** |
| F19, F9, F2, F21 | A dash for a slot to `None`; a highest keyboard row; the comment; no `ref` accessor left to warn | **Fixed** |
| F5: `ShapePlay` in the scene menu and the builds | Nine scenes, and the *Build Settings* written | **Fixed** |
| F6: the Mac's commands in `Unity/AGENTS.md` | Beside those of Windows | **Fixed** |
| F24: parts of the Inspector never seen | Drawn in a window of its own and captured: the Unison section, the Modulation page with its scale column, the dash of an empty slot. All as meant. An open list is macOS's own menu there, and was not opened | **Fixed** |
| F10: text that vanished after a long session | Every text drawn in an Editor that had been up for nearly seven hours | **Gone** |
| F11: a touch lifted at the wrong place | Seen once in a probe; the owner has since played the touch scenes on a phone and is satisfied | **Gone** |
| F22: builds leave reserialised settings | Seen: a Mac build does it too, to two files: `m_PrefilterXRKeywords` flipped in the pipeline asset, and one colour of a material rounded in its last digit. No file of `ProjectSettings` changed. Both put back with git; nothing to commit | **Accepted** |
| F17: the player looks for a headset | Handed to [XR Interaction](../../XRInteraction/Backlog.md) §5 | **Moved** |
| F18; `Design.new` | As §7.3 says; deleted | **Gone**; **Fixed** |

### 11.6 M5, cost (2026-12-24)

| Item | What was done | Outcome |
| --- | --- | --- |
| 30: the wavetable voice misses its budgets | The four heaviest patches profiled before any spike. Lanes would save 26 to 33 % if everything but the oscillators ran four at once; what lanes really reach, the filters, is about 5 %. Under the quarter §7.4 asks for, so **no spike was built**. The cheaper integral was not tried: no heavy patch has a drive shaper | **Accepted**. Typical 10 × (it was 15; it measures 12.4). Worst: real time (2.3). Heaviest patch: 4 × (13.7) |
| 21: lanes across notes | None | **Accepted** |

**The machine's pace changes by itself.** At M5 every figure read about
8 % higher than at M0, patches and primitives no code had touched
included. The first explanation, a branch in the oscillator, was wrong:
the old oscillator measured the same that hour. What M6 costs was then
read from the old engine and the new one in one session (Design §10.20).
Compare figures of one session only.

### 11.7 M6, sound quality (2026-12-24)

| Item | What was done | Outcome |
| --- | --- | --- |
| The shapers' and the inserts' aliasing | Remedy 1, twice the rate, for Drive and Fold before and after the filters. Gains 18 to 48 dB below 10 kHz, 8 to 13 with the shaper at its limit on a 4 kHz sine. Drive within the rule of §7.5 (17.6 ns against 9.9), Fold over it (10.6 against 4.2). `Typical` costs 5 % more, `Worst` 11 %. Remedy 2 not needed | **Improved**; Fold on the owner's word (§11.8) |
| F26: the triangle's aliasing was never measured | −79 dB at note 96 with two samples, so the four-sample correction, as the plan says: under −92 dB up to note 108 | **Fixed** |
| `Sync` above note 84 | The read held to 0.3 of the sample rate, once a block: at note 108 −34 dB below 10 kHz where it left −19, and −22 up to 20 kHz where the fundamental folded at full level. Notes up to 84 unchanged, and no factory patch | **Improved** |
| The comb's higher peaks; 23, 25, 26; the ladder's level; the duller top octave; F32 | None, as §7.5 says | **Accepted** |
| The wavetable comb's fixed damping | None | **Moved** to the next phase |

**What it changes in the factory patches.** All 331 bounces compared,
old against new: 302 are the same to the bit, and 27 differ by more than
−110 dBFS, from six patches.

| Patch | Why | Largest difference | In octaves |
| --- | --- | --- | --- |
| Noise Pluck, Soft Keys, Sub Bass | The triangle | −61, −72, −105 dBFS | Below hearing |
| Deep Growl | Drive after the filters | −25 dBFS | The same up to 2 kHz; the two octaves from 8 kHz 12 to 27 dB lower, which was aliasing |
| Sub Pulse, one of its macros at full | The same | −23 dBFS | The same up to 4 kHz; 2 and 27 dB lower above 8 kHz |
| Gate Storm | Drive after the filters, on noise | −9 dBFS | The same up to 2 kHz; 0.4 to 5.5 dB more above 4 kHz, which the old shaper dulled |

No factory patch has Fold at twice the rate: Fold Bass is unchanged. The
wavetable's golden hash changes, and is recorded once, after M7.

### 11.8 M7, the play checkpoint (passed 2026-12-24)

M6 changed sounds beyond rounding, so the owner was given ten pairs, old
beside new (`Unity/Builds/AuditionPhase7/Listen`, not in git), and two
questions. The owner: "all three sound good, keep Fold at twice the
rate".

| Question | Answer |
| --- | --- |
| Are Deep Growl, Gate Storm and Sub Pulse as good as before? | Yes |
| Does Fold keep twice the rate, though it is over the cost rule of §7.5? | Yes. The rule gives way for it |

The wavetable's golden hash was then recorded, once:
`0xB917648774699046` with the effects, `0xFCE265227EE0B15C` without. The
subtractive synth's and the resonator's did not change in the phase.

### 11.9 M8, the hand-over note for the modular phase (2026-12-24)

For whoever plans the phase after this one: modular instruments, graphs,
an instrument in the manner of ABSYNTH.

**1. What a voice can afford.** The cost card is Design §10.27. Eight
notes at four times real time leave 651 ns per note-sample. An
oscillator and a 12 dB filter are about 15, so a patch of three
oscillators, two filters, four routes and a reverb is at 60 to 70. What is
dear is what cannot be vectorised or runs twice: the ladder (33), an
insert at twice the rate (30 to 40), a warp (10 to 17), and unison, which
multiplies all of it. A slot that anything can go into should be costed
with those in it.

**2. What to reuse.** The event queue and voice allocation, with stealing
and a spare slot; parameter tables with their metadata, and the panel
generated from them; breakpoint envelopes, step modulators and routes;
stage factors and absolute per-voice values; the host base
(`SynthGeneratorBase`, `SynthRealtimeCore`), which gives a new instrument
the direct path, the safety stage and the published state; patches with
texts and tags; and for judging sounds the descriptors, the phrases, the
bounces and `PatchCostTests`.

**3. What to avoid.**

- *A shaper at the plain rate on an open signal.* It aliases at −32 dB.
  `Shaper.NextTwice` holds it, for two samples of delay: a path beside it
  needs the same delay, and a loop grows longer by it.
- *DC into a feedback path or a shaper.* A pulse that is not square has
  some: Pulse Lead, at a width of 0.28, sits at −0.027.
- *Lanes over table reads.* NEON has no gather, so the oscillators stay
  scalar. Lanes help filters and shapers, which are the smaller part
  unless there are many.
- *A limit on events a block.* A patch is hundreds of events of one
  moment. Two such limits, met one after the other, each lost or delayed
  a third of a patch (phase 5 M16, phase 7 M3). A graph's patch may be
  larger: `SynthDirectLink.RingCapacity` and `EventQueue.Capacity` are
  1,024, and `ABlockTakesAWholeRing` asks for twice a patch.
- *Comparing costs of two sessions.*

**4. The questions that plan must answer.**

1. A compiled graph, or fixed slots with selectable modules?
2. What overhead may a graph add? The Backlog's §5 proposes a factor of
   1.5 against the hand-written synth.
3. Control rate or audio rate between modules? Routes update every 32
   frames now, and cost nothing measurable. Audio-rate FM of a filter
   costs 14 ns more than the filter.
4. How does the graph account for a module that delays its signal?
5. One reverb shared by several emitters, which needs a root output?
6. Does it meet Control Signals and Control Channels, and in which
   package?
7. Does the comb of the voice need its damping as a parameter?

**5. The targets of §6, at their final values**

| Target | Final | Measured | Held by |
| --- | --- | --- | --- |
| Plain | 25 × | 35.9 to 39.5 | `ThreeBudgets` (reported), a guard at 15 |
| Typical | 10 × (was 15) | 12.4 | `ThreeBudgets` (reported) |
| Worst | Real time (was 3 ×) | 2.3 | `ThreeBudgets` (reported) |
| Heaviest factory patch | 4 × (new) | 13.7 | `PatchCostTests` (explicit) |
| Speed of the subtractive synth | At most 28 times a fixed piece of arithmetic | 19.0 | The normal run |
| Cost of the cutoff ramp | Under 10 % | 1.7 % | The normal run |
| Reverb tail | At most 2 slow chunks of 120, through Burst | Met | The normal run |
| Shapers at twice the rate, a sine of 1 kHz | 20 dB under the plain rate below 10 kHz, or −100 dB | 28 to 48 dB under; at 4 kHz and full drive only 8 to 13 | The normal run |
| Drive insert on an open mix | −60 dB below 10 kHz | −62 to −102 dB | `TypicalAliasing` (reported) |
| Warps | −60 dB below 10 kHz up to note 84; none above | −64, `Squeeze` | `EveryTableMeetsTheWarpTargets` (explicit) |
| Triangle | −80 dB below 10 kHz up to note 108 | −92 | The normal run |
| Comb tuning | A cent, first peak | 0.53 cent | The normal run |
| Streams at 60 Hz | −33 dB on a resonant cutoff over two octaves, −40 dB on the others | −33.8 | Recorded, Design §10.11 |
| `Drift`'s mix | 3,600 Hz and 0.10 | 165 to 3,242 Hz, 0.010 to 0.046 | `DriftMoodsStayInTheirBand` (explicit) |
| Three earlier patches | Noise Pluck −40 dB RMS; Pulse Lead −17 dB RMS and DC 0.035; Bronze Plate −24 dBFS | −38.2; −17.6 and −0.027; −22.3 | The normal run |
| Frames in `SixVoicesStreamedLiveEqualOffline` | 150 | Met | The normal run |
| Full ring in the churn test | None unless the audio stopped for half a second | Met | The normal run |
| Input to engine | 8 ms MIDI, 8 to 25 ms keyboards | Met | The direct path's tests |

### 11.10 M9, the close (2026-12-24 and 25)

**The first three whole runs were not clean.** `StormWorks` failed once
(a plate not struck at the frame sent) and
`ThreeMovingTouchesLiveEqualOffline` once (3 late events). The three were
the note-offs, sent from a coroutine after the frame's moves; the moves,
sent earlier at the same time, were not late. `StreamFrame` was worked out
at its first use in a frame and kept, and blocks leave as little as 2.7 ms
of the lead of 8, so a short pause between the two was enough. Phase 5
(M18) had met it and worked around it in two scenes.

- **Reproduced**: 60 notes, each sent 5 ms into its frame: 31 late.
- **Remedy**: on the direct path the shared time is worked out again once a
  quarter of the lead (2 ms) has passed. None late, three times in three.
- **Held by** `HostFaultTests.ANoteSentAfterAPauseInItsFrameIsNotLate`.
- `StormWorks` sends its strikes at the same shared time, so the same cause
  is likely; it was not caught in the act. The test now counts the late
  events of the plates, so that a failure would name it.

**Then three whole runs in a row, with no failure**: `Sound.Tests` 896 passed; `PlayTests` 103 (the 8 golden renders among them); `UI.Tests` 115; `Midi.Tests` 9; `Midi.PlayTests` 6; `SceneTests` 20; `Demos.Tests` 27; `Probe.Tests` 12, 3 skipped (no native DLLs).

**The long checks**: `FiveMinutesInSynthPlay` passed before the remedy and
again after it; after it, 15,469 frames in 259 s, the longest 55 ms, 4,082
events with none late or dropped, no reset and no gap, live notes with at
least 140 frames in hand, and eight ladder notes at 6.3 % of a block. `DriftMoodsStayInTheirBand` and
`StormMoodsHoldTheirBands` passed, before the remedy.

**A Mac player** (F22), a development build of the nine play scenes, was built
in under three minutes with no error, and not opened. It changed two
files, both put back: `m_PrefilterXRKeywords` in `PC_RPAsset.asset`, and
the last digits of a colour in `StormFloor.mat` (this one perhaps by the
*Save Assets* called after the build).

