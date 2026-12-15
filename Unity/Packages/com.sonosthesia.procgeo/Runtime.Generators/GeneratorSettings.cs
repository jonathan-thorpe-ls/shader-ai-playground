using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Sonosthesia.ProcGeo
{
    // The settings classes below were serialized from Sonosthesia.ProcGeo.Runtime before
    // the generators moved to their own assembly. MovedFrom lets scenes saved then load.
    internal static class CoreAssembly
    {
        public const string Name = "Sonosthesia.ProcGeo.Runtime";
    }

    [Serializable]
    [MovedFrom(false, sourceAssembly: CoreAssembly.Name)]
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
    [MovedFrom(false, sourceAssembly: CoreAssembly.Name)]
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
    [MovedFrom(false, sourceAssembly: CoreAssembly.Name)]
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
