"""Сборка квартала: build.py <каталог вывода> <sky.json>. Детерминирована: одинаковый seed даёт одинаковый мир."""
import json, math, os, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image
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
    lods, info = plants.tree(**s, density=3.0 if 'bush' not in k else 1.9)
    write_glb(f'{RAW}/{k}.glb', {f'lod{i}': g for i, g in enumerate(lods)})
    return k, info


def do_ground(_):
    return ground.build(np.random.default_rng(3))


def do_prop(k):
    a, b, r, h = props.PROPS[k]()
    write_glb(f'{RAW}/{k}.glb', {'lod0': a, 'lod1': b})
    return k, r, h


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
                g.add(mat, P, d[f'{l}_{tag}_nrm'], d[f'{l}_{tag}_uv'], d[f'{l}_{tag}_idx'].astype(int), c)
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

    def static(id, nodes, detail=None):
        allp = np.concatenate([p[0] for g in nodes.values() for l in g.parts.values() for p in l])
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
    G = fg.result()
    M = G['masks']
    say('земля', sum(c.tris() for c in G['cells'].values()), '+', G['extra'].tris(), 'треугольников; трещин с геометрией', G['cracks'])
    for (i, j), g in G['cells'].items():
        if g.tris():
            static(f'g_{i}_{j}', {'ground': g})
    ex = {}
    for m, l in G['extra'].parts.items():  # бордюры, плитка и трещины режутся на те же ячейки
        for p in l:
            c = p[0].mean(0)
            ex.setdefault((int((c[0] - layout.RECT[0]) // 22), int((c[2] - layout.RECT[1]) // 22)), Geo()).parts.setdefault(m, []).append(p)
    for (i, j), g in ex.items():
        curb = Geo(); fine = Geo()
        for m, l in g.parts.items():
            (fine if m == 'asphalt' else curb).parts[m] = l
        if curb.tris():
            static(f'c_{i}_{j}', {'curb': curb})
        if fine.tris():
            static(f'x_{i}_{j}', {'nocast_cracks': fine}, 13)
    Image.fromarray((M.image() * 255 + .5).astype('u1')).save(f'{RAW}/mask_ground.png', compress_level=1)
    say('ячейки земли')

    # --- растения ---
    lawns = [l['poly'] for l in G['lawns']]
    built = unary_union(G['walls'])
    routes = unary_union([LineString(l) for l, _ in layout.ROUTES.values()])
    trees, bushes = [], []
    ok = lambda dmin, dmax=99: (lambda x, z: dmin < built.distance(Point(x, z)) < dmax)
    for l in lawns:
        inner = l.buffer(-.9)
        if inner.is_empty:
            continue
        near_wall = built.distance(l) < 1.2
        for q in (inner.geoms if hasattr(inner, 'geoms') else [inner]):
            if q.area < 6:
                continue
            big = q.area > 600
            t = poisson(q, 6.4 if big else 5.2, rng, test=ok(3.0 if not big else 5.0), have=trees)
            trees += t
            bushes += poisson(q, 1.5, rng, test=lambda x, z: built.distance(Point(x, z)) < 3.4 and rng.random() < .75, have=bushes) if near_wall else []
            bushes += poisson(q, 5.5, rng, test=lambda x, z: rng.random() < .30, have=bushes)
    frame = layout.RECT
    inside = lambda x, z: frame[0] + 2 < x < frame[0] + frame[2] - 2 and frame[1] + 2 < z < frame[1] + frame[3] - 2
    kinds = ['linden_a', 'linden_b', 'maple_a', 'birch_a', 'poplar_a', 'sapling']
    treep, crowns = [], []
    for x, z in trees:
        if not inside(x, z):
            continue
        k = str(rng.choice(kinds, p=[.27, .22, .20, .13, .08, .10]))
        s = rng.uniform(.84, 1.14)
        y = float(ground.soil(x, z)) - .03
        put(k, x, y, z, rng.uniform(0, 6.28), s, rng.normal(0, .02), rng.normal(0, .02))
        r = plants.SPECIES[k]['r_trunk'] * s
        out.setdefault('cyl', []).append(dict(p=[R(x), R(y + 1.2), R(z)], r=R(max(.05, r * 1.1)), h=2.6, s=2))
        treep.append((x, z, plants.SPECIES[k]['radii'] * s))
        crowns.append(dict(x=R(x, 2), z=R(z, 2), top=R(plants.SPECIES[k]['height'] * s, 1), r=R(plants.SPECIES[k]['radii'] * s * .8, 1), ground=R(y + .03, 2)))
    for x, z in bushes:
        if inside(x, z):
            put('bush_a' if rng.random() < .6 else 'bush_b', x, float(ground.soil(x, z)) - .03, z, rng.uniform(0, 6.28), rng.uniform(.7, 1.25))
    # Ряд деревьев за оградой закрывает горизонт
    for k in range(60):
        a = k / 60 * 2 * math.pi
        x, z = 6 + 62 * math.cos(a) * rng.uniform(.98, 1.12), -14 + 80 * math.sin(a) * rng.uniform(.98, 1.1)
        if not inside(x, z):
            put(str(rng.choice(['linden_a', 'poplar_a', 'birch_a'])), x, -.1, z, rng.uniform(0, 6.28), rng.uniform(.95, 1.35))
    say('деревьев', len(treep), 'кустов', len(bushes))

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
                put('lamp_post', q[0], gy(*q), q[1], yaw); out['cyl'].append(dict(p=[R(q[0]), 2.0, R(q[1])], r=.15, h=4.4, s=1)); lampp.append(q)
            s += gap + rng.uniform(-3, 3)
    # Провода: провисают по параболе между столбами, от крайних уходят на дома
    wires, wrng = Geo(), np.random.default_rng(77)
    def wire(a, b2, sag, r=.007):
        a, b2 = np.array(a, float), np.array(b2, float)
        t = np.linspace(0, 1, 15)[:, None]
        P = a + (b2 - a) * t
        P[:, 1] -= (4 * t * (1 - t))[:, 0] * sag
        wires.tube('cable', P, r, 4, (1, 0, 0, .5), cap=False)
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
                put('bench', p[0], float(ground.dry(p[0], p[2])), p[2], yaw - side * math.pi / 2); box(p[0], .4, p[2], .9, .45, .24, yaw - side * math.pi / 2, 1)
        p = f.world(u + 1.75, 0, 3.3)
        put('bin', p[0], float(ground.dry(p[0], p[2])), p[2]); out['cyl'].append(dict(p=[R(p[0]), .27, R(p[2])], r=.23, h=.55, s=1))
    for x, z, yaw in ((-3.0, 4.5, 1.57), (-3.0, 9.0, 1.57), (-4.1, 14.5, -1.57), (-8.0, -34.9, 0), (-1.5, -37.2, 3.14)):
        put('bench', x, gy(x, z), z, yaw); box(x, .45, z, .9, .45, .24, yaw, 1)
    for x, z, yaw in ((5.5, 9.0, .3), (6.4, 14.2, .2)):
        put('swing' if z < 10 else 'rug_rack', x, gy(x, z), z, yaw); box(x, .9, z, 1.2, .9, .08, yaw, 5)
    put('rug_rack', -8.5, gy(-8.5, -14.0), -14.0, .5); box(-8.5, .9, -14.0, 1.2, .9, .05, .5, 5)
    p, t, _ = layout.along('driveN', 27)
    for k in range(3):
        x, z = 11.8 + k * .02, -40.4 - k * 1.75
        put('dumpster', x, float(ground.dry(x, z)), z, 1.57 + rng.normal(0, .05)); box(x, .65, z, .55, .65, .7, 0, 5)
    for name, s, o in (('driveW', 20, .4), ('driveW', 48, -.7), ('cross', 12, .6), ('street', 20, 1.0), ('street', 52, -1.3), ('street', 84, .9), ('driveS', 15, .3), ('driveN', 15, .2), ('sidewalkW', 40, .2)):
        p, t, _ = layout.along(name, s)
        q = p + np.array([t[1], -t[0]]) * o
        put('manhole', q[0], float(ground.surface_height(np.array(q[0]), np.array(q[1]))) + .004, q[1], rng.uniform(0, 6.28))
    for x, z, yaw in ((-22.6, -47.2, 1.57), (15.8, 26.8, 3.0)):
        put('cabinet', x, gy(x, z), z, yaw); box(x, .75, z, .46, .75, .24, yaw, 5)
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
        a, b2 = d[2] * .31, d[0] * .41
        H = {(i, j): sh_(*(q + f2 * a * i + s2 * b2 * j)) for i in (-1, 1) for j in (-1, 1)}
        tx = -math.atan2((H[1, 1] + H[1, -1] - H[-1, 1] - H[-1, -1]) / 2, 2 * a)
        tz = math.atan2((H[1, 1] + H[-1, 1] - H[1, -1] - H[-1, -1]) / 2, 2 * b2)
        y = sum(H.values()) / 4
        put(k, x, y - .008, z, yaw, 1, tx, tz)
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
    N = ground.N2
    for v, (h0, n, thr) in enumerate(((.17, 150000, -.24), (.34, 34000, .02))):
        x, z = rng.uniform(x0, x0 + w, n * 2), rng.uniform(z0, z0 + h, n * 2)
        d = N.fbm(x, z, .28, 4) + .35 * N(x, z, 1.7)
        keep = M.at(M.lawn, x, z) & (d + rng.normal(0, .10, len(x)) > thr) & ~M.at(M.wall, x, z)
        x, z, d = x[keep][:n], z[keep][:n], d[keep][:n]
        y = ground.soil(x, z)
        s = np.clip(.75 + d * 1.1, .45, 1.5) * rng.uniform(.75, 1.25, len(x))
        field(f'grass{v}', f'grass{v}', np.stack([x, y, z, rng.uniform(0, 6.28, len(x)), s, rng.normal(0, .10, len(x)), rng.normal(0, .10, len(x))], 1), 5.5, 'grass', 4.5)
        say('травы', v, len(x))
    tp = np.array(treep)
    for v in range(3):  # листья лежат под кронами, их сносит к бордюрам, в лужи они почти не попадают
        i = rng.integers(0, len(tp), 26000)
        a, rr = rng.uniform(0, 6.28, len(i)), tp[i, 2] * 1.7 * np.sqrt(rng.random(len(i)))
        x, z = tp[i, 0] + np.cos(a) * rr, tp[i, 1] + np.sin(a) * rr
        e = M.at(M.edge, x, z); as_ = M.at(M.asph, x, z)
        keep = ~M.at(M.wall, x, z) & (rng.random(len(x)) < np.where(as_, .10 + .9 * np.exp(-e / .22), .30)) & (x > x0) & (x < x0 + w) & (z > z0) & (z < z0 + h) & (M.at(M.pave, x, z) | (e > .06) | M.at(M.lawn, x, z))
        x, z, as_ = x[keep], z[keep], as_[keep]
        y = np.where(as_, ground.surface_height(x, z), ground.soil(x, z) + .012) + .001
        field(f'leaves{v}', f'litter{v}', np.stack([x, y, z, rng.uniform(0, 6.28, len(x)), rng.uniform(.6, 1.25, len(x)), rng.normal(0, .12, len(x)), rng.normal(0, .12, len(x))], 1), 5.5, 'debris', 4)
        say('листьев', v, len(x))
    x, z = rng.uniform(x0, x0 + w, 260000), rng.uniform(z0, z0 + h, 260000)
    g = M.at(M.G, x, z)
    keep = M.at(M.asph, x, z) & (rng.random(len(x)) < g ** 2 * .55) & (M.at(M.edge, x, z) > .05)
    x, z = x[keep], z[keep]
    field('stones', 'stone', np.stack([x, ground.surface_height(x, z) - .001, z, rng.uniform(0, 6.28, len(x)), rng.lognormal(-.25, .5, len(x)).clip(.3, 2.6), rng.uniform(-3, 3, len(x)), rng.uniform(-3, 3, len(x))], 1), 5.5, 'debris', 3)
    say('камешков', len(x))
    for v, (bl, hh, sp, sg) in enumerate(((17, .17, .13, 3), (13, .34, .10, 4))):
        write_glb(f'{RAW}/grass{v}.glb', {'lod0': plants.grass_clump(40 + v, bl, hh, sp, sg), 'lod1': plants.grass_clump(50 + v, max(5, bl // 3), hh, sp, 2, .010)})
    for v in range(3):
        write_glb(f'{RAW}/litter{v}.glb', {'lod0': plants.leaf_litter(60 + v, cell=v * 3)})
    st = Geo()
    q = np.random.default_rng(8)
    st.box('concrete', (0, 0, 0), (.016, .011, .013), .004, (.95, .3, .2, .5), jitter=.0018, rng=q)
    write_glb(f'{RAW}/stone.glb', {'lod0': st})

    # --- описания моделей ---
    protos = {}
    for k, info in fp:
        b = 'bush' in k or k == 'sapling'
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(info['radius']), height=R(info['height']), lods=[dict(node='lod0', screen=.95 if not b else .60), dict(node='lod1', screen=.36 if not b else .20), dict(node='lod2', screen=.15 if not b else .07), dict(node='lod3', screen=0)],
                         shadowLod=1, sunLod=1, reflectLod=3, minScreen=.012)
    for k, r, ph in fr:
        big = k in ('garage', 'gate', 'concrete_fence', 'lamp_post')
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(r), height=R(ph), lods=[dict(node='lod0', screen=.12 if k not in ('ac', 'manhole') else .34), dict(node='lod1', screen=0)], minScreen=.010 if not big else 0)
        if k == 'ac_fan':
            protos[k].update(spin=38.0)
        if k not in ('ac_fan', 'manhole'):
            protos[k].update(shadowLod=0 if k.startswith('fence') or k == 'bench' else 1, sunLod=1, reflectLod=1)
    for k, r, ph, _ in fc:
        protos[k] = dict(url=f'geo/{k}.glb', radius=R(r), height=R(ph), lods=[dict(node='lod0', screen=.42), dict(node='lod1', screen=.15), dict(node='lod2', screen=0)], shadowLod=1, sunLod=1, reflectLod=2, minScreen=.006)
    for k in ('grass0', 'grass1', 'litter0', 'litter1', 'litter2', 'stone'):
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

    world = dict(version=1, bounds=dict(min=[x0, -1, z0], max=[x0 + w, 17, z0 + h]), sun=dict(dir=SKY['dir'], color=0xfff3e2, intensity=8.0, skyIntensity=1.0, skyRotation=0), exposure=1.06,
                 spawn=dict(p=views[0]['p'][:1] + [R(gy(*s0) + .05)] + views[0]['p'][2:], yaw=views[0]['yaw'], pitch=0), views=views, statics=statics, protos=protos, instances=inst, scatter=scatter,
                 light=dict(ground=dict(url='tex/light_ground.ktx2', rect=[x0, z0, 1 / w, 1 / h], scale=1), walls=dict(url='tex/light_walls.ktx2', scale=1), probe=dict(url='geo/probe.bin', dims=[int(w / 2), 14, int(h / 2)], min=[x0, -.4, z0], size=[w, 17.5, h], scale=1), open=1),
                 masks=dict(ground='tex/mask_ground.ktx2', walls='tex/mask_walls.ktx2'), water=dict(file='geo/water.bin', dims=[M.nx // q, M.nz // q], rect=[x0, z0, 1 / w, 1 / h], planes=M.planes),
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
