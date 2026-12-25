import type { CityScene } from '../scene/city';
import { Flag, type Building } from '../packet';

/** Drone turu (K4): kamera en büyük binaları sırayla gezer. Dokunulan ilk tuş ya da fare turu bitirir. */
export class Drone {
  running = false; onStop = () => {}; onVisit = (_: Building) => {};
  private stops: Building[] = []; private at = 0; private timer = 0;
  private readonly halt = () => this.stop();

  constructor(private readonly scene: CityScene) {}

  start(count = 8): boolean {
    const c = this.scene.city; if (this.running || !c || c.buildings.length === 0) return false;
    this.stops = route(c.buildings, count); this.at = 0; this.running = true;
    this.scene.cam.leaveWalk();
    for (const e of ['pointerdown', 'wheel', 'keydown'] as const) addEventListener(e, this.halt, { capture: true, passive: true });
    this.next(); return true;
  }
  stop() {
    if (!this.running) return;
    this.running = false; clearTimeout(this.timer); this.scene.cam.halt(); this.scene.select(-1);
    for (const e of ['pointerdown', 'wheel', 'keydown'] as const) removeEventListener(e, this.halt, { capture: true });
    this.onStop();
  }
  private next() {
    const s = this.scene, b = this.stops[this.at++], cam = s.cam;
    if (!b) { cam.glide([0, 0, 0, cam.side * 1.25, 0.95, cam.azimuth + 0.8], 3000); this.timer = window.setTimeout(() => this.stop(), 3300); return; }
    const top = s.topOf(b), far = Math.max(12, Math.max(b.w, b.d, b.h * 0.8) * 3.4), turn = cam.azimuth + 0.7, calm = s.settings.reduceMotion;
    s.select(b.index); this.onVisit(b);
    const spot = [top.x, top.y * 0.55, top.z, far, 1.1];
    cam.glide([...spot, turn], calm ? 0 : 2600);
    this.timer = window.setTimeout(() => { if (!calm) cam.glide([...spot, turn + 0.55], 1900, true); this.timer = window.setTimeout(() => this.next(), 1900); }, 2650);
  }
}

/** En büyükler seçilir, sonra yol kısalsın diye en yakından en yakına sıralanır. */
export function route(all: Building[], count: number): Building[] {
  const left = [...all].filter((b) => !(b.flags & Flag.Fog)).sort((a, b) => b.mb - a.mb).slice(0, count), out: Building[] = [];
  let here = left.shift();
  while (here) {
    out.push(here); const h = here; let best = -1, near = Infinity;
    left.forEach((b, i) => { const d = Math.hypot(b.x - h.x, b.z - h.z); if (d < near) { near = d; best = i; } });
    here = best < 0 ? undefined : left.splice(best, 1)[0];
  }
  return out;
}

/** Sahneyi videoya çeker (K5). Yazılar sahnenin parçası olmadığı için dosya adları videoya girmez. */
export class Recorder {
  private media?: MediaRecorder; private readonly parts: Blob[] = [];
  get running() { return this.media?.state === 'recording'; }
  constructor(private readonly canvas: HTMLCanvasElement, private readonly done: (video: Blob) => void) {}
  start(): boolean {
    const type = ['video/mp4;codecs=avc1.640028', 'video/mp4', 'video/webm;codecs=vp9', 'video/webm'].find((x) => typeof MediaRecorder !== 'undefined' && MediaRecorder.isTypeSupported(x));
    if (!type || this.running) return false;
    try { this.media = new MediaRecorder(this.canvas.captureStream(30), { mimeType: type, videoBitsPerSecond: 10_000_000 }); } catch { return false; }
    this.parts.length = 0;
    this.media.ondataavailable = (e) => { if (e.data.size) this.parts.push(e.data); };
    this.media.onstop = () => { for (const k of this.media!.stream.getTracks()) k.stop(); this.done(new Blob(this.parts)); this.parts.length = 0; };
    this.media.start(1000); return true;
  }
  stop() { if (this.running) this.media!.stop(); }
}
