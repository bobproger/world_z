// Физика и прогулка: гравитация, скорость, ступени, преграды, обход всего квартала. Кадры почти не рисуются — считается настоящая физика игры.
import { check, finish, launch, open, ready } from './lib.mjs';
const br = await launch(), pg = await open(br);
await ready(pg);
await pg.evaluate(() => {
  const a = window.__app; a.host.gl.setAnimationLoop(null);
  const V = a.camera.position.constructor;
  window.T = {
    put: (x, y, z, yaw) => { a.player.teleport(new V(x, y, z)); a.input.setView(yaw ?? 0, 0); },
    /** Направить взгляд на точку и идти. */
    face: (x, z) => a.input.setView(Math.atan2(a.player.eye.x - x, a.player.eye.z - z), 0),
    run: (s, f) => { const n = Math.round(s * 60); for (let i = 0; i < n; i++) { a.simulate(1 / 60); if (f) f(i); } },
    ground: (x, z, top = 3) => { const R = a.physics.rapier; const h = a.physics.world.castRay(new R.Ray({ x, y: top, z }, { x: 0, y: -1, z: 0 }), top + 4, true, undefined, undefined, a.player.collider); return h ? top - (h.timeOfImpact ?? h.toi) : null; },
    feet: () => [a.player.eye.x, a.player.feetY, a.player.eye.z], keys: a.input.keys, a, V,
  };
});
const E = (f, x) => pg.evaluate(f, x);

// Гравитация
const g = await E(() => { const s = T.a.def.spawn.p; T.put(s[0], s[1] + 1.2, s[2]); const y0 = T.feet()[1]; T.run(0.3); const mid = y0 - T.feet()[1]; T.run(1.5); return { mid, end: T.feet()[1] - T.ground(s[0], s[2]), grounded: T.a.player.grounded }; });
check('гравитация: падение за 0,3 с и посадка на землю', Math.abs(g.mid - 0.44) < 0.12 && Math.abs(g.end) < 0.06 && g.grounded, g);

// Скорости: настоящие нажатия клавиш
await E(() => { const v = T.a.def.views[0]; T.put(v.p[0], v.p[1] - 1.6, v.p[2], v.yaw); T.run(1); });
const speed = async (keys) => { for (const k of keys) await pg.keyboard.down(k); const r = await E(() => { T.run(1.2); const a = T.feet(); let hi = -9, lo = 9; T.run(3, () => { const o = T.a.head.offsetY; hi = Math.max(hi, o); lo = Math.min(lo, o); }); const b = T.feet(); return { v: Math.hypot(b[0] - a[0], b[2] - a[2]) / 3, bob: (hi - lo) * 100 }; }); for (const k of keys) await pg.keyboard.up(k); await E(() => T.run(1)); return r; };
const wk = await speed(['w']), slow = await speed(['c', 's']), fast = await speed(['Shift', 'W']);
check('обычный шаг ≈1,4 м/с, покачивание 1–2 см', Math.abs(wk.v - 1.4) < 0.08 && wk.bob > 0.8 && wk.bob < 2.4, wk);
check('медленный шаг и быстрый шаг', slow.v < 0.8 && slow.v > 0.4 && fast.v > 2.2 && fast.v < 2.6, { slow: slow.v, fast: fast.v });
const still = await E(() => { const p = T.feet(); T.run(4); const q = T.feet(); return Math.hypot(q[0] - p[0], q[2] - p[2]) + Math.abs(q[1] - p[1]); });
check('стоя камера не ползёт', still < 0.003, still);

