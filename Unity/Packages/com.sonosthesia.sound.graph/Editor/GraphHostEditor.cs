// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9, M7), after EffectHostEditor.

using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.Graph.Unity;
using Sonosthesia.Sound.Unity;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>The Inspector of a component that runs a graph: which graph, what is wrong with it, the controls it exposes with undo, then the other fields.</summary>
    public abstract class GraphHostEditor : UnityEditor.Editor
    {
        const string UndoName = "Change Sound Graph Value", Sheets = "Packages/com.sonosthesia.sound.ui/Runtime/";
        static readonly string[] SheetPaths =
        {
            Sheets + "Controls/SoundControls.uss", Sheets + "Synth/SubtractiveSynthPanel.uss", Sheets + "Synth/ParamPanel.uss",
            "Packages/com.sonosthesia.sound.graph/Runtime/UI/SoundGraphPanel.uss"
        };

        SoundGraphBinding _binding;

        /// <summary>The binding of the last Inspector built (tests read it).</summary>
        public SoundGraphBinding Binding => _binding;

        public override VisualElement CreateInspectorGUI()
        {
            var component = (SynthHostBase)target;
            GraphHost host = SoundGraphPanel.HostOf(component);
            var root = new VisualElement();
            root.AddToClassList("sound-ui");
            root.AddToClassList("synth-inspector");
            foreach (string path in SheetPaths)
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) root.styleSheets.Add(sheet);
            }
            foreach (string field in new[] { "graph", "tables", "samples", "initialPatch.name" })
                root.Add(field == "initialPatch.name" ? new PropertyField(serializedObject.FindProperty(field), "Patch Name") : new PropertyField(serializedObject.FindProperty(field)));

            var problem = new HelpBox("", HelpBoxMessageType.Warning) { name = "graphProblem" };
            root.Add(problem);
            var panel = new VisualElement();
            panel.AddToClassList("graph-panel--inspector");
            foreach (string part in new[] { SoundGraphBinding.OutputName, SoundGraphBinding.GroupsName, SoundGraphBinding.EnvelopesName })
            {
                var e = new VisualElement { name = part };
                e.AddToClassList(part == SoundGraphBinding.OutputName ? "graph-panel__output" : "graph-panel__groups");
                panel.Add(e);
            }
            root.Add(panel);
            _binding?.Dispose();
            SoundGraphBinding binding = _binding = new SoundGraphBinding(panel, host, component, () => Undo.RecordObject(target, UndoName), AfterChange);
            void ShowProblem()
            {
                problem.text = host.Problem ?? "";
                problem.style.display = host.Problem != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            ShowProblem();
            binding.Rebuilt += ShowProblem;
            // A graph chosen here, or imported again, is followed.
            root.schedule.Execute(() => { if (target != null) SoundGraphPanel.HostOf(component); }).Every(200);

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enter = true; property.NextVisible(enter); enter = false)
            {
                if (property.propertyPath is "m_Script" or "initialPatch" or "graph" or "tables" or "samples") continue;
                root.Add(new PropertyField(property.Copy()));
            }
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                binding.Dispose();
                if (_binding == binding) _binding = null;
            });
            return root;
        }

        void AfterChange()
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

    [CustomEditor(typeof(GraphSynthGenerator))]
    public sealed class GraphSynthGeneratorEditor : GraphHostEditor
    {
    }

    [CustomEditor(typeof(SoundGraphEffect))]
    public sealed class SoundGraphEffectEditor : GraphHostEditor
    {
    }
}
