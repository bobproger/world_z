"""Запись ассетов Flax Engine 1.13 (.flax, формат хранилища 9) без редактора.

Формат взят из исходников движка (коммит f0ff36d):
  Source/Engine/Content/Storage/FlaxStorage.cpp  - контейнер
  Source/Engine/Visject/Graph.h                  - граф материала, версия 7000
  Source/Engine/Content/Assets/Model*.cpp        - модель, заголовок 2, меш 2
  Source/Engine/Graphics/Textures/Types.h        - TextureHeader
Шейдер материала движок сам генерирует из графа при первой загрузке.
"""
from __future__ import annotations
import hashlib, os, struct
import numpy as np

U32 = 0xFFFFFFFF


def guid(key: str) -> str:
    """Постоянный идентификатор ассета из его пути: 32 шестнадцатеричных знака."""
    return hashlib.md5(key.encode()).hexdigest()


def guid_bytes(g: str) -> bytes:
    if not g:
        return bytes(16)
    return struct.pack('<4I', *(int(g[i:i + 8], 16) for i in range(0, 32, 8)))


def read_asset_id(path: str) -> str:
    """Идентификатор первого ассета хранилища (его мог назначить импортёр Flax)."""
    with open(path, 'rb') as f:
        head = f.read(44)
    return ''.join(f'{x:08x}' for x in struct.unpack('<4I', head[28:44]))


def _hash(g: str, version: int, custom_len: int) -> int:
    a, b, c, d = (int(g[i:i + 8], 16) for i in range(0, 32, 8))
    h = (a ^ b ^ c ^ d) & U32
    h = ((h * 397) & U32) ^ version
    return ((h * 397) & U32) ^ custom_len


def write_asset(path: str, asset_id: str, type_name: str, version: int, chunks: dict[int, bytes], custom: bytes = b'', metadata: bytes = b''):
    """Пишет хранилище с одним ассетом."""
    order = sorted(k for k, v in chunks.items() if v)
    name = type_name.encode('utf-16-le').ljust(128, b'\0')
    header_size = 4 + 4 + 16
    entries_size = 4 + (16 + 128 + 4)
    locations_size = 4 + (8 + 4) * len(order)
    asset_address = header_size + entries_size + locations_size
    asset_size = 16 + 128 + 4 + 64 + 4 + len(custom) + 4 + 4 + len(metadata) + 4
    address = asset_address + asset_size
    out = bytearray()
    out += struct.pack('<iI4i', 1180124739, 9, 0, 0, 0, 0)
    out += struct.pack('<i', 1) + guid_bytes(asset_id) + name + struct.pack('<I', asset_address)
    out += struct.pack('<i', len(order))
    for k in order:
        out += struct.pack('<IIi', address, len(chunks[k]), 0)
        address += len(chunks[k])
    assert len(out) == asset_address
    mapping = [order.index(i) if i in order else -1 for i in range(16)]
    out += guid_bytes(asset_id) + name + struct.pack('<I16i', version, *mapping)
    out += struct.pack('<i', len(custom)) + custom
    out += struct.pack('<I', _hash(asset_id, version, len(custom)))
    out += struct.pack('<i', len(metadata)) + metadata + struct.pack('<i', 0)
    for k in order:
        out += chunks[k]
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + '.tmp'
    with open(tmp, 'wb') as f:
        f.write(out)
    os.replace(tmp, path)


def wstr(s: str, lock: int) -> bytes:
    raw = np.frombuffer(s.encode('utf-16-le'), dtype=np.uint16) ^ np.uint16(lock & 0xFFFF)
    return struct.pack('<i', len(raw)) + raw.tobytes()


def astr(s: str, lock: int) -> bytes:
    raw = bytes((c ^ (lock & 0xFF)) for c in s.encode('ascii'))
    return struct.pack('<i', len(raw)) + raw


# ---------------------------------------------------------------- варианты

