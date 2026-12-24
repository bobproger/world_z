#!/usr/bin/env python3
"""Новые земли к востоку от Вейрхольма: рельеф, реки, дороги, лес и места.

Старый остров не меняется: его файлы в Assets/Veyrholm остаются исходником. Всё, что изменилось или добавилось, пишется
в Assets/Kingdom/Map, и игра берёт файл оттуда, если он там есть. Повторный запуск даёт те же самые файлы.

  python3 build_east.py <папка проекта> [--preview карта.png]
Нужны numpy, scipy, pydelatin (для картинки ещё pillow).
"""
import csv, heapq, io, os, struct, sys
import numpy as np
from scipy import ndimage as nd
from scipy.interpolate import splev, splprep
from pydelatin import Delatin

PROJECT = os.path.abspath(sys.argv[1])
OLD = PROJECT + "/Assets/Veyrholm/MapData/"
OUT = PROJECT + "/Assets/Kingdom/Map/"
PREVIEW = sys.argv[sys.argv.index("--preview") + 1] if "--preview" in sys.argv else None

STEP, X0, Z0 = 2.0, -1280.0, -960.0
OW, W, H = 1281, 2561, 961
CHUNK, CE, CN = 256.0, 20, 8
SEA = -23.0
WX = 1110  # первый столбец рабочего окна: 940 м на восток, до него всё старое
rng = np.random.default_rng(20261224)

# ---------------------------------------------------------------- где что стоит

NORTH = (2330.0, 270.0)      # Стальгард: горы
GOLD = (2960.0, -430.0)      # Златополье: равнина
SITES = [  # ид, имя, x, z, выравнивание, рассказ
    ("KD-N-MN", "Заброшенная шахта", 2790, 455, 24, "Рудокопы ушли, бросив вагонетки и кирки. Руда ещё есть, но в темноте кто-то ходит."),
    ("KD-N-ST", "Круг древних", 1730, 330, 22, "Святилище старше обоих королевств. Среди камней лежат свежие подношения."),
    ("KD-N-FM", "Сожжённый хутор", 3380, -640, 26, "Хутор сгорел за одну ночь. Амбар уцелел, и в нём осталось зерно."),
    ("KD-N-LK", "Озёрная часовня", 2640, 40, 20, "Монахи держали здесь переправу. Теперь колокол звонит сам."),
    ("KD-N-CP", "Мысовая застава", 3560, 230, 24, "С этой башни первыми увидели корабли с мертвецами."),
    ("KD-N-BG", "Болотный погост", 1790, -590, 24, "Могилы ушли в топь, кресты стоят криво. Земля здесь шевелится."),
    ("KD-N-CR", "Разбитый караван", 2090, 95, 20, "Купцы не доехали до Стальгарда. Часть товара уцелела под телегами."),
]
CAMPS = [("VH-CAMP-N1", "Перешеек", 1500, -95), ("VH-CAMP-N2", "Зелёная долина", 3120, 95), ("VH-CAMP-N3", "Речной луг", 2130, -430)]
COAST = [(1425, -230), (1405, -40), (1420, 200), (1500, 470), (1640, 690), (1960, 800), (2380, 822), (2780, 800), (3120, 822), (3430, 690), (3680, 470),
         (3745, 200), (3640, -60), (3610, -330), (3680, -560), (3500, -790), (3160, -825), (2820, -770), (2520, -700), (2260, -815), (1930, -790), (1640, -700), (1440, -480)]
RIDGE = [(1900, 610), (2200, 640), (2470, 560), (2740, 640), (3010, 560), (3270, 430)]
# Реки: точки русла от истока к морю и полуширина воды.
RIVERS = [
    ("east_1", [(2560, 470), (2610, 330), (2545, 170), (2530, 20), (2470, -130), (2500, -300), (2420, -470), (2390, -640), (2400, -800), (2400, -880)], 3.2, 8.5, [(2530, 20, 44, 95)]),
    ("east_2", [(3180, 360), (3270, 210), (3230, 20), (3300, -150), (3260, -330), (3350, -480), (3300, -660), (3330, -820), (3330, -890)], 3.0, 7.0, []),
    ("east_3", [(1800, 455), (1840, 300), (1800, 130), (1840, -60), (1790, -230), (1850, -400), (1850, -500), (1830, -680), (1850, -840), (1850, -890)], 2.6, 6.0, [(1850, -470, 38, 85)]),
]
ROADS = [  # имя, точки; брод там, где дорога пересекает реку
    ("old", [(-150, 20), (120, 120), (560, 60), (900, -10), (1010, 5)]),
    ("isthmus", [(1010, 5), (1200, -12), (1420, -30), (1660, -20), (1818, 20), (2060, 10)]),
    ("north", [(2060, 10), (2200, 90), (2330, 209)]),
    ("gold", [(2060, 10), (2300, -140), (2484, -215), (2680, -330), (2899, -430)]),
    ("cape", [(3021, -430), (3170, -380), (3270, -290), (3420, -150), (3480, 60), (3550, 215)]),
    ("mine", [(2330, 190), (2425, 250), (2572, 250), (2700, 360), (2780, 440)]),
]
GATE = 61.0  # от середины города до ворот
NORTH_GATE, GOLD_GATE, GOLD_EAST = (NORTH[0], NORTH[1] - GATE), (GOLD[0] - GATE, GOLD[1]), (GOLD[0] + GATE, GOLD[1])
STREETS = [  # улицы внутри стен: имя, точки, полуширина
    ("north_main", [(0, -61), (0, -34), (0, -8)], 2.6, NORTH), ("north_left", [(0, -20), (-16, -22), (-34, -20), (-44, 0), (-36, 20)], 1.6, NORTH),
    ("north_right", [(0, -20), (16, -22), (34, -20), (44, 0), (36, 20)], 1.6, NORTH), ("north_keep", [(0, -8), (0, 6), (0, 21)], 2.4, NORTH),
    ("gold_main", [(-61, 0), (-34, 0), (-8, 0)], 2.6, GOLD), ("gold_left", [(-20, 0), (-22, 16), (-20, 34), (0, 44), (20, 38)], 1.6, GOLD),
    ("gold_right", [(-20, 0), (-22, -16), (-20, -34), (0, -44), (24, -36), (42, -14), (61, 0)], 1.9, GOLD), ("gold_keep", [(-8, 0), (6, 0), (21, 0)], 2.4, GOLD),
]
SQUARES = [("north", NORTH[0], NORTH[1] - 4, 15.0), ("gold", GOLD[0] - 4, GOLD[1], 15.0)]


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def noise(scale, seed, shape=None, ox=0.0):
    """Гладкий шум примерно от −1 до 1 с размером пятна scale метров."""
    h, w = shape or XX.shape
    r = np.random.default_rng(seed)
    gh, gw = int(h * STEP / scale) + 6, int(w * STEP / scale) + 6
    g = r.uniform(-1, 1, (gh, gw))
    zz = np.arange(h) * STEP / scale + 2
    xx = np.arange(w) * STEP / scale + 2
    g = nd.spline_filter(g)
    return np.clip(nd.map_coordinates(g, np.meshgrid(zz, xx, indexing="ij"), order=3, prefilter=False) * 1.35, -1.2, 1.2)


def spline(points, closed=False, step=2.0):
    p = np.array(points + ([points[0]] if closed else []), float)
    tck, _ = splprep(p.T, s=0, per=closed, k=3 if len(p) > 3 else 2)
    u = np.linspace(0, 1, 4000)
    q = np.array(splev(u, tck)).T
    d = np.r_[0, np.cumsum(np.hypot(*np.diff(q, axis=0).T))]
    n = max(2, int(d[-1] / step))
    t = np.linspace(0, d[-1], n)
    return np.c_[np.interp(t, d, q[:, 0]), np.interp(t, d, q[:, 1])]


def cell(x, z):
    return np.clip(np.round((np.asarray(z) - Z0) / STEP).astype(int), 0, H - 1), np.clip(np.round((np.asarray(x) - X0) / STEP).astype(int) - WX, 0, W - WX - 1)


def nearest(path):
    """Для каждой клетки: расстояние до пути и номер ближайшей его точки."""
    m = np.ones(XX.shape, bool)
    idx = np.zeros(XX.shape, int)
    r, c = cell(path[:, 0], path[:, 1])
    m[r, c] = False
    idx[r, c] = np.arange(len(path))
    _, (ir, ic) = nd.distance_transform_edt(m, return_indices=True)
    k = idx[ir, ic]
    return np.hypot(XX - path[k, 0], ZZ - path[k, 1]), k


def polygon(points):
    """Маска внутренности многоугольника на рабочей сетке."""
    inside = np.zeros(XX.shape, bool)
    p = np.array(points)
    for (x1, z1), (x2, z2) in zip(p, np.roll(p, -1, 0)):
        if z1 == z2:
            continue
        cross = ((z1 > ZZ) != (z2 > ZZ)) & (XX < (x2 - x1) * (ZZ - z1) / (z2 - z1) + x1)
        inside ^= cross
    return inside


ZZ, XX = np.meshgrid(Z0 + STEP * np.arange(H), X0 + STEP * np.arange(WX, W), indexing="ij")
old = np.fromfile(OLD + "Height_2m_Centimetres_I16_LE.bytes", "<i2").reshape(H, OW).astype(float) / 100
oldflags = np.fromfile(OLD + "Navigation_2m_Flags_U8.bytes", "u1").reshape(H, OW)
nold = OW - WX  # столько столбцов окна принадлежат старому острову


# ---------------------------------------------------------------- рельеф

