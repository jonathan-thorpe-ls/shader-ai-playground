#ifndef SONOSTHESIA_VISUAL_POINTS_INCLUDED
#define SONOSTHESIA_VISUAL_POINTS_INCLUDED

// The points of the component Visual Points, for a Custom Function node of Shader Graph (Design §5).
// They are arrays in the property block: with no component, no block or in the graph's own preview they
// read as zero, so the count is 0 and a loop over them does nothing.

#define VISUAL_POINT_CAPACITY 64

float4 _VisualPointPlaces[VISUAL_POINT_CAPACITY];       // position in the world, strength
float4 _VisualPointDirections[VISUAL_POINT_CAPACITY];   // direction, age
float4 _VisualPointStates[VISUAL_POINT_CAPACITY];       // release (-1 while it lives), value, seed, radius
float _VisualPointCount;

struct VisualPointData
{
    float3 position;
    float strength;
    float3 direction;
    float age;
    float release;
    float value;
    float seed;
    float radius;
};

int VisualPointCount()
{
    return min((int)_VisualPointCount, VISUAL_POINT_CAPACITY);
}

VisualPointData GetVisualPoint(int index)
{
    VisualPointData p;
    p.position = _VisualPointPlaces[index].xyz;
    p.strength = _VisualPointPlaces[index].w;
    p.direction = _VisualPointDirections[index].xyz;
    p.age = _VisualPointDirections[index].w;
    p.release = _VisualPointStates[index].x;
    p.value = _VisualPointStates[index].y;
    p.seed = _VisualPointStates[index].z;
    p.radius = _VisualPointStates[index].w;
    return p;
}

// 1 while the point lives, then down to 0 over a time.
float VisualPointPresence(VisualPointData p, float fade)
{
    return p.release < 0 ? 1.0 : saturate(1.0 - p.release / max(fade, 1e-4));
}

#endif
