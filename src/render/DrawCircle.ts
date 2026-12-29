import { BackSide, Color, CylinderGeometry, Mesh, MeshStandardMaterial, Vector2, type IUniform, type Scene, type Vector3 } from 'three';
import { clamp } from '../core/math';
import { EDGE_SKY, must } from '../materials/lighting';

/** Дальше этого радиуса (м) показывать уже нечего: весь квартал внутри круга. */
const WHOLE = 135;
/** Ближе не сжимаем: меньше круга в несколько шагов — это уже не прогулка. */
const SMALLEST = 9;
/** Внутри такого круга дальше сжимать почти нечего: вместе с ним начинаем беречь и детализацию. */
const TIGHT = 26;

/**
 * Рисуем столько треугольников, сколько выбрал игрок: качество не трогаем, меняем только радиус круга вокруг него.
 * Число считает сам рендерер, со всеми проходами. Сжимаемся быстро, раздвигаемся медленно — иначе край дышал бы при каждом повороте головы.
 */
export class DrawCircle {
  radius = WHOLE;
  private limit = 0;
  private seen = 0;
  private settling = 0; // секунды после выбора, пока круг быстро ищет свой размер
  private floor: Mesh;

  constructor(private edge: IUniform<Vector2>, scene: Scene, layer: number) {
    this.floor = hazeFloor(layer);
    scene.add(this.floor);
    this.apply();
  }

  /** Число треугольников за кадр; 0 — рисовать всё. */
  setLimit(n: number): void {
    if (n === this.limit) return;
    this.limit = n; this.seen = 0; this.settling = 4;
    this.radius = n ? clamp(12 * Math.exp((n - 300e3) / 450e3), SMALLEST, WHOLE) : WHOLE; // прикидка, дальше поправит замер
    this.apply();
  }

  get active(): boolean { return this.limit > 0 && this.radius < WHOLE; }
  /** Радиус для мира: без ограничения — бесконечность. */
  get reach(): number { return this.active ? this.radius : Infinity; }

  /** Множитель детализации для мира. */
  get ease(): number { return this.active ? clamp(0.35 + (0.65 * (this.radius - SMALLEST)) / (TIGHT - SMALLEST), 0.35, 1) : 1; }
  /** Подробная тень тоже не выходит за круг. Радиус меняется ступенями, чтобы край тени не полз. */
  shadow(full: number): number { return this.active ? Math.min(full, Math.max(8, Math.ceil((this.radius * 0.55) / 4) * 4)) : full; }

  update(dt: number, triangles: number): void {
    if (!this.limit) return;
    const k = 1 - Math.exp(-dt / 0.35); // сглаживаем: отражение и тени обновляются не каждый кадр
    this.seen = this.seen ? this.seen + (triangles - this.seen) * k : triangles;
    const r = this.limit / this.seen, fast = this.settling > 0;
    this.settling -= dt;
    const speed = r < 0.98 ? Math.max(-1.1, Math.log(r) * 2.4) : r > (fast ? 1.06 : 1.18) ? Math.min(fast ? 0.9 : 0.2, Math.log(r) * (fast ? 1.2 : 0.4)) : 0;
    if (!speed) return;
    this.radius = clamp(this.radius * Math.exp(speed * dt), SMALLEST, WHOLE);
    this.apply();
  }

  follow(c: Vector3): void { this.floor.position.copy(c); this.floor.updateMatrixWorld(); }

  private apply(): void {
    this.edge.value.set(this.active ? this.radius * 0.52 : 1e5, this.active ? this.radius * 0.985 : 2e5);
    this.floor.visible = this.active;
  }
}

/** Земля за кругом не рисуется; под горизонтом её заменяет стена дымки. Верх стены — ровно там, где кончается размытый цвет горизонта: шва нет. */
function hazeFloor(layer: number): Mesh {
  const FAR = WHOLE + 25, TOP = FAR * 0.02;
  const mat = new MeshStandardMaterial({ name: 'haze_floor', color: new Color(0, 0, 0), roughness: 1, side: BackSide });
  mat.onBeforeCompile = (s) => { s.fragmentShader = must(s.fragmentShader, '#include <opaque_fragment>', `{ ${EDGE_SKY}\n outgoingLight = edgeSky; }\n#include <opaque_fragment>`); };
  const m = new Mesh(new CylinderGeometry(FAR, FAR, FAR + TOP, 48, 1, true).translate(0, (TOP - FAR) / 2, 0), mat);
  m.name = 'haze_floor'; m.layers.set(layer); m.frustumCulled = false; m.renderOrder = 50; // после всего: закрашивает только пустое
  return m;
}
