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

#endif
