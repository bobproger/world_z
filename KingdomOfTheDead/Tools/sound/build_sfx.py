"""Собирает звуки игры из настоящих записей Freesound (CC0, набор FSD50K).

Запуск: python build_sfx.py <папка с исходниками id.wav> <папка Resources/KingdomAudio/Sfx>
Исходники: https://huggingface.co/datasets/Fhrozen/FSD50k, clips/dev или clips/eval, имя файла — номер записи на freesound.org.
Здесь только монтаж: вырезать, наложить, сменить высоту, выровнять громкость. Синтеза нет.
"""
import sys, os, subprocess, hashlib
import numpy as np
from scipy.io import wavfile
from scipy import signal
SRC, OUT = sys.argv[1], sys.argv[2]
SR = 44100
used, made, _cache = {}, {}, {}

def load(i):
    if i not in _cache:
        sr, x = wavfile.read(f'{SRC}/{i}.wav'); x = x.astype(np.float64) / 32768
        if x.ndim > 1: x = x.mean(1)
        _cache[i] = x if sr == SR else signal.resample_poly(x, SR, sr)
    return _cache[i]
def filt(x, kind, hz): return signal.sosfilt(signal.butter(2, hz, kind, fs=SR, output='sos'), x)
def cut(i, at=0., dur=1., pitch=1., gain=1., fade=.35, low=45, attack=.003):
    """Кусок записи. pitch < 1 — ниже и длиннее, как у более тяжёлого предмета. Громкость куска выравнивается, потом gain."""
    used.setdefault(i, None); x = load(i); a = max(0, int((at - .008) * SR))
    y = filt(x[a:a + int(dur * SR)].copy(), 'highpass', low)
    if pitch != 1: y = np.interp(np.arange(0, len(y) - 1, pitch), np.arange(len(y)), y if pitch < 1 else filt(y, 'lowpass', min(20000, 20000 / pitch)))
    n = max(1, int(attack * SR)); y[:n] *= np.linspace(0, 1, n)
    f = int(len(y) * fade); y[-f:] *= np.cos(np.linspace(0, np.pi / 2, f)) ** 2
    return y / max(loud(y), 1e-6) * gain
def loud(y, ms=50):
    n = int(SR * ms / 1000); m = max(1, len(y) // n); y = np.pad(y, (0, max(0, n * m - len(y))))
    return np.sqrt((y[:m * n].reshape(m, n) ** 2).mean(1).max())
def mix(*parts):
    """parts: (секунда, кусок)"""
    out = np.zeros(max(int(t * SR) + len(y) for t, y in parts))
    for t, y in parts: out[int(t * SR):int(t * SR) + len(y)] += y
    return out
def hits(i, n, dur, gap=.12, skip=0, alone=0., **k):
    """n самых ясных ударов из длинной записи, каждый до начала следующего."""
    x = filt(load(i), 'highpass', 90); w = int(SR * .005); m = len(x) // w
    d = 10 * np.log10((x[:m * w].reshape(m, w) ** 2).mean(1) + 1e-12); floor = np.percentile(d, 15); at = []; q = 0
    while q < m:
        if d[q] > max(d[max(0, q - 8):max(1, q - 1)].mean() + 7, floor + 10): at.append(q); q += int(gap * 200)
        else: q += 1
    ends = at[1:] + [m]; best = sorted(((d[a:a + 16].max(), a, e) for a, e in zip(at, ends) if (e - a) * .005 >= alone), reverse=True)
    pick = sorted(best[skip:skip + n], key=lambda b: b[1])
    return [cut(i, a * .005, min(dur, (e - a) * .005 - .012 if (e - a) * .005 < dur else dur), **k) for _, a, e in pick]
def save(name, takes, level=-14., loop=False):
    if not isinstance(takes, list): takes = [takes]
    for k, y in enumerate(takes, 1):
        y = y / (np.sqrt((y ** 2).mean()) if loop else loud(y)) * 10 ** (level / 20)
        y = np.where(np.abs(y) > .7, np.sign(y) * (.7 + .28 * np.tanh((np.abs(y) - .7) / .28)), y)
        file = f'{OUT}/{name}.ogg' if loop else f'{OUT}/{name}_{k:02}.ogg'
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 'f32le', '-ar', str(SR), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '4', '-map_metadata', '-1', file], input=y.astype(np.float32).tobytes(), check=True)
        made[os.path.basename(file)] = (len(y) / SR, loud(y), np.abs(y).max())
        meta = file + '.meta'
        if not os.path.exists(meta): open(meta, 'w').write('fileFormatVersion: 2\nguid: ' + hashlib.md5(('kotd-sfx-' + os.path.basename(file)).encode()).hexdigest() + '\n')
