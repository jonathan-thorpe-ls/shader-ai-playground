using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Channels.Interaction;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using Sonosthesia.Instrument.Layout;
using Sonosthesia.Instrument.Layout.Editor;
using Sonosthesia.Instrument.Pitch;
using Sonosthesia.VirtualInstrument.Demos;
using Sonosthesia.VirtualInstrument.Demos.Editor;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using B = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase2Builder;
using P1 = Sonosthesia.VirtualInstrument.Demos.Editor.VirtualInstrumentPhase1Builder;

namespace Sonosthesia.VirtualInstrument.SceneTests
{
    /// <summary>
    /// The scenes of Phase 2 (plan M9, §5.13): what the builder made; each scene stepped on a
    /// manual clock with its scripted finger, every touch and every gesture carrying its
    /// element's pitch; each scene played, with a capture; the Scene view with the tool active,
    /// captured, and its cost with 128 labels (spike S4).
    /// </summary>
    public sealed class PitchedLayoutSceneTests
    {
        internal static string Folder => StrikeBenchTests.ResultFolder;

        internal static IEnumerable<T> All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true));

        internal static PitchedLayout Layout(Scene scene, string name) => All<PitchedLayout>(scene).Single(l => l.name == name);

        internal static Scene OpenSingle(string path)
        {
            if (!File.Exists(path)) Assert.Ignore($"{path} is not built: run Sonosthesia > Virtual Instrument > Phase 2 > Create All.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            return EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        // ------------------------------------------------------------------ as built

        [Test]
        public void TheKeyboardIsBuiltAsTheBuilderSays()
        {
            Scene scene = OpenSingle(B.ScenePath(B.KeyboardScene));
            Assert.That(scene.isDirty, Is.False, "opened clean");
            ControlChannelHub hub = All<ControlChannelHub>(scene).Single();
            var rows = hub.Declarations.ToDictionary(d => d.name);
            Assert.That(rows[B.Touches].schema, Is.EqualTo(ChannelSchemas.PitchedTouchName), "added by the layout");
            Assert.That(rows[B.Gestures].schema, Is.EqualTo(GestureSchema.Name));

            PitchedLayout keyboard = Layout(scene, B.KeyboardLayout);
            Assert.That(keyboard.NeedsRebuild, Is.False);
            keyboard.Solve();
            Assert.That(keyboard.Problems, Is.Empty);
            List<string> channelProblems = new();
            keyboard.CheckChannels(hub, channelProblems);
            Assert.That(channelProblems, Is.Empty);
            List<PitchedElement> keys = new();
            keyboard.GetElements(keys);
            Assert.That(keys.Count, Is.EqualTo(25));
            Assert.That(keys.Count(k => k.Ghost), Is.EqualTo(10));
            Assert.That(keys.Where(k => k.Ghost).All(k => !k.GetComponent<TouchSource>().enabled), Is.True);
            Assert.That(keys.Select(k => k.GetComponent<ContactPitch>().Pitch).OrderBy(p => p), Is.EqualTo(Enumerable.Range(60, 25).Select(n => (float)n)));

            GestureMap map = All<GestureMap>(scene).Single();
            Assert.That(map.Input, Is.EqualTo(B.Touches));
            Assert.That(AssetDatabase.GetAssetPath(map.Mapping), Is.EqualTo(P1.TouchMappingPath), "a touch mapping on a pitched touch channel");
            StrikeBenchTests.HasSounds(scene, Phase1Patch.BowedGlass, Phase1Patch.Breath);
            Assert.That(scene.isDirty, Is.False, "and still clean");
        }

        [Test]
        public void TheHarpIsBuiltAsTheBuilderSays()
        {
            Scene scene = OpenSingle(B.ScenePath(B.HarpScene));
            PitchedLayout shruti = Layout(scene, B.ShrutiHarp), equal = Layout(scene, B.EqualHarp);
            foreach (PitchedLayout harp in new[] { shruti, equal })
            {
                Assert.That(harp.NeedsRebuild, Is.False);
                harp.Solve();
                Assert.That(harp.Problems, Is.Empty, harp.name);
                List<PitchedElement> strings = new();
                harp.GetElements(strings);
                Assert.That(strings.Count, Is.EqualTo(B.HarpSteps));
                PitchedElement low = strings.OrderBy(s => s.Pitch).First(), octave = strings.Single(s => s.Step == 7);
                Assert.That(low.GetComponent<Collider>().bounds.size.y, Is.EqualTo(B.HarpLowestString).Within(1e-3f));
                Assert.That(octave.GetComponent<Collider>().bounds.size.y, Is.EqualTo(B.HarpLowestString * 0.5f).Within(1e-3f), "half as long an octave up");
            }
            Assert.That(shruti.PitchSet.Tuning.Size, Is.EqualTo(22));
            Assert.That(equal.PitchSet.Tuning.Size, Is.EqualTo(12));
            for (int step = 0; step < B.HarpSteps; step++)
                Assert.That(Mathf.Abs(shruti.ElementOf(step).Pitch - equal.ElementOf(step).Pitch), Is.LessThan(0.25f), $"step {step}");
            Assert.That(scene.isDirty, Is.False);
        }

        // ------------------------------------------------------------------ stepped

        internal sealed class Begins : IChannelListener
        {
            public readonly List<float> Pitches = new();
            public int Offset;
            void IChannelListener.OnBegin(ControlChannel channel, int strand) => Pitches.Add(channel.Values(strand)[Offset]);
            void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
            void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
            void IChannelListener.OnFree(ControlChannel channel, int strand) { }
            void IChannelListener.OnStepped(ControlChannel channel) { }
        }

        /// <summary>Steps a scene on a manual clock: the player, the touch volumes, the hub. The voices are switched off: no sound in Edit Mode.</summary>
        internal static (List<float> touches, List<float> gestures) Step(Scene scene, float seconds)
        {
            ControlChannelHub hub = All<ControlChannelHub>(scene).Single();
            hub.ClockMode = ChannelClockMode.Manual;
            foreach (VoicePlayer v in All<VoicePlayer>(scene)) v.enabled = false;
            LayoutPlayer player = All<LayoutPlayer>(scene).Single();
            TouchSource[] sources = All<TouchSource>(scene).ToArray();
            double time = 0.0;
            hub.ManualTime = time;
            hub.StepManual(time);
            Assert.That(hub.TryGetChannel(B.Touches, out ControlChannel touch), Is.True);
            Assert.That(hub.TryGetChannel(B.Gestures, out ControlChannel gestures), Is.True);
            Assert.That(touch.Schema.TryGetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float, out ChannelFieldHandle pitch), Is.True);
            Begins touchBegins = new() { Offset = pitch.Offset }, gestureBegins = new() { Offset = (int)GestureField.Pitch };
            touch.AddListener(touchBegins);
            gestures.AddListener(gestureBegins);
            const float dt = 0.02f;
            for (float t = 0f; t < seconds; t += dt)
            {
                time += dt;
                player.Step(dt);
                hub.ManualTime = time;
                foreach (TouchSource s in sources) s.Tick();
                hub.StepManual(time);
            }
            touch.RemoveListener(touchBegins);
            gestures.RemoveListener(gestureBegins);
            return (touchBegins.Pitches, gestureBegins.Pitches);
        }

        [Test]
        public void SteppedTheKeyboardPlaysTheMajorScaleUpAndDownEachTouchWithItsKeysPitch()
        {
            Scene scene = OpenSingle(B.ScenePath(B.KeyboardScene));
            float each = LayoutPlayer.Descend + B.KeyboardHold + LayoutPlayer.Rise + 0.08f;
            var (touches, gestures) = Step(scene, LayoutPlayer.LeadIn + 29 * each + 0.3f);
            float[] up = { 60, 62, 64, 65, 67, 69, 71, 72, 74, 76, 77, 79, 81, 83, 84 };
            float[] expected = up.Concat(up.Reverse().Skip(1)).ToArray();
            Assert.That(touches.Take(expected.Length), Is.EqualTo(expected), "one touch per press, at the key's pitch");
            Assert.That(gestures.Take(expected.Length), Is.EqualTo(expected), "and the gesture copies it");
        }

        [Test]
        public void SteppedTheHarpPlaysTheRagaOnTheShrutiThenOnTwelveSteps()
        {
            Scene scene = OpenSingle(B.ScenePath(B.HarpScene));
            PitchedLayout shruti = Layout(scene, B.ShrutiHarp), equal = Layout(scene, B.EqualHarp);
            var (touches, gestures) = Step(scene, 9f);
            float[] expected = Enumerable.Range(0, B.HarpSteps).Select(s => shruti.ElementOf(s).Pitch)
                .Concat(Enumerable.Range(0, B.HarpSteps).Select(s => equal.ElementOf(s).Pitch)).ToArray();
            Assert.That(touches.Take(expected.Length), Is.EqualTo(expected), "every string once, in rising pitch, the shruti first");
            Assert.That(gestures.Take(expected.Length), Is.EqualTo(expected));
        }

        /// <summary>A layout changed at each step, as a handle dragged while the scene plays: the run goes on through its objects where they are now, and begins again only for other objects (Phase 3 §5.1).</summary>
        [Test]
        public void TheRunFollowsALayoutThatMovesAndBeginsAgainForAnother([Values(B.KeyboardScene, B.HarpScene)] string scene)
        {
            Scene opened = OpenSingle(B.ScenePath(scene));
            LayoutPlayer player = All<LayoutPlayer>(opened).Single();
            PitchedLayout layout = Layout(opened, scene == B.KeyboardScene ? B.KeyboardLayout : B.ShrutiHarp);
            List<PitchedElement> reached = new();
            // OnEnable is not called in Edit Mode: the event is given by hand.
            System.Reflection.MethodInfo rebuilt = typeof(LayoutPlayer).GetMethod("OnRebuilt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            void Change(System.Action<LayoutDefinition> change)
            {
                layout.Change(change, LayoutEditorHooks.Factory);
                rebuilt.Invoke(player, new object[] { layout });
            }
            for (int i = 0; i < 400 && reached.Count < 8; i++)
            {
                Change(d =>
                {
                    d.line.bend += 0.05f;
                    d.keyboard.keySize.x += 0.00002f;
                });
                player.Step(0.02f);
                if (player.Current != null && (reached.Count == 0 || reached[^1] != player.Current)) reached.Add(player.Current);
            }
            Assert.That(reached.Count, Is.EqualTo(8), "it does not stay at its first note");
            Assert.That(reached.Select(e => e.Pitch), Is.Ordered, "each in turn");
            int runs = player.Runs;
            Change(d => d.pitches.stepCount -= 1);
            player.Step(0.02f);
            Assert.That(player.Runs, Is.EqualTo(runs + 1), "other objects: from the first again");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        // ------------------------------------------------------------------ played

        private static IEnumerator Play(string scene, float seconds, float captureAt, string fields, System.Action<string> report)
        {
            OpenSingle(B.ScenePath(scene));
            yield return new EnterPlayMode();
            Application.targetFrameRate = 60;
            VoicePlayer voices = Object.FindAnyObjectByType<VoicePlayer>();
            GestureMap map = Object.FindAnyObjectByType<GestureMap>();
            LayoutPlayer player = Object.FindAnyObjectByType<LayoutPlayer>();
            Directory.CreateDirectory(Folder);
            string capture = $"{Folder}/{scene}.png";
            bool captured = false;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                if (!captured && Time.realtimeSinceStartup - start > captureAt && player.Current != null)
                {
                    if (File.Exists(capture)) File.Delete(capture);
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(capture));
                    for (int f = 0; f < 30 && !File.Exists(capture); f++) yield return null;
                    captured = File.Exists(capture);
                }
                yield return null;
            }
            long notes = voices.VoicesBegun, notPlayed = voices.VoicesNotPlayed;
            int presses = player.Presses;
            var problems = map.Problems.Concat(Object.FindAnyObjectByType<SoundMap>().Problems).Concat(voices.Problems).ToList();
            yield return new ExitPlayMode();
            string text = $"{scene}, played {seconds:0} s: {presses} elements played by the script, {notes} notes begun, {notPlayed} not played; problems: {(problems.Count == 0 ? "none" : string.Join("; ", problems))}";
            File.WriteAllText($"{Folder}/{scene}.txt", text);
            report(text);
            Assert.That(problems, Is.Empty);
            Assert.That(captured, Is.True, "the capture");
            Assert.That(notPlayed, Is.Zero);
            Assert.That(notes, Is.GreaterThanOrEqualTo(presses - 1).And.GreaterThan(5), "a note for each element played");
        }

        [UnityTest]
        public IEnumerator TheKeyboardPlaysForTenSeconds() =>
            Play(B.KeyboardScene, 10f, 4f, null, TestContext.WriteLine);

        [UnityTest]
        public IEnumerator TheHarpPlaysForTenSeconds() =>
            Play(B.HarpScene, 10f, 2f, null, TestContext.WriteLine);

        // ------------------------------------------------------------------ the Scene view

        internal static IEnumerator Repaint(SceneView view, int times)
        {
            for (int i = 0; i < times; i++)
            {
                view.Repaint();
                yield return null;
            }
        }

        /// <summary>Makes the layout tool active once the Editor has taken the selection (it refuses it in the frame the selection is set).</summary>
        internal static IEnumerator ActivateTool()
        {
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                ActiveEditorTracker.sharedTracker.ForceRebuild();
                try
                {
                    ToolManager.SetActiveTool<PitchedLayoutTool>();
                    yield break;
                }
                catch (System.InvalidOperationException) when (i < 29)
                {
                }
            }
        }

        /// <summary>
        /// A capture of the Scene view (rule 11): its camera's image with what the Editor draws
        /// over it (labels, lines, handles), read from the view's target while it repaints. The
        /// floating overlays are not in it. The screen cannot be read for this: the Editor may be
        /// on a display other than the main one.
        /// </summary>
        internal static IEnumerator CaptureSceneView(SceneView view, PitchedLayout layout, string path)
        {
            Texture2D gui = null;
            void Grab(SceneView sv)
            {
                if (sv != view || Event.current.type != EventType.Repaint || gui != null) return;
                // The tool draws its handles after this point of the repaint: drawn here too, by the same code, to be in the capture.
                if (ToolManager.activeToolType == typeof(PitchedLayoutTool)) PitchedLayoutHandles.Draw(layout);
                RenderTexture target = RenderTexture.active;
                if (target == null) return;
                gui = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                gui.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                gui.Apply();
            }
            SceneView.duringSceneGui += Grab;
            for (int i = 0; i < 20 && gui == null; i++)
            {
                view.Repaint();
                yield return null;
            }
            SceneView.duringSceneGui -= Grab;
            Assert.That(gui, Is.Not.Null, "the Scene view repainted");
            int width = gui.width, height = gui.height;
            RenderTexture image = new(width, height, 24);
            Camera camera = view.camera;
            RenderTexture previousTarget = camera.targetTexture, previousActive = RenderTexture.active;
            camera.targetTexture = image;
            camera.Render();
            camera.targetTexture = previousTarget;
            RenderTexture.active = image;
            Texture2D scene = new(width, height, TextureFormat.RGB24, false);
            scene.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            scene.Apply();
            RenderTexture.active = previousActive;
            image.Release();
            Color[] under = scene.GetPixels(), over = gui.GetPixels();
            for (int i = 0; i < under.Length; i++)
            {
                Color o = over[i];
                // The Editor's layer is drawn on black; its brightness stands in where alpha is missing.
                float a = o.a < 1f ? o.a : Mathf.Clamp01(Mathf.Max(o.r, Mathf.Max(o.g, o.b)) * 3f);
                under[i] = Color.Lerp(under[i], new Color(o.r, o.g, o.b, 1f), a);
            }
            scene.SetPixels(under);
            scene.Apply();
            File.WriteAllBytes(path, scene.EncodeToPNG());
            Object.DestroyImmediate(scene);
            Object.DestroyImmediate(gui);
        }

        /// <summary>Frames an object at once, seen from the scene's own camera when it has one.</summary>
        internal static void FrameNow(SceneView view, GameObject chosen)
        {
            Bounds bounds = new(chosen.transform.position, Vector3.one * 0.05f);
            foreach (Renderer r in chosen.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            Camera own = Object.FindAnyObjectByType<Camera>();
            Quaternion direction = own != null ? own.transform.rotation : view.rotation;
            view.LookAt(bounds.center, direction, bounds.extents.magnitude * 1.3f, false, true);
        }

        /// <summary>The Scene view of each scene with its layout selected and the tool active, captured (rule 11).</summary>
        [UnityTest]
        public IEnumerator TheSceneViewWithTheToolIsCaptured()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Directory.CreateDirectory(Folder);
            foreach ((string scene, string layout, LayoutLabelMode mode) in new[]
                     {
                         (B.KeyboardScene, B.KeyboardLayout, LayoutLabelMode.NoteName),
                         (B.HarpScene, B.ShrutiHarp, LayoutLabelMode.Degree),
                     })
            {
                Scene opened = OpenSingle(B.ScenePath(scene));
                PitchedLayout chosen = Layout(opened, layout);
                PitchedLayoutSceneView.Mode = mode;
                Selection.activeGameObject = chosen.gameObject;
                yield return ActivateTool();
                view.Focus();
                FrameNow(view, chosen.gameObject);
                yield return Repaint(view, 10);
                yield return CaptureSceneView(view, chosen, $"{Folder}/{scene} - Scene view.png");
                Assert.That(opened.isDirty, Is.False, $"{scene}: selecting and the tool leave it clean");
            }
            Selection.activeObject = null;
            ToolManager.RestorePreviousPersistentTool();
            PitchedLayoutSceneView.Mode = LayoutLabelMode.Degree;
        }

        /// <summary>
        /// The handles of a selected layout beside Unity's Move tool, and those of one of its
        /// objects, in the four scenes, captured (Phase 3 M3, M4). Selecting leaves each clean,
        /// whether it was saved before Phase 3 or since.
        /// </summary>
        [UnityTest]
        public IEnumerator TheHandlesBesideUnitysMoveToolAreCaptured()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            Directory.CreateDirectory(Folder);
            foreach ((string scene, string layout) in new[]
                     {
                         (B.KeyboardScene, B.KeyboardLayout), (B.HarpScene, B.ShrutiHarp),
                         (B.KitAndBarsScene, B.KitLayout), (B.DomeAndGridScene, B.DomeLayout),
                     })
            {
                Scene opened = OpenSingle(B.ScenePath(scene));
                PitchedLayout chosen = Layout(opened, layout);
                Selection.activeGameObject = chosen.gameObject;
                Tools.current = Tool.Move;
                view.Focus();
                FrameNow(view, chosen.gameObject);
                yield return Repaint(view, 10);
                yield return CaptureSceneView(view, chosen, $"{Folder}/P3 {scene} - layout.png");
                PitchedElement element = chosen.ElementOf(chosen.Slots[chosen.Slots.Count / 3].Id);
                Selection.activeGameObject = element.gameObject;
                view.LookAt(element.transform.position, view.rotation, 0.25f, false, true);
                yield return Repaint(view, 10);
                yield return CaptureSceneView(view, chosen, $"{Folder}/P3 {scene} - element.png");
                Assert.That(opened.isDirty, Is.False, $"{scene}: selecting leaves it clean");
            }
            Selection.activeObject = null;
        }

        /// <summary>Spike S4: the time the Scene view spends drawing a layout of 128 elements with labels.</summary>
        [UnityTest]
        public IEnumerator S4_TheSceneViewDrawsALayoutOf128ElementsQuickly()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            if (SceneManager.GetActiveScene().isDirty) Assert.Ignore("The open scene has unsaved changes.");
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            StringBuilder report = new();
            report.AppendLine("S4: the Scene view drawing a layout of 128 elements (a dome), mean of 30 repaints");
            try
            {
                LayoutDefinition d = new() { arrangement = ArrangementKind.Dome };
                d.pitches.scale = "";
                d.pitches.stepCount = 128;
                d.pitches.firstStep = -60;
                d.templates[0].size = new Vector3(0.05f, 0.02f, 0.05f);
                GameObject root = new("Dome");
                PitchedLayout layout = root.AddComponent<PitchedLayout>();
                layout.Configure(d, AssetDatabase.LoadAssetAtPath<PitchLibrary>(PitchLibrary.DefaultPath));
                layout.Rebuild(LayoutEditorHooks.Factory);
                Selection.activeGameObject = root;
                yield return ActivateTool();
                view.Focus();
                FrameNow(view, root);
                yield return Repaint(view, 10);
                foreach (LayoutLabelMode mode in new[] { LayoutLabelMode.None, LayoutLabelMode.Degree, LayoutLabelMode.Frequency })
                {
                    PitchedLayoutSceneView.Mode = mode;
                    yield return Repaint(view, 3);
                    PitchedLayoutSceneView.ResetMeasure();
                    float start = Time.realtimeSinceStartup;
                    yield return Repaint(view, 30);
                    float wall = (Time.realtimeSinceStartup - start) * 1000f / 30f;
                    int draws = PitchedLayoutSceneView.Draws;
                    double each = draws > 0 ? PitchedLayoutSceneView.DrawMilliseconds / draws : double.NaN;
                    report.AppendLine($"labels {mode,-10}: {each:0.00} ms drawing the layout per repaint ({draws} repaints drawn), {wall:0.0} ms per Editor frame");
                }
                PitchedLayoutSceneView.Mode = LayoutLabelMode.Degree;
                yield return Repaint(view, 3);
                yield return CaptureSceneView(view, layout, $"{Folder}/S4 - Scene view.png");
                File.WriteAllText($"{Folder}/P2-S4.txt", report.ToString());
                TestContext.WriteLine(report.ToString());
            }
            finally
            {
                Selection.activeObject = null;
                ToolManager.RestorePreviousPersistentTool();
                PitchedLayoutSceneView.Mode = LayoutLabelMode.Degree;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
