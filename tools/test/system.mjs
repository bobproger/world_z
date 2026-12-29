// Устройство и жизненный цикл: сенсор, звук, сворачивание, потеря контекста, смена профиля, ошибки, автономность. Части: system.mjs [touch|sound|life|fail…]
import { base, check, finish, GL, launch, log, open, ready, requests } from './lib.mjs';
const only = process.argv.slice(2), want = (n) => !only.length || only.includes(n);
const br = await launch();

if (want('touch')) {
  const pg = await open(br, { touch: true, size: [640, 288] }); await ready(pg);
  const cdp = await pg.context().newCDPSession(pg);
  const T = (type, ...p) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: p.map(([id, x, y]) => ({ id, x, y })) });
  const S = () => pg.evaluate(() => { const a = window.__app; return { p: a.player.eye.toArray(), yaw: a.input.yaw, pitch: a.input.pitch, v: a.player.speed, stick: document.querySelector('.stick').classList.contains('on'), move: { ...a.input.move } }; });
  await pg.evaluate(() => window.__app.host.gl.setAnimationLoop(null)); const run = (s) => pg.evaluate((s) => { for (let i = 0; i < s * 60; i++) window.__app.simulate(1 / 60); }, s);
  const a = await S();
  await T('touchStart', [1, 120, 200]); await T('touchMove', [1, 120, 140]); await run(1);
  const b = await S();
  check('левый палец ведёт', Math.hypot(b.p[0] - a.p[0], b.p[2] - a.p[2]) > 0.7 && b.stick, { v: b.v });
  await T('touchStart', [1, 120, 140], [2, 450, 150]); for (let i = 1; i <= 8; i++) await T('touchMove', [1, 120, 140], [2, 450 + i * 10, 150 - i * 4]); await pg.waitForTimeout(150); await run(0.8);
  const c = await S();
  check('правый палец поворачивает, пока левый ведёт', Math.abs(c.yaw - b.yaw) > 0.2 && c.pitch - b.pitch > 0.05 && c.v > 1, { yaw: c.yaw - b.yaw, pitch: c.pitch - b.pitch, v: c.v });
  // Эмуляция Chromium не поднимает один палец из двух, поэтому отпускание левого шлём событием страницы.
  const lift = () => pg.evaluate(() => { const i = window.__app.input; document.querySelector('#touch').dispatchEvent(new PointerEvent('pointerup', { pointerId: i.stickId, pointerType: 'touch', bubbles: true })); });
  await lift(); await run(0.8);
  const d = await S();
  check('левый палец поднят — шаг гаснет, взгляд остаётся', d.v < 0.05 && Math.abs(d.yaw - c.yaw) < 0.02 && !d.stick, { v: d.v, yaw: d.yaw - c.yaw });
  await T('touchEnd'); await T('touchStart', [3, 60, 220]); await T('touchMove', [3, 60, 130]); await run(1); const e = await S();
  check('палец далеко за кругом — быстрый шаг', e.v > 2, { v: e.v });
  await T('touchEnd'); await run(0.5);
  await pg.evaluate(() => window.__app.settings.set('hideControls', true)); await T('touchStart', [5, 120, 200]); await T('touchMove', [5, 120, 140]); await run(0.5); const f = await S(); await T('touchEnd');
  check('элементы управления скрываются, ходьба работает', !f.stick && f.v > 0.8);
  await pg.evaluate(() => { window.__app.settings.set('hideControls', false); window.__app.settings.set('lookSensitivity', 2); });
  const swipe = async (id) => { await run(0.5); const g = await S(); await T('touchStart', [id, 450, 150]); for (let i = 1; i <= 8; i++) await T('touchMove', [id, 450 + i * 10, 150]); await T('touchEnd'); await run(0.5); return (await S()).yaw - g.yaw; };
  const y2 = await swipe(6); await pg.evaluate(() => window.__app.settings.set('lookSensitivity', 1)); const y1 = await swipe(7);
  check('чувствительность меняет поворот вдвое', Math.abs(y2 / y1 - 2) < 0.1, { ratio: y2 / y1 });
  await pg.evaluate(() => { window.CL = []; for (const t of ['pointerdown', 'pointerup', 'pointercancel', 'click']) document.addEventListener(t, (e) => window.CL.push(t + ':' + (e.target.id || e.target.closest?.('button')?.className)), true); });
  await pg.waitForTimeout(500); await pg.tap('.gear'); const vis = await pg.waitForSelector('.panel', { state: 'visible', timeout: 4000 }).then(() => true, () => false); if (!vis) console.log('  касание попало в', await pg.evaluate(() => window.CL.join(' '))); check('меню открывается касанием и останавливает ввод', vis && !(await pg.evaluate(() => window.__app.input.enabled)));
  await pg.context().close();
}

