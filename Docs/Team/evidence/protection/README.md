# Protection evidence: editor turn #10 (2026-12-18), Physics gun page on DrnPage

This turn used the shared snapshot at ad7291e (which includes 8c2ce5f). The editor was minimised and never focused, and every step was driven through sbox-cli. The real viewport was 1566×845.

| Shot | Size | Variant | What it shows |
|---|---|---|---|
| 31-physics-1920x1080 | 1920×1080 → 1502×845 | Default | The new page. Header "Physics gun", with no subtitle while nothing has changed. The Drawing card has four On/Off chip rows, two steppers (0.20 and 10%) and the preview. The Colors card has a swatch, the saved colour and a field for each colour. There is no footer. |
| 32-physics-beams-off-1920x1080 | 1920×1080 | Default | Beams set to Off. Every chip kept its size (measured 35×24 / 36×24 before and after; only the accent border moved). The beam left the preview, the subtitle reads "Unsaved preview", and Revert and Apply appeared in the header. |
| 33-physics-bad-color-1920x1080 | 1920×1080 | Default | The beam field was set to "#12ZZ" from script. The field has a red border with "Use #RRGGBB" under it, the subtitle reads "Check the color fields.", and Apply is disabled. Revert then restored every saved value, and the header buttons went away. |
| 34-physics-1024x768 | 1024×768 → 1127×845 | Default | Fits without scrolling. |
| 35-physics-scale130-1024x768 | 1024×768 | 130% (menu reopened) | Everything is larger and the body scrolls (61 px). Setting the offset from script did not move the drawn view (same as turn #9), so the last row was not seen scrolled into view. |
| 36-physics-gray-hc-2560x1080 | 2560×1080 → 1566×661 | Gray + high contrast | Outlined cards, chips, steppers and fields. |

## Fixed after this turn (not re-shot)
- The colour field's placeholder "#RRGGBB" showed as "RRGGBB": text that starts with "#" is read as a localization token. It now reads "e.g. #1A2B3C".

## Not seen
- **Apply:** not pressed, because it would write the editor's real physics gun preferences. The Reload state that follows an Apply was not seen either.
- **Typing into a colour field:** needs focus; the text was set from script.
- **Read-only state:** the chips are disabled when another surface owns the preferences, and that state was not reached.

---

# Protection evidence: editor turn #9 (2026-12-18)

This turn used the shared snapshot at 9fd867f, built with `Tools/EditorSnapshot.ps1 -Role protection -Launch`. The editor was minimised and never focused, and every step was driven through sbox-cli (`run_csharp`, `camera_screenshot`). The real viewport was 1566×845, and sizes were set with `DrnViewportPreview.Set`. Shots marked 130% were taken after closing and reopening the menu, because interface scale applies on open.

| Shot | Size | Variant | What it shows |
|---|---|---|---|
| 07-help-overview-1024x768 | 1024×768 → 1127×845 | Default | Building help now fits inside the frame (Client UI's overflow fix). There is no Close button; Back in the shell is the only exit. |
| 03b-help-refusal-budget-1024x768 | 1024×768 | Default | "Placement budget" picked: the row has the accent border and check mark, and is the same size as the others. The card's header shows Clear and "Open Planner" (Theme's slot redraw, 2146d4b). |
| 15-planner-1024x768 | 1024×768 | Default | Reached through "Open Planner", which read as disabled while the request was pending. "Back to help" is in the header and the page fits. |
| 09-help-scale130-1920x1080, 09-help-scale100-1920x1080 | 1920×1080 → 1502×845 | 130% / 100% | Interface scale now works under the viewport preview: the screen scale went from 0.78 to 1.02 (×1.30). |
| 17-help-refusals-scale130-1024x768 | 1024×768 | 130% | Refusals with "Placement budget" picked. The body scrolls by 22 px. |
| 17b-help-refusals-bottom-scale130-1024x768 | 1024×768 | 130% | The body's ScrollOffset was set to 22/22, but the shot still shows the top. See Not seen. |
| 18-planner-scale130-1024x768 | 1024×768 | 130% | Planner after + on one-root actions and pastes: the "Set roots per paste" hint and a Reset button in the toolbar slot. |
| 08b-help-refusals-gray-hc-1920x1080 | 1920×1080 | Gray + high contrast | Outlined tabs, rows and card; the selected row is accent-outlined with a check mark. |
| 24-shortcuts-gray-hc-1920x1080 | 1920×1080 | Gray + high contrast | Tool shortcuts: "Bar 1 active" and Choose tool. |
| 30-physics-1920x1080 | 1920×1080 | Default | The Physics gun page is still an old panel, not on DrnPage. See Findings. |

## Findings (mine)
- The Planner formula read "= 1 roots", which is the wrong plural. Fixed after this turn: it now uses DrnFormat.Count.
- The Physics gun page (`DrnPhysicsOptions`) has no DrnPage header: four Primary "· On" toggle buttons, stepper rows, and a footer with "Current preferences" and Cancel. Still open: it needs moving onto DrnPage.

## Not seen
- **The server audits, all of them:** spawn and paste refusals (`DrnSpawnAudit`), placement and rope audits including BuilderTool (`DrnPlacementAudit`), the material tool's SettingInvalid, and FacePoser and other unreviewed modes refused (`DrnToolSelectionGuard`). None of these types is loaded in the editor; run_csharp found `DrnSpawnAudit`, `DrnPlacementAudit`, `DrnBuildRules`, `DrnToolSelectionGuard` and `DrnBuildAccess` all missing, because `*.Server.cs` is compiled only for the dedicated server. They need the dedicated run (Docs/QA/LocalRun.md, QA's LocalRun-Checklist).
- **Construction:** without the host approval projection it falls back to Building help, as designed, so its toolbar (clear and filter controls) was not seen.
- **The bottom 22 px of Refusals at 130%/1024×768:** setting the offset from script did not move the drawn view. Scrolling with a real wheel needs focus.
- **The Planner's budget field:** typing needs focus.

