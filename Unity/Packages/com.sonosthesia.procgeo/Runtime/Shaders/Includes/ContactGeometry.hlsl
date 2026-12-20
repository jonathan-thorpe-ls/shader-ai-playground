#ifndef SONOSTHESIA_PROCGEO_CONTACT_GEOMETRY_INCLUDED
#define SONOSTHESIA_PROCGEO_CONTACT_GEOMETRY_INCLUDED

// Where a sphere touches a triangle mesh (Reactive Geometry Phase 8, plan §5.4): the closest
// point on a triangle, and the packed value whose atomic minimum picks the closest triangle
// to a sphere. The only straight-line geometry of contact (plan rule 4). Every function has
// one return: Metal's translator warns of an uninitialized result after an early one.

// The packed minimum: distance in the high 15 bits, through a square-root curve so that the
// bits are spent near contact, and the triangle in the low 17 bits (D2, D12).
static const uint PG_CONTACT_TRIANGLE_BITS = 17;
static const uint PG_CONTACT_TRIANGLE_MASK = (1u << 17) - 1u;
static const float PG_CONTACT_DISTANCE_LEVELS = 32767.0;
static const uint PG_CONTACT_NONE = 0xFFFFFFFF;

// Barycentric weights of the point of triangle abc closest to p (Ericson, Real-Time Collision
// Detection §5.1.5), as one chain of cases.
float3 PG_ClosestBarycentric(float3 p, float3 a, float3 b, float3 c)
{
    float3 ab = b - a;
    float3 ac = c - a;
    float3 ap = p - a;
    float3 bp = p - b;
    float3 cp = p - c;
    float d1 = dot(ab, ap);
    float d2 = dot(ac, ap);
    float d3 = dot(ab, bp);
    float d4 = dot(ac, bp);
    float d5 = dot(ab, cp);
    float d6 = dot(ac, cp);
    float va = d3 * d6 - d5 * d4;
    float vb = d5 * d2 - d1 * d6;
    float vc = d1 * d4 - d3 * d2;
    float3 weights;
    if (d1 <= 0.0 && d2 <= 0.0)
    {
        weights = float3(1.0, 0.0, 0.0);
    }
    else if (d3 >= 0.0 && d4 <= d3)
    {
        weights = float3(0.0, 1.0, 0.0);
    }
    else if (vc <= 0.0 && d1 >= 0.0 && d3 <= 0.0)
    {
        float v = d1 / max(d1 - d3, 1e-30);
        weights = float3(1.0 - v, v, 0.0);
    }
    else if (d6 >= 0.0 && d5 <= d6)
    {
        weights = float3(0.0, 0.0, 1.0);
    }
    else if (vb <= 0.0 && d2 >= 0.0 && d6 <= 0.0)
    {
        float w = d2 / max(d2 - d6, 1e-30);
        weights = float3(1.0 - w, 0.0, w);
    }
    else if (va <= 0.0 && (d4 - d3) >= 0.0 && (d5 - d6) >= 0.0)
    {
        float w = (d4 - d3) / max((d4 - d3) + (d5 - d6), 1e-30);
        weights = float3(0.0, 1.0 - w, w);
    }
    else
    {
        float denominator = 1.0 / max(va + vb + vc, 1e-30);
        float v = vb * denominator;
        float w = vc * denominator;
        weights = float3(1.0 - v - w, v, w);
    }
    return weights;
}

float3 PG_Barycentric(float3 weights, float3 a, float3 b, float3 c)
{
    return weights.x * a + weights.y * b + weights.z * c;
}

// A lower bound on the distance from p to triangle abc: to its centroid, less the largest
// distance from the centroid to a corner. Cheap, and never more than the true distance.
float PG_TriangleLowerBound(float3 p, float3 a, float3 b, float3 c)
{
    float3 centre = (a + b + c) * (1.0 / 3.0);
    float reach = sqrt(max(max(dot(a - centre, a - centre), dot(b - centre, b - centre)),
        dot(c - centre, c - centre)));
    return length(p - centre) - reach;
}

// The 15-bit level of a distance within range: monotone, so the minimum of packed values is
// the minimum of distances (to the quantum) and then of triangle indices.
uint PG_ContactLevel(float distance, float range)
{
    float x = saturate(distance / max(range, 1e-12));
    return (uint)round(sqrt(x) * PG_CONTACT_DISTANCE_LEVELS);
}

uint PG_PackContact(float distance, float range, uint primitive)
{
    return (PG_ContactLevel(distance, range) << PG_CONTACT_TRIANGLE_BITS) |
        (primitive & PG_CONTACT_TRIANGLE_MASK);
}

uint PG_ContactTriangle(uint packed)
{
    return packed & PG_CONTACT_TRIANGLE_MASK;
}

// The distance a level stands for.
float PG_ContactLevelDistance(uint level, float range)
{
    float x = (float)level / PG_CONTACT_DISTANCE_LEVELS;
    return x * x * range;
}

#endif
