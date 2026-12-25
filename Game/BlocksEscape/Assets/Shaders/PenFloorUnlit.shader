// The pen's sandy floor, unlit; UVs are in cells.
Shader "BlocksEscape/PenFloorUnlit"
{
    Properties { [MainTexture] _BaseMap ("Sand", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float4 p : POSITION, float2 uv : TEXCOORD0) { Varyings o; o.positionCS = TransformObjectToHClip(p.xyz); o.uv = uv * _BaseMap_ST.xy; return o; }
            half4 Frag(Varyings i) : SV_Target { return half4(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb, 1); }
            ENDHLSL
        }
    }
}