if (want('sound')) {
  const pg = await open(br); await ready(pg);
  await pg.mouse.click(240, 100); await pg.keyboard.press('KeyQ');
  await pg.evaluate(async () => { const a = window.__app; a.host.gl.setAnimationLoop(null); await a.audio.resume(0.8); const an = (window.AN = a.audio.ctx.createAnalyser()); an.fftSize = 16384; a.audio.limiter.connect(an); window.rms = () => { const b = new Float32Array(an.fftSize); an.getFloatTimeDomainData(b); return Math.sqrt(b.reduce((s, v) => s + v * v, 0) / b.length); }; });
  const s = await pg.evaluate(async () => { const a = window.__app, n = a.audio; for (let i = 0; i < 40; i++) { a.simulate(0.1); await new Promise((r) => setTimeout(r, 40)); } return { state: n.ctx.state, loaded: n.loaded, files: new Set(Object.values(a.def.sounds).flatMap((d) => d.files)).size, active: n.active, rms: window.rms() }; });
  check('все записи декодированы, звук идёт', s.state === 'running' && s.loaded === s.files && s.rms > 0.0005 && s.active > 4, s);
  const steps = await pg.evaluate(async () => {
    const a = window.__app, V = a.camera.position.constructor, out = {}, want = {}; const R = a.physics.rapier, b = a.def.bounds;
    const find = (sf, wet) => { for (let i = 0; i < 60000; i++) { const x = b.min[0] + 3 + ((i * 0.618034) % 1) * (b.max[0] - b.min[0] - 6), z = b.min[2] + 3 + ((i * 0.754878) % 1) * (b.max[2] - b.min[2] - 6), w = a.world.waterAt(x, z); if (wet ? w < 0.8 : w > 0.05) continue; const h = a.physics.world.castRay(new R.Ray({ x, y: 1.4, z }, { x: 0, y: -1, z: 0 }), 4, true, undefined, undefined, a.player.collider); if (h && a.physics.surfaceOf(h.collider.handle) === sf) return [x, 1.4 - (h.timeOfImpact ?? h.toi), z]; } return null; };
    for (const [name, sf, wet] of [['asphalt', 'asphalt', 0], ['concrete', 'concrete', 0], ['soil', 'soil', 0], ['grass', 'grass', 0], ['gravel', 'gravel', 0], ['stairs', 'stairs', 0], ['puddle', 'asphalt', 1]]) {
      const p = find(sf, wet); if (!p) { out[name] = 'нет такой поверхности'; continue; }
      a.player.teleport(new V(p[0], p[1] + 0.05, p[2])); for (let i = 0; i < 20; i++) a.simulate(1 / 60);
      a.steps.step(0, 1.4, a.player.surface, a.world.waterAt(a.player.eye.x, a.player.eye.z)); out[name] = a.steps.last;
    }
    const v = a.def.views[2]; a.player.teleport(new V(v.p[0], v.p[1] - 1.6, v.p[2])); a.input.setView(v.yaw, 0); for (let i = 0; i < 60; i++) a.simulate(1 / 60); const n0 = a.steps.count, x0 = a.player.eye.clone(); a.input.keys.add('KeyW'); for (let i = 0; i < 600; i++) a.simulate(1 / 60); a.input.keys.clear();
    return { out, stride: x0.distanceTo(a.player.eye) / (a.steps.count - n0) };
  });
  check('звук шага соответствует поверхности', Object.entries(steps.out).every(([k, v]) => v === 'step_' + k || v.startsWith('нет')), steps.out);
  check('шаги идут от пройденного пути', steps.stride > 0.55 && steps.stride < 0.85, { stride: steps.stride });
  const sp = await pg.evaluate(async () => {
    const a = window.__app, n = a.audio, V = a.camera.position.constructor; const hum = n.emitters.filter((e) => e.def.sound === 'gutter')[0], res = {};
    const wait = async () => { for (let i = 0; i < 12; i++) { a.audio.update(a.camera.position, new V(0, 0, -1), 0.25); await new Promise((r) => setTimeout(r, 60)); } };
    a.camera.position.set(hum.def.p[0] + 1.5, 1.6, hum.def.p[2] + 1.5); const dirs = [[1.5, 0], [-1.5, 0], [0, 1.5], [0, -1.5]];
    for (const [dx, dz] of dirs) { a.camera.position.set(hum.def.p[0] + dx, 1.6, hum.def.p[2] + dz); if (!n.occluded(a.camera.position, ...hum.def.p)) break; }
    await wait(); res.near = !!hum.voice; res.open = hum.muffled; res.fOpen = hum.voice?.filter.frequency.value; res.pan = hum.voice && [hum.voice.pan.positionX.value - hum.def.p[0], hum.voice.pan.positionZ.value - hum.def.p[2]];
    a.camera.position.x += 200; await wait(); res.far = !!hum.voice;
    const ac = n.emitters.find((e) => e.def.sound === 'ac_hum'); // встаём за дом: источник рядом, но за стеной
    for (let k = 0; k < 64 && res.walled === undefined; k++) { const an = k * 0.39, r = 9 + (k % 4) * 2; a.camera.position.set(ac.def.p[0] + Math.cos(an) * r, 1.6, ac.def.p[2] + Math.sin(an) * r); if (n.occluded(a.camera.position, ...ac.def.p)) { await wait(); if (ac.voice) { res.walled = ac.muffled; res.fWall = ac.voice.filter.frequency.value; } } }
    return res;
  });
  check('позиционный источник: слышен рядом, замолкает вдали, глохнет за стеной', sp.near && !sp.far && sp.open === 0 && sp.walled === 1 && sp.fWall < 5000, sp);
  await pg.context().close();
}

