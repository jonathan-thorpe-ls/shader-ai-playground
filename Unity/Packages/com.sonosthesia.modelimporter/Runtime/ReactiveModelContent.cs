using System;
using Sonosthesia.ProcGeo;
using UnityEngine;

namespace Sonosthesia.ModelImporter
{
    /// <summary>
    /// A baked model: the welded point mesh the pipeline simulates and deforms, its
    /// attributes, the render vertices it was welded from, and the import report.
    /// Everything is in Unity space and ready to upload; nothing is computed at load.
    /// </summary>
    [Serializable]
    public sealed class ReactiveModelContent
    {
        public string modelName = string.Empty;

        // Welded point mesh: one vertex per Blender point.
        public Vector3[] positions = Array.Empty<Vector3>();
        public Vector3[] normals = Array.Empty<Vector3>();
        public Vector4[] tangents = Array.Empty<Vector4>();
        public Vector2[] coordinates = Array.Empty<Vector2>();
        public Vector3Int[] triangles = Array.Empty<Vector3Int>();
        /// <summary>One region id per triangle.</summary>
        public uint[] regions = Array.Empty<uint>();
        public int edgeCount;
        public int regionCount = 1;
        public bool closed;
        public Bounds bounds;

        /// <summary>Per-point mass, or empty when the model has none (the pipeline then uses 1).</summary>
        public float[] masses = Array.Empty<float>();
        /// <summary>Per-point deformation weight, or empty when the model has none.</summary>
        public float[] deformationWeights = Array.Empty<float>();
        public ImportedAttribute[] attributes = Array.Empty<ImportedAttribute>();

        /// <summary>Paths and binding baked from the model's bone chains; empty without an armature.</summary>
        public ImportedPathSet paths = new();
        /// <summary>The armature's animations, baked to the path samples. Empty for a model without any.</summary>
        public ImportedClip[] clips = Array.Empty<ImportedClip>();
        /// <summary>Region tables for the region pipeline; empty for a model without region ids.</summary>
        public ImportedRegionSet regionSet = new();
        /// <summary>Shape keys, one delta per point each; empty for a model without any.</summary>
        public ImportedShapeSet shapes = new();

        // Render vertices, as the file had them: a point is repeated wherever its
        // UVs, normals or region differ. Not used by welded import; kept so a later
        // split mode needs no re-export.
        /// <summary>The point each render vertex belongs to.</summary>
        public int[] renderPoints = Array.Empty<int>();
        public Vector3[] renderNormals = Array.Empty<Vector3>();
        public Vector4[] renderTangents = Array.Empty<Vector4>();
        public Vector2[] renderCoordinates = Array.Empty<Vector2>();
        public Vector3Int[] renderTriangles = Array.Empty<Vector3Int>();

        public ImportReport report = new();

        public int PointCount => positions.Length;

        /// <summary>The model's clips as the path pipeline takes them, or null when it has none.</summary>
        public PathClipSetData CreateClipSet()
        {
            if (clips.Length == 0 || !paths.HasPaths)
                return null;
            PathClipData[] data = new PathClipData[clips.Length];
            for (int index = 0; index < data.Length; index++)
                data[index] = clips[index].CreateClip();
            return new PathClipSetData(paths.SampleCount, data);
        }
        public int TriangleCount => triangles.Length;
        public int RenderVertexCount => renderPoints.Length;

        public bool TryFindAttribute(string id, out ImportedAttribute attribute)
        {
            foreach (ImportedAttribute candidate in attributes)
            {
                if (candidate.id == id)
                {
                    attribute = candidate;
                    return true;
                }
            }
            attribute = null;
            return false;
        }
    }

