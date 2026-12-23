# Sonosthesia XAS Timeline Signals

Plays `.xas` audio-analysis files on a Timeline as Control Signals: it joins
`com.sonosthesia.xas` to `com.sonosthesia.signals`.

A `.xas` file (format version 2) anywhere under `Assets/` except
`StreamingAssets` imports as an `Xas2Analysis`. Add an `Xas2Track` to a
Timeline, bind it to a `ControlSignalTarget` and give its clips the analysis;
the target's graph asks for signals with the XAS 2 nodes. See
`Docs/ControlSignals/Manual.md` §5.1. Files of the older format, version 1, are
no longer read: analyse the audio again with the pipeline.

**Text from the file.** *XAS Label Text* and *XAS Metadata Text* show a
section's name, a chord, a lyric line or a metadata value on a TextMesh Pro
text. They read the track bound to a target, without a graph, and scrub in Edit
Mode. They live in their own assembly, `Sonosthesia.Signals.Xas.Text.Runtime`
(`Runtime/V2/Text`). See `Manual.md` §5.5.
