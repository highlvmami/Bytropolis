import type { CleanStep } from '../types';

/** İstenen yeri açacak öğeleri en risksiz adımdan başlayarak seçer (T2). Sonra gereksiz kalanları en risklisinden geri bırakır. */
export function pickFor(steps: Pick<CleanStep, 'rows'>[], target: number): { ids: number[]; bytes: number } {
  const picked: { id: number; bytes: number }[] = []; let bytes = 0;
  for (const s of steps) for (const r of s.rows) { if (bytes >= target) break; if (r.bytes > 0) { picked.push(r); bytes += r.bytes; } }
  for (let i = picked.length - 1; i >= 0; i--) if (bytes - picked[i]!.bytes >= target) { bytes -= picked[i]!.bytes; picked.splice(i, 1); }
  return { ids: picked.map((p) => p.id), bytes };
}
