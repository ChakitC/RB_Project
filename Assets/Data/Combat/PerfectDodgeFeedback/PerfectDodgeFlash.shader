Shader "RB/Perfect Dodge Flash"
{
    Properties
    {
        [HDR] _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        [Enum(Glow,0,Streak,1,Spark,2)] _Shape ("Shape", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+60" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _Shape;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color * _Tint;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float2 p = abs(input.uv * 2 - 1);
                float glow = exp2(-dot(p, p) * 12) * saturate(1 - max(p.x, p.y));
                float horizontal = exp2(-p.y * 80) * pow(saturate(1 - p.x), 0.65);
                float vertical = exp2(-p.x * 100) * pow(saturate(1 - p.y), 1.5);
                float shape = _Shape < 0.5 ? glow : (_Shape < 1.5 ? horizontal + glow * 0.025 : (horizontal + vertical) * 0.6 + glow * 0.55);
                return half4(input.color.rgb * _Intensity, saturate(shape) * input.color.a);
            }
            ENDHLSL
        }
    }
}
