using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.ControlChannels.Demos
{
    // The ten-line writer of Demos.md §2: a stream every second, half a second long, its
    // 'level' rising while it lives. The hub declares the channel: name "pulses", schema
    // "empty", added fields "level".
    public sealed class ExamplePulseWriter : MonoBehaviour
    {
        [SerializeField] private string channelName = "pulses";
        private readonly ChannelBinding _binding = new();
        private ChannelWriter _writer;
        private ChannelFieldHandle _level;
        private StreamId _pulse;
        private double _begin = double.NegativeInfinity;

        public void Tick()
        {
            if (_binding.Refresh(this, channelName) && _binding.Channel != null)
            {
                _writer = _binding.Channel.CreateWriter(this);
                _level = _binding.Channel.Schema.GetHandle("level");
            }
            if (!_writer.IsValid) return;
            double now = _writer.Channel.Now;
            if (now - _begin >= 1.0) { _pulse = _writer.Begin(); _begin = now; }
            if (now - _begin >= 0.5) _writer.End(_pulse);
            else _writer.Set(_pulse, _level, (float)(now - _begin) * 2f);
        }

        private void Update() => Tick();
        private void OnDisable() => _writer.EndAll();
    }
}
