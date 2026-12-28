"""Быстрый просмотр ассетов трассировкой лучей на процессоре: только для работы над формой, не для отчёта."""
import numpy as np, trimesh
from PIL import Image

PALETTE = {}


def env(d):
    """Условное небо с полосами софтбоксов: по ним видны изломы бликов."""
    y = d[:, 1]; c = np.where(y[:, None] > 0, [0.62, 0.74, 0.92] + (1 - np.clip(y, 0, 1)[:, None]) ** 3 * [0.3, 0.22, 0.06], [0.16, 0.155, 0.15])
    az = np.arctan2(d[:, 0], d[:, 2]); bands = (np.abs(np.sin(az * 4)) > 0.86) & (y > 0.1) & (y < 0.55)
    return np.where(bands[:, None], 1.5, c)


def render(model, eye, target, fov=30, size=(1200, 700), lod=0, materials=None, ortho=None, ground=True, ss=1):
    parts = [(m, s) for m, s in model.parts[lod].items()] if hasattr(model, 'parts') else list(model.items())
    P, N, T, M = [], [], [], []; o = 0; names = []
    for i, (m, s) in enumerate(parts):
        P.append(s.p); N.append(s.n); T.append(s.t + o); M.append(np.full(len(s.t), i)); names.append(m); o += len(s.p)
    P, N, T, M = map(np.concatenate, (P, N, T, M))
    mesh = trimesh.Trimesh(P, T, process=False); ray = trimesh.ray.ray_pyembree.RayMeshIntersector(mesh)
    W, H = size[0] * ss, size[1] * ss
    e, t = np.asarray(eye, float), np.asarray(target, float); f = t - e; f /= np.linalg.norm(f)
    r = np.cross([0, 1, 0], f); r /= np.linalg.norm(r); u = np.cross(f, r)
    jx, jy = np.meshgrid((np.arange(W) + 0.5) / W * 2 - 1, 1 - (np.arange(H) + 0.5) / H * 2); asp = W / H
    if ortho:
        O = e + jx.reshape(-1, 1) * r * ortho * asp + jy.reshape(-1, 1) * u * ortho; D = np.tile(f, (W * H, 1))
    else:
        k = np.tan(np.radians(fov / 2)); D = f + jx.reshape(-1, 1) * r * k * asp + jy.reshape(-1, 1) * u * k; D /= np.linalg.norm(D, axis=1, keepdims=True); O = np.tile(e, (W * H, 1))
    img = np.ones((W * H, 3)) * [0.78, 0.8, 0.83]
    sun = np.array([0.45, 0.8, 0.35]); sun /= np.linalg.norm(sun)
    if ground:
        with np.errstate(divide='ignore', invalid='ignore'): tt = -O[:, 1] / D[:, 1]
        gh = np.isfinite(tt) & (tt > 0) & (D[:, 1] < -1e-4)
        gp = O[gh] + D[gh] * tt[gh, None]; near = np.abs(gp).max(1) < 900
        img[gh] = 0.42; ids = np.nonzero(gh)[0][near]
        sh = ray.intersects_any(gp[near] + [0, 0.05, 0], np.tile(sun, (near.sum(), 1))); img[ids[sh]] = 0.2
    tri = ray.intersects_first(O, D); h = np.nonzero(tri >= 0)[0]; tr = tri[h]
    a, b, c = P[T[tr, 0]], P[T[tr, 1]], P[T[tr, 2]]; g = np.cross(b - a, c - a); den = np.einsum('ij,ij->i', g, D[h]); den = np.where(np.abs(den) < 1e-12, 1e-12, den)
    dist = np.einsum('ij,ij->i', g, a - O[h]) / den; p = O[h] + D[h] * dist[:, None]
    bc = trimesh.triangles.points_to_barycentric(np.stack([a, b, c], 1), p); n = np.einsum('ij,ijk->ik', bc, N[T[tr]]); n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    back = np.einsum('ij,ij->i', n, D[h]) > 0; n[back] *= -1
    gn = g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-12); gn[np.einsum('ij,ij->i', gn, D[h]) > 0] *= -1
    pal = {**PALETTE, **(materials or {})}
    alb = np.array([pal.get(m, ((0.5, 0.5, 0.5), (0.04,) * 3, 0.4))[0] for m in names])[M[tr]]; f0 = np.array([pal.get(m, ((0.5,) * 3, (0.04,) * 3, 0.4))[1] for m in names])[M[tr]]; gl = np.array([pal.get(m, ((0.5,) * 3, (0.04,) * 3, 0.4))[2] for m in names])[M[tr]]
    nl = np.clip(n @ sun, 0, 1); sh = ray.intersects_any(p + gn * 0.05, np.tile(sun, (len(p), 1))); nl = np.where(sh, 0, nl)
    rng = np.random.default_rng(1); ao = np.zeros(len(p)); K = 8
    for _ in range(K):
        q = rng.normal(size=(len(p), 3)); q /= np.linalg.norm(q, axis=1, keepdims=True); q = n + q * 0.99; q /= np.maximum(np.linalg.norm(q, axis=1, keepdims=True), 1e-6)
        ao += ~ray.intersects_any(p + gn * 0.05, q)
    ao /= K
    diff = alb * (nl[:, None] * [1.15, 1.08, 0.95] + (ao * (0.35 + 0.35 * n[:, 1]))[:, None] * [0.75, 0.88, 1.05])
    rd = D[h] - 2 * np.einsum('ij,ij->i', D[h], n)[:, None] * n; f0 = f0 if f0.ndim == 2 else f0[:, None]; fr = f0 + (1 - f0) * (1 - np.clip(-np.einsum('ij,ij->i', D[h], n), 0, 1))[:, None] ** 5
    occ = ray.intersects_any(p + gn * 0.05, rd); spec = env(rd) * np.where(occ, 0.15, 1)[:, None] * (fr * gl[:, None]) * (0.4 + 0.6 * ao)[:, None]
    img[h] = diff + spec
    img = np.clip(img / (1 + img * 0.25), 0, 1) ** (1 / 2.2)
    im = Image.fromarray((img.reshape(H, W, 3) * 255).astype(np.uint8))
    return im.resize(size, Image.LANCZOS) if ss > 1 else im


def sheet(images, cols=2):
    w, h = images[0].size; rows = -(-len(images) // cols); s = Image.new('RGB', (w * cols, h * rows))
    for i, im in enumerate(images): s.paste(im, ((i % cols) * w, (i // cols) * h))
    return s
