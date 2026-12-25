// 3D-модели подарков GiftLaces из простых фигур. Рендерятся в /public/art скриптом render.mjs.
import * as THREE from 'three';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';

const V = (x, y, z = 0) => new THREE.Vector3(x, y, z);
const M = (color, o = {}) => new THREE.MeshPhysicalMaterial({ color, roughness: 0.3, clearcoat: 1, clearcoatRoughness: 0.12, ...o });
const gold = (o) => M(0xffbe2a, { metalness: 0.5, roughness: 0.26, emissive: 0xc86a00, emissiveIntensity: 0.28, ...o });
const glass = (c, opacity = 0.35) => M(c, { transparent: true, opacity, roughness: 0.05, depthWrite: false });
const flat = (c, o) => M(c, { flatShading: true, roughness: 0.08, ...o });

function add(parent, geo, mat, p = [0, 0, 0], r = [0, 0, 0], s = 1) {
  const m = new THREE.Mesh(geo, mat);
  m.position.set(...p); m.rotation.set(...r);
  Array.isArray(s) ? m.scale.set(...s) : m.scale.setScalar(s);
  parent.add(m);
  return m;
}
const G = (parent, p = [0, 0, 0], r = [0, 0, 0], s = 1) => {
  const g = new THREE.Group(); g.position.set(...p); g.rotation.set(...r); g.scale.setScalar(s); parent?.add(g); return g;
};
const ball = (g, r, m, p, s) => add(g, new THREE.SphereGeometry(r, 48, 32), m, p, undefined, s);
const cyl = (g, a, b, h, m, p, r) => add(g, new THREE.CylinderGeometry(a, b, h, 48), m, p, r);
const box = (g, w, h, d, m, p, r, rad = 0.12) => add(g, new RoundedBoxGeometry(w, h, d, 6, rad), m, p, r);
const torus = (g, R, r, m, p, rot, s) => add(g, new THREE.TorusGeometry(R, r, 24, 72), m, p, rot, s);
const lathe = (g, pts, m, p, r, seg = 64) => {
  const curve = new THREE.SplineCurve(pts.map(([x, y]) => new THREE.Vector2(x, y)));
  return add(g, new THREE.LatheGeometry(seg > 12 ? curve.getPoints(60) : pts.map(([x, y]) => new THREE.Vector2(x, y)), seg), m, p, r);
};
const tube = (g, pts, r, m, closed = false) => add(g, new THREE.TubeGeometry(new THREE.CatmullRomCurve3(pts.map((p) => V(...p)), closed), 80, r, 14, closed), m);
const ext = (g, shape, depth, m, p, r, s, bevel = 0.08) => {
  const geo = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: true, bevelSize: bevel, bevelThickness: bevel, bevelSegments: 8, curveSegments: 40 });
  geo.translate(0, 0, -depth / 2);
  return add(g, geo, m, p, r, s);
};
function heartShape(k = 1) {
  const s = new THREE.Shape();
  s.moveTo(0, -0.95 * k);
  s.bezierCurveTo(-0.35 * k, -0.6 * k, -1.1 * k, -0.15 * k, -1.05 * k, 0.4 * k);
  s.bezierCurveTo(-1 * k, 0.95 * k, -0.25 * k, 1 * k, 0, 0.5 * k);
  s.bezierCurveTo(0.25 * k, 1 * k, 1 * k, 0.95 * k, 1.05 * k, 0.4 * k);
  s.bezierCurveTo(1.1 * k, -0.15 * k, 0.35 * k, -0.6 * k, 0, -0.95 * k);
  return s;
}
function starShape(R, r, n = 5) {
  const s = new THREE.Shape();
  for (let i = 0; i <= n * 2; i++) {
    const a = (i / (n * 2)) * Math.PI * 2 + Math.PI / 2, q = i % 2 ? r : R;
    s[i ? 'lineTo' : 'moveTo'](Math.cos(a) * q, Math.sin(a) * q);
  }
  return s;
}
function canvasTex(draw, w = 512, h = 512) {
  const c = document.createElement('canvas'); c.width = w; c.height = h; draw(c.getContext('2d'), w, h);
  const t = new THREE.CanvasTexture(c); t.colorSpace = THREE.SRGBColorSpace; t.wrapS = t.wrapT = THREE.RepeatWrapping; return t;
}
// Бант: фирменный элемент GiftLaces.
function bow(parent, m, p, r, s) {
  const g = G(parent, p, r, s);
  for (const side of [-1, 1]) {
    const o = new THREE.Shape();
    o.moveTo(0, 0); o.bezierCurveTo(0.35, 0.75, 1.35, 0.95, 1.4, 0.2); o.bezierCurveTo(1.4, -0.5, 0.4, -0.45, 0, 0);
    const h = new THREE.Path();
    h.moveTo(0.42, 0.13); h.bezierCurveTo(0.6, 0.5, 1.12, 0.6, 1.14, 0.2); h.bezierCurveTo(1.14, -0.18, 0.65, -0.16, 0.42, 0.13);
    o.holes.push(h);
    ext(g, o, 0.42, m, [side * 0.08, 0, 0], [0, side < 0 ? Math.PI : 0, 0], 1, 0.06);
    const t = new THREE.Shape();
    t.moveTo(0, 0); t.bezierCurveTo(0.2, -0.4, 0.5, -0.6, 0.62, -1.15); t.lineTo(0.85, -0.98); t.lineTo(1.08, -1.05);
    t.bezierCurveTo(0.95, -0.5, 0.6, -0.15, 0.25, 0.05);
    ext(g, t, 0.14, m, [0, -0.05, -0.08], [0, side < 0 ? Math.PI : 0, 0], 1, 0.04);
  }
  box(g, 0.44, 0.44, 0.56, m, [0, 0.03, 0.02], undefined, 0.17);
  return g;
}
const gem = (parent, m, p, r, s) => lathe(G(parent, p, r, s), [[0, -1], [1, 0.25], [0.72, 0.62], [0, 0.62]], m, undefined, undefined, 8);

