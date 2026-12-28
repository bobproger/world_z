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
# Местные повреждения: до четырёх точек удара в мире (xyz) с глубиной вмятины в см (w). Вершины уходят к центру кузова, краска
# вокруг сдирается, стекло трескается. Материалы ...Hit получает только битая машина, остальным шейдер не дорожает.
def hits(m): return [m.param(f'Hit{i}', (0.0, 0.0, 0.0, 0.0)) for i in range(4)]


def dent(m):
    return m.code("""
float4 H[4] = { Input2, Input3, Input4, Input5 }; float3 o = 0; float3 inward = normalize(Input1.xyz + float3(0, 62, 0) - Input0.xyz);
for (int i = 0; i < 4; i++) { float3 q = Input0.xyz - H[i].xyz; float r = 38.0 + H[i].w * 2.6; float k = H[i].w * exp(-dot(q, q) / (r * r) * 2.2);
o += (inward * 0.8 + 0.35 * float3(sin(q.y * 0.31 + q.z * 0.17), sin(q.x * 0.27 + q.z * 0.23), sin(q.x * 0.19 + q.y * 0.29))) * k; }
Output0 = float4(o, 0);""", [m.world_position(), m.object_position()] + hits(m))


def scar(m, pattern):
    """Маска содранной краски 0..1 вокруг точек удара."""
    return m.code("""
float4 H[4] = { Input2, Input3, Input4, Input5 }; float s = 0;
for (int i = 0; i < 4; i++) { float3 q = Input0.xyz - H[i].xyz; float r = 16.0 + H[i].w * 2.4; s = max(s, saturate(H[i].w * 0.5) * exp(-dot(q, q) / (r * r) * 1.6)); }
Output0 = smoothstep(0.42, 0.60, s * 0.75 + (Input1.r - 0.5) * 0.9 * saturate(s * 4.0));""", [m.world_position(), pattern] + hits(m))



def paint(name, hit):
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
    # Зазор между панелями уже пикселя гаснет в цвет краски, а не рассыпается точками
    gap = m.code('float3 p = Input1.xyz; float px = max(length(ddx(p)), length(ddy(p))); Output0 = saturate(1 - Input0.a) * saturate(0.42 / max(px, 0.001) - 0.35); Output1 = lerp(Input0.r, 0.92, saturate(1 - Input0.a) * (1 - Output0));', [vc, m.world_position()], 2); gap, shade = gap
    base = m.code('Output0 = float4(Input0.rgb * lerp(1, 0.02, Input1.x), 1);', [base, gap]); spec = m.code('Output0 = Input0.x * (1 - 0.9 * Input1.x);', [spec, gap])
    if hit:
        k = scar(m, n2); base = m.code('Output0 = float4(lerp(Input0.rgb, lerp(float3(0.045, 0.044, 0.043), float3(0.20, 0.20, 0.20), step(0.55, Input2.g)), Input1.x), 1);', [base, k, n1]); rough = m.code('Output0 = lerp(Input0.x, 0.62, Input1.x);', [rough, k])
    save(name, m.out(Color=base, Roughness=rough, Specular=spec, Metalness=0.0, AmbientOcclusion=shade, **(dict(PositionOffset=dent(m)) if hit else {})))


paint('Paint', False)
paint('PaintHit', True)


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


def parts(name, hit):
    m = Material(); vc = m.vertex_color()
    save(name, m.out(Color=vc, Roughness=m.code('Output0 = Input0.a;', [vc]), Metalness=m.code('Output0 = Input0.x;', [m.uv()]), Emissive=lamp(m), **(dict(PositionOffset=dent(m)) if hit else {})))


parts('Parts', False)
parts('PartsHit', True)


def glazing(name, hit):
    m = Material(blend='Transparent', transparent_lighting=0, features=('DisableDepthWrite',)); glass = m.code("""
    float3 V = normalize(Input0.xyz - Input1.xyz); float ndv = saturate(abs(dot(V, normalize(Input2.xyz)))); float f = 0.04 + 0.96 * pow(1 - ndv, 5.0);
    Output0 = float4(0.012, 0.016, 0.015, 1); Output1 = saturate(Input3.x + f * 0.9);""", [m.view_position(), m.world_position(), m.world_normal(), m.param('Tint', 0.34)], 2)
    if hit:  # трещины: радиальные лучи и кольца вокруг точки удара, стекло мутнеет
        glass = m.code("""
float4 H[4] = { Input3, Input4, Input5, Input6 }; float c = 0;
for (int i = 0; i < 4; i++) { float3 q = Input2.xyz - H[i].xyz; float d = length(q); float near = saturate(H[i].w * 0.12) * saturate(1.25 - d / 85.0); float a = atan2(q.y, abs(q.x) + abs(q.z)) + sin(d * 0.11) * 0.12;
float ray = 1 - saturate(abs(frac(a * 3.8) - 0.5) * (6.0 + d * 0.22)); float ring = 1 - saturate(abs(frac(d * 0.045 + sin(a * 9.0) * 0.11) - 0.5) * 11.0); c = max(c, near * (max(ray, ring) * 0.75 + 0.10)); }
Output0 = float4(lerp(Input0.rgb, 0.55, c), 1); Output1 = lerp(Input1.x, 0.9, c);""", [glass[0], glass[1], m.world_position()] + hits(m), 2)
    save(name, m.out(Color=glass[0], Opacity=glass[1], Roughness=0.05, Specular=0.5, Metalness=0.0, **(dict(PositionOffset=dent(m)) if hit else {})))


