"""Сверка машины игрока с её ортографическим эталоном: спереди, сзади, сбоку и в три четверти.

Эталон - контуры из ArtSource/kit/cars.py (профиль крыши и капота, окна, двери, фары, решётка, база, колея), заданные до моделирования в сантиметрах.
Снимки сделаны из запущенной игры длиннофокусной камерой с 100 м, где перспектива почти исчезает; контуры наложены поверх в том же масштабе.
Профиль измеряется отдельно по вершинам модели.

Использование: reference_compare.py <папка со снимками side.png front.png rear.png q34.png> <лист.png>
Снимки: Tools/run_linux.sh Output/LinuxDev -scene=Test/Studio -size=1600x800 -shots=<папка> -hide=Шар,Плоскость "-views=<строка, которую печатает запуск без параметров>"
"""
import json, os, struct, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')); sys.path.insert(0, os.path.join(ROOT, 'ArtSource', 'kit'))
import cars

DIST, CY = 10000.0, 70.0; FOV = {'side': 1.75, 'front': 1.15, 'rear': 1.15}
VIEWS = f'side:-{DIST:.0f},{CY:.0f},0:0,{CY:.0f},0:{FOV["side"]};front:0,{CY:.0f},{DIST:.0f}:0,{CY:.0f},0:{FOV["front"]};rear:0,{CY:.0f},-{DIST:.0f}:0,{CY:.0f},0:{FOV["rear"]};q34:330,150,520:0,62,20:30'
H = cars.HERO; C = H['curves']; LINE = (255, 214, 0); DARK = (0, 0, 0)
FONT = os.path.join(ROOT, 'ArtSource', 'fonts', 'Manrope-SemiBold.ttf')


def spline(pts, n=160):
    from scipy.interpolate import PchipInterpolator
    p = np.asarray(sorted(pts), float); x = np.linspace(p[0, 0], p[-1, 0], n); return np.stack([x, PchipInterpolator(p[:, 0], p[:, 1])(x)], 1)


def triangles(name):
    """Треугольники нулевого уровня детализации, см: массив (n, 3, 3)."""
    b = open(os.path.join(ROOT, 'ArtSource', 'build', name + '.glb'), 'rb').read(); n = struct.unpack_from('<I', b, 12)[0]; j = json.loads(b[20:20 + n]); o = 20 + n + 8; out = []

    def read(i, comps):
        a = j['accessors'][i]; v = j['bufferViews'][a['bufferView']]; t = {5126: '<f4', 5125: '<u4', 5123: '<u2'}[a['componentType']]; size = np.dtype(t).itemsize; s = o + v.get('byteOffset', 0) + a.get('byteOffset', 0)
        return np.ndarray((a['count'], comps), t, b, s, (v.get('byteStride', size * comps), size)).copy()
    for node in j['nodes']:
        if 'mesh' not in node or ('LOD' in node.get('name', '') and not node['name'].endswith('LOD0')): continue
        for p in j['meshes'][node['mesh']]['primitives']: out.append(read(p['attributes']['POSITION'], 3)[read(p['indices'], 1)[:, 0].reshape(-1, 3)])
    return np.concatenate(out) * np.array([1, 1, -1]) * 100.0   # GLB хранит метры в правой системе координат


def top(t, x, z):
    """Верхняя точка поверхности над точкой дороги: пересечение вертикального луча с треугольниками."""
    a, b, c = t[:, 0], t[:, 1], t[:, 2]; e = lambda p, q: (q[:, 0] - p[:, 0]) * (z - p[:, 2]) - (q[:, 2] - p[:, 2]) * (x - p[:, 0]); u, v, w = e(b, c), e(c, a), e(a, b); s = u + v + w
    hit = (np.abs(s) > 1e-6) & (((u >= 0) & (v >= 0) & (w >= 0)) | ((u <= 0) & (v <= 0) & (w <= 0)))
    return ((u * a[:, 1] + v * b[:, 1] + w * c[:, 1])[hit] / s[hit]).max() if hit.any() else np.nan


def profile_error(t):
    """Верхняя линия по оси машины против эталона: капот и багажник, затем крыша между стёклами. Среднее и наибольшее отклонение, см."""
    res = {}
    for key, spans in (('deck', [(-205, -180), (118, 205)]), ('roof', [(-44, 22)])):
        ref = spline(C[key]); dev = np.array([top(t, 1.0, z) - np.interp(z, ref[:, 0], ref[:, 1]) for a, b in spans for z in np.arange(a, b, 4.0)]); dev = dev[~np.isnan(dev)]; res[key] = (float(np.abs(dev).mean()), float(np.abs(dev).max()), dev)
    return res


