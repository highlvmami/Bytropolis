import * as THREE from 'three';

/**
 * Süsler binayla birlikte uzayıp basıklaşmasın diye her köşe iki parça taşır:
 * position binanın birim kutusunda bir çapa, offset ise binanın dar kenarıyla ölçeklenen kayma.
 */
export class Detail {
  private pos: number[] = []; private nor: number[] = []; private off: number[] = []; private col: number[] = [];

  private push(g: THREE.BufferGeometry, anchor: [number, number, number], color: string): this {
    const n = g.index ? g.toNonIndexed() : g;
    const c = new THREE.Color(color);
    const p = n.getAttribute('position'), m = n.getAttribute('normal');
    for (let i = 0; i < p.count; i++) {
      this.pos.push(...anchor);
      this.off.push(p.getX(i), p.getY(i), p.getZ(i));
      this.nor.push(m.getX(i), m.getY(i), m.getZ(i));
      this.col.push(c.r, c.g, c.b);
    }
    return this;
  }

  box(anchor: [number, number, number], at: [number, number, number], size: [number, number, number], color: string, turn = 0): this {
    return this.push(new THREE.BoxGeometry(...size).rotateY(turn).translate(...at), anchor, color);
  }
  cylinder(anchor: [number, number, number], at: [number, number, number], r0: number, r1: number, h: number, color: string, seg = 10): this {
    return this.push(new THREE.CylinderGeometry(r1, r0, h, seg).translate(at[0], at[1] + h / 2, at[2]), anchor, color);
  }
  dome(anchor: [number, number, number], at: [number, number, number], r: number, color: string): this {
    return this.push(new THREE.SphereGeometry(r, 12, 6, 0, Math.PI * 2, 0, Math.PI / 2).translate(...at), anchor, color);
  }
  ring(anchor: [number, number, number], at: [number, number, number], r: number, t: number, color: string): this {
    return this.push(new THREE.TorusGeometry(r, t, 5, 16).translate(...at), anchor, color);
  }
  push2(add: (d: Detail) => Detail): this { add(this); return this; }
  build(): THREE.BufferGeometry {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(this.pos, 3));
    g.setAttribute('normal', new THREE.Float32BufferAttribute(this.nor, 3));
    g.setAttribute('offset', new THREE.Float32BufferAttribute(this.off, 3));
    g.setAttribute('color', new THREE.Float32BufferAttribute(this.col, 3));
    return g;
  }
}

const TOP: [number, number, number] = [0, 1, 0];
const FRONT: [number, number, number] = [0, 0, 0.5];
const DARK = '#2d3338', LIGHT = '#f4efe2', BRASS = '#e6b54a', GREEN = '#6d8f5a';

/** FileCategory sırasıyla on bina tipinin çatı ve cephe süsleri. */
export function buildDetails(): THREE.BufferGeometry[] {
  const parapet = (d: Detail, color = LIGHT) => {
    for (const s of [-1, 1]) {
      d.box(TOP, [0, 0.03, 0.47 * s], [1, 0.06, 0.06], color).box(TOP, [0.47 * s, 0.03, 0], [0.06, 0.06, 1], color);
    }
    return d;
  };
  const unknown = parapet(new Detail(), '#8f918c').box(TOP, [0.2, 0.08, -0.15], [0.22, 0.14, 0.18], '#8f918c');
  // Sinema: ışıklı tabela ve kemerli çatı.
  const cinema = parapet(new Detail(), '#7d2f22').box(TOP, [0, 0.3, 0.3], [0.86, 0.34, 0.08], LIGHT).box(TOP, [0, 0.3, 0.345], [0.74, 0.22, 0.02], BRASS)
    .box(TOP, [-0.3, 0.09, 0.3], [0.04, 0.18, 0.04], DARK).box(TOP, [0.3, 0.09, 0.3], [0.04, 0.18, 0.04], DARK).box(FRONT, [0, 0.24, 0.09], [0.8, 0.05, 0.2], BRASS);
  // Galeri: cam piramit.
  const gallery = parapet(new Detail()).push2((d) => d.cylinder(TOP, [0, 0.02, 0], 0.4, 0.01, 0.42, '#bfe0e6', 4));
  // Konser salonu: kubbe.
  const concert = new Detail().dome(TOP, [0, 0, 0], 0.46, LIGHT).cylinder(TOP, [0, 0.42, 0], 0.05, 0.02, 0.16, BRASS, 6).ring(FRONT, [0, 0.42, 0.03], 0.16, 0.035, BRASS);
  // Kütüphane: üçgen alınlık ve sütunlar.
  const library = new Detail().push2((d) => {
    for (const x of [-0.36, -0.12, 0.12, 0.36]) d.cylinder(FRONT, [x, 0, 0.06], 0.04, 0.035, 0.5, LIGHT, 8);
    return d.box(FRONT, [0, 0.54, 0.05], [0.94, 0.08, 0.16], LIGHT).cylinder(TOP, [0, 0, 0], 0.68, 0.02, 0.34, '#a8543c', 4);
  });
  // Ofis kulesi: anten ve teras.
  const office = parapet(new Detail(), '#dfe7ea').box(TOP, [-0.12, 0.13, 0.05], [0.42, 0.26, 0.4], '#dfe7ea').cylinder(TOP, [0.26, 0, -0.22], 0.025, 0.01, 0.8, DARK, 5).box(TOP, [0.26, 0.5, -0.22], [0.2, 0.02, 0.02], DARK);
  // Depo: beşik çatı ve kapı.
  const depot = new Detail().push2((d) => {
    for (const x of [-0.33, 0, 0.33]) d.box(TOP, [x, 0.02, 0], [0.24, 0.24, 1], '#c9b08a', 0);
    return d.box(FRONT, [0, 0.17, 0.01], [0.46, 0.34, 0.03], '#5b4a38');
  });
  // Fabrika: bacalar ve testere çatı.
  const factory = new Detail().cylinder(TOP, [-0.3, 0, -0.28], 0.09, 0.07, 0.72, '#b5583f').cylinder(TOP, [-0.05, 0, -0.28], 0.08, 0.06, 0.54, '#b5583f')
    .box(TOP, [0.1, 0.08, 0.15], [0.7, 0.16, 0.16], LIGHT).box(TOP, [0.1, 0.08, -0.1], [0.7, 0.16, 0.12], LIGHT);
  // Eğlence parkı: dönme dolap.
  const park = parapet(new Detail(), '#fbe9ef').ring(TOP, [0, 0.48, 0], 0.36, 0.03, BRASS).ring(TOP, [0, 0.48, 0], 0.1, 0.03, LIGHT)
    .box(TOP, [0, 0.48, 0], [0.72, 0.03, 0.03], LIGHT).box(TOP, [0, 0.48, 0], [0.03, 0.72, 0.03], LIGHT)
    .push2((d) => { for (let i = 0; i < 6; i++) { const a = (i / 6) * Math.PI * 2; d.box(TOP, [Math.cos(a) * 0.36, 0.48 + Math.sin(a) * 0.36, 0.03], [0.09, 0.08, 0.1], i % 2 ? '#5b8aa6' : '#c8553d'); } return d; })
    .box(TOP, [-0.14, 0.22, -0.06], [0.03, 0.46, 0.03], DARK).box(TOP, [0.14, 0.22, -0.06], [0.03, 0.46, 0.03], DARK);
  // Rafineri: tanklar ve borular.
  const refinery = new Detail().cylinder(TOP, [-0.24, 0, 0.2], 0.2, 0.2, 0.34, '#dadfe0', 14).cylinder(TOP, [0.24, 0, 0.2], 0.2, 0.2, 0.26, '#dadfe0', 14)
    .cylinder(TOP, [0.05, 0, -0.26], 0.07, 0.05, 0.95, '#c9ced0').box(TOP, [0, 0.1, -0.02], [0.8, 0.05, 0.05], BRASS).box(TOP, [0.05, 0.6, -0.26], [0.2, 0.03, 0.2], BRASS);
  return [unknown, cinema, gallery, concert, library, office, depot, factory, park, refinery].map((d) => d.build());
}

