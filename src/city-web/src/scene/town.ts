import * as THREE from 'three';
import type { City, District } from '../packet';
import type { CityScene } from './city';
import { join, tint, treeShape } from './surroundings';

const O = new THREE.Object3D(), C = new THREE.Color(), DROPS = 26;
interface Spot { x: number; z: number; y: number; r: number }
interface Line { d: District; y: number; inset: number; size: number; len: number }

/** Binasız kalmış en geniş boşlukları bulur. Aynı şehirde hep aynı yerleri verir. */
export function openSpots(city: City, free: (x: number, z: number) => boolean, deepest: (x: number, z: number) => District | undefined, most: number): (Spot & { d: District })[] {
  const step = Math.max(1.5, city.side / 90), half = city.side / 2, found: (Spot & { d: District })[] = [];
  for (let x = -half + step; x < half; x += step) for (let z = -half + step; z < half; z += step) {
    if (!free(x, z)) continue;
    const d = deepest(x, z); if (!d) continue;
    let r = 0;
    // Dört yön ve köşeler boş ve aynı mahallede kaldıkça yer genişler.
    grow: for (let k = 0.7; k <= 4.2; k += 0.5) {
      for (let a = 0; a < 8; a++) { const px = x + Math.cos(a * 0.7854) * k, pz = z + Math.sin(a * 0.7854) * k; if (!free(px, pz) || deepest(px, pz) !== d) break grow; }
      r = k;
    }
    if (r >= 1.2) found.push({ x, z, y: 0, r, d });
  }
  found.sort((a, b) => b.r - a.r || a.x - b.x || a.z - b.z);
  const out: typeof found = [];
  for (const f of found) { if (out.length >= most) break; if (out.every((o) => Math.hypot(o.x - f.x, o.z - f.z) > o.r + f.r + 3)) out.push(f); }
  return out;
}

/** Şehrin içindeki süsler: parklar ve fıskiyeler, yaya geçitleri (G1), havai tramvay (G2). Dosya bilgisi taşımaz. */
export class Town {
  private readonly group = new THREE.Group();
  private readonly paint = new THREE.MeshLambertMaterial({ vertexColors: true });
  private readonly water = new THREE.MeshBasicMaterial({ color: '#cfeaf5', transparent: true, opacity: 0.8 });
  private drops?: THREE.InstancedMesh; private wagons?: THREE.InstancedMesh; private stripes?: THREE.InstancedMesh; private parks: Spot[] = []; private lines: Line[] = [];
  private city?: City; private leaf = ''; private time = 0;

  constructor(scene: THREE.Scene) { scene.add(this.group); }

  private many(g: THREE.BufferGeometry, n: number, m: THREE.Material = this.paint) { const i = new THREE.InstancedMesh(g, m, Math.max(1, n)); i.count = n; i.frustumCulled = false; this.group.add(i); return i; }

