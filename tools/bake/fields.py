"""Поля земли из сборки квартала: расстояния, вода, износ, растительность — в удобном для запекания виде. fields.py <куда>"""
import glob, os, pickle, sys
import numpy as np
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, ROOT + '/tools/world')
import ground, layout  # noqa: E402
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cv2, relief  # noqa: E402, E401

if __name__ == '__main__':
    d = pickle.load(open(max(glob.glob(ROOT + '/.cache/world/raw/ground.*.pickle'), key=os.path.getmtime), 'rb'))
    M = d['masks']
    x0, z0, w, h = ground.RECT                                    # вода и ямы: сеткой 6 см, выбоины — точно
    X, Z = np.meshgrid(x0 + (np.arange(1408) + .5) * .0625, z0 + (np.arange(2112) + .5) * .0625)
    y = ground.asphalt(X, Z); up = lambda a: cv2.resize(a.astype(np.float32), (2816, 4224), interpolation=cv2.INTER_CUBIC)
    M.depth = up(relief.water(X, Z, y)); pit = np.zeros((4224, 2816), np.float32)
    for q, E, dep in relief.RINGS:
        i, j, n = int((q[0] - x0) / .03125), int((q[1] - z0) / .03125), int(q[2] * 2 / .03125)
        a, b = np.meshgrid(x0 + (np.arange(i - n, i + n) + .5) * .03125, z0 + (np.arange(j - n, j + n) + .5) * .03125)
        s = (slice(j - n, j + n), slice(i - n, i + n)); pit[s] = relief.potholes(a, b)[0]
        M.depth[s] = np.maximum(M.depth[s], relief.water(a, b, relief.bed(a, b)))
    # Масла и следов в маске — вдвое мельче, остальное — 3,125 см на точку.
    np.savez(sys.argv[1] + '/fields.npz', pit=pit.astype(np.float16), **{k: getattr(M, k).astype(np.float16) for k in ('edge', 'depth', 'G', 'turf', 'leafy', 'trod', 'near', 'inner', 'walld', 'crown')},
             moist=M.B.astype(np.float16), tracks=M.M2[..., 0].astype(np.float16), green=M.M2[..., 1].astype(np.float16), contact=M.M2[..., 2].astype(np.float16))
    ring = lambda p: [np.asarray(r.coords, np.float32) for r in [p.exterior, *p.interiors]]
    wide = [(np.asarray(f), float(w)) for f, w in d['crack_lines']]
    pickle.dump(dict(lawns=[(ring(l['poly']), l['curb']) for l in d['lawns']], paving=[ring(p) for p in d['paving']], walls=[ring(p) for p in d['walls']], patches=[ring(p) for p in M.patch_polys],
                     lines=[(np.asarray(p, np.float32), float(w)) for p, w in M.lines], wide=wide, planes=M.planes, potholes=ground.POTHOLES), open(sys.argv[1] + '/shapes.pickle', 'wb'))
    print({k: len(v) for k, v in dict(lawns=d['lawns'], patches=M.patch_polys, lines=M.lines, wide=wide).items()}, ground.RECT)