// Ступени каждого подъезда: подняться на площадку и спуститься
const st = await E(() => {
  const out = [], drips = T.a.def.life.drips;
  for (let i = 0; i < drips.length; i += 6) {
    const d = drips.slice(i, i + 6), x = d.reduce((s, p) => s + p[0], 0) / 6, z = d.reduce((s, p) => s + p[2], 0) / 6;
    const ux = d[0][0] - d[1][0], uz = d[0][2] - d[1][2], l = Math.hypot(ux, uz) || 1; let nx = -uz / l, nz = ux / l;
    if (T.ground(x + nx * 1, z + nz * 1, 2.2) > T.ground(x - nx * 1.2, z - nz * 1.2, 2.2)) { nx = -nx; nz = -nz; } // нормаль от дома
    const y0 = T.ground(x + nx * 3, z + nz * 3, 2.2);
    T.put(x + nx * 3, y0 + 0.05, z + nz * 3); T.run(0.5); T.face(x - nx, z - nz); T.keys.add('KeyW'); let jump = 0, py = T.a.player.eye.y;
    T.run(3.4, () => { jump = Math.max(jump, Math.abs(T.a.player.eye.y - py)); py = T.a.player.eye.y; }); T.keys.delete('KeyW'); T.run(0.6);
    const up = T.feet()[1], sf = T.a.player.surface; T.face(x + nx * 5, z + nz * 5); T.keys.add('KeyW'); T.run(3); T.keys.delete('KeyW'); T.run(0.5);
    out.push({ at: [+x.toFixed(1), +z.toFixed(1)], end: T.feet().map((v) => +v.toFixed(2)), up: +up.toFixed(2), down: +(T.feet()[1] - T.ground(T.feet()[0], T.feet()[2], 2)).toFixed(2), jump: +(jump * 100).toFixed(1), sf });
  }
  return out;
});
check(`подъём и спуск по ступеням, подъездов ${st.length}`, st.every((s) => s.up > 0.5 && s.up < 0.8 && Math.abs(s.down) < 0.08 && s.jump < 5), st.filter((s) => !(s.up > 0.5 && s.up < 0.8 && Math.abs(s.down) < 0.08 && s.jump < 5)).concat(st.slice(0, 1)));

// Машины, деревья: идём прямо в препятствие с восьми сторон
const hit = await E(() => {
  let fail = [], n = 0;
  for (const [id, r] of [['car_2107', 1.2], ['car_logan', 1.2], ['car_volga', 1.2], ['car_uaz', 1.2], ['car_sedan', 1.2], ['car_hatch', 1.2], ['car_2104', 1.2], ['car_2105', 1.2], ['linden_a', 0.25], ['birch_a', 0.2], ['bench', 0.25], ['dumpster', 0.4], ['lamp_post', 0.1]]) {
    const I = T.a.def.instances[id] ?? []; let k = 0;
    for (let i = 0; i < I.length && k < 3; i += 8) {
      const [x, y, z] = [I[i], I[i + 1], I[i + 2]]; const b = T.a.def.bounds; if (x < b.min[0] + 6 || x > b.max[0] - 6 || z < b.min[2] + 6 || z > b.max[2] - 6) continue; k++;
      for (let q = 0; q < 4; q++) {
        const an = q * 1.5708 + 0.4, sx = x + Math.cos(an) * 4, sz = z + Math.sin(an) * 4, y0 = T.ground(sx, sz, 2.5); if (y0 === null || y0 > y + 0.8) continue;
        T.put(sx, y0 + 0.05, sz); T.run(0.2); T.face(x, z); T.keys.add('KeyW'); let near = 9; T.run(3.2, () => { const f = T.feet(); near = Math.min(near, Math.hypot(f[0] - x, f[2] - z)); }); T.keys.delete('KeyW'); n++;
        if (near < r * 0.6 || T.feet()[1] > y + 0.9) fail.push([id, +near.toFixed(2), +T.feet()[1].toFixed(2)]);
      }
    }
  }
  return { n, fail };
});
check(`столкновения с машинами, деревьями, скамьями, столбами: ${hit.n} подходов`, hit.fail.length === 0, hit.fail);

