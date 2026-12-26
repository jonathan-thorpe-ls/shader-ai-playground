// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M8).

using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Writes a class for each node of the catalogue: Graph Toolkit stores a node by its class, and
    /// draws a choice only from an enum. Run it after the catalogue changes; a test says when.
    /// </summary>
    public static class SoundNodeWriter
    {
        public const string FilePath = "Packages/com.sonosthesia.sound.graph/Editor/SoundGraphNodes.Generated.cs";

        [MenuItem("Sonosthesia/Sound/Graphs/Write Node Classes")]
        public static void WriteFile()
        {
            string path = Path.GetFullPath(FilePath), text = Text();
            if (File.Exists(path) && File.ReadAllText(path) == text) return;
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(FilePath);
            Debug.Log("Wrote " + FilePath);
        }

        public static string Text()
        {
            var b = new StringBuilder();
            b.Append("// SPDX-License-Identifier: MIT\n// Origin: written by SoundNodeWriter from SoundNodeCatalogue. Do not edit by hand: Sonosthesia > Sound > Graphs > Write Node Classes.\n\n");
            b.Append("using System;\nusing System.Collections.Generic;\nusing Unity.GraphToolkit.Editor;\nusing Unity.Scripting.LifecycleManagement;\nusing UnityEngine;\n\n");
            b.Append("namespace Sonosthesia.Sound.Graph.Editor.Nodes\n{\n");
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All) Class(b, info);
            b.Append("    /// <summary>The class of each node of the catalogue.</summary>\n    [NoAutoStaticsCleanup]\n    public static class SoundNodeClasses\n    {\n");
            b.Append("        public static readonly IReadOnlyDictionary<string, Type> ByType = new Dictionary<string, Type>(StringComparer.Ordinal)\n        {\n");
            foreach (SoundNodeInfo info in SoundNodeCatalogue.All) b.Append("            [\"").Append(info.id).Append("\"] = typeof(").Append(info.id).Append("Node),\n");
            b.Append("        };\n    }\n}\n");
            return b.ToString();
        }

        static void Class(StringBuilder b, SoundNodeInfo info)
        {
            List<NodeOptionInfo> choices = info.options.FindAll(o => o.kind == NodeOptionKind.Choice);
            b.Append("    [Serializable]\n    [Node(\"").Append(info.group).Append("\", null, \"").Append(info.label).Append("\", SoundCatalogueNode.Stylesheet)]\n");
            b.Append("    [UseWithGraph(typeof(SoundGraphDrawing))]\n    public sealed class ").Append(info.id).Append("Node : SoundCatalogueNode\n    {\n");
            foreach (NodeOptionInfo o in choices)
            {
                b.Append("        public enum ").Append(EnumOf(o)).Append("\n        {\n");
                var used = new HashSet<string>();
                foreach (string choice in o.choices)
                {
                    string name = Identifier(choice), stem = name;
                    for (int n = 2; !used.Add(name); n++) name = stem + n;
                    b.Append("            ");
                    if (name != choice) b.Append("[InspectorName(\"").Append(choice.Replace("/", "\u2215")).Append("\")] ");
                    b.Append(name).Append(",\n");
                }
                b.Append("        }\n\n");
            }
            b.Append("        public override string NodeType => \"").Append(info.id).Append("\";\n");
            if (choices.Count > 0)
            {
                b.Append("        protected override Type ChoiceOf(string option) => option switch\n        {\n");
                foreach (NodeOptionInfo o in choices) b.Append("            \"").Append(o.id).Append("\" => typeof(").Append(EnumOf(o)).Append("),\n");
                b.Append("            _ => null\n        };\n");
            }
            b.Append("    }\n\n");
            if (info.options.Exists(o => o.kind == NodeOptionKind.Table || o.kind == NodeOptionKind.Sample))
                b.Append("    public sealed class ").Append(info.id).Append("View : SoundNamesView<").Append(info.id).Append("Node>\n    {\n    }\n\n");
        }

        static string EnumOf(NodeOptionInfo o) => o.id + "Choice";

        static string Identifier(string text)
        {
            var b = new StringBuilder();
            bool start = true;
            foreach (char c in text)
            {
                if (!char.IsLetterOrDigit(c))
                {
                    start = true;
                    continue;
                }
                if (b.Length == 0 && char.IsDigit(c)) b.Append('_');
                b.Append(start ? char.ToUpperInvariant(c) : c);
                start = false;
            }
            return b.Length > 0 ? b.ToString() : "None";
        }
    }
}
