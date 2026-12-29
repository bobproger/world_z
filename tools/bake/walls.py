"""Фасады по страницам: walls.py <.cache/v3>. Плоскость стены и откосы проёмов раскладываются на одну развёртку:
откос «отгибается» внутрь пустого места окна, поэтому швов и растяжек нет. Свет считает трассировщик в точках стены."""
import json, os, subprocess, sys, time
import numpy as np
import numba as nb
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import scene  # noqa: E402

N, G = 1024, 8                                   # сторона страницы и поле
SKY, SUN = 8, 2                                  # шаг точек рассеянного света и солнца в точках страницы
BUILD = ['b_west', 'b_north', 'b_south', 'b_east', 'b_northend', 'b_southend']
SEAL = np.array([.41, .41, .41])


def grid(f):
    """Страницы фасада: внизу 5 мм на точку, выше человеческого роста — 1 см, задние стены целиком."""
    L, back = f['L'], f['rect']['ppm'] < 20
    if back:
        s = 15.4; return [(k * s, -.4, s) for k in range(int(np.ceil(L / s)))]
    a, b = 4.98, 10.42
    return [(k * a, -.4, a) for k in range(int(np.ceil(L / a)))] + [(k * b, -.4 + a, b) for k in range(int(np.ceil(L / b)))]


def comps(I, n):
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    e = np.concatenate([I[:, [0, 1]], I[:, [1, 2]]])
    return connected_components(coo_matrix((np.ones(len(e)), (e[:, 0], e[:, 1])), (n, n)), False)[1]


def split(P, box):
    """Обрезает треугольник (вершины × столбцы, первые два — место на развёртке) прямоугольником страницы."""
    x0, y0, x1, y1 = box
    for ax, v, sg in ((0, x0, 1), (0, x1, -1), (1, y0, 1), (1, y1, -1)):
        d = (P[:, ax] - v) * sg; out = []
        for i in range(len(P)):
            j = (i + 1) % len(P)
            if d[i] >= 0:
                out.append(P[i])
            if (d[i] > 0) != (d[j] > 0) and d[i] != d[j]:
                out.append(P[i] + (P[j] - P[i]) * d[i] / (d[i] - d[j]))
        if len(out) < 3:
            return None
        P = np.array(out)
    return P


@nb.njit(cache=True, fastmath=True)
def raster(T, Q, x0, y0, s, n, g, Z, O):
    """T — место на развёртке, Q — столбцы вершин; пишет ближайший к зрителю слой (по Q[..., 2])."""
    k = (n - 2 * g) / s
    for t in range(T.shape[0]):
        ax, ay = (T[t, 0, 0] - x0) * k + g, (T[t, 0, 1] - y0) * k + g
        bx, by = (T[t, 1, 0] - x0) * k + g, (T[t, 1, 1] - y0) * k + g
        cx, cy = (T[t, 2, 0] - x0) * k + g, (T[t, 2, 1] - y0) * k + g
        a = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay)
        if abs(a) < 1e-9:
            continue
        i0, i1 = max(0, int(np.floor(min(ax, bx, cx) - .5))), min(n - 1, int(np.ceil(max(ax, bx, cx) + .5)))
        j0, j1 = max(0, int(np.floor(min(ay, by, cy) - .5))), min(n - 1, int(np.ceil(max(ay, by, cy) + .5)))
        for j in range(j0, j1 + 1):
            for i in range(i0, i1 + 1):
                px, py = i + .5, j + .5
                u = ((bx - px) * (cy - py) - (cx - px) * (by - py)) / a
                v = ((cx - px) * (ay - py) - (ax - px) * (cy - py)) / a
                w = 1 - u - v
                if u < -1e-4 or v < -1e-4 or w < -1e-4:
                    continue
                z = u * Q[t, 0, 2] + v * Q[t, 1, 2] + w * Q[t, 2, 2]
                if z > Z[j, i]:
                    Z[j, i] = z
                    for c in range(Q.shape[2]):
                        O[j, i, c] = u * Q[t, 0, c] + v * Q[t, 1, c] + w * Q[t, 2, c]


