// Rebuild the original Downtown interaction cues. No recordings or game assets are sampled.
const fs = require('node:fs');
const path = require('node:path');
const rate = 24000;
const root = path.resolve(__dirname, '../../Assets/sounds/drn/door');
let seed = 0x6a91c42d;
function random() {
  seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
  return seed / 0xffffffff * 2 - 1;
}
function cue(seconds, draw) {
  const samples = new Float64Array(Math.round(seconds * rate));
  const add = (time, value) => {
    const index = Math.round(time * rate);
    if (index >= 0 && index < samples.length) samples[index] += value;
  };
  const hit = (start, strength, bass, ring) => {
    for (let i = 0; i < Math.round(0.13 * rate); i++) {
      const t = i / rate;
      add(start + t, strength * (
        Math.sin(2 * Math.PI * bass * t) * Math.exp(-t * 38) * 0.55 +
        Math.sin(2 * Math.PI * ring * t) * Math.exp(-t * 62) * 0.25 +
        random() * Math.exp(-t * 105) * 0.20));
    }
  };
  draw({ add, hit });
  let peak = 0;
  for (const sample of samples) peak = Math.max(peak, Math.abs(sample));
  const wav = Buffer.alloc(44 + samples.length * 2);
  wav.write('RIFF', 0); wav.writeUInt32LE(wav.length - 8, 4); wav.write('WAVE', 8);
  wav.write('fmt ', 12); wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20);
  wav.writeUInt16LE(1, 22); wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28);
  wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34);
  wav.write('data', 36); wav.writeUInt32LE(samples.length * 2, 40);
  for (let i = 0; i < samples.length; i++)
    wav.writeInt16LE(Math.round(samples[i] / Math.max(peak, 1e-6) * 24000), 44 + i * 2);
  return wav;
}
const cues = {
  lock: cue(0.20, ({ hit }) => { hit(0.02, 0.9, 320, 1120); hit(0.085, 0.52, 230, 810); }),
  unlock: cue(0.22, ({ hit }) => { hit(0.02, 0.55, 260, 790); hit(0.105, 0.9, 390, 1260); }),
  locked: cue(0.34, ({ hit }) => { hit(0.02, 0.72, 210, 910); hit(0.115, 0.46, 250, 1060); hit(0.205, 0.56, 190, 860); }),
  metal_knock: cue(0.46, ({ hit }) => { hit(0.025, 0.85, 275, 840); hit(0.165, 0.7, 275, 840); hit(0.305, 0.9, 275, 840); }),
  roller: cue(0.88, ({ add, hit }) => {
    let filtered = 0;
    for (let i = 0; i < Math.round(0.78 * rate); i++) {
      const t = i / rate;
      filtered = filtered * 0.94 + random() * 0.06;
      const envelope = Math.min(1, t * 25) * Math.min(1, (0.78 - t) * 14);
      add(0.02 + t, envelope * (Math.sin(2 * Math.PI * 83 * t) * 0.12 + filtered * 0.28));
    }
    for (let i = 0; i < 10; i++) hit(0.045 + i * 0.071, 0.24, 155, 540);
  }),
  manhole_open: cue(0.55, ({ add, hit }) => {
    let filtered = 0;
    for (let i = 0; i < Math.round(0.38 * rate); i++) {
      const t = i / rate;
      filtered = filtered * 0.88 + random() * 0.12;
      add(0.03 + t, filtered * 0.38 * Math.sin(Math.PI * t / 0.38));
    }
    hit(0.06, 0.8, 105, 520); hit(0.39, 0.45, 170, 700);
  }),
  manhole_close: cue(0.48, ({ add, hit }) => {
    let filtered = 0;
    for (let i = 0; i < Math.round(0.22 * rate); i++) {
      const t = i / rate;
      filtered = filtered * 0.88 + random() * 0.12;
      add(0.04 + t, filtered * 0.25 * Math.sin(Math.PI * t / 0.22));
    }
    hit(0.27, 1.0, 92, 470);
  }),
  metal_open: cue(0.52, ({ add, hit }) => {
    let filtered = 0;
    for (let i = 0; i < Math.round(0.35 * rate); i++) {
      const t = i / rate;
      filtered = filtered * 0.91 + random() * 0.09;
      add(0.07 + t, Math.sin(Math.PI * t / 0.35) *
        (filtered * 0.28 + Math.sin(2 * Math.PI * (145 - 45 * t) * t) * 0.08));
    }
    hit(0.02, 0.48, 155, 730); hit(0.40, 0.32, 120, 580);
  }),
  metal_close: cue(0.47, ({ add, hit }) => {
    let filtered = 0;
    for (let i = 0; i < Math.round(0.31 * rate); i++) {
      const t = i / rate;
      filtered = filtered * 0.91 + random() * 0.09;
      add(0.035 + t, Math.sin(Math.PI * t / 0.31) *
        (filtered * 0.22 + Math.sin(2 * Math.PI * (110 + 65 * t) * t) * 0.07));
    }
    hit(0.34, 0.45, 115, 650);
  }),
  metal_close_end: cue(0.20, ({ hit }) => { hit(0.02, 0.94, 185, 840); })
};
fs.mkdirSync(root, { recursive: true });
for (const [name, wav] of Object.entries(cues)) {
  fs.writeFileSync(path.join(root, `${name}.wav`), wav);
  const descriptor = {
    UI: false, Volume: '1', Pitch: '0.98 1.02', Decibels: 70,
    SelectionMode: 'Random', Sounds: [`sounds/drn/door/${name}.vsnd`],
    Occlusion: true, AirAbsorption: true, Transmission: true,
    OcclusionRadius: 64, DistanceAttenuation: true, Distance: 15000,
    Falloff: [
      { x: 0, y: 1, in: 0, out: -1.8, mode: 'Mirrored' },
      { x: 0.05, y: 0.22, in: 3.5, out: -3.5, mode: 'Mirrored' },
      { x: 0.2, y: 0.04, in: 0.16, out: -0.16, mode: 'Mirrored' },
      { x: 1, y: 0, in: 0, out: 0, mode: 'Mirrored' }
    ], __references: [], __version: 1
  };
  fs.writeFileSync(path.join(root, `${name}.sound`), JSON.stringify(descriptor, null, 2) + '\n');
  process.stdout.write(`${name}: ${wav.length} bytes\n`);
}
