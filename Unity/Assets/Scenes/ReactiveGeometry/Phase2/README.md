# Reactive Geometry, Phase 2 demo scenes

Three scenes on simulation: one simulated icosphere and the Phase 2
panel, driven by `Phase2SceneController`.

**They are described in `Docs/ReactiveGeometry/Demos.md`**: what each
shows, how to use it, and how each was last checked. That page is the
one that is kept current. The manual checks that were in this file until
2026-12-16, written when the phase was built, are in the git history.

- The scenes are built by
  `Assets/Editor/ReactiveGeometry/ReactiveGeometryPhase2Builder.cs`
  (menu **Sonosthesia > Reactive Geometry > Phase 2**). A builder writes
  its scene afresh: change the builder, not the scene.
- The scene tests (`Assets/Tests/ReactiveGeometry`) open and play every
  scene; their expectations are in `ReactiveGeometryDemoCatalogue`, at
  the root of this section's folder.
