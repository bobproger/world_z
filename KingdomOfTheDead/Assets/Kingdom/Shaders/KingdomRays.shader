// Лучи солнца сквозь кроны: несколько прозрачных слоёв перед камерой читают карту теней, поэтому лучи повторяют настоящие просветы в листве.
// Рисуются только на высоком и максимальном качестве и только когда смотришь в сторону солнца.
Shader "Kingdom/Rays"
{
    Properties { _Color ("Свет", Color) = (1,0.9,0.7,1) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+15" "IgnoreProjector"="True" }
        Pass
        {
            Name "Rays"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;     // цвет, сила
                float4 _Reach;    // ближний слой, дальний слой, число слоёв, время
            CBUFFER_END
            TEXTURE2D(_KotdClouds); SAMPLER(sampler_KotdClouds);
            struct Attributes { float3 at : POSITION; };   // угол экрана xy, номер слоя 0…1
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; half2 fade : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                // Слои гуще вблизи: там виден рисунок луча.
                float far = _Reach.x * pow(max(_Reach.y / _Reach.x, 1.0), v.at.z);
                float3 view = float3(v.at.xy * 1.02 / float2(UNITY_MATRIX_P._m00, abs(UNITY_MATRIX_P._m11)), -1.0) * far;
                o.world = mul(UNITY_MATRIX_I_V, float4(view, 1.0)).xyz;
                o.positionCS = mul(UNITY_MATRIX_P, float4(view, 1.0));
                o.fade = half2(far * (pow(max(_Reach.y / _Reach.x, 1.0), 1.0 / _Reach.z) - 1.0), saturate((_Reach.y - far) / (_Reach.y * 0.35)) * 0.6 + 0.4);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 ray = i.world - _WorldSpaceCameraPos;
                float range = length(ray);
                ray /= range;
                // Точка чтения тени гуляет внутри слоя: ступенек между слоями не видно.
                float dither = InterleavedGradientNoise(i.positionCS.xy, 0);
                float3 at = i.world + ray * (i.fade.x * dither);
                half lit = MainLightRealtimeShadow(TransformWorldToShadowCoord(at));
                half towards = saturate(dot(ray, _MainLightPosition.xyz));
                half phase = 0.10h + 0.90h * pow(towards, 6.0h);
                // Пыль и влага в воздухе лежат клубами и медленно плывут.
                half dust = SAMPLE_TEXTURE2D_LOD(_KotdClouds, sampler_KotdClouds, at.xz * 0.05 + at.y * 0.03 + _Reach.w * float2(0.004, 0.0023), 1).r;
                half power = _Color.a * lit * phase * (0.45h + 0.9h * dust) * i.fade.x * i.fade.y;
                return half4(_Color.rgb * power, 0.0h);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
