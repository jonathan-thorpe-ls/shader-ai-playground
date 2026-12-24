// What the opened copy of Unity's TexIndex Advanced adds in its Output contexts. All of it is nothing at rest.

float Slice(float row, float step)
{
    return frac(sin(row * 91.17 + step * 13.31) * 43758.5453) * 2.0 - 1.0;
}

// Pulls the picture apart in slices, everywhere by an amount and around the points by more.
void Tear(inout VFXAttributes attributes, in float tear, in float step, in StructuredBuffer<VisualPoint> points, in int count, in float4x4 toLocal, in float toss)
{
    float shift = Slice(floor(attributes.position.y * 14.0), step);
    attributes.position.x += shift * tear;
    for (int i = 0; i < count; i++)
    {
        VisualPoint p = points[i];
        float3 away = attributes.position - mul(toLocal, float4(p.position, 1)).xyz;
        float presence = p.release < 0 ? 1.0 : saturate(1.0 - p.release);
        float near = saturate(1.0 - length(away) / max(p.radius, 1e-3)) * presence * p.strength;
        attributes.position += (normalize(away + 1e-4) * 0.6 + float3(shift, 0, 0)) * (near * toss);
    }
}
