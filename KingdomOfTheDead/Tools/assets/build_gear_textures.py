"""Вид доспехов на герое: та же модель, другая раскраска. Маска частей тела — hero_mask.py (Blender), 1024×1024.
python build_gear_textures.py <Kingdom> <маска.npy>"""
import sys, numpy as np
from PIL import Image, ImageFilter
K, mask = sys.argv[1], np.load(sys.argv[2])
T = K + '/Characters/Hero/Textures/'
O = K + '/Resources/KingdomLook/'
N = 1024
src = np.asarray(Image.open(T + 'Hero_BaseColor.jpg').convert('RGB').resize((N, N), Image.LANCZOS), np.float32) / 255
metal = np.asarray(Image.open(T + 'Hero_MetallicSmoothness.png').resize((N, N), Image.LANCZOS), np.float32) / 255
r, g, b = src[..., 0], src[..., 1], src[..., 2]
lum = src @ np.array([.3, .59, .11], np.float32)
sat = (src.max(-1) - src.min(-1)) / (src.max(-1) + 1e-4)
red = (r > 1.75 * g) & (r > .2)
skin = (r > .5) & (sat > .42)
own = metal[..., 0] > .35
body = np.isin(mask, (4, 5, 6)) & ~red & ~skin

def soft(m, s=1.2): return np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(s)), np.float32)[..., None] / 255
def mix(a, c, m): return a * (1 - m) + c * m
def save(a, name): Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).save(O + name, optimize=True)
y, x = np.mgrid[0:N, 0:N].astype(np.float32)
# Местная светотень рисунка остаётся, меняется только материал.
shade = lum / (np.asarray(Image.fromarray((lum * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(28)), np.float32) / 255 + .06)
shade = np.clip(shade, .45, 1.6)[..., None]

stitch = np.minimum(np.abs((x + y) % 26 - 13), np.abs((x - y) % 26 - 13)) < 1.6
quilt = np.array([.56, .43, .26], np.float32) * (shade * .82 + .12) * np.where(stitch, .62, 1.)[..., None]
save(mix(src, quilt, soft(body & ~own)), 'Hero_Gambeson.png')

rings = .5 + .5 * np.sin(x * .9 + np.floor(y / 5) * np.pi) * np.cos(y * 1.256)
mail = np.array([.52, .55, .6], np.float32) * (shade * .75 + .15) * (.55 + .6 * rings)[..., None]
save(mix(src, mail, soft(body & ~own)), 'Hero_Mail.png')

blurred = np.asarray(Image.fromarray((src * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(5)), np.float32) / 255
bs = (blurred.max(-1) - blurred.min(-1)) / (blurred.max(-1) + 1e-4)
strap = body & (bs > .40) & (blurred.max(-1) > .24)
plate = np.array([.80, .83, .9], np.float32) * (shade * .7 + .25)
gold = np.array([.9, .68, .27], np.float32) * (shade * .7 + .25)
steel = mix(mix(src, plate, soft(body)), gold, soft(strap))
save(np.where(red[..., None], src * np.array([.86, .8, .95]), steel), 'Hero_Plate.png')
m = metal.copy()
on = soft(body)[..., 0]
for i in range(3): m[..., i] = metal[..., i] * (1 - on) + .86 * on
m[..., 3] = metal[..., 3] * (1 - on) + .58 * on
Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8), 'RGBA').resize((512, 512), Image.LANCZOS).save(O + 'Hero_Plate_Metal.png', optimize=True)

# Окованный щит: воронёная сталь и золотой лев вместо красных досок.
e = np.asarray(Image.open(T + 'Equipment_BaseColor.jpg').convert('RGB').resize((1024, 512), Image.LANCZOS), np.float32) / 255
el = e @ np.array([.3, .59, .11], np.float32)
face = np.zeros(el.shape, bool); face[:, :int(1024 * .265)] = True
board = face & (e[..., 0] > 1.6 * e[..., 1])
lion = face & (e[..., 0] > .55) & (e[..., 0] > e[..., 2] * 1.12)
es = np.clip(el / (np.asarray(Image.fromarray((el * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(18)), np.float32) / 255 + .05), .5, 1.6)[..., None]
out = mix(e, np.array([.24, .30, .40], np.float32) * (es * .8 + .2), soft(board))
out = mix(out, np.array([.93, .72, .30], np.float32) * (es * .6 + .4), soft(lion, .8))
save(out, 'Shield_Iron.png')
