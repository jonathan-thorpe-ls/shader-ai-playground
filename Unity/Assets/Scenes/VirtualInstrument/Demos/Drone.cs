using System;
using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>Notes that are held for as long as the scene plays: a stream of a voice channel for each.</summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Drone")]
    public sealed class Drone : ChannelSource
    {
        [SerializeField] private float[] pitches = { 45f, 52f };
        [SerializeField] [Range(0f, 1f)] private float velocity = 0.7f;

        private ChannelFieldHandle _pitch, _velocity;
        private bool _held;

        public Drone() : base("voices") { }

        public void Configure(string channel, float[] notes, float loud)
        {
            SetChannel(channel);
            pitches = notes;
            velocity = loud;
        }

        private void OnEnable() => SoundVoiceSchema.EnsureRegistered();

        protected override void OnChannelChanged(ChannelSchema schema)
        {
            _pitch = Field(SoundVoiceSchema.Fields.Pitch);
            _velocity = Field(SoundVoiceSchema.Fields.Velocity);
        }

        protected override void OnStreamsReleased(StreamEndReason reason) => _held = false;

        private void Update()
        {
            if (!Bind() || _held) return;
            _held = true;
            foreach (float pitch in pitches)
            {
                StreamId id = Writer.Begin();
                Writer.Set(id, _pitch, pitch);
                Writer.Set(id, _velocity, velocity);
            }
        }
    }
}