def load(d):
    """Треугольники фасадов: развёртка, местные координаты, нормаль, цвет, износ и вид (0 — стена, 1 — бетон скола, 2 — цоколь, 3 — шов)."""
    F = json.load(open('.cache/world/raw/facades.json')); own = [range(0, 4), range(4, 8), range(8, 12), range(12, 16), range(16, 20), range(20, 24)]
    out, rest = {}, []
    names = ['b_west', 'b_north', 'b_south', 'b_east', 'b_northend', 'b_southend']
    for name, fs in zip(names, own):
        parts = [p for p in scene.geo(d, name) if p['node'] == 'base']
        for p in parts:
            tint, mat = p['tint'], p['mat']
            I = p['i']
            seal = mat == 'painted' and (np.abs(tint[:, :3] - SEAL).max(1) < .02) & (tint[:, 3] < .1)
            if mat in ('plaster', 'plinth'):
                use = np.ones(len(I), bool)
            elif mat == 'painted':
                use = seal[I].all(1)
            else:
                continue
            best = np.full(len(I), -1); loc = {}
            for fi in fs:
                M = np.array(F[fi]['M']); R, t = M[:3, :3], M[:3, 3]
                L = (p['v'] - t) @ R; n = p['n'] @ R; loc[fi] = (L, n)
                ok = (L[:, 0] > -.03) & (L[:, 0] < F[fi]['L'] + .03) & (L[:, 2] < .075) & (L[:, 2] > -.2) & (n[:, 2] > -.3)
                best[ok[I].all(1) & (best < 0) & use] = fi
            for fi in fs:
                T = I[best == fi]
                if not len(T):
                    continue
                L, n = loc[fi]
                fl = np.cross(L[T[:, 1]] - L[T[:, 0]], L[T[:, 2]] - L[T[:, 0]]); fl /= np.linalg.norm(fl, axis=1)[:, None] + 1e-12
                c = comps(T, len(L)); cu = np.unique(T)
                lo, hi = np.full((c.max() + 1, 2), 1e9), np.full((c.max() + 1, 2), -1e9)
                np.minimum.at(lo, c[cu], L[cu, :2]); np.maximum.at(hi, c[cu], L[cu, :2])
                V = L[T]; U = V[..., :2].copy()                              # треугольник × вершина × xy
                side = (np.abs(fl[:, 2]) < .35) & (V[..., 2].min(1) < -.05)  # откосы проёмов
                dep = np.maximum(-V[..., 2], 0)
                cc = c[T]
                for ax in (0, 1):
                    o = 1 - ax
                    m = side & (np.abs(fl[:, ax]) > .5)
                    U[m, :, ax] += np.sign(fl[m, ax])[:, None] * dep[m]
                    mid = (lo[cc][m][..., o] + hi[cc][m][..., o]) / 2; hf = np.maximum((hi[cc][m][..., o] - lo[cc][m][..., o]) / 2, .05)
                    U[m, :, o] = mid + (V[m][..., o] - mid) * np.maximum(hf - dep[m], .02) / hf
                k = np.zeros(len(L)) if mat == 'plaster' else np.where(tint[:, 3] > .5, 2, 1) if mat == 'plinth' else np.full(len(L), 3)
                k = np.where((mat == 'plinth') & (np.abs(tint[:, 0] - .78) < .02) & (tint[:, 3] < .5), 1, k) if mat == 'plinth' else k
                Q = np.concatenate([V, n[T], tint[T][..., :3], p['paint'][T], k[T][..., None]], -1)
                out.setdefault(fi, []).append((U, Q))
            left = use & (best < 0)
            if left.any():
                rest.append((name, mat, I[left]))
    return F, {k: (np.concatenate([a for a, _ in v]).astype(np.float64), np.concatenate([b for _, b in v]).astype(np.float64)) for k, v in out.items()}, rest


def rasterize(UQ, pg, n=N, g=G):
    x0, y0, s = pg
    U, Q = UQ; m = (U[..., 0].max(1) > x0 - .2) & (U[..., 0].min(1) < x0 + s + .2) & (U[..., 1].max(1) > y0 - .2) & (U[..., 1].min(1) < y0 + s + .2)
    Z = np.full((n, n), -1e9, np.float32); O = np.zeros((n, n, Q.shape[2]), np.float32)
    raster(U[m], Q[m], x0, y0, s, n, g, Z, O)
    return O, Z > -1e8