def around(y, fade=1.2):
    """Петля без шва: конец перетекает в начало."""
    n = int(fade * SR); t = np.linspace(0, np.pi / 2, n); z = y[:-n].copy(); z[:n] = z[:n] * np.sin(t) + y[-n:] * np.cos(t); return z
def bed(i, at, dur, low=80, gain=1.):
    used.setdefault(i, None); y = filt(load(i), 'highpass', low)[int(at * SR):int((at + dur) * SR)]; return y / np.sqrt((y ** 2).mean()) * gain
def calm(y, over=9.):
    """В петле редкий громкий щелчок не должен выпрыгивать: всё, что громче среднего на over дБ, прижимается."""
    n = int(SR * .02); e = np.sqrt(signal.oaconvolve(y ** 2, np.hanning(n * 2) / np.hanning(n * 2).sum(), 'same').clip(1e-12)); top = np.sqrt((y ** 2).mean()) * 10 ** (over / 20)
    return y * np.minimum(1, (top / e) ** .8)
def tile(y, dur, fade=1.):
    z = around(y, fade); return np.tile(z, int(np.ceil(dur * SR / len(z))))[:int(dur * SR)]

thud = lambda p=1., g=.6: cut(346695, .6, .8, p, g)
# --- дерево
save('Wood_Impact', [cut(386223, 0, .75), cut(386224, 0, .6), cut(386222, 3.01, .7), cut(419928, .83, .8), cut(419928, 2.84, .7), cut(177045, .06, .8), cut(265035, .82, .7)], -13)
save('Axe_Swing', [mix((0, cut(394877, .02, .5, .8)), (0, cut(59992, 0, .4, 1, .5))), mix((0, cut(395265, 0, .5, .7)), (0, cut(367182, .1, .5, 1.2, .4)))], -21)
save('Tree_Crack', [
    mix((0, cut(95264, 1.7, 1.9, .8, .5, .5)), (.35, cut(183453, .06, .5, .8, .8)), (.95, cut(354104, 2.3, 1.4, .8, .9)), (1.5, cut(109359, .79, .9, .7, 1.)), (2.0, cut(164472, .1, .5, .65, .9))),
    mix((0, cut(95264, 3.5, 1.9, .75, .5, .5)), (.3, cut(183450, .11, .6, .75, .8)), (.9, cut(183453, 1.0, .5, .7, .8)), (1.35, cut(351422, 1.7, .9, .7, 1.)), (1.95, cut(109359, 1.04, .8, .65, 1.)))], -13)
save('Tree_Land', [
    mix((0, thud(.55, 1.1)), (0, cut(349267, .5, 1.2, .55, .8)), (.02, cut(354099, .2, 2., .75, .8)), (.25, cut(378292, .4, 2., .8, .45)), (.7, cut(264470, 1.2, 1.4, .8, .25))),
    mix((0, thud(.5, 1.1)), (.03, cut(349272, .35, 1.1, .5, .8)), (0, cut(354099, .6, 1.6, .65, .9)), (.3, cut(378287, .9, 2.2, .75, .4)), (.6, cut(264470, 5., 1.6, .8, .25)))], -11)
