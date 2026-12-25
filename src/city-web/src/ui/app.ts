import { Color } from 'three';
import { send, sendDropped } from '../bridge';
import { Flag, raise, type Building, type City } from '../packet';
import type { CityScene } from '../scene/city';
import { AGE_COLORS, COLOR_BLIND, REMOVABLE_COLORS, SIZE_COLORS } from '../scene/themes';
import { holiday } from '../scene/season';
import { Drone, Recorder } from './tour';
import { Pad } from './gamepad';
import { pickFor } from './pick';
import type * as T from '../types';
import { lang, button, date, dateTime, duration, h, icon, iconButton, num, size, t } from './dom';
import { Labels, MiniMap, Plan2D } from './overlay';
import { cityCard } from './citycard';

const CATEGORIES = 10;
const basketKey = (b: HTMLElement) => { b.dataset.basket = ''; b.setAttribute('aria-keyshortcuts', 'Delete'); return b; };
type Tab = 'clean' | 'similar' | 'programs' | 'lists' | 'filters' | 'twins' | 'basket' | 'report';

export class App {
  private mapStale = false;
  readonly labels = new Labels(); readonly map = new MiniMap(); readonly plan = new Plan2D();
  meta?: T.CityMsg; settings?: T.SettingsMsg; demo = false; version = '';
  private readonly stage = h('div', { class: 'stage' });
  private readonly top = h('header', { class: 'top' });
  private readonly crumbs = h('nav', { class: 'crumbs' });
  private readonly search = h('input', { type: 'search', class: 'search', spellcheck: false, autocomplete: 'off' });
  private readonly hits = h('div', { class: 'hits', role: 'status' });
  private readonly progress = h('section', { class: 'progress', hidden: true });
  private readonly start = h('main', { class: 'start' });
  private readonly side = h('aside', { class: 'side', hidden: true });
  private readonly card = h('section', { 'aria-live': 'polite', class: 'card', hidden: true });
  private readonly legend = h('section', { class: 'legend' });
  private readonly corner = h('section', { class: 'corner' });
  private readonly time = h('section', { class: 'time', hidden: true });
  private readonly toasts = h('div', { class: 'toasts', role: 'status', 'aria-live': 'polite' });
  private readonly tip = h('div', { class: 'tip', hidden: true });
  private readonly notice = h('div', { class: 'notice', role: 'alert', hidden: true });
  private readonly photo = h('section', { class: 'photo', hidden: true });
  private readonly menu = h('div', { class: 'menu', role: 'menu', hidden: true }); private menuAt?: { x: number; y: number };
  private readonly drone: Drone; private readonly video: Recorder;
  private readonly peeks = new Map<number, T.PreviewMsg>(); private peekTimer = 0; private cardId = -1; private readonly peek = h('div', { class: 'peek', hidden: true });
  private readonly modal = h('div', { class: 'modal', hidden: true });
  private readonly basketButton: HTMLButtonElement; private readonly basketCount = h('b', { class: 'count', hidden: true });
  private tab: Tab = 'lists'; private listTab: keyof T.ListsMsg = 'files';
  private lists?: T.ListsMsg; private basket: T.BasketMsg = { rows: [], bytes: 0, risk: 0 }; private twins: T.DupMsg = { state: 'idle', done: 0, total: 0, groups: [], count: 0, saves: 0, buildings: [] };
  private clean?: T.CleanMsg; private chosen = new Set<number>(); private goal = 10;
  private report?: T.ReportMsg; private timeline?: T.TimeMsg; private growth?: T.GrowthMsg; private result?: T.SearchMsg; private hit = -1;
  private filter = { categories: new Set<number>(), minMb: 0, olderDays: 0, newerDays: 0, here: false };
  private searchTimer = 0; private lastScan?: T.ScanMsg; private smogShown = 0; private opened = new Set<number>(); private playing = 0;
  drives: T.Drive[] = [];

  constructor(root: HTMLElement, readonly scene: CityScene) {
    this.basketButton = iconButton('', 'basket', () => this.show('basket'));
    this.basketButton.append(this.basketCount);
    this.stage.append(scene.canvas, this.plan.canvas, this.labels.el);
    root.append(this.stage, this.top, this.notice, this.progress, this.legend, this.corner, this.side, this.card, this.time, this.start, this.photo, this.tip, this.menu, this.modal, this.toasts);
    scene.onPaint = () => { this.mapStale = true; this.plan.draw(); };
    scene.onFrame = () => { this.labels.update(scene); if (this.mapStale && scene.city) { this.mapStale = false; this.map.build(scene.city, (i) => this.css(i)); } this.map.update(scene); this.openNear(); };
    this.map.onGo = (x, z) => { scene.cam.target.set(x, 0, z); scene.cam.moved = true; };
    this.plan.scene = scene; this.plan.colorOf = (i) => this.css(i);
    this.plan.onPick = (i) => this.pick(i); this.plan.onEnter = (i, x, z) => this.enter(i, x, z); this.plan.onHover = (i, x, y) => this.hover(i, x, y);
    scene.cam.onExitWalk = () => this.toast(t('walk.left'));
    this.search.addEventListener('input', () => { clearTimeout(this.searchTimer); this.searchTimer = window.setTimeout(() => this.query(), 140); });
    this.search.addEventListener('keydown', (e) => {
      if (e.key === 'Enter') { e.preventDefault(); this.step(e.shiftKey ? -1 : 1); }
      if (e.key === 'Escape') { e.stopPropagation(); this.clearSearch(); scene.canvas.focus(); }
    });
    this.drone = new Drone(scene); this.drone.onVisit = (b) => this.toast(`${this.nameOf(b)} · ${size(b.mb * 1048576)}`); this.drone.onStop = () => this.video.stop();
    this.video = new Recorder(scene.canvas, (v) => void sendVideo(v));
    const pad = new Pad(scene.cam, { 0: () => { const p = scene.cam.spot, i = scene.cam.walking ? this.ahead() : scene.buildingAt(p.x, p.z); this.pick(i >= 0 ? i : scene.pick(innerWidth / 2, innerHeight / 2)); }, 1: () => { if (scene.cam.walking) scene.cam.leaveWalk(); else { this.card.hidden = true; scene.select(-1); } }, 2: () => this.walk(), 3: () => this.whole(), 9: () => this.fly() }, () => this.toast(t('pad.found')));
    scene.onTick = () => { if (this.start.hidden) pad.poll(); };
    this.wireStage(); this.wireKeys(); this.wireDrop();
  }

  private css(i: number) { const b = this.scene.city!.buildings[i]!; return `#${this.scene.colorOf(b, this.ink).getHexString()}`; }
  private readonly ink = new Color();

  /** Metinler geldikten sonra sabit parçaları kurar. Dil değişince yeniden çağrılır. */
  render() {
    this.search.placeholder = t('search.placeholder'); this.search.setAttribute('aria-label', t('search.placeholder'));
    this.basketButton.title = t('basket.title'); this.basketButton.setAttribute('aria-label', t('basket.title'));
    this.scene.canvas.tabIndex = 0; this.scene.canvas.setAttribute('role', 'application'); this.scene.canvas.setAttribute('aria-label', t('city.canvas')); this.plan.canvas.setAttribute('aria-label', t('city.plan'));
    this.crumbs.setAttribute('aria-label', t('nav.path'));
    this.top.replaceChildren(
      iconButton(t('nav.home'), 'home', () => send('home')), this.crumbs,
      h('div', { class: 'searchbox' }, icon('search'), this.search, this.hits, iconButton(t('search.prev'), 'up', () => this.step(-1), 'mini'), iconButton(t('search.next'), 'up', () => this.step(1), 'mini down')),
      h('div', { class: 'tools' },
        iconButton(t('filter.title'), 'filter', () => this.show('filters')), iconButton(t('lists.title'), 'list', () => this.show('lists')),
        iconButton(t('clean.title'), 'broom', () => this.show('clean')), iconButton(t('twins.title'), 'twins', () => this.show('twins')), iconButton(t('time.title'), 'clock', () => this.toggleTime()),
        iconButton(t('report.title'), 'chart', () => { send('report'); this.show('report'); }), this.basketButton,
        iconButton(t('view.plan'), 'map', () => this.togglePlan()), iconButton(t('photo.title'), 'camera', () => this.togglePhoto()),
        iconButton(t('settings.title'), 'gear', () => send('openSettings'))));
    this.corner.replaceChildren(
      h('div', { class: 'zoom' }, iconButton(t('view.zoomIn'), 'plus', () => this.zoom(0.7)), iconButton(t('view.zoomOut'), 'minus', () => this.zoom(1.4)), iconButton(t('view.whole'), 'target', () => this.whole()), iconButton(t('walk.enter'), 'walk', () => this.walk()), iconButton(t('drive.start'), 'car', () => this.drive()), iconButton(t('drone.start'), 'drone', () => this.fly())),
      this.map.canvas);
    this.renderLegend(); this.renderCrumbs(); this.renderSide(); this.renderStart();
  }

