import type { CityScene } from '../scene/city';
import type { CityMsg } from '../types';
import { num, size, t } from './dom';

/** Paylaşılabilir şehir kartı. Dosya ve klasör adları ancak kullanıcı isterse yazılır (E2). */
export async function cityCard(scene: CityScene, meta: CityMsg, names: boolean, blur: number): Promise<Blob | null> {
  const w = 1600, h = 900, shot = await scene.capture(w, h); if (!shot || !scene.city) return null;
  const img = await createImageBitmap(shot), c = document.createElement('canvas'); c.width = w; c.height = h;
  const g = c.getContext('2d')!;
  if (blur > 0) {
    g.filter = `blur(${blur * 1.6}px)`; g.drawImage(img, 0, 0); g.filter = 'none';
    const sharp = document.createElement('canvas'); sharp.width = w; sharp.height = h; const s = sharp.getContext('2d')!;
    s.drawImage(img, 0, 0); s.globalCompositeOperation = 'destination-in';
    const m = s.createLinearGradient(0, 0, 0, h); m.addColorStop(0.18, 'transparent'); m.addColorStop(0.42, '#000'); m.addColorStop(0.62, '#000'); m.addColorStop(0.88, 'transparent');
    s.fillStyle = m; s.fillRect(0, 0, w, h); g.drawImage(sharp, 0, 0);
  } else g.drawImage(img, 0, 0);
  g.fillStyle = 'rgba(16,30,36,.86)'; g.fillRect(0, h - 170, w, 170);
  const tallest = scene.city.buildings.reduce((a, b) => (b.count === 1 && b.mb > a.mb ? b : a), scene.city.buildings[0]!);
  const font = '"Segoe UI Variable Display","Segoe UI",sans-serif';
  g.textBaseline = 'alphabetic'; g.fillStyle = '#f2b134'; g.font = `700 46px ${font}`; g.fillText('Bytropolis', 56, h - 92);
  g.fillStyle = '#dfe8ea'; g.font = `22px ${font}`; g.fillText(names ? (meta.path.at(-1)?.name ?? '') : t('photo.anonymous'), 56, h - 52, 380);
  const cell = (x: number, label: string, value: string, sub = '') => {
    g.fillStyle = '#9fb3b8'; g.font = `20px ${font}`; g.fillText(label, x, h - 116); g.fillStyle = '#fff'; g.font = `600 38px ${font}`; g.fillText(value, x, h - 70, 320);
    if (sub) { g.fillStyle = '#9fb3b8'; g.font = `18px ${font}`; g.fillText(sub, x, h - 38, 340); }
  };
  cell(500, t('photo.population'), num(meta.files)); cell(840, t('photo.area'), size(meta.bytes));
  cell(1180, t('photo.tallest'), tallest ? size(tallest.mb * 1048576) : '–', names ? tallest?.name : t(`type.${tallest?.style ?? 0}`));
  return new Promise((r) => c.toBlob(r, 'image/png'));
}
