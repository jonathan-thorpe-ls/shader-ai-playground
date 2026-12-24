// What the opened copy of Unity's TexIndex Advanced adds to its two cubes. They are drawn by a Shader Graph, where
// VFX Graph does not declare the points' structure, so a point cannot tear them. Nothing at rest.

// Pushes a whole cube aside: it is one particle and has no slices to pull apart.
void Jolt(inout VFXAttributes attributes, in float tear, in float step)
{
    attributes.position.x += (frac(sin(attributes.scaleX * 91.17 + step * 13.31) * 43758.5453) * 2.0 - 1.0) * tear;
}
