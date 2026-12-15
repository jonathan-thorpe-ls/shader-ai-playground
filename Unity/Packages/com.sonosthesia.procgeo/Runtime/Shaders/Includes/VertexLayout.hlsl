#ifndef SONOSTHESIA_PROCGEO_VERTEX_LAYOUT_INCLUDED
#define SONOSTHESIA_PROCGEO_VERTEX_LAYOUT_INCLUDED

// Mesh-bridge vertex streams, matching GeometryResource:
//   stream 0 (dynamic): float3 position, float3 normal
//   stream 1 (static):  float4 tangent, float2 uv0
// Indices are 32-bit triangle lists.

static const uint PG_DYNAMIC_VERTEX_STRIDE = 24;
static const uint PG_STATIC_VERTEX_STRIDE = 24;
static const uint PG_TRIANGLE_STRIDE = 12;

void PG_StoreDynamicVertex(
    RWByteAddressBuffer buffer,
    uint vertex,
    float3 position,
    float3 normal)
{
    uint offset = vertex * PG_DYNAMIC_VERTEX_STRIDE;
    buffer.Store3(offset, asuint(position));
    buffer.Store3(offset + 12, asuint(normal));
}

void PG_StoreDynamicNormal(RWByteAddressBuffer buffer, uint vertex, float3 normal)
{
    buffer.Store3(vertex * PG_DYNAMIC_VERTEX_STRIDE + 12, asuint(normal));
}

void PG_StoreStaticTangent(RWByteAddressBuffer buffer, uint vertex, float4 tangent)
{
    buffer.Store4(vertex * PG_STATIC_VERTEX_STRIDE, asuint(tangent));
}

void PG_StoreStaticVertex(
    RWByteAddressBuffer buffer,
    uint vertex,
    float4 tangent,
    float2 uv)
{
    uint offset = vertex * PG_STATIC_VERTEX_STRIDE;
    buffer.Store4(offset, asuint(tangent));
    buffer.Store2(offset + 16, asuint(uv));
}

uint3 PG_LoadTriangle(ByteAddressBuffer indices, uint primitive)
{
    return indices.Load3(primitive * PG_TRIANGLE_STRIDE);
}

#endif
