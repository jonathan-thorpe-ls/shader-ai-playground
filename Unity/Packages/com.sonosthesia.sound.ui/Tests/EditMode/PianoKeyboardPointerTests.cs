// SPDX-License-Identifier: MIT

using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>
    /// The piano keyboard in a runtime panel driven by pointer events built from touches and sent
    /// to the panel root, which hit-tests them as real input is (phase 2 plan M4, the route M1
    /// found). Runs in Play Mode.
    /// </summary>
    public class PianoKeyboardPointerTests
    {
        [Test]
        public void LeavingThePanelReleasesEveryInstanceWhateverItsPointerId()
        {
            using var panel = new TestPanel();
            var keyboard = new PianoKeyboard();
            panel.Root.Add(keyboard);
            var released = new List<int>();
            keyboard.noteReleased += i => released.Add(i.pointerId);
            keyboard.Model.Press(3, new Vector2(20f, 100f), out _);
            keyboard.Model.Press(101, new Vector2(60f, 100f), out _); // beyond the panel's pointer range
            keyboard.RemoveFromHierarchy();
            Assert.That(released, Is.EqualTo(new[] { 3, 101 }));
            Assert.That(keyboard.Model.Instances, Is.Empty);
        }

        [UnityTest]
        public IEnumerator TouchesThroughThePanelStartMoveAndEndInstances()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();

            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = 1f;
            settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            var go = new GameObject("Keyboard panel");
            go.SetActive(false);
            var renderer = go.AddComponent<PanelRenderer>();
            renderer.panelSettings = settings;
            renderer.visualTreeAsset = ScriptableObject.CreateInstance<VisualTreeAsset>();
            VisualElement root = null;
            renderer.RegisterUIReloadCallback((_, r, _) => root = r);
            go.SetActive(true);

            int frame = Time.frameCount;
            while (root == null && Time.frameCount < frame + 120) yield return null;
            Assert.That(root, Is.Not.Null, "the panel renderer gave its root");

            root.AddToClassList("sound-ui");
            root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/com.sonosthesia.sound.ui/Runtime/Controls/SoundControls.uss"));
            var keyboard = new PianoKeyboard { lowestNote = 48, octaves = 2 };
            keyboard.style.width = 700f;
            keyboard.style.height = 160f;
            root.Add(keyboard);
            var log = new List<string>();
            keyboard.notePressed += i => log.Add($"press {i.pointerId} {i.note}");
            keyboard.noteMoved += i => log.Add($"move {i.pointerId} {i.note}");
            keyboard.noteReleased += i => log.Add($"release {i.pointerId} {i.note}");

            frame = Time.frameCount;
            // Before the first layout the rectangle is NaN, which compares false with anything.
            while (!(keyboard.Keys.contentRect.width >= 1f) && Time.frameCount < frame + 120) yield return null;
            Assert.That(keyboard.Keys.contentRect.width, Is.GreaterThan(1f), "the keyboard was laid out");

            PianoKeyboardModel model = keyboard.Model;
            VisualElement panelRoot = keyboard.panel.visualTree;
            Vector2 Panel(Vector2 local) => keyboard.Keys.LocalToWorld(local);
            void Send<T>(int finger, Vector2 local, TouchPhase phase) where T : PointerEventBase<T>, new()
            {
                using T e = TestPanel.Touch<T>(finger, Panel(local), phase, null);
                panelRoot.SendEvent(e);
            }

            Rect c4 = model.KeyRect(60), cSharp = model.KeyRect(61);
            var onC = new Vector2(c4.center.x, c4.yMax - 5f);
            Send<PointerDownEvent>(0, onC, TouchPhase.Began);
            Send<PointerDownEvent>(1, onC + new Vector2(3f, 0f), TouchPhase.Began);
            Send<PointerDownEvent>(2, cSharp.center, TouchPhase.Began);
            yield return null;
            int held = model.Instances.Count;
            float velocity = model.Find(PointerId.touchPointerIdBase).velocity;

            // Finger 0 slides far off the keyboard (captured), finger 1 lifts, finger 2 is cancelled.
            Send<PointerMoveEvent>(0, onC + new Vector2(0f, 400f), TouchPhase.Moved);
            Send<PointerMoveEvent>(0, onC + new Vector2(-900f, 0f), TouchPhase.Moved);
            int stillHeld = model.Instances.Count;
            Send<PointerUpEvent>(1, onC, TouchPhase.Ended);
            Send<PointerCancelEvent>(2, cSharp.center, TouchPhase.Canceled);
            Send<PointerUpEvent>(0, onC + new Vector2(-900f, 0f), TouchPhase.Ended);
            yield return null;
            int left = model.Instances.Count;

            Object.Destroy(go);
            Object.Destroy(settings);
            yield return new ExitPlayMode();

            Assert.That(held, Is.EqualTo(3));
            Assert.That(velocity, Is.GreaterThan(0.9f), "pressed near the bottom of the key");
            Assert.That(stillHeld, Is.EqualTo(3), "a pointer dragged off the keyboard keeps its instance");
            Assert.That(left, Is.Zero);
            Assert.That(log, Is.EqualTo(new[]
            {
                "press 1 60", "press 2 60", "press 3 61",
                "move 1 60", "move 1 60",
                "release 2 60", "release 3 61", "release 1 60",
            }));
        }
    }
}