glazing('Glass', False)
glazing('GlassHit', True)

m = Material(blend='Transparent', features=('DisableDepthWrite',)); glass = m.code("""
float3 V = normalize(Input0.xyz - Input1.xyz); float ndv = saturate(abs(dot(V, normalize(Input2.xyz)))); Output0 = float4(0.05, 0.055, 0.06, 1); Output1 = saturate(0.06 + 0.8 * pow(1 - ndv, 4.0));""", [m.view_position(), m.world_position(), m.world_normal()], 2)
save('Lens', m.out(Color=glass[0], Opacity=glass[1], Roughness=0.04, Specular=0.5))

# дальние LOD: стекло непрозрачное, силуэт салона намечен градиентом по высоте
m = Material(); save('GlassFar', m.out(Color=(0.020, 0.024, 0.027), Roughness=0.07, Specular=0.5, Metalness=0.0))

for name, hit in (('Plate', False), ('PlateHit', True)):
    m = Material(); idx = m.param('Plate', 0.0)
    save(name, m.out(Color=m.sample(m.param('Image', tex('Plates')), m.code('float i = floor(Input1.x + 0.5); Output0 = float4((frac(i / 2.0) * 2 + Input0.x) / 2.0, (floor(i / 2.0) + Input0.y) / 8.0, 0, 0);', [m.uv(), idx])), Roughness=0.42, **(dict(PositionOffset=dent(m)) if hit else {})))

m = Material(); uv = m.code('Output0 = float4(Input0.x * 16, Input0.y, 0, 0);', [m.uv()]); k = m.sample(m.param('Mask', tex('Tyre_Mask')), uv)
c, r = m.code('float worn = smoothstep(0.30, 0.36, Input1.y) * smoothstep(0.70, 0.64, Input1.y); Output0 = float4(lerp(0.020, 0.040, Input0.r) * lerp(1, 1.25, worn) * float3(1.0, 0.985, 0.96) * Input2.r / 0.028, 1); Output1 = lerp(0.72, 0.92, worn);', [k, m.uv(), m.vertex_color()], 2)
save('Tyre', m.out(Color=c, Roughness=r, Normal=m.sample(m.param('Bump', tex('Tyre_Normal')), uv), Specular=0.4))

m = Material(); vc = m.vertex_color(); save('Cabin', m.out(Color=vc, Roughness=m.code('Output0 = Input0.a;', [vc]), Normal=m.sample(m.param('Bump', tex('Leather_NormalDX')), m.uv()), Specular=0.35))
for name, image, gain in (('Cluster', 'Cluster', 1.1), ('Screen', 'Screen', 0.9)):
    m = Material(); t = m.sample(m.param('Image', tex(image)), m.uv(), 'LinearClamp'); save(name, m.out(Color=(0.01, 0.01, 0.012), Roughness=0.25, Emissive=m.code('Output0 = float4(Input0.rgb * Input1.x, 1);', [t, m.param('Glow', gain)])))
# зеркало: картинку пишет отдельная камера назад, по горизонтали отражена
m = Material(); live = m.param('Live', 0.0); t = m.sample(m.param('Image', RenderTarget()), m.code('Output0 = float4(1 - Input0.x, Input0.y, 0, 0);', [m.uv()]), 'LinearClamp')
save('Mirror', m.out(Color=m.code('Output0 = float4(float3(0.55, 0.60, 0.66) * (1 - Input0.x), 1);', [live]), Roughness=0.05, Metalness=m.code('Output0 = 1 - Input0.x;', [live]), Specular=0.0, Emissive=m.code('Output0 = float4(Input0.rgb * Input1.x, 1);', [t, live])))

