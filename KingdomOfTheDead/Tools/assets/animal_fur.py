"""Живое тело вместо гранёного: части зверя срастаются в одну гладкую кожу, веса костей переносятся с прежней сетки,
а окраска запекается картинкой с настоящей шерстью вдоль роста волоса. Скелет и движения не меняются."""
import math
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

SIZE = 1024


def grid(seed, n=64):
    return np.random.default_rng(seed).random((n, n, n)).astype(np.float32)


CUBE = grid(7)


def noise(p):
    i = np.floor(p).astype(int); f = (p - i).astype(np.float32); f = f * f * (3 - 2 * f); n = CUBE.shape[0]; i %= n; j = (i + 1) % n
    out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
                out = out + w * CUBE[(j if a else i)[:, 0], (j if b else i)[:, 1], (j if c else i)[:, 2]]
    return out


def relax(co, edges, times, up=.5, down=-.53):
    """Сглаживание без усадки: тонкие ноги не худеют."""
    count = np.zeros(len(co)); np.add.at(count, edges[:, 0], 1); np.add.at(count, edges[:, 1], 1); count = np.maximum(count, 1)[:, None]
    for _ in range(times):
        for k in (up, down):
            s = np.zeros_like(co); np.add.at(s, edges[:, 0], co[edges[:, 1]]); np.add.at(s, edges[:, 1], co[edges[:, 0]]); co = co + (s / count - co) * k
    return co


def body(verts, faces, sharp, voxel, budget):
    # Тело из восьмигранных труб сперва скругляется; уши и щетина остаются как есть.
    me = bpy.data.meshes.new("round"); me.from_pydata(verts, [], [f for f, s in zip(faces, sharp) if not s]); o = bpy.data.objects.new("round", me); bpy.context.scene.collection.objects.link(o)
    bpy.ops.object.select_all(action="DESELECT"); bpy.context.view_layer.objects.active = o; o.select_set(True); m = o.modifiers.new("s", "SUBSURF"); m.levels = 2; bpy.ops.object.modifier_apply(modifier="s")
    thick = .32 * voxel
    points = [x.co + x.normal * thick for x in o.data.vertices]; round_ = [tuple(p.vertices) for p in o.data.polygons]; bpy.data.objects.remove(o); n = len(points)
    verts, faces = points + list(verts), round_ + [tuple(i + n for i in f) for f, s in zip(faces, sharp) if s]
    me = bpy.data.meshes.new("body"); me.from_pydata(verts, [], faces); o = bpy.data.objects.new("body", me); bpy.context.scene.collection.objects.link(o)
    bpy.ops.object.select_all(action="DESELECT"); bpy.context.view_layer.objects.active = o; o.select_set(True)
    m = o.modifiers.new("r", "REMESH"); m.mode = "VOXEL"; m.voxel_size = voxel; bpy.ops.object.modifier_apply(modifier="r")
    co = np.array([v.co[:] for v in o.data.vertices]); e = np.array([x.vertices[:] for x in o.data.edges]); co = relax(co, e, 9)
    for v, c in zip(o.data.vertices, co): v.co = c
    m = o.modifiers.new("d", "DECIMATE"); m.ratio = min(1, budget / sum(len(p.vertices) - 2 for p in o.data.polygons)); m.use_collapse_triangulate = True; bpy.ops.object.modifier_apply(modifier="d")
    v, f = [x.co.copy() for x in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons]; bpy.data.objects.remove(o)
    return v, f


def skin(source, hard, voxel, budget):
    """source: прежняя сетка (точки, веса, грани с краской); hard — краски, которые остаются отдельными предметами: глаза и рога."""
    small = [i in source.sharp for i, f in enumerate(source.faces) if f[1] not in hard]; soft = [f for f in source.faces if f[1] not in hard]; rest = [f for f in source.faces if f[1] in hard]
    v, f = body(source.verts, [x[0] for x in soft], small, voxel, budget)
    tree = BVHTree.FromPolygons(source.verts, [x[0] for x in soft]); weights = []
    for p in v:
        at, _, k, _ = tree.find_nearest(p); ids = soft[k][0]; near = [1 / max((source.verts[i] - at).length, 1e-4) ** 2 for i in ids]; w = {}
        for i, q in zip(ids, near):
            for bone, value in source.weights[i].items(): w[bone] = w.get(bone, 0) + value * q
        t = sum(w.values()); weights.append({b: x / t for b, x in w.items()})
    around = [set() for _ in v]
    for x in f:
        for i in x: around[i].update(j for j in x if j != i)
    for _ in range(3):
        fresh = []
        for i, w in enumerate(weights):
            q = {b: x * 1.5 for b, x in w.items()}
            for j in around[i]:
                for b, x in weights[j].items(): q[b] = q.get(b, 0) + x / len(around[i])
            q = dict(sorted(q.items(), key=lambda x: -x[1])[:4]); t = sum(q.values()); fresh.append({b: x / t for b, x in q.items() if x / t > .02})
        weights = fresh
    cells = [None] * len(f); used = {}
    for ids, cell, _, _ in rest:
        out = []
        for i in ids:
            if i not in used: used[i] = len(v); v.append(source.verts[i]); weights.append(source.weights[i])
            out.append(used[i])
        f.append(tuple(out)); cells.append(cell)
    return v, f, weights, cells, tree, [x[1] for x in soft]


def unwrap(o):
    bpy.ops.object.select_all(action="DESELECT"); bpy.context.view_layer.objects.active = o; o.select_set(True); bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=.006, area_weight=.4); bpy.ops.object.mode_set(mode="OBJECT")


