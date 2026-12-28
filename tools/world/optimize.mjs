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
const farT = [0, 0];
const statics = new Set(world.statics.filter((s) => s.detailRadius === undefined).map((s) => s.url.split('/').pop()));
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
      const pos = p.getAttribute('POSITION'), P = new Float32Array(pos.getArray()), N = p.getAttribute('NORMAL'), T = p.getAttribute('_TINT'), U = p.getAttribute('TEXCOORD_1');
      const cnt = pos.getCount(), k = 6 + (U ? 2 : 0), A = new Float32Array(cnt * k), v = [];
      for (let i = 0; i < cnt; i++) {
        N.getElement(i, v); A[i * k] = v[0]; A[i * k + 1] = v[1]; A[i * k + 2] = v[2];
        T.getElement(i, v); A[i * k + 3] = v[0]; A[i * k + 4] = v[1]; A[i * k + 5] = v[2];
        if (U) { U.getElement(i, v); A[i * k + 6] = v[0]; A[i * k + 7] = v[1]; }
      }
      const I = new Uint32Array(p.getIndices().getArray());
      const glass = p.getMaterial()?.getName().startsWith('glass'); // раскладка комнат держится на вершинах проёма
      nearT += I.length / 3;
      levels.forEach(([, err], l) => {
        const w = l ? 0.3 : 1; // вдали важен силуэт, а не цвет каждой планки
        const [J] = glass ? [I] : MeshoptSimplifier.simplifyWithAttributes(I, P, 3, A, k, [0.02 * w, 0.02 * w, 0.02 * w, 0.03 * w, 0.03 * w, 0.03 * w, 2, 2].slice(0, k), null, 0, err, kind === 'g' ? ['LockBorder', 'ErrorAbsolute'] : ['ErrorAbsolute', 'Prune']);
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
  if (statics.has(f)) addFar(doc, f);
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
console.log(`дальние варианты: ${nearT | 0} → ${farT[0] | 0}, самая даль ${farT[1] | 0} треугольников`);
console.log(`моделей ${need.size}, треугольников ${tris | 0}, ${(a / 1e6).toFixed(1)} → ${(b / 1e6).toFixed(1)} МБ; каталог geo ${(all / 1e6).toFixed(1)} МБ`);
