"""Все неподвижные предметы одним набором: рамы, трубы, балконы, бордюры, заборы, скамейки, машины. props.py <.cache/v3> gather|light
Каждая вершина получает свой запечённый свет, поэтому в игре не нужны ни карта теней, ни пробы."""
import json, math, os, subprocess, sys, time
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import scene  # noqa: E402
from prop_tex import CARS, LAYERS  # noqa: E402

CELL = 8.0
SEAL = np.array([.41, .41, .41])
DIRT = np.array([.105, .092, .070])
GLASS = ('glass_window', 'glass_car')
rng = np.random.default_rng(5)


def frac(x):
    return x - np.floor(x)


def groups(I, n):
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    e = np.concatenate([I[:, [0, 1]], I[:, [1, 2]]]); return connected_components(coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (n, n)), False)[1]


def style(p, seed):
    """Слой материала, цвет, блеск и место в плитке для каждой вершины."""
    n, m = len(p['v']), p['mat']; T = p['tint'] if p['tint'] is not None else np.ones((n, 4)); A = p['paint'] if p['paint'] is not None else np.tile([.9, .3, .1, .5], (n, 1))
    col = T[:, :3] ** 2; uv = (p['uv'] if p['uv'] is not None else np.zeros((n, 2))).copy(); ty = T[:, 3]; dirt, wet, var = A[:, 1], A[:, 2], A[:, 3]
    if m.startswith('car_'):
        L = np.full(n, LAYERS[m][0]); h = p['v'][:, 1]                       # грязь снизу и пыль на горизонтальных местах
        d = np.clip(.50 * np.exp(-np.maximum(h - .12, 0) / .22) + .10, 0, .8)[:, None]
        return L, np.concatenate([np.ones((n, 3)) * (1 - d) + d * .55, 1 - d], 1), uv, np.where(h < .16, .15, .85)
    lay = np.full(n, LAYERS['plastic'][0])
    c = groups(p['i'], n); u = frac(np.sin(c * 12.9898 + seed * 7.23) * 43758.5453)
    if m == 'painted':
        zinc = np.abs(T[:, :3] - [.60, .62, .62]).max(1) < .02
        worn = (var * .6 + dirt * .5 + u * .25 > .72)
        lay = np.where(ty > .75, np.where(zinc, LAYERS['zinc'][0], np.where(worn, LAYERS['worn'][0], LAYERS['paint'][0])), np.where(ty > .25, LAYERS['wood'][0], LAYERS['plastic'][0]))
        col = np.where(zinc[:, None], col * 1.0, col)
    elif m == 'rust':
        lay[:] = LAYERS['rust'][0]; cast = T[:, 0] < .6; col = np.where(cast[:, None], [.42, .55, .80], col / .64)
    elif m == 'concrete':
        lay[:] = LAYERS['concrete'][0]; felt = T[:, 0] < .5; lay[felt] = LAYERS['felt'][0]; col = col / .72 * .80
        col[felt] = [.13, .13, .13]
    elif m == 'curb':
        lay[:] = LAYERS['curb'][0]; col = col / .84 * .86
    elif m in ('plaster', 'plinth'):
        lay[:] = LAYERS['plaster'][0]; col = col * .74
    elif m == 'brick':
        lay[:] = LAYERS['brick'][0]; col[:] = .5
    elif m == 'interior':
        lay = np.where(ty < .1, LAYERS['cloth'][0], LAYERS['plaster'][0]); col = col * .8
    elif m == 'signs':
        lay[:] = LAYERS['prints'][0]; uv[:, 0] = uv[:, 0] * .5; col[:] = 1
    elif m == 'paper':
        lay[:] = LAYERS['prints'][0]; uv[:, 0] = .5 + uv[:, 0] * .5; col[:] = 1
    elif m == 'lamp_on':
        col[:] = 1
    elif m == 'tyre':
        lay[:] = LAYERS['rubber'][0]; col[:] = .035
    tiles = np.array([v[1] for v in sorted(LAYERS.values())]); gl = np.array([v[2] for v in sorted(LAYERS.values())])
    if m not in ('signs', 'paper'):
        s = tiles[lay]; uv = uv / s[:, None] + np.stack([u * 7.3, frac(u * 13.7) * 5], 1)
    d = np.clip(dirt * (.55 if m == 'painted' else .75), 0, .85)[:, None]
    col = col * (1 - d) + (col * .45 + DIRT * .5) * d
    w = np.clip(wet, 0, 1)[:, None]; col = col * (1 - .30 * w)
    return lay, np.concatenate([col, np.ones((n, 1))], 1), uv, np.clip(gl[lay] * (1 - .5 * dirt) + .25 * wet, 0, 1)


