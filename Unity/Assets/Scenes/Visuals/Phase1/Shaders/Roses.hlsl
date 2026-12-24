// What the opened copy of Unity's Pivot Advanced adds. All of it is nothing at rest.

float Chance(float3 place, float time)
{
    return frac(sin(dot(place, float3(12.9898, 78.233, 37.719)) + frac(time * 7.13) * 43.7) * 43758.5453);
}

// Unity's petals open during the first half of their life and fall during the second. Here a petal can be held open,
// open faster, and be let go: by chance, or by a point, which throws it.
void Shed(inout VFXAttributes attributes, in float hold, in float pace, in float shed, in StructuredBuffer<VisualPoint> points, in int count,
    in float4x4 toLocal, in float fling, in float time, in float step)
{
    float fall = attributes.lifetime * 0.5;
    if (attributes.age < fall)
    {
        attributes.age += step * (pace - 1.0);
        if (hold > 0.5) attributes.age = min(attributes.age, attributes.lifetime * 0.44);
        bool go = shed > 0 && attributes.age > attributes.lifetime * 0.15 && Chance(attributes.position + attributes.angleY, time) < shed * step;
        for (int i = 0; i < count; i++)
        {
            VisualPoint p = points[i];
            float distance = length(attributes.position - mul(toLocal, float4(p.position, 1)).xyz);
            if (p.release < 0.1 && distance < p.radius)
            {
                go = true;
                attributes.velocity += p.direction * fling;
            }
        }
        if (go) attributes.age = fall;
    }
}
