// What the opened copies of Unity's shader graphs add (scenes 7 and 10 to 15). Every function gives back what it was
// given, or nothing, when no music and no touch act on it.

#ifndef SURFACES_INCLUDED
#define SURFACES_INCLUDED

#include "Packages/com.sonosthesia.visuals/Runtime/Shaders/VisualPoints.hlsl"

// ---- for all ---------------------------------------------------------------------------------------

// Unity's colour, brighter or darker. 1 as shipped.
void Shine_float(float3 In, float Glow, out float3 Out)
{
    Out = In * Glow;
}

// A constant of Unity's, times a factor. 1 as shipped.
void Scaled_float(float In, float Factor, out float Out)
{
    Out = In * Factor;
}

void Scaled2_float(float2 In, float Factor, out float2 Out)
{
    Out = In * Factor;
}

// Unity's clock, stopped when Own is 0, and a phase in its place. As shipped with 1 and 0.
void Drift_float(float In, float Own, float Phase, out float Out)
{
    Out = In * step(0.5, Own) + Phase;
}

// The light that the points and a glow give a surface of a colour: the higher Contrast, the more it is in the bright
// parts of the colour. Nothing at rest.
void Emit_float(float3 Base, float3 World, float3 Tint, float Glow, float PointGlow, float Contrast, out float3 Out)
{
    float light = Glow;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float near = saturate(1.0 - distance(World, p.position) / max(p.radius, 1e-3));
        light += near * near * p.strength * PointGlow * VisualPointPresence(p, 0.6);
    }
    Out = pow(max(Base, 1e-4), Contrast) * Tint * light;
}

// A ring that runs away from each point, from -1 to 1 across it and dying with its age.
float Rings(float3 world, float speed, float width, float life, bool wave, out float2 away)
{
    float sum = 0.0;
    away = 0.0;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float2 offset = world.xz - p.position.xz;
        float distance = length(offset);
        float x = (distance - p.age * speed) / max(width, 1e-3);
        float left = saturate(1.0 - p.age / max(life, 1e-3));
        float ring = exp(-x * x) * left * left * p.strength;
        away += offset / max(distance, 1e-3) * ring;
        sum += wave ? ring * cos(x * 3.0) : ring;
    }
    return sum;
}

// ---- 10, the ocean ---------------------------------------------------------------------------------

// The sum of Unity's waves, with the rings of what fell in. In the space of the object, whose height is not scaled.
void Ripple_float(float3 In, float3 World, float Height, out float3 Out)
{
    float2 away;
    Out = In + float3(0.0, Rings(World, 1.6, 0.28, 3.0, true, away) * Height, 0.0);
}

// Light in the crests, and along the rings.
void Crests_float(float3 World, float3 Centre, float3 Tint, float Glow, float Crest, float RingGlow, out float3 Out)
{
    float up = saturate(0.5 + (World.y - Centre.y) / max(Crest, 1e-3) * 0.5);
    float2 away;
    Out = Tint * (pow(up, 4.0) * Glow + Rings(World, 1.6, 0.2, 1.4, false, away) * RingGlow);
}

// ---- 11, the flag ----------------------------------------------------------------------------------

// How far the cloth stands out of its plane: a point stops it and presses it away.
void Hold_float(float In, float3 World, float Press, out float Out)
{
    Out = In;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float x = distance(World.xy, p.position.xy) / max(p.radius, 1e-3);
        float near = exp(-x * x * 2.0) * saturate(p.strength) * VisualPointPresence(p, 0.5);
        Out = lerp(Out, Press, near);
    }
}

// Light on the folds of the cloth that stand towards the eye, and around a point.
void Folds_float(float3 World, float3 Centre, float3 Tint, float Glow, float Depth, float PointGlow, out float3 Out)
{
    float fold = saturate(0.5 + (Centre.z - World.z) / max(Depth, 1e-3) * 0.5);
    float light = Glow * (0.06 + fold * fold);
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float near = saturate(1.0 - distance(World.xy, p.position.xy) / max(p.radius, 1e-3));
        light += near * near * p.strength * PointGlow * VisualPointPresence(p, 0.6);
    }
    Out = Tint * light;
}

// ---- 12, the grass ---------------------------------------------------------------------------------

