"""Страницы стен: сканы штукатурки и бетона, смешанные по причинам износа, с готовым светом. wall_page.py <.cache/v3> test out.jpg номер … | build <куда>"""
import json, math, os, sys
import cv2
import numpy as np
from scipy import ndimage as ndi
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scans import LUM, Noise, Scan, smooth, srgb  # noqa: E402
from ground_page import SUN, SUN_E, selfshadow, tone  # noqa: E402
import walls  # noqa: E402

N, G = walls.N, walls.G
cv2.setNumThreads(1)
nA, nB, nC, nD = Noise(21), Noise(22), Noise(23), Noise(24)
W_ = None
BASE, FLOOR = .92, 2.7


class World:
    def __init__(s, d):
        s.F, s.S, _ = walls.load(d); s.pages = json.load(open(d + '/wall_pages.json'))
        m = cv2.imread('.cache/world/raw/mask_walls.png', cv2.IMREAD_UNCHANGED).astype(np.float32) / 255
        s.mask = m[..., [2, 1, 0, 3]] if m.shape[2] == 4 else m
        s.sky, s.sky_ok = np.load(d + '/wl_sky.npy'), np.load(d + '/wl_sky_ok.npy'); s.sun, s.sun_ok = np.load(d + '/wl_sun.npy'), np.load(d + '/wl_sun_ok.npy')
        s.info = {k: details(s.F[k], *s.S[k], k) for k in s.S}


