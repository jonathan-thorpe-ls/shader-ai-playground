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
    /// Scene 1, <c>1 Strike Bench</c> (plan M7): what the builder made, the bench's schedule, and
    /// the scene played for one pass of its three sweeps, live, with what each strike became.
    /// </summary>
    public sealed class StrikeBenchTests
    {
        public const string ResultFolder = "Temp/VirtualInstrument";
        /// <summary>The take this test records: the collision channel through the second and third sweeps. Copied to <see cref="B.StrikeTakePath"/> it is scene 4's take.</summary>
        public static string RecordedTake => $"{ResultFolder}/StrikeBench.take.json";
        private static string ScenePath => B.ScenePath(B.StrikeBenchScene);

        private static T One<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();

        [Test]
        public void TheSceneIsBuiltAsTheBuilderSays()
        {
            if (!File.Exists(ScenePath)) Assert.Ignore($"{ScenePath} is not built: run Sonosthesia > Virtual Instrument > Phase 1 > Create All.");
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                ControlChannelHub hub = One<ControlChannelHub>(scene);
                var rows = hub.Declarations.ToDictionary(d => d.name);
                Assert.That(rows[B.Contacts].schema, Is.EqualTo(ChannelSchemas.CollisionName));
                Assert.That(rows[B.Gestures].schema, Is.EqualTo(GestureSchema.Name));
                Assert.That(rows[B.Gestures].maximumStrands, Is.EqualTo(8), "as many as the instrument's notes (D11)");
                Assert.That(rows[B.Gestures].whenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));

                GestureMap map = One<GestureMap>(scene);
                Assert.That(map.Input, Is.EqualTo(B.Contacts));
                Assert.That(map.Output, Is.EqualTo(B.Gestures));
                Assert.That(AssetDatabase.GetAssetPath(map.Mapping), Is.EqualTo(B.CollisionMappingPath));

                GestureVoices voices = One<GestureVoices>(scene);
                Assert.That(voices.Synth, Is.InstanceOf<WavetableSynthGenerator>());
                Assert.That(voices.Response, Is.EqualTo(B.Response(Phase1Patch.StruckBar)));
                WavetableSynthGenerator synth = (WavetableSynthGenerator)voices.Synth;
                Assert.That(synth.tables, Is.Not.Null);

                StrikeBench bench = One<StrikeBench>(scene);
                Assert.That(bench.ResponseCount, Is.EqualTo(2));
                Assert.That(bench.ResponseAt(0), Is.EqualTo(B.Response(Phase1Patch.StruckBar)));
                Assert.That(bench.ResponseAt(1), Is.EqualTo(B.Response(Phase1Patch.PluckedString)));

                GameObject bar = One<CollisionChannelSource>(scene).gameObject;
                Assert.That(bar.GetComponent<InteractionEndpoint>(), Is.Not.Null, "the map finds the bar's pitch through its endpoint");
                Assert.That(bar.GetComponent<GesturePitch>().Pitch, Is.EqualTo(B.BarPitch));
                Assert.That(One<SceneBounceThreshold>(scene).Threshold, Is.EqualTo(B.BounceThreshold));
                Assert.That(One<GestureOverlay>(scene), Is.Not.Null);
                foreach (Phase1Patch patch in VirtualInstrumentPhase1Patches.All)
                    Assert.That(B.Response(patch).Check(), Is.Empty, $"{patch}'s response");
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheBenchSweepsOneQuantityAtATime()
        {
            var plans = Enumerable.Range(0, 2 * StrikeBench.StrikesPerResponse).Select(i => StrikeBench.PlanOf(i, 2)).ToList();
            Assert.That(plans.Take(StrikeBench.StrikesPerResponse).All(p => p.Response == 0), Is.True);
            Assert.That(plans.Skip(StrikeBench.StrikesPerResponse).All(p => p.Response == 1), Is.True);
            foreach (StrikeSweep sweep in new[] { StrikeSweep.Incidence, StrikeSweep.Sharpness, StrikeSweep.Momentum })
            {
                var run = plans.Where(p => p.Response == 0 && p.Sweep == sweep).ToList();
                Assert.That(run.Count, Is.EqualTo(StrikeBench.StepsPerSweep));
                Assert.That(run.Select(p => p.AngleDegrees), sweep == StrikeSweep.Incidence ? Is.Ordered.Ascending : Is.All.EqualTo(StrikeBench.NeutralAngle));
                Assert.That(run.Select(p => p.Sharpness), sweep == StrikeSweep.Sharpness ? Is.Ordered.Ascending : Is.All.EqualTo(StrikeBench.NeutralSharpness));
                Assert.That(run.Select(p => p.Mass), sweep == StrikeSweep.Momentum ? Is.Ordered.Ascending : Is.All.EqualTo(StrikeBench.NeutralMass));
            }
        }

        /// <summary>Gathers each gesture at its begin, with the strike the bench was on.</summary>
        private sealed class Gatherer : IChannelListener
        {
            public readonly List<(StrikePlan plan, float[] values)> Gestures = new();
            public StrikeBench Bench;

            void IChannelListener.OnBegin(ControlChannel channel, int strand) =>
                Gestures.Add((Bench.Current, channel.Values(strand).Slice(0, GestureSchema.FieldCount).ToArray()));

            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
            void IChannelListener.OnStepped(ControlChannel channel) { }
        }

        private static float Mean(IEnumerable<(StrikePlan plan, float[] values)> run, StrikeSweep sweep, int step, GestureField field) =>
            run.Where(g => g.plan.Sweep == sweep && g.plan.Step == step).Select(g => g.values[(int)field]).DefaultIfEmpty(float.NaN).Average();

        /// <summary>The camera's view only (no overlay), when the screen cannot be captured.</summary>
        private static void CaptureCamera(Camera camera, string path)
        {
            if (camera == null) return;
            RenderTexture texture = new(1280, 720, 24);
            RenderTexture previous = camera.targetTexture, active = RenderTexture.active;
            camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            Texture2D image = new(texture.width, texture.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            image.Apply();
            camera.targetTexture = previous;
            RenderTexture.active = active;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Object.Destroy(image);
            texture.Release();
            Object.Destroy(texture);
        }

        [UnityTest]
        public IEnumerator ThePlayedSceneTurnsEachStrikeIntoANoteThatFollowsTheSweep()
        {
            if (!File.Exists(ScenePath)) Assert.Ignore($"{ScenePath} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            StrikeBench bench = Object.FindAnyObjectByType<StrikeBench>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            GestureVoices voices = Object.FindAnyObjectByType<GestureVoices>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            Assert.That(hub.TryGetChannel(B.Gestures, out ControlChannel gestures), Is.True);
            Gatherer gatherer = new() { Bench = bench };
            gestures.AddListener(gatherer);
            Assert.That(hub.TryGetChannel(B.Contacts, out ControlChannel contacts), Is.True);
            ChannelTakeRecorder recorder = new();
            ChannelTake take = null;

            float seconds = bench.LeadIn + StrikeBench.StrikesPerResponse * bench.Period + 0.5f;
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            Directory.CreateDirectory(ResultFolder);
            string capture = $"{ResultFolder}/{B.StrikeBenchScene}.png";
            while (Time.realtimeSinceStartup - start < seconds)
            {
                // The take starts a quarter of a second before the first strike of the second sweep.
                if (!recorder.IsRecording && recorder.Take == null && bench.Strikes == StrikeBench.StepsPerSweep + 1)
                    recorder.Start(contacts, contacts.FrameTime - 0.25);
                // It stops as the bench turns to the next response, before that strike lands.
                if (recorder.IsRecording && bench.Strikes > StrikeBench.StrikesPerResponse)
                    take = recorder.Stop();
                if (!captured && bench.Strikes >= 18)
                {
                    if (File.Exists(capture)) File.Delete(capture);
                    ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(capture));
                    for (int f = 0; f < 30 && !File.Exists(capture); f++) yield return null;
                    if (!File.Exists(capture)) CaptureCamera(Camera.main, capture);
                    captured = File.Exists(capture);
                }
                yield return null;
            }
            gestures.RemoveListener(gatherer);
            if (recorder.IsRecording) take = recorder.Stop();
            if (take != null)
            {
                // A stream still open is the next response's first strike: not of this take.
                take.streams.RemoveAll(st => !st.Ended);
                take.notes = "1 Strike Bench, the struck bar: the second and third sweeps (a palm to a nail, then the mass), recorded by StrikeBenchTests.";
                File.WriteAllText(RecordedTake, take.ToJson(true));
            }
            int strikes = Mathf.Min(bench.Strikes, StrikeBench.StrikesPerResponse);
            var run = gatherer.Gestures.Where(g => g.plan.Response == 0).ToList();
            long notes = voices.NotesBegun, notPlayed = voices.NotesNotPlayed;
            var problems = map.Problems.Concat(voices.Problems).ToList();
            yield return new ExitPlayMode();

            StringBuilder report = new();
            report.AppendLine($"1 Strike Bench, one pass on the struck bar: {strikes} strikes, {run.Count} gestures, {notes} notes begun, {notPlayed} not played");
            report.AppendLine("sweep      step  value                energy  hardness  brightness  damping  lift  pitch");
            foreach (var g in run)
            {
                StrikePlan p = g.plan;
                string value = p.Sweep switch
                {
                    StrikeSweep.Incidence => $"{p.AngleDegrees:0}°",
                    StrikeSweep.Sharpness => $"s {p.Sharpness:0.00} h {p.Hardness:0.00}",
                    _ => $"{p.Mass:0.000} kg",
                };
                float[] v = g.values;
                report.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-10} {1,4}  {2,-18} {3,7:0.00} {4,9:0.00} {5,11:0.00} {6,8:0.00} {7,5:0.00} {8,6:0.0}",
                    p.Sweep, p.Step + 1, value, v[(int)GestureField.Energy], v[(int)GestureField.Hardness], v[(int)GestureField.Brightness],
                    v[(int)GestureField.Damping], v[(int)GestureField.Lift], v[(int)GestureField.Pitch]));
            }
            File.WriteAllText($"{ResultFolder}/{B.StrikeBenchScene}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());

            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(captured, Is.True, "the capture");
            Assert.That(strikes, Is.EqualTo(StrikeBench.StrikesPerResponse));
            Assert.That(take, Is.Not.Null, "the take");
            Assert.That(take.streams.Count, Is.GreaterThanOrEqualTo(2 * StrikeBench.StepsPerSweep), "a stream a strike of the two sweeps");
            Assert.That(run.Select(g => g.plan.Index).Distinct().Count(), Is.EqualTo(strikes), "every strike made a gesture");
            Assert.That(run.Count, Is.LessThanOrEqualTo(strikes + 2), "one gesture a strike, a rebound at most now and then");
            Assert.That(notPlayed, Is.Zero);
            Assert.That(notes, Is.GreaterThanOrEqualTo(run.Count), "every gesture a note");
            Assert.That(run.All(g => Mathf.Approximately(g.values[(int)GestureField.Pitch], B.BarPitch)), Is.True, "the bar's pitch");

            int last = StrikeBench.StepsPerSweep - 1;
            Assert.That(Mean(run, StrikeSweep.Incidence, last, GestureField.Hardness),
                Is.GreaterThan(Mean(run, StrikeSweep.Incidence, 0, GestureField.Hardness)), "a perpendicular strike is harder than a grazing one");
            Assert.That(Mean(run, StrikeSweep.Incidence, 0, GestureField.Brightness),
                Is.GreaterThan(Mean(run, StrikeSweep.Incidence, last, GestureField.Brightness)), "a grazing strike is brighter (it slides)");
            Assert.That(Mean(run, StrikeSweep.Sharpness, last, GestureField.Hardness),
                Is.GreaterThan(Mean(run, StrikeSweep.Sharpness, 0, GestureField.Hardness)), "a nail is harder than a palm");
            Assert.That(Mean(run, StrikeSweep.Sharpness, last, GestureField.Brightness),
                Is.GreaterThan(Mean(run, StrikeSweep.Sharpness, 0, GestureField.Brightness)), "and brighter");
            var energies = Enumerable.Range(0, StrikeBench.StepsPerSweep).Select(s => Mean(run, StrikeSweep.Momentum, s, GestureField.Energy)).ToList();
            Assert.That(energies, Is.Ordered.Ascending, "a heavier striker gives more energy");
        }
    }
}
