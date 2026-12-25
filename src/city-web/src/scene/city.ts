import * as THREE from 'three';
import { Flag, type Building, type City, type District } from '../packet';
import { CityCamera } from './camera';
import { buildApartmentDetail, buildCrane, buildDetails, buildVines } from './geometry';
import { buildingMaterial, depthMaterial, shared } from './materials';
import { AGE_COLORS, COLOR_BLIND, REMOVABLE_COLORS, SIZE_COLORS, THEMES, ageBucket, sizeBucket } from './themes';
import { Ambience } from './ambience';
import { Effects } from './effects';
import { LAND, Surroundings } from './surroundings';
import { Streets } from './streets';
import { Town } from './town';
import { Fireworks, seasonOf, type Holiday } from './season';
import { Car } from './car';

export type Quality = 'low' | 'medium' | 'high';
export type ColorMode = 'type' | 'age' | 'size' | 'removable';
export interface SceneSettings {
  theme: string; quality: Quality | 'auto'; colorMode: ColorMode; colorBlind: boolean; reduceMotion: boolean;
  dayNight: boolean; weather: boolean; traffic: boolean; scenery: boolean; battery: boolean; fill: number; hour?: number; month?: number; holiday?: Holiday;
}
const DETAIL_LIMIT: Record<Quality, number> = { low: 150, medium: 900, high: 2600 };
const PLATE = 0.22;
const M = new THREE.Matrix4(), C = new THREE.Color();
/** Tabanı olmayan birim kutu: alt yüz hiç görünmez. */
function openBox(): THREE.BufferGeometry {
  const g = new THREE.BoxGeometry(1, 1, 1).translate(0, 0.5, 0), at = Array.from(g.index!.array);
  g.setIndex([...at.slice(0, 18), ...at.slice(24)]); g.clearGroups();
  return g;
}

export class CityScene {
  readonly renderer: THREE.WebGLRenderer;
  readonly scene = new THREE.Scene();
  readonly cam: CityCamera;
  city?: City;
  baseY: Float32Array = new Float32Array();
  settings: SceneSettings = { theme: 'miniature', quality: 'auto', colorMode: 'type', colorBlind: false, reduceMotion: false, dayNight: true, weather: true, traffic: true, scenery: true, battery: false, fill: 0 };
  quality: Quality = 'medium';
  readonly effects: Effects;
  readonly ambience: Ambience;
  readonly surroundings: Surroundings; private readonly streets: Streets; private readonly town: Town; private readonly fireworks: Fireworks; readonly car: Car; private night = 0; private drifted = 0; private towned = 0;
  private density = 0;
  onFrame = () => {}; onTick = () => {};
  /** Bina renkleri değişince çağrılır. */
  onPaint = () => {};
  onQuality = (_: Quality) => {};
  fps = 0; paused = false; photo = false; width = 1; height = 1;

  private readonly bodyMaterial = buildingMaterial(false, 0.8); private readonly bodyDepth = depthMaterial(false);
  private readonly ground = new THREE.MeshLambertMaterial(); private readonly boardMaterial = new THREE.MeshLambertMaterial(); private readonly wallMaterial = new THREE.MeshLambertMaterial({ color: '#5d6167' });
  private readonly mistMaterial = new THREE.MeshBasicMaterial({ color: '#dfe5e8', transparent: true, opacity: 0.42, depthWrite: false });
  private body?: THREE.InstancedMesh; private plates?: THREE.InstancedMesh; private walls?: THREE.InstancedMesh; private mist?: THREE.InstancedMesh;
  private bridges?: THREE.InstancedMesh;
  private info = new Float32Array();
  private readonly details: THREE.InstancedMesh[] = [];
  private readonly sun = new THREE.DirectionalLight('#fff', 2.6);
  private readonly sky = new THREE.HemisphereLight('#cfe3ee', '#8a7f6c', 1.3);
  readonly root = new THREE.Group();
  private board?: THREE.Mesh;
  private dirty = true; private detailDirty = true; private lastDetail = 0; private last = 0; private frames = 0; private frameStart = 0; private slow = 0; private fast = 0;
  /** Yalnız vurgu, araba ya da hava kımıldıyor: 30 kare yeter. */
  private lazy = false;
  private highlight?: Set<number>; private groups?: Map<number, number>; private delta?: Map<number, number>;
  selected = -1; hovered = -1;
  private hidden = new Set<number>();
  private grid = new Map<number, number[]>(); private cell = 4;

