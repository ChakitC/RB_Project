Shader "RB/VFX/Shockwave Pressure"
{
    Properties
    {
        [HDR] _RimColor("Pearl Rim", Color) = (0.7, 0.9, 1.2, 1)
        _Opacity("Air Sheet Opacity", Range(0, 1)) = 0.65
        _RimIntensity("Rim Light", Range(0, 4)) = 0.75
        _Refraction("Refraction (requires Camera Opaque Texture)", Range(0, 1)) = 1
        _RefractionPixels("Refraction Pixels", Range(0, 40)) = 12
        _ChromaticPixels("Chromatic Edge Pixels", Range(0, 8)) = 1.8
        _Breakup("Edge Irregularity", Range(0, 1)) = 0.65
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            Name "PressureShell"
            Tags { "LightMode"="UniversalForward" }
            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RimColor;
                float _Opacity;
                float _RimIntensity;
                float _Refraction;
                float _RefractionPixels;
                float _ChromaticPixels;
                float _Breakup;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 radialView : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 radialWS = TransformObjectToWorldDir(float3(input.normalOS.xy, 0));
                output.radialView = mul((float3x3)UNITY_MATRIX_V, radialWS).xy;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float angle = input.uv.x * TWO_PI;
                float across = input.uv.y;
                float ripple = sin(angle * 7 + sin(angle * 3) * 0.9) * 0.021;
                ripple += sin(angle * 19 + across * 13) * 0.009;
                float front = across - (0.79 + ripple * _Breakup);
                float crest = exp2(-abs(front) * 85);
                float shoulder = exp2(-front * front * 130);
                float folds = pow(saturate(0.5 + 0.5 * sin(angle * 13 + across * 15 + sin(angle * 5))), 7);
                float veil = pow(saturate(sin(across * PI)), 1.5) * (0.19 + folds * 0.3);
                float angular = 0.64 + 0.36 * sin(angle * 5 + 1.2) * sin(angle * 5 + 1.2);
                float fade = saturate(input.color.a);
                float coverage = saturate((shoulder * 0.72 + veil) * _Opacity * fade * angular);

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 direction = input.radialView * rsqrt(max(dot(input.radialView, input.radialView), 0.0001));
                float bend = sin(front * 18) * shoulder + folds * veil * 0.7;
                float2 offset = direction * (_RefractionPixels / _ScreenParams.xy) * bend * fade;
                float2 fringe = direction * (_ChromaticPixels / _ScreenParams.xy) * shoulder * fade;
                half3 refracted = 0;
                if (_Refraction > 0.001)
                {
                    refracted.r = SampleSceneColor(saturate(uv + offset + fringe)).r;
                    refracted.g = SampleSceneColor(saturate(uv + offset)).g;
                    refracted.b = SampleSceneColor(saturate(uv + offset - fringe)).b;
                }
                coverage *= _Refraction;
                float prismatic = 0.5 + 0.5 * sin(angle * 2 + across * 8);
                half3 pearl = lerp(half3(0.55, 0.85, 1), half3(0.92, 0.65, 1), prismatic * 0.5);
                half3 glow = (crest * 0.29 + shoulder * 0.08 + veil * 0.24) * pearl;
                glow *= _RimColor.rgb * input.color.rgb * _RimIntensity * fade * angular;
                return half4(refracted * coverage + glow, coverage);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
