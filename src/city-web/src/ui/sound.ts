let audio: AudioContext | undefined;

/** Sesler dosyadan değil, burada üretilir. Varsayılan kapalıdır. */
export function chime(kind: string) {
  audio ??= new AudioContext();
  const now = audio.currentTime, out = audio.createGain();
  out.connect(audio.destination); out.gain.setValueAtTime(0.05, now); out.gain.exponentialRampToValueAtTime(0.0001, now + 0.5);
  if (kind === 'delete') {
    const n = audio.createBuffer(1, audio.sampleRate / 2, audio.sampleRate), d = n.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = (Math.random() * 2 - 1) * (1 - i / d.length);
    const s = audio.createBufferSource(), f = audio.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = 420; s.buffer = n; s.connect(f).connect(out); s.start(now);
  } else for (const [i, hz] of (kind === 'create' ? [392, 523] : [523]).entries()) {
    const o = audio.createOscillator(); o.type = 'triangle'; o.frequency.value = hz; o.connect(out); o.start(now + i * 0.09); o.stop(now + 0.4);
  }
}
