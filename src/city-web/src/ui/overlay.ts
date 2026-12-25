import * as THREE from 'three';
import { Flag, type City, type District } from '../packet';
import type { CityScene } from '../scene/city';
import { h, size, t } from './dom';

export interface Placed { x: number; y: number; w: number; h: number }
export const overlaps = (a: Placed, b: Placed) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;

/** Üst üste binen etiketlerden önemsiz olanı atar. Girdi önem sırasına göre gelmelidir. */
export function declutter<T extends Placed>(items: T[], max: number): T[] {
  const kept: T[] = [];
  for (const i of items) { if (kept.length >= max) break; if (!kept.some((k) => overlaps(k, i))) kept.push(i); }
  return kept;
}

interface Label extends Placed { text: string; sub: string; cls: string }

interface Shown extends Label { ax: number; ay: number; az: number; dx: number; dy: number }
const V = new THREE.Vector3(), root = Math.sqrt;

/** Mahalle ve bina adları (S9). Hangi adların görüneceği seyrek, yerleri her karede hesaplanır. */
export class Labels {
  readonly el = h('div', { class: 'labels', 'aria-hidden': 'true' });
  private pool: HTMLElement[] = []; private last = 0; private shown: Shown[] = []; private city?: City; private mark = ''; enabled = true;

  update(s: CityScene) {
    if (!s.city || !this.enabled) { if (this.shown.length) this.show([]); return; }
    const now = performance.now(), mark = `${s.selected},${s.hovered}`;
    if (now - this.last > 160 || this.city !== s.city || this.mark !== mark) { this.last = now; this.city = s.city; this.mark = mark; this.show(this.choose(s)); }
    this.shown.forEach((l, i) => {
      const e = this.pool[i]!, p = this.project(s, l.ax, l.ay, l.az);
      if (p) e.style.transform = `translate(${(p.x + l.dx).toFixed(1)}px,${(p.y + l.dy).toFixed(1)}px)`; else e.hidden = true;
    });
  }

  private project(s: CityScene, x: number, y: number, z: number) {
    V.set(x, y, z).project(s.cam.camera);
    return V.z < 1 && V.x > -1 && V.x < 1 && V.y > -1 && V.y < 1 ? { x: (V.x * 0.5 + 0.5) * s.width, y: (-V.y * 0.5 + 0.5) * s.height } : null;
  }

