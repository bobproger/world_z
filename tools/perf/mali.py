"""Цена шейдеров для Mali-G57 без телефона: mali.py <каталог с .frag/.vert из shaders.mjs> [строка фильтра]
GLSL → SPIR-V (glslang) → код Valhall открытым компилятором Panfrost (Mesa 24.0.5, см. tools/perf/README.md) → такты на пиксель.
Такты даёт модель блоков одного ядра G57: 32 FMA, 32 CVT, 8 SFU, 16 компонент varying и 4 текселя за такт. Это нижняя граница без промахов кэша."""
import glob, os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
TOOL = os.environ.get('MALICOST', '.cache/mesa/mesa-24.0.5/b/src/panfrost/bifrost_compiler')


def cost(path, mediump=1):
    st = 'v' if path.endswith('.vert') else 'f'
    src = re.sub(r'#version 300 es', '#version 310 es', open(path).read())
    src = re.sub(r'\baverage\b', 'average_', src)  # имя занято в GLSL ES 3.10
    src = re.sub(r'textureSize\s*\([^()]*(\([^()]*\))?[^()]*\)', 'ivec2(1024)', src)  # запрос размера этот компилятор не переваривает, на цену он почти не влияет
    tmp = f'{path}.310.{"vert" if st == "v" else "frag"}'
    open(tmp, 'w').write(src)
    spv = path + '.spv'
    r = subprocess.run(['glslangValidator', '-V', '-R', '--aml', '--amb', tmp, '-o', spv], capture_output=True, text=True)
    if r.returncode:
        return dict(err=[l for l in r.stdout.split('\n') if 'ERROR' in l][:3])
    r = subprocess.run([TOOL, spv, st, '9091', str(mediump)], capture_output=True, text=True)
    # У вершинного шейдера два прохода: положение считается у всех вершин, остальное — у видимых. Складываем оба: это верхняя граница.
    ms = re.findall(r'(\d+) inst, [\d.]+ cycles, ([\d.]+) fma, ([\d.]+) cvt, ([\d.]+) sfu, ([\d.]+) v, ([\d.]+) t, ([\d.]+) ls, .* (\d+) threads, (\d+) loops, (\d+):(\d+)', r.stderr + r.stdout)
    if not ms:
        return dict(err=[(r.stderr or r.stdout)[-200:], f'код {r.returncode}'])
    o = None
    for m in ms:
        g = [float(x) for x in m]
        c = dict(inst=int(g[0]), fma=g[1] * 2, cvt=g[2] * 2, sfu=g[3] * 2, v=g[4], t=g[5], ls=g[6], threads=int(g[7]), loops=int(g[8]))
        c['cyc'] = max(c['fma'], c['cvt'], c['sfu'], c['v'], c['t'], c['ls']); c['tex'] = round(g[5] * 4)
        o = c if o is None else {k: (min if k == 'threads' else sum)([o[k], c[k]]) if k == 'threads' else o[k] + c[k] for k in c}
    return o


if __name__ == '__main__':
    fs = sorted(glob.glob(sys.argv[1] + '/*.frag') + glob.glob(sys.argv[1] + '/*.vert'))
    fs = [f for f in fs if '.310.' not in f and (len(sys.argv) < 3 or re.search(sys.argv[2], f))]
    with ThreadPoolExecutor(4) as ex:
        res = list(zip(fs, ex.map(cost, fs)))
    print(f'{"шейдер":44} {"такты":>6} {"FMA":>5} {"CVT":>5} {"SFU":>5} {"VAR":>5} {"TEX":>5} {"выборок":>7} инструкций потоков')
    for f, c in sorted(res, key=lambda x: -x[1].get('cyc', 0)):
        n = os.path.basename(f)
        print(f'{n:44} ' + (f'ОШИБКА {str(c["err"][0])[:110]!r}' if 'err' in c else f'{c["cyc"]:6.2f} {c["fma"]:5.2f} {c["cvt"]:5.2f} {c["sfu"]:5.2f} {c["v"]:5.2f} {c["t"]:5.2f} {c["tex"]:7d} {c["inst"]:6d} {c["threads"]}'))
