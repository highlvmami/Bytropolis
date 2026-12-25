// C# tarafındaki Bridge/Contract.cs ile aynı alanlar.
export interface Hello { texts: Record<string, string>; lang: string; version: string; demo: boolean; dark: boolean }
export interface SettingsMsg {
  cityTheme: string; quality: 'low' | 'medium' | 'high' | 'auto'; colorMode: 'type' | 'age' | 'size' | 'removable'; colorBlind: boolean; showLogical: boolean;
  reduceMotion: boolean; dayNight: boolean; weather: boolean; traffic: boolean; scenery: boolean; sound: boolean; battery: boolean; dark: boolean; live: boolean;
  abandonedDays: number; tourDone: boolean; bookmarks: { index: number; name: string }[];
}
export interface Drive { key: string; name: string; fs: string; kind: string; total: number; free: number; cached: number | null }
export interface ScanMsg { state: 'running' | 'paused' | 'completed' | 'canceled' | 'failed'; files: number; folders: number; bytes: number; denied: number; current: string; elapsed: number; estimate: number | null }
export interface CityMsg {
  path: { id: number; name: string }[]; bytes: number; logical: number; files: number; denied: number; unaccounted: number | null; scannedAt: number | null;
  stale: boolean; scanning: boolean; live: boolean; keep: boolean; used: number; total: number; past: number | null; canGoUp: boolean;
}
export interface CardMsg {
  id: number; name: string; path: string; folder: boolean; apartment: boolean; allocated: number; logical: number; created: number; modified: number; accessed: number; lastUsed: number;
  category: number; files: number; app: string | null; notes: string[]; basket: boolean; canAdd: boolean; reason: string | null; bookmark: boolean;
}
export interface PreviewMsg { id: number; text: string | null; image: string | null }
export interface Row { id: number; name: string; where: string; bytes: number; category: number; files: number; lastUsed: number; note?: string }
export interface ListsMsg { files: Row[]; folders: Row[]; types: { category: number; bytes: number; files: number }[]; waste: Row[]; abandoned: Row[]; denied: Row[] }
export interface SearchMsg { buildings: number[]; rows: Row[]; total: number; bytes: number; active: boolean }
export interface BasketMsg { rows: (Row & { risk: number })[]; bytes: number; risk: number }
export interface DupGroup { key: number; bytes: number; saves: number; files: (Row & { suggested: boolean })[]; reason: string }
export interface DupMsg { state: 'idle' | 'running' | 'paused' | 'done' | 'canceled'; done: number; total: number; groups: DupGroup[]; count: number; saves: number; buildings: number[][] }
export interface LiveMsg { events: { kind: 'create' | 'grow' | 'delete' | 'rename' | 'move'; building: number; name: string; from?: { x: number; z: number; w: number; d: number; h: number } }[]; summary: { name: string; count: number } | null; replan: boolean; quiet?: boolean }
export interface TimeMsg { points: { id: number; at: number; used: number; total: number }[]; forecastDays: number | null }
export interface GrowthMsg { from: number; to: number; rows: (Row & { delta: number })[]; buildings: [number, number][]; built: number; demolished: number }
export interface CleanStep { key: 'temporary' | 'rebuildable' | 'twins' | 'installers' | 'empty' | 'abandoned'; count: number; bytes: number; rows: Row[] }
export interface CleanMsg { twinsDone: boolean; steps: CleanStep[] }
export interface SimilarMsg { state: 'idle' | 'running' | 'done'; done: number; total: number; groups: { key: number; files: (Row & { suggested: boolean; thumb: string })[] }[] }
export interface ProgramsMsg { rows: { name: string; publisher: string; bytes: number; last: number }[]; demo: boolean }
interface PrintRow { name: string; where: string; bytes: number; note: string | null; at: number }
export interface PrintMsg { root: string; used: number; free: number; total: number; files: number; types: { name: string; files: number; bytes: number }[]; folders: PrintRow[]; largest: PrintRow[]; waste: PrintRow[]; abandoned: PrintRow[] }
export interface WeeklyMsg { from: number; to: number; built: number; demolished: number; grown: Row[]; gone: Row[] }
export interface ReportMsg { built: number; demolished: number; fastest: string | null; fastestBytes: number; badges: { key: string; earned: boolean }[]; cleaned: number }
