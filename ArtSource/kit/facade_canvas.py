"""Холст фасада: слои материалов с высотой рельефа. Из одного описания получаются карты атласа и прямоугольники глубины для геометрии.

Координаты в метрах: x вправо, y вверх от тротуара. Блок стиля - 4 оси по 3,2 м и 12 м высоты:
первый этаж 0-4,4; два типовых этажа 4,4-7,6-10,8; карниз 10,8-12.
"""
import functools, os
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

BAY, BLOCK_W, BLOCK_H, GROUND, FLOOR = 3.2, 12.8, 12.0, 4.4, 3.2
TOP = GROUND + 2 * FLOOR
PX = 80; SS = 2; S = PX * SS                       # пикселей на метр: в атласе и при рисовании
FONTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'fonts')
ACG = [None]


def lin(c): c = np.asarray(c, float); return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - 0.055)


@functools.lru_cache(None)
def tex(name):
    """Карты набора ambientCG: линейный цвет, нормаль DirectX, шероховатость."""
    def load(m, mode):
        f = os.path.join(ACG[0], f'{name}_1K-JPG_{name}_1K-JPG_{m}.jpg'); return np.asarray(Image.open(f).convert(mode).resize((1024, 1024), Image.LANCZOS), np.float32) / 255 if os.path.exists(f) else None
    c = lin(load('Color', 'RGB')).astype(np.float32); n = load('NormalDX', 'RGB'); r = load('Roughness', 'L'); USED.add(name)
    return c, (n[..., :2] * 2 - 1 if n is not None else np.zeros((1024, 1024, 2), np.float32)), (r if r is not None else np.full((1024, 1024), 0.8, np.float32)), c.mean((0, 1))


USED = set()


def noise(h, w, cells, seed, octaves=4):
    r = np.random.default_rng(seed); out = np.zeros((h, w), np.float32); a = 1.0; t = 0
    for o in range(octaves):
        k = cells * 2 ** o; g = r.random((max(2, int(k * h / w)) + 1, k)); g = np.concatenate([g, g[:, :1]], 1); y = np.linspace(0, g.shape[0] - 1.001, h); x = np.linspace(0, k, w, endpoint=False)
        out += a * ndimage.map_coordinates(g, np.meshgrid(y, x, indexing='ij'), order=1).astype(np.float32); t += a; a *= 0.55
    return out / t


