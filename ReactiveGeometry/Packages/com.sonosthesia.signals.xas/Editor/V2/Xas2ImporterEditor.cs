using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEditor.Timeline;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// Inspector of a <c>.xas</c> file: the catalogue browser, a preview of
    /// the whole file as its clips draw it, and the clip preview setting.
    /// The imported asset is shown here and not below, because an imported
    /// asset's own Inspector is read-only and its buttons would be disabled.
    /// </summary>
    [CustomEditor(typeof(Xas2Importer))]
    public sealed class Xas2ImporterEditor : ScriptedImporterEditor
    {
        public override bool showImportedObject => false;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            var analysis = assetTarget as Xas2Analysis;
            root.Add(Xas2CatalogueView.Build(analysis));

            if (analysis != null && analysis.IsValid)
            {
                var previewFoldout = new Foldout { text = "Timeline Preview", value = true };
                previewFoldout.Add(new PropertyField(serializedObject.FindProperty("previewMode"), "Mode"));
                previewFoldout.Add(new IMGUIContainer(() => DrawPreview(analysis)) { style = { height = 72, marginTop = 4 } });
                string curve = analysis.Preview.CurveSignal;
                previewFoldout.Add(new Label(
                    $"Sections from structure.sections ({analysis.Preview.SectionStarts.Length}), bar lines from bar.bars " +
                    $"({analysis.Preview.BarTimes.Length}), curve from {(string.IsNullOrEmpty(curve) ? "no signal" : curve)}. " +
                    "Apply to change what clips draw.")
                {
                    style = { fontSize = 10, opacity = 0.7f, whiteSpace = WhiteSpace.Normal }
                });
                root.Add(previewFoldout);
            }
            root.Add(new IMGUIContainer(ApplyRevertGUI));
            return root;
        }

        public override void OnInspectorGUI()
        {
            // UI Toolkit draws this Inspector; kept so IMGUI hosts still get Apply and Revert.
            ApplyRevertGUI();
        }

        protected override void Apply()
        {
            base.Apply();
            TimelineEditor.Refresh(RefreshReason.WindowNeedsRedraw);
        }

        private static void DrawPreview(Xas2Analysis analysis)
        {
            Rect rect = GUILayoutUtility.GetRect(10, 72, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint || analysis == null)
                return;
            EditorGUI.DrawRect(rect, new Color(0.12f, 0.12f, 0.12f));
            if (analysis.PreviewMode == Xas2PreviewMode.None)
            {
                GUI.Label(rect, "Preview off", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            Xas2PreviewRenderer.Draw(rect, analysis.Preview, analysis.PreviewMode, 0, analysis.Duration);
        }
    }
}