# Контактная тень под днищем: солнечная тень её не заменяет на низком качестве и вдали
m = Material(shading='Unlit', blend='Transparent', features=('DisableDepthWrite',))
save('Contact', m.out(Emissive=(0.0, 0.0, 0.0), Opacity=m.code('float2 p = abs(Input0.xy * 2 - 1); float2 q = max(p - float2(0.42, 0.62), 0) / float2(0.58, 0.38); float d = length(q); float e = saturate(1 - d); Output0 = e * e * (3 - 2 * e) * Input1.x;', [m.uv(), m.param('Strength', 0.62)])))

# Частицы: четырёхугольник лицом к камере. Дым и пыль - мягкое пятно с шумом, искра - вытянутая яркая черта
m = Material(shading='Lit', blend='Transparent', cull='TwoSided', transparent_lighting=0, features=('DisableDepthWrite',)); uv = m.uv()
n = m.sample(NOISE(m), m.code('Output0 = float4(Input0.xy * 0.42 + frac(Input1.x * float2(7.13, 3.71)), 0, 0);', [uv, m.param('Seed', 0.0)]))
save('Puff', m.out(Color=m.param('Color', Color((0.45, 0.44, 0.42, 1.0))), Roughness=1.0, Specular=0.0, Opacity=m.code('float d = length(Input0.xy * 2 - 1); float a = saturate(1 - d); a = a * a * (3 - 2 * a); Output0 = saturate(a * (0.35 + 1.1 * Input1.r)) * Input2.x;', [uv, n, m.param('Alpha', 0.4)])))
m = Material(shading='Unlit', blend='Additive', cull='TwoSided', features=('DisableDepthWrite', 'DisableFog'))
save('Spark', m.out(Emissive=m.code('float2 p = Input0.xy * 2 - 1; float a = saturate(1 - abs(p.x)); a *= a; a *= saturate(1 - abs(p.y)); Output0 = float4(float3(1.0, 0.55, 0.18) * a * Input1.x, 1);', [m.uv(), m.param('Glow', 14.0)]), Opacity=1.0))

# ---------------------------------------------------------------- улица
for d in ('new', 'old', 'biz'):
    m = Material(); uv, vc = m.uv(), m.vertex_color(); k = m.sample(m.param('Surface', tex(f'Facade_{d}_m')), uv)
    save('Facade_' + d, m.out(Color=m.code('Output0 = float4(Input0.rgb * Input1.rgb, 1);', [m.sample(m.param('Image', tex(f'Facade_{d}_c')), uv), vc]), Normal=m.sample(m.param('Bump', tex(f'Facade_{d}_n')), uv),
                             AmbientOcclusion=m.code('Output0 = Input0.r;', [k]), Roughness=m.code('Output0 = Input0.g;', [k]), Metalness=m.code('Output0 = Input0.b;', [k])))

# Полотно: UV в метрах от оси дороги. Мелкая текстура повторяется, крупная маска сегмента несёт заплаты, трещины и износ,
# разметка считается формулой со сглаживанием по производным - резкая вблизи и без ряби вдали.
ASPHALT = '''
float3 a = Input0.rgb, b = Input1.rgb; float dist = length(Input3.xyz - Input4.xyz); float far = saturate(dist / 4500.0);
float3 c = lerp(a, a * 0.45 + b * 0.55, 0.35 + 0.65 * far);
'''
for v in range(3):
    m = Material(); uv = m.uv(); a = m.param('Asphalt', tex('Asphalt')); big = m.code('Output0 = float4(Input0.y * 0.163 + 0.31, Input0.x * 0.171, 0, 0);', [uv]); fine = m.code('Output0 = float4(Input0.xy / 1.8, 0, 0);', [uv])
    k = m.sample(m.param('Mask', tex(f'RoadMask{v}')), m.code('Output0 = float4((Input0.x + 8.0) / 17.5, (Input0.y + 75.0) / 150.0, 0, 0);', [uv]), 'LinearClamp')
    c, r, paint = m.code(ASPHALT + '''
float x = Input5.x, z = Input5.y; float2 w = max(fwidth(Input5.xy), 0.0005);
c *= saturate(0.55 + Input2.r * 0.9);                                                     // тон заплат и полос укладки
float lane = frac((x + 7.0) / 3.5) - 0.5; float rut = exp(-pow((abs(lane) * 3.5 - 0.78) / 0.34, 2.0)) * step(abs(x), 7.0); c *= 1 - 0.13 * rut;
float dirt = saturate((abs(x + 0.75) - 7.6) * 0.8); c = lerp(c, c * float3(1.22, 1.17, 1.08), dirt);  // пыль у обочин
c *= 1 - 0.72 * Input2.g;
#define BAND(p, h, f) saturate((h + 0.5 * f - abs(p)) / f) * saturate(2.0 * h / f)
float edge = max(BAND(abs(x) - 7.0, 0.075, w.x), 0.0); float dash = 0; float zz = frac(z / 10.0) * 10.0;
float cut = saturate((1.25 + 0.5 * w.y - abs(zz - 5.0)) / w.y); cut = lerp(cut, 0.25, saturate((w.y - 3.0) / 5.0));
dash = max(max(BAND(x - 3.5, 0.06, w.x), BAND(x + 3.5, 0.06, w.x)), BAND(x, 0.06, w.x)) * cut;
float wear = saturate((a.g * 5.6 - 0.30) * 1.4); float keep = saturate(1.15 - Input2.b * 1.1 - (1 - wear) * 0.42 * (1 - far)); float p = saturate(max(edge * 0.95, dash)) * keep;
c = lerp(c, float3(0.60, 0.60, 0.575), p);
Output0 = float4(c, 1); Output1 = lerp(0.86 - 0.20 * rut - 0.28 * Input2.g + 0.05 * far, 0.62, p); Output2 = p;''',
        [m.sample(a, fine), m.sample(a, big), k, m.view_position(), m.world_position(), uv], 3)
    n = m.code('float t = saturate(1 - length(Input1.xyz - Input2.xyz) / 2600.0); Output0 = float4(normalize(lerp(float3(0, 0, 1), Input0.xyz, t * (1 - 0.6 * Input3.x))), 1);', [m.sample(m.param('Bump', tex('Asphalt_Normal')), fine), m.view_position(), m.world_position(), paint])
    save(f'Road{v}', m.out(Color=c, Roughness=r, Normal=n, Specular=0.35, Metalness=0.0))


