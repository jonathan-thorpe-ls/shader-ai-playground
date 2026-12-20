#ifndef SONOSTHESIA_PROCGEO_SURFACE_WAVE_INCLUDED
#define SONOSTHESIA_PROCGEO_SURFACE_WAVE_INCLUDED

// The strike record (Reactive Geometry Phase 8, plan §5.5), shared by the contact stage, which
// writes one per sphere when it strikes, and the surface wave, which reads them all. 48 bytes;
// SurfaceWaveStage.StrikeRecord is its C# twin.
struct PG_StrikeRecord
{
    // The three vertices of the triangle touched, and their barycentric weights. A strike from
    // code names one vertex with weight 1 and the others 0.
    uint3 vertices;
    // The fixed step at which the strike starts to enter the wave.
    uint startStep;
    float3 weights;
    // Signed, along the rest normal: a strike from the outer side pushes inward (negative).
    float impulse;
    // Colour times brightness, added to the glow layer.
    float3 glow;
    // Seconds over which the strike enters; zero for a record not in use.
    float contactTime;
};

// The cumulative envelope of a strike over its contact time: a raised cosine, so the strike
// starts and ends softly, and its whole sums to 1 whatever the step (it telescopes).
float PG_StrikeCumulative(float x)
{
    float t = saturate(x);
    return t - sin(6.28318530718 * t) * (1.0 / 6.28318530718);
}

// The share of a strike that enters between elapsed and elapsed + span.
float PG_StrikeShare(float elapsed, float span, float duration)
{
    float inverse = 1.0 / max(duration, 1e-6);
    return PG_StrikeCumulative((elapsed + span) * inverse) - PG_StrikeCumulative(elapsed * inverse);
}

#endif
