using System;
using Sonosthesia.Midi;
using UnityEngine;

namespace Sonosthesia.Link.Demos
{
    /// <summary>
    /// Keys that light as messages arrive from an input (scene 2): a key lights with its velocity
    /// while any channel holds it, and flashes when a message for it comes. It records how old
    /// each message was when this frame applied it, on the input's clock (the hub clock for a
    /// Link feed): the age at application of Design §7. Allocates nothing once made.
    /// </summary>
    [AddComponentMenu("Sonosthesia/Link/Demos/Link Keys Display")]
    public sealed class LinkKeysDisplay : MonoBehaviour
    {
        [Tooltip("The input read; empty: the monitor below, or the first input on this object or above.")]
        [SerializeField] private MidiInputComponent input;
        [Tooltip("An output monitor read instead of an input: what was sent (scene 4).")]
        [SerializeField] private MidiOutputMonitor monitor;
        [Tooltip("The keys, lowest first.")]
        [SerializeField] private Renderer[] keys = Array.Empty<Renderer>();
        [SerializeField] private int lowestKey = 36;
        [SerializeField] private Color lit = new(0.3f, 0.75f, 1f);
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);
        [Tooltip("Seconds a flash takes to fade.")]
        [SerializeField] private float flash = 0.25f;

        private readonly byte[] _velocity = new byte[16 * 128];
        private readonly float[] _flash = new float[128];
        private readonly long[] _ages = new long[256];
        private int _ageCount, _ageNext;
        private MaterialPropertyBlock _block;
        private long _interruptions;

        /// <summary>Messages applied since the component was made.</summary>
        public long Applied { get; private set; }

        /// <summary>Keys held now.</summary>
        public int Held { get; private set; }

        /// <summary>The age of the last message applied, in microseconds.</summary>
        public long LastAge { get; private set; }

        /// <summary>Times the input was interrupted, seen by this display (it then lets every key go).</summary>
        public long Interruptions { get; private set; }

        public float LevelOf(int key)
        {
            if (key is < 0 or >= 128) return 0f;
            float level = 0f;
            for (int c = 0; c < 16; c++) level = Mathf.Max(level, _velocity[c * 128 + key] / 127f);
            return Mathf.Max(level, _flash[key]);
        }

        /// <summary>The median and the worst of the last 256 ages, in microseconds.</summary>
        public void Ages(out long median, out long worst, out int count)
        {
            count = _ageCount;
            median = worst = 0;
            if (count == 0) return;
            Span<long> sorted = stackalloc long[256];
            for (int i = 0; i < count; i++) sorted[i] = _ages[i];
            sorted = sorted.Slice(0, count);
            // Insertion sort: 256 values at most, and no allocation.
            for (int i = 1; i < count; i++)
            {
                long v = sorted[i];
                int j = i - 1;
                while (j >= 0 && sorted[j] > v)
                {
                    sorted[j + 1] = sorted[j];
                    j--;
                }
                sorted[j + 1] = v;
            }
            median = sorted[(count - 1) / 2];
            worst = sorted[count - 1];
        }

        public void Configure(MidiInputComponent source, Renderer[] keyRenderers, int lowest, Color litColour, MidiOutputMonitor sent = null)
        {
            input = source;
            monitor = sent;
            keys = keyRenderers;
            lowestKey = lowest;
            lit = litColour;
        }

        private void Update() => Tick(Time.deltaTime);

        /// <summary>Applies what arrived this frame and shows it (tests call it in Edit Mode).</summary>
        public void Tick(float deltaTime)
        {
            if (monitor != null) ReadMonitor();
            MidiInputComponent source = monitor != null ? null : MidiInputComponent.Find(this, input);
            if (source != null)
            {
                if (source.Interruptions != _interruptions)
                {
                    _interruptions = source.Interruptions;
                    Interruptions++;
                    Array.Clear(_velocity, 0, _velocity.Length);
                }
                ReadOnlySpan<TimedMidiMessage> messages = source.Messages;
                if (messages.Length > 0)
                {
                    long now = source.Clock.Now;
                    foreach (TimedMidiMessage m in messages) Apply(m, now);
                }
            }
            float fade = flash > 0f ? deltaTime / flash : 1f;
            for (int k = 0; k < 128; k++) _flash[k] = Mathf.Max(0f, _flash[k] - fade);
            Show();
        }

        private long _monitorTotal;

        private void ReadMonitor()
        {
            long fresh = monitor.Total - _monitorTotal;
            if (fresh < 0) fresh = monitor.Total; // the record was cleared
            _monitorTotal = monitor.Total;
            int count = (int)Math.Min(fresh, monitor.RecentCount);
            long now = monitor.Clock.Now;
            for (int i = monitor.RecentCount - count; i < monitor.RecentCount; i++)
                Apply(monitor.Recent(i), now);
        }

        private void Apply(in TimedMidiMessage timed, long now)
        {
            MidiMessage message = timed.Message;
            if (!message.HasChannel) return;
            Applied++;
            LastAge = now - timed.Time;
            _ages[_ageNext] = LastAge;
            _ageNext = (_ageNext + 1) % _ages.Length;
            if (_ageCount < _ages.Length) _ageCount++;
            int channel = message.Channel;
            switch (message.Kind)
            {
                case MidiMessageKind.NoteOn when message.Velocity > 0:
                    _velocity[channel * 128 + message.Key] = (byte)message.Velocity;
                    _flash[message.Key] = 1f;
                    break;
                case MidiMessageKind.NoteOn:
                case MidiMessageKind.NoteOff:
                    _velocity[channel * 128 + message.Key] = 0;
                    break;
                case MidiMessageKind.ControlChange when message.Controller is 120 or 123:
                    Array.Clear(_velocity, channel * 128, 128);
                    break;
            }
        }

        private void Show()
        {
            _block ??= new MaterialPropertyBlock();
            int held = 0;
            for (int key = 0; key < 128; key++)
            {
                float level = LevelOf(key);
                bool down = false;
                for (int c = 0; c < 16 && !down; c++) down = _velocity[c * 128 + key] > 0;
                if (down) held++;
                int index = key - lowestKey;
                if (index >= 0 && index < keys.Length) LinkDemoGlow.Set(keys[index], _block, dark, lit, level);
            }
            Held = held;
        }
    }
}
