using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Visuals.Demos;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Sonosthesia.Visuals.PlayModeTests
{
    /// <summary>
    /// What the scenes cost and how many frames a reaction takes. They judge little and write what they find to the
    /// Console and to <c>Temp/VisualsScenes/measurements.txt</c>, so they run only when asked for.
    /// </summary>
    [NoAutoStaticsCleanup]
    [Explicit, Category("VisualsPerformance")]
    public sealed class VisualsMeasurements
    {
        private const string Folder = "Assets/Scenes/Visuals/Phase1";

        // The first track of each scene, at a passage with all of its drums.
        private static readonly (string scene, double time)[] Scenes = { ("01 Periodic Ribbons", 30), ("02 Flowing Ribbons", 62), ("03 Swarm", 62),
            ("04 Dissolving Lion", 32), ("05 Mushrooms", 32), ("06 Roses", 32), ("07 Darts", 62), ("08 Hologram", 66), ("09 Hex Tiles", 62),
            ("10 Ocean", 62), ("11 Flag", 62), ("12 Grass", 66), ("13 Shapes", 62), ("14 Flow", 32), ("15 Windows", 66) };
        private static IEnumerable<TestCaseData> SceneCases() => Scenes.Select(s => new TestCaseData(s.scene, s.time).SetName($"Cost({s.scene})").Returns(null));

        private readonly List<Object> _made = new();
        private float _volume;
        private bool _background;

        [SetUp]
        public void SetUp()
        {
            (_volume, _background) = (AudioListener.volume, Application.runInBackground);
            AudioListener.volume = 0f;
            Application.runInBackground = true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object made in _made) Object.Destroy(made);
            _made.Clear();
            (AudioListener.volume, Application.runInBackground) = (_volume, _background);
        }

        [UnityTest, TestCaseSource(nameof(SceneCases))]
        public IEnumerator Cost(string name, double time)
        {
            yield return Load($"{Folder}/{name}.unity");
            yield return null;
            var stage = Object.FindAnyObjectByType<VisualsStage>();
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.DefaultHDR);
            _made.Add(target);
            Camera.main.targetTexture = target;
            stage.ShowPanel = false;
            stage.Seek(time);
            yield return new WaitForSeconds(1.5f);
            // As fast as it goes: at a held rate the graphics card slows its clock and the times say little.
            int rate = Application.targetFrameRate;
            Application.targetFrameRate = -1;
            var with = new Times();
            yield return with.Take(1.5f);
            // The same scene without what it shows, and without the music and the touch that drive it.
            foreach (VisualEffect effect in Object.FindObjectsByType<VisualEffect>()) effect.gameObject.SetActive(false);
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>()) renderer.enabled = false;
            foreach (StageField field in Object.FindObjectsByType<StageField>()) field.enabled = false;
            stage.Music = false;
            stage.Touch = false;
            yield return new WaitForSeconds(0.3f);
            var without = new Times();
            yield return without.Take(1f);
            Application.targetFrameRate = rate;
            Camera.main.targetTexture = null;
            Write($"{name,-20} main {with.Main:F2} (empty {without.Main:F2})  render thread {with.Render:F2} ({without.Render:F2})  gpu {with.Gpu:F2}, p95 {with.GpuHigh:F2} ({without.Gpu:F2}) ms  " +
                $"scripts' LateUpdate {with.Late:F3} ({without.Late:F3}) ms  allocated {with.Allocated} ({without.Allocated}) B  frames {with.Frames}");
            Assert.That(with.Frames, Is.GreaterThan(30));
            Assert.That(with.Gpu, Is.LessThan(1000f / 60f), "The aim is 60 frames a second at 1920 x 1080.");
            Assert.That(with.Main, Is.LessThan(1000f / 60f));
        }

        /// <summary>Medians of the time of a frame, over a while.</summary>
        private sealed class Times
        {
            private readonly List<double> _main = new(), _render = new(), _gpu = new(), _late = new(), _allocated = new();

            public double Main => At(_main, 0.5f);
            public double Render => At(_render, 0.5f);
            public double Gpu => At(_gpu, 0.5f);
            public double GpuHigh => At(_gpu, 0.95f);
            public double Late => At(_late, 0.5f);
            public double Allocated => At(_allocated, 0.5f);
            public int Frames => _main.Count;

            public IEnumerator Take(float seconds)
            {
                using ProfilerRecorder late = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "LateBehaviourUpdate", 1);
                using ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                var one = new FrameTiming[1];
                for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until;)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return null;
                    if (FrameTimingManager.GetLatestTimings(1, one) == 0) continue;
                    _main.Add(one[0].cpuMainThreadFrameTime);
                    _render.Add(one[0].cpuRenderThreadFrameTime);
                    if (one[0].gpuFrameTime > 0) _gpu.Add(one[0].gpuFrameTime);
                    if (late.Valid) _late.Add(late.LastValue * 1e-6);
                    _allocated.Add(allocated.LastValue);
                }
            }

            private static double At(List<double> values, float share)
            {
                if (values.Count == 0) return double.NaN;
                values.Sort();
                return values[Mathf.Min(values.Count - 1, (int)(values.Count * share))];
            }
        }

        [UnityTest]
        public IEnumerator Delay_OfATouchOnTheTiles_AndOfALaunch()
        {
            yield return Load($"{Folder}/09 Hex Tiles.unity");
            yield return null;
            var stage = Object.FindAnyObjectByType<VisualsStage>();
            stage.Music = false;
            foreach (StageBalls balls in Object.FindObjectsByType<StageBalls>()) balls.enabled = false;
            yield return new WaitForSeconds(3f);
            ControlChannelHub hub = Object.FindAnyObjectByType<ControlChannelHub>();
            Assert.That(hub.TryGetChannel(hub.Declarations.Single().name, out ControlChannel channel), Is.True);
            ChannelWriter writer = channel.CreateWriter();
            yield return new WaitForEndOfFrame();
            float before = Brightest();
            yield return null;
            StreamId id = writer.Begin();
            writer.Set(id, channel.Schema.GetHandle("point", ChannelFieldType.Vector3), Vector3.zero);
            writer.Set(id, channel.Schema.GetHandle("impulse"), 10f);
            int touch = -1;
            for (int frame = 0; frame < 10 && touch < 0; frame++)
            {
                yield return new WaitForEndOfFrame();
                if (Brightest() > before + 0.1f) touch = frame;
                yield return null;
            }
            writer.End(id);
            Write($"A stream begun in a frame lights the tiles {touch} frames later.");

            yield return Load($"{Folder}/01 Periodic Ribbons.unity");
            yield return null;
            stage = Object.FindAnyObjectByType<VisualsStage>();
            stage.Music = false;
            stage.Touch = false;
            var controls = Object.FindAnyObjectByType<VisualControls>();
            var effect = controls.Effect;
            controls.enabled = false;
            effect.SetFloat("OwnSpawn", 0f);
            effect.Reinit();
            var events = effect.GetComponent<VisualEvents>();
            yield return new WaitForSeconds(0.5f);
            yield return new WaitForEndOfFrame();
            before = Brightest();
            yield return null;
            Assert.That(events.TryFind("Launch", out int launch), Is.True);
            events.Send(launch, new VisualPayload(new Vector3(0f, 1f, 0f), 1f) { Color = Color.white });
            int burst = -1;
            for (int frame = 0; frame < 30 && burst < 0; frame++)
            {
                yield return new WaitForEndOfFrame();
                if (Brightest() > before + 0.02f) burst = frame;
                yield return null;
            }
            Write($"An event sent in a frame shows its first ribbon {burst} frames later.");
            Assert.That(touch, Is.InRange(0, 1));
            Assert.That(burst, Is.InRange(0, 5));
        }

        [Test]
        public void Cost_OfAControl_AnEvent_AndAPoint()
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _made.Add(cube);
            var controls = cube.AddComponent<VisualControls>();
            controls.Configure(cube.GetComponent<Renderer>(), Enumerable.Range(0, 32).Select(i => new VisualControl($"c{i}", "_Smoothness", VisualControlMode.Absolute, 0f)).ToArray());
            var effect = new GameObject("Effect").AddComponent<VisualEffect>();
            _made.Add(effect.gameObject);
