using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// A mesh vertex attribute that carries four channel components to the material.
    /// Shader Graph reads them with its Vertex Color and UV nodes.
    /// </summary>
    public enum ChannelSlot
    {
        Color = 0,
        TexCoord1 = 1,
        TexCoord2 = 2,
        TexCoord3 = 3
    }

    /// <summary>Whether a channel is uploaded once or rewritten every frame.</summary>
    public enum ChannelRate
    {
        /// <summary>Written once at generation, from the generator's data.</summary>
        Static = 0,
        /// <summary>Cleared and rewritten every frame by channel effects.</summary>
        Dynamic = 1
    }

    /// <summary>How a channel effect combines its value with what the channel holds.</summary>
    public enum ChannelBlend
    {
        Replace = 0,
        Add = 1,
        Maximum = 2
    }

    /// <summary>A serializable channel declaration, for Inspectors.</summary>
    [Serializable]
    public struct VertexChannelDeclaration
    {
        [Tooltip("The name effects and materials know the channel by.")]
        public string name;
        [Tooltip("The mesh vertex attribute that carries it.")]
        public ChannelSlot slot;
        [Range(0, 3), Tooltip("First component of the attribute: 0 is x or red.")]
        public int component;
        [Range(1, 4), Tooltip("Number of components.")]
        public int width;

        public VertexChannelDeclaration(string name, ChannelSlot slot, int component = 0, int width = 1)
        {
            this.name = name;
            this.slot = slot;
            this.component = component;
            this.width = width;
        }

        public ChannelDescriptor ToDescriptor(ChannelRate rate) =>
            new(name, slot, component, Mathf.Max(1, width), rate);
    }

    /// <summary>One named run of components in a channel slot.</summary>
    public sealed class ChannelDescriptor
    {
        public const int SlotWidth = 4;

        public ChannelDescriptor(string name, ChannelSlot slot, int component, int width, ChannelRate rate)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("A channel needs a name.", nameof(name));
            if (!Enum.IsDefined(typeof(ChannelSlot), slot))
                throw new ArgumentOutOfRangeException(nameof(slot));
            if (component < 0 || width < 1 || component + width > SlotWidth)
                throw new ArgumentException(
                    $"Channel '{name}' needs components {component} to {component + width - 1} of {slot}, " +
                    $"which has components 0 to {SlotWidth - 1}.");
            Name = name;
            Slot = slot;
            Component = component;
            Width = width;
            Rate = rate;
        }

        public string Name { get; }
        public ChannelSlot Slot { get; }
        /// <summary>First component within the slot.</summary>
        public int Component { get; }
        public int Width { get; }
        public ChannelRate Rate { get; }

        public override string ToString() =>
            $"{Name} ({Rate}, {Slot} component {Component}, width {Width})";
    }

    /// <summary>
    /// The channels of one geometry and where each lives in the mesh. Static channels
    /// share one vertex stream and dynamic channels another, so a slot is either all
    /// static or all dynamic.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ChannelLayout
    {
        /// <summary>Bytes one slot takes in a channel stream: four floats.</summary>
        public const int SlotStride = ChannelDescriptor.SlotWidth * sizeof(float);

        public static readonly ChannelLayout Empty = new(Array.Empty<ChannelDescriptor>());

        private readonly ChannelDescriptor[] _channels;
        private readonly ChannelSlot[] _staticSlots;
        private readonly ChannelSlot[] _dynamicSlots;

        public ChannelLayout(IEnumerable<ChannelDescriptor> channels)
        {
            if (channels == null) throw new ArgumentNullException(nameof(channels));
            List<ChannelDescriptor> list = new();
            foreach (ChannelDescriptor channel in channels)
            {
                if (channel == null)
                    throw new ArgumentException("A channel layout cannot hold a null channel.", nameof(channels));
                foreach (ChannelDescriptor other in list)
                {
                    if (string.Equals(other.Name, channel.Name, StringComparison.Ordinal))
                        throw new ArgumentException($"Channel name '{channel.Name}' is used twice.");
                    if (other.Slot != channel.Slot)
                        continue;
                    if (other.Rate != channel.Rate)
                        throw new ArgumentException(
                            $"Channels '{other.Name}' ({other.Rate}) and '{channel.Name}' ({channel.Rate}) " +
                            $"share {channel.Slot}. A slot is either static or dynamic.");
                    if (channel.Component < other.Component + other.Width &&
                        other.Component < channel.Component + channel.Width)
                        throw new ArgumentException(
                            $"Channels '{other.Name}' and '{channel.Name}' overlap in {channel.Slot}.");
                }
                list.Add(channel);
            }
            _channels = list.ToArray();
            _staticSlots = Slots(_channels, ChannelRate.Static);
            _dynamicSlots = Slots(_channels, ChannelRate.Dynamic);
        }

        public IReadOnlyList<ChannelDescriptor> Channels => _channels;
        /// <summary>Slots of the static stream, in stream order.</summary>
        public IReadOnlyList<ChannelSlot> StaticSlots => _staticSlots;
        /// <summary>Slots of the dynamic stream, in stream order.</summary>
        public IReadOnlyList<ChannelSlot> DynamicSlots => _dynamicSlots;
        public bool HasStatic => _staticSlots.Length > 0;
        public bool HasDynamic => _dynamicSlots.Length > 0;
        public bool IsEmpty => _channels.Length == 0;
        /// <summary>Bytes per vertex of the static stream.</summary>
        public int StaticStride => _staticSlots.Length * SlotStride;
        /// <summary>Bytes per vertex of the dynamic stream.</summary>
        public int DynamicStride => _dynamicSlots.Length * SlotStride;

        /// <summary>Finds a channel by name without allocating.</summary>
        public bool TryFind(string name, out ChannelDescriptor channel)
        {
            for (int i = 0; i < _channels.Length; i++)
            {
                if (string.Equals(_channels[i].Name, name, StringComparison.Ordinal))
                {
                    channel = _channels[i];
                    return true;
                }
            }
            channel = null;
            return false;
        }

        /// <summary>Byte offset of the channel's first component within one vertex of its stream.</summary>
        public int Offset(ChannelDescriptor channel)
        {
            if (channel == null) throw new ArgumentNullException(nameof(channel));
            ChannelSlot[] slots = channel.Rate == ChannelRate.Static ? _staticSlots : _dynamicSlots;
            int index = Array.IndexOf(slots, channel.Slot);
            if (index < 0)
                throw new ArgumentException($"Channel '{channel.Name}' is not part of this layout.", nameof(channel));
            return index * SlotStride + channel.Component * sizeof(float);
        }

        /// <summary>This layout plus <paramref name="added"/>, validated together.</summary>
        public ChannelLayout With(IEnumerable<ChannelDescriptor> added)
        {
            if (added == null) throw new ArgumentNullException(nameof(added));
            List<ChannelDescriptor> all = new(_channels);
            all.AddRange(added);
            return all.Count == _channels.Length ? this : new ChannelLayout(all);
        }

        /// <summary>The mesh vertex attribute behind a slot.</summary>
        public static VertexAttribute Attribute(ChannelSlot slot) => slot switch
        {
            ChannelSlot.Color => VertexAttribute.Color,
            ChannelSlot.TexCoord1 => VertexAttribute.TexCoord1,
            ChannelSlot.TexCoord2 => VertexAttribute.TexCoord2,
            ChannelSlot.TexCoord3 => VertexAttribute.TexCoord3,
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null)
        };

        private static ChannelSlot[] Slots(ChannelDescriptor[] channels, ChannelRate rate)
        {
            List<ChannelSlot> slots = new();
            foreach (ChannelDescriptor channel in channels)
            {
                if (channel.Rate == rate && !slots.Contains(channel.Slot))
                    slots.Add(channel.Slot);
            }
            // Stream order follows the slot order, not the order of declaration, so
            // two layouts with the same channels always produce the same mesh.
            slots.Sort();
            return slots.ToArray();
        }
    }
}
