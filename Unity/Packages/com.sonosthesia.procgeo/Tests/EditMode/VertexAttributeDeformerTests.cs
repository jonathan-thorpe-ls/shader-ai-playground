using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// The vertex deformers whose strength is an attribute weight (model importer phase 2,
    /// M9a), on the surface stage of a tetrahedron with a known field, against the CPU.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class VertexAttributeDeformerTests
    {
        private const float Tolerance = 1e-5f;
        private static readonly float[] Field = { 0f, 0.25f, 0.5f, 1f };
        private static readonly AttributeId FieldId = new("Field");
        private static readonly AttributeId FlowId = new("Flow");
        private static readonly Vector3[] Flow =
        {
            new(0.3f, -0.2f, 0.1f), new(0f, 1f, 0f), new(-0.5f, 0f, 0.5f), new(0.1f, 0.1f, -0.9f)
        };

        private static GeometryResource Geometry()
        {
            TestTetrahedron generator = new(data => data
                .AddVertexAttribute(FieldId, Field)
                .AddVertexAttribute(FlowId, Flow));
            GeometryResource resource = new(generator.Plan());
            TestTetrahedron.Upload(generator, resource);
            return resource;
        }

        private static Vector3 Normal(int vertex) => TestTetrahedron.Positions[vertex].normalized;

        private static Vector3[] Run(GeometryResource resource, float time, params IVertexDeformer[] deformers)
        {
            SurfaceDeformationSettings settings = SurfaceDeformationSettings.Default;
            settings.maximumDisplacement = 10f;
            using SurfaceDeformationPipeline pipeline = new(resource, settings);
            pipeline.Execute(deformers, 1f / 60f, time);
            TestTetrahedron.ReadLive(resource, out Vector3[] positions, out _);
            return positions;
        }

        private static AttributeWeight Front(AttributeWeight weight)
        {
            weight.Shape = AttributeWeightShape.Front;
            weight.Attribute = FieldId;
            weight.Position = 0.5f;
            weight.Width = 0.3f;
            weight.Amount = 1f;
            return weight;
        }

        [Test]
        public void Offset_AlongTheNormal_FollowsTheWeight()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            VertexAttributeOffsetOperation offset = new() { Amount = 0.2f };
            Front(offset.Weight);
            Vector3[] positions = Run(resource, 0f, offset);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                float weight = offset.Weight.Evaluate(Field[vertex], 0f, 1f);
                Vector3 expected = TestTetrahedron.Positions[vertex] + 0.2f * weight * Normal(vertex);
                Assert.That(Vector3.Distance(positions[vertex], expected), Is.LessThan(Tolerance), $"vertex {vertex}");
            }
            Assert.That(offset.Weight.Evaluate(Field[0], 0f, 1f), Is.EqualTo(1f), "Behind the front: full weight.");
            Assert.That(offset.Weight.Evaluate(Field[3], 0f, 1f), Is.Zero, "Ahead of it: none.");
        }

        [Test]
        public void Offset_AlongAnAttribute_OrAnAxis()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            // On the surface stage the base frame is the rest frame, so the direction arrives as authored.
            VertexAttributeOffsetOperation along = new()
            {
                Amount = 0.5f, Direction = VertexOffsetDirection.Attribute, DirectionAttribute = FlowId
            };
            Vector3[] positions = Run(resource, 0f, along);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Vector3 expected = TestTetrahedron.Positions[vertex] + 0.5f * Flow[vertex];
                Assert.That(Vector3.Distance(positions[vertex], expected), Is.LessThan(Tolerance), $"vertex {vertex}");
            }

            VertexAttributeOffsetOperation axis = new()
            {
                Amount = 0.25f, Direction = VertexOffsetDirection.Axis, Axis = new Vector3(0f, 2f, 0f)
            };
            positions = Run(resource, 0f, axis);
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Vector3 expected = TestTetrahedron.Positions[vertex] + new Vector3(0f, 0.25f, 0f);
                Assert.That(Vector3.Distance(positions[vertex], expected), Is.LessThan(Tolerance), $"vertex {vertex}");
            }
        }

        [Test]
        public void Wave_TakesItsPhaseFromTheAttribute()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            VertexAttributeWaveOperation wave = new()
            {
                Amplitude = 0.1f, Cycles = 1.5f, Speed = 0.4f, PhaseAttribute = FieldId
            };
            foreach (float time in new[] { 0f, 0.3f, 1.7f })
            {
                Vector3[] positions = Run(resource, time, wave);
                for (int vertex = 0; vertex < 4; vertex++)
                {
                    float along = wave.Evaluate(Field[vertex], 0f, 1f, time);
                    Vector3 expected = TestTetrahedron.Positions[vertex] + along * Normal(vertex);
                    Assert.That(Vector3.Distance(positions[vertex], expected), Is.LessThan(Tolerance),
                        $"vertex {vertex} at {time} s");
                }
            }
            Assert.That(wave.TryResolvePhaseRange(resource, out float minimum, out float maximum), Is.True);
            Assert.That((minimum, maximum), Is.EqualTo((0f, 1f)), "No declared range: 0 to 1.");
        }

        [Test]
        public void Noise_IsBoundedSmoothInTime_AndStillWhereTheWeightIsZero()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            VertexAttributeNoiseOperation noise = new() { Amplitude = 0.2f, Frequency = 1.3f, Speed = 0.7f };
            noise.Weight.Shape = AttributeWeightShape.Ramp;
            noise.Weight.Attribute = FieldId;
            noise.Weight.Invert = true;
            Vector3[] first = Run(resource, 0.5f, noise);
            Vector3[] again = Run(resource, 0.5f, noise);
            Vector3[] soon = Run(resource, 0.5f + 1f / 600f, noise);
            Vector3[] later = Run(resource, 3.1f, noise);
            float changed = 0f;
            for (int vertex = 0; vertex < 4; vertex++)
            {
                Vector3 rest = TestTetrahedron.Positions[vertex];
                float limit = 0.2f * (1f - Field[vertex]) + Tolerance;
                Assert.That(Vector3.Distance(first[vertex], again[vertex]), Is.LessThan(Tolerance), "Deterministic");
                Assert.That(Vector3.Distance(first[vertex], rest), Is.LessThanOrEqualTo(limit), $"vertex {vertex}");
                Vector3 offset = first[vertex] - rest;
                Assert.That(Vector3.Cross(offset, Normal(vertex)).magnitude, Is.LessThan(Tolerance), "Along the normal");
                Assert.That(Vector3.Distance(first[vertex], soon[vertex]), Is.LessThan(0.01f), "Smooth in time");
                changed = Mathf.Max(changed, Vector3.Distance(first[vertex], later[vertex]));
            }
            Assert.That(Vector3.Distance(first[3], TestTetrahedron.Positions[3]), Is.LessThan(Tolerance),
                "Weight 0 where the inverted ramp is 0.");
            Assert.That(changed, Is.GreaterThan(1e-3f), "The noise moves with time.");
        }

        [Test]
        public void MissingAttributes_LeaveTheSurfaceAtRest_AndSayWhy()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            VertexAttributeOffsetOperation offset = new() { Amount = 0.2f };
            offset.Weight.Shape = AttributeWeightShape.Band;
            offset.Weight.SetAttribute("Missing");
            VertexAttributeOffsetOperation along = new()
            {
                Amount = 0.2f, Direction = VertexOffsetDirection.Attribute, DirectionAttribute = FieldId
            };
            VertexAttributeWaveOperation wave = new() { Amplitude = 0.2f, PhaseAttribute = new AttributeId("Missing") };
            Vector3[] positions = Run(resource, 0.25f, offset, along, wave);
            for (int vertex = 0; vertex < 4; vertex++)
                Assert.That(Vector3.Distance(positions[vertex], TestTetrahedron.Positions[vertex]), Is.LessThan(Tolerance));
            Assert.That(offset.Weight.Problem(resource, AttributeDomain.Vertex), Does.Contain("no attribute 'Missing'"));
            Assert.That(along.DirectionProblem(resource), Does.Contain("Float3 attribute 'Field'"));
            Assert.That(wave.PhaseProblem(resource), Does.Contain("no attribute 'Missing'"));
            wave.PhaseAttribute = FlowId;
            Assert.That(wave.PhaseProblem(resource), Does.Contain("per-vertex scalar"));
        }

        [Test]
        public void SteadyUpdates_DoNotAllocate()
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            using GeometryResource resource = Geometry();
            using SurfaceDeformationPipeline pipeline = new(resource);
            VertexAttributeOffsetOperation offset = new()
            {
                Amount = 0.1f, Direction = VertexOffsetDirection.Attribute, DirectionAttribute = FlowId
            };
            Front(offset.Weight);
            VertexAttributeWaveOperation wave = new() { Amplitude = 0.1f, PhaseAttribute = FieldId };
            VertexAttributeNoiseOperation noise = new() { Amplitude = 0.1f };
            IVertexDeformer[] deformers = { offset, wave, noise };
            pipeline.Execute(deformers, 1f / 60f, 0f);
            float time = 0f;
            long bytes = AllocationProbe.SteadyAllocation(() =>
            {
                for (int frame = 0; frame < 30; frame++)
                {
                    time += 1f / 60f;
                    offset.Weight.Position = time;
                    pipeline.Execute(deformers, 1f / 60f, time);
                }
            });
            Assert.That(bytes, Is.Zero);
        }
    }
}
