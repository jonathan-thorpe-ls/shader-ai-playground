// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 5 plan §5.11, M13): the layout checks of phases 2 and 3
// (nothing outside the panel or its page, nothing overlapping, every target 9 mm on a phone) as code.

using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Sound.UI;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>
    /// Checks a laid-out panel: every visible control lies inside the panel, or across the width
    /// of the scroll view that holds it; no two controls overlap; on a phone every target is at
    /// least <see cref="PhoneTargetUnits"/> panel units (9 mm at 96 units an inch) in its smaller
    /// dimension (a knob by its dial). A control scrolled out of its view is not checked. Returns
    /// one line per problem, with the controls' names and rectangles.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class PanelLayoutChecks
    {
        /// <summary>9 mm in the compact layout's panel units (1/96 inch), less a rounding margin.</summary>
        public const float PhoneTargetUnits = 33.5f;

        /// <summary>The sizes the layout checks run at: two desktops (DPI 0) and three phones (M13; shared since M16).</summary>
        public static readonly (int width, int height, float dpi)[] Sizes =
        {
            (1920, 1080, 0f), (1280, 720, 0f), (2400, 1080, 405f), (2340, 1080, 396f), (1600, 720, 270f),
        };
        const float Tolerance = 0.5f;

        static bool IsControl(VisualElement e) =>
            e is Knob || e is Button || e is DropdownField || e is Toggle || e is Slider || e is WavetableView ||
            e is BreakpointEditor || e is StepEditor || e is PianoKeyboard || e is Wheel || e is Scope || e is Meter ||
            e is VoiceLamps || e is TextField;

        static bool IsTarget(VisualElement e) =>
            e is Knob || e is Button || e is DropdownField || e is Toggle || e is Slider || e is WavetableView ||
            e is BreakpointEditor || e is StepEditor || e is Wheel || e is TextField;

        static bool Shown(VisualElement e)
        {
            // A scroll view's own bar is not one of the panel's controls.
            for (VisualElement v = e; v != null; v = v.hierarchy.parent)
                if (v is Scroller) return false;
            for (VisualElement v = e; v != null; v = v.hierarchy.parent)
                if (v.resolvedStyle.display == DisplayStyle.None || v.resolvedStyle.visibility == Visibility.Hidden) return false;
            return e.worldBound.width > 0f && e.worldBound.height > 0f;
        }

        static ScrollView ScrollOf(VisualElement e)
        {
            for (VisualElement v = e.hierarchy.parent; v != null; v = v.hierarchy.parent)
                if (v is ScrollView s) return s;
            return null;
        }

        static string Describe(VisualElement e)
        {
            Rect r = e.worldBound;
            string name = string.IsNullOrEmpty(e.name) ? e.GetType().Name : e.name;
            if (e is Button b && !string.IsNullOrEmpty(b.text)) name += " \"" + b.text + "\"";
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1:F1}, {2:F1}, {3:F1} x {4:F1})", name, r.x, r.y, r.width, r.height);
        }

        static bool Contains(Rect outer, Rect inner) =>
            inner.xMin >= outer.xMin - Tolerance && inner.xMax <= outer.xMax + Tolerance &&
            inner.yMin >= outer.yMin - Tolerance && inner.yMax <= outer.yMax + Tolerance;

        public static List<string> Problems(VisualElement root, bool phone)
        {
            var problems = new List<string>();
            Rect panel = root.worldBound;
            var shown = new List<VisualElement>();
            root.Query<VisualElement>().ForEach(e =>
            {
                if (e == root || !IsControl(e) || !Shown(e)) return;
                // A control inside another (a knob's parts, a group's buttons) is checked for size, not overlap.
                ScrollView scroll = ScrollOf(e);
                Rect r = e.worldBound;
                if (scroll != null)
                {
                    Rect view = scroll.contentViewport.worldBound;
                    if (!r.Overlaps(view)) return; // scrolled out of view
                    if (r.xMin < view.xMin - Tolerance || r.xMax > view.xMax + Tolerance)
                        problems.Add("wider than its page: " + Describe(e));
                }
                else if (!Contains(panel, r)) problems.Add("outside the panel: " + Describe(e));
                shown.Add(e);
            });
            for (int i = 0; i < shown.Count; i++)
            {
                VisualElement a = shown[i];
                for (int j = i + 1; j < shown.Count; j++)
                {
                    VisualElement b = shown[j];
                    if (a.Contains(b) || b.Contains(a)) continue;
                    if (ScrollOf(a) != ScrollOf(b)) continue; // one scrolls under the other's band
                    Rect ra = a.worldBound, rb = b.worldBound;
                    float w = Mathf.Min(ra.xMax, rb.xMax) - Mathf.Max(ra.xMin, rb.xMin);
                    float h = Mathf.Min(ra.yMax, rb.yMax) - Mathf.Max(ra.yMin, rb.yMin);
                    if (w > Tolerance && h > Tolerance) problems.Add("overlap: " + Describe(a) + " and " + Describe(b));
                }
            }
            if (phone)
            {
                foreach (VisualElement e in shown)
                {
                    if (!IsTarget(e)) continue;
                    VisualElement measured = e is Knob ? e.Q(className: "sound-knob__dial") ?? e : e;
                    if (e is DropdownField d) measured = d.Q(className: "unity-base-popup-field__input") ?? e;
                    if (e is Toggle t) measured = t.Q(className: "unity-toggle__input") ?? e;
                    Rect r = measured.worldBound;
                    float size = e is Slider || e is Toggle || e is DropdownField || e is Button ? r.height : Mathf.Min(r.width, r.height);
                    if (e is Button && r.width < PhoneTargetUnits) size = Mathf.Min(size, r.width);
                    if (size < PhoneTargetUnits) problems.Add(string.Format(CultureInfo.InvariantCulture, "target {0:F1} units: {1}", size, Describe(e)));
                }
            }
            return problems;
        }
    }
}
