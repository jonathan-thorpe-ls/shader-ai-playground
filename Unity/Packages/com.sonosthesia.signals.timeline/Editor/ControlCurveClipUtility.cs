using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using Object = UnityEngine.Object;

namespace Sonosthesia.Signals.Timeline.Editor
{
    /// <summary>
    /// Authoring operations for <see cref="ControlCurveClip"/> channels and
    /// their curves. Every operation is undoable, keeps curves and slots in
    /// step, and refreshes an open Timeline window so the Curves view and the
    /// track's source schema update.
    /// </summary>
    public static class ControlCurveClipUtility
    {
        public const string DefaultChannelName = "control.value";
        private const string CurvesName = "Control Curves";

        public static EditorCurveBinding Binding(int slot) =>
            EditorCurveBinding.FloatCurve(string.Empty, typeof(ControlCurveClip), ControlCurveClip.SlotProperty(slot));

        /// <summary>Label of a slot in Timeline's Curves view.</summary>
        public static string SlotLabel(int slot) => ObjectNames.NicifyVariableName(ControlCurveClip.SlotProperty(slot));

        /// <summary>"Slot 04" or "Slots 04-06".</summary>
        public static string SlotRangeLabel(ControlCurveChannel channel) =>
            channel.Width == 1
                ? SlotLabel(channel.Slot)
                : $"Slots {channel.Slot:00}-{channel.Slot + channel.Width - 1:00}";

        /// <summary>Component labels: x, y, z (Euler for rotations), r, g, b, a, or value.</summary>
        public static string ComponentLabel(ControlValueTypeOption type, int component)
        {
            switch (type)
            {
                case ControlValueTypeOption.Float:
                    return "Value";
                case ControlValueTypeOption.Color:
                    return "RGBA".Substring(component, 1);
                case ControlValueTypeOption.Quaternion:
                    return "Euler " + "XYZ".Substring(component, 1);
                default:
                    return "XYZW".Substring(component, 1);
            }
        }

        // ---- Curves ---------------------------------------------------------

