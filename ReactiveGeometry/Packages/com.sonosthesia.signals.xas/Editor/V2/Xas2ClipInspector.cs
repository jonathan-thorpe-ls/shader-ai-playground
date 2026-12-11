using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// XAS version 2 clip Inspector: the analysis, and the requests of the
    /// bound target's graph matched against the clip's file, so a missing
    /// signal, label or unit is visible before anything plays.
    /// </summary>
    [CustomEditor(typeof(Xas2Clip))]
    public sealed class Xas2ClipInspector : UnityEditor.Editor
    {
        public const string SummaryName = "xas2-clip-summary";
        public const string RowClass = "xas2-clip-request";
        public const string WriteSelectionName = "xas2-clip-write-selection";

        private Button _writeSelection;
        private Label _summary;
        private VisualElement _rows;
        private HelpBox _error;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            var analysis = new PropertyField(serializedObject.FindProperty("analysis"), "Analysis")
            {
                tooltip = "A version 2 .xas file. Clip In and Speed Multiplier select which part plays and how fast."
            };
            root.Add(analysis);
            _error = new HelpBox(string.Empty, HelpBoxMessageType.Error) { style = { display = DisplayStyle.None } };
            root.Add(_error);

            var foldout = new Foldout { text = "Requests", value = true };
            _summary = new Label { name = SummaryName, style = { whiteSpace = WhiteSpace.Normal, marginBottom = 2 } };
            foldout.Add(_summary);
            _rows = new VisualElement();
            foldout.Add(_rows);
            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            buttons.Add(new Button(Refresh) { text = "Refresh", tooltip = "Match the graph's requests against the file again." });
            _writeSelection = new Button(WriteSelection)
            {
                name = WriteSelectionName,
                text = "Write selection...",
                tooltip = "This file is a subset that lacks signals the graph asks for. Write the selection of every " +
                          "signal the graphs of this Timeline ask for, then make the subset again from the full analysis.",
                style = { display = DisplayStyle.None }
            };
            buttons.Add(_writeSelection);
            foldout.Add(buttons);
            root.Add(foldout);

            root.TrackSerializedObjectValue(serializedObject, _ => Refresh());
            Refresh();
            return root;
        }

        private void Refresh()
        {
            if (target == null || _rows == null)
                return;
            var clip = (Xas2Clip)target;
            string error = Xas2ClipEditor.ErrorText(clip.Analysis);
            _error.text = error;
            _error.style.display = string.IsNullOrEmpty(error) ? DisplayStyle.None : DisplayStyle.Flex;

            List<Xas2ClipReportRow> rows = Xas2ClipReport.Build(
                clip, TimelineEditor.inspectedAsset, TimelineEditor.inspectedDirector, out string summary);
            _summary.text = summary;
            Fill(_rows, rows);
            _writeSelection.style.display = OffersSelection(clip.Analysis, rows) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>True when the clip's file is a subset that cannot answer a request: a new selection may fix it.</summary>
        public static bool OffersSelection(Xas2Analysis analysis, List<Xas2ClipReportRow> rows)
        {
            if (analysis == null || !analysis.IsValid || !analysis.IsSubset)
                return false;
            foreach (Xas2ClipReportRow row in rows)
                if (!row.Resolved)
                    return true;
            return false;
        }

        private void WriteSelection() =>
            Xas2SelectionWriter.Write(TimelineEditor.inspectedAsset, TimelineEditor.inspectedDirector);

        /// <summary>One row per request: a mark, the request and the reason when the file cannot answer.</summary>
        public static void Fill(VisualElement parent, List<Xas2ClipReportRow> rows)
        {
            parent.Clear();
            foreach (Xas2ClipReportRow row in rows)
            {
                var element = new VisualElement
                {
                    userData = row,
                    style = { flexDirection = FlexDirection.Row, alignItems = Align.FlexStart, marginBottom = 2 }
                };
                element.AddToClassList(RowClass);
                bool warning = row.Resolved && row.Detail.Length > 0;
                element.Add(new Label(row.Resolved ? (warning ? "!" : "✓") : "✗")
                {
                    style =
                    {
                        width = 16, flexShrink = 0, unityFontStyleAndWeight = FontStyle.Bold,
                        color = row.Resolved
                            ? (warning ? new Color(0.95f, 0.75f, 0.2f) : new Color(0.4f, 0.8f, 0.4f))
                            : new Color(0.95f, 0.4f, 0.35f)
                    }
                });
                var text = new VisualElement { style = { flexGrow = 1, flexShrink = 1 } };
                text.Add(new Label(row.Request) { selection = { isSelectable = true }, style = { whiteSpace = WhiteSpace.Normal } });
                if (row.Detail.Length > 0)
                    text.Add(new Label(row.Detail) { style = { fontSize = 10, opacity = 0.8f, whiteSpace = WhiteSpace.Normal } });
                element.Add(text);
                parent.Add(element);
            }
        }
    }
}
