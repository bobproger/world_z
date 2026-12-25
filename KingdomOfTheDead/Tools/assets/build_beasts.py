"""Олень и кабан: живые тела из открытых моделей, шерсть и движения.

Тела (CC BY 4.0): олень — «Walk Deer» (Eseyeyo), кабан — «Pig» (bokadigimon), пропорции переделаны под дикого зверя.
Походки: шаг оленя — из его же модели; шаг и галоп — «Horse Walk», «Horse Run Cycle On Place» (creatureanimator, CC BY 4.0),
снятые по точкам в motion/horse_gaits.json. Имена костей прежние, поэтому падение и туши работают без изменений.
Морда смотрит в −Y, верх +Z, метры.

  python -I build_beasts.py deer|boar <модель.glb> <папка Animals>
"""
import json, math, os, sys
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

KIND, SOURCE, OUT = sys.argv[-3:] if __name__ == '__main__' else ('', '', '')
FPS = 30
AHEAD, SIDE, UP = Vector((0, -1, 0)), Vector((1, 0, 0)), Vector((0, 0, 1))
rng = np.random.default_rng(11)


def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def pitch(d):
    """Плюс — нос вниз."""
    return Quaternion(SIDE, math.radians(d))


def yaw(d):
    return Quaternion(UP, math.radians(d))


def roll(d):
    return Quaternion(AHEAD, math.radians(d))


def angle(v):
    """Угол направления в плоскости хода: 0 — вниз, плюс — вперёд."""
    return math.atan2(-v[1], -v[2])


# ---------------------------------------------------------------- исходник
class Source:
    def __init__(self, path):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=path)
        self.scene = bpy.context.scene
        self.rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
        self.mesh = max((o for o in bpy.data.objects if o.type == 'MESH'), key=lambda o: len(o.data.vertices))
        self.rig.data.pose_position = 'REST'
        bpy.context.view_layer.update()
        e = self.mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
        c = np.empty(len(e.data.vertices) * 3)
        e.data.vertices.foreach_get('co', c)
        w = np.array(e.matrix_world)
        self.points = c.reshape(-1, 3) @ w[:3, :3].T + w[:3, 3]
        self.rig.data.pose_position = 'POSE'
        self.groups = [g.name for g in self.mesh.vertex_groups]
        self.weights = np.zeros((len(self.points), len(self.groups)), np.float32)
        for v in self.mesh.data.vertices:
            for g in v.groups:
                self.weights[v.index, g.group] = g.weight
        self.faces = [tuple(p.vertices) for p in self.mesh.data.polygons]
        uv = self.mesh.data.uv_layers[0].data
        self.uv = [[tuple(uv[i].uv) for i in p.loop_indices] for p in self.mesh.data.polygons]
        self.rest = {b.name: np.array(self.rig.matrix_world @ b.matrix_local) for b in self.rig.data.bones}

    def weight(self, *names):
        k = [i for i, g in enumerate(self.groups) if any(g.startswith(n) for n in names)]
        return self.weights[:, k].sum(1)

    def bone(self, start):
        return next(n for n in self.rest if n.startswith(start))

    def poses(self, frames, names):
        """Мировые матрицы костей по кадрам."""
        names = {k: self.bone(k) for k in names}
        out = {k: [] for k in names}
        for f in frames:
            self.scene.frame_set(int(f))
            for k, n in names.items():
                out[k].append(np.array(self.rig.matrix_world @ self.rig.pose.bones[n].matrix))
        return {k: np.array(v) for k, v in out.items()}

    def pieces(self):
        """Номер куска на каждую точку: совпадающие точки считаются одной."""
        size = np.ptp(self.points, 0).max()
        key, same = {}, []
        for q in np.round(self.points / size, 6):
            same.append(key.setdefault(tuple(q), len(key)))
        up = list(range(len(key)))

        def top(x):
            while up[x] != x:
                up[x] = up[up[x]]
                x = up[x]
            return x
        for f in self.faces:
            a = top(same[f[0]])
            for i in f[1:]:
                up[top(same[i])] = a
        return np.array([top(s) for s in same])


# ---------------------------------------------------------------- скелет и поза
class Rig:
    """Кости в метрах; поза задаётся мировыми поворотами вокруг суставов."""

    def __init__(self, name, bones):
        data = bpy.data.armatures.new('Rig')
        self.object = bpy.data.objects.new(name + '_Rig', data)
        bpy.context.scene.collection.objects.link(self.object)
        bpy.context.view_layer.objects.active = self.object
        bpy.ops.object.mode_set(mode='EDIT')
        for n, parent, head, tail in bones:
            b = data.edit_bones.new(n)
            b.head, b.tail, b.roll = head, tail, 0
            if parent:
                b.parent = data.edit_bones[parent]
        bpy.ops.object.mode_set(mode='OBJECT')
        self.order = [b[0] for b in bones]
        self.parent = {b[0]: b[1] for b in bones}
        self.joint = {b[0]: Vector(b[2]) for b in bones}
        self.tail = {b[0]: Vector(b[3]) for b in bones}
        self.rest = {b.name: b.matrix_local.copy() for b in data.bones}
        for p in self.object.pose.bones:
            p.rotation_mode = 'QUATERNION'

    def solve(self, shift, turn, fixed):
        world, place = {}, {}
        for n in self.order:
            p = self.parent[n]
            if p is None:
                world[n], place[n] = turn.get(n, Quaternion()), self.joint[n] + shift
                continue
            place[n] = place[p] + world[p] @ (self.joint[n] - self.joint[p])
            q = fixed(n, place, world) if fixed else None
            world[n] = q if q is not None else world[p] @ turn.get(n, Quaternion())
        return world, place

    def clip(self, name, length, pose):
        """pose(t) → (сдвиг корня, {кость: поворот относительно родителя}, правило ног)."""
        action = bpy.data.actions.new(name)
        self.object.animation_data_create()
        self.object.animation_data.action = action
        last = {}
        for f in range(int(round(length * FPS)) + 1):
            world, place = self.solve(*pose(f / FPS))
            for n in self.order:
                p = self.parent[n]
                m = Matrix.Translation(place[n]) @ world[n].to_matrix().to_4x4() @ Matrix.Translation(-self.joint[n]) @ self.rest[n]
                bone = self.object.pose.bones[n]
                if p is None:
                    local = self.rest[n].inverted() @ m
                else:
                    pm = Matrix.Translation(place[p]) @ world[p].to_matrix().to_4x4() @ Matrix.Translation(-self.joint[p]) @ self.rest[p]
                    local = (self.rest[p].inverted() @ self.rest[n]).inverted() @ pm.inverted() @ m
                q = local.to_quaternion()
                if n in last and last[n].dot(q) < 0:
                    q.negate()
                last[n] = q
                bone.rotation_quaternion = q
                bone.keyframe_insert('rotation_quaternion', frame=f)
                bone.location = local.translation
                if p is None or n == 'Hips':
                    bone.keyframe_insert('location', frame=f)
        action.use_fake_user = True


class Leg:
    """Бедро, голень, плюсна и копыто. bend: куда смотрит средний сустав, 1 — вперёд, −1 — назад."""

    def __init__(self, rig, key, bend):
        self.names = [f'{key}_{n}' for n in ('Upper', 'Lower', 'Foot', 'Toe')]
        self.bend = bend
        self.points = [rig.joint[n] for n in self.names] + [rig.tail[self.names[3]]]
        self.l = [math.hypot((b - a).y, (b - a).z) for a, b in zip(self.points, self.points[1:])]
        self.a = [angle(b - a) for a, b in zip(self.points, self.points[1:])]
        self.foot = self.points[4]
        self.hip = self.points[0]

    def solve(self, hip, toe, shank, hoof):
        """hip, toe — мировые места, shank и hoof — углы плюсны и копыта. Возвращает мировые повороты четырёх звеньев."""
        l = self.l
        for step in range(26):
            # Нога короче пути — зверь встаёт на носок: плюсна доворачивается, пока бедро не дотянется.
            d3 = AHEAD * math.sin(shank) - UP * math.cos(shank)
            d4 = AHEAD * math.sin(hoof) - UP * math.cos(hoof)
            v = toe - d4 * l[3] - d3 * l[2] - hip
            f, u = v.dot(AHEAD), v.z
            dist = math.hypot(f, u)
            if dist <= (l[0] + l[1]) * 0.995:
                break
            way = angle(toe - hip)
            shank += clamp(way - shank, -math.radians(2), math.radians(2))
            hoof += clamp(way - hoof, -math.radians(1.2), math.radians(1.2))
        dist = clamp(dist, abs(l[0] - l[1]) + 0.002, (l[0] + l[1]) * 0.999)
        base = math.atan2(f, -u)
        k = math.acos(clamp((l[0] ** 2 + dist ** 2 - l[1] ** 2) / (2 * l[0] * dist), -1, 1))
        a1 = base + k * self.bend
        end = (math.sin(base) * dist - math.sin(a1) * l[0], -math.cos(base) * dist + math.cos(a1) * l[0])
        a2 = math.atan2(end[0], -end[1])
        return [Quaternion(SIDE, -(a - r)) for a, r in zip((a1, a2, shank, hoof), self.a)]


