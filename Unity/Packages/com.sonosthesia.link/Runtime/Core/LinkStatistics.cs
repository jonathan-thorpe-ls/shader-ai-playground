using System;

namespace Sonosthesia.Link
{
    /// <summary>The median, 99th percentile and worst of samples in microseconds (plan rule 8).</summary>
    public struct LinkDelaySummary
    {
        public int Count;
        public long Median, P99, Worst;

        public LinkMeasure ToMeasure()
        {
            static int Clamp(long v) => (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, v));
            return new LinkMeasure { Count = (uint)Count, Median = Clamp(Median), P99 = Clamp(P99), Worst = Clamp(Worst) };
        }

        public override string ToString() =>
            Count == 0 ? "no sample" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.00} / {1:0.00} / {2:0.00} ms over {3}", Median / 1000.0, P99 / 1000.0, Worst / 1000.0, Count);
    }

    /// <summary>
    /// The samples of one delay since the last report, in a ring made once. One thread adds,
    /// another summarises; a lock keeps them apart, and neither allocates.
    /// </summary>
    public sealed class LinkDelaySamples
    {
        private readonly long[] _samples;
        private readonly long[] _scratch;
        private int _next, _count;
        private readonly object _lock = new();

        public LinkDelaySamples(int capacity = 4096)
        {
            _samples = new long[Math.Max(1, capacity)];
            _scratch = new long[_samples.Length];
        }

        /// <summary>Samples added since the object was made.</summary>
        public long Total { get; private set; }

        public void Add(long microseconds)
        {
            lock (_lock)
            {
                _samples[_next] = microseconds;
                _next = (_next + 1) % _samples.Length;
                if (_count < _samples.Length) _count++;
                Total++;
            }
        }

        /// <summary>The summary of the samples held; with <paramref name="clear"/>, they are dropped after.</summary>
        public LinkDelaySummary Summarise(bool clear)
        {
            int n;
            lock (_lock)
            {
                n = _count;
                Array.Copy(_samples, _scratch, _samples.Length);
                if (clear)
                {
                    _count = 0;
                    _next = 0;
                }
            }
            if (n == 0) return default;
            // The samples held are the first n of the ring when it has not wrapped, every one
            // otherwise: in both cases the first n of the copy.
            Array.Sort(_scratch, 0, n);
            return new LinkDelaySummary { Count = n, Median = _scratch[Rank(0.5, n)], P99 = _scratch[Rank(0.99, n)], Worst = _scratch[n - 1] };
        }

        private static int Rank(double p, int n) => Math.Min(n - 1, Math.Max(1, (int)Math.Ceiling(p * n)) - 1);
    }
}
