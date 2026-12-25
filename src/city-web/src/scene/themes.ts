export interface CityTheme {
  sky: [string, string]; night: [string, string]; ground: string; board: string; road: string; plate: string[];
  sun: string; ambient: string; styles: string[]; roughness: number; saturation: number; emissive: number; snow: number;
}

// Sıra FileCategory ile aynıdır: bilinmeyen, video, görsel, müzik, belge, kod, arşiv, program, oyun, disk görüntüsü.
const MINIATURE = ['#a9aaa4', '#c8553d', '#e8a33d', '#8a5a83', '#e9dfc7', '#5b8aa6', '#9c7a54', '#6f8f72', '#e27d8d', '#59656f'];
const MODERN = ['#9aa3ab', '#d0483e', '#f0b429', '#7d5ba6', '#f2efe6', '#3d7ea6', '#a07c52', '#4f9d7a', '#ec6f91', '#48535e'];
const NEON = ['#4a4f6a', '#ff3d6e', '#ffb300', '#b04dff', '#e6e9ff', '#19c3ff', '#ff7a3d', '#2be59b', '#ff5fd2', '#6d7cff'];
const PASTEL = ['#cfcfca', '#f2b0a4', '#f8dca0', '#cdb8dd', '#fbf6ea', '#b4d3e6', '#dcc8ad', '#bfdcc0', '#f7c4d2', '#b3bfca'];
const DESERT = ['#b9a88c', '#c4573a', '#e0a33e', '#8c5a6e', '#f1e3c4', '#4f8a96', '#a3703f', '#7f9160', '#dd8a72', '#6d5c52'];
const SPACE = ['#8d95a8', '#e2574c', '#f2b84b', '#9a6be0', '#eef1fa', '#49b4e0', '#c98b4f', '#4fcf9f', '#f07fc0', '#5d6b8f'];
const MEDIEVAL = ['#9c9485', '#a8452f', '#c9933a', '#6f4c63', '#e2d5b4', '#4f7183', '#85603c', '#657a4f', '#b9655f', '#5b5650'];
/** Okabe ve Ito'nun renk körlüğüne uygun paleti. */
export const COLOR_BLIND = ['#999999', '#d55e00', '#e69f00', '#cc79a7', '#f4f1e6', '#0072b2', '#8c6d3f', '#009e73', '#f0e442', '#4d4d4d'];

export const THEMES: Record<string, CityTheme> = {
  miniature: { sky: ['#8dbccf', '#dfe8e2'], night: ['#0f1f38', '#34557a'], ground: '#b7ad9b', board: '#8b6a4a', road: '#8d8c86', plate: ['#c9c6b8', '#b9c4a5', '#d5cdb6', '#c2cbb8', '#d9d3c4'], sun: '#fff1d6', ambient: '#cfe3ee', styles: MINIATURE, roughness: 0.85, saturation: 1, emissive: 1, snow: 0 },
  modern: { sky: ['#9fc6e4', '#e9f1f5'], night: ['#070d1c', '#1c2b4a'], ground: '#6f7a80', board: '#3f4a52', road: '#565d63', plate: ['#a3abad', '#8fa394', '#b2b7b6', '#9db0a6', '#c0c4c2'], sun: '#ffffff', ambient: '#c6ddf2', styles: MODERN, roughness: 0.45, saturation: 1.05, emissive: 1.1, snow: 0 },
  neon: { sky: ['#1b1440', '#4b2a6b'], night: ['#06041a', '#1f1147'], ground: '#1a1833', board: '#0e0c22', road: '#12112b', plate: ['#25224a', '#2b2558', '#221f45', '#302a62', '#292450'], sun: '#a9a4ff', ambient: '#7a6bff', styles: NEON, roughness: 0.35, saturation: 1.2, emissive: 1.8, snow: 0 },
  pastel: { sky: ['#d9ecf5', '#fdf3ee'], night: ['#23284a', '#5a5580'], ground: '#ddd5cb', board: '#c7b3a3', road: '#c3bfba', plate: ['#e6e2d6', '#d6e3cd', '#efe6d8', '#dde6dc', '#f3ede2'], sun: '#fff6e6', ambient: '#e8eefc', styles: PASTEL, roughness: 0.95, saturation: 0.95, emissive: 0.9, snow: 0 },
  desert: { sky: ['#8cc3dc', '#f6e3c0'], night: ['#0d1533', '#4a3a5e'], ground: '#d9b98a', board: '#a06a42', road: '#b9a184', plate: ['#e3cda2', '#d9bf92', '#ead8b4', '#d3b688', '#efe0c0'], sun: '#ffe9c0', ambient: '#f0dcc0', styles: DESERT, roughness: 0.95, saturation: 0.95, emissive: 1, snow: 0 },
  space: { sky: ['#0a0f24', '#2b2148'], night: ['#03040d', '#141029'], ground: '#5b4a4e', board: '#3a3f4c', road: '#2f3440', plate: ['#5a6070', '#666c7c', '#525869', '#707686', '#5e6475'], sun: '#ffffff', ambient: '#9fb0e0', styles: SPACE, roughness: 0.4, saturation: 1.05, emissive: 1.6, snow: 0 },
  medieval: { sky: ['#93b7c4', '#e6e0cc'], night: ['#0e1626', '#3a3f55'], ground: '#a89b7c', board: '#6b553d', road: '#8c7f6a', plate: ['#b5a988', '#a5a57e', '#c0b493', '#9c9a78', '#cabf9f'], sun: '#ffeccb', ambient: '#dcdcc8', styles: MEDIEVAL, roughness: 0.95, saturation: 0.85, emissive: 1.1, snow: 0 },
  winter: { sky: ['#c4d6e3', '#f3f6f8'], night: ['#0b1730', '#33496a'], ground: '#dfe6ea', board: '#7b6552', road: '#a3abb1', plate: ['#e6ebee', '#dce6e6', '#edf0f1', '#e1e9ec', '#f2f5f6'], sun: '#fff4e0', ambient: '#d9e8f7', styles: MINIATURE, roughness: 0.9, saturation: 0.85, emissive: 1.2, snow: 0.9 },
};

export const AGE_COLORS = ['#3f8f6b', '#9cba5a', '#e3b341', '#c9743a', '#7d5a4a'];
export const ageBucket = (days: number) => (days < 30 ? 0 : days < 180 ? 1 : days < 365 ? 2 : days < 1095 ? 3 : 4);
export const SIZE_COLORS = ['#c9d6d2', '#9fc3bd', '#6ba6a5', '#3c8288', '#1d5a68'];
export const sizeBucket = (mb: number) => (mb < 1 ? 0 : mb < 50 ? 1 : mb < 500 ? 2 : mb < 5000 ? 3 : 4);
/** Yasak, dikkat, sıradan, geçici, yeniden üretilebilir. */
export const REMOVABLE_COLORS = ['#6b6f76', '#d08a3c', '#c8c5ba', '#6aa9a0', '#3f8f6b'];
