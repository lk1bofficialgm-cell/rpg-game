# Layered pixel-art hero ("paper doll"): every layer is a sheet with the same grid, so gear can be
# swapped freely. Grid: 9 columns (idle x2, walk x4, attack x3) by 4 rows (down, left, right, up), 48x48 px.
import json, os, sys
from PIL import Image
FW = FH = 48
COLS = [('idle', 0), ('idle', 1), ('walk', 0), ('walk', 1), ('walk', 2), ('walk', 3), ('attack', 0), ('attack', 1), ('attack', 2)]
DIRS = ['down', 'left', 'right', 'up']
def hexc(h, a=255): h = h.lstrip('#'); return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)
def ramp(light, mid, dark, line): return dict(l=hexc(light), m=hexc(mid), d=hexc(dark), o=hexc(line))
SKIN = ramp('#ffd9b3', '#f0b98a', '#c98a5e', '#6b3d2a')
PAL = {
  'hair': {'silver': ramp('#ffffff', '#cfd6e6', '#8f9ab8', '#454c6b'), 'black': ramp('#5b5f7a', '#33364a', '#1d1f2e', '#0e0f18'), 'red': ramp('#ff8a5c', '#d9482f', '#96281f', '#4f1310'), 'gold': ramp('#fff1a8', '#f2c14e', '#b8862b', '#5e4212')},
  'tunic': dict(top=ramp('#7fb0ff', '#4f7fd6', '#31529c', '#18284f'), leg=ramp('#b08a5e', '#8a6740', '#5f4428', '#2f2012'), boot=ramp('#8a6a4a', '#6b4c30', '#45301c', '#22160c'), trim=hexc('#ffe08a')),
  'leather': dict(top=ramp('#d39a5c', '#a8713a', '#754b24', '#3a2410'), leg=ramp('#8c7a66', '#665645', '#43382c', '#221c15'), boot=ramp('#7a5232', '#573820', '#372212', '#1c1008'), trim=hexc('#e8c77a')),
  'plate': dict(top=ramp('#f4f8ff', '#b4c0d6', '#74819c', '#2f384c'), leg=ramp('#dfe6f2', '#9aa7bf', '#647089', '#2f384c'), boot=ramp('#c8d1e0', '#8d99b0', '#5b6680', '#2a3142'), trim=hexc('#6fb6ff')),
  'royal': dict(top=ramp('#ffffff', '#e6e9f2', '#a9b1c7', '#3d4257'), leg=ramp('#fff3c4', '#f2c84b', '#b98a22', '#5c4310'), boot=ramp('#ffe89a', '#e0aa2e', '#9c6f14', '#4d360a'), trim=hexc('#ff4d4d')),
  'robe': dict(top=ramp('#b79bff', '#7a56d6', '#4c3299', '#22154d'), leg=ramp('#9a7cf0', '#6442bd', '#3e2885', '#22154d'), boot=ramp('#6b4c30', '#4a3320', '#2e1f12', '#170f08'), trim=hexc('#ffd76a')),
  'metal': ramp('#ffffff', '#c3cde0', '#7d8aa6', '#333b50'), 'gold': ramp('#fff3b0', '#f5c542', '#b5851f', '#5a400c'), 'wood': ramp('#c99a62', '#9b6d3c', '#6a4622', '#33200e'),
  'leatherhat': ramp('#d39a5c', '#a8713a', '#754b24', '#3a2410'), 'wizard': ramp('#b79bff', '#7a56d6', '#4c3299', '#22154d'),
  'cape': {'red': ramp('#ff6b5c', '#d6332f', '#8f1c22', '#470c12'), 'blue': ramp('#6fa8ff', '#3b6fd6', '#234596', '#10224d')},
}
class Frame:
    def __init__(s): s.p = {}
    def put(s, x, y, c):
        if 0 <= x < FW and 0 <= y < FH: s.p[(int(x), int(y))] = c
    def box(s, x0, y0, x1, y1, r, shade=True):
        for y in range(int(y0), int(y1) + 1):
            for x in range(int(x0), int(x1) + 1):
                c = r['m']
                if shade and (x1 - x0) >= 2 and (y1 - y0) >= 2:
                    if x == x1 or y == y1: c = r['d']
                    elif x == x0 or y == y0: c = r['l']
                s.put(x, y, c)
    def rows(s, x0, y0, widths, r, center=None):  # a shape given as (inset_left, inset_right) per row inside width w
        w, ins = widths
        for j, (a, b) in enumerate(ins):
            for x in range(x0 + a, x0 + w - b):
                c = r['m']
                if x >= x0 + w - b - 2: c = r['d']
                elif x <= x0 + a + 1 and j < len(ins) - 2: c = r['l']
                if j == len(ins) - 1: c = r['d']
                s.put(x, y0 + j, c)
    def line(s, x0, y0, x1, y1, c):
        n = int(max(abs(x1 - x0), abs(y1 - y0))) or 1
        for i in range(n + 1): s.put(round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n), c)
    def outline(s, c):
        solid = [k for k, v in s.p.items() if v[3] == 255]
        for (x, y) in solid:
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                k = (x + dx, y + dy)
                if k not in s.p and 0 <= k[0] < FW and 0 <= k[1] < FH: s.p[k] = c
    def image(s, flip=False):
        im = Image.new('RGBA', (FW, FH), (0, 0, 0, 0))
        for (x, y), c in s.p.items(): im.putpixel((FW - 1 - x if flip else x, y), c)
        return im

