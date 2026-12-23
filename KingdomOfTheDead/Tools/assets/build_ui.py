"""Атлас интерфейса: плоские значки, кнопки и рамки рисуются здесь, снимки моделей берутся из build_icons.py.

Один атлас — один вызов отрисовки на весь интерфейс. Рядом пишется таблица прямоугольников UI_Atlas.csv.
Запуск: python build_ui.py <папка снимков> <выходная папка в Assets>
"""
import math, os, sys, tempfile
from PIL import Image, ImageChops, ImageDraw

SHOTS, TARGET = sys.argv[1], sys.argv[2]
OUT = tempfile.mkdtemp()
os.makedirs(TARGET, exist_ok=True)
N = 96          # размер значка
Q = 6           # запас на сглаживание
W = (255, 255, 255, 255)


class Pen:
    """Холст в координатах 0..100, y вниз."""

    def __init__(self, size=N):
        self.size, self.k = size, size * Q / 100
        self.im = Image.new('L', (size * Q, size * Q), 0)
        self.d = ImageDraw.Draw(self.im)

    def p(self, pts): return [(x * self.k, y * self.k) for x, y in pts]
    def poly(self, *pts, v=255): self.d.polygon(self.p(pts), fill=v); return self
    def line(self, *pts, w=8, v=255, caps=True):
        q = self.p(pts)
        self.d.line(q, fill=v, width=round(w * self.k), joint='curve')
        if caps:
            r = w * self.k / 2
            for x, y in q: self.d.ellipse((x - r, y - r, x + r, y + r), fill=v)
        return self
    def disc(self, x, y, r, v=255): self.d.ellipse([c * self.k for c in (x - r, y - r, x + r, y + r)], fill=v); return self
    def ring(self, x, y, r, w=7, a0=0, a1=360):
        self.d.arc([c * self.k for c in (x - r, y - r, x + r, y + r)], a0, a1, fill=255, width=round(w * self.k)); return self
    def rect(self, x0, y0, x1, y1, r=0, v=255): self.d.rounded_rectangle([c * self.k for c in (x0, y0, x1, y1)], r * self.k, fill=v); return self
    def rot(self, a): self.im = self.im.rotate(a, Image.BICUBIC); self.d = ImageDraw.Draw(self.im); return self

    def save(self, name):
        a = self.im.resize((self.size, self.size), Image.LANCZOS)
        im = Image.new('RGBA', a.size, (255, 255, 255, 0))
        im.putalpha(a)
        im.save(f'{OUT}/{name}.png')


def bez(a, b, c, n=14):
    return [((1 - t) ** 2 * a[0] + 2 * t * (1 - t) * b[0] + t * t * c[0], (1 - t) ** 2 * a[1] + 2 * t * (1 - t) * b[1] + t * t * c[1]) for t in (i / n for i in range(n + 1))]


