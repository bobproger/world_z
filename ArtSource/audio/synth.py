"""Звук игры, целиком рассчитанный в numpy: записей и библиотек нет. synth.py -> ArtSource/audio/*.wav и записи в manifest.json

Петли строятся периодическими: фильтры применяются в частотной области на всей длине петли, поэтому хвост переходит
в начало без шва. Двигатель - рядная шестёрка: импульсы выпуска по углам коленвала, резонансы тракта, шум впуска и клапанов.
Уровни: петли приводятся к одинаковой громкости с частотной коррекцией А, пики ограничены -3 дБ.
"""
import json, os, sys, wave
import numpy as np

FS = 44100; HERE = os.path.dirname(os.path.abspath(__file__)); OUT = {}
LAYERS = (900, 1700, 2700, 3900, 5200, 6600)      # совпадает с AudioRig.LayerRpm


def freqs(n): return np.fft.rfftfreq(n, 1 / FS)


def filt(x, H): return np.fft.irfft(np.fft.rfft(x) * H, len(x))


def lp(f, fc, order=2): return 1 / (1 + (1j * f / fc)) ** order


def hp(f, fc, order=2): return ((1j * f / fc) / (1 + 1j * f / fc)) ** order


def peak(f, fc, q, g=1.0): return g / (1 + 1j * q * (f / fc - fc / np.maximum(f, 1e-6)))


def band(f, lo, hi, order=2): return hp(f, lo, order) * lp(f, hi, order)


def noise(n, H, r): return filt(r.standard_normal(n), H)


def slow(n, hz, depth, r):
    """Медленная периодическая модуляция 1 +- depth."""
    f = freqs(n); a = noise(n, (f <= hz) * (f > 0), r); return 1 + depth * a / max(1e-9, np.abs(a).max())


def a_weight(f):
    f2 = f * f; return 1.2589 * 12194 ** 2 * f2 * f2 / np.maximum((f2 + 20.6 ** 2) * np.sqrt((f2 + 107.7 ** 2) * (f2 + 737.9 ** 2)) * (f2 + 12194 ** 2), 1e-9)


def loud(x): return 20 * np.log10(np.sqrt(np.mean(filt(x, a_weight(freqs(len(x)))) ** 2)) + 1e-12)


def level(x, target, top=-3.0):
    """К заданной громкости дБ(А) от полной шкалы; редкие пики мягко сжимаются, а не срезаются."""
    x = x - x.mean(); x = x * 10 ** ((target - loud(x)) / 20); lim = 10 ** (top / 20); k = 0.6 * lim; a = np.abs(x)
    return np.where(a > k, np.sign(x) * (k + (lim - k) * np.tanh((a - k) / (lim - k))), x)


# ---------------------------------------------------------------- двигатель
def tract(f, load):
    """Выпуск: труба с отражением от открытого конца, глушитель и несколько резонансов корпуса."""
    d = 2 * 1.45 / 430; loop = 0.46 * np.exp(-2j * np.pi * f * d) * lp(f, 1500, 1); H = 1 / (1 + loop)
    for fc, q, g in ((78, 2.2, 0.9), (165, 2.8, 1.0), (290, 3.2, 0.9), (470, 3.6, 0.95), (760, 4.0, 0.7), (1180, 4.5, 0.5), (1900, 5.0, 0.32), (3000, 5.0, 0.18)): H = H + peak(f, fc, q, g * (1.0 if fc < 600 else 0.35 + 0.85 * load)) * H
    return H * lp(f, 2100 + 2600 * load, 2) * hp(f, 48, 2)