  constructor(readonly canvas: HTMLCanvasElement) {
    this.renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance', preserveDrawingBuffer: false });
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFShadowMap;
    this.renderer.shadowMap.autoUpdate = false;
    this.renderer.toneMapping = THREE.ACESFilmicToneMapping;
    this.cam = new CityCamera(canvas);
    this.scene.add(this.root, this.sun, this.sun.target, this.sky);
    this.sun.castShadow = true;
    this.effects = new Effects(this.scene);
    this.ambience = new Ambience(this.scene);
    this.town = new Town(this.scene); this.fireworks = new Fireworks(this.scene); this.car = new Car(this.scene);
    this.surroundings = new Surroundings(this.scene); this.streets = new Streets(this.scene);
    this.cam.floor = (x, z) => this.surroundings.floor(x, z, this.cam.side);
    const geometries = [...buildDetails(), buildApartmentDetail(), buildVines(), buildCrane()];
    for (const g of geometries) {
      const max = DETAIL_LIMIT.high;
      g.setAttribute('aInfo', new THREE.InstancedBufferAttribute(new Float32Array(max * 4), 4).setUsage(THREE.DynamicDrawUsage));
      const mesh = new THREE.InstancedMesh(g, buildingMaterial(true, 0.8), max);
      mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
      mesh.customDepthMaterial = depthMaterial(true);
      mesh.count = 0; mesh.frustumCulled = false; mesh.castShadow = true; mesh.receiveShadow = true;
      this.details.push(mesh); this.scene.add(mesh);
    }
    new ResizeObserver(() => this.resize()).observe(canvas.parentElement!);
    this.resize();
    requestAnimationFrame((t) => this.frame(t));
  }

  get theme() { return THEMES[this.settings.theme] ?? THEMES['miniature']!; }

  resize() {
    const p = this.canvas.parentElement!, w = Math.max(1, p.clientWidth), h = Math.max(1, p.clientHeight);
    this.width = w; this.height = h;
    const ratio = Math.min(devicePixelRatio, this.quality === 'high' ? 2 : this.quality === 'medium' ? 1.25 : 0.85);
    this.renderer.setPixelRatio(ratio);
    this.renderer.setSize(w, h, false);
    this.cam.camera.aspect = w / h; this.cam.camera.updateProjectionMatrix();
    this.invalidate();
  }
  invalidate() { this.dirty = true; }

  apply(s: Partial<SceneSettings>) {
    const before = this.settings;
    this.settings = { ...before, ...s };
    this.cam.reduceMotion = this.settings.reduceMotion;
    this.setQuality(this.settings.quality === 'auto' ? this.quality : this.settings.quality);
    if (this.city && (before.theme !== this.settings.theme)) this.build(this.city, true);
    else this.paint();
    this.light();
  }

  private setQuality(q: Quality) {
    if (this.settings.battery && q === 'high') q = 'medium';
    const changed = q !== this.quality;
    this.quality = q;
    const size = { low: 0, medium: 2048, high: 4096 }[q];
    this.sun.castShadow = size > 0;
    if (size && this.sun.shadow.mapSize.x !== size) { this.sun.shadow.mapSize.set(size, size); this.shadowTarget(size); }
    if (changed) { this.resize(); this.onQuality(q); }
    this.detailDirty = true; this.renderer.shadowMap.needsUpdate = true;
  }

  /** Gölgede yalnız derinlik okunur. three'nin varsayılan renk katmanı piksel başına 4 bayt boşa tutar, burada 1 bayttır. */
  private shadowTarget(size: number) {
    this.sun.shadow.map?.depthTexture?.dispose(); this.sun.shadow.map?.dispose();
    const depth = new THREE.DepthTexture(size, size, THREE.UnsignedIntType);
    depth.compareFunction = THREE.LessEqualCompare; depth.minFilter = depth.magFilter = THREE.LinearFilter;
    this.sun.shadow.map = new THREE.WebGLRenderTarget(size, size, { format: THREE.RedFormat, depthTexture: depth });
  }