if (want('life')) {
  const pg = await open(br, { size: [320, 180] }); await ready(pg); await pg.waitForTimeout(1500);
  await pg.evaluate(async () => { await window.__app.audio.resume(0.5); });
  const hide = (h) => pg.evaluate((h) => { Object.defineProperty(document, 'hidden', { configurable: true, get: () => h }); document.dispatchEvent(new Event('visibilitychange')); }, h);
  await pg.evaluate(() => window.__app.input.keys.add('KeyW')); await hide(true); await pg.waitForTimeout(600);
  const h1 = await pg.evaluate(() => ({ f: window.__app.frames, s: window.__app.audio.ctx.state, k: window.__app.input.keys.size })); await pg.waitForTimeout(1500); const h2 = await pg.evaluate(() => window.__app.frames);
  check('свёрнуто: кадры и звук остановлены, ходьба не залипла', h1.f === h2 && h1.s === 'suspended' && h1.k === 0, h1);
  await hide(false); await pg.waitForTimeout(2500); const h3 = await pg.evaluate(() => ({ f: window.__app.frames, s: window.__app.audio.ctx.state }));
  check('возврат: кадры и звук продолжаются', h3.f > h2 && h3.s === 'running', h3);
  await pg.evaluate(() => window.__app.renderFrame(8)); // глаз привык к свету, а ветер замер: иначе сравниваем не контекст, а подстройку яркости и качание теней
  const pic = () => pg.evaluate(() => { const a = window.__app; a.time = 5; a.renderFrame(0.016); const c = a.host.gl.domElement, k = document.createElement('canvas'); k.width = 64; k.height = 36; const x = k.getContext('2d'); x.drawImage(c, 0, 0, 64, 36); return [...x.getImageData(0, 0, 64, 36).data]; });
  const e0 = await pg.evaluate(() => window.__app.world.uniforms.uExposure.value), p0 = await pic(), p1 = await pic(), base0 = p0.reduce((s, v, i) => s + Math.abs(v - p1[i]), 0) / p1.length;
  await pg.evaluate(async () => { const e = (window.EX = window.__app.host.gl.getContext().getExtension('WEBGL_lose_context')); e.loseContext(); }); await pg.waitForTimeout(700);
  const lost = await pg.evaluate(() => window.__app.paused); await pg.evaluate(() => window.EX.restoreContext()); await pg.waitForTimeout(9000); const p2 = await pic(); const diff = p1.reduce((s, v, i) => s + Math.abs(v - p2[i]), 0) / p1.length;
  check('потеря и восстановление WebGL-контекста: картинка та же', lost && diff < base0 + 4, { paused: lost, diff, обычнаяРазницаКадров: base0, экспозиция: [e0, await pg.evaluate(() => window.__app.world.uniforms.uExposure.value)] });
  const before = await pg.evaluate(() => { const a = window.__app; a.player.teleport(a.player.eye.clone().set(a.def.views[2].p[0], a.def.views[2].p[1] - 1.6, a.def.views[2].p[2])); a.input.setView(1.1, 0.05); const p = a.player.eye.toArray(); history.replaceState(null, '', '?fixed'); a.settings.set('profile', 'medium'); return p; });
  await pg.waitForTimeout(1500); await ready(pg); const after = await pg.evaluate(() => ({ q: window.__app.quality.name, p: window.__app.player.eye.toArray(), yaw: window.__app.input.yaw, e: window.__app.errors }));
  check('смена профиля сохраняет место и взгляд', after.q === 'medium' && Math.hypot(after.p[0] - before[0], after.p[2] - before[2]) < 0.2 && Math.abs(after.yaw - 1.1) < 0.01 && !after.e.length, after);
  const ev = await pg.evaluate(() => { const a = window.__app, k = []; for (const v of Array.from({ length: 24 }, (_, i) => [i % 6, i / 6 | 0])) { const b = a.def.bounds; k.push(a.exposureMap?.update(b.min[0] + (b.max[0] - b.min[0]) * (v[0] + .5) / 6, b.min[2] + (b.max[2] - b.min[2]) * (v[1] + .5) / 4, 0, 0, 1e3) ?? 0); } return [Math.min(...k), Math.max(...k)]; });
  check('экспозиция подстраивается под свет и тень', ev[0] > 0.6 && ev[1] > ev[0] * 1.3 && ev[1] < 3.5, ev.map((v) => +v.toFixed(2)));
  await pg.context().setOffline(true); const off = await pg.evaluate(async () => { const a = window.__app; const f = a.frames; await new Promise((r) => setTimeout(r, 2500)); return a.frames - f; }); check('без сети прогулка продолжается', off > 0, off);
  await pg.context().close();
}