# ---------------------------------------------------------------- походка из живого движения
def periodic(a, phase):
    """Гладкое значение по кругу (Катмулл — Ром)."""
    n = len(a)
    x = (phase % 1.0) * n
    i = int(math.floor(x))
    t = x - i
    p0, p1, p2, p3 = (a[(i + k) % n] for k in (-1, 0, 1, 2))
    return p1 + 0.5 * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)))


class Gait:
    """Снятое движение: путь копыт, углы плюсны и копыта, наклоны туловища, шеи и головы — в долях роста зверя."""

    def __init__(self, points, ground, stance=0.035):
        P = {k: np.array(v, float) for k, v in points.items()}
        self.n = len(P['FL4'])
        self.high = np.mean([P['BL0'][:, 2].mean(), P['BR0'][:, 2].mean()]) - ground
        self.leg = {}
        speed = []
        for k in ('FL', 'FR', 'BL', 'BR'):
            y, z = -P[k + '4'][:, 1] / self.high, (P[k + '4'][:, 2] - ground) / self.high
            low = z < z.min() + stance
            v = np.roll(y, -1) - y
            speed += [-x for x, a, b in zip(v, low, np.roll(low, -1)) if a and b and x < 0]
            self.leg[k] = dict(y=y, z=np.maximum(0, z - z.min()), low=low, shank=np.unwrap([angle(b - a) for a, b in zip(P[k + '2'], P[k + '3'])]), hoof=np.unwrap([angle(b - a) for a, b in zip(P[k + '3'], P[k + '4'])]))
        self.speed = float(np.median(speed))
        self.stride = self.speed * self.n
        for k, g in self.leg.items():
            on = np.nonzero(g['low'])[0]
            # Опора — ровно назад со скоростью земли: копыто не скользит.
            start = next((i for i in on if not g['low'][i - 1]), on[0])
            order = [(start + i) % self.n for i in range(self.n)]
            held = [i for i in range(self.n) if g['low'][order[i]]]
            held = [i for i in held if i <= held[0] + len(held)]
            y = g['y'][order]
            line = np.mean([y[i] + self.speed * i for i in held])
            err = np.array([y[i] - (line - self.speed * i) if i in held else 0 for i in range(self.n)])
            last = held[-1]
            for i in range(last + 1, self.n):
                t = smooth(last, self.n, i)
                err[i] = err[last] * (1 - t) + err[held[0]] * t
            g['y'] = np.empty(self.n)
            g['y'][order] = y - err
            mid = order[held[len(held) // 2]]
            g['centre'] = float(np.mean([g['y'][order[i]] for i in held]))
            g['shank'] -= g['shank'][mid]
            g['hoof'] -= g['hoof'][mid]
            g['duty'] = len(held) / self.n
        tilt = lambda a, b: np.degrees(np.unwrap(np.arctan2(P[a][:, 2] - P[b][:, 2], -(P[a][:, 1] - P[b][:, 1]))))
        self.trunk = {'Hips': -tilt('back', 'croup'), 'Chest': -tilt('withers', 'back'), 'Neck': -tilt('poll', 'withers'), 'Head': -tilt('nose', 'poll')} if 'withers' in P else {}
        self.trunk = {k: v - v.mean() for k, v in self.trunk.items()}
        self.bob = (P['croup'][:, 2] - P['croup'][:, 2].mean()) / self.high if 'croup' in P else np.zeros(self.n)

    def about(self):
        return f"шаг {self.stride:.2f} роста, опора " + ' '.join(f"{k} {g['duty']:.2f}" for k, g in self.leg.items())


HORSE = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'motion', 'horse_gaits.json')))['gaits']


# ---------------------------------------------------------------- шерсть
CUBE = np.random.default_rng(7).random((64, 64, 64)).astype(np.float32)


def noise(p):
    i = np.floor(p).astype(int)
    f = (p - i).astype(np.float32)
    f = f * f * (3 - 2 * f)
    i %= 64
    j = (i + 1) % 64
    out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
                out = out + w * CUBE[(j if a else i)[:, 0], (j if b else i)[:, 1], (j if c else i)[:, 2]]
    return out


def surface(o, size, part, shade):
    """Для каждой точки картинки: место на теле, нормаль, номер куска и затенение."""
    me = o.data
    me.calc_loop_triangles()
    uv = np.empty(len(me.loops) * 2)
    me.uv_layers[0].data.foreach_get('uv', uv)
    uv = uv.reshape(-1, 2) * size
    co = np.array([v.co[:] for v in me.vertices])
    nn = np.array([v.normal[:] for v in me.vertices])
    at = np.zeros((size, size, 3), np.float32)
    no = np.zeros((size, size, 3), np.float32)
    own = np.full((size, size), -1, int)
    dim = np.ones((size, size), np.float32)
    for t in me.loop_triangles:
        q, ids = uv[list(t.loops)], list(t.vertices)
        x0, y0 = np.maximum(np.floor(q.min(0)).astype(int) - 3, 0)
        x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int) + 4, size)
        if x1 <= x0 or y1 <= y0:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
        d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
        if abs(d) < 1e-7:
            continue
        a = ((q[1, 1] - q[2, 1]) * (gx - q[2, 0]) + (q[2, 0] - q[1, 0]) * (gy - q[2, 1])) / d
        b = ((q[2, 1] - q[0, 1]) * (gx - q[2, 0]) + (q[0, 0] - q[2, 0]) * (gy - q[2, 1])) / d
        c = 1 - a - b
        inside = np.minimum(np.minimum(a, b), c)
        s = np.s_[y0:y1, x0:x1]
        put = (inside > -3.0 / max(math.sqrt(abs(d)), 1.5)) & ((own[s] == -1) | (inside >= 0))
        w = np.stack([a, b, c], -1)[put]
        at[s][put], no[s][put], own[s][put], dim[s][put] = w @ co[ids], w @ nn[ids], part[ids[0]], w @ shade[ids]
    return at, no, own, dim


def hidden(o, rays=26, far=0.5):
    """Насколько точка закрыта телом: подмышки, пах, под брюхом."""
    me = o.data
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
    ways = rng.normal(size=(rays, 3))
    ways /= np.linalg.norm(ways, axis=1)[:, None]
    out = np.ones(len(me.vertices))
    for v in me.vertices:
        n, hit = v.normal, 0.0
        for w in ways:
            w = Vector(w)
            if w.dot(n) < 0:
                w = -w
            r = tree.ray_cast(v.co + n * 0.004, w, far)
            if r[0] is not None:
                hit += (1 - r[3] / far) * w.dot(n) * 2
        out[v.index] = 1 - clamp(hit / rays)
    return out


def fur(P, N, high, coarse=1.0, down=0.36):
    """Волос лежит от морды к хвосту и вниз, на ногах — вниз. Возвращает мелкий волос, пряди и направление."""
    N = N / np.maximum(np.linalg.norm(N, axis=1), 1e-5)[:, None]
    leg = np.clip(1.25 - P[:, 2] / (high * down), 0, 1)[:, None]
    D = np.array([[0, 1, -.38]]) * (1 - leg) + np.array([[0, .12, -1]]) * leg
    D = D - N * (D * N).sum(1)[:, None]
    D /= np.maximum(np.linalg.norm(D, axis=1), 1e-4)[:, None]
    D = D + np.stack([noise(P * 7 + k * 9.7) - .5 for k in range(3)], -1) * .55
    hair = sum(noise(P * 230 / coarse + D * (k * 1.1) + 31) for k in range(-6, 7)) / 13
    lock = sum(noise(P * 62 / coarse + D * (k * .85) + 11) for k in range(-4, 5)) / 9
    return np.clip((hair - .5) * 5.2, -1, 1), np.clip((lock - .5) * 4.0, -1, 1), D


def mix(a, b, t):
    return a + (np.asarray(b, float) - a) * t[:, None]


