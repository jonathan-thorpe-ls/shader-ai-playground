using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The surface stage (model importer phase 2, §1.1): vertex deformers on geometry with
    /// neither paths nor regions, every frame built from the rest surface.
    /// </summary>
    public sealed class SurfaceStageTests
    {
        private const float Tolerance = 1e-5f;

        private static GeometryResource Tetrahedron()
        {
            TestTetrahedron generator = new();
            GeometryResource resource = new(generator.Plan());
            TestTetrahedron.Upload(generator, resource);
            return resource;
        }

        private static VertexNormalOffsetOperation Inflate(float amplitude) => new()
        {
            // No travel and a quarter-turn phase: every vertex moves by the amplitude.
            Amplitude = amplitude,
            Frequency = 0f,
            Speed = 0f,
            Phase = 0.5f * Mathf.PI
        };

        [Test]
        public void WithoutDeformers_PublishesTheRestSurface()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            using SurfaceDeformationPipeline pipeline = new(resource);
            pipeline.Execute(new IVertexDeformer[0], 1f / 60f, 1f);

            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(1));
            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out Vector3[] normals);
            Vector4[] tangents = TestTetrahedron.ReadTangents(resource);
            for (int i = 0; i < 4; i++)
            {
                Assert.That(Vector3.Distance(positions[i], TestTetrahedron.Positions[i]), Is.LessThan(Tolerance));
                Assert.That(Vector3.Distance(normals[i], TestTetrahedron.Positions[i].normalized), Is.LessThan(Tolerance));
                Assert.That(tangents[i].w, Is.EqualTo(i % 2 == 0 ? 1f : -1f), "The tangent keeps its sign.");
            }
        }

        [Test]
        public void NormalOffset_MovesTheRestSurface_AndRecomputesNormals()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            using SurfaceDeformationPipeline pipeline = new(resource);
            IVertexDeformer[] deformers = { Inflate(0.1f) };

            // Twice: nothing accumulates, each update starts from rest.
            pipeline.Execute(deformers, 1f / 60f, 0f);
            pipeline.Execute(deformers, 1f / 60f, 0f);
            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(3));
            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out Vector3[] normals);
            Vector4[] tangents = TestTetrahedron.ReadTangents(resource);
            for (int i = 0; i < 4; i++)
            {
                Vector3 normal = TestTetrahedron.Positions[i].normalized;
                Vector3 expected = TestTetrahedron.Positions[i] + 0.1f * normal;
                Assert.That(Vector3.Distance(positions[i], expected), Is.LessThan(Tolerance), $"Vertex {i}");
                // The faces round a tetrahedron's corner average to the corner's direction.
                Assert.That(Vector3.Distance(normals[i], normal), Is.LessThan(Tolerance), $"Normal {i}");
                Vector3 tangent = tangents[i];
                Assert.That(Mathf.Abs(Vector3.Dot(tangent, normals[i])), Is.LessThan(Tolerance), "Tangent in the plane");
                Assert.That(tangent.magnitude, Is.EqualTo(1f).Within(Tolerance));
                Assert.That(tangents[i].w, Is.EqualTo(i % 2 == 0 ? 1f : -1f));
            }

            // Turning the deformer off returns the rest surface the next update.
            ((VertexNormalOffsetOperation)deformers[0]).Enabled = false;
            pipeline.Execute(deformers, 1f / 60f, 0f);
            TestTetrahedron.ReadLive(resource, out positions, out _);
            for (int i = 0; i < 4; i++)
                Assert.That(Vector3.Distance(positions[i], TestTetrahedron.Positions[i]), Is.LessThan(Tolerance));
        }

        [Test]
        public void Offsets_AreClampedToTheMaximumDisplacement()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            SurfaceDeformationSettings settings = SurfaceDeformationSettings.Default;
            settings.maximumDisplacement = 0.25f;
            using SurfaceDeformationPipeline pipeline = new(resource, settings);
            pipeline.Execute(new IVertexDeformer[] { Inflate(2f) }, 0f, 0f);
            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out _);
            for (int i = 0; i < 4; i++)
                Assert.That(Vector3.Distance(positions[i], TestTetrahedron.Positions[i]),
                    Is.EqualTo(0.25f).Within(Tolerance), $"Vertex {i}");
            Assert.That(pipeline.MaximumReach, Is.EqualTo(0.25f));
        }

        [Test]
        public void KeptNormals_AreTheRestNormals_InTwoDispatches()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Tetrahedron();
            SurfaceDeformationSettings settings = SurfaceDeformationSettings.Default;
            settings.normals = PathNormalMode.Skinned;
            using SurfaceDeformationPipeline pipeline = new(resource, settings);
            // A sideways push that would tilt recomputed normals.
            VertexNormalOffsetOperation wave = Inflate(0.3f);
            wave.Frequency = 1.3f;
            pipeline.Execute(new IVertexDeformer[] { wave }, 0f, 0f);
            Assert.That(pipeline.CoreDispatchCount, Is.EqualTo(2));
            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out Vector3[] normals);
            for (int i = 0; i < 4; i++)
            {
                Vector3 normal = TestTetrahedron.Positions[i].normalized;
                Assert.That(Vector3.Distance(normals[i], normal), Is.LessThan(Tolerance), $"Normal {i}");
                float expected = 0.3f * Mathf.Sin(0.5f * Mathf.PI + i * 1.3f);
                Assert.That(Vector3.Distance(positions[i], TestTetrahedron.Positions[i] + expected * normal),
                    Is.LessThan(Tolerance), $"Vertex {i}");
            }
        }
    }
}
