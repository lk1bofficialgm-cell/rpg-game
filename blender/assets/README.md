# RPG asset pack (Blender, built from code)

Every asset is made by a Python script with Blender, then baked and exported as a game-ready `.glb`.

- Models: `blender/out/assets/<name>.glb`
- Preview pictures: `blender/out/assets/thumbs/<name>.png`

## Build

```bash
pip install bpy            # or use a Blender install: blender -b -P <script> -- <names>
python blender/assets/weapons.py            # all weapons
python blender/assets/items.py apple scroll # only these
python blender/assets/props.py
python blender/assets/world.py
```

`QUICK=1` makes fast low-quality test builds.

## Conventions

- 1 unit = 1 metre. Y is up in the GLB (Z up in Blender).
- Things stand on the ground at height 0, centred, with their front facing +Z in the GLB (-Y in Blender).
- Weapons: origin at the middle of the hand grip, blade or head pointing up.
- Wall torch: the back plate sits at the origin so it sticks onto a wall.
- Dungeon pieces snap to a 2 m grid.
- Wood, stone, cloth and leaves are baked into textures (colour, roughness, normal; WebP). Metals, gems and glows are plain materials.

## Animations

- `dungeon_door`: clip `Open` (the door leaf turns on its hinge).
- `treasure_chest` (in `blender/out/`): clip `Open` (the lid swings open).

## Files

| Script | Assets |
| --- | --- |
| `weapons.py` | sword, dagger, battle_axe, war_hammer, bow, arrow, magic_staff, round_shield |
| `items.py` | health_potion, mana_potion, stamina_potion, gold_coin, coin_pouch, gem_ruby, gem_sapphire, gem_emerald, dungeon_key, scroll, spell_book, bread_loaf, apple |
| `props.py` | barrel, crate, wall_torch, campfire, signpost, lantern, table, bench, well, fence_section |
| `world.py` | stone_wall, floor_tile, stone_pillar, dungeon_door, stairs, rock, rock_small, tree, pine_tree, bush, mushroom_cluster |
| `grim.py` | grave_marker, bone_pile, weapon_rack, anvil, iron_brazier, banner_tattered, broken_cart, candle_cluster, ruined_arch |
| `lib.py` | shared helpers: materials, shapes, bake + export, preview render |

## In the game

The game loads the GLBs from `public/models/blender/` through `src/props3d.ts` (`prop()` places one, `animProp()` plays its `Open` clip).
After building, copy the new file from `blender/out/assets/` to `public/models/blender/`.