  /** Gelen planı sahneye kurar. Aynı kökün yenisi gelirse kamera yerinde kalır. */
  build(city: City, keepCamera: boolean) {
    this.city = city;
    this.hovered = -1; this.selected = -1; this.hidden.clear();
    this.highlight = undefined; this.groups = undefined; this.delta = undefined;
    // Malzemeler saklanır: her yeni planda gölgelendirici yeniden derlenirse sahne takılır.
    for (const m of [this.plates, this.walls, this.mist, this.bridges]) if (m) { this.root.remove(m); m.geometry.dispose(); m.dispose(); }
    this.bridges?.material && (this.bridges.material as THREE.Material).dispose();
    this.bridges = undefined;
    this.buildGround(city);
    const n = city.buildings.length;
    let body = this.body;
    if (!body || body.instanceMatrix.count < n) {
      if (body) { this.root.remove(body); body.geometry.dispose(); body.dispose(); }
      const room = Math.max(64, Math.ceil(n * 1.3)), g = openBox();
      this.info = new Float32Array(room * 4);
      g.setAttribute('aInfo', new THREE.InstancedBufferAttribute(this.info, 4));
      body = new THREE.InstancedMesh(g, this.bodyMaterial, room);
      body.castShadow = true; body.receiveShadow = true; body.frustumCulled = false; body.customDepthMaterial = this.bodyDepth;
      this.root.add(body);
    }
    this.bodyMaterial.roughness = this.theme.roughness; body.count = n; body.instanceMatrix.needsUpdate = true;
    this.baseY = new Float32Array(n);
    this.grid.clear(); this.cell = Math.max(2, city.side / 120);
    for (const b of city.buildings) {
      const dist = city.districts[b.district];
      this.baseY[b.index] = dist ? this.plateTop(dist.depth) : 0;
      body.setMatrixAt(b.index, this.matrixOf(b, M));
      for (let x = Math.floor(b.x / this.cell); x <= Math.floor((b.x + b.w) / this.cell); x++)
        for (let z = Math.floor(b.z / this.cell); z <= Math.floor((b.z + b.d) / this.cell); z++) {
          const k = x * 100003 + z, a = this.grid.get(k);
          if (a) a.push(b.index); else this.grid.set(k, [b.index]);
        }
    }
    this.body = body;
    this.cam.side = city.side;
    if (!keepCamera) this.cam.home(true);
    this.paint(); this.light();
    this.ambience.build(city, this.theme, (d) => this.plateTop(d));
  }

  plateTop(depth: number) { return PLATE * (Math.min(depth, 12) + 1); }

  matrixOf(b: Building, m: THREE.Matrix4, grow = 1): THREE.Matrix4 {
    const w = Math.max(b.w, 0.01), d = Math.max(b.d, 0.01), h = Math.max(b.h * grow, 0.01);
    return m.set(w, 0, 0, b.x + b.w / 2, 0, h, 0, this.baseY[b.index]!, 0, 0, d, b.z + b.d / 2, 0, 0, 0, 1);
  }

  private buildGround(city: City) {
    const t = this.theme;
    if (this.board) { this.root.remove(this.board); this.board.geometry.dispose(); }
    const s = city.side;
    this.board = new THREE.Mesh(new THREE.BoxGeometry(s * 1.08, s * 0.035, s * 1.08), this.boardMaterial);
    this.boardMaterial.color.set(t.board); this.board.renderOrder = 2;
    this.board.position.y = -s * 0.0176; this.board.receiveShadow = true;
    this.root.add(this.board);
    const box = openBox();
    const nd = city.districts.length, plates = new THREE.InstancedMesh(box, this.ground, Math.max(1, nd));
    const guarded: District[] = [], foggy: { x: number; z: number; w: number; d: number; y: number }[] = [];
    for (const d of city.districts) {
      const top = this.plateTop(d.depth);
      M.set(d.w, 0, 0, d.x + d.w / 2, 0, top, 0, 0, 0, 0, d.d, d.z + d.d / 2, 0, 0, 0, 1);
      // En üstteki tabla önce çizilir; altında kalanlar derinlik testinde elenir, üst üste boyama olmaz.
      const slot = nd - 1 - d.index;
      plates.setMatrixAt(slot, M);
      C.set(d.depth === 0 ? t.road : t.plate[(d.depth - 1) % t.plate.length]!);
      if (d.flags & Flag.Protected) C.lerp(new THREE.Color('#7b7f86'), 0.55);
      else if (d.flags & Flag.Waste) C.lerp(new THREE.Color('#b58a5a'), 0.5);
      else if (d.flags & Flag.Temporary) C.lerp(new THREE.Color('#7fb0a8'), 0.45);
      plates.setColorAt(slot, C);
      const parent = city.districts[d.parent];
      if (d.flags & Flag.Protected && !(parent && parent.flags & Flag.Protected)) guarded.push(d);
      if (d.flags & Flag.Fog) foggy.push({ ...d, y: top });
    }
    plates.count = nd; plates.renderOrder = 1; plates.receiveShadow = true; plates.frustumCulled = false;
    this.plates = plates; this.root.add(plates);

    // Yasak bölgenin çevresi duvarlıdır.
    const walls = new THREE.InstancedMesh(box.clone(), this.wallMaterial, Math.max(1, guarded.length * 4));
    let i = 0;
    for (const d of guarded) {
      const y = this.plateTop(d.depth), t2 = Math.max(0.12, Math.min(d.w, d.d) * 0.012), h = Math.max(1.2, Math.min(d.w, d.d) * 0.05);
      for (const [x, z, w, dd] of [[d.x + d.w / 2, d.z, d.w, t2], [d.x + d.w / 2, d.z + d.d, d.w, t2], [d.x, d.z + d.d / 2, t2, d.d], [d.x + d.w, d.z + d.d / 2, t2, d.d]] as const)
        walls.setMatrixAt(i++, M.set(w, 0, 0, x, 0, h, 0, y, 0, 0, dd, z, 0, 0, 0, 1));
    }
    walls.count = i; walls.castShadow = true; walls.frustumCulled = false;
    this.walls = walls; this.root.add(walls);

    for (const b of city.buildings) if (b.flags & Flag.Fog) foggy.push({ x: b.x, z: b.z, w: b.w, d: b.d, y: this.plateTop(city.districts[b.district]?.depth ?? 0) });
    const mist = new THREE.InstancedMesh(new THREE.SphereGeometry(0.62, 14, 8), this.mistMaterial, Math.max(1, foggy.length));
    foggy.forEach((f, k) => mist.setMatrixAt(k, M.set(f.w, 0, 0, f.x + f.w / 2, 0, Math.max(2, Math.min(f.w, f.d) * 0.5), 0, f.y, 0, 0, f.d, f.z + f.d / 2, 0, 0, 0, 1)));
    mist.count = foggy.length; mist.frustumCulled = false;
    this.mist = mist; this.root.add(mist);
  }

