# UI Home evidence (Steam sbox-dev, `rp_dev_session 1`, real M-menu shell)

Driven only through sbox-cli (run_csharp, camera_screenshot 1600×900 with UI). No mouse or keyboard input.

| Shot | Commit | What it shows |
|---|---|---|
| 01-home-grid-short.png | 0fb298f…f100f7c | First render. drn-grid columns short of the stat row's edge (Theme fixed in DrnGridLayout); Quick actions duplicated the rail; Players online 0 (host skipped). |
| 02-character.png | f100f7c | Character on the narrow column (now standard), money tiles (now removed). |
| 03-help-top-before.png | f100f7c | Help on the narrow column (now standard). |
| 10-home.png | 90071a8 | Home after the Coordinator audit: Wallet, Salary · every 5 min, Players online; Your job + Change job beside Staff online, same edges as the stat row; three tips. Page ends after the last card (body did not scroll). |
| 11-character.png | 90071a8 | Profile, Health and Armor, gear listed by slot name with Empty as the muted line. Ends after the gear card (no scroll). |
| 12-help-top.png / 13-help-bottom.png | 90071a8 | First steps, Shortcuts with the player's keys from DrnControls, Building guide. Bottom: nothing below the Building card. |

Not verified: clicking Change job, Replay introduction and Building guide Open (handlers call Navigate("jobs"),
DrnIntro.Replay() and DrnBuild.TryOpen(Guide)). The Help shot still reads "Switch hotbar": the label is now
"Hotbars" in source, but hotload keeps the old static array until play restarts.

## Editor turn 2 (2026-12-18, Steam sbox-dev 26.12.18, snapshot 5886b34 plus my commits 0661541, fe5addd, 310c93c, 6e62ebb)

Launched with `Tools/EditorSnapshot.ps1 -Role uihome -Launch`: minimised and never focused (`Application.IsFocused` stayed false the whole turn). There was no focus hold and no mouse or keyboard input. Driven only through sbox-cli (run_csharp, console_command, camera_screenshot 1600×900 with UI); buttons were clicked through panel `onclick` events. The M menu stayed open without focus (Client UI c7cb075). The editor viewport is 1537×829. Each size below gives the `rp_dev_viewport` log line.

"sim" = the editor host never answers the tint requests (the apply path needs a dedicated server), so the palette reply and the refusal were fed into `DrnAppearanceCard` by reflection. These shots show the layout and states, not the host.