def subdivide(V, I, L, passes=3):
    """Длинные рёбра режутся пополам: на большой плоскости успевает лечь рисунок теней. Решает только длина ребра, поэтому соседи сходятся."""
    for _ in range(passes):
        P = V[:, :3]; e = np.stack([np.linalg.norm(P[I[:, a]] - P[I[:, b]], axis=1) for a, b in ((0, 1), (1, 2), (2, 0))], 1) > L
        if not e.any():
            break
        V, I = split(V, I, e)
    return V, I


def split(V, I, e):
    """Делит отмеченные рёбра пополам; e — по три отметки на треугольник."""
    if True:
        E = np.concatenate([np.sort(I[:, [0, 1]][e[:, 0]], 1), np.sort(I[:, [1, 2]][e[:, 1]], 1), np.sort(I[:, [2, 0]][e[:, 2]], 1)]); key = E[:, 0].astype(np.int64) * len(V) + E[:, 1]
        uq, ix = np.unique(key, return_index=True); mid = (V[E[ix, 0]] + V[E[ix, 1]]) / 2; mid[:, 3:6] /= np.linalg.norm(mid[:, 3:6], axis=1)[:, None] + 1e-9
        def m(a, b, on):
            q = np.sort(np.stack([I[on, a], I[on, b]], 1), 1); return len(V) + np.searchsorted(uq, q[:, 0].astype(np.int64) * len(V) + q[:, 1])
        out = []; c = e @ [1, 2, 4]
        for k in range(8):
            s = np.nonzero(c == k)[0]
            if not len(s):
                continue
            a, b, d = I[s].T; f = lambda *t: out.append(np.stack(t, 1))
            ab = m(0, 1, s) if k & 1 else None; bd = m(1, 2, s) if k & 2 else None; da = m(2, 0, s) if k & 4 else None
            if k == 0: f(a, b, d)
            elif k == 1: f(a, ab, d); f(ab, b, d)
            elif k == 2: f(b, bd, a); f(bd, d, a)
            elif k == 4: f(d, da, b); f(da, a, b)
            elif k == 3: f(ab, b, bd); f(a, ab, bd); f(a, bd, d)
            elif k == 6: f(bd, d, da); f(b, bd, da); f(b, da, a)
            elif k == 5: f(da, a, ab); f(d, da, ab); f(d, ab, b)
            else: f(a, ab, da); f(ab, b, bd); f(da, bd, d); f(ab, bd, da)
        return np.concatenate([V, mid]), np.concatenate(out)