  colorOf(b: Building, out: THREE.Color): THREE.Color {
    const s = this.settings, palette = s.colorBlind ? COLOR_BLIND : this.theme.styles;
    if (this.delta) {
      const v = this.delta.get(b.index);
      return out.set(v === undefined || v === 0 ? '#c9c8c0' : v > 0 ? '#d1495b' : '#3f8f6b');
    }
    const group = this.groups?.get(b.index);
    if (group !== undefined) return out.setHSL((group * 0.381966) % 1, 0.7, 0.55);
    switch (s.colorMode) {
      case 'age': return out.set(AGE_COLORS[ageBucket(b.ageDays)]!);
      case 'size': return out.set(SIZE_COLORS[sizeBucket(b.mb)]!);
      case 'removable': {
        const f = b.flags;
        return out.set(REMOVABLE_COLORS[f & Flag.Protected ? 0 : f & Flag.Waste ? 4 : f & Flag.Temporary ? 3 : f & Flag.Caution ? 1 : 2]!);
      }
      default:
        out.set(b.flags & (Flag.Apartment | Flag.FolderBlock) ? '#cbbfa8' : palette[b.style] ?? palette[0]!);
        // Aynı türden komşular tek parça görünmesin.
        return out.offsetHSL(0, 0, (b.seed - 0.5) * 0.09);
    }
  }

  private infoOf(b: Building, o: Float32Array, at: number) {
    o[at] = b.seed;
    // Yakında kullanılan dosyanın ışığı daha çok yanar (C8).
    o[at + 1] = b.flags & Flag.Cloud ? 0.08 : b.ageDays < 7 ? 0.85 : b.ageDays < 30 ? 0.6 : b.ageDays < 180 ? 0.35 : b.ageDays < 365 ? 0.18 : 0.04;
    o[at + 2] = b.flags & Flag.Abandoned ? 1 : 0;
    const hot = b.index === this.selected ? 1 : b.index === this.hovered ? 0.55 : 0;
    const match = this.highlight?.has(b.index) || this.groups?.has(b.index);
    o[at + 3] = hot ? -hot : this.highlight || this.groups ? (match ? -0.35 : 1) : this.delta && !this.delta.get(b.index) ? 0.7 : 0;
  }

  paint() {
    const { city, body } = this;
    if (!city || !body) return;
    for (const b of city.buildings) { body.setColorAt(b.index, this.colorOf(b, C)); this.infoOf(b, this.info, b.index * 4); }
    if (body.instanceColor) body.instanceColor.needsUpdate = true;
    body.geometry.getAttribute('aInfo').needsUpdate = true;
    this.detailDirty = true; this.invalidate(); this.onPaint();
  }

  setHighlight(set?: Set<number>) { this.highlight = set; this.paint(); }
  /** Mahallelerin farkı eksi sayılı anahtarla gelir: -1 ilk mahalle. */
  setDelta(map?: Map<number, number>) { this.delta = map; this.paint(); }
  /** Büyüme görünümü kapalıysa undefined. */
  deltaOf(key: number) { return this.delta ? (this.delta.get(key) ?? 0) : undefined; }

