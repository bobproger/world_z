// Птицы, бабочки и светлячки: крошечные сетки без освещения. Взмах задаёт матрица, здесь только цвет, туман и мягкий огонёк.
Shader "Kingdom/Flutter"
{
    Properties { _Color ("Цвет", Color) = (1,1,1,1) _Glow ("Огонёк", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "IgnoreProjector"="True" }
        Pass
        {
            Name "Flutter"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Glow;
            CBUFFER_END
            struct Attributes { float3 at : POSITION; half4 tint : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half4 tint : COLOR; float3 uv : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.at);
                o.tint = v.tint;
                o.uv = float3(v.uv, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half2 d = i.uv.xy * 2.0h - 1.0h;
                half soft = saturate(1.0h - dot(d, d));
                half3 color = _Color.rgb * i.tint.rgb;
                half3 lit = MixFog(color, i.uv.z);
                // Огонёк складывается со светом сцены, остальное закрывает её.
                return _Glow > 0.5h ? half4(color * soft * soft * _Color.a, 0.0h) : half4(lit * _Color.a, _Color.a);
            }
            ENDHLSL
        }
    }
}
