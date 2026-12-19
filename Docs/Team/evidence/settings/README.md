# Settings · Garage UI-Matrix editor check (2026-12-18, round two)

Released Steam s&box 26.12.18, scene `minimal`, snapshot of main at 1ffd1f0, then at 1985da8 for the pass cards (shots 18, 19 and 35–40).
Launched with `Tools/EditorSnapshot.ps1 -Role settings -Launch`, minimised, and the window was **never focused**: no focus hold, no mouse or keyboard.
`rp_dev_session 1`, `rp_help`, then the Garage was opened through CityHelp's `Navigate( visit, "garage" )` in `run_csharp`.
Rows and buttons were clicked with `MousePanelEvent("onclick")`. Loading, empty and error states were forced on the live page by reflection.
Scrolling used the page body's `OnMouseWheel`; setting `ScrollOffset` directly does not move the drawing.

Sizes were set with `rp_dev_viewport W H`. Every shot is the 1566×845 editor viewport. The layout is drawn top-left, scaled to fit:
- 1920×1080 in 1502×845
- 1024×768 in 1126×845
- 2560×1080 in 1566×661

Looks were previewed without saving (a settings draft plus an in-memory palette) and reset afterwards.
Interface scale applies when the menu next opens, as the setting says (`NextOpen`), so those shots reopened the menu first.

| File | Size | Look | What it shows |
|---|---|---|---|
| `10-garage-fleet-1920x1080` | 1920×1080 | Default | My fleet populated, nothing picked: "Pick a vehicle" placeholder at full detail height |
| `11-garage-selected-1920x1080` | 1920×1080 | Default | Box van picked: accent border plus check on the right, no resize; detail card with Park, Locate, Lend |
| `12-garage-find-1920x1080` | 1920×1080 | Default | Find: search field and full list |
| `13-garage-find-nomatch-1920x1080` | 1920×1080 | Default | Find "zzz": "No matching vehicles", with clear (x) in the field |
| `20-garage-find-bottom-1920x1080` | 1920×1080 | Default | Find scrolled to the end: the last row (Patrol car No. 2) is fully visible, nothing below |
| `14-garage-loading-1920x1080` | 1920×1080 | Default | First load: "Loading..." |
| `15-garage-error-1920x1080` | 1920×1080 | Default | Error: "Your garage couldn't load" with Retry |
| `17-garage-after-retry-1920x1080` | 1920×1080 | Default | Retry clicked: the list reloads |
| `16-garage-empty-1920x1080` | 1920×1080 | Default | Empty fleet: "No vehicles yet / Vehicles you buy appear here." |
| `18-garage-guests-1920x1080` | 1920×1080 | Default | Guest drivers: no other players (choices disabled), "No passes given" |
| `19-garage-borrowed-1920x1080` | 1920×1080 | Default | Borrowed passes: "Nothing borrowed" |
| `37-garage-passes-given-count-1920x1080` | 1920×1080 | Default | Count forced to 2: "2 active passes" with Take back all |
| `38-garage-take-back-all-1920x1080` | 1920×1080 | Default | Take back all clicked: the review answers none held (dev session), so the card shows its empty state |
| `39-garage-borrowed-count-1920x1080`, `40-garage-return-all-1920x1080` | 1920×1080 | Default | Same for Borrowed: count forced to 1, then Return all leads to "Nothing borrowed" |
| `31-garage-park-pending-1920x1080` | 1920×1080 | Default | Park clicked: buttons disabled, "Parking..." under them, Reload busy |
| `32-garage-park-noreply-1920x1080` | 1920×1080 | Default | After the timeout: "No reply from the server. Try again." (the editor host does not run garage actions) |
| `33-garage-locate-1920x1080` | 1920×1080 | Default | Locate clicked: "Finding it..." |
| `34-garage-lend-opens-guests-1920x1080` | 1920×1080 | Default | Lend clicked: opens Guest drivers with the Box van already picked |
| `21-`, `22-`, `23-`, `24-garage-*-1024x768` | 1024×768 | Default | Fleet picked, Find scrolled to the end, error with Retry, empty |
| `21-`, `22-`, `23-`, `24-garage-*-2560x1080` | 2560×1080 | Default | Same four cells at 21:9 |
| `35-garage-guests-*`, `36-garage-borrowed-*` (1024x768, 2560x1080) | 4:3, 21:9 | Default | Pass cards with their empty states |
| `25-garage-selected-130-dawn-1920x1080` | 1920×1080 | 130%, Golden Dawn | Picked vehicle, larger menu, check mark in the accent |
| `30-garage-selected-130-dawn-1024x768`, `-2560x1080` | 4:3, 21:9 | 130%, Golden Dawn | Same at the other sizes; the list scrolls under the detail card |
| `28-garage-find-bottom-130-gray-1920x1080` | 1920×1080 | 130%, Gray | Find scrolled to the end at 130% |
| `29-garage-guests-130-gray-1920x1080` | 1920×1080 | 130%, Gray | Guest drivers at 130%. Taken at 1ffd1f0, before the dev-session fix: the count is unknown, so Passes you gave shows only Take back all. Since then the empty state shows (18, 35), and an unknown count reads "Checking…" |
| `26-garage-selected-contrast-1920x1080` | 1920×1080 | High contrast | Outlines on tabs, rows, buttons and the detail card |
| `27-garage-guests-contrast-1920x1080` | 1920×1080 | High contrast | Guest drivers in high contrast (taken at 1ffd1f0, before the dev-session fix, so the pass count is unknown as in 29) |

