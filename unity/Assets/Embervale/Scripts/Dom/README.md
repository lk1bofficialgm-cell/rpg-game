# The DOM layer (`Scripts/Dom`)

For the people porting `main.ts`. The web game's interface is HTML + CSS driven by DOM calls; this folder gives
C# the same DOM (`document`, `window`, `HTMLElement`, events, `el.style`, `innerHTML`) on top of Unity UI Toolkit.
The page (`index.html`'s body) and the style sheet (`style.css` → `Resources/UI/embervale.uss`) are already there
when your code starts. **Keep the DOM-style code**; this file lists the exact API and every place where the C#
has to be written differently from the TypeScript.

Nobody has run this in Unity yet. The tree, selector, parser and event logic is plain C# and was exercised by
tests outside Unity; everything that draws is unverified until the first run (see the report of this module).

## 0. Start-up

```csharp
public static void main()
{
    Dom.boot();          // builds the panel and the page. Idempotent. (It also happens by itself the first time
                         // anything touches document / window / location, so static initialisers are safe.)
    ...
}
```

Suggested header for `Main.cs`:

```csharp
using static Embervale.window;   // innerWidth, innerHeight, devicePixelRatio, matchMedia(...), addEventListener(...)
using static Embervale.Icons;    // icon("attack")
...
static HTMLElement byId(string id) { return document.getElementById(id); }   // the web code's $('id')
```

`$` is not a legal C# name; the examples below use `byId`. (Do not call the helper `S`, `el` or `e`: main.ts has
locals with those names.)

## 1. API

Everything is in namespace `Embervale`. **One element type: `HTMLElement`** (buttons, inputs, canvases too).
`HTMLInputElement`, `HTMLSelectElement`, `HTMLButtonElement` exist as empty subclasses, only so that
`e.target is HTMLInputElement` works. Drop every `as HTMLElement` / `as HTMLButtonElement` / `<HTMLElement>` cast.

### document (static class)

| member | notes |
|---|---|
| `HTMLElement getElementById(string id)` | null when missing (indexed, cheap to call every frame) |
| `HTMLElement createElement(string tag)` | detached element |
| `HTMLElement querySelector(string css)` / `List<HTMLElement> querySelectorAll(string css)` | page order; a new `List` each call |
| `HTMLElement body`, `documentElement`, `head` | `documentElement.dataset["engine"] = "webgl"` works; `head` is a stand-in (same as documentElement) |
| `HTMLElement activeElement` | the focused element; **`document.body` when nothing is focused** (never null) |
| `bool hidden`, `string visibilityState` | true / "hidden" while the app is paused or in the background |
| `addEventListener(type, Action<Event>)`, `addEventListener(type, Action)`, `removeEventListener(...)` | `"visibilitychange"` plus everything that bubbles |
| `bool hasFocus()`, `string title` | |

### window (static class)

| member | notes |
|---|---|
| `double innerWidth`, `innerHeight` | **CSS pixels** = screen pixels / UI scale. Use them exactly like the web code (`project()` → `translate(...)`) |
| `double devicePixelRatio` | the UI scale (1 normal screen, 1.5 or 2+ on dense ones). Override: `--uiscale=2` |
| `MediaQueryList matchMedia(string q)` → `.matches`, `.media` | `window.matchMedia("(pointer: coarse)").matches` works. Also `(pointer: fine)`, `(hover: …)`, `(orientation: …)`, `(min/max-width|height: Npx)`, `(max-aspect-ratio: a/b)`, joined by `and` / `,`. `(prefers-reduced-motion: reduce)` is always false. A snapshot, not live. Coarse = phone/tablet build or `--coarse` |
| `addEventListener(type, Action<Event>)`, `addEventListener(type, Action)`, `removeEventListener(...)` | `keydown`, `keyup`, `resize`, `blur`, `focus`, `beforeunload` (application quit), and every element event that bubbles: `pointerdown`, `pointermove`, `pointerup`, `pointercancel`, `wheel`, `click`, `contextmenu`, `input`, `change` |
| `requestAnimationFrame`, `setTimeout`, `setInterval`, `clearTimeout`, `clearInterval` | forward to `Engine.*` (PORTING.md prefers `Engine.*`) |
| `open(url)`, `scrollTo(x, y)` | open in the system browser / no-op |

### location, navigator (static classes)

