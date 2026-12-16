# Reactive Geometry, Phase 4 demo scenes

Four scenes on parametric surfaces and sources: a gallery of surfaces, a
torus-knot tube with its path overlay, a noise source and an impulse and
wave source acting on simulated surfaces. They have no panel: select an
object and use its Inspector.

**They are described in `Docs/ReactiveGeometry/Demos.md`**: what each
shows, how to use it, and how each was last checked. That page is the
one that is kept current. The notes that were in this file until
2026-12-16, written when the phase was built, are in the git history.

- The scenes are built by
  `Assets/Editor/ReactiveGeometry/ReactiveGeometryPhase4Builder.cs`
  (menu **Sonosthesia > Reactive Geometry > Phase 4**). A builder writes
  its scene afresh: change the builder, not the scene.
- The scene tests (`Assets/Tests/ReactiveGeometry`) open and play every
  scene; their expectations are in `ReactiveGeometryDemoCatalogue`, at
  the root of this section's folder.
