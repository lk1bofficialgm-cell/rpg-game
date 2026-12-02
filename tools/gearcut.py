#!/usr/bin/env python3
"""Cuts painted gear into game props for src/gear.ts.

Each prop becomes: a colour-bled RGBA texture (public/models/gear/<name>.png), an optional emissive map
(<name>_e.png: the paint at quarter strength plus its glowing parts at full strength) and a traced outline
in gear.json, which gear.ts extrudes into a thin solid slab.

Two ways to run it (needs Pillow and numpy):

  The painted sheet of eight (short, long, great, staff, axe, star, round, kite). Rewrites gear.json, but keeps
  any props that were added one at a time:
      python3 tools/gearcut.py sheet art/gear/sheet.png public/models/gear

  One painting on a transparent background, added to (or replaced in) the existing gear.json. The weapon must
  stand upright with the pommel / butt at the bottom:
      python3 tools/gearcut.py add art/gear/scythe.png public/models/gear scythe --grip 0.3 --glow teal

  --grip  how far up the painting the (right) hand holds it, 0 = bottom, 1 = top
  --glow  ember | cold | teal : which painted parts shine by themselves
  --long  longest texture side in pixels (default 512)
"""
import sys, json, math, os, argparse
from PIL import Image, ImageFilter
import numpy as np

LONG = 512
LONGS = {'round': 384, 'kite': 384}
GRIPV = {'short': 0.2, 'long': 0.155, 'great': 0.165, 'staff': 0.3, 'axe': 0.2, 'star': 0.2, 'round': 0.5, 'kite': 0.56}
NAMES = ['short', 'long', 'great', 'staff', 'axe', 'star', 'round', 'kite']
GLOW = {'great': 'ember', 'staff': 'ember', 'star': 'cold'}


def islands(mask, need):
    """Bounding boxes of the big connected islands of a boolean mask (run-based union find)."""
    H, W = mask.shape
    lab = np.zeros((H, W), np.int32); parent = [0]
    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]; x = parent[x]
        return x
    prev = []
    for y in range(H):
        row = mask[y]; d = np.diff(np.concatenate(([0], row.view(np.int8), [0])))
        s = np.where(d == 1)[0]; e = np.where(d == -1)[0]; cur = []
        for a, b in zip(s, e):
            l = 0
            for (pa, pb, pl) in prev:
                if pa < b + 1 and pb > a - 1:
                    r = find(pl)
                    if l == 0: l = r
                    elif r != l: parent[r] = l
            if l == 0: parent.append(len(parent)); l = len(parent) - 1
            lab[y, a:b] = l; cur.append((a, b, l))
        prev = cur
    roots = np.array([find(i) for i in range(len(parent))]); lab = roots[lab]
    ids, cnt = np.unique(lab[lab > 0], return_counts=True)
    big = [i for i, c in zip(ids, cnt) if c > 4000]
    boxes = []
    for i in big:
        ys, xs = np.where(lab == i); boxes.append([xs.min(), ys.min(), xs.max() + 1, ys.max() + 1])
    print(len(boxes), 'islands')
    assert len(boxes) == need, boxes
    boxes.sort(key=lambda b: (0 if (b[1] + b[3]) / 2 < H / 2 else 1, b[0]))
    return boxes


def loops(m):
    """crack-follow all boundary loops of a boolean mask; returns list of point lists (pixel-corner coords)"""
    h, w = m.shape; p = np.zeros((h + 2, w + 2), bool); p[1:-1, 1:-1] = m
    nxt = {}
    # edge with foreground on its left side when walking; store start->end (may collide at saddle points: keep lists)
    def add(a, b): nxt.setdefault(a, []).append(b)
    ys, xs = np.where(p)
    for y, x in zip(ys, xs):
        if not p[y - 1, x]: add((x, y), (x + 1, y))        # top edge, walk +x
        if not p[y, x + 1]: add((x + 1, y), (x + 1, y + 1))  # right edge, walk +y
        if not p[y + 1, x]: add((x + 1, y + 1), (x, y + 1))  # bottom, walk -x
        if not p[y, x - 1]: add((x, y + 1), (x, y))        # left, walk -y
    out = []
    while nxt:
        s = next(iter(nxt)); cur = s; L = []; pd = None
        while True:
            L.append(cur); c = nxt[cur]
            if len(c) > 1 and pd is not None:   # saddle: turn so that loops stay separate (prefer the right turn)
                c.sort(key=lambda q: ((q[0] - cur[0]) * pd[1] - (q[1] - cur[1]) * pd[0]))
            n = c.pop(0)
            if not c: del nxt[cur]
            pd = (n[0] - cur[0], n[1] - cur[1]); cur = n
            if cur == s: break
        out.append([(x - 1, y - 1) for x, y in L])
    return out
