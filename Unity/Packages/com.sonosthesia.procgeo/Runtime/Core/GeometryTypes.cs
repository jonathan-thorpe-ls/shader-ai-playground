using System;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public enum PrimitiveTopology
    {
        Triangles,
        Lines,
        Points
    }

    public enum AttributeDomain
    {
        Vertex,
        Corner,
        Edge,
        Primitive,
        Region,
        Geometry
    }

    public enum AttributeFormat
    {
        Float,
        Float2,
        Float3,
        Float4,
        UInt,
        UInt2
    }

    public enum AttributeInterpolation
    {
        Smooth,
        Flat
    }

    public enum AttributeLifetime
    {
        Static,
        Dynamic
    }

    [Flags]
    public enum GeometryFlags : uint
    {
        None = 0,
        Manifold = 1 << 0,
        Closed = 1 << 1,
        OrderedOneRing = 1 << 2,
        HasBoundary = 1 << 3,
        ValidationFailed = 1 << 4
    }

    [Serializable]
    public readonly struct AttributeId : IEquatable<AttributeId>
    {
        public AttributeId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Attribute id cannot be empty.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(AttributeId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is AttributeId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
        public override string ToString() => Value;
    }

    [NoAutoStaticsCleanup]
    public static class AttributeIds
    {
        public static readonly AttributeId RestPosition = new("RestPosition");
        public static readonly AttributeId RestNormal = new("RestNormal");
        public static readonly AttributeId Mass = new("Mass");
        public static readonly AttributeId RestTangent = new("RestTangent");
        public static readonly AttributeId LocalCoord = new("LocalCoord");
        public static readonly AttributeId RegionId = new("RegionId");
        public static readonly AttributeId BoundaryWeight = new("BoundaryWeight");
        public static readonly AttributeId NeighbourCount = new("NeighbourCount");
        public static readonly AttributeId Curvature = new("Curvature");
        public static readonly AttributeId EdgeRestLength = new("EdgeRestLength");
        public static readonly AttributeId GraphDistance = new("GraphDistance");
        public static readonly AttributeId GraphDistance01 = new("GraphDistance01");
        public static readonly AttributeId DeformationWeight = new("DeformationWeight");
        public static readonly AttributeId BranchId = new("BranchId");
        public static readonly AttributeId DistanceFromRoot = new("DistanceFromRoot");
        public static readonly AttributeId DistanceToTip = new("DistanceToTip");
        public static readonly AttributeId LocalBranchDistance = new("LocalBranchDistance");
        public static readonly AttributeId LocalBranchPosition = new("LocalBranchPosition");
        public static readonly AttributeId GenerationDepth = new("GenerationDepth");
        public static readonly AttributeId BranchRadius = new("BranchRadius");
        public static readonly AttributeId TipWeight = new("TipWeight");
        public static readonly AttributeId BranchFlexibility = new("BranchFlexibility");
        public static readonly AttributeId BranchStiffness = new("BranchStiffness");
    }

    /// <summary>
    /// Optional description of what an attribute's values mean: where they came from,
    /// their unit and the range they are expected to stay in. Nothing in the pipeline
    /// depends on it; tools such as the attribute debug view use it to pick defaults.
    /// </summary>
    public sealed class AttributeMetadata
    {
        public AttributeMetadata(string unit = null, string producer = null)
        {
            Unit = unit ?? string.Empty;
            Producer = producer ?? string.Empty;
        }

        public AttributeMetadata(float minimum, float maximum, string unit = null, string producer = null)
            : this(unit, producer)
        {
            if (!(maximum >= minimum))
                throw new ArgumentException("The range maximum must not be below its minimum.");
            HasRange = true;
            Minimum = minimum;
            Maximum = maximum;
        }

        /// <summary>Free text, for example "metres" or "normalised". Empty when unknown.</summary>
        public string Unit { get; }
        /// <summary>What wrote the values, for example a generator or an imported file.</summary>
        public string Producer { get; }
        public bool HasRange { get; }
        public float Minimum { get; }
        public float Maximum { get; }
    }

    public sealed class AttributeDescriptor
    {
        public AttributeDescriptor(
            AttributeId id,
            AttributeDomain domain,
            AttributeFormat format,
            AttributeInterpolation interpolation = AttributeInterpolation.Smooth,
            AttributeLifetime lifetime = AttributeLifetime.Static,
            AttributeMetadata metadata = null)
        {
            Id = id;
            Domain = domain;
            Format = format;
            Interpolation = interpolation;
            Lifetime = lifetime;
            Metadata = metadata;
        }

        public AttributeId Id { get; }
        public AttributeDomain Domain { get; }
        public AttributeFormat Format { get; }
        public AttributeInterpolation Interpolation { get; }
        public AttributeLifetime Lifetime { get; }
        /// <summary>Unit, range and producer, or <c>null</c> when none were declared.</summary>
        public AttributeMetadata Metadata { get; }
        public int Stride => Format switch
        {
            AttributeFormat.Float => sizeof(float),
            AttributeFormat.Float2 => 2 * sizeof(float),
            AttributeFormat.Float3 => 3 * sizeof(float),
            AttributeFormat.Float4 => 4 * sizeof(float),
            AttributeFormat.UInt => sizeof(uint),
            AttributeFormat.UInt2 => 2 * sizeof(uint),
            _ => throw new ArgumentOutOfRangeException(nameof(Format), Format, null)
        };
    }

    public readonly struct GeometryHeader
    {
        public readonly uint VertexCount;
        public readonly uint PrimitiveCount;
        public readonly uint EdgeCount;
        public readonly uint RegionCount;
        public readonly Vector3 BoundsMin;
        public readonly uint Flags;
        public readonly Vector3 BoundsMax;
        public readonly uint MaxDegree;

        public GeometryHeader(
            uint vertexCount,
            uint primitiveCount,
            uint edgeCount,
            uint regionCount,
            Vector3 boundsMin,
            uint flags,
            Vector3 boundsMax,
            uint maxDegree)
        {
            VertexCount = vertexCount;
            PrimitiveCount = primitiveCount;
            EdgeCount = edgeCount;
            RegionCount = regionCount;
            BoundsMin = boundsMin;
            Flags = flags;
            BoundsMax = boundsMax;
            MaxDegree = maxDegree;
        }
    }
}
