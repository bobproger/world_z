Shader "Veyrholm/Water/Shallow Flow"
{
    Properties
    {
        [NoScaleOffset] _PackedRipples ("Linear RGB normal + A broken crests", 2D) = "bump" {}
        _Shallow ("Water tint / shallows", Color) = (0.38,0.46,0.37,1)
        _Medium ("Water tint / middle", Color) = (0.26,0.38,0.35,1)
        _Deep ("Water tint / deep", Color) = (0.145,0.27,0.255,1)
        _Horizon ("Reflected horizon", Color) = (0.67,0.74,0.74,1)
        _Zenith ("Reflected sky", Color) = (0.37,0.51,0.59,1)
        _FoamTint ("Broken crest tint", Color) = (0.70,0.74,0.65,1)
        _DepthScale ("Baked depth range (m)", Float) = 2.5
        _Tile ("Primary repeat (m)", Range(1,15)) = 3.8
        _Speed ("Downstream speed (m/s)",Range(0,2)) = 0.34
        _Relief ("Slope multiplier",Range(0,1.5)) = 0.57
        _BodyAbsorption ("Tint absorption per metre",Range(0.05,2.5)) = 0.86
        _Foam ("Sparse foam",Range(0,1)) = 0.42
        _Smooth ("Sky reflection gloss",Range(0,1)) = 0.78
        [Toggle(_VH_FINE)] _Fine ("Second ripple sample", Float) = 1
        [Toggle(_VH_PROBE)] _Probe ("Use baked reflection probe", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Name "WaterForward"
            Tags { "LightMode"="UniversalForward" }
            // Premultiplied output: the real opaque riverbed remains visible. No screen-grab, refraction or extra water pass.
            Cull Back ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #pragma shader_feature_local_fragment _VH_FINE
            #pragma shader_feature_local_fragment _VH_PROBE
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_PackedRipples); SAMPLER(sampler_PackedRipples);
            CBUFFER_START(UnityPerMaterial)
                half4 _Shallow, _Medium, _Deep, _Horizon, _Zenith, _FoamTint;
                float _DepthScale, _Tile, _Speed;
                half _Relief, _BodyAbsorption, _Foam, _Smooth;
                half _Fine, _Probe;
            CBUFFER_END
            struct Attributes {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 flowMeters : TEXCOORD0;
                float2 channel : TEXCOORD1; // X = linear physical depth / _DepthScale; Y = static riffle/contact potential.
            };
            struct Varyings {
                float4 clip : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 meters : TEXCOORD1;
                half2 channel : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half3 normalWS : TEXCOORD4;
                half fog : TEXCOORD5;
            };
            Varyings WaterVert (Attributes a) {
                Varyings o;
                VertexPositionInputs pos=GetVertexPositionInputs(a.positionOS.xyz);
                VertexNormalInputs axes=GetVertexNormalInputs(a.normalOS,a.tangentOS);
                o.clip=pos.positionCS; o.positionWS=pos.positionWS; o.meters=a.flowMeters; o.channel=a.channel;
                o.tangentWS=half4(axes.tangentWS, a.tangentOS.w*GetOddNegativeScale()); o.normalWS=axes.normalWS;
                o.fog=ComputeFogFactor(pos.positionCS.z);
                return o;
            }
            half4 WaterFrag (Varyings i) : SV_Target {
                // Metre coordinates remain float on GLES. U crosses the channel and +V flows downstream.
                // The advected pattern moves towards +V. Wrapped time is at integral repeat boundaries, no global time seam.
                float period=max(_Tile,0.1);
                float2 uv=i.meters/period;
                float phase=frac(_Time.y*_Speed/period);
                half4 packed=SAMPLE_TEXTURE2D(_PackedRipples,sampler_PackedRipples,uv-float2(0,phase));
                half2 slope=packed.rg*2.0h-1.0h;
                #if defined(_VH_FINE)
                float2 uvB=i.meters/(period*0.527)+float2(.37,.19);
                float phaseB=frac(_Time.y*(_Speed*.53)/(period*.527));
                half2 finer=SAMPLE_TEXTURE2D(_PackedRipples,sampler_PackedRipples,uvB-float2(0,phaseB)).rg*2.0h-1.0h;
                slope=lerp(slope,finer,.22h);
                #endif
                float range=distance(i.positionWS,GetCameraPositionWS());
                half fade=1.0h-smoothstep(30.0h,115.0h,(half)range);
                slope*=_Relief*fade;
                half3 N0=normalize(i.normalWS), T=normalize(i.tangentWS.xyz), B=normalize(cross(N0,T))*i.tangentWS.w;
                half3 N=normalize(N0+T*slope.x+B*slope.y);
                half3 V=GetWorldSpaceNormalizeViewDir(i.positionWS);
                half ndv=saturate(dot(N,V));
                half f=1.0h-ndv;
                half fres=.02037h+.97963h*f*f*f*f*f; // Schlick F0, water IOR 1.333.
                half d=saturate(i.channel.x)*(half)_DepthScale;
                // Scale a measured vertical depth by slant at oblique angles, but bound the approximation.
                half optical=d/max(.44h,ndv);
                half bodyA=1.0h-exp2(-optical*_BodyAbsorption*1.442695h);
                // At zero physical depth film disappears; avoid a one-pixel white outline on the coast.
                fres*=smoothstep(0.0h,.10h,d);
                half a=bodyA*(1.0h-fres)+fres;
                half3 body=lerp(_Shallow.rgb,_Medium.rgb,smoothstep(.03h,.64h,d));
                body=lerp(body,_Deep.rgb,smoothstep(.64h,max(1.1h,(half)_DepthScale*.85h),d));
                half shallowBand=smoothstep(.018h,.14h,d)*(1.0h-smoothstep(.25h,.72h,d));
                half crest=saturate(packed.a*i.channel.y*_Foam*shallowBand*fade);
                half3 ambient=max(SampleSH(N0),half3(.005h,.007h,.009h));
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half vis=sun.distanceAttenuation*sun.shadowAttenuation;
                half diffuse=saturate(dot(N0,sun.direction)); // body lighting is not corrugated by the micro normal.
                body*=ambient+sun.color*(diffuse*.47h*vis);
                half3 R=reflect(-V,N);
                #if defined(_VH_PROBE)
                    half3 sky=GlossyEnvironmentReflection(R,1.0h-_Smooth,1.0h);
                #else
                    half skyLevel=saturate(dot(ambient,half3(.2126h,.7152h,.0722h))*3.0h); // day/night ambient
                    half3 sky=lerp(_Horizon.rgb,_Zenith.rgb,smoothstep(-.07h,.79h,R.y))*skyLevel;
                #endif
                half3 H=SafeNormalize(sun.direction+V);
                half ctl=lerp(48.0h,165.0h,_Smooth);
                half glint=pow(saturate(dot(N,H)),ctl)*saturate(dot(N,sun.direction))*vis;
                half3 premul=body*(bodyA*(1.0h-fres)) + sky*fres + sun.color*glint*(.032h+.12h*fres)*saturate(d*9.0h);
                half3 foam=_FoamTint.rgb*(ambient+sun.color*(diffuse*vis*.62h));
                premul=lerp(premul,foam,crest);a=lerp(a,1.0h,crest);
                // Apply Unity fog to normalized colour then premultiply again; never fog clear pixels twice.
                half3 straight=premul/max(a,.001h);
                return half4(MixFog(straight,i.fog)*a,a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
