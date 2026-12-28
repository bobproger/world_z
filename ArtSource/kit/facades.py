"""Двенадцать стилей фасадов: три района по четыре дома. facades.py <папка acg> [район] -> ArtSource/textures/facade_<район>_{c,n,m}.png"""
import os, sys
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import facade_canvas as fc
from facade_canvas import Canvas, BAY, GROUND, FLOOR, TOP, PX, lin

W = 12.8
def C(r, g, b): return tuple(lin(np.array([r, g, b]) / 255.0))
WHITE, BLACK = C(232, 230, 224), C(38, 38, 40); DARKF = C(52, 54, 57); STONE = C(150, 146, 138)
SHOPS = [['КОФЕЙНЯ', 'АПТЕКА', 'ПЕКАРНЯ', 'ЦВЕТЫ'], ['КНИГИ', 'ОПТИКА', 'ЧАЙНАЯ', 'АНТИКВАР'], ['БАНК', 'ФИТНЕС', 'КОВОРКИНГ', 'РЕСТОРАН'], ['ПРОДУКТЫ', 'ДЕТСКИЙ МИР', 'ВЕЛОСИПЕДЫ', 'ПИЦЦА']]


def shopfront(c, i, name, tint, sign=(1, 1, 1), y1=3.35, frame=DARKF, seed=0, door=True, x0=0.18, x1=BAY - 0.18, depth=-22, board=None):
    """Витрина на одну ось: цоколь, рамы, дверь, вывеска на коробе."""
    a, b = i * BAY + x0, i * BAY + x1; c.block(a, 0.12, b, y1, depth, tint=frame, rough=0.4); r = np.random.default_rng(seed + i)
    if door:
        d = a + (0.25 if i % 2 else (b - a) - 1.25); c.glass(d + 0.05, 0.18, d + 0.95, 2.35, seed + i * 7, 0, dark=True); c.rect(d + 0.80, 0.95, d + 0.84, 1.45, tint=(0.55, 0.55, 0.55), rough=0.25, metal=1.0, relief=3); parts = [(a + 0.06, d - 0.02), (d + 1.02, b - 0.06)]
        c.glass(d + 0.05, 2.42, d + 0.95, y1 - 0.08, seed + i, 0, dark=True)
    else: parts = [(a + 0.06, (a + b) / 2 - 0.03), ((a + b) / 2 + 0.03, b - 0.06)]
    for p, q in parts:
        if q - p < 0.35: continue
        c.glass(p, 0.45, q, y1 - 0.08, seed + i, 0, tone=(0.030, 0.029, 0.027), dark=True); sl = c.box(p, 0.45, q, y1 - 0.08); X, Y = c.X[sl], c.Y[sl]
        # витрина: полки, товар и светильники за стеклом
        g = np.zeros(X.shape + (3,), np.float32)
        for k in range(7):
            u, v, w, h = r.uniform(p, q), r.uniform(0.5, 1.5), r.uniform(0.08, 0.4), r.uniform(0.12, 0.7); m = (abs(X - u) < w / 2) & (Y > v) & (Y < v + h); g[m] = np.array([r.uniform(0.05, 0.25), r.uniform(0.04, 0.2), r.uniform(0.03, 0.16)]) * r.uniform(0.3, 0.9)
        for u in np.arange(p + 0.3, q, 0.75): g += (np.exp(-((X - u) ** 2 + (Y - y1 + 0.45) ** 2) / 0.012) * 0.9)[..., None] * np.array([1.0, 0.82, 0.55])
        c.col[sl] = c.col[sl] + g
    if name:
        t = board if board is not None else tint; c.block(a + 0.05, y1 + 0.10, b - 0.05, y1 + 0.72, 12, tint=t, rough=0.35); size = min(0.36, (b - a - 0.4) / max(1, len(name)) * 1.32); c.text((a + b) / 2, y1 + 0.41, size, name, sign, relief=3.0, font='Manrope-Bold.ttf')


def entrance(c, i, tint, depth=-35, frame=DARKF, canopy=True, seed=0):
    a = i * BAY; c.block(a + 0.55, 0.0, a + 2.65, 2.75, depth, tint=frame, rough=0.4); c.rect(a + 0.70, 0.05, a + 1.75, 2.25, tint=tint, rough=0.4, relief=2); c.rect(a + 1.66, 0.95, a + 1.70, 1.35, tint=(0.6, 0.6, 0.6), rough=0.2, metal=1.0, relief=5)
    c.glass(a + 0.95, 1.15, a + 1.5, 2.05, seed, 0, dark=True); c.glass(a + 1.86, 0.3, a + 2.55, 2.65, seed + 1, 0, dark=True); c.glass(a + 0.72, 2.34, a + 1.75, 2.66, seed + 2, 0, dark=True)
    if canopy: c.block(a + 0.35, 2.85, a + 2.85, 3.02, 95, tint=frame, rough=0.5)


