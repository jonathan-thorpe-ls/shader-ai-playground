using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public sealed class GeometryValidator
    {
        private readonly ComputeShader _shader;
        private readonly int _clearKernel;
        private readonly int _verticesKernel;
        private readonly int _edgesKernel;
        private readonly int _primitivesKernel;
        private readonly int _finalizeKernel;

        public GeometryValidator(ComputeShader shader = null)
        {
            _shader = GeometryCompute.Load(shader, "ProcGeo/Validate");
            _clearKernel = _shader.FindKernel("ClearValidation");
            _verticesKernel = _shader.FindKernel("ValidateVertices");
            _edgesKernel = _shader.FindKernel("ValidateEdges");
            _primitivesKernel = _shader.FindKernel("ValidatePrimitives");
            _finalizeKernel = _shader.FindKernel("FinalizeValidation");
        }

        public void Record(CommandBuffer command, GeometryResource resource)
        {
            command.SetComputeIntParam(_shader, GeometryValidatorIds.VertexCount, resource.Layout.VertexCount);
            command.SetComputeIntParam(_shader, GeometryValidatorIds.PrimitiveCount, resource.Layout.PrimitiveCount);
            command.SetComputeIntParam(_shader, GeometryValidatorIds.EdgeCount, resource.Layout.EdgeCapacity);
            command.SetComputeFloatParam(_shader, GeometryValidatorIds.Epsilon, 1e-7f);

            Bind(_clearKernel);
            command.DispatchCompute(_shader, _clearKernel, 1, 1, 1);
            Bind(_verticesKernel);
            Dispatch(command, _verticesKernel, resource.Layout.VertexCount);
            Bind(_edgesKernel);
            Dispatch(command, _edgesKernel, resource.Layout.EdgeCapacity);
            Bind(_primitivesKernel);
            Dispatch(command, _primitivesKernel, resource.Layout.PrimitiveCount);
            command.SetComputeBufferParam(
                _shader, _finalizeKernel, GeometryValidatorIds.ValidationResult, resource.ValidationResult);
            command.SetComputeBufferParam(
                _shader, _finalizeKernel, GeometryValidatorIds.GeometryHeader, resource.Header);
            command.DispatchCompute(_shader, _finalizeKernel, 1, 1, 1);

            void Bind(int kernel)
            {
                command.SetComputeBufferParam(
                    _shader, kernel, GeometryValidatorIds.ValidationResult, resource.ValidationResult);
                if (kernel == _verticesKernel)
                {
                    Set(GeometryValidatorIds.RestPositions, AttributeIds.RestPosition);
                    Set(GeometryValidatorIds.RestNormals, AttributeIds.RestNormal);
                    SetBuffer(GeometryValidatorIds.NeighbourOffsets, resource.Topology.NeighbourOffsets);
                    SetBuffer(GeometryValidatorIds.Neighbours, resource.Topology.Neighbours);
                }
                else if (kernel == _edgesKernel)
                {
                    SetBuffer(GeometryValidatorIds.Edges, resource.Topology.Edges);
                    SetBuffer(GeometryValidatorIds.RestLengths, resource.Topology.EdgeRestLength);
                    SetBuffer(GeometryValidatorIds.EdgeFaceCounts, resource.Topology.EdgeFaceCounts);
                }
                else if (kernel == _primitivesKernel)
                {
                    SetBuffer(GeometryValidatorIds.Indices, resource.Indices);
                    Set(GeometryValidatorIds.RestPositions, AttributeIds.RestPosition);
                }

                void Set(int property, AttributeId id) =>
                    SetBuffer(property, resource.Attributes.Require(id).Buffer);

                void SetBuffer(int property, GraphicsBuffer buffer) =>
                    command.SetComputeBufferParam(_shader, kernel, property, buffer);
            }
        }

        private void Dispatch(CommandBuffer command, int kernel, int count) =>
            command.DispatchCompute(_shader, kernel, GeometryCompute.Groups(count), 1, 1);
    }

    public readonly struct ValidationResult
    {
        public readonly uint ErrorCount;
        public readonly uint FirstElement;

        public ValidationResult(uint errorCount, uint firstElement)
        {
            ErrorCount = errorCount;
            FirstElement = firstElement;
        }
    }

    [NoAutoStaticsCleanup]
    internal static class GeometryValidatorIds
    {
        public static readonly int EdgeCount = Shader.PropertyToID("_EdgeCount");
        public static readonly int EdgeFaceCounts = Shader.PropertyToID("_EdgeFaceCounts");
        public static readonly int Edges = Shader.PropertyToID("_Edges");
        public static readonly int Epsilon = Shader.PropertyToID("_Epsilon");
        public static readonly int GeometryHeader = Shader.PropertyToID("_GeometryHeader");
        public static readonly int Indices = Shader.PropertyToID("_Indices");
        public static readonly int NeighbourOffsets = Shader.PropertyToID("_NeighbourOffsets");
        public static readonly int Neighbours = Shader.PropertyToID("_Neighbours");
        public static readonly int PrimitiveCount = Shader.PropertyToID("_PrimitiveCount");
        public static readonly int RestLengths = Shader.PropertyToID("_RestLengths");
        public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
        public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
        public static readonly int ValidationResult = Shader.PropertyToID("_ValidationResult");
        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
    }
}