| member | notes |
|---|---|
| `string location.param(string name)` | `new URLSearchParams(location.search).get(name)`: value, `""` for a bare flag, **null** when absent |
| `bool location.has(string name)` | `…has(name)` |
| `location.entries`, `search`, `href`, `hash` | |
| `location.reload()`, `Action location.onReload` | there is no page to reload: `reload()` calls `onReload` if you set one, else loads the Unity scene again (see §3.14) |
| `navigator.userAgent`, `maxTouchPoints`, `onLine`, `language`, `vibrate(ms)` (no-op, returns false), `navigator.clipboard.writeText(text)` | stand-ins |

Desktop: parameters come from the command line, `Embervale.exe --look=old --bot --api=http://localhost:3000/api/game`
(`-x=1` and `x=1` also work). WebGL: from the page URL `?look=old&bot`.

### HTMLElement

```csharp
// identity
string id; string className; DOMTokenList classList; DOMStringMap dataset; string tagName /*"DIV"*/; string localName /*"div"*/;
string title; bool hidden; bool disabled; bool @checked; string type; string placeholder; int tabIndex; string name;
// classList
bool contains(string); void add(string) / add(params string[]); void remove(string) / remove(params string[]);
bool toggle(string); bool toggle(string, bool force); void replace(string, string); int length; string value; foreach works
// dataset
string this[string key]   // el.dataset["act"]  ↔  data-act ; camelCase → dashes ; null when missing ; set null removes
bool has(string key); void remove(string key);
// attributes
string getAttribute(string); void setAttribute(string, string); bool hasAttribute(string); void removeAttribute(string); bool toggleAttribute(string, bool)
// tree
HTMLElement parentElement, parentNode, firstChild, firstElementChild, lastChild, lastElementChild, nextElementSibling, previousElementSibling;
IReadOnlyList<HTMLElement> children; int childElementCount; bool isConnected; bool contains(HTMLElement other);
void append(HTMLElement) / append(params HTMLElement[]) / append(string text); HTMLElement appendChild(HTMLElement);
void prepend(HTMLElement) / prepend(params HTMLElement[]); HTMLElement insertBefore(HTMLElement node, HTMLElement referenceOrNull);
HTMLElement removeChild(HTMLElement); void remove(); void replaceChildren(params HTMLElement[]); void before(HTMLElement); void after(HTMLElement); void replaceWith(HTMLElement);
// text and markup
string textContent; string innerText /*same*/; string innerHTML; string outerHTML; void insertAdjacentHTML("beforeend" | "afterbegin", html);
// queries (CSS selectors, see below)
HTMLElement querySelector(string); List<HTMLElement> querySelectorAll(string); HTMLElement closest(string); bool matches(string);
// events
void addEventListener(string type, Action<Event> fn); void addEventListener(string type, Action fn); void removeEventListener(...); bool dispatchEvent(Event);
Action<Event> onclick, oninput, onchange, onkeydown, onkeyup, onpointerdown, onpointermove, onpointerup, onfocus, onblur;
void focus(); void blur(); void click();
void setPointerCapture(int pointerId); void releasePointerCapture(int pointerId); bool hasPointerCapture(int pointerId);
// geometry, CSS pixels, from the last laid-out frame (0 for an element added this frame)
DOMRect getBoundingClientRect();   // left, top, right, bottom, width, height, x, y  (double)
double offsetWidth, offsetHeight, offsetLeft, offsetTop, clientWidth, clientHeight, scrollTop /*get+set*/, scrollHeight; void scrollIntoView();
// form controls
string value; double valueAsNumber; List<HTMLElement> options; int selectedIndex;
// canvas elements
HTMLCanvasElement canvas; CanvasRenderingContext2D getContext("2d"); double width, height;
// style
CSSStyleDeclaration style;
```

**Selectors** (querySelector, querySelectorAll, closest, matches): `tag`, `*`, `#id`, `.class`, `[data-x]`,
`[data-x=v]`, `[data-x='v']`, `[data-x="v"]`, `:not(simple)`, `:first-child`, `:last-child`, `:empty`,
`:disabled`, `:checked`, descendant (space), child `>`, next sibling `+`, comma lists. Everything main.ts uses.
`:hover`, `:focus`, `::before` never match in queries.

### Event

One class carries every field, so every handler is `Action<Event>`:

