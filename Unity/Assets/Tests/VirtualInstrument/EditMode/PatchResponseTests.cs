using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Object = UnityEngine.Object;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The monotonic relations of D14 for each of the four patches of Phase 1 (plan M6): one note
    /// at a time, every gesture field neutral but one, played through the patch's sound mapping into
    /// an offline render and measured. More hardness, a faster onset (the note-on to half its
    /// peak); more energy, a higher
    /// level; more brightness, a higher centroid; more lift, a longer fall. Nothing about whether
    /// it sounds good: that is the checkpoints'.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class PatchResponseTests
    {
        public enum Relation
        {
            HardnessShortensTheRise,
            EnergyRaisesTheLevel,
            BrightnessRaisesTheCentroid,
            LiftLengthensTheFall,
        }

        private static readonly float[] Values = { 0f, 0.5f, 1f };
        private static readonly StringBuilder Report = new();

        public static IEnumerable<TestCaseData> Cases() =>
            from patch in VirtualInstrumentPhase1Patches.All
            from relation in (Relation[])Enum.GetValues(typeof(Relation))
            select new TestCaseData(patch, relation).SetName($"{patch}: {relation}");

        private static GestureField FieldOf(Relation relation) => relation switch
        {
            Relation.HardnessShortensTheRise => GestureField.Hardness,
            Relation.EnergyRaisesTheLevel => GestureField.Energy,
            Relation.BrightnessRaisesTheCentroid => GestureField.Brightness,
            _ => GestureField.Lift,
        };

        /// <summary>One note: every field neutral but <paramref name="field"/>; a held patch is held with some pressure.</summary>
        public static ChannelTake OneNote(Phase1Patch patch, GestureField field, float value)
        {
            bool held = VirtualInstrumentPhase1Patches.IsHeld(patch);
            TakeBuilder builder = new(GestureSchema.Schema);
            builder.Hold(0.1, held ? 0.8 : 0.1, v =>
            {
                for (int f = 0; f < GestureSchema.FieldCount; f++)
                {
                    GestureField g = (GestureField)f;
                    if (g == GestureField.PositionY) continue;
                    string name = GestureSchema.FieldName(g, out _);
                    if (g == GestureField.PositionX) v.Set(name, Vector2.zero);
                    else v.Set(name, GestureSchema.NeutralOf(g));
                }
                if (held) v.Set("pressure", 0.5f);
                v.Set(GestureSchema.FieldName(field, out int component), value);
            });
            return builder.Take;
        }

        private static double Measure(GestureNoteMeasure m, Relation relation) => relation switch
        {
            Relation.HardnessShortensTheRise => m.OnsetMs,
            Relation.EnergyRaisesTheLevel => m.LevelDb,
            Relation.BrightnessRaisesTheCentroid => m.CentroidHz,
            _ => m.FallMs,
        };

        [OneTimeSetUp]
        public void Start() => Report.Clear();

        [OneTimeTearDown]
        public void WriteReport()
        {
            if (Report.Length == 0) return;
            Directory.CreateDirectory("Temp/VirtualInstrument");
            File.WriteAllText("Temp/VirtualInstrument/M6-Patches.txt",
                "M6: each patch, one gesture field at 0, 0.5 and 1, the others neutral (onset, rise, level, centroid, fall)\n" + Report);
        }

        [TestCaseSource(nameof(Cases))]
        public void AFieldMovesItsDescriptorOneWay(Phase1Patch patch, Relation relation)
        {
            WavetableSet tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(VirtualInstrumentDemoUtility.FactoryTables);
            Assert.That(tables, Is.Not.Null, "the factory tables");
            SoundMapping mapping = VirtualInstrumentPhase1Patches.MakeMapping(patch);
            try
            {
                SynthPatch sound = VirtualInstrumentPhase1Patches.ReadPatch(patch);
                Assert.That(sound.IsWavetable, Is.True, "a patch of the wavetable instrument");
                GestureField field = FieldOf(relation);
                var measures = new List<GestureNoteMeasure>();
                foreach (float value in Values)
                {
                    GestureHarness.Result result = GestureHarness.Run(OneNote(patch, field, value), null, mapping, sound, tables,
                        new GestureHarness.Settings { After = VirtualInstrumentPhase1Patches.IsHeld(patch) ? 7 : 3 });
                    Assert.That(result.Problems, Is.Empty, string.Join("; ", result.Problems));
                    Assert.That(result.Measures.Count, Is.EqualTo(1), $"{field} {value}: one note");
                    measures.Add(result.Measures[0]);
                }
                double[] d = measures.Select(m => Measure(m, relation)).ToArray();
                Report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-14} {1,-28} {2}", patch, relation,
                    string.Join(" | ", measures.Select((m, i) => string.Format(CultureInfo.InvariantCulture,
                        "{0:0.0}: onset {5:0.0} ms, rise {1:0.0} ms, {2:0.0} dB, {3:0} Hz, fall {4:0} ms", Values[i], m.RiseMs, m.LevelDb, m.CentroidHz, m.FallMs, m.OnsetMs)))));
                Assert.That(measures.All(m => m.LevelDb > -60), Is.True, "every note sounds");
                bool descending = relation == Relation.HardnessShortensTheRise;
                for (int i = 1; i < d.Length; i++)
                {
                    if (descending) Assert.That(d[i], Is.LessThan(d[i - 1]), $"{relation}: {Values[i - 1]} → {Values[i]} ({string.Join(", ", d)})");
                    else Assert.That(d[i], Is.GreaterThan(d[i - 1]), $"{relation}: {Values[i - 1]} → {Values[i]} ({string.Join(", ", d)})");
                }
            }
            finally
            {
                Object.DestroyImmediate(mapping);
            }
        }
    }
}
