using System;
using UnityEngine;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Serialized description of what a host generates. A host holds one of these by
    /// <c>[SerializeReference]</c> and builds its stages from what the settings offer:
    /// every generator produces geometry; a generator that also returns a path binding
    /// gets the path deformation stage, and any other geometry can be simulated.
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

    [Serializable]
    public sealed class IcosphereGeneratorSettings : GeometryGeneratorSettings
    {
        [Min(1)] public int frequency = 4;
        [Min(0.001f)] public float radius = 1f;

        public IcosphereGeneratorSettings()
        {
        }

        public IcosphereGeneratorSettings(int frequency, float radius)
        {
            this.frequency = frequency;
            this.radius = radius;
            Validate();
        }

        public override string DisplayName => "Icosphere";

        public override void Validate()
        {
            frequency = Mathf.Max(1, frequency);
            radius = Mathf.Max(0.001f, radius);
        }

        public override IGeometryGenerator CreateGenerator() =>
            new IcosphereGenerator(frequency, radius);
    }

    [Serializable]
    public sealed class ParametricGeneratorSettings : GeometryGeneratorSettings
    {
        public ParametricGeometryType type = ParametricGeometryType.Plane;
        public ParametricGeometrySettings settings = ParametricGeometrySettings.Default;

        public ParametricGeneratorSettings()
        {
        }

        public ParametricGeneratorSettings(
            ParametricGeometryType type,
            ParametricGeometrySettings settings)
        {
            this.type = type;
            this.settings = settings;
        }

        public override string DisplayName => "Parametric";

        public override IGeometryGenerator CreateGenerator() =>
            new ParametricGeometryGenerator(type, settings);

        public override bool IsPathBound => ParametricGeometryGenerator.IsTube(type);

        /// <summary>Tubes are bound to their centre path; surfaces are not.</summary>
        public override PathSkinningData CreatePathBinding(IGeometryGenerator generator) =>
            generator is ParametricGeometryGenerator parametric && parametric.IsTubeGeometry
                ? PathSkinningData.FromTube(parametric.CreatePathGeometryData())
                : null;
    }

    [Serializable]
    public sealed class BranchTreeGeneratorSettings : GeometryGeneratorSettings
    {
        public BranchGenerationSettings settings = BranchGenerationSettings.Default;
        [Tooltip("Keep every branch segment at its rest length while deforming (follow the leader).")]
        public bool preserveBranchLength = true;

        public BranchTreeGeneratorSettings()
        {
        }

        public BranchTreeGeneratorSettings(
            BranchGenerationSettings settings,
            bool preserveBranchLength = true)
        {
            this.settings = settings;
            this.preserveBranchLength = preserveBranchLength;
            Validate();
        }

        public override string DisplayName => "Branch Tree";
        public override bool IsPathBound => true;

        public override PathDeformationSettings PathDeformationSettings
        {
            get
            {
                PathDeformationSettings value = PathDeformationSettings.Default;
                value.maximumDisplacement = 1.5f;
                return value;
            }
        }

        public override void Validate()
        {
            BranchGenerationSettings defaults = BranchGenerationSettings.Default;
            settings.meshCellSize = settings.meshCellSize > 0f
                ? Mathf.Max(0.01f, settings.meshCellSize)
                : defaults.meshCellSize;
            settings.meshSmoothingRadius = settings.meshSmoothingRadius > 0f
                ? settings.meshSmoothingRadius
                : defaults.meshSmoothingRadius;
        }

        public override IGeometryGenerator CreateGenerator() =>
            new BranchGeometryGenerator(
                new TreeBranchGenerator().Plan(settings),
                settings.meshCellSize,
                settings.meshSmoothingRadius);

        public override PathSkinningData CreatePathBinding(IGeometryGenerator generator) =>
            ((BranchGeometryGenerator)generator).CreatePathSkinning(
                preserveBranchLength ? PathFlags.Inextensible : PathFlags.None);

        public override string Describe(IGeometryGenerator generator, GeometryLayout layout)
        {
            BranchGraphPlan plan = ((BranchGeometryGenerator)generator).GraphPlan;
            return $"{plan.BranchCount} branches, {plan.SampleCount} path samples and " +
                   $"{layout.VertexCount} closed mesh vertices";
        }
    }
}
