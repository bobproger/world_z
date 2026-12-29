"""Сборка квартала: build.py <каталог вывода> <sky.json>. Детерминирована: одинаковый seed даёт одинаковый мир."""
import hashlib, json, math, os, pickle, sys, time
from concurrent.futures import ProcessPoolExecutor
import cv2
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
from shapely import contains_xy
from shapely.geometry import LineString, Point
from shapely.ops import unary_union
import building, ground, layout, plants, props, wallmask
from geo import Geo, trs, write_glb

OUT = sys.argv[1]
RAW = os.path.join(OUT, 'raw')
os.makedirs(RAW, exist_ok=True)
rng = np.random.default_rng(20240)
T0 = time.time()
say = lambda *a: print(f'[{time.time() - T0:5.1f}s]', *a, flush=True)
R = lambda v, n=3: round(float(v), n)
SKY = json.load(open(sys.argv[2]))
STYLES = {'a': dict(wall='plaster_a', age=.62), 'b': dict(wall='plaster_b', age=.42), 'c': dict(wall='plaster_c', age=.55), 'd': dict(wall='plaster_d', age=.75)}


def do_plant(kv):
    k, s = kv
    lods, info = plants.tree(**s)
    write_glb(f'{RAW}/{k}.glb', {f'lod{i}': g for i, g in enumerate(lods)})
    return k, info


def do_ground(_):
    """Земля собирается около 45 секунд, поэтому готовая лежит в кэше, пока не изменились её исходники."""
    d = os.path.dirname(os.path.abspath(__file__))
    key = hashlib.sha1(b''.join(open(f'{d}/{f}', 'rb').read() for f in ('ground.py', 'layout.py', 'geo.py', 'trees.json'))).hexdigest()[:16]
    f = f'{RAW}/ground.{key}.pickle'
    if not os.path.exists(f):
        for o in os.listdir(RAW):
            if o.startswith('ground.') and o.endswith('.pickle'):
                os.unlink(f'{RAW}/{o}')
        G = ground.build(np.random.default_rng(3))
        with open(f, 'wb') as h:
            pickle.dump(G, h, protocol=5)
    return f


def do_prop(k):
    a, b, r, h = props.PROPS[k]()
    write_glb(f'{RAW}/{k}.glb', {'lod0': a, 'lod1': b})
    return k, r, h


# Колёса моделей, у которых шина была гладким бубликом: z осей, радиус, радиус обода, ширина.
WHEELS = {'car_volga': ((-1.179, .325), (1.608, .325), .214, .185), 'car_hatch': ((-1.387, .309), (1.158, .304), .207, .195), 'car_sedan': ((-1.339, .313), (1.487, .313), .248, .210)}


def tyre(g, side, xo, zc, R, rim, wide, rng, blocks=38):
    """Шина: борт у обода, выпуклая боковина с поясками, плечо с шашками, три канавки протектора; внизу просела под весом."""
    e = wide
    prof = [(-.016, rim - .006, 0, .35), (-.004, rim + .004, 0, .7), (.000, rim + .016, 0, .9), (-.004, rim + .020, 0, .7), (.003, rim + (R - rim) * .48, 0, 1), (.002, R - .026, 0, 1), (-.002, R - .024, 0, .75),
            (-.007, R - .010, 1, 1), (-.018, R - .002, 1, 1)]
    for x in (.040, e / 2 - .004, e - .049):
        prof += [(-x, R, 0, 1), (-x - .001, R - .0075, 0, .25), (-x - .008, R - .0075, 0, .25), (-x - .009, R, 0, 1)]
    prof += [(-e + .018, R - .002, 1, 1), (-e + .006, R - .012, 1, 1), (-e, rim + (R - rim) * .45, 0, .8), (-e + .012, rim, 0, .4)]
    P = np.array(prof)
    a = np.concatenate([[k, k + .74, k + .80, k + .94] for k in range(blocks)] + [[blocks]]) * 2 * math.pi / blocks
    notch = np.array(([0, 0, 1, 1] * blocks) + [0.])
    r = P[None, :, 1] - .0065 * notch[:, None] * P[None, :, 2]
    x = np.repeat(P[None, :, 0], len(a), 0)
    y, z = R - np.cos(a)[:, None] * r, np.sin(a)[:, None] * r
    low = np.clip((.045 - y) / .045, 0, 1)
    x = x + np.where(P[:, 0] > -e / 2, 1, -1) * low ** 1.5 * .010  # боковина под нагрузкой выпирает
    y = np.maximum(y - .006 * low, -.003)
    V = np.stack([side * (xo + x), y, zc + z], 2)
    dx, dr = np.gradient(P[:, 0]), np.gradient(P[:, 1])
    n = np.stack([-dr, dx], 1) * -1.
    n /= np.linalg.norm(n, axis=1, keepdims=True).clip(1e-6)
    N = np.stack([side * np.repeat(n[None, :, 0], len(a), 0), -np.cos(a)[:, None] * n[None, :, 1], np.sin(a)[:, None] * n[None, :, 1]], 2)
    c = np.zeros((*x.shape, 4)); c[..., 0] = P[None, :, 3] * (1 - .45 * notch[:, None] * P[None, :, 2]); c[..., 3] = rng.random()
    c[..., 1] = np.clip(.30 + .55 * (P[None, :, 1] > R - .02) + .35 * (P[None, :, 3] < .5) + .25 * np.sin(a * 3 + 1)[:, None] * .4, 0, 1)
    m, k = x.shape
    i, j = np.meshgrid(np.arange(m - 1), np.arange(k - 1), indexing='ij'); q = (i * k + j).ravel()
    I = np.concatenate([np.stack([q, q + 1, q + k + 1], 1), np.stack([q, q + k + 1, q + k], 1)])
    V, N = V.reshape(-1, 3), N.reshape(-1, 3)
    f = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I].sum(1)) < 0
    I[f] = I[f][:, ::-1]
    U = np.stack([np.repeat(a[:, None] * R, k, 1), np.repeat(np.cumsum(np.hypot(np.diff(P[:, 0], prepend=P[0, 0]), np.diff(P[:, 1], prepend=P[0, 1])))[None], m, 0)], 2).reshape(-1, 2)
    g.add('tyre', V, N, U, I, c.reshape(-1, 4))


def hubcap(g, mat, uv, side, x, y0, zc, r):
    """Штампованный колпак: край, купол и выдавленное кольцо."""
    P = np.array([(-.034, 1.0), (-.018, .985), (-.012, .93), (-.006, .72), (-.0045, .60), (-.009, .57), (-.0045, .53), (-.001, .28), (0, .0)])
    a = np.linspace(0, 2 * math.pi, 41)
    X, S = np.repeat(P[None, :, 0], 41, 0), np.repeat(P[None, :, 1], 41, 0) * r
    V = np.stack([side * (x + X), y0 + np.cos(a)[:, None] * S, zc + np.sin(a)[:, None] * S], 2)
    n = np.stack([-np.gradient(P[:, 1] * r), np.gradient(P[:, 0])], 1); n /= np.linalg.norm(n, axis=1, keepdims=True).clip(1e-6)
    N = np.stack([side * np.repeat(n[None, :, 0], 41, 0), np.cos(a)[:, None] * n[None, :, 1], np.sin(a)[:, None] * n[None, :, 1]], 2)
    k = len(P); i, j = np.meshgrid(np.arange(40), np.arange(k - 1), indexing='ij'); q = (i * k + j).ravel()
    I = np.concatenate([np.stack([q, q + 1, q + k + 1], 1), np.stack([q, q + k + 1, q + k], 1)])
    V, N = V.reshape(-1, 3), N.reshape(-1, 3)
    f = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I].sum(1)) < 0
    I[f] = I[f][:, ::-1]
    g.add(mat, V, N, np.tile(uv, (len(V), 1)), I, (1, .12, .06, .5))