class Canvas:
    def __init__(self, w=BLOCK_W, h=BLOCK_H, seed=0):
        self.w, self.h = w, h; H, W = int(round(h * S)), int(round(w * S)); self.H, self.W = H, W; self.seed = seed
        self.col = np.zeros((H, W, 3), np.float32); self.rough = np.full((H, W), 0.8, np.float32); self.metal = np.zeros((H, W), np.float32)
        self.g = np.zeros((H, W), np.float32); self.r = np.zeros((H, W), np.float32); self.n = np.zeros((H, W, 2), np.float32); self.wall = np.ones((H, W), np.float32)
        self.geo = []; self.X, self.Y = np.meshgrid((np.arange(W) + 0.5) / S, h - (np.arange(H) + 0.5) / S)

    # ---- маски
    def box(self, x0, y0, x1, y1):
        return slice(max(0, int(round((self.h - y1) * S))), max(0, int(round((self.h - y0) * S)))), slice(max(0, int(round(x0 * S))), max(0, int(round(x1 * S))))

    def poly(self, pts):
        im = Image.new('L', (self.W, self.H)); ImageDraw.Draw(im).polygon([(x * S, (self.h - y) * S) for x, y in pts], fill=1); return np.asarray(im, bool)

    # ---- заливка
    def paint(self, where, texture=None, scale=2.0, tint=None, rough=None, metal=0.0, relief=0.0, base=None, depth=None, bump=1.0, contrast=1.0, wall=0.0):
        """where: (срезы) или булева маска. tint задаёт средний цвет, текстура - его рисунок. relief - высота над текущей плоскостью, см."""
        if isinstance(where, tuple): m = np.zeros((self.H, self.W), bool); m[where] = True; sl = where
        else:
            m = where; ys, xs = np.nonzero(m)
            if not len(ys): return
            sl = (slice(ys.min(), ys.max() + 1), slice(xs.min(), xs.max() + 1))
        k = m[sl]; X, Y = self.X[sl], self.Y[sl]
        if not k.size: return
        if texture:
            c, n, r, mean = tex(texture); i = (np.floor(-Y / scale * 1024).astype(int)) % 1024; j = (np.floor(X / scale * 1024).astype(int)) % 1024
            q = c[i, j] / mean; q = np.maximum(1 + (q - 1) * contrast, 0.05); col = q * (np.asarray(tint, np.float32) if tint is not None else mean); nn = n[i, j] * bump; rr = r[i, j]
            if rough is not None: rr = np.clip(rr / max(1e-3, r.mean()) * rough, 0.04, 1)
        else: col = np.broadcast_to(np.asarray(tint, np.float32), k.shape + (3,)); nn = np.zeros(k.shape + (2,), np.float32); rr = np.full(k.shape, 0.7 if rough is None else rough, np.float32)
        self.col[sl] = np.where(k[..., None], col, self.col[sl]); self.n[sl] = np.where(k[..., None], nn, self.n[sl]); self.rough[sl] = np.where(k, rr, self.rough[sl]); self.metal[sl] = np.where(k, metal, self.metal[sl])
        self.wall[sl] = np.where(k, wall, self.wall[sl]); self.r[sl] = np.where(k, relief if base is None else base, self.r[sl])
        if depth is not None: self.g[sl] = np.where(k, depth, self.g[sl])

    def block(self, x0, y0, x1, y1, depth, **kw):
        """Прямоугольник настоящей глубины: попадает и в карты, и в геометрию."""
        self.geo.append((round(x0, 3), round(y0, 3), round(x1, 3), round(y1, 3), float(depth))); self.paint(self.box(x0, y0, x1, y1), depth=depth, **kw)

    def rect(self, x0, y0, x1, y1, **kw): self.paint(self.box(x0, y0, x1, y1), **kw)

    def line(self, x0, y0, x1, y1, w=0.012, relief=-1.0, dark=0.45):
        """Шов или руст: углубление с потемнением."""
        sl = self.box(min(x0, x1) - w / 2, min(y0, y1) - w / 2, max(x0, x1) + w / 2, max(y0, y1) + w / 2); self.r[sl] = relief; self.col[sl] *= dark

    def text(self, x, y, size, s, tint, relief=2.0, font='Manrope-ExtraBold.ttf', rough=0.45, center=True):
        f = next((os.path.join(d, n) for d, _, fs in os.walk(FONTS) for n in fs if n == font), None) or next(os.path.join(d, n) for d, _, fs in os.walk(FONTS) for n in fs if n.endswith('.ttf'))
        ft = ImageFont.truetype(f, int(size * S * 1.35))
        if hasattr(ft, 'set_variation_by_axes') and 'wght' in f.lower():
            try: ft.set_variation_by_axes([800])
            except OSError: pass
        im = Image.new('L', (self.W, self.H)); ImageDraw.Draw(im).text((x * S, (self.h - y) * S), s, fill=255, font=ft, anchor='mm' if center else 'lm'); self.paint(np.asarray(im) > 110, tint=tint, relief=relief, rough=rough)

    # ---- типовые элементы
    def glass(self, x0, y0, x1, y1, seed, curtain=0.55, tone=(0.016, 0.021, 0.025), rough=0.05, relief=-3.0, dark=False):
        """Стекло: тёмная комната, шторы и рулонные жалюзи нарисованы за стеклом, гладкость даёт отражение улицы."""
        sl = self.box(x0, y0, x1, y1); X, Y = self.X[sl], self.Y[sl]; r = np.random.default_rng(seed); h = (Y - y0) / max(1e-3, y1 - y0); u = (X - x0) / max(1e-3, x1 - x0)
        col = np.asarray(tone, np.float32) * (0.7 + 0.9 * h[..., None])
        # отблеск потолка комнаты
        col = col + np.array([0.020, 0.018, 0.015]) * np.clip((h - 0.72) / 0.28, 0, 1)[..., None]
        kind = r.random()
        if not dark and kind < curtain:
            c = np.array([[0.34, 0.31, 0.26], [0.26, 0.24, 0.22], [0.30, 0.22, 0.15], [0.20, 0.22, 0.23], [0.36, 0.35, 0.33]])[r.integers(0, 5)] * r.uniform(0.45, 0.8)
            if kind < curtain * 0.62:  # шторы по краям
                a = r.uniform(0.12, 0.34); b = r.uniform(0.10, 0.30); m = (u < a) | (u > 1 - b); f = 0.78 + 0.22 * np.sin(X * 2 * np.pi / 0.085 + 2 * np.sin(Y * 1.3))
                col = np.where(m[..., None], c * f[..., None], col)
            else:  # рулонная штора
                d = r.uniform(0.25, 0.85); m = h > 1 - d; col = np.where(m[..., None], c * (0.92 + 0.05 * np.sin(Y * 260))[..., None], col)
        self.col[sl] = col; self.rough[sl] = rough; self.metal[sl] = 0; self.n[sl] = 0; self.r[sl] = relief; self.wall[sl] = 0

    def window(self, x, y, w, h, seed, depth=-18, frame=(0.62, 0.62, 0.60), fw=0.06, sashes=2, transom=0.0, sill=None, sill_out=8, curtain=0.55, geo=True, tone=(0.016, 0.021, 0.025)):
        """Окно с настоящим откосом: x - центр, y - низ проёма."""
        x0, x1, y0, y1 = x - w / 2, x + w / 2, y, y + h; f = dict(tint=frame, rough=0.35)
        if geo: self.block(x0, y0, x1, y1, depth, **f)
        else: self.rect(x0, y0, x1, y1, **f)
        k = max(1, sashes); sw = (w - fw) / k
        for i in range(k):
            a, b = x0 + fw + i * sw, x0 + (i + 1) * sw
            if transom > 0: self.glass(a, y1 - transom + fw / 2, b, y1 - fw, seed * 31 + 0, curtain, tone); self.glass(a, y0 + fw, b, y1 - transom - fw / 2, seed * 31 + 0, curtain, tone)
            else: self.glass(a, y0 + fw, b, y1 - fw, seed * 31 + 0, curtain, tone)
        if sill is not None: self.block(x0 - 0.06, y0 - 0.06, x1 + 0.06, y0, sill_out, tint=sill, rough=0.6)

    # ---- итоговые карты
    def finish(self, grime=0.35, streak=0.25):
        H, W = self.H, self.W; hgt = self.g + self.r; cm = 100.0 / S
        occ = np.zeros((H, W), np.float32)
        for sg, k, wt in ((3, 5.0, 0.30), (9, 14.0, 0.34), (26, 34.0, 0.30), (70, 70.0, 0.22)):
            b = ndimage.gaussian_filter(hgt, sg * SS / 2, mode=('nearest', 'wrap')); occ += wt * np.clip((b - hgt) / k, 0, 1)
        ao = np.clip(1 - occ, 0.15, 1)
        # подтёки под выступами и общая пыль: только по стене
        shift = np.zeros((H, W), np.float32); edge = np.clip(np.roll(hgt, 2, 0) - hgt, 0, 8) / 8 * self.wall; st = edge * (noise(H, W, 220, self.seed + 3, 2) > 0.52)
        dec = 0.5 ** (1 / (0.55 * S)); shift = np.zeros(W, np.float32); out = np.empty((H, W), np.float32)
        for y in range(H): shift = np.maximum(shift * dec, st[y]); out[y] = shift
        big = noise(H, W, 5, self.seed + 1); fine = noise(H, W, 60, self.seed + 2, 3); d = np.clip(grime * (0.55 * (big - 0.35) + 0.35 * (fine - 0.4)) + streak * out + grime * 0.6 * np.exp(-self.Y / 0.5), 0, 0.85) * (0.35 + 0.65 * self.wall)
        col = self.col * (1 - d[..., None]) + self.col.mean() * 0.45 * np.array([1.0, 0.95, 0.88]) * d[..., None]; col *= (0.35 + 0.65 * ao)[..., None]; rough = np.clip(self.rough + 0.12 * d, 0.04, 1)
        soft = self.r + np.clip(self.g, -5, 5) * 0.6; gy, gx = np.gradient(soft, cm); nx = np.clip(-gx, -1.6, 1.6) + self.n[..., 0]; ny = np.clip(-gy, -1.6, 1.6) + self.n[..., 1]
        def down(a): return a.reshape(H // SS, SS, W // SS, SS, *a.shape[2:]).mean((1, 3))
        nx, ny = down(nx), down(ny); nz = 1 / np.sqrt(1 + nx ** 2 + ny ** 2)
        return dict(color=down(col), normal=np.stack([nx * nz, ny * nz, nz], -1), orm=np.stack([down(ao), down(rough), down(self.metal)], -1))
