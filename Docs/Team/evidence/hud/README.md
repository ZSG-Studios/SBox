
## Editor turn 2, 2026-12-18 08:45–09:10 (snapshot 89bb852, plus 06672a3 and the empty-cell centring hotloaded)
Steam sbox-dev 26.12.18, scene `minimal`, `rp_dev_session 1`, launched with `Tools/EditorSnapshot.ps1 -Role hud -Launch`
(minimised, never focused). Driven only through sbox-cli. Sizes through `DrnViewportPreview.Set(W, H)` in a 1566×845
viewport. Every shot is `ui_screenshot {"panel":"HudCanvas"}`, cropped to the simulated window; the PNG size is that crop.
Settings and palettes are a preview draft, never saved.

| Shot | Simulated / PNG | Theme | What it shows |
|---|---|---|---|
| hud-1920x1080-default | 1920×1080 / 1503×845 | Default | Vitals with a number on every row (stamina hidden while full), white dot at the centre, hotbar centred with the keycap row clear of the item plates, quiet centred numbers on empty cells, bar dots centred with the cells |
| hud-vitals-low-1920x1080 | 1920×1080 / 1503×845 | Default | Health 15 in the warning tone, stamina spent to 0 (reads 26 at capture, regenerating) |
| hud-vitals-stamina-recovering-1920x1080 | 1920×1080 / 1503×845 | Default | Four seconds later the stamina number reads 99 with its bar: no stale value (b7db6d4) |
| hud-notices3-1920x1080 | 1920×1080 / 1503×845 | Default | Three DRN notices stacked 16 units inside the right edge; the stock stack doesn't double them |
| hud-damage-cue-right-1920x1080 | 1920×1080 / 1503×845 | Default | A 12-damage hit from an attacker on the right: the DRN cue points right; Sandbox's arrows are disabled on the pawn |
| hud-crosshair-weapon / -none / -dot-accent-200 | 1920×1080 / 1503×845 | Default | Weapon style keeps the physgun reticle (drawn at the real window centre: Sandbox reads Screen.Width); None draws nothing; Dot at 200% |
| hud-under-menu-1920x1080 | 1920×1080 / 1503×845 | Default | M menu open: vitals, hotbar, notices and crosshair hidden |
| hud-1024x768-default | 1024×768 / 1127×845 | Default | 4:3: hotbar centred, notices inside the edge, card clear |
| hud-2560x1080-default | 2560×1080 / 1566×660 | Default | 21:9: same |
| hud-1920x1080-gray | 1920×1080 / 1503×845 | Gray | Palette follows |
| hud-1920x1080-dawn-hc | 1920×1080 / 1503×845 | Golden Dawn, high contrast | Light card, outlined slots, readable notices |
| hud-1920x1080-hudscale120 | 1920×1080 / 1503×845 | Default | HUD scale 120: larger card, hotbar still clear of it |
| hud-1920x1080-interface130 | 1920×1080 / 1503×845 | Default | Interface scale 130 leaves the HUD unchanged (it follows hud.scale) |

