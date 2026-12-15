# Control Signals - Backlog

Candidate work for the Control Signals section, highest priority first.
Nothing here is scheduled. When an item is taken up it moves into a
phase plan and leaves this file; when a phase finishes, what it left
open is added here.

The order was proposed when the documents were restructured on
2026-12-13, from the open items of Phases 1 to 10. The owner has not
reviewed it: reorder freely.

Each item names where it came from. Sources are in [Done](Done/); "P7
§20.7" means section 20.7 of the Phase 7 document.

Numbers are not reused, because other documents cite them. The items
that existed only for XAS subsets and selections were removed with that
feature on 2026-12-14 (owner's decision), which left gaps: owner check
5, items 3 and 13.

## Contents

1. [Checks only the owner can make](#1-checks-only-the-owner-can-make)
2. [Decisions to confirm](#2-decisions-to-confirm)
3. [P1: next](#3-p1-next)
4. [P2: soon](#4-p2-soon)
5. [P3: later](#5-p3-later)
6. [P4: ideas](#6-p4-ideas)
7. [Small fixes](#7-small-fixes)
8. [In the audio pipeline](#8-in-the-audio-pipeline)

## 1. Checks only the owner can make

Not features: things that were built and tested by machine but never
seen or heard. Each takes minutes. Most of the doubt about the present
state sits here, so they come first.

| # | Check | What to look for | From |
| --- | --- | --- | --- |
| 1 | **Listen to the showcase.** Play it with sound and change views | The music carries through each change with no gap, click or restart. Tests only show that the director keeps playing and its time never goes back | P10 §16.6 |
| 2 | **Use the showcase list with a mouse** | Picking a view works every time; the arrow keys do not also move the list's own selection when it has focus. One of three synthetic runs failed at the first click | P10 §16.1, §16.6 |
| 3 | **Scrub a display scene by hand** (any of *1 Structure* to *8 Notes*) in Edit Mode | The text labels follow the playhead in the Scene and Game views. From the command line the Editor does not tick in the background, so this was never seen | P9 §17.1 (T1), P10 §16.6 |
| 4 | **Look at the Inspectors**: XAS 2 analysis (signal list), XAS 2 clip (requests, preview), Control Curve clip and track, the target with a route group, the text components and the Phase 9 slots | Layout and wording. They were built from code and their fields read back; capturing an Inspector crashed the Editor (D3D12 fault), so none was seen | P6 §14.6, P7 §20.7, P9 §17.6, P10 §16.6 |
| 6 | **Open generated graphs in the Graph Toolkit window** | Readable, no overlaps. Only *3 Harmony* and *7 Spectrum* were looked at | P9 §17.6, P10 §16.4 |
| 7 | **Judge the track scenes by ear and eye** | That what moves matches the music. Tests check finite values and played equal to scrubbed, not that the values are musically right | P9 §17.6 |

## 2. Decisions to confirm

The builds followed the recommended answer to each of these. None was
confirmed by the owner, except where noted.

| Phase | Decisions | Where |
| --- | --- | --- |
| 7 | Seven: lookahead computed by the source; `.xas` as an imported asset; version 1 untouched, then retired; both source responses and shaping nodes; no clip gain on version 2 clips; a request sees only its clip's range; whole-stream decoding | P7 §21 |
| 9 | Nine: real track out of git; Anubis as the default; text outside the graph; package dependencies on ugui and the physics modules; Unity-only requests; text may allocate on change; rest-value scaling; one shared Timeline; the *Previous Value* tooltip (acted on). Preset nodes were left out by the owner | P9 §16 |
| 10 | Nine defaults: `{i}` as the placeholder; at most 64 lanes and no nesting; D0 out of the master scene; a player build is not a gate; a route group with empty *Lanes* takes every matching output; seeds differ per lane; directors do not play on awake; showcase code in `Assets/Showcase`; lists as text and ports only | P10 §15 |

The owner did decide, on 2026-12-12, that arrays are lanes on wires,
that route groups are included, and that the master scene owns the
music. The four decisions of Phase 8 (P8 §10) are moot: on 2026-12-14
the owner removed subsets and selections.

## 3. P1: next

Work that makes what exists trustworthy and usable on another machine.

| # | Item | Why now | From |
| --- | --- | --- | --- |
| 1 | **A player build of the showcase.** The loading code has a player path (`SceneManager`, the scenes from *Add Showcase Scenes To Build Settings*) that has never run. Check build size and whether a `.xas` file is included twice (spike S4) | Nothing in the section has ever run outside the Editor | P7 §20.7, P10 §12, §16.6 |
| 2 | **A committed analysis of a demo track** (the full `.xas`, no audio), so that the fifteen track scenes build and their tests run on any machine. Measure its size first: a track's analysis is 0.6 to 8 MB, and Anubis, the Phase 9 demo track, measured 4.72 MB (P8 §11.3). It changes the rule that real tracks stay out of git: the owner's call. A smaller synthetic or short track is the other way | Today a clean clone can build one scene of sixteen, and a green test run there covers little | P9 §16 row 1; was a committed subset of the track (about 0.5 MB) until subsets were removed on 2026-12-14 |
| 4 | **Measure the performance budgets of Phase 5** (milestone M7, never done): per-evaluation CPU time (mean and 99th percentile), curve-track mixer cost per channel, compiled asset size, register, state and event bytes, at 120 Hz on the Phase 5 showcase and the Phase 2 scene; allocation over 1000 warmed frames with each source type, a trigger-heavy fixture with overflow and voice stealing, reset frames, and the curve mixer while scrubbing | The section claims real-time cost with only partial numbers (per-scene evaluation costs exist for Phase 9 and 10) | P5 §18, §19 |
| 5 | **Measure sound against signals.** The directors use the DSP clock and play without resets, but the offset between what is heard and what the signals show was never measured | A reactive scene that is late by a frame or two looks wrong | P9 §17.1 (K3) |
| 6 | **Import a second track** and build the scenes on it | Only Anubis was ever tried; the builders' handling of missing signals is untested on real data | P9 §17.6 |

## 4. P2: soon

Work that makes authoring quicker or removes a limit people will meet.

| # | Item | Note | From |
| --- | --- | --- | --- |
| 7 | **Nodes shaped like the music**, with dropdowns in place of typed names: Drums (class), Stem, Bands, Structure, Harmony, Mood, Notes, Accents, Bar Clock. Each is built on the existing requests | Left out of Phase 9 by the owner on 2026-12-11. Graph Toolkit cannot fill a dropdown from an asset (spike S5), so the lists would be fixed vocabularies | P9 §1 (gap 2) |
| 8 | **A slot that takes every lane of an output as one buffer**, then a request that fills a buffer directly for signals wider than 64 (`mix.spectrum`, `harmony.chroma` in full) as a texture or a buffer | Lanes stop at 64 separate signals. This is where lanes and wide values join | P7 §19, P10 §12 |
| 9 | **Lookahead across clips on one track.** A request sees only the part of the file its clip plays, so near the end of a song `until` reports the track length | | P7 §8.7 |
| 10 | **Pre-roll for stateful nodes after a seek.** Delay and filters restart on a seek; a bounded replay before the seek time would warm them | Not specific to XAS. Envelopes of the source are already exact | P1 §10, P5 §22, P7 §19 |
| 11 | **Retire XAS version 1**, by presenting version 1 files through the version 2 track | Removes a second track, mixer, preview and node set. The core scenes of Phases 1, 2, 4 and 5 use version 1 and would be rebuilt | P7 §21 row 3 |
| 12 | **Timeline markers generated from sections and cues**, and aligning an XAS clip with its audio clip | | P1 §1, P7 §19 |
| 14 | **Showcase extras:** D0 in the list (by pausing the music while it shows), a cross-dissolve between views, thumbnails, a transport (pause, seek) in the panel | | P10 §12 |
| 15 | **Faster change into *7 Spectrum*.** 1.07 s against a one-second target; the fades take 0.6 s of it | Every other change meets the target | P10 §16.4 |

## 5. P3: later

Worth doing when something needs it.

### Lanes

| Item | Note | From |
| --- | --- | --- |
| A run-time loop over lanes: one operation over N adjacent registers, instead of N copies | Measure first: the largest Phase 9 graph costs well under a millisecond. The builder knows the lanes, so no graph changes | P10 §12 |
| Nested lanes (stems × pitch classes on one wire) | *8 Notes* uses one wire per stem | P10 §12 |
| More than 16 lanes on Lane Switch, Lane Select, Lane Merge and Lane Dispatch, by raising `MaximumPortCount` | | P10 §12 |
| Lanes on the XAS version 1 nodes and on Control Curve channels | A curve channel can already be read with an Input node and a lane set. Moot for version 1 if item 11 is done | P10 §12 |
| Lane sets as editable lists in the node | Needs a Graph Toolkit list option whose items survive save and reload (spike G1 could not be checked from the command line) | P10 §5.2, §16.1 |

### Consumers and text

| Item | Note | From |
| --- | --- | --- |
| Word-by-word lyrics: highlighting `vocals.words` inside a line | Lines of lyrics work through XAS Label Text, but no demo track has lyrics | P7 §19, P9 §12 |
| A text type in the graph, so that names can be routed and combined | Would change the value types, the compiled format and the executor | P9 §3, §12 |
| Visual Effect Graph, 2D physics and joints (a motor or a spring target) as slots | Add when a scene needs one | P9 §12 |
| Impulses at their time within the frame | Physics slots apply events at the next physics step | P9 §12 |
| Force and impulse slots in Edit Mode | Physics does not simulate there | P9 §12 |

### XAS files

| Item | Note | From |
| --- | --- | --- |
| A test that stream ids with gaps and a continuous stream with fewer components read correctly | The reader allows both (a general rule of the format), but the only test of it used the subset fixture, deleted on 2026-12-14. Needs a fixture with such streams, ideally from the pipeline's `conformance` command | Subset removal, 2026-12-14 |
| Decode long files in chunks | A bound stream is decoded whole on first use and kept. Matters for very long files only; the API hides the arrays so this can be swapped in | P7 §6.3, §19 |
| A node created from a baked stream's recipe | | P7 §19 |
| `glide`, `span` and `map.*` in the pipeline's specification, with conformance cases | Only if a second reader needs them | P9 §15, §16 row 5 |
| Readers for other engines, checked with the same fixtures | | P7 §19 |
| Event durations in the version 1 `Envelope` | Durations show only through `.active`. Moot if item 11 is done | P5 §10.3 |
| XAS version 1 clip preview cost: about 0.26 ms with dense peaks, above the 0.2 ms target | Release optimisation was not measured | P6 §14.3 |
| A progress bar for long version 1 scans | Not needed at current fixture sizes | P6 §14.2 |

### Authoring

| Item | Note | From |
| --- | --- | --- |
| Channel names in Timeline's Curves view, which shows `Slot 00` to `Slot 63` | Needs a change in Timeline: a display-name hook, or a curve source that lists only keyed bindings (spike S2 failed) | P6 §13, §14.1 |
| Curve previews in Control Curve clips | | P6 §13 |
| An *Arrange* command for graphs made by hand | The layout code exists for generated graphs | P6 §13 |
| Live values on wires, or wires that light up | Asked for since Phase 1; no spike has shown whether Graph Toolkit allows it | P1 §20, P4 §12, P6 §13 |
| Sub-frame detection: `Threshold Crossing`, `Peak Pick` and `Change` stamp events at the frame time and do not interpolate the crossing | | [Design](Design.md) §17 |
| Weights under `Max`: a fading clip can dominate | | [Design](Design.md) §17 |
| Port types for custom value types | | [Design](Design.md) §17 |
| Re-measure the node-size constants of the layout after a Graph Toolkit upgrade | The sizes cannot be read from the public API | P6 §11 |

## 6. P4: ideas

Recorded so that they are not proposed again as new. None has a design.

- A live audio source (analysis at run time). Out of scope since
  Phase 1; the contracts allow it.
- XR hands and controllers as a source: owned by
  [XR Interaction](../XRInteraction/Overview.md).
- A bridge to the sound engine: slots that set synthesizer parameters,
  and a source that publishes its state. Deferred by the owner; the
  design is in the Sound [Design](../Sound/Design.md). Both are in the
  one Unity project since 2026-12-15, so the bridge can be a package
  that depends on both.
- Additive and override layers for curve clips.
- A Burst-compiled executor. The executor is an opcode switch over flat
  arrays so that this stays possible.
- `int`, `bool` and matrix value types; texture and object signals.
- Subgraphs and reusable operator libraries.
- Graphs edited at run time.
- MIDI, note-off and gate inputs; sustain held by an open gate.
- Curved ADSR segments; a choice between stealing the oldest voice and
  rejecting the newest.
- Exact envelope and delay history after a seek, from a bounded event
  history.
- Looping XAS clips.
- Cross-area hardening: runs on more than one graphics backend, CI with
  a GPU agent, memory and lifecycle reports.

## 7. Small fixes

| Item | From |
| --- | --- |
| *3 Harmony*: the lowest note name (D#) sits half below the floor's edge | P9 §17.4 |
| *1 Structure* shows "phrase 0" where the index starts at 0 | P9 §17.4 |
| The *Reduce Lanes* title is cut short on its node | P10 §16.4 |
| The ♪ in the fixture's title renders as a missing glyph, depending on the TextMesh Pro dynamic atlas; building the scenes also changes `LiberationSans SDF.asset` | P9 §17.6 |
| Reordering children in the Hierarchy does not rebuild a target in Edit Mode; *Rebuild and Reset* does | P10 §16.3 |
| The clip Inspector's request report needs the Timeline window to be showing the clip's Timeline | P7 §20.4 |
| One unexplained Editor hang during a domain reload after a slow compile ("Begin MonoManager ReloadAssembly"). It did not recur | P7 §20.7 |

## 8. In the audio pipeline

Work that belongs to `sonosthesia-audio-pipeline` but that this section
waits on.

- **Tag or publish the pipeline commit the fixtures come from**
  (`86c8cce`). A tag publishes the pipeline to PyPI, so it is the
  owner's call (P7 §22).
- **`sonosthesia-audio inspect -v` raised `KeyError: 'main'`** on the
  conformance fixture on 2026-12-11 (P9 §15). Not reported there yet.
