"""Лесная мелочь: бревно во мху, трухлявый пень, боровики, сухие ветки, опята. Картинка общая с деревьями (Forest_Atlas).
python build_litter.py [папка для просмотра]   (bpy, numpy)"""
import bpy, math, os, sys
import numpy as np
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom")) + "/"
FBX = ROOT + "Realms/FBX/"
# Клетки Forest_Atlas: угол и размер. Кора тёмная, береста, годовые кольца.
BARK, PALE, RINGS = (.51, .76, .48, .23), (.01, .76, .48, .23), (.505, .505, .24, .24)


class Shape:
    def __init__(self): self.v, self.f, self.uv = [], [], []

    def face(self, ids, cell, uv):
        self.f.append(tuple(ids)); self.uv += [(cell[0] + cell[2] * min(max(a, 0), 1), cell[1] + cell[3] * min(max(b, 0), 1)) for a, b in uv]

    def ring(self, at, axis, up, r, sides, wave=None):
        axis = Vector(axis).normalized(); a = Vector(up) - axis * Vector(up).dot(axis); a.normalize(); b = axis.cross(a); first = len(self.v)
        for i in range(sides):
            w = i / sides * math.tau; k = r * (wave[i] if wave is not None else 1); self.v.append(tuple(Vector(at) + a * math.cos(w) * k + b * math.sin(w) * k))
        return first

    def tube(self, path, radii, sides, cell, up=(0, 0, 1), wave=None, wide=1.0, step=.55):
        """Труба вдоль ломаной. Картинка вдоль идёт туда и обратно: в атласе её нельзя повторять."""
        rings = []
        for i, p in enumerate(path):
            d = Vector(path[min(i + 1, len(path) - 1)]) - Vector(path[max(i - 1, 0)]); rings.append(self.ring(p, d, up, radii[i], sides, None if wave is None else wave[i]))
        run = 0
        for i in range(len(path) - 1):
            a, b = rings[i], rings[i + 1]; far = run + (Vector(path[i + 1]) - Vector(path[i])).length / step
            fold = lambda t: abs((t + 1) % 2 - 1)
            va, vb = (0, 1) if far - run > .9 else (fold(run), fold(far))
            for k in range(sides):
                n = (k + 1) % sides; ua, ub = k / sides * wide, (k + 1) / sides * wide
                self.face((a + k, a + n, b + n, b + k), cell, ((ua, va), (ub, va), (ub, vb), (ua, vb)))
            run = far
        return rings

    def cap(self, first, sides, cell, inward, flip=False, middle=None):
        """Торец: середина утоплена — дерево обломилось и сгнило, а не спилено."""
        p = [Vector(self.v[first + i]) for i in range(sides)]; c = sum(p, Vector()) / sides + Vector(inward); m = len(self.v); self.v.append(tuple(c))
        for k in range(sides):
            n = (k + 1) % sides; q = lambda i: (.5 + .5 * math.cos(i / sides * math.tau), .5 + .5 * math.sin(i / sides * math.tau))
            ids, uv = (first + k, first + n, m), (q(k), q(k + 1), (.5, .5)); self.face(ids[::-1] if flip else ids, cell, uv[::-1] if flip else uv)

    def shelf(self, at, out, r, thick=.03, cell=PALE):
        """Трутовик: полукруглая полочка на коре."""
        out = Vector((out[0], out[1], 0)).normalized(); side = Vector((-out.y, out.x, 0)); at = Vector(at); m = len(self.v); n = 5
        self.v.append(tuple(at + Vector((0, 0, thick)))); self.v.append(tuple(at - Vector((0, 0, thick * .8))))
        for i in range(n + 1):
            w = (i / n - .5) * math.pi; self.v.append(tuple(at + out * math.cos(w) * r + side * math.sin(w) * r * 1.15 - Vector((0, 0, thick * .15))))
        for i in range(n):
            u = lambda k: (.3 + .05 * k, .55)
            self.face((m, m + 2 + i, m + 3 + i), cell, ((.4, .7), u(i), u(i + 1))); self.face((m + 1, m + 3 + i, m + 2 + i), cell, ((.4, .3), u(i + 1), u(i)))

    def mushroom(self, at, lean, h, r, stem, cap, crown, sides=7):
        at = Vector(at); top = at + Vector((lean[0], lean[1], h)); mid = at.lerp(top, .5)
        self.tube([at - Vector((0, 0, .02)), mid, top], [stem * 1.25, stem, stem * .85], 5, PALE, up=(1, 0, 0), wide=.12, step=1.2)
        rows = [(r, 0), (r * .86, crown * .5), (r * .46, crown * .9)]; rings = [self.ring(top + Vector((0, 0, z)), (0, 0, 1), (1, 0, 0), q, sides) for q, z in rows]
        for a, b, va in ((rings[0], rings[1], .15), (rings[1], rings[2], .4)):
            for k in range(sides):
                n = (k + 1) % sides; u = lambda i: .3 + .3 * i / sides
                self.face((a + k, a + n, b + n, b + k), cap, ((u(k), va), (u(k + 1), va), (u(k + 1), va + .2), (u(k), va + .2)))
        m = len(self.v); self.v += [tuple(top + Vector((0, 0, crown))), tuple(top + Vector((0, 0, crown * .12)))]
        for k in range(sides):
            n = (k + 1) % sides
            self.face((rings[2] + k, rings[2] + n, m), cap, ((.4, .6), (.45, .6), (.42, .7))); self.face((rings[0] + n, rings[0] + k, m + 1), PALE, ((.3, .5), (.34, .5), (.32, .6)))


