"""Небо: sky.py <вход.exr> <выход каталога>. Находит солнце, вырезает его диск (прямой свет даёт отдельный источник) и поворачивает панораму."""
import json, math, os, sys
import cv2
import numpy as np
import OpenEXR
AZ = math.atan2(.62, .56)  # куда поставить солнце: atan2(z, x) мира — светит на фасады вдоль двора
src, out = sys.argv[1:3]
ch = OpenEXR.File(src).channels()
im = (ch['RGB'].pixels if 'RGB' in ch else ch['RGBA'].pixels if 'RGBA' in ch else np.stack([ch[c].pixels for c in 'RGB'], -1))[..., :3].astype(np.float32)
H, W = im.shape[:2]
lum = im @ np.array([.2126, .7152, .0722], np.float32)
v, u = np.unravel_index(np.argmax(cv2.GaussianBlur(lum, (0, 0), 1.2)), lum.shape)
el = math.pi / 2 - (v + .5) / H * math.pi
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
