Shader "Strategy/TacticalMarker"
{
    Properties
    {
        _BaseColor ("Marker Color", Color) = (1,1,1,1)
        _Dashed ("Dashed", Float) = 0
        _DashLength ("Dash Length", Float) = 0.85
        _DashGap ("Dash Gap", Float) = 0.45
        _ScrollSpeed ("Scroll Speed", Float) = 1.8
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Dashed, _DashLength, _DashGap, _ScrollSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 result = _BaseColor * input.color;
                float across = abs(input.uv.y * 2.0 - 1.0);
                result.a *= 1.0 - smoothstep(0.68, 1.0, across);
                float period = max(0.01, _DashLength + _DashGap);
                float phase = frac((input.uv.x - _Time.y * _ScrollSpeed) / period);
                float along = 1.0 - smoothstep(_DashLength / period - 0.025, _DashLength / period + 0.025, phase);
                result.a *= lerp(1.0, along, saturate(_Dashed));
                return result;
            }
            ENDHLSL
        }
    }
}
