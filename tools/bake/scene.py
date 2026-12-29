"""Сцена для трассировки света: вся неподвижная геометрия и экземпляры. scene.py <.cache/v3> <world.json>"""
import json, math, os, struct, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

ALB = dict(plaster=(.44, .38, .30), plinth=(.22, .20, .18), concrete=(.26, .25, .235), painted=(.16, .18, .16), rust=(.09, .05, .035), interior=(.3, .28, .23), asphalt=(.085, .083, .080), crack=(.06, .055, .05), soil=(.055, .062, .030),
           curb=(.24, .23, .21), brick=(.22, .09, .05), glass_window=(.05, .055, .06), glass_car=(.03, .03, .03), wire=(.02, .02, .02), paper=(.6, .6, .55), signs=(.4, .4, .4), lamp_on=(.7, .7, .7), tyre=(.02, .02, .02),
           bark_rough=(.10, .08, .06), bark_smooth=(.17, .16, .14), bark_birch=(.42, .40, .36), bark_brown=(.075, .062, .05), grass=(.05, .08, .02))
LEAF = {'linden': (.056, .087, .029), 'poplar': (.056, .083, .032), 'maple': (.064, .098, .030), 'birch': (.068, .096, .036), 'shrub': (.050, .077, .028)}
ORDER = ['linden', 'poplar', 'maple', 'birch', 'shrub']
# Варианты пород: каждый экземпляр получает свой по месту, чтобы одинаковые деревья не стояли рядом.
SPLIT = {'linden_a': ['linden_a', 'linden_c'], 'linden_b': ['linden_b'], 'maple_a': ['maple_a', 'maple_b'], 'birch_a': ['birch_a', 'birch_b'], 'poplar_a': ['poplar_a', 'poplar_b'], 'sapling': ['sapling'],
         'bush_a': ['bush_aa', 'bush_ab', 'bush_ac'], 'bush_b': ['bush_ba', 'bush_bb']}


def geo(d, name):
    """Части распакованной модели: узел, материал, массивы вершин."""
    raw = np.fromfile(f'{d}/geo/{name}.bin', 'u1'); out = []
    for p in json.load(open(f'{d}/geo/{name}.json')):
        n, o = p['verts'], p['off']
        a = lambda s, k: raw[o[s]:o[s] + n * k * 4].view('<f4').reshape(n, k) if s in o else None
        out.append(dict(node=p['node'], mat=p['mat'], v=a('POSITION', 3), n=a('NORMAL', 3), uv=a('TEXCOORD_0', 2), uv1=a('TEXCOORD_1', 2), paint=a('_PAINT', 4), tint=a('_TINT', 4), i=raw[o['I']:o['I'] + p['indices'] * 4].view('<u4').reshape(-1, 3)))
    return out


def matrix(q):
    """Экземпляр (x, y, z, yaw, масштаб, наклон x, наклон z): порядок поворотов YXZ, как в three.js."""
    x, y, z, yaw, s, tx, tz = q[:7]
    cx, sx, cy, sy, cz, sz = math.cos(tx), math.sin(tx), math.cos(yaw), math.sin(yaw), math.cos(tz), math.sin(tz)
    R = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]]) @ np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]]) @ np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    M = np.eye(4); M[:3, :3] = R * s; M[:3, 3] = x, y, z
    return M


def base(node):
    return not node.startswith(('far_', 'mirror_', 'sun_', 'whole_', 'lod1', 'lod2', 'lod3'))


def leaf_mesh(t, outl, rich=None):
    """Листья дерева треугольниками: контур из восьми точек, половинки сложены вдоль жилки. Возвращает вершины, uv, нормали половин, индексы, номер листа."""
    p, d, n, s, c = t['leaf_p'], t['leaf_d'], t['leaf_n'], t['leaf_s'], t['leaf_cell'].astype(int)
    O = outl[c].copy()                                             # [листьев, 8, 2] в долях ячейки, y вниз
    b, tip = O[:, 0], O[:, 4]
    H = b[:, 1] - tip[:, 1]
    X = (O[..., 0] - b[:, None, 0]) / H[:, None]; Y = (b[:, None, 1] - O[..., 1]) / H[:, None]
    lat = np.cross(d, n)
    fold = .30
    curl = .16
    P = p[:, None] + (d[:, None] * Y[..., None] + lat[:, None] * X[..., None] + n[:, None] * (np.abs(X) * fold - curl * Y ** 2)[..., None]) * s[:, None, None]
    return P, O


TRI = np.array([[0, 1, 2], [0, 2, 4], [2, 3, 4], [0, 6, 7], [0, 4, 6], [4, 5, 6]])


