// Время года и погода, общие для земли, дорог, леса и построек. Значения задаёт DayLight.cs.
#ifndef KOTD_SEASON_INCLUDED
#define KOTD_SEASON_INCLUDED

float4 _KotdSeason;   // снег, осень, весна, сырость: 0–1
float4 _KotdWind;     // сила, накопленное время, направление xz

static const half3 KotdSnow = half3(0.64h, 0.67h, 0.71h);

half KotdHash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1137));
    p += dot(p, p.yx + 33.33);
    return (half)frac((p.x + p.y) * p.x);
}

float4 _KotdFireAt[2];    // огонь сердца и ближайший костёр, факел или фонарь: место, w — 1 / дальность²
float4 _KotdFireTint[2];  // цвет с силой

/// Свет огня для того, что рисуется пачками: травы, кустов, леса. Точечные источники Unity до таких пачек не доходят.
half3 KotdFire(float3 world, half3 normal)
{
    float3 sum = 0;
    for (int i = 0; i < 2; i++)
    {
        float3 to = _KotdFireAt[i].xyz - world;
        float d2 = max(dot(to, to), 0.35), edge = saturate(1.0 - d2 * d2 * _KotdFireAt[i].w * _KotdFireAt[i].w);
        sum += _KotdFireTint[i].rgb * (edge * edge / d2 * saturate(dot(normal, to) / sqrt(d2) * 0.6 + 0.4));
    }
    return (half3)min(sum, 2.5);
}

float4 _KotdHero;     // грудь героя; w — 1 в игре, 0 в меню

/// Ветки и стволы между камерой и героем редеют точками: в чаще видно и его, и зомби рядом. 0 — рисовать целиком.
half KotdVeil(float3 world, float2 pixel)
{
    float3 ray = _KotdHero.xyz - _WorldSpaceCameraPos, d = world - _WorldSpaceCameraPos;
    float far = max(length(ray), 0.01);
    ray /= far;
    float along = dot(d, ray), aside = length(d - ray * along);
    half veil = (half)max(saturate((1.25 - aside) * 1.8) * saturate((far - 0.5 - along) * 1.6), saturate((1.5 - length(d)) * 1.8)) * (half)_KotdHero.w;
    half grain = (half)frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715))));
    return veil * 1.02h - grain;
}

/// Насколько краска зелёная: листва и трава, но не кора, камень и крыша.
half KotdGreen(half3 a) { return saturate((a.g - max(a.r, a.b)) * 16.0h); }

/// Листва и трава по времени года. fall — насколько растение желтеет, leaf — 0 солома, 1 листва дерева, seed — своё у каждого дерева.
half3 KotdFoliage(half3 a, half fall, half leaf, half seed)
{
    half green = KotdGreen(a);
    half lum = saturate(a.g * 5.2h);
    half3 straw = lerp(half3(0.36h, 0.25h, 0.08h), half3(0.27h, 0.20h, 0.07h), seed);
    half3 gold = seed < 0.4h ? half3(0.62h, 0.33h, 0.035h) : seed < 0.75h ? half3(0.56h, 0.17h, 0.02h) : half3(0.36h, 0.06h, 0.02h);
    half3 dry = lerp(straw, gold, leaf) * (0.35h + 0.8h * lum);
    a = lerp(a, dry, green * fall * (half)_KotdSeason.y);
    // Зимой листва облетает: ветки тёмные, под инеем.
    half3 bare = lerp(half3(0.13h, 0.11h, 0.095h), half3(0.30h, 0.31h, 0.33h), lum * 0.6h);
    a = lerp(a, bare, green * fall * (half)_KotdSeason.x);
    // Весна: свежая зелень.
    a *= lerp(half3(1,1,1), half3(1.06h, 1.14h, 0.86h), green * (half)_KotdSeason.z * 0.75h);
    return a;
}

/// Рядом с огнём глаз не видит синевы ночного неба: без этого снег у костра и у сердца розовый.
half3 KotdSky(half3 sky, half3 fire)
{
    const half3 eye = half3(0.35h, 0.50h, 0.15h);
    return sky * lerp(half3(1, 1, 1), half3(0.95h, 0.74h, 0.42h), saturate(dot(fire, eye) / (dot(sky, eye) + 0.05h) * 0.6h));
}

