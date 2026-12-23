using System;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// What an input that receives on a thread of its own keeps between two reads: a ring made at
    /// set-up, and the receivers called on that thread (<see cref="IMidiThreadInput"/>). When the
    /// ring is full the newest message is dropped and counted; the receivers still have it.
    /// Nothing is allocated by <see cref="Write"/> or <see cref="Read"/>.
    /// </summary>
    public sealed class MidiThreadBuffer
    {
        private readonly object _lock = new();
        private TimedMidiMessage[] _ring;
        private int _head, _count;
        private IMidiReceiver[] _receivers = Array.Empty<IMidiReceiver>();

        public MidiThreadBuffer(int capacity) => _ring = new TimedMidiMessage[Math.Max(1, capacity)];

        public int Capacity => _ring.Length;

        /// <summary>Messages written, those dropped included.</summary>
        public long Received { get; private set; }

        /// <summary>Messages dropped because the ring was full.</summary>
        public long Dropped { get; private set; }

        /// <summary>The receiving thread: keeps the message for the next read, then gives it to the receivers.</summary>
        public void Write(in TimedMidiMessage message)
        {
            lock (_lock)
            {
                Received++;
                if (_count == _ring.Length)
                {
                    Dropped++;
                }
                else
                {
                    _ring[(_head + _count) % _ring.Length] = message;
                    _count++;
                }
            }
            // Outside the lock: a receiver may add or remove one, or take a lock of its own.
            IMidiReceiver[] receivers = _receivers;
            for (int i = 0; i < receivers.Length; i++) receivers[i].Receive(in message);
        }

        /// <summary>Takes the oldest messages, as many as fit; the main thread.</summary>
        public int Read(Span<TimedMidiMessage> destination)
        {
            lock (_lock)
            {
                int n = Math.Min(destination.Length, _count);
                for (int i = 0; i < n; i++)
                {
                    destination[i] = _ring[_head];
                    _head = (_head + 1) % _ring.Length;
                }
                _count -= n;
                return n;
            }
        }

        /// <summary>Forgets what was not read. The counts and the receivers stay.</summary>
        public void Clear()
        {
            lock (_lock) _head = _count = 0;
        }

        /// <summary>Clears the ring and gives it another size, if it has not that one.</summary>
        public void Resize(int capacity)
        {
            lock (_lock)
            {
                _head = _count = 0;
                if (_ring.Length != Math.Max(1, capacity)) _ring = new TimedMidiMessage[Math.Max(1, capacity)];
            }
        }

        public void AddReceiver(IMidiReceiver receiver)
        {
            lock (_lock)
            {
                IMidiReceiver[] next = new IMidiReceiver[_receivers.Length + 1];
                _receivers.CopyTo(next, 0);
                next[^1] = receiver;
                _receivers = next;
            }
        }

        /// <summary>A message already on its way may still reach the receiver once after this returns.</summary>
        public void RemoveReceiver(IMidiReceiver receiver)
        {
            lock (_lock)
            {
                int index = Array.IndexOf(_receivers, receiver);
                if (index < 0) return;
                IMidiReceiver[] next = new IMidiReceiver[_receivers.Length - 1];
                Array.Copy(_receivers, 0, next, 0, index);
                Array.Copy(_receivers, index + 1, next, index, next.Length - index);
                _receivers = next;
            }
        }
    }
}
