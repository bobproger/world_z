"""Служебные плоскости: контактная тень машины (лежит, 100 x 100 см) и частица (стоит лицом к камере, 100 x 100 см)."""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from geo import Model, Surf

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build')


def quad(name, material, P, N):
    s = Surf(np.array(P, float), np.tile(np.array(N, float), (4, 1)), np.array([[0, 1, 2], [0, 2, 3]])); s.uv = np.array([[0, 0], [1, 0], [1, 1], [0, 1.0]]); s.c = np.ones((4, 4))
    n = np.cross(s.p[1] - s.p[0], s.p[2] - s.p[0]); s.t = s.t if n @ np.array(N) > 0 else s.t[:, ::-1]
    m = Model(name); m.add(material, s); m.write_glb(os.path.join(OUT, name + '.glb')); lo, hi = m.bounds(); return [round(float(v), 2) for v in hi - lo]


res = [('car_contact', quad('car_contact', 'Contact', [[-50, 0, -50], [50, 0, -50], [50, 0, 50], [-50, 0, 50]], [0, 1, 0])),
       ('fx_quad', quad('fx_quad', 'Puff', [[-50, 50, 0], [50, 50, 0], [50, -50, 0], [-50, -50, 0]], [0, 0, -1]))]
man = os.path.join(OUT, '..', 'manifest.json'); data = json.load(open(man))
for n, b in res:
    a = f'Game/Cars/{n}' if n.startswith('car') else f'Game/Effects/{n}'; data = [x for x in data if x['Asset'] != a] + [dict(Source=f'build/{n}.glb', Asset=a, Kind='model', Bounds=b, Lods=1)]; print(a, b)
open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')
