// The level map (LevelMap): one mesh of pictures from the map's atlas, tinted and faded by vertex colour. No lighting.
Shader "BlocksEscape/Map"
{
    Properties { [MainTexture] _BaseMap ("Atlas", 2D) = "white" {} }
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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            Varyings Vert(float4 p : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR) { Varyings o; o.positionCS = TransformObjectToHClip(p.xyz); o.uv = uv; o.color = color; return o; }
            half4 Frag(Varyings i) : SV_Target { return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * i.color; }
            ENDHLSL
        }
    }
}
