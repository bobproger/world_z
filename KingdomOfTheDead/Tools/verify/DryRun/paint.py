"""Картинка раскладки из описаний, которые пишет обход экранов (Screens.cs). Это не снимок игры: фон условный.

Запуск: python paint.py <папка views> [доля размера, по умолчанию 0.5] [часть имени]
"""
import json, os, sys
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..', 'Assets', 'Kingdom'))
FOLDER, K = sys.argv[1], float(sys.argv[2]) if len(sys.argv) > 2 else 0.5
ONLY = sys.argv[3] if len(sys.argv) > 3 else ''
ATLAS = Image.open(f'{ROOT}/UI/UI_Atlas.png').convert('RGBA')
SPRITES = {}
for row in open(f'{ROOT}/UI/UI_Atlas.csv', encoding='utf-8').read().split('\n')[1:]:
    if row.strip():
        n, x, y, w, h, b = row.strip().split(',')
        x, y, w, h = int(x), int(y), int(w), int(h)
        SPRITES[n] = (ATLAS.crop((x, ATLAS.height - y - h, x + w, ATLAS.height - y)), int(float(b)))
FONTS = {}


def font(bold, px):
    key = bold, max(4, round(px))
    if key not in FONTS:
        FONTS[key] = ImageFont.truetype(f'{ROOT}/Fonts/Lora-{"Bold" if bold else "Regular"}.ttf', key[1])
    return FONTS[key]


def tint(im, c):
    bands = im.split()
    return Image.merge('RGBA', [b.point(lambda v, k=k: min(255, round(v * k))) for b, k in zip(bands, c)])


def sliced(im, border, w, h, unit):
    """Девять частей: углы не тянутся, как у Image.Type.Sliced."""
    out = Image.new('RGBA', (w, h))
    e = min(round(border * unit), w // 2, h // 2)
    xs, ys = (0, border, im.width - border, im.width), (0, border, im.height - border, im.height)
    xd, yd = (0, e, w - e, w), (0, e, h - e, h)
    for i in range(3):
        for j in range(3):
            tw, th = xd[i + 1] - xd[i], yd[j + 1] - yd[j]
            if tw > 0 and th > 0 and xs[i + 1] > xs[i] and ys[j + 1] > ys[j]:
                out.paste(im.crop((xs[i], ys[j], xs[i + 1], ys[j + 1])).resize((tw, th), Image.BILINEAR), (xd[i], yd[j]))
    return out


def paint(path):
    d = json.load(open(path, encoding='utf-8'))
    W, H = round(d['width'] * K), round(d['height'] * K)
    top, low = ((28, 34, 52), (18, 22, 20)) if d['dark'] else ((176, 190, 196), (74, 88, 54))
    page = Image.new('RGBA', (1, H))
    for y in range(H):
        t = min(1, max(0, (y / H - 0.3) / 0.25))
        page.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, low)) + (255,))
    page = page.resize((W, H))
    for it in d['items']:
        cx, cy, w, h, turn = it['box']
        cx, cy, w, h = cx * K, H - cy * K, w * K, h * K
        layer = Image.new('RGBA', (W, H))
        if it['kind'] in ('image', 'raw'):
            if w < 1 or h < 1 or it['color'][3] < 0.004:
                continue
            if it['kind'] == 'raw':
                im = Image.frombytes('RGBA', (it['w'], it['h']), open(os.path.join(os.path.dirname(path), it['name']), 'rb').read()).transpose(Image.FLIP_TOP_BOTTOM).resize((round(w), round(h)), Image.BILINEAR)
            else:
                src, border = SPRITES[it['name']]
                if it['sliced']:
                    im = sliced(src, border, max(1, round(w)), max(1, round(h)), d['unit'] * K)
                else:
                    if it['fit']:
                        s = min(w / src.width, h / src.height)
                        w, h = src.width * s, src.height * s
                    im = src.resize((max(1, round(w)), max(1, round(h))), Image.BILINEAR)
            c = it['color']
            if it.get('dim'):
                c = [c[0] * .55, c[1] * .55, c[2] * .55, c[3] * .7]
            im = tint(im, c)
            if abs(turn) > 0.5:
                im = im.rotate(turn, Image.BICUBIC, expand=True)
            layer.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)))
        else:
            px, f = it['size'] * K, font(it['bold'], it['size'] * K)
            draw = ImageDraw.Draw(layer)
            step, high = px * it['line'], px * it['first'] + px * it['line'] * (len(it['lines']) - 1)
            col, row = it['align'] % 3, it['align'] // 3
            y = cy - h / 2 if row == 0 else cy - high / 2 if row == 1 else cy + h / 2 - high
            up, down = f.getmetrics()
            for text in it['lines']:
                text = text.replace('<b>', '').replace('</b>', '').rstrip()
                wide = draw.textlength(text, font=f)
                x = cx - w / 2 if col == 0 else cx - wide / 2 if col == 1 else cx + w / 2 - wide
                if it['shadow']:
                    draw.text((x + 2 * K, y + 2 * K), text, font=f, fill=(0, 0, 0, round(204 * it['color'][3])))
                draw.text((x, y), text, font=f, fill=tuple(round(255 * v) for v in it['color']))
                y += step
        x, y, w, h = (v * K for v in it['cut'])
        box = (round(x), round(H - y - h), round(x + w), round(H - y))
        if box != (0, 0, W, H):
            cut = Image.new('RGBA', (W, H))
            cut.paste(layer.crop(box), box[:2])
            layer = cut
        page = Image.alpha_composite(page, layer)
    ImageDraw.Draw(page).text((6, H - 15), 'раскладка по описанию, не снимок Unity', font=font(False, 11), fill=(255, 255, 255, 150))
    page.convert('RGB').save(path[:-5] + '.png')


for name in sorted(os.listdir(FOLDER)):
    if name.endswith('.json') and ONLY in name:
        paint(os.path.join(FOLDER, name))
