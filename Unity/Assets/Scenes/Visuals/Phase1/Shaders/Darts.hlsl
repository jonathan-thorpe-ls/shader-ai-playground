// What the opened copy of Unity's Trigger Event on Collide adds. All of it is nothing at rest.

// Throws a dart so that it strikes a place on the board after the time of its flight. Unity's own carry no payload.
void Throw(inout VFXAttributes attributes, in float3 place, in float3 tint, in float strength, in float flight)
{
    if (strength > 0)
    {
        float time = max(flight, 0.05);
        attributes.velocity = (place - attributes.position) / time + float3(0, 0.5 * 9.81 * time, 0);
        attributes.color = tint;
    }
}
