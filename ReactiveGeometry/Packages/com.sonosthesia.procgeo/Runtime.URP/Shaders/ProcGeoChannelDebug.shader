Shader "Sonosthesia/ProcGeo/ChannelDebug"
{
    // Shows one channel slot as colour: the slot's first three components as red,
    // green and blue, unlit. For checking what channel effects and static channels
    // put in the mesh, without writing a material for them.
    Properties
    {
        [Enum(Vertex Color, 0, UV1, 1, UV2, 2, UV3, 3)] _ChannelSlot ("Slot", Float) = 0
        _ChannelScale ("Scale", Float) = 1
        _BaseColor ("Base Color", Color) = (0.02, 0.03, 0.06, 1)
    }
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }
        Pass
        {
            Name "ChannelDebug"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _ChannelSlot;
                float _ChannelScale;
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float4 uv1 : TEXCOORD1;
                float4 uv2 : TEXCOORD2;
                float4 uv3 : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 value : TEXCOORD0;
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float4 value = input.color;
                if (_ChannelSlot > 2.5)
                    value = input.uv3;
                else if (_ChannelSlot > 1.5)
                    value = input.uv2;
                else if (_ChannelSlot > 0.5)
                    value = input.uv1;
                output.value = value * _ChannelScale;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                return half4(_BaseColor.rgb + saturate(input.value.rgb), 1);
            }
            ENDHLSL
        }
    }
}