  // ---- Başlangıç ekranı ----
  setDrives(d: T.Drive[]) { this.drives = d; this.renderStart(); }
  goStart() { this.start.hidden = false; this.card.hidden = true; this.side.hidden = true; this.time.hidden = true; document.body.classList.remove('in-city'); send('drives'); }
  private renderStart() {
    if (this.start.hidden) return;
    this.start.replaceChildren(h('div', { class: 'welcome' },
      h('div', { class: 'brand' }, logo(), h('div', {}, h('h1', {}, 'Bytropolis'), h('p', {}, t('start.tagline')))),
      h('h2', {}, t('start.pick')),
      this.drives.length === 0 ? h('p', { class: 'empty' }, t('start.noDrives')) : h('div', { class: 'drives' }, ...this.drives.map((d) => {
        const used = d.total - d.free, p = d.total ? used / d.total : 0;
        return h('button', { type: 'button', class: 'drive', onclick: () => send('scan', { key: d.key }) }, icon('drive'),
          h('div', {}, h('strong', {}, d.name), h('small', {}, `${t(`drive.${d.kind}`)} · ${d.fs}`),
            h('span', { class: `bar ${p >= 0.95 ? 'full' : p >= 0.85 ? 'warn' : ''}`, role: 'img', 'aria-label': t('drive.used', `${num(p * 100)}%`) }, bar(p)),
            h('small', {}, t('drive.space', size(used), size(d.total), `${num(p * 100)}%`)),
            d.cached ? h('small', { class: 'cached' }, t('drive.cached', ago(d.cached))) : null));
      })),
      h('div', { class: 'row' }, button(t('start.folder'), () => send('pickFolder'), 'folder'), button(t('start.demo'), () => send('demo'), 'play', 'quiet'), button(t('settings.title'), () => send('openSettings'), 'gear', 'quiet')),
      h('p', { class: 'drop' }, t('start.drop')), h('p', { class: 'privacy' }, icon('shield'), t('start.privacy'))));
  }

  // ---- Tarama ----
  scan(s: T.ScanMsg) {
    this.lastScan = s;
    const active = s.state === 'running' || s.state === 'paused';
    this.progress.hidden = !active;
    if (s.state === 'canceled') this.toast(t(this.meta?.stale ? 'scan.canceledOld' : 'scan.canceled'));
    if (s.state === 'failed') this.toast(t('scan.failed'), true);
    if (s.state === 'completed') this.toast(t('scan.done', s.files, size(s.bytes), duration(s.elapsed)));
    if (!active) return;
    if (!this.progress.firstChild) this.progress.append(h('div', { class: 'figures' }), h('span', { class: 'bar' }, h('i')), h('small', { class: 'now' }), h('div', { class: 'row' }));
    const [fig, line, now, row] = this.progress.children as unknown as HTMLElement[];
    const cell = (label: string, v: string) => h('div', {}, h('b', {}, v), h('small', {}, label));
    fig!.replaceChildren(cell(t('scan.files'), num(s.files)), cell(t('scan.folders'), num(s.folders)), cell(t('scan.size'), size(s.bytes)), cell(t('scan.time'), duration(s.elapsed)), ...(s.denied ? [cell(t('scan.denied'), num(s.denied))] : []));
    line!.classList.toggle('unknown', s.estimate === null); (line!.firstElementChild as HTMLElement).style.width = `${(s.estimate ?? 1) * 100}%`;
    now!.textContent = (s.estimate === null ? t('scan.unknown') : t('scan.estimate', `${num(s.estimate * 100)}%`)) + ` · ${s.current}`;
    const state = s.state; if (row!.dataset['state'] !== state) { row!.dataset['state'] = state; row!.replaceChildren(button(t(state === 'paused' ? 'scan.resume' : 'scan.pause'), () => send(state === 'paused' ? 'resume' : 'pause'), state === 'paused' ? 'play' : 'pause'), button(t('scan.cancel'), () => send('cancel'), 'close', 'quiet')); }
  }

  // ---- Şehir ----
  setCity(city: City, meta: T.CityMsg) {
    const first = !this.start.hidden || !this.scene.city;
    this.meta = meta; this.start.hidden = true; this.peeks.clear(); this.closeMenu(); document.body.classList.add('in-city'); this.opened.clear();
    this.scene.settings.fill = meta.total ? meta.used / meta.total : 0;
    this.scene.effects.clear(); this.lift = raise(city);
    this.scene.build(city, meta.keep && !first);
    this.map.build(city, (i) => this.css(i)); this.plan.build(city); this.plan.matches = undefined;
    this.renderCrumbs(); this.renderLegend(); this.warnFull();
    if (!meta.keep) { this.card.hidden = true; }
    if (city.buildings.length === 0 && !meta.scanning) this.toast(t('city.empty'));
    if (this.result?.active) this.query();
    if (!this.time.hidden) { if (this.growth) send('growth', { days: 30 }); this.renderTime(); }
  }

  private lift = 1;
  /** Açılan apartmanın dairelerini sahneye ekler: şehrin sonuna eklenmiş binalar gibi davranırlar. */
  detail(city: City, home: number) {
    const s = this.scene, base = s.city, b = base?.buildings[home]; if (!base || !b) return;
    const y = s.baseY[home]!, start = base.buildings.length;
    const added = city.buildings.map((n, i) => ({ ...n, name: n.name, h: n.h * this.lift, index: start + i, district: b.district }));
    const next: City = { ...base, buildings: [...base.buildings, ...added] };
    const { selected } = s;
    next.buildings[home] = { ...b, name: b.name, h: 0.05 };
    const matches = this.result?.active;
    s.build(next, true); void y; if (selected >= 0) s.select(selected);
    this.map.build(next, (i) => this.css(i)); this.plan.build(next); if (matches) this.query();
  }
  private openNear() {
    const s = this.scene, i = s.hovered >= 0 ? s.hovered : s.buildingAt(s.cam.spot.x, s.cam.spot.z); if (!s.city || this.lastScan?.state === 'running') return;
    const b = s.city.buildings[i]; if (!b || !(b.flags & Flag.Apartment) || this.opened.has(i)) return;
    const d = Math.hypot(b.x + b.w / 2 - s.cam.position.x, s.cam.position.y - b.h, b.z + b.d / 2 - s.cam.position.z);
    if (d < Math.max(b.w, b.d) * 4.5 + 4) { this.opened.add(i); send('openApartment', { building: i }); }
  }

  private renderCrumbs() {
    const m = this.meta; if (!m) { this.crumbs.replaceChildren(); return; }
    this.crumbs.replaceChildren(...m.path.flatMap((p, i) => [i ? h('span', { class: 'sep', 'aria-hidden': 'true' }, '›') : null, h('button', { type: 'button', class: i === m.path.length - 1 ? 'here' : '', onclick: () => (i === m.path.length - 1 ? send('card', { id: p.id, apartment: false }) : send('focus', { id: p.id })), title: i === m.path.length - 1 ? t('nav.about') : undefined, 'aria-current': i === m.path.length - 1 ? 'location' : undefined }, p.name)]).filter(Boolean) as Node[],
      h('small', {}, `${size(this.settings?.showLogical ? m.logical : m.bytes)} · ${t('city.population', m.files)}`));
    const old = m.past ? t('time.viewing', dateTime(m.past)) : m.stale && m.scannedAt ? t('scan.stale', ago(m.scannedAt)) : '';
    if (old) this.crumbs.append(h('span', { class: 'badge' }, old));
    if (m.live && !m.past) this.crumbs.append(h('span', { class: 'badge live' }, t('live.on')));
  }

  private warnFull() {
    const m = this.meta!, p = m.total ? m.used / m.total : 0, level = p >= 0.95 ? 2 : p >= 0.85 ? 1 : 0;
    if (level === 0 || level <= this.smogShown) return;
    this.smogShown = level;
    if (level === 2) { this.notice.hidden = false; this.notice.replaceChildren(h('strong', {}, t('smog.title', `${num(p * 100, 1)}%`)), h('span', {}, t('smog.text', size(m.total - m.used))), iconButton(t('common.close'), 'close', () => { this.notice.hidden = true; }, 'mini')); }
    else this.toast(t('smog.light', `${num(p * 100)}%`));
  }