def ac(c, x, y):
    c.block(x, y, x + 0.82, y + 0.56, 30, tint=C(215, 214, 208), rough=0.5); X, Y = c.X, c.Y; sl = c.box(x + 0.05, y + 0.05, x + 0.55, y + 0.51); d = np.hypot(X[sl] - x - 0.30, Y[sl] - y - 0.28); c.col[sl] = np.where((d < 0.21)[..., None], np.where((np.sin(d * 260) > 0)[..., None], 0.05, 0.4), c.col[sl])


def cornice(c, y, steps, tint, texture=None, **kw):
    """steps: (высота, вынос см) снизу вверх."""
    for h, d in steps: c.block(0, y, W, y + h, d, texture=texture, tint=tint, **kw); y += h
    return y


def parapet(c, tint, texture=None, h=1.2, rough=0.75, cap=C(120, 122, 124)):
    c.rect(0, TOP, W, TOP + h, texture=texture, tint=tint, rough=rough, wall=1.0); c.block(0, TOP + h - 0.14, W, TOP + h, 8, tint=cap, rough=0.45, metal=0.3)


# ------------------------------------------------------------------ новостройки
def new_white():
    c = Canvas(seed=1); c.rect(0, 0, W, 12, texture='Plaster002', scale=3.2, tint=C(226, 223, 215), rough=0.85, wall=1.0); c.rect(0, 0, W, GROUND, texture='Concrete034', scale=2.6, tint=C(104, 108, 112), rough=0.6, wall=1.0)
    for y in np.arange(0.9, GROUND, 0.9): c.line(0, y, W, y, 0.02, -1.5)
    for x in np.arange(0, W, 1.6): c.line(x, 0, x, GROUND, 0.02, -1.5)
    for i in range(4):
        if i == 1: entrance(c, i, C(196, 120, 52), seed=3)
        else: shopfront(c, i, SHOPS[0][i], C(40, 44, 48), seed=11, board=[C(120, 62, 34), None, C(38, 110, 78), C(168, 60, 96)][i])
    c.block(0, GROUND - 0.18, W, GROUND, 10, tint=C(120, 122, 124), rough=0.5)
    for f in range(2):
        y = GROUND + f * FLOOR; c.line(0, y + 0.02, W, y + 0.02, 0.02, -1.0, 0.7)
        for i in range(4):
            a = i * BAY
            if i % 2 == 0:  # лоджия-французский балкон со стеклянным ограждением
                c.window(a + 1.6, y + 0.12, 2.3, 2.65, seed=20 + f * 4 + i, depth=-30, frame=DARKF, sashes=3); c.block(a + 0.38, y + 0.10, a + 2.82, y + 1.18, 6, tint=C(120, 135, 140), rough=0.08); c.rect(a + 0.38, y + 1.13, a + 2.82, y + 1.18, tint=(0.5, 0.5, 0.5), rough=0.3, metal=1.0, relief=1.5); c.rect(a + 0.42, y + 0.16, a + 2.78, y + 1.12, tint=(0.055, 0.075, 0.08), rough=0.06)
            else:
                c.rect(a + 0.30, y + 0.10, a + 2.90, y + 2.95, texture='Concrete034', scale=2.4, tint=C(122, 126, 130) if f == 0 else C(96, 100, 105), rough=0.7, relief=1.0, wall=0.7); c.window(a + 1.15, y + 0.85, 1.25, 1.75, seed=30 + f * 4 + i, frame=DARKF, sill=C(130, 132, 134)); c.rect(a + 2.0, y + 0.85, a + 2.72, y + 2.60, tint=C(205, 128, 58) if (f + i) % 3 else C(150, 154, 158), rough=0.5, relief=2)
                if f == 1 and i == 1: ac(c, a + 1.95, y + 0.12)
    parapet(c, C(226, 223, 215), 'Plaster002'); return c


def new_brick():
    c = Canvas(seed=2); c.rect(0, 0, W, 12, texture='Bricks093', scale=2.2, tint=C(198, 172, 134), rough=0.85, wall=1.0); c.rect(0, 0, W, GROUND, texture='Bricks082A', scale=2.2, tint=C(112, 78, 66), rough=0.85, wall=1.0)
    for i in range(4):
        if i == 2: entrance(c, i, C(72, 84, 92), seed=5)
        else: shopfront(c, i, SHOPS[3][i], C(150, 40, 34), seed=40, board=[C(178, 48, 38), C(36, 92, 160), None, C(214, 150, 40)][i])
    c.block(0, GROUND - 0.22, W, GROUND, 9, tint=C(210, 206, 198), rough=0.7)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            a = i * BAY
            if i in (0, 3):  # остеклённая лоджия выступает на 90 см
                c.block(a + 0.15, y + 0.0, a + BAY - 0.15, y + 3.08, 90, tint=C(228, 226, 220), rough=0.6); c.rect(a + 0.21, y + 0.10, a + BAY - 0.21, y + 1.12, texture='CorrugatedSteel005', scale=1.6, tint=C(120, 74, 52), rough=0.5, relief=-1)
                for k in range(4): c.glass(a + 0.24 + k * 0.685, y + 1.22, a + 0.24 + k * 0.685 + 0.62, y + 2.92, 50 + f * 4 + i, 0.8, relief=-3)
            else:
                c.window(a + 1.6, y + 0.88, 1.75, 1.72, seed=60 + f * 4 + i, frame=C(238, 238, 234), sashes=2, sill=C(190, 190, 186)); c.rect(a + 0.62, y + 2.62, a + 2.58, y + 2.86, tint=C(214, 208, 196), rough=0.8, relief=2.5)
                if (f, i) == (0, 2): ac(c, a + 2.36, y + 0.2)
    parapet(c, C(198, 172, 134), 'Bricks093'); return c