/// Снег сверху на всём, что смотрит вверх.
half KotdSnowLies(half up, half amount, half blot)
{
    half cover = (half)_KotdSeason.x * amount;
    return saturate((up - 0.86h + cover * 0.72h + (blot - 0.5h) * 0.3h) * 4.0h) * saturate(cover * 2.5h);
}
half3 KotdSnowOn(half3 a, half up, half amount, half blot) { return lerp(a, KotdSnow, KotdSnowLies(up, amount, blot)); }

/// Сырая земля и доски темнее.
half3 KotdWet(half3 a, half amount) { return a * lerp(1.0h, 0.66h, (half)_KotdSeason.w * amount); }

float4 _KotdGust;      // xz — сколько пробежала волна порывов, м; z — качество 0…3; w — сила дождя
float4 _KotdTread[10]; // кто мнёт траву: x, z, радиус, сила
float _KotdTreads;

/// Порыв идёт по острову волной вдоль ветра: одна поляна уже легла, соседняя ещё стоит. 0…1.
half KotdGust(float2 xz)
{
    float2 p = xz - _KotdGust.xy, along = float2(0.8645, 0.5026);
    float a = dot(p, along), b = dot(p, float2(-along.y, along.x));
    return (half)saturate(0.46 + 0.34 * sin(a * 0.13 + 1.5 * sin(b * 0.071 + a * 0.017)) + 0.2 * sin(a * 0.31 - b * 0.12 + 1.1 * sin(b * 0.19)));
}

/// Ветер качает крону: низ ствола стоит, верх ходит, порывы сильнее гнут.
float3 KotdSway(float3 world, float height, float power)
{
    float k = _KotdWind.x * power * saturate(height * 0.14) * saturate(height * 0.14);
    float t = _KotdWind.y + world.x * 0.21 + world.z * 0.17;
    world.xz += _KotdWind.zw * (k * (0.2 + 0.95 * KotdGust(world.xz)) * (0.6 + 0.4 * sin(t)));
    world.y += k * 0.12 * sin(t * 2.3 + world.x);
    return world;
}

/// Листья дрожат каждый сам по себе; дальше сорока метров этого уже не видно.
float3 KotdFlutter(float3 world, float3 normal, float power)
{
    float t = _KotdWind.y * 3.1 + dot(world, float3(2.7, 3.3, 2.1));
    float near = saturate(2.0 - distance(world, _WorldSpaceCameraPos) * 0.05);
    return world + normal * (near * power * (0.25 + _KotdWind.x * KotdGust(world.xz)) * (sin(t) + 0.6 * sin(t * 1.73 + world.y * 4.0)));
}

/// Трава и папоротник расступаются под ногами и ложатся, а потом поднимаются: силу каждого следа гасит Treads.cs. give — насколько мнётся.
float3 KotdPress(float3 world, float height, float give)
{
    float2 push = 0; float down = 0;
    int count = (int)_KotdTreads;
    for (int i = 0; i < count; i++)
    {
        float2 away = world.xz - _KotdTread[i].xy;
        float far = length(away), press = saturate(1.0 - far / _KotdTread[i].z);
        press = press * (2.0 - press) * _KotdTread[i].w;
        push += away / max(far, 0.05) * press;
        down = max(down, press);
    }
    world.xz += push * (min(height, 0.9) * 0.62 * give);
    world.y -= height * down * 0.78 * give;
    return world;
}

/// Травинка: лежит по порыву, дрожит. height — высота над землёй, м.
float3 KotdGrass(float3 world, float height)
{
    float tip = saturate(height * 1.9);
    float bend = height * tip * (0.10 + 0.62 * _KotdWind.x * KotdGust(world.xz));
    float t = _KotdWind.y * 2.2 + world.x * 1.9 + world.z * 1.5 + 2.3 * sin(world.z * 0.7 + world.x * 0.4);
    float shiver = height * tip * 0.09 * (0.5 + _KotdWind.x);
    world.xz += _KotdWind.zw * bend + float2(sin(t), sin(t * 1.31 + 1.7)) * shiver;
    world.y -= bend * bend / (height + 0.08) * 0.5;
    return world;
}

TEXTURE2D(_KotdClouds); SAMPLER(sampler_KotdClouds);
float4 _KotdShade;     // xy — сдвиг теней облаков, z — их сила, w — 1 / тень над героем (она уже в силе солнца)