VT = {n: i for i, n in enumerate(
    'Null Void Bool Int Uint Int64 Uint64 Float Double Pointer String Object Structure Asset Blob Enum Float2 Float3 Float4 '
    'Color Guid BoundingBox BoundingSphere Quaternion Transform Rectangle Ray Matrix Array Dictionary ManagedObject Typename '
    'Int2 Int3 Int4 Int16 Uint16 Double2 Double3 Double4'.split())}


def vtype(name: str, type_name: str = '') -> bytes:
    return struct.pack('<Bi', VT[name], 0x7FFFFFFF) + astr(type_name, 77)


def variant(v) -> bytes:
    if v is None:
        return vtype('Null')
    if isinstance(v, bool):
        return vtype('Bool') + struct.pack('<?', v)
    if isinstance(v, int):
        return vtype('Int') + struct.pack('<i', v)
    if isinstance(v, float):
        return vtype('Float') + struct.pack('<f', v)
    if isinstance(v, str):
        return vtype('String') + wstr(v, -14)
    if isinstance(v, Guid):
        return vtype('Guid') + guid_bytes(v.id)
    if isinstance(v, RenderTarget):
        return vtype('Object', v.type_name) + bytes(16)
    if isinstance(v, Asset):
        return vtype('Asset', v.type_name) + guid_bytes(v.id)
    if isinstance(v, Color):
        return vtype('Color') + struct.pack('<4f', *v)
    if isinstance(v, tuple):
        return vtype({2: 'Float2', 3: 'Float3', 4: 'Float4'}[len(v)]) + struct.pack(f'<{len(v)}f', *v)
    raise TypeError(f'Неизвестный тип значения графа: {type(v)}')


class Guid:
    def __init__(self, id): self.id = id


class Asset:
    def __init__(self, id, type_name='FlaxEngine.Texture'): self.id, self.type_name = id, type_name


class RenderTarget(Asset):
    """Текстура, которую игра рисует сама: у параметра нет ассета, картинку назначает скрипт."""
    def __init__(self): super().__init__('0' * 32, 'FlaxEngine.GPUTexture')


class Color(tuple):
    pass


# ---------------------------------------------------------------- граф материала

DOMAIN = dict(Surface=0, PostProcess=1, Decal=2, GUI=3, Terrain=4, Particle=5, Deformable=6, VolumeParticle=7)
BLEND = dict(Opaque=0, Transparent=1, Additive=2, Multiply=3)
SHADING = dict(Unlit=0, Lit=1, Subsurface=2, Foliage=3)
FEATURE = dict(Wireframe=2, DisableDepthTest=4, DisableDepthWrite=8, InputWorldSpaceNormal=16, DitheredLODTransition=32, DisableFog=64,
               DisableReflections=128, DisableDistortion=256, PixelNormalOffsetRefraction=512, ScreenSpaceReflections=1024, GlobalIllumination=2048,
               DisableShadows=4096)
CULL = dict(Normal=0, Inverted=1, TwoSided=2)
ROOT_BOX = dict(Layer=0, Color=1, Mask=2, Emissive=3, Metalness=4, Specular=5, Roughness=6, AmbientOcclusion=7, Normal=8, Opacity=9, Refraction=10,
                PositionOffset=11, TessellationMultiplier=12, WorldDisplacement=13, SubsurfaceColor=14)
ROOT_TYPES = ['Void', 'Float3', 'Float', 'Float3', 'Float', 'Float', 'Float', 'Float', 'Float3', 'Float', 'Float', 'Float3', 'Float', 'Float3', 'Float3']


class Pin:
    """Выход узла."""
    def __init__(self, node, box): self.node, self.box = node, box


class _Node:
    def __init__(self, nid, group, tid, boxes, values):
        self.id, self.type, self.values = nid, group << 16 | tid, values
        self.boxes = {b: [t, []] for b, t in boxes.items()}


