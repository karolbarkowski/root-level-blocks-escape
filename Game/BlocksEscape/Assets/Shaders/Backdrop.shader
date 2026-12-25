// The rendered meadow, filling the screen behind everything. Drawn after the pieces, so pixels they cover are skipped.
Shader "BlocksEscape/Backdrop"
{
    Properties { [MainTexture] _BaseMap ("Picture", 2D) = "white" {} _Aspect ("Picture width / height", Float) = 0.45 _Clouds ("Cloud darkness", Range(0, 0.4)) = 0.13 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off Cull Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _Aspect;
                float _Clouds;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half cloud : TEXCOORD1; };
            Varyings Vert(float4 p : POSITION)
            {
                Varyings o;
                o.positionCS = float4(p.xy * 2, UNITY_RAW_FAR_CLIP_VALUE, 1);
                #if UNITY_UV_STARTS_AT_TOP
                    if (_ProjectionParams.x < 0) o.positionCS.y = -o.positionCS.y;
                #endif
                float a = _ScreenParams.x / _ScreenParams.y / _Aspect; // cover the screen, cropping what doesn't fit
                o.uv = p.xy * (a > 1 ? float2(1, 1 / a) : float2(a, 1)) + 0.5;
                // Soft cloud shadows drift over the grass; the mesh is a grid fine enough to work them out per vertex.
                float2 c = float2(o.uv.x * _Aspect, o.uv.y) * 9 - _Time.y * float2(0.16, 0.07);
                float n = sin(c.x * 1.3 + sin(c.y * 0.9)) + sin(c.y * 1.1 + 1.7 * sin(c.x * 0.6 + 2)) + 0.5 * sin(c.x * 2.3 - c.y * 1.9);
                o.cloud = 1 - _Clouds * smoothstep(0.1, 1.5, n);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.cloud, 1); }
            ENDHLSL
        }
    }
}
