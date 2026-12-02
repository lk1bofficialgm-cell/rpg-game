# Embervale: web game → Unity port guide

The web game (TypeScript + three.js) is being moved to Unity 6 **line by line**. This file is the rulebook
for everyone doing a part of that port. Read all of it before writing code.

- Web source (read-only reference): `/tmp/claude-0/-home-user-rpg-game/20bb691b-f466-5b36-a187-ac0b718319cb/scratchpad/web/`
  (`src/*.ts`, `src/cd/*.ts`, `src/style.css`, `index.html`, `public/models/**`). It is branch `claude/vite-starter`.
- Unity project: `/home/user/rpg-game/unity/` — C# goes in `Assets/Embervale/Scripts/`, files the game loads go in
  `Assets/Embervale/Resources/`.
- Nobody can run Unity here. The only checks are: the C# compile check below, and plain .NET tests for pure code.
  So: **be faithful and boring.** Do not redesign, "improve", rename or simplify. Same names, same numbers,
  same order of operations as the TypeScript. A port that reads like the original is easy to review and fix.

## 1. How the port is built

```
Scripts/JS/        JS look-alikes: Math, JS helpers, JSON + J values, localStorage, Engine (frames, timers, await), Assets
Scripts/Three/     a C# copy of the three.js API the game uses (static class THREE) + the bridge that draws it with Unity
Scripts/Dom/       a small DOM (document, elements, classes, events, canvas) on top of Unity UI Toolkit
Scripts/Game/      the game itself: one C# file per TypeScript module, ported line by line
Resources/         models (.glb.bytes), pictures (.png.bytes), json, shaders, fonts, UI style sheets
```

Game code talks to `THREE.*`, `document`, `Math`, … exactly like the web code did. Only `Scripts/Three/Unity/`
and `Scripts/Dom/` may use `UnityEngine`. **Game files must not use UnityEngine at all** (that keeps them
testable and keeps names like `Vector3` unambiguous).

### Compile check (do this often)

```bash
/tmp/claude-0/-home-user-rpg-game/20bb691b-f466-5b36-a187-ac0b718319cb/scratchpad/check/build.sh <your-name>
```

It compiles every `.cs` under `unity/Assets` (except `Editor/`) against the Unity 2021.3 API (C# 9, the project
targets Unity 6 but only uses API that exists in both) and prints errors and warnings with paths relative to
`Scripts/`. `<your-name>` is any short word; it gives you a private build folder so several people can build at once.

- Other people are writing other files at the same time. **Errors in files you do not own are not yours to fix**
  (they may be half-written). Errors in your files that say a name from *another module* does not exist are
  expected until that module lands: check the TypeScript to confirm the name and signature you assumed are the
  obvious faithful ones, list them in your final report, and move on.
- Everything else in your own files must compile cleanly before you finish.
- C# level: C# 9, but **no `dynamic`, no records, no default interface methods, no `System.Reflection.Emit`,
  no threads, no `Task.Delay` / `Task.Run`** (the game must run on WebGL). `async`/`await` is fine (see §4).

### Shared code

You may make **small additions** to the shared layers (`JS/`, `Three/`, `Dom/`) when the web code needs a
three.js / DOM member that is missing: add it next to its relatives, keep three.js behaviour, never change what
an existing member does. Re-read the file right before you edit it (others may have edited it), and mention the
addition in your final report. For anything bigger than a few methods, put it in a new file.

## 2. TypeScript → C# rules