class Material:
    """Построитель графа. Формулы пишутся узлом Custom Code, текстуры и параметры подключаются входами."""

    def __init__(self, domain='Surface', blend='Opaque', shading='Lit', cull='Normal', features=(), mask_threshold=0.3, opacity_threshold=0.12,
                 decal_blend=0, transparent_lighting=0, postfx_location=0):
        self.info = (DOMAIN[domain], BLEND[blend], SHADING[shading], sum(FEATURE[f] for f in features), decal_blend, transparent_lighting,
                     postfx_location, CULL[cull], mask_threshold, opacity_threshold)
        self.nodes, self.params, self._pins, self._param_nodes = [], [], {}, {}
        self.root = self._add(1, 1, {i: t for i, t in enumerate(ROOT_TYPES)}, [])

    def _add(self, group, tid, boxes, values):
        n = _Node(len(self.nodes) + 1, group, tid, boxes, values)
        self.nodes.append(n)
        return n

    def _connect(self, src: Pin, node: _Node, box: int):
        src.node.boxes[src.box][1].append((node, box))
        node.boxes[box][1].append((src.node, src.box))

    def _single(self, key, group, tid, boxes, values, box=0):
        if key not in self._pins:
            self._pins[key] = self._add(group, tid, boxes, values)
        return Pin(self._pins[key], box)

    # --- источники
    def uv(self, channel=0): return self._single(('uv', channel), 5, 2, {0: 'Float2'}, [channel])
    def world_position(self): return self._single('wp', 1, 2, {0: 'Float3'}, [])
    def view_position(self): return self._single('cam', 1, 18, {0: 'Float3'}, [])
    def world_normal(self): return self._single('wn', 1, 4, {0: 'Float3'}, [])
    def object_position(self): return self._single('op', 1, 9, {0: 'Float3'}, [])
    def vertex_color(self): return self._single('vc', 1, 12, {i: 'Float4' if i == 0 else 'Float' for i in range(5)}, [])
    def instance_random(self): return self._single('rnd', 1, 19, {0: 'Float'}, [])
    def two_sided_sign(self): return self._single('tss', 1, 10, {0: 'Float'}, [])
    def time(self): return self._single('time', 7, 3, {0: 'Float', 1: 'Float'}, [])
    def screen_uv(self): return self._single('suv', 1, 6, {0: 'Float2', 1: 'Float2'}, [False], 1)
    def screen_size(self): return self._single('ssz', 1, 7, {0: 'Float2', 1: 'Float2'}, [False])

    def scene_texture(self, kind: int, uv: Pin | None = None):
        n = self._add(5, 6, {0: 'Float2', 1: 'Float4', 2: 'Float', 3: 'Float', 4: 'Float', 5: 'Float', 6: 'Object'}, [kind])
        if uv:
            self._connect(uv, n, 0)
        return Pin(n, 1)

    def const(self, v):
        """Число - узел Constant Float (нужен там, где движок ждёт именно скаляр), вектор - узел кода."""
        if isinstance(v, (tuple, list)):
            return self.code(f'Output0 = float4({",".join(repr(float(x)) for x in (list(v) + [0, 0, 0, 0])[:4])});', [])
        return Pin(self._add(2, 3, {0: 'Float'}, [float(v)]), 0)

    def param(self, name: str, value, public=True):
        """Параметр материала: число, вектор, Color, bool или Asset."""
        pid = guid('param:' + name)
        if name not in self._param_nodes:
            self.params.append((pid, name, public, value))
            if isinstance(value, Asset):
                boxes = {0: 'Float2', 1: 'Float4', 2: 'Float', 3: 'Float', 4: 'Float', 5: 'Float', 6: 'Object'}
            elif isinstance(value, bool):
                boxes = {0: 'Bool'}
            elif isinstance(value, float):
                boxes = {0: 'Float'}
            elif isinstance(value, int):
                boxes = {0: 'Int'}
            else:
                n = len(value)
                boxes = {0: {2: 'Float2', 3: 'Float3', 4: 'Float4'}[n], **{i + 1: 'Float' for i in range(n)}}
            self._param_nodes[name] = self._add(6, 1, boxes, [Guid(pid)])
        n = self._param_nodes[name]
        return Pin(n, 6 if isinstance(value, Asset) else 0)

    def sample(self, texture: Pin, uv: Pin | None = None, sampler='LinearWrap', level: Pin | None = None):
        """Выборка текстуры-параметра; возвращает цвет (у карты нормалей - распакованную нормаль)."""
        idx = ['LinearClamp', 'PointClamp', 'LinearWrap', 'PointWrap'].index(sampler)
        n = self._add(5, 9, {0: 'Object', 1: 'Float2', 2: 'Float', 3: 'Float2', 4: 'Float4', 5: 'Float', 6: 'Float', 7: 'Float', 8: 'Float'}, [idx, -1.0, 0])
        self._connect(texture, n, 0)
        if uv:
            self._connect(uv, n, 1)
        if level:
            self._connect(level, n, 2)
        return Pin(n, 4)

    def code(self, hlsl: str, inputs: list[Pin], outputs: int = 1):
        if len(inputs) > 8 or outputs > 4: raise ValueError('узел Custom Code принимает до 8 входов и 4 выходов')
        boxes = {i: 'Float4' for i in range(12)}
        n = self._add(1, 8, boxes, [hlsl, (300.0, 200.0)])
        for i, p in enumerate(inputs):
            self._connect(p, n, i)
        pins = [Pin(n, 8 + i) for i in range(outputs)]
        return pins[0] if outputs == 1 else pins

    def functions(self, hlsl: str):
        """Общие функции HLSL, доступные всем узлам Custom Code (узел Custom Global Code)."""
        self._add(1, 38, {}, [hlsl, True, 8, (300.0, 240.0)])

    def vs_to_ps(self, value: Pin):
        n = self._add(1, 20, {0: 'Float4', 1: 'Float4'}, [])
        self._connect(value, n, 0)
        return Pin(n, 1)

    def out(self, **pins):
        for name, p in pins.items():
            if p is not None:
                self._connect(p if isinstance(p, Pin) else self.const(p), self.root, ROOT_BOX[name])
        return self

    # --- запись
    def surface(self) -> bytes:
        o = bytearray(struct.pack('<iiii', 1963542358, 7000, len(self.nodes), len(self.params)))
        for n in self.nodes:
            o += struct.pack('<II', n.id, n.type)
        for pid, name, public, value in self.params:
            v = variant(value)
            t = v[:5 + 4 + struct.unpack('<i', v[5:9])[0]]
            o += t + guid_bytes(pid) + wstr(name, 97) + struct.pack('<?', public) + v + struct.pack('<i', 0)
        for n in self.nodes:
            o += struct.pack('<i', len(n.values))
            for v in n.values:
                o += variant(v)
            o += struct.pack('<H', len(n.boxes))
            for b, (t, links) in n.boxes.items():
                o += struct.pack('<B', b) + vtype(t) + struct.pack('<H', len(links))
                for other, ob in links:
                    o += struct.pack('<IB', other.id, ob)
            o += struct.pack('<i', 0)
        o += struct.pack('<i', 0) + b'\t'
        return bytes(o)

    def save(self, path: str, asset_id: str):
        d, b, s, feat, decal, tl, pp, cull, mt, ot = self.info
        # Версия на единицу меньше текущей (187): движок сгенерирует шейдер при загрузке, но не примет граф за старый.
        # При версии ниже 177 он вставляет узел пересчёта Specular: блики слабеют вдвое, а редактор 1.13 падает на висячих указателях.
        header = struct.pack('<i', 186)
        header += struct.pack('<BBBxIIBBBBffB3xi', d, b, s, 0, feat, decal, tl, pp, cull, mt, ot, 0, 15)
        write_asset(path, asset_id, 'FlaxEngine.Material', 20, {14: self.surface()}, header)