# --- действия
s = Pen(); s.poly((50, 4), (58, 16), (56, 62), (44, 62), (42, 16)).rect(28, 62, 72, 70, 3).rect(45, 68, 55, 88, 2).disc(50, 91, 6.5); s.rot(-45).save('I_Attack')
s = Pen(); s.poly(*(bez((50, 6), (70, 18), (88, 16)) + bez((88, 16), (90, 66), (50, 95)) + bez((50, 95), (10, 66), (12, 16)) + bez((12, 16), (30, 18), (50, 6)))); s.rect(46, 24, 54, 76, 1, 0).rect(28, 40, 72, 48, 1, 0).save('I_Block')
s = Pen(); s.poly((50, 8), (78, 40), (60, 40), (60, 66), (40, 66), (40, 40), (22, 40)).line((22, 86), (78, 86), w=9).save('I_Jump')
s = Pen()
for x, y0, y1 in ((32, 22, 60), (45, 12, 60), (58, 15, 60), (70, 26, 60)): s.line((x, y0 + 6), (x, y1), w=11)
s.line((17, 52), (32, 70), w=11).poly((26, 52), (76, 52), (76, 74), (66, 92), (40, 92), (26, 72)).save('I_Hand')
s = Pen(); s.rect(20, 14, 72, 38, 4).poly((72, 16), (90, 24), (90, 30), (72, 36)).rect(41, 36, 54, 94, 4); s.rot(35).save('I_Build')
s = Pen(); s.line((36, 26), (38, 14), (62, 14), (64, 26), w=7).poly(*(bez((24, 28), (8, 60), (18, 90)) + [(82, 90)] + bez((82, 90), (92, 60), (76, 28)))); s.rect(30, 52, 70, 76, 4, 0).rect(34, 56, 66, 72, 3).rect(46, 50, 54, 62, 2, 0).save('I_Bag')
s = Pen(); s.poly((8, 22), (36, 10), (64, 22), (92, 10), (92, 78), (64, 90), (36, 78), (8, 90)); s.line((36, 14), (36, 76), w=3.5, v=0).line((64, 24), (64, 86), w=3.5, v=0).save('I_Map')
s = Pen(); s.rect(24, 16, 42, 84, 4).rect(58, 16, 76, 84, 4).save('I_Pause')
s = Pen(); s.line((16, 54), (40, 78), (86, 24), w=13).save('I_Check')
s = Pen(); s.line((20, 20), (80, 80), w=13).line((80, 20), (20, 80), w=13).save('I_Close')
s = Pen(); s.ring(50, 52, 34, 10, -60, 210).poly((8, 40), (40, 40), (22, 66)); s.save('I_RotateLeft')
Image.open(f'{OUT}/I_RotateLeft.png').transpose(Image.FLIP_LEFT_RIGHT).save(f'{OUT}/I_RotateRight.png')
s = Pen()
for i in range(8):
    a = math.radians(i * 45); c, t = math.cos(a), math.sin(a)
    s.poly(*[(50 + c * r - t * h, 50 + t * r + c * h) for r, h in ((26, -10), (44, -7), (44, 7), (26, 10))])
s.disc(50, 50, 31).disc(50, 50, 13, 0).save('I_Settings')
s = Pen(); s.poly(*(bez((50, 92), (2, 56), (8, 32)) + bez((8, 32), (14, 8), (34, 12)) + bez((34, 12), (46, 14), (50, 28)) + bez((50, 28), (54, 14), (66, 12)) + bez((66, 12), (86, 8), (92, 32)) + bez((92, 32), (98, 56), (50, 92)))).save('I_Heart')
s = Pen(); s.disc(50, 40, 33).rect(32, 60, 68, 88, 6).disc(37, 42, 9, 0).disc(63, 42, 9, 0).poly((50, 52), (44, 64), (56, 64), v=0)
for x in (42, 50, 58): s.line((x, 74), (x, 88), w=3, v=0, caps=False)
s.save('I_Skull')
s = Pen(); s.disc(46, 50, 36).disc(62, 40, 32, 0).save('I_Moon')
s = Pen(); s.disc(50, 50, 20)
for i in range(8):
    a = math.radians(i * 45); s.line((50 + 31 * math.cos(a), 50 + 31 * math.sin(a)), (50 + 42 * math.cos(a), 50 + 42 * math.sin(a)), w=7)
