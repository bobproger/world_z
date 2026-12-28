"""Значок приложения: вид сверху, машина игрока прошла змейкой между двумя другими. Запуск: icon.py [превью.png]"""
import json, os, sys
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__)); N, K = 512, 4; S = N * K
YELLOW, ROAD, ROAD2, LINE = (255, 196, 20), (34, 38, 44), (24, 27, 32), (232, 236, 240)


def p(*xy): return [(x * S, y * S) for x, y in xy]


def car(im, cx, cy, w, h, body, glass, angle=0):
    """Машина сверху, капот вверх: кузов, лобовое и заднее стекло, крыша, фары."""
    t = Image.new('RGBA', (S, S), (0, 0, 0, 0)); d = ImageDraw.Draw(t); X = lambda x: (cx + x * w) * S; Y = lambda y: (cy + y * h) * S
    d.polygon([(X(a), Y(b)) for a, b in [(-.36, -.5), (.36, -.5), (.47, -.44), (.5, -.30), (.5, .40), (.45, .49), (.36, .5), (-.36, .5), (-.45, .49), (-.5, .40), (-.5, -.30), (-.47, -.44)]], body)
    d.polygon([(X(a), Y(b)) for a, b in [(-.40, -.20), (0, -.235), (.40, -.20), (.33, -.05), (-.33, -.05)]], glass)
    d.polygon([(X(a), Y(b)) for a, b in [(-.33, .27), (.33, .27), (.39, .38), (-.39, .38)]], glass)
    for s in (-1, 1): d.polygon([(X(s * a), Y(b)) for a, b in [(.42, -.16), (.42, .33), (.355, .24), (.355, -.03)]], glass)
    return t.rotate(angle, Image.BICUBIC, center=(cx * S, cy * S))


def main():
    im = Image.new('RGB', (S, S), ROAD); d = ImageDraw.Draw(im)
    # две полосы и крупные машины: рисунок читается и в 48 пикселях
    d.rectangle(p((0, 0), (.5, 1)), ROAD2)
    for y in (-.13, .27, .67): d.rounded_rectangle(p((.484, y), (.516, y + .25)), .016 * S, LINE)
    # след: клетчатая лента такси по змейке
    t = np.linspace(0, 1, 160); y = 1.14 - t * .70; x = .76 - .50 * (0.5 - 0.5 * np.cos(np.clip((1.10 - y) / .62, 0, 1) * np.pi))
    q = np.stack([x, y], 1); g = np.gradient(q, axis=0); n = np.stack([-g[:, 1], g[:, 0]], 1) / np.linalg.norm(g, axis=1)[:, None]; W = .105; L = [q + n * W, q - n * W]
    d.polygon([tuple(v * S) for v in np.concatenate([L[0], L[1][::-1]])], YELLOW)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]); cell = W
    for k in range(int(s[-1] / cell)):
        for side in (0, 1):
            if (k + side) % 2: continue
            u = np.linspace(k * cell, (k + 1) * cell, 9); c = np.stack([np.interp(u, s, q[:, i]) for i in (0, 1)], 1); m = np.stack([np.interp(u, s, n[:, i]) for i in (0, 1)], 1); o = (side - 1) * W
            d.polygon([tuple(v * S) for v in np.concatenate([c + m * o, (c + m * (o + W))[::-1]])], (20, 22, 26))
    im = im.convert('RGBA'); cars = [car(im, .765, .25, .33, .66, (158, 166, 176), (44, 50, 58)), car(im, .255, .41, .36, .70, YELLOW, (22, 24, 28), 7)]
    for c in cars:
        a = c.getchannel('A').filter(ImageFilter.GaussianBlur(S * .018)).point(lambda v: v * .75)
        im = Image.composite(Image.new('RGBA', im.size, (8, 9, 11, 255)), im, ImageChops.offset(a, int(S * .008), int(S * .014))); im.alpha_composite(c)
    out = im.convert('RGB').resize((N, N), Image.LANCZOS); out.save(os.path.join(HERE, '..', 'textures', 'app_icon.png'))
    man = os.path.join(HERE, '..', 'manifest.json'); data = [e for e in json.load(open(man)) if e['Asset'] != 'Game/UI/AppIcon'] + [dict(Source='textures/app_icon.png', Asset='Game/UI/AppIcon', Kind='ui')]
    open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')
    if len(sys.argv) > 1:
        sheet = Image.new('RGB', (860, 540), (236, 238, 240)); x = 14
        for s in (512, 192, 96, 48): sheet.paste(out.resize((s, s), Image.LANCZOS), (x, 14)); x += s + 8
        sheet.save(sys.argv[1])


if __name__ == '__main__': main()
