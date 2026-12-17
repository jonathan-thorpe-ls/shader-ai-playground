using System;
using System.Collections.Generic;
using R3;

namespace Sonosthesia.Channels.Reactive
{
    /// <summary>
    /// An observable that a pooled <see cref="ChannelStream"/> owns and reuses for each stream it
    /// is given: <see cref="Next"/> tells the observers, <see cref="Complete"/> ends it (a value
    /// given there is kept, and a subscriber that arrives afterwards receives it and the end), and
    /// <see cref="Reset"/> makes it new for the next stream. R3's own subjects cannot be reset,
    /// so a pool of them would allocate three subjects per stream.
    /// </summary>
    internal sealed class StreamEvent<T> : Observable<T>
    {
        private readonly List<Observer<T>> _observers = new();
        private Observer<T>[] _snapshot = new Observer<T>[4];
        private bool _completed;
        private bool _hasLast;
        private T _last;

        public bool IsCompleted => _completed;
        public int ObserverCount => _observers.Count;

        protected override IDisposable SubscribeCore(Observer<T> observer)
        {
            if (_completed)
            {
                if (_hasLast) observer.OnNext(_last);
                observer.OnCompleted();
                return Disposable.Empty;
            }
            _observers.Add(observer);
            return new Subscription(this, observer);
        }

        public void Next(T value)
        {
            if (_completed) return;
            int count = Snapshot();
            for (int i = 0; i < count; i++)
            {
                _snapshot[i].OnNext(value);
                _snapshot[i] = null;
            }
        }

        /// <summary>Ends the observable, after one last value if <paramref name="hasValue"/>.</summary>
        public void Complete(bool hasValue = false, T value = default)
        {
            if (_completed) return;
            _completed = true;
            _hasLast = hasValue;
            _last = value;
            int count = Snapshot();
            _observers.Clear();
            for (int i = 0; i < count; i++)
            {
                if (hasValue) _snapshot[i].OnNext(value);
                _snapshot[i].OnCompleted();
                _snapshot[i] = null;
            }
        }

        public void Reset()
        {
            _observers.Clear();
            _completed = false;
            _hasLast = false;
            _last = default;
        }

        private int Snapshot()
        {
            int count = _observers.Count;
            if (_snapshot.Length < count)
                _snapshot = new Observer<T>[Math.Max(count, _snapshot.Length * 2)];
            _observers.CopyTo(_snapshot);
            return count;
        }

        private sealed class Subscription : IDisposable
        {
            private StreamEvent<T> _owner;
            private Observer<T> _observer;

            public Subscription(StreamEvent<T> owner, Observer<T> observer)
            {
                _owner = owner;
                _observer = observer;
            }

            public void Dispose()
            {
                _owner?._observers.Remove(_observer);
                _owner = null;
                _observer = null;
            }
        }
    }
}