/// Тень проплывающего облака: по лугу и лесу ходят светлые и тёмные полосы. Множитель солнца.
half KotdCloud(float2 xz)
{
    if (_KotdShade.w <= 0.0) return 1.0h;
    half cover = SAMPLE_TEXTURE2D_LOD(_KotdClouds, sampler_KotdClouds, xz * 0.0026 + _KotdShade.xy, 2.0).r;
    return (half)((1.0 - _KotdShade.z * smoothstep(0.28, 0.72, cover)) * _KotdShade.w);
}

/// Круги от капель на воде и лужах: наклон поверхности. Каждая клетка живёт своей каплей.
half2 KotdDrops(float2 meters, float scale, float time)
{
    float2 p = meters * scale, cell = floor(p);
    float seed = KotdHash(cell + 3.7), beat = frac(time * (0.85 + 0.5 * seed) + seed * 7.0);
    float2 middle = float2(0.3 + 0.4 * KotdHash(cell + 11.3), 0.3 + 0.4 * KotdHash(cell + 29.1));
    float2 d = frac(p) - middle;
    float far = length(d), ring = beat * 0.42, wave = saturate(1.0 - abs(far - ring) * 14.0) * (1.0 - beat);
    return (half2)(d / max(far, 0.02) * (wave * sin((far - ring) * 60.0)));
}

// То же небо, что на куполе: его отражают вода, лужи и мокрые камни. _KotdSkySun: сторона солнца xz, путь облаков, пасмурность.
float4 _KotdSkyHigh, _KotdSkyLow, _KotdSkyGlow, _KotdSkyCloud, _KotdSkySun;
half3 KotdSkyAt(float3 R)
{
    half up = (half)saturate(R.y + 0.02);
    half3 sky = lerp((half3)_KotdSkyLow.rgb, (half3)_KotdSkyHigh.rgb, smoothstep(0.0h, 0.62h, pow(up, 0.62h)));
    half side = (half)saturate(dot(normalize(R.xz + 1e-4), _KotdSkySun.xy) * 0.5 + 0.5), band = exp(-up * 6.5h);
    sky = lerp(sky, (half3)_KotdSkyGlow.rgb, saturate(band * side * side * side * (half)_KotdSkyGlow.a));
    float2 at = R.xz / (up + 0.16) * 0.13 + _KotdSkySun.z * float2(0.0011, 0.0004);
    half cover = SAMPLE_TEXTURE2D_LOD(_KotdClouds, sampler_KotdClouds, at, 2.0).r;
    cover = saturate(lerp(cover, 0.62h + cover * 0.45h, smoothstep(0.3h, 0.95h, (half)_KotdSkySun.w)));
    return lerp(sky, (half3)_KotdSkyCloud.rgb, cover * smoothstep(0.015h, 0.16h, (half)R.y) * (half)_KotdSkyCloud.a);
}

/// Рельеф из самой картинки: где она темнее, там ямка. height — высота в метрах. Боковой свет ложится на комья и камешки.
half3 KotdBump(float3 world, half3 N, float height)
{
    float3 px = ddx(world), py = ddy(world);
    float3 r1 = cross(py, N), r2 = cross(N, px);
    float det = dot(px, r1);
    float3 slope = sign(det) * (ddx(height) * r1 + ddy(height) * r2);
    // Склон бугорка не круче 45 градусов: иначе вдали рисунок рябит.
    float size = length(slope), most = abs(det);
    slope *= min(1.0, most / max(size, 1e-9));
    return (half3)normalize(most * N - slope);
}

/// Мокрый блеск: отражение неба под скользящим взглядом и полоска солнца. wet — сырость, slick — гладкость 0…1.
half3 KotdGloss(float3 world, half3 N, half3 sunDir, half3 sunColor, half wet, half slick)
{
    half3 V = GetWorldSpaceNormalizeViewDir(world);
    half f = 1.0h - saturate(dot(N, V));
    half fres = (0.02h + 0.5h * f * f * f * f) * wet;
    half3 H = SafeNormalize(sunDir + V);
    half spec = pow(saturate(dot(N, H)), lerp(14.0h, 160.0h, slick)) * lerp(0.10h, 0.9h, slick) * wet;
    return KotdSkyAt(reflect(-V, N)) * (fres * lerp(0.45h, 1.0h, slick)) + sunColor * spec;
}
#endif
