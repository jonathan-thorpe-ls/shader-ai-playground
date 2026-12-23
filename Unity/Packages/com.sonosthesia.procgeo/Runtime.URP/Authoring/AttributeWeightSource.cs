using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// One attribute weight (model importer phase 2, §1.2) that several components share:
    /// a swelling front and its glow refer to the same source, so routing its position moves
    /// both and they cannot drift apart. Deformers and channel effects that take a weight
    /// either hold their own or refer to a source on the same host.
    /// <para>
    /// The source registers nothing with the host: it only holds the weight and its
    /// controllable parameters. A position that moves at <c>speed</c> follows the clock of
    /// the component that reads it (the channel clock for effects, the deformation clock for
    /// deformers); on one host those agree except after the path base pose is reset.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [NoAutoStaticsCleanup]
    [AddComponentMenu("Sonosthesia/Reactive Geometry/Attribute Weight Source")]
    public sealed class AttributeWeightSource : HostBoundComponent
    {
        [SerializeField] private AttributeWeightSettings weight = AttributeWeightSettings.Default("ArrivalTime");

        private const int PositionSlot = 0, WidthSlot = 1, SpeedSlot = 2, AmountSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("attributeWeight", "position"),
            FloatParameter("attributeWeight", "width"),
            FloatParameter("attributeWeight", "speed"),
            FloatParameter("attributeWeight", "amount"),
        };

        protected override GeometryParameter[] ParameterTable => ParameterList;

        /// <summary>The serialized weight. Controlled parameters override its position, width, speed and amount.</summary>
        public AttributeWeightSettings Settings
        {
            get => weight;
            set => weight = value;
        }

        public AttributeWeightShape Shape
        {
            get => weight.shape;
            set => weight.shape = value;
        }

        public string Attribute
        {
            get => weight.attribute;
            set => weight.attribute = value;
        }

        public float Position
        {
            get => weight.position;
            set => weight.position = value;
        }

        public float Width
        {
            get => weight.width;
            set => weight.width = Mathf.Max(0f, value);
        }

        public float Speed
        {
            get => weight.speed;
            set => weight.speed = value;
        }

        public float Amount
        {
            get => weight.amount;
            set => weight.amount = value;
        }

        /// <summary>Configures <paramref name="target"/> as this source's weight at <paramref name="time"/>.</summary>
        public void Configure(AttributeWeight target, float time)
        {
            target.Configure(
                weight,
                Controlled(PositionSlot, weight.position),
                Controlled(WidthSlot, weight.width),
                Controlled(SpeedSlot, weight.speed),
                Controlled(AmountSlot, weight.amount),
                time);
        }

        protected override void RegisterWith(IGeometryHost host)
        {
        }

        protected override void UnregisterWith(IGeometryHost host)
        {
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            weight.width = Mathf.Max(0f, weight.width);
        }
    }
}