function hareHead(g) {
  const fur = M(0xfff4e6, { roughness: 0.55, clearcoat: 0.3 }), pink = M(0xff9ab8), dark = M(0x1d1a33, { roughness: 0.1 }), white = M(0xffffff);
  ball(g, 0.95, fur, [0, 0, 0], [1.05, 0.95, 0.95]);
  for (const s of [-1, 1]) {
    const e = G(g, [s * 0.42, 0.75, 0], [0, 0, -s * 0.2]);
    ball(e, 0.3, fur, [0, 0.62, 0], [0.9, 2.5, 0.6]); ball(e, 0.2, pink, [0, 0.62, 0.11], [0.8, 2.8, 0.5]);
    ball(g, 0.17, dark, [s * 0.36, 0.12, 0.85], [1, 1.25, 0.6]); ball(g, 0.055, white, [s * 0.36 + 0.05, 0.21, 0.95]);
    ball(g, 0.27, white, [s * 0.18, -0.26, 0.82], [1, 0.8, 0.6]); ball(g, 0.15, pink, [s * 0.66, -0.16, 0.7], [1, 0.7, 0.4]);
  }
  ball(g, 0.1, pink, [0, -0.1, 1.02], [1.2, 0.85, 0.7]);
  box(g, 0.2, 0.2, 0.08, white, [0, -0.47, 0.88], undefined, 0.03);
  bow(g, M(0x8a4dff), [0.5, 0.86, 0.42], [0, 0.2, -0.35], 0.42);
}
function hareBody(g) {
  const fur = M(0xfff4e6, { roughness: 0.55, clearcoat: 0.3 });
  hareHead(G(g, [0, 0.62, 0.05], undefined, 0.78));
  ball(g, 0.62, fur, [0, -0.6, 0], [1, 1.1, 0.9]); ball(g, 0.38, M(0xffffff, { roughness: 0.6 }), [0, -0.58, 0.32], [1, 1.2, 0.7]);
  for (const s of [-1, 1]) {
    ball(g, 0.2, fur, [s * 0.6, -0.42, 0.2], [0.8, 1.5, 0.8]);
    ball(g, 0.28, M(0x6b5cff), [s * 0.34, -1.22, 0.22], [0.95, 0.65, 1.4]); ball(g, 0.1, M(0xffffff), [s * 0.34, -1.09, 0.42], [1.6, 0.5, 0.5]);
  }
  torus(g, 0.42, 0.13, M(0xffb020), [0, -0.1, 0.03], [Math.PI / 2, 0, 0]);
}
function rocketShip(g) {
  const white = M(0xf4f2ff), vio = M(0x7a4dff), gd = gold();
  lathe(g, [[0.36, -1.15], [0.62, -0.5], [0.66, 0.2], [0.45, 0.95], [0.02, 1.6]], white);
  lathe(g, [[0.47, 0.92], [0.27, 1.3], [0.02, 1.63]], vio);
  torus(g, 0.3, 0.09, gd, [0, 0.35, 0.58], [-0.1, 0, 0]); ball(g, 0.28, M(0x3ec7ff, { roughness: 0.05 }), [0, 0.35, 0.53], [1, 1, 0.45]);
  for (let i = 0; i < 3; i++) {
    const f = new THREE.Shape(); f.moveTo(0, 0.55); f.bezierCurveTo(0.55, 0.3, 0.7, -0.2, 0.62, -0.75); f.bezierCurveTo(0.4, -0.4, 0.2, -0.35, 0, -0.35);
    ext(G(g, [0, -0.45, 0], [0, (i * Math.PI * 2) / 3 + Math.PI / 6 + Math.PI, 0]), f, 0.1, vio, [0.52, 0, 0], undefined, 1, 0.05);
  }
  torus(g, 0.4, 0.1, gd, [0, -1.13, 0], [Math.PI / 2, 0, 0]);
  lathe(g, [[0.32, -1.2], [0.36, -1.5], [0.18, -1.95], [0.01, -2.35]], M(0xff8a1f, { emissive: 0xff6a00, emissiveIntensity: 0.8 }));
  lathe(g, [[0.2, -1.2], [0.22, -1.45], [0.1, -1.75], [0.01, -2]], M(0xfff0a0, { emissive: 0xffe060, emissiveIntensity: 0.9 }), [0, 0, 0.16]);
}

