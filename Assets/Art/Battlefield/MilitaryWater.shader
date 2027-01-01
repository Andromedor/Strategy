Shader "Strategy/Military Water"
{
    Properties
    {
        _ShallowColor("Muddy Shallows", Color)=(.46,.35,.21,.56)
        _DeepColor("Deep Green", Color)=(.085,.20,.15,.94)
        _FoamColor("Shore Foam", Color)=(.76,.78,.72,.79)
        _WaterNormal("Wave Normal (RG)",2D)="gray"{}
        _WaterNoise("Wave Noise",2D)="gray"{}
        _DepthFalloff("Absorption Distance (m)",Range(.1,5))=1.1
        _FoamWidth("Foam Width (m)",Range(.03,.9))=.34
        _WaveStrength("Wave Strength",Range(0,1))=.36
        _Roughness("Roughness",Range(.06,1))=.23
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Name "Water"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_WaterNormal); SAMPLER(sampler_WaterNormal);
            TEXTURE2D(_WaterNoise); SAMPLER(sampler_WaterNoise);
            CBUFFER_START(UnityPerMaterial)
            half4 _ShallowColor,_DeepColor,_FoamColor;
            half _DepthFalloff,_FoamWidth,_WaveStrength,_Roughness;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float3 positionWS:TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes a)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(a);
                UNITY_TRANSFER_INSTANCE_ID(a,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS=TransformObjectToWorld(a.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(o.positionWS);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 screenUV=GetNormalizedScreenSpaceUV(i.positionCS);
                float z=SampleSceneDepth(screenUV);
                #if !UNITY_REVERSED_Z
                    z=lerp(UNITY_NEAR_CLIP_VALUE,1,z);
                #endif
                float3 bottomWS=ComputeWorldSpacePosition(screenUV,z,UNITY_MATRIX_I_VP);
                float depth=clamp(i.positionWS.y-bottomWS.y,0,5);
                // Глибина містить і непрозорі мости. ZTest відсікає воду під настилом.
                #if UNITY_REVERSED_Z
                    if(z<.00001) depth=5;
                #else
                    if(z>.99999) depth=5;
                #endif
                float t=_Time.y;
                float2 field=i.positionWS.xz;
                half2 a=SAMPLE_TEXTURE2D(_WaterNormal,sampler_WaterNormal,field*.27+float2(.015,.06)*t).rg*2-1;
                half2 b=SAMPLE_TEXTURE2D(_WaterNormal,sampler_WaterNormal,field*.61+float2(-.037,.02)*t).rg*2-1;
                half3 n=normalize(half3((a.x+b.x*.65h)*_WaveStrength,1,(a.y+b.y*.65h)*_WaveStrength));
                half3 view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.positionWS,true),i.positionWS,half4(1,1,1,1),true,true);
                half3 h=SafeNormalize(view+sun.direction);
                half NoV=max(.001h,saturate(dot(n,view)));
                half NoL=max(.001h,saturate(dot(n,sun.direction)));
                half NoH=max(.001h,saturate(dot(n,h)));
                half VoH=saturate(dot(view,h));
                // Відблиски води під ковзним кутом за моделлю GGX/Smith/Schlick.
                half alpha=max(.025h,_Roughness*_Roughness);
                half a2=alpha*alpha;
                half dDenom=NoH*NoH*(a2-1)+1;
                half D=a2/max(.0001h,3.14159265h*dDenom*dDenom);
                half k=(_Roughness+1)*(_Roughness+1)*.125h;
                half G=NoV/(NoV*(1-k)+k)*NoL/(NoL*(1-k)+k);
                half fresnel=.02h+.98h*pow(1-VoH,5);
                half glint=min(2.5h,D*G*fresnel/max(.004h,4*NoV*NoL))*NoL*sun.shadowAttenuation;

                half absorption=1-exp(-depth/max(.1h,_DepthFalloff));
                half4 water=lerp(_ShallowColor,_DeepColor,absorption);
                half noise=SAMPLE_TEXTURE2D(_WaterNoise,sampler_WaterNoise,field*.34+t*float2(.021,-.009)).r;
                half pulse=.5h+.5h*sin(depth*24.0h-t*1.7h+noise*6.283h);
                half foam=(1-smoothstep(_FoamWidth*.22h,_FoamWidth,depth+(noise-.5h)*_FoamWidth*.42h))
                    *smoothstep(.2h,.72h,pulse*.65h+noise*.35h);
                half3 lit=water.rgb*(.65h+.35h*NoL*sun.shadowAttenuation);
                lit+=sun.color*glint;
                lit=lerp(lit,_FoamColor.rgb,foam*_FoamColor.a);
                lit=ClampExposed(GetPreExposureMultiplier()*BlendDistanceFog(lit,i.positionCS));
                return half4(lit,saturate(lerp(water.a,.98h,foam)));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