Also seen (run_csharp): before the HUD mounts, DrnHudVeto hides stock Notices and Crosshair (Hud.IsVisible false for
both); the veto object is "DarkRP Next HUD veto" (NotSaved, NotNetworked). Free cam: the static Current lookup never
worked (TypeLibrary can't read GameObjectSystem<T>.Current), fixed in 06672a3; the instance is now found. Console:
no PhotoMode or HUD warnings (engine and asset warnings only, listed for Assets).
Bug found: crosshair.color=accent returns Color(1,0,1) (Settings' switch turns null into an error colour through
Color's implicit string conversion); reported to Settings. The accent-200 shot shows that magenta.
Not seen (needs real keys or focus): the J press against free cam, the N photo-mode key, Alt+1–3, the hold-to-manage
key. Not seen: food and water low (the dev-session state wasn't reachable by reflection this turn).

## Editor turn 3 (2026-12-18, snapshots 988c462 then ae470fe)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-t3-default-1920x1080 | 1920×1080 / 1503×845 | Default | After ae470fe: weapon art fills its 28px plate; stamina row shows at 100; 24px edges |
| hud-t3-default-2560x1080 | 2560×1080 / 1566×660 | Default | Duplicate notices merge into one card with ×2; notices and vitals at the same 24px edge |
| hud-t3-crosshair-accent-300-1920x1080 | 1920×1080 / 1503×845 | Default | crosshair.color=accent draws the palette accent (orange), no longer magenta (Settings 8aab84d) |
| hud-t3-hudscale120-1024x768 | 1024×768 / 1127×845 | Default | HUD scale 120 (the highest choice; 150 isn't offered) at 4:3: the card grows and the hotbar stays beside it |
| hud-t3-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | After ae470fe: dark art on light plates; empty-slot numbers at full strength |
| hud-t3-use-prompt-1920x1080 / -1024x768 / -2560x1080 | as named | Default | Use prompt over a temporary ButtonEntity probe (NotSaved, NotNetworked, deleted after): DrnBinding now gets class="binding" (Theme d057976), so the key sits in a 45px raised cap |

Also seen (run_csharp): photo mode is blocked. `Input.ActionNames` has PhotoMode and the cached `photoModeAction` is
true. After a scripted `Input.SetAction("PhotoMode", true)`, PhotoModeSystem stays inactive and the HUD stays up.
Fixed this turn (ae470fe): in 988c462 the weapon art was 24px in a 28px plate and empty-slot numbers sat at 60% in
high contrast.
Open for Theme: on dark palettes a weapon's white art sits on a neutral plate (palette text at plate alpha), so it
has low contrast. That applies wherever weapon art is drawn.
Not seen: key presses (J, N, Alt+1–3, hold-to-manage) and food or water low.

## Editor round 3 (2026-12-18, snapshots 0279428 then b37ed92)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3-default-1920x1080 | 1920×1080 / 1503×845 | Default | Default white dot crosshair (dark outline); Theme afeebae's darker weapon plate under white art; merged notice ×2; stamina row at 100 |
| hud-r3-use-prompt-1920x1080 | 1920×1080 / 1503×845 | Default | After b37ed92: the use prompt (45px E cap) shows while the far "City guide · 22 m" pointer is on screen |

Also seen (run_csharp): photo mode is still blocked. After a scripted PhotoMode press, PhotoModeSystem stays inactive.
Bug found and fixed (b37ed92): DrnUsePrompt hid itself whenever any downtown service hint was visible, and that
includes the far City guide pointer that shows almost everywhere in the city. The usePrompt panel had class
`hidden`, and its only competitor was the 22 m pointer. It now yields only to a service's near Use prompt (class
`near`), like DrnToolGuide. The earlier turn-3 shot worked only because the pointer was off screen.
Not seen: key presses, and food or water low.

## Hotbar 60px re-shoot (2026-12-18, snapshot e8d7feb)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3b-hotbar60-1920x1080 | 1920×1080 / 1503×845 | Default | 60px cells with 36px art, 16×15 key caps, bigger hotbar dots; bottom centre, clear of the vitals card |
| hud-r3b-hotbar60-1024x768 | 1024×768 / 1127×845 | Default | 10 cells, the dots and the manage icon fit centred, clear of the card |
| hud-r3b-hotbar60-hud120-1024x768 | 1024×768 / 1127×845 | Default | HUD scale 120 at 4:3: the bar stays clear of the larger card (about 22 units in the preview) |
| hud-r3b-hotbar60-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | Dark art and full-strength numbers on light 60px cells |

Measured (run_csharp, 1024×768 at HUD 120): BarLane(1440, 1.2, 746) = (360, 24), so a real 4:3 window moves the bar
into the lane right of the card. The viewport preview still centres it, because the bar's parent is the full editor
canvas (1566 px, 2001 units) and only the screenshot is cropped to the simulated window. Not seen in a real 1024×768
window.

## Hotbar with Theme's item tile (2026-12-18, snapshot 2a8f56f)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3c-hotbar-tile-1920x1080 | 1920×1080 / 1503×845 | Default | Each filled slot is DrnItemTile (the Inventory tile) at HUD size: a 46px plate (~75% of the 60px cell) with 42px art; the key number sits over the top-left corner and the check over the top-right |
| hud-r3c-hotbar-tile-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | Dark art on light plates, outlined key caps, full-strength empty-slot numbers |
| hud-r3c-hotbar-tile-1024x768 | 1024×768 / 1127×845 | Default | 10 cells, the dots and the manage icon fit bottom centre, clear of the vitals card |

## Hotbar weapon art fills the plate (2026-12-18, snapshots 4399de9 and 2b0902c)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3d-hotbar-art-1920x1080 | 1920×1080 / 1503×845 | Default | 2:1 weapon art (512×256 line icons) scales by width in a 52×46 box (was letterboxed to 42×21); the weapon plate uses the palette's Raised colour on dark palettes, so it shows on the HUD's Panel cell; key numbers draw above the plate |
| hud-r3d-hotbar-art-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | Light palette keeps Theme's plate; dark art spans the plate (shot before 2b0902c; numbers show because Theme's light plate is translucent) |
| hud-r3d-hotbar-art-1024x768 | 1024×768 / 1127×845 | Default | Same at 4:3, clear of the vitals card |

Measured: the weapon icons are 512×256 with the art across about 92% of the width, and only 15–22% of the
bounding box is filled (line art). That stroke weight is in the art itself; making it read heavier needs new art,
not a CSS change.

## Hotbar with Assets' shaded weapon renders (2026-12-18, snapshot f9c105e)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3e-hotbar-renders-1920x1080 | 1920×1080 / 1503×845 | Default | Shaded weapon renders (Assets a36a689) on the Raised weapon plate, key numbers on top |
| hud-r3e-hotbar-renders-dawn-1920x1080 | 1920×1080 / 1503×845 | Golden Dawn | Light palette: the weapon tint (text colour) turns the renders into solid dark silhouettes, still readable |

Found: the weapon prefabs' DisplayIcon (a texture generated from the prefab's FilePath) kept serving the old line
art after the PNG changed, while Texture.Load of the PNG gave the new render. f9c105e makes the hotbar use the
item's art path from DrnItemLook first, like the Inventory. Since UI Inventory 003d94a, DrnItemLook points at
ui/drn/weapons. These shots used a36a689's files at the upstream ui/weapons path, which fail the Sandbox check and
are being moved to ui/drn/weapons by Assets.

## Hotbar with Assets' v2 renders (2026-12-18, snapshot 2830667)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3f-hotbar-v2-1920x1080 | 1920×1080 / 1503×845 | Default | Light-metal renders with outlines (Assets 129091a, ui/drn/weapons) on the Raised weapon plate; the revolver, physgun and toolgun show colour |
| hud-r3f-hotbar-v2-dawn-1920x1080 | 1920×1080 / 1503×845 | Golden Dawn | Light palette: the weapon tint (text colour) turns the renders into solid dark silhouettes, clear on the light plate |
| hud-r3f-hotbar-v2-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | Same silhouettes, outlined cells, full-strength numbers |

The Sandbox check passes again (Assets b747f15). After these shots the hotbar switched to DrnItemLook.WeaponTexture,
the same selection the Inventory page uses; the result is identical for every weapon that has a render.

## Hotbar with untinted renders (2026-12-18, snapshot 093d1e9, Theme f726f28)

| Shot | Viewport / image | Theme | What it shows |
|---|---|---|---|
| hud-r3g-hotbar-untinted-1920x1080 | 1920×1080 / 1503×845 | Default | Same as v2: light-metal renders on the Raised weapon plate |
| hud-r3g-hotbar-untinted-dawn-1920x1080 | 1920×1080 / 1503×845 | Golden Dawn | ui/drn/weapons renders keep their shading and outline on light plates (no longer black silhouettes); the physgun and toolgun in colour |
| hud-r3g-hotbar-untinted-gray-hc-1920x1080 | 1920×1080 / 1503×845 | Gray, high contrast | Same, with outlined cells and full-strength numbers |

Fists were not in the dev-session hotbar, so their tinted line art was not seen.
