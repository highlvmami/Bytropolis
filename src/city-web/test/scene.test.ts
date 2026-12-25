import { describe, expect, it } from 'vitest';
import { raise, readCity } from '../src/packet';
import { declutter, overlaps } from '../src/ui/overlay';
import { ageBucket, sizeBucket, THEMES } from '../src/scene/themes';
import { Ambience } from '../src/scene/ambience';
import { pickFor } from '../src/ui/pick';
import { LAND, landHeight } from '../src/scene/surroundings';

function packet(names: string[]): ArrayBuffer {
  const texts = names.map((n) => new TextEncoder().encode(n));
  const size = 32 + 40 + 48 + texts.reduce((s, t) => s + 2 + t.length, 0);
  const b = new ArrayBuffer(size), v = new DataView(b);
  v.setUint32(0, 0x31545942, true); v.setInt32(4, 1, true); v.setInt32(8, 1, true); v.setInt32(12, size - 120, true); v.setInt32(16, 7, true); v.setFloat32(20, 50, true);
  let o = 120; const at = texts.map((t) => { const p = o - 120; v.setUint16(o, t.length, true); new Uint8Array(b, o + 2, t.length).set(t); o += 2 + t.length; return p; });
  v.setInt32(32, 7, true); v.setInt32(36, -1, true); [-25, -25, 50, 50].forEach((n, i) => v.setFloat32(40 + i * 4, n, true));
  v.setInt32(32 + 36, at[0]!, true);
  v.setInt32(72, 9, true); [1, 2, 3, 4, 5].forEach((n, i) => v.setFloat32(76 + i * 4, n, true));
  v.setInt32(72 + 40, at[1]!, true); v.setInt32(72 + 44, 0, true);
  return b;
}

describe('yer aç', () => {
  const step = (...b: [number, number][]) => ({ rows: b.map(([id, bytes]) => ({ id, bytes })) }) as never;
  it('en risksiz adımdan başlar ve hedefi geçince durur', () => {
    expect(pickFor([step([1, 5], [2, 3]), step([3, 100])], 7)).toEqual({ ids: [1, 2], bytes: 8 });
  });
  it('büyük dosya yetiyorsa küçükleri geri bırakır', () => {
    expect(pickFor([step([1, 5], [2, 3]), step([3, 100])], 50)).toEqual({ ids: [3], bytes: 100 });
  });
  it('yetmezse bulduğunun hepsini verir, boş klasörü yer sanmaz', () => {
    expect(pickFor([step([1, 5]), step([4, 0])], 50)).toEqual({ ids: [1], bytes: 5 });
  });
});

describe('çevre', () => {
  it('şehrin altı ve çevre yolu düz, uzağı denizdir', () => {
    for (let a = 0; a < 6.28; a += 0.1) {
      for (const r of [0.1, 0.55, 0.76, 0.95, 1]) expect(landHeight(Math.cos(a) * r, Math.sin(a) * r)).toBeCloseTo(-0.02, 5);
      expect(landHeight(Math.cos(a) * 2.7, Math.sin(a) * 2.7)).toBeLessThan(-0.05);
      expect(landHeight(Math.cos(a) * 1.5, Math.sin(a) * 1.5)).toBeLessThan(0.45);
    }
  });
  it('her temanın kendi arazisi var', () => expect(Object.keys(LAND).sort()).toEqual(Object.keys(THEMES).sort()));
});

describe('paket', () => {
  it('Türkçe ve emoji adları bozmadan okur', () => {
    const c = readCity(packet(['Şehir', '<img src=x>📁ığ.txt']));
    expect(c.rootId).toBe(7);
    expect(c.districts[0]).toMatchObject({ id: 7, parent: -1, w: 50, name: 'Şehir' });
    expect(c.buildings[0]).toMatchObject({ id: 9, x: 1, z: 2, w: 3, d: 4, h: 5, name: '<img src=x>📁ığ.txt', district: 0 });
  });
  it('görünüm tohumu addan gelir, taramadan taramaya değişmez', () => {
    const seed = (n: string) => readCity(packet(['a', n])).buildings[0]!.seed;
    expect(seed('film.mp4')).toBe(seed('film.mp4')); expect(seed('film.mp4')).not.toBe(seed('film2.mp4'));
    for (const n of ['x', 'ş', 'uzun ad.txt']) { expect(seed(n)).toBeGreaterThanOrEqual(0); expect(seed(n)).toBeLessThan(1); }
  });
  it('tanımadığı ya da yarım paketi reddeder', () => {
    expect(() => readCity(new ArrayBuffer(64))).toThrow();
    expect(() => readCity(packet(['a', 'b']).slice(0, 90))).toThrow();
  });
});

describe('yükseklik', () => {
  it('küçük dosyaların şehri yükselir, sıra bozulmaz, büyük şehre dokunulmaz', () => {
    const make = (hs: number[], side: number) => ({ rootId: 0, side, districts: [], buildings: hs.map((h, index) => ({ index, h })) }) as never;
    const low = make([1, 0.8, 0.6], 60) as { buildings: { h: number }[] }; const k = raise(low as never);
    expect(k).toBeCloseTo(8); expect(low.buildings.map((b) => +(b.h / k).toFixed(3))).toEqual([1, 0.8, 0.6]);
    expect(raise(make([14, 3], 60))).toBe(1); expect(raise(make([], 60))).toBe(1);
  });
});

describe('etiketler', () => {
  it('üst üste binmez, önemli olan kalır', () => {
    const items = Array.from({ length: 60 }, (_, i) => ({ x: (i * 37) % 300, y: (i * 53) % 200, w: 60, h: 20, i }));
    const kept = declutter(items, 40);
    expect(kept[0]!.i).toBe(0);
    for (const a of kept) for (const b of kept) if (a !== b) expect(overlaps(a, b)).toBe(false);
  });
});

describe('renk ve hava', () => {
  it('sınırlar doğru kovaya düşer', () => {
    expect([0, 29, 30, 180, 365, 1095].map(ageBucket)).toEqual([0, 0, 1, 2, 3, 4]);
    expect([0, 1, 50, 500, 5000].map(sizeBucket)).toEqual([0, 1, 2, 3, 4]);
  });
  it('aynı gün hep aynı hava olur, yazın kar yağmaz', () => {
    const d = new Date(2026, 6, 10);
    expect(Ambience.weather(d)).toBe(Ambience.weather(new Date(2026, 6, 10, 23)));
    for (let i = 1; i < 31; i++) expect(Ambience.weather(new Date(2026, 6, i))).not.toBe('snow');
  });
  it('beş tema on bina türünün hepsini boyar', () => {
    expect(Object.keys(THEMES)).toEqual(['miniature', 'modern', 'neon', 'pastel', 'winter']);
    for (const t of Object.values(THEMES)) expect(new Set(t.styles).size).toBe(10);
  });
});