# ------------------------------------------------------------------ the pose of every frame
def pose(d, anim, i):
    P = dict(d=d, anim=anim, i=i, b=0, la=0, lb=0, sa=0, sb=0, slash=None)
    if anim == 'idle': P['b'] = i
    if anim == 'walk':
        P['la'], P['lb'], P['sa'], P['sb'], P['b'] = [(0, -2, -1, 1, 0), (0, 0, 0, 0, 1), (-2, 0, 1, -1, 0), (0, 0, 0, 0, 1)][i]
    if anim == 'attack': P['b'] = (0, 1, 1)[i]
    b = P['b']
    if d in ('down', 'up'):
        P['head'] = (17, 13 + b); P['torso'] = (19, 25 + b, 28, 33)
        P['armA'] = (16, 25 + b + P['sa'], 18, 31 + b + P['sa']); P['armB'] = (29, 25 + b + P['sb'], 31, 31 + b + P['sb'])
        P['legA'] = (20, 34, 23, 40 + P['la']); P['legB'] = (25, 34, 28, 40 + P['lb'])
        w = 'A' if d == 'down' else 'B'; sgn = -1 if d == 'down' else 1
        arm = P['arm' + w]
        hand = (arm[0] + 1, arm[3] + 2)
        P['weapon'] = (hand[0], hand[1] - 1, 0.28 * sgn, -1)
        if anim == 'attack':
            x0 = 15 if d == 'down' else 30
            if i == 0: P['arm' + w] = (x0, 19, x0 + 2, 26); hand = (x0 + 1, 17); P['weapon'] = (hand[0], hand[1], 0.25 * sgn, -1)
            if i == 1:
                P['arm' + w] = (x0 - (1 if d == 'down' else -1), 27, x0 + 2 - (1 if d == 'down' else -1), 32); hand = (x0 + sgn, 34)
                P['weapon'] = (hand[0], hand[1], 0.75 * sgn, 0.75) if d == 'down' else (hand[0], 26, 0.8, -0.7)
                P['slash'] = (24 + 9 * sgn, 36, sgn, 1) if d == 'down' else (24 + 10 * sgn, 22, sgn, -1)
            if i == 2: P['arm' + w] = (x0, 26, x0 + 2, 32); hand = (x0 + 1, 34); P['weapon'] = (hand[0], hand[1], 0.35 * sgn, 1) if d == 'down' else (hand[0], hand[1] - 1, 0.5, -0.9)
        P['hand' + w] = hand
        o = 'B' if w == 'A' else 'A'; oa = P['arm' + o]; P['hand' + o] = (oa[0] + 1, oa[3] + 2)
        P['shield'] = (27, 26 + b + P['sb']) if d == 'down' else (13, 26 + b + P['sa'])
    else:  # left (right is this mirrored)
        na = {'walk': (1, 0, -1, 0)[i]}.get(anim, 0); ln = {'walk': (-2, 0, 2, 0)[i]}.get(anim, 0)
        P['head'] = (17, 13 + b); P['torso'] = (20, 25 + b, 27, 33)
        P['near'] = (22 + na, 25 + b, 24 + na, 31 + b); hand = (23 + na, 33 + b)
        P['legN'] = (22 + ln, 34, 25 + ln, 40 - (1 if ln else 0)); P['legF'] = (22 - ln, 34, 25 - ln, 40 - (1 if ln else 0))
        P['weapon'] = (hand[0] - 1, hand[1] - 1, -0.9, -0.62)
        if anim == 'attack':
            if i == 0: P['near'] = (25, 19, 27, 26); hand = (26, 17); P['weapon'] = (26, 17, 0.5, -1)
            if i == 1: P['near'] = (15, 26, 22, 28); hand = (14, 27); P['weapon'] = (13, 27, -1, -0.08); P['slash'] = (12, 27, -1, 0)
            if i == 2: P['near'] = (19, 26, 21, 32); hand = (20, 34); P['weapon'] = (19, 34, -0.75, 0.7)
        P['handN'] = hand; P['shield'] = (14, 25 + b)
    return P

