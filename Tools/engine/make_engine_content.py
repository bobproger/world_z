#!/usr/bin/env python3
"""Заменяет Git LFS-указатели служебного контента Flax Engine 1.13 самостоятельно сгенерированными ассетами.

Оригинальные файлы движка лежат в Git LFS и недоступны без учётной записи с LFS-трафиком. Всё, что нужно игре
(материалы по умолчанию, BRDF-таблица, таблицы SMAA, примитивы, шрифты), строится здесь заново. Значки редактора
намеренно упрощены: на собранную игру они не влияют.

Использование: make_engine_content.py <корень FlaxEngine> [--smaa <каталог Textures репозитория iryoku/smaa>] [--force]
"""
import argparse, os, re, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'flaxcontent'))
from flaxfile import *
import shapes as S

ap = argparse.ArgumentParser()
ap.add_argument('engine'); ap.add_argument('--smaa'); ap.add_argument('--force', action='store_true')
args = ap.parse_args()
ROOT = os.path.join(args.engine, 'Content')
IDS = {'Engine/DefaultDeformableMaterial': '639e12c042d34bae89dd8b817e1efc2d'}  # зашит в GPUDevice.cpp
written = skipped = 0


def aid(rel): return IDS.get(rel) or guid('flax:' + rel)


def target(rel):
    """Путь для записи либо None, если там уже настоящий файл."""
    global written, skipped
    path = os.path.join(ROOT, rel + '.flax')
    if os.path.exists(path) and not args.force:
        with open(path, 'rb') as f:
            head = f.read(16)
        if not head.startswith(b'version https:/'):
            skipped += 1
            return None
    written += 1
    return path


def mat(rel, m):
    p = target(rel)
    if p: m.save(p, aid(rel))


def tex(rel, px, fmt, **kw):
    p = target(rel)
    if p: save_texture(p, aid(rel), px, fmt, **kw)


def model(rel, mesh, material='Engine/DefaultMaterial'):
    p = target(rel)
    if p: save_model(p, aid(rel), [(1.0, [mesh])], [(aid(material), 'Material')])


def flat(rgba, n=4): return np.tile(np.array(rgba, np.uint8), (n, n, 1))


# --- материалы движка
for rel, dom in (('Engine/DefaultMaterial', 'Surface'), ('Engine/DefaultDeformableMaterial', 'Deformable'), ('Engine/DefaultTerrainMaterial', 'Terrain')):
    mat(rel, (m := Material(dom)).out(Color=m.const((0.5, 0.5, 0.5)), Roughness=0.6))
mat('Engine/WhiteMaterial', (m := Material()).out(Color=m.const((0.9, 0.9, 0.9)), Roughness=0.7))
mat('Engine/SingleColorMaterial', (m := Material(shading='Unlit')).out(Emissive=m.param('Color', Color((1.0, 1, 1, 1)))))

m = Material(shading='Unlit', cull='TwoSided', features=['DisableDepthWrite', 'DisableFog'])
cube = m.param('CubeTexture', Asset(aid('Editor/SimplySky'), 'FlaxEngine.CubeTexture'))
pano = m.param('PanoramicTexture', Asset(aid('Engine/Textures/BlackTexture')))
d, puv = m.code('''float3 dir = normalize(Input0.xyz - Input1.xyz);
float3 sn, cs; sincos(Input2.xyz * 0.01745329252, sn, cs);
dir = float3(dir.x * cs.y + dir.z * sn.y, dir.y, dir.z * cs.y - dir.x * sn.y);
Output0 = float4(dir, 0);
Output1 = float4(atan2(dir.z, dir.x) * 0.15915494 + 0.5, acos(clamp(dir.y, -1, 1)) * 0.31830989, 0, 0);''',
                [m.world_position(), m.view_position(), m.param('RotationEuler', (0.0, 0.0, 0.0))], 2)
c = m.code('Output0 = (Input2.x > 0.5 ? Input1 : Input0) * Input3;',
           [m.sample(cube, d), m.sample(pano, puv, level=m.const(0)), m.param('IsPanoramic', False), m.param('Color', Color((1.0, 1, 1, 1)))])
mat('Engine/SkyboxMaterial', m.out(Emissive=c))