  /** Aynı grubun binalarını aynı renkle boyar, aralarına ışık köprüsü çeker (K4). */
  setGroups(groups?: number[][]) {
    if (this.bridges) { this.root.remove(this.bridges); this.bridges.dispose(); this.bridges = undefined; }
    this.groups = undefined;
    if (groups && this.city) {
      this.groups = new Map();
      const spans: [Building, Building, number][] = [];
      groups.forEach((g, i) => { g.forEach((b) => this.groups!.set(b, i)); for (let k = 1; k < g.length && spans.length < 1500; k++) spans.push([this.city!.buildings[g[k - 1]!]!, this.city!.buildings[g[k]!]!, i]); });
      const seg = 10, mesh = new THREE.InstancedMesh(new THREE.BoxGeometry(1, 1, 1), new THREE.MeshBasicMaterial({ transparent: true, opacity: 0.8 }), Math.max(1, spans.length * seg));
      let n = 0;
      const a = new THREE.Vector3(), b = new THREE.Vector3(), q = new THREE.Quaternion(), z = new THREE.Vector3(0, 0, 1);
      for (const [p, r, i] of spans) {
        if (p === r) continue;
        const from = this.topOf(p), to = this.topOf(r), span = from.distanceTo(to), rise = 2 + span * 0.22;
        const at = (t: number, v: THREE.Vector3) => { v.lerpVectors(from, to, t); v.y += Math.sin(t * Math.PI) * rise; return v; };
        for (let k = 0; k < seg; k++) {
          at(k / seg, a); at((k + 1) / seg, b);
          const len = a.distanceTo(b); q.setFromUnitVectors(z, b.clone().sub(a).normalize());
          const w = Math.max(0.08, this.city.side * 0.0012);
          mesh.setMatrixAt(n, new THREE.Matrix4().compose(a.clone().add(b).multiplyScalar(0.5), q, new THREE.Vector3(w, w, len)));
          mesh.setColorAt(n++, C.setHSL((i * 0.381966) % 1, 0.85, 0.65));
        }
      }
      mesh.count = n; mesh.frustumCulled = false; this.bridges = mesh; this.root.add(mesh);
    }
    this.paint();
  }

  topOf(b: Building) { return new THREE.Vector3(b.x + b.w / 2, this.baseY[b.index]! + b.h, b.z + b.d / 2); }

  select(index: number) { if (index !== this.selected) { const o = this.selected; this.selected = index; this.touch(o); this.touch(index); } }
  hover(index: number) { if (index !== this.hovered) { const o = this.hovered; this.hovered = index; this.touch(o); this.touch(index); } }
  private touch(i: number) {
    const b = this.city?.buildings[i]; if (!b || !this.body) return;
    this.infoOf(b, this.info, i * 4);
    this.body.geometry.getAttribute('aInfo').needsUpdate = true; this.detailDirty = true; this.invalidate();
  }

  setGrow(index: number, grow: number) {
    const b = this.city?.buildings[index]; if (!b || !this.body) return;
    if (grow <= 0) this.hidden.add(index); else this.hidden.delete(index);
    this.body.setMatrixAt(index, this.matrixOf(b, M, grow)); this.body.instanceMatrix.needsUpdate = true; this.invalidate();
  }

  flyToBuilding(b: Building) {
    const size = Math.max(b.w, b.d, b.h * 0.8);
    this.cam.flyTo(b.x + b.w / 2, this.baseY[b.index]! + b.h * 0.4, b.z + b.d / 2, Math.max(9, size * 5), 1.02);
  }
  /** Bulunulan yere en yakın sokakta yürüyüşe başlar (B2). */
  walk() {
    const from = this.cam.target, step = Math.max(0.4, this.cell / 4); let best = new THREE.Vector3(from.x, 0, from.z);
    // Önce geniş sokak aranır, bulunamazsa daralan boşluğa razı olunur.
    search: for (const room of [1.4, 0.8, 0.4]) for (let r = 0; r < 160; r++) for (let a = 0, n = r ? 6 * r : 1; a < n; a++) {
      const x = from.x + Math.cos((a / n) * 6.2832) * r * step, z = from.z + Math.sin((a / n) * 6.2832) * r * step, half = this.cam.side / 2;
      if (Math.abs(x) < half && Math.abs(z) < half && [[0, 0], [1, 0], [-1, 0], [0, 1], [0, -1], [0.7, 0.7], [-0.7, 0.7], [0.7, -0.7], [-0.7, -0.7]].every(([dx, dz]) => this.buildingAt(x + dx! * room, z + dz! * room) < 0)) { best = new THREE.Vector3(x, 0, z); break search; }
    }
    // Duvara değil, sokağın en uzun göründüğü yöne bakılır.
    let yaw = this.cam.azimuth, far = 0;
    for (let k = 0; k < 24; k++) {
      const a = (k / 24) * 6.2832; let r = 0.5; const half = this.cam.side / 2;
      while (r < 60) { const x = best.x - Math.sin(a) * r, z = best.z - Math.cos(a) * r; if (Math.abs(x) > half || Math.abs(z) > half || this.buildingAt(x, z) >= 0) break; r += 0.5; }
      const x = best.x - Math.sin(a) * r, z = best.z - Math.cos(a) * r, open = Math.abs(x) > half || Math.abs(z) > half; if (open) r *= 0.5;
      if (r > far) { far = r; yaw = a; }
    }
    const d = this.districtAt(best.x, best.z);
    this.cam.enterWalk(best.x, this.plateTop(d?.depth ?? 0) + 1.1, best.z, yaw);
  }
  /** Şehir gelmeden önce gölgelendiricileri derler, ilk şehir takılmadan görünür. */
  warmUp() {
    const one = { rootId: 0, side: 10, districts: [{ index: 0, id: 0, parent: -1, flags: Flag.Protected | Flag.Fog, depth: 0, mb: 1, count: 1, name: '', x: -5, z: -5, w: 10, d: 10 }],
      buildings: [{ index: 0, id: 0, x: 0, z: 0, w: 1, d: 1, h: 1, flags: 0, style: 1, mb: 1, ageDays: 0, count: 1, name: '', district: 0, seed: 0 }] } as City;
    this.build(one, false); this.cam.update(0, () => false); this.cam.camera.updateMatrixWorld(); this.updateDetails();
    this.renderer.shadowMap.needsUpdate = true; this.renderer.render(this.scene, this.cam.camera); this.city = undefined; this.body!.count = 0; this.grid.clear();
  }
  flyToDistrict(d: District) { this.cam.flyTo(d.x + d.w / 2, 0, d.z + d.d / 2, Math.max(d.w, d.d) * 1.35 + 4, 0.9); }

