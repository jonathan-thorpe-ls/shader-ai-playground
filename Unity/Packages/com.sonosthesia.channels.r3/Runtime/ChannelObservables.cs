using System;
using System.Collections.Generic;
using R3;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.Channels.Reactive
{
    /// <summary>
    /// A channel as an observable of streams, and a writer fed by observables (Design §13, plan
    /// §5.1): the optional R3 adapter. It is for the edge (gesture logic, one-off rules in time):
    /// R3 allocates per subscription and per operator, so it is never in the path of a channel's
    /// step, and no other channels package depends on it.
    /// </summary>
    public static class ChannelObservables
    {
        /// <summary>
        /// The streams of a channel: those in flight first, at the subscription, then each new one
        /// at its begin (from the channel's step). Every subscriber of a channel shares one
        /// listener and one set of pooled <see cref="ChannelStream"/>s; the last subscription
        /// disposed removes the listener.
        /// </summary>
        public static Observable<ChannelStream> ObserveStreams(this ControlChannel channel) =>
            channel == null ? Observable.Empty<ChannelStream>() : new StreamsObservable(channel);

        /// <summary>
        /// Writes a stream for each inner observable of <paramref name="streams"/>: it begins when
        /// the inner observable arrives, <paramref name="write"/> sets its fields for each value,
        /// and it ends (<see cref="StreamEndReason.Released"/>) when the inner observable completes,
        /// or with <see cref="StreamEndReason.Killed"/> when it fails. Disposing the result ends the
        /// streams still live with <see cref="StreamEndReason.SourceLost"/>.
        /// </summary>
        public static IDisposable WriteStreams<T>(this ControlChannel channel, Observable<Observable<T>> streams,
            ChannelValueWriter<T> write)
        {
            if (channel == null || streams == null || write == null) return Disposable.Empty;
            return new ObservableStreamWriter<T>(channel, streams, write);
        }

        /// <summary>Writes each value of each inner observable into one float field, named once here.</summary>
        public static IDisposable WriteStreams(this ControlChannel channel, Observable<Observable<float>> streams, string field)
        {
            if (channel == null) return Disposable.Empty;
            ChannelFieldHandle handle = channel.Schema.TryGetHandle(field, ChannelFieldType.Float, out ChannelFieldHandle found) ? found : default;
            return WriteStreams(channel, streams, (in ChannelWriter writer, StreamId id, float value) => writer.Set(id, handle, value));
        }

        private sealed class StreamsObservable : Observable<ChannelStream>
        {
            private readonly ControlChannel _channel;

            public StreamsObservable(ControlChannel channel) => _channel = channel;

            protected override IDisposable SubscribeCore(Observer<ChannelStream> observer) =>
                ChannelStreamSource.Subscribe(_channel, observer);
        }
    }

    /// <summary>Sets the fields of a stream from one value of its inner observable.</summary>
    public delegate void ChannelValueWriter<in T>(in ChannelWriter writer, StreamId id, T value);

    /// <summary>
    /// The listener behind <see cref="ChannelObservables.ObserveStreams"/>: one per channel while
    /// it has subscribers. It reads the table and keeps no life-cycle state of its own beyond
    /// the stream object it gave each strand; it follows a table that grows.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal sealed class ChannelStreamSource : IChannelListener
    {
        // Kept at Play: a source leaves with its last observer.
        private static readonly Dictionary<ControlChannel, ChannelStreamSource> s_sources = new();

        private readonly ControlChannel _channel;
        private readonly List<Observer<ChannelStream>> _observers = new();
        private Observer<ChannelStream>[] _snapshot = new Observer<ChannelStream>[4];
        private readonly Stack<ChannelStream> _pool = new();
        private ChannelStream[] _byStrand = Array.Empty<ChannelStream>();

        /// <summary>Channels with a source now; for tests.</summary>
        internal static int ActiveCount => s_sources.Count;

        private ChannelStreamSource(ControlChannel channel)
        {
            _channel = channel;
            Grow(channel.Capacity);
            channel.AddListener(this);
            // Take up the streams in flight (Design invariant 6).
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                int strand = active[i];
                ChannelStream stream = Rent();
                stream.Begin(channel, strand);
                _byStrand[strand] = stream;
                StreamView view = new(channel, strand);
                if (view.IsReleased) stream.End(view.EndReason);
            }
        }

        public static IDisposable Subscribe(ControlChannel channel, Observer<ChannelStream> observer)
        {
            if (!s_sources.TryGetValue(channel, out ChannelStreamSource source))
            {
                source = new ChannelStreamSource(channel);
                s_sources.Add(channel, source);
            }
            // The streams in flight first, in strand order.
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
            {
                ChannelStream stream = source._byStrand[active[i]];
                if (stream != null) observer.OnNext(stream);
            }
            source._observers.Add(observer);
            return new Subscription(source, observer);
        }

        private void Unsubscribe(Observer<ChannelStream> observer)
        {
            _observers.Remove(observer);
            if (_observers.Count > 0) return;
            _channel.RemoveListener(this);
            s_sources.Remove(_channel);
            for (int strand = 0; strand < _byStrand.Length; strand++)
            {
                ChannelStream stream = _byStrand[strand];
                if (stream == null) continue;
                stream.Abandon();
                _byStrand[strand] = null;
            }
        }

        private ChannelStream Rent() => _pool.Count > 0 ? _pool.Pop() : new ChannelStream();

        private void Grow(int capacity)
        {
            if (_byStrand.Length < capacity)
                Array.Resize(ref _byStrand, capacity);
        }

        public void OnCapacityChanged(ControlChannel channel, int capacity) => Grow(capacity);

        public void OnBegin(ControlChannel channel, int strand)
        {
            ChannelStream stream = Rent();
            stream.Begin(channel, strand);
            _byStrand[strand] = stream;
            int count = _observers.Count;
            if (_snapshot.Length < count)
                _snapshot = new Observer<ChannelStream>[Math.Max(count, _snapshot.Length * 2)];
            _observers.CopyTo(_snapshot);
            for (int i = 0; i < count; i++)
            {
                _snapshot[i].OnNext(stream);
                _snapshot[i] = null;
            }
        }

        public void OnEnd(ControlChannel channel, int strand, StreamEndReason reason) => _byStrand[strand]?.End(reason);

        public void OnFree(ControlChannel channel, int strand)
        {
            ChannelStream stream = _byStrand[strand];
            if (stream == null) return;
            _byStrand[strand] = null;
            stream.Free();
            stream.Clear();
            _pool.Push(stream);
        }

        public void OnStepped(ControlChannel channel)
        {
            ReadOnlySpan<int> active = channel.ActiveStrands;
            for (int i = 0; i < active.Length; i++)
                _byStrand[active[i]]?.Update();
        }

        private sealed class Subscription : IDisposable
        {
            private ChannelStreamSource _source;
            private Observer<ChannelStream> _observer;

            public Subscription(ChannelStreamSource source, Observer<ChannelStream> observer)
            {
                _source = source;
                _observer = observer;
            }

            public void Dispose()
            {
                _source?.Unsubscribe(_observer);
                _source = null;
                _observer = null;
            }
        }
    }

    /// <summary>The writer behind <see cref="ChannelObservables.WriteStreams{T}"/>: the owner of its streams.</summary>
    internal sealed class ObservableStreamWriter<T> : IDisposable
    {
        private readonly ChannelWriter _writer;
        private readonly ChannelValueWriter<T> _write;
        private readonly List<InnerObserver> _inner = new();
        private IDisposable _outer;
        private bool _disposed;

        /// <summary>Inner observables not yet completed; for tests.</summary>
        public int Live => _inner.Count;

        public ObservableStreamWriter(ControlChannel channel, Observable<Observable<T>> streams, ChannelValueWriter<T> write)
        {
            _writer = channel.CreateWriter(this);
            _write = write;
            _outer = streams.Subscribe(Begin);
        }

        private void Begin(Observable<T> inner)
        {
            if (_disposed || inner == null) return;
            InnerObserver observer = new(this, _writer.Begin());
            IDisposable subscription = inner.Subscribe(observer.OnNext, observer.OnCompleted);
            if (observer.Completed)
            {
                subscription.Dispose();
                return;
            }
            observer.Subscription = subscription;
            _inner.Add(observer);
        }

        private sealed class InnerObserver
        {
            private readonly ObservableStreamWriter<T> _owner;
            private readonly StreamId _id;
            public IDisposable Subscription;
            public bool Completed;

            public InnerObserver(ObservableStreamWriter<T> owner, StreamId id)
            {
                _owner = owner;
                _id = id;
            }

            public void OnNext(T value)
            {
                if (!_owner._disposed && !Completed) _owner._write(_owner._writer, _id, value);
            }

            public void OnCompleted(Result result)
            {
                if (Completed || _owner._disposed) return;
                Completed = true;
                _owner._writer.End(_id, result.IsFailure ? StreamEndReason.Killed : StreamEndReason.Released);
                _owner._inner.Remove(this);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _outer?.Dispose();
            _outer = null;
            foreach (InnerObserver inner in _inner)
                inner.Subscription?.Dispose();
            _inner.Clear();
            _writer.Release(StreamEndReason.SourceLost);
        }
    }
}
