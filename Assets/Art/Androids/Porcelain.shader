Shader "Strategy/Porcelain"
{
    Properties
    {
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        _Livery ("Team", Color) = (.1,.9,.5,1)
        _Damage ("Damage", Range(0,1)) = 0
        _Coating ("Paint albedo", 2D) = "white" {}
        _Relief ("Paint normal RGB", 2D) = "bump" {}
        _Finish ("Metal AO wear smoothness", 2D) = "white" {}
        _Blood ("Blood", Range(0,1)) = 0
        [HideInInspector] _ClothMotion ("Cloth motion", Vector) = (0,0,0,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_Coating); SAMPLER(sampler_Coating);
        TEXTURE2D(_Relief);
        TEXTURE2D(_Finish);
        float _FieldRain;
        // Одна сітка може належати різним командам і мати різні пошкодження в одному виклику малювання.
        UNITY_INSTANCING_BUFFER_START(UnityPerMaterial)
            UNITY_DEFINE_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Livery)
            UNITY_DEFINE_INSTANCED_PROP(float, _Damage)
            UNITY_DEFINE_INSTANCED_PROP(float, _Blood)
            UNITY_DEFINE_INSTANCED_PROP(float4, _ClothMotion)
        UNITY_INSTANCING_BUFFER_END(UnityPerMaterial)
        struct Vertex
        {
            UNITY_VERTEX_INPUT_INSTANCE_ID
            float3 pos : POSITION;
            float3 normal : NORMAL;
            half4 paint : COLOR;
            float4 dent : TEXCOORD0;
            float4 occlusion : TEXCOORD1;
            float4 edges : TEXCOORD2;
            float4 fabric : TEXCOORD3;
        };
        struct Surface
        {
            UNITY_VERTEX_INPUT_INSTANCE_ID
            float4 clip : SV_POSITION;
            float3 world : TEXCOORD0;
            half3 normal : TEXCOORD1;
            half4 paint : COLOR;
            float4 local : TEXCOORD2;
            half fog : TEXCOORD3;
            half shade : TEXCOORD4;
            float4 edge : TEXCOORD5;
            half2 info : TEXCOORD6;
        };
        float3 Bent(inout Vertex v)
        {
            float damage = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Damage);
            float3 p = v.pos;
            if (v.occlusion.y < -1)
            {
                // Вісь у локальних координатах панелі. На уламках лопаті зупиняються.
                if (damage < 1)
                {
                    float s, c;
                    sincos(_Time.y * (-1 - v.occlusion.y), s, c);
                    float2x2 spin = float2x2(c, s, -s, c);
                    float2 pivot = v.occlusion.zw;
                    p.xz = pivot + mul(spin, p.xz - pivot);
                    v.normal.xz = mul(spin, v.normal.xz);
                }
                v.occlusion.y = 0;
            }
            p += v.dent.xyz * damage;
            // Вага за довжиною тканини: точка кріплення нерухома, поділ рухається.
            if (v.fabric.x > 0)
            {
                float4 motion=UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _ClothMotion);
                float wave=sin(motion.z + p.x*15 + p.y*9);
                float2 shift=(motion.xy + float2(.011*wave,.015*sin(motion.z*.87 + p.z*11+p.x*5))*motion.w)*v.fabric.y;
                float weight=v.fabric.x;
                p.xz += weight*weight*shift;
                v.normal.y += 2*weight*v.fabric.z*dot(v.normal.xz,shift);
                v.normal=normalize(v.normal);
            }
            if(v.occlusion.y > 0)
                p.z += v.occlusion.y * (.23*sin(p.x*3.1-_Time.y*3.8+p.y*.4)+.09*sin(6*p.x-_Time.y*5));
            return p;
        }
        Surface Vert(Vertex v)
        {
            Surface o;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            o.world = TransformObjectToWorld(Bent(v));
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.paint = v.paint;
            o.local = float4(v.pos, v.dent.w);
            o.fog = ComputeFogFactor(o.clip.z);
            o.shade = v.occlusion.x;
            o.edge = v.edges;
            o.info = half2(v.occlusion.y,v.fabric.x);
            return o;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES

            float Hash(float2 p)
            {
                float3 p3 = frac(p.xyx * .1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x+p3.y)*p3.z);
            }
            float Noise(float2 uv)
            {
                float2 f=frac(uv), a=floor(uv);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(a),Hash(a+float2(1,0)),f.x),
                            lerp(Hash(a+float2(0,1)),Hash(a+1),f.x),f.y);
            }

            float Sigil(float2 p)
            {
                p.x = abs(p.x);
                float eclipse = abs(length(p)-.42)-.032;
                float spear = max(p.x+.14*abs(p.y),abs(p.y)*.14)-.119;
                float wing = 2;
                for(int k=0;k<3;k++)
                {
                    float a=p.x-.45+k*.032;
                    float b=p.y-.46*p.x+.05+k*.19;
                    wing=min(wing,max(abs(a)-.42+k*.042,abs(b)-.052+.046*a));
                }
                float ink=min(min(eclipse,spear),wing);
                return (1-smoothstep(-.006,.006,ink))*step(.064,length(p));
            }

            half4 Frag(Surface i
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            ) : SV_Target0
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
                float damage = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Damage);
                float blood = UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Blood);
                half3 n = normalize(i.normal);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world, false), i.world, half4(1,1,1,1), true, false);
                half3 l = sun.direction;
                half d = dot(n,l);
                half band = .4h + .25h*smoothstep(-.33h,.05h,d) + .35h*smoothstep(.08h,.84h,d);
                half3 light = (.84h + .16h*n.y) * band * lerp(.58h, 1.h, sun.shadowAttenuation)
                    * lerp(half3(.78h,.84h,1.h), half3(1.06h,1.02h,.98h), saturate(d+.32h));
                // Альфа кодує тип покриття, тому модуль потребує лише одного матеріалу.
                half code = i.paint.a;
                half team = 1.h-step(.15h,code);
                half lamp = (1.h-team)*(1.h-step(.5h,code));
                half metal = step(.5h,code)*(1.h-step(.82h,code));
                half3 base = i.paint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    base = SRGBToLinear(base);
                #endif
                base = lerp(base,UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _Livery).rgb,team);
                half rim = pow(1.h-saturate(dot(n,view)), 3.h);
                half spec = smoothstep(.87h,.94h,dot(n,SafeNormalize(view+l)));
                half3 col = base * light;
                col *= max(.23h,1.h-1.16h*i.shade);
                col += (.009h+.061h*metal)*spec + (.019h+.09h*metal)*rim*half3(.82h,.9h,1.h);
                col += (base*4.5h+.18h)*lamp*(1+.6h*_FieldRain);
                if(i.info.x < 0 && metal > .5h)
                {
                    // Сатинована броня замість дзеркального пластикового блиску.
                    float2 pat=i.local.xy+i.local.z*float2(.7,.37);
                    half grain=(Noise(pat*93)-.5h)*(1-saturate(length(fwidth(pat*93))));
                    half edgeWear=smoothstep(.72h,.96h,Noise(pat*11));
                    col=base*light*(.86h-.44h*i.shade + .08h*grain);
                    col+=base*(.12h*spec+.065h*rim + .07h*edgeWear);
                }
                // Окремий матовий відгук тканини і м'якої шкіри. Шум згасає за розміром пікселя.
                if(i.info.x < 0 && ((code > .94h && code < .975h) || (i.info.y > .001h && team > .5h)))
                {
                    float2 weave=(i.local.xy+i.local.z*float2(.8,.53))*140;
                    float fade=1-saturate(max(fwidth(weave.x),fwidth(weave.y))*.7);
                    float fiber=(sin(weave.x*6.283)*sin(weave.y*6.283))*.04*fade;
                    half soft=.55h+.45h*saturate(.8h*d+.32h);
                    col=base*lerp(soft,band,.65h)*(.90h-.29h*i.shade)*(1+fiber);
                    col*=lerp(.58h,1.h,sun.shadowAttenuation);
                    col+=base*(.012h*rim);
                }
                else if(i.info.x < 0 && code > .85h && code < .89h)
                {
                    half softSpec=smoothstep(.91h,.995h,dot(n,SafeNormalize(view+l)));
                    col=base*light*(.86h+.14h*(1-i.shade)) + base*(.09h*softSpec+.036h*rim);
                }
                else if(i.info.x < 0 && code > .975h && code < .995h)
                {
                    half soft=.62h+.38h*saturate(.75h*d+.3h);
                    col=base*lerp(soft,band,.60h)*lerp(.62h,1.h,sun.shadowAttenuation)*(1-.46h*i.shade);
                    col+=base*.018h*spec;
                }
                if (code > .89h && code < .93h && i.info.x < 0)
                {
                    // Поздовжні волокна зникають до того, як стануть тоншими за піксель.
                    float strand = i.edge.x * 8 + i.edge.z * 31 + .35*sin(i.edge.y*9+i.edge.z);
                    float grain = (Noise(float2(strand,i.edge.y*2))-.5)*(1-saturate(fwidth(strand)*.5));
                    half root = smoothstep(.02,.54,i.edge.y);
                    half silk = 1-smoothstep(.0,.29,abs(i.edge.y-.56+.18*dot(n,view)+.05*grain));
                    half wrap = .61h+.39h*saturate(.74h*d+.41h);
                    col = base * wrap * (.7h+.3h*root+.36h*grain) * (.94h-.52h*i.shade);
                    col *= lerp(.66h,1.h,sun.shadowAttenuation)*lerp(half3(.75,.8,.91),half3(1,.98,.95),wrap);
                    col += base * (.14h*silk+.13h*rim) * root;
                }
                if(i.info.x>0 && i.local.x>.039 && i.local.y>2.13)
                {
                    float2 p=i.local.xy-float2(1.78,3.44);
                    p.y+=.25*i.info.x*i.info.x;
                    float seam=abs(p.y);
                    col*=.64+.26*sin(i.local.x*3.1-_Time.y*3.8+i.local.y*.4);
                    col=lerp(col,half3(.012,.014,.016),step(.79,seam));
                    col=lerp(col,half3(.61,.55,.41),max(Sigil(p),1-step(.018,abs(seam-.9))));
                }
                if (i.info.x == 0 && lamp < .1)
                {
                    float2 uv = i.local.xz + i.local.y*float2(.47,.83);
                    half4 finish=SAMPLE_TEXTURE2D(_Finish,sampler_Coating,uv*.43);
                    half3 coat=base*SAMPLE_TEXTURE2D(_Coating,sampler_Coating,uv*.43).rgb;
                    half2 slope=SAMPLE_TEXTURE2D(_Relief,sampler_Coating,uv*.43).rg*2-1;
                    half3 tangent=normalize(cross(abs(n.y)>.94h?half3(0,0,1):half3(0,1,0),n));
                    half3 relief=normalize(n+tangent*slope.x+cross(n,tangent)*slope.y);
                    half smoothness=saturate(finish.a+.23h*_FieldRain);
                    half metallic=finish.r*(.16h+.69h*metal);
                    BRDFData brdf=InitializeBRDFData(coat,metallic,half3(.04,.04,.04),smoothness,1.h,false,false);
                    half3 diffuse=SampleSH(relief)*brdf.diffuse*finish.g;
                    half3 direct=LightingPhysicallyBased(brdf,sun,relief,view,true,false);
                    col=lerp(col,(diffuse+direct+coat*.17h)*(1-.48h*i.shade),.65h);
                    col+=finish.b*metal*.08h;
                    float oxide = Noise(uv*3.3)*.62 + Noise(uv*15)*.38;
                    float chips = Noise(uv*52);
                    float2 border = min(i.edge.xy, i.edge.zw-i.edge.xy);
                    float edge = 1-smoothstep(.001,.026,min(border.x,border.y));
                    float exposed = smoothstep(.91,1.25,chips*.55+oxide*.4+edge*.56);
                    float scratch = smoothstep(.89,.98,Noise(float2(uv.x+uv.y*.36,uv.y)*float2(131,5)));
                    float grit = Hash(floor(uv*162));
                    col *= .63 + .49*oxide + .15*grit;
                    col = lerp(col,half3(.13,.083,.048)*band,saturate((.46-oxide)*1.6+i.shade*.49));
                    col = lerp(col,half3(.34,.32,.285)*band,(.56*exposed+.24*scratch)*(.4+.6*grit));
                }
                if (blood > .001)
                {
                    float2 cloth = i.local.xy + i.local.z * float2(.51,.27);
                    float stain = Noise(cloth*16)*.6 + Noise(cloth*73)*.4 + .135*blood;
                    col = lerp(col,half3(.118,.002,.004)*band,smoothstep(.765,.87,stain)*saturate(3*blood));
                }
                if (damage > .001)
                {
                    float3 p = i.local.xyz;
                    float scar = i.local.w + .064*sin(p.z*11+p.y*9+sin(p.x*9)) + .033*sin(p.x*31+p.y*16);
                    float burn = smoothstep(.29,.59,scar*damage);
                    col = lerp(col,half3(.014,.009,.012),burn);
                    col += half3(1.6,.25,.025) * (1-smoothstep(.0,.023,abs(scar*damage-.64)));
                }
                return half4(MixFog(col*UNITY_ACCESS_INSTANCED_PROP(UnityPerMaterial, _BaseColor).rgb,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma multi_compile_instancing
            #pragma fragment Depth
            float3 _LightDirection;
            float4 Cast(Vertex v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = TransformObjectToWorld(Bent(v));
                float3 p = ApplyShadowBias(world,TransformObjectToWorldNormal(v.normal),_LightDirection);
                return TransformWorldToHClip(p);
            }
            half4 Depth() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half4 Depth() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