def ground(name, base, scale, second, code, rough, spec=0.35, bump=1.0, inputs=lambda m: []):
    m = Material(); uv = m.uv(); a = m.param('Image', tex(base)); f = m.code(f'Output0 = float4(Input0.xy * {scale}, 0, 0);', [uv]); far = m.code(f'Output0 = float4(Input0.yx * {second} + 0.4, 0, 0);', [uv])
    c = m.code(ASPHALT.replace('0.35 + 0.65', '0.25 + 0.5') + code + ' Output0 = float4(c * Input6.rgb, 1);', [m.sample(a, f), m.sample(a, far), m.sample(NOISE(m), m.code('Output0 = float4(Input0.xy * 0.031, 0, 0);', [uv])), m.view_position(), m.world_position(), uv, m.vertex_color()])
    n = m.code(f'float t = saturate(1 - length(Input1.xyz - Input2.xyz) / 2600.0) * {bump}; Output0 = float4(normalize(lerp(float3(0, 0, 1), Input0.xyz, t)), 1);', [m.sample(m.param('Bump', tex(base + '_Normal')), f), m.view_position(), m.world_position()]); save(name, m.out(Color=c, Roughness=rough, Specular=spec, Normal=n, Metalness=0.0))


ground('SideRoad', 'Asphalt', 0.55, 0.17, 'c *= 0.80 + 0.45 * Input2.r;', 0.88)
ground('Grass', 'Grass', 0.42, 0.11, 'c *= 0.62 + 0.75 * Input2.r; c = lerp(c, float3(0.115, 0.092, 0.062), saturate((Input2.g - 0.66) * 4.0) * 0.7);', 0.92, 0.2)
ground('Paving', 'Paving', 0.50, 0.13, 'c *= 0.72 + 0.50 * Input2.r;', 0.82)
ground('Kerb', 'Concrete', 0.9, 0.21, '''float period = Input6.a * 10.0; float g = abs(frac(Input5.y / max(period, 0.01) + 0.5) - 0.5) * period; float gw = max(fwidth(Input5.y), 0.0005);
float joint = saturate((0.008 + 0.5 * gw - g) / gw) * saturate(0.016 / gw); c *= 1 - 0.65 * joint; c *= 0.70 + 0.55 * Input2.r; c *= 1 - 0.30 * saturate(Input2.g * 2.2 - 1.0);''', 0.86)

m = Material(); vc = m.vertex_color(); save('Signs', m.out(Color=m.code('Output0 = float4(Input0.rgb * Input1.rgb, 1);', [m.sample(m.param('Image', tex('Signs')), m.uv()), vc]), Roughness=m.code('Output0 = Input0.a;', [vc]), Specular=0.4, Metalness=0.0))

