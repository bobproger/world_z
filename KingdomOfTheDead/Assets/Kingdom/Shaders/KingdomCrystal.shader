// Кристалл сердца: огонь внутри камня. Грани видны и днём, и ночью, прожилки сдвигаются вместе со взглядом, поэтому кажутся лежащими в глубине.
Shader "Kingdom/Crystal"
{
    Properties
    {
        _BaseColor ("Глубина", Color) = (0.34, 0.05, 0.02, 1)
        _EmissionColor ("Огонь", Color) = (1.15, 0.42, 0.09, 1)
        _Core ("Сердцевина", Color) = (1.5, 1.05, 0.52, 1)
        _Scale ("Прожилок на метр", Float) = 5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #pragma target 3.0
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _EmissionColor, _Core;
            float _Scale;
        CBUFFER_END
        struct Attributes { float3 at : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL

        Pass
        {
            Name "Crystal"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 inside : TEXCOORD0;   // точка в осях камня
                float3 lookIn : TEXCOORD1;   // взгляд в осях камня
                half3 normal : TEXCOORD2;
                float4 world : TEXCOORD3;    // место и туман
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 world = TransformObjectToWorld(v.at);
                o.positionCS = TransformWorldToHClip(world);
                o.inside = v.at;
                o.lookIn = TransformWorldToObjectDir(world - GetCameraPositionWS(), false);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.world = float4(world, ComputeFogFactor(o.positionCS.z));
                return o;
            }

            // Прожилки огня: тонкие светлые линии там, где волны сходятся к нулю.
            half Veins(float3 p)
            {
                p += 0.55 * sin(p.yzx * 1.7 + float3(0.0, _Time.y * 0.55, 1.3));
                float a = sin(p.x * 1.3 + p.y * 0.8) + sin(p.y * 1.1 - p.z * 1.4) + sin(p.z * 1.2 + p.x * 0.7);
                return (half)saturate(1.0 - abs(a) * 1.15);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal), look = normalize(GetCameraPositionWS() - i.world.xyz);
                float3 along = normalize(i.lookIn);
                half facing = saturate(dot(n, look));
                // Каждая грань ловит свет по-своему: без этого горящий камень слипается в плоский ромб.
                half facet = 0.5h + 0.5h * dot(n, normalize(half3(0.45h, 0.62h, -0.64h)));
                half shallow = Veins(i.inside * _Scale + along * 0.35), deep = Veins(i.inside * _Scale * 0.7 + along * 1.6 + 4.1);
                half beat = 0.9h + 0.1h * (half)sin(_Time.y * 2.1);
                half3 color = lerp(_BaseColor.rgb, _EmissionColor.rgb, saturate(facet * 0.75h + deep * 0.35h));
                color += _Core.rgb * (shallow * shallow * 0.55h + facing * facing * facing * 0.34h) * beat;
                half rim = 1.0h - facing;
                color += _EmissionColor.rgb * (rim * rim * rim * 0.5h);

                Light sun = GetMainLight();
                half3 half_ = normalize(sun.direction + look);
                color += sun.color * (pow(saturate(dot(n, half_)), 60.0h) * 0.8h);
                return half4(MixFog(color, i.world.w), 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            float3 _LightDirection;
            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float4 p = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.at), TransformObjectToWorldNormal(v.normal), _LightDirection));
                #if UNITY_REVERSED_Z
                p.z = min(p.z, p.w * UNITY_NEAR_CLIP_VALUE);
                #else
                p.z = max(p.z, p.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return p;
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            float4 Vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.at); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
