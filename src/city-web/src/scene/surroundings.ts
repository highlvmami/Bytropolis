import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { Quality } from './city';
import type { CityCamera } from './camera';

/** Şehrin oturduğu ada. Ölçüler şehrin kenarı 1 sayılarak yazılır, grup sonra büyütülür. Dosya bilgisi taşımaz. */
interface Land { grass: string; field: string; sand: string; rock: string; leaf: string; pine: string; sea: string; shallow: string; road: string; cloud: string }
export const LAND: Record<string, Land> = {
  miniature: { grass: '#93ad6d', field: '#c9b975', sand: '#e2d2a4', rock: '#a19a8c', leaf: '#6f9a55', pine: '#4a7a56', sea: '#3f86a0', shallow: '#82bfc4', road: '#8f8d85', cloud: '#fbfaf5' },
  modern: { grass: '#7d9c78', field: '#a5ad84', sand: '#d5cdb4', rock: '#8c949a', leaf: '#5b8c62', pine: '#3b6a58', sea: '#2f6f97', shallow: '#74aecb', road: '#5d646a', cloud: '#ffffff' },
  neon: { grass: '#2c2760', field: '#4a2d78', sand: '#6a3f9a', rock: '#423d78', leaf: '#25c79a', pine: '#7a4dff', sea: '#160f3d', shallow: '#4430a0', road: '#15132e', cloud: '#5d4a9c' },
  pastel: { grass: '#c3d9b4', field: '#f0e0b8', sand: '#f6ead3', rock: '#d2cbd2', leaf: '#a9cda6', pine: '#94bfae', sea: '#a5cfe0', shallow: '#d0e8ec', road: '#cbc6c2', cloud: '#ffffff' },
  winter: { grass: '#e3eaec', field: '#d8e2e6', sand: '#dcdcd4', rock: '#aab2ba', leaf: '#b9cbc4', pine: '#6e8f86', sea: '#5d8ba6', shallow: '#a9cddb', road: '#a5adb3', cloud: '#f4f7f9' },
};
const SEA = -0.05, FLAT = -0.02, RING = 0.95, TREES: Record<Quality, number> = { low: 300, medium: 1000, high: 2000 };

const mix = (a: number, b: number, t: number) => a + (b - a) * t;
const step = THREE.MathUtils.smoothstep;
const hash = (x: number, z: number) => { const s = Math.sin(x * 127.1 + z * 311.7) * 43758.5453; return s - Math.floor(s); };
function noise(x: number, z: number): number {
  const i = Math.floor(x), k = Math.floor(z), u = x - i, v = z - k, a = u * u * (3 - 2 * u), b = v * v * (3 - 2 * v);
  return mix(mix(hash(i, k), hash(i + 1, k), a), mix(hash(i, k + 1), hash(i + 1, k + 1), a), b);
}
const coast = (x: number, z: number, r: number) => 2 + 0.55 * noise((x / r) * 1.7 + 9, (z / r) * 1.7 + 4);

/** Adanın bir noktadaki yüksekliği. Şehrin altı ve çevre yolu düzdür, tepeler onun dışında başlar. */
export function landHeight(x: number, z: number): number {
  const r = Math.max(1e-6, Math.hypot(x, z)), edge = coast(x, z, r);
  const hills = step(r, 1.03, 1.5) * Math.pow(noise(x * 2.3 + 3, z * 2.3 + 7) * 0.7 + noise(x * 5.1, z * 5.1) * 0.3, 1.7) * 0.42;
  return mix(FLAT + hills, SEA - 0.07, step(r, edge - 0.42, edge));
}

const tint = (g: THREE.BufferGeometry, color: THREE.ColorRepresentation) => {
  const n = g.index ? g.toNonIndexed() : g, c = new THREE.Color(color), a = new Float32Array(n.getAttribute('position').count * 3);
  for (let i = 0; i < a.length; i += 3) { a[i] = c.r; a[i + 1] = c.g; a[i + 2] = c.b; }
  n.setAttribute('color', new THREE.BufferAttribute(a, 3)); n.deleteAttribute('uv');
  n.computeVertexNormals(); // köşeler paylaşılmadığı için yüzler düz görünür
  return n;
};
const join = (...g: THREE.BufferGeometry[]) => { const m = mergeGeometries(g)!; for (const x of g) x.dispose(); return m; };
/** Boyu 1 olan ağaçlar; hem adada hem sokakta kullanılır. */
export function treeShape(kind: 'pine' | 'leaf', color: THREE.ColorRepresentation, trunk: THREE.ColorRepresentation = '#7a5a40'): THREE.BufferGeometry {
  const stem = tint(new THREE.CylinderGeometry(0.05, 0.07, 0.35, 5).translate(0, 0.17, 0), trunk);
  return kind === 'pine'
    ? join(stem, tint(new THREE.ConeGeometry(0.3, 0.55, 6).translate(0, 0.52, 0), color), tint(new THREE.ConeGeometry(0.2, 0.45, 6).translate(0, 0.78, 0), new THREE.Color(color).offsetHSL(0, 0, 0.04)))
    : join(stem, tint(new THREE.IcosahedronGeometry(0.33, 0).translate(0, 0.62, 0), color), tint(new THREE.IcosahedronGeometry(0.2, 0).translate(0.16, 0.8, 0.05), new THREE.Color(color).offsetHSL(0, 0, 0.05)));
}

