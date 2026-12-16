// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;

// The engine's test tap (SubtractiveSynth.tap) is used by the core tests and, since phase 4
// (M4), by the demo scenes' tests (each swarm voice's own output).
[assembly: InternalsVisibleTo("Sonosthesia.Sound.Tests")]
[assembly: InternalsVisibleTo("Sonosthesia.Sound.Demos.Tests")]