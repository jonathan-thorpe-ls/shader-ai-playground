# Virtual Instrument - Demos

**No demo scene exists.** The section was started on 2026-12-19 and
nothing of it is built.

When scenes are built they will be under
`Unity/Assets/Scenes/VirtualInstrument`, in one subfolder per phase,
made by a builder in `Unity/Assets/Editor/VirtualInstrument` and
opened by tests in `Unity/Assets/Tests/VirtualInstrument`. Each will
be described here when it exists: its path, how to build and run it,
what it shows, what it needs, and how it was last checked.

The four scenes that the first phase proposes are in
[its plan](Phase1-ContactsToNotes.md) §5.5.

Two scenes of other sections show the two ends of what this section
joins, as they are today:

- [`ScrapeTable`](../Sound/Demos.md) (Sound): physics contacts that
  play the scraped resonator, each strike at the sample of its physics
  step, with no channel between them.
- `3 Collisions` and the Phase 3 touch scenes
  ([Control Channels Demos](../ControlChannels/Demos.md)): collisions
  and touches as streams, with no sound.
