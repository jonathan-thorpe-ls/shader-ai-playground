using System;
using System.Collections.Generic;
using System.IO;

namespace Sonosthesia.Xas
{
    public enum Xas2Codec : byte
    {
        Float32 = 0,
        UInt16 = 1,
        UInt8 = 2
    }

    public enum Xas2Interpolation : byte
    {
        Linear = 0,
        Step = 1,
        Wrap = 2
    }

    public enum Xas2Semantics : byte
    {
        Point = 0,
        Segment = 1
    }

    /// <summary>Units a duration or a distance can be asked in (specification 6.4 and 6.9).</summary>
    public enum Xas2Unit : byte
    {
        Seconds = 0,
        Pulse = 1,
        Beat = 2,
        Bar = 3,
        Phrase = 4,
        Section = 5
    }

    /// <summary>One named signal of a continuous stream, as the descriptor declares it.</summary>
    public sealed class Xas2ComponentInfo
    {
        public string Name { get; internal set; }
        public string StreamName { get; internal set; }
        public int StreamId { get; internal set; }
        /// <summary>Position of the stream in the catalogue's stream table.</summary>
        internal int StreamSlot;
        /// <summary>Position of the component in its stream.</summary>
        public int IndexInStream { get; internal set; }
        public Xas2Codec Codec { get; internal set; }
        public Xas2Interpolation Interpolation { get; internal set; }
        public int Dimension { get; internal set; } = 1;
        /// <summary>Byte offset of the component in a frame.</summary>
        public int FrameOffset { get; internal set; }
        public string Unit { get; internal set; } = string.Empty;
        public bool HasRange { get; internal set; }
        public double RangeLow { get; internal set; }
        public double RangeHigh { get; internal set; } = 1;
        public double QuantLow { get; internal set; }
        public double QuantHigh { get; internal set; } = 1;
        /// <summary>Wrap period of a <see cref="Xas2Interpolation.Wrap"/> component.</summary>
        public double WrapPeriod { get; internal set; } = 1;
        public bool Monotonic { get; internal set; }
        /// <summary>Inherent analysis window in seconds, or 0.</summary>
        public double Window { get; internal set; }
        public string Alignment { get; internal set; } = string.Empty;
        public string Live { get; internal set; } = string.Empty;
        public bool Baked { get; internal set; }
        /// <summary>The recipe of a baked response, or null.</summary>
        public Xas2JsonValue Recipe { get; internal set; }
        public string Source { get; internal set; } = string.Empty;
        public string Analyser { get; internal set; } = string.Empty;
        public long FirstTick { get; internal set; }
        public long PeriodTicks { get; internal set; }
        public int FrameCount { get; internal set; }
        /// <summary>Time of the first frame in seconds.</summary>
        public double Start { get; internal set; }
        /// <summary>Seconds between frames.</summary>
        public double Period { get; internal set; }

        public int BytesPerValue => Codec == Xas2Codec.Float32 ? 4 : Codec == Xas2Codec.UInt16 ? 2 : 1;
        /// <summary>Size of one quantisation step; 0 for <see cref="Xas2Codec.Float32"/>.</summary>
        public double QuantStep => Codec == Xas2Codec.Float32
            ? 0
            : (QuantHigh - QuantLow) / (Codec == Xas2Codec.UInt16 ? 65535.0 : 255.0);

        public override string ToString() => Name;
    }

    /// <summary>One event stream (points or segments), as the descriptor declares it.</summary>
    public sealed class Xas2EventStreamInfo
    {
        public string Name { get; internal set; }
        public int StreamId { get; internal set; }
        internal int StreamSlot;
        public Xas2Semantics Semantics { get; internal set; }
        public int RecordSize { get; internal set; }
        public string[] Channels { get; internal set; } = Array.Empty<string>();
        public string[] Labels { get; internal set; } = Array.Empty<string>();
        public string[] Attributes { get; internal set; } = Array.Empty<string>();
        /// <summary>Records in the file (from the index).</summary>
        public int Count { get; internal set; }
        public string Source { get; internal set; } = string.Empty;
        public string Analyser { get; internal set; } = string.Empty;
        public string Live { get; internal set; } = string.Empty;

