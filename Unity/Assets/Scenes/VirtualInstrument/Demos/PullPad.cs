using Sonosthesia.Channels;
using Sonosthesia.Sound.Channels;
using UnityEngine;

namespace Sonosthesia.VirtualInstrument.Demos
{
    /// <summary>A pad that pulls one word of all voices one way, as hard as it is pressed: a stream of a <c>soundShared</c> channel.</summary>
    [AddComponentMenu("Sonosthesia/Virtual Instrument/Demos/Pull Pad")]
    public sealed class PullPad : PressPad
    {
        [SerializeField] private string word = "brightness";
        [SerializeField] private float amount = 0.6f;

        private ChannelFieldHandle _field;

        public PullPad() : base("shared") { }

        public string Word => word;
        public float Amount => amount;
        /// <summary>What it adds now, before the player's fade.</summary>
        public float Pull => amount * Pressure;

        public void Configure(string channel, string field, float full, string text, Renderer renderer, Color idle, Color pressed)
        {
            word = field;
            amount = full;
            Configure(channel, text, renderer, idle, pressed);
        }

        private void OnEnable() => SoundSharedSchema.EnsureRegistered();
        protected override void OnChannelChanged(ChannelSchema schema) => _field = Field(word);
        protected override void Hold(StreamId stream) => Writer.Set(stream, _field, Pull);
    }
}
