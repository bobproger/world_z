"""Плитки земли: сетка по квадратам страниц, два уровня подробности с общей границей, поэтому щелей между ними нет. tiles.py <.cache/v3>"""
import json, os, sys
import numpy as np
from shapely.geometry import Polygon, box
from shapely.ops import unary_union
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, ROOT + '/tools/world')
import ground, layout  # noqa: E402
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import relief  # noqa: E402
from ground import N1, N2, RECT  # noqa: E402


def main(d):
    lawns, paving, walls = layout.zones(N1, N2)
    L, W, Pv = unary_union([l['poly'] for l in lawns]), unary_union(walls), unary_union(paving)
    x0, z0, w, h = RECT
    pits = unary_union([Polygon(E).buffer(.05) for _, E, _ in relief.RINGS])
    A = box(x0, z0, x0 + w, z0 + h).difference(unary_union([L.buffer(-.02), W.buffer(-.3), Pv.buffer(-.02)]))
    S = L.difference(W.buffer(-.3))
    tiles, V, I = [], [], []
    nv = 0
    for bx in range(int(w // 8)):
        for bz in range(int(np.ceil(h / 8))):
            X, Z = x0 + bx * 8, z0 + bz * 8
            c = box(X, Z, X + 8, min(Z + 8, z0 + h))
            open_ = c.difference(W.buffer(-.3)).area
            if open_ < .05:
                continue
            hard = A.intersection(c).area + Pv.intersection(c).area
            for x, z, s in ([(X, Z, 8)] if hard < .035 * c.area else [(X + i * 4, Z + j * 4, 4) for i in (0, 1) for j in (0, 1)]):
                q = box(x, z, x + s, z + s).intersection(box(*(x0, z0, x0 + w, z0 + h)))
                if q.is_empty or q.area < .01:
                    continue
                lods, any_ = [], False
                for l, (aA, aS) in enumerate(((.16, .11), (6., 6.))):
                    parts = [(g, area, hf, k) for g, area, hf, k in ((A.intersection(q).difference(pits), aA, relief.surface, 0), (A.intersection(q).intersection(pits), .0016 if l == 0 else .02, relief.surface, 0), (S.intersection(q), aS, ground.soil, 1), (Pv.intersection(q), 1.0, lambda a, b: ground.dry(a, b) + .02, 2)) if not g.is_empty]
                    first = sum(len(i) for i in I) * 3
                    for g, area, hf, k in parts:
                        for v, t in ground.tri_mesh(g, area, .5):
                            y = hf(v[:, 0], v[:, 1])
                            e, g_ = v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]; f = e[:, 0] * g_[:, 1] - e[:, 1] * g_[:, 0]
                            t = np.where((f > 0)[:, None], t[:, ::-1], t)      # лицом вверх при x — восток, z — юг
                            V.append(np.stack([v[:, 0], y, v[:, 1], np.full(len(v), len(tiles)), (v[:, 0] - x) / s, (v[:, 1] - z) / s, np.full(len(v), k)], 1)); I.append(t + nv); nv += len(v); any_ = True
                    lods.append([first, sum(len(i) for i in I) * 3 - first])
                if any_:
                    tiles.append(dict(x=x, z=z, s=s, lod=lods))
    V, I = np.concatenate(V).astype(np.float32), np.concatenate(I).astype(np.uint32)
    np.savez(d + '/ground_mesh.npz', v=V, i=I); json.dump(tiles, open(d + '/ground_tiles.json', 'w'))
    print('плиток', len(tiles), 'крупных', sum(t['s'] == 8 for t in tiles), 'вершин', len(V), 'треугольников', sum(t['lod'][0][1] for t in tiles) // 3, 'вдали', sum(t['lod'][1][1] for t in tiles) // 3)


if __name__ == '__main__':
    main(sys.argv[1])
