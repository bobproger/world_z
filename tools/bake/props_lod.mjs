// Упрощение предметов по кускам: node props_lod.mjs <.cache/v3> <props|cars> — свет и рисунок входят в ошибку, поэтому тень от листвы не расплывается.
import { readFileSync, writeFileSync } from 'node:fs';
import { MeshoptSimplifier as S, MeshoptEncoder as E } from 'meshoptimizer';
await S.ready; await E.ready;
const [, , d, name] = process.argv, F = 20;
const ab = (f) => { const b = readFileSync(f); return b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength); };
const V = new Float32Array(ab(`${d}/lod_${name}.v`)), I = new Uint32Array(ab(`${d}/lod_${name}.i`)), C = JSON.parse(readFileSync(`${d}/lod_${name}.json`));
const LODS = name === 'cars' ? [0.0012, 0.008, 0.028, 0.08] : [0.003, 0.012, 0.035, 0.09];
const cb = Math.cbrt, cl = (x, a, b) => Math.min(b, Math.max(a, x));
const vb = [], ib = [], meta = []; let nv = 0, ni = 0; const tri = LODS.map(() => 0);
for (const [id, first, count] of C) {
  // Вершины куска: одинаковые сливаются, остальные остаются швами.
  const map = new Map(), local = [], idx = new Uint32Array(count * 3);
  for (let k = 0; k < count * 3; k++) {
    const s = I[first * 3 + k] * F; let h = '';
    for (let j = 0; j < 12; j++) h += Math.round(V[s + j] * (j < 3 ? 4000 : j < 6 ? 40 : j < 8 ? 800 : 120)) + ',';
    h += V[s + 12]; let q = map.get(h);
    if (q === undefined) { q = local.length; map.set(h, q); local.push(s); }
    idx[k] = q;
  }
  const n = local.length, P = new Float32Array(n * 3), A = new Float32Array(n * 11); let lo = [1e9, 1e9, 1e9], hi = [-1e9, -1e9, -1e9];
  for (let v = 0; v < n; v++) for (let j = 0; j < 3; j++) { const x = V[local[v] + j]; P[v * 3 + j] = x; lo[j] = Math.min(lo[j], x); hi[j] = Math.max(hi[j], x); }
  const ext = Math.max(hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]);
  for (let v = 0; v < n; v++) { const s = local[v]; for (let j = 0; j < 3; j++) { A[v * 11 + j] = V[s + 3 + j]; A[v * 11 + 3 + j] = cb(V[s + 16 + j] / 4); A[v * 11 + 8 + j] = Math.sqrt(V[s + 8 + j]); } A[v * 11 + 6] = V[s + 6]; A[v * 11 + 7] = V[s + 7]; }
  const w = [.4, .4, .4, .5, .5, .5, name === 'cars' ? .8 : .10, name === 'cars' ? .8 : .10, .04, .04, .04].map((x) => x / ext);
  const lods = []; let src = idx;
  LODS.forEach((e, l) => {
    const flags = l ? ['ErrorAbsolute', 'Prune', 'Permissive'] : ['ErrorAbsolute'];
    let r = S.simplifyWithAttributes(l ? src : idx, P, 3, A, 11, w.map((x, k) => x * (k < 3 ? [1, .3, .06, .03][l] : k < 6 ? [1, .4, .17, .11][l] : l > 1 ? .7 : 1)), null, 0, e, flags)[0];
    if (l && r.length > src.length * .97) r = src;
    lods.push(r); src = r; tri[l] += r.length / 3;
  });
  // Порядок вершин — по первому использованию, общий для всех уровней.
  const all = new Uint32Array(lods.reduce((a, b) => a + b.length, 0)); let o = 0; const at = lods.map((r) => { const s = o; all.set(r, s); o += r.length; return [s, r.length]; });
  const used = new Map(), rel = new Uint32Array(all.length); all.forEach((q, k) => { let u = used.get(q); if (u === undefined) { u = used.size; used.set(q, u); } rel[k] = u; });
  // Целая часть uv у каждого связного куска убирается: остаётся небольшое число, которое точно ложится в 16 бит.
  const m = used.size, par = new Int32Array(m).map((_, i) => i), find = (x) => { while (par[x] !== x) x = par[x] = par[par[x]]; return x; };
  for (let k = 0; k < rel.length; k += 3) { const a = find(rel[k]), b = find(rel[k + 1]), c = find(rel[k + 2]); par[b] = a; par[find(c)] = a; }
  const inv = [...used.keys()], mu = new Map();
  inv.forEach((q, u) => { const r = find(u), s = local[q], t = mu.get(r) ?? [1e9, 1e9]; t[0] = Math.min(t[0], V[s + 6]); t[1] = Math.min(t[1], V[s + 7]); mu.set(r, t); });
  const buf = new ArrayBuffer(m * 24), D = new DataView(buf), org = lo.map((x) => Math.floor(x * 4) / 4 - .25);
  inv.forEach((q, u) => {
    const s = local[q], b = u * 24, t = mu.get(find(u));
    for (let j = 0; j < 3; j++) D.setUint16(b + j * 2, cl(Math.round((V[s + j] - org[j]) * 3000), 0, 65535), true);
    D.setUint16(b + 6, V[s + 12], true);
    let [x, y, z] = [V[s + 3], V[s + 4], V[s + 5]]; const l = Math.abs(x) + Math.abs(y) + Math.abs(z); x /= l; y /= l; if (z < 0) [x, y] = [(1 - Math.abs(y)) * (x < 0 ? -1 : 1), (1 - Math.abs(x)) * (y < 0 ? -1 : 1)];
    D.setInt8(b + 8, Math.round(x * 127)); D.setInt8(b + 9, Math.round(y * 127)); D.setInt8(b + 10, Math.round(V[s + 13] * 127)); D.setInt8(b + 11, Math.round(cl(V[s + 19], 0, 1) * 127));
    for (let j = 0; j < 2; j++) D.setInt16(b + 12 + j * 2, cl(Math.round((V[s + 6 + j] - Math.floor(t[j])) * 2048), -32768, 32767), true);
    for (let j = 0; j < 4; j++) D.setUint8(b + 16 + j, Math.round(cl(j < 3 ? Math.sqrt(V[s + 8 + j]) : V[s + 11], 0, 1) * 255));
    for (let j = 0; j < 4; j++) D.setUint8(b + 20 + j, j < 3 ? Math.round(cl(cb(V[s + 16 + j] / 4), 0, 1) * 255) : 255);
  });
  E.optimizeVertexCache?.(rel);
  const out = rel.map((x) => x + nv);
  meta.push({ id, box: [...lo, ...hi].map((x) => +x.toFixed(2)), o: org, lod: at.map(([s, c]) => [ni + s, c]) });
  vb.push(Buffer.from(buf)); ib.push(Buffer.from(out.buffer, out.byteOffset, out.byteLength)); nv += m; ni += out.length;
}
writeFileSync(`${d}/out/${name}.bin`, Buffer.concat([...vb, ...ib]));
writeFileSync(`${d}/out/${name}.json`, JSON.stringify({ verts: nv, indices: ni, chunks: meta }));
console.log(name, 'кусков', meta.length, 'вершин', nv, 'треугольников по уровням', tri.join(' / '), ((nv * 24 + ni * 4) / 1e6).toFixed(1) + ' МБ');
