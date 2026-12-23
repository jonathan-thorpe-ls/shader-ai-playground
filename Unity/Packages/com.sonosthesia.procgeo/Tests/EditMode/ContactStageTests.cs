using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spheres and exact contact (Reactive Geometry Phase 8 M5, M6; plan §5.3, §5.4, §5.8): the
    /// stage alone on a test geometry, with the solver and, where it matters, the wave.
    /// </summary>
    public sealed class ContactStageTests
    {
        private static ContactStage.SphereSet Swarm => new()
        {
            Attractor = Vector3.zero,
            Attraction = 3f,
            Drag = 0.5f,
            Turbulence = 1f,
            TurbulenceFrequency = 1.5f,
            AttractToPoint = 0
        };

        /// <summary>Spheres on a seeded shell of radius 1.6 around the origin.</summary>
        private static ContactStage.SphereProperties[] Shell(int count, int seed, float radius = 0.05f)
        {
            System.Random random = new(seed);
            ContactStage.SphereProperties[] spheres = new ContactStage.SphereProperties[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = new((float)random.NextDouble() * 2f - 1f, (float)random.NextDouble() * 2f - 1f,
                    (float)random.NextDouble() * 2f - 1f);
                if (direction.sqrMagnitude < 1e-4f) direction = Vector3.up;
                spheres[i] = ContactTestRig.Sphere(direction.normalized * 1.6f, radius, 0.5f + (float)random.NextDouble(),
                    range: 1.5f, bounciness: 0.9f, seed: (uint)(seed * 1000 + i));
            }
            return spheres;
        }

        [Test]
        public void SpheresStartWhereTheyAreSeededAndResetReturnsThem()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8);
            using ContactTestRig rig = new(geometry, withWave: false);
            ContactStage.SphereProperties[] spheres = Shell(4, 3);
            rig.SetSpheres(spheres);
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            Assert.That(rig.Contact.SphereCount, Is.EqualTo(4));
            ContactStage.SphereState[] start = rig.States();
            for (int i = 0; i < 4; i++)
            {
                Assert.That(start[i].Position, Is.EqualTo(spheres[i].Start));
                Assert.That(start[i].Velocity, Is.EqualTo(Vector3.zero));
            }
            rig.Run(30);
            Assert.That(rig.States()[0].Position, Is.Not.EqualTo(spheres[0].Start), "a falling sphere moves");
            Assert.That(rig.Contact.ReadStatus().Steps, Is.EqualTo(30u));
            rig.Simulation.Reset();
            ContactStage.SphereState[] reset = rig.States();
            for (int i = 0; i < 4; i++)
                Assert.That(reset[i].Position, Is.EqualTo(spheres[i].Start), $"sphere {i} back at its start");
            Assert.That(rig.Contact.ReadStatus().Steps, Is.Zero);
        }

        private static byte[] Bytes<T>(T[] values) where T : struct
        {
            int size = Marshal.SizeOf<T>();
            byte[] bytes = new byte[values.Length * size];
            GCHandle handle = GCHandle.Alloc(values, GCHandleType.Pinned);
            try { Marshal.Copy(handle.AddrOfPinnedObject(), bytes, 0, bytes.Length); }
            finally { handle.Free(); }
            return bytes;
        }

        private static (byte[] spheres, byte[] wave, ContactStatus status) SwarmRun(int frames, int stepsPerFrame)
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = new(geometry);
            rig.SetSpheres(Shell(32, 7));
            rig.Contact.SetSet(0, Swarm);
            rig.Run(frames, stepsPerFrame);
            return (Bytes(rig.States()), Bytes(ContactTestGeometry.Read<Vector4>(rig.Wave.Values)), rig.Contact.ReadStatus());
        }

        /// <summary>Rule 6: two runs from one seed give the same spheres and the same wave, bit for bit.</summary>
        [Test]
        public void TwoRunsFromOneSeedAreTheSameBitForBit()
        {
            var first = SwarmRun(600, 1);
            var second = SwarmRun(600, 1);
            Assert.That(first.status.Strikes, Is.GreaterThan(0u), "the swarm strikes");
            Assert.That(first.status.Invalid, Is.Zero);
            Assert.That(second.spheres, Is.EqualTo(first.spheres));
            Assert.That(second.wave, Is.EqualTo(first.wave));
        }

        /// <summary>D20: the same steps recorded one, two or four to a frame give the same state.</summary>
        [Test]
        public void StepsPerFrameDoNotChangeTheResult()
        {
            var one = SwarmRun(240, 1);
            var two = SwarmRun(120, 2);
            var four = SwarmRun(60, 4);
            Assert.That(two.spheres, Is.EqualTo(one.spheres));
            Assert.That(four.spheres, Is.EqualTo(one.spheres));
            Assert.That(four.wave, Is.EqualTo(one.wave));
        }

        /// <summary>No free sphere ends a step inside the surface, with the surface moving under the wave's force.</summary>
        [Test]
        public void FreeSpheresNeverEndAStepInsideTheSurface()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = new(geometry);
            ContactStage.SphereProperties[] spheres = Shell(24, 11);
            rig.SetSpheres(spheres);
            rig.Contact.SetSet(0, Swarm);
            int contacts = 0;
            for (int check = 0; check < 30; check++)
            {
                rig.Run(10);
                ContactStage.SphereState[] states = rig.States();
                Vector3[] positions = rig.Positions();
                for (int i = 0; i < spheres.Length; i++)
                {
                    if (!states[i].HasSurface) continue;
                    ContactReference.ClosestTriangle(states[i].Position, 10f, positions, geometry.Indices, out double distance);
                    Assert.That(distance, Is.GreaterThanOrEqualTo(spheres[i].Radius - 2e-4),
                        $"sphere {i} at step {(check + 1) * 10} is inside by {spheres[i].Radius - distance}");
                    // Outside the unit sphere less the deepest dent the solver allows: a sphere may
                    // follow a dent in, never pass through.
                    Assert.That(states[i].Position.magnitude,
                        Is.GreaterThan(1f - rig.Parameters.maximumInwardDisplacement), $"sphere {i} is outside");
                    if (states[i].InContact) contacts++;
                }
            }
            Assert.That(contacts, Is.GreaterThan(0), "spheres touched the surface");
            Assert.That(rig.Contact.ReadStatus().Invalid, Is.Zero);
        }

        /// <summary>A sphere dropped on a plane at rest leaves with the restitution's share of its speed.</summary>
        [Test]
        public void ASphereDroppedOnAPlaneLeavesWithTheRestitutionsShare()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            ContactSurfaceSettings surface = ContactSurfaceSettings.Default;
            surface.restitution = 0.8f;
            surface.friction = 0f;
            rig.Contact.Surface = surface;
            const float radius = 0.1f;
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0.13f, 0.4f, 0.07f), radius, bounciness: 1f));
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            int bounces = 0;
            uint strikes = 0;
            for (int step = 0; step < 120; step++)
            {
                rig.Run(1);
                ContactStage.SphereState state = rig.States()[0];
                Assert.That(state.Position.y, Is.GreaterThanOrEqualTo(radius - 1e-4f), $"inside the plane at step {step}");
                uint now = rig.Contact.ReadStatus().Strikes;
                if (now > strikes)
                {
                    bounces++;
                    Assert.That(state.Velocity.y, Is.EqualTo(0.8f * state.Approach).Within(2e-3f * state.Approach),
                        $"bounce {bounces}: leaves at {state.Velocity.y} after arriving at {state.Approach}");
                    if (bounces == 1)
                        Assert.That(state.Approach, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 0.3f)).Within(0.1f),
                            "the first arrives at the speed of its fall");
                    strikes = now;
                }
            }
            Assert.That(bounces, Is.GreaterThanOrEqualTo(2), "it bounces more than once");
        }

        /// <summary>A sphere driven at the speed limit does not pass through the surface.</summary>
        [Test]
        public void ASphereAtTheSpeedLimitDoesNotPassThrough()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Parametric(ParametricGeometryType.Plane, 24, 24);
            using ContactTestRig rig = new(geometry, withWave: false);
            const float radius = 0.05f;
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0.1f, 0.6f, -0.2f), radius, range: 2f));
            rig.Contact.SetSet(0, ContactTestRig.Falling(10000f));
            for (int step = 0; step < 120; step++)
            {
                rig.Run(1);
                ContactStage.SphereState state = rig.States()[0];
                Assert.That(state.Position.y, Is.GreaterThanOrEqualTo(radius - 1e-4f), $"through the plane at step {step}");
                Assert.That(state.Velocity.magnitude, Is.LessThanOrEqualTo(0.5f * radius / rig.FixedDeltaTime * 1.0001f));
            }
            Assert.That(rig.Contact.ReadStatus().SpeedLimited, Is.GreaterThan(0u));
        }

        private static IEnumerable<TestCaseData> Surfaces()
        {
            foreach (bool deformed in new[] { false, true })
            {
                yield return new TestCaseData("Icosphere", ParametricGeometryType.Plane, deformed)
                    .SetName($"ClosestPoint_Icosphere_{(deformed ? "Deformed" : "Rest")}");
                foreach (ParametricGeometryType type in new[]
                         {
                             ParametricGeometryType.Plane, ParametricGeometryType.Sine, ParametricGeometryType.Saddle,
                             ParametricGeometryType.Twist, ParametricGeometryType.Cylinder, ParametricGeometryType.Torus,
                             ParametricGeometryType.Mobius
                         })
                    yield return new TestCaseData(type.ToString(), type, deformed)
                        .SetName($"ClosestPoint_{type}_{(deformed ? "Deformed" : "Rest")}");
            }
        }

        /// <summary>
        /// The closest point found on the GPU agrees with a CPU reference within the quantum of D2,
        /// for random spheres around each simulated generator, at rest and with the solver moving.
        /// </summary>
        [Test, TestCaseSource(nameof(Surfaces))]
        public void TheClosestPointAgreesWithTheReference(string name, ParametricGeometryType type, bool deformed)
        {
            using ContactTestGeometry geometry = name == "Icosphere"
                ? ContactTestGeometry.Icosphere(16)
                : ContactTestGeometry.Parametric(type, 32, 16);
            using ContactTestRig rig = new(geometry, withWave: false);
            if (deformed)
            {
                for (int i = 0; i < 6; i++)
                    rig.Simulation.ApplyImpulse((i * 97) % geometry.VertexCount, geometry.Normals[(i * 97) % geometry.VertexCount], 3f);
                rig.Run(8);
            }
            const float range = 0.4f;
            System.Random random = new(name.GetHashCode() ^ (deformed ? 7 : 3));
            ContactStage.SphereProperties[] probes = new ContactStage.SphereProperties[64];
            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 offset = new((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
                probes[i] = ContactTestRig.Sphere(geometry.Rest[random.Next(geometry.VertexCount)] + offset * 0.6f, 0.01f,
                    kind: ContactSphereKind.Driven, range: range);
            }
            rig.SetSpheres(probes);
            rig.Run(1);
            ContactStage.SphereState[] states = rig.States();
            Vector3[] positions = rig.Positions();
            int found = 0;
            double worst = 0;
            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 p = states[i].Position;
                Assert.That(p, Is.EqualTo(probes[i].Start), "a driven sphere that does not move stays where it is");
                int triangle = ContactReference.ClosestTriangle(p, range, positions, geometry.Indices, out double reference);
                if (triangle < 0 || reference > range * 0.98)
                    continue;
                Assert.That(states[i].HasSurface, Is.True, $"sphere {i} at {reference} finds the surface");
                double gpu = (p - states[i].Closest).magnitude;
                double difference = Math.Abs(gpu - reference);
                worst = Math.Max(worst, difference / ContactReference.Quantum(reference, range));
                Assert.That(difference, Is.LessThanOrEqualTo(ContactReference.Quantum(reference, range)),
                    $"sphere {i}: GPU {gpu}, reference {reference}");
                found++;
            }
            Assert.That(found, Is.GreaterThan(20));
            TestContext.WriteLine($"{name} {(deformed ? "deformed" : "rest")}: {found} spheres, worst {worst:P0} of the quantum");
        }

        [Test]
        public void TheSphereMeshFollowsTheSpheres()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8);
            using ContactTestRig rig = new(geometry, withWave: false, capacity: 4);
            Color colour = new(0.2f, 0.4f, 0.6f);
            rig.SetSpheres(ContactTestRig.Sphere(new Vector3(0f, 2f, 0f), 0.25f, colour: colour));
            rig.Contact.SetMeshGroups(new[] { new Vector2Int(0, 1) });
            Mesh mesh = rig.Contact.SphereMesh;
            int perSphere = ContactStage.VerticesPerSphere;
            Assert.That(perSphere, Is.EqualTo(92));
            Assert.That(mesh.vertexCount, Is.EqualTo(4 * perSphere));
            Assert.That(mesh.GetIndexCount(0), Is.EqualTo((uint)(180 * 3)));
            rig.Contact.SetSet(0, ContactTestRig.Falling());
            rig.Run(3);
            using GraphicsBuffer vertices = mesh.GetVertexBuffer(0);
            float[] data = new float[vertices.count * vertices.stride / 4];
            vertices.GetData(data);
            Vector3 centre = rig.States()[0].Position;
            for (int v = 0; v < perSphere; v++)
            {
                Vector3 position = new(data[v * 10], data[v * 10 + 1], data[v * 10 + 2]);
                Vector3 normal = new(data[v * 10 + 3], data[v * 10 + 4], data[v * 10 + 5]);
                Assert.That((position - (centre + normal * 0.25f)).magnitude, Is.LessThan(1e-5f));
                Assert.That(data[v * 10 + 6], Is.EqualTo(0.2f).Within(1e-6f));
            }
            for (int v = perSphere; v < 4 * perSphere; v++)
                Assert.That(new Vector3(data[v * 10], data[v * 10 + 1], data[v * 10 + 2]), Is.EqualTo(Vector3.zero),
                    "a slot not in use collapses to a point");
        }

        [Test]
        public void StepsAreAnAdvanceAndThePassesAndAFrameOneMoreAndNothingAllocates()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(16);
            using ContactTestRig rig = new(geometry);
            rig.SetSpheres(Shell(16, 5));
            rig.Contact.SetSet(0, Swarm);
            rig.Run(4);
            long before = rig.Contact.DispatchCount;
            rig.Run(10, 2);
            int perStep = 1 + 2 * ContactStage.ResolvePasses;
            Assert.That(rig.Contact.DispatchCount - before, Is.EqualTo(10 * (2 * perStep + 1)),
                "advance and the passes of search and resolve a step, one a frame for the sphere mesh");
            long allocated = AllocationProbe.SteadyAllocation(() => rig.Run(16));
            Assert.That(allocated, Is.Zero, "bytes allocated by 16 frames with contact");
        }

        [Test]
        public void DisposalReleasesEveryBuffer()
        {
            int before = GpuBufferRegistry.Count;
            using (ContactTestGeometry geometry = ContactTestGeometry.Icosphere(8))
            {
                using ContactTestRig rig = new(geometry);
                rig.SetSpheres(Shell(8, 1));
                rig.Run(5);
                Assert.That(rig.Wave.ContactStrikeCount, Is.EqualTo(ContactStage.DefaultCapacity));
            }
            Assert.That(GpuBufferRegistry.Count, Is.EqualTo(before));
        }

        [Test]
        public void TooManyTrianglesOrSpheresAreRefused()
        {
            using ContactTestGeometry geometry = ContactTestGeometry.Icosphere(4);
            Assert.Throws<ArgumentOutOfRangeException>(() => new ContactStage(geometry.Resource, null, ContactStage.MaximumCapacity + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ContactStage(geometry.Resource, null, 0));
            using ContactStage stage = new(geometry.Resource, null, 4);
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                stage.SetSpheres(2, new ContactStage.SphereProperties[3], 3));
        }
    }
}