m = Material('GUI', 'Transparent', 'Unlit')
o = m.code('''float2 p = Input0.xy * 2 - 1; float r = length(p); float inner = 1 - Input1.x;
float ring = step(1 - Input1.x * 0 - Input2.x, r) * step(r, 1);
float a = atan2(p.x, p.y) + Input3.x; a = abs(fmod(a + 18.849556, 6.2831853) - 3.14159265);
float sel = step(a, Input4.x);
Output0 = float4(lerp(Input6.rgb, Input5.rgb, sel), 1); Output1 = lerp(Input6.a, Input5.a, sel) * ring;''',
           [m.uv(), m.param('RadialMenu_EdgeOffset', 0.0), m.param('RadialMenu_Thickness', 0.5), m.param('RadialMenu_Rotation', 0.0),
            m.param('RadialMenu_Angle', 0.5), m.param('RadialMenu_SelectionColor', Color((1.0, 1, 1, 1))), m.param('RadialMenu_BackgroundColor', Color((0.2, 0.2, 0.2, 0.7)))], 2)
for n, v in (('RadialMenu_SegmentCount', 6), ('RadialMenu_HighlightColor', Color((1.0, 1, 1, 1))), ('RadialMenu_ForegroundColor', Color((1.0, 1, 1, 1)))):
    m.param(n, v)
mat('Engine/DefaultRadialMenu', m.out(Color=o[0], Opacity=o[1]))

# --- материалы редактора
def single(domain='Surface', blend='Opaque', shading='Unlit', color=(1.0, 0.5, 0.1, 1.0), **kw):
    m = Material(domain, blend, shading, **kw)
    c = m.param('Color', Color(color))
    return m.out(Emissive=c, Opacity=m.code('Output0 = Input0.a;', [c]) if blend != 'Opaque' else None)

D = 'Editor/DebugMaterials/'
mat(D + 'SingleColor/Surface', single())
mat(D + 'SingleColor/SurfaceAdditive', single(blend='Additive'))
mat(D + 'SingleColor/Terrain', single('Terrain'))
mat(D + 'SingleColor/Particle', single('Particle', 'Transparent'))
mat(D + 'SingleColor/Decal', (m := Material('Decal')).out(Color=m.param('Color', Color((1.0, 0, 0, 1))), Opacity=0.5))
mat(D + 'DDGIDebugProbes', single())
G = 'Editor/Gizmo/'
gizmo = single(color=(0.8, 0.8, 0.8, 1.0), features=['DisableDepthTest'])
wire = single(color=(1.0, 1.0, 1.0, 1.0), features=['Wireframe'])
mat(G + 'Material', gizmo); mat(G + 'MaterialWire', wire)


def inst(rel, base_rel, base, **over):
    p = target(rel)
    if p: save_material_instance(p, aid(rel), aid(base_rel), base, over)


for n, c in (('MaterialAxisX', (0.9, 0.1, 0.1, 1.0)), ('MaterialAxisY', (0.1, 0.8, 0.1, 1.0)), ('MaterialAxisZ', (0.1, 0.25, 0.95, 1.0)),
             ('MaterialAxisFocus', (1.0, 0.8, 0.05, 1.0)), ('MaterialSphere', (0.8, 0.8, 0.8, 1.0))):
    inst(G + n, G + 'Material', gizmo, Color=Color(c))
inst(G + 'MaterialWireFocus', G + 'MaterialWire', wire, Color=Color((1.0, 0.8, 0.0, 1.0)))
for n in ('Editor/Highlight Material', 'Editor/Wires Debug Material', G + 'FoliageBrushMaterial', G + 'VertexColorsPreviewMaterial'):
    mat(n, single(blend='Transparent', color=(0.1, 0.5, 1.0, 0.35), features=['Wireframe'] if 'Wires' in n else ()))
mat('Editor/Terrain/Highlight Terrain Material', single('Terrain', color=(0.1, 0.5, 1.0, 0.35)))
mat('Editor/Terrain/Circle Brush Material', single('Terrain', color=(0.1, 0.5, 1.0, 0.35)))
mat('Editor/Camera/M_Camera', (m := Material()).out(Color=m.const((0.05, 0.05, 0.06)), Roughness=0.5))

m = Material('PostProcess', shading='Unlit')
for n in ('OutlineColor0', 'OutlineColor1'): m.param(n, Color((1.0, 0.6, 0.1, 1)))
mat(G + 'SelectionOutlineMaterial', m.out(Emissive=m.scene_texture(0)))