  private choose(s: CityScene): Shown[] {
    const hh = s.height, all: (Shown & { rank: number; mb: number; delta: number | undefined })[] = [], city = s.city!;
    const { x: ex, y: ey, z: ez } = s.cam.position, px = hh / (2 * Math.tan((s.cam.camera.fov * Math.PI) / 360));
    const put = (ax: number, ay: number, az: number, dy: number, lw: number, lh: number, text: string, mb: number, cls: string, rank: number, delta?: number) => {
      const p = this.project(s, ax, ay, az); if (p) all.push({ ax, ay, az, dx: -lw / 2, dy, x: p.x - lw / 2, y: p.y + dy, w: lw, h: lh, text, sub: '', mb, cls, rank, delta });
    };
    if (s.cam.walking) {
      // Sokakta yalnız gerçekten görülen yakın binaların adı yazar.
      const near = city.buildings.filter((b) => (b.x + b.w / 2 - ex) ** 2 + (b.z + b.d / 2 - ez) ** 2 < (12 + Math.max(b.w, b.d)) ** 2).sort((a, b) => (a.x + a.w / 2 - ex) ** 2 + (a.z + a.d / 2 - ez) ** 2 - (b.x + b.w / 2 - ex) ** 2 - (b.z + b.d / 2 - ez) ** 2).slice(0, 24);
      const box = s.canvas.getBoundingClientRect();
      for (const b of near) {
        const y = Math.min(s.baseY[b.index]! + b.h * 0.7, ey + 1.2), cx = Math.min(Math.max(ex, b.x + b.w * 0.2), b.x + b.w * 0.8), cz = Math.min(Math.max(ez, b.z + b.d * 0.2), b.z + b.d * 0.8), p = this.project(s, cx, y, cz);
        if (!p || s.pick(p.x + box.left, p.y + box.top) !== b.index) continue;
        const text = b.flags & Flag.Apartment ? t('city.apartment', b.count) : b.name;
        put(cx, y, cz, -16, Math.min(190, text.length * 6.6 + 16), 32, text, b.mb, 'building', 100 - near.indexOf(b));
      }
      all.sort((a, b) => b.rank - a.rank);
      const seen = declutter(all, 10); for (const l of seen) l.sub = size(l.mb * 1048576);
      return seen;
    }
    for (const d of city.districts) {
      if (d.depth === 0) continue;
      const a = d.x + d.w / 2 - ex, c = d.z + d.d / 2 - ez, wide = (Math.min(d.w, d.d) / root(a * a + ey * ey + c * c)) * px;
      if (wide < 60 || wide > hh * 1.6) continue;
      const text = this.tagged(d);
      put(d.x + d.w / 2, s.plateTop(d.depth) + 0.5, d.z + d.d, -18, Math.min(200, text.length * 7.6 + 20), 36, text, d.mb, d.flags & Flag.Protected ? 'district guarded' : 'district', wide * (d.depth === 1 ? 3 : 1.4), s.deltaOf(-1 - city.districts.indexOf(d)));
    }
    for (const b of city.buildings) {
      const chosen = b.index === s.selected || b.index === s.hovered, w = b.w > b.d ? b.w : b.d, a = b.x + b.w / 2 - ex, y = ey - b.h, c = b.z + b.d / 2 - ez;
      if (!chosen && w * w * px * px < 5476 * (a * a + y * y + c * c)) continue;
      const wide = (w / root(a * a + y * y + c * c)) * px, text = b.flags & Flag.Apartment ? t('city.apartment', b.count) : b.name;
      put(b.x + b.w / 2, s.baseY[b.index]! + b.h + Math.min(b.w, b.d) * 0.7, b.z + b.d / 2, -30, Math.min(190, text.length * 6.6 + 16), 32, text, b.mb, chosen ? 'building chosen' : 'building', chosen ? 1e9 : wide, s.deltaOf(b.index));
    }
    all.sort((a, b) => b.rank - a.rank);
    // Boyut metni yalnız görünecek etiketler için üretilir, biçimlendirme pahalıdır.
    const kept = declutter(all.slice(0, 500), 46);
    for (const l of kept) l.sub = l.delta === undefined ? size(l.mb * 1048576) : l.delta === 0 ? '' : `${l.delta > 0 ? '+' : '−'}${size(Math.abs(l.delta))}`;
    return kept;
  }

  private tagged(d: District) {
    if (d.flags & Flag.Protected) return `${d.name} · ${t('zone.forbidden')}`;
    if (d.flags & Flag.Waste && d.name === 'node_modules') return t('city.wasteSign');
    return d.name;
  }
  private show(list: Shown[]) {
    this.shown = list;
    list.forEach((l, i) => {
      let e = this.pool[i];
      if (!e) { e = h('div', {}, h('b'), h('small')); this.pool.push(e); this.el.append(e); }
      const key = `${l.cls}|${l.text}|${l.sub}`;
      if (e.hidden) e.hidden = false;
      if (e.dataset['k'] === key) return;
      e.dataset['k'] = key; e.className = `label ${l.cls}`; e.style.width = `${Math.round(l.w)}px`;
      e.firstElementChild!.textContent = l.text; e.lastElementChild!.textContent = l.sub;
    });
    for (let i = list.length; i < this.pool.length; i++) if (!this.pool[i]!.hidden) this.pool[i]!.hidden = true;
  }
}

/** Kuş bakışı küçük harita (S11). */
export class MiniMap {
  readonly canvas = h('canvas', { width: 180, height: 180, class: 'minimap', role: 'img' });
  private base?: HTMLCanvasElement; onGo = (_x: number, _z: number) => {};
  constructor() {
    const go = (e: PointerEvent) => { if (!(e.buttons & 1) || !this.side) return; const r = this.canvas.getBoundingClientRect(); this.onGo(((e.clientX - r.left) / r.width - 0.5) * this.side, ((e.clientY - r.top) / r.height - 0.5) * this.side); };
    this.canvas.addEventListener('pointerdown', go); this.canvas.addEventListener('pointermove', go);
  }
  private side = 0;
  build(city: City, colorOf: (i: number) => string) {
    this.side = city.side; this.canvas.setAttribute('aria-label', t('map.mini'));
    const c = this.base = document.createElement('canvas'); c.width = c.height = 180;
    drawPlan(c.getContext('2d')!, city, colorOf, 180 / city.side, 90, 90, 180, 180);
  }
  update(s: CityScene) {
    const g = this.canvas.getContext('2d')!; if (!this.base) return;
    g.drawImage(this.base, 0, 0);
    const k = 180 / this.side, x = s.cam.spot.x * k + 90, y = s.cam.spot.z * k + 90, a = -s.cam.heading - Math.PI / 2;
    g.beginPath(); g.moveTo(x, y); g.arc(x, y, 26, a - 0.42, a + 0.42); g.closePath(); g.fillStyle = 'rgba(255,255,255,.55)'; g.fill();
    g.beginPath(); g.arc(x, y, 4, 0, 7); g.fillStyle = '#17323a'; g.fill(); g.lineWidth = 2; g.strokeStyle = '#fff'; g.stroke();
  }
}

