using System;
using System.Collections.Generic;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// Puts one per-point attribute of a model into the mesh as a static channel, where
    /// a material reads it from a vertex attribute. A per-region attribute works too:
    /// every point gets the value of its region. The channel takes the attribute's
    /// name and as many components as the attribute has.
    /// </summary>
    [Serializable]
    public struct ImportedStaticChannel
    {
        [Tooltip("A per-point or per-region attribute of the model, by id: DistanceFromRoot, TipWeight, Mass, RegionOrder and so on.")]
        public string attribute;
        [Tooltip("The mesh vertex attribute that carries it.")]
        public ChannelSlot slot;
        [Range(0, 3), Tooltip("First component of the vertex attribute: 0 is x or red.")]
        public int component;
        [Tooltip("Map the range the attribute declares to 0 to 1. Scalars only.")]
        public bool normalise;

        public ImportedStaticChannel(string attribute, ChannelSlot slot, int component = 0, bool normalise = true)
        {
            this.attribute = attribute;
            this.slot = slot;
            this.component = component;
            this.normalise = normalise;
        }
    }

    /// <summary>
    /// Makes a host generate its geometry from an imported model. A model with bone
    /// chains is bound to its paths and driven by path deformers. A model with regions
    /// can instead be moved as rigid pieces by region deformers, when
    /// <see cref="useRegions"/> is on. Any other model can run the surface stage, where
    /// vertex deformers move its rest surface, when <see cref="useSurface"/> is on; with
    /// every choice off it runs the neighbour simulation.
    /// </summary>
    [Serializable]
    public sealed class ImportedModelGeneratorSettings : GeometryGeneratorSettings
    {
        public ReactiveModelAsset model;
        [Tooltip("Drive the model by the paths made from its bone chains, when it has any. " +
                 "Off: the mesh runs the neighbour simulation like an unskinned model.")]
        public bool usePaths = true;
        [Tooltip("Keep every path segment at its rest length while deforming (follow the leader).")]
        public bool preserveLength = true;
        [Tooltip("Limits for path deformation, and where the surface's normals come from. Maximum displacement " +
                 "is in model units. Skinned normals keep the model's own and cost less.")]
        public PathDeformationSettings pathDeformation = PathDeformationSettings.Default;
        [Tooltip("Move the model as rigid pieces, one per region, with region deformers. Needs a model with " +
                 "more than one region and is ignored while the model is driven by paths.")]
        public bool useRegions;
        [Tooltip("Limits for region deformation. Maximum offset is in model units.")]
        public RegionDeformationSettings regionDeformation = RegionDeformationSettings.Default;
        [Tooltip("Move the rest surface with vertex deformers (offsets, waves, noise) when the model is driven " +
                 "neither by paths nor by regions. Off: such a model runs the neighbour simulation.")]
        public bool useSurface;
        [Tooltip("Limits for the surface stage, and where its normals come from. Maximum displacement is in " +
                 "model units.")]
        public SurfaceDeformationSettings surfaceDeformation = SurfaceDeformationSettings.Default;
        [Tooltip("Attributes of the model to hand to the material as static channels.")]
        public List<ImportedStaticChannel> staticChannels = new();

        public ImportedModelGeneratorSettings()
        {
        }

        public ImportedModelGeneratorSettings(
            ReactiveModelAsset model, bool usePaths = true, bool preserveLength = true)
        {
            this.model = model;
            this.usePaths = usePaths;
            this.preserveLength = preserveLength;
        }

        public override string DisplayName => "Imported Model";

        public override bool IsPathBound =>
            usePaths && model != null && model.IsValid && model.Content.paths.HasPaths;

        public override PathDeformationSettings PathDeformationSettings =>
            PathDeformationSettings.Validate(pathDeformation);

        public override void Validate()
        {
            pathDeformation = PathDeformationSettings.Validate(pathDeformation);
            regionDeformation = RegionDeformationSettings.Validate(regionDeformation);
            surfaceDeformation = SurfaceDeformationSettings.Validate(surfaceDeformation);
        }

        public override IGeometryGenerator CreateGenerator() => new ImportedModelGenerator(model, staticChannels);

        public override PathSkinningData CreatePathBinding(IGeometryGenerator generator)
        {
            if (!usePaths || generator is not ImportedModelGenerator imported)
                return null;
            ReactiveModelContent content = imported.Model.Content;
            if (!content.paths.HasPaths)
                return null;
            PathSkinningData binding = content.paths.CreateSkinning(
                content.positions, content.normals,
                preserveLength ? PathFlags.Inextensible : PathFlags.None);
            PathClipSetData clips = content.CreateClipSet();
            return clips != null ? binding.WithClips(clips) : binding;
        }

        public override bool IsRegionBound =>
            useRegions && !IsPathBound && model != null && model.IsValid && model.Content.regionSet.HasRegions;

        public override RegionDeformationSettings RegionDeformationSettings =>
            RegionDeformationSettings.Validate(regionDeformation);

        public override RegionBindingData CreateRegionBinding(IGeometryGenerator generator)
        {
            if (!useRegions || generator is not ImportedModelGenerator imported)
                return null;
            ReactiveModelContent content = imported.Model.Content;
            if (usePaths && content.paths.HasPaths)
                return null;
            return content.regionSet.HasRegions ? content.regionSet.CreateBinding() : null;
        }

        public override bool UsesSurfaceStage =>
            useSurface && !IsPathBound && !IsRegionBound && model != null && model.IsValid;

        public override SurfaceDeformationSettings SurfaceDeformationSettings =>
            SurfaceDeformationSettings.Validate(surfaceDeformation);

        /// <summary>The model's shape keys, when it has any and the host uses its paths or the surface stage.</summary>
        public override ShapeSetData CreateShapes(IGeometryGenerator generator)
        {
            if (generator is not ImportedModelGenerator imported || (!IsPathBound && !UsesSurfaceStage))
                return null;
            ImportedShapeSet shapes = imported.Model.Content.shapes;
            return shapes != null && shapes.HasShapes
                ? new ShapeSetData(shapes.names, shapes.deltas, shapes.pointCount)
                : null;
        }

        public override string Describe(IGeometryGenerator generator, GeometryLayout layout)
        {
            string name = model != null ? model.Content.modelName : "model";
            int extras = model != null ? model.Content.attributes.Length : 0;
            string paths = IsPathBound
                ? $", bound to {model.Content.paths.PathCount} path(s) with " +
                  $"{model.Content.paths.SampleCount} samples" +
                  (model.Content.clips.Length > 0 ? $" and {model.Content.clips.Length} clip(s)" : string.Empty) +
                  (pathDeformation.normals == PathNormalMode.Skinned ? ", skinned normals" : string.Empty)
                : IsRegionBound
                    ? $", moved as {model.Content.regionSet.RegionCount} regions"
                    : UsesSurfaceStage
                        ? ", on the surface stage"
                        : string.Empty;
            if (model != null && model.Content.shapes.HasShapes && (IsPathBound || UsesSurfaceStage))
                paths += $" and {model.Content.shapes.Count} shape(s)";
            return $"imported model '{name}' with {layout.VertexCount} points, " +
                   $"{layout.PrimitiveCount} triangles and {extras} imported attribute(s){paths}";
        }
    }

    /// <summary>Hands a baked model's arrays to the pipeline.</summary>
    public sealed class ImportedModelGenerator : CpuGeometryGenerator
    {
        public ImportedModelGenerator(
            ReactiveModelAsset model, IReadOnlyList<ImportedStaticChannel> staticChannels = null)
        {
            if (model == null)
                throw new GeometryGenerationException("No model is assigned to the imported model generator.");
            if (!model.IsValid)
            {
                string[] errors = model.Report.errors;
                throw new GeometryGenerationException(
                    $"Model '{model.name}' failed to import: " +
                    (errors.Length > 0 ? errors[0] : "see its import report."));
            }
            Model = model;
            Geometry = CreateGeometry(model.Content, staticChannels);
        }

        public ReactiveModelAsset Model { get; }
        public override CpuGeometryData Geometry { get; }

        public static CpuGeometryData CreateGeometry(
            ReactiveModelContent content, IReadOnlyList<ImportedStaticChannel> staticChannels = null)
        {
            if (content == null) throw new ArgumentNullException(nameof(content));
            CpuGeometryData geometry = new(
                content.modelName,
                content.positions,
                content.normals,
                content.tangents,
                content.coordinates,
                content.triangles,
                content.regions,
                content.edgeCount,
                content.regionCount,
                maximumDegree: 0,
                content.bounds,
                content.closed);
            if (content.masses.Length > 0)
                geometry.WithMasses(content.masses);
            if (content.deformationWeights.Length > 0)
                geometry.WithDeformationWeights(content.deformationWeights);
            string producer = $"model:{content.modelName}";
            foreach (ImportedAttribute attribute in content.attributes)
                geometry.AddAttribute(attribute.CreateDescriptor(producer), attribute.CreateArray());
            if (staticChannels != null)
            {
                foreach (ImportedStaticChannel channel in staticChannels)
                    AddStaticChannel(geometry, content, channel);
            }
            return geometry;
        }

        // A channel can carry a per-point attribute, or a per-region one: every point
        // then gets the value of its region.
        private static bool ChannelSource(ReactiveModelContent content, ImportedAttribute attribute)
        {
            if (attribute.format == AttributeFormat.UInt || attribute.format == AttributeFormat.UInt2)
                return false;
            return attribute.domain == AttributeDomain.Vertex ||
                (attribute.domain == AttributeDomain.Region &&
                 content.regionSet.pointRegions.Length == content.PointCount);
        }

        private static float[] PerPoint(ImportedAttribute attribute, uint[] pointRegions)
        {
            int width = attribute.Width;
            float[] values = new float[pointRegions.Length * width];
            for (int point = 0; point < pointRegions.Length; point++)
                Array.Copy(attribute.values, (int)pointRegions[point] * width, values, point * width, width);
            return values;
        }

        private static void AddStaticChannel(
            CpuGeometryData geometry, ReactiveModelContent content, ImportedStaticChannel channel)
        {
            string name = channel.attribute;
            if (string.IsNullOrWhiteSpace(name))
                throw new GeometryGenerationException(
                    $"Model '{content.modelName}': a static channel names no attribute.");
            float[] values = null;
            int width = 1;
            bool hasRange = false;
            float minimum = 0f, maximum = 1f;
            // Mass and deformation weight are standard streams, not extra attributes.
            if (name == AttributeIds.Mass.Value && content.masses.Length > 0)
                values = content.masses;
            else if (name == AttributeIds.DeformationWeight.Value && content.deformationWeights.Length > 0)
            {
                values = content.deformationWeights;
                hasRange = true;
            }
            else
            {
                foreach (ImportedAttribute attribute in content.attributes)
                {
                    if (attribute.id != name || !ChannelSource(content, attribute))
                        continue;
                    values = attribute.domain == AttributeDomain.Region
                        ? PerPoint(attribute, content.regionSet.pointRegions)
                        : attribute.values;
                    width = attribute.Width;
                    hasRange = attribute.hasRange;
                    minimum = attribute.minimum;
                    maximum = attribute.maximum;
                    break;
                }
            }
            if (values == null)
            {
                List<string> available = new();
                if (content.masses.Length > 0) available.Add(AttributeIds.Mass.Value);
                if (content.deformationWeights.Length > 0) available.Add(AttributeIds.DeformationWeight.Value);
                foreach (ImportedAttribute attribute in content.attributes)
                {
                    if (ChannelSource(content, attribute))
                        available.Add(attribute.id);
                }
                throw new GeometryGenerationException(
                    $"Model '{content.modelName}' has no per-point attribute '{name}' for a static channel. " +
                    (available.Count > 0 ? $"It has: {string.Join(", ", available)}." : "It has none."));
            }

            if (channel.normalise && width == 1 && hasRange && maximum > minimum)
            {
                float[] normalised = new float[values.Length];
                float scale = 1f / (maximum - minimum);
                for (int i = 0; i < values.Length; i++)
                    normalised[i] = Mathf.Clamp01((values[i] - minimum) * scale);
                values = normalised;
            }
            try
            {
                geometry.AddStaticChannel(
                    new VertexChannelDeclaration(name, channel.slot, channel.component, width), values);
            }
            catch (ArgumentException exception)
            {
                throw new GeometryGenerationException(
                    $"Model '{content.modelName}', static channel '{name}': {exception.Message}");
            }
        }
    }
}
