"""Маска износа фасадов. У каждого пятна есть причина: вода из-под отлива, капёж кондиционера, сырость цоколя, швы."""
import numpy as np
import cv2
from scipy import ndimage as ndi


def noise(shape, cell, rng, octaves=4):
    out = np.zeros(shape, np.float32)
    for o in range(octaves):
        c = max(1.5, cell / 2 ** o)
        n = rng.random((int(shape[0] / c) + 3, int(shape[1] / c) + 3)).astype(np.float32)
        out += cv2.resize(n, (shape[1], shape[0]), interpolation=cv2.INTER_CUBIC) / 2 ** o
    return out / (2 - 2 ** (1 - octaves)) - .5


def paint(facades, atlas, base_y, floor, seed=4):
    A = np.zeros((atlas.h, atlas.w, 4), np.float32)
    A[..., 3] = 1
    for fi, f in enumerate(facades):
        rng = np.random.default_rng(seed * 100 + fi)
        r = f.rect
        k = r['ppm']
        h, w = r['h'], r['w']
        x = (np.arange(w) + .5) / k
        y = (np.arange(h) + .5) / k
        X, Y = np.meshgrid(x, y)
        age = f.style.get('age', .5)
        big, mid, fine = noise((h, w), 4.0 * k, rng), noise((h, w), 1.1 * k, rng), noise((h, w), .22 * k, rng, 3)
        streaky = cv2.resize(rng.random((max(2, h // int(4 * k) + 2), w)).astype(np.float32), (w, h), interpolation=cv2.INTER_LINEAR)
        streaky = ndi.gaussian_filter1d(streaky, .02 * k + .5, axis=1)
        peel = .20 + .26 * age + .42 * big + .34 * mid + .16 * fine
        grime = .16 + .30 * big + .16 * mid
        wet = np.zeros((h, w), np.float32)
        # Цоколь и низ стены: капиллярная влага, брызги, соль — штукатурка отходит первой.
        low = np.exp(-np.maximum(Y - base_y, 0) / .55)
        peel += .30 * low * (.5 + 1.3 * (mid + .3)); grime += .34 * low; wet += .50 * np.exp(-np.maximum(Y - .35, 0) / .5) * np.clip(.6 + mid * 2, 0, 1)
        # Верх под парапетом: протечки.
        top = np.exp(-(f.H - Y) / .7)
        grime += .60 * np.exp(-(f.H - Y) / 1.3) * np.clip(streaky * 2.2 - .75, 0, 1.2) + .20 * top; peel += .16 * top

        def drip(cx, wd, y0, ln, a, p=0.0):
            """Подтёк вниз от точки: сужается, рвётся по вертикальному шуму."""
            i0, i1 = max(0, int((cx - wd * 1.6) * k)), min(w, int((cx + wd * 1.6) * k) + 1)
            j0, j1 = max(0, int((y0 - ln) * k)), min(h, int(y0 * k) + 1)
            if i1 <= i0 or j1 <= j0:
                return
            t = np.clip((y0 - Y[j0:j1, i0:i1]) / ln, 0, 1)
            s = np.exp(-((X[j0:j1, i0:i1] - cx) / (wd * (1 - .45 * t))) ** 2) * (1 - t) ** 1.3 * np.clip(streaky[j0:j1, i0:i1] * 1.7 - .15, 0, 1.2)
            grime[j0:j1, i0:i1] += a * s
            peel[j0:j1, i0:i1] += p * s

        for cu, v0, W, H, d in f.windows:
            for s in (-1, 1):  # вода стекает с углов отлива
                drip(cu + s * (W / 2 + .02), .055, v0, rng.uniform(.7, 2.3), rng.uniform(.5, 1.15), .10)
            drip(cu, W * .36, v0, rng.uniform(.4, 1.0), .28)
            q = np.exp(-((np.maximum(np.abs(X - cu) - W / 2, 0)) ** 2 + np.maximum(np.maximum(v0 - Y, Y - v0 - H), 0) ** 2) / .012)
            peel += .10 * q * (rng.random() < .5)
        for u, v in f.acs:
            drip(u - .05, .05, v - .25, rng.uniform(1.6, 3.4), 1.0, .26); drip(u + .28, .03, v - .3, .8, .7); drip(u - .28, .03, v - .3, .7, .7)
        for u, t in f.pipes:
            q = np.exp(-((X - u) / .22) ** 2)
            grime += .20 * q; wet += .40 * q * np.exp(-Y / .9); peel += .22 * q * np.clip(mid + .35, 0, 1) + .4 * q * np.exp(-Y / 1.1)
        for cu, v0, W, D in f.balconies:
            for s in (-1, 1):
                drip(cu + s * W / 2, .08, v0 - .1, rng.uniform(.8, 2.0), .7, .22)
            peel += .16 * np.exp(-((np.maximum(np.abs(X - cu) - W / 2, 0)) ** 2 + (Y - v0) ** 2) / .05)
        for cu, cv, r_ in f.spalls:  # вокруг скола краска тоже отстаёт, вниз тянется пыльный след
            peel += .30 * np.exp(-(np.hypot(X - cu, Y - cv) / (r_ * 1.35)) ** 4) * np.clip(.55 + 1.6 * mid + fine, 0, 1.2)
            drip(cu, r_ * .7, cv - r_ * .5, 1.1, .45)
        # Швы: по кромкам панелей краска держится хуже.
        dv = np.min([np.abs(X - u) for u in f.seams_v], 0) if f.seams_v else np.full_like(X, 9)
        dh = np.abs((Y - base_y + floor / 2) % floor - floor / 2)
        seam = np.exp(-np.minimum(dv, dh) / .05)
        peel += .13 * seam * (.4 + mid); grime += .14 * seam
        # Трещины идут от углов проёмов — там концентрируются напряжения.
        im = np.full((h, w), 255, np.uint8)
        for cu, v0, W, H, d in f.windows:
            for sx in (-1, 1):
                for up in (0, 1):
                    if rng.random() < .30 * age + .05:
                        px, py = cu + sx * W / 2, v0 + up * H
                        a = np.arctan2(1 if up else -1, sx) + rng.normal(0, .3)
                        pts = [(px * k, py * k)]
                        for _ in range(int(rng.uniform(5, 18))):
                            a += rng.normal(0, .35); px += np.cos(a) * .06; py += np.sin(a) * .06
                            pts.append((px * k, py * k))
                        cv2.polylines(im, [np.array(pts, np.int32)], False, 0, 1)
        cr = np.clip(ndi.distance_transform_edt(im > 0) / k / .12, 0, 1) if (im == 0).any() else np.ones((h, w))
        peel += .16 * (1 - cr) * (mid + .4)
        out = np.stack([peel, grime, wet, cr], -1)
        # Поля вокруг прямоугольника заполняем краем, иначе mip-уровни подмешают соседа.
        pad = atlas.pad
        out = np.pad(np.clip(out, 0, 1), ((pad, pad), (pad, pad), (0, 0)), 'edge')
        A[r['y'] - pad:r['y'] + h + pad, r['x'] - pad:r['x'] + w + pad] = out[:, :]
    return (A * 255 + .5).astype(np.uint8)
