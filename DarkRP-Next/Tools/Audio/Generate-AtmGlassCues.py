# Original DarkRP Next ATM and breaking-glass sounds, synthesised from sines and noise. No recordings or samples.
# Run with: python Tools/Audio/Generate-AtmGlassCues.py   (needs numpy; an optional argument changes the output folder)
import sys, wave, zlib
from pathlib import Path
import numpy as np

RATE = 44100
ROOT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[2] / 'Assets/sounds/drn'


class Cue:
    def __init__(self, name, seconds):
        # Stable per cue, including when adding sounds in the middle of the list.
        self.random = np.random.default_rng(zlib.crc32(name.encode()))
        self.samples = np.zeros(round(seconds * RATE))

    def add(self, start, data):
        begin = max(0, round(start * RATE))
        data = data[:max(0, len(self.samples) - begin)].copy()
        fade = min(len(data), round(RATE * 0.004))
        if fade:
            data[-fade:] *= np.linspace(1, 0, fade)
        self.samples[begin:begin + len(data)] += data

    @staticmethod
    def time(seconds):
        return np.arange(round(seconds * RATE)) / RATE

    def noise(self, seconds, low, high):
        # Band-limited white noise, cut in the frequency domain with soft edges.
        n = max(64, round(seconds * RATE))
        spectrum = np.fft.rfft(self.random.uniform(-1, 1, n))
        f = np.fft.rfftfreq(n, 1 / RATE)
        spectrum *= 1 / (1 + (low / np.maximum(f, 1)) ** 4) / (1 + (f / high) ** 4)
        out = np.fft.irfft(spectrum, n)
        return out / max(1e-9, np.abs(out).max())

    def burst(self, start, amp, decay, low, high):
        t = self.time(decay * 7)
        data = self.noise(decay * 7, low, high)[:len(t)]
        self.add(start, amp * data * np.exp(-t[:len(data)] / decay) * np.minimum(1, t[:len(data)] / 0.0005))

    def ring(self, start, amp, hz, decay, attack=0.0006):
        t = self.time(decay * 7)
        phase = self.random.uniform(0, 2 * np.pi)
        self.add(start, amp * np.sin(2 * np.pi * hz * t + phase) * np.exp(-t / decay) * np.minimum(1, t / attack))

    # --- terminal ---
    def beep(self, start, hz, length, amp, edge=0.006, harmonic=0.18):
        t = self.time(length)
        shape = np.minimum(1, np.minimum(t / edge, (length - t) / (edge * 3)))
        tone = np.sin(2 * np.pi * hz * t) + harmonic * np.sin(2 * np.pi * hz * 2 * t) + harmonic * 0.4 * np.sin(2 * np.pi * hz * 3 * t)
        self.add(start, amp * tone * np.clip(shape, 0, 1))

    def click(self, start, amp, pitch=1.0):
        self.burst(start, amp, 0.0022, 900 * pitch, 6500 * pitch)
        self.ring(start, amp * 0.45, 410 * pitch, 0.012)

    def motor(self, start, length, amp, hz):
        t = self.time(length)
        glide = hz * (1 + 0.16 * np.minimum(1, t / 0.12) - 0.14 * np.clip((t - length + 0.14) / 0.14, 0, 1))
        phase = 2 * np.pi * np.cumsum(glide) / RATE
        hum = sum(np.sin(phase * k) / k ** 1.3 for k in (1, 2, 3, 5, 7))
        grain = self.noise(length, 500, 2600)[:len(t)]
        shape = np.clip(np.minimum(t / 0.05, (length - t) / 0.08), 0, 1)
        self.add(start, amp * (hum[:len(grain)] * 0.6 + grain * 0.5) * shape[:len(grain)] * (0.85 + 0.15 * np.sin(2 * np.pi * 27 * t[:len(grain)])))

    def notes(self, start, length, step, amp):
        at = start
        while at < start + length:
            self.burst(at, amp * self.random.uniform(0.6, 1), 0.006, 1400, 7800)
            self.click(at + 0.004, amp * 0.3, self.random.uniform(0.8, 1.25))
            at += step * self.random.uniform(0.85, 1.15)

    # --- glass ---
    def shard(self, start, amp, hz, decay):
        for ratio, weight in ((1, 1), (self.random.uniform(1.48, 1.73), 0.55), (self.random.uniform(2.2, 2.9), 0.3)):
            if hz * ratio < 15000:
                self.ring(start, amp * weight, hz * ratio, decay / ratio ** 0.5, 0.0003)
        self.burst(start, amp * 0.5, 0.0018, 2500, 12000)

    def crackle(self, start, spread, count, amp):
        for _ in range(count):
            at = start + spread * self.random.random() ** 2
            fade = 1 - (at - start) / (spread * 1.25)
            self.burst(at, amp * fade * self.random.uniform(0.25, 1), self.random.uniform(0.0006, 0.0025), 1800, 11000)

    def falling(self, start, spread, count, amp, low=1900, high=8200):
        for _ in range(count):
            where = self.random.random() ** 1.5
            hz = self.random.uniform(low, high)
            strength = amp * (1 - 0.65 * where) * self.random.uniform(0.25, 1)
            at = start + spread * where
            self.shard(at, strength, hz, self.random.uniform(0.008, 0.04))
            if self.random.random() < 0.4:  # one small bounce
                self.shard(at + self.random.uniform(0.03, 0.09), strength * 0.4, hz * 1.07, 0.008)


