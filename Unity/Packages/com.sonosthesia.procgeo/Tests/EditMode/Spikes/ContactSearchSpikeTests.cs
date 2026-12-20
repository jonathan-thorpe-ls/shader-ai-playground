using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Spike S1 of Reactive Geometry Phase 8 (plan §6, M1), kept as a record: the closest
    /// triangle to each sphere found on the GPU by an atomic minimum (D1), checked against the
    /// CPU reference, run twice for determinism, and timed against the fall-back of one thread
    /// per sphere that walks every triangle. Explicit: run with
    /// <c>--filter ProcGeoSpike --filter-type Category --include-explicit true</c>.
    /// </summary>
    [Explicit, Category("ProcGeoSpike")]
    public sealed class ContactSearchSpikeTests
    {
        private const string ShaderPath = "Packages/com.sonosthesia.procgeo/Tests/EditMode/Spikes/ContactSearchSpike.compute";

        private sealed class Rig : IDisposable
        {
            public readonly ComputeShader Shader;
            public readonly int Clear, Broad, Resolve, Walk;
            public readonly GeometryTestContext Context;
            public readonly Vector3[] Rest;
            public readonly int[] Indices;
            public readonly GraphicsBuffer Positions, Spheres, Minimum, Results;
            public readonly int TriangleCount;
            private readonly CommandBuffer _command = new() { name = "Contact Search Spike" };

            public Rig(int frequency, int sphereCapacity)
            {
                Shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath);
                Assert.That(Shader, Is.Not.Null, ShaderPath);
                Clear = Shader.FindKernel("SpikeClear");
                Broad = Shader.FindKernel("SpikeBroad");
                Resolve = Shader.FindKernel("SpikeResolve");
                Walk = Shader.FindKernel("SpikeWalk");
                Context = GeometryTestContext.Build(frequency);
                Rest = Context.Read<Vector3>(Context.Resource.Attributes.Require(AttributeIds.RestPosition).Buffer);
                Indices = new int[Context.Resource.Layout.IndexCount];
                Context.Resource.Indices.GetData(Indices);
                TriangleCount = Indices.Length / 3;
                Positions = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Rest.Length, 12);
                Positions.SetData(Rest);
                Spheres = new GraphicsBuffer(GraphicsBuffer.Target.Structured, sphereCapacity, 16);
                Minimum = new GraphicsBuffer(GraphicsBuffer.Target.Structured, sphereCapacity, 4);
                Results = new GraphicsBuffer(GraphicsBuffer.Target.Structured, sphereCapacity, 16);
                Minimum.SetData(Enumerable.Repeat(uint.MaxValue, sphereCapacity).ToArray());
            }

            public void Record(CommandBuffer command, int spheres, bool walk)
            {
                command.SetComputeIntParam(Shader, "_TriangleCount", TriangleCount);
                command.SetComputeIntParam(Shader, "_SphereCount", spheres);
                if (walk)
                {
                    Bind(command, Walk);
                    command.DispatchCompute(Shader, Walk, Math.Max(1, (spheres + 63) / 64), 1, 1);
                    return;
                }
                Bind(command, Broad);
                command.DispatchCompute(Shader, Broad, (TriangleCount + 63) / 64, 1, 1);
                Bind(command, Resolve);
                command.DispatchCompute(Shader, Resolve, Math.Max(1, (spheres + 63) / 64), 1, 1);
            }

            public void Run(int spheres, bool walk)
            {
                _command.Clear();
                Record(_command, spheres, walk);
                Graphics.ExecuteCommandBuffer(_command);
            }

            public Vector4[] ReadResults(int spheres)
            {
                Vector4[] results = new Vector4[spheres];
                Results.GetData(results, 0, 0, spheres);
                return results;
            }

            private void Bind(CommandBuffer command, int kernel)
            {
                command.SetComputeBufferParam(Shader, kernel, "_Positions", Positions);
                command.SetComputeBufferParam(Shader, kernel, "_Indices", Context.Resource.Indices);
                command.SetComputeBufferParam(Shader, kernel, "_Spheres", Spheres);
                command.SetComputeBufferParam(Shader, kernel, "_Minimum", Minimum);
                command.SetComputeBufferParam(Shader, kernel, "_Results", Results);
            }

            public void Dispose()
            {
                _command.Release();
                Positions.Release();
                Spheres.Release();
                Minimum.Release();
                Results.Release();
                Context.Dispose();
            }
        }

        /// <summary>Radial noise on the rest sphere, as the solver might leave it.</summary>
        private static Vector3[] Deform(Vector3[] rest, System.Random random, float amplitude)
        {
            Vector3[] result = new Vector3[rest.Length];
            for (int i = 0; i < rest.Length; i++)
                result[i] = rest[i] * (1f + amplitude * (float)(random.NextDouble() * 2.0 - 1.0));
            return result;
        }

        private static Vector4[] RandomSpheres(System.Random random, int count)
        {
            Vector4[] spheres = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 direction = new Vector3(
                    (float)(random.NextDouble() * 2 - 1), (float)(random.NextDouble() * 2 - 1),
                    (float)(random.NextDouble() * 2 - 1)).normalized;
                if (direction == Vector3.zero) direction = Vector3.up;
                float radius = 0.55f + 0.9f * (float)random.NextDouble();
                // One in eight is far, with a short range: it must find nothing.
                float range = i % 8 == 7 ? 0.25f : 0.8f;
                if (i % 8 == 7) radius = 1.6f;
                spheres[i] = new Vector4(direction.x * radius, direction.y * radius, direction.z * radius, range);
            }
            return spheres;
        }

        /// <summary>
        /// Criteria (a) to (c): the atomic runs on this API; every sphere of 100 seeded
        /// configurations (rest and deformed, frequency 16, 32 spheres) agrees with the CPU
        /// reference within the quantum; two runs agree bit for bit.
        /// </summary>
        [Test]
        public void S1_AtomicMinimumFindsTheClosestTriangle()
        {
            const int spheres = 32;
            using Rig rig = new(16, spheres);
            int checkedSpheres = 0, none = 0;
            double worstExcess = 0, worstDifference = 0;
            for (int configuration = 0; configuration < 100; configuration++)
            {
                System.Random random = new(1000 + configuration);
                Vector3[] positions = configuration % 2 == 0 ? rig.Rest : Deform(rig.Rest, random, 0.06f);
                rig.Positions.SetData(positions);
                Vector4[] input = RandomSpheres(random, spheres);
                rig.Spheres.SetData(input);

                rig.Run(spheres, walk: false);
                Vector4[] first = rig.ReadResults(spheres);
                rig.Run(spheres, walk: false);
                Vector4[] second = rig.ReadResults(spheres);
                Assert.That(second, Is.EqualTo(first), $"configuration {configuration}: two runs agree bit for bit");

                for (int s = 0; s < spheres; s++)
                {
                    Vector3 centre = input[s];
                    int expected = ContactReference.ClosestTriangle(centre, input[s].w, positions, rig.Indices, out double distance);
                    if (expected < 0)
                    {
                        Assert.That(first[s].x, Is.EqualTo(-1f), $"configuration {configuration}, sphere {s}: nothing in range");
                        none++;
                        continue;
                    }
                    Assert.That(first[s].x, Is.GreaterThanOrEqualTo(0f), $"configuration {configuration}, sphere {s}: found");
                    double difference = first[s].x - distance;
                    double quantum = ContactReference.Quantum(distance, input[s].w);
                    worstDifference = Math.Max(worstDifference, Math.Abs(difference));
                    worstExcess = Math.Max(worstExcess, Math.Abs(difference) / quantum);
                    Assert.That(Math.Abs(difference), Is.LessThanOrEqualTo(quantum),
                        $"configuration {configuration}, sphere {s}: distance {first[s].x} against {distance}");
                    checkedSpheres++;
                }
            }
            PerformanceProbe.Report(
                $"S1 accuracy: {checkedSpheres} spheres found, {none} out of range, worst difference " +
                $"{worstDifference:E2} ({worstExcess:P0} of the quantum), two runs equal");
        }

        private static IEnumerable<TestCaseData> Costs()
        {
            foreach (int frequency in new[] { 16, 32 })
            foreach (int spheres in new[] { 16, 64, 256 })
                yield return new TestCaseData(frequency, spheres).SetName($"S1_Cost_Frequency{frequency}_{spheres}Spheres");
        }

        /// <summary>
        /// Criterion (d): milliseconds per search (Broad and Resolve, the step's share of contact)
        /// and per fall-back walk, the deformed icosphere, spheres around it.
        /// </summary>
        [Test, TestCaseSource(nameof(Costs))]
        public void S1_Cost(int frequency, int spheres)
        {
            using Rig rig = new(frequency, spheres);
            System.Random random = new(7);
            rig.Positions.SetData(Deform(rig.Rest, random, 0.06f));
            rig.Spheres.SetData(RandomSpheres(random, spheres));
            void Synchronise() => rig.ReadResults(1);
            PerformanceProbe.Timing atomic = PerformanceProbe.Updates(_ => rig.Run(spheres, false), Synchronise);
            PerformanceProbe.Timing walk = PerformanceProbe.Updates(_ => rig.Run(spheres, true), Synchronise);
            // The empty submission: what one command buffer costs with nothing in it worth timing.
            PerformanceProbe.Timing empty = PerformanceProbe.Updates(_ => rig.Run(0, false), Synchronise);
            PerformanceProbe.Report(
                $"S1 cost, {rig.TriangleCount} triangles, {spheres} spheres: atomic search {atomic}; " +
                $"walk {walk}; the same submission with no sphere {empty}");
        }
    }
}
