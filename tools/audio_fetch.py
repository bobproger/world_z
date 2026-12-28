"""Скачивает выбранные записи Freesound из набора FSD50K (на каждый клип своя лицензия): audio_fetch.py <каталог fsd> <id…>"""
import json, os, sys, time
import requests
d = sys.argv[1]
D = {}
for s in ('dev', 'eval'):
    for k, v in json.load(open(f'{d}/{s}_clips_info_FSD50K.json')).items():
        D[k] = dict(v, split=s)
os.makedirs(d + '/clips', exist_ok=True)
S = requests.Session()
for k in sys.argv[2:]:
    p = f'{d}/clips/{k}.wav'
    if os.path.exists(p):
        continue
    v = D[k]
    assert 'publicdomain' in v['license'] or '/by/' in v['license'], (k, v['license'])  # только CC0 и CC-BY
    for i in range(4):
        r = S.get(f'https://huggingface.co/datasets/Fhrozen/FSD50k/resolve/main/clips/{v["split"]}/{k}.wav', timeout=60, headers={'User-Agent': 'python-requests'})
        if r.status_code == 200:
            open(p, 'wb').write(r.content)
            json.dump(dict(id=k, title=v['title'], author=v['uploader'], license=v['license'], url=f'https://freesound.org/s/{k}/'), open(p + '.json', 'w'), ensure_ascii=False)
            break
        if r.status_code != 429:
            print(k, r.status_code); break
        time.sleep(min(60, float(r.headers.get('Retry-After', 20))))
    else:
        print(k, 'лимит запросов')
    time.sleep(.6)
print(len([f for f in os.listdir(d + '/clips') if f.endswith('.wav')]), 'клипов')
