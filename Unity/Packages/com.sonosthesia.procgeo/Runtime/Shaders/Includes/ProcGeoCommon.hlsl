#ifndef SONOSTHESIA_PROCGEO_COMMON_INCLUDED
#define SONOSTHESIA_PROCGEO_COMMON_INCLUDED

// Shared constants and helpers for every ProcGeo compute shader.

static const float PG_TAU = 6.28318530718;
static const float PG_GOLDEN = 0.61803398875;
static const uint PG_NO_INDEX = 0xFFFFFFFF;

bool PG_IsFinite(float3 value)
{
    return !(any(isnan(value)) || any(isinf(value)));
}

float3 PG_FiniteOrZero(float3 value)
{
    return PG_IsFinite(value) ? value : 0.0;
}

// Per component: a NaN or infinite component becomes 0, the others are kept.
float4 PG_FiniteOrZero4(float4 value)
{
    float4 result = value;
    [unroll]
    for (uint component = 0; component < 4; component++)
    {
        if (isnan(value[component]) || isinf(value[component]))
            result[component] = 0.0;
    }
    return result;
}

float3 PG_SafeNormalize(float3 value, float3 fallback, float epsilon)
{
    return dot(value, value) > epsilon ? normalize(value) : fallback;
}

float3 PG_ClampLength(float3 value, float maximum)
{
    float lengthSquared = dot(value, value);
    return lengthSquared > maximum * maximum
        ? value * (maximum * rsqrt(lengthSquared))
        : value;
}

// Rodrigues rotation of value around a unit axis.
float3 PG_RotateAroundAxis(float3 value, float3 axis, float angle)
{
    float sine;
    float cosine;
    sincos(angle, sine, cosine);
    return value * cosine + cross(axis, value) * sine +
        axis * dot(axis, value) * (1.0 - cosine);
}

// Expresses offset (in the rest frame) in the live frame.
float3 PG_TransferFrame(
    float3 offset,
    float3 restTangent,
    float3 restNormal,
    float3 restBinormal,
    float3 liveTangent,
    float3 liveNormal,
    float3 liveBinormal)
{
    return liveTangent * dot(offset, restTangent) +
        liveNormal * dot(offset, restNormal) +
        liveBinormal * dot(offset, restBinormal);
}

uint PG_GroupCount(uint count)
{
    return (count + 63) / 64;
}

#endif
