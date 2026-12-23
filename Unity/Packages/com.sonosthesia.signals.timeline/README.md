# Sonosthesia Control Signals Timeline

Curves authored on Unity Timeline as a source of Control Signals. A **Control
Curve Track** binds to a `ControlSignalTarget`; each of its clips holds named
channels (float, vector, colour, rotation) in 64 animatable slots, edited in
Timeline's Curves view. A quaternion channel uses three slots, as Euler angles.

The package depends on `com.sonosthesia.signals` and Timeline only, not on XAS
or procedural geometry. How to use it is in `Docs/ControlSignals/Manual.md`,
how it works in `Docs/ControlSignals/Design.md`.
