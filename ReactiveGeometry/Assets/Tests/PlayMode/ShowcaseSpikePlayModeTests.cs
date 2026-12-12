using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using Sonosthesia.ControlSignals.Showcase;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sonosthesia.ControlSignals.PlayModeTests
{
    /// <summary>
    /// Phase 10 spikes V1 and V3 (plan §10), run on the master scene. Explicit: their answers are
    /// in plan §16. Each writes what it found to <c>Temp/Phase10Spikes</c>.
    /// </summary>
    [Explicit("Phase 10 spikes: answers are recorded in the plan.")]
    public sealed class ShowcaseSpikePlayModeTests
    {
        private const string ResultFolder = "Temp/Phase10Spikes";

        [UnityTearDown]
        public IEnumerator TearDown() => ShowcasePlayModeTests.Clear();

        /// <summary>
        /// Spike V1: for each way of following, 60 s with three changes of view. Each frame: the
        /// difference between the view's time and the music's; the discontinuities the view's
        /// target reports after its first frame.
        /// </summary>
        [UnityTest]
        public IEnumerator V1_HowAViewFollowsTheMusic()
        {
            var report = new StringBuilder("Each view: 15 s, with one 120 ms frame 5 s in.\nmode\tview\tframes\tmax drift ms\tmean drift ms\tdiscontinuities (reasons)\n");
            foreach (ShowcaseFollow mode in new[] { ShowcaseFollow.Clock, ShowcaseFollow.Manual })
            {
                ShowcaseHost host = null;
                yield return ShowcasePlayModeTests.Open(h => host = h, h => h.Follow = mode);
                for (int change = 0; change < 4; change++)
                {
                    if (change > 0)
                    {
                        int changes = host.ChangeCount;
                        host.Next();
                        float wait = Time.realtimeSinceStartup + 30f;
                        while (host.ChangeCount == changes && Time.realtimeSinceStartup < wait)
                            yield return null;
                    }
                    ShowcaseView view = host.View;
                    Assert.That(view, Is.Not.Null);
                    double max = 0, sum = 0;
                    int frames = 0, discontinuities = 0, evaluations = view.Target.EvaluationCount;
                    var reasons = new StringBuilder();
                    bool first = true;
                    float start = Time.realtimeSinceStartup;
                    float end = start + 15f;
                    bool hitched = false;
                    while (Time.realtimeSinceStartup < end)
                    {
                        // One frame of 120 ms, as a garbage collection or a load elsewhere would make.
                        if (!hitched && Time.realtimeSinceStartup > start + 5f)
                        {
                            hitched = true;
                            System.Threading.Thread.Sleep(120);
                        }
                        yield return null;
                        double drift = ShowcasePlayModeTests.Drift(host, view);
                        max = Math.Max(max, drift);
                        sum += drift;
                        frames++;
                        if (view.Target.EvaluationCount == evaluations)
                            continue;
                        evaluations = view.Target.EvaluationCount;
                        if (!first && view.Target.LastHeader.IsDiscontinuous)
                        {
                            discontinuities++;
                            reasons.Append($"{view.Target.LastHeader.Discontinuity}@{view.Target.LastHeader.Time:0.00} ");
                        }
                        first = false;
                    }
                    string name = Path.GetFileNameWithoutExtension(host.Catalogue[host.Index].ScenePath);
                    report.AppendLine($"{mode}\t{name}\t{frames}\t{max * 1000:0.00}\t{sum / Math.Max(1, frames) * 1000:0.00}\t{discontinuities} {reasons}");
                }
            }
            Directory.CreateDirectory(ResultFolder);
            File.WriteAllText($"{ResultFolder}/V1.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        /// <summary>Screen position (Input System: origin bottom left) of a point of the panel.</summary>
        private static Vector2 ToScreen(VisualElement element, Vector2 panelPoint)
        {
            Rect panel = element.panel.visualTree.worldBound;
            return new Vector2(panelPoint.x * Screen.width / panel.width, Screen.height - panelPoint.y * Screen.height / panel.height);
        }

        private static IEnumerator Click(Mouse mouse, Vector2 position)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
            yield return null;
            yield return null;
        }

        /// <summary>
        /// Spike V3: the panel's dropdown, clicked with a mouse of the Input System (the project's only
        /// input handler), opens its menu, and a click on an entry changes the view. The right arrow
        /// key of a keyboard of the Input System changes it too.
        /// </summary>
        [UnityTest]
        public IEnumerator V3_TheDropdownWorksWithTheInputSystem()
        {
            ShowcaseHost host = null;
            yield return ShowcasePlayModeTests.Open(h => host = h);

            InputSettings settings = InputSystem.settings;
            InputSettings.BackgroundBehavior background = settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse mouse = InputSystem.AddDevice<Mouse>("ShowcaseSpikeMouse");
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("ShowcaseSpikeKeyboard");
            var report = new StringBuilder();
            try
            {
                VisualElement root = host.Document.rootVisualElement;
                var views = root.Q<DropdownField>(ShowcaseHost.ViewsName);
                Assert.That(views, Is.Not.Null);
                int downs = 0, moves = 0;
                root.panel.visualTree.RegisterCallback<PointerDownEvent>(_ => downs++, TrickleDown.TrickleDown);
                root.panel.visualTree.RegisterCallback<PointerMoveEvent>(_ => moves++, TrickleDown.TrickleDown);
                report.AppendLine($"focused {Application.isFocused}, run in background {Application.runInBackground}, " +
                                  $"devices {InputSystem.devices.Count}, mouse.current {Mouse.current?.name}");
                report.AppendLine($"screen {Screen.width}x{Screen.height}, panel {root.panel.visualTree.worldBound}, dropdown {views.worldBound}");
                yield return Click(mouse, ToScreen(views, views.worldBound.center));
                VisualElement menu = root.panel.visualTree.Q(className: "unity-base-dropdown");
                report.AppendLine($"menu open after a click: {menu != null}; mouse at {mouse.position.ReadValue()}, " +
                                  $"pointer down events {downs}, pointer move events {moves}");
                if (menu == null)
                {
                    // Is it the input or the dropdown? Open it as the keyboard's submit would.
                    views.Focus();
                    using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = views;
                        views.SendEvent(submit);
                    }
                    yield return null;
                    yield return null;
                    VisualElement submitted = root.panel.visualTree.Q(className: "unity-base-dropdown");
                    report.AppendLine($"menu open after a submit event sent to the panel: {submitted != null}");
                    if (submitted != null)
                        yield return ShowcasePlayModeTests.Capture($"{ResultFolder}/V3_open_by_submit.png");
                    // And the arrow key through the Input System, read by the host.
                    int before = host.ChangeCount, index = host.Index;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
                    yield return null;
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    float wait = Time.realtimeSinceStartup + 30f;
                    while (host.ChangeCount == before && Time.realtimeSinceStartup < wait)
                        yield return null;
                    report.AppendLine($"right arrow through the Input System: index {index} -> {host.Index}");
                }
                yield return ShowcasePlayModeTests.Capture($"{ResultFolder}/V3_open.png");
                Assert.That(menu, Is.Not.Null, "the dropdown's menu opened");

                int target = (host.Index + 2) % host.Catalogue.Count;
                var items = menu.Query(className: "unity-base-dropdown__item").ToList();
                report.AppendLine($"{items.Count} items");
                Assert.That(items.Count, Is.EqualTo(host.Catalogue.Count));
                int changes = host.ChangeCount;
                yield return Click(mouse, ToScreen(views, items[target].worldBound.center));
                float end = Time.realtimeSinceStartup + 30f;
                while (host.ChangeCount == changes && Time.realtimeSinceStartup < end)
                    yield return null;
                report.AppendLine($"after clicking item {target}: index {host.Index}, dropdown '{views.value}'");
                Assert.That(host.Index, Is.EqualTo(target), "clicking an entry changed the view");

                changes = host.ChangeCount;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.RightArrow));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                end = Time.realtimeSinceStartup + 30f;
                while (host.ChangeCount == changes && Time.realtimeSinceStartup < end)
                    yield return null;
                report.AppendLine($"after the right arrow: index {host.Index}, dropdown '{views.value}'");
                Assert.That(host.Index, Is.EqualTo((target + 1) % host.Catalogue.Count), "the right arrow key changed the view");
                yield return ShowcasePlayModeTests.Capture($"{ResultFolder}/V3_after.png");
            }
            finally
            {
                Directory.CreateDirectory(ResultFolder);
                File.WriteAllText($"{ResultFolder}/V3.txt", report.ToString());
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editor;
            }
        }
    }
}
