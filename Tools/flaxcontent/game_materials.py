"""Материалы игры: собирает графы Visject и пишет их в Content/Materials. Запуск: game_materials.py <корень проекта>."""
import json, math, os, struct, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from flaxfile import *

ROOT = os.path.abspath(sys.argv[1]); OUT = os.path.join(ROOT, 'Content/Materials')


def save(name, m):
    os.makedirs(OUT, exist_ok=True)
    m.save(os.path.join(OUT, name + '.flax'), guid('Game/Materials/' + name))


def tex(name): return Asset(TEX[name])


# Идентификаторы текстур раздаёт импортёр Flax; берём их из уже импортированных ассетов.
class _Tex(dict):
    def __missing__(self, name):
        path = os.path.join(ROOT, 'Content/Game/Textures', name + '.flax')
        if not os.path.exists(path): raise SystemExit(f'Нет текстуры {path}: сначала Tools/editor.sh -shashki=textures')
        self[name] = read_asset_id(path); return self[name]


TEX = _Tex()
NOISE = lambda m: m.param('Noise', tex('Noise'))

m = Material()
save('Neutral', m.out(Color=m.param('Color', Color((0.5, 0.5, 0.5, 1.0))), Roughness=m.param('Roughness', 0.6), Metalness=m.param('Metalness', 0.0)))

# ---------------------------------------------------------------- автомобили
# Краска - диэлектрик. Второго слоя лака у стандартной модели Flax нет: гладкость задаёт лак, а широкий блик пигмента
# добавлен в цвет через угол зрения (сравнение с шаром на нейтральной сцене - Docs/Evidence).
m = Material()
uv, vc = m.uv(), m.vertex_color()
n1 = m.sample(NOISE(m), m.code('Output0 = float4(Input0.xy * 0.55, 0, 0);', [uv])); n2 = m.sample(NOISE(m), m.code('Output0 = float4(Input0.xy * 2.3 + 0.37, 0, 0);', [uv]))
base, rough, spec = m.code("""
float3 V = normalize(Input2.xyz - Input3.xyz); float ndv = saturate(dot(V, normalize(Input4.xyz)));
float dirt = saturate((0.62 - Input5.y) * 1.5) * saturate(Input0.r * 1.6 - 0.35) * Input6.x; dirt = saturate(dirt + Input6.x * 0.18 * saturate(Input1.g * 2.0 - 1.0));
float3 paint = Input7.rgb * lerp(0.62, 1.12, ndv * ndv) + Input7.rgb * Input6.y * pow(ndv, 6.0) * 0.35;
Output0 = float4(lerp(paint, float3(0.20, 0.185, 0.165), dirt), 1);
Output1 = lerp(Input6.z + 0.03 * Input1.b, 0.75, dirt);
Output2 = Input6.w * (1 - dirt * 0.6);""", [n1, n2, m.view_position(), m.world_position(), m.world_normal(), uv, m.param('Finish', (0.10, 0.6, 0.10, 0.8)), m.param('Color', Color((0.36, 0.012, 0.012, 1.0)))]  # Finish: грязь, металлик, шероховатость лака, сила отражения
, 3)
save('Paint', m.out(Color=base, Roughness=rough, Specular=spec, Metalness=0.0, AmbientOcclusion=m.code('Output0 = Input0.r;', [vc])))


def lamp(m):
    """Свечение ламп: uv.y детали хранит номер лампы, яркости приходят параметрами с состоянием машины."""
    a = m.param('Lamps A', (0.35, 0.0, 0.0, 0.0)); b = m.param('Lamps B', (0.0, 1.0, 0.25, 0.0))  # A: фары, стоп, левый, правый; B: задний ход, ДХО, габариты
    return m.code("""
int id = (int)round(Input0.y * 8.0); float3 e = 0;
if (id == 1) e = float3(1.0, 0.95, 0.86) * Input1.x * 9.0;
else if (id == 2) e = float3(1.0, 0.035, 0.02) * (Input1.y * 7.0 + Input2.z * 0.6);
else if (id == 3) e = float3(1.0, 0.36, 0.03) * Input1.z * 7.0;
else if (id == 4) e = float3(1.0, 0.36, 0.03) * Input1.w * 7.0;
else if (id == 5) e = float3(1.0, 0.97, 0.9) * Input2.x * 5.0;
else if (id == 6) e = float3(0.92, 0.96, 1.0) * Input2.y * 3.0;
else if (id == 7) e = float3(1.0, 0.03, 0.02) * (Input2.z * 1.6 + Input1.y * 2.5);
Output0 = float4(e, 1);""", [m.uv(), a, b])


m = Material(); vc = m.vertex_color()
save('Parts', m.out(Color=vc, Roughness=m.code('Output0 = Input0.a;', [vc]), Metalness=m.code('Output0 = Input0.x;', [m.uv()]), Emissive=lamp(m)))

