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

/** Mahalle ve bina adları (S9). */
export class Labels {
  readonly el = h('div', { class: 'labels', 'aria-hidden': 'true' });
  private pool: HTMLElement[] = []; private last = 0; enabled = true;

  update(s: CityScene) {
    const now = performance.now(); if (now - this.last < 60) return; this.last = now;
    if (!s.city || !this.enabled) { this.show([]); return; }
    const cam = s.cam.camera, w = s.canvas.clientWidth, hh = s.canvas.clientHeight, v = new THREE.Vector3(), all: (Label & { rank: number })[] = [];
    const project = (x: number, y: number, z: number) => { v.set(x, y, z).project(cam); return v.z < 1 && Math.abs(v.x) < 1 && Math.abs(v.y) < 1 ? { x: (v.x * 0.5 + 0.5) * w, y: (-v.y * 0.5 + 0.5) * hh } : null; };
    const eye = s.cam.position, px = hh / (2 * Math.tan((cam.fov * Math.PI) / 360));
    for (const d of s.city.districts) {
      if (d.depth === 0) continue;
      const dist = Math.hypot(d.x + d.w / 2 - eye.x, eye.y, d.z + d.d / 2 - eye.z), wide = (Math.min(d.w, d.d) / dist) * px;
      if (wide < 60 || wide > hh * 1.6) continue;
      const p = project(d.x + d.w / 2, s.plateTop(d.depth) + 0.5, d.z + d.d); if (!p) continue;
      const text = this.tagged(d), lw = Math.min(200, text.length * 7.6 + 20);
      all.push({ x: p.x - lw / 2, y: p.y - 18, w: lw, h: 36, text, sub: size(d.mb * 1048576), cls: d.flags & Flag.Protected ? 'district guarded' : 'district', rank: wide * (d.depth === 1 ? 3 : 1.4) });
    }
    for (const b of s.city.buildings) {
      const dist = Math.hypot(b.x + b.w / 2 - eye.x, eye.y - b.h, b.z + b.d / 2 - eye.z), wide = (Math.max(b.w, b.d) / dist) * px, chosen = b.index === s.selected || b.index === s.hovered;
      if (wide < 74 && !chosen) continue;
      const p = project(b.x + b.w / 2, s.baseY[b.index]! + b.h + Math.min(b.w, b.d) * 0.7, b.z + b.d / 2); if (!p) continue;
      const text = b.flags & Flag.Apartment ? t('city.apartment', b.count) : b.name, lw = Math.min(190, text.length * 6.6 + 16);
      all.push({ x: p.x - lw / 2, y: p.y - 30, w: lw, h: 32, text, sub: size(b.mb * 1048576), cls: chosen ? 'building chosen' : 'building', rank: chosen ? 1e9 : wide });
    }
    all.sort((a, b) => b.rank - a.rank);
    this.show(declutter(all, 46));
  }

  private tagged(d: District) {
    if (d.flags & Flag.Protected) return `${d.name} · ${t('zone.forbidden')}`;
    if (d.flags & Flag.Waste && d.name === 'node_modules') return t('city.wasteSign');
    return d.name;
  }
  private show(list: Label[]) {
    list.forEach((l, i) => {
      let e = this.pool[i];
      if (!e) { e = h('div', {}, h('b'), h('small')); this.pool.push(e); this.el.append(e); }
      e.className = `label ${l.cls}`; e.hidden = false;
      e.style.transform = `translate(${Math.round(l.x)}px,${Math.round(l.y)}px)`; e.style.width = `${Math.round(l.w)}px`;
      e.firstElementChild!.textContent = l.text; e.lastElementChild!.textContent = l.sub;
    });
    for (let i = list.length; i < this.pool.length; i++) this.pool[i]!.hidden = true;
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
    for (const d of city.districts) {
      if (d.depth === 0 || d.depth > 3) continue;
      const x = d.x * this.k + this.ox, y = d.z * this.k + this.oy, ww = d.w * this.k; if (ww < 90 || d.d * this.k < 60 || x > w || y > hh || x + ww < 0 || y + d.d * this.k < 0) continue;
      const text = d.name, tw = Math.min(ww - 8, g.measureText(text).width + 12);
      g.fillStyle = 'rgba(23,50,58,.86)'; g.fillRect(x + 3, y + 3, tw, 20); g.save(); g.beginPath(); g.rect(x + 3, y + 3, tw, 20); g.clip(); g.fillStyle = '#fff'; g.fillText(text, x + 9, y + 6); g.restore();
    }
  }
}
