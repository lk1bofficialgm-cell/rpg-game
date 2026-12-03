# Textures and sounds for the Unity project, all made from scratch with numpy (no samples, no outside services).
# Run: python3 tools/unity_assets.py
import numpy as np, os, wave, struct, zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RES = os.path.join(ROOT, 'unity', 'Embervale', 'Assets', 'Embervale', 'Resources')
TEX = os.path.join(RES, 'Textures'); AUD = os.path.join(RES, 'Audio')
os.makedirs(TEX, exist_ok=True); os.makedirs(AUD, exist_ok=True)
rng = np.random.default_rng(11)


# ------------------------------------------------------------------ png writer (no PIL needed)
def save_png(path, img):
    img = np.clip(img, 0, 1)
    h, w, c = img.shape
    data = (img * 255 + 0.5).astype(np.uint8)
    raw = b''.join(b'\x00' + data[y].tobytes() for y in range(h))
    ctype = {1: 0, 3: 2, 4: 6}[c]
    def chunk(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, ctype, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b'')
    open(path, 'wb').write(png)
    print('wrote', os.path.relpath(path, ROOT))


# ------------------------------------------------------------------ tileable noise
def fbm(n, beta=2.0, lo=1.0, seed=None):
    """periodic (tileable) noise with a 1/f^beta spectrum, normalised to 0..1"""
    r = np.random.default_rng(seed)
    fx = np.fft.fftfreq(n)[:, None]; fy = np.fft.rfftfreq(n)[None, :]
    f = np.sqrt(fx ** 2 + fy ** 2) * n
    amp = np.where(f < lo, 0, 1 / np.maximum(f, 1) ** (beta / 2))
    spec = (r.standard_normal(amp.shape) + 1j * r.standard_normal(amp.shape)) * amp
    x = np.fft.irfft2(spec, s=(n, n))
    lo_, hi_ = np.percentile(x, (1, 99))
    return np.clip((x - lo_) / (hi_ - lo_), 0, 1)


def stretch(x, ax=0, k=6):
    """streaks: blur noise along one axis (periodic)"""
    out = np.zeros_like(x)
    for i in range(-k, k + 1): out += np.roll(x, i, axis=ax)
    return out / (2 * k + 1)


def normal_from_height(h, strength=4.0):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    nz = np.ones_like(h)
    l = np.sqrt(dx ** 2 + dy ** 2 + nz ** 2)
    return np.stack([(-dx / l) * 0.5 + 0.5, (dy / l) * 0.5 + 0.5, nz / l * 0.5 + 0.5], -1)


def tint(h, stops):
    """map 0..1 to a colour ramp: stops = [(t, (r,g,b)), ...]"""
    ts = np.array([s[0] for s in stops]); cs = np.array([s[1] for s in stops], float) / 255
    return np.stack([np.interp(h, ts, cs[:, i]) for i in range(3)], -1)


def voronoi_cracks(n, cells, seed):
    """tileable cell edges (for rock and dried earth)"""
    r = np.random.default_rng(seed)
    pts = r.random((cells, 2)) * n
    yy, xx = np.mgrid[0:n, 0:n].astype(float)
    d1 = np.full((n, n), 1e9); d2 = np.full((n, n), 1e9)
    for ox in (-n, 0, n):
        for oy in (-n, 0, n):
            for p in pts:
                d = np.hypot(xx - p[0] - ox, yy - p[1] - oy)
                closer = d < d1
                d2 = np.where(closer, d1, np.minimum(d2, d))
                d1 = np.where(closer, d, d1)
    e = d2 - d1
    return np.clip(e / (n / cells ** 0.5 * 0.25), 0, 1)


N = 1024

# grass: dry, dark olive with matted blades
base = fbm(N, 2.2, seed=1); fine = fbm(N, 0.5, seed=2); blades = stretch(fbm(N, 0.2, seed=3), 0, 4)
clump = fbm(N, 1.6, seed=15)
h = 0.3 * base + 0.2 * fine + 0.35 * blades + 0.15 * clump
col = tint(h, [(0, (34, 38, 20)), (0.45, (62, 66, 33)), (0.7, (88, 86, 46)), (1, (120, 108, 64))])
col *= (0.85 + 0.3 * fbm(N, 3.0, seed=4))[..., None]
save_png(os.path.join(TEX, 'grass.png'), col); save_png(os.path.join(TEX, 'grass_n.png'), normal_from_height(h, 3))

