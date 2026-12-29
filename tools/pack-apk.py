"""Облегчённый APK: pack-apk.py <вход.apk> <страницы от thin.py> <выход.apk>
Подменяет страницы земли и стен на упрощённые, сжимает файлы сильнее, чем отладочная сборка Gradle, выравнивает и подписывает отладочным ключом."""
import glob, os, subprocess, sys, zipfile
src, pages, out = sys.argv[1:4]; BT = sorted(glob.glob(os.environ.get('ANDROID_HOME', '/opt/android-sdk') + '/build-tools/*'))[-1]; tmp = out + '.tmp'
P = 'assets/public/assets/v3/pages/'
def size(n):
    s = 0
    while n >= 8: s += ((n + 5) // 6) ** 2 * 16; n //= 2
    return s
def far(d):
    """Дальние копии — те же уровни 256 и мельче, что в конце ближних страниц: берём упрощённые."""
    a, f = size(1024) - size(256), size(256); q = bytearray(d); n = len(glob.glob(pages + '/*.bin'))
    for k in range(n): q[k * f:(k + 1) * f] = open(f'{pages}/{k}.bin', 'rb').read()[a:a + f]
    return bytes(q)
def job(n):
    d = open(f'{pages}/{n[len(P):]}', 'rb').read() if n.startswith(P) else z.read(n); return n, far(d) if n.endswith('v3/far.bin') else d
with zipfile.ZipFile(src) as z, zipfile.ZipFile(tmp, 'w') as o:
    k = 0
    for i in z.infolist():
        n = i.filename
        if n.startswith('META-INF/') and n.endswith(('.SF', '.RSA', '.MF')): continue
        keep = n.endswith(('.ogg', '.so', '.arsc', '.png')); q = zipfile.ZipInfo(n, (1981, 1, 1, 1, 1, 2)); q.compress_type = zipfile.ZIP_STORED if keep else zipfile.ZIP_DEFLATED
        o.writestr(q, job(n)[1], compresslevel=None if keep else 9); k += n.startswith(P)
print('страниц заменено', k)
subprocess.run([BT + '/zipalign', '-f', '-p', '4', tmp, out], check=True); os.remove(tmp)
subprocess.run([BT + '/apksigner', 'sign', '--ks', os.path.expanduser('~/.android/debug.keystore'), '--ks-pass', 'pass:android', '--key-pass', 'pass:android', out], check=True, stderr=subprocess.DEVNULL)
subprocess.run([BT + '/apksigner', 'verify', out], check=True, stderr=subprocess.DEVNULL); print(out, round(os.path.getsize(out) / 2**20, 1), 'МиБ, подпись верна')
