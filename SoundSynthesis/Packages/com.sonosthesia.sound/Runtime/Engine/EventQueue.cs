// SPDX-License-Identifier: MIT

namespace Sonosthesia.Sound.Engine
{
    /// <summary>
    /// Fixed-capacity queue of events ordered by time; events with equal times keep their arrival
    /// order. Storage is owned by the caller. On overflow the event is dropped and counted.
    /// </summary>
    public unsafe struct EventQueue
    {
        public const int Capacity = 256;

        SynthEvent* _items;
        int _head;
        int _count;
        long _dropped;

        public int Count => _count;
        public long Dropped => _dropped;

        public void Init(SynthEvent* storage)
        {
            _items = storage;
            Clear();
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        /// <summary>False when the queue is full; the event is then dropped and counted.</summary>
        public bool Push(in SynthEvent e)
        {
            if (_count == Capacity)
            {
                _dropped++;
                return false;
            }
            if (_head + _count == Capacity)
            {
                for (int i = 0; i < _count; i++) _items[i] = _items[_head + i];
                _head = 0;
            }
            int end = _head + _count;
            int position = end;
            while (position > _head && _items[position - 1].time > e.time) position--;
            for (int i = end; i > position; i--) _items[i] = _items[i - 1];
            _items[position] = e;
            _count++;
            return true;
        }

        /// <summary>Time of the earliest event; long.MaxValue when empty.</summary>
        public long NextTime => _count > 0 ? _items[_head].time : long.MaxValue;

        public bool TryPopDue(long frame, out SynthEvent e)
        {
            if (_count > 0 && _items[_head].time <= frame)
            {
                e = _items[_head++];
                _count--;
                if (_count == 0) _head = 0;
                return true;
            }
            e = default;
            return false;
        }
    }
}
