// Сжимает геометрию (сварка вершин, порядок для кэша, meshopt): optimize.mjs <каталог мира> <public/assets>
import { NodeIO } from '@gltf-transform/core';
import { EXTMeshoptCompression, KHRMeshQuantization } from '@gltf-transform/extensions';
import { dedup, prune, quantize, reorder, weld } from '@gltf-transform/functions';
import { MeshoptEncoder, MeshoptDecoder, MeshoptSimplifier } from 'meshoptimizer';
import { copyFileSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const [, , src, dst] = process.argv;
await MeshoptSimplifier.ready; await MeshoptEncoder.ready; await MeshoptDecoder.ready;
const io = new NodeIO().registerExtensions([EXTMeshoptCompression, KHRMeshQuantization]).registerDependencies({ 'meshopt.encoder': MeshoptEncoder, 'meshopt.decoder': MeshoptDecoder });
const world = JSON.parse(readFileSync(join(src, 'world.json')));
const need = new Set([...world.statics.map((s) => s.url), ...Object.values(world.protos).map((p) => p.url)].map((u) => u.split('/').pop()));
mkdirSync(join(dst, 'geo'), { recursive: true });
for (const f of readdirSync(join(dst, 'geo'))) rmSync(join(dst, 'geo', f)); // каталог целиком создаётся этим скриптом
let a = 0, b = 0, tris = 0, nearT = 0;
const farT = [0, 0], stat = [];
const statics = new Set(world.statics.filter((s) => s.detailRadius === undefined).map((s) => s.url.split('/').pop()));
/**
 * Ближний вариант: убирает треугольники, которые меняют форму меньше чем на два миллиметра.
 * Верхние этажи игрок ближе пяти метров не увидит, там допуск — полтора сантиметра. Границы закреплены: щелей не будет.
 */
function trim(I, P, A, k, kind, cnt) {
  const wt = [0.005, 0.005, 0.005, 0.008, 0.008, 0.008, 2, 2, 0.012, 0.012, 0.012, 0.012], low = [], high = [];
  for (let t = 0; t < I.length; t += 3) (kind === 'b' && Math.min(P[I[t] * 3 + 1], P[I[t + 1] * 3 + 1], P[I[t + 2] * 3 + 1]) > 7 ? high : low).push(I[t], I[t + 1], I[t + 2]);
  const run = (l, e) => (l.length ? MeshoptSimplifier.simplifyWithAttributes(new Uint32Array(l), P, 3, A, k, wt, null, 0, e, ['LockBorder', 'ErrorAbsolute'])[0] : []);
  const J = [...run(low, 0.0025), ...run(high, 0.016)];
  return cnt > 65535 ? new Uint32Array(J) : new Uint16Array(J);
}
/** То же для земли с вырезами, щелей и колёс: дальние варианты у них строятся из других сеток или не нужны. */
function trimOnly(doc, e) {
  const buf = doc.getRoot().listBuffers()[0];
  for (const n of doc.getRoot().listNodes()) for (const p of n.getName().startsWith('whole_') ? [] : n.getMesh()?.listPrimitives() ?? []) {
    const soil = p.getMaterial()?.getName() === 'soil';
    const I = new Uint32Array(p.getIndices().getArray()), P = new Float32Array(p.getAttribute('POSITION').getArray()), N = new Float32Array(P.length), nn = p.getAttribute('NORMAL'), v = [];
    for (let i = 0; i < P.length / 3; i++) { nn.getElement(i, v); N.set(v, i * 3); }
    if (I.length < 3000 || (e === 'tyre' && p.getMaterial()?.getName() !== 'tyre')) continue;
    const [J] = MeshoptSimplifier.simplifyWithAttributes(I, P, 3, N, 3, e === 'щели' ? [0.0022, 0.0022, 0.0022] : [0.004, 0.004, 0.004], null, 0, soil ? 0.0055 : 0.003, soil && e === 'щели' ? ['ErrorAbsolute'] : ['LockBorder', 'ErrorAbsolute']);
    p.setIndices(doc.createAccessor().setType('SCALAR').setArray(P.length / 3 > 65535 ? J : new Uint16Array(J)).setBuffer(buf));
  }
}
/** Выбрасывает вершины, на которые после упрощения никто не ссылается: иначе они зря лежат в памяти телефона. */
function compact(doc) {
  const buf = doc.getRoot().listBuffers()[0], groups = new Map();
  for (const m of doc.getRoot().listMeshes()) for (const p of m.listPrimitives()) {
    const key = p.getAttribute('POSITION'); (groups.get(key) ?? groups.set(key, []).get(key)).push(p);
  }
  for (const [pos, ps] of groups) {
    const map = new Int32Array(pos.getCount()).fill(-1), order = [];
    for (const p of ps) for (const i of p.getIndices().getArray()) if (map[i] < 0) { map[i] = order.length; order.push(i); }
    if (order.length > pos.getCount() * 0.97) continue;
    const made = new Map();
    for (const p of ps) {
      const J = Uint32Array.from(p.getIndices().getArray(), (i) => map[i]);
      for (const s of p.listSemantics()) {
        const a = p.getAttribute(s);
        if (!made.has(a)) {
          const n = a.getElementSize(), src = a.getArray(), out = new src.constructor(order.length * n);
          order.forEach((i, k) => { for (let c = 0; c < n; c++) out[k * n + c] = src[i * n + c]; });
          made.set(a, doc.createAccessor().setType(a.getType()).setNormalized(a.getNormalized()).setArray(out).setBuffer(buf));
        }
        p.setAttribute(s, made.get(a));
      }
      p.setIndices(doc.createAccessor().setType('SCALAR').setArray(order.length > 65535 ? J : new Uint16Array(J)).setBuffer(buf));
    }
    for (const a of made.keys()) a.dispose();
  }
}
/**
 * Делит треугольники фасада на связные детали. Общий допуск в 4,5 см рвал двери и съедал перила, которые с десяти метров ещё видны:
 * стены упрощаются смело, планки и прутки — осторожно, простые коробки остаются как есть, мелочь меньше 13 см исчезает целиком.
 */
function byPart(I, P) {
  const n = P.length / 3, up = new Int32Array(n).map((_, i) => i), at = new Map();
  const root = (i) => { while (up[i] !== i) { up[i] = up[up[i]]; i = up[i]; } return i; };
  for (let i = 0; i < n; i++) { const k = `${Math.round(P[i * 3] * 1e3)},${Math.round(P[i * 3 + 1] * 1e3)},${Math.round(P[i * 3 + 2] * 1e3)}`; if (at.has(k)) up[i] = root(at.get(k)); else at.set(k, i); }
  for (let t = 0; t < I.length; t += 3) { const r = root(I[t]); up[root(I[t + 1])] = r; up[root(I[t + 2])] = r; }
  const parts = new Map();
  for (let t = 0; t < I.length; t += 3) {
    const r = root(I[t]); let q = parts.get(r); if (!q) parts.set(r, q = { t: [], lo: [1e9, 1e9, 1e9], hi: [-1e9, -1e9, -1e9] });
    for (let c = 0; c < 3; c++) { const v = I[t + c]; q.t.push(v); for (let a = 0; a < 3; a++) { const x = P[v * 3 + a]; if (x < q.lo[a]) q.lo[a] = x; if (x > q.hi[a]) q.hi[a] = x; } }
  }
  const big = [], thin = [], keep = [];
  for (const q of parts.values()) {
    const e = q.lo.map((l, a) => q.hi[a] - l).sort((x, y) => y - x);
    if (e[0] < 0.13) continue;
    const to = q.t.length <= 36 ? keep : e[1] > 0.45 && e[0] > 3.2 ? big : thin;
    for (const v of q.t) to.push(v);
  }
  return { big, thin, keep };
}
/**
 * Упрощённые варианты постоянной геометрии: те же вершины, более короткий список треугольников.
 * far_* — середина улицы, mirror_* — самая даль и отражения в лужах (землю в них не видно).
 */
function addFar(doc, file) {
  const kind = file[0], buf = doc.getRoot().listBuffers()[0], scene = doc.getRoot().listScenes()[0];
  const levels = kind === 'g' ? [['far_', 0.012]] : kind === 'c' ? [['far_', 0.02]] : kind === 'b' ? [['far_', 0.045], ['mirror_', 0.20]] : [];
  const whole = doc.getRoot().listNodes().some((n) => n.getName().startsWith('whole_')); // земля без вырезанных трещин — только для дали
  for (const n of doc.getRoot().listNodes()) {
    if (!n.getMesh() || n.getName().startsWith('sun_') || (whole && !n.getName().startsWith('whole_'))) continue;
    const title = n.getName(), mesh = levels.map(([l]) => doc.createMesh(l + title));
    for (const p of n.getMesh().listPrimitives()) {
      const pos = p.getAttribute('POSITION'), P = new Float32Array(pos.getArray()), N = p.getAttribute('NORMAL'), T = p.getAttribute('_TINT'), U = p.getAttribute('TEXCOORD_1'), W = p.getAttribute('_PAINT');
      const cnt = pos.getCount(), k = 12, A = new Float32Array(cnt * k), v = [];
      for (let i = 0; i < cnt; i++) {
        N.getElement(i, v); A[i * k] = v[0]; A[i * k + 1] = v[1]; A[i * k + 2] = v[2];
        T.getElement(i, v); A[i * k + 3] = v[0]; A[i * k + 4] = v[1]; A[i * k + 5] = v[2];
        if (U) { U.getElement(i, v); A[i * k + 6] = v[0]; A[i * k + 7] = v[1]; }
        if (W) { W.getElement(i, v); for (let c = 0; c < 4; c++) A[i * k + 8 + c] = v[c]; } // износ: без него кромки сколов и подтёков расплываются
      }
      const I = new Uint32Array(p.getIndices().getArray());
      const glass = p.getMaterial()?.getName().startsWith('glass'); // раскладка комнат держится на вершинах проёма
      nearT += I.length / 3;
      if (!glass && !whole) p.setIndices(doc.createAccessor().setType('SCALAR').setArray(trim(I, P, A, k, kind, cnt)).setBuffer(buf));
      levels.forEach(([, err], l) => {
        const w = l ? 0.3 : 1; // вдали важен силуэт, а не цвет каждой планки
        const wt = [0.02 * w, 0.02 * w, 0.02 * w, 0.03 * w, 0.03 * w, 0.03 * w, 2, 2, 0.02 * w, 0.02 * w, 0.02 * w, 0.02 * w];
        // Самой дали хватает силуэта: прутки и бруски тоньше пары дециметров сливаются в плоскости.
        const run = (T, e) => (T.length ? MeshoptSimplifier.simplifyWithAttributes(new Uint32Array(T), P, 3, A, k, wt, null, 0, e, ['ErrorAbsolute'])[0] : []);
        const S = kind === 'b' && !l && !glass ? byPart(I, P) : null;
        if (S) stat.push(S.big.length / 3, S.thin.length / 3, S.keep.length / 3);
        const [J] = S ? [new Uint32Array([...run(S.big, err), ...run(S.thin, 0.009), ...S.keep])] : glass ? [I] : l && p.getMaterial()?.getName() !== 'plaster' && I.length > 9000 ? MeshoptSimplifier.simplifySloppy(I, P, 3, null, 0, 0.17 / MeshoptSimplifier.getScale(P, 3)) : MeshoptSimplifier.simplifyWithAttributes(I, P, 3, A, k, wt, null, 0, err, kind === 'g' ? ['LockBorder', 'ErrorAbsolute'] : ['ErrorAbsolute', 'Prune']);
        farT[l] += J.length / 3;
        if (!J.length) return;
        const q = doc.createPrimitive().setMaterial(p.getMaterial()).setIndices(doc.createAccessor().setType('SCALAR').setArray(cnt > 65535 ? J : new Uint16Array(J)).setBuffer(buf));
        for (const s of p.listSemantics()) q.setAttribute(s, p.getAttribute(s));
        mesh[l].addPrimitive(q);
      });
    }
    if (whole) { n.getMesh().dispose(); n.dispose(); }
    levels.forEach(([name], l) => scene.addChild(doc.createNode(name + title).setMesh(mesh[l])));
  }
}
for (const f of need) {
  const from = join(src, 'raw', f), to = join(dst, 'geo', f);
  const doc = await io.read(from);
  doc.setLogger({ debug() {}, info() {}, warn() {}, error: console.error });
  // Позиции не квантуем: экземпляры берут геометрию без матрицы узла.
  await doc.transform(dedup({ keepUniqueNames: true }), weld(), quantize({ pattern: /^(NORMAL|TEXCOORD.*)$/, quantizeNormal: 10, quantizeTexcoord: 14 }), reorder({ encoder: MeshoptEncoder, target: 'performance' }), prune({ keepAttributes: true, keepLeaves: true }));
  if (f.startsWith('x_')) trimOnly(doc, 'щели'); else if (f.startsWith('g_')) trimOnly(doc, 'земля'); else if (f.startsWith('car_')) trimOnly(doc, 'tyre');
  if (statics.has(f)) addFar(doc, f);
  compact(doc);
  await doc.transform(prune({ keepAttributes: true, keepLeaves: true }));
  doc.createExtension(EXTMeshoptCompression).setRequired(true).setEncoderOptions({ method: EXTMeshoptCompression.EncoderMethod.QUANTIZE });
  for (const m of doc.getRoot().listMeshes()) for (const p of m.listPrimitives()) tris += p.getIndices().getCount() / 3;
  await io.write(to, doc);
  a += statSync(from).size; b += statSync(to).size;
}
for (const f of readdirSync(join(src, 'geo'))) { copyFileSync(join(src, 'geo', f), join(dst, 'geo', f)); }
// Звук описан отдельно: его собирает tools/audio.py
if (existsSync(join(dst, 'audio.json'))) Object.assign(world, JSON.parse(readFileSync(join(dst, 'audio.json'))));
delete world.audioHints;
writeFileSync(join(dst, 'world.json'), JSON.stringify(world));
const all = readdirSync(join(dst, 'geo')).reduce((s, f) => s + statSync(join(dst, 'geo', f)).size, 0);
console.log('фасады: стены, прутки, коробки', [0, 1, 2].map((k) => stat.filter((_, i) => i % 3 === k).reduce((s, v) => s + v, 0) | 0).join(' / '));
console.log(`дальние варианты: ${nearT | 0} → ${farT[0] | 0}, самая даль ${farT[1] | 0} треугольников`);
console.log(`моделей ${need.size}, треугольников ${tris | 0}, ${(a / 1e6).toFixed(1)} → ${(b / 1e6).toFixed(1)} МБ; каталог geo ${(all / 1e6).toFixed(1)} МБ`);
