"""Графика интерфейса: белые маски с альфой, цвет задаёт игра. Рисуется с 8-кратным запасом и уменьшается."""
import json, math, os, sys
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'textures'); S = 8; N = 128


def canvas(n=N): im = Image.new('L', (n * S, n * S), 0); return im, ImageDraw.Draw(im)
def P(*xy): return [v * S for v in xy]


def done(im, name, n=N):
    a = im.resize((n, n), Image.LANCZOS); w = Image.new('L', (n, n), 255); Image.merge('RGBA', (w, w, w, a)).save(os.path.join(OUT, f'ui_{name}.png')); return name


def arc(d, c, r, a0, a1, w): d.arc(P(c[0] - r, c[1] - r, c[0] + r, c[1] + r), a0, a1, 255, int(w * S))
def disc(d, x, y, r, f=255): d.ellipse(P(x - r, y - r, x + r, y + r), f)
def poly(d, pts, f=255): d.polygon([(x * S, y * S) for x, y in pts], f)


def line(d, pts, w):
    d.line([(x * S, y * S) for x, y in pts], 255, int(w * S), joint='curve')
    for x, y in (pts[0], pts[-1]): disc(d, x, y, w / 2)


names = []
im, d = canvas(); d.rounded_rectangle(P(0, 0, 128, 128), 40 * S, 255); names.append(done(im, 'round'))
im, d = canvas(); d.rounded_rectangle(P(0, 0, 128, 128), 40 * S, 255); d.rounded_rectangle(P(5, 5, 123, 123), 35 * S, 0); names.append(done(im, 'frame'))
im, d = canvas(); d.rounded_rectangle(P(28, 28, 100, 100), 24 * S, 255); names.append(done(im.filter(ImageFilter.GaussianBlur(11 * S)), 'shadow'))
im, d = canvas(); disc(d, 64, 64, 63); names.append(done(im, 'disc'))
im, d = canvas(); disc(d, 64, 64, 63); disc(d, 64, 64, 57, 0); names.append(done(im, 'ring'))
im, d = canvas(); d.rounded_rectangle(P(36, 26, 56, 102), 5 * S, 255); d.rounded_rectangle(P(72, 26, 92, 102), 5 * S, 255); names.append(done(im, 'pause'))
im, d = canvas(); poly(d, [(40, 24), (104, 64), (40, 104)]); names.append(done(im, 'play'))
im, d = canvas(); line(d, [(80, 26), (42, 64), (80, 102)], 15); names.append(done(im, 'left'))
im, d = canvas(); line(d, [(48, 26), (86, 64), (48, 102)], 15); names.append(done(im, 'right'))
# камера
im, d = canvas(); d.rounded_rectangle(P(14, 40, 88, 94), 11 * S, 255); poly(d, [(92, 62), (114, 46), (114, 88), (92, 72)]); disc(d, 51, 67, 15, 0); disc(d, 51, 67, 8); names.append(done(im, 'camera'))
# руль
im, d = canvas(); arc(d, (64, 64), 52, 0, 360, 13); disc(d, 64, 66, 14); line(d, [(18, 58), (110, 58)], 11); line(d, [(64, 66), (64, 108)], 13); names.append(done(im, 'wheel'))
# педали: газ - высокая, тормоз - широкая
im, d = canvas(); d.rounded_rectangle(P(42, 14, 86, 114), 13 * S, 255)
for y in (32, 50, 68, 86): d.rounded_rectangle(P(52, y, 76, y + 8), 4 * S, 0)
names.append(done(im, 'gas'))
im, d = canvas(); d.rounded_rectangle(P(16, 34, 112, 92), 14 * S, 255)
for x in (32, 50, 68, 86): d.rounded_rectangle(P(x, 46, x + 9, 80), 4 * S, 0)
names.append(done(im, 'brake'))
# шестерня
im, d = canvas(); c = 64
for i in range(8):
    a = i * math.pi / 4; u = (math.cos(a), math.sin(a)); v = (-u[1], u[0]); poly(d, [(c + u[0] * r + v[0] * k, c + u[1] * r + v[1] * k) for r, k in ((30, 13), (54, 9), (54, -9), (30, -13))])
disc(d, c, c, 38); disc(d, c, c, 16, 0); names.append(done(im, 'gear'))
# повтор
im, d = canvas(); arc(d, (64, 66), 40, -50, 230, 13); poly(d, [(78, 8), (110, 38), (68, 52)]); names.append(done(im, 'again'))
im, d = canvas(); poly(d, [(64, 16), (114, 62), (100, 62), (100, 108), (28, 108), (28, 62), (14, 62)]); d.rectangle(P(54, 74, 74, 108), 0); names.append(done(im, 'home'))
# машина сверху (прочность)
im, d = canvas(); d.rounded_rectangle(P(38, 8, 90, 120), 20 * S, 255); d.rounded_rectangle(P(45, 36, 83, 54), 6 * S, 0); d.rounded_rectangle(P(47, 88, 81, 100), 5 * S, 0); d.rounded_rectangle(P(28, 40, 36, 48), 3 * S, 255); d.rounded_rectangle(P(92, 40, 100, 48), 3 * S, 255); names.append(done(im, 'car'))
# шашечки: бесшовная полоса 4 x 2 клетки
im = Image.new('L', (256, 128), 0); d = ImageDraw.Draw(im)
for x in range(4):
    for y in range(2):
        if (x + y) % 2 == 0: d.rectangle([x * 64, y * 64, x * 64 + 63, y * 64 + 63], 255)
w = Image.new('L', im.size, 255); Image.merge('RGBA', (w, w, w, im)).save(os.path.join(OUT, 'ui_checker.png')); names.append('checker')
# затемнение от края: горизонтальный и вертикальный градиент для подложек текста
g = Image.linear_gradient('L'); im = g.resize((8, 256)); w = Image.new('L', im.size, 255); Image.merge('RGBA', (w, w, w, im)).save(os.path.join(OUT, 'ui_fade.png')); names.append('fade')

man = os.path.join(HERE, '..', 'manifest.json'); data = json.load(open(man)); new = [dict(Source=f'textures/ui_{n}.png', Asset=f'Game/UI/{n}', Kind='ui') for n in names]
new += [dict(Source=f'fonts/{f}.ttf', Asset=f'Game/UI/{f}', Kind='font') for f in ('Play-Bold', 'Manrope-SemiBold')]
keep = {e['Asset'] for e in new}; data = [e for e in data if e['Asset'] not in keep] + new
open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n'); print(len(names), 'картинок')
sheet = Image.new('RGB', (128 * 7, 128 * 3), (60, 66, 74))
for i, n in enumerate(names):
    im = Image.open(os.path.join(OUT, f'ui_{n}.png')).resize((120, 120)); sheet.paste(im, (i % 7 * 128 + 4, i // 7 * 128 + 4), im)
if len(sys.argv) > 1: sheet.save(sys.argv[1])
