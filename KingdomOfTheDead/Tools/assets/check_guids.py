"""Проверяет ссылки по GUID в материалах/сценах/префабах/ассетах проекта: каждая должна вести на существующий файл."""
import os, re, sys
ROOT = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), 'Assets')
guids = {}
for r, _, fs in os.walk(ROOT):
    for f in fs:
        if f.endswith('.meta'):
            m = re.search(r'^guid: ([0-9a-f]{32})', open(os.path.join(r, f), encoding='utf-8').read(), re.M)
            guids[m.group(1)] = os.path.relpath(os.path.join(r, f[:-5]), ROOT)
bad = ok = 0
for r, _, fs in os.walk(ROOT):
    for f in fs:
        if f.endswith(('.mat', '.asset', '.prefab', '.unity', '.controller', '.asmdef')):
            text = open(os.path.join(r, f), encoding='utf-8').read()
            for g in sorted(set(re.findall(r'guid: ?([0-9a-f]{32})', text))):
                if g in guids:
                    ok += 1
                    if '-v' in sys.argv:
                        print(f'  {f} -> {guids[g]}')
                elif not g.startswith('0000000000000000'):
                    bad += 1
                    print(f'НЕТ ФАЙЛА: {os.path.relpath(os.path.join(r, f), ROOT)} ссылается на {g}')
print(f'ссылок верных {ok}, битых {bad}, файлов с GUID {len(guids)}')
sys.exit(1 if bad else 0)