# ---------------------------------------------------------------- текстуры

PF = dict(RGBA8=28, RGBA8_sRGB=29, RGBA16F=10, RG16F=34, R8=61, RG8=49, RGBA32F=2, RG16=35)
TT = dict(Unknown=0, ColorRGB=1, ColorRGBA=2, NormalMap=3, GrayScale=4, HdrRGBA=5, HdrRGB=6)


def _mips(img: np.ndarray, srgb: bool):
    yield img
    f = img.astype(np.float32)
    if srgb:
        f[..., :3] = (f[..., :3] / 255.0) ** 2.2
    while max(f.shape[:2]) > 1:
        if f.shape[0] > 1:
            f = (f[0::2] + f[1::2]) * 0.5
        if f.shape[1] > 1:
            f = (f[:, 0::2] + f[:, 1::2]) * 0.5
        o = f.copy()
        if srgb:
            o[..., :3] = np.clip(o[..., :3], 0, 1) ** (1 / 2.2) * 255.0
        yield np.clip(np.rint(o), 0, 255).astype(np.uint8) if img.dtype == np.uint8 else o.astype(img.dtype)


def save_texture(path: str, asset_id: str, pixels: np.ndarray, fmt: str, kind='ColorRGBA', mips=True, never_stream=False, sprites=None, group=-1):
    """Несжатая текстура. Служебным текстурам движка сжатие не нужно; игровой контент сжимает импортёр Flax."""
    h, w = pixels.shape[:2]
    srgb = fmt.endswith('sRGB')
    levels = list(_mips(pixels, srgb)) if mips and (w & (w - 1)) == 0 and (h & (h - 1)) == 0 else [pixels]
    flags = (2 if srgb else 0) | (4 if never_stream else 0)
    custom = struct.pack('<iiiiiiBB10s', w, h, 1, len(levels), group, PF[fmt], TT[kind], flags, bytes(10))
    chunks = {i: m.tobytes() for i, m in enumerate(levels)}
    type_name = 'FlaxEngine.Texture'
    if sprites is not None:
        type_name = 'FlaxEngine.SpriteAtlas'
        s = bytearray(struct.pack('<ii', 1, len(sprites)))
        for name, (x, y, sw, sh) in sprites:
            s += struct.pack('<4f', x, y, sw, sh) + wstr(name, 49)
        chunks[15] = bytes(s)
    write_asset(path, asset_id, type_name, 4, chunks, custom)