# dirt path: packed earth with pebbles
base = fbm(N, 2.4, seed=5); fine = fbm(N, 0.4, seed=6)
peb = np.clip((fbm(N, 1.1, seed=7) - 0.62) * 6, 0, 1) * (0.6 + 0.4 * fbm(N, 0.4, seed=8))
h = 0.55 * base + 0.25 * fine + 0.45 * peb
col = tint(h, [(0, (40, 30, 22)), (0.4, (74, 58, 42)), (0.7, (102, 84, 62)), (1, (140, 124, 104))])
save_png(os.path.join(TEX, 'dirt.png'), col); save_png(os.path.join(TEX, 'dirt_n.png'), normal_from_height(h, 5))

# rock: layered stone with cracks
base = fbm(N, 2.6, seed=9); strata = stretch(fbm(N, 1.4, seed=10), 1, 14)
cr = voronoi_cracks(256, 22, 3); cr = np.kron(cr, np.ones((4, 4)))
h = 0.4 * base + 0.35 * strata + 0.35 * cr
col = tint(h, [(0, (34, 32, 31)), (0.35, (66, 63, 60)), (0.7, (98, 94, 88)), (1, (138, 132, 122))])
col *= (0.8 + 0.4 * fbm(N, 2.0, seed=11))[..., None]
save_png(os.path.join(TEX, 'rock.png'), col); save_png(os.path.join(TEX, 'rock_n.png'), normal_from_height(h, 7))

# ash: burnt ground near the boss arena
base = fbm(N, 2.0, seed=12); fine = fbm(N, 0.7, seed=13)
cr = voronoi_cracks(256, 40, 5); cr = np.kron(cr, np.ones((4, 4)))
h = 0.5 * base + 0.2 * fine + 0.3 * cr
col = tint(h, [(0, (18, 16, 15)), (0.4, (40, 36, 33)), (0.75, (64, 58, 52)), (1, (96, 86, 76))])
emb = (cr < 0.08) * (fbm(N, 2.5, seed=14) > 0.6)
col = np.where(emb[..., None], np.array([0.55, 0.18, 0.05]) * (0.6 + 0.4 * fine[..., None]), col)
save_png(os.path.join(TEX, 'ash.png'), col); save_png(os.path.join(TEX, 'ash_n.png'), normal_from_height(h, 5))

# grass blades for terrain detail (alpha cut-out)
G = 256
img = np.zeros((G, G, 4))
yy, xx = np.mgrid[0:G, 0:G] / G
for i in range(70):
    x0 = rng.uniform(0.08, 0.92); lean = rng.uniform(-0.25, 0.25); hgt = rng.uniform(0.45, 0.98); w = rng.uniform(0.008, 0.02)
    t = np.clip((1 - yy) / hgt, 0, 1)  # 0 at root .. 1 at tip (image y grows down)
    cx = x0 + lean * t ** 1.6
    mask = (np.abs(xx - cx) < w * (1 - t) + 0.002) & ((1 - yy) < hgt)
    shade = 0.45 + 0.55 * t
    c = np.array([0.30, 0.31, 0.15]) * rng.uniform(0.8, 1.2) + np.array([0.18, 0.12, 0.04]) * t[..., None]
    img[mask, :3] = (c * shade[..., None])[mask]
    img[mask, 3] = 1
save_png(os.path.join(TEX, 'grass_blades.png'), img)

# tree atlas: bark on the left 70%, needles on the right 30%
B = 1024
bark_h = 0.5 * stretch(fbm(B, 1.2, seed=20), 0, 18) + 0.3 * fbm(B, 2.0, seed=21) + 0.2 * fbm(B, 0.6, seed=22)
bark = tint(bark_h, [(0, (22, 18, 15)), (0.5, (52, 44, 37)), (1, (92, 82, 70))])
need = tint(fbm(B, 0.9, seed=23), [(0, (10, 20, 16)), (0.5, (22, 38, 28)), (1, (44, 60, 40))])
atlas = bark.copy(); atlas[:, int(B * 0.72):] = need[:, int(B * 0.72):]
save_png(os.path.join(TEX, 'tree_atlas.png'), atlas)
save_png(os.path.join(TEX, 'tree_atlas_n.png'), normal_from_height(np.where(np.arange(B)[None, :] < B * 0.72, bark_h, 0.5), 6))

