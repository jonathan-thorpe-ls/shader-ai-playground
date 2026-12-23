using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Scripting.LifecycleManagement;

namespace Sonosthesia.ProcGeo
{
    public sealed class AttributeProcessor
    {
        private readonly ComputeShader _shader;
        private readonly int _normalsKernel;

        public AttributeProcessor(ComputeShader shader = null)
        {
            _shader = GeometryCompute.Load(shader, "ProcGeo/Normals");
            _normalsKernel = _shader.FindKernel("ComputeNormalsAndCurvature");
        }

        public void Record(CommandBuffer command, GeometryResource resource)
        {
            command.SetComputeIntParam(_shader, AttributeProcessorIds.VertexCount, resource.Layout.VertexCount);
            command.SetComputeFloatParam(_shader, AttributeProcessorIds.Epsilon, 1e-6f);
            command.SetComputeBufferParam(_shader, _normalsKernel, AttributeProcessorIds.Indices, resource.Indices);
            BindAttribute(AttributeProcessorIds.RestPositions, AttributeIds.RestPosition);
            BindAttribute(AttributeProcessorIds.RestNormals, AttributeIds.RestNormal);
            BindBuffer(AttributeProcessorIds.NeighbourOffsets, resource.Topology.NeighbourOffsets);
            BindBuffer(AttributeProcessorIds.Neighbours, resource.Topology.Neighbours);
            BindBuffer(AttributeProcessorIds.VertexFaceOffsets, resource.Topology.VertexFaceOffsets);
            BindBuffer(AttributeProcessorIds.VertexFaces, resource.Topology.VertexFaces);
            BindAttribute(AttributeProcessorIds.Curvature, AttributeIds.Curvature);
            command.SetComputeBufferParam(
                _shader, _normalsKernel, AttributeProcessorIds.DynamicVertices, resource.Live.DynamicVertices);
            command.DispatchCompute(
                _shader,
                _normalsKernel,
                GeometryCompute.Groups(resource.Layout.VertexCount),
                1,
                1);

            void BindAttribute(int property, AttributeId id) =>
                command.SetComputeBufferParam(
                    _shader, _normalsKernel, property, resource.Attributes.Require(id).Buffer);

            void BindBuffer(int property, GraphicsBuffer buffer) =>
                command.SetComputeBufferParam(_shader, _normalsKernel, property, buffer);
        }
    }

    [NoAutoStaticsCleanup]
    internal static class AttributeProcessorIds
    {
        public static readonly int Curvature = Shader.PropertyToID("_Curvature");
        public static readonly int DynamicVertices = Shader.PropertyToID("_DynamicVertices");
        public static readonly int Epsilon = Shader.PropertyToID("_Epsilon");
        public static readonly int Indices = Shader.PropertyToID("_Indices");
        public static readonly int NeighbourOffsets = Shader.PropertyToID("_NeighbourOffsets");
        public static readonly int Neighbours = Shader.PropertyToID("_Neighbours");
        public static readonly int RestNormals = Shader.PropertyToID("_RestNormals");
        public static readonly int RestPositions = Shader.PropertyToID("_RestPositions");
        public static readonly int VertexCount = Shader.PropertyToID("_VertexCount");
        public static readonly int VertexFaceOffsets = Shader.PropertyToID("_VertexFaceOffsets");
        public static readonly int VertexFaces = Shader.PropertyToID("_VertexFaces");
    }
}
