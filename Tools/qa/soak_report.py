"""Сводка длинного прогона: память, тела, повторные заезды, ошибки. Использование: soak_report.py <diag.csv> <run.log>"""
import csv, re, sys
import numpy as np


def slope(t, y): return np.polyfit(t, y, 1)[0] * 60 if len(t) > 2 else 0.0


def main():
    rows = list(csv.DictReader(open(sys.argv[1]))); log = open(sys.argv[2], errors='replace').read(); col = lambda k: np.array([float(r[k]) for r in rows]); t = col('time_s'); warm = t > t[-1] * 0.25
    print(f'Длительность {t[-1] / 60:.1f} мин, записей {len(rows)}, новых заездов после аварии {len(re.findall(r"LOOP [0-9]+", log))}, сдвигов начала координат {int(max(col("origin_shifts")))} в самом длинном заезде.\n')
    print('| Величина | Начало | Середина | Конец | Наибольшее | Рост после прогрева, в минуту |\n|---|---|---|---|---|---|')
    for k, name in (('process_mb', 'Память процесса, МБ'), ('gpu_mb', 'Память GPU, МБ'), ('managed_mb', 'Память C#, МБ'), ('traffic', 'Машин в потоке'), ('bodies', 'Тел PhysX'), ('particles', 'Частиц'), ('draw_calls', 'Вызовов отрисовки'), ('triangles', 'Треугольников')):
        y = col(k); n = len(y); a, b, c = np.median(y[:max(1, n // 20)]), np.median(y[n // 2 - n // 40:n // 2 + n // 40 + 1]), np.median(y[-max(1, n // 20):]); print(f'| {name} | {a:.1f} | {b:.1f} | {c:.1f} | {y.max():.1f} | {slope(t[warm], y[warm]):+.2f} |')
    print(f'\nПройдено в самом длинном заезде {col("distance_m").max() / 1000:.1f} км. Машина упиралась {len(re.findall("STUCK True", log))} раз, выезжала {len(re.findall("STUCK False", log))}.')
    bad = [l for l in log.splitlines() if re.search(r'\[Error\]|\[Fatal\]|[Ee]xception', l) and 'AL_INVALID_NAME' not in l]; print(f'Ошибок в журнале: {len(bad)}' + (': ' + '; '.join(sorted(set(b[25:150] for b in bad))[:5]) if bad else '') + '.')


if __name__ == '__main__': main()