# --- камень
knock = [cut(369981, t, .6, 1.15) for t in (.48, 4.59, 7.05, 9.53)]
chink = hits(389692, 4, .3, pitch=.62, gain=.75, low=250)
save('Stone_Impact', [mix((0, a), (0, b)) for a, b in zip(knock, chink)], -14)
save('Rock_Break', [mix((0, cut(369981, .48, .9, .75)), (.03, cut(204110, 1.59, .8, .8, .7)), (.3, cut(204110, 2.54, .9, .75, .5))), mix((0, cut(369981, 4.59, .9, .7)), (.05, cut(204110, 2.54, 1., .7, .7)), (.35, cut(369981, 9.53, .7, .9, .4)))], -12)
# --- бой
save('Sword_Swing', [cut(395264, 0, .6), cut(395265, 0, .5), cut(395266, 0, .5), cut(394877, .05, .5)], -20)
save('Sword_Hit', [mix((0, cut(i, 0, .9, p)), (0, thud(1.2, .35))) for i, p in ((326800, .92), (326838, .9), (326782, .95), (326795, .88), (326851, .92))], -15)
save('Shield_Block', [mix((0, cut(w, 0, .4, .75)), (0, cut(m, 0, .9, .85, .45)), (0, thud(1., .6))) for w, m in ((406278, 326848), (406277, 326838), (406276, 326850))], -13)
wet = hits(328816, 5, .5, gap=.4, gain=.55, low=120)
save('Flesh_Hit', [mix((0, a), (.02, b), (0, thud(1.35, .5))) for a, b in zip([cut(411743, .28, .2), cut(411743, .7, .24), cut(35213, .04, .28, .9), cut(269483, .14, .5, .9), cut(411743, 1.26, .4)], wet)], -13)
save('Body_Fall', [mix((0, cut(i, t, .9)), (.05, cut(264470, s, .5, .9, .22))) for i, t, s in ((346692, .48, 1.2), (346693, .8, 5.), (346694, .48, 8.), (346695, .63, 11.))], -14)
save('Arrow_Shot', [cut(394185, .08, .33), cut(394180, .02, .5)], -16)
# --- шаги
save('Footstep_Ground', hits(264470, 9, .42, alone=.25, fade=.5), -20)
save('Footstep_Water', hits(249911, 5, .6, alone=.25, fade=.5), -18)
save('Jump', [mix((0, cut(264470, 1.22, .35)), (.02, cut(389170, .1, .4, 1, .5)))], -20)
save('Land', [mix((0, cut(422751, .05, .45)), (0, thud(1.1, .7))), mix((0, cut(422751, .05, .45, .85)), (0, thud(.95, .7)))], -16)
# --- конь
save('Hoof_Ground', [mix((0, h), (0, thud(1.25, .7))) for h in hits(159498, 6, .3, pitch=.92, fade=.5)], -15)
save('Hoof_Walk', hits(159498, 6, .3, skip=6, fade=.5), -18)
save('Horse_Neigh', [cut(347036, 1.3, 2.1, fade=.3, low=150, attack=.03), cut(385947, 5.0, 2.4, fade=.3, low=200, attack=.03)], -13)
save('Horse_Snort', [cut(400702, 6.15, 1.2, low=120, attack=.01), cut(397236, .4, 1.3, low=120, attack=.02), cut(400702, 2.0, .9, low=120, attack=.01)], -18)
# --- шаги по разной земле: настоящий бег в сапогах
both = lambda a, b, n, m, d, **k: hits(a, n, d, gap=.22, alone=.2, fade=.5, **k) + hits(b, m, d, gap=.22, alone=.2, fade=.5, **k)
save('Footstep_Soil', both(278930, 278931, 5, 4, .34), -20)
save('Footstep_Wood', both(273399, 273403, 5, 4, .36), -19)
save('Footstep_Stone', both(273116, 273109, 5, 4, .34), -20)
save('Hoof_Hard', [mix((0, a), (0, b)) for a, b in zip(hits(345656, 6, .26, alone=.18, fade=.5), hits(273409, 6, .3, gap=.22, pitch=.8, gain=.5, fade=.5))], -16)
save('Armor', hits(431156, 5, .32, alone=.18, low=500, fade=.6) + [cut(51441, .36, .42, low=500, fade=.6), cut(51443, .76, .5, low=500, fade=.6), cut(51443, 1.0, .5, .9, low=500, fade=.6)], -24)
save('Horse_Breath', [cut(275388, t, d, low=110, attack=.02) for t, d in ((.2, .75), (1.0, .8), (1.65, .65), (2.3, .7))], -20)
save('Horse_Eat', [cut(365138, 1.05, 2.2, low=120, attack=.03, fade=.2), cut(365138, 6.3, 2.4, low=120, attack=.03, fade=.2), cut(382290, .75, 2., low=120, attack=.03, fade=.2)], -22)
# --- вещи
save('Equip', [cut(396429, .34, .55, low=120), cut(396429, 1.38, .4, low=120)], -21)
save('Sword_Draw', [cut(245204, .0, 1.1, low=250, attack=.02), cut(394338, .0, 1.1, low=250, attack=.02)], -21)
save('Eat', [cut(275015, .15, .7), mix((0, cut(400504, 1.02, .5)), (.5, cut(400504, 1.63, .5))), mix((0, cut(400504, 2.19, .7)), (.62, cut(400504, 2.97, .5)))], -18)
save('Drink', [cut(418853, .85, 1.5, low=90, attack=.02), cut(418853, 2.7, 1.5, low=90, attack=.02)], -18)
save('Page', [cut(211246, .6, .9, low=200), cut(211246, 1.1, .85, low=200)], -21)
save('Splash', [cut(398038, .01, .62, low=70), cut(420223, .25, 1.7, low=70)], -16)
save('Bucket', [cut(417752, .15, 1.8, low=90), cut(417992, .03, 1.8, low=90)], -17)
clank = [cut(386117, 0, .75), cut(386114, 0, .7, 1, .8), cut(386111, 0, .9, 1, .8)]
save('Craft', [mix((0, clank[0]), (.42, clank[1]), (.84, clank[0])), mix((0, clank[2]), (.45, clank[0]))], -17)
# --- голоса леса
# --- звери и костёр: кабан — свиньи с фермы, взятые ниже и тяжелее; у оленя голоса нет, его слышно по копытам
save('Boar_Grunt', [cut(233169, .0, .95, .86, low=80), cut(233170, .02, .9, .84, low=80), cut(233171, .2, .9, .86, low=80), cut(233172, .06, .85, .84, low=80), cut(233173, .55, 1.5, .92, low=60, attack=.02)], -22)
save('Boar_Charge', [cut(352698, 1.56, 1.2, .8, low=80, attack=.01), cut(352698, 2.4, 1.1, .8, low=80, attack=.01), cut(233181, .2, 1.2, .82, low=70, attack=.01)], -15)
save('Boar_Hurt', [cut(233153, .12, .95, .84, low=90, attack=.01), cut(233176, 1.05, .7, .84, low=90, attack=.01)], -15)
save('Boar_Death', [cut(233152, 1.3, 1.5, .8, low=90, attack=.01, fade=.5), cut(233149, .1, 1.6, .8, low=90, attack=.03, fade=.5)], -14)
save('Hen_Cluck', [cut(233092, .2, .9, low=200), cut(233093, .28, 1.2, low=200), cut(233097, 1.1, .75, low=200), cut(353252, 2.5, 1.2, low=200, attack=.02)], -23)
save('Hen_Alarm', [cut(316920, .0, 1.15, low=250, attack=.01), cut(349177, 5.22, 1.5, low=200, attack=.02), cut(353252, 3.0, 1.6, 1.08, low=200, attack=.02)], -17)
save('Hare_Thump', [cut(386007, .62, .4), cut(386007, 3.85, .4)], -22)
save('Fire_Light', [mix((0, cut(434537, .33, 1.2, .9, .5, .6, 200)), (.35, cut(186374, .9, 3., 1, 1., .5, 60, .25)))], -17)
save('Meat_Sizzle', [cut(341938, .05, 2.4, .95, low=300, attack=.05, fade=.6), cut(341938, 2.6, 2.6, .95, low=300, attack=.2, fade=.6), cut(341937, 3.3, 2.8, .95, low=300, attack=.2, fade=.6)], -24)
save('Wild_Woodpecker', [cut(389304, .8, 1.7, low=300, attack=.02, fade=.2), cut(434196, 3.35, 2.4, low=300, attack=.02, fade=.2)], -20)
save('Wild_Crow', [cut(389609, .3, 1.6, low=300, attack=.03), cut(389609, 1.85, 2., low=300, attack=.03), cut(346318, .35, 2.2, low=400, attack=.03)], -20)
save('Wild_Owl', [cut(398734, 1.05, 2.8, low=180, attack=.05)], -20)
save('Wild_Wolf', [cut(378334, .2, 6.5, .95, low=200, attack=.4, fade=.4)], -19)
save('Wild_Frog', [cut(262001, .4, 1.7, low=250, attack=.05), cut(262001, 3.2, 1.9, low=250, attack=.05), cut(251938, .03, .4, low=200)], -22)

