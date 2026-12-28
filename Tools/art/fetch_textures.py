"""Скачивает исходные наборы ambientCG (CC0-1.0, 1K JPG), из которых собраны текстуры проекта. Нужен только для пересборки текстур:
готовые карты уже лежат в ArtSource/textures.

Использование: python3 Tools/art/fetch_textures.py <папка>
Источник - зеркало набора ambientCG на Hugging Face (nyuuzyou/ambientcg): восемь tar-архивов, читаются потоком, на диск попадают только нужные файлы.
"""
import json, os, sys, tarfile, urllib.request

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
URL = 'https://huggingface.co/datasets/nyuuzyou/ambientcg/resolve/main/dataset_{:02d}.tar'; SHARDS = range(7)


def main():
    out = sys.argv[1]; os.makedirs(out, exist_ok=True); need = set(json.load(open(os.path.join(ROOT, 'ArtSource', 'textures', 'SOURCES.json')))['sets']); got = set()
    for i in SHARDS:
        with urllib.request.urlopen(URL.format(i), timeout=120) as r:
            t = tarfile.open(fileobj=r, mode="r|")
            for m in t:
                n = os.path.basename(m.name); s = n.split('_1K-JPG')[0]
                if m.isfile() and '_1K-JPG_' in n and s in need:
                    open(os.path.join(out, n), 'wb').write(t.extractfile(m).read()); got.add(s)
        print(f'архив {i}: найдено {len(got)} из {len(need)}', flush=True)
    if need - got: raise SystemExit('Не найдены: ' + ', '.join(sorted(need - got)))


if __name__ == '__main__': main()
