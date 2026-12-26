// Небо острова: плавный переход от зенита к горизонту, солнце, луна, звёзды и плывущие облака.
// Две текстуры и немного арифметики: на слабом телефоне не дороже прежней панорамы.
Shader "Kingdom/Sky"
{
    Properties
    {
        _Zenith ("Зенит", Color) = (0.3, 0.5, 0.7, 1)
        _Horizon ("Горизонт", Color) = (0.7, 0.8, 0.8, 1)
        _Haze ("Дымка у земли", Color) = (0.5, 0.6, 0.6, 1)
        _SunColor ("Солнце", Color) = (1, 0.9, 0.7, 1)
        _Glow ("Заря", Color) = (1, 0.5, 0.25, 1)
        _CloudLight ("Облака на свету", Color) = (1, 1, 1, 1)
        _CloudShade ("Облака в тени", Color) = (0.6, 0.65, 0.7, 1)
        _SunAt ("Направление на солнце", Vector) = (0, 0.5, 0.8, 0)
        _MoonAt ("Направление на луну", Vector) = (0, 0.3, -0.9, 0)
        _Night ("Сила: звёзды, луна, солнце, время", Vector) = (0, 0, 1, 0)
        _Overcast ("Пасмурно", Range(0,1)) = 0
        [NoScaleOffset] _Clouds ("Облака", 2D) = "black" {}
        [NoScaleOffset] _Moon ("Луна", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            half4 _Zenith, _Horizon, _Haze, _SunColor, _Glow, _CloudLight, _CloudShade;
            float4 _SunAt, _MoonAt, _Night;
            half _Overcast;
            float4 _KotdGust;   // z — качество 0…3
            sampler2D _Clouds, _Moon;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(vertex);
                o.dir = vertex.xyz;
                return o;
            }

            float hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                float3 sunAt = _SunAt.xyz, moonAt = _MoonAt.xyz;
                float toSun = dot(d, sunAt);

                half3 sky = lerp(_Horizon.rgb, _Zenith.rgb, smoothstep(0.0, 0.62, pow(up, 0.62)));

                // Заря: полоса у горизонта с той стороны, где солнце.
                float side = saturate(dot(normalize(d.xz + 1e-5), normalize(sunAt.xz + 1e-5)) * 0.5 + 0.5);
                float band = exp(-up * 6.5);
                sky = lerp(sky, _Glow.rgb, saturate(band * side * side * side * _Glow.a));

                // Звёзды: ячейки на куполе, мерцают каждая по-своему.
                float2 dome = d.xz / (1.0 + up) * 46.0;
                float2 cell = floor(dome), spot = frac(dome) - 0.5;
                float seed = hash(cell);
                float2 off = (float2(hash(cell + 17.3), hash(cell + 41.7)) - 0.5) * 0.6;
                float size = lerp(0.035, 0.085, hash(cell + 5.1));
                float star = step(0.78, seed) * saturate(1.0 - length(spot - off) / size);
                star *= 0.65 + 0.35 * sin(_Night.w * (1.0 + seed * 2.5) + seed * 90.0);
                sky += star * star * _Night.x * smoothstep(0.03, 0.3, d.y) * half3(0.85, 0.92, 1.0) * 1.5;

                // Луна: диск с морями и мягкий ореол.
                float toMoon = dot(d, moonAt);
                float3 right = normalize(cross(float3(0, 1, 0), moonAt)), top = cross(moonAt, right);
                float2 disc = float2(dot(d, right), dot(d, top)) / 0.062;
                half4 moon = tex2Dlod(_Moon, float4(disc * 0.5 + 0.5, 0, 0)) * step(0.0, toMoon) * step(max(abs(disc.x), abs(disc.y)), 0.99);
                float halo = pow(saturate(toMoon), 90.0) * 0.16 + pow(saturate(toMoon), 900.0) * 0.22;
                sky += halo * _Night.y * half3(0.55, 0.68, 1.0);
                sky = lerp(sky, moon.rgb * half3(1.08, 1.1, 1.16), moon.a * _Night.y);

                // Солнце: диск, корона и широкое сияние.
                float s = saturate(toSun);
                float sun = smoothstep(0.99875, 0.99925, toSun) * 1.6 + pow(s, 420.0) * 0.75 + pow(s, 36.0) * 0.22 + pow(s, 7.0) * 0.08;
                sky += _SunColor.rgb * (sun * _Night.z);

                // Облака плывут над островом; их край, обращённый к солнцу, светлее.
                float2 at = d.xz / (up + 0.16) * 0.13 + _Night.w * float2(0.0011, 0.0004);
                half cover = tex2Dlod(_Clouds, float4(at, 0, 0)).r;
                float quality = _KotdGust.z;
                if (quality > 0.5)
                {
                    // Второй рисунок плывёт чуть быстрее и крупнее: облака не просто едут, а меняют форму и рвутся по краям.
                    half drift = tex2Dlod(_Clouds, float4(at * 0.53 + _Night.w * float2(0.0009, 0.0011) + 0.37, 0, 0)).r;
                    half wisp = tex2Dlod(_Clouds, float4(at * 3.1 - _Night.w * float2(0.0007, 0.0002), 0, 0)).r;
                    cover = saturate(cover * (0.62 + 0.80 * drift) + (wisp - 0.42) * 0.26 * cover);
                }
                half lit = saturate(0.55 + (cover - tex2Dlod(_Clouds, float4(at + sunAt.xz * 0.02, 0, 0)).r) * 1.6);
                half3 cloud = lerp(_CloudShade.rgb, _CloudLight.rgb, lit) + _Glow.rgb * (_Glow.a * 0.25 * side * band);
                // Тонкий край облака у солнца светится насквозь, толстая середина остаётся тёмной.
                half rim = saturate(cover * 2.4) * saturate(1.15 - cover * 1.35);
                cloud += _SunColor.rgb * (rim * (pow(s, 22.0) * 0.75 + pow(s, 5.0) * 0.14) * _Night.z);
                // Высокая перистая дымка: редкая, идёт в свою сторону, вечером первой ловит цвет зари.
                if (quality > 1.5)
                {
                    float2 high = d.xz / (up + 0.34) * float2(0.075, 0.21) + _Night.w * float2(0.0005, -0.0003);
                    half veil = smoothstep(0.34, 0.85, tex2Dlod(_Clouds, float4(high.x + high.y * 0.35, high.y, 0, 1)).r) * smoothstep(0.05, 0.4, d.y) * 0.34 * _CloudLight.a * (1.0 - _Overcast);
                    sky = lerp(sky, lerp(_CloudLight.rgb, _Glow.rgb, _Glow.a * 0.35) + _SunColor.rgb * (pow(s, 12.0) * 0.18 * _Night.z), veil);
                }
                // В пасмурную погоду просветов почти нет.
                cover = saturate(lerp(cover, 0.62 + cover * 0.45, smoothstep(0.3, 0.95, _Overcast)));
                cover *= smoothstep(0.015, 0.16, d.y) * _CloudLight.a;
                sky = lerp(sky, cloud, cover);

                // У самой земли небо переходит в дымку, в которой тонет даль.
                sky = lerp(_Haze.rgb, sky, smoothstep(-0.015, 0.075, d.y));
                return half4(sky, 1);
            }
            ENDCG
        }
    }
    Fallback "Skybox/Procedural"
}
