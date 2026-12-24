// What the opened copy of Unity's Sample Mesh adds. All of it is nothing at rest.

float Chance(float3 place, float time)
{
    return frac(sin(dot(place, float3(12.9898, 78.233, 37.719)) + frac(time * 7.13) * 43.7) * 43758.5453);
}

// Unity gives each grain a life when it is born, longer the farther it is from a plane, and burns it away at 0.68 of
// that life. Here a grain can be held before that moment, or brought to it: by the plane, by chance, or by a point.
void Dissolve(inout VFXAttributes attributes, in float hold, in float plane, in float knock, in StructuredBuffer<VisualPoint> points, in int count,
    in float4x4 toLocal, in float fling, in float time, in float step)
{
    float burn = attributes.lifetime * 0.672;
    if (attributes.age < burn)
    {
        attributes.age = max(0.0, attributes.age - step * hold);
        bool go = plane > 0 && attributes.initDistance < plane;
        go = go || (knock > 0 && Chance(attributes.position, time) < knock * step);
        for (int i = 0; i < count; i++)
        {
            VisualPoint p = points[i];
            float distance = length(attributes.position - mul(toLocal, float4(p.position, 1)).xyz);
            // An uneven edge: a strike breaks a piece off, it does not cut a ball out.
            if (p.release < 0.1 && distance < p.radius * p.strength * (0.6 + 0.6 * Chance(attributes.position, 0)))
            {
                go = true;
                attributes.velocity += p.direction * (fling * p.strength);
            }
        }
        if (go) attributes.age = burn;
    }
}