def new_dark():
    c = Canvas(seed=3); c.rect(0, 0, W, 12, texture='Concrete034', scale=2.8, tint=C(86, 90, 96), rough=0.65, wall=1.0)
    for y in np.arange(0.0, 12, 1.6): c.line(0, y, W, y, 0.016, -1.2, 0.5)
    for x in np.arange(0, W, 0.8): c.line(x, GROUND, x, 12, 0.012, -1.2, 0.6)
    for i in range(4):
        if i == 0: entrance(c, i, C(224, 156, 40), seed=6)
        else: shopfront(c, i, ['', 'СПОРТ', 'МЕБЕЛЬ', 'ТЕХНИКА'][i], C(40, 42, 46), seed=70, board=[None, C(224, 156, 40), C(60, 64, 70), C(40, 116, 160)][i], frame=BLACK)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            a = i * BAY; o = (f + i) % 2; c.window(a + (1.35 if o else 1.85), y + 0.42, 1.9, 2.35, seed=80 + f * 4 + i, depth=-24, frame=BLACK, sashes=2, fw=0.055); x = a + (2.38 if o else 0.18); c.rect(x, y + 0.42, x + 0.64, y + 2.77, tint=[C(226, 158, 42), C(206, 206, 202), C(226, 158, 42), C(150, 60, 40)][(i + f * 2) % 4], rough=0.45, relief=2.0)
    parapet(c, C(86, 90, 96), 'Concrete034', cap=BLACK); return c


def new_terracotta():
    c = Canvas(seed=4); c.rect(0, 0, W, 12, texture='Plaster001', scale=3.0, tint=C(222, 204, 172), rough=0.85, wall=1.0); c.rect(0, 0, W, GROUND, texture='Granite003A', scale=1.8, tint=C(132, 118, 110), rough=0.45, wall=1.0)
    for y in (1.1, 2.2, 3.3): c.line(0, y, W, y, 0.018, -1.5)
    for i in range(4):
        if i == 3: entrance(c, i, C(110, 58, 40), seed=8)
        else: shopfront(c, i, ['ОВОЩИ', 'ШКОЛА ТАНЦЕВ', 'ХИМЧИСТКА', ''][i], C(60, 60, 62), seed=90, board=[C(64, 128, 52), C(140, 50, 90), C(46, 110, 150), None][i])
    for f in range(2):
        y = GROUND + f * FLOOR; c.rect(0, y - 0.12, W, y + 0.16, tint=C(170, 92, 62), rough=0.8, relief=2.0, wall=0.8)
        for i in range(4):
            a = i * BAY; bal = i in (1, 2)
            c.window(a + 1.6, y + (0.2 if bal else 0.86), 1.95 if bal else 1.5, 2.45 if bal else 1.75, seed=100 + f * 4 + i, frame=C(236, 234, 228), sashes=3 if bal else 2, sill=None if bal else C(200, 196, 188))
            if bal:
                c.block(a + 0.1, y - 0.14, a + BAY - 0.1, y + 0.02, 115, tint=C(206, 202, 194), rough=0.8); c.block(a + 0.1, y + 0.02, a + BAY - 0.1, y + 1.08, 115, texture='Plaster001', scale=3, tint=C(186, 108, 76), rough=0.8); c.rect(a + 0.1, y + 1.02, a + BAY - 0.1, y + 1.08, tint=C(210, 208, 202), rough=0.5, relief=2)
            else: c.rect(a + 0.55, y + 2.63, a + 2.65, y + 2.90, tint=C(170, 92, 62), rough=0.8, relief=2.5)
    parapet(c, C(222, 204, 172), 'Plaster001'); return c


# ------------------------------------------------------------------ исторический центр
def rustic(c, tint, texture='Plaster001', h=0.55, y1=GROUND - 0.35):
    c.rect(0, 0, W, y1, texture=texture, scale=2.6, tint=tint, rough=0.85, wall=1.0); c.rect(0, 0, W, 0.62, texture='Granite002A', scale=1.6, tint=C(120, 116, 112), rough=0.6, relief=5, wall=0.6)
    for k, y in enumerate(np.arange(0.62, y1, h)):
        c.line(0, y, W, y, 0.045, -4.0, 0.6)
        for x in np.arange((k % 2) * 0.8, W, 1.6): c.line(x, y, x, min(y + h, y1), 0.04, -4.0, 0.6)


