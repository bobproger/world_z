"""Дворовые предметы. Каждый — отдельная модель с креплениями и фасками: {имя: (LOD0, LOD1, радиус, высота)}."""
import math
import numpy as np
from geo import Geo, trs, norm


def ac_unit():
    a, b = Geo(), Geo()
    p = (.95, .35, .1, .5)
    for g, ch in ((a, .012), (b, 0)):
        g.box('metal_white', (0, .275, .22), (.80, .55, .27), ch, p)
        for x in (-.28, .28):
            g.bar('metal_rust', (x, -.01, .005), (x, -.01, .40), .035, .004, 0, (.8, .4, .2, .5))
            g.bar('metal_rust', (x, .22, .004), (x, -.30, .004), .035, .004, 0, (.8, .4, .2, .5))
            g.bar('metal_rust', (x, -.28, .01), (x, -.02, .33), .022, .004, 0, (.8, .4, .2, .5))
    c = np.array([-.11, .275, .357])
    n = 32
    t = np.linspace(0, 2 * math.pi, n + 1)
    disk = [(c[0] + .212 * math.cos(q), c[1] + .212 * math.sin(q), c[2] - .0008) for q in t[:-1]]
    a.add('rubber', [(c[0], c[1], c[2] - .0008), *disk], np.tile([0, 0, 1.], (n + 1, 1)), np.zeros((n + 1, 2)), [[0, 1 + i, 1 + (i + 1) % n] for i in range(n)], (.18, .2, 0, .5))
    b.add('rubber', [(c[0], c[1], c[2] + .001), *[(x, y, z + .002) for x, y, z in disk]], np.tile([0, 0, 1.], (n + 1, 1)), np.zeros((n + 1, 2)), [[0, 1 + i, 1 + (i + 1) % n] for i in range(n)], (.25, .2, 0, .5))
    for r in np.linspace(.035, .215, 9):  # решётка: кольца и спицы
        a.tube('metal_white', [(c[0] + r * math.cos(q), c[1] + r * math.sin(q), c[2] + .016 + .010 * (1 - (r / .215) ** 2)) for q in t], .0017 if r < .21 else .004, 4, p, cap=False, closed=True)
    for q in np.linspace(0, 2 * math.pi, 9)[:-1]:
        a.tube('metal_white', [(c[0] + r * math.cos(q), c[1] + r * math.sin(q), c[2] + .015 + .010 * (1 - (r / .215) ** 2)) for r in np.linspace(.02, .215, 5)], .002, 4, p, cap=False)
    a.box('plastic_grey', (.30, .12, .358), (.13, .05, .004), .001, (1, .2, 0, .3))
    for x in (-.28, .28):
        for y in (.17, -.24):
            a.bolt('metal_grey', (x, y, .008), (0, 0, 1))
        for z in (.11, .33):
            a.bolt('metal_grey', (x, .003, z), (0, 1, 0), washer=False)
    for k, r in ((0, .013), (.03, .018)):
        a.tube('plastic_white', [(.40, .10 + k, .20), (.46, .09 + k, .19), (.49, .02 + k, .12), (.47, -.10, .05), (.44, -.22, .03), (.43, -.30, .0), (.43, -.31, -.08)], r, 8, (.9, .4, .1, .5))
    a.tube('plastic_white', [(-.05, 0, .2), (-.05, -.05, .2), (-.03, -.16, .12), (0, -.42, .03)], .008, 6, (.9, .5, .4, .5))
    return a, b, .55, .55


def ac_fan():
    g = Geo()
    for k in range(3):
        t = k * 2 * math.pi / 3
        P, N = [], []
        for r in (.03, .11, .19):
            for w, z in ((-.35, -.022), (.35, .022)):
                P.append((r * math.cos(t + w * (.5 + r * 2)), r * math.sin(t + w * (.5 + r * 2)), z)); N.append((0, .3, .95))
        I = [[0, 2, 3], [0, 3, 1], [2, 4, 5], [2, 5, 3]]
        g.add('plastic_grey', P, N, np.array(P)[:, :2], I + [i[::-1] for i in I], (.35, .3, 0, .4))
    g.tube('plastic_grey', [(0, 0, -.02), (0, 0, .03)], .035, 10, (.5, .3, 0, .5))
    return g, g, .2, .2