def engine(rpm, load, seed, cylinders=6, bright=1.0, seconds=2.6):
    r = np.random.default_rng(seed); cycle = 120 / rpm; n = max(4, round(seconds / cycle)); L = int(round(n * cycle * FS)); f = freqs(L); step = L / (n * cylinders)
    # разброс между цилиндрами постоянен и даёт дробные гармоники, разброс от такта к такту - живость
    gain = 1 + 0.16 * np.random.default_rng(3).standard_normal(cylinders); shift = 0.012 * np.random.default_rng(4).standard_normal(cylinders); rough = (0.05 + 0.10 * (1 - load) + 0.07 * (rpm < 1200))
    x = np.zeros(L); env = np.zeros(L); w = np.zeros(L)
    for i in range(n * cylinders):
        c = i % cylinders; t = (i + shift[c] + 0.006 * r.standard_normal()) * step; a = gain[c] * (1 + rough * r.standard_normal()); k = int(np.floor(t)); u = t - k; x[k % L] += a * (1 - u); x[(k + 1) % L] += a * u; env[k % L] += 1
        for v in (0.31, 0.77): w[int(t + v * step) % L] += r.uniform(0.6, 1)      # посадка клапанов
    tau = 1.0 / (2 * np.pi * (430 + 0.09 * rpm)); pulse = 1 / (1 + 2j * np.pi * f * tau) ** 2; body = filt(x, pulse * tract(f, load)); body /= np.sqrt(np.mean(body ** 2))
    drive = 0.55 + 1.15 * load; body = np.tanh(body * drive + 0.10 * load) - np.tanh(0.10 * load)
    gate = np.maximum(filt(env, 1 / (1 + 2j * np.pi * f * 0.0022)), 0); gate /= gate.mean()
    burn = noise(L, band(f, 350, 3600), r) * gate; burn /= np.sqrt(np.mean(burn ** 2)); intake = noise(L, peak(f, 340, 2.0) + peak(f, 620, 3.0, 0.7), r) * (0.4 + 0.6 * np.roll(gate, int(step * 0.45))); intake /= np.sqrt(np.mean(intake ** 2))
    valve = filt(w * (1 + 0.3 * r.standard_normal(L)), band(f, 2600, 7800) * (1 + peak(f, 4300, 6, 2))); valve /= np.sqrt(np.mean(valve ** 2)) + 1e-12
    whine = np.zeros(L); tt = np.arange(L) / L
    for order, g in ((19, 1.0), (23, 0.6), (38, 0.35)): whine += g * np.sin(2 * np.pi * round(order * n * 0.5) * tt * 2)     # цепь и насос
    hot = np.clip((rpm - 1200) / 5400, 0, 1); y = body / np.sqrt(np.mean(body ** 2)) + burn * (0.05 + 0.15 * load * (0.4 + hot)) * bright + intake * load * (0.10 + 0.26 * hot) * bright + valve * (0.05 + 0.03 * hot) + whine * 0.012 * (0.3 + hot)
    if load < 0.5 and rpm > 2400:   # отсечка топлива на сбросе: редкие хлопки в выпуске
        pops = np.zeros(L); at = r.integers(0, L, int(2 + rpm / 1500)); pops[at] = r.uniform(0.5, 1.0, len(at)); p = filt(pops, tract(f, 1.0) / (1 + 2j * np.pi * f * 0.0012)); y = y + p / np.abs(p).max() * 1.5
    return y


# ---------------------------------------------------------------- шины, ветер, поток
def roll(seconds=4.3):
    r = np.random.default_rng(11); n = int(FS * seconds); f = freqs(n); a = noise(n, peak(f, 820, 1.1) * lp(f, 3800, 1) + 0.55 * peak(f, 230, 1.6) + 0.30 * band(f, 60, 160), r); g = noise(n, band(f, 1500, 5200), r)
    grit = np.maximum(0, noise(n, band(f, 14, 60), r)); return a / a.std() * slow(n, 2.2, 0.22, r) + 0.30 * g / g.std() * (0.5 + grit / grit.std())


def rumble(seconds=3.7):
    r = np.random.default_rng(12); n = int(FS * seconds); f = freqs(n); a = noise(n, band(f, 38, 130) + 0.5 * peak(f, 92, 4), r); return a / a.std() * slow(n, 3.0, 0.30, r)


def wind(seconds=5.9):
    r = np.random.default_rng(13); n = int(FS * seconds); f = freqs(n); a = noise(n, lp(f, 420, 1) * hp(f, 70, 2) + 0.25 * peak(f, 1250, 1.3), r); b = noise(n, band(f, 2400, 7000, 1), r); return a / a.std() * slow(n, 0.9, 0.35, r) + 0.12 * b / b.std() * slow(n, 1.6, 0.5, r)


def squeal(seconds=2.9):
    """Визг шины: тон срыва и зацепа с дрожанием высоты плюс шорох."""
    r = np.random.default_rng(14); n = int(FS * seconds); f = freqs(n); t = np.arange(n) / FS; y = np.zeros(n)
    for f0, g, q in ((745, 1.0, 4), (1120, 0.75, 3), (1530, 0.35, 3)):
        jitter = noise(n, (f > 0) * (f < 26), r); jitter /= jitter.std(); base = 2 * np.pi * round(f0 * seconds) / seconds; ph = base * t + np.cumsum(jitter - jitter.mean()) * base * 0.018 / FS; am = 0.55 + 0.45 * slow(n, 9, 0.9, r)
        for k in range(1, q + 1): y += g * am * np.sin(k * ph + k) / k ** 1.4
    h = noise(n, peak(f, 900, 1.2) + 0.4 * band(f, 1800, 5200), r); return y / y.std() + 0.75 * h / h.std()


def traffic(seed, rpm, cyl, seconds=3.4):
    e = engine(rpm, 0.35, seed, cyl, 0.4, seconds); n = len(e); r = np.random.default_rng(seed + 50); f = freqs(n); t = noise(n, peak(f, 760, 0.9) * lp(f, 3200, 1) + 0.4 * peak(f, 260, 1.2), r); return 0.55 * filt(e, lp(f, 1700, 1)) / e.std() + 1.0 * t / t.std() * slow(n, 2.5, 0.15, r)


