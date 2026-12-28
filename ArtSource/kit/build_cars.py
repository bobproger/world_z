"""Экспорт автомобилей: герой (кузов, салон, руль, стрелка, колесо, суппорт) и трафик с LOD. Запуск: build_cars.py [имена...]

AO запекается лучами в вершины после сборки всей машины, поэтому колёсные арки, зазоры и салон затенены согласованно.
Результат: ArtSource/build/*.glb, ArtSource/build/cars.json (размеры и точки установки) и записи манифеста.
"""
import json, os, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
import cabin, car_build, cars, geo, wheel
from geo import Model

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build')


def wheels_of(spec, level):
    m = Model('wheels'); t, r = wheel.wheel(spec['wheel_radius'], spec.get('tyre_width', 23.5 if spec is cars.HERO else 21.5), spec.get('rim', 23.5), level, spec['wheel_style']); m.add('Parts', t + r); car_build.fix_orientation(m); w = m.parts[0].pop('Parts')
    for z in (spec['axle_front'], spec['axle_rear']):
        q = w.moved((spec['track'] / 2, spec['wheel_radius'], z)); m.add('Parts', q); m.add('Parts', q.mirrored())
    return m


def shade(models, extra=(), rays=64, strength=1.0):
    for m, name, ao in car_build.bake_ao(models, extra, rays):
        s = m.parts[0][name]; ao = 1 - (1 - ao) * strength
        if name == 'Paint': s.uv = np.c_[s.p[:, 2] / 100, s.p[:, 1] / 100]; s.c[:, :3] = ao[:, None]
        elif name in ('Parts', 'Cabin'): s.c[:, :3] *= np.maximum(ao, 0.05)[:, None]


def stack(name, lods, opaque_from=9):
    """Собирает LOD в одну модель; с уровня opaque_from прозрачные стёкла заменяются непрозрачным материалом (меньше перерисовки)."""
    out = Model(name)
    for i, m in enumerate(lods):
        for k, s in m.parts[0].items(): out.add('GlassFar' if k == 'Glass' and i >= opaque_from else k, s, i)
    return out


def oriented(name, models, extra=()):
    for i, m in enumerate(models):
        n = car_build.fix_orientation(m, extra)
        if n: print(f'   {name} LOD{i}: вывернуто {n} из {m.tris()} треугольников')


def dims(m): lo, hi = m.bounds(); return [round(float(v), 2) for v in hi - lo]


def hero():
    s = cars.HERO; b, body = car_build.build(s, 0, 5200); cab = cabin.cabin(b, 0); w0 = wheels_of(s, 1)
    b1, body1 = car_build.build(s, 1, 1900, cabin=False); cab1 = cabin.cabin(b1, 1)
    oriented('hero_body', [body, body1]); oriented('hero_cabin', [cab, cab1], [body])
    shade([body], [cab, w0]); shade([cab], [body], strength=0.7); shade([body1], [cab1, w0], 48); shade([cab1], [body1], 48, 0.7)
    items = [(stack('hero_body', [body, body1]), [1.0, 0.16]), (stack('hero_cabin', [cab, cab1]), [1.0, 0.9])]
    wl = []
    for lv in (0, 1, 2):
        t, r = wheel.wheel(s['wheel_radius'], 23.5, s['rim'], lv, s['wheel_style']); m = Model('w'); m.add('Tyre' if lv == 0 else 'Parts', t); m.add('Parts', r); oriented(f'hero_wheel/{lv}', [m]); shade([m], rays=48, strength=0.9) if lv < 2 else None; wl.append(m)
    items.append((stack('hero_wheel', wl), [10.0, 0.20, 0.05])); c = Model('caliper'); c.add('Parts', wheel.caliper()); oriented('caliper', [c]); items.append((c, [1.0])); c.name = 'hero_caliper'
    st = cabin.steering_wheel(); oriented('steering', [st]); items.append((st, [1.0])); st.name = 'hero_steering'; nd = cabin.needle(); nd.name = 'hero_needle'; items.append((nd, [1.0]))
    return items, dict(name='hero', wheelbase=s['axle_front'] - s['axle_rear'], front=s['axle_front'], rear=s['axle_rear'], track=s['track'], radius=s['wheel_radius'], size=dims(body))


def traffic(name):
    s = cars.TRAFFIC[name]; lods = []
    b, m = car_build.build(s, 1, 1700); oriented('car_' + name + '/0', [m]); w = wheels_of(s, 1); shade([m], [w], 48); lods.append(m)
    b, m = car_build.build(s, 2, 620); oriented('car_' + name + '/1', [m]); shade([m], [wheels_of(s, 2)], 48); lods.append(m)
    b, m = car_build.build(s, 3, 300); oriented('car_' + name + '/2', [m]); shade([m], [wheels_of(s, 2)], 32); lods.append(car_build.far_lod(m, 1000))
    whole = Model('x')
    for part in (m, wheels_of(s, 2)):
        for k, q in part.parts[0].items(): whole.add(k, q)
    lods.append(car_build.far_lod(whole, 420))
    # стоящая у тротуара: один объект вместе с колёсами
    b, near = car_build.build(s, 2, 300); w2 = wheels_of(s, 2); oriented('parked_' + name + '/0', [near]); shade([near], [w2], 32); full = Model('x')
    for part in (near, w2):
        for k, q in part.parts[0].items(): full.add(k, q)
    parked = stack('parked_' + name, [full, car_build.far_lod(whole, 1700), lods[-1]], 0)
    wl = []
    for lv in (1, 2):
        t, r = wheel.wheel(s['wheel_radius'], 21.5, s.get('rim', 23.5), lv, s['wheel_style']); q = Model('w'); q.add('Parts', t + r); oriented(f'wheel_{name}/{lv}', [q]); shade([q], rays=32, strength=0.9); wl.append(q)
    return [(parked, [10.0, 0.22, 0.06]), (stack('car_' + name, lods, 1), [10.0, 0.30, 0.10, 0.034]), (stack('wheel_' + name, wl), [10.0, 0.075])], dict(name=name, wheelbase=s['axle_front'] - s['axle_rear'], front=s['axle_front'], rear=s['axle_rear'], track=s['track'], radius=s['wheel_radius'], size=dims(lods[0]))


def job(name):
    t0 = time.time(); items, meta = hero() if name == 'hero' else traffic(name); entries = []
    for m, sizes in items:
        m.write_glb(os.path.join(OUT, m.name + '.glb')); n = len(m.parts)
        entries.append(dict(Source=f'build/{m.name}.glb', Asset=f'Game/Cars/{m.name}', Kind='model', Bounds=dims(m), Lods=n, LodSizes=sizes, Tris=[m.tris(i) for i in range(n)]))
    return entries, meta, time.time() - t0


if __name__ == '__main__':
    names = sys.argv[1:] or ['hero'] + list(cars.TRAFFIC); os.makedirs(OUT, exist_ok=True)
    with ProcessPoolExecutor(4) as ex: res = list(ex.map(job, names))
    man = os.path.join(OUT, '..', 'manifest.json'); data = json.load(open(man)); metas = {}
    f = os.path.join(OUT, 'cars.json'); metas = json.load(open(f)) if os.path.exists(f) else {}
    for entries, meta, dt in res:
        metas[meta['name']] = meta; print(meta, round(dt, 1), 'с')
        for e in entries:
            print('  ', e['Asset'], e['Bounds'], e['Tris']); e.pop('Tris'); data = [x for x in data if x['Asset'] != e['Asset']] + [e]
    open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n'); json.dump(metas, open(f, 'w'), indent=1, sort_keys=True)