  private renderLegend() {
    const s = this.settings; if (!s) return;
    const item = (color: string, text: string, sign = '') => h('li', {}, swatch(color, sign), text);
    const p = s.colorBlind ? COLOR_BLIND : this.scene.theme.styles;
    const rows = s.colorMode === 'type' ? [1, 2, 3, 4, 5, 6, 7, 8, 9, 0].map((i) => item(p[i]!, t(`type.${i}`), SIGN[i]))
      : s.colorMode === 'age' ? AGE_COLORS.map((c, i) => item(c, t(`age.${i}`), String(i + 1)))
      : s.colorMode === 'size' ? SIZE_COLORS.map((c, i) => item(c, t(`sizes.${i}`), String(i + 1)))
      : REMOVABLE_COLORS.map((c, i) => item(c, t(`removable.${i}`), ['✕', '!', '·', '~', '↻'][i]));
    const select = h('select', { 'aria-label': t('legend.mode'), onchange: () => send('setting', { key: 'colorMode', value: select.value }) }, ...['type', 'age', 'size', 'removable'].map((m) => h('option', { value: m, selected: m === s.colorMode }, t(`legend.${m}`))));
    const gap = this.meta?.unaccounted;
    this.legend.replaceChildren(h('details', { open: this.legend.querySelector('details')?.open ?? innerHeight > 760 }, h('summary', {}, t('legend.title')), select, h('ul', {}, ...rows), h('p', {}, t('legend.height'))),
      s.bookmarks.length ? h('div', { class: 'marks' }, h('h3', {}, t('marks.title')), ...s.bookmarks.map((b) => button(b.name, () => send('goBookmark', { index: b.index }), 'star', 'quiet')).map((b, i) => { if (i < 9) { b.append(h('kbd', {}, String(i + 1))); b.title = t('marks.key', i + 1); } return b; })) : h('span'),
      gap !== null && gap !== undefined ? h('p', { class: 'gap', title: t('gap.why') }, t('gap.label'), h('b', {}, size(gap))) : h('span'));
  }

  // ---- Seçim ve kart ----
  private wireStage() {
    const c = this.scene.canvas; let last = 0;
    c.addEventListener('pointermove', (e) => { if (e.buttons || performance.now() - last < 40) return; last = performance.now(); this.hover(this.scene.pick(e.clientX, e.clientY), e.clientX, e.clientY); });
    c.addEventListener('pointerleave', () => { this.tip.hidden = true; this.scene.hover(-1); });
    c.addEventListener('click', (e) => {
      if (this.scene.cam.dragged) return;
      const i = this.scene.pick(e.clientX, e.clientY), g = i < 0 ? this.scene.cam.groundAt(e.clientX, e.clientY) : null, d = g ? this.scene.districtAt(g.x, g.z) : undefined;
      this.pick(i); if (d) send('card', { id: d.id, apartment: false }); // Boş arsaya tıklamak mahallenin kartını açar.
    });
    c.addEventListener('contextmenu', (e) => {
      if (this.scene.cam.dragged || this.scene.cam.walking) return;
      const i = this.scene.pick(e.clientX, e.clientY), g = i < 0 ? this.scene.cam.groundAt(e.clientX, e.clientY) : null, d = g ? this.scene.districtAt(g.x, g.z) : undefined;
      if (i < 0 && !d) return;
      this.menuAt = { x: e.clientX, y: e.clientY }; this.tip.hidden = true;
      this.pick(i); if (d) send('card', { id: d.id, apartment: false });
    });
    c.addEventListener('dblclick', (e) => { const g = this.scene.cam.groundAt(e.clientX, e.clientY); this.enter(this.scene.pick(e.clientX, e.clientY), g?.x ?? NaN, g?.z ?? NaN); });
  }
  private hover(i: number, x: number, y: number) {
    this.scene.hover(i);
    const b = this.scene.city?.buildings[i];
    clearTimeout(this.peekTimer);
    this.tip.hidden = !b || !this.menu.hidden; if (!b) return;
    this.tip.replaceChildren(h('b', {}, this.nameOf(b)), h('span', {}, `${size(b.mb * 1048576)}${b.count !== 1 ? ` · ${t('city.population', b.count)}` : ''}`), ...marks(b).map((m) => h('em', {}, m)));
    if (!(b.flags & (Flag.Apartment | Flag.FolderBlock))) {
      const p = this.peeks.get(b.id); if (p) this.tip.append(...this.peekOf(p)); else this.peekTimer = window.setTimeout(() => send('preview', { id: b.id }), 450);
    }
    this.placeTip(x, y);
  }
  private tipAt = { x: 0, y: 0 };
  private placeTip(x: number, y: number) {
    this.tipAt = { x, y };
    const r = this.tip.getBoundingClientRect();
    this.tip.style.transform = `translate(${Math.min(x + 14, innerWidth - r.width - 8)}px,${Math.min(y + 16, innerHeight - r.height - 8)}px)`;
  }
  private nameOf(b: Building) { return b.flags & Flag.Apartment ? t('city.apartment', b.count) : b.name; }

  pick(i: number) {
    this.scene.select(i); this.plan.draw();
    const b = this.scene.city?.buildings[i];
    if (!b) { this.card.hidden = true; return; }
    send('card', { id: b.id, apartment: !!(b.flags & Flag.Apartment) });
  }
  private enter(i: number, x: number, z: number) {
    const s = this.scene, b = s.city?.buildings[i];
    if (b && b.flags & (Flag.Apartment | Flag.FolderBlock)) { send('focus', { id: b.id }); return; }
    const d = b ? s.city!.districts[b.district] : s.districtAt(x, z); if (!d) return;
    // Bir üst mahalleden tek tek inilir: çift tıklama bakılan yerin hemen altındaki klasöre girer.
    let n = d; while (n.depth > 1) n = s.city!.districts[n.parent]!;
    if (n.depth === 1) send('focus', { id: n.id }); else if (b) s.flyToBuilding(b);
  }

  setPreview(p: T.PreviewMsg) {
    if (!p.text && !p.image) return;
    this.peeks.set(p.id, p); if (this.peeks.size > 60) this.peeks.delete(this.peeks.keys().next().value!);
    if (this.cardId === p.id) { this.peek.replaceChildren(...this.peekOf(p)); this.peek.hidden = false; }
    const b = this.scene.city?.buildings[this.scene.hovered];
    if (b?.id === p.id && !this.tip.hidden && !this.tip.querySelector('img, pre')) { this.tip.append(...this.peekOf(p)); this.placeTip(this.tipAt.x, this.tipAt.y); }
  }
  private peekOf(p: T.PreviewMsg): Node[] { return p.image ? [h('img', { src: `data:image/jpeg;base64,${p.image}`, alt: t('card.preview') })] : [h('pre', {}, p.text ?? '')]; }

  // ---- Sağ tık menüsü (K2) ----
  private openMenu(c: T.CardMsg, at: { x: number; y: number }) {
    const item = (label: string, ic: string, run: () => void) => h('button', { type: 'button', role: 'menuitem', onclick: () => { this.closeMenu(); this.scene.canvas.focus(); run(); } }, icon(ic), h('span', {}, label));
    const go = (type: string) => () => send(type, { id: c.id });
    const items = [c.folder || c.apartment ? item(t('card.enter'), 'target', go('focus')) : null, item(t('card.reveal'), 'folder', go('reveal')), item(t('card.copy'), 'copy', go('copyPath')),
      c.folder ? item(t(c.bookmark ? 'card.unmark' : 'card.mark'), 'star', go('bookmark')) : null, item(t('card.properties'), 'info', go('properties')),
      c.basket ? item(t('basket.remove'), 'minus', go('basketRemove')) : c.canAdd ? item(t('basket.add'), 'basket', go('basketAdd')) : null].filter((x) => x !== null);
    this.menu.replaceChildren(h('b', { title: c.name }, c.apartment ? t('city.apartment', c.files) : c.name), ...items); this.menu.hidden = false; this.tip.hidden = true;
    const r = this.menu.getBoundingClientRect();
    this.menu.style.transform = `translate(${Math.max(4, Math.min(at.x, innerWidth - r.width - 6))}px,${Math.max(4, Math.min(at.y, innerHeight - r.height - 6))}px)`;
    items[0]!.focus();
  }
  private closeMenu() { this.menu.hidden = true; this.menuAt = undefined; }

  // ---- Drone ve video (K4, K5) ----
  private drive() { if (!this.scene.city || !this.plan.canvas.hidden || this.scene.car.active) return; this.drone.stop(); this.scene.car.start(this.scene); this.scene.canvas.focus(); this.toast(t('drive.help')); }
  /** İndirilenler'e dosya geldi (G3). */
  arrived(ship: boolean) { const s = this.scene; if (s.settings.reduceMotion || s.quality === 'low' || !s.settings.scenery) return; if (s.surroundings.arrive(ship ? 'ship' : 'plane')) this.toast(t(ship ? 'live.ship' : 'live.plane')); }
  private fly() { if (!this.scene.city || !this.plan.canvas.hidden) return; if (this.drone.running) { this.drone.stop(); return; } if (this.drone.start()) this.toast(t('drone.help')); }
  private film() {
    if (!this.scene.city || !this.plan.canvas.hidden) return;
    if (!this.video.start()) { this.toast(t('video.failed'), true); return; }
    this.labels.enabled = true; if (!this.photo.hidden) this.togglePhoto();
    this.toast(t('video.recording')); this.drone.start();
  }
  /** Yürürken bakılan binayı bulur. */
  private ahead() { return this.scene.pick(innerWidth / 2, innerHeight / 2); }

