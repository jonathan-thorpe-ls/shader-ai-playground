using System.Collections.Generic;
using System.Globalization;
using Sonosthesia.Channels;
using UnityEditor;
using UnityEngine;

namespace Sonosthesia.Instrument.Editor
{
    /// <summary>
    /// The Inspector of a <see cref="GestureMapping"/> (Design §6): the entries as they are
    /// stored, the problems a map would report against the schema the mapping is written for,
    /// and, while a scene plays, each field's present value and each of its terms', from the
    /// latest stream a map worked out with this mapping. Edits are heard from the next stream.
    /// </summary>
    [CustomEditor(typeof(GestureMapping))]
    public sealed class GestureMappingEditor : UnityEditor.Editor
    {
        private static readonly Color FieldColor = new(0.4f, 0.8f, 1f);
        private static readonly Color TermColor = new(1f, 0.75f, 0.3f);

        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            GestureMapping mapping = (GestureMapping)target;
            base.OnInspectorGUI();

            EditorGUILayout.Space();
            List<string> problems = Problems(mapping);
            if (problems.Count == 0)
                EditorGUILayout.HelpBox($"Every term resolves against '{mapping.InputSchema}'.", MessageType.Info);
            else
                EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Warning);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Present values", EditorStyles.boldLabel);
            if (mapping.PresentFrame < 0)
            {
                EditorGUILayout.HelpBox("Shown while a scene plays: the latest stream a gesture map worked out with this mapping.", MessageType.None);
                return;
            }
            EditorGUILayout.LabelField($"Frame {mapping.PresentFrame}", EditorStyles.miniLabel);
            IReadOnlyList<GestureFieldMapping> fields = mapping.Fields;
            for (int e = 0; e < fields.Count; e++)
            {
                GestureFieldMapping entry = fields[e];
                if (entry == null || entry.field == GestureField.Pitch) continue;
                GestureSchema.RangeOf(entry.field, out float min, out float max);
                Bar(entry.field.ToString(), mapping.Present(entry.field), min, max, FieldColor, EditorStyles.boldLabel);
                int count = entry.terms == null ? 0 : Mathf.Min(entry.terms.Count, GestureMapping.MaximumTerms);
                EditorGUI.indentLevel++;
                for (int t = 0; t < count; t++)
                {
                    GestureTerm term = entry.terms[t];
                    if (term == null) continue;
                    Bar(term.input, mapping.PresentTerm(e, t), 0f, 1f, TermColor, EditorStyles.label);
                }
                EditorGUI.indentLevel--;
            }
        }

        /// <summary>What a gesture map would report for this mapping on its own schema.</summary>
        public static List<string> Problems(GestureMapping mapping)
        {
            List<string> problems = new();
            string schemaName = mapping.InputSchema?.Trim() ?? "";
            if (!ChannelSchemas.TryGet(schemaName, out ChannelSchema schema))
            {
                problems.Add($"No schema named '{schemaName}': write 'collision' or 'touch'.");
                return problems;
            }
            bool[] seen = new bool[GestureSchema.FieldCount];
            IReadOnlyList<GestureFieldMapping> fields = mapping.Fields;
            for (int e = 0; e < fields.Count; e++)
            {
                GestureFieldMapping entry = fields[e];
                if (entry == null) continue;
                string label = $"'{entry.field}'";
                if (entry.field == GestureField.Pitch)
                {
                    problems.Add($"{label}: the pitch is the object's (a Gesture Pitch), not mapped; the entry is left out.");
                    continue;
                }
                if (seen[(int)entry.field])
                {
                    problems.Add($"{label} is mapped more than once; the first entry is used.");
                    continue;
                }
                seen[(int)entry.field] = true;
                int count = entry.terms?.Count ?? 0;
                if (count > GestureMapping.MaximumTerms)
                    problems.Add($"{label} has {count} terms; the first {GestureMapping.MaximumTerms} are used.");
                int resolved = 0;
                for (int t = 0; t < Mathf.Min(count, GestureMapping.MaximumTerms); t++)
                {
                    GestureTerm term = entry.terms[t];
                    if (term == null) continue;
                    if (!GestureMap.CheckInput(schema, term.input, out string error))
                    {
                        problems.Add($"{label}, term {t + 1}: {error}");
                        continue;
                    }
                    resolved++;
                    if (term.scale == TermScale.Logarithmic && (term.from <= 0f || term.to <= 0f))
                        problems.Add($"{label}, term {t + 1}: a logarithmic range needs both ends above 0; it is read as linear.");
                }
                if (count > 0 && resolved == 0) problems.Add($"{label}: no term resolved; the field is neutral.");
            }
            return problems;
        }

        private static void Bar(string label, float value, float min, float max, Color color, GUIStyle style)
        {
            Rect line = EditorGUILayout.GetControlRect();
            Rect labelRect = EditorGUI.IndentedRect(new Rect(line.x, line.y, EditorGUIUtility.labelWidth, line.height));
            GUI.Label(labelRect, label, style);
            Rect bar = new(line.x + EditorGUIUtility.labelWidth, line.y + 3f, line.width - EditorGUIUtility.labelWidth - 50f, line.height - 6f);
            Rect text = new(bar.xMax + 4f, line.y, 46f, line.height);
            EditorGUI.DrawRect(bar, new Color(0f, 0f, 0f, 0.3f));
            if (float.IsNaN(value))
            {
                GUI.Label(text, "—", EditorStyles.miniLabel);
                return;
            }
            float zero = Mathf.InverseLerp(min, max, Mathf.Clamp(0f, min, max));
            float at = Mathf.InverseLerp(min, max, Mathf.Clamp(value, min, max));
            float from = Mathf.Min(zero, at), to = Mathf.Max(zero, at);
            EditorGUI.DrawRect(new Rect(bar.x + from * bar.width, bar.y, Mathf.Max(1f, (to - from) * bar.width), bar.height), color);
            GUI.Label(text, value.ToString("0.00", CultureInfo.InvariantCulture), EditorStyles.miniLabel);
        }
    }
}
