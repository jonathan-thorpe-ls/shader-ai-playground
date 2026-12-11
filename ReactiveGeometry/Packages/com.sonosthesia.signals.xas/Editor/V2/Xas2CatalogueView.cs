using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Sonosthesia.Xas;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sonosthesia.Signals.Xas.Editor
{
    /// <summary>
    /// The catalogue of an XAS version 2 analysis as an Inspector: header,
    /// a searchable list of signals whose names can be copied into graph
    /// nodes, metadata, analysers and baked responses with their recipes.
    /// </summary>
    public static class Xas2CatalogueView
    {
        /// <summary>Class of every signal row; its <c>userData</c> is the signal name.</summary>
        public const string RowClass = "xas2-signal-row";
        /// <summary>Class of every baked response row.</summary>
        public const string BakedRowClass = "xas2-baked-row";
        public const string SearchName = "xas2-signal-search";
        public const string StatusName = "xas2-status";
        /// <summary>Name of the header row that says what a subset was taken from.</summary>
        public const string SubsetName = "xas2-subset";
        /// <summary>Name of the foldout with the selection a subset was made with.</summary>
        public const string SelectionName = "xas2-subset-selection";

        public static VisualElement Build(Xas2Analysis analysis)
        {
            var root = new VisualElement();
            if (analysis == null)
            {
                root.Add(new HelpBox("No analysis was imported from this file.", HelpBoxMessageType.Warning) { name = StatusName });
                return root;
            }
            if (analysis.IsVersion1)
            {
                root.Add(new HelpBox(analysis.Error, HelpBoxMessageType.Info) { name = StatusName });
                return root;
            }
            Xas2File file = analysis.IsValid ? analysis.File : null;
            if (file == null)
            {
                root.Add(new HelpBox($"This file cannot be played: {analysis.Error}", HelpBoxMessageType.Error) { name = StatusName });
                return root;
            }

            Xas2Catalogue catalogue = file.Catalogue;
            root.Add(Section("File"));
            root.Add(Row("Duration", Duration(analysis.Duration)));
            root.Add(Row("Sample rate", $"{catalogue.SampleRate} Hz, analysis hop {catalogue.AnalysisHop}"));
            root.Add(Row("Tool", $"{catalogue.ToolName} {catalogue.ToolVersion}".Trim()));
            root.Add(Row("Profile", Or(catalogue.Profile)));
            root.Add(Row("Licence mode", Or(catalogue.LicenceMode)));
            root.Add(Row("Stems", catalogue.StemNames.Length > 0
                ? $"{Or(catalogue.StemsMode)}: {string.Join(", ", catalogue.StemNames)}"
                : Or(catalogue.StemsMode)));
            root.Add(Row("Source file", Or(catalogue.SourceFile)));
            root.Add(Row("Size", $"{analysis.ByteCount / 1024.0:0.#} KB, {catalogue.StreamCount} streams"));
            if (catalogue.Subset != null)
            {
                VisualElement subsetRow = Row("Subset", catalogue.Subset.Summary(catalogue.SignalCount));
                subsetRow.name = SubsetName;
                root.Add(subsetRow);
                root.Add(Selection(catalogue.Subset));
            }

            root.Add(Signals(catalogue));
            root.Add(Metadata(catalogue));
            root.Add(Baked(catalogue));
            return root;
        }

        // ---- subset ---------------------------------------------------------------

        private static VisualElement Selection(Xas2SubsetInfo subset)
        {
            var foldout = new Foldout { text = "Selection of the subset", value = false, name = SelectionName };
            foldout.Add(new Label("The signals listed below are what the file holds. A signal a graph asks for " +
                                  "that is not among them was left out when the subset was made: write the selection " +
                                  "again from the Timelines (Assets > Sonosthesia > Write XAS Selection) and make the " +
                                  "subset from the full analysis.")
            {
                style = { fontSize = 10, opacity = 0.7f, whiteSpace = WhiteSpace.Normal, marginBottom = 2 }
            });
            foldout.Add(Row("Keep", subset.Keep.Length > 0 ? string.Join(", ", subset.Keep) : "nothing recorded"));
            foldout.Add(Row("Drop", subset.Drop.Length > 0 ? string.Join(", ", subset.Drop) : "nothing"));
            foldout.Add(Row("Musical time", subset.MusicalTime == null ? "not recorded"
                : subset.MusicalTime.Value ? "kept" : "left out"));
            if (subset.SourceFileSize > 0 || subset.SourceStreams > 0)
                foldout.Add(Row("Full analysis", $"{subset.SourceFileSize / 1024.0:0.#} KB, {subset.SourceStreams} streams"));
            if (!string.IsNullOrEmpty(subset.SourceDescriptorCrc32))
                foldout.Add(Row("Its descriptor", $"CRC-32C {subset.SourceDescriptorCrc32}"));
            if (!string.IsNullOrEmpty(subset.ToolName))
                foldout.Add(Row("Made by", $"{subset.ToolName} {subset.ToolVersion}".Trim()));
            return foldout;
        }

        // ---- signals ------------------------------------------------------------

        private static VisualElement Signals(Xas2Catalogue catalogue)
        {
            int continuous = 0;
            foreach (Xas2ComponentInfo component in catalogue.Components)
                if (!component.Baked)
                    continuous++;
            var foldout = new Foldout
            {
                text = $"Signals ({continuous} continuous, {catalogue.EventStreams.Count} event streams)",
                value = true
            };
            var search = new ToolbarSearchField { name = SearchName, style = { width = StyleKeyword.Auto, marginBottom = 2 } };
            foldout.Add(search);
            var list = new ScrollView(ScrollViewMode.Vertical) { style = { maxHeight = 420 } };
            foldout.Add(list);

            var rows = new List<VisualElement>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
            {
                if (!component.Baked)
                    rows.Add(SignalRow(RowClass, component.Name, Describe(component)));
            }
            foreach (Xas2EventStreamInfo events in catalogue.EventStreams)
                rows.Add(SignalRow(RowClass, events.Name, Describe(events)));
            foreach (VisualElement row in rows)
                list.Add(row);

            search.RegisterValueChangedCallback(change => Filter(rows, change.newValue));
            return foldout;
        }

        /// <summary>Shows the rows whose name or description contains every word of the text.</summary>
        public static void Filter(IEnumerable<VisualElement> rows, string text)
        {
            string[] words = (text ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (VisualElement row in rows)
            {
                string content = row.tooltip ?? string.Empty;
                bool visible = true;
                foreach (string word in words)
                    visible &= content.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
                row.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private static VisualElement SignalRow(string rowClass, string name, string description)
        {
            var row = new VisualElement
            {
                userData = name,
                // The search matches against this text.
                tooltip = name + "\n" + description,
                style = { flexDirection = FlexDirection.Row, alignItems = Align.FlexStart, marginBottom = 2 }
            };
            row.AddToClassList(rowClass);
            var text = new VisualElement { style = { flexGrow = 1, flexShrink = 1 } };
            text.Add(new Label(name) { selection = { isSelectable = true }, style = { unityFontStyleAndWeight = FontStyle.Bold } });
            text.Add(new Label(description) { style = { fontSize = 10, opacity = 0.75f, whiteSpace = WhiteSpace.Normal } });
            row.Add(text);
            row.Add(new Button(() => EditorGUIUtility.systemCopyBuffer = name)
            {
                text = "Copy",
                tooltip = $"Copy '{name}' to paste into a graph node."
            });
            return row;
        }

        public static string Describe(Xas2ComponentInfo component)
        {
            var text = new StringBuilder("continuous");
            if (!string.IsNullOrEmpty(component.Unit))
                text.Append(", ").Append(component.Unit);
            if (component.HasRange)
                text.Append(", range ").Append(Number(component.RangeLow)).Append(" to ").Append(Number(component.RangeHigh));
            if (component.Period > 0)
                text.Append(", ").Append(Number(1.0 / component.Period)).Append(" Hz");
            if (component.Dimension > 1)
                text.Append(", ").Append(component.Dimension).Append(" elements");
            text.Append(", ").Append(component.Interpolation.ToString().ToLowerInvariant());
            if (component.Interpolation == Xas2Interpolation.Wrap)
                text.Append(" every ").Append(Number(component.WrapPeriod));
            text.Append(", ").Append(component.Codec.ToString().ToLowerInvariant());
            if (!string.IsNullOrEmpty(component.Source))
                text.Append(", from ").Append(component.Source);
            return text.ToString();
        }

        public static string Describe(Xas2EventStreamInfo events)
        {
            var text = new StringBuilder(events.Semantics.ToString().ToLowerInvariant());
            text.Append(" events, ").Append(events.Count).Append(events.Count == 1 ? " record" : " records");
            if (events.Channels.Length > 0)
                text.Append("\nchannels: ").Append(string.Join(", ", events.Channels));
            if (events.Labels.Length > 0)
                text.Append("\nlabels: ").Append(string.Join(", ", events.Labels));
            if (events.Attributes.Length > 0)
                text.Append("\nattributes: ").Append(string.Join(", ", events.Attributes));
            return text.ToString();
        }

        // ---- metadata and analysers ---------------------------------------------

        private static VisualElement Metadata(Xas2Catalogue catalogue)
        {
            var foldout = new Foldout { text = "Metadata and analysers", value = false };
            Xas2JsonValue metadata = catalogue.Metadata;
            if (metadata.IsObject && metadata.Count > 0)
            {
                for (int index = 0; index < metadata.Count; index++)
                    AddMetadata(foldout, metadata.NameAt(index), metadata[index], 0);
            }
            else
            {
                foldout.Add(new Label("The file has no metadata.") { style = { opacity = 0.7f } });
            }
            if (catalogue.Analysers.Count > 0)
            {
                foldout.Add(Section("Analysers"));
                foreach (Xas2AnalyserInfo analyser in catalogue.Analysers)
                {
                    string detail = $"{analyser.Name} {analyser.Version}".Trim();
                    if (!string.IsNullOrEmpty(analyser.Model))
                        detail += $", model {analyser.Model}";
                    if (!string.IsNullOrEmpty(analyser.Licence))
                        detail += $" (licence: {analyser.Licence})";
                    foldout.Add(Row(analyser.Capability, detail));
                }
            }
            return foldout;
        }

        /// <summary>Scalars as rows; objects one level down as "a.b" rows (the paths an XAS Metadata node takes).</summary>
        private static void AddMetadata(VisualElement parent, string path, Xas2JsonValue value, int depth)
        {
            if (value.IsObject && depth < 2)
            {
                for (int index = 0; index < value.Count; index++)
                    AddMetadata(parent, path + "." + value.NameAt(index), value[index], depth + 1);
                return;
            }
            string text = value.IsString ? value.AsString(string.Empty) : value.ToString();
            if (text.Length > 160)
                text = text.Substring(0, 157) + "...";
            parent.Add(Row(path, text));
        }

        // ---- baked responses ----------------------------------------------------

        private static VisualElement Baked(Xas2Catalogue catalogue)
        {
            var baked = new List<Xas2ComponentInfo>();
            foreach (Xas2ComponentInfo component in catalogue.Components)
                if (component.Baked)
                    baked.Add(component);
            var foldout = new Foldout { text = $"Baked responses ({baked.Count})", value = false };
            if (baked.Count == 0)
            {
                foldout.Add(new Label("The file has no baked responses.") { style = { opacity = 0.7f } });
                return foldout;
            }
            foldout.Add(new Label("Responses the pipeline computed ahead of time. Each plays through an XAS Value node; " +
                                  "its recipe shows how to build the same response with an XAS node.")
            {
                style = { fontSize = 10, opacity = 0.7f, whiteSpace = WhiteSpace.Normal, marginBottom = 2 }
            });
            foreach (Xas2ComponentInfo component in baked)
            {
                string recipe = component.Recipe.IsNull ? "no recipe recorded" : "recipe: " + component.Recipe;
                foldout.Add(SignalRow(BakedRowClass, component.Name, Describe(component) + "\n" + recipe));
            }
            return foldout;
        }

        // ---- shared -------------------------------------------------------------

        private static string Or(string text) => string.IsNullOrEmpty(text) ? "not recorded" : text;

        private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        public static string Duration(double seconds) =>
            $"{seconds.ToString("0.###", CultureInfo.InvariantCulture)} s ({TimeSpan.FromSeconds(seconds):mm\\:ss\\.fff})";

        private static Label Section(string text) =>
            new(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 4 } };

        private static VisualElement Row(string label, string value)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            row.Add(new Label(label) { style = { width = 140, opacity = 0.8f, flexShrink = 0, whiteSpace = WhiteSpace.Normal } });
            row.Add(new Label(value)
            {
                selection = { isSelectable = true },
                style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal }
            });
            return row;
        }
    }
}
