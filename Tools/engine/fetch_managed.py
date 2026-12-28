"""Ставит .NET-библиотеки инструментов Flax вместо указателей Git LFS. Каждый файл берётся из NuGet и принимается, только если его
SHA-256 совпал с хешем из LFS-указателя движка: в папку движка попадают ровно те же байты, что у авторов.

Использование: python3 Tools/engine/fetch_managed.py <корень FlaxEngine>
"""
import hashlib, io, json, os, re, sys, urllib.request, zipfile

API = 'https://api.nuget.org/v3-flatcontainer'
# пакет, файлы, начала подходящих версий (None - любая)
WANT = [('microsoft.codeanalysis.csharp', ['Microsoft.CodeAnalysis.CSharp.dll'], ['4.']), ('microsoft.codeanalysis.common', ['Microsoft.CodeAnalysis.dll'], ['4.']),
    ('microsoft.visualstudio.setup.configuration.interop', ['Microsoft.VisualStudio.Setup.Configuration.Interop.dll'], None), ('mono.cecil', ['Mono.Cecil.dll', 'Mono.Cecil.pdb'], ['0.11']),
    ('dotnetzip.reduced', ['Ionic.Zip.Reduced.dll'], None), ('system.text.encoding.codepages', ['System.Text.Encoding.CodePages.dll'], ['4', '5', '6', '7'])]


def get(url): return urllib.request.urlopen(url, timeout=60).read()


def main():
    dst = os.path.join(sys.argv[1], 'Source', 'Platforms', 'DotNet'); failed = []
    for package, files, prefixes in WANT:
        left = {}
        for f in files:
            m = re.match(rb'version https://git-lfs[^\n]*\noid sha256:([0-9a-f]{64})', open(os.path.join(dst, f), 'rb').read(200))
            if m: left[f] = m[1].decode()   # уже настоящий файл - пропускаем
        if not left: continue
        for v in reversed([v for v in json.loads(get(f'{API}/{package}/index.json'))['versions'] if prefixes is None or v.startswith(tuple(prefixes))]):
            z = zipfile.ZipFile(io.BytesIO(get(f'{API}/{package}/{v}/{package}.{v}.nupkg')))
            for n in z.namelist():
                for f, h in list(left.items()):
                    if n.lower().endswith(f.lower()) and hashlib.sha256(d := z.read(n)).hexdigest() == h:
                        open(os.path.join(dst, f), 'wb').write(d); left.pop(f); print(f'{f}: {package} {v}')
            if not left: break
        failed += left
    if failed: raise SystemExit('Нет совпадения по хешу: ' + ', '.join(failed))


if __name__ == '__main__': main()
