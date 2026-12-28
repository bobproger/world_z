"""Сборка геометрии: метры, ось Y вверх (координаты three.js). Каждая деталь — настоящий объём с фасками."""
import json, math, struct
import numpy as np

UP = np.array([0.0, 1.0, 0.0])


def norm(v):
    v = np.asarray(v, float)
    l = np.linalg.norm(v, axis=-1, keepdims=True)
    return v / np.where(l < 1e-12, 1, l)


def trs(p=(0, 0, 0), yaw=0.0, pitch=0.0, roll=0.0, s=1.0):
    cy, sy, cx, sx, cz, sz = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch), math.cos(roll), math.sin(roll)
    Ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    Rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    Rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    M = np.eye(4)
    M[:3, :3] = Ry @ Rx @ Rz * s
    M[:3, 3] = p
    return M


class Geo:
    """Набор мешей по материалам. Вершина: позиция, нормаль, uv (м), uv1 (атлас стен), paint (AO, грязь, сырость, вариация)."""

    def __init__(self):
        self.parts = {}
        self.stack = [np.eye(4)]

    # --- преобразования -------------------------------------------------
    def push(self, M):
        self.stack.append(self.stack[-1] @ M)
        return self

    def pop(self):
        self.stack.pop()

    def __enter__(self):
        return self

    def __exit__(self, *a):
        self.pop()

    # --- низкий уровень -------------------------------------------------
    def add(self, mat, pos, nrm, uv, idx, paint=(1, 0, 0, 0.5), uv1=None):
        M = self.stack[-1]
        pos = np.asarray(pos, float) @ M[:3, :3].T + M[:3, 3]
        nrm = norm(np.asarray(nrm, float) @ M[:3, :3].T)
        n = len(pos)
        paint = np.asarray(paint, float)
        if paint.ndim == 1:
            paint = np.tile(paint, (n, 1))
        uv1 = np.zeros((n, 2)) if uv1 is None else np.asarray(uv1, float)
        self.parts.setdefault(mat, []).append((pos, nrm, np.asarray(uv, float), uv1, paint, np.asarray(idx, np.int64).reshape(-1, 3)))

    def merge(self, other):
        for m, l in other.parts.items():
            self.parts.setdefault(m, []).extend(l)

    def arrays(self):
        out = {}
        for m, l in self.parts.items():
            off = np.cumsum([0] + [len(p[0]) for p in l[:-1]])
            out[m] = [np.concatenate([p[k] for p in l]) for k in range(5)] + [np.concatenate([p[5] + o for p, o in zip(l, off)])]
        return out

    def tris(self):
        return sum(len(p[5]) for l in self.parts.values() for p in l)

    # --- примитивы ------------------------------------------------------
    def quad(self, mat, a, b, c, d, paint=(1, 0, 0, 0.5), uv=None, uv1=None):
        """Обход против часовой, если смотреть с лицевой стороны."""
        P = np.array([a, b, c, d], float)
        n = norm(np.cross(P[1] - P[0], P[3] - P[0]))
        if uv is None:
            w, h = np.linalg.norm(P[1] - P[0]), np.linalg.norm(P[3] - P[0])
            uv = [[0, 0], [w, 0], [w, h], [0, h]]
        self.add(mat, P, np.tile(n, (4, 1)), uv, [0, 1, 2, 0, 2, 3], paint, uv1)

    def box(self, mat, c, size, ch=0.0, paint=(1, 0, 0, 0.5), skip='', jitter=0.0, rng=None, uvoff=(0, 0)):
        """Параллелепипед с центром c. ch — фаска; нормали граней сохраняются, поэтому ребро ловит мягкий блик."""
        c, h = np.asarray(c, float), np.asarray(size, float) / 2
        ch = min(ch, h.min() * 0.9)
        V, N, UV, I = [], [], [], []
        ids = {}
        for ax in range(3):
            for sg in (-1, 1):
                name = 'xyz'[ax] + ('-' if sg < 0 else '+')
                u, v = (ax + 1) % 3, (ax + 2) % 3
                if ax == 1:
                    u, v = 0, 2
                if ax == 0:
                    u, v = 2, 1
                if ax == 2:
                    u, v = 0, 1
                base = len(V)
                for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    p = np.zeros(3)
                    p[ax] = sg * h[ax]
                    p[u] = su * (h[u] - ch)
                    p[v] = sv * (h[v] - ch)
                    ids[(ax, sg, *(np.sign(p) * 1).astype(int))] = len(V)
                    V.append(p)
                    n = np.zeros(3)
                    n[ax] = sg
                    N.append(n)
                    UV.append([p[u] + c[u] + uvoff[0], p[v] + c[v] + uvoff[1]])
                if name in skip.split():
                    continue
                e1, e2 = V[base + 1] - V[base], V[base + 3] - V[base]
                f = [0, 1, 2, 0, 2, 3] if np.cross(e1, e2)[ax] * sg > 0 else [0, 2, 1, 0, 3, 2]
                I += [base + k for k in f]
        V = np.array(V)
        if ch > 0:
            sk = skip.split()
            for a, b in ((0, 1), (0, 2), (1, 2)):
                t = 3 - a - b
                for sa in (-1, 1):
                    for sb in (-1, 1):
                        if 'xyz'[a] + '-+'[sa > 0] in sk or 'xyz'[b] + '-+'[sb > 0] in sk:
                            continue
                        q = []
                        for (ax, sg, st) in ((a, sa, -1), (b, sb, -1), (b, sb, 1), (a, sa, 1)):
                            s = [0, 0, 0]
                            s[a], s[b], s[t] = sa, sb, st
                            q.append(ids[(ax, sg, *s)])
                        n = np.zeros(3)
                        n[a], n[b] = sa, sb
                        if np.dot(np.cross(V[q[1]] - V[q[0]], V[q[3]] - V[q[0]]), n) < 0:
                            q = q[::-1]
                        I += [q[0], q[1], q[2], q[0], q[2], q[3]]
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        t = [ids[(k, (sx, sy, sz)[k], sx, sy, sz)] for k in range(3)]
                        if np.dot(np.cross(V[t[1]] - V[t[0]], V[t[2]] - V[t[0]]), (sx, sy, sz)) < 0:
                            t = t[::-1]
                        I += t
        if jitter and rng is not None:
            k = {}
            for i, p in enumerate(V):
                key = tuple(np.sign(p).astype(int))
                k.setdefault(key, rng.normal(0, jitter, 3))
                V[i] = p + k[key]
        self.add(mat, V + c, N, UV, I, paint)

    def tube(self, mat, path, r, seg=8, paint=(1, 0, 0, 0.5), cap=True, closed=False, uvscale=1.0):
        """Труба вдоль ломаной; r — число или радиус в каждой точке."""
        P = np.asarray(path, float)
        n = len(P)
        R = np.full(n, r, float) if np.isscalar(r) else np.asarray(r, float)
        T = np.zeros_like(P)
        T[1:-1] = norm(P[2:] - P[:-2])
        T[0], T[-1] = norm(P[1] - P[0]), norm(P[-1] - P[-2])
        if closed:
            T[0] = T[-1] = norm(P[1] - P[-2])
        ref = np.array([0, 1, 0.0]) if abs(T[0][1]) < 0.9 else np.array([1, 0, 0.0])
        u = norm(np.cross(T[0], ref))
        a = np.linspace(0, 2 * np.pi, seg + 1)
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
        V, N, UV = [], [], []
        for i in range(n):
            u = norm(u - T[i] * np.dot(u, T[i]))
            v = np.cross(T[i], u)
            d = np.cos(a)[:, None] * u + np.sin(a)[:, None] * v
            V.append(P[i] + d * R[i])
            N.append(d)
            UV.append(np.stack([a / (2 * np.pi) * max(0.02, 2 * np.pi * R.max()) * uvscale, np.full(seg + 1, L[i]) * uvscale], 1))
        V, N, UV = map(np.concatenate, (V, N, UV))
        i, j = np.meshgrid(np.arange(n - 1), np.arange(seg), indexing='ij')
        q = (i * (seg + 1) + j).ravel()
        w = seg + 1
        I = np.stack([q, q + 1, q + w + 1, q, q + w + 1, q + w], 1)
        pa = np.asarray(paint, float)
        if pa.ndim == 2:
            pa = np.repeat(pa, w, 0)
        self.add(mat, V, N, UV, I, pa)
        if cap and not closed:
            for k, sg in ((0, -1), (n - 1, 1)):
                ring = V[k * w:k * w + seg]
                t = T[k] * sg
                I = [[0, 1 + (m + 1) % seg, 1 + m] if sg < 0 else [0, 1 + m, 1 + (m + 1) % seg] for m in range(seg)]
                self.add(mat, np.vstack([P[k], ring]), np.tile(t, (seg + 1, 1)), np.zeros((seg + 1, 2)) + 0.01 * np.random.rand(seg + 1, 2), I,
                         paint if np.ndim(paint) == 1 else np.asarray(paint)[k])

    def bar(self, mat, a, b, w, h=None, ch=0.0, paint=(1, 0, 0, 0.5), up=UP):
        """Прямой профиль w×h между двумя точками."""
        a, b = np.asarray(a, float), np.asarray(b, float)
        d = b - a
        L = np.linalg.norm(d)
        z = d / L
        up = np.asarray(up, float)
        if abs(np.dot(z, up)) > 0.98:
            up = np.array([1.0, 0, 0])
        x = norm(np.cross(up, z))
        y = np.cross(z, x)
        M = np.eye(4)
        M[:3, 0], M[:3, 1], M[:3, 2], M[:3, 3] = x, y, z, (a + b) / 2
        with self.push(M):
            self.box(mat, (0, 0, 0), (w, h or w, L), ch, paint)

    def lathe(self, mat, prof, seg=16, paint=(1, 0, 0, 0.5), axis='y'):
        """Тело вращения: prof = [(r, y), ...] снизу вверх по внешней стороне."""
        P = np.asarray(prof, float)
        n = len(P)
        d = np.gradient(P, axis=0) if n > 2 else np.tile(P[1] - P[0], (2, 1))
        nr = norm(np.stack([d[:, 1], -d[:, 0]], 1))
        a = np.linspace(0, 2 * np.pi, seg + 1)
        c, s = np.cos(a), np.sin(a)
        L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
        V = np.stack([np.outer(P[:, 0], c), np.repeat(P[:, 1:2], seg + 1, 1), np.outer(P[:, 0], s)], -1).reshape(-1, 3)
        N = np.stack([np.outer(nr[:, 0], c), np.repeat(nr[:, 1:2], seg + 1, 1), np.outer(nr[:, 0], s)], -1).reshape(-1, 3)
        UV = np.stack([np.tile(a * P[:, 0].max(), n), np.repeat(L, seg + 1)], 1)
        i, j = np.meshgrid(np.arange(n - 1), np.arange(seg), indexing='ij')
        w = seg + 1
        q = (i * w + j).ravel()
        I = np.stack([q, q + w + 1, q + 1, q, q + w, q + w + 1], 1)
        if axis != 'y':
            k = [1, 0, 2] if axis == 'x' else [0, 2, 1]
            V, N, I = V[:, k], N[:, k], I[:, ::-1]
        self.add(mat, V, N, UV, I, paint)

    def bolt(self, mat, p, n, r=0.009, h=0.007, washer=True, paint=(1, 0.2, 0, 0.5)):
        """Шестигранная головка с шайбой, ориентированная по нормали n."""
        n = norm(n)
        p = np.asarray(p, float)
        if washer:
            self.tube(mat, [p, p + n * h * 0.25], r * 1.55, 10, paint)
        self.tube(mat, [p + n * h * 0.2, p + n * h], r, 6, paint)