HEAD_FRONT = (14, [(3, 3), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (1, 1), (2, 2), (4, 4)])
HEAD_SIDE = (13, [(3, 3), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 1), (1, 2), (3, 4)])
def hands(f, P, r):
    for k in ('handA', 'handB', 'handN'):
        if k in P: f.box(P[k][0] - 1, P[k][1] - 1, P[k][0] + 1, P[k][1], r, shade=False)

def L_body(P):
    f = Frame(); d = P['d']
    if d in ('down', 'up'):
        for k in ('legA', 'legB'): f.box(*P[k], SKIN)
        f.box(*P['torso'], SKIN); f.box(*P['armA'], SKIN); f.box(*P['armB'], SKIN); hands(f, P, SKIN)
        t = P['torso']; f.box(t[0], t[3] - 1, t[2], t[3] + 1, ramp('#f4f4f4', '#d9dbe3', '#a9adba', '#55596b'))  # shorts
        hx, hy = P['head']; f.rows(hx, hy, HEAD_FRONT, SKIN)
        if d == 'down':
            for ex in (hx + 3, hx + 9):
                for yy in range(3): f.put(ex, hy + 6 + yy, hexc('#2b2f52')); f.put(ex + 1, hy + 6 + yy, hexc('#2b2f52'))
                f.put(ex, hy + 6, hexc('#ffffff')); f.put(ex + 1, hy + 8, hexc('#5c7fd6'))
            f.put(hx + 6, hy + 10, SKIN['d']); f.put(hx + 7, hy + 10, SKIN['d']); f.put(hx + 2, hy + 9, hexc('#f7a6a0')); f.put(hx + 11, hy + 9, hexc('#f7a6a0'))
    else:
        dk = dict(SKIN, l=SKIN['m'], m=SKIN['d'])
        f.box(*P['legF'], dk); f.box(*P['legN'], SKIN); f.box(*P['torso'], SKIN)
        t = P['torso']; f.box(t[0], t[3] - 1, t[2], t[3] + 1, ramp('#f4f4f4', '#d9dbe3', '#a9adba', '#55596b'))
        f.box(*P['near'], SKIN); hands(f, P, SKIN)
        hx, hy = P['head']; f.rows(hx, hy, HEAD_SIDE, SKIN)
        for yy in range(3): f.put(hx + 2, hy + 6 + yy, hexc('#2b2f52')); f.put(hx + 3, hy + 6 + yy, hexc('#2b2f52'))
        f.put(hx + 2, hy + 6, hexc('#ffffff')); f.put(hx + 3, hy + 10, SKIN['d']); f.put(hx + 8, hy + 7, SKIN['d']); f.put(hx + 5, hy + 9, hexc('#f7a6a0'))
    f.outline(SKIN['o'])
    for x in range(17, 31):  # soft ground shadow
        for y in (43, 44):
            if (x, y) not in f.p and not (y == 44 and x in (17, 18, 29, 30)): f.put(x, y, (20, 16, 30, 70))
    return f

