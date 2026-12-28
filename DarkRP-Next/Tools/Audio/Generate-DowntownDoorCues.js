// Original Downtown door Foley. Run with node Tools/Audio/Generate-DowntownDoorCues.js.
// Render dry mono at the source. The engine handles occlusion and room acoustics.
const fs = require('node:fs');
const path = require('node:path');
const rate = 44100;
const root = path.resolve(__dirname, '../../Assets/sounds/drn/door');
const tau = 2 * Math.PI;
const clamp = x => Math.max(0, Math.min(1, x));

function cue(name, seconds, level, draw) {
  // Stable per cue, including when adding sounds in the middle of the list.
  let seed = [...name].reduce((x, c) => Math.imul(x ^ c.charCodeAt(0), 16777619), 2166136261);
  function random() {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    return seed / 0x80000000 - 1;
  }
  const samples = new Float64Array(Math.round(seconds * rate));
  function layer(start, duration, amplitude, sample) {
    const begin = Math.round(start * rate);
    const end = Math.min(samples.length, begin + Math.round(duration * rate));
    for (let i = begin; i < end; i++) {
      const t = (i - begin) / rate;
      const fade = clamp((end - i - 1) / (rate * 0.004));
      samples[i] += amplitude * sample(t) * fade;
    }
  }

  // Two smoothed noise bands give the sliding contact a finite surface grain.
  function friction(start, duration, volume, low, high, shape) {
    const a = 1 - Math.exp(-tau * low / rate);
    const b = 1 - Math.exp(-tau * high / rate);
    let slow = 0, fast = 0, smooth = 0, grain = 0;
    layer(start, duration, volume / Math.sqrt(b), t => {
      const x = random();
      fast += b * (x - fast);
      smooth += b * (fast - smooth);
      slow += a * (smooth - slow);
      grain += 0.003 * (random() - grain);
      return (smooth - slow) * (1 + 7 * grain) * shape(t);
    });
  }
  function contact(start, amp, length, cutoff) {
    friction(start, length * 6, amp, cutoff * 0.08, cutoff,
      t => clamp(t / 0.0007) * Math.exp(-t / length));
  }
  // Short, inharmonic vibration modes. Different mass, stiffness and decay for each surface.
  function body(start, amp, pitch, decay, modes) {
    for (const [ratio, weight, damping] of modes) {
      const hz = pitch * ratio * (1 + random() * 0.012);
      const phase = random() * Math.PI;
      const life = decay * damping;
      layer(start, life * 7, amp * weight, t =>
        Math.sin(tau * hz * t + phase) * clamp(t / 0.0018) * Math.exp(-t / life));
    }
  }
  function strike(t, strength, material, pitch = 1) {
    const steel = material === 'steel';
    const iron = material === 'iron';
    const wood = material === 'wood';
    body(t, strength, (wood ? 97 : steel ? 78 : iron ? 62 : 208) * pitch,
      wood ? 0.045 : steel ? 0.067 : iron ? 0.088 : 0.018,
      [[1, 0.55, 1], [1.47, 0.35, 0.85], [2.34, 0.33, 0.7], [3.67, 0.19, 0.56], [5.33, 0.14, 0.4]]);
    if (steel || iron) body(t, strength, (iron ? 194 : 292) * pitch, iron ? 0.115 : 0.079,
      [[1, 0.12, 1], [1.04, 0.09, 0.87], [1.71, 0.085, 0.73], [2.9, 0.055, 0.48], [5.15, 0.035, 0.36]]);
    contact(t, strength * 1.3, 0.008, wood ? 1350 : 2450);
    contact(t + 0.001, strength * (wood ? 0.32 : 0.57), 0.003, wood ? 2700 : 5200);
    contact(t + 0.007, strength * 0.52, 0.021, 480);
  }
  function latch(t, strength) {
    strike(t, strength, 'brass');
    strike(t + 0.014, strength * 0.48, 'brass', 1.39);
    contact(t + 0.028, strength * 0.37, 0.009, 3700);
  }
  function slide(start, length, volume, roughness) {
    const shape = t => Math.sin(Math.PI * t / length) * (0.78 + 0.22 * Math.cos(t * 37));
    friction(start, length, volume, 48, 350, shape);
    friction(start, length, volume * 0.36, 230, roughness, shape);
  }
  function swing(material, opening) {
    const steel = material === 'steel';
    if (opening) {
      latch(0.005, 0.47);
      slide(0.018, 0.064, 0.23, 3500);
      strike(0.072, 0.68, material);
      latch(0.124, 0.26);
    } else strike(0.006, 0.19, material);
    slide(opening ? 0.068 : 0.003, opening ? 0.42 : 0.48, 0.26, 930);
    // Uneven stick-slip from a hinge under load.
    for (let t = opening ? 0.11 : 0.042; t < 0.42; t += 0.015 + 0.009 * random()) {
      const load = Math.sin(Math.PI * t / 0.45);
      contact(t, 0.105 * load, 0.009, steel ? 1950 : 1170);
      body(t, 0.076 * load, (steel ? 277 : 159) + load * 54, 0.014,
        [[1, 1, 1], [1.51, 0.59, 0.75], [3.12, 0.19, 0.6]]);
    }
    if (opening) strike(0.484, 0.34, material, 0.85);
  }
  draw({ strike, slide, latch, swing, random });
  // Reject DC, soften transients, and taper the last 35 ms without changing the impact onset.
  let previous = 0, filtered = 0, peak = 0;
  for (let i = 0; i < samples.length; i++) {
    filtered = 0.996 * filtered + samples[i] - previous;
    previous = samples[i];
    samples[i] = Math.tanh(filtered * 1.42) * clamp((samples.length - i - 1) / (rate * 0.035));
    peak = Math.max(peak, Math.abs(samples[i]));
  }
  if (!(peak > 0.01)) throw Error(name + ': empty or invalid signal');

  const wav = Buffer.alloc(44 + samples.length * 2);
  wav.write('RIFF', 0); wav.writeUInt32LE(wav.length - 8, 4); wav.write('WAVE', 8);
  wav.write('fmt ', 12); wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20);
  wav.writeUInt16LE(1, 22); wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28);
  wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34);
  wav.write('data', 36); wav.writeUInt32LE(samples.length * 2, 40);
  for (let i = 0; i < samples.length; i++)
    wav.writeInt16LE(Math.round(samples[i] / peak * level * 32767), 44 + i * 2);
  fs.writeFileSync(path.join(root, name + '.wav'), wav);
  const event = path.join(root, name + '.sound');
  if (!fs.existsSync(event)) {
    const template = fs.readFileSync(path.join(root, 'knock.sound'), 'utf8');
    fs.writeFileSync(event, template.replace('door/knock.vsnd', 'door/' + name + '.vsnd'));
  }
}

