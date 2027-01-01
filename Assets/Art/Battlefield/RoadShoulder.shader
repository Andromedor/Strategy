Shader "Strategy/Road Shoulder"
{
    Properties { _DustColor("Dust", Color)=(.30,.25,.18,.45) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-60" }
        Pass
        {
            Name "Shoulder"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1,-1
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _DustColor;
            CBUFFER_END
            struct Attributes{float4 pos:POSITION;half4 paint:COLOR;};
            struct Varyings{float4 pos:SV_POSITION;float3 world:TEXCOORD0;half alpha:TEXCOORD1;};
            Varyings Vert(Attributes a){Varyings o;o.world=TransformObjectToWorld(a.pos.xyz);o.pos=TransformWorldToHClip(o.world);o.alpha=a.paint.a;return o;}
            half4 Frag(Varyings i):SV_Target
            {
                half noise=frac(sin(dot(floor(i.world.xz*18),float2(127.1,311.7)))*43758.5453);
                half3 col=_DustColor.rgb*lerp(.79h,1.13h,noise);
                return half4(BlendDistanceFog(col,i.pos),_DustColor.a*i.alpha*smoothstep(.06,.88,noise)*.78h);
            }
            ENDHLSL
        }
    }
}
