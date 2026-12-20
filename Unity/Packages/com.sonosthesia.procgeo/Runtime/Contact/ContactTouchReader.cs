using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Reads a <see cref="ContactStage"/>'s touch records back to the CPU and tells listeners of the
    /// touches that began, changed and ended (Reactive Geometry Phase 9, plan §5.4). One
    /// asynchronous request per frame that steps, queued after the frame's steps on the stage's own
    /// command buffer, into one of <see cref="RingSize"/> native arrays, and only while at least one
    /// listener is registered: with none nothing is read back. Never waits; allocates nothing once
    /// its arrays exist. Snapshots arrive in the order they were asked for, one to three frames
    /// later (spike S1: two at 60 and 120 frames a second on Metal), before <c>Update</c>.
    /// </summary>
    public sealed class ContactTouchReader : IDisposable
    {
        public const int RingSize = 4;
        /// <summary>Frames that stepped kept in the time table, which dates a strike by its step.</summary>
        public const int TimeTableFrames = 64;

        private readonly ContactStage _stage;
        private readonly GraphicsBuffer _touches;
        private readonly int _capacity;
        private readonly List<IContactTouchListener> _listeners = new();
        private readonly Action<AsyncGPUReadbackRequest> _callback;
        private NativeArray<ContactStage.TouchRecord>[] _ring;
        private readonly bool[] _busy = new bool[RingSize];

        // Requests in flight, first in first out (they arrive in the order asked).
        private readonly int[] _pendingArray = new int[RingSize];
        private readonly int[] _pendingGeneration = new int[RingSize];
        private readonly int[] _pendingFrame = new int[RingSize];
        private readonly double[] _pendingRealtime = new double[RingSize];
        private readonly double[] _pendingGameTime = new double[RingSize];
        private double _deliveryLag;
        private readonly double[] _pendingTime = new double[RingSize];
        private int _pendingHead;
        private int _pendingCount;
        private int _generation;

        // The time table: per frame that stepped, its first step, its steps, the host's time at its
        // end and the step's length.
        private readonly uint[] _tableFirst = new uint[TimeTableFrames];
        private readonly int[] _tableSteps = new int[TimeTableFrames];
        private readonly double[] _tableEnd = new double[TimeTableFrames];
        private readonly float[] _tableDelta = new float[TimeTableFrames];
        private int _tableNext;
        private int _tableCount;

        private readonly uint[] _last;
        private readonly bool[] _open;
        private readonly ContactTouch[] _touch;
        // After the listeners go from none to one: strikes at or before this step were made while
        // nobody listened and are taken as seen; -1 when there is no such step.
        private long _baselineStep = -1;
        private bool _baselinePending;

        private bool _delivering;
        private bool _listenersRemoved;
        private bool _disposed;

        private long _requested, _received, _skipped, _discarded, _failed, _begun, _ended, _lost;
        private int _lastAgeFrames, _largestAgeFrames;
        private double _lastAgeMilliseconds, _largestAgeMilliseconds;

        internal ContactTouchReader(ContactStage stage, GraphicsBuffer touches, int capacity)
        {
            _stage = stage;
            _touches = touches;
            _capacity = capacity;
            _last = new uint[capacity];
            _open = new bool[capacity];
            _touch = new ContactTouch[capacity];
            _callback = OnArrived;
        }

        public int ListenerCount => _listeners.Count;
        /// <summary>Snapshots asked for and not yet arrived.</summary>
        public int InFlight => _pendingCount;
        /// <summary>Whether the native arrays exist (they are made at the first listener).</summary>
        public bool HasArrays => _ring != null;

        public ContactTouchCounters Counters => new(_requested, _received, _skipped, _discarded, _failed,
            _begun, _ended, _lost, _lastAgeFrames, _lastAgeMilliseconds, _largestAgeFrames, _largestAgeMilliseconds);

        /// <summary>
        /// Starts telling <paramref name="listener"/> of touches. When it is the first, reading
        /// starts: strikes made before are not reported.
        /// </summary>
        public void AddListener(IContactTouchListener listener)
        {
            if (listener == null) throw new ArgumentNullException(nameof(listener));
            if (_disposed || _listeners.Contains(listener)) return;
            if (ActiveListeners() == 0)
            {
                _baselinePending = true;
                _baselineStep = LastStep();
            }
            _listeners.Add(listener);
        }

        public void RemoveListener(IContactTouchListener listener)
        {
            int index = _listeners.IndexOf(listener);
            if (index < 0) return;
            if (_delivering)
            {
                _listeners[index] = null;
                _listenersRemoved = true;
            }
            else
            {
                _listeners.RemoveAt(index);
            }
            // With nobody listening, the touches still open are forgotten, without events.
            if (ActiveListeners() == 0)
                Array.Clear(_open, 0, _capacity);
        }

        private int ActiveListeners()
        {
            int count = 0;
            for (int i = 0; i < _listeners.Count; i++)
                if (_listeners[i] != null) count++;
            return count;
        }

        /// <summary>
        /// Called by the stage after a frame's steps: keeps the frame in the time table and, while
        /// someone listens, queues a request for the touch records on <paramref name="command"/>.
        /// </summary>
        internal void RecordFrame(CommandBuffer command, in SimulationStageContext context)
        {
            if (_disposed || context.StepsInFrame <= 0) return;
            int entry = _tableNext;
            _tableFirst[entry] = context.Step + 1u - (uint)context.StepsInFrame;
            _tableSteps[entry] = context.StepsInFrame;
            _tableEnd[entry] = context.Time;
            _tableDelta[entry] = context.FixedDeltaTime;
            _tableNext = (_tableNext + 1) % TimeTableFrames;
            _tableCount = Math.Min(_tableCount + 1, TimeTableFrames);

            if (ActiveListeners() == 0) return;
            EnsureRing();
            int free = -1;
            for (int i = 0; i < RingSize; i++)
            {
                if (!_busy[i])
                {
                    free = i;
                    break;
                }
            }
            if (free < 0 || _pendingCount == RingSize)
            {
                _skipped++;
                return;
            }
            _busy[free] = true;
            int slot = (_pendingHead + _pendingCount) % RingSize;
            _pendingArray[slot] = free;
            _pendingGeneration[slot] = _generation;
            _pendingFrame[slot] = Time.frameCount;
            _pendingRealtime[slot] = Time.realtimeSinceStartupAsDouble;
            _pendingGameTime[slot] = Time.timeAsDouble;
            _pendingTime[slot] = context.Time;
            _pendingCount++;
            command.RequestAsyncReadbackIntoNativeArray(ref _ring[free], _touches, _callback);
            _requested++;
        }

        /// <summary>
        /// The simulation was reset: every open touch ends (reason <see cref="ContactTouchEnd.Reset"/>),
        /// the snapshots in flight are dropped when they arrive, and the time table is cleared.
        /// </summary>
        internal void Reset()
        {
            if (_disposed) return;
            EndAll(0, _capacity);
            Array.Clear(_last, 0, _capacity);
            _generation++;
            _tableCount = 0;
            _tableNext = 0;
            _baselinePending = false;
            _baselineStep = -1;
        }

        /// <summary>
        /// Slots [<paramref name="first"/>, + <paramref name="count"/>) were set again or freed: their
        /// open touches end (<see cref="ContactTouchEnd.Reset"/>), and the snapshots in flight, taken
        /// before, are dropped (the other slots' touches come with the next one).
        /// </summary>
        internal void ResetSlots(int first, int count)
        {
            if (_disposed) return;
            first = Mathf.Clamp(first, 0, _capacity);
            count = Mathf.Clamp(count, 0, _capacity - first);
            EndAll(first, count);
            Array.Clear(_last, first, count);
            _generation++;
        }

        private void EnsureRing()
        {
            if (_ring != null) return;
            _ring = new NativeArray<ContactStage.TouchRecord>[RingSize];
            for (int i = 0; i < RingSize; i++)
                _ring[i] = new NativeArray<ContactStage.TouchRecord>(_capacity, Allocator.Persistent);
        }

        private void OnArrived(AsyncGPUReadbackRequest request)
        {
            if (_pendingCount == 0) return;
            int slot = _pendingHead;
            _pendingHead = (_pendingHead + 1) % RingSize;
            _pendingCount--;
            int array = _pendingArray[slot];
            _busy[array] = false;
            if (_disposed)
            {
                if (_ring != null && _ring[array].IsCreated)
                    _ring[array].Dispose();
                return;
            }
            if (request.hasError)
            {
                _failed++;
                return;
            }
            if (_pendingGeneration[slot] != _generation)
            {
                _discarded++;
                return;
            }
            _received++;
            _lastAgeFrames = Time.frameCount - _pendingFrame[slot];
            _lastAgeMilliseconds = (Time.realtimeSinceStartupAsDouble - _pendingRealtime[slot]) * 1000.0;
            _largestAgeFrames = Math.Max(_largestAgeFrames, _lastAgeFrames);
            _largestAgeMilliseconds = Math.Max(_largestAgeMilliseconds, _lastAgeMilliseconds);
            _deliveryLag = Math.Max(0.0, Time.timeAsDouble - _pendingGameTime[slot]);
            Decode(_ring[array], _pendingTime[slot]);
        }

        private void Decode(NativeArray<ContactStage.TouchRecord> records, double snapshotTime)
        {
            bool baseline = _baselinePending;
            _baselinePending = false;
            bool listening = ActiveListeners() > 0;
            _delivering = true;
            try
            {
                for (int slot = 0; slot < _capacity; slot++)
                {
                    ContactStage.TouchRecord record = records[slot];
                    uint last = _last[slot];
                    if (record.Sequence < last)
                    {
                        // The slot was reset since the last snapshot.
                        if (_open[slot]) End(slot, ContactTouchEnd.Reset);
                        last = 0;
                    }
                    if (record.Sequence > last)
                    {
                        bool before = baseline && _baselineStep >= 0 && record.StrikeStep <= _baselineStep;
                        if (!listening || before)
                        {
                            _open[slot] = false;
                        }
                        else
                        {
                            if (_open[slot]) End(slot, ContactTouchEnd.Lost);
                            if (!baseline && record.Sequence - last > 1u)
                                _lost += record.Sequence - last - 1u;
                            Fill(slot, record, snapshotTime);
                            _open[slot] = true;
                            _begun++;
                            for (int i = 0; i < _listeners.Count; i++)
                                _listeners[i]?.TouchBegan(in _touch[slot]);
                            if (record.State == ContactTouchState.Clear)
                                End(slot, ContactTouchEnd.Clear);
                        }
                    }
                    else if (_open[slot])
                    {
                        Now(slot, record, snapshotTime);
                        if (record.State == ContactTouchState.Clear)
                        {
                            End(slot, ContactTouchEnd.Clear);
                        }
                        else
                        {
                            for (int i = 0; i < _listeners.Count; i++)
                                _listeners[i]?.TouchChanged(in _touch[slot]);
                        }
                    }
                    _last[slot] = record.Sequence;
                }
            }
            finally
            {
                _delivering = false;
                CompactListeners();
            }
        }

        private void End(int slot, ContactTouchEnd reason)
        {
            _open[slot] = false;
            _ended++;
            if (reason != ContactTouchEnd.Clear)
                _touch[slot].State = ContactTouchState.Clear;
            bool wasDelivering = _delivering;
            _delivering = true;
            try
            {
                for (int i = 0; i < _listeners.Count; i++)
                    _listeners[i]?.TouchEnded(in _touch[slot], reason);
            }
            finally
            {
                _delivering = wasDelivering;
                if (!wasDelivering) CompactListeners();
            }
        }

        private void EndAll(int first, int count)
        {
            for (int slot = first; slot < first + count; slot++)
                if (_open[slot]) End(slot, ContactTouchEnd.Reset);
        }

        private void CompactListeners()
        {
            if (!_listenersRemoved) return;
            _listenersRemoved = false;
            for (int i = _listeners.Count - 1; i >= 0; i--)
                if (_listeners[i] == null) _listeners.RemoveAt(i);
        }

        private void Fill(int slot, in ContactStage.TouchRecord record, double snapshotTime)
        {
            ContactStage.SphereProperties properties = _stage.GetSphere(slot);
            ref ContactTouch touch = ref _touch[slot];
            touch.Slot = slot;
            touch.Group = _stage.GroupOf(slot, out touch.IndexInGroup);
            touch.Sequence = record.Sequence;
            touch.Kind = properties.Kind;
            touch.Radius = properties.Radius;
            touch.Mass = properties.Mass;
            touch.Softness = properties.Softness;
            touch.Bounciness = properties.Bounciness;
            touch.Colour = new Color(properties.Colour.x, properties.Colour.y, properties.Colour.z, 1f);
            touch.Glow = properties.Glow;
            touch.StrikeStep = record.StrikeStep;
            touch.StrikeTime = TimeOfStep(record.StrikeStep);
            touch.Triangle = record.Triangle;
            touch.Point = record.Position;
            touch.Normal = record.Normal;
            touch.RestPoint = record.RestPosition;
            touch.ApproachSpeed = record.ApproachSpeed;
            touch.GrazeSpeed = record.GrazeSpeed;
            touch.SurfaceSpeed = record.SurfaceSpeed;
            touch.Impulse = record.Impulse;
            touch.ContactTime = record.ContactTime;
            Now(slot, record, snapshotTime);
        }

        private void Now(int slot, in ContactStage.TouchRecord record, double snapshotTime)
        {
            ref ContactTouch touch = ref _touch[slot];
            touch.State = record.State;
            touch.Depth = record.Depth;
            touch.SlideSpeed = record.SlideSpeed;
            touch.PartSpeed = record.PartSpeed;
            touch.Age = snapshotTime - touch.StrikeTime + _deliveryLag;
            touch.StateAge = _deliveryLag;
        }

        private long LastStep()
        {
            if (_tableCount == 0) return -1;
            int newest = (_tableNext + TimeTableFrames - 1) % TimeTableFrames;
            return (long)_tableFirst[newest] + _tableSteps[newest] - 1;
        }

        /// <summary>
        /// The host's time at the end of <paramref name="step"/>, from the time table; for a step
        /// older than the table, counted back from its oldest frame at that frame's step length.
        /// </summary>
        public double TimeOfStep(uint step)
        {
            if (_tableCount == 0) return 0.0;
            int oldest = 0;
            for (int n = 0; n < _tableCount; n++)
            {
                int entry = (_tableNext + TimeTableFrames - 1 - n) % TimeTableFrames;
                oldest = entry;
                uint first = _tableFirst[entry];
                if (step >= first && step < first + (uint)_tableSteps[entry])
                    return _tableEnd[entry] - (first + (uint)_tableSteps[entry] - 1u - step) * (double)_tableDelta[entry];
            }
            long lastOfOldest = (long)_tableFirst[oldest] + _tableSteps[oldest] - 1;
            return _tableEnd[oldest] - (lastOfOldest - step) * (double)_tableDelta[oldest];
        }

        /// <summary>
        /// Ends every open touch (<see cref="ContactTouchEnd.Reset"/>) and releases the arrays; an
        /// array still in flight is released when its snapshot arrives, which is then dropped.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;
            EndAll(0, _capacity);
            _disposed = true;
            _listeners.Clear();
            if (_ring == null) return;
            for (int i = 0; i < RingSize; i++)
                if (!_busy[i] && _ring[i].IsCreated)
                    _ring[i].Dispose();
        }
    }
}