        public int ChannelIndex(string name) => Array.IndexOf(Channels, name);
        public int LabelIndex(string name) => Array.IndexOf(Labels, name);
        public int AttributeIndex(string name) => Array.IndexOf(Attributes, name);

        public override string ToString() => Name;
    }

    public sealed class Xas2AnalyserInfo
    {
        public string Capability { get; internal set; } = string.Empty;
        public string Name { get; internal set; } = string.Empty;
        public string Version { get; internal set; } = string.Empty;
        public string Licence { get; internal set; } = string.Empty;
        public string Model { get; internal set; } = string.Empty;
        public Xas2JsonValue Parameters { get; internal set; } = Xas2JsonValue.Null;
    }

    /// <summary>
    /// What a subset file was taken from and what it kept (specification
    /// section 9): the <c>subset</c> object of its descriptor. A field the
    /// object lacks reads as zero, empty or null; it never refuses the file.
    /// </summary>
    public sealed class Xas2SubsetInfo
    {
        /// <summary>Name of the full analysis the subset was made from.</summary>
        public string SourceFile { get; internal set; } = string.Empty;
        /// <summary>Size of the full analysis in bytes, or 0.</summary>
        public long SourceFileSize { get; internal set; }
        /// <summary>CRC-32C of the full analysis's descriptor, as hex text, or empty.</summary>
        public string SourceDescriptorCrc32 { get; internal set; } = string.Empty;
        /// <summary>Streams and signals of the full analysis, or 0.</summary>
        public int SourceStreams { get; internal set; }
        public int SourceSignals { get; internal set; }
        /// <summary>Streams and signals the subset kept, as its descriptor says, or 0.</summary>
        public int KeptStreams { get; internal set; }
        public int KeptSignals { get; internal set; }
        /// <summary>The selection applied: names and shell patterns kept and dropped.</summary>
        public string[] Keep { get; internal set; } = Array.Empty<string>();
        public string[] Drop { get; internal set; } = Array.Empty<string>();
        /// <summary>Whether musical time was kept with the selection; null when not recorded.</summary>
        public bool? MusicalTime { get; internal set; }
        /// <summary>The program that wrote the subset (not the one that made the values).</summary>
        public string ToolName { get; internal set; } = string.Empty;
        public string ToolVersion { get; internal set; } = string.Empty;

        /// <summary>Reads a descriptor's <c>subset</c> object; null when it is not an object.</summary>
        public static Xas2SubsetInfo Parse(Xas2JsonValue subset)
        {
            if (!subset.IsObject)
                return null;
            Xas2JsonValue of = subset["of"];
            Xas2JsonValue kept = subset["kept"];
            Xas2JsonValue selection = subset["selection"];
            Xas2JsonValue musicalTime = selection["musicalTime"];
            return new Xas2SubsetInfo
            {
                SourceFile = of["file"].AsString(string.Empty),
                SourceFileSize = of["fileSize"].AsLong(),
                SourceDescriptorCrc32 = of["descriptorCrc32"].AsString(string.Empty),
                SourceStreams = of["streams"].AsInt(),
                SourceSignals = of["signals"].AsInt(),
                KeptStreams = kept["streams"].AsInt(),
                KeptSignals = kept["signals"].AsInt(),
                Keep = selection["keep"].AsStringArray(),
                Drop = selection["drop"].AsStringArray(),
                MusicalTime = musicalTime.IsBoolean ? musicalTime.AsBool() : null,
                ToolName = subset["tool"]["name"].AsString(string.Empty),
                ToolVersion = subset["tool"]["version"].AsString(string.Empty)
            };
        }

        /// <summary>"14 of 213 signals of Track.xas", from what the descriptor records.</summary>
        public string Summary(int signalsInFile)
        {
            int kept = KeptSignals > 0 ? KeptSignals : signalsInFile;
            string of = SourceSignals > 0 ? $"{kept} of {SourceSignals} signals" : $"{kept} signals";
            return string.IsNullOrEmpty(SourceFile) ? of : $"{of} of {SourceFile}";
        }
    }

    internal sealed class Xas2StreamEntry
    {
        public int Id;
        public string Name;
        public bool Continuous;
        public int UnitSize;        // frame or record size in bytes
        public long FirstTick;
        public long PeriodTicks;
        public int RecordCount;     // frames or records, from the index
        public Xas2EventStreamInfo Events;
        public readonly List<Xas2ComponentInfo> Components = new();
        public readonly List<Xas2ChunkEntry> Chunks = new();
    }

