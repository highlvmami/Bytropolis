import * as THREE from 'three';

const ease = (t: number) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);
/** En uzak bakış: şehir kenarının kaç katı. */
const FARTHEST = 6;

/** Şehir kamerası: döndürme, kaydırma, yakınlaşma, uçuş ve sokak seviyesinde yürüyüş. */
export class CityCamera {
  readonly camera = new THREE.PerspectiveCamera(42, 1, 0.1, 6000);
  readonly target = new THREE.Vector3();
  distance = 100; azimuth = Math.PI / 4; polar = 0.95;
  walking = false; reduceMotion = false; moved = true;
  side = 100;
  private keys = new Set<string>();
  private flight?: { from: number[]; to: number[]; start: number; ms: number; even?: boolean };
  private yaw = 0; private pitch = 0; private eye = new THREE.Vector3();
  private drag?: { x: number; y: number; button: number };
  dragged = false;
  /** Oyun kolu: sağ, ileri, bakış yatay, bakış dikey, yakınlaş. */
  axes = [0, 0, 0, 0, 0];
  /** Araba sürülüyor: tuşlar kamerayı değil arabayı yönetir. */
  driven = false;
  pedals(): [number, number] {
    const on = (...k: string[]) => +k.some((c) => this.keys.has(c)), clamp = (v: number) => Math.min(1, Math.max(-1, v));
    return [clamp(on('KeyW', 'ArrowUp') - on('KeyS', 'ArrowDown') + this.axes[4]!), clamp(on('KeyD', 'ArrowRight') - on('KeyA', 'ArrowLeft') + this.axes[0]!)];
  }
  follow(x: number, y: number, z: number, yaw: number, pitch: number) { this.eye.set(x, y, z); this.yaw = yaw; this.pitch = pitch; }
  onExitWalk = () => {};
  /** Kameranın altındaki zeminin yüksekliği; eğik bakışta tepenin içine girilmez. */
  floor = (_x: number, _z: number) => 0;

  constructor(private readonly el: HTMLElement) {
    el.addEventListener('pointerdown', (e) => { this.drag = { x: e.clientX, y: e.clientY, button: e.button }; this.dragged = false; el.setPointerCapture(e.pointerId); el.focus({ preventScroll: true }); });
    el.addEventListener('pointerup', () => { this.drag = undefined; });
    el.addEventListener('pointercancel', () => { this.drag = undefined; });
    el.addEventListener('pointermove', (e) => {
      if (!this.drag) return;
      const dx = e.clientX - this.drag.x, dy = e.clientY - this.drag.y;
      if (!this.dragged && Math.hypot(dx, dy) < 4) return;
      this.dragged = true;
      this.drag.x = e.clientX; this.drag.y = e.clientY;
      if (this.driven) return;
      if (this.walking) this.look(-dx * 0.004, -dy * 0.003);
      else if (this.drag.button === 0 && !e.shiftKey) this.rotate(-dx * 0.005, -dy * 0.004);
      else this.pan(-dx, -dy);
    });
    el.addEventListener('wheel', (e) => { e.preventDefault(); this.zoom(Math.exp(Math.sign(e.deltaY) * Math.min(Math.abs(e.deltaY), 120) * 0.0016), e); }, { passive: false });
    el.addEventListener('contextmenu', (e) => e.preventDefault());
    window.addEventListener('blur', () => this.keys.clear());
  }

  private rotate(a: number, p: number) { this.flight = undefined; this.azimuth += a; this.polar = THREE.MathUtils.clamp(this.polar + p, 0.12, 1.5); this.moved = true; }
  private look(a: number, p: number) { this.yaw += a; this.pitch = THREE.MathUtils.clamp(this.pitch + p, -1.2, 1.2); this.moved = true; }

  private pan(dx: number, dy: number) {
    this.flight = undefined;
    const k = (this.distance * 1.1) / this.el.clientHeight, s = Math.sin(this.azimuth), c = Math.cos(this.azimuth);
    this.target.x += (dx * c + dy * s) * k; this.target.z += (-dx * s + dy * c) * k;
    this.clampTarget();
  }

  zoom(factor: number, at?: { clientX: number; clientY: number }) {
    // Sokaktayken uzaklaşmak yürüyüşten çıkarır, yakınlaşmanın karşılığı yoktur.
    if (this.walking) { if (factor > 1) this.leaveWalk(); return; }
    this.flight = undefined;
    const next = THREE.MathUtils.clamp(this.distance * factor, 2, this.side * FARTHEST);
    if (at) {
      // İmlecin gösterdiği yer yerinde kalsın.
      const p = this.groundAt(at.clientX, at.clientY);
      if (p) this.target.lerp(p, 1 - next / this.distance);
      this.clampTarget();
    }
    this.distance = next; this.moved = true;
  }

  private clampTarget() { const m = this.side * 0.6; this.target.x = THREE.MathUtils.clamp(this.target.x, -m, m); this.target.z = THREE.MathUtils.clamp(this.target.z, -m, m); this.target.y = Math.max(0, this.target.y); this.moved = true; }

  groundAt(x: number, y: number): THREE.Vector3 | null {
    const r = this.ray(x, y);
    return r.ray.intersectPlane(new THREE.Plane(new THREE.Vector3(0, 1, 0), 0), new THREE.Vector3());
  }
  ray(x: number, y: number): THREE.Raycaster {
    const b = this.el.getBoundingClientRect(), r = new THREE.Raycaster();
    r.setFromCamera(new THREE.Vector2(((x - b.left) / b.width) * 2 - 1, -((y - b.top) / b.height) * 2 + 1), this.camera);
    return r;
  }