# У модели ВАЗ-2104 в лобовом и заднем стекле нет средних треугольников: на их месте дыра с прямыми краями.
PANES = {'car_2104': (((-.36, 1.35, -1.48), (.36, 1.35, -1.48), (0, 1.00, -1.75)), ((-.38, 1.37, .63), (.38, 1.37, .63), (0, 1.03, .97)))}


def close_panes(P, N, I, panes):
    for c in panes:
        t = [int(np.argmin(((P - v) ** 2).sum(1) - .001 * np.abs(N[:, 2]))) for v in np.array(c)]
        out = N[t].sum(0)
        if np.dot(np.cross(P[t[1]] - P[t[0]], P[t[2]] - P[t[0]]), out) < 0:
            t[1], t[2] = t[2], t[1]
        I = np.vstack([I, [t]])
    return I


def do_car(k):
    d = np.load(f'.cache/cars/{k}.npz')
    nodes = {}
    for l in range(3):
        g = Geo()
        for tag, mat in (('body', k), ('glass', 'glass_car')):
            if f'{l}_{tag}_pos' in d:
                P = d[f'{l}_{tag}_pos']
                c = np.tile((1., 0., .06, .5), (len(P), 1))
                c[:, 1] = .55 * np.clip(1 - P[:, 1] / .55, 0, 1) ** 1.5 * (tag == 'body')  # брызги после дождя
                I = d[f'{l}_{tag}_idx'].astype(int)
                if tag == 'glass' and k in PANES:
                    I = close_panes(P, d[f'{l}_{tag}_nrm'], I, PANES[k])
                g.add(mat, P, d[f'{l}_{tag}_nrm'], d[f'{l}_{tag}_uv'], I, c)
        if l < 1 and k in WHEELS:
            *ax, rim, wide = WHEELS[k]
            P, q = d['0_body_pos'], np.random.default_rng(len(k))
            for zc, r in ax:
                rr = np.hypot(P[:, 1] - r, P[:, 2] - zc)
                for s in (-1, 1):
                    m = (P[:, 0] * s > .4) & (rr < r * .97) & (rr > rim * 1.05) & (P[:, 1] < r)
                    xo = float((P[m, 0] * s).max())
                    tyre(g, s, xo + .004, zc, r + .003, rim, wide, q)
                    if k == 'car_volga':
                        m = (P[:, 0] * s > .4) & (rr < .16)
                        c, n = np.asarray(Image.open(f'.cache/tex/s_{k}_c.png').convert('RGBA')), np.asarray(Image.open(f'.cache/tex/s_{k}_n.png').resize((1024, 1024)))
                        v = np.argwhere((c[..., 3] > 240) & (c[..., :3].min(2) > 150) & (n[..., 2] < 70))
                        v = v[len(v) // 2] if len(v) else (0, 0)
                        hubcap(g, k, ((v[1] + .5) / c.shape[1], (v[0] + .5) / c.shape[0]), s, float((P[m, 0] * s).max()) + .010, r, zc, .176)
        nodes[f'lod{l}'] = g
    write_glb(f'{RAW}/{k}.glb', nodes)
    P = d['0_body_pos']
    return k, float(np.linalg.norm(P - (0, P[:, 1].max() / 2, 0), axis=1).max()), float(P[:, 1].max()), P.max(0) - P.min(0)


def poisson(poly, r, rng, tries=30000, test=None, have=()):
    x0, z0, x1, z1 = poly.bounds
    P = list(have)
    n0 = len(P)
    for x, z in rng.uniform((x0, z0), (x1, z1), (min(tries, int(40 * (x1 - x0) * (z1 - z0) / r / r) + 50), 2)):
        if (not P or np.min(np.hypot(*(np.array(P)[:, :2] - (x, z)).T)) > r) and contains_xy(poly, x, z) and (test is None or test(x, z)):
            P.append((x, z))
    return P[n0:]


def main():
    out = dict(colliders=[])
    inst, colliders = {}, out['colliders']
    put = lambda k, x, y, z, yaw=0., s=1., tx=0., tz=0.: inst.setdefault(k, []).extend([R(x), R(y), R(z), R(yaw, 4), R(s), R(tx, 4), R(tz, 4), R(rng.random())])
    pool = ProcessPoolExecutor(3)
    fg = pool.submit(do_ground, 0)
    fp = pool.map(do_plant, plants.SPECIES.items())
    fr = pool.map(do_prop, props.PROPS)
    fc = list(pool.map(do_car, sorted(f[:-4] for f in os.listdir('.cache/cars') if f.endswith('.npz'))))
    statics = []

    def static(id, nodes, detail=None, like=None):  # like — чью рамку повторить: трещины включаются вместе со своей землёй
        allp = np.concatenate([p[0] for g in (*nodes.values(), *([like] if like else [])) for l in g.parts.values() for p in l])
        write_glb(f'{RAW}/{id}.glb', nodes)
        d = dict(url=f'geo/{id}.glb', id=id, box=[R(v, 2) for v in (*allp.min(0), *allp.max(0))])
        if detail:
            d['detailRadius'] = detail
        statics.append(d)

    # --- здания ---
    atlas = building.Atlas(4096, 2048)
    facades = []
    lamps_on, ac_pos, doors = [], [], []
    for b in layout.BUILDINGS:
        far = b.get('far', False)
        st = dict(STYLES[b['style']], ent0=len(facades) * 2)
        base, sun, det, fs = building.build(b['id'], b['M'], b['n'], b['depth'], st, atlas, rng, out, front_detail=True, first_open=b.get('open_door', False), ppm=15 if far else 24, sides=(not far, not far))
        f = fs[0]
        for (cu, v0, W, H, d) in list(f.windows):  # кондиционеры висят у окон, не попадая на балконы и трубы
            u = cu + W / 2 + .62
            if W > 1 and H < 2 and v0 > 1.5 and rng.random() < .17 and all(abs(u - q[0]) > q[2] / 2 + .5 or abs(v0 - q[1]) > 2 for q in f.balconies) and all(abs(u - p[0]) > .6 for p in f.pipes) and u < f.L - .6 and all(abs(u - w[0]) > w[2] / 2 + .45 or abs(v0 - w[1]) > 1.4 for w in f.windows):
                f.acs.append((u, v0 + .1))
                p = f.world(u, v0 - .12, 0)
                yaw = math.atan2(f.M[0, 2], f.M[2, 2])
                put('ac', *p, yaw)
                q = f.world(u - .11, v0 - .12 + .275, .352)
                put('ac_fan', *q, yaw)
                ac_pos.append([R(v, 2) for v in f.world(u, v0 + .1, .35)])
        for u, h in f.entrances:
            doors.append((f, u))
        facades += fs
        static(f"b_{b['id']}", {'base': base, 'sun_base': sun})
        for (fi, seg), g in det.items():
            if g.tris():
                static(f"d_{b['id']}_{fi}_{seg}", {'detail': g}, 20)
    say('здания', len(facades), 'фасадов; кондиционеров', len(ac_pos))
    Image.fromarray(wallmask.paint(facades, atlas, building.BASE, building.FLOOR)).save(f'{RAW}/mask_walls.png', compress_level=1)
    say('маска фасадов')

    # --- земля ---
    with open(fg.result(), 'rb') as h:
        G = pickle.load(h)
    M = G['masks']
    say('земля', sum(c.tris() for c in G['cells'].values()), '+', G['extra'].tris(), 'треугольников; трещин с геометрией', G['cracks'])
    ex = {}
    for m, l in G['extra'].parts.items():  # бордюры, плитка и трещины режутся на те же ячейки
        for p in l:  # по треугольникам, а не целыми кусками: валик земли вдоль бордюра тянется на весь квартал и не дал бы своей ячейке погаснуть
            c = p[0][p[5]].mean(1)
            at = np.stack([(c[:, 0] - layout.RECT[0]) // 22, (c[:, 2] - layout.RECT[1]) // 22], 1).astype(int)
            for key in np.unique(at, axis=0):
                I = p[5][(at == key).all(1)]
                u, inv = np.unique(I, return_inverse=True)
                ex.setdefault(tuple(key.tolist()), Geo()).parts.setdefault(m, []).append((*(a[u] for a in p[:5]), inv.reshape(-1, 3)))
    for key, g in ex.items():  # валик земли у бордюра — часть своей земли: отдельная сетка стоила бы лишнего вызова
        strip = g.parts.pop('soil', None) if key in G['cells'] else None
        for part in (G['cells'], G['whole']) if strip else ():
            part[key].parts.setdefault('soil', []).extend(strip)
    for (i, j), g in G['cells'].items():
        if g.tris():
            static(f'g_{i}_{j}', {'ground': g, 'whole_ground': G['whole'][(i, j)]})
    for (i, j), g in ex.items():
        curb = Geo(); fine = Geo()
        for m, l in g.parts.items():
            (fine if m == 'asphalt' else curb).parts['crack' if m == 'asphalt' else m] = l
        if curb.tris():
            static(f'c_{i}_{j}', {'curb': curb})
        if fine.tris():
            static(f'x_{i}_{j}', {'nocast_cracks': fine}, 9, like=G['cells'].get((i, j)))  # та же граница, что у вырезанной земли (FAR.g в World.ts)
    say('ячейки земли')

    # --- растения ---
    lawns = [l['poly'] for l in G['lawns']]
    built = unary_union(G['walls'])
    routes = unary_union([LineString(l) for l, _ in layout.ROUTES.values()])
    # Места деревьев и кустов заморожены в trees.json: под ними построены корневые бугры, опад и проплешины.
    frame = layout.RECT
    inside = lambda x, z: frame[0] + 2 < x < frame[0] + frame[2] - 2 and frame[1] + 2 < z < frame[1] + frame[3] - 2
    treep, crowns, bushp = [], [], []
    for k, l in json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'trees.json'))).items():
        for x, y, z, yaw, s, tx, tz in l:
            if not inside(x, z):  # ряд за оградой закрывает горизонт
                put(k, x, -.1, z, yaw, s)
                continue
            y = float(ground.soil(x, z)) - .02
            put(k, x, y, z, yaw, s, tx, tz)
            if 'bush' in k:
                bushp.append((x, z)); M.shade(x, z, .45 * s, .45 * s, 0, .30, 1.2)
                continue
            q = plants.SPECIES[k]
            r = q['r_trunk'] * s
            out.setdefault('cyl', []).append(dict(p=[R(x), R(y + 1.2), R(z)], r=R(max(.05, r * 1.1)), h=2.6, s=2))
            treep.append((x, z, q['radii_'] * s))
            crowns.append(dict(x=R(x, 2), z=R(z, 2), top=R(q['height'] * s, 1), r=R(q['radii_'] * s * .8, 1), ground=R(y + .03, 2)))
    say('деревьев', len(treep), 'кустов', len(bushp))

    # --- предметы ---
    box = lambda x, y, z, hx, hy, hz, yaw=0., s=1: colliders.append(dict(p=[R(x), R(y), R(z)], h=[R(hx), R(hy), R(hz)], q=[0, R(math.sin(yaw / 2), 5), 0, R(math.cos(yaw / 2), 5)], s=s))
    gy = lambda x, z: float(ground.soil(x, z)) if any(contains_xy(l, x, z) for l in lawns) else float(ground.dry(x, z))
    lampp = []
    for name, side, gap in (('street', -1, 27), ('driveW', 1, 30), ('cross', 1, 24), ('driveS', -1, 26), ('driveN', 1, 28)):
        w = layout.ROUTES[name][1]
        s = 7.0
        while s < layout.along(name, 0)[2] - 2:
            p, t, _ = layout.along(name, s)
            q = p + np.array([t[1], -t[0]]) * side * (w / 2 + .75)
            if any(contains_xy(l.buffer(-.25), *q) for l in lawns):
                yaw = math.atan2(-t[1] * side, t[0] * side)
                put('lamp_post', q[0], gy(*q), q[1], yaw); M.shade(q[0], q[1], .14, .14, 0, .55, 1.4); out['cyl'].append(dict(p=[R(q[0]), 2.0, R(q[1])], r=.15, h=4.4, s=1)); lampp.append(q)
            s += gap + rng.uniform(-3, 3)
    # Провода: провисают по параболе между столбами, от крайних уходят на дома
    wires, wrng = Geo(), np.random.default_rng(77)
    def wire(a, b2, sag, r=.007):
        a, b2 = np.array(a, float), np.array(b2, float)
        t = np.linspace(0, 1, 15)[:, None]
        P = a + (b2 - a) * t
        P[:, 1] -= (4 * t * (1 - t))[:, 0] * sag
        wires.tube('wire', P, r, 4, (1, 0, 0, .5), cap=False)
    top = [np.array([q[0], gy(*q) + 8.6, q[1]]) for q in lampp]
    for i, a in enumerate(top):
        d = [np.hypot(*(a - c)[[0, 2]]) for c in top]
        for j in range(i + 1, len(top)):
            if d[j] < 34 and not any(LineString([a[[0, 2]], top[j][[0, 2]]]).crosses(layout.footprint(b)) for b in layout.BUILDINGS):
                wire(a, top[j], .010 * d[j] ** 1.35); wire(a - [0, .32, 0], top[j] - [0, .32, 0], .011 * d[j] ** 1.35, .010)
    for n, (f, u) in enumerate(doors[::2]):
        p = np.array(f.world(u + 2.4, 13.6, .05)); q = min(top, key=lambda c: np.hypot(*(c - p)[[0, 2]]), default=None)
        if q is not None and np.hypot(*(q - p)[[0, 2]]) < 30:
            wire(p, q, .5)
    roof = [np.array((b['M'] @ np.array([u, 15.6, -5.5, 1.]))[:3]) for b in layout.BUILDINGS for u in (b['L'] * .3, b['L'] * .75)]
    for i, a in enumerate(roof):  # между крышами
        for c in roof[i + 1:]:
            if 24 < np.linalg.norm(a - c) < 58 and wrng.random() < .33:
                wire(a, c, np.linalg.norm(a - c) * .035, .008)
    static('w_wires', {'nocast_wires': wires})
    fk = ['fence_arc', 'fence_bars', 'fence_cross']
    for n, l in enumerate(lawns):  # оградки только у палисадников возле домов, с пропусками
        if built.distance(l) > 1.2 or l.area > 400:
            continue
        e = np.array(l.buffer(-.28).exterior.coords)
        ring = LineString(e)
        cnt = int(ring.length // 2.0)
        kind = fk[n % 3]
        for i in range(cnt):
            a, b2 = np.array(ring.interpolate(i * ring.length / cnt).coords[0]), np.array(ring.interpolate((i + 1) * ring.length / cnt).coords[0])
            m = (a + b2) / 2
            if built.distance(Point(*m)) < 1.7 or rng.random() < .05:
                continue
            d = b2 - a
            ln = float(np.hypot(*d))
            yaw = math.atan2(-d[1], d[0])
            put(kind, a[0], gy(*a), a[1], yaw + rng.normal(0, .008), ln / 2.0, rng.normal(0, .015))
            box(m[0], gy(*m) + .3, m[1], ln / 2, .34, .03, yaw, 5)
    for f, u in doors:  # у подъездов — скамейки и урны
        yaw = math.atan2(f.M[0, 2], f.M[2, 2])
        for side in ((-1, 1) if rng.random() < .5 else (1,)):
            p = f.world(u + side * 1.35, 0, 4.4)
            if rng.random() < .8:
                put('bench', p[0], float(ground.dry(p[0], p[2])), p[2], yaw - side * math.pi / 2); M.shade(p[0], p[2], .80, .20, yaw - side * math.pi / 2, .42, .8); box(p[0], .4, p[2], .9, .45, .24, yaw - side * math.pi / 2, 1)
        p = f.world(u + 1.75, 0, 3.3)
        put('bin', p[0], float(ground.dry(p[0], p[2])), p[2]); M.shade(p[0], p[2], .20, .20, 0, .6, 1.0); out['cyl'].append(dict(p=[R(p[0]), .27, R(p[2])], r=.23, h=.55, s=1))
    for x, z, yaw in ((-3.0, 4.5, 1.57), (-3.0, 9.0, 1.57), (-4.1, 14.5, -1.57), (-8.0, -34.9, 0), (-1.5, -37.2, 3.14)):
        put('bench', x, gy(x, z), z, yaw); M.shade(x, z, .80, .20, yaw, .42, .8); box(x, .45, z, .9, .45, .24, yaw, 1)
    for x, z, yaw in ((5.5, 9.0, .3), (6.4, 14.2, .2)):
        put('swing' if z < 10 else 'rug_rack', x, gy(x, z), z, yaw); box(x, .9, z, 1.2, .9, .08, yaw, 5)
    put('rug_rack', -8.5, gy(-8.5, -14.0), -14.0, .5); box(-8.5, .9, -14.0, 1.2, .9, .05, .5, 5)
    p, t, _ = layout.along('driveN', 27)
    for k in range(3):
        x, z = 11.8 + k * .02, -40.4 - k * 1.75
        put('dumpster', x, float(ground.dry(x, z)), z, 1.57 + rng.normal(0, .05)); M.shade(x, z, .62, .75, 0, .72, .5); box(x, .65, z, .55, .65, .7, 0, 5)
    for name, s, o in (('driveW', 20, .4), ('driveW', 48, -.7), ('cross', 12, .6), ('street', 20, 1.0), ('street', 52, -1.3), ('street', 84, .9), ('driveS', 15, .3), ('driveN', 15, .2), ('sidewalkW', 40, .2)):
        p, t, _ = layout.along(name, s)
        q = p + np.array([t[1], -t[0]]) * o
        put('manhole', q[0], float(ground.surface_height(np.array(q[0]), np.array(q[1]))) + .004, q[1], rng.uniform(0, 6.28))
    for x, z, yaw in ((-22.6, -47.2, 1.57), (15.8, 26.8, 3.0)):
        put('cabinet', x, gy(x, z), z, yaw); M.shade(x, z, .46, .25, yaw, .6, .7); box(x, .75, z, .46, .75, .24, yaw, 5)
    for k in range(5):  # гаражи замыкают северный проезд
        x, z = -31.5, -77.5 + k * 3.45
        put('garage', x, float(ground.dry(x, z)) - .02, z, math.pi / 2 + rng.normal(0, .02)); box(x, 1.1, z, 2.85, 1.2, 1.65, 0, 5)

    # Машины стоят на колёсах: наклон берётся по высоте асфальта под осями
    carinfo = {k: (r, ph, d) for k, r, ph, d in fc}
    sh_ = lambda x, z: float(ground.surface_height(np.array(x), np.array(z)))

    def car(k, x, z, yaw):
        r, ph, d = carinfo[k]
        yaw += rng.normal(0, .018)
        f2, s2 = np.array([math.sin(yaw), math.cos(yaw)]), np.array([math.cos(yaw), -math.sin(yaw)])
        q = np.array([x, z])
        a, b2 = d[2] * .31, d[0] * .42
        H = {(i, j): sh_(*(q + f2 * a * i + s2 * b2 * j)) for i in (-1, 1) for j in (-1, 1)}
        tx = -math.atan2((H[1, 1] + H[1, -1] - H[-1, 1] - H[-1, -1]) / 2, 2 * a)
        tz = math.atan2((H[1, 1] + H[-1, 1] - H[1, -1] - H[-1, -1]) / 2, 2 * b2)
        y = sum(H.values()) / 4
        put(k, x, y - .008, z, yaw, 1, tx, tz)
        M.shade(x, z, d[0] / 2 * .80, d[2] / 2 * .90, yaw, .80, .50)  # под днищем почти темно
        for i in (-1, 1):
            for j in (-1, 1):
                w_ = q + f2 * a * i + s2 * b2 * j
                M.shade(w_[0], w_[1], .09, .12, yaw, .66, 1.5)
        box(x, y + ph * .42, z, d[0] / 2 - .10, ph * .42, d[2] / 2 - .03, yaw, 5)
        box(x, y + ph * .78, z, d[0] / 2 - .30, ph * .22, d[2] * .27, yaw, 5)
    for k, z in (('car_2107', 12.7), ('car_hatch', 15.3), ('car_logan', 18.2)):
        car(k, -12.7 + rng.normal(0, .12), z, math.pi / 2 if k != 'car_logan' else -math.pi / 2)
    for k, x, yaw in (('car_2104', 5.6, 0), ('car_sedan', 8.4, math.pi)):
        car(k, x, -40.6, yaw)
    for k, name, s, o, back in (('car_uaz', 'street', 15, -2.35, 0), ('car_hatch', 'street', 25, 2.45, 1), ('car_volga', 'street', 49, 2.45, 1), ('car_2105', 'street', 56.5, 2.5, 1), ('car_sedan', 'street', 66, -2.45, 0),
                                ('car_logan', 'street', 81, -2.4, 0), ('car_2107', 'street', 92, 2.45, 1), ('car_2105', 'driveW', 42, -1.25, 0), ('car_2104', 'driveS', 17.5, 1.15, 1)):
        p, t, _ = layout.along(name, s)
        q = p + np.array([t[1], -t[0]]) * o
        car(k, q[0], q[1], math.atan2(t[0], t[1]) + math.pi * back)

    def wall(a, b2):
        a, b2 = np.array(a, float), np.array(b2, float)
        n = max(1, math.ceil(np.hypot(*(b2 - a)) / 2.98))  # плиты чуть внахлёст: щелей наружу нет
        yaw = math.atan2(-(b2 - a)[1], (b2 - a)[0])
        for i in range(n):
            c = a + (b2 - a) * (i + .5) / n
            put('concrete_fence', c[0], gy(*c) - .05, c[1], yaw + rng.normal(0, .006), 1.0, rng.normal(0, .008))
        c = (a + b2) / 2
        box(c[0], 1.5, c[1], np.hypot(*(b2 - a)) / 2, 1.9, .08, yaw, 1)
    # Ограда замыкает квартал между домами; рельеф плит смотрит внутрь. За углами домов стоит поперечная плита.
    for a, b2 in (((-28.6, -79.2), (8.4, -79.2)), ((42.4, -79.2), (49.2, -79.2)), ((49.2, -79.2), (49.2, -58.4)), ((49.2, 11.0), (49.2, 40.0)), ((49.2, 47.25), (49.2, 53.2)), ((49.4, 51.3), (46.4, 51.3)),
                  ((12.6, 51.2), (-36.5, 51.2)), ((-36.5, 51.2), (-36.5, 24.3)), ((-37.4, 24.35), (-34.4, 24.35)), ((-34.4, -45.95), (-37.4, -45.95)), ((-36.8, -46), (-36.8, -61.6)), ((-28.9, -61.75), (-36.8, -61.75))):
        wall(a, b2)
    put('gate', 49.2, gy(49.0, 43.6) - .02, 43.6, -math.pi / 2)
    box(49.2, 1.5, 43.6, 3.7, 1.9, .08, math.pi / 2, 5)
    box(-31.5, 1.1, -70.6, 2.7, 1.2, 8.4, 0, 5)  # в щели между гаражами не пролезть
    x0, z0, w, h = layout.RECT
    for c, hh in (((x0, 2, z0 + h / 2), (.3, 6, h / 2)), ((x0 + w, 2, z0 + h / 2), (.3, 6, h / 2)), ((x0 + w / 2, 2, z0), (w / 2, 6, .3)), ((x0 + w / 2, 2, z0 + h), (w / 2, 6, .3))):
        box(*c, *hh)

    # --- мелочь: трава, листья, камешки ---
    def cells(P, size):
        P = np.array(P, np.float32)
        k = np.floor(P[:, 0] / size) * 1000 + np.floor(P[:, 2] / size)
        P = P[rng.permutation(len(P))]
        k = np.floor(P[:, 0] / size) * 1000 + np.floor(P[:, 2] / size)
        return P[np.argsort(k, kind='stable')]
    scatter = []

    def field(id, proto, P, size, kind, split):
        P = cells(P, size)
        P.astype('<f4').tofile(f'{OUT}/geo/{id}.bin')
        scatter.append(dict(proto=proto, file=f'geo/{id}.bin', count=len(P), cell=size, radius=kind, lodSplit=split))
    os.makedirs(f'{OUT}/geo', exist_ok=True)
    q = np.random.default_rng(501)  # свой поток случайных чисел: россыпь не сдвигает предметы
    N, tp, bp = ground.N2, np.array(treep), np.array(bushp)
    free = cKDTree(np.array([(p[0], p[2]) for k, v in inst.items() if k in ('bench', 'bin', 'cabinet', 'lamp_post', 'dumpster') for p in np.array(v).reshape(-1, 8)]))
    area = lambda n: (q.uniform(x0 + .3, x0 + w - .3, n), q.uniform(z0 + .3, z0 + h - .3, n))
    lie = lambda x, z, s, t=.10: np.stack([x, np.where(M.at(M.asph, x, z), ground.surface_height(x, z), ground.soil(x, z)), z, q.uniform(0, 6.28, len(x)), s, q.normal(0, t, len(x)), q.normal(0, t, len(x))], 1)
    grow = lambda x, z: np.where(M.at(M.lawn, x, z), M.at(M.R, x, z), 0)
    # Под двумя деревьями из трёх у ствола вытоптано и темно: трава отступает и видны корни; у остальных её просто не выкосили.
    trunks = cKDTree(tp[:, :2]); bare = np.random.default_rng(91).random(len(tp)) < .67

    def shade(x, z, r):
        d, j = trunks.query(np.stack([x, z], 1))
        return np.where(bare[j], np.clip((d - r * .62) / (r * .75), 0, 1), 1)

    # Трава: низкая держится там, где есть дёрн; высокая — у стен, оград, стволов и кустов, куда не достаёт коса.
    x, z = area(760000)
    g, inn, wl, nr, tr_ = grow(x, z), M.at(M.inner, x, z), M.at(M.walld, x, z), M.at(M.near, x, z), M.at(M.trod, x, z)
    lush = N.fbm(x, z, .21, 4)
    p = np.clip((g - .12) * 1.75, 0, 1) * np.clip(.80 + .8 * lush, .20, 1) * (inn > .05) * (1 - .8 * np.exp(-(nr / .28) ** 2)) * shade(x, z, .72)
    k = q.random(len(x)) < p
    P0 = lie(x[k], z[k], (np.clip(.62 + g[k] * .55 + .55 * lush[k], .4, 1.35) * q.uniform(.72, 1.28, k.sum())) * (.55 + .45 * np.clip(inn[k] / .45, 0, 1)))  # вдоль бордюра траву сбивают косой и ногами
    # травинки в швах бордюра и у кромки асфальта
    J = []
    for l in G['lawns']:
        for r in [l['poly'].exterior, *l['poly'].interiors]:
            for side, n in ((l['curb'] / 2 + .012, 1.4), (-l['curb'] / 2 - .02, 3.0)):
                C, _ = ground.edge_strip(r, side, .12)
                c = C[(q.random(len(C)) < .12 * n * np.clip(.5 + 2.2 * N.fbm(C[:, 0], C[:, 1], .8, 3), 0, 1.5))] if len(C) else C
                if len(c):
                    J.append(lie(c[:, 0], c[:, 1], q.uniform(.32, .66, len(c)) * (1 if side < 0 else .85)))
    P0 = np.concatenate([P0, *J])
    field('grass0', 'grass0', P0, 5.5, 'grass', 3.0)
    x, z = area(420000)
    g, inn, wl, nr, tr_ = grow(x, z), M.at(M.inner, x, z), M.at(M.walld, x, z), M.at(M.near, x, z), M.at(M.trod, x, z)
    db = cKDTree(bp).query(np.stack([x, z], 1))[0]; df = free.query(np.stack([x, z], 1))[0]
    wild = N.fbm(x, z, .16, 4)
    p = M.at(M.lawn, x, z) * (1 - tr_) * np.clip(.50 * np.clip(wild * 3.2 - .18, 0, 1) + .55 * np.exp(-((wl - .9) / .8) ** 2) + .60 * np.exp(-((nr - .55) / .40) ** 2) + .55 * np.exp(-(db / .9) ** 2) + .5 * np.exp(-(df / .7) ** 2) + .22 * np.exp(-inn / .30), 0, 1) * (g > .10) * (inn > .07) * shade(x, z, 1.15)
    k = q.random(len(x)) < p * .62
    field('grass1', 'grass1', lie(x[k], z[k], np.clip(.68 + wild[k] * .7 + .25 * q.normal(0, 1, k.sum()), .42, 1.45)), 5.5, 'grass', 3.6)
    say('травы', len(P0), int(k.sum()))

    # Сорняки растут пятнами и каждый в своём месте: подорожник по тропинкам, крапива и сныть у стен и в тени кустов.
    x, z = area(300000)
    g, inn, wl, nr, tr_, cr_ = grow(x, z), M.at(M.inner, x, z), M.at(M.walld, x, z), M.at(M.near, x, z), M.at(M.trod, x, z), M.at(M.crown, x, z)
    db = cKDTree(bp).query(np.stack([x, z], 1))[0]
    lw = M.at(M.lawn, x, z) & (inn > .08) & (nr > .30)
    pt = lambda f, o, t, a: np.clip((N.fbm(x + o, z - o, f, 3) - t) * a, 0, 1)
    for v, p in enumerate((pt(.42, 31, .02, 4) * (g > .25) * .085, pt(.5, 57, -.05, 4) * (.030 + .11 * np.exp(-((tr_ - .35) / .28) ** 2)) + .05 * np.exp(-inn / .22), pt(.38, 77, .05, 5) * (.06 + .10 * np.exp(-(wl / 2.0) ** 2)), pt(.30, 93, .0, 4) * (.22 * np.exp(-((wl - 1.0) / 1.0) ** 2) + .16 * np.exp(-(db / 1.1) ** 2) + .035 * np.clip(cr_ - .6, 0, 1)))):
        k = lw & (q.random(len(x)) < p)
        field(f'weed{v}', f'weed{v}', lie(x[k], z[k], q.uniform(.62, 1.32, k.sum()), .07), 5.5, 'grass', 3.4)
        say('сорняков', v, int(k.sum()))

    # Опавшие листья лежат под кронами, ветер сносит их к бордюрам и в ямки, в лужах почти нет.
    i = q.integers(0, len(tp), 170000)
    a, rr = q.uniform(0, 6.28, len(i)), tp[i, 2] * 1.9 * np.sqrt(q.random(len(i)))
    x, z = np.clip(tp[i, 0] + np.cos(a) * rr, x0 + .2, x0 + w - .2), np.clip(tp[i, 1] + np.sin(a) * rr, z0 + .2, z0 + h - .2)
    e, as_, lw = M.at(M.edge, x, z), M.at(M.asph, x, z), M.at(M.lawn, x, z)
    k = ~M.at(M.wall, x, z) & (q.random(len(x)) < np.where(as_, .07 + .93 * np.exp(-e / .20), np.where(lw, .10 + .62 * M.at(M.G, x, z), .35))) & (M.at(M.pave, x, z) | (as_ & (e > .05)) | (lw & (M.at(M.inner, x, z) > .05))) & (M.at(M.depth, x, z) < .004)
    x, z = x[k], z[k]
    P = lie(x, z, q.lognormal(-.12, .26, len(x)).clip(.45, 1.7), .16); P[:, 1] += np.where(M.at(M.pave, x, z), .05, .003) - M.at(M.pave, x, z) * (P[:, 1] - ground.dry(x, z))
    # Валик листьев вдоль бордюра: ветер и вода сгоняют их к борту полосами, гуще под деревьями; за выступами — кучки.
    def drift(r, off, sg):
        C, O = ground.edge_strip(r, sg * off, .03)
        tree = np.clip(1.35 - trunks.query(C)[0] / 7.5, .10, 1)
        pile = np.clip(N.fbm(C[:, 0], C[:, 1], .42, 4) * 2.4 + .35, 0, 1.6) ** 1.6
        m = q.poisson(np.minimum(tree * pile * .95, 3)); i_ = np.repeat(np.arange(len(C)), m)
        far_ = q.exponential(.075, len(i_)) + (q.random(len(i_)) < .16) * q.uniform(0, .5, len(i_))
        c_ = C[i_] + O[i_] * far_[:, None] + q.normal(0, .02, (len(i_), 2))
        c_ = c_[M.at(M.asph, c_[:, 0], c_[:, 1]) & (M.at(M.edge, c_[:, 0], c_[:, 1]) > .02) & (M.at(M.depth, c_[:, 0], c_[:, 1]) < .003)]
        L_ = lie(c_[:, 0], c_[:, 1], q.lognormal(-.18, .28, len(c_)).clip(.42, 1.6), .26)
        L_[:, 1] += .003 + q.random(len(c_)) * .010  # лежат друг на друге, а не в одной плоскости
        return L_
    P = np.concatenate([P, *[drift(r, l['curb'] / 2 + .03, sg) for l in G['lawns'] for r in [l['poly'].exterior, *l['poly'].interiors] for sg in (1, -1)]])
    field('leaves', 'litter', P, 5.5, 'debris', 0)
    say('листьев', len(x), 'у бордюров', len(P) - len(x))

    # Камешки: в песке у бордюров, на тропинках, крошка вдоль трещин и осыпь вокруг выбоин.
    x, z = area(520000)
    g = M.at(M.G, x, z); as_ = M.at(M.asph, x, z); lw = M.at(M.lawn, x, z) & (M.at(M.inner, x, z) > .05)
    k = (as_ & (q.random(len(x)) < g ** 2 * .42) & (M.at(M.edge, x, z) > .05)) | (lw & (q.random(len(x)) < .035 + .16 * M.at(M.trod, x, z)))
    P = [lie(x[k], z[k], q.lognormal(-.32, .55, k.sum()).clip(.28, 3.0), 1.5)]
    for F, cw in G['crack_lines']:
        n = int(len(F) * .30 * cw)
        j = q.integers(0, len(F), n); c = F[j] + q.normal(0, .035, (n, 2))
        P.append(lie(c[:, 0], c[:, 1], q.lognormal(-.75, .45, n).clip(.2, 1.4), 1.5))
        if cw > .7:  # крошка вдоль самой кромки
            n = int(len(F) * .55 * cw); j = q.integers(0, len(F), n); c = F[j] + q.normal(0, .016, (n, 2))
            P.append(lie(c[:, 0], c[:, 1], q.lognormal(-1.15, .40, n).clip(.14, .8), 1.5))
    for hx, hz, hr, ha, _ in ground.POTHOLES:
        n = int(420 * hr); a = q.uniform(0, 6.28, n); rr = hr * (1.0 + np.abs(q.normal(0, .42, n)))
        P.append(lie(hx + np.cos(a) * rr, hz + np.sin(a) * rr * .8, q.lognormal(-.15, .55, n).clip(.25, 3.0), 1.5))
    P = np.concatenate(P); P[:, 1] -= .001
    P = P[~contains_xy(G['crack_area'], P[:, 0], P[:, 2])]  # над щелью камешек висел бы в воздухе
    field('stones', 'stone', P, 5.5, 'debris', 2.6)
    x, z = area(160000)
    lw = M.at(M.lawn, x, z) & (M.at(M.inner, x, z) > .04)
    k = lw & (q.random(len(x)) < .62 * np.clip(.62 - grow(x, z), 0, 1) * (1 - .55 * M.at(M.trod, x, z)) + .10 * np.exp(-M.at(M.inner, x, z) / .15))
    field('clods', 'clod', lie(x[k], z[k], q.lognormal(-.35, .55, k.sum()).clip(.25, 2.4), 1.2), 5.5, 'debris', 3.2)
    say('камешков', len(P), 'комьев', int(k.sum()))
    i = q.integers(0, len(tp), 15000); a, rr = q.uniform(0, 6.28, len(i)), tp[i, 2] * 1.3 * np.sqrt(q.random(len(i)))
    x, z = np.clip(tp[i, 0] + np.cos(a) * rr, x0 + .2, x0 + w - .2), np.clip(tp[i, 1] + np.sin(a) * rr, z0 + .2, z0 + h - .2)
    k = (M.at(M.lawn, x, z) & (M.at(M.inner, x, z) > .12)) | (M.at(M.asph, x, z) & (q.random(len(x)) < .10) & (M.at(M.edge, x, z) > .15))
    field('sticks', 'stick', lie(x[k], z[k], q.lognormal(-.25, .45, k.sum()).clip(.35, 2.2), .05), 5.5, 'debris', 0)

    MIX = lambda *l: (lambda g: [g.merge(x) for x in l] and g)(Geo())
    for v, (bl, hh, sp, sg, tf, tc, wd) in enumerate(((7, .15, .11, 3, 3, (0, 1, 2, 5, 7), .30), (8, .36, .10, 4, 3, (0, 2, 3, 4, 5, 6), .42))):
        write_glb(f'{RAW}/grass{v}.glb', {'lod0': plants.grass_clump(40 + v, bl, hh, sp, sg, tf, tc, wd), 'lod1': plants.grass_clump(50 + v, 0, hh, sp, 2, 2, tc, wd * 1.15)})
    write_glb(f'{RAW}/turf.glb', {'lod0': plants.turf_tuft(45)})
    for v, l in enumerate((('dandelion',), ('plantain',), ('mallow',), ('gout', 'nettle'))):
        write_glb(f'{RAW}/weed{v}.glb', {f'lod{d}': MIX(*[plants.weed(n, 70 + v + i, d) for i, n in enumerate(l)]) for d in (0, 1)})
    write_glb(f'{RAW}/litter.glb', {'lod0': plants.leaf_litter(60, n=3)})
    write_glb(f'{RAW}/stone.glb', {'lod0': plants.pebble(8, 'stone', .008, 1), 'lod1': plants.pebble(8, 'stone', .008, 0)})
    write_glb(f'{RAW}/clod.glb', {'lod0': plants.pebble(9, 'clod', .017, 1, .62, .34), 'lod1': plants.pebble(9, 'clod', .017, 0, .62, .34)})
    write_glb(f'{RAW}/stick.glb', {'lod0': plants.stick(10)})

    M.M2[..., 0] = np.clip(M.M2[..., 0], 0, 1)
    Image.fromarray((M.image() * 255 + .5).astype('u1')).save(f'{RAW}/mask_ground.png', compress_level=1)
    Image.fromarray((np.clip(M.M2, 0, 1) * 255 + .5).astype('u1')).save(f'{RAW}/mask_detail.png', compress_level=1)

    # --- описания моделей ---
    protos = {}
    for k, info in fp:
        b = 'bush' in k or k == 'sapling'
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(info['radius']), height=R(info['height']), lods=[dict(node='lod0', screen=1.0 if not b else .50), dict(node='lod1', screen=.38 if not b else .18), dict(node='lod2', screen=.15 if not b else .06), dict(node='lod3', screen=0)],
                         shadowLod=2 if 'bush' in k else 1, sunLod=1, reflectLod=3, minScreen=.012)
    for k, r, ph in fr:
        big = k in ('garage', 'gate', 'concrete_fence', 'lamp_post')
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(r), height=R(ph), lods=[dict(node='lod0', screen=.12 if k not in ('ac', 'manhole') else .34), dict(node='lod1', screen=0)], minScreen=.010 if not big else 0)
        if k == 'ac_fan':
            protos[k].update(spin=38.0)
        if k not in ('ac_fan', 'manhole'):
            protos[k].update(shadowLod=0 if k.startswith('fence') or k == 'bench' else 1, sunLod=1, reflectLod=1)
    for k, r, ph, _ in fc:
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(r), height=R(ph), lods=[dict(node='lod0', screen=.42), dict(node='lod1', screen=.15), dict(node='lod2', screen=0)], shadowLod=1, sunLod=1, reflectLod=2, minScreen=.006)
    for k in ('grass0', 'grass1', 'turf', 'weed0', 'weed1', 'weed2', 'weed3', 'litter', 'stone', 'clod', 'stick'):
        protos[k] = dict(url=f'geo/{k}.glb', radius=.3, height=.3, lods=[dict(node='lod0', screen=0)])

    # --- столкновения ---
    V, I, Sf, n = {}, {}, {}, {}
    for P, T, s in G['coll']:
        s = {0: 0, 4: 4, 1: 1}[s]
        o = n.get(s, 0)
        V.setdefault(s, []).append(P); I.setdefault(s, []).append(T + o); n[s] = o + len(P)
    meshes = []
    for s in V:
        v, i = np.concatenate(V[s]).astype('<f4'), np.concatenate(I[s]).astype('<u4')
        with open(f'{OUT}/geo/col{s}.bin', 'wb') as f:
            f.write(v.tobytes() + i.tobytes())
        meshes.append(dict(file=f'geo/col{s}.bin', vertices=len(v), indices=int(i.size), s=s))
    for a, b2, w2, top in G['stones']:
        c, d = (a + b2) / 2, b2 - a
        box(c[0], top - .10, c[1], np.hypot(*d) / 2 + .02, .10, w2 / 2, math.atan2(-d[1], d[0]), 1)
    say('коллайдеров', len(colliders), '+', len(out['cyl']))

    # --- видимость ячейка → ячейка: лучи против коробок домов ---
    S = 8.0
    nx, nz = int(math.ceil(w / S)), int(math.ceil(h / S))
    inv = [(np.linalg.inv(b['M']), b['L'], b['depth']) for b in layout.BUILDINGS]
    off = np.array([(.1, .1), (.9, .1), (.1, .9), (.9, .9), (.5, .5)]) * S
    cc = np.array([(x0 + i * S, z0 + j * S) for j in range(nz) for i in range(nx)])
    vis = np.zeros((len(cc), len(cc)), bool)
    for oy in (1.0, 7.0, 14.0):
        for oa in off:
            A = np.stack([cc[:, 0] + oa[0], np.full(len(cc), 1.7), cc[:, 1] + oa[1]], 1)
            for ob in off:
                B = np.stack([cc[:, 0] + ob[0], np.full(len(cc), oy), cc[:, 1] + ob[1]], 1)
                hit = np.zeros((len(cc), len(cc)), bool)
                for Mi, L, D in inv:
                    a, b2 = A @ Mi[:3, :3].T + Mi[:3, 3], B @ Mi[:3, :3].T + Mi[:3, 3]
                    lo, hi = np.array([.3, -1, -D + .3]), np.array([L - .3, 14.6, -.3])
                    d = b2[None] - a[:, None]
                    d = np.where(np.abs(d) < 1e-6, 1e-6, d)
                    t0, t1 = (lo - a[:, None]) / d, (hi - a[:, None]) / d
                    hit |= np.maximum(np.minimum(t0, t1).max(2), 0) < np.minimum(np.maximum(t0, t1).min(2), 1)
                vis |= ~hit
    np.packbits(vis.ravel(), bitorder='little').tofile(f'{OUT}/geo/pvs.bin')
    say('видимость: в среднем видно', f'{vis.mean():.0%}', 'ячеек')

    # --- вода под ногами ---
    q = 8
    wd = np.clip(M.depth / .018, 0, 1) * M.asph
    damp = np.where(M.asph, np.clip((M.B - .12) * 1.1, 0, .5), 0)
    W = np.maximum(np.where(wd > 0, .56 + wd * .44, 0), damp).reshape(M.nz // q, q, M.nx // q, q).max((1, 3))
    (W * 255).astype('u1').tofile(f'{OUT}/geo/water.bin')
    # Подробная земля у ног: высоты газона каждые 10 см, расстояние до кромки и сила мелкого рельефа (на тропах он сбит).
    sn = [round(w / .1), round(h / .1)]
    sx, sz = np.meshgrid(x0 + (np.arange(sn[0]) + .5) * .1, z0 + (np.arange(sn[1]) + .5) * .1)
    lm = M.lawn[::1, ::1].astype(bool)
    sdf = (ndi.distance_transform_edt(lm) - ndi.distance_transform_edt(~lm)).astype(np.float32) * ground.PX
    sdf = cv2.resize(sdf, sn, interpolation=cv2.INTER_AREA)
    sy = np.concatenate([ground.soil(a, b) for a, b in zip(np.array_split(sx, 40), np.array_split(sz, 40))])
    near = sdf > -.6
    y0, y1 = float(sy[near].min()), float(sy[near].max())
    am = 1 - .72 * np.concatenate([ground.trod(a, b) for a, b in zip(np.array_split(sx, 40), np.array_split(sz, 40))])
    tu = np.clip(cv2.resize(M.turf.astype(np.float32), sn, interpolation=cv2.INTER_AREA), 0, 1)
    sc = np.asarray(Image.open('.cache/ph/brown_mud_02_disp_1k.png')).astype(np.float32)
    sc = cv2.resize(sc if sc.ndim == 2 else sc[..., 0], (32, 32), interpolation=cv2.INTER_AREA)
    sc = np.clip((sc - np.percentile(sc, 2)) / np.ptp(np.percentile(sc, (2, 98))), 0, 1)
    with open(f'{OUT}/geo/soil.bin', 'wb') as f:
        f.write((np.clip((sy - y0) / (y1 - y0), 0, 1) * 65535).astype('<u2').tobytes() + np.clip(sdf / .004, -127, 127).astype('i1').tobytes() + (am * 255).astype('u1').tobytes() + (tu * 255).astype('u1').tobytes() + (sc * 255).astype('u1').tobytes())
    soil_def = dict(file='geo/soil.bin', dims=sn, cell=.1, origin=[x0, z0], min=round(y0, 5), scale=(y1 - y0) / 65535, scanSize=1.25)

    at = lambda n, s, o=0.: (lambda p, t: (p + np.array([t[1], -t[0]]) * o, t))(*layout.along(n, s)[:2])
    look = lambda p, q: math.atan2(-(q[0] - p[0]), -(q[1] - p[1]))

    def view(name, p, q, h=1.68, pitch=0.):
        return dict(name=name, p=[R(p[0]), R(gy(*p) + h), R(p[1])], yaw=R(look(p, q), 4), pitch=pitch)
    s0, _ = at('driveW', 9, 1.0); s1, _ = at('cross', 14)
    cr = max((l for l in M.lines if l[1] > .9 and len(l[0]) > 30 and M.at(M.asph, *l[0][15]) and M.at(M.depth, *l[0][15]) < -.01 and M.at(M.edge, *l[0][15]) > .5 and all(np.hypot(*(np.asarray(l[0][15]) - np.array(v[i:i + 8])[[0, 2]])) > 5 for k2, v in inst.items() if k2.startswith('car_') for i in range(0, len(v), 8))), key=lambda l: l[1])[0][15]
    pud = np.array(ground.BASINS[2][:2])
    f, u = doors[1]
    dp = lambda a, b2: f.world(u + a, 0, b2)[[0, 2]]
    tr = min(treep, key=lambda t: np.hypot(t[0] + 6, t[1] + 20))
    crb = np.array(G['stones'][len(G['stones']) // 3][0])
    views = [view('01_двор', s0, s1), view('02_проезд', *[at('driveW', a, 1.2)[0] for a in (22, 60)]), view('03_улица', *[at('street', a, -2.4)[0] for a in (30, 75)]), view('04_тротуар', *[at('sidewalkW', a)[0] for a in (70, 20)]),
             view('05_фасад', dp(4, 9), dp(-3, 0), pitch=.12), view('06_подъезд', dp(3.2, 5.4), dp(0, 0)), view('07_ступени', dp(-.9, 4.9), dp(.25, 2.2), 1.25, -.30), view('08_перила', dp(1.75, 3.3), dp(1.1, 2.6), 1.15, -.15), view('09_окно', dp(-3.4, 1.7), dp(-3.3, 0), 1.95, .05),
             view('10_дерево', (tr[0] + 3.2, tr[1] + 3.0), (tr[0], tr[1]), pitch=.25), view('11_газон', (tr[0] + 2, tr[1] + 1), (tr[0] - 4, tr[1] - 6), .75, -.18), view('12_лужа', pud + (1.6, 2.6), pud, 1.5, -.42), view('13_асфальт', cr + (1.1, .9), cr, .50, -.62),
             view('14_трещина', cr + (.18, .24), cr, .34, -.95), view('15_бордюр', crb + (.55, .6), crb, .42, -.45), view('16_из_тени', *[at('driveN', a)[0] for a in (24, 2)]), view('17_конец_улицы', *[at('street', a, 1)[0] for a in (88, 108)]),
             view('18_машина', (-8.6, 16.2), (-12.6, 13.4), 1.55, -.10), view('19_машина_вблизи', at('street', 46, .3)[0], at('street', 50, 2.3)[0], 1.45, -.18), view('20_стоянка', (3.0, -45.0), (8.0, -40.6), 1.6, -.08)]
    drips, rng_drip = [], np.random.default_rng(91)
    for f2, u2 in doors:  # с передней кромки козырька капает на первую ступень
        for du in rng_drip.uniform(-1.4, 1.4, 6):
            a, b2 = f2.world(u2 + du, 2.42 + building.PORCH - .09, 2.235), f2.world(u2 + du, building.PORCH - .15, 2.235)
            drips.append([R(a[0]), R(a[1], 2), R(a[2]), R(b2[1], 2)])
    ov = [[R(v, 2) for v in f2.world(u2, 1.6, .4)] for f2, u2 in doors]

    world = dict(version=1, bounds=dict(min=[x0, -1, z0], max=[x0 + w, 17, z0 + h]), sun=dict(dir=SKY['dir'], color=0xffeed8, intensity=8.0, skyIntensity=1.0, skyRotation=0), exposure=1.704, exposureMap=dict(file='exposure.bin', cell=4),
                 spawn=dict(p=views[0]['p'][:1] + [R(gy(*s0) + .05)] + views[0]['p'][2:], yaw=views[0]['yaw'], pitch=0), views=views, statics=statics, protos=protos, instances=inst, scatter=scatter,
                 light=dict(ground=dict(url='tex/light_ground.ktx2', rect=[x0, z0, 1 / w, 1 / h], scale=1), walls=dict(url='tex/light_walls.ktx2', scale=1), probe=dict(url='geo/probe.bin', dims=[int(w / 2), 14, int(h / 2)], min=[x0, -.4, z0], size=[w, 17.5, h], scale=1), open=1),
                 masks=dict(ground='tex/mask_ground.ktx2', detail='tex/mask_detail.ktx2', walls='tex/mask_walls.ktx2'), soil=soil_def, blocks=layout.blocks(), water=dict(file='geo/water.bin', dims=[M.nx // q, M.nz // q], rect=[x0, z0, 1 / w, 1 / h], planes=M.planes),
                 pvs=dict(file='geo/pvs.bin', cell=S, origin=[x0, z0], dims=[nx, nz], ids=[]), colliders=dict(boxes=[c for c in colliders if c], cylinders=out['cyl'], meshes=meshes), sounds={}, beds=[], emitters=[], reflectionProbes=[],
                 life=dict(crowns=[c for c in crowns if c['top'] > 4], drips=drips),
                 audioHints=dict(ac=ac_pos, doors=ov, trees=[[R(t[0], 1), R(t[1], 1)] for t in treep]))
    world['bounds']['min'][1] = -1
    json.dump(world, open(f'{OUT}/world.json', 'w'), ensure_ascii=False, separators=(',', ':'))
    gx, gz = np.meshgrid(np.linspace(x0, x0 + w, int(w * 2) + 1), np.linspace(z0, z0 + h, int(h * 2) + 1))
    lw = M.at(M.lawn, np.clip(gx, x0 + .05, x0 + w - .05), np.clip(gz, z0 + .05, z0 + h - .05))
    np.save(f'{RAW}/height.npy', np.where(lw, ground.soil(gx, gz), ground.dry(gx, gz)).astype(np.float32))
    json.dump([dict(M=f.M.tolist(), L=f.L, H=f.H, rect=f.rect, W=f.W, Ht=f.Ht) for f in facades], open(f'{RAW}/facades.json', 'w'))
    tot = {k: len(v) // 8 for k, v in inst.items()}
    say('экземпляры', tot)
    say('готово; статики', len(statics), 'raw', f"{sum(os.path.getsize(os.path.join(RAW, f)) for f in os.listdir(RAW)) / 1e6:.0f} МБ")


if __name__ == '__main__':
    main()
