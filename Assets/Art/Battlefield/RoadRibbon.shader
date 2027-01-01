Shader "Strategy/RoadRibbon"
{
    Properties
    {
        _BaseColor ("Road surface", Color) = (0.27, 0.28, 0.28, 1)
        _ShoulderColor ("Shoulder", Color) = (0.45, 0.37, 0.29, 1)
        _Asphalt ("Asphalt (1) / dirt (0)", Range(0, 1)) = 1
    }
    SubShader
    {
        // Стрічка лежить поверх ґрунту, але має малюватися до екранних декалей.
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Pass
        {
            Name "RoadForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend 0 SrcAlpha OneMinusSrcAlpha
            // Залишаємо маску отримувача декалей від поверхні під стрічкою.
            ColorMask 0 1
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _ShoulderColor;
            float _Asphalt;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = input.uv;
                o.color = input.color;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.11369));
                p += dot(p, p.yx + 19.19);
                return frac((p.x + p.y) * p.x);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float distanceFromCenter = abs(i.uv.x * 2.0 - 1.0);
                float grit = Hash(floor(i.positionWS.xz * 9.0));
                float coarse = Hash(floor(i.positionWS.xz * 1.6));
                float ruts = 1.0 - smoothstep(0.015, 0.085, abs(distanceFromCenter - 0.43));
                float shoulder = smoothstep(0.70, 0.96, distanceFromCenter);
                float shade = lerp(0.91 + grit * .14 + coarse * .12 - ruts * .13, 0.94 + grit * .085 + coarse * .07, _Asphalt);
                half3 color = lerp(_BaseColor.rgb * shade, _ShoulderColor.rgb * (0.85 + coarse * .2), shoulder);
                float edgeLine = step(0.715, distanceFromCenter) * (1.0 - step(.738, distanceFromCenter));
                color = lerp(color, float3(.51, .47, .37), edgeLine * _Asphalt * .35);

                half3 n = normalize(i.normalWS);
                #if defined(_DBUFFER)
                    ApplyDecalToBaseColorAndNormal(i.positionCS, color, n);
                #endif
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS, false);
                Light light = GetMainLight(shadowCoord, i.positionWS, half4(1,1,1,1), true, false);
                half3 illumination = EvaluateAmbientProbe(n) + light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation;
                color *= max(illumination, half3(.16, .16, .16));
                color = ClampExposed(GetPreExposureMultiplier() * BlendDistanceFog(color, i.positionCS));
                return half4(color, saturate(i.color.a));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