# fog wall: soft drifting noise with alpha
F = 512
f = fbm(F, 2.4, seed=30) * 0.6 + stretch(fbm(F, 1.5, seed=31), 0, 20) * 0.4
fog = np.dstack([np.full((F, F), 0.95), np.full((F, F), 0.9), np.full((F, F), 0.8), np.clip((f - 0.25) * 1.6, 0, 1)])
save_png(os.path.join(TEX, 'fog_wall.png'), fog)

# soft glow (particles) and smoke puff
S = 128
yy, xx = np.mgrid[0:S, 0:S] / (S - 1) * 2 - 1
r = np.sqrt(xx ** 2 + yy ** 2)
glow = np.clip(1 - r, 0, 1) ** 2.2
save_png(os.path.join(TEX, 'glow.png'), np.dstack([np.ones((S, S)), np.ones((S, S)), np.ones((S, S)), glow]))
sm = fbm(S, 2.0, seed=40)
puff = np.clip(1 - r, 0, 1) ** 1.5 * (0.5 + 0.7 * sm)
save_png(os.path.join(TEX, 'smoke.png'), np.dstack([np.ones((S, S)), np.ones((S, S)), np.ones((S, S)), np.clip(puff, 0, 1)]))
# slash trail: a bright arc fading at both ends
T = 256
u = np.linspace(0, 1, T)[None, :]; v = np.linspace(0, 1, 64)[:, None]
trail = np.sin(u * np.pi) ** 0.6 * np.exp(-((v - 0.5) / 0.22) ** 2)
save_png(os.path.join(TEX, 'slash.png'), np.dstack([np.ones_like(trail), np.ones_like(trail) * 0.92, np.ones_like(trail) * 0.8, trail]))


# ------------------------------------------------------------------ audio
SR = 44100


def save_wav(name, x, stereo=None):
    path = os.path.join(AUD, name + '.wav')
    if stereo is not None:
        L, R = x, stereo
        peak = max(np.abs(L).max(), np.abs(R).max()) + 1e-9
        d = (np.stack([L, R], 1) / peak * 0.9 * 32767).astype(np.int16); ch = 2
    else:
        d = (x / (np.abs(x).max() + 1e-9) * 0.9 * 32767).astype(np.int16); ch = 1
    w = wave.open(path, 'wb'); w.setnchannels(ch); w.setsampwidth(2); w.setframerate(SR); w.writeframes(d.tobytes()); w.close()
    print('wrote', os.path.relpath(path, ROOT))


def t_(d): return np.arange(int(d * SR)) / SR
def env(n, a, d, curve=4.0):
    e = np.ones(n); na = max(1, int(a * SR)); e[:na] = np.linspace(0, 1, na)
    return e * np.exp(-np.linspace(0, curve, n)) if d else e
def lp(x, cut):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(X / (1 + (f / cut) ** 4), len(x))
def bp(x, lo, hi):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR)
    return np.fft.irfft(X * ((f > lo) & (f < hi)), len(x))
def noise(d): return rng.standard_normal(int(d * SR))


