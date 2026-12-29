"""Страницы земли: каждый квадрат 4×4 м (чистый газон — 8×8 м) собирается из сканов по физическим причинам — где стояла вода, где ездят, где сыплет песок — и сразу освещается.
Результат: A — готовый рассеянный свет (линейный), B — наклон поверхности, плёнка воды, видимость солнца. ground_page.py <.cache/v3> test x z [сторона]"""
import json, math, os, pickle, sys
import cv2
import numpy as np
from numba import njit
from scipy import ndimage as ndi
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scans import LUM, Noise, Scan, lin, smooth, srgb, wrap  # noqa: E402
import scans
sys.path.insert(0, scans.ROOT + '/tools/textures')
import flora  # noqa: E402

RECT = (-38.0, -80.0, 88.0, 132.0)
N, GUT = 1024, 8                     # страница и поле по краю: соседние страницы сходятся и на уменьшенных уровнях
P1 = 4 / (N - 2 * GUT)               # 3,97 мм на точку
PAD = 40
cv2.setNumThreads(1)
nA, nB, nC, nD = Noise(11), Noise(12), Noise(13), Noise(14)
SUN = np.array([.5423, .5878, .6004], np.float32)
SUN_E = np.array([8.0, 6.84, 5.49], np.float32)
PI = math.pi


class World:
    def __init__(s, d):
        F = np.load(d + '/fields.npz')
        s.f = {k: F[k].astype(np.float32) for k in F.files}
        s.s = pickle.load(open(d + '/shapes.pickle', 'rb'))
        s.sky, s.sun = np.load(d + '/gl_sky.npy').astype(np.float32), np.load(d + '/gl_sun.npy')
        s.lines = []
        for P, w in s.s['lines']:
            s.lines.append((P, w, P.min(0), P.max(0)))
        for F_, w in s.s['wide']:
            F_ = np.asarray(F_, np.float32); s.lines.append((F_, w + 1.2, F_.min(0), F_.max(0)))
        s.rich = True


W_ = None


def world(d):
    global W_
    if W_ is None:
        W_ = World(d)
    return W_


@njit(cache=True, fastmath=True)
def selfshadow(h, dx, dy, dz, n):
    """Тень рельефа на самом себе: идём к солнцу по карте высот. Возвращает мягкую видимость."""
    H, W = h.shape
    o = np.ones_like(h)
    for y in range(H):
        for x in range(W):
            m = 0.0
            for k in range(1, n + 1):
                u, v = x + dx * k, y + dy * k
                i, j = int(u), int(v)
                if i < 0 or j < 0 or i >= W - 1 or j >= H - 1:
                    break
                fu, fv = u - i, v - j
                q = (h[j, i] * (1 - fu) + h[j, i + 1] * fu) * (1 - fv) + (h[j + 1, i] * (1 - fu) + h[j + 1, i + 1] * fu) * fv
                e = (q - h[y, x] - dz * k) / (dz * .5 + .02 * k * dz)
                if e > m:
                    m = e
            o[y, x] = 1 - min(1.0, m)
    return o


def polymask(rings, X0, Z0, p, W, ss=2):
    """Маска многоугольников с вырезами, сглаженная сверхвыборкой."""
    m = np.zeros((W * ss, W * ss), np.uint8)
    hit = False
    for r in rings:
        a, b = r[0].min(0), r[0].max(0)
        if b[0] < X0 or a[0] > X0 + W * p or b[1] < Z0 or a[1] > Z0 + W * p:
            continue
        hit = True
        q = [np.round((np.asarray(c)[:, :2] - (X0, Z0)) / p * ss * 16 - 8).astype(np.int32) for c in r]
        t = np.zeros_like(m); cv2.fillPoly(t, [q[0]], 255, cv2.LINE_8, 4)
        for c in q[1:]:
            cv2.fillPoly(t, [c], 0, cv2.LINE_8, 4)
        m = np.maximum(m, t)
    return (cv2.resize(m, (W, W), interpolation=cv2.INTER_AREA).astype(np.float32) / 255 if hit else np.zeros((W, W), np.float32)), hit


def sdf(m, p):
    b = (m > .5).astype(np.uint8)
    return (cv2.distanceTransform(b, cv2.DIST_L2, 5) - cv2.distanceTransform(1 - b, cv2.DIST_L2, 5)) * p


