using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace Sonosthesia.Xas.Tests
{
    /// <summary>
    /// The container (specification sections 2 to 4): what a valid file
    /// declares, and every rejection a reader owes.
    /// </summary>
    public sealed class Xas2ContainerTests
    {
        [Test]
        public void Crc_MatchesTheSpecifiedCheckValue()
        {
            Assert.That(Xas2Crc.Compute("123456789"), Is.EqualTo(0xE3069283u));
        }

        [Test]
        public void Fixture_OpensAndDescribesItself()
        {
            Xas2File file = Xas2Fixture.File_;
            Xas2Catalogue catalogue = file.Catalogue;

            Assert.That(Xas2File.Probe(Xas2Fixture.Bytes()), Is.EqualTo(Xas2Probe.Version2));
            Assert.That(file.TicksPerSecond, Is.EqualTo(48000));
            Assert.That(file.Duration, Is.EqualTo(41.5));
            Assert.That(catalogue.SampleRate, Is.EqualTo(48000));
            Assert.That(catalogue.AnalysisHop, Is.EqualTo(512));
            Assert.That(catalogue.StreamCount, Is.EqualTo(46));
            Assert.That(file.DecodedStreams, Is.EqualTo(46), "Validate decodes every stream.");
            Assert.That(catalogue.Baked.Length, Is.EqualTo(28));

            Assert.That(catalogue.TryGetComponent("mix.loudness", out Xas2ComponentInfo loudness), Is.True);
            Assert.That(loudness.Codec, Is.EqualTo(Xas2Codec.Float32));
            Assert.That(loudness.FrameCount, Is.EqualTo(3891));
            Assert.That(loudness.Period, Is.EqualTo(512 / 48000.0));
            Assert.That(loudness.HasRange, Is.True);

            Assert.That(catalogue.TryGetComponent("mix.spectrum", out Xas2ComponentInfo spectrum), Is.True);
            Assert.That(spectrum.Dimension, Is.EqualTo(8));
            Assert.That(spectrum.Codec, Is.EqualTo(Xas2Codec.UInt8));

            Assert.That(catalogue.TryGetComponent("bar.phase", out Xas2ComponentInfo phase), Is.True);
            Assert.That(phase.Interpolation, Is.EqualTo(Xas2Interpolation.Wrap));
            Assert.That(phase.WrapPeriod, Is.EqualTo(1.0));

            Assert.That(catalogue.TryGetComponent("timbre.position", out Xas2ComponentInfo timbre), Is.True);
            Assert.That(timbre.FirstTick, Is.EqualTo(2048), "A stream may start after tick 0.");
            Assert.That(timbre.Dimension, Is.EqualTo(3));

            Assert.That(catalogue.TryGetEvents("structure.sections", out Xas2EventStreamInfo sections), Is.True);
            Assert.That(sections.Semantics, Is.EqualTo(Xas2Semantics.Segment));
            Assert.That(sections.Labels, Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(sections.Count, Is.EqualTo(5));

            Assert.That(catalogue.TryGetEvents("mix.onsets", out Xas2EventStreamInfo onsets), Is.True);
            Assert.That(onsets.Semantics, Is.EqualTo(Xas2Semantics.Point));
            Assert.That(onsets.Channels, Is.EqualTo(new[] { "full", "low", "mid", "high" }));
            Assert.That(onsets.Count, Is.EqualTo(320));

            foreach (Xas2Unit unit in new[] { Xas2Unit.Pulse, Xas2Unit.Beat, Xas2Unit.Bar, Xas2Unit.Phrase, Xas2Unit.Section })
            {
                Assert.That(catalogue.SupportsUnit(unit), Is.True, unit.ToString());
                Assert.That(file.GetPosition(unit), Is.Not.Null, unit.ToString());
            }

            Assert.That(catalogue.TryGetMetadataNumber("integratedLoudness", out double integrated), Is.True);
            Assert.That(integrated, Is.LessThan(0));
            Assert.That(catalogue.TryGetMetadataNumber("metre.tempo", out double tempo), Is.True);
            Assert.That(tempo, Is.EqualTo(240.0));
            Assert.That(catalogue.Metadata.Path("conformance.pipelineCommit").IsString, Is.True);

            Xas2ComponentInfo baked = null;
            foreach (Xas2ComponentInfo info in catalogue.Components)
                if (info.Name == "baked.bar.approach")
                    baked = info;
            Assert.That(baked, Is.Not.Null);
            Assert.That(baked.Baked, Is.True);
            Assert.That(baked.Source, Is.EqualTo("baked"));
            Assert.That(baked.Recipe["op"].AsString(string.Empty), Is.EqualTo("approach"));
        }

        [Test]
        public void Descriptor_UnknownPropertiesAreIgnored()
        {
            // Rename a property the reader uses to one it does not know, keeping
            // the length: the file still opens, without the value.
            byte[] data = Xas2Fixture.Bytes();
            ReplaceInDescriptor(data, "\"analysisHop\"", "\"analysisPop\"");
            Xas2File file = Xas2File.Open(data);
            Assert.That(file.Catalogue.AnalysisHop, Is.EqualTo(0));
            Assert.That(file.Catalogue.StreamCount, Is.EqualTo(46));

            // A top-level 'subset' object (written by the pipeline's subset
            // command, since removed) is one more unknown property: the first
            // "source" of the descriptor is the top-level source object.
            data = Xas2Fixture.Bytes();
            ReplaceInDescriptor(data, "\"source\"", "\"subset\"");
            file = Xas2File.Open(data);
            Assert.DoesNotThrow(file.Validate);
            Assert.That(file.Catalogue.SourceFile, Is.Empty);
            Assert.That(file.Catalogue.StreamCount, Is.EqualTo(46));
        }

        [Test]
        public void Rejects_AShortFile()
        {
            byte[] data = new byte[40];
            Array.Copy(Xas2Fixture.Bytes(), data, data.Length);
            AssertRejected(data, "too short");
            Assert.That(Xas2File.Probe(new byte[2]), Is.EqualTo(Xas2Probe.NotXas));
        }

        [Test]
        public void Rejects_AnUnknownMagic()
        {
            byte[] data = Xas2Fixture.Bytes();
            data[0] = (byte)'Y';
            Assert.That(Xas2File.Probe(data), Is.EqualTo(Xas2Probe.NotXas));
            AssertRejected(data, "Not an XAS file");
        }

        [Test]
        public void Rejects_VersionOne_AndSaysSo()
        {
            byte[] data = Xas2Fixture.Bytes();
            data[3] = (byte)'1';
            Assert.That(Xas2File.Probe(data), Is.EqualTo(Xas2Probe.Version1));
            AssertRejected(data, "version 1");
        }

        [Test]
        public void Rejects_AnUnknownMajorVersion()
        {
            byte[] data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU16(data, 4, 3);
            Xas2Fixture.SealHeader(data);
            AssertRejected(data, "major version 3");
        }

        [Test]
        public void Rejects_AnUnknownHeaderSize()
        {
            byte[] data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU16(data, 8, 72);
            Xas2Fixture.SealHeader(data);
            AssertRejected(data, "header size 72");
        }

        [Test]
        public void Rejects_UnknownFlags()
        {
            byte[] data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU16(data, 10, 3 | 4);
            Xas2Fixture.SealHeader(data);
            AssertRejected(data, "flags");
        }

        [Test]
        public void Rejects_AFileThatIsNotFinalized()
        {
            byte[] data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU16(data, 10, 1);
            Xas2Fixture.SealHeader(data);
            AssertRejected(data, "not finalized");
        }

        [Test]
        public void Rejects_AHeaderThatFailsItsChecksum_UnlessToldNotToCheck()
        {
            byte[] data = Xas2Fixture.Bytes();
            data[44] ^= 0x01;       // a reserved field: nothing else notices
            AssertRejected(data, "header checksum");
            Assert.DoesNotThrow(() => Xas2File.Open(data, false));
        }

        [Test]
        public void Rejects_AFileOfTheWrongSize()
        {
            byte[] source = Xas2Fixture.Bytes();
            byte[] longer = new byte[source.Length + 8];
            Array.Copy(source, longer, source.Length);
            AssertRejected(longer, "declares a file of");

            byte[] shorter = new byte[source.Length - 100];
            Array.Copy(source, shorter, shorter.Length);
            AssertRejected(shorter, "declares a file of");
        }

        [Test]
        public void Rejects_ADescriptorThatFailsItsChecksum()
        {
            byte[] data = Xas2Fixture.Bytes();
            int offset = (int)Xas2Fixture.ReadU32(data, 24);
            int position = Find(data, offset, "\"profile\"");
            data[position + 1] = (byte)'q';
            AssertRejected(data, "descriptor checksum");
        }

        [Test]
        public void Rejects_ADescriptorThatIsNotJson()
        {
            byte[] data = Xas2Fixture.Bytes();
            int offset = (int)Xas2Fixture.ReadU32(data, 24);
            data[offset] = (byte)'[';
            SealDescriptor(data);
            AssertRejected(data, "descriptor");
        }

        [Test]
        public void Rejects_AnUnknownEncoding()
        {
            byte[] data = Xas2Fixture.Bytes();
            ReplaceInDescriptor(data, "\"frame-v2\"", "\"frame-v9\"");
            AssertRejected(data, "unknown encoding 'frame-v9'");

            data = Xas2Fixture.Bytes();
            ReplaceInDescriptor(data, "\"record-v2\"", "\"record-v7\"");
            AssertRejected(data, "unknown encoding 'record-v7'");
        }

        [Test]
        public void Rejects_AnUnknownCodec()
        {
            byte[] data = Xas2Fixture.Bytes();
            ReplaceInDescriptor(data, "\"uint16\"", "\"uint24\"");
            AssertRejected(data, "unknown codec 'uint24'");
        }

        [Test]
        public void Rejects_ADescriptorOfAnotherSampleRate()
        {
            byte[] data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU32(data, 12, 44100);
            Xas2Fixture.SealHeader(data);
            AssertRejected(data, "sample rate");
        }

        [Test]
        public void Rejects_ABrokenIndex()
        {
            byte[] data = Xas2Fixture.Bytes();
            int index = (int)Xas2Fixture.ReadU64(data, 32);
            data[index] = (byte)'Y';
            AssertRejected(data, "index magic");

            data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU16(data, index + 8, 40);      // entry size
            AssertRejected(data, "index header");

            data = Xas2Fixture.Bytes();
            Xas2Fixture.WriteU32(data, index + 12, Xas2Fixture.ReadU32(data, index + 12) - 1);
            AssertRejected(data, "entries");

            data = Xas2Fixture.Bytes();
            data[index + Xas2File.IndexHeaderSize + 20] ^= 0x01;    // a record count
            AssertRejected(data, "index checksum");
        }

        [Test]
        public void Rejects_AnIndexEntryOfAnUnknownStream()
        {
            byte[] data = Xas2Fixture.Bytes();
            int index = (int)Xas2Fixture.ReadU64(data, 32);
            int entry = index + Xas2File.IndexHeaderSize;
            Xas2Fixture.WriteU32(data, entry + 4, 9999);
            SealIndex(data);
            AssertRejected(data, "unknown stream 9999");
        }

        [Test]
        public void Rejects_AChunkWhoseHeaderDisagreesWithTheIndex()
        {
            byte[] data = Xas2Fixture.Bytes();
            int index = (int)Xas2Fixture.ReadU64(data, 32);
            int entry = index + Xas2File.IndexHeaderSize;
            int chunk = (int)Xas2Fixture.ReadU64(data, entry + 8);
            Xas2Fixture.WriteU32(data, chunk + 20, Xas2Fixture.ReadU32(data, chunk + 20) + 1);     // record count

            // The index is intact, so the file opens; the chunk is rejected when read.
            Xas2File file = Xas2File.Open(data);
            var exception = Assert.Throws<InvalidDataException>(() => file.Validate());
            Assert.That(exception.Message, Does.Contain("disagrees with its index entry"));

            data = Xas2Fixture.Bytes();
            data[chunk] = (byte)'Y';
            exception = Assert.Throws<InvalidDataException>(() => Xas2File.Open(data).Validate());
            Assert.That(exception.Message, Does.Contain("disagrees with its index entry"));
        }

        [Test]
        public void Rejects_AChunkThatFailsItsChecksum_UnlessToldNotToCheck()
        {
            byte[] data = Xas2Fixture.Bytes();
            int index = (int)Xas2Fixture.ReadU64(data, 32);
            int entry = index + Xas2File.IndexHeaderSize;
            int chunk = (int)Xas2Fixture.ReadU64(data, entry + 8);
            data[chunk + Xas2File.ChunkHeaderSize + 5] ^= 0x10;

            var exception = Assert.Throws<InvalidDataException>(() => Xas2File.Open(data).Validate());
            Assert.That(exception.Message, Does.Contain("fails its checksum"));

            Xas2File unchecked_ = Xas2File.Open(data, false);
            Assert.DoesNotThrow(() => unchecked_.GetComponent("mix.loudness"));
            Assert.Throws<InvalidDataException>(() => unchecked_.Validate(),
                "Validate verifies the checksums whatever the file was opened with.");
        }

        [Test]
        public void Streams_DecodeOnDemand()
        {
            Xas2File file = Xas2File.Open(Xas2Fixture.Bytes());
            Assert.That(file.DecodedStreams, Is.EqualTo(0));
            Assert.That(file.DecodedBytes, Is.EqualTo(0));

            Xas2Component loudness = file.GetComponent("mix.loudness");
            Assert.That(file.DecodedStreams, Is.EqualTo(1));
            Assert.That(loudness.Frames, Is.EqualTo(3891));
            long afterOne = file.DecodedBytes;
            Assert.That(afterOne, Is.GreaterThan(0));

            file.GetComponent("mix.peak");      // the same stream
            Assert.That(file.DecodedStreams, Is.EqualTo(1));
            Assert.That(file.DecodedBytes, Is.EqualTo(afterOne));

            file.GetEvents("drums.hits");
            Assert.That(file.DecodedStreams, Is.EqualTo(2));
            Assert.That(file.TryGetComponent("no.such.signal", out _), Is.False);
            Assert.That(file.TryGetEvents("no.such.events", out _), Is.False);
        }

        // ------------------------------------------------------------ helpers

        private static void AssertRejected(byte[] data, string expectedMessage)
        {
            var exception = Assert.Throws<InvalidDataException>(() => Xas2File.Open(data));
            Assert.That(exception.Message, Does.Contain(expectedMessage));
        }

        private static int Find(byte[] data, int from, string text)
        {
            byte[] pattern = Encoding.UTF8.GetBytes(text);
            for (int index = from; index <= data.Length - pattern.Length; index++)
            {
                int match = 0;
                while (match < pattern.Length && data[index + match] == pattern[match])
                    match++;
                if (match == pattern.Length)
                    return index;
            }
            throw new InvalidOperationException($"'{text}' is not in the file.");
        }

        private static void ReplaceInDescriptor(byte[] data, string text, string replacement)
        {
            Assert.That(replacement.Length, Is.EqualTo(text.Length));
            int offset = (int)Xas2Fixture.ReadU32(data, 24);
            int position = Find(data, offset, text);
            Encoding.UTF8.GetBytes(replacement, 0, replacement.Length, data, position);
            SealDescriptor(data);
        }

        private static void SealDescriptor(byte[] data)
        {
            int offset = (int)Xas2Fixture.ReadU32(data, 24);
            int size = (int)Xas2Fixture.ReadU32(data, 28);
            Xas2Fixture.WriteU32(data, 56, Xas2Crc.Compute(data, offset, size));
            Xas2Fixture.SealHeader(data);
        }

        private static void SealIndex(byte[] data)
        {
            int index = (int)Xas2Fixture.ReadU64(data, 32);
            int count = (int)Xas2Fixture.ReadU32(data, index + 12);
            Xas2Fixture.WriteU32(data, index + 24,
                Xas2Crc.Compute(data, index + Xas2File.IndexHeaderSize, count * Xas2File.IndexEntrySize));
        }
    }
}
