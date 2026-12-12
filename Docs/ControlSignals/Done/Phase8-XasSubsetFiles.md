# Control Signals Phase 8 - XAS Subset Files

## Status

Plan for Control Signals Phase 8 in the
[Control Signals Framework](../Overview.md). Written 2026-12-10.
**Implemented 2026-12-11**, M1 to M4; results in §11. The Inspectors
were not looked at on screen (§11.5).

It follows [Phase 7](Phase7-XasV2ReaderAndTimeAwareSignals.md), which
built the XAS version 2 reader, and depends on the audio pipeline's
Phase 3 (`sonosthesia-audio-pipeline`, branch `dev`, `docs/Phase3.md`).
The fixture was copied from that repository's working tree, where the
subset work was in progress and not yet committed (§9).

## 1. Objective

A full analysis holds about fifty streams and is 0.6 to 8 MB for a
track. A scene binds a handful of signals. The audio pipeline and its
viewers are gaining the means to write a **subset**: a second `.xas`
file that holds chosen signals only, for the project to load in place of
the full one.

This phase makes Unity a good consumer of subsets, and the best source
of the choice:

1. **The reader is proven on subset files**, with the pipeline's own
   fixture, and says what a file is a subset of.
2. **The asset and the Inspectors say what is missing and why**: a
   signal a graph asks for that the subset left out is not the same
   problem as a signal the analysis never had.
3. **Unity writes the selection.** Since Phase 7 the graphs say exactly
   which signals they ask for. That list, written as a selection file,
   is what the viewer or the pipeline needs to make the subset. Nobody
   should have to tick by hand what the project already knows.

Unity does not write subsets in this phase (§5).

## 2. What a subset is

Defined in the audio pipeline repository, `viewer/spec/export.md`. What
matters to a reader:

| Fact | Consequence here |
| --- | --- |
| A subset is an ordinary XAS version 2 file. Header, chunks, index and checksums are as in any file | `Xas2File.Open` needs no new path |
| A kept signal has the stored values of the source, bit for bit, at the same ticks | A request answered from the subset gives the value it gave from the full file. This is what M1 tests |
| A stream keeps the `id` it had, so ids have gaps | `Xas2File` finds a stream's slot in a dictionary by id (`StreamSlots`), not by position. To confirm by test |
| A continuous stream may have lost components. Its `frameSize` is the sum of those left | Decoding goes by the descriptor already |
| `baked` lists only the baked signals still in the file. A baked signal may be there without the signals its `recipe` names | Sampling it is unaffected. The conformance test that recomputes responses from recipes has to skip those (§6) |
| Musical time (`bar.bars`, `beat.beats`, `pulse.pulses`, the tempo and position signals) is kept unless the selection says otherwise | A subset made with `"musicalTime": false` answers no request in musical units. Phase 7 already reports that per request |
| The descriptor has a `subset` object: the file it was made from (name, size, descriptor checksum, number of streams and signals), what was kept, the selection applied, the tool | Read into the catalogue (§4.1) |
| Everything else in the descriptor is that of the source: duration, source audio, analysers and licences, stems, metadata | The Inspector's header and metadata are unchanged |

A **selection** is a small JSON file (`.xsel.json`): `keep` and `drop`
lists of signal names or shell patterns, and `musicalTime`. It names no
track, and is resolved against whichever file it is applied to. The
viewer loads one in its export panel, and
`sonosthesia-audio subset --selection` applies one to any number of
files.

## 3. Decisions

| Topic | Decision | Reason |
| --- | --- | --- |
| Who writes subsets | The pipeline and the viewers. Unity writes selections | One definition of the writer, tested against one fixture. A third writer in C# is work with no user yet (§5) |
| Reader changes | The catalogue gains the subset information. Nothing else changes unless a test of M1 fails | Phase 7's reader looks streams up by id and name and already reports what a file cannot answer |
| What a selection from Unity holds | The signal of every XAS request of the graphs in scope, and the position signal of every musical unit those requests use, as names. `musicalTime` is left to its default | Names, because a project's requests are exact. The default keeps the rest of musical time, which is small, so that a node added later in beats still works |
| Scope of a selection | The Timeline assets chosen by the user: every XAS 2 track in them, every clip, every graph bound | A project usually ships one subset rule for all its tracks, but a build may hold several pieces |
| The subset in the project | The subset is the file the project holds, under the name the clips already reference. The full analysis stays with the audio work, outside `Assets/` | Clips keep their references. Nothing is shipped twice |
| Fixture | Copied from the pipeline's `fixtures/export/`, as the conformance fixture is copied from `fixtures/xas2/` | One source |

