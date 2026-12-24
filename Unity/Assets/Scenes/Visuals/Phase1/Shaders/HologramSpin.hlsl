// What the opened copy of Unity's TexIndex Advanced adds to the Update of its cube, the only one that turns.

// Turns the cube, in degrees per second squared. Nothing at 0.
void Spin(inout VFXAttributes attributes, in float spin, in float step)
{
    attributes.angularVelocityY += spin * step;
}
