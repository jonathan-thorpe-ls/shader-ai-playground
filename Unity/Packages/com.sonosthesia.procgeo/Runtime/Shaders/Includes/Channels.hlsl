#ifndef SONOSTHESIA_PROCGEO_CHANNELS_INCLUDED
#define SONOSTHESIA_PROCGEO_CHANNELS_INCLUDED

// Channel effect output: one named run of float components in the mesh's dynamic
// channel stream (GeometryResource.DynamicChannels). Effects dispatch one thread
// per vertex and call PG_WriteChannel. Bound by ChannelEffectContext.BindInputs
// and ChannelTarget.Bind on the C# side.

#include "Packages/com.sonosthesia.procgeo/Runtime/Shaders/Includes/ProcGeoCommon.hlsl"

static const uint PG_CHANNEL_REPLACE = 0;
static const uint PG_CHANNEL_ADD = 1;
static const uint PG_CHANNEL_MAXIMUM = 2;

RWByteAddressBuffer _ChannelStream;
// Bytes per vertex of the stream, and of the channel's first component in it.
uint _ChannelStride;
uint _ChannelOffset;
// Components the channel has (1 to 4); the rest of the value is ignored.
uint _ChannelWidth;
uint _ChannelBlend;
uint _ChannelVertexCount;
float _ChannelTime;
float _ChannelDeltaTime;

void PG_WriteChannel(uint vertex, float4 value)
{
    uint address = vertex * _ChannelStride + _ChannelOffset;
    [unroll(4)]
    for (uint component = 0; component < 4; component++)
    {
        if (component < _ChannelWidth)
        {
            float incoming = value[component];
            if (isnan(incoming) || isinf(incoming))
                incoming = 0.0;
            uint at = address + component * 4;
            float current = asfloat(_ChannelStream.Load(at));
            float result = incoming;
            if (_ChannelBlend == PG_CHANNEL_ADD)
                result = current + incoming;
            else if (_ChannelBlend == PG_CHANNEL_MAXIMUM)
                result = max(current, incoming);
            _ChannelStream.Store(at, asuint(result));
        }
    }
}

#endif