def gather(d):
    """Куски: 0 — предметы, 1 — мелочь у стен, 2 — машины; стёкла и провода отдельно."""
    w = json.load(open('public/assets/world.json')); B = {0: [], 1: [], 2: []}; glass, wires, cars = [], [], []
    page = np.load(d + '/wall_mesh.npz')['v'][:, :3]; from scipy.spatial import cKDTree; tree = cKDTree(page)

    def put(p, M, seed, small, car=-1):
        V = p['v'] @ M[:3, :3].T + M[:3, 3]; R = M[:3, :3] / np.cbrt(np.linalg.det(M[:3, :3])); n = p['n'] @ R.T; n /= np.linalg.norm(n, axis=1)[:, None] + 1e-9
        I = p['i']
        if p['mat'] in GLASS:
            glass.append((p, V, n, car)); return
        if p['mat'] == 'wire':
            wires.append((V, n, I)); return
        if p['mat'] in ('plaster', 'plinth') or (p['mat'] == 'painted' and not small and car < 0):
            seal = np.abs(p['tint'][:, :3] - SEAL).max(1) < .02 if p['mat'] == 'painted' else np.ones(len(V), bool)
            on = seal & (tree.query(V, distance_upper_bound=.004)[0] < .003) if seal.any() else seal   # уже на странице стены
            I = I[~on[I].all(1)]
            if not len(I):
                return
        lay, col, uv, gl = style(p, seed)
        A = np.concatenate([V, n, uv, col, np.stack([lay, gl], 1)], 1)       # 3 3 2 4 2 = 14 столбцов
        inner = p['mat'] == 'interior'; lamp = p['mat'] == 'lamp_on'
        A = np.concatenate([A, np.full((len(A), 1), 10. + car if car >= 0 else 2. if lamp else 1. if inner else 0.), (p['paint'][:, :1] if p['paint'] is not None else np.ones((len(A), 1)))], 1)
        L = 9 if car >= 0 or inner else .30 if p['mat'] == 'curb' else .42
        A, I = subdivide(A, I, L)
        B[2 if car >= 0 else 1 if small else 0].append((A, I))

    for s in w['statics']:
        if s['id'].startswith(('g_', 'x_', 's_')):
            continue
        for p in scene.geo(d, s['id']):
            if scene.base(p['node']):
                put(p, np.eye(4), hash(s['id']) % 97 if False else sum(map(ord, s['id'])) % 97, s['id'].startswith('d_'))
    for k, v in w['instances'].items():
        if k in scene.SPLIT or k == 'ac_fan':
            continue
        P = [p for p in scene.geo(d, k) if scene.base(p['node'])]
        for j, q in enumerate(np.array(v).reshape(-1, 8)):
            c = -1
            if k.startswith('car_'):
                c = len(cars); cars.append([k, *map(float, q[:4])])
            for p in P:
                put(p, scene.matrix(q), j * 13 + sum(map(ord, k)) % 31, False, c)
    out = {}
    for b, L in B.items():
        o = 0; V, I = [], []
        for a, i in L:
            V.append(a.astype(np.float32)); I.append(i.astype(np.uint32) + o); o += len(a)
        out[f'v{b}'], out[f'i{b}'] = np.concatenate(V), np.concatenate(I)
        print('набор', b, 'вершин', o, 'треугольников', len(out[f'i{b}']))
    np.savez(d + '/props.npz', **out)
    import pickle
    pickle.dump(dict(glass=[(p['v'], p['uv'], p['uv1'], p['paint'], p['i'], V, n, c, p['mat']) for p, V, n, c in glass], wires=wires, cars=cars), open(d + '/props_extra.pickle', 'wb'))


def trace(d, X, Nr, rad, ns, nk, tag):
    q = np.concatenate([X, Nr, np.broadcast_to(np.asarray(rad, np.float32).reshape(-1, 1), (len(X), 1))], 1).astype(np.float32); q.tofile(f'{d}/{tag}.in')
    subprocess.run([d + '/light', 'points', d + '/scene.bin', d + '/sky.f32', d + '/cfg.bin', d + '/probes.bin', f'{d}/{tag}.in', f'{d}/{tag}.out', str(ns), str(nk)], check=True, stdout=subprocess.DEVNULL)
    r = np.fromfile(f'{d}/{tag}.out', '<f4').reshape(-1, 4); os.remove(f'{d}/{tag}.in'); os.remove(f'{d}/{tag}.out'); return r


SUN, SUN_E = np.array([.5423, .5878, .6004]), np.array([8.0, 6.84, 5.49])


def shade(r, n):
    """Готовая яркость белой поверхности: небо и отскоки плюс солнце; синева тени убрана так же, как на земле и стенах."""
    a = np.maximum(r[:, :3], .002); l = a @ [.2126, .7152, .0722]; a = a + (l[:, None] - a) * .30
    return ((a + SUN_E * (r[:, 3] * np.clip(n @ SUN, 0, 1))[:, None]) / math.pi).astype(np.float32)


