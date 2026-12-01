import sys
from PIL import Image
from make_sprites import LAYERS, sheet, compose, COLS, DIRS, FW, FH
sheets = {n: sheet(n) for n in LAYERS}
SETS = [('Bare', dict(hair='silver')), ('Villager', dict(hair='silver', outfit='tunic', weapon='wood')), ('Scout', dict(hair='red', outfit='leather', helm='cap', weapon='sword', shield='wood')),
        ('Knight', dict(hair='black', outfit='plate', helm='helm', weapon='sword', shield='steel', cape='blue')), ('Royal', dict(hair='silver', outfit='royal', helm='crown', weapon='flame', cape='red')),
        ('Mage', dict(hair='gold', outfit='robe', helm='wizard', weapon='staff')), ('Raider', dict(hair='black', outfit='leather', weapon='axe', cape='red'))]
S = int(sys.argv[2]) if len(sys.argv) > 2 else 4
bg = (38, 43, 58)
# A: every set, 4 directions standing
A = Image.new('RGB', (FW * S * len(SETS), FH * S * 4), bg)
for i, (_, g) in enumerate(SETS):
    for j, d in enumerate(DIRS):
        fr = compose(sheets, g, d, 0).resize((FW * S, FH * S), Image.NEAREST); A.paste(fr, (i * FW * S, j * FH * S), fr)
A.save(sys.argv[1] + '_sets.png')
# B: full animation strip for two sets (all 9 columns x 4 directions)
for nm in ('Knight', 'Royal'):
    g = dict(SETS)[nm]; B = Image.new('RGB', (FW * S * 9, FH * S * 4), bg)
    for j, d in enumerate(DIRS):
        for c in range(9):
            fr = compose(sheets, g, d, c).resize((FW * S, FH * S), Image.NEAREST); B.paste(fr, (c * FW * S, j * FH * S), fr)
    B.save(sys.argv[1] + f'_anim_{nm.lower()}.png')