def bumpy(path, amp, rng):
    P = np.asarray(path, float)
    return P + rng.normal(0, amp, P.shape)


def resample(path, step):
    P = np.asarray(path, float)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    t = np.linspace(0, L[-1], max(2, int(round(L[-1] / step)) + 1))
    return np.stack([np.interp(t, L, P[:, k]) for k in range(P.shape[1])], 1)


# --- сведение материалов ----------------------------------------------------
# Десятки «красок» сводятся к нескольким материалам с цветом в вершинах: меньше draw calls на телефоне.
# Значения — линейное альбедо, измеренное для похожих поверхностей, без чистого белого и чёрного.
REMAP = {
    'plaster_a': ('plaster', (.60, .48, .36)), 'plaster_b': ('plaster', (.52, .50, .46)), 'plaster_c': ('plaster', (.62, .53, .33)), 'plaster_d': ('plaster', (.47, .44, .41)),
    'plaster_a_fix': ('plaster', (.55, .47, .38)), 'plaster_b_fix': ('plaster', (.44, .43, .41)), 'plaster_c_fix': ('plaster', (.55, .49, .36)), 'plaster_d_fix': ('plaster', (.54, .50, .44)), 'fix_grey': ('plaster', (.36, .355, .34)), 'fix_light': ('plaster', (.63, .61, .56)),
    'spall': ('plinth', (.60, .55, .48)), 'metal_gas': ('painted', (.50, .33, .06)),
    'sealant': ('plinth', (.55, .52, .48)), 'mastic': ('plinth', (.80, .78, .74)), 'plinth': ('plinth', (.66, .62, .57)),
    'concrete_rough': ('concrete', (.80, .77, .72)), 'curb': ('curb', (.84, .81, .76)), 'concrete_step': ('curb', (.88, .86, .81)), 'paving': ('curb', (.72, .69, .64)), 'stone': ('concrete', (.40, .37, .33)),
    'metal_white': ('painted', (.66, .65, .61)), 'metal_white_old': ('painted', (.55, .52, .45)), 'metal_grey': ('painted', (.23, .24, .24)), 'metal_green': ('painted', (.045, .16, .085)), 'metal_blue': ('painted', (.10, .17, .27)),
    'metal_brown': ('painted', (.105, .045, .033)), 'metal_yellow': ('painted', (.52, .36, .07)), 'metal_door': ('painted', (.115, .10, .085)), 'metal_sheet': ('painted', (.36, .40, .35)), 'metal_sill': ('painted', (.40, .39, .36)),
    'metal_garage': ('painted', (.12, .17, .13)), 'wood_frame': ('painted', (.50, .46, .37)), 'wood_brown': ('painted', (.17, .085, .045)), 'wood_green': ('painted', (.09, .17, .10)),
    'plastic_grey': ('painted', (.17, .17, .17)), 'plastic_white': ('painted', (.52, .50, .44)), 'rubber': ('painted', (.022, .022, .023)), 'tyre': ('tyre', (.30, .29, .275)), 'cable': ('painted', (.028, .028, .030)), 'wire': ('wire', (.028, .028, .030)), 'glass_lamp': ('painted', (.55, .55, .50)),
    'metal_rust': ('rust', (.80, .70, .62)), 'metal_cast': ('rust', (.26, .25, .24)), 'metal_roof': ('rust', (.55, .33, .25)), 'galvanised': ('painted', (.36, .38, .39)), 'roof_felt': ('concrete', (.13, .13, .13)),
    'cloth_a': ('interior', (.58, .55, .48)), 'cloth_b': ('interior', (.36, .22, .15)), 'cloth_c': ('interior', (.24, .32, .33)),
    'interior': ('interior', (.42, .39, .33)), 'interior_room': ('interior', (.44, .40, .33)), 'interior_green': ('interior', (.13, .22, .17)),
}


