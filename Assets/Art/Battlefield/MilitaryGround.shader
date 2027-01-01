Shader "Strategy/Military Ground"
{
    Properties
    {
        [MainTexture] _BaseMap("Map Soil / Crater Stamps", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _SurfaceDetail("Grass / Soil / Rock Height", 2D) = "gray" {}
        _SurfaceNormal("Detail Normal (RG)", 2D) = "gray" {}
        _SurfaceMask("Ambient / Smoothness Mask", 2D) = "white" {}
        _GroundColorAtlas("Photographic surface colors", 2D) = "gray" {}
        _PhotoDetail("Photographic color strength", Range(0,1)) = 0
        _MacroNoise("Macro Variation", 2D) = "gray" {}
        _DetailScale("Detail Repeats per Metre", Float) = 1.25
        _DetailAmount("Surface Detail", Range(0,1)) = .48
        _MacroAmount("Macro Change", Range(0,1)) = .19
        _NormalStrength("Normal Strength", Range(0,1)) = .42
        _Smoothness("Smoothness", Range(0,1)) = .12
        _RockSlope("Rock Slope Start (degrees)", Range(0,60)) = 30
        _WetHeight("Lowland Height", Float) = .05
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("Z Write", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
        [HideInInspector] _Cutoff("Alpha Cutoff", Float) = .5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForwardOnly" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DBuffer.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SurfaceDetail); SAMPLER(sampler_SurfaceDetail);
            TEXTURE2D(_SurfaceNormal); SAMPLER(sampler_SurfaceNormal);
            TEXTURE2D(_SurfaceMask); SAMPLER(sampler_SurfaceMask);
            TEXTURE2D(_MacroNoise); SAMPLER(sampler_MacroNoise);
            TEXTURE2D(_GroundColorAtlas); SAMPLER(sampler_GroundColorAtlas);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _DetailScale;
            half _DetailAmount, _MacroAmount, _NormalStrength, _Smoothness, _RockSlope, _WetHeight, _PhotoDetail;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 vertexLighting : TEXCOORD3;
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
                o.normalWS=TransformObjectToWorldNormal(a.normalOS);
                o.uv=TRANSFORM_TEX(a.uv,_BaseMap);
                o.vertexLighting=VertexLighting(o.positionWS,o.normalWS);
                return o;
            }
            float2 Hash2(float2 p)
            {
                float3 q=frac(float3(p.xyx)*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xx+q.yz)*q.zy);
            }
            struct DetailSample { half4 height; half2 normal; half2 mask; };
            DetailSample SampleAt(float2 uv,float2 ddxUv,float2 ddyUv,float2 cell)
            {
                // Обертаємо також градієнти, щоб стики трикутників не проявлялися на нижчих mip-рівнях.
                float2 random=Hash2(cell);
                float angle=random.x*6.2831853;
                float s,c; sincos(angle,s,c);
                float2x2 rot=float2x2(c,-s,s,c);
                float2 st=mul(rot,uv)+random*31.7;
                float2 dx=mul(rot,ddxUv),dy=mul(rot,ddyUv);
                DetailSample a;
                a.height=SAMPLE_TEXTURE2D_GRAD(_SurfaceDetail,sampler_SurfaceDetail,st,dx,dy);
                half2 n=SAMPLE_TEXTURE2D_GRAD(_SurfaceNormal,sampler_SurfaceNormal,st,dx,dy).rg*2-1;
                a.normal=mul(transpose(rot),n);
                a.mask=SAMPLE_TEXTURE2D_GRAD(_SurfaceMask,sampler_SurfaceMask,st,dx,dy).rg;
                return a;
            }
            DetailSample Stochastic(float2 uv)
            {
                float2 dx=ddx(uv),dy=ddy(uv);
                #if defined(SHADER_API_MOBILE)
                    // Для мобільних пристроїв другу частоту додаємо лише до висоти.
                    DetailSample a=SampleAt(uv,dx,dy,float2(19,7));
                    half4 b=SAMPLE_TEXTURE2D_GRAD(_SurfaceDetail,sampler_SurfaceDetail,uv*.63+17,dx*.63,dy*.63);
                    a.height=lerp(a.height,b,.34h);
                    return a;
                #else
                    float2 tri=mul(float2x2(1,-.5773503,0,1.1547005),uv);
                    float2 cell=floor(tri),f=frac(tri);
                    float2 p0,p1,p2;
                    float3 w;
                    if (f.x+f.y<=1)
                    {
                        p0=cell;p1=cell+float2(1,0);p2=cell+float2(0,1);
                        w=float3(1-f.x-f.y,f.x,f.y);
                    }
                    else
                    {
                        p0=cell+1;p1=cell+float2(0,1);p2=cell+float2(1,0);
                        w=float3(f.x+f.y-1,1-f.x,1-f.y);
                    }
                    w=w*w;w/=max(dot(w,float3(1,1,1)),.0001);
                    DetailSample a=SampleAt(uv,dx,dy,p0),b=SampleAt(uv,dx,dy,p1),c=SampleAt(uv,dx,dy,p2);
                    DetailSample result;
                    result.height=a.height*w.x+b.height*w.y+c.height*w.z;
                    result.normal=a.normal*w.x+b.normal*w.y+c.normal*w.z;
                    result.mask=a.mask*w.x+b.mask*w.y+c.mask*w.z;
                    return result;
                #endif
            }
            half3 PhotoRatio(float2 tileUV, float2 dx, float2 dy, float2 tile, half3 meanColor)
            {
                half3 photo=SAMPLE_TEXTURE2D_GRAD(_GroundColorAtlas,sampler_GroundColorAtlas,tile*.5+tileUV,dx,dy).rgb;
                half3 ratio=clamp(photo/max(meanColor,half3(.01h,.01h,.01h)),.48h,1.74h);
                // Зберігаємо природний контраст фото, але не підсилюємо неприродні фіолетові плями
                // від нормалізації слабшого синього каналу трави.
                half luminance=dot(ratio,half3(.2126h,.7152h,.0722h));
                return lerp(luminance.xxx,ratio,.42h);
            }
            half4 Frag(Varyings i
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            ) : SV_Target0
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #ifdef _WRITE_RENDERING_LAYERS
                    // У Forward маску для екранних декалей записує прохід непрозорих поверхонь.
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
                half3 n=normalize(i.normalWS);
                half3 map=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_BaseColor.rgb;
                half2 macro=SAMPLE_TEXTURE2D(_MacroNoise,sampler_MacroNoise,i.positionWS.xz*.013).rg;
                DetailSample d=Stochastic(i.positionWS.xz*_DetailScale);
                half slope=1-saturate(n.y);
                half rock=smoothstep(1-cos(radians(_RockSlope)),1-cos(radians(_RockSlope+13)),slope);
                half wet=1-smoothstep(_WetHeight-.8,_WetHeight+.38,i.positionWS.y+(macro.g-.5)*.65);
                half mud=saturate(wet*.77+smoothstep(.38,.7,macro.r)*.59);
                half3 weights=half3((1-rock)*(1-mud),(1-rock)*mud,rock);
                half3 competition=weights + (d.height.rgb-.5h)*.20h;
                half top=max(competition.x,max(competition.y,competition.z));
                weights *= saturate((competition-top+.48h)/.48h)+.01h;
                weights /= max(dot(weights,half3(1,1,1)),.001h);
                half grain=dot(d.height.rgb,weights);
                half3 climate=weights.x*half3(1.035,1.025,.92)
                              +weights.y*half3(.84,.79,.69)
                              +weights.z*half3(.89,.92,.97);
                // Зберігаємо відбитки динамічних воронок у базовій текстурі.
                half3 color=map*lerp(1,climate,_DetailAmount);
                color*=1+(grain-.5h)*_DetailAmount*.68h;
                // Фото реальної трави, землі й мінеральної поверхні зберігають їхній малюнок,
                // але лише модулюють карту базового кольору, тож воронки і відмінності карт залишаються.
                float2 repeatUV=i.positionWS.xz*.25+macro*.18;
                const float padding=8.0/4096.0;
                const float span=.5-2*padding;
                float2 photoDX=ddx(repeatUV)*span,photoDY=ddy(repeatUV)*span;
                float2 photoUV=padding+frac(repeatUV)*span;
                // З mip 5 фільтр ширший за облямівку. Залишаємо його в межах тайла
                // й згладжуємо перехід на стику, зберігаючи похідні до повторення UV.
                float footprint=sqrt(max(dot(photoDX,photoDX),dot(photoDY,photoDY)));
                float2 edgeDistance=min(photoUV,.5-photoUV);
                half photoBlend=_PhotoDetail*saturate(min(edgeDistance.x,edgeDistance.y)/max(footprint,padding));
                float inset=min(.25,footprint);
                photoUV=clamp(photoUV,inset,.5-inset);
                #if defined(SHADER_API_MOBILE)
                    half dominant=max(weights.x,max(weights.y,weights.z));
                    float2 tile=float2(0,0);
                    half3 meanColor=half3(.338h,.316h,.118h);
                    if(weights.x<dominant)
                    {
                        bool soil=weights.y>=dominant;
                        tile=soil?float2(1,0):float2(0,1);
                        meanColor=soil?half3(.263h,.229h,.200h):half3(.083h,.075h,.057h);
                    }
                    half3 photoRatio=PhotoRatio(photoUV,photoDX,photoDY,tile,meanColor);
                    color*=lerp(1,photoRatio,photoBlend*.6h*smoothstep(.5h,.8h,dominant));
                #else
                    half3 grassPhoto=PhotoRatio(photoUV,photoDX,photoDY,float2(0,0),half3(.338h,.316h,.118h));
                    half3 soilPhoto=PhotoRatio(photoUV,photoDX,photoDY,float2(1,0),half3(.263h,.229h,.200h));
                    half3 rockPhoto=PhotoRatio(photoUV,photoDX,photoDY,float2(0,1),half3(.083h,.075h,.057h));
                    color*=lerp(1,grassPhoto*weights.x+soilPhoto*weights.y+rockPhoto*weights.z,photoBlend);
                #endif
                color*=1+(macro.r-.5h)*_MacroAmount;
                // Проєктуємо відхилення нормалі зі світових координат на дотичну площину схилу.
                half3 perturb=half3(d.normal.x,0,d.normal.y);
                n=normalize(n+(perturb-n*dot(n,perturb))*_NormalStrength);

                InputData data=(InputData)0;
                data.positionWS=i.positionWS;
                data.positionCS=i.positionCS;
                data.normalWS=n;
                data.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    data.shadowCoord=TransformWorldToShadowCoord(i.positionWS,false);
                #endif
                data.vertexLighting=i.vertexLighting;
                data.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                data.bakedGI=EvaluateAmbientProbe(n);
                data.shadowMask=half4(1,1,1,1);
                data.preExposureMultiplier=GetPreExposureMultiplier();

                SurfaceData surface=(SurfaceData)0;
                surface.albedo=color;
                surface.normalTS=half3(0,0,1);
                surface.occlusion=lerp(.85h,1.h,d.mask.x);
                surface.smoothness=saturate(_Smoothness*(.75h+.5h*d.mask.y)+wet*.095h);
                surface.alpha=1;
                #if defined(_DBUFFER)
                    ApplyDecalToSurfaceData(i.positionCS,surface,data,false);
                #endif
                URP_LIGHT_ACCUM4 lit=UniversalFragmentPBR(data,surface,false,true,false,false,true,false,true);
                lit.rgb=ClampExposed(data.preExposureMultiplier*BlendDistanceFog(lit.rgb,i.positionCS));
                return half4(lit.rgb,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    Fallback "Universal Render Pipeline/Lit"
}
