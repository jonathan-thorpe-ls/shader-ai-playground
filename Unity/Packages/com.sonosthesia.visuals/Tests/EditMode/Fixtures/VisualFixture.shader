Shader "Hidden/Sonosthesia/Visuals/Tests"
{
    Properties
    {
        _Amount ("Amount", Float) = 2
        _Tint ("Tint", Color) = (1, 0, 0, 1)
        _Aim ("Aim", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.sonosthesia.visuals/Runtime/Shaders/VisualPoints.hlsl"
            float _Amount;
            float4 _Tint, _Aim;
            float _Bands[4];
            float4 Vertex(float4 position : POSITION) : SV_POSITION { return position; }
            float4 Fragment() : SV_Target
            {
                float4 colour = _Tint * _Amount + _Aim + _Bands[3];
                for (int i = 0; i < VisualPointCount(); i++) colour.rgb += GetVisualPoint(i).position;
                return colour;
            }
            ENDHLSL
        }
    }
}