# --- мертвецы
save('Zombie_Grunt', [cut(196718, .15, 2.6, .9, attack=.04), cut(196720, .2, 1.4, .88, attack=.03), cut(196721, .25, 3., .92, attack=.04), cut(196723, 0, 2.3, .88, attack=.04), cut(426229, 3.0, 1.8, .85, low=90, attack=.04), cut(426229, 5.7, 1.8, .85, low=90, attack=.04)], -17)
save('Zombie_Attack', [cut(193759, .12, 1.5, .85, low=90, attack=.01), cut(276577, 3.85, 1.5, 1., low=90, attack=.02), cut(427972, 6.8, 1.1, .72, attack=.01), cut(427972, 5.6, 1.1, .7, attack=.01)], -14)
save('Zombie_Death', [cut(276577, 1.35, 2.3, .95, fade=.5, low=90, attack=.02), cut(196723, 1.28, 2.6, .8, fade=.5, attack=.02), cut(396799, .0, 1.9, .72, fade=.5, low=110, attack=.02)], -14)
# --- люди
save('Hero_Hurt', [cut(256603, .28, .8), cut(256603, 3.64, .8), cut(256603, 6.98, .8), cut(399626, .55, .9), cut(128227, 1.19, .7)], -15)
save('Hero_Death', [cut(345450, .06, 1.7, .93, attack=.01)], -14)
save('Villager_Hurt', [cut(128227, 2.18, .9), cut(221543, .24, .65), cut(218894, 2.32, .8)], -16)
# --- вещи и стройка
save('Door_Open', [cut(216881, .35, 2.2, fade=.4, low=90), cut(367052, .05, 2.3, .9, fade=.4, low=120)], -18)
save('Door_Close', [cut(216872, .06, .45), cut(352439, 2.88, .9)], -14)
save('Chest_Open', [mix((0, cut(390124, .05, 1.1, .85, .5, .3, 150)), (.75, cut(271375, .15, 1., 1., .8))), mix((0, cut(273466, 1.3, 1.2, .9, .5, .3, 120)), (.8, cut(271375, 1.2, 1.1, 1., .8)))], -17)
save('Pickup', [cut(127555, 2.74, .4), cut(127555, 3.52, .45), cut(416286, .36, .5, low=200)], -20)
save('Heal', [mix((0, cut(172622, .08, .36, 1, .7)), (.45, cut(127555, 1.3, .8, 1, .5)), (.9, cut(389170, .1, .45, 1, .6))), mix((0, cut(172629, .1, .4, 1, .7)), (.5, cut(127555, 3.2, .8, 1, .5)))], -18)
nail = hits(420105, 8, .4, alone=.3)
save('Hammer', nail[:5], -16)
save('Dig', [cut(386145, .05, .75, .95, low=120), mix((0, cut(398778, 1.13, .3, .8)), (.05, cut(386145, .38, .4, .9, .6, low=120))), mix((0, cut(398778, 5.0, .4, .8)), (0, thud(1.4, .4)))], -18)
save('Build_Impact', [mix((0, cut(349266, .37, .6, .85)), (.3, nail[5]), (.62, nail[6]), (.95, nail[7])), mix((0, cut(349268, .3, .7, .85)), (.34, nail[1]), (.66, nail[2]))], -14)
save('Building_Collapse', [mix((0, cut(104003, .2, 2.2, .75)), (.1, cut(349267, .5, 1.3, .7, .8)), (.4, cut(349266, .37, .7, .6, .8)), (.55, cut(204110, 1.59, .9, .75, .5)), (.8, cut(349272, .35, 1.1, .65, .6)), (0, thud(.5, 1.))),
    mix((0, cut(349268, .3, 1., .6)), (.12, cut(354099, .2, 2., .7, .7)), (.3, cut(104003, .2, 2., .85, .8)), (.7, cut(349267, .5, 1.3, .65, .7)), (0, thud(.55, 1.)))], -11)
