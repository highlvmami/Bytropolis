import * as THREE from 'three';

export type Holiday = 'newyear' | 'lights' | 'national' | undefined;
/** Özel gün (G6): yılbaşı gecesi, ışıklı günler ve Türkçe arayüzde ulusal bayramlar. */
export function holiday(d: Date, lang: string): Holiday {
  const m = d.getMonth() + 1, day = d.getDate();
  if ((m === 12 && day === 31) || (m === 1 && day === 1)) return 'newyear';
  if ((m === 12 && day >= 15) || (m === 1 && day <= 6)) return 'lights';
  if (lang === 'tr' && ['4-23', '5-19', '8-30', '10-29'].includes(`${m}-${day}`)) return 'national';
  return undefined;
}

export type Season = 'spring' | 'summer' | 'autumn' | 'winter';
export const seasonOf = (month: number): Season => (month < 2 || month === 11 ? 'winter' : month < 5 ? 'spring' : month < 8 ? 'summer' : 'autumn');

const AUTUMN = ['#d9822b', '#c95a2e', '#e0b13c', '#b8863b', '#8f9a45'], SPRING = ['#f3b9cc', '#f7dbe4', '#fbf3f0'];
/** Bir ağacın yaprak rengi: ilkbaharda üçte biri çiçek açar, sonbaharda çoğu sararır. Şekil beyazdır, renk buradan gelir. */
export function leafColor(base: THREE.Color, season: Season, i: number, out: THREE.Color): THREE.Color {
  out.copy(base);
  if (season === 'spring' && i % 3 === 0) out.set(SPRING[(i / 3) % SPRING.length | 0]!);
  else if (season === 'autumn' && i % 6 !== 0) out.lerp(new THREE.Color(AUTUMN[i % AUTUMN.length]!), 0.85);
  return out;
}

const SPARKS = 90, BURSTS = 5;
/** Havai fişek. Yalnız özel günlerin gecesinde patlar. */
export class Fireworks {
  private readonly points: THREE.Points; private readonly at = new Float32Array(SPARKS * BURSTS * 3); private readonly tone = new Float32Array(SPARKS * BURSTS * 3);
  private readonly live: { x: number; y: number; z: number; age: number; hue: number }[] = [];
  constructor(scene: THREE.Scene) {
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.BufferAttribute(this.at, 3)); g.setAttribute('color', new THREE.BufferAttribute(this.tone, 3));
    this.points = new THREE.Points(g, new THREE.PointsMaterial({ size: 3, sizeAttenuation: false, vertexColors: true, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, toneMapped: false, fog: false }));
    this.points.frustumCulled = false; this.points.visible = false; scene.add(this.points);
    for (let i = 0; i < BURSTS; i++) this.live.push({ x: 0, y: 0, z: 0, age: 1.4 + i * 0.55, hue: 0 });
  }
  /** Bir şey çizildiyse true. */
  update(dt: number, on: boolean, side: number, red: boolean): boolean {
    this.points.visible = on; if (!on) return false;
    const c = new THREE.Color();
    this.live.forEach((b, k) => {
      b.age += dt;
      if (b.age > 2.6) { b.age = 0; const a = Math.random() * 6.2832, r = (0.35 + Math.random() * 0.5) * side; b.x = Math.cos(a) * r; b.z = Math.sin(a) * r; b.y = (0.42 + Math.random() * 0.22) * side; b.hue = red ? (Math.random() < 0.6 ? 0 : 0.02) : Math.random(); }
      const t = b.age / 2.6, spread = side * 0.13 * (1 - Math.pow(1 - t, 3)), fade = Math.pow(1 - t, 1.5);
      for (let i = 0; i < SPARKS; i++) {
        const n = (k * SPARKS + i) * 3, up = 1 - (2 * (i + 0.5)) / SPARKS, ring = Math.sqrt(1 - up * up), a = i * 2.39996;
        this.at[n] = b.x + Math.cos(a) * ring * spread; this.at[n + 1] = b.y + up * spread - t * t * side * 0.05; this.at[n + 2] = b.z + Math.sin(a) * ring * spread;
        c.setHSL(b.hue, red && i % 3 === 0 ? 0 : 0.9, red && i % 3 === 0 ? 0.9 : 0.6).multiplyScalar(fade); this.tone[n] = c.r; this.tone[n + 1] = c.g; this.tone[n + 2] = c.b;
      }
    });
    this.points.geometry.getAttribute('position').needsUpdate = true; this.points.geometry.getAttribute('color').needsUpdate = true;
    return true;
  }
}
