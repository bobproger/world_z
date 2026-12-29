"""Сборка запечённого квартала в public/assets/v3: страницы, геометрия, небо, стёкла. assemble.py <.cache/v3> [части…]"""
import json, math, os, pickle, shutil, sys
import cv2
import numpy as np
from scipy import ndimage as ndi
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pages, scene  # noqa: E402
from scans import lin, srgb  # noqa: E402

OUT = 'public/assets/v3'
NA, NB, FA, FB = pages.size(1024), pages.size(512), pages.size(256), pages.size(128)


def do_ground(d, W):
    T = json.load(open(d + '/ground_tiles.json')); m = np.load(d + '/ground_mesh.npz'); v, i = m['v'], m['i']
    b = np.zeros(len(v), np.dtype([('p', '<f4', 3), ('k', 'u1', 4)])); b['p'] = v[:, :3]; b['k'][:, 0] = v[:, 6]
    open(OUT + '/ground.bin', 'wb').write(b.tobytes() + i.astype('<u4').tobytes())
    lo, hi = np.full(len(T), 1e9), np.full(len(T), -1e9); t = v[:, 3].astype(int); np.minimum.at(lo, t, v[:, 1]); np.maximum.at(hi, t, v[:, 1])
    W['ground'] = dict(verts=len(v), tiles=[[q['x'], q['z'], q['s'], round(float(a), 2), round(float(c), 2), *q['lod'][0], *q['lod'][1]] for q, a, c in zip(T, lo, hi)])


def do_walls(d, W):
    m = np.load(d + '/wall_mesh.npz'); v, i = m['v'], m['i']; P = json.load(open(d + '/wall_pages.json')); F = json.load(open('.cache/world/raw/facades.json'))
    b = np.zeros(len(v), np.dtype([('p', '<f4', 3), ('uv', '<u2', 2)])); b['p'] = v[:, :3]; b['uv'] = np.round(np.clip(v[:, 3:5], 0, 1) * 65535)
    open(OUT + '/walls.bin', 'wb').write(b.tobytes() + i.astype('<u4').tobytes())
    L, o = [], 0; pg = v[:, 5].astype(int)
    for j, q in enumerate(P):
        X = v[pg == j, :3]; n = np.array(F[q['f']]['M'])[:3, 2]
        L.append([*np.round(X.min(0), 2).tolist(), *np.round(X.max(0), 2).tolist(), *np.round(n, 4).tolist(), q['s'], o, q['n']]); o += q['n']
    W['walls'] = dict(verts=len(v), pages=L)


def do_pages(d, W):
    ng, nw = len(json.load(open(d + '/ground_tiles.json'))), len(json.load(open(d + '/wall_pages.json'))); os.makedirs(OUT + '/pages', exist_ok=True)
    A, B = [], []
    for k in range(ng + nw):
        g = k < ng; f = f'{d}/pages/' + (f'g{k}.bin' if g else f'w{k - ng}.bin'); x = open(f, 'rb').read(); n = NA + (NB if g else 0)
        assert len(x) == n + FA + (FB if g else 0), f
        open(f'{OUT}/pages/{k}.bin', 'wb').write(x[:n]); A.append(x[n:n + FA])
        if g:
            B.append(x[n + FA:])
    open(OUT + '/far.bin', 'wb').write(b''.join(A + B)); W['pages'] = dict(ground=ng, walls=nw, groundScale=.80, wallScale=1.5)


