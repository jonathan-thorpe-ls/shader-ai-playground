namespace Sonosthesia.Channels
{
    /// <summary>
    /// A seeded generator for the operations that choose (<see cref="ChannelAdmit"/>,
    /// <see cref="ChannelSplit"/>): SplitMix64 (Steele, Lea and Flood, 2014), a struct with no
    /// allocation, the same sequence for the same seed on every platform.
    /// </summary>
    internal struct ChannelRandom
    {
        private ulong _state;

        public ChannelRandom(int seed) => _state = unchecked((ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL);

        public ulong Next()
        {
            unchecked
            {
                ulong z = _state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>A number in [0, 1).</summary>
        public double NextDouble() => (Next() >> 11) * (1.0 / 9007199254740992.0);

        /// <summary>A whole number in [0, count).</summary>
        public int Range(int count)
        {
            int value = (int)(NextDouble() * count);
            return value < count ? value : count - 1;
        }
    }
}
