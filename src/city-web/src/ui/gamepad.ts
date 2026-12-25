import type { CityCamera } from '../scene/camera';

/** Çubuğun ortasındaki titremeyi yok sayar, kenarlara doğru yumuşak hızlanır. */
export const stick = (v: number) => { const a = Math.abs(v); return a < 0.16 ? 0 : Math.sign(v) * Math.pow((a - 0.16) / 0.84, 1.6); };

/** Oyun kolu (K3): sol çubuk gezer, sağ çubuk bakar, tetikler yakınlaştırır. Düğmeler basıldığı an bir kez çalışır. */
export class Pad {
  private before: boolean[] = [];
  private seen = false;
  constructor(private readonly cam: CityCamera, private readonly press: Record<number, () => void>, private readonly onFound: () => void) {
    addEventListener('gamepaddisconnected', () => { this.seen = false; cam.axes.fill(0); });
  }
  poll() {
    const g = navigator.getGamepads?.().find((p) => p?.connected && p.mapping === 'standard'); if (!g || !document.hasFocus()) { this.cam.axes.fill(0); return; }
    if (!this.seen) { this.seen = true; this.onFound(); }
    const x = g.axes, down = g.buttons.map((b) => b.pressed);
    this.cam.axes = [stick(x[0] ?? 0), -stick(x[1] ?? 0), stick(x[2] ?? 0), stick(x[3] ?? 0), (g.buttons[7]?.value ?? 0) - (g.buttons[6]?.value ?? 0)];
    for (const [i, run] of Object.entries(this.press)) if (down[+i] && !this.before[+i]) run();
    this.before = down;
  }
}
