# Embervale in Unity

This folder is a Unity 6 version of Embervale. The browser game (branch `claude/vite-starter`) was moved over
line by line: same world, monsters, dungeons, quests, menus, saves, online play and bots.

> **Status: not run in Unity yet.** Everything here was compile-checked against the Unity API and most parts were
> checked number by number against the web game, but nobody has pressed Play. Expect a round of fixes on the
> first run. Please send back what the Console shows.

## Open it

1. Install **Unity 6** (any 6000.0 version) with Unity Hub. For the browser build, also tick **Web Build Support**; for phones, **Android Build Support** (and **iOS Build Support** on a Mac).
2. Unity Hub → **Add** → **Add project from disk** → pick this `unity` folder.
3. Open it. The first import takes a few minutes. A small set-up script then runs by itself: it switches the
   project to linear colour, makes the scene `Assets/Embervale/Embervale.unity` and puts it in the build list.
   (Menu **Embervale → Set up project** runs it again.)
4. Open `Assets/Embervale/Embervale.unity` (menu **Embervale → Open the game scene**) and press **Play**.

No packages need installing. The project uses Unity's built-in render pipeline. If Unity asks to upgrade the
project to your exact 6000.0 version, say yes.

## Build

- **PC:** File → Build Profiles → Windows or macOS → Build.
- **Browser:** File → Build Profiles → Web → Switch Platform → Build. Host the output folder on any static web
  server (for example GitHub Pages).

## Play on your phone

The touch controls (joystick, attack, dodge, skill and potion buttons) and the phone layout come from the web game
and switch on by themselves on a phone. The phone can be held sideways or upright.

**Android**
1. On the phone: Settings → About phone → tap **Build number** 7 times, then in Developer options turn on **USB debugging**.
2. Plug the phone into the computer with a cable.
3. In Unity: File → Build Profiles → **Android** → Switch Platform. Pick your phone under **Run Device**.
4. Click **Build And Run**. The game installs and opens on the phone.

(Or click **Build** to get an `.apk` file, copy it to the phone and open it there; allow "install unknown apps".)

**iPhone** needs a Mac with Xcode: Build Profiles → **iOS** → Build, open the made folder in Xcode, sign in with
your Apple ID and press Run with the phone plugged in.

**No install:** make the browser build (below), put it online, and open the link in the phone's browser.

## Options

The web game's address options work as command-line options on PC, and in the page address on the web:

| Web | PC |
|---|---|
| `?look=old` | `Embervale.exe --look=old` |
| `?bot` | `--bot` |

`--uiscale=2` forces the interface size; `--coarse` shows the phone controls.

## How it is put together

| Folder | What is in it |
|---|---|
| `Assets/Embervale/Scripts/Game` | the game, one C# file per web file (`Main/` is the old `main.ts`, split in five parts) |
| `Assets/Embervale/Scripts/Three` | a C# copy of the parts of three.js the game uses, and the bridge that draws it with Unity |
| `Assets/Embervale/Scripts/Dom` | the web page's interface (HTML, CSS, events) rebuilt on Unity UI Toolkit, and sound output |
| `Assets/Embervale/Scripts/JS` | JavaScript look-alikes: maths, JSON, timers, saved data |
| `Assets/Embervale/Resources` | models, gear pictures, shaders, fonts, the interface page and style sheet |
| `tools/convert-models.mjs` | turns the web models into files Unity can read (run it again if models change) |

`PORTING.md` holds the rules that were used for the port.

Saves use the same format as the web game, so cloud saves work across both. On PC they are stored in Unity's
PlayerPrefs.

## Known differences from the web game

- No lens blur in film mode.
- Hair bump detail and model normal maps are not drawn.
- Sound is made the same way as on the web, but timbres differ slightly.
- The experimental WebGPU renderer and the unfinished class and skill files were not moved over (the running
  web game does not use them either).
