using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Sonosthesia.Instrument.Layout.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout.Tests
{
    /// <summary>
    /// The spikes of Phase 3 (its plan §5.9) that are measured: S1, a drag that moves every object
    /// with undo recorded, over real Editor frames; S2, the inset that shows no flicker; S3, a
    /// handle drawn beside Unity's Move tool. Explicit; reports in <c>Temp/VirtualInstrument</c>.
    /// </summary>
    [Explicit]
    [Category("InstrumentSpike")]
    public sealed class ShapingSpikes
    {
        private const string Folder = "Temp/VirtualInstrument";

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        [TearDown]
        public void TearDown()
        {
            Selection.activeObject = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        private static void Write(string name, StringBuilder report)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText($"{Folder}/{name}.txt", report.ToString());
            TestContext.WriteLine(report.ToString());
        }

        /// <summary>The step itself, and the whole frame with the Scene view and the Inspector drawn, as a drag pays it.</summary>
        [UnityTest]
        public IEnumerator S1_ADragThatMovesEveryObject()
        {
            StringBuilder report = new();
            report.AppendLine("S1: a drag of a line's end, a step a frame, undo recorded (median and worst of 40 steps)");
            SceneView view = SceneView.lastActiveSceneView;
            using HandlesInView handles = view != null ? new HandlesInView(view) : null;
            foreach (int count in new[] { 32, 128 })
            {
                LayoutDefinition d = ArrangementTests.Definition(ArrangementKind.Line, "", -60, count);
                GameObject root = new("Layout");
                PitchedLayout layout = root.AddComponent<PitchedLayout>();
                layout.Configure(d, ArrangementTests.Library);
                layout.Rebuild(LayoutEditorHooks.Factory);
                Selection.activeGameObject = root;
                for (int i = 0; i < 10; i++) yield return null;
                List<double> steps = new(), frames = new();
                Undo.IncrementCurrentGroup();
                Stopwatch frame = Stopwatch.StartNew();
                for (int i = 0; i < 45; i++)
                {
                    float x = 0.5f + 0.01f * i;
                    Stopwatch step = Stopwatch.StartNew();
                    LayoutEditorHooks.Change(layout, "Drag", q => q.line.end = new Vector3(x, 0f, 0f), newGroup: false);
                    step.Stop();
                    if (view != null) view.Repaint();
                    yield return null;
                    if (i >= 5)
                    {
                        steps.Add(step.Elapsed.TotalMilliseconds);
                        frames.Add(frame.Elapsed.TotalMilliseconds);
                    }
                    frame.Restart();
                }
                steps.Sort();
                frames.Sort();
                report.AppendLine($"{count,4} objects: step {steps[20]:0.0} ms, worst {steps[^1]:0.0}; whole frame {frames[20]:0.0} ms, worst {frames[^1]:0.0}");
                Undo.PerformUndo();
                Assert.That(layout.Definition.line.end.x, Is.EqualTo(0.5f).Within(1e-5f), "one undo step");
                Object.DestroyImmediate(root);
            }
            Write("P3-S1", report);
        }

        /// <summary>
        /// Two boxes that overlap, offset along their flat surface as the owner's case, one inset:
        /// a pixel of the upper one drawn in the other's colour is a pixel that would flicker.
        /// </summary>
        [Test]
        public void S2_TheInsetThatShowsNoFlicker()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Material red = new(unlit), blue = new(unlit);
            red.SetColor("_BaseColor", Color.red);
            blue.SetColor("_BaseColor", Color.blue);
            Vector3 size = new(0.05f, 0.025f, 0.32f);
            GameObject whole = GameObject.CreatePrimitive(PrimitiveType.Cube), inset = GameObject.CreatePrimitive(PrimitiveType.Cube);
            whole.GetComponent<Renderer>().sharedMaterial = red;
            inset.GetComponent<Renderer>().sharedMaterial = blue;
            whole.transform.localScale = size;
            inset.transform.position = new Vector3(0.02f, 0f, 0f);
            GameObject eye = new("Eye");
            Camera camera = eye.AddComponent<Camera>();
            camera.backgroundColor = Color.black;
            camera.clearFlags = CameraClearFlags.SolidColor;
            RenderTexture image = new(960, 540, 32);
            Texture2D read = new(960, 540, TextureFormat.RGB24, false);
            camera.targetTexture = image;
            Color32[] Shot()
            {
                camera.Render();
                RenderTexture.active = image;
                read.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                RenderTexture.active = null;
                return read.GetPixels32();
            }
            StringBuilder report = new();
            report.AppendLine("S2: pixels of the whole box drawn in the inset box's colour, in 16 views from its own side, 3 to 80 degrees up");
            report.AppendLine("inset mm   near m  " + string.Join("", new[] { 0.3f, 1f, 2f, 5f }.Select(x => $"{x + " m",12}")));
            Dictionary<float, int> worst = new();
            foreach (float mm in new[] { 0f, 0.01f, 0.05f, 0.1f, 0.25f })
            foreach (float near in new[] { 0.003f, 0.02f, 0.3f })
            {
                camera.nearClipPlane = near;
                camera.farClipPlane = 1000f;
                inset.transform.localScale = size - Vector3.one * (2f * mm * 0.001f);
                report.Append($"{mm,8:0.00} {near,8:0.000}  ");
                foreach (float distance in new[] { 0.3f, 1f, 2f, 5f })
                {
                    if (distance <= near + 0.2f)
                    {
                        report.Append($"{"-",12}");
                        continue;
                    }
                    camera.fieldOfView = Mathf.Min(60f, 2f * Mathf.Atan(0.2f / distance) * Mathf.Rad2Deg);
                    int bad = 0, seen = 0;
                    for (int v = 0; v < 16; v++)
                    {
                        float up = Mathf.Lerp(3f, 80f, v / 15f) * Mathf.Deg2Rad, round = Mathf.Lerp(-70f, 70f, v * 7 % 16 / 15f) * Mathf.Deg2Rad;
                        Vector3 from = new(-Mathf.Cos(up) * Mathf.Cos(round), Mathf.Sin(up), Mathf.Cos(up) * Mathf.Sin(round));
                        eye.transform.position = from * distance;
                        eye.transform.LookAt(Vector3.zero);
                        inset.SetActive(false);
                        Color32[] alone = (Color32[])Shot().Clone();
                        inset.SetActive(true);
                        Color32[] both = Shot();
                        for (int i = 0; i < alone.Length; i++)
                        {
                            if (alone[i].r < 128) continue;
                            seen++;
                            if (both[i].b > 128) bad++;
                        }
                    }
                    Assert.That(seen, Is.GreaterThan(1000), "the box is in view");
                    worst[mm] = Mathf.Max(worst.GetValueOrDefault(mm), bad);
                    report.Append($"{bad,12}");
                }
                report.AppendLine();
            }
            camera.targetTexture = null;
            image.Release();
            foreach (Object made in new Object[] { image, read, red, blue }) Object.DestroyImmediate(made);
            Write("P3-S2", report);
            Assert.That(worst[0f], Is.GreaterThan(0), "without an inset the two fight, or the spike shows nothing");
            Assert.That(worst[0.25f], Is.Zero);
        }

        /// <summary>A dot drawn for a selected object while Unity's Move tool is active: a press on the dot is the dot's, a press on the gizmo is the gizmo's.</summary>
        [UnityTest]
        public IEnumerator S3_AHandleBesideUnitysMoveTool()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) Assert.Ignore("No Scene view is open.");
            GameObject chosen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chosen.transform.localScale = Vector3.one * 0.05f;
            Selection.activeGameObject = chosen;
            Tool before = Tools.current;
            Tools.current = Tool.Move;
            using HandlesInView handles = new(view);
            view.LookAt(Vector3.zero, Quaternion.Euler(50f, 0f, 0f), 1f, false, true);
            Vector3 dot = new(0.6f, 0f, 0f);
            Vector2 dotAt = default, armAt = default;
            void Draw(SceneView v)
            {
                if (v != view) return;
                float size = HandleUtility.GetHandleSize(dot) * 0.06f;
                dot = Handles.Slider2D(dot, Vector3.up, Vector3.right, Vector3.forward, size, Handles.DotHandleCap, 0f);
                if (Event.current.type != EventType.Repaint) return;
                dotAt = HandleUtility.WorldToGUIPoint(dot);
                Vector3 at = chosen.transform.position;
                armAt = HandleUtility.WorldToGUIPoint(at + Vector3.right * HandleUtility.GetHandleSize(at) * 0.8f);
            }
            SceneView.duringSceneGui += Draw;
            StringBuilder report = new();
            try
            {
                for (int i = 0; i < 15; i++) { view.Repaint(); yield return null; }
                Vector3 dotBefore = dot, objectBefore = chosen.transform.position;
                SceneViewMouse.Drag(view, dotAt, new Vector2(60f, 20f));
                report.AppendLine($"S3: a drag on the dot moved the dot by {(dot - dotBefore).magnitude:0.000} m and the object by {(chosen.transform.position - objectBefore).magnitude:0.000} m");
                Assert.That((dot - dotBefore).magnitude, Is.GreaterThan(0.02f), "the dot follows");
                Assert.That(chosen.transform.position, Is.EqualTo(objectBefore), "the gizmo does not");
                dotBefore = dot;
                for (int i = 0; i < 5; i++) { view.Repaint(); yield return null; }
                SceneViewMouse.Drag(view, armAt, new Vector2(60f, 0f));
                report.AppendLine($"S3: a drag on the gizmo's arm moved the dot by {(dot - dotBefore).magnitude:0.000} m and the object by {(chosen.transform.position - objectBefore).magnitude:0.000} m");
                Assert.That(chosen.transform.position.x, Is.GreaterThan(objectBefore.x + 0.02f), "the gizmo follows");
                Assert.That(dot, Is.EqualTo(dotBefore), "the dot does not");
            }
            finally
            {
                SceneView.duringSceneGui -= Draw;
                Tools.current = before;
                Write("P3-S3", report);
            }
        }
    }

    /// <summary>
    /// The Scene view as a test of handles needs it, and as it was found once disposed: gizmos on,
    /// since Unity draws no handles without them, and no panels over it, which would take the
    /// presses on what is under them.
    /// </summary>
    internal sealed class HandlesInView : System.IDisposable
    {
        private readonly SceneView _view;
        private readonly bool _gizmos, _panels, _flat;

        public HandlesInView(SceneView view)
        {
            _view = view;
            (_gizmos, _panels, _flat) = (view.drawGizmos, view.overlayCanvas.overlaysEnabled, view.in2DMode);
            view.drawGizmos = true;
            view.overlayCanvas.overlaysEnabled = false;
            view.in2DMode = false;
        }

        public void Dispose()
        {
            if (_view == null) return;
            _view.drawGizmos = _gizmos;
            _view.overlayCanvas.overlaysEnabled = _panels;
            _view.in2DMode = _flat;
        }
    }

    /// <summary>A mouse in the Scene view: events sent to it as the window would get them.</summary>
    internal static class SceneViewMouse
    {
        /// <summary>
        /// Presses at a place of the view's GUI, moves by an offset in steps, and releases, within
        /// one Editor frame: the Editor lets go of the hot control between frames when no real
        /// button is held.
        /// </summary>
        public static void Drag(SceneView view, Vector2 from, Vector2 by, int steps = 6, System.Action<int> afterStep = null)
        {
            // The view's GUI begins under its tab and toolbar; an event sent to the window is in the window's own space.
            Vector2 at = from + view.cameraViewport.position + view.rootVisualElement.worldBound.position;
            Send(view, EventType.MouseMove, at, Vector2.zero);
            Send(view, EventType.MouseDown, at, Vector2.zero);
            for (int i = 1; i <= steps; i++)
            {
                Send(view, EventType.MouseDrag, at + by * (i / (float)steps), by / steps);
                afterStep?.Invoke(i);
            }
            Send(view, EventType.MouseUp, at + by, Vector2.zero);
        }

        public static void Send(SceneView view, EventType type, Vector2 at, Vector2 delta)
        {
            view.SendEvent(new Event { type = type, mousePosition = at, delta = delta, button = 0, clickCount = 1 });
        }
    }
}