---

# Protection evidence: editor turn #8 (2026-12-18)

Steam sbox-dev 26.12.18, snapshot at 4c9ccfc (`Tools/EditorSnapshot.ps1`), play mode with `rp_dev_session 1`.
Driven only through sbox-cli (`run_csharp`, `camera_screenshot`). No mouse or keyboard input was sent.
Pages were opened with `DrnBuild.TryOpen(page)` and buttons were pressed with panel click events.

- Real viewport: 1537×829.
- Sizes were set with `DrnViewportPreview.Set(w, h)` (the `rp_dev_viewport` command), called from C#. Typing the command into the console changed the menu page.
- Each shot is cropped to the drawn W×H area. The "drawn" column gives its pixel size.
- Variants used a `DrnPlayerSettings` draft that was cancelled afterwards, so nothing was saved.

| Shot | Size (layout → drawn) | Variant | What it shows |
|---|---|---|---|
| 01-help-overview-1280x720 | 1280×720 → 1474×829 | Default | Building help in the Build workspace: header, tabs, three Overview cards. It fits without scrolling. |
| 02-help-costs-1280x720 | 1280×720 | Default | Costs: single placement, pastes, placement rate, Planner card with Open Planner (the page's only Primary). |
| 03-help-refusals-1280x720 | 1280×720 | Default | Refusals, nothing picked: the reason choices and the "Pick the message you saw" empty state. |
| 06-help-refusal-picked-1280x720 | 1280×720 | Default | "Building is off" picked: recovery card with Clear. The picked chip filled orange; it has since been changed to a Selectable list row (see Fixed). |
| 04-help-faq-1280x720, 05-help-faq-bottom-1280x720 | 1280×720 | Default | FAQ: three rows. Nothing scrolls, so the bottom is the same view. |
| 07-help-overview-{1920x1080,1024x768,2560x1080} | 1920×1080 → 1474×829 · 1024×768 → 1105×829 · 2560×1080 → 1537×648 | Default | The same page at the other sizes. At 1024×768 the workspace runs off the right edge (see Findings). |
| 08-help-gray-hc-1920x1080 | 1920×1080 | Gray + high contrast | Building help in the Gray theme with high contrast. |
| 09-help-scale130-real1537x829, 09-help-scale100-real1537x829 | real viewport | 130% / 100% | Interface scale: the page box grows from 665×688 to 867×667. |
| 10-planner-empty-1280x720 | 1280×720 | Default | Build planner, empty: 0 roots, "No budget set". |
| 11-planner-counts-1280x720 | 1280×720 | Default | Counts set with + (2 / 1 / 1 / 3 → 7 roots); Reset appears. |
| 12-planner-budget-invalid-1280x720 | 1280×720 | Default | Budget "abc": "Budget must be a whole number" and "Enter a whole number of roots." |
| 13-planner-budget-over-1280x720 | 1280×720 | Default | Budget 5: "2 over budget", Fit button. |
| 14-planner-fit-compare-bottom-1280x720 | 1280×720 | Default | After Fit, Keep for comparison and +: Previous, Difference, Restore/Forget. The whole page fits without scrolling. |
| 15-planner-{1920x1080,1024x768,2560x1080} | as 07 | Default | The planner at the other sizes. |
| 16-planner-gray-hc-1920x1080 | 1920×1080 | Gray + high contrast | Count rows show high-contrast borders; Fit is the only Primary. |
| 20-shortcuts-1920x1080 | 1920×1080 | Default | Tool shortcuts: "Layout saved · Bar 1 active", Choose tool. |
| 21-shortcuts-picker-1920x1080 | 1920×1080 | Default | Quick tools picker (DrnQuickTools), not yet migrated to Theme. |
| 22-shortcuts-positions-1920x1080 | 1920×1080 | Default | Weld picked: positions B1 · 1…0 with their current items, and Cancel. |
| 23-shortcuts-review-1920x1080 | 1920×1080 | Default | Position 6 picked: the "Assign Weld · Empty slot" review with Assign and Cancel. Assign was not pressed. |
| 40-refusal-notices-1920x1080 | 1920×1080 | Default | All seven refusal codes sent through `DrnBuildRefusals.Show`. HUD's DrnNotices shows the latest four, which are cut off at the right edge. |

## Fixed after this turn (not re-shot)
- Planner text now uses DrnFormat.Count: "1 root left", "Fits 0 pastes", "Fit to 1 paste", "Difference: +1 root".
- The Refusals choice in Building help is a Selectable DrnListRow list (accent border and radio mark) instead of a button that turned Primary when picked.

## Findings for other roles
- **Client UI:** with `rp_dev_viewport 1024 768` the Build workspace frame is placed for the real viewport and runs off the right edge (07/15 at 1024×768). The shell header has Back to Home, and Building help also shows Close, so the page has two exits.
- **HUD:** at 1920×1080 the notice stack is cut off at the right edge (40).
- **Viewport preview (Theme):** interface scale 130% has no effect while `rp_dev_viewport` is on; it only shows with the preview off (09).
- **Everyone driving the editor:** while a script holds window focus, the user's real keyboard and mouse reach the game. The player moved, and the menu jumped to Inventory, Settings, Reports, Garage and Payments between shots. Every shot here was checked for the right page before it was taken.

## Not seen
- Typing into the planner's budget field: the field never got focus in the background editor, so the budget was set through the page's own setter.
- Construction: it falls back to Building help in the editor, as designed, because there is no host approval projection without `*.Server.cs`. The grid, search and detail views need the dedicated run.
- Trusted builder (grant/revoke), object sharing and inspector actions need a second player.
- The toolgun grant from Q, the duplicator library, paste/cleanup review, undo, selection summary, wire choices, preset chooser, and the shape/material/physics pickers: not opened this turn.
- Real server refusals: only the client notices were shown. The dedicated run in Docs/QA/LocalRun.md covers the server side.
- The Gray/high-contrast and 130% variants of Tool shortcuts.