  /** 300–600 ms süren uçuş. Hareketi azalt açıksa anında gider. */
  flyTo(x: number, y: number, z: number, distance: number, polar = 0.95, azimuth = this.azimuth) {
    this.leaveWalk();
    const to = [x, y, z, distance, polar, azimuth];
    if (this.reduceMotion) { this.apply(to); this.flight = undefined; return; }
    const from = [this.target.x, this.target.y, this.target.z, this.distance, this.polar, this.azimuth];
    const far = Math.hypot(x - this.target.x, z - this.target.z) / this.side;
    this.flight = { from, to, start: performance.now(), ms: 300 + Math.min(1, far * 1.5) * 300 };
  }
  /** Uzun ve yumuşak uçuş; dönerken sabit hızla. */
  glide(to: number[], ms: number, even = false) {
    if (ms <= 0) { this.apply(to); this.flight = undefined; return; }
    this.flight = { from: [this.target.x, this.target.y, this.target.z, this.distance, this.polar, this.azimuth], to, start: performance.now(), ms, even };
  }
  halt() { this.flight = undefined; }
  home(instant = false) { if (instant) { this.apply([0, 0, 0, this.side * 1.25, 0.95, Math.PI / 4]); this.flight = undefined; } else this.flyTo(0, 0, 0, this.side * 1.25, 0.95); }
  private apply(v: number[]) { this.target.set(v[0]!, v[1]!, v[2]!); this.distance = v[3]!; this.polar = v[4]!; this.azimuth = v[5]!; this.moved = true; }

  enterWalk(x: number, y: number, z: number, yaw: number) {
    this.flight = undefined; this.walking = true;
    this.eye.set(x, y, z); this.yaw = yaw; this.pitch = 0; this.moved = true;
  }
  leaveWalk() {
    if (!this.walking) return;
    this.walking = false; this.target.set(this.eye.x, 0, this.eye.z); this.azimuth = this.yaw; this.distance = Math.min(this.side, 40); this.polar = 0.95; this.moved = true;
    this.onExitWalk();
  }

  key(code: string, down: boolean) { if (down) this.keys.add(code); else this.keys.delete(code); }

  /** Yürürken binanın içinden geçilmesin diye sahne bir denetim verir. */
  update(dt: number, blocked: (x: number, z: number) => boolean): boolean {
    if (this.flight) {
      const t = Math.min(1, (performance.now() - this.flight.start) / this.flight.ms), k = this.flight.even ? t : ease(t);
      this.apply(this.flight.from.map((f, i) => f + (this.flight!.to[i]! - f) * k));
      if (t >= 1) this.flight = undefined;
    }
    const [px, py, lx, ly, pz] = this.axes as [number, number, number, number, number];
    const f = py + +(this.keys.has('KeyW') || this.keys.has('ArrowUp')) - +(this.keys.has('KeyS') || this.keys.has('ArrowDown'));
    const r = px + +(this.keys.has('KeyD') || this.keys.has('ArrowRight')) - +(this.keys.has('KeyA') || this.keys.has('ArrowLeft'));
    const q = +this.keys.has('KeyE') - +this.keys.has('KeyQ');
    if (this.walking) {
      if (!this.driven && (q || lx || ly)) this.look((-q * 1.6 - lx * 2.4) * dt, -ly * dt * 1.7);
      if (!this.driven && (f || r)) {
        const v = dt * (this.keys.has('ShiftLeft') ? 14 : 5), s = Math.sin(this.yaw), c = Math.cos(this.yaw);
        const dx = (-s * f + c * r) * v, dz = (-c * f - s * r) * v;
        if (!blocked(this.eye.x + dx, this.eye.z)) this.eye.x += dx;
        if (!blocked(this.eye.x, this.eye.z + dz)) this.eye.z += dz;
        this.moved = true;
      }
      this.camera.position.copy(this.eye);
      this.camera.quaternion.setFromEuler(new THREE.Euler(this.pitch, this.yaw, 0, 'YXZ'));
    } else {
      if (f || r) this.pan(r * dt * 700, -f * dt * 700);
      if (q || lx || ly) this.rotate((q * 1.4 + lx * 2) * dt, -ly * dt * 1.2);
      if (pz) this.zoom(Math.exp(-pz * dt * 1.6));
      const s = Math.sin(this.polar);
      this.camera.position.set(this.target.x + this.distance * s * Math.sin(this.azimuth), this.target.y + this.distance * Math.cos(this.polar), this.target.z + this.distance * s * Math.cos(this.azimuth));
      const p = this.camera.position; p.y = Math.max(p.y, this.floor(p.x, p.z));
      this.camera.lookAt(this.target);
    }
    const near = this.walking ? 0.05 : Math.max(0.1, this.distance * 0.02), rim = Math.max(6000, this.distance + this.side * 14);
    if (this.camera.near !== near || this.camera.far !== rim) { this.camera.near = near; this.camera.far = rim; this.camera.updateProjectionMatrix(); }
    const m = this.moved || !!this.flight; this.moved = false;
    return m;
  }
  /** Uzaktan bakınca sis şehri örtmesin diye incelir. */
  get haze() { return this.walking ? 1 : 1 / Math.max(1, this.distance / (this.side * 1.5)); }
  get position() { return this.camera.position; }
  get heading() { return this.walking ? this.yaw : this.azimuth; }
  get spot() { return this.walking ? this.eye : this.target; }
}