m = Material(blend='Transparent', transparent_lighting=0, features=('DisableDepthWrite',)); glass = m.code("""
float3 V = normalize(Input0.xyz - Input1.xyz); float ndv = saturate(abs(dot(V, normalize(Input2.xyz)))); float f = 0.04 + 0.96 * pow(1 - ndv, 5.0);
Output0 = float4(0.012, 0.016, 0.015, 1); Output1 = saturate(Input3.x + f * 0.9);""", [m.view_position(), m.world_position(), m.world_normal(), m.param('Tint', 0.34)], 2)
save('Glass', m.out(Color=glass[0], Opacity=glass[1], Roughness=0.05, Specular=0.5, Metalness=0.0))

m = Material(blend='Transparent', features=('DisableDepthWrite',)); glass = m.code("""
float3 V = normalize(Input0.xyz - Input1.xyz); float ndv = saturate(abs(dot(V, normalize(Input2.xyz)))); Output0 = float4(0.05, 0.055, 0.06, 1); Output1 = saturate(0.06 + 0.8 * pow(1 - ndv, 4.0));""", [m.view_position(), m.world_position(), m.world_normal()], 2)
save('Lens', m.out(Color=glass[0], Opacity=glass[1], Roughness=0.04, Specular=0.5))

# дальние LOD: стекло непрозрачное, силуэт салона намечен градиентом по высоте
m = Material(); save('GlassFar', m.out(Color=(0.020, 0.024, 0.027), Roughness=0.07, Specular=0.5, Metalness=0.0))

m = Material(); idx = m.param('Plate', 0.0)
save('Plate', m.out(Color=m.sample(m.param('Image', tex('Plates')), m.code('float i = floor(Input1.x + 0.5); Output0 = float4((frac(i / 2.0) * 2 + Input0.x) / 2.0, (floor(i / 2.0) + Input0.y) / 8.0, 0, 0);', [m.uv(), idx])), Roughness=0.42))

m = Material(); uv = m.code('Output0 = float4(Input0.x * 16, Input0.y, 0, 0);', [m.uv()]); k = m.sample(m.param('Mask', tex('Tyre_Mask')), uv)
c, r = m.code('float worn = smoothstep(0.30, 0.36, Input1.y) * smoothstep(0.70, 0.64, Input1.y); Output0 = float4(lerp(0.020, 0.040, Input0.r) * lerp(1, 1.25, worn) * float3(1.0, 0.985, 0.96) * Input2.r / 0.028, 1); Output1 = lerp(0.72, 0.92, worn);', [k, m.uv(), m.vertex_color()], 2)
save('Tyre', m.out(Color=c, Roughness=r, Normal=m.sample(m.param('Bump', tex('Tyre_Normal')), uv), Specular=0.4))

m = Material(); vc = m.vertex_color(); save('Cabin', m.out(Color=vc, Roughness=m.code('Output0 = Input0.a;', [vc]), Normal=m.sample(m.param('Bump', tex('Leather_NormalDX')), m.uv()), Specular=0.35))
for name, image, gain in (('Cluster', 'Cluster', 1.1), ('Screen', 'Screen', 0.9)):
    m = Material(); t = m.sample(m.param('Image', tex(image)), m.uv(), 'LinearClamp'); save(name, m.out(Color=(0.01, 0.01, 0.012), Roughness=0.25, Emissive=m.code('Output0 = float4(Input0.rgb * Input1.x, 1);', [t, m.param('Glow', gain)])))
# зеркало: картинку пишет отдельная камера назад, по горизонтали отражена
m = Material(); t = m.sample(m.param('Image', tex('Noise')), m.code('Output0 = float4(1 - Input0.x, Input0.y, 0, 0);', [m.uv()]), 'LinearClamp')
save('Mirror', m.out(Color=(0.02, 0.02, 0.02), Roughness=0.08, Emissive=m.code('Output0 = float4(lerp(float3(0.10, 0.12, 0.14), Input0.rgb, Input1.x), 1);', [t, m.param('Live', 0.0)])))

# ---------------------------------------------------------------- небо
env = json.load(open(os.path.join(ROOT, 'ArtSource/build/environment.json')))
m = Material(shading='Unlit', cull='TwoSided', features=('DisableDepthWrite', 'DisableFog')); d = m.code("""
float3 d = normalize(Input0.xyz - Input1.xyz); float u = Input2.x + (atan2(d.x, d.z) - Input2.y) / 6.2831853; float v = acos(saturate(d.y)) / 1.5707963;
Output0 = float4(u, min(v, 0.996), 0, 0); Output1 = float4(d, 1);""", [m.world_position(), m.view_position(), m.param('Sun', (env['sun_u'], math.radians(env['sun_azimuth'])))], 2)
sky = m.sample(m.param('Image', tex('Sky')), d[0], 'LinearWrap', m.const(0.0))
save('Sky', m.out(Emissive=m.code('float h = saturate(1 - Input1.y * 30); Output0 = float4(lerp(Input0.rgb, Input3.rgb, h * h) * Input2.x, 1);', [sky, d[1], m.param('Brightness', env['peak']), m.param('Horizon', Color(tuple(h / env['peak'] for h in env['horizon']) + (1.0,)))])))
