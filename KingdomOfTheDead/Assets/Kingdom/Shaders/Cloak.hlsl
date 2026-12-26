#ifndef KOTD_CLOAK_INCLUDED
#define KOTD_CLOAK_INCLUDED
// Плащ рыцаря: ткань отмечена красным каналом цвета вершин (ставит ImportRules), 0 у пояса — 1 у подола.
#include "Season.hlsl"
float4 _Trail;   // xyz — куда ткань отстаёт от бегущего, м; w — своя фаза у каждого героя
float4 _Body;    // место героя; w — 0, пока ткань не считается

float3 KotdCloak(float3 positionOS, half mask)
{
    if (mask * _Body.w < 0.01) return positionOS;
    float3 P = TransformObjectToWorld(positionOS);
    float3 away = float3(P.x - _Body.x, 0.0, P.z - _Body.z);
    away /= max(length(away), 0.02);
    float t = _KotdWind.y * 1.9 + _Trail.w, gust = KotdGust(P.xz), hem = mask * mask;
    float speed = saturate(length(_Trail.xz) * 3.0);
    // Ветер тянет полу, бег отбрасывает её назад.
    float3 off = float3(_KotdWind.z, 0.0, _KotdWind.w) * (0.16 * _KotdWind.x * (0.2 + gust) * hem) + _Trail.xyz * hem;
    // Внутрь, к ногам, ткань не проходит.
    off -= away * min(dot(off, away), 0.0) * 0.92;
    // Поперёк ходят складки: обе стороны ткани смещаются вместе.
    float fold = sin(P.y * 9.0 + dot(P.xz, float2(5.1, 4.3)) - t * (1.6 + 2.6 * speed)) + 0.5 * sin(P.y * 17.0 - dot(P.xz, float2(9.0, -7.0)) - t * 3.1);
    off += away * ((fold + 0.7) * hem * (0.008 + 0.022 * _KotdWind.x * gust + 0.026 * speed));
    off.y += 0.35 * length(off.xz) * hem;
    return TransformWorldToObject(P + off);
}
#endif