# sword swing: a band-passed noise sweep
t = t_(0.38); n = noise(0.38)
sw = np.zeros_like(n)
for i, (lo, hi) in enumerate([(600, 1400), (900, 2200), (1400, 3400), (1000, 2600)]):
    seg = slice(i * len(n) // 4, (i + 1) * len(n) // 4)
    sw[seg] = bp(n, lo, hi)[seg]
sw *= np.sin(np.linspace(0, np.pi, len(sw))) ** 1.5
save_wav('swing', sw)

# heavy swing: lower, longer
n = noise(0.6); sw = lp(n, 900) * np.sin(np.linspace(0, np.pi, len(n))) ** 2
save_wav('swing_heavy', sw)

# hit on flesh: thump + crunch
t = t_(0.32)
thump = np.sin(2 * np.pi * (90 * t + 40 * np.exp(-t * 30))) * np.exp(-t * 18)
crunch = bp(noise(0.32), 300, 2500) * np.exp(-t * 26)
save_wav('hit', thump * 1.0 + crunch * 0.7)

# block / armour: metallic clang
t = t_(0.9)
clang = sum(np.sin(2 * np.pi * f * t) * np.exp(-t * d) / (k + 1) for k, (f, d) in enumerate([(523, 5), (1187, 7), (1913, 9), (2741, 12), (3517, 14)]))
clang += bp(noise(0.9), 2000, 7000) * np.exp(-t * 40) * 0.6
save_wav('block', clang)

# roll: cloth and armour rustle
n = noise(0.45); r = bp(n, 200, 1800) * np.sin(np.linspace(0, np.pi, len(n))) * (1 + 0.5 * np.sin(np.linspace(0, 40, len(n))))
save_wav('roll', r)

# footstep on dirt
t = t_(0.18); fs = lp(noise(0.18), 700) * np.exp(-t * 30) + np.sin(2 * np.pi * 70 * t) * np.exp(-t * 40) * 0.5
save_wav('step', fs)

# flask: a glassy rising shimmer
t = t_(1.2)
fl = sum(np.sin(2 * np.pi * f * t * (1 + 0.15 * t)) * np.exp(-t * 2.5) for f in (660, 990, 1320, 1760)) * np.minimum(1, t * 20)
save_wav('heal', fl)

# shrine rest: low swell and bells
t = t_(3.0)
sh = np.sin(2 * np.pi * 110 * t) * np.sin(np.pi * t / 3.0) ** 2 * 0.6
for k, f in enumerate((880, 1318, 1760)):
    tt = np.maximum(0, t - 0.3 * k)
    sh += np.sin(2 * np.pi * f * tt) * np.exp(-tt * 1.6) * (tt > 0) * 0.4
save_wav('rest', sh)

# ember pickup: bright sparkle
t = t_(0.7); ep = sum(np.sin(2 * np.pi * f * t) * np.exp(-t * (6 + k * 2)) for k, f in enumerate((1568, 2093, 2637))) * np.minimum(1, t * 50)
save_wav('pickup', ep)

# enemy death: a hollow groan falling away
t = t_(1.3)
gr = np.sin(2 * np.pi * (140 - 70 * t) * t + 3 * np.sin(2 * np.pi * 5 * t)) * np.exp(-t * 2.2)
gr += lp(noise(1.3), 400) * np.exp(-t * 3) * 0.6
save_wav('enemy_die', gr)

# boss roar: layered growl
t = t_(2.4)
ro = np.zeros_like(t)
for f in (55, 82, 110, 164):
    ro += np.sin(2 * np.pi * f * t + 6 * np.sin(2 * np.pi * 17 * t)) / (f / 55)
ro *= np.sin(np.pi * np.minimum(1, t / 2.4)) ** 0.7
ro += lp(noise(2.4), 1200) * np.sin(np.pi * t / 2.4) * 0.8
save_wav('roar', ro)

# player death: a deep toll
t = t_(4.0)
toll = sum(np.sin(2 * np.pi * f * t) * np.exp(-t * d) for f, d in ((73.4, 0.6), (146.8, 0.9), (220, 1.2), (293.6, 1.6), (369, 2.2)))
save_wav('death', toll)

# fog gate
t = t_(1.8); fg = lp(noise(1.8), 600) * np.sin(np.pi * t / 1.8) ** 2 + np.sin(2 * np.pi * 220 * t) * np.sin(np.pi * t / 1.8) ** 3 * 0.3
save_wav('fog', fg)

# heavy impact (boss slam)
t = t_(1.6)
im = np.sin(2 * np.pi * (45 * t + 60 * np.exp(-t * 12) / 12)) * np.exp(-t * 3) + lp(noise(1.6), 500) * np.exp(-t * 5)
save_wav('slam', im)


# ------------------------------------------------------------------ music: two loops (ambient valley, boss)
def note(n): return 440.0 * 2 ** ((n - 69) / 12)


def pad(freqs, d, bright=1200):
    t = t_(d); x = np.zeros_like(t)
    for f in freqs:
        for det in (-0.004, 0.0, 0.004):
            ph = 2 * np.pi * f * (1 + det) * t
            x += sum(np.sin(k * ph) / k for k in range(1, 9))
    x = lp(x, bright)
    a = np.minimum(1, t / (d * 0.35)); r = np.minimum(1, (d - t) / (d * 0.35))
    return x * a * r


def place(buf, sig, t0, g=1.0):
    i = int(t0 * SR); s = sig[: len(buf) - i] * g; buf[i:i + len(s)] += s


def reverb(x, sec=3.0, mix=0.35):
    n = int(sec * SR); tt = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-tt * 2.4); ir = lp(ir, 4000)
    size = 1 << int(np.ceil(np.log2(len(x) + n)))
    wet = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(ir, size), size)
    # wrap the tail onto the start so the loop is seamless
    out = x.copy(); w = wet[: len(x)].copy(); w[: len(wet) - len(x)] += wet[len(x):len(wet)][: len(x)]
    return out + w / (np.abs(w).max() + 1e-9) * np.abs(x).max() * mix


