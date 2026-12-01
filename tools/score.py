# Original trailer score, synthesized from scratch (no samples, no outside services). 30 s, stereo, 44.1 kHz.
import numpy as np, wave, sys
SR = 44100; DUR = 30.0; N = int(SR * DUR)
rng = np.random.default_rng(7)
L = np.zeros(N); R = np.zeros(N)
def add(buf_l, buf_r, sig, t0, pan=0.0, gain=1.0):
    i = int(t0 * SR)
    if i >= N: return
    s = sig[: N - i] * gain
    buf_l[i:i + len(s)] += s * np.sqrt(0.5 * (1 - pan)); buf_r[i:i + len(s)] += s * np.sqrt(0.5 * (1 + pan))
def env(n, a, d, curve=4.0):
    t = np.arange(n) / SR
    return np.minimum(1, t / max(a, 1e-4)) * np.exp(-curve * np.maximum(0, t - a) / max(d, 1e-4))
def lowpass(x, cutoff):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(X / (1 + (f / cutoff) ** 4), len(x))
def taiko(freq=95, dur=0.7, hard=1.0):
    n = int(dur * SR); t = np.arange(n) / SR
    f = freq * (0.45 + 0.55 * np.exp(-t * 18))
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(n, 0.002, dur * 0.55, 5)
    skin = lowpass(rng.standard_normal(n), 1800) * env(n, 0.001, 0.05, 6) * 0.5 * hard
    return np.tanh((body + skin) * 1.6)
def boom(dur=3.2):
    n = int(dur * SR); t = np.arange(n) / SR
    f = 62 * (0.5 + 0.5 * np.exp(-t * 6))
    sub = np.sin(2 * np.pi * np.cumsum(f) / SR) * env(n, 0.004, dur * 0.6, 3.5)
    crack = lowpass(rng.standard_normal(n), 5000) * env(n, 0.001, 0.25, 5) * 0.6
    tail = lowpass(rng.standard_normal(n), 700) * env(n, 0.02, dur * 0.7, 3) * 0.35
    return np.tanh((sub * 1.3 + crack + tail) * 1.5)
def saw(freq, n, harmonics=14, detune=0.0):
    t = np.arange(n) / SR; out = np.zeros(n)
    for d in (-detune, 0, detune):
        f = freq * (1 + d)
        for h in range(1, harmonics + 1):
            if f * h > 9000: break
            out += np.sin(2 * np.pi * f * h * t + rng.uniform(0, 6.28)) / h
    return out / 3
def brass(freq, dur=0.9):
    n = int(dur * SR); t = np.arange(n) / SR
    bright = 4 + 10 * np.exp(-t * 3.5)
    x = saw(freq, n, 16, 0.004); x = lowpass(x, 600 + 2600 * np.exp(-t.mean() * 0))
    return np.tanh(lowpass(saw(freq, n, 16, 0.004), 2200) * 2.2) * env(n, 0.03, dur * 0.8, 3)
def pad(freqs, dur):
    n = int(dur * SR); t = np.arange(n) / SR; out = np.zeros(n)
    for f in freqs:
        out += lowpass(saw(f, n, 8, 0.006), 1400) * (1 + 0.15 * np.sin(2 * np.pi * 0.35 * t + f))
    e = np.minimum(1, t / (dur * 0.35)) * np.minimum(1, (dur - t) / (dur * 0.3))
    return out / len(freqs) * e
def pluck(freq, dur=0.16):
    n = int(dur * SR)
    return lowpass(saw(freq, n, 10, 0.003), 3200) * env(n, 0.004, dur * 0.7, 5)
def riser(dur):
    n = int(dur * SR); t = np.arange(n) / SR
    noise = rng.standard_normal(n); bright = np.diff(noise, prepend=0)
    mix = (1 - t / dur) * lowpass(noise, 900) + (t / dur) * bright * 0.5
    tone = np.sin(2 * np.pi * np.cumsum(180 * 2 ** (t / dur * 2.2)) / SR) * 0.25
    return lowpass(mix * 0.6 + tone, 5200) * (t / dur) ** 2.6 * 0.5
def note(n): return 440.0 * 2 ** ((n - 69) / 12)
D2, A2, D3, F3, A3, Bb2, F2, C3, C2, G2, E3, G3, D4, F4, A4, C4, E4, Bb3 = [note(x) for x in (38, 45, 50, 53, 57, 46, 41, 48, 36, 43, 52, 55, 62, 65, 69, 60, 64, 58)]
# --- 0 to 2.5 s: cold open (the boss) ---
add(L, R, boom(3.5), 0.15, 0, 0.95)
add(L, R, pad([D2, A2, D3], 3.2), 0.0, 0, 0.5)
add(L, R, taiko(70, 0.9), 1.5, -0.3, 0.6); add(L, R, taiko(70, 0.9), 2.0, 0.3, 0.7)
# --- 2.5 to 7 s: the hero at dawn (warm, hopeful) ---
add(L, R, pad([D3, A3, note(66), D4], 4.8), 2.4, 0, 0.55)       # D major
add(L, R, pad([note(55), note(59), D4, note(67)], 2.6), 4.6, 0, 0.4)  # G major lift
for i, n in enumerate([62, 66, 69, 74, 73, 69, 66, 74]):
    add(L, R, pluck(note(n + 12), 0.5), 2.7 + i * 0.5, (-1) ** i * 0.35, 0.16)
