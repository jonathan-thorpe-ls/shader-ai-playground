// What the opened copy of Unity's Multi-Strip Spawn Rate adds. All of it is nothing at rest.

// The ribbons lean towards a point and wind around it.
void Lean(inout VFXAttributes attributes, in StructuredBuffer<VisualPoint> points, in int count, in float4x4 toLocal, in float pull, in float step)
{
    for (int i = 0; i < count; i++)
    {
        VisualPoint p = points[i];
        float3 to = mul(toLocal, float4(p.position, 1)).xyz - attributes.position;
        float distance = max(length(to), 1e-3);
        float reach = max(p.radius, 1e-3);
        if (distance < reach)
        {
            float presence = p.release < 0 ? 1.0 : saturate(1.0 - p.release * 3.0);
            float near = 1.0 - distance / reach;
            float3 inward = to / distance;
            float3 around = cross(inward, float3(0, 0, 1));
            attributes.velocity += (inward + around * 0.8) * (pull * near * p.strength * presence * step);
        }
    }
}
