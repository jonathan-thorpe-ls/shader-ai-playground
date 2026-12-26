// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M9).

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Graph.Editor.Nodes;
using Sonosthesia.Sound.Graph.UI;
using Sonosthesia.Sound.UI;
using Sonosthesia.Sound.Unity;
using Unity.GraphToolkit.Editor;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using GtGraph = Unity.GraphToolkit.Editor.Graph;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>What the views of nodes share: an option of text edited by something better than a text field.</summary>
    [NoAutoStaticsCleanup]
    public static class SoundNodeViews
    {
        public const float EnvelopeHeight = 130f, StepsHeight = 70f, CountHeight = 22f, NameHeight = 22f, Margins = 8f;
        static readonly string[] Sheets =
        {
            "Packages/com.sonosthesia.sound.ui/Runtime/Controls/Theme.uss", "Packages/com.sonosthesia.sound.ui/Runtime/Controls/WavetableControls.uss"
        };

        /// <summary>Options that a view edits on the node, so that the node itself does not list them.</summary>
        public static bool HasView(NodeOptionKind kind) => kind == NodeOptionKind.Envelope || kind == NodeOptionKind.Steps || kind == NodeOptionKind.Table || kind == NodeOptionKind.Sample;

        /// <summary>Whether a Modulator is set to steps, and its steps are shown.</summary>
        public static bool PlaysSteps(SoundCatalogueNode node) =>
            node.GetNodeOptionByName("Kind") is INodeOption kind && SoundOptionValues.TryRead(kind, out float value) && (int)value == (int)ModulatorNode.KindChoice.Steps;

        /// <summary>An element that holds the sound controls, with their colours.</summary>
        public static VisualElement Frame(string name)
        {
            var frame = new VisualElement { name = name };
            frame.AddToClassList("sound-ui");
            frame.style.marginLeft = frame.style.marginRight = 6f;
            frame.style.marginTop = frame.style.marginBottom = Margins * 0.5f;
            foreach (string path in Sheets)
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
                if (sheet != null) frame.styleSheets.Add(sheet);
            }
            return frame;
        }

        public static string Read(SoundCatalogueNode node, string option) => node.GetNodeOptionByName(option) is INodeOption o && o.TryGetValue(out string text) ? text ?? "" : "";

        /// <summary>Writes a text as one step of undo; a drag's writes are one, since they have one press.</summary>
        public static void Write(SoundCatalogueNode node, string option, string text, string undo)
        {
            if (Read(node, option) == text) return;
            GtGraph graph = node.Graph;
            graph.UndoBeginRecordGraph(undo, new Node[] { node });
            try { node.GetNodeOptionByName(option).TrySetValue(text); }
            finally { graph.UndoEndRecordGraph(); }
        }
    }

    /// <summary>A view that shows an option again whenever the drawing changes, by Undo too.</summary>
    public abstract class SoundNodeView<T> : NodeView<T> where T : SoundCatalogueNode
    {
        protected abstract void Refresh();

        void OnChecked(SoundGraphDrawing drawing, SoundGraphCheck check)
        {
            if (ReferenceEquals(drawing, Node.Graph)) Refresh();
        }

        public override void OnViewAttached()
        {
            SoundGraphDrawing.Checked += OnChecked;
            Undo.undoRedoPerformed += Refresh;
            Refresh();
        }

        public override void OnViewDetached()
        {
            SoundGraphDrawing.Checked -= OnChecked;
            Undo.undoRedoPerformed -= Refresh;
        }
    }

    /// <summary>An Envelope drawn and edited on its node.</summary>
    public sealed class EnvelopeView : SoundNodeView<EnvelopeNode>
    {
        const string Points = "Points";

        BreakpointEditor _editor;
        string _shown;

        public override void OnViewBuilt()
        {
            VisualElement frame = SoundNodeViews.Frame("envelope-view");
            _editor = EnvelopeShapes.NewEditor("envelope");
            _editor.style.height = SoundNodeViews.EnvelopeHeight;
            _editor.edited += OnEdited;
            frame.Add(_editor);
            View.Root.Add(frame);
        }

        EnvelopeShape Shape => EnvelopeText.TryParse(SoundNodeViews.Read(Node, Points), out EnvelopeShape shape, out _) ? shape : Default;

        static EnvelopeShape Default
        {
            get
            {
                EnvelopeText.TryParse(EnvelopeText.Default, out EnvelopeShape shape, out _);
                return shape;
            }
        }

        void OnEdited()
        {
            _shown = EnvelopeText.Write(_editor.Read(Shape));
            SoundNodeViews.Write(Node, Points, _shown, "Edit Envelope");
        }

        protected override void Refresh()
        {
            string text = SoundNodeViews.Read(Node, Points);
            if (text == _shown) return;
            bool first = _shown == null;
            _shown = text;
            _editor.Show(Shape);
            if (first) _editor.ShowAll();
        }
    }

    /// <summary>The steps of a Modulator, painted, with their number; hidden while it is an oscillator.</summary>
    public sealed class ModulatorView : SoundNodeView<ModulatorNode>
    {
        const string Steps = "Steps";

        VisualElement _frame;
        StepEditor _editor;
        SliderInt _count;
        string _shown;

        public override void OnViewBuilt()
        {
            _frame = SoundNodeViews.Frame("steps-view");
            _editor = new StepEditor { name = "steps", tooltip = "Drag across the steps to set them, from -1 at the bottom to 1 at the top." };
            _editor.style.height = SoundNodeViews.StepsHeight;
            _editor.changed += (_, _) => Write();
            _count = new SliderInt("Steps", 1, StepEditorModel.MaxSteps) { name = "count", showInputField = true };
            _count.labelElement.style.minWidth = 40f;
            _count.style.height = SoundNodeViews.CountHeight;
            _count.RegisterValueChangedCallback(e =>
            {
                e.StopPropagation();
                _editor.steps = e.newValue;
                Write();
            });
            // The canvas would take the drag of the slider for one of the node.
            _count.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            _frame.Add(_editor);
            _frame.Add(_count);
            View.Root.Add(_frame);
        }

        void Write()
        {
            _shown = string.Join(" ", Enumerable.Range(0, _editor.steps).Select(i => _editor.Model.ValueOf(i).ToString("0.###", CultureInfo.InvariantCulture)));
            SoundNodeViews.Write(Node, Steps, _shown, "Edit Steps");
        }

        protected override void Refresh()
        {
            _frame.style.display = SoundNodeViews.PlaysSteps(Node) ? DisplayStyle.Flex : DisplayStyle.None;
            string text = SoundNodeViews.Read(Node, Steps);
            if (text == _shown || !EnvelopeText.TryParseSteps(text, out float[] values, out _)) return;
            _shown = text;
            _editor.steps = values.Length;
            for (int i = 0; i < values.Length; i++) _editor.SetWithoutNotify(i, values[i]);
            _count.SetValueWithoutNotify(values.Length);
        }
    }

    /// <summary>The wavetables or samples of a node, chosen by name from the sets of the project.</summary>
    public abstract class SoundNamesView<T> : SoundNodeView<T> where T : SoundCatalogueNode
    {
        const string First = "First of the set";

        readonly List<(string option, DropdownField field)> _fields = new List<(string, DropdownField)>();

        public override void OnViewBuilt()
        {
            VisualElement frame = SoundNodeViews.Frame("names-view");
            foreach (NodeOptionInfo o in Node.Info.options)
            {
                if (o.kind != NodeOptionKind.Table && o.kind != NodeOptionKind.Sample) continue;
                string option = o.id;
                var field = new DropdownField(o.label, Names(o.kind), 0) { name = o.id, tooltip = o.summary };
                field.labelElement.style.minWidth = 60f;
                field.style.height = SoundNodeViews.NameHeight;
                field.RegisterValueChangedCallback(e =>
                {
                    e.StopPropagation();
                    SoundNodeViews.Write(Node, option, field.index <= 0 ? "" : e.newValue, "Choose " + option);
                });
                field.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
                frame.Add(field);
                _fields.Add((option, field));
            }
            View.Root.Add(frame);
        }

        /// <summary>Nothing chosen, then every name of every set, once.</summary>
        static List<string> Names(NodeOptionKind kind)
        {
            var names = new List<string> { First };
            if (kind == NodeOptionKind.Table)
                foreach (WavetableSet set in Sets<WavetableSet>())
                    foreach (WavetableAsset t in set.tables) Add(names, t != null ? t.tableName : null);
            else
                foreach (SampleSet set in Sets<SampleSet>())
                    foreach (SampleAsset s in set.samples) Add(names, s != null ? s.sampleName : null);
            return names;
        }

        static void Add(List<string> names, string name)
        {
            if (!string.IsNullOrEmpty(name) && !names.Contains(name)) names.Add(name);
        }

        static IEnumerable<S> Sets<S>() where S : ScriptableObject =>
            AssetDatabase.FindAssets("t:" + typeof(S).Name).Select(g => AssetDatabase.LoadAssetAtPath<S>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s != null);

        protected override void Refresh()
        {
            foreach ((string option, DropdownField field) in _fields)
            {
                string name = SoundNodeViews.Read(Node, option);
                // A name of no set stays shown, so that it is seen.
                if (name.Length > 0 && !field.choices.Contains(name)) field.choices.Add(name);
                field.SetValueWithoutNotify(name.Length == 0 ? First : name);
            }
        }
    }
}
