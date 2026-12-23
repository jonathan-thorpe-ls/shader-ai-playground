using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sonosthesia.Json;
using Sonosthesia.Signals.Xas;
using Sonosthesia.Xas;
using UnityEditor;
using static Sonosthesia.Editor.ControlSignalsDemoUtility;

namespace Sonosthesia.Editor
{
    /// <summary>
    /// The two small analyses the demo scenes of Phases 1, 2, 4 and 5 and two of the model
    /// importer's play, written from formulas so that a test can say what a scene must do. They are
    /// XAS version 2 files with five continuous signals and one event stream:
    /// <c>mix.rms</c>, <c>mix.lows</c>, <c>mix.mids</c> and <c>mix.highs</c> in dB,
    /// <c>mix.centroid</c> in Hz, and <c>mix.peaks</c> (channels main, lows, mids, highs;
    /// attributes strength and magnitude). <c>XasFixtureTests</c> asserts what they hold:
    /// change both together.
    /// </summary>
    internal static class XasFixtures
    {
        public const string SyntheticPath = SceneRoot + "/Phase1/Synthetic.xas";
        public const string PulsePath = SceneRoot + "/Phase4/PulseEnvelopes.xas";

        public const string Rms = "mix.rms", Lows = "mix.lows", Mids = "mix.mids", Highs = "mix.highs", Centroid = "mix.centroid";
        public const string Peaks = "mix.peaks", Main = "main", Strength = "strength", Magnitude = "magnitude";

        private const int SampleRate = 48000;
        private const int Hop = 512;

        private readonly struct Peak
        {
            public readonly double Time, Duration;
            public readonly int Channel;
            public readonly float Strength, Magnitude;

            public Peak(double time, int channel, float strength, float magnitude, double duration = 0)
            {
                Time = time;
                Channel = channel;
                Strength = strength;
                Magnitude = magnitude;
                Duration = duration;
            }
        }

        /// <summary>
        /// Phases 1 and 2: two seconds in which every signal rises evenly from the low to the high
        /// end of its range, with a peak in each of the four channels every 0.4 s, 30 ms apart.
        /// </summary>
        public static Xas2Analysis Synthetic()
        {
            const int frames = 188;
            var peaks = new List<Peak>();
            for (int group = 0; group < 4; group++)
                for (int channel = 0; channel < 4; channel++)
                    peaks.Add(new Peak(0.3 + 0.4 * group + 0.03 * channel, channel, 0.7f - 0.1f * channel, -20f + 2f * channel, 0.04));
            double end = (frames - 1) * Hop / (double)SampleRate;
            Func<double, double> Ramp(double low, double high) => time => low + (high - low) * time / end;
            return Import(SyntheticPath, frames, (frames - 1) * Hop, peaks,
                Ramp(-40, -20), Ramp(-45, -20), Ramp(-50, -35), Ramp(-55, -45), Ramp(500, 3500));
        }

        /// <summary>
        /// Phases 4 and 5 and the model importer: eight seconds of levels that swing as sines, and
        /// twelve peaks of the main channel, one at the start and some closer than their envelopes
        /// are long; two have a length, and the second of those starts inside the first.
        /// RMS swings around −32.5 dB in 4 s, so it crosses it upwards at 0 and 4 s and downwards
        /// at 2 and 6 s.
        /// </summary>
        public static Xas2Analysis Pulses()
        {
            const int duration = 8 * SampleRate;
            Peak[] peaks =
            {
                new(0.00, 0, 0.60f, 0.60f),
                new(0.50, 0, 1.00f, 1.00f),
                new(1.50, 0, 0.55f, 0.55f),
                new(2.50, 0, 0.80f, 1.20f, 0.40),
                new(2.70, 0, 0.35f, 0.50f, 0.30),
                new(3.30, 0, 0.65f, 0.80f),
                new(3.45, 0, 0.70f, 0.90f),
                new(3.60, 0, 0.90f, 1.10f),
                new(5.00, 0, 1.00f, 1.80f),
                new(6.20, 0, 0.50f, 0.25f),
                new(7.10, 0, 0.75f, 0.75f),
                new(7.25, 0, 0.40f, 0.65f)
            };
            Func<double, double> Sine(double centre, double swing, double period) =>
                time => centre + swing * Math.Sin(2.0 * Math.PI * time / period);
            return Import(PulsePath, duration / Hop + 1, duration, peaks,
                Sine(-32.5, 12.5, 4), Sine(-35, 12, 3), _ => -45, Sine(-45, 10, 2), _ => 1500);
        }

        private static Xas2Analysis Import(string path, int frames, int durationTicks, IReadOnlyList<Peak> peaks, params Func<double, double>[] signals)
        {
            EnsureFolder(path.Substring(0, path.LastIndexOf('/')));
            File.WriteAllBytes(path, Write(frames, durationTicks, peaks, signals));
            return ImportAnalysis(path);
        }

        // ---- The file (schemas/xas2.md in sonosthesia-audio-pipeline) ------------------------

        private const int HeaderSize = Xas2File.HeaderSize;

