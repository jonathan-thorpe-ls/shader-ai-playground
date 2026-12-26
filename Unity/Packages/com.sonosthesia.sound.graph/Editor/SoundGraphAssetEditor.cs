// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M10).

using System.Linq;
using Sonosthesia.Sound.Graph.Unity;
using UnityEditor;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>The Inspector of a sound graph: what it is, what it takes, what it exposes, and what is wrong with it.</summary>
    [CustomEditor(typeof(SoundGraphAsset))]
    public sealed class SoundGraphAssetEditor : UnityEditor.Editor
    {
        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            var asset = (SoundGraphAsset)target;
            root.Add(new Button(() => AssetDatabase.OpenAsset(asset)) { text = "Open the Graph" });
            var content = new VisualElement();
            root.Add(content);
            int shown = -1;
            void Show()
            {
                if (asset == null || shown == asset.Revision) return;
                shown = asset.Revision;
                Fill(content, asset);
            }
            Show();
            // An edit that plays, or a new import.
            root.schedule.Execute(Show).Every(500);
            return root;
        }

        static void Fill(VisualElement content, SoundGraphAsset asset)
        {
            content.Clear();
            SoundProgram p = asset.Program;
            if (asset.Messages.Length > 0) content.Add(new HelpBox(asset.Messages, p == null ? HelpBoxMessageType.Error : HelpBoxMessageType.Warning) { name = "messages" });
            if (p == null) return;
            string kind = p.kind switch
            {
                SoundGraphKind.Instrument => "An instrument: a Graph Synth Generator plays its notes.",
                SoundGraphKind.Drone => "A drone: a Graph Synth Generator plays it, without notes.",
                _ => "An effect: a Sound Graph Effect beside a source runs it.",
            };
            if (asset.IsPreviewing) kind += " What plays now is an edit that is not saved.";
            Add(content, "kind", kind);
            Add(content, "cost", SoundGraphCost.Of(p).Long);
            Add(content, "parameters", p.parameters.Length == 0 ? "It has no parameters." : "Parameters: " + string.Join(", ", p.parameters.Select(x => x.PerNote ? x.name + " (per note)" : x.name)) + ".");
            string[] envelopes = p.envelopes.Where(e => e.name.Length > 0).Select(e => e.name).ToArray();
            if (envelopes.Length > 0) Add(content, "envelopes", "Envelopes: " + string.Join(", ", envelopes) + ".");
            string[] files = p.tables.Concat(p.samples).Where(n => n.Length > 0).ToArray();
            if (files.Length > 0) Add(content, "sounds", "Tables and samples: " + string.Join(", ", files) + ".");
        }

        static void Add(VisualElement content, string name, string text)
        {
            var label = new Label(text) { name = name };
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = 6f;
            content.Add(label);
        }
    }
}