| TypeScript | C# |
|---|---|
| module `foo.ts` with exports | `namespace Embervale { public static partial class Foo { ... } }` in `Scripts/Game/Foo.cs`. Exported things are `public static`, the rest `static` (private). Keep every name exactly as in TS (`groundY`, `buildWorld`, `VILLAGE`). |
| `import { a, b } from './foo'` | `using static Embervale.Foo;` at the top of the file (inside or above the namespace). Then `a`, `b` are used unqualified, like in TS. |
| `number` | `double` everywhere (fields, parameters, locals, struct members). Use `int` only for loop counters, array indexes and counts. Never `float`. |
| `Math.x(...)` | the same: inside `namespace Embervale`, `Math` is the JS-style class in `JS/JS.cs` (`Math.random()`, `Math.hypot`, `Math.round` rounds halves up like JS, `Math.floor` returns double). For an array index write `(int)Math.floor(x)` or `JS.i(x)`. |
| `a % b` on numbers | `a % b` (C# keeps the sign like JS). |
| `x \| 0`, `x >>> 0`, `Math.imul` | `JS.i32(x)`, `JS.u32(x)`, `Math.imul(a, b)`; do integer hash/RNG maths in `int`/`uint` with `unchecked`. Check seeded random generators extra carefully: the world layout depends on them. |
| `string` templates | `$"..."`; numbers inside text: `JS.str(n)` (prints `3` not `3.0`), `JS.toFixed(n, 1)`. |
| string unions (`'idle' \| 'dead'`) | plain `string`, same literals. Do not invent enums. |
| `interface X { ... }` / object types | `public class X { public double hp; ... }` with public fields, same names. Optional fields: nullable (`double?`) or `null`. |
| object literal `{ x: 1, z: 2 }` | `new X { x = 1, z = 2 }` of a small class; for one-off `{x, z}` pairs a class is still preferred over tuples when the object is stored or mutated. |
| `Record<string, T>` / `Map<K, V>` / `Set<T>` | `Dictionary<string, T>` / `Dictionary<K, V>` / `HashSet<T>`. Remember JS `map.get(k)` gives `undefined` when missing: use `TryGetValue`. Insertion order matters in a few loops: `Dictionary` keeps insertion order as long as nothing is removed; if items are removed and the order matters use a `List`. |
| arrays `T[]`, `push`, `splice`, `filter`, `map`, `find`, `some`, `includes`, `indexOf`, `sort` | `List<T>` with `Add`, `RemoveAt`/`RemoveRange`, LINQ (`Where`, `Select`, `FirstOrDefault`, `Any`, `Contains`, `IndexOf`), `list.Sort((a, b) => ...)` (comparison must return an `int`: use `Math.sign(...)` cast or `a.CompareTo(b)`). JS `sort` is stable, `List.Sort` is not: when stability can matter use `list = list.OrderBy(...).ToList()` (stable). |
| `arr.sort(() => Math.random() - 0.5)` | `JS.shuffle(list)` |
| tuples `[number, number]` | C# tuples `(double x, double z)` are fine for return values. |
| closures, arrow functions | lambdas (`Action`, `Func<...>`), local functions. |
| optional params, defaults | C# optional parameters with the same defaults. |
| `a ?? b`, `a?.b` | same in C#. For value types use nullable. |
| `undefined` / truthiness | be explicit: `x != null`, `s != null && s.Length > 0`, `n != 0`. Watch `if (obj.count)`-style tests. |
| `performance.now()` | `JS.now()` (milliseconds) |
| `console.log/warn` | `JS.log(..)`, `JS.warn(..)` |
| `JSON.parse / stringify`, loose objects | `JSON.parse(text)` gives a `J` value: `s["gear"][0]["slot"].str`, `.num`, `.boolean`, `.isArray`, `.items`, `.keys`, `.has("k")`; missing keys give an "undefined" `J`, never an exception. Build with `J.obj().set("a", 1)`, `J.arr()`, `.push(..)`. `JSON.stringify(j)`. Save files must keep the **same JSON shape and key names** as the web game (cloud saves are shared with the web version). |
| `localStorage.getItem/setItem` | same names (`localStorage` class). `getItem` returns `null` when missing. |
| `setTimeout`, `setInterval`, `requestAnimationFrame`, `queueMicrotask` | `Engine.setTimeout(fn, ms)` etc. (`JS/Engine.cs`) |
| `fetch(...)` (online.ts only) | see the Dom layer: `Net.postJson(url, headers, body)` |
| `new URLSearchParams(location.search).get('x')` | `location.param("x")` (null when absent), `location.has("x")` |
| `throw new Error("..")`, `try/catch` | `throw new Exception("..")`, `try/catch`. |
| `export type` only used for typing | drop, or a class if it has fields. |
| `as const`, type casts, `!` non-null | drop / C# casts. |

Keep comments from the TypeScript (they explain game design decisions). Keep the same function order as the
TS file so the two can be read side by side.

### Module and type names (fixed, so files written by different people fit together)

| TypeScript module | C# static class | file |
|---|---|---|
| `world.ts` | `World` | `Game/World.cs` |
| `places.ts` | `Places` | `Game/Places.cs` |
| `models.ts` | `Models` | `Game/Models.cs` |
| `malgrath.ts` | `Malgrath` (its exported function `malgrath(...)` keeps its name) | `Game/Malgrath.cs` |
| `swords.ts` | `Swords` | `Game/Swords.cs` |
| `cd/weather.ts`, `cd/mobs.ts`, `cd/props.ts` | `CdWeather`, `CdMobKit`, `CdProps` | `Game/Cd/*.cs` |
| `cdmobs.ts` | `Cdmobs` | `Game/Cdmobs.cs` |
| `knight.ts` | `KnightModule` (because the class `Knight` has the plain name) | `Game/Knight.cs` |
| `aimodels.ts` | `Aimodels` | `Game/Aimodels.cs` |
| `herohands.ts`, `herotiers.ts`, `castlook.ts`, `gear.ts`, `anime.ts` | `Herohands`, `Herotiers`, `Castlook`, `Gear`, `Anime` | `Game/<Name>.cs` |
| `fx.ts`, `icons.ts`, `loot.ts`, `online.ts` | `Fx`, `Icons`, `Loot`, `Online` | `Game/<Name>.cs` |
| `main.ts` | `Game` (a `static partial class` spread over several files) | `Game/Main/*.cs` |

- Exported classes and interfaces (`Knight`, `KnightAsset`, `Model`, `GearRig`, `Dungeon`, `Level`, `Item`, `Beast`, `Particles` …) are
  **top-level public classes in `namespace Embervale`**, written in the file of the module that defines them, with exactly
  the TS name. So any file can say `Model m`, `new Knight(...)`, `Dictionary<string, THREE.Object3D> parts` without a prefix.
  (Types already written as nested classes of a module class are also reachable through `using static`.)
- A module's exported `const` object (for example `export const online = {...}` or `export const sfx = {...}`) is a
  `public static` field or nested static class with the same name inside the module class.
- If a module-level name would clash with a C# keyword or with a type (`class`, `event`, `params`, `Knight` …) add a
  trailing underscore (`class_`) or `@` and say so in your report.
- Other modules are being ported at the same time by other people. When you call into another module, use the
  obvious faithful C# signature (same name, same parameter order, `double` numbers, the types above) and list it in
  your report; do not write stubs for other people's modules.
- The shared model type from `models.ts`:

```csharp
public class Model {
    public THREE.Group root;
    public List<THREE.MeshStandardMaterial> mats = new List<THREE.MeshStandardMaterial>();
    public Dictionary<string, THREE.Object3D> parts = new Dictionary<string, THREE.Object3D>();
    public Knight anim;            // rigged model: its animation driver
    public double? top;            // height of the health bar above the feet (AI-made characters)
    public Beast beast;            // skeleton-free AI creature, animated in its shader
    public CdModel cd;             // Claude Design monster: class CdModel { string id; Action<string, double> update; Dictionary<string, THREE.Object3D> rig; }
}
```
  (`Models.cs` owns `Model` and `CdModel`; `Aimodels.cs` owns `Beast`; `Knight.cs` owns `Knight` and `KnightAsset`.)
- `location.param("look")`: several modules read `new URLSearchParams(location.search).get('look') !== 'old'`
  into a module constant (`GRIM`, `HERO_X`); port it as `location.param("look") != "old"`.

## 3. The THREE layer (`Scripts/Three/`)

`THREE` is a **static class**, so `new THREE.Vector3()`, `THREE.MathUtils.clamp`, `THREE.DoubleSide` all read as in
the web code. Maths types use `double`. Things that differ from three.js:

- **Colours**: `new THREE.Color("#ff8800")`, `new THREE.Color(0xff8800)`, `color.set("#fff")`. Any parameter typed
  `THREE.ColorRepresentation` accepts a string, an int or a `THREE.Color` directly. As in three.js r152+, `Color`
  holds *linear* values; hex/CSS input is sRGB and converted. `setRGB` takes linear, `setHSL` works in linear
  (same as three.js defaults). `multiplyScalar(2.5)` to make things glow works the same.
- **Material options**: three.js takes an options object; here it is `THREE.MaterialParameters`:
  `new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#8b6a3e", flatShading = true, roughness = 0.75 })`.
  JS spread `{ color, ...extra }` → `new THREE.MaterialParameters { color = color }.with(extra)`.
  After construction, set fields directly (`m.opacity = 0.5; m.emissive.set("#f00")`).
- **`userData`** is `Dictionary<string, object>`: `m.userData["baseEmissive"] = m.emissive.clone();`
  `(THREE.Color)m.userData["baseEmissive"]`; numbers are stored as `double` (`(double)m.userData["baseIntensity"]`).
- **`clone()`** returns the base type: `(THREE.Mesh)mesh.clone()`, `(THREE.MeshStandardMaterial)mat.clone()`.
- **Type tests**: `o.isMesh`, `o.isSkinnedMesh`, `o.isBone`, `o.isLight`… exist on every `Object3D`.
  `o.geometry` / `o.material` exist on every `Object3D` (null unless it is a mesh), so `(o as THREE.Mesh).material`
  can stay as it is or become `o.material`.
- **Several materials on one mesh**: `mesh.materials` (array, one per geometry group) instead of an array in `material`.
- **BufferAttribute**: `array` is `double[]`. `getX(i)` etc. take an `int`. Index attributes: `geo.index.geti(i)`
  returns an `int`. `geo.setIndex(List<int> or int[])`. `geo.attributes.position`, `geo.getAttribute("color")`,
  `geo.setAttribute("color", new THREE.BufferAttribute(doubleArray, 3))`. After changing data call
  `attr.needsUpdate = true` like in three.js (the renderer re-uploads when versions change).
- **Geometries** (`BoxGeometry`, `CylinderGeometry`, `ConeGeometry`, `SphereGeometry`, `TorusGeometry`,
  `IcosahedronGeometry`, `DodecahedronGeometry`, `OctahedronGeometry`, `CircleGeometry`, `RingGeometry`,
  `PlaneGeometry`, `CapsuleGeometry`, `ExtrudeGeometry`, `Shape`, `Path`, curves) take the same arguments in the
  same order as three.js and produce the same vertices. `THREE.BufferGeometryUtils.mergeGeometries(list, useGroups)`.
- **Shaders**: there is no GLSL. Where the web code used `onBeforeCompile` or `ShaderMaterial`, set
  `material.shader = "<Unity shader name>"` and `material.uniforms = new Dictionary<string, THREE.IUniform> { ... }`
  with `THREE.Uniform<double>` / `<THREE.Vector3>` / `<THREE.Color>` values (shared uniform objects stay shared, like
  `timeU` in the web code). Shaders that already exist in `Resources/Shaders`:

  | web code | `material.shader` | uniforms (name → type) |
  |---|---|---|
  | `windy(m, amount)` (world.ts) | `Embervale/LitWind` | `uTime` double, `uSeeP` Vector3, `uSeeC` Vector3, `Amount` double |
  | `waterMat` (world.ts) | `Embervale/LitWater` | `uTime` double |
  | `bannerMat` (world.ts) | `Embervale/LitBanner` | `uTime` double |
  | beasts `BEND[kind]` (aimodels.ts) | `Embervale/LitBeast` (opaque) / `Embervale/LitBeastFade` (when `transparent`) | `uT`, `uMove`, `uAtk`, `uH`, `uL` double, `Kind` double (0 wolf, 1 spider, 2 slime, 3 imp) |
  | `skyMat` (main.ts) | `new THREE.ShaderMaterial("Embervale/Sky", params)` | `top` Color, `horizon` Color, `sunDir` Vector3, `sunColor` Color |
  | `beamMat` (main.ts) | `new THREE.ShaderMaterial("Embervale/Beam", params)` | `uTime`, `uFade` double |

  Plain `MeshStandardMaterial` / `MeshBasicMaterial` / `SpriteMaterial` / `PointsMaterial` need nothing: they pick
  their shader automatically. If a material is `transparent` at creation and uses a custom shader, pick the
  `...Fade` shader name yourself.
- **Post-processing** (`EffectComposer`, bloom, the `grade` pass, tone mapping exposure) is the static class
  `PostSettings` (`bloom`, `bloomStrength`, `bloomThreshold`, `exposure`, `vignette`, `saturation`, `rust`).
  `BokehPass` (film-mode lens blur) has no Unity version: keep the function, make it do nothing.
- **Renderer**: `new THREE.WebGLRenderer()`; `renderer.render(scene, camera)` once per frame draws everything.
  `setPixelRatio`, `setSize`, `shadowMap.enabled`, `shadowMap.type`, `toneMappingExposure` exist. WebGPU (`gpu.ts`)
  is not ported: `engine` is always `"webgl"`.
- **Textures**: `new THREE.CanvasTexture(canvas)` takes the Dom layer's canvas; `tex.colorSpace = THREE.SRGBColorSpace`,
  `tex.magFilter = THREE.NearestFilter`, `tex.flipY`, `tex.needsUpdate = true` work as in three.js.
  Model textures come from the glTF loader. There is no `TextureLoader`: load files with
  `new THREE.Texture(new THREE.EncodedImage(Assets.bytes("Gear/axe.png")))`.
- **Models**: `var gltf = THREE.GLTFLoader.parse(Assets.bytes("Models/knight.glb"));` → `gltf.scene`, `gltf.animations`.
  Files are `Resources/Models/**.glb.bytes`, already unpacked (no meshopt, no quantization, JPEG textures), so no
  decoder is needed and `at.getX()` returns plain numbers. `THREE.SkeletonUtils.clone(obj)`,
  `THREE.AnimationMixer`, `AnimationClip`, `QuaternionKeyframeTrack`, `VectorKeyframeTrack`, `AnimationAction`
  (`reset`, `setLoop`, `clampWhenFinished`, `setEffectiveWeight`, `play`, `crossFadeTo`, `fadeIn`, `timeScale`, `time`)
  behave like three.js.
- Not available (do not use, there is no need): `Raycaster.intersectObject(s)`, `PMREMGenerator`, `RoomEnvironment`
  (set `scene.environment = new object()` to switch the built-in soft room light on; `scene.environmentIntensity`
  works), `WebGLRenderTarget` (a `THREE.RenderTarget` stub exists for `sun.shadow.map`).
- Coordinates: keep everything in three.js coordinates and angles (`rotation.y = face`, `Math.atan2(dx, dz)`…).
  The bridge mirrors the world for Unity; game code never needs to know.

## 4. Loading and async

`Assets.bytes("Models/ai/wolf.glb")`, `Assets.text("Gear/gear.json")` read from `Resources` synchronously (null when
missing). Paths have no leading slash and no `.bytes`.

Keep the web code's promise shape with `async Task` / `async Task<T>` so call sites stay the same
(`await loadKnight(...)`, `.catch(() => fallback)` → `try { ... } catch { ... }`). Inside long loaders insert
`await Engine.NextFrame();` between heavy steps so the loading screen keeps drawing. `void promise` /
fire-and-forget → `Engine.fire(SomeAsync())`. Never use `Task.Delay`, `Task.Run`, `.Result` or `.Wait()`.
For "wait N ms" use `await Engine.Delay(ms)`.

## 5. What is not ported

- `gpu.ts` (experimental WebGPU renderer) and every `engine === 'webgpu'` branch.
- `heroskills.ts`, `moves.ts`, `vfx.ts`, `classes.ts`, `grips.ts`, `beasts.ts`: unfinished work that the running web
  game never imports.
- `scripts/`, `tools/`, `art/` (build and art-making tools).
- `.b64.txt` model fallback, service-worker / favicon / html meta bits.

Everything the running game does **is** ported, including the bot autopilot (`?bot`), film mode and online play.

## 6. Finishing a part

Before you report back:
1. your files compile (see the compile check);
2. you re-read your C# against the TypeScript once more, top to bottom, looking for: dropped lines, wrong
   constants, swapped arguments, `int` division where JS had fractions (`1 / 2` is 0 in C#: write `1.0 / 2`),
   off-by-one in loops, lost `Math.random()` calls (the *number and order* of random calls matters wherever a
   seeded generator is used), missing `needsUpdate`, missing default parameter values;
3. your report lists: files written, anything you added to shared code, names from other modules you rely on
   (with the signature you assumed), anything you could not port faithfully and what you did instead, and any
   doubt worth a second look. Be specific and honest: an unverified guess must be called a guess.