const O = new THREE.Object3D(), C = new THREE.Color();
interface Cloud { a: number; r: number; y: number; size: number; show: number }

export class Surroundings {
  readonly group = new THREE.Group();
  private readonly solid = new THREE.MeshLambertMaterial({ vertexColors: true });
  private readonly glow = new THREE.MeshBasicMaterial({ color: '#ffd27a' });
  private readonly wing = new THREE.MeshBasicMaterial({ color: '#3c4650', side: THREE.DoubleSide });
  private readonly water = new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, toneMapped: false,
    uniforms: { deep: { value: new THREE.Color() }, near: { value: new THREE.Color() }, t: { value: 0 }, dim: { value: new THREE.Color('#fff') }, far: { value: 1 } },
    vertexShader: 'varying vec2 p; void main(){ p=position.xz; gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.0); }',
    fragmentShader: `varying vec2 p; uniform vec3 deep,near,dim; uniform float t,far;
      void main(){ float r=length(p); vec3 c=mix(near,deep,smoothstep(1.9,3.1,r));
      float w=sin(p.x*34.0+sin(p.y*13.0+t*0.5)*1.6)*sin(p.y*41.0+sin(p.x*9.0-t*0.4)*1.4+t*0.3);
      c+=smoothstep(0.86,0.97,w)*0.16*(1.0-smoothstep(1.2,3.6,far));
      gl_FragColor=vec4(c*dim,1.0-smoothstep(6.0,12.5,r));
      #include <colorspace_fragment>
      }`,
  });
  private key = ''; private time = 0; private clouds: Cloud[] = [];
  private cloudMesh?: THREE.InstancedMesh; private birds?: THREE.InstancedMesh; private boats?: THREE.InstancedMesh; private cars?: THREE.InstancedMesh;
  private blades?: THREE.InstancedMesh; private balloons?: THREE.InstancedMesh; private lamps?: THREE.InstancedMesh; private mills: THREE.Vector3[] = [];

  constructor(scene: THREE.Scene) { this.group.visible = false; scene.add(this.group); }

  /** Görünüşü tema, kar ve kaliteye göre kurar; değişen yoksa yalnız ışığı ayarlar. Şehir yenilenince yeniden kurulmaz. */
  dress(theme: string, snow: number, quality: Quality, side: number, night: number, light: THREE.Color) {
    this.group.scale.setScalar(side);
    const key = `${theme}|${snow > 0.3}|${quality}`;
    if (key !== this.key) { this.key = key; this.build(LAND[theme] ?? LAND['miniature']!, snow > 0.3 && theme !== 'winter', quality); this.move(0); }
    this.glow.color.set('#5b5f63').lerp(C.set('#ffd98a'), night);
    this.wing.color.set('#3c4650').lerp(C.set('#1a2438'), night);
    (this.water.uniforms['dim']!.value as THREE.Color).set('#ffffff').lerp(light, 0.25 + night * 0.35).multiplyScalar(1 - night * 0.45);
  }

  /** Şehirden sonra çizilir: binaların arkasında kalan arazi hiç boyanmaz. */
  private add<T extends THREE.Object3D>(o: T): T { o.renderOrder = 4; this.group.add(o); return o; }
  private many(g: THREE.BufferGeometry, n: number, m: THREE.Material = this.solid) {
    const i = new THREE.InstancedMesh(g, m, n); i.frustumCulled = false; return this.add(i);
  }

  private build(l: Land, snowy: boolean, quality: Quality) {
    for (const o of [...this.group.children]) { this.group.remove(o); (o as THREE.Mesh).geometry.dispose(); if (o instanceof THREE.InstancedMesh) o.dispose(); }
    const white = (hex: string, k = 0.75) => new THREE.Color(hex).lerp(new THREE.Color('#f2f6f8'), snowy ? k : 0);
    const u = this.water.uniforms; (u['deep']!.value as THREE.Color).set(l.sea); (u['near']!.value as THREE.Color).set(l.shallow);
    this.add(new THREE.Mesh(new THREE.CircleGeometry(12.5, 72).rotateX(-Math.PI / 2), this.water)).position.y = SEA;
    this.add(new THREE.Mesh(this.land(l, white), this.solid));

    // Çevre yolu ve şehre giren dört yol.
    const road = white(l.road, 0.35), spoke = (turn: number) => tint(new THREE.PlaneGeometry(0.035, RING - 0.53).rotateX(-Math.PI / 2).translate(0, 0, (RING + 0.53) / 2).rotateY(turn), road);
    this.add(new THREE.Mesh(join(tint(new THREE.RingGeometry(RING - 0.018, RING + 0.018, 96).rotateX(-Math.PI / 2), road), ...[0, 1, 2, 3].map((k) => spoke((k * Math.PI) / 2))), this.solid)).position.y = FLAT + 0.0025;

    let seed = 7; const rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
    const spots: { x: number; y: number; z: number; pine: boolean; s: number }[] = [];
    for (let i = 0; i < TREES[quality] * 9 && spots.length < TREES[quality]; i++) {
      const a = rnd() * 6.2832, r = 0.62 + Math.sqrt(rnd()) * 1.7, x = Math.cos(a) * r, z = Math.sin(a) * r, y = landHeight(x, z), wood = noise(x * 3.7 + 20, z * 3.7);
      if (Math.max(Math.abs(x), Math.abs(z)) < 0.6 || Math.abs(r - RING) < 0.035 || r < RING && Math.min(Math.abs(x), Math.abs(z)) < 0.04 || y < SEA + 0.022 || wood < 0.44 + rnd() * 0.16) continue;
      spots.push({ x, y, z, pine: y > 0.03 || wood > 0.7, s: 0.02 + rnd() * 0.017 });
    }
    for (const pine of [true, false]) {
      const own = spots.filter((s) => s.pine === pine), m = this.many(treeShape(pine ? 'pine' : 'leaf', white(pine ? l.pine : l.leaf, 0.6)), Math.max(1, own.length));
      m.count = own.length;
      own.forEach((s, i) => { O.position.set(s.x, s.y - 0.001, s.z); O.rotation.set(0, i, 0); O.scale.setScalar(s.s * (pine ? 1.25 : 1)); O.updateMatrix(); m.setMatrixAt(i, O.matrix); m.setColorAt(i, C.setScalar(0.88 + (i % 7) * 0.03)); });
    }

    // Rüzgâr gülleri tepelerde, deniz feneri kıyıda.
    this.mills = [0.55, 0.8, 1.05, 3.6, 3.85].map((a, i) => { const r = 1.36 + (i % 2) * 0.13, x = Math.cos(a) * r, z = Math.sin(a) * r; return new THREE.Vector3(x, landHeight(x, z), z); });
    const pole = this.many(tint(new THREE.CylinderGeometry(0.0025, 0.0045, 0.17, 6).translate(0, 0.085, 0), '#eef0ee'), this.mills.length);
    this.mills.forEach((p, i) => { O.position.copy(p); O.rotation.set(0, 0, 0); O.scale.setScalar(1); O.updateMatrix(); pole.setMatrixAt(i, O.matrix); });
    const blade = (k: number) => tint(new THREE.BoxGeometry(0.006, 0.075, 0.0015).translate(0, 0.04, 0).rotateZ((k * 2 * Math.PI) / 3), '#f7f7f4');
    this.blades = this.many(join(blade(0), blade(1), blade(2)), this.mills.length);
    const la = 5.3, lr = coast(Math.cos(la), Math.sin(la), 1) - 0.3, tower = new THREE.Vector3(Math.cos(la) * lr, landHeight(Math.cos(la) * lr, Math.sin(la) * lr), Math.sin(la) * lr);
    this.add(new THREE.Mesh(join(tint(new THREE.CylinderGeometry(0.012, 0.018, 0.1, 10).translate(0, 0.05, 0), '#f4efe6'), tint(new THREE.CylinderGeometry(0.0142, 0.0158, 0.022, 10).translate(0, 0.05, 0), '#c8553d'), tint(new THREE.ConeGeometry(0.014, 0.014, 10).translate(0, 0.121, 0), '#c8553d')), this.solid)).position.copy(tower);
    this.add(new THREE.Mesh(new THREE.CylinderGeometry(0.009, 0.009, 0.014, 10), this.glow)).position.copy(tower).y += 0.107;
    this.lamps = this.many(new THREE.OctahedronGeometry(0.0032), 48, this.glow);
    for (let i = 0; i < 48; i++) { const a = ((i + 0.5) / 48) * 6.2832; O.position.set(Math.cos(a) * (RING + 0.026), FLAT + 0.018, Math.sin(a) * (RING + 0.026)); O.rotation.set(0, 0, 0); O.scale.setScalar(1); O.updateMatrix(); this.lamps.setMatrixAt(i, O.matrix); }

    this.cars = this.many(tint(new THREE.BoxGeometry(0.0055, 0.0045, 0.012).translate(0, 0.004, 0), '#fff'), 34);
    for (let i = 0; i < 34; i++) this.cars.setColorAt(i, C.set(['#c8553d', '#f4efe2', '#5b8aa6', '#e8a33d', '#2d3338'][i % 5]!));
    this.boats = this.many(join(tint(new THREE.BoxGeometry(0.014, 0.008, 0.042).translate(0, 0.003, 0), '#8b5a3c'), tint(new THREE.ConeGeometry(0.02, 0.05, 3).scale(0.25, 1, 1).translate(0, 0.036, 0), '#fbf7ec')), 8);
    this.balloons = this.many(join(tint(new THREE.SphereGeometry(0.034, 10, 8).scale(1, 1.15, 1).translate(0, 0.05, 0), '#fff'), tint(new THREE.BoxGeometry(0.012, 0.01, 0.012), '#7a5a40')), 3);
    ['#e0654c', '#f0b24a', '#6aa5bd'].forEach((c, i) => this.balloons!.setColorAt(i, C.set(c)));
    const v = new THREE.BufferGeometry(); v.setAttribute('position', new THREE.Float32BufferAttribute([0, 0, 0.004, 0, 0, -0.004, 0.013, 0.006, -0.003, 0, 0, 0.004, -0.013, 0.006, -0.003, 0, 0, -0.004], 3));
    this.birds = this.many(v, 24, this.wing);

    this.clouds = Array.from({ length: 13 }, (_, i) => ({ a: i * 2.39996, r: 1.25 + (i % 5) * 0.32, y: 0.5 + (i % 4) * 0.06, size: 0.05 + (i % 3) * 0.018, show: 1 }));
    this.cloudMesh = this.many(tint(new THREE.IcosahedronGeometry(1, 1), l.cloud), this.clouds.length * 5);
  }

  private land(l: Land, white: (hex: string, k?: number) => THREE.Color): THREE.BufferGeometry {
    const rings = 34, seg = 112, at: number[] = [], index: number[] = [];
    for (let i = 0; i <= rings; i++) for (let k = 0; k < seg; k++) {
      const r = 0.5 + 2.1 * Math.pow(i / rings, 1.05), a = ((k + (i % 2) * 0.5) / seg) * 6.2832, x = Math.cos(a) * r, z = Math.sin(a) * r;
      at.push(x, landHeight(x, z), z);
      if (i < rings) { const n = (k + 1) % seg, p = i * seg + k, q = i * seg + n, up = p + seg, un = q + seg; if (i % 2) index.push(p, q, un, p, un, up); else index.push(p, q, up, q, un, up); }
    }
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(at, 3)); g.setIndex(index);
    const n = g.toNonIndexed(), p = n.getAttribute('position'), col = new Float32Array(p.count * 3);
    const grass = white(l.grass), field = white(l.field), sand = white(l.sand, 0.25), rock = white(l.rock, 0.5);
    for (let i = 0; i < p.count; i += 3) {
      const x = (p.getX(i) + p.getX(i + 1) + p.getX(i + 2)) / 3, y = (p.getY(i) + p.getY(i + 1) + p.getY(i + 2)) / 3, z = (p.getZ(i) + p.getZ(i + 1) + p.getZ(i + 2)) / 3;
      C.copy(y < SEA + 0.018 ? sand : y > 0.15 ? rock : noise(x * 4 + 50, z * 4) > 0.7 && y < 0.03 ? field : grass).multiplyScalar(0.95 + hash(x, z) * 0.1);
      for (let k = 0; k < 3; k++) { col[(i + k) * 3] = C.r; col[(i + k) * 3 + 1] = C.g; col[(i + k) * 3 + 2] = C.b; }
    }
    n.setAttribute('color', new THREE.BufferAttribute(col, 3)); n.computeVertexNormals(); g.dispose();
    return n;
  }

  /** Kamera adanın içine girmesin diye bir noktadaki zemin, dünya ölçüsünde. */
  floor(x: number, z: number, side: number) { return this.group.visible ? (landHeight(x / side, z / side) + 0.02) * side : 0; }

  move(dt: number, cam?: CityCamera) {
    this.time += dt; const t = this.time;
    this.water.uniforms['t']!.value = t; if (cam) this.water.uniforms['far']!.value = cam.distance / cam.side;
    const put = (m: THREE.InstancedMesh | undefined, n: number, f: (i: number) => void) => { if (!m) return; for (let i = 0; i < n; i++) { O.rotation.set(0, 0, 0); O.scale.setScalar(1); f(i); O.updateMatrix(); m.setMatrixAt(i, O.matrix); } m.instanceMatrix.needsUpdate = true; };
    put(this.blades, this.mills.length, (i) => { const p = this.mills[i]!; O.position.set(p.x, p.y + 0.17, p.z + 0.006); O.rotation.z = t * (0.8 + i * 0.07) + i; });
    put(this.cars, 34, (i) => { const d = i % 2 ? 1 : -1, a = (i / 34) * 6.2832 + d * t * 0.018, r = RING + d * 0.008; O.position.set(Math.cos(a) * r, FLAT + 0.003, Math.sin(a) * r); O.rotation.y = -a; });
    put(this.boats, 8, (i) => { const r = 2.75 + (i % 4) * 0.24, a = i * 0.83 + (i % 2 ? 1 : -1) * t * 0.004; O.position.set(Math.cos(a) * r, SEA + Math.sin(t + i) * 0.001, Math.sin(a) * r); O.rotation.set(Math.sin(t * 0.8 + i) * 0.05, -a + (i % 2 ? Math.PI : 0), Math.sin(t * 0.6 + i) * 0.07); });
    const away = cam ? Math.hypot(cam.position.x, cam.position.z) / cam.side : 0, toCam = cam ? Math.atan2(cam.position.z, cam.position.x) : 0;
    // Kamerayla şehir arasına giren küçülüp kaybolur, şehri örtmez.
    const clear = (a: number, r: number) => cam?.walking || away < r - 0.15 ? 1 : step(Math.abs(Math.atan2(Math.sin(a - toCam), Math.cos(a - toCam))), 0.45, 0.8);
    put(this.balloons, 3, (i) => { const a = 2.2 + i * 1.9 + t * 0.003, r = 1.25 + i * 0.16; O.position.set(Math.cos(a) * r, 0.36 + i * 0.05 + Math.sin(t * 0.25 + i * 2) * 0.015, Math.sin(a) * r); O.scale.setScalar(Math.max(0.0001, clear(a, r))); });
    put(this.birds, 24, (i) => {
      const f = Math.floor(i / 8), k = i % 8, dir = f % 2 ? -1 : 1, a = f * 2.1 + dir * t * 0.05, r = 0.7 + f * 0.24, w = ((k + 1) >> 1) * (k % 2 ? 1 : -1), back = Math.abs(w) * 0.02 * dir;
      O.position.set(Math.cos(a - back) * (r + w * 0.016), 0.33 + f * 0.05 + Math.sin(t * 0.7 + k) * 0.003, Math.sin(a - back) * (r + w * 0.016));
      O.rotation.y = -a + (dir > 0 ? 0 : Math.PI); const z = Math.max(0.0001, 0.75 * clear(a, r)); O.scale.set(z, z * (Math.sin(t * 7 + k * 1.3) * 1.2 + 0.2), z);
    });
    for (const c of this.clouds) {
      const wanted = clear(c.a + t * 0.004, c.r) > 0.9 ? 1 : 0;
      c.show = dt === 0 ? wanted : c.show + THREE.MathUtils.clamp(wanted - c.show, -dt * 1.6, dt * 0.8);
    }
    put(this.cloudMesh, this.clouds.length * 5, (i) => {
      const c = this.clouds[Math.floor(i / 5)]!, k = i % 5, a = c.a + t * 0.004, s = c.size * [1, 0.78, 0.7, 0.55, 0.5][k]! * Math.max(0.0001, c.show);
      O.position.set(Math.cos(a) * c.r + [0, 0.9, -0.85, 1.6, -1.5][k]! * c.size, c.y + [0, -0.12, -0.1, -0.22, -0.2][k]! * c.size, Math.sin(a) * c.r + [0, 0.25, -0.2, -0.1, 0.2][k]! * c.size);
      O.scale.set(s * 1.15, s * 0.62, s);
    });
  }
}