  /** Işını ızgara üzerinden yürüterek ilk çarpan binayı bulur. */
  pick(x: number, y: number): number {
    const city = this.city; if (!city) return -1;
    const { origin: o, direction: d } = this.cam.ray(x, y).ray;
    let best = Infinity, hit = -1;
    for (const b of city.buildings) {
      if (this.hidden.has(b.index)) continue;
      const y0 = this.baseY[b.index]!;
      const tx1 = (b.x - o.x) / d.x, tx2 = (b.x + b.w - o.x) / d.x, tz1 = (b.z - o.z) / d.z, tz2 = (b.z + b.d - o.z) / d.z, ty1 = (y0 - o.y) / d.y, ty2 = (y0 + b.h - o.y) / d.y;
      const near = Math.max(Math.min(tx1, tx2), Math.min(ty1, ty2), Math.min(tz1, tz2)), far = Math.min(Math.max(tx1, tx2), Math.max(ty1, ty2), Math.max(tz1, tz2));
      if (far >= Math.max(near, 0) && near < best) { best = near; hit = b.index; }
    }
    return hit;
  }
  districtAt(x: number, z: number): District | undefined {
    let best: District | undefined;
    for (const d of this.city?.districts ?? []) if (x >= d.x && x <= d.x + d.w && z >= d.z && z <= d.z + d.d && (!best || d.depth > best.depth)) best = d;
    return best;
  }
  buildingAt(x: number, z: number): number {
    if (!this.city) return -1;
    for (const i of this.grid.get(Math.floor(x / this.cell) * 100003 + Math.floor(z / this.cell)) ?? []) {
      const b = this.city!.buildings[i]!;
      if (!this.hidden.has(i) && x > b.x - 0.12 && x < b.x + b.w + 0.12 && z > b.z - 0.12 && z < b.z + b.d + 0.12) return i;
    }
    return -1;
  }