if (want('fail')) {
  const p1 = await open(br, { before: (pg) => pg.route('**/assets/v3/far.bin', (r) => r.abort()) }); const t1 = await p1.waitForSelector('.fail', { timeout: 60000 }).then((e) => e.innerText(), () => ''); check('нет файла с землёй и стенами — понятный экран, а не чернота', /Не удалось загрузить/.test(t1), t1.slice(0, 160)); await p1.context().close();
  const p2 = await open(br, { before: (pg) => pg.route('**/assets/audio/bed_city*', (r) => r.abort()) }); await ready(p2); check('нет одной записи — прогулка всё равно запускается', (await p2.evaluate(() => window.__app.errors)).some((e) => /звук/.test(e))); await p2.context().close();
  const p3 = await open(br, { before: (pg) => pg.addInitScript(() => { const o = HTMLCanvasElement.prototype.getContext; HTMLCanvasElement.prototype.getContext = function (t, ...a) { return /webgl/.test(t) ? null : o.call(this, t, ...a); }; }) }); const t3 = await p3.waitForSelector('.fail', { timeout: 20000 }).then((e) => e.innerText(), () => ''); check('нет WebGL 2 — сообщение', /не поддерживает/.test(t3), t3.slice(0, 160)); await p3.context().close();
  const p4 = await open(br, { before: (pg) => pg.addInitScript(() => { const g = WebGL2RenderingContext.prototype, o = g.getExtension; g.getExtension = function (n) { return /astc/.test(n) ? null : o.call(this, n); }; }) }); const t4 = await p4.waitForSelector('.fail', { timeout: 20000 }).then((e) => e.innerText(), () => ''); check('нет сжатия ASTC — сообщение', /ASTC/.test(t4), t4.slice(0, 160)); await p4.context().close();
  const p5 = await open(br, { before: (pg) => pg.route('**/assets/v3/pages/**', (r) => r.abort()) }); await ready(p5); check('страницы не читаются — земля и стены остаются в дальнем варианте, прогулка идёт', await p5.waitForFunction(() => window.__app.world.pages.failed > 2, null, { timeout: 30000 }).then(() => p5.evaluate(() => window.__app.world.pages.resident === 0), () => false)); await p5.context().close();
  log.length = 0;
}
if (want('start')) {
  const watch = (pg) => pg.addInitScript(() => { window.W = []; const t = () => { window.M ??= localStorage.getItem('reality.launch') ?? undefined; const i = document.querySelector('.load .bar i'); if (i) window.W.push(parseFloat(i.style.width) || 0); if (!window.__app?.ready) requestAnimationFrame(t); }; requestAnimationFrame(t); });
  const p1 = await open(br, { profile: null, touch: true, before: watch }); await ready(p1);
  const r1 = await p1.evaluate(() => ({ q: window.__app.quality.name, w: window.W, mark: window.M }));
  check('телефон стартует с лёгкого профиля', r1.q === 'low', r1.q);
  check('полоса загрузки не идёт назад', r1.w.length > 3 && r1.w.every((v, i) => !i || v >= r1.w[i - 1]), { замеров: r1.w.length, от: r1.w[0], до: r1.w.at(-1) });
  // Таймер на пять секунд срабатывает позже, когда процессор занят программным рендерингом, поэтому ждём с запасом.
  const cleared = await p1.waitForFunction(() => localStorage.getItem('reality.launch') === null, null, { timeout: 40000, polling: 500 }).then(() => true, () => false);
  check('отметка запуска снята после удачного старта', r1.mark === 'low' && cleared, { была: r1.mark, снята: cleared }); await p1.context().close();
  const p2 = await open(br, { profile: null, before: (pg) => pg.addInitScript(() => { if (!sessionStorage.getItem('x')) { sessionStorage.setItem('x', '1'); localStorage.setItem('reality.launch', 'medium'); } }) }); await ready(p2);
  check('после оборванного запуска профиль на ступень ниже', (await p2.evaluate(() => window.__app.quality.name)) === 'low'); await p2.context().close();
}
const ext = [...requests].filter((u) => !u.startsWith(base) && !/^(blob|data):/.test(u));
if (want('governor')) {
  const pg = await open(br, { size: [320, 144], profile: 'medium' }); await ready(pg);
  // Регулятору подсовываем время кадра и смотрим, чем он жертвует и в каком порядке: даль → отражение → разрешение, ближнее — никогда.
  const r = await pg.evaluate(async () => {
    const a = window.__app, G = a.governor, V = a.camera.position.constructor, v = a.def.views[10], P = (a.host.gl.setAnimationLoop(null), G.enabled = true, new V(...v.p)); a.freeView = { p: P, yaw: v.yaw, pitch: v.pitch };
    const near = () => { const w = a.world, out = [0, 0]; for (const [i, b] of [w.main.props, w.main.wood].entries()) out[i] = b.triangles; return out; };
    const at = async () => { await a.settle(3000); a.renderFrame(0.016); return { level: +G.level.toFixed(2), detail: +G.detail.toFixed(2), scale: a.host.scale, skip: G.mirrorSkip, tri: Math.round(a.world.triangles), near: near() }; };
    const feed = (ms, s) => { for (let t = 0; t < s * 1000; t += ms) G.update(ms, 0); };
    const full = await at(); feed(40, 5); const mid = await at(); feed(60, 20); const low = await at(); feed(16.7, 60); const back = await at();
    return { full, mid, low, back };
  });
  check('медленные кадры: сначала редеет даль, потом падает разрешение', r.mid.detail < 1 && r.mid.scale === 1 && r.low.scale < 1 && r.low.level === 0 && r.low.tri < r.full.tri, r);
  check('быстрые кадры: качество возвращается', r.back.level === 1 && r.back.scale === 1 && Math.abs(r.back.tri / r.full.tri - 1) < 0.02);
  await pg.context().close();
}

check('ни одного запроса наружу', ext.length === 0, ext.slice(0, 5));
await finish(br);
