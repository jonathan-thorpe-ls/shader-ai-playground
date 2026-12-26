using System;
using Sonosthesia.Channels;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>A row of keys that go down and light for the streams of a channel that has a pitch, bends included.</summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Channel Keys")]
    public sealed class ChannelKeys : MonoBehaviour
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private string channelName = "notes";
        [SerializeField] private Renderer[] keys = Array.Empty<Renderer>();
        [SerializeField] private int lowest = 36;
        [SerializeField] private Color white = Color.white, black = Color.black, lit = Color.yellow;

        private readonly ChannelBinding _binding = new();
        private MaterialPropertyBlock _block;
        private float[] _pressed = Array.Empty<float>();
        private float _height;

        public int KeyCount => keys.Length;

        public void Configure(string channel, Renderer[] row, int lowestPitch, Color whiteKey, Color blackKey, Color litKey)
        {
            channelName = channel;
            keys = row;
            lowest = lowestPitch;
            white = whiteKey;
            black = blackKey;
            lit = litKey;
        }

        private static bool IsBlack(int pitch) => (pitch % 12) is 1 or 3 or 6 or 8 or 10;

        private void Awake()
        {
            _pressed = new float[keys.Length];
            _block = new MaterialPropertyBlock();
            if (keys.Length > 0) _height = keys[0].transform.localPosition.y;
        }

        private void OnDisable() => _binding.Clear();

        private void LateUpdate()
        {
            _binding.Refresh(this, channelName);
            Array.Clear(_pressed, 0, _pressed.Length);
            ControlChannel channel = _binding.Channel;
            if (channel != null)
            {
                ChannelFieldHandle pitch = channel.Schema.GetNumberHandle("pitch"), pressure = channel.Schema.GetNumberHandle("pressure");
                for (int s = 0; s < channel.Capacity && pitch.IsValid; s++)
                {
                    if (!channel.View(s).IsLive) continue;
                    ReadOnlySpan<float> values = channel.Values(s);
                    int key = Mathf.RoundToInt(values[pitch.Offset]) - lowest;
                    if (key >= 0 && key < keys.Length) _pressed[key] = 0.5f + 0.5f * (pressure.IsValid ? values[pressure.Offset] : 1f);
                }
            }
            for (int k = 0; k < keys.Length; k++)
            {
                Vector3 place = keys[k].transform.localPosition;
                place.y = _height + (IsBlack(lowest + k) ? 0.01f : 0f) - 0.03f * _pressed[k];
                keys[k].transform.localPosition = place;
                _block.SetColor(BaseColor, Color.Lerp(IsBlack(lowest + k) ? black : white, lit, _pressed[k]));
                keys[k].SetPropertyBlock(_block);
            }
        }
    }
}
