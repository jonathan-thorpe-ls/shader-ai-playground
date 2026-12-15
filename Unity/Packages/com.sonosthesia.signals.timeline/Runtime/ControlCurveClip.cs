using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Timeline
{
    /// <summary>One named signal of a control curve clip, stored in consecutive slots.</summary>
    [Serializable]
    public sealed class ControlCurveChannel
    {
        [SerializeField] private string name = "control.value";
        [SerializeField] private ControlValueTypeOption type = ControlValueTypeOption.Float;
        [SerializeField] private int slot;
        [SerializeField] private bool enabled = true;

        public ControlCurveChannel()
        {
        }

        public ControlCurveChannel(string name, ControlValueTypeOption type, int slot)
        {
            this.name = name;
            this.type = type;
            this.slot = slot;
        }

        public string Name
        {
            get => name;
            set => name = value;
        }

        public ControlValueTypeOption Type => type;
        /// <summary>First slot; the channel uses <see cref="ControlCurveClip.SlotWidth"/> slots.</summary>
        public int Slot => slot;
        public bool Enabled
        {
            get => enabled;
            set => enabled = value;
        }

        public int ValueType => (int)type;
        public int Width => ControlCurveClip.SlotWidth(type);
    }

    /// <summary>
    /// A Timeline clip of named control curves. Each channel maps to fixed
    /// animatable slots (<c>slot00</c>..<c>slot63</c>) edited in the Timeline
    /// Curves view. Quaternion channels are stored as three Euler slots.
    /// Slot values outside the curves' key range follow the clip's
    /// extrapolation; unanimated slots keep their rest value.
    /// </summary>
    [Serializable]
    public sealed class ControlCurveClip : PlayableAsset, ITimelineClipAsset
    {
        [SerializeField] private ControlCurveBehaviour template = new();
        [SerializeField] private List<ControlCurveChannel> channels = new();
        [SerializeField, Min(0.001f)] private double clipDuration = 4;

        public ClipCaps clipCaps => ClipCaps.Blending | ClipCaps.Extrapolation | ClipCaps.ClipIn | ClipCaps.SpeedMultiplier;
        public override double duration => Math.Max(0.001, clipDuration);
        public IReadOnlyList<ControlCurveChannel> Channels => channels;
        public ControlCurveBehaviour Template => template;

        /// <summary>Slots a channel of the given type uses.</summary>
        public static int SlotWidth(ControlValueTypeOption type) =>
            type == ControlValueTypeOption.Quaternion ? 3 : ControlValueTypes.Width((int)type);

        public static string SlotProperty(int slot) => $"slot{slot:00}";

        /// <summary>Adds a channel in the first free slots, with a rest value per slot.</summary>
        public ControlCurveChannel AddChannel(string channelName, ControlValueTypeOption type, params float[] rest)
        {
            if (string.IsNullOrWhiteSpace(channelName))
                throw new ArgumentException("A channel needs a name.", nameof(channelName));
            if (FindChannel(channelName) != null)
                throw new ArgumentException($"Channel '{channelName}' already exists.", nameof(channelName));
            int width = SlotWidth(type);
            int slot = FindFreeSlots(width);
            if (slot < 0)
                throw new InvalidOperationException($"No room for {width} more slots; a clip has {ControlCurveBehaviour.SlotCount}.");
            var channel = new ControlCurveChannel(channelName, type, slot);
            channels.Add(channel);
            for (int component = 0; component < width; component++)
                template.Set(slot + component, rest != null && component < rest.Length ? rest[component] : 0f);
            return channel;
        }

        /// <summary>Removes a channel and resets its slots to 0. Curves are removed by the editor utility.</summary>
        public bool RemoveChannel(string channelName)
        {
            ControlCurveChannel channel = FindChannel(channelName);
            if (channel == null)
                return false;
            for (int component = 0; component < channel.Width; component++)
            {
                int slot = channel.Slot + component;
                if ((uint)slot < ControlCurveBehaviour.SlotCount)
                    template.Set(slot, 0f);
            }
            return channels.Remove(channel);
        }

        public int IndexOf(string channelName)
        {
            for (int index = 0; index < channels.Count; index++)
            {
                if (channels[index].Name == channelName)
                    return index;
            }
            return -1;
        }

        /// <summary>Renames a channel. Its slots, and therefore its curves, are kept.</summary>
        public void RenameChannel(string channelName, string newName)
        {
            ControlCurveChannel channel = FindChannel(channelName)
                ?? throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            if (string.IsNullOrWhiteSpace(newName))
                throw new ArgumentException("A channel needs a name.", nameof(newName));
            if (newName != channelName && FindChannel(newName) != null)
                throw new ArgumentException($"Channel '{newName}' already exists.", nameof(newName));
            channel.Name = newName;
        }

        /// <summary>Moves a channel in the list. Order is cosmetic: slots do not move.</summary>
        public void MoveChannel(int from, int to)
        {
            if ((uint)from >= (uint)channels.Count)
                throw new ArgumentOutOfRangeException(nameof(from));
            to = Math.Clamp(to, 0, channels.Count - 1);
            ControlCurveChannel channel = channels[from];
            channels.RemoveAt(from);
            channels.Insert(to, channel);
        }

        /// <summary>
        /// Changes a channel's type: frees its slots, allocates slots of the new
        /// width and sets their rest values. The list position is kept.
        /// </summary>
        public ControlCurveChannel ChangeChannelType(string channelName, ControlValueTypeOption type, params float[] rest)
        {
            int index = IndexOf(channelName);
            if (index < 0)
                throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            ControlCurveChannel old = channels[index];
            bool enabled = old.Enabled;
            var oldRest = new float[old.Width];
            for (int component = 0; component < oldRest.Length; component++)
                oldRest[component] = GetRestValue(old, component);
            RemoveChannel(channelName);
            ControlCurveChannel channel;
            try
            {
                channel = AddChannel(channelName, type, rest);
            }
            catch
            {
                // Not enough room: restore the old channel in its old slots.
                channels.Insert(index, old);
                for (int component = 0; component < oldRest.Length; component++)
                    template.Set(old.Slot + component, oldRest[component]);
                throw;
            }
            channel.Enabled = enabled;
            MoveChannel(channels.Count - 1, index);
            return channel;
        }

        public float GetRestValue(ControlCurveChannel channel, int component) =>
            (uint)component < (uint)channel.Width ? template.Get(channel.Slot + component) : 0f;

        /// <summary>Number of slots not used by any channel.</summary>
        public int FreeSlotCount
        {
            get
            {
                int used = 0;
                foreach (ControlCurveChannel channel in channels)
                    used += channel.Width;
                return Math.Max(0, ControlCurveBehaviour.SlotCount - used);
            }
        }

        public ControlCurveChannel FindChannel(string channelName)
        {
            for (int index = 0; index < channels.Count; index++)
            {
                if (channels[index].Name == channelName)
                    return channels[index];
            }
            return null;
        }

        public void SetRestValue(string channelName, int component, float value)
        {
            ControlCurveChannel channel = FindChannel(channelName)
                ?? throw new ArgumentException($"No channel '{channelName}'.", nameof(channelName));
            if ((uint)component >= (uint)channel.Width)
                throw new ArgumentOutOfRangeException(nameof(component));
            template.Set(channel.Slot + component, value);
        }

        public void SetDuration(double value) => clipDuration = Math.Max(0.001, value);

        /// <summary>Slot ranges overlap or fall outside the slot table.</summary>
        public string Validate()
        {
            Span<bool> used = stackalloc bool[ControlCurveBehaviour.SlotCount];
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (ControlCurveChannel channel in channels)
            {
                if (string.IsNullOrWhiteSpace(channel.Name))
                    return "A channel has an empty name.";
                if (!names.Add(channel.Name))
                    return $"Channel '{channel.Name}' is defined twice.";
                for (int component = 0; component < channel.Width; component++)
                {
                    int slot = channel.Slot + component;
                    if ((uint)slot >= ControlCurveBehaviour.SlotCount)
                        return $"Channel '{channel.Name}' uses slots outside 0..{ControlCurveBehaviour.SlotCount - 1}.";
                    if (used[slot])
                        return $"Channel '{channel.Name}' overlaps another channel at slot {slot}.";
                    used[slot] = true;
                }
            }
            return null;
        }

        public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
        {
            ScriptPlayable<ControlCurveBehaviour> playable = ScriptPlayable<ControlCurveBehaviour>.Create(graph, template);
            playable.GetBehaviour().Clip = this;
            return playable;
        }

        private int FindFreeSlots(int width)
        {
            Span<bool> used = stackalloc bool[ControlCurveBehaviour.SlotCount];
            foreach (ControlCurveChannel channel in channels)
            {
                for (int component = 0; component < channel.Width; component++)
                {
                    int slot = channel.Slot + component;
                    if ((uint)slot < ControlCurveBehaviour.SlotCount)
                        used[slot] = true;
                }
            }
            for (int start = 0; start + width <= ControlCurveBehaviour.SlotCount; start++)
            {
                bool free = true;
                for (int component = 0; component < width && free; component++)
                    free = !used[start + component];
                if (free)
                    return start;
            }
            return -1;
        }
    }
}