def terrain():
    warp = [nd.map_coordinates(polygon(spline(COAST, True, 12)).astype(float),
            [(ZZ + noise(190, 5) * 50 + noise(66, 6) * 15 - Z0) / STEP, (XX + noise(190, 7) * 50 + noise(66, 8) * 15 - X0) / STEP - WX], order=1) > 0.5][0]
    s = (nd.distance_transform_edt(warp) - nd.distance_transform_edt(~warp)) * STEP
    to_ridge, _ = nearest(spline(RIDGE))
    massif = np.exp(-(to_ridge / 165.0) ** 2) * smooth(-20, 150, s)
    foot = np.exp(-(to_ridge / 330.0) ** 2)
    plain = np.exp(-(((XX - 3000) / 470) ** 2 + ((ZZ + 420) / 330) ** 2))
    wild = np.exp(-(((XX - 3500) / 260) ** 2 + ((ZZ - 230) / 300) ** 2))

    # Гребни гор: сетка шума изогнута вторым шумом, иначе хребты выходят одинаковыми завитками.
    ridged = np.zeros(XX.shape)
    amp, total = 1.0, 0.0
    bend = [(ZZ - Z0) / STEP + noise(120, 27) * 26 + noise(44, 28) * 7, (XX - X0) / STEP - WX + noise(120, 29) * 26 + noise(44, 30) * 7]
    for i, scale in enumerate((420, 200, 96, 46, 24)):
        n = 1 - np.abs(nd.map_coordinates(noise(scale, 20 + i), bend, order=1, mode="nearest"))
        ridged += amp * n * n
        total += amp
        amp *= 0.47
    ridged /= total

    knolls = smooth(0.25, 1.0, noise(240, 16)) * (1 - plain)
    hills = knolls * (10 + 14 * ridged) + noise(430, 11) * 7.5 + noise(190, 12) * 3.6 + noise(85, 13) * 1.3 + noise(34, 14) * 0.35
    land = 7.5 + 10 * smooth(60, 330, s) + hills * smooth(20, 190, s) * (1 - 0.72 * plain) - 5 * plain
    land += foot * 22 * smooth(30, 260, s) + massif * (10 + 122 * ridged ** 1.7) + wild * smooth(20, 120, s) * (12 + 16 * ridged)
    # Берег: песчаный пологий или обрыв в горах и на мысу.
    steep = np.clip(massif * 1.6 + wild * 0.9 + smooth(0.45, 0.8, noise(260, 31)) * 0.8, 0, 1)
    beach = 0.062 * s + noise(48, 32) * 0.25
    width = 95 - 68 * steep
    land = beach + (np.maximum(land, 3.5) - beach) * smooth(6, 1, 0) if False else np.where(s > 0, beach + (np.maximum(land, 3.5) - beach) * smooth(0, 1, (s - 9 * (1 - steep)) / width), 0)
    deep = np.maximum(SEA, -0.10 * np.maximum(-s, 0) - 0.00042 * np.maximum(-s, 0) ** 2 + noise(90, 33) * 0.4 * smooth(4, 60, -s))
    h = np.where(s > 0, np.maximum(land, 0.02), deep)

    # Перешеек к старому острову: невысокая гряда, по которой идёт дорога.
    path = spline([(975, 2), (1100, 4), (1230, -14), (1360, -34), (1490, -30)])
    d, k = nearest(path)
    half = 58 + 14 * noise(120, 41)
    neck = 6.2 + noise(110, 42) * 1.6 + noise(40, 43) * 0.3
    side = half - d
    ridge = np.where(side > 0, 0.05 * side + (neck - 0.05 * side) * smooth(0, 46, side), np.maximum(SEA, 0.10 * side))
    # У старого берега перешеек плавно уходит под землю острова.
    ridge = np.where(XX < 1055, ridge - (1055 - XX) * 0.11 * smooth(0, 60, 1055 - XX), ridge)

    base = np.empty(XX.shape)
    base[:, :nold] = old[:, WX:]
    border = np.repeat(old[:, -1:], W - WX - nold, 1)
    t = smooth(0, 60, XX[:, nold:] - 1280)
    base[:, nold:] = border + (h[:, nold:] - border) * t
    rise = np.maximum(ridge - base, 0)
    # Мягкий стык, но там, где перешейка нет, старая высота не меняется ни на сантиметр.
    e = np.clip(ridge - base + 1.2, 0, 2.4) / 2.4
    out = np.where(ridge - base >= 1.2, ridge, np.where(ridge - base <= -1.2, base, base + 2.4 * e * e * 0.5 + 0 * rise))
    return out, s, massif, plain, wild


def level(h, x, z, r1, r2, height=None):
    d = np.hypot(XX - x, ZZ - z)
    if height is None:
        height = float(np.median(h[d < r1]))
    t = 1 - smooth(r1, r2, d)
    return h + (height - h) * t, height


def route(h, points, rivers):
    """Дорога между точками: по пологим местам, не по воде и не сквозь толстые деревья старого острова."""
    q = 4  # клетка 8 м
    hh = h[::q, ::q]
    gz, gx = np.gradient(hh, STEP * q)
    slope = np.hypot(gx, gz)
    cost = 1 + (slope / 0.10) ** 2 * 1.4 + np.where(hh < 1.4, 60, 0) + noise(140, 51)[::q, ::q] * 0.25
    if rivers is not None:
        cost += rivers[::q, ::q] * 26
    out = []
    for a, b in zip(points[:-1], points[1:]):
        (ar, ac), (br, bc) = cell(*a), cell(*b)
        start, goal = (int(round(ar / q)), int(round(ac / q))), (int(round(br / q)), int(round(bc / q)))
        best, came, heap = {start: 0.0}, {}, [(0.0, start)]
        while heap:
            f, u = heapq.heappop(heap)
            if u == goal:
                break
            for dr in (-1, 0, 1):
                for dc in (-1, 0, 1):
                    v = (u[0] + dr, u[1] + dc)
                    if (dr or dc) and 0 <= v[0] < cost.shape[0] and 0 <= v[1] < cost.shape[1]:
                        g = best[u] + (cost[u] + cost[v]) * 0.5 * (dr * dr + dc * dc) ** 0.5
                        if g < best.get(v, 1e18):
                            best[v], came[v] = g, u
                            heapq.heappush(heap, (g + np.hypot(goal[0] - v[0], goal[1] - v[1]) * 0.9, v))
        cells = [goal]
        while cells[-1] != start:
            cells.append(came[cells[-1]])
        leg = np.array([(X0 + (WX + c * q) * STEP, Z0 + r * q * STEP) for r, c in cells[::-1]], float)
        leg[0], leg[-1] = a, b
        out.append(leg if not out else leg[1:])
    p = np.vstack(out)
    d = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
    t = np.linspace(0, d[-1], int(d[-1] / 2.0) + 1)
    p = np.c_[np.interp(t, d, p[:, 0]), np.interp(t, d, p[:, 1])]
    pad = 14
    ext = np.vstack([np.repeat(p[:1], pad * 3, 0), p, np.repeat(p[-1:], pad * 3, 0)])
    soft = nd.gaussian_filter1d(ext, 9, axis=0)[pad * 3:-pad * 3]
    # Концы остаются точно на месте: иначе дороги не сошлись бы на развилке.
    i = np.arange(len(p))[:, None]
    return soft + (p[0] - soft[0]) * np.exp(-i / 10.0) + (p[-1] - soft[-1]) * np.exp(-i[::-1] / 10.0)


def carve(h, path, width, surface, depth):
    """Русло: дно под водой, берег чуть выше воды и плавный склон долины."""
    d, k = nearest(path)
    hw, dp = width[k], depth[k]
    # У крутого истока соседние клетки смотрят на разные точки русла: сглаженная вода не даёт лучей на склоне.
    sf = nd.gaussian_filter(surface[k], 1.2)
    far = nd.gaussian_filter(surface[k], 9)
    sf = sf + (far - sf) * smooth(6, 30, d - hw)
    bed = sf - dp * np.clip(1 - (d / np.maximum(hw, 0.1)) ** 2, 0, 1)
    out = d - hw
    bank = sf + 0.10 + np.minimum(out, 4) * 0.16 + np.maximum(out - 4, 0) * 0.09 + np.maximum(out - 14, 0) ** 2 * 0.006
    r = np.where(d < hw, np.minimum(h, bed), np.minimum(h, bank))
    # Вода не должна висеть над берегом: узкий вал держит её в русле. У моря вал не нужен.
    r = np.where((d >= hw) & (out < 9) & (sf > 0.15), np.maximum(r, sf + 0.10 + np.minimum(out, 3) * 0.10), r)
    return r, d, k


def smoothmin_profile(h, path):
    r, c = cell(path[:, 0], path[:, 1])
    ground = nd.minimum_filter1d(nd.gaussian_filter1d(nd.uniform_filter(h, 5)[r, c], 12), 15)
    return np.minimum.accumulate(ground)


