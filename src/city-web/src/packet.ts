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
  index: number; id: number; h: number; flags: number; style: number; mb: number; ageDays: number; count: number; name: string; district: number;
}
export interface City { rootId: number; side: number; districts: District[]; buildings: Building[] }

export function readCity(buffer: ArrayBuffer): City {
  const v = new DataView(buffer);
  if (buffer.byteLength < HEADER || v.getUint32(0, true) !== MAGIC) throw new Error('Paket tanınmadı');
  const nd = v.getInt32(4, true), nb = v.getInt32(8, true), nt = v.getInt32(12, true);
  const text = HEADER + nd * DISTRICT + nb * BUILDING;
  if (buffer.byteLength < text + nt) throw new Error('Paket eksik');
  const decoder = new TextDecoder();
  const name = (at: number) => {
    const n = v.getUint16(text + at, true);
    // Paylaşımlı bellekten doğrudan çözülemeyebilir, bu yüzden kopyalanır.
    return decoder.decode(new Uint8Array(buffer, text + at + 2, n).slice());
  };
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
    buildings[i] = {
      index: i, id: v.getInt32(o, true),
      x: v.getFloat32(o + 4, true), z: v.getFloat32(o + 8, true), w: v.getFloat32(o + 12, true), d: v.getFloat32(o + 16, true), h: v.getFloat32(o + 20, true),
      flags: v.getUint16(o + 24, true), style: v.getUint8(o + 26), mb: v.getFloat32(o + 28, true), ageDays: v.getInt32(o + 32, true),
      count: v.getInt32(o + 36, true), name: name(v.getInt32(o + 40, true)), district: v.getInt32(o + 44, true),
    };
  }
  return { rootId: v.getInt32(16, true), side: v.getFloat32(20, true), districts, buildings };
}