def render(cue, peak, loudness):
    x = cue.samples.copy()
    x -= x.mean()
    tail = min(len(x), round(RATE * 0.035))
    x /= max(1e-9, np.abs(x).max())
    window = round(RATE * 0.05)

    def shaped(drive):
        y = np.tanh(x * drive)
        y[-tail:] *= np.linspace(1, 0, tail)
        return y / np.abs(y).max() * peak

    def loudest(y):
        power = np.concatenate(([0], np.cumsum(y * y)))
        return 10 * np.log10(max(1e-12, (power[window:] - power[:-window]).max() / window))

    # Soft limiting until the loudest 50 ms matches the door sounds, without raising the peak.
    low, high = 0.05, 30.0
    for _ in range(40):
        middle = (low * high) ** 0.5
        low, high = (middle, high) if loudest(shaped(middle)) < loudness else (low, middle)
    out = shaped(low)
    # Plain tones are already louder than that at this peak: turn those down.
    return out * min(1.0, 10 ** ((loudness - loudest(out)) / 20))


def write(folder, name, data):
    path = ROOT / folder / (name + '.wav')
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), 'wb') as out:
        out.setnchannels(1)
        out.setsampwidth(2)
        out.setframerate(RATE)
        out.writeframes(np.round(data * 32767).astype('<i2').tobytes())


def atm(name, seconds, draw, peak=0.74, loudness=-11.0):
    cue = Cue('atm/' + name, seconds)
    draw(cue)
    write('atm', name, render(cue, peak, loudness))


def tap(c):  # key press
    c.click(0.002, 0.8)
    c.beep(0.012, 1760, 0.052, 0.45, 0.004)


def opened(c):  # card in, screen on
    c.click(0.004, 0.7, 0.8)
    c.motor(0.025, 0.2, 0.22, 148)
    c.click(0.23, 0.55, 1.1)
    c.beep(0.26, 784, 0.09, 0.4)
    c.beep(0.36, 1175, 0.14, 0.45)


def closed(c):
    c.beep(0.004, 988, 0.08, 0.4)
    c.beep(0.096, 659, 0.12, 0.4)
    c.click(0.245, 0.6, 0.75)


def refused(c):
    for at in (0.004, 0.19):
        c.beep(at, 233, 0.14, 0.5, 0.008, 0.6)
        c.beep(at, 247, 0.14, 0.3, 0.008, 0.6)


def deposit(c):  # notes drawn in, then accepted
    c.click(0.004, 0.6, 0.8)
    c.motor(0.03, 0.72, 0.3, 122)
    c.notes(0.14, 0.52, 0.072, 0.4)
    c.click(0.78, 0.75, 0.6)
    c.beep(0.88, 1047, 0.09, 0.35)
    c.beep(0.99, 1397, 0.16, 0.38)