def L_hair(P, col):
    f = Frame(); r = PAL['hair'][col]; d = P['d']; hx, hy = P['head']
    if d == 'down':
        f.rows(hx - 1, hy - 3, (16, [(6, 5), (3, 3), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0)]), r)
        for x, n in ((hx, 5), (hx + 1, 3), (hx + 2, 1), (hx + 4, 2), (hx + 5, 1), (hx + 6, 2), (hx + 8, 1), (hx + 9, 2), (hx + 11, 1), (hx + 12, 3), (hx + 13, 5)):
            for j in range(n): f.put(x, hy + 4 + j, r['m'] if x not in (hx + 13, hx + 12) else r['d'])
        for x, y in ((hx + 2, hy - 4), (hx + 3, hy - 5), (hx + 6, hy - 4), (hx + 10, hy - 4), (hx + 11, hy - 5)): f.put(x, y, r['l'])
        for x in range(hx + 3, hx + 8): f.put(x, hy - 1, r['l'])
    elif d == 'up':
        f.rows(hx - 1, hy - 3, (16, [(6, 5), (3, 3), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (1, 1), (2, 2), (3, 4)]), r)
        for x, y in ((hx + 2, hy - 4), (hx + 3, hy - 5), (hx + 6, hy - 4), (hx + 10, hy - 4), (hx + 11, hy - 5), (hx + 3, hy + 11), (hx + 8, hy + 11)): f.put(x, y, r['m'])
        for y in range(hy + 1, hy + 8): f.put(hx + 4, y, r['l']); f.put(hx + 9, y, r['d'])
    else:
        f.rows(hx - 1, hy - 3, (15, [(5, 5), (3, 2), (2, 1), (1, 0), (0, 0), (0, 0), (0, 0)]), r)
        for y in range(hy + 4, hy + 10):
            for x in range(hx + 7 + (1 if y > hy + 7 else 0), hx + 14): f.put(x, y, r['d'] if x >= hx + 12 else r['m'])
        for x, n in ((hx, 1), (hx + 1, 2), (hx + 3, 1), (hx + 4, 2), (hx + 6, 3)):
            for j in range(n): f.put(x, hy + 4 + j, r['m'])
        for x, y in ((hx + 3, hy - 4), (hx + 4, hy - 5), (hx + 8, hy - 4), (hx + 12, hy - 4), (hx + 14, hy + 2), (hx + 14, hy + 5)): f.put(x, y, r['m'])
        for x in range(hx + 3, hx + 8): f.put(x, hy - 1, r['l'])
    f.outline(r['o']); return f

