using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sonosthesia.Xas.Tests
{
    /// <summary>
    /// The conformance fixture of the pipeline (schemas/xas2.md, section 8):
    /// a synthetic file and the results of the reference reader. Regenerate
    /// both with `sonosthesia-audio conformance -o Tests/EditMode/Fixtures`.
    /// </summary>
    internal static class Xas2Fixture
    {
        public const string Folder = "Packages/com.sonosthesia.xas/Tests/EditMode/Fixtures";
        public const string FileName = "conformance.xas";
        public const string ExpectedName = "conformance.expected.json";

        private static byte[] _bytes;
        private static Xas2File _file;
        private static Xas2JsonValue _expected;

        public static string FilePath => Path.GetFullPath(Path.Combine(Folder, FileName));

        /// <summary>A fresh copy of the bytes of the fixture, to open or to damage.</summary>
        public static byte[] Bytes()
        {
            _bytes ??= File.ReadAllBytes(FilePath);
            return (byte[])_bytes.Clone();
        }

        /// <summary>The fixture, opened once with every checksum verified.</summary>
        public static Xas2File File_
        {
            get
            {
                if (_file == null)
                {
                    _file = Xas2File.Open(Bytes());
                    _file.Validate();
                }
                return _file;
            }
        }

        public static Xas2JsonValue Expected =>
            _expected ??= Xas2JsonValue.Parse(
                File.ReadAllText(Path.GetFullPath(Path.Combine(Folder, ExpectedName)), Encoding.UTF8));

        // ---- the export group: a subset of the conformance file (pipeline fixtures/export) ----

        public const string SubsetFolder = Folder + "/export";
        public const string SubsetName = "subset.xas";
        public const string SubsetExpectedName = "export.expected.json";
        public const string SelectionName = "selection.xsel.json";

        private static Xas2File _subset;
        private static Xas2JsonValue _subsetExpected;

        public static string SubsetPath => Path.GetFullPath(Path.Combine(SubsetFolder, SubsetName));

        /// <summary>The subset, opened once with every checksum verified.</summary>
        public static Xas2File Subset
        {
            get
            {
                if (_subset == null)
                {
                    _subset = Xas2File.Open(File.ReadAllBytes(SubsetPath));
                    _subset.Validate();
                }
                return _subset;
            }
        }

        /// <summary>What the pipeline recorded about the subset it wrote.</summary>
        public static Xas2JsonValue SubsetExpected =>
            _subsetExpected ??= Xas2JsonValue.Parse(
                File.ReadAllText(Path.GetFullPath(Path.Combine(SubsetFolder, SubsetExpectedName)), Encoding.UTF8));

        /// <summary>
        /// The names of the signals a baked recipe is computed from:
        /// 'source', the operands 'a' and 'b' (names or nested recipes), and
        /// the position signal of any musical unit or duration it uses.
        /// </summary>
        public static void RecipeSignals(Xas2JsonValue recipe, ICollection<string> names)
        {
            if (recipe == null || !recipe.IsObject)
                return;
            foreach (string key in new[] { "source", "a", "b" })
            {
                Xas2JsonValue value = recipe[key];
                if (value.IsString)
                    names.Add(value.AsString(string.Empty));
                else if (value.IsObject)
                    RecipeSignals(value, names);
            }
            for (int index = 0; index < recipe.Count; index++)
            {
                Xas2JsonValue value = recipe[index];
                if (!value.IsString)
                    continue;
                string text = value.AsString(string.Empty);
                string position = null;
                if (recipe.NameAt(index) == "unit" && Xas2Duration.TryParseUnit(text, out Xas2Unit unit))
                    position = Xas2Catalogue.PositionName(unit);
                else if (Xas2Duration.TryParse(text, out Xas2Duration duration) && duration.IsMusical)
                    position = Xas2Catalogue.PositionName(duration.Unit);
                if (position != null && !names.Contains(position))
                    names.Add(position);
            }
        }

        public static IEnumerable<Xas2JsonValue> Cases(string op)
        {
            Xas2JsonValue cases = Expected["cases"];
            for (int index = 0; index < cases.Count; index++)
                if (cases[index]["op"].AsString(string.Empty) == op)
                    yield return cases[index];
        }

        /// <summary>The query times of a case: 't' in seconds or 'ticks' (seconds = tick / sample rate).</summary>
        public static double[] Times(Xas2File file, Xas2JsonValue @case)
        {
            Xas2JsonValue ticks = @case["ticks"];
            Xas2JsonValue seconds = @case["t"];
            var times = new double[ticks.IsArray ? ticks.Count : seconds.Count];
            for (int index = 0; index < times.Length; index++)
                times[index] = ticks.IsArray
                    ? ticks[index].AsLong() / (double)file.TicksPerSecond
                    : seconds[index].AsDouble();
            return times;
        }

        public static Xas2Duration Duration(Xas2JsonValue value, Xas2Duration fallback)
        {
            if (value.IsNumber)
                return new Xas2Duration(value.AsDouble());
            return value.IsString ? Xas2Duration.Parse(value.AsString(string.Empty)) : fallback;
        }

        public static T Enum<T>(Xas2JsonValue value, T fallback) where T : struct
        {
            if (!value.IsString)
                return fallback;
            string text = value.AsString(string.Empty);
            object parsed = fallback;
            bool ok = (object)fallback switch
            {
                Xas2Alignment => Xas2Ops.TryParse(text, out Xas2Alignment a) && Box(a, out parsed),
                Xas2Shape => Xas2Ops.TryParse(text, out Xas2Shape s) && Box(s, out parsed),
                Xas2Statistic => Xas2Ops.TryParse(text, out Xas2Statistic s) && Box(s, out parsed),
                Xas2Curve => Xas2Ops.TryParse(text, out Xas2Curve c) && Box(c, out parsed),
                Xas2Combine => Xas2Ops.TryParse(text, out Xas2Combine c) && Box(c, out parsed),
                _ => false
            };
            if (!ok)
                throw new FormatException($"Unknown {typeof(T).Name} '{text}'.");
            return (T)parsed;
        }

        private static bool Box(object value, out object boxed)
        {
            boxed = value;
            return true;
        }

        public static Xas2Unit Unit(Xas2JsonValue value)
        {
            if (!value.IsString)
                return Xas2Unit.Seconds;
            if (!Xas2Duration.TryParseUnit(value.AsString(string.Empty), out Xas2Unit unit))
                throw new FormatException($"Unknown unit '{value.AsString(string.Empty)}'.");
            return unit;
        }

        /// <summary>
        /// The view a case or recipe asks for: 'channel', 'label' (a name or a
        /// list of names) and least attribute values ('minimum' as an object,
        /// or 'min_level' and 'min_weight').
        /// </summary>
        public static Xas2EventView View(Xas2File file, Xas2JsonValue query, string nameKey = "name",
            bool channelOnly = false)
        {
            string name = query[nameKey].AsString(string.Empty);
            Xas2EventStreamInfo info = file.GetEvents(name).Info;
            var channels = new List<string>();
            var labels = new List<string>();
            var minimums = new List<KeyValuePair<string, float>>();
            if (query["channel"].IsString)
                channels.Add(query["channel"].AsString(string.Empty));
            if (!channelOnly)
            {
                Xas2JsonValue label = query["label"];
                if (label.IsString)
                    labels.Add(label.AsString(string.Empty));
                for (int index = 0; label.IsArray && index < label.Count; index++)
                    labels.Add(label[index].AsString(string.Empty));
                Xas2JsonValue minimum = query["minimum"];
                for (int index = 0; minimum.IsObject && index < minimum.Count; index++)
                    minimums.Add(new KeyValuePair<string, float>(minimum.NameAt(index), minimum[index].AsFloat()));
                if (query["min_level"].IsNumber)
                    minimums.Add(new KeyValuePair<string, float>("level", query["min_level"].AsFloat()));
                if (query["min_weight"].IsNumber)
                    minimums.Add(new KeyValuePair<string, float>("weight", query["min_weight"].AsFloat()));
            }
            if (!Xas2EventFilter.TryCreate(info, channels, labels, minimums, out Xas2EventFilter filter,
                    out string error))
                throw new InvalidDataException(error);
            return file.GetView(name, filter);
        }

        /// <summary>
        /// The envelope a case or recipe describes, with the defaults of the
        /// reference reader. A recipe has one 'curve' for both sides unless it
        /// names them separately.
        /// </summary>
        public static Xas2Envelope Envelope(Xas2File file, Xas2JsonValue query, string nameKey = "name")
        {
            Xas2EventView view = View(file, query, nameKey);
            Xas2Curve curve = Enum(query["curve"], Xas2Curve.Linear);
            Xas2EnvelopeSpec spec = Xas2EnvelopeSpec.Default;
            spec.Attack = Duration(query["attack"], Xas2Duration.Zero);
            spec.Hold = Duration(query["hold"], Xas2Duration.Zero);
            spec.Decay = Duration(query["decay"], new Xas2Duration(200 * 0.001));
            if (query["lead"].AsString(string.Empty) == "attack")
                spec.LeadIsAttack = true;
            else
                spec.Lead = Duration(query["lead"], Xas2Duration.Zero);
            spec.AttackCurve = Enum(query["attack_curve"], curve);
            spec.DecayCurve = Enum(query["decay_curve"], curve);
            spec.Combine = Enum(query["combine"], Xas2Combine.Maximum);
            if (query["scale_by"].IsString)
            {
                spec.ScaleAttribute = view.Events.Info.AttributeIndex(query["scale_by"].AsString(string.Empty));
                if (spec.ScaleAttribute < 0)
                    throw new InvalidDataException($"No attribute '{query["scale_by"].AsString(string.Empty)}'.");
                if (query["scale_range"].Count == 2)
                {
                    spec.ScaleLow = query["scale_range"][0].AsDouble();
                    spec.ScaleHigh = query["scale_range"][1].AsDouble();
                }
            }
            return new Xas2Envelope(file, view, spec);
        }

        public static Xas2Envelope Approach(Xas2File file, Xas2JsonValue query, string nameKey = "name")
        {
            Xas2EventView view = View(file, query, nameKey);
            Xas2Curve curve = Enum(query["curve"], Xas2Curve.Linear);
            return new Xas2Envelope(file, view, Xas2EnvelopeSpec.Approach(
                Duration(query["length"], new Xas2Duration(1, Xas2Unit.Bar)), curve,
                Duration(query["release"], Xas2Duration.Zero), Enum(query["release_curve"], curve)));
        }

        public static Xas2Window Window(Xas2File file, Xas2JsonValue query, string nameKey = "name")
        {
            Xas2Component component = file.GetComponent(query[nameKey].AsString(string.Empty));
            var spec = new Xas2WindowSpec
            {
                Width = Duration(query["width"], new Xas2Duration(1.0)),
                Alignment = Enum(query["alignment"], Xas2Alignment.Trailing),
                Shape = Enum(query["shape"], Xas2Shape.Box),
                Statistic = Enum(query["statistic"], Xas2Statistic.Mean),
                Offset = query["offset"].AsDouble()
            };
            return new Xas2Window(file, component, query["element"].AsInt(), spec);
        }

        /// <summary>The bytes of the fixture with the checksums of the header fixed after a change to it.</summary>
        public static void SealHeader(byte[] data)
        {
            WriteU32(data, 60, Xas2Crc.Compute(data, 0, 60));
        }

        public static void WriteU16(byte[] data, int offset, ushort value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
        }

        public static void WriteU32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        public static uint ReadU32(byte[] data, int offset) =>
            (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));

        public static long ReadU64(byte[] data, int offset) =>
            ReadU32(data, offset) | ((long)ReadU32(data, offset + 4) << 32);
    }
}
