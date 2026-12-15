# Sonosthesia Control Signals

Provider-neutral control signal graphs, fixed-buffer execution and typed slot
routing. The package does not depend on XAS, Timeline or procedural geometry.

Implement `IControlSignalProvider` to publish values, feed a
`ControlSignalFrame` into `ControlSignalTarget`, and implement
`IControlSlotTarget` on consumer adapters.

Control graphs are authored as `.controlgraph` assets through
`Assets/Create/Sonosthesia/Control Signal Graph`. Graph Toolkit is Editor-only;
the importer produces `CompiledControlGraph`, which is the runtime executor
asset.

## Slots for text, light, materials and physics

`Runtime/Slots` is a separate assembly (`Sonosthesia.Signals.Slots.Runtime`),
so that only it depends on TextMesh Pro and the physics, particle, wind and
cloth modules. Its components:

- Text Value Control Slot: numbers on a TextMesh Pro text through a format.
- Light Control Slot and Material Property Control Slot.
- Rigidbody Control Slot and Control Force Field.
- Wind Zone, Particle System, Physics World and Cloth Control Slots.

The physics slots act in Play Mode only. See
`Docs/ControlSignals/Manual.md` §7.