  showCard(c: T.CardMsg) {
    this.cardId = c.folder || c.apartment ? -1 : c.id; this.peek.hidden = true; this.peek.replaceChildren();
    if (this.cardId >= 0) { const p = this.peeks.get(c.id); if (p) { this.peek.replaceChildren(...this.peekOf(p)); this.peek.hidden = false; } else send('preview', { id: c.id }); }
    if (this.menuAt) { const at = this.menuAt; this.menuAt = undefined; this.openMenu(c, at); }
    const line = (k: string, v: string, extra = '') => h('div', { class: 'line' }, h('dt', {}, k), h('dd', { title: extra || undefined }, v));
    const act = (label: string, ic: string, type: string) => button(label, () => send(type, { id: c.id }), ic, 'quiet');
    this.card.hidden = false;
    this.card.replaceChildren(
      h('header', {}, h('div', {}, h('small', {}, c.apartment ? t('card.apartment') : c.folder ? t('card.folder') : t(`type.${c.category}`)), h('h2', { title: c.name }, c.apartment ? t('city.apartment', c.files) : c.name)), iconButton(t('common.close'), 'close', () => { this.card.hidden = true; this.scene.select(-1); })),
      this.peek, h('p', { class: 'path', title: c.path }, c.path),
      h('dl', {}, line(t('card.allocated'), size(c.allocated)), line(t('card.logical'), size(c.logical)), c.folder || c.apartment ? line(t('scan.files'), num(c.files)) : null,
        ...(c.folder || c.apartment ? [] : [line(t('card.created'), date(c.created)), line(t('card.modified'), date(c.modified)), line(t('card.lastUsed'), date(c.lastUsed), t('card.lastUsedWhy'))]), c.app ? line(t('card.app'), c.app) : null),
      ...c.notes.map((n) => h('p', { class: 'note' }, n)),
      h('div', { class: 'row' }, act(t('card.reveal'), 'folder', 'reveal'), act(t('card.copy'), 'copy', 'copyPath'), act(t('card.properties'), 'info', 'properties'),
        c.folder ? button(t(c.bookmark ? 'card.unmark' : 'card.mark'), () => send('bookmark', { id: c.id }), 'star', c.bookmark ? 'quiet on' : 'quiet') : null,
        c.folder || c.apartment ? button(t('card.enter'), () => send('focus', { id: c.id }), 'target', 'quiet') : null),
      c.apartment ? h('p', { class: 'why' }, t('card.apartmentWhy')) : c.basket ? basketKey(button(t('basket.remove'), () => send('basketRemove', { id: c.id }), 'minus', 'wide'))
        : c.canAdd ? basketKey(button(t('basket.add'), () => send('basketAdd', { id: c.id }), 'basket', 'wide primary')) : h('p', { class: 'why' }, icon('shield'), c.reason ?? ''));
  }

  // ---- Arama ve filtre ----
  query() {
    const f = this.filter;
    send('search', { text: this.search.value.trim(), categories: [...f.categories], minBytes: f.minMb * 1048576, olderDays: f.olderDays, newerDays: f.newerDays, here: f.here });
  }
  clearSearch() { this.search.value = ''; this.filter = { categories: new Set(), minMb: 0, olderDays: 0, newerDays: 0, here: false }; this.query(); this.renderSide(); }
  setSearch(r: T.SearchMsg) {
    this.result = r; this.hit = -1;
    const set = r.active ? new Set(r.buildings) : undefined;
    this.scene.setHighlight(set); this.plan.matches = set; this.plan.draw();
    this.hits.textContent = r.active ? (r.total ? t('search.count', r.total, size(r.bytes)) : t('search.none')) : '';
    if (this.tab === 'filters') this.renderSide();
  }
  private step(d: number) {
    const r = this.result; if (!r?.active || r.rows.length === 0) return;
    this.hit = (this.hit + d + r.rows.length) % r.rows.length;
    this.hits.textContent = t('search.at', this.hit + 1, r.total);
    send('locate', { id: r.rows[this.hit]!.id });
  }
  /** C# düğümün sahnedeki binasını bulunca buraya gelir. */
  located(building: number, id: number) {
    const b = this.scene.city?.buildings[building]; if (!b) return;
    this.scene.select(building); if (this.plan.canvas.hidden) this.scene.flyToBuilding(b); else this.plan.center(building);
    send('card', { id, apartment: false });
  }

  // ---- Yan panel ----
  show(tab: Tab) {
    if (!this.side.hidden && this.tab === tab) { this.side.hidden = true; return; }
    this.tab = tab; this.side.hidden = false; if (tab === 'lists') send('lists'); if (tab === 'clean') { this.clean = undefined; this.chosen.clear(); send('cleanup'); }
    this.renderSide(); (this.side.querySelector('button,input,select') as HTMLElement | null)?.focus();
  }
  setLists(l: T.ListsMsg) { this.lists = l; if (this.tab === 'lists') this.renderSide(); }
  setClean(m: T.CleanMsg) { this.clean = m; this.chosen = new Set(m.steps.filter((s) => s.key === 'temporary').flatMap((s) => s.rows.map((r) => r.id))); if (this.tab === 'clean') this.renderSide(); }
  setBasket(b: T.BasketMsg) { this.basket = b; this.basketCount.hidden = b.rows.length === 0; this.basketCount.textContent = String(b.rows.length); if (this.tab === 'basket') this.renderSide(); }
  setTwins(d: T.DupMsg) { const done = d.state === 'done' && this.twins.state !== 'done'; this.twins = d; if (d.state === 'done' && this.tab === 'twins' && !this.side.hidden) this.scene.setGroups(d.buildings); if (done) this.toast(t('twins.done', d.count, size(d.saves))); if (this.tab === 'twins') this.renderSide(); }
  private similar: T.SimilarMsg = { state: 'idle', done: 0, total: 0, groups: [] }; private programs?: T.ProgramsMsg;
  setSimilar(m: T.SimilarMsg) { this.similar = m; if (this.tab === 'similar') this.renderSide(); }
  setPrograms(m: T.ProgramsMsg) { this.programs = m; if (this.tab === 'programs') this.renderSide(); }
  setReport(r: T.ReportMsg) { this.report = r; if (this.tab === 'report') this.renderSide(); }

