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

**Text from the file.** *XAS Label Text* and *XAS Metadata Text* show a
section's name, a chord, a lyric line or a metadata value on a TextMesh Pro
text. They read the track bound to a target, without a graph, and scrub in Edit
Mode. They live in their own assembly, `Sonosthesia.Signals.Xas.Text.Runtime`
(`Runtime/V2/Text`). See `Manual.md` §5.6.