def tiled(scan, gx, gy, sel, sharp=6.0, k=0):
    """Две копии скана со сдвигом и отражением, сшитые по высоте: повтор не читается, шва нет."""
    c0, h0 = scan.at(gx, gy, 1 + k); c1, h1 = scan.at(gx, gy, 6 + k)
    w = np.clip(.5 + sel * sharp + (h0 - h1) * .8, 0, 1)
    return c1 + (c0 - c1) * w[..., None], h1 + (h0 - h1) * w


mixc = lambda a, b, w: a + (b - a) * w[..., None]
LEAVES = None


def litter():
    """Листья, семена и мусор для раскладки: [цвет, нормаль, альфа]."""
    global LEAVES
    if LEAVES is None:
        c = lambda n, up, pick, k: [np.concatenate([t[..., :3] * k, t[..., 3:]], -1) for t in flora.cut(n, up, 96, pick=pick)]
        dry = c('LeafSet008', 'r', None, .75) + c('LeafSet011', 'u', (0, 3, 4), .8) + c('LeafSet028', 'u', (5, 9), .7)
        yel = c('LeafSet007', 'r', (0, 1, 3), .62) + c('LeafSet021', 'u', (1, 4), .7) + c('LeafSet027', 'u', (3, 6), .7) + c('LeafSet006', 'r', None, .75)
        grn = c('LeafSet004', 'u', None, .8) + c('LeafSet014', 'u', (0, 2), .8)
        LEAVES = dry, yel, grn
    return LEAVES


def debris(T, X0, Z0, p, W, w):
    """Раскладывает опад и мелочь по причинам: у бордюра, под кронами, у стен. Ячейки метровые, поэтому соседние страницы совпадают."""
    dry, yel, grn = litter()
    at = lambda k, x, z: w.f[k][min(4223, max(0, int((z + 80) / .03125))), min(2815, max(0, int((x + 38) / .03125)))]
    big = p > P1 * 1.5
    x0, z0 = int(math.floor(X0)) - 1, int(math.floor(Z0)) - 1
    n = int(W * p) + 4
    hgt = np.zeros((W, W), np.float32)
    for cz in range(z0, z0 + n):
        for cx in range(x0, x0 + n):
            r = np.random.default_rng(((cx + 5000) * 73856093) ^ ((cz + 5000) * 19349663))
            for _ in range(26):
                x, z, q, a, s, k = cx + r.random(), cz + r.random(), r.random(), r.uniform(0, 6.283), r.random(), r.random()
                t0, t1, t2 = r.normal(0, .35), r.normal(0, .35), int(r.integers(0, 64))
                e, inner = at('edge', x, z), at('inner', x, z)
                lawn = inner > 0
                crown = at('crown', x, z)
                if e <= 0 and not lawn:
                    continue
                den = (.030 + .10 * min(crown, 1) + .42 * math.exp(-e / .11) * (.35 + .65 * min(crown, 1))) if not lawn else (.10 + .30 * min(crown, 1)) * (.4 + at('leafy', x, z))
                if q > den:
                    continue
                px, pz = (x - X0) / p, (z - Z0) / p
                if px < -30 or pz < -30 or px > W + 30 or pz > W + 30:
                    continue
                if k < .60:     # лист
                    L = (dry, dry, yel, yel, grn)[t2 % 5]; L = L[t2 % len(L)]
                    size = (.030 + .050 * s) / p
                    flora.lay(T, L, px, pz, a, size, .62 + .5 * r.random(), float(np.clip(t0, -.9, .9)), float(np.clip(t1, -.9, .9)), shadow=.35, mirror=t2 & 8 > 0)
                elif k < .78:   # веточка
                    ln = (.03 + .16 * s * s) / p; b = a + r.normal(0, .5)
                    P = [(px, pz), (px + math.cos(a) * ln * .5, pz + math.sin(a) * ln * .5), (px + math.cos(a) * ln * .5 + math.cos(b) * ln * .5, pz + math.sin(a) * ln * .5 + math.sin(b) * ln * .5)]
                    flora.rod(T, P, max(1, .0035 / p), 1, (.075, .055, .036))
                elif k < .985:  # камешек
                    rad = (.003 + .008 * s ** 3) / p
                    if rad > .6:
                        g = .10 + .16 * r.random(); cv2.ellipse(hgt, (int(px * 16), int(pz * 16)), (max(8, int(rad * 16)), max(8, int(rad * 13))), a * 57, 0, 360, rad * p * 1.2, -1, cv2.LINE_AA, 4)
                        m = np.zeros((W, W), np.uint8) if False else None
                        i, j = int(px), int(pz); q_ = int(rad) + 2
                        if q_ < i < W - q_ and q_ < j < W - q_:
                            yy, xx = np.ogrid[-q_:q_ + 1, -q_:q_ + 1]; d = np.clip(rad + .5 - np.hypot(xx, yy * 1.2), 0, 1)[..., None]
                            t = T[j - q_:j + q_ + 1, i - q_:i + q_ + 1]; t[..., :3] = t[..., :3] * (1 - d) + np.array([g, g * .95, g * .87]) * d; t[..., 5:] = np.maximum(t[..., 5:], d)
                elif not lawn and not big:  # окурок
                    c, s_ = math.cos(a), math.sin(a)
                    for f0, f1, col in ((0, .30, (.50, .24, .08)), (.30, .8, (.62, .60, .55))):
                        L_ = .028 / p; flora.rod(T, [(px + c * L_ * f0, pz + s_ * L_ * f0), (px + c * L_ * f1, pz + s_ * L_ * f1)], 2, 2, col)
    return hgt


