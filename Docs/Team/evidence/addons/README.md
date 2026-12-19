# Addons evidence

Steam editor 26.12.17, `minimal` scene, `rp_dev_session 1`, real play viewport 1537×829. Screens were opened through `run_csharp`; no real key presses and (from the second turn on) no window focus.

## Third turn (2026-12-18, snapshot 2238dda + 80903d9)

Launched with `EditorSnapshot.ps1 -Role addons -Launch`: no foreground warning, and the window never had focus (`Application.IsFocused` false throughout). `rp_dev_session 1` made `DrnFocus.Has` true, so overlays stayed open. Real viewport 1566×845; Settings' pre-join reader returned the local Steam id. Shots marked *cam* are `camera_screenshot` (full screen, 1280×720 image). The others are `ui_screenshot` of the panel's W×H area. `ui_screenshot` crops scaled content, so all 130% shots are *cam*.

| Shot | Look | Notes |
|---|---|---|
| startup-failed-1920x1080.png | Default | Settings/Controls now as tall as the other buttons (8ed1895) |
| startup-failed-1920x1080-hc.png | High contrast | Buttons and notice outlined (8ed1895) |
| startup-failed-native-130.png, -native-130-hc.png | 130%, ± high contrast | *cam*; scaled from the top-left, whole column visible |
| loading-1920x1080.png, -1920x1080-hc.png | Default, high contrast | Panels and Cancel outlined |
| loading-native-130.png, -native-130-hc.png | 130%, ± high contrast | *cam* |
| intro-1-nofocus.png, intro-last-nofocus.png | Default | *cam*; first card and "Start playing" card, opened without focus |
| ballot-open-nofocus.png | Default | *cam*; one-line rows, radio marks on the right, Vote disabled, clock as a muted badge |
| ballot-selected-nofocus.png | Default | *cam*; choice 2: accent border and check, same row size, Vote enabled |
| ballot-selected-1024x768.png, -2560x1080.png | Default | *cam*; shown inside the W×H-shaped preview area |
| ballot-selected-native-130-hc.png | 130%, high contrast | *cam*; after 80903d9 (the ballot ignored high contrast before) |

Buttons, called through their handlers: ballot Vote submits and closes; Close closes. Intro Next walked to the last card; Close closed it.
Not seen: real key presses (Esc, 1–3, Enter), startup and loading buttons (need real input), intro and ballot in Gray/Golden Dawn.

## Second turn (2026-12-18, snapshot 7c79196 + c6eabaf)

Sizes via `DrnViewportPreview.Set( W, H )`: each panel lays out as a W×H window drawn in the top-left W×H-shaped area of the 1537×829 viewport (so a 1920×1080 shot is 1473×829 pixels). Colour presets were applied to the editor's own palette cookie and restored afterwards; interface scale and high contrast were set as an unsaved settings preview.

| Shot | Size | Look | Notes |
|---|---|---|---|
| startup-failed-1920x1080.png | 1920×1080 | Default | Failed join: notice above Browse servers |
| startup-failed-1280x720.png | 1280×720 | Default | |
| startup-failed-1024x768.png | 1024×768 (4:3) | Default | |
| startup-failed-2560x1080.png | 2560×1080 (21:9) | Default | |
| startup-failed-1280x720-gray.png | 1280×720 | Gray | Fixed in c6eabaf: title and notice were dark-on-dark |
| startup-failed-1280x720-dawn-hc.png | 1280×720 | Golden Dawn, high contrast | Fixed in c6eabaf; high contrast does not change this pre-menu screen |
| startup-failed-1920x1080-dawn.png | 1920×1080 | Golden Dawn | |
| startup-failed-native-130.png | 1537×829 | Default, scale 130% | Interface scale applies to the M menu only, so startup is unchanged |
| loading-1920x1080.png | 1920×1080 | Default | Connecting, progress sweep, tip, Cancel |
| loading-1280x720.png | 1280×720 | Default | |
| loading-1024x768.png | 1024×768 (4:3) | Default | |
| loading-2560x1080.png | 2560×1080 (21:9) | Default | |
| loading-1280x720-gray.png | 1280×720 | Gray | Fixed in c6eabaf: "DarkRP Next" title was invisible |
| loading-1280x720-dawn-hc.png | 1280×720 | Golden Dawn, high contrast | |
| loading-1920x1080-dawn.png | 1920×1080 | Golden Dawn | |
| loading-native-130.png | 1537×829 | Default, scale 130% | Unchanged by scale (not an M-menu screen) |

Not seen in this turn:
- **Needs focus:** intro and civic ballot. Both are city overlays that close at once while the editor window is not focused, and focus holds are forbidden (CLAUDE.md 0609c4a).
- Startup and loading buttons (Browse servers, Getting started, Settings, Controls, Back, Cancel) were not clicked: their handlers need real input or a menu session.
- Q catalogue and C card belong to UI Spawn since 915c6d8.

## First turn (2026-12-18, default theme, scale 100%, 1537×829)

| Shot | What it shows | Notes |
|---|---|---|
| startup-wide.png | Startup view | |
| startup-getting-started.png | Getting started key list | Browse servers, M, Q, C, Alt, Tab |
| loading.png | Joining / loading view | |
| intro-1.png | Introduction, first card | Taken with a focus hold (no longer allowed) |
| intro-last.png | Introduction, last card | Before the Replay row was shortened (new text not re-shot) |
| q-construction.png | Q catalogue, Construction | Piece thumbnails render |
| q-piece-selected.png | Q, a piece selected | |
| q-building-sets.png | Q, Building sets | |
| q-tools.png | Q, Tools | |
| q-tools-unavailable.png | Q, Tools with Weld/Rope/Duplicator blocked | Rows disabled, "Unavailable" |
| q-duplicator.png | Q, Duplicator | |
| q-utilities.png | Q, Utilities | |
| c-card-selected.png | C inspector card, one object | |
| ballot-open.png | Civic ballot, nothing chosen | Before f8be283 (footer simplified); taken with a focus hold |
| ballot-selected.png | Civic ballot, choice 2 chosen | Before f8be283; taken with a focus hold |

Not seen anywhere: hold-Q / hold-C keys, drag, the ballot after f8be283, the intro and ballot at other sizes and looks (need focus).
