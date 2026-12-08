#ifndef SONOSTHESIA_PROCGEO_VERTEX_DEFORMER_INCLUDED
#define SONOSTHESIA_PROCGEO_VERTEX_DEFORMER_INCLUDED

// Vertex deformer inputs: the path-skinned base pose. Deformers dispatch one
// thread per vertex and add to _VertexOffsets. Bound by
// VertexDeformerContext.BindInputs on the C# side.

#include "Packages/com.sonosthesia.procgeo/Runtime/Shaders/Includes/ProcGeoCommon.hlsl"

StructuredBuffer<float3> _BasePositions;
StructuredBuffer<float3> _BaseNormals;
StructuredBuffer<float3> _BaseTangents;
RWStructuredBuffer<float3> _VertexOffsets;

uint _VertexCount;
float _DeformTime;
float _DeformDeltaTime;
float _Epsilon;

#endif