        private static byte[] Write(int frames, int durationTicks, IReadOnlyList<Peak> peaks, Func<double, double>[] signals)
        {
            byte[] descriptor = Encoding.UTF8.GetBytes(JsonText.Write(Descriptor(durationTicks)));

            byte[] levels = Bytes(writer =>
            {
                for (int frame = 0; frame < frames; frame++)
                    foreach (Func<double, double> signal in signals)
                        writer.Write((float)signal(frame * (double)Hop / SampleRate));
            });
            int first = Ticks(peaks[0].Time);
            byte[] records = Bytes(writer =>
            {
                foreach (Peak peak in peaks)
                {
                    writer.Write((uint)(Ticks(peak.Time) - first));
                    writer.Write((uint)Ticks(peak.Duration));
                    writer.Write((ushort)peak.Channel);
                    writer.Write((ushort)0);
                    writer.Write(peak.Strength);
                    writer.Write(peak.Magnitude);
                }
            });

            using var stream = new MemoryStream();
            using var file = new BinaryWriter(stream);
            file.Write(new byte[HeaderSize]);
            file.Write(descriptor);
            Pad(file);
            byte[] entries = Bytes(index =>
            {
                Chunk(file, index, 1, 0, levels, frames, 0, (long)(frames - 1) * Hop);
                Chunk(file, index, 2, 1, records, peaks.Count, first, peaks.Max(peak => Ticks(peak.Time) + Ticks(peak.Duration)));
            });
            const int chunks = 2;
            long indexOffset = stream.Position;
            file.Write(Encoding.ASCII.GetBytes("XASI"));
            file.Write((ushort)2);
            file.Write((ushort)Xas2File.IndexHeaderSize);
            file.Write((ushort)Xas2File.IndexEntrySize);
            file.Write((ushort)0);
            file.Write(chunks);
            file.Write(indexOffset + Xas2File.IndexHeaderSize);
            file.Write(Crc(entries));
            file.Write(0u);
            file.Write(entries);
            long size = stream.Position;

            byte[] header = Bytes(writer =>
            {
                writer.Write(Encoding.ASCII.GetBytes("XAS2"));
                writer.Write((ushort)2);
                writer.Write((ushort)0);
                writer.Write((ushort)HeaderSize);
                writer.Write((ushort)3);            // it has an index, and is finished
                writer.Write(SampleRate);
                writer.Write((long)durationTicks);
                writer.Write(HeaderSize);
                writer.Write(descriptor.Length);
                writer.Write(indexOffset);
                writer.Write(chunks);
                writer.Write(0u);
                writer.Write(size);
                writer.Write(Crc(descriptor));
            });
            file.Seek(0, SeekOrigin.Begin);
            file.Write(header);
            file.Write(Crc(header));
            file.Flush();
            return stream.ToArray();
        }

        private static JsonObject Descriptor(int durationTicks)
        {
            static JsonObject Signal(string name, string unit, double low, double high) => new()
            {
                ["name"] = name, ["codec"] = "float32", ["interpolation"] = "linear", ["unit"] = unit,
                ["range"] = new List<object> { low, high }
            };
            var signals = new List<object>
            {
                Signal(Rms, "dB", -60, 0), Signal(Lows, "dB", -60, 0), Signal(Mids, "dB", -60, 0), Signal(Highs, "dB", -60, 0),
                Signal(Centroid, "Hz", 0, 8000)
            };
            var attributes = new List<object> { Strength, Magnitude };
            return new JsonObject
            {
                ["format"] = Xas2Catalogue.FormatName,
                ["version"] = 2,
                ["sampleRate"] = SampleRate,
                ["analysisHop"] = Hop,
                ["duration"] = durationTicks / (double)SampleRate,
                ["tool"] = new JsonObject { ["name"] = "Unity demo fixture", ["version"] = "1" },
                ["profile"] = "fixture",
                ["streams"] = new List<object>
                {
                    new JsonObject
                    {
                        ["id"] = 0, ["kind"] = "continuous", ["name"] = "levels", ["encoding"] = "frame-v2",
                        ["firstTick"] = 0, ["periodTicks"] = Hop, ["frameSize"] = 4 * signals.Count, ["components"] = signals
                    },
                    new JsonObject
                    {
                        ["id"] = 1, ["kind"] = "event", ["name"] = Peaks, ["encoding"] = "record-v2", ["semantics"] = "point",
                        ["recordSize"] = 12 + 4 * attributes.Count, ["channels"] = new List<object> { Main, "lows", "mids", "highs" },
                        ["labels"] = new List<object>(), ["attributes"] = attributes
                    }
                }
            };
        }

        private static void Chunk(BinaryWriter file, BinaryWriter index, byte kind, int streamId, byte[] payload, int records, long firstTick, long lastTick)
        {
            long offset = file.BaseStream.Position;
            file.Write(Encoding.ASCII.GetBytes("XASK"));
            file.Write(kind);
            file.Write(kind);                       // the codec has the number of the kind
            file.Write((ushort)0);
            file.Write(streamId);
            file.Write((ushort)Xas2File.ChunkHeaderSize);
            file.Write((ushort)0);
            file.Write(payload.Length);
            file.Write(records);
            file.Write(0u);
            file.Write(firstTick);
            file.Write(lastTick);
            file.Write(Crc(payload));
            file.Write(payload);
            Pad(file);

            index.Write(kind);
            index.Write(kind);
            index.Write((ushort)0);
            index.Write(streamId);
            index.Write(offset);
            index.Write((int)(file.BaseStream.Position - offset));
            index.Write(records);
            index.Write(firstTick);
            index.Write(lastTick);
            index.Write(payload.Length);
            index.Write(0u);
        }

        private static byte[] Bytes(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            write(writer);
            writer.Flush();
            return stream.ToArray();
        }

        private static void Pad(BinaryWriter writer)
        {
            while (writer.BaseStream.Position % 8 != 0)
                writer.Write((byte)0);
        }

        private static int Ticks(double seconds) => (int)Math.Round(seconds * SampleRate);

        private static uint Crc(byte[] bytes) => Xas2Crc.Compute(bytes, 0, bytes.Length);
    }
}