def surround(c, x, y, w, h, tint, kind):
    """Наличник: рамка, сандрик или замковый камень."""
    c.rect(x - w / 2 - 0.2, y - 0.1, x + w / 2 + 0.2, y + h + 0.2, tint=tint, rough=0.75, relief=5); c.rect(x - w / 2 - 0.12, y - 0.1, x + w / 2 + 0.12, y + h + 0.12, tint=tint, rough=0.75, relief=3)
    if kind == 'pediment':
        c.block(x - w / 2 - 0.32, y + h + 0.24, x + w / 2 + 0.32, y + h + 0.36, 16, tint=tint, rough=0.75); c.paint(c.poly([(x - w / 2 - 0.32, y + h + 0.36), (x + w / 2 + 0.32, y + h + 0.36), (x, y + h + 0.68)]), tint=tint, rough=0.75, relief=9)
    elif kind == 'shelf': c.block(x - w / 2 - 0.3, y + h + 0.24, x + w / 2 + 0.3, y + h + 0.38, 15, tint=tint, rough=0.75)
    elif kind == 'key': c.rect(x - 0.14, y + h - 0.02, x + 0.14, y + h + 0.36, tint=tint, rough=0.75, relief=10)


def classic_cornice(c, tint, wall):
    c.rect(0, TOP, W, 12, texture='Plaster001', tint=wall, rough=0.85, wall=1.0); c.block(0, TOP + 0.02, W, TOP + 0.16, 8, tint=tint, rough=0.75)
    for x in np.arange(0.2, W, 0.4): c.rect(x - 0.09, TOP + 0.42, x + 0.09, TOP + 0.62, tint=tint, rough=0.75, relief=12)
    cornice(c, TOP + 0.62, [(0.14, 22), (0.14, 34), (0.12, 44), (0.18, 10)], tint, rough=0.75)


def arch_mask(c, x, y0, w, h): return ((abs(c.X - x) < w / 2) & (c.Y > y0) & (c.Y < y0 + h - w / 2)) | (np.hypot(c.X - x, c.Y - (y0 + h - w / 2)) < w / 2) & (c.Y > y0)


def old_ochre():
    wall, trim = C(214, 174, 104), C(236, 230, 214); c = Canvas(seed=5); c.rect(0, 0, W, 12, texture='Plaster001', scale=3.0, tint=wall, rough=0.88, wall=1.0); rustic(c, C(200, 160, 96))
    for i in range(4):
        if i == 1: entrance(c, i, C(92, 54, 34), canopy=False, frame=C(70, 44, 30), seed=2); c.block(1 * BAY + 0.3, 2.85, 1 * BAY + 2.9, 3.0, 25, tint=trim, rough=0.7)
        else: shopfront(c, i, SHOPS[1][i], C(66, 40, 30), sign=C(236, 214, 150), seed=120, x0=0.5, x1=BAY - 0.5, y1=3.0, frame=C(70, 44, 30), board=C(58, 36, 28))
    c.block(0, GROUND - 0.35, W, GROUND - 0.15, 14, tint=trim, rough=0.75); c.block(0, GROUND - 0.15, W, GROUND, 9, tint=trim, rough=0.75)
    for i in range(5):  # пилястры через два этажа
        x = i * BAY; c.block(max(0, x - 0.24), GROUND, min(W, x + 0.24), TOP, 9, tint=trim, rough=0.78, wall=0.8)
        for d in (-0.1, 0.0, 0.1): c.rect(max(0, x + d - 0.02), GROUND + 0.5, min(W, x + d + 0.02), TOP - 0.6, tint=trim, rough=0.78, relief=-2.2)
        c.block(max(0, x - 0.3), TOP - 0.45, min(W, x + 0.3), TOP, 14, tint=trim, rough=0.75); c.block(max(0, x - 0.3), GROUND, min(W, x + 0.3), GROUND + 0.35, 13, tint=trim, rough=0.75)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            x = i * BAY + 1.6; surround(c, x, y + 0.72, 1.16, 1.85 if f else 1.95, trim, 'key' if f else 'pediment'); c.window(x, y + 0.72, 1.16, 1.85 if f else 1.75, seed=130 + f * 4 + i, frame=C(226, 220, 206), transom=0.5, sill=trim, sill_out=12, depth=-22)
    classic_cornice(c, trim, wall); return c