  /** Güneşi, gökyüzünü ve kirliliği saate ve doluluğa göre ayarlar. */
  light() {
    const t = this.theme, s = this.settings, side = this.city?.side ?? 100;
    const now = new Date(), hour = s.hour ?? (s.dayNight ? now.getHours() + now.getMinutes() / 60 : 13);
    const a = ((hour - 6) / 12) * Math.PI, up = Math.sin(a), day = THREE.MathUtils.smoothstep(up, -0.12, 0.25);
    const low = 1 - THREE.MathUtils.smoothstep(Math.abs(up), 0.05, 0.5);
    shared.uNight.value = 1 - day; shared.uEmissive.value = t.emissive; shared.uSaturation.value = t.saturation;
    shared.uSnow.value = Math.max(t.snow, s.weather && s.theme !== 'space' ? this.ambience.snow : 0);
    const e = Math.max(0.35, Math.abs(up)), dir = new THREE.Vector3(Math.cos(a) * 0.8, e, 0.45).normalize();
    this.sun.position.copy(dir.multiplyScalar(side * 1.6));
    this.sun.color.set(t.sun).lerp(new THREE.Color('#ff9a56'), low * day * 0.65).lerp(new THREE.Color('#8fb0ff'), 1 - day);
    this.sun.intensity = 1.1 + day * 1.85;
    this.sky.color.set(t.ambient).lerp(new THREE.Color('#3b5688'), (1 - day) * 0.75); this.sky.groundColor.set(t.ground).multiplyScalar(0.4 + day * 0.5);
    this.sky.intensity = 1.5;
    const c = this.sun.shadow.camera, r = side * 0.8;
    c.left = c.bottom = -r; c.right = c.top = r; c.near = 1; c.far = side * 4; c.updateProjectionMatrix();
    this.sun.shadow.bias = -0.0006; this.sun.shadow.normalBias = 0.06 * Math.max(1, side / 400);
    const top = new THREE.Color(t.night[0]).lerp(new THREE.Color(t.sky[0]), day), low2 = new THREE.Color(t.night[1]).lerp(new THREE.Color(t.sky[1]), day).lerp(new THREE.Color('#f0a06a'), low * day * 0.45);
    const smog = s.fill >= 0.95 ? 1 : s.fill >= 0.85 ? 0.45 : 0;
    const dirt = new THREE.Color('#9a8f78').multiplyScalar(0.25 + day * 0.75);
    top.lerp(dirt, smog * 0.6); low2.lerp(dirt, smog * 0.75);
    this.ambience.sky(top, low2, s.theme === 'space' ? 1 : 1 - day);
    const name = THEMES[s.theme] ? s.theme : 'miniature', snow = shared.uSnow.value, season = s.weather ? seasonOf(s.month ?? now.getMonth()) : 'summer', still = ['winter', 'space', 'neon', 'desert'].includes(name) || snow > 0.3; this.night = 1 - day;
    this.surroundings.group.visible = s.scenery;
    if (s.scenery) this.surroundings.dress(name, snow, this.quality, side, 1 - day, low2, season, s.holiday);
    this.streets.dress(LAND[name]!.leaf, snow > 0.3 && name !== 'winter', 1 - day, still ? 'summer' : season, s.holiday);
    if (this.city && s.scenery) this.town.build(this, LAND[name]!.leaf);
    this.density = (smog ? 0.35 + smog * 0.75 : 0.12) / side;
    this.scene.fog = new THREE.FogExp2(low2.getHex(), this.density * this.cam.haze);
    this.renderer.toneMappingExposure = 0.95 + (1 - day) * 0.25;
    this.renderer.shadowMap.needsUpdate = true; this.invalidate();
  }

  /** Kameraya yakın ve ekranda yeterince büyük binalara süs verir (S10). */
  private updateDetails() {
    const { city } = this; if (!city) return;
    const p = this.cam.position, limit = DETAIL_LIMIT[this.quality], frustum = new THREE.Frustum().setFromProjectionMatrix(M.multiplyMatrices(this.cam.camera.projectionMatrix, this.cam.camera.matrixWorldInverse));
    const picks: { b: Building; s: number }[] = [], ball = new THREE.Sphere();
    for (const b of city.buildings) {
      const w = b.w < b.d ? b.w : b.d, x = b.x + b.w / 2, z = b.z + b.d / 2, dx = x - p.x, dy = b.h / 2 - p.y, dz = z - p.z, far = Math.max(1, dx * dx + dy * dy + dz * dz);
      if (w * w < 0.000144 * far || this.hidden.has(b.index)) continue;
      ball.center.set(x, b.h / 2, z); ball.radius = Math.max(b.w, b.d, b.h);
      if (frustum.intersectsSphere(ball)) picks.push({ b, s: (w * w) / far });
    }
    if (picks.length > limit) { picks.sort((a, b) => b.s - a.s); picks.length = limit; }
    for (const m of this.details) m.count = 0;
    const add = (k: number, b: Building, tint: THREE.Color) => {
      const m = this.details[k]!, i = m.count++;
      m.setMatrixAt(i, this.matrixOf(b, M)); m.setColorAt(i, tint);
      this.infoOf(b, (m.geometry.getAttribute('aInfo') as THREE.InstancedBufferAttribute).array as Float32Array, i * 4);
    };
    const white = new THREE.Color('#fff');
    for (const { b } of picks) {
      if (this.effects.building.has(b.index) || b.flags & Flag.Downloading) add(12, b, white);
      if (b.flags & (Flag.Apartment | Flag.FolderBlock)) add(10, b, white); else add(b.style, b, white);
      if (b.flags & Flag.Abandoned && !(b.flags & (Flag.Apartment | Flag.FolderBlock))) add(11, b, white);
    }
    for (const m of this.details) {
      m.instanceMatrix.needsUpdate = true; if (m.instanceColor) m.instanceColor.needsUpdate = true;
      m.geometry.getAttribute('aInfo').needsUpdate = true;
    }
    this.shadowDirty = true;
  }
  private shadowDirty = true; private still = 0;
  refreshDetails() { this.detailDirty = true; this.invalidate(); }