def bake(o, cells, tree, soft, paint, seed, fur, plain):
    """Картинка зверя: на каждую точку — место на теле, нормаль, краска ближайшей прежней грани с рваной границей и волос."""
    me = o.data; me.calc_loop_triangles(); uv = me.uv_layers[0].data; at = np.zeros((SIZE, SIZE, 3), np.float32); nn = np.zeros((SIZE, SIZE, 3), np.float32); own = np.full((SIZE, SIZE), -2, int)
    for t in me.loop_triangles:
        q = np.array([uv[i].uv[:] for i in t.loops]) * SIZE; p = np.array([me.vertices[i].co[:] for i in t.vertices]); n = np.array([me.vertices[i].normal[:] for i in t.vertices])
        x0, y0 = np.floor(q.min(0)).astype(int) - 2; x1, y1 = np.ceil(q.max(0)).astype(int) + 3; x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, SIZE), min(y1, SIZE)
        if x1 <= x0 or y1 <= y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5); d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
        if abs(d) < 1e-9: continue
        a = ((q[1, 1] - q[2, 1]) * (gx - q[2, 0]) + (q[2, 0] - q[1, 0]) * (gy - q[2, 1])) / d; b = ((q[2, 1] - q[0, 1]) * (gx - q[2, 0]) + (q[0, 0] - q[2, 0]) * (gy - q[2, 1])) / d; c = 1 - a - b
        pad = 1.6 / max(math.sqrt(abs(d)), 2); inside = np.minimum(np.minimum(a, b), c); s = np.s_[y0:y1, x0:x1]; put = (inside > -pad * 1.6) & ((own[s] == -2) | (inside >= 0)); w = np.stack([a, b, c], -1)[put]
        at[s][put] = w @ p; nn[s][put] = w @ n; own[s][put] = cells[t.polygon_index] if cells[t.polygon_index] is not None else -1
    seen = own > -2; P, N, kind = at[seen], nn[seen], own[seen]; N /= np.maximum(np.linalg.norm(N, axis=1), 1e-5)[:, None]
    # Волос лежит от морды к хвосту и вниз; ближе к копытам — только вниз.
    top = P[:, 2].max(); leg = np.clip(1 - P[:, 2] / (top * .38), 0, 1)[:, None]; D = np.array([[0, 1, -.35]]) * (1 - leg) + np.array([[0, .1, -1]]) * leg; D = D - N * (D * N).sum(1)[:, None]; D /= np.maximum(np.linalg.norm(D, axis=1), 1e-4)[:, None]
    swirl = np.stack([noise(P * 6 / fur + k * 9.7) - .5 for k in range(3)], -1); D = D + swirl * .5
    hair = sum(noise(P * 190 / fur + D * (k * 1.15) + 31) for k in range(-5, 6)) / 11; clump = sum(noise(P * 46 / fur + D * (k * .8) + 11) for k in range(-3, 4)) / 7
    hair = np.clip((hair - .5) * 4.6, -1, 1); clump = np.clip((clump - .5) * 3.4, -1, 1)
    table = np.array(paint, float); colour = np.zeros((len(P), 3)); body = kind == -1; rnd = np.random.default_rng(seed); idx = np.nonzero(body)[0]
    # Границы красок рваные, вдоль волоса: несколько проб со сдвигом.
    shift = (noise(P * 70 / fur + 5) - .5)[:, None] * D * .11 * fur; tries = 4
    for k in range(tries):
        q = P[idx] + shift[idx] + rnd.normal(0, .013 * fur, (len(idx), 3)) + D[idx] * .02 * fur * (k - 1.5)
        colour[idx] += table[[soft[tree.find_nearest(Vector(x))[2]] for x in q]] / tries
    colour[~body] = table[kind[~body]]
    lum = 1 + .30 * hair + .17 * clump + .10 * (noise(P * 9 / fur) - .5); tone = np.stack([1 + .05 * clump, np.ones(len(P)), 1 - .06 * clump], -1)
    furry = body & ~np.isin([0] * len(P), [1]); bald = np.zeros(len(P), bool)
    for c in plain: bald |= np.abs(colour - table[c]).sum(1) < 24
    lum = np.where(furry & ~bald, lum, 1 + .07 * hair); shade = .80 + .20 * np.clip(N[:, 2] * .5 + .72, 0, 1)
    out = np.zeros((SIZE, SIZE, 3)); out[...] = table[0] * .8; out[seen] = (colour * tone * (lum * shade)[:, None]).clip(0, 255)
    return out


def finish(source, name, material, rig, hard, voxel, budget, fur, paint, plain, corner):
    v, f, weights, cells, tree, soft = skin(source, hard, voxel, budget); me = bpy.data.meshes.new(name); me.from_pydata(v, [], f)
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); me.uv_layers.new(name="UVMap"); unwrap(o); me = o.data
    picture = bake(o, cells, tree, soft, paint, sum(map(ord, name)), fur, plain)
    for l in me.uv_layers[0].data: l.uv = ((l.uv[0] + corner[0]) / 2, (l.uv[1] + corner[1]) / 2)
    for p, c in zip(me.polygons, cells): p.use_smooth = True
    me.materials.append(material); groups = {}
    for i, w in enumerate(weights):
        for bone, value in w.items():
            if bone not in groups: groups[bone] = o.vertex_groups.new(name=bone)
            groups[bone].add([i], value, "REPLACE")
    o.parent = rig; o.modifiers.new("Armature", "ARMATURE").object = rig; me.calc_loop_triangles(); print(f"  {name}: {len(me.loop_triangles)} треугольников, {len(rig.data.bones)} костей")
    return o, picture