def picture(path, out, seen):
    """Поля между развёртками закрашиваются соседями: издали швов не видно."""
    fill, have = out.copy(), seen.copy()
    for _ in range(10):
        acc, cnt = np.zeros_like(fill), np.zeros(have.shape)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            h = np.roll(have, (dy, dx), (0, 1))
            acc += np.roll(fill, (dy, dx), (0, 1)) * h[..., None]
            cnt += h
        new = ~have & (cnt > 0)
        fill[new] = acc[new] / cnt[new][:, None]
        have |= new
    fill[~have] = out[seen].mean(0)
    a = np.ones(out.shape[:2] + (4,), np.float32)
    a[..., :3] = np.clip(fill / 255, 0, 1)
    im = bpy.data.images.new('coat', out.shape[1], out.shape[0])
    im.pixels.foreach_set(a.ravel())
    im.filepath_raw, im.file_format = path, 'PNG'
    im.save()


# ---------------------------------------------------------------- тело
def solid(name, points, faces, uv, budget):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in points], [], faces)
    if uv is not None:
        layer = me.uv_layers.new(name='UVMap')
        layer.data.foreach_set('uv', [c for f in uv for q in f for c in q])
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.mesh.remove_doubles(threshold=1e-5)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode='OBJECT')
    now = sum(len(p.vertices) - 2 for p in o.data.polygons)
    if now > budget:
        m = o.modifiers.new('d', 'DECIMATE')
        m.ratio, m.use_collapse_triangulate = budget / now, True
        bpy.ops.object.modifier_apply(modifier='d')
    o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons))
    return o


def cone(verts, faces, line, radii, sides=6):
    """Гнутый конус по точкам: клык, хвост."""
    rings = []
    for i, (c, r) in enumerate(zip(line, radii)):
        d = (Vector(line[min(i + 1, len(line) - 1)]) - Vector(line[max(i - 1, 0)])).normalized()
        a = d.cross(Vector((0.3, 0.5, 0.9))).normalized()
        b = d.cross(a)
        rings.append([len(verts) + k for k in range(sides)])
        verts += [Vector(c) + (a * math.cos(math.tau * k / sides) + b * math.sin(math.tau * k / sides)) * r for k in range(sides)]
    for p, q in zip(rings, rings[1:]):
        faces += [(p[k], p[(k + 1) % sides], q[(k + 1) % sides], q[k]) for k in range(sides)]
    faces.append(tuple(rings[-1]))


def skin(o, rig, points, sure, rigid):
    """Веса: тело — по теплу от костей, голова и уши — как в исходной модели, накладки — жёстко к своей кости."""
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    rig.object.select_set(True)
    bpy.context.view_layer.objects.active = rig.object
    rig.object.data.bones['Root'].use_deform = False
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    names = [g.name for g in o.vertex_groups]
    w = np.zeros((len(o.data.vertices), len(names)))
    for v in o.data.vertices:
        for g in v.groups:
            w[v.index, g.group] = g.weight
    col = {n: i for i, n in enumerate(names)}
    lost = w.sum(1) < 0.01
    tree = KDTree(len(points))
    for i, p in enumerate(points):
        tree.insert(p, i)
    tree.balance()
    face = [col['Head'], col['Ear_L'], col['Ear_R']]
    seg = {n: (np.array(rig.joint[n]), np.array(rig.tail[n])) for n in names}
    for v in o.data.vertices:
        i = v.index
        if i in rigid:
            w[i] = 0
            for n, x in rigid[i].items():
                w[i, col[n]] = x
            continue
        if lost[i]:
            p = np.array(v.co)
            far = {n: np.linalg.norm(p - (a + (b - a) * clamp(np.dot(p - a, b - a) / max(1e-9, np.dot(b - a, b - a))))) for n, (a, b) in seg.items()}
            w[i, col[min(far, key=far.get)]] = 1
        near = tree.find_n(v.co, 3)
        s = np.mean([sure[k] for _, k, _ in near], 0)
        rest = w[i].copy()
        rest[face] = 0
        body = clamp(1 - s.sum())
        w[i] = rest / rest.sum() * body if rest.sum() > 1e-4 else 0
        w[i, face] += s
    # Соседи делят веса: складок на сгибах не остаётся.
    ring = [set() for _ in o.data.vertices]
    for e in o.data.edges:
        a, b = e.vertices
        ring[a].add(b)
        ring[b].add(a)
    ring = [list(r) for r in ring]
    facial = w[:, face].sum(1)
    for step in range(14):
        nxt = w.copy()
        for i, r in enumerate(ring):
            # Голова и уши держат форму, тело на сгибах тянется, а не ломается.
            if r and i not in rigid and (step < 2 or facial[i] < .35):
                nxt[i] = w[i] * 0.5 + w[r].mean(0) * 0.5
        w = nxt
    # Круп держит таз, холку — грудь: бедро и плечо ведут кожу только до своего сустава.
    top = max(v.co.z for v in o.data.vertices if abs(v.co.y - rig.joint['Spine'].y) < .1)
    for key, owner, give in (('B', 'Hips', .30), ('F', 'Chest', .55)):
        high = rig.joint[key + 'L_Upper'].z
        for v in o.data.vertices:
            if v.index in rigid or v.co.z <= high - .06:
                continue
            keep = 1 - float(smooth(high - .06, high + (top - high) * give, v.co.z))
            for s in 'LR':
                k = col[f'{key}{s}_Upper']
                w[v.index, col[owner]] += w[v.index, k] * (1 - keep)
                w[v.index, k] *= keep
    # Пах и подмышки: бедро переходит в бок широко, иначе на махе ноги кожа ломается.
    thigh = w[:, [col[n] for n in names if n.endswith('_Upper')]].sum(1)
    trunk = w[:, [col[n] for n in ('Hips', 'Spine', 'Chest')]].sum(1)
    # Выше бедра кожу держит хребет: там ничего не размывается, иначе на спине растёт горб.
    low = rig.joint['BL_Upper'].z * .93
    soft = [i for i in range(len(w)) if i not in rigid and ring[i] and thigh[i] + trunk[i] > .8 and o.data.vertices[i].co.z < low]
    for _ in range(40):
        nxt = w.copy()
        for i in soft:
            nxt[i] = w[i] * 0.4 + w[ring[i]].mean(0) * 0.6
        w = nxt
    o.vertex_groups.clear()
    groups = [o.vertex_groups.new(name=n) for n in names]
    for i in range(len(w)):
        top = np.argsort(-w[i])[:4]
        t = w[i][top].sum()
        for k in top:
            if w[i][k] / t > 0.02:
                groups[k].add([i], float(w[i][k] / t), 'REPLACE')