s.save('I_Sun')
s = Pen(); s.poly((58, 4), (22, 56), (46, 56), (38, 96), (80, 38), (54, 38)).save('I_Stamina')
s = Pen(); s.poly(*(bez((50, 6), (82, 46), (80, 66)) + bez((80, 66), (76, 94), (50, 94)) + bez((50, 94), (24, 94), (20, 66)) + bez((20, 66), (18, 46), (50, 6)))).ring(50, 64, 18, 5, 20, 90).save('I_Water')
s = Pen(); s.rect(24, 10, 76, 92, 3).rect(31, 17, 69, 92, 1, 0).rect(35, 21, 69, 92, 1).disc(62, 56, 4.5, 0).save('I_Door')
s = Pen(); s.line((30, 70), (62, 38), w=15).ring(70, 30, 17, 12).poly((74, 4), (98, 26), (80, 30), (70, 20), v=0).disc(29, 71, 11).disc(29, 71, 4.5, 0).save('I_Repair')
s = Pen(); s.rect(24, 30, 76, 92, 6).rect(16, 18, 84, 27, 3).rect(40, 9, 60, 19, 3)
for x in (38, 50, 62): s.line((x, 42), (x, 80), w=4.5, v=0)
s.save('I_Trash')
s = Pen(); s.rect(14, 14, 86, 86, 7).rect(30, 14, 70, 40, 2, 0).rect(54, 18, 64, 35, 1).rect(26, 54, 74, 86, 2, 0).rect(32, 60, 68, 65, 1).rect(32, 71, 68, 76, 1).save('I_Save')
s = Pen(); s.rect(37, 6, 63, 58, 13).ring(50, 46, 28, 7, 0, 180).line((50, 76), (50, 90), w=7).line((32, 92), (68, 92), w=7).save('I_Mic')
s = Pen(); s.rect(37, 6, 63, 58, 13).ring(50, 46, 28, 7, 0, 180).line((50, 76), (50, 90), w=7).line((32, 92), (68, 92), w=7).line((16, 10), (86, 88), w=17, v=0).line((16, 10), (86, 88), w=8).save('I_MicOff')
s = Pen(); s.line((50, 14), (50, 86), w=13).line((14, 50), (86, 50), w=13).save('I_Plus')
s = Pen(); s.poly((50, 6), (92, 92), (50, 72), (8, 92)).save('I_Arrow')
s = Pen(); s.disc(69, 33, 13).poly(*(bez((46, 88), (46, 53), (69, 53)) + bez((69, 53), (94, 53), (94, 88))))
s.disc(36, 29, 20, 0).poly(*(bez((2, 100), (2, 46), (36, 46)) + bez((36, 46), (70, 46), (70, 100))), v=0)
s.disc(36, 29, 15).poly(*(bez((8, 92), (8, 52), (36, 52)) + bez((36, 52), (64, 52), (64, 92)))).save('I_Folk')
# Голова коня в профиль: уши, прямой лоб, морда, скула и грива с тремя прядями.
s = Pen(); s.poly((44, 4), (54, 17), *bez((54, 17), (92, 22), (94, 94)), (40, 94), *bez((40, 94), (42, 74), (54, 62)), *bez((54, 62), (42, 70), (35, 72)), *bez((35, 72), (30, 86), (18, 84)), *bez((18, 84), (6, 82), (8, 68)), *bez((8, 68), (18, 50), (26, 34)), *bez((26, 34), (30, 22), (42, 17)))
s.disc(37, 37, 4.2, 0).disc(16, 71, 3, 0)
for y in (34, 54, 74): s.line((98, y - 5), (79 + (y - 34) * 0.12, y + 3), w=4.5, v=0)
s.save('I_Horse')
# Спешиться: седло и стрелка на землю.
s = Pen(); s.poly((10, 8), (20, 6), *bez((20, 6), (34, 26), (56, 24)), *bez((56, 24), (74, 22), (80, 4)), (90, 8), *bez((90, 8), (84, 36), (62, 40)), (38, 40), *bez((38, 40), (16, 36), (10, 8)))
s.poly((42, 48), (58, 48), (58, 64), (76, 64), (50, 90), (24, 64), (42, 64)).line((18, 95), (82, 95), w=8).save('I_Dismount')
s = Pen(); s.poly((50, 96), (22, 48), (78, 48)).disc(50, 36, 30).disc(50, 36, 12, 0).save('I_Pin')
s = Pen(); s.ring(50, 50, 38, 5).disc(50, 50, 5).line((50, 6), (50, 24), w=5).line((50, 76), (50, 94), w=5).line((6, 50), (24, 50), w=5).line((76, 50), (94, 50), w=5).save('I_Target')
s = Pen(); s.poly((16, 88), (16, 74), (58, 32), (72, 46), (30, 88)).poly((63, 27), (74, 16), (88, 30), (77, 41)).save('I_Craft')
s = Pen(); s.rect(30, 6, 70, 14, 3).rect(30, 86, 70, 94, 3).poly((34, 16), (66, 16), (54, 50), (66, 84), (34, 84), (46, 50)).save('I_Wait')


