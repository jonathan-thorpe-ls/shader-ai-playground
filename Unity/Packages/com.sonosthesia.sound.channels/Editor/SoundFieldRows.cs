using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Engine;
using Sonosthesia.Sound.Unity;
using UnityEditor;

namespace Sonosthesia.Sound.Channels.Editor
{
    /// <summary>One field of a sound channel and what it does to the host of now, in words.</summary>
    public sealed class SoundFieldRow
    {
        public string Field;
        /// <summary>The hub row adds it: it belongs to one synthesizer.</summary>
        public bool Added;
        public ChannelFieldMode Mode;
        public ChannelFieldHandle Handle;
        /// <summary>False when the host or its patch has nothing for it.</summary>
        public bool Reached;
        /// <summary>What it moves and how far at 1, or why it moves nothing.</summary>
        public string What;
        public readonly List<SoundReach> Reach = new();
    }

    /// <summary>
    /// What the Inspectors of the two players show (Virtual Instrument Design §15.6), apart from any
    /// element, so that a test can read it: a row per field of the channel, and the fields that a hub
    /// row could add for the host of now.
    /// </summary>
    public static class SoundFieldRows
    {
        /// <summary>The rows of a voice channel, or of a shared one, on a host. Without a host every row says so.</summary>
        public static List<SoundFieldRow> Build(ChannelSchema schema, ISoundTarget target, bool voice)
        {
            ChannelSchema common = voice ? SoundVoiceSchema.Schema : SoundSharedSchema.Schema;
            List<SoundFieldRow> rows = new();
            foreach (ChannelField field in schema.Fields)
            {
                SoundFieldRow row = new() { Field = field.Name, Added = !common.HasField(field.Name), Mode = field.Mode, Handle = field.Handle };
                rows.Add(row);
                string lack = null;
                if (target == null) row.What = "no host";
                else if (field.Type != ChannelFieldType.Float) row.What = $"a {field.Type} field: a synthesizer takes floats";
                else
                {
                    row.Reached = voice ? target.TryReachVoice(field.Name, row.Reach, out lack) : target.TryReachShared(field.Name, row.Reach, out lack);
                    if (!row.Reached) row.Reach.Clear();
                    row.What = !row.Reached ? Reason(lack, field.Name)
                        : row.Reach.Count == 0 ? "the note's"
                        : string.Join(", ", row.Reach.Select(r => voice ? VoiceReach(target, r) : SharedReach(target.Host, r)));
                }
            }
            return rows;
        }

        /// <summary>A lack without the field's name before it, which the row shows already.</summary>
        private static string Reason(string lack, string field)
        {
            string head = $"'{field}': ";
            return lack != null && lack.StartsWith(head, StringComparison.Ordinal) ? lack.Substring(head.Length) : lack ?? "nothing";
        }

        private static string VoiceReach(ISoundTarget target, in SoundReach reach)
        {
            string name = target.VoiceName(reach.Target) ?? $"destination {reach.Target}";
            return reach.Up == 1f && reach.Down == 1f ? name : $"{name} {Amount(reach, "")}";
        }

        private static string SharedReach(SynthHostBase host, in SoundReach reach)
        {
            string name = SharedName(host, reach.Target);
            if (!host.TryGetSharedParameter(reach.Target, out ParamInfo info)) return name;
            if (!host.ContributesInOwnUnit(reach.Target))
                return $"{name} {Amount(new SoundReach(reach.Target, 100f * reach.Up, 100f * reach.Down), " % of its travel")}";
            return reach.Up == 1f && reach.Down == 1f ? name : $"{name} {Amount(reach, info.unit == ParamUnit.Decibels ? " dB" : "")}";
        }

        /// <summary>What a shared parameter is called: a macro by the patch's name for it, any other by its label.</summary>
        public static string SharedName(SynthHostBase host, int parameter)
        {
            for (int m = 0; m < host.MacroCount; m++)
                if (host.MacroParameter(m) == parameter) return $"macro '{host.GetMacroName(m)}'";
            return host.TryGetSharedParameter(parameter, out ParamInfo info) ? $"{info.label} ({info.id})" : $"parameter {parameter}";
        }

        /// <summary>"+0.2", or "+2 / −1.5" when the way down is another.</summary>
        private static string Amount(in SoundReach reach, string unit) =>
            (reach.Up == reach.Down ? Number(reach.Up) : $"{Number(reach.Up)} / {Number(-reach.Down)}") + unit;

