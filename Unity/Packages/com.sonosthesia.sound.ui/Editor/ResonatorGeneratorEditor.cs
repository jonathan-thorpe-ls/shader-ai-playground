// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 7 plan §7.3, M4), after WavetableSynthGeneratorEditor.

using System.Linq;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.UI.Synth;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.UI.Editor
{
    /// <summary>
    /// Inspector for <see cref="ResonatorGenerator"/>: its twelve parameters in three sections
    /// (body, excitation, output) made by <see cref="ParamPanelBuilder"/> and bound by
    /// <see cref="ResonatorBinding"/> with the undo, dirty and prefab hooks of the other
    /// instruments' Inspectors, then the other serialised fields as property fields.
    /// </summary>
    [CustomEditor(typeof(ResonatorGenerator))]
    public sealed class ResonatorGeneratorEditor : UnityEditor.Editor
    {
        const string UndoName = "Change Resonator Parameter";

        ResonatorBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public ResonatorBinding Binding => _binding;

        static ParamLayout Layout()
        {
            var layout = new ParamLayout();
            ParamPage page = layout.Page("resonatorPage", "Resonator");
            Section(page, "body", "Body", ResonatorParam.Tune, ResonatorParam.Shape, ResonatorParam.Modes,
                ResonatorParam.DecaySeconds, ResonatorParam.Damping, ResonatorParam.Brightness);
            Section(page, "excitation", "Excitation", ResonatorParam.Roughness, ResonatorParam.Hardness);
            Section(page, "output", "Output", ResonatorParam.Width, ResonatorParam.ReverbMix, ResonatorParam.ReverbDecaySeconds, ResonatorParam.MasterGainDb);
            return layout;
        }

        static void Section(ParamPage page, string name, string title, params ResonatorParam[] parameters) =>
            page.Section(name, title).Add(parameters.Select(p => (int)p).ToArray());

        public override VisualElement CreateInspectorGUI()
        {
            var resonator = (ResonatorGenerator)target;
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList(SubtractiveSynthGeneratorEditor.RootUssClassName);
            foreach (string path in new[]
                     {
                         SubtractiveSynthGeneratorEditor.ControlsSheetPath, WavetableSynthGeneratorEditor.SynthSheetPath,
                         WavetableSynthGeneratorEditor.ParamSheetPath, WavetableSynthGeneratorEditor.PanelSheetPath,
                     })
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) root.styleSheets.Add(sheet);
            }

            root.Add(new PropertyField(serializedObject.FindProperty("initialPatch.name"), "Patch Name"));
            var panel = new VisualElement();
            panel.AddToClassList("wavetable-panel");
            panel.AddToClassList("wavetable-panel--inspector");
            root.Add(panel);
            panel.Add(new ParamPanelBuilder(p => ResonatorParameters.Info((ResonatorParam)p), ResonatorParameters.Count).Build(Layout()).Root);
            _binding = new ResonatorBinding(panel, resonator, BeforeChange, AfterChange);

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath == "m_Script" || property.propertyPath == "initialPatch") continue;
                root.Add(new PropertyField(property.Copy()));
            }

            ResonatorBinding binding = _binding;
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                binding.Dispose();
                if (_binding == binding) _binding = null;
            });
            return root;
        }

        void BeforeChange(ResonatorParam parameter) => Undo.RecordObject(target, UndoName);

        void AfterChange(ResonatorParam parameter)
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            serializedObject.Update();
        }

        void OnDisable()
        {
            _binding?.Dispose();
            _binding = null;
        }
    }
}