Clicked once: the four tabs, a list row, Park, Locate, Lend, Reload (header), Retry, Take back all and Return all.
2 min, 10 min, Session and Give pass were also clicked. They are disabled with no other players, so nothing happened, as intended.

### Re-shoot (2026-12-18, snapshot of main at 8a1fc78)
Same method and viewport as above; the window was never focused. These replace 27 and 29 for the guest-driver looks.

| File | Size | Look | What it shows |
|---|---|---|---|
| `41-garage-find-hc-1920x1080` | 1920×1080 | High contrast | Find: bordered tabs, search field and rows; the list continues below the fold |
| `42-garage-borrowed-hc-1920x1080` | 1920×1080 | High contrast | Borrowed passes: "Nothing borrowed" empty state in a bordered card |
| `43-garage-guests-hc-1920x1080` | 1920×1080 | High contrast | Guest drivers: Lend a vehicle (bordered rows, 2 min / 10 min / Session, Give pass) and the "No passes given" empty state |
| `44-garage-borrowed-130-1920x1080` | 1920×1080 | 130% | Borrowed passes at 130%: shell and card scale evenly, nothing clipped |
| `45-garage-guests-130-1920x1080` | 1920×1080 | 130% | Guest drivers at 130%: both cards fit, with "No passes given" (the dev-session answer, not an unknown count) |
| `46-garage-borrowed-gray-1920x1080` | 1920×1080 | Gray | Borrowed passes in the Gray theme: "Nothing borrowed" empty state (snapshot at main after UI Tools' turn) |
| `47-garage-guests-checking-1920x1080` | 1920×1080 | Default | Guest drivers with the pass count unknown (both counts cleared on the live page): Passes you gave reads "Checking…" beside Take back all |

## Found and fixed during the check
- The pass counts never arrived in the editor, so the pass cards showed only their button and Reload looked busy for 10 s.
  The editor dev session now answers pass reviews with "none held" (bf43d05, moved in 1985da8). A real server is unchanged.

## Not seen (needs a second player or a real host)
- Guest drivers populated with a player to lend to; Give pass completing.
- Real Passes you gave and Borrowed counts from the host. The count layout was seen only with a forced number.
- Park, Locate and Lend succeeding. In the editor they time out, because the editor host does not run garage actions.

---

# Settings · Garage page editor check (2026-12-18 06:18–06:23)

Released Steam s&box 26.12.17, scene `minimal`, `rp_dev_session 1`, play mode, dev fleet of six placeholder vehicles.
The M menu was opened with `rp_help`, and the Garage rail page was opened by calling CityHelp's `Navigate( visit, "garage" )`
through `run_csharp`; a synthetic click on the rail button is dropped by the shell's guards. Rows and tabs were clicked with
`MousePanelEvent("onclick")`, and focus was held in-process. sbox-cli only: no mouse, keyboard or window focus.

| File | What it shows |
|---|---|
| `04-garage-page-fleet.png` | My fleet: header with the Reload icon (boxed only by its focus ring in this shot), tabs, and one list row per vehicle with its name and a muted state. Same-name vehicles get "No. 1" / "No. 2". The page ends at the last row. |
| `05-garage-page-selected.png` | City sedan selected: detail card with a large centred car (no picture assets exist), name, "Active" badge, Park (the only accent), Locate and Lend. |
| `06-garage-page-guests.png` | Guest drivers: active vehicles in the same order as My fleet, the one-line "no other players" state, length choice, Give pass, and Passes you gave. |
| `07-garage-page-borrowed.png` | Borrowed passes: one card with Return all. |

## Fixed during the check
- The "Active"/"Parked" badge stretched across the detail card. It now keeps its own width.
- The empty preview's car icon was tiny because the thumb's own size rule won. It is now large and centred.
- Reload was only drawn on My fleet and Find; it is now in the header on every tab, as on the other pages.
- Guest drivers listed vehicles in host order. All tabs now share one order (active first, then by name).

No garage or DRN warnings in the console during the check.

---

# Settings · garage editor check (2026-12-18 04:42–04:57)

Released Steam s&box 26.12.17, `sbox-dev.exe -project darkrp_next.sbproj -mcp`, scene `minimal`, `rp_dev_session 1`, play mode.
Main at the time: garage 8d02319 plus the dev-fleet placeholder change in this commit.
Driven through sbox-cli only: `rp_garage` opened through `GaragePanel.Toggle()` in `run_csharp`, buttons clicked with
`MousePanelEvent("onclick")`, focus held in-process (`WindowInput.focused`, HUD's hold script). No mouse, keyboard or window focus.

| File | What it shows |
|---|---|
| `01-garage-fleet-cards.png` | My fleet with the dev fleet: Theme header, tabs and buttons, palette colours, six fleet cards two per row (picture box, number, state badge, model ID, Pin). |
| `02-garage-vehicle-preview.png` | Vehicle #64726e00 selected: the new large preview with name and state at the top of the selected-vehicle panel, then ID, model and the Park / Locate actions. |
| `03-garage-pinned-comparison.png` | Two pinned vehicles compared (one active, one parked): picture box and model on each card. The fleet list was hidden with a live inline style for this shot only, because the comparison sits below the fold. |

## Findings
- **No vehicle resources in the project.** `VehicleModelCatalog` finds no `.drnveh` assets, so every picture shows
  "No preview" and the preview name reads "Unknown model". The dev fleet now falls back to placeholder IDs
  (`dev.city_sedan`, `dev.box_van`, `dev.patrol_car`) so the layout can still be seen. Real thumbnails need at least
  one `.drnveh` (City Vehicle Model) asset; not verified.
- Overlays close themselves while `Application.IsFocused` is false (`CityOverlay.CanInteract`), so an unfocused editor
  needs the focus hold to keep the garage open.
- Console: no garage or stylesheet warnings.

## Not verified
- Real model thumbnails (no vehicle assets).
- Mouse-wheel scrolling of the sheet: setting `ScrollOffset` from a script did not move the rendered sheet.

---

# Settings v2 · garage flow check (2026-12-18 21:02–21:23)

Released Steam s&box 26.12.18, `Tools/EditorSnapshot.ps1 -Role settings -Launch` at 1bb8870, scene `minimal`, `rp_dev_session 1`,
play mode. Driven through sbox-cli only (`run_csharp` calling `GameManager.RequestGarage` / `ReadOwnedLocation` with a fresh
request id and listening on `GarageReply` / `OwnedLocationReply`; `rp_garage` for the page). Viewport 1537×829 (not resized).

| File | What it shows |
|---|---|
| `50-garage-takeout-buggy-1537x829.png` | After **Take out** of dev car No. 1: the upstream buggy (eb25451) spawned 220 units ahead on flat ground, seen from its driver's seat after it was driven (see note). |
| `51-garage-fleet-after-park-1537x829.png` | M → Garage, My fleet: three Buggy rows, No. 1 and No. 3 Active, No. 2 Parked after **Park**. |

| Step | Reply | Seen |
|---|---|---|
| list | `list` with 3 drn.buggy rows, all parked | yes |
| retrieve No. 1 | `retrieved`; one `drn.buggy (dev garage)` in the scene, 220 u in front of the player | yes |
| drive | the buggy moved about 1,600 u with the player seated | yes, driven by a person in the editor window, not by script |
| park No. 1 from 1,680 u | `too_far`, car kept | yes |
| retrieve No. 2, then park it from 221 u | `retrieved`, then `parked`; the car left the scene and its row reads Parked | yes |
| locate No. 1 | `west 1680` (car mostly +Y of the player, host convention -Y east) | yes |

## Notes
- Partway through, the editor window came to the front and the player moved and drove by hand; scripted steps paused until it went
  idle and unfocused again. No. 3 was taken out during that time, not by script.
- The dev stand-in lets several dev cars be out at once (like map cars). The one-owned-car-out limit (`one_out`) is host-only and
  needs the dedicated run.

## Not verified
- Owned cars on a dedicated host (`rp_vehicle_grant <SteamID64> drn.buggy`, Take out, `one_out`, leaving returns the car): needs the Coordinator's local run.
- Engine-key rebinding (89af084) was committed after this snapshot; not in this editor.
