# style.css -> embervale.uss for the Embervale DOM layer on UI Toolkit.
import re, sys
src = open(sys.argv[1]).read()
src = re.sub(r'/\*.*?\*/', '', src, flags=re.S)
drops = []

# ---------- parse into (media, selector, body) ----------
def parse(text, media=None, out=None):
    out = [] if out is None else out
    i = 0
    while i < len(text):
        j = text.find('{', i)
        if j < 0: break
        head = text[i:j].strip()
        depth, k = 1, j + 1
        while depth:
            if text[k] == '{': depth += 1
            elif text[k] == '}': depth -= 1
            k += 1
        body = text[j+1:k-1]
        if head.startswith('@media'): parse(body, head[6:].strip(), out)
        elif head.startswith('@keyframes') or head.startswith('@font-face') or head.startswith('@supports'): drops.append(head)
        else: out.append((media, head, body))
        i = k
    return out
rules = parse(src)

# ---------- media -> root classes ----------
MEDIA = {
 '(pointer: coarse)': ['.coarse'],
 '(pointer: coarse) and (orientation: landscape)': ['.coarse.landscape'],
 '(pointer: coarse) and (orientation: landscape) and (max-height: 430px)': ['.coarse.landscape.vshort'],
 '(pointer: coarse) and (orientation: portrait)': ['.coarse.portrait'],
 '(max-aspect-ratio: 1/1)': ['.tall'],
 '(max-height: 480px)': ['.short'],
 '(min-width: 900px) and (min-height: 540px)': ['.wide'],
 '(min-width: 621px) and (max-width: 899px), (min-width: 621px) and (max-height: 539px)': ['.mid'],
 '(max-width: 620px), (max-height: 480px)': ['.narrow', '.short'],
 '(max-width: 620px)': ['.narrow'],
}

TAGS = 'html body div span b i em strong small kbd abbr button input select label nav footer header section article aside ul ol li p h1 h2 h3 h4 canvas img a details summary progress meter table tr td th'.split()

def conv_sel(sel):
    s = sel.strip()
    if s == ':root': return ':root'
    if re.search(r':(not|nth-child|first-child|last-child|empty|focus-visible|has|is|where|nth-of-type)\b|::(placeholder|selection|-webkit)|~|\+', s):
        return None
    s = s.replace('::before', ' > .pseudo-before').replace('::after', ' > .pseudo-after')
    # attribute selectors
    def attr(m):
        name, val = m.group(1), m.group(3)
        if name in ('data-ico', 'data-act', 'data-tab', 'type'):
            return '.' + name + ('-' + val if val else '')
        if name == 'hidden': return '.__never'
        if name in ('aria-selected',) and val == 'true': return ':checked'
        if name == 'disabled': return ':disabled'
        return '.__attr-' + re.sub(r'[^\w-]', '_', name + ('-' + val if val else ''))
    s = re.sub(r"\[([\w-]+)(?:\s*=\s*['\"]?([^'\"\]]*)['\"]?)?\]", lambda m: attr(type('M',(object,),{'group':lambda self,k:[None,m.group(1),None,m.group(2)][k]})()), s)
    # tag names at token starts
    def tag(m):
        pre, t, rest = m.group(1), m.group(2), m.group(3)
        return pre + '.t-' + t + rest
    s = re.sub(r'(^|[\s>(,])(' + '|'.join(TAGS) + r')(?=$|[\s.#:>\[,)])()', tag, s)
    s = re.sub(r'\s+', ' ', s).replace(' >', ' >').strip()
    if '.__' in s: return None
    return s

# ---------- values ----------
FONT = {'px': 'resource("Fonts/Handjet-Bold")', 'body': 'resource("Fonts/AtkinsonHyperlegible-Regular")'}
def num(v):
    v = v.strip()
    m = re.fullmatch(r'(-?[\d.]+)(px|rem|em|%|vw|vh|vmin|s|ms|deg)?', v)
    return m
def fix_len(v):
    out = []
    for tok in split_ws(v):
        m = num(tok)
        if m:
            n, u = float(m.group(1)), m.group(2) or ''
            if u in ('rem', 'em'): tok = f'{n*16:g}px'
            elif u in ('vw', 'vh', 'vmin'): tok = f'{n:g}%'
            elif u == '' and n != 0: tok = f'{n:g}px'
            elif u == '' : tok = '0'
        elif tok.startswith(('calc(', 'min(', 'max(', 'clamp(', 'env(')):
            tok = approx(tok)
            if tok is None: return None
        out.append(tok)
    return ' '.join(out)
