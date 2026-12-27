// Veyrholm | 5-ground vertex blend, metre UVs. Designed for URP Forward, Unity 6.
// No texture arrays, control maps, transparent blending or per-pixel tangent calculations.
// Копия шейдера дорог Veyrholm V5: зимой тропа притоптана в снегу, в дождь темнеет.
Shader "Kingdom/Paths"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) [NoScaleOffset] _RoadDetail ("Road detail / linear", 2D) = "white" {} _StoneEdge ("Край отдельными камнями", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" }
        Cull Back
        ZWrite Off
        ZTest LEqual
        Offset -1,-1
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Season.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half _StoneEdge;
        CBUFFER_END

        TEXTURE2D(_RoadDetail); SAMPLER(sampler_RoadDetail);
        struct LandVertex
        {
            float4 positionOS : POSITION;
            half3 normalOS : NORMAL;
            half4 weights : COLOR;
            float2 metreUV : TEXCOORD0;
            float2 slateUV : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct DepthVaryings
        {
            float4 positionCS : SV_POSITION;
            UNITY_VERTEX_OUTPUT_STEREO
        };
        half4 DepthFragment(DepthVaryings input) : SV_Target { return half4(0,0,0,0); }
        ENDHLSL

        Pass
        {
            Name "TerrainForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex TerrainVertex
            #pragma fragment TerrainFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            struct LandVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 metreUVs : TEXCOORD1;
                half4 weights : COLOR;
                half3 normalWS : TEXCOORD2;
                half4 extraLightAndFog : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            LandVaryings TerrainVertex(LandVertex v)
            {
                LandVaryings o = (LandVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS=p.positionCS;
                o.positionWS=p.positionWS;
                o.normalWS=TransformObjectToWorldNormal(v.normalOS);
                o.metreUVs=float4(v.metreUV,v.slateUV);
                o.weights=v.weights;
            #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                o.extraLightAndFog.rgb=VertexLighting(p.positionWS,o.normalWS);
            #endif
                o.extraLightAndFog.a=ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 TerrainFragment(LandVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 detail=SAMPLE_TEXTURE2D(_RoadDetail,sampler_RoadDetail,i.metreUVs.xy);
                half3 a=saturate(i.weights.rgb)*_Tint.rgb*detail.rgb*1.12h;
                half3 N=normalize(i.normalWS), steep=N;
                half nearby=(half)saturate(1.6-distance(i.positionWS,GetCameraPositionWS())*0.045);
                if(_KotdGust.z>1.5 && nearby>0.03h) N=KotdBump(i.positionWS,N,dot(SAMPLE_TEXTURE2D_BIAS(_RoadDetail,sampler_RoadDetail,i.metreUVs.xy,3.0).rgb,half3(0.012h,0.020h,0.006h))*nearby);
                a=KotdWet(a,1.0h);
                a=lerp(a,KotdSnow*0.8h,(half)_KotdSeason.x*0.55h);
                float4 shadowCoord=TransformWorldToShadowCoord(i.positionWS);
                Light sun=GetMainLight(shadowCoord,i.positionWS,half4(1,1,1,1));
                half open=sun.distanceAttenuation*sun.shadowAttenuation*KotdCloud(i.positionWS.xz);
                half3 direct=sun.color*(saturate(dot(N,sun.direction))*open);
                half3 light=KotdSky(max(half3(0,0,0),SampleSH(N)),i.extraLightAndFog.rgb)+direct+i.extraLightAndFog.rgb;
                half3 lit=a*light;
                half wet=(half)_KotdSeason.w;
                if(wet>0.02h && _KotdGust.z>0.5)
                {
                    // Дорога утоптана: в колеях вода держится чаще, чем в траве.
                    float2 q=i.positionWS.xz;
                    half dip=(half)(sin(q.x*0.83+1.7*sin(q.y*0.41))*sin(q.y*0.77-1.4*sin(q.x*0.37))+0.32*sin(q.x*2.3+q.y*1.1)*sin(q.y*2.1-q.x*0.9));
                    half pool=smoothstep(0.46h,0.74h,dip+(0.6h-detail.g)*0.35h)*smoothstep(0.972h,0.994h,steep.y)*smoothstep(0.35h,0.95h,wet);
                    half2 rings=half2(0,0);
                    if(_KotdGust.w>0.02) rings=(KotdDrops(q,2.6,_Time.y)+KotdDrops(q+5.7,1.9,_Time.y*0.93))*(half)(_KotdGust.w*0.16);
                    half3 M=normalize(lerp(N,normalize(half3(rings.x,1.0h,rings.y)),pool));
                    lit=lit*lerp(1.0h,0.5h,pool)+KotdGloss(i.positionWS,M,sun.direction,sun.color*open,wet*lerp(0.34h,1.0h,pool),lerp(0.2h,0.96h,pool));
                }
                return half4(MixFog(lit,i.extraLightAndFog.a),lerp(saturate(i.weights.a),saturate((i.weights.a-(1.0h-detail.a)*0.85h)*6.0h),_StoneEdge));
            }
            ENDHLSL
        }

    }
    FallBack Off
}
