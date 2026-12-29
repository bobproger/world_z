// Распаковывает оптимизированные GLB в простые массивы для запекания: unpack.mjs <каталог geo> <куда>
// Рядом с каждым .bin лежит .json: узел, материал, число вершин и смещения (float32: позиция 3, нормаль 3, uv 2, uv1 2, paint 4, tint 4; uint32: индексы).
import { NodeIO } from '@gltf-transform/core';
import { EXTMeshoptCompression, KHRMeshQuantization } from '@gltf-transform/extensions';
import { MeshoptDecoder, MeshoptEncoder } from 'meshoptimizer';
import { mkdirSync, readdirSync, writeFileSync } from 'node:fs';
const [, , src, dst] = process.argv;
await MeshoptDecoder.ready; await MeshoptEncoder.ready;
const io = new NodeIO().registerExtensions([EXTMeshoptCompression, KHRMeshQuantization]).registerDependencies({ 'meshopt.decoder': MeshoptDecoder, 'meshopt.encoder': MeshoptEncoder });
mkdirSync(dst, { recursive: true });
const SEM = [['POSITION', 3], ['NORMAL', 3], ['TEXCOORD_0', 2], ['TEXCOORD_1', 2], ['_PAINT', 4], ['_TINT', 4]];
for (const f of readdirSync(src).filter((n) => n.endsWith('.glb'))) {
  const doc = await io.read(`${src}/${f}`), parts = [], chunks = []; let off = 0;
  for (const n of doc.getRoot().listNodes()) for (const p of n.getMesh()?.listPrimitives() ?? []) {
    const cnt = p.getAttribute('POSITION').getCount(), e = { node: n.getName(), mat: p.getMaterial()?.getName() ?? '', verts: cnt, off: {} }, v = [];
    for (const [s, k] of SEM) {
      const a = p.getAttribute(s); if (!a) continue;
      const o = new Float32Array(cnt * k);
      for (let i = 0; i < cnt; i++) { a.getElement(i, v); for (let c = 0; c < k; c++) o[i * k + c] = v[c] ?? 1; }
      e.off[s] = off; off += o.byteLength; chunks.push(Buffer.from(o.buffer));
    }
    const I = new Uint32Array(p.getIndices().getArray()); e.off.I = off; e.indices = I.length; off += I.byteLength; chunks.push(Buffer.from(I.buffer));
    parts.push(e);
  }
  writeFileSync(`${dst}/${f.replace('.glb', '.bin')}`, Buffer.concat(chunks)); writeFileSync(`${dst}/${f.replace('.glb', '.json')}`, JSON.stringify(parts));
}