# ---------------------------------------------------------------- зверь
class Beast:
    def __init__(self, name, trunk, front, back, ear, tail):
        """trunk — суставы хребта, front и back — пять точек ноги (x — вбок от середины)."""
        flip = lambda p, s: Vector((p[0] * s, p[1], p[2]))
        t = {k: Vector(v) for k, v in trunk.items()}
        bones = [('Root', None, Vector((0, 0, 0)), AHEAD * 0.2), ('Hips', 'Root', t['Hips'], t['Spine']), ('Spine', 'Hips', t['Spine'], t['Chest']), ('Chest', 'Spine', t['Chest'], t['Neck'])]
        chain = [k for k in ('Neck', 'Neck2', 'Head') if k in t]
        up = 'Chest'
        for a, b in zip(chain, chain[1:] + ['Nose']):
            bones.append((a, up, t[a], t[b]))
            up = a
        bones.append(('Tail1', 'Hips', Vector(tail[0]), Vector(tail[1])))
        for s, tag in ((1, 'L'), (-1, 'R')):
            bones.append(('Ear_' + tag, 'Head', flip(ear[0], s), flip(ear[1], s)))
        for key, owner, pts in (('F', 'Chest', front), ('B', 'Hips', back)):
            for s, tag in ((1, 'L'), (-1, 'R')):
                p = [flip(q, s) for q in pts]
                last = owner
                for i, part in enumerate(('Upper', 'Lower', 'Foot', 'Toe')):
                    bones.append((f'{key}{tag}_{part}', last, p[i], p[i + 1]))
                    last = f'{key}{tag}_{part}'
        self.rig = Rig(name, bones)
        self.legs = {k: Leg(self.rig, k, -1 if k[0] == 'F' else 1) for k in ('FL', 'FR', 'BL', 'BR')}
        self.neck = 2 if 'Neck2' in t else 1
        # Где копыта стоят в покое.
        self.stand_at = {k: Vector((l.foot.x, l.foot.y, 0.0)) for k, l in self.legs.items()}

    def turn(self, neck=0.0, head=0.0, **more):
        out = {k: v if isinstance(v, Quaternion) else pitch(v) for k, v in more.items()}
        if self.neck == 2:
            out['Neck'], out['Neck2'] = pitch(neck * 0.55), pitch(neck * 0.45)
        else:
            out['Neck'] = pitch(neck)
        out['Head'] = pitch(head)
        return out

    def plant(self, targets):
        """Копыта ставятся на места, остальное идёт за телом. targets: нога → (место, угол плюсны, угол копыта)."""
        solved = {}

        def fixed(n, place, world):
            key = n[:2]
            if key not in targets or n[2:3] != '_' or n.startswith('Ear'):
                return None
            part = ('Upper', 'Lower', 'Foot', 'Toe').index(n[3:])
            if part == 0:
                toe, shank, hoof = targets[key]
                solved[key] = self.legs[key].solve(place[n], toe, shank, hoof)
            return solved[key][part]
        return fixed

    def stand(self, moves=None):
        moves = moves or {}
        out = {}
        for k, l in self.legs.items():
            shift, bend = moves.get(k, (Vector(), 0))
            out[k] = (self.stand_at[k] + shift, l.a[2] + math.radians(bend), l.a[3] + math.radians(bend))
        return self.plant(out)

    def gait(self, g, length, reach=1.0, lift=1.0, bob=1.0, trunk=1.0, base=None, extra=None, lean=(0.0, 0.0), delay=0.0):
        """Живая походка в размере этого зверя. base — средняя поза, extra(φ) — добавка к ней."""
        high = {k: l.hip.z for k, l in self.legs.items()}

        def pose(t):
            phi = t / length
            targets = {}
            for k, l in self.legs.items():
                s = g.leg[k]
                ph = phi + (delay if k[0] == 'F' else 0)
                y = (periodic(s['y'], ph) - s['centre']) * high['BL'] * reach + (lean[0] if k[0] == 'F' else lean[1])
                z = periodic(s['z'], ph) * high['BL'] * lift
                at = self.stand_at[k]
                air = clamp(periodic(s['z'], ph) / 0.05)
                targets[k] = (Vector((at.x * 0.86, at.y - y, max(0.0, z))), l.a[2] + periodic(s['shank'], ph), l.a[3] + periodic(s['hoof'], ph) * (0.35 + 0.65 * air))
            T = {k: float(periodic(v, phi)) * trunk for k, v in g.trunk.items()} if g.trunk else {k: 0.0 for k in ('Hips', 'Chest', 'Neck', 'Head')}
            b = dict(base or {})
            add = extra(phi) if extra else {}
            hips = T['Hips'] + b.get('Hips', 0)
            chest = T['Chest'] - T['Hips']
            turn = self.turn(T['Neck'] * 0.8 - T['Chest'] + b.get('neck', 0) + add.get('neck', 0), T['Head'] * 0.7 - T['Neck'] * 0.7 + b.get('head', 0) + add.get('head', 0),
                             Hips=pitch(hips) @ add.get('Hips', Quaternion()), Spine=chest * 0.5, Chest=pitch(chest * 0.5 + b.get('Chest', 0)) @ add.get('Chest', Quaternion()))
            for n in ('Tail1', 'Ear_L', 'Ear_R'):
                turn[n] = add.get(n, b.get(n, Quaternion()))
            z = float(periodic(g.bob, phi)) * high['BL'] * bob + b.get('up', 0)
            return UP * z, turn, self.plant(targets)
        self.rig_note = getattr(self, 'rig_note', []) + [f'шаг {g.stride * high["BL"] * reach:.2f} м']
        return pose

    def fall(self, length, half, side=1):
        """Подламываются передние, тело валится на бок, ноги вытягиваются. Для дальних: вблизи тело падает само."""
        def pose(t):
            kneel = float(smooth(0, 0.35, t) * smooth(0.95, 0.5, t))
            over = float(smooth(0.22, 0.78, t))
            turn = self.turn(20 * kneel + 22 * over, 12 * over, Chest=12 * kneel, Tail1=30 * over)
            turn['Root'] = roll(88 * over * side)
            for k in self.legs:
                low = 1 if (k[1] == 'R') == (side > 0) else -1
                front = k[0] == 'F'
                turn[k + '_Upper'] = pitch((-18 if front else 16) * over * (1.0 if low > 0 else 0.6) + (22 * kneel if front else 0)) @ roll(-7 * over * low)
                turn[k + '_Lower'] = pitch((26 if front else -20) * over + (-36 * kneel if front else 0))
                turn[k + '_Foot'] = pitch((18 if front else 12) * over + (40 * kneel if front else 0))
                turn[k + '_Toe'] = pitch(14 * over)
            return UP * (half * over) + SIDE * (-self.rig.joint['Hips'].z * 0.5 * over * side), turn, None
        return pose


def loop(t, length, *waves):
    return sum(a * math.sin(math.tau * (k * t / length + p)) for k, p, a in waves)


def glance(t, length, stops):
    """Голова поворачивается и замирает: (время, угол)."""
    stops = stops + [(length, stops[0][1])]
    for (a, x), (b, y) in zip(stops, stops[1:]):
        if a <= t <= b:
            return x + (y - x) * float(smooth(b - min(0.7, b - a), b, t))
    return stops[0][1]


def save(name, o, rig):
    for a in list(bpy.data.actions):
        if a.name.split('.')[0] not in ('Idle', 'Walk', 'Run', 'Graze', 'Attack', 'Death'):
            bpy.data.actions.remove(a)
    keep = {o, rig.object}
    for x in list(bpy.data.objects):
        if x not in keep:
            bpy.data.objects.remove(x)
    o.data.materials.clear()
    o.data.materials.append(bpy.data.materials.new(name))
    bpy.context.scene.render.fps = FPS
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx', use_selection=False, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                             primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.1, mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)
    look = os.environ.get('LOOK')
    if look:
        bpy.ops.wm.save_as_mainfile(filepath=f'{look}/{name}.blend')
    print(name, 'треугольников', sum(len(p.vertices) - 2 for p in o.data.polygons), 'костей', len(rig.order))