def calm(V, E, s):
    """Зерно расчёта в соседних вершинах одной плоскости усредняется (≈2 см): иначе ровная дверь под листвой выглядит мятой."""
    from scipy.spatial import cKDTree
    X = np.concatenate([V[:, :3], V[:, 3:6] * .5], 1).astype(np.float32); T = cKDTree(X); A = np.concatenate([np.cbrt(E), s[:, None]], 1); o = A.copy()
    for a in range(0, len(X), 400000):
        d, j = T.query(X[a:a + 400000], k=20, distance_upper_bound=.055, workers=-1); on = np.isfinite(d); w = np.where(on, np.exp(-(np.where(on, d, 0) / .022) ** 2 / 2), 0); j = np.where(on, j, 0)
        o[a:a + 400000] = (A[j] * w[..., None]).sum(1) / w.sum(1)[:, None]
    return (o[:, :3] ** 3).astype(np.float32), o[:, 3].astype(np.float32)


def basis():
    u = np.cross([0, 1, 0], SUN); u /= np.linalg.norm(u); return u, np.cross(SUN, u)


def self_sun(V, I):
    """Солнце на машине без окружения: наклон грани и собственная тень."""
    from embreex import rtcore_scene as rs
    from embreex.mesh_construction import TriangleMesh
    sc = rs.EmbreeScene(); TriangleMesh(sc, V[I][..., :3].astype(np.float32)); u, v = basis(); o = np.zeros(len(V)); X = (V[:, :3] + V[:, 3:6] * .012 + SUN * .01).astype(np.float32)
    for k in range(6):
        a = k * 2.4; r = .012 * math.sqrt((k + .5) / 6); D = SUN + u * r * math.cos(a) + v * r * math.sin(a); o += sc.run(X, np.repeat((D / np.linalg.norm(D))[None].astype(np.float32), len(X), 0)) < 0
    return o / 6 * np.clip(V[:, 3:6] @ SUN, 0, 1)


def car_sun(d, V):
    """Тени соседей на каждой машине: карта 256×256 поперёк солнечных лучей, 2 см на точку."""
    c = (V[:, 14] - 10).astype(int); u, v = basis(); n = 256; g = ((np.arange(n) + .5) / n - .5); X = []
    for k in range(c.max() + 1):
        q = V[c == k, :3]; o = (q.min(0) + q.max(0)) / 2; R = np.linalg.norm(q - o, axis=1).max(); X.append(o + SUN * (R + .02) + (g[None, :, None] * u + g[:, None, None] * v) * CAR_SPAN)
    X = np.stack(X).reshape(-1, 3); r = trace(d, X, np.repeat(SUN[None], len(X), 0), np.full(len(X), .01), 20, 1, 'cs'); np.save(d + '/car_sun.npy', r[:, 3].reshape(-1, n, n).astype(np.float32)); print('карты теней машин', r[:, 3].mean().round(2))


CAR_SPAN = 5.6


def export(d, P, O):
    """Раскладывает треугольники по кускам (клетка 8 м или машина) для упрощения в props_lod.mjs."""
    for name, sets in (('props', (0, 1)), ('cars', (2,))):
        V, I, o = [], [], 0
        for b in sets:
            q = np.concatenate([P[f'v{b}'], O[f'e{b}'], O[f's{b}'][:, None]], 1).astype(np.float32); V.append(q); I.append(P[f'i{b}'].astype(np.int64) + o); o += len(q)
        V, I = np.concatenate(V), np.concatenate(I)
        if name == 'cars':
            c = (V[I[:, 0], 14] - 10).astype(int)
        else:
            t = np.floor((V[I][..., [0, 2]].mean(1) + 128) / CELL).astype(int); c = t[:, 1] * 64 + t[:, 0]
        k = np.argsort(c, kind='stable'); I, c = I[k], c[k]; u, a, n = np.unique(c, return_index=True, return_counts=True)
        V.tofile(f'{d}/lod_{name}.v'); I.astype(np.uint32).tofile(f'{d}/lod_{name}.i'); json.dump([[int(x), int(y), int(z)] for x, y, z in zip(u, a, n)], open(f'{d}/lod_{name}.json', 'w')); print(name, len(u), 'кусков')