def old_green():
    wall, trim = C(150, 178, 160), C(238, 236, 226); c = Canvas(seed=6); c.rect(0, 0, W, 12, texture='Plaster002', scale=3.0, tint=wall, rough=0.88, wall=1.0); rustic(c, C(206, 202, 190), 'Plaster002', 0.6)
    for i in range(4):
        x = i * BAY + 1.6; m = arch_mask(c, x, 0.12, 2.2, 3.35); c.paint(arch_mask(c, x, 0.0, 2.6, 3.6), tint=trim, rough=0.75, relief=6); c.geo.append((x - 1.1, 0.12, x + 1.1, 2.4, -25.0)); c.paint(m, tint=C(62, 74, 66), rough=0.4, depth=-25)
        sh = arch_mask(c, x, 0.5 if i != 2 else 0.2, 1.96, 2.83 if i != 2 else 3.13); c.paint(sh, tint=(0.02, 0.024, 0.026), rough=0.05, relief=-2)
        for u in (x - 0.33, x + 0.33): c.rect(u - 0.03, 0.2, u + 0.03, 3.1, tint=C(62, 74, 66), rough=0.4)
        c.rect(x - 1.0, 2.33, x + 1.0, 2.41, tint=C(62, 74, 66), rough=0.4)
        if i != 2: c.block(x - 1.15, 3.55, x + 1.15, 3.98, 8, tint=C(44, 62, 54), rough=0.4); c.text(x, 3.77, 0.26, ['ГАЛЕРЕЯ', 'КОНДИТЕР', '', 'АТЕЛЬЕ'][i], C(232, 214, 160), font='Manrope-Bold.ttf')
    c.block(0, GROUND - 0.3, W, GROUND, 13, tint=trim, rough=0.75)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            x = i * BAY + 1.6; bal = f == 0 and i in (1, 2); surround(c, x, y + (0.15 if bal else 0.7), 1.2, 2.45 if bal else 1.9, trim, 'shelf' if f == 0 else 'key'); c.window(x, y + (0.15 if bal else 0.7), 1.2, 2.45 if bal else 1.9, seed=140 + f * 4 + i, frame=C(232, 230, 222), transom=0.55, sill=None if bal else trim, sill_out=11, depth=-22)
        c.rect(0, y + FLOOR - 0.14, W, y + FLOOR - 0.02, tint=trim, rough=0.75, relief=5)
    a, b = BAY + 0.5, 3 * BAY - 0.5; y = GROUND  # общий балкон на две оси с кованой решёткой
    c.block(a, y + 0.0, b, y + 0.14, 95, tint=trim, rough=0.75); classic_cornice(c, trim, wall); c.balcony = (a, b, y + 0.14, 0.95, 95.0); return c


def old_brick():
    trim = C(222, 212, 192); c = Canvas(seed=7); c.rect(0, 0, W, 12, texture='Bricks059', scale=1.5, tint=C(142, 74, 56), rough=0.88, wall=1.0); c.rect(0, 0, W, 0.7, texture='Granite002A', scale=1.6, tint=C(126, 122, 116), rough=0.6, relief=6)
    for i in range(4):
        x = i * BAY + 1.6; c.paint(arch_mask(c, x, 0, 2.7, 3.75), texture='Plaster001', scale=2, tint=trim, rough=0.8, relief=4)
        if i == 3: entrance(c, i, C(60, 76, 66), canopy=False, frame=C(50, 60, 54), seed=4)
        else: shopfront(c, i, '', trim, seed=150, x0=0.45, x1=BAY - 0.45, y1=2.65, frame=C(42, 58, 50)); c.text(x, 3.0, 0.27, ['ПИВОВАРНЯ', 'ХЛЕБ', 'ВИНТАЖ'][i], C(70, 40, 32), relief=2, font='Manrope-Bold.ttf')
    c.block(0, GROUND - 0.32, W, GROUND, 14, texture='Plaster001', tint=trim, rough=0.8)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            x = i * BAY + 1.6; m = arch_mask(c, x, y + 0.62, 1.75, 2.42); c.paint(m, texture='Bricks059', scale=1.2, tint=C(176, 104, 78), rough=0.85, relief=4, wall=0.8); c.window(x, y + 0.72, 1.24, 1.72, seed=160 + f * 4 + i, frame=C(46, 60, 52), transom=0.0, sill=trim, sill_out=12, depth=-26)
            c.paint(arch_mask(c, x, y + 2.2, 1.24, 0.86) & (c.Y > y + 2.46), tint=trim, rough=0.8, relief=2)
        c.block(0, y + FLOOR - 0.16, W, y + FLOOR, 6, texture='Bricks059', scale=1.2, tint=C(176, 104, 78), rough=0.85)
        for x in np.arange(0.1, W, 0.2): c.rect(x - 0.05, y + FLOOR - 0.32, x + 0.05, y + FLOOR - 0.16, tint=C(120, 62, 48), rough=0.85, relief=4)
    for i in range(5): x = i * BAY; c.block(max(0, x - 0.22), GROUND, min(W, x + 0.22), TOP, 11, texture='Bricks059', scale=1.5, tint=C(128, 66, 50), rough=0.88, wall=1.0)
    classic_cornice(c, trim, C(142, 74, 56)); c.rect(0, TOP + 0.16, W, TOP + 0.42, texture='Bricks059', scale=1.5, tint=C(142, 74, 56), rough=0.88); return c