# ---------------------------------------------------------------- олень
def deer():
    s = Source(SOURCE)
    # В исходнике зверь стоит чуть согнув шею вбок и с задранным крупом: выпрямляется.
    K, TILT = 0.0079, math.radians(7.0)

    def shape(q):
        q = np.atleast_2d(np.array(q, float))
        c = np.interp(q[:, 1], [-93, -59, -46, -27, -11, -1, 19, 45, 92], [-9.9, -9.7, -8.5, -6.3, -4.25, -2.75, -.36, 0, 0])
        head = smooth(118, 138, q[:, 2]) * smooth(-34, -50, q[:, 1])
        c = c + (-9.75 - c) * head
        x = q[:, 0] - c
        y = q[:, 1] + x * 0.119 * head
        z = q[:, 2].copy()
        far = smooth(0, 42, (q[:, 2] - 100) * .72 - (q[:, 1] + 24) * .69) * smooth(-14, -32, q[:, 1])
        y, z = y - 5.5 * far, z + 7.5 * far
        # Хвост висит, а не торчит крючком: от корня он плавно загнут вниз.
        ty, tz = y - 77, z - 117
        long = ty * .47 + tz * .88
        t = smooth(-3, 9, long) * smooth(70, 76, q[:, 1]) * smooth(108, 114, q[:, 2])
        a = -math.radians(122) * t
        y, z = np.where(t > 0, 77 + ty * np.cos(a) - tz * np.sin(a), y), np.where(t > 0, 117 + ty * np.sin(a) + tz * np.cos(a), z)
        return np.stack([x * K, (y * math.cos(TILT) + z * math.sin(TILT)) * K, (z * math.cos(TILT) - y * math.sin(TILT)) * K], -1)
    body = shape(s.points)
    shift = np.array([0, -(shape((0, 58, 116))[0, 1] + shape((0, -21, 92))[0, 1]) / 2, -body[:, 2].min()])
    body += shift
    at = lambda x, y, z: (lambda p: (x * K, p[1], p[2]))(shape((np.interp(y, [-93, -59, -46, -27, -11, -1, 19, 45, 92], [-9.9, -9.7, -8.5, -6.3, -4.25, -2.75, -.36, 0, 0]), y, z))[0] + shift)

    front = [at(9.5, -21, 93), at(10.5, -8, 73), at(11.6, -10.3, 33.9), at(11.6, -8.1, 7.3), at(11.7, -16, -6)]
    back = [at(8.5, 58, 117), at(11, 39, 84), at(11.6, 66.9, 49.1), at(11.6, 56.5, 11.6), at(11.7, 47.5, .6)]
    b = Beast('Deer', dict(Hips=at(0, 50, 122), Spine=at(0, 22, 124), Chest=at(0, -3, 118), Neck=at(0, -24, 104), Neck2=at(0, -43, 116), Head=at(0, -60, 133), Nose=at(0, -90, 128)),
              front, back, (at(11.6, -63, 141), at(22, -60, 148)), (at(0, 75, 118), at(0, 87, 138)))
    # Копыта стоят под суставами, а не там, где их оставила исходная поза.
    for k in ('FL', 'FR'):
        b.stand_at[k].y = front[1][1] - 0.02
    for k in ('BL', 'BR'):
        b.stand_at[k].y = back[2][1] - 0.05

    o = solid('Deer', body, s.faces, None, 7600)
    ear_l, ear_r = s.weight('joint1_L', 'joint2_L', 'joint3_L', 'joint4_L'), s.weight('joint1_R', 'joint2_R', 'joint3_R', 'joint4_R')
    head = s.weight('Head', 'Jaw')
    skin(o, b.rig, body, np.stack([head, ear_l, ear_r], -1), {})
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    o.data.uv_layers.new(name='UVMap')
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=.005, area_weight=.3)
    bpy.ops.object.mode_set(mode='OBJECT')

    # Куски: 1 — глаза, 2 — рога, 3 — уши, 0 — остальное.
    piece = s.pieces()
    eyes = np.isin(piece, [r for r in np.unique(piece) if (piece == r).sum() < 2000])
    # Рога: всё, что у головы выше темени и дальше от её оси, чем сама голова.
    up = body - np.array(at(0, -61, 141))
    horn = (up[:, 2] > 0.075) & (ear_l + ear_r < 0.25) & (body[:, 1] < at(0, -30, 130)[1])
    kind = np.where(eyes, 1, np.where(horn, 2, np.where(ear_l + ear_r > 0.5, 3, 0)))
    tree = KDTree(len(body))
    for i, p in enumerate(body):
        tree.insert(p, i)
    tree.balance()
    part = np.array([kind[tree.find(v.co)[1]] for v in o.data.vertices])
    size = 1024
    pos, nor, own, dim = surface(o, size, part, hidden(o))
    seen = own >= 0
    P, N, W, A = pos[seen].astype(float), nor[seen].astype(float), own[seen], dim[seen]
    N /= np.maximum(np.linalg.norm(N, axis=1), 1e-5)[:, None]
    hair, lock, D = fur(P, N, 1.2)
    rough = (noise(P * 26) - .5) * .09 + (noise(P * 90 + D * 2) - .5) * .05
    hips, wither = at(0, 58, 117), at(0, -10, 130)
    y, z = P[:, 1] + rough, P[:, 2] + rough
    mid = np.interp(P[:, 1], [wither[1], hips[1]], [1.0, 1.02])
    russet, tawny, dark, cream, white = (112, 82, 58), (134, 104, 76), (70, 52, 38), (186, 168, 140), (218, 210, 196)
    c = np.tile(np.array(russet, float), (len(P), 1))
    trunk = smooth(front[0][1] - .30, front[0][1] + .06, P[:, 1] + rough * 2)
    c = mix(c, dark, smooth(1.10, 1.24, z) * smooth(.35, .95, N[:, 2]) * trunk * .75)
    c = mix(c, tawny, smooth(1.0, .82, z) * trunk * .8)
    c = mix(c, cream, smooth(-.35, -.8, N[:, 2]) * smooth(.62, .74, z) * trunk)
    # Внутренняя сторона ног светлая, снаружи — рыжевато-бурая, к копытам темнее.
    inner = smooth(.15, .7, -N[:, 0] * np.sign(P[:, 0])) * smooth(.95, .6, P[:, 2]) * smooth(.12, .3, P[:, 2])
    c = mix(c, cream, inner * .7)
    c = mix(c, (92, 70, 52), smooth(.62, .3, P[:, 2]) * (1 - inner) * .7)
    # Зеркало сзади и подхвостье.
    rump = np.linalg.norm((P - np.array(at(0, 82, 112))) / np.array([.105, .13, .17]), axis=1) + rough * 1.5
    c = mix(c, white, smooth(1.12, .82, rump) * smooth(.1, .5, N[:, 1]))
    root = np.array(at(0, 76, 119))
    tail = smooth(.02, .05, P[:, 1] - root[1]) * smooth(.13, .10, np.abs(P[:, 0])) * smooth(-.30, -.24, P[:, 2] - root[2])
    c = mix(c, white, tail * smooth(.25, -.2, N[:, 1] * .8 + N[:, 2] * .6))
    c = mix(c, (84, 60, 42), tail * smooth(-.1, .35, N[:, 1] * .8 + N[:, 2] * .6))
    # Горло и грудь светлее, шея по хребту темнее.
    neck = (1 - trunk) * smooth(.90, 1.06, P[:, 2])
    c = mix(c, cream, smooth(-.2, -.75, N[:, 2]) * neck * .75)
    c = mix(c, (86, 64, 46), smooth(.3, .9, N[:, 2]) * neck * .6)
    # Морда: тёмная переносица, светлые губы и круг у глаза, чёрный нос.
    nose, eye = np.array(at(0, -92, 126)), None
    snout = np.linalg.norm(P - nose, axis=1)
    c = mix(c, (78, 58, 44), smooth(.25, .12, snout) * smooth(-.1, .6, N[:, 2]) * .8)
    c = mix(c, white, smooth(.15, .09, snout) * smooth(.15, -.35, N[:, 2]))
    c = mix(c, (26, 22, 21), smooth(.040, .028, snout + rough * .1))
    if eyes.any():
        for sx in (1, -1):
            e = body[eyes & (body[:, 0] * sx > 0)].mean(0)
            d = np.linalg.norm(P - e, axis=1)
            c = mix(c, (150, 126, 100), smooth(.052, .03, d) * .5)
            c = mix(c, (30, 22, 18), smooth(.034, .024, d) * .9)
    ear = W == 3
    c = mix(c, (214, 196, 170), ear * smooth(.0, .5, -N[:, 1]) * .85)
    c = mix(c, (60, 42, 32), ear * smooth(.17, .20, np.abs(P[:, 0])) * .7)
    lum = 1 + .20 * hair + .13 * lock + .14 * (noise(P * 9) - .5)
    tone = np.stack([1 + .05 * lock, np.ones(len(P)), 1 - .07 * lock], -1)
    c = c * tone * lum[:, None]
    hoof = smooth(.055, .040, P[:, 2] + rough * .12)
    c = mix(c, (34, 29, 26), hoof)
    horns = W == 2
    bone = np.array([[122, 92, 62]]) * (1 + .22 * (noise(P * np.array([[90, 90, 26]])) - .5) + .18 * hair * .4)[:, None]
    tip = smooth(.13, .24, np.linalg.norm(P - np.array(at(0, -61, 143)), axis=1) - .05)[:, None]
    bone = bone * (.62 + .38 * tip) + np.array([[70, 62, 50]]) * tip * .55
    c = np.where(horns[:, None], bone, c)
    c = np.where((W == 1)[:, None], np.array([[22, 14, 10]]), c)
    c *= 1.3 * (.45 + .55 * np.clip(A, 0, 1) ** 1.1)[:, None] * (.90 + .10 * np.clip(N[:, 2] + .4, 0, 1))[:, None]
    out = np.zeros((size, size, 3))
    out[seen] = c
    picture(f'{OUT}/Textures/Deer_Coat.png', out, seen)

    # Собственный шаг этой модели.
    frames = range(0, 39)
    want = ['Root_M', 'Spine1_M_0375', 'Chest_M_0378', 'Neck_M', 'Head_M', 'HeadEnd'] + [n + side for side in ('_L', '_R') for n in ('Hip', 'Knee', 'Ankle', 'Toes3', 'Scapula', 'Shoulder', 'Elbow', 'Wrist', 'Fingers3')]
    M = s.poses(frames, want)
    J = {k: v[:, :3, 3] for k, v in M.items()}
    pts = {}
    for side, tag in (('_L', 'L'), ('_R', 'R')):
        hip = M['Root_M'] @ np.linalg.inv(s.rest[s.bone('Root_M')]) @ np.array([(1 if tag == 'L' else -1) * 8.5, 58, 117, 1])
        pts['B' + tag + '0'] = hip[:, :3]
        for i, n in enumerate(('Hip', 'Knee', 'Ankle', 'Toes3')):
            pts['B' + tag + str(i + 1)] = J[n + side]
        for i, n in enumerate(('Scapula', 'Shoulder', 'Elbow', 'Wrist', 'Fingers3')):
            pts['F' + tag + str(i)] = J[n + side]
    ride = lambda n, p: (M[n] @ np.linalg.inv(s.rest[s.bone(n)]) @ np.array(list(p) + [1.0]))[:, :3]
    pts.update(croup=ride('Root_M', (0, 60, 150)), back=ride('Spine1_M_0375', (0, 20, 150)), withers=ride('Chest_M_0378', (-4, -12, 148)), poll=ride('Head_M', (-9.7, -60, 142)), nose=ride('Head_M', (-10, -92, 126)))
    ground = min(pts[k + '4'][:, 2].min() for k in b.legs)
    walk = Gait(pts, ground, 0.03)
    run = Gait(HORSE['run']['points'], HORSE['run']['ground'], 0.05)
    print('шаг оленя:', walk.about())
    print('галоп:', run.about())

    down = pitch(8)

    def flick(t, times, size):
        return sum(size * math.sin(math.pi * clamp((t - a) / 0.22)) for a in times)

    def idle(t, L=7.0):
        look = glance(t, L, [(0, 4), (1.6, 4), (2.4, 26), (4.0, 26), (4.9, -18), (6.2, -18)])
        breath = loop(t, L, (3, 0, 1))
        turn = b.turn(4 + 1.2 * breath + 3 * abs(look) / 26, -3 + 1.0 * breath, Chest=0.5 * breath, Tail1=down @ yaw(flick(t, (1.2, 1.45, 5.3, 5.55), 26)), Ear_L=yaw(-flick(t, (0.8, 3.1, 3.4), 34)) , Ear_R=yaw(flick(t, (2.0, 4.6, 5.9), 34)))
        turn['Neck'] = turn['Neck'] @ yaw(look * .3)
        turn['Neck2'] = turn['Neck2'] @ yaw(look * .35)
        turn['Head'] = turn['Head'] @ yaw(look * .45)
        return UP * (0.004 * breath - 0.012) + SIDE * loop(t, L, (1, 0.1, 0.008)), turn, b.stand({'BL': (AHEAD * -0.05, -3), 'FR': (AHEAD * 0.04, 2)})
    b.rig.clip('Idle', 7.0, idle)

    bow = dict(Hips=pitch(10), Spine=5, Chest=15)

    def low(neck):
        """Высота морды над землёй при таком наклоне шеи."""
        w, p = b.rig.solve(UP * -0.10, b.turn(neck, -40, **bow), None)
        return (p['Head'] + w['Head'] @ (b.rig.tail['Head'] - b.rig.joint['Head'])).z
    tries = [(low(a), a) for a in range(40, 125, 3)]
    a0 = next((a for z, a in tries if z < 0.05), min(tries)[1])
    print('пасётся: наклон шеи', a0, 'морда на высоте', round(low(a0), 3))

    def graze(t, L=5.0):
        nib = loop(t, L, (9, 0, 1.6)) * (0.6 + 0.4 * loop(t, L, (2, .1, 1)))
        sweep = loop(t, L, (1, 0, 9), (2, .3, 3))
        turn = b.turn(a0 + nib * .7, -40 + nib * 1.4, **bow, Tail1=down @ yaw(flick(t, (0.9, 1.15, 3.4, 3.65), 28)), Ear_L=yaw(-flick(t, (1.4, 3.0), 30)), Ear_R=yaw(flick(t, (0.4, 2.2, 4.1), 30)))
        turn['Neck'] = yaw(sweep * .8) @ turn['Neck']
        turn['Head'] = turn['Head'] @ yaw(sweep * .5)
        return UP * -0.10, turn, b.stand({'FL': (AHEAD * 0.22, 8), 'FR': (AHEAD * -0.12, -8)})
    b.rig.clip('Graze', 5.0, graze)

    def step(p):
        return {'Tail1': down @ yaw(7 * math.sin(math.tau * p)), 'Ear_L': yaw(-5 * math.sin(math.tau * p)), 'Ear_R': yaw(5 * math.sin(math.tau * p + 1)), 'Hips': roll(2.2 * math.sin(math.tau * p)), 'Chest': roll(-2.4 * math.sin(math.tau * p))}
    b.rig.clip('Walk', 1.2, b.gait(walk, 1.2, reach=1.3, base=dict(neck=9, head=-6, up=-0.012), extra=step))

    def bound(p):
        return {'Tail1': pitch(-105 + 10 * math.sin(math.tau * p)), 'Ear_L': yaw(24), 'Ear_R': yaw(-24)}
    b.rig.clip('Run', 20 / FPS, b.gait(run, 20 / FPS, reach=1.24, lift=1.1, bob=1.8, trunk=1.2, base=dict(neck=16, head=-10, up=0.0), extra=bound))

    def butt(t):
        wind = float(smooth(0, 0.30, t) * smooth(0.45, 0.35, t))
        hit = float(smooth(0.33, 0.45, t) * smooth(0.95, 0.56, t))
        turn = b.turn(58 * wind + 66 * hit, 30 * wind + 16 * hit, Chest=9 * wind + 5 * hit, Tail1=down @ pitch(-50 * (wind + hit)), Ear_L=yaw(30 * hit), Ear_R=yaw(-30 * hit))
        return AHEAD * (-0.13 * wind + 0.32 * hit) + UP * (-0.07 * wind), turn, b.stand({'FL': (AHEAD * 0.24 * hit, 7 * hit), 'FR': (AHEAD * 0.18 * hit, 5 * hit), 'BL': (AHEAD * 0.04 * hit, 0)})
    b.rig.clip('Attack', 0.95, butt)
    b.rig.clip('Death', 1.2, b.fall(1.2, 0.17))
    print('Олень:', b.rig_note)
    save('Deer', o, b.rig)


