#ifndef SONOSTHESIA_PROCGEO_REGION_SET_INCLUDED
#define SONOSTHESIA_PROCGEO_REGION_SET_INCLUDED

// Region deformer inputs and outputs: one transform per region, built each frame
// from identity. Bound by RegionDeformerContext.BindInputs on the C# side.
// A deformer dispatches one thread per region and adds to the transform with
// PG_MoveRegion, PG_TurnRegion and PG_ScaleRegion.

#include "Packages/com.sonosthesia.procgeo/Runtime/Shaders/Includes/ProcGeoCommon.hlsl"

uint _RegionCount;
float _RegionTime;
float _RegionDeltaTime;

StructuredBuffer<float3> _RegionCentres;
StructuredBuffer<float3> _RegionAxes;
RWStructuredBuffer<float3> _RegionOffsets;
// Quaternions as (x, y, z, w).
RWStructuredBuffer<float4> _RegionRotations;
RWStructuredBuffer<float> _RegionScales;
// Largest weight a deformer gave the region this frame.
RWStructuredBuffer<float> _RegionActivity;

float4 PG_QuaternionAxisAngle(float3 axis, float angle)
{
    float sine;
    float cosine;
    sincos(angle * 0.5, sine, cosine);
    return float4(axis * sine, cosine);
}

// The rotation that applies b, then a.
float4 PG_QuaternionMultiply(float4 a, float4 b)
{
    return float4(
        a.w * b.xyz + b.w * a.xyz + cross(a.xyz, b.xyz),
        a.w * b.w - dot(a.xyz, b.xyz));
}

float3 PG_QuaternionRotate(float4 rotation, float3 value)
{
    return value + 2.0 * cross(rotation.xyz, cross(rotation.xyz, value) + rotation.w * value);
}

float4 PG_QuaternionOrIdentity(float4 rotation)
{
    float lengthSquared = dot(rotation, rotation);
    float4 result = float4(0.0, 0.0, 0.0, 1.0);
    if (lengthSquared > 1e-12 && !isinf(lengthSquared))
        result = rotation * rsqrt(lengthSquared);
    return result;
}

uint PG_HashUint(uint value)
{
    value ^= value >> 16;
    value *= 0x7feb352du;
    value ^= value >> 15;
    value *= 0x846ca68bu;
    value ^= value >> 16;
    return value;
}

// A value in [0, 1) that is fixed for a region and a seed.
float PG_RegionHash(uint region, uint seed)
{
    return float(PG_HashUint(region * 0x9e3779b9u + seed * 0x85ebca6bu + 0x165667b1u) >> 8) *
        (1.0 / 16777216.0);
}

// A unit direction that is fixed for a region and a seed, evenly spread over the sphere.
float3 PG_RegionDirection(uint region, uint seed)
{
    float height = PG_RegionHash(region, seed + 17u) * 2.0 - 1.0;
    float angle = PG_RegionHash(region, seed + 43u) * PG_TAU;
    float radius = sqrt(saturate(1.0 - height * height));
    return float3(radius * cos(angle), height, radius * sin(angle));
}

void PG_MoveRegion(uint region, float3 offset)
{
    _RegionOffsets[region] += offset;
}

// Turns the region about its centre, after whatever turned it before.
void PG_TurnRegion(uint region, float3 axis, float angle)
{
    _RegionRotations[region] = PG_QuaternionMultiply(
        PG_QuaternionAxisAngle(axis, angle), _RegionRotations[region]);
}

void PG_ScaleRegion(uint region, float scale)
{
    _RegionScales[region] *= scale;
}

void PG_MarkRegion(uint region, float weight)
{
    _RegionActivity[region] = max(_RegionActivity[region], abs(weight));
}

#endif
