using System;
using System.IO;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// XAS analysis asset Inspector: file picker, duration read from the file,
    /// a summary of the analysis, and the Timeline preview settings with a
    /// preview of the whole file.
    /// </summary>
    [CustomEditor(typeof(XasAnalysisAsset))]
    public sealed class XasAnalysisAssetEditor : UnityEditor.Editor
    {
        private Label _status;
        private VisualElement _summary;
        private IMGUIContainer _preview;
        private string _lastPath;

        private XasAnalysisAsset Asset => (XasAnalysisAsset)target;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();

            var file = new ObjectField("XAS File")
            {
                objectType = typeof(DefaultAsset),
                allowSceneObjects = false,
                tooltip = "A .xas file under Assets/StreamingAssets."
            };
            file.SetValueWithoutNotify(FileAsset());
            file.RegisterValueChangedCallback(change =>
            {
                string assetPath = AssetDatabase.GetAssetPath(change.newValue);
                if (!XasAnalysisScanner.TryGetRelativePath(assetPath, out string relative))
                {
                    file.SetValueWithoutNotify(change.previousValue);
                    EditorUtility.DisplayDialog("XAS Analysis", "Pick a .xas file under Assets/StreamingAssets.", "OK");
                    return;
                }
                Undo.RecordObject(Asset, "Set XAS File");
                Asset.SetRelativePath(relative);
                EditorUtility.SetDirty(Asset);
                serializedObject.Update();
                Rescan();
            });
            root.Add(file);

            root.Add(new PropertyField(serializedObject.FindProperty("streamingAssetsRelativePath"), "StreamingAssets Path"));
            root.Add(new PropertyField(serializedObject.FindProperty("displayName")));
            var duration = new PropertyField(serializedObject.FindProperty("durationSeconds"), "Duration (s)");
            duration.SetEnabled(false);
            root.Add(duration);

            var statusRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 2 } };
            _status = new Label { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } };
            statusRow.Add(_status);
            statusRow.Add(new Button(Rescan) { text = "Rescan", tooltip = "Read the file again and refresh the summary." });
            root.Add(statusRow);

            var summaryFoldout = new Foldout { text = "Summary", value = true };
            _summary = new VisualElement();
            summaryFoldout.Add(_summary);
            root.Add(summaryFoldout);

            var previewFoldout = new Foldout { text = "Timeline Preview", value = true };
            var mode = new PropertyField(serializedObject.FindProperty("previewMode"), "Mode");
            previewFoldout.Add(mode);
            previewFoldout.Add(new PropertyField(serializedObject.FindProperty("previewPeakChannels"), "Peak Channels"));
            previewFoldout.Add(new PropertyField(serializedObject.FindProperty("previewMinimumPeakStrength"), "Minimum Peak Strength"));
            _preview = new IMGUIContainer(DrawPreview) { style = { height = 72, marginTop = 4 } };
            previewFoldout.Add(_preview);
            previewFoldout.Add(new Label("Off draws nothing in the Timeline and builds no preview data.")
            {
                style = { fontSize = 10, opacity = 0.7f, whiteSpace = WhiteSpace.Normal }
            });
            root.Add(previewFoldout);
            root.TrackSerializedObjectValue(serializedObject, _ =>
            {
                _preview.MarkDirtyRepaint();
                TimelineEditor.Refresh(RefreshReason.WindowNeedsRedraw);
                if (Asset.StreamingAssetsRelativePath != _lastPath)
                {
                    file.SetValueWithoutNotify(FileAsset());
                    Rescan();
                }
            });

            _lastPath = Asset.StreamingAssetsRelativePath;
            if (XasAnalysisScanner.IsStale(Asset))
                XasAnalysisScanner.Scan(Asset);
            Refresh();
            root.schedule.Execute(() =>
            {
                if (target != null && XasAnalysisScanner.IsStale(Asset))
                    Rescan();
            }).Every(2000);
            return root;
        }

        private Object FileAsset() =>
            Asset.IsValid()
                ? AssetDatabase.LoadAssetAtPath<DefaultAsset>("Assets/StreamingAssets/" + Asset.StreamingAssetsRelativePath)
                : null;

        private void Rescan()
        {
            if (target == null)
                return;
            _lastPath = Asset.StreamingAssetsRelativePath;
            XasAnalysisScanner.Scan(Asset);
            serializedObject.Update();
            Refresh();
            TimelineEditor.Refresh(RefreshReason.WindowNeedsRedraw);
        }

        private void Refresh()
        {
            XasAnalysisSummary summary = Asset.Summary;
            _status.text = !Asset.IsValid() ? "Invalid StreamingAssets relative path."
                : !File.Exists(Asset.ResolvePath()) ? $"Missing file: {Asset.ResolvePath()}"
                : summary != null && summary.valid ? $"Ready: {Duration(summary.durationSeconds)}"
                : $"Could not read the file: {summary?.error}";
            _summary.Clear();
            if (summary == null || !summary.valid)
                return;

            _summary.Add(Section("File"));
            _summary.Add(Row("Format version", summary.formatVersion.ToString()));
            _summary.Add(Row("Sample rate / hop", $"{summary.sampleRate} Hz / {summary.analysisHop}"));
            _summary.Add(Row("Frames", $"{summary.frameCount} every {summary.framePeriodSeconds * 1000.0:0.###} ms"));
            _summary.Add(Row("Chunks", $"{summary.continuousChunkCount} continuous, {summary.eventChunkCount} event"));
            _summary.Add(Row("File size", $"{summary.fileSize / 1024.0:0.#} KB"));
            if (Math.Abs(summary.timelineOriginSeconds) > 1e-9)
                _summary.Add(Row("Timeline origin", $"{summary.timelineOriginSeconds:0.###} s"));
            _summary.Add(Row("Duration", Duration(summary.durationSeconds)));

            _summary.Add(Section("Continuous (min / mean / max)"));
            for (int stream = 0; stream < XasAnalysisSummary.StreamCount; stream++)
            {
                XasStreamStatistics stats = summary.Stream(stream);
                _summary.Add(Row(XasAnalysisSummary.StreamNames[stream],
                    stats.present ? $"{stats.min:0.###} / {stats.mean:0.###} / {stats.max:0.###}" : "—"));
            }

            _summary.Add(Section($"Peaks ({summary.TotalPeakCount} in all)"));
            for (int channel = 0; channel < XasAnalysisSummary.ChannelCount; channel++)
            {
                XasPeakStatistics stats = summary.Peaks(channel);
                _summary.Add(Row(XasAnalysisSummary.ChannelNames[channel], stats.count == 0
                    ? "—"
                    : $"{stats.count} ({stats.perSecond:0.##}/s), strength {stats.strengthMin:0.###}–{stats.strengthMax:0.###} " +
                      $"(mean {stats.strengthMean:0.###}), magnitude ≤ {stats.magnitudeMax:0.###}, " +
                      $"{stats.first:0.###}–{stats.last:0.###} s, longest {stats.longestDuration:0.###} s"));
            }
            _preview.MarkDirtyRepaint();
        }

        private void DrawPreview()
        {
            Rect rect = GUILayoutUtility.GetRect(10, 72, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint)
                return;
            EditorGUI.DrawRect(rect, new Color(0.12f, 0.12f, 0.12f));
            if (Asset.PreviewMode == XasPreviewMode.Off)
            {
                GUI.Label(rect, "Preview off", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            XasPreviewData data = XasPreviewCache.Get(Asset, out string error);
            if (data == null)
            {
                GUI.Label(rect, error ?? "No data", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            XasPreviewRenderer.Draw(rect, Asset, data, 0, data.Duration, true);
        }

        private static string Duration(double seconds) =>
            $"{seconds:0.###} s ({TimeSpan.FromSeconds(seconds):mm\\:ss\\.fff})";

        private static Label Section(string text) =>
            new(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 4 } };

        private static VisualElement Row(string label, string value)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(new Label(label) { style = { width = 120, opacity = 0.8f } });
            row.Add(new Label(value) { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal } });
            return row;
        }
    }
}
