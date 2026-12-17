using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Midi
{
    /// <summary>
    /// An input in a scene (Design §4): a port, a pattern, a feed of the Link hub. Its messages
    /// are gathered once per frame, at the first read of the frame, so every component that reads
    /// it in that frame sees the same messages (<see cref="Messages"/>). A component finds its
    /// input by reference, or else on its own object or above it (<see cref="Find"/>). In Edit
    /// Mode a frame is <see cref="EditFrame"/>, which tests move on with <see cref="AdvanceEditFrame"/>.
    /// </summary>
    [ExecuteAlways]
    [NoAutoStaticsCleanup]
    public abstract class MidiInputComponent : MonoBehaviour
    {
        /// <summary>The most messages a frame may hold; beyond, messages are dropped and counted.</summary>
        public const int MaximumFrameCapacity = 65_536;

        [Tooltip("Messages a frame holds before the buffer grows (it doubles, up to 65,536).")]
        [Min(16)] [SerializeField] private int frameCapacity = 1024;

        private TimedMidiMessage[] _frame;
        private int _frameCount;
        private long _interruptions;
        private long _gatheredKey = long.MinValue;
        private readonly TimedMidiMessage[] _discard = new TimedMidiMessage[64];

        /// <summary>The frame of Edit Mode: tests move it on to make inputs gather again.</summary>
        public static int EditFrame { get; private set; }

        public static void AdvanceEditFrame() => EditFrame++;

        public abstract string InputName { get; }

        /// <summary>The clock of the messages' times.</summary>
        public abstract IMidiClock Clock { get; }

        /// <summary>True when the input can give messages: a port is open, a pattern is set.</summary>
        public virtual bool IsAvailable => isActiveAndEnabled;

        /// <summary>The messages of this frame, oldest first.</summary>
        public ReadOnlySpan<TimedMidiMessage> Messages
        {
            get
            {
                EnsureGathered();
                return new ReadOnlySpan<TimedMidiMessage>(_frame, 0, _frameCount);
            }
        }

        /// <summary>Raised each time the input was interrupted; read with the frame's messages.</summary>
        public long Interruptions
        {
            get
            {
                EnsureGathered();
                return _interruptions;
            }
        }

        /// <summary>Messages gathered since the component was made.</summary>
        public long Gathered { get; private set; }

        /// <summary>Messages dropped because a frame held <see cref="MaximumFrameCapacity"/>.</summary>
        public long Overflowed { get; private set; }

        /// <summary>Times the frame buffer grew (each allocates).</summary>
        public int Grown { get; private set; }

        /// <summary>Moves the messages that arrived since the last call into <paramref name="destination"/>; see <see cref="IMidiInput.Read"/>.</summary>
        protected abstract int ReadNew(Span<TimedMidiMessage> destination);

        /// <summary>The source's own count of interruptions.</summary>
        protected abstract long SourceInterruptions { get; }

        /// <summary>Called at the start of each gather, before <see cref="ReadNew"/>.</summary>
        protected virtual void OnGatherBegin() { }

        protected virtual void OnEnable() { }

        protected virtual void OnDisable() { }

        /// <summary>Gathers if this frame has not been gathered yet.</summary>
        public void EnsureGathered()
        {
            if (_gatheredKey != CurrentFrameKey)
                Gather();
        }

        /// <summary>Gathers the messages that arrived since the last gather, now.</summary>
        public void Gather()
        {
            _gatheredKey = CurrentFrameKey;
            _frame ??= new TimedMidiMessage[Mathf.Clamp(frameCapacity, 16, MaximumFrameCapacity)];
            _frameCount = 0;
            OnGatherBegin();
            while (true)
            {
                int space = _frame.Length - _frameCount;
                int read = ReadNew(new Span<TimedMidiMessage>(_frame, _frameCount, space));
                _frameCount += read;
                Gathered += read;
                if (read < space) break;
                if (_frame.Length < MaximumFrameCapacity)
                {
                    Array.Resize(ref _frame, Math.Min(MaximumFrameCapacity, _frame.Length * 2));
                    Grown++;
                    continue;
                }
                // Full at the limit: the rest of the frame is dropped and counted.
                int dropped;
                while ((dropped = ReadNew(_discard)) > 0)
                {
                    Overflowed += dropped;
                    if (dropped < _discard.Length) break;
                }
                break;
            }
            _interruptions = SourceInterruptions;
        }

        /// <summary>The input a component uses: the one given, or else the first on its object or above it.</summary>
        public static MidiInputComponent Find(Component owner, MidiInputComponent assigned)
        {
            if (assigned != null) return assigned;
            return owner != null ? owner.GetComponentInParent<MidiInputComponent>() : null;
        }

        private static long CurrentFrameKey => Application.isPlaying ? Time.frameCount : -1L - EditFrame;
    }
}
