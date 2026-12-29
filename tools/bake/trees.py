"""Деревья и кусты 3.0: каждый лист — отдельная непрозрачная пластинка со сгибом по жилке.
trees.py <куда> — модели пород (.npz) и атлас листьев. Скелет и кора — из tools/world/plants.py, листорасположение своё:
очередные листья на побегах, черешки провисают, часть веток сухая, в кроне есть просветы.
Листья лежат в случайном порядке: дальняя модель — это первые N листьев, чуть увеличенные, поэтому переходов не видно."""
import math, os, sys
from concurrent.futures import ProcessPoolExecutor
import cv2
import numpy as np
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path[:0] = [ROOT + '/tools/world', ROOT + '/tools/textures']
import flora, plants
from geo import Geo, norm

GOLD = plants.GOLD
CELL = 128
# Наборы сканов листа, тон (линейное альбедо) и сколько оставить от собственного цвета скана.
LEAVES = dict(
    linden=dict(sets=[('LeafSet004', 'u')], tone=(.056, .087, .029)),
    poplar=dict(sets=[('LeafSet023', 'r')], tone=(.056, .083, .032)),
    maple=dict(sets=[('LeafSet010', 'u')], tone=(.064, .098, .030)),
    birch=dict(sets=[('LeafSet014', 'u'), ('LeafSet024', 'u')], tone=(.068, .096, .036)),
    shrub=dict(sets=[('LeafSet003', 'u'), ('LeafSet001', 'u')], tone=(.050, .077, .028)),
)
ORDER = list(LEAVES)
# Порода: лист (м), сколько листьев, побег (м), провис листа и побега, доля просветов, доля сухих веток.
KIND = dict(
    linden=dict(leaf=0.122, count=30000, twig=0.32, droop=.42, hang=.16, gaps=.20, dead=.05),
    poplar=dict(leaf=0.104, count=34000, twig=0.29, droop=.75, hang=.12, gaps=.22, dead=.07),
    maple=dict(leaf=0.152, count=17500, twig=0.32, droop=.40, hang=.14, gaps=.18, dead=.04),
    birch=dict(leaf=0.078, count=32000, twig=0.36, droop=.80, hang=.55, gaps=.24, dead=.05),
    shrub=dict(leaf=0.062, count=5200, twig=0.16, droop=.18, hang=.05, gaps=.12, dead=.05),
)
VARIANTS = {}


def variant(name, base, kind, seed, **k):
    s = {**plants.SPECIES[base], 'seed': seed, **k}
    VARIANTS[name] = (base, kind, s)


variant('linden_a', 'linden_a', 'linden', 1); variant('linden_c', 'linden_a', 'linden', 21, limbs=3, fork=.38)
variant('linden_b', 'linden_b', 'linden', 2, count=24000)
variant('maple_a', 'maple_a', 'maple', 3); variant('maple_b', 'maple_a', 'maple', 23, limbs=4, fork=.34)
variant('birch_a', 'birch_a', 'birch', 4); variant('birch_b', 'birch_a', 'birch', 24, lean=.07)
variant('poplar_a', 'poplar_a', 'poplar', 5); variant('poplar_b', 'poplar_a', 'poplar', 25, limbs=4, fork=.46)
variant('sapling', 'sapling', 'maple', 8, count=1500, twig=.22, leaf_m=.115)
for i, sd in enumerate((6, 26, 36)):
    variant('bush_a' + 'abc'[i], 'bush_a', 'shrub', sd)
for i, sd in enumerate((7, 27)):
    variant('bush_b' + 'ab'[i], 'bush_b', 'birch', sd, count=5200, leaf_m=.043, twig=.13, droop=.12, hang=.04, gaps=.10)


def leaf_cells(kind):
    """Восемь листьев породы: картинка со залитыми краями и контур из восьми точек (основание, правый край ×3, верхушка, левый край ×3)."""
    d = LEAVES[kind]
    L = []
    for n, up in d['sets']:
        L += flora.cut(n, up, 256, d['tone'], keep=.62)
    out = []
    for q in L[:8] if len(L) >= 8 else (L * 8)[:8]:
        a = q[..., 5] > .5
        w = a.sum(1)
        y = np.nonzero(w > .30 * w.max())[0]
        top, bot = np.nonzero(a.any(1))[0][0], y[-1]
        q = q.copy()
        q[..., 5] = cv2.erode((q[..., 5] > .9).astype(np.float32), np.ones((7, 7)))  # у края скана белёсая кайма: заливаем поле цветом самого листа
        q[..., :5] *= q[..., 5:6]
        for _ in range(3):
            q = flora.bleed(q)
        pts = [(np.nonzero(a[bot])[0].mean(), bot)]
        H = bot - top
        hs = (.16, .40, .70) if kind != 'maple' else (.14, .34, .58)
        side = []
        for s in (1, -1):
            for h in hs:
                r = int(bot - h * H); band = a[max(0, r - 6):r + 6]
                xs = np.nonzero(band.any(0))[0]
                side.append((xs.max() if s > 0 else xs.min(), r))
        tip = np.nonzero(a[top + 2])[0].mean()
        P = np.array([pts[0], *side[:3], (tip, top + 1), *side[3:][::-1]], float)
        c = P.mean(0)
        P = c + (P - c) * .985
        out.append((q, P / 256))
    return out


