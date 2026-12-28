"""Доступ к набору MatSynth (сканы ambientCG, Poly Haven, CGBookcase и др., CC0/CC-BY) диапазонными запросами.

matsynth.py index <index.jsonl>              — имена, лицензии и источники всех материалов
matsynth.py get <index.jsonl> <каталог> имя… — карты выбранных материалов
"""
import io, json, os, sys, threading, time
from concurrent.futures import ThreadPoolExecutor
import pyarrow.parquet as pq
import requests

URL = 'https://huggingface.co/datasets/gvecchio/MatSynth/resolve/main/data/'
FILES = [f'test-{i:05d}-of-00008.parquet' for i in range(8)] + [f'train-{i:05d}-of-00431.parquet' for i in range(431)]
_gate, _next = threading.Lock(), [0.0]
_local = threading.local()


def fetch(name, a, b):
    """Байты [a, b); a < 0 — хвост файла. Не чаще 7 запросов в секунду, на 429 ждём столько, сколько просит сервер."""
    s = getattr(_local, 's', None) or requests.Session()
    _local.s = s
    for k in range(7):
        with _gate:
            w = max(0, _next[0] - time.time())
            _next[0] = max(time.time(), _next[0]) + 1 / 7
        time.sleep(w)
        try:
            r = s.get(URL + name, headers={'Range': f'bytes={a}' if a < 0 else f'bytes={a}-{b - 1}', 'User-Agent': 'python-requests'}, timeout=90)
        except requests.RequestException:
            time.sleep(1.5 * (k + 1)); continue
        if r.status_code == 206:
            return r.content, int(r.headers['Content-Range'].split('/')[1])
        if r.status_code == 429:
            with _gate:
                _next[0] = max(_next[0], time.time() + min(60, float(r.headers.get('Retry-After', 15))))
            continue
        r.raise_for_status()
    raise RuntimeError('не удалось получить ' + name)


class Remote(io.RawIOBase):
    """Файл только для чтения поверх диапазонов; хвост и голова читаются сразу."""
    def __init__(self, name, head=0, block=1 << 16):
        self.name_, self.block, self.pos = name, block, 0
        d, self.size = fetch(name, -65536, 0)
        self.parts = [(self.size - len(d), d)]
        if head:
            self.parts.append((0, fetch(name, 0, head)[0]))

    def readable(self): return True
    def seekable(self): return True
    def tell(self): return self.pos
    def seek(self, o, w=0):
        self.pos = o if w == 0 else self.pos + o if w == 1 else self.size + o
        return self.pos

    def read(self, n=-1):
        n = self.size - self.pos if n is None or n < 0 else min(n, self.size - self.pos)
        for o, d in self.parts:
            if o <= self.pos and self.pos + n <= o + len(d):
                r = d[self.pos - o:self.pos - o + n]; self.pos += n
                return r
        e = min(self.size, self.pos + max(n, self.block))
        d = fetch(self.name_, self.pos, e)[0]
        self.parts.append((self.pos, d))
        r = d[:n]; self.pos += n
        return r


def index(path):
    done = {}
    if os.path.exists(path):
        for l in open(path):
            r = json.loads(l); done.setdefault(r['file'], []).append(r)
    todo = [f for f in FILES if f not in done]
    out, lock = open(path, 'a'), threading.Lock()

    def one(f):
        p = pq.ParquetFile(Remote(f, head=1 << 17))
        for g in range(p.num_row_groups):
            for i, r in enumerate(p.read_row_group(g, columns=['name', 'metadata']).to_pylist()):
                with lock:
                    out.write(json.dumps({**r['metadata'], 'file': f, 'group': g, 'row': i, 'name': r['name']}, ensure_ascii=False, default=str) + '\n')
    with ThreadPoolExecutor(8) as ex:
        for f, e in zip(todo, ex.map(lambda f: _try(one, f), todo)):
            if e:
                print(f, e)
    out.close()


def _try(fn, *a):
    try:
        fn(*a)
    except Exception as e:  # один сбойный файл не должен останавливать остальные
        return repr(e)[:160]


def get(idx, outdir, names, maps=('basecolor', 'normal', 'roughness', 'height', 'opacity', 'metallic')):
    rows = {}
    for l in open(idx):
        r = json.loads(l)
        if r['name'] in names and r['name'] not in rows:
            rows[r['name']] = r
    for n in names:
        if n not in rows:
            print('нет в указателе:', n)

    def one(r):
        d = os.path.join(outdir, r['name'])
        if os.path.exists(d + '/meta.json'):
            return
        os.makedirs(d, exist_ok=True)
        rf = Remote(r['file'])
        p = pq.ParquetFile(rf)
        md = p.metadata.row_group(r['group'])
        for m in maps:
            c = next(md.column(k) for k in range(md.num_columns) if md.column(k).path_in_schema == f'{m}.bytes')
            a = min(x for x in (c.dictionary_page_offset, c.data_page_offset) if x)
            if c.total_compressed_size < 400:
                continue
            t = None
            rf.parts = rf.parts[:1] + [(a, fetch(r['file'], a, a + c.total_compressed_size)[0])]
            v = p.read_row_group(r['group'], columns=[f'{m}.bytes']).column(0)[r['row']].as_py()
            b = v and v['bytes']
            if b:
                open(f'{d}/{m}.' + ('png' if b[:4] == b'\x89PNG' else 'jpg' if b[:2] == b'\xff\xd8' else 'bin'), 'wb').write(b)
        json.dump(r, open(d + '/meta.json', 'w'), ensure_ascii=False, indent=1)
        print('ok', r['name'], flush=True)
    with ThreadPoolExecutor(4) as ex:
        for r, e in zip(rows.values(), ex.map(lambda r: _try(one, r), rows.values())):
            if e:
                print(r['name'], e)


if __name__ == '__main__':
    if sys.argv[1] == 'index':
        index(sys.argv[2])
    else:
        get(sys.argv[2], sys.argv[3], sys.argv[4:])
