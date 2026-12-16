using System;

namespace Sonosthesia.Channels
{
    /// <summary>
    /// The identifier of a stream: a serial number issued at <c>Begin</c> and never issued again
    /// in the process, across every channel (1.x defect 5). <see cref="None"/> is 0.
    /// </summary>
    public readonly struct StreamId : IEquatable<StreamId>, IComparable<StreamId>
    {
        public readonly long Value;

        public StreamId(long value) => Value = value;

        public static StreamId None => default;
        public bool IsValid => Value > 0;

        public bool Equals(StreamId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is StreamId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(StreamId other) => Value.CompareTo(other.Value);
        public static bool operator ==(StreamId a, StreamId b) => a.Value == b.Value;
        public static bool operator !=(StreamId a, StreamId b) => a.Value != b.Value;
        public override string ToString() => IsValid ? $"#{Value}" : "-";
    }

    /// <summary>The phase of a strand (Design §5.1). Only <see cref="ControlChannel.Step"/> changes it.</summary>
    public enum StrandPhase : byte
    {
        Free,
        Live,
        Released
    }

    /// <summary>Why a stream ended (Design §5.1).</summary>
    public enum StreamEndReason : byte
    {
        None,
        /// <summary>The source ended the stream normally.</summary>
        Released,
        /// <summary>Something else ended it: a kill zone, code.</summary>
        Killed,
        /// <summary>A gate that was open at the begin closed (Phase 3).</summary>
        Gated,
        /// <summary>The source's own limit on the length of a stream.</summary>
        TimedOut,
        /// <summary>The channel gave the strand to a newer stream.</summary>
        Stolen,
        /// <summary>The source was disabled or destroyed.</summary>
        SourceLost,
        /// <summary>The channel or its hub was cleared.</summary>
        Reset
    }

    /// <summary>What a channel does with a begin when every strand is live at the maximum (Design §5.2).</summary>
    public enum ChannelFullPolicy : byte
    {
        /// <summary>The begin is refused and counted (1.x <i>Block</i>).</summary>
        Refuse,
        /// <summary>The live stream that began first ends with <see cref="StreamEndReason.Stolen"/> (1.x <i>Switch</i>).</summary>
        StealOldest,
        /// <summary>The live stream with the lowest value of the ranking field is stolen (the quietest note).</summary>
        StealLowest
    }

    /// <summary>The built-in values of a stream, which are not fields and cost no storage (Design §4.1).</summary>
    public enum StreamBuiltIn : byte
    {
        /// <summary>1 while live.</summary>
        Gate,
        /// <summary>1 while live or released.</summary>
        Active,
        /// <summary>Seconds since the begin.</summary>
        Age,
        /// <summary>Seconds since the end, 0 before.</summary>
        Release
    }

    /// <summary>
    /// The state of one strand. Read through <see cref="ControlChannel.Strands"/>; only the
    /// channel writes it.
    /// </summary>
    public struct StrandState
    {
        public StreamId Id { get; internal set; }
        /// <summary>The stream this one was derived from (an operation's input), or none.</summary>
        public StreamId Parent { get; internal set; }
        public StrandPhase Phase { get; internal set; }
        public double BeginTime { get; internal set; }
        /// <summary>The time of the end; meaningful while <see cref="Phase"/> is <see cref="StrandPhase.Released"/>.</summary>
        public double EndTime { get; internal set; }
        public StreamEndReason EndReason { get; internal set; }
        /// <summary>Raised each time the strand is given a new stream.</summary>
        public int Generation { get; internal set; }

        internal int Owner;
        internal double TailOverride;
        internal long BeginOrder;
        internal long ReleaseOrder;
        internal bool EndQueued;

        public bool InUse => Phase != StrandPhase.Free;
    }

    /// <summary>A begin or an end of the current frame, at its time.</summary>
    public readonly struct StrandEvent
    {
        public readonly int Strand;
        public readonly StreamId Id;
        /// <summary>The absolute time of the event on the hub's clock.</summary>
        public readonly double Time;
        /// <summary><see cref="StreamEndReason.None"/> for a begin.</summary>
        public readonly StreamEndReason Reason;

        public StrandEvent(int strand, StreamId id, double time, StreamEndReason reason)
        {
            Strand = strand;
            Id = id;
            Time = time;
            Reason = reason;
        }

        public override string ToString() =>
            Reason == StreamEndReason.None ? $"begin {Id} on {Strand} at {Time:0.####}" : $"end {Id} on {Strand} at {Time:0.####} ({Reason})";
    }

    /// <summary>What a channel counts (Design §5.3). Nothing is lost silently.</summary>
    public struct ChannelCounters
    {
        public long Begun;
        public long Ended;
        /// <summary>Begins refused by the policy at the maximum.</summary>
        public long Refused;
        public long Stolen;
        /// <summary>Released strands taken at the maximum before their tail was over.</summary>
        public long TailsCut;
        /// <summary>The number of times the table grew.</summary>
        public long Grown;
        /// <summary>Writes to a fixed field after the frame of the begin, ignored.</summary>
        public long FixedWritesIgnored;
        /// <summary>Begins dropped because the pending list was at the maximum.</summary>
        public long Dropped;
        /// <summary>The most strands in use at once.</summary>
        public int PeakInUse;

        public static ChannelCounters operator -(ChannelCounters a, ChannelCounters b) => new()
        {
            Begun = a.Begun - b.Begun,
            Ended = a.Ended - b.Ended,
            Refused = a.Refused - b.Refused,
            Stolen = a.Stolen - b.Stolen,
            TailsCut = a.TailsCut - b.TailsCut,
            Grown = a.Grown - b.Grown,
            FixedWritesIgnored = a.FixedWritesIgnored - b.FixedWritesIgnored,
            Dropped = a.Dropped - b.Dropped,
            PeakInUse = a.PeakInUse,
        };

        public override string ToString() =>
            $"begun {Begun}, ended {Ended}, refused {Refused}, stolen {Stolen}, tails cut {TailsCut}, " +
            $"grown {Grown}, fixed writes ignored {FixedWritesIgnored}, dropped {Dropped}, peak {PeakInUse}";
    }

    /// <summary>How a channel is set up: its strands, its rule at the maximum, its tail.</summary>
    [Serializable]
    public struct ChannelSettings
    {
        public const int DefaultInitialStrands = 16;
        public const int DefaultMaximumStrands = 1024;
        /// <summary>The most strands a channel may have (Design §4.3).</summary>
        public const int StrandLimit = 65_536;

        public int InitialStrands;
        public int MaximumStrands;
        public ChannelFullPolicy WhenFull;
        /// <summary>The float field <see cref="ChannelFullPolicy.StealLowest"/> ranks by.</summary>
        public string RankingField;
        /// <summary>Seconds a strand stays released after its end.</summary>
        public double Tail;

        public ChannelSettings(int initialStrands, int maximumStrands,
            ChannelFullPolicy whenFull = ChannelFullPolicy.Refuse, string rankingField = null, double tail = 0)
        {
            InitialStrands = initialStrands;
            MaximumStrands = maximumStrands;
            WhenFull = whenFull;
            RankingField = rankingField;
            Tail = tail;
        }

        public static ChannelSettings Default => new(DefaultInitialStrands, DefaultMaximumStrands);

        public ChannelSettings WithTail(double tail)
        {
            ChannelSettings copy = this;
            copy.Tail = tail;
            return copy;
        }

        /// <summary>The settings with each value brought into its range.</summary>
        public ChannelSettings Sanitised()
        {
            ChannelSettings copy = this;
            copy.MaximumStrands = Math.Clamp(MaximumStrands <= 0 ? DefaultMaximumStrands : MaximumStrands, 1, StrandLimit);
            copy.InitialStrands = Math.Clamp(InitialStrands <= 0 ? DefaultInitialStrands : InitialStrands, 1, copy.MaximumStrands);
            copy.Tail = double.IsNaN(Tail) || Tail < 0 ? 0 : Tail;
            return copy;
        }
    }

    /// <summary>The time on which commands are stamped: a hub's clock, or a manual one in tests.</summary>
    public interface IChannelClock
    {
        double Now { get; }
    }

    /// <summary>A clock set by hand. The default clock of a channel made without one.</summary>
    public sealed class ManualChannelClock : IChannelClock
    {
        public double Now { get; set; }

        public ManualChannelClock(double now = 0) => Now = now;
    }
}
