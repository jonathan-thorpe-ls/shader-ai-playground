using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using static Sonosthesia.Testing.BufferReads;

namespace Sonosthesia.ProcGeo.Tests
{
    public sealed class GraphDistanceOperatorTests
    {
        [Test]
        public void GraphDistance_MatchesCpuBreadthFirstSearch()
        {
            using GeometryTestContext context = GeometryTestContext.Build(2);
            using GraphDistanceOperator operation = new(new[] { 0 });
            operation.Execute(context.Resource);

            float[] actual = Read<float>(
                context.Resource.Attributes.Require(AttributeIds.GraphDistance).Buffer);
            int[] expected = CpuDistances(context.Resource, 0);
            Assert.That(actual.Length, Is.EqualTo(expected.Length));
            for (int index = 0; index < actual.Length; index++)
                Assert.That(actual[index], Is.EqualTo(expected[index]));
        }

        [Test]
        public void GraphDistance_MultipleSourcesUseClosestRing()
        {
            using GeometryTestContext context = GeometryTestContext.Build(2);
            uint[] neighbours = Read<uint>(context.Resource.Topology.Neighbours);
            int second = (int)neighbours[0];
            using GraphDistanceOperator operation = new(new[] { 0, second });
            operation.Execute(context.Resource);

            float[] actual = Read<float>(
                context.Resource.Attributes.Require(AttributeIds.GraphDistance).Buffer);
            int[] fromZero = CpuDistances(context.Resource, 0);
            int[] fromSecond = CpuDistances(context.Resource, second);
            for (int index = 0; index < actual.Length; index++)
            {
                int expected = Mathf.Min(fromZero[index], fromSecond[index]);
                Assert.That(actual[index], Is.EqualTo(expected));
            }
        }

        private static int[] CpuDistances(GeometryResource resource, int source)
        {
            int vertexCount = resource.Layout.VertexCount;
            uint[] offsets = Read<uint>(resource.Topology.NeighbourOffsets);
            uint[] neighbours = Read<uint>(resource.Topology.Neighbours);
            int[] distances = new int[vertexCount];
            for (int index = 0; index < distances.Length; index++)
                distances[index] = -1;
            Queue<int> queue = new();
            distances[source] = 0;
            queue.Enqueue(source);
            while (queue.Count > 0)
            {
                int vertex = queue.Dequeue();
                for (uint slot = offsets[vertex];
                     slot < offsets[vertex + 1];
                     slot++)
                {
                    int neighbour = (int)neighbours[slot];
                    if (distances[neighbour] >= 0)
                        continue;
                    distances[neighbour] = distances[vertex] + 1;
                    queue.Enqueue(neighbour);
                }
            }
            return distances;
        }
    }
}
