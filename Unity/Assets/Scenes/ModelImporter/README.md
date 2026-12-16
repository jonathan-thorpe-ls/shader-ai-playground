# Model importer demo scenes

Six generated scenes, `01_ImportedBlob` to `06_ImportedGrove`, with the
control graphs, Timelines, materials, Shader Graphs and scripts they
use.

**They are described in `Docs/ModelImporter/Demos.md`**: what each
shows, what it needs, the manual checks to make in Play Mode, and how
each was last checked. That page is the one that is kept current; the
descriptions that were in this file until 2026-12-15 moved there.

- The scenes are built by `Assets/Editor/ModelImporterDemoBuilder.cs`,
  `ModelImporterPathDemoBuilder.cs`, `ModelImporterGlowDemoBuilder.cs`,
  `ModelImporterClipDemoBuilder.cs`, `ModelImporterRegionDemoBuilder.cs`
  and `ModelImporterPerformanceDemoBuilder.cs` (menu
  **Sonosthesia > Model Importer**). A builder writes its scene and
  assets afresh: do not edit them by hand.
- The models are in `Assets/Models`, built from the recipes in
  `Blender/` by `Blender/build.py`.
- How imported models work is in `Docs/ModelImporter/Design.md`.
