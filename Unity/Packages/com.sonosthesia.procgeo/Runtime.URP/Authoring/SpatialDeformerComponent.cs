using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Base for deformer components. A deformer converts its transform-relative settings
    /// into the host's local space each frame and records a shared plain C# operation;
    /// the same operations are used directly by tests. Its effect can be limited to a
    /// region around its transform (the spatial source).
    /// </summary>
    public abstract class SpatialDeformerComponent : HostBoundComponent
    {
        [SerializeField] private SpatialSourceParameters spatialSource = new()
        {
            enabled = false,
            localCenter = Vector3.zero,
            localForward = Vector3.forward,
            innerRadius = 0.5f,
            outerRadius = 2f,
            weight = 1f,
            falloff = SpatialFalloffMode.Smoothstep
        };
        [SerializeField] private bool drawFalloff = true;

        public SpatialSourceParameters SpatialSource
        {
            get => spatialSource;
            set => spatialSource = SpatialDeformationValidation.ValidateSource(value);
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            spatialSource = SpatialDeformationValidation.ValidateSource(spatialSource);
        }

        /// <summary>
        /// The spatial source in the host's local space: the centre is this transform.
        /// </summary>
        protected SpatialSourceParameters ResolveSource(IGeometryHost host)
        {
            SpatialSourceParameters source =
                SpatialDeformationValidation.ValidateSource(spatialSource);
            source.localCenter = host.transform.InverseTransformPoint(transform.position);
            return source;
        }

        protected void DrawSpatialGizmos(Color color)
        {
            if (!drawFalloff || !spatialSource.enabled) return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(transform.position, spatialSource.innerRadius);
            Gizmos.color = new Color(color.r, color.g, color.b, color.a * 0.35f);
            Gizmos.DrawWireSphere(transform.position, spatialSource.outerRadius);
        }
    }

    /// <summary>A component wrapping a <see cref="PathDeformerOperation"/>.</summary>
    public abstract class PathDeformerComponent : SpatialDeformerComponent, IPathDeformer
    {
        [SerializeField] private bool deformationEnabled = true;

        public bool DeformationEnabled
        {
            get => deformationEnabled;
            set => deformationEnabled = value;
        }

        public bool Enabled => isActiveAndEnabled && deformationEnabled;
        public bool IsDynamic => Operation.IsDynamic;

        protected abstract PathDeformerOperation Operation { get; }

        /// <summary>Copies serialized settings, converted to host local space, into the operation.</summary>
        protected abstract void Configure(IGeometryHost host);

        public void Record(CommandBuffer command, in PathDeformerContext context)
        {
            IGeometryHost host = ResolveTarget();
            if (host == null) return;
            PathDeformerOperation operation = Operation;
            operation.Source = ResolveSource(host);
            Configure(host);
            operation.Record(command, context);
        }
    }

    /// <summary>A component wrapping a <see cref="VertexDeformerOperation"/>.</summary>
    public abstract class VertexDeformerComponent : SpatialDeformerComponent, IVertexDeformer
    {
        [SerializeField] private bool deformationEnabled = true;

        public bool DeformationEnabled
        {
            get => deformationEnabled;
            set => deformationEnabled = value;
        }

        public bool Enabled => isActiveAndEnabled && deformationEnabled;

        protected abstract VertexDeformerOperation Operation { get; }
        protected abstract void Configure(IGeometryHost host);

        /// <summary>
        /// Configures the operation for one update. Deformers that move on the deformation
        /// clock (a weight whose position travels) read <see cref="VertexDeformerContext.Time"/> here.
        /// </summary>
        protected virtual void Configure(IGeometryHost host, in VertexDeformerContext context) => Configure(host);

        public void Record(CommandBuffer command, in VertexDeformerContext context)
        {
            IGeometryHost host = ResolveTarget();
            if (host == null) return;
            VertexDeformerOperation operation = Operation;
            operation.Source = ResolveSource(host);
            Configure(host, context);
            operation.Record(command, context);
        }
    }
}
