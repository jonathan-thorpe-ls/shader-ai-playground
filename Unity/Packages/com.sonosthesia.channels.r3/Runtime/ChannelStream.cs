using System;
using R3;

namespace Sonosthesia.Channels.Reactive
{
    /// <summary>
    /// One stream of a channel, in the 1.x shape (Design §13): its identity and values, and three
    /// observables of its life. Given by <see cref="ChannelObservables.ObserveStreams"/>. The
    /// object is pooled: it describes one stream from its begin until <see cref="Freed"/>, and
    /// another one afterwards, so code must not keep it past that.
    /// <para>
    /// Every observable is hot and has a current state, so the number of subscribers changes
    /// nothing, and a subscriber that arrives late receives what it missed that still matters:
    /// <see cref="Ended"/> gives the reason to a subscriber that arrives after the end,
    /// <see cref="Freed"/> completes at once after the free.
    /// </para>
    /// </summary>
    public sealed class ChannelStream
    {
        internal readonly StreamEvent<ChannelStream> UpdatedEvent = new();
        internal readonly StreamEvent<StreamEndReason> EndedEvent = new();
        internal readonly StreamEvent<Unit> FreedEvent = new();

        public ControlChannel Channel { get; private set; }
        public int Strand { get; private set; } = -1;
        public StreamId Id { get; private set; }
        public StreamId Parent { get; private set; }
        public double BeginTime { get; private set; }

        /// <summary>The stream read in place: phase, built-in values, fields by handle.</summary>
        public StreamView View => new(Channel, Strand);

        /// <summary>The stream's values, by field offset; valid until the channel's next step.</summary>
        public ReadOnlySpan<float> Values => Channel != null && Strand >= 0 ? Channel.Values(Strand) : default;

        /// <summary>True from the begin to the end.</summary>
        public bool IsLive { get; private set; }

        /// <summary>The reason of the end, once it ended; <see cref="StreamEndReason.None"/> before.</summary>
        public StreamEndReason EndReason { get; private set; }

        /// <summary>The stream, once per frame while it lives (after the channel's step); completes at the end.</summary>
        public Observable<ChannelStream> Updated => UpdatedEvent;

        /// <summary>The reason, once, at the end; then completes. Late subscribers get the reason.</summary>
        public Observable<StreamEndReason> Ended => EndedEvent;

        /// <summary>Once, when the stream's tail is over and its strand is freed; then completes.</summary>
        public Observable<Unit> Freed => FreedEvent;

        internal void Begin(ControlChannel channel, int strand)
        {
            UpdatedEvent.Reset();
            EndedEvent.Reset();
            FreedEvent.Reset();
            Channel = channel;
            Strand = strand;
            StreamView view = new(channel, strand);
            Id = view.Id;
            Parent = view.Parent;
            BeginTime = view.BeginTime;
            IsLive = view.IsLive;
            EndReason = StreamEndReason.None;
        }

        internal void Update()
        {
            if (IsLive) UpdatedEvent.Next(this);
        }

        internal void End(StreamEndReason reason)
        {
            if (!IsLive) return;
            IsLive = false;
            EndReason = reason;
            UpdatedEvent.Complete();
            EndedEvent.Complete(true, reason);
        }

        internal void Free()
        {
            if (IsLive) End(StreamEndReason.Reset);
            FreedEvent.Complete(true, Unit.Default);
        }

        /// <summary>Completes everything without a value: the adapter let go of the channel.</summary>
        internal void Abandon()
        {
            IsLive = false;
            UpdatedEvent.Complete();
            EndedEvent.Complete();
            FreedEvent.Complete();
        }

        internal void Clear()
        {
            Channel = null;
            Strand = -1;
            Id = StreamId.None;
            Parent = StreamId.None;
        }

        public override string ToString() => Channel == null ? "no stream" : $"{Channel.Name}[{Strand}] {Id}";
    }
}