#if UNITY_EDITOR
            effect.visualEffectAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualEffectAsset>($"{Folder}/Samples/PeriodicRibbons/MultiStripsPeriodicBurst.vfx");
#endif
            var events = effect.gameObject.AddComponent<VisualEvents>();
            events.Configure(effect, true, new VisualEvent("Launch", 1f));
            var points = effect.gameObject.AddComponent<VisualPoints>();
            points.Configure(64, 1000f, new[] { effect }, new[] { cube.GetComponent<Renderer>() });
            for (int i = 0; i < 64; i++) points.Begin(Vector3.one * i, Vector3.up, 1f);
            const int rounds = 2000;
            double Of(Action action)
            {
                for (int i = 0; i < 50; i++) action();
                var watch = Stopwatch.StartNew();
                for (int i = 0; i < rounds; i++) action();
                return watch.Elapsed.TotalMilliseconds * 1000 / rounds;
            }
            float value = 0f;
            double write = Of(() =>
            {
                value += 0.0001f;
                for (int i = 0; i < 32; i++) controls.Write(i, value);
                controls.Step(0.001f);
            }) / 32;
            double send = Of(() => events.Send(0, new VisualPayload(Vector3.up, 1f)));
            effect.Reinit();
            double upload = Of(() => points.Step(0.0001f));
            Write($"A control written and applied {write:F2} us, an event sent {send:F2} us, a frame of 64 points {upload:F1} us ({upload / 64:F2} each).");
        }

        // ---- helpers --------------------------------------------------------------------------------

        private float Brightest()
        {
            var target = RenderTexture.GetTemporary(240, 135, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Camera camera = Camera.main;
            (RenderTexture before, RenderTexture active) = (camera.targetTexture, RenderTexture.active);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(240, 135, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 240, 135), 0, 0);
            camera.targetTexture = before;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            float brightest = picture.GetPixels().Max(p => p.maxColorComponent);
            Object.Destroy(picture);
            return brightest;
        }

        private static void Write(string line)
        {
            Debug.Log($"[Visuals] {line}");
            Directory.CreateDirectory("Temp/VisualsScenes");
            File.AppendAllText("Temp/VisualsScenes/measurements.txt", line + "\n");
        }

        private static IEnumerator Load(string path)
        {
#if UNITY_EDITOR
            if (!File.Exists(path)) Assert.Ignore($"{path} has not been generated: run Sonosthesia/Visuals/Phase 1/Create All.");
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Assert.Ignore("Needs the Editor to load the scene by path.");
            yield break;
#endif
        }
    }
}
