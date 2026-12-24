// What the opened copy of Unity's TexIndex Advanced adds in its Update contexts. All of it is nothing at rest.

// Unity's hologram dies and is built again every six seconds. Held, it stays as it is when it has been built.
void Hold(inout VFXAttributes attributes, in float hold)
{
    if (hold > 0.5) attributes.age = min(attributes.age, attributes.lifetime * 0.6);
}