## 4. Work

### 4.1 Reader (`com.sonosthesia.xas`, `Runtime/V2`)

- `Xas2Catalogue.Subset`: null for a full file; otherwise the source
  (`File`, `FileSize`, `DescriptorCrc32`, `Streams`, `Signals`), what
  was kept (`Streams`, `Signals`) and the selection (`Keep`, `Drop`,
  `MusicalTime`). Parsed from the descriptor with the bundled JSON
  reader. A `subset` object that lacks a field is read as far as it
  goes and never refuses the file.
- `Xas2File` and the decoding of streams: no change is expected. The
  tests of §6 say whether that holds for ids with gaps and for a stream
  that lost components.
- The package README gains a paragraph on subsets.

### 4.2 Asset, importer and Inspectors (`com.sonosthesia.signals.xas`, `Editor/V2`)

- `Xas2Importer` copies the subset information into the summary of
  `Xas2Analysis`.
- **Analysis Inspector**: the header has a line `Subset: 14 of 213
  signals of Track.xas`, and a foldout with the patterns of the
  selection. The list of signals is the list of what the file holds, as
  now.
- **Clip Inspector**: a request the file cannot answer is listed as
  now. When the file is a subset, the reason for an absent signal
  reads `not in this subset`, and the Inspector offers *Write
  selection…* (§4.3) with the missing signals added. The log line of
  Phase 7 §7.4 changes in the same way.
- Replacing the file under an asset reimports it (Phase 7 §12.1), so
  swapping a full analysis for its subset is a file copy.

### 4.3 Writing a selection

A menu command, *Write XAS Selection…*, on one or more selected
Timeline assets, placed with the other Sonosthesia commands; and the
same from the clip Inspector for the Timeline on view.

1. For every XAS 2 track of the Timelines in scope, take the request
   set of the graph of its bound target (`Xas2RequestSet`, as `Resolve`
   builds it).
2. For each request: its signal; and, when it measures or shapes in a
   musical unit, the position signal of that unit (`pulse.position`,
   `beat.position`, `bar.position`, `phrase.position`,
   `section.position`).
3. Write the names, without duplicates, in alphabetical order:

```json
{
  "format": "sonosthesia-xas-selection",
  "version": 1,
  "keep": ["beat.position", "drums.hits", "mix.loudness", "structure.sections"],
  "note": "Written by Unity from Intro.playable and Main.playable"
}
```

- A track whose target is not bound, or whose graph does not compile,
  is named in the Console and skipped. The file is still written.
- An existing selection file is replaced after confirmation. Hand-made
  additions belong in a second file: the pipeline's command takes
  `--keep` beside `--selection`.
- The namespace of a track (`xas` by default) is not part of a signal's
  name and is left out.
- Nothing here reads a `.xas` file: the selection comes from the
  graphs. Whether a given file has the signals is for the tool that
  applies the selection to say, and it does (`matches no signal of this
  file`).

### 4.4 Documentation

`Design.md` §12.1 (the catalogue), `Manual.md` §4 and §5.2 (the
workflow: analyse, look, write the selection, make the subset, replace
the file), the package READMEs, `ReactiveGeometry/AGENTS.md`.

## 5. Out of scope

- Writing a subset in Unity, and stripping at build time: later work,
  in [FUTURE.md](../Backlog.md) §5.
- Anything that changes values: fewer bits, a lower rate, part of a
  track. The pipeline's specification leaves those out too.
- XAS version 1.

## 6. Testing

| Area | Tests |
| --- | --- |
| Container | The subset fixture opens with `verifyCrc`. Ids with gaps. A continuous stream that lost a component decodes with its new `frameSize` |
| Catalogue | The components and event streams are exactly those `export.expected.json` lists. `Subset` holds what the descriptor says. A full file has `Subset` null |
| Same values | For every kept signal: `Sample` and `Normalise` at the times of the basic conformance cases, and the events in the ranges of those cases, are identical from the subset and from `conformance.xas` |
| Dropped signals | `GetComponent` and `GetEvents` for a dropped name fail as for any unknown name |
| Conformance, responses | For a subset, a baked stream is recomputed only when every signal its recipe names is in the file. The number skipped is asserted, so that a recipe parser that finds nothing cannot pass by skipping everything |
| Requests on a subset | A request for a dropped signal leaves its input unavailable, and the reason names the subset |
| Selection | Graphs with value, event, envelope and musical-unit requests give the expected names. Two nodes with the same signal give one name. An unbound track is skipped and reported. The file parses and has the right `format` and `version` |
| Round trip | *Explicit, needs the pipeline installed:* the selection written from the Phase 7 demo scene, applied by `sonosthesia-audio subset` to the demo's file, gives a subset on which every request of the scene resolves and the scene's stepped values are unchanged |
| Regression | Every existing Control Signals assembly passes with unchanged counts |

