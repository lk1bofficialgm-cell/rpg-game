# Score for the gameplay ad (tools/ad.cjs): synthesized from scratch, no samples, no outside services. 58 s, stereo.
# Reuses the instruments in score.py and lays them out on the ad's cuts.
import numpy as np, sys, os, wave
src = open(os.path.join(os.path.dirname(__file__), 'score.py')).read()
exec(src[: src.index('D2, A2, D3')])  # the instrument definitions only
DUR = 58.0; N = int(SR * DUR)
L = np.zeros(N); R = np.zeros(N)
def add(sig, t0, pan=0.0, gain=1.0):
    i = int(t0 * SR)
    if i >= N: return
    s = sig[: N - i] * gain
    L[i:i + len(s)] += s * np.sqrt(0.5 * (1 - pan)); R[i:i + len(s)] += s * np.sqrt(0.5 * (1 + pan))
n_ = note
D2, A2, D3, F3, A3, Bb2, F2, C3, C2, G2, E3, G3, D4, F4, A4, C4, E4, Bb3 = [n_(x) for x in (38, 45, 50, 53, 57, 46, 41, 48, 36, 43, 52, 55, 62, 65, 69, 60, 64, 58)]
def chime(freq, dur=1.6):
    n = int(dur * SR); t = np.arange(n) / SR
    x = sum(np.sin(2 * np.pi * freq * m * t) / m ** 1.5 for m in (1, 2.76, 5.4))
    return x * env(n, 0.002, dur * 0.5, 4) * 0.6
def battle(t, t_end, k0=0, melody=True, drums=1.0):
    bar = 2.0; chords = [(D2, [D3, F3, A3]), (Bb2, [Bb3 / 2, D3, F3]), (F2, [F3, A3, C4]), (C2, [C3, E3, G3])]
    k = k0
    while t < t_end - 1e-6:
        root, ch = chords[k % 4]
        add(brass(root * 2, 1.7), t, -0.15, 0.4); add(brass(root * 3, 1.7), t, 0.15, 0.24)
        add(pad([c * 2 for c in ch], bar), t, 0, 0.26)
        for s in range(8):
            strong = s in (0, 3, 6)
            add(taiko(100 if strong else 130, 0.5 if strong else 0.25, 1.2 if strong else 0.7), t + s * 0.25, (-0.5 if s % 2 else 0.5) * (0 if strong else 1), (0.6 if strong else 0.27) * drums)
        for s in range(16):
            add(pluck(ch[s % 3] * 4, 0.11), t + s * 0.125, 0.5 if s % 2 else -0.5, 0.075)
        if melody and k % 4 >= 2:
            mel = [74, 77, 81, 77] if k % 2 == 0 else [72, 76, 79, 84]
            for i, m in enumerate(mel): add(brass(n_(m), 0.55), t + i * 0.5, 0.1, 0.2)
        t += bar; k += 1

# 0 - 8.5 s: the Hollow. Low, warm, a little mysterious
add(boom(3.5), 0.2, 0, 0.7)
add(pad([D2, A2, D3], 4.6), 0.0, 0, 0.5)
add(pad([Bb2, F3, D4 / 2], 4.4), 4.3, 0, 0.45)
for i, m in enumerate([62, 65, 69, 72, 69, 65, 62, 60, 62, 65, 69, 74, 72, 69]):
    add(pluck(n_(m + 12), 0.6), 1.0 + i * 0.52, (-1) ** i * 0.35, 0.13)