def build():
    h, s, massif, plain, wild = terrain()
    h[:, nold:] = nd.gaussian_filter(h, 1.1)[:, nold:]
    towns = {}
    for name, (x, z), r1, r2, height in (("north", NORTH, 84, 250, 31.0), ("gold", GOLD, 88, 230, None)):
        h, towns[name] = level(h, x, z, r1, r2, height)
    for _, _, x, z, r, _ in SITES:
        h, _ = level(h, x, z, r * 0.62, r * 1.9)
    for _, _, x, z in CAMPS:
        h, _ = level(h, x, z, 22, 70)

    # Реки: сначала русло, потом дороги переходят его вброд.
    rivers = []
    near_river = np.zeros(XX.shape)
    for name, points, w0, w1, lakes in RIVERS:
        path = spline(points)
        # Излучины: русло петляет поперёк общего направления.
        n = np.arange(len(path))
        r = np.random.default_rng(ord(name[-1]))
        side = np.sin(n / 24 + r.uniform(0, 6)) * 13 + np.sin(n / 11.3 + r.uniform(0, 6)) * 4
        for lx, lz, lw, length in lakes:
            side = side * smooth(length * 0.7, length * 1.6, np.hypot(path[:, 0] - lx, path[:, 1] - lz))
        path = path + across(path)[0] * (side * smooth(0, 30, n))[:, None]
        t = np.linspace(0, 1, len(path))
        wobble = nd.gaussian_filter1d(np.random.default_rng(len(name) * 7 + ord(name[-1])).normal(size=len(path)), 16) * 4
        width = (w0 + (w1 - w0) * t) * (1 + np.clip(wobble, -1, 1) * 0.16)
        depth = 0.5 + 0.35 * t
        surface = smoothmin_profile(h, path) - 1.0
        for lx, lz, lw, length in lakes:
            i = int(np.argmin(np.hypot(path[:, 0] - lx, path[:, 1] - lz)))
            along = np.abs(np.arange(len(path)) - i) * 2.0 / length
            bulge = np.sqrt(np.clip(1 - along ** 2, 0, 1))
            width = np.maximum(width, bulge * lw)
            depth = np.maximum(depth, bulge * 2.8)
            near = along < 1.05
            surface[near] = surface[near].min()
            surface = np.minimum.accumulate(surface)
        surface = nd.gaussian_filter1d(surface, 3)
        rs, cs = cell(path[:, 0], path[:, 1])
        out = s[rs, cs] < -14
        surface = np.maximum(surface, np.where(s[rs, cs] < 6, -0.12, 0.06))
        surface = np.where(out, -0.4, surface)
        surface = np.minimum.accumulate(nd.gaussian_filter1d(surface, 2))
        depth = depth * nd.gaussian_filter1d(np.where(out, 0.0, 1.0), 5) + 0.0
        width = nd.gaussian_filter1d(width, 6)
        rivers.append(dict(name=name, path=path, width=width, depth=depth, surface=surface))
        d, k = nearest(path)
        near_river = np.maximum(near_river, (d < width[k] + 5) * (1 + (width[k] > 14) * 6))

    roads = []
    joined = h.copy()
    for name, points in ROADS:
        if name == "old":
            continue
        p = route(joined, points, near_river)
        roads.append((name, p))
    for name, p in roads:
        d, k = nearest(p)
        r, c = cell(p[:, 0], p[:, 1])
        line = nd.gaussian_filter1d(h[r, c], 7)
        t = 1 - smooth(2.2, 11, d)
        new = h + (line[k] - h) * t
        # Старая земля не меняется: дорога там ложится поверх.
        keep = np.zeros(XX.shape, bool)
        keep[:, :nold] = np.abs(h[:, :nold] - old[:, WX:]) < 0.005
        h = np.where(keep, h, new)

    fords = []
    for v in rivers:
        for name, p in roads:
            gap = np.hypot(p[:, None, 0] - v["path"][None, ::2, 0], p[:, None, 1] - v["path"][None, ::2, 1])
            i, j = np.unravel_index(np.argmin(gap), gap.shape)
            if gap[i, j] > 4:
                continue
            j *= 2
            near = np.exp(-((np.arange(len(v["path"])) - j) * 2 / 16.0) ** 2)
            v["depth"] = v["depth"] * (1 - near) + np.minimum(v["depth"], 0.36) * near
            along = p[min(i + 4, len(p) - 1)] - p[max(i - 4, 0)]
            fords.append((name, v["name"], *p[i], np.degrees(np.arctan2(along[0], along[1])), v["width"][j], v["surface"][j]))
    water = np.zeros(XX.shape)
    for v in rivers:
        carved, d, k = carve(h, v["path"], v["width"], v["surface"], v["depth"])
        carved[:, :nold] = h[:, :nold]
        h = carved
        water = np.maximum(water, (d < v["width"][k]) & (v["surface"][k] > -0.05))
        v["near"] = (d, k)
    return h, s, massif, plain, wild, towns, rivers, roads, fords, water > 0


# ---------------------------------------------------------------- сетка рельефа

def triangulate(h, error):
    d = Delatin(h.astype(np.float32), max_error=error)
    v = d.vertices
    tri = d.triangles.reshape(-1, 3).astype(int)
    c, r = np.round(v[:, 0]).astype(int), np.round(v[:, 1]).astype(int)
    if np.abs(h[r, c] - v[:, 2]).max() > 0.01:
        r = h.shape[0] - 1 - r
        assert np.abs(h[r, c] - v[:, 2]).max() < 0.01, "триангуляция: не та ось"
    a, b, e = tri.T
    area = (c[b] - c[a]) * (r[e] - r[a]) - (r[b] - r[a]) * (c[e] - c[a])
    tri[area > 0] = tri[area > 0][:, [0, 2, 1]]  # лицевая сторона вверх в осях Unity
    return r, c, tri[area != 0]


def rasterize(h, r, c, tri):
    """Высоты сетки 2 м, снятые с готовых треугольников: числа совпадают с тем, по чему ходят."""
    out = h.copy()
    z = h[r, c]
    for a, b, e in tri:
        r0, r1 = min(r[a], r[b], r[e]), max(r[a], r[b], r[e])
        c0, c1 = min(c[a], c[b], c[e]), max(c[a], c[b], c[e])
        if r1 - r0 < 1 or c1 - c0 < 1:
            continue
        det = (r[b] - r[e]) * (c[a] - c[e]) + (c[e] - c[b]) * (r[a] - r[e])
        R, C = np.ogrid[r0:r1 + 1, c0:c1 + 1]
        u = ((r[b] - r[e]) * (C - c[e]) + (c[e] - c[b]) * (R - r[e])) / det
        v = ((r[e] - r[a]) * (C - c[e]) + (c[a] - c[e]) * (R - r[e])) / det
        w = 1 - u - v
        m = (u > -1e-9) & (v > -1e-9) & (w > -1e-9)
        out[r0:r1 + 1, c0:c1 + 1][m] = (u * z[a] + v * z[b] + w * z[e])[m]
    return out


class Pieces:
    def __init__(self):
        self.parts = []

    def add(self, name, kind, pos, normal, uv0, uv1, color, tangent, tri):
        used, inv = np.unique(tri, return_inverse=True)
        self.parts.append((name, kind, pos[used], normal[used], uv0[used], uv1[used], None if color is None else color[used], None if tangent is None else tangent[used], inv.reshape(-1, 3)))

    def save(self, path):
        with open(path, "wb") as f:
            f.write(b"KTM1" + struct.pack("<i", len(self.parts)))
            for name, kind, pos, normal, uv0, uv1, color, tangent, tri in self.parts:
                n = name.encode()
                f.write(struct.pack("<ii", kind, len(n)) + n)
                f.write(struct.pack("<iiBB", len(pos), len(tri) * 3, color is not None, tangent is not None))
                for a in (pos, normal, uv0, uv1):
                    f.write(np.asarray(a, "<f4").tobytes())
                if color is not None:
                    f.write(np.clip(np.round(color * 255), 0, 255).astype("u1").tobytes())
                if tangent is not None:
                    f.write(np.asarray(tangent, "<f4").tobytes())
                f.write(np.asarray(tri, "<i4").tobytes())
        return sum(len(p[8]) for p in self.parts), sum(len(p[2]) for p in self.parts), os.path.getsize(path)


LAND, OCEAN, STREAM, ROAD = 0, 1, 2, 3


def land_mesh(pieces, h, r, c, tri, weights):
    gz, gx = np.gradient(nd.gaussian_filter(h, 0.7), STEP)
    n = np.dstack([-gx, np.ones(h.shape), -gz])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    x, z, y = X0 + (WX + c) * STEP, Z0 + r * STEP, h[r, c]
    pos = np.c_[x, y, z]
    # Крутые треугольники берут рисунок скалы сбоку: сверху он растянулся бы полосами.
    e1, e2 = pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]]
    fn = np.cross(e1, e2)
    assert (fn[:, 1] > 0).all(), "земля вывернута"
    fn /= np.linalg.norm(fn, axis=1, keepdims=True)
    side = np.where(fn[:, 1] > 0.64, 0, np.where(np.abs(fn[:, 0]) > np.abs(fn[:, 2]), 1, 2))
    key = tri * 3 + side[:, None]
    used, inv = np.unique(key, return_inverse=True)
    inv = inv.reshape(-1, 3)
    v, p = used // 3, used % 3
    P = pos[v]
    uv0 = P[:, [0, 2]]
    uv1 = np.where((p == 0)[:, None], uv0, np.where((p == 1)[:, None], P[:, [2, 1]], P[:, [0, 1]]))
    N, C = n[r[v], c[v]], weights[r[v], c[v]]
    mid = P[inv].mean(1)
    ce, cn = ((mid[:, 0] - X0) / CHUNK).astype(int), ((mid[:, 2] - Z0) / CHUNK).astype(int)
    for k in np.unique(cn * CE + ce):
        pieces.add(f"KD_Land_E{k % CE:02d}_N{k // CE:02d}", LAND, P, N, uv0, uv1, C, None, inv[cn * CE + ce == k])


