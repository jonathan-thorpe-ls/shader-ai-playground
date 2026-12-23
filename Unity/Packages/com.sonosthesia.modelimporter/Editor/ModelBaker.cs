using System;
using System.Collections.Generic;
using Sonosthesia.ModelImporter.Format;
using Sonosthesia.ProcGeo;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ModelImporter.Editor
{
    /// <summary>
    /// Turns a <see cref="ModelDocument"/> into a <see cref="ReactiveModelContent"/>:
    /// converts to Unity space, welds render vertices into points, maps attributes to
    /// the pipeline's descriptors and checks the result against the file's manifest.
    /// Throws <see cref="ModelFormatException"/> when the model cannot be accepted.
    /// </summary>
    /// <summary>Choices the importer offers per model file.</summary>
    [Serializable]
    public sealed class ModelBakeOptions
    {
        /// <summary>
        /// Path segments per bone. More gives path deformers a finer path to bend
        /// without adding bones in Blender; the extra samples lie on the bone.
        /// </summary>
        [Range(PathBaker.MinimumSamplesPerBone, PathBaker.MaximumSamplesPerBone)]
        public int samplesPerBone = 1;

        /// <summary>
        /// Frames per second the model's clips are baked at. Each clip uses the nearest
        /// rate that divides its length evenly. Playback blends between frames, so a
        /// slow clip needs few.
        /// </summary>
        [Range(ClipBaker.MinimumFrameRate, ClipBaker.MaximumFrameRate)]
        public float clipFrameRate = ClipBaker.DefaultFrameRate;
    }

    [NoAutoStaticsCleanup]
    public static class ModelBaker
    {
        private const float PositionTolerance = 1e-5f;
        private const float CoordinateTolerance = 1e-5f;
        private const float AttributeTolerance = 1e-5f;
        private const float ShapeTolerance = 1e-5f;
        /// <summary>Cosine of one degree: render normals closer than this count as equal.</summary>
        private const float NormalAgreement = 0.99985f;
        private const float MaximumExactInteger = 16777216f;
        /// <summary>Share of a point's skin weight that may be dropped without a warning.</summary>
        private const float TrimmedWeightWarning = 0.15f;
        /// <summary>The per-region direction a model may carry to say which way each region lifts.</summary>
        public const string RegionAxisId = "RegionAxis";

        /// <summary>Attribute ids the pipeline creates itself; a model cannot redefine them.</summary>
        private static readonly HashSet<string> ReservedIds = new()
        {
            AttributeIds.RestPosition.Value, AttributeIds.RestNormal.Value, AttributeIds.RestTangent.Value,
            AttributeIds.LocalCoord.Value, AttributeIds.Mass.Value, AttributeIds.DeformationWeight.Value,
            AttributeIds.RegionId.Value, AttributeIds.BoundaryWeight.Value, AttributeIds.NeighbourCount.Value,
            AttributeIds.Curvature.Value, AttributeIds.EdgeRestLength.Value
        };

        // ------------------------------------------------------------------
        // Space conversions. Blender is right-handed with Z up; glTF is
        // right-handed with Y up; Unity is left-handed with Y up. The exporter
        // converts the standard streams to glTF space but writes custom vectors
        // unchanged, so there are two conversions, and they agree:
        // Blender (x, y, z) -> glTF (x, z, -y) -> Unity (-x, z, -y).
        // ------------------------------------------------------------------

        public static Vector3 GltfToUnity(float x, float y, float z) => new(-x, y, z);

        public static Vector3 BlenderToUnity(float x, float y, float z) => new(-x, z, -y);

        /// <summary>
        /// Whether a three-component attribute of this kind is turned from Blender's axes into
        /// Unity's: directions, positions and displacements are; data is left as it is. The
        /// change of axes is linear, so a displacement keeps its length.
        /// </summary>
        public static bool ConvertsAxes(string kind) =>
            kind == "direction" || kind == "position" || kind == "displacement";

        public static ReactiveModelContent Bake(ModelDocument document) => Bake(document, new ModelBakeOptions());

        public static ReactiveModelContent Bake(ModelDocument document, ModelBakeOptions options)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (options == null) throw new ArgumentNullException(nameof(options));
            List<string> warnings = new();

            WeldedSurface surface = Weld(document, warnings);
            Vector3[] positions = surface.Positions;
            int pointCount = positions.Length;
            TriangleTopologySummary topology = ReadTriangles(
                document, surface.RenderPoints, pointCount, out Vector3Int[] triangles, out Vector3Int[] renderTriangles);
            int triangleCount = triangles.Length;
            uint[] regions = ReadRegions(document, renderTriangles, out bool hasRegions, out int regionCount);
            AttributeValues values = ReadAttributes(document, surface, renderTriangles, hasRegions, regions, regionCount, warnings);
            List<ImportedAttribute> attributes = values.Attributes;

            // --- The file's own account of itself -----------------------------
            ModelManifest manifest = document.Manifest
                ?? throw new ModelFormatException("The model has no manifest.");
            RequireManifest("points", manifest.Points, pointCount);
            RequireManifest("triangles", manifest.Triangles, triangleCount);
            RequireManifest("edges", manifest.Edges, topology.EdgeCount);
            RequireManifest("regions", manifest.Regions, regionCount);
            RequireManifest("joints", manifest.Joints, document.Skin?.Joints.Count ?? 0);
            if (manifest.Paths >= 0 && document.Curves != null)
                RequireManifest("curve paths", manifest.Paths, document.Curves.Paths.Count);
            if (manifest.Samples >= 0 && document.Curves != null)
                RequireManifest("curve samples", manifest.Samples, document.Curves.PathIds.Length);
            ImportedShapeSet shapes = BakeShapes(values.ShapeDeltas, manifest.Shapes, pointCount);
            if (manifest.Closed != topology.Closed)
                throw new ModelFormatException(
                    $"The manifest says the surface is {(manifest.Closed ? "closed" : "open")}, " +
                    $"but it has {topology.BoundaryEdgeCount} boundary edge(s).");

            Bounds bounds = new(positions[0], Vector3.zero);
            foreach (Vector3 position in positions)
                bounds.Encapsulate(position);

            // --- Region tables ----------------------------------------------------
            ImportedRegionSet regionSet = hasRegions
                ? BakeRegions(positions, triangles, regions, regionCount, bounds.center, attributes)
                : new ImportedRegionSet();

            BakedPaths baked = BakePaths(document, options, positions, surface.FirstRender, values, warnings);

            int seamPoints = Count(surface.Seam);
            int smoothedPoints = Count(surface.Smoothed);
            if (seamPoints > 0)
                warnings.Add(
                    $"{seamPoints} point(s) lie on a UV seam. Welded import keeps one UV per point, " +
                    "so textures will smear across the seam.");
            if (smoothedPoints > 0)
                warnings.Add(
                    $"{smoothedPoints} point(s) lie on a hard edge. Welded import averages their normals, " +
                    "so the edge is shaded smooth.");

            return new ReactiveModelContent
            {
                modelName = document.Name,
                positions = positions,
                normals = surface.Normals,
                tangents = surface.Tangents,
                coordinates = surface.Coordinates,
                triangles = triangles,
                regions = regions,
                edgeCount = topology.EdgeCount,
                regionCount = regionCount,
                closed = topology.Closed,
                bounds = bounds,
                masses = values.Masses,
                deformationWeights = values.DeformationWeights,
                attributes = attributes.ToArray(),
                paths = baked.Paths,
                clips = baked.Clips,
                regionSet = regionSet,
                shapes = shapes,
                renderPoints = surface.RenderPoints,
                renderNormals = surface.RenderNormals,
                renderTangents = surface.RenderTangents,
                renderCoordinates = surface.RenderCoordinates,
                renderTriangles = renderTriangles,
                report = new ImportReport
                {
                    valid = true,
                    warnings = warnings.ToArray(),
                    profile = document.Profile,
                    blender = document.Blender ?? string.Empty,
                    exporter = document.Exporter ?? string.Empty,
                    generator = document.Generator ?? string.Empty,
                    points = pointCount,
                    renderVertices = document.RenderVertexCount,
                    triangles = triangleCount,
                    edges = topology.EdgeCount,
                    boundaryEdges = topology.BoundaryEdgeCount,
                    regions = regionCount,
                    sharedRegionPoints = regionSet.sharedPoints,
                    closed = topology.Closed,
                    seamPoints = seamPoints,
                    smoothedPoints = smoothedPoints,
                    joints = document.Skin?.Joints.Count ?? 0,
                    paths = baked.Paths.PathCount,
                    curvePaths = document.Curves != null,
                    closedPaths = baked.ClosedPaths,
                    pathSamples = baked.Paths.SampleCount,
                    pathDepth = baked.Depth,
                    trimmedPoints = baked.TrimmedPoints,
                    clips = baked.Clips.Length,
                    shapes = shapes.Count
                }
            };
        }

        /// <summary>The file's render vertices in Unity space, and the points they are welded into.</summary>
        private sealed class WeldedSurface
        {
            public int[] RenderPoints;
            /// <summary>For each point, the first render vertex that is it.</summary>
            public int[] FirstRender;
            public Vector3[] RenderNormals;
            public Vector4[] RenderTangents;
            public Vector2[] RenderCoordinates;
            public Vector3[] Positions;
            public Vector3[] Normals;
            public Vector4[] Tangents;
            public Vector2[] Coordinates;
            public bool[] Seam;
            public bool[] Smoothed;
        }

        private static WeldedSurface Weld(ModelDocument document, List<string> warnings)
        {
            int renderCount = document.RenderVertexCount;
            ModelAttribute pointIds = document.FindRole(ModelRoles.PointId)
                ?? throw new ModelFormatException("The model has no point id attribute.");
            int[] renderPoints = WeldMap(pointIds, renderCount, out int pointCount, out int missingIds);
            if (missingIds > 0)
                warnings.Add(
                    $"{missingIds} point id(s) below the highest are absent from the file; " +
                    "points were renumbered. Loose points are not exported.");

            int[] firstRender = new int[pointCount];
            Array.Fill(firstRender, -1);
            for (int render = 0; render < renderCount; render++)
            {
                if (firstRender[renderPoints[render]] < 0)
                    firstRender[renderPoints[render]] = render;
            }

            Vector3[] renderPositions = new Vector3[renderCount];
            Vector3[] renderNormals = new Vector3[renderCount];
            Vector4[] renderTangents = new Vector4[renderCount];
            Vector2[] renderCoordinates = new Vector2[renderCount];
            bool hasTangents = document.Tangents != null;
            bool hasCoordinates = document.Coordinates != null;
            for (int render = 0; render < renderCount; render++)
            {
                renderPositions[render] = GltfToUnity(
                    document.Positions[render * 3], document.Positions[render * 3 + 1],
                    document.Positions[render * 3 + 2]);
                renderNormals[render] = GltfToUnity(
                    document.Normals[render * 3], document.Normals[render * 3 + 1],
                    document.Normals[render * 3 + 2]).normalized;
                if (hasTangents)
                {
                    // Mirroring reverses the cross product that builds the bitangent,
                    // so the handedness sign flips with it.
                    Vector3 tangent = GltfToUnity(
                        document.Tangents[render * 4], document.Tangents[render * 4 + 1],
                        document.Tangents[render * 4 + 2]);
                    renderTangents[render] = new Vector4(
                        tangent.x, tangent.y, tangent.z, -document.Tangents[render * 4 + 3]);
                }
                if (hasCoordinates)
                {
                    // glTF puts the UV origin at the top left, Unity at the bottom left.
                    renderCoordinates[render] = new Vector2(
                        document.Coordinates[render * 2], 1f - document.Coordinates[render * 2 + 1]);
                }
            }
            RequireFinite(renderPositions);

            Vector3[] positions = new Vector3[pointCount];
            Vector3[] normalSums = new Vector3[pointCount];
            Vector3[] tangentSums = new Vector3[pointCount];
            Vector2[] coordinates = new Vector2[pointCount];
            bool[] seam = new bool[pointCount];
            bool[] smoothed = new bool[pointCount];
            for (int point = 0; point < pointCount; point++)
            {
                positions[point] = renderPositions[firstRender[point]];
                coordinates[point] = renderCoordinates[firstRender[point]];
            }
            for (int render = 0; render < renderCount; render++)
            {
                int point = renderPoints[render];
                int first = firstRender[point];
                Vector3 offset = renderPositions[render] - positions[point];
                if (Mathf.Abs(offset.x) > PositionTolerance || Mathf.Abs(offset.y) > PositionTolerance ||
                    Mathf.Abs(offset.z) > PositionTolerance)
                    throw new ModelFormatException(
                        $"Vertices that share point id {PointId(pointIds, render)} are at different positions. " +
                        "Point ids were not written on the final mesh.");
                normalSums[point] += renderNormals[render];
                tangentSums[point] += (Vector3)renderTangents[render];
                if (Vector3.Dot(renderNormals[render], renderNormals[first]) < NormalAgreement)
                    smoothed[point] = true;
                if (Mathf.Abs(renderCoordinates[render].x - renderCoordinates[first].x) > CoordinateTolerance ||
                    Mathf.Abs(renderCoordinates[render].y - renderCoordinates[first].y) > CoordinateTolerance)
                    seam[point] = true;
            }

            Vector3[] normals = new Vector3[pointCount];
            Vector4[] tangents = new Vector4[pointCount];
            for (int point = 0; point < pointCount; point++)
            {
                Vector3 normal = normalSums[point].normalized;
                if (normal == Vector3.zero)
                    normal = renderNormals[firstRender[point]];
                if (normal == Vector3.zero)
                    normal = Vector3.up;
                normals[point] = normal;
                Vector3 tangent = Vector3.ProjectOnPlane(tangentSums[point], normal).normalized;
                if (tangent == Vector3.zero)
                    tangent = AnyPerpendicular(normal);
                float sign = hasTangents ? renderTangents[firstRender[point]].w : 1f;
                tangents[point] = new Vector4(tangent.x, tangent.y, tangent.z, sign < 0f ? -1f : 1f);
            }
            if (!hasTangents)
                warnings.Add("The file has no tangents; arbitrary ones were generated.");
            if (!hasCoordinates)
                warnings.Add("The file has no UV map; coordinates are zero.");

            return new WeldedSurface
            {
                RenderPoints = renderPoints,
                FirstRender = firstRender,
                RenderNormals = renderNormals,
                RenderTangents = renderTangents,
                RenderCoordinates = renderCoordinates,
                Positions = positions,
                Normals = normals,
                Tangents = tangents,
                Coordinates = coordinates,
                Seam = seam,
                Smoothed = smoothed
            };
        }

        private static TriangleTopologySummary ReadTriangles(
            ModelDocument document, int[] renderPoints, int pointCount, out Vector3Int[] triangles, out Vector3Int[] renderTriangles)
        {
            int triangleCount = document.Indices.Length / 3;
            triangles = new Vector3Int[triangleCount];
            renderTriangles = new Vector3Int[triangleCount];
            for (int triangle = 0; triangle < triangleCount; triangle++)
            {
                // Mirroring turns the surface inside out; swapping two corners turns
                // it back.
                int a = document.Indices[triangle * 3];
                int b = document.Indices[triangle * 3 + 2];
                int c = document.Indices[triangle * 3 + 1];
                renderTriangles[triangle] = new Vector3Int(a, b, c);
                triangles[triangle] = new Vector3Int(renderPoints[a], renderPoints[b], renderPoints[c]);
            }

            TriangleTopologySummary topology = TriangleTopology.Analyse(triangles, pointCount);
            if (topology.DegenerateTriangleCount > 0)
                throw new ModelFormatException(
                    $"{topology.DegenerateTriangleCount} triangle(s) use a point twice after welding; " +
                    $"the first is triangle {topology.FirstDegenerateTriangle}.");
            if (topology.NonManifoldEdgeCount > 0)
                throw new ModelFormatException(
                    $"{topology.NonManifoldEdgeCount} edge(s) are shared by more than two triangles; the first " +
                    $"joins points {topology.FirstNonManifoldEdge.x} and {topology.FirstNonManifoldEdge.y}.");
            if (topology.InconsistentEdgeCount > 0)
                throw new ModelFormatException(
                    $"{topology.InconsistentEdgeCount} edge(s) join triangles that face opposite ways. " +
                    "Recalculate the normals in Blender.");
            return topology;
        }

        /// <summary>The region of each triangle, all 0 in a model without regions.</summary>
        private static uint[] ReadRegions(ModelDocument document, Vector3Int[] renderTriangles, out bool hasRegions, out int regionCount)
        {
            int triangleCount = renderTriangles.Length;
            uint[] regions = new uint[triangleCount];
            regionCount = 1;
            ModelAttribute regionAttribute = document.FindRole(ModelRoles.RegionId);
            hasRegions = regionAttribute != null;
            if (hasRegions)
            {
                float[] perTriangle = PerTriangle(regionAttribute, renderTriangles, 1);
                RequireWholeNumbers(regionAttribute, perTriangle);
                uint highest = 0;
                for (int triangle = 0; triangle < triangleCount; triangle++)
                {
                    regions[triangle] = (uint)perTriangle[triangle];
                    highest = Math.Max(highest, regions[triangle]);
                }
                regionCount = (int)highest + 1;
            }
            return regions;
        }

        /// <summary>The file's attributes, sorted by what the bake does with them.</summary>
        private sealed class AttributeValues
        {
            public float[] Masses = Array.Empty<float>();
            public float[] DeformationWeights = Array.Empty<float>();
            public float[] CurvePathIds;
            public float[] CurveParameters;
            public readonly List<ImportedAttribute> Attributes = new();
            public readonly List<(string Name, float[] Values)> ShapeDeltas = new();
        }

        private static AttributeValues ReadAttributes(
            ModelDocument document, WeldedSurface surface, Vector3Int[] renderTriangles, bool hasRegions, uint[] regions, int regionCount,
            List<string> warnings)
        {
            AttributeValues result = new();
            foreach (ModelAttribute source in document.Attributes)
            {
                if (source.Role == ModelRoles.PointId || source.Role == ModelRoles.RegionId)
                    continue;
                bool perPoint = source.Domain == "Vertex";
                bool perRegion = source.Domain == "Region";
                float[] values = perPoint
                    ? PerPoint(source, surface.RenderPoints, surface.FirstRender, surface.Positions.Length, warnings)
                    : PerTriangle(source, renderTriangles, source.Width);
                if (perRegion)
                {
                    if (!hasRegions)
                        throw new ModelFormatException(
                            $"{source.FileName} is declared per region, but the model has no region ids.");
                    values = PerRegion(source, values, regions, regionCount);
                }
                RequireFinite(source, values);
                if (source.Format == "UInt")
                    RequireWholeNumbers(source, values);
                if (source.Width == 3 && ConvertsAxes(source.Kind))
                {
                    for (int index = 0; index < values.Length; index += 3)
                    {
                        Vector3 converted = BlenderToUnity(values[index], values[index + 1], values[index + 2]);
                        values[index] = converted.x;
                        values[index + 1] = converted.y;
                        values[index + 2] = converted.z;
                    }
                }
                WarnOutsideRange(source, values, warnings);

                if (source.Role == ModelRoles.Shape)
                {
                    result.ShapeDeltas.Add((source.Shape, values));
                    continue;
                }
                if (source.Role == ModelRoles.PathId || source.Role == ModelRoles.PathParameter)
                {
                    if (!perPoint || source.Width != 1)
                        throw new ModelFormatException($"{source.FileName} must be a per-point scalar.");
                    if (source.Role == ModelRoles.PathId)
                        result.CurvePathIds = values;
                    else
                        result.CurveParameters = values;
                    continue;
                }
                if (source.Role == ModelRoles.Mass || source.Role == ModelRoles.DeformationWeight)
                {
                    if (!perPoint || source.Format != "Float")
                        throw new ModelFormatException($"{source.FileName} must be a per-point scalar.");
                    if (source.Role == ModelRoles.Mass)
                    {
                        foreach (float mass in values)
                        {
                            if (!(mass > 0f))
                                throw new ModelFormatException($"{source.FileName} holds a mass that is not positive.");
                        }
                        result.Masses = values;
                    }
                    else
                        result.DeformationWeights = values;
                    continue;
                }
                if (!string.IsNullOrEmpty(source.Role))
                    throw new ModelFormatException($"{source.FileName} has unknown role '{source.Role}'.");
                if (ReservedIds.Contains(source.Id))
                    throw new ModelFormatException(
                        $"{source.FileName} maps to '{source.Id}', which the pipeline computes itself.");

                result.Attributes.Add(new ImportedAttribute
                {
                    id = source.Id,
                    sourceName = source.FileName,
                    domain = perPoint
                        ? AttributeDomain.Vertex
                        : perRegion ? AttributeDomain.Region : AttributeDomain.Primitive,
                    format = ParseFormat(source.Format),
                    interpolation = source.Interpolation == "Flat"
                        ? AttributeInterpolation.Flat
                        : AttributeInterpolation.Smooth,
                    unit = source.Unit,
                    kind = source.Kind,
                    hasRange = source.HasRange,
                    minimum = source.Minimum,
                    maximum = source.Maximum,
                    values = values
                });
            }
            return result;
        }

        /// <summary>The paths of the model's bones or of its curves, and the clips of its bones.</summary>
        private sealed class BakedPaths
        {
            public ImportedPathSet Paths = new();
            public ImportedClip[] Clips = Array.Empty<ImportedClip>();
            public int Depth;
            public int TrimmedPoints;
            public int ClosedPaths;
        }

        private static BakedPaths BakePaths(
            ModelDocument document, ModelBakeOptions options, Vector3[] positions, int[] firstRender, AttributeValues values,
            List<string> warnings)
        {
            BakedPaths result = new();
            if (document.Skin != null)
            {
                PathBaker.Result baked = PathBaker.Bake(
                    document.Skin, positions, firstRender,
                    Mathf.Clamp(options.samplesPerBone, PathBaker.MinimumSamplesPerBone, PathBaker.MaximumSamplesPerBone));
                result.Paths = baked.Paths;
                result.Depth = baked.Depth;
                result.TrimmedPoints = baked.TrimmedPoints;
                // Four bones touch up to eight samples, so trimming to four is routine
                // and only worth a warning when it throws real weight away.
                if (baked.LargestTrimmedWeight > TrimmedWeightWarning)
                    warnings.Add(
                        $"{result.TrimmedPoints} point(s) were bound to more than four path samples, and one lost " +
                        $"{Mathf.RoundToInt(baked.LargestTrimmedWeight * 100f)}% of its weight when the smallest were dropped. " +
                        "Use fewer or tighter bone influences there.");
                result.Clips = ClipBaker.Bake(
                    document.Skin, baked,
                    Mathf.Clamp(options.clipFrameRate, ClipBaker.MinimumFrameRate, ClipBaker.MaximumFrameRate),
                    document.Manifest.ClipProbes,
                    warnings);
            }
            if (document.Curves != null)
            {
                if (values.CurvePathIds == null || values.CurveParameters == null)
                    throw new ModelFormatException(
                        "The file carries curve paths, but its points have no path id and parameter to bind them.");
                CurvePathBaker.Result baked = CurvePathBaker.Bake(document.Curves, values.CurvePathIds, values.CurveParameters);
                result.Paths = baked.Paths;
                result.Depth = baked.Depth;
                result.ClosedPaths = baked.ClosedPaths;
                int[] bound = CurvePathBaker.PointsPerPath(document.Curves.Paths.Count, values.CurvePathIds);
                List<string> unbound = new();
                for (int path = 0; path < bound.Length; path++)
                {
                    if (bound[path] == 0)
                        unbound.Add(document.Curves.Paths[path].Name);
                }
                if (unbound.Count > 0)
                    warnings.Add($"No point is bound to the curve path(s) {string.Join(", ", unbound)}.");
            }
            else if (values.CurvePathIds != null || values.CurveParameters != null)
                throw new ModelFormatException(
                    "The points carry curve path bindings, but the file has no curve paths.");
            RequireClips(document.Manifest.Clips, result.Clips);
            return result;
        }

        /// <summary>
        /// The shape keys, dense, in the manifest's order, checked against what Blender
        /// measured: the same names, the same number of points moved, the same longest delta.
        /// </summary>
        private static ImportedShapeSet BakeShapes(
            List<(string Name, float[] Values)> found, ModelShapeSummary[] expected, int pointCount)
        {
            if (found.Count != expected.Length)
                throw new ModelFormatException(
                    $"The file carries {found.Count} shape key attribute(s); the manifest lists {expected.Length}.");
            ImportedShapeSet shapes = new()
            {
                names = new string[expected.Length],
                largest = new float[expected.Length],
                moving = new int[expected.Length],
                deltas = new Vector3[expected.Length * pointCount],
                pointCount = pointCount
            };
            for (int shape = 0; shape < expected.Length; shape++)
            {
                ModelShapeSummary summary = expected[shape];
                int index = found.FindIndex(entry => entry.Name == summary.Name);
                if (index < 0)
                    throw new ModelFormatException($"The manifest lists shape '{summary.Name}', which the file does not carry.");
                float[] values = found[index].Values;
                float largest = 0f;
                int moving = 0;
                for (int point = 0; point < pointCount; point++)
                {
                    Vector3 delta = new(values[point * 3], values[point * 3 + 1], values[point * 3 + 2]);
                    shapes.deltas[shape * pointCount + point] = delta;
                    float length = delta.magnitude;
                    largest = Mathf.Max(largest, length);
                    if (length > ModelReader.ShapeMovingThreshold)
                        moving++;
                }
                if (moving != summary.Moving)
                    throw new ModelFormatException(
                        $"Shape '{summary.Name}' moves {moving} point(s); Blender counted {summary.Moving}.");
                if (Mathf.Abs(largest - summary.Largest) > ShapeTolerance)
                    throw new ModelFormatException(
                        $"Shape '{summary.Name}' moves a point at most {largest} m; Blender measured {summary.Largest} m.");
                shapes.names[shape] = summary.Name;
                shapes.largest[shape] = largest;
                shapes.moving[shape] = moving;
            }
            return shapes;
        }

        /// <summary>Content for a file that was rejected: no geometry, one error.</summary>
        public static ReactiveModelContent Failed(string name, string error) => new()
        {
            modelName = name ?? string.Empty,
            report = new ImportReport { valid = false, errors = new[] { error } }
        };

        /// <summary>
        /// The point index of every render vertex. Blender point indices are dense, but
        /// points outside every face are not exported, so ids are renumbered in order.
        /// </summary>
        private static int[] WeldMap(ModelAttribute pointIds, int renderCount, out int pointCount, out int missing)
        {
            int highest = -1;
            for (int render = 0; render < renderCount; render++)
            {
                float value = pointIds.Values[render];
                if (!(value >= 0f) || value >= MaximumExactInteger || value != Mathf.Floor(value))
                    throw new ModelFormatException(
                        $"{pointIds.FileName} holds {value}, which is not a point index. " +
                        "Something interpolated the ids after they were written.");
                highest = Math.Max(highest, (int)value);
            }
            int[] dense = new int[highest + 1];
            for (int render = 0; render < renderCount; render++)
                dense[(int)pointIds.Values[render]] = 1;
            pointCount = 0;
            for (int id = 0; id <= highest; id++)
                dense[id] = dense[id] == 1 ? pointCount++ : -1;
            missing = highest + 1 - pointCount;
            int[] renderPoints = new int[renderCount];
            for (int render = 0; render < renderCount; render++)
                renderPoints[render] = dense[(int)pointIds.Values[render]];
            return renderPoints;
        }

        private static int PointId(ModelAttribute pointIds, int render) => (int)pointIds.Values[render];

        /// <summary>One element per point, taken from its first render vertex.</summary>
        private static float[] PerPoint(
            ModelAttribute source, int[] renderPoints, int[] firstRender, int pointCount, List<string> warnings)
        {
            int width = source.Width;
            float[] values = new float[pointCount * width];
            for (int point = 0; point < pointCount; point++)
                Array.Copy(source.Values, firstRender[point] * width, values, point * width, width);
            bool[] disagrees = new bool[pointCount];
            for (int render = 0; render < renderPoints.Length; render++)
            {
                int point = renderPoints[render];
                for (int component = 0; component < width; component++)
                {
                    if (Mathf.Abs(source.Values[render * width + component] - values[point * width + component]) <=
                        AttributeTolerance)
                        continue;
                    disagrees[point] = true;
                    break;
                }
            }
            int disagreeing = Count(disagrees);
            if (disagreeing > 0)
                warnings.Add(
                    $"{source.FileName} is declared per point but differs between the vertices of " +
                    $"{disagreeing} point(s); one value per point was kept.");
            return values;
        }

        /// <summary>One element per triangle; its three corners must agree.</summary>
        private static float[] PerTriangle(ModelAttribute source, Vector3Int[] renderTriangles, int width)
        {
            if (source.Domain == "Vertex")
                throw new ModelFormatException($"{source.FileName} must be a per-face attribute.");
            float[] values = new float[renderTriangles.Length * width];
            for (int triangle = 0; triangle < renderTriangles.Length; triangle++)
            {
                Vector3Int corners = renderTriangles[triangle];
                for (int component = 0; component < width; component++)
                {
                    float value = source.Values[corners.x * width + component];
                    if (Mathf.Abs(source.Values[corners.y * width + component] - value) > AttributeTolerance ||
                        Mathf.Abs(source.Values[corners.z * width + component] - value) > AttributeTolerance)
                        throw new ModelFormatException(
                            $"{source.FileName} is declared per face, but the corners of triangle {triangle} disagree.");
                    values[triangle * width + component] = value;
                }
            }
            return values;
        }

        /// <summary>
        /// One element per region from one per triangle. The file stores a per-region
        /// value on every face of the region, and they must agree.
        /// </summary>
        private static float[] PerRegion(ModelAttribute source, float[] perTriangle, uint[] regions, int regionCount)
        {
            int width = source.Width;
            float[] values = new float[regionCount * width];
            bool[] seen = new bool[regionCount];
            for (int triangle = 0; triangle < regions.Length; triangle++)
            {
                int region = (int)regions[triangle];
                if (!seen[region])
                {
                    seen[region] = true;
                    Array.Copy(perTriangle, triangle * width, values, region * width, width);
                    continue;
                }
                for (int component = 0; component < width; component++)
                {
                    if (Mathf.Abs(perTriangle[triangle * width + component] - values[region * width + component]) >
                        AttributeTolerance)
                        throw new ModelFormatException(
                            $"{source.FileName} is declared per region, but the faces of region {region} disagree.");
                }
            }
            for (int region = 0; region < regionCount; region++)
            {
                if (!seen[region])
                    throw new ModelFormatException(
                        $"Region {region} has no faces, so {source.FileName} has no value for it.");
            }
            return values;
        }

        /// <summary>
        /// What the region pipeline needs to move the model as pieces. A centre is the
        /// area-weighted middle of the region's triangles. An axis is the model's own
        /// RegionAxis where it has one: the mean normal of a closed piece is zero, so it
        /// cannot be measured. Without it the axis points away from the model's middle.
        /// </summary>
        private static ImportedRegionSet BakeRegions(
            Vector3[] positions, Vector3Int[] triangles, uint[] regions, int regionCount, Vector3 middle,
            List<ImportedAttribute> attributes)
        {
            uint[] pointRegions = RegionBindingData.VertexRegionsFromTriangles(
                triangles, regions, positions.Length, out int sharedPoints);
            float[] areas = new float[regionCount];
            Vector3[] centres = new Vector3[regionCount];
            for (int triangle = 0; triangle < triangles.Length; triangle++)
            {
                Vector3Int corners = triangles[triangle];
                Vector3 a = positions[corners.x];
                Vector3 b = positions[corners.y];
                Vector3 c = positions[corners.z];
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                areas[regions[triangle]] += area;
                centres[regions[triangle]] += (a + b + c) * (area / 3f);
            }
            Vector3[] sums = new Vector3[regionCount];
            int[] counts = new int[regionCount];
            for (int point = 0; point < positions.Length; point++)
            {
                sums[pointRegions[point]] += positions[point];
                counts[pointRegions[point]]++;
            }
            for (int region = 0; region < regionCount; region++)
            {
                if (areas[region] > 1e-12f)
                    centres[region] /= areas[region];
                else
                    centres[region] = counts[region] > 0 ? sums[region] / counts[region] : middle;
            }
            float[] radii = new float[regionCount];
            for (int point = 0; point < positions.Length; point++)
            {
                int region = (int)pointRegions[point];
                radii[region] = Mathf.Max(radii[region], Vector3.Distance(positions[point], centres[region]));
            }

            ImportedAttribute authored = attributes.Find(attribute =>
                attribute.id == RegionAxisId && attribute.domain == AttributeDomain.Region &&
                attribute.format == AttributeFormat.Float3);
            Vector3[] axes = new Vector3[regionCount];
            for (int region = 0; region < regionCount; region++)
            {
                Vector3 axis = authored != null
                    ? new Vector3(
                        authored.values[region * 3], authored.values[region * 3 + 1], authored.values[region * 3 + 2])
                    : Vector3.zero;
                if (axis.sqrMagnitude < 1e-12f)
                    axis = centres[region] - middle;
                axes[region] = axis.sqrMagnitude < 1e-12f ? Vector3.up : axis.normalized;
            }
            return new ImportedRegionSet
            {
                pointRegions = pointRegions,
                centres = centres,
                axes = axes,
                radii = radii,
                areas = areas,
                sharedPoints = sharedPoints,
                authoredAxes = authored != null
            };
        }

        private static AttributeFormat ParseFormat(string format) => format switch
        {
            "Float" => AttributeFormat.Float,
            "Float2" => AttributeFormat.Float2,
            "Float3" => AttributeFormat.Float3,
            "Float4" => AttributeFormat.Float4,
            "UInt" => AttributeFormat.UInt,
            _ => throw new ModelFormatException($"Unknown attribute format '{format}'.")
        };

        private static void RequireManifest(string what, int expected, int actual)
        {
            if (expected != actual)
                throw new ModelFormatException(
                    $"The manifest promises {expected} {what}, but the file yields {actual} after welding.");
        }

        /// <summary>The manifest names the clips the recipe made; the file must hold exactly those.</summary>
        private static void RequireClips(string[] promised, ImportedClip[] clips)
        {
            promised ??= Array.Empty<string>();
            foreach (string name in promised)
            {
                if (Array.FindIndex(clips, clip => clip.name == name) < 0)
                    throw new ModelFormatException(
                        $"The manifest promises clip '{name}', but the file has no animation of that name.");
            }
            foreach (ImportedClip clip in clips)
            {
                if (Array.IndexOf(promised, clip.name) < 0)
                    throw new ModelFormatException(
                        $"The file has an animation '{clip.name}' that the manifest does not list.");
            }
        }

        private static void RequireWholeNumbers(ModelAttribute source, float[] values)
        {
            foreach (float value in values)
            {
                if (!(value >= 0f) || value >= MaximumExactInteger || value != Mathf.Floor(value))
                    throw new ModelFormatException(
                        $"{source.FileName} is an integer attribute but holds {value}.");
            }
        }

        private static void RequireFinite(ModelAttribute source, float[] values)
        {
            foreach (float value in values)
            {
                if (float.IsNaN(value) || float.IsInfinity(value))
                    throw new ModelFormatException($"{source.FileName} holds a value that is not finite.");
            }
        }

        private static void RequireFinite(Vector3[] positions)
        {
            foreach (Vector3 position in positions)
            {
                if (float.IsNaN(position.x + position.y + position.z) ||
                    float.IsInfinity(position.x + position.y + position.z))
                    throw new ModelFormatException("A vertex position is not finite.");
            }
        }

        private static void WarnOutsideRange(ModelAttribute source, float[] values, List<string> warnings)
        {
            if (!source.HasRange)
                return;
            int outside = 0;
            foreach (float value in values)
            {
                if (value < source.Minimum - AttributeTolerance || value > source.Maximum + AttributeTolerance)
                    outside++;
            }
            if (outside > 0)
                warnings.Add(
                    $"{source.FileName} has {outside} value(s) outside its declared range " +
                    $"[{source.Minimum}, {source.Maximum}].");
        }

        private static Vector3 AnyPerpendicular(Vector3 normal)
        {
            Vector3 axis = Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right;
            return Vector3.Cross(axis, normal).normalized;
        }

        private static int Count(bool[] flags)
        {
            int count = 0;
            foreach (bool flag in flags)
            {
                if (flag)
                    count++;
            }
            return count;
        }
    }
}