  private frame(t: number) {
    requestAnimationFrame((n) => this.frame(n));
    if (this.paused || document.hidden) { this.last = t; this.frameStart = 0; return; }
    const gap = t - this.last;
    if (this.settings.battery && gap < 25 || this.lazy && !this.dirty && gap < (document.hasFocus() ? 30 : 60)) return;
    const dt = Math.min(0.1, gap / 1000); this.last = t;
    this.onTick(); this.car.update(dt, this);
    const moved = this.cam.update(dt, (x, z) => this.buildingAt(x, z) >= 0);
    const calm = this.settings.reduceMotion || this.quality === 'low';
    const lively = this.effects.update(dt, this), alive = lively || (!calm && this.ambience.update(dt, this)) || this.highlight !== undefined || this.selected >= 0 || (this.surroundings.busy && !calm);
    const party = (this.settings.holiday === 'newyear' || this.settings.holiday === 'national') && this.night > 0.6 && !calm && this.settings.scenery;
    this.lazy = !moved && !lively;
    if (moved || this.detailDirty) {
      if (t - this.lastDetail > (moved ? 350 : 120)) { this.cam.camera.updateMatrixWorld(); this.updateDetails(); this.lastDetail = t; this.detailDirty = false; this.dirty = true; } else this.detailDirty = true;
    }
    // Gölge haritası pahalıdır: kamera dönerken eskisi kullanılır, durunca bir kez yenilenir.
    if (moved) this.still = t; else if (this.shadowDirty && t - this.still > 120) { this.shadowDirty = false; this.renderer.shadowMap.needsUpdate = true; this.dirty = true; }
    if (!moved && this.shadowDirty) this.dirty = true;
    // Yalnız çevre kımıldıyorsa saniyede 15 kare yeter; başka pencereye geçilince o da durur.
    const drift = !calm && this.settings.scenery && !this.settings.battery && !!this.city && document.hasFocus(), only = !moved && !alive && !this.dirty;
    if (only && (!drift || t - this.drifted < 64)) { this.frameStart = 0; return; }
    if (this.settings.scenery) { this.surroundings.move(calm ? 0 : Math.min(0.1, (t - this.drifted) / 1000), this.cam); this.drifted = t; }
    this.town.update(calm ? 0 : Math.min(0.1, (t - this.towned) / 1000), this, this.settings.scenery); this.fireworks.update(Math.min(0.1, (t - this.towned) / 1000), party, this.cam.side, this.settings.holiday === 'national'); this.towned = t;
    this.streets.update(this, this.settings.scenery);
    this.dirty = false;
    if (!this.settings.reduceMotion) shared.uTime.value += dt;
    if (this.scene.fog) (this.scene.fog as THREE.FogExp2).density = this.density * this.cam.haze;
    this.renderer.render(this.scene, this.cam.camera);
    this.onFrame();
    if (only || this.lazy) this.frameStart = 0; else this.measure(t);
  }

  private measure(t: number) {
    if (!this.frameStart) { this.frameStart = t; this.frames = 0; return; }
    this.frames++;
    const span = t - this.frameStart;
    if (span < 1500) return;
    this.fps = (this.frames * 1000) / span; this.frameStart = t; this.frames = 0;
    if (this.settings.quality !== 'auto' || this.settings.battery) return;
    if (this.fps < 28) { this.fast = 0; if (++this.slow >= 2 && this.quality !== 'low') { this.slow = 0; this.setQuality(this.quality === 'high' ? 'medium' : 'low'); } }
    else if (this.fps > 56) { this.slow = 0; if (++this.fast >= 6 && this.quality === 'low') { this.fast = -20; this.setQuality('medium'); } }
    else { this.slow = 0; this.fast = 0; }
  }

  /** Şehir kartı için görüntü alır. */
  capture(width: number, height: number): Promise<Blob | null> {
    const cam = this.cam.camera, aspect = cam.aspect, ratio = this.renderer.getPixelRatio();
    this.renderer.setPixelRatio(1); this.renderer.setSize(width, height, false);
    cam.aspect = width / height; cam.updateProjectionMatrix();
    this.renderer.render(this.scene, cam);
    const shot = new Promise<Blob | null>((r) => this.canvas.toBlob(r, 'image/png'));
    this.renderer.setPixelRatio(ratio); cam.aspect = aspect; cam.updateProjectionMatrix(); this.resize();
    return shot;
  }
}
