using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using Sonosthesia.Sound.Channels;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// A pad that is pressed by a script or by hand (<see cref="PadPlayer"/>): one stream from the
    /// first pressure to the last, with what the kind of pad writes. It sinks and lights as it is pressed.
    /// </summary>
    public abstract class PressPad : ChannelSource
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private string label = "";
        [SerializeField] private Renderer body;
        [SerializeField] private Color idle = Color.gray, pressed = Color.white;

        private MaterialPropertyBlock _block;
        private Vector3 _place;
        private StreamId _stream;

        protected PressPad(string channel) : base(channel) { }

        public string Label => label;
        /// <summary>How hard it is pressed now, 0 to 1; 0 when it is not.</summary>
        public float Pressure { get; private set; }
        public Vector2 Position { get; private set; }

        protected void Configure(string channel, string text, Renderer renderer, Color idleColour, Color pressedColour)
        {
            SetChannel(channel);
            label = text;
            body = renderer;
            idle = idleColour;
            pressed = pressedColour;
        }

        private void Awake() => _place = transform.localPosition;

        /// <summary>Presses it this hard at a place on it (−1 to 1 both ways) for this frame; 0 lets go.</summary>
        public void Press(float pressure, Vector2 position)
        {
            Pressure = Mathf.Clamp01(pressure);
            Position = position;
            if (Bind())
            {
                if (Pressure > 0f)
                {
                    if (!_stream.IsValid)
                    {
                        _stream = Writer.Begin();
                        Begin(_stream);
                    }
                    Hold(_stream);
                }
                else if (_stream.IsValid)
                {
                    Writer.End(_stream);
                    _stream = default;
                }
            }
            Show();
        }

        /// <summary>Writes what is known when it is touched.</summary>
        protected virtual void Begin(StreamId stream) { }

        /// <summary>Writes what the pressure and the place are now.</summary>
        protected abstract void Hold(StreamId stream);

        protected override void OnStreamsReleased(StreamEndReason reason) => _stream = default;

        private void Show()
        {
            if (!Application.isPlaying || body == null) return;
            transform.localPosition = _place + new Vector3(0f, -0.03f * Pressure, 0f);
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColor, Color.Lerp(idle, pressed, Pressure));
            body.SetPropertyBlock(_block);
        }
    }
}