def cracks(w, X0, Z0, p, W, X, Z):
    """Расстояние до ближайшей трещины и её раскрытие. Крупные — рваные, мелкие — волосяные."""
    big, small = np.zeros((W * 2, W * 2), np.uint8), np.zeros((W * 2, W * 2), np.uint8)
    S = np.zeros((W, W), np.float32)
    m = .3
    for P, k, a, b in w.lines:
        if b[0] < X0 - m or a[0] > X0 + W * p + m or b[1] < Z0 - m or a[1] > Z0 + W * p + m:
            continue
        q = P
        if len(P) > 3 and len(P) < 400:    # ломаную делаем живой: дрожание короче пяти сантиметров
            n = max(2, int(np.hypot(*np.diff(P, axis=0).T).sum() / .012)); t = np.linspace(0, len(P) - 1, n)
            q = np.stack([np.interp(t, np.arange(len(P)), P[:, i]) for i in (0, 1)], 1)
            r = np.random.default_rng(int(abs(P[0, 0] * 1000)) + len(P)); e = np.cumsum(r.normal(0, .0032, q.shape), 0); e -= np.stack([np.convolve(np.pad(e[:, i], 20, 'edge'), np.ones(41) / 41, 'valid') for i in (0, 1)], 1)
            q = q + e * 1.4 + r.normal(0, .0011, q.shape)
        I = np.round((q - (X0, Z0)) / p * 2 * 16 - 8).astype(np.int32).reshape(-1, 1, 2)
        cv2.polylines(big if k > .9 else small, [I], False, int(min(255, 90 * k)), 1, cv2.LINE_8, 4)
    dist = lambda m: cv2.resize(cv2.distanceTransform((m == 0).astype(np.uint8), cv2.DIST_L2, 5), (W, W), interpolation=cv2.INTER_AREA) * p / 2 if m.any() else np.full((W, W), 9., np.float32)
    lab = lambda m: cv2.resize(cv2.dilate(m, np.ones((25, 25))), (W, W), interpolation=cv2.INTER_AREA).astype(np.float32) / 90
    return dist(big), lab(big), dist(small)


def crocodile(X, Z, zone):
    """Сетка усталостных трещин: границы ячеек вокруг разбросанных точек. Расстояние до границы, вне зоны — далеко."""
    from scipy.spatial import cKDTree
    q = 2; x, z = X[::q, ::q], Z[::q, ::q]; g = .15
    x = x + .035 * nB.fbm(x, z, 5.5, 3); z = z + .035 * nC.fbm(x, z, 5.5, 3)
    i0, i1, j0, j1 = (int(math.floor(v / g)) for v in (x.min() - .5, x.max() + .5, z.min() - .5, z.max() + .5))
    I, J = np.meshgrid(np.arange(i0, i1 + 1), np.arange(j0, j1 + 1)); f = lambda a, b, k: np.modf(np.abs(np.sin(a * 127.1 + b * 311.7 + k * 74.7) * 43758.5453))[0]
    P = np.stack([(I + f(I, J, 0) * .95) * g, (J + f(I, J, 1) * .95) * g], -1).reshape(-1, 2); P = P[f(I, J, 2).reshape(-1) > .30]   # часть ячеек сливается: куски разного размера
    d, _ = cKDTree(P).query(np.stack([x, z], -1).reshape(-1, 2), k=2)
    e = ((d[:, 1] ** 2 - d[:, 0] ** 2) / np.maximum(2 * np.linalg.norm(P[_[:, 0]] - P[_[:, 1]], axis=1), 1e-6)).reshape(x.shape).astype(np.float32)
    return cv2.resize(e, X.shape[::-1], interpolation=cv2.INTER_LINEAR) + (1 - zone) * .05


