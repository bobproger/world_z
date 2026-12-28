"""Материалы игры: собирает графы Visject и пишет их в Content/Materials. Запуск: game_materials.py <корень проекта>."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from flaxfile import *

ROOT = os.path.abspath(sys.argv[1]); OUT = os.path.join(ROOT, 'Content/Materials')


def save(name, m):
    os.makedirs(OUT, exist_ok=True)
    m.save(os.path.join(OUT, name + '.flax'), guid('Game/Materials/' + name))


m = Material()
save('Neutral', m.out(Color=m.param('Color', Color((0.5, 0.5, 0.5, 1.0))), Roughness=m.param('Roughness', 0.6), Metalness=m.param('Metalness', 0.0)))
