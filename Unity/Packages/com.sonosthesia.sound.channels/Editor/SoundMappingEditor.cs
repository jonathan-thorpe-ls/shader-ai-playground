using System.Collections.Generic;
using Sonosthesia.Channels;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace Sonosthesia.Sound.Channels.Editor
{
    /// <summary>
    /// The Inspector of a <see cref="SoundMapping"/> (Virtual Instrument Design §15.6): its rows, what
    /// a map would report of them, and the names that a row can use. Edits are heard at once.
    /// </summary>
    [CustomEditor(typeof(SoundMapping))]
    public sealed class SoundMappingEditor : UnityEditor.Editor
    {
        public const string ReportName = "mapping-report";

        private VisualElement _report;

        public override VisualElement CreateInspectorGUI()
        {
            VisualElement root = new();
            InspectorElement.FillDefaultInspector(root, serializedObject, this);
            _report = new VisualElement { name = ReportName };
            _report.style.marginTop = 6;
            root.Add(_report);
            RefreshNow();
            root.TrackSerializedObjectValue(serializedObject, _ => RefreshNow());
            return root;
        }

        public void RefreshNow()
        {
            if (_report == null || target == null) return;
            SoundMapping mapping = (SoundMapping)target;
            List<string> problems = new(), notes = new();
            Check(mapping, problems, notes);
            _report.Clear();
            foreach (string problem in problems) _report.Add(new HelpBox(problem, HelpBoxMessageType.Warning));
            foreach (string note in notes) _report.Add(new HelpBox(note, HelpBoxMessageType.Info));
        }

        /// <summary>What a map would say of a mapping on the schemas it is written for, and what is good to know.</summary>
        public static void Check(SoundMapping mapping, List<string> problems, List<string> notes)
        {
            SoundVoiceSchema.EnsureRegistered();
            SoundSharedSchema.EnsureRegistered();
            string to = mapping.OutputSchema?.Trim() ?? "", from = mapping.InputSchema?.Trim() ?? "";
            ChannelSchema output = to == SoundVoiceSchema.Name ? SoundVoiceSchema.Schema : to == SoundSharedSchema.Name ? SoundSharedSchema.Schema : null;
            if (output == null) problems.Add($"Output Schema is '{to}': write '{SoundVoiceSchema.Name}' or '{SoundSharedSchema.Name}'.");
            if (from.Length == 0) notes.Add("Input Schema is empty: the mapping is tried on any channel, and its rows are checked by the Sound Map that uses it.");
            if (!ChannelSchemas.TryGet(from, out ChannelSchema input) && from.Length > 0) problems.Add($"No schema is named '{from}'.");
            if (output == null || input == null) return;
            // The pitched form has every field of the plain one, and the pitch.
            input = ChannelSchemas.PitchedOf(from) ?? input;
            List<string> added = new();
            for (int i = 0; i < mapping.Rows.Count; i++)
            {
                SoundMappingRow row = mapping.Rows[i];
                if (row == null) continue;
                ChannelSchema written = output;
                string field = row.output?.Trim() ?? "";
                if (!output.HasField(field) && ChannelSchema.IsValidFieldName(field) && ChannelSchema.TryExtend(output, field, out ChannelSchema extended, out _))
                {
                    written = extended;
                    if (!added.Contains(field)) added.Add(field);
                }
                if (!SoundMapping.TryResolve(row, input, written, out _, out _, out _, out string error)) problems.Add($"Row {i + 1}: {error}");
            }
            if (added.Count > 0) notes.Add($"Not common fields: {string.Join(", ", added)}. The hub row of the channel written has to add them, and only an instrument that has them is moved.");
            notes.Add($"A row reads one of: {input.FieldNames()}. It writes one of: {output.FieldNames()}, but not the pitch, which is copied.");
        }
    }
}