def save_font(path: str, asset_id: str, ttf: bytes, hinting=0, flags=1, raster=0, msdf=32.0):
    write_asset(path, asset_id, 'FlaxEngine.FontAsset', 5, {0: ttf}, struct.pack('<BBBxf', hinting, flags, raster, msdf))


# ---------------------------------------------------------------- модели

def _r10(v: np.ndarray, w: np.ndarray) -> np.ndarray:
    q = np.clip(np.rint((v * 0.5 + 0.5) * 1023), 0, 1023).astype(np.uint32)
    return q[:, 0] | q[:, 1] << 10 | q[:, 2] << 20 | w.astype(np.uint32) << 30


class Mesh:
    def __init__(self, positions, normals, uvs, indices, tangents=None, slot=0, colors=None):
        self.p = np.asarray(positions, np.float32).reshape(-1, 3)
        self.n = np.asarray(normals, np.float32).reshape(-1, 3)
        self.uv = np.asarray(uvs, np.float32).reshape(-1, 2)
        self.i = np.asarray(indices, np.int64).reshape(-1)
        if tangents is None:
            up = np.where(np.abs(self.n[:, 1:2]) > 0.9, np.array([[1, 0, 0]], np.float32), np.array([[0, 1, 0]], np.float32))
            tangents = np.cross(up, self.n)
            tangents /= np.maximum(np.linalg.norm(tangents, axis=1, keepdims=True), 1e-6)
        self.t = np.asarray(tangents, np.float32).reshape(-1, 3)
        self.slot, self.c = slot, colors