def ocean_mesh(pieces, h):
    """Прибрежная вода новых земель и море до горизонта: старое кольцо имело дыру только под прежний остров."""
    def flow(p):
        return np.c_[0.8924 * p[:, 0] + 0.4512 * p[:, 1], -0.4512 * p[:, 0] + 0.8924 * p[:, 1]]

    sub = np.clip(-h[::2, nold - 1::2], -0.4, 2.6)
    r, c, tri = triangulate(sub, 0.10)
    d = sub[r, c]
    tri = tri[(d[tri].max(1) > -0.35)]
    # Плоская вода: порядок обхода тот же, что у земли.
    x, z = X0 + (WX + nold - 1 + c * 2) * STEP, Z0 + r * 2 * STEP
    p = np.c_[x, np.zeros(len(x)), z]
    up, right = np.tile([0, 1, 0], (len(p), 1)), np.tile([1, 0, 0, -1], (len(p), 1))
    foam = 0.17 + 0.18 * smooth(0.02, 0.3, d) * (1 - smooth(0.4, 1.4, d))
    uv1 = np.c_[np.clip(d / 2.5, 0, 1), foam]
    for i in range(CE - 10):
        m = ((x[tri].mean(1) - 1280) / CHUNK).astype(int) == i
        if m.any():
            pieces.add(f"KD_Ocean_E{10 + i:02d}", OCEAN, p, up, flow(p[:, [0, 2]]), uv1, None, right, tri[m])
    far, x1 = 22000.0, X0 + (W - 1) * STEP
    q = np.array([(-far, 0, -far), (far, 0, -far), (far, 0, far), (-far, 0, far), (X0, 0, Z0), (x1, 0, Z0), (x1, 0, -Z0), (X0, 0, -Z0)], float)
    t = np.array([(0, 4, 1), (1, 4, 5), (1, 5, 2), (2, 5, 6), (2, 6, 3), (3, 6, 7), (3, 7, 0), (0, 7, 4)])
    pieces.add("KD_Ocean_Horizon", OCEAN, q, np.tile([0, 1, 0], (8, 1)), flow(q[:, [0, 2]]), np.tile([1.0, 0.17], (8, 1)), None, np.tile([1, 0, 0, -1], (8, 1)), t)


def ribbon(rows, cols):
    i = np.arange(rows - 1)[:, None] * cols + np.arange(cols - 1)[None]
    i = i.ravel()
    return np.vstack([np.c_[i, i + cols, i + 1], np.c_[i + 1, i + cols, i + cols + 1]])


def across(path):
    t = np.gradient(nd.gaussian_filter1d(path, 2, axis=0, mode="nearest"), axis=0)
    t /= np.linalg.norm(t, axis=1, keepdims=True)
    return np.c_[t[:, 1], -t[:, 0]], t  # вправо по ходу и вперёд


def sample(h, x, z):
    return nd.map_coordinates(h, [(np.asarray(z) - Z0) / STEP, (np.asarray(x) - X0) / STEP - WX], order=1, mode="nearest")


def stream_mesh(pieces, h, v):
    end = np.argmax(v["surface"] < -0.10) or len(v["path"])
    pick = np.unique(np.r_[np.arange(0, end, 3), end - 1])
    p, hw, sf = v["path"][pick], v["width"][pick], v["surface"][pick]
    right, along = across(p)
    off = np.array([-1.22, -0.9, -0.5, 0, 0.5, 0.9, 1.22])
    pts = p[:, None] + right[:, None] * (off[None] * hw[:, None])[:, :, None]
    y = np.repeat(sf[:, None], 7, 1)
    pos = np.dstack([pts[:, :, 0], y, pts[:, :, 1]]).reshape(-1, 3)
    depth = pos[:, 1] - sample(h, pos[:, 0], pos[:, 2])
    dist = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
    fall = np.clip(-np.gradient(nd.gaussian_filter1d(sf, 2)) / np.maximum(np.gradient(dist), 0.1), 0, 0.12)
    riffle = np.clip(0.09 + fall * 7, 0, 0.8)
    uv0 = np.c_[(off[None] * hw[:, None]).ravel(), np.repeat(dist, 7)]
    uv1 = np.c_[np.clip(depth / 2.5, 0, 1), np.repeat(riffle, 7)]
    tan = np.c_[np.repeat(right[:, 0], 7), np.zeros(len(pos)), np.repeat(right[:, 1], 7), -np.ones(len(pos))]
    tri = ribbon(len(p), 7)
    fn = np.cross(pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]])
    tri[fn[:, 1] < 0] = tri[fn[:, 1] < 0][:, [0, 2, 1]]
    row = tri.min(1) // 7
    for i in range(0, len(p), 60):
        m = (row >= i) & (row < i + 60)
        if m.any():
            pieces.add(f"KD_Stream_{v['name']}_{i // 60:02d}", STREAM, pos, np.tile([0, 1, 0], (len(pos), 1)), uv0, uv1, None, tan, tri[m])
    v["mesh"] = (p, hw, sf)


def road_mesh(pieces, full, name, path, half=1.75):
    r = np.random.default_rng(len(name) + ord(name[0]))
    pick = np.unique(np.r_[np.arange(0, len(path), 1), len(path) - 1])
    p = path[pick]
    right, _ = across(p)
    wob = nd.gaussian_filter1d(r.normal(size=(len(p), 2)), 3, axis=0) * 0.7
    off = np.array([-1.32, -0.95, -0.42, 0.42, 0.95, 1.32]) * half
    offs = np.repeat(off[None], len(p), 0)
    offs[:, :2] += wob[:, :1] * [[1, 0.6]]
    offs[:, 4:] += wob[:, 1:] * [[0.6, 1]]
    pts = p[:, None] + right[:, None] * offs[:, :, None]
    x, z = pts[:, :, 0].ravel(), pts[:, :, 1].ravel()

    def height(x, z):
        return nd.map_coordinates(full, [(z - Z0) / STEP, (x - X0) / STEP], order=1, mode="nearest")
    # Между узлами земля сложена из плоских треугольников: берём верхнее из соседних значений.
    y = np.max([height(x + a, z + b) for a, b in ((0, 0), (0.7, 0), (-0.7, 0), (0, 0.7), (0, -0.7))], 0) + 0.035
    pos = np.c_[x, y, z]
    gz, gx = np.gradient(full, STEP)
    ri, ci = np.round((z - Z0) / STEP).astype(int), np.round((x - X0) / STEP).astype(int)
    n = np.c_[-gx[ri, ci], np.ones(len(x)), -gz[ri, ci]]
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    alpha = np.array([0, 0.72, 0.96, 0.96, 0.72, 0])
    ends = np.minimum(smooth(0, 5, np.arange(len(p))), smooth(0, 5, np.arange(len(p))[::-1])) if name in ("old",) else np.ones(len(p))
    tint = r.uniform(0.88, 1.06, (len(p) * 6, 1))
    base = np.where((alpha == 0)[:, None], [0.14, 0.14, 0.072], [0.232, 0.164, 0.091])
    col = np.c_[np.tile(base, (len(p), 1)) * tint, (alpha[None] * ends[:, None]).ravel()]
    uv = np.c_[x, z] / 2.8
    tri = ribbon(len(p), 6)
    fn = np.cross(pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]])
    tri[fn[:, 1] < 0] = tri[fn[:, 1] < 0][:, [0, 2, 1]]
    row = tri.min(1) // 6
    for i in range(0, len(p), 90):
        m = (row >= i) & (row < i + 90)
        if m.any():
            pieces.add(f"KD_Road_{name}_{i // 90:02d}", ROAD, pos, n, uv, uv, col, None, tri[m])


def square_mesh(pieces, full, name, x, z, radius):
    """Утоптанная площадь: круг с рваным краем."""
    r = np.random.default_rng(int(x))
    n, rings = 40, np.array([0.0, 0.5, 0.86, 1.0])
    a = np.arange(n) * 2 * np.pi / n
    edge = 1 + nd.gaussian_filter1d(r.normal(size=n), 1.5, mode="wrap") * 0.12
    px = x + (np.sin(a)[None] * edge[None] * rings[:, None] * radius)
    pz = z + (np.cos(a)[None] * edge[None] * rings[:, None] * radius)
    y = nd.map_coordinates(full, [(pz.ravel() - Z0) / STEP, (px.ravel() - X0) / STEP], order=1) + 0.03
    pos = np.c_[px.ravel(), y, pz.ravel()]
    alpha = np.repeat([0.96, 0.96, 0.8, 0.0], n)
    col = np.c_[np.where((alpha == 0)[:, None], [0.14, 0.14, 0.072], [0.232, 0.17, 0.098]) * r.uniform(0.9, 1.05, (len(pos), 1)), alpha]
    i, j = np.meshgrid(np.arange(3), np.arange(n), indexing="ij")
    i, j, k = i.ravel(), j.ravel(), (j.ravel() + 1) % n
    tri = np.vstack([np.c_[i * n + j, (i + 1) * n + j, (i + 1) * n + k], np.c_[i * n + j, (i + 1) * n + k, i * n + k]])
    fn = np.cross(pos[tri[:, 1]] - pos[tri[:, 0]], pos[tri[:, 2]] - pos[tri[:, 0]])
    tri, fn = tri[np.abs(fn[:, 1]) > 1e-6], fn[np.abs(fn[:, 1]) > 1e-6]
    tri[fn[:, 1] < 0] = tri[fn[:, 1] < 0][:, [0, 2, 1]]
    uv = pos[:, [0, 2]] / 2.8
    pieces.add(f"KD_Road_{name}_square", ROAD, pos, np.tile([0, 1, 0], (len(pos), 1)), uv, uv, col, None, tri)


