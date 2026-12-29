// Трассировка света квартала на Embree. Прямое солнце — с настоящим угловым размером диска, небо — HDRI, отскоки — путями с кэшем освещённости.
//   light probes <scene> <sky> <cfg> <probes>                         — кэш освещённости (две итерации отскоков)
//   light points <scene> <sky> <cfg> <probes> <точки> <итог> <лучей к солнцу> <лучей к небу>
//   light view   <scene> <sky> <cfg> <probes> <итог.ppm> <ш> <в> <x y z yaw pitch fov> <лучей>
// Точка: позиция, нормаль, радиус разброса (float32 ×7). Нормаль (0,0,0) — тонкий лист: свет собирается с обеих сторон.
// Итог: освещённость небом и отскоками RGB и доля видимого солнца (float32 ×4).
#include <embree4/rtcore.h>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>
struct V { float x, y, z; };
static inline V operator+(V a, V b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
static inline V operator-(V a, V b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
static inline V operator*(V a, float s) { return {a.x * s, a.y * s, a.z * s}; }
static inline V operator*(V a, V b) { return {a.x * b.x, a.y * b.y, a.z * b.z}; }
static inline float dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static inline V cross(V a, V b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
static inline V norm(V a) { float l = std::sqrt(dot(a, a)); return l > 1e-20f ? a * (1 / l) : V{0, 1, 0}; }
struct Rng { uint32_t s; Rng(uint32_t a, uint32_t b) { s = a * 747796405u + b * 2891336453u + 1; next(); next(); }
  uint32_t next() { s = s * 747796405u + 2891336453u; uint32_t w = ((s >> ((s >> 28) + 4)) ^ s) * 277803737u; return (w >> 22) ^ w; }
  float f() { return (next() >> 8) * (1.0f / 16777216.0f); } };
struct Mat { V a, t; float pad[2]; };
struct Mesh { std::vector<V> v; std::vector<uint32_t> i; std::vector<uint16_t> m; };
struct Cfg { V sunDir, sunE; float bmin[3], bsize[3]; int32_t dims[3]; int32_t skyW, skyH; };
static std::vector<Mat> mats; static std::vector<Mesh> meshes; static std::vector<uint32_t> instMesh; static std::vector<float> instM;
static RTCScene top; static Cfg C; static std::vector<float> sky, probe, probeW; static V S0, S1;

template <class T> static void rd(FILE *f, T *p, size_t n) { if (fread(p, sizeof(T), n, f) != n) { fprintf(stderr, "файл обрезан\n"); exit(1); } }
static std::vector<char> slurp(const char *n) { FILE *f = fopen(n, "rb"); if (!f) { fprintf(stderr, "нет файла %s\n", n); exit(1); } fseek(f, 0, SEEK_END); long s = ftell(f); rewind(f); std::vector<char> b(s); rd(f, b.data(), s); fclose(f); return b; }
static void load(const char *n, RTCDevice d) {
  FILE *f = fopen(n, "rb"); if (!f) { fprintf(stderr, "нет сцены\n"); exit(1); } uint32_t c; rd(f, &c, 1); mats.resize(c); rd(f, mats.data(), c); rd(f, &c, 1); meshes.resize(c);
  std::vector<RTCScene> sc(c);
  for (uint32_t k = 0; k < c; k++) { uint32_t h[2]; rd(f, h, 2); Mesh &m = meshes[k]; m.v.resize(h[0]); m.i.resize(h[1] * 3); m.m.resize(h[1]); rd(f, m.v.data(), h[0]); rd(f, m.i.data(), h[1] * 3); rd(f, m.m.data(), h[1]);
    RTCGeometry g = rtcNewGeometry(d, RTC_GEOMETRY_TYPE_TRIANGLE); void *vb = rtcSetNewGeometryBuffer(g, RTC_BUFFER_TYPE_VERTEX, 0, RTC_FORMAT_FLOAT3, 12, h[0]); memcpy(vb, m.v.data(), h[0] * 12);
    void *ib = rtcSetNewGeometryBuffer(g, RTC_BUFFER_TYPE_INDEX, 0, RTC_FORMAT_UINT3, 12, h[1]); memcpy(ib, m.i.data(), h[1] * 12); rtcCommitGeometry(g);
    sc[k] = rtcNewScene(d); rtcSetSceneBuildQuality(sc[k], RTC_BUILD_QUALITY_HIGH); rtcAttachGeometry(sc[k], g); rtcReleaseGeometry(g); rtcCommitScene(sc[k]); }
  rd(f, &c, 1); top = rtcNewScene(d); instMesh.resize(c); instM.resize(c * 12);
  for (uint32_t k = 0; k < c; k++) { rd(f, &instMesh[k], 1); rd(f, &instM[k * 12], 12); RTCGeometry g = rtcNewGeometry(d, RTC_GEOMETRY_TYPE_INSTANCE); rtcSetGeometryInstancedScene(g, sc[instMesh[k]]); rtcSetGeometryTransform(g, 0, RTC_FORMAT_FLOAT3X4_ROW_MAJOR, &instM[k * 12]); rtcCommitGeometry(g); rtcAttachGeometryByID(top, g, k); rtcReleaseGeometry(g); }
  rtcCommitScene(top); fclose(f);
}
static inline bool blocked(V o, V d, float tn = 0.0f, float tf = 1e9f) { RTCRay r{}; r.org_x = o.x; r.org_y = o.y; r.org_z = o.z; r.dir_x = d.x; r.dir_y = d.y; r.dir_z = d.z; r.tnear = tn; r.tfar = tf; r.mask = -1; rtcOccluded1(top, &r); return r.tfar < 0; }
struct Hit { bool ok; float t; V p, n; const Mat *m; };
static inline Hit trace(V o, V d) { RTCRayHit q{}; q.ray.org_x = o.x; q.ray.org_y = o.y; q.ray.org_z = o.z; q.ray.dir_x = d.x; q.ray.dir_y = d.y; q.ray.dir_z = d.z; q.ray.tnear = 0; q.ray.tfar = 1e9f; q.ray.mask = -1; q.hit.geomID = q.hit.instID[0] = RTC_INVALID_GEOMETRY_ID; rtcIntersect1(top, &q);
  if (q.hit.geomID == RTC_INVALID_GEOMETRY_ID) return {false, 0, {}, {}, nullptr}; uint32_t k = q.hit.instID[0]; const float *M = &instM[k * 12]; V g{q.hit.Ng_x, q.hit.Ng_y, q.hit.Ng_z};
  V n = norm({M[0] * g.x + M[1] * g.y + M[2] * g.z, M[4] * g.x + M[5] * g.y + M[6] * g.z, M[8] * g.x + M[9] * g.y + M[10] * g.z}); if (dot(n, d) > 0) n = n * -1.0f;
  return {true, q.ray.tfar, o + d * q.ray.tfar, n, &mats[meshes[instMesh[k]].m[q.hit.primID]]}; }
static inline V skyAt(V d) { float u = std::atan2(d.z, d.x) * 0.15915494f + 0.5f, v = std::acos(std::clamp(d.y, -1.0f, 1.0f)) * 0.31830989f; int x = std::min(C.skyW - 1, (int)(u * C.skyW)), y = std::min(C.skyH - 1, (int)(v * C.skyH)); const float *p = &sky[(y * C.skyW + x) * 3]; return {p[0], p[1], p[2]}; }
static void basis(V n, V &a, V &b) { a = std::fabs(n.y) < 0.9f ? norm(cross(n, {0, 1, 0})) : norm(cross(n, {1, 0, 0})); b = cross(n, a); }
static inline V sunRay(Rng &r) { float k = std::sqrt(r.f()) * 0.00465f, a = r.f() * 6.2831853f; return norm(C.sunDir + S0 * (k * std::cos(a)) + S1 * (k * std::sin(a))); }
// Кэш: в каждой ячейке освещённость площадки, смотрящей вверх, и площадки, смотрящей вниз. Ячейки внутри стен пропускаем.
static V cache(V p, V n) { if (probe.empty()) return {0, 0, 0}; p = p + n * 0.45f; float q[3] = {(p.x - C.bmin[0]) / C.bsize[0] * C.dims[0] - 0.5f, (p.y - C.bmin[1]) / C.bsize[1] * C.dims[1] - 0.5f, (p.z - C.bmin[2]) / C.bsize[2] * C.dims[2] - 0.5f}; int i[3]; float f[3];
  for (int k = 0; k < 3; k++) { q[k] = std::clamp(q[k], 0.0f, C.dims[k] - 1.001f); i[k] = (int)q[k]; f[k] = q[k] - i[k]; } V s{0, 0, 0}; float w = 0; float up = n.y * 0.5f + 0.5f; size_t N = (size_t)C.dims[0] * C.dims[1] * C.dims[2];
  for (int c = 0; c < 8; c++) { int x = i[0] + (c & 1), y = i[1] + (c >> 1 & 1), z = i[2] + (c >> 2); size_t j = ((size_t)z * C.dims[1] + y) * C.dims[0] + x; float k = ((c & 1) ? f[0] : 1 - f[0]) * ((c >> 1 & 1) ? f[1] : 1 - f[1]) * ((c >> 2) ? f[2] : 1 - f[2]) * probeW[j] + 1e-6f; const float *a = &probe[j * 3], *b = &probe[(N + j) * 3]; s = s + (V{a[0], a[1], a[2]} * up + V{b[0], b[1], b[2]} * (1 - up)) * k; w += k; }
  return s * (1 / w); }
/** Яркость, приходящая по направлению d. */
static V incoming(V o, V d, Rng &r, float *dist = nullptr) { Hit h = trace(o, d); if (dist) *dist = h.ok ? h.t : 1e9f; if (!h.ok) return d.y > -0.02f ? skyAt({d.x, std::max(d.y, 0.0f), d.z}) : V{0.05f, 0.05f, 0.045f};
  V s = sunRay(r), e = cache(h.p, h.n) * h.m->a; float c = dot(h.n, C.sunDir); bool thin = h.m->t.x + h.m->t.y > 0; V q = h.p + h.n * (thin && c < 0 ? -0.003f : 0.003f);
  if ((c > 0 || thin) && !blocked(q, s)) e = e + C.sunE * (c > 0 ? h.m->a * c : h.m->t * -c); if (thin) e = e + cache(h.p - h.n * 0.9f, h.n * -1.0f) * h.m->t; return e * 0.31830989f; }
/** Освещённость площадки небом и отскоками; для тонкого листа — среднее двух сторон. */
static V gather(V p, V n, float rad, int cnt, Rng &r) { bool leaf = dot(n, n) < 0.25f; V s{0, 0, 0}, a, b; if (!leaf) basis(n, a, b); float o1 = r.f(), o2 = r.f();
  for (int k = 0; k < cnt; k++) { float u = std::fmod(k * 0.7548777f + o1, 1.0f), v = std::fmod(k * 0.5698403f + o2, 1.0f); V d; if (leaf) { float z = 1 - 2 * (k + v) / cnt, q = std::sqrt(std::max(0.0f, 1 - z * z)); d = {q * std::cos(u * 6.2831853f), z, q * std::sin(u * 6.2831853f)}; s = s + incoming(p + d * 0.02f, d, r); }
    else { float q = std::sqrt((k + v) / cnt), z = std::sqrt(std::max(0.0f, 1 - q * q)); d = a * (q * std::cos(u * 6.2831853f)) + b * (q * std::sin(u * 6.2831853f)) + n * z; V j = a * ((r.f() - 0.5f) * 2 * rad) + b * ((r.f() - 0.5f) * 2 * rad); s = s + incoming(p + j + n * 0.0025f, norm(d), r); } }
  return s * (3.14159265f / cnt); }
static float sunVis(V p, V n, float rad, int cnt, Rng &r) { bool leaf = dot(n, n) < 0.25f; V a, b; if (!leaf) { if (dot(n, C.sunDir) < -0.02f) return 0; basis(n, a, b); } int c = 0; for (int k = 0; k < cnt; k++) { V d = sunRay(r), q = leaf ? p + V{(r.f() - 0.5f) * 2 * rad, (r.f() - 0.5f) * rad, (r.f() - 0.5f) * 2 * rad} + d * 0.02f : p + a * ((r.f() - 0.5f) * 2 * rad) + b * ((r.f() - 0.5f) * 2 * rad) + n * 0.0025f; c += !blocked(q, d); } return (float)c / cnt; }
int main(int n, char **v) {
  if (n < 6) { fprintf(stderr, "см. описание в начале файла\n"); return 1; }
  { auto c = slurp(v[4]); memcpy(&C, c.data(), sizeof C); auto s = slurp(v[3]); sky.resize(s.size() / 4); memcpy(sky.data(), s.data(), s.size()); } C.sunDir = norm(C.sunDir); basis(C.sunDir, S0, S1);
  RTCDevice d = rtcNewDevice(nullptr); load(v[2], d); std::string mode = v[1]; size_t N = (size_t)C.dims[0] * C.dims[1] * C.dims[2];
  auto readProbe = [&] { auto p = slurp(v[5]); probe.resize(N * 6); probeW.resize(N); memcpy(probe.data(), p.data(), N * 24); memcpy(probeW.data(), p.data() + N * 24, N * 4); };
  if (mode == "probes") { std::vector<float> w(N, 1.0f); for (int it = 0; it < 3; it++) { std::vector<float> o(N * 6);
      #pragma omp parallel for schedule(dynamic, 64)
      for (size_t j = 0; j < N; j++) { int x = j % C.dims[0], y = j / C.dims[0] % C.dims[1], z = j / C.dims[0] / C.dims[1]; V p{C.bmin[0] + (x + 0.5f) / C.dims[0] * C.bsize[0], C.bmin[1] + (y + 0.5f) / C.dims[1] * C.bsize[1], C.bmin[2] + (z + 0.5f) / C.dims[2] * C.bsize[2]}; Rng r(j, it);
        if (!it) { int in = 0; for (int k = 0; k < 24; k++) { float q = 1 - 2 * (k + 0.5f) / 24, s = std::sqrt(1 - q * q); Hit h = trace(p, {s * std::cos(k * 2.4f), q, s * std::sin(k * 2.4f)}); in += h.ok && h.t < 0.35f; } w[j] = in > 9 ? 0.0f : 1.0f; }
        if (w[j] == 0) continue; V a = gather(p, {0, 1, 0}, 0.2f, 96, r), b = gather(p, {0, -1, 0}, 0.2f, 96, r); float *q = &o[j * 3]; q[0] = a.x; q[1] = a.y; q[2] = a.z; q = &o[(N + j) * 3]; q[0] = b.x; q[1] = b.y; q[2] = b.z; }
      probe = o; probeW = w; }
    FILE *f = fopen(v[5], "wb"); fwrite(probe.data(), 4, N * 6, f); fwrite(probeW.data(), 4, N, f); fclose(f); return 0; }
  readProbe();
  if (mode == "points") { auto b = slurp(v[6]); size_t m = b.size() / 28; const float *P = (const float *)b.data(); std::vector<float> o(m * 4); int ns = atoi(v[8]), nk = atoi(v[9]);
    #pragma omp parallel for schedule(dynamic, 512)
    for (size_t j = 0; j < m; j++) { const float *q = P + j * 7; V p{q[0], q[1], q[2]}, nn{q[3], q[4], q[5]}; Rng r(j, 77); V e = nk ? gather(p, nn, q[6], nk, r) : V{0, 0, 0}; o[j * 4] = e.x; o[j * 4 + 1] = e.y; o[j * 4 + 2] = e.z; o[j * 4 + 3] = ns ? sunVis(p, nn, q[6], ns, r) : 0; }
    FILE *f = fopen(v[7], "wb"); fwrite(o.data(), 4, o.size(), f); fclose(f); return 0; }
  int W = atoi(v[7]), H = atoi(v[8]); V e{(float)atof(v[9]), (float)atof(v[10]), (float)atof(v[11])}; float yaw = atof(v[12]), pit = atof(v[13]), tf = std::tan(atof(v[14]) * 0.00872665f); int spp = atoi(v[15]);
  V fw{-std::sin(yaw) * std::cos(pit), std::sin(pit), -std::cos(yaw) * std::cos(pit)}, rt{std::cos(yaw), 0, -std::sin(yaw)}, up = cross(rt, fw); std::vector<unsigned char> im(W * H * 3);
  #pragma omp parallel for schedule(dynamic, 4)
  for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { V s{0, 0, 0}; Rng r(y * W + x, 5); for (int k = 0; k < spp; k++) { float a = ((x + r.f()) / W * 2 - 1) * tf * W / H, b = (1 - (y + r.f()) / H * 2) * tf; V dd = norm(fw + rt * a + up * b); V L = incoming(e, dd, r); s = s + V{std::min(L.x, 6.0f), std::min(L.y, 6.0f), std::min(L.z, 6.0f)}; }
    s = s * (1.5f / spp); float c[3] = {s.x, s.y, s.z}; for (int k = 0; k < 3; k++) { float t = c[k]; t = t * (2.51f * t + 0.03f) / (t * (2.43f * t + 0.59f) + 0.14f); im[(y * W + x) * 3 + k] = (unsigned char)(std::pow(std::clamp(t, 0.0f, 1.0f), 1 / 2.2f) * 255 + 0.5f); } }
  FILE *f = fopen(v[6], "wb"); fprintf(f, "P6\n%d %d\n255\n", W, H); fwrite(im.data(), 1, im.size(), f); fclose(f); return 0;
}