```csharp
string type; HTMLElement target, currentTarget; bool defaultPrevented; double timeStamp;
void preventDefault(); void stopPropagation(); void stopImmediatePropagation();
// pointer: CSS pixels from the top-left of the window
double clientX, clientY, pageX, pageY, offsetX, offsetY, movementX, movementY; int pointerId; int button /*0 left,1 middle,2 right*/; int buttons;
string pointerType /*"mouse" | "touch" | "pen"*/; bool isPrimary;
// keyboard
string key /*"a","A"," ","Enter","Escape","ArrowLeft","Shift","Tab","1"…*/; string code /*"KeyW","Space","Digit2","ShiftLeft","Escape","Tab","Enter","ArrowUp"…*/;
bool repeat, ctrlKey, shiftKey, altKey, metaKey;
// wheel
double deltaX, deltaY /* about 100 per notch, + = down/away, like Chrome */;
```

`PointerEvent`, `MouseEvent`, `WheelEvent`, `KeyboardEvent` are empty subclasses (`e is KeyboardEvent` works; a
function declared `void moveStick(PointerEvent e)` should become `void moveStick(Event e)`).

Event types delivered: `pointerdown`, `pointermove`, `pointerup`, `pointercancel`, `lostpointercapture`, `click`,
`contextmenu` (right button up; nothing to prevent), `wheel`, `keydown`, `keyup`, `input`, `change`, `focus`,
`blur` (element, do not bubble), and on window: `resize`, `blur`, `focus`, `beforeunload`; on document:
`visibilitychange`. Bubbling order is target → ancestors → `document` → `window`, `stopPropagation` works.
`e.target` is the deepest element under the pointer **that catches pointer events** (CSS `pointer-events`
is honoured): over the open 3D view that is the full-screen `<canvas id="c">`, exactly like the web page.

### el.style (CSSStyleDeclaration)

CSS strings in, as on the web. Supported properties (the ones main.ts sets, plus relatives):