def details(f, U, Q, fi):
    """Проёмы по отливам и трещины: от углов окон, вдоль швов и свободные."""
    r = np.random.default_rng(700 + fi)
    n = np.cross(Q[:, 1, :3] - Q[:, 0, :3], Q[:, 2, :3] - Q[:, 0, :3]); n /= np.linalg.norm(n, axis=1)[:, None] + 1e-12
    low = (n[:, 1] > .8) & (Q[..., 2].min(1) < -.1); top = (n[:, 1] < -.8) & (Q[..., 2].min(1) < -.1)
    a = {(round(q[:, 0].min(), 2), round(q[:, 1].mean(), 2)): q[:, 0].max() for q in Q[low]}
    b = [(q[:, 0].min(), q[:, 1].mean()) for q in Q[top]]
    win = []
    for (x0, y), x1 in a.items():
        t = [v for u, v in b if abs(u - x0) < .05 and v > y]
        if t:
            win.append((x0, x1, y, min(t)))
    L = []
    def walk(x, y, a, n, bend, w, lim=None):
        P = [(x, y)]
        for _ in range(n):
            a += r.normal(0, bend); x += math.cos(a) * .02; y += math.sin(a) * .02; P.append((x, y))
        P = np.array(P) + r.normal(0, .0012, (len(P), 2)); L.append((P.astype(np.float32), w))
        if n > 25 and r.random() < .5:
            i = int(r.integers(8, n - 5)); walk(*P[i], a + r.choice([-1, 1]) * r.uniform(.5, 1.1), n // 3, bend, w * .7)
    for x0, x1, y0, y1 in win:
        for x, sx in ((x0, -1), (x1, 1)):
            for y, sy in ((y0, -1), (y1, 1)):
                if r.random() < .34:
                    walk(x, y, math.atan2(sy * r.uniform(.5, 1.6), sx), int(r.uniform(12, 70)), .16, r.uniform(.5, 1.6))
    for _ in range(int(f['L'] * 14.5 / 26)):
        walk(r.uniform(0, f['L']), r.uniform(.6, 14), r.uniform(0, 6.28), int(r.uniform(15, 70)), .22, r.uniform(.3, .9))
    return dict(win=win, cracks=L)


def scan(name, size, p, **k):
    return Scan(name, size, p, **k)


def two(s, gx, gy, sel, k=0, sharp=5.):
    c0, h0 = s.at(gx, gy, 1 + k); c1, h1 = s.at(gx, gy, 2 + k)
    w = np.clip(.5 + sel * sharp + (h0 - h1) * .7, 0, 1)
    return c1 + (c0 - c1) * w[..., None], h1 + (h0 - h1) * w


def region_up(v, ok, reg, regs, n):
    """Увеличение света по областям: темнота откоса не просачивается на стену и обратно."""
    out = np.zeros((n, n, v.shape[2]), np.float32); st = n // v.shape[0]; h = st // 2
    low = reg[h::st, h::st]
    for q in regs:
        m = (ok & (low == q)).astype(np.float32); hi = reg == q
        if not hi.any():
            continue
        if m.sum() < 2:
            m = ok.astype(np.float32)
        a = v * m[..., None]; w = m.copy()
        for s in (0, .8, 2.5, 8, 40):                       # пустые места заполняются соседями той же области
            if s:
                e = w < .02; A = cv2.GaussianBlur(v * m[..., None], (0, 0), s); W = cv2.GaussianBlur(m, (0, 0), s)
                A = A[..., None] if A.ndim == 2 else A
                g = e & (W > 1e-6); a[g] = A[g] / W[g][:, None]; w[g] = 1
        u = cv2.resize(a, (n, n), interpolation=cv2.INTER_LINEAR); u = u[..., None] if u.ndim == 2 else u
        out[hi] = u[hi]
    return out


def compose(w, j):
    pg = w.pages[j]; fi, x0, y0, s = pg['f'], pg['x'], pg['y'], pg['s']; f = w.F[fi]; p = s / (N - 2 * G)
    O, ok = walls.rasterize(w.S[fi], (x0, y0, s))
    if not ok.all():
        i = ndi.distance_transform_edt(~ok, return_distances=False, return_indices=True); O = O[tuple(i)]
    X, Y, Zp = O[..., 0], O[..., 1], O[..., 2]
    nl = O[..., 3:6] / (np.linalg.norm(O[..., 3:6], axis=2)[..., None] + 1e-9)
    tint, ao, var, kind = O[..., 6:9] ** 2, O[..., 9], O[..., 12], np.round(O[..., 13])
    ax = np.argmax(np.abs(nl), 2); reg = np.where(ax == 2, 0, np.where(ax == 0, np.where(nl[..., 0] > 0, 1, 2), np.where(nl[..., 1] > 0, 3, 4)))
    reg = np.where((np.abs(nl[..., 2]) > .3) | (Zp > -.03), 0, reg)
    R = np.array(f['M'])[:3, :3]
    # Место в скане: на откосах вторая координата — глубина.
    lx = x0 + (np.arange(N) + .5 - G) * p; ly = y0 + (np.arange(N) + .5 - G) * p
    gx, gy = np.round(lx / p).astype(np.int64) + 100000 + fi * 3111, np.round(-ly / p).astype(np.int64) + 100000 + fi * 1777
    H = X + fi * 71.3; D = np.maximum(-Zp, 0) * (reg > 0)
    n1, n2, n3, n4 = nA.fbm(H, Y, .30, 4), nB.fbm(H, Y, 1.3, 4), nC.fbm(H, Y, 6, 4), nD.fbm(H + D, Y + D, 28, 2)
    st = nB(H * 1.0, Y * .045, 9.0) * .6 + nC(H, Y * .06, 27.) * .4                             # вертикальные струи
    r = f['rect']; mx, my = (r['x'] + np.clip(X, .02, f['L'] - .02) * r['ppm']) - .5, (r['y'] + np.clip(Y, .02, f['H'] - .02) * r['ppm']) - .5
    M = cv2.remap(w.mask, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_CUBIC)
    peel, grime, wet = M[..., 0], M[..., 1], np.clip(M[..., 2], 0, 1)
    fine = s < 6
    # --- штукатурка: два скана разного масштаба дают зерно, цвет дома задаёт окраска
    k = dict(mean=1., sat=.35)
    c1, h1 = two(scan('ms:th_plastered_wall', 2.6 if fine else 5.2, p, **k), gx, gy, n2, 0)
    c2, h2 = two(scan('PaintedPlaster012', 2.1 if fine else 4.2, p, **k), gx, gy, n3, 3)
    c3, h3 = two(scan('Plaster005', 3.1 if fine else 5.3, p, contrast=1.3, **k), gx, gy, -n2, 5)
    paint = tint * .74 * (1 + .13 * n1 + .07 * n2 + .16 * (var - .5))[..., None] * (c1 ** .8 * c2 ** .55 * c3 ** .75)
    # выгоревшая краска светлее и серее, под выступами осталась прежней
    fade = np.clip(.45 + n1 * .9 + n2 * .4, 0, 1)[..., None]; gray = (paint @ LUM)[..., None]
    paint = paint * (1 - .28 * fade) + (gray * .9 + .05) * .28 * fade
    ph = .00045 * h1 + .0003 * h2 + .0002 * h3
    # --- под краской: старый слой, шпаклёвка, серая штукатурка
    c4, h4 = two(scan('Plaster007', 1.9 if fine else 3.8, p, mean=.36, sat=.7, hue=(1.04, 1., .93), contrast=1.15), gx, gy, n2, 9)
    c5, h5 = two(scan('ms:acg_concrete_037', 1.4 if fine else 2.8, p, mean=.23, sat=.25, hue=(1.06, 1., .90), contrast=1.2), gx, gy, n3, 11)
    _, h6 = scan('PaintedPlaster011', 2.9 if fine else 5., p, even=.5).at(gx, gy, 13); c6, _ = scan('PaintedPlaster008', 3.7 if fine else 6., p, even=.3).at(gx, gy, 14)
    pat = smooth(.0, .22, c6[..., 0] - c6[..., 2] + .06) - .4 + h6 * .4                      # рисунок настоящего отслоения
    q = peel + .16 * pat + .22 * n3 + .10 * n4 + .10 * h1
    e1, e2 = smooth(.655, .675, q), smooth(.80, .825, q + .10 * n2)
    wall = paint; h = ph + .0009
    old = c4 * np.array([1.02, 1.0, .94], np.float32) * (.8 + .35 * n2[..., None])
    rim = np.clip(smooth(.60, .655, q) - e1, 0, 1)
    wall = wall * (1 + .10 * rim[..., None])
    wall = wall + (old - wall) * e1[..., None]; h = h + (ph * .3 + .0006 * h4 * .6 - h) * e1
    wall = wall + (c5 - wall) * e2[..., None]; h = h + (-.0022 + .0014 * h5 - h) * e2
    # --- скол до бетона
    c7, h7 = scan('Concrete025', 1.1 if fine else 1.9, p, mean=.225, sat=.5, hue=(1.05, 1., .91), contrast=1.25).at(gx, gy, 15); c8, h8 = scan('ph:rough_concrete', 1.3, p, mean=.20, sat=.5, hue=(1.05, 1., .9), contrast=1.3).at(gx, gy, 16)
    t = np.clip(.5 + 3 * n3 + h7 - h8, 0, 1)[..., None]
    sp = (c8 + (c7 - c8) * t) * np.array([1.06, 1.0, .91], np.float32) * (.55 + .6 * np.clip(ao, 0, 1))[..., None]
    b = (kind == 1).astype(np.float32); b = cv2.GaussianBlur(b, (0, 0), .8)
    wall = wall + (sp - wall) * b[..., None]; h = h * (1 - b) + b * (Zp + .0032 * h7 + .002 * h8 + .003 * n3) * (reg == 0)
    # --- цоколь и цементные заделки
    c9, h9 = two(scan('ms:acg_concrete_039', 2.2, p, mean=.30, sat=.7), gx, gy, n2, 17); c10, h10 = two(scan('ph:concrete_wall_008', 2.4, p, mean=.27, sat=.8, contrast=1.1), gx, gy, n1, 19)
    pl = np.where((Y < BASE - .02)[..., None], c9 * .75 + c10 * .35, c10 * 1.15) * np.array([1.05, 1., .92], np.float32) * (tint / .6) ** .8 * (1 + .25 * n1 + .15 * n2)[..., None]
    chip = smooth(.62, .66, .42 + .5 * n2 + .45 * n3 + .25 * n4 + .30 * np.exp(-np.maximum(Y, 0) / .25)); pl = pl + (c7 * .95 - pl) * (chip * .85)[..., None]
    b2 = cv2.GaussianBlur((kind == 2).astype(np.float32), (0, 0), .7)
    wall = wall + (pl - wall) * b2[..., None]; h = h + (Zp * (np.abs(Zp) < .03) + .0008 * h9 + .0006 * h10 - .0025 * chip - h) * b2
    b3 = cv2.GaussianBlur((kind == 3).astype(np.float32), (0, 0), .6)
    wall = wall + (np.array([.085, .082, .078], np.float32) * (1 + .5 * n3 + .3 * n4)[..., None] - wall) * b3[..., None]; h = h + (-.013 + .001 * n4 - h) * b3
    # --- трещины
    im = np.zeros((N * 2, N * 2), np.uint8); hit = False
    for P, wd in w.info[fi]['cracks']:
        a, c = P.min(0), P.max(0)
        if c[0] < x0 - .1 or a[0] > x0 + s + .1 or c[1] < y0 - .1 or a[1] > y0 + s + .1:
            continue
        hit = True
        I = np.round(((P - (x0, y0)) / p + G) * 2 * 16 - 8).astype(np.int32).reshape(-1, 1, 2); cv2.polylines(im, [I], False, int(min(255, 150 * wd)), 1, cv2.LINE_8, 4)
    if hit:
        dst = cv2.resize(cv2.distanceTransform((im == 0).astype(np.uint8), cv2.DIST_L2, 5), (N, N), interpolation=cv2.INTER_AREA) * p / 2
        wd = cv2.resize(cv2.dilate(im, np.ones((15, 15))), (N, N), interpolation=cv2.INTER_AREA).astype(np.float32) / 150 * (kind != 3) * (kind != 1)
        cr = np.clip(1 - (dst / (.0016 * np.maximum(wd * (1 + n4), .15) + p * .25)), 0, 1) * np.clip(wd * 1.6, 0, 1)
        wall = wall * (1 - .80 * cr[..., None]); h = h - .004 * cr
        wall = wall * (1 - .16 * np.exp(-dst / .022) * np.clip(wd, 0, 1) * (1 + 2 * n3))[..., None]
    # --- грязь: потёки по струям, пыль на уступах, копоть под парапетом
    lk, _ = scan('PaintedPlaster011', 5.1, p, mean=1., even=.2).at(gx, gy, 23); lk = np.clip((lk @ LUM) - 1, -.5, .5)
    g = np.clip((grime - .10) * 1.35, 0, 1.4) * np.clip(.62 + 1.7 * st + .5 * n3 + .5 * lk, .05, 1.5)
    dirt = np.array([.105, .092, .070], np.float32) * (1 + .5 * n2)[..., None]
    a = np.clip(g * .78, 0, .86)[..., None]
    wall = wall * (1 - a) + (wall * .32 + dirt * .62) * a
    rust = smooth(.62, .92, grime + .5 * st + .25 * n2) * smooth(.0, .3, n1 + .05); wall = wall * (1 - .5 * rust[..., None] * np.array([.25, .55, .85], np.float32))
    # --- сырость после дождя: снизу, в потёках и на откосах отливов
    damp = np.clip(wet * 1.15 + .5 * smooth(.35, .9, grime + st * .8) + .55 * np.exp(-np.maximum(Y + .02 - .10 * n2, 0) / .20) + .22 * smooth(.05, .5, n1 + .4 * st), 0, 1)
    moss = smooth(.35, .75, np.exp(-np.maximum(Y, 0) / .22) * 1.0 + .55 * n2 + .5 * n3 - .15) * (Y < 1.2)
    ms_, hm = scan('Moss001', .9, p, mean=.055).at(gx, gy, 25); wall = wall + (ms_ - wall) * (moss * .8)[..., None]; h = h + .0015 * hm * moss
    spl = np.exp(-np.maximum(Y, 0) / .33) * np.clip(.75 + 1.4 * n3, 0, 1.2); wall = wall + (np.array([.085, .068, .048], np.float32) - wall) * np.clip(spl * .55, 0, .8)[..., None]
    wall = np.maximum(wall, .006)
    q = damp[..., None]; wall = wall * (1 - q) + q * .60 * wall ** 1.10
    # --- рельеф и свет
    s_ = cv2.GaussianBlur(h, (0, 0), .6)
    dx, dy = cv2.Sobel(s_, cv2.CV_32F, 1, 0, ksize=3, scale=1 / (8 * p)), cv2.Sobel(s_, cv2.CV_32F, 0, 1, ksize=3, scale=1 / (8 * p))
    flat = reg == 0
    dx, dy = np.clip(dx, -1.5, 1.5) * flat, np.clip(dy, -1.5, 1.5) * flat
    n = nl.copy(); n[..., 0] -= dx * nl[..., 2]; n[..., 1] -= dy * nl[..., 2]; n /= np.linalg.norm(n, axis=2)[..., None] + 1e-9
    L = R.T @ SUN; ndl = np.clip(n @ L.astype(np.float32), 0, 1)
    ao_ = np.clip(1 + (h - cv2.GaussianBlur(h, (0, 0), .008 / p)) / .008, .4, 1.1) * np.clip(1 + (h - cv2.GaussianBlur(h, (0, 0), .03 / p)) / .035, .5, 1.05)
    regs = np.unique(reg)
    amb = np.maximum(region_up(w.sky[j].astype(np.float32), w.sky_ok[j], reg, regs, N), .003); amb = amb + ((amb @ LUM)[..., None] - amb) * .30
    sun = region_up(w.sun[j].astype(np.float32) / 255, w.sun_ok[j], reg, regs, N)[..., 0]
    sun = np.where(flat, cv2.GaussianBlur(sun, (0, 0), .011 / p), sun)
    if L[2] > .05:
        z = math.hypot(L[0], L[1]); sun = sun * cv2.GaussianBlur(selfshadow(h, L[0] / z, L[1] / z, L[2] / z * p, 7), (0, 0), .6)
    E = amb * (ao_ * np.clip(1 + .30 * dy * -1, .6, 1.35))[..., None] + SUN_E * (sun * ndl)[..., None]
    return wall * E / math.pi, wall


def world(d):
    global W_
    if W_ is None:
        W_ = World(d)
    return W_


SCALE = 1.5


def one(a):
    import pages
    j, d, out = a; A, _ = compose(world(d), j); n, fa, _ = pages.page(A, None, SCALE)
    open(f'{out}/w{j}.bin.part', 'wb').write(n + fa); os.replace(f'{out}/w{j}.bin.part', f'{out}/w{j}.bin'); return A.max()


if __name__ == '__main__':
    import time
    d = sys.argv[1]; w = world(d)
    if sys.argv[2] == 'test':
        im = []
        for j in map(int, sys.argv[4:]):
            t = time.time(); A, C = compose(w, j); print(j, w.pages[j], f'{time.time() - t:.1f} с', A.mean((0, 1)).round(3), 'альбедо', C.mean((0, 1)).round(3))
            im.append((tone(A) * 255).astype('u1')[::-1, :, ::-1])
        cv2.imwrite(sys.argv[3], np.hstack(im), [1, 92])
    else:
        from multiprocessing import Pool
        out = sys.argv[3]; t0 = time.time()
        with Pool(4) as p:
            for k, _ in enumerate(p.imap_unordered(one, [(j, d, out) for j in range(len(w.pages))])):
                if k % 20 == 19:
                    print(k + 1, '/', len(w.pages), f'{(time.time() - t0) / (k + 1):.1f} с на страницу', flush=True)
        print('готово', len(w.pages))