if __name__ == '__main__':
    d = sys.argv[1]; t0 = time.time()
    if sys.argv[2] == 'gather':
        gather(d)
    else:
        P = np.load(d + '/props.npz'); O = {}
        P = {k: P[k] for k in P.files}

        def points(V, I):
            C = V[I][..., :3].mean(1); s = np.zeros((len(V), 3)); k = np.zeros(len(V))
            for j in range(3):
                np.add.at(s, I[:, j], C); np.add.at(k, I[:, j], 1)
            t = s / np.maximum(k, 1)[:, None] - V[:, :3]; l = np.linalg.norm(t, axis=1)
            return V[:, :3] + t * (np.minimum(.12 * l, .012) / np.maximum(l, 1e-6))[:, None] + V[:, 3:6] * .004   # чуть внутрь грани: угол коробки не попадает в стену

        def lit(V, X, ns, tag):
            q = np.unique(np.round(np.concatenate([X * 200, V[:, 3:6] * 20], 1)).astype(np.int32), axis=0, return_index=True, return_inverse=True); ix, iv = q[1], q[2].reshape(-1)
            return trace(d, X[ix], V[ix, 3:6], np.full(len(ix), .006), ns, 72, tag)[iv]
        for b in (0, 1, 2):
            V, I = P[f'v{b}'].astype(np.float64), P[f'i{b}'].astype(np.int64)
            # Двери, ступени и заборы на солнце сначала режутся ровно: пятно света мельче исходной грани, по её углам его не заметить.
            for _ in range(4 if b < 2 else 0):
                on = (V[:, 1] < 3.4) & (V[:, 3:6] @ SUN > .06) & (V[:, 14] == 0)
                e = np.stack([on[I[:, x]] & on[I[:, y]] & (np.linalg.norm(V[I[:, x], :3] - V[I[:, y], :3], axis=1) > .13) for x, y in ((0, 1), (1, 2), (2, 0))], 1)
                V, I = split(V, I, e)
            print('  вершин после ровной сетки', len(V), flush=True); X = points(V, I); r = lit(V, X, 16 if b < 2 else 1, f'pl{b}')
            # Там, где по грани проходит граница тени, сетка гуще: тень ветки на ступеньке или двери остаётся тенью ветки.
            for L in (.09, .07, .055, .034) if b < 2 else ():
                q = r[:, 3] * np.clip(V[:, 3:6] @ SUN, 0, 1); g = np.cbrt(np.maximum(shade(r, V[:, 3:6]).mean(1), 0) / 4)
                e = np.stack([((np.abs(q[I[:, x]] - q[I[:, y]]) > (.16 if L > .05 else .30)) | (np.abs(g[I[:, x]] - g[I[:, y]]) > (.040 + .02 * (L < .08) if L > .05 else 9))) & (np.linalg.norm(V[I[:, x], :3] - V[I[:, y], :3], axis=1) > L) for x, y in ((0, 1), (1, 2), (2, 0))], 1)
                n = len(V); V, I = split(V, I, e); r = np.concatenate([r, lit(V[n:], points(V, I)[n:], 16, f'pl{b}')]); print('  граница тени: вершин добавлено', len(V) - n, flush=True)
            P[f'v{b}'], P[f'i{b}'] = V.astype(np.float32), I.astype(np.uint32); sv = r[:, 3]
            if b == 2:                                              # у машин солнце отдельно: своя тень — в вершинах, тень деревьев и домов — картой
                r = r.copy(); r[:, 3] = 0; sv = self_sun(V, I)
            E = shade(r, V[:, 3:6])
            inner = V[:, 14] == 1; E[inner] = np.array([.42, .38, .32]) * V[inner, 15:16]; E[V[:, 14] == 2] = [2.2, 2.0, 1.6]
            if b < 2:
                E, sv = calm(V, E, sv)
            O[f'e{b}'], O[f's{b}'] = E, sv.astype(np.float32); print(b, len(V), 'вершин', f'{time.time() - t0:.0f} с', flush=True)
        car_sun(d, P['v2'])
        np.savez(d + '/props_light.npz', **O)
        export(d, P, O)