## 7. Milestones

### M1 - Reader on subsets

Copy the fixture. `Xas2Catalogue.Subset`. The container, catalogue,
same-values, dropped-signals and conformance tests of §6.

**Gate:** the pipeline's `fixtures/export/` exists (§9). All tests of
`Sonosthesia.Xas.Tests.EditMode` pass.

### M2 - Asset and Inspectors

The importer, the two Inspectors, the wording of the missing-request
report.

**Gate:** the requests-on-a-subset tests pass. The Inspectors are
looked at on screen with a real subset: Phase 7 built its Inspectors
without anyone seeing them (§20.7 there), so this is the moment to do
both.

### M3 - Selection

The menu command, the collection of requests, the file.

**Gate:** the selection tests pass. The explicit round trip passes on a
machine with the pipeline.

### M4 - Documentation and measurement

The documents of §4.4. For two real tracks: the size of the full
analysis and of the subset for the demo scene, the import time of each,
and the build size with each if a player build is made.

## 8. Risks

| Risk | Mitigation |
| --- | --- |
| The pipeline's side is late, or its specification changes once it has code | M1 waits for the fixture and takes the specification as it then stands. M3 depends only on the selection format, which is small; if it changes, one writer changes |
| A request needs a signal this plan did not foresee, so the selection is short | The round-trip test is the check: every request of a real scene must resolve on the subset made from its selection. `musicalTime` at its default covers the commonest hidden need |
| The reader assumes something a full file always had | That is what the fixture is for. The specification states the two known differences: gaps in ids, streams with fewer components |
| A subset under the name of the full file hides which one a project holds | The Inspector says it in its header, and the summary of the asset can be searched |
| Nobody has measured build size or run a player build (Phase 7 §20.7) | M4 measures at least asset size and import time, which need no build |

## 9. Follow-ups in the audio pipeline

Planned there in `docs/Phase3.md`. Status on 2026-12-11: all three exist
in the pipeline's working tree, built by a session working on its Phase 3
at the same time, and none is committed yet. The fixture here was copied
at 09:14 that day. If the pipeline regenerates `fixtures/export` before
committing it, copy it again and rerun `Sonosthesia.Xas.Tests.EditMode`.

| Needed | For |
| --- | --- |
| `sonosthesia-audio subset` and its module (M1 there) | The round-trip test, and any use of the selection Unity writes |
| `fixtures/export/`: `subset.xas` and `export.expected.json` (M2 there) | M1 here |
| A section on subsets in `schemas/xas2.md`, saying that ids may have gaps | The contract this reader is written against |

## 10. Decisions to confirm

Each has a recommended answer; the plan above assumes it.

| # | Question | Recommendation |
| --- | --- | --- |
| 1 | Unity writes selections and not subsets in this phase? | Yes |
| 2 | A selection from Unity lists names and leaves musical time at its default? | Yes |
| 3 | The subset takes the place of the full file in the project, under the same name? | Yes. The alternative, two assets and a switch on the clip, doubles what is in the project |
| 4 | The scope of *Write XAS Selection…* is the Timeline assets selected? | Yes. A project-wide scan can be added if selecting them proves tedious |

None was confirmed before the implementation, which follows the
recommendation in every row.

## 11. Results

### 11.1 What was built

| Part | Where |
| --- | --- |
| `Xas2Catalogue.Subset`, `IsSubset`, `SignalCount`; `Xas2SubsetInfo` (with `Parse` and `Summary`) | `com.sonosthesia.xas/Runtime/V2/Xas2Catalogue.cs` |
| `Xas2Analysis.IsSubset`, `SubsetOf`, `SubsetSummary`; importer version 1 → 2 so existing assets reimport | `com.sonosthesia.signals.xas/Runtime/V2/Xas2Analysis.cs`, `Editor/V2/Xas2Importer.cs` |
| *not in this subset* reasons for an absent signal or position signal | `Runtime/V2/Xas2Sampler.cs` (`Absent`, `MissingUnit`) |
| `Xas2Request.CollectSignals`: the signal and the position signal of every musical unit in the parameters | `Runtime/V2/Xas2Request.cs` |
| *Subset* line and *Selection of the subset* foldout | `Editor/V2/Xas2CatalogueView.cs` |
| *Write selection...* in the clip Inspector, shown when the file is a subset and a request is unanswered | `Editor/V2/Xas2ClipInspector.cs` |
| `Xas2SelectionWriter`: `Collect`, `ToJson`, `WriteTo`, `Write`, *Assets > Sonosthesia > Write XAS Selection...* | `Editor/V2/Xas2SelectionWriter.cs` |
| The fixture | `com.sonosthesia.xas/Tests/EditMode/Fixtures/export` |

