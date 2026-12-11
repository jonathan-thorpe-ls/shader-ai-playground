# Sonosthesia XAS Reader

`com.sonosthesia.xas` reads `.xas` audio-analysis files. It is independent of
Timeline and other editor APIs so the same reader can back timeline tracks,
runtime players, XR applications, and tools.

The package holds two readers, one per format version. They share nothing,
and a file is one version or the other: `Xas2File.Probe` tells them apart.

| Version | Reader | Specification (in `sonosthesia-audio-pipeline`) |
| --- | --- | --- |
| 1 | `XasReader` (`Runtime/`) | `schemas/streamingbinary.md` |
| 2 | `Xas2File` and the `Xas2*` types (`Runtime/V2/`) | `schemas/xas2.md` |

## Version 1

`XasReader` reads a file with two fixed streams without loading frame and
event payloads into memory.

```csharp
using var reader = new XasReader("Assets/Audio/MyTrack.xas");

if (reader.TryEvaluateContinuous(playheadSeconds, out XasContinuousFrame frame))
{
    // Interpolated rms, lows, mids, highs, and centroid.
}

var peakBuffer = new XasPeakEvent[64];
int peakCount = reader.GetEventsOverlapping(
    rangeStartSeconds,
    rangeEndSeconds,
    peakBuffer);
```

`TryEvaluateContinuous` and event queries allocate no managed objects after the
required chunks have been cached. Event queries write into caller-owned memory
and report `peakCount`. If the range contains more events than the destination,
the returned count is truncated; use `GetEventCountOverlapping` to size a buffer.

The reader owns its file stream and is not thread-safe. Dispose it when the
analysis source is unloaded.

## Version 2

A version 2 file is a container of named streams that differ per file:
continuous components, point events and segments, baked responses and
metadata. `Xas2File` opens a byte array, validates the header, descriptor and
index, and decodes a stream whole the first time one of its signals is asked
for.

```csharp
Xas2File file = Xas2File.Open(bytes, verifyCrc: true);

// A continuous signal, raw and scaled to its declared range.
Xas2Component loudness = file.GetComponent("mix.loudness");
double value = loudness.Sample(playheadSeconds);
double normalised = loudness.Normalise(value);

// Events, filtered by label. One view per distinct filter.
Xas2Events hits = file.GetEvents("drums.hits");
Xas2EventFilter.TryCreate(hits.Info, null, new[] { "kick" }, null,
    out Xas2EventFilter filter, out string error);
Xas2EventView kicks = file.GetView("drums.hits", filter);

// Beats until the next kick, and an envelope that peaks on each kick.
double beats = Xas2Ops.UntilNext(file, kicks, playheadSeconds, Xas2Unit.Beat);

Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
spec.Attack = Xas2Duration.Parse("40 ms");
spec.LeadIsAttack = true;
spec.Decay = Xas2Duration.Parse("1/2 beat");
var envelope = new Xas2Envelope(file, kicks, spec);
double response = envelope.Evaluate(playheadSeconds);
```

| Type | Role |
| --- | --- |
| `Xas2File` | the open file; `Probe`, `Open`, `GetComponent`, `GetEvents`, `GetView`, `GetPosition` |
| `Xas2Catalogue` | what the descriptor declares: components, event streams, analysers, metadata |
| `Xas2Component` | one continuous signal: `Sample`, `Normalise`, and for position signals `SamplePosition` and `TimeOf` |
| `Xas2Events`, `Xas2EventView`, `Xas2EventFilter` | the records of a stream, and the records a filter keeps |
| `Xas2Ops` | the operations of the specification as functions of a time: musical durations, distance, segment at a time, progress, since, until, rate |
| `Xas2Window`, `Xas2Envelope` | a window and an envelope, prepared once and evaluated without allocation |
| `Xas2Glide` | a record's value held to the next record, with a glide into each one over a window before, around or after it, the short way round a wrapped value. Not in the specification: the values come from the caller |
| `Xas2Duration` | seconds or a musical length (`40 ms`, `1/2 beat`, `4 bars`) |

Every value is a function of the time asked for. Nothing depends on the
order of calls, so playing, scrubbing in either direction and seeking give
the same results. Structural problems in a file are reported as an
`InvalidDataException` that says what is wrong. Evaluation allocates nothing
once the streams a query needs are decoded.

The reader is checked against the reference reader (`XasFile` in the
pipeline). `sonosthesia-audio conformance -o <folder>` writes a synthetic
fixture and an expected-values file; both are in `Tests/EditMode/Fixtures`
and `Xas2ConformanceTests` compares the reader with them. Regenerate both
together when the specification changes.

### Subsets

A subset is a version 2 file written from a full analysis that holds some
of its signals only (specification section 9). The pipeline's
`sonosthesia-audio subset` and its viewers write them; this reader opens
one as any other file. Stored values are those of the full file, bit for
bit, so every kept signal answers as before; a signal left out fails as
an unknown name. Stream ids keep the values they had, so they have gaps:
the reader looks streams up by id, never by position.

`Xas2Catalogue.Subset` says what a file is a subset of: the full file's
name, size, descriptor checksum and counts, what was kept, the selection
applied and the tool. It is null for a full analysis. A `subset` object
that lacks a field is read as far as it goes; it never refuses the file.

`Tests/EditMode/Fixtures/export` is a copy of the pipeline's
`fixtures/export`: `subset.xas`, made from `conformance.xas` with
`selection.xsel.json`, and `export.expected.json`. `Xas2SubsetTests` reads
it. Copy it again whenever `conformance.xas` is regenerated.

## Scope

Timeline tracks, clips, importers, and assets are intentionally outside this
package's scope. They are in `com.sonosthesia.signals.xas`.
