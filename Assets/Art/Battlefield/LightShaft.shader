Shader "Strategy/LightShaft"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off Blend One One
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float3 _Origin,_Axis,_Beam;
            float _Range,_Spread;
            struct V { float4 p:SV_POSITION; float3 world:TEXCOORD0; };
            V Vert(float3 card:POSITION)
            {
                float2 corner=card.xy;
                float3 center=_Origin+_Axis*_Range*.46;
                V o;
                float3 view=TransformWorldToView(center);
                view.xy+=corner*_Range*(.61+.58*_Spread);
                o.world=mul(UNITY_MATRIX_I_V,float4(view,1)).xyz;
                o.p=mul(UNITY_MATRIX_P,float4(view,1));
                if(unity_OrthoParams.w>.5)o.p=float4(2,2,2,1);
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float2 uv=GetNormalizedScreenSpaceUV(i.p);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 wall=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                float3 ray=-GetWorldSpaceNormalizeViewDir(i.world);
                float3 center=_Origin+_Axis*_Range*.44;
                float3 closest=i.world+dot(center-i.world,ray)*ray;
                float end=min(_Range,dot(wall-closest,ray));
                float stepSize=max(0,end+_Range)/12;
                float density=0;
                [unroll] for(int j=0;j<12;j++)
                {
                    float3 p=closest+ray*((j+.5)*stepSize-_Range)-_Origin;
                    float d=dot(p,_Axis);
                    float radial=length(p-_Axis*d);
                    float inside=saturate(1-radial/max(.05,d*_Spread));
                    density+=step(0,d)*inside*inside*saturate(1-d/_Range);
                }
                return half4(_Beam*(density*stepSize),0);
            }
            ENDHLSL
        }
    }
}