# --- цветные значки предметов, для которых в комплекте нет модели
def colour(name, shapes, size=160):
    im = Image.new('RGBA', (size * 4, size * 4), (0, 0, 0, 0)); d = ImageDraw.Draw(im); k = size * 4 / 100
    for pts, c in shapes: d.polygon([(x * k, y * k) for x, y in pts], fill=c + (255,))
    im.resize((size, size), Image.LANCZOS).save(f'{OUT}/{name}.png')


def ingot(x, y, base):
    t, f, s = [tuple(min(255, int(c * m)) for c in base) for m in (1.28, 1.0, .68)]
    return [([(x + 8, y), (x + 40, y - 8), (x + 52, y), (x + 18, y + 9)], t), ([(x + 18, y + 9), (x + 52, y), (x + 58, y + 14), (x + 20, y + 25)], f), ([(x + 8, y), (x + 18, y + 9), (x + 20, y + 25), (x + 2, y + 13)], s)]


iron = (126, 138, 148)
colour('Item_Iron', ingot(6, 58, iron) + ingot(40, 62, iron) + ingot(23, 38, iron))


def coin(x, y):
    top = [(x + 17 * math.cos(math.radians(a)), y + 8.5 * math.sin(math.radians(a))) for a in range(0, 360, 36)]
    side = [(px, py + 6) for px, py in top]
    half = [p for p, a in zip(top, range(0, 360, 36)) if a <= 180]
    return [(side, (150, 98, 34)), (half + [(px, py + 6) for px, py in reversed(half)], (176, 118, 42)), (top, (226, 172, 74)), ([(x + (px - x) * .62, y + (py - y) * .62) for px, py in top], (243, 200, 106))]


colour('Item_Gold', sum((coin(*c) for c in ((30, 72), (64, 76), (32, 61), (65, 65), (48, 52), (31, 50), (49, 41))), []))
linen, fold, dark = (226, 214, 188), (196, 180, 150), (160, 142, 112)
colour('Item_Bandage', [([(14, 44), (30, 26), (62, 22), (80, 36), (80, 66), (62, 78), (30, 76), (14, 62)], linen), ([(14, 44), (30, 50), (30, 76), (14, 62)], dark), ([(30, 50), (62, 46), (80, 36), (80, 66), (62, 78), (30, 76)], fold),
                        ([(30, 50), (62, 46), (62, 54), (30, 58)], linen), ([(30, 66), (62, 62), (80, 53), (80, 60), (62, 70), (30, 73)], linen), ([(80, 52), (94, 60), (92, 82), (74, 84), (66, 76), (80, 66)], linen), ([(66, 76), (74, 84), (92, 82), (90, 88), (72, 90), (60, 80)], dark),
                        ([(38, 32), (56, 30), (64, 36), (46, 40)], fold)])



def turn(pts, a, cx=50, cy=50):
    c, t = math.cos(math.radians(a)), math.sin(math.radians(a))
    return [(cx + (x - cx) * c - (y - cy) * t, cy + (x - cx) * t + (y - cy) * c) for x, y in pts]


def round_(cx, cy, rx, ry=None, n=28, a0=0, a1=360):
    ry = ry or rx
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / n)), cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def mix(c, m): return tuple(max(0, min(255, int(v * m))) for v in c)


# Мечи: клинок с долом, светлая и тёмная грани. Рыцарский шире, с золотой гардой и камнем в навершии.
def sword(name, steel, guard, grip, wide, gem=None):
    w = wide
    parts = [([(50 - w, 14), (50, 2), (50, 68), (50 - w, 68)], mix(steel, 1.18)), ([(50, 2), (50 + w, 14), (50 + w, 68), (50, 68)], mix(steel, .78)),
             ([(50 - w * .28, 16), (50 + w * .28, 16), (50 + w * .2, 58), (50 - w * .2, 58)], mix(steel, .92)),
             ([(28, 66), (72, 66), (76, 70), (72, 75), (28, 75), (24, 70)], guard), ([(28, 66), (72, 66), (74, 68), (26, 68)], mix(guard, 1.3)), ([(26, 73), (74, 73), (72, 75), (28, 75)], mix(guard, .65)),
             ([(46, 75), (54, 75), (53.5, 91), (46.5, 91)], grip), ([(50, 75), (54, 75), (53.5, 91), (50, 91)], mix(grip, .7))]
    for y in (78, 82, 86): parts.append(([(46, y), (54, y + 1.4), (54, y + 2.6), (46, y + 1.2)], mix(grip, 1.5)))
    parts += [(round_(50, 94, 5.6), guard), (round_(49, 93, 3.4), mix(guard, 1.3))]
    if gem: parts += [(round_(50, 94, 3), gem), (round_(49.2, 93.2, 1.2), mix(gem, 1.6)), ([(47, 70.5), (50, 67.5), (53, 70.5), (50, 73.5)], gem)]
    colour(name, [(turn(p, 45), c) for p, c in parts])


