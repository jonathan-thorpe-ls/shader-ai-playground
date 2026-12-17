using System;
using UnityEngine;

namespace Sonosthesia.Midi.Demos
{
    /// <summary>
    /// The raw messages of an input, or of what an output sent (scenes 1, 4 and 5): a key lights
    /// with its velocity while any channel holds it, and polyphonic pressure brightens it; a row
    /// of sixteen channels shows each channel's bend (a bar up or down), pressure (a bar's width)
    /// and modulation or slide (CC 1 or 74, a lamp). Reads raw messages, never notes: what it
    /// shows is what arrived. Allocates nothing once made.
    /// </summary>
    [AddComponentMenu("Sonosthesia/MIDI/Demos/MIDI Keys Display")]
    public sealed class MidiKeysDisplay : MonoBehaviour
    {
        [Tooltip("The input read; empty: the monitor below, or the first input on this object or above.")]
        [SerializeField] private MidiInputComponent input;
        [Tooltip("An output monitor read instead of an input: what was sent.")]
        [SerializeField] private MidiOutputMonitor monitor;
        [Tooltip("The keys, lowest first.")]
        [SerializeField] private Renderer[] keys = Array.Empty<Renderer>();
        [SerializeField] private int lowestKey = 36;
        [Tooltip("Sixteen bars, one per channel, raised and lowered by the bend.")]
        [SerializeField] private Transform[] bendBars = Array.Empty<Transform>();
        [Tooltip("Sixteen bars, one per channel, widened by the channel pressure.")]
        [SerializeField] private Transform[] pressureBars = Array.Empty<Transform>();
        [Tooltip("Sixteen lamps, one per channel, lit by CC 1 or CC 74, the latest of the two.")]
        [SerializeField] private Renderer[] controlLamps = Array.Empty<Renderer>();
        [SerializeField] private Color lit = new(1f, 0.6f, 0.25f);
        [SerializeField] private Color dark = new(0.1f, 0.1f, 0.12f);
        [SerializeField] private float barHeight = 0.8f;

        private readonly byte[] _velocity = new byte[16 * 128];
        private readonly float[] _polyPressure = new float[16 * 128];
        private readonly float[] _bend = new float[16];
        private readonly float[] _pressure = new float[16];
        private readonly float[] _control = new float[16];
        private readonly float[] _keyLevel = new float[128];
        private MaterialPropertyBlock _block;
        private long _monitorTotal;
        private bool _dirty = true;

        /// <summary>Messages read since the component was made.</summary>
        public long Read { get; private set; }

        /// <summary>Keys held now, over every channel.</summary>
        public int Held { get; private set; }

        public float LevelOf(int key) => key is >= 0 and < 128 ? _keyLevel[key] : 0f;
        public float BendOf(int channel) => _bend[channel];
        public float PressureOf(int channel) => _pressure[channel];
        public float ControlOf(int channel) => _control[channel];

        public void Configure(MidiInputComponent source, MidiOutputMonitor sent, Renderer[] keyRenderers, int lowest,
            Transform[] bends, Transform[] pressures, Renderer[] controls, Color litColour)
        {
            input = source;
            monitor = sent;
            keys = keyRenderers;
            lowestKey = lowest;
            bendBars = bends;
            pressureBars = pressures;
            controlLamps = controls;
            lit = litColour;
        }

        private void Update() => Tick();

        /// <summary>Reads what arrived and shows it (tests call it in Edit Mode).</summary>
        public void Tick()
        {
            if (monitor != null) ReadMonitor();
            else
            {
                MidiInputComponent source = MidiInputComponent.Find(this, input);
                if (source != null)
                    foreach (TimedMidiMessage message in source.Messages)
                        Apply(message.Message);
            }
            if (_dirty) Show();
        }

        private void ReadMonitor()
        {
            long fresh = monitor.Total - _monitorTotal;
            if (fresh < 0) fresh = monitor.Total; // the record was cleared
            _monitorTotal = monitor.Total;
            int count = (int)Math.Min(fresh, monitor.RecentCount);
            for (int i = monitor.RecentCount - count; i < monitor.RecentCount; i++)
                Apply(monitor.Recent(i).Message);
        }

        private void Apply(in MidiMessage message)
        {
            if (!message.HasChannel) return;
            Read++;
            _dirty = true;
            int channel = message.Channel;
            switch (message.Kind)
            {
                case MidiMessageKind.NoteOn when message.Velocity > 0:
                    _velocity[channel * 128 + message.Key] = (byte)message.Velocity;
                    _polyPressure[channel * 128 + message.Key] = 0f;
                    break;
                case MidiMessageKind.NoteOn:
                case MidiMessageKind.NoteOff:
                    _velocity[channel * 128 + message.Key] = 0;
                    break;
                case MidiMessageKind.PolyPressure:
                    _polyPressure[channel * 128 + message.Key] = message.Value / 127f;
                    break;
                case MidiMessageKind.PitchBend:
                    _bend[channel] = MidiValues.BendToUnit(message.PitchBend);
                    break;
                case MidiMessageKind.ChannelPressure:
                    _pressure[channel] = message.ChannelPressure / 127f;
                    break;
                case MidiMessageKind.ControlChange when message.Controller is 1 or 74:
                    _control[channel] = message.Value / 127f;
                    break;
                case MidiMessageKind.ControlChange when message.Controller is 120 or 123:
                    Array.Clear(_velocity, channel * 128, 128);
                    break;
                case MidiMessageKind.ControlChange when message.Controller == 121:
                    _bend[channel] = 0f;
                    _pressure[channel] = 0f;
                    break;
            }
        }

        private void Show()
        {
            _dirty = false;
            _block ??= new MaterialPropertyBlock();
            int held = 0;
            for (int key = 0; key < 128; key++)
            {
                float level = 0f;
                for (int channel = 0; channel < 16; channel++)
                {
                    int velocity = _velocity[channel * 128 + key];
                    if (velocity == 0) continue;
                    level = Mathf.Max(level, Mathf.Lerp(0.35f, 0.8f, velocity / 127f) + 0.2f * _polyPressure[channel * 128 + key]);
                }
                if (level > 0f) held++;
                _keyLevel[key] = level;
                int index = key - lowestKey;
                if (index >= 0 && index < keys.Length) DemoGlow.Set(keys[index], _block, dark, lit, level);
            }
            Held = held;
            for (int channel = 0; channel < 16; channel++)
            {
                if (channel < bendBars.Length && bendBars[channel] != null)
                {
                    Transform bar = bendBars[channel];
                    float height = Mathf.Max(0.02f, Mathf.Abs(_bend[channel]) * barHeight);
                    bar.localScale = new Vector3(bar.localScale.x, height, bar.localScale.z);
                    bar.localPosition = new Vector3(bar.localPosition.x, Mathf.Sign(_bend[channel]) * height * 0.5f, bar.localPosition.z);
                }
                if (channel < pressureBars.Length && pressureBars[channel] != null)
                {
                    Transform bar = pressureBars[channel];
                    bar.localScale = new Vector3(bar.localScale.x, Mathf.Max(0.02f, _pressure[channel] * barHeight), bar.localScale.z);
                }
                if (channel < controlLamps.Length)
                    DemoGlow.Set(controlLamps[channel], _block, dark, lit, _control[channel]);
            }
        }
    }
}
