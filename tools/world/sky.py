"""Небо: sky.py <вход.exr|hdr> <выход каталога> [высота солнца°] [насыщенность] [освещённость от неба].
Находит солнце, вырезает его диск (прямой свет даёт отдельный источник), поворачивает панораму и приводит её яркость к шкале игры."""
import json, math, os, sys
import cv2
import numpy as np
import OpenEXR
AZ = math.atan2(.62, .56)  # куда поставить солнце: atan2(z, x) мира — светит на фасады вдоль двора
src, out = sys.argv[1:3]
EL, SAT, SKYE = [float(sys.argv[i]) if len(sys.argv) > i else d for i, d in ((3, 0.), (4, 1.), (5, 0.))]
if src.endswith('.exr'):
    ch = OpenEXR.File(src).channels()
    im = (ch['RGB'].pixels if 'RGB' in ch else ch['RGBA'].pixels if 'RGBA' in ch else np.stack([ch[c].pixels for c in 'RGB'], -1))[..., :3].astype(np.float32)
else:
    im = cv2.imread(src, cv2.IMREAD_UNCHANGED)[..., 2::-1].astype(np.float32)
H, W = im.shape[:2]
lum = im @ np.array([.2126, .7152, .0722], np.float32)
# Деревья на горизонте панорамы: у квартала свои. Закрываем их отражённым вверх небом, которое к горизонту тонет в дымке.
el0 = 90 - (np.arange(H) + .5) / H * 180
sm = cv2.erode(cv2.GaussianBlur(im[..., 2], (0, 0), H / 1400), np.ones((H // 90, H // 60)))  # синего в небе много всегда, в ветках — почти нет
sky = (sm > .62 * np.median(im[(el0 > 28) & (el0 < 45), :, 2])) | (el0 > 34)[:, None]
sky = np.cumprod(sky, 0).astype(bool)
top = H - 1 - np.argmax(sky[::-1], 0)  # последняя строка чистого неба в столбце
k = int(W * .020) | 1
top = cv2.erode(np.pad(top.astype(np.float32), k, 'wrap')[None], np.ones((1, k)))[0, k:-k]
top = cv2.GaussianBlur(np.pad(top, 4 * k, 'wrap')[None], (0, 0), k)[0, 4 * k:-4 * k] - H * .012
row = np.arange(H, dtype=np.float32)[:, None] * np.ones((1, W), np.float32)
row = np.where((row > top) & (el0 > -3)[:, None], np.maximum(2 * top - row, 0), row).astype(np.float32)
im = cv2.remap(im, np.tile(np.arange(W, dtype=np.float32), (H, 1)), row, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
band = (el0 > 8) & (el0 < 22)
haze = np.median(im[band], (0, 1)) * 1.05
f = np.clip(1 - el0 / 16, 0, 1)[:, None, None] ** 1.6 * .85
im = np.where((el0 > -3)[:, None, None], im * (1 - f) + haze * f, im).astype(np.float32)
lum = im @ np.array([.2126, .7152, .0722], np.float32)
v, u = np.unravel_index(np.argmax(cv2.GaussianBlur(lum, (0, 0), 1.2)), lum.shape)
el = math.pi / 2 - (v + .5) / H * math.pi
if EL:  # небо плавно растягивается по высоте, чтобы солнце встало на нужный угол; горизонт и зенит на месте
    e0, e1 = math.degrees(el), EL
    want = 90 - (np.arange(H) + .5) / H * 180
    have = np.interp(want, [-90, 0, e1 * .5, e1, 90], [-90, 0, e0 * .5, e0, 90])
    row = np.repeat(((90 - have) / 180 * H - .5)[:, None], W, 1).astype(np.float32)
    im = cv2.remap(im, np.tile(np.arange(W, dtype=np.float32), (H, 1)), row, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
    lum = im @ np.array([.2126, .7152, .0722], np.float32)
    el = math.radians(EL)
roll = int(round(((AZ / (2 * math.pi) + .5) * W - (u + .5))))
im = np.roll(im, roll, 1); lum = np.roll(lum, roll, 1)
th = (np.arange(H) + .5) / H * math.pi
dw = (np.sin(th) * (math.pi / H) * (2 * math.pi / W))[:, None]
u2 = int((AZ / (2 * math.pi) + .5) * W)
yy, xx = np.mgrid[0:H, 0:W]
az = (xx + .5) / W * 2 * math.pi - math.pi
el2 = math.pi / 2 - (yy + .5) / H * math.pi
d = np.arccos(np.clip(np.sin(el) * np.sin(el2) + np.cos(el) * np.cos(el2) * np.cos(az - AZ), -1, 1))
ring = (d > math.radians(5)) & (d < math.radians(9))
cap = np.percentile(im[ring], 90, axis=0) if im[ring].ndim > 1 else 8
near = d < math.radians(6)
rest = np.where(near[..., None], np.minimum(im, cap), im)
sunE = ((im - rest) * dw[..., None]).sum((0, 1))  # энергия диска, освещённость поверхности, повёрнутой к солнцу
y = (rest @ np.array([.2126, .7152, .0722], np.float32))[..., None]
rest = np.maximum(y + (rest - y) * SAT, 0)
if SKYE:  # дальше все величины — в единицах игры
    k = SKYE / float((rest * dw[..., None] * np.clip(np.sin(el2), 0, None)[..., None]).sum((0, 1)) @ np.array([.2126, .7152, .0722]))
    rest = rest * k; sunE = sunE * k
# Нижняя половина панорамы — зеркальная заглушка; ставим тёмную землю, чтобы отражения не светились снизу.
g = np.array([.055, .052, .046], np.float32) * float((rest[:H // 2] * dw[:H // 2, :, None]).sum() / 3 / math.pi)
k = np.clip((-el2) / math.radians(2.0), 0, 1)[..., None]
rest = rest * (1 - k) + g * k
up = (rest * dw[..., None] * np.clip(np.sin(el2), 0, None)[..., None]).sum((0, 1))
os.makedirs(out, exist_ok=True)
m = rest.max(2)
e = np.where(m > 1e-32, np.floor(np.log2(np.maximum(m, 1e-32))) + 1, 0)
rgbe = np.dstack([np.clip(rest / (2.0 ** e)[..., None] * 256, 0, 255), np.where(m > 1e-32, e + 128, 0)]).astype('u1')
with open(out + '/sky.hdr', 'wb') as f:  # Radiance RGBE без сжатия строк
    f.write(b'#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y %d +X %d\n' % (H, W) + rgbe.tobytes())
info = dict(dir=[round(math.cos(el) * math.cos(AZ), 4), round(math.sin(el), 4), round(math.cos(el) * math.sin(AZ), 4)], elevation=round(math.degrees(el), 1), sunIrradiance=[round(float(x), 3) for x in sunE], skyIrradianceUp=[round(float(x), 3) for x in up])
json.dump(info, open(out + '/sky.json', 'w'))
print(info, 'размер', os.path.getsize(out + '/sky.hdr') // 1024, 'КБ')