if __name__ == '__main__':
    d = sys.argv[1]; t0 = time.time()
    F, S, rest = load(d)
    print('вне развёртки', [(a, b, len(c)) for a, b, c in rest])
    pages, V, I, first = [], [], [], []
    base = 0
    for fi in sorted(S):
        U, Q = S[fi]; M = np.array(F[fi]['M'])
        for pg in grid(F[fi]):
            x0, y0, s = pg; box = (x0, y0, x0 + s, y0 + s)
            out = (U[..., 0].min(1) >= box[2]) | (U[..., 0].max(1) <= box[0]) | (U[..., 1].min(1) >= box[3]) | (U[..., 1].max(1) <= box[1])
            ins = (U[..., 0].min(1) >= box[0]) & (U[..., 0].max(1) <= box[2]) & (U[..., 1].min(1) >= box[1]) & (U[..., 1].max(1) <= box[3])
            W = [np.concatenate([U[ins], Q[ins][..., :3]], -1).reshape(-1, 5)]; J = [np.arange(3 * ins.sum()).reshape(-1, 3)]; n = 3 * int(ins.sum())
            for t in np.nonzero(~out & ~ins)[0]:
                p = split(np.concatenate([U[t], Q[t][:, :3]], -1), box)
                if p is None:
                    continue
                m = len(p); W.append(p); J.append(n + np.stack([np.zeros(m - 2, int), np.arange(1, m - 1), np.arange(2, m)], 1)); n += m
            W, J = np.concatenate(W), np.concatenate(J)
            if not len(J):
                continue
            k = (N - 2 * G) / N
            uv = (W[:, :2] - [x0, y0]) / s * k + G / N
            X = W[:, 2:] @ M[:3, :3].T + M[:3, 3]
            q = np.round(np.concatenate([X * 4096, uv * 65535], 1)).astype(np.int64)
            _, a, b = np.unique(q, axis=0, return_index=True, return_inverse=True)
            J = b.reshape(-1)[J]; J = J[(J[:, 0] != J[:, 1]) & (J[:, 1] != J[:, 2]) & (J[:, 0] != J[:, 2])]
            V.append(np.concatenate([X[a], uv[a], np.full((len(a), 1), len(pages))], 1).astype(np.float32)); I.append(J + base); base += len(a)
            pages.append(dict(f=fi, x=x0, y=y0, s=s, n=int(J.size)))
    np.savez(d + '/wall_mesh.npz', v=np.concatenate(V), i=np.concatenate(I).astype(np.uint32))
    json.dump(pages, open(d + '/wall_pages.json', 'w'))
    print('страниц', len(pages), 'вершин', base, 'треугольников', sum(len(i) for i in I), f'{time.time() - t0:.0f} с', flush=True)
    # Точки света: по сетке страницы, в настоящих местах стены и откосов.
    for name, step, ns, nk in (('sky', SKY, 0, 192), ('sun', SUN, 24, 0)):
        t1 = time.time(); R = []; K = []; h = step // 2
        for j, pg in enumerate(pages):
            O, ok = rasterize(S[pg['f']], (pg['x'], pg['y'], pg['s']))
            M = np.array(F[pg['f']]['M']); o, m = O[h::step, h::step], ok[h::step, h::step]
            q = o[m]; nl = q[:, 3:6] / (np.linalg.norm(q[:, 3:6], axis=1)[:, None] + 1e-9)
            X = (q[:, :3] + nl * .004) @ M[:3, :3].T + M[:3, 3]
            R.append(np.concatenate([X, nl @ M[:3, :3].T, np.full((len(q), 1), pg['s'] / N * step * .5)], 1).astype(np.float32)); K.append(m)
        np.concatenate(R).tofile(d + '/wl.in')
        subprocess.run([d + '/light', 'points', d + '/scene.bin', d + '/sky.f32', d + '/cfg.bin', d + '/probes.bin', d + '/wl.in', d + '/wl.out', str(ns), str(nk)], check=True, stdout=subprocess.DEVNULL)
        r = np.fromfile(d + '/wl.out', '<f4').reshape(-1, 4); n = N // step; e = 0
        A = np.zeros((len(pages), n, n, 3 if ns == 0 else 1), np.float16 if ns == 0 else np.uint8)
        for j, m in enumerate(K):
            c = int(m.sum()); A[j][m] = r[e:e + c, :3] if ns == 0 else (np.clip(r[e:e + c, 3:], 0, 1) * 255 + .5); e += c
        np.save(f'{d}/wl_{name}.npy', A); np.save(f'{d}/wl_{name}_ok.npy', np.stack(K)); os.remove(d + '/wl.in'); os.remove(d + '/wl.out')
        print(name, len(r), 'точек', f'{time.time() - t1:.0f} с', flush=True)