m = Material('GUI', 'Transparent', 'Unlit')
font = m.param('Font', Asset(aid('Engine/Textures/WhiteTexture')))
s = m.sample(font, m.uv(), 'LinearClamp')
mat('Editor/DefaultFontMaterial', m.out(Color=m.vertex_color(), Opacity=m.code('Output0 = Input0.r * Input1.a;', [s, m.vertex_color()])))
m = Material('GUI', 'Opaque', 'Unlit')
mat('Editor/HSWheel', m.out(Color=m.code('float2 p = Input0.xy * 2 - 1; float h = atan2(p.y, p.x) * 0.15915494; float3 c = saturate(abs(frac(h + float3(0, 0.6667, 0.3333)) * 6 - 3) - 1); Output0 = float4(lerp(1, c, saturate(length(p))), 1);', [m.uv()])))
for n, dim in (('Editor/TexturePreviewMaterial', 'Texture'), ('Editor/IesProfilePreviewMaterial', 'Texture')):
    m = Material('GUI', 'Opaque', 'Unlit')
    t = m.param('Texture', Asset(aid('Engine/Textures/WhiteTexture')))
    c = m.code('Output0 = Input0 * Input1;', [m.sample(t, m.uv()), m.param('Mask', (1.0, 1.0, 1.0, 1.0))])
    m.param('PointSampler', False); m.param('Mip', -1.0)
    mat(n, m.out(Color=c))
m = Material('GUI', 'Opaque', 'Unlit')
t = m.param('CubeTexture', Asset(aid('Editor/SimplySky'), 'FlaxEngine.CubeTexture'))
u = m.code('float2 a = Input0.xy * float2(6.2831853, 3.14159265); Output0 = float4(cos(a.x) * sin(a.y), cos(a.y), sin(a.x) * sin(a.y), 0);', [m.uv()])
m.param('Mask', (1.0, 1.0, 1.0, 1.0)); m.param('PointSampler', False); m.param('Mip', -1.0)
mat('Editor/CubeTexturePreviewMaterial', m.out(Color=m.sample(t, u)))
for n in ('Editor/SpriteMaterial', 'Editor/Icons/IconsMaterial'):
    m = Material(blend='Transparent', shading='Unlit', cull='TwoSided')
    t = m.param('Image', Asset(aid('Engine/Textures/WhiteTexture')))
    s = m.sample(t, m.code('Output0 = float4(Input0.xy * Input1.xy + Input1.zw, 0, 0);', [m.uv(), m.param('ImageMAD', (1.0, 1.0, 0.0, 0.0))]))
    c = m.code('Output0 = Input0 * Input1; Output1 = Input0.a * Input1.a;', [s, m.param('Color', Color((1.0, 1, 1, 1)))], 2)
    mat(n, m.out(Emissive=c[0], Opacity=c[1]))
icons = m
for n in ('Particle Material Color', 'Particle Material Preview', 'Smoke Material'):
    mat('Editor/Particles/' + n, single('Particle', 'Transparent', color=(1.0, 1, 1, 0.5)))

