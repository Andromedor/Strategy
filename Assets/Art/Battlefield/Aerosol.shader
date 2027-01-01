Shader "Strategy/Aerosol"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+1" "RenderType"="Transparent" }
        Pass
        {
            ZTest LEqual ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            StructuredBuffer<float4> _Spawn;
            TEXTURE2D(_Vision); SAMPLER(sampler_Vision);
            float4 _Field, _RainGrid, _RainLayer;
            float _Masked,_Clock,_Rain,_RainDensity,_UseSoftDepth;
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 screen:TEXCOORD1; float eye:TEXCOORD2; half4 tint:COLOR0; };
            float rand(float v){return frac(sin(v*53.59+7.72)*7437.37);}
            V Vert(float3 card:POSITION)
            {
                V o=(V)0;
                float2 q=card.xy;
                uint k=(uint)card.z;
                if(unity_OrthoParams.w>.5){o.pos=float4(2,2,2,1);return o;}
                o.uv=q;
                float seed=rand(k+1);
                if(k>=768)
                {
                    // Координати та рух крапель залежать лише від комірок карти і часу.
                    uint drop=(k-768)/2, strip=(k-768)%2;
                    if(_Rain<=0 || rand(drop*4.7+95)>_RainDensity){o.pos=float4(2,2,2,1);return o;}
                    uint columns=max(1u,(uint)_RainGrid.w);
                    float2 cell=float2(drop%columns,drop/columns);
                    float height=max(1,_RainLayer.y);
                    seed=rand(drop+321);
                    float3 velocity=float3(1.45,-12,.8)*(.74+.52*seed);
                    float age=rand(drop*8.1+1)+_Clock*(-velocity.y)/height;
                    float phase=frac(age), cycle=floor(age);
                    float eventSeed=drop+cycle*16091;
                    float2 jitter=float2(rand(eventSeed*2.93+3),rand(eventSeed*7.47+17));
                    float2 spawn=_RainGrid.xy+(cell+jitter)*_RainGrid.z;
                    float elapsed=phase*height/(-velocity.y);
                    float3 p=float3(spawn.x+velocity.x*elapsed,_RainLayer.x+height*(1-phase),spawn.y+velocity.z*elapsed);

                    // Просторовий перехрест стрічок з фіксованим напрямком падіння; жодного billboard.
                    float3 axis=normalize(velocity);
                    float3 sideA=normalize(cross(axis,float3(0,0,1)));
                    float3 side=strip==0?sideA:normalize(cross(axis,sideA));
                    float halfLength=lerp(.21,.39,seed), halfWidth=lerp(.013,.022,seed);
                    // World-anchored streaks retain subpixel coverage at far zoom without adding rain cards.
                    float pixelWorld = 2*max(.01,-TransformWorldToView(p).z)/(max(1,_ScreenParams.y)*abs(UNITY_MATRIX_P._m11));
                    halfWidth=max(halfWidth,pixelWorld*.38);
                    o.pos=TransformWorldToHClip(p+axis*q.y*halfLength+side*q.x*halfWidth);
                    float threshold=rand(drop*5.7+41)*.85;
                    float fade=smoothstep(threshold,threshold+.15,_Rain);
                    float lifeFade=smoothstep(0,.08,phase)*(1-smoothstep(.92,1,phase));
                    // Лише згасання надто близьких крапель для читабельності при низькому зумі.
                    float nearFade=smoothstep(2.5,7,distance(_WorldSpaceCameraPos,p));
                    o.tint=half4(.63,.78,.88,.29*_Rain*fade*lifeFade*nearFade);
                    return o;
                }
                float4 anchor=_Spawn[k*3], s=_Spawn[k*3+1];
                float age=_Clock-anchor.w;
                bool smoke=s.y>1.5;
                float life=smoke?lerp(1.7,2.65,seed):lerp(.72,1.68,s.y)*(.68+.5*seed)*(1-.38*s.z);
                if(s.x==0 || age<0 || age>life){o.pos=float4(2,2,2,1);return o;}
                float t=age/life;
                float angle=rand(k+789)*6.283;
                float2 radial=float2(cos(angle),sin(angle));
                float hard=max(s.z,s.w*.6);
                float grit=step(.68,seed)*s.y;
                float speed=s.x*(.3+seed)*(1+s.y*3);
                float3 p=anchor.xyz;
                if(smoke)
                {
                    p.xz+=radial*s.x*(.15+.65*t)+float2(-.25,.08)*age;
                    p.y+=s.x*(1.4+seed)*age;
                }
                else
                {
                    p.xz+=radial*speed*(1-exp(-age*2))*.73;
                    p.y+=lerp(s.x*t*(1.3+seed),s.x*(.7+2*s.y)*4*t*(1-t),max(grit,hard));
                    p.x-=age*.38;
                }
                float2 cell=(p.xz-_Field.xy)*_Field.zw;
                float mask=SAMPLE_TEXTURE2D_LOD(_Vision,sampler_Vision,cell,0).a*_Masked;
                float size=smoke?s.x*(.42+1.7*t):lerp(.45+1.26*t,.095,max(grit,hard))*s.x;
                float3 view=TransformWorldToView(p);
                // Keep dust/smoke cards legible without increasing their count.
                float pixelWorld=2*max(.01,-view.z)/(max(1,_ScreenParams.y)*abs(UNITY_MATRIX_P._m11));
                size=max(size,pixelWorld*.85);
                view.xy+=q*size*float2(1,smoke?1.1:lerp(.7,1.7,hard));
                o.pos=mul(UNITY_MATRIX_P,float4(view,1));
                o.screen=ComputeScreenPos(o.pos);
                o.eye=max(0,-view.z);
                float alpha=smoke?_Spawn[k*3+2].a*(1-t)*(1-t)*smoothstep(0,.12,t):
                    (1-t)*(1-t)*lerp(.31,.88,max(grit,hard));
                o.tint=half4(_Spawn[k*3+2].rgb*(.73+seed*.4),(1-step(.12,mask))*alpha);
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                half fade=saturate(1-dot(i.uv,i.uv));
                if(_UseSoftDepth>.5 && i.eye>0 && i.screen.w>0)
                {
                    float depth=LinearEyeDepth(SampleSceneDepth(i.screen.xy/i.screen.w),_ZBufferParams);
                    fade*=saturate((depth-i.eye)*2.5);
                }
                return half4(i.tint.rgb,i.tint.a*fade*fade);
            }
            ENDHLSL
        }
    }
}
