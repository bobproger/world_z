"""Модели Sketchfab из набора Objaverse: objaverse.py scan <категории,…> <out.json> | get <out.json> <каталог> <uid…>
Автор, лицензия и ссылка читаются из самого GLB; берём только CC0 и CC-BY."""
import gzip, json, os, struct, sys, time
from concurrent.futures import ThreadPoolExecutor
import requests
B = 'https://huggingface.co/datasets/allenai/objaverse/resolve/main/'
C = '.cache/obja/'
paths = json.load(gzip.open(C + 'paths.json.gz'))
S = requests.Session()


def rng(uid, a, b):
    for k in range(5):
        r = S.get(B + paths[uid], headers={'Range': f'bytes={a}-{b}', 'User-Agent': 'python-requests'}, timeout=60)
        if r.status_code == 206:
            return r.content, int(r.headers['Content-Range'].split('/')[1])
        time.sleep(min(60, float(r.headers.get('Retry-After', 10))) if r.status_code == 429 else 1)
    raise RuntimeError(r.status_code)


def head(uid):
    try:
        d, size = rng(uid, 0, 131071)
        n = struct.unpack('<I', d[12:16])[0]
        if n + 20 > len(d):
            d += rng(uid, len(d), n + 20)[0]
        j = json.loads(d[20:20 + n])
        x = j['asset'].get('extras', {})
        tri = sum(j['accessors'][p['indices']]['count'] // 3 for m in j['meshes'] for p in m['primitives'] if 'indices' in p)
        return dict(uid=uid, title=x.get('title'), author=x.get('author'), license=x.get('license'), source=x.get('source'), tris=tri, mats=[m.get('name') for m in j.get('materials', [])], images=len(j.get('images', [])), mb=round(size / 1e6, 1))
    except Exception as e:
        return dict(uid=uid, error=repr(e)[:80])


if sys.argv[1] == 'scan':
    l = json.load(gzip.open(C + 'lvis.json.gz'))
    ids = [u for k in sys.argv[2].split(',') for u in l[k]]
    with ThreadPoolExecutor(4) as ex:
        R = list(ex.map(head, ids))
    json.dump(R, open(sys.argv[3], 'w'), ensure_ascii=False)
    print(len(R), 'ошибок', sum('error' in r for r in R))
    for r in sorted([r for r in R if 'error' not in r and ('BY-4' in (r['license'] or '') or 'CC0' in (r['license'] or ''))], key=lambda r: r['tris']):
        print(r['uid'], r['title'][:52], '|', r['tris'], 'тр', len(r['mats']), 'мат', r['images'], 'текст', r['mb'], 'МБ', r['license'][:10])
else:
    os.makedirs(sys.argv[3], exist_ok=True)
    M = {r['uid']: r for r in json.load(open(sys.argv[2]))}
    for u in sys.argv[4:]:
        M.setdefault(u, None)
        M[u] = M[u] or head(u)
        if not any(k in (M[u].get('license') or '') for k in ('BY-4', 'CC0')):
            print(u, 'пропуск, лицензия:', M[u].get('license'), M[u].get('error')); continue
        f = f'{sys.argv[3]}/{u}.glb'
        if not os.path.exists(f):
            d, size = rng(u, 0, 8388607)
            while len(d) < size:
                d += rng(u, len(d), len(d) + 8388607)[0]
            open(f, 'wb').write(d)
        json.dump(M[u], open(f + '.json', 'w'), ensure_ascii=False)
        print(u, os.path.getsize(f) // 1024, 'КБ')