    internal struct Xas2ChunkEntry
    {
        public byte Kind;
        public byte Codec;
        public long ChunkOffset;
        public int StoredSize;
        public int RecordCount;
        public long FirstTick;
        public long LastTick;
        public int PayloadSize;
    }

    /// <summary>
    /// The descriptor of an XAS version 2 file as typed data: what the file
    /// holds, without any of its values. Always loaded when a file is opened.
    /// </summary>
    public sealed class Xas2Catalogue
    {
        public const string FormatName = "sonosthesia-streaming-audio-analysis";

        private readonly Dictionary<string, Xas2ComponentInfo> _componentsByName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Xas2EventStreamInfo> _eventsByName = new(StringComparer.Ordinal);
        private readonly List<Xas2ComponentInfo> _components = new();
        private readonly List<Xas2EventStreamInfo> _events = new();
        private readonly List<Xas2AnalyserInfo> _analysers = new();
        internal readonly List<Xas2StreamEntry> Streams = new();
        internal readonly Dictionary<int, int> StreamSlots = new();

        public Xas2JsonValue Descriptor { get; private set; }
        public int SampleRate { get; private set; }
        public double Duration { get; private set; }
        public int AnalysisHop { get; private set; }
        public string ToolName { get; private set; } = string.Empty;
        public string ToolVersion { get; private set; } = string.Empty;
        public string SourceFile { get; private set; } = string.Empty;
        public string Profile { get; private set; } = string.Empty;
        public string LicenceMode { get; private set; } = string.Empty;
        public string StemsMode { get; private set; } = string.Empty;
        public string[] StemNames { get; private set; } = Array.Empty<string>();
        public string[] Baked { get; private set; } = Array.Empty<string>();
        /// <summary>Whole-track facts: scalars, strings and small lists.</summary>
        public Xas2JsonValue Metadata { get; private set; } = Xas2JsonValue.Null;
        public IReadOnlyList<Xas2AnalyserInfo> Analysers => _analysers;
        public IReadOnlyList<Xas2ComponentInfo> Components => _components;
        public IReadOnlyList<Xas2EventStreamInfo> EventStreams => _events;
        public int StreamCount => Streams.Count;
        /// <summary>Signals in the file: continuous components and event streams.</summary>
        public int SignalCount => _components.Count + _events.Count;
        /// <summary>What this file is a subset of; null for a full analysis.</summary>
        public Xas2SubsetInfo Subset { get; private set; }
        public bool IsSubset => Subset != null;

        public bool TryGetComponent(string name, out Xas2ComponentInfo info) =>
            _componentsByName.TryGetValue(name ?? string.Empty, out info);

        public bool TryGetEvents(string name, out Xas2EventStreamInfo info) =>
            _eventsByName.TryGetValue(name ?? string.Empty, out info);

        /// <summary>Name of the position signal a musical unit is measured on.</summary>
        public static string PositionName(Xas2Unit unit) => unit switch
        {
            Xas2Unit.Pulse => "pulse.position",
            Xas2Unit.Beat => "beat.position",
            Xas2Unit.Bar => "bar.position",
            Xas2Unit.Phrase => "phrase.position",
            Xas2Unit.Section => "section.position",
            _ => null
        };

        public bool SupportsUnit(Xas2Unit unit) =>
            unit == Xas2Unit.Seconds || _componentsByName.ContainsKey(PositionName(unit));

        /// <summary>A number (or a flag, as 0 or 1) at a dotted path in the metadata.</summary>
        public bool TryGetMetadataNumber(string path, out double value)
        {
            Xas2JsonValue found = Metadata.Path(path);
            if (found.IsNumber || found.IsBoolean)
            {
                value = found.AsDouble();
                return true;
            }
            value = 0;
            return false;
        }

