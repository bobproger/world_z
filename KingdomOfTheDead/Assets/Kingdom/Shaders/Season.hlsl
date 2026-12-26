// Время года и погода, общие для земли, дорог, леса и построек. Значения задаёт DayLight.cs.
#ifndef KOTD_SEASON_INCLUDED
#define KOTD_SEASON_INCLUDED

float4 _KotdSeason;   // снег, осень, весна, сырость: 0–1
float4 _KotdWind;     // сила, накопленное время, направление xz

static const half3 KotdSnow = half3(0.60h, 0.66h, 0.74h);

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

/// Снег сверху на всём, что смотрит вверх.
half3 KotdSnowOn(half3 a, half up, half amount, half blot)
{
    half cover = (half)_KotdSeason.x * amount;
    half k = saturate((up - 0.86h + cover * 0.72h + (blot - 0.5h) * 0.3h) * 4.0h) * saturate(cover * 2.5h);
    return lerp(a, KotdSnow, k);
}

/// Сырая земля и доски темнее.
half3 KotdWet(half3 a, half amount) { return a * lerp(1.0h, 0.66h, (half)_KotdSeason.w * amount); }

/// Ветер качает крону: низ ствола стоит, верх ходит.
float3 KotdSway(float3 world, float height, float power)
{
    float k = _KotdWind.x * power * saturate(height * 0.14) * saturate(height * 0.14);
    float t = _KotdWind.y + world.x * 0.21 + world.z * 0.17;
    world.xz += _KotdWind.zw * (k * (0.45 + 0.55 * sin(t)));
    world.y += k * 0.12 * sin(t * 2.3 + world.x);
    return world;
}
#endif
