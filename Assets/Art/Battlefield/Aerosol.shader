Shader "Strategy/Aerosol"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            StructuredBuffer<float4> _Spawn;
            TEXTURE2D(_Vision); SAMPLER(sampler_Vision);
            float4 _Field, _RainOrigin;
            float _Masked,_Clock,_Rain,_RainCount,_RainHeight;
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR0; };
            float rand(float v){return frac(sin(v*53.59+7.72)*7437.37);}
            V Vert(float3 card:POSITION)
            {
                V o=(V)0;
                float2 q=card.xy;
                uint k=(uint)card.z;
                if(unity_OrthoParams.w>.5){o.pos=float4(2,2,2,1);return o;}
                o.uv=q;
                float seed=rand(k+1);
                if(k>=768+_RainCount){o.pos=float4(2,2,2,1);return o;}
                if(k>=768)
                {
                    // Краплі рухаються у світових координатах, а не поверх екрана.
                    float height=max(1,_RainHeight), extent=max(1,_RainOrigin.w);
                    float3 velocity=float3(2.5,-12,1.3)*(.74+.52*seed);
                    float phase=frac(rand(k*8.1)+_Clock*velocity.y/height);
                    float2 lateral=frac(float2(seed,rand(k*3.2))+_Clock*velocity.xz/(2*extent));
                    float3 p=_RainOrigin.xyz+float3((lateral.x-.5)*2*extent,phase*height,(lateral.y-.5)*2*extent);
                    float3 view=TransformWorldToView(p);
                    float2 axis=normalize(TransformWorldToViewDir(velocity).xy+float2(.0001,0));
                    float2 normal=float2(-axis.y,axis.x);
                    float size=clamp(extent*.009,.15,.44)*(.7+.4*seed);
                    view.xy+=axis*q.y*size+normal*q.x*max(.012,size*.075);
                    o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                    float threshold=rand(k*5.7)*.85;
                    float fade=smoothstep(threshold,threshold+.15,_Rain);
                    float edge=smoothstep(0,.08,phase)*(1-smoothstep(.92,1,phase));
                    edge*=smoothstep(0,.05,min(lateral.x,lateral.y))*(1-smoothstep(.95,1,max(lateral.x,lateral.y)));
                    o.tint=half4(.62,.78,.88,.33*_Rain*fade*edge*smoothstep(1.5,5,-view.z));
                    return o;
                }
                float4 anchor=_Spawn[k*3], s=_Spawn[k*3+1];
                float age=_Clock-anchor.w;
                float life=lerp(.72,1.68,s.y)*(.68+.5*seed)*(1-.38*s.z);
                if(s.x==0 || age<0 || age>life){o.pos=float4(2,2,2,1);return o;}
                float t=age/life;
                float angle=rand(k+789)*6.283;
                float2 radial=float2(cos(angle),sin(angle));
                float hard=max(s.z,s.w*.6);
                float grit=step(.68,seed)*s.y;
                float speed=s.x*(.3+seed)*(1+s.y*3);
                float3 p=anchor.xyz;
                p.xz+=radial*speed*(1-exp(-age*2))*.73;
                p.y+=lerp(s.x*t*(1.3+seed),s.x*(.7+2*s.y)*4*t*(1-t),max(grit,hard));
                p.x-=age*.38;
                float2 cell=(p.xz-_Field.xy)*_Field.zw;
                float mask=SAMPLE_TEXTURE2D_LOD(_Vision,sampler_Vision,cell,0).a*_Masked;
                float size=lerp(.45+1.26*t,.095,max(grit,hard))*s.x;
                float3 view=TransformWorldToView(p);
                view.xy+=q*size*float2(1,lerp(.7,1.7,hard));
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.tint=half4(_Spawn[k*3+2].rgb*(.73+seed*.4),
                    (1-step(.12,mask))*(1-t)*(1-t)*lerp(.31,.88,max(grit,hard)));
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                half fade=saturate(1-dot(i.uv,i.uv));
                return half4(i.tint.rgb,i.tint.a*fade*fade);
            }
            ENDHLSL
        }
    }
}