# --- запись GLB ------------------------------------------------------------
def write_glb(path, nodes):
    """nodes: {имя узла: Geo}. Материалы записываются только именами — текстуры назначает рантайм."""
    buf, views, acc, meshes, mats, gn = bytearray(), [], [], [], {}, []

    def view(a, target):
        while len(buf) % 4:
            buf.append(0)
        views.append({'buffer': 0, 'byteOffset': len(buf), 'byteLength': a.nbytes, 'target': target})
        buf.extend(a.tobytes())
        return len(views) - 1

    def accessor(a, ctype, typ, target=34962, normalized=False, mm=False):
        d = {'bufferView': view(a, target), 'componentType': ctype, 'count': len(a) if typ != 'SCALAR' else a.size, 'type': typ}
        if normalized:
            d['normalized'] = True
        if mm:
            d['min'], d['max'] = a.min(0).tolist(), a.max(0).tolist()
        acc.append(d)
        return len(acc) - 1

    for name, g in nodes.items():
        prims = []
        groups = {}
        for m, a in g.arrays().items():
            t, rgb = REMAP.get(m, (m, (1, 1, 1)))
            groups.setdefault(t, []).append((*a[:5], np.tile((*np.sqrt(np.clip(rgb, 0, 1)), 1. if m.startswith(('metal', 'galv')) else .5 if m.startswith('wood') else 0. if t == 'painted' or m == 'spall' or m.startswith('cloth') else .25 if m == 'interior_room' else 1.), (len(a[0]), 1)), a[5]))  # альфа: что под краской — сталь, дерево или ничего
        for m, l in groups.items():
            off = np.cumsum([0] + [len(p[0]) for p in l[:-1]])
            P, N, UV, UV1, C, TI = [np.concatenate([p[k] for p in l]) for k in range(6)]
            I = np.concatenate([p[6] + o for p, o in zip(l, off)])
            if not len(I):
                continue
            mi = mats.setdefault(m, len(mats))
            at = {
                'POSITION': accessor(P.astype('<f4'), 5126, 'VEC3', mm=True),
                'NORMAL': accessor(N.astype('<f4'), 5126, 'VEC3'),
                'TEXCOORD_0': accessor(UV.astype('<f4'), 5126, 'VEC2'),
                '_PAINT': accessor((np.clip(C, 0, 1) * 255 + 0.5).astype('u1'), 5121, 'VEC4', normalized=True),
                '_TINT': accessor((np.clip(TI, 0, 1) * 255 + .5).astype('u1'), 5121, 'VEC4', normalized=True),
            }
            if np.any(UV1):
                at['TEXCOORD_1'] = accessor(UV1.astype('<f4'), 5126, 'VEC2')
            prims.append({'attributes': at, 'indices': accessor(I.astype('<u4').reshape(-1, 1), 5125, 'SCALAR', 34963), 'material': mi})
        if prims:
            meshes.append({'name': name, 'primitives': prims})
            gn.append({'name': name, 'mesh': len(meshes) - 1})
    doc = {'asset': {'version': '2.0', 'generator': 'reality tools/world'}, 'scene': 0, 'scenes': [{'nodes': list(range(len(gn)))}], 'nodes': gn, 'meshes': meshes,
           'materials': [{'name': m, 'doubleSided': False} for m in mats], 'accessors': acc, 'bufferViews': views, 'buffers': [{'byteLength': len(buf)}]}
    j = json.dumps(doc, separators=(',', ':')).encode()
    j += b' ' * (-len(j) % 4)
    buf += b'\0' * (-len(buf) % 4)
    with open(path, 'wb') as f:
        f.write(struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(j) + 8 + len(buf)))
        f.write(struct.pack('<II', len(j), 0x4E4F534A) + j)
        f.write(struct.pack('<II', len(buf), 0x004E4942) + bytes(buf))