def main():
    folder, out = sys.argv[1:3]; f = ImageFont.truetype(FONT, 26); small = ImageFont.truetype(FONT, 20); sheet = []
    for name, title in (('side', 'Сбоку'), ('front', 'Спереди'), ('rear', 'Сзади'), ('q34', 'Три четверти, перспектива игры')):
        im = Image.open(os.path.join(folder, name + '.png')).convert('RGB'); W, Hh = im.size; d = ImageDraw.Draw(im)
        if name != 'q34':
            k = Hh / 2 / (np.tan(np.radians(FOV[name] / 2)) * DIST); s = {'side': -1, 'front': -1, 'rear': 1}[name]; P = lambda a, y: (W / 2 + s * a * k, Hh / 2 - (y - CY) * k)
            def line(pts, close=False, width=2):
                q = [P(*p) for p in pts]; q += q[:1] if close else []; d.line(q, DARK, width + 2, 'curve'); d.line(q, LINE, width, 'curve')
            both = lambda pts: [line(pts, True), line([(-a, b) for a, b in pts], True)]
            if name == 'side':
                cut = lambda key, a, b: [q for q in spline(C[key]) if a <= q[0] <= b]; line(cut('roof', -60, 34)); line(cut('deck', -221, -176)); line(cut('deck', 108, 214)); line(cut('bottom', -88, 98))
                line([(z, y) for y, z in C['front'] if 20 <= y <= 75]); line([(z, y) for y, z in C['rear'] if 20 <= y <= 105])
                for poly in H['windows'] + H['doors']: line(poly, True)
                for z in (H['axle_front'], H['axle_rear']):
                    x, y = P(z, H['wheel_radius']); r = H['wheel_radius'] * k; d.ellipse((x - r, y - r, x + r, y + r), outline=DARK, width=4); d.ellipse((x - r, y - r, x + r, y + r), outline=LINE, width=2)
            else:
                w = max(b for _, b in C['plan']); line([(-w, 20), (-w, 95)]); line([(w, 20), (w, 95)]); top = max(b for _, b in C['roof']); line([(-45, top), (45, top)]); line([(-w, 0), (w, 0)])
                for t in (-H['track'] / 2, H['track'] / 2): line([(t, 0), (t, 22)])
                if name == 'front': line(H['windshield'] + [(-a, b) for a, b in H['windshield'][::-1]], True); line(H['grille'] + [(-a, b) for a, b in H['grille'][::-1]], True); line(H['intake'] + [(-a, b) for a, b in H['intake'][::-1]], True)
                else: line(H['backlight'] + [(-a, b) for a, b in H['backlight'][::-1]], True); line(H['diffuser'] + [(-a, b) for a, b in H['diffuser'][::-1]], True)
        d.rectangle((0, 0, 40 + d.textlength(title, f), 46), (16, 18, 22)); d.text((20, 8), title, (255, 255, 255), f); sheet.append(im)
    w, h = sheet[0].size; page = Image.new('RGB', (w * 2, h * 2 + 130), (16, 18, 22))
    for i, im in enumerate(sheet): page.paste(im, (i % 2 * w, i // 2 * h))
    t = triangles('hero_body'); v = t.reshape(-1, 3); e = profile_error(t); d = ImageDraw.Draw(page); lo, hi = v.min(0), v.max(0)
    text = [f'Жёлтым - эталонные контуры. База {H["axle_front"] - H["axle_rear"]} см, колея {H["track"]} см, длина модели {hi[2] - lo[2]:.1f} см, ширина с зеркалами {hi[0] - lo[0]:.1f} см, высота {C["roof"][4][1]:.0f} см, колесо {H["wheel_radius"] * 2} см.',
            f'Профиль по оси, отклонение модели от эталона: капот и багажник в среднем {e["deck"][0]:.2f} см, наибольшее {e["deck"][1]:.2f} см; крыша между стёклами {e["roof"][0]:.2f} и {e["roof"][1]:.2f} см.']
    for i, t in enumerate(text): d.text((24, h * 2 + 18 + i * 46), t, (235, 238, 242), f)
    page.save(out); print('\n'.join(text))


if __name__ == '__main__':
    if len(sys.argv) < 3: print(VIEWS)
    else: main()
