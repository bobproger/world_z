"""Реестр ассетов: читает манифест импорта и сами файлы, пишет Docs/ASSETS.md. Ничего не вписывается руками, кроме происхождения.

Использование: python3 Tools/art/asset_register.py   (из корня проекта)
"""
import json, os, struct, wave
from PIL import Image

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')); ART = os.path.join(ROOT, 'ArtSource')
MODEL_SOURCE = [('car_contact', 'props.py'), ('car_', 'build_cars.py, cars.py, car_build.py'), ('parked_', 'build_cars.py, cars.py'), ('hero_cabin', 'cabin.py'), ('hero_steering', 'cabin.py'),
    ('hero_needle', 'cabin.py'), ('hero_wheel', 'wheel.py'), ('hero_caliper', 'wheel.py'), ('hero_', 'build_cars.py, cars.py, car_build.py'), ('wheel_', 'wheel.py'), ('hull_', 'hulls.py'),
    ('city_park', 'city.py, trees.py'), ('city_', 'city.py'), ('street_dress', 'street.py, trees.py'), ('street_', 'street.py'), ('fx_', 'props.py'), ('studio_', 'test_assets.py'), ('control_', 'test_assets.py')]
CC0 = 'фото ambientCG (CC0-1.0) + обработка'
TEXTURE = {'Leather_NormalDX': ('textures.py', CC0), 'asphalt': ('street_textures.py', CC0), 'grass': ('street_textures.py', CC0), 'paving': ('street_textures.py', CC0), 'concrete': ('street_textures.py', CC0),
    'facade': ('facades.py, facade_canvas.py', CC0 + '; геометрия фасада своя'), 'foliage': ('street_textures.py', CC0), 'road_mask': ('street_textures.py', CC0 + '; разметка своя'), 'signs': ('street_textures.py', 'своя графика'),
    'app_icon': ('icon.py', 'своя графика'), 'ui_': ('ui_art.py', 'своя графика'), 'sky': ('environment.py, clouds.py', 'своя, процедурная')}
KIND = {'color': 'цвет, sRGB', 'colora': 'цвет с альфой, sRGB', 'normal': 'нормали, linear', 'linear': 'данные, linear', 'gray': 'маска, linear', 'ui': 'интерфейс'}


def glb(path):
    b = open(path, 'rb').read(); n = struct.unpack_from('<I', b, 12)[0]; return json.loads(b[20:20 + n])


def lods(path):
    """Треугольники по уровням: в имени узла уровень стоит последним (…_LOD0), без суффикса - нулевой."""
    j = glb(path); out = {}
    for node in j.get('nodes', []):
        s = node.get('scale', [1, 1, 1])
        if min(s) <= 0: raise SystemExit(f'{path}: отрицательный или нулевой масштаб у {node.get("name")}')
        if 'mesh' not in node: continue
        name = node.get('name', ''); level = int(name.rsplit('LOD', 1)[1]) if 'LOD' in name else 0
        for p in j['meshes'][node['mesh']]['primitives']: out[level] = out.get(level, 0) + j['accessors'][p['indices']]['count'] // 3
    return [out[k] for k in sorted(out)]


def pick(table, name):
    for k, v in (table if isinstance(table, list) else table.items()):
        if name.startswith(k): return v
    return None


def main():
    m = json.load(open(os.path.join(ART, 'manifest.json'))); L = ['# Реестр ассетов', '',
        'Создан командой `python3 Tools/art/asset_register.py` по манифесту импорта. Размеры и треугольники прочитаны из файлов, а не вписаны руками. '
        'Импорт считается проверенным, если файл игры собран: импортёр (`Source/GameEditor/AssetImporter.cs`) сверяет габариты модели с манифестом с точностью 1 % и останавливает сборку при расхождении.', '',
        'Все модели, звуки и текстуры без отметки ambientCG созданы для этого проекта скриптами из репозитория; права принадлежат владельцу проекта. Готовые чужие модели и записи звука не использованы.', '',
        '## Модели', '', '| Ассет | Скрипт | Габариты Ш×В×Д, см | Треугольники по LOD | Импорт |', '|---|---|---|---|---|']
    ok = lambda e: os.path.exists(os.path.join(ROOT, 'Content', e['Asset'] + '.flax'))
    missing = []
    for e in m:
        if not ok(e) and e['Kind'] != 'font': missing.append(e['Asset'])
    mark = lambda e: 'проверен' if ok(e) else '**нет файла**'
    for e in (e for e in m if e['Kind'] == 'model'):
        n = os.path.basename(e['Source'])[:-4]; t = lods(os.path.join(ART, e['Source']))
        L.append(f"| {e['Asset']} | {pick(MODEL_SOURCE, n) or '?'} | {' × '.join(f'{b:g}' for b in e['Bounds'])} | {' / '.join(f'{x:,}'.replace(',', ' ') for x in t)} | {mark(e)} |")
    L += ['', '## Текстуры', '', '| Ассет | Скрипт | Происхождение | Размер | Назначение | Импорт |', '|---|---|---|---|---|---|']
    for e in (e for e in m if e['Kind'] in KIND):
        n = os.path.splitext(os.path.basename(e['Source']))[0]; s = pick(TEXTURE, n) or ('textures.py', 'своя графика'); w, h = Image.open(os.path.join(ART, e['Source'])).size
        L.append(f"| {e['Asset']} | {s[0]} | {s[1]} | {w}×{h} | {KIND[e['Kind']]} | {mark(e)} |")
    src = json.load(open(os.path.join(ART, 'textures', 'SOURCES.json')))
    L += ['', 'Наборы ambientCG (лицензия CC0-1.0, указание автора не требуется): ' + ', '.join(f'[{k}]({v})' for k, v in sorted(src['sets'].items())) + '.', '',
        '## Звуки', '', 'Все звуки синтезированы скриптом `ArtSource/audio/synth.py`. Записи не использованы.', '', '| Ассет | Вид | Длина, с | Частота, Гц | Пик, дБ | Импорт |', '|---|---|---|---|---|---|']
    import numpy as np
    for e in (e for e in m if e['Kind'] in ('loop', 'sound')):
        p = os.path.join(ART, e['Source'])
        if not os.path.exists(p): raise SystemExit(f'нет {p}: сначала python3 ArtSource/audio/synth.py')
        w = wave.open(p); a = np.frombuffer(w.readframes(w.getnframes()), np.int16); pk = 20 * np.log10(np.abs(a.astype(float)).max() / 32768)
        L.append(f"| {e['Asset']} | {'цикл' if e['Kind'] == 'loop' else 'разовый'} | {w.getnframes() / w.getframerate():.2f} | {w.getframerate()} | {pk:.1f} | {mark(e)} |")
    L += ['', '## Шрифты', '', '| Файл | Лицензия | Где используется |', '|---|---|---|', '| Play Bold | OFL-1.1, `ArtSource/fonts/LICENSE-Play.txt` | цифры, заголовки, дорожные знаки, номера |', '| Manrope SemiBold | OFL-1.1, `ArtSource/fonts/LICENSE-Manrope.txt` | текст интерфейса |', '']
    open(os.path.join(ROOT, 'Docs', 'ASSETS.md'), 'w').write('\n'.join(L)); print(len(m), 'ассетов;', 'не хватает: ' + ', '.join(missing) if missing else 'всё импортировано')


if __name__ == '__main__': main()
