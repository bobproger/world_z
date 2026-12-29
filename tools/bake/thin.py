"""Упрощение похожих блоков ASTC, чтобы APK сжимался сильнее: thin.py <откуда, pages> <куда> [порог] [номера…]
Блок 6×6 заменяется уже встреченным рядом, если разница незаметна (как RDO в сжатии текстур): одинаковые 16 байт zip хранит почти даром.
Порог — средняя ошибка в единицах 0…255 сверх обычной потери ASTC; у гладких блоков он строже, иначе на ровном видны швы."""
import glob, os, sys, zlib
from multiprocessing import Pool
import numba as nb
import numpy as np
import astc_encoder as ae

SIZES_A, SIZES_B = [1024, 512, 256, 128, 64, 32, 16, 8], [512, 256, 128, 64, 32, 16, 8]
WIN = 160


def decode(b, n, srgb):
    c = ae.ASTCContext(ae.ASTCConfig(ae.ASTCProfile.LDR_SRGB if srgb else ae.ASTCProfile.LDR, 6, 6, 1, 0), 1)
    im = ae.ASTCImage(ae.ASTCType.U8, n, n, 1); r = c.decompress(b, im, ae.ASTCSwizzle.from_str('RGBA'))
    return np.frombuffer((r if r is not None else im).data, np.uint8).reshape(n, n, 4)


@nb.njit(fastmath=True, cache=True)
def pick(B, X, W, lim, floor, vary, win, bx):
    """B — байты блоков, X — их точки [блок, 144], W — вес каналов. Блок сравнивается с соседями сверху и с недавними."""
    n = len(B); src = np.arange(n); hits = 0
    for i in range(1, n):
        m = np.zeros(4, np.float32); v = 0.0
        for k in range(144): m[k & 3] += X[i, k]
        for k in range(144): v += W[k & 3] * (X[i, k] - m[k & 3] / 36) ** 2
        best = min(lim * lim, floor + vary * v / 36); j = -1             # в пёстром месте подмена незаметна, на ровном — нет
        for t in range(win):
            c = i - 1 - t if t < win - 24 else i - bx - 12 + (t - win + 24)
            if c < 0 or c >= i: continue
            c = src[c]; s = 0.0; stop = best * 36
            for k in range(144):
                d = X[i, k] - X[c, k]; s += W[k & 3] * d * d
                if s > stop: break
            if s < stop: best = s / 36; j = c
        if j >= 0: src[i] = j; hits += 1
    return src, hits


def level(b, n, srgb, lim):
    w = (n + 5) // 6; B = np.frombuffer(b, np.uint8).reshape(-1, 16); P = np.zeros((w * 6, w * 6, 4), np.float32); im = decode(b, n, srgb)
    P[:n, :n] = im; P[n:, :n] = im[-1:]; P[:, n:] = P[:, n - 1:n]
    X = P.reshape(w, 6, w, 6, 4).transpose(0, 2, 1, 3, 4).reshape(w * w, 144).copy()
    W = np.array([.30, .59, .11, 0] if srgb else [.35, .35, .15, .15], np.float32)
    # Наклон зёрен виден только в блике, поэтому слою рельефа позволено отступить дальше.
    s, h = pick(B, X, W, *((lim, 4.0, .28) if srgb else (18., 14.0, 1.)), WIN, w); return B[s].tobytes(), h / len(B), float(np.sqrt((W * (P.reshape(w, 6, w, 6, 4).transpose(0, 2, 1, 3, 4).reshape(w * w, 36, 4) - X[s].reshape(w * w, 36, 4)) ** 2).sum(-1).mean()))


def one(q):
    f, out, lim = q; d = open(f, 'rb').read(); o = 0; r = []; inf = []
    for sizes, srgb in ((SIZES_A, True), (SIZES_B, False)):
        for n in sizes:
            k = ((n + 5) // 6) ** 2 * 16
            if o >= len(d): break
            b = d[o:o + k]; o += k
            if n >= 256:
                b, h, e = level(b, n, srgb, lim); inf.append((n, srgb, round(h, 2), round(e, 2)))
            r.append(b)
    r = b''.join(r) + d[o:]; assert len(r) == len(d)
    open(f'{out}/{os.path.basename(f)}', 'wb').write(r); return len(d), len(zlib.compress(d, 9)), len(zlib.compress(r, 9)), inf


if __name__ == '__main__':
    src, out, lim = sys.argv[1], sys.argv[2], float(sys.argv[3]) if len(sys.argv) > 3 else 9; os.makedirs(out, exist_ok=True)
    F = [f'{src}/{k}.bin' for k in sys.argv[4:]] or sorted(glob.glob(src + '/*.bin')); a = np.zeros(3)
    with Pool(int(os.environ.get('JOBS', 4))) as p:
        for k, r in enumerate(p.imap_unordered(one, [(f, out, lim) for f in F])):
            a += r[:3]
            if len(F) < 12: print(r[1:])
    print('страниц', len(F), 'МБ', (a / 1e6).round(1), 'сжатие было', round(a[1] / a[0], 3), 'стало', round(a[2] / a[0], 3))