# ---------------------------------------------------------------- кабан
def boar():
    s = Source(SOURCE)
    K = 0.86
    raw = s.points + np.array([2.404, 0, 0])
    piece = s.pieces()
    count = {r: (piece == r).sum() for r in np.unique(piece)}
    skinny = np.array([count[r] for r in piece])
    main = max(count, key=count.get)
    curl = s.weight('Bone003', 'Bone004', 'Bone005', 'Bone006', 'Bone007', 'Bone008')
    ear_l, ear_r = s.weight('Ear_L_'), s.weight('Ear_R_')
    head = np.clip(s.weight('head_', 'Jaw', 'Tongue', 'nose_', 'Bone002', 'Bone001', 'Bone009'), 0, 1)
    eye_part = (skinny == 514)
    legs = {'B': [(.148, .676, .759), (.148, .546, .545), (.148, .704, .276), (.148, .704, .129), (.148, .60, .0)], 'F': [(.13, -.53, .62), (.15, -.39, .492), (.14, -.36, .33), (.13, -.43, .152), (.13, -.52, .0)]}

    def slim(p):
        """Ноги дикого кабана тонкие и сухие: ниже брюха кость остаётся, жир уходит."""
        q = p.copy()
        for key, line in legs.items():
            z = np.array([a[2] for a in line])[::-1]
            cx, cy = (np.interp(p[:, 2], z, np.array([a[i] for a in line])[::-1]) for i in (0, 1))
            for sx in (1, -1):
                dx, dy = p[:, 0] - cx * sx, p[:, 1] - cy
                mine = (np.abs(dx) < .13) & (np.abs(dy) < .24) & (p[:, 2] < .47)
                t = mine * smooth(.47, .33, p[:, 2]) * smooth(.0, .07, p[:, 2])
                q[:, 0] -= dx * .24 * t
                q[:, 1] -= dy * .24 * t
        return q

    def shape(p, body=True):
        p = np.atleast_2d(np.array(p, float))
        x, y, z = p[:, 0], p[:, 1], p[:, 2]
        yy = np.interp(y, [-1.20, -1.05, -.80, -.56, -.39, 0, .68, .90], [-1.32, -1.12, -.79, -.49, -.32, 0, .44, .60])
        limb = np.zeros(len(p))
        for ly in (-.40, .64):
            limb = np.maximum(limb, np.exp(-((y - ly) / .15) ** 2) * smooth(.02, .09, np.abs(x)))
        top, low = smooth(.50, .86, z), smooth(.66, .40, z) * smooth(.05, .30, z) * (1 - limb)
        # Горб над лопатками, спина уходит вниз к хвосту, брюхо подтянуто.
        zz = z + top * (.115 * np.exp(-((yy + .27) / .25) ** 2) - .075 * smooth(.05, .6, yy)) + low * (.035 + .075 * smooth(-.2, .35, yy))
        # Прямой длинный нос без поросячьей вмятины.
        zz += .030 * np.exp(-((yy + .93) / .11) ** 2) * smooth(.60, .66, z)
        wide = np.interp(yy, [-1.33, -1.12, -.80, -.50, -.2, .2, .65], [.80, .80, .94, .94, .88, .80, .74])
        wide = 1 + (wide - 1) * smooth(.30, .5, z)
        # Впалые бока перед бедром: ноге есть куда идти.
        wide = wide * (1 - .24 * np.exp(-((yy - .22) / .17) ** 2) * smooth(.74, .52, z) * (1 - limb))
        return np.stack([x * wide * K, yy * K, zz * K], -1)
    body = slim(raw)
    # Уши короткие и острые.
    for w, base in ((ear_l, np.array([.109, -.79, .752])), (ear_r, np.array([-.12, -.795, .751]))):
        t = np.clip(w, 0, 1)[:, None]
        body = body + (base - body) * .34 * t
    body = shape(body)
    at = lambda x, y, z: tuple(shape((x, y, z))[0])
    front, back = [at(*p) for p in legs['F']], [at(*p) for p in legs['B']]
    b = Beast('Boar', dict(Hips=at(0, .62, .74), Spine=at(0, .20, .74), Chest=at(0, -.16, .72), Neck=at(0, -.50, .66), Head=at(0, -.72, .64), Nose=at(0, -1.14, .60)), front, back,
              (at(.115, -.79, .755), at(.17, -.775, .82)), ((0, .447, .715), (0, .478, .47)))
    for k in ('FL', 'FR'):
        b.stand_at[k].y = front[1][1] - .03
    for k in ('BL', 'BR'):
        b.stand_at[k].y = back[2][1] - .03

    # Поросячий хвостик, ресницы, язык и зубы не нужны.
    keep = [i for i, f in enumerate(s.faces) if (piece[f[0]] == main or eye_part[f[0]]) and curl[list(f)].mean() < .55]
    o = solid('Boar', body, [s.faces[i] for i in keep], [s.uv[i] for i in keep], 7400)
    uv_plain = o.data.uv_layers[0]
    n0 = len(o.data.vertices)
    tree = BVHTree.FromPolygons([v.co for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons])

    # Щетина, клыки и хвост с кисточкой.
    verts, faces, cells, rigid_new = [], [], [], {}

    def note(bone, cell, v0, f0):
        for i in range(v0, len(verts)):
            rigid_new[i] = bone
        cells.extend([cell] * (len(faces) - f0))
    for sx in (1, -1):
        v0, f0 = len(verts), len(faces)
        hit = tree.ray_cast(Vector((sx * .5, at(0, -1.02, .57)[1], at(0, -1.02, .565)[2])), Vector((-sx, 0, 0)))[0]
        r = Vector((hit.x - sx * .012, hit.y, hit.z))
        cone(verts, faces, [r, r + Vector((sx * .030, -.012, .006)), r + Vector((sx * .042, -.016, .036)), r + Vector((sx * .036, -.004, .072))], [.013, .012, .008, .0015])
        note({'Head': 1}, 'tusk', v0, f0)
    v0, f0 = len(verts), len(faces)
    rim = {}
    for p in o.data.polygons:
        for e in p.edge_keys:
            rim[e] = rim.get(e, 0) + 1
    rim = [o.data.vertices[i].co for e, n in rim.items() if n == 1 for i in e if o.data.vertices[i].co.y > at(0, .5, .7)[1]]
    root = sum(rim, Vector()) / len(rim)
    print('корень хвоста', [round(q, 3) for q in root], 'край дыры', round(max((q - root).length for q in rim), 3))
    cone(verts, faces, [root + Vector((0, -.04, .012)), root + Vector((0, .004, .002)), root + Vector((0, .026, -.03)), root + Vector((0, .034, -.11)), root + Vector((0, .032, -.20)), root + Vector((0, .032, -.24)), root + Vector((0, .038, -.32))], [.036, .032, .013, .010, .009, .019, .003], 7)
    note({'Tail1': 1}, 'tail', v0, f0)
    for i in range(v0, v0 + 14):
        rigid_new[i] = {'Hips': 1}
    for i in range(260):
        u = rng.random() ** 1.15
        y = at(0, -.74, .7)[1] + u * (at(0, .42, .7)[1] - at(0, -.74, .7)[1])
        x = rng.normal(0, .020)
        hit, n, _, _ = tree.ray_cast(Vector((x, y, 1.6)), Vector((0, 0, -1)))
        if hit is None:
            continue
        long = (.052 + .045 * math.exp(-((u - .28) / .24) ** 2)) * rng.uniform(.75, 1.2)
        lean = Vector((x * 5 + rng.normal(0, .10), .95 + rng.normal(0, .12), .80)).normalized()
        wide = Vector((rng.normal(0, .4), 1, .1)).normalized() * .010
        foot = hit - n * .008
        base = len(verts)
        verts += [foot - wide, foot + wide, foot + lean * long * .55 + wide * .55, foot + lean * long + UP * -.004]
        f0 = len(faces)
        faces += [(base, base + 1, base + 2), (base, base + 2, base + 3)]
        verts += [v.copy() for v in verts[base:base + 4]]
        faces += [(base + 6, base + 5, base + 4), (base + 7, base + 6, base + 4)]
        note(foot, 'bristle', base, f0)
    extra = bpy.data.meshes.new('extra')
    extra.from_pydata([tuple(v) for v in verts], [], faces)
    layer = extra.uv_layers.new(name=uv_plain.name)
    # Их краски лежат в свободном углу картинки: клык, хвост, щетина.
    corner = {'tusk': (.142, .905, .018, .03), 'tail': (.165, .905, .018, .03), 'bristle': (.186, .87, .03, .07)}
    for p, cell in zip(extra.polygons, cells):
        u0, w0, du, dw = corner[cell]
        ps = [Vector(extra.vertices[i].co) for i in p.vertices]
        for li, vi in zip(p.loop_indices, p.vertices):
            if cell == 'bristle':
                k = [0, 0, .55, 1][vi % 4 if True else 0]
                layer.data[li].uv = (u0 + du * (.2 + .6 * ((vi // 8) % 7) / 6), w0 + dw * (.05 + .9 * k))
            else:
                layer.data[li].uv = (u0 + du * .5, w0 + dw * .5)
    for p in extra.polygons:
        p.use_smooth = True
    x = bpy.data.objects.new('extra', extra)
    bpy.context.scene.collection.objects.link(x)

    face = np.stack([np.clip(head - ear_l - ear_r, 0, 1) * (1 - np.clip(ear_l + ear_r, 0, 1)), np.clip(ear_l, 0, 1), np.clip(ear_r, 0, 1)], -1)
    face /= np.maximum(1, face.sum(1))[:, None]
    skin(o, b.rig, body, face, {})
    for n in list(b.rig.order[1:]):
        if n not in o.vertex_groups:
            o.vertex_groups.new(name=n)
    for g in o.vertex_groups:
        x.vertex_groups.new(name=g.name)
    near = KDTree(len(o.data.vertices))
    for v in o.data.vertices:
        near.insert(v.co, v.index)
    near.balance()
    for i, w in rigid_new.items():
        if isinstance(w, Vector):
            # Щетинка едет вместе с кожей, из которой растёт.
            w = {o.vertex_groups[g.group].name: g.weight for g in o.data.vertices[near.find(w)[1]].groups}
        for n, value in w.items():
            x.vertex_groups[n].add([i], value, 'REPLACE')

    # Краска: свиная картинка даёт складки, глаза и копыта, а цвет и щетина — кабаньи.
    size = 1024
    kd = KDTree(len(body))
    for i, p in enumerate(body):
        kd.insert(p, i)
    kd.balance()
    kind = np.where(eye_part, 1, np.where(ear_l + ear_r > .5, 3, 0))
    part = np.array([kind[kd.find(v.co)[1]] for v in o.data.vertices])
    pos, nor, own, dim = surface(o, size, part, hidden(o))
    seen = own >= 0
    P, N, W, A = pos[seen].astype(float), nor[seen].astype(float), own[seen], dim[seen]
    N /= np.maximum(np.linalg.norm(N, axis=1), 1e-5)[:, None]
    mat = s.mesh.material_slots[0].material
    link = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].links[0].from_node
    while link.type != 'TEX_IMAGE':
        link = next(i for i in link.inputs if i.links).links[0].from_node
    im = link.image
    a = np.empty(im.size[0] * im.size[1] * 4, np.float32)
    im.pixels.foreach_get(a)
    pig = a.reshape(im.size[1], im.size[0], 4)[..., :3]
    light = pig.mean(-1)
    soft = light.copy()
    for _ in range(3):
        for ax in (0, 1):
            acc = np.cumsum(np.concatenate([np.take(soft, range(-13, 0), ax), soft, np.take(soft, range(0, 13), ax)], ax), ax)
            soft = (np.take(acc, range(25, 25 + size), ax) - np.take(acc, range(0, size), ax)) / 25
    detail = np.clip(light / np.maximum(soft, .05), .55, 1.3)[seen]
    hair, lock, D = fur(P, N, .8, 1.5, .40)
    rough = (noise(P * 24) - .5) * .09
    c = np.tile(np.array((68, 57, 48), float), (len(P), 1))
    c = mix(c, (50, 41, 34), smooth(.62, .78, P[:, 2] + rough) * smooth(.2, .8, N[:, 2]))
    c = mix(c, (92, 76, 60), smooth(.62, .5, P[:, 2] + rough) * smooth(.36, .46, P[:, 2]) * .7)
    c = mix(c, (30, 25, 22), smooth(.36, .24, P[:, 2] + rough * .6))
    nose = np.array(at(0, -1.19, .60))
    far = np.linalg.norm(P - nose, axis=1)
    c = mix(c, (112, 96, 78), smooth(.62, .40, far) * smooth(.12, .3, far) * smooth(.75, .3, N[:, 2]) * .55)
    c = mix(c, (54, 43, 36), smooth(.24, .10, far) * .8)
    # Проседь: светлые концы щетины поверх тёмного подшёрстка.
    fine, _, _ = fur(P + 3.1, N, .8, .8, .40)
    grey = np.clip(fine * .8 + hair * .25 + lock * .2 - .25, 0, 1) * smooth(.24, .34, P[:, 2])
    c = mix(c, (128, 110, 90), grey * .55)
    c *= (1 + .18 * hair + .15 * lock + .14 * fine + .18 * (noise(P * 8) - .5))[:, None]
    c *= (.35 + .65 * detail)[:, None]
    disc = smooth(-.55, -.85, N[:, 1]) * smooth(.13, .085, far)
    c = mix(c, (74, 56, 52), disc)
    own_pig = pig[seen] * 255
    hoof = smooth(.050, .034, P[:, 2])
    c = mix(c, (38, 32, 28), hoof)
    ear = W == 3
    inside = ear * smooth(.05, .5, -N[:, 1])
    c = mix(c, (66, 50, 44), inside * .8)
    c = np.where((W == 1)[:, None], own_pig * np.array([[.42, .30, .24]]), c)
    c *= 1.5 * (.42 + .58 * np.clip(A, 0, 1) ** 1.1)[:, None]
    out = np.zeros((size, size, 3))
    out[seen] = c
    for cell, (u0, w0, du, dw) in corner.items():
        x0, x1, y0, y1 = int((u0 - .004) * size), int((u0 + du + .004) * size), int((w0 - .004) * size), int((w0 + dw + .004) * size)
        g = np.linspace(0, 1, y1 - y0)[:, None, None]
        tone = {'tusk': np.array([196, 180, 148.]), 'tail': np.array([40, 33, 28.])}.get(cell)
        out[y0:y1, x0:x1] = tone if tone is not None else (np.array([34, 28, 24.]) * (1 - g) + np.array([126, 106, 82.]) * g) * (.8 + .4 * rng.random((1, x1 - x0, 1)))
        seen[y0:y1, x0:x1] = True
    picture(f'{OUT}/Textures/Boar_Coat.png', out, seen)

    bpy.ops.object.select_all(action='DESELECT')
    x.select_set(True)
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.join()

    # Стойка и поиск корма — готовые движения исходной модели.
    names = {'Hips': 'Bip001 Pelvis', 'Spine': 'Bip001 Spine1', 'Chest': 'Bip001 Spine2', 'Neck': 'neck_', 'Head': 'head_', 'Ear_L': 'Ear_L_Bone001', 'Ear_R': 'Ear_R_Bone001'}
    M = s.poses(range(0, 241), names.values())
    turnof = {k: [Matrix(m[:3, :3]).to_quaternion() @ Matrix(s.rest[s.bone(v)][:3, :3]).to_quaternion().inverted() for m in M[v]] for k, v in names.items()}

    def sampled(a, z, blend=14):
        """Кусок готового движения, сведённый в круг."""
        n = z - a

        def get(k, t):
            x = clamp(t * 24, 0, n)
            i = min(n - 1, int(x))
            q = turnof[k][a + i].slerp(turnof[k][a + i + 1], x - i)
            if x > n - blend:
                w = float(smooth(n - blend, n, x))
                j = a - (n - x)
                q = q.slerp(turnof[k][max(0, int(j))] if j >= 0 else turnof[k][a], w)
            return q
        return get, n / 24

    def follow(get, t, calm=1.0, add=None):
        """Мировые повороты исходных костей → повороты относительно родителя."""
        world = {k: Quaternion().slerp(get(k, t), calm if k in ('Hips', 'Spine', 'Chest') else 1) for k in names}
        turn = {'Hips': world['Hips'], 'Spine': world['Hips'].inverted() @ world['Spine'], 'Chest': world['Spine'].inverted() @ world['Chest'], 'Neck': world['Chest'].inverted() @ world['Neck'],
                'Head': world['Neck'].inverted() @ world['Head'], 'Ear_L': world['Head'].inverted() @ world['Ear_L'], 'Ear_R': world['Head'].inverted() @ world['Ear_R']}
        for k, q in (add or {}).items():
            turn[k] = turn.get(k, Quaternion()) @ q
        return turn
    get, L = sampled(16, 108)
    b.rig.clip('Idle', L, lambda t: (UP * (-.008 + .003 * math.sin(math.tau * 2 * t / L)), follow(get, t, .6, {'Neck': pitch(6), 'Head': pitch(9), 'Tail1': yaw(26 * math.sin(math.tau * 6 * t / L) * (.4 + .6 * math.sin(math.tau * t / L) ** 2))}), b.stand({'FL': (AHEAD * .03, 0), 'BR': (AHEAD * -.04, 0)})))
    dig, G = sampled(122, 190)

    def low(extra_pitch):
        w, p = b.rig.solve(UP * -.05, follow(dig, G * .4, .8, {'Neck': pitch(extra_pitch * .5), 'Head': pitch(extra_pitch * .5)}), None)
        return (p['Head'] + w['Head'] @ (b.rig.tail['Head'] - b.rig.joint['Head'])).z
    a0, a1 = 0.0, 80.0
    for _ in range(24):
        m = (a0 + a1) / 2
        a0, a1 = (m, a1) if low(m) > .035 else (a0, m)
    print('роет: добавка наклона', round(a0, 1))
    b.rig.clip('Graze', 2 * G, lambda t: (UP * -.05, follow(dig, t % G, .8, {'Neck': pitch(a0 * .5 + 2 * math.sin(math.tau * 3 * t / G)), 'Head': pitch(a0 * .5 + 5 * math.sin(math.tau * 6 * t / G)) @ yaw(7 * math.sin(math.tau * 2 * t / G)), 'Tail1': yaw(24 * math.sin(math.tau * 5 * t / G))}), b.stand({'FL': (AHEAD * .09, 4), 'FR': (AHEAD * -.04, -4)})))

    walk = Gait(HORSE['walk']['points'], HORSE['walk']['ground'], .03)
    run = Gait(HORSE['run']['points'], HORSE['run']['ground'], .05)
    print('шаг:', walk.about())
    print('галоп:', run.about())

    def step(p):
        return {'Tail1': yaw(16 * math.sin(math.tau * 2 * p)), 'Ear_L': yaw(-6 * math.sin(math.tau * p)), 'Ear_R': yaw(6 * math.sin(math.tau * p)), 'Hips': roll(2.6 * math.sin(math.tau * p)), 'Chest': roll(-2.6 * math.sin(math.tau * p))}
    b.rig.clip('Walk', 1.0, b.gait(walk, 1.0, reach=.92, lift=.8, trunk=.8, base=dict(neck=9, head=12, up=-.012), extra=step))
    b.rig.clip('Run', 16 / FPS, b.gait(run, 16 / FPS, reach=1.06, lift=.85, bob=1.4, lean=(.02, -.05), trunk=.8, base=dict(neck=4, head=8), extra=lambda p: {'Tail1': pitch(-95), 'Ear_L': yaw(28), 'Ear_R': yaw(-28)}))

    def gore(t):
        wind = float(smooth(0, .25, t) * smooth(.39, .30, t))
        hit = float(smooth(.28, .40, t) * smooth(.9, .5, t))
        turn = b.turn(24 * wind - 16 * hit, 24 * wind - 24 * hit, Chest=9 * wind - 5 * hit, Tail1=pitch(-90 * (wind + hit)), Ear_L=yaw(30 * hit), Ear_R=yaw(-30 * hit))
        turn['Head'] = turn['Head'] @ yaw(18 * hit) @ roll(12 * hit)
        return AHEAD * (-.11 * wind + .28 * hit) + UP * (-.06 * wind + .02 * hit), turn, b.stand({'FL': (AHEAD * .17 * hit, 5 * hit), 'FR': (AHEAD * .12 * hit, 3 * hit)})
    b.rig.clip('Attack', .9, gore)
    b.rig.clip('Death', 1.2, b.fall(1.2, .19))
    print('Кабан:', b.rig_note)
    save('Boar', o, b.rig)


if __name__ == '__main__':
    {'deer': deer, 'boar': boar}[KIND]()
