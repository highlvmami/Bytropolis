import * as THREE from 'three';
import type { City } from '../packet';
import { treeShape } from './surroundings';
import { leafColor, type Holiday, type Season } from './season';
import type { CityScene } from './city';

const BEAD = ['#ff5a4d', '#ffd24a', '#5ac8ff', '#7be07b'], BEADS = 1500, P = new THREE.Object3D();
const O = new THREE.Object3D(), C = new THREE.Color(), TREES = 900, LAMPS = 500, GAP = 1.7;

/** Kameranın yakınındaki kaldırımlara ağaç ve lamba dizer. Uzaktakiler hiç kurulmaz. */
export class Streets {
  private readonly paint = new THREE.MeshLambertMaterial({ vertexColors: true });
  private readonly bulb = new THREE.MeshBasicMaterial({ color: '#666' });
  /** Gece lambanın altına düşen ışık. */
  private readonly pool = new THREE.MeshBasicMaterial({ color: '#ffc870', transparent: true, opacity: 0, depthWrite: false, blending: THREE.AdditiveBlending, vertexColors: true });
  private readonly iron = new THREE.MeshLambertMaterial({ color: '#4b5258' });
  private readonly beads: THREE.InstancedMesh; private trees?: THREE.InstancedMesh; private readonly poles: THREE.InstancedMesh; private readonly bulbs: THREE.InstancedMesh; private readonly pools: THREE.InstancedMesh;
  private readonly at = new THREE.Vector3(NaN, 0, 0); private reach = 0; private city?: City; private key = '';

  constructor(private readonly scene: THREE.Scene) {
    const make = (g: THREE.BufferGeometry, m: THREE.Material, n: number) => { const i = new THREE.InstancedMesh(g, m, n); i.count = 0; i.frustumCulled = false; scene.add(i); return i; };
    this.poles = make(new THREE.CylinderGeometry(0.012, 0.018, 0.5, 5).translate(0, 0.25, 0), this.iron, LAMPS);
    const disc = new THREE.CircleGeometry(0.85, 14).rotateX(-Math.PI / 2).translate(0, 0.02, 0), fade = new Float32Array(disc.getAttribute('position').count * 3); fade.fill(1, 0, 3);
    disc.setAttribute('color', new THREE.BufferAttribute(fade, 3)); this.pools = make(disc, this.pool, LAMPS); this.pools.renderOrder = 3;
    this.beads = make(new THREE.SphereGeometry(0.03, 5, 4), new THREE.MeshBasicMaterial({ toneMapped: false }), BEADS);
    this.bulbs = make(new THREE.SphereGeometry(0.045, 6, 4).translate(0, 0.52, 0), this.bulb, LAMPS);
  }

  private leaf = new THREE.Color(); private season: Season = 'summer'; private feast: Holiday;
  dress(leaf: string, snowy: boolean, night: number, season: Season, feast: Holiday) {
    this.bulb.color.set('#d9d6c8').lerp(C.set('#ffdf9a'), night);
    this.pool.opacity = night * 0.5;
    const key = `${leaf}|${snowy}|${season}|${feast}`; if (key === this.key) return;
    this.key = key; this.season = season; this.feast = feast; this.leaf.set(leaf).lerp(C.set('#f2f6f8'), snowy ? 0.6 : 0); if (this.trees) { this.scene.remove(this.trees); this.trees.geometry.dispose(); this.trees.dispose(); }
    this.trees = new THREE.InstancedMesh(treeShape('leaf', '#ffffff', '#c9a07a'), this.paint, TREES);
    this.trees.count = 0; this.trees.frustumCulled = false; this.scene.add(this.trees); this.at.x = NaN;
  }

  update(s: CityScene, on: boolean) {
    const near = on && !!s.city && (s.cam.walking || s.cam.distance < 110);
    for (const m of [this.trees, this.poles, this.bulbs]) if (m) m.visible = near;
    this.beads.visible = near && !!this.feast;
    this.pools.visible = near && this.pool.opacity > 0.02;
    if (!near || !this.trees) return;
    const spot = s.cam.spot, reach = s.cam.walking ? 90 : THREE.MathUtils.clamp(s.cam.distance * 1.1, 25, 75);
    if (this.city === s.city && Math.hypot(spot.x - this.at.x, spot.z - this.at.z) < reach * 0.25 && Math.abs(reach - this.reach) < reach * 0.3) return;
    this.city = s.city; this.at.copy(spot); this.reach = reach;
    let trees = 0, lamps = 0, beads = 0;
    for (const d of s.city!.districts) {
      const small = Math.min(d.w, d.d); if (small < 9) continue;
      const dx = Math.max(d.x - spot.x, 0, spot.x - d.x - d.w), dz = Math.max(d.z - spot.z, 0, spot.z - d.z - d.d); if (dx * dx + dz * dz > reach * reach) continue;
      const inset = Math.min(0.5, small * 0.02) * 1.05, y = s.plateTop(d.depth);
      for (const [x0, z0, vx, vz, len] of [[d.x, d.z + inset, 1, 0, d.w], [d.x, d.z + d.d - inset, 1, 0, d.w], [d.x + inset, d.z, 0, 1, d.d], [d.x + d.w - inset, d.z, 0, 1, d.d]] as const) {
        const mid = (spot.x - x0) * vx + (spot.z - z0) * vz;
        for (let k = Math.max(1, Math.ceil((mid - reach) / GAP)); k * GAP < Math.min(len - 0.8, mid + reach); k++) {
          const x = x0 + vx * k * GAP, z = z0 + vz * k * GAP, off = (x - spot.x) ** 2 + (z - spot.z) ** 2, lamp = k % 3 === 0;
          if (off > reach * reach || (lamp ? lamps >= LAMPS : trees >= TREES) || s.buildingAt(x, z) >= 0 || s.buildingAt(x + 0.14, z + 0.14) >= 0 || s.buildingAt(x - 0.14, z - 0.14) >= 0) continue;
          O.position.set(x, y, z); O.rotation.y = k; O.scale.setScalar(lamp ? 1 : 0.5 + ((k * 7) % 5) * 0.06); O.updateMatrix();
          if (lamp) { this.poles.setMatrixAt(lamps, O.matrix); this.pools.setMatrixAt(lamps, O.matrix); this.bulbs.setMatrixAt(lamps++, O.matrix); } else { this.trees.setMatrixAt(trees, O.matrix); leafColor(this.leaf, this.season, k + d.index * 5, C); this.trees.setColorAt(trees++, C.multiplyScalar(0.86 + (k % 6) * 0.035)); if (this.feast) for (let b = 0; b < 5 && beads < BEADS; b++) { const size = O.scale.x, a = b * 1.257 + k; P.position.set(x + Math.cos(a) * 0.3 * size, y + (0.5 + b * 0.09) * size, z + Math.sin(a) * 0.3 * size); P.updateMatrix(); this.beads.setMatrixAt(beads, P.matrix); this.beads.setColorAt(beads++, C.set(BEAD[(b + k) % 4]!)); } }
        }
      }
    }
    this.beads.count = beads; this.beads.instanceMatrix.needsUpdate = true; if (this.beads.instanceColor) this.beads.instanceColor.needsUpdate = true; this.trees.count = trees; this.poles.count = this.bulbs.count = this.pools.count = lamps;
    for (const m of [this.trees, this.poles, this.bulbs, this.pools]) m.instanceMatrix.needsUpdate = true;
    if (this.trees.instanceColor) this.trees.instanceColor.needsUpdate = true;
  }
}
