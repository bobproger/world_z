"""Все страницы земли: build_ground.py <.cache/v3> <куда> [номера]. Готовые страницы пропускаются, если рецепт не менялся."""
import hashlib, json, os, sys, time
from multiprocessing import Pool
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_page, pages  # noqa: E402

SCALE = .80


def one(a):
    i, t, d, out = a
    A, B, _, _ = ground_page.compose(ground_page.world(d), t['x'], t['z'], t['s'])
    n, fa, fb = pages.page(A, B, SCALE)
    open(f'{out}/g{i}.bin.part', 'wb').write(n + fa + fb); os.replace(f'{out}/g{i}.bin.part', f'{out}/g{i}.bin')
    return i


if __name__ == '__main__':
    d, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True)
    T = json.load(open(d + '/ground_tiles.json'))
    here = os.path.dirname(os.path.abspath(__file__))
    key = hashlib.sha1(b''.join(open(f'{here}/{f}', 'rb').read() for f in ('ground_page.py', 'scans.py', 'pages.py')) + b''.join(str(os.path.getmtime(f'{d}/{f}')).encode() for f in ('gl_sun.npy', 'gl_sky.npy', 'fields.npz', 'ground_tiles.json'))).hexdigest()
    if not os.path.exists(out + '/g.key') or open(out + '/g.key').read() != key:
        for f in os.listdir(out):
            if f.startswith('g') and f.endswith('.bin'):
                os.remove(f'{out}/{f}')
        open(out + '/g.key', 'w').write(key)
    todo = [(i, t, d, out) for i, t in enumerate(T) if (len(sys.argv) < 4 or str(i) in sys.argv[3:]) and not os.path.exists(f'{out}/g{i}.bin')]
    ground_page.world(d)                                              # поля читаются один раз и достаются процессам по наследству
    t0 = time.time()
    with Pool(4) as p:
        for k, _ in enumerate(p.imap_unordered(one, todo)):
            if k % 20 == 19:
                print(k + 1, '/', len(todo), f'{(time.time() - t0) / (k + 1):.1f} с на страницу', flush=True)
    print('готово', len(T), flush=True)
