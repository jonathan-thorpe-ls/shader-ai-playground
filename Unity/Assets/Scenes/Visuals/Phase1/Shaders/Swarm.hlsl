// What the opened copy of Unity's Orient Advanced adds in its Update context. The struct VisualPoint is
// declared by Visual Effect Graph, from the C# struct of the same name.

// Shards part around the points and are thrown from the centre by a kick. Nothing with no points and no kick.
void Part(inout VFXAttributes attributes, in StructuredBuffer<VisualPoint> points, in int count, in float4x4 toLocal,
    in float push, in float kick, in float3 centre, in float step)
{
    float3 outward = attributes.position - centre;
    attributes.velocity += outward / max(length(outward), 1e-4) * (kick * step);
    for (int i = 0; i < count; i++)
    {
        VisualPoint p = points[i];
        float3 away = attributes.position - mul(toLocal, float4(p.position, 1)).xyz;
        float distance = length(away);
        float reach = max(p.radius, 1e-4);
        if (distance < reach)
        {
            float presence = p.release < 0 ? 1.0 : saturate(1.0 - p.release * 4.0);
            float near = 1.0 - distance / reach;
            attributes.velocity += away / max(distance, 1e-4) * (push * near * p.strength * presence * step);
        }
    }
}
