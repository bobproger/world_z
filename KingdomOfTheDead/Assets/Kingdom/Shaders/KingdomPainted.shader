// Ручная роспись под матовым светом со временем года: снег сверху, осенняя листва, сырость, ветер в кронах.
// Свет такой же, как у URP Simple Lit без бликов, поэтому рядом с ним разницы нет.
Shader "Kingdom/Painted"
{
    Properties
    {
        [MainTexture] _BaseMap ("Роспись", 2D) = "white" {}
        [MainColor] _BaseColor ("Оттенок", Color) = (1,1,1,1)
        _Fall ("Желтеет осенью", Range(0,1)) = 0
        _Leaf ("Листва дерева", Range(0,1)) = 0
        _SnowCap ("Снег сверху", Range(0,1)) = 1
        _SnowFrom ("Снег выше, м", Float) = 0
        _Sway ("Качает ветер, м", Float) = 0
        _Moss ("Мох сверху", Range(0,1)) = 0
        _RealmOcclusion ("Local ambient relief", Range(0,0.6)) = 0
        [NoScaleOffset] _Grain ("Фактура: дерево, камень, штукатурка", 2D) = "gray" {}
        _Rough ("Сила фактуры", Range(0,3)) = 0
        _Grime ("Грязь у земли", Range(0,1)) = 0
        _Cull ("Грани", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull [_Cull]
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Season.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Fall, _Leaf, _SnowCap, _Moss;
            float _SnowFrom, _Sway, _Cull, _RealmOcclusion;
            half _Rough, _Grime;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Grain); SAMPLER(sampler_Grain);

        struct Attributes { float4 positionOS : POSITION; half3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uvAux : TEXCOORD1; float2 uvGrain : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };

        float3 WorldAt(float3 os)
        {
            float3 ws = TransformObjectToWorld(os);
            return _Sway > 0.0 ? KotdSway(ws, os.y, _Sway) : ws;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                half4 normalWS : TEXCOORD2;      // w — своё число дерева
                half4 lightAndFog : TEXCOORD3;
                float4 heightAndOcc : TEXCOORD4; // высота, затенение, место на фактуре
                half4 grain : TEXCOORD5;         // дерево, камень, штукатурка, тон куска
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = WorldAt(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS.xyz = TransformObjectToWorldNormal(v.normalOS);
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                o.normalWS.w = KotdHash(floor(origin.xz * 2.0));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.heightAndOcc = float4(v.positionOS.y, saturate(v.uvAux.x) * _RealmOcclusion, v.uvGrain);
                float kind = floor(v.uvAux.y);
                o.grain = half4(kind == 1.0, kind == 2.0, kind == 3.0, frac(v.uvAux.y) - 0.5) * (_Rough > 0.0h ? 1.0h : 0.0h);
            #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                o.lightAndFog.rgb = VertexLighting(o.positionWS, o.normalWS.xyz);
            #endif
                o.lightAndFog.a = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 a = paint.rgb * _BaseColor.rgb;
            #if defined(_ALPHATEST_ON)
                // Нижняя половина картинки — листва: у неё нормаль кроны, общая для обеих сторон, и свет проходит насквозь.
                clip(min(paint.a - 0.4h, -KotdVeil(i.positionWS, i.positionCS.xy)));
                half leafy = i.uv.y < 0.5 ? 1.0h : 0.0h;
                half3 N = normalize(i.normalWS.xyz) * (facing > 0 || leafy > 0.5h ? 1.0h : -1.0h);
            #else
                half3 N = normalize(i.normalWS.xyz) * (facing > 0 ? 1.0h : -1.0h);
            #endif
            #if !defined(_ALPHATEST_ON)
                half laid = dot(i.grain.xyz, half3(1, 1, 1));
                if (laid > 0.5h)
                {
                    // Волокно, зерно и потёки; у каждой доски и камня свой тон; у земли сыро и грязно.
                    half g = dot(SAMPLE_TEXTURE2D(_Grain, sampler_Grain, i.heightAndOcc.zw).rgb, i.grain.xyz) - 0.5h;
                    a *= max(0.12h, 1.0h + g * _Rough * dot(i.grain.xyz, half3(1.25h, 1.0h, 0.75h))) * (1.0h + i.grain.w * dot(i.grain.xyz, half3(0.34h, 0.20h, 0.06h)));
                    half low = (half)saturate(1.0 - i.heightAndOcc.x * 0.9) * (half)step(-0.6, i.heightAndOcc.x);
                    a = lerp(a, a * half3(0.50h, 0.49h, 0.36h), saturate(low * low * (0.75h - g * 1.6h)) * _Grime);
                }
            #endif
                if (_Fall > 0.0h) a = KotdFoliage(a, _Fall, _Leaf, i.normalWS.w);
                // Мох садится на верх камня пятнами: где камень на картинке светлее, там голо.
                if (_Moss > 0.0h) a = lerp(a, half3(0.105h, 0.135h, 0.035h) * (0.55h + 1.5h * a.g), _Moss * (half)smoothstep(0.42, 0.86, N.y + (0.24h - a.g) * 1.1h));
                half above = (half)saturate((i.heightAndOcc.x - _SnowFrom) * 4.0);
                half blot = (half)frac(sin(dot(floor(i.positionWS.xz * 1.7), float2(12.9898, 78.233))) * 43758.55);
                a = KotdSnowOn(a, _Cull < 0.5 ? abs(N.y) : N.y, _SnowCap * above, lerp(0.5h, blot, 0.25h));
                a = KotdWet(a, above * 0.6h);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1,1,1,1));
                half3 light = max(half3(0,0,0), SampleSH(N)) * (1.0h - (half)i.heightAndOcc.y) + sun.color * (
            #if defined(_ALPHATEST_ON)
                    lerp(saturate(dot(N, sun.direction)), saturate(dot(N, sun.direction) * 0.6h + 0.4h), leafy) *
            #else
                    saturate(dot(N, sun.direction)) *
            #endif
                     sun.distanceAttenuation * sun.shadowAttenuation) + i.lightAndFog.rgb;
                return half4(MixFog(a * light, i.lightAndFog.a), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Shadow"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;
            struct ShadowVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            ShadowVaryings ShadowVertex(Attributes v)
            {
                ShadowVaryings o;
                o.uv = v.uv;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 P = WorldAt(v.positionOS.xyz), N = TransformObjectToWorldNormal(v.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 L = normalize(_LightPosition - P);
            #else
                float3 L = _LightDirection;
            #endif
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(P, N, L));
            #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, o.positionCS.w * UNITY_NEAR_CLIP_VALUE);
            #else
                o.positionCS.z = max(o.positionCS.z, o.positionCS.w * UNITY_NEAR_CLIP_VALUE);
            #endif
                return o;
            }
            half4 ShadowFragment(ShadowVaryings i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - 0.4h);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Depth"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            struct DepthVaryings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            DepthVaryings DepthVertex(Attributes v)
            {
                DepthVaryings o;
                o.uv = v.uv;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformWorldToHClip(WorldAt(v.positionOS.xyz));
                return o;
            }
            half4 DepthFragment(DepthVaryings i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - 0.4h);
            #endif
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
