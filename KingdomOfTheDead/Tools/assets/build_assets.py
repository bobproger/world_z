"""Собирает KingdomOfTheDead/Assets из исходных архивов комплекта. Исходники (Map/, Hero/, Enemies/) не изменяются.

  python build_assets.py --work <временная папка> [--skip-blender]

1. Распаковывает архивы (с проверкой путей) в <work>/x.
2. Копирует карту FINAL 01–06 + V7: модели, текстуры, шейдеры, материалы с исходными GUID, компактные чанки VHMP и CSV.
   CSV-дубликаты чанков (Tree/Nature_Placements, Shrub_Placements_Add) не берутся: иначе появились бы два леса.
3. Герой: Hero_Knight.fbx и клипы «на месте» (hero_convert.py, hero_inplace.py; нужен Blender 4.5 / модуль bpy).
4. Зомби: актуальные FBX V2 и текстуры.
5. Текстуры ORM/MetalRough -> MetallicSmoothness для URP Lit.
6. Конь из комплекта без изменений; к нему сбруя и движения всадника (build_rider.py), жители с рабочими движениями (build_villagers.py),
   прыжки и рабочие удары героя (build_hero_moves.py).
7. Недостающие в комплекте постройки, снимки моделей для иконок, атлас интерфейса и значок приложения.
8. .meta с постоянными GUID (md5 пути) там, где комплект их не содержит.
"""
import argparse, hashlib, json, os, shutil, struct, subprocess, sys, zipfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(os.path.dirname(HERE))
REPO = os.path.dirname(PROJECT)
ASSETS = os.path.join(PROJECT, 'Assets')

SKIP_MAP = ('Tree_Placements.csv', 'Nature_Placements.csv', 'Shrub_Placements_Add.csv', 'Settlement_Layout_Final.json', 'Settlement_Layout_QA.json',
            'Frame_Budget_V5.json', 'nature_mapping.json', '_Roughness.png', '_Roughness.png.meta')
ARCHIVES = {
    'Map': ['Veyrholm_FINAL_01_Terrain_Water', 'Veyrholm_FINAL_02_Terrain_Art', 'Veyrholm_FINAL_03_Forest_Buildings_Refined', 'Veyrholm_FINAL_04_Nature_Props',
            'Veyrholm_FINAL_05_Map_Layout_Refined', 'Veyrholm_FINAL_06_Streamable_Chunks', 'Veyrholm_V7_Interiors_Horror', 'Veyrholm_V7_Shrubs'],
    'Hero': ['Knight_Four_Separate_Attacks_FBX', 'Knight_Ready_Movement_Interactions', 'Knight_Shield_Hit_Reactions_FBX'],
    'Enemies/Zombies': ['02_Fast', '03_Armored', '04_Mutant', '05_Knight', '06_King'],
    'Mounts': ['Horse_FBX_Unity', 'Horse_Unity_MetallicSmoothness'],
}
ZOMBIES = {'Ordinary': (None, 'Ordinary_Zombie.fbx'), 'Fast': ('02_Fast', 'Fast_Zombie.fbx'), 'Armored': ('03_Armored', 'ArmoredZombie.fbx'),
           'Mutant': ('04_Mutant', 'Giant_Mutant.fbx'), 'Knight': ('05_Knight', 'InfectedKnight.fbx'), 'King': ('06_King', 'Undead_King.fbx')}


def unpack(src, dst):
    if os.path.isdir(dst):
        return
    root = os.path.realpath(dst)
    with zipfile.ZipFile(src) as z:
        for info in z.infolist():
            target = os.path.realpath(os.path.join(root, info.filename))
            if not target.startswith(root + os.sep) and target != root:
                raise SystemExit(f'Опасный путь в архиве {src}: {info.filename}')
        z.extractall(dst)


def copy(src, dst):
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    shutil.copyfile(src, dst)


def find(folder, name):
    for root, _, files in os.walk(folder):
        if name in files:
            return os.path.join(root, name)
    raise SystemExit(f'Не найден {name} в {folder}')


def glb_images(path):
    data = open(path, 'rb').read()
    n, _ = struct.unpack_from('<II', data, 12)
    doc = json.loads(data[20:20 + n])
    blob = data[20 + n + 8:]
    for im in doc.get('images', []):
        view = doc['bufferViews'][im['bufferView']]
        start = view.get('byteOffset', 0)
        yield im.get('name', 'image'), im['mimeType'], blob[start:start + view['byteLength']]


def metallic_smoothness(src, dst, size):
    """glTF/ORM: G = шероховатость, B = металл  ->  URP: RGB = металл, A = гладкость."""
    im = Image.open(src).convert('RGB').resize((size, size), Image.LANCZOS)
    _, rough, metal = im.split()
    smooth = rough.point(lambda v: 255 - v)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    Image.merge('RGBA', (metal, metal, metal, smooth)).save(dst, optimize=True)


