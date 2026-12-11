# Sonosthesia XAS Timeline Signals

Bridges `com.sonosthesia.xas` into the provider-neutral
`com.sonosthesia.signals` package.

Create an `XasAnalysisAsset` and point it to an `.xas` file below
`Assets/StreamingAssets`, then add an `XasTrack` to a Timeline and bind it to a
`ControlSignalTarget`.

Overlapping clips use normalized continuous blending, merge pulse strengths by
maximum, and mark forward pulse starts. XAS reader and Timeline details remain
outside the core graph/runtime package.

## XAS version 2

A `.xas` version 2 file anywhere under `Assets/` except `StreamingAssets`
imports as an `Xas2Analysis`. Add an `Xas2Track` to a Timeline, bind it to a
`ControlSignalTarget` and give its clips the analysis; the target's graph asks
for signals with the XAS 2 nodes. See `Docs/ControlSignals/Manual.md` §5.2.

**Subsets.** A project usually ships a subset of each analysis: a lighter file
with the signals its graphs ask for. Select the Timeline assets and run
*Assets > Sonosthesia > Write XAS Selection...* to write a `.xsel.json`
selection from the graphs (`Xas2SelectionWriter`), apply it with the audio
pipeline (`sonosthesia-audio subset Track.xas --selection piece.xsel.json`),
and put the subset in the project under the name the clips already use. The
analysis Inspector says when a file is a subset, and a request for a signal the
subset left out reports `not in this subset`.
