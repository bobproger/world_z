"""Движения героя, которых нет в комплекте: прыжок с места и с бега, рубка мечом и топором, удар киркой.

Сделаны на скелете героя, поэтому подходят и жителям. Выход — Hero_Moves.fbx, одна запись на движение.
Рубка: ствол стоит слева-спереди, лезвие идёт справа налево и останавливается в зарубке на его правом боку. Место, куда приходит
лезвие в миг контакта, печатается для каждого движения и повторено в WorkStroke (Core/Combat/WorkStroke.cs): по нему герой встаёт к дереву.
Прыжок: дугу полёта даёт физика, в клипе её нет.
Запуск: python build_hero_moves.py <репозиторий> <распакованные архивы> <выходная папка> [что: clips,strips] [папка для контрольных кадров] [движения через запятую]
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hero_rig import *

WHAT = (args[3] if len(args) > 3 else 'clips').split(',')
PREVIEW = args[4] if len(args) > 4 else None
ONLY = args[5].split(',') if len(args) > 5 else None

# Режущая точка от хвата правой ладони, м: вдоль рукояти и в сторону лезвия. Измерено по моделям.
EDGE = {'sword': (0.52, 0.03), 'axe': (0.55, 0.235), 'pick': (0.484, 0.337)}
HIP = 0.918


def M(f, l, u):
    """Метры игры → единицы скелета."""
    return tuple(v * METRE for v in (f, l, u))


def foot(side, f, l, u=0.039):
    """Смещение стопы, при котором носок оказывается в точке (f, l, u), м."""
    v = joint[side + '_Toes'] - ORIGIN
    return tuple(a * METRE - b for a, b in zip((f, l, u), (v.dot(AHEAD), v.dot(LEFT), v.dot(UP))))


def feet(rf, lf, ry=0, ly=0, rh=0, lh=0):
    return dict(rf=foot('Right', *rf), lf=foot('Left', *lf), ry=(ry,), ly=(ly,), rh=(rh,), lh=(lh,))


def strike(tool, at, along, edge):
    """Правая ладонь, при которой режущая точка инструмента стоит в at (м), рукоять смотрит в along, лезвие — в edge."""
    z, x = EDGE[tool]
    b = Vector(along).normalized()
    e = Vector(edge)
    e = (e - b * e.dot(b)).normalized()
    return dict(r=M(*(Vector(at) - b * z - e * x)), rb=tuple(b), re=tuple(e))


# ---------------------------------------------------------------- прыжки
def jumps():
    made = []
    # Меч и щит держит как в спокойной стойке: клип начинается и кончается в ней.
    calm = dict(STAND)

    def arms(r, l, rb=(1, 0, 0.1), lb=(1, 0, 0.1), re=(0.1, 0.1, -1), le=(0.1, -0.1, -1)):
        return dict(r=M(*r), l=M(*l), rb=rb, lb=lb, re=re, le=le)
    # ---- с места: присел, толкнулся обеими, подобрал ноги, вытянул их к земле, погасил удар коленями
    dip = dict(hips=M(-0.05, 0, -0.17), hrot=(0, 16, 0), torso=(0, 30, 0), look=(0, 8), **arms((-0.22, -0.40, 0.72), (-0.20, 0.40, 0.74), rb=(0.90, -0.10, -0.42), re=(-0.42, 0.10, -0.90), lb=(0.90, 0.10, -0.42), le=(-0.42, -0.10, -0.90)), **feet((0.12, -0.19), (0.12, 0.19), -4, 4, 6, 6))
    push = dict(hips=M(0.03, 0, 0.05), hrot=(0, 2, 0), torso=(0, 4, 0), look=(0, -2), **arms((0.34, -0.34, 1.16), (0.30, 0.34, 1.18), rb=(0.62, -0.20, 0.76), re=(0.76, 0.10, -0.62), lb=(0.62, 0.10, 0.76), le=(0.76, -0.10, -0.62)), **feet((0.12, -0.19), (0.12, 0.19), -4, 4, 38, 38))
    tuck = dict(hips=M(0.0, 0, 0.0), hrot=(0, 10, 0), torso=(0, 18, 0), look=(0, 8), **arms((0.26, -0.42, 1.12), (0.26, 0.40, 1.12), rb=(0.70, -0.42, 0.56), re=(0.60, 0.10, -0.78), lb=(0.70, 0.30, 0.60), le=(0.62, -0.10, -0.76)), **feet((0.17, -0.17, 0.33), (-0.04, 0.17, 0.26), -4, 4, 30, 42))
    fall = dict(hips=M(-0.02, 0, 0.0), hrot=(0, 8, 0), torso=(0, 16, 0), look=(0, 16), **arms((0.18, -0.50, 1.06), (0.18, 0.48, 1.06), rb=(0.76, -0.56, 0.30), re=(0.32, 0.05, -0.94), lb=(0.76, 0.44, 0.34), le=(0.36, -0.05, -0.92)), **feet((0.17, -0.18, 0.09), (0.09, 0.18, 0.07), -4, 4, 2, 10))
    touch = dict(hips=M(-0.03, 0, -0.05), hrot=(0, 10, 0), torso=(0, 20, 0), look=(0, 14), **arms((0.20, -0.46, 0.98), (0.20, 0.44, 0.98), rb=(0.84, -0.46, 0.18), re=(0.18, 0.05, -0.98), lb=(0.84, 0.36, 0.22), le=(0.24, -0.05, -0.96)), **feet((0.17, -0.19), (0.10, 0.19), -4, 4, 0, 4))
    sink = dict(hips=M(-0.09, 0, -0.27), hrot=(0, 22, 0), torso=(0, 40, 0), look=(0, 14), **arms((0.24, -0.38, 0.72), (0.24, 0.38, 0.72), rb=(0.97, -0.20, -0.05), re=(-0.05, 0.05, -1), lb=(0.97, 0.16, -0.02), le=(0.02, -0.05, -1)), **feet((0.17, -0.19), (0.10, 0.19), -4, 4, 0, 8))
    rise = dict(hips=M(-0.03, 0, -0.08), hrot=(0, 8, 0), torso=(0, 14, 0), look=(0, 8), **arms((0.14, -0.33, 0.80), (0.14, 0.33, 0.80)), **feet((0.15, -0.19), (0.11, 0.19), -2, 2, 0, 2))
    made.append(bake('Jump_Up', 1.45, [(0, calm), (0.12, dip), (0.20, push), (0.35, dict(tuck, hips=M(0.02, 0, 0.03))), (0.58, tuck), (0.80, fall), (0.92, touch), (1.03, sink), (1.22, rise), (1.45, calm)]))

    # ---- с бега: толчок одной ногой, другая выносится коленом вперёд, приземление на неё и дальше в бег
    def leap(name, off):
        """off — толчковая: +1 левая, −1 правая."""
        def legs(front, back):
            """front, back: (вперёд, вверх, пятка) носка; front — нога, вынесенная вперёд, back — толчковая."""
            side = 0.125
            f = dict(zip(('at', 'heel'), ((front[0], side * -off, front[1]), front[2])))
            b = dict(zip(('at', 'heel'), ((back[0], side * off, back[1]), back[2])))
            right, left = (f, b) if off > 0 else (b, f)
            return feet(right['at'], left['at'], -3, 3, right['heel'], left['heel'])

        def swing(k):
            """Руки против ног: k=1 — рука со стороны толчковой ноги впереди."""
            s = k * off      # +1 — вперёд идёт левая
            right = 0.10 - 0.24 * s, 0.10 + 0.24 * s
            up = 0.045
            return arms((right[0], -0.40, 0.99 - up * s), (right[1], 0.39, 1.00 + up * s), rb=(0.80, -0.36, 0.48 - 0.30 * s), re=(0.46, 0.05, -0.86), lb=(0.86, 0.20, 0.42 + 0.2 * s), le=(0.44, -0.10, -0.88))
        t = off
        start = dict(hips=M(0.0, 0, -0.075), hrot=(2 * t, 10, 0), torso=(-9 * t, 15, 0), look=(0, 4), **swing(-0.3), **legs((-0.22, 0.27, 55), (0.13, 0.039, 0)))
        push = dict(hips=M(0.05, 0, 0.005), hrot=(-5 * t, 7, 0), torso=(8 * t, 9, 0), look=(0, 0), **swing(0.9), **legs((0.30, 0.47, 12), (-0.39, 0.075, 58)))
        split = dict(hips=M(0.03, 0, 0.03), hrot=(-7 * t, 7, 0), torso=(12 * t, 11, 0), look=(0, 2), **swing(1.15), **legs((0.47, 0.42, 4), (-0.60, 0.36, 74)))
        glide = dict(hips=M(0.01, 0, 0.02), hrot=(-6 * t, 9, 0), torso=(10 * t, 14, 0), look=(0, 8), **swing(1.0), **legs((0.46, 0.31, -4), (-0.46, 0.42, 72)))
        reach = dict(hips=M(-0.01, 0, 0.0), hrot=(-5 * t, 10, 0), torso=(7 * t, 17, 0), look=(0, 12), **swing(0.75), **legs((0.40, 0.10, -14), (-0.30, 0.37, 62)))
        land = dict(hips=M(-0.02, 0, -0.035), hrot=(-3 * t, 12, 0), torso=(4 * t, 20, 0), look=(0, 10), **swing(0.45), **legs((0.33, 0.045, -8), (-0.16, 0.33, 56)))
        catch = dict(hips=M(0.0, 0, -0.125), hrot=(1 * t, 14, 0), torso=(-3 * t, 24, 0), look=(0, 8), **swing(-0.1), **legs((0.02, 0.039, 0), (0.04, 0.27, 40)))
        away = dict(hips=M(0.04, 0, -0.03), hrot=(4 * t, 11, 0), torso=(-8 * t, 17, 0), look=(0, 5), **swing(-0.7), **legs((-0.36, 0.085, 50), (0.26, 0.40, 10)))
        made.append(bake(name, 1.15, [(0, start), (0.10, push), (0.26, split), (0.48, glide), (0.70, reach), (0.82, land), (0.92, catch), (1.04, away), (1.15, away)]))
    leap('Leap_Left', 1)
    leap('Leap_Right', -1)
    return made


# ---------------------------------------------------------------- рубка
# Контакт стоит ровно на кадре: между кадрами поза смешивалась бы с замахом.
LENGTH, CONTACT = 1.0, 14 / 30


def cuts():
    made = []
    # Стойка лесоруба: левая нога впереди, правая сзади, колени согнуты, корпус над ударом.
    stance = feet((-0.17, -0.26), (0.36, 0.15), -30, 6, 14, 0)

    def series(tool, name, reach, keys, grab=0.0):
        """keys: удар сверху-справа (Down) или почти плоский (Flat). Начало и конец в одной позе: удары идут подряд без рывка."""
        made.append(bake(name, LENGTH, keys, grab=grab))

    two = dict(hold=(1,), fist=(1, 1))
    guard = dict(l=M(0.02, 0.47, 0.98), lb=(0.72, 0.30, 0.62), le=(0.62, -0.10, -0.78), lpole=(-0.75, 0.55, -0.40))      # щит отведён: не мешает замаху
    for tool, prefix, more, grab in (('axe', 'Axe', two, -0.135), ('sword', 'Cut', guard, 0.0)):
        at = (1.10, 0.0, 0.48)
        z, x = EDGE[tool]
        # Удар сверху-справа вниз-налево.
        down = dict(hips=M(-0.03, 0.01, -0.17), hrot=(8, 20, 0), torso=(16, 48, -4), look=(4, 26), **strike(tool, at, (0.95, 0.03, -0.31), (0.0, 0.80, -0.60)), **stance)
        sunk = dict(down)
        ready = dict(hips=M(-0.03, 0, -0.11), hrot=(-6, 12, 0), torso=(-16, 26, 0), look=(4, 22), r=M(0.40, -0.26, 0.94), rb=(0.80, -0.30, 0.52), re=(0.42, 0.75, -0.40), **stance)
        over = dict(hips=M(-0.05, -0.02, -0.05), hrot=(-24, 2, 0), torso=(-58, 4, 6), look=(2, 20), r=M(0.02, -0.40, 1.47), rb=(-0.55, -0.34, 0.76), re=(0.60, 0.35, 0.62), **stance)
        mid = dict(hips=M(-0.02, 0, -0.12), hrot=(-10, 12, 0), torso=(-32, 28, 2), look=(3, 24), r=M(0.46, -0.34, 1.06), rb=(0.62, -0.60, 0.50), re=(0.55, 0.72, -0.30), **stance)
        # Почти плоский удар справа налево: выбирает дно зарубки.
        flat = dict(hips=M(-0.04, 0.02, -0.21), hrot=(10, 22, 0), torso=(18, 52, -4), look=(4, 28), **strike(tool, at, (0.97, -0.03, -0.24), (0.03, 0.99, -0.10)), **stance)
        side = dict(hips=M(-0.05, -0.02, -0.12), hrot=(-26, 10, 0), torso=(-70, 22, 4), look=(2, 24), r=M(0.10, -0.42, 1.02), rb=(-0.30, -0.82, 0.48), re=(0.90, -0.10, 0.36), **stance)
        sweep = dict(hips=M(-0.04, 0, -0.17), hrot=(-10, 16, 0), torso=(-36, 38, 2), look=(3, 26), r=M(0.46, -0.34, 0.80), rb=(0.66, -0.74, 0.06), re=(0.70, 0.66, -0.06), **stance)
        for part, back, half, hit in (('Down', over, mid, down), ('Flat', side, sweep, flat)):
            freed = dict(ready, r=tuple(a + (b - a) * 0.42 for a, b in zip(hit['r'], ready['r'])), rb=tuple(a + (b - a) * 0.3 for a, b in zip(hit['rb'], ready['rb'])), re=tuple(a + (b - a) * 0.3 for a, b in zip(hit['re'], ready['re'])),
                         torso=(2, 40, -2), hips=M(-0.03, 0.01, -0.16), hrot=(3, 18, 0), look=(4, 25))
            keys = [(0, ready), (8 / 30, back), (9 / 30, back), (12 / 30, half), (CONTACT, hit, True), (17 / 30, hit), (22 / 30, freed), (LENGTH, ready)]
            series(tool, f'{prefix}_{part}', at, [(k[0], dict(k[1], **more)) + tuple(k[2:]) for k in keys], grab)
    # ---- кирка: из-за головы вниз (низкий камень) и вперёд (бок валуна)
    low = dict(hips=M(-0.07, 0, -0.22), hrot=(0, 26, 0), torso=(3, 58, 0), look=(0, 30), **strike('pick', (0.98, 0.0, 0.30), (0.96, 0.02, -0.26), (-0.26, 0.0, -0.97)), **stance)
    high = dict(hips=M(-0.01, 0, -0.14), hrot=(4, 12, 0), torso=(8, 32, 0), look=(0, 18), **strike('pick', (1.05, 0.0, 0.78), (0.88, 0.04, 0.42), (0.43, 0.0, -0.90)), **stance)
    lifted = dict(hips=M(-0.03, 0, -0.02), hrot=(-6, -4, 0), torso=(-18, -8, 2), look=(0, 14), r=M(0.10, -0.17, 1.66), rb=(-0.62, -0.06, 0.78), re=(0.78, 0.04, 0.62), rpole=(0.35, -0.90, 0.10), lpole=(0.45, 0.85, 0.10), **stance)
    above = dict(hips=M(-0.02, 0, -0.08), hrot=(-2, 8, 0), torso=(-6, 16, 0), look=(0, 20), r=M(0.42, -0.12, 1.42), rb=(0.42, 0.0, 0.90), re=(0.90, 0.0, -0.42), rpole=(-0.20, -0.95, -0.15), lpole=(-0.10, 0.95, -0.15), **stance)
    rest = dict(hips=M(-0.04, 0, -0.12), hrot=(-2, 14, 0), torso=(-6, 30, 0), look=(0, 24), r=M(0.42, -0.16, 0.92), rb=(0.86, 0.10, 0.36), re=(0.36, 0.05, -0.92), rpole=(-0.7, -0.6, -0.5), lpole=(-0.7, 0.6, -0.5), **stance)
    for name, hit in (('Pick_Low', low), ('Pick_High', high)):
        jerk = dict(rest, r=tuple(a + (b - a) * 0.45 for a, b in zip(hit['r'], rest['r'])), rb=tuple(a + (b - a) * 0.35 for a, b in zip(hit['rb'], rest['rb'])), re=tuple(a + (b - a) * 0.35 for a, b in zip(hit['re'], rest['re'])),
                    torso=tuple(a + (b - a) * 0.4 for a, b in zip(hit['torso'], rest['torso'])), hips=tuple(a + (b - a) * 0.4 for a, b in zip(hit['hips'], rest['hips'])), hrot=tuple(a + (b - a) * 0.4 for a, b in zip(hit['hrot'], rest['hrot'])))
        keys = [(0, rest), (8 / 30, lifted), (9 / 30, lifted), (12 / 30, above), (CONTACT, hit, True), (17 / 30, hit), (22 / 30, jerk), (LENGTH, rest)]
        made.append(bake(name, LENGTH, [(k[0], dict(k[1], rpole=k[1].get('rpole', (-0.7, -0.6, -0.5)), lpole=k[1].get('lpole', (-0.7, 0.6, -0.5)), **two)) + tuple(k[2:]) for k in keys], grab=-0.135))
    # ---- меч по камню: сверху одной рукой, лезвие высекает искры и отскакивает
    chip = dict(hips=M(-0.06, 0, -0.18), hrot=(4, 22, 0), torso=(10, 48, 0), look=(0, 26), **strike('sword', (1.00, 0.0, 0.42), (0.97, 0.03, -0.24), (-0.24, 0.0, -0.97)), **stance)
    raised = dict(hips=M(-0.03, 0, -0.04), hrot=(-10, -2, 0), torso=(-28, -4, 3), look=(0, 16), r=M(0.02, -0.30, 1.58), rb=(-0.55, -0.16, 0.82), re=(0.82, 0.05, 0.56), rpole=(0.20, -0.95, 0.05), **stance)
    downward = dict(hips=M(-0.03, 0, -0.10), hrot=(-3, 10, 0), torso=(-10, 20, 0), look=(0, 22), r=M(0.42, -0.22, 1.36), rb=(0.50, -0.05, 0.86), re=(0.86, 0.02, -0.50), rpole=(-0.20, -0.95, -0.15), **stance)
    poised = dict(hips=M(-0.04, 0, -0.11), hrot=(-2, 12, 0), torso=(-8, 26, 0), look=(0, 22), r=M(0.42, -0.24, 0.94), rb=(0.86, 0.04, 0.44), re=(0.44, 0.04, -0.86), **stance)
    bounce = dict(poised, r=tuple(a + (b - a) * 0.4 for a, b in zip(chip['r'], poised['r'])), rb=(0.90, 0.02, 0.24), re=(0.24, 0.02, -0.94), torso=(6, 40, 0), hips=M(-0.05, 0, -0.16), hrot=(2, 18, 0))
    keys = [(0, poised), (8 / 30, raised), (9 / 30, raised), (12 / 30, downward), (CONTACT, chip, True), (15 / 30, chip), (19 / 30, bounce), (LENGTH, poised)]
    made.append(bake('Cut_Rock', LENGTH, [(k[0], dict(k[1], rpole=k[1].get('rpole', (-0.7, -0.6, -0.5)), **guard)) + tuple(k[2:]) for k in keys]))
    return made


TOOL = {'Cut': 'sword', 'Axe': 'axe', 'Pick': 'pick'}


def measure(made):
    """Где на самом деле лезвие в миг контакта, м: вперёд, влево, вверх. Это числа для WorkStroke."""
    for a in made:
        kind = TOOL.get(a.name.split('_')[0])
        if kind is None:
            continue
        rig.animation_data.action = a
        z, x = EDGE[kind]
        for t in (CONTACT, CONTACT + 0.1):
            f = t * FPS
            scene.frame_set(int(f), subframe=f - int(f))
            m = WORLD @ rig.pose.bones['Right_Hand'].matrix @ GRIP['Right']
            p = m @ Vector((x * METRE, 0, z * METRE)) - ORIGIN
            shoulder = WORLD @ rig.pose.bones['Spine'].head - ORIGIN
            print(a.name, f'{t:.2f} с: лезвие', [round(p.dot(v) / METRE, 3) for v in (AHEAD, LEFT, UP)], 'поясница', [round(shoulder.dot(v) / METRE, 3) for v in (AHEAD, LEFT, UP)])


# ---------------------------------------------------------------- контрольные кадры
def dress():
    """Одевает скелет: рыцарь, меч, щит, топор и кирка, как в hero_convert.py."""
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=f'{REPO}/Hero/UserHero_Compatibility.glb', bone_heuristic='BLENDER', guess_original_bind_pose=True)
    new = [o for o in scene.objects if o not in before]
    other = next(o for o in new if o.type == 'ARMATURE')
    body = next(o for o in new if o.type == 'MESH' and o.find_armature() is other)
    body.parent = rig
    for m in body.modifiers:
        if m.type == 'ARMATURE':
            m.object = rig
    for o in new:
        if o is not body:
            bpy.data.objects.remove(o)
    out = {}

    def attach(name, o, owner, basis):
        o.parent, o.parent_type, o.parent_bone = rig, 'BONE', owner
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.matrix_basis = basis
        out[name] = o

    def load(path):
        old = set(scene.objects)
        (bpy.ops.import_scene.gltf if path.endswith('.glb') else bpy.ops.import_scene.fbx)(filepath=path)
        o = [x for x in scene.objects if x not in old and x.type == 'MESH'][0]
        if path.endswith('.fbx'):
            o.data.transform(o.matrix_world)
        return o
    attach('sword', load(f'{REPO}/Hero/Sword.glb'), 'Right_Hand', Matrix.Translation((0, -bone['Right_Hand'].length, 0)) @ Matrix(json.load(open(f'{UNPACKED}/Hero__Knight_Four_Separate_Attacks_FBX/Sockets/Regular_Sword.json'))))
    attach('shield', load(f'{REPO}/Hero/Shield.glb'), 'Left_Hand', Matrix(json.load(open(f'{UNPACKED}/Hero__Knight_Shield_Hit_Reactions_FBX/Shield_Socket_Blender.json'))['matrix_basis']))
    models = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Kingdom', 'Buildings', 'FBX')
    for name, file in (('axe', 'KD_Axe'), ('pick', 'KD_Pickaxe')):
        attach(name, load(f'{models}/{file}.fbx'), 'Right_Hand', Matrix.Translation((0, -bone['Right_Hand'].length, 0)) @ GRIP['Right'] @ Matrix.Scale(METRE, 4))
    return out


def paint(name, color):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (*color, 1)
    m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 1
    return m


def post(at, radius, height, color):
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=radius * METRE, depth=height * METRE, location=P(*[v * METRE for v in (at[0], at[1], at[2] + height / 2)]))
    o = bpy.context.object
    o.data.materials.append(paint('post', color))
    return o


def strips(made):
    if ONLY:
        made = [a for a in made if a.name in ONLY]
    gear = dress()
    light(5, (250, 300))
    scene.render.threads_mode, scene.render.threads = 'FIXED', 3
    ground = bpy.data.meshes.new('Ground')
    ground.from_pydata([P(-3, -3, 0), P(3, -3, 0), P(3, 3, 0), P(-3, 3, 0)], [], [(0, 1, 2, 3)])
    ground.materials.append(paint('g', (0.30, 0.34, 0.26)))
    floor = bpy.data.objects.new('Ground', ground)
    scene.collection.objects.link(floor)
    os.makedirs(f'{PREVIEW}/strip', exist_ok=True)
    n = 11
    for a in made:
        rig.animation_data.action = a
        kind = TOOL.get(a.name.split('_')[0])
        for name, o in gear.items():
            o.hide_render = not (name == (kind or 'sword') or name == 'shield' and kind in (None, 'sword'))
        target = None
        if kind in ('axe', 'sword'):
            target = post((1.10, 0.30, 0), 0.30, 2.4, (0.35, 0.24, 0.15))
        if a.name in ('Pick_Low', 'Pick_High', 'Cut_Rock'):
            if target:
                bpy.data.objects.remove(target)
            target = post((1.30, 0, 0), 0.36, {'Pick_Low': 0.30, 'Pick_High': 0.84, 'Cut_Rock': 0.42}[a.name], (0.45, 0.46, 0.45))
        length = a.frame_range[1] / FPS
        jump = {'Jump_Up': (0.20, 0.92), 'Leap_Left': (0.10, 0.82), 'Leap_Right': (0.10, 0.82)}.get(a.name)
        for i in range(n):
            t = length * i / (n - 1)
            if kind and i == round((n - 1) * CONTACT / LENGTH):
                t = CONTACT
            f = t * FPS
            scene.frame_set(int(f), subframe=f - int(f))
            lift = 0.0
            if jump and jump[0] < t < jump[1]:
                k = (t - jump[0]) / (jump[1] - jump[0])
                lift = 0.8 * 4 * k * (1 - k)
            floor.location.z = -lift * METRE
            for view, at in (('side', P(0.25, -2.9, 0.62)), ('front', P(-2.0, -1.5, 1.25) if kind else P(2.4, 1.3, 0.85))):
                look = P(0.25, 0, 0.50) if kind else P(0.02, 0, 0.34)
                camera(at, look, ortho=1.45 if kind else 1.75)
                scene.render.filepath = f'{PREVIEW}/strip/{a.name}_{view}_{i}.png'
                bpy.ops.render.render(write_still=True)
        if target:
            bpy.data.objects.remove(target)


prepare()
made = jumps() + cuts()
measure(made)
if 'strips' in WHAT:
    strips(made)
if 'clips' in WHAT:
    export_clips(made, f'{OUT}/Hero_Moves.fbx')