        internal static Xas2Catalogue Parse(Xas2JsonValue root, uint ticksPerSecond)
        {
            if (!root.IsObject)
                throw new InvalidDataException("The XAS descriptor is not a JSON object.");
            string format = root["format"].AsString(string.Empty);
            if (format != FormatName)
                throw new InvalidDataException($"Unknown XAS descriptor format '{format}'.");
            if (root["version"].AsInt() != 2)
                throw new InvalidDataException($"The XAS descriptor is version {root["version"].AsInt()}, not 2.");
            var catalogue = new Xas2Catalogue
            {
                Descriptor = root,
                SampleRate = root["sampleRate"].AsInt(),
                Duration = root["duration"].AsDouble(),
                AnalysisHop = root["analysisHop"].AsInt(),
                ToolName = root["tool"]["name"].AsString(string.Empty),
                ToolVersion = root["tool"]["version"].AsString(string.Empty),
                SourceFile = root["source"]["file"].AsString(string.Empty),
                Profile = root["profile"].AsString(string.Empty),
                LicenceMode = root["licenceMode"].AsString(string.Empty),
                StemsMode = root["stems"]["mode"].AsString(string.Empty),
                StemNames = root["stems"]["names"].AsStringArray(),
                Baked = root["baked"].AsStringArray(),
                Metadata = root["metadata"],
                Subset = Xas2SubsetInfo.Parse(root["subset"])
            };
            if (catalogue.SampleRate != ticksPerSecond)
                throw new InvalidDataException(
                    $"The descriptor's sample rate ({catalogue.SampleRate}) differs from the header's ticks per second ({ticksPerSecond}).");

            Xas2JsonValue analysers = root["analysers"];
            for (int index = 0; index < analysers.Count; index++)
            {
                Xas2JsonValue a = analysers[index];
                catalogue._analysers.Add(new Xas2AnalyserInfo
                {
                    Capability = a["capability"].AsString(string.Empty),
                    Name = a["name"].AsString(string.Empty),
                    Version = a["version"].AsString(string.Empty),
                    Licence = a["licence"].AsString(string.Empty),
                    Model = a["model"].AsString(string.Empty),
                    Parameters = a["params"]
                });
            }

            Xas2JsonValue streams = root["streams"];
            if (!streams.IsArray)
                throw new InvalidDataException("The XAS descriptor has no stream list.");
            for (int index = 0; index < streams.Count; index++)
                catalogue.AddStream(streams[index], ticksPerSecond);
            return catalogue;
        }