        /// <summary>Sets the curve of one component of a channel. Quaternion channels take Euler degrees, components 0..2.</summary>
        public static void SetCurve(TimelineClip clip, string channelName, int component, AnimationCurve curve)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName)
                ?? throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            if ((uint)component >= (uint)channel.Width)
                throw new ArgumentOutOfRangeException(nameof(component));
            EnsureCurves(clip);
            AnimationUtility.SetEditorCurve(clip.curves, Binding(channel.Slot + component), curve);
        }

        public static AnimationCurve GetCurve(TimelineClip clip, string channelName, int component)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName);
            if (channel == null || clip.curves == null || (uint)component >= (uint)channel.Width)
                return null;
            return AnimationUtility.GetEditorCurve(clip.curves, Binding(channel.Slot + component));
        }

        /// <summary>True when at least one component of the channel has a curve.</summary>
        public static bool HasCurves(TimelineClip clip, ControlCurveChannel channel)
        {
            if (clip.curves == null)
                return false;
            for (int component = 0; component < channel.Width; component++)
            {
                if (AnimationUtility.GetEditorCurve(clip.curves, Binding(channel.Slot + component)) != null)
                    return true;
            }
            return false;
        }

        /// <summary>Sets a component curve with undo (Inspector curve fields).</summary>
        public static void SetCurveWithUndo(TimelineClip clip, string channelName, int component, AnimationCurve curve)
        {
            using (new Operation(clip, "Edit Control Curve", RefreshReason.ContentsModified))
                SetCurve(clip, channelName, component, curve);
        }

        // ---- Channel operations -------------------------------------------

        /// <summary>
        /// Adds a channel in free slots and creates one flat curve per
        /// component at its rest value, so it shows in the Curves view at once.
        /// </summary>
        public static ControlCurveChannel AddChannel(
            TimelineClip clip, string channelName, ControlValueTypeOption type, params float[] rest)
        {
            var asset = (ControlCurveClip)clip.asset;
            using (new Operation(clip, "Add Control Channel"))
            {
                ControlCurveChannel channel = asset.AddChannel(channelName, type, rest);
                CreateFlatCurves(clip, asset, channel);
                return channel;
            }
        }

        /// <summary>Adds a Float channel with a unique default name.</summary>
        public static ControlCurveChannel AddDefaultChannel(TimelineClip clip) =>
            AddChannel(clip, UniqueName(clip, DefaultChannelName), ControlValueTypeOption.Float);

        /// <summary>Copies a channel, its rest values and curves under a unique name.</summary>
        public static ControlCurveChannel DuplicateChannel(TimelineClip clip, string channelName)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel source = asset.FindChannel(channelName)
                ?? throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            using (new Operation(clip, "Duplicate Control Channel"))
            {
                float[] rest = RestValues(asset, source);
                ControlCurveChannel copy = asset.AddChannel(UniqueName(clip, channelName), source.Type, rest);
                copy.Enabled = source.Enabled;
                asset.MoveChannel(asset.Channels.Count - 1, asset.IndexOf(channelName) + 1);
                EnsureCurves(clip);
                for (int component = 0; component < source.Width; component++)
                {
                    AnimationCurve curve = AnimationUtility.GetEditorCurve(clip.curves, Binding(source.Slot + component));
                    if (curve != null)
                        AnimationUtility.SetEditorCurve(clip.curves, Binding(copy.Slot + component), curve);
                }
                return copy;
            }
        }

        /// <summary>Removes a channel with its curves and resets its slots.</summary>
        public static void RemoveChannel(TimelineClip clip, string channelName)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName);
            if (channel == null)
                return;
            using (new Operation(clip, "Remove Control Channel"))
            {
                RemoveCurves(clip, channel);
                asset.RemoveChannel(channelName);
            }
        }

        /// <summary>Renames a channel in one clip. Curves stay, because they belong to slots.</summary>
        public static void RenameChannel(TimelineClip clip, string channelName, string newName)
        {
            var asset = (ControlCurveClip)clip.asset;
            using (new Operation(clip, "Rename Control Channel"))
                asset.RenameChannel(channelName, newName);
        }

        /// <summary>Changes a channel's type: old curves are removed and flat curves created at the new rest value.</summary>
        public static ControlCurveChannel ChangeChannelType(
            TimelineClip clip, string channelName, ControlValueTypeOption type, params float[] rest)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName)
                ?? throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            if (channel.Type == type)
                return channel;
            using (new Operation(clip, "Change Control Channel Type"))
            {
                int width = ControlCurveClip.SlotWidth(type);
                if (width > asset.FreeSlotCount + channel.Width)
                    throw new InvalidOperationException(
                        $"No room for {width} slots; a clip has {ControlCurveBehaviour.SlotCount}.");
                RemoveCurves(clip, channel);
                ControlCurveChannel changed = asset.ChangeChannelType(channelName, type, rest);
                CreateFlatCurves(clip, asset, changed);
                return changed;
            }
        }

        public static void MoveChannel(TimelineClip clip, int from, int to)
        {
            var asset = (ControlCurveClip)clip.asset;
            using (new Operation(clip, "Reorder Control Channels", RefreshReason.WindowNeedsRedraw))
                asset.MoveChannel(from, to);
        }

        public static void SetEnabled(TimelineClip clip, string channelName, bool enabled)
        {
            var asset = (ControlCurveClip)clip.asset;
            ControlCurveChannel channel = asset.FindChannel(channelName);
            if (channel == null || channel.Enabled == enabled)
                return;
            using (new Operation(clip, enabled ? "Enable Control Channel" : "Disable Control Channel"))
                channel.Enabled = enabled;
        }

        /// <summary>Sets a rest value: the value played while the component has no curve.</summary>
        public static void SetRestValue(TimelineClip clip, string channelName, int component, float value)
        {
            var asset = (ControlCurveClip)clip.asset;
            using (new Operation(clip, "Edit Control Channel Rest Value", RefreshReason.ContentsModified))
                asset.SetRestValue(channelName, component, value);
        }

        // ---- Track operations -----------------------------------------------

        public static IEnumerable<TimelineClip> CurveClips(TrackAsset track) =>
            track.GetClips().Where(clip => clip.asset is ControlCurveClip);

        /// <summary>Adds the channel to every clip of the track that lacks it.</summary>
        public static int AddChannelToAllClips(TrackAsset track, string channelName, ControlValueTypeOption type, params float[] rest)
        {
            using var group = new TrackGroup("Add Control Channel To All Clips");
            int added = 0;
            foreach (TimelineClip clip in CurveClips(track))
            {
                if (((ControlCurveClip)clip.asset).FindChannel(channelName) != null)
                    continue;
                AddChannel(clip, channelName, type, rest);
                added++;
            }
            return added;
        }

        /// <summary>Renames the channel in every clip of the track, so the clips keep sharing one signal.</summary>
        public static void RenameChannelEverywhere(TrackAsset track, string channelName, string newName)
        {
            List<TimelineClip> clips = CurveClips(track)
                .Where(clip => ((ControlCurveClip)clip.asset).FindChannel(channelName) != null).ToList();
            foreach (TimelineClip clip in clips)
            {
                if (((ControlCurveClip)clip.asset).FindChannel(newName) != null)
                    throw new ArgumentException($"Clip '{clip.displayName}' already has a channel '{newName}'.", nameof(newName));
            }
            using var group = new TrackGroup("Rename Control Channel Everywhere");
            foreach (TimelineClip clip in clips)
                RenameChannel(clip, channelName, newName);
        }

        public static void RemoveChannelEverywhere(TrackAsset track, string channelName)
        {
            using var group = new TrackGroup("Remove Control Channel Everywhere");
            foreach (TimelineClip clip in CurveClips(track).ToList())
                RemoveChannel(clip, channelName);
        }

        /// <summary>One entry per channel name across the track's clips.</summary>
        public readonly struct TrackChannel
        {
            public readonly string Name;
            public readonly ControlValueTypeOption Type;
            public readonly bool TypeConflict;
            public readonly IReadOnlyList<TimelineClip> Clips;

            public TrackChannel(string name, ControlValueTypeOption type, bool typeConflict, IReadOnlyList<TimelineClip> clips)
            {
                Name = name;
                Type = type;
                TypeConflict = typeConflict;
                Clips = clips;
            }
        }

        public static List<TrackChannel> CollectTrackChannels(TrackAsset track)
        {
            var order = new List<string>();
            var types = new Dictionary<string, HashSet<ControlValueTypeOption>>(StringComparer.Ordinal);
            var clips = new Dictionary<string, List<TimelineClip>>(StringComparer.Ordinal);
            var first = new Dictionary<string, ControlValueTypeOption>(StringComparer.Ordinal);
            foreach (TimelineClip clip in CurveClips(track))
            {
                foreach (ControlCurveChannel channel in ((ControlCurveClip)clip.asset).Channels)
                {
                    if (!types.TryGetValue(channel.Name, out HashSet<ControlValueTypeOption> set))
                    {
                        order.Add(channel.Name);
                        types[channel.Name] = set = new HashSet<ControlValueTypeOption>();
                        clips[channel.Name] = new List<TimelineClip>();
                        first[channel.Name] = channel.Type;
                    }
                    set.Add(channel.Type);
                    clips[channel.Name].Add(clip);
                }
            }
            return order.Select(name => new TrackChannel(name, first[name], types[name].Count > 1, clips[name])).ToList();
        }

        /// <summary>Type conflicts of a channel name with other clips on the same track, or null.</summary>
        public static string TrackConflict(TimelineClip clip, ControlCurveChannel channel)
        {
            TrackAsset track = clip.GetParentTrack();
            if (track == null)
                return null;
            foreach (TimelineClip other in CurveClips(track))
            {
                if (other == clip)
                    continue;
                ControlCurveChannel match = ((ControlCurveClip)other.asset).FindChannel(channel.Name);
                if (match != null && match.Type != channel.Type)
                    return $"'{channel.Name}' is {channel.Type} here but {match.Type} in clip '{other.displayName}'.";
            }
            return null;
        }

        // ---- Graph inputs ---------------------------------------------------

        /// <summary>Continuous inputs of the graph on the target bound to the track, in the inspected director.</summary>
        public static List<ControlGraphInput> BoundGraphInputs(TrackAsset track)
        {
            var inputs = new List<ControlGraphInput>();
            PlayableDirector director = TimelineEditor.inspectedDirector;
            if (director == null || track == null)
                return inputs;
            if (director.GetGenericBinding(track) is not ControlSignalTarget target || target.Graph == null)
                return inputs;
            CompiledControlGraph graph = target.Graph;
            for (int index = 0; index < graph.InputCount; index++)
            {
                ControlGraphInput input = graph.GetInput(index);
                if (input.Kind == ControlSignalKind.Continuous && IsCurveType(input.ValueType))
                    inputs.Add(input);
            }
            return inputs;
        }

        /// <summary>Value types a curve channel can carry.</summary>
        public static bool IsCurveType(int valueType) =>
            Enum.IsDefined(typeof(ControlValueTypeOption), valueType);

        /// <summary>Adds a channel for each given graph input the clip lacks.</summary>
        public static int AddChannelsFromInputs(TimelineClip clip, IEnumerable<ControlGraphInput> inputs)
        {
            using var group = new TrackGroup("Add Control Channels From Graph");
            var asset = (ControlCurveClip)clip.asset;
            int added = 0;
            foreach (ControlGraphInput input in inputs)
            {
                if (asset.FindChannel(input.Name) != null)
                    continue;
                var type = (ControlValueTypeOption)input.ValueType;
                if (ControlCurveClip.SlotWidth(type) > asset.FreeSlotCount)
                    break;
                AddChannel(clip, input.Name, type);
                added++;
            }
            return added;
        }

        // ---- Lookup -----------------------------------------------------------

        /// <summary>The Timeline clip that owns a curve clip asset, searched in the asset's timeline file.</summary>
        public static TimelineClip FindTimelineClip(ControlCurveClip asset)
        {
            if (asset == null)
                return null;
            TimelineAsset timeline = TimelineEditor.inspectedAsset;
            TimelineClip found = Find(timeline, asset);
            if (found != null)
                return found;
            string path = AssetDatabase.GetAssetPath(asset);
            return string.IsNullOrEmpty(path) ? null : Find(AssetDatabase.LoadAssetAtPath<TimelineAsset>(path), asset);
        }

        private static TimelineClip Find(TimelineAsset timeline, ControlCurveClip asset)
        {
            if (timeline == null)
                return null;
            foreach (TrackAsset track in timeline.GetOutputTracks())
            {
                foreach (TimelineClip clip in track.GetClips())
                {
                    if (clip.asset == asset)
                        return clip;
                }
            }
            return null;
        }

        /// <summary><paramref name="baseName"/>, or "baseName 1", "baseName 2", ... not used in the clip.</summary>
        public static string UniqueName(TimelineClip clip, string baseName)
        {
            var asset = (ControlCurveClip)clip.asset;
            if (asset.FindChannel(baseName) == null)
                return baseName;
            for (int suffix = 1; ; suffix++)
            {
                string candidate = $"{baseName} {suffix}";
                if (asset.FindChannel(candidate) == null)
                    return candidate;
            }
        }

        // ---- Internals --------------------------------------------------------

        private static float[] RestValues(ControlCurveClip asset, ControlCurveChannel channel)
        {
            var rest = new float[channel.Width];
            for (int component = 0; component < rest.Length; component++)
                rest[component] = asset.GetRestValue(channel, component);
            return rest;
        }

        private static void CreateFlatCurves(TimelineClip clip, ControlCurveClip asset, ControlCurveChannel channel)
        {
            EnsureCurves(clip);
            for (int component = 0; component < channel.Width; component++)
            {
                var curve = new AnimationCurve(new Keyframe(0f, asset.GetRestValue(channel, component)));
                AnimationUtility.SetEditorCurve(clip.curves, Binding(channel.Slot + component), curve);
            }
        }

        private static void RemoveCurves(TimelineClip clip, ControlCurveChannel channel)
        {
            if (clip.curves == null)
                return;
            for (int component = 0; component < channel.Width; component++)
                AnimationUtility.SetEditorCurve(clip.curves, Binding(channel.Slot + component), null);
        }

        private static void EnsureCurves(TimelineClip clip)
        {
            if (clip.curves != null)
                return;
            TrackAsset track = clip.GetParentTrack();
            if (track != null)
                Undo.RegisterCompleteObjectUndo(track, "Create Control Curves");
            clip.CreateCurves(CurvesName);
            if (clip.curves != null)
                Undo.RegisterCreatedObjectUndo(clip.curves, "Create Control Curves");
        }

        /// <summary>Collapses the operations of a multi-clip action into one undo step.</summary>
        private readonly struct TrackGroup : IDisposable
        {
            private readonly int _group;
            private readonly string _name;

            public TrackGroup(string name)
            {
                _name = name;
                Undo.IncrementCurrentGroup();
                _group = Undo.GetCurrentGroup();
            }

            public void Dispose()
            {
                Undo.CollapseUndoOperations(_group);
                Undo.SetCurrentGroupName(_name);
            }
        }

        /// <summary>Undo group around one operation: records the clip asset and curves, then refreshes Timeline.</summary>
        private readonly struct Operation : IDisposable
        {
            private readonly TimelineClip _clip;
            private readonly RefreshReason _refresh;
            private readonly int _group;

            public Operation(TimelineClip clip, string name,
                RefreshReason refresh = RefreshReason.ContentsAddedOrRemoved | RefreshReason.ContentsModified)
            {
                _clip = clip;
                _refresh = refresh;
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(name);
                _group = Undo.GetCurrentGroup();
                var targets = new List<Object> { clip.asset };
                if (clip.curves != null)
                    targets.Add(clip.curves);
                Undo.RegisterCompleteObjectUndo(targets.ToArray(), name);
            }

            public void Dispose()
            {
                EditorUtility.SetDirty(_clip.asset);
                if (_clip.curves != null)
                    EditorUtility.SetDirty(_clip.curves);
                TrackAsset track = _clip.GetParentTrack();
                if (track != null)
                    EditorUtility.SetDirty(track);
                Undo.CollapseUndoOperations(_group);
                TimelineEditor.Refresh(_refresh);
            }
        }
    }
}
