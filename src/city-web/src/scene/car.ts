import * as THREE from 'three';
import type { CityScene } from './city';
import { join, tint } from './surroundings';

export interface Drive { x: number; z: number; yaw: number; speed: number }
/** Bir adım sürer. Gaz ve direksiyon -1..1; önü kapalıysa araba durur ve hafifçe geri seker. */
export function step(c: Drive, gas: number, steer: number, dt: number, blocked: (x: number, z: number) => boolean): Drive {
  const braking = gas !== 0 && Math.sign(gas) !== Math.sign(c.speed) && Math.abs(c.speed) > 0.2;
  let speed = c.speed + gas * (braking ? 22 : gas < 0 ? 7 : 9) * dt;
  speed *= Math.exp(-(gas === 0 ? 0.9 : 0.25) * dt); speed = Math.min(19, Math.max(-6, speed)); if (gas === 0 && Math.abs(speed) < 0.05) speed = 0;
  // Dururken direksiyon arabayı döndürmez, hızlıyken daha yumuşak döner.
  const yaw = c.yaw - steer * dt * 2.3 * Math.sign(speed) * Math.min(1, Math.abs(speed) / 2.5) * (1 - Math.min(0.45, Math.abs(speed) / 40));
  const x = c.x - Math.sin(yaw) * speed * dt, z = c.z - Math.cos(yaw) * speed * dt, nose = 0.3 * Math.sign(speed || 1);
  if (blocked(x - Math.sin(yaw) * nose, z - Math.cos(yaw) * nose)) return { ...c, yaw: c.yaw, speed: -speed * 0.25 };
  return { x, z, yaw, speed };
}

/** Kullanıcının sürdüğü araba. Kamera arkasından izler. */
export class Car {
  private readonly mesh: THREE.Mesh; private at?: Drive; private height = 0; private tail = 0;
  constructor(scene: THREE.Scene) {
    const box = (w: number, h: number, d: number, y: number, z: number, c: string) => tint(new THREE.BoxGeometry(w, h, d).translate(0, y, z), c), wheel = (x: number, z: number) => tint(new THREE.CylinderGeometry(0.05, 0.05, 0.04, 10).rotateZ(Math.PI / 2).translate(x, 0.05, z), '#20262a');
    this.mesh = new THREE.Mesh(join(box(0.25, 0.09, 0.52, 0.1, 0, '#d8432f'), box(0.21, 0.08, 0.26, 0.18, 0.03, '#26343b'), box(0.215, 0.015, 0.24, 0.225, 0.03, '#d8432f'), box(0.2, 0.03, 0.01, 0.11, -0.262, '#fff3c4'), box(0.2, 0.03, 0.01, 0.11, 0.262, '#8f1d14'), wheel(-0.12, -0.16), wheel(0.12, -0.16), wheel(-0.12, 0.16), wheel(0.12, 0.16)), new THREE.MeshLambertMaterial({ vertexColors: true }));
    this.mesh.visible = false; this.mesh.castShadow = false; scene.add(this.mesh);
  }
  get active() { return !!this.at; }
  get speed() { return this.at?.speed ?? 0; }

  start(s: CityScene) { if (!s.cam.walking) s.walk(); const p = s.cam.spot; this.at = { x: p.x, z: p.z, yaw: s.cam.heading, speed: 0 }; this.height = this.ground(s, p.x, p.z); this.tail = s.cam.heading; this.mesh.visible = true; s.cam.driven = true; s.cam.moved = true; }

  private ground(s: CityScene, x: number, z: number) { const side = s.cam.side; const d = s.districtAt(x, z); return d ? s.plateTop(d.depth) : Math.abs(x) < side * 0.54 && Math.abs(z) < side * 0.54 ? 0.01 : Math.max(-side * 0.04, s.surroundings.floor(x, z, side) - 0.02 * side); }

  update(dt: number, s: CityScene) {
    if (!this.at) return;
    if (!s.cam.walking) { this.at = undefined; this.mesh.visible = false; s.cam.driven = false; s.invalidate(); return; }
    const [gas, steer] = s.cam.pedals(), side = s.cam.side, before = this.at;
    // Şehrin dışına, adaya da çıkılır; suya girilmez.
    const c = this.at = step(before, gas, steer, dt, (x, z) => s.buildingAt(x, z) >= 0 || (s.settings.scenery ? s.surroundings.wet(x, z, side) : Math.abs(x) > side * 0.53 || Math.abs(z) > side * 0.53));
    const moving = c.x !== before.x || c.z !== before.z || c.yaw !== before.yaw, g = this.ground(s, c.x, c.z); this.height += (g - this.height) * Math.min(1, dt * 12);
    this.tail += Math.atan2(Math.sin(c.yaw - this.tail), Math.cos(c.yaw - this.tail)) * Math.min(1, dt * 4);
    this.mesh.position.set(c.x, this.height, c.z); this.mesh.rotation.set(0, c.yaw, 0);
    // Kamera binanın içine girmesin: arkası kapalıysa yaklaşır.
    let back = 2.3; while (back > 0.7 && s.buildingAt(c.x + Math.sin(this.tail) * back, c.z + Math.cos(this.tail) * back) >= 0) back -= 0.2;
    s.cam.follow(c.x + Math.sin(this.tail) * back, this.height + 0.35 + back * 0.26, c.z + Math.cos(this.tail) * back, this.tail, -0.17);
    if (moving || Math.abs(g - this.height) > 0.001) s.cam.moved = true;
  }
}