def save_model(path: str, asset_id: str, lods: list[tuple[float, list[Mesh]]], materials: list[tuple[str, str]], min_screen=0.01):
    """materials: список (id материала, имя слота). lods: список (размер на экране, меши)."""
    h = bytearray(struct.pack('<Bfi', 2, min_screen, len(materials)))
    for mid, name in materials:
        h += guid_bytes(mid) + struct.pack('<B', 3) + wstr(name, 11)
    h += struct.pack('<B', len(lods))
    chunks = {}
    for li, (screen, meshes) in enumerate(lods):
        h += struct.pack('<fH', screen, len(meshes))
        body = bytearray(struct.pack('<B', 2))
        for m in meshes:
            lo, hi = m.p.min(0), m.p.max(0)
            c = (lo + hi) / 2
            r = float(np.linalg.norm(m.p - c, axis=1).max())
            h += struct.pack('<i3f3f3ffb', m.slot, *lo, *hi, *c, r, -1)
            n = len(m.p)
            body += struct.pack('<IIB', n, len(m.i) // 3, 3 if m.c is not None else 2)
            layouts = [[(1, 0, 6)], [(7, 1, 34), (3, 1, 24), (4, 1, 24)]]
            if m.c is not None:
                layouts.append([(2, 2, 28)])
            for lay in layouts:
                body += struct.pack('<i', len(lay))
                offset = 0
                for t, slot, fmt in lay:
                    body += struct.pack('<BBBBI', t, slot, offset, 0, fmt)
                    offset += {6: 12}.get(fmt, 4)
            body += m.p.tobytes()
            vb = np.zeros(n, dtype=[('uv', np.float16, 2), ('n', np.uint32), ('t', np.uint32)])
            vb['uv'], vb['n'], vb['t'] = m.uv, _r10(m.n, np.zeros(n)), _r10(m.t, np.zeros(n))
            body += vb.tobytes()
            if m.c is not None:
                body += np.asarray(m.c, np.uint8).reshape(-1, 4).tobytes()
            body += m.i.astype(np.uint16 if len(m.i) <= 0xFFFF else np.uint32).tobytes()
        chunks[li + 1] = bytes(body)
    chunks[0] = bytes(h)
    write_asset(path, asset_id, 'FlaxEngine.Model', 30, chunks)


def save_material_instance(path: str, asset_id: str, base_id: str, base: Material, overrides: dict):
    """Экземпляр материала: все параметры базового графа, переопределены только перечисленные."""
    known = {p[1] for p in base.params}
    unknown = set(overrides) - known
    if unknown:
        raise ValueError(f'{path}: у базового материала нет параметров {sorted(unknown)}')
    b = bytearray(guid_bytes(base_id))
    if base.params:
        b += struct.pack('<HH', 3, len(base.params))
    for pid, name, public, value in base.params:
        v = overrides.get(name, value)
        kind = 1 if isinstance(v, bool) else 2 if isinstance(v, int) else 3 if isinstance(v, float) else 7 if isinstance(v, Color) \
            else (9 if v.type_name.endswith('CubeTexture') else 8) if isinstance(v, Asset) else {2: 4, 3: 5, 4: 6}[len(v)]
        b += struct.pack('<B', kind) + guid_bytes(pid) + struct.pack('<??', public, name in overrides) + wstr(name, 10421) + struct.pack('<BH', 0, 0)
        b += struct.pack('<?', v) if kind == 1 else struct.pack('<i', v) if kind == 2 else struct.pack('<f', v) if kind == 3 \
            else guid_bytes(v.id) if isinstance(v, Asset) else struct.pack(f'<{len(v)}f', *v)
    write_asset(path, asset_id, 'FlaxEngine.MaterialInstance', 4, {0: bytes(b)})
