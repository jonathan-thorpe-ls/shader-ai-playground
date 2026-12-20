using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Sonosthesia.ProcGeo.Tests
{
    /// <summary>
    /// Geometry for the Phase 8 tests: any generator's mesh built as the host builds it, its rest
    /// shape and topology read back once, and graph distances on the CPU.
    /// </summary>
    internal sealed class ContactTestGeometry : IDisposable
    {
        private ContactTestGeometry(IGeometryGenerator generator, GeometryResource resource)
        {
            Generator = generator;
            Resource = resource;
            Rest = Read<Vector3>(resource.Attributes.Require(AttributeIds.RestPosition).Buffer);
            Normals = Read<Vector3>(resource.Attributes.Require(AttributeIds.RestNormal).Buffer);
            Indices = new int[resource.Layout.IndexCount];
            resource.Indices.GetData(Indices);
            uint[] offsets = Read<uint>(resource.Topology.NeighbourOffsets);
            uint[] neighbours = Read<uint>(resource.Topology.Neighbours);
            Offsets = Array.ConvertAll(offsets, o => (int)o);
            Neighbours = Array.ConvertAll(neighbours, n => (int)n);
        }

        public IGeometryGenerator Generator { get; }
        public GeometryResource Resource { get; }
        public Vector3[] Rest { get; }
        public Vector3[] Normals { get; }
        public int[] Indices { get; }
        public int[] Offsets { get; }
        public int[] Neighbours { get; }
        public int VertexCount => Rest.Length;
        public int TriangleCount => Indices.Length / 3;

        public static ContactTestGeometry Icosphere(int frequency, float radius = 1f) =>
            Build(new IcosphereGenerator(frequency, radius));

        public static ContactTestGeometry Parametric(ParametricGeometryType type, int u, int v)
        {
            ParametricGeometrySettings settings = ParametricGeometrySettings.Default;
            settings.uSegments = u;
            settings.vSegments = v;
            return Build(new ParametricGeometryGenerator(type, settings));
        }

        public static ContactTestGeometry Build(IGeometryGenerator generator)
        {
            Assume.That(SystemInfo.supportsComputeShaders, "A graphics compute device is required.");
            GeometryResource resource = null;
            try
            {
                resource = new GeometryResource(generator.Plan());
                TopologyBuilder topology = new();
                AttributeProcessor attributes = new();
                GeometryValidator validator = new();
                using GeometryCommandScheduler scheduler = new("ProcGeo Test Contact Geometry");
                GeometryResource target = resource;
                scheduler.Record(command =>
                {
                    generator.Record(command, target);
                    topology.Record(command, target);
                    attributes.Record(command, target);
                    validator.Record(command, target);
                });
                scheduler.ExecuteOnce();
                uint[] failure = new uint[1];
                resource.Topology.Scratch.Failure.GetData(failure);
                Assert.That(failure[0], Is.Zero, "Topology builder failure flag.");
                ContactTestGeometry geometry = new(generator, resource);
                resource = null;
                return geometry;
            }
            catch
            {
                generator.Dispose();
                throw;
            }
            finally
            {
                resource?.Dispose();
            }
        }

        public static T[] Read<T>(GraphicsBuffer buffer) where T : struct
        {
            T[] result = new T[buffer.count];
            buffer.GetData(result);
            return result;
        }

        /// <summary>The vertex nearest <paramref name="point"/> (rest shape).</summary>
        public int Nearest(Vector3 point)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < Rest.Length; i++)
            {
                float d = (Rest[i] - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>Shortest paths along the edges of the rest shape from <paramref name="source"/>.</summary>
        public float[] GraphDistances(int source)
        {
            float[] distance = new float[VertexCount];
            Array.Fill(distance, float.PositiveInfinity);
            distance[source] = 0f;
            SortedSet<(float, int)> open = new() { (0f, source) };
            while (open.Count > 0)
            {
                (float d, int i) = open.Min;
                open.Remove(open.Min);
                if (d > distance[i]) continue;
                for (int slot = Offsets[i]; slot < Offsets[i + 1]; slot++)
                {
                    int j = Neighbours[slot];
                    float next = d + (Rest[j] - Rest[i]).magnitude;
                    if (next < distance[j])
                    {
                        open.Remove((distance[j], j));
                        distance[j] = next;
                        open.Add((next, j));
                    }
                }
            }
            return distance;
        }

        /// <summary>The vertices one edge away from <paramref name="vertex"/>.</summary>
        public IEnumerable<int> NeighboursOf(int vertex)
        {
            for (int slot = Offsets[vertex]; slot < Offsets[vertex + 1]; slot++)
                yield return Neighbours[slot];
        }

        public void Dispose()
        {
            Generator.Dispose();
            Resource.Dispose();
        }
    }
}