def plants(w):
    """Экземпляры растений: (вариант, матрица, исходная строка, вид)."""
    out = []
    for k, v in w['instances'].items():
        if k not in SPLIT:
            continue
        for i, q in enumerate(np.array(v).reshape(-1, 8)):
            var = SPLIT[k]; h = int(abs(math.sin(q[0] * 12.9898 + q[2] * 78.233)) * 43758.5453)
            out.append((var[h % len(var)], matrix(q), q, k))
    return out


def main(d, wj):
    w = json.load(open(wj))
    names = list(ALB) + ['car'] + ['leaf_' + k for k in ORDER]
    mats = np.zeros((len(names), 8), '<f4')
    for i, n in enumerate(names):
        mats[i, :3] = LEAF[n[5:]] if n.startswith('leaf_') else ALB.get(n, (.12, .12, .12))
        if n.startswith('leaf_'):
            mats[i, 3:6] = np.array(LEAF[n[5:]]) * [1.0, 1.15, .70]  # просвет желтее отражённого света
    mid = lambda n: names.index(n) if n in names else names.index('car')
    meshes, inst = [], []

    def mesh(parts):
        V, I, M, o = [], [], [], 0
        for v, i, m in parts:
            V.append(v); I.append(i + o); M.append(np.full(len(i), m)); o += len(v)
        meshes.append((np.concatenate(V).astype('<f4'), np.concatenate(I).astype('<u4'), np.concatenate(M).astype('<u2')))
        return len(meshes) - 1
    g = np.load(f'{d}/ground_mesh.npz'); k = g['v'][g['i'][:, 0], 6]; st = []
    near = np.zeros(len(g['i']), bool)                            # землю берём из новых плиток: старые накладки и трещины уже нарисованы на страницах
    for t in json.load(open(f'{d}/ground_tiles.json')):
        near[t['lod'][0][0] // 3:sum(t['lod'][0]) // 3] = True
    for q, m in ((0, 'asphalt'), (1, 'soil'), (2, 'curb')):
        st.append((g['v'][:, :3], g['i'][near & (k == q)], mid(m)))
    for s in w['statics']:
        for p in geo(d, s['id']):
            if base(p['node']) and p['mat'] not in ('lamp_on', 'crack', 'asphalt', 'soil'):
                st.append((p['v'], p['i'], mid(p['mat'])))
    inst.append((mesh(st), np.eye(4)))
    for k, v in w['instances'].items():
        if k in SPLIT:
            continue
        m = mesh([(p['v'], p['i'], mid(p['mat'])) for p in geo(d, k) if base(p['node'])])
        inst += [(m, matrix(q)) for q in np.array(v).reshape(-1, 8)]
    outl = np.load(f'{d}/trees/outlines.npz'); done = {}
    for var, M, _, _ in plants(w):
        if var not in done:
            t = np.load(f'{d}/trees/{var}.npz'); k = ORDER[int(t['kind'])]
            P, _ = leaf_mesh(t, outl[k]); n = len(P)
            wl = 1 if var.startswith('bush') else 0
            done[var] = mesh([(P.reshape(-1, 3), (TRI[None] + np.arange(n)[:, None, None] * 8).reshape(-1, 3), mid('leaf_' + k)), (t[f'wood{wl}_v'], t[f'wood{wl}_i'], mid(str(t['bark'])))])
        inst.append((done[var], M))
    with open(f'{d}/scene.bin', 'wb') as f:
        f.write(struct.pack('<I', len(mats)) + mats.tobytes() + struct.pack('<I', len(meshes)))
        for v, i, m in meshes:
            f.write(struct.pack('<II', len(v), len(i)) + v.tobytes() + i.tobytes() + m.tobytes())
        f.write(struct.pack('<I', len(inst)))
        for m, M in inst:
            f.write(struct.pack('<I', m) + M[:3].astype('<f4').tobytes())
    import cv2
    S = cv2.imread(os.path.dirname(d) + '/sky/sky.hdr', -1)[..., ::-1]
    S = cv2.resize(S, (1024, 512), interpolation=cv2.INTER_AREA).astype('<f4'); S.tofile(f'{d}/sky.f32')
    c = w['sun']['color']; col = np.array([(c >> s & 255) / 255 for s in (16, 8, 0)]); col = np.where(col <= .04045, col / 12.92, ((col + .055) / 1.055) ** 2.4)
    lo, hi = w['bounds']['min'], w['bounds']['max']
    open(f'{d}/cfg.bin', 'wb').write(np.array([*w['sun']['dir'], *(col * w['sun']['intensity']), lo[0], -.3, lo[2], hi[0] - lo[0], 17.8, hi[2] - lo[2]], '<f4').tobytes() + np.array([88, 18, 132, 1024, 512], '<i4').tobytes())
    print('материалов', len(mats), 'сеток', len(meshes), 'экземпляров', len(inst), 'треугольников', sum(len(meshes[m][1]) for m, _ in inst), 'солнце', (col * w['sun']['intensity']).round(2))


if __name__ == '__main__':
    main(*sys.argv[1:3])
