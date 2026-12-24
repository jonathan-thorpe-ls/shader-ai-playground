// What the opened copy of Unity's Strip GPU Event adds. All of it is nothing at rest.

// Takes a mushroom to where it was planted. Unity's own carry no payload: their strength reads 0.
void Plant(inout VFXAttributes attributes, in float3 place, in float strength)
{
    if (strength > 0)
    {
        attributes.position += float3(place.x, 0, place.z);
        attributes.velocity *= 0.3; // Unity's cluster spreads from one place; a planted one stands where it was planted.
        attributes.size *= lerp(0.6, 1.25, strength);
    }
}