export const MODELS = {
  candy(g) {
    const tex = canvasTex((c, w, h) => { c.fillStyle = '#ff4f93'; c.fillRect(0, 0, w, h); c.fillStyle = '#ffe3ef'; for (let i = 0; i < 6; i++) c.fillRect((i * w) / 6, 0, w / 12, h); });
    const q = G(g, [0, 0, 0], [0.2, -0.25, 0.55]);
    add(q, new THREE.SphereGeometry(0.85, 48, 32), M(0xffffff, { map: tex }), undefined, [0, 0, Math.PI / 2]);
    for (const s of [-1, 1]) for (let i = 0; i < 7; i++) {
      const a = (i / 7) * Math.PI * 2;
      add(q, new THREE.ConeGeometry(0.24, 0.85, 20), M(i % 2 ? 0xff4f93 : 0xffc2da), [s * 1.12, Math.cos(a) * 0.24, Math.sin(a) * 0.24], [0, 0, s * (Math.PI / 2) + Math.cos(a) * s * 0.35], 1);
    }
  },
  cookie(g) {
    const q = G(g, undefined, [1.15, 0, 0.15]);
    lathe(q, [[0.01, 0.26], [0.9, 0.25], [1.22, 0.05], [1.12, -0.22], [0.01, -0.26]], M(0xe39a4b, { roughness: 0.75, clearcoat: 0.2 }));
    for (let i = 0; i < 13; i++) { const a = i * 2.4, r = 0.28 * Math.sqrt(i) * 1.02; ball(q, 0.15 + (i % 3) * 0.03, M(0x4a2413), [Math.cos(a) * r, 0.24, Math.sin(a) * r], [1, 0.6, 1]); }
  },
  clover(g) {
    const q = G(g, [0, 0.15, 0], [-0.1, 0.3, 0.12]);
    for (let i = 0; i < 4; i++) { const a = (i * Math.PI) / 2 + Math.PI / 4; ext(q, heartShape(0.6), 0.16, M(i % 2 ? 0x2fc05e : 0x3ad873), [Math.cos(a) * 0.68, Math.sin(a) * 0.68, 0], [0.12, 0, a - Math.PI / 2], 1, 0.12); }
    tube(q, [[0, 0, -0.05], [0.1, -0.7, -0.1], [0.4, -1.5, 0]], 0.08, M(0x229a48)); ball(q, 0.14, gold(), [0, 0, 0.2]);
  },
  mushroom(g) {
    lathe(g, [[0.01, -1.3], [0.5, -1.25], [0.42, -0.6], [0.34, 0.1]], M(0xfff0db, { roughness: 0.6 }));
    lathe(g, [[0.3, -0.05], [1.15, -0.12], [1.28, 0.1], [0.95, 0.85], [0.01, 1.2]], M(0xf0333f));
    [[0, 1.02, 0.52, 0.24], [0.75, 0.55, 0.72, 0.2], [-0.72, 0.62, 0.7, 0.23], [0.05, 0.3, 1.18, 0.19], [-0.95, 0.12, 0.78, 0.14], [1.08, 0.12, 0.5, 0.13]].forEach(([x, y, z, r]) => ball(g, r, M(0xffffff), [x, y, z], [1, 1, 0.55]));
    torus(g, 0.42, 0.07, M(0xffe0b8), [0, -0.32, 0], [Math.PI / 2, 0, 0]);
  },
  balloon(g) {
    ball(g, 1, M(0x5b7cff, { roughness: 0.12 }), [0, 0.45, 0], [1, 1.17, 1]); add(g, new THREE.ConeGeometry(0.16, 0.2, 24), M(0x4059d8), [0, -0.8, 0]);
    tube(g, [[0, -0.88, 0], [0.14, -1.15, 0], [-0.12, -1.45, 0], [0.08, -1.8, 0]], 0.03, M(0xffffff)); bow(g, gold(), [0, -0.92, 0.12], undefined, 0.36);
  },
  donut(g) {
    const q = G(g, undefined, [-0.55, 0.15, 0]);
    torus(q, 0.82, 0.46, M(0xe9a55a, { roughness: 0.6, clearcoat: 0.3 })); torus(q, 0.82, 0.45, M(0xff5fa8), [0, 0, 0.09], undefined, [1.01, 1.01, 0.96]);
    const cs = [0xffe14d, 0x59e0ff, 0xffffff, 0x8d5bff];
    for (let i = 0; i < 34; i++) { const a = i * 2.399, r = 0.82 + Math.sin(i * 1.7) * 0.24; add(q, new THREE.CapsuleGeometry(0.035, 0.12, 6, 10), M(cs[i % 4]), [Math.cos(a) * r, Math.sin(a) * r, 0.08 + Math.sqrt(0.2 - (r - 0.82) ** 2)], [0, 0, i]); }
  },
  lollipop(g) {
    const tex = canvasTex((c, w) => { c.fillStyle = '#ff6a3d'; c.fillRect(0, 0, w, w); c.lineWidth = 36; c.strokeStyle = '#ffe9b0'; c.beginPath(); for (let a = 0; a < 26; a += 0.05) c.lineTo(w / 2 + Math.cos(a) * a * 10, w / 2 + Math.sin(a) * a * 10); c.stroke(); });
    const q = G(g, [0, 0.4, 0], [0, -0.3, 0.2]); cyl(q, 0.075, 0.075, 2.2, M(0xffffff), [0, -1.5, 0]);
    const d = new THREE.CylinderGeometry(0.98, 0.98, 0.3, 64); add(q, d, [M(0xff6a3d), M(0xffffff, { map: tex }), M(0xffffff, { map: tex })], undefined, [Math.PI / 2, 0, 0]); torus(q, 0.98, 0.15, M(0xff6a3d));
    bow(q, M(0x7a4dff), [0, -1.12, 0.14], undefined, 0.42);
  },
  bell(g) {
    const q = G(g, [0, -0.1, 0], [0.1, 0, 0.16]); ball(q, 0.24, gold({ color: 0xd98000 }), [0, -1.02, 0]);
    lathe(q, [[1.08, -0.92], [1.12, -0.8], [0.82, -0.5], [0.72, 0.2], [0.42, 0.72], [0.01, 0.84]], gold({ side: THREE.DoubleSide })); torus(q, 1.05, 0.08, gold(), [0, -0.86, 0], [Math.PI / 2, 0, 0]);
    bow(q, M(0xf0333f), [0, 0.92, 0.2], undefined, 0.68);
  },
  cupcake(g) {
    const n = 22; for (let i = 0; i < n; i++) { const a = (i / n) * Math.PI * 2; cyl(g, 0.15, 0.115, 1, M(i % 2 ? 0x6b5cff : 0x9b8cff), [Math.cos(a) * 0.78, -0.8, Math.sin(a) * 0.78], [Math.sin(a) * 0.2, 0, -Math.cos(a) * 0.2]); }
    cyl(g, 0.85, 0.65, 0.95, M(0x5546d8), [0, -0.8, 0]);
    [[0.78, 0.33, -0.12], [0.6, 0.31, 0.25], [0.38, 0.28, 0.58], [0.15, 0.24, 0.86]].forEach(([R, r, y], i) => torus(g, R, r, M(i % 2 ? 0xffd3e6 : 0xffb5d5), [0, y, 0], [Math.PI / 2 + 0.06, 0.05, 0])); cyl(g, 0.6, 0.8, 0.8, M(0xffc2dc), [0, 0.1, 0]);
    ball(g, 0.27, M(0xf0243f, { roughness: 0.1 }), [0, 1.2, 0]); tube(g, [[0, 1.4, 0], [0.08, 1.58, 0], [0.24, 1.7, 0]], 0.03, M(0x3a8a3f));
  },
  cherry(g) {
    const red = M(0xe3142f, { roughness: 0.08 }); ball(g, 0.68, red, [-0.68, -0.72, 0.1]); ball(g, 0.64, red, [0.66, -0.92, 0]);
    tube(g, [[-0.66, -0.15, 0.1], [-0.42, 0.55, 0], [0.18, 1.2, 0]], 0.055, M(0x4a9a3a)); tube(g, [[0.64, -0.4, 0], [0.58, 0.4, 0], [0.18, 1.2, 0]], 0.055, M(0x4a9a3a));
    const l = new THREE.Shape(); l.moveTo(0, 0); l.bezierCurveTo(0.3, 0.45, 0.9, 0.5, 1.2, 0.1); l.bezierCurveTo(0.85, -0.25, 0.35, -0.25, 0, 0); ext(g, l, 0.05, M(0x3ad05f), [0.16, 1.14, 0], [0.2, 0.2, 0.1], 0.95, 0.05);
  },
  snowglobe(g) {
    lathe(g, [[0.01, -1.4], [0.98, -1.38], [0.88, -0.98], [0.78, -0.78]], M(0x7a4dff)); torus(g, 0.84, 0.08, gold(), [0, -0.86, 0], [Math.PI / 2, 0, 0]);
    ball(g, 0.78, M(0xffffff, { roughness: 0.7 }), [0, -0.52, 0], [1, 0.32, 1]);
    [[0.5, 0.62, -0.18], [0.38, 0.55, 0.17], [0.26, 0.45, 0.47]].forEach(([r, h, y]) => add(g, new THREE.ConeGeometry(r, h, 32), M(0x25b565), [0, y, 0])); ext(g, starShape(0.14, 0.06), 0.03, gold(), [0, 0.76, 0], undefined, 1, 0.02);
    for (let i = 0; i < 26; i++) { const a = i * 2.4, r = 0.35 + (i % 5) * 0.12; ball(g, 0.035, M(0xffffff), [Math.cos(a) * r, -0.3 + ((i * 37) % 100) / 72, Math.sin(a) * r]); }
    ball(g, 1.05, glass(0xbfe6ff, 0.28), [0, 0.12, 0]);
  },
  giftbox(g) {
    const q = G(g, [0, -0.35, 0], [0.32, -0.6, 0]), b = M(0x6b4dff), r = M(0xffc22e);
    box(q, 1.7, 1.25, 1.7, b, [0, -0.3, 0]); box(q, 1.9, 0.46, 1.9, M(0x8a6bff), [0, 0.46, 0]);
    box(q, 0.36, 1.28, 1.74, r, [0, -0.3, 0], undefined, 0.05); box(q, 1.74, 1.28, 0.36, r, [0, -0.3, 0], undefined, 0.05); box(q, 0.38, 0.5, 1.95, r, [0, 0.46, 0], undefined, 0.05); box(q, 1.95, 0.5, 0.38, r, [0, 0.46, 0], undefined, 0.05);
    bow(q, r, [0, 0.95, 0], [0, 0.6, 0], 0.78);
  },
  lantern(g) {
    const d = M(0x3b2f7a, { metalness: 0.4 }); ball(g, 0.4, M(0xffd76a, { emissive: 0xffa21a, emissiveIntensity: 1.4 }), [0, -0.15, 0], [0.75, 1.3, 0.75]); cyl(g, 0.68, 0.76, 1.35, glass(0xffe6a0, 0.32), [0, -0.15, 0]);
    lathe(g, [[0.01, -1.3], [0.98, -1.28], [0.9, -1.0], [0.72, -0.84]], d); lathe(g, [[0.86, 0.52], [0.82, 0.68], [0.45, 0.95], [0.01, 1.12]], d);
    for (let i = 0; i < 4; i++) { const a = (i * Math.PI) / 2 + 0.6; cyl(g, 0.055, 0.055, 1.4, gold(), [Math.cos(a) * 0.76, -0.15, Math.sin(a) * 0.76]); }
    torus(g, 0.34, 0.06, gold(), [0, 1.35, 0]); torus(g, 0.84, 0.06, gold(), [0, 0.55, 0], [Math.PI / 2, 0, 0]);
  },
  potion(g) {
    const q = G(g, undefined, [0.05, 0, 0.14]); ball(q, 0.86, M(0xc53dff, { emissive: 0x7a10c0, emissiveIntensity: 0.5, roughness: 0.1 }), [0, -0.5, 0], [1, 0.88, 1]);
    lathe(q, [[0.01, -1.42], [0.62, -1.36], [1.02, -0.62], [0.72, 0.08], [0.33, 0.42], [0.31, 0.95], [0.42, 1.02]], glass(0xe6c8ff, 0.33));
    cyl(q, 0.27, 0.24, 0.5, M(0xc98a4b, { roughness: 0.8 }), [0, 1.18, 0]); torus(q, 0.36, 0.08, gold(), [0, 0.46, 0], [Math.PI / 2, 0, 0]);
    [[0.3, -0.25, 0.75, 0.1], [-0.25, -0.05, 0.62, 0.07], [0.1, -0.7, 0.86, 0.06], [-0.4, -0.55, 0.78, 0.09]].forEach(([x, y, z, r]) => ball(q, r, M(0xffd9ff), [x, y, z])); bow(q, gold(), [0, 0.36, 0.38], undefined, 0.34);
  },
  heart(g) {
    const q = G(g, undefined, [0, -0.3, 0.08]); ext(q, heartShape(1.05), 0.34, M(0xff2e63, { roughness: 0.12 }), [0, 0, 0], undefined, 1, 0.26);
    bow(q, gold(), [0, 0.42, 0.58], [-0.1, 0, 0], 0.68);
  },
  dice(g) {
    const q = G(g, undefined, [0.55, -0.7, 0.1]); box(q, 1.75, 1.75, 1.75, M(0xf0333f, { roughness: 0.12 }), undefined, undefined, 0.3); const w = M(0xffffff);
    const pip = (x, y, f) => { const p = [[x, y, 0.88], [0.88, y, -x], [x, 0.88, -y]][f]; ball(q, 0.17, w, p, [[1, 1, 0.25], [0.25, 1, 1], [1, 0.25, 1]][f]); };
    [[-0.45, -0.45], [0.45, 0.45], [-0.45, 0.45], [0.45, -0.45], [0, 0]].forEach(([x, y]) => pip(x, y, 0)); [[-0.42, -0.42], [0, 0], [0.42, 0.42]].forEach(([x, y]) => pip(x, y, 1)); [[-0.42, 0.45], [-0.42, 0], [-0.42, -0.45], [0.42, 0.45], [0.42, 0], [0.42, -0.45]].forEach(([x, y]) => pip(x, y, 2));
  },
  snowman(g) {
    const s = M(0xf6fbff, { roughness: 0.6, clearcoat: 0.4 }), k = M(0x1f1c38); ball(g, 0.9, s, [0, -0.75, 0], [1, 0.92, 1]); ball(g, 0.63, s, [0, 0.38, 0]);
    for (const x of [-1, 1]) { ball(g, 0.08, k, [x * 0.21, 0.52, 0.57]); tube(g, [[x * 0.78, -0.4, 0], [x * 1.15, -0.1, 0.1], [x * 1.42, 0.3, 0.1]], 0.05, M(0x7a4a26)); }
    add(g, new THREE.ConeGeometry(0.1, 0.52, 20), M(0xff8a1f), [0, 0.36, 0.82], [Math.PI / 2, 0, 0]); torus(g, 0.54, 0.15, M(0x7a4dff), [0, -0.08, 0], [Math.PI / 2, 0, 0]); box(g, 0.26, 0.72, 0.13, M(0x7a4dff), [0.35, -0.45, 0.72], [-0.12, 0.3, 0.1], 0.06);
    cyl(g, 0.78, 0.78, 0.08, k, [0, 0.88, 0], [0, 0, -0.08]); cyl(g, 0.48, 0.5, 0.65, k, [0.03, 1.2, 0], [0, 0, -0.08]); cyl(g, 0.515, 0.525, 0.16, gold(), [0.01, 1, 0], [0, 0, -0.08]); [-0.5, -0.85].forEach((y) => ball(g, 0.09, k, [0, y, 0.86]));
  },
  crystal(g) {
    const spire = (x, y, z, h, r, tilt, c) => { const q = G(g, [x, y, z], [0, 0.4, tilt]), m = flat(c, { emissive: c, emissiveIntensity: 0.22 }); add(q, new THREE.CylinderGeometry(r, r * 0.78, h, 6), m, [0, h / 2, 0]); add(q, new THREE.ConeGeometry(r, r * 1.5, 6), m, [0, h + r * 0.75, 0]); };
    spire(0, -1.2, 0, 1.6, 0.52, 0, 0xa04dff); spire(-0.45, -1.15, 0.2, 0.95, 0.36, 0.45, 0x7a6bff); spire(0.45, -1.15, 0.22, 1.05, 0.38, -0.42, 0xd05bff); spire(-0.25, -1.1, 0.55, 0.45, 0.26, 0.25, 0xe39aff); spire(0.8, -1.1, -0.1, 0.55, 0.26, -0.85, 0x7a4dff); spire(-0.85, -1.1, -0.1, 0.45, 0.24, 0.9, 0xb47aff);
  },
  planet(g) {
    const tex = canvasTex((c, w, h) => { ['#ff9a4d', '#ffb870', '#ff7a55', '#ffd08a', '#f0604d', '#ffb060', '#ff8a4d', '#ffc880'].forEach((x, i) => { c.fillStyle = x; c.fillRect(0, (i * h) / 8, w, h / 8 + 1); }); });
    const q = G(g, undefined, [0.35, 0, -0.35]); ball(q, 0.98, M(0xffffff, { map: tex, roughness: 0.45 })); add(q, new THREE.TorusGeometry(1.5, 0.2, 24, 96), M(0x9b6bff, { metalness: 0.3 }), undefined, [Math.PI / 2, 0, 0], [1, 1, 0.22]); add(q, new THREE.TorusGeometry(1.82, 0.07, 16, 96), gold(), undefined, [Math.PI / 2, 0, 0], [1, 1, 0.4]);
  },
  key(g) {
    const q = G(g, undefined, [0.1, -0.35, 0.75]), m = gold(); torus(q, 0.56, 0.2, m, [0, 0.95, 0]); gem(q, flat(0xff3d7a), [0, 0.98, 0.02], [0.2, 0.4, 0], 0.34); cyl(q, 0.15, 0.15, 1.9, m, [0, -0.6, 0]); torus(q, 0.2, 0.09, m, [0, 0.2, 0], [Math.PI / 2, 0, 0]);
    box(q, 0.55, 0.22, 0.22, m, [0.34, -1.35, 0], undefined, 0.05); box(q, 0.42, 0.22, 0.22, m, [0.28, -0.98, 0], undefined, 0.05);
  },
  ring(g) { const q = G(g, [0, -0.35, 0], [0.12, 0.45, 0]); torus(q, 0.95, 0.16, gold()); lathe(q, [[0.2, 0.92], [0.34, 1.08], [0.52, 1.32]], gold({ side: THREE.DoubleSide })); gem(q, flat(0x66d9ff, { emissive: 0x1c7fd0, emissiveIntensity: 0.35 }), [0, 1.55, 0], [0, 0.35, 0], 0.66); },
  trophy(g) {
    const m = gold({ side: THREE.DoubleSide }); lathe(g, [[0.12, -0.55], [0.55, -0.25], [0.86, 0.35], [0.95, 1.15]], m); torus(g, 0.95, 0.07, m, [0, 1.15, 0], [Math.PI / 2, 0, 0]); lathe(g, [[0.5, -0.98], [0.2, -0.85], [0.13, -0.5]], m); box(g, 1.25, 0.42, 1.1, M(0x4a2fae), [0, -1.2, 0], undefined, 0.1);
    for (const s of [-1, 1]) tube(g, [[s * 0.9, 0.85, 0], [s * 1.38, 0.8, 0], [s * 1.3, 0.2, 0], [s * 0.7, 0.02, 0]], 0.09, m); ext(g, starShape(0.42, 0.19), 0.06, M(0xffffff), [0, 0.42, 0.9], [-0.18, 0, 0], 1, 0.05); cyl(g, 0.86, 0.86, 0.05, gold({ color: 0xc87400 }), [0, 1.02, 0]);
  },
  hare(g) { hareHead(G(g, [0, -0.45, 0], [0.02, -0.22, 0], 0.95)); },
  runner(g) { const q = G(g, [0, 0.1, 0], [0, 0.35, 0], 0.95); hareBody(q); },
  rocket(g) { rocketShip(G(g, [0.25, 0.25, 0], [0.15, -0.35, -0.75], 0.88)); },
  flyer(g) { const q = G(g, [0.15, -0.1, 0], [0.12, 0, -1.05], 0.92); rocketShip(q); const h = G(g, [-0.18, 0.72, 0.1], [0, 0.55, -0.1], 0.56); hareBody(h); },
  crown(g) {
    const q = G(g, [0, -0.1, 0], [0.28, 0, 0]), m = gold({ side: THREE.DoubleSide }); cyl(q, 1.02, 0.95, 0.42, m, [0, -0.62, 0]); torus(q, 1.02, 0.09, m, [0, -0.42, 0], [Math.PI / 2, 0, 0]); torus(q, 0.96, 0.09, m, [0, -0.84, 0], [Math.PI / 2, 0, 0]); ball(q, 0.92, M(0x7a2fd8, { roughness: 0.7 }), [0, -0.35, 0], [1, 0.75, 1]);
    for (let i = 0; i < 8; i++) { const a = (i / 8) * Math.PI * 2 + Math.PI / 8, x = Math.sin(a), z = Math.cos(a), big = i % 2; add(q, new THREE.ConeGeometry(0.34, big ? 1.25 : 0.95, 4), m, [x * 1.02, big ? 0.12 : -0.02, z * 1.02], [z * 0.12, a, -x * 0.12], [1, 1, 0.4]); ball(q, 0.13, M(big ? 0xff3d7a : 0x4dd2ff), [x * 1.1, big ? 0.8 : 0.5, z * 1.1]); ball(q, 0.13, M(big ? 0x4dd2ff : 0xff3d7a), [x * 1.01, -0.63, z * 1.01]); }
  },
  diamond(g) { gem(g, flat(0x59c8ff, { emissive: 0x1660d8, emissiveIntensity: 0.4 }), [0, 0.2, 0], [0.32, 0.25, 0.06], 1.35); },
  bow(g) { bow(g, gold({ roughness: 0.18 }), [0, 0.15, 0], [0.05, -0.15, 0], 1.12); },
  coin(g) { const q = G(g, undefined, [0.05, -0.35, 0]); cyl(q, 1.3, 1.3, 0.3, gold({ color: 0xffa000 }), undefined, [Math.PI / 2, 0, 0]); torus(q, 1.22, 0.16, gold({ color: 0xffc640 }), [0, 0, 0.1]); bow(q, gold({ color: 0xffe08a, roughness: 0.15 }), [0, 0.12, 0.2], undefined, 0.74); },
  bolt(g) { const s = new THREE.Shape(); [[0.25, 1.3], [-0.75, -0.15], [-0.08, -0.15], [-0.3, -1.3], [0.8, 0.3], [0.1, 0.3]].forEach(([x, y], i) => s[i ? 'lineTo' : 'moveTo'](x, y)); ext(g, s, 0.3, M(0xffd23a, { emissive: 0xff9a00, emissiveIntensity: 0.35 }), undefined, [0, -0.3, 0], 1, 0.14); },
  mine(g) { ball(g, 0.95, M(0x2b2740, { roughness: 0.15 }), [0, -0.2, 0]); cyl(g, 0.28, 0.32, 0.3, M(0x5a5480), [0.45, 0.7, 0], [0, 0, -0.55]); tube(g, [[0.52, 0.8, 0], [0.75, 1.15, 0], [1.1, 1.15, 0]], 0.055, M(0xd8b98a)); ball(g, 0.17, M(0xffd23a, { emissive: 0xff7a00, emissiveIntensity: 1.5 }), [1.15, 1.16, 0]); },
  shield(g) { const s = new THREE.Shape(); s.moveTo(0, 1.2); s.bezierCurveTo(0.4, 1, 0.8, 0.9, 1.1, 0.9); s.bezierCurveTo(1.15, -0.2, 0.8, -0.9, 0, -1.35); s.bezierCurveTo(-0.8, -0.9, -1.15, -0.2, -1.1, 0.9); s.bezierCurveTo(-0.8, 0.9, -0.4, 1, 0, 1.2); const q = G(g, undefined, [0, -0.3, 0]); ext(q, s, 0.2, gold(), undefined, undefined, 1, 0.14); ext(q, s, 0.2, M(0x6b5cff), [0, 0, 0.12], undefined, 0.84, 0.12); tube(q, [[-0.42, -0.05, 0.4], [-0.1, -0.38, 0.42], [0.48, 0.38, 0.4]], 0.11, M(0xffffff)); },
};