def approx(expr):
    # pick a sensible fixed value: the first plain px number inside, else None
    m = re.search(r'(-?[\d.]+)px', expr)
    if expr.startswith('clamp('):
        parts = [p.strip() for p in expr[6:-1].split(',')]
        m2 = re.search(r'(-?[\d.]+)px', parts[0])
        if m2: return m2.group(0)
    if m: return m.group(0)
    m = re.search(r'(-?[\d.]+)%', expr)
    if m: return m.group(0)
    return None
def split_ws(v):
    out, depth, cur = [], 0, ''
    for ch in v:
        if ch == '(' : depth += 1
        if ch == ')' : depth -= 1
        if ch.isspace() and depth == 0:
            if cur: out.append(cur); cur = ''
        else: cur += ch
    if cur: out.append(cur)
    return out
def split_commas(v):
    out, depth, cur = [], 0, ''
    for ch in v:
        if ch == '(' : depth += 1
        if ch == ')' : depth -= 1
        if ch == ',' and depth == 0: out.append(cur.strip()); cur = ''
        else: cur += ch
    out.append(cur.strip()); return out
def is_color(t):
    return t.startswith(('#', 'rgb', 'hsl', 'var(--')) or t in ('transparent', 'white', 'black', 'currentColor', 'red', 'none')

LEN_PROPS = set('width height min-width min-height max-width max-height left right top bottom margin margin-left margin-right margin-top margin-bottom padding padding-left padding-right padding-top padding-bottom border-width border-left-width border-right-width border-top-width border-bottom-width border-radius border-top-left-radius border-top-right-radius border-bottom-left-radius border-bottom-right-radius font-size letter-spacing flex-basis'.split())
SAME = set('color background-color opacity overflow visibility flex-grow flex-shrink flex-direction flex-wrap align-items align-self align-content justify-content white-space border-color border-left-color border-right-color border-top-color border-bottom-color text-overflow transition transition-property transition-duration transition-timing-function transition-delay'.split())