        private void AddStream(Xas2JsonValue s, uint ticksPerSecond)
        {
            string name = s["name"].AsString(string.Empty);
            string kind = s["kind"].AsString(string.Empty);
            string encoding = s["encoding"].AsString(string.Empty);
            if (!s["id"].IsNumber)
                throw new InvalidDataException($"Stream '{name}' has no id.");
            int id = s["id"].AsInt();
            if (StreamSlots.ContainsKey(id))
                throw new InvalidDataException($"Stream id {id} is declared twice.");
            var entry = new Xas2StreamEntry { Id = id, Name = name };
            int slot = Streams.Count;

            if (kind == "continuous")
            {
                if (encoding != "frame-v2")
                    throw new InvalidDataException($"Stream '{name}' has unknown encoding '{encoding}'.");
                entry.Continuous = true;
                entry.FirstTick = s["firstTick"].AsLong();
                entry.PeriodTicks = s["periodTicks"].AsLong();
                if (entry.PeriodTicks <= 0)
                    throw new InvalidDataException($"Stream '{name}' has no frame period.");
                Xas2JsonValue components = s["components"];
                int offset = 0;
                for (int index = 0; index < components.Count; index++)
                {
                    Xas2JsonValue c = components[index];
                    var info = new Xas2ComponentInfo
                    {
                        Name = c["name"].AsString(string.Empty),
                        StreamName = name,
                        StreamId = id,
                        StreamSlot = slot,
                        IndexInStream = index,
                        Codec = ParseCodec(c["codec"].AsString(string.Empty), name),
                        Interpolation = ParseInterpolation(c["interpolation"].AsString("linear"), name),
                        Dimension = Math.Max(1, c["dimension"].AsInt(1)),
                        FrameOffset = offset,
                        Unit = c["unit"].AsString(string.Empty),
                        WrapPeriod = c["period"].AsDouble(1),
                        Monotonic = c["monotonic"].AsBool(),
                        Window = c["window"].AsDouble(),
                        Alignment = c["alignment"].AsString(string.Empty),
                        Live = c["live"].AsString(string.Empty),
                        Baked = c["baked"].AsBool(),
                        Recipe = c["recipe"].IsObject ? c["recipe"] : null,
                        Source = s["source"].AsString(string.Empty),
                        Analyser = s["analyser"].AsString(string.Empty),
                        FirstTick = entry.FirstTick,
                        PeriodTicks = entry.PeriodTicks,
                        Start = entry.FirstTick / (double)ticksPerSecond,
                        Period = entry.PeriodTicks / (double)ticksPerSecond
                    };
                    if (c["range"].Count == 2)
                    {
                        info.HasRange = true;
                        info.RangeLow = c["range"][0].AsDouble();
                        info.RangeHigh = c["range"][1].AsDouble(1);
                    }
                    if (info.Codec != Xas2Codec.Float32)
                    {
                        if (c["quant"].Count != 2)
                            throw new InvalidDataException($"Component '{info.Name}' has an integer codec but no 'quant'.");
                        info.QuantLow = c["quant"][0].AsDouble();
                        info.QuantHigh = c["quant"][1].AsDouble(1);
                    }
                    if (string.IsNullOrEmpty(info.Name) || _componentsByName.ContainsKey(info.Name))
                        throw new InvalidDataException($"Stream '{name}' has an unnamed or repeated component '{info.Name}'.");
                    offset += info.Dimension * info.BytesPerValue;
                    entry.Components.Add(info);
                    _components.Add(info);
                    _componentsByName.Add(info.Name, info);
                }
                entry.UnitSize = offset;
                if (offset <= 0 || s["frameSize"].AsInt() != offset)
                    throw new InvalidDataException(
                        $"Stream '{name}' declares a frame of {s["frameSize"].AsInt()} bytes; its components need {offset}.");
            }
            else if (kind == "event")
            {
                if (encoding != "record-v2")
                    throw new InvalidDataException($"Stream '{name}' has unknown encoding '{encoding}'.");
                string semantics = s["semantics"].AsString("point");
                var info = new Xas2EventStreamInfo
                {
                    Name = name,
                    StreamId = id,
                    StreamSlot = slot,
                    Semantics = semantics == "segment" ? Xas2Semantics.Segment : Xas2Semantics.Point,
                    Channels = s["channels"].AsStringArray(),
                    Labels = s["labels"].AsStringArray(),
                    Attributes = s["attributes"].AsStringArray(),
                    Source = s["source"].AsString(string.Empty),
                    Analyser = s["analyser"].AsString(string.Empty),
                    Live = s["live"].AsString(string.Empty)
                };
                if (semantics != "point" && semantics != "segment")
                    throw new InvalidDataException($"Stream '{name}' has unknown semantics '{semantics}'.");
                info.RecordSize = 12 + 4 * info.Attributes.Length;
                if (s["recordSize"].AsInt() != info.RecordSize)
                    throw new InvalidDataException(
                        $"Stream '{name}' declares records of {s["recordSize"].AsInt()} bytes; its attributes need {info.RecordSize}.");
                if (string.IsNullOrEmpty(name) || _eventsByName.ContainsKey(name))
                    throw new InvalidDataException($"Event stream '{name}' is unnamed or declared twice.");
                entry.UnitSize = info.RecordSize;
                entry.Events = info;
                _events.Add(info);
                _eventsByName.Add(name, info);
            }
            else
            {
                throw new InvalidDataException($"Stream '{name}' has unknown kind '{kind}'.");
            }

            StreamSlots.Add(id, slot);
            Streams.Add(entry);
        }

        private static Xas2Codec ParseCodec(string codec, string stream) => codec switch
        {
            "float32" => Xas2Codec.Float32,
            "uint16" => Xas2Codec.UInt16,
            "uint8" => Xas2Codec.UInt8,
            _ => throw new InvalidDataException($"Stream '{stream}' has a component with unknown codec '{codec}'.")
        };

        private static Xas2Interpolation ParseInterpolation(string interpolation, string stream) => interpolation switch
        {
            "linear" => Xas2Interpolation.Linear,
            "step" => Xas2Interpolation.Step,
            "wrap" => Xas2Interpolation.Wrap,
            _ => throw new InvalidDataException($"Stream '{stream}' has a component with unknown interpolation '{interpolation}'.")
        };
    }
}
