# Control Signals: Future Work on XAS Support

The one list of XAS work that is planned for later but not scheduled in
any phase. The phase documents point here and no longer keep their own
lists. When an item is taken up, it moves into a phase plan and leaves
this file.

Collected on 2026-12-11 from Phases 1, 6, 7 and 8 and from `Design.md`
§17, and updated after Phase 8 was built the same day.

## 1. Reading and playing

| Item | From | Note |
| --- | --- | --- |
| **Decode long files in chunks.** Today a bound stream is decoded whole on first use and kept, with no chunk cache | Phase 7 §4, §19; `Design.md` §17 | Matters for very long files only |
| **Lookahead across clips on one track.** A request sees only the part of the file its clip plays, so near the end of a song `until` reports the track length | Phase 7 §4, §8.7, §19; `Design.md` §17 | |
| **Wide values as graph types.** `mix.spectrum` and `harmony.chroma` are read one element at a time; pass them as a texture or buffer slot | Phase 7 §4, §19 | |
| **Pre-roll for stateful nodes after a seek.** Delay and filters restart on seeks | Phase 7 §19; `Design.md` §17 | Not specific to XAS |
| **Event durations in the version 1 `Envelope`.** Durations show only through `.active` | `Design.md` §17 | Version 1 track |
| **XAS clip preview cost.** With dense peaks a preview costs about 0.26 ms, above the 0.2 ms target | `Design.md` §17 | Version 1 preview |

## 2. Authoring

| Item | From |
| --- | --- |
| **Timeline markers generated from sections and cues**, and aligning an XAS clip with its audio clip | Phase 7 §19 |
| **A node created from a baked stream's recipe** | Phase 7 §19 |
| **Preset nodes shaped like the music**, with dropdowns in place of typed names: Drums (class), Stem, Bands, Structure, Harmony, Mood, Notes, Accents, Bar Clock. Each is built on the existing requests | Phase 9 §1 (gap 2), left out of that phase by the owner on 2026-12-11 |
| **A progress bar for long version 1 scans.** A scan reads the whole file once, when the asset is inspected and stale or on *Rescan*; not needed at current fixture sizes | Phase 6 §14.2 |

## 3. Consumers

| Item | From |
| --- | --- |
| **Word-by-word lyrics:** highlighting `vocals.words` inside a line. Showing labels as text, lines of lyrics included, is planned in [Phase 9](Phase9-XasTextConsumersAndDemos.md) §5 | Phase 7 §4, §19; Phase 9 §12 |

## 4. Format versions and other engines

| Item | From |
| --- | --- |
| **Retire version 1**, by presenting v1 files through the v2 track | Phase 7 §4, §19, §21 row 3 |
| **Readers for other engines**, checked with the same fixtures | Phase 7 §4, §19 |

## 5. Subsets (after Phase 8)

| Item | From |
| --- | --- |
| **Write a subset in Unity**, by hand or at import: an importer option that strips an analysis to a selection. Needs a C# writer held to the pipeline's `fixtures/export/`. Wait until the manual workflow has been used | Phase 8 §5 |
| **Strip at build time** to what the scenes of the build ask for: the same writer, and a build hook | Phase 8 §5 |
| **A project-wide selection**, instead of the Timeline assets selected, if selecting them proves tedious | Phase 8 §10 row 4 |
| **Selections without opening scenes.** Bindings live on directors in scenes, so *Write XAS Selection* skips a Timeline that no open scene plays | Phase 8 §11.2 |

## 6. Checks Phases 7 and 8 did not make

From Phase 7 §20.7 and Phase 8 §11.5. Each is a check, not a feature.

- **A player build.** Build size, double inclusion (spike S4) and the
  size saved by a subset are unchecked, and nothing has run outside the
  Editor.
- **Looking at the UI.** The Inspectors (including Phase 8's subset line,
  selection foldout and *Write selection...* button), the clip preview
  and the generated graph were checked from code, never on screen; the
  demo scene was stepped by tests, never watched. Phase 8 M2's gate asked
  for this and it was not done.
- **The *Write XAS Selection* dialogs** (save panel, replace
  confirmation) have not been driven by hand.
- **Play Mode.** Every XAS 2 test is an Edit Mode test.
- **One unexplained Editor hang** during a domain reload after a slow
  compile ("Begin MonoManager ReloadAssembly"). It did not recur.
- **Values on real tracks.** Real tracks are used for measurements only;
  no test checks values on them.

## 7. Decisions to confirm

Phase 7 §21 lists seven decisions and Phase 8 §10 four. The builds
followed the recommended answer to each, but none was confirmed by the
owner.

## 8. In the audio pipeline

- **Tag or publish the pipeline commit the fixtures come from**
  (`86c8cce`, Phase 7 §22). A tag publishes the pipeline to PyPI, so it
  is the owner's call.
- **Commit the subset work and its fixture** (`fixtures/export`,
  Phase 8 §9). The copy here was taken from the uncommitted working tree
  on 2026-12-11; copy it again if it changes before it is committed.
