"""Контрольные ассеты: куб 100 см и сфера радиусом 50 см для проверки масштаба, осей и материалов."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import geo

OUT = sys.argv[1]


def box_uv(p, n):
    a = np.abs(n).argmax(1); u = np.where(a == 0, p[:, 2], p[:, 0]); v = np.where(a == 1, p[:, 2], p[:, 1])
    return np.stack([u / 100 + 0.5, 0.5 - v / 100], 1)


m = geo.Model('ControlCube').add('Neutral', geo.rbox((100, 100, 100), 0.5, 1, (0, 50, 0)), 0, box_uv)
m.write_glb(os.path.join(OUT, 'control_cube.glb'))

# Шар и плоскость рядом с машиной: тот же материал краски на простой форме. Цвет вершин 1 - затенения щелей нет.
def white(s): s.c = np.ones((len(s.p), 4)); return s


def sphere():
    s = geo.revolve([(max(1e-3, 50 * np.sin(a)), 50 * np.cos(a)) for a in np.linspace(0, np.pi, 49)], 96, 'x', smooth=60); s.p = s.p + np.array([0, 50.0, 0]); return s


ball = geo.Model('StudioBall').add('Paint', white(sphere()), 0, box_uv); ball.write_glb(os.path.join(OUT, 'studio_ball.glb'))
plate = geo.Model('StudioPlate').add('Paint', white(geo.rbox((100, 100, 3), 0.5, 1, (0, 50, 0))), 0, box_uv); plate.write_glb(os.path.join(OUT, 'studio_plate.glb'))
