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
    /// Scene 2, <c>2 Hold And Twist</c> (plan M8): what the builder made, the bench's schedule, and
    /// the scene played live through both patches, with what each held gesture became and what the
    /// synth did with it.
    /// </summary>
    public sealed class HoldAndTwistTests
    {
        private static string ScenePath => B.ScenePath(B.HoldAndTwistScene);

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
                Assert.That(rows[B.Touches].schema, Is.EqualTo(ChannelSchemas.TouchName));
                Assert.That(rows[B.Gestures].schema, Is.EqualTo(GestureSchema.Name));
                Assert.That(rows[B.Gestures].maximumStrands, Is.EqualTo(8), "as many as the instrument's notes (D11)");
                Assert.That(rows[B.Gestures].whenFull, Is.EqualTo(ChannelFullPolicy.StealOldest));

                GestureMap map = One<GestureMap>(scene);
                Assert.That(map.Input, Is.EqualTo(B.Touches));
                Assert.That(map.Output, Is.EqualTo(B.Gestures));
                Assert.That(AssetDatabase.GetAssetPath(map.Mapping), Is.EqualTo(B.TouchMappingPath));

                GestureVoices voices = One<GestureVoices>(scene);
                Assert.That(voices.Synth, Is.InstanceOf<WavetableSynthGenerator>());
                Assert.That(voices.Response, Is.EqualTo(B.Response(Phase1Patch.BowedGlass)));
                Assert.That(voices.StreamMode, Is.EqualTo(Sonosthesia.Sound.Unity.StreamMode.Ramp), "ramped by default (spike S4)");

                HoldBench bench = One<HoldBench>(scene);
                Assert.That(bench.ResponseCount, Is.EqualTo(2));
                Assert.That(bench.ResponseAt(0), Is.EqualTo(B.Response(Phase1Patch.BowedGlass)));
                Assert.That(bench.ResponseAt(1), Is.EqualTo(B.Response(Phase1Patch.Breath)));

                TouchSource source = One<TouchSource>(scene);
                Assert.That(source.ChannelName, Is.EqualTo(B.Touches));
                Assert.That(source.GetComponent<ContactPitch>().Pitch, Is.EqualTo(B.PadPitch));
                TouchActor actor = One<TouchActor>(scene);
                Assert.That(actor.GetComponent<ContactProfile>(), Is.Not.Null);
                Assert.That(One<GestureOverlay>(scene), Is.Not.Null);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheBenchHoldsFourGesturesEachLiftedFaster()
        {
            var plans = Enumerable.Range(0, 2 * HoldBench.KindCount).Select(i => HoldBench.PlanOf(i, 2)).ToList();
            Assert.That(plans.Take(HoldBench.KindCount).All(p => p.Response == 0), Is.True);
            Assert.That(plans.Skip(HoldBench.KindCount).All(p => p.Response == 1), Is.True);
            Assert.That(plans.Take(HoldBench.KindCount).Select(p => p.Kind), Is.EqualTo(new[] { HoldKind.Press, HoldKind.Slide, HoldKind.Twist, HoldKind.Together }));
            Assert.That(plans.Take(HoldBench.KindCount).Select(p => p.LiftSpeed), Is.Ordered.Ascending);

            GameObject made = new("bench");
            try
            {
                HoldBench bench = made.AddComponent<HoldBench>();
                bench.Configure(null, null, 0.5f * B.PadSize.y, 0.5f * B.BodySize.y, null, null, null);
                float contact = bench.PadTop + bench.BodyHalfHeight;
                foreach (HoldPlan plan in plans.Take(HoldBench.KindCount))
                {
                    Vector3 last = bench.LocalAt(plan, 0f).Position;
                    float deepest = 0f, slid = 0f, turned = 0f;
                    for (float t = 0.01f; t < bench.Period; t += 0.01f)
                    {
                        (Vector3 at, float angle) = bench.LocalAt(plan, t);
                        HoldPhase phase = HoldBench.PhaseAt(plan, t);
                        float depth = contact - at.y;
                        if (phase == HoldPhase.Holding)
                            Assert.That(depth, Is.GreaterThan(0.004f), $"{plan.Kind} at {t:0.00} s: in the pad while held");
                        else if (phase is HoldPhase.Waiting or HoldPhase.Returning)
                            Assert.That(depth, Is.LessThan(-0.005f), $"{plan.Kind} at {t:0.00} s ({phase}): clear of the pad");
                        Assert.That((at - last).magnitude / 0.01f, Is.LessThan(Mathf.Max(2.1f, plan.LiftSpeed + 0.1f)), $"{plan.Kind} at {t:0.00} s: no jump");
                        last = at;
                        deepest = Mathf.Max(deepest, depth);
                        slid = Mathf.Max(slid, at.x - HoldBench.PressX);
                        turned = Mathf.Max(turned, Mathf.Abs(angle));
                    }
                    Assert.That(deepest, Is.EqualTo(plan.Swells ? HoldBench.DeepDepth : HoldBench.HoldDepth).Within(0.001f), $"{plan.Kind}: depth");
                    Assert.That(slid, plan.Slides ? Is.EqualTo(HoldBench.SlideLength).Within(0.01f) : Is.EqualTo(0f).Within(1e-4f), $"{plan.Kind}: slide");
                    Assert.That(turned, plan.Twists ? Is.EqualTo(HoldBench.TwistDegrees).Within(0.5f) : Is.EqualTo(0f), $"{plan.Kind}: turn");
                }
            }
            finally
            {
                Object.DestroyImmediate(made);
            }
        }

        /// <summary>A held gesture as the test saw it: its plan, its values at the begin and at the end, and samples while held.</summary>
        private sealed class Held
        {
            public HoldPlan Plan;
            public int Strand;
            public float[] Begin;
            public float Lift = float.NaN;
            public StreamEndReason Reason;
            public bool Ended;
            public readonly List<Sample> Samples = new();
        }

        private struct Sample
        {
            public float U, Pressure, Motion, Twist, Damping, PositionX;
            public bool Voiced;
            public float Peak, Level, Pitch, TablePosition;
        }

        private sealed class Gatherer : IChannelListener
        {
            public readonly List<Held> Gestures = new();
            public HoldBench Bench;

            void IChannelListener.OnBegin(ControlChannel channel, int strand)
            {
                if (Bench.Manual) return;
                Gestures.Add(new Held { Plan = Bench.Current, Strand = strand, Begin = channel.Values(strand).Slice(0, GestureSchema.FieldCount).ToArray() });
            }

            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason)
            {
                Held held = Gestures.LastOrDefault(g => g.Strand == strand && !g.Ended);
                if (held == null) return;
                held.Ended = true;
                held.Reason = reason;
                held.Lift = channel.Values(strand)[(int)GestureField.Lift];
            }

            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
            void IChannelListener.OnStepped(ControlChannel channel) { }
        }

        private static float MeanOf(IEnumerable<Sample> samples, System.Func<Sample, float> value) =>
            samples.Select(value).DefaultIfEmpty(float.NaN).Average();

        [UnityTest]
        public IEnumerator ThePlayedSceneHoldsANoteThatFollowsPressureMovementAndTwist()
        {
            if (!File.Exists(ScenePath)) Assert.Ignore($"{ScenePath} is not built.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            HoldBench bench = Object.FindAnyObjectByType<HoldBench>();
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            GestureVoices voices = Object.FindAnyObjectByType<GestureVoices>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            NoteSynthState state = Object.FindAnyObjectByType<NoteSynthState>();
            TouchSource source = Object.FindAnyObjectByType<TouchSource>();
            Assert.That(hub.TryGetChannel(B.Gestures, out ControlChannel gestures), Is.True);
            Gatherer gatherer = new() { Bench = bench };
            gestures.AddListener(gatherer);

            float seconds = bench.LeadIn + bench.PassLength + HoldBench.KindCount * bench.Period + 0.5f;
            float start = Time.realtimeSinceStartup;
            bool captured = false;
            Directory.CreateDirectory(StrikeBenchTests.ResultFolder);
            string capture = $"{StrikeBenchTests.ResultFolder}/{B.HoldAndTwistScene}.png";
            while (Time.realtimeSinceStartup - start < seconds)
            {
                Held held = gatherer.Gestures.LastOrDefault();
                if (held != null && !held.Ended && bench.Phase == HoldPhase.Holding && held.Plan.Index == bench.Current.Index)
                {
                    var values = gestures.Values(held.Strand);
                    Sample sample = new()
                    {
                        U = HoldBench.HoldAmount(bench.GestureTime),
                        Pressure = values[(int)GestureField.Pressure],
                        Motion = values[(int)GestureField.Motion],
                        Twist = values[(int)GestureField.Twist],
                        Damping = values[(int)GestureField.Damping],
                        PositionX = values[(int)GestureField.PositionX],
                    };
                    int voice = voices.VoiceOf(held.Strand);
                    foreach (var v in state.Voices)
                    {
                        if (voice < 0 || v.voiceId != voice) continue;
                        sample.Voiced = true;
                        sample.Peak = v.outputPeak;
                        sample.Level = v.level;
                        sample.Pitch = v.soundingPitch;
                        sample.TablePosition = v.position;
                    }
                    held.Samples.Add(sample);
                }
                if (!captured && bench.Gestures == HoldBench.KindCount && bench.Phase == HoldPhase.Holding && bench.GestureTime > 1.6f)
                {
                    if (File.Exists(capture)) File.Delete(capture);
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(capture));
                    for (int f = 0; f < 30 && !File.Exists(capture); f++) yield return null;
                    captured = File.Exists(capture);
                }
                yield return null;
            }
            gestures.RemoveListener(gatherer);
            int begun = bench.Gestures;
            long notes = voices.NotesBegun, notPlayed = voices.NotesNotPlayed, forgotten = voices.VoicesForgotten;
            long touches = source.StreamsBegun;
            var problems = map.Problems.Concat(voices.Problems).ToList();
            var run = gatherer.Gestures.ToList();
            yield return new ExitPlayMode();

            StringBuilder report = new();
            report.AppendLine($"2 Hold And Twist, one pass on each patch: {begun} gestures begun by the bench, {touches} touches, {run.Count} gestures, " +
                              $"{notes} notes begun, {notPlayed} not played, {forgotten} voices forgotten");
            report.AppendLine("patch  kind      energy hard  bright | pressure    motion  twist         damping  posX          | lift  end      | peak low  peak high  pitch at twist -/+   table pos at twist -/+");
            foreach (Held g in run)
            {
                var s = g.Samples;
                float[] v = g.Begin;
                var late = s.Where(x => x.U > 0.9f && x.Voiced).ToList();
                var pressed = s.Where(x => x.Pressure > 0.85f && x.Voiced).ToList();
                var left = s.Where(x => x.Twist < -0.9f && x.Voiced).ToList();
                var right = s.Where(x => x.Twist > 0.9f && x.Voiced).ToList();
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0,-6} {1,-9} {2,6:0.00} {3,5:0.00} {4,6:0.00} | {5,4:0.00}-{6,4:0.00}  {7,6:0.00}  {8,5:0.00}..{9,5:0.00}  {10,7:0.00}  {11,5:0.00}..{12,5:0.00} | {13,4:0.00}  {14,-8} | {15,8:0.000}  {16,9:0.000}  {17,7:0.00} / {18,6:0.00}     {19,6:0.000} / {20,6:0.000}",
                    g.Plan.Response == 0 ? "glass" : "breath", g.Plan.Kind,
                    v[(int)GestureField.Energy], v[(int)GestureField.Hardness], v[(int)GestureField.Brightness],
                    s.Select(x => x.Pressure).DefaultIfEmpty().Min(), s.Select(x => x.Pressure).DefaultIfEmpty().Max(),
                    s.Select(x => x.Motion).DefaultIfEmpty().Max(),
                    s.Select(x => x.Twist).DefaultIfEmpty().Min(), s.Select(x => x.Twist).DefaultIfEmpty().Max(),
                    s.Select(x => x.Damping).DefaultIfEmpty().Max(),
                    s.Select(x => x.PositionX).DefaultIfEmpty().Min(), s.Select(x => x.PositionX).DefaultIfEmpty().Max(),
                    g.Lift, g.Ended ? g.Reason.ToString() : "-",
                    MeanOf(late, x => x.Peak), MeanOf(pressed, x => x.Peak),
                    MeanOf(left, x => x.Pitch), MeanOf(right, x => x.Pitch),
                    MeanOf(left, x => x.TablePosition), MeanOf(right, x => x.TablePosition)));
            }
            File.WriteAllText($"{StrikeBenchTests.ResultFolder}/{B.HoldAndTwistScene}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());

            Assert.That(problems, Is.Empty, string.Join("; ", problems));
            Assert.That(captured, Is.True, "the capture");
            Assert.That(begun, Is.GreaterThanOrEqualTo(2 * HoldBench.KindCount));
            Assert.That(run.Count, Is.EqualTo(2 * HoldBench.KindCount), "one gesture a hold");
            Assert.That(run.Select(g => g.Plan.Index), Is.EqualTo(Enumerable.Range(0, 2 * HoldBench.KindCount)), "in order");
            Assert.That(notPlayed, Is.Zero);
            Assert.That(notes, Is.GreaterThanOrEqualTo(run.Count), "every gesture a note");
            Assert.That(run.All(g => g.Ended && g.Reason == StreamEndReason.Released), Is.True, "each released as the puck lifts");
            Assert.That(run.All(g => Mathf.Approximately(g.Begin[(int)GestureField.Pitch], B.PadPitch)), Is.True, "the pad's pitch");
            Assert.That(run.All(g => g.Samples.Count > 100 && g.Samples.Count(x => x.Voiced) > 0.9f * g.Samples.Count), Is.True, "each held and voiced");

            for (int r = 0; r < 2; r++)
            {
                string patch = r == 0 ? "glass" : "breath";
                Held Of(HoldKind kind) => run.Single(g => g.Plan.Response == r && g.Plan.Kind == kind);
                Held press = Of(HoldKind.Press), slide = Of(HoldKind.Slide), twist = Of(HoldKind.Twist);

                Assert.That(press.Samples.Max(x => x.Pressure), Is.GreaterThan(0.9f), $"{patch}: pressed to the full depth");
                Assert.That(press.Samples.Where(x => x.U > 0.9f).Max(x => x.Pressure), Is.LessThan(0.35f), $"{patch}: and back");
                Assert.That(press.Samples.Max(x => x.Motion), Is.LessThan(0.1f), $"{patch}: a press does not slide");
                Assert.That(press.Samples.Max(x => Mathf.Abs(x.Twist)), Is.LessThan(0.05f), $"{patch}: nor turn");
                float low = MeanOf(press.Samples.Where(x => x.U > 0.9f && x.Voiced), x => x.Peak);
                float high = MeanOf(press.Samples.Where(x => x.Pressure > 0.85f && x.Voiced), x => x.Peak);
                Assert.That(high, Is.GreaterThan(1.3f * low), $"{patch}: louder pressed ({high:0.000} against {low:0.000})");

                Assert.That(slide.Samples.Max(x => x.Motion), Is.GreaterThan(0.35f), $"{patch}: a slide moves");
                Assert.That(slide.Samples.Max(x => Mathf.Abs(x.Twist)), Is.LessThan(0.05f), $"{patch}: and does not turn");
                Assert.That(slide.Samples.Max(x => x.PositionX) - slide.Samples.Min(x => x.PositionX), Is.GreaterThan(1f), $"{patch}: across the pad");

                Assert.That(twist.Samples.Max(x => x.Twist), Is.GreaterThan(0.9f), $"{patch}: turned one way");
                Assert.That(twist.Samples.Min(x => x.Twist), Is.LessThan(-0.9f), $"{patch}: and the other");
                Assert.That(twist.Samples.Max(x => x.Motion), Is.LessThan(0.1f), $"{patch}: a turn does not slide");

                var lifts = run.Where(g => g.Plan.Response == r).OrderBy(g => g.Plan.Kind).Select(g => g.Lift).ToList();
                Assert.That(lifts, Is.Ordered.Ascending, $"{patch}: lifted faster each time");
                Assert.That(lifts[^1], Is.GreaterThan(0.9f), $"{patch}: the last at 2 m/s");
            }

            // Twist bends the glass's pitch by a semitone each way.
            Held glassTwist = run.Single(g => g.Plan.Response == 0 && g.Plan.Kind == HoldKind.Twist);
            float bentDown = MeanOf(glassTwist.Samples.Where(x => x.Twist < -0.9f && x.Voiced), x => x.Pitch);
            float bentUp = MeanOf(glassTwist.Samples.Where(x => x.Twist > 0.9f && x.Voiced), x => x.Pitch);
            Assert.That(bentUp - bentDown, Is.GreaterThan(1.5f), $"glass: twist bends the pitch ({bentDown:0.00} to {bentUp:0.00})");
        }
    }
}