export function drawPlan(g: CanvasRenderingContext2D, city: City, colorOf: (i: number) => string, k: number, ox: number, oy: number, w: number, hh: number) {
  g.fillStyle = '#8d8c86'; g.fillRect(0, 0, w, hh);
  for (const d of city.districts) {
    const x = d.x * k + ox, y = d.z * k + oy, ww = d.w * k, h2 = d.d * k;
    if (x > w || y > hh || x + ww < 0 || y + h2 < 0 || ww < 1) continue;
    g.fillStyle = d.flags & Flag.Protected ? '#9a9da2' : d.depth % 2 ? '#d9d5c7' : '#c9ceb9'; g.fillRect(x, y, ww, h2);
    if (d.flags & Flag.Protected && ww > 6) { g.strokeStyle = '#4b4f55'; g.lineWidth = 2; g.strokeRect(x + 1, y + 1, ww - 2, h2 - 2); }
  }
  for (const b of city.buildings) {
    const x = b.x * k + ox, y = b.z * k + oy, ww = Math.max(b.w * k, 0.6), h2 = Math.max(b.d * k, 0.6);
    if (x > w || y > hh || x + ww < 0 || y + h2 < 0) continue;
    g.fillStyle = colorOf(b.index); g.fillRect(x, y, ww, h2);
  }
}

const GLYPH = ['?', '▶', '◩', '♪', '≡', '{ }', '▤', '⚙', '★', '◉'];

/** Tam işlevli 2D plan (S12): zayıf bilgisayar ve erişilebilirlik için. */
export class Plan2D {
  readonly canvas = h('canvas', { class: 'plan', tabIndex: 0, hidden: true, role: 'application' });
  private k = 1; private ox = 0; private oy = 0; private city?: City; private dirty = true; private drag?: { x: number; y: number }; private moved = false;
  colorOf: (i: number) => string = () => '#999'; scene?: CityScene; matches?: Set<number>;
  onPick = (_: number) => {}; onEnter = (_: number, __: number, ___: number) => {}; onHover = (_: number, __: number, ___: number) => {};

