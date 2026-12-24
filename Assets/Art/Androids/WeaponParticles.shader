Shader "Strategy/Weapon Particles"
{
    Properties
    {
        [Enum(Flash,0,Smoke,1,Tracer,2)] _Shape ("Shape", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination", Float) = 1
        [HDR] _Tint ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha [_DstBlend]
        ColorMask RGB
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Shape;
            CBUFFER_END

            struct Vertex
            {
                float3 position : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            Varyings Vert(Vertex input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                output.color = input.color * _Tint;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2 - 1;
                half4 color = input.color;
                half radius2 = dot(p, p);
                if (_Shape > 1.5)
                {
                    // Слід плавно зникає по краях і на кінцях стрічки.
                    color.a *= saturate(1 - p.y*p.y) * saturate(1 - p.x*p.x);
                }
                else if (_Shape > .5)
                {
                    half swirl = sin(p.x*7 + sin(p.y*6)) * sin(p.y*9 - p.x*4);
                    color.a *= 1 - smoothstep(.01, .89, radius2 + .09*swirl);
                }
                else
                {
                    half glow = saturate(1 - radius2);
                    half ray = saturate(1 - abs(p.x*p.y)*16);
                    half core = saturate(1 - radius2*8);
                    color.rgb *= half3(1, .68, .31);
                    color.rgb += half3(1, .87, .61)*core;
                    color.a *= glow * (.26*glow + .74*ray*ray);
                }
                return color;
            }
            ENDHLSL
        }
    }
}