def bench():
    a, b = Geo(), Geo()
    for g, ch in ((a, .006), (b, 0)):
        for x in (-.72, .72):
            g.box('concrete_rough', (x, .19, 0), (.12, .40, .42), ch * 2, (.85, .5, .3, .5))
            g.bar('metal_grey', (x, .38, -.20), (x, .86, -.32), .04, .012, 0, (.9, .3, .1, .5))
        for k, z in enumerate((-.15, -.04, .07, .18)):
            g.box('wood_green', (0, .415 + (k == 2) * .004, z), (1.82, .036, .096), ch, (.95, .3 + .1 * k, .3, k / 4))
        for k, (y, z) in enumerate(((.60, -.252), (.75, -.288))):
            g.push(trs((0, y, z), pitch=-.24)); g.box('wood_green', (0, 0, 0), (1.82, .11, .032), ch, (.95, .3, .3, .3 + k / 3)); g.pop()
    for x in (-.72, .72):
        for z in (-.15, -.04, .07, .18):
            a.bolt('metal_rust', (x, .433 + (z == .07) * .004, z), (0, 1, 0), r=.008, h=.005)
    return a, b, 1.0, .9


def bin_urn():
    a, b = Geo(), Geo()
    for g, s in ((a, 24), (b, 10)):
        g.lathe('concrete_rough', [(.15, 0), (.17, .02), (.20, .28), (.225, .50), (.232, .52), (.226, .535), (.185, .535), (.175, .50), (.15, .10), (.001, .09)], s, (.8, .5, .3, .5))
    return a, b, .3, .54


