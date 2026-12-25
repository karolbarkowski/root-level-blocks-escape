// Blocks, gates and fence: one atlas, soft light from the upper left worked out from the normal alone, and ambient
// occlusion baked into vertex red. No shadow map, cookie or light probe lookups: one texture sample per pixel.
// Vertex green 1 marks faces (and the blankets' nightcaps), 0.5 tails: _Faceless collapses both to nothing, _Sleep the
// tails, which would poke through the blanket.
// Vertex alpha 0 marks eyes: the sleeping version of an eye lies one 128 px tile above it in the atlas.
Shader "BlocksEscape/Clay"
{
    Properties
    {
        [MainTexture] _BaseMap ("Atlas", 2D) = "white" {}
        _Sleep ("Asleep", Range(0, 1)) = 0
        [Toggle] _Faceless ("Without face", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Clay.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _Sleep;
                float _Faceless;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1; half4 data : TEXCOORD2; }; // data: light tint, gloss
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.positionCS = i.color.g > 0.25 && (_Faceless > 0.5 || (_Sleep > 0.5 && i.color.g < 0.75)) ? float4(0, 0, 0, 1) : TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv + float2(0, i.color.a < 0.5 ? _Sleep * 0.0625 : 0);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                half ao = i.color.r;
                o.data = half4(ClayOcclusion(ao), ao * (i.color.a < 0.5 ? 0.0 : 1.0));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half3 n = normalize(i.normalWS);
                half3 light = ClayLight(n);
                half h = saturate(dot(n, half3(-0.23, 0.945, 0.03)));  // between the light and a camera 70 degrees up
                h *= h; h *= h; h *= h; h *= h;
                return half4(albedo * light * i.data.rgb + h * h * 0.10 * i.data.a, 1);
            }
            ENDHLSL
        }
    }
}
