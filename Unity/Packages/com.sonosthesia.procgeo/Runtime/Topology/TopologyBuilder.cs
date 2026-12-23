using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public sealed class TopologyBuilder
    {
        private readonly ComputeShader _shader;
        private readonly int _clear;
        private readonly int _countPrimitives;
        private readonly int _prepareScatter;
        private readonly int _scatter;
        private readonly int _sortDedupe;
        private readonly int _compactNeighbours;
        private readonly int _markEdges;
        private readonly int _compactEdges;
        private readonly int _reverseEdges;
        private readonly int _sortFaces;
        private readonly int _edgeData;
        private readonly int _boundary;

        public TopologyBuilder(ComputeShader shader = null)
        {
            _shader = GeometryCompute.Load(shader, "ProcGeo/TopologyBuild");
            _clear = _shader.FindKernel("ClearVertices");
            _countPrimitives = _shader.FindKernel("CountPrimitives");
            _prepareScatter = _shader.FindKernel("PrepareProvisionalScatter");
            _scatter = _shader.FindKernel("ScatterNeighboursAndFaces");
            _sortDedupe = _shader.FindKernel("SortDedupeNeighbours");
            _compactNeighbours = _shader.FindKernel("CompactNeighbours");
            _markEdges = _shader.FindKernel("MarkEdges");
            _compactEdges = _shader.FindKernel("CompactEdges");
            _reverseEdges = _shader.FindKernel("AssignReverseEdgeIds");
            _sortFaces = _shader.FindKernel("SortFaces");
            _edgeData = _shader.FindKernel("ComputeEdgeData");
            _boundary = _shader.FindKernel("ComputeBoundaryAndDegrees");
        }

        public void Record(CommandBuffer command, GeometryResource resource)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            if (resource.Layout.Topology != PrimitiveTopology.Triangles)
                throw new NotSupportedException("Phase 1 topology build supports triangle meshes only.");

            GeometryLayout layout = resource.Layout;
            TopologyBuffers topology = resource.Topology;
            TopologyScratchBuffers scratch = topology.Scratch;
            int vertices = layout.VertexCount;
            int primitives = layout.PrimitiveCount;
            int directedCapacity = layout.EdgeCapacity * 2;

            SetCommon(command, resource);
            BindKernel(command, _clear, resource);
            Dispatch(command, _clear, vertices);
            BindKernel(command, _countPrimitives, resource);
            Dispatch(command, _countPrimitives, primitives);

            Scan(command, scratch.Degrees, vertices, scratch.ProvisionalOffsets);
            Scan(command, scratch.FaceDegrees, vertices, topology.VertexFaceOffsets);
            BindKernel(command, _prepareScatter, resource);
            Dispatch(command, _prepareScatter, vertices);
            BindKernel(command, _scatter, resource);
            Dispatch(command, _scatter, primitives);
            BindKernel(command, _sortDedupe, resource);
            Dispatch(command, _sortDedupe, vertices);

            Scan(command, scratch.UniqueCounts, vertices, topology.NeighbourOffsets);
            BindKernel(command, _compactNeighbours, resource);
            Dispatch(command, _compactNeighbours, vertices);

            BindKernel(command, _markEdges, resource);
            Dispatch(command, _markEdges, directedCapacity);
            Scan(command, scratch.DirectedMarks, directedCapacity, scratch.EdgePositions);
            BindKernel(command, _compactEdges, resource);
            Dispatch(command, _compactEdges, directedCapacity);
            BindKernel(command, _reverseEdges, resource);
            Dispatch(command, _reverseEdges, directedCapacity);

            BindKernel(command, _sortFaces, resource);
            Dispatch(command, _sortFaces, vertices);
            BindKernel(command, _edgeData, resource);
            Dispatch(command, _edgeData, Math.Max(primitives, layout.EdgeCapacity));
            BindKernel(command, _boundary, resource);
            Dispatch(command, _boundary, vertices);
        }

        private void SetCommon(CommandBuffer command, GeometryResource resource)
        {
            GeometryLayout layout = resource.Layout;
            command.SetComputeIntParam(_shader, TopologyBuilderIds.VertexCount, layout.VertexCount);
            command.SetComputeIntParam(_shader, TopologyBuilderIds.PrimitiveCount, layout.PrimitiveCount);
            command.SetComputeIntParam(_shader, TopologyBuilderIds.DirectedCapacity, layout.EdgeCapacity * 2);
            command.SetComputeIntParam(_shader, TopologyBuilderIds.EdgeCapacity, layout.EdgeCapacity);
            command.SetComputeIntParam(_shader, TopologyBuilderIds.MaxSortDegree, layout.MaxSortDegree);
        }

        private void Scan(
            CommandBuffer command,
            GraphicsBuffer input,
            int count,
            GraphicsBuffer offsets)
        {
            int init = _shader.FindKernel("ScanInit");
            int stepKernel = _shader.FindKernel("ScanStep");
            int offsetsKernel = _shader.FindKernel("WriteOffsets");
            GraphicsBuffer scanA = _scanScratchA;
            GraphicsBuffer scanB = _scanScratchB;

            command.SetComputeIntParam(_shader, TopologyBuilderIds.ScanCount, count);
            command.SetComputeBufferParam(_shader, init, TopologyBuilderIds.ScanInput, input);
            command.SetComputeBufferParam(_shader, init, TopologyBuilderIds.ScanInclusiveA, scanA);
            Dispatch(command, init, Math.Max(count, 1));

            GraphicsBuffer read = scanA;
            GraphicsBuffer write = scanB;
            for (int stride = 1; stride < count; stride <<= 1)
            {
                command.SetComputeIntParam(_shader, TopologyBuilderIds.ScanStep, stride);
                command.SetComputeBufferParam(_shader, stepKernel, TopologyBuilderIds.ScanRead, read);
                command.SetComputeBufferParam(_shader, stepKernel, TopologyBuilderIds.ScanWrite, write);
                Dispatch(command, stepKernel, count);
                (read, write) = (write, read);
            }

            command.SetComputeBufferParam(_shader, offsetsKernel, TopologyBuilderIds.ScanFinal, read);
            command.SetComputeBufferParam(_shader, offsetsKernel, TopologyBuilderIds.OffsetOutput, offsets);
            Dispatch(command, offsetsKernel, count + 1);
        }

        private GraphicsBuffer _scanScratchA;
        private GraphicsBuffer _scanScratchB;

        private void BindKernel(CommandBuffer command, int kernel, GeometryResource resource)
        {
            TopologyBuffers topology = resource.Topology;
            TopologyScratchBuffers scratch = topology.Scratch;
            _scanScratchA = scratch.ScanA;
            _scanScratchB = scratch.ScanB;
            AttributeSet attributes = resource.Attributes;

            if (kernel == _clear)
            {
                Set(TopologyBuilderIds.Degrees, scratch.Degrees);
                Set(TopologyBuilderIds.FaceDegrees, scratch.FaceDegrees);
                Set(TopologyBuilderIds.UniqueCounts, scratch.UniqueCounts);
                Set(TopologyBuilderIds.BoundaryWeights, attributes.Require(AttributeIds.BoundaryWeight).Buffer);
                Set(TopologyBuilderIds.NeighbourCounts, attributes.Require(AttributeIds.NeighbourCount).Buffer);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _countPrimitives)
            {
                Set(TopologyBuilderIds.Indices, resource.Indices);
                Set(TopologyBuilderIds.Degrees, scratch.Degrees);
                Set(TopologyBuilderIds.FaceDegrees, scratch.FaceDegrees);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _prepareScatter)
            {
                Set(TopologyBuilderIds.ProvisionalOffsets, scratch.ProvisionalOffsets);
                Set(TopologyBuilderIds.Cursors, scratch.Cursors);
                Set(TopologyBuilderIds.FaceCursors, scratch.FaceCursors);
                Set(TopologyBuilderIds.VertexFaceOffsets, topology.VertexFaceOffsets);
            }
            else if (kernel == _scatter)
            {
                Set(TopologyBuilderIds.Indices, resource.Indices);
                Set(TopologyBuilderIds.Cursors, scratch.Cursors);
                Set(TopologyBuilderIds.ProvisionalNeighbours, scratch.ProvisionalNeighbours);
                Set(TopologyBuilderIds.FaceCursors, scratch.FaceCursors);
                Set(TopologyBuilderIds.VertexFaces, topology.VertexFaces);
            }
            else if (kernel == _sortDedupe)
            {
                Set(TopologyBuilderIds.ProvisionalOffsets, scratch.ProvisionalOffsets);
                Set(TopologyBuilderIds.ProvisionalNeighbours, scratch.ProvisionalNeighbours);
                Set(TopologyBuilderIds.UniqueCounts, scratch.UniqueCounts);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _compactNeighbours)
            {
                Set(TopologyBuilderIds.ProvisionalOffsets, scratch.ProvisionalOffsets);
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.ProvisionalNeighbours, scratch.ProvisionalNeighbours);
                Set(TopologyBuilderIds.UniqueCounts, scratch.UniqueCounts);
                Set(TopologyBuilderIds.Neighbours, topology.Neighbours);
                Set(TopologyBuilderIds.DirectedSources, scratch.DirectedSources);
                Set(TopologyBuilderIds.NeighbourCounts, attributes.Require(AttributeIds.NeighbourCount).Buffer);
            }
            else if (kernel == _markEdges)
            {
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.NeighboursRead, topology.Neighbours);
                Set(TopologyBuilderIds.DirectedSourcesRead, scratch.DirectedSources);
                Set(TopologyBuilderIds.DirectedMarks, scratch.DirectedMarks);
            }
            else if (kernel == _compactEdges)
            {
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.NeighboursRead, topology.Neighbours);
                Set(TopologyBuilderIds.NeighbourEdge, topology.NeighbourEdge);
                Set(TopologyBuilderIds.Edges, topology.Edges);
                Set(TopologyBuilderIds.EdgeTypes, topology.EdgeTypes);
                Set(TopologyBuilderIds.EdgeFaceCounts, topology.EdgeFaceCounts);
                Set(TopologyBuilderIds.DirectedMarksRead, scratch.DirectedMarks);
                Set(TopologyBuilderIds.DirectedSourcesRead, scratch.DirectedSources);
                Set(TopologyBuilderIds.EdgePositions, scratch.EdgePositions);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _reverseEdges)
            {
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.NeighboursRead, topology.Neighbours);
                Set(TopologyBuilderIds.NeighbourEdge, topology.NeighbourEdge);
                Set(TopologyBuilderIds.DirectedSourcesRead, scratch.DirectedSources);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _sortFaces)
            {
                Set(TopologyBuilderIds.VertexFaceOffsets, topology.VertexFaceOffsets);
                Set(TopologyBuilderIds.VertexFaces, topology.VertexFaces);
            }
            else if (kernel == _edgeData)
            {
                Set(TopologyBuilderIds.Indices, resource.Indices);
                Set(TopologyBuilderIds.RestPositions, attributes.Require(AttributeIds.RestPosition).Buffer);
                Set(TopologyBuilderIds.EdgesRead, topology.Edges);
                Set(TopologyBuilderIds.RestLengths, topology.EdgeRestLength);
                Set(TopologyBuilderIds.AttributeEdgeRestLengths, attributes.Require(AttributeIds.EdgeRestLength).Buffer);
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.NeighboursRead, topology.Neighbours);
                Set(TopologyBuilderIds.NeighbourEdge, topology.NeighbourEdge);
                Set(TopologyBuilderIds.EdgeFaceCounts, topology.EdgeFaceCounts);
                Set(TopologyBuilderIds.Failure, scratch.Failure);
            }
            else if (kernel == _boundary)
            {
                Set(TopologyBuilderIds.NeighbourOffsets, topology.NeighbourOffsets);
                Set(TopologyBuilderIds.NeighbourEdge, topology.NeighbourEdge);
                Set(TopologyBuilderIds.EdgeFaceCountsRead, topology.EdgeFaceCounts);
                Set(TopologyBuilderIds.BoundaryWeights, attributes.Require(AttributeIds.BoundaryWeight).Buffer);
            }

            void Set(int property, GraphicsBuffer buffer) =>
                command.SetComputeBufferParam(_shader, kernel, property, buffer);
        }

        private void Dispatch(CommandBuffer command, int kernel, int count)
        {
            command.DispatchCompute(_shader, kernel, GeometryCompute.Groups(count), 1, 1);
        }
    }

    [NoAutoStaticsCleanup]
    internal static class TopologyBuilderIds
    {
        public static readonly int AttributeEdgeRestLengths = Shader.PropertyToID("_AttributeEdgeRestLengths");
        public static readonly int BoundaryWeights = Shader.PropertyToID("_BoundaryWeights");
        public static readonly int Cursors = Shader.PropertyToID("_Cursors");
        public static readonly int Degrees = Shader.PropertyToID("_Degrees");
        public static readonly int DirectedCapacity = Shader.PropertyToID("_DirectedCapacity");
        public static readonly int DirectedMarks = Shader.PropertyToID("_DirectedMarks");
        public static readonly int DirectedMarksRead = Shader.PropertyToID("_DirectedMarksRead");
        public static readonly int DirectedSources = Shader.PropertyToID("_DirectedSources");
        public static readonly int DirectedSourcesRead = Shader.PropertyToID("_DirectedSourcesRead");
        public static readonly int EdgeCapacity = Shader.PropertyToID("_EdgeCapacity");
        public static readonly int EdgeFaceCounts = Shader.PropertyToID("_EdgeFaceCounts");
        public static readonly int EdgeFaceCountsRead = Shader.PropertyToID("_EdgeFaceCountsRead");
        public static readonly int EdgePositions = Shader.PropertyToID("_EdgePositions");
        public static readonly int EdgeTypes = Shader.PropertyToID("_EdgeTypes");
        public static readonly int Edges = Shader.PropertyToID("_Edges");
        public static readonly int EdgesRead = Shader.PropertyToID("_EdgesRead");
        public static readonly int FaceCursors = Shader.PropertyToID("_FaceCursors");
        public static readonly int FaceDegrees = Shader.PropertyToID("_FaceDegrees");
        public static readonly int Failure = Shader.PropertyToID("_Failure");
        public static readonly int Indices = Shader.PropertyToID("_Indices");
        public static readonly int MaxSortDegree = Shader.PropertyToID("_MaxSortDegree");
        public static readonly int NeighbourCounts = Shader.PropertyToID("_NeighbourCounts");
        public static readonly int NeighbourEdge = Shader.PropertyToID("_NeighbourEdge");
        public static readonly int NeighbourOffsets = Shader.PropertyToID("_NeighbourOffsets");
        public static readonly int Neighbours = Shader.PropertyToID("_Neighbours");
        public static readonly int NeighboursRead = Shader.PropertyToID("_NeighboursRead");
        public static readonly int OffsetOutput = Shader.PropertyToID("_OffsetOutput");
        public static readonly int PrimitiveCount = Shader.PropertyToID("_PrimitiveCount");
        public static readonly int ProvisionalNeighbours = Shader.PropertyToID("_ProvisionalNeighbours");
        public static readonly int ProvisionalOffsets = Shader.PropertyToID("_ProvisionalOffsets");
        public static readonly int RestLengths = Shader.PropertyToID("_RestLengths");
        public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
        public static readonly int ScanCount = Shader.PropertyToID("_ScanCount");
        public static readonly int ScanFinal = Shader.PropertyToID("_ScanFinal");
        public static readonly int ScanInclusiveA = Shader.PropertyToID("_ScanInclusiveA");
        public static readonly int ScanInput = Shader.PropertyToID("_ScanInput");
        public static readonly int ScanRead = Shader.PropertyToID("_ScanRead");
        public static readonly int ScanStep = Shader.PropertyToID("_ScanStep");
        public static readonly int ScanWrite = Shader.PropertyToID("_ScanWrite");
        public static readonly int UniqueCounts = Shader.PropertyToID("_UniqueCounts");
        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
        public static readonly int VertexFaceOffsets = Shader.PropertyToID("_VertexFaceOffsets");
        public static readonly int VertexFaces = Shader.PropertyToID("_VertexFaces");
    }
}
