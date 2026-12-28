"""Растительность из сканов ambientCG (CC0). Листья, травинки и сорняки вырезаются из сканов поштучно
и собираются в ветки, скопления листвы, пучки травы и опад. Своих нарисованных листьев здесь нет."""
import glob, math
import cv2
import numpy as np

ACG = '.cache/acg'
lin = lambda c: np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def six(fn, im, *a, **k):
    """OpenCV берёт не больше четырёх каналов: шесть обрабатываем двумя тройками."""
    return np.dstack([fn(im[..., :3], *a, **k), fn(im[..., 3:], *a, **k)])


rs = lambda im, *a, **k: six(cv2.resize, im, *a, **k)


def acg(name, m):
    f = [p for p in glob.glob(f'{ACG}/{name}_*_{m}.jpg')]
    if not f:
        raise FileNotFoundError(f'{name} {m}')
    return cv2.imread(f[0], cv2.IMREAD_COLOR)[..., ::-1].astype(np.float32) / 255


def cut(name, up='u', S=256, tone=None, keep=.55, least=.004, pick=None, stretch=False):
    """Вырезает из набора отдельные листья: [линейный цвет, нормаль XY (v вниз), альфа], верхушкой вверх, черешок у нижнего края."""
    C, A = lin(acg(name, 'Color')), acg(name, 'Opacity')[..., 0]
    N = acg(name, 'NormalGL') * 2 - 1
    M = np.dstack([C, N[..., 0], -N[..., 1], A]).astype(np.float32)
    n, lab, st, _ = cv2.connectedComponentsWithStats((A > .35).astype('u1'))
    items = sorted((i for i in range(1, n) if st[i, 4] > least * A.size), key=lambda i: (st[i, 1] // (A.shape[0] // 5), st[i, 0]))
    out = []
    for k, i in enumerate(items):
        if pick is not None and k not in pick:
            continue
        x, y, w, h = st[i, :4]
        p = 6
        x0, y0, x1, y1 = max(0, x - p), max(0, y - p), min(A.shape[1], x + w + p), min(A.shape[0], y + h + p)
        q = M[y0:y1, x0:x1].copy()
        q[..., 5] *= cv2.dilate((lab[y0:y1, x0:x1] == i).astype('u1'), np.ones((3, 3)))
        if up == 'r':    # верхушка вправо → вверх: поворот на 90° против часовой
            q = np.rot90(q).copy(); nx, ny = q[..., 3].copy(), q[..., 4].copy(); q[..., 3], q[..., 4] = ny, -nx
        elif up == 'l':
            q = np.rot90(q, -1).copy(); nx, ny = q[..., 3].copy(), q[..., 4].copy(); q[..., 3], q[..., 4] = -ny, nx
        elif up == 'd':
            q = q[::-1, ::-1].copy(); q[..., 3:5] *= -1
        q = bleed(q)
        if stretch:
            q = rs(q, (stretch, S), interpolation=cv2.INTER_AREA)
        else:
            h, w = q.shape[:2]
            s = S / max(h, w)
            q = rs(q, (max(2, int(w * s)), max(2, int(h * s))), interpolation=cv2.INTER_AREA if s < 1 else cv2.INTER_CUBIC)
            f = np.zeros((S, S, 6), np.float32)
            h, w = q.shape[:2]
            f[S - h:, (S - w) // 2:(S - w) // 2 + w] = q
            q = f
        a = q[..., 5] > .5
        if tone is not None and a.any():
            m = q[..., :3][a].mean(0)
            q[..., :3] = q[..., :3] * (np.array(tone, np.float32) / m) ** keep * (np.mean(tone) / np.mean(m * (np.array(tone) / m) ** keep))
        out.append(np.clip(q, [0, 0, 0, -.9, -.9, 0], [1, 1, 1, .9, .9, 1]).astype(np.float32))
    return out


def bleed(im, it=9):
    """Цвет растекается под прозрачный край: на уменьшенных уровнях нет ни тёмной, ни белёсой каймы."""
    c, a = im[..., :5] * im[..., 5:6], im[..., 5].copy()
    out, w = c.copy(), a.copy()
    k = 3
    for _ in range(it):
        cb, wb = cv2.blur(out, (k, k)), cv2.blur(w, (k, k))
        m = w < .02
        out[m], w[m] = cb[m], wb[m]
        k = min(129, k * 2 + 1)
    f = np.clip(w, 1e-4, None)[..., None]
    im[..., :5] = np.where(a[..., None] > .98, im[..., :5], out / f)
    return im


def lay(dst, src, bx, by, ang, size, shade=1.0, turn=0.0, tip=0.0, shadow=.42, mirror=False):
    """Кладёт лист черешком в точку (bx, by): ang — куда смотрит верхушка (0 — вверх), turn и tip — разворот к нам в 3D.
    Под листом остаётся мягкая тень, нормаль поворачивается вместе с ним."""
    S = src.shape[0]
    if mirror:
        src = src[:, ::-1].copy(); src[..., 3] *= -1
    k = size / S
    ax, ay = math.cos(turn), math.cos(tip)
    c, s = math.cos(ang), math.sin(ang)
    # лист: x вправо, y вниз; основание (S/2, S)
    M = np.array([[c * k * ax, -s * k * ay, 0], [s * k * ax, c * k * ay, 0]], np.float32)
    M[:, 2] = np.array([bx, by]) - M[:, :2] @ np.array([S / 2, S])
    q = (M[:, :2] @ np.array([[0, S, S, 0], [0, 0, S, S]]) + M[:, 2:3])
    H, W = dst.shape[:2]
    pad = max(3, int(size * .06))
    x0, y0 = max(0, int(q[0].min()) - pad), max(0, int(q[1].min()) - pad)
    x1, y1 = min(W, int(q[0].max()) + pad + 1), min(H, int(q[1].max()) + pad + 1)
    if x1 <= x0 or y1 <= y0:
        return
    M[:, 2] -= (x0, y0)
    lvl = src
    while k < .55 and lvl.shape[0] > 32:  # уменьшаем заранее: иначе жилки и край рябят
        lvl = rs(lvl, None, fx=.5, fy=.5, interpolation=cv2.INTER_AREA); M[:, :2] *= 2; k *= 2
    pm = lvl.copy(); pm[..., :5] *= pm[..., 5:6]
    w = six(cv2.warpAffine, pm, M, (x1 - x0, y1 - y0), flags=cv2.INTER_LINEAR)
    a = w[..., 5:6]
    d = dst[y0:y1, x0:x1]
    sh = cv2.GaussianBlur(a[..., 0], (0, 0), max(1, size * .045))
    d[..., :3] *= (1 - shadow * np.roll(sh, max(1, int(size * .03)), 0))[..., None]
    # Наклон листа → наклон нормали; затем поворот в плоскости.
    lean = np.array([math.sin(turn), -math.sin(tip)]) * .8
    n = w[..., 3:5] * .75 + lean * a
    n = np.stack([n[..., 0] * c - n[..., 1] * s, n[..., 0] * s + n[..., 1] * c], -1)
    n = np.clip(n, -.88, .88)
    d[..., :3] = d[..., :3] * (1 - a) + w[..., :3] * shade
    d[..., 3:5] = d[..., 3:5] * (1 - a) + n
    d[..., 5:6] = 1 - (1 - d[..., 5:6]) * (1 - a)


def rod(T, pts, w0, w1, col=(.060, .044, .026)):
    """Прутик: тёмная сторона снизу, светлая сверху."""
    n = len(pts)
    m = np.zeros(T.shape[:2], np.uint8); hi = m.copy()
    for i in range(n - 1):
        w = w0 + (w1 - w0) * i / (n - 1)
        a, b = pts[i], pts[i + 1]
        cv2.line(m, (int(a[0] * 16), int(a[1] * 16)), (int(b[0] * 16), int(b[1] * 16)), 255, max(1, int(round(w))), cv2.LINE_AA, 4)
        if w > 2:
            cv2.line(hi, (int((a[0] - w * .2) * 16), int(a[1] * 16)), (int((b[0] - w * .2) * 16), int(b[1] * 16)), 255, max(1, int(w * .35)), cv2.LINE_AA, 4)
    a = m[..., None] / 255.
    c = np.array(col) * (1 + .9 * hi[..., None] / 255.)
    T[..., :3] = T[..., :3] * (1 - a) + c * a
    T[..., 3:5] *= 1 - a
    T[..., 5:6] = np.maximum(T[..., 5:6], a)


# Породы: наборы листьев, тон (линейное альбедо), доля высоты карточки на лист, число боковых побегов и листьев.
KINDS = dict(
    broad=dict(sets=[('LeafSet004', 'u'), ('LeafSet023', 'r')], tone=(.052, .098, .018), size=.185, shoots=6, per=5, main=8, seed=1),
    maple=dict(sets=[('LeafSet010', 'u')], tone=(.060, .110, .018), size=.225, shoots=5, per=5, main=7, seed=2),
    small=dict(sets=[('LeafSet014', 'u'), ('LeafSet024', 'u')], tone=(.066, .112, .026), size=.120, shoots=8, per=8, main=13, seed=3),
    shrub=dict(sets=[('LeafSet003', 'u'), ('LeafSet001', 'u')], tone=(.050, .092, .022), size=.170, shoots=6, per=7, main=11, seed=4),
)


def twig(rng, L, C, kd):
    """Один побег: главная ось, очередные боковые веточки, листья на черешках в двух плоскостях."""
    T = np.zeros((C, C, 6), np.float32)
    lean = rng.uniform(-.22, .22)
    stem = [(C * (.5 + lean * t ** 1.7 * .7 + .010 * math.sin(t * 9 + lean * 40)), C * (.995 - .80 * t)) for t in np.linspace(0, 1, 34)]
    lines, leaves = [(stem, C * .010, C * .003)], []
    def deck(line, a0, n, k, t0=.16):
        for i in range(n):
            t = t0 + (1 - t0) * i / max(1, n - 1)
            x, y = line[min(len(line) - 1, int(t * (len(line) - 1)))]
            s = (1 if i % 2 else -1) if i < n - 1 else rng.uniform(-.2, .2)
            ang = a0 + s * (1.15 - .55 * t) + rng.normal(0, .24)
            z = k * C * rng.uniform(.74, 1.16) * (1.04 - .24 * t)
            p = z * rng.uniform(.10, .26)
            bx, by = x + math.sin(ang) * p, y - math.cos(ang) * p
            lines.append(([(x, y), (bx, by)], C * .0030, C * .0022))
            leaves.append((rng.random() + .25 * t, bx, by, ang + rng.normal(0, .15), z))
    n = kd['shoots']
    for i in range(n):
        t = .10 + .66 * i / (n - 1)
        x, y = stem[int(t * 33)]
        s = 1 if i % 2 else -1
        a0 = s * rng.uniform(.70, 1.10) + lean * .4
        ln = C * (.44 - .26 * t) * rng.uniform(.82, 1.12)
        sh = [(x + math.sin(a0 - s * .40 * u) * ln * u, y - math.cos(a0 - s * .40 * u) * ln * u) for u in np.linspace(0, 1, 16)]
        lines.append((sh, C * .0055, C * .0025))
        deck(sh, a0 - s * .25, kd['per'], kd['size'])
    deck(stem, lean * .5, kd['main'], kd['size'] * 1.04)
    for l in lines:
        rod(T, *l)
    leaves.sort()
    m = C * .035
    for i, (_, x, y, ang, z) in enumerate(leaves):
        d = i / len(leaves)  # задние листья темнее: на них тень передних
        tx, ty = x + math.sin(ang) * z, y - math.cos(ang) * z
        if min(tx, x) < m or max(tx, x) > C - m or ty < m or y > C - m * .4:
            z *= .72
            tx, ty = x + math.sin(ang) * z, y - math.cos(ang) * z
            if min(tx, x) < m or max(tx, x) > C - m or ty < m:
                continue
        lay(T, L[rng.integers(0, len(L))], x, y, ang, z, (.62 + .46 * d) * rng.uniform(.86, 1.14), np.clip(rng.normal(0, .50), -1.0, 1.0), np.clip(rng.normal(.10, .40), -.7, .95), mirror=rng.random() < .5)
    e = max(3, C // 200)
    T[:e, :, 5] = T[-e:, :, 5] = T[:, :e, 5] = T[:, -e:, 5] = 0
    return T


def tree_atlas(kind, S=2048):
    """Атлас породы: три побега крупно и четыре скопления листвы для дальних крон (в правой нижней четверти)."""
    kd = KINDS[kind]
    rng = np.random.default_rng(kd['seed'])
    h = S // 2
    L = []
    for name, up in kd['sets']:
        L += cut(name, up, 320, kd['tone'])
    A = np.zeros((S, S, 6), np.float32)
    A[..., 5] = 0
    T = [twig(rng, L, h, kd) for _ in range(4)]
    for (i, j), t in zip(((0, 0), (0, 1), (1, 0)), T):
        A[i * h:(i + 1) * h, j * h:(j + 1) * h] = t
    sm = [rs(bleed(t.copy()), (h // 2, h // 2), interpolation=cv2.INTER_AREA) for t in T]
    q = h // 2
    for c in range(4):
        D = np.zeros((h, h, 6), np.float32)
        # Скопление занимает всю плитку и ветвится неровно, с просветами: сплошной силуэт читался бы вдали как один огромный лист.
        O = []
        lean = rng.uniform(-.25, .25)
        for j, (a0, ln) in enumerate(zip(lean + np.array([-1.15, -.62, -.12, .38, .92]) + rng.normal(0, .10, 5), rng.uniform(.46, .80, 5))):
            q0 = np.array([h * (.5 + .015 * j), h * .995])
            P = [q0]
            for t in np.linspace(.1, 1, 10):
                P.append(q0 + h * ln * t * np.array([math.sin(a0 * (.75 + .35 * t)), -math.cos(a0 * (.75 + .35 * t))]) + rng.normal(0, h * .006, 2))
            P = np.array(P)
            rod(D, [tuple(p) for p in P], h * .009, h * .003)
            n = int(5 + 8 * ln)
            for i in range(n):
                t = .22 + .78 * i / (n - 1)
                x, y = P[min(10, int(t * 10))]
                s = 1 if i % 2 else -1
                O.append((rng.random() + .3 * t, x, y, a0 + (s * rng.uniform(.35, 1.25) if i < n - 1 else 0), h * rng.uniform(.17, .27)))
        O.sort()
        for i, (_, x, y, a, z) in enumerate(O):
            if rng.random() < .10:
                continue
            d = i / len(O)
            for _t in range(6):
                tx, ty = x + math.sin(a) * z, y - math.cos(a) * z
                if z * .32 < tx < h - z * .32 and ty > z * .25:
                    break
                z *= .9; a *= .93
            lay(D, sm[rng.integers(0, 4)], x, y, a, z, .55 + .55 * d, np.clip(rng.normal(0, .4), -.8, .8), np.clip(rng.normal(0, .35), -.7, .7), shadow=.4, mirror=rng.random() < .5)
        e = 4
        D[:e, :, 5] = D[-e:, :, 5] = D[:, :e, 5] = D[:, -e:, 5] = 0
        D = rs(D, (q, q), interpolation=cv2.INTER_AREA)
        A[h + c // 2 * q:h + (c // 2 + 1) * q, h + c % 2 * q:h + (c % 2 + 1) * q] = D
    return A


def blade_bend(T, bl, bx, by, L, lean, w, shade):
    """Травинка, изогнутая по параболе: каждой строке плитки соответствует своя доля длины."""
    H, W = T.shape[:2]
    h = L * math.cos(min(1.2, abs(lean)) * .62)
    y0, y1 = max(0, int(by - h)), min(H, int(by) + 1)
    if y1 - y0 < 4:
        return
    Y = np.arange(y0, y1, dtype=np.float32)
    t = np.clip((by - Y) / h, 0, 1)
    cx = bx + math.sin(lean) * L * t ** 2 * .95 + math.sin(lean) * .25 * L * t
    x0, x1 = max(0, int(cx.min() - w * 2)), min(W, int(cx.max() + w * 2) + 1)
    if x1 - x0 < 2:
        return
    X = np.arange(x0, x1, dtype=np.float32)
    u = (X[None] - cx[:, None]) / w * .5 + .5
    bh, bw = bl.shape[:2]
    m = six(cv2.remap, bl, (u * bw - .5).astype(np.float32), np.repeat(((1 - t) * bh - .5)[:, None], len(X), 1).astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT)
    a = m[..., 5:6]
    d = T[y0:y1, x0:x1]
    sh = cv2.GaussianBlur(a[..., 0], (0, 0), 2.2)
    d[..., :3] *= (1 - .45 * sh)[..., None]
    root = (.34 + .66 * np.clip(t / .55, 0, 1))[:, None, None]
    d[..., :3] = d[..., :3] * (1 - a) + m[..., :3] * a * shade * root
    n = np.clip(m[..., 3:5] * .5 + np.array([math.sin(lean) * .5, -.15]), -.85, .85)
    d[..., 3:5] = d[..., 3:5] * (1 - a) + n * a
    d[..., 5:6] = np.maximum(d[..., 5:6], a)


def grass_atlas(S=2048):
    """Верх — 16 отдельных травинок в столбцах, низ — 8 готовых пучков: густые, с метёлками, редкие и подсохшие."""
    rng = np.random.default_rng(9)
    A = np.zeros((S, S, 6), np.float32)
    G = np.array((.060, .112, .017))
    w = S // 16
    one = lambda n, up, tone, **k: cut(n, up, S // 2, tone, .7, stretch=w - 10, **k)
    green = one('Foliage001', 'u', G, least=.002, pick=range(7)) + one('Foliage006', 'u', G * (1.15, 1.1, 1.1), least=.0015, pick=(0, 1, 2, 3)) + one('Foliage008', 'r', G * (.92, .95, 1), least=.003, pick=range(4))
    dry = one('Foliage005', 'r', (.20, .155, .060), least=.004, pick=(2,)) + one('Foliage001', 'u', (.22, .17, .075), least=.002, pick=(6, 7))
    B = (green[:13] + dry[:3])[:16]
    while len(B) < 16:
        B.append(green[rng.integers(0, len(green))][:, ::-1].copy())
    for i, b in enumerate(B):
        A[:S // 2, i * w + 5:(i + 1) * w - 5] = b
        A[:S // 2, i * w:i * w + 5] = b[:, :1] * (1, 1, 1, 1, 1, 0); A[:S // 2, (i + 1) * w - 5:(i + 1) * w] = b[:, -1:] * (1, 1, 1, 1, 1, 0)
    seed = [s for n, up in (('Foliage002', 'u'), ('Foliage003', 'u')) for s in cut(n, up, S // 2, (.21, .165, .085), .6, least=.0008)]
    narrow = [rs(b, (40, 512), interpolation=cv2.INTER_AREA) for b in B]
    q = S // 4
    #            пучков, высота, разлёт, сухих, метёлок
    P = [(120, .93, .95, .06, 0), (110, .86, .75, .10, 0), (120, .80, 1.10, .05, 0), (90, .72, .60, .16, 5), (70, .90, .85, .22, 9), (60, .66, 1.2, .10, 0), (55, .95, .55, .45, 6), (95, .62, .9, .08, 0)]
    for k, (n, hh, sp, dr, sd) in enumerate(P):
        T = np.zeros((q * 2, q * 2, 6), np.float32)  # рисуем вдвое крупнее
        Q = q * 2
        order = np.sort(rng.random(n))
        for i, z in enumerate(order):
            bx = Q * (.5 + rng.normal(0, .15) * sp)
            bx = float(np.clip(bx, Q * .10, Q * .90))
            out = (bx / Q - .5) * 1.5
            L = Q * hh * rng.uniform(.45, 1.03) * (1 - .35 * abs(out))
            lean = float(np.clip(out * .8 + rng.normal(0, .28) * sp, -.95, .95))
            for _t in range(12):  # кончик не должен упереться в край плитки
                if Q * .02 < bx + math.sin(lean) * L * 1.2 < Q * .98:
                    break
                lean *= .85; L *= .95
            b = narrow[13 + rng.integers(0, 3)] if rng.random() < dr else narrow[rng.integers(0, 13)]
            c = np.array([rng.uniform(.82, 1.25), 1, rng.uniform(.8, 1.2)])
            b = b * np.r_[c, 1, 1, 1]
            blade_bend(T, b.astype(np.float32), bx, Q * .998, L, lean, Q * rng.uniform(.0085, .016), (.50 + .62 * z) * rng.uniform(.85, 1.15))
        for i in range(sd):
            s = seed[rng.integers(0, len(seed))]
            lay(T, s, Q * (.5 + rng.normal(0, .10)), Q * .995, rng.normal(0, .16), Q * rng.uniform(.82, .97), rng.uniform(.8, 1.1), 0, 0, .1)
        e = 4
        T[:e, :, 5] = T[:, :e, 5] = T[:, -e:, 5] = 0
        T = rs(T, (q, q), interpolation=cv2.INTER_AREA)
        A[S // 2 + k // 4 * q:S // 2 + (k // 4 + 1) * q, k % 4 * q:(k % 4 + 1) * q] = T
    return A


# Ячейки атласа сорняков 4×4: порядок знают и tools/world/plants.py.
def weed_atlas(S=2048):
    G = np.array((.058, .105, .020))
    q = S // 4
    c = lambda n, up, k, tone=G, keep=.6, **kw: cut(n, up, q, tone, keep, pick=k, **kw)
    I = c('Leaf002', 'u', (0, 1)) + c('LeafSet020', 'u', (1, 3), G * 1.05) + c('LeafSet018', 'u', (0, 2), G * (.85, .9, .9)) + c('LeafSet005', 'u', (1, 3), G * (.8, .85, 1)) \
        + c('LeafSet025', 'u', (0, 4, 7), G * (.95, .95, 1)) + c('Leaf003', 'u', (0,), G * (1.05, .9, 1.3)) + c('Leaf003', 'u', (1,), G * (1.2, 1, 1.3)) + cut('FlowerSet001', 'u', q, pick=(1,)) + c('Foliage002', 'u', (0, 3), (.19, .15, .075), least=.0008)
    A = np.zeros((S, S, 6), np.float32)
    rng = np.random.default_rng(8)
    for i, t in enumerate(I[:16]):
        t = t.copy()
        if i < 12:  # скан снят на просвет ровным светом: возвращаем жилки, пятна и тусклую зелень живого листа
            a = t[..., 5:6]; rgb = t[..., :3]
            soft = lambda v, k: cv2.GaussianBlur(v * a, (0, 0), k).reshape(q, q, -1) / np.maximum(cv2.GaussianBlur(a, (0, 0), k)[..., None], 1e-3)
            L = rgb @ np.array([.2126, .7152, .0722], np.float32)[:, None]
            L2 = L * np.clip(L / np.maximum(soft(L, q / 40), 1e-4), .4, 2.2) ** 1.5
            spot = cv2.resize(rng.random((9, 9)).astype('f4'), (q, q), interpolation=cv2.INTER_CUBIC)[..., None]
            wide = (rgb / np.maximum(L, 1e-4) - 1) * (.66 if 7 <= i <= 9 else .85) + 1
            t[..., :3] = L2 * wide * (.80 + .50 * spot) * (.86 if 7 <= i <= 9 else 1)
            if i == 6:  # у этого скана пожелтел край: в тени он светился бы контуром вокруг каждого листа
                core = cv2.erode((a[..., 0] > .9).astype('u1'), np.ones((3, 3), 'u1'), iterations=q // 12) > 0
                g = np.median(t[core][:, :3], 0); lum = t[..., :3] @ np.array([.2126, .7152, .0722], np.float32); r = lum / max(1e-4, float(g @ np.array([.2126, .7152, .0722])))
                k = np.clip((r - 1.25) / .45, 0, 1)[..., None]
                t[..., :3] = t[..., :3] * (1 - k) + g * (1.12 + .10 * np.clip(r - 1.7, 0, 2))[..., None] * k
        t[:3, :, 5] = t[:, :3, 5] = t[:, -3:, 5] = 0
        A[i // 4 * q:(i // 4 + 1) * q, i % 4 * q:(i % 4 + 1) * q] = t
    return A


def litter_atlas(S=2048):
    """Опад: 16 сканов настоящих сухих и жёлтых листьев."""
    q = S // 4
    I = cut('LeafSet021', 'u', q, pick=(1, 4, 6)) + cut('LeafSet028', 'u', q, pick=(1, 5, 9)) + cut('LeafSet027', 'u', q, pick=(3, 6)) + cut('LeafSet008', 'r', q, pick=(0, 3)) \
        + cut('LeafSet011', 'u', q, pick=(0, 3, 4)) + cut('LeafSet012', 'r', q, pick=(1, 4)) + cut('LeafSet007', 'r', q, pick=(1,)) + cut('LeafSet006', 'r', q, pick=(2, 5))
    A = np.zeros((S, S, 6), np.float32)
    dim = np.random.default_rng(12).uniform(.55, .9, 16)
    for i, t in enumerate(I[:16]):
        t = t.copy()
        g = t[..., :3].mean(-1, keepdims=True)
        t[..., :3] = (g + (t[..., :3] - g) * .82) * dim[i]  # лежалый лист темнее и глуше свежего
        t[:3, :, 5] = t[-3:, :, 5] = t[:, :3, 5] = t[:, -3:, 5] = 0
        A[i // 4 * q:(i // 4 + 1) * q, i % 4 * q:(i % 4 + 1) * q] = t
    return A


if __name__ == '__main__':  # просмотр: flora.py <выход.jpg> что…
    import sys
    from concurrent.futures import ProcessPoolExecutor
    F = dict(grass=grass_atlas, weed=weed_atlas, litter=litter_atlas)
    def show(k):
        A = F[k]() if k in F else tree_atlas(k)
        bg = np.array([.30, .32, .36]) ** 2.2
        im = A[..., :3] * A[..., 5:6] + bg * (1 - A[..., 5:6])
        return cv2.resize((np.clip(im * 2.2, 0, 1) ** (1 / 2.2) * 255).astype('u1'), (900, 900), interpolation=cv2.INTER_AREA), float((A[..., 5] > .5).mean())
    with ProcessPoolExecutor(4) as ex:
        R = list(ex.map(show, sys.argv[2:]))
    print({k: round(r[1], 3) for k, r in zip(sys.argv[2:], R)})
    cv2.imwrite(sys.argv[1], np.hstack([r[0] for r in R])[..., ::-1])