fs.mkdirSync(root, { recursive: true });
for (const material of ['wood', 'steel']) {
  const stem = material === 'steel' ? 'metal' : 'wood';
  cue(stem + '_open', 0.87, 0.72, ({ swing }) => swing(material, true));
  cue(stem + '_close', 0.5, 0.33, ({ swing }) => swing(material, false));
  cue(stem + '_close_end', 0.58, 0.83, ({ strike, latch }) => {
    strike(0.003, 1.15, material, 0.86);
    strike(0.021, 0.58, material, 1.16);
    latch(0.051, 0.67);
    strike(0.098, 0.15, material);
  });
  cue(stem === 'wood' ? 'knock' : 'metal_knock', 0.78, 0.78, ({ strike }) => {
    strike(0.006, 0.84, material, 1.22);
    strike(0.153, 0.73, material, 1.19);
    strike(0.341, 0.95, material, 1.25);
  });
}
for (const lock of [true, false]) {
  cue(lock ? 'lock' : 'unlock', 0.41, 0.65, ({ latch, slide, strike }) => {
    latch(0.004, lock ? 0.39 : 0.67);
    slide(0.017, 0.128, 0.38, 2900);
    latch(0.067, 0.18);
    strike(0.139, lock ? 0.86 : 0.42, 'steel', lock ? 1.32 : 1.64);
    latch(0.161, lock ? 0.37 : 0.62);
  });
}
cue('locked', 0.49, 0.63, ({ strike, latch }) => {
  for (const t of [0.003, 0.176]) {
    latch(t, 0.43);
    strike(t + 0.031, 0.65, 'wood', 1.28);
    latch(t + 0.082, 0.22);
  }
});
for (const travel of [2, 4.5]) {
  cue(travel === 2 ? 'roller' : 'roller_long', travel + 0.37, 0.74, ({ strike, slide, random }) => {
    strike(0.005, 0.62, 'steel');
    slide(0.015, travel - 0.018, 0.67, 1480);
    for (let t = 0.08; t < travel - 0.09; t += 0.082 + 0.019 * random()) {
      strike(t, 0.16 + 0.072 * random(), 'wood', 0.9 + 0.15 * random());
      strike(t + 0.025, 0.087, 'steel', 1.6);
    }
    strike(travel, 1.1, 'wood', 0.73);
    strike(travel + 0.034, 0.32, 'steel');
  });
}
for (const opening of [true, false]) {
  cue(opening ? 'manhole_open' : 'manhole_close', 1.55, 0.81, ({ strike, slide, random }) => {
    strike(0.003, opening ? 0.79 : 0.35, 'iron');
    slide(0.03, 0.95, 0.66, 2450);
    for (let t = 0.055; t < 0.94; t += 0.053 + 0.023 * random())
      strike(t, 0.13 + 0.067 * random(), 'iron', 1.48);
    strike(0.99, opening ? 0.47 : 1.31, 'iron');
    strike(1.038, opening ? 0.19 : 0.45, 'iron', 1.23);
  });
}
