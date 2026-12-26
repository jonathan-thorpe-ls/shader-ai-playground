// SPDX-License-Identifier: MIT
// Origin: written for this project (phase 9 plan §5.8, M8), after LinkGraphEditing.cs.

using System;
using System.Collections.Generic;
using System.IO;
using Sonosthesia.Sound.Graph.Unity;
using Unity.GraphToolkit.Editor;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Sonosthesia.Sound.Graph.Editor
{
    /// <summary>
    /// Makes a <see cref="SoundGraphAsset"/> of a <c>.soundgraph</c> file, named as the file. One with
    /// an error is still made: it plays nothing, and says why. A graph is imported again when a part it
    /// uses is saved.
    /// </summary>
    [ScriptedImporter(100 * SoundProgram.CurrentVersion + 2, SoundGraphDrawing.Extension)]
    public sealed class SoundGraphImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            SoundGraphDrawing drawing = GraphDatabase.LoadGraphForImporter<SoundGraphDrawing>(context.assetPath);
            var asset = ScriptableObject.CreateInstance<SoundGraphAsset>();
            asset.name = Path.GetFileNameWithoutExtension(context.assetPath);
            if (drawing != null)
            {
                SoundGraphReader read = SoundGraphReader.Read(drawing, context.assetPath, true);
                foreach (string part in read.Files) context.DependsOnSourceAsset(part);
                SoundGraphModel model = read.Model;
                model.name = asset.name;
                if (SoundGraphParts.HasEnds(drawing)) asset.TakePart(model);
                else
                {
                    var told = new List<string>();
                    foreach (SoundGraphReader.Problem p in read.Problems) told.Add("error: " + p.text);
                    asset.Take(model, told);
                    // One with no node yet is what Graph Toolkit saves first when a graph is made.
                    if (model.nodes.Count > 0 && asset.Program == null) context.LogImportWarning("The sound graph " + asset.name + " cannot be played:\n" + asset.Messages);
                }
            }
            context.AddObjectToAsset("Graph", asset);
            context.SetMainObject(asset);
        }
    }

    /// <summary>Sound graphs as files, made and written from scripts.</summary>
    public static class SoundGraphFiles
    {
        /// <summary>Draws a model as a new <c>.soundgraph</c> file and imports it. It throws when a part of it cannot be drawn.</summary>
        public static SoundGraphAsset Create(string assetPath, SoundGraphModel model)
        {
            SoundGraphDrawing drawing = GraphDatabase.CreateGraph<SoundGraphDrawing>(assetPath);
            List<string> problems = SoundGraphConvert.Fill(drawing, model);
            if (problems.Count > 0) throw new ArgumentException("this graph cannot be drawn:\n" + string.Join("\n", problems), nameof(model));
            return Save(drawing);
        }

        /// <summary>
        /// Draws a model into a file that may be there already, which keeps what refers to it. A file
        /// that holds this graph, laid out so that it can be read, is left as it is.
        /// </summary>
        public static SoundGraphAsset Rewrite(string assetPath, SoundGraphModel model)
        {
            SoundGraphDrawing drawing = File.Exists(assetPath) ? Load(assetPath) : null;
            if (drawing == null) return Create(assetPath, model);
            if (Same(SoundGraphConvert.ToModel(drawing, out _), model) && SoundGraphLayout.Check(drawing).Count == 0) return AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(assetPath);
            foreach (INode node in new List<INode>(drawing.GetNodes())) if (node != null) drawing.RemoveNode(node);
            List<string> problems = SoundGraphConvert.Fill(drawing, model);
            if (problems.Count > 0) throw new ArgumentException("this graph cannot be drawn:\n" + string.Join("\n", problems), nameof(model));
            return Save(drawing);
        }

        /// <summary>Whether two graphs have the same nodes, values and wires, in any order.</summary>
        public static bool Same(SoundGraphModel a, SoundGraphModel b) => Written(a).SetEquals(Written(b));

        /// <summary>All that a graph says, a line each. A value that is a default is left out, since a drawing does not say who wrote it.</summary>
        static HashSet<string> Written(SoundGraphModel g)
        {
            var lines = new HashSet<string>(StringComparer.Ordinal);
            foreach (SoundGraphNode n in g.nodes)
            {
                lines.Add(n.id + " is " + n.type);
                SoundNodeCatalogue.TryFind(n.type, out SoundNodeInfo info);
                foreach (NodeValue v in n.values)
                {
                    int input = info?.Input(v.name) ?? -1;
                    float? rest = info?.Option(v.name)?.defaultValue ?? (input >= 0 ? info.inputs[input].spec.defaultValue : null);
                    if (rest != v.value) lines.Add(n.id + "." + v.name + " = " + v.value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                }
                foreach (NodeText t in n.texts) if (t.text != (info?.Option(t.name)?.defaultText ?? "")) lines.Add(n.id + "." + t.name + " = \"" + t.text + "\"");
            }
            foreach (SoundGraphWire w in g.wires) lines.Add(w.from + " > " + w.to);
            return lines;
        }

        /// <summary>A new part, as the menu makes it.</summary>
        public static SoundGraphAsset CreatePart(string assetPath)
        {
            SoundGraphDrawing drawing = GraphDatabase.CreateGraph<SoundGraphDrawing>(assetPath);
            SoundGraphTemplates.Part(drawing);
            return Save(drawing);
        }

        /// <summary>Saves a drawing and imports it.</summary>
        public static SoundGraphAsset Save(SoundGraphDrawing drawing)
        {
            GraphDatabase.SaveGraph(drawing);
            string path = GraphDatabase.GetGraphAssetPath(drawing);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return AssetDatabase.LoadAssetAtPath<SoundGraphAsset>(path);
        }

        /// <summary>The drawing of a file, as its window has it, saved or not; null when it is none.</summary>
        public static SoundGraphDrawing Load(string assetPath) =>
            assetPath != null && assetPath.EndsWith("." + SoundGraphDrawing.Extension, StringComparison.OrdinalIgnoreCase) ? GraphDatabase.LoadGraph<SoundGraphDrawing>(assetPath) : null;
    }
}