# ---------------------------------------------------------------- природа

ASSET = dict(ElderOak=0, StreamAlder=1, HighlandFir=2, YoungFir=3, Rock_01=4, Rock_02=5, Rock_03=6, Rock_04=7, Rock_05=8, Rock_06=9, Grass_01=10, Grass_02=11, Grass_03=12,
             Fern_01=13, Fern_02=14, Bush_01=15, Bush_02=16, Reed_01=17, Reed_02=18)


WRITTEN = set()
RECORD = np.dtype([("a", "<u2"), ("p", "u1"), ("f", "u1"), ("i", "<u4"), ("x", "<f4"), ("z", "<f4"), ("y", "<f4"), ("w", "<f4"), ("s", "<f4")])


def scatter(spacing, chance, seed):
    """Точки с разбросом внутри клетки; chance — вероятность на рабочей сетке."""
    r = np.random.default_rng(seed)
    xs, zs = np.arange(1040, 3820, spacing), np.arange(-930, 930, spacing)
    gx, gz = np.meshgrid(xs, zs)
    gx = (gx + (np.arange(len(zs)) % 2)[:, None] * spacing * 0.5 + r.uniform(-0.42, 0.42, gx.shape) * spacing).ravel()
    gz = (gz + r.uniform(-0.42, 0.42, gz.shape) * spacing).ravel()
    keep = r.uniform(size=gx.shape) < sample(chance, gx, gz)
    return gx[keep], gz[keep], r


def nature(h, s, massif, plain, wild, water, roads, rivers, new):
    gz, gx = np.gradient(nd.gaussian_filter(h, 1), STEP)
    slope = np.degrees(np.arctan(np.hypot(gx, gz)))
    dry = (h > 1.2) & ~nd.binary_dilation(water, iterations=2) & new
    free = np.ones(XX.shape)
    for _, p in roads:
        d, _ = nearest(p)
        free = np.minimum(free, smooth(4.2, 7.0, d))
    grass_free = free.copy()
    for _, p in roads:
        d, _ = nearest(p)
        grass_free = np.minimum(grass_free, smooth(2.6, 3.4, d))
    for x, z in (NORTH, GOLD):
        d = np.hypot(XX - x, ZZ - z)
        free = np.minimum(free, smooth(82, 116, d))
        grass_free = np.minimum(grass_free, np.where(d < 60, 0.10, smooth(62, 70, d)))
    for _, _, x, z, r, _ in SITES:
        free = np.minimum(free, smooth(r * 0.6, r * 0.95, np.hypot(XX - x, ZZ - z)))
    for _, _, x, z in CAMPS:
        free = np.minimum(free, smooth(17, 32, np.hypot(XX - x, ZZ - z)))
    river = np.full(XX.shape, 1e3)
    for v in rivers:
        d, k = v["near"]
        river = np.minimum(river, np.where(v["surface"][k] > 0.0, d - v["width"][k], 1e3))

    wood = noise(310, 61) * 0.75 + noise(120, 62) * 0.5
    forest = smooth(-0.12, 0.42, wood - 0.55 * plain + 0.35 * massif + 0.12) * (1 - 0.8 * smooth(0.5, 0.95, plain))
    line = 1 - smooth(74, 96, h + noise(70, 63) * 8)          # выше леса только скалы
    ground = dry * (1 - smooth(31, 39, slope)) * smooth(2.4, 5.5, h)
    trees = np.clip(0.055 + forest * 0.50, 0, 0.54) * ground * free * line
    x, z, r = scatter(7.0, trees, 101)
    alt, moist, pl = sample(h, x, z), sample(river, x, z), sample(plain, x, z)
    mount = np.clip(sample(massif, x, z) * 1.5 + smooth(24, 52, alt) + sample(noise(200, 64), x, z) * 0.4, 0, 1)
    u = r.uniform(size=len(x))
    kind = np.where((moist < 24) & (u < 0.62), ASSET["StreamAlder"], np.where(u < mount * 0.9 + 0.06, np.where(r.uniform(size=len(x)) < 0.70, ASSET["HighlandFir"], ASSET["YoungFir"]),
                    np.where(r.uniform(size=len(x)) < 0.80, ASSET["ElderOak"], ASSET["StreamAlder"])))
    records = [(kind, 7, 1, 20001, x, z, r.uniform(0.80, 1.24, len(x)), r, 0.05)]

    rocky = (0.010 + 0.10 * massif + 0.05 * wild + 0.05 * smooth(24, 38, slope)) * dry * free * (1 - smooth(44, 54, slope)) * (h > 2.2)
    x, z, r = scatter(9.0, rocky, 102)
    k = r.integers(4, 10, len(x))
    big = np.array([0, 0, 0, 0, 1.9, 2.1, 3.2, 1.9, 2.2, 2.8])[k]
    scale = np.clip(np.exp(r.normal(0, 0.42, len(x))) * big * (0.75 + 0.7 * sample(massif, x, z)), 0.45, 6.2)
    records.append((k, 4, 2, 2001, x, z, scale, r, 0.12))

    turf = ground * (1 - smooth(24, 34, slope)) * (h < 82) * grass_free * smooth(-0.55, 0.35, noise(46, 65) + 0.35 * noise(18, 66) + 0.25)
    x, z, r = scatter(4.3, turf * (0.80 - 0.34 * forest), 103)
    records.append((r.integers(10, 13, len(x)), 2, 0, 500001, x, z, r.uniform(0.62, 1.34, len(x)), r, 0.02))

    x, z, r = scatter(8.0, forest * ground * grass_free * 0.33 * smooth(-0.3, 0.4, noise(60, 67)), 104)
    records.append((r.integers(13, 15, len(x)), 1, 0, 500001, x, z, r.uniform(0.7, 1.7, len(x)), r, 0.03))
    x, z, r = scatter(11.0, ground * free * (0.10 + 0.10 * smooth(-0.2, 0.5, noise(90, 68))), 105)
    records.append((r.integers(15, 17, len(x)), 0, 0, 500001, x, z, r.uniform(0.85, 1.9, len(x)), r, 0.04))
    reeds = ((river > -0.8) & (river < 2.2) & (h > 0.4)) * smooth(0.0, 0.5, noise(50, 69) + 0.2) * grass_free * 0.8 * new
    x, z, r = scatter(2.6, reeds, 106)
    records.append((r.integers(17, 19, len(x)), 3, 0, 500001, x, z, r.uniform(0.5, 1.1, len(x)), r, 0.04))

    shrubs = ground * free * (0.10 + 0.24 * smooth(0.2, 0.7, forest) * (1 - forest) * 3 + 0.05)
    x, z, r = scatter(10.0, shrubs, 107)
    alt, moist = sample(h, x, z), sample(river, x, z)
    u = r.uniform(size=len(x))
    model = np.where(moist < 18, "V7_Shrub_Willow", np.where(alt > 42, np.where(u < 0.6, "V7_Shrub_Juniper", "V7_Shrub_Bilberry"),
                     np.where(u < 0.42, "V7_Shrub_Hazel", np.where(u < 0.80, "V7_Shrub_Bilberry", "V7_Shrub_Juniper"))))
    return records, (model, x, z, r.uniform(0.8, 1.15, len(x)), r), slope, forest, river


