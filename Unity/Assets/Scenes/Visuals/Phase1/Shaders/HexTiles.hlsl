// What the opened copy of Unity's Hex Grid adds to its emission: the light of each tile, from the bands of
// a spectrum and from the points on it, and the rings the points send. All of it is zero at rest.

#ifndef HEX_TILES_INCLUDED
#define HEX_TILES_INCLUDED

#include "Packages/com.sonosthesia.visuals/Runtime/Shaders/VisualPoints.hlsl"

#define HEX_BANDS 24
float _Bands[HEX_BANDS];

// The centre of the tile under a coordinate, as Unity's sub graph divides the plane, in the same coordinate.
float2 HexCentre(float2 uv, float2 scale)
{
    float2 p = uv * scale;
    float2 q = float2(p.x * 2.0 * 0.5773503, p.y + p.x * 0.5773503);
    float2 cell = floor(q);
    float2 f = frac(q);
    float v = cell.x + cell.y - 3.0 * floor((cell.x + cell.y) / 3.0);
    float2 id = cell + step(1.0, v) - step(2.0, v) * step(f.xy, f.yx);
    return float2(id.x * 0.8660254, id.y - id.x * 0.5) / scale;
}

void HexTiles_float(float3 World, float2 UV, float2 Scale, float Grid, float TileID, float3 LowBand, float3 HighBand,
    float3 PointColor, float RingSpeed, float RingWidth, float RingLife, out float3 Light)
{
    // What a step of the coordinate is in the world: exact on a flat surface, where one is linear in the other.
    float2 ux = ddx(UV), uy = ddy(UV);
    float3 wx = ddx(World), wy = ddy(World);
    float det = ux.x * uy.y - ux.y * uy.x;
    float inverse = abs(det) > 1e-20 ? 1.0 / det : 0.0;
    float3 alongU = (wx * uy.y - wy * ux.y) * inverse;
    float3 alongV = (wy * ux.x - wx * uy.x) * inverse;
    float2 tile = HexCentre(UV, Scale);
    float3 centre = World + alongU * (tile.x - UV.x) + alongV * (tile.y - UV.y);

    float band = min(floor(TileID * HEX_BANDS), HEX_BANDS - 1.0);
    Light = lerp(LowBand, HighBand, band / (HEX_BANDS - 1.0)) * _Bands[(int)band];

    int count = VisualPointCount();
    for (int i = 0; i < count; i++)
    {
        VisualPointData p = GetVisualPoint(i);
        float away = distance(centre, p.position);
        float ring = (away - p.age * RingSpeed) / max(RingWidth, 1e-4);
        float life = saturate(1.0 - p.age / max(RingLife, 1e-4));
        // The tile the point is in, whatever its radius, and those whose centre the radius reaches.
        float3 offset = p.position - World;
        float2 at = UV + float2(dot(offset, alongU) / max(dot(alongU, alongU), 1e-8), dot(offset, alongV) / max(dot(alongV, alongV), 1e-8));
        float2 apart = abs(HexCentre(at, Scale) - tile) * Scale;
        float under = away < p.radius || max(apart.x, apart.y) < 0.25 ? VisualPointPresence(p, RingLife * 0.5) * 2.0 : 0.0;
        Light += PointColor * (p.strength * (exp(-ring * ring) * life * life + under));
    }
    Light *= Grid;
}

void HexTiles_half(half3 World, half2 UV, half2 Scale, half Grid, half TileID, half3 LowBand, half3 HighBand,
    half3 PointColor, half RingSpeed, half RingWidth, half RingLife, out half3 Light)
{
    float3 light;
    HexTiles_float(World, UV, Scale, Grid, TileID, LowBand, HighBand, PointColor, RingSpeed, RingWidth, RingLife, light);
    Light = light;
}

#endif