# --- дракон и великаны: львы, хлопки тяжёлой ткани, пламя кузнечного горна и разгоревшегося костра
save('Dragon_Roar', [
    mix((0, cut(69571, 1.7, 1.15, .62, 1., .4, 40)), (.12, cut(429124, .1, 1.3, .55, .8, .5, 60)), (.9, cut(69571, 4.75, 1.2, .6, .7, .5, 40))),
    mix((0, cut(69571, 7.45, 1.2, .6, 1., .4, 40)), (.1, cut(53760, .2, 1.6, .7, .6, .5, 60)), (1., cut(429124, .1, 1.3, .5, .6, .6, 50))),
    mix((0, cut(429124, .05, 1.4, .52, 1., .5, 50)), (.25, cut(69571, 9.95, 1.2, .6, .9, .5, 40)))], -11)
save('Dragon_Hurt', [mix((0, cut(429124, .2, 1., .78)), (0, cut(69571, 7.6, .7, .8, .6, .5, 40))), mix((0, cut(53760, 1.4, .9, .85, .9)), (.05, cut(69571, 4.8, .7, .78, .7, .5, 40)))], -14)
save('Dragon_Fire', [mix((0, cut(186374, 1.2, 1., .8, 1., .7, 40)), (.1, cut(33943, 3.2, 2.3, .85, .95, .45, 60, .12)), (.15, cut(395883, 4., 2., .8, .5, .5, 60, .2))),
    mix((0, cut(186374, 1.2, 1., .72, .9, .7, 40)), (.08, cut(33943, 6., 2.3, .8, 1., .45, 60, .12)), (.15, cut(395883, 9., 2., .9, .5, .5, 60, .2)))], -12)