  private renderSide() {
    if (this.side.hidden) return;
    if (this.tab !== 'twins' && this.scene.city) this.scene.setGroups(undefined);
    const scroll = this.side.querySelector('.scroll')?.scrollTop ?? 0;
    const body = { similar: () => this.similarView(), programs: () => this.programsView(), clean: () => this.cleanView(), lists: () => this.listsView(), filters: () => this.filtersView(), twins: () => this.twinsView(), basket: () => this.basketView(), report: () => this.reportView() }[this.tab]();
    this.side.replaceChildren(h('header', {}, h('h2', {}, t(`${this.tab === 'filters' ? 'filter' : this.tab}.title`)), iconButton(t('common.close'), 'close', () => { this.side.hidden = true; this.scene.setGroups(undefined); })), h('div', { class: 'scroll' }, ...body));
    this.side.querySelector('.scroll')!.scrollTop = scroll;
  }
  private row(r: T.Row, extra?: Node) {
    return h('li', {}, h('button', { type: 'button', class: 'item', onclick: () => send('locate', { id: r.id }) }, h('i', { class: 'sign', 'aria-hidden': 'true' }, SIGN[r.category] ?? '▣'), h('span', {}, h('b', { title: r.name }, r.name), h('small', { title: r.where }, r.note ?? r.where)), h('strong', {}, size(r.bytes))), extra);
  }
  private listsView(): Node[] {
    const l = this.lists; if (!l) return [h('p', { class: 'empty' }, t('common.loading'))];
    const tabs = h('div', { class: 'tabs', role: 'tablist' }, ...(['files', 'folders', 'types', 'waste', 'abandoned', 'denied'] as const).map((k) => h('button', { type: 'button', role: 'tab', 'aria-selected': String(k === this.listTab), onclick: () => { this.listTab = k; this.renderSide(); } }, t(`lists.${k}`))));
    if (this.listTab === 'types') {
      const max = Math.max(1, ...l.types.map((x) => x.bytes)), p = this.settings?.colorBlind ? COLOR_BLIND : this.scene.theme.styles;
      return [tabs, h('ul', { class: 'types' }, ...l.types.map((x) => h('li', {}, h('button', { type: 'button', onclick: () => { this.filter.categories = new Set([x.category]); this.query(); } }, swatch(p[x.category]!, SIGN[x.category]), h('span', {}, t(`type.${x.category}`), h('small', {}, t('city.population', x.files))), h('strong', {}, size(x.bytes)), h('span', { class: 'bar' }, bar(x.bytes / max))))))];
    }
    const rows = l[this.listTab] as T.Row[];
    const about = { files: '', folders: '', waste: t('lists.wasteAbout'), abandoned: t('lists.abandonedAbout', this.settings?.abandonedDays ?? 365), denied: t('lists.deniedAbout') }[this.listTab];
    return [tabs, about ? h('p', { class: 'about' }, about) : h('span'), rows.length ? h('ul', { class: 'rows' }, ...rows.map((r) => this.row(r))) : h('p', { class: 'empty' }, t(this.listTab === 'waste' ? 'lists.clean' : 'lists.none'))];
  }
  private cleanView(): Node[] {
    const m = this.clean; if (!m) return [h('p', { class: 'empty' }, t('common.loading'))];
    const goal = h('input', { type: 'number', min: '1', max: '9999', value: String(this.goal), 'aria-label': t('clean.goal') });
    const suggest = () => { this.goal = Math.max(1, +goal.value || 1); const p = pickFor(m.steps, this.goal * 1073741824); this.chosen = new Set(p.ids); if (p.bytes < this.goal * 1073741824) this.toast(t('clean.short', size(p.bytes))); this.renderSide(); };
    goal.addEventListener('keydown', (e) => { if (e.key === 'Enter') suggest(); });
    const total = h('p', { class: 'total', role: 'status' }), add = button(t('clean.add'), () => { send('basketAddMany', { ids: [...this.chosen] }); this.show('basket'); }, 'basket', 'wide primary');
    const count = () => { const rows = m.steps.flatMap((s) => s.rows).filter((r) => this.chosen.has(r.id)); total.textContent = t('clean.chosen', rows.length, size(rows.reduce((a, r) => a + r.bytes, 0))); add.disabled = rows.length === 0; };
    const steps = m.steps.filter((s) => s.count > 0).map((s) => {
      const boxes = s.rows.map((r) => { const c = h('input', { type: 'checkbox', checked: this.chosen.has(r.id), 'aria-label': r.name, onchange: () => { if (c.checked) this.chosen.add(r.id); else this.chosen.delete(r.id); sync(); count(); } }); return c; });
      const all = h('input', { type: 'checkbox', onchange: () => { s.rows.forEach((r, i) => { boxes[i]!.checked = all.checked; if (all.checked) this.chosen.add(r.id); else this.chosen.delete(r.id); }); sync(); count(); } });
      const sync = () => { const n = s.rows.filter((r) => this.chosen.has(r.id)).length; all.checked = n === s.rows.length; all.indeterminate = n > 0 && n < s.rows.length; }; sync();
      return h('details', { class: 'step' }, h('summary', {}, h('span', {}, t(`clean.${s.key}`), h('small', {}, t('basket.total', s.count, size(s.bytes))))), h('p', { class: 'about' }, t(`clean.${s.key}.about`)),
        h('label', { class: 'check' }, all, t('clean.all', size(s.rows.reduce((a, r) => a + r.bytes, 0)))),
        h('ul', { class: 'rows' }, ...s.rows.map((r, i) => { const li = this.row(r); li.prepend(boxes[i]!); return li; })), s.count > s.rows.length ? h('p', { class: 'about' }, t('clean.more', s.count - s.rows.length)) : null);
    });
    count();
    return [h('p', { class: 'about' }, t('clean.about')), h('label', { class: 'field' }, h('span', {}, t('clean.goal')), h('span', { class: 'goal' }, goal, button(t('clean.suggest'), suggest, 'target'))),
      ...(steps.length ? [...steps, total, add] : [h('p', { class: 'empty' }, t('clean.none'))]),
      h('div', { class: 'row' }, button(t('similar.title'), () => this.show('similar'), 'camera', 'quiet'), button(t('programs.title'), () => { this.show('programs'); send('programs'); }, 'list', 'quiet'), m.twinsDone ? null : button(t('clean.findTwins'), () => this.show('twins'), 'twins', 'quiet'), button(t('clean.again'), () => { this.clean = undefined; this.renderSide(); send('cleanup'); }, 'clock', 'quiet'))];
  }
  weekly(m: T.WeeklyMsg) {
    const list = (title: string, rows: T.Row[], sign: string) => rows.length ? h('section', {}, h('h3', {}, title), h('ul', { class: 'rows' }, ...rows.map((r) => h('li', {}, h('button', { type: 'button', class: 'item', disabled: r.id < 0, onclick: () => { this.closeModal(); send('locate', { id: r.id }); } }, h('span', {}, h('b', { title: r.name }, r.name), h('small', { title: r.where }, r.where)), h('strong', {}, `${sign}${size(r.bytes)}`)))))) : h('span');
    this.openModal(t('weekly.title'), h('p', { class: 'lead' }, t('weekly.total', size(m.built), size(m.demolished))), h('p', { class: 'about' }, t('weekly.range', date(m.from), date(m.to))),
      m.grown.length + m.gone.length ? h('div', { class: 'week' }, list(t('weekly.grown'), m.grown, '+'), list(t('weekly.gone'), m.gone, '−')) : h('p', { class: 'empty' }, t('weekly.same')), h('div', { class: 'row end' }, button(t('common.close'), () => this.closeModal(), undefined, 'primary')));
  }
  private filtersView(): Node[] {
    const f = this.filter, pick = (label: string, key: 'minMb' | 'olderDays' | 'newerDays', options: [number, string][]) => {
      const s = h('select', { onchange: () => { f[key] = +s.value; this.query(); } }, ...options.map(([v, x]) => h('option', { value: String(v), selected: f[key] === v }, x)));
      return h('label', { class: 'field' }, h('span', {}, label), s);
    };
    const any = t('filter.any'), here = h('input', { type: 'checkbox', checked: f.here, onchange: () => { f.here = here.checked; this.query(); } });
    return [h('fieldset', {}, h('legend', {}, t('filter.type')), ...Array.from({ length: CATEGORIES }, (_, i) => { const c = h('input', { type: 'checkbox', checked: f.categories.has(i), onchange: () => { if (c.checked) f.categories.add(i); else f.categories.delete(i); this.query(); } }); return h('label', { class: 'check' }, c, `${SIGN[i]} ${t(`type.${i}`)}`); })),
      pick(t('filter.size'), 'minMb', [[0, any], [1, '≥ 1 MB'], [10, '≥ 10 MB'], [100, '≥ 100 MB'], [1024, '≥ 1 GB'], [10240, '≥ 10 GB']]),
      pick(t('filter.older'), 'olderDays', [[0, any], [30, t('filter.months', 1)], [180, t('filter.months', 6)], [365, t('filter.years', 1)], [1095, t('filter.years', 3)]]),
      pick(t('filter.newer'), 'newerDays', [[0, any], [1, t('filter.days', 1)], [7, t('filter.days', 7)], [30, t('filter.months', 1)], [365, t('filter.years', 1)]]),
      h('label', { class: 'check' }, here, t('filter.here')), button(t('filter.clear'), () => this.clearSearch(), 'close', 'quiet'),
      ...(this.result?.active ? [h('p', { class: 'about' }, this.result.total ? t('search.count', this.result.total, size(this.result.bytes)) : t('search.none')), h('ul', { class: 'rows' }, ...this.result.rows.map((r) => this.row(r)))] : [])];
  }
  private twinsView(): Node[] {
    const d = this.twins, out: Node[] = [h('p', { class: 'about' }, t('twins.about'))];
    if (d.state === 'running' || d.state === 'paused') {
      out.push(h('span', { class: 'bar', role: 'progressbar', 'aria-valuenow': String(Math.round((d.done / Math.max(1, d.total)) * 100)) }, bar(d.done / Math.max(1, d.total))), h('p', { class: 'about' }, t('twins.progress', size(d.done), size(d.total))),
        h('div', { class: 'row' }, button(t(d.state === 'paused' ? 'scan.resume' : 'scan.pause'), () => send(d.state === 'paused' ? 'twinsResume' : 'twinsPause'), d.state === 'paused' ? 'play' : 'pause'), button(t('scan.cancel'), () => send('twinsCancel'), 'close', 'quiet')));
      return out;
    }
    out.push(button(t(d.state === 'done' ? 'twins.again' : 'twins.start'), () => send('twinsStart'), 'twins', 'wide primary'));
    if (d.state !== 'done') return out;
    if (d.groups.length === 0) { out.push(h('p', { class: 'empty' }, t('twins.none'))); return out; }
    out.push(h('p', { class: 'total' }, t('twins.saves', size(d.saves))), button(t('twins.clear'), () => send('twinsClear'), 'close', 'quiet'));
    if (d.count > d.groups.length) out.push(h('p', { class: 'about' }, t('twins.more', d.groups.length, d.count)));
    d.groups.forEach((g, gi) => {
      const name = `keep${gi}`; let keep = g.files.findIndex((f) => f.suggested); if (keep < 0) keep = 0;
      out.push(h('section', { class: 'group' }, h('h3', {}, t('twins.group', g.files.length, size(g.bytes))), h('p', { class: 'about' }, g.reason),
        h('ul', {}, ...g.files.map((f, i) => { const r = h('input', { type: 'radio', name, checked: i === keep, onchange: () => { keep = i; } }); return h('li', {}, h('label', { class: 'keep' }, r, h('span', {}, h('b', {}, f.name), h('small', { title: f.where }, f.where))), iconButton(t('card.show'), 'target', () => send('locate', { id: f.id }), 'mini')); })),
        button(t('twins.addOthers', size(g.saves)), () => send('twinsAdd', { keep: g.files[keep]!.id, group: g.key }), 'basket', 'quiet')));
    });
    return out;
  }
  private similarView(): Node[] {
    const d = this.similar, out: Node[] = [h('p', { class: 'about' }, t('similar.about'))];
    if (d.state === 'running') return [...out, h('span', { class: 'bar', role: 'progressbar', 'aria-valuenow': String(Math.round((d.done / Math.max(1, d.total)) * 100)) }, bar(d.done / Math.max(1, d.total))), h('p', { class: 'about' }, t('similar.progress', d.done, d.total)), button(t('scan.cancel'), () => send('similarCancel'), 'close', 'quiet')];
    out.push(button(t(d.state === 'done' ? 'twins.again' : 'similar.start'), () => send('similarStart'), 'camera', 'wide primary'));
    if (d.state === 'done' && d.groups.length === 0) out.push(h('p', { class: 'empty' }, t('similar.none')));
    for (const g of d.groups) {
      let keep = Math.max(0, g.files.findIndex((f) => f.suggested)); const name = `photo${g.key}`;
      out.push(h('section', { class: 'group' }, h('h3', {}, t('similar.group', g.files.length)), h('div', { class: 'photos' }, ...g.files.map((f, i) => {
        const r = h('input', { type: 'radio', name, checked: i === keep, 'aria-label': f.name, onchange: () => { keep = i; } });
        return h('label', { title: `${f.where}\\${f.name}` }, f.thumb ? h('img', { src: `data:image/jpeg;base64,${f.thumb}`, alt: '', loading: 'lazy' }) : h('i', { class: 'sign' }, SIGN[2]!), h('span', {}, r, size(f.bytes)), h('small', {}, f.name), iconButton(t('card.show'), 'target', () => send('locate', { id: f.id }), 'mini'));
      })), button(t('similar.addOthers'), () => send('similarAdd', { keep: g.files[keep]!.id, group: g.key }), 'basket', 'quiet')));
    }
    return out;
  }
  private programsView(): Node[] {
    const m = this.programs; if (!m) return [h('p', { class: 'empty' }, t('common.loading'))];
    if (m.demo) return [h('p', { class: 'empty' }, t('demo.only'))];
    const old = Date.now() - 180 * 864e5, by = (a: { bytes: number }, b: { bytes: number }) => b.bytes - a.bytes;
    const part = (title: string, about: string, rows: T.ProgramsMsg['rows'], open: boolean) => rows.length === 0 ? null : h('details', { class: 'step', open }, h('summary', {}, h('span', {}, title, h('small', {}, t('basket.total', rows.length, size(rows.reduce((a, r) => a + r.bytes, 0)))))), about ? h('p', { class: 'about' }, about) : null,
      h('ul', { class: 'rows plain' }, ...rows.map((r) => h('li', {}, h('i', { class: 'sign', 'aria-hidden': 'true' }, SIGN[7]!), h('span', {}, h('b', { title: r.name }, r.name), h('small', {}, r.last ? t('programs.last', date(r.last)) : r.publisher)), h('strong', {}, r.bytes ? size(r.bytes) : '–')))));
    return [h('p', { class: 'about' }, t('programs.about')), button(t('programs.open'), () => send('programsOpen'), 'gear', 'wide primary'),
      ...[part(t('programs.old'), '', m.rows.filter((r) => r.last && r.last < old).sort(by), true), part(t('programs.unknown'), t('programs.unknown.about'), m.rows.filter((r) => !r.last).sort(by), false), part(t('programs.recent'), '', m.rows.filter((r) => r.last >= old).sort(by), false)].filter((x) => x !== null)];
  }
  private basketView(): Node[] {
    const b = this.basket;
    if (b.rows.length === 0) return [h('p', { class: 'empty' }, t('basket.empty')), h('p', { class: 'about' }, t('basket.about'))];
    return [h('p', { class: 'total' }, t('basket.total', b.rows.length, size(b.bytes)), h('span', { class: `risk r${b.risk}` }, t(`risk.${b.risk}`))),
      h('ul', { class: 'rows' }, ...b.rows.map((r) => this.row(r, iconButton(t('basket.remove'), 'close', () => send('basketRemove', { id: r.id }), 'mini')))),
      h('div', { class: 'row end' }, button(t('basket.clear'), () => send('basketClear'), 'close', 'quiet'), button(t('basket.move'), () => send('basketMove'), 'folder', 'quiet'), button(t('basket.review'), () => send('basketReview'), 'basket', 'primary')), h('p', { class: 'about' }, t('basket.about'))];
  }
  private reportView(): Node[] {
    const r = this.report; if (!r) return [h('p', { class: 'empty' }, t('common.loading'))];
    return [h('p', { class: 'lead' }, t('report.month', size(r.built), size(r.demolished))), h('p', { class: 'about' }, r.fastest ? t('report.fastest', r.fastest, size(r.fastestBytes)) : t('report.noHistory')),
      h('h3', {}, t('badges.title')), h('ul', { class: 'badges' }, ...r.badges.map((b) => h('li', { class: b.earned ? 'earned' : '' }, icon('badge'), h('div', {}, h('b', {}, t(`badge.${b.key}`)), h('small', {}, t(`badge.${b.key}.about`))), h('small', {}, b.earned ? t('badges.earned') : '')))), h('p', { class: 'about' }, t('badges.about')),
      h('div', { class: 'row' }, button(t('report.pdf'), () => send('reportSave', { kind: 'pdf' }), 'card', 'quiet'), button(t('report.excel'), () => send('reportSave', { kind: 'xlsx' }), 'list', 'quiet')),
      button(t('photo.cityCard'), () => this.openCityCard(), 'card', 'wide'), button(t('weekly.title'), () => send('weekly'), 'chart', 'quiet'), button(t('history.title'), () => send('openHistory'), 'clock', 'quiet')];
  }