def atlas(dst):
    """Полоса 8×(пород+1) ячеек: цвет (sRGB) и рельеф (нормаль XY, шероховатость, просвет). Последняя строка — кора побега."""
    rows = len(ORDER)
    C, N, outl = np.zeros((CELL * rows, CELL * 8, 3), np.float32), np.zeros((CELL * rows, CELL * 8, 3), np.float32), {}
    for r, k in enumerate(ORDER):
        O = []
        for i, (q, P) in enumerate(leaf_cells(k)):
            s = cv2.resize(q[..., :3], (CELL, CELL), interpolation=cv2.INTER_AREA); n = cv2.resize(q[..., 3:6], (CELL, CELL), interpolation=cv2.INTER_AREA)
            C[r * CELL:(r + 1) * CELL, i * CELL:(i + 1) * CELL] = s
            N[r * CELL:(r + 1) * CELL, i * CELL:(i + 1) * CELL] = n
            O.append(P)
        outl[k] = np.array(O)
    srgb = np.where(C <= .0031308, C * 12.92, 1.055 * np.clip(C, 1e-9, 1) ** (1 / 2.4) - .055)
    cv2.imwrite(dst + '/leaves_c.png', (np.clip(srgb, 0, 1) * 255 + .5).astype('u1')[..., ::-1])
    m = np.dstack([N[..., 0] * .5 + .5, N[..., 1] * .5 + .5, np.full(N.shape[:2], .5)])
    cv2.imwrite(dst + '/leaves_n.png', (np.clip(m, 0, 1) * 255 + .5).astype('u1')[..., ::-1])
    np.savez(dst + '/outlines.npz', **outl)
    return outl


def vnoise3(P, seed):
    r = np.random.default_rng(seed); G = r.random((32, 32, 32))
    i = np.floor(P).astype(int); f = P - i; f = f * f * (3 - 2 * f); o = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = np.where(a, f[:, 0], 1 - f[:, 0]) * np.where(b, f[:, 1], 1 - f[:, 1]) * np.where(c, f[:, 2], 1 - f[:, 2])
                o = o + w * G[(i[:, 0] + a) % 32, (i[:, 1] + b) % 32, (i[:, 2] + c) % 32]
    return o