def city(seconds=9.7):
    r = np.random.default_rng(16); n = int(FS * seconds); f = freqs(n); y = np.zeros(n)
    for lo, hi, g in ((50, 220, 1.0), (220, 700, 0.55), (700, 1900, 0.16)): a = noise(n, band(f, lo, hi), r); y += g * a / a.std() * slow(n, 0.7, 0.4, r)
    return y


def scrape(kind, seconds=2.7):
    r = np.random.default_rng(17 + kind); n = int(FS * seconds); f = freqs(n); hits = (r.random(n) < 0.006) * r.exponential(1.0, n)
    if kind == 0:   # сталь о сталь: зёрна возбуждают плотный ряд мод
        H = sum(peak(f, fc, 38, r.uniform(0.4, 1)) for fc in r.uniform(700, 6800, 34)); a = filt(hits * r.standard_normal(n), H); b = noise(n, band(f, 900, 7000), r)
    else:           # бетон: сухой хруст без звона
        a = filt(hits * r.standard_normal(n), band(f, 260, 3800) * (1 + peak(f, 640, 1.5, 1.5))); b = noise(n, band(f, 180, 2600), r)
    return a / a.std() * slow(n, 7, 0.4, r) + 0.45 * b / b.std() * slow(n, 11, 0.5, r)


# ---------------------------------------------------------------- разовые звуки
def shot(seconds): return np.zeros(int(FS * seconds)), np.arange(int(FS * seconds)) / FS


def ring(t, fc, tau, r, at=0.0): u = np.maximum(t - at, 0); return (t >= at) * np.sin(2 * np.pi * fc * u + r.uniform(0, 0.6)) * np.exp(-u / tau)


def burst(t, lo, hi, tau, r, at=0.0): n = len(t); a = noise(n, band(freqs(n), lo, hi), r); u = np.maximum(t - at, 0); return a / a.std() * (t >= at) * np.exp(-u / tau) * np.minimum(1, u / 0.0008)


def finish(y, target, top=-2.0, fade=0.03):
    k = int(FS * fade); y = y.copy(); y[-k:] *= np.linspace(1, 0, k) ** 2; return level(y, target, top)


def hit(seed, power, concrete=False):
    r = np.random.default_rng(seed); y, t = shot(0.55 + 1.35 * power); low = 118 - 48 * power
    drop = np.cumsum(low * (1 + 0.9 * np.exp(-t / 0.018))) / FS; y += 1.7 * np.sin(2 * np.pi * drop) * np.exp(-t / (0.055 + 0.09 * power))
    for _ in range(5 + int(7 * power)): y += r.uniform(0.10, 0.34) * ring(t, r.uniform(260, 2400) * (0.7 if concrete else 1), r.uniform(0.012, 0.05 if concrete else 0.10), r)
    y += 0.55 * burst(t, 220, 3200, 0.022 + 0.05 * power, r)
    if concrete: y += 0.5 * burst(t, 300, 4200, 0.10 + 0.10 * power, r, 0.01)
    for _ in range(int(16 * power)):   # лист мнётся сериями щелчков
        at = r.uniform(0.01, 0.34) ** 1.2; y += r.uniform(0.08, 0.38) * (ring(t, r.uniform(420, 1900), r.uniform(0.01, 0.05), r, at) + 0.5 * burst(t, 700, 5200, 0.008, r, at))
    if power > 0.8:
        for _ in range(46): at = 0.05 + r.exponential(0.28); y += r.uniform(0.02, 0.10) * ring(t, r.uniform(3200, 9200), r.uniform(0.006, 0.05), r, at)     # осколки
    return y


def shift():
    r = np.random.default_rng(31); y, t = shot(0.24); return 0.9 * ring(t, 128, 0.022, r) + 0.5 * burst(t, 500, 2600, 0.010, r) + 0.4 * ring(t, 410, 0.016, r, 0.045) + 0.35 * burst(t, 700, 3000, 0.008, r, 0.045)


def lift():
    """Перепуск наддува при сбросе газа."""
    r = np.random.default_rng(32); y, t = shot(0.42); n = len(t); a = noise(n, peak(freqs(n), 1500, 1.4) + 0.6 * band(freqs(n), 2500, 7000), r); flutter = 0.62 + 0.38 * np.sin(2 * np.pi * 27 * t); return a / a.std() * np.minimum(1, t / 0.012) * np.exp(-t / 0.11) * flutter


def whoosh():
    r = np.random.default_rng(33); y, t = shot(0.62); n = len(t); f = freqs(n); e = np.exp(-((t - 0.24) / 0.10) ** 2); a = noise(n, peak(f, 900, 0.9), r); b = noise(n, peak(f, 380, 1.0), r); return a / a.std() * e + 0.9 * b / b.std() * np.exp(-((t - 0.31) / 0.12) ** 2)