// Where a blade leans and how far: Unity's lean, a sway, the ring of each pulse as it passes, and points that part it.
void Lean(float amount, float2 direction, float3 root, float sway, float phase, float gust, out float2 to, out float far)
{
    float2 lean = direction * (amount + sway * sin(root.x * 0.9 + root.z * 0.6 - phase));
    float2 away = 0.0;
    if (gust != 0.0)
    {
        Rings(root, 7.0, 0.5, 0.9, false, away);
        lean += away * gust;
    }
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        if (p.radius < 0.2) continue; // A pulse, not a touch.
        float2 offset = root.xz - p.position.xz;
        float distance = length(offset);
        float near = saturate(1.0 - distance / p.radius) * p.strength * VisualPointPresence(p, 0.6);
        lean = lerp(lean, offset / max(distance, 1e-3) * 0.95, saturate(near * 2.0));
    }
    far = min(length(lean), 0.97);
    to = far > 1e-4 ? lean / far : direction;
}

void LeanTo_float(float2 In, float Amount, float3 Root, float Sway, float Phase, float Gust, out float2 Out)
{
    float far;
    Lean(Amount, In, Root, Sway, Phase, Gust, Out, far);
}

void LeanBy_float(float In, float3 Root, float Sway, float Phase, float Gust, out float Out)
{
    float2 to;
    Lean(In, float2(1.0, 0.0), Root, Sway, Phase, Gust, to, Out);
}

// Light in the tips, where the ring of a pulse passes and all over.
void Tips_float(float3 World, float3 Root, float3 Tint, float Glow, float RingGlow, out float3 Out)
{
    float2 away;
    float tip = saturate((World.y - Root.y) * 1.6);
    float light = Glow + (RingGlow != 0.0 ? Rings(Root, 7.0, 0.5, 0.9, false, away) * RingGlow : 0.0);
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        if (p.radius >= 0.2) light += saturate(1.0 - distance(Root.xz, p.position.xz) / p.radius) * p.strength * VisualPointPresence(p, 0.6) * 0.8;
    }
    Out = Tint * tip * tip * light;
}

// ---- 13, the shapes --------------------------------------------------------------------------------

// A size, larger while a point is near the shape.
void Swell_float(float2 In, float Factor, float3 Centre, float Swell, out float2 Out)
{
    float grow = 0.0;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        grow = max(grow, saturate(1.0 - distance(Centre, p.position) / max(p.radius, 1e-3)) * p.strength * VisualPointPresence(p, 0.4));
    }
    Out = In * (Factor + Swell * grow);
}

// ---- 14, the flow ----------------------------------------------------------------------------------

// Unity's flow map holds a direction as 0 to 1. A point turns it to run away from itself.
void Push_float(float3 In, float3 World, float Push, out float3 Out)
{
    Out = In;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float2 offset = World.xy - p.position.xy;
        float distance = length(offset);
        float near = saturate(1.0 - distance / max(p.radius, 1e-3)) * p.strength * VisualPointPresence(p, 0.8);
        Out.rg = lerp(Out.rg, 0.5 + offset / max(distance, 1e-3) * 0.5, saturate(near * Push));
    }
}

// ---- 15, the windows -------------------------------------------------------------------------------

float RoomHash(float3 room, float seed)
{
    return frac(sin(dot(room, float3(12.9898, 78.233, 37.719)) + seed * 4.1414) * 43758.5453);
}

// Whether the light of a room is on. Unity's own coin with Own at 1; else a third of the rooms follow each of three
// lights, some of them at a time by the step, and a room with a point in it is lit.
void Rooms_float(float In, float3 Object, float3 World, float Count, float Own, float Low, float Middle, float High, float Step, float Share, out float Out)
{
    float3 room = floor((Object + 0.5) * Count * 0.999);
    float kind = floor(RoomHash(room, 1.0) * 3.0);
    float light = kind < 1.0 ? Low : kind < 2.0 ? Middle : High;
    float on = Own >= 0.5 ? In : RoomHash(room, 2.0 + Step) < Share ? light : 0.0;
    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float3 at = mul(GetWorldToObjectMatrix(), float4(GetCameraRelativePositionWS(p.position - p.direction * 0.01), 1.0)).xyz;
        float3 apart = abs(floor((at + 0.5) * Count * 0.999) - room);
        if (max(apart.x, max(apart.y, apart.z)) < 0.5) on = max(on, 1.5 * p.strength * VisualPointPresence(p, 1.2));
    }
    Out = on;
}

#endif
