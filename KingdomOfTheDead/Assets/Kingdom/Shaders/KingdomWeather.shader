// Дождь и снег вокруг камеры: одна сетка, всё движение в вершинном шейдере, процессор не занят.
Shader "Kingdom/Weather"
{
    Properties { _Color ("Цвет", Color) = (0.8,0.85,0.9,0.4) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "IgnoreProjector"="True" }
        Pass
        {
            Name "Weather"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _Box;      // размер куба, доля капель
                float4 _Drift;    // сдвиг узора, время
                float4 _Fall;     // скорость капли, 0 дождь — 1 снег
                float _DryCount;
                float4 _DryBox0, _DryBox1;   // центр XZ, нижняя Y и верхняя W границы
                float4 _DryAxes0, _DryAxes1; // right.xz, полуширина, полуглубина
            CBUFFER_END
            struct Attributes { float3 cell : POSITION; float4 corner : TEXCOORD0; }; // угол, порядковая доля, своё число
            struct Varyings { float4 positionCS : SV_POSITION; half3 uv : TEXCOORD0; };

            float UnderRoof(float3 at, float4 box, float4 axes)
            {
                float2 d = at.xz - box.xz;
                float2 local = float2(dot(d, axes.xy), dot(d, float2(-axes.y, axes.x)));
                return step(abs(local.x), axes.z) * step(abs(local.y), axes.w) * step(box.y, at.y) * step(at.y, box.w);
            }

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 cam = GetCameraPositionWS();
                float snow = _Fall.w, seed = v.corner.w;
                float3 p = frac(v.cell + _Drift.xyz * lerp(1.0, 0.8 + 0.4 * seed, snow)) - 0.5;
                p.xz += snow * 0.012 * float2(sin(_Drift.w * 1.3 + seed * 40.0), cos(_Drift.w * 1.1 + seed * 71.0));
                float3 at = cam + p * _Box.xyz;
                float far = length(p.xz) * 2.0;
                float show = step(v.corner.z, _Box.w) * saturate((1.0 - far) * 5.0);
                // Один центр на четыре вершины капли: скрываем целую карточку, не отдельные углы.
                // В комнате сухо, но дождь в открытом дворе за проёмом остаётся.
                if (show > 0.0 && _DryCount > 0.0)
                {
                    show *= 1.0 - UnderRoof(at, _DryBox0, _DryAxes0);
                    if (_DryCount > 1.0) show *= 1.0 - UnderRoof(at, _DryBox1, _DryAxes1);
                }
                float3 view = normalize(cam - at);
                float3 along = normalize(_Fall.xyz), side = normalize(cross(along, view));
                float3 up = snow > 0.5 ? cross(view, side) : along;
                float2 size = snow > 0.5 ? (0.018 + 0.022 * seed).xx : float2(0.008, 0.26 + 0.14 * seed);
                at += side * (v.corner.x * size.x) + up * (v.corner.y * size.y);
                o.positionCS = show > 0.0 ? TransformWorldToHClip(at) : float4(2, 2, 2, 1);
                o.uv = half3(v.corner.xy, show * saturate(distance(cam, at) - 0.6));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half edge = saturate(1.0h - dot(i.uv.xy, i.uv.xy));
                return half4(_Color.rgb, _Color.a * edge * i.uv.z);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
