using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Link.Channels.Editor
{
    /// <summary>The few shapes the Link window is made of, so that its look is in one place.</summary>
    internal static class LinkUi
    {
        public static readonly Color Warning = new(1f, 0.76f, 0.03f), Error = new(0.92f, 0.36f, 0.42f), Good = new(0.36f, 0.78f, 0.48f), Dim = new(0.55f, 0.55f, 0.55f), Accent = new(0.35f, 0.65f, 0.95f);

        public static VisualElement Row(string name = null)
        {
            VisualElement r = new() { name = name };
            r.style.flexDirection = FlexDirection.Row;
            r.style.alignItems = Align.Center;
            r.style.flexWrap = Wrap.Wrap;
            r.style.minHeight = 20;
            return r;
        }

        public static Label Text(string text, float width = 0f, Color? colour = null, string name = null, bool bold = false)
        {
            Label l = new(text) { name = name };
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            l.style.marginRight = 6;
            l.style.whiteSpace = width > 0f ? WhiteSpace.NoWrap : WhiteSpace.Normal;
            if (width > 0f)
            {
                l.style.width = width;
                l.style.overflow = Overflow.Hidden;
                l.style.textOverflow = TextOverflow.Ellipsis;
                l.tooltip = text;
            }
            else l.style.flexShrink = 1;
            if (colour is Color c) l.style.color = c;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            return l;
        }

        /// <summary>Words that select an object in the Hierarchy when clicked.</summary>
        public static Label Selects(string text, UnityEngine.Object what, float width = 0f, string name = null)
        {
            Label l = Text(text, width, null, name);
            if (what == null) return l;
            l.tooltip = $"{text}\nClick to select it";
            l.RegisterCallback<ClickEvent>(e =>
            {
                Select(what);
                e.StopPropagation();
            });
            l.RegisterCallback<MouseEnterEvent>(_ => l.style.color = Accent);
            l.RegisterCallback<MouseLeaveEvent>(_ => l.style.color = StyleKeyword.Null);
            return l;
        }

        public static void Select(UnityEngine.Object what)
        {
            if (what == null) return;
            UnityEditor.Selection.activeObject = what is Component c ? c.gameObject : what;
            UnityEditor.EditorGUIUtility.PingObject(what);
        }

        public static Button Button(string text, Action click, string name = null, string tooltip = null) =>
            new Button(click) { text = text, name = name, tooltip = tooltip }.Narrow();

        public static T Narrow<T>(this T e) where T : VisualElement
        {
            e.style.alignSelf = Align.Center;
            e.style.flexGrow = 0;
            return e;
        }

        /// <summary>A button on a line of its own.</summary>
        public static T Left<T>(this T e) where T : VisualElement
        {
            e.style.alignSelf = Align.FlexStart;
            return e;
        }

        public static T Indented<T>(this T e, float by = 18f) where T : VisualElement
        {
            e.style.marginLeft = by;
            return e;
        }

        public static string Number(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A part of the window under a heading, made again only when what it shows changed: a click, a foldout and a typed value survive the ten draws a second.</summary>
    internal sealed class LinkSection : Foldout
    {
        private string _key;

        public LinkSection(string sectionName, string title)
        {
            name = sectionName;
            text = title;
            value = true;
            viewDataKey = "sonosthesia-link-" + sectionName;
            style.marginTop = 4;
            style.borderTopWidth = 1;
            style.borderTopColor = new Color(0f, 0f, 0f, 0.3f);
            toggleElement.style.unityFontStyleAndWeight = FontStyle.Bold;
        }

        private VisualElement toggleElement => this.Q<Toggle>();

        /// <summary>Counts the times the section was made, for tests.</summary>
        public int Built { get; private set; }

        public void Show(string title, string key, Action<VisualElement> build)
        {
            if (text != title) text = title;
            if (key == _key) return;
            _key = key;
            Built++;
            contentContainer.Clear();
            build(contentContainer);
        }

        public void Forget() => _key = null;
    }
}