add(taiko(70, 0.9), 4.5, 0, 0.45)
# 8.5 - 12.5 s: the valley opens: swell to D major, then a riser into the fight
add(riser(3.6), 8.4, 0, 0.45)
add(pad([D3, A3, n_(66), D4], 3.8), 8.5, 0, 0.6)
add(brass(D3, 3.0), 9.2, -0.2, 0.32); add(brass(n_(66), 3.0), 9.2, 0.2, 0.22); add(brass(A3, 3.0), 9.2, 0, 0.22)
for i in range(8): add(taiko(82 + (i % 3) * 8, 0.45), 10.5 + i * 0.25, (-1) ** i * 0.4, 0.25 + i * 0.05)
# 12.5 - 23.5 s: combat at 120 bpm
add(boom(2.5), 12.5, 0, 0.95)
battle(12.5, 23.5)
add(boom(1.6), 18.0, 0, 0.45)   # the second wave
# 23.5 - 37 s: loot, chests, shrines: lighter, the drums step back
add(boom(2.0), 23.5, 0, 0.5)
for j, (root, ch) in enumerate([(D2, [D3, F3, A3]), (Bb2, [D3, F3, Bb3]), (F2, [F3, A3, C4]), (C2, [E3, G3, C4])] * 2):
    t = 23.5 + j * 1.7
    if t > 36.6: break
    add(pad([c * 2 for c in ch], 1.8), t, 0, 0.22)
    for s in range(8): add(pluck(ch[s % 3] * 4, 0.14), t + s * 0.2125, 0.4 if s % 2 else -0.4, 0.07)
    add(taiko(95, 0.4), t, 0, 0.3)
for t in (24.0, 24.5, 25.0, 25.3): add(chime(n_(84 + (int(t * 2) % 3) * 3)), t, 0.3, 0.2)   # loot drops
add(chime(n_(86)), 29.6, -0.2, 0.32); add(chime(n_(90)), 29.75, 0.2, 0.25)                  # the chest opens
add(chime(n_(81), 2.4), 33.5, 0, 0.3); add(pad([D3, A3, n_(66), D4], 3.0), 33.4, 0, 0.35)    # the shrine kindles
# 37 - 42.5 s: death. Everything drops away, then the gold is taken back
add(boom(3.5), 37.0, 0, 0.9)
add(pad([D2, n_(39), A2], 3.0), 37.0, 0, 0.55)
add(riser(2.0), 38.4, 0, 0.35)
add(pad([D3, F3, A3], 2.5), 40.0, 0, 0.35)
for i, m in enumerate([69, 72, 74, 77]): add(pluck(n_(m + 12), 0.5), 40.0 + i * 0.4, 0, 0.12)
add(chime(n_(88)), 42.0, 0, 0.3)
# 42.5 - 53.5 s: the boss. Menace, the wake, then the full fight
add(pad([D2, n_(39), A2], 3.4), 42.5, 0, 0.6)
for i, tt in enumerate((42.9, 43.7, 44.4, 44.9, 45.3)): add(taiko(60, 1.1, 1.3), tt, 0, 0.5 + i * 0.07)
add(riser(1.4), 44.3, 0, 0.5)
add(boom(3.0), 45.7, 0, 1.05)                                       # the Warden wakes
add(brass(D2 * 2, 1.8), 45.7, -0.2, 0.45); add(brass(n_(51), 1.8), 45.7, 0.2, 0.35)
battle(47.5, 53.5, k0=2, drums=1.1)
add(riser(1.2), 52.3, 0, 0.5)
# 53.5 s: title
add(boom(3.2), 53.5, 0, 1.1)
add(brass(D2 * 2, 3.6), 53.5, -0.2, 0.5); add(brass(A2 * 2, 3.6), 53.5, 0.2, 0.4); add(brass(D4, 3.6), 53.5, 0, 0.3)
add(pad([D3, A3, n_(66), D4], 4.4), 53.5, 0, 0.5)

def reverb(x, seconds=2.2, mix=0.24):
    n = int(seconds * SR); t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-t * 3.2); ir = lowpass(ir, 4500); ir[: int(0.012 * SR)] = 0
    size = 1 << int(np.ceil(np.log2(len(x) + n)))
    wet = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)[: len(x)]
    return x + wet / (np.abs(wet).max() + 1e-9) * np.abs(x).max() * mix
L = reverb(L); R = reverb(R)
peak = max(np.abs(L).max(), np.abs(R).max()); L = np.tanh(L / peak * 1.7); R = np.tanh(R / peak * 1.7)
fade = np.ones(N); fo = int(1.4 * SR); fade[-fo:] = np.linspace(1, 0, fo); fi = int(0.02 * SR); fade[:fi] = np.linspace(0, 1, fi)
out = np.stack([L * fade, R * fade], 1); out = (out / np.abs(out).max() * 0.92 * 32767).astype(np.int16)
w = wave.open(sys.argv[1], 'wb'); w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(out.tobytes()); w.close()
print('ok', sys.argv[1], DUR, 's')