def old_stone():
    trim = C(206, 198, 184); wall = C(178, 168, 152); c = Canvas(seed=8); c.rect(0, 0, W, 12, texture='Concrete034', scale=2.8, tint=wall, rough=0.8, wall=1.0); rustic(c, C(158, 148, 134), 'Concrete034', 0.7)
    for k, y in enumerate(np.arange(GROUND + 0.4, TOP, 0.4)):
        c.line(0, y, W, y, 0.012, -0.8, 0.75)
        for x in np.arange((k % 2) * 0.4, W, 0.8): c.line(x, y - 0.4, x, y, 0.012, -0.8, 0.8)
    for i in range(4):
        if i == 0: entrance(c, i, C(80, 60, 44), canopy=True, frame=C(56, 46, 38), seed=9)
        else: shopfront(c, i, ['', 'ШЛЯПЫ', 'МУЗЫКА', 'РЕСТОРАН'][i], C(46, 38, 34), sign=C(228, 200, 140), seed=170, x0=0.45, x1=BAY - 0.45, y1=3.05, frame=C(46, 38, 34))
    c.block(0, GROUND - 0.3, W, GROUND, 12, tint=trim, rough=0.75)
    for f in range(2):
        y = GROUND + f * FLOOR; a = BAY; c.block(a + 0.1, y, a + 2 * BAY - 0.1, y + FLOOR, 85, texture='Concrete034', scale=2.8, tint=C(192, 182, 166), rough=0.8, wall=0.9)  # эркер на две оси
        for i in range(4):
            x = i * BAY + 1.6
            if i in (1, 2): c.block(x - 0.9, y + 0.75, x + 0.9, y + 2.65, 70, tint=C(58, 50, 44), rough=0.4); [c.glass(x - 0.84 + k * 0.58, y + 0.81, x - 0.84 + k * 0.58 + 0.52, y + 2.59, 180 + f * 4 + i, 0.6) for k in range(3)]; c.rect(x - 1.05, y + 0.2, x + 1.05, y + 0.62, tint=trim, rough=0.75, relief=3)
            else: surround(c, x, y + 0.72, 1.25, 1.85, trim, 'shelf'); c.window(x, y + 0.72, 1.25, 1.85, seed=190 + f * 4 + i, frame=C(58, 50, 44), transom=0.5, sill=trim, sill_out=11, depth=-24)
        c.rect(0, y + FLOOR - 0.12, W, y + FLOOR, tint=trim, rough=0.75, relief=4)
    classic_cornice(c, trim, wall); return c


# ------------------------------------------------------------------ деловой квартал
def biz_glass():
    c = Canvas(seed=9); metal = C(150, 156, 162); c.rect(0, 0, W, 12, tint=C(70, 76, 82), rough=0.35, metal=0.6); k = 1.6
    for i in range(8):
        a = i * k; c.block(a + 0.05, 0.15, a + k - 0.05, GROUND - 0.45, -10, tint=BLACK, rough=0.3); c.glass(a + 0.09, 0.2, a + k - 0.09, GROUND - 0.5, 200 + i, 0, tone=(0.045, 0.042, 0.036), dark=True)
    for u in np.arange(0.8, W, 1.6): sl = c.box(u - 0.5, 1.0, u + 0.5, 3.8); c.col[sl] += (np.exp(-((c.X[sl] - u) ** 2 + (c.Y[sl] - 3.3) ** 2) / 0.03) * 0.8)[..., None] * np.array([1.0, 0.86, 0.62])
    c.block(0, GROUND - 0.45, W, GROUND, 14, tint=C(60, 64, 70), rough=0.35, metal=0.5); c.text(W * 0.25, GROUND - 0.22, 0.26, 'БИЗНЕС-ЦЕНТР «ГОРИЗОНТ»', (0.9, 0.9, 0.9), font='Manrope-Bold.ttf')
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(8):
            a = i * k; tone = np.array([0.020, 0.034, 0.044]) * np.random.default_rng(f * 9 + i).uniform(0.8, 1.35); c.glass(a + 0.045, y + 0.95, a + k - 0.045, y + FLOOR - 0.03, 210 + f * 8 + i, 0.30, tone=tone, relief=-2); c.rect(a + 0.045, y + 0.03, a + k - 0.045, y + 0.90, tint=(0.035, 0.055, 0.068), rough=0.09, relief=-2)
    for i in range(8): x = i * k; c.block(max(0, x - 0.04), GROUND, x + 0.04, 12, 16, tint=metal, rough=0.35, metal=0.7)
    for f in range(3): c.rect(0, GROUND + f * FLOOR - 0.03, W, GROUND + f * FLOOR + 0.03, tint=metal, rough=0.35, metal=0.7, relief=2)
    c.rect(0, TOP + 0.03, W, 12, tint=(0.035, 0.055, 0.068), rough=0.09); c.block(0, 11.85, W, 12, 14, tint=metal, rough=0.4, metal=0.6)
    for i in range(8): x = i * k; c.rect(max(0, x - 0.04), TOP, x + 0.04, 12, tint=metal, rough=0.35, metal=0.7, relief=3)
    return c