def lamp_post():
    """Железобетонная опора с кабелем, хомутами и консольным светильником."""
    a, b = Geo(), Geo()
    for g, s in ((a, 14), (b, 7)):
        g.tube('concrete_rough', [(0, -.2, 0), (0, 3, 0), (0, 9.2, 0)], [.135, .115, .082], s, (.95, .25, .15, .5))
        g.tube('metal_grey', [(0, 8.9, 0), (0, 9.6, .02), (0, 9.95, .35), (0, 10.05, 1.35)], [.036, .034, .030, .026], max(5, s // 2), (.95, .3, .1, .5))
        g.push(trs((0, 10.04, 1.55), pitch=-.12)); g.box('metal_grey', (0, 0, 0), (.24, .10, .56), .03 if s > 8 else 0, (.95, .3, 0, .6)); g.box('glass_lamp', (0, -.055, .03), (.18, .03, .38), 0, (1, .3, 0, .5)); g.pop()
    for y in (2.2, 4.6, 7.4):
        r = .135 - .0058 * y
        a.tube('metal_rust', [(math.cos(t) * (r + .004), y, math.sin(t) * (r + .004)) for t in np.linspace(0, 2 * math.pi, 15)], .006, 5, (.9, .4, .2, .5), cap=False, closed=True)
    a.tube('cable', [(.13, .1, .02), (.128, 2.2, .02), (.115, 4.6, .02), (.098, 7.4, .02), (.04, 8.95, .01)], .009, 6, (.9, .2, 0, .5))
    a.box('metal_grey', (0, .85, .128), (.13, .34, .018), .004, (.95, .35, .1, .4))
    for y in (.71, .99):
        a.bolt('metal_rust', (0, y, .137), (0, 0, 1))
    return a, b, 5.2, 10.1


def fence(kind):
    """Секция низкой оградки 2 м; три разных рисунка, чтобы дворы не повторяли друг друга."""
    a, b = Geo(), Geo()
    m = {'arc': 'metal_yellow', 'bars': 'metal_green', 'cross': 'metal_blue'}[kind]
    p = (.95, .25, .15, .5)
    for g, s in ((a, 8), (b, 4)):
        g.tube(m, [(0, -.12, 0), (0, .64, 0)], .021, s, p)
        g.tube(m, [(0, .58, 0), (2, .58, 0)], .016, s, p, cap=False)
        g.tube(m, [(0, .14, 0), (2, .14, 0)], .013, s, p, cap=False)
        if kind == 'bars':
            for x in np.arange(.14, 1.95, .143 if s > 4 else .286):
                g.bar(m, (x, .14, 0), (x, .58, 0), .012, .012, 0, p)
        elif kind == 'arc':
            for x in np.arange(.25, 2, .5):
                g.tube(m, [(x + .23 * math.cos(t), .14 + .42 * math.sin(t), 0) for t in np.linspace(0, math.pi, 13 if s > 4 else 7)], .008, max(4, s // 2), p, cap=False)
        else:
            for x in np.arange(0, 1.99, .5):
                g.bar(m, (x, .14, .004), (x + .5, .58, .004), .012, .012, 0, p); g.bar(m, (x + .5, .14, -.004), (x, .58, -.004), .012, .012, 0, p)
    for y in (.14, .58):  # наплывы сварки
        a.tube('metal_rust', [(0, y - .012, 0), (0, y, 0), (0, y + .012, 0)], [.021, .0255, .021], 8, (.8, .5, .2, .5), cap=False)
    return a, b, 1.1, .64


def manhole():
    a, b = Geo(), Geo()
    for g, s in ((a, 40), (b, 16)):
        g.lathe('metal_cast', [(.40, -.06), (.40, .004), (.385, .008), (.345, .008), (.338, -.004), (.332, -.004), (.326, .006), (.001, .007)], s, (.9, .5, .4, .5))
    for i in range(-5, 6):
        for j in range(-5, 6):
            if math.hypot(i, j) * .055 < .29:
                a.box('metal_cast', (i * .055, .008, j * .055), (.032, .008, .032), .003, (.95, .3, .3, .5), skip='y-')
    return a, b, .42, .02


def cabinet():
    a, b = Geo(), Geo()
    for g, ch in ((a, .008), (b, 0)):
        g.box('concrete_rough', (0, .05, 0), (.92, .24, .46), ch, (.8, .6, .4, .5))
        g.box('metal_grey', (0, .78, 0), (.84, 1.24, .38), ch, (.95, .35, .15, .4))
        g.box('metal_grey', (0, 1.425, .015), (.92, .05, .48), ch, (.95, .4, .2, .5))
    for s in (-1, 1):
        a.box('metal_grey', (s * .205, .78, .194), (.395, 1.16, .012), .003, (.95, .35, .1, .45))
        for y in (.35, 1.2):
            a.tube('metal_rust', [(s * .405, y - .04, .20), (s * .405, y + .04, .20)], .009, 8, (.8, .5, .2, .5))
        for k in range(6):
            a.box('metal_grey', (s * .205, 1.10 + k * .024, .204), (.20, .010, .012), .002, (.7, .5, 0, .4))
    a.tube('metal_grey', [(.03, .80, .20), (.03, .80, .235), (.03, .68, .235)], .009, 8, (1, .1, 0, .6))
    a.quad('signs', (-.29, .72, .2015), (-.13, .72, .2015), (-.13, .86, .2015), (-.29, .86, .2015), (.95, .2, 0, .5), uv=[(.25, .5), (.5, .5), (.5, .25), (.25, .25)])
    return a, b, .8, 1.45


def rug_rack():
    """Перекладина для ковров — примета старого двора."""
    a, b = Geo(), Geo()
    for g, s in ((a, 10), (b, 5)):
        for x in (-1.2, 1.2):
            g.tube('metal_grey', [(x, -.2, 0), (x, 1.92, 0)], .030, s, (.95, .4, .2, .5))
        for z, y in ((0, 1.92),):
            g.tube('metal_grey', [(-1.26, y, z), (1.26, y, z)], .024, s, (.95, .2, .1, .5))
        g.tube('metal_grey', [(-1.2, 1.1, 0), (1.2, 1.1, 0)], .018, s, (.95, .3, .1, .5))
    return a, b, 1.6, 1.95


def swing():
    a, b = Geo(), Geo()
    for g, s in ((a, 10), (b, 5)):
        for x in (-1.15, 1.15):
            for z in (-.75, .75):
                g.tube('metal_blue', [(x, -.15, z), (x, 2.15, 0)], .026, s, (.95, .35, .2, .5))
        g.tube('metal_yellow', [(-1.2, 2.15, 0), (1.2, 2.15, 0)], .028, s, (.95, .3, .1, .5))
        for x in (-.27, .27):
            g.tube('metal_grey', [(x, 2.13, 0), (x, .52, .10)], .010, s, (.95, .3, .1, .5))
        g.box('wood_green', (0, .50, .10), (.60, .035, .26), .006 if s > 5 else 0, (.95, .4, .3, .5))
    return a, b, 1.5, 2.2


def garage():
    """Металлический гараж: рёбра жёсткости, ворота с петлями и навесной замок."""
    a, b = Geo(), Geo()
    p = (.9, .5, .3, .5)
    for g, ch in ((a, .006), (b, 0)):
        g.box('metal_garage', (0, 1.10, 0), (3.2, 2.2, 5.6), 0, p, skip='y-')
        g.box('metal_roof', (0, 2.24, 0), (3.36, .06, 5.76), ch, (.95, .5, .5, .5))
        for s in (-1, 1):
            g.box('metal_garage', (s * .66, 1.05, 2.82), (1.30, 1.98, .03), ch, (.95, .45, .25, .5 + s * .1))
            for z in np.arange(-2.4, 2.6, 1.2):
                g.box('metal_garage', (s * 1.615, 1.1, z), (.03, 2.16, .05), 0, p)
    for s in (-1, 1):
        for y in (.35, 1.05, 1.75):
            a.tube('metal_rust', [(s * 1.32, y - .08, 2.845), (s * 1.32, y + .08, 2.845)], .018, 10, (.8, .5, .2, .5))
    a.bar('metal_rust', (-.24, 1.05, 2.845), (.24, 1.05, 2.845), .05, .008, 0, (.9, .3, .2, .5))
    a.box('metal_cast', (.12, .99, 2.86), (.06, .07, .025), .006, (.95, .2, .1, .5))
    return a, b, 3.4, 2.3


def concrete_fence():
    """Плита ограды с рельефом из ромбов, три метра."""
    a, b = Geo(), Geo()
    p = (.92, .4, .35, .5)
    for g in (a, b):
        g.box('concrete_rough', (0, 1.15, 0), (2.94, 2.3, .10), .012, p)
        g.box('concrete_rough', (1.5, 1.2, 0), (.16, 2.5, .18), .012, (.9, .5, .35, .3))
    for i in range(6):
        for j in range(4):
            c = np.array([-1.22 + i * .488, .38 + j * .52, .05])
            q = [c + d for d in ((-.22, 0, 0), (0, -.24, 0), (.22, 0, 0), (0, .24, 0))]
            t = c + [0, 0, .045]
            for k in range(4):
                A, B = q[k], q[(k + 1) % 4]
                n = norm(np.cross(B - A, t - A))
                a.add('concrete_rough', [A, B, t], np.tile(n, (3, 1)), np.array([A, B, t])[:, :2], [0, 1, 2], p)
    return a, b, 1.9, 2.5


def gate():
    """Глухие распашные ворота: два створа из рифлёного листа, столбы, петли, цепь с замком."""
    a, b = Geo(), Geo()
    p = (.92, .5, .3, .5)
    for g, ch in ((a, .006), (b, 0)):
        for s in (-1, 1):
            g.box('metal_green', (s * 3.46, 1.25, 0), (.16, 2.6, .16), ch, p)
            c = s * 1.70
            for y in (.16, 1.16, 2.16):
                g.box('metal_green', (c, y, .045), (3.26, .06, .04), ch, p)
            for x in (.09, 1.70, 3.30):
                g.box('metal_green', (s * x, 1.16, .045), (.06, 2.06, .04), ch, p)
            if g is b:
                g.box('metal_green', (c, 1.16, .015), (3.24, 2.02, .02), 0, p)
    for s in (-1, 1):  # лист с трапециевидным рифлением
        xs, zs = [], []
        x = .06
        while x < 3.30:
            xs += [x, x + .05, x + .065, x + .115]; zs += [0, 0, .018, .018]
            x += .13
        xs = np.minimum(np.array(xs), 3.34)
        zs = np.array(zs)
        for i in range(len(xs) - 1):
            A, B = np.array([s * xs[i], .15, zs[i]]), np.array([s * xs[i + 1], .15, zs[i + 1]])
            if s < 0:
                A, B = B, A
            up = np.array([0, 2.02, 0])
            n = norm(np.cross(B - A, up)) if np.hypot(*(B - A)[[0, 2]]) > 1e-4 else np.array([0, 0, 1.])
            V = [A, B, B + up, A + up]
            for q, I in ((n, [0, 1, 2, 0, 2, 3]), (-n, [0, 2, 1, 0, 3, 2])):
                a.add('metal_green', V, np.tile(q, (4, 1)), np.array(V)[:, :2], I, p)
        for y in (.45, 1.9):
            a.tube('metal_rust', [(s * 3.36, y - .09, .06), (s * 3.36, y + .09, .06)], .024, 10, (.8, .5, .2, .5))
    for k in range(7):
        a.tube('metal_cast', [(-.12 + k * .04, 1.18 - .05 * math.sin(k / 6 * math.pi), .075), (-.09 + k * .04, 1.18 - .05 * math.sin((k + 1) / 6 * math.pi), .085)], .007, 6, (.9, .3, .1, .5))
    a.box('metal_cast', (.01, 1.06, .09), (.055, .065, .022), .006, (.95, .2, .1, .5))
    return a, b, 3.7, 2.6


def dumpster():
    a, b = Geo(), Geo()
    p = (.9, .5, .3, .5)
    for g, ch in ((a, .010), (b, 0)):
        for s in (-1, 1):
            g.box('metal_green', (0, .68, s * .50), (1.30, 1.0, .02), ch * .4, p); g.box('metal_green', (s * .64, .68, 0), (.02, 1.0, 1.0), ch * .4, p)
            g.box('metal_green', (0, 1.18, s * .51), (1.38, .05, .05), ch, p); g.box('metal_green', (s * .67, 1.18, 0), (.05, .05, 1.0), ch, p)
        g.box('metal_green', (0, .20, 0), (1.28, .03, 1.0), 0, (.4, .8, .3, .5))
    for sx in (-1, 1):
        for sz in (-1, 1):
            a.tube('rubber', [(sx * .5 - .02, .085, sz * .38), (sx * .5 + .02, .085, sz * .38)], .085, 14, (.7, .6, .2, .5))
        a.tube('metal_grey', [(sx * .69, .95, -.16), (sx * .76, .95, -.16), (sx * .76, .95, .16), (sx * .69, .95, .16)], .014, 8, (.9, .4, .1, .5))
    return a, b, 1.0, 1.25


PROPS = {
    'ac': ac_unit, 'ac_fan': ac_fan, 'bench': bench, 'bin': bin_urn, 'lamp_post': lamp_post, 'fence_arc': lambda: fence('arc'), 'fence_bars': lambda: fence('bars'), 'fence_cross': lambda: fence('cross'),
    'manhole': manhole, 'cabinet': cabinet, 'rug_rack': rug_rack, 'swing': swing, 'garage': garage, 'concrete_fence': concrete_fence, 'gate': gate, 'dumpster': dumpster,
}
