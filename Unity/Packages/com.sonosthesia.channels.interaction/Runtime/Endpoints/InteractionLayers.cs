using System;
using UnityEngine;

namespace Sonosthesia.Channels.Interaction
{
    /// <summary>
    /// The layers of an endpoint (Design §10.2, plan D3): a 32-bit mask of this section's own,
    /// with no XR Interaction Toolkit or physics type. Two endpoints may interact when their
    /// layers intersect (and their domains agree, <see cref="InteractionEndpoints.CanInteract(string, InteractionLayers, string, InteractionLayers)"/>).
    /// The names of the layers are in an <see cref="InteractionLayerSettings"/> asset, which only
    /// the Editor reads, for the mask's drawer.
    /// </summary>
    [Serializable]
    public struct InteractionLayers : IEquatable<InteractionLayers>
    {
        public const int Count = 32;

        [SerializeField] private int mask;

        public InteractionLayers(int mask) => this.mask = mask;

        public int Mask => mask;

        public static InteractionLayers Everything => new(~0);
        public static InteractionLayers Nothing => new(0);

        /// <summary>The mask of one layer, 0 to 31.</summary>
        public static InteractionLayers Layer(int index) =>
            index is >= 0 and < Count ? new InteractionLayers(1 << index) : Nothing;

        public bool Contains(int index) => index is >= 0 and < Count && (mask & (1 << index)) != 0;
        public bool Intersects(InteractionLayers other) => (mask & other.mask) != 0;
        public InteractionLayers With(int index) => new(mask | Layer(index).mask);
        public bool IsNothing => mask == 0;

        public bool Equals(InteractionLayers other) => mask == other.mask;
        public override bool Equals(object obj) => obj is InteractionLayers other && Equals(other);
        public override int GetHashCode() => mask;
        public static bool operator ==(InteractionLayers a, InteractionLayers b) => a.mask == b.mask;
        public static bool operator !=(InteractionLayers a, InteractionLayers b) => a.mask != b.mask;
        public static InteractionLayers operator |(InteractionLayers a, InteractionLayers b) => new(a.mask | b.mask);

        public override string ToString() => mask switch
        {
            0 => "Nothing",
            ~0 => "Everything",
            _ => $"0x{mask:X8}"
        };
    }
}