def withdraw(c):  # notes counted and pushed out
    c.motor(0.008, 0.34, 0.25, 138)
    c.notes(0.3, 0.55, 0.054, 0.55)
    c.motor(0.86, 0.2, 0.3, 164)
    c.click(1.07, 0.95, 0.55)
    c.beep(1.16, 1319, 0.075, 0.32)
    c.beep(1.255, 1319, 0.075, 0.32)


def transfer(c):  # accepted
    c.click(0.004, 0.45)
    c.beep(0.04, 880, 0.11, 0.4)
    c.beep(0.17, 1109, 0.11, 0.4)
    c.beep(0.3, 1319, 0.34, 0.45)


atm('tap', 0.11, tap, 0.6, -16.0)
atm('open', 0.52, opened)
atm('close', 0.34, closed, loudness=-12.0)
atm('decline', 0.36, refused, loudness=-10.0)
atm('deposit', 1.22, deposit, loudness=-13.0)
atm('withdraw', 1.36, withdraw, loudness=-13.0)
atm('transfer', 0.82, transfer)


def laminate(c):  # a crack that holds: no pieces come away
    c.burst(0.002, 1.0, 0.006, 700, 9000)
    c.ring(0.002, 0.5, c.random.uniform(150, 200), 0.018)
    c.crackle(0.008, 0.2, 38, 0.55)
    for _ in range(4):
        c.shard(c.random.uniform(0.004, 0.05), 0.2, c.random.uniform(2600, 5200), 0.01)


def light(c):
    c.burst(0.002, 0.85, 0.014, 1500, 12000)
    c.crackle(0.004, 0.11, 26, 0.45)
    c.falling(0.006, 0.14, 16, 0.4)
    c.falling(0.17, 0.55, 17, 0.3)


def shatter(c):
    c.burst(0.002, 1.0, 0.035, 900, 12000)
    c.ring(0.002, 0.45, c.random.uniform(120, 160), 0.025)
    c.crackle(0.004, 0.18, 46, 0.5)
    c.falling(0.008, 0.2, 34, 0.42)
    c.falling(0.22, 0.75, 46, 0.34)


def heavy(c):
    c.burst(0.002, 1.0, 0.055, 500, 11000)
    c.burst(0.002, 0.75, 0.035, 60, 320)
    c.ring(0.002, 0.65, c.random.uniform(78, 96), 0.05)
    c.crackle(0.004, 0.25, 62, 0.5)
    c.falling(0.01, 0.28, 48, 0.42, 1200, 7600)
    c.falling(0.28, 0.95, 70, 0.34, 1400, 8000)


def mesh(c):  # wire glass: the panes break and the wire holds and rattles
    c.burst(0.002, 0.95, 0.024, 700, 10000)
    c.crackle(0.004, 0.3, 50, 0.5)
    wire = c.random.uniform(420, 500)
    at, strength = 0.012, 0.42
    while at < 0.55:
        for ratio, weight in ((1, 1), (1.83, 0.6), (3.11, 0.35)):
            c.ring(at, strength * weight, wire * ratio * c.random.uniform(0.985, 1.015), 0.028)
        at += c.random.uniform(0.028, 0.052)
        strength *= 0.83
    c.falling(0.02, 0.3, 18, 0.34)
    c.falling(0.3, 0.6, 18, 0.26)


# The first take keeps the old file name; the .sound files list all three.
for name, seconds, draw, loudness in (('glass_laminate', 0.36, laminate, -12.0), ('glass_light', 0.9, light, -9.5),
                                      ('glass_shatter', 1.15, shatter, -9.0), ('glass_heavy', 1.45, heavy, -8.0),
                                      ('glass_mesh', 1.15, mesh, -8.5)):
    for take in ('', '_2', '_3'):
        cue = Cue('downtown/' + name + take, seconds)
        draw(cue)
        write('downtown', name + take, render(cue, 0.83, loudness))
