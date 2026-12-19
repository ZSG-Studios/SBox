# Assets evidence

| Shot | What it shows |
|---|---|
| `weapon-icons-before-after-52px.png` | Weapon icons at hotbar size (52 px wide, 2:1 art on a 64 px plate), dark palette, 1:1 pixels. Top row: old white line art. Bottom row: new renders. |
| `weapon-icons-before-after-52px-x2.png` | The same sheet enlarged 2x for reading. |
| `weapon-icons-before-after-52px-light.png` | The same on a light plate (2x): the old line art almost disappears; the new renders stay readable. |

## Weapon icons (2026-12-18)
13 icons in `Assets/UI/drn/weapons` (DarkRP Next path), same names and size (512×256, transparent) as the upstream art they stand in for. The upstream `Assets/UI/weapons` files are Sandbox Core files (in `Tools/SandboxCore/upstream.manifest`) and stay unedited: a36a689 first replaced them in place, which broke the Sandbox check, and the next commit restored them byte-for-byte. `DrnItemLook` (UI Inventory) points at the new paths; the HUD hotbar follows it:
`ar_4`, `sg_5`, `spaghelli_m4`, `m700`, `up_45`, `heritage__45`, `ironwood__357`, `crowbar`, `grenade`, `physgun`, `toolgun`, `ashford_r_7`, `camera` (`*_icon.png`).

How they were made (scripts in `icon-render/`):
1. `render-weapon-icons.cs`, run in the editor with `sbox-cli --call run_csharp`: each weapon's own world model (`w_*.vmdl`, the camera's `camera_film.vmdl`) is lit in an empty scene and rendered with an orthographic side-view camera at 2048×1024, once on black and once on white; alpha is recovered from the difference.
2. `finish-icons.ps1`: crops to the object, fits it into 512×256 with an 18 px margin, lifts mid-tones (gamma 0.62) so dark metal reads on dark plates, and adds a soft light-grey 5 px rim. The crowbar is turned to lie horizontally.
3. `before-after-sheet.ps1`: the sheets above.

Source art: our own renders of the weapon models the game ships (Facepunch's Sandbox weapons, MIT). Nothing from the Onyx zips.

Not changed: `fists_icon.png` (fists have no world model; still line art), the unused `*_01.png` and `melee/`/`grenades/` files, and `physgun_trans.png`/`toolgun_trans.png`.
Not seen in game: the new icons in the HUD hotbar and the Inventory page; HUD and UI Inventory are asked to re-shoot.

## Weapon icons v2: brighter, outlined (2026-12-18)
| Shot | What it shows |
|---|---|
| `weapon-icons-v2-before-after-52px-dark.png` (+ `-x2`) | Hotbar size (52 px wide on a 64 px plate), dark plate. Top: v1 renders. Bottom: v2. |
| `weapon-icons-v2-before-after-52px-light.png` (+ `-x2`) | The same on a light plate. |

Why: in HUD's hotbar shot (`hud/hud-r3e-hotbar-renders-1920x1080.png`) the v1 renders were dark grey on a dark plate, and the 5 px rim shrank to under 1 px at ~50 px.
v2, from the same model renders (no new editor turn): `icon-render/crop-icons.ps1` crops and fits them with no lift, then `icon-render/finish-icons-v2.ps1`
- lifts each icon's luminance with a gamma, so its median solid pixel lands at 0.62 (light metal), keeping hue and capping at 0.96;
- adds a two-tone outline under the object: a dark line out to 5 px (reads on light plates), then a light line out to 13 px, about 1.5 px at hotbar size (reads on dark plates).
Same 13 names and 512×256 transparent PNGs in `Assets/UI/drn/weapons`; upstream `Assets/UI/weapons` untouched.

## Weapon icons v3: no outline, tight crop (user decision, CLAUDE.md ded9d4b, 2026-12-18)
| Shot | What it shows |
|---|---|
| `weapon-icons-v3-before-after-64px-dark.png` (+ `-x2`) | Each icon fitted (contain) into a 64 px square plate in the Default palette's Raised colour (#373032). Top: v2 (outline, 512×256 canvas). Bottom: v3. |
| `weapon-icons-v3-before-after-64px-light.png` (+ `-x2`) | The same on Gray's Raised (#E1E1E1). |

v3 (`icon-render/finish-icons-v3.ps1`, from the same model renders) has:
- no halo, glow or stroke;
- a tight crop with a 4% margin per side, long side 512 px;
- each icon's median brightness lifted to 0.48 (mid-grey), so it reads on dark and light Raised plates without an outline. At 0.64 the light metal faded on light plates once the outline was gone.

**The canvas is no longer 512×256.** Each file now has its object's own aspect (e.g. ar_4 512×167, grenade 379×512, toolgun 512×422), so it fills a square box with `background-size: contain`. Code that sizes art by width as 2:1 should fit by contain instead.

Same 13 names in `Assets/UI/drn/weapons`; upstream `Assets/UI/weapons` untouched.

## Weapon icons v4: long guns on a diagonal, baked rim light (2026-12-18)
| Shot | What it shows |
|---|---|
| `weapon-icons-v4-before-after-78px-dark.png` (+ `-x2`) | Each icon fitted (contain) into a 78 px square (HUD v2's hotbar art size, 0b81aab) on the Default Raised plate (#373032). Top: v3. Bottom: v4. |

Why: at 78 px, anything wider than about 2:1 came out only 15–25 px tall (m700 3.7:1, spaghelli_m4 5.3:1). m700 was also flat grey and low contrast.
v4 (`icon-render/finish-icons-v4.ps1`, from the same raw model renders as v3, with no new editor turn) changes only the six long items: `ar_4`, `sg_5`, `spaghelli_m4`, `m700`, `ashford_r_7`, `crowbar`.
- Each is turned 40°, barrel up-right, so it fills the square box, about 1:1 (e.g. m700 505×512).
- Contrast is stretched per icon, mapping the 5th–95th luminance percentiles to 0.16–0.88 after v3's median lift, so the darks and highlights are real.
- A key/rim light from the upper left is baked in inside the silhouette. Edges facing the light brighten over about 14 px at 512, about 2 px at 78. Nothing is drawn outside the object: no outline, halo or stroke.

Pistols, grenade, camera, physgun and toolgun keep their v3 files. The paths are the same in `Assets/UI/drn/weapons`.
Not seen in game: HUD v2 should re-shoot the hotbar.