  constructor() {
    const c = this.canvas;
    c.addEventListener('pointerdown', (e) => { this.drag = { x: e.clientX, y: e.clientY }; this.moved = false; c.setPointerCapture(e.pointerId); });
    c.addEventListener('pointermove', (e) => {
      if (this.drag) { const dx = e.clientX - this.drag.x, dy = e.clientY - this.drag.y; if (this.moved || Math.hypot(dx, dy) > 4) { this.moved = true; this.ox += dx; this.oy += dy; this.drag = { x: e.clientX, y: e.clientY }; this.draw(); } }
      else this.onHover(this.at(e), e.clientX, e.clientY);
    });
    c.addEventListener('pointerup', (e) => { if (this.drag && !this.moved) this.onPick(this.at(e)); this.drag = undefined; });
    c.addEventListener('dblclick', (e) => { const p = this.world(e); this.onEnter(this.at(e), p.x, p.z); });
    c.addEventListener('wheel', (e) => { e.preventDefault(); this.zoom(Math.exp(-Math.sign(e.deltaY) * 0.18), e.offsetX, e.offsetY); }, { passive: false });
    new ResizeObserver(() => { if (!c.hidden) { this.fit(); } }).observe(c);
  }
  private world(e: MouseEvent) { return { x: (e.offsetX - this.ox) / this.k, z: (e.offsetY - this.oy) / this.k }; }
  private at(e: MouseEvent) { const { x, z } = this.world(e); return this.city?.buildings.findIndex((b) => x >= b.x && x <= b.x + b.w && z >= b.z && z <= b.z + b.d) ?? -1; }
  build(city: City) { this.city = city; if (!this.canvas.hidden) this.fit(); }
  zoom(f: number, x = this.canvas.clientWidth / 2, y = this.canvas.clientHeight / 2) { const k = Math.min(400, Math.max(0.05, this.k * f)); this.ox = x - ((x - this.ox) * k) / this.k; this.oy = y - ((y - this.oy) * k) / this.k; this.k = k; this.draw(); }
  pan(dx: number, dy: number) { this.ox += dx; this.oy += dy; this.draw(); }
  fit() { if (!this.city) return; const w = this.canvas.clientWidth, hh = this.canvas.clientHeight; this.k = (Math.min(w, hh) * 0.86) / this.city.side; this.ox = w / 2; this.oy = hh / 2 + 20; this.draw(); }
  center(i: number) { const b = this.city?.buildings[i]; if (!b) return; this.k = Math.min(400, 160 / Math.max(b.w, b.d)); this.ox = this.canvas.clientWidth / 2 - (b.x + b.w / 2) * this.k; this.oy = this.canvas.clientHeight / 2 - (b.z + b.d / 2) * this.k; this.draw(); }
  draw() { if (this.dirty) { this.dirty = false; requestAnimationFrame(() => { this.dirty = true; this.paint(); }); } }
  private paint() {
    const c = this.canvas, city = this.city; if (!city || c.hidden) return;
    const r = devicePixelRatio, w = c.clientWidth, hh = c.clientHeight;
    if (c.width !== Math.round(w * r) || c.height !== Math.round(hh * r)) { c.width = Math.round(w * r); c.height = Math.round(hh * r); }
    const g = c.getContext('2d')!; g.setTransform(r, 0, 0, r, 0, 0);
    drawPlan(g, city, (i) => (this.matches && !this.matches.has(i) ? '#c4c2ba' : this.colorOf(i)), this.k, this.ox, this.oy, w, hh);
    g.textBaseline = 'top';
    for (const b of city.buildings) {
      const x = b.x * this.k + this.ox, y = b.z * this.k + this.oy, ww = b.w * this.k, h2 = b.d * this.k;
      if (x > w || y > hh || x + ww < 0 || y + h2 < 0) continue;
      if (b.index === this.scene?.selected) { g.strokeStyle = '#17323a'; g.lineWidth = 3; g.strokeRect(x, y, ww, h2); }
      if (b.flags & Flag.Abandoned && ww > 14) { g.strokeStyle = 'rgba(40,60,30,.5)'; g.lineWidth = 1; g.beginPath(); g.moveTo(x, y); g.lineTo(x + ww, y + h2); g.moveTo(x + ww, y); g.lineTo(x, y + h2); g.stroke(); }
      if (ww < 46 || h2 < 24) continue;
      g.save(); g.beginPath(); g.rect(x, y, ww, h2); g.clip(); g.fillStyle = 'rgba(16,24,28,.88)'; g.font = '600 12px "Segoe UI Variable Text","Segoe UI",sans-serif';
      g.fillText(`${GLYPH[b.style] ?? ''} ${b.flags & Flag.Apartment ? t('city.apartment', b.count) : b.name}`, x + 5, y + 5);
      if (h2 > 40) { g.font = '12px "Segoe UI Variable Text","Segoe UI",sans-serif'; g.fillText(size(b.mb * 1048576), x + 5, y + 21); }
      g.restore();
    }
    g.font = '600 13px "Segoe UI Variable Text","Segoe UI",sans-serif';
    const placed: { x: number; y: number; w: number }[] = [];
    for (const d of city.districts) {
      if (d.depth === 0) continue;
      const x = d.x * this.k + this.ox, y = d.z * this.k + this.oy, ww = d.w * this.k; if (ww < 90 || d.d * this.k < 60 || x > w || y > hh || x + ww < 0 || y + d.d * this.k < 0) continue;
      const text = d.name, tw = Math.min(ww - 8, g.measureText(text).width + 12);
      // İç içe mahallelerin tabelaları birbirini örtmez; yaklaşınca içtekiler görünür.
      if (placed.some((p) => x < p.x + p.w && x + tw > p.x && Math.abs(y - p.y) < 21)) continue;
      placed.push({ x, y, w: tw });
      g.fillStyle = 'rgba(23,50,58,.86)'; g.fillRect(x + 3, y + 3, tw, 20); g.save(); g.beginPath(); g.rect(x + 3, y + 3, tw, 20); g.clip(); g.fillStyle = '#fff'; g.fillText(text, x + 9, y + 6); g.restore();
    }
  }
}