def grow(name):
    base, kind, s = VARIANTS[name]
    s = dict(s)
    k = {**KIND[kind], **{q.replace('_m', ''): s.pop(q) for q in ('count', 'leaf_m', 'twig', 'droop', 'hang', 'gaps') if q in s}}
    lods, info = plants.tree(**{**s, 'leaves': 40})   # скелет, кора и её уровни; листву делаем сами
    rng = np.random.default_rng(s['seed'])
    s = dict(dict(n1=20, a1=(1.15, .55), up1=.05, gnarl=.05, gap2=.30, tip2=.42, base_r=0.0, form='round', dense=1.0), **s, radii=s['radii_'])
    B = plants.skeleton(rng, s); plants.radii(B, s['r_trunk'])
    rng = np.random.default_rng(s['seed'] + 1000)
    bush = s.get('stems', 1) > 1
    dead = set()
    for i, b in enumerate(B):
        if b['level'] and (b['parent'] in dead or rng.random() < k['dead'] * (1.7 if b['P'][0][1] < s['clear'] + 1.2 else 1)):
            dead.add(i)
    # Участки, несущие побеги: внешняя часть ветвей.
    seg = []
    for i, b in enumerate(B):
        if i in dead or (b['level'] == 0 and not bush and b['P'][-1][1] < s['height'] * .8):
            continue
        P = b['P']; L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]
        f0 = .10 if b['level'] == 2 else .34 if b['level'] == 1 else (.28 if bush else .72)
        seg.append((i, L, f0 * L[-1], L[-1]))
    tot = sum(x[3] - x[2] for x in seg)
    per = max(4, round(k['twig'] / (k['leaf'] * .52)))           # листьев на побеге: шаг чуть больше половины листа
    gap = tot * per * (1 - k['gaps']) / k['count']
    T = []                                                        # p, направление ветви, крен, длина, ветвь
    for i, L, a, e in seg:
        n = max(1, int((e - a) / gap + rng.random())); x = a + (e - a) * (np.arange(n) + rng.random(n)) / n
        P = B[i]['P']; D = norm(np.gradient(P, axis=0)); j = np.clip(np.searchsorted(L, x) - 1, 0, len(P) - 2); f = ((x - L[j]) / (L[j + 1] - L[j] + 1e-9))[:, None]
        T.append(np.concatenate([P[j] * (1 - f) + P[j + 1] * f, D[j] * (1 - f) + D[j + 1] * f, (np.arange(n) % 2 * math.pi + rng.normal(0, .55, n))[:, None], (k['twig'] * rng.uniform(.55, 1.2, n) * (1.1 - .45 * x / e))[:, None], np.full((n, 1), i), (x / e)[:, None]], 1))
    T = np.concatenate(T)
    hole = vnoise3(T[:, :3] / (.95 if not bush else .30) + 7, s['seed'])
    T = T[hole > np.quantile(hole, k['gaps'])]                    # просветы неба: пустоты размером с человека, а не равномерная кисея
    p, d = T[:, :3], norm(T[:, 3:6])
    u = np.cross(d, [0, 1., 0]); u = norm(np.where(np.linalg.norm(u, axis=1, keepdims=True) < 1e-3, [1., 0, 0], u)); v = np.cross(u, d)
    side = u * np.cos(T[:, 6:7]) + v * np.sin(T[:, 6:7])
    ang = (rng.uniform(.45, 1.05, len(T)) * (1 - .75 * (T[:, 9] > .97)))[:, None]
    td = norm(d * np.cos(ang) + side * np.sin(ang) + np.array([0, .10, 0]))
    n = len(T); t = (np.arange(per) + .75) / per
    t = np.clip(t[None] + rng.normal(0, .05, (n, per)), .08, 1); t[:, -1] = 1
    hang = np.array([0, -1., 0]) * k['hang']
    len_ = T[:, 7][:, None, None]
    Q = p[:, None] + td[:, None] * len_ * t[..., None] + hang * len_ * (t ** 2)[..., None]
    ax = norm(td[:, None] + 2 * hang * t[..., None])
    c = p.mean(0) * [1, .72, 1]; out = norm(p - c)                # откуда на побег приходит свет
    up = norm(np.array([0, .80, 0]) + out * .45 + rng.normal(0, .22, (n, 3)))[:, None]
    lat = norm(np.cross(ax, up + 1e-6)) * np.where(np.arange(per) % 2, 1, -1)[None, :, None]
    beta = rng.normal(.95, .20, (n, per)); beta[:, -1] = rng.normal(0, .2, n)
    ld = norm(ax * np.cos(beta)[..., None] + lat * np.sin(beta)[..., None] + np.array([0, -1., 0]) * (k['droop'] * rng.uniform(.4, 1.5, (n, per)))[..., None] + rng.normal(0, .10, (n, per, 3)))
    nn = up + rng.normal(0, .30, (n, per, 3)); nn = norm(nn - ld * (nn * ld).sum(-1, keepdims=True))
    size = k['leaf'] * rng.uniform(.66, 1.18, (n, per)) * (1.06 - .22 * t)
    base_ = Q + ld * (size * .16)[..., None]                      # черешок
    fl = lambda a: a.reshape(-1, *a.shape[2:])
    Lf = dict(p=fl(base_), d=fl(ld), n=fl(nn), s=fl(size), cell=rng.integers(0, 8, n * per), phase=np.repeat(np.array([B[int(i)]['phase'] if 'phase' in B[int(i)] else (i * .618) % 1 for i in T[:, 8]]), per))
    if len(Lf['s']) > k['count'] * 1.08:
        q = rng.permutation(len(Lf['s']))[:int(k['count'] * 1.08)]; Lf = {a: b[q] for a, b in Lf.items()}
    m = len(Lf['s']); q = rng.permutation(m); Lf = {a: b[q] for a, b in Lf.items()}
    # Побеги: узкая пластинка-прутик, идёт теми же вершинами, что и лист (ячейка −1).
    e = p + td * T[:, 7:8] + hang * T[:, 7:8]
    tw = dict(p=p, d=norm(e - p), s=np.linalg.norm(e - p, axis=1))
    wood = []
    for g in lods:
        a = {mm: x for mm, x in g.arrays().items() if mm.startswith('bark')}
        if not a:
            wood.append(wood[-1]); continue                       # у мелких растений дальний уровень без веток
        assert len(a) == 1; mm, x = next(iter(a.items()))
        wood.append(dict(v=x[0], n=x[1], uv=x[2], paint=x[4], i=x[5], mat=mm))
    return name, Lf, tw, wood, info, kind


def save(dst, r):
    name, Lf, tw, wood, info, kind = r
    o = {f'leaf_{k}': np.asarray(v, np.float32) for k, v in Lf.items()}
    o.update({f'twig_{k}': np.asarray(v, np.float32) for k, v in tw.items()})
    for l, w in enumerate(wood):
        for k in ('v', 'n', 'uv', 'paint'):
            o[f'wood{l}_{k}'] = w[k].astype(np.float32)
        o[f'wood{l}_i'] = w['i'].astype(np.uint32)
    np.savez(f'{dst}/{name}.npz', kind=ORDER.index(kind), bark=wood[0]['mat'], radius=info['radius'], height=info['height'], base=VARIANTS[name][0], **o)
    print(f'{name:10} листьев {len(Lf["s"]):6d} побегов {len(tw["s"]):5d} дерево {[len(w["i"]) for w in wood]} площадь листвы {float((Lf["s"] ** 2).sum() * .55):.0f} м²', flush=True)


if __name__ == '__main__':
    dst = sys.argv[1]; os.makedirs(dst, exist_ok=True); os.chdir(ROOT)
    atlas(dst)
    with ProcessPoolExecutor(4) as ex:
        for r in ex.map(grow, sys.argv[2:] or VARIANTS):
            save(dst, r)
