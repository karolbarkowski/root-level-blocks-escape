// Scenery and menu props: pictures rendered in Blender (Blender/farm_props.py) with a transparent background and their
// own soft shadow. No lighting; drawn in the order of their renderers' Order in Layer, whatever their depth.
Shader "BlocksEscape/Picture"
{
    Properties { [MainTexture] _BaseMap ("Picture", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float4 p : POSITION, float2 uv : TEXCOORD0) { Varyings o; o.positionCS = TransformObjectToHClip(p.xyz); o.uv = uv; return o; }
            half4 Frag(Varyings i) : SV_Target { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); }
            ENDHLSL
        }
    }
}