  build(s: CityScene, leaf: string) {
    const city = s.city!; if (city === this.city && leaf === this.leaf) return;
    this.city = city; this.leaf = leaf;
    for (const o of [...this.group.children]) { this.group.remove(o); (o as THREE.Mesh).geometry.dispose(); if (o instanceof THREE.InstancedMesh) o.dispose(); }
    // Parklar
    this.parks = openSpots(city, (x, z) => s.buildingAt(x, z) < 0, (x, z) => s.districtAt(x, z), 28).map((p) => ({ ...p, y: s.plateTop(p.d.depth) }));
    const lawn = this.many(join(tint(new THREE.CylinderGeometry(1, 1, 0.05, 20).translate(0, 0.025, 0), '#8fb56c'), tint(new THREE.CylinderGeometry(0.52, 0.52, 0.07, 18).translate(0, 0.035, 0), '#d9cfb8')), this.parks.length);
    const basin = this.many(join(tint(new THREE.CylinderGeometry(0.42, 0.46, 0.16, 14).translate(0, 0.08, 0), '#b9b4a8'), tint(new THREE.CylinderGeometry(0.36, 0.36, 0.02, 14).translate(0, 0.165, 0), '#6fb3cf'), tint(new THREE.CylinderGeometry(0.05, 0.08, 0.36, 8).translate(0, 0.18, 0), '#cfc9bc')), this.parks.length);
    const trees = this.many(treeShape('leaf', leaf), this.parks.length * 6), bench = this.many(join(tint(new THREE.BoxGeometry(0.34, 0.03, 0.12).translate(0, 0.12, 0), '#9a6b42'), tint(new THREE.BoxGeometry(0.34, 0.12, 0.02).translate(0, 0.2, -0.06), '#9a6b42'), tint(new THREE.BoxGeometry(0.28, 0.12, 0.08).translate(0, 0.06, 0), '#4b5258')), this.parks.length * 3);
    this.parks.forEach((p, i) => {
      const k = Math.min(1.5, p.r * 0.5);
      O.rotation.set(0, 0, 0); O.position.set(p.x, p.y, p.z); O.scale.set(p.r, 1, p.r); O.updateMatrix(); lawn.setMatrixAt(i, O.matrix);
      O.scale.setScalar(k); O.updateMatrix(); basin.setMatrixAt(i, O.matrix);
      for (let a = 0; a < 6; a++) { O.position.set(p.x + Math.cos(a * 1.0472) * p.r * 0.82, p.y + 0.04, p.z + Math.sin(a * 1.0472) * p.r * 0.82); O.rotation.y = a + i; O.scale.setScalar(0.62 + ((a * 5 + i) % 4) * 0.08); O.updateMatrix(); trees.setMatrixAt(i * 6 + a, O.matrix); }
      for (let a = 0; a < 3; a++) { const t = a * 2.0944 + 0.52; O.position.set(p.x + Math.cos(t) * p.r * 0.62, p.y + 0.05, p.z + Math.sin(t) * p.r * 0.62); O.rotation.y = -t - Math.PI / 2; O.scale.setScalar(1); O.updateMatrix(); bench.setMatrixAt(i * 3 + a, O.matrix); }
    });
    this.drops = this.many(new THREE.SphereGeometry(0.03, 5, 4), this.parks.length * DROPS, this.water);

    // Yaya geçitleri: arabaların döndüğü kenar yollarında, kenarın ortasında.
    const wide = city.districts.filter((d) => Math.min(d.w, d.d) > 9).sort((a, b) => b.w * b.d - a.w * a.d).slice(0, 60);
    this.stripes = this.many(tint(new THREE.BoxGeometry(1, 0.012, 1), '#f3f1ea'), wide.length * 4 * 5); let n = 0;
    for (const d of wide) {
      const w = Math.min(0.5, Math.min(d.w, d.d) * 0.02), y = s.plateTop(d.depth) + 0.008;
      for (const [x, z, along] of [[d.x + d.w / 2, d.z + w / 2, 1], [d.x + d.w / 2, d.z + d.d - w / 2, 1], [d.x + w / 2, d.z + d.d / 2, 0], [d.x + d.w - w / 2, d.z + d.d / 2, 0]] as const)
        for (let k = -2; k <= 2; k++) { O.rotation.set(0, 0, 0); O.position.set(x + (along ? k * 0.17 : 0), y, z + (along ? 0 : k * 0.17)); O.scale.set(along ? 0.09 : w * 0.9, 1, along ? w * 0.9 : 0.09); O.updateMatrix(); this.stripes.setMatrixAt(n++, O.matrix); }
    }

    // Tramvay: en büyük dört mahallenin çevresinde, sokağın üstünde yükseltilmiş ray.
    const size = THREE.MathUtils.clamp(city.side * 0.0045, 0.4, 2.2);
    this.lines = city.districts.filter((d) => d.depth === 1 && Math.min(d.w, d.d) > size * 14).sort((a, b) => b.w * b.d - a.w * a.d).slice(0, 4).map((d) => ({ d, size, inset: 0, y: s.plateTop(d.depth) + size * 1.5, len: 2 * (d.w + d.d) }));
    const legs: [number, number, number][] = [];
    const rail = this.many(tint(new THREE.BoxGeometry(1, 1, 1), '#c9ccca'), this.lines.length * 4), stop = this.many(join(tint(new THREE.BoxGeometry(2.4, 0.08, 0.7), '#ded9cc'), tint(new THREE.BoxGeometry(2.4, 0.05, 0.8).translate(0, 0.9, 0), '#3c8288'), tint(new THREE.BoxGeometry(0.06, 0.9, 0.06).translate(-1, 0.45, 0.25), '#4b5258'), tint(new THREE.BoxGeometry(0.06, 0.9, 0.06).translate(1, 0.45, 0.25), '#4b5258')), this.lines.length * 2);
    this.lines.forEach((l, i) => {
      const { d } = l, sides = [[d.x + d.w / 2, d.z, d.w, 0], [d.x + d.w / 2, d.z + d.d, d.w, 0], [d.x, d.z + d.d / 2, d.d, 1], [d.x + d.w, d.z + d.d / 2, d.d, 1]] as const;
      sides.forEach(([x, z, long, turn], k) => {
        O.rotation.set(0, turn * (Math.PI / 2), 0); O.position.set(x, l.y - size * 0.07, z); O.scale.set(long + size * 0.12, size * 0.1, size * 0.14); O.updateMatrix(); rail.setMatrixAt(i * 4 + k, O.matrix);
        const gaps = Math.max(1, Math.round(long / (size * 7))); for (let g = 0; g < gaps; g++) { const at = (g / gaps - 0.5) * long; legs.push([turn ? x : x + at, l.y - size * 0.1, turn ? z + at : z]); }
      });
      for (const k of [0, 1]) { O.rotation.set(0, k ? Math.PI : 0, 0); O.position.set(d.x + d.w / 2, l.y, k ? d.z + d.d + size * 0.5 : d.z - size * 0.5); O.scale.setScalar(size * 0.8); O.updateMatrix(); stop.setMatrixAt(i * 2 + k, O.matrix); }
    });
    const pole = this.many(tint(new THREE.CylinderGeometry(0.5, 0.6, 1, 6).translate(0, -0.5, 0), '#aeb2af'), legs.length);
    legs.forEach(([x, y, z], i) => { O.rotation.set(0, 0, 0); O.position.set(x, y, z); O.scale.set(size * 0.12, y, size * 0.12); O.updateMatrix(); pole.setMatrixAt(i, O.matrix); });
    this.wagons = this.many(join(tint(new THREE.BoxGeometry(0.42, 0.42, 1.5).translate(0, 0.28, 0), '#ffffff'), tint(new THREE.BoxGeometry(0.44, 0.16, 1.3).translate(0, 0.36, 0), '#2f4a57')), this.lines.length * 3);
    for (let i = 0; i < this.lines.length * 3; i++) this.wagons.setColorAt(i, C.set(['#e8a33d', '#c8553d', '#5b8aa6', '#6f8f72'][Math.floor(i / 3)]!));
  }

