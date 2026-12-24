#!/usr/bin/env python3
"""Второй проход по новым землям, после build_east.py: берёзовые рощи, горная сосна, скалы на кручах и мосты через реки.

Земля, дороги и реки не меняются. Каталог моделей карты дополняется двумя породами и кладётся рядом с новыми чанками;
исходный каталог комплекта остаётся как есть. Запуск: python3 Tools/map/dress_east.py (нужны numpy и scipy)."""
import csv, io, json, math, os, re, struct
import numpy as np
import scipy.ndimage as nd

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OLD, OUT = ROOT + "/Assets/Veyrholm/MapData/", ROOT + "/Assets/Kingdom/Map/"
RECORD = np.dtype([("a", "<u2"), ("p", "u1"), ("f", "u1"), ("i", "<u4"), ("x", "<f4"), ("z", "<f4"), ("y", "<f4"), ("w", "<f4"), ("s", "<f4")])
X0, Z0, STEP, LAND = -1280.0, -960.0, 2.0, 1290.0
OAK, ALDER, FIR = 0, 1, 2
W, H = (int(v) for v in re.search(r"Width = (\d+), Height = (\d+)", open(ROOT + "/Assets/Kingdom/Core/Data/PlanningGrid.cs").read()).groups())
height = np.fromfile(OUT + "Height_2m_Centimetres_I16_LE.bytes", "<i2").reshape(H, W) / 100.0


def at(x, z, field=height):
    return nd.map_coordinates(field, [np.atleast_1d((np.asarray(z) - Z0) / STEP), np.atleast_1d((np.asarray(x) - X0) / STEP)], order=1)


def table(name, folder=OUT):
    return list(csv.DictReader(open(folder + name, encoding="utf-8-sig")))