  // ---- Zaman makinesi ----
  private toggleTime() { this.time.hidden = !this.time.hidden; if (this.time.hidden) { this.stopPlay(); send('timeNow'); this.scene.setDelta(undefined); this.growth = undefined; } else { send('timeline'); this.renderTime(); } }
  setTimeline(m: T.TimeMsg) { this.timeline = m; this.renderTime(); }
  setGrowth(g: T.GrowthMsg) { this.growth = g; this.scene.setDelta(new Map(g.buildings)); this.renderTime(); }
  private stopPlay() { clearTimeout(this.playing); this.playing = 0; }
  private renderTime() {
    if (this.time.hidden) return;
    const m = this.timeline, pts = m?.points ?? [];
    const head = h('header', {}, h('h2', {}, t('time.title')), iconButton(t('common.close'), 'close', () => this.toggleTime(), 'mini'));
    if (pts.length < 2) { this.time.replaceChildren(head, h('p', { class: 'empty' }, t('time.empty', pts.length))); return; }
    const at = this.meta?.past ? pts.findIndex((p) => p.at === this.meta!.past) : pts.length - 1;
    const range = h('input', { type: 'range', min: '0', max: String(pts.length - 1), value: String(at < 0 ? pts.length - 1 : at), 'aria-label': t('time.slider'), onchange: () => go(+range.value), oninput: () => { label.textContent = dateTime(pts[+range.value]!.at); } });
    const label = h('b', {}, dateTime(pts[+range.value]!.at));
    const go = (i: number) => { this.growth = undefined; if (i >= pts.length - 1) send('timeNow'); else send('timeGo', { snapshot: pts[i]!.id }); };
    const play = () => { if (this.playing) { this.stopPlay(); this.renderTime(); return; } let i = 0; const step = () => { go(i); if (++i < pts.length) this.playing = window.setTimeout(step, 1100); else { this.playing = 0; this.renderTime(); } }; this.playing = 1; step(); };
    const g = this.growth;
    this.time.replaceChildren(head, spark(pts), h('div', { class: 'row' }, button(t(this.playing ? 'scan.pause' : 'time.play'), play, this.playing ? 'pause' : 'play', 'quiet'), range, label, button(t('time.growth'), () => send('growth', { days: 30 }), 'chart', 'quiet')),
      h('p', { class: 'about' }, m!.forecastDays === null ? t('time.noForecast') : m!.forecastDays > 730 ? t('time.far') : t('time.forecast', m!.forecastDays >= 60 ? t('time.months', Math.round(m!.forecastDays / 30)) : t('time.days', Math.round(m!.forecastDays)))),
      g ? h('div', { class: 'growth' }, h('p', {}, t('time.between', date(g.from), date(g.to))), g.rows.length ? h('ul', { class: 'rows' }, ...g.rows.map((r) => h('li', {}, h('button', { type: 'button', class: 'item', onclick: () => r.id >= 0 && send('locate', { id: r.id }) }, h('i', { class: `sign ${r.delta > 0 ? 'up' : 'down'}` }, r.delta > 0 ? '+' : '−'), h('span', {}, h('b', {}, r.name), h('small', {}, r.where)), h('strong', {}, size(Math.abs(r.delta))))))) : h('p', { class: 'empty' }, t('time.same'))) : h('span'));
  }

