// A block leaving through its gate (BlockExit): the block's own texture, lit like the blocks (Clay.hlsl),
// dissolving from the bottom up into light. _Dissolve (0..1) eats the model away along its height with
// noise, leaving a glowing edge; _Glow brightens what is left towards _EdgeColor.
//
// BlockExit gives each leaving block an instance of this material per texture, with _Bottom and _Height set to the
// model's world-space extent so the dissolve runs across the whole block whatever its size.
Shader "BlocksEscape/BlockDissolve"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [HDR] _EdgeColor ("Edge Colour", Color) = (0.6, 0.9, 1.6, 1)
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _Glow ("Glow", Range(0, 1)) = 0
        _EdgeWidth ("Edge Width", Range(0.01, 0.3)) = 0.08
        _NoiseScale ("Noise Scale", Float) = 6
        _Bottom ("Bottom (world y)", Float) = 0
        _Height ("Height (world)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _EdgeColor;
            float _Dissolve;
            float _Glow;
            float _EdgeWidth;
            float _NoiseScale;
            float _Bottom;
            float _Height;
        CBUFFER_END

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        float Noise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                             lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                             lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // Positive while the point is still there; the edge glows where it is small.
        float Remaining(float3 positionWS)
        {
            float h = saturate((positionWS.y - _Bottom) / max(_Height, 1e-4));
            float n = Noise(positionWS * _NoiseScale) * 0.5 + Noise(positionWS * _NoiseScale * 2.3) * 0.25;
            float value = h * 0.7 + n * 0.4; // 0 .. ~1.1
            return value - _Dissolve * 1.15;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Clay.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 occlusion : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.occlusion = ClayOcclusion(input.color.r);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float remaining = Remaining(input.positionWS);
                clip(remaining);

                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                float3 normalWS = normalize(input.normalWS);
                float3 color = albedo * ClayLight(normalWS) * input.occlusion;

                color = lerp(color, _EdgeColor.rgb, _Glow * 0.35);
                float edge = 1.0 - saturate(remaining / _EdgeWidth);
                color += _EdgeColor.rgb * edge * step(0.001, _Dissolve) * 2.0;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