def biz_stone():
    c = Canvas(seed=10); st = C(196, 188, 176); c.rect(0, 0, W, 12, texture='Granite002B', scale=2.2, tint=st, rough=0.5, wall=0.8, contrast=0.5)
    for y in np.arange(0, 12, 0.8): c.line(0, y, W, y, 0.012, -1.0, 0.6)
    for x in np.arange(0, W, 0.8): c.line(x, 0, x, 12, 0.012, -1.0, 0.6)
    for i in range(4): c.block(i * BAY + 0.4, 0.1, i * BAY + 2.8, 3.7, -45, tint=BLACK, rough=0.35); c.glass(i * BAY + 0.46, 0.16, i * BAY + 1.57, 3.64, 230 + i, 0, tone=(0.04, 0.038, 0.033), dark=True); c.glass(i * BAY + 1.63, 0.16, i * BAY + 2.74, 3.64, 240 + i, 0, tone=(0.04, 0.038, 0.033), dark=True)
    c.block(BAY + 0.1, 3.72, 3 * BAY - 0.1, 3.95, 130, tint=C(70, 62, 52), rough=0.35, metal=0.6)
    for f in range(2):
        y = GROUND + f * FLOOR
        for i in range(4):
            for k in range(2): x = i * BAY + 0.8 + k * 1.6; c.window(x, y + 0.45, 1.12, 2.4, seed=250 + f * 8 + i * 2, depth=-38, frame=C(74, 64, 52), sashes=1, transom=0.0, curtain=0.35, tone=(0.024, 0.026, 0.026)); c.rect(x - 0.56, y + 0.45, x + 0.56, y + 0.95, tint=C(74, 64, 52), rough=0.4, metal=0.5, relief=-1)
    parapet(c, st, 'Granite002B', cap=C(74, 64, 52)); return c


