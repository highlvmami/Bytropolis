type Child = Node | string | null | undefined | false;
type Props = Record<string, unknown>;

/** Metin her zaman textContent ile yazılır. Dosya adı güvenilmez veridir, innerHTML hiç kullanılmaz. */
export function h<K extends keyof HTMLElementTagNameMap>(tag: K, props: Props = {}, ...children: Child[]): HTMLElementTagNameMap[K] {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(props)) {
    if (v === undefined || v === false) continue;
    if (k.startsWith('on') && typeof v === 'function') e.addEventListener(k.slice(2).toLowerCase(), v as EventListener);
    else if (k === 'class') e.className = String(v);
    else if (k in e && !k.startsWith('aria') && k !== 'list') (e as unknown as Props)[k] = v;
    else e.setAttribute(k, v === true ? '' : String(v));
  }
  for (const c of children) if (c) e.append(c);
  return e;
}

const PATHS: Record<string, string> = {
  home: 'M3 11l9-7 9 7M5 10v10h14V10M10 20v-6h4v6', search: 'M11 4a7 7 0 1 0 0 14a7 7 0 0 0 0-14M16 16l5 5', filter: 'M3 5h18l-7 8v6l-4 2v-8z',
  list: 'M8 6h13M8 12h13M8 18h13M3.5 6h.01M3.5 12h.01M3.5 18h.01', twins: 'M4 21V7h6v14M14 21V7h6v14M7 4v3M17 4v3M10 12h4M2 21h20', clock: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 7v5l4 2',
  basket: 'M4 9h16l-2 11H6zM8 9l3-6M16 9l-3-6', gear: 'M12 9a3 3 0 1 0 0 6a3 3 0 0 0 0-6M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2', camera: 'M3 7h4l2-3h6l2 3h4v13H3zM12 10a3.5 3.5 0 1 0 0 7a3.5 3.5 0 0 0 0-7',
  broom: 'M14 3l7 7M17.500 6.500L11 13M7 11l6 6c-1 3-4 4-10 4c1-2 1-3 1-5s1-4 3-5zM6 21l2-4M10 20l1-3',
  car: 'M4 16v-4l2-5h12l2 5v4M3 16h18v3H3zM6.500 13h2M15.500 13h2M6 7l-1 4h14l-1-4',
  drone: 'M9 11h6v4H9zM9 11L6 8M15 11l3-3M9 15l-3 3M15 15l3 3M3 7h6M15 7h6M3 19h6M15 19h6',
  map: 'M3 6l6-3l6 3l6-3v15l-6 3l-6-3l-6 3zM9 3v15M15 6v15', close: 'M5 5l14 14M19 5L5 19', up: 'M12 20V5M5 12l7-7l7 7', star: 'M12 3l2.7 6l6.3.7l-4.7 4.3l1.300 6.500L12 17.300L6.400 20.500l1.300-6.500L3 9.700L9.300 9z',
  walk: 'M13 4a1.500 1.500 0 1 0 0 .1M12 8l-2 6l-3 6M10 14l4 2l1 5M8 11l4-3l3 4l3 1', chart: 'M4 20V10M10 20V4M16 20v-7M22 20H2', cloud: 'M7 18h10a4 4 0 0 0 .5-8A6 6 0 0 0 6 9.500A4.300 4.300 0 0 0 7 18z',
  folder: 'M3 6h6l2 3h10v10H3z', copy: 'M8 8h12v12H8zM4 16V4h12', info: 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 11v5M12 8h.01', play: 'M7 4l13 8l-13 8z', pause: 'M7 4v16M17 4v16', plus: 'M12 5v14M5 12h14', minus: 'M5 12h14',
  drive: 'M3 13h18v6H3zM3 13l3-8h12l3 8M17 16h.01', shield: 'M12 3l8 3v6c0 5-3.500 8-8 9c-4.500-1-8-4-8-9V6z', badge: 'M12 3a6 6 0 1 0 0 12a6 6 0 0 0 0-12M8.500 14L7 22l5-3l5 3l-1.500-8', card: 'M3 5h18v14H3zM7 15l3-4l3 3l2-2l3 3', target: 'M12 3v4M12 17v4M3 12h4M17 12h4M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8',
};
export function icon(name: string): SVGSVGElement {
  const s = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  s.setAttribute('viewBox', '0 0 24 24'); s.setAttribute('aria-hidden', 'true'); s.classList.add('icon');
  const p = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  p.setAttribute('d', PATHS[name] ?? ''); s.append(p);
  return s;
}
export const button = (label: string, onclick: () => void, ic?: string, cls = '') =>
  h('button', { type: 'button', class: `btn ${cls}`, onclick }, ic ? icon(ic) : null, h('span', {}, label));
export const iconButton = (label: string, ic: string, onclick: () => void, cls = '') =>
  h('button', { type: 'button', class: `ib ${cls}`, 'aria-label': label, title: label, onclick }, icon(ic));

let texts: Record<string, string> = {};
export let lang = 'tr';
export function setTexts(map: Record<string, string>, language: string) { texts = map; lang = language; document.documentElement.lang = language; }
export const t = (key: string, ...args: (string | number)[]) =>
  (texts[key] ?? `[${key}]`).replace(/\{(\d)(?::[^}]*)?\}/g, (_, i) => { const a = args[+i]; return typeof a === 'number' ? num(a) : (a ?? ''); });

export const num = (n: number, digits = 0) => n.toLocaleString(lang === 'tr' ? 'tr-TR' : 'en-US', { maximumFractionDigits: digits });
export function size(bytes: number): string {
  const u = ['B', 'KB', 'MB', 'GB', 'TB', 'PB']; let v = Math.abs(bytes), i = 0;
  while (v >= 1024 && i < u.length - 1) { v /= 1024; i++; }
  return `${bytes < 0 ? '−' : ''}${num(v, i === 0 || v >= 100 ? 0 : v >= 10 ? 1 : 2)} ${u[i]}`;
}
export const date = (ms: number) => (ms > 0 ? new Date(ms).toLocaleDateString(lang === 'tr' ? 'tr-TR' : 'en-US', { year: 'numeric', month: 'short', day: 'numeric' }) : '–');
export const dateTime = (ms: number) => new Date(ms).toLocaleString(lang === 'tr' ? 'tr-TR' : 'en-US', { dateStyle: 'medium', timeStyle: 'short' });
export function duration(ms: number): string { const s = Math.floor(ms / 1000); return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`; }