| Shot | Viewport / look | What it shows |
|---|---|---|
| 20-home-1920x1080.png | 1920×1080 = layout 1920×1080, drawn 1474×829 | Home populated: Wallet $2,500, Salary · every 5 min, Players online 1; Your job + Change job; Staff online (1); three tips. No scroll. |
| 21-character-1920x1080.png | same | Character: profile, Health/Armor, **Appearance error + Retry** ("No reply from the server." after 6 s, the real editor result), Equipped gear (five slots, Empty). |
| 22-appearance-picked-sim.png | same | Appearance populated (sim): Original (Wearing badge) on its own row, each colour beside its light shade, Sky blue picked by click. The row keeps its size; the accent border and check mark show the choice. |
| 23-appearance-loading-after-retry.png / 23-appearance-error.png | same | Retry clicked on the real error: Loading tints…, then No reply from the server. with Retry again. |
| 24-appearance-apply-noreply.png | same, scrolled to the bottom | Apply clicked for Sky blue (real request): the button is disabled while it waits, then the footer shows "No reply from the server." and Apply is clickable again. Bottom of the page: nothing below Equipped gear. |
| 25-appearance-refused-sim.png | same, bottom | Host refusal (sim): "The server refused this tint. Try again in a moment." beside Apply. |
| 26-character-gear-loading / -error / -empty.png | same, bottom | Gear card states (forced by reflection): Loading gear…; Gear unavailable + Retry; No equipment slots. |
| 26-character-gear-after-retry.png | same, bottom | Retry clicked on the gear error: the real equipment reply came back (five slots). |
| 27-help-top.png / 28-help-bottom.png | same | Help: "Carry your gear" points at Inventory (6e62ebb); the Hotbars label is confirmed after a play restart; bottom ends at the Building card. |
| 29-help-open-building-guide.png | same | **Open** clicked: the Building guide (Protection's screen) opens. Its "Back to Home" button returned to Help, reported to Client UI. |
| 30-home-change-job.png | same | **Change job** clicked: the shell moved to the Jobs page (`page=jobs child=DrnJobsPage`). |
| 31-help-replay-introduction.png | same | **Replay introduction** clicked: DrnIntro opens at 1 of 5; Skip clicked to close it. |
| 40/41/42-*-1024x768.png | 1024×768 = layout 1440×1080, drawn 1105×829 | Home, Character, Help at 4:3. The menu centres in the narrower area (Client UI f2f603b); no clipping. Help in 40–72 still reads "Equipment" (taken before 6e62ebb; 27 shows the fix). |
| 43/44/45-*-2560x1080.png | 2560×1080 = layout 2560×1080, drawn 1537×648 | Home, Character, Help at 21:9. The menu keeps its maximum width and stays centred. |
| 50/51/52-*-130.png | 1920×1080, interface scale 130% | **Theme 3435af4 works**: with `rp_dev_viewport` on, setting 130% and reopening the menu took the workspace's ScaleToScreen from 0.7676 to 0.9979 (×1.30). Everything enlarges; Character scrolls; no overlap. |
| 60/61/62-*-gray.png | 1920×1080, Gray preset | Home, Character, Help on Gray. Nit: the white Original swatch is faint on the light panel. |
| 70/71/72-*-contrast.png | 1920×1080, high contrast | Home, Character, Help with high contrast: row borders drawn, muted text at full strength. |

Interface scale, preset and contrast were set by an in-memory override of `DrnThemeSheet`/`DrnTheme` (nothing saved to player settings). The menu was reopened after each change.

Fixed during the turn: the Appearance card shrank to a narrow column (0661541). Apply was missing because DrnHeader never redraws changed `Actions` content (fe5addd moved Apply into the card body; reported to Theme). Colours were interleaved and the palette icon repeated the swatch (fe5addd). "Wearing" made one row taller (310c93c). Help still named Equipment (6e62ebb).

Not seen:
- A real accepted Apply and a real permitted-palette reply. These need a dedicated host and Server's local server/client run.
- Opening from `rp_appearance` / `AppearancePresets.TryOpenEditor()`. The console command still opens the old editor until Client UI repoints it.
- Home "No staff online" (the dev player is staff) and Staff online with more than 3 names (needs other players).
- Real key presses (M, F4 bind). Needs focus.

## Editor turn 3 (2026-12-18, Steam sbox-dev 26.12.18, snapshot 6921dc6, includes Theme 0a389ca and my d6709e8)

Launched with `Tools/EditorSnapshot.ps1 -Role uihome -Launch`, minimised and never focused. Dev session, 1920×1080 via `rp_dev_viewport`.

| Shot | What it shows |
|---|---|
| 80-character-swatches-1920 | Appearance card in the Ready state (palette simulated). There is no "Wearing" badge, and the Original row is the same size as the other rows, marked by the accent border and the check. Every swatch has `drn-line-border` (1px, line colour; probed). |
| 81-character-apply-sage-1920 | Sage picked and scrolled to the bottom. The footer button reads "Apply Sage". |
| 82-character-swatches-gray | Gray theme. The white Original swatch now stands out from the light plate thanks to its border (probed colour 0.74 gray). |
| 83-home-staff-1 | Home. Staff online shows badge 1 and the dev player's name. |
| 84-home-staff-0 | Admin removed from the local PlayerData in memory. The badge redraws to 0 and the list shows "No staff online". |
| 85-home-staff-back-1 | Admin restored in memory. The badge redraws to 1. |

The card Actions badge now redraws when the count changes (Theme 2146d4b/0a389ca).

Still not seen:
- A real accepted Apply and a real palette reply. These need a dedicated host.
- Staff online with more than 3 names (needs other players).
- Real key presses (needs focus).