def catalog():
    items = json.load(open(OLD + "Asset_Catalog.json", encoding="utf-8-sig"))
    first = len(items)
    for name, tris in (("Birch", [2181, 662, 189]), ("MountainPine", [2327, 480, 231])):
        items.append(dict(kind="tree", name=name, species=name, fbx=[f"Assets/Kingdom/Realms/FBX/{name}_LOD{i}.fbx" for i in range(3)], triangles=tris, cut_height_m=0.48, stump_fell_separate=True))
    json.dump(items, open(OUT + "Asset_Catalog.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    return first, first + 1


def bridges():
    """Настил лежит вровень с берегами: оба конца на высоте земли, поэтому въезд без ступеньки и помоста."""
    rows = ["model,east,north,yaw,low,high"]
    for f in table("Fords.csv"):
        x, z, yaw, wide = float(f["east"]), float(f["north"]), float(f["yaw"]), float(f["half_width"])
        model, half = ("KD_Bridge_Stone", 9.0) if wide > 5 else ("KD_Bridge_Wood", 6.0)
        d = (math.sin(math.radians(yaw)), math.cos(math.radians(yaw)))
        # Середина сдвигается вдоль дороги, пока берега не сравняются.
        shift = min(np.arange(-2.5, 2.6, 0.25), key=lambda s: abs(at(x + d[0] * (s - half), z + d[1] * (s - half))[0] - at(x + d[0] * (s + half), z + d[1] * (s + half))[0]) + abs(s) * 0.02)
        x, z = x + d[0] * shift, z + d[1] * shift
        ends = [max(at(x + d[0] * k * half + d[1] * w, z + d[1] * k * half - d[0] * w)[0] for w in (-1.5, 0, 1.5)) + 0.06 for k in (-1, 1)]
        print("мост", f["road"], model, "настил", [round(float(e), 2) for e in ends], "вода", f["surface"])
        rows.append(f"{model},{x:.2f},{z:.2f},{yaw:.1f},{ends[0]:.2f},{ends[1]:.2f}")
    open(OUT + "Bridges.csv", "w").write("\n".join(rows) + "\n")


def cliffs():
    gz, gx = np.gradient(nd.gaussian_filter(height, 1.5), STEP)
    slope = np.degrees(np.arctan(np.hypot(gx, gz)))
    zz, xx = np.mgrid[0:H, 0:W]
    xx, zz = xx * STEP + X0, zz * STEP + Z0
    ok = (xx > LAND) & (slope > 30) & (slope < 50) & (height > 14) & (height < 92)
    for r in table("Roads.csv"):
        x, z = float(r["east"]), float(r["north"])
        if x < LAND - 60:
            continue
        i, j = int((x - X0) / STEP), int((z - Z0) / STEP)
        ok[max(0, j - 9):j + 10, max(0, i - 9):i + 10] = False
    for name, keep, ex, no in (("Kingdoms.csv", 130, "east", "north"), ("Camp_Candidates.csv", 45, "east_m", "north_m"), ("Exploration_Points.csv", 45, "east_m", "north_m")):
        for r in table(name):
            if ex not in r:
                ex, no = next(k for k in r if k.startswith("east")), next(k for k in r if k.startswith("north"))
            ok &= np.hypot(xx - float(r[ex]), zz - float(r[no])) > keep
    order = np.argsort(-(slope + np.random.default_rng(301).uniform(0, 9, slope.shape))[ok])
    px, pz, taken = xx[ok][order], zz[ok][order], []
    for x, z in zip(px, pz):
        if all((x - a) ** 2 + (z - b) ** 2 > 68 ** 2 for a, b, *_ in taken):
            i, j = int((x - X0) / STEP), int((z - Z0) / STEP)
            down = math.degrees(math.atan2(-gx[j, i], -gz[j, i])) % 360
            k = len(taken) % 3
            scale = (1.25, 1.1, 0.95)[k] * (0.85 + 0.35 * ((len(taken) * 7) % 5) / 4)
            half = (3.45, 3.9, 4.05)[k] * scale
            d = (math.sin(math.radians(down)), math.cos(math.radians(down)))
            wide = (4.9, 6.75, 5.7)[k] * scale
            foot = min(float(at(x + d[0] * half + d[1] * w, z + d[1] * half - d[0] * w)[0]) for w in (-wide * 0.8, 0, wide * 0.8))
            taken.append((x, z, foot - 0.5, down, scale, k + 1, max(half, wide)))
        if len(taken) == 44:
            break
    open(OUT + "Cliffs.csv", "w").write("model,east,north,elevation,yaw,scale\n" + "\n".join(f"Cliff_0{k},{x:.1f},{z:.1f},{y:.2f},{w:.0f},{s:.2f}" for x, z, y, w, s, k, _ in taken) + "\n")
    print("скал", len(taken))
    return taken


def forest(birch, pine, rocks):
    rng = np.random.default_rng(302)
    grove = nd.gaussian_filter(rng.normal(size=(H // 8 + 1, W // 8 + 1)), 5)
    grove /= grove.std()
    counts = [0, 0, 0]
    for f in sorted(os.listdir(OUT + "Chunks")):
        if not f.endswith(".bytes") or int(f[1:3]) < 9:
            continue
        path = OUT + "Chunks/" + f
        rec = np.frombuffer(open(path, "rb").read()[12:], RECORD).copy()
        assert not (rec["a"] >= birch).any(), "второй проход уже сделан: сперва build_east.py"
        new = rec["x"] > LAND
        g = nd.map_coordinates(grove, [(rec["z"] - Z0) / 16, (rec["x"] - X0) / 16], order=1)
        u = np.random.default_rng(int(f[1:3]) * 100 + int(f[5:7])).uniform(size=len(rec))
        leafy = new & np.isin(rec["a"], (OAK, ALDER)) & (rec["f"] == 1) & (rec["y"] < 50)
        rec["a"][leafy & (u < np.clip((g - 0.35) * 0.9, 0.04, 0.82))] = birch
        rec["a"][new & (rec["a"] == FIR) & (rec["f"] == 1) & (u < np.clip((rec["y"] - 26) / 40, 0.0, 0.7))] = pine
        keep = np.ones(len(rec), bool)
        for x, z, *_, r in rocks:
            keep &= (rec["x"] - x) ** 2 + (rec["z"] - z) ** 2 > (r * 0.85) ** 2
        rec = rec[keep]
        counts = [counts[0] + int((rec["a"] == birch).sum()), counts[1] + int((rec["a"] == pine).sum()), counts[2] + int((~keep).sum())]
        open(path, "wb").write(b"VHMP" + struct.pack("<HHI", 1, 28, len(rec)) + rec.tobytes())
    print("берёз", counts[0], "горных сосен", counts[1], "убрано из-под скал", counts[2])


def boulders(name, count, first=90000):
    """Камни у лагеря, где до железа далеко ходить. Повторный запуск убирает прежние и кладёт те же."""
    camp = next(r for r in table("Camp_Candidates.csv") if name in r.values())
    cx, cz = float(next(v for k, v in camp.items() if k.startswith("east"))), float(next(v for k, v in camp.items() if k.startswith("north")))
    roads = [(float(r["east"]), float(r["north"])) for r in table("Roads.csv")]
    rng, spots = np.random.default_rng(303), []
    while len(spots) < count:
        a, d = rng.uniform(0, 2 * math.pi), rng.uniform(38, 210)
        x, z = cx + math.sin(a) * d, cz + math.cos(a) * d
        ground = [float(at(x + i, z + j)[0]) for i in (-3, 0, 3) for j in (-3, 0, 3)]
        if min(ground) < 3 or max(ground) - min(ground) > 2.6 or any((x - q) ** 2 + (z - w) ** 2 < 64 for q, w in roads) or any((x - q[0]) ** 2 + (z - q[1]) ** 2 < 100 for q in spots):
            continue
        spots.append((x, z, float(at(x, z)[0]), int(rng.integers(4, 10)), float(rng.uniform(0, 360)), float(rng.uniform(0.9, 2.4))))
    for f in sorted(os.listdir(OUT + "Chunks")):
        if not f.endswith(".bytes"):
            continue
        rec = np.frombuffer(open(OUT + "Chunks/" + f, "rb").read()[12:], RECORD).copy()
        old = (rec["p"] == 4) & (rec["i"] >= first)
        mine = [(k, s) for k, s in enumerate(spots) if int((s[0] - X0) // 256) == int(f[1:3]) and int((s[1] - Z0) // 256) == int(f[5:7])]
        if not old.any() and not mine:
            continue
        more = np.zeros(len(mine), RECORD)
        for r, (k, (x, z, y, kind, yaw, scale)) in zip(more, mine):
            big = (0, 0, 0, 0, 1.9, 2.1, 3.2, 1.9, 2.2, 2.8)[kind] * 0.5 * scale
            r["a"], r["p"], r["f"], r["i"], r["x"], r["z"], r["y"], r["w"], r["s"] = kind, 4, 2, first + k, x, z, y - 0.12 * big, yaw, big
        rec = np.concatenate([rec[~old], more])
        open(OUT + "Chunks/" + f, "wb").write(b"VHMP" + struct.pack("<HHI", 1, 28, len(rec)) + rec.tobytes())
    print("камней у лагеря", name, count)


if __name__ == "__main__":
    import sys
    if "--boulders" not in sys.argv:
        b, p = catalog()
        bridges()
        forest(b, p, cliffs())
    boulders("Перешеек", 30)
