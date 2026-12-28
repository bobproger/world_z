"""Сверка камеры при 30 и 60 кадрах в секунду: одинаков ли путь, нет ли дрожания, стоит ли камера на паузе, не входит ли она в кузов.

Использование: camera_report.py <30.csv> <60.csv>
Записи делает ключ игры -track=файл.csv вместе с -step -fps=30 или 60. Сценарий: Tools/qa/camera.sh
"""
import csv, sys
import numpy as np

COLUMNS = ('cam_right_cm', 'cam_up_cm', 'cam_forward_cm', 'cam_yaw_deg', 'cam_pitch_deg', 'fov_deg')
# Габарит видимого кузова с запасом на бампера, см: полуширина, верх, перёд, зад
BODY = dict(half=92, top=142, front=227, rear=-225)


def load(path):
    rows = list(csv.DictReader(open(path))); phase = np.array([r['phase'] for r in rows])
    return phase, {k: np.array([float(r[k]) for r in rows]) for k in rows[0] if k != 'phase'}


def unwrap(a): return np.degrees(np.unwrap(np.radians(a)))


def main():
    p30, a = load(sys.argv[1]); p60, b = load(sys.argv[2])
    for d in (a, b): d['cam_yaw_deg'], d['cam_pitch_deg'] = unwrap(d['cam_yaw_deg']), unwrap(d['cam_pitch_deg'])
    # Загрузка занимает разное число кадров, поэтому время считается от начала заезда и без паузы
    run30, run60 = p30 == 'Running', p60 == 'Running'
    for d, r in ((a, run30), (b, run60)): d['clock'] = np.cumsum(r * np.median(np.diff(d['time_s'])))
    at = lambda d, r, k, t: np.interp(t, d['clock'][r], d[k][r]); t = np.arange(0.2, min(a['clock'][-1], b['clock'][-1]) - 0.1, 1 / 30)
    print(f"Кадров в заезде: {run30.sum()} при 30 к/с, {run60.sum()} при 60 к/с, сравнивается {len(t) / 30:.1f} с")
    print("Разница пути машины в одинаковое время: вдоль %.2f см, поперёк %.3f см (наибольшая)" % tuple(np.abs(at(a, run30, k, t) - at(b, run60, k, t)).max() for k in ('car_s_cm', 'car_x_cm')))
    cuts = lambda d, r: np.abs(np.diff(d['cam_forward_cm'], prepend=d['cam_forward_cm'][0])) > 60  # смена вида
    print('\n| Величина | Средняя разница 30/60 | Наибольшая | Дрожание 30 | Дрожание 60 |\n|---|---|---|---|---|')
    near = np.zeros(len(t), bool)
    for d in (a, b):
        for c in d['clock'][cuts(d, None)]: near |= np.abs(t - c) < 0.6
    near |= np.abs(at(a, run30, 'cam_forward_cm', t) - at(b, run60, 'cam_forward_cm', t)) > 60  # в это время выбраны разные виды
    for k in COLUMNS:
        dev = np.abs(at(a, run30, k, t) - at(b, run60, k, t))[~near]; jitter = []
        for d, r in ((a, run30), (b, run60)):
            x = d[k][r]; keep = ~cuts(d, r)[r]; s = np.diff(x, 2); ok = keep[2:] & keep[1:-1] & keep[:-2]; s = s[ok]; flips = (s[1:] * s[:-1] < 0) & (np.minimum(np.abs(s[1:]), np.abs(s[:-1])) > 0.02); jitter.append(flips.mean() * 100)
        print(f'| {k} | {dev.mean():.3f} | {dev.max():.3f} | {jitter[0]:.1f} % | {jitter[1]:.1f} % |')
    print('Дрожание - доля кадров, где ускорение камеры меняет знак сильнее 0,02 см или градуса за кадр.\n')
    for name, phase, d in (('30', p30, a), ('60', p60, b)):
        paused = np.flatnonzero(phase == 'Paused')
        if len(paused) > 2:
            q = paused[1:]; drift = max(np.ptp(d[k][q]) for k in COLUMNS + ('car_s_cm', 'car_x_cm')); print(f'Пауза, {name} к/с: {len(q)} кадров, наибольшее смещение камеры и машины {drift:.4f}')
        r = np.isin(phase, ['Running', 'Paused', 'Countdown']); x, y, z = d['cam_right_cm'][r], d['cam_up_cm'][r], d['cam_forward_cm'][r]
        chase = z < BODY['rear'] + 40; inside = chase & (np.abs(x) < BODY['half']) & (y < BODY['top']) & (z > BODY['rear'])
        gap = np.where(chase, BODY['rear'] - z, np.nan); print(f'Камера сзади, {name} к/с: расстояние до бампера {np.nanmin(gap):.0f}-{np.nanmax(gap):.0f} см, кадров внутри кузова {inside.sum()}')


if __name__ == '__main__': main()
