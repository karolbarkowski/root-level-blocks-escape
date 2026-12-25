// Soft shadows as flat meshes with the darkness in vertex alpha: no texture, no shadow map.
// _Fade lightens the fence's shadow while the pen grows or leaves (SoftShadows).
Shader "BlocksEscape/SoftShadow"
{
    Properties { _Color ("Colour", Color) = (0.28, 0.15, 0.08, 1) _Fade ("Strength", Range(0, 1)) = 1 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Geometry+30" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Fade;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; };
            Varyings Vert(float4 p : POSITION, half4 c : COLOR) { Varyings o; o.positionCS = TransformObjectToHClip(p.xyz); o.color = half4(_Color.rgb, c.a * _Fade); return o; }
            half4 Frag(Varyings i) : SV_Target { return i.color; }
            ENDHLSL
        }
    }
}
