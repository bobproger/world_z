// Вода острова. Основа — Veyrholm Shallow Flow (дно видно сквозь воду, глубина запечена в вершинах), к ней добавлено:
// отражение настоящего неба игры с облаками и зарёй, тёмный берег в реке и озере, дальняя рябь, прибой у кромки, лёд зимой.
Shader "Kingdom/Water"
{
    Properties
    {
        [NoScaleOffset] _PackedRipples ("Рябь: нормаль RG, гребни A", 2D) = "bump" {}
        _Shallow ("Мелко", Color) = (0.38,0.46,0.37,1)
        _Medium ("Средне", Color) = (0.26,0.38,0.35,1)
        _Deep ("Глубоко", Color) = (0.145,0.27,0.255,1)
        _FoamTint ("Пена", Color) = (0.70,0.74,0.65,1)
        _DepthScale ("Глубина в вершинах, м", Float) = 2.5
        _Tile ("Повтор ряби, м", Range(1,15)) = 3.8
        _Speed ("Течение, м/с", Range(0,2)) = 0.34
        _Relief ("Крутизна ряби", Range(0,1.5)) = 0.57
        _BodyAbsorption ("Мутность на метр", Range(0.05,2.5)) = 0.86
        _Foam ("Пена на перекатах", Range(0,1)) = 0.42
        _Smooth ("Гладкость блика", Range(0,1)) = 0.78
        _Surf ("Прибой у кромки", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "WaterForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Season.hlsl"
            TEXTURE2D(_PackedRipples); SAMPLER(sampler_PackedRipples);
            TEXTURE2D(_KotdClouds); SAMPLER(sampler_KotdClouds);
            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow, _Medium, _Deep, _FoamTint;
                float _DepthScale, _Tile, _Speed;
                half _Relief, _BodyAbsorption, _Foam, _Smooth, _Surf;
            CBUFFER_END
            // Небо задаёт DayLight: те же краски, что на куполе. _KotdSkySun: сторона солнца xz, время, пасмурность.
            float4 _KotdSkyHigh, _KotdSkyLow, _KotdSkyGlow, _KotdSkyCloud, _KotdSkySun;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 flowMeters : TEXCOORD0; float2 channel : TEXCOORD1; };
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 meters : TEXCOORD1;
                half2 channel : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half3 normalWS : TEXCOORD4;
                half fog : TEXCOORD5;
            };

            Varyings WaterVert(Attributes a)
            {
                Varyings o;
                VertexPositionInputs pos=GetVertexPositionInputs(a.positionOS.xyz);
                VertexNormalInputs axes=GetVertexNormalInputs(a.normalOS,a.tangentOS);
                o.clip=pos.positionCS; o.positionWS=pos.positionWS; o.meters=a.flowMeters; o.channel=a.channel;
                o.tangentWS=half4(axes.tangentWS, a.tangentOS.w*GetOddNegativeScale()); o.normalWS=axes.normalWS;
                o.fog=ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 Ripple(float2 meters, float period, float speed, float2 shift)
            {
                period=max(period,0.1);
                // Волна бежит к +V; время берётся по модулю повтора, поэтому шва во времени нет.
                return SAMPLE_TEXTURE2D(_PackedRipples,sampler_PackedRipples,meters/period+shift-float2(0,frac(_Time.y*speed/period)));
            }

            half3 SkyAt(float3 R)
            {
                half up=(half)saturate(R.y+0.02);
                half3 sky=lerp((half3)_KotdSkyLow.rgb,(half3)_KotdSkyHigh.rgb,smoothstep(0.0h,0.62h,pow(up,0.62h)));
                half side=(half)saturate(dot(normalize(R.xz+1e-4),_KotdSkySun.xy)*0.5+0.5), band=exp(-up*6.5h);
                sky=lerp(sky,(half3)_KotdSkyGlow.rgb,saturate(band*side*side*side*(half)_KotdSkyGlow.a));
                float2 at=R.xz/(up+0.16)*0.13+_KotdSkySun.z*float2(0.0011,0.0004);
                half cover=SAMPLE_TEXTURE2D_LOD(_KotdClouds,sampler_KotdClouds,at,2.0).r;
                cover=saturate(lerp(cover,0.62h+cover*0.45h,smoothstep(0.3h,0.95h,(half)_KotdSkySun.w)));
                return lerp(sky,(half3)_KotdSkyCloud.rgb,cover*smoothstep(0.015h,0.16h,(half)R.y)*(half)_KotdSkyCloud.a);
            }

            half4 WaterFrag(Varyings i) : SV_Target
            {
                float range=distance(i.positionWS,GetCameraPositionWS());
                half wind=0.75h+0.35h*(half)_KotdWind.x;
                half4 packed=Ripple(i.meters,_Tile,_Speed,0);
                half2 finer=Ripple(i.meters,_Tile*0.41,_Speed*0.62,float2(.37,.19)).rg*2.0h-1.0h;
                half4 swell=Ripple(i.meters,_Tile*5.3,_Speed*1.4,float2(.11,.63));
                half nearby=1.0h-smoothstep(24.0h,120.0h,(half)range), afar=1.0h-smoothstep(130.0h,420.0h,(half)range);
                half2 slope=((packed.rg*2.0h-1.0h)*0.72h+finer*0.42h)*(_Relief*nearby)+(swell.rg*2.0h-1.0h)*(_Relief*0.62h*afar);
                slope*=wind;
                half3 N0=normalize(i.normalWS), T=normalize(i.tangentWS.xyz), B=normalize(cross(N0,T))*i.tangentWS.w;
                half3 N=normalize(N0+T*slope.x+B*slope.y);
                half3 V=GetWorldSpaceNormalizeViewDir(i.positionWS);
                half ndv=saturate(dot(N,V)), f=1.0h-ndv;
                half fres=.02037h+.97963h*f*f*f*f*f;               // показатель преломления воды 1,333
                half d=saturate(i.channel.x)*(half)_DepthScale;
                half optical=d/max(.44h,ndv);
                half bodyA=1.0h-exp2(-optical*_BodyAbsorption*1.442695h);
                fres*=smoothstep(0.0h,.10h,d);                     // у самой кромки плёнки нет: иначе белый ободок
                half a=bodyA*(1.0h-fres)+fres;
                half3 body=lerp(_Shallow.rgb,_Medium.rgb,smoothstep(.03h,.64h,d));
                body=lerp(body,_Deep.rgb,smoothstep(.64h,max(1.1h,(half)_DepthScale*.85h),d));

                half3 ambient=max(SampleSH(N0),half3(.005h,.007h,.009h));
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half vis=sun.distanceAttenuation*sun.shadowAttenuation, diffuse=saturate(dot(N0,sun.direction));
                half3 lit=ambient+sun.color*(diffuse*.62h*vis);
                body*=ambient+sun.color*(diffuse*.47h*vis);

                half3 R=reflect(-V,N);
                half3 sky=SkyAt(R);
                // Река и озеро лежат выше моря: в них у берега отражается лес, а не горизонт.
                half inland=(half)smoothstep(0.6,1.6,i.positionWS.y);
                half bank=inland*(1.0h-smoothstep(0.05h,0.27h,R.y+(swell.a-0.5h)*0.08h));
                half3 trees=lerp(lerp(half3(.115h,.15h,.085h),half3(.30h,.165h,.05h),(half)_KotdSeason.y*0.8h),half3(.40h,.45h,.50h),(half)_KotdSeason.x*0.8h);
                sky=lerp(sky,trees*(ambient*1.5h+sun.color*0.16h),bank*0.72h);

                half3 H=SafeNormalize(sun.direction+V);
                half ndh=saturate(dot(N,H));
                half glint=pow(ndh,lerp(60.0h,240.0h,_Smooth))+0.12h*pow(ndh,24.0h);
                half3 premul=body*(bodyA*(1.0h-fres))+sky*fres+sun.color*(glint*saturate(dot(N,sun.direction))*vis*(.10h+.5h*fres)*saturate(d*6.0h));

                // Пена: на перекатах и бегущая к берегу полоса прибоя.
                half shallowBand=smoothstep(.018h,.14h,d)*(1.0h-smoothstep(.25h,.72h,d));
                half crest=packed.a*i.channel.y*_Foam*shallowBand*nearby;
                half lap=sin(d*11.0h+(half)frac(_Time.y*0.11)*6.2831853h+swell.r*5.0h);
                half surf=_Surf*smoothstep(.35h,.95h,lap)*smoothstep(.012h,.06h,d)*(1.0h-smoothstep(.16h,.5h,d))*saturate(packed.a*1.6h+0.25h)*afar*lerp(1.0h,0.35h,inland);
                half foamy=saturate(crest+surf);
                premul=lerp(premul,_FoamTint.rgb*lit,foamy); a=lerp(a,1.0h,foamy);

                // Лёд от берега: только на пресной воде, на море кромка чистая.
                half ice=saturate((half)_KotdSeason.x*1.5h-0.35h)*inland*(1.0h-smoothstep(.10h,.24h,d+(swell.a-0.5h)*0.16h+(packed.a-0.5h)*0.05h))*smoothstep(0.0h,.03h,d);
                premul=lerp(premul,half3(.62h,.70h,.78h)*lit,ice*0.86h); a=lerp(a,1.0h,ice*0.86h);

                half3 straight=premul/max(a,.001h);
                return half4(MixFog(straight,i.fog)*a,a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