def convert_decl(p, v, sel):
    v = v.replace('!important', '').strip()
    if p.startswith('--'):
        if p.startswith('--safe'): return [(p, '12px')]
        if p == '--outline': return []
        if p.startswith('--font'):
            return [(p, FONT['body'] if 'Atkinson' in v else FONT['px'])]
        if p in ('--edge',): return [(p, v)]
        return [(p, v)]
    if p in LEN_PROPS:
        if p == 'border-radius' and 'var(' in v: return [(p, v)]
        fv = fix_len(v) if 'var(' not in v else v
        if fv is None: drops.append(f'{sel} {{ {p}: {v} }}'); return []
        if p.startswith(('margin', 'padding')) and len(split_ws(fv)) > 1 and p in ('margin', 'padding'):
            parts = split_ws(fv)
            if len(parts) == 2: parts = [parts[0], parts[1], parts[0], parts[1]]
            if len(parts) == 3: parts = [parts[0], parts[1], parts[2], parts[1]]
            return [(f'{p}-top', parts[0]), (f'{p}-right', parts[1]), (f'{p}-bottom', parts[2]), (f'{p}-left', parts[3])]
        return [(p, fv)]
    if p in SAME:
        if p == 'overflow': return [(p, 'hidden' if v in ('hidden', 'clip') else 'visible')]
        if p in ('align-items', 'align-self', 'align-content', 'justify-content'):
            v = {'start': 'flex-start', 'end': 'flex-end', 'space-evenly': 'space-around', 'baseline': 'center', 'normal': 'auto' if p == 'align-self' else 'stretch'}.get(v, v)
        if p == 'white-space': v = 'nowrap' if v in ('nowrap', 'pre') else 'normal'
        if p == 'color' and v == 'inherit': return []
        if p == 'text-overflow': return [(p, v), ('-unity-text-overflow-position', 'end')] if v == 'ellipsis' else []
        if p.startswith('transition'): return []  # transitions on custom/visual props are cosmetic; skipped
        return [(p, v)]
    if p == 'inset':
        parts = split_ws(fix_len(v) or '0')
        while len(parts) < 4: parts = parts * 2
        return [('top', parts[0]), ('right', parts[1]), ('bottom', parts[2]), ('left', parts[3])]
    if p == 'position':
        return [(p, 'absolute' if v in ('fixed', 'absolute', 'sticky') else 'relative')]
    if p == 'display':
        if v == 'none': return [('display', 'none')]
        out = [('display', 'flex')]
        if v in ('flex', 'inline-flex'): out.append(('flex-direction', 'row'))
        if v in ('inline-block', 'inline'): pass
        if v == 'grid': pass
        return out
    if p == 'flex':
        parts = split_ws(v)
        if v == 'none': return [('flex-grow', '0'), ('flex-shrink', '0')]
        if v == 'auto': return [('flex-grow', '1'), ('flex-shrink', '1')]
        out = [('flex-grow', parts[0])]
        if len(parts) > 1: out.append(('flex-shrink', parts[1]))
        if len(parts) > 2: out.append(('flex-basis', fix_len(parts[2]) or 'auto'))
        else: out.append(('flex-basis', '0'))
        return out
    if p == 'gap' or p == 'row-gap' or p == 'column-gap':
        return [('--gap', fix_len(split_ws(v)[0]) or '0')]  # no gap in USS: kept as a note for children rules
    if p in ('grid-template-columns', 'grid-auto-flow'):
        cols = v.split()
        return [('flex-direction', 'row'), ('flex-wrap', 'wrap')]
    if p in ('grid-template-rows', 'grid-column', 'grid-row', 'grid-area', 'grid-template-areas', 'place-items', 'place-content', 'justify-items', 'justify-self'):
        if p == 'place-items' or p == 'justify-items': return [('align-items', 'center' if 'center' in v else 'stretch')]
        if p == 'place-content': return [('justify-content', 'center'), ('align-content', 'center')]
        return []
    if p == 'font-family':
        return [('-unity-font-definition', FONT['body'] if ('font-body' in v or 'Atkinson' in v) else FONT['px'])]
    if p == 'font-weight':
        return [('-unity-font-style', 'bold' if v in ('bold', '600', '700', '800', '900') else 'normal')]
    if p == 'font-style':
        return [('-unity-font-style', 'italic' if v == 'italic' else 'normal')]
    if p == 'font':
        out = []
        m = re.search(r'([\d.]+)px', v)
        if m: out.append(('font-size', m.group(0)))
        if re.search(r'\b(bold|[6-9]00)\b', v): out.append(('-unity-font-style', 'bold'))
        out.append(('-unity-font-definition', FONT['body'] if 'body' in v or 'Atkinson' in v else FONT['px']))
        return out
    if p == 'text-align':
        return [('-unity-text-align', {'center': 'middle-center', 'right': 'middle-right', 'end': 'middle-right'}.get(v, 'middle-left'))]
    if p == 'background':
        if 'gradient' in v or 'url(' in v:
            m = re.findall(r'(#[0-9a-fA-F]{3,8}|rgba?\([^)]*\)|var\(--[\w-]+\))', v)
            drops.append(f'{sel} {{ background: {v[:60]}... }} -> first colour')
            return [('background-color', m[0])] if m else []
        return [('background-color', v)]
    if p in ('border', 'border-left', 'border-right', 'border-top', 'border-bottom', 'outline'):
        if p == 'outline': return []
        side = '' if p == 'border' else p[6:]
        if v in ('none', '0'): return [(f'border{side}-width', '0')]
        parts = split_ws(v)
        w = next((x for x in parts if num(x) or x.startswith('var(--edge')), None)
        c = next((x for x in parts if is_color(x) and x != 'none'), None)
        out = []
        if w: out.append((f'border{side}-width', fix_len(w) if num(w) else w))
        if c: out.append((f'border{side}-color', c))
        return out
    if p == 'text-shadow':
        if v == 'none': return [('text-shadow', 'none')]
        first = split_commas(v)[0]
        parts = split_ws(first)
        if v.startswith('var(--outline'): return [('text-shadow', '1px 1px 0 rgb(10, 9, 8)')]
        lens = [fix_len(x) for x in parts if num(x)]
        col = next((x for x in parts if is_color(x)), 'rgb(10, 9, 8)')
        while len(lens) < 3: lens.append('0')
        return [('text-shadow', f'{lens[0]} {lens[1]} {lens[2]} {col}')]
    if p == 'transform':
        out = []
        for fn, args in re.findall(r'(\w+)\(([^)]*)\)', v):
            a = [x.strip() for x in args.split(',')]
            if fn == 'translate': out.append(('translate', ' '.join(fix_len(x) for x in (a + ['0'])[:2])))
            elif fn in ('translateX',): out.append(('translate', f'{fix_len(a[0])} 0'))
            elif fn in ('translateY',): out.append(('translate', f'0 {fix_len(a[0])}'))
            elif fn == 'scale': out.append(('scale', f'{a[0]} {a[1] if len(a) > 1 else a[0]}'))
            elif fn == 'rotate': out.append(('rotate', a[0]))
        return out
    if p == 'transform-origin':
        return [(p, v)]
    if p == 'z-index' or p == 'order' or p == 'pointer-events' or p == 'text-transform' or p == 'content' or p == 'animation' or p.startswith('animation-'):
        return []  # handled by DomCss.cs
    if p in ('cursor', 'user-select', '-webkit-user-select', 'touch-action', '-webkit-tap-highlight-color', 'color-scheme', 'box-sizing', 'line-height', 'image-rendering', 'filter', 'backdrop-filter', 'mask', '-webkit-mask', 'clip-path', 'box-shadow', 'font-variant-numeric', 'vertical-align', 'list-style', 'outline-offset', 'appearance', '-webkit-appearance', 'scrollbar-width', 'overscroll-behavior', 'will-change', 'isolation', 'mix-blend-mode', 'accent-color', 'caret-color', 'text-decoration', 'text-underline-offset', 'word-break', 'overflow-wrap', 'hyphens', 'object-fit', 'contain', 'tab-size', 'font-feature-settings', 'text-rendering', '-webkit-font-smoothing', 'font-synthesis', 'scroll-behavior', 'overflow-y', 'overflow-x', 'table-layout', 'border-collapse', 'border-spacing', 'aspect-ratio', 'image-rendering'):
        if p in ('overflow-y', 'overflow-x'): return [('overflow', 'hidden')] if v == 'hidden' else []
        if p == 'aspect-ratio': drops.append(f'{sel} {{ aspect-ratio: {v} }}')
        return []
    drops.append(f'{sel} {{ {p}: {v} }} (unknown)')
    return []

