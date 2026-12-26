// Рыцарь: обычный URP Lit, у которого плащ ходит по ветру, а в дождь на латах собираются капли.
// Свойства те же, что у URP Lit: материал переносится без потерь.
Shader "Kingdom/Knight"
{
    Properties
    {
        [MainTexture] _BaseMap("Цвет", 2D) = "white" {}
        [MainColor] _BaseColor("Оттенок", Color) = (1,1,1,1)
        _Cutoff("Порог", Range(0,1)) = 0.5
        _Smoothness("Гладкость", Range(0,1)) = 0.5
        _SmoothnessTextureChannel("Канал гладкости", Float) = 0
        _Metallic("Металл", Range(0,1)) = 0
        _MetallicGlossMap("Карта металла", 2D) = "white" {}
        _SpecColor("Блик", Color) = (0.2,0.2,0.2)
        _SpecGlossMap("Карта блика", 2D) = "white" {}
        _BumpScale("Сила рельефа", Float) = 1
        [Normal] _BumpMap("Рельеф", 2D) = "bump" {}
        _Parallax("Глубина", Range(0.005,0.08)) = 0.005
        _ParallaxMap("Карта глубины", 2D) = "black" {}
        _OcclusionStrength("Сила затенения", Range(0,1)) = 1
        _OcclusionMap("Затенение", 2D) = "white" {}
        [HDR] _EmissionColor("Свечение", Color) = (0,0,0)
        _EmissionMap("Карта свечения", 2D) = "white" {}
        _DetailMask("Маска деталей", 2D) = "white" {}
        _DetailAlbedoMapScale("Детали", Range(0,2)) = 1
        _DetailAlbedoMap("Цвет деталей", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Рельеф деталей", Range(0,2)) = 1
        [Normal] _DetailNormalMap("Рельеф деталей", 2D) = "bump" {}
        [HideInInspector] _ClearCoatMask("", Float) = 0
        [HideInInspector] _ClearCoatSmoothness("", Float) = 0
        [HideInInspector] _Surface("", Float) = 0
        [HideInInspector] _Cull("", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex KnightVertex
            #pragma fragment LitPassFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _EMISSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Cloak.hlsl"

            // Капли на латах: круглые бусины, каждая живёт недолго и сменяется другой. Только в дождь и только на высоком качестве.
            void KnightSurface(float2 uv, out SurfaceData s)
            {
                InitializeStandardLitSurfaceData(uv, s);
                half wet = (half)_KotdSeason.w;
                s.albedo *= 1.0h - 0.26h * wet * (1.0h - s.metallic);
                if (_KotdGust.w < 0.05 || _KotdGust.z < 1.5) return;
                float2 p = uv * 150.0, cell = floor(p);
                float seed = KotdHash(cell + 1.3), beat = frac(_Time.y * (0.10 + 0.10 * seed) + seed * 9.0);
                float2 d = frac(p) - (0.3 + 0.4 * float2(KotdHash(cell + 5.9), KotdHash(cell + 17.7)));
                half size = 0.10h + 0.16h * (half)seed, r = (half)length(d), bead = saturate((size - r) * 14.0h) * step(0.55h, (half)seed) * (half)(saturate(beat * 9.0) * saturate((1.0 - beat) * 5.0) * _KotdGust.w);
                s.normalTS = normalize(s.normalTS + half3((half2)d / max(size, 0.02h) * bead * 0.9h, 0.0h));
                s.smoothness = lerp(s.smoothness, 0.94h, bead);
                s.albedo *= 1.0h - 0.25h * bead;
            }
            #define InitializeStandardLitSurfaceData KnightSurface
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            Varyings KnightVertex(Attributes v, half4 cloth : COLOR)
            {
                v.positionOS.xyz = KotdCloak(v.positionOS.xyz, cloth.r);
                return LitPassVertex(v);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex KnightVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            #include "Cloak.hlsl"
            Varyings KnightVertex(Attributes v, half4 cloth : COLOR)
            {
                v.positionOS.xyz = KotdCloak(v.positionOS.xyz, cloth.r);
                return ShadowPassVertex(v);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex KnightVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "Cloak.hlsl"
            Varyings KnightVertex(Attributes v, half4 cloth : COLOR)
            {
                v.position.xyz = KotdCloak(v.position.xyz, cloth.r);
                return DepthOnlyVertex(v);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
