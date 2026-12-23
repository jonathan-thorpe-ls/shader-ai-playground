using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// A straight tube along +Z with any number of vertices, bound to one path of a
    /// fixed number of samples with four smooth influences per vertex. The same arrays
    /// make a path-bound geometry for the host and a skinned Unity mesh whose bones are
    /// the path samples, so the two ways of skinning can be timed on equal work.
    /// </summary>
    [NoAutoStaticsCleanup]
    internal sealed class MeasurementTube
    {
        public const int Samples = 33;
        public const float Length = 4f;
        public const float Radius = 0.25f;

        private static readonly Dictionary<(int, int), MeasurementTube> Cache = new();

        public int Rings { get; private set; }
        public int Sides { get; private set; }
        public Vector3[] Positions { get; private set; }
        public Vector3[] Normals { get; private set; }
        public Vector4[] Tangents { get; private set; }
        public Vector2[] Coordinates { get; private set; }
        public Vector3Int[] Triangles { get; private set; }
        public SkinInfluences[] Influences { get; private set; }
        public Vector4[] Weights { get; private set; }
        public int VertexCount => Positions.Length;
        public int EdgeCount => Sides * (3 * Rings - 2);
        public Bounds Bounds => new(
            new Vector3(0f, 0f, Length * 0.5f), new Vector3(2f * Radius, 2f * Radius, Length));

        /// <summary>The arrays are shared by every object of a size; nothing may write to them.</summary>
        public static MeasurementTube Get(int rings, int sides)
        {
            if (!Cache.TryGetValue((rings, sides), out MeasurementTube tube))
            {
                tube = new MeasurementTube(rings, sides);
                Cache[(rings, sides)] = tube;
            }
            return tube;
        }

        public static void ClearCache() => Cache.Clear();

        private MeasurementTube(int rings, int sides)
        {
            if (rings < 2 || sides < 3)
                throw new ArgumentException("A tube needs at least two rings of three vertices.");
            Rings = rings;
            Sides = sides;
            int count = rings * sides;
            Positions = new Vector3[count];
            Normals = new Vector3[count];
            Tangents = new Vector4[count];
            Coordinates = new Vector2[count];
            Influences = new SkinInfluences[count];
            Weights = new Vector4[count];
            for (int ring = 0; ring < rings; ring++)
            {
                float along = ring / (float)(rings - 1);
                // Uniform cubic B-spline weights over the four samples around the ring.
                float sample = along * (Samples - 1);
                int cell = Mathf.Min((int)sample, Samples - 2);
                float f = sample - cell;
                Vector4 weights = new(
                    (1f - f) * (1f - f) * (1f - f) / 6f,
                    (3f * f * f * f - 6f * f * f + 4f) / 6f,
                    (-3f * f * f * f + 3f * f * f + 3f * f + 1f) / 6f,
                    f * f * f / 6f);
                SkinInfluences influences = new(
                    (uint)Mathf.Clamp(cell - 1, 0, Samples - 1), (uint)cell,
                    (uint)(cell + 1), (uint)Mathf.Clamp(cell + 2, 0, Samples - 1));
                for (int side = 0; side < sides; side++)
                {
                    float angle = side * (2f * Mathf.PI / sides);
                    Vector3 radial = new(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    int vertex = ring * sides + side;
                    Positions[vertex] = radial * Radius + new Vector3(0f, 0f, along * Length);
                    Normals[vertex] = radial;
                    Tangents[vertex] = new Vector4(0f, 0f, 1f, 1f);
                    Coordinates[vertex] = new Vector2(side / (float)sides, along);
                    Influences[vertex] = influences;
                    Weights[vertex] = weights;
                }
            }

            Triangles = new Vector3Int[2 * sides * (rings - 1)];
            int triangle = 0;
            for (int ring = 0; ring < rings - 1; ring++)
            {
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides;
                    int a = ring * sides + side;
                    int b = ring * sides + next;
                    int c = (ring + 1) * sides + side;
                    int d = (ring + 1) * sides + next;
                    Triangles[triangle++] = new Vector3Int(a, b, c);
                    Triangles[triangle++] = new Vector3Int(c, b, d);
                }
            }
        }

        public static Vector3 SamplePosition(int sample) =>
            new(0f, 0f, Length * sample / (Samples - 1));

        public CpuGeometryData CreateGeometry() => new(
            $"Tube {VertexCount}", Positions, Normals, Tangents, Coordinates, Triangles,
            new uint[Triangles.Length], EdgeCount, 1, 14, Bounds, closed: false);

        public PathSkinningData CreateBinding()
        {
            Vector3[] positions = new Vector3[Samples];
            Vector3[] tangents = new Vector3[Samples];
            Vector3[] normals = new Vector3[Samples];
            Vector3[] binormals = new Vector3[Samples];
            float[] distances = new float[Samples];
            for (int sample = 0; sample < Samples; sample++)
            {
                positions[sample] = SamplePosition(sample);
                tangents[sample] = Vector3.forward;
                normals[sample] = Vector3.up;
                binormals[sample] = Vector3.Cross(Vector3.forward, Vector3.up);
                distances[sample] = positions[sample].z;
            }
            PathSetData paths = new(
                new[]
                {
                    new PathRecord(
                        0, Samples, PathRecord.NoParent, PathRecord.NoParent, 0, PathFlags.None, Length)
                },
                positions, tangents, normals, binormals, distances);
            return new PathSkinningData(
                paths, SkinBindingData.FromRestPose(paths, Positions, Normals, Influences, Weights));
        }

        /// <summary>The tube as a Unity mesh skinned to one bone per path sample.</summary>
        public Mesh CreateSkinnedMesh()
        {
            Mesh mesh = new()
            {
                name = $"Tube {VertexCount}",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.SetVertices(Positions);
            mesh.SetNormals(Normals);
            mesh.SetTangents(Tangents);
            mesh.SetUVs(0, Coordinates);
            int[] indices = new int[Triangles.Length * 3];
            for (int triangle = 0; triangle < Triangles.Length; triangle++)
            {
                indices[triangle * 3] = Triangles[triangle].x;
                indices[triangle * 3 + 1] = Triangles[triangle].y;
                indices[triangle * 3 + 2] = Triangles[triangle].z;
            }
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            BoneWeight[] weights = new BoneWeight[VertexCount];
            (int bone, float weight)[] sorted = new (int, float)[4];
            for (int vertex = 0; vertex < VertexCount; vertex++)
            {
                SkinInfluences influences = Influences[vertex];
                Vector4 weight = Weights[vertex];
                sorted[0] = ((int)influences.A, weight.x);
                sorted[1] = ((int)influences.B, weight.y);
                sorted[2] = ((int)influences.C, weight.z);
                sorted[3] = ((int)influences.D, weight.w);
                Array.Sort(sorted, (left, right) => right.weight.CompareTo(left.weight));
                weights[vertex] = new BoneWeight
                {
                    boneIndex0 = sorted[0].bone, weight0 = sorted[0].weight,
                    boneIndex1 = sorted[1].bone, weight1 = sorted[1].weight,
                    boneIndex2 = sorted[2].bone, weight2 = sorted[2].weight,
                    boneIndex3 = sorted[3].bone, weight3 = sorted[3].weight
                };
            }
            mesh.boneWeights = weights;
            Matrix4x4[] bindPoses = new Matrix4x4[Samples];
            for (int sample = 0; sample < Samples; sample++)
                bindPoses[sample] = Matrix4x4.Translate(-SamplePosition(sample));
            mesh.bindposes = bindPoses;
            mesh.bounds = Bounds;
            return mesh;
        }
    }

    internal sealed class MeasurementTubeGenerator : CpuGeometryGenerator
    {
        public MeasurementTubeGenerator(MeasurementTube tube)
        {
            Tube = tube;
            Geometry = tube.CreateGeometry();
        }

        public MeasurementTube Tube { get; }
        public override CpuGeometryData Geometry { get; }
    }

    [Serializable]
    internal sealed class MeasurementTubeSettings : GeometryGeneratorSettings
    {
        public int rings = 100;
        public int sides = 100;
        public PathNormalMode normals;

        public override string DisplayName => "Measurement Tube";
        public override bool IsPathBound => true;

        public override PathDeformationSettings PathDeformationSettings
        {
            get
            {
                PathDeformationSettings settings = PathDeformationSettings.Default;
                settings.normals = normals;
                return settings;
            }
        }

        public override IGeometryGenerator CreateGenerator() =>
            new MeasurementTubeGenerator(MeasurementTube.Get(rings, sides));

        public override PathSkinningData CreatePathBinding(IGeometryGenerator generator) =>
            ((MeasurementTubeGenerator)generator).Tube.CreateBinding();
    }
}
