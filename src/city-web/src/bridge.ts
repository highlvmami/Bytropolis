// C# ile sürümlü mesajlaşma. Sahne hiçbir zaman dosya yolu göndermez, yalnız düğüm kimliği gönderir.
export const PROTOCOL = 1;

interface WebView {
  postMessage(message: unknown): void;
  postMessageWithAdditionalObjects(message: unknown, objects: ArrayLike<unknown>): void;
  addEventListener(type: 'message', listener: (e: { data: unknown }) => void): void;
  addEventListener(type: 'sharedbufferreceived', listener: (e: { getBuffer(): ArrayBuffer; additionalData: unknown }) => void): void;
  releaseBuffer(buffer: ArrayBuffer): void;
}

type Handler = (payload: any, buffer?: ArrayBuffer) => void;
const handlers = new Map<string, Handler>();
const host = (window as unknown as { chrome?: { webview?: WebView } }).chrome?.webview;

export const on = (type: string, handler: Handler): void => { handlers.set(type, handler); };

export function send(type: string, payload: object = {}): void {
  host?.postMessage({ v: PROTOCOL, type, payload });
}

/** Bırakılan klasörün yolunu yalnız C# okuyabilir; sahne nesneyi olduğu gibi aktarır. */
export function sendDropped(files: FileList): void {
  host?.postMessageWithAdditionalObjects({ v: PROTOCOL, type: 'dropFolder', payload: {} }, files);
}

export function receive(message: unknown, buffer?: ArrayBuffer): void {
  const m = message as { v?: number; type?: string; payload?: unknown };
  const handler = m?.v === PROTOCOL && typeof m.type === 'string' ? handlers.get(m.type) : undefined;
  if (!handler) { console.warn('Bilinmeyen mesaj reddedildi', m?.type); return; }
  handler(m.payload ?? {}, buffer);
}

export function connect(): void {
  host?.addEventListener('message', (e) => receive(e.data));
  host?.addEventListener('sharedbufferreceived', (e) => {
    const buffer = e.getBuffer();
    try { receive(e.additionalData, buffer); } finally { host.releaseBuffer(buffer); }
  });
}
