import { connect, on, send } from './bridge';
import { readCity } from './packet';
import { CityScene } from './scene/city';
import type * as T from './types';
import { App } from './ui/app';
import { printReport } from './ui/print';
import { setTexts, t } from './ui/dom';
import { chime } from './ui/sound';

const canvas = document.createElement('canvas');
canvas.className = 'city';
const holder = document.createElement('div');
holder.append(canvas);

function fail(message: string) {
  const p = document.createElement('p'); p.className = 'fatal'; p.textContent = message;
  document.body.replaceChildren(p); send('sceneError', { message });
}

try {
  const scene = new CityScene(canvas);
  const app = new App(document.getElementById('app')!, scene);
  scene.resize();
  let painted = false;
  const timing: number[][] = [];

  on('hello', (m: T.Hello) => { setTexts(m.texts, m.lang); app.demo = m.demo; app.version = m.version; document.body.classList.toggle('dark', m.dark); app.render(); });
  on('settings', (m: T.SettingsMsg) => { const first = !app.settings; app.setSettings(m); if (first && !m.tourDone) app.tour(); });
  on('drives', (m: { items: T.Drive[] }) => app.setDrives(m.items));
  on('start', () => app.goStart());
  on('scan', (m: T.ScanMsg) => app.scan(m));
  on('city', (m: T.CityMsg, b) => { const t0 = performance.now(), c = readCity(b!), t1 = performance.now(); app.setCity(c, m); timing.push([Math.round(t0), Math.round(t1 - t0), Math.round(performance.now() - t1)]); if (timing.length > 40) timing.shift(); if (!painted) { painted = true; requestAnimationFrame(() => requestAnimationFrame(() => send('painted'))); } });
  on('detail', (m: { home: number }, b) => app.detail(readCity(b!), m.home));
  on('card', (m: T.CardMsg) => app.showCard(m));
  on('lists', (m: T.ListsMsg) => app.setLists(m));
  on('search', (m: T.SearchMsg) => app.setSearch(m));
  on('located', (m: { building: number; id: number }) => app.located(m.building, m.id));
  on('basket', (m: T.BasketMsg) => app.setBasket(m));
  on('twins', (m: T.DupMsg) => app.setTwins(m));
  on('live', (m: T.LiveMsg) => { app.live(m); if (app.settings?.sound) chime(m.events[0]?.kind ?? 'grow'); });
  on('similar', (m: T.SimilarMsg) => app.setSimilar(m));
  on('programs', (m: T.ProgramsMsg) => app.setPrograms(m));
  on('print', (m: T.PrintMsg) => { printReport(m); send('printReady'); });
  on('printed', () => document.querySelector('.print')?.remove());
  on('arrived', (m: { ship: boolean }) => app.arrived(m.ship));
  on('timeline', (m: T.TimeMsg) => app.setTimeline(m));
  on('growth', (m: T.GrowthMsg) => app.setGrowth(m));
  on('preview', (m: T.PreviewMsg) => app.setPreview(m));
  on('cleanup', (m: T.CleanMsg) => app.setClean(m));
  on('weekly', (m: T.WeeklyMsg) => app.weekly(m));
  on('report', (m: T.ReportMsg) => app.setReport(m));
  on('toast', (m: { text: string; bad?: boolean; undo?: number }) => app.toast(m.text, m.bad, m.undo ? () => send('undo', { batch: m.undo }) : undefined));
  on('visible', (m: { on: boolean }) => { scene.paused = !m.on || !app.plan.canvas.hidden; scene.invalidate(); });
  on('tour', () => app.tour());
  setInterval(() => { if (scene.city && !scene.paused && app.settings?.dayNight) scene.light(); }, 300_000);
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); send('sceneError', { message: 'webglcontextlost' }); });
  canvas.addEventListener('webglcontextrestored', () => location.reload());
  // Yalnız sayı döner: performans ölçümü ve elle deneme için.
  Object.assign(window, { bytropolis: { stats: () => ({ fps: scene.fps, quality: scene.quality, buildings: scene.city?.buildings.length ?? 0, calls: scene.renderer.info.render.calls, triangles: scene.renderer.info.render.triangles }), timing, scene, app } });
  connect();
  send('ready');
  scene.warmUp();
} catch (e) {
  fail(e instanceof Error ? e.message : String(e)); void t;
}
