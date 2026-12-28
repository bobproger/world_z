import type RAPIER from '@dimforge/rapier3d-compat';
import { Vector3 } from 'three';
import { clamp, damp } from '../core/math';
import { Physics, type Surface } from './Physics';

export interface MoveIntent { x: number; y: number; slow: boolean; fast: boolean }

const RADIUS = 0.26;
const HEIGHT = 1.78;
const HOVER = 0.30;                     // низ капсулы над стопой: бордюр и ступень проходят под ней, всё выше — преграда
const CENTER = (HEIGHT + HOVER) / 2;
const FOOT = 0.14;                      // радиус щупа под стопой: он перекатывается через кромку, и подъём выходит плавным
const DROP = 0.30;                      // на такую глубину нога опускается без падения

/**
 * Невидимая капсула: ходьба, склоны, ступени, гравитация. Шаг физики фиксирован.
 * Капсула висит над землёй на высоте шага, а высоту стопы задаёт щуп: так ступени и бордюры не цепляют тело.
 */
export class PlayerController {
  static readonly EYE = 1.68;
  readonly eye = new Vector3();
  speed = 0;
  distance = 0;           // путь, фактически пройденный за последний кадр
  grounded = false;
  surface: Surface = 'asphalt';

  private body: RAPIER.RigidBody;
  readonly collider: RAPIER.Collider;
  private ctrl: RAPIER.KinematicCharacterController;
  private vel = new Vector3();
  private fall = 0;
  private prev = new Vector3();
  private cur = new Vector3();
  private smoothY = 0;
  private acc = 0;
  private safe = new Vector3();
  private safeTimer = 0;
  private foot!: RAPIER.Ball;

  constructor(private physics: Physics, spawn: Vector3) {
    const R = physics.rapier;
    this.body = physics.world.createRigidBody(R.RigidBodyDesc.kinematicPositionBased());
    this.collider = physics.world.createCollider(R.ColliderDesc.capsule((HEIGHT - HOVER) / 2 - RADIUS, RADIUS), this.body);
    this.ctrl = physics.world.createCharacterController(0.02);
    this.ctrl.setMaxSlopeClimbAngle((46 * Math.PI) / 180);
    this.foot = new R.Ball(FOOT);
    this.teleport(spawn);
  }

  /** Точка задаёт положение стоп. */
  teleport(feet: Vector3): void {
    this.cur.set(feet.x, feet.y + CENTER, feet.z);
    this.prev.copy(this.cur);
    this.safe.copy(this.cur);
    this.body.setTranslation(this.cur, true);
    this.body.setNextKinematicTranslation(this.cur);
    this.vel.set(0, 0, 0);
    this.fall = 0;
    this.smoothY = feet.y;
    this.eye.set(feet.x, feet.y + PlayerController.EYE, feet.z);
  }

  get feetY(): number { return this.cur.y - CENTER; }

  update(dt: number, yaw: number, intent: MoveIntent): void {
    this.acc = Math.min(this.acc + dt, 0.1);
    this.distance = 0;
    while (this.acc >= Physics.STEP) { this.acc -= Physics.STEP; this.step(yaw, intent); }
    const a = this.acc / Physics.STEP;
    const x = this.prev.x + (this.cur.x - this.prev.x) * a;
    const y = this.prev.y + (this.cur.y - this.prev.y) * a - CENTER;
    const z = this.prev.z + (this.cur.z - this.prev.z) * a;
    // Подъём на ступень физика делает скачком; глаз догоняет плавно, как при сгибании колена.
    this.smoothY = Math.abs(y - this.smoothY) > 2.5 ? y : damp(this.smoothY, y, this.grounded ? 13 : 40, dt);
    this.eye.set(x, this.smoothY + PlayerController.EYE, z);
  }

  private step(yaw: number, i: MoveIntent): void {
    const dt = Physics.STEP;
    const len = Math.min(1, Math.hypot(i.x, i.y));
    const top = i.fast ? 2.5 : i.slow ? 0.75 : 1.4;
    const s = Math.sin(yaw), c = Math.cos(yaw);
    // Назад и вбок человек идёт медленнее, чем вперёд.
    const back = i.y < 0 ? 0.78 : 1;
    const n = len > 1e-4 ? (len * top) / Math.hypot(i.x, i.y) : 0;
    const tx = (i.x * 0.9 * c - i.y * back * s) * n;
    const tz = (-i.x * 0.9 * s - i.y * back * c) * n;
    const rate = len > 0.01 ? 7.5 : 9.5;
    this.vel.x = damp(this.vel.x, tx, rate, dt);
    this.vel.z = damp(this.vel.z, tz, rate, dt);
    if (len < 0.01 && Math.hypot(this.vel.x, this.vel.z) < 0.02) this.vel.set(0, 0, 0);
    const floor = this.probe(), gap = floor === null ? Infinity : this.feetY - floor;
    let dy: number;
    if (this.grounded ? gap < DROP : gap <= Math.max(0, -this.fall * dt) + 1e-3) { // стоим или приземлились
      dy = clamp(-gap, -3.2 * dt, 2.4 * dt);
      this.grounded = true; this.fall = 0;
    } else {
      this.grounded = false;
      this.fall = clamp(this.fall - 9.81 * dt, -25, 0);
      dy = this.fall * dt;
    }

    this.ctrl.computeColliderMovement(this.collider, { x: this.vel.x * dt, y: dy, z: this.vel.z * dt });
    const m = this.ctrl.computedMovement();
    this.prev.copy(this.cur);
    this.cur.x += m.x; this.cur.y += m.y; this.cur.z += m.z;
    const moved = Math.hypot(m.x, m.z);
    this.distance += moved;
    this.speed = damp(this.speed, moved / dt, 18, dt);
    // Скорость, погашенная стеной, не накапливается.
    this.vel.x = damp(this.vel.x, m.x / dt, 25, dt);
    this.vel.z = damp(this.vel.z, m.z / dt, 25, dt);
    this.body.setNextKinematicTranslation(this.cur);
    this.physics.world.step();

    if (this.cur.y < -6) { this.cur.copy(this.safe); this.prev.copy(this.safe); this.body.setTranslation(this.cur, true); this.fall = 0; }
    this.safeTimer += dt;
    if (this.grounded && this.safeTimer > 1) { this.safeTimer = 0; this.safe.copy(this.cur); }
  }

  /** Высота опоры под стопой и её материал; null — под ногами пусто. */
  private probe(): number | null {
    const c = this.cur, reach = CENTER + 0.6;
    const hit = this.physics.world.castShape({ x: c.x, y: c.y, z: c.z }, { x: 0, y: 0, z: 0, w: 1 }, { x: 0, y: -1, z: 0 }, this.foot, 0, reach, true, undefined, undefined, this.collider);
    if (!hit) return null;
    this.surface = this.physics.surfaceOf(hit.collider.handle);
    return c.y - hit.time_of_impact - FOOT;
  }
}
