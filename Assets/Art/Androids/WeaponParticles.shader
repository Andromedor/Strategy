Shader "Strategy/Weapon Particles"
{
    Properties
    {
        [Enum(Flash,0,Smoke,1,Tracer,2,Fire,3,Shell,4)] _Shape ("Shape", Float) = 0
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
                float3 normal : NORMAL;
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
                if (_Shape > 3.5)
                {
                    float3 world = TransformObjectToWorld(input.position);
                    half view = saturate(dot(TransformObjectToWorldNormal(input.normal), GetWorldSpaceNormalizeViewDir(world)));
                    output.color = _Tint;
                    output.color.a *= view * view * view;
                    output.color.rgb += half3(2,1.3,.85) * pow(view, 14);
                }
                return output;
            }
            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031, .11369, .13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1,0)), f.x),
                            lerp(Hash(i + float2(0,1)), Hash(i + 1), f.x), f.y);
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2 - 1;
                half4 color = input.color;
                half radius2 = dot(p, p);
                if (_Shape > 3.5)
                    return color;
                if (_Shape > 1.5 && _Shape < 2.5)
                {
                    // Слід плавно зникає по краях і на кінцях стрічки.
                    color.a *= saturate(1 - p.y*p.y) * saturate(1 - p.x*p.x);
                }
                else if (_Shape > .5)
                {
                    bool fire = _Shape > 2.5;
                    float t = _Time.y * (fire ? 2.8 : .52);
                    float2 q = p * 3.1 + float2(t * .38, -t);
                    half n = .54 * Noise(q) + .29 * Noise(q.yx * 2.3 + t)
                           + .17 * Noise(q * 5.7 - t);
                    // Радіальна маска обнуляє прозорість до краю квада навіть на піку шуму.
                    half density = saturate(.93 - radius2 + (n - .5) * .92);
                    color.a *= (1 - smoothstep(.52, .99, radius2)) * smoothstep(.07, .85, density);
                    if (fire)
                    {
                        half heat = saturate(1.57*n - .64*radius2);
                        color.rgb *= lerp(half3(.64,.026,.002), half3(4.2,1.6,.22), heat*heat);
                        color.rgb += half3(1,.85,.52) * smoothstep(.77,1,heat) * color.g;
                    }
                    else
                        color.rgb *= .32 + 1.38*n;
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