def log():
    s, rnd = Shape(), np.random.default_rng(5); n, sides = 5, 8
    path = [(-1.25 + 2.5 * i / n, .10 * math.sin(i * 1.1), .10 + .02 * math.sin(i * 2.2)) for i in range(n + 1)]; radii = [.185, .175, .18, .16, .15, .125]
    wave = [1 + rnd.uniform(-.07, .07, sides) for _ in path]; rings = s.tube(path, radii, sides, BARK, wave=wave)
    # Рваный слом: щепа торчит неровно.
    for first, way in ((rings[0], -1), (rings[-1], 1)):
        for k in range(sides): x, y, z = s.v[first + k]; s.v[first + k] = (x + way * rnd.uniform(0, .16), y, z)
        s.cap(first, sides, RINGS, (-way * .14, 0, 0), flip=way < 0)
    for x, side, up, long in ((-.55, .9, .55, .30), (.35, -.8, .75, .22), (.8, .35, 1.0, .16)):
        d = Vector((.25, side, up)).normalized(); a = Vector((x, .05, .12)); r = s.tube([a, a + d * (.12 + long * .5), a + d * (.12 + long)], [.045, .035, .018], 5, BARK, up=(1, 0, 0), wide=.25)
        s.cap(r[-1], 5, RINGS, d * .01)
    for x, y, z, r in ((-.8, -.17, .14, .10), (-.62, -.165, .20, .075), (-.93, -.16, .22, .06), (.12, .22, .15, .085), (.27, .22, .20, .06)): s.shelf((x, y, z), (0, y), r)
    return s


def stump():
    s, rnd = Shape(), np.random.default_rng(9); sides = 11
    root = 1 + .42 * np.abs(np.sin(np.arange(sides) * 1.7 + .4)); wave = [root, 1 + (root - 1) * .45, 1 + rnd.uniform(-.06, .06, sides), 1 + rnd.uniform(-.08, .08, sides)]
    rings = s.tube([(0, 0, -.05), (0, 0, .07), (.01, 0, .24), (.02, .01, .40)], [.29, .245, .215, .20], sides, BARK, up=(1, 0, 0), wave=wave, step=.6)
    for k in range(sides): x, y, z = s.v[rings[-1] + k]; s.v[rings[-1] + k] = (x, y, z + rnd.uniform(-.09, .13))
    s.cap(rings[-1], sides, RINGS, (0, 0, -.17))
    for w, z, r in ((.5, .13, .105), (.95, .20, .08), (.35, .26, .07), (3.6, .16, .09), (4.0, .24, .065)):
        d = (math.cos(w), math.sin(w)); s.shelf((d[0] * .2, d[1] * .2, z), d, r)
    return s


def boletus():
    s = Shape()
    for x, y, h, r, lean in ((0, 0, .17, .115, (.01, 0)), (.19, .07, .12, .08, (.02, .01)), (-.10, .17, .10, .07, (-.02, .02)), (.07, -.19, .075, .055, (0, -.01))): s.mushroom((x, y, 0), lean, h, r, r * .36, BARK, r * .62)
    return s


def twigs():
    s, rnd = Shape(), np.random.default_rng(3)
    for i in range(7):
        w = rnd.uniform(0, math.pi); d = Vector((math.cos(w), math.sin(w), 0)); long = rnd.uniform(.35, .75); c = Vector((rnd.uniform(-.25, .25), rnd.uniform(-.25, .25), .02 + .012 * i)); r = rnd.uniform(.013, .026)
        side = Vector((-d.y, d.x, 0)) * rnd.uniform(-.09, .09); s.tube([c - d * long, c + side + Vector((0, 0, .03)), c + d * long], [r, r * .85, r * .4], 4, BARK, wide=.12)
        if i % 2 == 0: a = c + side * .7; q = (d + Vector((-d.y, d.x, 0)) * .8 + Vector((0, 0, .35))).normalized(); s.tube([a, a + q * long * .5], [r * .6, r * .25], 3, BARK, wide=.1)
    return s


def honey():
    s, rnd = Shape(), np.random.default_rng(12)
    for i in range(6):
        w, far = i * 2.4, .03 + .035 * math.sqrt(i); h = rnd.uniform(.09, .17) - far * .25; r = rnd.uniform(.035, .058)
        s.mushroom((math.cos(w) * far, math.sin(w) * far, 0), (math.cos(w) * .05, math.sin(w) * .05), h, r, .011, RINGS, r * .55, sides=6)
    return s


made = {}
for name, shape, smooth in (("Log", log(), 50), ("Stump", stump(), 45), ("Boletus", boletus(), 70), ("Twigs", twigs(), 60), ("Honey", honey(), 70)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    me = bpy.data.meshes.new("Litter_" + name); me.from_pydata(shape.v, [], shape.f)
    for l, q in zip(me.uv_layers.new(name="UVMap").data, shape.uv): l.uv = q
    o = bpy.data.objects.new("Litter_" + name, me); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth))
    bpy.ops.export_scene.fbx(filepath=f"{FBX}Litter_{name}.fbx", use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="OFF", bake_space_transform=True, add_leaf_bones=False, bake_anim=False)
    made[name] = sum(len(f) - 2 for f in shape.f)
print(made)
