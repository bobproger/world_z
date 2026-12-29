"""Деревья для игры: tree_pack.py <.cache/v3>. Лист — 16 байт в текстуре, свет листа — 2 байта на каждое дерево квартала.
Листья лежат в случайном порядке: первые N листьев дают то же дерево реже, поэтому уровень детализации меняется без скачка."""
import json, math, os, sys, time
import cv2
import numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pages, scene  # noqa: E402
from prop_tex import LAYERS  # noqa: E402
from props import SUN, trace  # noqa: E402
W = 4096


def octa(n):
    n = n / (np.abs(n).sum(1)[:, None] + 1e-9); x, y = n[:, 0].copy(), n[:, 1].copy(); m = n[:, 2] < 0
    x[m], y[m] = (1 - np.abs(n[m, 1])) * np.where(n[m, 0] < 0, -1, 1), (1 - np.abs(n[m, 0])) * np.where(n[m, 1] < 0, -1, 1); return np.stack([x, y], 1)


s8 = lambda a: (np.clip(np.round(a * 127), -127, 127).astype(np.int32) & 255).astype(np.uint32)
u = lambda a, m: np.clip(np.round(a), 0, m).astype(np.uint32)

if __name__ == '__main__':
    d = sys.argv[1]; t0 = time.time(); w = json.load(open('public/assets/world.json')); outl = np.load(d + '/trees/outlines.npz')
    # Форма листа: восемь точек на ячейку — uv и место относительно черешка.
    S = np.zeros((40, 8, 4), np.float32)
    for k, name in enumerate(scene.ORDER):
        O = outl[name]; b, t = O[:, 0], O[:, 4]; H = b[:, 1] - t[:, 1]
        S[k * 8:k * 8 + 8, :, 0] = (np.arange(8)[:, None] + O[..., 0]) * 128 / 1024; S[k * 8:k * 8 + 8, :, 1] = (k + O[..., 1]) * 128 / 1024
        S[k * 8:k * 8 + 8, :, 2] = (O[..., 0] - b[:, None, 0]) / H[:, None]; S[k * 8:k * 8 + 8, :, 3] = (b[:, None, 1] - O[..., 1]) / H[:, None]
    leaf, wv, wi, var, pts = [], [], [], {}, {}
    nl = nv = ni = 0
    for name in sorted({v for q in scene.SPLIT.values() for v in q}):
        t = np.load(f'{d}/trees/{name}.npz'); n = len(t['leaf_p']); P = t['leaf_p']
        lo, hi = P.min(0) - .02, P.max(0) + .02; ext = float((hi - lo).max())
        q = u((P - lo) / ext * 65535, 65535); D, Nn = octa(t['leaf_d']), octa(t['leaf_n']); r = np.random.default_rng(n)
        T = np.zeros((n, 4), np.uint32)
        T[:, 0] = q[:, 0] | q[:, 1] << 16; T[:, 1] = q[:, 2] | u(t['leaf_s'] / .25 * 255, 255) << 16 | (t['leaf_cell'].astype(np.uint32) + int(t['kind']) * 8) << 24
        T[:, 2] = s8(D[:, 0]) | s8(D[:, 1]) << 8 | s8(Nn[:, 0]) << 16 | s8(Nn[:, 1]) << 24
        T[:, 3] = u(t['leaf_phase'] / 6.2832 % 1 * 255, 255) | u(np.clip(.5 + r.normal(0, .17, n), 0, 1) * 255, 255) << 8 | u(np.clip(.5 + r.normal(0, .2, n), 0, 1) * 255, 255) << 16
        leaf.append(T)
        # Точки света дерева: ствол и ветви каждые 12 см с двух-трёх сторон.
        V0, N0 = np.concatenate([t[f'wood{l}_v'] for l in (0, 1)]), np.concatenate([t[f'wood{l}_n'] for l in (0, 1)])
        cell = .12 if P[:, 1].max() > 3 else .06
        _, ix = np.unique(np.concatenate([np.round(V0 / cell), np.sign(np.round(N0 * 1.4))], 1).astype(np.int32), axis=0, return_index=True)
        K = np.concatenate([V0[ix], N0[ix] * cell * 1.2], 1); kd = cKDTree(K)
        lods = []
        for l in range(4):
            v, nn, uv, a, I = (t[f'wood{l}_{x}'] for x in ('v', 'n', 'uv', 'paint', 'i')); m = len(v); j = kd.query(np.concatenate([v, nn * cell * 1.2], 1))[1]
            lay, tile, _ = LAYERS[str(t['bark'])]; B = np.zeros(m, np.dtype([('p', '<f4', 3), ('uv', '<i2', 2), ('k', '<u2'), ('l', 'u1'), ('a', 'u1')]))
            B['p'] = v; q_ = uv / tile; q_ = q_ - np.floor(q_.min(0)); B['uv'] = np.clip(np.round(q_ * 1024), -32768, 32767); B['k'] = j; B['l'] = lay; B['a'] = u(np.clip(a[:, 0] * (1 - .45 * np.exp(-np.maximum(v[:, 1], 0) / .5)), 0, 1) * 255, 255)
            wv.append(B.tobytes()); wi.append((I.reshape(-1) + nv).astype('<u4')); lods.append([ni, int(I.size)]); nv += m; ni += I.size
        var[name] = dict(id=len(var), leaf=nl, n=n, lo=[round(float(x), 4) for x in lo], ext=round(ext, 4), wood=lods, k=len(K), r=float(t['radius']), h=float(t['height']), y=float(P[:, 1].min()))
        pts[name] = (t['leaf_p'] + t['leaf_d'] * t['leaf_s'][:, None] * .5, K, V0[ix], N0[ix]); nl += n
    L = np.concatenate(leaf); H = math.ceil(len(L) / W); L = np.concatenate([L, np.zeros((H * W - len(L), 4), np.uint32)])
    inst, X, Nr, at = [], [], [], 0
    for name, M, q, k in scene.plants(w):
        lp, _, kv, kn = pts[name]; R = M[:3, :3]; s = float(q[4]); n = len(lp)
        X.append(np.concatenate([kv @ R.T + M[:3, 3], lp @ R.T + M[:3, 3]]).astype(np.float32)); Nr.append(np.concatenate([kn @ (R / s).T, np.zeros((n, 3))]).astype(np.float32))
        inst.append(dict(v=var[name]['id'], at=at, m=[round(float(x), 4) for x in q[:7]])); at += len(kv) + n
    X, Nr = np.concatenate(X), np.concatenate(Nr); print('точек света', len(X), f'{time.time() - t0:.0f} с', flush=True)
    r = trace(d, X, Nr, np.full(len(X), .02), 10, 40, 'tl'); print('свет', f'{time.time() - t0:.0f} с', flush=True)
    a = np.maximum(r[:, :3], 0) @ [.2126, .7152, .0722]; wood = np.abs(Nr).sum(1) > .5
    sv = np.where(wood, r[:, 3] * np.clip(Nr @ SUN, 0, 1), r[:, 3])
    # Общий оттенок рассеянного света у каждого растения свой: у стены теплее, под небом холоднее.
    e = [i['at'] for i in inst] + [at]
    for i, x, y in zip(inst, e, e[1:]):
        c = np.maximum(r[x:y, :3], 0).mean(0); l = c @ [.2126, .7152, .0722]; c = c / max(l, 1e-4); i['c'] = [round(float(q), 3) for q in 1 + (c - 1) * .7]
    LT = np.stack([np.sqrt(np.clip(a / 8, 0, 1)) * 255 + .5, np.clip(sv, 0, 1) * 255 + .5], 1).astype(np.uint8); LH = math.ceil(at / W); LT = np.concatenate([LT, np.zeros((LH * W - at, 2), np.uint8)])
    c = cv2.imread(d + '/trees/leaves_c.png')[..., ::-1]; q = np.zeros((1024, 1024, 3), np.uint8); q[:640] = c; q[640:] = c[-1:]
    from scans import lin, srgb
    tex = b''.join(pages.astc((np.clip(srgb(x), 0, 1) * 255 + .5).astype(np.uint8), 6, True) for x in pages.levels(lin(q.astype(np.float32) / 255), 64))
    B = [('leaf', L.astype('<u4').tobytes()), ('shape', S.tobytes()), ('woodV', b''.join(wv)), ('woodI', b''.join(x.tobytes() for x in wi)), ('light', LT.tobytes()), ('atlas', tex)]
    o, off = 0, {}
    with open(d + '/out/trees.bin', 'wb') as f:
        for k, b in B:
            b += b'\0' * (-len(b) % 16); off[k] = [o, len(b)]; f.write(b); o += len(b)
    json.dump(dict(width=W, leafRows=H, lightRows=LH, off=off, woodVerts=nv, variants=sorted(var.values(), key=lambda v: v['id']), inst=inst), open(d + '/out/trees.json', 'w'))
    print('листьев в вариантах', nl, 'экземпляров', len(inst), f'{o / 1e6:.1f} МБ', f'{time.time() - t0:.0f} с')