/** Birleştirilmiş bloklar: çatıda sıra sıra küçük ev. */
export function buildApartmentDetail(): THREE.BufferGeometry {
  const d = new Detail();
  let i = 0;
  for (const x of [-0.32, 0, 0.32]) for (const z of [-0.32, 0, 0.32]) {
    const h = 0.12 + ((i * 7) % 4) * 0.05;
    d.box(TOP, [x, h / 2, z], [0.22, h, 0.22], ['#e9dfc7', '#d8b48f', '#c9cdbd'][i % 3]!).cylinder(TOP, [x, h, z], 0.17, 0.01, 0.1, '#a8543c', 4);
    i++;
  }
  return d.build();
}

/** Uzun süredir kullanılmayan binanın sarmaşıkları. */
export function buildVines(): THREE.BufferGeometry {
  const d = new Detail();
  const r = (n: number) => { const s = Math.sin(n * 91.7) * 43758.5; return s - Math.floor(s); };
  for (let i = 0; i < 26; i++) {
    const side = i % 4, u = r(i) - 0.5, y = Math.pow(r(i + 40), 1.6) * 0.9, s = 0.07 + r(i + 80) * 0.1;
    const a: [number, number, number] = side < 2 ? [side ? 0.5 : -0.5, y, u] : [u, y, side === 2 ? 0.5 : -0.5];
    d.box(a, [0, 0, 0], [s, s * 0.8, s], i % 3 ? GREEN : '#4f7048', r(i + 9));
  }
  for (let i = 0; i < 6; i++) d.box([r(i + 5) - 0.5, 1, r(i + 15) - 0.5], [0, 0.02, 0], [0.16, 0.07, 0.14], GREEN);
  return d.build();
}

/** İnşaat iskelesi ve vinç. */
export function buildCrane(): THREE.BufferGeometry {
  const y = '#e2a52f';
  const d = new Detail().box([0.5, 0, 0.5], [0.18, 1.1, 0.18], [0.09, 2.2, 0.09], y).box([0.5, 0, 0.5], [-0.25, 2.1, 0.18], [1.3, 0.07, 0.07], y)
    .box([0.5, 0, 0.5], [-0.7, 1.75, 0.18], [0.015, 0.65, 0.015], DARK).box([0.5, 0, 0.5], [-0.7, 1.4, 0.18], [0.16, 0.08, 0.16], '#c8553d').box([0.5, 0, 0.5], [0.34, 2.0, 0.18], [0.16, 0.18, 0.16], DARK);
  for (const x of [-0.5, 0.5]) for (const z of [-0.5, 0.5]) d.box([x, 0.5, z], [x * 0.16, 0, z * 0.16], [0.03, 1.1, 0.03], '#b98b4a');
  for (const h of [0.25, 0.6, 0.95]) for (const s of [-0.5, 0.5]) d.box([0, h, s], [0, 0, s * 0.16], [1.12, 0.025, 0.025], '#b98b4a');
  return d.build();
}
