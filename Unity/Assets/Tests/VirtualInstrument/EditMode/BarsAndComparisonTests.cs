using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Unity;
using Sonosthesia.VirtualInstrument.Demos;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using B = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// Scenes 3 and 4 (plan M9): <c>3 Bars And Strikers</c>, the bars and strikers played by the
    /// dropper, and <c>4 Mapping Comparison</c>, one take through three mappings and sounds,
    /// offline through the harness and live in the scene.
    /// </summary>
    public sealed class BarsAndComparisonTests
    {
        private static string Folder => StrikeBenchTests.ResultFolder;

        private static T One<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();

        private static IEnumerable<T> All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        private static Scene Open(string path, out bool opened)
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            opened = !scene.isLoaded;
            return opened ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : scene;
        }

        private static IEnumerator Capture(string path)
        {
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(Path.GetFullPath(path));
            for (int f = 0; f < 30 && !File.Exists(path); f++) yield return null;
        }

        // ------------------------------------------------------------------ 3 Bars And Strikers

        [Test]
        public void TheBarsSceneIsBuiltAsTheBuilderSays()
        {
            string path = B.ScenePath(B.BarsAndStrikersScene);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            Scene scene = Open(path, out bool opened);
            try
            {
                var bars = All<CollisionChannelSource>(scene).ToList();
                Assert.That(bars.Select(b => b.GetComponent<ContactPitch>().Pitch), Is.EquivalentTo(B.BarPitches));
                Assert.That(bars.All(b => b.GetComponent<InteractionEndpoint>() != null && b.GetComponent<ContactProfile>() != null), Is.True);
                StrikerDropper dropper = One<StrikerDropper>(scene);
                Assert.That(dropper.StrikerCount, Is.EqualTo(B.Strikers.Length));
                Assert.That(dropper.BarCount, Is.EqualTo(B.BarPitches.Length));
                for (int i = 0; i < dropper.StrikerCount; i++)
                {
                    Rigidbody body = dropper.StrikerAt(i);
                    Assert.That(dropper.NameOf(i), Is.EqualTo(B.Strikers[i].name));
                    Assert.That(body.mass, Is.EqualTo(B.Strikers[i].mass));
                    Assert.That(body.GetComponent<ContactProfile>().Sharpness, Is.EqualTo(B.Strikers[i].sharpness));
                    Assert.That(body.GetComponent<InteractionEndpoint>(), Is.Not.Null);
                }
                GestureMap map = One<GestureMap>(scene);
                Assert.That(AssetDatabase.GetAssetPath(map.Mapping), Is.EqualTo(B.CollisionMappingPath));
                StrikeBenchTests.HasSounds(scene, Phase1Patch.StruckBar, Phase1Patch.PluckedString);
                Assert.That(One<SceneBounceThreshold>(scene).Threshold, Is.EqualTo(B.BounceThreshold));
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheDropperTakesEachStrikerInTurnAlongTheMelody()
        {
            var plans = Enumerable.Range(0, 24).Select(i => StrikerDropper.PlanOf(i, 4)).ToList();
            Assert.That(plans.Select(p => p.Striker), Is.EqualTo(Enumerable.Range(0, 24).Select(i => i % 4)));
            Assert.That(plans.Select(p => p.Bar).Distinct().OrderBy(b => b), Is.EqualTo(Enumerable.Range(0, 5)), "every bar");
            for (int s = 0; s < 4; s++)
                Assert.That(plans.Where(p => p.Striker == s).Select(p => p.Bar).Distinct().Count(), Is.GreaterThan(1), "each striker on more than one bar");
        }

        /// <summary>
        /// Each contact as it begins (its striker, its bar, the drop it came in) and each gesture:
        /// the map begins a gesture in the step its contact begins, in the same order, so the
        /// n-th gesture is the n-th contact's.
        /// </summary>
        private sealed class DropGatherer : IChannelListener
        {
            public StrikerDropper Dropper;
            public ControlChannel Contacts, Gestures;
            public readonly List<(DropPlan plan, double since, int actor, int source)> ContactBegins = new();
            public readonly List<float[]> GestureBegins = new();
            public double DropTime;
            public int LastDrop = -1;

            void IChannelListener.OnBegin(ControlChannel channel, int strand)
            {
                var values = channel.Values(strand);
                if (channel == Gestures)
                {
                    GestureBegins.Add(values.Slice(0, GestureSchema.FieldCount).ToArray());
                    return;
                }
                int actor = (int)values[channel.Schema.GetHandle(ChannelSchemas.CollisionFields.Actor).Offset];
                int source = (int)values[channel.Schema.GetHandle(ChannelSchemas.CollisionFields.Source).Offset];
                ContactBegins.Add((Dropper.Current, channel.FrameTime - DropTime, actor, source));
            }

            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
            void IChannelListener.OnStepped(ControlChannel channel) { }
        }

        [UnityTest]
        public IEnumerator ThePlayedBarsSceneSoundsEachDropAtItsBar()
        {
            string path = B.ScenePath(B.BarsAndStrikersScene);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            StrikerDropper dropper = Object.FindAnyObjectByType<StrikerDropper>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            Assert.That(hub.TryGetChannel(B.Gestures, out ControlChannel gestures), Is.True);
            Assert.That(hub.TryGetChannel(B.Contacts, out ControlChannel contacts), Is.True);
            DropGatherer gatherer = new() { Dropper = dropper, Contacts = contacts, Gestures = gestures };
            contacts.AddListener(gatherer);
            gestures.AddListener(gatherer);
            int[] strikerIds = Enumerable.Range(0, dropper.StrikerCount).Select(i => dropper.StrikerAt(i).GetComponent<InteractionEndpoint>().Id).ToArray();
            int[] barIds = Enumerable.Range(0, dropper.BarCount).Select(i => dropper.BarAt(i).GetComponent<InteractionEndpoint>().Id).ToArray();

            const int drops = 20;
            float seconds = dropper.LeadIn + drops * dropper.Period + 0.5f;
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            Directory.CreateDirectory(Folder);
            string capture = $"{Folder}/{B.BarsAndStrikersScene}.png";
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (dropper.Drops - 1 != gatherer.LastDrop)
                {
                    gatherer.LastDrop = dropper.Drops - 1;
                    gatherer.DropTime = gestures.FrameTime;
                }
                if (!captured && dropper.Drops == 11 && gestures.FrameTime - gatherer.DropTime > 0.2)
                {
                    yield return Capture(capture);
                    captured = File.Exists(capture);
                }
                yield return null;
            }
            gestures.RemoveListener(gatherer);
            contacts.RemoveListener(gatherer);
            int dropped = dropper.Drops;
            long notPlayed = voices.VoicesNotPlayed, notes = voices.VoicesBegun;
            var problems = map.Problems.Concat(Object.FindAnyObjectByType<SoundMap>().Problems).Concat(voices.Problems).ToList();
            yield return new ExitPlayMode();

            // The first contact of the dropped striker after each drop, with its gesture.
            int paired = Mathf.Min(gatherer.ContactBegins.Count, gatherer.GestureBegins.Count);
            var first = Enumerable.Range(0, paired)
                .Select(i => (c: gatherer.ContactBegins[i], values: gatherer.GestureBegins[i]))
                .Where(x => x.c.actor == strikerIds[x.c.plan.Striker] && x.c.since < 0.5)
                .GroupBy(x => x.c.plan.Index).Select(g => g.First()).ToList();
            StringBuilder report = new();
            report.AppendLine($"3 Bars And Strikers: {dropped} drops, {gatherer.ContactBegins.Count} contacts, {gatherer.GestureBegins.Count} gestures, {notes} notes begun, {notPlayed} not played");
            report.AppendLine("drop  striker  bar  hit  pitch  after   energy  hardness  brightness");
            foreach (var g in first)
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,4}  {1,-7} {2,4} {3,4} {4,6:0} {5,6:0.000} {6,8:0.00} {7,9:0.00} {8,11:0.00}",
                    g.c.plan.Index + 1, B.Strikers[g.c.plan.Striker].name, g.c.plan.Bar + 1, System.Array.IndexOf(barIds, g.c.source) + 1,
                    g.values[(int)GestureField.Pitch], g.c.since,
                    g.values[(int)GestureField.Energy], g.values[(int)GestureField.Hardness], g.values[(int)GestureField.Brightness]));
            File.WriteAllText($"{Folder}/{B.BarsAndStrikersScene}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());

            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(captured, Is.True, "the capture");
            Assert.That(dropped, Is.GreaterThanOrEqualTo(drops));
            Assert.That(notPlayed, Is.Zero);
            Assert.That(gatherer.GestureBegins.Count, Is.EqualTo(gatherer.ContactBegins.Count), "a gesture a contact");
            Assert.That(notes, Is.GreaterThanOrEqualTo(gatherer.GestureBegins.Count - 1), "every gesture a note");
            Assert.That(first.Count(g => g.c.source == barIds[g.c.plan.Bar]), Is.GreaterThanOrEqualTo((int)(0.9f * drops)), "a drop first hits the bar it falls on");
            Assert.That(first.Count(g => Mathf.Approximately(g.values[(int)GestureField.Pitch], B.BarPitches[g.c.plan.Bar])),
                Is.GreaterThanOrEqualTo((int)(0.9f * drops)), "and is heard at that bar's pitch");
            float Mean(string striker, GestureField field) =>
                first.Where(g => B.Strikers[g.c.plan.Striker].name == striker).Select(g => g.values[(int)field]).DefaultIfEmpty(float.NaN).Average();
            Assert.That(Mean("Nail", GestureField.Hardness), Is.GreaterThan(Mean("Palm", GestureField.Hardness)), "a nail is harder than a palm");
            Assert.That(Mean("Nail", GestureField.Brightness), Is.GreaterThan(Mean("Palm", GestureField.Brightness)), "and brighter");
            Assert.That(Mean("Heavy", GestureField.Energy), Is.GreaterThan(Mean("Light", GestureField.Energy)), "a heavy striker gives more energy");
        }

        // ------------------------------------------------------------------ 4 Mapping Comparison

        private static ChannelTake Take()
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(B.StrikeTakePath);
            if (asset == null) Assert.Ignore($"{B.StrikeTakePath} is missing.");
            return ChannelTake.FromAsset(asset);
        }

        [Test]
        public void TheComparisonSceneIsBuiltAsTheBuilderSays()
        {
            string path = B.ScenePath(B.MappingComparisonScene);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            Scene scene = Open(path, out bool opened);
            try
            {
                TakePlayer player = One<TakePlayer>(scene);
                Assert.That(player.ChannelName, Is.EqualTo(B.Contacts));
                Assert.That(player.Take, Is.Not.Null, "the take");
                Assert.That(player.Take.schema, Is.EqualTo(ChannelSchemas.CollisionName));
                MappingComparison comparison = One<MappingComparison>(scene);
                ComparisonLane[] lanes = B.ComparisonLanes();
                Assert.That(comparison.LaneCount, Is.EqualTo(lanes.Length));
                for (int l = 0; l < lanes.Length; l++)
                {
                    Assert.That(comparison.LaneAt(l).mapping, Is.EqualTo(lanes[l].mapping), $"lane {l + 1}'s mapping");
                    Assert.That(comparison.LaneAt(l).sound, Is.EqualTo(lanes[l].sound), $"lane {l + 1}'s sound");
                }
                StrikeBenchTests.HasSounds(scene, B.ComparisonSounds);
                Assert.That(GestureMappingEditorProblems(lanes[1].mapping), Is.Empty, "the second mapping resolves");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static List<string> GestureMappingEditorProblems(GestureMapping mapping) =>
            Sonosthesia.Instrument.Editor.GestureMappingEditor.Problems(mapping);

        [Test]
        public void TheTakeHeardThroughEachLaneDiffersAsTheLaneSays()
        {
            ChannelTake take = Take();
            WavetableSet tables = AssetDatabase.LoadAssetAtPath<WavetableSet>(VirtualInstrumentDemoUtility.FactoryTables);
            if (tables == null) Assert.Ignore("No factory wavetables.");
            ComparisonLane[] lanes = B.ComparisonLanes();
            var results = lanes.Select(l => GestureHarness.Run(take, l.mapping, B.Mapping(B.ComparisonSounds[l.sound]), VirtualInstrumentPhase1Patches.ReadPatch(B.ComparisonSounds[l.sound]), tables,
                new GestureHarness.Settings { DefaultPitch = B.BarPitch, After = 1.5 })).ToList();

            StringBuilder report = new();
            report.AppendLine($"4 Mapping Comparison, offline: the take of {take.streams.Count} strikes through each lane");
            for (int l = 0; l < lanes.Length; l++)
            {
                var r = results[l];
                report.AppendLine($"{l + 1}. {lanes[l].label}: {r.GesturesBegun} gestures, {r.VoicesBegun} notes, {r.VoicesNotPlayed} not played; {string.Join("; ", r.Problems)}");
                for (int n = 0; n < r.Gestures.Count; n++)
                {
                    float[] g = r.Gestures[n];
                    string m = n < r.Measures.Count ? r.Measures[n].ToString() : "";
                    report.AppendLine(string.Format(CultureInfo.InvariantCulture, "   {0,2}  e {1:0.00}  h {2:0.00}  b {3:0.00}   {4}",
                        n + 1, g[(int)GestureField.Energy], g[(int)GestureField.Hardness], g[(int)GestureField.Brightness], m));
                }
            }
            Directory.CreateDirectory(Folder);
            File.WriteAllText($"{Folder}/{B.MappingComparisonScene}.offline.txt", report.ToString());
            TestContext.WriteLine(report.ToString());

            int strikes = take.streams.Count;
            foreach (var r in results)
            {
                Assert.That(r.Problems, Is.Empty, string.Join("; ", r.Problems));
                Assert.That(r.GesturesBegun, Is.EqualTo(strikes));
                Assert.That(r.VoicesNotPlayed, Is.Zero);
                Assert.That(r.Measures.Count, Is.EqualTo(strikes));
            }
            int sweep = StrikeBench.StepsPerSweep;
            // The mass sweep is the take's second half.
            var mass = Enumerable.Range(strikes - sweep, sweep).ToList();
            float B0(int lane, int n) => results[lane].Gestures[n][(int)GestureField.Brightness];
            float E(int lane, int n) => results[lane].Gestures[n][(int)GestureField.Energy];
            Assert.That(mass.Select(n => B0(0, n)).Max() - mass.Select(n => B0(0, n)).Min(), Is.LessThan(0.05f), "lane 1: the mass leaves brightness alone");
            Assert.That(mass.Select(n => B0(1, n)), Is.Ordered.Descending, "lane 2: a heavier striker is darker");
            Assert.That(mass.Select(n => E(1, n)), Is.EqualTo(mass.Select(n => E(0, n))).Within(1e-5f), "with the same energy as lane 1");
            Assert.That(results[1].Measures[mass[^1]].CentroidHz, Is.LessThan(results[1].Measures[mass[0]].CentroidHz),
                "lane 2: the heaviest strike's centroid is below the lightest's");
            for (int n = 0; n < strikes; n++)
                Assert.That(results[2].Gestures[n], Is.EqualTo(results[0].Gestures[n]).Within(1e-5f), $"lane 3: the same gestures as lane 1 (strike {n + 1})");
            // The string's mapping moves the cutoff from -1.5 to +2 octaves with brightness, the bar's by 1.5 either way.
            double Spread(int lane) => results[lane].Measures[sweep - 1].CentroidHz - results[lane].Measures[0].CentroidHz;
            Assert.That(Spread(2), Is.GreaterThan(Spread(0)), "lane 3: the string's centroid spans more from a palm to a nail than the bar's");
        }

        [UnityTest]
        public IEnumerator ThePlayedComparisonSceneHearsTheTakeThroughEachLaneInTurn()
        {
            string path = B.ScenePath(B.MappingComparisonScene);
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built.");
            if (!File.Exists(B.StrikeTakePath)) Assert.Ignore($"{B.StrikeTakePath} is missing.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            MappingComparison comparison = Object.FindAnyObjectByType<MappingComparison>();
            TakePlayer player = Object.FindAnyObjectByType<TakePlayer>();
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            int lanes = comparison.LaneCount;
            int strikes = player.Take.streams.Count;
            float seconds = (float)(lanes * player.Period) + 1f;
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            string capture = $"{Folder}/{B.MappingComparisonScene}.png";
            Directory.CreateDirectory(Folder);
            while (Time.realtimeSinceStartup - start < seconds)
            {
                // Stop in the gap after the last lane, before the first lane's readings are cleared for its next pass.
                if (comparison.Pass >= lanes || (comparison.Pass == lanes - 1 && player.PassTime > player.Take.duration + 0.3)) break;
                if (!captured && comparison.Pass == lanes - 1 && player.PassTime > 0.6 * player.Take.duration)
                {
                    yield return Capture(capture);
                    captured = File.Exists(capture);
                }
                yield return null;
            }
            var readings = Enumerable.Range(0, lanes).Select(l => Enumerable.Range(0, MappingComparison.MaximumNotes).Select(n => comparison.Reading(l, n)).ToList()).ToList();
            long notPlayed = voices.VoicesNotPlayed;
            var problems = map.Problems.Concat(Object.FindAnyObjectByType<SoundMap>().Problems).Concat(voices.Problems).ToList();
            int passes = comparison.Pass + 1;
            yield return new ExitPlayMode();

            StringBuilder report = new();
            report.AppendLine($"4 Mapping Comparison, played: {passes} passes, {notPlayed} not played");
            for (int n = 0; n < strikes; n++)
            {
                report.Append($"{n + 1,3}");
                for (int l = 0; l < lanes; l++)
                {
                    var r = readings[l][n];
                    report.Append(string.Format(CultureInfo.InvariantCulture, "   | e {0:0.00} h {1:0.00} b {2:0.00} peak {3:0.000}", r.Energy, r.Hardness, r.Brightness, r.Peak));
                }
                report.AppendLine();
            }
            File.WriteAllText($"{Folder}/{B.MappingComparisonScene}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());

            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(captured, Is.True, "the capture");
            Assert.That(passes, Is.GreaterThanOrEqualTo(lanes), "a pass through each lane");
            Assert.That(notPlayed, Is.Zero);
            for (int l = 0; l < lanes; l++)
            {
                Assert.That(readings[l].Take(strikes).All(r => r.Seen), Is.True, $"lane {l + 1}: every strike a gesture");
                Assert.That(readings[l].Take(strikes).Count(r => r.Peak > 0f), Is.GreaterThanOrEqualTo(strikes - 1), $"lane {l + 1}: every gesture heard");
            }
            int heaviest = strikes - 1, lightest = strikes - StrikeBench.StepsPerSweep;
            Assert.That(readings[1][heaviest].Brightness, Is.LessThan(readings[1][lightest].Brightness), "lane 2: the heaviest strike is the darkest");
            Assert.That(readings[0][heaviest].Brightness, Is.EqualTo(readings[0][lightest].Brightness).Within(0.05f), "lane 1: the mass leaves brightness alone");
        }
    }
}