    /// <summary>One attribute carried by the model beyond the standard streams.</summary>
    [Serializable]
    public sealed class ImportedAttribute
    {
        public string id = string.Empty;
        /// <summary>The attribute's name in the file, for example <c>_STIFFNESS</c>.</summary>
        public string sourceName = string.Empty;
        public AttributeDomain domain;
        public AttributeFormat format;
        public AttributeInterpolation interpolation;
        public string unit = string.Empty;
        /// <summary>For vectors: direction, position, displacement or data.</summary>
        public string kind = string.Empty;
        public bool hasRange;
        public float minimum;
        public float maximum;
        /// <summary>Flattened values: <see cref="Width"/> per element, already in Unity space.</summary>
        public float[] values = Array.Empty<float>();

        public int Width => format switch
        {
            AttributeFormat.Float2 => 2,
            AttributeFormat.Float3 => 3,
            AttributeFormat.Float4 => 4,
            _ => 1
        };

        public int ElementCount => values.Length / Width;

        public AttributeDescriptor CreateDescriptor(string producer)
        {
            AttributeMetadata metadata = hasRange
                ? new AttributeMetadata(minimum, maximum, unit, producer)
                : new AttributeMetadata(unit, producer);
            return new AttributeDescriptor(
                new AttributeId(id), domain, format, interpolation, AttributeLifetime.Static, metadata);
        }

        /// <summary>The values as the array type <see cref="CpuGeometryData.AddAttribute"/> expects.</summary>
        public Array CreateArray()
        {
            int count = ElementCount;
            switch (format)
            {
                case AttributeFormat.Float:
                    return (float[])values.Clone();
                case AttributeFormat.UInt:
                {
                    uint[] result = new uint[count];
                    for (int i = 0; i < count; i++)
                        result[i] = (uint)Mathf.Max(0f, Mathf.Round(values[i]));
                    return result;
                }
                case AttributeFormat.Float2:
                {
                    Vector2[] result = new Vector2[count];
                    for (int i = 0; i < count; i++)
                        result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);
                    return result;
                }
                case AttributeFormat.Float3:
                {
                    Vector3[] result = new Vector3[count];
                    for (int i = 0; i < count; i++)
                        result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
                    return result;
                }
                case AttributeFormat.Float4:
                {
                    Vector4[] result = new Vector4[count];
                    for (int i = 0; i < count; i++)
                        result[i] = new Vector4(
                            values[i * 4], values[i * 4 + 1], values[i * 4 + 2], values[i * 4 + 3]);
                    return result;
                }
                default:
                    throw new NotSupportedException($"Imported attributes cannot be {format}.");
            }
        }
    }

    /// <summary>What the import found. Shown in the asset's Inspector.</summary>
    [Serializable]
    public sealed class ImportReport
    {
        /// <summary>False when the file was rejected; <see cref="errors"/> says why.</summary>
        public bool valid;
        public string[] errors = Array.Empty<string>();
        public string[] warnings = Array.Empty<string>();

        public int profile;
        public string blender = string.Empty;
        public string exporter = string.Empty;
        public string generator = string.Empty;

        public int points;
        public int renderVertices;
        public int triangles;
        public int edges;
        public int boundaryEdges;
        public int regions;
        /// <summary>Points used by triangles of more than one region; they stretch if the regions are moved apart.</summary>
        public int sharedRegionPoints;
        public bool closed;
        /// <summary>Points whose render vertices disagree on UV. Welded import keeps one UV, so seams are lost there.</summary>
        public int seamPoints;
        /// <summary>Points whose render vertices disagree on normal. Welded import averages them, so hard edges turn smooth.</summary>
        public int smoothedPoints;

        /// <summary>Deforming bones in the file; zero for an unskinned model.</summary>
        public int joints;
        public int paths;
        /// <summary>The paths came from curves (profile 2), not from bones.</summary>
        public bool curvePaths;
        /// <summary>Paths that close on themselves; only curves can carry them.</summary>
        public int closedPaths;
        public int pathSamples;
        /// <summary>Levels of attachment below the root paths.</summary>
        public int pathDepth;
        /// <summary>Points bound to more than four path samples before the smallest weights were dropped.</summary>
        public int trimmedPoints;
        /// <summary>Armature animations baked to the paths.</summary>
        public int clips;
        /// <summary>Shape keys carried as point attributes.</summary>
        public int shapes;
    }
}
