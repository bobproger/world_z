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
        _Crown ("Радиус кроны, м: внутри темнее", Float) = 0
        _Bark ("Яркость коры", Range(0,1)) = 1
        _Give ("Приминается под ногами", Range(0,1)) = 0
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
            half _Rough, _Grime, _Crown, _Bark, _Give;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_Grain); SAMPLER(sampler_Grain);

        struct Attributes { float4 positionOS : POSITION; half3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uvAux : TEXCOORD1; float2 uvGrain : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };

        /// Пучок травы округлый: к бокам карточки травинки короче, и каждая своей длины. Без этого вдали видны ровные прямоугольники.
        half Tuft(float2 uv)
        {
            if (_Sway < 20.0) return 1.0h;
            float2 cell = float2(frac(uv.x * 4.0), frac(uv.y * 2.0));
            half side = (half)abs(cell.x * 2.0 - 1.0), blade = KotdHash(float2(floor(cell.x * 21.0), floor(uv.x * 4.0) + 3.0));
            // Снизу край тоже рваный: у земли не остаётся ровной черты.
            half root = (half)(cell.y - 0.17 * KotdHash(float2(floor(cell.x * 34.0) + 7.0, floor(uv.x * 4.0))) * (0.45 + 0.55 * side));
            return min(root, (half)(1.0 - side * side * (0.35 + 0.65 * side) * (0.62 + 0.36 * blade) - cell.y));
        }

        float3 WorldAt(float3 os)
        {
            float3 ws = TransformObjectToWorld(os);
            if (_Sway <= 0.0) return ws;
            // Луг низкий: у него своё движение, а у кустов и крон — общее с деревьями.
            float high = os.y * UNITY_MATRIX_M._m11;
            ws = _Sway > 20.0 ? KotdGrass(ws, high) : KotdSway(ws, os.y, _Sway);
            return _Give > 0.0 && _KotdTreads > 0.0 ? KotdPress(ws, high, _Give) : ws;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma shader_feature_local _ALPHATEST_ON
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
                half cloud : TEXCOORD6;          // тень облака
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = WorldAt(v.positionOS.xyz);
            #if defined(_ALPHATEST_ON)
                if (v.uv.y < 0.5 && _Sway > 0.0 && _Sway < 20.0 && _KotdGust.z > 0.5) o.positionWS = KotdFlutter(o.positionWS, TransformObjectToWorldNormal(v.normalOS), 0.022);
            #endif
                o.cloud = KotdCloud(o.positionWS.xz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS.xyz = TransformObjectToWorldNormal(v.normalOS);
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                o.normalWS.w = KotdHash(floor(origin.xz * 2.0));
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.heightAndOcc = float4(v.positionOS.y, saturate(v.uvAux.x) * _RealmOcclusion, v.uvGrain);
                float kind = floor(v.uvAux.y);
                o.grain = half4(kind == 1.0, kind == 2.0, kind == 3.0, frac(v.uvAux.y) - 0.5) * (_Rough > 0.0h ? 1.0h : 0.0h);
            #if defined(_ALPHATEST_ON)
                // Место на рисунке кроны и сколько до листа доходит неба: у ствола и снизу темно.
                o.heightAndOcc.zw = float2(v.positionOS.x + v.positionOS.y * 0.57 + o.normalWS.w * 7.0, v.positionOS.z + v.positionOS.y * 0.83) * 0.42;
                o.grain = half4(_Crown > 0.0h ? lerp(0.40h, 1.0h, (half)saturate(length(v.positionOS.xz) / _Crown * 0.72 + saturate(o.normalWS.y) * 0.38)) : 1.0h, 1, 1, 1);
                if (_Sway > 20.0)
                {
                    // Луг не одного цвета: где сочнее, где выгорел, у корней темнее, вдали спокойнее.
                    float2 g = o.positionWS.xz;
                    half dry = (half)(0.5 + 0.5 * sin(g.x * 0.13 + 1.6 * sin(g.y * 0.061)) * cos(g.y * 0.17 - 1.2 * sin(g.x * 0.047)));
                    half away = (half)saturate(distance(o.positionWS, _WorldSpaceCameraPos) * 0.05 - 0.35);
                    half3 tone = lerp(half3(0.80h, 0.94h, 0.82h), half3(1.18h, 1.05h, 0.80h), saturate(dry * 0.75h + o.normalWS.w * 0.35h - 0.05h));
                    o.grain.yzw = tone * lerp(lerp(0.76h, 1.06h, (half)saturate(v.positionOS.y * 2.6)), 1.02h, away);
                }
                else if (_Crown > 0.0h) o.grain.yzw = lerp(half3(0.86h, 0.97h, 0.92h), half3(1.12h, 1.03h, 0.80h), o.normalWS.w);
            #endif
            #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                o.lightAndFog.rgb = VertexLighting(o.positionWS, o.normalWS.xyz);
            #endif
                // Травинка стоит к огню ребром: обычный расчёт оставил бы её чёрной среди освещённой земли.
                if (_Sway > 0.0 || unity_LightData.y < 0.5) o.lightAndFog.rgb = KotdFire(o.positionWS, o.normalWS.xyz);
                // Тонкая трава просвечивает: у костра она светится вместе с землёй, а не стоит бурыми щётками.
                if (_Sway > 20.0) o.lightAndFog.rgb = o.lightAndFog.rgb * 2.1h + dot(o.lightAndFog.rgb, half3(0.3h, 0.5h, 0.2h)) * half3(0.35h, 0.45h, 0.25h);
                o.lightAndFog.a = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i, half facing : VFACE) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            #if defined(_ALPHATEST_ON)
                half4 paint = SAMPLE_TEXTURE2D_BIAS(_BaseMap, sampler_BaseMap, i.uv, -0.8);   // отдельные листья видны и за десять метров
            #else
                half4 paint = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
            #endif
                half3 a = paint.rgb * _BaseColor.rgb;
            #if defined(_ALPHATEST_ON)
                // Нижняя половина картинки — листва: у неё нормаль кроны, общая для обеих сторон, и свет проходит насквозь.
                half leafy = i.uv.y < 0.5 ? 1.0h : 0.0h, body = 0.5h;
                // Крона собрана из крупных веток-картинок. Просветы и пятна света дробят их, и плоских лоскутов не видно.
                if (_Crown > 0.0h && leafy > 0.5h) body = SAMPLE_TEXTURE2D(_Grain, sampler_Grain, i.heightAndOcc.zw).r;
                clip(min(min(paint.a - 0.4h, Tuft(i.uv)) - saturate(0.40h - body) * 3.2h, -KotdVeil(i.positionWS, i.positionCS.xy)));
                a *= i.grain.yzw;
                a *= leafy > 0.5h ? i.grain.x * (0.58h + 0.84h * body) * lerp(half3(0.90h, 0.97h, 1.06h), half3(1.08h, 1.03h, 0.88h), body) : _Bark;
                // Кора в жизни серее, чем на картинке.
                if (leafy < 0.5h && _Bark < 1.0h) a = lerp(dot(a, half3(0.3h, 0.5h, 0.2h)), a, 0.55h);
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
            #if defined(_ALPHATEST_ON)
                if (leafy > 0.5h && _Sway < 20.0)
                {
                    // Снег лежит на верхних лапах и крупных ветках, а снизу и в глубине кроны остаётся тёмная хвоя.
                    half up = N.y * 0.62h - 0.10h + (body - 0.5h) * 0.9h + (dot(paint.rgb, half3(0.3h, 0.6h, 0.1h)) - 0.22h) * 1.2h;
                    a = lerp(a, KotdSnow * (i.grain.x * (0.70h + 0.60h * body)), KotdSnowLies(up, _SnowCap * above, 0.5h));
                }
                else if (_Sway > 20.0)
                {
                    // Зимой из-под снега торчит сухая солома, кое-где прихваченная снегом.
                    half3 straw = half3(0.46h, 0.44h, 0.27h) * (0.35h + 1.9h * dot(paint.rgb, half3(0.3h, 0.6h, 0.1h))) * i.grain.y;
                    a = lerp(a, lerp(straw, KotdSnow, 0.12h + 0.30h * blot), (half)_KotdSeason.x * _SnowCap);
                }
                else
            #endif
                a = KotdSnowOn(a, _Cull < 0.5 ? abs(N.y) : N.y, _SnowCap * above, lerp(0.5h, blot, 0.25h));
                a = KotdWet(a, above * 0.6h);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1,1,1,1));
                half3 light = KotdSky(max(half3(0,0,0), SampleSH(N)), i.lightAndFog.rgb) * (1.0h - (half)saturate(i.heightAndOcc.y)) + sun.color * (
            #if defined(_ALPHATEST_ON)
                    lerp(saturate(dot(N, sun.direction)), saturate(dot(N, sun.direction) * 0.6h + 0.4h), leafy) *
            #else
                    saturate(dot(N, sun.direction)) *
            #endif
                     sun.distanceAttenuation * sun.shadowAttenuation * i.cloud) + i.lightAndFog.rgb;
                half3 lit = a * light;
                // После дождя дерево, камень и листья блестят: небо видно в них под скользящим взглядом.
                half damp = (half)_KotdSeason.w * above;
                if (damp > 0.02h && _KotdGust.z > 0.5)
                {
            #if defined(_ALPHATEST_ON)
                    lit += KotdGloss(i.positionWS, N, sun.direction, sun.color * (sun.shadowAttenuation * i.cloud), damp * 0.22h * leafy, 0.25h);
            #else
                    lit += KotdGloss(i.positionWS, N, sun.direction, sun.color * (sun.shadowAttenuation * i.cloud), damp * saturate(N.y * 0.8h + 0.25h) * 0.75h, 0.40h);
            #endif
                }
                return half4(MixFog(lit, i.lightAndFog.a), 1);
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
                clip(min(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - 0.4h, Tuft(i.uv)));
            #endif
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
