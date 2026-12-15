using Sonosthesia.Signals;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>Writes how far each vertex has moved from its rest position.</summary>
    public sealed class DisplacementChannelEffect : ChannelEffectComponent
    {
        [SerializeField, Min(0f), Tooltip("Channel value per unit of distance moved.")]
        private float gain = 1f;
        [SerializeField, Min(0f), Tooltip("Upper limit of the value before it is scaled.")]
        private float maximum = 1f;

        private readonly DisplacementChannelOperation _operation = new();

        public float Gain
        {
            get => gain;
            set => gain = Mathf.Max(0f, value);
        }

        public float Maximum
        {
            get => maximum;
            set => maximum = Mathf.Max(0f, value);
        }

        private const int GainSlot = 0;
        private static readonly ControlSlotDefinition[] Slots =
        {
            FloatSlot("channelDisplacement", "gain"),
        };

        protected override ControlSlotDefinition[] ControlSlots => Slots;
        protected override ChannelEffectOperation Operation => _operation;

        protected override void Configure(in ChannelEffectContext context)
        {
            _operation.Gain = Mathf.Max(0f, Controlled(GainSlot, gain));
            _operation.Maximum = maximum;
        }
    }
}
