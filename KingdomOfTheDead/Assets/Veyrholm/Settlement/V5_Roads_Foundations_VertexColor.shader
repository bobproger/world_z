// Veyrholm | 5-ground vertex blend, metre UVs. Designed for URP Forward, Unity 6.
// No texture arrays, control maps, transparent blending or per-pixel tangent calculations.
Shader "Kingdom of the Dead/Veyrholm/Paths and Foundations V5"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            
        CBUFFER_END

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
                half3 a=saturate(i.weights.rgb)*_Tint.rgb;
                half3 N=normalize(i.normalWS);
                float4 shadowCoord=TransformWorldToShadowCoord(i.positionWS);
                Light sun=GetMainLight(shadowCoord,i.positionWS,half4(1,1,1,1));
                half3 direct=sun.color*saturate(dot(N,sun.direction))*sun.distanceAttenuation*sun.shadowAttenuation;
                half3 light=max(half3(0,0,0),SampleSH(N))+direct+i.extraLightAndFog.rgb;
                return half4(MixFog(a*light,i.extraLightAndFog.a),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "TerrainShadow"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ShadowVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection;
            float3 _LightPosition;

            DepthVaryings ShadowVertex(LandVertex v)
            {
                DepthVaryings o=(DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 P=TransformObjectToWorld(v.positionOS.xyz);
                float3 N=TransformObjectToWorldNormal(v.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 L=normalize(_LightPosition-P);
            #else
                float3 L=_LightDirection;
            #endif
                o.positionCS=TransformWorldToHClip(ApplyShadowBias(P,N,L));
            #if UNITY_REVERSED_Z
                o.positionCS.z=min(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
            #else
                o.positionCS.z=max(o.positionCS.z,o.positionCS.w*UNITY_NEAR_CLIP_VALUE);
            #endif
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "TerrainDepth"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            DepthVaryings DepthVertex(LandVertex v)
            {
                DepthVaryings o=(DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