add(L, R, taiko(88, 0.6), 3.93, 0, 0.5); add(L, R, taiko(88, 0.6), 5.4, 0, 0.55)   # armor upgrades
# --- 7 to 10 s: the horde (tension) ---
add(L, R, riser(3.0), 7.0, 0, 0.55)
for i in range(12):
    add(L, R, taiko(80 + (i % 3) * 8, 0.45), 7.0 + i * 0.25, (-1) ** i * 0.4, 0.3 + i * 0.035)
add(L, R, pad([D2, A2, F3], 3.0), 7.0, 0, 0.5)
# --- 10 to 23 s: battle, 120 bpm, Dm - Bb - F - C ---
bar = 2.0; chords = [(D2, [D3, F3, A3]), (Bb2, [Bb3 / 2 * 1, D3, F3]), (F2, [F3, A3, C4]), (C2, [C3, E3, G3])]
t = 10.0; k = 0
add(L, R, boom(2.5), 10.0, 0, 0.9)
while t < 22.0 - 1e-6:
    root, ch = chords[k % 4]
    add(L, R, brass(root * 2, 1.7), t, -0.15, 0.42); add(L, R, brass(root * 3, 1.7), t, 0.15, 0.25)
    add(L, R, pad([c * 2 for c in ch], bar), t, 0, 0.26)
    for s in range(8):  # eighth-note war drums: strong on 1, 4, 7
        strong = s in (0, 3, 6)
        add(L, R, taiko(100 if strong else 130, 0.5 if strong else 0.25, 1.2 if strong else 0.7), t + s * 0.25, (-0.5 if s % 2 else 0.5) * (0 if strong else 1), 0.62 if strong else 0.28)
    for s in range(16):  # string ostinato
        add(L, R, pluck(ch[s % 3] * 4, 0.11), t + s * 0.125, 0.5 if s % 2 else -0.5, 0.075)
    if k >= 2:  # heroic line joins
        mel = [74, 77, 81, 77] if k % 2 == 0 else [72, 76, 79, 84]
        for i, n in enumerate(mel): add(L, R, brass(note(n), 0.55), t + i * 0.5, 0.1, 0.2)
    t += bar; k += 1
for hit in (12.5, 15.0, 17.0, 19.5): add(L, R, boom(1.8), hit, 0, 0.55)   # cuts
add(L, R, riser(1.4), 20.6, 0, 0.45)
# --- 23 to 28 s: the face-off (dark, slow) ---
add(L, R, boom(4.0), 22.0, 0, 1.0)
add(L, R, pad([D2, note(39), A2], 5.2), 22.0, 0, 0.6)             # D with a flat second: menace
for i, tt in enumerate((23.2, 24.4, 25.4, 26.1, 26.55)):
    add(L, R, taiko(60, 1.1, 1.3), tt, 0, 0.55 + i * 0.07)
add(L, R, riser(2.2), 24.8, 0, 0.6)
# --- 28 s: title hit ---
add(L, R, boom(3.0), 27.0, 0, 1.1)
add(L, R, brass(D2 * 2, 3.0), 27.0, -0.2, 0.5); add(L, R, brass(A2 * 2, 3.0), 27.0, 0.2, 0.4); add(L, R, brass(D4, 3.0), 27.0, 0, 0.3)
add(L, R, pad([D3, A3, note(66), D4], 3.0), 27.0, 0, 0.5)
# --- hall reverb, limiter, fades ---
def reverb(x, seconds=2.2, mix=0.26):
    n = int(seconds * SR); t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-t * 3.2); ir = lowpass(ir, 4500); ir[: int(0.012 * SR)] = 0
    size = 1 << int(np.ceil(np.log2(len(x) + n)))
    wet = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)[: len(x)]
    return x + wet / (np.abs(wet).max() + 1e-9) * np.abs(x).max() * mix
L = reverb(L); R = reverb(R)
peak = max(np.abs(L).max(), np.abs(R).max()); L = np.tanh(L / peak * 1.6) ; R = np.tanh(R / peak * 1.6)
fade = np.ones(N); fo = int(0.9 * SR); fade[-fo:] = np.linspace(1, 0, fo); fi = int(0.02 * SR); fade[:fi] = np.linspace(0, 1, fi)
out = np.stack([L * fade, R * fade], 1); out = (out / np.abs(out).max() * 0.92 * 32767).astype(np.int16)
w = wave.open(sys.argv[1], 'wb'); w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(out.tobytes()); w.close()
print('ok', sys.argv[1], round(DUR, 1), 's')