`Xas2File` and stream decoding did not change: every M1 test passed on
the first run, with ids that have gaps and a stream (`mix.features`) that
lost components.

### 11.2 Deviations from the plan

| Plan | Built | Why |
| --- | --- | --- |
| §4.3: the request set of the graph of each track's bound target | Bindings live on a `PlayableDirector` in a scene, not in the Timeline asset. The command reads the directors of the **loaded scenes** that play each Timeline. A Timeline no open scene plays has all its tracks skipped and named in the Console | There is no binding to read otherwise. Open the scenes first |
| §4.2: the Inspector offers *Write selection…* "with the missing signals added" | It writes the selection of the Timeline on view | A missing signal is a request of the graph, so it is in the selection already |
| §4.3: "placed with the other Sonosthesia commands" | *Assets > Sonosthesia > Write XAS Selection...*, also in the Project window's context menu, enabled when Timeline assets are selected | The other Sonosthesia commands are scene builders under the main menu; this one acts on selected assets |
| §6, conformance of responses: skip a baked response whose recipe names a signal not in the file | The recipe's signals include the position signal of any musical `unit` or duration in it | A response in beats cannot be recomputed without `beat.position` |
| The reason's wording | *'mix.peak' is not in this subset (17 of 60 signals of conformance.xas). Write the selection again and make the subset from the full analysis.* A missing position signal says the same and adds "or make the subset with musical time" | The fix differs from that of a full analysis, so the reason says it |

### 11.3 Measurements

The selection written from the Phase 7 demo keeps 6 names
(`bar.position`, `beat.position`, `drums.hits`, `structure.drops`,
`structure.roles`, `structure.sections`). Applied by the pipeline, with
musical time kept by default, it gives 14 signals. Load time is
`Xas2Analysis.Load`: everything the importer does except writing the
asset (full validation, every checksum, the preview data), best of 5, in
the Editor.

| File | Full | Subset | Share | Load, full | Load, subset |
| --- | --- | --- | --- | --- | --- |
| Demo (`conformance.xas`, 41.5 s) | 437,992 B | 94,416 B | 21.6% | not measured | not measured |
| Anubis (real track) | 4,724,528 B | 390,568 B | 8.3% | 70.2 ms | 5.8 ms |
| Jonquilla (real track) | 6,482,912 B | 545,304 B | 8.4% | 86.7 ms | 6.6 ms |

No player build was made, so build size is not measured.

### 11.4 Tests

| Assembly | Before | After | New |
| --- | --- | --- | --- |
| `Sonosthesia.Xas.Tests.EditMode` | 45 | 59 | `Xas2SubsetTests` (14): container, ids and frame sizes, record counts, catalogue, subset information, an incomplete `subset` object, same values (samples, normalised, stored frames, events, segments, musical units), dropped signals, responses recomputed only with their sources, the selection |
| `Sonosthesia.Signals.Xas.Tests.EditMode` | 63 + 2 explicit | 74 + 2 explicit | `Xas2SubsetEditorTests` (11): imported subset, catalogue Inspector, clip report, the track's problems, the hidden button, `CollectSignals`, collection over tracks and namespaces, skipping, the scene lookup, the file format, writing |
| `Sonosthesia.ControlSignals.SceneTests` | 15 | 15 + 1 explicit | `Phase8_SelectionOfTheDemoMakesASubsetThatPlaysTheSame`: the round trip of §6, with the pipeline's `.venv`. Passed: every request of the demo resolves on the subset, and every output of every frame of the demo played through equals that of the full file |

`Sonosthesia.Signals.Tests.EditMode` (58) and
`Sonosthesia.Signals.Timeline.Tests.EditMode` (11) pass unchanged.

`Xas2ConformanceTests.Full_ComputedResponses_EqualTheBakedStreams` now
calls a shared `CheckBakedResponses`, and asserts that nothing is
skipped on the full file.

### 11.5 Not verified

- **The Inspectors were not looked at on screen**, which M2's gate asks
  for. Capturing the Inspector crashed the Editor twice in earlier
  phases, so they were built from code and read in tests, as in Phase 7.
- **No player build.** Build size with a subset is not measured.
- **The fixture is uncommitted on the pipeline's side** (§9).
- **The *Write XAS Selection* dialogs** (save panel, replace
  confirmation) were not driven; `WriteTo`, which they call, is tested.
