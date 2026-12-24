// What the opened copies of Unity's effects do to a colour in their Output contexts. A file of its own: a file is
// compiled whole into every context that uses one of its functions.

// Unity's colour, made brighter or darker. 1 as shipped.
void Shine(inout VFXAttributes attributes, in float glow)
{
    attributes.color *= glow;
}

// Unity's colour, tinted. White as shipped.
void Tint(inout VFXAttributes attributes, in float4 tint)
{
    attributes.color *= tint.rgb;
}
