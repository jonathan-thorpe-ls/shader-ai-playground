#ifndef SONOSTHESIA_PROCGEO_NOISE_INCLUDED
#define SONOSTHESIA_PROCGEO_NOISE_INCLUDED

// Deterministic 2D value noise and bounded fBM, shared by path deformers.

static const int PG_MAXIMUM_OCTAVES = 6;

float2 PG_Hash22(float2 value, int seed)
{
    float3 p = float3(value, dot(value, float2(127.1, 311.7)) + float(seed));
    p = frac(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return frac((p.xx + p.yz) * p.zy);
}

// Returns a value in [0, 1].
float PG_ValueNoise(float2 value, int seed)
{
    static const float2 projection = float2(0.754877666, 0.569840296);
    float2 cell = floor(value);
    float2 local = frac(value);
    float2 weight = local * local * (3.0 - 2.0 * local);
    float a = dot(PG_Hash22(cell, seed), projection);
    float b = dot(PG_Hash22(cell + float2(1.0, 0.0), seed), projection);
    float c = dot(PG_Hash22(cell + float2(0.0, 1.0), seed), projection);
    float d = dot(PG_Hash22(cell + float2(1.0, 1.0), seed), projection);
    return lerp(lerp(a, b, weight.x), lerp(c, d, weight.x), weight.y);
}

// Normalised fBM in [-1, 1] with at most PG_MAXIMUM_OCTAVES octaves.
float PG_Fbm(float2 coordinate, int octaves, float lacunarity, float gain, int seed)
{
    float sum = 0.0;
    float normalizer = 0.0;
    float amplitude = 1.0;
    float frequency = 1.0;
    for (int octave = 0; octave < PG_MAXIMUM_OCTAVES; octave++)
    {
        if (octave >= octaves)
            break;
        sum += (PG_ValueNoise(coordinate * frequency, seed) * 2.0 - 1.0) * amplitude;
        normalizer += amplitude;
        frequency *= lacunarity;
        amplitude *= gain;
    }
    return sum / max(normalizer, 0.0001);
}


// Integer hash of a 3D cell to [0, 1) (PCG-style), the same on every GPU.
float PG_Hash31(int3 cell, int seed)
{
    uint h = uint(cell.x) * 0x8da6b343u ^ uint(cell.y) * 0xd8163841u ^ uint(cell.z) * 0xcb1ab31fu ^
        uint(seed) * 0x165667b1u;
    h = h * 747796405u + 2891336453u;
    h = ((h >> ((h >> 28u) + 4u)) ^ h) * 277803737u;
    h = (h >> 22u) ^ h;
    return float(h) * (1.0 / 4294967296.0);
}

// Smooth 3D value noise in [-1, 1], used by the attribute-weighted vertex deformer and
// channel effect (model importer phase 2).
float PG_ValueNoise3(float3 p, int seed)
{
    int3 cell = int3(floor(p));
    float3 f = frac(p);
    float3 w = f * f * (3.0 - 2.0 * f);
    float x00 = lerp(PG_Hash31(cell, seed), PG_Hash31(cell + int3(1, 0, 0), seed), w.x);
    float x10 = lerp(PG_Hash31(cell + int3(0, 1, 0), seed), PG_Hash31(cell + int3(1, 1, 0), seed), w.x);
    float x01 = lerp(PG_Hash31(cell + int3(0, 0, 1), seed), PG_Hash31(cell + int3(1, 0, 1), seed), w.x);
    float x11 = lerp(PG_Hash31(cell + int3(0, 1, 1), seed), PG_Hash31(cell + int3(1, 1, 1), seed), w.x);
    return 2.0 * lerp(lerp(x00, x10, w.y), lerp(x01, x11, w.y), w.z) - 1.0;
}

// The noise drifting through its cells at <speed x time>, as both noise users drift it.
float PG_DriftingNoise3(float3 p, float drift, int seed)
{
    return PG_ValueNoise3(p + float3(drift, 0.61803 * drift, 0.38197 * drift), seed);
}

#endif