def decls(body):
    out = []
    for part in re.split(r';(?![^(]*\))', body):
        if ':' not in part: continue
        p, v = part.split(':', 1)
        out.append((p.strip(), v.strip()))
    return out

out_lines = []
kept = dropped_sel = 0
for media, head, body in rules:
    prefixes = [None]
    if media:
        if 'prefers-reduced-motion' in media: drops.append('@media reduced-motion block'); continue
        if media not in MEDIA: drops.append('@media ' + media); continue
        prefixes = MEDIA[media]
    sels = []
    for sel in split_commas(head):
        c = conv_sel(sel)
        if c is None: drops.append('selector ' + sel); dropped_sel += 1; continue
        for pre in prefixes:
            if pre is None: sels.append(c)
            elif c == ':root': sels.append(pre)
            elif c.startswith('.t-html'): sels.append(pre + c[7:])
            else: sels.append(pre + ' ' + c)
    if not sels: continue
    ds = []
    for p, v in decls(body):
        ds += convert_decl(p, v, head)
    ds = [(p, v) for p, v in ds if p != '--gap']
    if not ds: continue
    kept += 1
    out_lines.append(',\n'.join(sels) + ' {\n' + ''.join(f'    {p}: {v};\n' for p, v in ds) + '}\n')

header = '''/* Embervale interface style sheet (USS), converted from web/src/style.css by uss/conv.py and then checked by hand.
   The DOM layer (Scripts/Dom) gives every element its HTML classes plus `t-<tag>`, and mirrors data-ico / data-act /
   data-tab / type as classes. ::before / ::after are real children `.pseudo-before` / `.pseudo-after` (see DomCss.cs).
   Media queries are classes on the root element: .coarse .landscape .portrait .narrow .short .vshort .wide .mid .tall.
   Not available in USS and dropped: grid (turned into wrapping rows), gap, box-shadow, gradients (first colour kept),
   filters, masks, clip-path, line-height, :not / :nth-child / :first-child / :empty / :focus-visible / :has selectors.
*/
'''
open(sys.argv[2], 'w').write(header + '\n'.join(out_lines))
open(sys.argv[3], 'w').write('\n'.join(drops))
print('rules kept', kept, 'selectors dropped', dropped_sel, 'drops', len(drops))
