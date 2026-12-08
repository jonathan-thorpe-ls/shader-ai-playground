#ifndef SONOSTHESIA_PROCGEO_PATH_SET_INCLUDED
#define SONOSTHESIA_PROCGEO_PATH_SET_INCLUDED

// Path-set inputs and contribution outputs shared by path deformers and the
// path pipeline. Bound by PathDeformerContext.BindInputs on the C# side.
// Deformers dispatch one thread per sample (_PathSampleCount) and add to
// _PathContributions (positions), _PathTwists (radians about the tangent) or
// _PathForces (dynamic mode). The pipeline scales every contribution by the
// sample response, clamps it and resolves hierarchy attachment afterwards.

#include "Packages/com.sonosthesia.procgeo/Runtime/Shaders/Includes/ProcGeoCommon.hlsl"

static const uint PG_PATH_CLOSED = 1;
static const uint PG_PATH_INEXTENSIBLE = 2;

struct PathHeader
{
    uint sampleOffset;
    uint sampleCount;
    uint parent;
    uint parentSample;
    uint depth;
    uint flags;
    float restLength;
    float reserved;
};

StructuredBuffer<PathHeader> _PathHeaders;
StructuredBuffer<uint> _PathIds;
StructuredBuffer<float3> _RestPathPositions;
StructuredBuffer<float> _RestPathDistances;
StructuredBuffer<float3> _RestPathTangents;
StructuredBuffer<float3> _RestPathNormals;
StructuredBuffer<float3> _RestPathBinormals;
// Deformer outputs. The resolve kernel only reads them (define
// PG_PATH_DEFORMER_OUTPUTS_READ_ONLY) to stay within 8 UAVs per kernel.
#ifdef PG_PATH_DEFORMER_OUTPUTS_READ_ONLY
StructuredBuffer<float3> _PathContributions;
StructuredBuffer<float> _PathTwists;
StructuredBuffer<float3> _PathForces;
#else
RWStructuredBuffer<float3> _PathContributions;
RWStructuredBuffer<float> _PathTwists;
RWStructuredBuffer<float3> _PathForces;
#endif

// Previous update's live state, read-only for deformers. The pipeline
// (PG_PATH_PIPELINE) declares these as RW itself.
#ifndef PG_PATH_PIPELINE
StructuredBuffer<float3> _LivePathPositions;
StructuredBuffer<float3> _LivePathOffsets;
#endif

uint _PathSampleCount;
uint _PathCount;
float _DeformTime;
float _DeformDeltaTime;
float _Epsilon;

PathHeader PG_PathOf(uint sample)
{
    return _PathHeaders[_PathIds[sample]];
}

bool PG_IsClosed(PathHeader path)
{
    return (path.flags & PG_PATH_CLOSED) != 0;
}

uint PG_LocalIndex(PathHeader path, uint sample)
{
    return sample - path.sampleOffset;
}

// Sample index along its own path, normalised to [0, 1].
float PG_LocalIndex01(PathHeader path, uint sample)
{
    return path.sampleCount > 1
        ? float(sample - path.sampleOffset) / float(path.sampleCount - 1)
        : 0.0;
}

#ifndef PG_PATH_PIPELINE
// The previous update's base pose: rest shape carried by the parents' live
// frames, without this sample's own offset. Equals the rest position before
// the first update. Deformers that aim at a point use it so that children
// re-aim as their parents move, without feeding back their own offset.
float3 PG_PreviousBasePosition(uint sample)
{
    return _LivePathPositions[sample] - _LivePathOffsets[sample];
}

// Unit tangent of the previous base pose (central difference along the path).
float3 PG_PreviousBaseTangent(PathHeader path, uint sample)
{
    uint start = path.sampleOffset;
    uint end = start + path.sampleCount;
    bool closed = PG_IsClosed(path);
    uint previous = sample == start ? (closed ? end - 1 : start) : sample - 1;
    uint next = sample + 1 >= end ? (closed ? start : end - 1) : sample + 1;
    return PG_SafeNormalize(
        PG_PreviousBasePosition(next) - PG_PreviousBasePosition(previous),
        _RestPathTangents[sample],
        _Epsilon * _Epsilon);
}
#endif

// Arc length along its own path, normalised by the path rest length.
float PG_LocalDistance01(PathHeader path, uint sample)
{
    return _RestPathDistances[sample] / max(path.restLength, _Epsilon);
}

#endif
