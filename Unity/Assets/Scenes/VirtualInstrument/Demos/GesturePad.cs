using Sonosthesia.Channels;
using Sonosthesia.Instrument;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>A pad whose press is a gesture: its pitch and character are its own, its pressure and place are the finger's.</summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Gesture Pad")]
    public sealed class GesturePad : PressPad
    {
        [SerializeField] private float pitch = 60f;
        [SerializeField] [Range(0f, 1f)] private float energy = 0.6f, hardness = 0.5f, brightness = 0.5f;

        private ChannelFieldHandle _pitch, _energy, _hardness, _brightness, _pressure, _position;

        public GesturePad() : base("gestures") { }

        public float Pitch => pitch;
        public float Brightness => brightness;

        public void Configure(string channel, float note, float hit, float hard, float bright, string text, Renderer renderer, Color idle, Color pressed)
        {
            pitch = note;
            energy = hit;
            hardness = hard;
            brightness = bright;
            Configure(channel, text, renderer, idle, pressed);
        }

        private void OnEnable() => GestureSchema.EnsureRegistered();

        protected override void OnChannelChanged(ChannelSchema schema)
        {
            _pitch = Field(GestureSchema.Fields.Pitch);
            _energy = Field(GestureSchema.Fields.Energy);
            _hardness = Field(GestureSchema.Fields.Hardness);
            _brightness = Field(GestureSchema.Fields.Brightness);
            _pressure = Field(GestureSchema.Fields.Pressure);
            _position = Field(GestureSchema.Fields.Position, ChannelFieldType.Vector2);
        }

        protected override void Begin(StreamId stream)
        {
            Writer.Set(stream, _pitch, pitch);
            Writer.Set(stream, _energy, energy);
            Writer.Set(stream, _hardness, hardness);
            Writer.Set(stream, _brightness, brightness);
        }

        protected override void Hold(StreamId stream)
        {
            Writer.Set(stream, _pressure, Pressure);
            Writer.Set(stream, _position, Position);
        }
    }
}