wing = hits(280205, 5, .42, gap=.3, pitch=.62, low=35, fade=.6)
save('Dragon_Wing', [mix((0, y), (.03, cut(381954, 4.55 + k * .5, .4, .6, .5, .6, 35))) for k, y in enumerate(wing)], -15)
save('Slam', [mix((0, thud(1.2, 1.)), (0, cut(349266, .37, .7, .55, .7, .6)), (.08, cut(104003, .3, 1.1, .7, .4, .6))), mix((0, thud(.55, 1.)), (0, cut(349268, .3, .7, .55, .7, .6)), (.1, cut(104003, .9, 1.1, .75, .4, .6)))], -12)
# --- большие события: гроза и волки, петух, колокола
save('Night_Horn', mix((0, cut(399327, 2.5, 7., .9, 1., .5, attack=.05)), (1.6, cut(378334, .3, 6., .95, .55, .4, 150, .4))), -14)
save('Dawn_Bell', mix((0, cut(391313, 0, 2.4, 1, .8, low=200)), (3., cut(233160, .25, 2.2, 1, .35, low=200))), -18)
save('Victory', cut(405029, .2, 9., fade=.4, low=120, attack=.05), -15)
save('Defeat', mix((0, cut(76405, 0, 4.3, .75, 1., .6)), (2.6, cut(76405, 0, 4.3, .75, .8, .7)), (0, cut(399326, 5., 7., .9, .45, .5, attack=.2))), -15)
# --- петли природы
save('Birds_Loop', calm(around(bed(427085, 0, 23.9, 300)), 7), -24, True)
night = tile(bed(424871, .2, 11., 250, .8), 32) + tile(bed(79253, .2, 7.8, 120, .5), 32)
save('DarkForest_Loop', calm(night), -24, True)
save('Stream_Loop', calm(tile(bed(403048, 0, 9.4, 90), 25)), -22, True)
save('Fire_Loop', calm(around(bed(370938, .1, 24., 90))), -22, True)

for n, (d, l, p) in made.items(): print(f'{n:28} {d:5.2f} с  громкость {20 * np.log10(l):5.1f}  пик {p:.2f}')
open(os.path.dirname(os.path.abspath(__file__)) + '/used_ids.txt', 'w').write('\n'.join(str(i) for i in sorted(used)) + '\n')
print(len(made), 'файлов из', len(used), 'записей')
