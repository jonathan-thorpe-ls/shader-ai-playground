using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>
    /// A flash for each stream (plan D15): the renderer lights up when a stream of the channel
    /// begins, brighter for more energy when the channel is a gesture channel, and fades.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Gesture Flash")]
    public sealed class GestureFlash : MonoBehaviour, IChannelListener
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private string channelName = "gestures";
        [SerializeField] private Renderer target;
        [SerializeField] private Color rest = new(0.35f, 0.3f, 0.25f);
        [SerializeField] private Color lit = new(1f, 0.75f, 0.3f);
        [Tooltip("Seconds for a flash to fade.")]
        [Min(0.05f)] [SerializeField] private float fade = 0.4f;

        private readonly ChannelBinding _binding = new();
        private ControlChannel _channel;
        private MaterialPropertyBlock _block;
        private float _flash;
        private ChannelFieldHandle _energy;

        public void Configure(string channel, Renderer renderer, Color restColor, Color litColor)
        {
            channelName = channel;
            target = renderer;
            rest = restColor;
            lit = litColor;
            _binding.Clear();
        }

        private void Bind()
        {
            _binding.Refresh(this, channelName);
            if (ReferenceEquals(_binding.Channel, _channel)) return;
            _channel?.RemoveListener(this);
            _channel = _binding.Channel;
            if (_channel == null) return;
            _energy = _channel.Schema.GetHandle("energy");
            _channel.AddListener(this);
        }

        private void OnEnable() => Bind();

        private void OnDisable()
        {
            _channel?.RemoveListener(this);
            _channel = null;
            _binding.Clear();
        }

        private void Update()
        {
            Bind();
            if (target == null) return;
            _flash = Mathf.Max(0f, _flash - Time.deltaTime / fade);
            _block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, Color.Lerp(rest, lit, _flash));
            target.SetPropertyBlock(_block);
        }

        void IChannelListener.OnBegin(ControlChannel channel, int strand)
        {
            float energy = _energy.IsValid ? channel.Values(strand)[_energy.Offset] : 1f;
            _flash = Mathf.Max(_flash, 0.4f + 0.6f * Mathf.Clamp01(energy));
        }

        void IChannelListener.OnCapacityChanged(ControlChannel channel, int capacity) { }
        void IChannelListener.OnEnd(ControlChannel channel, int strand, StreamEndReason reason) { }
        void IChannelListener.OnFree(ControlChannel channel, int strand) { }
        void IChannelListener.OnStepped(ControlChannel channel) { }
    }
}
