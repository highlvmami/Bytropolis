import * as THREE from 'three';
import type { CityScene } from './city';

interface Anim { index: number; kind: 'build' | 'demolish' | 'grow'; t: number; ms: number; done?: () => void }
const PUFFS = 900;

/** İnşaat, yıkım ve toz. Dosya olaylarını kısa animasyonlara çevirir. */
export class Effects {
  readonly building = new Set<number>();
  private anims: Anim[] = [];
  private readonly dust: THREE.Points; private readonly vel = new Float32Array(PUFFS * 3); private readonly life = new Float32Array(PUFFS); private next = 0; private live = 0;

  constructor(scene: THREE.Scene) {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(new Float32Array(PUFFS * 3).fill(-9999), 3));
    this.dust = new THREE.Points(g, new THREE.PointsMaterial({ color: '#cbbfa8', size: 1.1, transparent: true, opacity: 0.55, depthWrite: false }));
    this.dust.frustumCulled = false; scene.add(this.dust);
  }

  play(scene: CityScene, index: number, kind: Anim['kind'], done?: () => void) {
    if (scene.settings.reduceMotion || this.anims.length > 80) { if (kind === 'demolish') scene.setGrow(index, 0); done?.(); return; }
    if (kind !== 'demolish') { this.building.add(index); if (kind === 'build') scene.setGrow(index, 0.02); }
    this.anims.push({ index, kind, t: 0, ms: kind === 'demolish' ? 900 : 1800, done });
    scene.refreshDetails();
  }
  clear() { this.anims = []; this.building.clear(); }

  private puff(x: number, y: number, z: number, size: number, n: number) {
    const p = this.dust.geometry.getAttribute('position') as THREE.BufferAttribute;
    for (let i = 0; i < n; i++) {
      const k = this.next = (this.next + 1) % PUFFS, a = Math.random() * 6.283, r = Math.random() * size * 0.7;
      p.setXYZ(k, x + Math.cos(a) * r, y + Math.random() * 0.4, z + Math.sin(a) * r);
      this.vel.set([Math.cos(a) * (0.6 + Math.random() * 1.6), 0.4 + Math.random() * 1.5, Math.sin(a) * (0.6 + Math.random() * 1.6)], k * 3);
      this.life[k] = 1; this.live = 1.4;
    }
  }

  update(dt: number, scene: CityScene): boolean {
    const city = scene.city;
    for (const a of this.anims) {
      const b = city?.buildings[a.index]; if (!b) { a.t = 1; continue; }
      a.t = Math.min(1, a.t + (dt * 1000) / a.ms);
      const y = scene.baseY[a.index]!;
      if (a.kind === 'demolish') {
        scene.setGrow(a.index, Math.max(0, 1 - a.t * a.t));
        this.puff(b.x + b.w / 2, y, b.z + b.d / 2, Math.max(b.w, b.d), 5);
      } else if (a.kind === 'build') scene.setGrow(a.index, 0.02 + 0.98 * a.t);
      else scene.setGrow(a.index, 0.9 + 0.1 * a.t);
    }
    const over = this.anims.filter((a) => a.t >= 1);
    if (over.length) {
      this.anims = this.anims.filter((a) => a.t < 1);
      for (const a of over) { this.building.delete(a.index); a.done?.(); }
      scene.refreshDetails();
      scene.renderer.shadowMap.needsUpdate = true;
    }
    if (this.live > 0) {
      this.live -= dt;
      const p = this.dust.geometry.getAttribute('position') as THREE.BufferAttribute;
      for (let i = 0; i < PUFFS; i++) {
        if (this.life[i]! <= 0) continue;
        this.life[i]! -= dt * 0.9;
        if (this.life[i]! <= 0) p.setY(i, -9999);
        else p.setXYZ(i, p.getX(i) + this.vel[i * 3]! * dt, p.getY(i) + this.vel[i * 3 + 1]! * dt, p.getZ(i) + this.vel[i * 3 + 2]! * dt);
      }
      p.needsUpdate = true;
    }
    return this.anims.length > 0 || this.live > 0;
  }
}