# valley: slow, sparse, D minor, 64 s
D = 64.0; L = np.zeros(int(D * SR)); R = np.zeros(int(D * SR))
prog = [(38, [50, 53, 57]), (34, [46, 50, 53]), (41, [48, 53, 57]), (36, [48, 52, 55])]
for i in range(8):
    root, ch = prog[i % 4]; t0 = i * 8.0
    p = pad([note(c) for c in ch], 9.0, 900)
    place(L, p, t0, 0.22); place(R, p, t0, 0.22)
    b = pad([note(root)], 9.0, 300); place(L, b, t0, 0.3); place(R, b, t0, 0.3)
    for k in range(3):
        if rng.random() < 0.7:
            m = ch[rng.integers(0, 3)] + 24; tt = t_(2.5)
            bell = sum(np.sin(2 * np.pi * note(m) * h * tt) / h ** 1.4 for h in (1, 2.76, 5.4)) * np.exp(-tt * 1.8)
            place(L if k % 2 else R, bell, t0 + 1.5 + k * 2.2, 0.12)
wind = lp(noise(D), 500) * (0.5 + 0.5 * np.sin(np.linspace(0, 6 * np.pi, int(D * SR))))
L += wind * 0.04; R += np.roll(wind, SR) * 0.04
save_wav('music_valley', reverb(L), reverb(R))

# boss: driving drums and brass stabs, 120 bpm, 32 s
D = 32.0; L = np.zeros(int(D * SR)); R = np.zeros(int(D * SR))
beat = 0.5
for i in range(int(D / beat)):
    t0 = i * beat; tt = t_(0.6)
    strong = i % 4 in (0, 3) or i % 8 == 6
    drum = np.sin(2 * np.pi * (60 if strong else 95) * tt * (1 + np.exp(-tt * 20))) * np.exp(-tt * (6 if strong else 12))
    place(L, drum, t0, 0.9 if strong else 0.4); place(R, drum, t0, 0.9 if strong else 0.4)
    hh = bp(noise(0.08), 5000, 12000) * np.exp(-t_(0.08) * 50)
    place(L, hh, t0 + beat / 2, 0.15); place(R, hh, t0 + beat / 2, 0.12)
bprog = [(38, [50, 53, 57]), (34, [46, 50, 53]), (36, [48, 52, 55]), (37, [49, 52, 57])]
for i in range(8):
    root, ch = bprog[i % 4]; t0 = i * 4.0
    p = pad([note(c) for c in ch], 4.4, 2200); place(L, p, t0, 0.25); place(R, p, t0, 0.25)
    b = pad([note(root), note(root - 12)], 4.4, 500); place(L, b, t0, 0.45); place(R, b, t0, 0.45)
    for s in (0, 1.5, 2.0):
        st = pad([note(c + 12) for c in ch], 0.45, 3000) * np.exp(-t_(0.45) * 4)
        place(L, st, t0 + s, 0.35); place(R, st, t0 + s, 0.35)
save_wav('music_boss', reverb(L, 2.0, 0.25), reverb(R, 2.0, 0.25))