def occlusion(src, dst, size):
    im = Image.open(src).convert('RGB').resize((size, size), Image.LANCZOS)
    ao = im.split()[0]
    Image.merge('RGB', (ao, ao, ao)).save(dst, quality=88)


def write_metas():
    made = 0
    for root, dirs, files in os.walk(ASSETS):
        dirs[:] = [d for d in dirs if not d.endswith('~')]     # такие папки Unity не читает
        rel_root = os.path.relpath(root, PROJECT).replace(os.sep, '/')
        entries = [(f, False) for f in files if not f.endswith('.meta')] + [(d, True) for d in dirs]
        for name, is_dir in entries:
            meta = os.path.join(root, name + '.meta')
            if os.path.exists(meta):
                continue
            guid = hashlib.md5(f'kotd:{rel_root}/{name}'.encode()).hexdigest()
            with open(meta, 'w', newline='\n') as f:
                f.write(f'fileFormatVersion: 2\nguid: {guid}\n' + ('folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n' if is_dir else ''))
            made += 1
    seen = {}
    for root, _, files in os.walk(ASSETS):
        for f in files:
            if f.endswith('.meta'):
                p = os.path.join(root, f)
                guid = [line.split()[1] for line in open(p, encoding='utf-8') if line.startswith('guid:')][0]
                if guid in seen:
                    raise SystemExit(f'Повтор GUID: {p} и {seen[guid]}')
                seen[guid] = p
                if not os.path.exists(p[:-5]):
                    os.remove(p)
    print(f'.meta: создано {made}, всего {len(seen)}, повторов нет')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--work', required=True)
    ap.add_argument('--skip-blender', action='store_true', help='взять готовый <work>/hero2 вместо запуска конвертеров')
    ap.add_argument('--metas-only', action='store_true')
    a = ap.parse_args()
    if a.metas_only:
        return write_metas()
    x = os.path.join(a.work, 'x')
    os.makedirs(x, exist_ok=True)
    for folder, names in ARCHIVES.items():
        for n in names:
            unpack(f'{REPO}/{folder}/{n}.zip', f"{x}/{folder.replace('/', '__')}__{n}")
    unpack(f'{REPO}/Enemies/Zombies/01_Ordinary/Textures_And_Docs.zip', f'{x}/Enemies__Zombies__01_Ordinary__Textures_And_Docs')

    copied = 0
    for n in ARCHIVES['Map']:
        base = f'{x}/Map__{n}/Assets/Veyrholm'
        for root, _, files in os.walk(base):
            for f in files:
                rel = os.path.relpath(os.path.join(root, f), base).replace(os.sep, '/')
                if rel.startswith('MapData/Planning8m') and not rel.endswith('stream.csv') or f.endswith(SKIP_MAP):
                    continue
                copy(os.path.join(root, f), f'{ASSETS}/Veyrholm/{rel}')
                copied += 1
    print('Вейрхольм: файлов', copied)

    hero = f'{a.work}/hero2'
    if not a.skip_blender:
        subprocess.check_call([sys.executable, '-I', f'{HERE}/hero_convert.py', REPO, x, hero])
        subprocess.check_call([sys.executable, '-I', f'{HERE}/hero_inplace.py', x, f'{hero}/anim'])
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_structures.py', f'{ASSETS}/Kingdom/Buildings/FBX'])
    H = f'{ASSETS}/Kingdom/Characters/Hero'
    copy(f'{hero}/Hero_Knight.fbx', f'{H}/Hero_Knight.fbx')
    copy(f'{hero}/Color.jpg', f'{H}/Textures/Hero_BaseColor.jpg')
    copy(f'{hero}/NormalGL.png', f'{H}/Textures/Hero_Normal.png')
    copy(f'{hero}/Equipment_BaseColor.jpg', f'{H}/Textures/Equipment_BaseColor.jpg')
    metallic_smoothness(f'{hero}/ORM.jpg', f'{H}/Textures/Hero_MetallicSmoothness.png', 1024)
    occlusion(f'{hero}/ORM.jpg', f'{H}/Textures/Hero_Occlusion.jpg', 1024)
    metallic_smoothness(f'{hero}/Equipment_MetalRough.png', f'{H}/Textures/Equipment_MetallicSmoothness.png', 1024)
    for f in sorted(os.listdir(f'{hero}/anim')):
        if f.endswith('.fbx'):
            copy(f'{hero}/anim/{f}', f'{H}/Animations/{f}')
    ready = f'{x}/Hero__Knight_Ready_Movement_Interactions'
    for f in ('01_Locomotion/Idle_relaxed.fbx', '03_Interactions/Action_interact.fbx', '03_Interactions/Action_pick_up_from_a_table.fbx'):
        copy(f'{ready}/{f}', f'{H}/Animations/{os.path.basename(f)}')
    for i in (1, 2, 3):
        copy(f'{x}/Hero__Knight_Four_Separate_Attacks_FBX/Animations/Attack_0{i}.fbx', f'{H}/Animations/Attack_0{i}.fbx')
    for s in ('Front', 'Left', 'Right', 'Back'):
        copy(f'{x}/Hero__Knight_Shield_Hit_Reactions_FBX/Animations/Shield_Hit_{s}.fbx', f'{H}/Animations/Shield_Hit_{s}.fbx')

    Z = f'{ASSETS}/Kingdom/Characters/Zombies'
    for kind, (archive, fbx) in ZOMBIES.items():
        src = f'{REPO}/Enemies/Zombies/01_Ordinary' if archive is None else f'{x}/Enemies__Zombies__{archive}'
        copy(find(src, fbx), f'{Z}/{kind}/Zombie_{kind}.fbx')
        if kind == 'Ordinary':
            docs = f'{x}/Enemies__Zombies__01_Ordinary__Textures_And_Docs'
            copy(find(docs, 'Zombie_BaseColor_Enhanced.jpg'), f'{Z}/{kind}/Zombie_{kind}_BaseColor.jpg')
            copy(find(docs, 'Zombie_Normal_Enhanced.png'), f'{Z}/{kind}/Zombie_{kind}_Normal.png')
            metallic_smoothness(find(docs, 'Zombie_ORM_Enhanced.jpg'), f'{Z}/{kind}/Zombie_{kind}_MetallicSmoothness.png', 1024)
        elif kind == 'Fast':
            images = list(glb_images(find(src, 'Fast_Zombie.glb')))
            name, mime, data = images[0]
            ext = 'jpg' if mime == 'image/jpeg' else 'png'
            os.makedirs(f'{Z}/{kind}', exist_ok=True)
            open(f'{Z}/{kind}/Zombie_{kind}_BaseColor.{ext}', 'wb').write(data)
            print('Быстрый зомби: текстур в GLB', [(n, m) for n, m, _ in images])
        else:
            tex = [f for r, _, fs in os.walk(src) for f in fs if f.lower().endswith('basecolor.png')][0]
            copy(find(src, tex), f'{Z}/{kind}/Zombie_{kind}_BaseColor.png')
    # Жители раньше всадника: сбруя красится их палитрой.
    folk, ride, moves = f'{a.work}/villagers', f'{a.work}/rider', f'{a.work}/moves'
    V, R = f'{ASSETS}/Kingdom/Characters/Villagers', f'{ASSETS}/Kingdom/Characters/Horse'
    if not a.skip_blender:
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_villagers.py', REPO, x, folk, 'model,clips'])
    for f in ('Villagers.fbx', 'Villagers_Work.fbx', 'Textures/Villagers_Palette.png'):
        copy(f'{folk}/{os.path.basename(f)}', f'{V}/{f}')
    if not a.skip_blender:
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_rider.py', REPO, x, ride, 'clips,tack'])
    steed = f'{x}/Mounts__Horse_FBX_Unity'
    copy(f'{steed}/RidingHorse.fbx', f'{R}/RidingHorse.fbx')
    copy(f'{steed}/RidingHorse.fbm/Color.jpg', f'{R}/Textures/Horse_BaseColor.jpg')
    copy(f'{steed}/RidingHorse.fbm/NormalGL.png', f'{R}/Textures/Horse_Normal.png')
    copy(f'{x}/Mounts__Horse_Unity_MetallicSmoothness/Horse_MetallicSmoothness.png', f'{R}/Textures/Horse_MetallicSmoothness.png')
    copy(f'{ride}/Horse_Tack.fbx', f'{R}/Horse_Tack.fbx')
    copy(f'{ride}/Hero_Ride.fbx', f'{H}/Animations/Hero_Ride.fbx')
    if not a.skip_blender:
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_hero_moves.py', REPO, x, moves, 'clips'])
    copy(f'{moves}/Hero_Moves.fbx', f'{H}/Animations/Hero_Moves.fbx')

    if not a.skip_blender:
        # Иконки снимаются с уже собранных моделей, поэтому идут последними.
        shots = f'{a.work}/icons'
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_icons.py', ASSETS, shots])
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_ui.py', shots, f'{ASSETS}/Kingdom/UI'])
        subprocess.check_call([sys.executable, '-I', f'{HERE}/build_appicon.py', ASSETS, f'{ASSETS}/Kingdom/UI/AppIcon.png'])
    write_metas()


if __name__ == '__main__':
    main()