def biz_bands():
    c = Canvas(seed=11); w = C(224, 226, 226); c.rect(0, 0, W, 12, tint=w, rough=0.4, metal=0.0, wall=0.7)
    for i in range(4): shopfront(c, i, ['', 'ЛЕКТОРИЙ', '', 'СТОЛОВАЯ'][i], C(40, 60, 84), seed=260, x0=0.08, x1=BAY - 0.08, y1=3.4, frame=C(58, 62, 68), depth=-60, door=i % 2 == 0)
    c.block(0, GROUND - 0.2, W, GROUND, 6, tint=C(170, 174, 178), rough=0.4, metal=0.4)
    for f in range(2):
        y = GROUND + f * FLOOR; c.block(0, y + 1.0, W, y + 2.75, -20, tint=C(52, 56, 62), rough=0.35)
        for i in range(8): c.glass(i * 1.6 + 0.04, y + 1.05, i * 1.6 + 1.56, y + 2.70, 270 + f * 8 + i // 2, 0.5, tone=(0.020, 0.030, 0.036))
        for x in np.arange(0, W, 1.6): c.line(x, y + 2.75, x, y + 3.2, 0.014, -1.0, 0.6); c.line(x, y, x, y + 1.0, 0.014, -1.0, 0.6)
        c.block(0, y + 2.75, W, y + 2.83, 26, tint=C(190, 194, 198), rough=0.35, metal=0.3)
    parapet(c, w, None, rough=0.4); return c


def biz_bronze():
    c = Canvas(seed=12); br = C(134, 96, 60); c.rect(0, 0, W, 12, tint=C(44, 40, 38), rough=0.4, metal=0.3)
    for i in range(8): c.glass(i * 1.6 + 0.06, 0.15, i * 1.6 + 1.54, GROUND - 0.3, 290 + i, 0, tone=(0.042, 0.036, 0.028), dark=True)
    for u in np.arange(1.6, W, 3.2): sl = c.box(u - 0.8, 1.4, u + 0.8, 4.1); c.col[sl] += (np.exp(-((c.X[sl] - u) ** 2 * 3 + (c.Y[sl] - 3.6) ** 2 * 12)) * 0.45)[..., None] * np.array([1.0, 0.8, 0.5])
    c.block(0, GROUND - 0.3, W, GROUND, 20, tint=br, rough=0.35, metal=0.8)
    for f in range(2):
        y = GROUND + f * FLOOR; c.rect(0, y, W, y + 0.55, tint=C(58, 50, 44), rough=0.3, metal=0.4)
        for i in range(8): c.glass(i * 1.6 + 0.05, y + 0.6, i * 1.6 + 1.55, y + 3.15, 300 + f * 8 + i, 0.25, tone=(0.030, 0.026, 0.021))
    for i in range(16): x = i * 0.8; c.block(max(0, x - 0.035), GROUND, x + 0.035, 12, 24 if i % 2 == 0 else 14, tint=br, rough=0.35, metal=0.8)
    c.rect(0, TOP, W, 12, tint=C(58, 50, 44), rough=0.3, metal=0.4)
    for i in range(16): x = i * 0.8; c.rect(max(0, x - 0.035), TOP, x + 0.035, 12, tint=br, rough=0.35, metal=0.8, relief=4)
    c.block(0, 11.8, W, 12, 22, tint=br, rough=0.35, metal=0.8); return c


DISTRICTS = [('new', [new_white, new_brick, new_dark, new_terracotta]), ('old', [old_ochre, old_green, old_brick, old_stone]), ('biz', [biz_glass, biz_stone, biz_bands, biz_bronze])]
# нижняя полоса атласа: 16 заплат по 1,6 м для крыш, балконов, техники
PATCHES = ['roof', 'metal_roof', 'slab', 'rail', 'unit', 'unit_side', 'dark', 'trim', 'wall0', 'wall1', 'wall2', 'wall3', 'pipe', 'gravel', 'glass', 'fence']


def patches(d):
    c = Canvas(25.6, 1.6, seed=77 + d)
    P = dict(roof=dict(texture='Asphalt025B', scale=3.2, tint=C(92, 92, 92), rough=0.9), metal_roof=dict(texture='CorrugatedSteel005', scale=1.6, tint=[C(120, 122, 124), C(104, 62, 48), C(110, 114, 118)][d], rough=0.5, metal=0.2), slab=dict(texture='Concrete034', scale=2.0, tint=C(176, 174, 168), rough=0.8), rail=dict(tint=C(44, 46, 48), rough=0.45, metal=0.4),
             unit=dict(tint=C(196, 198, 196), rough=0.5, metal=0.2), unit_side=dict(tint=C(150, 154, 154), rough=0.5, metal=0.3), dark=dict(tint=(0.012, 0.012, 0.012), rough=0.8), trim=dict(texture='Plaster001', scale=2.0, tint=[C(214, 210, 202), C(236, 232, 220), C(160, 164, 168)][d], rough=0.7),
             pipe=dict(tint=C(130, 134, 136), rough=0.4, metal=0.6), gravel=dict(texture='Asphalt031', scale=1.6, tint=C(140, 136, 128), rough=0.95), glass=dict(tint=(0.03, 0.045, 0.05), rough=0.06), fence=dict(texture='Concrete034', scale=1.6, tint=C(140, 142, 140), rough=0.8))
    wall = [[('Plaster002', C(226, 223, 215)), ('Bricks093', C(198, 172, 134)), ('Concrete034', C(86, 90, 96)), ('Plaster001', C(222, 204, 172))], [('Plaster001', C(214, 174, 104)), ('Plaster002', C(150, 178, 160)), ('Bricks059', C(142, 74, 56)), ('Concrete034', C(178, 168, 152))],
            [('Concrete034', C(90, 98, 106)), ('Granite002B', C(196, 188, 176)), ('Plaster002', C(214, 216, 216)), ('Concrete034', C(64, 56, 50))]][d]
    for i, n in enumerate(PATCHES):
        kw = dict(texture=wall[int(n[-1])][0], scale=2.4, tint=wall[int(n[-1])][1], rough=0.8) if n.startswith('wall') else P[n]; c.rect(i * 1.6, 0, (i + 1) * 1.6, 1.6, **kw)
    i = PATCHES.index('metal_roof') * 1.6
    for x in np.arange(i, i + 1.6, 0.4): c.rect(x, 0, x + 0.03, 1.6, tint=[C(140, 142, 144), C(122, 74, 58), C(130, 134, 138)][d], rough=0.5, relief=3)
    i = PATCHES.index('unit') * 1.6; X, Y = c.X, c.Y; r = np.hypot(X - i - 0.8, Y - 0.8); c.paint((r < 0.62), tint=(0.03, 0.03, 0.03), rough=0.6, relief=-3); c.paint((r < 0.62) & (np.sin(r * 70) > 0.2), tint=C(180, 182, 180), rough=0.4, metal=0.5); i = PATCHES.index('unit_side') * 1.6
    for y in np.arange(0.2, 1.4, 0.1): c.rect(i + 0.15, y, i + 1.45, y + 0.05, tint=(0.04, 0.04, 0.04), rough=0.6, relief=-2)
    return c.finish(grime=0.25, streak=0.0)


def atlas(d, only=None):
    name, styles = DISTRICTS[d]; A = {k: np.zeros((2048, 2048, 3), np.float32) for k in ('color', 'normal', 'orm')}; meta = []
    for i, fn in enumerate(styles):
        c = fn(); m = c.finish(); y, x = i // 2 * 960, i % 2 * 1024
        for k in A: A[k][y:y + 960, x:x + 1024] = m[k]
        meta.append(dict(geo=c.geo, balcony=getattr(c, 'balcony', None)))
    p = patches(d)
    for k in A: A[k][1920:2048] = p[k]
    return name, A, meta


def save(d, out):
    import json
    name, A, meta = atlas(d); f = lambda k: os.path.join(out, 'textures', f'facade_{name}_{k}.png')
    Image.fromarray(np.uint8(fc.srgb(A['color']) * 255 + 0.5)).save(f('c')); Image.fromarray(np.uint8(np.clip(A['normal'] * 0.5 + 0.5, 0, 1) * 255 + 0.5)).save(f('n')); Image.fromarray(np.uint8(np.clip(A['orm'], 0, 1) * 255 + 0.5)).save(f('m'))
    json.dump(meta, open(os.path.join(out, 'build', f'facade_{name}.json'), 'w')); return sorted(fc.USED)


def run(a): fc.ACG[0] = a[0]; return save(a[1], a[2])


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'); ds = [int(q) for q in sys.argv[2:]] or [0, 1, 2]
    with ProcessPoolExecutor(3) as ex: used = sorted({u for r in ex.map(run, [(sys.argv[1], d, out) for d in ds]) for u in r})
    print('наборы ambientCG:', ' '.join(used))