# --- текстуры движка
T = 'Engine/Textures/'
tex(T + 'WhiteTexture', flat((255, 255, 255, 255)), 'RGBA8', never_stream=True)
tex(T + 'BlackTexture', flat((0, 0, 0, 255)), 'RGBA8', never_stream=True)
tex(T + 'GrayTexture', flat((128, 128, 128, 255)), 'RGBA8', never_stream=True)
tex(T + 'NormalTexture', flat((128, 128, 255, 255)), 'RGBA8', kind='NormalMap', never_stream=True)
tex(T + 'Tiles_N', flat((128, 128, 255, 255)), 'RGBA8', kind='NormalMap')
yy, xx = np.mgrid[0:256, 0:256]
chk = ((xx // 32 + yy // 32) % 2) * 60 + 120
tex(T + 'Tiles_M', np.dstack([chk, chk, chk, np.full_like(chk, 255)]).astype(np.uint8), 'RGBA8_sRGB')


def brdf_lut(w=128, h=32, samples=256):
    """Порт PreIntegratedGF::Generate из ReflectionsPass.cpp: оси - NoV и шероховатость."""
    i = np.arange(samples, dtype=np.uint32)
    e1 = i / samples
    r = i.copy()
    r = (r << 16) | (r >> 16)
    for sh, mk in ((8, 0x00FF00FF), (4, 0x0F0F0F0F), (2, 0x33333333), (1, 0x55555555)):
        r = ((r & mk) << sh) | ((r >> sh) & mk)
    e2 = r * 2.3283064365386963e-10
    out = np.zeros((h, w, 2))
    nov = ((np.arange(w) + 0.5) / w)[:, None]
    for y in range(h):
        rough = max((y + 0.5) / h, 0.04)
        m2 = rough ** 4
        ct = np.sqrt((1 - e2) / (1 + (m2 - 1) * e2)); st = np.sqrt(1 - ct * ct)
        hx, hz = st * np.cos(2 * np.pi * e1), ct
        vx = np.sqrt(1 - nov * nov)
        vh = vx * hx + nov * hz
        nol = np.clip(2 * vh * hz - nov, 0, 1); voh = np.clip(vh, 0, 1); noh = np.clip(hz, 0, 1)
        a = rough * rough
        vis = 0.5 / np.maximum(nol * (nov * (1 - a) + a) + nov * (nol * (1 - a) + a), 1e-9)
        g = np.where(nol > 0, nol * vis * 4 * voh / np.maximum(noh, 1e-9), 0)
        fc = (1 - voh) ** 5
        out[y, :, 0] = (g * (1 - fc)).mean(1); out[y, :, 1] = (g * fc).mean(1)
    return (np.clip(out, 0, 1) * 65535 + 0.5).astype(np.uint16)


tex(T + 'PreIntegratedGF', brdf_lut(), 'RG16', kind='HdrRGB', mips=False, never_stream=True)


def c_array(path, name):
    body = re.search(name + r'\[\]\s*=\s*\{(.*?)\};', open(path).read(), re.S).group(1)
    return np.array([int(x, 16) for x in re.findall(r'0x[0-9a-fA-F]+', body)], np.uint8)


if args.smaa:
    tex(T + 'SMAA_AreaTex', c_array(args.smaa + '/AreaTex.h', 'areaTexBytes').reshape(560, 160, 2), 'RG8', kind='Unknown', mips=False, never_stream=True)
    tex(T + 'SMAA_SearchTex', c_array(args.smaa + '/SearchTex.h', 'searchTexBytes').reshape(16, 64, 1), 'R8', kind='Unknown', mips=False, never_stream=True)
else:
    tex(T + 'SMAA_AreaTex', np.zeros((560, 160, 2), np.uint8), 'RG8', kind='Unknown', mips=False)
    tex(T + 'SMAA_SearchTex', np.zeros((16, 64, 1), np.uint8), 'R8', kind='Unknown', mips=False)

# Призрачные блики и грязь на линзе игра не использует: нейтральные текстуры
g = np.linspace(255, 180, 256)[None, :, None] * np.ones((4, 1, 4)); g[..., 3] = 255
tex(T + 'DefaultLensColor', g.astype(np.uint8), 'RGBA8_sRGB', mips=False)
tex(T + 'DefaultLensStarburst', flat((255, 255, 255, 255)), 'RGBA8_sRGB')
tex(T + 'DefaultLensDirt', flat((0, 0, 0, 255)), 'RGBA8_sRGB')
for n, sides in (('Circle', 0), ('Hexagon', 6), ('Octagon', 8), ('Cross', 4)):
    im = Image.new('L', (64, 64), 0); dr = ImageDraw.Draw(im)
    if sides: dr.regular_polygon((32, 32, 30), sides, fill=255)
    else: dr.ellipse((2, 2, 62, 62), fill=255)
    tex(T + 'Bokeh/' + n, np.array(im.convert('RGBA')), 'RGBA8')

FONT = '/usr/share/fonts/truetype/roboto/unhinted/RobotoTTF/Roboto-Regular.ttf'


def plate(text, n=128, size=28, bg=(43, 47, 56, 255)):
    im = Image.new('RGBA', (n, n), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    d.rounded_rectangle((2, 2, n - 3, n - 3), n // 8, fill=bg)
    f = ImageFont.truetype(FONT, size)
    d.text((n / 2, n / 2), text, font=f, anchor='mm', fill=(235, 238, 245, 255))
    return np.array(im)


for n in ('FlaxIcon', 'FlaxIconBlue', 'Logo', 'SplashScreenLogo'):
    tex(T + n, plate('Flax', 256, 72), 'RGBA8_sRGB', kind='ColorRGBA')
tex('Editor/EditorIcon', plate('Flax'), 'RGBA8_sRGB')
tex('Editor/Camera/T_Camera', flat((40, 40, 44, 255)), 'RGBA8_sRGB')
tex('Editor/Particles/Smoke Atlas', flat((255, 255, 255, 128)), 'RGBA8_sRGB')
tex('Editor/Particles/Smoke Atlas Normal', flat((128, 128, 255, 255)), 'RGBA8', kind='NormalMap')
for f in sorted(os.listdir(os.path.join(ROOT, 'Editor/Icons/Textures'))):
    n = f[:-5]
    tex('Editor/Icons/Textures/' + n, plate(n[:3]), 'RGBA8_sRGB')
    inst('Editor/Icons/' + n.replace('AudioListner', 'AudioListener'), 'Editor/Icons/IconsMaterial', icons, Image=Asset(aid('Editor/Icons/Textures/' + n)))

# Атлас значков редактора: имя спрайта = имя поля EditorIcons, размер - число в конце имени
fields = re.findall(r'public SpriteHandle (\w+);', open(os.path.join(args.engine, 'Source/Editor/EditorIcons.cs')).read())
W = 2048
atlas = Image.new('RGBA', (W, W), (0, 0, 0, 0)); sprites = []; x = y = row = 0
arrows = {'Right': 270, 'Left': 90, 'Down': 180, 'Up': 0}
for name in sorted(fields, key=lambda s: -int(re.search(r'\d+$', s).group())):
    s = int(re.search(r'\d+$', name).group())
    if x + s + 2 > W: x, y, row = 0, y + row + 2, 0
    base = re.sub(r'\d+$', '', name)
    im = Image.new('RGBA', (s * 4, s * 4), (0, 0, 0, 0)); d = ImageDraw.Draw(im); k = s * 4
    arrow = next((a for a in arrows if a in base), None)
    white = (235, 235, 235, 255)
    if 'Tick' in base: d.line([(k * .15, k * .5), (k * .4, k * .78), (k * .85, k * .2)], fill=white, width=max(2, k // 8))
    elif base in ('Cross',): d.line([(k * .2, k * .2), (k * .8, k * .8)], fill=white, width=k // 8); d.line([(k * .8, k * .2), (k * .2, k * .8)], fill=white, width=k // 8)
    elif base.startswith('Play'): d.polygon([(k * .25, k * .15), (k * .25, k * .85), (k * .85, k * .5)], fill=white)
    elif base.startswith('Stop'): d.rectangle((k * .2, k * .2, k * .8, k * .8), fill=white)
    elif base.startswith('Pause'): d.rectangle((k * .22, k * .2, k * .42, k * .8), fill=white); d.rectangle((k * .58, k * .2, k * .78, k * .8), fill=white)
    elif 'VisjectBoxOpen' in base: d.ellipse((k * .15, k * .15, k * .85, k * .85), outline=white, width=k // 8)
    elif 'VisjectBoxClosed' in base: d.ellipse((k * .15, k * .15, k * .85, k * .85), fill=white)
    elif base == 'AssetShadow': pass
    elif arrow: d.polygon([(k * .5, k * .2), (k * .15, k * .75), (k * .85, k * .75)], fill=white); im = im.rotate(arrows[arrow])
    else:
        d.rounded_rectangle((k * .06, k * .06, k * .94, k * .94), k // 8, outline=white, width=max(2, k // 24))
        d.text((k / 2, k / 2), base[:3], font=ImageFont.truetype(FONT, k // 3), anchor='mm', fill=white)
    atlas.paste(im.resize((s, s), Image.LANCZOS), (x, y)); sprites.append((name, (x / W, y / W, s / W, s / W)))
    x += s + 2; row = max(row, s)
tex('Editor/IconsAtlas', np.array(atlas), 'RGBA8_sRGB', kind='ColorRGBA', mips=False, never_stream=True, sprites=sprites)
tex('Editor/VisjectSurface', flat((40, 41, 45, 255), 64), 'RGBA8_sRGB')

# Кубическая карта неба предпросмотра
p = target('Editor/SimplySky')
if p:
    n = 32
    v, u = np.mgrid[0:n, 0:n]; a, b = (u + .5) / n * 2 - 1, (v + .5) / n * 2 - 1
    one = np.ones_like(a)
    dirs = [(one, -b, -a), (-one, -b, a), (a, one, b), (a, -one, -b), (a, -b, one), (-a, -b, -one)]
    faces = []
    for dx, dy, dz in dirs:
        t = np.clip(dy / np.sqrt(dx * dx + dy * dy + dz * dz) * .5 + .5, 0, 1)[..., None]
        faces.append((np.array([70, 72, 75]) * (1 - t) + np.array([120, 165, 220]) * t).astype(np.uint8))
    px = np.concatenate([np.dstack([f, np.full((n, n), 255, np.uint8)]).tobytes() and np.dstack([f, np.full((n, n), 255, np.uint8)])[None] for f in faces])
    custom = struct.pack('<iiiiiiBB10s', n, n, 1, 1, -1, PF['RGBA8_sRGB'], TT['ColorRGBA'], 3, bytes(10))
    write_asset(p, aid('Editor/SimplySky'), 'FlaxEngine.CubeTexture', 4, {0: px.tobytes()}, custom)

# --- модели
model('Engine/Models/Box', S.box(1.0)); model('Engine/Models/SimpleBox', S.box(1.0)); model('Engine/Models/Quad', S.quad(1.0))
model('Engine/Models/Sphere', S.sphere(50, 48, 24)); model('Engine/Models/SphereLowPoly', S.sphere(50, 12, 8))
P = 'Editor/Primitives/'
model(P + 'Cube', S.box(100)); model(P + 'Sphere', S.sphere(50)); model(P + 'Plane', S.quad(100, 'y')); model(P + 'Cylinder', S.cylinder())
model(P + 'Cone', S.cylinder(50, 100, 32, 0.01)); model(P + 'Capsule', S.capsule())
model('Editor/Camera/O_Camera', S.box(30), 'Editor/Camera/M_Camera')
model(G + 'TranslationAxis', S.merge(S.moved(S.cylinder(0.6, 40, 12), (0, 20, 0)), S.moved(S.cylinder(3, 10, 12, 0.01), (0, 45, 0))), G + 'Material')
model(G + 'ScaleAxis', S.merge(S.moved(S.cylinder(0.6, 40, 12), (0, 20, 0)), S.moved(S.box(5), (0, 42, 0))), G + 'Material')
model(G + 'RotationAxis', S.torus(50, 0.6), G + 'Material'); model(G + 'WireBox', S.box(100), G + 'MaterialWire')

# --- шрифты (Apache 2.0 и OFL из пакетов Ubuntu)
FT = '/usr/share/fonts/truetype/'
for rel, src in (('Roboto-Regular', FT + 'roboto/unhinted/RobotoTTF/Roboto-Regular.ttf'), ('Inconsolata-Regular', FT + 'inconsolata/Inconsolata.otf'),
                 ('NotoSansSC-Regular', FT + 'dejavu/DejaVuSans.ttf'), ('SegMDL2', FT + 'dejavu/DejaVuSans.ttf'), ('Segoe Media Center Regular', FT + 'dejavu/DejaVuSans.ttf')):
    p = target('Editor/Fonts/' + rel)
    if p: save_font(p, aid('Editor/Fonts/' + rel), open(src, 'rb').read())

# Примеры частиц редактора не нужны игре: указатели убираются, чтобы не засорять журнал ошибками загрузки
for f in ('Smoke', 'Sparks', 'Periodic Burst', 'Constant Burst', 'Ribbon Spiral'):
    p = os.path.join(ROOT, 'Editor/Particles', f + '.flax')
    if os.path.exists(p) and os.path.getsize(p) < 200: os.remove(p)

left = [os.path.relpath(os.path.join(d, f), ROOT) for d, _, fs in os.walk(ROOT) for f in fs if f.endswith('.flax') and not d.startswith(os.path.join(ROOT, 'Shaders'))
        and open(os.path.join(d, f), 'rb').read(8) == b'version ']
print(f'Записано {written}, пропущено настоящих {skipped}. Остались указателями: {left or "нет"}')