def L_outfit(P, kind):
    f = Frame(); o = PAL[kind]; top, leg, boot, trim = o['top'], o['leg'], o['boot'], o['trim']; d = P['d']; t = P['torso']
    def legs(keys, dark=None):
        for k in keys:
            x0, y0, x1, y1 = P[k]; r = leg if k != dark else dict(leg, l=leg['m'], m=leg['d'])
            f.box(x0, y0, x1, y1 - 2, r); f.box(x0 - (1 if d == 'left' else 0), y1 - 1, x1, y1 + 2, boot)
    if d in ('down', 'up'):
        if kind != 'robe': legs(('legA', 'legB'))
        else:
            sway = (P['la'] - P['lb']) // 2
            for j, y in enumerate(range(34, 42)):
                w = 5 + j // 2; f.box(24 - w + sway * (j // 4), y, 23 + w + sway * (j // 4), y, leg, shade=False)
            for x in range(18, 30, 2): f.put(x + sway, 41, trim)
            for k in ('legA', 'legB'): f.box(P[k][0], 42, P[k][2], 42, boot, shade=False)
        f.box(*t, top)
        for k in ('armA', 'armB'):
            a = P[k]; f.box(a[0], a[1], a[2], a[3] - (0 if kind in ('plate', 'royal', 'robe') else 3), top)
        if kind in ('plate', 'royal'):
            f.box(t[0] - 4, t[1] - 1, t[0] - 1, t[1] + 2, top); f.box(t[2] + 1, t[1] - 1, t[2] + 4, t[1] + 2, top)  # pauldrons
            f.box(t[0] + 1, t[3] - 1, t[2] - 1, t[3], PAL['gold'] if kind == 'royal' else PAL['wood'], shade=False)       # belt
            if d == 'down': f.put(24, t[1] + 3, trim); f.put(23, t[1] + 3, trim); f.put(24, t[1] + 4, trim); f.put(23, t[1] + 2, trim); f.put(24, t[1] + 2, trim)
        elif kind == 'robe':
            for y in range(t[1], t[3] + 1): f.put(23, y, trim); f.put(24, y, trim)
        else:
            f.box(t[0], t[3] - 1, t[2], t[3], PAL['wood'], shade=False)
            if d == 'down': f.put(23, t[3] - 1, trim); f.put(24, t[3] - 1, trim); f.put(23, t[1], top['l']); f.put(24, t[1], top['l']); f.put(23, t[1] + 1, SKIN['m']); f.put(24, t[1] + 1, SKIN['m'])
    else:
        if kind != 'robe': legs(('legF', 'legN'), dark='legF')
        else:
            for j, y in enumerate(range(34, 42)): f.box(21 - j // 3, y, 27 + j // 3, y, leg, shade=False)
            f.box(P['legN'][0] - 1, 42, P['legN'][2], 42, boot, shade=False)
        f.box(*t, top)
        a = P['near']
        if a[2] - a[0] > 3: f.box(a[0] + (0 if kind in ('plate', 'royal', 'robe') else 3), a[1], a[2], a[3], top)
        else: f.box(a[0], a[1], a[2], a[3] - (0 if kind in ('plate', 'royal', 'robe') else 3), top)
        if kind in ('plate', 'royal'): f.box(21, t[1] - 1, 26, t[1] + 2, top); f.box(t[0], t[3] - 1, t[2], t[3], PAL['gold'] if kind == 'royal' else PAL['wood'], shade=False)
        elif kind != 'robe': f.box(t[0], t[3] - 1, t[2], t[3], PAL['wood'], shade=False)
    f.outline(top['o']); return f

def L_helm(P, kind):
    f = Frame(); d = P['d']; hx, hy = P['head']; side = d == 'left'; w = 13 if side else 14
    if kind == 'cap':
        r = PAL['leatherhat']; f.rows(hx - 1, hy - 3, (w + 2, [(5, 5), (3, 3), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0)]), r)
        f.box(hx - 1, hy + 3, hx + w, hy + 4, dict(r, m=r['d'], l=r['d']), shade=False)
        if d != 'up': f.box(hx - 2 if side else hx + 3, hy + 4, hx + 3 if side else hx + 10, hy + 4, r, shade=False)
    if kind == 'helm':
        r = PAL['metal']; f.rows(hx - 1, hy - 2, (w + 2, [(4, 4), (2, 2), (1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (1, 1), (2, 2)]), r)
        if d == 'down':
            for x in range(hx + 2, hx + 12): f.put(x, hy + 6, hexc('#1c2030')); f.put(x, hy + 7, hexc('#1c2030'))
            for y in range(hy + 6, hy + 11): f.put(hx + 6, y, hexc('#1c2030')); f.put(hx + 7, y, hexc('#1c2030'))
            f.put(hx + 3, hy + 6, hexc('#7fd0ff')); f.put(hx + 10, hy + 6, hexc('#7fd0ff'))
        if side:
            for x in range(hx, hx + 6): f.put(x, hy + 6, hexc('#1c2030')); f.put(x, hy + 7, hexc('#1c2030'))
            f.put(hx + 2, hy + 6, hexc('#7fd0ff'))
        for y in range(hy - 5, hy - 1): f.put(hx + (7 if not side else 8), y, hexc('#ff4d4d')); f.put(hx + (6 if not side else 9), y + 1, hexc('#d6332f'))
        for x in range(hx + 1, hx + w - 1): f.put(x, hy + 1, r['l'])
    if kind == 'crown':
        r = PAL['gold']; f.box(hx + 1, hy - 1, hx + w - 2, hy + 1, r)
        for x in range(hx + 1, hx + w - 1, 3 if not side else 3): f.put(x, hy - 2, r['m']); f.put(x, hy - 3, r['l'])
        if d != 'up': f.put(hx + (6 if not side else 3), hy, hexc('#ff4d6d')); f.put(hx + (7 if not side else 4), hy, hexc('#ff4d6d'))
    if kind == 'wizard':
        r = PAL['wizard']; lean = -1 if side else 0
        for j in range(9):
            hw = j // 2 + 1; cx = hx + w // 2 + (2 if j < 3 else 1 if j < 5 else 0)
            f.box(cx - hw, hy - 10 + j, cx + hw, hy - 10 + j, r, shade=False); f.put(cx + hw, hy - 10 + j, r['d'])
        f.box(hx - 4, hy - 1, hx + w + 3, hy + 1, r); f.box(hx - 1, hy - 2, hx + w, hy - 2, dict(r, m=PAL['gold']['m']), shade=False)
        f.put(hx + w // 2 + 3, hy - 11, hexc('#fff3b0'))
    f.outline((PAL['metal'] if kind == 'helm' else PAL['gold'] if kind == 'crown' else PAL['wizard'] if kind == 'wizard' else PAL['leatherhat'])['o']); return f

def L_weapon(P, kind):
    f = Frame(); hx, hy, vx, vy = P['weapon']; n = (vx * vx + vy * vy) ** 0.5; vx /= n; vy /= n; px, py = -vy, vx
    if kind in ('sword', 'flame', 'wood'):
        r = PAL['metal'] if kind != 'wood' else PAL['wood']; ln = 14 if kind != 'wood' else 11
        if kind == 'flame': r = ramp('#fff3b0', '#ffb347', '#ff6a1f', '#7a2a08')
        for i in range(2, ln):
            x, y = hx + vx * i, hy + vy * i
            f.put(round(x), round(y), r['m']); f.put(round(x + px), round(y + py), r['l'] if i % 2 else r['m'])
            if i > 3: f.put(round(x - px * 0.6), round(y - py * 0.6), r['d'])
        f.put(round(hx + vx * ln), round(hy + vy * ln), r['l'])
        g = PAL['gold'] if kind != 'wood' else PAL['wood']
        for k in (-2, -1, 0, 1, 2): f.put(round(hx + vx * 2 + px * k), round(hy + vy * 2 + py * k), g['m'] if abs(k) < 2 else g['d'])
        f.put(round(hx), round(hy), PAL['wood']['d']); f.put(round(hx - vx), round(hy - vy), g['l'])
        f.outline(r['o'])
    if kind == 'staff':
        r = PAL['wood']
        for i in range(-6, 15): f.put(round(hx + vx * i), round(hy + vy * i), r['m'] if i % 3 else r['l'])
        f.outline(r['o'])
        cx, cy = round(hx + vx * 17), round(hy + vy * 17)
        for dx in (-2, -1, 0, 1, 2):
            for dy in (-2, -1, 0, 1, 2):
                if abs(dx) + abs(dy) <= 3: f.put(cx + dx, cy + dy, hexc('#6fe3ff') if dx + dy > 0 else hexc('#c9f6ff'))
        f.put(cx - 1, cy - 1, hexc('#ffffff'))
        for dx, dy in ((0, -3), (3, 0), (0, 3), (-3, 0)): f.put(cx + dx, cy + dy, hexc('#2a6f9c'))
    if kind == 'axe':
        r = PAL['wood']
        for i in range(-3, 13): f.put(round(hx + vx * i), round(hy + vy * i), r['m'])
        m = PAL['metal']
        for i in range(8, 13):
            for k in range(1, 5 - abs(i - 10)):
                f.put(round(hx + vx * i + px * k * (1 if vx <= 0 else -1) * -1), round(hy + vy * i + py * k * (1 if vx <= 0 else -1) * -1), m['l'] if k > 2 else m['m'])
        f.outline(m['o'])
    if P['slash']:
        sx, sy, sgx, sgy = P['slash']; col = hexc('#ffffff'); c2 = hexc('#9fe8ff', 200) if kind != 'flame' else hexc('#ffb347', 220)
        import math
        for a in range(0, 100, 4):
            t = math.radians(a - 10)
            if P['d'] == 'left': x, y = sx + 6 - math.cos(t) * 12, sy - 9 + math.sin(t) * 13
            else: x, y = sx - sgx * 8 + sgx * math.sin(t) * 12, sy - sgy * 10 + sgy * math.cos(t) * 2 + sgy * math.sin(t) * 9
            f.put(round(x), round(y), col); f.put(round(x) + 1, round(y), c2); f.put(round(x), round(y) + 1, c2)
    return f

def L_shield(P, kind):
    f = Frame(); r = PAL['wood'] if kind == 'wood' else PAL['metal']; x0, y0 = P['shield']; d = P['d']
    if d == 'left':
        f.rows(x0, y0, (6, [(1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (1, 0), (2, 1)]), r); f.put(x0 + 2, y0 + 3, PAL['gold']['m']); f.put(x0 + 2, y0 + 4, PAL['gold']['m'])
    else:
        f.rows(x0, y0, (8, [(1, 1), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (1, 1), (2, 2), (3, 3)]), r)
        if d == 'down':
            g = PAL['gold'] if kind != 'wood' else PAL['metal']
            for k in range(1, 7): f.put(x0 + 3, y0 + k, g['m']); f.put(x0 + 4, y0 + k, g['l'])
            for k in range(1, 7): f.put(x0 + k, y0 + 3, g['m'])
    f.outline(r['o']); return f

def L_cape(P, col):
    f = Frame(); r = PAL['cape'][col]; d = P['d']; b = P['b']; sw = {'walk': (1, 0, -1, 0)[P['i']]}.get(P['anim'], 0)
    if d == 'down':
        for j, y in enumerate(range(25 + b, 40)):
            w = 6 + min(3, j // 3); f.box(24 - w + (sw if j > 8 else 0), y, 23 + w + (sw if j > 8 else 0), y, r, shade=False)
            f.put(23 + w + (sw if j > 8 else 0), y, r['d'])
    elif d == 'up':
        for j, y in enumerate(range(24 + b, 40)):
            w = 5 + min(3, j // 3); o = sw if j > 9 else 0
            for x in range(24 - w + o, 24 + w + o): f.put(x, y, r['l'] if (x - o) % 4 == 1 else r['d'] if (x - o) % 4 == 3 else r['m'])
        for x in range(19, 29): f.put(x, 24 + b, PAL['gold']['m'])
    else:
        for j, y in enumerate(range(25 + b, 40)):
            ext = 2 + j // 2 + (abs(sw) * (j // 5)); f.box(26, y, min(40, 27 + ext), y, r, shade=False); f.put(min(40, 27 + ext), y, r['d'])
    f.outline(r['o']); return f

LAYERS = {'body': (L_body, [None])}
LAYERS.update({f'hair_{c}': (L_hair, [c]) for c in PAL['hair']})
LAYERS.update({f'outfit_{k}': (L_outfit, [k]) for k in ('tunic', 'leather', 'plate', 'royal', 'robe')})
LAYERS.update({f'helm_{k}': (L_helm, [k]) for k in ('cap', 'helm', 'crown', 'wizard')})
LAYERS.update({f'weapon_{k}': (L_weapon, [k]) for k in ('wood', 'sword', 'flame', 'staff', 'axe')})
LAYERS.update({f'shield_{k}': (L_shield, [k]) for k in ('wood', 'steel')})
LAYERS.update({f'cape_{c}': (L_cape, [c]) for c in PAL['cape']})
ORDER = {'down': ['cape', 'body', 'outfit', 'shield', 'hair', 'helm', 'weapon'], 'left': ['shield', 'cape', 'body', 'outfit', 'hair', 'helm', 'weapon'],
         'right': ['shield', 'cape', 'body', 'outfit', 'hair', 'helm', 'weapon'], 'up': ['shield', 'weapon', 'body', 'outfit', 'hair', 'helm', 'cape']}

def sheet(name):
    fn, args = LAYERS[name]; im = Image.new('RGBA', (FW * len(COLS), FH * len(DIRS)), (0, 0, 0, 0))
    for r_, d in enumerate(DIRS):
        for c_, (anim, i) in enumerate(COLS):
            P = pose('left' if d == 'right' else d, anim, i)
            fr = fn(P) if args == [None] else fn(P, *args)
            im.paste(fr.image(flip=(d == 'right')), (c_ * FW, r_ * FH))
    return im
def compose(sheets, gear, d, col):
    out = Image.new('RGBA', (FW, FH), (0, 0, 0, 0)); r_ = DIRS.index(d)
    for slot in ORDER[d]:
        name = 'body' if slot == 'body' else gear.get(slot)
        if not name: continue
        key = name if slot == 'body' else f'{slot}_{name}'
        out.alpha_composite(sheets[key].crop((col * FW, r_ * FH, col * FW + FW, r_ * FH + FH)))
    return out
if __name__ == '__main__':
    out = sys.argv[1] if len(sys.argv) > 1 else '.'; os.makedirs(out, exist_ok=True)
    sheets = {n: sheet(n) for n in LAYERS}
    for n, im in sheets.items(): im.save(f'{out}/{n}.png')
    json.dump({'frame': [FW, FH], 'rows': DIRS, 'columns': [f'{a}{i}' for a, i in COLS], 'animations': {'idle': [0, 1], 'walk': [2, 3, 4, 5], 'attack': [6, 7, 8]},
               'fps': {'idle': 2, 'walk': 8, 'attack': 12}, 'drawOrder': ORDER, 'layers': {s: sorted(k.split('_', 1)[1] for k in LAYERS if k.startswith(s + '_')) for s in ('hair', 'outfit', 'helm', 'weapon', 'shield', 'cape')}},
              open(f'{out}/manifest.json', 'w'), indent=1)
    print('layers', len(sheets), 'sheet size', sheets['body'].size)