# Листва: маска вместо смешивания, нормали кроны развёрнуты от её центра, просвет даёт модель Foliage, качание - в вершинном шейдере
m = Material(shading='Foliage', cull='TwoSided', mask_threshold=0.42); vc = m.vertex_color(); t = m.sample(m.param('Image', tex('Foliage')), m.uv())
c, sub, r = m.code('''float leaf = max(step(Input2.x, 0.5), step(0.6667, Input2.y)); float3 c = Input0.rgb * Input1.rgb * lerp(1, float3(1.16, 1.10, 1.02), leaf); Output0 = float4(c, 1);
Output1 = float4(c * leaf * float3(1.0, 1.0, 0.55) * 0.50, 1); Output2 = lerp(0.92, 0.62, leaf);''', [t, vc, m.uv()], 3)
wind = m.code('''float3 p = Input0.xyz; float t = Input1.x; float gust = sin(t * 0.9 + p.z * 0.0021 + p.x * 0.0013) * 0.6 + sin(t * 2.3 + p.z * 0.011) * 0.4; float leaf = sin(t * 6.1 + p.x * 0.09 + p.y * 0.07 + p.z * 0.11);
Output0 = float4(Input2.a * float3(gust * 4.2 + leaf * 1.3, leaf * 1.1, gust * 2.8), 0);''', [m.world_position(), m.time(), vc])
save('Foliage', m.out(Color=c, SubsurfaceColor=sub, Mask=m.code('''float2 px = Input1.xy * float2(2048, 1536); float mip = max(0, 0.5 * log2(max(dot(ddx(px), ddx(px)), dot(ddy(px), ddy(px))))); // импортёр на Linux не умеет сохранять покрытие в мипах
float3 g = normalize(cross(ddx(Input2.xyz), ddy(Input2.xyz))); float face = abs(dot(g, normalize(Input3.xyz - Input2.xyz))); // карточка ребром к камере исчезает, а не торчит щепкой
float a = Input0.a * (1 + mip * 0.12) * lerp(1, saturate((face - 0.10) * 4.0), max(step(Input1.x, 0.5), step(0.6667, Input1.y))); Output0 = saturate((a - 0.45) / max(fwidth(a), 0.0001) + 0.5);''', [t, m.uv(), m.world_position(), m.view_position()]), Roughness=r, Specular=0.25, PositionOffset=wind, AmbientOcclusion=m.code('Output0 = saturate(Input0.r);', [vc])))

# Силуэт центра на горизонте: тон - дальность ряда, выше - светлее дымки меньше
env = json.load(open(os.path.join(ROOT, 'ArtSource/build/environment.json')))
m = Material(shading='Unlit', features=('DisableFog',)); c = m.code('''float3 haze = Input2.rgb; float3 wall = lerp(float3(0.36, 0.40, 0.46), float3(0.50, 0.49, 0.47), Input0.b); float2 g = frac(Input1.xy); float2 f = fwidth(Input1.xy);
float win = step(0.22, g.x) * step(g.x, 0.80) * step(0.25, g.y) * step(g.y, 0.85); win = lerp(win, 0.35, saturate(max(f.x, f.y) * 1.6)); wall *= 1 - 0.30 * win;
float h = lerp(0.90, 0.46, saturate(Input0.g * 1.7)); h = lerp(h, 0.90, Input0.r * 0.75); Output0 = float4(lerp(wall * Input3.x, haze, h), 1);''', [m.vertex_color(), m.uv(), m.param('Horizon', Color(tuple(env['horizon']) + (1.0,))), m.param('Light', 0.85)])
save('Skyline', m.out(Emissive=c))

# ---------------------------------------------------------------- небо
env = json.load(open(os.path.join(ROOT, 'ArtSource/build/environment.json')))
m = Material(shading='Unlit', cull='TwoSided', features=('DisableDepthWrite', 'DisableFog')); d = m.code("""
float3 d = normalize(Input0.xyz - Input1.xyz); float u = Input2.x + (atan2(d.x, d.z) - Input2.y) / 6.2831853; float v = acos(saturate(d.y)) / 1.5707963;
Output0 = float4(u, min(v, 0.996), 0, 0); Output1 = float4(d, 1);""", [m.world_position(), m.view_position(), m.param('Sun', (env['sun_u'], math.radians(env['sun_azimuth'])))], 2)
sky = m.sample(m.param('Image', tex('Sky')), d[0], 'LinearWrap', m.const(0.0))
save('Sky', m.out(Emissive=m.code('float h = saturate(1 - Input1.y * 30); Output0 = float4(lerp(Input0.rgb, Input3.rgb, h * h) * Input2.x, 1);', [sky, d[1], m.param('Brightness', env['peak']), m.param('Horizon', Color(tuple(h / env['peak'] for h in env['horizon']) + (1.0,)))])))