def note(t, f0, tau, at=0.0, harm=((1, 1.0), (2, 0.32), (3, 0.12), (4.2, 0.05))):
    u = np.maximum(t - at, 0); return (t >= at) * sum(g * np.sin(2 * np.pi * f0 * k * u) * np.exp(-u / (tau / k ** 0.6)) for k, g in harm) * np.minimum(1, u / 0.002)


def tune(seconds, notes): y, t = shot(seconds); return sum(g * note(t, 440 * 2 ** (m / 12), tau, at) for at, m, tau, g in notes)


def make():
    for i, rpm in enumerate(LAYERS):
        OUT[f'engine_on{i}'] = ('loop', level(engine(rpm, 1.0, 100 + i), -17.0 + 0.5 * i)); OUT[f'engine_off{i}'] = ('loop', level(engine(rpm, 0.12, 200 + i), -21.0 + 0.4 * i))
    for name, x, db in (('tyre_roll', roll(), -20), ('tyre_rumble', rumble(), -30), ('tyre_squeal', squeal(), -17), ('wind', wind(), -20), ('city', city(), -26), ('traffic_a', traffic(61, 2250, 4), -19), ('traffic_b', traffic(62, 1700, 6), -19), ('scrape_steel', scrape(0), -17), ('scrape_concrete', scrape(1), -17)): OUT[name] = ('loop', level(x, db))
    for name, x, db in (('hit_light0', hit(21, 0.25), -17), ('hit_light1', hit(22, 0.35), -17), ('hit_medium0', hit(23, 0.6), -14), ('hit_medium1', hit(24, 0.68), -14), ('hit_heavy0', hit(25, 1.0), -12), ('hit_heavy1', hit(26, 0.95), -12), ('hit_concrete0', hit(27, 0.45, True), -15), ('hit_concrete1', hit(28, 0.55, True), -15), ('shift', shift(), -21), ('lift', lift(), -22), ('whoosh', whoosh(), -19),
                         ('ui_tap', tune(0.10, [(0, 14, 0.016, 1), (0, 26, 0.008, 0.4)]), -23), ('score', tune(0.55, [(0, 3, 0.13, 1), (0.055, 10, 0.18, 0.9)]), -21), ('score_close', tune(0.75, [(0, 3, 0.12, 1), (0.05, 10, 0.14, 0.9), (0.10, 15, 0.24, 0.9)]), -20), ('chain_lost', tune(0.55, [(0, -2, 0.14, 1), (0.09, -9, 0.2, 1)]), -23),
                         ('count', tune(0.28, [(0, 0, 0.09, 1)]), -20), ('go', tune(0.70, [(0, 12, 0.24, 1), (0, 7, 0.20, 0.5)]), -18), ('result', tune(1.3, [(0, -5, 0.35, 0.8), (0.12, 2, 0.4, 0.8), (0.24, 7, 0.5, 0.8)]), -21), ('record', tune(1.9, [(0, 3, 0.3, 0.8), (0.11, 7, 0.3, 0.8), (0.22, 10, 0.3, 0.8), (0.33, 15, 0.8, 1), (0.33, 10, 0.8, 0.5)]), -19)): OUT[name] = ('sound', finish(x, db))


def write():
    man = os.path.join(HERE, '..', 'manifest.json'); data = [e for e in json.load(open(man)) if not e['Asset'].startswith('Game/Audio/')]
    for name, (kind, x) in OUT.items():
        with wave.open(os.path.join(HERE, name + '.wav'), 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(FS); w.writeframes(np.int16(np.round(np.clip(x, -1, 1) * 32767)).tobytes())
        data.append(dict(Source=f'audio/{name}.wav', Asset=f'Game/Audio/{name}', Kind=kind))
    open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')


def report():
    """Пики, громкость и шов петли: скачок на стыке в сравнении с обычным скачком между соседними отсчётами."""
    for name, (kind, x) in OUT.items():
        f = freqs(len(x)); X = np.abs(np.fft.rfft(x)) ** 2; d = np.abs(np.diff(x)); seam = abs(x[0] - x[-1]) / (np.percentile(d, 99) + 1e-9); print(f'{name:16s} {kind:5s} {len(x) / FS:5.2f} с  пик {20 * np.log10(np.abs(x).max()):6.1f} дБ  громкость {loud(x):6.1f} дБА  центр {(X * f).sum() / X.sum():6.0f} Гц' + (f'  шов {seam:4.2f}' if kind == 'loop' else ''))


if __name__ == '__main__': make(); write(); report(); print('всего', round(sum(os.path.getsize(os.path.join(HERE, n + '.wav')) for n in OUT) / 1048576, 2), 'МБ')
