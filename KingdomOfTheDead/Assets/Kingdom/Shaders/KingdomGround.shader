// Veyrholm | 5-ground vertex blend, metre UVs. Designed for URP Forward, Unity 6.
// No texture arrays, control maps, transparent blending or per-pixel tangent calculations.
// Копия шейдера рельефа Veyrholm V5 со временем года: снег, осенняя и весенняя трава, сырая земля.
Shader "Kingdom/Ground"
{
    Properties
    {
        [NoScaleOffset] _Meadow     ("1  Meadow", 2D) = "white" {}
        [NoScaleOffset] _ForestFloor("2  Forest floor", 2D) = "white" {}
        [NoScaleOffset] _Slate      ("3  Slate", 2D) = "white" {}
        [NoScaleOffset] _Riverbank  ("4  Riverbank", 2D) = "white" {}
        [NoScaleOffset] _BeachSand  ("5  Beach sand", 2D) = "white" {}
        [NoScaleOffset] _MacroTint ("V4 painterly terrain tint (linear)", 2D) = "white" {}
        _MacroStrength ("Macro tint amount", Range(0,1)) = .75
        _Tint ("Global terrain tint", Color) = (1,1,1,1)
        [Toggle(_VH_SLATE_UV1)] _SlateUV1 ("Slate uses authored UV1 projection", Float) = 0
        [Toggle(_VH_SHOW_WEIGHTS)] _ShowWeights ("Inspect surface weights (unlit)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Season.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _SlateUV1;
            float _ShowWeights;
            float _MacroStrength;
        CBUFFER_END

        TEXTURE2D(_Meadow); SAMPLER(sampler_Meadow);
        TEXTURE2D(_ForestFloor);
        TEXTURE2D(_Slate);
        TEXTURE2D(_Riverbank);
        TEXTURE2D(_BeachSand);
        TEXTURE2D(_MacroTint);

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
            #pragma shader_feature_local _VH_SLATE_UV1
            #pragma shader_feature_local_fragment _VH_SHOW_WEIGHTS

            struct LandVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 metreUVs : TEXCOORD1;
                half4 weights : COLOR;
                half3 normalWS : TEXCOORD2;
                half4 extraLightAndFog : TEXCOORD3;
                half2 stripe : TEXCOORD4;   // полосы луга, тень облака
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
                // Луг большими полосами: где повыше трава (то же поле, что в MeadowPatch.At), там земля соломенная, в низинах сочная.
                o.stripe.y=KotdCloud(p.positionWS.xz);
                o.stripe.x=(half)(sin(p.positionWS.x*0.071+1.7*sin(p.positionWS.z*0.043))*cos(p.positionWS.z*0.083-1.1*sin(p.positionWS.x*0.037)));
                return o;
            }

            half4 TerrainFragment(LandVaryings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // The four stored channels are independent RAW weights, never unit-length normalized.
                half4 w=saturate(i.weights);
                half stored=dot(w,half4(1,1,1,1));
                half sand=saturate(1.0h-stored);
                w*=rcp(max(1.0h,stored));  // byte rounding may make the sum slightly over one
            #if defined(_VH_SHOW_WEIGHTS)
                return half4(w.x*half3(.27,.56,.15)+w.y*half3(.32,.13,.045)+w.z*half3(.38,.43,.52)
                           +w.w*half3(.06,.47,.51)+sand*half3(.84,.65,.32),1);
            #else
                float2 baseUV=i.metreUVs.xy; // full precision, authored world metres
                // Новые земли за краем карты берут ту же роспись зеркально.
                float2 macroUV=baseUV/float2(2560.0,1920.0)+0.5;
                macroUV=1.0-abs(frac(macroUV*0.5)*2.0-1.0);
                half3 macro=SAMPLE_TEXTURE2D(_MacroTint,sampler_Meadow,macroUV).rgb;
                float2 uv=baseUV+(macro.rg-0.845h)*11.5;
                float2 uvRock=uv;
                #if defined(_VH_SLATE_UV1)
                    uvRock=i.metreUVs.zw;
                #endif
                half3 turf=SAMPLE_TEXTURE2D(_Meadow,sampler_Meadow,uv*(1.0/2.4)).rgb;
                half3 litter=SAMPLE_TEXTURE2D(_ForestFloor,sampler_Meadow,uv*(1.0/2.4)).rgb;
                // Мох и лесная травка: пятна в пять-пятнадцать метров по миру, поэтому не повторяются; палый лист остаётся сверху. То же поле считает GroundCover.Moss: на мху растёт трава.
                float2 q=i.positionWS.xz;
                half swell=(half)(sin(q.x*0.43+2.1*sin(q.y*0.19))*sin(q.y*0.39+1.8*sin(q.x*0.23))+0.45*sin(q.x*1.13+q.y*0.71)*sin(q.y*1.07-q.x*0.63));
                // Дёрн: где на берегу и песке уже растёт трава, земля под ней зелёная, а не светлая. Кромка рваная, кочки не стоят заплатками.
                half sod=smoothstep(0.05h,0.30h,w.x+0.07h*swell)*0.92h;
                half verge=(w.w+sand)*sod;
                w.x+=verge; w.w*=1.0h-sod; sand*=1.0h-sod;
                half moss=smoothstep(-0.10h,0.75h,swell+(0.075h-litter.r)*3.2h);
                litter=lerp(litter,turf*half3(0.72h,0.76h,0.66h),moss*0.82h);
                // Та же подстилка, повёрнутая и крупнее, пятнами вытесняет первую: клеток и повторов не видно даже с холма.
                if(_KotdGust.z>0.5)
                {
                    half other=(half)smoothstep(-0.25,0.35,sin(q.x*0.19+1.3*sin(q.y*0.11))*sin(q.y*0.23+1.7*sin(q.x*0.07)));
                    if(w.y>0.02h && other>0.01h)
                    {
                        half3 second=SAMPLE_TEXTURE2D(_ForestFloor,sampler_Meadow,float2(uv.x*0.809-uv.y*0.588,uv.x*0.588+uv.y*0.809)*(1.0/3.7)+0.31).rgb;
                        litter=lerp(litter,lerp(second,turf*half3(0.72h,0.76h,0.66h),moss*0.7h),other);
                    }
                }
                half3 a=turf*w.x+litter*w.y;
                a+=SAMPLE_TEXTURE2D(_Slate,sampler_Meadow,uvRock*(1.0/3.2)).rgb*w.z;
                a+=SAMPLE_TEXTURE2D(_Riverbank,sampler_Meadow,uv*(1.0/1.6)).rgb*w.w;
                a+=SAMPLE_TEXTURE2D(_BeachSand,sampler_Meadow,uv*(1.0/2.4)).rgb*sand;
                half3 broadPalette=half3(0.13177h,0.20748h,0.05933h)*w.x+half3(0.08671h,0.11466h,0.04621h)*w.y+half3(0.16357h,0.18538h,0.19826h)*w.z+half3(0.19386h,0.16032h,0.09328h)*w.w+half3(0.40210h,0.30334h,0.15640h)*sand;
                // Keep the textured middle distance readable from a third-person camera.
                // Reuse the existing mip-filtered texture samples; no new fetches or passes.
                half fineDetail=1.0h-smoothstep(9.0h,74.0h,distance(i.positionWS,GetCameraPositionWS()));
                // Та же трава, увеличенная в девять раз: кочки и проплешины там, где травинок уже нет, а вблизи рисунок не повторяется.
                half tuft=dot(SAMPLE_TEXTURE2D(_Meadow,sampler_Meadow,uv.yx*(1.0/21.7)).rgb,half3(1.9h,3.9h,1.0h));
                half rough=(w.x+w.y+0.4h*w.w)*(tuft*tuft-1.0h);
                a=lerp(broadPalette*(1.0h+0.88h*rough),a*(1.0h+0.24h*rough),fineDetail);
                a*=lerp(half3(1,1,1),macro*1.176h,saturate(_MacroStrength));
                a*=_Tint.rgb;
                // Под травой земля в тени стеблей: темнее и зеленее, чем голая. Сильнее всего там, где луг переходит в берег.
                a*=lerp(half3(1,1,1),half3(0.74h,0.86h,0.40h),saturate(w.x*0.62h+verge)*(1.0h-0.6h*fineDetail));
                half stripe=i.stripe.x*(1.0h-0.6h*saturate(verge*2.0h));
                a*=lerp(half3(1,1,1),half3(1.0h+0.27h*stripe,1.0h+0.08h*stripe,1.0h-0.12h*stripe),w.x);
                half3 N=normalize(i.normalWS), steep=N;
                // На «Высоком» земля не гладкая: кочки и ямки получают свет и тень. Картинка берётся размытая, иначе вблизи рябит.
                if(_KotdGust.z>1.5 && fineDetail>0.03h && w.z<0.6h)
                    N=KotdBump(i.positionWS,N,dot(SAMPLE_TEXTURE2D_BIAS(_ForestFloor,sampler_Meadow,uv*(1.0/7.3),3.5).rgb,half3(0.22h,0.34h,0.12h))*fineDetail);
                half blot=saturate((macro.r-macro.b)*2.2h+0.5h);
                // Осень: трава соломенная, лесная подстилка рыжая. Весна: молодая зелень.
                half tone=saturate(a.g*5.0h);
                half3 fall=lerp(half3(0.255h,0.205h,0.085h),half3(0.27h,0.135h,0.048h),saturate(w.y*1.4h))*(0.4h+0.75h*tone);
                a=lerp(a,fall,saturate(w.x*0.6h+w.y*0.75h)*(half)_KotdSeason.y);
                a*=lerp(half3(1,1,1),half3(1.05h,1.22h,0.80h),w.x*(half)_KotdSeason.z*0.7h);
                a=KotdWet(a,1.0h);
                // Снег не держится на крутых склонах и у самой воды.
                a=KotdSnowOn(a,steep.y,1.0h-0.65h*saturate(sand+w.w*0.6h),blot);
                // Compute the shadow coordinate per fragment so long terrain triangles don't mix cascade indices.
                float4 shadowCoord=TransformWorldToShadowCoord(i.positionWS);
                Light sun=GetMainLight(shadowCoord,i.positionWS,half4(1,1,1,1));
                half cloud=_KotdGust.z>0.5?KotdCloud(i.positionWS.xz):i.stripe.y;
                half open=sun.distanceAttenuation*sun.shadowAttenuation*cloud;
                // Лужи копятся в низинках ровной земли, пока идёт дождь, и отражают небо; остальная земля просто блестит.
                half wet=(half)_KotdSeason.w, pool=0.0h;
                half3 sheen=half3(0,0,0);
                if(wet>0.02h && _KotdGust.z>0.5 && fineDetail>0.02h)
                {
                    half dip=(half)(sin(q.x*0.61+1.7*sin(q.y*0.33))*sin(q.y*0.57-1.4*sin(q.x*0.27))+0.32*sin(q.x*2.3+q.y*1.1)*sin(q.y*2.1-q.x*0.9));
                    pool=smoothstep(0.62h,0.86h,dip-(tuft-0.9h)*0.25h)*smoothstep(0.972h,0.994h,steep.y)*saturate(1.0h-w.z-sand*0.8h)*smoothstep(0.35h,0.95h,wet)*fineDetail;
                    half2 rings=half2(0,0);
                    if(_KotdGust.w>0.02) rings=(KotdDrops(q,2.6,_Time.y)+KotdDrops(q+5.7,1.9,_Time.y*0.93))*(half)(_KotdGust.w*0.16);
                    half3 flat=normalize(half3(rings.x,1.0h,rings.y));
                    half3 M=normalize(lerp(N,flat,pool));
                    a*=lerp(1.0h,0.46h,pool);
                    sheen=KotdGloss(i.positionWS,M,sun.direction,sun.color*open,wet*lerp(0.26h*saturate(0.4h+tuft),1.0h,pool)*fineDetail,lerp(0.12h,0.96h,pool));
                }
                half3 direct=sun.color*(saturate(dot(N,sun.direction))*open);
                half3 light=KotdSky(max(half3(0,0,0),SampleSH(N)),i.extraLightAndFog.rgb)+direct+i.extraLightAndFog.rgb;
                return half4(MixFog(a*light+sheen,i.extraLightAndFog.a),1);
            #endif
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
