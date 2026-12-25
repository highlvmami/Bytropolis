// Biçim Bytropolis.Layout/CityPacket.cs ile aynı olmalıdır.
export const Flag = {
  Apartment: 1, FolderBlock: 2, Cloud: 4, HardLink: 8, Link: 16, Fog: 32, Abandoned: 64, Protected: 128,
  Waste: 256, Temporary: 512, Caution: 1024, Downloading: 2048, Excluded: 4096,
} as const;

const MAGIC = 0x31545942;
const HEADER = 32, DISTRICT = 40, BUILDING = 48;

export interface Box { x: number; z: number; w: number; d: number }
export interface District extends Box { index: number; id: number; parent: number; flags: number; depth: number; mb: number; count: number; name: string }
export interface Building extends Box {
  index: number; id: number; h: number; flags: number; style: number; mb: number; ageDays: number; count: number; readonly name: string; district: number;
  /** Addan türeyen 0–1 arası sayı: aynı dosya her taramada aynı görünür (S2). */
  seed: number;
}
export interface City { rootId: number; side: number; districts: District[]; buildings: Building[] }

export function readCity(buffer: ArrayBuffer): City {
  const v = new DataView(buffer);
  if (buffer.byteLength < HEADER || v.getUint32(0, true) !== MAGIC) throw new Error('Paket tanınmadı');
  const nd = v.getInt32(4, true), nb = v.getInt32(8, true), nt = v.getInt32(12, true);
  const text = HEADER + nd * DISTRICT + nb * BUILDING;
  if (buffer.byteLength < text + nt) throw new Error('Paket eksik');
  // Paylaşımlı bellek hemen geri verilir, metinler bir kez kopyalanır. Adlar ancak istenince çözülür.
  const texts = new Uint8Array(buffer, text, nt).slice(), decoder = new TextDecoder();
  const name = (at: number) => { const n = texts[at]! | (texts[at + 1]! << 8); return decoder.decode(texts.subarray(at + 2, at + 2 + n)); };
  const seed = (at: number) => { let k = 2166136261; for (let i = at + 2, end = i + (texts[at]! | (texts[at + 1]! << 8)); i < end; i++) k = Math.imul(k ^ texts[i]!, 16777619); k = Math.imul(k ^ (k >>> 15), 2246822507); return ((k ^ (k >>> 13)) >>> 0) / 4294967296; };
  class Lazy implements Building {
    private text?: string;
    constructor(public index: number, public id: number, public x: number, public z: number, public w: number, public d: number, public h: number, public flags: number, public style: number,
      public mb: number, public ageDays: number, public count: number, private at: number, public district: number, public seed: number) {}
    get name() { return (this.text ??= name(this.at)); }
  }
  const districts: District[] = new Array(nd);
  for (let i = 0, o = HEADER; i < nd; i++, o += DISTRICT) {
    districts[i] = {
      index: i, id: v.getInt32(o, true), parent: v.getInt32(o + 4, true),
      x: v.getFloat32(o + 8, true), z: v.getFloat32(o + 12, true), w: v.getFloat32(o + 16, true), d: v.getFloat32(o + 20, true),
      flags: v.getUint16(o + 24, true), depth: v.getUint8(o + 26), mb: v.getFloat32(o + 28, true), count: v.getInt32(o + 32, true),
      name: name(v.getInt32(o + 36, true)),
    };
  }
  const buildings: Building[] = new Array(nb);
  for (let i = 0, o = HEADER + nd * DISTRICT; i < nb; i++, o += BUILDING) {
    const at = v.getInt32(o + 40, true);
    buildings[i] = new Lazy(i, v.getInt32(o, true), v.getFloat32(o + 4, true), v.getFloat32(o + 8, true), v.getFloat32(o + 12, true), v.getFloat32(o + 16, true), v.getFloat32(o + 20, true),
      v.getUint16(o + 24, true), v.getUint8(o + 26), v.getFloat32(o + 28, true), v.getInt32(o + 32, true), v.getInt32(o + 36, true), at, v.getInt32(o + 44, true), seed(at));
  }
  return { rootId: v.getInt32(16, true), side: v.getFloat32(20, true), districts, buildings };
}

/**
 * Yalnız küçük dosyaların olduğu bir şehir dümdüz görünmesin diye bütün yükseklikler aynı oranda büyütülür.
 * Oran bütün binalarda aynıdır, büyüklük sırası bozulmaz. Uygulanan oranı döndürür.
 */
export function raise(city: City): number {
  let top = 0; for (const b of city.buildings) if (b.h > top) top = b.h;
  const k = top > 0 ? Math.min(8, Math.max(1, (city.side * 0.16) / top)) : 1;
  if (k > 1) for (const b of city.buildings) b.h *= k;
  return k;
}