def main():
    h, s, massif, plain, wild, towns, rivers, roads, fords, water = build()
    base = np.full((H, nold), SEA) + 0.0
    base = old[:, WX:]
    rises = np.zeros(XX.shape, bool)
    rises[:, :nold] = h[:, :nold] > base + 0.02
    new = rises.copy()
    new[:, nold:] = True

    # Там, где перешейка нет, сетка уходит под старую землю.
    skin = h.copy()
    near = nd.binary_dilation(rises, iterations=2)
    skin[:, :nold] = np.where(rises[:, :nold], h[:, :nold], base - np.where(near[:, :nold], 0.12, 3.0))
    r, c, tri = triangulate(skin, 0.24)
    cx = c[tri]
    keep = (cx.max(1) > nold - 1) | near[r[tri], cx].all(1)
    tri = tri[keep]
    exact = rasterize(skin, r, c, tri)
    final = np.empty((H, W))
    final[:, :OW] = old
    final[:, WX:] = np.where(new, exact, h)
    final[:, WX:OW] = np.where(rises[:, :nold], np.maximum(exact[:, :nold], base), base)
    cm = np.round(final * 100).astype("<i2")
    cm[:, :OW][~np.pad(rises[:, :nold], ((0, 0), (WX, 0)))] = np.round(old * 100).astype("<i2")[~np.pad(rises[:, :nold], ((0, 0), (WX, 0)))]
    final = cm / 100.0
    h = final[:, WX:].copy()

    # Дорога по старому острову: в обход стволов, по тем высотам, что есть.
    roads = [old_road(final)] + roads
    records, shrub, slope, forest, river = nature(h, s, massif, plain, wild, water, roads[1:], rivers, new)

    # Веса земли: луг, лесная подстилка, сланец, речная галька; остальное песок.
    cliff = np.clip(smooth(27, 40, slope + noise(30, 71) * 4) + smooth(66, 92, h + noise(60, 72) * 9) * 0.85, 0, 1)
    shingle = (1 - smooth(1.0, 6.5, river)) * (1 - cliff * 0.6)
    sand = (1 - smooth(1.5, 3.6, h + noise(36, 73) * 0.8)) * (1 - cliff)
    rest = np.clip(1 - np.maximum(cliff, 0) - sand, 0, 1) * (1 - shingle)
    fw = np.clip(forest * 1.15 + noise(24, 74) * 0.18, 0, 1)
    weights = np.dstack([rest * (1 - fw), rest * fw, cliff, shingle * np.clip(1 - cliff - sand * 0.5, 0, 1)])
    weights /= np.maximum(weights.sum(2, keepdims=True), 1)

    os.makedirs(OUT + "Chunks", exist_ok=True)
    os.makedirs(OUT + "ShrubChunks", exist_ok=True)
    stale = {OUT + d + f for d in ("Chunks/", "ShrubChunks/") for f in os.listdir(OUT + d) if not f.endswith(".meta")}
    pieces = Pieces()
    land_mesh(pieces, h, r, c, tri, weights)
    ocean_mesh(pieces, h)
    for v in rivers:
        stream_mesh(pieces, h, v)
    for name, p in roads:
        road_mesh(pieces, final, name, p)
    for name, points, half, (x, z) in STREETS:
        road_mesh(pieces, final, name, spline([(x + a, z + b) for a, b in points]), half)
    for name, x, z, radius in SQUARES:
        square_mesh(pieces, final, name, x, z, radius)
    print("сетка: треугольников %d, вершин %d, байт %d" % pieces.save(OUT + "East_Ground.bytes"))
    kinds = {k: sum(len(p[8]) for p in pieces.parts if p[1] == k) for k in range(4)}
    print("земля, море, реки, дороги:", kinds)

    cm.tofile(OUT + "Height_2m_Centimetres_I16_LE.bytes")
    flags = navigation(final, river, records[0], new)
    flags.tofile(OUT + "Navigation_2m_Flags_U8.bytes")
    counts = plants(records, final, new)
    shrub_files(shrub, final)
    tables(final, rivers, roads, fords, towns, river)
    # Чанк, в котором теперь пусто, не должен остаться от прошлого запуска.
    for path in stale - WRITTEN:
        os.remove(path)
        if os.path.exists(path + ".meta"):
            os.remove(path + ".meta")
    print("природа:", counts, "кустов", len(shrub[0]))
    print("города:", towns, "броды:", [(f[0], f[1], round(f[2]), round(f[3]), round(f[5], 1), round(f[6], 1)) for f in fords])
    print("дороги, м:", {n: int(len(p) * 2) for n, p in roads})
    land = (final[:, OW:] > 0.35).sum() * 4 / 1e6
    print("новая суша, км²: %.2f, старая: %.2f, высота до %.0f м" % (land, (old > 0.35).sum() * 4 / 1e6, final.max()))
    fl = flags[:, OW:]
    print("проходимо из новой суши: %.2f, годно под стройку: %.2f" % ((fl & 1).sum() * 4 / 1e6 / land, ((fl & 2) > 0).sum() * 4 / 1e6 / land))
    if PREVIEW:
        preview(final, flags, roads, records)


def old_road(final):
    """Дорога от Старого Брода к перешейку. Лес на ней не рубится: она огибает стволы."""
    global XX, ZZ, WX
    points = ROADS[0][1]
    trunks = []
    for f in sorted(os.listdir(OLD + "Chunks")):
        if f.endswith(".bytes"):
            data = open(OLD + "Chunks/" + f, "rb").read()
            for i in range(struct.unpack_from("<I", data, 8)[0]):
                a, _, fl, _, e, n = struct.unpack_from("<HBBIff", data, 12 + 28 * i)
                if fl & 1 or 4 <= a <= 9:
                    trunks.append((e, n))
    for f in ("Exploration_Props.csv", "Settlement_Props.csv"):
        for row in csv.DictReader(open(OLD + f, encoding="utf-8-sig")):
            if row["model"].startswith(("KD_", "Fence", "Cart", "Well")):
                trunks.append((float(row["east_m"]), float(row["north_m"])))
    x0, x1, z0, z1 = -260.0, 1040.0, -330.0, 330.0
    q = 2.0
    shape = (int((z1 - z0) / q) + 1, int((x1 - x0) / q) + 1)
    t = np.array(trunks)
    t = t[(t[:, 0] > x0) & (t[:, 0] < x1) & (t[:, 1] > z0) & (t[:, 1] < z1)]
    blocked = np.ones(shape, bool)
    blocked[np.round((t[:, 1] - z0) / q).astype(int), np.round((t[:, 0] - x0) / q).astype(int)] = False
    trunk = nd.distance_transform_edt(blocked) * q
    r0, c0 = int((z0 - Z0) / STEP), int((x0 - X0) / STEP)
    hh = final[r0:r0 + shape[0], c0:c0 + shape[1]]
    gz, gx = np.gradient(nd.gaussian_filter(hh, 1.5), q)
    wet = oldflags[r0:r0 + shape[0], c0:min(c0 + shape[1], OW)]
    cost = 1 + (np.hypot(gx, gz) / 0.12) ** 2 * 1.2 + np.where(trunk < 2.9, 30, np.where(trunk < 4.4, 2.5, 0)) + np.where((wet & 8) > 0, 14, 0) + np.where(hh < 0.8, 60, 0)
    for v in np.loadtxt(OLD + "Planning8m/stream.csv", delimiter=",", skiprows=1):
        i, j = int((v[1] - z0) / q), int((v[0] - x0) / q)
        if 0 <= i < shape[0] and 0 <= j < shape[1]:
            cost[max(0, i - 2):i + 3, max(0, j - 2):j + 3] += 1.5
    legs = []
    for a, b in zip(points[:-1], points[1:]):
        start, goal = [(int(round((p[1] - z0) / q)), int(round((p[0] - x0) / q))) for p in (a, b)]
        best, came, heap = {start: 0.0}, {}, [(0.0, start)]
        while heap:
            _, u = heapq.heappop(heap)
            if u == goal:
                break
            for dr, dc in ((-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1)):
                v = (u[0] + dr, u[1] + dc)
                if 0 <= v[0] < shape[0] and 0 <= v[1] < shape[1]:
                    g = best[u] + (cost[u] + cost[v]) * 0.5 * (dr * dr + dc * dc) ** 0.5
                    if g < best.get(v, 1e18):
                        best[v], came[v] = g, u
                        heapq.heappush(heap, (g + np.hypot(goal[0] - v[0], goal[1] - v[1]) * 0.9, v))
        cells = [goal]
        while cells[-1] != start:
            cells.append(came[cells[-1]])
        legs += [(x0 + cc * q, z0 + rr * q) for rr, cc in cells[::-1]][1 if legs else 0:]
    p = np.array(legs, float)
    p = nd.gaussian_filter1d(np.vstack([np.repeat(p[:1], 9, 0), p, np.repeat(p[-1:], 9, 0)]), 2.2, axis=0)[9:-9]
    d = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
    k = np.arange(0, d[-1], 2.0)
    return "old", np.c_[np.interp(k, d, p[:, 0]), np.interp(k, d, p[:, 1])]


def navigation(final, river, trees, new):
    """Признаки как у старой карты: 1 — проход, 2 — годно под стройку, 4 — чистое место, 8 — вода."""
    h = final
    gz, gx = np.gradient(h, STEP)
    slope = np.degrees(np.arctan(np.hypot(gx, gz)))
    water = h < 0.35
    water[:, WX:] |= river < 0
    walk = ~water & (slope < 34) & (h > 0.6)
    # Реку переходят вброд: для связности мелкая вода считается проходимой.
    ford = np.zeros(h.shape, bool)
    ford[:, WX:] = (river < 0) & (h[:, WX:] > 0.3)
    label, _ = nd.label(walk | ford, np.ones((3, 3)))
    main_ = label[int((-12 - Z0) / STEP), int((1200 - X0) / STEP)]
    walk &= label == main_
    trunk = np.ones(h.shape, bool)
    x, z = trees[4], trees[5]
    trunk[np.round((z - Z0) / STEP).astype(int), np.round((x - X0) / STEP).astype(int)] = False
    far = nd.distance_transform_edt(trunk) * STEP
    clear = walk & (nd.maximum_filter(slope, 3) < 9.8) & (far > 5) & (h > 3.0)
    f = np.where(walk, 1, 0) + np.where(clear, 6, 0) + np.where(water, 8, 0)
    f = f.astype("u1")
    f[:, :OW][~np.pad(new[:, :nold], ((0, 0), (WX, 0)))] = oldflags[~np.pad(new[:, :nold], ((0, 0), (WX, 0)))]
    return f


def raised(final, x, z):
    """Насколько поднялась старая земля в этой точке."""
    c = [(np.asarray(z) - Z0) / STEP, (np.asarray(x) - X0) / STEP]
    return nd.map_coordinates(final[:, :OW], c, order=1) - nd.map_coordinates(old, c, order=1)


