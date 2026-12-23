# Sonosthesia Pitch

What every section that shows or computes a pitch shares, in the assembly
`Sonosthesia.Pitch`, which refers to nothing and has no engine references.

A pitch is a MIDI note number: 60 is middle C, C4, and 69 is A4, 440 Hz.

| Type | Holds |
| --- | --- |
| `NoteNames` | `Of(61)` is `C#4`, `OfPitchClass(1)` is `C#`; sharps only |
| `NoteFrequency` | `OfNote(69)` is 440 Hz, `NoteOf(440)` is 69 |

Tunings, scales and the notations a pitch can be typed in are Virtual
Instrument's (`Sonosthesia.Instrument.Pitch`). The sound engine converts
in its own Burst code (`EngineMath.MidiToHz`), in single precision.
