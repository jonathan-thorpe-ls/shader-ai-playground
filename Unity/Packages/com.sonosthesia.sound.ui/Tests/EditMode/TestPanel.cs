// SPDX-License-Identifier: MIT

using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Tests
{
    /// <summary>An Editor window that gives elements under test a real panel (events, pointer capture).</summary>
    public sealed class TestPanelWindow : EditorWindow
    {
    }

    /// <summary>Opens a <see cref="TestPanelWindow"/>; disposing closes it.</summary>
    public sealed class TestPanel : IDisposable
    {
        public readonly TestPanelWindow window;

        public TestPanel(float width = 900f, float height = 500f)
        {
            window = ScriptableObject.CreateInstance<TestPanelWindow>();
            window.position = new Rect(80f, 80f, width, height);
            window.Show();
            Root.AddToClassList("sound-ui");
            Root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(
                "Packages/com.sonosthesia.sound.ui/Runtime/Controls/SoundControls.uss"));
        }

        public VisualElement Root => window.rootVisualElement;

        public void Dispose()
        {
            if (window != null) window.Close();
        }

        /// <summary>A pointer event of a touch with this finger at a panel position, targeted at an element.</summary>
        public static T Touch<T>(int finger, Vector2 panelPosition, TouchPhase phase, VisualElement target)
            where T : PointerEventBase<T>, new()
        {
            var touch = new UnityEngine.Touch
            {
                fingerId = finger, position = panelPosition, phase = phase, pressure = 1f, maximumPossiblePressure = 1f,
                type = TouchType.Direct, tapCount = 1,
            };
            T e = PointerEventBase<T>.GetPooled(touch, EventModifiers.None);
            e.target = target;
            return e;
        }

        /// <summary>Sends a pointer event of a touch to an element and disposes it.</summary>
        public static void SendTouch<T>(VisualElement target, int finger, Vector2 panelPosition, TouchPhase phase)
            where T : PointerEventBase<T>, new()
        {
            using T e = Touch<T>(finger, panelPosition, phase, target);
            target.SendEvent(e);
        }
    }
}