`width`, `height`, `minWidth`, `minHeight`, `maxWidth`, `maxHeight`, `left`, `top`, `right`, `bottom`
(`"37%"`, `"12px"`, `"auto"`, `""`), `display` (`"none"` | `""` | anything else = shown), `visibility`
(`"visible"` | `"hidden"` | `""`), `opacity`, `transform` (`translate(a, b)`, `translateX/Y`, `scale`, `rotate`,
px and % mixed, e.g. `"translate(12px, 34px) translate(-50%, -100%)"`; `""` clears), `background` /
`backgroundColor` (a colour), `color`, `borderColor`, `fontSize`, `marginLeft/Top/Right/Bottom`, `pointerEvents`,
`cursor` (stored, **not shown**), `zIndex` / `transition` / `animation` (stored, ignored),
`setProperty(name, value)`, `getPropertyValue(name)`, `removeProperty(name)`, `cssText`, indexer `style["width"]`.
Custom properties with an effect: `--cuts` (notches of a tally bar) and `--qa` (the quest arrow's angle).

Fast paths for per-frame code (no string building, no parsing, nothing happens when the value is unchanged):

```csharp
el.style.setTranslate(x, y, pctX = 0, pctY = 0, scale = 1);  // translate(xpx, ypx) translate(pctX%, pctY%) scale(scale)
el.style.setOpacity(double v);
el.style.setWidthPercent(double pct);   el.style.setHeightPercent(double pct);
el.style.setDisplay(bool shown);        // "block" : "none"
el.style.setProperty("--qa", double radians);
```

Setting any style / class / textContent / innerHTML to the value it already has costs almost nothing, so the
web code's "set it every frame" habits are fine.

### Net

```csharp
public class NetResponse { public bool ok; public int status; public string text; }
Task<NetResponse> Net.postJson(string url, Dictionary<string, string> headers, string body);
```

Never throws. Network failure → `ok = false, status = 0, text = ""`. `Content-Type: application/json` is set
unless `headers` has one.

### Dom (static class, Unity side)

`Dom.boot()`; `string Dom.esc(string)` (escape text for innerHTML / attribute values: `& < > " '`);
`double Dom.scale`; `Dom.setCoarse(bool)` (force the touch layout); `Dom.root` (the UI Toolkit root, for
Unity-side code only).

## 2. How HTML is shown (what to expect on screen)

- Every element becomes one UI Toolkit element with the classes it has in HTML **plus `t-<tag>`** (`t-button`,
  `t-kbd`…), its id as the element name, and `data-ico` / `data-act` / `data-tab` / `type` mirrored as classes
  (`data-act-roll`) because USS has no attribute selectors. The style sheet is written against those.
- Text is drawn by label children, so any element may hold text, elements, or both. Text wraps inside its box.
  A text run between elements inside a flex/grid box is one item (as in CSS); inside ordinary flowing text
  (`'<kbd>Click</kbd> the ground to walk'`) it is split into words so the line breaks like HTML.
- `text-transform: uppercase`, `::before` / `::after`, `pointer-events`, `z-index`, scrolling boxes and
  `@keyframes` come from a side table (`DomCss.cs`) keyed by the same selectors as style.css.
- `icon("gold")` markup and `data-ico="gold"` attributes are drawn as the 12×12 pixel glyph, tinted with the
  element's text colour, 24px unless the style sheet or `icon(name, 12)` says otherwise.
- `<svg>…</svg>` in markup is skipped. `title="…"` is kept but no tooltip is shown.
- If you add a class or element that style.css does not know: add the rule to `Resources/UI/embervale.uss`
  (and to the table in `DomCss.cs` if it needs one of the things in the third bullet).

## 3. Where the C# differs from the TypeScript (before → after, real lines of main.ts)

**3.1 `$('id')`, casts, `firstChild`**

```ts
($('hp').firstChild as HTMLElement).style.width = `${(P.hp / P.maxHp) * 100}%`;
$('hpt').textContent = `${Math.ceil(P.hp)} / ${P.maxHp}`;
$('keybox').hidden = P.keys === 0;
```
```csharp
byId("hp").firstChild.style.setWidthPercent((P.hp / P.maxHp) * 100);          // or .style.width = $"{JS.str(…)}%"
byId("hpt").textContent = $"{JS.str(Math.ceil(P.hp))} / {JS.str(P.maxHp)}";
byId("keybox").hidden = P.keys == 0;
```
`firstChild` is the first child **element** (text nodes are not exposed); that is what every use in main.ts wants.

**3.2 Handlers: one parameter, always**

```ts
$('b-no').onclick = showTitle;
$('b-how').onclick = () => { audioStart(); sfx.ui(); showHowTo(); };
b.onclick = (ev) => { ev.stopPropagation(); choose(i); };
addEventListener('resize', resize);
canvas.addEventListener('wheel', (e) => { camDist = clamp(camDist + e.deltaY * 0.01, 6, 22); }, { passive: true });
```
```csharp
byId("b-no").onclick = _ => showTitle();
byId("b-how").onclick = _ => { audioStart(); sfx.ui(); showHowTo(); };
b.onclick = (ev) => { ev.stopPropagation(); choose(i); };
addEventListener("resize", resize);                     // window.addEventListener; Action and Action<Event> both accepted
canvas.addEventListener("wheel", (e) => { camDist = clamp(camDist + e.deltaY * 0.01, 6, 22); });   // drop the options object
```
`onclick`-style properties are `Action<Event>`: a zero-argument lambda or method group needs `_ =>`.
`addEventListener` takes either shape. `go(signIn)` returning an async lambda: make it return `Action<Event>`
that calls `Engine.fire(task)`.

**3.3 `querySelectorAll(...).forEach`, `closest`, `dataset`**

```ts
document.querySelectorAll<HTMLButtonElement>('[data-act]').forEach((b) => {
  b.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); audioStart(); ACTIONS[b.dataset.act!](); });
});
body.querySelectorAll<HTMLElement>('[data-bag]').forEach((b) => { b.onclick = () => { selItem = selItem === b.dataset.bag ? null : b.dataset.bag!; … }; });
for (const k of ['bag', 'gear', 'hv', 'w', 's', 'st']) if (a.dataset[k]) return `[data-${k}="${a.dataset[k]}"]`;
```
```csharp
foreach (var b in document.querySelectorAll("[data-act]"))
    b.addEventListener("pointerdown", (e) => { e.preventDefault(); e.stopPropagation(); audioStart(); ACTIONS[b.dataset["act"]](); });
foreach (var b in body.querySelectorAll("[data-bag]")) { var bb = b; bb.onclick = _ => { selItem = selItem == bb.dataset["bag"] ? null : bb.dataset["bag"]; … }; }
foreach (var k in new[] { "bag", "gear", "hv", "w", "s", "st" }) if (!string.IsNullOrEmpty(a.dataset[k])) return $"[data-{k}=\"{a.dataset[k]}\"]";
```
`dataset` is an indexer (`dataset["act"]`), null when the attribute is missing. `querySelectorAll` returns a
`List<HTMLElement>` (`.ForEach(b => …)` also works; `[...list]` is just the list). An event-delegation
handler reads the same: `var b = e.target.closest("[data-act]"); if (b == null) return;` (`e.target` is null
only for window-only events such as `resize`).

**3.4 innerHTML templates and icons**

```ts
prompt.innerHTML = `<kbd>E</kbd><span>${it.label}</span>`;
return `<button class="brow r${it.rarity} ${it.id === selItem ? 'sel' : ''}" data-bag="${it.id}" aria-label="${it.name}"><i>${SLOT_ICON[it.slot]}</i><span>${it.name}</span>${mark(it)}</button>`;
const mark = … `<em class="up">${icon('up', 12)}${d}</em>` …
```
```csharp
prompt.innerHTML = $"<kbd>E</kbd><span>{it.label}</span>";
return $"<button class=\"brow r{JS.str(it.rarity)} {(it.id == selItem ? "sel" : "")}\" data-bag=\"{it.id}\" aria-label=\"{Dom.esc(it.name)}\"><i>{SLOT_ICON[it.slot]}</i><span>{it.name}</span>{mark(it)}</button>";
… $"<em class=\"up\">{icon("up", 12)}{JS.str(d)}</em>" …
```
- `icon(name)` / `icon(name, 12)` (Icons.cs) return `<i class="ico" data-ico="name"></i>`; the layer draws
  them wherever they end up. `hydrateIcons()` / `installIconVars()` are no-ops; keep or drop the calls.
- Multi-line templates: `$@"…"` with `""` for quotes, **or use single quotes for attributes**
  (`$@"<div class='lobby'>…"`): the parser accepts both. Careful with the two
  `itemCard(...).replace(/<div class="ibtns">[\s\S]*<\/div><\/div>$/, '</div>')` lines in renderShop: the
  regular expression must match the quote style you used in `itemCard`.
- Numbers in templates go through `JS.str` / `JS.toFixed` as everywhere else.
- Web code puts names straight into markup; keep that, but values that may contain `"` or `<` (item names in
  `aria-label`) are safer through `Dom.esc(...)`.
- Setting the same `innerHTML` string again while nothing inside changed is skipped, so
  `prompt.innerHTML = …` every frame does not rebuild anything. `tutEl.dataset["k"]`-style caches still work.
- The parser handles what the templates use: nested tags, attributes with `"…"`, `'…'` or no quotes, bare
  attributes (`disabled`, `hidden`, `selected`), entities, `<br>`, `<input>`, `<select><option>`, `<canvas>`,
  inline `style="width:37%;--cuts:20;background:#ffd23f"`.

**3.5 `el.style.transform` every frame (damage numbers, name tags, loot labels, enemy bars)**

```ts
d.label.style.display = vis && mode !== 'title' ? '' : 'none';
d.label.style.transform = `translate(${sx}px, ${sy}px) translate(-50%, -100%)`;
f.el.style.transform = `translate(${x}px, ${y}px) translate(-50%, -50%) scale(${f.t < 0.1 ? 1.4 - f.t * 4 : 1})`;
f.el.style.opacity = vis ? String(Math.max(0, 1 - Math.max(0, f.t - 0.5) * 2.5)) : '0';
(e.bar.firstChild as HTMLElement).style.width = `${(Math.max(0, e.hp) / T.hp) * 100}%`;
```
```csharp
d.label.style.display = vis && mode != "title" ? "" : "none";
d.label.style.setTranslate(sx, sy, -50, -100);
f.el.style.setTranslate(x, y, -50, -50, f.t < 0.1 ? 1.4 - f.t * 4 : 1);
f.el.style.setOpacity(vis ? Math.max(0, 1 - Math.max(0, f.t - 0.5) * 2.5) : 0);
e.bar.firstChild.style.setWidthPercent((Math.max(0, e.hp) / T.hp) * 100);
```
The string forms work too (`style.transform = $"translate({JS.str(sx)}px, …"`) but build and parse text each
frame. Note the percentages: `-50, -100`, not `-0.5, -1`.

**3.6 Keyboard**

```ts
addEventListener('keydown', (e) => {
  const field = e.target instanceof HTMLInputElement || e.target instanceof HTMLSelectElement;
  if (field && e.code !== 'Escape') return;
  const menuTabKey = e.code === 'Tab' && mode !== 'play' && mode !== 'intro';
  if (['Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Tab'].includes(e.code) && !menuTabKey) e.preventDefault();
  …
  if (choosing && /^Digit[1-9]$/.test(e.code)) { const k = Number(e.code.slice(5)) - 1; … }
});
addEventListener('keyup', (e) => keys.delete(e.code));
addEventListener('blur', () => keys.clear());
$('o-code').onkeydown = (e) => { if (e.key === 'Enter') join(); };
```
```csharp
addEventListener("keydown", (e) => {
    bool field = e.target is HTMLInputElement || e.target is HTMLSelectElement;
    if (field && e.code != "Escape") return;
    bool menuTabKey = e.code == "Tab" && mode != "play" && mode != "intro";
    if (PREVENT.Contains(e.code) && !menuTabKey) e.preventDefault();      // static readonly string[] PREVENT = { "Space", … }
    …
    if (choosing && e.code.Length == 6 && e.code.StartsWith("Digit") && e.code[5] >= '1' && e.code[5] <= '9') { int k = e.code[5] - '1'; … }
});
addEventListener("keyup", (e) => keys.Remove(e.code));
addEventListener("blur", () => keys.Clear());
byId("o-code").onkeydown = (e) => { if (e.key == "Enter") join(); };
```
The keydown target is the focused element (`document.body` when none), so the "typing in a text box is not a
game command" test works unchanged. `e.preventDefault()` on Tab stops the focus from moving; on other keys it
stops the "Enter / Space presses the focused button" default. Held keys repeat (`e.repeat`) like the browser.

**3.7 Pointer input on the 3D view**

```ts
const canvas = $('c') as HTMLCanvasElement;
canvas.addEventListener('contextmenu', (e) => e.preventDefault());
canvas.addEventListener('pointerdown', (e) => { … if (e.pointerType === 'mouse' && e.button === 0) { … } drag = { id: e.pointerId, x: e.clientX, y: e.clientY }; canvas.setPointerCapture(e.pointerId); });
const r = canvas.getBoundingClientRect();
canvas.style.cursor = mode === 'play' && enemyAt(mouseX, mouseY) ? 'crosshair' : '';
(e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
```
```csharp
static readonly HTMLElement canvas = byId("c");      // a see-through element behind the whole UI; Unity's camera draws the 3D picture under it
canvas.addEventListener("contextmenu", (e) => e.preventDefault());
canvas.addEventListener("pointerdown", (e) => { … if (e.pointerType == "mouse" && e.button == 0) { … } drag = new Drag { id = e.pointerId, x = e.clientX, y = e.clientY }; canvas.setPointerCapture(e.pointerId); });
var r = canvas.getBoundingClientRect();              // left 0, top 0, width innerWidth, height innerHeight
canvas.style.cursor = mode == "play" && enemyAt(mouseX, mouseY) != null ? "crosshair" : "";   // compiles, changes nothing
e.currentTarget.setPointerCapture(e.pointerId);
```
`new THREE.WebGLRenderer({ canvas })` → `new THREE.WebGLRenderer()`: `#c` is only an event target here; never
call `getContext` on it. Mouse is pointerId 0, touches are 1, 2, …. Capture ends by itself on pointerup /
pointercancel and fires `lostpointercapture`. A `click` follows a press and release on the same element.

**3.8 `hidden`, `className`, `classList`**: unchanged.

```csharp
screen.hidden = false; screen.className = "title";
tEl.className = $"show {cls}";
slotFire.classList.toggle("off", P.mp < 12);
vignette.classList.remove("hit"); _ = vignette.offsetWidth; vignette.classList.add("hit");   // the middle statement can go: remove + add restarts the animation here
```
`hidden` wins over `style.display`, as `[hidden] { display: none !important }` does on the web. Un-hiding an
element restarts the CSS animations inside it (menu panel stamp-in, letterbox bars), like a browser.

**3.9 Focus helpers** (focusKey / refocus): port as written.

```csharp
var a = document.activeElement;                       // body when nothing is focused, never null
if (a == null || !root.contains(a)) return "";
if (a.id.Length > 0) return $"#{a.id}";               // `if (a.id)` → test the length
…
Engine.queueMicrotask(() => refocus(shopEl, fkey));
(root.querySelector(key == "?" ? ".sel" : key) ?? root.querySelector(".sel, .ibtns button"))?.focus();
menuEl.querySelector(".panel")?.focus();
```
Buttons, inputs, selects and anything with a `tabindex` attribute can take focus. Tab / Shift+Tab move focus
(UI Toolkit's own navigation). `:focus-visible` rings show for keyboard focus only.

**3.10 `document.createElement` + `floatLayer.append`**: unchanged.

```csharp
var el = document.createElement("div");
el.className = $"float {cls}";
el.textContent = text;
floatLayer.append(el);
…
var sm = document.createElement("small"); sm.textContent = a;
var bb = document.createElement("b"); bb.textContent = b;
tEl.append(sm, bb);
…
f.el.remove();
bar.innerHTML = "<i></i>"; if (mods != null) bar.dataset["name"] = $"{T.name}{(mods.Count > 1 ? " · " + mods[1] : "")}";
```

**3.11 The minimap and the big map (canvas elements)**

```ts
const mm = $('minimap') as HTMLCanvasElement;
const mctx = mm.getContext('2d')!;
drawMap(mctx, mm.width);
const c = $('bigmap') as HTMLCanvasElement; drawMap(c.getContext('2d')!, c.width);
```
```csharp
static readonly HTMLElement mm = byId("minimap");
static readonly CanvasRenderingContext2D mctx = mm.getContext("2d");
drawMap(mctx, mm.width);                                   // width / height are double
var c = byId("bigmap"); drawMap(c.getContext("2d"), c.width);
```
A `<canvas>` element owns an `HTMLCanvasElement` (Canvas2D.cs) made from its `width` / `height` attributes;
`el.canvas` gives it to you (or assign your own: `el.canvas = world.minimap`). The element shows the pixels,
point-filtered, and uploads them again whenever `canvas.version` changes. The sepia map filter of style.css
is applied while uploading. `document.createElement("canvas")` for off-screen drawing: use
`new HTMLCanvasElement(w, h)` directly as PORTING.md says.

**3.12 Text boxes, the slider, the select**

```ts
const n = ($('a-name') as HTMLInputElement).value.trim(), pw = ($('a-pass') as HTMLInputElement).value;
($('s-cam') as HTMLInputElement).oninput = (e) => { camSens = Number((e.target as HTMLInputElement).value); };
($('s-gfx') as HTMLSelectElement).onchange = (e) => { gfxPick = (e.target as HTMLSelectElement).value as typeof gfxPick; … };
$('a-pass').onkeydown = (e) => { if (e.key === 'Enter') $('a-in').click(); };
```
```csharp
string n = byId("a-name").value.Trim(), pw = byId("a-pass").value;
byId("s-cam").oninput = (e) => { camSens = JS.Number(e.target.value); };
byId("s-gfx").onchange = (e) => { gfxPick = e.target.value; … };
byId("a-pass").onkeydown = (e) => { if (e.key == "Enter") byId("a-in").click(); };
```
`<input>` (text), `<input type="password">`, `<input type="range" min max step value>`, `<select>` with
`<option value selected>` are real controls. `input` fires on every change, `change` when a slider is
released, a select is picked, or a text box loses focus after an edit. `maxlength` and `placeholder` work.
The party-code box (`text-transform: uppercase` in CSS) really upper-cases what is typed.

**3.13 `window` globals**

```ts
const mobile = matchMedia('(pointer: coarse)').matches;
renderer.setPixelRatio(Math.min(devicePixelRatio, mobile ? 1.5 : 2));
renderer.setSize(innerWidth, innerHeight, false);
return [(V.x * 0.5 + 0.5) * innerWidth, (-V.y * 0.5 + 0.5) * innerHeight, …];
document.documentElement.dataset.engine = engine;
```
```csharp
static readonly bool mobile = matchMedia("(pointer: coarse)").matches;      // with `using static Embervale.window;`
renderer.setPixelRatio(Math.min(devicePixelRatio, mobile ? 1.5 : 2));
renderer.setSize(innerWidth, innerHeight, false);
return ((V.x * 0.5 + 0.5) * innerWidth, (-V.y * 0.5 + 0.5) * innerHeight, …);
document.documentElement.dataset["engine"] = engine;
```
`resize` fires on window when the size in CSS pixels changes; the root element also gets the classes the
style sheet's `@media` rules were turned into (`coarse`, `narrow`, `short`, `wide`, `mid`, `tall`, `portrait`,
`landscape`): nothing to do in game code.

**3.14 Leaving, reloading, saving**

```ts
addEventListener('beforeunload', save);
document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });
$('s-quit').onclick = () => { save(); location.reload(); };
const HERO_X = new URLSearchParams(location.search).get('look') !== 'old';
const BOT = new URLSearchParams(location.search); … BOT.has('bot') … BOT.get('token')
if (new URLSearchParams(location.search).has('debug')) { … }
```
```csharp
addEventListener("beforeunload", save);                                        // fires when the application quits
document.addEventListener("visibilitychange", () => { if (document.hidden) save(); });   // app paused / lost focus
byId("s-quit").onclick = _ => { save(); location.reload(); };
static readonly bool HERO_X = location.param("look") != "old";
… location.has("bot") … location.param("token")
if (location.has("debug")) { … }
```
`location.reload()` cannot reload a page. Default: it reloads the active Unity scene, which does **not** reset
C# statics, so it will not bring the game back to a clean title screen by itself. Either set
`location.onReload = () => { …reset what the title screen needs…; showTitle(); };` once at start-up, or replace
the call in `s-quit` with that code. (`Object.assign(window, { game: … })` in the debug hook has no meaning
here: keep the object in a static field if the bot runner needs it.)

**3.15 Small things**

- `e.target instanceof X` → `e.target is X`. `e.currentTarget as HTMLElement` → `e.currentTarget`.
- `el.dataset.k !== x` → `el.dataset["k"] != x` (null when unset, like `undefined !== x`).
- `list.scrollTop = listScroll` right after `innerHTML`: works; the layer re-applies it once the new list has
  been laid out.
- `body.querySelector('.baglist')?.scrollTop ?? 0` → `body.querySelector(".baglist")?.scrollTop ?? 0`.
- `stickEl.offsetWidth` etc. are doubles in CSS pixels.
- `for (const ev of ['pointerup', 'pointercancel', 'lostpointercapture']) blockBtn.addEventListener(ev, () => { blockHeld = false; });`
  → the same with `foreach` (`() => …` is fine for addEventListener).
- `arrow.style.setProperty('--qa', `${-ang}rad`)` → `arrow.style.setProperty("--qa", -ang);` (radians as a number).
- `$('dnext').style.visibility = cond ? 'visible' : 'hidden'` → unchanged.
- `el.textContent = n ? String(n) : ''` → `el.textContent = n != 0 ? JS.str(n) : "";`
- A handler that throws is reported through `Engine.onError` and does not stop other handlers or the frame.

## 4. Not supported / stand-ins

- Text nodes as objects (`childNodes`, `nodeType`, `createTextNode`): no. `firstChild` is an element; use `textContent`, `append("text")`.
- `style.cursor`: stored, ignored. `title` tooltips: not shown.
- `getComputedStyle`, `el.animate`, `MutationObserver`, `ResizeObserver`, `IntersectionObserver`: not there (main.ts does not use them).
- Capture-phase listeners and listener options (`{ passive }`, `{ once }`): no; drop the third argument.
- `fullscreen`, `history`, `navigator.vibrate` (returns false), service workers: not there or no-ops.
- `location.reload()`: see §3.14. `beforeunload` cannot be cancelled.
- Selectors `:hover`, `:focus`, `:nth-child`, `~` in **queries** (the style sheet has its own handling).
- CSS you add at runtime (`document.createElement('style')`): no. Edit `embervale.uss`.
- Layout numbers (`getBoundingClientRect`, `offsetWidth`) are from the last laid-out frame.
- `<svg>` markup is dropped; glyphs are `data-ico` elements.
- The arrow glyphs `←` `→` (tutorial tip 2) are not in either font; UI Toolkit will use its fallback font or show a box. If it is a box, write `Left` / `Right` in that string.