  /** Raydaki yer: köşeden köşeye. */
  private static on(l: Line, at: number): [number, number, number] {
    const { d } = l; let p = ((at % l.len) + l.len) % l.len;
    if (p < d.w) return [d.x + p, d.z, Math.PI / 2]; if ((p -= d.w) < d.d) return [d.x + d.w, d.z + p, 0]; if ((p -= d.d) < d.w) return [d.x + d.w - p, d.z + d.d, Math.PI / 2]; return [d.x, d.z + d.d - (p - d.w), 0];
  }

  update(dt: number, s: CityScene, on: boolean) {
    this.group.visible = on && !!this.city && this.city === s.city; if (!this.group.visible) return;
    this.time += dt; const near = s.cam.walking || s.cam.distance < 160;
    if (this.wagons) {
      this.lines.forEach((l, i) => {
        // İki durakta yavaşlayıp durur: yolun yarısı bir duraktan ötekine gidiştir.
        const lap = l.len / (l.size * 7) + 8, t = ((this.time / lap) % 1) * 2, half = Math.floor(t), k = Math.min(1, (t - half) * (1 + 8 / lap)), at = (half + (k < 0.5 ? 2 * k * k : 1 - 2 * (1 - k) * (1 - k))) * (l.len / 2) + l.d.w / 2;
        for (let w = 0; w < 3; w++) { const [x, z, turn] = Town.on(l, at - w * l.size * 1.3); O.position.set(x, l.y, z); O.rotation.set(0, turn, 0); O.scale.setScalar(l.size * 0.8); O.updateMatrix(); this.wagons!.setMatrixAt(i * 3 + w, O.matrix); }
      });
      this.wagons.instanceMatrix.needsUpdate = true;
    }
    if (this.stripes) this.stripes.visible = near;
    if (this.drops && (this.drops.visible = near)) {
      this.parks.forEach((p, i) => { const k = Math.min(1.5, p.r * 0.5); for (let j = 0; j < DROPS; j++) { const t = (this.time * 0.9 + j / DROPS) % 1, a = j * 2.4, r = t * 0.3 * k; O.position.set(p.x + Math.cos(a) * r, p.y + (0.36 + t * 1.5 - t * t * 1.72) * k, p.z + Math.sin(a) * r); O.rotation.set(0, 0, 0); O.scale.setScalar(k); O.updateMatrix(); this.drops!.setMatrixAt(i * DROPS + j, O.matrix); } });
      this.drops.instanceMatrix.needsUpdate = true;
    }
  }
}