  // ---- Canlı ----
  live(m: T.LiveMsg) {
    for (const e of m.events) {
      if (e.building >= 0 && e.from) this.scene.effects.fly(this.scene, e.building, e.from);
      else if (e.building >= 0) this.scene.effects.play(this.scene, e.building, e.kind === 'create' ? 'build' : e.kind === 'delete' ? 'demolish' : 'grow');
      if (!m.quiet && m.events.length <= 3) this.toast(t(`live.${e.kind}`, e.name));
    }
    if (m.summary) this.toast(t('live.many', m.summary.name, m.summary.count));
  }

  // ---- Görünüm ----
  setSettings(s: T.SettingsMsg) {
    this.settings = s; document.body.classList.toggle('dark', s.dark); document.body.classList.toggle('calm', s.reduceMotion);
    this.scene.apply({ theme: s.cityTheme, quality: s.quality, colorMode: s.colorMode, colorBlind: s.colorBlind, reduceMotion: s.reduceMotion, dayNight: s.dayNight, weather: s.weather, traffic: s.traffic, scenery: s.scenery, holiday: holiday(new Date(), lang), battery: s.battery });
    this.plan.draw(); this.renderLegend(); this.renderCrumbs();
  }
  private zoom(f: number) { if (this.plan.canvas.hidden) this.scene.cam.zoom(f); else this.plan.zoom(1 / f); }
  private whole() { if (this.plan.canvas.hidden) this.scene.cam.home(); else this.plan.fit(); }
  private walk() { if (!this.scene.city || !this.plan.canvas.hidden) return; this.scene.walk(); this.scene.canvas.focus(); this.toast(t('walk.help')); }
  togglePlan() {
    const p = this.plan.canvas, on = p.hidden; p.hidden = !on; this.labels.el.hidden = !!on; this.scene.paused = !!on; this.map.canvas.hidden = !!on;
    if (on) { this.plan.fit(); p.focus(); } else this.scene.invalidate();
    this.toast(t(on ? 'view.planOn' : 'view.planOff'));
  }
  private togglePhoto() {
    const on = !!this.photo.hidden; if (on && (!this.scene.city || !this.plan.canvas.hidden)) return;
    this.photo.hidden = !on; document.body.classList.toggle('posing', on); this.scene.settings.hour = undefined;
    if (!on) { this.scene.canvas.style.filter = ''; this.stage.classList.remove('tilt'); this.scene.light(); return; }
    const hour = h('input', { type: 'range', min: '0', max: '24', step: '0.25', value: String(new Date().getHours()), oninput: () => { this.scene.settings.hour = +hour.value; this.scene.light(); } });
    const blur = h('input', { type: 'range', min: '0', max: '10', step: '0.5', value: '0', oninput: () => { this.stage.classList.toggle('tilt', +blur.value > 0); this.stage.style.setProperty('--blur', `${blur.value}px`); } });
    const names = h('input', { type: 'checkbox', checked: false, onchange: () => { this.labels.enabled = names.checked; this.scene.invalidate(); } });
    this.labels.enabled = false; this.scene.invalidate();
    this.photo.replaceChildren(h('label', { class: 'field' }, h('span', {}, t('photo.hour')), hour), h('label', { class: 'field' }, h('span', {}, t('photo.depth')), blur), h('label', { class: 'check' }, names, t('photo.names')),
      button(t('photo.cityCard'), () => this.openCityCard(+blur.value), 'card', 'primary'), button(t('video.start'), () => this.film(), 'play'), button(t('common.close'), () => { this.labels.enabled = true; this.togglePhoto(); }, 'close', 'quiet'));
  }
  private async openCityCard(blur = 0) {
    if (!this.scene.city || !this.meta) return;
    let names = false, blob: Blob | null = null; const img = h('img', { alt: t('photo.preview'), class: 'preview' });
    const draw = async () => { blob = await cityCard(this.scene, this.meta!, names, blur); if (blob) { URL.revokeObjectURL(img.src); img.src = URL.createObjectURL(blob); } };
    const check = h('input', { type: 'checkbox', onchange: () => { names = check.checked; void draw(); } });
    this.openModal(t('photo.cityCard'), img, h('label', { class: 'check' }, check, t('photo.showNames')), h('p', { class: 'about' }, t('photo.private')),
      h('div', { class: 'row end' }, button(t('common.close'), () => this.closeModal(), 'close', 'quiet'), button(t('photo.save'), async () => { if (blob) send('saveImage', { data: await base64(blob) }); }, 'camera', 'primary')));
    await draw();
  }
  private before?: HTMLElement;
  /** Pencere açıkken arkasındaki hiçbir şeye klavyeyle ulaşılmaz. */
  private lock(on: boolean) { for (const e of this.modal.parentElement!.children) if (e !== this.modal && e !== this.toasts) (e as HTMLElement).inert = on; }
  openModal(title: string, ...body: Node[]) { if (this.modal.hidden) this.before = document.activeElement as HTMLElement; this.modal.hidden = false; this.lock(true); this.modal.replaceChildren(h('div', { role: 'dialog', 'aria-modal': 'true', 'aria-label': title }, h('h2', {}, title), ...body)); (this.modal.querySelector('button,input') as HTMLElement | null)?.focus(); }
  closeModal() { this.modal.hidden = true; this.modal.replaceChildren(); this.lock(false); (this.before?.isConnected && this.before !== document.body ? this.before : this.scene.canvas).focus(); }

  tour() {
    let i = 0; const next = () => {
      if (++i > 4) { send('setting', { key: 'tourDone', value: true }); this.closeModal(); return; }
      this.openModal(t(`tour.${i}.title`), h('p', { class: 'lead' }, t(`tour.${i}.text`)), h('p', { class: 'about' }, t('tour.step', i, 4)),
        h('div', { class: 'row end' }, button(t('tour.skip'), () => { i = 4; next(); }, undefined, 'quiet'), button(t(i === 4 ? 'tour.finish' : 'tour.next'), next, undefined, 'primary')));
    }; next();
  }

  toast(text: string, bad = false, undo?: () => void) {
    const e = h('div', { class: bad ? 'toast bad' : 'toast' }, h('span', {}, text), undo ? button(t('common.undo'), () => { undo(); e.remove(); }, undefined, 'quiet') : null);
    this.toasts.append(e); while (this.toasts.children.length > 4) this.toasts.firstChild!.remove();
    setTimeout(() => e.remove(), undo ? 15000 : bad ? 9000 : 4500);
  }