// Обход всего квартала сеткой: из каждой доступной точки идём в случайные стороны
const tour = await E(() => {
  const b = T.a.def.bounds, bad = [], surf = {}; let pts = 0, dist = 0, stuck = 0, wet = 0; let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  let far = [1e9, -1e9, 1e9, -1e9];
  for (let x = b.min[0] + 3; x < b.max[0] - 2; x += 5) for (let z = b.min[2] + 3; z < b.max[2] - 2; z += 5) {
    const y = T.ground(x, z, 20); if (y === null || y > 1.6 || T.a.physics.world.intersectionWithShape({ x, y: y + 1.1, z }, { x: 0, y: 0, z: 0, w: 1 }, new (T.a.physics.rapier.Capsule)(0.48, 0.27), undefined, undefined, T.a.player.collider)) continue; // крыша или место внутри стены
    T.put(x, y + 0.05, z, rnd() * 6.28); T.run(0.25); T.keys.add('KeyW'); T.keys.add('ShiftLeft'); const p0 = T.feet(); let last = T.a.player.eye.y, jerk = 0;
    for (let s = 0; s < 4; s++) { const o = T.feet(); T.run(1.1, () => { jerk = Math.max(jerk, Math.abs(T.a.player.eye.y - last)); last = T.a.player.eye.y; surf[T.a.player.surface] = (surf[T.a.player.surface] || 0) + 1; }); const q = T.feet(); const m = Math.hypot(q[0] - o[0], q[2] - o[2]); dist += m; if (m < 0.4) stuck++; if (T.a.world.waterAt(q[0], q[2]) > 0.5) wet++; T.a.input.setView(rnd() * 6.28, 0); far = [Math.min(far[0], q[0]), Math.max(far[1], q[0]), Math.min(far[2], q[2]), Math.max(far[3], q[2])]; }
    T.keys.clear(); pts++; const q = T.feet();
    if (!q.every(Number.isFinite) || q[1] < -1 || q[1] > 2.2 || jerk > 0.12) bad.push([+x.toFixed(1), +z.toFixed(1), q.map((v) => +v.toFixed(2)), +jerk.toFixed(3)]);
  }
  return { pts, dist: Math.round(dist), stuck, wet, surf, bad: bad.slice(0, 12), n: bad.length, far: far.map((v) => +v.toFixed(1)), bounds: [b.min[0], b.max[0], b.min[2], b.max[2]] };
});
check(`обход квартала: ${tour.pts} точек, ${tour.dist} м`, tour.n === 0 && tour.pts > 100, tour);

// Граница квартала: волна от подъезда по клеткам, куда помещается капсула. Она не должна дойти до невидимой стены на краю карты.
const edge = await E(() => {
  const b = T.a.def.bounds, R = T.a.physics.rapier, W = T.a.physics.world, c = 0.25, w = Math.round((b.max[0] - b.min[0]) / c), h = Math.round((b.max[2] - b.min[2]) / c), seen = new Uint8Array(w * h), sh = new R.Capsule(0.48, 0.255), s = T.a.def.spawn.p; T.put(s[0], 40, s[2]);
  const free = (x, z) => { const g = T.ground(x, z, 2.4); return g !== null && g < 0.9 && !W.intersectionWithShape({ x, y: g + 1.05, z }, { x: 0, y: 0, z: 0, w: 1 }, sh, undefined, undefined, T.a.player.collider); };
  const q = [[Math.floor((s[0] - b.min[0]) / c), Math.floor((s[2] - b.min[2]) / c)]]; let n = 0, edge = []; seen[q[0][1] * w + q[0][0]] = 1;
  while (q.length) { const [i, j] = q.pop(); n++; const x = b.min[0] + (i + 0.5) * c, z = b.min[2] + (j + 0.5) * c; if (Math.min(x - b.min[0], b.max[0] - x, z - b.min[2], b.max[2] - z) < 0.62) edge.push([x, z]);
    for (const [di, dj] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) { const a = i + di, e = j + dj; if (a < 0 || e < 0 || a >= w || e >= h || seen[e * w + a]) continue; seen[e * w + a] = 1; if (free(b.min[0] + (a + 0.5) * c, b.min[2] + (e + 0.5) * c)) q.push([a, e]); } }
  return { area: Math.round(n * c * c), edge: edge.length, at: edge.slice(0, 6) };
});
check(`ограда замкнута, доступная площадь ${edge.area} м²`, edge.edge === 0 && edge.area > 3000, edge);
await finish(br);
