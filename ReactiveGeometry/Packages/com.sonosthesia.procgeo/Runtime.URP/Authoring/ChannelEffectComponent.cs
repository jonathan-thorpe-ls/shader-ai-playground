using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for channel effect components: each writes one dynamic channel of its host
    /// every frame, and the host's material reads that channel from a vertex attribute.
    /// Wraps a plain C# <see cref="ChannelEffectOperation"/>, which tests use directly.
    /// </summary>
    public abstract class ChannelEffectComponent : HostBoundComponent, IChannelEffect
    {
        [SerializeField] private bool effectEnabled = true;
        [SerializeField, Tooltip("Name of a dynamic channel declared on the host.")]
        private string channel = "Glow";
        [SerializeField, Tooltip("How the value combines with what earlier effects wrote this frame.")]
        private ChannelBlend blend = ChannelBlend.Maximum;
        [SerializeField, Tooltip("One factor per channel component: a colour for a three-wide channel.")]
        private Vector4 value = Vector4.one;

        public bool EffectEnabled
        {
            get => effectEnabled;
            set => effectEnabled = value;
        }

        public string Channel
        {
            get => channel;
            set
            {
                channel = value;
                (Target as ProceduralMeshRenderer)?.RefreshChannelProblems();
            }
        }

        public ChannelBlend Blend
        {
            get => blend;
            set => blend = value;
        }

        public Vector4 Value
        {
            get => value;
            set => this.value = value;
        }

        public bool Enabled => isActiveAndEnabled && effectEnabled;
        public bool RequiresPaths => Operation.RequiresPaths;
        public bool RequiresRegions => Operation.RequiresRegions;

        protected abstract ChannelEffectOperation Operation { get; }

        /// <summary>Copies serialized and controlled settings into the operation.</summary>
        protected abstract void Configure(in ChannelEffectContext context);

        public void Record(CommandBuffer command, in ChannelEffectContext context, in ChannelTarget target)
        {
            ChannelEffectOperation operation = Operation;
            operation.Channel = channel;
            operation.Blend = blend;
            operation.Value = value;
            Configure(context);
            operation.Record(command, context, target);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            if (isActiveAndEnabled)
                (Target as ProceduralMeshRenderer)?.RefreshChannelProblems();
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as IChannelEffectHost)?.RegisterChannelEffect(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as IChannelEffectHost)?.UnregisterChannelEffect(this);
    }
}
