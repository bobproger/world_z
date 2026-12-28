"""Выпуклые оболочки кузовов для физики: до 40 вершин, без зеркал, низ на высоте порогов."""
import json, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np, trimesh
import car_build, cars, geo
from geo import Model, Surf

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build'); MAX = 40


def hull(name, spec, bottom):
    b, m = car_build.build(spec, 3, 300, **({'cabin': False} if name == 'hero' else {})); P = np.concatenate([q.p for k, q in m.parts[0].items() if k in ('Paint', 'Glass', 'GlassFar')])
    w = np.percentile(abs(P[:, 0]), 97); P[:, 0] = np.clip(P[:, 0], -w, w); P[:, 1] = np.maximum(P[:, 1], bottom); h = trimesh.convex.convex_hull(P)
    # точки, ближайшие к равномерным направлениям: оболочка из них лежит внутри исходной и теряет меньше сантиметра
    k = MAX
    while True:
        i = np.arange(k) + 0.5; ph, th = np.arccos(1 - 2 * i / k), np.pi * (1 + 5 ** 0.5) * i; D = np.c_[np.cos(th) * np.sin(ph), np.cos(ph), np.sin(th) * np.sin(ph)]; c = h.vertices.mean(0); e = h.extents
        v = h.vertices[np.argmax(((h.vertices - c) / e) @ D.T, 0)]; v = np.concatenate([v, h.vertices[np.r_[h.vertices.argmin(0), h.vertices.argmax(0)]]]); q = trimesh.convex.convex_hull(np.unique(np.round(v, 2), axis=0))
        if len(q.vertices) <= MAX: break
        k -= 2
    s = Surf(q.vertices, np.zeros_like(q.vertices), q.faces).recompute_normals(1); g = Model('hull_' + name); g.add('Neutral', s); g.write_glb(os.path.join(OUT, g.name + '.glb')); lo, hi = g.bounds()
    print(g.name, len(q.vertices), 'вершин', np.round(lo, 1), np.round(hi, 1), 'объём', round(q.volume / h.volume, 3)); return dict(Source=f'build/{g.name}.glb', Asset=f'Cooking/{g.name}', Kind='model', Bounds=[round(float(x), 2) for x in hi - lo], Lods=1)


if __name__ == '__main__':
    res = [hull('hero', cars.HERO, 18)] + [hull(n, s, 4) for n, s in cars.TRAFFIC.items()]
    man = os.path.join(OUT, '..', 'manifest.json'); data = json.load(open(man)); names = {e['Asset'] for e in res}; data = [x for x in data if x['Asset'] not in names] + res; open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')