def compose(w, X0t, Z0t, side):
    """Квадрат с левым верхним углом (X0t, Z0t) и стороной side метров."""
    p = side / (N - 2 * GUT); W = N + 2 * PAD; o = GUT + PAD
    X0, Z0 = X0t - o * p, Z0t - o * p
    lx, lz = X0 + (np.arange(W) + .5) * p, Z0 + (np.arange(W) + .5) * p
    X, Z = np.meshgrid(lx.astype(np.float32), lz.astype(np.float32))
    gx, gy = np.round((lx - RECT[0]) / p - .5).astype(np.int64) + 100000, np.round((lz - RECT[1]) / p - .5).astype(np.int64) + 100000
    def F(k, cubic=True):
        a = w.f[k]; s = 88.0 / a.shape[1]
        return cv2.remap(a, (X + 38) / s - .5, (Z + 80) / s - .5, cv2.INTER_CUBIC if cubic else cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
    Xl, Zl = X, np.where(Z < -78.6, -157.2 - Z, Z)                 # у северной границы свет не считан: отражаем соседний
    sun = cv2.remap(w.sun, (Xl + 38) / .02 - .5, (Zl + 80) / .02 - .5, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE).astype(np.float32) / 255
    sun = cv2.GaussianBlur(sun, (0, 0), .010 / p)
    amb = cv2.remap(w.sky, (Xl + 38) / .04 - .5, (Zl + 80) / .04 - .5, cv2.INTER_CUBIC, borderMode=cv2.BORDER_REPLICATE)
    ring = np.zeros((W, W), bool)                                 # под бордюром темно, но наружу эта темнота выходить не должна
    for r, cw in w.s['lawns']:
        m, hit = polymask([r], X0, Z0, p, W, 1)
        if hit:
            ring |= np.abs(sdf(m, p)) < (cw if cw > .1 else .08) / 2 + .018
    if ring.any() and not ring.all():
        i = ndi.distance_transform_edt(ring, return_distances=False, return_indices=True); sun, amb = sun[tuple(i)], amb[tuple(i)]
    amb = np.maximum(cv2.GaussianBlur(amb, (0, 0), .03 / p), .005)
    amb = amb + ((amb @ LUM)[..., None] - amb) * .30               # камера настроена между солнцем и тенью: синева тени слабее, чем на глаз прибора
    lawn, hasL = polymask([r for r, _ in w.s['lawns']], X0, Z0, p, W)
    pave, hasP = polymask(w.s['paving'], X0, Z0, p, W)
    wall, _ = polymask(w.s['walls'], X0, Z0, p, W)
    asph = np.clip(1 - lawn - pave, 0, 1)
    n1, n2, n3, n4 = nA.fbm(X, Z, .45, 5), nB.fbm(X, Z, 1.6, 4), nC.fbm(X, Z, 6.5, 3), nD.fbm(X, Z, 26, 2)
    shade = cv2.resize(cv2.GaussianBlur(cv2.resize(sun, None, fx=.0625, fy=.0625, interpolation=cv2.INTER_AREA), (0, 0), .35 / (p * 16)), (W, W), interpolation=cv2.INTER_LINEAR)
    col = np.zeros((W, W, 3), np.float32); h = np.zeros((W, W), np.float32); wet = np.zeros((W, W), np.float32); film = np.zeros((W, W), np.float32)
    if asph.max() > 0:
        S = lambda n, z, m, **k: Scan(n, z, p, m, **k)
        # Старый асфальт: вяжущее выгорело, щебень наружу; местами мельче, местами грубее.
        c0, h0 = tiled(S('Asphalt031', 1.15, .118, sat=.55, hue=(1.05, 1.0, .93), contrast=1.35), gx, gy, n2)
        c1, h1 = tiled(S('Asphalt015', 1.10, .098, sat=.35, hue=(1.05, 1.0, .92), contrast=1.2), gx, gy, n2, k=2)
        c2, h2 = tiled(S('Asphalt001', 1.60, .150, sat=.45, hue=(1.05, 1.0, .92), contrast=1.15), gx, gy, n2, k=1)
        c3, h3 = tiled(S('Asphalt023S', .95, .125, sat=.75, contrast=1.3), gx, gy, n2, k=3)
        a = np.clip(.5 + n1 * 2.6 + (h1 - h0) * .35, 0, 1); C = mixc(c0, c1, a); H = h0 + (h1 - h0) * a
        a = np.clip(-.25 + nC.fbm(X, Z, .30, 4) * 3.2 + (h3 - H) * .4, 0, 1); C = mixc(C, c3, a); H = H + (h3 - H) * a
        trk = np.clip(F('tracks'), 0, 1); edge = F('edge')
        a = np.clip(-.10 + nB.fbm(X, Z, .38, 4) * 2.4 + trk * .55 + (h2 - H) * .5, 0, 1); C = mixc(C, c2, a); H = H + (h2 - H) * a
        C = C * (1 + .34 * nD.fbm(X, Z, .8, 5) + .22 * n1)[..., None] * (1 + np.array([.05, 0, -.06]) * (nA.fbm(X, Z, .22, 3) * 2)[..., None])
        hh = H * .0021 + .0012 * n3
        # Заплаты: свежий мелкий асфальт, осел или выпирает, по шву битум и осыпавшийся край.
        pm, hasR = polymask(w.s['patches'], X0, Z0, p, W)
        if hasR:
            q = sdf(pm, p) + .010 * n3 + .004 * n4
            cn, hn = tiled(S('Asphalt025A', 1.0, .070, sat=.5, hue=(1.03, 1, .96), contrast=1.4), gx, gy, n2)
            cm, hm = tiled(S('Asphalt020S', 1.1, .100, sat=.45, hue=(1.05, 1.0, .93), contrast=1.5), gx, gy, n2)
            age = np.clip(.45 + nC(X, Z, .11) * 2.2, 0, 1); cn = mixc(cn, cm, age); hn = hn + (hm - hn) * age
            k = smooth(-.004, .004, q)
            C = mixc(C, cn * (1 + .25 * n1)[..., None], k); hh = hh * (1 - k) + k * (hn * .0011 + .0025 + .003 * nA(X, Z, .13)) 
            seam = np.exp(-(q / (.007 + .006 * np.clip(n2 + .3, 0, 1))) ** 2) * np.clip(.7 + 1.6 * n2, 0, 1)
            C = mixc(C, np.full_like(C, .030) * np.array([1.05, 1, .95]), seam * .85); hh -= seam * .0025
            ravel = np.exp(-np.maximum(-q, 0) / .022) * (q < 0) * np.clip(.4 + 2 * n3, 0, 1); hh -= ravel * .003; C *= (1 - .3 * ravel)[..., None]
        # Трещины.
        db, wb, ds = cracks(w, X0, Z0, p, W, X, Z)
        jag = .5 + .5 * n4 + .7 * n3
        op = (.0014 + .0052 * np.clip(wb - .6, 0, 1.6)) * np.clip(.35 + 1.5 * jag, .1, 2.2)     # полураскрытие, м
        inside = smooth(.0018, -.0018, db - op - H * .0012)
        lip = np.exp(-np.maximum(db - op, 0) / (.006 + .010 * np.clip(wb - .8, 0, 1))) * np.clip(.35 + 1.8 * n3, 0, 1.2) * (1 - inside)
        fine = np.exp(-(ds / (.0011 + p * .35)) ** 2) * np.clip(.55 + 1.2 * n2, 0, 1)
        # Усталость покрытия: где ездят, у края и на просадках асфальт разбит на куски, из швов выкрошился щебень.
        zone = smooth(.10, .30, nA.fbm(X, Z, .17, 3) + .22 * trk + .16 * np.exp(-edge / .8) + .10 * n2 + .20 * smooth(-.03, .0, F("depth")) + .02) * (1 - (pm > .5) if hasR else 1)
        if zone.max() > .02:
            dn = crocodile(X, Z, zone); wn = (.0008 + .0030 * zone * np.clip(.4 + 1.6 * n3 + .6 * n2, 0, 1.5)); net = smooth(.0016, -.0008, dn - wn) * zone
            crumb = np.exp(-np.maximum(dn - wn, 0) / .009) * zone * np.clip(.3 + 1.6 * n3, 0, 1)
            fine = np.maximum(fine, net); C = mixc(C, C * .74, crumb); hh -= crumb * .0016 + net * .0035
        dirtC, dirtH = tiled(S('Ground007', 1.2, .055, sat=.7, contrast=1.2), gx, gy, n2)
        fill = np.clip(.45 + 1.8 * n2, 0, 1)
        C = mixc(C, C * .80, lip); hh -= lip * .0022
        C = mixc(C, dirtC * (.35 + .5 * fill)[..., None], inside); hh = hh * (1 - inside) - inside * (.013 * (1 - fill * .75)) + inside * dirtH * .0015
        C = mixc(C, C * .52, fine * .8); hh -= fine * .0013
        grn = np.clip(F('green') * 1.3 - .35 + n2, 0, 1)
        moss, mossH = tiled(S('Moss001', .9, .052, sat=.75, contrast=1.2), gx, gy, n2)
        k = np.clip(inside * 1.2 + np.exp(-np.maximum(db - op, 0) / .008) * .5, 0, 1) * smooth(.45, .8, grn + .35 * n3) * .9
        C = mixc(C, moss, k); hh += k * (.004 + .003 * mossH)
        pit = F('pit')
        if pit.max() > .002:                                       # выбоина: по стенкам голый щебень, на дне земля и крошка
            gr, gh = tiled(S('Gravel033', .75, .10, sat=.55, contrast=1.3), gx, gy, n2)
            k = smooth(.0015, .006, pit + .004 * n3); q = np.clip(pit / .035 + n2 * .8, 0, 1)
            C = mixc(C, mixc(gr, dirtC * .9, q), k); hh = hh * (1 - k) + k * (gh * .006 + dirtH * .002) - pit
        # Песок и земля: у бордюра, в понижениях, по краю луж. Зёрна сначала забивают поры.
        G = np.clip(F('G'), 0, 1); dep = F('depth')
        sandC, sandH = tiled(S('Gravel042', .95, .135, sat=.62, hue=(1.04, 1, .93), contrast=1.2), gx, gy, n2)
        sand2, sandH2 = tiled(S('Ground062S', 1.3, .150, sat=.45, contrast=1.1), gx, gy, n2, k=1)
        a = np.clip(.5 + 3 * n1, 0, 1); sandC = mixc(sandC, sand2, a); sandH = sandH + (sandH2 - sandH) * a
        sandC = mixc(sandC, dirtC * 1.25, np.clip(.25 + n2 * 1.6, 0, 1))
        heap = G * 1.25 - .52 + .55 * n2 + .25 * n3 + .35 * np.exp(-edge / .07)
        k = np.clip((heap - H * .34) * 3.2, 0, 1) * smooth(-.002, .012, edge)
        C = mixc(C, sandC, k * .92); hh = hh * (1 - k * .7) + k * (.0022 + .0060 * np.clip(heap, 0, 1) + sandH * .0016)
        # Резина и масло.
        t = np.clip(trk * 1.05 - .12 + .35 * n2, 0, 1) * (.65 - .35 * np.clip(H, 0, 1)); C *= (1 - .42 * t)[..., None]
        # Мох и зелень по кромке бордюра.
        k = np.clip(np.exp(-edge / .035) * 1.25 * smooth(.35, .75, F('green') + .5 * n2) + .2 * n3, 0, 1) * (edge > 0); C = mixc(C, moss * .95, k * .8); hh += k * .003
        # Сырость: лужи, поры, трещины, низ у бордюра, тень высыхает позже.
        por = -H * .5
        damp = .95 * smooth(-.020, -.001, dep) + .55 * np.exp(-np.maximum(db - op, 0) / (.030 + .05 * np.clip(n2 + .3, 0, 1))) * np.clip(wb, 0, 1.4) + .42 * np.exp(-edge / .22) + .50 * (1 - shade) + .75 * n1 + .35 * n2 + .22 * k + .10 * fine
        wa = smooth(.42, .78, damp + .16 * por + .10 * n3)
        lvl = dep - (hh + pit) * 1.0 + .0008                                  # слой воды над зерном, м
        pool = smooth(-.0004, .0011, lvl)
        fl = np.maximum(pool, .55 * smooth(.62, 1.05, damp + .20 * por + .15 * n3))
        silt = pool * smooth(.004, .016, lvl); C = mixc(C, dirtC * 1.15 + .010, silt * .40)
        hh = np.where(lvl > 0, hh * (1 - .55 * pool), hh)
        col += C * asph[..., None]; h += hh * asph; wet = np.maximum(wet, wa * asph); film = np.maximum(film, fl * asph)
        poolA = pool * asph
    else:
        poolA = np.zeros((W, W), np.float32)
    if hasP:
        c0, h0 = tiled(Scan('Ground062S', 1.3, p, .16, sat=.5), gx, gy, n2); c1, h1 = tiled(Scan('Ground007', 1.2, p, .06, sat=.7), gx, gy, n2)
        a = np.clip(.5 + 2 * n1 + n2, 0, 1); C = mixc(c0, c1, a); col += C * pave[..., None]; h += (h0 * .003) * pave; wet = np.maximum(wet, np.clip(.4 + n1 * 2, 0, 1) * pave)
    if hasL:
        S = lambda n, z, m, **k: Scan(n, z, p, m, **k)
        turf, leafy, trod, moist, inner = np.clip(F('turf'), 0, 1), np.clip(F('leafy'), 0, 1), np.clip(F('trod'), 0, 1), np.clip(F('moist'), 0, 1), F('inner')
        c0, h0 = tiled(S('ph:brown_mud_02', 1.7, .062, sat=.85, hue=(1.04, 1, .93), contrast=1.25), gx, gy, n2)
        c1, h1 = tiled(S('Ground007', 1.25, .070, sat=.75, contrast=1.15), gx, gy, n2)
        c2, h2 = tiled(S('Ground048', 1.1, .046, sat=.55, contrast=1.2), gx, gy, n2)
        a = np.clip(.35 + 2 * n1 + (h1 - h0) * .4, 0, 1); C = mixc(c0, c1, a); H = h0 + (h1 - h0) * a
        a = np.clip(-.1 + 2.6 * nC.fbm(X, Z, .5, 4) + (h2 - H) * .4, 0, 1); C = mixc(C, c2, a); H = H + (h2 - H) * a
        C = C * (1 + .3 * n2 + .22 * trod)[..., None]; hh = H * .006 * (1 - .6 * trod) + .004 * n3 * (1 - trod)
        # Дёрн: сканы низкой травы с мхом, землёй и сухостоем; ближе к игроку поверх него стоят настоящие травинки.
        t0, g0 = tiled(S('Ground003', 1.5, .072, sat=.72, hue=(.98, 1, .92), contrast=1.25), gx, gy, n2)
        t1, g1 = tiled(S('Ground037', 1.5, .068, sat=.62, hue=(.98, 1, .95), contrast=1.25), gx, gy, n2, k=1)
        t2, g2 = tiled(S('Grass004', .80, .060, sat=.66, hue=(1.06, 1, .95), contrast=1.25), gx, gy, n2, k=2)
        t3, g3 = tiled(S('Moss001', .9, .060, sat=.70, contrast=1.15), gx, gy, n2, k=3)
        a = np.clip(.5 + 3 * n1 + (g1 - g0) * .5, 0, 1); T = mixc(t0, t1, a); g = g0 + (g1 - g0) * a
        a = np.clip(.10 + 3.0 * nB.fbm(X, Z, .55, 4) + .5 * (turf - .6) + (g2 - g) * .5, 0, 1); T = mixc(T, t2, a); g = g + (g2 - g) * a
        a = np.clip(-.35 + 2.6 * nD.fbm(X, Z, .7, 4) + .9 * (moist - .5) + .5 * (1 - shade) + (g3 - g) * .4, 0, 1); T = mixc(T, t3, a); g = g + (g3 - g) * a
        T = T * (1 + .30 * nA.fbm(X, Z, 1.1, 5))[..., None] * (1 + np.array([.16, .02, -.10]) * (nC.fbm(X, Z, .35, 4) * 1.5)[..., None])
        T = T * np.array([.89, 1.05, .70], np.float32) * 1.15                 # после дождя трава свежая: в сканах она сфотографирована подсохшей
        k = np.clip((turf - .40 + .40 * n2 + .35 * n3 + .16 * (g - H)) * 3.4, 0, 1)
        C = mixc(C, T, k); hh = hh * (1 - k) + k * (.006 + .007 * g)
        l0, q0 = tiled(S('ph:forest_leaves_03', 1.6, .085, sat=.72, contrast=1.1), gx, gy, n2); l1, q1 = tiled(S('Ground038', 1.7, .085, sat=.6, contrast=1.2), gx, gy, n2)
        a = np.clip(.5 + 3 * n2, 0, 1); l0 = mixc(l0, l1, a); q0 = q0 + (q1 - q0) * a
        k = np.clip((leafy - .50 + .45 * n2 + .35 * n3 + .22 * q0) * 3.2, 0, 1) * (1 - .5 * k)
        C = mixc(C, l0, k); hh = hh * (1 - k) + k * (.007 + .005 * q0)
        wa = np.clip(.40 + .55 * (moist - .4) + .35 * (1 - shade) + .5 * n1, 0, 1)
        fl = .28 * smooth(.6, 1.0, wa + trod * .25 + .2 * n3) + .45 * smooth(.55, .9, trod + .5 * n1 - H * .15)
        col += C * lawn[..., None]; h += hh * lawn; wet = np.maximum(wet, wa * .75 * lawn); film = np.maximum(film, np.clip(fl, 0, .6) * lawn)
    # Опад и мелочь поверх всего; в луже листья плавают.
    T = np.zeros((W, W, 6), np.float32); T[..., :3] = col
    base = T[..., :3].copy()
    st = debris(T, X0, Z0, p, W, w)
    a = T[..., 5]
    col = T[..., :3] * np.where(a > .02, 1, 1)[..., None]
    lx_, ly_ = T[..., 3] * a, T[..., 4] * a
    h = h + st + a * .0018
    film = film * (1 - .75 * a); wet = wet * (1 - .55 * a)
    # Намокшая поверхность темнее и насыщеннее: свет дольше бродит внутри.
    q = np.clip(wet, 0, 1)[..., None]
    col = np.maximum(col, .004)
    col = col * (1 - q) + q * (.60 * col ** 1.12 * 1.02)
    dry_h = h
    # Наклоны: рельеф сканов, трещин и кочек.
    s_ = cv2.GaussianBlur(dry_h, (0, 0), .55)
    dzdx = cv2.Sobel(s_, cv2.CV_32F, 1, 0, ksize=3, scale=1 / (8 * p)); dzdy = cv2.Sobel(s_, cv2.CV_32F, 0, 1, ksize=3, scale=1 / (8 * p))
    nx, nz = -dzdx * 1.0 + lx_ * .7, -dzdy * 1.0 + ly_ * .7
    ny = 1 / np.sqrt(1 + nx * nx + nz * nz); nx, nz = nx * ny, nz * ny
    dirt_ao = np.clip(1 + (h - cv2.GaussianBlur(h, (0, 0), .010 / p)) / .010, .35, 1.12) * np.clip(1 + (h - cv2.GaussianBlur(h, (0, 0), .035 / p)) / .030, .55, 1.08)
    ct = np.clip(F('contact'), 0, 1)
    ndl = np.clip(nx * SUN[0] + ny * SUN[1] + nz * SUN[2], 0, 1)
    hz = math.hypot(SUN[0], SUN[2])
    ms = selfshadow(h, SUN[0] / hz, SUN[2] / hz, SUN[1] / hz * p, 9)
    ms = cv2.GaussianBlur(ms, (0, 0), .6)
    sv = sun * ms
    # Рассеянный свет с неба: у наклонной грани немного меняется, поэтому рельеф читается и в тени.
    tilt = np.clip(1 + .55 * (nx * -.25 + nz * -.15) + .8 * (ny - 1), .4, 1.2)
    E = amb * (dirt_ao * tilt * (.55 + .45 * ct))[..., None] + SUN_E * (sv * ndl)[..., None]
    A = col * E / PI
    film = np.clip(film, 0, 1)
    soft = 1 - .96 * poolA                                           # вода гладкая: наклон зерна под ней не виден
    B = np.stack([nx * soft, nz * soft, film, sv], -1)
    c = slice(PAD, PAD + N)
    return A[c, c], B[c, c], col[c, c], h[c, c]


tone = lambda A, e=2.6: srgb(np.clip((lambda x: x * (2.51 * x + .03) / (x * (2.43 * x + .59) + .14))(A * e * .6), 0, 1))
if __name__ == '__main__':
    import time
    d = sys.argv[1]; w = world(d)
    if sys.argv[2] == 'test':
        im = []
        for q in sys.argv[4:]:
            x, z, s = (*map(float, q.split(',')), 4)[:3]
            t = time.time(); A, B, C, h = compose(w, x, z, s); print(q, f'{time.time() - t:.1f} с', A.mean((0, 1)).round(3), 'плёнка', B[..., 2].mean().round(2), 'наклон', np.abs(B[..., :2]).mean().round(3))
            im.append((tone(A) * 255).astype('u1')[..., ::-1])
        cv2.imwrite(sys.argv[3], np.hstack(im), [1, 92])