let renderer, env;
export function render(name, size = 512) {
  if (!renderer) {
    renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true, preserveDrawingBuffer: true });
    renderer.toneMapping = THREE.NeutralToneMapping; renderer.toneMappingExposure = 0.95;
    env = new THREE.PMREMGenerator(renderer).fromScene(new RoomEnvironment(), 0.03).texture;
  }
  renderer.setSize(size, size);
  const scene = new THREE.Scene(); scene.environment = env; scene.environmentIntensity = 0.6;
  const key = new THREE.DirectionalLight(0xffffff, 1.9); key.position.set(-2.5, 4, 5); scene.add(key);
  const rim = new THREE.DirectionalLight(0x8f7bff, 3); rim.position.set(3, 1.5, -4); scene.add(rim);
  const fill = new THREE.DirectionalLight(0xffd9f0, 0.7); fill.position.set(4, -2, 3); scene.add(fill);
  const g = new THREE.Group(); MODELS[name](g); scene.add(g);
  // Кадрируем по фактическим границам модели на экране.
  const cam = new THREE.PerspectiveCamera(24, 1, 0.1, 50); cam.position.set(0, 0.9, 8); cam.lookAt(0, 0, 0);
  g.updateMatrixWorld(true); cam.updateMatrixWorld(true);
  const lim = { x0: 9, x1: -9, y0: 9, y1: -9 }, v = new THREE.Vector3();
  g.traverse((o) => { if (!o.isMesh) return; const a = o.geometry.attributes.position; for (let i = 0; i < a.count; i += 3) { v.fromBufferAttribute(a, i).applyMatrix4(o.matrixWorld).project(cam); lim.x0 = Math.min(lim.x0, v.x); lim.x1 = Math.max(lim.x1, v.x); lim.y0 = Math.min(lim.y0, v.y); lim.y1 = Math.max(lim.y1, v.y); } });
  const side = (Math.max(lim.x1 - lim.x0, lim.y1 - lim.y0) / 2) * 1.06 * size, cx = ((lim.x0 + lim.x1) / 4 + 0.5) * size, cy = (0.5 - (lim.y0 + lim.y1) / 4) * size;
  cam.setViewOffset(size, size, cx - side / 2, cy - side / 2, side, side); cam.updateProjectionMatrix();
  renderer.render(scene, cam);
  return renderer.domElement.toDataURL('image/webp', 0.9);
}
