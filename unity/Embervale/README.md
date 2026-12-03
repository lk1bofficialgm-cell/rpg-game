# Embervale (Unity)

A third-person action RPG slice in Unity 6 with URP: a dusk valley, a knight, six kinds of foes and a boss
behind a fog gate. Everything (world, lighting, effects, screen) is built from code when the scene starts,
so there are no prefabs or scene files to break.

> **Not tested in Unity yet.** The C# was compile-checked against Unity's libraries outside the editor,
> but nobody has pressed Play. If something breaks, copy the first red error from the Console and send it.

## Open it

1. Install **Unity 6** (6000.0 LTS) from Unity Hub.
2. Unity Hub → **Add** → **Add project from disk** → pick this `unity/Embervale` folder.
3. The first open takes a few minutes (it imports the models and sounds). If Unity asks to turn on the
   new Input System and restart, say **Yes**.
4. A setup step runs by itself: it makes the URP settings, turns on soft shadows and ambient occlusion,
   and opens `Assets/Embervale/Scenes/Embervale.unity`.
5. Press **Play**.

If things look pink or flat, use the menu **Embervale → Set Up Project**, then **Embervale → Open Game Scene**.

## Controls

| | Keyboard and mouse | Gamepad |
|---|---|---|
| Move | WASD | Left stick |
| Camera | Mouse | Right stick |
| Light attack (3-hit combo) | Left click | RB |
| Heavy attack | Right click | RT |
| Spin attack | F | Y |
| Roll | Space | B |
| Block (tap just as a hit lands to parry) | Ctrl or C | LB |
| Sprint | Shift | LT |
| Lock on | Tab, Q or middle click | R3 |
| Drink flask | R | X |
| Rest, open, enter fog | E | A |
| Pause | Esc | Start |
| Show or hide help | F1 | Select |

At a shrine: 1, 2, 3 (or the D-pad) spend embers on Vigor, Strength or Endurance.

**Pause (Esc / Start)** has the settings: Graphics (Low, Medium, High), mouse speed, invert camera, music and
sound volume. W/S or the D-pad picks a line, A/D changes it. Settings are kept between runs.
Use **Low** if it lags: it renders at a lower resolution with shorter shadows and less grass.

## The game

- Start at the **Ember Shrine**. Follow the lanterns north through the **Hollow Ruins** and **Cinder Camp**.
- Resting refills health and flasks, but brings every foe back.
- Dying drops your embers where you fell. Get back there to pick them up. Die again first and they are gone.
- A chest by the pond holds an extra flask.
- The **compass** at the top points to where to go next (gold diamond) and to your lost embers (red dot).
- Short tips show the first time you meet a foe, get hit, run low on health, and so on.
- **The game saves** when you rest, level up, open the chest, die or beat the Warden. On the title screen any key
  continues; **N** (or Y on a gamepad) starts a new game.
- **Warden's Rest** is the last shrine. Past it, walk into the fog to face **Varkhul, the Ashen Warden**.
  At half health he gets faster and his hands catch fire.

## Automatic check on GitHub

Every push that touches `unity/` runs `.github/workflows/unity.yml`. It opens the project in a real Unity 6,
checks every model, clip, texture, sound and font, builds the web version, then lets the game play itself
(fight, die, respawn, rest, fog gate, kill the Warden). The report (`summary.txt`), logs, test results and the
playable web build land on the `unity-ci` branch.

It needs three repository secrets (Settings > Secrets and variables > Actions): `UNITY_LICENSE` (the whole
`Unity_lic.ulf` file from a Unity Hub personal licence), `UNITY_EMAIL` and `UNITY_PASSWORD`.

In the editor, **Embervale > Check Project** writes the same asset report to `Builds/check.txt`.
Any error while playing shows in a red box at the bottom left of the screen.

## What is where

- `Assets/Embervale/Scripts`: the game. `Game.cs` runs it, `World.cs` builds the valley, `Player.cs` and
  `Enemy.cs` are the fighters, `Gfx.cs` sets up the lighting and post-processing, `Hud.cs` is the screen.
- `Assets/Embervale/Editor`: the one-time project setup and the import settings.
- `Assets/Embervale/Resources`: models (FBX with animations), textures, sounds, music and fonts (OFL).
- The models are made by `blender/unity_export.py`; textures and sounds by `tools/unity_assets.py`.