def area(P): return 0.5 * sum(P[i][0] * P[(i + 1) % len(P)][1] - P[(i + 1) % len(P)][0] * P[i][1] for i in range(len(P)))
def dp(P, eps):
    P = np.array(P, float)
    # split closed loop at two far apart points
    i0 = 0; i1 = int(np.argmax(((P - P[0]) ** 2).sum(1)))
    def rec(a, b):
        seg = P[a:b + 1]
        if len(seg) < 3: return [a]
        d = seg[-1] - seg[0]; n = math.hypot(*d) or 1
        dist = np.abs((seg[:, 0] - seg[0, 0]) * d[1] - (seg[:, 1] - seg[0, 1]) * d[0]) / n
        k = int(np.argmax(dist))
        if dist[k] <= eps: return [a]
        return rec(a, a + k) + rec(a + k, b)
    sys.setrecursionlimit(10000)
    Q = np.concatenate([P, P[:1]])
    idx = rec(i0, i1) + rec(i1, len(Q) - 1)
    return [tuple(Q[i]) for i in idx]
def simplify(P, target):
    eps = 1.2
    while True:
        S = dp(P, eps)
        if len(S) <= target: return S
        eps *= 1.15


def cut(name, crop, OUT, gripv, long_side, glow, centre_grip=False, budget_pts=64):
    """One prop from its RGBA crop (float array). Writes the PNGs and returns its gear.json entry."""
    k = long_side / max(crop.shape[0], crop.shape[1])
    tw, th = max(8, round(crop.shape[1] * k)), max(8, round(crop.shape[0] * k))
    a = np.clip((crop[..., 3:4] - 110) / 110, 0, 1)          # hard-ish alpha, fringe removed
    pm = Image.fromarray((np.concatenate([crop[..., :3] * a, a * 255], 2)).astype(np.uint8), 'RGBA').resize((tw, th), Image.LANCZOS)
    pm = np.array(pm).astype(np.float32); al = pm[..., 3] / 255
    rgb = np.where(al[..., None] > 0.02, pm[..., :3] / np.maximum(al[..., None], 0.02), 0)
    m = al > 0.6
    mi = Image.fromarray((m * 255).astype(np.uint8))
    mi = mi.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MaxFilter(3))  # close then open: no hairs, no pinholes
    m = np.array(mi) > 127
    # ---- colour bleed outwards so texels just outside the outline carry rim colour
    col = rgb * m[..., None]; have = m.copy()
    for _ in range(40):
        if have.all(): break
        acc = np.zeros_like(col); n = np.zeros(have.shape, np.float32)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            acc += np.roll(col * have[..., None], (dy, dx), (0, 1)); n += np.roll(have, (dy, dx), (0, 1))
        new = (~have) & (n > 0)
        col[new] = acc[new] / n[new][:, None]; have |= new
    col[~have] = rgb[m].mean(0)
    out = np.concatenate([np.clip(col, 0, 255), (m * 255)[..., None]], 2).astype(np.uint8)
    Image.fromarray(out, 'RGBA').save(f'{OUT}/{name}.png', optimize=True)
    # ---- emissive map: the paint, dimmed (the hero's "lift"), plus the hot parts at full strength
    if glow:
        c = np.clip(col, 0, 255) / 255; r, g, b = c[..., 0], c[..., 1], c[..., 2]
        if glow == 'ember':
            hot = np.clip((r - 0.55) * 4, 0, 1) * np.clip((r - b * 1.9) * 3, 0, 1) * np.clip((r - g * 1.25) * 5, 0, 1)
            add = hot[..., None] * np.array([1.0, 0.42, 0.08])
        elif glow == 'teal':   # a cold pale-teal honed edge (the scythe): green and blue both well above red
            lum = c.mean(2); hot = np.clip((np.minimum(g, b) - r - 0.05) * 9, 0, 1) * np.clip((lum - 0.36) * 4, 0, 1)
            hot = hot * (np.array(mi.filter(ImageFilter.MaxFilter(3))) > 127)   # only on the prop itself: the bled margin must not glow into the small mip levels
            add = hot[..., None] * np.array([0.42, 0.95, 0.86]) * 0.85
        else:
            lum = c.mean(2); hot = np.clip((b - r - 0.02) * 9, 0, 1) * np.clip((lum - 0.42) * 3, 0, 1)
            add = hot[..., None] * np.array([0.35, 0.62, 1.0]) * 0.8
        e = np.clip(c * 0.25 + add * 1.0, 0, 1)   # paint at quarter strength (the material doubles it back), hot parts at full: they end up over-bright and bloom
        Image.fromarray((e * 255).astype(np.uint8), 'RGB').save(f'{OUT}/{name}_e.png', optimize=True)
        print(name, 'hot px', int((hot > 0.3).sum()))
        if name == 'great':   # a cold twin for the plain greatsword: the cracks gone to soot
            cold = np.clip(col, 0, 255); k2 = np.clip(hot * 1.6, 0, 1)[..., None]; cold = cold * (1 - k2) + np.array([30, 24, 22]) * k2
            Image.fromarray(np.concatenate([cold, (m * 255)[..., None]], 2).astype(np.uint8), 'RGBA').save(f'{OUT}/great_c.png', optimize=True)
    # ---- outline
    Ls = loops(m); Ls.sort(key=lambda L: -abs(area(L)))
    outer = Ls[0]; sgn = 1 if area(outer) > 0 else -1
    holes = [L for L in Ls[1:] if area(L) * sgn < -180]
    budget = budget_pts - 10 * len(holes)
    O = simplify(outer, budget); Hs = [simplify(h, 10) for h in holes]
    # rim colour: mean paint colour just inside the edge, darkened
    er = np.array(mi.filter(ImageFilter.MinFilter(7))) > 127
    rim = (rgb[m & ~er].mean(0) * 0.5).round().astype(int).tolist()
    # handle axis helper: column centre of mass per row (for placing the grip)
    rows = [float(np.where(m[y])[0].mean()) / tw if m[y].any() else -1 for y in range(th)]
    widths = [int(m[y].sum()) for y in range(th)]
    f = lambda P: [[round(x / tw, 4), round(1 - y / th, 4)] for x, y in P]
    gy = int((1 - gripv) * th); gu = 0.5 if centre_grip else rows[gy]
    print(name, (tw, th), 'pts', len(O), [len(h) for h in Hs], 'rim', rim, 'grip', round(gu, 4), gripv)
    return {'grip': [round(gu, 4), gripv], 'gw': round(widths[gy] / th, 4), 'w': tw, 'h': th, 'outline': f(O), 'holes': [f(h) for h in Hs], 'rim': rim, 'glow': bool(glow)}


