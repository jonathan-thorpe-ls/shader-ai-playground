// What the opened copy of Unity's Multi-Strip Periodic Burst adds in its Initialize context.

// Takes a ribbon to where it was launched. The effect's own ribbons carry no payload: their place and
// strength read 0, and nothing changes.
void Launch(inout VFXAttributes attributes, in float3 place, in float3 tint, in float strength)
{
    if (strength > 0)
    {
        attributes.position += place;
        attributes.velocity *= lerp(0.6, 1.25, strength);
        // The tint at the brightness Unity's gradient has here.
        float brightness = max(attributes.color.r, max(attributes.color.g, attributes.color.b));
        attributes.color = tint * brightness;
    }
}
