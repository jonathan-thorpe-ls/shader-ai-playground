#ifndef SONOSTHESIA_PROCGEO_SPATIAL_FALLOFF_INCLUDED
#define SONOSTHESIA_PROCGEO_SPATIAL_FALLOFF_INCLUDED

// Spatial source falloff shared by Phase 4 fields and path/vertex deformers.
// Modes match SpatialFalloffMode: 0 Constant, 1 Inverse, 2 Smoothstep.
// Bound by SpatialSourceBinding on the C# side.

float3 _SourceCenter;
float _InnerRadius;
float _OuterRadius;
float _SourceWeight;
int _FalloffMode;
int _SourceEnabled;

// Unweighted falloff shape in [0, 1].
// One return each: Metal's translator warns of an uninitialized result after an early one.
float PG_FalloffShape(float distanceFromSource, float inner, float outer, int mode)
{
    float t = saturate((distanceFromSource - inner) / max(outer - inner, 1e-5));
    float shape = 1.0 - smoothstep(inner, outer, distanceFromSource);
    if (mode == 0)
        shape = 1.0;
    else if (mode == 1)
        shape = 1.0 - smoothstep(0.0, 1.0, t);
    return distanceFromSource >= outer ? 0.0 : shape;
}

// Weighted falloff; 1 everywhere when the source is disabled.
float PG_SpatialFalloff(float3 position)
{
    float weighted = PG_FalloffShape(
        distance(position, _SourceCenter), _InnerRadius, _OuterRadius, _FalloffMode) *
        _SourceWeight;
    return _SourceEnabled == 0 ? 1.0 : weighted;
}

#endif