def load_meta(OUT):
    p = f'{OUT}/gear.json'
    return json.load(open(p)) if os.path.exists(p) else {}
def save_meta(OUT, meta):
    json.dump(meta, open(f'{OUT}/gear.json', 'w'), separators=(',', ':'))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('mode', choices=['sheet', 'add'])
    ap.add_argument('src'); ap.add_argument('out'); ap.add_argument('name', nargs='?')
    ap.add_argument('--grip', type=float, default=0.2); ap.add_argument('--glow', choices=['ember', 'cold', 'teal'])
    ap.add_argument('--long', type=int, default=LONG); ap.add_argument('--points', type=int, default=64)
    o = ap.parse_args()
    A = np.array(Image.open(o.src).convert('RGBA')).astype(np.float32)
    mask = A[..., 3] >= 150
    H, W = mask.shape
    pad = 10
    old = load_meta(o.out)
    if o.mode == 'sheet':
        meta = {}
        for name, (x0, y0, x1, y1) in zip(NAMES, islands(mask, 8)):
            x0 = max(0, x0 - pad); y0 = max(0, y0 - pad); x1 = min(W, x1 + pad); y1 = min(H, y1 + pad)
            meta[name] = cut(name, A[y0:y1, x0:x1].copy(), o.out, GRIPV[name], LONGS.get(name, LONG), GLOW.get(name), name in ('round', 'kite'))
        for k, v in old.items():   # props added one at a time stay
            if k not in meta: meta[k] = v
    else:
        assert o.name, 'add needs a prop name'
        ys, xs = np.where(mask)
        x0 = max(0, xs.min() - pad); y0 = max(0, ys.min() - pad); x1 = min(W, xs.max() + 1 + pad); y1 = min(H, ys.max() + 1 + pad)
        crop = np.zeros((y1 - y0 + 2 * pad, x1 - x0 + 2 * pad, 4), np.float32)   # a clear margin all round, so the outline never touches the texture edge
        crop[pad:pad + y1 - y0, pad:pad + x1 - x0] = A[y0:y1, x0:x1]
        meta = dict(old)
        meta[o.name] = cut(o.name, crop, o.out, o.grip, o.long, o.glow, False, o.points)
    save_meta(o.out, meta)

if __name__ == '__main__':
    main()
