Shader "Strategy/Military Micro Detail"
{
    Properties
    {
        _Color("Tint",Color)=(1,1,1,1)
        [HideInInspector] _Cull("Cull",Float)=0
        [HideInInspector] _BaseMap("Base Map",2D)="white"{}
        [HideInInspector] _BaseColor("Base Color",Color)=(1,1,1,1)
        [HideInInspector] _Cutoff("Cutoff",Float)=.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+2" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            CBUFFER_END
            struct Attributes{float4 pos:POSITION;half3 normal:NORMAL;half4 paint:COLOR;};
            struct Varyings{float4 pos:SV_POSITION;float3 world:TEXCOORD0;half3 n:TEXCOORD1;half4 paint:TEXCOORD2;};
            Varyings Vert(Attributes a)
            {
                Varyings o;o.world=TransformObjectToWorld(a.pos.xyz);o.pos=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(a.normal);o.paint=a.paint*_Color;return o;
            }
            half4 Frag(Varyings i,FRONT_FACE_TYPE facing:FRONT_FACE_SEMANTIC
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            ) : SV_Target0
            {
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
                half3 n=normalize(i.n)*IS_FRONT_VFACE(facing,1,-1);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world,false),i.world,half4(1,1,1,1),true,false);
                half3 shade=.43h+sun.color*saturate(dot(n,sun.direction))*sun.shadowAttenuation*.56h;
                half3 col=i.paint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=SRGBToLinear(col);
                #endif
                col=ClampExposed(GetPreExposureMultiplier()*BlendDistanceFog(col*shade,i.pos));
                return half4(col,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