def do_sky(d, W):
    s = cv2.imread('.cache/sky/sky.hdr', -1)[..., ::-1].astype(np.float32); h, w = s.shape[:2]; q = 8.0
    a = cv2.resize(s[:h // 2], (2048, 2048), interpolation=cv2.INTER_CUBIC); a = np.maximum(a, 0)
    l = [a]
    while l[-1].shape[0] > 8:
        l.append(pages.half(l[-1]).astype(np.float32))
    open(OUT + '/sky.bin', 'wb').write(b''.join(pages.astc((np.clip(srgb(np.clip(x / q, 0, 1)), 0, 1) * 255 + .5).astype(np.uint8), 6, True) for x in l))
    lo, hi = s[int(h * .40):h // 2].mean((0, 1)), s[:int(h * .30)].mean((0, 1)); W['sky'] = dict(scale=q, low=[round(float(x), 3) for x in lo], high=[round(float(x), 3) for x in hi])


def do_props(d, W):
    for k in ('props', 'cars'):
        shutil.copy(f'{d}/out/{k}.bin', f'{OUT}/{k}.bin'); W[k] = json.load(open(f'{d}/out/{k}.json'))
    shutil.copy(d + '/out/prop_tex.bin', OUT + '/prop_tex.bin'); W['propLayers'] = 26
    e = pickle.load(open(d + '/props_extra.pickle', 'rb')); W['carsAt'] = e['cars']
    V, N, I, o = [], [], [], 0
    for v, n, i in e['wires']:
        V.append(v); N.append(n); I.append(i + o); o += len(v)
    V, N, I = np.concatenate(V), np.concatenate(N), np.concatenate(I)
    open(OUT + '/wires.bin', 'wb').write(np.concatenate([V, N], 1).astype('<f4').tobytes() + I.astype('<u4').tobytes()); W['wires'] = dict(verts=len(V), indices=int(I.size))
    p = scene.geo(d, 'ac_fan')[0]; w = json.load(open('public/assets/world.json'))
    W['fans'] = dict(v=np.round(p['v'], 4).reshape(-1).tolist(), i=p['i'].reshape(-1).tolist(), at=[[round(float(x), 3) for x in q[:4]] for q in np.array(w['instances']['ac_fan']).reshape(-1, 8)])


def do_trees(d, W):
    shutil.copy(d + '/out/trees.bin', OUT + '/trees.bin'); W['trees'] = T = json.load(open(d + '/out/trees.json'))
    names = sorted({v for q in scene.SPLIT.values() for v in q})                  # радиус рамки снимка: без одиноких веток, иначе кадр почти пуст
    for v in T['variants']:
        t = np.load(f"{d}/trees/{names[v['id']]}.npz"); q = t['leaf_p'] + t['leaf_d'] * t['leaf_s'][:, None]; v['rc'] = round(float(np.percentile(np.hypot(q[:, 0], q[:, 2]), 99.7)) + .05, 3); print(names[v['id']], v['r'], v['rc'])


def do_glass(d, W):
    """Стёкла: место на окне, комната по номеру квартиры, карта окружения по участку фасада."""
    e = pickle.load(open(d + '/props_extra.pickle', 'rb')); probes, V, I, o, C = [], [], [], 0, []
    ncar = len(e['cars']); F = json.load(open('.cache/world/raw/facades.json'))
    for v0, uv, uv1, paint, idx, X, n, car, mat in e['glass']:
        m = len(X); q = np.zeros(m, np.dtype([('p', '<f4', 3), ('n', 'i1', 4), ('w', '<f2', 4), ('r', '<f2', 4)])); q['p'] = X; q['n'][:, :3] = np.round(n * 127)
        if car >= 0:
            q['w'] = [.5, .5, 1, 1]; q['r'] = [23, .25, car, .9]
        else:
            WH = np.maximum(uv1, .3); q['w'][:, :2] = np.clip(uv / WH, 0, 1); q['w'][:, 1] = 1 - q['w'][:, 1]; q['w'][:, 2:] = WH
            apt = np.round(paint[:, 3] * 255); cur = np.round(paint[:, 2] * 7)
            # Соседние участки фасада делят одну карту: 17 метров по длине, два яруса по высоте; у задних стен карта одна.
            key = [None] * m
            for fi, f in enumerate(F):
                M = np.array(f['M']); L = (X - M[:3, 3]) @ M[:3, :3]; back = f['rect']['ppm'] < 20
                for b in np.nonzero((L[:, 0] > -.1) & (L[:, 0] < f['L'] + .1) & (np.abs(L[:, 2]) < 1.3))[0]:
                    if key[b] is None or abs(L[b, 2]) < key[b][1]:
                        key[b] = ((fi, 0 if back else int(L[b, 0] // 17.4), 0 if back else int(L[b, 1] > 5.5)), abs(L[b, 2]), M[:3, 2])
            tri = idx[:, 0]; tk = {}
            for a in idx:                                       # карта одна на треугольник
                k = key[a[0]]
                for b in a:
                    tk.setdefault(int(b), key[b] or k)
            for b, (k, _, fn) in tk.items():
                j = next((j for j, p in enumerate(probes) if p['k'] == k), -1)
                if j < 0:
                    j = len(probes); probes.append(dict(k=k, s=np.zeros(3), n=fn, c=0))
                probes[j]['s'] += X[b]; probes[j]['c'] += 1; q['r'][b, 2] = ncar + j
            q['r'][:, 0] = (apt * 7 + cur * 3) % 23; q['r'][:, 1] = paint[:, 1]; q['r'][:, 3] = .55 + .5 * ((apt * 13) % 17) / 17
        V.append(q); I.append(idx.astype(np.int64) + o); o += m
    V, I = np.concatenate(V), np.concatenate(I); c = V['p'][I].mean(1); cell = (np.floor((c[:, 2] + 128) / 16) * 64 + np.floor((c[:, 0] + 128) / 16)).astype(int); k = np.argsort(cell, kind='stable'); I, cell = I[k], cell[k]
    for a in np.unique(cell):
        s = np.nonzero(cell == a)[0]; X = V['p'][I[s]].reshape(-1, 3); C.append([*np.round(X.min(0), 2).tolist(), *np.round(X.max(0), 2).tolist(), int(s[0] * 3), int(len(s) * 3)])
    open(OUT + '/glass.bin', 'wb').write(V.tobytes() + I.astype('<u4').tobytes())
    at = [[c[1], round(c[2] + .8, 2), c[3]] for c in e['cars']] + [[round(float(x), 2) for x in (p['s'] / p['c'] + p['n'] * .6)] for p in probes]
    W['glass'] = dict(verts=len(V), chunks=C); W['env'] = dict(at=at, cars=ncar); print('стёкол', len(I), 'карт окружения', len(at))


def do_fine(d, W):
    """Мелкое зерно для ног: плитки 0,5 м из сканов 4–8K. Крупное уже на страницах, поэтому здесь только то, что мельче 6 мм: наклон и доля цвета."""
    R = '.cache/'; n = 1024; out = []
    src = [(R + 'acg/Asphalt001_8K-JPG_Asphalt001_8K_%s.jpg', ('Color', 'Displacement'), 1.6, 1.0, .9), (R + 'ms/ms_ground_067__grass_001/%s.png', ('basecolor', 'height'), 1.6, .9, .8),
           (R + 'ms/th_gravel_concrete_002/%s.png', ('basecolor', 'height'), 1.8, .8, .8), (R + 'ms/th_grey_plaster_002/%s.png', ('basecolor', 'height'), 1.6, .7, .9)]
    for f, (cn, hn), size, kc, kn in src:
        c = lin(cv2.imread(f % cn).astype(np.float32) / 255) @ [.0722, .7152, .2126]; h = cv2.imread(f % hn, -1); h = (h[..., 0] if h.ndim == 3 else h).astype(np.float32); h /= 65535 if h.max() > 255 else 255
        q = int(c.shape[1] / size * .5); m = int(q * 1.25); y, x = (c.shape[0] - m) // 2, (c.shape[1] - m) // 3
        c, h = (cv2.resize(cv2.resize(a, c.shape[::-1])[y:y + m, x:x + m], (int(n * 1.25),) * 2, interpolation=cv2.INTER_AREA).astype(np.float32) for a in (c, h))
        t = np.log(np.maximum(c, 1e-3)); t -= cv2.GaussianBlur(t, (0, 0), 9); h = h - cv2.GaussianBlur(h, (0, 0), 14)
        b = n // 4; w = np.linspace(0, 1, b, dtype=np.float32); w = w * w * (3 - 2 * w)                        # шов плитки: край плавно переходит в продолжение
        for ax in (0, 1):
            g = []
            for a in (t, h):
                a = np.moveaxis(a, ax, 0); k = w[:, None]; z = a[:n].copy(); z[:b] = (a[n:n + b] * (1 - k) + a[:b] * k) / np.sqrt((1 - k) ** 2 + k ** 2); g.append(np.moveaxis(z, 0, ax))
            t, h = g
        t = np.clip(t * kc, -.75, .75); h /= h.std(); dx, dy = (np.roll(h, -1, k) - np.roll(h, 1, k) for k in (1, 0)); s = kn * .28
        out.append(np.stack([.5 - dx * s * .5, .5 - dy * s * .5, np.clip(np.exp(t) * .5, 0, 1), np.full_like(t, 1)], -1).clip(0, 1))
    b = b''
    for a in out:
        l = a
        while l.shape[0] >= 8:
            b += pages.astc((l * 255 + .5).astype(np.uint8), 6, False); l = (l[::2, ::2] + l[1::2, ::2] + l[::2, 1::2] + l[1::2, 1::2]) / 4
    open(OUT + '/fine.bin', 'wb').write(b); cv2.imwrite(d + '/fine.jpg', np.hstack([(cv2.resize(a[..., k], (400, 400)) * 255) for a in out for k in (0, 2)]))


def do_turf(d, W):
    F = np.load(d + '/fields.npz'); w, h = 1056, 1584; q = lambda k: cv2.resize(F[k].astype(np.float32), (w, h), interpolation=cv2.INTER_AREA)
    lawn = cv2.erode((F['inner'].astype(np.float32) > .02).astype(np.uint8), np.ones((3, 3), np.uint8)); lawn = cv2.resize(lawn.astype(np.float32), (w, h), interpolation=cv2.INTER_AREA)
    from scans import Noise
    X, Z = np.meshgrid(np.arange(w) / 12 - 38, np.arange(h) / 12 - 80); X, Z = X.astype(np.float32), Z.astype(np.float32); n1, n2, n3 = Noise(31).fbm(X, Z, .28, 4), Noise(32).fbm(X, Z, 1.3, 3), Noise(33).fbm(X, Z, .11, 3)
    e = lambda k, r: np.exp(-np.maximum(q(k), 0) / r); trod = np.clip(q('trod'), 0, 1)
    turf = np.clip(q('turf') * 1.35 - .10 + .5 * n1 + .35 * n2 - .9 * trod, 0, 1) * np.clip(lawn * 3 - 2, 0, 1)
    # Рост: косят и топчут середину, а у бордюра, стен и стволов трава стоит нетронутой.
    grow = .16 + .42 * n1 + .30 * n3 + .22 * n2 + .42 * e('inner', .16) * (1 + 2 * n2) + .30 * e('near', .45) + .38 * e('walld', .5) - .30 * trod; dry = np.clip(grow, .03, 1)
    H = cv2.resize(np.load(d + '/height.npy'), (w, h), interpolation=cv2.INTER_AREA).astype('<f2')
    open(OUT + '/turf.bin', 'wb').write((np.stack([turf, dry], -1) * 255 + .5).astype(np.uint8).tobytes() + H.tobytes()); W['turf'] = dict(dims=[w, h], hdims=[w, h]); print('густота', turf.mean())


def do_rooms(d, W):
    b = b''
    for k in range(24):
        f = f'{d}/rooms/room{k:02d}.npz'
        if k == 23 or not os.path.exists(f):                                 # салон машины: темнота и спинки сидений
            Y, X = np.mgrid[0:512, 0:512] / 512; c = np.full((512, 512, 3), .020, np.float32) * (1.6 - Y[..., None]); seat = (np.abs(X - .5) > .07) & (np.abs(X - .5) < .30) & (Y > .52 + .5 * (np.abs(np.abs(X - .5) - .185) / .115) ** 6 * .1); c[seat] = (.012, .012, .013); z = np.where(seat, .25, .6).astype(np.float32)
        else:
            q = np.load(f); c = q['c'][::-1]; z = q['z'][::-1]; bad = (z >= 4) | (z < .1); near = ndi.distance_transform_edt(bad, return_distances=False, return_indices=True)
            m = cv2.resize(bad.astype(np.float32), (512, 512)) > .01; j = ndi.distance_transform_edt(m, return_distances=False, return_indices=True); c = c[j[0], j[1]]; z = cv2.resize(z[near[0], near[1]].astype(np.float32), (512, 512))
        l = np.concatenate([lin_store(np.clip(c, 0, 1)), np.clip(z / 5, 0, 1)[..., None]], -1); lv = l
        for _ in range(7):
            b += pages.astc((np.concatenate([np.clip(srgb(lv[..., :3]), 0, 1), lv[..., 3:]], -1) * 255 + .5).astype(np.uint8), 6, True); lv = (lv[::2, ::2] + lv[1::2, ::2] + lv[::2, 1::2] + lv[1::2, 1::2]) / 4
    open(OUT + '/rooms.bin', 'wb').write(b)


lin_store = lambda c: c


def spread(rgb, a):
    """Дальше листьев цвет растекается от соседей: на краю кроны нет тёмной каймы."""
    P, K, st = rgb * a, a.copy(), []
    while P.shape[0] % 2 == 0 and P.shape[1] % 2 == 0 and len(st) < 5:
        st.append((P, K)); P, K = pages.half(P).astype(np.float32), pages.half(K).astype(np.float32)
    F = P / np.maximum(K, 1e-4); F[K[..., 0] < 1e-4] = (P.sum((0, 1)) / max(K.sum(), 1e-4))
    for P, K in reversed(st):
        F = cv2.resize(F, P.shape[1::-1], interpolation=cv2.INTER_LINEAR); m = np.clip(K * 8, 0, 1); F = F * (1 - m) + P / np.maximum(K, 1e-4) * m
    return F


SHOTS = dict(size=[1792, 1280], levels=6, tree=(448, 640, 24), bush=(256, 208, 16), light=768, tl=(192, 256, 12), bl=(160, 128, 8))


def crown_shot(job):
    """Кадр породы: яркость листа делится на среднюю вокруг, остаётся рисунок. Среднюю яркость даёт карта света каждого дерева."""
    c, s = job; q = c.astype(np.float32) / 255; L, a = q[..., :3] ** 2 * 4, q[..., 3:]
    B = lambda x: cv2.GaussianBlur(x, (0, 0), s).reshape(x.shape)
    m = B(L * a) / np.maximum(B(a), 1e-3)
    return np.concatenate([np.clip(L / np.maximum(m, 1e-3) / 4, 0, 1), a], -1)


def crown_layer(job):
    """Слой снимков: уровни с учётом прозрачности."""
    cells, cols, w, h, s = job; A = np.zeros((SHOTS['size'][1], SHOTS['size'][0], 4), np.float32)
    for i, c in enumerate(cells):
        y, x = i // cols * h, i % cols * w; A[y:y + h, x:x + w] = crown_shot((c, s))
    rgb, a = A[..., :3], A[..., 3:]; b = b''
    for l in range(SHOTS['levels']):
        b += pages.astc((np.concatenate([np.sqrt(np.clip(spread(rgb, a), 0, 1)), a], -1) * 255 + .5).astype(np.uint8), 6, False)
        if l < SHOTS['levels'] - 1:
            a2 = pages.half(a).astype(np.float32); rgb = pages.half(rgb * a).astype(np.float32) / np.maximum(a2, 1e-4); a = a2
    return b


def light_layer(job):
    cells, cols, w, h = job; n = SHOTS['light']; A = np.zeros((n, n, 3), np.float32)
    for i, c in enumerate(cells):
        q = c.astype(np.float32) / 255; a = q[..., 3:]; F = spread(q[..., :3] ** 2, a); a = a + .02
        F = cv2.GaussianBlur(F * a, (0, 0), 2.5) / cv2.GaussianBlur(a, (0, 0), 2.5)[..., None]; y, x = i // cols * h, i % cols * w
        A[y:y + h, x:x + w] = cv2.resize(F, (w, h), interpolation=cv2.INTER_AREA)
    return pages.astc((np.sqrt(np.clip(A, 0, 1)) * 255 + .5).astype(np.uint8), 6, False)


def do_crowns(d, W):
    from concurrent.futures import ProcessPoolExecutor
    S = SHOTS; vs = {v['id']: v for v in W['trees']['variants']}; bush = lambda v: vs[v]['h'] < 4; J, G, shots, first = [], [], [], [0] * (max(vs) + 1)
    read = lambda f, w, h, n: np.fromfile(f, np.uint8).reshape(n, h, w, 4) if os.path.exists(f) and os.path.getsize(f) == w * h * n * 4 else np.zeros((n, h, w, 4), np.uint8)
    for is_bush, hi, lo, pre in ((False, S['tree'], S['tl'], 9.3), (True, S['bush'], S['bl'], 6.4)):
        w, h, n = hi; X = []
        for v in sorted(vs):
            if bush(v) == is_bush:
                first[v] = len(X) * n; X.append(read(f'{d}/crowns/v{v}.raw', *hi))
        x = np.concatenate(X); cols, rows = S['size'][0] // w, S['size'][1] // h; shots.append([cols, rows, n, len(J)]); print('пород', len(X), 'снимков', len(x))
        J += [(x[i:i + cols * rows], cols, w, h, pre) for i in range(0, len(x), cols * rows)]
        w, h, n = lo; x = np.concatenate([read(f'{d}/crowns/t{i}.raw', *lo) for i, q in enumerate(W['trees']['inst']) if bush(q['v']) == is_bush]); cols, rows = S['light'] // (w // 4), S['light'] // (h // 4)
        shots.append([cols, rows, n, len(G)]); G += [(x[i:i + cols * rows], cols, w // 4, h // 4) for i in range(0, len(x), cols * rows)]
    with ProcessPoolExecutor(3) as ex:
        A, B = list(ex.map(crown_layer, J)), list(ex.map(light_layer, G))
    open(OUT + '/crowns.bin', 'wb').write(b''.join(A)); open(OUT + '/crown_light.bin', 'wb').write(b''.join(B))
    W['crowns'] = dict(size=S['size'], levels=S['levels'], layers=len(J), lightSize=S['light'], lightLayers=len(G), shots=shots, first=first)
    print('снимков', len(J), 'слоёв', sum(map(len, A)) // 1000, 'КБ; свет', len(G), 'слоёв', sum(map(len, B)) // 1000, 'КБ', shots, first)


def do_env(d, W):
    """Карты окружения: octa_env из снимков самой игры (env.mjs), а до первой съёмки — просто небо и земля."""
    n = len(W['env']['at']); f = d + '/env.npy'; A = np.load(f) if os.path.exists(f) else None; b = b''
    if A is None or len(A) != n:
        v, u = np.mgrid[0:512, 0:512]; p = np.stack([u, v], -1) + .5; p = (p / 512 - .5) / .492; y = 1 - np.abs(p[..., 0]) - np.abs(p[..., 1]); t = np.clip(y * 1.5 + .3, 0, 1)[..., None]
        s = np.array(W['sky']['low']) * (1 - t) + np.array(W['sky']['high']) * t; s = np.where(y[..., None] < 0, .10, s).astype(np.float32); A = np.stack([s] * n); print('карты окружения временные')
    cs = np.load(d + '/car_sun.npy') if os.path.exists(d + '/car_sun.npy') else []
    for i, a in enumerate(A):
        l = np.concatenate([a.astype(np.float32), cv2.resize(cs[i], (512, 512), interpolation=cv2.INTER_CUBIC)[..., None].clip(0, 1) ** 2 * 6 if i < len(cs) else np.full((512, 512, 1), 6, np.float32)], -1)
        for _ in range(7):
            b += pages.astc((np.sqrt(np.clip(l / 6, 0, 1)) * 255 + .5).astype(np.uint8), 6, False); l = (l[::2, ::2] + l[1::2, ::2] + l[::2, 1::2] + l[1::2, 1::2]) / 4
    open(OUT + '/env.bin', 'wb').write(b)


def do_litter(d, W):
    W['litter'] = json.load(open(d + '/out/litter.json')); shutil.copy(d + '/out/litter.bin', OUT + '/litter.bin')


PARTS = dict(litter=do_litter, ground=do_ground, walls=do_walls, pages=do_pages, sky=do_sky, props=do_props, trees=do_trees, glass=do_glass, fine=do_fine, turf=do_turf, rooms=do_rooms, crowns=do_crowns, env=do_env)
if __name__ == '__main__':
    d = sys.argv[1]; os.makedirs(OUT, exist_ok=True); f = OUT + '/v3.json'; W = json.load(open(f)) if os.path.exists(f) else {}
    for k in sys.argv[2:] or PARTS:
        PARTS[k](d, W); print(k, 'готово', flush=True)
    json.dump(W, open(f, 'w'), ensure_ascii=False, separators=(',', ':'))