def plants(records, final, new):
    chunks = {}
    counts = {}
    for f in sorted(os.listdir(OLD + "Chunks")):
        e, n = int(f[1:3]), int(f[5:7])
        if not f.endswith(".bytes") or e < 8:
            continue
        rec = np.frombuffer(open(OLD + "Chunks/" + f, "rb").read()[12:], RECORD).copy()
        up = raised(final, rec["x"], rec["z"])
        rec["y"] += np.where(up > 0.02, up, 0).astype("<f4")
        chunks[(e, n)] = [bytearray(rec.tobytes()), int((up > 0.02).sum())]
    for kind, prefix, flag, first, x, z, scale, r, sink in records:
        y = nd.map_coordinates(final, [(z - Z0) / STEP, (x - X0) / STEP], order=1) - sink * scale
        yaw = r.uniform(0, 360, len(x))
        ident = np.arange(len(x)) + first + (0 if prefix != 2 else 0)
        assert prefix != 7 or ident[-1] <= 99999
        ce, cn = ((x - X0) / CHUNK).astype(int), ((z - Z0) / CHUNK).astype(int)
        for k in np.unique(cn * CE + ce):
            m = cn * CE + ce == k
            rec = np.zeros(m.sum(), RECORD)
            for key, v in (("a", kind), ("i", ident), ("x", x), ("z", z), ("y", y), ("w", yaw), ("s", scale)):
                rec[key] = v[m]
            rec["p"], rec["f"] = prefix, flag
            slot = chunks.setdefault((int(k % CE), int(k // CE)), [bytearray(), 1])
            slot[0] += rec.tobytes()
            slot[1] += 1
        counts[prefix] = counts.get(prefix, 0) + len(x)
    for (e, n), (data, changed) in chunks.items():
        if changed:
            WRITTEN.add(OUT + f"Chunks/E{e:02d}_N{n:02d}.bytes")
            with open(OUT + f"Chunks/E{e:02d}_N{n:02d}.bytes", "wb") as f:
                f.write(b"VHMP" + struct.pack("<HHI", 1, 28, len(data) // 28) + data)
    return counts


def shrub_files(shrub, final):
    model, x, z, scale, r = shrub
    y = nd.map_coordinates(final, [(z - Z0) / STEP, (x - X0) / STEP], order=1) - 0.02
    yaw = r.uniform(0, 360, len(x))
    ce, cn = ((x - X0) / CHUNK).astype(int), ((z - Z0) / CHUNK).astype(int)
    head = "model,east_m,north_m,elevation_m,yaw_deg,scale"
    rows = {}
    for i in range(len(x)):
        rows.setdefault((ce[i], cn[i]), []).append(f"{model[i]},{x[i]:.2f},{z[i]:.2f},{y[i]:.2f},{yaw[i]:.0f},{scale[i]:.2f}")
    for f in sorted(os.listdir(OLD + "ShrubChunks")):
        if not f.endswith(".csv") or int(f[1:3]) < 8:
            continue
        key, moved, lines = (int(f[1:3]), int(f[5:7])), 0, []
        table = list(csv.DictReader(open(OLD + "ShrubChunks/" + f, encoding="utf-8-sig")))
        ups = raised(final, [float(v["east_m"]) for v in table], [float(v["north_m"]) for v in table])
        for v, up in zip(table, map(float, ups)):
            moved += up > 0.02
            lines.append(f"{v['model']},{v['east_m']},{v['north_m']},{float(v['elevation_m']) + max(0, up):.3f},{v['yaw_deg']},{v['scale']}")
        if moved or key in rows:
            rows[key] = lines + rows.get(key, [])
    for (e, n), lines in rows.items():
        WRITTEN.add(OUT + f"ShrubChunks/E{e:02d}_N{n:02d}.csv")
        with open(OUT + f"ShrubChunks/E{e:02d}_N{n:02d}.csv", "w") as f:
            f.write(head + "\n" + "\n".join(lines) + "\n")


def tables(final, rivers, roads, fords, towns, river):
    def high(x, z):
        return float(nd.map_coordinates(final, [[(z - Z0) / STEP], [(x - X0) / STEP]], order=1)[0])

    def extend(name, rows):
        text = open(OLD + name, encoding="utf-8-sig").read().rstrip("\n")
        head = next(csv.reader(io.StringIO(text)))
        out = io.StringIO()
        w = csv.DictWriter(out, head, restval="", lineterminator="\n")
        for row in rows:
            w.writerow({k: (f"{v:.3f}" if isinstance(v, float) else v) for k, v in row.items() if k in head})
        open(OUT + name, "w", encoding="utf-8").write(text + "\n" + out.getvalue())

    lines = open(OLD + "Planning8m/stream.csv").read().rstrip("\n").split("\n")
    for v in rivers:
        for (x, z), hw, sf in zip(v["path"][::3], v["width"][::3], v["surface"][::3]):
            if sf > -0.05:
                lines.append(f"{x:.2f},{z:.2f},{sf:.3f},{hw:.2f}")
    os.makedirs(OUT + "Planning8m", exist_ok=True)
    open(OUT + "Planning8m/stream.csv", "w").write("\n".join(lines) + "\n")

    out = ["road,east,north,elevation"]
    for name, p in roads:
        pts = p[::4] if (len(p) - 1) % 4 == 0 else np.vstack([p[::4], p[-1:]])
        out += [f"{name},{x:.1f},{z:.1f},{high(x, z):.2f}" for x, z in pts]
    open(OUT + "Roads.csv", "w").write("\n".join(out) + "\n")
    open(OUT + "Fords.csv", "w").write("road,river,east,north,yaw,half_width,surface\n" + "\n".join("%s,%s,%.1f,%.1f,%.1f,%.1f,%.2f" % f for f in fords) + "\n")
    open(OUT + "Kingdoms.csv", "w").write("id,east,north,elevation,gate_east,gate_north\n" +
        "\n".join("%s,%.1f,%.1f,%.2f,%.1f,%.1f" % (k, c[0], c[1], high(*c), *g) for k, c, g in (("North", NORTH, NORTH_GATE), ("Gold", GOLD, GOLD_GATE))) + "\n")

    access = []
    for v in rivers:
        i = 25
        while i < len(v["path"]) - 30:
            x, z = v["path"][i]
            right, _ = across(v["path"][max(0, i - 3):i + 4])
            side = right[3] * (v["width"][i] + 2.2) * (1 if (i // 40) % 2 else -1)
            px, pz = x + side[0], z + side[1]
            if v["surface"][i] > 0.5:
                access.append(dict(id=f"VH-WATER-{len(access) + 201}", east_m=round(px, 1), north_m=round(pz, 1), elevation_m=high(px, pz), shore_dist_m=2.2))
            i += 40
    extend("Water_Access.csv", access)
    extend("Camp_Candidates.csv", [dict(id=i, name_ru=n, east_m=float(x), north_m=float(z), elevation_m=high(x, z), slope_deg=1.0, clear_foundation_diameter_m=12) for i, n, x, z in CAMPS])
    extend("Exploration_Points.csv", [dict(id=i, name_ru=n, east_m=float(x), north_m=float(z), elevation_m=high(x, z), description=t) for i, n, x, z, _, t in SITES])

    size = dict(CrofterRuin=(5, 4), HearthCottage_Wrecked=(6, 5), ProvisionBarn=(6, 8), WaysideChapel=(4.8, 8), Blacksmith=(7, 6))
    houses, props, stains = [], [], []

    def house(site, model, dx, dz, yaw, role, variant=0):
        x0, z0 = [(s[2], s[3]) for s in SITES if s[0] == site][0]
        x, z = x0 + dx, z0 + dz
        w, d = size[model]
        out_ = 1 if yaw == 180 else -1
        g = [high(x + a * w / 2, z + b * d / 2) for a in (-1, 0, 1) for b in (-1, 0, 1)]
        y = max(g) + 0.035
        n = sum(1 for q in houses if q["id"].startswith(site)) + 1
        houses.append(dict(id=f"{site}-B{n:02d}", model=model, east_m=x, north_m=z, yaw_deg=yaw, scale=1, core_width_m=w, core_depth_m=d, role=role, explorable="True", variant_index=variant,
                           elevation_m=y, ground_min_m=min(g), ground_max_m=max(g), triangles_lod0=2200, triangles_lod1=950, entry_east_m=x, entry_north_m=z + out_ * (d / 2 + 0.33),
                           entry_elevation_m=y + 0.15, safe_inside_east_m=x, safe_inside_north_m=z + out_ * 0.35, safe_inside_elevation_m=y + 0.15))
        return y

    def prop(site, model, dx, dz, yaw=0, scale=1.0, role="", loot="", up=None):
        x0, z0 = [(s[2], s[3]) for s in SITES if s[0] == site][0]
        x, z = x0 + dx, z0 + dz
        n = sum(1 for q in props if q["id"].startswith(site)) + 1
        props.append(dict(id=f"{site}-P{n:02d}", model=model, east_m=float(x), north_m=float(z), elevation_m=(high(x, z) if up is None else up + 0.15) - 0.02, yaw_deg=yaw, scale=scale, role=role,
                          interactive_candidate="True" if loot else "False", loot_table=loot))

    def stain(site, dx, dz, k="A"):
        x0, z0 = [(s[2], s[3]) for s in SITES if s[0] == site][0]
        n = sum(1 for q in stains if q["id"].startswith(site)) + 1
        stains.append(dict(id=f"{site}-S{n:02d}", model="Stain_Dried_" + k, east_m=float(x0 + dx), north_m=float(z0 + dz), elevation_m=high(x0 + dx, z0 + dz) + 0.015, yaw_deg=n * 77 % 360,
                           scale=0.7, role="dried_blood_story_mark", interactive_candidate="False"))

    s_ = "KD-N-MN"
    y = house(s_, "CrofterRuin", 7, 4, 180, "abandoned mine office")
    for a in (("Cart_Broken_01", -5, 2, 40, 1.0, "ore cart", "iron"), ("KD_RaidCart", -8, -6, 110, 1.0, "ore wagon", "iron_wood"), ("Stone_Rubble_01", -2, 6, 20, 1.2, "spoil", "stone"),
              ("Stone_Rubble_01", 1, -7, 200, 1.1, "spoil", "stone"), ("Crate_01", 3, -3, 15, 1.0, "tools", "wood_iron"), ("KD_WaySign", 0, -12, 10, 1.0, "sign", ""),
              ("KD_RaidRemains", -3, -2, 70, 1.0, "miner remains", ""), ("Firewood_01", -10, 4, 60, 1.0, "timber", "wood"), ("Lantern_01", 3.5, 3, 0, 1.0, "miner lamp", "")):
        prop(s_, *a)
    prop(s_, "Chest_01", 7.6, 4.8, 200, 1.0, "mine strongbox", "food_cloth_rare_metal", y)
    stain(s_, -2, -3); stain(s_, 5, 0, "B")

    s_ = "KD-N-ST"
    for i in range(7):
        a = i * 2 * np.pi / 7
        prop(s_, "KD_GraveSlab" if i % 2 else "KD_ShrineRuin", round(9.5 * np.sin(a), 2), round(9.5 * np.cos(a), 2), round(np.degrees(a) + 180) % 360, 1.1, "standing stone")
    for a in (("KD_CampAshes", 0, 0, 0, 1.2, "old fire", ""), ("Moss_Stones_01", 3, -2, 40, 1.3, "stones", ""), ("Moss_Stones_01", -4, 3, 160, 1.1, "stones", ""), ("Wind_Charm_01", 2, 4, 0, 1.0, "charm", ""),
              ("Jug_01", 1.6, 1.2, 0, 1.0, "offering", "water"), ("Chest_01", -2.4, 2.6, 130, 0.9, "offerings", "rare_crystal_cloth"), ("KD_WaySign", 1, -13, 0, 1.0, "sign", "")):
        prop(s_, *a)

    s_ = "KD-N-FM"
    y = house(s_, "HearthCottage_Wrecked", -8, 5, 0, "burned farm home")
    b = house(s_, "ProvisionBarn", 8, 5, 0, "surviving granary", 1)
    for a in (("KD_BurnedWall", -12, -4, 30, 1.0, "burned wall", ""), ("KD_BurnedWall", 0, 11, 95, 1.0, "burned wall", ""), ("KD_BurnedWall", 13, -5, 150, 1.0, "burned wall", ""), ("Well_01", 0, -3, 0, 1.0, "well", ""),
              ("Cart_Broken_01", 4, -8, 70, 1.0, "farm cart", "wood_food"), ("KD_RaidRemains", -4, -2, 0, 1.0, "remains", ""), ("KD_RaidBarricade", -2, -13, 5, 1.0, "barricade", ""), ("Trough_01", 4, 1, 90, 1.0, "trough", ""),
              ("KD_GraveCross", 15, 6, 0, 1.0, "grave", ""), ("KD_GraveCross", 15, 8.5, 6, 0.9, "grave", ""), ("KD_WaySign", -6, -14, 0, 1.0, "sign", "")):
        prop(s_, *a)
    prop(s_, "Sacks_01", 8.8, 6.5, 20, 1.0, "grain", "food", b)
    prop(s_, "Chest_01", -8.8, 6, 170, 1.0, "family chest", "food_cloth_rare_metal", y)
    stain(s_, -5, 0); stain(s_, 5, -3, "B")

    s_ = "KD-N-LK"
    y = house(s_, "WaysideChapel", 0, 4, 0, "lake chapel")
    for a in (("KD_GraveSlab", -7, 3, 5, 1.0, "grave", ""), ("KD_GraveCross", -7.5, 6, 0, 1.0, "grave", ""), ("KD_GraveCross", -9, 0, 12, 0.9, "grave", ""), ("Bench_01", 5, -2, 90, 1.0, "bench", ""),
              ("KD_RaidSupplies", 6, 5, 40, 1.0, "pilgrim bags", "food_cloth"), ("Barrel_01", 4.6, 1, 0, 1.0, "barrel", "water"), ("KD_WaySign", 3, -10, 0, 1.0, "sign", "")):
        prop(s_, *a)
    prop(s_, "Chest_01", 1.2, 6.2, 180, 0.9, "church plate", "rare_metal_cloth", y)

    s_ = "KD-N-CP"
    y = house(s_, "CrofterRuin", 0, 5, 180, "cape watch house")
    for a in (("KD_BurnedWall", -9, 2, 80, 1.0, "fallen palisade", ""), ("KD_BurnedWall", 9, 0, 100, 1.0, "fallen palisade", ""), ("KD_RaidBarricade", 4, -9, 0, 1.0, "barricade", ""), ("KD_RaidBarricade", -4, -9, 0, 1.0, "barricade", ""),
              ("KD_CampAshes", 0, -3, 0, 1.0, "signal fire", ""), ("KD_RaidRemains", 3, -4, 120, 1.0, "guard remains", ""), ("KD_RaidRemains", -5, 6, 20, 1.0, "guard remains", ""), ("Crate_Open_01", -4, -1, 30, 1.0, "arrows", "wood_iron"),
              ("Bedroll_01", 5, 3, 45, 1.0, "bed", ""), ("Lantern_01", 1.5, -1, 0, 1.0, "signal lamp", ""), ("KD_WaySign", 0, -14, 0, 1.0, "sign", "")):
        prop(s_, *a)
    prop(s_, "Chest_01", 0.8, 5.6, 200, 1.0, "garrison chest", "food_rare_metal", y)
    stain(s_, 2, -5); stain(s_, -3, 4, "B")

    s_ = "KD-N-BG"
    r = np.random.default_rng(5)
    for i in range(11):
        prop(s_, "KD_GraveCross" if i % 3 else "KD_GraveSlab", round((i % 4) * 4.6 - 8 + r.uniform(-1, 1), 2), round((i // 4) * 5.0 - 3 + r.uniform(-1, 1), 2), round(r.uniform(-25, 25)), round(r.uniform(0.85, 1.05), 2), "sunken grave")
    for a in (("KD_ShrineRuin", 0, 13, 180, 1.0, "drowned shrine", ""), ("Root_Snag_01", -10, 8, 0, 1.2, "snag", ""), ("Lantern_01", -1.5, 10.6, 0, 1.0, "grave lamp", ""), ("Chest_01", 2.4, 11.4, 200, 0.9, "grave goods", "cloth_rare_metal"),
              ("KD_RaidRemains", 6, -5, 0, 1.0, "remains", ""), ("KD_WaySign", 0, -12, 0, 1.0, "sign", "")):
        prop(s_, *a)
    stain(s_, 3, 4)

    s_ = "KD-N-CR"
    for a in (("KD_RaidCart", -5, 2, 30, 1.0, "merchant wagon", "wood_cloth"), ("KD_RaidCart", 5, -2, 200, 1.0, "merchant wagon", "wood_iron"), ("Cart_Broken_01", 1, 7, 100, 1.0, "merchant cart", "wood_food"), ("Wheel_01", -2, -4, 0, 1.0, "wheel", "wood"),
              ("KD_RaidSupplies", 0, 1, 0, 1.0, "goods", "food_cloth"), ("KD_RaidSupplies", 7, 4, 80, 1.0, "goods", "food"), ("Barrel_Fallen_01", -7, -3, 60, 1.0, "barrel", "water"), ("Crate_Open_01", 3, 3, 15, 1.0, "goods", "iron"),
              ("KD_RaidRemains", -2, 5, 40, 1.0, "guard", ""), ("KD_RaidRemains", 4, -6, 160, 1.0, "merchant", ""), ("Chest_01", -4.5, 5.5, 310, 1.0, "merchant chest", "food_cloth_rare_metal")):
        prop(s_, *a)
    stain(s_, -1, 3); stain(s_, 4, -4, "B")

    extend("Exploration_Buildings.csv", houses)
    extend("Exploration_Props.csv", props)
    extend("Exploration_Stains.csv", stains)


def preview(final, flags, roads, records):
    from PIL import Image, ImageDraw
    gz, gx = np.gradient(final, STEP)
    light = np.clip(0.75 - gx * 0.9 + gz * 0.9, 0.25, 1.35)[..., None]
    stops = [(-23, (24, 58, 78)), (-3, (52, 110, 122)), (-0.1, (110, 158, 150)), (0.1, (214, 198, 150)), (3.5, (150, 164, 92)), (22, (100, 136, 70)), (48, (110, 118, 82)), (80, (136, 130, 122)), (125, (225, 225, 226))]
    k = [a for a, _ in stops]
    rgb = np.dstack([np.interp(final, k, [c[i] for _, c in stops]) for i in range(3)])
    rgb = np.where((final > 0)[..., None], rgb * light, rgb)
    rgb[(flags & 8 > 0) & (final > 0.3)] = (70, 140, 170)
    im = Image.fromarray(np.clip(rgb, 0, 255).astype("u1")[::-1])
    d = ImageDraw.Draw(im)

    def at(x, z):
        return (x - X0) / STEP, H - 1 - (z - Z0) / STEP
    x, z = records[0][4], records[0][5]
    for a, b, k_ in zip(x[::2], z[::2], records[0][0][::2]):
        u, v = at(a, b)
        d.point((u, v), fill=(38, 74, 40) if k_ in (2, 3) else (58, 96, 40))
    for name, p in roads:
        d.line([at(*q) for q in p], fill=(200, 160, 90), width=2)
    for _, name, a, b, r, _ in SITES:
        u, v = at(a, b)
        d.ellipse((u - 6, v - 6, u + 6, v + 6), outline=(230, 60, 40), width=2)
    for a, b in (NORTH, GOLD):
        u, v = at(a, b)
        d.ellipse((u - 31, v - 31, u + 31, v + 31), outline=(240, 220, 60), width=2)
    im.save(PREVIEW)


main()