        internal static string Number(float value) => value.ToString("+0.##;−0.##;0", CultureInfo.InvariantCulture);

        /// <summary>
        /// What a shared field moves now: the rest and, while something pulls, what sounds. The pulls are
        /// everybody's: a script that contributes to the same parameter is in it too.
        /// </summary>
        public static string SharedNow(SynthHostBase host, SoundFieldRow row)
        {
            if (host == null || row.Reach.Count == 0) return "";
            return string.Join(", ", row.Reach.Select(r =>
            {
                if (!host.TryGetSharedParameter(r.Target, out ParamInfo info)) return "";
                string rest = info.Format(host.GetRest(r.Target));
                return host.GetContribution(r.Target) == 0f ? rest : $"{rest} → {info.Format(host.GetSoundingValue(r.Target))}";
            }));
        }

        /// <summary>The live stream that began last, or −1.</summary>
        public static int LatestStrand(ControlChannel channel)
        {
            int latest = -1;
            double begun = double.NegativeInfinity;
            if (channel == null) return latest;
            foreach (int strand in channel.ActiveStrands)
            {
                StreamView view = channel.View(strand);
                if (!view.IsLive || view.BeginTime < begun) continue;
                begun = view.BeginTime;
                latest = strand;
            }
            return latest;
        }

        // ------------------------------------------------------------------ adding a field

        /// <summary>The fields a hub row could add for this host and does not have: the name, and a heading to sort it under.</summary>
        public static List<(string heading, string field)> Addable(ChannelSchema schema, ISoundTarget target, bool voice)
        {
            List<(string, string)> found = new();
            if (target?.Host == null) return found;
            if (voice)
            {
                List<string> names = new();
                target.ListVoiceNames(names);
                foreach (string name in names)
                    if (Free(schema, name)) found.Add(("", name));
                return found;
            }
            SynthHostBase host = target.Host;
            for (int p = 0; p < host.SharedParameterCount; p++)
            {
                if (!host.CanContribute(p) || !host.TryGetSharedParameter(p, out ParamInfo info)) continue;
                int dot = info.id.IndexOf('.');
                string name = dot > 0 ? info.id.Substring(0, dot) + "_" + info.id.Substring(dot + 1) : info.id;
                if (Free(schema, name)) found.Add((ObjectNames.NicifyVariableName(info.group.ToString()), name));
            }
            return found;
        }

        private static bool Free(ChannelSchema schema, string name) =>
            ChannelSchema.IsValidFieldName(name) && !ChannelSchema.IsReservedName(name) && !schema.HasField(name);

        /// <summary>Adds a field to a channel's row in its hub, as if it had been typed there; it can be undone.</summary>
        public static bool TryAdd(ControlChannelHub hub, string channel, string field, ChannelFieldMode mode, out string error)
        {
            error = null;
            if (hub == null)
            {
                error = "No hub has the channel.";
                return false;
            }
            SerializedObject edited = new(hub);
            SerializedProperty rows = edited.FindProperty("channels");
            for (int i = 0; i < rows.arraySize; i++)
            {
                SerializedProperty row = rows.GetArrayElementAtIndex(i);
                if (!string.Equals(row.FindPropertyRelative(nameof(ChannelDeclaration.name)).stringValue.Trim(), channel?.Trim(), StringComparison.Ordinal)) continue;
                SerializedProperty added = row.FindPropertyRelative(nameof(ChannelDeclaration.addedFields));
                string before = added.stringValue.Trim().TrimEnd(',');
                string text = field + (mode switch { ChannelFieldMode.Fixed => ":fixed", ChannelFieldMode.Final => ":final", _ => "" });
                string after = before.Length == 0 ? text : $"{before}, {text}";
                if (!ChannelSchemas.TryGet(row.FindPropertyRelative(nameof(ChannelDeclaration.schema)).stringValue.Trim(), out ChannelSchema schema))
                {
                    error = "The row's schema is not registered.";
                    return false;
                }
                if (!ChannelSchema.TryExtend(schema, after, out _, out error)) return false;
                added.stringValue = after;
                edited.ApplyModifiedProperties();
                hub.MarkChanged();
                return true;
            }
            error = $"'{hub.name}' has no row '{channel}'.";
            return false;
        }
    }
}