sword('Item_SteelSword', (176, 188, 198), (112, 104, 96), (104, 66, 40), 5.4)
sword('Item_KnightSword', (204, 216, 226), (214, 164, 66), (88, 34, 32), 7, (196, 44, 48))

# Окованный щит: доски, железный обод, умбон и заклёпки.
rim_ = [(12, 14), (50, 6), (88, 14), (86, 56), (70, 82), (50, 95), (30, 82), (14, 56)]
face_ = [(18, 19), (50, 12), (82, 19), (80, 54), (66, 77), (50, 88), (34, 77), (20, 54)]
colour('Item_IronShield', [(rim_, (92, 102, 112)), ([(x + (50 - x) * .02, y + (50 - y) * .02 - 1) for x, y in rim_], (136, 148, 158)), (face_, (132, 84, 48)),
                           ([(34, 15.5), (50, 12), (50, 88), (34, 77)], (150, 98, 56)), ([(66, 15.5), (82, 19), (80, 54), (66, 77)], (108, 68, 40)),
                           ([(44, 13), (56, 13), (56, 84), (50, 88), (44, 84)], (122, 134, 144)), ([(19, 40), (81, 40), (80.4, 51), (19.6, 51)], (122, 134, 144)), ([(50, 13), (56, 13), (56, 84), (50, 88)], (96, 106, 116)),
                           (round_(50, 45, 14), (92, 102, 112)), (round_(49, 44, 12.5), (158, 170, 180)), (round_(46, 40, 5), (208, 216, 222))]
       + [(round_(x, y, 1.9), (206, 214, 220)) for x, y in ((26, 45), (74, 45), (50, 20), (50, 76), (22, 24), (78, 24), (34, 72), (66, 72))])


# Доспехи одного покроя: стёганка с ромбами, кольчуга рядами колец, латы с золотой каймой.
TORSO = [(30, 12), (40, 16), (50, 19), (60, 16), (70, 12), (92, 26), (86, 50), (74, 46), (75, 92), (25, 92), (26, 46), (14, 50), (8, 26)]


def garment(name, base, extra):
    colour(name, [(TORSO, mix(base, .62)), ([(x + (50 - x) * .035, y + (52 - y) * .03) for x, y in TORSO], base), ([(50, 20), (60, 17), (69, 14), (89, 27), (84, 47), (73, 43), (73, 90), (50, 90)], mix(base, .84))] + extra
           + [([(40, 15), (50, 18.5), (60, 15), (56, 25), (50, 28), (44, 25)], mix(base, .4))])


cloth_ = (186, 158, 112)
garment('Item_Gambeson', cloth_, [([(x, y), (x + 5, y + 5), (x, y + 10), (x - 5, y + 5)], mix(cloth_, 1.16 if x < 50 else .98)) for y in range(30, 84, 11) for x in range(32, 72, 12)]
        + [([(25, 60), (75, 60), (75, 66), (25, 66)], (92, 58, 36)), ([(46, 58), (54, 58), (54, 68), (46, 68)], (208, 168, 84))])
