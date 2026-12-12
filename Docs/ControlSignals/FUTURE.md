# Control Signals: Future Work on XAS Support

The one list of XAS work that is planned for later but not scheduled in
any phase. The phase documents point here and no longer keep their own
lists. When an item is taken up, it moves into a phase plan and leaves
this file.

Collected on 2026-12-11 from Phases 1, 6, 7 and 8 and from `Design.md`
§17, and updated after Phases 8 and 9 were built the same day and after
Phase 10 (lanes and the showcase) on 2026-12-12.

## 1. Reading and playing

| Item | From | Note |
| --- | --- | --- |
| **Decode long files in chunks.** Today a bound stream is decoded whole on first use and kept, with no chunk cache | Phase 7 §4, §19; `Design.md` §17 | Matters for very long files only |
| **Lookahead across clips on one track.** A request sees only the part of the file its clip plays, so near the end of a song `until` reports the track length | Phase 7 §4, §8.7, §19; `Design.md` §17 | |
| **Wide values as graph types.** `mix.spectrum` and `harmony.chroma` are read one element at a time; pass them as a texture or buffer slot | Phase 7 §4, §19 | Phase 10 added lanes, which carry up to 64 elements as separate signals and stop there. [Phase 10](Phase10-SignalLanesAndShowcaseScene.md) §12 names where the two join: a slot that takes every lane of an output as one buffer, then a request that fills a buffer directly for wider signals |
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

### Lanes (after Phase 10)

| Item | From |
| --- | --- |
| **A runtime loop over lanes**: one operation run over N adjacent registers, instead of N copies. The builder knows the lanes, so no graph changes. Measure first: the largest Phase 9 graph costs well under a millisecond | Phase 10 §12 |
| **Nested lanes** (stems × pitch classes on one wire). D8 uses one wire per stem | Phase 10 §12 |
| **More than 16 lanes on the gathered nodes** (Lane Switch, Lane Select, Lane Merge, Lane Dispatch), by raising `MaximumPortCount` | Phase 10 §12 |
| **Lanes on the XAS version 1 preset nodes and on Control Curve channels.** A curve channel can already be read with an Input node and a lane set | Phase 10 §12 |
| **Lane sets as editable lists** in the node, if a Graph Toolkit version offers a list option whose items survive save and reload (spike G1 could not be checked from the command line) | Phase 10 §5.2, §16 |

## 3. Consumers

| Item | From |
| --- | --- |
| **Word-by-word lyrics:** highlighting `vocals.words` inside a line. Labels as text, lines of lyrics included, were built in [Phase 9](Phase9-XasTextConsumersAndDemos.md) §5 (XAS Label Text) | Phase 7 §4, §19; Phase 9 §12 |
| **Text in the graph:** a text type, so that names can be routed and combined rather than shown by components beside the graph | Phase 9 §3, §12 |
| **Visual Effect Graph, 2D physics, joints as slots** (a motor or a spring target) | Phase 9 §12: add when a scene needs one |
| **Impulses at their time within the frame.** Physics slots apply events at the next physics step | Phase 9 §12 |
| **`glide`, `span` and `map.*` in the pipeline's specification**, with conformance cases, if a second reader needs them | Phase 9 §15, §16 row 5 |
| **A committed subset of a demo track** (no audio), so the Phase 9 scenes build and test on any machine. Changes the rule that real tracks stay out of git: the owner's call | Phase 9 §16 row 1 |

## 3a. The showcase (after Phase 10)

| Item | From |
| --- | --- |
| **A player build of the showcase.** The loading code has a player path (`SceneManager`, the scenes from *Add Showcase Scenes To Build Settings*); it has never run | Phase 10 §12, §15 row 4 |
| **D0 in the showcase**, by pausing the music while it shows; a cross-dissolve between views; thumbnails; a transport (pause, seek) in the panel | Phase 10 §12 |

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
| **Selections that include text.** *Write XAS Selection* reads the graphs only, so the streams and metadata that XAS Label Text and XAS Metadata Text read (`drums.patterns`, `beat.feel` and `harmony.key` in the Phase 9 scenes) are left out, and a subset made from the selection leaves those labels empty. Collect the text components' streams from the scenes too | Phase 9 §17.4 |
| **Selections without opening scenes.** Bindings live on directors in scenes, so *Write XAS Selection* skips a Timeline that no open scene plays | Phase 8 §11.2 |

## 6. Checks Phases 7 to 9 did not make

From Phase 7 §20.7, Phase 8 §11.5 and Phase 9 §17. Each is a check, not a feature.

- **A player build.** Build size, double inclusion (spike S4) and the
  size saved by a subset are unchecked, and nothing has run outside the
  Editor.
- **Looking at the UI.** The Inspectors (including Phase 8's subset line,
  selection foldout and *Write selection...* button), the clip preview
  and the generated graph were checked from code, never on screen; the
  demo scene was stepped by tests, never watched. Phase 8 M2's gate asked
  for this and it was not done. Phase 9's demo scenes were captured from
  the game camera and looked at (§17 there); its Inspectors were not.
- **The *Write XAS Selection* dialogs** (save panel, replace
  confirmation) have not been driven by hand.
- **Text while scrubbing by hand** (Phase 9 spike T1). Driven from the
  command line with the Editor in the background, Edit Mode does not run
  its player loop, so neither the target nor the text updated after a
  seek. Scrub a Phase 9 display scene by hand and check that the labels
  follow.
- **Sound and signals in step** (Phase 9 spike K3). The directors use
  the DSP clock and played without resets, but the offset between the
  audio and the signals was not measured.
- **One unexplained Editor hang** during a domain reload after a slow
  compile ("Begin MonoManager ReloadAssembly"). It did not recur.
- **Values on real tracks.** No test checks values on a real track. The
  Phase 9 scene tests check that every output is finite and that played
  equals sought, not what the values are.

## 7. Decisions to confirm

Phase 7 §21 lists seven decisions, Phase 8 §10 four and Phase 9 §16
nine. The builds followed the recommended answer to each, but none was
confirmed by the owner (Phase 9's preset nodes, gap 2, were left out by
the owner).

## 8. In the audio pipeline

- **Tag or publish the pipeline commit the fixtures come from**
  (`86c8cce`, Phase 7 §22). A tag publishes the pipeline to PyPI, so it
  is the owner's call.
- **Commit the subset work and its fixture** (`fixtures/export`,
  Phase 8 §9). The copy here was taken from the uncommitted working tree
  on 2026-12-11; copy it again if it changes before it is committed.