  // ---- Klavye ----
  private wireKeys() {
    const typing = () => ['INPUT', 'SELECT', 'TEXTAREA'].includes(document.activeElement?.tagName ?? '') && (document.activeElement as HTMLInputElement).type !== 'checkbox';
    addEventListener('pointerdown', (e) => { if (!this.menu.hidden && !this.menu.contains(e.target as Node)) this.closeMenu(); }, true);
    addEventListener('keydown', (e) => {
      if (!this.menu.hidden) {
        const all = [...this.menu.querySelectorAll('button')], at = all.indexOf(document.activeElement as HTMLButtonElement);
        if (e.key === 'Escape' || e.key === 'Tab') { e.preventDefault(); this.closeMenu(); this.scene.canvas.focus(); }
        else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); all[(at + (e.key === 'ArrowDown' ? 1 : -1) + all.length) % all.length]!.focus(); }
        return;
      }
      if (e.ctrlKey && e.code === 'KeyF') { e.preventDefault(); this.search.focus(); this.search.select(); return; }
      if (e.ctrlKey && e.key === ',') { e.preventDefault(); send('openSettings'); return; }
      if (e.key === 'Escape') {
        if (!this.modal.hidden) this.closeModal(); else if (this.scene.cam.walking) this.scene.cam.leaveWalk(); else if (!this.photo.hidden) { this.labels.enabled = true; this.togglePhoto(); }
        else if (!this.card.hidden) { this.card.hidden = true; this.scene.select(-1); } else if (!this.side.hidden) { this.side.hidden = true; this.scene.setGroups(undefined); } else if (this.result?.active) this.clearSearch();
        return;
      }
      if (typing() || e.ctrlKey || e.altKey || !this.modal.hidden || !this.start.hidden) return;
      const stage = document.activeElement === this.scene.canvas || document.activeElement === this.plan.canvas || document.activeElement === document.body;
      // F6 karta geçer. Delete karttaki sepet düğmesine basar: hiçbir şey silinmez, dosya yalnız sepete girer ya da çıkar.
      if (e.key === 'F6' && !this.card.hidden) { e.preventDefault(); if (this.card.contains(document.activeElement)) this.scene.canvas.focus(); else this.card.querySelector<HTMLElement>('button')?.focus(); return; }
      if (e.key === 'Delete' && !e.repeat && !this.card.hidden) { e.preventDefault(); this.card.querySelector<HTMLElement>('[data-basket]')?.click(); return; }
      if ((e.key === 'ContextMenu' || (e.shiftKey && e.key === 'F10')) && this.scene.selected >= 0) { e.preventDefault(); this.menuAt = { x: innerWidth / 2, y: innerHeight / 3 }; this.pick(this.scene.selected); return; }
      if (e.key === 'Backspace') { e.preventDefault(); if (this.meta?.canGoUp) send('up'); return; }
      if (/^Digit[1-9]$/.test(e.code)) { const b = this.settings?.bookmarks[+e.code[5]! - 1]; if (b) send('goBookmark', { index: b.index }); return; }
      if (!stage) return;
      if (e.key === 'Tab' && this.scene.city) return;
      if (e.key === 'Enter' && this.scene.selected >= 0) { const b = this.scene.city!.buildings[this.scene.selected]!; this.enter(b.index, b.x + b.w / 2, b.z + b.d / 2); return; }
      // N ve P ile binadan binaya geçilir: fare olmadan da her bina seçilebilir.
      if ((e.key === 'n' || e.key === 'p') && this.scene.city) { this.stepBuilding(e.key === 'n' ? 1 : -1); return; }
      if (e.key === '+' || e.key === '=') this.zoom(0.8); if (e.key === '-') this.zoom(1.25); if (e.key === '0') this.whole(); if (e.code === 'KeyV') this.walk(); if (e.code === 'KeyM') this.togglePlan(); if (e.code === 'KeyC') { this.drive(); return; } if (e.code === 'KeyT') { this.fly(); return; }
      if (!this.plan.canvas.hidden) { const m = { ArrowLeft: [60, 0], ArrowRight: [-60, 0], ArrowUp: [0, 60], ArrowDown: [0, -60] }[e.key]; if (m) { e.preventDefault(); this.plan.pan(m[0]!, m[1]!); } return; }
      if (/^(Arrow|Key[WASDQE]|ShiftLeft)/.test(e.code)) { e.preventDefault(); this.scene.cam.key(e.code, true); this.scene.invalidate(); }
    });
    addEventListener('keyup', (e) => this.scene.cam.key(e.code, false));
  }
  private order?: { city: City; ids: number[] };
  private stepBuilding(d: number) {
    const c = this.scene.city!;
    if (this.order?.city !== c) this.order = { city: c, ids: c.buildings.map((b) => b.index).sort((a, b) => c.buildings[b]!.mb - c.buildings[a]!.mb) };
    const at = this.order.ids.indexOf(this.scene.selected), i = this.order.ids[(at + d + this.order.ids.length) % this.order.ids.length]!;
    this.pick(i); if (this.plan.canvas.hidden) this.scene.flyToBuilding(c.buildings[i]!); else this.plan.center(i);
  }
  private wireDrop() {
    addEventListener('dragover', (e) => { e.preventDefault(); document.body.classList.add('dropping'); });
    addEventListener('dragleave', (e) => { if (!e.relatedTarget) document.body.classList.remove('dropping'); });
    addEventListener('drop', (e) => { e.preventDefault(); document.body.classList.remove('dropping'); if (e.dataTransfer?.files.length) sendDropped(e.dataTransfer.files); });
  }
}

export const SIGN = ['?', '▶', '◩', '♪', '≡', '⟨⟩', '▤', '⚙', '★', '◉'];
const bar = (p: number) => { const i = h('i'); i.style.width = `${Math.min(100, Math.max(0, p * 100))}%`; return i; };
const swatch = (color: string, sign = '') => { const i = h('i', { class: 'swatch', 'aria-hidden': 'true' }, sign); i.style.background = color; return i; };
const ago = (ms: number) => { const m = Math.max(0, Date.now() - ms) / 60000; return m < 1 ? t('ago.now') : m < 60 ? t('ago.minutes', Math.round(m)) : m < 1440 ? t('ago.hours', Math.round(m / 60)) : t('ago.days', Math.round(m / 1440)); };
function marks(b: Building): string[] {
  const f = b.flags, m: string[] = [];
  if (f & Flag.Cloud) m.push('☁ ' + t('mark.cloud')); if (f & Flag.HardLink) m.push('⛓ ' + t('mark.hardlink')); if (f & Flag.Link) m.push('↪ ' + t('mark.link')); if (f & Flag.Fog) m.push('≋ ' + t('mark.fog'));
  if (f & Flag.Excluded) m.push(t('mark.excluded')); if (f & Flag.Protected) m.push('✕ ' + t('zone.forbidden')); if (f & Flag.Waste) m.push('↻ ' + t('mark.waste')); if (f & Flag.Temporary) m.push('~ ' + t('mark.temporary'));
  if (f & Flag.Abandoned) m.push(t('mark.abandoned')); if (f & Flag.Downloading) m.push(t('mark.downloading'));
  return m;
}
function spark(pts: T.TimeMsg['points']): SVGSVGElement {
  const ns = 'http://www.w3.org/2000/svg', s = document.createElementNS(ns, 'svg'), w = 600, hh = 70, t0 = pts[0]!.at, t1 = pts.at(-1)!.at, top = Math.max(...pts.map((p) => p.total || p.used)) || 1;
  s.setAttribute('viewBox', `0 0 ${w} ${hh}`); s.setAttribute('class', 'spark'); s.setAttribute('preserveAspectRatio', 'none'); s.setAttribute('role', 'img'); s.setAttribute('aria-label', t('time.chart', size(pts[0]!.used), size(pts.at(-1)!.used)));
  const xy = pts.map((p) => `${(((p.at - t0) / Math.max(1, t1 - t0)) * w).toFixed(1)},${(hh - 4 - (p.used / top) * (hh - 10)).toFixed(1)}`);
  const area = document.createElementNS(ns, 'polygon'); area.setAttribute('points', `0,${hh} ${xy.join(' ')} ${w},${hh}`);
  const line = document.createElementNS(ns, 'polyline'); line.setAttribute('points', xy.join(' ')); s.append(area, line); return s;
}
/** Sekiz bloklu şehir silueti: bir baytın sekiz biti. */
export function logo(): SVGSVGElement {
  const ns = 'http://www.w3.org/2000/svg', s = document.createElementNS(ns, 'svg'); s.setAttribute('viewBox', '0 0 64 64'); s.setAttribute('class', 'logo'); s.setAttribute('aria-hidden', 'true');
  for (const [x, y, hh, on] of [[6, 38, 18, 0], [13, 26, 30, 1], [20, 32, 24, 0], [27, 10, 46, 1], [34, 20, 36, 1], [41, 34, 22, 0], [48, 24, 32, 0], [55, 42, 14, 1]] as const) {
    const r = document.createElementNS(ns, 'rect'); r.setAttribute('x', String(x - 2.5)); r.setAttribute('y', String(y)); r.setAttribute('width', '5.6'); r.setAttribute('height', String(hh)); r.setAttribute('rx', '0.8'); r.setAttribute('class', on ? 'on' : 'off'); s.append(r);
  }
  return s;
}
async function base64(b: Blob): Promise<string> { const u = new Uint8Array(await b.arrayBuffer()); let s = ''; for (let i = 0; i < u.length; i += 32768) s += String.fromCharCode(...u.subarray(i, i + 32768)); return btoa(s); }
/** Video parça parça gider: tek büyük ileti köprüyü kilitlerdi. */
async function sendVideo(v: Blob) {
  const step = 3 * 1024 * 1024; if (v.size === 0) return;
  for (let i = 0; i < v.size; i += step) send('video', { first: i === 0, last: i + step >= v.size, data: await base64(v.slice(i, i + step)) });
}
