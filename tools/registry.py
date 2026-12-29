"""Реестр ассетов: собирает из сохранённых метаданных ASSETS.md и список авторов для экрана в игре.
registry.py  (запуск из корня; читает .cache, пишет ASSETS.md и public/assets/credits.json)"""
import glob, json, re

CC0 = 'https://creativecommons.org/publicdomain/zero/1.0/'
rows, credits = [], []


def row(kind, name, author, lic, url, via, change):
    rows.append((kind, name, author, lic, url, via, change))


SITE = {'cgbookcase': 'cgbookcase', 'ambientcg': 'ambientCG', 'textures_heaven': 'Poly Haven', 'matsynth': 'MatSynth'}
pack = open('tools/textures/pack.py').read()
bake = '\n'.join(open(f).read() for f in sorted(glob.glob('tools/bake/*.py')))
for f in sorted(glob.glob('.cache/ms/*/meta.json')):
    m = json.load(open(f))
    assert m['license'] == 'CC0', m
    if m['name'] not in pack and f.split('/')[-2] not in bake:
        continue
    row('Скан материала', m['name'], ', '.join(m['authors']) or {'cgbookcase': 'cgbookcase.com', 'ambientcg': 'Lennart Demes (ambientCG)', 'matsynth': 'авторы MatSynth (смешение сканов CC0)'}.get(m['source'], ''), 'CC0 1.0', m['link'] or 'https://huggingface.co/datasets/gvecchio/MatSynth',
        f"{SITE[m['source']]} через набор MatSynth", 'приведён к физическому масштабу, цвет и шероховатость откалиброваны, упакован в KTX2')
PH = 'автор указан на странице Poly Haven'
row('Небо HDRI', 'Yellow Field', PH, 'CC0 1.0', 'https://polyhaven.com/a/yellow_field', 'набор env_map_hdri', 'солнечный диск убран и заменён источником света, деревья на горизонте закрашены небом, 2K')
for t in sorted({*re.findall(r"'ph:(\w+)'", pack + bake), *re.findall(r"\.cache/ph/(\w+?)_disp_1k", open('tools/world/plants.py').read() + open('tools/world/build.py').read())}):
    row('Скан материала', t.replace('_', ' ').title(), PH, 'CC0 1.0', f'https://polyhaven.com/a/{t}', 'набор polyhaven-textures-1k', 'приведён к физическому масштабу, цвет откалиброван, упакован в KTX2; высоты использованы и в геометрии')
for t in sorted(set(re.findall(r"'((?:Leaf|LeafSet|Foliage|FlowerSet|Grass|Twig|Moss)\d+)'", open('tools/textures/flora.py').read()))):
    row('Скан растения', t, 'Lennart Demes (ambientCG)', 'CC0 1.0', f'https://ambientcg.com/view?id={t}', 'набор nyuuzyou/ambientcg', 'листья и стебли вырезаны поштучно и собраны в ветки, пучки и опад')
for t in sorted(t for t in {*re.findall(r"'([A-Z][A-Za-z]+\d{3}[A-Z]?)'", bake), *re.findall(r'acg/([A-Za-z]+\d{3}[A-Z]?)_', bake)} if t not in open('tools/textures/flora.py').read()):
    row('Скан материала', t, 'Lennart Demes (ambientCG)', 'CC0 1.0', f'https://ambientcg.com/view?id={t}', 'набор nyuuzyou/ambientcg', 'смешан с другими сканами и запечён на страницы земли и стен вместе со светом')
cars = open('tools/world/cars.py').read()
paint = {'car_logan', 'car_2107', 'car_sedan'}
for name, uid in re.findall(r"'?(car_\w+)'?\s*[:=]\s*(?:dict\()?\(?'([0-9a-f]{32})'", cars):
    m = json.load(open(f'.cache/obja/glb/{uid}.glb.json'))
    who, link = re.match(r'(.*) \((https?://[^)]+)\)', m['author']).groups()
    assert 'CC-BY-4.0' in m['license'], m
    row('Автомобиль', m['title'], f'{who} ({link})', 'CC BY 4.0', m['source'], 'Sketchfab через набор Objaverse',
        'масштаб приведён к реальному, материалы запечены в один атлас, сделаны упрощённые уровни' + (', перекрашен' if name in paint else ''))
    credits.append(dict(t=m['title'], a=who, l='CC BY 4.0', u=m['source']))
