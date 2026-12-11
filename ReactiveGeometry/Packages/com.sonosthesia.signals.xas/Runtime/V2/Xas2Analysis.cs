using System;
using System.IO;
using Sonosthesia.Xas;
using UnityEngine;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>What the clip of an analysis draws in the Timeline window.</summary>
    public enum Xas2PreviewMode : byte
    {
        SectionsAndLoudness = 0,
        Sections = 1,
        Loudness = 2,
        None = 3
    }

    /// <summary>
    /// What a clip draws, prepared when the file is imported so that drawing
    /// reads no stream: sections, bar lines and a loudness curve.
    /// </summary>
    [Serializable]
    public sealed class Xas2PreviewData
    {
        /// <summary>Start and end of each section in seconds, and its label.</summary>
        public float[] SectionStarts = Array.Empty<float>();
        public float[] SectionEnds = Array.Empty<float>();
        public string[] SectionLabels = Array.Empty<string>();
        /// <summary>Index of the section's label among the labels of the stream: one colour per repetition letter.</summary>
        public int[] SectionColours = Array.Empty<int>();
        public float[] BarTimes = Array.Empty<float>();
        /// <summary>Length of the file in seconds: what the curve's buckets cover.</summary>
        public double Duration;
        /// <summary>Name of the component the curve was taken from; empty when the file has none.</summary>
        public string CurveSignal = string.Empty;
        /// <summary>
        /// Minimum and maximum of the curve per bucket, 0..1, as levels of a
        /// pyramid: level 0 has <see cref="CurveBuckets"/> buckets, each next
        /// level half as many. Level L starts at <see cref="LevelOffset"/>.
        /// </summary>
        public float[] CurveMinimum = Array.Empty<float>();
        public float[] CurveMaximum = Array.Empty<float>();
        public int CurveBuckets;
        public int CurveLevels;

        public int LevelOffset(int level)
        {
            int offset = 0;
            int buckets = CurveBuckets;
            for (int index = 0; index < level; index++)
            {
                offset += buckets;
                buckets = Math.Max(1, buckets / 2);
            }
            return offset;
        }

        public int LevelBuckets(int level)
        {
            int buckets = CurveBuckets;
            for (int index = 0; index < level; index++)
                buckets = Math.Max(1, buckets / 2);
            return buckets;
        }
    }

    /// <summary>
    /// An imported <c>.xas</c> file of format version 2: the bytes of the
    /// file, a summary for display and the data its clips draw. The importer
    /// validates the file, so problems appear on the asset and not at play
    /// time. A version 1 file imports as an asset that says so and is
    /// otherwise inert (use <see cref="XasAnalysisAsset"/> for those).
    /// </summary>
    public sealed class Xas2Analysis : ScriptableObject
    {
        [SerializeField, HideInInspector] private byte[] data = Array.Empty<byte>();
        [SerializeField] private int formatVersion;
        [SerializeField] private string error = string.Empty;
        [SerializeField] private double duration;
        [SerializeField] private int sampleRate;
        [SerializeField] private string toolName = string.Empty;
        [SerializeField] private string toolVersion = string.Empty;
        [SerializeField] private string profile = string.Empty;
        [SerializeField] private string sourceFile = string.Empty;
        [SerializeField] private int componentCount;
        [SerializeField] private int eventStreamCount;
        [SerializeField] private bool isSubset;
        [SerializeField] private string subsetOf = string.Empty;
        [SerializeField] private string subsetSummary = string.Empty;
        [SerializeField] private Xas2PreviewMode previewMode = Xas2PreviewMode.SectionsAndLoudness;
        [SerializeField] private Xas2PreviewData preview = new();

        [NonSerialized] private Xas2File _file;
        [NonSerialized] private bool _opened;
        [NonSerialized] private string _openError;

        /// <summary>2 for a file this package plays, 1 for a version 1 file, 0 for anything else.</summary>
        public int FormatVersion => formatVersion;
        public bool IsVersion1 => formatVersion == 1;
        /// <summary>Why the file cannot be played, or empty.</summary>
        public string Error => !string.IsNullOrEmpty(error) ? error : _openError ?? string.Empty;
        public bool IsValid => formatVersion == 2 && string.IsNullOrEmpty(error) && data != null && data.Length > 0;
        /// <summary>Length of the analysed audio in seconds.</summary>
        public double Duration => duration;
        public int SampleRate => sampleRate;
        public string ToolName => toolName;
        public string ToolVersion => toolVersion;
        public string Profile => profile;
        public string SourceFile => sourceFile;
        public int ComponentCount => componentCount;
        public int EventStreamCount => eventStreamCount;
        /// <summary>True when the file holds chosen signals of a fuller analysis (specification section 9).</summary>
        public bool IsSubset => isSubset;
        /// <summary>Name of the full analysis a subset was made from, or empty.</summary>
        public string SubsetOf => subsetOf;
        /// <summary>"14 of 213 signals of Track.xas" for a subset; empty otherwise.</summary>
        public string SubsetSummary => subsetSummary;
        public long ByteCount => data != null ? data.LongLength : 0;
        public Xas2PreviewMode PreviewMode
        {
            get => previewMode;
            set => previewMode = value;
        }
        public Xas2PreviewData Preview => preview;

        /// <summary>
        /// The file, opened on first use and shared by everything that plays
        /// this asset. Null when the asset is not a valid version 2 file.
        /// Checksums were verified at import and are not verified again.
        /// </summary>
        public Xas2File File
        {
            get
            {
                if (_opened)
                    return _file;
                _opened = true;
                _file = null;
                _openError = null;
                if (!IsValid)
                    return null;
                try
                {
                    _file = Xas2File.Open(data, false);
                }
                catch (Exception exception) when (exception is InvalidDataException || exception is IndexOutOfRangeException)
                {
                    _openError = exception.Message;
                }
                return _file;
            }
        }

        /// <summary>
        /// Fills the asset from the bytes of a file. Validates everything:
        /// structure, every chunk and every checksum. Never throws for a bad
        /// file; <see cref="Error"/> says what is wrong.
        /// </summary>
        public void Load(byte[] bytes)
        {
            data = Array.Empty<byte>();
            formatVersion = 0;
            error = string.Empty;
            duration = 0;
            sampleRate = 0;
            toolName = toolVersion = profile = sourceFile = string.Empty;
            componentCount = eventStreamCount = 0;
            isSubset = false;
            subsetOf = subsetSummary = string.Empty;
            preview = new Xas2PreviewData();
            _file = null;
            _opened = false;
            _openError = null;

            Xas2Probe probe = Xas2File.Probe(bytes);
            if (probe == Xas2Probe.Version1)
            {
                formatVersion = 1;
                error = "This is an XAS version 1 file. It plays through an XAS Analysis asset (Create > Sonosthesia > XAS Analysis) on an XAS track, not through the version 2 track.";
                return;
            }
            if (probe != Xas2Probe.Version2)
            {
                error = "This is not an XAS file.";
                return;
            }
            try
            {
                Xas2File file = Xas2File.Open(bytes, true);
                file.Validate();
                Xas2Catalogue catalogue = file.Catalogue;
                formatVersion = 2;
                data = bytes;
                duration = file.Duration;
                sampleRate = file.TicksPerSecond;
                toolName = catalogue.ToolName;
                toolVersion = catalogue.ToolVersion;
                profile = catalogue.Profile;
                sourceFile = catalogue.SourceFile;
                componentCount = catalogue.Components.Count;
                eventStreamCount = catalogue.EventStreams.Count;
                if (catalogue.Subset != null)
                {
                    isSubset = true;
                    subsetOf = catalogue.Subset.SourceFile;
                    subsetSummary = catalogue.Subset.Summary(catalogue.SignalCount);
                }
                preview = Xas2PreviewBuilder.Build(file);
            }
            catch (Exception exception) when (exception is InvalidDataException || exception is IndexOutOfRangeException
                                               || exception is ArgumentException)
            {
                formatVersion = 2;
                error = exception.Message;
            }
        }

        /// <summary>A transient asset from the bytes of a file, for tests and tools.</summary>
        public static Xas2Analysis CreateFromBytes(byte[] bytes, string assetName = "XAS")
        {
            var analysis = CreateInstance<Xas2Analysis>();
            analysis.name = assetName;
            analysis.Load(bytes);
            return analysis;
        }
    }

    /// <summary>Builds what clips draw from a file. Runs at import.</summary>
    public static class Xas2PreviewBuilder
    {
        public const int MaximumBuckets = 4096;
        public const int MinimumLevelBuckets = 16;

        private static readonly string[] CurveCandidates = { "mix.loudness", "mix.rms", "mix.energy" };

        public static Xas2PreviewData Build(Xas2File file)
        {
            var preview = new Xas2PreviewData { Duration = Math.Max(file.Duration, 0) };
            if (file.TryGetEvents("structure.sections", out Xas2Events sections))
            {
                int count = sections.Count;
                preview.SectionStarts = new float[count];
                preview.SectionEnds = new float[count];
                preview.SectionLabels = new string[count];
                preview.SectionColours = new int[count];
                string[] labels = sections.Info.Labels;
                for (int index = 0; index < count; index++)
                {
                    preview.SectionStarts[index] = (float)sections.Start[index];
                    preview.SectionEnds[index] = (float)sections.End(index);
                    int label = sections.Label[index];
                    preview.SectionColours[index] = label;
                    preview.SectionLabels[index] = label < labels.Length ? labels[label] : string.Empty;
                }
            }
            if (file.TryGetEvents("bar.bars", out Xas2Events bars))
            {
                preview.BarTimes = new float[bars.Count];
                for (int index = 0; index < bars.Count; index++)
                    preview.BarTimes[index] = (float)bars.Start[index];
            }

            Xas2Component curve = null;
            foreach (string candidate in CurveCandidates)
                if (file.TryGetComponent(candidate, out curve) && curve.Dimension == 1 && curve.Frames > 1)
                    break;
                else
                    curve = null;
            if (curve == null)
                return preview;

            preview.CurveSignal = curve.Name;
            int buckets = Math.Min(MaximumBuckets, curve.Frames);
            int levels = 1;
            for (int size = buckets; size / 2 >= MinimumLevelBuckets; size /= 2)
                levels++;
            int total = 0;
            for (int level = 0, size = buckets; level < levels; level++, size = Math.Max(1, size / 2))
                total += size;
            var minimum = new float[total];
            var maximum = new float[total];
            double duration = Math.Max(file.Duration, 1e-6);
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                // Frames whose time falls in the bucket, at least one.
                double from = bucket * duration / buckets;
                double to = (bucket + 1) * duration / buckets;
                int first = Math.Min(Math.Max((int)Math.Ceiling((from - curve.Start) / curve.Period), 0), curve.Frames - 1);
                int last = Math.Min(Math.Max((int)Math.Ceiling((to - curve.Start) / curve.Period) - 1, first), curve.Frames - 1);
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                for (int frame = first; frame <= last; frame++)
                {
                    float value = (float)curve.Normalise(curve.Value(frame));
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
                minimum[bucket] = low;
                maximum[bucket] = high;
            }
            int offset = 0;
            for (int level = 1, size = buckets; level < levels; level++)
            {
                int next = Math.Max(1, size / 2);
                for (int bucket = 0; bucket < next; bucket++)
                {
                    // Two buckets of the level below; the last takes what is left.
                    int a = Math.Min(2 * bucket, size - 1);
                    int b = bucket == next - 1 ? size - 1 : Math.Min(2 * bucket + 1, size - 1);
                    float low = float.PositiveInfinity, high = float.NegativeInfinity;
                    for (int source = a; source <= b; source++)
                    {
                        low = Math.Min(low, minimum[offset + source]);
                        high = Math.Max(high, maximum[offset + source]);
                    }
                    minimum[offset + size + bucket] = low;
                    maximum[offset + size + bucket] = high;
                }
                offset += size;
                size = next;
            }
            preview.CurveMinimum = minimum;
            preview.CurveMaximum = maximum;
            preview.CurveBuckets = buckets;
            preview.CurveLevels = levels;
            return preview;
        }
    }
}
