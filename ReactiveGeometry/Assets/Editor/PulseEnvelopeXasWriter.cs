using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sonosthesia.Editor
{
    internal static class PulseEnvelopeXasWriter
    {
        private const ushort Major = 1;
        private const uint SampleRate = 48000;
        private const uint Period = 512;
        private const ulong DurationTicks = 8UL * SampleRate;
        private const string Descriptor =
            "{\"format\":\"sonosthesia-streaming-audio-analysis\",\"version\":1,"
            + "\"sampleRate\":48000,\"analysisHop\":512,\"duration\":8,"
            + "\"timelineOriginSeconds\":0,\"info\":{\"duration\":8},"
            + "\"streams\":[{\"id\":0,\"kind\":\"continuous\",\"name\":\"continuous\","
            + "\"firstTick\":0,\"periodTicks\":512,\"interpolation\":\"linear\","
            + "\"encoding\":\"frame-f32-v1\",\"components\":[]},"
            + "{\"id\":1,\"kind\":\"discrete\",\"name\":\"peaks\","
            + "\"encoding\":\"peak-v1\",\"eventType\":\"peak\",\"channels\":[]}]}";

        private static readonly uint[] CrcTable = CreateCrcTable();

        public static double Write(string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            byte[] descriptor = Encoding.UTF8.GetBytes(Descriptor);
            var entries = new List<ChunkEntry>();
            using var stream = new FileStream(
                path,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None);
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(new byte[64]);
            writer.Write(descriptor);
            WritePadding(writer, descriptor.Length);

            WriteContinuousChunk(writer, entries);
            WriteEventChunk(writer, entries);

            long indexOffset = stream.Position;
            long entryOffset = indexOffset + 32;
            using (var entryStream = new MemoryStream())
            using (var entryWriter = new BinaryWriter(entryStream, Encoding.UTF8, true))
            {
                foreach (ChunkEntry entry in entries)
                {
                    entryWriter.Write(entry.Kind);
                    entryWriter.Write(entry.Codec);
                    entryWriter.Write((ushort)0);
                    entryWriter.Write(entry.StreamId);
                    entryWriter.Write(entry.ChunkOffset);
                    entryWriter.Write(entry.StoredSize);
                    entryWriter.Write(entry.RecordCount);
                    entryWriter.Write(entry.FirstTick);
                    entryWriter.Write(entry.LastTick);
                    entryWriter.Write(entry.PayloadSize);
                    entryWriter.Write(0u);
                }
                entryWriter.Flush();
                byte[] indexEntries = entryStream.ToArray();
                writer.Write(Encoding.ASCII.GetBytes("XASI"));
                writer.Write(Major);
                writer.Write((ushort)32);
                writer.Write((ushort)48);
                writer.Write((ushort)0);
                writer.Write((uint)entries.Count);
                writer.Write((ulong)entryOffset);
                writer.Write(Crc32C(indexEntries, indexEntries.Length));
                writer.Write(0u);
                writer.Write(indexEntries);
            }

            long fileSize = stream.Position;
            WriteFinalHeader(
                stream,
                writer,
                descriptor,
                (ulong)indexOffset,
                entries.Count,
                (ulong)fileSize);
            writer.Flush();
            return (double)DurationTicks / SampleRate;
        }

        private static void WriteContinuousChunk(
            BinaryWriter writer,
            List<ChunkEntry> entries)
        {
            int frameCount = (int)(DurationTicks / Period) + 1;
            byte[] payload;
            using (var payloadStream = new MemoryStream())
            using (var payloadWriter = new BinaryWriter(payloadStream, Encoding.UTF8, true))
            {
                for (int index = 0; index < frameCount; index++)
                {
                    double time = (double)index * Period / SampleRate;
                    payloadWriter.Write(Rms(time));
                    payloadWriter.Write(Lows(time));
                    payloadWriter.Write(-45f);
                    payloadWriter.Write(Highs(time));
                    payloadWriter.Write(1500f);
                }
                payloadWriter.Flush();
                payload = payloadStream.ToArray();
            }

            WriteChunk(
                writer,
                entries,
                1,
                1,
                0,
                payload,
                (uint)frameCount,
                0,
                (ulong)(frameCount - 1) * Period);
        }

        private static void WriteEventChunk(
            BinaryWriter writer,
            List<ChunkEntry> entries)
        {
            PulseEvent[] events = Events;

            byte[] payload;
            using (var payloadStream = new MemoryStream())
            using (var payloadWriter = new BinaryWriter(payloadStream, Encoding.UTF8, true))
            {
                foreach (PulseEvent pulse in events)
                {
                    payloadWriter.Write((byte)0);
                    payloadWriter.Write((byte)0);
                    payloadWriter.Write((ushort)0);
                    payloadWriter.Write(ToTicks(pulse.Time));
                    payloadWriter.Write(ToTicks(pulse.Duration));
                    payloadWriter.Write(pulse.Magnitude);
                    payloadWriter.Write(pulse.Strength);
                }
                payloadWriter.Flush();
                payload = payloadStream.ToArray();
            }

            WriteChunk(
                writer,
                entries,
                2,
                2,
                1,
                payload,
                (uint)events.Length,
                0,
                LastEventTick(events));
        }

        // Main-channel pulses, sorted by start. Covers an event at t = 0 and
        // two events with durations where the second starts inside the first.
        internal static readonly PulseEvent[] Events =
        {
            new PulseEvent(0.00f, 0.60f, 0.60f),
            new PulseEvent(0.50f, 1.00f, 1.00f),
            new PulseEvent(1.50f, 0.55f, 0.55f),
            new PulseEvent(2.50f, 0.80f, 1.20f, 0.40f),
            new PulseEvent(2.70f, 0.35f, 0.50f, 0.30f),
            new PulseEvent(3.30f, 0.65f, 0.80f),
            new PulseEvent(3.45f, 0.70f, 0.90f),
            new PulseEvent(3.60f, 0.90f, 1.10f),
            new PulseEvent(5.00f, 1.00f, 1.80f),
            new PulseEvent(6.20f, 0.50f, 0.25f),
            new PulseEvent(7.10f, 0.75f, 0.75f),
            new PulseEvent(7.25f, 0.40f, 0.65f)
        };

        // RMS in dB oscillates around -32.5 with a 4 s period, so a threshold
        // at -32.5 crosses upwards at t = 0 and 4 and downwards at t = 2 and 6.
        internal static float Rms(double time)
            => (float)(-32.5 + 12.5 * System.Math.Sin(2.0 * System.Math.PI * time / 4.0));

        private static float Lows(double time)
            => (float)(-35.0 + 12.0 * System.Math.Sin(2.0 * System.Math.PI * time / 3.0));

        private static float Highs(double time)
            => (float)(-45.0 + 10.0 * System.Math.Sin(2.0 * System.Math.PI * time / 2.0));

        private static uint ToTicks(float seconds)
            => (uint)System.Math.Round((double)seconds * SampleRate);

        private static ulong LastEventTick(PulseEvent[] events)
        {
            ulong last = 0;
            foreach (PulseEvent pulse in events)
            {
                ulong end = (ulong)ToTicks(pulse.Time) + ToTicks(pulse.Duration);
                if (end > last)
                    last = end;
            }
            return last;
        }

        private static void WriteChunk(
            BinaryWriter writer,
            List<ChunkEntry> entries,
            byte kind,
            byte codec,
            uint streamId,
            byte[] payload,
            uint recordCount,
            ulong firstTick,
            ulong lastTick)
        {
            ulong chunkOffset = (ulong)writer.BaseStream.Position;
            writer.Write(Encoding.ASCII.GetBytes("XASK"));
            writer.Write(kind);
            writer.Write(codec);
            writer.Write((ushort)0);
            writer.Write(streamId);
            writer.Write((ushort)48);
            writer.Write((ushort)0);
            writer.Write((uint)payload.Length);
            writer.Write(recordCount);
            writer.Write(0u);
            writer.Write(firstTick);
            writer.Write(lastTick);
            writer.Write(Crc32C(payload, payload.Length));
            writer.Write(payload);
            WritePadding(writer, payload.Length);

            entries.Add(new ChunkEntry(
                kind,
                codec,
                streamId,
                chunkOffset,
                (uint)(writer.BaseStream.Position - (long)chunkOffset),
                recordCount,
                firstTick,
                lastTick,
                (uint)payload.Length));
        }

        private static void WriteFinalHeader(
            Stream stream,
            BinaryWriter writer,
            byte[] descriptor,
            ulong indexOffset,
            int chunkCount,
            ulong fileSize)
        {
            byte[] header;
            using (var headerStream = new MemoryStream())
            using (var headerWriter = new BinaryWriter(headerStream, Encoding.UTF8, true))
            {
                headerWriter.Write(Encoding.ASCII.GetBytes("XAS1"));
                headerWriter.Write(Major);
                headerWriter.Write((ushort)0);
                headerWriter.Write((ushort)64);
                headerWriter.Write((ushort)3);
                headerWriter.Write(SampleRate);
                headerWriter.Write(DurationTicks);
                headerWriter.Write(64u);
                headerWriter.Write((uint)descriptor.Length);
                headerWriter.Write(indexOffset);
                headerWriter.Write((uint)chunkCount);
                headerWriter.Write(0u);
                headerWriter.Write(fileSize);
                headerWriter.Write(Crc32C(descriptor, descriptor.Length));
                headerWriter.Flush();
                byte[] prefix = headerStream.ToArray();
                header = new byte[64];
                System.Buffer.BlockCopy(prefix, 0, header, 0, prefix.Length);
                System.Buffer.BlockCopy(
                    System.BitConverter.GetBytes(Crc32C(prefix, prefix.Length)),
                    0,
                    header,
                    60,
                    4);
            }

            long current = stream.Position;
            stream.Position = 0;
            writer.Write(header);
            writer.Flush();
            stream.Position = current;
        }

        private static void WritePadding(BinaryWriter writer, int precedingLength)
        {
            int count = (8 - (precedingLength & 7)) & 7;
            if (count > 0)
                writer.Write(new byte[count]);
        }

        private static uint[] CreateCrcTable()
        {
            var table = new uint[256];
            for (uint value = 0; value < table.Length; value++)
            {
                uint crc = value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0x82F63B78u : 0);
                table[value] = crc;
            }
            return table;
        }

        private static uint Crc32C(byte[] data, int length)
        {
            uint crc = uint.MaxValue;
            for (int index = 0; index < length; index++)
                crc = CrcTable[(crc ^ data[index]) & 0xFF] ^ (crc >> 8);
            return crc ^ uint.MaxValue;
        }

        internal readonly struct PulseEvent
        {
            public readonly float Time;
            public readonly float Strength;
            public readonly float Magnitude;
            public readonly float Duration;

            public PulseEvent(float time, float strength, float magnitude, float duration = 0f)
            {
                Time = time;
                Strength = strength;
                Magnitude = magnitude;
                Duration = duration;
            }
        }

        private readonly struct ChunkEntry
        {
            public readonly byte Kind;
            public readonly byte Codec;
            public readonly uint StreamId;
            public readonly ulong ChunkOffset;
            public readonly uint StoredSize;
            public readonly uint RecordCount;
            public readonly ulong FirstTick;
            public readonly ulong LastTick;
            public readonly uint PayloadSize;

            public ChunkEntry(
                byte kind,
                byte codec,
                uint streamId,
                ulong chunkOffset,
                uint storedSize,
                uint recordCount,
                ulong firstTick,
                ulong lastTick,
                uint payloadSize)
            {
                Kind = kind;
                Codec = codec;
                StreamId = streamId;
                ChunkOffset = chunkOffset;
                StoredSize = storedSize;
                RecordCount = recordCount;
                FirstTick = firstTick;
                LastTick = lastTick;
                PayloadSize = payloadSize;
            }
        }
    }
}
