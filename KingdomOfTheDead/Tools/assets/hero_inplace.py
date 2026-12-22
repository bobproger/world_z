"""Делает из FBX-клипов героя варианты «на месте»: перемещение Hips вычитается из кривых, остальное не трогается.

Меняются только ключи Hips/Lcl Translation. Исходные файлы владельца не перезаписываются.
  Walk/Jog/Sprint : вычитается равномерный ход за цикл (скорость задаёт контроллер).
  Attack_04       : вычитается плавный шаг вперёд/вбок; его повторяет CharacterController (с коллизиями).
  Jump            : вычитается дуга полёта и ход вперёд; высоту задаёт физика контроллера.
Запуск: python hero_inplace.py <распакованные архивы> <выходная папка>   (нужен модуль bpy ради парсера FBX)
"""
import array, json, os, sys
import bpy  # noqa: F401  (регистрирует addon_utils)
import addon_utils

addon = [m.__file__ for m in addon_utils.modules() if m.__name__ == 'io_scene_fbx'][0]
sys.path.insert(0, os.path.dirname(os.path.dirname(addon)))
from io_scene_fbx import parse_fbx, encode_bin, data_types

TICKS = 46186158000
SCALE = 1.8 / 0.976
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
unpacked, out = args[:2]
os.makedirs(out, exist_ok=True)
ready = f'{unpacked}/Hero__Knight_Ready_Movement_Interactions'
attacks = f'{unpacked}/Hero__Knight_Four_Separate_Attacks_FBX/Animations'


def smooth(t, a, b):
    k = min(1.0, max(0.0, (t - a) / (b - a)))
    return k * k * (3 - 2 * k)


def arc(t, a, b, h):
    if t <= a or t >= b:
        return 0.0
    k = (t - a) / (b - a)
    return 4 * h * k * (1 - k)


JOBS = {
    'Walk_InPlace': (f'{ready}/01_Locomotion/Walk_forwards.fbx', 'linear'),
    'Jog_InPlace': (f'{ready}/01_Locomotion/Run_jog_forwards.fbx', 'linear'),
    'Sprint_InPlace': (f'{ready}/01_Locomotion/Run_sprint.fbx', 'linear'),
    'Attack_04_InPlace': (f'{attacks}/Attack_04.fbx', 'step'),
    'Jump_InPlace': (f'{ready}/02_Gameplay/Jump_Gameplay_1_5s.fbx', 'jump'),
}


def element_to_encoder(e):
    n = encode_bin.FBXElem(e.id)
    add = {data_types.BOOL: n.add_bool, data_types.CHAR: n.add_char, data_types.INT8: n.add_int8, data_types.INT16: n.add_int16,
           data_types.INT32: n.add_int32, data_types.INT64: n.add_int64, data_types.FLOAT32: n.add_float32, data_types.FLOAT64: n.add_float64,
           data_types.BYTES: n.add_bytes, data_types.STRING: n.add_string, data_types.INT32_ARRAY: n.add_int32_array,
           data_types.INT64_ARRAY: n.add_int64_array, data_types.FLOAT32_ARRAY: n.add_float32_array, data_types.FLOAT64_ARRAY: n.add_float64_array,
           data_types.BOOL_ARRAY: n.add_bool_array, data_types.BYTE_ARRAY: n.add_byte_array}
    for kind, value in zip(e.props_type, e.props):
        add[kind](value)
    n.elems = [element_to_encoder(c) for c in e.elems]
    return n


def hips_curves(root):
    sec = {e.id: e for e in root.elems}
    name = lambda b: b.split(b'\x00\x01')[0].decode()
    models, nodes, curves = {}, {}, {}
    for e in sec[b'Objects'].elems:
        if e.id == b'Model':
            models[e.props[0]] = name(e.props[1])
        elif e.id == b'AnimationCurveNode':
            nodes[e.props[0]] = name(e.props[1])
        elif e.id == b'AnimationCurve':
            curves[e.props[0]] = e
    owner, axis = {}, {}
    for c in sec[b'Connections'].elems:
        a, b = c.props[1], c.props[2]
        if a in nodes and b in models and models[b] == 'Hips' and c.props[3] == b'Lcl Translation':
            owner[a] = True
    for c in sec[b'Connections'].elems:
        a, b = c.props[1], c.props[2]
        if a in curves and b in owner:
            axis[c.props[3].decode()[-1]] = curves[a]
    return axis


report = {}
for target, (source, mode) in JOBS.items():
    root, version = parse_fbx.parse(source)
    axes = hips_curves(root)
    values = {}
    for k, e in axes.items():
        times = [c for c in e.elems if c.id == b'KeyTime'][0].props[0]
        keys = [c for c in e.elems if c.id == b'KeyValueFloat'][0]
        values[k] = (list(t / TICKS for t in times), list(keys.props[0]), keys)
    t = values['X'][0]
    t0, t1 = t[0], t[-1]
    removed = {}
    for k in 'XYZ':
        v = values[k][1]
        delta = v[-1] - v[0]
        if mode == 'linear' and k in 'XY':
            shift = [delta * (x - t0) / (t1 - t0) for x in t]
        elif mode == 'step' and k in 'XY':
            shift = [delta * smooth(x - t0, 0.30, 0.90) for x in t]
        elif mode == 'jump' and k == 'X':
            shift = [delta * smooth(x - t0, 0.30, 0.87) for x in t]
        elif mode == 'jump' and k == 'Z':
            shift = [arc(x - t0, 0.31, 0.87, 0.36 / SCALE) for x in t]
        else:
            continue
        removed[k] = round(max(shift, key=abs) * SCALE, 3)
        new = array.array('f', [a - s for a, s in zip(v, shift)])
        values[k][2].props[0] = new
    encoded = element_to_encoder(root)
    encode_bin.write(f'{out}/{target}.fbx', encoded, version)
    report[target] = dict(source=os.path.basename(source), duration=round(t1 - t0, 4), removed_m=removed,
                          speed_mps=round(removed.get('X', 0) / (t1 - t0), 3) if mode == 'linear' else None)
    print(target, json.dumps(report[target]))
json.dump(report, open(f'{out}/hero_inplace_report.json', 'w'), indent=1)