mail_ = (138, 148, 158)
garment('Item_Mail', mail_, [(round_(x + (3 if (y // 6) % 2 else 0), y, 2.7, 2.1, 10), mix(mail_, 1.3 if x < 50 else 1.05)) for y in range(30, 90, 6) for x in range(29, 72, 6)]
        + [(round_(x + (3 if (y // 6) % 2 else 0), y + .5, 1.5, 1.1, 8), mix(mail_, .55)) for y in range(30, 90, 6) for x in range(29, 72, 6)]
        + [([(25, 62), (75, 62), (75, 67), (25, 67)], (84, 54, 36))])
steel_, gold_ = (184, 196, 206), (222, 172, 74)
garment('Item_Plate', (112, 118, 126), [([(28, 24), (50, 30), (50, 66), (30, 60)], mix(steel_, 1.12)), ([(72, 24), (50, 30), (50, 66), (70, 60)], mix(steel_, .8)), ([(48.6, 30), (51.4, 30), (51.4, 66), (48.6, 66)], gold_),
        ([(8, 25), (30, 13), (35, 30), (22, 42), (11, 40)], mix(steel_, 1.05)), ([(92, 25), (70, 13), (65, 30), (78, 42), (89, 40)], mix(steel_, .74)), ([(11, 40), (22, 42), (35, 30), (36, 33), (23, 46), (11, 44)], gold_), ([(89, 40), (78, 42), (65, 30), (64, 33), (77, 46), (89, 44)], mix(gold_, .8))]
        + [([(27, y), (73, y), (74, y + 8), (26, y + 8)], mix(steel_, .98 - i * .1)) for i, y in enumerate((64, 73, 82))] + [([(26, y + 7), (74, y + 7), (74, y + 8.6), (26, y + 8.6)], (70, 76, 84)) for y in (64, 73, 82)])

# Похлёбка: миска, пар, кусочки.
bowl_ = (124, 78, 44)
colour('Item_Stew', [([(8, 48), *round_(50, 50, 42, 40, a0=0, a1=180)[::-1][:1], *round_(50, 48, 42, 42, a0=180, a1=0), (92, 48)], bowl_), (round_(50, 48, 42, 13), mix(bowl_, 1.35)), (round_(50, 49, 36, 10), (172, 92, 36)), (round_(46, 47, 26, 6), (196, 116, 48)),
                     (round_(34, 48, 6, 3.4), (222, 150, 58)), (round_(58, 45, 6.5, 3.6), (222, 200, 128)), (round_(68, 51, 5, 3), (222, 128, 48)), (round_(47, 53, 5, 2.6), (106, 142, 58)), (round_(24, 50, 4, 2.2), (106, 142, 58)),
                     ([(36, 88), (64, 88), (60, 93), (40, 93)], mix(bowl_, .6)), ([(14, 60), (20, 72), (30, 82), (24, 68)], mix(bowl_, 1.4))]
       + [(bez((x, 34), (x - 9, 24), (x, 16)) + bez((x, 16), (x + 7, 9), (x + 2, 2)) + bez((x + 5, 3), (x + 12, 11), (x + 4, 18)) + bez((x + 4, 18), (x - 4, 25), (x + 3, 34)), (228, 224, 214)) for x in (34, 52, 70)])
# Паёк: узелок с хлебом и вяленым мясом.
sack_ = (188, 160, 116)
colour('Item_Ration', [(round_(34, 34, 24, 15), (150, 92, 44)), (round_(33, 31, 21, 11), (196, 132, 68)), ([(22, 28), (28, 24), (32, 34), (27, 37)], (226, 172, 104)), ([(36, 25), (42, 23), (45, 33), (40, 35)], (226, 172, 104)),
                       ([(56, 16), (72, 12), (84, 26), (82, 44), (66, 46), (58, 32)], (134, 52, 42)), ([(62, 20), (70, 17), (78, 28), (77, 38), (68, 38)], (176, 82, 64)),
                       ([(12, 48), (28, 42), (50, 46), (74, 41), (90, 50), (94, 74), (80, 92), (22, 93), (6, 76)], sack_), ([(50, 46), (74, 41), (90, 50), (94, 74), (80, 92), (54, 92.6)], mix(sack_, .82)),
                       ([(12, 48), (28, 42), (50, 46), (74, 41), (90, 50), (72, 56), (50, 52), (30, 56)], mix(sack_, 1.16)), ([(6, 68), (94, 64), (94, 70), (6, 74)], (112, 70, 42)), ([(44, 62), (56, 61.5), (57, 76), (45, 77)], (112, 70, 42)), ([(46.5, 65), (54, 64.6), (54.6, 73), (47, 73.6)], (206, 170, 92))])


# Зелья: одна склянка, цвет и форма говорят, какое.
def potion(name, liquid, flat=False):
    glass = (196, 214, 214)
    body = round_(50, 64, 33 if not flat else 30, 30) if not flat else [(28, 36), (72, 36), (84, 88), (78, 94), (22, 94), (16, 88)]
    inner = round_(50, 65, 29, 26) if not flat else [(29, 48), (71, 48), (79, 86), (75, 90), (25, 90), (21, 86)]
    top = round_(50, 52, 25, 6) if not flat else [(29, 46), (71, 46), (73, 53), (27, 53)]
    colour(name, [([(41, 18), (59, 18), (60, 42), (40, 42)], mix(glass, .82)), (body, mix(glass, .78)), (inner, liquid), ([p for p in inner if p[0] >= 50] + [(50, inner[0][1])], mix(liquid, .76)), (top, mix(liquid, 1.35)),
                  ([(43, 6), (57, 6), (58, 20), (42, 20)], (150, 104, 62)), ([(50, 6), (57, 6), (58, 20), (50, 20)], (118, 78, 46)), ([(38, 18), (62, 18), (62, 24), (38, 24)], mix(glass, 1.12)),
                  ([(28, 56), (33, 48), (36, 50), (31, 60), (30, 74), (26, 68)], (246, 250, 250)), (round_(60, 74, 3.2), mix(liquid, 1.5)), (round_(52, 81, 2.2), mix(liquid, 1.5)), (round_(63, 63, 1.9), mix(liquid, 1.5)),
                  ([(39, 30), (61, 30), (61, 34), (39, 34)], (164, 128, 82))])


potion('Item_HealPotion', (186, 38, 44))
potion('Item_VigorPotion', (62, 152, 74))
potion('Item_WrathPotion', (214, 110, 30), True)
potion('Item_StonePotion', (96, 118, 156), True)
# Ремонтный набор: доска, молоток и гвозди.
colour('Item_RepairKit', [([(8, 62), (78, 44), (90, 56), (20, 76)], (190, 136, 78)), ([(20, 76), (90, 56), (90, 66), (20, 87)], (134, 88, 48)), ([(8, 62), (20, 76), (20, 87), (8, 73)], (112, 72, 40)), ([(18, 64), (74, 50), (76, 52), (20, 67)], (166, 114, 62)),
                         *[(turn(p, -38, 52, 44), c) for p, c in (([(48, 26), (56, 26), (57, 88), (47, 88)], (120, 74, 42)), ([(52, 26), (56, 26), (57, 88), (52, 88)], (92, 56, 32)), ([(30, 10), (70, 10), (74, 14), (74, 24), (70, 28), (30, 28), (26, 24), (26, 14)], (122, 134, 144)), ([(30, 10), (70, 10), (74, 14), (26, 14)], (180, 190, 198)), ([(26, 22), (74, 22), (70, 28), (30, 28)], (84, 94, 104)))],
                         ([(76, 72), (86, 70), (88, 73), (83, 75), (87, 94), (84, 95), (80, 76), (76, 76)], (168, 178, 186)), ([(60, 78), (70, 76), (72, 79), (67, 81), (71, 98), (68, 99), (64, 82), (60, 82)], (146, 156, 164))])


# --- рамки (девять частей) и круглые кнопки
def sdf_round(size, r, inset=0.0):
    im = Image.new('L', (size * 4, size * 4), 0)
    ImageDraw.Draw(im).rounded_rectangle([inset * 4, inset * 4, (size - inset) * 4 - 1, (size - inset) * 4 - 1], max(0, (r - inset)) * 4, fill=255)
    return im.resize((size, size), Image.LANCZOS)


def framed(name, size, r, border, rim, fill, shade=0):
    out, inner = sdf_round(size, r), sdf_round(size, r, border)
    im = Image.composite(Image.new('RGBA', (size, size), fill), Image.new('RGBA', (size, size), rim), inner)
    im.putalpha(ImageChops.multiply(im.getchannel('A'), out))
    im.save(f'{OUT}/{name}.png')


bronze = (150, 116, 70, 255)
framed('P_Panel', 48, 9, 2, bronze, (27, 22, 19, 240))
framed('P_Slot', 32, 5, 1.5, (112, 92, 66, 255), (44, 37, 31, 235))
framed('P_Button', 40, 7, 2, (176, 136, 82, 255), (74, 56, 40, 250))
framed('P_White', 32, 5, 0, W, W)
framed('P_Focus', 32, 5, 2.5, W, (255, 255, 255, 0))


def circle(name, size, rim, fill, border):
    q = 4; im = Image.new('RGBA', (size * q, size * q), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    d.ellipse((q, q, size * q - q, size * q - q), fill=rim); b = border * q
    if fill[3]:
        d.ellipse((q + b, q + b, size * q - q - b, size * q - q - b), fill=fill)
    else:
        hole = Image.new('L', im.size, 255); ImageDraw.Draw(hole).ellipse((q + b, q + b, size * q - q - b, size * q - q - b), fill=0); im.putalpha(ImageChops.multiply(im.getchannel('A'), hole))
    im.resize((size, size), Image.LANCZOS).save(f'{OUT}/{name}.png')


circle('C_Button', 128, (178, 140, 88, 225), (30, 24, 20, 170), 3)
circle('C_Ring', 128, W, (0, 0, 0, 0), 5)
circle('C_Disc', 128, W, W, 0)
g = Image.new('L', (128, 128))
g.putdata([int(255 * max(0, 1 - math.hypot(x - 63.5, y - 63.5) / 63.5) ** 1.8) for y in range(128) for x in range(128)])
im = Image.new('RGBA', g.size, (255, 255, 255, 0)); im.putalpha(g); im.save(f'{OUT}/C_Glow.png')
v = Image.new('L', (128, 128))
v.putdata([int(255 * min(1, max(0, (math.hypot((x - 63.5) / 63.5, (y - 63.5) / 63.5) - .72) / .7)) ** 1.5) for y in range(128) for x in range(128)])
im = Image.new('RGBA', v.size, (255, 255, 255, 0)); im.putalpha(v); im.save(f'{OUT}/C_Vignette.png')


# --- упаковка полками: высокие раньше, между соседями зазор 2 пикселя
BORDER = {'P_Panel': 14, 'P_Slot': 9, 'P_Button': 12, 'P_White': 9, 'P_Focus': 9}
SIZE, TALL, PAD = 1024, 2048, 2
items = []
for folder in (OUT, SHOTS):
    for f in sorted(os.listdir(folder)):
        if not f.endswith('.png'):
            continue
        im = Image.open(os.path.join(folder, f)).convert('RGBA')
        if im.width == 160:
            im = im.resize((128, 128), Image.LANCZOS)
        items.append((f[:-4], im))
if len({n for n, _ in items}) != len(items):
    raise SystemExit('Повтор имени в атласе')
items.sort(key=lambda t: (-t[1].height, t[0]))
atlas = Image.new('RGBA', (SIZE, TALL), (255, 255, 255, 0))
x = y = PAD
shelf = 0
rows = []
for name, im in items:
    if x + im.width + PAD > SIZE:
        x, y, shelf = PAD, y + shelf + PAD, 0
    if y + im.height + PAD > TALL:
        raise SystemExit('Атлас переполнен')
    atlas.paste(im, (x, y))
    # Unity считает строки текстуры снизу
    rows.append(f'{name},{x},{TALL - y - im.height},{im.width},{im.height},{BORDER.get(name, 0)}')
    x += im.width + PAD
    shelf = max(shelf, im.height)
atlas.save(f'{TARGET}/UI_Atlas.png', optimize=True)
with open(f'{TARGET}/UI_Atlas.csv', 'w', encoding='utf-8', newline='\n') as f:
    f.write('name,x,y,w,h,border\n' + '\n'.join(sorted(rows)) + '\n')
print('атлас интерфейса:', len(rows), 'спрайтов, занято строк', y + shelf)