LIC = {'publicdomain/zero': 'CC0 1.0', 'licenses/by/': 'CC BY'}
for m in json.load(open('public/assets/audio_credits.json')):
    kind = next((v for k, v in LIC.items() if k in m['license']), None)
    assert kind, m
    ver = re.search(r'by/([\d.]+)', m['license'])
    lic = f'CC BY {ver[1]}' if ver else kind
    row('Звук', m['title'], m['author'], lic, m['url'], 'Freesound через набор FSD50K', m['changes'] + '; ' + ', '.join(x.split('/')[-1] for x in m['files']))
    if ver:
        credits.append(dict(t=m['title'], a=m['author'], l=lic, u=m['url']))
n = {k: sum(r[0] == k for r in rows) for k in dict.fromkeys(r[0] for r in rows)}
own = """## Сделано в этом проекте

Процедурный код лежит в `tools/`, сторонних файлов в нём нет:

- геометрия земли, домов, подъездов, балконов, окон, оград, лавок, контейнеров, гаражей, столбов и проводов — `tools/world/`;
- модели деревьев, кустов, травы и сорняков — `tools/world/plants.py`; рисунок листьев собран из сканов ambientCG — `tools/textures/flora.py`;
- протектор шин и колпаки — `tools/world/build.py`;
- объявления, таблички, занавески — `tools/textures/pack.py`; надписи набраны шрифтом DejaVu Sans, сам шрифт не распространяется;
- свет на земле, стенах, предметах и листьях — трассировка путей по этой геометрии, `tools/bake/light.cpp` (библиотека Embree);
- комнаты за окнами — `tools/bake/rooms.py`, расчёт Blender Cycles;
- дальние деревья и карты отражений — снимки самой игры, `tools/bake/capture.mjs`.
"""
head = f"""# Реестр ассетов и лицензий

Файл создаёт `python3 tools/registry.py` из метаданных, сохранённых при загрузке. Использованы только бесплатные материалы с лицензиями CC0 и CC BY, всего {len(rows)}: {', '.join(f'{k.lower()} — {v}' for k, v in n.items())}.
Лицензия CC BY требует указывать автора: эти авторы перечислены и в самой игре (меню → «Авторы и лицензии»).

Сайты Poly Haven, ambientCG, Sketchfab и Freesound из среды разработки напрямую недоступны, поэтому материалы взяты из открытых наборов на Hugging Face, которые хранят лицензию каждого файла. Ссылки ведут на исходные страницы; открыть их из этой среды и сверить нельзя.

"""
out = head
for k in n:
    out += f'## {k}\n\n| Название | Автор | Лицензия | Получен | Изменения |\n|---|---|---|---|---|\n'
    for r in rows:
        if r[0] == k:
            out += '| ' + ' | '.join(str(x).replace('|', '/') for x in (f'[{r[1]}]({r[4]})', r[2], r[3], r[5], r[6])) + ' |\n'
    out += '\n'
out += own + """
## Библиотеки

| Библиотека | Лицензия |
|---|---|
| three.js | MIT |
| Rapier (`@dimforge/rapier3d-compat`) | Apache-2.0 |
| Capacitor | MIT |
| Basis Universal (транскодер KTX2 из three.js) | Apache-2.0 |
| meshoptimizer (декодер) | MIT |
"""
open('ASSETS.md', 'w').write(out)
json.dump(credits, open('public/assets/credits.json', 'w'), ensure_ascii=False, separators=(',', ':'))
print(n, 'с обязательным указанием автора:', len(credits))
