using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Instrument;
using Sonosthesia.ProcGeo.Channels;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Sonosthesia.ProcGeo.PlayModeTests
{
    /// <summary>
    /// The measurements of Reactive Geometry Phase 9 M13 (plan §5.8) in <c>04_ProbePad</c>, live:
    /// the age of a touch when it is delivered, in frames and milliseconds, at 60 and 120 frames a
    /// second; and the delay from a strike to its note under both time rules, as Virtual
    /// Instrument measured its own (its spike S1): for each note, the engine frame it was sent for
    /// against the engine frame of its strike, and the spacing of the notes against the spacing of
    /// the strikes. A strike's engine frame is the engine's frame when its touch was delivered,
    /// less its age; its time on the hub's clock (the game clock) is the delivery's game time less
    /// its age. The audio device's own output latency is not in these numbers. Explicit: it needs
    /// an audio device and an unlocked machine. Report in
    /// <c>Temp/ReactiveGeometryScenes/touch_delay.txt</c>.
    /// </summary>
    [Explicit("A measurement: needs an audio device."), Category("ProcGeoPerformance")]
    public sealed class TouchDelayMeasurement
    {
        private const string ReportFile = "Temp/ReactiveGeometryScenes/touch_delay.txt";
        private const int Strikes = 52;

        private static string ScenePath =>
            $"{ReactiveGeometryDemoCatalogue.SceneRoot}/{TouchScenes.ProbePad}.unity";

        /// <summary>The synth's target, each note-on's frame and the engine's frame at that moment written down.</summary>
        private sealed class LoggingTarget : IVoiceTarget
        {
            private readonly SynthVoiceTarget _inner;
            public readonly List<(double time, long frame, long stream, long engine, int unityFrame, int voice)> NoteOns = new();

            public LoggingTarget(SynthVoiceTarget inner) => _inner = inner;
            public bool IsReady => _inner.IsReady;
            public void BeginStep(double previousStepTime, double stepTime) => _inner.BeginStep(previousStepTime, stepTime);

            public int NoteOn(double time, float pitch, float velocity, ReadOnlySpan<VoiceOffset> shape)
            {
                int voice = _inner.NoteOn(time, pitch, velocity, shape);
                NoteOns.Add((time, _inner.LastFrame, _inner.Synth.StreamFrame, _inner.Synth.EstimatedEngineFrame, Time.frameCount, voice));
                return voice;
            }

            public void Stream(int voice, int destination, float value) => _inner.Stream(voice, destination, value);
            public void NoteOff(double time, int voice, ReadOnlySpan<VoiceOffset> release) => _inner.NoteOff(time, voice, release);
            public bool TryTakeLost(out int voice) => _inner.TryTakeLost(out voice);
        }

        /// <summary>Each touch begun: its age, the snapshot's age in frames, and the engine's frame at its delivery.</summary>
        private sealed class DeliveryLog : IContactTouchListener
        {
            public NoteSynthGeneratorBase Synth;
            public ContactSurface Surface;
            public readonly List<(double gameTime, double age, int snapshotFrames, double frameSeconds, long engine)> Begins = new();

            public void TouchBegan(in ContactTouch touch) => Begins.Add((Time.timeAsDouble, touch.Age,
                Surface.TouchCounters.LastAgeFrames, Time.unscaledDeltaTime, Synth.EstimatedEngineFrame));

            public void TouchChanged(in ContactTouch touch) { }
            public void TouchEnded(in ContactTouch touch, ContactTouchEnd reason) { }
        }

        private static IEnumerable<TestCaseData> Cases()
        {
            yield return new TestCaseData(60, SurfaceTouchTiming.Aligned).SetName("ProbePadDelay_60_Aligned").Returns(null);
            yield return new TestCaseData(60, SurfaceTouchTiming.Soonest).SetName("ProbePadDelay_60_Soonest").Returns(null);
            yield return new TestCaseData(120, SurfaceTouchTiming.Aligned).SetName("ProbePadDelay_120_Aligned").Returns(null);
            yield return new TestCaseData(120, SurfaceTouchTiming.Soonest).SetName("ProbePadDelay_120_Soonest").Returns(null);
        }

        [UnityTest, TestCaseSource(nameof(Cases))]
        public IEnumerator TheAgeOfATouchAndTheDelayFromAStrikeToItsNote(int frameRate, SurfaceTouchTiming timing)
        {
#if UNITY_EDITOR
            Assume.That(SystemInfo.supportsComputeShaders);
            if (!File.Exists(ScenePath))
                Assert.Ignore($"{ScenePath} does not exist.");
            int vSync = QualitySettings.vSyncCount, target = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = frameRate;
            DeliveryLog deliveries = null;
            try
            {
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
                SurfaceTouchSource source = UnityEngine.Object.FindAnyObjectByType<SurfaceTouchSource>();
                VoicePlayer voices = UnityEngine.Object.FindAnyObjectByType<VoicePlayer>();
                ProbePadBeat beat = UnityEngine.Object.FindAnyObjectByType<ProbePadBeat>();
                Assert.That(source, Is.Not.Null, "the source");
                Assert.That(voices, Is.Not.Null, "the voices");
                Assert.That(beat, Is.Not.Null, "the beat");
                source.Timing = timing;
                NoteSynthGeneratorBase synth = (NoteSynthGeneratorBase)voices.Synth;
                LoggingTarget log = new(new SynthVoiceTarget(synth));
                voices.TargetOverride = log;
                deliveries = new DeliveryLog { Synth = synth, Surface = source.Surface };
                source.Surface.AddTouchListener(deliveries);

                double wait = Time.realtimeSinceStartupAsDouble;
                while (synth.StreamFrame < 0 && Time.realtimeSinceStartupAsDouble - wait < 3) yield return null;
                Assert.That(synth.StreamFrame, Is.GreaterThanOrEqualTo(0), "no audio instance");
                double start = Time.realtimeSinceStartupAsDouble;
                double limit = 60.0;
                while (deliveries.Begins.Count < Strikes && Time.realtimeSinceStartupAsDouble - start < limit)
                    yield return null;
                for (int i = 0; i < 10; i++) yield return null;
                source.Surface.RemoveTouchListener(deliveries);

                int sr = synth.SampleRate;
                var touches = deliveries.Begins.ToList();
                var notes = log.NoteOns.ToList();
                int n = Math.Min(touches.Count, notes.Count);
                StringBuilder report = new();
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss} 04_ProbePad at {1} fps, {2}: {3} touches, {4} notes, {5} Hz, path {6}, delay of Aligned {7} s; {8}, Unity {9}",
                    DateTime.Now, frameRate, timing, touches.Count, notes.Count, sr, synth.DirectActive ? "direct" : "queue",
                    source.Delay, SystemInfo.graphicsDeviceName, Application.unityVersion));
                report.AppendLine("touch  age ms  age frames  snapshot frames  strike→note ms  lead ms  unity frames  spacing error (samples)");
                var ages = new List<double>();
                var ageFrames = new List<double>();
                var snapshotFrames = new List<int>();
                var delays = new List<double>();
                var afterDelivery = new List<double>();
                var leads = new List<double>();
                var spacing = new List<long>();
                double firstStrike = 0;
                long firstNote = 0;
                for (int i = 0; i < n; i++)
                {
                    var t = touches[i];
                    var note = notes[i];
                    double strikeTime = t.gameTime - t.age;
                    double strikeEngine = t.engine - t.age * sr;
                    double delay = (note.frame - strikeEngine) * 1000.0 / sr;
                    double lead = (note.stream - note.engine) * 1000.0 / sr;
                    double frames = t.frameSeconds > 0 ? t.age / t.frameSeconds : 0;
                    // From the second note: the first is placed as the engine starts.
                    if (i == 1) { firstStrike = strikeTime; firstNote = note.frame; }
                    long space = i < 2 ? 0 : (note.frame - firstNote) - (long)Math.Round((strikeTime - firstStrike) * sr);
                    ages.Add(t.age * 1000.0);
                    ageFrames.Add(frames);
                    snapshotFrames.Add(t.snapshotFrames);
                    delays.Add(delay);
                    afterDelivery.Add((note.frame - t.engine) * 1000.0 / sr);
                    leads.Add(lead);
                    if (i > 1) spacing.Add(space);
                    report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0,5}  {1,6:0.0}  {2,10:0.0}  {3,15}  {4,14:0.0}  {5,7:0.0}  {6,12}  {7,10}",
                        i + 1, t.age * 1000.0, frames, t.snapshotFrames, delay, lead, note.unityFrame, space));
                }
                string Stats(List<double> v) => v.Count == 0 ? "none" : string.Format(CultureInfo.InvariantCulture,
                    "mean {0:0.0}, min {1:0.0}, max {2:0.0}, sd {3:0.0}", v.Average(), v.Min(), v.Max(),
                    Math.Sqrt(v.Average(d => (d - v.Average()) * (d - v.Average()))));
                report.AppendLine($"age at delivery ms: {Stats(ages)}; in frames: {Stats(ageFrames)}; snapshot frames: " +
                    $"{snapshotFrames.DefaultIfEmpty().Min()} to {snapshotFrames.DefaultIfEmpty().Max()}");
                report.AppendLine($"strike → note ms: {Stats(delays)}; spacing error: {spacing.DefaultIfEmpty().Min()} to " +
                    $"{spacing.DefaultIfEmpty().Max()} samples; of which after the delivery: {Stats(afterDelivery)}; the lead: {Stats(leads)}; late {source.Late}, notes not played {voices.VoicesNotPlayed}");
                Directory.CreateDirectory(Path.GetDirectoryName(ReportFile));
                File.AppendAllText(ReportFile, report + "\n");
                TestContext.WriteLine(report.ToString());

                Assert.That(touches.Count, Is.GreaterThanOrEqualTo(Strikes), "touches delivered");
                Assert.That(notes.Count, Is.EqualTo(touches.Count).Within(1), "a note for every touch");
                Assert.That(notes.All(x => x.voice > 0), Is.True, "every note was played");
            }
            finally
            {
                if (deliveries != null && deliveries.Surface != null) deliveries.Surface.RemoveTouchListener(deliveries);
                QualitySettings.vSyncCount = vSync;
                Application.targetFrameRate = target;
            }
#else
            Assert.Ignore("Editor only.");
            yield break;
#endif
        }
    }
}
