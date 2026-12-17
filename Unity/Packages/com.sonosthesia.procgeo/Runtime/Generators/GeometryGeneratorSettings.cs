using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Serialized description of what a host generates. A host holds one of these by
    /// <c>[SerializeReference]</c> and builds its stages from what the settings offer:
    /// every generator produces geometry; a generator that also returns a path binding
    /// gets the path deformation stage, one that returns a region binding gets the
    /// region deformation stage, and any other geometry can be simulated.
    /// Concrete settings live outside this assembly (procedural generators in
    /// Sonosthesia.ProcGeo.Generators, imported models in their own package); the host
    /// and its Inspector find them through this type alone.
    /// </summary>
    [Serializable]
    public abstract class GeometryGeneratorSettings
    {
        /// <summary>Name shown in the host's generator menu.</summary>
        public abstract string DisplayName { get; }

        /// <summary>Clamps invalid serialized values; called from the host's <c>OnValidate</c>.</summary>
        public virtual void Validate()
        {
        }

        public abstract IGeometryGenerator CreateGenerator();

        /// <summary>
        /// The binding for the path deformation stage, or <c>null</c> when the generated
        /// geometry is not driven by paths.
        /// </summary>
        public virtual PathSkinningData CreatePathBinding(IGeometryGenerator generator) => null;

        /// <summary>True when <see cref="CreatePathBinding"/> returns a binding for these settings.</summary>
        public virtual bool IsPathBound => false;

        public virtual PathDeformationSettings PathDeformationSettings =>
            PathDeformationSettings.Default;

        /// <summary>
        /// The binding for the region deformation stage, or <c>null</c> when the generated
        /// geometry is not moved region by region. A path binding takes precedence.
        /// </summary>
        public virtual RegionBindingData CreateRegionBinding(IGeometryGenerator generator) => null;

        /// <summary>True when <see cref="CreateRegionBinding"/> returns a binding for these settings.</summary>
        public virtual bool IsRegionBound => false;

        public virtual RegionDeformationSettings RegionDeformationSettings =>
            RegionDeformationSettings.Default;

        /// <summary>
        /// True when geometry with neither paths nor regions runs the surface stage (vertex
        /// deformers on the rest surface) instead of the simulation. A path or region
        /// binding takes precedence.
        /// </summary>
        public virtual bool UsesSurfaceStage => false;

        public virtual SurfaceDeformationSettings SurfaceDeformationSettings =>
            SurfaceDeformationSettings.Default;

        /// <summary>
        /// Shapes of the generated geometry, one delta per vertex each, or null (model importer
        /// phase 2, M13). Path-bound geometry and the surface stage play them; region-bound and
        /// simulated geometry ignore them.
        /// </summary>
        public virtual ShapeSetData CreateShapes(IGeometryGenerator generator) => null;

        /// <summary>Summary logged after generation.</summary>
        public virtual string Describe(IGeometryGenerator generator, GeometryLayout layout) =>
            $"{layout.VertexCount} vertices and {layout.PrimitiveCount} triangles";

        public GeometryGeneratorSettings Clone() =>
            (GeometryGeneratorSettings)JsonUtility.FromJson(JsonUtility.ToJson(this), GetType());

        /// <summary>True when generating from <paramref name="other"/> gives the same geometry.</summary>
        public bool SameAs(GeometryGeneratorSettings other) =>
            other != null && other.GetType() == GetType() &&
            JsonUtility.ToJson(other) == JsonUtility.ToJson(this);
    }
}
